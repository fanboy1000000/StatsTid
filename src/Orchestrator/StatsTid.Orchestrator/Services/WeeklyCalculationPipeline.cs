using System.Text.Json;

namespace StatsTid.Orchestrator.Services;

/// <summary>
/// Orchestrates a composite weekly calculation:
/// 1. Call Rule Engine: NORM_CHECK_37H
/// 2. Call Rule Engine: SUPPLEMENT_CALC
/// 3. Call Rule Engine: OVERTIME_CALC
/// 4. Call Rule Engine: ABSENCE_CALC
/// 5. Call Rule Engine: FLEX_BALANCE (evaluate-flex)
/// Aggregates all results and returns composite output.
/// </summary>
public sealed class WeeklyCalculationPipeline
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<WeeklyCalculationPipeline> _logger;
    private readonly string _ruleEngineUrl;
    private readonly string _backendUrl;

    public WeeklyCalculationPipeline(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<WeeklyCalculationPipeline> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        _ruleEngineUrl = configuration["ServiceUrls:RuleEngine"] ?? "http://rule-engine:8080";
        _backendUrl = configuration["ServiceUrls:Backend"] ?? "http://backend-api:8080";
    }

    public async Task<WeeklyCalculationResult> ExecuteAsync(
        Dictionary<string, object> parameters,
        string? authorizationHeader = null,
        Guid? correlationId = null,
        CancellationToken ct = default)
    {
        var employeeId = parameters["employeeId"].ToString()!;
        var agreementCode = parameters["agreementCode"].ToString()!;
        var okVersion = parameters["okVersion"].ToString()!;
        var periodStart = parameters["periodStart"].ToString()!;
        var periodEnd = parameters["periodEnd"].ToString()!;
        var weeklyNormHours = ReadDecimal(parameters["weeklyNormHours"]);
        var partTimeFraction = ReadDecimal(parameters["partTimeFraction"]);
        var previousFlexBalance = ReadDecimal(parameters["previousFlexBalance"]);

        // POST /api/orchestrator/execute deserializes each parameter as a JsonElement; a direct caller passes a CLR
        // numeric. Both are read, since Convert.ToDecimal alone throws on a JsonElement (5a ruling T4).
        static decimal ReadDecimal(object value) =>
            value is JsonElement json ? json.GetDecimal() : Convert.ToDecimal(value);

        var client = _httpClientFactory.CreateClient();
        if (authorizationHeader is not null)
            client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", authorizationHeader);
        if (correlationId.HasValue)
            client.DefaultRequestHeaders.TryAddWithoutValidation("X-Correlation-Id", correlationId.Value.ToString());

        var allLineItems = new List<object>();
        object? flexResult = null;

        var profile = new
        {
            employeeId,
            agreementCode,
            okVersion,
            weeklyNormHours,
            employmentCategory = "Standard",
            isPartTime = partTimeFraction < 1.0m,
            partTimeFraction
        };

        // 1. Fetch time entries from Backend
        var entriesResponse = await client.GetAsync($"{_backendUrl}/api/time-entries/{employeeId}", ct);
        var entriesJson = await entriesResponse.Content.ReadAsStringAsync(ct);
        // QUAL-007: a non-success fetch (e.g. 403) returns a JSON error body. Without this guard
        // the pipeline used to deserialize that error body as if it were the data and go on to
        // report a completed Success=true calculation — a wrong result presented as right, a
        // domain-correctness failure. Fail loudly instead so a failed fetch can never be
        // persisted as a completed calc. See EnsureBackendFetchSucceeded for why we THROW.
        EnsureBackendFetchSucceeded(entriesResponse, entriesJson, "time-entries", employeeId);
        var entries = JsonSerializer.Deserialize<JsonElement>(entriesJson);

        // 2. Fetch absences from Backend
        var absencesResponse = await client.GetAsync($"{_backendUrl}/api/absences/{employeeId}", ct);
        var absencesJson = await absencesResponse.Content.ReadAsStringAsync(ct);
        EnsureBackendFetchSucceeded(absencesResponse, absencesJson, "absences", employeeId);
        var absences = JsonSerializer.Deserialize<JsonElement>(absencesJson);

        // The engine reads no configuration of its own (ADR-043 D12), so each evaluate and the flex call send
        // the compiled one the engine used for this profile before: its agreement and OK version, no position
        // (R-8). A pair with no compiled entry sends none; the engine refuses that call and it returns null,
        // as the engine's failure did. evaluate-absence is sent neither a config nor entries, so the engine answers
        // it at each absence's stored hours, not bounded by its day (QUAL-284 bounds a request carrying both, as
        // payroll's does).
        // shortcut(QUAL-262): the Orchestrator's weekly pipeline evaluates with the compiled agreement config, not the dated configured one, so a published, position or local value does not reach it (R-8); upgrade when the pipeline retires (stage 2, S1-4)
        var config = StatsTid.SharedKernel.Config.CentralAgreementConfigs.TryGetConfig(agreementCode, okVersion);

        // 3. NORM_CHECK_37H
        var normResult = await CallRuleEvaluateAsync(client, new
        {
            ruleId = "NORM_CHECK_37H",
            profile,
            entries,
            periodStart,
            periodEnd,
            config
        }, ct);
        if (normResult is not null) allLineItems.Add(normResult);

        // 4. SUPPLEMENT_CALC
        var supplementResult = await CallRuleEvaluateAsync(client, new
        {
            ruleId = "SUPPLEMENT_CALC",
            profile,
            entries,
            periodStart,
            periodEnd,
            config
        }, ct);
        if (supplementResult is not null) allLineItems.Add(supplementResult);

        // 5. OVERTIME_CALC
        var overtimeResult = await CallRuleEvaluateAsync(client, new
        {
            ruleId = "OVERTIME_CALC",
            profile,
            entries,
            periodStart,
            periodEnd,
            config
        }, ct);
        if (overtimeResult is not null) allLineItems.Add(overtimeResult);

        // 6. ABSENCE_CALC
        var absenceResult = await CallAbsenceEvaluateAsync(client, new
        {
            profile,
            absences,
            periodStart,
            periodEnd
        }, ct);
        if (absenceResult is not null) allLineItems.Add(absenceResult);

        // 7. FLEX_BALANCE
        flexResult = await CallFlexEvaluateAsync(client, new
        {
            profile,
            entries,
            absences,
            periodStart,
            periodEnd,
            previousBalance = previousFlexBalance,
            config
        }, ct);

        return new WeeklyCalculationResult
        {
            EmployeeId = employeeId,
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            AgreementCode = agreementCode,
            OkVersion = okVersion,
            RuleResults = allLineItems,
            FlexBalance = flexResult,
            Success = true
        };
    }

    /// <summary>
    /// Guards a Backend data fetch (time-entries / absences). On a non-success HTTP status this
    /// logs the failure (dataset + employeeId + status + a bounded, secrets-free snippet of the
    /// response body) and THROWS — so the composite calculation is never assembled from an error
    /// body and reported as a completed success (QUAL-007).
    ///
    /// <para><b>Why throw, not return <c>Success=false</c>:</b> the sole caller,
    /// <see cref="OrchestratorControlLoop.ExecuteWeeklyCalculation"/>, marks the task
    /// <c>"completed"</c> UNCONDITIONALLY whenever <see cref="ExecuteAsync"/> returns — it never
    /// inspects <see cref="WeeklyCalculationResult.Success"/>. Only its <c>catch</c> block marks
    /// the task <c>"failed"</c>. So a thrown exception is the ONLY signal the caller treats as a
    /// failed fetch; returning <c>Success=false</c> would still be persisted as a completed calc,
    /// defeating the fix.</para>
    ///
    /// <para>The exception message becomes the caller's <c>task.ErrorMessage</c>. The body
    /// snippet is bounded so a large/unexpected error body is not dumped wholesale; the outbound
    /// bearer lives on the request (not the response), so no credential is echoed here.</para>
    /// </summary>
    private void EnsureBackendFetchSucceeded(
        HttpResponseMessage response, string body, string dataset, string employeeId)
    {
        if (response.IsSuccessStatusCode)
            return;

        var status = (int)response.StatusCode;
        _logger.LogWarning(
            "Weekly calculation Backend fetch failed: dataset={Dataset} employeeId={EmployeeId} status={Status} body={BodySnippet}",
            dataset, employeeId, status, Snippet(body));

        throw new HttpRequestException(
            $"Backend {dataset} fetch for employee {employeeId} failed with HTTP {status}: {Snippet(body)}",
            inner: null,
            statusCode: response.StatusCode);
    }

    /// <summary>Bounds a response body for safe logging / error surfacing (default 512 chars).</summary>
    private static string Snippet(string? body, int max = 512)
    {
        if (string.IsNullOrEmpty(body))
            return "(empty body)";
        return body.Length <= max ? body : string.Concat(body.AsSpan(0, max), "…(truncated)");
    }

    private async Task<object?> CallRuleEvaluateAsync(HttpClient client, object payload, CancellationToken ct)
    {
        try
        {
            var response = await client.PostAsJsonAsync($"{_ruleEngineUrl}/api/rules/evaluate", payload, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            return response.IsSuccessStatusCode ? JsonSerializer.Deserialize<object>(body) : null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Rule evaluate call failed");
            return null;
        }
    }

    private async Task<object?> CallAbsenceEvaluateAsync(HttpClient client, object payload, CancellationToken ct)
    {
        try
        {
            var response = await client.PostAsJsonAsync($"{_ruleEngineUrl}/api/rules/evaluate-absence", payload, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            return response.IsSuccessStatusCode ? JsonSerializer.Deserialize<object>(body) : null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Absence evaluate call failed");
            return null;
        }
    }

    private async Task<object?> CallFlexEvaluateAsync(HttpClient client, object payload, CancellationToken ct)
    {
        try
        {
            var response = await client.PostAsJsonAsync($"{_ruleEngineUrl}/api/rules/evaluate-flex", payload, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            return response.IsSuccessStatusCode ? JsonSerializer.Deserialize<object>(body) : null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Flex evaluate call failed");
            return null;
        }
    }
}

public sealed class WeeklyCalculationResult
{
    public required string EmployeeId { get; init; }
    public required string PeriodStart { get; init; }
    public required string PeriodEnd { get; init; }
    public required string AgreementCode { get; init; }
    public required string OkVersion { get; init; }
    public required List<object> RuleResults { get; init; }
    public object? FlexBalance { get; init; }
    public required bool Success { get; init; }
}
