using StatsTid.RuleEngine.Api.Contracts;
using StatsTid.RuleEngine.Api.Rules;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Segmentation;
using StatsTid.Tests.Shared;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// The customary days, the off-scheme day and the core's refusals (S150 TASK-15030-T; r3.1 S1-6, S1-9, RQ-f,
/// RQ-h, R7, ADR-043 D9 and provisional item 15). Kind N: every fact here sends
/// <see cref="EvaluateTimelineRequest.CustomaryDays"/>, <see cref="EvaluateAbsenceRequest.CustomaryDays"/> or
/// <see cref="TimelinePieceRequest.OnFlexScheme"/>, members the core's task created. Each proves its red by a
/// named mutation (the report lists M-43 and 15030-T/L-1 .. L-7); a compile error is never red.
///
/// <para>
/// <b>The one-day fixture.</b> HK, OK26, fraction 1.0 unless stated, ONE piece on Friday 5 June 2026 alone
/// (period 1-30 June 2026; days no piece covers are not evaluated), opening 0. That Friday's norm and planned
/// hours are both 37.0 / 5 = 7.40. A day's flex is worked + credits - norm; its credits are the custom's
/// credited hours plus the paid absences' allocated hours.
/// </para>
/// </summary>
public sealed partial class MonthlyCoreTests
{
    private static readonly DateOnly Jun3_2026 = new(2026, 6, 3);
    private static readonly DateOnly Jun6_2026 = new(2026, 6, 6);
    private static readonly DateOnly Apr3_2026 = new(2026, 4, 3);

    private static FrozenCustomaryDay Custom(
        DateOnly day, string kind, string part, string? paidMode, string? fromTime = null, decimal? hours = null) =>
        new(day, kind, part, fromTime is null ? null : TimeOnly.Parse(fromTime), hours, paidMode);

    private static FrozenCustomaryDay WholeDay(string paidMode) => Custom(Jun5_2026, "PAID_DAY_OFF", "WHOLE_DAY", paidMode);

    private static EvaluateTimelineRequest Request(
        DateOnly periodStart, DateOnly periodEnd, List<TimelinePieceRequest> pieces, List<TimeEntry> entries,
        List<AbsenceEntry>? absences, List<FrozenCustomaryDay>? customs) =>
        new()
        {
            EmployeeId = Emp,
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            Pieces = pieces,
            Entries = entries,
            Absences = absences ?? [],
            PreviousFlexBalance = 0m,
            CustomaryDays = customs,
        };

    private static TimelinePieceRequest PieceOf(
        DateOnly from, DateOnly to, decimal fraction, AgreementRuleConfig config, bool? onFlexScheme = null) =>
        new()
        {
            From = from,
            To = to,
            PartTimeFraction = fraction,
            AgreementCode = "HK",
            Config = config,
            OnFlexScheme = onFlexScheme,
        };

    /// <summary>The one-day fixture: one piece on <paramref name="day"/> alone, period the day's month.</summary>
    private static TimelineCoreResult OneDay(
        DateOnly day, FrozenCustomaryDay? custom, decimal worked = 0m, List<AbsenceEntry>? absences = null,
        decimal fraction = 1.0m, AgreementRuleConfig? config = null)
    {
        config ??= EngineConfigRequests.Config("HK", day < Apr1_2026 ? "OK24" : "OK26");
        var monthStart = new DateOnly(day.Year, day.Month, 1);
        var request = Request(
            monthStart, monthStart.AddMonths(1).AddDays(-1), [PieceOf(day, day, fraction, config)],
            worked > 0m ? [Entry(day, worked)] : [], absences, custom is null ? null : [custom]);
        return new RuleRegistry().EvaluateTimeline(request).Core;
    }

    private static decimal CreditsOf(TimelineCoreResult core) => Assert.Single(core.FlexDays).Credits;

