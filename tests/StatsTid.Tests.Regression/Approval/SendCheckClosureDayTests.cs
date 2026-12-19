using Xunit;

namespace StatsTid.Tests.Regression.Approval;

/// <summary>
/// S150 TASK-15051-T, AC-2.15 (RQ-h, ruling W2d-8, the carry C-1; r3.1 REF:189, REF:312) - the send check counts a day as covered
/// when it needs nothing registered: an empty whole-day closure day, and an empty day that a given-to-all paid custom fills
/// completely. Each case sends one month through <c>POST /api/approval/send</c> with every other expected workday covered by a
/// full-day absence, so the one day under test decides the verdict. Docker-gated: <b>CI-pending</b>, never locally green.
///
/// <para><b>In plain language.</b> The send check exists to catch a forgotten registration: a weekday with nothing on it. On a day
/// the institution is closed all day there is nothing to forget, and on a day a paid day off given to everyone already fills the
/// whole working day, there is nothing left to register. Both days are now accepted empty. A closure that covers only part of the
/// day, or a paid day off that leaves room, still needs the rest registered, so those days are still named in the 422.</para>
///
/// <para><b>Dates, each checked by hand.</b> May 2026 opens on Friday 1 May and holds 21 weekdays (1; 4-8; 11-15; 18-22; 25-29);
/// Thursday 14 May (Kristi Himmelfartsdag; Easter Sunday is 5 April, +39 days) and Monday 25 May (2. Pinsedag; Pinse is 24 May) are
/// holidays, so <b>19</b> weekdays are expected, and Friday 15 May is an ordinary working day, the "bridge day" an institution closes.
/// December 2026 holds 23 weekdays and Friday 25 December is Juledag, so 22 are expected; Thursday 24 December is a working day (a
/// Thursday, so its office-hours window is the Thursday one). A full-timer's day is 37 / 5 = <b>7.40</b> h, a half-timer's 3.70 h.</para>
///
/// <para><b>Isolation and seeding.</b> A custom belongs to an organisation, so every case owns its organisation and employee
/// (<see cref="SendCheckCalendarTestBase"/>). The customs are written by SQL, as <see cref="SendCheckCalendarTests"/>' are: the
/// customs writer would refuse a clock-time custom here (RQ-g) and a part-day closure is not what these facts exercise, and a
/// seeded row also fixes its <c>valid_from</c>. The local office-hours profile of the two clock-time facts is seeded by SQL too, for
/// the same reason. Every month's other days are covered by absences stored by SQL.</para>
/// </summary>
[Trait("Category", "Docker")]
[Collection("SendCommandMatrix")]
public sealed class SendCheckClosureDayTests : SendCheckCalendarTestBase
{
    public SendCheckClosureDayTests(SendCommandMatrixFixture fx) : base(fx) { }

    private static readonly DateOnly May15 = new(2026, 5, 15); // Friday, the day after Kristi Himmelfartsdag

    // ── RQ-h: the whole-day closure day ────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>Kind F (RQ-h).</b> May 2026 whose only empty expected weekday is Friday 15 May, which carries a whole-day <c>CLOSURE_DAY</c>
    /// of the employee's organisation (no paid mode: a closure is not paid by a mode): the month is sent (<c>EMPLOYEE_APPROVED</c>).
    /// <para><b>Red conditions (F).</b> On <c>3f166866</c> the check covers only <c>PAID_DAY_OFF</c> + <c>WHOLE_DAY</c> +
    /// <c>GIVEN_TO_ALL</c>, so the closure day is refused (422 naming 2026-05-15) and the 200 assertion fails. Mutation
    /// <c>15051-T/L-2</c> (the closure case dropped from the coverage test) turns this and
    /// <see cref="SendCheckCalendarTests.December24_WholeDayClosureDay_Covers_Sent"/> red.</para>
    /// </summary>
    [Fact]
    public async Task WholeDayClosureDay_OnTheOnlyEmptyWeekday_MonthIsSent()
    {
        const string emp = "t15051_closure_sent";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 5, May15);
        await SeedCustomAsync(org, May15, kind: "CLOSURE_DAY", paidMode: null);

