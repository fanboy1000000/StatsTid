using System.Net;
using System.Text.Json;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Contracts;
using StatsTid.Tests.Regression.HrFollowUp;
using static StatsTid.Tests.Regression.HrFollowUp.VacationDebtWorld;

namespace StatsTid.Tests.Regression.Balance;

/// <summary>
/// What the employee, HR and a leader read about a vacation debt
/// (REFINEMENT-15706-r3, criteria 18 and 19). Mette: 21.99 earned, 25 taken, 3.01 owed in ferieår 2025.
/// </summary>
[Trait("Category", "Docker")]
public sealed class VacationDebtBalanceTests : IClassFixture<VacationDebtWorld>
{
    private static readonly DateTimeOffset Clock = Noon(2026, 10, 12);
    private const string Reason = "hemmelig-begrundelse";

    private readonly VacationDebtWorld _w;

    public VacationDebtBalanceTests(VacationDebtWorld w) => _w = w;

    /// <summary>Criterion 18: a waiting case is shown whichever year is on screen; the leader gets none.
    /// <para><b>Red:</b> the case leaks to the leader, or is shown only in one year.</para></summary>
    [Theory]
    [InlineData(2025)]
    [InlineData(2026)]
    [InlineData(2027)]
    public async Task Waiting_ShownInAnyYear_EmptyForALeader(int year)
    {
        var (org, host, person) = await MetteAsync();
        using var self = S120ContractAssert.EmployeeClient(host, person, org);
        using var leader = S120ContractAssert.LeaderClient(host, "leader_" + org, org);

        var debt = Assert.Single(await DebtsAsync(self, person, year));

        Assert.Equal(2025, debt.GetProperty("entitlementYear").GetInt32());
        Assert.Equal("WAITING", debt.GetProperty("state").GetString());
        Assert.Equal(3.01m, Number(debt, "daysOwed"));
        Assert.Equal(JsonValueKind.Null, debt.GetProperty("decidedOn").ValueKind);
        Assert.Empty(await DebtsAsync(leader, person, year));
    }

    /// <summary>Criterion 18: decided cases show outcome and date, never the reason, only in the year the
    /// vacation year ended (2026); the leader gets nothing.
    /// <para><b>Red:</b> the reason leaks; the decided case follows the employee to every year.</para></summary>
    [Theory]
    [InlineData("CLAIMED")]
    [InlineData("GIVEN_UP")]
    public async Task Decided_ShownInTheYearItEnded_WithoutTheReason(string outcome)
    {
        var (org, host, person) = await MetteAsync();
        using var hr = Hr(host, org);
        await DecideAsync(hr, person, 2025, outcome, 21.99m, 0m, 25m, reason: Reason);
        using var self = S120ContractAssert.EmployeeClient(host, person, org);
        using var leader = S120ContractAssert.LeaderClient(host, "leader_" + org, org);

        using var response = await self.GetAsync($"/api/balance/{person}/year-overview?year=2026");
        await ExpectAsync(response, HttpStatusCode.OK);
        var raw = await response.Content.ReadAsStringAsync();
        var debt = Assert.Single(Member(JsonDocument.Parse(raw).RootElement, "vacationDebts").EnumerateArray().ToList());

        Assert.Equal(outcome, debt.GetProperty("state").GetString());
        Assert.Equal(3.01m, Number(debt, "daysOwed"));
        Assert.Equal("2026-10-12", debt.GetProperty("decidedOn").GetString());
        Assert.DoesNotContain(Reason, raw, StringComparison.Ordinal);
        Assert.Empty(await DebtsAsync(self, person, 2025));
        Assert.Empty(await DebtsAsync(self, person, 2027));
        Assert.Empty(await DebtsAsync(leader, person, 2026));
    }

    /// <summary>Criterion 18: a withdrawn claim is its own state; a changed case with nothing owed now says so;
    /// days given up that are now 0 show no line.</summary>
    [Fact]
    public async Task Withdrawn_ChangedAtZero_AndGivenUpAtZero()
    {
        var (org, host, claimed) = await MetteAsync();
        var givenUp = await _w.MetteAsync(org, "given");
        using var hr = Hr(host, org);
        await DecideAsync(hr, claimed, 2025, "CLAIMED", 21.99m, 0m, 25m);
        await DecideAsync(hr, givenUp, 2025, "GIVEN_UP", 21.99m, 0m, 25m);
        await _w.HiredAsync(claimed, null);
        await _w.HiredAsync(givenUp, null);
        using var claimedSelf = S120ContractAssert.EmployeeClient(host, claimed, org);
        using var givenSelf = S120ContractAssert.EmployeeClient(host, givenUp, org);

        var changed = Assert.Single(await DebtsAsync(claimedSelf, claimed, 2025));
        Assert.Equal("CHANGED", changed.GetProperty("state").GetString());
        Assert.Equal(0m, Number(changed, "daysOwed"));
        Assert.Empty(await DebtsAsync(givenSelf, givenUp, 2026));

        await DecideAsync(hr, claimed, 2025, "WITHDRAWN", 25m, 0m, 25m, version: 1);
        var withdrawn = Assert.Single(await DebtsAsync(claimedSelf, claimed, 2026));
        Assert.Equal("WITHDRAWN", withdrawn.GetProperty("state").GetString());
        Assert.Equal("2026-10-12", withdrawn.GetProperty("decidedOn").GetString());
    }

