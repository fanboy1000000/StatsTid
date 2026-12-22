namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S152 / TASK-15210-T, AC-7: the readers that survive an unreadable stored period today (Skema month, year
/// overview) must keep surviving it once all readers share one strict parser. The compliance read's twin is
/// <c>Compliance.WorkClockComplianceGuardTests</c>.
///
/// <para><b>CI-pending</b> (Docker).</para>
/// </summary>
[Trait("Category", "Docker")]
[Trait("S152", "GUARD")]
public sealed class WorkClockStoredUnreadableReaderGuardTests : WorkClockTestBase, IClassFixture<SkemaCellClearFixture>
{
    public WorkClockStoredUnreadableReaderGuardTests(SkemaCellClearFixture fx) : base(fx) { }

    /// <summary>
    /// The Skema month answers 200 and returns both periods as stored.
    ///
    /// <para><b>Red conditions</b> (mutation): let the shared parser throw on a value it cannot read; the status
    /// 200 assertion fails.</para>
    /// </summary>
    [Theory]
    [InlineData("DRAFT")]
    [InlineData("EMPLOYEE_APPROVED")]
    [InlineData("APPROVED")]
    public async Task SkemaMonth_Answers200_WithThePeriodsAsStored(string status)
    {
        var (emp, _) = await SeedMonthAsync((GoodStart, GoodEnd), ("ab:cd", "12:00"));
        await InsertPeriodAsync(emp, status, LeaderOrg, "HK");

        var body = await MonthAsync(emp, SelfClient(emp));

        var day = body.GetProperty("workTime").EnumerateArray().Single(d => d.GetProperty("date").GetString() == D(Mon8));
        var intervals = day.GetProperty("intervals").EnumerateArray()
            .Select(i => (i.GetProperty("start").GetString(), i.GetProperty("end").GetString())).ToArray();
        Assert.Equal(new (string?, string?)[] { (GoodStart, GoodEnd), ("ab:cd", "12:00") }, intervals);
    }

    /// <summary>
    /// The year overview answers 200 and June's worked hours are the good period's 7,4.
    ///
    /// <para><b>Red conditions</b> (mutation): let the shared parser throw; the status 200 assertion fails.</para>
    /// </summary>
    [Theory]
    [InlineData("DRAFT")]
    [InlineData("EMPLOYEE_APPROVED")]
    [InlineData("APPROVED")]
    public async Task YearOverview_Answers200_AndCountsTheGoodPeriod(string status)
    {
        var (emp, _) = await SeedMonthAsync((GoodStart, GoodEnd), ("ab:cd", "12:00"));
        await InsertPeriodAsync(emp, status, LeaderOrg, "HK");

        Assert.Equal(7.4m, await YearOverviewWorkedAsync(emp));
    }
}
