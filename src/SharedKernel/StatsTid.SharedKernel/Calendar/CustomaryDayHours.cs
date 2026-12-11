using StatsTid.SharedKernel.Models;

namespace StatsTid.SharedKernel.Calendar;

/// <summary>
/// The hours a paid customary day is worth on its day: the custom's claim on the day before
/// <see cref="DayAllocation"/> clips it to the day's room (ADR-043 D9; S150 R-D46). A paid day off is a
/// credit, never a cut in the norm, so this figure never touches <see cref="MonthNorm"/>. The figure is
/// provisional (ADR-043 provisional item 15): how a part day scales by the part-time fraction is an
/// expert question, and the scaling below is the labelled default until the expert answers.
///
/// <para><b>The rule, in order:</b></para>
/// <list type="number">
///   <item><description><b>A weekend day or a søgnehelligdag is 0</b>, whatever the part, and nothing is
///   refused (<see cref="DanishCalendar.IsWorkingDay"/>).</description></item>
///   <item><description><b><c>WHOLE_DAY</c></b> is the day's planned hours,
///   <see cref="PlannedHours.ForDay"/>.</description></item>
///   <item><description><b><c>HOURS</c></b> is the stated full-time hours times the fraction:
///   <c>Math.Round(hours × fraction, 2, MidpointRounding.ToEven)</c>. Example: 3.25 h at fraction 0.5 is
///   1.625, which rounds to 1.62.</description></item>
///   <item><description><b><c>FROM_TIME</c></b> is the part of the weekday's office-hours window after the
///   clock time, times the fraction: minutes = window end − max(window start, the time), never below 0,
///   and the hours are <c>Math.Round(minutes × fraction ÷ 60, 2, MidpointRounding.ToEven)</c>, rounded once
///   from whole minutes. A time before the window counts the whole window; a time at or after its end
///   gives 0. The window is read whenever the weekday has one, whatever the credit basis is. Example: from
///   12:00 with a 08:00–15:40 window is 220 minutes; at fraction 0.5 that is 1.8333…, so 1.83 (rounding
///   the hours first would give 1.84).</description></item>
/// </list>
///
/// <para>
/// <b>Refusals</b> (<see cref="ArgumentException"/>, naming the value), on a working day only, because a
/// weekend day or a søgnehelligdag answers 0 first: <c>FROM_TIME</c> on a weekday with no office-hours
/// window, or with a window that does not start and end on whole minutes and end after it starts
/// (parameter <c>officeHours</c>); <c>FROM_TIME</c> without a clock time on a whole minute
/// (<c>partFromTime</c>); <c>HOURS</c> without hours of at least 0 (<c>partHours</c>); any other part
/// (<c>part</c>); and whatever <see cref="PlannedHours.ForDay"/> refuses for <c>WHOLE_DAY</c>. The
/// customs editor refuses a part without its time or hours, and a time off a whole minute. Since S150
/// TASK-15051 it also refuses a clock-time custom whose office-hours window is missing, and the profile
/// editor refuses removing a window an active clock-time custom needs (RQ-g, both directions). This
/// refusal stays as the calculation's backstop for a state no writer produces: the month is refused
/// rather than credited a guessed figure. The engine
/// names the cause in its log; payroll answers its fixed refusal (R-6; S150 R-D53 Ruling 6).
/// </para>
///
/// <para>
/// <b>Not here.</b> Whether a custom is credited at all is the caller's: only a paid day off given to
/// everyone is (ADR-043 D9; an on-request entry and a closure day credit nothing). The inputs arrive
/// already resolved for the day's agreement, OK version and local profile; the calendar has no OK-version
/// split (ADR-043 D9). Pure (ADR-002): no I/O, no clock, no ambient state.
/// </para>
/// </summary>
public static class CustomaryDayHours
{
    private const string WholeDayPart = "WHOLE_DAY";
    private const string FromTimePart = "FROM_TIME";
    private const string HoursPart = "HOURS";
    private const decimal MinutesPerHour = 60m;

    /// <summary>
    /// The hours the custom on <paramref name="day"/> is worth (the class summary's rule).
    /// </summary>
    /// <param name="day">The date.</param>
    /// <param name="part"><c>WHOLE_DAY</c>, <c>FROM_TIME</c> or <c>HOURS</c>.</param>
    /// <param name="partFromTime">The clock time from which the day is off, for <c>FROM_TIME</c>.</param>
    /// <param name="partHours">The full-time hours, for <c>HOURS</c>.</param>
    /// <param name="weeklyHours">The weekly hours, for <c>WHOLE_DAY</c> (<see cref="PlannedHours.ForDay"/>).</param>
    /// <param name="partTimeFraction">The day's part-time fraction.</param>
    /// <param name="paidAbsenceCreditBasis">The credit basis, for <c>WHOLE_DAY</c>.</param>
    /// <param name="officeHours">The weekday windows; null when none are set.</param>
    /// <exception cref="ArgumentException">On a working day, as the class summary's refusals list.</exception>
    public static decimal ForDay(
        DateOnly day,
        string part,
        TimeOnly? partFromTime,
        decimal? partHours,
        decimal weeklyHours,
        decimal partTimeFraction,
        string? paidAbsenceCreditBasis,
        IReadOnlyList<OfficeHoursWindow>? officeHours)
    {
        if (!DanishCalendar.IsWorkingDay(day))
            return 0m;

        switch (part)
        {
            case WholeDayPart:
                return PlannedHours.ForDay(day, weeklyHours, partTimeFraction, paidAbsenceCreditBasis, officeHours);

            case HoursPart:
                if (partHours is not { } hours || hours < 0m)
                    throw new ArgumentException("A customary day of part HOURS needs hours of at least 0.", nameof(partHours));
                return Math.Round(hours * partTimeFraction, DayNorm.Decimals, MidpointRounding.ToEven);

            case FromTimePart:
                if (partFromTime is not { } from || from.Ticks % TimeSpan.TicksPerMinute != 0)
                    throw new ArgumentException(
                        "A customary day of part FROM_TIME needs a clock time on a whole minute.", nameof(partFromTime));

                var window = officeHours?.FirstOrDefault(w => w.Day == day.DayOfWeek)
                    ?? throw new ArgumentException(
                        $"A customary day of part FROM_TIME on a {day.DayOfWeek} needs that weekday's office-hours window.",
                        nameof(officeHours));
                if (window.Start.Ticks % TimeSpan.TicksPerMinute != 0
                    || window.End.Ticks % TimeSpan.TicksPerMinute != 0
                    || window.End <= window.Start)
                {
                    throw new ArgumentException(
                        $"The {window.Day} office-hours window must start and end on whole minutes and end after it starts.",
                        nameof(officeHours));
                }

                var minutes = Math.Max(0L, (window.End.Ticks - Math.Max(window.Start.Ticks, from.Ticks)) / TimeSpan.TicksPerMinute);
                return Math.Round(minutes * partTimeFraction / MinutesPerHour, DayNorm.Decimals, MidpointRounding.ToEven);

            default:
                throw new ArgumentException(
                    $"Unknown customary-day part '{part}': expected {WholeDayPart}, {FromTimePart} or {HoursPart}.",
                    nameof(part));
        }
    }
}
