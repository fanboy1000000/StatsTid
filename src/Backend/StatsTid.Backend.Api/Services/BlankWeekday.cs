using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Exceptions;
using StatsTid.SharedKernel.Interfaces;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Backend.Api.Services;

/// <summary>
/// A blank weekday of a month being sent (QUAL-335): an expected workday with no recorded hours and no absence, which
/// no closure day or paid day off covers. A person may have a fixed day off, so a blank day warns and can be accepted,
/// unless <see cref="Reason"/> says why no click can help.
/// </summary>
/// <param name="Date">The day.</param>
/// <param name="Reason">Null when the day can be accepted, otherwise one of the constants here.</param>
/// <param name="HoursUnderNorm">What payroll's flex takes for the day, when the person is on the flex scheme: the
/// day's norm less the hours a part paid day off credits. 0 when the day cannot be accepted.</param>
internal sealed record BlankWeekday(DateOnly Date, string? Reason, decimal HoursUnderNorm)
{
    /// <summary>No employment record covers the day; payroll refuses the month.</summary>
    internal const string NoEmploymentRecord = "no-employment-record";

    /// <summary>No published agreement configuration is in force on the day; payroll refuses the month.</summary>
    internal const string NoAgreementConfiguration = "no-agreement-configuration";

    /// <summary>A paid day off counted by office hours, on a weekday with none set up; payroll refuses the month.</summary>
    internal const string NoOfficeHours = "no-office-hours";

    /// <summary>The day is after today: a month sent before it is over would lock days not yet lived.</summary>
    internal const string Ahead = "ahead";

    internal bool CanAccept => Reason is null;

