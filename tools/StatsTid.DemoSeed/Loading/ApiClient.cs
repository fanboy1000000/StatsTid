using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace StatsTid.Tools.DemoSeed.Loading;

/// <summary>
/// S84 / TASK-8403 — a thin typed HTTP wrapper over the live Backend API. Holds the bearer
/// token after login; exposes the handful of endpoints the loader drives. camelCase JSON
/// (the API default); DateOnly is serialized as ISO yyyy-MM-dd by sending pre-formatted strings.
/// </summary>
public sealed class ApiClient : IDisposable
{
    private readonly string _baseUrl;
    private readonly HttpMessageHandler? _handler;
    private readonly HttpClient _http;
    private string? _token;

    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    public ApiClient(string baseUrl)
    {
        _baseUrl = baseUrl;
        _http = new HttpClient { BaseAddress = new Uri(baseUrl), Timeout = TimeSpan.FromSeconds(120) };
    }

    /// <summary>
    /// A client over a caller-supplied handler (an in-process host's handler, for the pay-unchanged pin),
    /// with the same base address and timeout as <see cref="ApiClient(string)"/>. The handler belongs to the
    /// caller: no <see cref="ApiClient"/> disposes it, because the loader disposes its sibling clients at the
    /// end of every load while the caller keeps using its own client and the shared handler.
    /// </summary>
    public ApiClient(string baseUrl, HttpMessageHandler handler)
    {
        _baseUrl = baseUrl;
        _handler = handler;
        _http = new HttpClient(handler, disposeHandler: false)
        {
            BaseAddress = new Uri(baseUrl),
            Timeout = TimeSpan.FromSeconds(120),
        };
    }

    /// <summary>
    /// S147 / TASK-14704 (SEC-053, four-eyes) — a NEW, not-yet-authenticated client on the same API,
    /// for a second signer. The loader used to sign a month twice under one login (send, then approve
    /// or reject); the API now refuses the second signature from whoever made the first, so the
    /// manager act needs its own identity, and each identity needs its own bearer token — one
    /// <see cref="HttpClient"/> per login, because the token lives on the client's default headers.
    /// The caller logs it in and disposes it.
    /// </summary>
    public ApiClient CreateSibling() => _handler is null ? new(_baseUrl) : new(_baseUrl, _handler);

