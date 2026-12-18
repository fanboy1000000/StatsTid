using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Models;
using StatsTid.Tests.Shared;

namespace StatsTid.Tests.Unit;

/// <summary>
/// The norm-check row (<c>NORM_CHECK_37H</c>, its <c>NORM_CHECK_WEEKLY</c> alias and <c>NORM_CHECK_ANNUAL</c>).
///
/// <para>
/// <b>Plain language.</b> The row reports the calendar month's norm, the same figure flex settles on
/// (ADR-043 D1): 7.40 h for each working day (37 h a week at full time, part-timers pro rata), with the
/// public holidays that fall on a weekday (søgnehelligdage) left out. April 2026 has 22 weekdays, of
/// which Thursday 2 (Skærtorsdag), Friday 3 (Langfredag) and Monday 6 (2. påskedag) April are holidays, so
/// a full-timer's norm is 19 x 7.40 = 140.60 h. Before S150 the row summed every weekday, holidays
/// included (22 x 7.40 = 162.80 h), while flex used 140.60 h, so one payslip carried two norms for the
/// same month. The <c>MonthNorm_*</c> facts pin the figure from the spec; the older facts below judge
/// one Monday-Sunday week, whose norm is the month norm of the same days.
/// </para>
///
/// <para>
/// <b>Red conditions</b> (docs/AGENTS.md § "RED evidence"). Each <c>MonthNorm_*</c> fact names its kind:
/// F fails on the code before TASK-15073 (the figures quoted in its docstring); N names a member that
/// TASK-15073 created and is proved red by a named mutation at the wave gate, never by reverting; R keeps
/// a behaviour that held before. M-35 (the plan's: the row reports the weekly norm, the sum
/// of every weekday, holidays included) turns six <c>MonthNorm_*</c> facts red (full time, part time, the alias,
/// each day under its own piece's model, parity with the flex days, the piece before the period), with the
/// older week facts below; 15073-T/L-1 (a day reads the
/// first piece's norm model, not its own) turns <c>MonthNorm_EachDayUnderItsOwnPiecesModel_*</c> red only;
/// 15073-T/L-2 (the weekly alias keeps the weekday sum) turns <c>MonthNorm_WeeklyAlias_*</c> red (and the
/// three holiday-week facts, which run in the forced weekly mode); 15073-T/L-3 (the legacy dispatch passes
/// no forced mode) turns <c>MonthNorm_AnnualActivity_*</c> red, with the two forced-mode facts of
/// <c>LegacyDispatchOnCoreTests</c>.
/// </para>
/// </summary>
public class NormCheckRuleTests
{
    private static EmploymentProfile CreateProfile(
        decimal partTimeFraction = 1.0m) => new()
    {
        EmployeeId = "EMP001",
        AgreementCode = "AC",
        OkVersion = "OK24",
        EmploymentCategory = "Standard",
        PartTimeFraction = partTimeFraction
    };

    private static TimeEntry CreateEntry(DateOnly date, decimal hours) => new()
    {
        EmployeeId = "EMP001",
        Date = date,
        Hours = hours,
        AgreementCode = "AC",
        OkVersion = "OK24"
    };

    private static AgreementRuleConfig CreateConfigWithNormWeeks(int normPeriodWeeks) =>
        new()
        {
            AgreementCode = "HK",
            OkVersion = "OK24",
            WeeklyNormHours = 37.0m,
            HasOvertime = true,
            HasMerarbejde = false,
            EveningSupplementEnabled = true,
            NightSupplementEnabled = true,
            WeekendSupplementEnabled = true,
            HolidaySupplementEnabled = true,
            NormPeriodWeeks = normPeriodWeeks,
        };

    // A norm check is the Norm result of the monthly core, run as a legacy call: a one-piece timeline
    // [periodStart, periodEnd] at the profile's fraction and the given (possibly synthetic) config. The
    // norm total is the SUM of the month norm of the covered days (ADR-043 D1: a working day =
    // round(weekly x fraction / 5, 2); a weekend day or a weekday søgnehelligdag = 0), the figure flex
    // settles on. A null forced mode dispatches on the config's NormModel, as NORM_CHECK_37H does.
    // S150 TASK-15031-T: re-pinned (the helper sent the period end as the settlement cutoff, which now means "this person left on this day" and closes the balance in a LEAVER exit; this is a stayer's fact, so it sends none).
    private static CalculationResult EvaluateNorm(
        EmploymentProfile profile,
        IReadOnlyList<TimeEntry> entries,
        DateOnly periodStart,
        DateOnly periodEnd,
        AgreementRuleConfig config,
        TimelineNormMode? forcedMode = null) =>
        MonthlyTimelineCore.Evaluate(new TimelineCoreInput(
            profile.EmployeeId,
            periodStart,
            periodEnd,
            null,
            [new ResolvedPiece(periodStart, periodEnd, profile.PartTimeFraction, config)],
            entries,
            [],
            0m,
            forcedMode)).Norm;

