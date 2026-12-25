using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Contracts;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Overtime;
using StatsTid.Tests.Regression.Segmentation;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Balance;

/// <summary>
/// S157 / TASK-15709 (plan contract K9; requirement criteria 26 and 27; QUAL-369) — a leaver's
/// vacation debt in the leaving year is a debt, not days left. The settlement row stores the size
/// of the debt in <c>forfeit_days</c>; the balance views must not read it as days remaining.
///
/// <para>The settlement rows are inserted by hand with figures chosen by the requirements (a real
/// settlement would compute other earned figures); the balance summary cases are states the
/// product cannot produce for a person it answers for (ruling 49). Each test seeds its own
/// person. Clocks: 15 December 2025, 15 September 2026, 16 February 2026 (all weekdays).</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class LeaverDebtBalanceTests : IClassFixture<LeaverDebtBalanceTests.Fixture>
{
    private const string Org = "S157DEBT";
    private const string Vacation = "VACATION";

    private readonly Fixture _fx;

    public LeaverDebtBalanceTests(Fixture fx) => _fx = fx;

    // ═══ 26: the debt ═══

    /// <summary>
    /// Earned 10 + carried in 1 − used 13 = −2 (the 3 planned days do not count in the leaving
    /// year). In December 2025 the tile says −2.
    /// <para><b>Red conditions (today).</b> The tile shows the stored 2: <c>Expected: -2,
    /// Actual: 2</c>. Deliberate error M27 (planned days counted) gives −5; M29 (tile forgotten)
    /// keeps 2.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task Debt_December2025_TileShowsMinusTwo()
    {
        var person = await _fx.DebtLeaverAsync();
        using var self = S120ContractAssert.EmployeeClient(_fx.December, person, Org);

        var body = await GetOverviewAsync(self, person, 2025);

        Assert.Equal(-2m, body.GetProperty("tiles").GetProperty("ferieRemaining").GetDecimal());
    }

    /// <summary>
    /// In September 2026 the closed year 2025/26 says that nothing is about to lapse, and the
    /// disposition says 2 days are owed: <c>forfeitDays</c> 0, <c>forfeitPending</c> false.
    /// <para><b>Red conditions (today).</b> <c>expiring</c> is the stored 2: <c>Expected: 0,
    /// Actual: 2</c>; then <c>forfeitDays</c> 2 and <c>forfeitPending</c> true, and no
    /// <c>daysOwed</c> member.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task Debt_September2026_ClosedYear_NothingAboutToLapse_TwoDaysOwed()
    {
        var person = await _fx.DebtLeaverAsync();
        using var self = S120ContractAssert.EmployeeClient(_fx.September, person, Org);

        var body = await GetOverviewAsync(self, person, 2026);
        var vacation = Category(body, Vacation);

        Assert.Equal(0m, vacation.GetProperty("expiring").GetDecimal());
        var settlement = vacation.GetProperty("settlement");
        Assert.Equal("PENDING_REVIEW", settlement.GetProperty("state").GetString());
        Assert.Equal(0m, settlement.GetProperty("forfeitDays").GetDecimal());
        Assert.False(settlement.GetProperty("forfeitPending").GetBoolean());
        Assert.Equal(2m, DaysOwed(settlement));
        // "2 in all": no other category carries a disposition that could add to it.
        Assert.All(
            body.GetProperty("categories").EnumerateArray()
                .Where(c => c.GetProperty("type").GetString() != Vacation),
            c => Assert.Equal(JsonValueKind.Null, c.GetProperty("settlement").ValueKind));
    }

    /// <summary>
    /// After HR waives the claim (the real resolve route): tile 0, closed year 0 about to lapse,
    /// 2 waived, and no days owed, although the stored figures of the row still give −2.
    /// <para><b>Red conditions (today).</b> Every behaviour assertion passes; the
    /// <c>daysOwed</c> member is missing: <c>daysOwed is missing</c>. Deliberate error: owed days
    /// taken from the figures without looking at the state gives 2.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task Debt_Waived_ZeroWithTwoWaived_NothingOwed()
    {
        var person = await _fx.DebtLeaverAsync();
        using (var hr = S120ContractAssert.ActorClient(
                   _fx.Base, "hr_s157_debt", StatsTidRoles.LocalHR, Org,
                   new RoleScope(StatsTidRoles.LocalHR, Org, "ORG_ONLY")))
        {
            var request = new HttpRequestMessage(
                HttpMethod.Post, $"/api/vacation-settlements/{person}/{Vacation}/2025/resolve")
            {
                Content = JsonContent.Create(new { disposition = "WAIVED" }),
            };
            request.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
            using var waived = await hr.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, waived.StatusCode);
        }

        using var december = S120ContractAssert.EmployeeClient(_fx.December, person, Org);
        var winter = await GetOverviewAsync(december, person, 2025);
        Assert.Equal(0m, winter.GetProperty("tiles").GetProperty("ferieRemaining").GetDecimal());

        using var september = S120ContractAssert.EmployeeClient(_fx.September, person, Org);
        var vacation = Category(await GetOverviewAsync(september, person, 2026), Vacation);
        Assert.Equal(0m, vacation.GetProperty("expiring").GetDecimal());
        var settlement = vacation.GetProperty("settlement");
        Assert.Equal("SETTLED", settlement.GetProperty("state").GetString());
        Assert.Equal(0m, settlement.GetProperty("forfeitDays").GetDecimal());
        Assert.False(settlement.GetProperty("forfeitPending").GetBoolean());
        Assert.Equal("WAIVED", settlement.GetProperty("reviewDisposition").GetString());
        Assert.Equal(2m, settlement.GetProperty("claimDispositionDays").GetDecimal());
        Assert.Equal(0m, DaysOwed(settlement));
    }

    /// <summary>
    /// STATE MADE BY HAND (ruling 49): the balance summary does not answer for a deactivated
    /// person, and a leaver's debt row exists only once the person is deactivated, so this puts a
    /// TERMINATION debt row on an ACTIVE person. It guards the summary's use of the same rule.
    /// <para><b>Red conditions (today).</b> <c>remaining</c> shows the stored 2: <c>Expected: -2,
    /// Actual: 2</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task Summary_HandMadeDebtOnActivePerson_MinusTwo_TwoOwed()
    {
        var person = await _fx.NewPersonAsync();
        await _fx.SettlementAsync(person, 2025, "TERMINATION", "PENDING_REVIEW", forfeit: 2m,
            Snapshot(earned: 10m, carried: 1m, used: 13m, planned: 3m, terminated: true));
        using var self = S120ContractAssert.EmployeeClient(_fx.December, person, Org);

        var row = await GetSummaryVacationAsync(self, person, 2026, 3); // March 2026 is ferieår 2025

        Assert.Equal(-2m, row.GetProperty("remaining").GetDecimal());
        var settlement = row.GetProperty("settlement");
        Assert.Equal(0m, settlement.GetProperty("forfeitDays").GetDecimal());
        Assert.False(settlement.GetProperty("forfeitPending").GetBoolean());
        Assert.Equal(2m, DaysOwed(settlement));
    }

    /// <summary>
    /// Rows without a debt answer <c>daysOwed</c> 0, never null: a settled leaving year with days
    /// left, and a leaver's earlier year waiting for a decision.
    /// <para><b>Red conditions (today).</b> No <c>daysOwed</c> member: <c>daysOwed is
    /// missing</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task NoDebt_DaysOwedIsZero()
    {
        var settled = await _fx.SettledLeavingYearAsync();
        using var first = S120ContractAssert.EmployeeClient(_fx.September, settled, Org);
        var settledRow = Category(await GetOverviewAsync(first, settled, 2026), Vacation);
        Assert.Equal(0m, DaysOwed(settledRow.GetProperty("settlement")));

        var waiting = await _fx.WaitingEarlierYearAsync();
        using var second = S120ContractAssert.EmployeeClient(_fx.December, waiting, Org);
        var waitingRow = Category(await GetOverviewAsync(second, waiting, 2025), Vacation);
        Assert.Equal(0m, DaysOwed(waitingRow.GetProperty("settlement")));
    }

    /// <summary>
    /// A debt row whose snapshot cannot be read (hand-made: a JSON array) keeps today's answer
    /// (2 on the tile) and writes one Error line. The year shown (2025) has its closed year 2024
    /// without a row, so the row is read once.
    /// <para><b>Red conditions (today).</b> Nothing reads the snapshot, so no Error line:
    /// <c>Assert.Single() Failure: The collection was empty</c>. The tile assertion passes.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task UnreadableSnapshot_TodaysAnswer_OneErrorLine()
    {
        var person = await _fx.NewLeaverAsync();
        await _fx.SettlementAsync(person, 2025, "TERMINATION", "PENDING_REVIEW", forfeit: 2m, "[]");
        var logs = new OvertimeSelfDecisionFixture.CapturingLogProvider();
        using var host = _fx.December.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<ILoggerProvider>(logs)));
        using var self = S120ContractAssert.EmployeeClient(host, person, Org);
        var errorsAtStart = logs.Snapshot().Count(l => l.Level >= LogLevel.Error);

        var body = await GetOverviewAsync(self, person, 2025);

        Assert.Equal(2m, body.GetProperty("tiles").GetProperty("ferieRemaining").GetDecimal());
        Assert.Single(logs.Snapshot().Where(l => l.Level >= LogLevel.Error).Skip(errorsAtStart).ToList());
    }

    /// <summary>
    /// The same unreadable row read by two views: in December 2025 the year overview for 2026 takes
    /// both the tile (today's ferieår 2025) and the closed year from the 2025 row. Today's answer in
    /// both, and one Error line for the answer, not one per view (ruling 81).
    /// <para><b>Red conditions.</b> Deliberate error: each view judges the row for itself;
    /// <c>Assert.Single() Failure: The collection contained 2 items</c>. Before TASK-15709 nothing
    /// reads the snapshot and the collection is empty.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "RED")]
    public async Task UnreadableSnapshot_TileAndClosedYearSameRow_OneErrorLine()
    {
        var person = await _fx.NewLeaverAsync();
        await _fx.SettlementAsync(person, 2025, "TERMINATION", "PENDING_REVIEW", forfeit: 2m, "[]");
        var logs = new OvertimeSelfDecisionFixture.CapturingLogProvider();
        using var host = _fx.December.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<ILoggerProvider>(logs)));
        using var self = S120ContractAssert.EmployeeClient(host, person, Org);
        var errorsAtStart = logs.Snapshot().Count(l => l.Level >= LogLevel.Error);

        var body = await GetOverviewAsync(self, person, 2026);

        Assert.Equal(2m, body.GetProperty("tiles").GetProperty("ferieRemaining").GetDecimal());
        var vacation = Category(body, Vacation);
        Assert.Equal(2m, vacation.GetProperty("expiring").GetDecimal());
        var settlement = vacation.GetProperty("settlement");
        Assert.Equal("PENDING_REVIEW", settlement.GetProperty("state").GetString());
        Assert.Equal(2m, settlement.GetProperty("forfeitDays").GetDecimal());
        Assert.True(settlement.GetProperty("forfeitPending").GetBoolean());
        Assert.Single(logs.Snapshot().Where(l => l.Level >= LogLevel.Error).Skip(errorsAtStart).ToList());
    }

    // ═══ 27: no debt, what is true today stays true ═══

    /// <summary>
    /// The leaving year with days left (earned 10 + carried 2 − used 5 = 7, settled): SETTLED and
    /// 0 on the tile.
    /// <para><b>Red conditions (GUARD, passes today).</b> Deliberate error: the tile shows the
    /// remainder of every TERMINATION row, settled or not; <c>Expected: 0, Actual: 7</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "GUARD")]
    public async Task LeavingYearWithDaysLeft_SettledAndZeroOnTheTile()
    {
        var person = await _fx.SettledLeavingYearAsync();
        using var self = S120ContractAssert.EmployeeClient(_fx.December, person, Org);

        var body = await GetOverviewAsync(self, person, 2025);

        Assert.Equal(0m, body.GetProperty("tiles").GetProperty("ferieRemaining").GetDecimal());
        using var september = S120ContractAssert.EmployeeClient(_fx.September, person, Org);
        var vacation = Category(await GetOverviewAsync(september, person, 2026), Vacation);
        Assert.Equal("SETTLED", vacation.GetProperty("settlement").GetProperty("state").GetString());
        Assert.Equal(0m, vacation.GetProperty("expiring").GetDecimal());
    }

    /// <summary>
    /// A leaver's earlier year waiting for a decision (earned 20 + carried 2 − used 15 − planned 3
    /// = 4): the closed year shows 4, still waiting.
    /// <para><b>Red conditions (GUARD, passes today).</b> Deliberate error: the leaving-year rule
    /// applied to every row (20 + 2 − 15 = 7 shown); <c>Expected: 4, Actual: 7</c>. A rule that
    /// zeroes every waiting row gives <c>Actual: 0</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "GUARD")]
    public async Task EarlierYearOfALeaver_Waiting_ShowsFourStillWaiting()
    {
        var person = await _fx.WaitingEarlierYearAsync();
        using var self = S120ContractAssert.EmployeeClient(_fx.December, person, Org);

        var vacation = Category(await GetOverviewAsync(self, person, 2025), Vacation);

        Assert.Equal(4m, vacation.GetProperty("expiring").GetDecimal());
        var settlement = vacation.GetProperty("settlement");
        Assert.Equal("PENDING_REVIEW", settlement.GetProperty("state").GetString());
        Assert.Equal(4m, settlement.GetProperty("forfeitDays").GetDecimal());
        Assert.True(settlement.GetProperty("forfeitPending").GetBoolean());
    }

    /// <summary>
    /// A year not settled, person still employed, carried 2 − used 5 − planned 3 = −6 plus what is earned.
    /// By hand: hired 8 October 2025, October has 24 days × 0.07 = 1.68 and each later month gives 2.08.
    /// The summary is about the end of February: 1.68 + 4 × 2.08 = 10, so 4. The tile is read on
    /// 16 February, which has not ended: 1.68 + 3 × 2.08 = 7.92, so 1.92.
    /// <para><b>Red conditions.</b> A month that counts from its first day puts 4 on the tile. Deliberate
    /// error: the planned days are left out for a year without a settlement; the tile says 4.92.</para>
    /// </summary>
    [Fact]
    [Trait("S157", "GUARD")]
    public async Task UnsettledYear_StillEmployed_FourAtMonthEnd_1Point92OnTheTile()
    {
        var person = await _fx.NewPersonAsync();
        await _fx.HiredAsync(person, new DateOnly(2025, 10, 8));
        await _fx.BalanceAsync(person, 2025, carried: 2m, used: 5m, planned: 3m);
        using var self = S120ContractAssert.EmployeeClient(_fx.February, person, Org);

        var overview = await GetOverviewAsync(self, person, 2026);
        var summary = await GetSummaryVacationAsync(self, person, 2026, 2);

        Assert.Equal(1.92m, overview.GetProperty("tiles").GetProperty("ferieRemaining").GetDecimal());
        Assert.Equal(10m, summary.GetProperty("earned").GetDecimal());
        Assert.Equal(4m, summary.GetProperty("remaining").GetDecimal());
        Assert.Equal(JsonValueKind.Null, summary.GetProperty("settlement").ValueKind);
    }

    // ═══ helpers ═══

    private static decimal DaysOwed(JsonElement settlement)
    {
        Assert.True(settlement.TryGetProperty("daysOwed", out var owed), "daysOwed is missing");
        return owed.GetDecimal();
    }

    private static async Task<JsonElement> GetOverviewAsync(HttpClient client, string person, int year)
    {
        using var response = await client.GetAsync($"/api/balance/{person}/year-overview?year={year}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> GetSummaryVacationAsync(
        HttpClient client, string person, int year, int month)
    {
        using var response = await client.GetAsync($"/api/balance/{person}/summary?year={year}&month={month}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("entitlements").EnumerateArray()
            .Single(e => e.GetProperty("type").GetString() == Vacation);
    }

    private static JsonElement Category(JsonElement overview, string type) =>
        overview.GetProperty("categories").EnumerateArray()
            .Single(c => c.GetProperty("type").GetString() == type);

    internal static string Snapshot(
        decimal earned, decimal carried, decimal used, decimal planned, bool terminated,
        bool deferred = false) =>
        JsonSerializer.Serialize(
            new VacationSettlementSnapshot
            {
                Earned = earned,
                CarryoverIn = carried,
                Used = used,
                Planned = planned,
                AnnualQuota = 25m,
                CarryoverMax = 5m,
                ResetMonth = 9,
                OkVersion = "OK24",
                AgreementCode = "AC",
                SettlementBoundaryDate = new DateOnly(2025, 11, 30),
                TerminationDate = terminated ? new DateOnly(2025, 11, 30) : null,
                DeferredDisposition = deferred,
            },
            // The camelCase options the settlement writer stores snapshots with.
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

    public sealed class Fixture : IAsyncLifetime
    {
        private TestFixtures.DockerHarness _harness = null!;

        public StatsTidWebApplicationFactory Base { get; private set; } = null!;
        public WebApplicationFactory<Program> December { get; private set; } = null!;
        public WebApplicationFactory<Program> September { get; private set; } = null!;
        public WebApplicationFactory<Program> February { get; private set; } = null!;

        public async Task InitializeAsync()
        {
            _harness = await TestFixtures.DockerHarness.StartAsync();
            await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(_harness.ConnectionString);
            // The leaver job would settle or deactivate the seeded people behind the tests' backs.
            Base = new StatsTidWebApplicationFactory(_harness.ConnectionString, withoutLeaverJob: true);
            December = Base.WithFixedToday(new DateOnly(2025, 12, 15));
            September = Base.WithFixedToday(new DateOnly(2026, 9, 15));
            February = Base.WithFixedToday(new DateOnly(2026, 2, 16));
            // Boot the seeders before any person is inserted.
            using var a = Base.CreateClient();
            using var b = December.CreateClient();
            using var c = September.CreateClient();
            using var d = February.CreateClient();
        }

        public async Task DisposeAsync()
        {
            December?.Dispose();
            September?.Dispose();
            February?.Dispose();
            Base?.Dispose();
            if (_harness is not null)
                await _harness.DisposeAsync();
        }

        public async Task<string> NewPersonAsync(string agreement = "AC")
        {
            var id = "emp_s157_debt_" + Guid.NewGuid().ToString("N")[..8];
            await RegressionSeed.SeedEmployeeAsync(_harness.ConnectionString, id, Org, agreement, "OK24");
            return id;
        }

        /// <summary>A person who left on 30 November 2025 and is deactivated.</summary>
        public async Task<string> NewLeaverAsync()
        {
            var id = await NewPersonAsync();
            await ExecAsync(
                """
                UPDATE users SET employment_end_date = DATE '2025-11-30', is_active = FALSE,
                                 end_date_deactivated = TRUE, updated_at = NOW()
                WHERE user_id = @e
                """, ("e", id));
            return id;
        }

        /// <summary>The criterion 26 leaver: 10 + 1 − 13 = −2 in ferieår 2025, 3 days planned.</summary>
        public async Task<string> DebtLeaverAsync()
        {
            var id = await NewLeaverAsync();
            await BalanceAsync(id, 2025, carried: 1m, used: 13m, planned: 3m);
            await SettlementAsync(id, 2025, "TERMINATION", "PENDING_REVIEW", forfeit: 2m,
                Snapshot(earned: 10m, carried: 1m, used: 13m, planned: 3m, terminated: true));
            return id;
        }

        /// <summary>10 + 2 − 5 = 7 days left in the leaving year, settled.</summary>
        public async Task<string> SettledLeavingYearAsync()
        {
            var id = await NewLeaverAsync();
            await BalanceAsync(id, 2025, carried: 2m, used: 5m, planned: 3m);
            await SettlementAsync(id, 2025, "TERMINATION", "SETTLED", forfeit: 0m,
                Snapshot(earned: 10m, carried: 2m, used: 5m, planned: 3m, terminated: true));
            return id;
        }

        /// <summary>The leaver's earlier ferieår 2024, waiting: 20 + 2 − 15 − 3 = 4.</summary>
        public async Task<string> WaitingEarlierYearAsync()
        {
            var id = await NewLeaverAsync();
            await BalanceAsync(id, 2024, carried: 2m, used: 15m, planned: 3m);
            await SettlementAsync(id, 2024, "YEAR_END", "PENDING_REVIEW", forfeit: 4m,
                Snapshot(earned: 20m, carried: 2m, used: 15m, planned: 3m, terminated: true, deferred: true));
            return id;
        }

        public Task HiredAsync(string person, DateOnly hired) => ExecAsync(
            "UPDATE users SET employment_start_date = @d WHERE user_id = @e", ("d", hired), ("e", person));

        public Task BalanceAsync(string person, int year, decimal carried, decimal used, decimal planned) =>
            ExecAsync(
                """
                INSERT INTO entitlement_balances
                    (balance_id, employee_id, entitlement_type, entitlement_year,
                     total_quota, used, planned, carryover_in, updated_at)
                VALUES (gen_random_uuid(), @e, 'VACATION', @y, 25, @used, @planned, @carried, NOW())
                """,
                ("e", person), ("y", year), ("used", used), ("planned", planned), ("carried", carried));

        public Task SettlementAsync(
            string person, int year, string trigger, string state, decimal forfeit, string snapshot) =>
            ExecAsync(
                """
                INSERT INTO vacation_settlements
                    (employee_id, entitlement_type, entitlement_year, sequence,
                     settlement_state, trigger, snapshot, transfer_days, payout_days, forfeit_days, version)
                VALUES (@e, 'VACATION', @y, 1, @state, @trigger, @snapshot::jsonb, 0, 0, @forfeit, 1)
                """,
                ("e", person), ("y", year), ("state", state), ("trigger", trigger),
                ("snapshot", snapshot), ("forfeit", forfeit));

        public Task ExecAsync(string sql, params (string Name, object Value)[] parameters) =>
            S120ContractAssert.ExecAsync(_harness.ConnectionString, sql, parameters);
    }
}
