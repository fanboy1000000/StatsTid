using System.Net;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S152 / TASK-15210, AC-7 (w0.md ruling 19): a stored day whose JSON holds an element that is not a period (no
/// start, a null start, a null element) behaves exactly as one holding a period whose text cannot be read. The good
/// period beside it still counts. The compliance read's twin is <c>Compliance.WorkClockComplianceGuardTests</c>; the
/// other shapes are pinned on the reader itself, <c>StoredWorkIntervalsTests</c>.
///
/// <para><b>Red conditions</b>, all facts: read the stored JSON as typed <c>WorkInterval</c> objects. The missing
/// start throws while reading and the null element in <c>WorkClock</c>, so each route answers 500 (or the exception
/// reaches the test client). A null start did not throw; it is a guard, save that the month then returns
/// <c>start: null</c> where an empty text is expected.</para>
///
/// <para><b>CI-pending</b> (Docker).</para>
/// </summary>
[Trait("Category", "Docker")]
[Trait("S152", "RED")]
public sealed class WorkClockStoredShapeTests : WorkClockTestBase, IClassFixture<SkemaCellClearFixture>
{
    private const string MissingStart = """{"end":"12:00"}""";
    private const string NullStart = """{"start":null,"end":"12:00"}""";
    private const string NullElement = "null";

    public WorkClockStoredShapeTests(SkemaCellClearFixture fx) : base(fx) { }

    private static string Day(string bad) => $$"""[{"start":"{{GoodStart}}","end":"{{GoodEnd}}"},{{bad}}]""";

    [Theory]
    [InlineData(MissingStart, "12:00")]
    [InlineData(NullStart, "12:00")]
    [InlineData(NullElement, "")]
    public async Task EveryReader_Answers200_CountsTheGoodPeriod_AndTheMonthMarksTheBadOne(string bad, string end)
    {
        var (emp, leader) = await SeedMonthAsync(Day(bad));
        await InsertPeriodAsync(emp, "EMPLOYEE_APPROVED", LeaderOrg, "HK");

        var month = await MonthAsync(emp, SelfClient(emp));
        Assert.Equal(
            new (string?, string?, bool)[] { (GoodStart, GoodEnd, false), ("", end, true) },
            month.GetProperty("workTime").EnumerateArray().Single(d => d.GetProperty("date").GetString() == D(Mon8))
                .GetProperty("intervals").EnumerateArray()
                .Select(i => (i.GetProperty("start").GetString(), i.GetProperty("end").GetString(),
                    i.GetProperty("invalid").GetBoolean())).ToArray());
        Assert.Equal(7.4m, await YearOverviewWorkedAsync(emp));
        Assert.False((await TeamRowAsync(leader, emp)).GetProperty("hasWarning").GetBoolean());
        Assert.Equal(7.4m, (await BreakdownAsync(LeaderClient(leader), emp)).GetProperty("worked").GetDecimal());
    }

    [Theory]
    [InlineData(MissingStart)]
    [InlineData(NullStart)]
    [InlineData(NullElement)]
    public async Task Send_IsRefused_NamingTheDate_AndWritesNothing(string bad)
    {
        var (emp, _) = await SeedMonthAsync(Day(bad));
        var before = await StoredStateAsync(emp);

        await AssertUnreadableAsync(await SendAsync(emp), emp, before);
    }

    [Theory]
    [InlineData(MissingStart)]
    [InlineData(NullStart)]
    [InlineData(NullElement)]
    public async Task Approve_IsRefused_NamingTheDate_AndWritesNothing(string bad)
    {
        var (emp, leader) = await SeedMonthAsync(Day(bad));
        await InsertPeriodAsync(emp, "EMPLOYEE_APPROVED", LeaderOrg, "HK");
        var before = await StoredStateAsync(emp);

        await AssertUnreadableAsync(await ApproveAsync(leader, emp), emp, before);
    }

    /// <summary>The way out: the employee clears the day (the clear records the good period's 7,4 h) and saves it
    /// again. The day is saved through the route first, since a clear names the registration it retires.</summary>
    [Theory]
    [InlineData(MissingStart)]
    [InlineData(NullStart)]
    [InlineData(NullElement)]
    public async Task TheEmployee_ClearsTheDay_AndSavesItAgain(string bad)
    {
        var emp = await SeedEmployeeAsync();
        await SaveOkAsync(emp, Save(workTime: new[] { (Mon8, "08:00", "15:24") }), "the day, before its row is damaged");
        await ExecAsync("UPDATE work_time_projection SET intervals = @i::jsonb WHERE employee_id = @e", ("i", Day(bad)), ("e", emp));

        await AssertStatusAsync(await PostSaveAsync(EmployeeClient(emp), emp, Save(clearWorkTime: new[] { Mon8 })), HttpStatusCode.OK);
        var clear = Assert.Single(await OutboxAsync(emp, "WorkTimeCleared"));
        Assert.Equal(7.4m, clear.Payload.GetProperty("clearedHours").GetDecimal());

        await AssertStatusAsync(
            await PostSaveAsync(EmployeeClient(emp), emp, Save(workTime: new[] { (Mon8, "09:00", "12:00") })), HttpStatusCode.OK);
        var row = Assert.Single(await WorkAsync(emp));
        Assert.Equal("09:00-12:00", row.Intervals);
        Assert.Null(row.ClearedBy);
    }
}
