using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using StatsTid.Auth;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.HrFollowUp;

/// <summary>
/// S153 / TASK-15316 (PLAN-s153 C9; P-9) — shared setup for the pins on
/// <c>GET /api/hr/follow-up/payroll-undelivered</c>. Rows are written with SQL, as payroll would
/// write them: the Backend host never writes these tables. One database per test.
///
/// <para>
/// The clock is pinned to <c>2025-11-11T23:30Z</c>, which is 00:30 on 12 November in Copenhagen, so
/// a "today" taken from the UTC calendar day is off by one. The leaver job is left out so that it
/// cannot create settlement rows beside the seeded ones.
/// </para>
/// </summary>
public abstract class HrPayrollUndeliveredFixture : IAsyncLifetime
{
    protected const string Route = "/api/hr/follow-up/payroll-undelivered";
    protected const string OrgA = "STY_HRPU_A";
    protected const string OrgB = "STY_HRPU_B";
    protected const string Vacation = "VACATION";
    protected const string SpecialHoliday = "SPECIAL_HOLIDAY";

    /// <summary>In every seeded message body; the route may never return it.</summary>
    protected const string BodyMarker = "MESSAGE-BODY-MARKER";

    protected static readonly DateTimeOffset Now = new(2025, 11, 11, 23, 30, 0, TimeSpan.Zero);
    protected static readonly DateOnly Today = new(2025, 11, 12);

    private TestFixtures.DockerHarness _harness = null!;
    private StatsTidWebApplicationFactory _factory = null!;
    protected WebApplicationFactory<Program> Host { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        _factory = new StatsTidWebApplicationFactory(_harness.ConnectionString, withoutLeaverJob: true);
        Host = _factory.WithFixedInstant(Now);
        using var boot = Host.CreateClient();
    }

    public async Task DisposeAsync()
    {
        Host?.Dispose();
        _factory?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    protected static DateTimeOffset At(string utc) => DateTimeOffset.Parse(utc, System.Globalization.CultureInfo.InvariantCulture);

    // ── seeding ──

    protected Task SeedEmployeeAsync(string id, string orgId) =>
        RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, id, orgId);

    protected Task MarkLeaverAsync(string id) => ExecAsync(
        "UPDATE users SET employment_end_date = DATE '2025-10-31', is_active = FALSE, end_date_deactivated = TRUE WHERE user_id = @p0", id);

    protected Task SeedMessageAsync(
        string employeeId, DateTimeOffset createdAt, string kind = "EXPORT", int year = 2025, int month = 10,
        int attempts = 0, int? status = null, string? error = null, DateTimeOffset? deliveredAt = null) => ExecAsync(
        """
        INSERT INTO payroll_deliveries
            (message_id, kind, employee_id, year, month, body, created_at, next_attempt_at,
             attempt_count, last_attempt_at, last_status_code, last_error, delivered_at)
        VALUES (gen_random_uuid(), @p0, @p1, @p2, @p3, @p4, @p5, @p5, @p6, @p7, @p8, @p9, @p10)
        """,
        kind, employeeId, year, month, $"{{\"marker\":\"{BodyMarker}\"}}", createdAt, attempts,
        attempts == 0 ? null : (object)createdAt, status, error, deliveredAt);

    /// <summary>One <c>vacation_settlements</c> row, the Backend's own truth about a payout.</summary>
    protected Task SeedSettlementAsync(
        string employeeId, string type = Vacation, int year = 2024, int sequence = 1, string state = "SETTLED",
        string trigger = "YEAR_END", decimal payoutDays = 5m, bool reconciled = false) => ExecAsync(
        """
        INSERT INTO vacation_settlements
            (employee_id, entitlement_type, entitlement_year, sequence, settlement_state, trigger,
             snapshot, payout_days, payout_reconciled_at, payout_reconciled_by)
        VALUES (@p0, @p1, @p2, @p3, @p4, @p5, '{}'::jsonb, @p6, @p7, @p8)
        """,
        employeeId, type, year, sequence, state, trigger, payoutDays,
        reconciled ? (object)Now.AddDays(-1) : null, reconciled ? "hr_earlier" : null);

    /// <summary>The preparation gave up: a <c>DEAD_LETTER</c> row at <c>_EVENT</c>. A null
    /// <paramref name="employeeId"/> is an event that could not be read.</summary>
    protected Task SeedGivenUpAsync(
        string? employeeId, DateTimeOffset createdAt, string type = Vacation, int year = 2024, int sequence = 1,
        int attempts = 10, string error = "seeded give-up") => ExecAsync(
        """
        INSERT INTO settlement_payroll_inbox
            (source_event_id, employee_id, entitlement_type, entitlement_year, sequence, bucket,
             processing_status, attempts, last_error, created_at, updated_at)
        VALUES (gen_random_uuid(), @p0, @p1, @p2, @p3, '_EVENT', 'DEAD_LETTER', @p4, @p5, @p6, @p6)
        """,
        employeeId, employeeId is null ? null : type, employeeId is null ? null : (object)year,
        employeeId is null ? null : (object)sequence, attempts, error, createdAt);

