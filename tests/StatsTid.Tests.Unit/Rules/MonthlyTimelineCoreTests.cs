using System.Reflection;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Config;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// The pure monthly core (<c>MonthlyTimelineCore.Evaluate</c>), pinned from the SPEC: ADR-043 D1 and D2,
/// refinement A2, the precision rule and the Stage A criteria "Weekly judging" through "Flex".
///
/// <para>
/// <b>Plain language — what these pins exist for.</b> Before S145 the overtime, norm and flex
/// rules compared a whole <i>period's</i> hours with <i>one week's</i> norm. A month of full-time
/// hours (22 weekdays × 7.40 = 162.80 h) was judged against 37 h, so every ordinary September
/// "earned" about 126 h of overtime and flex that nobody worked. The core judges <b>the calendar month
/// day by day</b> instead: each evaluated day carries its own month norm from that day's own piece (a
/// weekend day or a weekday søgnehelligdag carries none), the norm row and flex report the same norm, a
/// leaver's days after the last employed day are not evaluated, and a month pays only what is dated inside
/// it. A piece that starts before the month (a replay sends the pieces as frozen) is read by no result: no
/// day before the period is evaluated.
/// </para>
///
/// <para>
/// <b>Calendar facts used throughout</b> (verified, 2026): Tuesday 1 September; Monday 31 August is
/// the day before September (a piece may start there; the day is evaluated by no result); Wednesday 30
/// September; September has 22 weekdays and no public holiday; 1 April is a Wednesday (the OK24→OK26
/// boundary). A full-time HK weekday carries a norm of 7.40 h. All expected figures below are
/// hand-derived from the month norm (ADR-043 D1).
/// </para>
///
/// <para>
/// <b>Red conditions</b> (RED by MUTATION, never by reverting; <c>docs/AGENTS.md</c> § "RED evidence").
/// Each fact names its mutation: MU-01 (the whole window as one week) · MU-04 (<c>SettlementCutoff</c>
/// ignored) · MU-05 (norm for uncovered weekdays) · MU-07 (one fraction per week, the Sunday's) · MU-08
/// (NORMAL_HOURS for days before the period) · MU-10 (annual mode through weekday norms) · MU-11 (flex
/// clamped per week) · MU-12 (cap from the first covered day) · MU-13 (default credit <c>7.4 × fraction</c>,
/// unrounded) · 15073-T/L-6 and 15076/L-1 (days past <c>PeriodEnd</c> evaluated) · 15076/L-2 (an entry past
/// <c>PeriodEnd</c> counted) · MU-42 (default credit takes the settlement
/// day's fraction, not the absence day's). The norm row's own facts are <c>NormCheckRuleTests.MonthNorm_*</c>.
/// </para>
/// </summary>
public sealed class MonthlyTimelineCoreTests
{
    private const string Emp = "EMP-S145";

    // ---- the days the specs talk about ---------------------------------------------------------
    private static readonly DateOnly Mar30 = new(2026, 3, 30);
    private static readonly DateOnly Mar31 = new(2026, 3, 31);
    private static readonly DateOnly Apr1 = new(2026, 4, 1);
    private static readonly DateOnly Apr3 = new(2026, 4, 3);
    private static readonly DateOnly Apr5 = new(2026, 4, 5);
    private static readonly DateOnly Apr30 = new(2026, 4, 30);
    private static readonly DateOnly Aug31 = new(2026, 8, 31);
    private static readonly DateOnly Sep1 = new(2026, 9, 1);
    private static readonly DateOnly Sep2 = new(2026, 9, 2);
    private static readonly DateOnly Sep3 = new(2026, 9, 3);
    private static readonly DateOnly Sep4 = new(2026, 9, 4);
    private static readonly DateOnly Sep6 = new(2026, 9, 6);
    private static readonly DateOnly Sep7 = new(2026, 9, 7);
    private static readonly DateOnly Sep8 = new(2026, 9, 8);
    private static readonly DateOnly Sep9 = new(2026, 9, 9);
    private static readonly DateOnly Sep10 = new(2026, 9, 10);
    private static readonly DateOnly Sep11 = new(2026, 9, 11);
    private static readonly DateOnly Sep14 = new(2026, 9, 14);
    private static readonly DateOnly Sep15 = new(2026, 9, 15);
    private static readonly DateOnly Sep16 = new(2026, 9, 16);
    private static readonly DateOnly Sep18 = new(2026, 9, 18);
    private static readonly DateOnly Sep20 = new(2026, 9, 20);
    private static readonly DateOnly Sep21 = new(2026, 9, 21);
    private static readonly DateOnly Sep25 = new(2026, 9, 25);
    private static readonly DateOnly Sep28 = new(2026, 9, 28);
    private static readonly DateOnly Sep29 = new(2026, 9, 29);
    private static readonly DateOnly Sep30 = new(2026, 9, 30);
    private static readonly DateOnly Oct1 = new(2026, 10, 1);
    private static readonly DateOnly Oct2 = new(2026, 10, 2);
    private static readonly DateOnly Oct4 = new(2026, 10, 4);
    private static readonly DateOnly Oct31 = new(2026, 10, 31);

    // ---- the live configs the facts run on -----------------------------------------------------
    private static readonly AgreementRuleConfig Hk24 = CentralAgreementConfigs.GetConfig("HK", "OK24");
    private static readonly AgreementRuleConfig Hk26 = CentralAgreementConfigs.GetConfig("HK", "OK26");
    private static readonly AgreementRuleConfig Ac26 = CentralAgreementConfigs.GetConfig("AC", "OK26");
    private static readonly AgreementRuleConfig AcDepartmentHead26 = CentralAgreementConfigs.GetConfig("AC", "OK26", "DEPARTMENT_HEAD");
    private static readonly AgreementRuleConfig AcResearch26 = CentralAgreementConfigs.GetConfig("AC_RESEARCH", "OK26");

    // =============================================================================================
    // helpers
    // =============================================================================================

    /// <summary>Init-only properties and no <c>with</c>: a synthetic config is a reflection copy with edits.</summary>
    private static AgreementRuleConfig With(AgreementRuleConfig source, params (string Property, object Value)[] changes)
    {
        var edits = changes.ToDictionary(c => c.Property, c => c.Value);
        var clone = (AgreementRuleConfig)Activator.CreateInstance(typeof(AgreementRuleConfig))!;
        foreach (var property in typeof(AgreementRuleConfig).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            property.SetValue(clone, edits.TryGetValue(property.Name, out var value) ? value : property.GetValue(source));
        return clone;
    }

    private static ResolvedPiece Piece(DateOnly from, DateOnly to, decimal fraction, AgreementRuleConfig config) =>
        new(from, to, fraction, config);

    private static TimeEntry Entry(DateOnly day, decimal hours) => new()
    {
        EmployeeId = Emp,
        Date = day,
        Hours = hours,
        AgreementCode = "HK",
        OkVersion = "OK26",
    };

    /// <summary>One entry per WEEKDAY in [from, to] at <paramref name="perDay"/> hours, with bands overriding ranges.</summary>
    private static List<TimeEntry> WeekdayHours(
        DateOnly from, DateOnly to, decimal perDay, params (DateOnly From, DateOnly To, decimal Hours)[] bands)
    {
        var entries = new List<TimeEntry>();
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                continue;
            var current = day;
            var hours = bands.Any(b => current >= b.From && current <= b.To)
                ? bands.First(b => current >= b.From && current <= b.To).Hours
                : perDay;
            entries.Add(Entry(day, hours));
        }
        return entries;
    }

