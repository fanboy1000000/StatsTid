using StatsTid.RuleEngine.Api.Contracts;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Config;
using StatsTid.SharedKernel.Models;
using StatsTid.Tests.Shared;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// S150 TASK-15030-T (ADR-043 stage 1; r3.1 S1-2, S1-3, S1-5, S1-6, S1-9, S1-10) - the monthly core pinned
/// from the SPEC, never from a run of the code. This file holds the facts that need no new request member
/// (kinds F and R); the customs, the off-scheme day and the refusals are in the second half of this partial
/// class, <c>MonthlyCoreTests.Customs.cs</c> (kind N: they send the request members the core's task created).
///
/// <para>
/// <b>Plain language.</b> The engine used to cut a month into Monday-to-Sunday weeks, pay overtime above 37
/// and 40 hours a week and keep the same hours in flex too. Now the month's norm is 7.40 h for each working
/// day of the calendar month at the person's fraction, minus the public holidays that fall on a weekday, and
/// every hour above it is flex: no weekly overtime line, no merarbejde line and no timed supplement line.
/// A day of paid absence is credited what the day was worth: 0 on a holiday, the office-hours window under
/// office hours, else 7.40 h (Statens arbejdstidsaftale § 7 nr. 2).
/// </para>
///
/// <para>
/// <b>The trap.</b> ADR-043's worked example shows June 2025 closing 0.00 h "under this ADR". That column is
/// the full design, where the 6 ordered hours leave flex for the overtime account (stage 2). In stage 1 no
/// hour is decided, so all 154.00 h count and the month closes <b>+6.00 h</b> (r3.1 REF:20, AC-2.1).
/// </para>
///
/// <para>
/// <b>Calendar facts</b> (each weekday checked). June 2025 opens on Sunday 1 June and holds 21 weekdays;
/// Easter 2025 is 20 April, so Monday 9 June is 2. Pinsedag, a holiday; Thursday 5 June (Grundlovsdag) is a
/// working day. June 2026 opens on Monday 1 June and holds 22 weekdays, no holiday (Whit Monday was 25 May).
/// Easter 2026 is 5 April, so Monday 6 April is 2. Paaskedag, a holiday, and Friday 3 April is Good Friday.
/// </para>
///
/// <para>
/// <b>Red conditions</b> - each fact names its kind. F facts were run on master (<c>10964ad6</c>, before the
/// core's task) and fail there with the quoted message in the report; N facts prove red by a named mutation
/// at the wave gate (docs/AGENTS.md, "RED evidence"); R facts pin a behaviour the task keeps.
/// </para>
/// </summary>
public sealed partial class MonthlyCoreTests
{
    private const string Emp = "EMP-15030T";

    // ---- the days the specs talk about -------------------------------------------------------
    private static readonly DateOnly Jun1_2025 = new(2025, 6, 1);
    private static readonly DateOnly Jun9_2025 = new(2025, 6, 9);
    private static readonly DateOnly Jun17_2025 = new(2025, 6, 17);
    private static readonly DateOnly Jun30_2025 = new(2025, 6, 30);
    private static readonly DateOnly Jun1_2026 = new(2026, 6, 1);
    private static readonly DateOnly Jun5_2026 = new(2026, 6, 5);
    private static readonly DateOnly Jun8_2026 = new(2026, 6, 8);
    private static readonly DateOnly Jun30_2026 = new(2026, 6, 30);
    private static readonly DateOnly Apr1_2026 = new(2026, 4, 1);
    private static readonly DateOnly Apr6_2026 = new(2026, 4, 6);
    private static readonly DateOnly Apr30_2026 = new(2026, 4, 30);

    // ---- helpers -----------------------------------------------------------------------------
    internal static EmploymentProfile Profile(string agreement, string okVersion, decimal fraction = 1.0m) => new()
    {
        EmployeeId = Emp,
        AgreementCode = agreement,
        OkVersion = okVersion,
        EmploymentCategory = "Standard",
        PartTimeFraction = fraction,
    };

    internal static TimeEntry Entry(DateOnly day, decimal hours, string agreement = "HK", string okVersion = "OK26",
        TimeOnly? start = null, TimeOnly? end = null) => new()
    {
        EmployeeId = Emp,
        Date = day,
        Hours = hours,
        StartTime = start,
        EndTime = end,
        AgreementCode = agreement,
        OkVersion = okVersion,
    };

