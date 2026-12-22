using System.Net;
using System.Net.Http.Json;

namespace StatsTid.Tests.Regression.Skema;

/// <summary>
/// S152 / TASK-15210-T, AC-6 (plan C3, Save): a posted day with a period that cannot be read is refused with
/// 400 <c>work_time_interval_unreadable</c> naming the date, and the whole save stores nothing. Readable means
/// <c>HH:mm</c> with optional seconds and an end after the start.
///
/// <para><b>CI-pending</b> (Docker).</para>
/// </summary>
[Trait("Category", "Docker")]
[Trait("S152", "RED")]
public sealed class WorkClockSaveRefusalTests : SkemaCellClearTestBase, IClassFixture<SkemaCellClearFixture>
{
    public WorkClockSaveRefusalTests(SkemaCellClearFixture fx) : base(fx) { }

    /// <summary>
    /// A good period 13:00-15:00 and one bad period on Monday 8 June, plus a wholly good Tuesday 9 June.
    ///
    /// <para><b>Red conditions</b> (today): the save answers 200 (a period the check cannot read, or whose end is
    /// not after its start, is left out of the check and stored as typed; "8:5" is read as 08:05), so the status
    /// assertion fails with "expected 400, got 200".</para>
    /// </summary>
    [Theory]
    [InlineData("8:5", "12:00")]
    [InlineData("8:00", "12:00")]
    [InlineData("10:00", "25:00")]
    [InlineData("25:00", "26:00")]
    [InlineData("12:00", "09:00")]
    [InlineData("12:00", "12:00")]
    [InlineData("ab:cd", "12:00")]
    public async Task GoodAndUnreadablePeriod_Is400NamingTheDate_AndStoresNothing(string start, string end)
    {
        var emp = await SeedEmployeeAsync();

        var rsp = await PostSaveAsync(EmployeeClient(emp), emp, Body(
            (Mon8, new[] { ("13:00", "15:00"), (start, end) }),
            (Tue9, new[] { ("08:00", "10:00") })));

        await AssertRefusedAsync(rsp, emp);
    }

    /// <summary>
    /// A day whose only period cannot be read is named as unreadable, not as an empty day
    /// (<c>skema_work_time_day_empty</c> stays for a day with no periods at all).
    ///
    /// <para><b>Red conditions</b> (today): 400 with error <c>skema_work_time_day_empty</c>, so the error
    /// assertion fails.</para>
    /// </summary>
    [Fact]
    public async Task OnlyUnreadablePeriod_IsNamedUnreadable_NotEmpty()
    {
        var emp = await SeedEmployeeAsync();

        var rsp = await PostSaveAsync(EmployeeClient(emp), emp, Body((Mon8, new[] { ("ab:cd", "12:00") })));

        await AssertRefusedAsync(rsp, emp);
    }

    private async Task AssertRefusedAsync(HttpResponseMessage rsp, string emp)
    {
        var body = await RefusalAsync(rsp, HttpStatusCode.BadRequest);
        Assert.Equal("work_time_interval_unreadable", body.GetProperty("error").GetString());
        Assert.Equal(D(Mon8), body.GetProperty("date").GetString());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("message").GetString()));
        Assert.Empty(await WorkAsync(emp));
        Assert.Empty(await OutboxAsync(emp));
    }

    private static object Body(params (DateOnly Date, (string Start, string End)[] Intervals)[] days) => new
    {
        year = 2026,
        month = 6,
        workTime = days.Select(d => new
        {
            date = D(d.Date),
            intervals = d.Intervals.Select(i => new { start = i.Start, end = i.End }).ToArray(),
        }).ToArray(),
    };
}
