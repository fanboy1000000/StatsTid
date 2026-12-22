using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.RuleEngine.Api.Contracts;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Models;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Payroll;
using StatsTid.Tools.DemoSeed.Generation;
using StatsTid.Tools.DemoSeed.Loading;
using Testcontainers.PostgreSql;

namespace StatsTid.Tests.Regression.PayPin;

/// <summary>
/// S148 / TASK-14800 (PIN-1) — builds one demo world end to end and returns the canonical text of the pay it produced.
///
/// <para>
/// <b>The path</b> (one Postgres database per world, because the generator's user ids are positional and its SQL inserts
/// with <c>ON CONFLICT DO NOTHING</c>, so a second world loaded into the first one's database would silently keep the
/// first world's users): (1) init.sql; (2) the world's generated structural SQL; (3) the in-process Backend host boots,
/// so its start-up seeders backfill the profile rows of the users that now exist, the order the composed stack runs in;
/// (4) the REAL <see cref="DemoLoader"/> loads the world through that host, its <see cref="ApiClient"/> built over the
/// host's handler (two signers, as the loader does them); (5) the in-process Payroll host, with the real Rule Engine
/// behind it, runs <c>/calculate-and-export</c> once for every month the loader approved; (6) the text is built.
/// </para>
///
/// <para>
/// <b>The clocks.</b> The Backend and Payroll hosts' <see cref="TimeProvider"/> is pinned to the world's reference date,
/// the day the demo is built for, so no host-side reading of "today" moves the text with the calendar. One reading is
/// not pinnable from here: <c>DemoLoader.SetProfilesAsync</c> stamps the part-time/position profile edits effective from
/// the machine's Copenhagen day (<c>TimeProvider.System</c>), which is always after both activity months, so the dated
/// profile payroll resolves for those months is the seeded one on any day this runs. JWT lifetimes read the system clock
/// and are not part of the output.
/// </para>
///
/// <para>Docker-gated by its users: CI-pending, never locally green.</para>
/// </summary>
internal static class DemoWorldPayRun
{
    private const string BaseUrl = "http://localhost";