    internal static AbsenceEntry Absence(DateOnly day, string type, decimal hours, string agreement = "HK", string okVersion = "OK26") => new()
    {
        EmployeeId = Emp,
        Date = day,
        AbsenceType = type,
        Hours = hours,
        AgreementCode = agreement,
        OkVersion = okVersion,
    };

    /// <summary>One entry per weekday in [from, to] at <paramref name="perDay"/>, except the days in <paramref name="except"/>.</summary>
    internal static List<TimeEntry> WeekdayHours(
        DateOnly from, DateOnly to, decimal perDay, string agreement, string okVersion, params DateOnly[] except)
    {
        var entries = new List<TimeEntry>();
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || except.Contains(day))
                continue;
            entries.Add(Entry(day, perDay, agreement, okVersion));
        }
        return entries;
    }

    /// <summary>The window Monday-Friday 08:00-16:00 under which some facts read office hours.</summary>
    internal static AgreementRuleConfig WithOffice(
        AgreementRuleConfig config, string? basis, params OfficeHoursWindow[] windows) =>
        EngineConfigRequests.With(
            EngineConfigRequests.With(config, nameof(AgreementRuleConfig.PaidAbsenceCreditBasis), basis),
            nameof(AgreementRuleConfig.OfficeHours), windows.Length == 0 ? null : windows.ToList());

    internal static OfficeHoursWindow Window(DayOfWeek day, int fromHour, int fromMinute, int toHour, int toMinute) =>
        new(day, new TimeOnly(fromHour, fromMinute), new TimeOnly(toHour, toMinute));

    /// <summary>One piece over [from, to] on the compiled config of its agreement and the OK version of its days.</summary>
    private static TimelineEvaluation Timeline(
        string agreement, DateOnly periodStart, DateOnly periodEnd, DateOnly pieceFrom, DateOnly pieceTo,
        decimal fraction, List<TimeEntry> entries, List<AbsenceEntry>? absences = null, AgreementRuleConfig? config = null)
    {
        var piece = EngineConfigRequests.Piece(pieceFrom, pieceTo, fraction, agreement, null, config
            ?? EngineConfigRequests.Config(agreement, pieceFrom < new DateOnly(2026, 4, 1) ? "OK24" : "OK26"));
        return new RuleRegistry().EvaluateTimeline(
            EngineConfigRequests.Timeline(Emp, periodStart, periodEnd, [piece], entries, absences));
    }

    private static List<TimeEntry> June2025Entries(string agreement)
    {
        // Entries of 7.40 h on each of the 20 working days (every weekday except Monday 9 June) ...
        var entries = WeekdayHours(Jun1_2025, Jun30_2025, 7.40m, agreement, "OK24", Jun9_2025);
        // ... plus a second entry on Tuesday 17 June, 6.00 h, 17:00-23:00.
        entries.Add(Entry(Jun17_2025, 6.00m, agreement, "OK24", new TimeOnly(17, 0), new TimeOnly(23, 0)));
        return entries;
    }

    // ===========================================================================================
    // 1. ADR-043's worked example (AC-2.1)
    // ===========================================================================================

    /// <summary>
    /// <b>Kind F</b> (AC-2.1; r3.1 REF:20; the name is contract). HK, OK24, fraction 1.0, one piece 1-30 June 2025,
    /// opening 0, no absence; 7.40 h on each of the 20 working days and a second entry on Tuesday 17 June of
    /// 6.00 h (17:00-23:00). By hand: norm = 21 weekdays - 9 June (2. Pinsedag) = 20 x 7.40 = <b>148.00</b>;
    /// worked = 20 x 7.40 + 6.00 = <b>154.00</b>; delta <b>+6.00</b>; closing <b>+6.00</b> (the clamp at HK's
    /// 100 h is not reached; after TASK-15031 no plus cap is configured and it still closes +6.00). <b>+6.00 is the stage-1
    /// figure:</b> stage 2 records the 6 ordered hours as decided hours, moves the month's flex to 0.00 and puts the 6 h in
    /// the overtime account (ADR-043 worked example, :69-75, whose "under this ADR" column is that full design).
    /// Red conditions: on master the norm is 155.40 (21 x 7.40) and the closing -1.40, so the norm, delta and
    /// closing assertions fail.
    /// </summary>
    [Fact]
    public void June2025WorkedExample_ClosesPlus6()
    {
        var flex = Timeline("HK", Jun1_2025, Jun30_2025, Jun1_2025, Jun30_2025, 1.0m, June2025Entries("HK")).Core.Flex;

        Assert.Multiple(
            () => Assert.True(flex.Success),
            () => Assert.Equal(0m, flex.PreviousBalance),
            () => Assert.Equal(148.00m, flex.NormHours),
            () => Assert.Equal(154.00m, flex.WorkedHours),
            () => Assert.Equal(0m, flex.AbsenceNormCredits),
            () => Assert.Equal(6.00m, flex.Delta),
            () => Assert.Equal(6.00m, flex.NewBalance),
            () => Assert.Equal(0m, flex.ExcessForPayout));
    }

    // ===========================================================================================
    // 2. AC-2.3: no overtime, merarbejde or supplement line
    // ===========================================================================================

    /// <summary>
    /// <b>Kind F</b> (AC-2.3; REF:294; S1-3). The June 2025 fixture, HK: <c>OVERTIME_CALC</c> answers success with
    /// no line, on the timeline and on the legacy rule route. Red conditions: on master the week 16-22 June holds
    /// 5 x 7.40 + 6.00 = 43.00 h against per-day thresholds of 37.00 and 40.00, so the result holds
    /// OVERTIME_50 3.00 h and OVERTIME_100 3.00 h.
    /// </summary>
    [Fact]
    public void June2025_HK_NoOvertimeLine()
    {
        var core = Timeline("HK", Jun1_2025, Jun30_2025, Jun1_2025, Jun30_2025, 1.0m, June2025Entries("HK")).Core;
        var legacy = new RuleRegistry().EvaluateTimeRule(
            "OVERTIME_CALC", Profile("HK", "OK24"), June2025Entries("HK"), Jun1_2025, Jun30_2025,
            EngineConfigRequests.Config("HK", "OK24"));

        Assert.Multiple(
            () => Assert.Equal("OVERTIME_CALC", core.Overtime.RuleId),
            () => Assert.True(core.Overtime.Success),
            () => Assert.Empty(core.Overtime.LineItems),
            () => Assert.Equal("OVERTIME_CALC", legacy.RuleId),
            () => Assert.True(legacy.Success),
            () => Assert.Empty(legacy.LineItems),
            () => Assert.Empty(core.FlexPayouts)); // S150 TASK-15031-T: re-pinned (FlexPayout became the list FlexPayouts)
    }

    /// <summary>
    /// <b>Kind F</b> (AC-2.3; REF:294). The same hours for an AC full-timer (AC, OK24, <c>HasMerarbejde</c> true):
    /// no <c>MERARBEJDE</c> line and no overtime line, on the timeline and on the legacy route. Red conditions:
    /// on master AC earns merarbejde for the 43.00 h week (hours above 37.00 per the weekly rule).
    /// </summary>
    [Fact]
    public void June2025_AC_NoMerarbejdeLine()
    {
        var core = Timeline("AC", Jun1_2025, Jun30_2025, Jun1_2025, Jun30_2025, 1.0m, June2025Entries("AC")).Core;
        var legacy = new RuleRegistry().EvaluateTimeRule(
            "OVERTIME_CALC", Profile("AC", "OK24"), June2025Entries("AC"), Jun1_2025, Jun30_2025,
            EngineConfigRequests.Config("AC", "OK24"));

        Assert.Multiple(
            () => Assert.True(core.Overtime.Success),
            () => Assert.Empty(core.Overtime.LineItems),
            () => Assert.True(legacy.Success),
            () => Assert.Empty(legacy.LineItems),
            () => Assert.DoesNotContain(core.Norm.LineItems, l => l.TimeType is "MERARBEJDE" or "OVERTIME_50" or "OVERTIME_100"),
            // The six hours are flex, hour for hour, for AC as for HK: 154.00 - 148.00 (REF:20).
            () => Assert.Equal(6.00m, core.Flex.Delta));
    }

    /// <summary>
    /// <b>Kind F</b> (AC-2.3; S1-10, REF:190). <c>SUPPLEMENT_CALC</c> over the June 2025 fixture, whose 17 June entry
    /// carries clock times 17:00-23:00, answers success with no line. Red conditions: on master HK's evening
    /// supplement is on (the window 17-23), so an evening line of 6.00 h is returned.
    /// </summary>
    [Fact]
    public void June2025_HK_SupplementCalcIsEmpty()
    {
        var result = new RuleRegistry().EvaluateTimeRule(
            "SUPPLEMENT_CALC", Profile("HK", "OK24"), June2025Entries("HK"), Jun1_2025, Jun30_2025,
            EngineConfigRequests.Config("HK", "OK24"));

        Assert.Multiple(
            () => Assert.Equal("SUPPLEMENT_CALC", result.RuleId),
            () => Assert.True(result.Success),
            () => Assert.Empty(result.LineItems));
    }

    // ===========================================================================================
    // The day's own configuration (ADR-043 D12: each day reads the config of its own piece)
    // ===========================================================================================

    /// <summary>
    /// <b>Kind R</b> (a guarantee kept: a day's norm and planned hours come from its own piece's configuration; a dated
    /// configuration or a local profile changes weekly hours mid-month, ADR-043 D12). HK, OK26, June 2026, two in-period
    /// pieces: 1-14 June at 37 h a week and 15-30 June at 35 h a week, fraction 1.0, no work, a <c>SICK_DAY</c> stored at 7.4 h
    /// on Wednesday 10 June and another on Wednesday 17 June. By hand: 10 weekdays (1-5, 8-12 June) x 7.40 = 74.00 plus 12
    /// weekdays (15-19, 22-26, 29-30 June) x 7.00 = 84.00, norm <b>158.00</b>; the first sick day is allocated its day's
    /// planned 7.40, the second 7.00 (clipped, stored 7.4, credited 7.00); credits 14.40; delta 14.40 - 158.00 = -143.60.
    /// Red conditions: 15030-T/L-8 (every day reads the first piece's weekly hours) gives norm 162.80 and the second sick day
    /// 7.40.
    /// </summary>
    [Fact]
    public void EachDayReadsItsOwnPiecesWeeklyHours_37Then35FromTheFifteenth()
    {
        var hk37 = EngineConfigRequests.Config("HK", "OK26");
        var hk35 = EngineConfigRequests.With(hk37, nameof(AgreementRuleConfig.WeeklyNormHours), 35.0m);
        var jun10 = new DateOnly(2026, 6, 10);
        var jun17 = new DateOnly(2026, 6, 17);
        var request = EngineConfigRequests.Timeline(
            Emp, Jun1_2026, Jun30_2026,
            [
                EngineConfigRequests.Piece(Jun1_2026, new DateOnly(2026, 6, 14), 1.0m, "HK", null, hk37),
                EngineConfigRequests.Piece(new DateOnly(2026, 6, 15), Jun30_2026, 1.0m, "HK", null, hk35),
            ],
            [],
            [Absence(jun10, "SICK_DAY", 7.4m), Absence(jun17, "SICK_DAY", 7.4m)]);

        var core = new RuleRegistry().EvaluateTimeline(request).Core;

        Assert.Multiple(
            () => Assert.Equal(158.00m, core.Flex.NormHours),
            () => Assert.Equal(7.40m, core.FlexDays.Single(d => d.Day == jun10).Credits),
            () => Assert.Equal(7.00m, core.FlexDays.Single(d => d.Day == jun17).Credits),
            () => Assert.Equal(14.40m, core.Flex.AbsenceNormCredits),
            () => Assert.Equal(-143.60m, core.Flex.Delta),
            () => Assert.Equal(
                [(jun17, "SICK_DAY", 7.4m, 7.00m)],
                core.ClippedAbsences.Select(c => (c.Date, c.AbsenceType, c.Stored, c.Credited)).ToList()));
    }

    // ===========================================================================================
    // 6. Planned hours in the engine (S1-5)
    // ===========================================================================================

    /// <summary>
    /// <b>Kind F</b> (S1-5, REF:183). HK, OK26, Monday 6 April 2026 (2. Paaskedag, a holiday), a <c>SICK_DAY</c>
    /// stored at 7.4 h, no work. The day's planned hours are 0, so the row is allocated 0: the absence route emits
    /// no <c>ABSENCE_CALC</c> line; the timeline names it in <c>ClippedAbsences</c> (stored 7.4, credited 0); and
    /// the day adds nothing to the norm (0) or to the credits (0), so the delta is 0. Red conditions: on master
    /// the planned figure is the § 7 nr. 2 day, so the line pays 7.4.
    /// </summary>
    [Fact]
    public void SickDayOnAHoliday_AllocatedZero_NoLine_Clipped()
    {
        var profile = Profile("HK", "OK26");
        var config = EngineConfigRequests.Config("HK", "OK26");
        var absences = new List<AbsenceEntry> { Absence(Apr6_2026, "SICK_DAY", 7.4m) };

        var line = new RuleRegistry().EvaluateAbsenceRule(profile, absences, Apr1_2026, Apr30_2026, config, []);
        var core = Timeline("HK", Apr1_2026, Apr30_2026, Apr6_2026, Apr6_2026, 1.0m, [], absences).Core;

        Assert.Multiple(
            () => Assert.True(line.Success),
            () => Assert.Empty(line.LineItems),
            () => Assert.Equal(0m, core.Flex.NormHours),
            () => Assert.Equal(0m, core.Flex.AbsenceNormCredits),
            () => Assert.Equal(0m, core.Flex.Delta),
            () => Assert.Single(core.ClippedAbsences),
            () => Assert.Equal(
                ("SICK_DAY", 7.4m, 0m, Apr6_2026),
                (core.ClippedAbsences[0].AbsenceType, core.ClippedAbsences[0].Stored, core.ClippedAbsences[0].Credited, core.ClippedAbsences[0].Date)));
    }

    /// <summary>
    /// <b>Kind F</b> (S1-5, REF:183). HK, OK26, basis <c>OFFICE_HOURS</c>, a Monday window 08:00-14:00 (360 minutes),
    /// Monday 8 June 2026, fraction 1.0, a <c>SICK_DAY</c> stored at 7.4 h. Planned = 360 / 60 = <b>6.00</b>; the
    /// line is 6.00; the row is clipped (7.4 to 6.00). The norm stays 7.40 (office hours change the credit, never
    /// the norm: ADR-043 D1), so the day's flex is 6.00 - 7.40 = <b>-1.40</b>. Red conditions: on master the line
    /// pays 7.4 (the basis is not read).
    /// </summary>
    [Fact]
    public void OfficeHours_FullTimer_SickDayAllocatedTheWindow_NormUnchanged()
    {
        var config = WithOffice(EngineConfigRequests.Config("HK", "OK26"), "OFFICE_HOURS", Window(DayOfWeek.Monday, 8, 0, 14, 0));
        var absences = new List<AbsenceEntry> { Absence(Jun8_2026, "SICK_DAY", 7.4m) };

        var lines = new RuleRegistry().EvaluateAbsenceRule(
            Profile("HK", "OK26"), absences, Jun1_2026, Jun30_2026, config, []).LineItems;
        var core = Timeline("HK", Jun1_2026, Jun30_2026, Jun8_2026, Jun8_2026, 1.0m, [], absences, config).Core;

        Assert.Multiple(
            () => Assert.Equal([("SICK_DAY", 6.00m)], lines.Select(l => (l.TimeType, l.Hours)).ToList()),
            () => Assert.Equal(7.40m, core.Flex.NormHours),
            () => Assert.Equal(6.00m, core.Flex.AbsenceNormCredits),
            () => Assert.Equal(-1.40m, core.Flex.Delta),
            () => Assert.Single(core.ClippedAbsences),
            () => Assert.Equal((7.4m, 6.00m), (core.ClippedAbsences[0].Stored, core.ClippedAbsences[0].Credited)));
    }

    /// <summary>
    /// <b>Kind F</b> (S1-5; R-D36). The same window shape for a half-timer: Monday window 08:00-15:30 (450 minutes),
    /// fraction 0.5: planned = 450 x 0.5 / 60 = <b>3.75</b>. A <c>SICK_DAY</c> stored at 7.4 h is allocated 3.75
    /// (line and credit). Red conditions: on master it gets 3.70 (<c>DayNorm.ForWeekday(37, 0.5)</c>).
    /// </summary>
    [Fact]
    public void OfficeHours_HalfTimer_PlannedIsWindowTimesFraction_375()
    {
        var config = WithOffice(EngineConfigRequests.Config("HK", "OK26"), "OFFICE_HOURS", Window(DayOfWeek.Monday, 8, 0, 15, 30));
        var absences = new List<AbsenceEntry> { Absence(Jun8_2026, "SICK_DAY", 7.4m) };

        var lines = new RuleRegistry().EvaluateAbsenceRule(
            Profile("HK", "OK26", 0.5m), absences, Jun1_2026, Jun30_2026, config, []).LineItems;
        var core = Timeline("HK", Jun1_2026, Jun30_2026, Jun8_2026, Jun8_2026, 0.5m, [], absences, config).Core;

        Assert.Multiple(
            () => Assert.Equal([("SICK_DAY", 3.75m)], lines.Select(l => (l.TimeType, l.Hours)).ToList()),
            () => Assert.Equal(3.70m, core.Flex.NormHours), // 7.40 x 0.5: the norm does not follow the window
            () => Assert.Equal(3.75m, core.Flex.AbsenceNormCredits),
            () => Assert.Equal(0.05m, core.Flex.Delta));
    }

    // ===========================================================================================
    // 8. AC_RESEARCH and AC_TEACHING settle on the month norm (RQ-d)
    // ===========================================================================================

    /// <summary>
    /// <b>Kind F</b> (RQ-d, REF:181). AC_RESEARCH and AC_TEACHING (OK24, annual-activity norm), June 2025, 7.40 h on
    /// each of the 20 working days: flex settles on the month norm, 20 x 7.40 = 148.00, so the closing is
    /// 148.00 - 148.00 = <b>0.00</b>. The <c>NORM_CHECK_37H</c> row keeps the annual norm (not asserted: it is
    /// TASK-15073's). Red conditions: on master the per-day norm ignores 9 June (21 x 7.40 = 155.40), so the
    /// closing is -7.40.
    /// </summary>
    [Theory]
    [InlineData("AC_RESEARCH")]
    [InlineData("AC_TEACHING")]
    public void AnnualActivityAgreements_SettleFlexOnTheMonthNorm(string agreement)
    {
        var entries = WeekdayHours(Jun1_2025, Jun30_2025, 7.40m, agreement, "OK24", Jun9_2025);

        var flex = Timeline(agreement, Jun1_2025, Jun30_2025, Jun1_2025, Jun30_2025, 1.0m, entries).Core.Flex;

        Assert.Multiple(
            () => Assert.Equal(148.00m, flex.NormHours),
            () => Assert.Equal(148.00m, flex.WorkedHours),
            () => Assert.Equal(0.00m, flex.Delta),
            () => Assert.Equal(0.00m, flex.NewBalance));
    }

    // ===========================================================================================
    // 9. The loader
    // ===========================================================================================

    /// <summary>
    /// <b>Kind F</b> (R-5a-118's carry; the absence route's loader). With a config and entries, a profile fraction
    /// of 0 or of 1.01 is refused with the route's fixed sentence. Red conditions: on master the route answers
    /// (the fraction is not checked), so <c>Assert.Throws</c> fails.
    /// </summary>
    [Theory]
    [InlineData(0.0)]
    [InlineData(1.01)]
    public void AbsenceRoute_RefusesAFractionOutsideZeroToOne(double fraction)
    {
        var ex = Assert.Throws<AgreementConfigRefusedException>(() => new RuleRegistry().EvaluateAbsenceRule(
            Profile("HK", "OK26", (decimal)fraction),
            [Absence(Jun8_2026, "SICK_DAY", 7.4m)], Jun1_2026, Jun30_2026, EngineConfigRequests.Config("HK", "OK26"), []));

        Assert.Equal("The profile's PartTimeFraction must be greater than 0 and at most 1.", ex.Message);
    }

    /// <summary>
    /// <b>Kind R</b> (the timeline route's existing refusal, <c>RuleRegistry.EvaluateTimeline</c>). A piece with a
    /// fraction of 0 or of 1.01 is refused with its fixed sentence. Red conditions: a check removed answers a
    /// result (the month norm would multiply by 0 or 1.01).
    /// </summary>
    [Theory]
    [InlineData(0.0)]
    [InlineData(1.01)]
    public void TimelineRoute_RefusesAPieceFractionOutsideZeroToOne(double fraction)
    {
        var ex = Assert.Throws<TimelineInputException>(() =>
            Timeline("HK", Jun1_2026, Jun30_2026, Jun1_2026, Jun30_2026, (decimal)fraction, []));

        Assert.Equal("A piece's PartTimeFraction must be greater than 0 and at most 1.", ex.Message);
    }

    /// <summary>
    /// <b>Kind R</b> (R-5a-118's carry; provisional item 14). An empty basis (<c>""</c>) reads as not set: the
    /// § 7 nr. 2 day. A <c>SICK_DAY</c> of 7.4 h on Monday 8 June 2026 (HK OK26, fraction 1.0) is allocated 7.4 with
    /// no refusal, and with an office-hours window present the window is not read (the basis is not
    /// <c>OFFICE_HOURS</c>). Red conditions: 15030-T/L-6 (the empty string passed through to the day function)
    /// turns the answer into a refusal.
    /// </summary>
    [Fact]
    public void EmptyBasis_ReadsAsParagraph7Nr2_NoRefusal()
    {
        var config = WithOffice(EngineConfigRequests.Config("HK", "OK26"), "", Window(DayOfWeek.Monday, 8, 0, 14, 0));
        var absences = new List<AbsenceEntry> { Absence(Jun8_2026, "SICK_DAY", 7.4m) };

        var lines = new RuleRegistry().EvaluateAbsenceRule(
            Profile("HK", "OK26"), absences, Jun1_2026, Jun30_2026, config, []).LineItems;
        var core = Timeline("HK", Jun1_2026, Jun30_2026, Jun8_2026, Jun8_2026, 1.0m, [], absences, config).Core;

        Assert.Multiple(
            () => Assert.Equal([("SICK_DAY", 7.4m)], lines.Select(l => (l.TimeType, l.Hours)).ToList()),
            () => Assert.Equal(7.40m, core.Flex.AbsenceNormCredits),
            () => Assert.Empty(core.ClippedAbsences));
    }

    /// <summary>
    /// <b>Kind F</b> (R-5a-118's carry). An unknown basis (<c>"FOO"</c>) on a working day is refused by name, on the
    /// timeline entry point and the absence entry point, with the fixed sentence naming the three readable
    /// values (the routes answer it 400, never 500: see <c>MonthlyCoreRouteTests</c>). Red conditions: on master
    /// the basis is ignored, so both answer.
    /// </summary>
    [Fact]
    public void UnknownBasis_OnAWorkingDay_IsRefusedByName()
    {
        const string sentence =
            "The agreement configuration's PaidAbsenceCreditBasis must be PARAGRAPH_7_NR_2, OFFICE_HOURS or none, " +
            "and each office-hours window must start and end on whole minutes and end after it starts.";
        var config = WithOffice(EngineConfigRequests.Config("HK", "OK26"), "FOO");
        var absences = new List<AbsenceEntry> { Absence(Jun8_2026, "SICK_DAY", 7.4m) };

        var viaAbsence = Assert.Throws<AgreementConfigRefusedException>(() => new RuleRegistry().EvaluateAbsenceRule(
            Profile("HK", "OK26"), absences, Jun1_2026, Jun30_2026, config, []));
        var viaTimeline = Assert.Throws<AgreementConfigRefusedException>(() =>
            Timeline("HK", Jun1_2026, Jun30_2026, Jun8_2026, Jun8_2026, 1.0m, [], absences, config));

        Assert.Multiple(
            () => Assert.Equal(sentence, viaAbsence.Message),
            () => Assert.Equal(sentence, viaTimeline.Message));
    }

    /// <summary>
    /// <b>Kind F</b> (TASK-15030's deviation 6, the fraction bound in the core). A legacy call to a rule that runs on
    /// the core (<c>OVERTIME_CALC</c>, <c>NORM_CHECK_37H</c>) with a profile fraction of 0 is answered as a failed
    /// result carrying the sentence, never as a result computed on a norm of 0. Red conditions: on master
    /// the call succeeds with no refusal.
    /// </summary>
    [Theory]
    [InlineData("OVERTIME_CALC")]
    [InlineData("NORM_CHECK_37H")]
    public void LegacyRule_OnTheCore_RefusesAFractionOfZero_AsAFailedResult(string ruleId)
    {
        var result = new RuleRegistry().EvaluateTimeRule(
            ruleId, Profile("HK", "OK26", 0m), [Entry(Jun8_2026, 7.40m)], Jun1_2026, Jun30_2026,
            EngineConfigRequests.Config("HK", "OK26"));

        Assert.Multiple(
            () => Assert.Equal(ruleId, result.RuleId),
            () => Assert.False(result.Success),
            () => Assert.Empty(result.LineItems),
            () => Assert.Equal("A piece's PartTimeFraction must be greater than 0 and at most 1.", result.ErrorMessage));
    }
}
