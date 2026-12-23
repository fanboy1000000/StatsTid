using System.Reflection;
using StatsTid.Infrastructure;

namespace StatsTid.Tests.Regression.HrFollowUp;

/// <summary>
/// S153 / TASK-15316 (PLAN-s153 C9; rulings 15316-c1) — the edges of HR's payroll list: rows that name no
/// settlement or no user, a moved employee, days across midnight and the change of clocks, and the plan of
/// the query.
/// </summary>
[Trait("Category", "Docker")]
public sealed class HrFollowUpPayrollEdgeTests : HrPayrollUndeliveredFixture
{
    /// <summary>A failed reversal sits at the even sequence after its settlement, where no settlement row
    /// is. Red conditions: join the settlement with an inner join (global loses it); show HR a given-up
    /// payout whose settlement is missing.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task GivenUpReversal_WithoutASettlementRow_IsForGlobalScopeOnly()
    {
        await SeedEmployeeAsync("rev_failed", OrgA);
        await SeedSettlementAsync("rev_failed", sequence: 1, state: "REVERSED");
        await SeedPreparedLineAsync("rev_failed", sequence: 1);
        await SeedGivenUpAsync("rev_failed", At("2025-11-08T09:00:00Z"), sequence: 2);

        var hrRoot = await ReadAsync(Hr());
        Assert.Empty(Items(hrRoot));
        Assert.Equal(0, hrRoot.GetProperty("count").GetInt32());
        AssertNull(hrRoot, "oldestAnchor");

        var item = Item(await ReadAsync(Admin()), "rev_failed");
        Assert.Equal("PAYOUT", item.GetProperty("kind").GetString());
        Assert.Equal("GIVEN_UP", item.GetProperty("reason").GetString());
    }

    /// <summary>Red conditions: join the user with an inner join (global loses the message); let a row
    /// without an organisation into HR's list, count or oldest day.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task MessageWithoutAUserRow_IsForGlobalScopeOnly_WithItsId()
    {
        await SeedEmployeeAsync("known", OrgA);
        await SeedMessageAsync("no_user_row", At("2025-11-03T09:00:00Z"));
        await SeedMessageAsync("known", At("2025-11-10T09:00:00Z"));

        var hrRoot = await ReadAsync(Hr());
        Assert.Equal(new[] { "known" }, Employees(hrRoot));
        Assert.Equal(1, hrRoot.GetProperty("count").GetInt32());
        Assert.Equal("2025-11-10", hrRoot.GetProperty("oldestAnchor").GetString());

        var adminRoot = await ReadAsync(Admin());
        Assert.Equal(new[] { "no_user_row", "known" }, Employees(adminRoot));
        Assert.Equal("2025-11-03", adminRoot.GetProperty("oldestAnchor").GetString());
        AssertNull(Items(adminRoot)[0], "displayName", "orgId");
    }

    /// <summary>Red conditions: scope by anything but the person's current organisation.</summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task MovedEmployee_IsSeenByTheNewOrganisationOnly()
    {
        await SeedEmployeeAsync("moved", OrgA);
        await SeedEmployeeAsync("stays_b", OrgB); // creates organisation B
        await SeedMessageAsync("moved", At("2025-11-07T09:00:00Z"));
        Assert.Equal(new[] { "moved" }, Employees(await ReadAsync(Hr())));
        Assert.Empty(Items(await ReadAsync(Hr(OrgB))));

        await ExecAsync("UPDATE users SET primary_org_id = @p0, version = version + 1 WHERE user_id = @p1", OrgB, "moved");

        var oldOrg = await ReadAsync(Hr());
        Assert.Equal(0, oldOrg.GetProperty("count").GetInt32());
        AssertNull(oldOrg, "oldestAnchor");
        Assert.Equal(OrgB, Item(await ReadAsync(Hr(OrgB)), "moved").GetProperty("orgId").GetString());
    }