    // The month norm forced on every day (the NORM_CHECK_WEEKLY mode, R34), on a synthetic 37.0 h config.
    // S150 TASK-15073-T: re-pinned (renamed from EvaluateOneWeekNorm: the row reports no norm period now).
    private static CalculationResult EvaluateForcedMonthNorm(
        EmploymentProfile profile,
        IReadOnlyList<TimeEntry> entries,
        DateOnly periodStart,
        DateOnly periodEnd) =>
        EvaluateNorm(profile, entries, periodStart, periodEnd, CreateConfigWithNormWeeks(1), TimelineNormMode.Weekly);

    /// <summary>
    /// A full-time HK week, Monday 1 - Sunday 7 April 2024. Monday 1 April 2024 is 2. påskedag (Easter
    /// Sunday was 31 March), a søgnehelligdag, so it carries no norm: the week's norm is 4 x 7.40 = 29.60.
    /// The five entries of 7.40 h (the Monday one on the holiday) total 37.00, so the deviation is
    /// 37.00 - 29.60 = +7.40 and the norm is fulfilled.
    ///
    /// <para>
    /// S150 TASK-15073-T: re-pinned. Kind F (before TASK-15073 the row summed every weekday: norm 37.00,
    /// deviation 0.00). Spec: ADR-043 D1, r3.1 REF:210 (the row reports the month norm, holidays out).
    /// Red conditions: the row sums the holiday as a working day (M-35).
    /// </para>
    /// </summary>
    [Fact]
    public void FullWeek_37Hours_NormFulfilled()
    {
        var profile = CreateProfile();
        var monday = new DateOnly(2024, 4, 1);
        var entries = new List<TimeEntry>
        {
            CreateEntry(monday, 7.4m),
            CreateEntry(monday.AddDays(1), 7.4m),
            CreateEntry(monday.AddDays(2), 7.4m),
            CreateEntry(monday.AddDays(3), 7.4m),
            CreateEntry(monday.AddDays(4), 7.4m),
        };

        var result = EvaluateForcedMonthNorm(profile, entries, monday, monday.AddDays(6));

        Assert.True(result.NormFulfilled);
        Assert.Equal(37.0m, result.ActualHoursTotal);
        Assert.Equal(29.60m, result.NormHoursTotal);   // 4 x 7.40: Monday 1 April 2024 is 2. påskedag
        Assert.Equal(7.40m, result.Deviation);         // 37.00 - 29.60
    }

    /// <summary>
    /// The same week with three entries of 7.40 h (22.20 h): below the week's norm of 29.60 (the Monday is
    /// 2. påskedag), so the deviation is 22.20 - 29.60 = -7.40 and the norm is not fulfilled.
    ///
    /// <para>
    /// S150 TASK-15073-T: re-pinned. Kind F (before TASK-15073 the deviation was 22.20 - 37.00 = -14.80).
    /// Red conditions: the row sums the holiday as a working day (M-35).
    /// </para>
    /// </summary>
    [Fact]
    public void PartialWeek_BelowNorm_NotFulfilled()
    {
        var profile = CreateProfile();
        var monday = new DateOnly(2024, 4, 1);
        var entries = new List<TimeEntry>
        {
            CreateEntry(monday, 7.4m),
            CreateEntry(monday.AddDays(1), 7.4m),
            CreateEntry(monday.AddDays(2), 7.4m),
        };

        var result = EvaluateForcedMonthNorm(profile, entries, monday, monday.AddDays(6));

        Assert.False(result.NormFulfilled);
        Assert.Equal(22.2m, result.ActualHoursTotal);
        Assert.Equal(-7.40m, result.Deviation);        // 22.20 - 29.60
    }

