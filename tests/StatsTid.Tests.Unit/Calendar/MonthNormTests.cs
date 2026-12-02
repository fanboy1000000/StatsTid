using StatsTid.SharedKernel.Calendar;

namespace StatsTid.Tests.Unit.Calendar;

/// <summary>
/// S150 TASK-15021-T (AC-2.1): pins for <c>MonthNorm</c>, a month's norm = 7.40 h per working day at
/// weekly hours 37 and fraction 1.0, holidays on a weekday left out, holidays on a weekend subtracting
/// nothing (ADR-043 D1, D9). Every expected value is derived by hand in its comment.
///
/// <para><b>Kind N</b> (names <c>MonthNorm.ForDays</c>, created by TASK-15021). <b>Red conditions</b>:
/// M-21 (the calendar keeps Grundlovsdag) turns <see cref="June2026"/> red (155.40, not 162.80); M-22 (the
/// norm also subtracts a weekend holiday) turns <see cref="December2027"/> red (155.40, not 170.20).</para>
/// </summary>
public class MonthNormTests
{
    private static decimal Month(int y, int m, decimal weekly = 37m, decimal fraction = 1.0m) =>
        MonthNorm.ForDays(new DateOnly(y, m, 1), new DateOnly(y, m, DateTime.DaysInMonth(y, m)), weekly, fraction);

    [Fact]
    public void June2026()
    {
        // 1 June is a Monday: 22 weekdays; Friday 5 June is not a holiday. 22 x 7.40 = 162.80. (M-21's red: with 5 June a holiday, 21 x 7.40 = 155.40.)
        Assert.Equal(162.80m, Month(2026, 6));
    }

    [Fact]
    public void June2025()
    {
        // 1 June is a Sunday: 21 weekdays; Monday 9 June (2. Pinsedag) is a holiday; Thursday 5 June counts. 20 x 7.40 = 148.00.
        Assert.Equal(148.00m, Month(2025, 6));
    }

    [Fact]
    public void March2026()
    {
        // 1 March is a Sunday: 22 weekdays, no holiday. 22 x 7.40 = 162.80.
        Assert.Equal(162.80m, Month(2026, 3));
    }

    [Fact]
    public void April2026()
    {
        // 22 weekdays minus Thursday 2, Friday 3 and Monday 6 April = 19 x 7.40 = 140.60. (Easter Sunday 5 April is a weekend.)
        Assert.Equal(140.60m, Month(2026, 4));
    }

    [Fact]
    public void December2027()
    {
        // 1 December is a Wednesday: 23 weekdays x 7.40 = 170.20. 25 December is a Saturday and 26 a Sunday: nothing subtracted. (M-22's red.)
        Assert.Equal(170.20m, Month(2027, 12));
    }

    [Fact]
    public void June2026_PartTimeHalf()
    {
        // Per weekday round(37 x 0.5 / 5, 2) = 3.70; 22 x 3.70 = 81.40.
        Assert.Equal(81.40m, Month(2026, 6, 37m, 0.5m));
    }

    [Fact]
    public void June2026_MidMonthFractionChange()
    {
        // 1-14 June at 1.0: weekdays 1-5, 8-12 = 10 x 7.40 = 74.00. 15-30 June at 0.811: weekdays 15-19, 22-26, 29, 30 = 12;
        // per day round(37 x 0.811 / 5, 2) = round(6.0014, 2) = 6.00 (DayNorm's worked example); 12 x 6.00 = 72.00. Total 146.00.
        var total = MonthNorm.ForDays(new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 14), 37m, 1.0m)
                  + MonthNorm.ForDays(new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 30), 37m, 0.811m);
        Assert.Equal(146.00m, total);
    }

    [Fact]
    public void ForDay_HolidayAndWeekendAreZero_OrdinaryWeekdayIsTheDayNorm()
    {
        Assert.Equal(0m, MonthNorm.ForDay(new DateOnly(2026, 4, 2), 37m, 1.0m));  // Skaertorsdag
        Assert.Equal(0m, MonthNorm.ForDay(new DateOnly(2026, 6, 6), 37m, 1.0m));  // Saturday
        Assert.Equal(7.40m, MonthNorm.ForDay(new DateOnly(2026, 6, 5), 37m, 1.0m));
    }

    [Fact]
    public void ForDays_EndBeforeStart_IsZero() =>
        Assert.Equal(0m, MonthNorm.ForDays(new DateOnly(2026, 6, 10), new DateOnly(2026, 6, 1), 37m, 1.0m));
}
