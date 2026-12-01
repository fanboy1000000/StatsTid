namespace StatsTid.SharedKernel.Models;

/// <summary>
/// How one absence day moves the flex balance. Every code in <see cref="AbsenceTypes"/> has
/// exactly one effect, recorded in <see cref="AbsenceClassification"/>.
///
/// <para>
/// <b>The zero value is <see cref="Neutral"/>, deliberately (S147 tidy item 15, TASK-14723).</b>
/// An enum's <c>default</c> is its zero value, so whichever member is zero is what an unset
/// field or a forgotten entry silently carries. Before the tidy pass that was <see cref="Credit"/>
/// (declared first, numbered implicitly), so a slip would have counted as flex credit and
/// overstated the balance: it failed open. Neutral counts as neither credit nor reduction, the
/// same treatment a code outside the vocabulary already gets (<see cref="AbsenceClassification.TryGetEffect"/>
/// returns false), so a slip now fails safe. Every member is numbered explicitly so a reorder
/// cannot move the zero value again. No reader depends on the numbers: every reader compares
/// by member name, and the effect is never serialized, stored or served (RR-4), so the
/// renumbering changes no engine output.
/// </para>
/// </summary>
public enum AbsenceNormEffect
{
    /// <summary>
    /// The absence moves neither worked time nor the norm. No code is neutral since S147
    /// (RR-4); the value keeps the classification total should a future code need it, and it is
    /// the fail-safe zero value (see the enum's summary).
    /// </summary>
    Neutral = 0,

    /// <summary>
    /// The absence's hours count as performed working time: they are credited toward the norm,
    /// so a whole day of it leaves flex unchanged (paid absence; Statens arbejdstidsaftale
    /// § 7 nr. 2).
    /// </summary>
    Credit = 1,

    /// <summary>
    /// The absence's hours lower the norm instead (unpaid leave): the day is not owed, and it is
    /// not credited either.
    /// </summary>
    Reduction = 2,
}

