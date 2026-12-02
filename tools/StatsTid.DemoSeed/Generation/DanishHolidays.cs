using System.Globalization;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Models;
using StatsTid.Tools.DemoSeed.Model;

namespace StatsTid.Tools.DemoSeed.Generation;

/// <summary>
/// The demo generator's view of the calendar: which days it registers work on.
///
/// <para><b>One authority.</b> The holidays are <see cref="DanishCalendar"/>'s (ADR-043 D9): the ten
/// søgnehelligdage, and Store Bededag on a date before 2024; Grundlovsdag is not one. The send check's
/// coverage step (<c>ApprovalEndpoints.ExecuteSendAsync</c>, step (5d)) reads the same calendar, so the
/// generator's expected workdays are the check's by construction, with no copy that can drift.</para>
///
/// <para><b>The one day rule</b> (<see cref="DemoWorkdayRule"/>): the demo works on a working day of the
/// calendar on which no whole paid custom given to everyone applies. The custom is chosen the way payroll
/// and the send check choose it, <see cref="CustomaryDayPrecedence.Select"/> over the person's own
/// organisation's customs (S150 R-D22). The send check counts such a day as covered, so the generator
/// leaves it empty; a closure day stays a working day (ADR-043 D9, D-12.P6).</para>
///
/// <para>Pure: no wall-clock, no RNG, no I/O, no shared state, safe inside the deterministic generator.</para>
/// </summary>
internal static class DanishHolidays
{
    /// <summary>Every holiday of <see cref="DanishCalendar"/> in <paramref name="year"/>, those on a weekend
    /// included (weekends are tested separately). A new set on each call.</summary>
    internal static HashSet<DateOnly> For(int year)
        => DanishCalendar.HolidaysIn(year).Select(h => h.Date).ToHashSet();

    /// <summary>True when <paramref name="date"/> is neither a weekend nor a holiday of
    /// <see cref="DanishCalendar"/>: the send check's "expected workday". Customs are not the calendar's;
    /// <see cref="DemoWorkdayRule"/> adds them.</summary>
    internal static bool IsExpectedWorkday(DateOnly date) => DanishCalendar.IsWorkingDay(date);

    /// <summary>
    /// The demo's one rule for a day it registers work on, for a person of <paramref name="orgId"/> under
    /// <paramref name="agreementCode"/>: an expected workday (<see cref="IsExpectedWorkday"/>) on which the custom
    /// <see cref="CustomaryDayPrecedence.Select"/> picks from that exact organisation's customs is not a whole paid
    /// day off given to everyone. Both the work builder (<see cref="AllocatedMonthBuilder.Fill"/>) and the move
    /// pass (<see cref="DemoGenerator.MoveOffDaysOff"/>) read it.
    /// </summary>
    internal static Func<DateOnly, bool> DemoWorkdayRule(
        IEnumerable<DemoCustomaryDay> customs, string orgId, string agreementCode)
    {
        var orgCustoms = customs
            .Where(c => string.Equals(c.OrgId, orgId, StringComparison.Ordinal))
            .Select(ToCustomaryDay)
            .ToList();
        return date => IsExpectedWorkday(date)
            && CustomaryDayPrecedence.Select(orgCustoms, agreementCode, date)
                is not { Kind: "PAID_DAY_OFF", Part: "WHOLE_DAY", PaidMode: "GIVEN_TO_ALL" };
    }

    /// <summary>Gregorian Easter Sunday, <see cref="DanishCalendar.ComputeEasterSunday"/>. Dates the demo's
    /// closure day (<see cref="ConfigStageSeed"/>).</summary>
    internal static DateOnly EasterSunday(int year) => DanishCalendar.ComputeEasterSunday(year);

    /// <summary>A demo custom as the precedence function reads it. The demo writes every custom for every
    /// agreement (<see cref="SqlEmitter"/> emits <c>agreement_code</c> NULL), open-ended and in force.</summary>
    private static CustomaryDay ToCustomaryDay(DemoCustomaryDay c) => new(
        AgreementCode: null,
        SingleDate: c.SingleDate is null ? null : DateOnly.Parse(c.SingleDate, CultureInfo.InvariantCulture),
        RecurringMonth: c.RecurringMonth,
        RecurringDay: c.RecurringDay,
        Kind: c.Kind,
        Part: c.Part,
        PartFromTime: null,
        PartHours: null,
        PaidMode: c.PaidMode,
        ValidFrom: DateOnly.Parse(c.ValidFrom, CultureInfo.InvariantCulture),
        ValidTo: null,
        IsVoided: false);
}
