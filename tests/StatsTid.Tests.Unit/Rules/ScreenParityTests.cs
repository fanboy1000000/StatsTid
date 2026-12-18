using StatsTid.Backend.Api.Services;
using StatsTid.Infrastructure;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Config;
using StatsTid.SharedKernel.Interfaces;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Segmentation;
using StatsTid.Tests.Shared;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// S145 / TASK-14514 — "screen parity" (refinement Stage A criterion :629): what the employee SEES as the week's
/// norm on the screen equals what payroll JUDGES the week against.
///
/// <para>
/// <b>Plain language.</b> The Skema screen shows a per-day norm (<c>DailyNormCalculator</c>); the payslip rules
/// compare a week's hours with a week norm. Before S145 the screen added five rounded days (30.00 h for a
/// 30-hour employee) while payroll multiplied the week (37 x 0.811 = 30.007 h): the employee saw one figure and
/// was paid against another. Both now go through ONE helper (<c>DayNorm</c>), so the week norm the engine uses
/// equals the sum of the screen's daily values. A 30-hour contract is stored as 0.811 (NUMERIC(4,3)), so a
/// weekday is Round(37 x 0.811 / 5, 2) = Round(6.0014, 2) = <b>6.00</b> and a Monday-Sunday week is <b>30.00</b>
/// (weekends carry 0).
/// </para>
///
/// <para>
/// <b>Cross-assembly.</b> The left side is the Backend's <c>DailyNormCalculator</c> (the real class, with no local
/// agreement profile and a fake <c>IAgreementConfigLookup</c> that answers the compiled HK / OK26 configuration for
/// any day; the real lookup reads the database and refuses rather than fall back, so a Unit fact cannot use it,
/// S148 TASK-14825, B8). The right
/// side is the Rule Engine's <c>MonthlyTimelineCore</c>: one piece Monday 7 - Sunday 13 September 2026 (no public
/// holiday) at fraction 0.811. Both are asserted against the hand-derived 30.00 as well as against each other, so
/// the two cannot drift together.
/// </para>
///
/// <para>
/// <b>Red conditions</b> (RED by MUTATION at the A.4 gate; <c>docs/AGENTS.md</c> § "RED evidence"): MU-31 (the
/// core's week norm = <c>weekly x fraction</c> instead of the per-day sum) gives 30.007 and trips the rule-side
/// 30.00 assertion and the parity assertion. The fact compiles and passes on the merged A.1 core today.
/// </para>
///
/// <para>
/// <b>S150 TASK-15050-T (W2d; r3.1 P-3, S1-2, S1-5, S1-6, S1-9; ADR-043 D1, D2, D9).</b> The Backend now counts a day as
/// pay does, so the later facts here compare the Backend's figures with the engine's on the days where they used to
/// differ: a month with two weekday søgnehelligdage and a part-time change in the middle (each day at its own fraction,
/// W2d-3), an empty closure day, a month the person is off the flex scheme for ten days, an academic's planned day
/// (W2d-2, R-5a-19) and a part-timer's office-hours day (provisional item 14). The "screen side" is built from what the
/// Backend serves the screen for each day (its norm, its planned hours, its custom), combined by the screen's rule of
/// r3.1 P-3 (a day's difference is worked + credits - norm; the flex total sums the days on the scheme); the browser's
/// own arithmetic is TASK-15052's vitest. Every expected figure is worked by hand in the fact's summary.
/// </para>
/// </summary>
public sealed class ScreenParityTests
{
    private static readonly DateOnly Monday = new(2026, 9, 7);

    // The W2d facts' dates (each weekday checked against the calendar): Friday 1 May 2026; Thursday 14 May (Kristi
    // himmelfartsdag); Friday 15 May; Sunday 17 May; Monday 18 May; Monday 25 May (2. pinsedag); Sunday 31 May; Monday 1
    // June; Wednesday 10 June; Saturday 20 June; Tuesday 30 June 2026. All OK26 (from 1 April 2026).
    private static readonly DateOnly May1 = new(2026, 5, 1);
    private static readonly DateOnly May14 = new(2026, 5, 14);
    private static readonly DateOnly May15 = new(2026, 5, 15);
    private static readonly DateOnly May17 = new(2026, 5, 17);
    private static readonly DateOnly May18 = new(2026, 5, 18);
    private static readonly DateOnly May25 = new(2026, 5, 25);
    private static readonly DateOnly May31 = new(2026, 5, 31);
    private static readonly DateOnly Jun1 = new(2026, 6, 1);
    private static readonly DateOnly Jun10 = new(2026, 6, 10);
    private static readonly DateOnly Jun20 = new(2026, 6, 20);
    private static readonly DateOnly Jun30 = new(2026, 6, 30);

