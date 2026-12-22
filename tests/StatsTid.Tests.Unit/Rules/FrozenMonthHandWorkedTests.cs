using StatsTid.SharedKernel.Models;

namespace StatsTid.Tests.Unit.Rules;

/// <summary>
/// Thirteen of the frozen months, worked out by hand before the engine was run on them (QUAL-307, S152
/// AC-33). A captured answer proves a month is unchanged; these figures are checked against the rules
/// below. Some rest on a labelled default or on an engine convention rather than an agreement text, and
/// the month's comment says which. When a figure here fails, work it out again from the rule, and never
/// copy the engine's answer.
///
/// <para>
/// <b>The rules used.</b> ADR-043 D1: the norm is the calendar month's, the sum over working days of
/// round(37 × fraction ÷ 5, 2), half to even; a weekend day and a weekday public holiday carry 0.
/// D2: every hour above the norm is flex, hour for hour; a day of paid absence is credited its planned
/// hours, never more than planned minus worked; unpaid leave lowers the norm. D6: above a plus cap the
/// hours are forfeited, or paid 1:1 where agreed; a daily credit cap bounds the hours a day counts; a
/// manager's exception keeps the hours at the month end; a leaver's and a scheme-leaver's balance closes
/// to 0 on the last day, a positive one forfeited; who comes back starts from 0. D9: a paid customary day
/// given to everyone is credited, and does not change the norm.
/// </para>
///
/// <para>
/// <b>Red conditions</b> (mutation): DayNorm.ForWeekday rounding to 1 decimal fails 21;
/// removing 2. Pinsedag from DanishCalendar fails 01; an HOURS custom credited 0 fails 10; PlannedHours
/// ignoring the office-hours basis fails 11; a customary day's credit not limited by the room
/// left after work fails 11; no cap test at an exit fails 22; a day before the first
/// piece counted as covered fails 23. Each assertion is an exact figure.
/// </para>
/// </summary>
[Trait("S152", "GATE")]
public sealed class FrozenMonthHandWorkedTests
{
    private static DateOnly Sep(int day) => new(2026, 9, day);

    private static void AssertNorm(FrozenMonthAnswer a, decimal norm, decimal actual)
    {
        var row = a.Timeline.Core.Norm;
        Assert.Equal((norm, actual, actual - norm), (row.NormHoursTotal!.Value, row.ActualHoursTotal!.Value, row.Deviation!.Value));
    }

    private static void AssertFlex(
        FrozenMonthAnswer a, decimal worked, decimal credits, decimal norm, decimal delta, decimal closing)
    {
        var f = a.Timeline.Core.Flex;
        Assert.Equal((worked, credits, norm), (f.WorkedHours, f.AbsenceNormCredits, f.NormHours));
        Assert.Equal((delta, closing), (f.Delta, f.NewBalance));
    }

    private static (string, decimal, decimal, DateOnly)[] Lines(IEnumerable<CalculationLineItem> lines) =>
        lines.Select(l => (l.TimeType, l.Hours, l.Rate, l.Date)).ToArray();

    private static (DateOnly, string, decimal, decimal)[] Clipped(FrozenMonthAnswer a) =>
        a.Timeline.Core.ClippedAbsences.Select(c => (c.Date, c.AbsenceType, c.Stored, c.Credited)).ToArray();

    // What the system does today, not the rule: no overtime line (QUAL-BF-018) and no supplement line
    // (QUAL-BF-020) is produced before stage 2.
    private static void AssertNoOvertimeSupplementOrPayout(FrozenMonthAnswer a)
    {
        Assert.Empty(a.Timeline.Core.Overtime.LineItems);
        Assert.Empty(a.Supplement);
        Assert.Empty(a.Timeline.Core.FlexPayouts);
    }

    // June 2025: 21 weekdays, 2. Pinsedag Monday 9 June: 20 working days.
    // Norm 20 x 7.40 = 148.00. Worked 19 x 7.40 + 13.40 = 140.60 + 13.40 = 154.00. Flex +6.00.
    // ADR-043's own worked example.
    [Fact]
    public void Plain_Hk_June2025()
    {
        var a = FrozenMonthCases.Run(FrozenMonthCases.PlainHkJune2025());

        AssertNorm(a, 148.00m, 154.00m);
        AssertFlex(a, 154.00m, 0m, 148.00m, 6.00m, 6.00m);
        AssertNoOvertimeSupplementOrPayout(a);
        Assert.Empty(a.Absence);
    }