    /// <summary>Criterion 20: a year that cannot be worked out is left out of the employee's page (it says
    /// nothing, not 0).</summary>
    [Fact]
    public async Task UnworkableYear_LeftOut()
    {
        var (org, host, person) = await MetteAsync();
        await _w.ExecAsync("DELETE FROM employee_profiles WHERE employee_id = @e", ("e", person));
        using var self = S120ContractAssert.EmployeeClient(host, person, org);

        Assert.Empty(await DebtsAsync(self, person, 2026));
    }

    /// <summary>Criterion 19: the monthly balance of a settled year with 3.01 owed: the employee and HR read
    /// -3.01 (and 3.01 owed), a leader of a sent month reads the recorded 0; decided, all three read 0; changed
    /// again to 4.01 (26 taken): -4.01, -4.01 and 0.
    /// <para><b>Red:</b> the leader sees the debt, or sees HR decide.</para></summary>
    [Fact]
    public async Task SettledYear_MonthlyBalance_EmployeeAndHrSeeTheDebt_TheLeaderTheRecordedNumber()
    {
        var (org, host, person) = await SettledAsync();
        using var self = S120ContractAssert.EmployeeClient(host, person, org);
        using var hr = Hr(host, org);
        using var leader = S120ContractAssert.LeaderClient(host, "leader_" + org, org);

        await AssertSummaryAsync(self, person, -3.01m, 3.01m);
        await AssertSummaryAsync(hr, person, -3.01m, 3.01m);
        await AssertSummaryAsync(leader, person, 0m, 0m);

        await DecideAsync(hr, person, 2025, "CLAIMED", 21.99m, 0m, 25m);
        await AssertSummaryAsync(self, person, 0m, 0m);
        await AssertSummaryAsync(hr, person, 0m, 0m);
        await AssertSummaryAsync(leader, person, 0m, 0m);

        await _w.TakenAsync(person, 2025, 26m);
        await AssertSummaryAsync(self, person, -4.01m, 4.01m);
        await AssertSummaryAsync(hr, person, -4.01m, 4.01m);
        await AssertSummaryAsync(leader, person, 0m, 0m);
    }

    /// <summary>HR in one organisation who is a leader in the employee's reads as a leader: the scope that lets
    /// them in decides, not their primary role.
    /// <para><b>Red:</b> the primary role decides, and the debt is shown.</para></summary>
    [Fact]
    public async Task HrElsewhere_LeaderHere_ReadsAsALeader()
    {
        var (org, host, person) = await SettledAsync();
        var elsewhere = NewOrg();
        await _w.PersonAsync(elsewhere); // the other organisation exists
        using var mixed = S120ContractAssert.ActorClient(
            host, "mixed_" + org, StatsTidRoles.LocalHR, elsewhere,
            new RoleScope(StatsTidRoles.LocalHR, elsewhere, "ORG_ONLY"),
            new RoleScope(StatsTidRoles.LocalLeader, org, "ORG_ONLY"));

        Assert.Empty(await DebtsAsync(mixed, person, 2026));
        await AssertSummaryAsync(mixed, person, 0m, 0m);
    }

    /// <summary>A settled year that cannot be worked out now keeps its recorded balance.
    /// <para><b>Red:</b> the balance fails, or shows another number.</para></summary>
    [Fact]
    public async Task UnworkableSettledYear_KeepsTheRecordedNumber()
    {
        var (org, host, person) = await SettledAsync();
        await _w.ExecAsync("DELETE FROM employee_profiles WHERE employee_id = @e", ("e", person));
        using var self = S120ContractAssert.EmployeeClient(host, person, org);

        await AssertSummaryAsync(self, person, 0m, 0m);
    }

