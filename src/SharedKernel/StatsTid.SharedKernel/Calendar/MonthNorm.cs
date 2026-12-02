namespace StatsTid.SharedKernel.Calendar;

/// <summary>
/// The month's norm, the hours a person owes in a calendar month (ADR-043 D1; QUAL-226): the weekly hours
/// ÷ 5 for each weekday (7.4 h at 37 h) at the person's part-time fraction, minus the søgnehelligdage
/// that fall on a weekday.
///
/// <para>
/// <b>The rule.</b> Each working day (<see cref="DanishCalendar.IsWorkingDay"/>: a weekday that is not
/// a søgnehelligdag) carries <see cref="DayNorm.ForWeekday"/>, rounded to 2 decimals half to even
/// (ADR-043 provisional item 6); a weekend day or a søgnehelligdag carries 0. The month norm is the SUM
/// of those per-day amounts, never <c>weekly × fraction</c> computed once, so the Skema screen and the
/// payslip agree day by day. A holiday on a weekend lowers nothing: the day carried 0 already.
/// Example: June 2026 has 22 weekdays and no weekday holiday (5 June is not one), so a full-timer on
/// 37 h owes 22 × 7.40 = 162.80 h.
/// </para>
///
/// <para>
/// <b>Inputs per day.</b> The weekly hours and the fraction can change inside a month (a new fraction,
/// a new configuration), so they are inputs of each day, never of the month. A caller with a change on
/// the 15th sums two runs: <c>ForDays(1st, 14th, w, f1) + ForDays(15th, last, w, f2)</c>, or calls
/// <see cref="ForDay"/> with each day's own inputs. The inputs arrive already resolved for the day's
/// agreement and OK version; the calendar itself has no OK-version split (ADR-043 D9).
/// </para>
///
/// <para>
/// <b>Not the credit.</b> Paid absence never changes the norm (ADR-043 D1): what a day of paid absence
/// is credited is <see cref="PlannedHours"/>, a separate figure.
/// </para>
///
/// <para>Pure (ADR-002): no I/O, no clock, no ambient state.</para>
/// </summary>
public static class MonthNorm
{
    /// <summary>
    /// The norm <paramref name="day"/> carries: <see cref="DayNorm.ForWeekday"/> on a working day,
    /// 0 on a weekend day or a søgnehelligdag.
    /// </summary>
    public static decimal ForDay(DateOnly day, decimal weeklyHours, decimal partTimeFraction) =>
        DanishCalendar.IsWorkingDay(day) ? DayNorm.ForWeekday(weeklyHours, partTimeFraction) : 0m;

    /// <summary>
    /// The sum of <see cref="ForDay"/> over every day from <paramref name="from"/> to
    /// <paramref name="to"/>, both included, at one weekly figure and one fraction. A run that ends
    /// before it starts is empty and sums to 0. The loop counts day numbers, so a run ending on
    /// <see cref="DateOnly.MaxValue"/> never steps past it.
    /// </summary>
    public static decimal ForDays(DateOnly from, DateOnly to, decimal weeklyHours, decimal partTimeFraction)
    {
        var sum = 0m;
        for (var dayNumber = from.DayNumber; dayNumber <= to.DayNumber; dayNumber++)
            sum += ForDay(DateOnly.FromDayNumber(dayNumber), weeklyHours, partTimeFraction);
        return sum;
    }
}