    // May 2026, fraction 0.811: a day is round(37 x 0.811 / 5 = 6.0014) = 6.00.
    // 21 weekdays, Kr. Himmelfart Thu 14 and 2. Pinsedag Mon 25: 19 working days. Norm 114.00.
    // Worked 18 x 6.00 = 108.00, plus 4.00 on the holiday 14 May = 112.00.
    // Sick 4 May stored at 0 hours: one day = 6.00 credited. Vacation on the holiday 25 May: planned 0,
    // so nothing is credited or paid and the stored 7.4 is named as clipped.
    // Engine convention: the norm row (norm against hours worked, without credits) stands beside flex.
    // Delta 112.00 + 6.00 - 114.00 = +4.00.
    [Fact]
    public void PartTime0811_HolidayMonth_May2026()
    {
        var a = FrozenMonthCases.Run(FrozenMonthCases.PartTimeHolidayMay2026());

        AssertNorm(a, 114.00m, 112.00m);
        AssertFlex(a, 112.00m, 6.00m, 114.00m, 4.00m, 4.00m);
        Assert.Equal(new[] { ("SICK_DAY", 6.00m, 1.0m, new DateOnly(2026, 5, 4)) }, Lines(a.Absence));
        Assert.Equal(new[] { (new DateOnly(2026, 5, 25), "VACATION", 7.4m, 0m) }, Clipped(a));
        AssertNoOvertimeSupplementOrPayout(a);
    }

    // June 2026: 22 weekdays, 5 June is not a public holiday: norm 22 x 7.40 = 162.80.
    // 5 June is a paid customary day, not worked: 7.40 credited. Worked 21 x 7.40 = 155.40.
    // Delta 155.40 + 7.40 - 162.80 = 0. The custom is a credit, never a pay line.
    [Fact]
    public void CustomaryDay_June2026()
    {
        var a = FrozenMonthCases.Run(FrozenMonthCases.CustomaryDayJune2026());

        AssertNorm(a, 162.80m, 155.40m);
        AssertFlex(a, 155.40m, 7.40m, 162.80m, 0m, 0m);
        Assert.Empty(a.Absence);
        AssertNoOvertimeSupplementOrPayout(a);
    }

    // Fraction 0.625: a day is round(37 x 0.625 / 5 = 4.625), half to even: 4.62. Norm 22 x 4.62 = 101.64.
    // Sick 1 Sep stored at 0 hours: one day = 4.62. Worked 21 x 5.00 = 105.00.
    // Delta 105.00 + 4.62 - 101.64 = +7.98.
    // Default: rounding half to even to 2 decimals is ADR-043 provisional item 6.
    [Fact]
    public void PartTime0625_HalfEvenDay_September2026()
    {
        var a = FrozenMonthCases.Run(FrozenMonthCases.PartTime0625HalfEvenSeptember2026());

        AssertNorm(a, 101.64m, 105.00m);
        AssertFlex(a, 105.00m, 4.62m, 101.64m, 7.98m, 7.98m);
        Assert.Equal(new[] { ("SICK_DAY", 4.62m, 1.0m, Sep(1)) }, Lines(a.Absence));
        AssertNoOvertimeSupplementOrPayout(a);
    }

    // December 2026, fraction 0.5: a day is 3.70. 23 weekdays less Christmas Day Fri 25: 22 working days
    // (24 and 31 are working days). Norm 22 x 3.70 = 81.40.
    // 24 Dec, not worked: the custom is 3.25 x 0.5 = 1.625, half to even 1.62. 31 Dec: vacation 3.7.
    // Worked 20 x 3.70 = 74.00. Delta 74.00 + 1.62 + 3.70 - 81.40 = -2.08.
    // Default: scaling an HOURS custom by the fraction is ADR-043 provisional item 15.
    [Fact]
    public void CustomaryHours_December2026()
    {
        var a = FrozenMonthCases.Run(FrozenMonthCases.ChristmasCustomaryHoursDecember2026());

        AssertNorm(a, 81.40m, 74.00m);
        AssertFlex(a, 74.00m, 5.32m, 81.40m, -2.08m, -2.08m);
        Assert.Equal(new[] { ("VACATION", 3.7m, 1.0m, new DateOnly(2026, 12, 31)) }, Lines(a.Absence));
        AssertNoOvertimeSupplementOrPayout(a);
    }

