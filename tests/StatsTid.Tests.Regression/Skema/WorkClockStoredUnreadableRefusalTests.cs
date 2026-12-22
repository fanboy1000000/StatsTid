using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S152 / TASK-15210-T, AC-7 (plan C3): with a good and an unreadable period stored on one day, the readers that
/// fail today answer 200 and count only the good one, and sending or approving the month is refused with 422
/// <c>work_time_interval_unreadable</c> naming the date in <c>days</c>. The month is otherwise complete and
/// balanced on the good 7,4 h, so no other refusal can answer.
///
/// <para>An unreadable period counts 0: "8:5" (not <c>HH:mm</c>) is unreadable exactly as "ab:cd" is.</para>
///
/// <para><b>CI-pending</b> (Docker).</para>
/// </summary>
[Trait("Category", "Docker")]
[Trait("S152", "RED")]
public sealed class WorkClockStoredUnreadableRefusalTests : WorkClockTestBase, IClassFixture<SkemaCellClearFixture>
{
    public WorkClockStoredUnreadableRefusalTests(SkemaCellClearFixture fx) : base(fx) { }

    /// <summary>
    /// <b>Red conditions</b> (today): "ab:cd": the handler throws from <c>long.Parse</c> (500, or the exception
    /// reaches the test client). "8:5": 200, but the period is counted (worked over 7,4), so
    /// <c>hasWarning</c> is true on the sent months where false is expected (the DRAFT row withholds the figure
    /// and is green).
    /// </summary>
    [Theory]
    [InlineData("DRAFT", "ab:cd")]
    [InlineData("EMPLOYEE_APPROVED", "ab:cd")]
    [InlineData("APPROVED", "ab:cd")]
    [InlineData("EMPLOYEE_APPROVED", "8:5")]
    [InlineData("APPROVED", "8:5")]
    public async Task TeamOverview_Answers200_AndCountsTheGoodPeriodOnly(string status, string bad)
    {
        var (emp, leader) = await SeedMonthAsync((GoodStart, GoodEnd), (bad, "12:00"));
        await InsertPeriodAsync(emp, status, LeaderOrg, "HK");

        var row = await TeamRowAsync(leader, emp);

        Assert.Equal(status, row.GetProperty("status").GetString());
        if (status != "DRAFT")
            Assert.False(row.GetProperty("hasWarning").GetBoolean());
    }

    /// <summary>
    /// <b>Red conditions</b> (today): "ab:cd": <c>long.Parse</c> throws. "8:5": <c>worked</c> is above 7,4.
    /// </summary>
    [Theory]
    [InlineData("DRAFT", "ab:cd")]
    [InlineData("EMPLOYEE_APPROVED", "ab:cd")]
    [InlineData("APPROVED", "ab:cd")]
    [InlineData("EMPLOYEE_APPROVED", "8:5")]
    public async Task Breakdown_Answers200_AndCountsTheGoodPeriodOnly(string status, string bad)
    {
        var (emp, leader) = await SeedMonthAsync((GoodStart, GoodEnd), (bad, "12:00"));
        await InsertPeriodAsync(emp, status, LeaderOrg, "HK");

        var body = await BreakdownAsync(await BreakdownClientAsync(leader, status), emp);

        Assert.Equal(7.4m, body.GetProperty("worked").GetDecimal());
        Assert.False(body.GetProperty("hasAllocationImbalance").GetBoolean());
    }

    /// <summary>
    /// <b>Red conditions</b> (today): the year overview reads "8:5" as 08:05 and counts it, so
    /// <c>workedHours</c> is above 7,4.
    /// </summary>
    [Fact]
    public async Task YearOverview_DoesNotCountAPeriodThatIsNotHHmm()
    {
        var (emp, _) = await SeedMonthAsync((GoodStart, GoodEnd), ("8:5", "12:00"));

        Assert.Equal(7.4m, await YearOverviewWorkedAsync(emp));
    }

    /// <summary>
    /// Sending a draft month through <c>/api/approval/send</c> (no period row yet).
    ///
    /// <para><b>Red conditions</b> (today): "ab:cd": <c>long.Parse</c> throws. "8:5": 422 with
    /// <c>kind:"allocation"</c> (the period is counted). "12:00"-"09:00": 200, the month is sent.</para>
    /// </summary>
    [Theory]
    [InlineData("ab:cd", "12:00")]
    [InlineData("8:5", "12:00")]
    [InlineData("12:00", "09:00")]
    public async Task Send_IsRefused_NamingTheDate_AndTheMonthStaysUnsent(string start, string end)
    {
        var (emp, _) = await SeedMonthAsync((GoodStart, GoodEnd), (start, end));

        var rsp = await SendAsync(emp);

        await AssertUnreadableAsync(rsp);
        Assert.Equal(0L, await ScalarLongAsync("SELECT COUNT(*) FROM approval_periods WHERE employee_id = @e", ("e", emp)));
    }

    /// <summary>
    /// The other send route, on an existing DRAFT period.
    ///
    /// <para><b>Red conditions</b> (today): <c>long.Parse</c> throws.</para>
    /// </summary>
    [Fact]
    public async Task EmployeeApprove_OfADraft_IsRefused_NamingTheDate()
    {
        var (emp, _) = await SeedMonthAsync((GoodStart, GoodEnd), ("ab:cd", "12:00"));
        await InsertPeriodAsync(emp, "DRAFT", LeaderOrg, "HK");

        var rsp = await SelfClient(emp).PostAsync($"/api/approval/{await PeriodIdAsync(emp)}/employee-approve", null);

        await AssertUnreadableAsync(rsp);
        Assert.Equal(1L, await PeriodCountAsync(emp, "DRAFT"));
    }

    /// <summary>
    /// Approving a sent month. The request carries <c>If-Match "1"</c>, the version of a period row written
    /// by SQL (plan C1); today's route ignores the header.
    ///
    /// <para><b>Red conditions</b> (today): approve does not look at the work time and answers 200 where 422 is
    /// expected.</para>
    /// </summary>
    [Theory]
    [InlineData("SUBMITTED", "ab:cd", "12:00")]
    [InlineData("EMPLOYEE_APPROVED", "ab:cd", "12:00")]
    [InlineData("EMPLOYEE_APPROVED", "12:00", "09:00")]
    public async Task Approve_IsRefused_NamingTheDate_AndTheMonthStaysSent(string status, string start, string end)
    {
        var (emp, leader) = await SeedMonthAsync((GoodStart, GoodEnd), (start, end));
        await InsertPeriodAsync(emp, status, LeaderOrg, "HK");

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/approval/{await PeriodIdAsync(emp)}/approve");
        request.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        var rsp = await LeaderClient(leader).SendAsync(request);

        await AssertUnreadableAsync(rsp);
        Assert.Equal(1L, await PeriodCountAsync(emp, status));
    }

    private static async Task AssertUnreadableAsync(HttpResponseMessage rsp)
    {
        JsonElement body = await RefusalAsync(rsp, HttpStatusCode.UnprocessableEntity);
        Assert.Equal("work_time_interval_unreadable", body.GetProperty("error").GetString());
        Assert.Equal(new[] { D(Mon8) }, body.GetProperty("days").EnumerateArray().Select(d => d.GetString()).ToArray());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("message").GetString()));
    }
}