    private static TimelineCoreResult Run(
        DateOnly periodStart,
        DateOnly periodEnd,
        DateOnly? settlementCutoff,
        IReadOnlyList<ResolvedPiece> pieces,
        IReadOnlyList<TimeEntry> entries,
        IReadOnlyList<AbsenceEntry>? absences = null,
        decimal previousFlexBalance = 0m) =>
        MonthlyTimelineCore.Evaluate(new TimelineCoreInput(
            Emp, periodStart, periodEnd, settlementCutoff, pieces, entries,
            absences ?? Array.Empty<AbsenceEntry>(), previousFlexBalance));

    private static decimal Val(decimal? value)
    {
        Assert.NotNull(value);
        return value!.Value;
    }

    /// <summary>Exact line set, order-insensitive (the spec fixes the lines, not their order).</summary>
    private static void AssertLines(CalculationResult result, params (string TimeType, decimal Hours, decimal Rate, DateOnly Date)[] expected)
    {
        static List<(string, decimal, decimal, DateOnly)> Sorted(IEnumerable<(string TimeType, decimal Hours, decimal Rate, DateOnly Date)> lines) =>
            lines.OrderBy(l => l.Date).ThenBy(l => l.TimeType, StringComparer.Ordinal)
                 .Select(l => (l.TimeType, l.Hours, l.Rate, l.Date)).ToList();

        var actual = Sorted(result.LineItems.Select(l => (l.TimeType, l.Hours, l.Rate, l.Date)));
        Assert.Equal(Sorted(expected), actual);
    }

    /// <summary>No overtime/merarbejde line at all, and no flex payout either.</summary>
    private static void AssertNoOvertimeLinesAndNoFlexPayout(TimelineCoreResult result)
    {
        Assert.Equal("OVERTIME_CALC", result.Overtime.RuleId);
        Assert.True(result.Overtime.Success);
        Assert.Empty(result.Overtime.LineItems);
        Assert.Empty(result.FlexPayouts); // S150 TASK-15031-T: re-pinned (FlexPayout became the list FlexPayouts; none is paid)
    }

    // =============================================================================================
    // A1 — the defect pinned, then fixed (refinement :581)
    // =============================================================================================

    /// <summary>
    /// September 2026, full-time HK, 7.40 h every weekday INCLUDING Monday 31 August (a context day),
    /// opening flex balance 0. Today: OVERTIME_50 3.0, OVERTIME_100 122.8, norm 37, flex +125.8.
    /// After: no overtime, norm 162.80 (22 × 7.40), flex delta 0, no payout. RED by MU-01.
    /// </summary>
    [Fact]
    public void Core_September2026_FullTimeHK_AtNorm_With31AugContext_NoOvertime_NormTotal16280_FlexZero()
    {
        var entries = WeekdayHours(Aug31, Sep30, 7.40m);

        var result = Run(Sep1, Sep30, null, [Piece(Aug31, Sep30, 1.0m, Hk26)], entries);

        AssertNoOvertimeLinesAndNoFlexPayout(result);

        Assert.Equal("NORM_CHECK_37H", result.Norm.RuleId);
        Assert.Equal(162.80m, Val(result.Norm.NormHoursTotal));        // 22 weekdays × 7.40, the month's own days only
        Assert.Equal(162.80m, Val(result.Norm.ActualHoursTotal));      // 31 August's 7.40 is context: not counted
        Assert.Equal(0m, Val(result.Norm.Deviation));
        Assert.True(result.Norm.NormFulfilled);

        Assert.Equal(0m, result.Flex.PreviousBalance);
        Assert.Equal(0m, result.Flex.Delta);
        Assert.Equal(0m, result.Flex.NewBalance);
        Assert.Equal(0m, result.Flex.ExcessForPayout);
        Assert.Equal(162.80m, result.Flex.WorkedHours);
        Assert.Equal(162.80m, result.Flex.NormHours);
    }

    /// <summary>The AC twin of the defect (refinement :581): before 125.8 merarbejde, after 0. RED by MU-01.</summary>
    [Fact]
    public void Core_September2026_FullTimeAC_AtNorm_With31AugContext_NoMerarbejde()
    {
        var entries = WeekdayHours(Aug31, Sep30, 7.40m);

        var result = Run(Sep1, Sep30, null, [Piece(Aug31, Sep30, 1.0m, Ac26)], entries);

        AssertNoOvertimeLinesAndNoFlexPayout(result);
        Assert.Equal(162.80m, Val(result.Norm.NormHoursTotal));
        Assert.Equal(0m, result.Flex.Delta);
    }

    // =============================================================================================
    // Weekly judging, F1 settlement (refinement :582-587)
    // =============================================================================================