    // June 2026, fraction 0.5: 22 working days (5 June is one). Norm 22 x 3.70 = 81.40; office hours do
    // not change the norm. A day's planned hours are the window 460 minutes x 0.5 / 60 = 3.83.
    // 5 June: from 12:00 is 220 minutes x 0.5 / 60 = 1.83; 2.50 worked leaves room 3.83 - 2.50 = 1.33, so
    // only 1.33 counts (QUAL-BF-019).
    // 11 June: a care day is the whole day, 3.83, and is paid as 3.83.
    // Worked 20 x 3.70 + 2.50 = 76.50. Delta 76.50 + 1.33 + 3.83 - 81.40 = +0.26.
    // Default: window x fraction is ADR-043 provisional item 14.
    [Fact]
    public void OfficeHoursBasis_June2026()
    {
        var a = FrozenMonthCases.Run(FrozenMonthCases.OfficeHoursAndCustomFromTime());

        AssertNorm(a, 81.40m, 76.50m);
        AssertFlex(a, 76.50m, 5.16m, 81.40m, 0.26m, 0.26m);
        Assert.Equal(new[] { ("CARE_DAY", 3.83m, 1.0m, new DateOnly(2026, 6, 11)) }, Lines(a.Absence));
        Assert.Empty(Clipped(a));
        AssertNoOvertimeSupplementOrPayout(a);
    }

    // As 07 (delta +6.60, opening 1.40: balance 8.00), with a plus cap of 5 paid 1:1 and a manager's
    // exception. The exception is honoured by the month-end cap test only (ADR-043 D6, S150 note), so
    // the test before the exit pays 3.00 on 15 Sep; the 5.00 left is forfeited at the exit.
    // Default: forfeiting it is ADR-043 provisional item 8.
    [Fact]
    public void LeaverWithCapAndException_September2026()
    {
        var a = FrozenMonthCases.Run(FrozenMonthCases.LeaverWithCapAndExceptionSeptember2026());

        var f = a.Timeline.Core.Flex;
        AssertNorm(a, 81.40m, 88.00m);
        AssertFlex(a, 88.00m, 0m, 81.40m, 6.60m, 0m);
        Assert.Equal((3.00m, 3.00m, "PAID_1_1"), (f.CapRemovedHours!.Value, f.ExcessForPayout, f.CapState));
        Assert.Equal(new[] { ("FLEX_PAYOUT", 3.00m, 1.0m, Sep(15)) }, Lines(a.Timeline.Core.FlexPayouts));
        Assert.Equal(new[] { (Sep(15), "LEAVER", 5.00m) }, f.Exits.Select(e => (e.Date, e.Kind, e.Balance)).ToArray());
        Assert.Equal((5.00m, 0m), (f.ExitForfeitedHours!.Value, f.ExitDeficitHours!.Value));
    }

    // Employed 16-30 Sep: working days 16-18, 21-25, 28-30 = 11. Norm 81.40.
    // Worked 11 x 8.00 = 88.00; the 7.40 on 15 Sep is before employment and counts nowhere.
    // Delta +6.60, closing 6.60.
    [Fact]
    public void StartsMidMonth_September2026()
    {
        var a = FrozenMonthCases.Run(FrozenMonthCases.StartsMidMonthSeptember2026());

        AssertNorm(a, 81.40m, 88.00m);
        AssertFlex(a, 88.00m, 0m, 81.40m, 6.60m, 6.60m);
        AssertNoOvertimeSupplementOrPayout(a);
    }

    // September 2026: 22 working days, norm 162.80.
    // 7 Sep: 3.00 worked, vacation stored 7.4: at most 7.40 - 3.00 = 4.40 counts.
    // 8 Sep: unpaid leave 7.4, fits, lowers the norm by 7.40.
    // Worked 20 x 7.40 + 3.00 = 151.00. Effective norm 162.80 - 7.40 = 155.40.
    // Delta 151.00 + 4.40 - 155.40 = 0.
    // Default: the 4.40 bound is ADR-043 provisional item 7. Engine convention: unpaid leave produces a
    // pay line of its hours.
    [Fact]
    public void ReducedAbsence_September2026()
    {
        var a = FrozenMonthCases.Run(FrozenMonthCases.ReducedAbsenceSeptember2026());

        AssertNorm(a, 162.80m, 151.00m);
        AssertFlex(a, 151.00m, 4.40m, 155.40m, 0m, 0m);
        Assert.Equal(
            new[] { ("VACATION", 4.40m, 1.0m, Sep(7)), ("LEAVE_WITHOUT_PAY", 7.4m, 1.0m, Sep(8)) },
            Lines(a.Absence));
        Assert.Equal(new[] { (Sep(7), "VACATION", 7.4m, 4.40m) }, Clipped(a));
        AssertNoOvertimeSupplementOrPayout(a);
    }