    private static List<(string TimeType, decimal Hours)> AbsenceLines(
        DateOnly day, FrozenCustomaryDay? custom, List<AbsenceEntry> absences, decimal worked = 0m,
        AgreementRuleConfig? config = null) =>
        new RuleRegistry().EvaluateAbsenceRule(
                Profile("HK", "OK26"), absences, new DateOnly(day.Year, day.Month, 1), new DateOnly(day.Year, day.Month, 1).AddMonths(1).AddDays(-1),
                config ?? EngineConfigRequests.Config("HK", "OK26"), worked > 0m ? [Entry(day, worked)] : [],
                custom is null ? null : [custom])
            .LineItems.Select(l => (l.TimeType, l.Hours)).ToList();

    // ===========================================================================================
    // 3. The custom first, and worked hours on a custom (AC-2.15's engine half; S1-9; RQ-f)
    // ===========================================================================================

    /// <summary>
    /// <b>Kind N</b> (AC-2.15; REF:127, REF:136; the custom first). A whole <c>PAID_DAY_OFF</c>/<c>GIVEN_TO_ALL</c>
    /// custom on the one-day fixture and a <c>VACATION</c> stored at 7.4 h, no work. The custom is the day's first
    /// claim, so it is credited <b>7.40</b> and the vacation is allocated <b>0</b>: the vacation is named in
    /// <c>ClippedAbsences</c> (2026-06-05, VACATION, stored 7.4, credited 0), and the absence route, given the same
    /// custom, emits no <c>ABSENCE_CALC</c> line for it. Delta = 7.40 credit - 7.40 norm = <b>0.00</b>.
    /// Red conditions: 15030-T/L-7 (the custom's credit passed to the allocation as 0) lets the vacation take the
    /// room: the vacation is not clipped and an ABSENCE_CALC line of 7.4 appears.
    /// </summary>
    [Fact]
    public void WholeDayCustom_IsCreditedFirst_VacationUnderItIsClippedToZero()
    {
        var vacation = new List<AbsenceEntry> { Absence(Jun5_2026, "VACATION", 7.4m) };
        var core = OneDay(Jun5_2026, WholeDay("GIVEN_TO_ALL"), absences: vacation);
        var lines = AbsenceLines(Jun5_2026, WholeDay("GIVEN_TO_ALL"), vacation);

        var clipped = Assert.Single(core.ClippedAbsences);
        Assert.Multiple(
            () => Assert.Equal(7.40m, CreditsOf(core)),
            () => Assert.Equal(7.40m, core.Flex.NormHours),
            () => Assert.Equal(7.40m, core.Flex.AbsenceNormCredits),
            () => Assert.Equal(0.00m, core.Flex.Delta),
            () => Assert.Equal((Jun5_2026, "VACATION", 7.4m, 0m), (clipped.Date, clipped.AbsenceType, clipped.Stored, clipped.Credited)),
            () => Assert.Empty(lines));
    }

    /// <summary>
    /// <b>Kind N</b> (AC-2.15; S1-9; the custom nets off worked hours, ADR-043 D9). A whole <c>GIVEN_TO_ALL</c>
    /// custom with hours worked on it: with 3.00 h worked the room is 7.40 - 3.00 = 4.40, so the custom is credited
    /// <b>4.40</b> and the delta is 3.00 + 4.40 - 7.40 = <b>0.00</b>; with 8.00 h worked the room is 0, so the custom
    /// is credited <b>0</b> and the delta is 8.00 - 7.40 = <b>+0.60</b>, as on an ordinary day (provisional item 15:
    /// working on a paid custom earns no more than an ordinary day). Red conditions: a core that credits the whole
    /// custom whatever was worked gives 7.40 and +3.00 (3.00 h) or +8.00 (8.00 h).
    /// </summary>
    [Theory]
    [InlineData(3.00, 4.40, 0.00)]
    [InlineData(8.00, 0.00, 0.60)]
    public void WholeDayCustom_NetsOffWorkedHours(double worked, double credited, double delta)
    {
        var core = OneDay(Jun5_2026, WholeDay("GIVEN_TO_ALL"), (decimal)worked);

        Assert.Multiple(
            () => Assert.Equal((decimal)credited, CreditsOf(core)),
            () => Assert.Equal((decimal)delta, core.Flex.Delta));
    }

