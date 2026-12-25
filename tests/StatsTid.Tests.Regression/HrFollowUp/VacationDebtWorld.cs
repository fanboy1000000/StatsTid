using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Balance;
using StatsTid.Tests.Regression.Contracts;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.HrFollowUp;

/// <summary>
/// The shared world of the vacation-debt tests: one database per test class, hosts whose clock is pinned
/// to an instant, and hand-seeded people. Each test takes an organisation of its own, so the HR list of
/// one test never holds another's people.
/// <para>People are seeded with a dated profile, agreement (AC unless said otherwise) and no hire date
/// unless one is given: a whole year is then earned (25 days). "Mette" is hired 15 October 2025, so
/// ferieår 2025 gives 17 x 0.07 + 10 x 2.08 = 21.99.</para>
/// </summary>
public sealed class VacationDebtWorld : IAsyncLifetime
{
    private TestFixtures.DockerHarness _harness = null!;
    private readonly Dictionary<DateTimeOffset, WebApplicationFactory<Program>> _hosts = new();

    public StatsTidWebApplicationFactory Base { get; private set; } = null!;
    public string ConnectionString => _harness.ConnectionString;

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
        // The leaver job would settle or deactivate the seeded people behind the tests' backs.
        Base = new StatsTidWebApplicationFactory(_harness.ConnectionString, withoutLeaverJob: true);
    }

    public async Task DisposeAsync()
    {
        foreach (var host in _hosts.Values)
            host.Dispose();
        Base?.Dispose();
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    public static DateTimeOffset Noon(int year, int month, int day) =>
        new(year, month, day, 10, 0, 0, TimeSpan.Zero);

    /// <summary>A host whose clock stands at <paramref name="instant"/>, booted (seeders run) on first
    /// use: take the host BEFORE seeding a row that a seeder could put back.</summary>
    public WebApplicationFactory<Program> At(DateTimeOffset instant)
    {
        if (!_hosts.TryGetValue(instant, out var host))
        {
            host = Base.WithFixedInstant(instant);
            using var boot = host.CreateClient();
            _hosts[instant] = host;
        }
        return host;
    }

    // ── people and rows ──────────────────────────────────────────────────────

    public static string NewOrg() => "VD" + Guid.NewGuid().ToString("N")[..8];

    public async Task<string> PersonAsync(
        string org, DateOnly? hired = null, DateOnly? lastDay = null, string agreement = "AC", string prefix = "vd")
    {
        var id = prefix + "_" + Guid.NewGuid().ToString("N")[..10];
        await RegressionSeed.SeedEmployeeAsync(ConnectionString, id, org, agreement, "OK24");
        if (hired is not null)
            await HiredAsync(id, hired);
        if (lastDay is { } end)
            await ExecAsync(
                """
                UPDATE users SET employment_end_date = @d, is_active = FALSE, end_date_deactivated = TRUE
                WHERE user_id = @e
                """, ("d", end), ("e", id));
        return id;
    }

    /// <summary>Mette: hired 15 October 2025, 25 days taken in ferieår 2025 (21.99 earned, 3.01 owed).</summary>
    public async Task<string> MetteAsync(string org, string prefix = "mette")
    {
        var id = await PersonAsync(org, hired: new DateOnly(2025, 10, 15), prefix: prefix);
        await TakenAsync(id, 2025, 25m);
        return id;
    }

    public Task HiredAsync(string person, DateOnly? hired) => ExecAsync(
        "UPDATE users SET employment_start_date = @d WHERE user_id = @e",
        ("d", (object?)hired ?? DBNull.Value), ("e", person));

    /// <summary>The balance row of one vacation year: <c>used</c> + <c>pending_used_delta</c> are the days taken.</summary>
    public Task TakenAsync(string person, int year, decimal used, decimal broughtIn = 0m, decimal delta = 0m) =>
        ExecAsync(
            """
            INSERT INTO entitlement_balances
                (balance_id, employee_id, entitlement_type, entitlement_year,
                 total_quota, used, planned, carryover_in, pending_used_delta, updated_at)
            VALUES (gen_random_uuid(), @e, 'VACATION', @y, 25, @used, 0, @carried, @delta, NOW())
            ON CONFLICT (employee_id, entitlement_type, entitlement_year)
            DO UPDATE SET used = @used, carryover_in = @carried, pending_used_delta = @delta
            """,
            ("e", person), ("y", year), ("used", used), ("carried", broughtIn), ("delta", delta));

    /// <summary>A settlement row written by hand. <paramref name="earned"/> and <paramref name="used"/> are
    /// only the frozen snapshot: the debt must never be worked out from them.</summary>
    public Task SettlementAsync(
        string person, int year, string trigger, string state,
        decimal transfer = 0m, decimal payout = 0m, decimal forfeit = 0m,
        decimal earned = 25m, decimal used = 0m, decimal rescued = 0m) =>
        ExecAsync(
            """
            INSERT INTO vacation_settlements
                (employee_id, entitlement_type, entitlement_year, sequence, settlement_state, trigger, snapshot,
                 transfer_days, payout_days, forfeit_days, feriehindring_transfer_days, feriehindring_reason,
                 review_disposition, version)
            VALUES (@e, 'VACATION', @y, 1, @state, @trigger, @snapshot::jsonb, @transfer, @payout, @forfeit,
                    @rescued, @reason, @disposition, 1)
            """,
            ("e", person), ("y", year), ("state", state), ("trigger", trigger),
            ("snapshot", LeaverDebtBalanceTests.Snapshot(earned, 0m, used, 0m, trigger == "TERMINATION")),
            ("transfer", transfer), ("payout", payout), ("forfeit", forfeit), ("rescued", rescued),
            ("reason", rescued > 0m ? (object)"sygdom" : DBNull.Value),
            ("disposition", rescued > 0m ? (object)"FERIEHINDRING" : DBNull.Value));

    /// <summary>A decision written by hand (for the reads that must not depend on the PUT).</summary>
    public Task DecisionAsync(
        string person, int year, string outcome, decimal earned, decimal broughtIn, decimal taken) =>
        ExecAsync(
            """
            INSERT INTO vacation_debt_decisions (employee_id, entitlement_year, cause, outcome, reason,
                                                 earned, brought_in, taken, decided_by, decided_at)
            VALUES (@e, @y, 'ERROR_OR_CORRECTION', @o, 'seeded', @earned, @in, @taken, 'hr_seed', @at)
            """,
            ("e", person), ("y", year), ("o", outcome), ("earned", earned), ("in", broughtIn), ("taken", taken),
            ("at", Noon(2026, 10, 12)));

    // ── clients and calls ────────────────────────────────────────────────────

    public static HttpClient Hr(WebApplicationFactory<Program> host, string org, string? actorId = null) =>
        S120ContractAssert.ActorClient(
            host, actorId ?? "hr_" + org, StatsTidRoles.LocalHR, org,
            new RoleScope(StatsTidRoles.LocalHR, org, "ORG_ONLY"));

    public static async Task<JsonElement> ReadOkAsync(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url);
        await ExpectAsync(response, HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    public static Task<JsonElement> ListAsync(HttpClient client) =>
        ReadOkAsync(client, "/api/hr/follow-up/vacation-debts");

    public static List<JsonElement> Items(JsonElement list, string person) =>
        list.GetProperty("items").EnumerateArray()
            .Where(i => i.GetProperty("employeeId").GetString() == person).ToList();

    public static JsonElement Item(JsonElement list, string person) => Assert.Single(Items(list, person));

    /// <summary>State and days of one person's only row.</summary>
    public static (string? State, decimal Days) StateAndDays(JsonElement list, string person)
    {
        var item = Item(list, person);
        return (item.GetProperty("state").GetString(), item.GetProperty("daysOwed").GetDecimal());
    }

    /// <summary>A member the answer must have, with a failure that names it.</summary>
    public static JsonElement Member(JsonElement element, string name)
    {
        Assert.True(element.TryGetProperty(name, out var value), $"the answer has no member {name}");
        return value;
    }

    public static decimal Number(JsonElement element, string name) => element.GetProperty(name).GetDecimal();

    public static HttpRequestMessage Decision(
        string person, int year, string outcome, decimal earned, decimal broughtIn, decimal taken,
        long? version = null, string cause = "ERROR_OR_CORRECTION", string reason = "besluttet af HR")
    {
        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/vacation-debts/{person}/{year}/decision")
        {
            Content = JsonContent.Create(new { cause, outcome, reason, earned, broughtIn, taken }),
        };
        if (version is { } v)
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{v.ToString(CultureInfo.InvariantCulture)}\"");
        else
            request.Headers.TryAddWithoutValidation("If-None-Match", "*");
        return request;
    }

    public static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpRequestMessage request)
    {
        using (request)
            return await client.SendAsync(request);
    }

    /// <summary>Records a decision that must be accepted.</summary>
    public static async Task DecideAsync(
        HttpClient client, string person, int year, string outcome, decimal earned, decimal broughtIn,
        decimal taken, long? version = null, string cause = "ERROR_OR_CORRECTION", string reason = "besluttet af HR")
    {
        using var response = await SendAsync(
            client, Decision(person, year, outcome, earned, broughtIn, taken, version, cause, reason));
        await ExpectAsync(response, HttpStatusCode.OK);
    }

    public static async Task ExpectAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        if (response.StatusCode != expected)
            Assert.Fail($"expected {(int)expected}, got {(int)response.StatusCode} " +
                        $"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri?.PathAndQuery}: " +
                        await response.Content.ReadAsStringAsync());
    }

    // ── database ─────────────────────────────────────────────────────────────

    public Task ExecAsync(string sql, params (string Name, object Value)[] parameters) =>
        S120ContractAssert.ExecAsync(ConnectionString, sql, parameters);

    public async Task<string> ScalarAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
#pragma warning disable CA2100 // the SQL text is written in the tests; values go in as parameters
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        return Convert.ToString(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture) ?? "";
    }

    public Task<string> DecisionCountAsync(string person) =>
        ScalarAsync("SELECT COUNT(*) FROM vacation_debt_decisions WHERE employee_id = @e", ("e", person));
}
