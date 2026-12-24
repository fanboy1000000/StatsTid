using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using StatsTid.Auth;
using StatsTid.SharedKernel.Security;
using StatsTid.Tests.Regression.Approval;
using StatsTid.Tests.Regression.Contracts;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.TestSupport;
using Xunit;

namespace StatsTid.Tests.Regression.Balance;

/// <summary>
/// S155 TASK-15507-T (contract K6; criteria A-1 to A-5): the world the yearly-difference classes share.
///
/// <para>
/// <b>What the yearly figure is.</b> For each month, the sum over the days that count and are on the flex scheme of
/// Skema's day difference: worked hours (clock time, at most the daily flex cap) + the paid customary day's credit
/// (at most norm - worked) + the registered absence the day still has room for (a care day takes all the room) -
/// the day's norm. A day counts if it has work, absence or project hours, is a closure day, is a customary day that
/// fills its planned hours, or is a blank day accepted on sending.
/// </para>
///
/// <para>
/// <b>The A-2 month, March 2026, worked out by hand.</b> Full time, norm and planned 7.40 (37 / 5), no public
/// holiday in the month. HK up to 15 March with a local daily cap of 9.00; AC from Monday 16 March with a cap of
/// 8.00. Off the flex scheme 23, 24 and 25 March. "Credited" is customary credit + absence counted.
/// </para>
/// <code>
/// date      what                                         worked counted credit absence  diff   in total
/// Mo 02     clock 08-16                                   8.00   8.00    -      -     +0.60   +0.60
/// Tu 03     clock 08-15:24                                7.40   7.40    -      -      0.00    0.00
/// We 04     clock 08-18:30, above the cap 9.00           10.50   9.00    -      -     +1.60   +1.60
/// Th 05     VACATION 7.40                                  -      -      -     7.40    0.00    0.00
/// Fr 06     LEAVE_WITHOUT_PAY 7.40                         -      -      -     7.40    0.00    0.00
/// Mo 09     CARE_DAY, whole day                            -      -      -     7.40    0.00    0.00
/// Tu 10     closure day, nothing registered                -      -      -      -     -7.40   -7.40
/// We 11     customary 3.70 h; clock 08-11; VACATION 7.40  3.00   3.00   3.70   0.70    0.00    0.00
///           (3.00 + 3.70 + 7.40 is more than 7.40: absence counts only the room, 7.40-3.00-3.70)
/// Th 12     customary whole day, nothing registered        -      -     7.40    -      0.00    0.00
/// Fr 13     blank, accepted on sending                     -      -      -      -     -7.40   -7.40
/// Sa 14     clock 08-11 (norm 0)                          3.00   3.00    -      -     +3.00   +3.00
/// Mo 16     clock 08-17:30, AC from today, cap 8.00       9.50   8.00    -      -     +0.60   +0.60
/// Tu 17     clock 08-15:24                                7.40   7.40    -      -      0.00    0.00
/// We 18     clock 08-14                                   6.00   6.00    -      -     -1.40   -1.40
/// Th 19     clock 08-15:24                                7.40   7.40    -      -      0.00    0.00
/// Fr 20     clock 08-15:24                                7.40   7.40    -      -      0.00    0.00
/// Mo 23     clock 08-16:24, OFF the flex scheme           8.40   8.40    -      -     +1.00   (left out)
/// Tu 24     clock 08-16:24, OFF                           8.40   8.40    -      -     +1.00   (left out)
/// We 25     clock 08-16:24, OFF                           8.40   8.40    -      -     +1.00   (left out)
/// Th 26     clock 08-15:24, back on                       7.40   7.40    -      -      0.00    0.00
/// Fr 27     clock 08-15:24                                7.40   7.40    -      -      0.00    0.00
/// Mo 30     clock 08-15:24                                7.40   7.40    -      -      0.00    0.00
/// Tu 31     clock 08-16:24, AC cap 8.00                   8.40   8.00    -      -     +0.60   +0.60
/// </code>
/// <para>
/// So the total is: +0.60 +1.60 -7.40 -7.40 +3.00 +0.60 -1.40 +0.60 = <b>-9.80</b>.
/// Credited: 7.40 (05) + 7.40 (06) + 7.40 (09) + 3.70 + 0.70 (11) + 7.40 (12) = <b>34.00</b>.
/// Worked (clock hours, every day, uncapped, also off the scheme) = <b>125.40</b>. Norm = 22 x 7.40 = <b>162.80</b>.
/// Today's figure (worked - norm) = -37.40.
/// </para>
/// </summary>
public abstract class YearOverviewDifferenceBase : SendCheckCalendarTestBase
{
    protected const decimal ExpectedMarchDiff = -9.80m;
    protected const decimal ExpectedMarchCredited = 34.00m;
    protected const decimal ExpectedMarchWorked = 125.40m;
    protected const decimal ExpectedMarchNorm = 162.80m;

