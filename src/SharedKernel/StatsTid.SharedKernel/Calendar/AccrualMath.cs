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
    /// <summary>
    /// Gross vacation days earned-to-date (<em>optjent</em>) within the current ferieår.
    ///
    /// Earning is linear-by-month on the ferieår: the annual quota accrues evenly across the
    /// 12 months of the ferieår, so VACATION (25 d) earns ≈ 2,08 d/md and SPECIAL_HOLIDAY
    /// (5 d) earns ≈ 0,42 d/md — both fall out of the generic <paramref name="annualQuota"/>.
    ///
    /// <para><b>Monthly basis (pinned, Q3 default — exact fractional, do NOT round here):</b>
    /// the number of <em>elapsed accrual months</em> is the count of whole month-boundaries
    /// crossed between the accrual start and <paramref name="asOf"/> (inclusive of the start
    /// month, exclusive of an unfinished month). Concretely
    /// <c>monthsElapsed = (asOf.Year*12 + asOf.Month) − (start.Year*12 + start.Month) + 1</c>,
    /// clamped to <c>[0, 12]</c>. Result =
    /// <c>annualQuota × monthsElapsed / 12</c> as an exact decimal. Rounding
    /// is a DISPLAY concern handled by callers — never rounded here. The day-count does not depend
    /// on the part-time fraction, so there is no such parameter (ADR-031).</para>
    ///
    /// <para><b>Accrual start (mid-ferieår hires):</b> accrual begins at
    /// <c>max(accrualYearStart, employmentStart)</c>. A null <paramref name="employmentStart"/>
    /// assumes a full ferieår (start at <paramref name="accrualYearStart"/>) — this deliberately
    /// does NOT fail-closed: a missing hire date must not wrongly deny already-earned vacation
    /// (opposite polarity from the S59 DOB age gate, which gates eligibility). An employment
    /// start AFTER <paramref name="asOf"/> yields zero earned.</para>
    ///
    /// <para><b>Accrual end (leavers — S137 / ADR-040 D9):</b> accrual stops at the last employed
    /// day. When <paramref name="employmentEnd"/> has a value and <paramref name="asOf"/> falls
    /// AFTER it, <paramref name="asOf"/> is clamped to <paramref name="employmentEnd"/> BEFORE the
    /// month arithmetic, so the running balance a leaver (or HR) sees stops rising at the leave
    /// date instead of accruing all the way to the ferieår end. The clamp lives HERE, inside the
    /// single-source math, never at a call site (the S61 single-source guard forbids call-site
    /// formula work). Idempotent by construction when <c>asOf &lt;= employmentEnd</c> — an in-window
    /// as-of is untouched, which is why the settlement rails that already valuate AT the end date
    /// (ADR-033) are unaffected when they opt in. A null <paramref name="employmentEnd"/> means
    /// open-ended employment. An
    /// <paramref name="employmentEnd"/> BEFORE the accrual start yields zero earned (nothing was
    /// earned in a ferieår the person had already left — the mirror of "start after asOf ⇒ 0").</para>
    /// </summary>
    /// <param name="entitlementType">The entitlement type (e.g. VACATION, SPECIAL_HOLIDAY). Not read:
    /// every type earns by the same formula.</param>
    /// <param name="annualQuota">Full annual entitlement in days (e.g. VACATION 25, SPECIAL_HOLIDAY 5).</param>
    /// <param name="accrualYearStart">First day of the accrual year (VACATION 1 Sep, SPECIAL_HOLIDAY 1 Jan).</param>
    /// <param name="employmentStart">HR-managed hire date; null ⇒ full-ferieår assumption.</param>
    /// <param name="asOf">The consumption as-of date (absence date / month-end). Never wall-clock.</param>
    /// <param name="employmentEnd">HR-managed LAST employed day (INCLUSIVE, ADR-040 D1); null ⇒
    /// open-ended (no end-cap). Required, so that a caller without a leaving date says so.</param>
    /// <returns>Exact fractional days earned so far in the ferieår (never negative).</returns>
    public static decimal EarnedToDate(
        string entitlementType,
        decimal annualQuota,
        DateOnly accrualYearStart,
        DateOnly? employmentStart,
        DateOnly asOf,
        DateOnly? employmentEnd)
    {
        // S137 / ADR-040 D9 — end-cap: nothing accrues after the last employed day. Clamp the
        // as-of to the spell end BEFORE counting months; a null end is open-ended (no-op).
        if (employmentEnd.HasValue && asOf > employmentEnd.Value)
        {
            asOf = employmentEnd.Value;
        }

        // Accrual begins at the later of ferieår start and employment start.
        var accrualStart = accrualYearStart;
        if (employmentStart.HasValue && employmentStart.Value > accrualStart)
        {
            accrualStart = employmentStart.Value;
        }

        // Whole accrual months crossed, inclusive of the start month. Before the accrual
        // start (asOf earlier than the start month) ⇒ 0; clamped to a full ferieår (12).
        var monthsElapsed = MonthIndex(asOf) - MonthIndex(accrualStart) + 1;
        if (monthsElapsed <= 0)
        {
            return 0m;
        }
        if (monthsElapsed > 12)
        {
            monthsElapsed = 12;
        }

        // Exact fractional — no rounding here (round only for display, elsewhere).
        return annualQuota * monthsElapsed / 12m;
    }

    /// <summary>Absolute month ordinal so month arithmetic crosses year boundaries cleanly.</summary>
    private static int MonthIndex(DateOnly date) => date.Year * 12 + date.Month;
}