    /// <summary>
    /// <b>Kind N</b> (R-D46 ruling 1; ADR-043 provisional item 15). An <c>HOURS</c> custom is worth
    /// <c>round(hours x fraction, 2)</c> (half to even), credited at most the room the work leaves; the norm is
    /// 7.40 x fraction. By hand, Friday 5 June 2026, HK OK26:
    /// (3.70 h, fraction 1.0, 5.00 worked) credits min(3.70, 7.40 - 5.00) = 2.40, delta 5.00 + 2.40 - 7.40 = 0.00;
    /// (3.70 h, 0.5, 1.00 worked) is worth 1.85, planned 3.70, room 2.70, credits 1.85, delta 1.00 + 1.85 - 3.70 = -0.85;
    /// (3.25 h, 0.5, no work) is worth 1.625, which rounds half to even to 1.62 (not 1.63), delta 1.62 - 3.70 = -2.08.
    /// Red conditions: 15030-T/L-1 (<c>HOURS</c> not scaled by the fraction) turns 1.85 into 2.70 (the room) and
    /// 1.62 into 3.25.
    /// </summary>
    [Theory]
    [InlineData(3.70, 1.0, 5.00, 2.40, 0.00)]
    [InlineData(3.70, 0.5, 1.00, 1.85, -0.85)]
    [InlineData(3.25, 0.5, 0.00, 1.62, -2.08)]
    public void HoursCustom_ScalesByTheFraction_RoundedOnceHalfToEven(
        double partHours, double fraction, double worked, double credited, double delta)
    {
        var core = OneDay(
            Jun5_2026, Custom(Jun5_2026, "PAID_DAY_OFF", "HOURS", "GIVEN_TO_ALL", hours: (decimal)partHours),
            (decimal)worked, fraction: (decimal)fraction);

        Assert.Multiple(
            () => Assert.Equal((decimal)credited, CreditsOf(core)),
            () => Assert.Equal((decimal)delta, core.Flex.Delta));
    }

    /// <summary>
    /// <b>Kind N</b> (R-D46 ruling 1). A <c>FROM_TIME</c> custom is worth the minutes of that weekday's
    /// office-hours window after the clock time, times the fraction, over 60, rounded once from whole minutes; the
    /// window is read whatever the basis is; a time before the window counts the whole window and a time at or
    /// after its end counts 0. The norm stays 7.40 x fraction: office hours change the credit, never the norm
    /// (ADR-043 D1). Friday window 08:00-16:00 unless stated, no work:
    /// (OFFICE_HOURS, 1.0, 12:00) 240 min = 4.00, delta 4.00 - 7.40 = -3.40;
    /// (OFFICE_HOURS, 0.5, 12:00) 240 x 0.5 / 60 = 2.00, delta 2.00 - 3.70 = -1.70;
    /// (no basis, 1.0, 12:00) the window is read all the same: 4.00, -3.40;
    /// (no basis, 0.5, 12:00 in a 08:00-15:40 window) 220 x 0.5 / 60 = 1.8333 = 1.83, delta 1.83 - 3.70 = -1.87
    /// (rounding the hours first would give 1.84);
    /// (OFFICE_HOURS, 1.0, 07:00) clamped to the window: 480 min = 8.00 (planned 8.00), delta 8.00 - 7.40 = +0.60;
    /// (OFFICE_HOURS, 1.0, 16:00) 0, delta -7.40, not refused. Red conditions: 15030-T/L-2 (the window part not
    /// scaled by the fraction) turns the 0.5 rows' 2.00 into 4.00.
    /// </summary>
    [Theory]
    [InlineData("OFFICE_HOURS", 1.0, "12:00", "16:00", 4.00, -3.40)]
    [InlineData("OFFICE_HOURS", 0.5, "12:00", "16:00", 2.00, -1.70)]
    [InlineData(null, 1.0, "12:00", "16:00", 4.00, -3.40)]
    [InlineData(null, 0.5, "12:00", "15:40", 1.83, -1.87)]
    [InlineData("OFFICE_HOURS", 1.0, "07:00", "16:00", 8.00, 0.60)]
    [InlineData("OFFICE_HOURS", 1.0, "16:00", "16:00", 0.00, -7.40)]
    public void FromTimeCustom_IsTheWindowAfterTheTime_ScaledByTheFraction(
        string? basis, double fraction, string fromTime, string windowEnd, double credited, double delta)
    {
        // A window that ends at 16:00 and a time at 16:00 gives 0 minutes; a window must end after it starts (08:00).
        var end = TimeOnly.Parse(windowEnd);
        var config = WithOffice(
            EngineConfigRequests.Config("HK", "OK26"), basis, Window(DayOfWeek.Friday, 8, 0, end.Hour, end.Minute));

        var core = OneDay(
            Jun5_2026, Custom(Jun5_2026, "PAID_DAY_OFF", "FROM_TIME", "GIVEN_TO_ALL", fromTime: fromTime),
            fraction: (decimal)fraction, config: config);

        Assert.Multiple(
            () => Assert.Equal((decimal)credited, CreditsOf(core)),
            () => Assert.Equal((decimal)delta, core.Flex.Delta));
    }