/// <summary>
/// S147 / TASK-14708 (QUAL-231, T3a with T3b folded in) — the ONE classification of absence
/// codes: each code in the <see cref="AbsenceTypes"/> vocabulary is exactly one of credit,
/// reduction or neutral, here and nowhere else.
///
/// <para>
/// <b>Why it lives in SharedKernel.</b> Two readers need the same set. The Rule Engine's
/// <c>AbsenceRule</c> credits or reduces by it; the Backend's Skema save refuses (422) a code
/// that is not in it. The Backend may reach the Rule Engine only over HTTP
/// (docs/ARCHITECTURE.md hard rule 2), so the set cannot live in the engine. Nothing here is
/// served to the screen (RR-4): with <see cref="AbsenceTypes.SickDay"/> credited, every code is
/// credit or reduction, which is exactly the screen's own day formula (worked + absence − norm).
/// </para>
///
/// <para>
/// <b>What it decides, and what it does not.</b> It decides WHETHER a code counts, and the order a
/// day's codes share the day in (<see cref="QuotaTypes"/>, <see cref="FullDayOnlyTypes"/>). HOW MUCH
/// it counts is <see cref="Calendar.DayAllocation"/>: the stored hours, bounded so that a day's
/// absence counts at most the day's planned hours (<c>DayNorm</c>, the "planned hours" of § 7 nr. 2;
/// RR-2) minus the hours worked (QUAL-284; ADR-043 D2). So a whole sick day credits the day's norm,
/// and a partial sick day (hours worked plus the day's remaining hours registered as sick) also
/// closes with a delta of 0 (RR-3).
/// </para>
///
/// <para>
/// <b>OK versions.</b> The classification has no OK-version split, deliberately: the source
/// text, Statens arbejdstidsaftale § 7 nr. 2 and its remark, is identical in the OK24 text
/// (Medst. 014-21 / CIR1H 9551) and the OK26 text (Medst. 022-26), verified token by token
/// (docs/references/sick-day-credit-and-agreement-texts-research.md, R1-1). A future version
/// that changes it would add the split here.
/// </para>
///
/// <para>
/// <b>Pure.</b> Static, immutable data; no I/O, no clock. A duplicate code fails type
/// initialisation (the <see cref="ByCode"/> build throws), so a copy-paste slip cannot give one
/// code two effects.
/// </para>
/// </summary>
public static class AbsenceClassification
{
    /// <summary>
    /// Every vocabulary code with its effect, in the order of <see cref="AbsenceTypes"/>.
    /// </summary>
    public static readonly IReadOnlyList<KeyValuePair<string, AbsenceNormEffect>> InDeclarationOrder =
    [
        // ── Own sickness: CREDIT for every agreement StatsTid encodes (S147, RR-1). ──
        // Source split:
        //  • HK and PROSA — SOURCED. Statens arbejdstidsaftale § 7 nr. 2: "Dage med ret til fravær
        //    med løn medregnes med det antal timer, den ansatte skulle have arbejdet den
        //    pågældende dag. Hvis der ikke er fastsat noget timetal for den pågældende dag,
        //    medregnes for fuldtidsansatte 7,4 timer og for ansatte på deltid eller plustid et
        //    forholdsmæssigt timetal." Its remark: "Fravær med ret til løn er fx sygedage, …"
        //    (Medst. 022-26 = 014-21). HK is under that agreement by 087-25 § 38; PROSA by its
        //    organisation agreement § 12 (019-26; OK24 079-25).
        //  • AC-agreement staff — a LABELLED DEFAULT BY ANALOGY, not a sourced rule. No central
        //    AC text sets the credit (PAV 19.3.4: "Arbejdstid som begreb er ikke nærmere
        //    fastlagt"); PAV 19.5.9 requires sick days to be counted into the flex account, and
        //    the amount is the local flex agreement's. The HK/PROSA rule is applied as the
        //    default: owner ruling D-8b (Q-1) = (a), 2026-10-29. A local agreement may set
        //    another rule (022-26 § 3); that per-institution parameter is S148's.
        new(AbsenceTypes.SickDay, AbsenceNormEffect.Credit),

        // ── Paid holiday: CREDIT (§ 7 nr. 2's remark names "feriedage"). Unchanged from pre-S147.
        new(AbsenceTypes.Vacation, AbsenceNormEffect.Credit),

        // ── Omsorgsdage, paid leave: CREDIT (§ 7 nr. 2's remark: "tjenestefrihed med løn").
        //    Unchanged from pre-S147.
        new(AbsenceTypes.CareDay, AbsenceNormEffect.Credit),

        // ── A child's 1st, 2nd and 3rd sick day, and the call-home day: CREDIT. The leave is paid
        //    as during sickness (029-24, 021-26 and 020-26 § 14 stk. 2; CIR1H 9333 § 18 stk. 6 for
        //    AC), so it is paid absence under § 7 nr. 2 (research R1-7). The call-home day pays the
        //    remaining working hours of the day the child fell ill (021-26 and 020-26 § 14, OK26);
        //    the Skema save holds it to the day's planned hours minus the hours worked (the
        //    paid-absence day bound, ADR-043 D2). Which of these codes a date offers, per agreement
        //    and OK version, and the order of days within one illness, are decided at the Skema
        //    save, not here (DefaultEntitlementConfigs.ChildSickCodesOffered; QUAL-236).
        new(AbsenceTypes.ChildSick1, AbsenceNormEffect.Credit),
        new(AbsenceTypes.ChildSick2, AbsenceNormEffect.Credit),
        new(AbsenceTypes.ChildSick3, AbsenceNormEffect.Credit),
        new(AbsenceTypes.ChildSickCallHome, AbsenceNormEffect.Credit),

        // ── Barsel: CREDIT. Unchanged from pre-S147.
        new(AbsenceTypes.ParentalLeave, AbsenceNormEffect.Credit),

        // ── Seniordage, paid leave: CREDIT. Unchanged from pre-S147.
        new(AbsenceTypes.SeniorDay, AbsenceNormEffect.Credit),

        // ── Særlige feriedage, paid holiday: CREDIT. Unchanged from pre-S147.
        new(AbsenceTypes.SpecialHolidayAllowance, AbsenceNormEffect.Credit),

        // ── Tjenestefrihed med løn: CREDIT (named in § 7 nr. 2's remark). Unchanged from pre-S147.
        new(AbsenceTypes.LeaveWithPay, AbsenceNormEffect.Credit),

        // ── Tjenestefrihed uden løn: REDUCTION. Not paid absence, so § 7 nr. 2 does not credit
        //    it; the hours are taken off the norm instead. Unchanged from pre-S147.
        new(AbsenceTypes.LeaveWithoutPay, AbsenceNormEffect.Reduction),
    ];