    private const string W2dEmployee = "EMP-S150-W2D";
    private const string W2dOrg = "ORG-PARITY";

    [Fact]
    public async Task Fraction0811_RuleWeekNorm3000_EqualsSumOfDailyNormCalculator()
    {
        var profile = new EmploymentProfile
        {
            EmployeeId = "EMP-S145-PARITY",
            AgreementCode = "HK",
            OkVersion = "OK26",
            EmploymentCategory = "Standard",
            PartTimeFraction = 0.811m,
        };

        // The screen: the per-day norms of the real calculator, Monday-Sunday.
        var screen = CreateScreenCalculator();
        var screenDays = new List<decimal>();
        for (var i = 0; i < 7; i++)
        {
            var norm = await screen.ComputeNormForProfileAsync(profile, Monday.AddDays(i), "ORG-PARITY");
            Assert.NotNull(norm);
            screenDays.Add(norm!.Value);
        }
        var screenWeek = screenDays.Sum();

        // The rule: the core's norm for the same Monday-Sunday week, one piece at fraction 0.811.
        var hk26 = CentralAgreementConfigs.GetConfig("HK", "OK26");
        var entries = Enumerable.Range(0, 5).Select(i => new TimeEntry
        {
            EmployeeId = profile.EmployeeId,
            Date = Monday.AddDays(i),
            Hours = 6.00m,
            AgreementCode = "HK",
            OkVersion = "OK26",
        }).ToList();
        var core = MonthlyTimelineCore.Evaluate(new TimelineCoreInput(
            profile.EmployeeId, Monday, Monday.AddDays(6), null,
            [new ResolvedPiece(Monday, Monday.AddDays(6), 0.811m, hk26)],
            entries, Array.Empty<AbsenceEntry>(), 0m));
        var ruleWeekNorm = core.Norm.NormHoursTotal;

        Assert.Multiple(
            // Five weekdays at 6.00 and a zero weekend: the screen's own figures.
            () => Assert.Equal(new[] { 6.00m, 6.00m, 6.00m, 6.00m, 6.00m, 0m, 0m }, screenDays),
            () => Assert.Equal(30.00m, screenWeek),
            // The rule's week norm: 30.00, not the week-level 37 x 0.811 = 30.007.
            () => Assert.Equal(30.00m, ruleWeekNorm),
            // And the parity itself.
            () => Assert.Equal(screenWeek, ruleWeekNorm));
    }