    /// <summary>
    /// <b>Kind N</b> (R-D46 ruling 1). <c>FROM_TIME</c> on a working weekday with no office-hours window is refused
    /// by name: windows Monday to Thursday only, the custom on Friday 5 June 2026. The refusal is an
    /// <see cref="AgreementConfigRefusedException"/> with the fixed, value-free sentence (the routes answer it 400).
    /// Red conditions: a core that credits 0 or the planned day for a window it cannot read answers instead.
    /// </summary>
    [Fact]
    public void FromTimeCustom_OnAFridayWithNoWindow_IsRefusedByName()
    {
        var config = WithOffice(
            EngineConfigRequests.Config("HK", "OK26"), "OFFICE_HOURS",
            Window(DayOfWeek.Monday, 8, 0, 16, 0), Window(DayOfWeek.Tuesday, 8, 0, 16, 0),
            Window(DayOfWeek.Wednesday, 8, 0, 16, 0), Window(DayOfWeek.Thursday, 8, 0, 16, 0));

        var ex = Assert.Throws<AgreementConfigRefusedException>(() => OneDay(
            Jun5_2026, Custom(Jun5_2026, "PAID_DAY_OFF", "FROM_TIME", "GIVEN_TO_ALL", fromTime: "12:00"), config: config));

        Assert.Equal("A customary day from a clock time needs a well-formed office-hours window on its weekday.", ex.Message);
    }

    /// <summary>
    /// <b>Kind N</b> (R-D46 ruling 1, "order"). The same Monday-to-Thursday windows, a <c>FROM_TIME</c> custom on
    /// Good Friday 3 April 2026 and on Saturday 6 June 2026: a holiday and a weekend day are worth 0 FIRST, and
    /// nothing is refused (no window is read). Credits 0, norm 0, delta 0. Red conditions: 15030-T/L-3 (the
    /// no-window refusal runs before the holiday and weekend check) refuses both.
    /// </summary>
    [Theory]
    [InlineData(2026, 4, 3)]
    [InlineData(2026, 6, 6)]
    public void FromTimeCustom_OnAHolidayOrWeekend_IsWorthZero_NotRefused(int year, int month, int day)
    {
        var date = new DateOnly(year, month, day);
        var config = WithOffice(
            EngineConfigRequests.Config("HK", "OK26"), "OFFICE_HOURS",
            Window(DayOfWeek.Monday, 8, 0, 16, 0), Window(DayOfWeek.Tuesday, 8, 0, 16, 0),
            Window(DayOfWeek.Wednesday, 8, 0, 16, 0), Window(DayOfWeek.Thursday, 8, 0, 16, 0));

        var core = OneDay(date, Custom(date, "PAID_DAY_OFF", "FROM_TIME", "GIVEN_TO_ALL", fromTime: "12:00"), config: config);

        var flexDay = Assert.Single(core.FlexDays);
        Assert.Multiple(
            () => Assert.Equal(0m, flexDay.Credits),
            () => Assert.Equal(0m, flexDay.Norm),
            () => Assert.Equal(0m, core.Flex.Delta));
    }