    // 21 x 7.40 = 155.40 plus 15.00 on 9 Sep = 170.40 registered. Daily credit cap 13: 2.00 does not
    // count, 168.40 does. Delta 168.40 - 162.80 = +5.60. Opening 2.00 gives 7.60. Plus cap 5, paid 1:1:
    // 2.60 paid on the month's last day, closing 5.00.
    // Default: the daily cap is applied day by day (S150 refinement r3.1, Assumption 4).
    [Fact]
    public void DailyCap_AndCapPaidOut_September2026()
    {
        var a = FrozenMonthCases.Run(FrozenMonthCases.DailyCapAndCapPaidOutSeptember2026());

        var f = a.Timeline.Core.Flex;
        AssertNorm(a, 162.80m, 170.40m);
        AssertFlex(a, 168.40m, 0m, 162.80m, 5.60m, 5.00m);
        Assert.Equal(2.00m, f.DailyCapExcessHours);
        Assert.Equal((2.60m, 2.60m, "PAID_1_1"), (f.CapRemovedHours!.Value, f.ExcessForPayout, f.CapState));
        Assert.Equal(new[] { ("FLEX_PAYOUT", 2.60m, 1.0m, Sep(30)) }, Lines(a.Timeline.Core.FlexPayouts));
        Assert.Empty(a.Timeline.Core.Overtime.LineItems);
    }

    // Exactly the norm worked, opening 10.00, plus cap 5 with forfeiture, manager's exception:
    // nothing is removed, closing 10.00.
    [Fact]
    public void CapException_September2026()
    {
        var a = FrozenMonthCases.Run(FrozenMonthCases.CapExceptionSeptember2026());

        var f = a.Timeline.Core.Flex;
        AssertFlex(a, 162.80m, 0m, 162.80m, 0m, 10.00m);
        Assert.Equal((0m, "EXCEPTION"), (f.CapRemovedHours!.Value, f.CapState));
        AssertNoOvertimeSupplementOrPayout(a);
    }

    // Last day Tue 15 Sep: working days 1-4, 7-11, 14, 15 = 11. Norm 11 x 7.40 = 81.40.
    // Worked 11 x 8.00 = 88.00 (the entry on 16 Sep is after employment). Delta +6.60, opening 1.40
    // gives 8.00, forfeited at the exit, closing 0.
    // Default: forfeiting a leaver's positive balance is ADR-043 provisional item 8.
    [Fact]
    public void Leaver_September2026()
    {
        var a = FrozenMonthCases.Run(FrozenMonthCases.LeaverSeptember2026());

        var f = a.Timeline.Core.Flex;
        AssertNorm(a, 81.40m, 88.00m);
        AssertFlex(a, 88.00m, 0m, 81.40m, 6.60m, 0m);
        Assert.Equal(new[] { (Sep(15), "LEAVER", 8.00m) }, f.Exits.Select(e => (e.Date, e.Kind, e.Balance)).ToArray());
        Assert.Equal((8.00m, 0m), (f.ExitForfeitedHours!.Value, f.ExitDeficitHours!.Value));
        AssertNoOvertimeSupplementOrPayout(a);
    }

    // On flex 1-11 Sep, off 12-20, on again 21-30. Opening -1.00.
    // First stretch: 9 working days, 72.00 worked, norm 66.60: +5.40, balance 4.40, forfeited on 11 Sep.
    // Off week: 50.00 worked, counts for nothing in flex.
    // Second stretch: 8 working days, 56.00 worked, norm 59.20: -3.20 from 0, closing -3.20.
    // Flex sums: worked 128.00, norm 125.80, delta +2.20. Norm row: all days, 162.80 against 178.00.
    // Default: forfeiting the 4.40 at the exit is ADR-043 provisional item 8.
    [Fact]
    public void LeavesAndReentersFlex_September2026()
    {
        var a = FrozenMonthCases.Run(FrozenMonthCases.LeaveAndReenterFlexSeptember2026());

        var f = a.Timeline.Core.Flex;
        AssertNorm(a, 162.80m, 178.00m);
        AssertFlex(a, 128.00m, 0m, 125.80m, 2.20m, -3.20m);
        Assert.Equal(new[] { (Sep(11), "LEFT_SCHEME", 4.40m) }, f.Exits.Select(e => (e.Date, e.Kind, e.Balance)).ToArray());
        Assert.Equal((4.40m, 0m), (f.ExitForfeitedHours!.Value, f.ExitDeficitHours!.Value));
        AssertNoOvertimeSupplementOrPayout(a);
    }
}
