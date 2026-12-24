namespace StatsTid.Tests.Regression.Settlement;

/// <summary>
/// S156 / TASK-15609 — two settlement outcomes that counting by the day must NOT change
/// (REFINEMENT-s156-r3 C-7c, C-7d; ruling 15). Both pass before the change.
/// </summary>
[Trait("Category", "Docker")]
public sealed class VacationByDayGuardTests : IClassFixture<VacationByDayDatabase>
{
    private const string Vacation = "VACATION";
    private const string YearEnd = "YEAR_END";

    private readonly VacationByDayDatabase _db;

    public VacationByDayGuardTests(VacationByDayDatabase db) => _db = db;

    /// <summary>
    /// C-7c. Last day 10 October 2026; the vacation year that ended 31 August 2026 is still open: the whole
    /// year was earned (25), it goes to HR's review, and nothing is paid out by itself.
    /// <para>GUARD: passes today. Mutation: a leaver's earlier year runs the ordinary auto-partition (payout
    /// 5, a VacationAutoPaidOut event) instead of the deferred review.</para>
    /// </summary>
    [Fact]
    [Trait("S156", "GUARD")]
    public async Task C7c_LeaverAfterTheYearEnded_Earned25_ToReview_NothingPaidOut()
    {
        using var host = _db.Host(new DateOnly(2026, 10, 20));
        var employeeId = await _db.SeedEmployeeAsync("s156_c7c");
        await _db.MarkLeaverAsync(employeeId, new DateOnly(2026, 10, 10));

        Assert.True((await _db.SettleAsync(host, employeeId, Vacation, 2025, YearEnd)).DidSettle);

        var row = (await _db.ReadRowAsync(employeeId, Vacation, 2025))!;
        Assert.Equal("PENDING_REVIEW", row.State);
        Assert.Equal(25m, row.Number("earned"));
        Assert.Equal((0m, 0m, 25m), (row.Transfer, row.Payout, row.Forfeit));
        Assert.Null(row.Text("crystallizationBasis"));
        Assert.Single(await _db.ReadEventsAsync(employeeId, "SettlementManualReviewFlagged"));
        Assert.Empty(await _db.ReadEventsAsync(employeeId, "VacationAutoPaidOut"));
        Assert.Empty(await _db.ReadEventsAsync(employeeId, "VacationCarryoverExecuted"));
    }

    /// <summary>
    /// C-7d. An ordinary employee's full year (2021, nothing used, no transfer agreement): 25 earned, the
    /// fifth week (5 days) paid out by §24, the other 20 flagged for §34, no basis name.
    /// <para>GUARD: passes today. Mutation: stamp the termination basis name on a year-end snapshot, or give
    /// a full year less than 25.</para>
    /// </summary>
    [Fact]
    [Trait("S156", "GUARD")]
    public async Task C7d_OrdinaryFullYear_Earned25_Split0And5And20_NoBasisName()
    {
        using var host = _db.Host(new DateOnly(2027, 1, 15));
        var employeeId = await _db.SeedEmployeeAsync("s156_c7d");

        Assert.True((await _db.SettleAsync(host, employeeId, Vacation, 2021, YearEnd)).DidSettle);

        var row = (await _db.ReadRowAsync(employeeId, Vacation, 2021))!;
        Assert.Equal(25m, row.Number("earned"));
        Assert.Equal((0m, 5m, 20m), (row.Transfer, row.Payout, row.Forfeit));
        Assert.Null(row.Text("crystallizationBasis"));
    }
}