    /// <summary>The clock of these facts: Thursday 3 December 2026.</summary>
    protected static readonly DateOnly Today = new(2026, 12, 3);

    protected YearOverviewDifferenceBase(SendCommandMatrixFixture fx) : base(fx) { }

    protected static DateOnly D(int month, int day) => new(2026, month, day);

    /// <summary>A Backend host with the clock pinned to <paramref name="today"/>.</summary>
    protected WebApplicationFactory<Program> HostAt(DateOnly? today = null)
    {
        var host = Fx.Factory.WithFixedToday(today ?? Today);
        _ = host.CreateClient();
        return host;
    }

    /// <summary>A day at work from 08:00 to <paramref name="end"/>, with project hours equal to the clock hours.</summary>
    protected async Task WorkDayAsync(string emp, DateOnly date, string end, decimal hours)
    {
        await WorkedAsync(emp, date, [("08:00", end)]);
        await AllocatedAsync(emp, date, hours, "NORMAL", taskId: null);
    }

    /// <summary>A period row, as the send and approval leave it, with the blank days the sender accepted.</summary>
    protected Task SeedPeriodAsync(string emp, string org, int month, string status, params DateOnly[] blankDays) => ExecAsync(
        """
        INSERT INTO approval_periods (period_id, employee_id, org_id, period_start, period_end, period_type, status,
            submitted_at, submitted_by, approved_by, approved_at, agreement_code, ok_version, blank_weekdays)
        VALUES (gen_random_uuid(), @emp, @org, @s, @en, 'MONTHLY', @status, NOW(), @emp, 'ROOT-S154', NOW(), 'HK', 'OK24', @blank)
        """,
        ("emp", emp), ("org", org), ("s", D(month, 1)), ("en", D(month, DateTime.DaysInMonth(2026, month))),
        ("status", status), ("blank", blankDays));

    protected Task SeedOffSchemeAsync(string emp, DateOnly from, DateOnly? to = null) => ExecAsync(
        "INSERT INTO employee_hr_facts (employee_id, on_flex_scheme, effective_from, effective_to) VALUES (@e, FALSE, @f, @t)",
        ("e", emp), ("f", from), ("t", (object?)to ?? DBNull.Value));

    protected Task SeedFlexCapAsync(string org, string agreementCode, decimal cap) => ExecAsync(
        """
        INSERT INTO local_agreement_profiles (profile_id, org_id, agreement_code, ok_version, effective_from,
            flex_daily_credit_cap_hours, created_by)
        VALUES (gen_random_uuid(), @org, @agr, 'OK24', DATE '0001-01-01', @cap, 'S155-TEST')
        """,
        ("org", org), ("agr", agreementCode), ("cap", cap));

