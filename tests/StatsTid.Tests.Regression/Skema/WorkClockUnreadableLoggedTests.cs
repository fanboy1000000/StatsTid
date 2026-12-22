using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using StatsTid.Tests.Regression.Overtime;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S152 / TASK-15210 (AC-7, REF "Clock times on the server"): a read that meets an unreadable stored period logs it by
/// the employee's id and the date, without the stored text. The wording is pinned by the unit
/// <c>WorkClockLoggingTests</c>; this class proves that the readers call it.
///
/// <para><b>CI-pending</b> (Docker).</para>
/// </summary>
[Trait("Category", "Docker")]
[Trait("S152", "GATE")]
public sealed class WorkClockUnreadableLoggedTests : WorkClockTestBase, IClassFixture<SkemaCellClearFixture>
{
    public WorkClockUnreadableLoggedTests(SkemaCellClearFixture fx) : base(fx) { }

    /// <summary>
    /// <b>Red conditions</b> (mutation, once per reader): drop that reader's log call; no line names the employee.
    /// </summary>
    [Theory]
    [InlineData("month")]
    [InlineData("year-overview")]
    [InlineData("team-overview")]
    [InlineData("breakdown")]
    public async Task AReader_LogsTheUnreadablePeriod(string reader)
    {
        var (emp, leader) = await SeedMonthAsync((GoodStart, GoodEnd), ("ab:cd", "12:00"));
        await InsertPeriodAsync(emp, "EMPLOYEE_APPROVED", LeaderOrg, "HK");
        var logs = new OvertimeSelfDecisionFixture.CapturingLogProvider();
        using var host = Fx.Host.WithWebHostBuilder(b => b.ConfigureLogging(l => l.AddProvider(logs)));
        var (caller, url) = reader switch
        {
            "month" => (SelfClient(emp), $"/api/skema/{emp}/month?year={Year}&month={Month}"),
            "year-overview" => (SelfClient(emp), $"/api/balance/{emp}/year-overview?year={Year}"),
            "team-overview" => (LeaderClient(leader), $"/api/approval/team-overview?year={Year}&month={Month}"),
            _ => (LeaderClient(leader), $"/api/approval/{emp}/allocation-breakdown?year={Year}&month={Month}"),
        };
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = caller.DefaultRequestHeaders.Authorization;

        await GetJsonAsync(client, url);

        var line = Assert.Single(logs.Snapshot(), l => l.Category.EndsWith(".WorkClock", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Contains(emp, line.Message);
        Assert.Contains(D(Mon8), line.Message);
        Assert.DoesNotContain("ab:cd", line.Message);
    }
}