    public async Task LoginAsync(string username, string password, CancellationToken ct)
    {
        var resp = await _http.PostAsJsonAsync("/api/auth/login",
            new { username, password }, JsonOpts, ct);
        resp.EnsureSuccessStatusCode();
        var body = await resp.Content.ReadFromJsonAsync<LoginResp>(JsonOpts, ct)
                   ?? throw new InvalidOperationException("Login returned empty body");
        _token = body.Token;
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _token);
    }

    /// <summary>POST /api/admin/reporting-lines/import. Returns (statusCode, body).</summary>
    public Task<(HttpStatusCode Status, string Body)> ImportReportingLinesAsync(object payload, CancellationToken ct)
        => SendAsync(HttpMethod.Post, "/api/admin/reporting-lines/import", payload, null, ct);

    /// <summary>POST /api/admin/roles/grant.</summary>
    public Task<(HttpStatusCode Status, string Body)> GrantRoleAsync(object payload, CancellationToken ct)
        => SendAsync(HttpMethod.Post, "/api/admin/roles/grant", payload, null, ct);

    /// <summary>GET /api/admin/employee-profiles/{id} → (status, version-from-ETag, body).</summary>
    public async Task<(HttpStatusCode Status, long? Version, string Body)> GetEmployeeProfileAsync(string employeeId, CancellationToken ct)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, $"/api/admin/employee-profiles/{employeeId}");
        var resp = await _http.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        long? version = null;
        if (resp.Headers.ETag is { Tag: { } tag })
        {
            var trimmed = tag.Trim('"');
            if (long.TryParse(trimmed, out var v)) version = v;
        }
        return (resp.StatusCode, version, body);
    }

    /// <summary>PUT /api/admin/employee-profiles/{id} with If-Match: "version".</summary>
    public Task<(HttpStatusCode Status, string Body)> PutEmployeeProfileAsync(string employeeId, object payload, long ifMatchVersion, CancellationToken ct)
        => SendAsync(HttpMethod.Put, $"/api/admin/employee-profiles/{employeeId}", payload, $"\"{ifMatchVersion}\"", ct);

    /// <summary>POST /api/skema/{id}/save.</summary>
    public Task<(HttpStatusCode Status, string Body)> SkemaSaveAsync(string employeeId, object payload, CancellationToken ct)
        => SendAsync(HttpMethod.Post, $"/api/skema/{employeeId}/save", payload, null, ct);

    /// <summary>
    /// GET /api/skema/{id}/month?year=&amp;month= → (status, already-recorded row counts).
    ///
    /// <para>S127 — the probe now reports ALL THREE month collections, not just absences, because
    /// the loader writes all three. Until S145 the skema save APPENDED a fresh row per call, so a
    /// blind re-save doubled every allocation and left the month UNBALANCED against unchanged work
    /// time. Since S145 (TASK-14507) a Skema save REPLACES its cell (latest-wins per cell; the older
    /// row is kept, marked superseded), so a blind re-save no longer doubles any total or quota.
    /// The probe stays: it keeps a re-run from appending redundant events to the stream. The counts
    /// are of current rows only. Work time was already latest-wins (upsert under the outbox_id
    /// guard).</para>
    ///
    /// <para>A 409 <c>month_changing</c> means the month changed while it was being read, so the read is
    /// repeated, at most three times in all. After that the caller sees the 409, as any other failed
    /// probe.</para>
    /// </summary>
    public async Task<(HttpStatusCode Status, int AbsenceCount, int EntryCount, int WorkTimeCount)> GetSkemaMonthCountsAsync(
        string employeeId, int year, int month, CancellationToken ct)
    {
        var path = $"/api/skema/{employeeId}/month?year={year}&month={month}";
        var (status, body) = await SendAsync(HttpMethod.Get, path, null, null, ct);
        for (var reads = 1; reads < 3 && status == HttpStatusCode.Conflict && body.Contains("\"month_changing\""); reads++)
        {
            await Task.Delay(200, ct);
            (status, body) = await SendAsync(HttpMethod.Get, path, null, null, ct);
        }
        var absences = 0;
        var entries = 0;
        var workTime = 0;
        if (status == HttpStatusCode.OK)
        {
            try
            {
                using var doc = JsonDocument.Parse(body);
                absences = ArrayLength(doc.RootElement, "absences");
                entries = ArrayLength(doc.RootElement, "entries");
                workTime = ArrayLength(doc.RootElement, "workTime");
            }
            catch (JsonException) { /* leave 0 */ }
        }
        return (status, absences, entries, workTime);
    }

    private static int ArrayLength(JsonElement root, string property)
        => root.TryGetProperty(property, out var el) && el.ValueKind == JsonValueKind.Array
            ? el.GetArrayLength()
            : 0;

    /// <summary>
    /// S127 / TASK-12701b — POST /api/approval/send → (status, periodId and version from the body). The
    /// version is the month as it was sent: what approve and reject must name (ADR-019).
    ///
    /// <para>Replaces the retired <c>POST /api/approval/submit</c> (TASK-12703). The body is
    /// MONTH-KEYED — <c>{employeeId, year, month}</c> and nothing else. The five fields the old
    /// request carried are deliberately NOT sent because the server is the authority on all five:
    /// <c>periodStart</c>/<c>periodEnd</c> are derived from (year, month), and
    /// <c>orgId</c>/<c>agreementCode</c>/<c>okVersion</c> are resolved in the command. Sending them
    /// would not be ignored-but-harmless — the manifest's stored <c>orgId</c>/<c>agreementCode</c>/
    /// <c>okVersion</c> are generation-time values, and a caller-supplied dimension is exactly the
    /// P4 correctness hole the send command closed.</para>
    ///
    /// <para>Outcomes the loader must distinguish: 200 (sent, row now EMPLOYEE_APPROVED),
    /// 409 (already past a sendable source state — the idempotent re-run path), 422 (coverage or
    /// allocation refused the month — a REAL failure of the seeded world, never a skip).</para>
    /// </summary>
    public async Task<(HttpStatusCode Status, Guid? PeriodId, long? Version, string Body)> SendPeriodAsync(
        string employeeId, int year, int month, CancellationToken ct)
    {
        var (status, body) = await SendAsync(HttpMethod.Post, "/api/approval/send",
            new { employeeId, year, month }, null, ct);
        Guid? periodId = null;
        long? version = null;
        if (status == HttpStatusCode.OK)
        {
            try
            {
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("periodId", out var pid) && pid.TryGetGuid(out var g))
                    periodId = g;
                version = VersionOf(doc.RootElement);
            }
            catch (JsonException) { /* leave null */ }
        }
        return (status, periodId, version, body);
    }

    private static long? VersionOf(JsonElement month)
        => month.TryGetProperty("version", out var el) && el.TryGetInt64(out var version) ? version : null;

    /// <summary>
    /// S128 / TASK-12802 — GET /api/approval/by-month?year=&amp;month= → (status, employeeId →
    /// observed period, raw body). The period-stage idempotency probe: under the demo GLOBAL_ADMIN
    /// the endpoint returns EVERY period for the month (bare array of the shared
    /// pending/by-month element), so ONE call covers the whole manifest month and lets
    /// <see cref="PeriodLoadPlanner"/> plan zero writes for rows already in their target state —
    /// the fix for the re-send/re-reject event pollution on re-runs (S127 FU-C).
    ///
    /// <para>On a non-200 the map is EMPTY, never null — the loader falls back to plan-as-fresh,
    /// where the send's 409 branch remains the safety net (pre-S128 behaviour).</para>
    /// </summary>
    public async Task<(HttpStatusCode Status, Dictionary<string, PeriodLoadPlanner.ObservedPeriod> Periods, string Body)>
        GetPeriodsByMonthAsync(int year, int month, CancellationToken ct)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, $"/api/approval/by-month?year={year}&month={month}");
        var resp = await _http.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        var periods = new Dictionary<string, PeriodLoadPlanner.ObservedPeriod>(StringComparer.Ordinal);
        if (resp.StatusCode == HttpStatusCode.OK)
        {
            try
            {
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in doc.RootElement.EnumerateArray())
                    {
                        if (!el.TryGetProperty("employeeId", out var emp) || emp.GetString() is not { } employeeId)
                            continue;
                        if (!el.TryGetProperty("periodId", out var pid) || !pid.TryGetGuid(out var periodId))
                            continue;
                        if (!el.TryGetProperty("status", out var st) || st.GetString() is not { } status)
                            continue;
                        // The (employee, period_start, period_end) unique key means one row per
                        // employee for a monthly period; last-wins is a harmless tiebreak.
                        periods[employeeId] = new PeriodLoadPlanner.ObservedPeriod(periodId, status, VersionOf(el));
                    }
                }
            }
            catch (JsonException) { /* leave empty — the loader treats it as probe-failed */ }
        }
        return (resp.StatusCode, periods, body);
    }

    /// <summary>POST /api/approval/{id}/approve with If-Match: "version" — the version the caller saw. An
    /// older one is refused with 412, a missing one with 428.</summary>
    public Task<(HttpStatusCode Status, string Body)> ApprovePeriodAsync(Guid periodId, long ifMatchVersion, CancellationToken ct)
        => SendAsync(HttpMethod.Post, $"/api/approval/{periodId}/approve", new { }, $"\"{ifMatchVersion}\"", ct);

    /// <summary>POST /api/approval/{id}/reject with If-Match: "version", as for approve.</summary>
    public Task<(HttpStatusCode Status, string Body)> RejectPeriodAsync(Guid periodId, string reason, long ifMatchVersion, CancellationToken ct)
        => SendAsync(HttpMethod.Post, $"/api/approval/{periodId}/reject", new { reason }, $"\"{ifMatchVersion}\"", ct);

    /// <summary>GET /api/admin/reporting-lines/{managerId}/vikar — used as the idempotency probe.</summary>
    public async Task<(HttpStatusCode Status, string Body)> GetVikarAsync(string managerId, CancellationToken ct)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, $"/api/admin/reporting-lines/{managerId}/vikar");
        var resp = await _http.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        return (resp.StatusCode, body);
    }

    /// <summary>POST /api/admin/reporting-lines/{managerId}/vikar.</summary>
    public Task<(HttpStatusCode Status, string Body)> CreateVikarAsync(string managerId, object payload, CancellationToken ct)
        => SendAsync(HttpMethod.Post, $"/api/admin/reporting-lines/{managerId}/vikar", payload, null, ct);

    // ── S114 / TASK-11400 — the unit-spine surface (units → homing → leaders, canonical order) ──

    /// <summary>GET /api/admin/units/forest — the stage-(a) existence probe (envelope { forest: [...] }).</summary>
    public async Task<(HttpStatusCode Status, string Body)> GetUnitsForestAsync(CancellationToken ct)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "/api/admin/units/forest");
        var resp = await _http.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        return (resp.StatusCode, body);
    }

    /// <summary>POST /api/admin/units — create one unit (201 body carries the SERVER GUID).</summary>
    public Task<(HttpStatusCode Status, string Body)> CreateUnitAsync(object payload, CancellationToken ct)
        => SendAsync(HttpMethod.Post, "/api/admin/units", payload, null, ct);

    /// <summary>GET /api/admin/reporting-lines/tree/{organisationId}/medarbejdere — the unit-tagged
    /// roster (per-person <c>unitId</c>): the stage-(b) already-homed probe.</summary>
    public async Task<(HttpStatusCode Status, string Body)> GetRosterAsync(string organisationId, CancellationToken ct)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, $"/api/admin/reporting-lines/tree/{organisationId}/medarbejdere");
        var resp = await _http.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        return (resp.StatusCode, body);
    }

    /// <summary>GET /api/admin/users/{userId} → (status, users-row version FROM THE ETag, body).
    /// The FETCHED version feeds the homing PUT's If-Match (never a blanket "1").</summary>
    public async Task<(HttpStatusCode Status, long? Version, string Body)> GetUserAsync(string userId, CancellationToken ct)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, $"/api/admin/users/{userId}");
        var resp = await _http.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        long? version = null;
        if (resp.Headers.ETag is { Tag: { } tag } && long.TryParse(tag.Trim('"'), out var v))
            version = v;
        return (resp.StatusCode, version, body);
    }

    /// <summary>PUT /api/admin/users/{userId}/unit with If-Match: "version" — the SAME-Organisation
    /// unit-assign (homing).</summary>
    public Task<(HttpStatusCode Status, string Body)> PutUserUnitAsync(string userId, object payload, long ifMatchVersion, CancellationToken ct)
        => SendAsync(HttpMethod.Put, $"/api/admin/users/{userId}/unit", payload, $"\"{ifMatchVersion}\"", ct);

    /// <summary>POST /api/admin/units/{unitId}/leaders — designate (200 whether fresh or already
    /// designated; 422s a NON-member, which is why homing must fully precede).</summary>
    public Task<(HttpStatusCode Status, string Body)> DesignateUnitLeaderAsync(Guid unitId, object payload, CancellationToken ct)
        => SendAsync(HttpMethod.Post, $"/api/admin/units/{unitId}/leaders", payload, null, ct);

    private async Task<(HttpStatusCode, string)> SendAsync(HttpMethod method, string path, object? payload, string? ifMatch, CancellationToken ct)
    {
        var req = new HttpRequestMessage(method, path);
        if (payload is not null)
            req.Content = JsonContent.Create(payload, options: JsonOpts);
        if (ifMatch is not null)
            req.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        var resp = await _http.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        return (resp.StatusCode, body);
    }

    public void Dispose() => _http.Dispose();

    private sealed record LoginResp(string Token);
}
