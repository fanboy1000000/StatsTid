using System.Net;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S152 / TASK-15210-T, AC-9: three periods of 1:00:12 are 10 836 seconds = 3,01 h for the day, not the 3,00
/// that rounding each period first gives. With 3,01 project hours the send check, the team overview and the
/// breakdown find Monday 8 June balanced; with 3,00 none of them does.
///
/// <para><b>CI-pending</b> (Docker).</para>
/// </summary>
[Trait("Category", "Docker")]
[Trait("S152", "GUARD")]
public sealed class WorkClockDayRoundingRouteTests : WorkClockTestBase, IClassFixture<SkemaCellClearFixture>
{
    public WorkClockDayRoundingRouteTests(SkemaCellClearFixture fx) : base(fx) { }

    private async Task<(string Employee, string Leader)> SeedRoundingMonthAsync(decimal projectHours)
    {
        var (emp, leader) = await SeedMonthAsync(
            ("08:00:00", "09:00:12"), ("10:00:00", "11:00:12"), ("12:00:00", "13:00:12"));
        await ExecAsync("UPDATE time_entries_projection SET hours = @h WHERE employee_id = @e", ("h", projectHours), ("e", emp));
        return (emp, leader);
    }

    /// <summary>
    /// <b>Red conditions</b> (mutation): let the send check round each period itself (3 x 1,00 = 3,00): 3,01
    /// project hours are refused (200 expected) and 3,00 are sent (422 expected).
    /// </summary>
    [Theory]
    [InlineData("3.01", true)]
    [InlineData("3.00", false)]
    public async Task SendCheck_JudgesTheDayRoundedOnce(string hours, bool balanced)
    {
        var (emp, _) = await SeedRoundingMonthAsync(decimal.Parse(hours, System.Globalization.CultureInfo.InvariantCulture));

        var rsp = await SendAsync(emp);

        if (balanced)
        {
            await AssertStatusAsync(rsp, HttpStatusCode.OK, "send");
            return;
        }
        var body = await RefusalAsync(rsp, HttpStatusCode.UnprocessableEntity);
        Assert.Equal("allocation", body.GetProperty("kind").GetString());
        var day = Assert.Single(body.GetProperty("unbalancedDays").EnumerateArray().ToList());
        Assert.Equal(D(Mon8), day.GetProperty("date").GetString());
        Assert.Equal(3.01m, day.GetProperty("worked").GetDecimal());
        Assert.Equal(3.00m, day.GetProperty("allocated").GetDecimal());
    }

    /// <summary>
    /// <b>Red conditions</b> (mutation): let the team overview round each period itself; <c>hasWarning</c> flips
    /// in both cases.
    /// </summary>
    [Theory]
    [InlineData("3.01", true)]
    [InlineData("3.00", false)]
    public async Task TeamOverview_JudgesTheDayRoundedOnce(string hours, bool balanced)
    {
        var (emp, leader) = await SeedRoundingMonthAsync(decimal.Parse(hours, System.Globalization.CultureInfo.InvariantCulture));
        await InsertPeriodAsync(emp, "SUBMITTED", LeaderOrg, "HK");

        var row = await TeamRowAsync(leader, emp);

        Assert.Equal(!balanced, row.GetProperty("hasWarning").GetBoolean());
    }

    /// <summary>
    /// <b>Red conditions</b> (mutation): let the breakdown round each period itself; <c>worked</c> reads 3,00
    /// and <c>hasAllocationImbalance</c> flips.
    /// </summary>
    [Theory]
    [InlineData("3.01", true)]
    [InlineData("3.00", false)]
    public async Task Breakdown_JudgesTheDayRoundedOnce(string hours, bool balanced)
    {
        var (emp, leader) = await SeedRoundingMonthAsync(decimal.Parse(hours, System.Globalization.CultureInfo.InvariantCulture));
        await InsertPeriodAsync(emp, "SUBMITTED", LeaderOrg, "HK");

        var body = await BreakdownAsync(LeaderClient(leader), emp);

        Assert.Equal(3.01m, body.GetProperty("worked").GetDecimal());
        Assert.Equal(!balanced, body.GetProperty("hasAllocationImbalance").GetBoolean());
    }
}