    /// <summary>
    /// A 50 % part-timer, the same week: a working day carries round(37 x 0.5 / 5, 2) = 3.70 h, so the
    /// week's norm is 4 x 3.70 = 14.80 (the Monday is 2. påskedag). Five entries of 3.70 h total 18.50, so
    /// the norm is fulfilled.
    ///
    /// <para>
    /// S150 TASK-15073-T: re-pinned. Kind F (before TASK-15073 the norm was 18.50). Red conditions: the
    /// row sums the holiday as a working day (M-35).
    /// </para>
    /// </summary>
    [Fact]
    public void PartTime_50Percent_ReducedNorm()
    {
        var profile = CreateProfile(partTimeFraction: 0.5m);
        var monday = new DateOnly(2024, 4, 1);
        var entries = new List<TimeEntry>
        {
            CreateEntry(monday, 3.7m),
            CreateEntry(monday.AddDays(1), 3.7m),
            CreateEntry(monday.AddDays(2), 3.7m),
            CreateEntry(monday.AddDays(3), 3.7m),
            CreateEntry(monday.AddDays(4), 3.7m),
        };

        var result = EvaluateForcedMonthNorm(profile, entries, monday, monday.AddDays(6));

        Assert.True(result.NormFulfilled);
        Assert.Equal(18.5m, result.ActualHoursTotal);
        Assert.Equal(14.80m, result.NormHoursTotal);   // 4 x 3.70
    }

    [Fact]
    public void Evaluate_ReturnsLineItems_ForEachEntry()
    {
        var profile = CreateProfile();
        var monday = new DateOnly(2024, 4, 1);
        var entries = new List<TimeEntry>
        {
            CreateEntry(monday, 7.4m),
            CreateEntry(monday.AddDays(1), 7.4m),
        };

        var result = EvaluateForcedMonthNorm(profile, entries, monday, monday.AddDays(6));

        Assert.True(result.Success);
        Assert.Equal(2, result.LineItems.Count);
        Assert.All(result.LineItems, li => Assert.Equal("NORMAL_HOURS", li.TimeType));
    }

    [Fact]
    public void EntriesOutsidePeriod_AreExcluded()
    {
        var profile = CreateProfile();
        var monday = new DateOnly(2024, 4, 1);
        var entries = new List<TimeEntry>
        {
            CreateEntry(monday, 7.4m),
            CreateEntry(monday.AddDays(-7), 7.4m), // Previous week
        };

        var result = EvaluateForcedMonthNorm(profile, entries, monday, monday.AddDays(6));

        Assert.Equal(7.4m, result.ActualHoursTotal);
    }

    /// <summary>
    /// The row's metadata is all present: norm, actual, deviation and fulfilled. One week, Monday 1 - Sunday
    /// 7 April 2024, five entries of 8.00 h (40.00 h): norm 4 x 7.40 = 29.60 (Monday is 2. påskedag),
    /// deviation 40.00 - 29.60 = +10.40, fulfilled.
    ///
    /// <para>
    /// S150 TASK-15073-T: re-pinned. Kind F (before TASK-15073 the norm was 37.00 and the deviation +3.00).
    /// The assertions on the reported norm period are removed: the engine reports no norm period (the
    /// member goes with TASK-15070). Red conditions: the row sums the holiday as a working day (M-35).
    /// </para>
    /// </summary>
    [Fact]
    public void Evaluate_ResultIncludesAllNormMetadata()
    {
        var profile = CreateProfile();
        var config = CreateConfigWithNormWeeks(1);
        var monday = new DateOnly(2024, 4, 1);

        var entries = new List<TimeEntry>
        {
            CreateEntry(monday, 8.0m),
            CreateEntry(monday.AddDays(1), 8.0m),
            CreateEntry(monday.AddDays(2), 8.0m),
            CreateEntry(monday.AddDays(3), 8.0m),
            CreateEntry(monday.AddDays(4), 8.0m),
        };

        var result = EvaluateNorm(profile, entries, monday, monday.AddDays(6), config);

        Assert.True(result.Success);
        Assert.NotNull(result.NormHoursTotal);
        Assert.Equal(29.60m, result.NormHoursTotal);
        Assert.NotNull(result.ActualHoursTotal);
        Assert.Equal(40.0m, result.ActualHoursTotal);
        Assert.NotNull(result.Deviation);
        Assert.Equal(10.40m, result.Deviation);
        Assert.NotNull(result.NormFulfilled);
        Assert.True(result.NormFulfilled);
    }