    /// <summary>The A-2 month (see the class table). Returns the employee's organisation.</summary>
    protected async Task<string> SeedMarchWorldAsync(string emp)
    {
        var org = await SeedOrgAndEmployeeAsync(emp);
        var mon16 = D(3, 16);
        await ExecAsync("UPDATE user_agreement_codes SET effective_to = @t WHERE user_id = @e AND effective_to IS NULL",
            ("t", mon16), ("e", emp));
        await ExecAsync(
            """
            INSERT INTO user_agreement_codes (assignment_id, user_id, agreement_code, effective_from, effective_to, version)
            VALUES (gen_random_uuid(), @e, 'AC', @t, NULL, 1)
            """, ("e", emp), ("t", mon16));
        await ExecAsync("UPDATE users SET agreement_code = 'AC' WHERE user_id = @e", ("e", emp));
        await SeedFlexCapAsync(org, "HK", 9.00m);
        await SeedFlexCapAsync(org, "AC", 8.00m);
        await SeedOffSchemeAsync(emp, D(3, 23), D(3, 26));
        await SeedCustomAsync(org, D(3, 10), kind: "CLOSURE_DAY", paidMode: null);
        await SeedCustomAsync(org, D(3, 11), part: "HOURS", hours: 3.70m);
        await SeedCustomAsync(org, D(3, 12));

        await WorkDayAsync(emp, D(3, 2), "16:00", 8.00m);
        await WorkDayAsync(emp, D(3, 3), "15:24", 7.40m);
        await WorkDayAsync(emp, D(3, 4), "18:30", 10.50m);
        await InsertAbsenceAsync(emp, D(3, 5), "VACATION", 7.4m);
        await InsertAbsenceAsync(emp, D(3, 6), "LEAVE_WITHOUT_PAY", 7.4m);
        await InsertAbsenceAsync(emp, D(3, 9), "CARE_DAY", 7.4m);
        await WorkDayAsync(emp, D(3, 11), "11:00", 3.00m);
        await InsertAbsenceAsync(emp, D(3, 11), "VACATION", 7.4m);
        await WorkDayAsync(emp, D(3, 14), "11:00", 3.00m);
        await WorkDayAsync(emp, D(3, 16), "17:30", 9.50m);
        await WorkDayAsync(emp, D(3, 17), "15:24", 7.40m);
        await WorkDayAsync(emp, D(3, 18), "14:00", 6.00m);
        await WorkDayAsync(emp, D(3, 19), "15:24", 7.40m);
        await WorkDayAsync(emp, D(3, 20), "15:24", 7.40m);
        foreach (var off in new[] { D(3, 23), D(3, 24), D(3, 25) })
            await WorkDayAsync(emp, off, "16:24", 8.40m);
        foreach (var on in new[] { D(3, 26), D(3, 27), D(3, 30) })
            await WorkDayAsync(emp, on, "15:24", 7.40m);
        await WorkDayAsync(emp, D(3, 31), "16:24", 8.40m);

        await SeedPeriodAsync(emp, org, 3, "APPROVED", D(3, 13));
        return org;
    }

    /// <summary>The yearly overview's month rows, in calendar order, read with <paramref name="client"/>.</summary>
    protected static async Task<JsonElement[]> MonthsAsync(HttpClient client, string emp, int year = 2026)
    {
        using var response = await client.GetAsync($"/api/balance/{emp}/year-overview?year={year}");
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"year-overview expected 200, got {(int)response.StatusCode}: {text}");
        return JsonDocument.Parse(text).RootElement.GetProperty("months").EnumerateArray().Select(m => m.Clone()).ToArray();
    }

    /// <summary>The month rows as the person reads them, on a host pinned to <see cref="Today"/>.</summary>
    protected async Task<JsonElement[]> OwnMonthsAsync(string emp, string org, int year = 2026, DateOnly? today = null)
    {
        using var client = S120ContractAssert.EmployeeClient(HostAt(today), emp, org);
        return await MonthsAsync(client, emp, year);
    }

    protected static decimal? Number(JsonElement month, string name)
    {
        Assert.True(month.TryGetProperty(name, out var value), $"the month row carries no {name}: {month}");
        return value.ValueKind == JsonValueKind.Null ? null : value.GetDecimal();
    }

    protected HttpClient HrClient(WebApplicationFactory<Program> host, string actor, string org) =>
        S120ContractAssert.ActorClient(host, actor, StatsTidRoles.LocalHR, org,
            new RoleScope(StatsTidRoles.LocalHR, org, "ORG_ONLY"));
}