    /// <summary>
    /// S150 TASK-15000-T (AC-0.10), kind <b>N</b> (names <c>ClippedAbsences</c>, which the sprint creates). An
    /// over-bound day: a 35-hour week makes each weekday 7.0 h, and a vacation day saved earlier at 7.4 h (on the
    /// 37-hour norm) no longer fits it. What the employee SEES for a whole-absence day is the day's norm, 7.0
    /// (the screen's per-day figure, <c>DailyNormCalculator</c>), a day with nothing owed and nothing earned; what
    /// payroll CREDITS the same day is the weekly core's flex credit. They must agree: 7.0 on both sides, the
    /// day's flex difference 0 and the row named as clipped (stored 7.4, credited 7.0). Before QUAL-284 the core
    /// credited 7.4, so the employee saw a day that closed even and payroll booked 0.4 h of flex nobody earned.
    ///
    /// <para>This is the C# half of AC-0.10: it compares the day's norm with the core's credit, not what the
    /// browser shows. The browser half (its day total and the unsaved-edit case) is TASK-15005's vitest.</para>
    ///
    /// <para><b>Expected, derived from the spec.</b> r3.1 P-1: room = max(0, planned - worked) = 7.0 - 0; a row
    /// gets min(stored, room) = min(7.4, 7.0) = 7.0; the day's difference = 0 + 7.0 - 7.0 = 0; REF:282 "an
    /// over-bound day (screen = payroll)".</para>
    ///
    /// <para><b>Red conditions.</b> M-1 (a row is granted its stored hours): the core credits 7.4, so the credit
    /// assertion, the parity assertion, the difference (0.4) and the clip list (empty) all fail.</para>
    /// </summary>
    [Fact]
    public async Task OverBoundDay_ScreenEqualsPayroll()
    {
        var day = new DateOnly(2026, 9, 9); // a Wednesday
        var profile = new EmploymentProfile
        {
            EmployeeId = "EMP-S150-PARITY",
            AgreementCode = "HK",
            OkVersion = "OK26",
            EmploymentCategory = "Standard",
        };
        var week35 = EngineConfigRequests.With(
            CentralAgreementConfigs.GetConfig("HK", "OK26"), nameof(AgreementRuleConfig.WeeklyNormHours), 35.0m);

        // The screen: the day's norm, from the real calculator on the 35-hour configuration.
        var screenNorm = await CreateScreenCalculator(week35).ComputeNormForProfileAsync(profile, day, "ORG-PARITY");

        // Payroll: the weekly core's credit for one vacation day stored at 7.4 on that day.
        var core = MonthlyTimelineCore.Evaluate(new TimelineCoreInput(
            profile.EmployeeId, day, day, null,
            [new ResolvedPiece(day, day, 1.0m, week35)],
            Array.Empty<TimeEntry>(),
            [new AbsenceEntry
            {
                EmployeeId = profile.EmployeeId,
                Date = day,
                AbsenceType = AbsenceTypes.Vacation,
                Hours = 7.4m,
                AgreementCode = "HK",
                OkVersion = "OK26",
            }],
            0m));

        Assert.Multiple(
            () => Assert.Equal(7.0m, screenNorm),
            () => Assert.Equal(7.0m, core.Flex.AbsenceNormCredits),
            () => Assert.Equal(screenNorm, core.Flex.AbsenceNormCredits),
            () => Assert.Equal(0m, core.Flex.Delta),
            () => Assert.Equal(
                [new ClippedAbsence { Date = day, AbsenceType = AbsenceTypes.Vacation, Stored = 7.4m, Credited = 7.0m }],
                core.ClippedAbsences.ToList()));
    }

    // ===========================================================================================
    // S150 TASK-15050-T (W2d): the Backend counts a day as pay does
    // ===========================================================================================

    /// <summary>
    /// S150 TASK-15050-T, fact 1 (AC-2.1, REF:292; r3.1 S1-2), kind <b>F</b>. HK, OK26, 37 h; the dated record's fraction
    /// is 1.0 to Sunday 17 May 2026 and 0.5 from Monday 18 May. The Backend's per-day norm for May 2026
    /// (<c>DailyNormCalculator.ComputeRangeAsync</c>, the Skema month read's <c>dailyNorm</c>, each day through the dated
    /// record of that day) against the engine's month norm for the same two pieces.
    ///
    /// <para><b>Expected, derived from the spec.</b> ADR-043 D1: the norm is 37 x fraction / 5 on each working day and 0
    /// on a weekday søgnehelligdag. May 2026 holds 21 weekdays; Thursday 14 May (Kristi himmelfartsdag) and Monday 25 May
    /// (2. pinsedag) are søgnehelligdage, so 19 are working days. 1-17 May: 1, 4-8, 11-13, 15 = 10 days at 7.40 =
    /// <b>74.00</b>; 18-31 May: 18-22, 26-29 = 9 days at 3.70 = <b>33.30</b>; the month <b>107.30</b>. The per-day norm
    /// is <b>0</b> on 14 and 25 May.</para>
    ///
    /// <para><b>Red conditions (F).</b> On master <c>800dbf99</c> the per-day norm gave a weekday holiday the weekday's
    /// norm (<c>DayNorm.ForDay</c>, weekend-0 only): 14 May reads 7.40, 25 May 3.70, and the month sums 118.40, so the
    /// two holiday assertions, the 1-17 May sum (81.40), the 18-31 May sum (37.00) and both 107.30 assertions fail
    /// (run on master, quoted in the report).</para>
    /// </summary>
    [Fact]
    public async Task MayHolidaysAndFractionChange_DailyNorm_ZeroOnTheHolidays_Sums10730_EqualsPayroll()
    {
        var hk26 = CentralAgreementConfigs.GetConfig("HK", "OK26");
        var screen = CreateScreenCalculator(resolver: new DatedProfileResolver(MayRecord));

        var days = await screen.ComputeRangeAsync(W2dEmployee, May1, May31, W2dOrg);
        var core = MonthlyTimelineCore.Evaluate(new TimelineCoreInput(
            W2dEmployee, May1, May31, null,
            [new ResolvedPiece(May1, May17, 1.0m, hk26), new ResolvedPiece(May18, May31, 0.5m, hk26)],
            Array.Empty<TimeEntry>(), Array.Empty<AbsenceEntry>(), 0m));

        Assert.All(days, d => Assert.NotNull(d.Hours));
        var screenMonth = days.Sum(d => d.Hours!.Value);
        Assert.Multiple(
            () => Assert.Equal(31, days.Count),
            () => Assert.Equal(0m, days.Single(d => d.Date == May14).Hours),
            () => Assert.Equal(0m, days.Single(d => d.Date == May25).Hours),
            () => Assert.Equal(74.00m, days.Where(d => d.Date <= May17).Sum(d => d.Hours!.Value)),
            () => Assert.Equal(33.30m, days.Where(d => d.Date >= May18).Sum(d => d.Hours!.Value)),
            () => Assert.Equal(107.30m, screenMonth),
            () => Assert.Equal(107.30m, core.Flex.NormHours),
            () => Assert.Equal(screenMonth, core.Flex.NormHours));
    }