    protected Task SeedPreparedLineAsync(
        string employeeId, string type = Vacation, int year = 2024, int sequence = 1, string bucket = "AUTO_PAYOUT_24") => ExecAsync(
        """
        INSERT INTO settlement_export_lines
            (employee_id, entitlement_type, entitlement_year, sequence, bucket, wage_type, hours,
             ok_version, agreement_code, period_start, period_end, source_event_id, created_by)
        VALUES (@p0, @p1, @p2, @p3, @p4, 'SLS_TBD_S24', 5, 'OK24', 'AC',
                DATE '2024-09-01', DATE '2025-08-31', gen_random_uuid(), 'seed')
        """,
        employeeId, type, year, sequence, bucket);

    protected async Task ExecAsync(string sql, params object?[] args)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
#pragma warning disable CA2100 // every caller in this class passes a literal; values travel as parameters.
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        for (var i = 0; i < args.Length; i++)
            cmd.Parameters.AddWithValue($"p{i}", args[i] ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>The query plan for a caller with the given organisations, one line per row.</summary>
    protected async Task<string> ExplainAsync(string sql, string[] orgIds, bool allOrgs)
    {
        await using var conn = new NpgsqlConnection(_harness.ConnectionString);
        await conn.OpenAsync();
#pragma warning disable CA2100 // the text is the repository's own constant; values travel as parameters.
        await using var cmd = new NpgsqlCommand("EXPLAIN " + sql, conn);
#pragma warning restore CA2100
        cmd.Parameters.AddWithValue("allOrgs", allOrgs);
        cmd.Parameters.AddWithValue("orgIds", orgIds);
        var lines = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            lines.Add(reader.GetString(0));
        return string.Join('\n', lines);
    }

    // ── callers ──

    protected HttpClient Client(string token, WebApplicationFactory<Program>? host = null)
    {
        var client = (host ?? Host).CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    protected HttpClient Hr(string orgId = OrgA, WebApplicationFactory<Program>? host = null) =>
        Client(Token("hr_s153", StatsTidRoles.LocalHR, new RoleScope(StatsTidRoles.LocalHR, orgId, "ORG_ONLY")), host);

    /// <summary>HR in <see cref="OrgA"/> on a second host whose clock stands at <paramref name="instant"/>.</summary>
    protected HttpClient HrAt(DateTimeOffset instant) => Hr(host: _factory.WithFixedInstant(instant));

    protected HttpClient Admin() =>
        Client(Token("admin_s153", StatsTidRoles.GlobalAdmin, new RoleScope(StatsTidRoles.GlobalAdmin, null, "GLOBAL")));

    protected static string Token(string actorId, string role, params RoleScope[] scopes) =>
        new JwtTokenService(new JwtSettings
        {
            Issuer = "statstid",
            Audience = "statstid",
            SigningKey = "StatsTid_Sprint3_DevKey_MustBeAtLeast32BytesLong!",
            ExpirationMinutes = 60,
        }).GenerateToken(
            employeeId: actorId, name: actorId, role: role, agreementCode: "AC",
            orgId: scopes.Length > 0 ? scopes[0].OrgId : null, scopes: scopes);

    // ── reading the answer ──

    /// <summary>Calls the route, requires 200 and checks that no answer ever holds a message body.</summary>
    protected static async Task<JsonElement> ReadAsync(HttpClient client, string query = "")
    {
        var response = await client.GetAsync(Route + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(BodyMarker, text);
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.Clone();
    }

    protected static List<JsonElement> Items(JsonElement root) => root.GetProperty("items").EnumerateArray().ToList();

    /// <summary>The listed employees in list order; an unreadable event reads as "(unreadable)".</summary>
    protected static string[] Employees(JsonElement root) =>
        Items(root).Select(i => i.GetProperty("employeeId").GetString() ?? "(unreadable)").ToArray();

    protected static JsonElement Item(JsonElement root, string employeeId) =>
        Assert.Single(Items(root), i => i.GetProperty("employeeId").GetString() == employeeId);

    protected static void AssertNull(JsonElement item, params string[] properties)
    {
        foreach (var property in properties)
            Assert.Equal(JsonValueKind.Null, item.GetProperty(property).ValueKind);
    }
}