/// <summary>
/// S155 TASK-15507-T: the yearly overview's difference counts absence (criteria A-1 to A-4, contract K6). All
/// facts read through HTTP; rows are seeded through the production write path or SQL. Each fact has its own
/// organisation. The hand-worked March table stands on <see cref="YearOverviewDifferenceBase"/>. Docker-gated:
/// CI-pending.
/// </summary>
[Trait("Category", "Docker")]
[Collection("SendCommandMatrix")]
public sealed class YearOverviewDifferenceTests : YearOverviewDifferenceBase
{
    public YearOverviewDifferenceTests(SendCommandMatrixFixture fx) : base(fx) { }

    /// <summary>
    /// A-1. March 2026: 15 days of vacation (2-6, 9-13, 16-20) and the other 7 weekdays worked 7.40. The difference
    /// is 0 and worked stays 51.80 (absence is not work).
    /// <para><b>Red conditions.</b> Today diff is worked - norm: "Expected: 0, Actual: -111.00".</para>
    /// </summary>
    [Fact]
    [Trait("S155", "RED")]
    public async Task FifteenVacationDaysAndTheRestWorked_DiffIsZero()
    {
        const string emp = "t15507_a1";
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
        Assert.Equal((decimal?)51.80m, Number(march, "workedHours"));
    }

    /// <summary>
    /// A-2, the server's figure: -9.80 for the March month of the class table; worked and norm are unchanged.
    /// <para><b>Red conditions.</b> Today: "Expected: -9.80, Actual: -37.40".</para>
    /// <para><b>Mutations on the finished code.</b> M21 days off the scheme counted: -8.00. M22 absence counted
    /// without the room in the day: -3.10. M23 a closure day with nothing registered left out: -2.40.</para>
    /// </summary>
    [Fact]
    [Trait("S155", "RED")]
    public async Task HandWorkedMarch_DiffIsMinus9Point80()
    {
        const string emp = "t15507_a2";
        var org = await SeedMarchWorldAsync(emp);

        var march = (await OwnMonthsAsync(emp, org))[2];

        Assert.Equal((decimal?)ExpectedMarchDiff, Number(march, "diff"));
        Assert.Equal((decimal?)ExpectedMarchWorked, Number(march, "workedHours"));
        Assert.Equal((decimal?)ExpectedMarchNorm, Number(march, "normHours"));
    }

    /// <summary>
    /// A-3 (question 1 = A, the days Skema counts). On 3 December, with 1 and 2 December worked 7.40, December shows
    /// 0: days not yet come and not filled in do not count. December 2026 has 22 norm days (25 is Juledag), so
    /// the month's norm is 162.80; the organisation has no closure day.
    /// <para><b>Red conditions.</b> Today: "Expected: 0, Actual: -148.00" (14.80 - 162.80).</para>
    /// </summary>
    [Fact]
    [Trait("S155", "RED")]
    public async Task ThirdOfDecember_TwoDaysWorkedInFull_DecemberShowsZero()
    {
        const string emp = "t15507_a3";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await WorkDayAsync(emp, D(12, 1), "15:24", 7.40m);
        await WorkDayAsync(emp, D(12, 2), "15:24", 7.40m);

        var december = (await OwnMonthsAsync(emp, org))[11];

        Assert.Equal((decimal?)0m, Number(december, "diff"));
    }