    /// <summary>
    /// "Weekly judging, stated tail": the week 14–20 September worked at 8 h per weekday = 40.00 h
    /// against norm 37.00 (5 × 7.40) and 100% threshold 40.00 (5 × 8.00): excess 3.00, all of it
    /// inside the 50% band. September pays exactly OVERTIME_50 3.00, dated SUNDAY 20 September, and
    /// nothing else. RED by MU-02 (dated Monday) and MU-01.
    ///
    /// <para>
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20, S1-3: no weekly overtime line; every hour above the norm is flex).
    /// Kind F (master returns OVERTIME_50 3.00 dated 20 September). By hand: the same 3.00 h are September's flex
    /// surplus, 165.80 worked - 162.80 norm, and nothing is paid out. Renamed from
    /// ..._PaysOvertime50_300_DatedSunday20Sep_Only.
    /// </para>
    /// </summary>
    [Fact]
    public void Core_StatedTail_Week14To20At8h_PaysNoOvertime_TheThreeHoursAreFlex()
    {
        var entries = WeekdayHours(Aug31, Sep30, 7.40m, (Sep14, Sep18, 8.00m));

        var result = Run(Sep1, Sep30, null, [Piece(Aug31, Sep30, 1.0m, Hk26)], entries);

        AssertNoOvertimeLinesAndNoFlexPayout(result); // S150 TASK-15030-T: re-pinned (was OVERTIME_50 3.00 dated 20 September)
        // The same 3.00 h is this month's flex surplus (worked 165.80 vs norm 162.80); no plus cap is
        // configured, so nothing is removed and nothing is paid out.
        Assert.Equal(3.00m, result.Flex.Delta);
        Assert.Equal(3.00m, result.Flex.NewBalance);
        Assert.Empty(result.FlexPayouts); // S150 TASK-15031-T: re-pinned (FlexPayout became the list FlexPayouts; none is paid)
    }

    /// <summary>
    /// F1 closing week (fixtures per R18): 28–30 September worked 9 h each, 1–2 October 7.40 h each =
    /// 41.80 h in the week 28 Sep – 4 Oct (norm 37.00, thresholds 37.00 / 40.00): OVERTIME_50 3.00 +
    /// OVERTIME_100 1.80. That week's SUNDAY is 4 October, so OCTOBER settles it, dated 4 October;
    /// September pays nothing for it (its 3 × 1.60 = 4.80 h of extra hours are flex, not overtime).
    /// RED by MU-03 (week settled by the month of its Monday).
    ///
    /// <para>
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20, S1-3: no weekly settlement and no overtime line). Kind F (master
    /// returns OVERTIME_50 3.00 and OVERTIME_100 1.80 dated 4 October for October). By hand: September's flex is
    /// 3 x (9.00 - 7.40) = +4.80 (the closing days stay September's); October holds no overtime line, its own days
    /// only (22 weekdays x 7.40 = 162.80 norm, the same worked, delta 0), and the three September context days
    /// are in no October figure. Renamed from ..._SettledByOctober_Dated4Oct_SeptemberPaysNothing.
    /// </para>
    /// </summary>
    [Fact]
    public void Core_ClosingWeek_PaysNoOvertime_SeptemberFlexPlus480_OctoberCountsOnlyItsOwnDays()
    {
        var entries = WeekdayHours(Aug31, Oct31, 7.40m, (Sep28, Sep30, 9.00m));

        // September: closing week is NOT settled here.
        var september = Run(Sep1, Sep30, null, [Piece(Aug31, Sep30, 1.0m, Hk26)], entries.Where(e => e.Date <= Sep30).ToList());
        AssertNoOvertimeLinesAndNoFlexPayout(september);
        Assert.Equal(4.80m, september.Flex.Delta); // 3 days × (9.00 − 7.40)

        // October: opening week starts Monday 28 September (three context days), pieces start there.
        var october = Run(Oct1, Oct31, null, [Piece(Sep28, Oct31, 1.0m, Hk26)], entries.Where(e => e.Date >= Sep28).ToList());
        AssertNoOvertimeLinesAndNoFlexPayout(october); // S150 TASK-15030-T: re-pinned (was OVERTIME_50 3.00 + OVERTIME_100 1.80 dated 4 October)

        // October's own figures never include the three context days: 22 weekdays × 7.40, flex delta 0
        // (the context days' 27.00 h are NOT October's flex), and no NORMAL_HOURS line dated in September.
        Assert.Equal(162.80m, Val(october.Norm.NormHoursTotal));
        Assert.Equal(162.80m, Val(october.Norm.ActualHoursTotal));
        Assert.Equal(0m, october.Flex.Delta);
        Assert.DoesNotContain(october.Norm.LineItems, l => l.Date < Oct1);
    }

    // S150 TASK-15030-T: retired (Core_TailCrossing_OctoberPays300_Dated4Oct). Its whole premise, a week that crosses
    // a month end is settled by the month holding its Sunday and its overtime is dated that Sunday, is gone: the
    // engine settles no week and writes no overtime line (r3.1 REF:20, S1-3). Its one surviving half, October counts
    // only its own days and September pays nothing for the tail, is pinned by
    // Core_ClosingWeek_PaysNoOvertime_SeptemberFlexPlus480_OctoberCountsOnlyItsOwnDays.

    // =============================================================================================
    // Employment edges (refinement :597-601)
    // =============================================================================================

    /// <summary>
    /// Leaver whose last day is Tuesday 29 September, working 9 h on 28 and 29 September. The week
    /// 28 Sep – 4 Oct is settled by the LAST EMPLOYED DAY (the cutoff), i.e. in September, dated 29
    /// September, and judged on its two employed days only: norm 14.80 (2 × 7.40), 50% threshold
    /// 14.80, 100% threshold 16.00 (2 × 8.00); 18.00 h worked → OVERTIME_50 1.20 (14.80→16.00) +
    /// OVERTIME_100 2.00 (16.00→18.00). RED by MU-04 (cutoff ignored: the week then belongs to October
    /// and September pays nothing).
    ///
    /// <para>
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20, S1-3). Kind F (master returns OVERTIME_50 1.20 and OVERTIME_100 2.00
    /// dated 29 September). By hand: the leaver's days after the cutoff carry no norm, so the month's norm is the
    /// 21 employed weekdays x 7.40 = 155.40; worked 21 x 7.40 + 2 x (9.00 - 7.40) = 158.60; delta +3.20; no line.
    /// Renamed from ..._Pays120And200_Dated29Sep.
    /// </para>
    /// </summary>
    [Fact]
    public void Core_Leaver_LastDayTue29Sep_PaysNoOvertime_NormCoversEmployedDaysOnly()
    {
        var entries = WeekdayHours(Aug31, Sep29, 7.40m, (Sep28, Sep29, 9.00m));

        var result = Run(Sep1, Sep30, Sep29, [Piece(Aug31, Sep29, 1.0m, Hk26)], entries);

        AssertNoOvertimeLinesAndNoFlexPayout(result); // S150 TASK-15030-T: re-pinned (was OVERTIME_50 1.20 + OVERTIME_100 2.00 dated 29 September)

        // Wednesday 30 September is not employed, so it carries no norm: 21 weekdays × 7.40.
        Assert.Equal(155.40m, Val(result.Norm.NormHoursTotal));
        Assert.Equal(155.40m, result.Flex.NormHours); // S150 TASK-15030-T: judged, the later assertions never ran on the first run
        Assert.Equal(3.20m, result.Flex.Delta);

        // S150 TASK-15031-T (S1-8, R-D50): the cutoff is sent on purpose, so the stretch ending on it is the LEAVER
        // exit: the 3.20 h are forfeited and the month closes at 0. Identity: 0 + 3.20 - 0 - 3.20 + 0 = 0.
        var exit = Assert.Single(result.Flex.Exits);
        Assert.Equal((Sep29, "LEAVER", 3.20m), (exit.Date, exit.Kind, exit.Balance));
        Assert.Equal(3.20m, result.Flex.ExitForfeitedHours);
        Assert.Equal(0m, result.Flex.NewBalance);
    }

    /// <summary>
    /// Starter hired Thursday 3 September: the opening week 31 Aug – 6 Sep counts norm only for the two
    /// employed days, 3 and 4 September (2 × 7.40 = 14.80; 50% threshold 14.80; 100% threshold 16.00),
    /// not for the uncovered Monday–Wednesday. Worked 8 h on both = 16.00 h → OVERTIME_50 1.20, dated
    /// Sunday 6 September (had the week been judged against 37, nothing would be paid). The month's own
    /// norm is the 20 employed weekdays: 148.00. RED by MU-05.
    ///
    /// <para>
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20, S1-3). Kind F (master returns OVERTIME_50 1.20 dated 6 September).
    /// By hand: the norm is the 20 employed weekdays x 7.40 = 148.00 (3, 4, 7-11, 14-18, 21-25, 28-30 September);
    /// worked 20 x 7.40 + 2 x 0.60 = 149.20; delta +1.20; no line. Renamed from
    /// ..._OpeningWeekNormOnlyEmployedDays_1480.
    /// </para>
    /// </summary>
    [Fact]
    public void Core_Starter_Thu3Sep_NoOvertime_NormOnlyEmployedDays_1480()
    {
        var entries = WeekdayHours(Sep3, Sep30, 7.40m, (Sep3, Sep4, 8.00m));

        var result = Run(Sep1, Sep30, null, [Piece(Sep3, Sep30, 1.0m, Hk26)], entries);

        AssertNoOvertimeLinesAndNoFlexPayout(result); // S150 TASK-15030-T: re-pinned (was OVERTIME_50 1.20 dated 6 September)
        Assert.Equal(148.00m, Val(result.Norm.NormHoursTotal));
        Assert.Equal(148.00m, result.Flex.NormHours); // S150 TASK-15030-T: judged, the later assertions never ran on the first run
        Assert.Equal(1.20m, result.Flex.Delta);
    }

    // =============================================================================================
    // OK-boundary week and opening-week fraction change (refinement :602-607)
    // =============================================================================================

    // S150 TASK-15030-T: retired (Core_OkBoundaryWeek_SyntheticOk26_PerDayConfig_Norm3640_Overtime50_360). Its premise,
    // a Monday-Sunday week that crosses the OK24 -> OK26 boundary is judged day by day under two configs and pays
    // OVERTIME_50 on the excess, is gone: the engine judges the calendar month, and no overtime line exists. A month lies
    // inside one OK version, so the OK boundary is two chained months (r3.1 S1-3: March and April 2026); that is true for OK
    // versions only: a dated configuration or a local profile can change weekly hours mid-month, and the guarantee the fact
    // also carried, each day reads its own piece's configuration, is pinned for flex by
    // MonthlyCoreTests.EachDayReadsItsOwnPiecesWeeklyHours_37Then35FromTheFifteenth and for the norm row by
    // NormCheckRuleTests.MonthNorm_WeeklyHoursChange_June2026_Is15800_EqualsFlexNorm. Not re-pinned here: the 158.40
    // norm-row figure it also asserted was a weekday sum; the row now reports the month norm (NormCheckRuleTests.MonthNorm_*).

    /// <summary>
    /// Opening-week fraction change (Q2 = A): 37 → 30 h effective Tuesday 1 September (stored fraction
    /// 0.811). The week 31 Aug – 6 Sep is worked at 8 h per weekday. Per day: Monday 7.40 / 8.00
    /// (fraction 1.0), Tuesday–Friday 6.00 / 6.49 (fraction 0.811: 37 × 0.811 ÷ 5 = 6.0014 → 6.00;
    /// 40 × 0.811 ÷ 5 = 6.488 → 6.49). Norm 7.40 + 4 × 6.00 = 31.40; 100% threshold 8.00 + 4 × 6.49 =
    /// 33.96; worked 40.00 → excess 8.60 → OVERTIME_50 2.56 (31.40→33.96) + OVERTIME_100 6.04
    /// (33.96→40.00), dated Sunday 6 September. September's own norm: 22 × 6.00 = 132.00. RED by MU-07
    /// (one fraction per week: the Sunday's 0.811 gives 30.00 / 32.45 and 2.45 / 7.55).
    ///
    /// <para>
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20, S1-3). Kind F (master returns OVERTIME_50 2.56 and OVERTIME_100 6.04
    /// dated 6 September). By hand: Monday 31 August is a context day, so September's norm is 22 weekdays x 6.00 =
    /// 132.00 (each day at fraction 0.811: 7.40 x 0.811 = 6.0014, 6.00); worked 4 x 8.00 (1-4 September) + 18 x 6.00
    /// = 140.00; delta +8.00; no line. Renamed from ..._Norm3140_Thr3396_HK256And604.
    /// </para>
    /// </summary>
    [Fact]
    public void Core_OpeningFractionChange_Tue1Sep_HK_NoOvertime_Norm13200_FlexPlus800()
    {
        var entries = WeekdayHours(Aug31, Sep30, 6.00m, (Aug31, Sep4, 8.00m));

        var result = Run(
            Sep1, Sep30, null,
            [Piece(Aug31, Aug31, 1.0m, Hk26), Piece(Sep1, Sep30, 0.811m, Hk26)],
            entries);

        AssertNoOvertimeLinesAndNoFlexPayout(result); // S150 TASK-15030-T: re-pinned (was OVERTIME_50 2.56 + OVERTIME_100 6.04 dated 6 September)
        Assert.Equal(132.00m, Val(result.Norm.NormHoursTotal));
        Assert.Equal(132.00m, result.Flex.NormHours);
        Assert.Equal(140.00m, result.Flex.WorkedHours);
        Assert.Equal(8.00m, result.Flex.Delta);
    }

    /// <summary>
    /// The AC twin of the fraction change: same week, same norm 31.40, excess 8.60, all MERARBEJDE at 1.0. RED by MU-07.
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20: no merarbejde line). Kind F (master returns MERARBEJDE 8.60 dated 6
    /// September). By hand: the same month as the HK fact, so no line and flex delta +8.00 for AC too. Renamed from
    /// ..._AC_Merarbejde860.
    /// </summary>
    [Fact]
    public void Core_OpeningFractionChange_Tue1Sep_AC_NoMerarbejde_FlexPlus800()
    {
        var entries = WeekdayHours(Aug31, Sep30, 6.00m, (Aug31, Sep4, 8.00m));

        var result = Run(
            Sep1, Sep30, null,
            [Piece(Aug31, Aug31, 1.0m, Ac26), Piece(Sep1, Sep30, 0.811m, Ac26)],
            entries);

        AssertNoOvertimeLinesAndNoFlexPayout(result); // S150 TASK-15030-T: re-pinned (was MERARBEJDE 8.60 dated 6 September)
        Assert.Equal(8.00m, result.Flex.Delta);
    }

    /// <summary>
    /// Q2 = A for a change in the MIDDLE of a settled week (refinement :491; no context day involved):
    /// 37 → 30 h effective Wednesday 16 September, the week 14–20 September worked at 8 h per weekday.
    /// Monday–Tuesday: norm 2 × 7.40 = 14.80, 100% threshold 2 × 8.00 = 16.00. Wednesday–Friday (fraction
    /// 0.811): norm 3 × 6.00 = 18.00, 100% threshold 3 × 6.49 = 19.47. Week: norm 32.80, 100% threshold
    /// 35.47, worked 40.00 → excess 7.20 → HK OVERTIME_50 2.67 (32.80→35.47) + OVERTIME_100 4.53
    /// (35.47→40.00); AC MERARBEJDE 7.20. All dated Sunday 20 September. The naive split — a full
    /// week's norm for each part — would pay nothing. RED by MU-07 (one fraction per week) and MU-01.
    ///
    /// <para>
    /// S150 TASK-15030-T: re-pinned (r3.1 REF:20, S1-3). Kind F (master returns HK OVERTIME_50 2.67 + OVERTIME_100 4.53
    /// and AC MERARBEJDE 7.20 dated 20 September). By hand: the norm is 11 weekdays at 7.40 (1-15 September) + 11 at
    /// 6.00 (16-30 September) = 81.40 + 66.00 = 147.40; worked 82.60 (1-15 September: 9 days at 7.40, 14 and 15 at
    /// 8.00) + 72.00 (16-18 at 8.00, 21-30 at 6.00) = 154.60; delta +7.20 for HK and AC alike (the 7.20 h of the
    /// week 14-20 September); no line. Renamed from ..._Norm3280_Thr3547_HK267And453_AC720.
    /// </para>
    /// </summary>
    [Fact]
    public void Core_MidWeekFractionChange_Wed16Sep_NoOvertime_FlexPlus720_HKAndAC()
    {
        // Every other week sits exactly at its own norm (7.40 per day before the change, 6.00 after).
        var entries = WeekdayHours(Aug31, Sep30, 7.40m, (Sep14, Sep18, 8.00m), (Sep21, Sep30, 6.00m));

        var hk = Run(
            Sep1, Sep30, null,
            [Piece(Aug31, Sep15, 1.0m, Hk26), Piece(Sep16, Sep30, 0.811m, Hk26)],
            entries);
        AssertNoOvertimeLinesAndNoFlexPayout(hk); // S150 TASK-15030-T: re-pinned (was OVERTIME_50 2.67 + OVERTIME_100 4.53 dated 20 September)
        Assert.Equal(147.40m, hk.Flex.NormHours);
        Assert.Equal(154.60m, hk.Flex.WorkedHours);
        Assert.Equal(7.20m, hk.Flex.Delta);

        var ac = Run(
            Sep1, Sep30, null,
            [Piece(Aug31, Sep15, 1.0m, Ac26), Piece(Sep16, Sep30, 0.811m, Ac26)],
            entries);
        AssertNoOvertimeLinesAndNoFlexPayout(ac); // S150 TASK-15030-T: re-pinned (was MERARBEJDE 7.20 dated 20 September)
        Assert.Equal(7.20m, ac.Flex.Delta);
    }

    // =============================================================================================
    // Window contract, norm modes (refinement :608-614, R6)
    // =============================================================================================

    /// <summary>
    /// R6: <c>NORMAL_HOURS</c> lines are one per entry dated INSIDE the month, and never for a context
    /// day. September full-time: <c>NormHoursTotal</c> 162.80; <c>ActualHoursTotal</c> equals the
    /// in-month entries only; one line per in-month entry (a day split in two entries gives two lines)
    /// and none for 31 August. RED by MU-08.
    /// </summary>
    [Fact]
    public void Core_WindowContract_NoNormalHoursForContextDays()
    {
        var entries = WeekdayHours(Aug31, Sep30, 7.40m);
        // Split Tuesday 8 September into two 3.70 h entries: "one line per ENTRY", not per day.
        entries.RemoveAll(e => e.Date == Sep8);
        entries.Add(Entry(Sep8, 3.70m));
        entries.Add(Entry(Sep8, 3.70m));

        var result = Run(Sep1, Sep30, null, [Piece(Aug31, Sep30, 1.0m, Hk26)], entries);

        Assert.Equal(162.80m, Val(result.Norm.NormHoursTotal));
        Assert.Equal(162.80m, Val(result.Norm.ActualHoursTotal));

        var inMonth = entries.Where(e => e.Date >= Sep1 && e.Date <= Sep30).ToList();
        Assert.Equal(23, inMonth.Count); // 22 weekdays, one of them as two entries

        Assert.All(result.Norm.LineItems, l =>
        {
            Assert.Equal("NORMAL_HOURS", l.TimeType);
            Assert.Equal(1.0m, l.Rate);
        });
        Assert.DoesNotContain(result.Norm.LineItems, l => l.Date == Aug31);
        Assert.Equal(
            inMonth.Select(e => (e.Date, e.Hours)).OrderBy(x => x.Date).ThenBy(x => x.Hours).ToList(),
            result.Norm.LineItems.Select(l => (l.Date, l.Hours)).OrderBy(x => x.Date).ThenBy(x => x.Hours).ToList());
    }

    // S150 TASK-15073-T: retired (Core_WeekWithNormPeriodChange_SundayModeGoverns, the norm-period governing-day fact). Its subject, a week whose
    // norm mode changes mid-week is governed by the mode in force on its Sunday and the result reports that
    // week's norm period, is gone: the norm row reads each day under its own piece's NormModel and reports no
    // norm period (ADR-043 D1). Its three total assertions (29.60 for 1-6 September, 162.80 for the month) are the
    // month norm of days without a holiday, pinned by Core_September2026_FullTimeHK_AtNorm_With31AugContext_NoOvertime_NormTotal16280_FlexZero
    // and NormCheckRuleTests.MonthNorm_Hk_October2026_NoHoliday_Is16280; the mid-week change of model is pinned by
    // NormCheckRuleTests.MonthNorm_EachDayUnderItsOwnPiecesModel_WeeklyThenAnnualFrom15April.
    // Assertions removed with it: the reported norm period of three legs (4, 1, 4).

    /// <summary>
    /// A piece that starts after <c>PeriodEnd</c> is read by no result. September 2026 ends on Wednesday 30
    /// September; a piece covering Thu 1 – Sun 4 Oct under annual activity (<c>NormModel</c>
    /// ANNUAL_ACTIVITY, the field the norm row's mode reads) would move the norm total and the lines if any
    /// of its days were evaluated. Called directly on the core with two resolved configs. The endpoint can be
    /// sent the same shape: it takes each piece's config as given and checks only its agreement code and OK
    /// version (<c>RuleRegistry.EvaluateTimeline</c>, <c>IsOwnConfig</c>). Leg 1 has
    /// <c>SettlementCutoff</c> null — with a cutoff at 30 Sep the cutoff check fires first and the pin would
    /// pass with or without the bound, i.e. it would be vacuous. Expected: the same result as the one-piece
    /// reference call (the month norm 162.80 = 22 × 7.40, the same actual hours, the same NORMAL_HOURS
    /// lines). Leg 2: a cutoff of 4 Oct is past <c>PeriodEnd</c> and must not widen evaluation. RED by
    /// 15073-T/L-6 (made at <c>Timeline.Create</c>, where the <c>PeriodEnd</c> handed to the timeline is replaced by
    /// the cutoff when the cutoff is later: the days 1-4 October read the second piece's annual model and the norm
    /// becomes 183.88493..., observed). <c>PieceIndexOn</c> has no <c>PeriodEnd</c> bound of its own: MU-41 (its
    /// <c>day &gt; _periodEnd → -1</c> guard removed) is the code since R-D99, because the day loop of
    /// <c>InPeriodDays</c> and <c>IsInPeriodAndEvaluated</c> already stop at <c>PeriodEnd</c>. L-6 widens the end
    /// field both of them read. Leg 1 (no cutoff) is RED by 15076/L-1, the day loop of <c>InPeriodDays</c> run four
    /// days past <c>PeriodEnd</c> (Expected 162,80, Actual 183,88493..., observed).
    /// S150 TASK-15073-T: re-pinned (the reported norm period and the week's governing piece are gone; the
    /// assertions on the norm period are removed, as is the norm-period setting from the second piece; the
    /// norm total, the actual hours and the lines are unchanged).
    /// </summary>
    [Fact]
    public void Core_PiecesBeyondPeriodEnd_DoNotGovern()
    {
        // Premise: the pin is vacuous unless the period end is a weekday (the pieces run on past it).
        Assert.Equal(DayOfWeek.Wednesday, Sep30.DayOfWeek);
        var entries = WeekdayHours(Aug31, Sep30, 7.40m);
        var october = With(Hk26, (nameof(AgreementRuleConfig.NormModel), NormModel.ANNUAL_ACTIVITY));

        // Reference: one piece, to the period end only.
        var reference = Run(Sep1, Sep30, null, [Piece(Aug31, Sep30, 1.0m, Hk26)], entries);
        Assert.Equal(162.80m, Val(reference.Norm.NormHoursTotal));
        Assert.NotEmpty(reference.Norm.LineItems.Where(l => l.TimeType == "NORMAL_HOURS"));

        var pieces = new[] { Piece(Aug31, Sep30, 1.0m, Hk26), Piece(Oct1, Oct4, 1.0m, october) };

        foreach (DateOnly? cutoff in new DateOnly?[] { null, Oct4 })
        {
            var result = Run(Sep1, Sep30, cutoff, pieces, entries);

            Assert.Equal("NORM_CHECK_37H", result.Norm.RuleId);
            Assert.Equal(162.80m, Val(result.Norm.NormHoursTotal));
            Assert.Equal(Val(reference.Norm.NormHoursTotal), Val(result.Norm.NormHoursTotal));
            Assert.Equal(Val(reference.Norm.ActualHoursTotal), Val(result.Norm.ActualHoursTotal));
            Assert.Equal(
                reference.Norm.LineItems.Where(l => l.TimeType == "NORMAL_HOURS")
                    .Select(l => (l.Date, l.Hours, l.Rate)).OrderBy(l => l.Date).ToList(),
                result.Norm.LineItems.Where(l => l.TimeType == "NORMAL_HOURS")
                    .Select(l => (l.Date, l.Hours, l.Rate)).OrderBy(l => l.Date).ToList());
            AssertNoOvertimeLinesAndNoFlexPayout(result);
        }
    }

    /// <summary>
    /// <b>Kind R</b> (a regression pin: the code already leaves the entry out). An entry dated after
    /// <c>PeriodEnd</c> does not count in the month's worked hours, even when a piece covers its day. September
    /// 2026, full-time HK, one piece from Monday 31 August to Sunday 4 October, no cutoff; 7.40 h every weekday
    /// from 31 August to 30 September, as the September facts seed them, plus 7.40 h on Thursday 1 October. By
    /// hand: September has 22 working days and no holiday, and 31 August is before the period, so
    /// <c>ActualHoursTotal</c> = 22 × 7.40 = <b>162.80</b> over 22 <c>NORMAL_HOURS</c> lines, the same as the run
    /// without the October entry, and no line is dated in October.
    /// <para><b>Red conditions:</b> 15076/L-2, probe P1 of TASK-15076's report: <c>day &lt;= _periodEnd</c>
    /// removed from <c>IsInPeriodAndEvaluated</c>, turns the second <c>ActualHoursTotal</c> assertion red (Expected
    /// 162,80, Actual 170,20, observed; the only Unit fact it turns red). <c>PieceIndexOn</c> has no
    /// <c>PeriodEnd</c> bound, so that test is the only one an entry meets. No absence leg: flex reads absences
    /// only for the days <c>InPeriodDays</c> walks, so L-2 changes no figure through an absence dated after
    /// <c>PeriodEnd</c>.</para>
    /// </summary>
    [Fact]
    public void Core_EntryAfterPeriodEnd_InACoveringPiece_IsNotCounted()
    {
        // Premise: 1 October 2026 is a weekday inside the piece and after the period.
        Assert.Equal(DayOfWeek.Thursday, Oct1.DayOfWeek);
        var pieces = new[] { Piece(Aug31, Oct4, 1.0m, Hk26) };
        var september = WeekdayHours(Aug31, Sep30, 7.40m);
        var withOctober = september.Append(Entry(Oct1, 7.40m)).ToList();

        var reference = Run(Sep1, Sep30, null, pieces, september);
        var result = Run(Sep1, Sep30, null, pieces, withOctober);

        static List<(DateOnly Date, decimal Hours, decimal Rate)> NormalHours(TimelineCoreResult r) =>
            r.Norm.LineItems.Where(l => l.TimeType == "NORMAL_HOURS")
                .Select(l => (l.Date, l.Hours, l.Rate)).OrderBy(l => l.Date).ToList();

        Assert.Equal(162.80m, Val(reference.Norm.ActualHoursTotal));
        Assert.Equal(22, NormalHours(reference).Count);

        Assert.Equal(162.80m, Val(result.Norm.ActualHoursTotal));
        Assert.Equal(NormalHours(reference), NormalHours(result));
        Assert.DoesNotContain(result.Norm.LineItems, l => l.Date >= Oct1 && l.Date <= Oct31);
    }

    /// <summary>
    /// Annual mode (AC_RESEARCH, <c>ANNUAL_ACTIVITY</c>) keeps its days ÷ 365 total, PER PIECE and
    /// summed: <c>AnnualNormHours</c> 1924 × fraction × days ÷ 365. One piece, September (30 days):
    /// 1924 × 30 ÷ 365 = 158.136986…; two pieces, 15 days at 1.0 and 15 days at 0.5:
    /// 1924 × 15 ÷ 365 + 1924 × 0.5 × 15 ÷ 365 = 118.602739… (compared to 6 decimals — the spec does not
    /// fix the division order). Overtime answers with no lines for every agreement (ADR-043 D2), so
    /// none is paid whatever the entries. RED by MU-10: annual mode through weekday norms gives 162.80 and
    /// 122.10 instead.
    /// S150 TASK-15073-T: re-pinned (the assertions that the result reports no norm period are removed: the
    /// engine reports none; the norm totals are unchanged).
    /// </summary>
    [Fact]
    public void Core_AnnualActivity_DaysOver365PerPiece()
    {
        // One piece.
        var one = Run(
            Sep1, Sep30, null,
            [Piece(Sep1, Sep30, 1.0m, AcResearch26)],
            WeekdayHours(Sep1, Sep30, 7.40m));
        Assert.Equal(158.136986m, Math.Round(Val(one.Norm.NormHoursTotal), 6));
        Assert.Equal(162.80m, Val(one.Norm.ActualHoursTotal));
        AssertNoOvertimeLinesAndNoFlexPayout(one);

        // Two pieces with different fractions: the per-piece sum, not one fraction for the month.
        var entries = WeekdayHours(Sep1, Sep15, 7.40m);
        entries.AddRange(WeekdayHours(Sep16, Sep30, 3.70m));
        var two = Run(
            Sep1, Sep30, null,
            [Piece(Sep1, Sep15, 1.0m, AcResearch26), Piece(Sep16, Sep30, 0.5m, AcResearch26)],
            entries);
        Assert.Equal(118.602740m, Math.Round(Val(two.Norm.NormHoursTotal), 6));
        Assert.Equal(122.10m, Val(two.Norm.ActualHoursTotal)); // 11 × 7.40 + 11 × 3.70
        AssertNoOvertimeLinesAndNoFlexPayout(two);
    }

    // =============================================================================================
    // Flex (refinement :615-620, R9)
    // =============================================================================================

    /// <summary>
    /// Flex is settled ONCE for the month, not clamped week by week. HK, no local plus cap, opening balance 95;
    /// the week 7–11 September is +10.00 h over norm (5 × 9.40), the week 21–25 September is −8.00 h
    /// (5 × 5.80). Settled once: 95 + 10 − 8 = 97, no payout. Clamped per week at the old central 100 it would
    /// be 95 + 10 → capped at 100 (5 paid out) → 100 − 8 = 92. RED by MU-11.
    /// S150 TASK-15031-T: unchanged value 97.00 (kind R); the cap it names is no longer read (ADR-043 D6), so
    /// the premise is "no cap configured". Identity: 95 + 2 − 0 − 0 + 0 = 97.
    /// </summary>
    [Fact]
    public void Core_Flex_95Plus10Minus8_ClosesAt97_NoPayout()
    {
        var entries = WeekdayHours(Sep1, Sep30, 7.40m, (Sep7, Sep11, 9.40m), (Sep21, Sep25, 5.80m));

        var result = Run(Sep1, Sep30, null, [Piece(Sep1, Sep30, 1.0m, Hk26)], entries, previousFlexBalance: 95m);

        Assert.Equal(95m, result.Flex.PreviousBalance);
        Assert.Equal(2.00m, result.Flex.Delta);
        Assert.Equal(97.00m, result.Flex.NewBalance);
        Assert.Equal(0m, result.Flex.ExcessForPayout);
        Assert.Empty(result.FlexPayouts); // S150 TASK-15031-T: re-pinned (FlexPayout became the list FlexPayouts; none is paid)
    }

    /// <summary>
    /// The plus cap in force ON THE SETTLEMENT DAY (the cap test's own day, the last covered day of the period,
    /// 30 September) applies. S150 TASK-15031-T: re-pinned from the retired central cap to <c>FlexPlusCapHours</c> (r3.1
    /// S1-7, ADR-043 D6, RQ-j: the central cap is not read; above the plus cap the hours are forfeited, paid only
    /// under <c>PAY_1_1</c>). Kind F (master returned 110.00 where it expected 100.00). Opening 110, worked exactly
    /// at norm (delta 0). Leg 1: plus cap 120 for 31 Aug - 15 Sep and 100 from 16 Sep, action null: the cap test
    /// reads 100, removes 110 - 100 = 10.00, state <c>FORFEITED</c>, closing 100.00, no line. Leg 2 (the reverse
    /// caps): 100 until 15 Sep and 120 from 16 Sep: cap 120, <c>WITHIN_CAP</c>, closing 110.00, removed 0. Leg 3: as
    /// leg 1 with the action <c>PAY_1_1</c> on the last piece: <c>PAID_1_1</c>, one <c>FLEX_PAYOUT</c> line of
    /// 10.00 h, rate 1.0, dated 30 September, closing 100.00. Identity, leg 1: 110 + 0 - 10 - 0 + 0 = 100; leg 2:
    /// 110; leg 3: 100. RED by MU-12 (cap taken from the first covered day: legs 1 and 3 close 110, leg 2 closes 100).
    /// </summary>
    [Fact]
    public void Core_Flex_CapInForceOnSettlementDay()
    {
        var cap120 = With(Hk26, ("FlexPlusCapHours", (decimal?)120.0m));
        var cap100 = With(Hk26, ("FlexPlusCapHours", (decimal?)100.0m));
        var cap100Pays = With(Hk26, ("FlexPlusCapHours", (decimal?)100.0m), ("FlexAboveCapAction", "PAY_1_1"));
        var entries = WeekdayHours(Aug31, Sep30, 7.40m);

        var leg1 = Run(
            Sep1, Sep30, null,
            [Piece(Aug31, Sep15, 1.0m, cap120), Piece(Sep16, Sep30, 1.0m, cap100)],
            entries, previousFlexBalance: 110m);
        Assert.Equal(0m, leg1.Flex.Delta);
        Assert.Equal(100.00m, leg1.Flex.NewBalance);
        Assert.Equal(10.00m, leg1.Flex.CapRemovedHours);
        Assert.Equal("FORFEITED", leg1.Flex.CapState);
        Assert.Equal(0m, leg1.Flex.ExcessForPayout);
        Assert.Empty(leg1.FlexPayouts);

        var leg2 = Run(
            Sep1, Sep30, null,
            [Piece(Aug31, Sep15, 1.0m, cap100), Piece(Sep16, Sep30, 1.0m, cap120)],
            entries, previousFlexBalance: 110m);
        Assert.Equal(110.00m, leg2.Flex.NewBalance);
        Assert.Equal(0m, leg2.Flex.CapRemovedHours);
        Assert.Equal("WITHIN_CAP", leg2.Flex.CapState);
        Assert.Empty(leg2.FlexPayouts);

        var leg3 = Run(
            Sep1, Sep30, null,
            [Piece(Aug31, Sep15, 1.0m, cap120), Piece(Sep16, Sep30, 1.0m, cap100Pays)],
            entries, previousFlexBalance: 110m);
        Assert.Equal(100.00m, leg3.Flex.NewBalance);
        Assert.Equal("PAID_1_1", leg3.Flex.CapState);
        Assert.Equal(10.00m, leg3.Flex.ExcessForPayout);
        var line = Assert.Single(leg3.FlexPayouts);
        Assert.Equal("FLEX_PAYOUT", line.TimeType);
        Assert.Equal(10.00m, line.Hours);
        Assert.Equal(1.0m, line.Rate);
        Assert.Equal(Sep30, line.Date);
    }

    /// <summary>
    /// A 0.811 employee (30 h/week) books absences carrying <b>0 hours</b> — the ONLY branch where the
    /// default credit applies (an absence with hours uses its own; brief contradiction 12: R24 makes a
    /// 0-hour Skema absence unreachable, so this is a unit-level fact). The default is
    /// <c>DayNorm.ForWeekday(37.0, fraction)</c> = 6.00 (R35), not 7.4 × 0.811 = 6.0014. Wed 9 September
    /// VACATION 0 h credits 6.00; Thu 10 September LEAVE_WITHOUT_PAY 0 h reduces the norm by 6.00;
    /// Fri 11 September VACATION 4.00 h credits exactly its own 4.00. Credits 10.00; effective norm
    /// 22 × 6.00 − 6.00 = 126.00; worked 19 × 6.00 = 114.00; delta 114 + 10 − 126 = −2.00. RED by MU-13.
    /// </summary>
    [Fact]
    public void Core_Flex_Fraction0811_ZeroHourVacationCredits600_UnpaidReduces600()
    {
        var entries = WeekdayHours(Sep1, Sep30, 6.00m)
            .Where(e => e.Date != Sep9 && e.Date != Sep10 && e.Date != Sep11)
            .ToList();
        var absences = new List<AbsenceEntry>
        {
            Absence(Sep9, AbsenceTypes.Vacation, 0m),
            Absence(Sep10, AbsenceTypes.LeaveWithoutPay, 0m),
            Absence(Sep11, AbsenceTypes.Vacation, 4.00m),
        };

        var result = Run(Sep1, Sep30, null, [Piece(Sep1, Sep30, 0.811m, Hk26)], entries, absences);

        Assert.Equal(10.00m, result.Flex.AbsenceNormCredits);   // 6.00 (default) + 4.00 (own hours)
        Assert.Equal(126.00m, result.Flex.NormHours);           // 132.00 − 6.00
        Assert.Equal(114.00m, result.Flex.WorkedHours);
        Assert.Equal(-2.00m, result.Flex.Delta);
        Assert.Equal(-2.00m, result.Flex.NewBalance);
        Assert.Empty(result.FlexPayouts); // S150 TASK-15031-T: re-pinned (FlexPayout became the list FlexPayouts; none is paid)
    }

    /// <summary>
    /// Refinement :616 — "the per-day default credit uses THAT day's fraction" (R35, precision rule :548).
    /// A part-timer drops from 37 to 30 h (fraction 0.811) effective Wednesday 16 September and books a
    /// 0-hour VACATION on each side of the change, both inside the one week that straddles it (Mon 14 –
    /// Sun 20 Sep). 0 hours is the only branch where the default credit applies (brief contradiction 12).
    /// Mon 14 Sep is on the old contract: credit 7.4 × 1.0 = 7.40. Thu 17 Sep is on the new one:
    /// 7.4 × 0.811 = 6.0014 → 6.00 (rounded per day). Credits 13.40. September has 11 weekdays in each
    /// piece (1–15 Sep: 4 + 5 + 2; 16–30 Sep: 3 + 5 + 3): norm 11 × 7.40 + 11 × 6.00 = 147.40 (no unpaid
    /// absence, so the norm is not reduced); worked 10 × 7.40 + 10 × 6.00 = 134.00 (the two absence days
    /// carry no entry); delta 134.00 + 13.40 − 147.40 = 0. The straddle week is worked 19.40 against a
    /// norm of 32.80, so no overtime arises anywhere. RED by MU-42 (the default credit takes its fraction
    /// from the piece in force on the settlement day instead of the absence day's piece): credits 12.00
    /// (0.811 for both), delta −1.40. A first-piece regression gives 14.80 (1.0 for both), delta +1.40.
    /// Because both days share one week, a week-level regression (the credit at the fraction of the
    /// piece governing the week, i.e. the Sunday's) also gives 12.00, and one at the Monday's gives
    /// 14.80 (Step 5a cycle 2 of 14506, NOTE). The existing single-fraction fact cannot tell any of
    /// these apart.
    /// </summary>
    [Fact]
    public void Core_Flex_MidMonthFractionChange_ZeroHourCredits_UseEachDaysFraction_1340()
    {
        // Weekday premises: the absences and the change are on weekdays, so none is skipped as zero-norm,
        // and both absences fall in the straddle week Mon 14 – Sun 20 Sep.
        var sep17 = new DateOnly(2026, 9, 17);
        Assert.Equal(DayOfWeek.Monday, Sep14.DayOfWeek);
        Assert.Equal(DayOfWeek.Tuesday, Sep15.DayOfWeek);
        Assert.Equal(DayOfWeek.Wednesday, Sep16.DayOfWeek);
        Assert.Equal(DayOfWeek.Thursday, sep17.DayOfWeek);

        var entries = WeekdayHours(Sep1, Sep15, 7.40m)
            .Concat(WeekdayHours(Sep16, Sep30, 6.00m))
            .Where(e => e.Date != Sep14 && e.Date != sep17)
            .ToList();
        var absences = new List<AbsenceEntry>
        {
            Absence(Sep14, AbsenceTypes.Vacation, 0m),
            Absence(sep17, AbsenceTypes.Vacation, 0m),
        };

        var result = Run(
            Sep1, Sep30, null,
            [Piece(Sep1, Sep15, 1.0m, Hk26), Piece(Sep16, Sep30, 0.811m, Hk26)],
            entries, absences);

        Assert.Empty(result.Overtime.LineItems);   // the docstring's "no overtime arises", made executable
        Assert.Equal(13.40m, result.Flex.AbsenceNormCredits);   // 7.40 (old day) + 6.00 (new day)
        Assert.Equal(147.40m, result.Flex.NormHours);
        Assert.Equal(134.00m, result.Flex.WorkedHours);
        Assert.Equal(0m, result.Flex.Delta);
        Assert.Equal(0m, result.Flex.NewBalance);
        Assert.Empty(result.FlexPayouts); // S150 TASK-15031-T: re-pinned (FlexPayout became the list FlexPayouts; none is paid)
    }

    private static AbsenceEntry Absence(DateOnly day, string type, decimal hours) => new()
    {
        EmployeeId = Emp,
        Date = day,
        AbsenceType = type,
        Hours = hours,
        AgreementCode = "HK",
        OkVersion = "OK26",
    };
}
