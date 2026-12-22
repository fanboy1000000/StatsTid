using System.Text.Json;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S152 / TASK-15210-T, AC-7 (plan C3, Skema month read): every interval in <c>workTime</c> and
/// <c>boundaryWorkTime</c> carries <c>invalid</c>, always present, true exactly when the shared parser refuses it;
/// <c>start</c> and <c>end</c> stay as stored.
///
/// <para>GATE: the <c>invalid</c> member is created by TASK-15210. <b>CI-pending</b> (Docker).</para>
/// </summary>
[Trait("Category", "Docker")]
[Trait("S152", "GATE")]
public sealed class WorkClockInvalidMarkTests : WorkClockTestBase, IClassFixture<SkemaCellClearFixture>
{
    private static readonly DateOnly PrevBoundary = new(2026, 5, 31);

    public WorkClockInvalidMarkTests(SkemaCellClearFixture fx) : base(fx) { }

    /// <summary>
    /// <b>Red conditions</b> (mutation): make the mark always false; the <c>true</c> on "ab:cd" fails.
    /// </summary>
    [Theory]
    [InlineData("DRAFT")]
    [InlineData("EMPLOYEE_APPROVED")]
    [InlineData("APPROVED")]
    public async Task EveryInterval_IsMarked_InTheMonthAndAtItsEdge(string status)
    {
        var (emp, _) = await SeedMonthAsync(
            (GoodStart, GoodEnd), ("ab:cd", "12:00"), ("8:5", "12:00"), ("12:00", "09:00"), ("16:00", "17:00"));
        await InsertIntervalsAsync(emp, PrevBoundary, ("ab:cd", "12:00"), ("13:00", "14:00"));
        await InsertPeriodAsync(emp, status, LeaderOrg, "HK");

        var body = await MonthAsync(emp, SelfClient(emp));

        Assert.Equal(
            new (string?, string?, bool)[]
            {
                (GoodStart, GoodEnd, false), ("ab:cd", "12:00", true), ("8:5", "12:00", true),
                ("12:00", "09:00", true), ("16:00", "17:00", false),
            },
            Marks(body, "workTime", Mon8));
        Assert.Equal(
            new (string?, string?, bool)[] { ("ab:cd", "12:00", true), ("13:00", "14:00", false) },
            Marks(body, "boundaryWorkTime", PrevBoundary));
    }

    private static (string?, string?, bool)[] Marks(JsonElement body, string member, DateOnly date) =>
        body.GetProperty(member).EnumerateArray()
            .Single(d => d.GetProperty("date").GetString() == D(date))
            .GetProperty("intervals").EnumerateArray()
            .Select(i => (i.GetProperty("start").GetString(), i.GetProperty("end").GetString(),
                i.GetProperty("invalid").GetBoolean()))
            .ToArray();
}