    // ===========================================================================================
    // 4. R7: a frozen on-request custom credits nothing (M-43)
    // ===========================================================================================

    /// <summary>
    /// <b>Kind N</b> (R7; AC-2.15; the name is contract). The one-day fixture with the custom's paid mode
    /// <c>ON_REQUEST</c>: an on-request custom credits nothing, so a <c>VACATION</c> stored at 7.4 h, no work, is
    /// credited its own <b>7.4</b> (its <c>ABSENCE_CALC</c> line is 7.4 and it is not clipped) and the delta is
    /// 7.40 - 7.40 = <b>0.00</b>. Without the vacation the day credits nothing and the delta is <b>-7.40</b>.
    /// Red conditions: M-43 (the core credits every frozen custom whatever its mode): the custom takes the 7.40, the
    /// vacation is allocated 0 (clipped, no line), so the clipped list and the line assertions fail.
    /// </summary>
    [Fact]
    public void FrozenOnRequestCustom_CreditsNothing()
    {
        var vacation = new List<AbsenceEntry> { Absence(Jun5_2026, "VACATION", 7.4m) };

        var withVacation = OneDay(Jun5_2026, WholeDay("ON_REQUEST"), absences: vacation);
        var lines = AbsenceLines(Jun5_2026, WholeDay("ON_REQUEST"), vacation);
        var without = OneDay(Jun5_2026, WholeDay("ON_REQUEST"));

        Assert.Multiple(
            () => Assert.Empty(withVacation.ClippedAbsences),
            () => Assert.Equal(7.4m, CreditsOf(withVacation)),
            () => Assert.Equal(0.00m, withVacation.Flex.Delta),
            () => Assert.Equal([("VACATION", 7.4m)], lines),
            () => Assert.Equal(0m, CreditsOf(without)),
            () => Assert.Equal(-7.40m, without.Flex.Delta));
    }

    // ===========================================================================================
    // 5. A closure day credits nothing (RQ-h)
    // ===========================================================================================

    /// <summary>
    /// <b>Kind N</b> (RQ-h; REF:189). The one-day fixture with a whole <c>CLOSURE_DAY</c> (no paid mode) and no
    /// work: the closure day credits nothing and the norm still counts, so the employee sees the debit: credits
    /// <b>0</b>, delta 0 - 7.40 = <b>-7.40</b>. Red conditions: 15030-T/L-4 (a closure day credited like a paid
    /// day) credits 7.40 and the delta is 0.
    /// </summary>
    [Fact]
    public void ClosureDay_CreditsNothing_TheNormStillCounts()
    {
        var core = OneDay(Jun5_2026, Custom(Jun5_2026, "CLOSURE_DAY", "WHOLE_DAY", null));

        Assert.Multiple(
            () => Assert.Equal(0m, CreditsOf(core)),
            () => Assert.Equal(7.40m, core.Flex.NormHours),
            () => Assert.Equal(-7.40m, core.Flex.Delta));
    }

    // ===========================================================================================
    // 7. The off-scheme day (S1-6's day rule)
    // ===========================================================================================

    private static TimelineCoreResult OffSchemeJune(List<AbsenceEntry>? absences, List<TimeEntry> entries)
    {
        var config = EngineConfigRequests.Config("HK", "OK26");
        var request = Request(
            Jun1_2026, Jun30_2026,
            [PieceOf(Jun1_2026, new DateOnly(2026, 6, 9), 1.0m, config, onFlexScheme: false),
             PieceOf(new DateOnly(2026, 6, 10), Jun30_2026, 1.0m, config, onFlexScheme: true)],
            entries, absences, null);
        return new RuleRegistry().EvaluateTimeline(request).Core;
    }

