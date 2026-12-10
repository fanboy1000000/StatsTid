using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Organisation;
using StatsTid.Tests.Regression.Segmentation;

namespace StatsTid.Tests.Regression.Config;

/// <summary>
/// S150 TASK-15011-T - the shared world of the customary-day write facts (<c>CustomaryDayWorklistTests</c>,
/// <c>CustomaryDayVoidTests</c>, <c>CustomaryDayOnRequestTests</c>): a fresh database with the full schema and a Backend host
/// whose clock is fixed at <b>Tuesday 30 June 2026</b> (PAT-008: the fixed host boots first, then anyone is seeded). One
/// container per fact. The actor is a LocalAdmin of STY01 (<see cref="Actor"/>).
///
/// <para>
/// <b>The world every fact shares</b> (dates checked): March 2026 is the exported month; the custom is a whole-day paid day off
/// on Wednesday 11 March 2026, valid from Thursday 1 January 2026; holiday year 2025 (1 September 2025 to 31 August 2026, its
/// last taking day 31 December 2026) is settled <c>YEAR_END</c> with its valuation boundary 31 December 2026. A custom not yet
/// started is valid from Wednesday 1 July 2026. Docker-gated: every fact built on this class is <b>CI-pending</b>, never locally
/// green.
/// </para>
/// </summary>
public abstract class CustomaryDayWriteTestBase : IAsyncLifetime
{
    /// <summary>The class clock: Tuesday 30 June 2026.</summary>
    internal static readonly DateOnly Clock = new(2026, 6, 30);

    internal const string Actor = "LADM_S150_CUSTOMS";

    /// <summary>The trigger kind a customary-day write lands on HR's worklist (a literal, never the production constant).</summary>
    internal const string TriggerKind = "CUSTOMARY_DAY_CHANGE";

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _factory = null!;

    /// <summary>The host's fixed clock: <see cref="Clock"/> unless a class needs another (R-5a-80's facts use Wednesday 2 December 2026).</summary>
    protected virtual DateOnly HostClock => Clock;

    protected WebApplicationFactory<Program> Host { get; private set; } = null!;