    /// <summary>
    /// K6: what is registered later in the current month counts too. 1 and 2 December worked, and a closure day on
    /// Monday 28 December (after the clock) with nothing registered: -7.40.
    /// <para><b>Red conditions.</b> Today: "Expected: -7.40, Actual: -148.00".</para>
    /// </summary>
    [Fact]
    [Trait("S155", "RED")]
    public async Task ClosureDayLaterInTheCurrentMonth_Counts()
    {
        const string emp = "t15507_later";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await SeedCustomAsync(org, D(12, 28), kind: "CLOSURE_DAY", paidMode: null);
        await WorkDayAsync(emp, D(12, 1), "15:24", 7.40m);
        await WorkDayAsync(emp, D(12, 2), "15:24", 7.40m);

        var december = (await OwnMonthsAsync(emp, org))[11];

        Assert.Equal((decimal?)-7.40m, Number(december, "diff"));
    }

    /// <summary>
    /// A-4. A person who starts on Wednesday 15 July 2026 and has 8.00 h that day and 7.40 h the next: July shows
    /// +0.60, the sum of the known days, though days before the start have no norm. June, wholly before the start,
    /// shows nothing. Clock time stored on Tuesday 14 July, the day before the start, has no known norm: it is
    /// worked (23.40 in all) and is not in the difference.
    /// <para><b>Red conditions.</b> Today one day without a norm blanks the month: July "Expected: 0.60,
    /// Actual: null".</para>
    /// <para><b>Mutation</b>: in <c>DayDifference</c>, the skip of a working day with no record removed: July 8.60.</para>
    /// </summary>
    [Fact]
    [Trait("S155", "RED")]
    public async Task StartsOnThe15th_MonthShowsTheKnownDays()
    {
        const string emp = "t15507_a4start";
        var org = await SeedOrgAndEmployeeAsync(emp, profileFrom: D(7, 15));
        await ExecAsync("UPDATE users SET employment_start_date = @d WHERE user_id = @e", ("d", D(7, 15)), ("e", emp));
        await WorkDayAsync(emp, D(7, 15), "16:00", 8.00m);
        await WorkDayAsync(emp, D(7, 16), "15:24", 7.40m);
        await ExecAsync(
            """
            INSERT INTO work_time_projection (employee_id, date, intervals, occurred_at, actor_id, actor_role, outbox_id)
            VALUES (@e, @d, '[{"start":"08:00","end":"16:00"}]'::jsonb, NOW(), 'test-seed', 'Employee', -1)
            """, ("e", emp), ("d", D(7, 14)));

        var months = await OwnMonthsAsync(emp, org);

        Assert.Equal((decimal?)0.60m, Number(months[6], "diff"));
        Assert.Equal((decimal?)23.40m, Number(months[6], "workedHours"));
        Assert.Null(Number(months[6], "normHours"));
        Assert.Null(Number(months[5], "diff"));
    }

    /// <summary>
    /// A-4. A month wholly outside the flex scheme shows no difference; worked and norm are still shown.
    /// <para><b>Red conditions.</b> Today: March "Expected: null, Actual: -148.00".</para>
    /// <para><b>Mutation M21</b> (days off the scheme counted) gives a number.</para>
    /// </summary>
    [Fact]
    [Trait("S155", "RED")]
    public async Task MonthWhollyOffTheFlexScheme_HasNoDifference()
    {
        const string emp = "t15507_a4off";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await SeedOffSchemeAsync(emp, D(1, 1));
        await WorkDayAsync(emp, D(3, 2), "15:24", 7.40m);
        await WorkDayAsync(emp, D(3, 3), "15:24", 7.40m);

        var march = (await OwnMonthsAsync(emp, org))[2];

        Assert.Null(Number(march, "diff"));
        Assert.Equal((decimal?)14.80m, Number(march, "workedHours"));
        Assert.Equal((decimal?)162.80m, Number(march, "normHours"));
    }

    /// <summary>
    /// K6: a month with no day that counts shows no difference, not a month of missing hours.
    /// <para><b>Red conditions.</b> Today: "Expected: null, Actual: -162.80".</para>
    /// </summary>
    [Fact]
    [Trait("S155", "RED")]
    public async Task MonthWithNothingRegistered_HasNoDifference()
    {
        const string emp = "t15507_none";
        var org = await SeedOrgAndEmployeeAsync(emp);

        var march = (await OwnMonthsAsync(emp, org))[2];

        Assert.Null(Number(march, "diff"));
        Assert.Equal((decimal?)162.80m, Number(march, "normHours"));
    }

