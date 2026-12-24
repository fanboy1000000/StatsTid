using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Interfaces;
using StatsTid.SharedKernel.Models;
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

    /// <summary>
    /// HR reading a switched-off person (ended 31 March) sees both figures of an unsent month.
    /// <para><b>Mutation</b>: in the endpoint, the tier taken from <c>IsLeaderTierReadAsync</c> (which treats HR as a
    /// leader for a switched-off person): both figures null.</para>
    /// </summary>
    [Fact]
    [Trait("S155", "GATE")]
    public async Task HrReadsASwitchedOffPersonsUnsentMonth_BothFiguresAreThere()
    {
        const string emp = "t15507_g_left";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await WorkDayAsync(emp, D(3, 3), "16:00", 8.00m);
        await InsertAbsenceAsync(emp, D(3, 4), "VACATION", 7.4m);
        await ExecAsync("UPDATE users SET employment_end_date = @d, is_active = FALSE WHERE user_id = @e",
            ("d", D(3, 31)), ("e", emp));

        using var hrClient = HrClient(HostAt(), "t15507_g_left_hr", org);
        var march = (await MonthsAsync(hrClient, emp))[2];

        AssertFigures(march, 0.60m, 7.40m);
    }

    /// <summary>
    /// A rejected month's recorded blank day does not count, for the employee either. April is sent with Thursday 9
    /// April blank and May is rejected with Thursday 7 May recorded blank; each holds 8.00 h on one day. April is
    /// +0.60 - 7.40 = -6.80 (the control: an accepted blank day counts), May +0.60.
    /// <para><b>Mutation</b>: the blank days taken from any period whatever its status: May -6.80.</para>
    /// </summary>
    [Fact]
    [Trait("S155", "GATE")]
    public async Task RejectedMonthsBlankDay_DoesNotCountForTheEmployee()
    {
        const string emp = "t15507_g_rej";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await WorkDayAsync(emp, D(4, 8), "16:00", 8.00m);
        await WorkDayAsync(emp, D(5, 6), "16:00", 8.00m);
        await SeedPeriodAsync(emp, org, 4, "EMPLOYEE_APPROVED", D(4, 9));
        await SeedPeriodAsync(emp, org, 5, "REJECTED", D(5, 7));

        var months = await OwnMonthsAsync(emp, org);

        AssertFigures(months[3], -6.80m, 0m);
        AssertFigures(months[4], 0.60m, 0m);
    }

    /// <summary>
    /// Ruling 19: a month reopened and edited while a leader's page is read is withheld from the leader.
    /// <para><b>Mutation</b>: the periods read only once, before the hours: March shows the figures of the hours as
    /// they stood.</para>
    /// </summary>
    [Fact]
    [Trait("S155", "GATE")]
    public async Task MonthReopenedAndEditedDuringALeadersRead_IsWithheld()
    {
        const string emp = "t15507_g_reopen";
        var org = await SeedTwoMonthsAsync(emp, marchStatus: "EMPLOYEE_APPROVED");

        await AssertMarchWithheldWhenChangedDuringTheReadAsync(emp, org, async () =>
        {
            await ExecAsync(
                "UPDATE approval_periods SET status = 'DRAFT', version = version + 1 WHERE employee_id = @e AND period_start = @s",
                ("e", emp), ("s", D(3, 1)));
            await EditMarchHoursAsync(emp);
        });
    }

    /// <summary>
    /// Ruling 19: a month saved and sent while a leader's page is read is withheld, because the hours in hand are
    /// from before the save.
    /// <para><b>Red conditions</b> on a single read after the hours: March "Expected: null, Actual: 0.60".</para>
    /// <para><b>Mutation</b>: the comparison of the two reads left out: the same text.</para>
    /// </summary>
    [Fact]
    [Trait("S155", "GATE")]
    public async Task MonthSavedAndSentDuringALeadersRead_IsWithheld()
    {
        const string emp = "t15507_g_send";
        var org = await SeedTwoMonthsAsync(emp, marchStatus: null);

        await AssertMarchWithheldWhenChangedDuringTheReadAsync(emp, org, async () =>
        {
            await EditMarchHoursAsync(emp);
            await SeedPeriodAsync(emp, org, 3, "EMPLOYEE_APPROVED");
        });
    }

    /// <summary>
    /// Ruling 19: a sent month reopened, edited and sent again while a leader's page is read is sent in both reads;
    /// its version differs, so it is withheld.
    /// <para><b>Mutation</b>: only "sent in both reads" compared, not the version: March "Expected: null,
    /// Actual: 0.60".</para>
    /// </summary>
    [Fact]
    [Trait("S155", "GATE")]
    public async Task MonthReopenedAndSentAgainDuringALeadersRead_IsWithheld()
    {
        const string emp = "t15507_g_resend";
        var org = await SeedTwoMonthsAsync(emp, marchStatus: "EMPLOYEE_APPROVED");

        await AssertMarchWithheldWhenChangedDuringTheReadAsync(emp, org, async () =>
        {
            await EditMarchHoursAsync(emp);
            await ExecAsync(
                "UPDATE approval_periods SET version = version + 2 WHERE employee_id = @e AND period_start = @s",
                ("e", emp), ("s", D(3, 1)));
        });
    }

    /// <summary>March and April, each 8.00 h on one day (+0.60). April is sent and never changes: the control.</summary>
    private async Task<string> SeedTwoMonthsAsync(string emp, string? marchStatus)
    {
        var org = await SeedOrgAndEmployeeAsync(emp);
        await WorkDayAsync(emp, D(3, 3), "16:00", 8.00m);
        await WorkDayAsync(emp, D(4, 8), "16:00", 8.00m);
        if (marchStatus is not null)
            await SeedPeriodAsync(emp, org, 3, marchStatus);
        await SeedPeriodAsync(emp, org, 4, "EMPLOYEE_APPROVED");
        return org;
    }

    private Task EditMarchHoursAsync(string emp) => ExecAsync(
        "UPDATE work_time_projection SET intervals = '[{\"start\":\"08:00\",\"end\":\"18:00\"}]'::jsonb WHERE employee_id = @e AND date = @d",
        ("e", emp), ("d", D(3, 3)));

    /// <summary>
    /// A leader reads the year while <paramref name="change"/> runs once in the middle of the request: at the dated
    /// record read of 2 January, which the norm makes after the hours are read and before the periods are read again.
    /// </summary>
    private async Task AssertMarchWithheldWhenChangedDuringTheReadAsync(string emp, string org, Func<Task> change)
    {
        var hook = new Hook(change);
        var host = HostAt().WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IEmploymentProfileResolver>(sp =>
                new HookResolver(ActivatorUtilities.CreateInstance<EmploymentProfileResolver>(sp), hook))));
        using var leaderClient = S120ContractAssert.LeaderClient(host, emp + "_ldr", org);

        var months = await MonthsAsync(leaderClient, emp);

        Assert.True(hook.Ran, "the change never ran: the request made no dated-record read for 2 January");
        AssertFigures(months[2], null, null);
        AssertFigures(months[3], 0.60m, 0m);
    }

    private sealed class Hook(Func<Task> change)
    {
        private int _fired;
        public bool Ran { get; private set; }

        public async Task RunOnceAsync()
        {
            if (Interlocked.Exchange(ref _fired, 1) != 0)
                return;
            await change().WaitAsync(TimeSpan.FromSeconds(30)); // a change that blocks fails the test
            Ran = true;
        }
    }

    private sealed class HookResolver(IEmploymentProfileResolver inner, Hook hook) : IEmploymentProfileResolver
    {
        public async Task<EmploymentProfile?> GetByEmployeeIdAtAsync(
            string employeeId, DateOnly asOfDate, CancellationToken ct = default)
        {
            if (asOfDate == D(1, 2))
                await hook.RunOnceAsync();
            return await inner.GetByEmployeeIdAtAsync(employeeId, asOfDate, ct);
        }
    }

    private static void AssertFigures(JsonElement month, decimal? diff, decimal? credited)
    {
        Assert.Equal(diff, Number(month, "diff"));
        Assert.Equal(credited, Number(month, "creditedAbsenceHours"));
    }
}