    protected string Cs => _harness.ConnectionString;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(Cs);
        _factory = new StatsTidWebApplicationFactory(Cs);
        Host = _factory.WithFixedToday(HostClock);
        _ = Host.CreateClient(); // boots the seeders before any fact seeds
    }

    public async Task DisposeAsync()
    {
        Host?.Dispose();
        _factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    protected HttpClient LocalAdmin(string orgId = "STY01") => CustomaryDaysTests.LocalAdminClient(Host, Actor, orgId);

    // ─── the customary-day request bodies ───

    /// <summary>A whole-day paid day off given to all on the single date <paramref name="date"/>.</summary>
    protected static object SingleDateBody(string date, string validFrom, string? agreementCode = null) => new
    {
        singleDate = date, kind = "PAID_DAY_OFF", part = "WHOLE_DAY", paidMode = "GIVEN_TO_ALL", validFrom, agreementCode,
    };

    /// <summary>A whole-day paid day off given to all on <paramref name="month"/>/<paramref name="day"/> every year.</summary>
    protected static object RecurringBody(int month, int day, string validFrom) => new
    {
        recurringMonth = month, recurringDay = day, kind = "PAID_DAY_OFF", part = "WHOLE_DAY", paidMode = "GIVEN_TO_ALL", validFrom,
    };

    protected static async Task<(Guid CustomId, JsonElement Body)> CreateAsync(HttpClient client, string orgId, object body)
    {
        using var rsp = await client.PostAsJsonAsync($"/api/config/{orgId}/customary-days", body);
        var text = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == HttpStatusCode.Created, $"the customary-day create should answer 201, got {(int)rsp.StatusCode}: {text}");
        var json = JsonSerializer.Deserialize<JsonElement>(text);
        return (json.GetProperty("customId").GetGuid(), json);
    }

    protected static async Task<JsonElement> PostOkAsync(HttpClient client, string url, object? body, HttpStatusCode expected, string what)
    {
        using var rsp = body is null ? await client.PostAsync(url, content: null) : await client.PostAsJsonAsync(url, body);
        var text = await rsp.Content.ReadAsStringAsync();
        Assert.True(rsp.StatusCode == expected, $"{what} should answer {(int)expected}, got {(int)rsp.StatusCode}: {text}");
        return JsonSerializer.Deserialize<JsonElement>(text);
    }

    // ─── seeding ───

    /// <summary>A customary day by SQL (so a fact seeds a state no route writes now, or no worklist noise): its id.</summary>
    protected async Task<Guid> SeedCustomAsync(
        string orgId, DateOnly? singleDate, (int Month, int Day)? recurring, DateOnly validFrom, DateOnly? validTo,
        string? agreementCode = null, string? paidMode = "GIVEN_TO_ALL", string status = "ACTIVE")
    {
        var customId = Guid.NewGuid();
        await ExecAsync(
            """
            INSERT INTO customary_days (custom_id, org_id, agreement_code, recurring_month, recurring_day, single_date,
                                        kind, part, paid_mode, status, valid_from, valid_to, created_by)
            VALUES (@id, @org, @agr, @rm, @rd, @sd, 'PAID_DAY_OFF', 'WHOLE_DAY', @pm, @st, @vf, @vt, 'S150-TEST')
            """,
            ("id", customId), ("org", orgId), ("agr", (object?)agreementCode ?? DBNull.Value),
            ("rm", recurring is { } r ? (object)(short)r.Month : DBNull.Value), ("rd", recurring is { } r2 ? (object)(short)r2.Day : DBNull.Value),
            ("sd", (object?)singleDate ?? DBNull.Value), ("pm", (object?)paidMode ?? DBNull.Value), ("st", status),
            ("vf", validFrom), ("vt", (object?)validTo ?? DBNull.Value));
        return customId;
    }

    /// <summary>A person made by the shared seed (users, profile, agreement code and organisation rows from the start of time).</summary>
    protected Task<string> SeedPersonAsync(string orgId, string agreementCode) =>
        TransferWriteTests.SeedPersonAsync(Cs, orgId, agreementCode);

    /// <summary>A payroll export record for the person's month (the month counts as exported).</summary>
    protected Task SeedExportAsync(string employeeId, int year, int month) =>
        ExecAsync(
            """
            INSERT INTO payroll_export_records
                (export_id, period_id, employee_id, year, month, original_lines, current_effective_lines, content_hash)
            VALUES (gen_random_uuid(), NULL, @e, @y, @m,
                    '[{"wageType":"SLS_0110","hours":7.4}]'::jsonb, '[{"wageType":"SLS_0110","hours":7.4}]'::jsonb, @hash)
            """, ("e", employeeId), ("y", year), ("m", month), ("hash", $"hash-{year}-{month}"));

    /// <summary>The person's <paramref name="entitlementType"/> (VACATION unless given) year <paramref name="entitlementYear"/> settled <c>YEAR_END</c>, its valuation boundary the last day it counted.</summary>
    protected Task SeedSettledYearAsync(string employeeId, int entitlementYear, string boundaryDate, string entitlementType = "VACATION") =>
        ExecAsync(
            """
            INSERT INTO vacation_settlements (employee_id, entitlement_type, entitlement_year, sequence, settlement_state, trigger, snapshot)
            VALUES (@e, @t, @y, 1, 'SETTLED', 'YEAR_END', jsonb_build_object('settlementBoundaryDate', @b::text))
            """, ("e", employeeId), ("t", entitlementType), ("y", entitlementYear), ("b", boundaryDate));

    /// <summary>The world's employee: STY01, HK, March 2026 exported, holiday year 2025 settled with boundary 31 December 2026.</summary>
    protected async Task<string> SeedPaidEmployeeAsync(string orgId = "STY01", string agreementCode = "HK")
    {
        var employee = await SeedPersonAsync(orgId, agreementCode);
        await SeedExportAsync(employee, 2026, 3);
        await SeedSettledYearAsync(employee, 2025, "2026-12-31");
        return employee;
    }

    // ─── reads ───

    protected sealed record WorklistRow(
        string Kind, int? Year, int? Month, string? EntitlementType, int? EntitlementYear, IReadOnlyList<JsonElement> Triggers);

    protected async Task<IReadOnlyList<WorklistRow>> WorklistAsync(string employeeId)
    {
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT kind, year, month, entitlement_type, entitlement_year, triggers::text
            FROM hr_backdate_worklist WHERE employee_id = @e ORDER BY kind, year, month, entitlement_year, worklist_id
            """, conn);
        cmd.Parameters.AddWithValue("e", employeeId);
        var rows = new List<WorklistRow>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(new WorklistRow(
                reader.GetString(0),
                reader.IsDBNull(1) ? null : reader.GetInt32(1),
                reader.IsDBNull(2) ? null : reader.GetInt32(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetInt32(4),
                JsonSerializer.Deserialize<JsonElement>(reader.GetString(5)).EnumerateArray().ToList()));
        }
        return rows;
    }

    /// <summary>
    /// The employee's <c>BackdateWorklistRowCreated</c> events in the order they were written (<c>outbox_id</c>), each as text:
    /// <c>EXPORTED_MONTH 2026-3</c> or <c>SETTLED_YEAR SPECIAL_HOLIDAY-2024</c>. One event per row a write lands, so this is the
    /// order the write appended to the employee's rows, which is the order the row locks were taken in (R-5a-72).
    /// </summary>
    protected async Task<IReadOnlyList<string>> WorklistEventOrderAsync(string employeeId)
    {
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT event_payload->>'kind', event_payload->>'year', event_payload->>'month',
                   event_payload->>'entitlementType', event_payload->>'entitlementYear'
            FROM outbox_events WHERE stream_id = @s AND event_type = 'BackdateWorklistRowCreated' ORDER BY outbox_id
            """, conn);
        cmd.Parameters.AddWithValue("s", $"employee-{employeeId}");
        var order = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            order.Add(reader.GetString(0) == "EXPORTED_MONTH"
                ? $"EXPORTED_MONTH {reader.GetString(1)}-{reader.GetString(2)}"
                : $"{reader.GetString(0)} {reader.GetString(3)}-{reader.GetString(4)}");
        return order;
    }

    /// <summary>The <c>CustomaryDayChanged</c> event of <paramref name="customId"/> whose action is <paramref name="action"/> (exactly one): its event id, read from <c>outbox_events</c>.</summary>
    protected async Task<Guid> CustomEventIdAsync(string orgId, Guid customId, string action)
    {
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT event_id FROM outbox_events
            WHERE stream_id = @s AND event_type = 'CustomaryDayChanged'
              AND event_payload->>'customId' = @c AND event_payload->>'action' = @a
            """, conn);
        cmd.Parameters.AddWithValue("s", $"customary-days-{orgId}");
        cmd.Parameters.AddWithValue("c", customId.ToString());
        cmd.Parameters.AddWithValue("a", action);
        var ids = new List<Guid>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            ids.Add(reader.GetGuid(0));
        return Assert.Single(ids);
    }

    /// <summary>
    /// Asserts the row's <paramref name="index"/>-th trigger (zero-based) is a customary-day change of the given write: the literal kind, the
    /// write's own <c>CustomaryDayChanged</c> event id, the date <paramref name="effectiveFrom"/> and the actor; and that it is the
    /// date-path trigger only, with no <c>storedUse</c> or <c>wouldBeUse</c> figures. S150 R-D68: that holds where the write withheld no counted use (no
    /// booking of the changed days in a settled year, which is every caller's world); a write that did withhold one appends the skip-path report with
    /// its figures first (<c>CustomaryDaySettledYearReportTests</c>).
    /// </summary>
    protected static void AssertTrigger(WorklistRow row, int index, Guid eventId, string effectiveFrom)
    {
        var trigger = row.Triggers[index];
        Assert.Multiple(
            () => Assert.Equal(TriggerKind, trigger.GetProperty("kind").GetString()),
            () => Assert.Equal(eventId, trigger.GetProperty("eventId").GetGuid()),
            () => Assert.Equal(effectiveFrom, trigger.GetProperty("effectiveFrom").GetString()),
            () => Assert.Equal(Actor, trigger.GetProperty("actorId").GetString()),
            () => Assert.False(trigger.TryGetProperty("storedUse", out _), "a customary-day trigger carries no storedUse"),
            () => Assert.False(trigger.TryGetProperty("wouldBeUse", out _), "a customary-day trigger carries no wouldBeUse"));
    }

    /// <summary>The count of rows a write must leave alone when it is refused: customs rows, audit rows, events and audit-projection rows of the world, worklist rows, and each given row's state.</summary>
    protected async Task<string> SnapshotAsync(string orgId, params Guid[] customIds)
    {
        var worklist = await CustomaryDaysTests.ScalarLongAsync(Cs, "SELECT COUNT(*) FROM hr_backdate_worklist");
        var projection = await CustomaryDaysTests.ScalarLongAsync(Cs, "SELECT COUNT(*) FROM audit_projection");
        var rowEvents = await CustomaryDaysTests.ScalarLongAsync(Cs, "SELECT COUNT(*) FROM outbox_events WHERE event_type = 'BackdateWorklistRowCreated'");
        var states = new List<string>();
        foreach (var id in customIds)
        {
            var status = await CustomaryDaysTests.ScalarStringAsync(Cs, "SELECT status FROM customary_days WHERE custom_id = @c", ("c", id));
            var row = await CustomaryDaysTests.ReadRowAsync(Cs, id);
            states.Add($"{status}/{row.Version}/{row.ValidFrom:yyyy-MM-dd}/{row.ValidTo:yyyy-MM-dd}");
        }
        return string.Join('|', await CustomaryDaysTests.SnapshotAsync(Cs, orgId), worklist, projection, rowEvents, string.Join(';', states));
    }

    protected async Task ExecAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
#pragma warning disable CA2100 // each sql is a literal at its call site; values flow through parameters (QUAL-073).
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        await cmd.ExecuteNonQueryAsync();
    }
}
