namespace StatsTid.SharedKernel.Calendar;

/// <summary>
/// Pure calendar math for Danish monthly vacation accrual (Ferieloven
/// <em>samtidighedsferie</em>, ADR-030 — the ADR-021 D6 MONTHLY_ACCRUAL model).
///
/// <para>Single source of truth: every caller delegates here and the math exists in exactly one
/// place. It lives in SharedKernel because the Backend may not reference the RuleEngine assembly
/// (PAT-005 makes that boundary HTTP-only; same rationale as <see cref="OkVersionResolver"/>).</para>
///
/// <para>Determinism (priority #2/#4): every input is passed explicitly — there is NO I/O,
/// NO wall-clock (<c>DateTime.Now</c>/<c>DateOnly.FromDateTime(DateTime.Today)</c>), and
/// NO mutable state. The result is a pure function of its arguments, so replay/re-derivation
/// is stable by construction (ADR-002).</para>
/// </summary>
public static class AccrualMath
{
    private const string VacationType = "VACATION";

    /// <summary>
    /// Days earned (<em>optjent</em>) in one earning year, up to <paramref name="asOf"/>, from the days
    /// the person was employed in each of the year's twelve months.
    ///
    /// <para><b>The rule</b> (the state's rates for part months; owner ruling, QUAL-308 and QUAL-360):</para>
    /// <list type="bullet">
    ///   <item>VACATION: 2,08 for a whole month, else 0,07 for each calendar day, at most 2,08.</item>
    ///   <item>Every other type: 0,42 for a whole month, else 0,42 × days ÷ days in the month.</item>
    ///   <item>Twelve whole months are exactly the quota, and the sum never exceeds it.</item>
    ///   <item>A month counts when it has ended: on its last day, or for a leaver on the last employed day.</item>
    ///   <item>Only the twelve months from <paramref name="accrualYearStart"/> count, however late
    ///     <paramref name="asOf"/> is.</item>
    ///   <item>The sum is rounded once, here, to two decimals (ties to even), so that the screens, the
    ///     booking limit and the settlement cannot differ. Callers do not round, scale or cap it.</item>
    /// </list>
    ///
    /// <para><b>Another quota:</b> the rates belong to a quota of 25 (VACATION) and 5 (the others). For
    /// another quota they follow in proportion. That is a DEFAULT, not law: no agreement has another
    /// quota today, and no source says what would apply.</para>
    ///
    /// <para><b>Hire date:</b> days before <paramref name="employmentStart"/> earn nothing. A null hire
    /// date counts from the year's start: it deliberately does NOT fail closed, because a missing hire
    /// date must not deny vacation already earned (ADR-030 D6).</para>
    ///
    /// <para><b>Last day (ADR-040 D9):</b> days after <paramref name="employmentEnd"/> earn nothing. Null
    /// means open-ended employment.</para>
    ///
    /// <para><b>One period of employment:</b> there is one hire date and one last day. A person who left
    /// and came back within the year is not two periods here (ADR-040 D1).</para>
    ///
    /// <para>The day-count does not depend on the part-time fraction, so there is no such parameter
    /// (ADR-031).</para>
    /// </summary>
    /// <param name="entitlementType">The entitlement type; it decides how a part month is counted.</param>
    /// <param name="annualQuota">Full annual entitlement in days (VACATION 25, SPECIAL_HOLIDAY 5).</param>
    /// <param name="accrualYearStart">First day of the earning year (VACATION 1 Sep, SPECIAL_HOLIDAY 1 Jan).</param>
    /// <param name="employmentStart">HR-managed hire date; null ⇒ the whole year is assumed.</param>
    /// <param name="asOf">The date read (absence date / month-end). Never wall-clock.</param>
    /// <param name="employmentEnd">HR-managed LAST employed day (INCLUSIVE, ADR-040 D1); null ⇒
    /// open-ended. Required, so that a caller without a leaving date says so.</param>
    /// <returns>Days earned, rounded to two decimals (never negative, never above the quota).</returns>
    public static decimal EarnedToDate(
        string entitlementType,
        decimal annualQuota,
        DateOnly accrualYearStart,
        DateOnly? employmentStart,
        DateOnly asOf,
        DateOnly? employmentEnd)
    {
        var isVacation = string.Equals(entitlementType, VacationType, StringComparison.Ordinal);
        var earned = 0m;
        var wholeMonths = 0;

        foreach (var (firstDay, lastDay) in CreditedMonths(accrualYearStart, employmentStart, asOf, employmentEnd))
        {
            var days = lastDay.DayNumber - firstDay.DayNumber + 1;
            var daysInMonth = DateTime.DaysInMonth(firstDay.Year, firstDay.Month);
            var isWholeMonth = days == daysInMonth;
            if (isWholeMonth)
            {
                wholeMonths++;
            }

            // "Whole month" is tested first: 28 days × 0,07 would give a whole February 1,96.
            // Multiply before dividing, so that no digit is lost before the one rounding below.
            earned += isVacation
                ? (isWholeMonth ? 2.08m : Math.Min(0.07m * days, 2.08m)) * annualQuota / 25m
                : 0.42m * days * annualQuota / (5m * daysInMonth);
        }

        if (wholeMonths == 12)
        {
            earned = annualQuota;
        }

        return Math.Round(Math.Min(earned, annualQuota), 2, MidpointRounding.ToEven);
    }

    /// <summary>
    /// The date to show beside <see cref="EarnedToDate"/>: everything earned in the earning year up to this
    /// date is in the number. Null when nothing is credited.
    ///
    /// <para>It is the end of the last month that counts and in which the person was employed. Once the last
    /// employed day is reached it is <paramref name="asOf"/> instead, because the answer goes to employees and
    /// leaders, who may not be shown an employment date (ADR-040 D7).</para>
    /// </summary>
    public static DateOnly? EarnedThrough(
        DateOnly accrualYearStart,
        DateOnly? employmentStart,
        DateOnly asOf,
        DateOnly? employmentEnd)
    {
        DateOnly? lastCredited = null;
        foreach (var (_, lastDay) in CreditedMonths(accrualYearStart, employmentStart, asOf, employmentEnd))
        {
            lastCredited = lastDay;
        }

        return lastCredited is not null && employmentEnd <= asOf ? asOf : lastCredited;
    }

    /// <summary>The first and last day credited in each month of the earning year that gives any.</summary>
    private static IEnumerable<(DateOnly FirstDay, DateOnly LastDay)> CreditedMonths(
        DateOnly accrualYearStart, DateOnly? employmentStart, DateOnly asOf, DateOnly? employmentEnd)
    {
        for (var i = 0; i < 12; i++)
        {
            var monthStart = accrualYearStart.AddMonths(i);
            var monthEnd = monthStart.AddMonths(1).AddDays(-1);

            var firstDay = employmentStart > monthStart ? employmentStart.Value : monthStart;
            var lastEmployedDay = employmentEnd < monthEnd ? employmentEnd.Value : monthEnd;
            if (LastDayCounted(lastEmployedDay, asOf) is { } lastDay && lastDay >= firstDay)
            {
                yield return (firstDay, lastDay);
            }
        }
    }

    /// <summary>
    /// The last day that counts in a month, or null when the month does not count yet. This is the only
    /// place that decides when a month is earned: when <paramref name="asOf"/> has reached the last day the
    /// person is employed in it, the month's end when no leaving date falls in it
    /// (docs/references/vacation-earning-moment-research.md).
    /// </summary>
    private static DateOnly? LastDayCounted(DateOnly lastEmployedDay, DateOnly asOf) =>
        asOf < lastEmployedDay ? null : lastEmployedDay;
}