    /// <summary>Runs the world. Fails (with the employee-month and what happened) before returning a text when a
    /// non-vacuity rule is broken; the text of a world that fails one is never produced.</summary>
    internal static async Task<string> RunAsync(PinnedWorld world)
    {
        var dataset = new DemoGenerator(PinnedWorld.Scale, world.Seed, world.ReferenceDate).Generate();
        var manifest = dataset.Manifest;
        var approved = manifest.Activity
            .Where(a => a.PeriodOutcome == "APPROVED")
            .OrderBy(a => a.EmployeeId, StringComparer.Ordinal)
            .ToList();

        // (c) the world holds at least three APPROVED months.
        if (approved.Count < PinnedWorld.MinApprovedMonths)
            Assert.Fail($"{world.File}: the world holds {approved.Count} APPROVED months at seed {world.Seed}; " +
                        $"the pin needs at least {PinnedWorld.MinApprovedMonths}.");

        await using var container = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDatabase("statstid_test")
            .WithUsername("statstid")
            .WithPassword("statstid_test")
            .Build();
        await container.StartAsync();
        var connectionString = container.GetConnectionString();

        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(connectionString);
        await ApplySqlAsync(connectionString, SqlEmitter.Emit(dataset));

        // (f) the world carries the S148 config-stage rows: the database, counted by the dataset's own ids, against counts
        // derived from the input (FAIL-006: an independent oracle). Before the host boots and the golden step, so a section
        // that was dropped or swallowed by ON CONFLICT DO NOTHING cannot let the pay text pass for the wrong reason.
        // S148 W7-15: (profiles = orgs x 3 agreements x 2 OK versions, customs = orgs x 3, HR facts = users + demo_admin).
        await AssertConfigStageRowsAsync(world, connectionString, dataset);

        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        DemoLoader.LoadResult load;
        await using (var backendBase = new StatsTidWebApplicationFactory(connectionString, withoutLeaverJob: true))
        await using (var backend = backendBase.WithFixedToday(world.ReferenceDate).WithWebHostBuilder(builder =>
                         builder.ConfigureTestServices(services =>
                             services.AddSingleton<IHttpClientFactory>(new RuleEngineStubFactory()))))
        {
            using (backend.CreateClient())
            {
                // The first CreateClient boots the host (its start-up seeders run here, over the world's users).
            }

            using var api = new ApiClient(BaseUrl, backend.Server.CreateHandler());
            load = await new DemoLoader(api, manifest, 200, _ => { }).LoadAsync(cts.Token);
        }

        // (e) the loader approved what the generator planned, and no month missed its outcome (FAIL-006).
        if (load.PeriodsApproved != approved.Count || load.PeriodOutcomeFailures != 0)
            Assert.Fail($"{world.File}: the loader approved {load.PeriodsApproved} months and reports " +
                        $"{load.PeriodOutcomeFailures} outcome failures; the manifest plans {approved.Count} APPROVED. " +
                        $"Warnings: {string.Join(" | ", load.Warnings.Take(10))}");

        var problems = new List<string>();
        var lines = new List<PayrollExportLine>();
        var calculated = 0;
        // The month's norm per employee-month, from the calculation answer (the record stores none).
        var norms = new Dictionary<(string Employee, int Year, int Month), decimal>();

        var skippedLines = new SkippedPayLineLog();

        await using (var payrollBase = new PayrollHostFactory(connectionString, new RuleRegistry().GetAll(), useRealRuleEngine: true))
        await using (var payroll = payrollBase.WithWebHostBuilder(builder =>
                         builder.ConfigureTestServices(services =>
                         {
                             services.AddSingleton<TimeProvider>(new FixedTimeProvider(world.ReferenceDate));
                             services.AddSingleton<ILoggerProvider>(skippedLines);
                         })))
        {
            using var client = payroll.CreateClient();
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", FlexLedgerHostFixture.MintGlobalAdminToken());

            foreach (var month in approved)
            {
                var start = new DateOnly(month.Year, month.Month, 1);
                var end = start.AddMonths(1).AddDays(-1);
                var body = new Dictionary<string, object?>
                {
                    ["profile"] = new EmploymentProfile
                    {
                        EmployeeId = month.EmployeeId,
                        AgreementCode = month.AgreementCode,
                        OkVersion = month.OkVersion,
                        EmploymentCategory = "Standard",
                        PartTimeFraction = 1.0m,
                        OrgId = month.OrgId,
                    },
                    ["entries"] = Array.Empty<TimeEntry>(),
                    ["absences"] = Array.Empty<AbsenceEntry>(),
                    ["periodStart"] = start,
                    ["periodEnd"] = end,
                };

                var response = await client.PostAsJsonAsync("/api/payroll/calculate-and-export", body, cts.Token);
                var json = await response.Content.ReadAsStringAsync(cts.Token);
                var label = $"{month.EmployeeId} {start:yyyy-MM}";

                // (a) any APPROVED month refused.
                if (response.StatusCode != HttpStatusCode.OK)
                {
                    problems.Add($"{label}: refused with {(int)response.StatusCode} (kind '{Kind(json)}'): {json}");
                    continue;
                }

                var result = FlexLedgerHostFixture.ReadResult(json);
                if (!result.Success)
                {
                    problems.Add($"{label}: answered 200 but not successful: {result.ErrorMessage}");
                    continue;
                }

                calculated++;

                // The month's norm: the answer's RuleResults holds ONE merged NORM_CHECK_37H row per month, and the figure
                // sits on it; none or two rows carrying it fails loudly (FAIL-006).
                var normRows = result.RuleResults
                    .Where(r => r.RuleId == "NORM_CHECK_37H" && r.NormHoursTotal is not null)
                    .ToList();
                if (normRows.Count != 1)
                    problems.Add($"{label}: {normRows.Count} NORM_CHECK_37H rows carry a norm; expected exactly 1");
                else
                    norms[(month.EmployeeId, month.Year, month.Month)] = normRows[0].NormHoursTotal!.Value;

                // (d) an APPROVED month yields at least one line.
                if (result.ExportLines.Count == 0)
                    problems.Add($"{label}: calculated and exported with no pay line");
                lines.AddRange(result.ExportLines);
            }

            // (g) payroll dropped no pay line for want of a pay code (AC-23): it only logs a warning when it does.
            problems.AddRange(skippedLines.Read(payroll.Services).Select(w => $"skipped pay line: {w}"));
        }

        // (b) the number calculated is not below the loader's.
        if (calculated < load.PeriodsApproved)
            problems.Add($"calculated {calculated} months, below the loader's {load.PeriodsApproved} approved");

        var records = AttachNorms(await ReadRecordsAsync(connectionString), norms);
        if (records.Count != calculated)
            problems.Add($"payroll_export_records holds {records.Count} rows for {calculated} calculated months");
        foreach (var withoutNorm in records.Where(x => x.ResultNorm is null))
            problems.Add($"{withoutNorm.EmployeeId} {withoutNorm.Year:D4}-{withoutNorm.Month:D2}: a record with no calculated month's norm");

        if (problems.Count > 0)
            Assert.Fail($"{world.File}: non-vacuity broken:\n" + string.Join("\n", problems));

        var activity = approved[0];
        var header = PayLineCanonicaliser.Header(
            PinnedWorld.Scale, world.ReferenceDate, activity.Year, activity.Month, world.Seed,
            approved.Count, load.PeriodsApproved, calculated, lines.Count);
        return PayLineCanonicaliser.Canonicalise(header, lines, records);
    }