    /// <summary>
    /// S150 TASK-15050-T, fact 1 (AC-2.1, REF:292; W2d-3; QUAL-226), kind <b>N</b> (names
    /// <see cref="DatedRecord.PartTimeFraction"/>, which TASK-15050 creates). The same month on the screens' month figure
    /// ("hours expected" on Teamoversigt and the balance page, <c>DailyNormCalculator.ComputeMonthNormAsync</c>), each
    /// day's dated record carrying its own fraction, against the engine's month norm.
    ///
    /// <para><b>Expected, derived from the spec.</b> W2d-3 (each day at its own fraction, ADR-043 D1's one month-norm
    /// function): <b>107.30</b>, worked as in the fact above. Under the old month-end fraction it would be 19 x 3.70 =
    /// 70.30, and with the holidays given a norm 118.40.</para>
    ///
    /// <para><b>Red conditions (N).</b> 15050-T/L-1 (the month figure values every day at the month-end fraction) gives
    /// 70.30; 15050-T/L-2 (the month figure gives a weekday søgnehelligdag the weekday's norm) gives 118.40; each fails
    /// both 107.30 assertions and the parity assertion.</para>
    /// </summary>
    [Fact]
    public async Task MayHolidaysAndFractionChange_MonthFigure10730_EqualsPayroll()
    {
        var hk26 = CentralAgreementConfigs.GetConfig("HK", "OK26");
        var screen = CreateScreenCalculator();

        var month = await screen.ComputeMonthNormAsync(
            day => new DatedRecord("HK", null, W2dOrg, MayRecord(day)!.PartTimeFraction),
            May1, May31, monthEndFraction: 0.5m, noRecordAgreementCode: "HK");
        var core = MonthlyTimelineCore.Evaluate(new TimelineCoreInput(
            W2dEmployee, May1, May31, null,
            [new ResolvedPiece(May1, May17, 1.0m, hk26), new ResolvedPiece(May18, May31, 0.5m, hk26)],
            Array.Empty<TimeEntry>(), Array.Empty<AbsenceEntry>(), 0m));

        Assert.Multiple(
            () => Assert.Equal(107.30m, month),
            () => Assert.Equal(107.30m, core.Flex.NormHours),
            () => Assert.Equal(month, core.Flex.NormHours));
    }