    // S150 TASK-15073-T: retired (the five facts of the multi-week norm period: four weeks full time = 148.00, four
    // weeks at 80 % = 118.40, an invalid period falling back to one week, the configuration passed through, and a
    // four-week below-norm deviation of -8.00). Their subject, a multi-week norm period read from the configuration and reported on the result, is
    // gone: the row reports the calendar month's norm and no norm period (ADR-043 D1). What they also
    // showed, a part-timer's pro-rata norm and a below-norm deviation, is pinned by PartTime_50Percent_ReducedNorm,
    // MonthNorm_Hk_April2026_PartTimeHalf_Is7030 and PartialWeek_BelowNorm_NotFulfilled.

    // =============================================================================================
    // The month norm (AC-3.2, ADR-043 D1): April 2026 = 19 working days, holidays out
    // =============================================================================================

    // April 2026 runs Wednesday 1 to Thursday 30 April: 22 weekdays, of which Thursday 2 (Skærtorsdag),
    // Friday 3 (Langfredag) and Monday 6 (2. påskedag) April are søgnehelligdage, so 19 working days.
    // October 2026 runs Thursday 1 to Saturday 31 October: 22 weekdays, no holiday.
    private static readonly DateOnly Apr1 = new(2026, 4, 1);
    private static readonly DateOnly Apr14 = new(2026, 4, 14);
    private static readonly DateOnly Apr15 = new(2026, 4, 15);
    private static readonly DateOnly Apr30 = new(2026, 4, 30);
    private static readonly DateOnly Oct1 = new(2026, 10, 1);
    private static readonly DateOnly Oct31 = new(2026, 10, 31);
    private static readonly DateOnly[] AprilHolidays = [new(2026, 4, 2), new(2026, 4, 3), new(2026, 4, 6)];

    private static EmploymentProfile Profile(string agreement, decimal fraction = 1.0m) => new()
    {
        EmployeeId = "EMP-MONTH-NORM",
        AgreementCode = agreement,
        OkVersion = "OK26",
        EmploymentCategory = "Standard",
        PartTimeFraction = fraction,
    };