    /// <summary>The same classification for lookup, ordinal-keyed (stored codes are case-exact).</summary>
    public static readonly IReadOnlyDictionary<string, AbsenceNormEffect> ByCode =
        InDeclarationOrder.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);

    /// <summary>
    /// The codes that draw on a yearly quota (vacation, care days, senior days, særlige feriedage):
    /// the absence codes the Backend's <c>EntitlementMapping.AbsenceToEntitlementType</c> maps to a
    /// non-null entitlement type, restated here because SharedKernel cannot reference the Backend. On
    /// a day too short for all its absences they are allocated after the other paid codes, so a
    /// shrunken day spends the least quota (<see cref="Calendar.DayAllocation"/>; QUAL-284). A test
    /// pins the two sets equal. No OK-version split: the mapping has none.
    /// </summary>
    public static readonly IReadOnlySet<string> QuotaTypes = new HashSet<string>(StringComparer.Ordinal)
    {
        AbsenceTypes.Vacation,
        AbsenceTypes.CareDay,
        AbsenceTypes.SeniorDay,
        AbsenceTypes.SpecialHolidayAllowance,
    };

    /// <summary>
    /// The codes that are always whole days: care days and senior days, the owner's product ruling
    /// D-A (S73), which the Backend's <c>FullDayOnlyGuard</c> and the database CHECK
    /// <c>entitlement_configs_full_day_only_types</c> enforce on their entitlement configs, restated
    /// here because SharedKernel cannot reference the Backend. Such a row takes all the room its day
    /// has left, which may be more or less than it is stored at (<see cref="Calendar.DayAllocation"/>).
    /// A full-day-only flag an administrator sets on another type's config does not join this set: that
    /// row keeps stored-hours behaviour, so pay and quota still agree (QUAL-284). A test pins the set
    /// equal to the guard's. No OK-version split: the ruling has none.
    /// </summary>
    public static readonly IReadOnlySet<string> FullDayOnlyTypes = new HashSet<string>(StringComparer.Ordinal)
    {
        AbsenceTypes.CareDay,
        AbsenceTypes.SeniorDay,
    };

    /// <summary>True when <paramref name="absenceType"/> is a vocabulary code (null is not).</summary>
    public static bool IsKnown(string? absenceType) =>
        absenceType is not null && ByCode.ContainsKey(absenceType);

    /// <summary>
    /// The effect of <paramref name="absenceType"/>; false for a code outside the vocabulary
    /// (and for null), which then counts as neither credit nor reduction. On false,
    /// <paramref name="effect"/> is <c>default</c>, which is <see cref="AbsenceNormEffect.Neutral"/>
    /// since S147 tidy item 15 (it was <see cref="AbsenceNormEffect.Credit"/> before; every
    /// caller, <see cref="IsCredit"/> and <see cref="IsReduction"/> included, tests the return
    /// value first, so none ever read it).
    /// </summary>
    public static bool TryGetEffect(string? absenceType, out AbsenceNormEffect effect)
    {
        if (absenceType is not null && ByCode.TryGetValue(absenceType, out effect))
            return true;
        effect = default;
        return false;
    }

    /// <summary>True when the code's hours are credited toward the norm.</summary>
    public static bool IsCredit(string? absenceType) =>
        TryGetEffect(absenceType, out var effect) && effect == AbsenceNormEffect.Credit;

    /// <summary>True when the code's hours reduce the norm instead (unpaid leave).</summary>
    public static bool IsReduction(string? absenceType) =>
        TryGetEffect(absenceType, out var effect) && effect == AbsenceNormEffect.Reduction;
}