    /// <summary>
    /// S150 TASK-15050-T, fact 2 (AC-2.16's C# half, REF:313; r3.1 S1-9, RQ-h; ADR-043 D9, D-12.P6), kind <b>N</b> (names
    /// <see cref="CustomOfTheDay"/>, which TASK-15050 creates). An empty whole-day closure day (<c>CLOSURE_DAY</c>,
    /// <c>WHOLE_DAY</c>) on Friday 15 May 2026, HK OK26, fraction 1.0, no work and no absence. The screen side is the
    /// Backend's two served inputs for the day, its norm (<c>dailyNorm</c>) and its custom (<c>CustomOfTheDay</c>, served
    /// as the day's closure flag and credit), combined by the screen's rule: worked + credits - norm. Payroll's side is the
    /// engine's flex for the one day, given the same custom.
    ///
    /// <para><b>Expected, derived from the spec.</b> A closure day earns nothing and its norm counts (D-12.P6; RQ-h: "an
    /// empty closure day is accepted, the norm counting, and the screen shows the debit"): the custom credits <b>0</b>,
    /// the norm is 37 / 5 = 7.40, so the screen's day difference is 0 + 0 - 7.40 = <b>-7.40</b> and payroll's flex for
    /// the day is <b>-7.40</b>.</para>
    ///
    /// <para><b>Red conditions (N).</b> 15050-T/L-3 (the Backend credits a closure day like a paid day off: its hours,
    /// 7.40) gives the screen a credit of 7.40 and a difference of 0, so the closure-flag, credit, difference and parity
    /// assertions fail.</para>
    /// </summary>
    [Fact]
    public async Task EmptyClosureDay_ScreenDifferenceMinus740_EqualsPayroll()
    {
        var hk26 = CentralAgreementConfigs.GetConfig("HK", "OK26");
        var profile = W2dProfile("HK", 1.0m);
        var closure = new CustomaryDay(
            AgreementCode: null, SingleDate: May15, RecurringMonth: null, RecurringDay: null, Kind: "CLOSURE_DAY",
            Part: "WHOLE_DAY", PartFromTime: null, PartHours: null, PaidMode: null, ValidFrom: new DateOnly(2026, 1, 1),
            ValidTo: null, IsVoided: false);

        var screenNorm = await CreateScreenCalculator().ComputeNormForProfileAsync(profile, May15, W2dOrg);
        var screenCustom = CustomOfTheDay.ValueOn(May15, closure, hk26, profile.PartTimeFraction);
        var screenDifference = 0m + screenCustom.Credit - screenNorm!.Value;

        var core = MonthlyTimelineCore.Evaluate(new TimelineCoreInput(
            W2dEmployee, May1, May31, null,
            [new ResolvedPiece(May15, May15, 1.0m, hk26)],
            Array.Empty<TimeEntry>(), Array.Empty<AbsenceEntry>(), 0m)
        {
            CustomaryDays = [new FrozenCustomaryDay(May15, "CLOSURE_DAY", "WHOLE_DAY", null, null, null)],
        });

        Assert.Multiple(
            () => Assert.True(screenCustom.IsClosureDay),
            () => Assert.False(screenCustom.IsPaidDayOff),
            () => Assert.Equal(0m, screenCustom.Credit),
            () => Assert.Equal(7.40m, screenNorm),
            () => Assert.Equal(-7.40m, screenDifference),
            () => Assert.Equal(0m, Assert.Single(core.FlexDays).Credits),
            () => Assert.Equal(-7.40m, core.Flex.Delta),
            () => Assert.Equal(screenDifference, core.Flex.Delta));
    }