    /// <summary>One entry of <paramref name="hours"/> per working day in [from, to]: weekdays that are not søgnehelligdage.</summary>
    private static List<TimeEntry> WorkingDayEntries(DateOnly from, DateOnly to, decimal hours, params DateOnly[] holidays)
    {
        var entries = new List<TimeEntry>();
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || holidays.Contains(day))
                continue;
            entries.Add(new TimeEntry
            {
                EmployeeId = "EMP-MONTH-NORM",
                Date = day,
                Hours = hours,
                AgreementCode = "HK",
                OkVersion = "OK26",
            });
        }
        return entries;
    }

    private static CalculationResult Registry(string ruleId, EmploymentProfile profile, IReadOnlyList<TimeEntry> entries, DateOnly from, DateOnly to) =>
        new RuleRegistry().Evaluate(ruleId, profile, entries, from, to, EngineConfigRequests.ConfigFor(profile));

    /// <summary>
    /// AC-3.2, the carry's proof: HK, 37 h, full time, April 2026, 7.40 h on each of the 19 working days.
    /// Norm 19 x 7.40 = <b>140.60</b>, actual 140.60, deviation 0.00, fulfilled. Through <c>NORM_CHECK_37H</c>
    /// and on the core. Premise: 22 weekdays less the three holidays is 19 (asserted from the entries).
    ///
    /// <para>
    /// Kind F: before TASK-15073 the row summed the 22 weekdays, norm 162.80 and deviation -22.20, while flex
    /// settled on 140.60. Red conditions: the row reports the weekly norm (M-35).
    /// </para>
    /// </summary>
    [Fact]
    public void MonthNorm_Hk_April2026_FullTime_Is14060_HolidaysOut()
    {
        var profile = Profile("HK");
        var entries = WorkingDayEntries(Apr1, Apr30, 7.40m, AprilHolidays);
        Assert.Equal(19, entries.Count);

        var viaRegistry = Registry("NORM_CHECK_37H", profile, entries, Apr1, Apr30);
        var onCore = EvaluateNorm(profile, entries, Apr1, Apr30, EngineConfigRequests.ConfigFor(profile));

        foreach (var result in new[] { viaRegistry, onCore })
        {
            Assert.True(result.Success);
            Assert.Equal("NORM_CHECK_37H", result.RuleId);
            Assert.Equal(140.60m, result.NormHoursTotal);
            Assert.Equal(140.60m, result.ActualHoursTotal);
            Assert.Equal(0.00m, result.Deviation);
            Assert.True(result.NormFulfilled);
        }
    }

    /// <summary>
    /// The same month at fraction 0.5: a working day carries <c>DayNorm.ForWeekday(37, 0.5)</c> =
    /// round(37 x 0.5 / 5, 2) = 3.70, so the norm is 19 x 3.70 = <b>70.30</b>.
    ///
    /// <para>
    /// Kind F: before TASK-15073 the norm was 22 x 3.70 = 81.40. Red conditions: the row reports the weekly
    /// norm (M-35).
    /// </para>
    /// </summary>
    [Fact]
    public void MonthNorm_Hk_April2026_PartTimeHalf_Is7030()
    {
        var profile = Profile("HK", 0.5m);
        var entries = WorkingDayEntries(Apr1, Apr30, 3.70m, AprilHolidays);

        var result = Registry("NORM_CHECK_37H", profile, entries, Apr1, Apr30);

        Assert.Equal(70.30m, result.NormHoursTotal);
        Assert.Equal(70.30m, result.ActualHoursTotal);
        Assert.Equal(0.00m, result.Deviation);
        Assert.True(result.NormFulfilled);
    }

    /// <summary>
    /// The <c>NORM_CHECK_WEEKLY</c> alias reports the same month norm, 140.60, under its own rule id.
    ///
    /// <para>
    /// Kind F: before TASK-15073 it reported 162.80. Red conditions: the row reports the weekly norm
    /// (M-35); the alias keeps the weekday sum on its own (15073-T/L-2).
    /// </para>
    /// </summary>
    [Fact]
    public void MonthNorm_WeeklyAlias_April2026_Is14060()
    {
        var profile = Profile("HK");
        var entries = WorkingDayEntries(Apr1, Apr30, 7.40m, AprilHolidays);

        var result = Registry("NORM_CHECK_WEEKLY", profile, entries, Apr1, Apr30);

        Assert.Equal("NORM_CHECK_WEEKLY", result.RuleId);
        Assert.Equal(140.60m, result.NormHoursTotal);
        Assert.Equal(0.00m, result.Deviation);
    }

    /// <summary>
    /// A month with no weekday holiday: October 2026 has 22 weekdays and no holiday, so the norm is
    /// 22 x 7.40 = <b>162.80</b>.
    ///
    /// <para>Kind R: the same figure held before TASK-15073; the month norm and the weekday sum agree here.</para>
    /// </summary>
    [Fact]
    public void MonthNorm_Hk_October2026_NoHoliday_Is16280()
    {
        var profile = Profile("HK");
        var entries = WorkingDayEntries(Oct1, Oct31, 7.40m);
        Assert.Equal(22, entries.Count);

        var result = Registry("NORM_CHECK_37H", profile, entries, Oct1, Oct31);

        Assert.Equal(162.80m, result.NormHoursTotal);
        Assert.Equal(162.80m, result.ActualHoursTotal);
        Assert.Equal(0.00m, result.Deviation);
    }

    /// <summary>
    /// The annual-activity norm (RQ-d, REF:181): AC_RESEARCH, <c>NORM_CHECK_ANNUAL</c> and the legacy id on an
    /// annual config, over April 2026 (30 days): <c>AnnualNormHours x fraction x 30 / 365</c> = 1924 x 1.0 x
    /// 30 / 365 = 158.136986... (compared to six decimals: the spec does not fix the division order), with
    /// holidays NOT taken out. HK forced to the annual norm gives the same figure.
    ///
    /// <para>Kind R: the annual norm is unchanged by TASK-15073.</para>
    /// </summary>
    [Fact]
    public void MonthNorm_AnnualActivity_April2026_KeepsTheAnnualNorm_15813698()
    {
        var research = Profile("AC_RESEARCH");
        Assert.Equal(1924m, EngineConfigRequests.ConfigFor(research).AnnualNormHours); // the fixture's literal
        var entries = WorkingDayEntries(Apr1, Apr30, 7.40m, AprilHolidays);

        var annualId = Registry("NORM_CHECK_ANNUAL", research, entries, Apr1, Apr30);
        var legacyId = Registry("NORM_CHECK_37H", research, entries, Apr1, Apr30);
        var forcedOnHk = Registry("NORM_CHECK_ANNUAL", Profile("HK"), entries, Apr1, Apr30);

        Assert.Equal("NORM_CHECK_ANNUAL", annualId.RuleId);
        foreach (var result in new[] { annualId, legacyId, forcedOnHk })
            Assert.Equal(158.136986m, Math.Round(result.NormHoursTotal!.Value, 6));
    }

    /// <summary>
    /// Each day is read under its own piece's norm model. April 2026 on the core, a <c>WEEKLY_HOURS</c> piece
    /// (HK) for 1-14 April and an <c>ANNUAL_ACTIVITY</c> piece (AC_RESEARCH) from Wednesday 15 April, both full
    /// time. The month-norm days are 1, 7, 8, 9, 10, 13 and 14 April (2, 3 and 6 April are holidays; 4, 5, 11
    /// and 12 April are weekend days): 7 x 7.40 = 51.80. The annual days are the 16 days 15-30 April:
    /// 1924 x 1.0 x 16 / 365 = 84.339726... The norm is 51.80 + 84.339726 = 136.139726 (six decimals).
    ///
    /// <para>
    /// Kind F (before TASK-15073 the week Monday 13 - Sunday 19 April was governed by its Sunday, so 13 and 14
    /// April counted as annual days: the same fixture on that code reads 154.082192), proved by 15073-T/L-1.
    /// </para>
    /// </summary>
    [Fact]
    public void MonthNorm_EachDayUnderItsOwnPiecesModel_WeeklyThenAnnualFrom15April()
    {
        var hk = EngineConfigRequests.ConfigFor(Profile("HK"));
        var research = EngineConfigRequests.ConfigFor(Profile("AC_RESEARCH"));
        Assert.Equal(NormModel.ANNUAL_ACTIVITY, research.NormModel);
        Assert.Equal(DayOfWeek.Wednesday, Apr15.DayOfWeek); // the change falls inside a Monday-Sunday week

        var result = MonthlyTimelineCore.Evaluate(new TimelineCoreInput(
            "EMP-MONTH-NORM", Apr1, Apr30, null,
            [new ResolvedPiece(Apr1, Apr14, 1.0m, hk), new ResolvedPiece(Apr15, Apr30, 1.0m, research)],
            [], [], 0m));

        Assert.Equal(136.139726m, Math.Round(result.Norm.NormHoursTotal!.Value, 6));
    }

    /// <summary>
    /// Parity with flex: HK, April 2026, wholly on the flex scheme, fraction 1.0 for 1-14 April and 0.5 from
    /// Wednesday 15 April. The norm is 7 x 7.40 + 12 x 3.70 = 51.80 + 44.40 = <b>96.20</b> (the 12 working days
    /// of 15-30 April: 15, 16, 17, 20-24, 27-30), and it equals the sum of <c>FlexDays[].Norm</c> from the same
    /// evaluation: the row reports the figure flex settles on, never a sum of its own.
    ///
    /// <para>
    /// Kind F (the same fixture on the code before TASK-15073 reads 118.40: the three holidays counted, so it
    /// differs from the flex days' sum), proved by M-35.
    /// </para>
    /// </summary>
    [Fact]
    public void MonthNorm_EqualsTheFlexDaysNorm_MidWeekFractionChange()
    {
        var hk = EngineConfigRequests.ConfigFor(Profile("HK"));

        var result = MonthlyTimelineCore.Evaluate(new TimelineCoreInput(
            "EMP-MONTH-NORM", Apr1, Apr30, null,
            [new ResolvedPiece(Apr1, Apr14, 1.0m, hk), new ResolvedPiece(Apr15, Apr30, 0.5m, hk)],
            [], [], 0m));

        Assert.All(result.FlexDays, d => Assert.True(d.OnFlexScheme));
        Assert.Equal(96.20m, result.Norm.NormHoursTotal);
        Assert.Equal(96.20m, result.FlexDays.Sum(d => d.Norm));
        Assert.Equal(result.FlexDays.Sum(d => d.Norm), result.Norm.NormHoursTotal);
        Assert.Equal(result.Flex.NormHours, result.Norm.NormHoursTotal);
    }

    /// <summary>
    /// A month recorded before S150 W3 still replays to the same figures (W3-8): a piece that starts before
    /// <c>PeriodStart</c> (a replay sends the pieces as frozen, ADR-016 D10), with entries on the days before
    /// the period, gives the same norm row, the same flex result and the same flex days as the same month
    /// without that piece and those entries. April 2026, HK: 18 working days at 7.40 and one at 8.00 (the
    /// 19th, Thursday 30 April), so the norm is 140.60, the actual 18 x 7.40 + 8.00 = 141.20, the deviation
    /// +0.60, the flex delta +0.60. The earlier piece starts Monday 23 March and carries entries of 9.00 h on
    /// each of the seven March weekdays 23-27 and 30-31 that would move every figure were they read.
    ///
    /// <para>
    /// Kind R for the equalities (the core evaluates no day before the period) and F for the literal figures
    /// (the same fixture on the code before TASK-15073 reads a norm of 162.80). Red conditions: a day before the
    /// period is read into the norm row or into flex; the row reports the weekly norm (M-35).
    /// </para>
    /// </summary>
    [Fact]
    public void MonthNorm_PieceBeforeThePeriod_ChangesNoResult()
    {
        var hk = EngineConfigRequests.ConfigFor(Profile("HK"));
        var april = WorkingDayEntries(Apr1, Apr30, 7.40m, AprilHolidays);
        april.RemoveAll(e => e.Date == Apr30);
        april.AddRange(WorkingDayEntries(Apr30, Apr30, 8.00m));
        var march = WorkingDayEntries(new DateOnly(2026, 3, 23), new DateOnly(2026, 3, 31), 9.00m);

        var baseline = MonthlyTimelineCore.Evaluate(new TimelineCoreInput(
            "EMP-MONTH-NORM", Apr1, Apr30, null, [new ResolvedPiece(Apr1, Apr30, 1.0m, hk)], april, [], 0m));
        var replayed = MonthlyTimelineCore.Evaluate(new TimelineCoreInput(
            "EMP-MONTH-NORM", Apr1, Apr30, null,
            [new ResolvedPiece(new DateOnly(2026, 3, 23), Apr30, 1.0m, hk)], march.Concat(april).ToList(), [], 0m));

        Assert.Equal(140.60m, baseline.Norm.NormHoursTotal);
        Assert.Equal(141.20m, baseline.Norm.ActualHoursTotal);
        Assert.Equal(0.60m, baseline.Norm.Deviation);
        Assert.Equal(0.60m, baseline.Flex.Delta);

        void AssertSameAsBaseline(TimelineCoreResult r)
        {
            Assert.Equal(baseline.Norm.NormHoursTotal, r.Norm.NormHoursTotal);
            Assert.Equal(baseline.Norm.ActualHoursTotal, r.Norm.ActualHoursTotal);
            Assert.Equal(baseline.Norm.Deviation, r.Norm.Deviation);
            Assert.Equal(baseline.Norm.NormFulfilled, r.Norm.NormFulfilled);
            Assert.Equal(baseline.Norm.LineItems.Count, r.Norm.LineItems.Count);
            Assert.Equal(baseline.Flex.PreviousBalance, r.Flex.PreviousBalance);
            Assert.Equal(baseline.Flex.Delta, r.Flex.Delta);
            Assert.Equal(baseline.Flex.NewBalance, r.Flex.NewBalance);
            Assert.Equal(baseline.Flex.NormHours, r.Flex.NormHours);
            Assert.Equal(baseline.Flex.WorkedHours, r.Flex.WorkedHours);
            Assert.Equal(baseline.FlexDays, r.FlexDays);
        }

        AssertSameAsBaseline(replayed);

        // Leg 2, the real pre-W3 shape: a separate earlier piece, each piece within one OK version (the OK24 -> OK26
        // boundary is 1 April), as payroll froze a month's opening week before W3.
        var hk24 = EngineConfigRequests.Config("HK", "OK24");
        var split = MonthlyTimelineCore.Evaluate(new TimelineCoreInput(
            "EMP-MONTH-NORM", Apr1, Apr30, null,
            [new ResolvedPiece(new DateOnly(2026, 3, 23), new DateOnly(2026, 3, 31), 1.0m, hk24), new ResolvedPiece(Apr1, Apr30, 1.0m, hk)],
            march.Concat(april).ToList(), [], 0m));
        AssertSameAsBaseline(split);
    }

    /// <summary>
    /// The norm row across a weekly-hours change (the flex loop's twin). HK, June 2026, a 37 h piece for 1-14 June and
    /// a 35 h piece from Monday 15 June (a dated configuration changes the weekly norm; the part-time fraction is 1.0).
    /// June 2026 holds no søgnehelligdag (Grundlovsdag, 5 June, is not one). By hand: 1-14 June hold 10 weekdays at
    /// 37 / 5 = 7.40 = 74.00; 15-30 June hold 12 weekdays (15-19, 22-26, 29-30) at 35 / 5 = 7.00 = 84.00; the norm is
    /// <b>158.00</b>, and it equals <c>Flex.NormHours</c> of the same evaluation.
    ///
    /// <para>
    /// Kind R (June holds no holiday and the row summed each day under its own piece before TASK-15073 too; observed on
    /// the base), proved by 15073-T/L-4 (the norm row reads the first piece's <c>WeeklyNormHours</c>: 22 x 7.40 = 162.80).
    /// </para>
    /// </summary>
    [Fact]
    public void MonthNorm_WeeklyHoursChange_June2026_Is15800_EqualsFlexNorm()
    {
        var hk = EngineConfigRequests.ConfigFor(Profile("HK"));
        var hk35 = EngineConfigRequests.With(hk, nameof(AgreementRuleConfig.WeeklyNormHours), 35.0m);

        var result = MonthlyTimelineCore.Evaluate(new TimelineCoreInput(
            "EMP-MONTH-NORM", new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30), null,
            [new ResolvedPiece(new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 14), 1.0m, hk),
             new ResolvedPiece(new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 30), 1.0m, hk35)],
            [], [], 0m));

        Assert.Equal(158.00m, result.Norm.NormHoursTotal);
        Assert.Equal(result.Flex.NormHours, result.Norm.NormHoursTotal);
    }

    /// <summary>
    /// The registry accepts and runs exactly three norm-check ids (<c>NORM_CHECK_37H</c>, its <c>NORM_CHECK_WEEKLY</c>
    /// alias and <c>NORM_CHECK_ANNUAL</c>): the available-rules list the engine answers (<c>GetAvailableRules</c>, the
    /// accepted set) and the classification table (<c>GetAll</c>) both hold exactly those three. Any other id, here a
    /// made-up one, is answered not found: <c>Success</c> false and "Rule '...' not found in registry". The retirement
    /// is pinned by what remains, never by spelling the retired id.
    ///
    /// <para>
    /// Kind R for the answer (the registry's not-found sentence held before) and F for the id sets on the code that
    /// still registered a fourth id. Red conditions: a fourth norm-check id is registered with a classification
    /// (15073-T/L-5: the classification leg and the inventory facts); a fourth id is accepted (added to the accepted
    /// list with a dispatch arm) with no classification (15073-T/L-5b: the accepted-set leg alone); the made-up id given a dispatch arm in <c>EvaluateTimeRule</c> (15073-T/L-5c: the direct-entry leg).
    /// </para>
    /// </summary>
    [Fact]
    public void NormIds_AreExactlyTheThree_AndAnyOtherIdIsNotFound()
    {
        var registry = new RuleRegistry();
        var three = new[] { NormCheckRule.AnnualRuleId, NormCheckRule.RuleId, NormCheckRule.WeeklyRuleId }
            .OrderBy(i => i, StringComparer.Ordinal).ToList();
        static List<string> NormIdsOf(IEnumerable<string> ids) => ids
            .Where(i => i.StartsWith("NORM_CHECK", StringComparison.Ordinal)).OrderBy(i => i, StringComparer.Ordinal).ToList();
        Assert.Equal(three, NormIdsOf(registry.GetAvailableRules("OK26")));
        Assert.Equal(three, NormIdsOf(registry.GetAll().Select(c => c.RuleId)));

        var profile = Profile("HK");
        var result = registry.Evaluate("NORM_CHECK_NO_SUCH_ID", profile, [], Apr1, Apr30, EngineConfigRequests.ConfigFor(profile));

        Assert.False(result.Success);
        Assert.Equal("NORM_CHECK_NO_SUCH_ID", result.RuleId);
        Assert.Equal("Rule 'NORM_CHECK_NO_SUCH_ID' not found in registry", result.ErrorMessage);

        // The direct entry point answers the same id with its own sentence.
        var direct = registry.EvaluateTimeRule("NORM_CHECK_NO_SUCH_ID", profile, [], Apr1, Apr30, EngineConfigRequests.ConfigFor(profile));
        Assert.False(direct.Success);
        Assert.Equal("Unknown time rule: NORM_CHECK_NO_SUCH_ID", direct.ErrorMessage);
    }
}