    /// <summary>Golden present: compare, failing on the first differing line. Golden absent: fail with the capture.
    /// Never writes a file.</summary>
    internal static void AssertEqualsGolden(PinnedWorld world, string text)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "PayPin", "Golden", world.File);
        if (!File.Exists(path))
        {
            Assert.Fail(
                $"golden capture: {world.File} is absent. Commit the text between the markers, unchanged, as " +
                $"tests/StatsTid.Tests.Regression/PayPin/Golden/{world.File}.\n" +
                $"=====BEGIN GOLDEN {world.File}=====\n{text}=====END GOLDEN {world.File}=====");
        }

        // The owner's checkout converts line endings; the canonical text is LF.
        var expected = File.ReadAllText(path).Replace("\r\n", "\n");
        if (string.Equals(expected, text, StringComparison.Ordinal))
            return;

        var expectedLines = expected.Split('\n');
        var actualLines = text.Split('\n');
        var i = 0;
        while (i < expectedLines.Length && i < actualLines.Length && expectedLines[i] == actualLines[i])
            i++;
        Assert.Fail(
            $"{world.File}: the pay text differs from the golden, first at line {i + 1}.\n" +
            $"expected: {(i < expectedLines.Length ? expectedLines[i] : "<end of golden>")}\n" +
            $"actual:   {(i < actualLines.Length ? actualLines[i] : "<end of text>")}\n" +
            $"=====BEGIN ACTUAL {world.File}=====\n{text}=====END ACTUAL {world.File}=====");
    }

    private static async Task AssertConfigStageRowsAsync(PinnedWorld world, string connectionString, StatsTid.Tools.DemoSeed.Model.DemoDataset dataset)
    {
        var orgIds = dataset.Orgs.Select(o => o.OrgId).ToArray();
        var employeeIds = dataset.Users.Select(u => u.UserId).Append("demo_admin").ToArray();

        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();

        async Task<long> CountAsync(string sql, string[] ids)
        {
            // CA2100-justified (QUAL-073 ratchet): the three statements are the literals below, ids travel as a parameter.
#pragma warning disable CA2100
            await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
            cmd.Parameters.AddWithValue("ids", ids);
            return (long)(await cmd.ExecuteScalarAsync())!;
        }

        var checks = new (string Table, long Expected, long Actual)[]
        {
            ("local_agreement_profiles", orgIds.Length * 6L,
                await CountAsync("SELECT count(*) FROM local_agreement_profiles WHERE org_id = ANY(@ids)", orgIds)),
            ("customary_days", orgIds.Length * 3L,
                await CountAsync("SELECT count(*) FROM customary_days WHERE org_id = ANY(@ids)", orgIds)),
            ("employee_hr_facts", employeeIds.Length,
                await CountAsync("SELECT count(*) FROM employee_hr_facts WHERE employee_id = ANY(@ids)", employeeIds)),
        };

        foreach (var (table, expected, actual) in checks)
            if (expected != actual)
                Assert.Fail($"{world.File}: non-vacuity (f) broken: {table} holds {actual} rows for this world's ids; " +
                            $"the generated world has {expected}.");
    }

    private static async Task ApplySqlAsync(string connectionString, string sql)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        // CA2100-justified (QUAL-073 ratchet): the SQL is the demo generator's own output for a fixed seed, run on a
        // throwaway test database; no user input reaches it.