        await AssertSentAsync(emp, org, 2026, 5);
    }

    /// <summary>
    /// <b>Kind R</b> (the unchanged half of RQ-h, and the non-vacuity of the fact above). The same month without the closure day:
    /// 422 coverage naming exactly 2026-05-15, 18 of the 19 expected days covered.
    /// <para><b>Red conditions (R).</b> A calendar or a coverage rule that excused 15 May without a custom sends the month and
    /// fails the 422.</para>
    /// </summary>
    [Fact]
    public async Task SameMonthWithoutTheClosureDay_Refused_Naming0515()
    {
        const string emp = "t15051_closure_none";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 5, May15);

        await AssertCoverage422CountsAsync(emp, org, 2026, 5, total: 19, missing: ["2026-05-15"]);
    }

    /// <summary>
    /// <b>Kind R</b> (ruling W2d-8, the part-day closure). A closure from 12:00 (<c>CLOSURE_DAY</c>, <c>FROM_TIME</c>) is not a closed
    /// day: the morning is still a working morning, so an empty day is exactly what the gate catches. 422 naming 2026-05-15.
    /// <para><b>Red conditions (R).</b> A coverage test that matched <c>CLOSURE_DAY</c> without the <c>WHOLE_DAY</c> part (mutation
    /// <c>15051-T/L-5</c>) sends the month, here and in the <c>HOURS</c> fact below.</para>
    /// </summary>
    [Fact]
    public async Task PartDayClosure_FromTime_StillRefused_Naming0515()
    {
        const string emp = "t15051_closure_fromtime";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 5, May15);
        await SeedCustomAsync(org, May15, kind: "CLOSURE_DAY", paidMode: null, part: "FROM_TIME", fromTime: new TimeOnly(12, 0));

        await AssertCoverage422CountsAsync(emp, org, 2026, 5, total: 19, missing: ["2026-05-15"]);
    }

    /// <summary><b>Kind R</b> (ruling W2d-8). A closure of 3.70 hours (<c>CLOSURE_DAY</c>, <c>HOURS</c>) is a part-day closure too: 422
    /// naming 2026-05-15. <para><b>Red conditions (R).</b> As above.</para></summary>
    [Fact]
    public async Task PartDayClosure_Hours_StillRefused_Naming0515()
    {
        const string emp = "t15051_closure_hours";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 5, May15);
        await SeedCustomAsync(org, May15, kind: "CLOSURE_DAY", paidMode: null, part: "HOURS", hours: 3.70m);

        await AssertCoverage422CountsAsync(emp, org, 2026, 5, total: 19, missing: ["2026-05-15"]);
    }

    // ── C-1: a given-to-all paid custom that fills the day ─────────────────────────────────────────────────────

    /// <summary>
    /// <b>Kind F (C-1).</b> A paid day off given to all of <c>HOURS</c> 7.40 on Thursday 24 December 2026 fills a full-timer's whole
    /// planned day (37 / 5 = 7.40 h): the day needs nothing registered, so the month is sent.
    /// <para><b>Red conditions (F).</b> On <c>3f166866</c> only a whole-day paid custom covers, so the day is refused (422) and the 200
    /// fails. Mutation <c>15051-T/L-4</c> (a part-day paid custom never counted as covered) turns this, the clock-time fact below and
    /// the half-timer twin red.</para>
    /// </summary>
    [Fact]
    public async Task PaidHoursCustom_FillingTheDay_Covers_Sent()
    {
        const string emp = "t15051_c1_hours_fills";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 12, Dec24, Dec25);
        await SeedCustomAsync(org, Dec24, part: "HOURS", hours: 7.40m);

        await AssertSentAsync(emp, org, 2026, 12);
    }

    /// <summary>
    /// <b>Kind R (C-1, the boundary).</b> The same custom at <c>HOURS</c> 7.39, one hundredth short of the 7.40 h day: it leaves room,
    /// so the employee registers the rest and the 422 names 2026-12-24 (22 expected days, 21 covered).
    /// <para><b>Red conditions (R).</b> A test that accepted any positive part day (or <c>&gt;</c> where 7.39 is <c>&lt;</c>
    /// planned, i.e. a tolerance) sends the month and fails the 422; one that demanded more than the planned day (<c>&gt;</c>
    /// instead of <c>&gt;=</c>) is caught by the 7.40 fact above.</para>
    /// </summary>
    [Fact]
    public async Task PaidHoursCustom_LeavingRoom_Refused_NamingTheDay()
    {
        const string emp = "t15051_c1_hours_room";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await CoverMonthExceptAsync(emp, 2026, 12, Dec24, Dec25);
        await SeedCustomAsync(org, Dec24, part: "HOURS", hours: 7.39m);

        await AssertCoverage422CountsAsync(emp, org, 2026, 12, total: 22, missing: ["2026-12-24"]);
    }

    /// <summary>
    /// <b>Kind F (C-1).</b> A paid day off given to all <c>FROM_TIME</c> 08:00 on Thursday 24 December 2026, where the organisation's
    /// HK profile has the Thursday window 08:00-16:00: the credit is the window after the clock time, 8.00 h, which is at least the
    /// 7.40 h planned day, so the day is covered and the month is sent. (The profile is seeded by SQL; the custom too, since this
    /// fact is about the send check, not the editors.)
    /// <para><b>Red conditions (F).</b> As the 7.40 h fact: only a whole-day paid custom covers on <c>3f166866</c>.</para>
    /// </summary>
    [Fact]
    public async Task PaidFromTimeCustom_AtTheWindowsStart_Covers_Sent()
    {
        const string emp = "t15051_c1_fromtime_fills";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await SeedHkProfileWindowsAsync(org, ("thu", "08:00", "16:00"));
        await CoverMonthExceptAsync(emp, 2026, 12, Dec24, Dec25);
        await SeedCustomAsync(org, Dec24, part: "FROM_TIME", fromTime: new TimeOnly(8, 0));

        await AssertSentAsync(emp, org, 2026, 12);
    }

    /// <summary>
    /// <b>Kind R (C-1).</b> The same window with the custom from 12:00: the credit is 12:00-16:00 = 4.00 h, below the 7.40 h day, so
    /// it leaves room and the 422 names 2026-12-24.
    /// <para><b>Red conditions (R).</b> A coverage test that accepted any clock-time custom on a day with a window sends the month.</para>
    /// </summary>
    [Fact]
    public async Task PaidFromTimeCustom_LeavingRoom_Refused_NamingTheDay()
    {
        const string emp = "t15051_c1_fromtime_room";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await SeedHkProfileWindowsAsync(org, ("thu", "08:00", "16:00"));
        await CoverMonthExceptAsync(emp, 2026, 12, Dec24, Dec25);
        await SeedCustomAsync(org, Dec24, part: "FROM_TIME", fromTime: new TimeOnly(12, 0));

        await AssertCoverage422CountsAsync(emp, org, 2026, 12, total: 22, missing: ["2026-12-24"]);
    }

    /// <summary>
    /// <b>Kind R (C-1, the half-timer).</b> A half-timer (fraction 0.5) has a planned day of 7.40 x 0.5 = 3.70 h, and a part day of
    /// stated hours is scaled by the fraction (3.70 x 0.5 = 1.85 h), so a <c>HOURS</c> 3.70 custom does not fill the day: refused,
    /// the 422 names 2026-12-24.
    /// <para><b>Red conditions (R).</b> A comparison made on the unscaled hours (3.70 against 3.70) covers the day and sends the
    /// month.</para>
    /// </summary>
    [Fact]
    public async Task HalfTimer_ScaledHoursCustomNotFillingTheDay_Refused_NamingTheDay()
    {
        const string emp = "t15051_c1_half_short";
        var org = await SeedOrgAndEmployeeAsync(emp, partTimeFraction: 0.5m);
        await CoverMonthExceptAsync(emp, 2026, 12, Dec24, Dec25);
        await SeedCustomAsync(org, Dec24, part: "HOURS", hours: 3.70m);

        await AssertCoverage422CountsAsync(emp, org, 2026, 12, total: 22, missing: ["2026-12-24"]);
    }

    /// <summary>
    /// <b>Kind F (C-1, the half-timer's twin and the non-vacuity of the fact above).</b> The same half-timer with <c>HOURS</c> 7.40:
    /// scaled, 3.70 h, equal to the 3.70 h planned day, so the day is covered and the month is sent.
    /// <para><b>Red conditions (F).</b> As the 7.40 h fact; also a comparison that did not scale the stated hours would count 7.40
    /// (still covered), so this twin alone cannot catch that, which is why the short fact above exists.</para>
    /// </summary>
    [Fact]
    public async Task HalfTimer_ScaledHoursCustomFillingTheDay_Covers_Sent()
    {
        const string emp = "t15051_c1_half_fills";
        var org = await SeedOrgAndEmployeeAsync(emp, partTimeFraction: 0.5m);
        await CoverMonthExceptAsync(emp, 2026, 12, Dec24, Dec25);
        await SeedCustomAsync(org, Dec24, part: "HOURS", hours: 7.40m);

        await AssertSentAsync(emp, org, 2026, 12);
    }

    /// <summary>
    /// <b>Kind R (C-1, R-5a-147: never a 500).</b> A <c>FROM_TIME</c> custom on a Thursday whose profile has windows on the other
    /// weekdays but none on Thursday: its hours cannot be computed (payroll's pricing refuses it), so the day stays uncovered and
    /// the answer is a 422 naming 2026-12-24, never a 500. <b>Seeded by SQL:</b> the customs writer refuses such a custom
    /// (RQ-g, <c>OFFICE_HOURS_WINDOW_MISSING</c>), so the state exists only if a window was removed or a row came in another way,
    /// and the send check must still answer.
    /// <para><b>Red conditions (R).</b> A coverage block that let the pricing refusal (<c>ArgumentException</c>, param
    /// <c>officeHours</c>) out answers 500; one that treated unknown hours as covered sends the month.</para>
    /// </summary>
    [Fact]
    public async Task PaidFromTimeCustom_OnAWeekdayWithNoWindow_Refused422_NeverA500()
    {
        const string emp = "t15051_c1_fromtime_nowindow";
        var org = await SeedOrgAndEmployeeAsync(emp);
        await SeedHkProfileWindowsAsync(org, ("mon", "08:00", "16:00"), ("tue", "08:00", "16:00"), ("wed", "08:00", "16:00"), ("fri", "08:00", "16:00"));
        await CoverMonthExceptAsync(emp, 2026, 12, Dec24, Dec25);
        await SeedCustomAsync(org, Dec24, part: "FROM_TIME", fromTime: new TimeOnly(8, 0));

        await AssertCoverage422CountsAsync(emp, org, 2026, 12, total: 22, missing: ["2026-12-24"]);
    }

    // ── helpers ────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The organisation's local profile for (HK, OK26), in force from Wednesday 1 April 2026 for ever, with the given weekday
    /// windows (<c>mon</c>..<c>fri</c>, 24-hour <c>HH:mm</c>), by SQL. The values are the fact's own literals.
    /// </summary>
    private Task SeedHkProfileWindowsAsync(string org, params (string Day, string Start, string End)[] windows)
    {
        var columns = string.Join(", ", windows.SelectMany(w => new[] { $"office_hours_{w.Day}_start", $"office_hours_{w.Day}_end" }));
        var values = string.Join(", ", windows.SelectMany(w => new[] { $"TIME '{w.Start}'", $"TIME '{w.End}'" }));
        return ExecAsync(
            $"""
            INSERT INTO local_agreement_profiles (profile_id, org_id, agreement_code, ok_version, effective_from, effective_to, created_by, version, {columns})
            VALUES (gen_random_uuid(), @org, 'HK', 'OK26', DATE '2026-04-01', NULL, 'S150-TEST', 1, {values})
            """, ("org", org));
    }
}
