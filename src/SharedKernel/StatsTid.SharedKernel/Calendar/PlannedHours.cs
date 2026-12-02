using System.Globalization;
using StatsTid.SharedKernel.Models;

namespace StatsTid.SharedKernel.Calendar;

/// <summary>
/// A day's planned hours: what one day of paid absence (a sick day, a holiday day, a care day …) is
/// credited, read by the credit, the Skema absence cap and the vacation divisor alike (ADR-043 D2,
/// "one served planned-hours figure"). Statens arbejdstidsaftale § 7 nr. 2 credits such a day with the
/// hours the person should have worked that day.
///
/// <para><b>The rule, in order:</b></para>
/// <list type="number">
///   <item><description><b>A weekend day or a søgnehelligdag is 0</b>, before anything else, office
///   hours or not (<see cref="DanishCalendar.IsWorkingDay"/>).</description></item>
///   <item><description><b>The credit basis is the switch</b> (the local profile's
///   <c>paid_absence_credit_basis</c>, <see cref="AgreementRuleConfig.PaidAbsenceCreditBasis"/>). Null
///   (not set) or <c>PARAGRAPH_7_NR_2</c> gives § 7 nr. 2, <see cref="DayNorm.ForWeekday"/>, even when
///   office-hours windows are set.</description></item>
///   <item><description><b>Under <c>OFFICE_HOURS</c>, a weekday with a window</b> is the window scaled by
///   the part-time fraction: <c>Math.Round(windowMinutes × fraction ÷ 60, 2, MidpointRounding.ToEven)</c>,
///   rounded once from the window's whole minutes, never from its hours rounded first. The fraction is the
///   one <see cref="DayNorm"/> takes, applied as given; the weekly hours are not read on this path. So a
///   day of paid absence is never worth more than the person's own share of the day. The scaling is
///   provisional (ADR-043 provisional item 14). Example: 08:00–15:30 is 450 minutes; at fraction 0.5 it is
///   450 × 0.5 ÷ 60 = 3.75 h.</description></item>
///   <item><description><b>Under <c>OFFICE_HOURS</c>, a weekday with no window</b>, or every weekday when
///   no windows are set, is § 7 nr. 2, <see cref="DayNorm.ForWeekday"/>. A missing window is never a
///   refusal: an office closed on Fridays is a valid profile (ADR-043 D2; the profile validator's
///   at-least-one-window rule).</description></item>
/// </list>
///
/// <para>
/// <b>Refusals.</b> Any other basis value is refused by name (<see cref="ArgumentException"/>), never
/// read as § 7 nr. 2. Because a weekend day or a søgnehelligdag answers 0 first, an unknown basis is
/// refused on a working day only. A window whose start or end is not on a whole minute, or that does
/// not end after it starts, is refused by name too: the profile save refuses both and the database
/// CHECK an inverted window, and a wrapped or off-minute window would credit a wrong figure without a
/// trace.
/// </para>
///
/// <para>
/// <b>Not here.</b> A customary day's credit is a separate input of <see cref="DayAllocation"/>; the
/// month's norm is <see cref="MonthNorm"/>, which paid absence never changes (ADR-043 D1). The inputs
/// arrive already resolved for the day's agreement and OK version; the calendar has no OK-version split
/// (ADR-043 D9). Pure (ADR-002): no I/O, no clock, no ambient state.
/// </para>
/// </summary>
public static class PlannedHours
{
    private const string Paragraph7Nr2Basis = "PARAGRAPH_7_NR_2";
    private const string OfficeHoursBasis = "OFFICE_HOURS";
    private const decimal MinutesPerHour = 60m;

    /// <summary>
    /// The planned hours of <paramref name="day"/> (the class summary's rule).
    /// </summary>
    /// <param name="day">The date.</param>
    /// <param name="weeklyHours">The weekly hours § 7 nr. 2 reads (<see cref="DayNorm.ForWeekday"/>).</param>
    /// <param name="partTimeFraction">The day's part-time fraction.</param>
    /// <param name="paidAbsenceCreditBasis">Null, <c>PARAGRAPH_7_NR_2</c> or <c>OFFICE_HOURS</c>.</param>
    /// <param name="officeHours">The weekday windows; null when none are set.</param>
    /// <exception cref="ArgumentException">On a working day: <paramref name="paidAbsenceCreditBasis"/> is
    /// another value, or under <c>OFFICE_HOURS</c> the day's window has a start or end off a whole minute
    /// or does not end after it starts.</exception>
    public static decimal ForDay(
        DateOnly day,
        decimal weeklyHours,
        decimal partTimeFraction,
        string? paidAbsenceCreditBasis,
        IReadOnlyList<OfficeHoursWindow>? officeHours)
    {
        if (!DanishCalendar.IsWorkingDay(day))
            return 0m;

        switch (paidAbsenceCreditBasis)
        {
            case null:
            case Paragraph7Nr2Basis:
                return DayNorm.ForWeekday(weeklyHours, partTimeFraction);

            case OfficeHoursBasis:
                var window = officeHours?.FirstOrDefault(w => w.Day == day.DayOfWeek);
                return window is null
                    ? DayNorm.ForWeekday(weeklyHours, partTimeFraction)
                    : Math.Round(
                        WindowMinutes(window) * partTimeFraction / MinutesPerHour,
                        DayNorm.Decimals,
                        MidpointRounding.ToEven);

            default:
                throw new ArgumentException(
                    $"Unknown paid-absence credit basis '{paidAbsenceCreditBasis}': expected " +
                    $"{Paragraph7Nr2Basis}, {OfficeHoursBasis} or none.",
                    nameof(paidAbsenceCreditBasis));
        }
    }

    /// <summary>
    /// The window's length in whole minutes. Refused unless its start and its end each fall on a whole
    /// minute (no seconds, no fractions of a second) and it ends after it starts.
    /// </summary>
    private static long WindowMinutes(OfficeHoursWindow window)
    {
        if (window.Start.Ticks % TimeSpan.TicksPerMinute != 0
            || window.End.Ticks % TimeSpan.TicksPerMinute != 0
            || window.End <= window.Start)
        {
            throw new ArgumentException(
                $"The {window.Day} office-hours window " +
                $"{window.Start.ToString("HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture)}-" +
                $"{window.End.ToString("HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture)} " +
                "must start and end on whole minutes and end after it starts.",
                "officeHours");
        }

        return (window.End.Ticks - window.Start.Ticks) / TimeSpan.TicksPerMinute;
    }
}