    /// <summary>
    /// <b>Kind N</b> (S1-6, REF:184; AC-2.1's membership). HK OK26, June 2026, two pieces: 1-9 June off the scheme,
    /// 10-30 June on, opening 0, 8.00 h on all 22 weekdays. By hand: the on-scheme weekdays are 10, 11, 12 June,
    /// 15-19, 22-26, 29 and 30 = 3 + 5 + 5 + 2 = <b>15</b>; worked 15 x 8.00 = 120.00; norm 15 x 7.40 = 111.00;
    /// delta = <b>+9.00</b>; closing <b>+9.00</b>. The off-scheme days' hours stay out of flex but their pay is
    /// unchanged: the <c>NORMAL_HOURS</c> lines still cover all 22 entries (22 x 8.00 = 176.00). Red conditions:
    /// 15030-T/L-5 (membership ignored) gives 22 x 8.00 - 22 x 7.40 = +13.20.
    /// </summary>
    [Fact]
    public void OffSchemeDays_StayOutOfFlex_ButNotOutOfPay()
    {
        var entries = WeekdayHours(Jun1_2026, Jun30_2026, 8.00m, "HK", "OK26");

        var core = OffSchemeJune(null, entries);

        var normalHours = core.Norm.LineItems.Where(l => l.TimeType == "NORMAL_HOURS").ToList();
        Assert.Multiple(
            () => Assert.Equal(22, entries.Count),
            () => Assert.Equal(120.00m, core.Flex.WorkedHours),
            () => Assert.Equal(111.00m, core.Flex.NormHours),
            () => Assert.Equal(9.00m, core.Flex.Delta),
            () => Assert.Equal(9.00m, core.Flex.NewBalance),
            () => Assert.Equal(22, normalHours.Count),
            () => Assert.Equal(176.00m, normalHours.Sum(l => l.Hours)),
            () => Assert.Equal(7, core.FlexDays.Count(d => !d.OnFlexScheme && d.Norm > 0m)), // the off weekdays 1-5, 8, 9 June (the weekend days carry no norm)
            () => Assert.Equal(22, core.FlexDays.Count(d => d.Norm > 0m)));
    }

    /// <summary>
    /// <b>Kind N</b> (S1-6: "its pay line and quota use are unchanged"). The same two pieces, no work at all, and a
    /// <c>SICK_DAY</c> of 7.4 h on the off-scheme Wednesday 3 June: the absence route still pays it (an
    /// <c>ABSENCE_CALC</c> line of 7.4 h), and the day changes no flex figure: norm 15 x 7.40 = 111.00, credits 0,
    /// delta -111.00, nothing clipped. Red conditions: 15030-T/L-5 (membership ignored) credits the 7.4 and the
    /// norm is 162.80, so the credits and delta assertions fail.
    /// </summary>
    [Fact]
    public void OffSchemeDay_KeepsItsAbsenceLine_AndChangesNoFlexFigure()
    {
        var sick = new List<AbsenceEntry> { Absence(Jun3_2026, "SICK_DAY", 7.4m) };

        var core = OffSchemeJune(sick, []);
        var lines = AbsenceLines(Jun3_2026, null, sick);

        var offDay = core.FlexDays.Single(d => d.Day == Jun3_2026);
        Assert.Multiple(
            () => Assert.Equal([("SICK_DAY", 7.4m)], lines),
            () => Assert.False(offDay.OnFlexScheme),
            () => Assert.Equal(7.40m, offDay.Credits), // recorded for the record ...
            () => Assert.Equal(0m, core.Flex.AbsenceNormCredits), // ... and not added to flex
            () => Assert.Equal(111.00m, core.Flex.NormHours),
            () => Assert.Equal(-111.00m, core.Flex.Delta),
            () => Assert.Empty(core.ClippedAbsences));
    }

    // ===========================================================================================
    // Pin each of TASK-15030's accepted deviations: the refusals by name (R-D47)
    // ===========================================================================================

