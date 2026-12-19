using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Models;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S150 / TASK-15043-T - the two-host world of the flex-recording facts (<c>OkTransitionFlexChainTests</c>,
/// <c>FlexCapOutcomeTests</c>, <c>SchemeExitTests</c>, <c>SchemeExitPlacementTests</c>, <c>LeaverFlexTests</c>,
/// <c>PayrollExportEventMirrorTests</c>, <c>ClockTimeCustomRefusalTests</c>, <c>MembershipCutPayLinesTests</c>, and
/// TASK-15044-T's <c>StaleMonthWalkTests</c>, and TASK-15081's <c>PinWideningFixtureTests</c>): the REAL
/// Backend host, for the three production writers, and the REAL Payroll host with the REAL Rule Engine
/// (<see cref="FlexLedgerHostFixture.RealEngineHost"/>), both on the fixture's one database with the full <c>init.sql</c>.
///
/// <para>
/// <b>How each input is set.</b> Through its production writer: the institution's flex settings and office hours through
/// the profile writer (<c>PUT /api/config/{org}/profile/HK/{ok}</c>), customary days through the customs writer
/// (<c>POST /api/config/{org}/customary-days</c>), flex membership through the HR-facts writer
/// (<c>PUT /api/admin/employees/{id}/hr-facts</c>). By SQL, as every payroll host fact does (<c>FlexLedgerHostFixture</c>,
/// <c>SkemaPayrollScenario</c>), the rest: the person (<see cref="RegressionSeed"/>), the employment window (no writer
/// in these hosts' scope sets <c>users.employment_*_date</c> alone), the worked hours (raw projection rows: payroll reads
/// its own hours), the approval periods, and an opening other than 0 as a seeded prior ledger record
/// (<see cref="FlexLedgerSeed"/>, its stretches that month's true history).
/// </para>
///
/// <para>
/// <b>Isolation.</b> Each person gets their OWN organisation, because a local profile and the customs are keyed by
/// organisation: no fact reads another's settings. Docker-gated by its users: <b>CI-pending</b>, never locally green.
/// </para>
/// </summary>
internal sealed class FlexRecordingWorld : IAsyncDisposable
{
    private static long _outboxSeq = 150_430_000;

    private readonly FlexLedgerHostFixture _fx;
    private readonly StatsTidWebApplicationFactory _backend;
    private readonly HttpClient _admin;
    private readonly Dictionary<string, long> _factsVersion = new(StringComparer.Ordinal);

    private FlexRecordingWorld(FlexLedgerHostFixture fx, StatsTidWebApplicationFactory backend, HttpClient admin)
    {
        _fx = fx;
        _backend = backend;
        _admin = admin;
    }

    internal FlexLedgerHostFixture Fx => _fx;

    internal static FlexRecordingWorld Create(FlexLedgerHostFixture fx)
    {
        var backend = new StatsTidWebApplicationFactory(fx.ConnectionString, withoutLeaverJob: true);
        _ = backend.CreateClient(); // boot the seeders before any person is seeded (PAT-008)
        var admin = backend.CreateClient();
        admin.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", FlexLedgerHostFixture.MintGlobalAdminToken());
        return new FlexRecordingWorld(fx, backend, admin);
    }

    public ValueTask DisposeAsync()
    {
        _admin.Dispose();
        _backend.Dispose();
        return ValueTask.CompletedTask;
    }

    // ═════════════════════════════════════════════════════════════════════
    // People
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>One person (HK, fraction 1.0) in an organisation of their own.</summary>
    internal sealed record Person(string EmployeeId, string OrgId);

    internal async Task<Person> NewPersonAsync(DateOnly? employmentStart = null, DateOnly? employmentEnd = null)
    {
        var tag = Guid.NewGuid().ToString("N")[..10];
        var person = new Person("EMP-T43-" + tag, "STY_T43_" + tag.ToUpperInvariant());
        await using (var conn = _fx.Db.Create())
        {
            await conn.OpenAsync();
            await RegressionSeed.SeedEmployeeAsync(conn, person.EmployeeId, person.OrgId, "HK", "OK26", partTimeFraction: 1.0m);
        }
        if (employmentStart is not null || employmentEnd is not null)
            await SetEmploymentWindowAsync(person, employmentStart, employmentEnd);
        return person;
    }

    /// <summary>The employment window by SQL (the harness pattern of <c>FlexLedgerHostFixture.SetEmploymentWindowAsync</c>).</summary>
    internal Task SetEmploymentWindowAsync(Person person, DateOnly? start, DateOnly? end) =>
        ExecAsync(
            "UPDATE users SET employment_start_date = @s, employment_end_date = @e WHERE user_id = @id",
            ("s", (object?)start ?? DBNull.Value), ("e", (object?)end ?? DBNull.Value), ("id", person.EmployeeId));

    // ═════════════════════════════════════════════════════════════════════
    // The three production writers (Backend host)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// The first save of the person's organisation's HK local profile for <paramref name="okVersion"/> through the profile
    /// writer, with the settings given (camelCase members of <c>ProfileSaveRequest</c>); asserts 200.
    /// </summary>
    internal async Task SaveProfileAsync(Person person, string okVersion, DateOnly effectiveFrom, IDictionary<string, object?>? settings = null)
    {
        var body = new Dictionary<string, object?>(settings ?? new Dictionary<string, object?>())
        {
            ["effectiveFrom"] = Iso(effectiveFrom),
        };
        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/config/{person.OrgId}/profile/HK/{okVersion}")
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.TryAddWithoutValidation("If-None-Match", "*");
        using var response = await _admin.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"profile save {okVersion}: expected 200, got {(int)response.StatusCode}: {text}");
    }

    /// <summary>A customary day of the person's organisation through the customs writer; asserts 201.</summary>
    internal async Task AddCustomAsync(Person person, object body)
    {
        using var response = await _admin.PostAsJsonAsync($"/api/config/{person.OrgId}/customary-days", body);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created, $"customary day: expected 201, got {(int)response.StatusCode}: {text}");
    }

    // S150 R-D68 (TASK-15051-T): the customs and profile writers' answers as they are, for the facts that pin a refusal
    // (RQ-g) or that change a profile that already exists. Each helper only sends; the fact judges the answer.

    /// <summary>A customary day of the person's organisation through the customs writer; the answer, whatever it is.</summary>
    internal async Task<(HttpStatusCode Status, string Body)> TryAddCustomAsync(Person person, object body)
    {
        using var response = await _admin.PostAsJsonAsync($"/api/config/{person.OrgId}/customary-days", body);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    /// <summary>One of the customs writer's lifecycle routes (<c>withdraw</c>, <c>reinstate</c>) for one custom; the answer, whatever it is.</summary>
    internal async Task<(HttpStatusCode Status, string Body)> PostCustomRouteAsync(Person person, Guid customId, string route, object body)
    {
        using var response = await _admin.PostAsJsonAsync($"/api/config/{person.OrgId}/customary-days/{customId}/{route}", body);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    /// <summary>
    /// The person's organisation's HK local profile for <paramref name="okVersion"/> saved again, <c>If-Match</c> the version the
    /// last save answered (<paramref name="ifMatchVersion"/>); the answer and, on a 200, the version it answered.
    /// </summary>
    internal async Task<(HttpStatusCode Status, string Body, long? Version)> TrySaveProfileAsync(
        Person person, string okVersion, DateOnly effectiveFrom, IDictionary<string, object?> settings, long? ifMatchVersion)
    {
        var body = new Dictionary<string, object?>(settings) { ["effectiveFrom"] = Iso(effectiveFrom) };
        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/config/{person.OrgId}/profile/HK/{okVersion}")
        {
            Content = JsonContent.Create(body),
        };
        if (ifMatchVersion is { } v)
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{v}\"");
        else
            request.Headers.TryAddWithoutValidation("If-None-Match", "*");
        using var response = await _admin.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        long? version = response.StatusCode == HttpStatusCode.OK && response.Headers.ETag is { } etag
            ? long.Parse(etag.Tag.Trim('"'), CultureInfo.InvariantCulture)
            : null;
        return (response.StatusCode, text, version);
    }

    /// <summary>The version of the person's organisation's open HK profile for <paramref name="okVersion"/>, read by SQL.</summary>
    internal async Task<long> OpenProfileVersionAsync(Person person, string okVersion)
    {
        await using var conn = _fx.Db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT version FROM local_agreement_profiles WHERE org_id = @o AND agreement_code = 'HK' AND ok_version = @ok AND effective_to IS NULL", conn);
        cmd.Parameters.AddWithValue("o", person.OrgId);
        cmd.Parameters.AddWithValue("ok", okVersion);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// One HR-facts save of the person's flex membership from <paramref name="from"/> through the HR-facts writer: the
    /// first with <c>If-None-Match: *</c>, each later one with <c>If-Match</c> the version the previous answered; asserts
    /// 200. Saves are made in date order (the writer never dates a save before the open row). Both values are saved as
    /// sent: <paramref name="onFlexScheme"/> null is "not recorded" (resolved as on), and <paramref name="overtimeRegime"/>
    /// (HK allows <c>OVERTIME</c> or <c>EXEMPT</c>) null is "not recorded".
    /// </summary>
    // S150 R-D62: the regime and a null membership answer, for TASK-15044-T's R5 facts (a regime-only row, null to on).
    internal async Task SaveMembershipAsync(Person person, DateOnly from, bool? onFlexScheme, string? overtimeRegime = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/admin/employees/{person.EmployeeId}/hr-facts")
        {
            Content = JsonContent.Create(new { effectiveFrom = Iso(from), onFlexScheme, overtimeRegime }),
        };
        if (_factsVersion.TryGetValue(person.EmployeeId, out var version))
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        else
            request.Headers.TryAddWithoutValidation("If-None-Match", "*");
        using var response = await _admin.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK,
            $"HR facts {What(onFlexScheme)} (regime {overtimeRegime ?? "not recorded"}) from {Iso(from)}: expected 200, got {(int)response.StatusCode}: {text}");
        _factsVersion[person.EmployeeId] = long.Parse(response.Headers.ETag!.Tag.Trim('"'), CultureInfo.InvariantCulture);
    }

    private static string What(bool? onFlexScheme) => onFlexScheme is { } on ? (on ? "on" : "off") : "not recorded";

    // ═════════════════════════════════════════════════════════════════════
    // SQL seeds (the payroll host facts' pattern)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Worked hours on every weekday of [<paramref name="from"/>, <paramref name="to"/>] except <paramref name="skip"/>:
    /// 7.40, or the day's entry in <paramref name="hours"/> (a raw projection row each).
    /// </summary>
    internal async Task SeedWeekdaysAsync(
        Person person, DateOnly from, DateOnly to, IReadOnlyDictionary<DateOnly, decimal>? hours = null,
        IReadOnlyCollection<DateOnly>? skip = null)
    {
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || (skip?.Contains(d) ?? false))
                continue;
            await SeedHoursAsync(person, d, hours is not null && hours.TryGetValue(d, out var h) ? h : 7.4m);
        }
    }

    internal Task SeedHoursAsync(Person person, DateOnly date, decimal hours) =>
        ExecAsync(
            """
            INSERT INTO time_entries_projection
                (event_id, employee_id, date, hours, agreement_code, ok_version,
                 voluntary_unsocial_hours, occurred_at, outbox_id)
            VALUES (gen_random_uuid(), @emp, @date, @hours, 'HK', @ok, FALSE, NOW(), @outbox)
            """,
            ("emp", person.EmployeeId), ("date", date), ("hours", hours),
            ("ok", date < new DateOnly(2026, 4, 1) ? "OK24" : "OK26"),
            ("outbox", Interlocked.Increment(ref _outboxSeq)));

    /// <summary>A late change of one day's worked hours (the projection row rewritten by SQL: the "corrected later" state a
    /// correction starts from, the pattern of <c>FlexCapCrossingTests</c>' late save).</summary>
    internal Task ChangeHoursAsync(Person person, DateOnly date, decimal hours) =>
        ExecAsync(
            "UPDATE time_entries_projection SET hours = @h WHERE employee_id = @e AND date = @d",
            ("h", hours), ("e", person.EmployeeId), ("d", date));

    /// <summary>The person's HR worklist rows as (kind, year, month, the trigger kinds), ordered by kind, year, month.</summary>
    internal async Task<IReadOnlyList<(string Kind, int? Year, int? Month, string[] Triggers)>> WorklistAsync(Person person)
    {
        await using var conn = _fx.Db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT kind, year, month, triggers::text FROM hr_backdate_worklist WHERE employee_id = @e ORDER BY kind, year, month", conn);
        cmd.Parameters.AddWithValue("e", person.EmployeeId);
        var rows = new List<(string, int?, int?, string[])>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            using var triggers = JsonDocument.Parse(r.GetString(3));
            rows.Add((r.GetString(0), r.IsDBNull(1) ? null : r.GetInt32(1), r.IsDBNull(2) ? null : r.GetInt32(2),
                triggers.RootElement.EnumerateArray().Select(t => t.GetProperty("kind").GetString()!).ToArray()));
        }
        return rows;
    }

    /// <summary>An APPROVED monthly approval period for the whole calendar month of <paramref name="month"/>.</summary>
    internal Task ApproveMonthAsync(Person person, DateOnly month) =>
        ExecAsync(
            """
            INSERT INTO approval_periods (
                period_id, employee_id, org_id, period_start, period_end, period_type, status,
                submitted_at, submitted_by, approved_by, approved_at, agreement_code, ok_version)
            VALUES (
                gen_random_uuid(), @emp, @org, @start, @end, 'MONTHLY', 'APPROVED',
                NOW(), @emp, 'ROOT-S146', NOW(), 'HK', @ok)
            """,
            ("emp", person.EmployeeId), ("org", person.OrgId),
            ("start", MonthStart(month)), ("end", MonthEnd(month)),
            ("ok", MonthStart(month) < new DateOnly(2026, 4, 1) ? "OK24" : "OK26"));

    /// <summary>A seeded prior ledger record (<see cref="FlexLedgerSeed"/>), the month wholly on the scheme.</summary>
    internal Task SeedLedgerMonthAsync(Person person, DateOnly month, decimal closing) =>
        FlexLedgerSeed.SeedAsync(
            _fx.ConnectionString, person.EmployeeId, MonthStart(month), closing,
            stretches: FlexLedgerSeed.DefaultStretches(month));

    // ═════════════════════════════════════════════════════════════════════
    // The manager's flex-cap exception (TASK-15060's route; TASK-15061-T)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>An ACTIVE exception for the person and calendar month through the production route (<c>POST /api/flex-cap-exceptions/{id}</c>,
    /// the GlobalAdmin caller); asserts 201.</summary>
    internal async Task GrantExceptionAsync(Person person, DateOnly month)
    {
        using var response = await _admin.PostAsJsonAsync(
            $"/api/flex-cap-exceptions/{person.EmployeeId}", new { year = month.Year, month = month.Month });
        Assert.True(response.StatusCode == HttpStatusCode.Created,
            $"the exception for {month:yyyy-MM}: expected 201, got {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    }

    /// <summary>The newest stored proof of the person's month as (piece from, piece to, the piece's <c>flexCapException</c> JSON text or null when
    /// the key is absent), in stored order: <c>segment_manifests.plan_inputs_jsonb.pieces</c>.</summary>
    internal async Task<IReadOnlyList<(string From, string To, string? Exception)>> FrozenPiecesAsync(Person person, DateOnly month)
    {
        await using var conn = _fx.Db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT plan_inputs_jsonb::text FROM segment_manifests WHERE employee_id = @e AND period_start = @s ORDER BY created_at DESC LIMIT 1", conn);
        cmd.Parameters.AddWithValue("e", person.EmployeeId);
        cmd.Parameters.AddWithValue("s", MonthStart(month));
        var json = (string?)await cmd.ExecuteScalarAsync();
        Assert.NotNull(json);
        using var doc = JsonDocument.Parse(json!);
        return doc.RootElement.GetProperty("pieces").EnumerateArray()
            .Select(p => (p.GetProperty("from").GetString()!, p.GetProperty("to").GetString()!,
                p.TryGetProperty("flexCapException", out var e) ? e.GetRawText() : null))
            .ToList();
    }

    // ═════════════════════════════════════════════════════════════════════
    // Payroll (Payroll host, the real Rule Engine)
    // ═════════════════════════════════════════════════════════════════════

    internal Task<(HttpStatusCode Status, string Json)> ExportAsync(Person person, DateOnly month) =>
        _fx.PostAsync("/api/payroll/calculate-and-export", Body(person, month), realEngine: true);

    internal Task<(HttpStatusCode Status, string Json)> RecalculateAsync(Person person, DateOnly month)
    {
        var body = Body(person, month);
        body["reason"] = "S150 TASK-15043-T flex-recording fact";
        body["idempotencyToken"] = Guid.NewGuid();
        return _fx.PostAsync("/api/payroll/recalculate", body, realEngine: true);
    }

    private static Dictionary<string, object?> Body(Person person, DateOnly month) => new()
    {
        ["profile"] = new EmploymentProfile
        {
            EmployeeId = person.EmployeeId,
            AgreementCode = "HK",
            OkVersion = MonthStart(month) < new DateOnly(2026, 4, 1) ? "OK24" : "OK26",
            EmploymentCategory = "Standard",
            PartTimeFraction = 1.0m,
            OrgId = person.OrgId,
        },
        ["entries"] = Array.Empty<TimeEntry>(),
        ["absences"] = Array.Empty<AbsenceEntry>(),
        ["periodStart"] = MonthStart(month),
        ["periodEnd"] = MonthEnd(month),
    };

    /// <summary>Asserts 200 and reads the calculation result.</summary>
    internal static PeriodCalculationResult Ok((HttpStatusCode Status, string Json) response, string what)
    {
        Assert.True(response.Status == HttpStatusCode.OK, $"{what}: expected 200, got {(int)response.Status}: {response.Json}");
        return FlexLedgerHostFixture.ReadResult(response.Json);
    }

    /// <summary>Asserts 200 and reads the correction result.</summary>
    internal static RetroactiveCorrectionResult OkCorrection((HttpStatusCode Status, string Json) response, string what)
    {
        Assert.True(response.Status == HttpStatusCode.OK, $"{what}: expected 200, got {(int)response.Status}: {response.Json}");
        return FlexLedgerHostFixture.ReadCorrection(response.Json);
    }

    // ═════════════════════════════════════════════════════════════════════
    // Reads
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>One month's record: the balances and the nine flex columns, read back by SQL.</summary>
    internal sealed record FlexRecord(
        decimal? Opening, decimal? Closing, string? Provenance,
        string? CapState, decimal? CapRemovedHours,
        string? ExitKind, DateOnly? ExitDate, decimal? ExitForfeitedHours, decimal? ExitDeficitHours,
        decimal? MinusCapBreachHours, decimal? DailyCapExcessHours, string? Stretches,
        string CurrentLinesJson)
    {
        public IReadOnlyList<PayrollExportLine> CurrentLines => PayrollExportManifest.Deserialize(CurrentLinesJson);
    }

    internal async Task<FlexRecord> RequireRecordAsync(Person person, DateOnly month)
    {
        await using var conn = _fx.Db.Create();
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT opening_balance, closing_balance, balance_provenance,
                   flex_cap_state, flex_cap_removed_hours, flex_exit_kind, flex_exit_date,
                   flex_exit_forfeited_hours, flex_exit_deficit_hours, flex_minus_cap_breach_hours,
                   flex_daily_cap_excess_hours, flex_membership_stretches, current_effective_lines::text
            FROM payroll_export_records WHERE employee_id = @e AND year = @y AND month = @m
            """, conn);
        cmd.Parameters.AddWithValue("e", person.EmployeeId);
        cmd.Parameters.AddWithValue("y", month.Year);
        cmd.Parameters.AddWithValue("m", month.Month);
        await using var r = await cmd.ExecuteReaderAsync();
        Assert.True(await r.ReadAsync(), $"expected a payroll_export_records row for {person.EmployeeId} {month:yyyy-MM}");
        return new FlexRecord(
            Dec(r, 0), Dec(r, 1), Text(r, 2), Text(r, 3), Dec(r, 4), Text(r, 5),
            r.IsDBNull(6) ? null : r.GetFieldValue<DateOnly>(6),
            Dec(r, 7), Dec(r, 8), Dec(r, 9), Dec(r, 10), Text(r, 11), r.GetString(12));

        static decimal? Dec(NpgsqlDataReader reader, int i) => reader.IsDBNull(i) ? null : reader.GetDecimal(i);
        static string? Text(NpgsqlDataReader reader, int i) => reader.IsDBNull(i) ? null : reader.GetString(i);
    }

    /// <summary>The <c>PayrollExportGenerated</c> payload of the person's month (exactly one).</summary>
    internal async Task<JsonElement> ExportEventAsync(Person person, DateOnly month)
    {
        var payloads = await PayloadsAsync(
            """
            SELECT event_payload::text FROM outbox_events
            WHERE stream_id = @s AND event_type = 'PayrollExportGenerated'
              AND (event_payload ->> 'year')::int = @y AND (event_payload ->> 'month')::int = @m
            ORDER BY outbox_id
            """, ("s", $"employee-{person.EmployeeId}"), ("y", month.Year), ("m", month.Month));
        return Assert.Single(payloads);
    }

    /// <summary>The newest <c>RetroactiveCorrectionRequested</c> payload of the person's month.</summary>
    internal async Task<JsonElement> LatestCorrectionEventAsync(Person person, DateOnly month)
    {
        var payloads = await PayloadsAsync(
            """
            SELECT event_payload::text FROM outbox_events
            WHERE stream_id LIKE @s AND event_type = 'RetroactiveCorrectionRequested'
              AND event_payload ->> 'originalPeriodStart' = @start
            ORDER BY outbox_id
            """, ("s", $"retro-correction-{person.EmployeeId}-%"), ("start", Iso(MonthStart(month))));
        Assert.NotEmpty(payloads);
        return payloads[^1];
    }

    internal Task<int> CountAsync(string sql, params (string Name, object Value)[] parameters) =>
        _fx.CountAsync(sql, parameters);

    /// <summary>
    /// A month's flex figures as one value, so a fact states every one of them and a failure prints both sides: the
    /// balances, the cap outcome, the last exit and the two exit sums, the breach, the daily excess and the stretches.
    /// </summary>
    internal sealed record Flex(
        decimal? Opening, decimal? Closing, string? Provenance, string? CapState, decimal? Removed,
        string? ExitKind, DateOnly? ExitDate, decimal? Forfeited, decimal? Deficit, decimal? Breach, decimal? Excess,
        string? Stretches);

    internal static Flex Of(FlexRecord r) => new(
        r.Opening, r.Closing, r.Provenance, r.CapState, r.CapRemovedHours, r.ExitKind, r.ExitDate,
        r.ExitForfeitedHours, r.ExitDeficitHours, r.MinusCapBreachHours, r.DailyCapExcessHours, r.Stretches);

    internal static Flex Of(PeriodCalculationResult r) => new(
        r.OpeningFlexBalance, r.ClosingFlexBalance, r.FlexProvenance, r.CapState, r.CapRemovedHours, r.LastExitKind,
        r.LastExitDate, r.ExitForfeitedHours, r.ExitDeficitHours, r.MinusCapBreachHours, r.DailyCapExcessHours,
        r.FlexMembershipStretches);

    /// <summary>The result's dated exit list as (date, kind, balance); empty when it holds none.</summary>
    internal static IReadOnlyList<(string Date, string Kind, decimal Balance)> Exits(PeriodCalculationResult r) =>
        (r.Exits ?? Array.Empty<FlexExit>()).Select(e => (Iso(e.Date), e.Kind, e.Balance)).ToList();

    // ═════════════════════════════════════════════════════════════════════
    // The mirror (DV-3, NR-1)
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>
    /// DV-3, NR-1 (AC-2.22): every flex column of <paramref name="record"/> equals its member on <paramref name="evt"/> (a
    /// null column is an absent or null member), the balances too, and the event's dated exit list is present exactly
    /// when the record holds an exit, its last entry being the record's last exit (date and kind). Used on every
    /// recorded month a flex-recording fact reads; a correction event carries after-values under the same names, its
    /// closing as <c>closingFlexBalanceAfter</c>.
    /// </summary>
    internal static void AssertMirrors(FlexRecord record, JsonElement evt, bool correction = false)
    {
        Assert.Multiple(
            () => Assert.Equal(record.Closing, Num(evt, correction ? "closingFlexBalanceAfter" : "closingFlexBalance")),
            () => Assert.Equal(record.Provenance, Str(evt, "flexProvenance")),
            () => Assert.Equal(record.CapState, Str(evt, "capState")),
            () => Assert.Equal(record.CapRemovedHours, Num(evt, "capRemovedHours")),
            () => Assert.Equal(record.ExitKind, Str(evt, "lastExitKind")),
            () => Assert.Equal(record.ExitDate is { } d ? Iso(d) : null, Str(evt, "lastExitDate")),
            () => Assert.Equal(record.ExitForfeitedHours, Num(evt, "exitForfeitedHours")),
            () => Assert.Equal(record.ExitDeficitHours, Num(evt, "exitDeficitHours")),
            () => Assert.Equal(record.MinusCapBreachHours, Num(evt, "minusCapBreachHours")),
            () => Assert.Equal(record.DailyCapExcessHours, Num(evt, "dailyCapExcessHours")),
            () => Assert.Equal(record.Stretches, Str(evt, "flexMembershipStretches")),
            () =>
            {
                var exits = Exits(evt);
                if (record.ExitKind is null)
                {
                    Assert.Empty(exits);
                }
                else
                {
                    Assert.NotEmpty(exits);
                    Assert.Equal((Iso(record.ExitDate!.Value), record.ExitKind), (exits[^1].Date, exits[^1].Kind));
                }
            });
        if (!correction)
            Assert.Equal(record.Opening, Num(evt, "openingFlexBalance"));
    }

    /// <summary>The event's dated exit list as (date, kind, balance); empty when the member is absent or null.</summary>
    internal static IReadOnlyList<(string Date, string Kind, decimal Balance)> Exits(JsonElement evt) =>
        evt.TryGetProperty("exits", out var exits) && exits.ValueKind == JsonValueKind.Array
            ? exits.EnumerateArray()
                .Select(e => (e.GetProperty("date").GetString()!, e.GetProperty("kind").GetString()!, e.GetProperty("balance").GetDecimal()))
                .ToList()
            : Array.Empty<(string, string, decimal)>();

    internal static decimal? Num(JsonElement element, string name) => FlexLedgerHostFixture.Dec(element, name);

    internal static string? Str(JsonElement element, string name) => FlexLedgerHostFixture.Str(element, name);

    // ═════════════════════════════════════════════════════════════════════
    // Plumbing
    // ═════════════════════════════════════════════════════════════════════

    internal static DateOnly MonthStart(DateOnly day) => new(day.Year, day.Month, 1);

    internal static DateOnly MonthEnd(DateOnly day) => MonthStart(day).AddMonths(1).AddDays(-1);

    internal static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private async Task<List<JsonElement>> PayloadsAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = _fx.Db.Create();
        await conn.OpenAsync();
#pragma warning disable CA2100 // each sql is a literal at its call site; values flow through parameters (QUAL-073).
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        var payloads = new List<JsonElement>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            payloads.Add(JsonDocument.Parse(reader.GetString(0)).RootElement.Clone());
        return payloads;
    }

    // S150 R-D68: internal, so a fact can seed a state no writer reaches any more (a clock-time custom RQ-g now refuses) by SQL.
    internal async Task ExecAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = _fx.Db.Create();
        await conn.OpenAsync();
#pragma warning disable CA2100 // each sql is a literal at its call site; values flow through parameters (QUAL-073).
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
    }
}