    /// <summary>
    /// S150 TASK-15050-T, fact 3 (AC-2.18's C# half, REF:315; r3.1 S1-6, P-3 C3-R4), kind <b>R</b>. HK OK26, fraction
    /// 1.0, June 2026 (22 weekdays, no søgnehelligdag), opening balance 0, 8.00 h worked on every weekday; off the flex
    /// scheme from Wednesday 10 June, on again from Saturday 20 June.
    ///
    /// <para><b>How the screen side is built.</b> The Backend's per-day norm (<c>ComputeRangeAsync</c>, served as
    /// <c>dailyNorm</c>), each day's worked hours, and each day's flex membership as HR's history gives it (served per day
    /// as <c>days[].onFlexScheme</c>; that the month read serves exactly these flags is pinned in Docker by
    /// <c>SkemaDayAsPayCountsItTests.MonthRead_MembershipOffTenthToNineteenth_FlagsTheDays_FlexTotalPlus840</c>), summed by
    /// the screen's rule: the flex total adds each flagged day's difference (worked - norm) and skips an off-scheme day.
    /// Payroll's side is the engine's on-scheme flex delta over three pieces, on 1-9, off 10-19, on 20-30 June.</para>
    ///
    /// <para><b>Expected, derived from the spec.</b> S1-6: an off-scheme day's hours and norm do not enter flex. On-scheme
    /// weekdays: 1-5, 8, 9 (7) and 22-26, 29, 30 (7) = 14, each 8.00 - 7.40 = +0.60, so the screen's flex total is
    /// <b>+8.40</b> and the engine's flex delta for the month is <b>+8.40</b>. (For the record, not asserted here: the
    /// engine settles the exit on Tuesday 9 June, +4.20 forfeited, and closes the month at +4.20.)</para>
    ///
    /// <para><b>Red conditions (R).</b> Holds on master (the engine's stretches are W2c's; the Backend's June norm has no
    /// holiday to change). A Backend norm that drifted from the engine's on any June weekday, or an engine that let an
    /// off-scheme day into its delta (15030-T/L-5: +13.20), fails the parity and the +8.40 assertions.</para>
    /// </summary>
    [Fact]
    public async Task IntraMonthMembership_ScreenFlexTotalPlus840_EqualsPayrollDelta()
    {
        var hk26 = CentralAgreementConfigs.GetConfig("HK", "OK26");
        var screen = CreateScreenCalculator(resolver: new DatedProfileResolver(_ => W2dProfile("HK", 1.0m)));
        var worked = new Dictionary<DateOnly, decimal>();
        for (var day = Jun1; day <= Jun30; day = day.AddDays(1))
        {
            if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
                worked[day] = 8.00m;
        }

        static bool OnScheme(DateOnly day) => day < Jun10 || day >= Jun20;

        var norms = await screen.ComputeRangeAsync(W2dEmployee, Jun1, Jun30, W2dOrg);
        var screenFlexTotal = norms
            .Where(n => OnScheme(n.Date))
            .Sum(n => worked.GetValueOrDefault(n.Date) - n.Hours!.Value);

        var core = MonthlyTimelineCore.Evaluate(new TimelineCoreInput(
            W2dEmployee, Jun1, Jun30, null,
            [
                new ResolvedPiece(Jun1, Jun10.AddDays(-1), 1.0m, hk26),
                new ResolvedPiece(Jun10, Jun20.AddDays(-1), 1.0m, hk26) { OnFlexScheme = false },
                new ResolvedPiece(Jun20, Jun30, 1.0m, hk26),
            ],
            worked.Select(w => new TimeEntry
            {
                EmployeeId = W2dEmployee, Date = w.Key, Hours = w.Value, AgreementCode = "HK", OkVersion = "OK26",
            }).ToList(),
            Array.Empty<AbsenceEntry>(), 0m));

        Assert.Multiple(
            () => Assert.Equal(22, worked.Count),
            () => Assert.Equal(14, worked.Keys.Count(OnScheme)),
            () => Assert.Equal(8.40m, screenFlexTotal),
            () => Assert.Equal(8.40m, core.Flex.Delta),
            () => Assert.Equal(screenFlexTotal, core.Flex.Delta));
    }