#pragma warning disable CA2100
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Joins each month's norm to its record by (employee, year, month); a record whose month has no norm keeps
    /// <c>ResultNorm</c> null (the caller fails loudly on it). Pure.
    /// </summary>
    internal static List<PayRecord> AttachNorms(
        IEnumerable<PayRecord> records, IReadOnlyDictionary<(string Employee, int Year, int Month), decimal> norms) =>
        records
            .Select(r => r with
            {
                ResultNorm = norms.TryGetValue((r.EmployeeId, r.Year, r.Month), out var norm) ? norm : null,
            })
            .ToList();

    /// <summary>
    /// Reads every record, each column by NAME so the order of the SELECT list cannot drift from the reader.
    /// <c>ResultNorm</c> is not a column: it stays null here and <see cref="AttachNorms"/> sets it.
    /// </summary>
    internal static async Task<List<PayRecord>> ReadRecordsAsync(string connectionString)
    {
        var records = new List<PayRecord>();
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT employee_id, year, month, opening_balance, closing_balance, balance_provenance, " +
            "flex_cap_state, flex_cap_removed_hours, flex_exit_kind, flex_exit_date, flex_exit_forfeited_hours, " +
            "flex_exit_deficit_hours, flex_minus_cap_breach_hours, flex_daily_cap_excess_hours, flex_membership_stretches " +
            "FROM payroll_export_records",
            conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        string? Str(string c) { var o = reader.GetOrdinal(c); return reader.IsDBNull(o) ? null : reader.GetString(o); }
        decimal? Dec(string c) { var o = reader.GetOrdinal(c); return reader.IsDBNull(o) ? null : reader.GetDecimal(o); }
        DateOnly? Day(string c) { var o = reader.GetOrdinal(c); return reader.IsDBNull(o) ? null : reader.GetFieldValue<DateOnly>(o); }
        while (await reader.ReadAsync())
        {
            records.Add(new PayRecord(
                reader.GetString(reader.GetOrdinal("employee_id")),
                reader.GetInt32(reader.GetOrdinal("year")),
                reader.GetInt32(reader.GetOrdinal("month")),
                Dec("opening_balance"),
                Dec("closing_balance"),
                Str("balance_provenance"),
                Str("flex_cap_state"),
                Dec("flex_cap_removed_hours"),
                Str("flex_exit_kind"),
                Day("flex_exit_date"),
                Dec("flex_exit_forfeited_hours"),
                Dec("flex_exit_deficit_hours"),
                Dec("flex_minus_cap_breach_hours"),
                Dec("flex_daily_cap_excess_hours"),
                Str("flex_membership_stretches"),
                ResultNorm: null));
        }
        return records;
    }

    private static string Kind(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var name in new[] { "kind", "error" })
                if (doc.RootElement.ValueKind == JsonValueKind.Object
                    && doc.RootElement.TryGetProperty(name, out var value))
                    return value.ToString();
        }
        catch (JsonException)
        {
            // not JSON: the body is in the message
        }
        return "?";
    }

    // The Backend's Skema save calls the Rule Engine's validate-entitlement over HTTP; this answers it with the real
    // EntitlementValidationRule, as the Skema-to-payroll scenario does (SickCodeVocabularyPayrollTests).
    private sealed class RuleEngineStubFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new RuleEngineStubHandler(), disposeHandler: false)
        {
            BaseAddress = new Uri("http://rule-engine:8080"),
        };
    }

    private sealed class RuleEngineStubHandler : HttpMessageHandler
    {
        private static readonly JsonSerializerOptions Camel = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? string.Empty;
            if (!path.EndsWith("/api/rules/validate-entitlement", StringComparison.Ordinal))
                return new HttpResponseMessage(HttpStatusCode.NotFound);

            var json = await request.Content!.ReadAsStringAsync(cancellationToken);
            var req = JsonSerializer.Deserialize<ValidateEntitlementRequest>(json, Camel)!;
            var result = EntitlementValidationRule.Evaluate(req);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    JsonSerializer.Serialize(result, Camel), Encoding.UTF8, "application/json"),
            };
        }
    }
}

/// <summary>
/// Counts the payroll host's "skipping line item" warnings. A pay line with no pay code is dropped from the export with
/// only that warning (<c>PeriodCalculationService.MapSegmentToExportLinesAsync</c>), so the log is the one place a
/// dropped line shows.
/// </summary>
internal sealed class SkippedPayLineLog : ILoggerProvider
{
    // shortcut(pending): the count matches the warning's text, so a reworded product warning would count zero; upgrade when
    // a skipped line stops being a log message (TASK-15220 refuses the calculation and removes this counter).
    private const string Marker = "skipping line item";

    private readonly ConcurrentQueue<string> _warnings = new();

    /// <summary>
    /// The skipped-line warnings so far. A zero proves nothing if the log is not reaching this provider, so this first
    /// takes the count, then sends one warning of that text through the host's own logger and fails unless exactly that
    /// one arrives. The probe is not part of the returned list.
    /// </summary>
    internal IReadOnlyList<string> Read(IServiceProvider hostServices)
    {
        var skipped = _warnings.ToList();
        hostServices.GetRequiredService<ILogger<PeriodCalculationService>>()
            .LogWarning("capture probe: {Marker}", Marker);
        var arrived = _warnings.Count - skipped.Count;
        if (arrived != 1)
            Assert.Fail($"the skipped-pay-line count cannot be trusted: a probe warning sent through the payroll " +
                        $"host's logger arrived {arrived} times; expected exactly 1.");
        return skipped;
    }

    public ILogger CreateLogger(string categoryName) => new Collector(_warnings);

    public void Dispose()
    {
    }

    private sealed class Collector(ConcurrentQueue<string> warnings) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var message = formatter(state, exception);
            if (IsEnabled(logLevel) && message.Contains(Marker, StringComparison.Ordinal))
                warnings.Enqueue(message);
        }
    }
}