    private const string KindRefused =
        "A customary day needs Kind PAID_DAY_OFF with PaidMode GIVEN_TO_ALL or ON_REQUEST, or Kind CLOSURE_DAY.";
    private const string PartRefused =
        "A customary day needs a part of WHOLE_DAY, FROM_TIME with a clock time on a whole minute, or HOURS with hours of at least 0.";
    private const string BasisRefused =
        "The agreement configuration's PaidAbsenceCreditBasis must be PARAGRAPH_7_NR_2, OFFICE_HOURS or none, " +
        "and each office-hours window must start and end on whole minutes and end after it starts.";
    private const string WindowRefused =
        "A customary day from a clock time needs a well-formed office-hours window on its weekday.";
    private const string ListRefused = "CustomaryDays may not contain null or two entries for one day.";

    /// <summary>The refused customs of the table below, each on Friday 5 June 2026, a working day.</summary>
    public static TheoryData<string, string> RefusedCustoms => new()
    {
        { "paid-day-off-without-a-mode", KindRefused },
        { "unknown-kind", KindRefused },
        { "unknown-part", PartRefused },
        { "hours-without-hours", PartRefused },
        { "hours-below-zero", PartRefused },
        { "from-time-without-a-time", PartRefused },
        { "from-time-off-a-whole-minute", PartRefused },
        { "from-time-without-a-window", WindowRefused },
        { "from-time-with-a-window-ending-before-it-starts", WindowRefused },
        { "office-hours-window-ending-before-it-starts", BasisRefused },
        { "two-entries-for-one-day", ListRefused },
        { "a-null-entry", ListRefused },
    };

    private static (List<FrozenCustomaryDay> Customs, AgreementRuleConfig Config) RefusedCase(string name)
    {
        var plain = EngineConfigRequests.Config("HK", "OK26");
        var friday = WithOffice(plain, "OFFICE_HOURS", Window(DayOfWeek.Friday, 8, 0, 16, 0));
        // With no basis the day's planned hours never read the window, so the custom's own refusal is the one that fires;
        // under OFFICE_HOURS the planned hours read it first and refuse with the credit-basis sentence.
        var reversed = WithOffice(plain, null, Window(DayOfWeek.Friday, 16, 0, 8, 0));
        var reversedUnderOffice = WithOffice(plain, "OFFICE_HOURS", Window(DayOfWeek.Friday, 16, 0, 8, 0));
        FrozenCustomaryDay Day(string kind, string part, string? mode, string? from = null, decimal? hours = null) =>
            Custom(Jun5_2026, kind, part, mode, from, hours);

        return name switch
        {
            "paid-day-off-without-a-mode" => ([Day("PAID_DAY_OFF", "WHOLE_DAY", null)], friday),
            "unknown-kind" => ([Day("HALF_DAY_OFF", "WHOLE_DAY", "GIVEN_TO_ALL")], friday),
            "unknown-part" => ([Day("PAID_DAY_OFF", "QUARTER_DAY", "GIVEN_TO_ALL")], friday),
            "hours-without-hours" => ([Day("PAID_DAY_OFF", "HOURS", "GIVEN_TO_ALL")], friday),
            "hours-below-zero" => ([Day("PAID_DAY_OFF", "HOURS", "GIVEN_TO_ALL", hours: -1m)], friday),
            "from-time-without-a-time" => ([Day("PAID_DAY_OFF", "FROM_TIME", "GIVEN_TO_ALL")], friday),
            "from-time-off-a-whole-minute" =>
                ([new FrozenCustomaryDay(Jun5_2026, "PAID_DAY_OFF", "FROM_TIME", new TimeOnly(12, 0, 30), null, "GIVEN_TO_ALL")], friday),
            "from-time-without-a-window" => ([Day("PAID_DAY_OFF", "FROM_TIME", "GIVEN_TO_ALL", "12:00")], plain),
            "from-time-with-a-window-ending-before-it-starts" => ([Day("PAID_DAY_OFF", "FROM_TIME", "GIVEN_TO_ALL", "12:00")], reversed),
            "office-hours-window-ending-before-it-starts" => ([Day("PAID_DAY_OFF", "FROM_TIME", "GIVEN_TO_ALL", "12:00")], reversedUnderOffice),
            "two-entries-for-one-day" => ([WholeDay("GIVEN_TO_ALL"), WholeDay("ON_REQUEST")], friday),
            "a-null-entry" => ([null!], friday),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
        };
    }