    /// <summary>
    /// S150 TASK-15050-T, fact 5 (R-5a-19; W2d-2; r3.1 S1-5; ADR-043 provisional item 4), kind <b>F</b>. An academic
    /// (norm model <c>ANNUAL_ACTIVITY</c>, <c>AC_RESEARCH</c> OK26) whose configuration's weekly hours are 30.00, fraction
    /// 1.0, on Wednesday 10 June 2026, a working day. The Backend's planned day (<c>ConsumptionCalculator</c>: the served
    /// <c>consumptionBasis</c> and the vacation divisor) against the engine's (the absence route's credit of a 7.40 h
    /// vacation, which the engine allocates at most the day's planned hours, <c>AbsenceRule.DayInputsFor</c>).
    ///
    /// <para><b>Expected, derived from the spec.</b> S1-5 and W2d-2: one <c>PlannedHours.ForDay</c> call for every norm
    /// model, from the configuration's own weekly hours: 30.00 x 1.0 / 5 = <b>6.00</b> on both sides; a 6.00 h vacation
    /// therefore counts 6.00 / 6.00 = <b>1.0000</b> day, and the engine credits a 7.40 h vacation <b>6.00</b>.</para>
    ///
    /// <para><b>Red conditions (F).</b> On master <c>800dbf99</c> the Backend planned an academic day from a fixed 37 h
    /// (<c>ConsumptionCalculator.AcademicDayHours</c>, 37 x 1.0 / 5 = 7.40), so the planned and divisor assertions read
    /// 7.40, the 6.00 h vacation counts 0.8108 and the parity assertion fails (run on master, quoted in the report).</para>
    /// </summary>
    [Fact]
    public async Task AcademicDay_ConfiguredWeekly30_PlannedSixOnBothSides()
    {
        var academic30 = EngineConfigRequests.With(
            CentralAgreementConfigs.GetConfig("AC_RESEARCH", "OK26"), nameof(AgreementRuleConfig.WeeklyNormHours), 30.00m);
        var profile = W2dProfile("AC_RESEARCH", 1.0m);
        var resolver = new DatedProfileResolver(_ => profile);
        var backend = new ConsumptionCalculator(CreateScreenCalculator(academic30, resolver), resolver);

        var planned = await backend.FullDayHoursAsync(W2dEmployee, Jun10, W2dOrg);
        var divisor = Assert.Single(await backend.ComputeAsync(W2dEmployee, [(Jun10, 6.00m)], W2dOrg));
        var engine = AbsenceRule.Evaluate(
            profile,
            [new AbsenceEntry
            {
                EmployeeId = W2dEmployee, Date = Jun10, AbsenceType = AbsenceTypes.Vacation, Hours = 7.40m,
                AgreementCode = "AC_RESEARCH", OkVersion = "OK26",
            }],
            Jun10, Jun10, academic30, Array.Empty<TimeEntry>());

        Assert.Multiple(
            () => Assert.Equal(NormModel.ANNUAL_ACTIVITY, academic30.NormModel), // the fixture is an academic one
            () => Assert.Equal(6.00m, planned),
            () => Assert.Equal(6.00m, divisor.FullDayHours),
            () => Assert.Equal(1.0000m, divisor.Feriedage),
            () => Assert.Equal(6.00m, Assert.Single(engine.LineItems).Hours),
            () => Assert.Equal(planned, Assert.Single(engine.LineItems).Hours));
    }

    /// <summary>
    /// S150 TASK-15050-T, fact 7 (r3.1 S1-5; ADR-043 D2, provisional item 14, R-D36), kind <b>F</b>. HK OK26 under the
    /// paid-absence credit basis <c>OFFICE_HOURS</c> with a Monday window of 08:00-15:30, fraction 0.5, on Monday 18 May
    /// 2026. The Backend's planned day (the served <c>consumptionBasis</c> and the vacation divisor) and its norm
    /// (<c>dailyNorm</c>), against the engine's planned day (its credit of a 7.40 h vacation).
    ///
    /// <para><b>Expected, derived from the spec.</b> Provisional item 14: under office hours a day of paid absence is
    /// credited the window x the fraction, round(450 min x 0.5 / 60, 2) = <b>3.75</b> on both sides; a 3.75 h vacation
    /// counts <b>1.0000</b> day; paid absence never changes the norm (D1), which stays round(37 x 0.5 / 5, 2) =
    /// <b>3.70</b>. (The bound's 3.75 is pinned in Docker by
    /// <c>SkemaDayAsPayCountsItTests.OfficeHoursMonday_PlannedAndBoundRead375_NormStays370</c>.)</para>
    ///
    /// <para><b>Red conditions (F).</b> On master <c>800dbf99</c> the Backend's planned day was the § 7 nr. 2 norm share,
    /// 3.70, so the planned and divisor assertions read 3.70, the 3.75 h vacation counts 1.0135 and the parity
    /// assertion fails (run on master, quoted in the report).</para>
    /// </summary>
    [Fact]
    public async Task OfficeHoursMonday_HalfTime_PlannedAndDivisor375_NormStays370()
    {
        var office = EngineConfigRequests.With(
            EngineConfigRequests.With(
                CentralAgreementConfigs.GetConfig("HK", "OK26"), nameof(AgreementRuleConfig.PaidAbsenceCreditBasis), "OFFICE_HOURS"),
            nameof(AgreementRuleConfig.OfficeHours),
            new List<OfficeHoursWindow> { new(DayOfWeek.Monday, new TimeOnly(8, 0), new TimeOnly(15, 30)) });
        var profile = W2dProfile("HK", 0.5m);
        var resolver = new DatedProfileResolver(_ => profile);
        var norms = CreateScreenCalculator(office, resolver);
        var backend = new ConsumptionCalculator(norms, resolver);

        var planned = await backend.FullDayHoursAsync(W2dEmployee, May18, W2dOrg);
        var divisor = Assert.Single(await backend.ComputeAsync(W2dEmployee, [(May18, 3.75m)], W2dOrg));
        var norm = await norms.ComputeNormForProfileAsync(profile, May18, W2dOrg);
        var engine = AbsenceRule.Evaluate(
            profile,
            [new AbsenceEntry
            {
                EmployeeId = W2dEmployee, Date = May18, AbsenceType = AbsenceTypes.Vacation, Hours = 7.40m,
                AgreementCode = "HK", OkVersion = "OK26",
            }],
            May18, May18, office, Array.Empty<TimeEntry>());

        Assert.Multiple(
            () => Assert.Equal(3.75m, planned),
            () => Assert.Equal(3.75m, divisor.FullDayHours),
            () => Assert.Equal(1.0000m, divisor.Feriedage),
            () => Assert.Equal(3.70m, norm),
            () => Assert.Equal(3.75m, Assert.Single(engine.LineItems).Hours),
            () => Assert.Equal(planned, Assert.Single(engine.LineItems).Hours));
    }