    /// <summary>Criterion 26: a year waiting for review, 25 earned, 5 brought in, 20 taken, 5 days flagged. With no
    /// debt all three read the recorded 5. The hire date is then corrected to 1 March 2026 (12.48 earned): the
    /// employee and HR read -2.52, with nothing about to lapse, and the leader still the recorded 5. The same
    /// after HR has decided, as long as the days are owed. The year overview's vacation category says the same.
    /// <para><b>Red:</b> days are shown as left where days are owed, before or after the decision.</para></summary>
    [Fact]
    public async Task YearWaitingForReview_EmployeeAndHrSeeTheDebt_TheLeaderTheRecordedNumber()
    {
        var org = NewOrg();
        var host = _w.At(Clock);
        var person = await _w.PersonAsync(org);
        await _w.TakenAsync(person, 2025, 20m, broughtIn: 5m);
        await _w.SettlementAsync(person, 2025, "YEAR_END", "PENDING_REVIEW", forfeit: 5m, used: 20m);
        await SendMarchAsync(person, org);
        using var self = S120ContractAssert.EmployeeClient(host, person, org);
        using var hr = Hr(host, org);
        using var leader = S120ContractAssert.LeaderClient(host, "leader_" + org, org);

        foreach (var reader in new[] { self, hr, leader })
        {
            await AssertSummaryAsync(reader, person, 5m, 0m, waiting: 5m);
            await AssertOverviewAsync(reader, person, 0m, waiting: 5m);
        }

        await _w.HiredAsync(person, new DateOnly(2026, 3, 1));
        await AssertSummaryAsync(self, person, -2.52m, 2.52m, waiting: 0m);
        await AssertSummaryAsync(hr, person, -2.52m, 2.52m, waiting: 0m);
        await AssertSummaryAsync(leader, person, 5m, 0m, waiting: 5m);
        await AssertOverviewAsync(self, person, 2.52m, waiting: 0m);
        await AssertOverviewAsync(hr, person, 2.52m, waiting: 0m);
        await AssertOverviewAsync(leader, person, 0m, waiting: 5m);

        await DecideAsync(hr, person, 2025, "GIVEN_UP", 12.48m, 5m, 20m);
        await AssertSummaryAsync(self, person, -2.52m, 2.52m, waiting: 0m);
        await AssertSummaryAsync(hr, person, -2.52m, 2.52m, waiting: 0m);
        await AssertSummaryAsync(leader, person, 5m, 0m, waiting: 5m);
        await AssertOverviewAsync(self, person, 2.52m, waiting: 0m);
        await AssertOverviewAsync(hr, person, 2.52m, waiting: 0m);
        await AssertOverviewAsync(leader, person, 0m, waiting: 5m);
    }

    /// <summary>GUARD, green on the base: a leader reads the recorded number of a settled year.
    /// <para><b>Red:</b> the live minus is given to every reader.</para></summary>
    [Fact]
    [Trait("S159", "GUARD")]
    public async Task Guard_Leader_SettledYear_ReadsTheRecordedNumber()
    {
        var (org, host, person) = await SettledAsync();
        using var leader = S120ContractAssert.LeaderClient(host, "leader_" + org, org);

        await AssertSummaryAsync(leader, person, 0m, 0m);
    }

    // ═══ helpers ═══

    private async Task<(string Org, Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> Host, string Person)>
        MetteAsync()
    {
        var org = NewOrg();
        var host = _w.At(Clock);
        return (org, host, await _w.MetteAsync(org));
    }

    /// <summary>Mette with a settled 2025 row and March 2026 sent to the leader.</summary>
    private async Task<(string Org, Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> Host, string Person)>
        SettledAsync()
    {
        var (org, host, person) = await MetteAsync();
        await _w.SettlementAsync(person, 2025, "YEAR_END", "SETTLED", used: 25m);
        await SendMarchAsync(person, org);
        return (org, host, person);
    }

    private Task SendMarchAsync(string person, string org) => _w.ExecAsync(
        """
        INSERT INTO approval_periods
            (period_id, employee_id, org_id, period_start, period_end, period_type, status, agreement_code,
             ok_version, submitted_at, submitted_by)
        VALUES (gen_random_uuid(), @e, @o, DATE '2026-03-01', DATE '2026-03-31', 'MONTHLY', 'SUBMITTED', 'AC',
                'OK24', NOW(), @e)
        """, ("e", person), ("o", org));

    private static async Task<List<JsonElement>> DebtsAsync(HttpClient client, string person, int year)
    {
        var overview = await ReadOkAsync(client, $"/api/balance/{person}/year-overview?year={year}");
        return Member(overview, "vacationDebts").EnumerateArray().ToList();
    }

    /// <summary><paramref name="waiting"/>: the days shown as waiting for review, when the year does.</summary>
    private static async Task AssertSummaryAsync(
        HttpClient client, string person, decimal remaining, decimal owed, decimal waiting = 0m)
    {
        var summary = await ReadOkAsync(client, $"/api/balance/{person}/summary?year=2026&month=3");
        var vacation = summary.GetProperty("entitlements").EnumerateArray()
            .Single(e => e.GetProperty("type").GetString() == "VACATION");
        Assert.Equal(remaining, Number(vacation, "remaining"));
        AssertSettlement(vacation.GetProperty("settlement"), owed, waiting);
    }

    /// <summary>The vacation category of 2026: the vacation year 2025, which ended that year.</summary>
    private static async Task AssertOverviewAsync(HttpClient client, string person, decimal owed, decimal waiting)
    {
        var overview = await ReadOkAsync(client, $"/api/balance/{person}/year-overview?year=2026");
        var vacation = overview.GetProperty("categories").EnumerateArray()
            .Single(c => c.GetProperty("type").GetString() == "VACATION");
        Assert.Equal(waiting, Number(vacation, "expiring"));
        AssertSettlement(vacation.GetProperty("settlement"), owed, waiting);
    }

    private static void AssertSettlement(JsonElement settlement, decimal owed, decimal waiting)
    {
        Assert.Equal(owed, Number(settlement, "daysOwed"));
        Assert.Equal(waiting, Number(settlement, "forfeitDays"));
        Assert.Equal(waiting > 0m, settlement.GetProperty("forfeitPending").GetBoolean());
    }
}