    /// <summary>
    /// <b>Kind N</b> (TASK-15030's deviations 4 and 5, accepted at R-D47: the request-boundary validation of the
    /// customs list and the refusals of the day functions). Each unreadable custom is refused on the timeline entry
    /// point and on the absence entry point with its fixed, value-free sentence (an
    /// <see cref="AgreementConfigRefusedException"/>, which the routes answer 400; see
    /// <c>MonthlyCoreRouteTests</c>), by name: kind or mode (1), part (2), window (3), list (4). Red conditions: a
    /// core that skips the check credits a guessed figure or throws another type.
    /// </summary>
    [Theory]
    [MemberData(nameof(RefusedCustoms))]
    public void AnUnreadableCustomaryDay_IsRefusedByName_OnBothEntryPoints(string name, string sentence)
    {
        var (customs, config) = RefusedCase(name);
        var vacation = new List<AbsenceEntry> { Absence(Jun5_2026, "VACATION", 7.4m) };

        var viaTimeline = Assert.Throws<AgreementConfigRefusedException>(() =>
            new RuleRegistry().EvaluateTimeline(Request(
                Jun1_2026, Jun30_2026, [PieceOf(Jun5_2026, Jun5_2026, 1.0m, config)], [], vacation, customs)));
        var viaAbsence = Assert.Throws<AgreementConfigRefusedException>(() =>
            new RuleRegistry().EvaluateAbsenceRule(Profile("HK", "OK26"), vacation, Jun1_2026, Jun30_2026, config, [], customs));

        Assert.Multiple(
            () => Assert.Equal(sentence, viaTimeline.Message),
            () => Assert.Equal(sentence, viaAbsence.Message));
    }

    /// <summary>
    /// <b>Kind N</b> (deviation 5, accepted at R-D47). Customary days sent with no config and no entries are refused,
    /// never dropped silently: the request has no configuration, so it is refused with the config sentence (S1).
    /// S150 TASK-15093-T (R-D92): kind F, re-pinned and renamed (the refusal no longer names customary days: the
    /// route's one refusal for a missing configuration covers them). Red conditions: the request is answered and the
    /// customs are silently dropped, or a stored-hours answer is given (15093-T/L-7).
    /// </summary>
    [Fact]
    public void CustomaryDays_WithoutAConfigAndEntries_AreRefused()
    {
        var ex = Assert.Throws<AgreementConfigRefusedException>(() => new RuleRegistry().EvaluateAbsenceRule(
            Profile("HK", "OK26"), [Absence(Jun5_2026, "VACATION", 7.4m)], Jun1_2026, Jun30_2026, null, null,
            [WholeDay("GIVEN_TO_ALL")]));

        Assert.Equal("An agreement configuration is required.", ex.Message);
    }

    /// <summary>
    /// <b>Kind N</b> (members optional, R-D43). A request with no <c>CustomaryDays</c> and no
    /// <c>OnFlexScheme</c> reads as no customary day and everyone on the scheme (what payroll's unchanged request
    /// means until TASK-15043 sends them): the one-day fixture with a 7.4 h vacation credits 7.40 and its delta
    /// is 0.00; and an <c>OnFlexScheme</c> of null counts the piece's day. Red conditions: a core that reads null as off the
    /// scheme counts no day (norm 0).
    /// </summary>
    [Fact]
    public void AbsentCustomsAndMembership_ReadAsNoCustomAndOnTheScheme()
    {
        var vacation = new List<AbsenceEntry> { Absence(Jun5_2026, "VACATION", 7.4m) };

        var core = OneDay(Jun5_2026, null, absences: vacation);

        Assert.Multiple(
            () => Assert.True(Assert.Single(core.FlexDays).OnFlexScheme),
            () => Assert.Equal(7.40m, core.Flex.NormHours),
            () => Assert.Equal(7.40m, core.Flex.AbsenceNormCredits),
            () => Assert.Equal(0.00m, core.Flex.Delta));
    }
}