    /// <summary>The W2d facts' dated record for a day of May 2026: HK, fraction 1.0 to Sunday 17 May, 0.5 from Monday 18 May.</summary>
    private static EmploymentProfile? MayRecord(DateOnly day) => W2dProfile("HK", day < May18 ? 1.0m : 0.5m);

    private static EmploymentProfile W2dProfile(string agreementCode, decimal fraction) => new()
    {
        EmployeeId = W2dEmployee,
        AgreementCode = agreementCode,
        OkVersion = "OK26",
        EmploymentCategory = "Standard",
        PartTimeFraction = fraction,
        OrgId = W2dOrg,
    };

    private static DailyNormCalculator CreateScreenCalculator(
        AgreementRuleConfig? config = null, IEmploymentProfileResolver? resolver = null)
    {
        // S148 TASK-14825 (B8): the lookup is faked, the calculator is real. The compiled HK / OK26 config is the
        // value the seeds carry (PIN-2), so the screen's per-day norms are derived from the same figures as before.
        return new DailyNormCalculator(resolver ?? new NoProfileResolver(), new CompiledHkOk26Lookup(config));
    }

    /// <summary>Answers each day's dated record from a function of the day (the W2d facts' record timeline).</summary>
    private sealed class DatedProfileResolver(Func<DateOnly, EmploymentProfile?> recordOn) : IEmploymentProfileResolver
    {
        public Task<EmploymentProfile?> GetByEmployeeIdAtAsync(string employeeId, DateOnly asOfDate, CancellationToken ct = default) =>
            Task.FromResult(recordOn(asOfDate));
    }

    /// <summary>Answers the compiled HK / OK26 configuration, or the one handed in, for any organisation, position and day.</summary>
    private sealed class CompiledHkOk26Lookup : IAgreementConfigLookup
    {
        private readonly AgreementRuleConfig _config;

        public CompiledHkOk26Lookup(AgreementRuleConfig? config = null) =>
            _config = config ?? CentralAgreementConfigs.GetConfig("HK", "OK26");

        public Task<AgreementRuleConfig> ResolveAsync(
            string orgId, string agreementCode, string okVersion, string? position, DateOnly asOf,
            CancellationToken ct = default) => Task.FromResult(_config);

        public Task<AgreementRuleConfig> ResolveCentralAsync(
            string agreementCode, string okVersion, DateOnly asOf, CancellationToken ct = default) =>
            Task.FromResult(_config);
    }

    /// <summary>Not used by <c>ComputeNormForProfileAsync</c> (the profile is handed in).</summary>
    private sealed class NoProfileResolver : IEmploymentProfileResolver
    {
        public Task<EmploymentProfile?> GetByEmployeeIdAtAsync(string employeeId, DateOnly asOfDate, CancellationToken ct = default) =>
            Task.FromResult<EmploymentProfile?>(null);
    }
}