    /// <summary>
    /// A weekday with norm 7.40, 6.00 project hours and no clock time: the day counts and gives -7.40 (project
    /// hours make the day known; worked is clock time). This is outside the engine comparison, which reads project
    /// hours as worked.
    /// <para><b>Red conditions.</b> Today: "Expected: -7.40, Actual: -162.80".</para>
    /// <para><b>Mutation M37</b> (the project-hour read left out) gives null: no day counts.</para>
    /// </summary>
    [Fact]
    [Trait("S155", "RED")]
    public async Task ProjectHoursWithoutClockTime_TheDayCountsMinus7Point40()
    {
        const string emp = "t15507_proj";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await AllocatedAsync(emp, D(3, 3), 6.00m, "NORMAL", taskId: null);

        var march = (await OwnMonthsAsync(emp, org))[2];

        Assert.Equal((decimal?)-7.40m, Number(march, "diff"));
    }

    /// <summary>
    /// K6: worked is rounded to two decimals per day, and so is each day's difference. Three days of 7 h 20 min
    /// are 7.33 each, -0.07 each: -0.21. Summing first and rounding after would give -0.20.
    /// <para><b>Red conditions.</b> Today: "Expected: -0.21, Actual: -140.81".</para>
    /// </summary>
    [Fact]
    [Trait("S155", "RED")]
    public async Task EachDayIsRoundedOnItsOwn_ThreeDaysOf7h20_Minus0Point21()
    {
        const string emp = "t15507_round";
        var org = await SeedOrgAndEmployeeAsync(emp);
        foreach (var day in new[] { D(3, 2), D(3, 3), D(3, 4) })
            await WorkedAsync(emp, day, [("08:00", "15:20")]);

        var march = (await OwnMonthsAsync(emp, org))[2];

        Assert.Equal((decimal?)-0.21m, Number(march, "diff"));
    }

    /// <summary>
    /// K6: the daily cap limits only the worked term; the day's room for absence is computed from the hours
    /// actually worked. Cap 6.00, clock 7.00, VACATION 1.00: counted 6.00, room 7.40 - 7.00 = 0.40, so
    /// 6.00 + 0.40 - 7.40 = -1.00. Giving the capped 6.00 to the room would give -0.40.
    /// <para><b>Red conditions.</b> Today: "Expected: -1.00, Actual: -155.80".</para>
    /// </summary>
    [Fact]
    [Trait("S155", "RED")]
    public async Task DailyCap_DoesNotWidenTheRoomForAbsence_Minus1Point00()
    {
        const string emp = "t15507_cap";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await SeedFlexCapAsync(org, "HK", 6.00m);
        await WorkDayAsync(emp, D(3, 2), "15:00", 7.00m);
        await InsertAbsenceAsync(emp, D(3, 2), "VACATION", 1.00m);

        var march = (await OwnMonthsAsync(emp, org))[2];

        Assert.Equal((decimal?)-1.00m, Number(march, "diff"));
    }

    /// <summary>
    /// GUARD: a future year's months show no difference, also with booked vacation.
    /// <para><b>Mutation</b>: the future-month gate removed (every month with a counting day gets a figure) shows 0
    /// for January 2027.</para>
    /// </summary>
    [Fact]
    [Trait("S155", "GUARD")]
    public async Task FutureMonths_HaveNoDifference()
    {
        const string emp = "t15507_future";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await InsertAbsenceAsync(emp, new DateOnly(2027, 1, 5), "VACATION", 7.4m);

        var months = await OwnMonthsAsync(emp, org, year: 2027);

        Assert.All(months, m => Assert.Null(Number(m, "diff")));
    }
}