    /// <summary>
    /// The blank ones among <paramref name="days"/>, in the order given: expected workdays with no recorded hours and
    /// no absence. A day the employee's customary day of the day covers (ADR-043 D9) is not blank:
    /// <list type="bullet">
    ///   <item><description>a whole-day closure day (RQ-h; S150 W2d-8): the institution is closed, flex covers
    ///   the day and its norm still counts (D-12.P6), so an empty day is no forgotten registration. A part-day
    ///   closure covers nothing: the open part of the day is an ordinary working morning;</description></item>
    ///   <item><description>a paid day off given to everyone whose hours on the day fill the day's planned hours
    ///   (D-12.P4, P5; S150 C-1): a whole-day one always, and an <c>HOURS</c> or <c>FROM_TIME</c> one when
    ///   <see cref="CustomOfTheDay.ValueOn"/>'s hours are at least the day's planned hours
    ///   (<see cref="ConsumptionCalculator.PlannedHoursOn"/>, the figure the Skema save's day bound and the month read
    ///   use) and those are above 0. Payroll credits such a day whole, so it leaves nothing to register.</description></item>
    /// </list>
    /// A part day that leaves room and an <c>ON_REQUEST</c> custom cover nothing.
    /// <para><b>The keys are payroll's</b> (S150 R-D30): each day's organisation and agreement come from
    /// the dated profile in force on it (ADR-040 D4), and the custom that counts is
    /// <see cref="CustomOfTheDay"/>'s, the Backend's one custom of the day (W2d-16): that exact
    /// organisation's rows (R-D22: a custom stored on a MAO reaches no one), voided rows skipped,
    /// <see cref="CustomaryDayPrecedence.Select"/>. Payroll freezes a piece's customs under the same keys
    /// with the same function (<c>PeriodCalculationService.ResolvePieceCustomsAsync</c>), so the send check,
    /// the Skema screen and pay pick the same custom for every day, across a transfer or an agreement
    /// change.</para>
    /// <para><b>The hours are payroll's too</b> (<c>MonthlyTimelineCore.EvaluateFlex</c>): the same shared functions
    /// over the day's own configuration and fraction, for a day with nothing worked.</para>
    /// <para><b>A failed configuration read is not a reason.</b> It propagates
    /// (<see cref="ConfigLookupUnavailableException"/>), and nothing is sent.</para>
    /// <para><b>No lock of its own.</b> The resolver, the customs and the configuration read on their own
    /// pooled connections, as the send's projection reads do. The profile, agreement-code, organisation and
    /// customs writers take this employee's <c>employee-</c> lock (a customs write takes it for every employee
    /// it covers), so the send's lock holds them off until the send commits. One customs read per
    /// organisation, and one configuration resolution per stretch of unchanged days.</para>
    /// </summary>
    internal static async Task<List<BlankWeekday>> FindAsync(
        string employeeId, IReadOnlyList<DateOnly> days, DateOnly today,
        IEmploymentProfileResolver profileResolver, CustomOfTheDay customOfTheDay,
        DailyNormCalculator dailyNormCalculator, CancellationToken ct)
    {
        var customs = customOfTheDay.OnPool();
        var blank = new List<BlankWeekday>();
        // shortcut(QUAL-BF-016): one dated-profile resolution (two reads) per day with nothing recorded, on pooled
        // connections while the send holds its employee- lock; upgrade when a month's send latency is
        // measured as a problem (one dated-record read over the month instead of one per day).
        foreach (var day in days)
        {
            EmploymentProfile? profile;
            try
            {
                profile = await profileResolver.GetByEmployeeIdAtAsync(employeeId, day, ct);
            }
            catch (EmployeeProfileNotFoundException)
            {
                // Discarded, not logged: its message carries the date, which can be an employment
                // date (ADR-040 D7; PeriodCalculationService.TryResolveDatedProfileAsync does the same).
                profile = null;
            }

            if (profile?.OrgId is not { } orgId)
            {
                blank.Add(new BlankWeekday(day, NoEmploymentRecord, 0m));
                continue;
            }

            // shortcut(QUAL-BF-017): a month already sent is not re-checked when a custom it relied on changes
            // afterwards (the customs write takes the employee- lock, so the two no longer overlap, but a later
            // withdrawal leaves the sent month as sent, and HR's worklist names only an exported month); upgrade when
            // such a month is flagged or re-checked on a customs change.
            var custom = await customs.SelectAsync(orgId, profile.AgreementCode, day, ct);
            if (custom is { Kind: "CLOSURE_DAY", Part: "WHOLE_DAY" }
                or { Kind: "PAID_DAY_OFF", PaidMode: "GIVEN_TO_ALL", Part: "WHOLE_DAY" })
                continue;

            AgreementRuleConfig config;
            try
            {
                config = await dailyNormCalculator.ResolveConfigAsync(
                    orgId, profile.AgreementCode, profile.Position, day, horizonEnd: days[^1], ct);
            }
            catch (NoConfigInForceException)
            {
                blank.Add(new BlankWeekday(day, NoAgreementConfiguration, 0m));
                continue;
            }

            var planned = ConsumptionCalculator.PlannedHoursOn(day, config, profile.PartTimeFraction);
            var value = CustomOfTheDay.ValueOn(day, custom, config, profile.PartTimeFraction);
            if (planned > 0m && value is { IsPaidDayOff: true, Hours: { } paidHours } && paidHours >= planned)
                continue;

            var reason = value is { IsPaidDayOff: true, Hours: null } ? NoOfficeHours
                : day > today ? Ahead
                : null;
            var credited = DayAllocation.Allocate(planned, worked: 0m, value.Credit, []).CustomCredited;
            blank.Add(new BlankWeekday(day, reason, reason is null
                ? MonthNorm.ForDay(day, config.WeeklyNormHours, profile.PartTimeFraction) - credited
                : 0m));
        }

        return blank;
    }

    /// <summary>
    /// The hours the days that can be accepted count under the norm. A day off the flex scheme counts nothing, as in
    /// payroll. Null when there is nothing to tell the sender: the total is 0 or less.
    /// </summary>
    internal static decimal? TotalUnderNorm(
        IReadOnlyList<BlankWeekday> days, IReadOnlyList<EmployeeHrFactsRow> hrFactsByStart)
    {
        var total = days
            .Where(day => day.CanAccept && FlexMembership.IsOnScheme(hrFactsByStart, day.Date))
            .Sum(day => day.HoursUnderNorm);
        return total > 0m ? total : null;
    }
}