    /// <summary>
    /// Two rows an hour apart, on either side of a Copenhagen midnight. Red conditions: a fixed +1 offset
    /// (the summer and autumn cases), a fixed +2 offset (the spring case), UTC days, elapsed 24-hour periods.
    /// </summary>
    [Theory]
    [Trait("S153", "GATE")]
    // Summer: now is 16 July 00:30.
    [InlineData("2025-07-15T22:30:00Z", "2025-07-16", "2025-07-14T21:30:00Z", 2, "2025-07-14T22:30:00Z", 1)]
    // Clocks went back on 26 October: now is 27 October 00:30, the rows 25 October 23:30 and 26 October 00:30.
    [InlineData("2025-10-26T23:30:00Z", "2025-10-27", "2025-10-25T21:30:00Z", 2, "2025-10-25T22:30:00Z", 1)]
    // Clocks went forward on 30 March: now is 31 March 00:30, the rows 29 March 23:30 and 30 March 00:30.
    [InlineData("2025-03-30T22:30:00Z", "2025-03-31", "2025-03-29T22:30:00Z", 2, "2025-03-29T23:30:00Z", 1)]
    public async Task DaysWaiting_AreCopenhagenCalendarDays_InSummerAndAcrossTheChangeOfClocks(
        string now, string today, string before, int daysBefore, string after, int daysAfter)
    {
        await SeedEmployeeAsync("day_before", OrgA);
        await SeedEmployeeAsync("day_after", OrgA);
        await SeedMessageAsync("day_before", At(before));
        await SeedMessageAsync("day_after", At(after));

        var root = await ReadAsync(HrAt(At(now)));

        Assert.Equal(today, root.GetProperty("today").GetString());
        Assert.Equal(new[] { "day_before", "day_after" }, Employees(root));
        Assert.Equal(new[] { daysBefore, daysAfter },
            Items(root).Select(i => i.GetProperty("daysWaiting").GetInt32()).ToArray());
    }

    /// <summary>A row can be stamped just after the "today" the list counts to. Red before the clamp:
    /// "Expected: 0, Actual: -1".</summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task DaysWaiting_IsNeverBelowZero()
    {
        await SeedEmployeeAsync("ahead", OrgA);
        await SeedMessageAsync("ahead", At("2025-11-12T23:30:00Z")); // 13 November in Copenhagen; today is the 12th

        Assert.Equal(0, Item(await ReadAsync(Hr()), "ahead").GetProperty("daysWaiting").GetInt32());
    }

    /// <summary>
    /// Finished rows cost nothing: the list finds the open ones through a partial index. The text explained
    /// is the repository's own. Red before the index: the plan holds "Seq Scan on settlement_payroll_inbox".
    /// Mutation: write the query's status condition so that the index's no longer follows from it.
    /// </summary>
    [Fact]
    [Trait("S153", "RED")]
    public async Task ThePlan_ReadsOpenInboxRowsThroughTheirIndex()
    {
        await SeedEmployeeAsync("plan", OrgA);
        await SeedSettlementAsync("plan");
        await SeedGivenUpAsync("plan", At("2025-11-07T09:00:00Z"));
        await ExecAsync(
            """
            INSERT INTO settlement_payroll_inbox
                (source_event_id, employee_id, entitlement_type, entitlement_year, sequence, bucket,
                 processing_status, attempts, created_at, updated_at, processed_at)
            SELECT gen_random_uuid(), 'plan', 'VACATION', 2024, 1,
                   CASE WHEN n % 2 = 0 THEN '_EVENT' ELSE 'AUTO_PAYOUT_24' END, 'PROCESSED', 1, @p0, @p0, @p0
            FROM generate_series(1, 20000) AS n
            """, At("2025-10-01T09:00:00Z"));
        await ExecAsync("ANALYZE settlement_payroll_inbox");
        await ExecAsync("ANALYZE vacation_settlements");

        var sql = (string)typeof(HrFollowUpPayrollReadRepository)
            .GetField("SelectUndeliveredSql", BindingFlags.NonPublic | BindingFlags.Static)!
            .GetRawConstantValue()!;

        foreach (var allOrgs in new[] { false, true })
        {
            var plan = await ExplainAsync(sql, allOrgs ? [] : [OrgA], allOrgs);
            Assert.DoesNotContain("Seq Scan on settlement_payroll_inbox", plan);
            Assert.Contains("idx_settlement_payroll_inbox_open", plan);
        }
    }
}
