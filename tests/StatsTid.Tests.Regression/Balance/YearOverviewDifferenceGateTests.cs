using System.Text.Json;
using StatsTid.Tests.Regression.Approval;
using StatsTid.Tests.Regression.Contracts;
using Xunit;

namespace StatsTid.Tests.Regression.Balance;

/// <summary>
/// S155 TASK-15507-T: the new field <c>creditedAbsenceHours</c> of a yearly month row, and who is shown the two
/// yearly figures (contract K6, ruling 12). GATE: the field does not exist before TASK-15507. The March world and
/// its hand-worked table stand on <see cref="YearOverviewDifferenceBase"/>. Docker-gated: CI-pending.
/// </summary>
[Trait("Category", "Docker")]
[Collection("SendCommandMatrix")]
public sealed class YearOverviewDifferenceGateTests : YearOverviewDifferenceBase
{
    public YearOverviewDifferenceGateTests(SendCommandMatrixFixture fx) : base(fx) { }

    /// <summary>
    /// A-2: customary credit plus absence counted, after the room in the day, is 34.00 for the March month.
    /// <para><b>Mutation M22</b> (no room in the day): 40.70.</para>
    /// </summary>
    [Fact]
    [Trait("S155", "GATE")]
    public async Task HandWorkedMarch_CreditedAbsenceIs34()
    {
        const string emp = "t15507_g_a2";
        var org = await SeedMarchWorldAsync(emp);

        var march = (await OwnMonthsAsync(emp, org))[2];

        Assert.Equal((decimal?)ExpectedMarchDiff, Number(march, "diff"));
        Assert.Equal((decimal?)ExpectedMarchCredited, Number(march, "creditedAbsenceHours"));
    }

    /// <summary>
    /// A-1: 15 days of vacation in March show 111.00 counted absence, the other 7 weekdays worked.
    /// <para><b>Mutation</b>: the absence term left out of the credited sum: 0.</para>
    /// </summary>
    [Fact]
    [Trait("S155", "GATE")]
    public async Task FifteenVacationDays_CreditedAbsenceIs111()
    {
        const string emp = "t15507_g_a1";
        var org = await SeedOrgAndEmployeeAsync(emp);
        for (var day = D(3, 2); day <= D(3, 31); day = day.AddDays(1))
        {
            if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                continue;
            if (day <= D(3, 20))
                await InsertAbsenceAsync(emp, day, "VACATION", 7.4m);
            else
                await WorkDayAsync(emp, day, "15:24", 7.40m);
        }

        var march = (await OwnMonthsAsync(emp, org))[2];

        Assert.Equal((decimal?)0m, Number(march, "diff"));
        Assert.Equal((decimal?)111.00m, Number(march, "creditedAbsenceHours"));
    }

    /// <summary>
    /// A month with days that count but no absence shows 0 counted; a month before the start, a month wholly off
    /// the scheme, a month with nothing registered and a future month show nothing.
    /// <para><b>Mutation</b>: the counted figure served as 0 instead of null where the difference is null.</para>
    /// </summary>
    [Fact]
    [Trait("S155", "GATE")]
    public async Task CreditedAbsence_IsNullWhereTheDifferenceIsNull()
    {
        const string starter = "t15507_g_start";
        var starterOrg = await SeedOrgAndEmployeeAsync(starter, profileFrom: D(7, 15));
        await ExecAsync("UPDATE users SET employment_start_date = @d WHERE user_id = @e", ("d", D(7, 15)), ("e", starter));
        await WorkDayAsync(starter, D(7, 15), "15:24", 7.40m);
        const string off = "t15507_g_off";
        var offOrg = await SeedOrgAndEmployeeAsync(off);
        await SeedOffSchemeAsync(off, D(1, 1));
        await InsertAbsenceAsync(off, D(3, 2), "VACATION", 7.4m);

        var started = await OwnMonthsAsync(starter, starterOrg);
        var offScheme = await OwnMonthsAsync(off, offOrg);
        var next = await OwnMonthsAsync(off, offOrg, year: 2027);

        Assert.Equal((decimal?)0m, Number(started[6], "creditedAbsenceHours"));
        Assert.Null(Number(started[5], "creditedAbsenceHours"));
        Assert.Null(Number(offScheme[2], "creditedAbsenceHours")); // wholly off the scheme
        Assert.Null(Number(started[7], "creditedAbsenceHours"));   // August: nothing registered
        Assert.Null(Number(next[0], "creditedAbsenceHours"));      // a future month
    }

    /// <summary>
    /// Ruling 12: a leader sees neither figure for a month the employee has not sent (none sent, or returned as
    /// rejected); the employee and HR do, and the leader sees them for the sent month. Each month holds 8.00 h
    /// worked one day and a vacation day the next: +0.60 and 7.40 counted.
    /// <para><b>Mutation M25</b> (the status of the month not looked at for a leader): the leader gets April's
    /// figures.</para>
    /// </summary>
    [Fact]
    [Trait("S155", "GATE")]
    public async Task LeaderGetsNothingForAMonthNotSent_TheEmployeeAndHrDo()
    {
        const string emp = "t15507_g_leader";
        var org = await SeedOrgAndEmployeeAsync(emp);
        foreach (var (month, first) in new[] { (3, 3), (4, 7), (5, 5) })
        {
            await WorkDayAsync(emp, D(month, first), "16:00", 8.00m);
            await InsertAbsenceAsync(emp, D(month, first + 1), "VACATION", 7.4m);
        }

        await SeedPeriodAsync(emp, org, 3, "EMPLOYEE_APPROVED");
        await SeedPeriodAsync(emp, org, 5, "REJECTED");

        var host = HostAt();
        using var leaderClient = S120ContractAssert.LeaderClient(host, "t15507_g_ldr", org);
        using var hrClient = HrClient(host, "t15507_g_hr", org);
        using var selfClient = S120ContractAssert.EmployeeClient(host, emp, org);

        var leader = await MonthsAsync(leaderClient, emp);
        var hr = await MonthsAsync(hrClient, emp);
        var self = await MonthsAsync(selfClient, emp);

        // March (sent): all three see it.
        AssertFigures(leader[2], 0.60m, 7.40m);
        AssertFigures(hr[2], 0.60m, 7.40m);
        AssertFigures(self[2], 0.60m, 7.40m);
        // April (not sent) and May (rejected): the employee and HR see them, the leader does not.
        foreach (var index in new[] { 3, 4 })
        {
            AssertFigures(hr[index], 0.60m, 7.40m);
            AssertFigures(self[index], 0.60m, 7.40m);
            AssertFigures(leader[index], null, null);
        }
    }

    private static void AssertFigures(JsonElement month, decimal? diff, decimal? credited)
    {
        Assert.Equal(diff, Number(month, "diff"));
        Assert.Equal(credited, Number(month, "creditedAbsenceHours"));
    }
}
