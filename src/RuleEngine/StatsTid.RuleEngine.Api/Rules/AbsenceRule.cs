using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Models;

namespace StatsTid.RuleEngine.Api.Rules;

/// <summary>
/// Pure function: evaluates absence entries and produces calculation line items.
/// Determines norm credit and payroll time type per absence type.
///
/// <para>
/// <b>S145 / TASK-14505 (R35).</b> An absence registered with 0 hours stands for one working
/// day at the employee's fraction. That default is now <see cref="DefaultHoursForZeroHourAbsence"/>
/// — <c>DayNorm.ForWeekday(7.4 × 5, fraction)</c>, i.e. the shared per-day helper over the same
/// 7.4-hour full-time basis, rounded to 2 decimals — instead of the unrounded
/// <c>7.4 × fraction</c>. For the exact fractions (1.0, 0.5, 0.8) nothing changes; for the
/// stored 30-hour fraction 0.811 a day is 6.00 h instead of 6.0014 h, the same figure the
/// screen and the weekly norm use. It applies in <see cref="Evaluate"/>,
/// <see cref="GetNormCreditHours"/>, <see cref="GetNormReductionHours"/> and the weekly core.
/// </para>
///
/// <para>
/// <b>S147 / TASK-14708 (QUAL-231).</b> Whether an absence is credited or reduces the norm is no
/// longer decided here: it is read from the one SharedKernel classification,
/// <see cref="AbsenceClassification"/>, which the Backend's Skema save also uses to refuse an
/// unknown code. Two things changed with it. The child's sick days are now matched under the
/// spelling Skema stores (<c>CHILD_SICK_DAY</c>, <c>_2</c>, <c>_3</c>; before, the list used an
/// old numbered spelling that nothing stored), and a paid sick day (<c>SICK_DAY</c>) is
/// credited for every agreement (Statens arbejdstidsaftale § 7 nr. 2; for AC-agreement staff a
/// labelled default by analogy, owner ruling D-8b = (a)). The evaluation-model marker moved to
/// <c>weekly-timeline-v2</c> with this change (<see cref="WeeklyTimelineCore.EvaluationModel"/>).
/// </para>
///
/// <para>
/// <b>How much an absence counts for (QUAL-284; ADR-043 D2).</b> A day's absences share the day's
/// planned hours minus the hours worked, in <see cref="DayAllocation"/>'s order, starting from each
/// row's stored hours (<see cref="EffectiveHours"/>). The Skema save already holds a day to that
/// bound, but only as the day stood when it was saved; a norm lowered back in time leaves a stored
/// row larger than its day, and the engine then counts only what fits. <see cref="AllocateByDay"/>
/// does the per-day split, once, for both readers: the weekly core's flex credit and this rule's
/// pay lines (the configured <see cref="Evaluate(EmploymentProfile, IReadOnlyList{AbsenceEntry}, DateOnly, DateOnly, AgreementRuleConfig, IReadOnlyList{TimeEntry})"/>),
/// so payroll pays what flex credits. The four-argument <see cref="Evaluate(EmploymentProfile, IReadOnlyList{AbsenceEntry}, DateOnly, DateOnly)"/>
/// has no planned or worked hours and still pays stored hours; in production only the
/// Orchestrator's weekly pipeline reaches it (QUAL-262).
/// </para>
/// </summary>
public static class AbsenceRule
{
    public const string RuleId = "ABSENCE_CALC";

    private static readonly decimal FullTimeNormCreditPerDay = 7.4m;

    /// <summary>The weekly basis the 0-hour default is taken from: 7.4 h × 5 days = 37.0 h (R35).</summary>
    private static readonly decimal DefaultCreditWeeklyBasis = FullTimeNormCreditPerDay * DayNorm.WorkingDaysPerWeek;

    /// <summary>
    /// The absence types that grant norm credit (count toward norm fulfilment): a projection of
    /// <see cref="AbsenceClassification"/>, never a list of its own (S147 / TASK-14708, P-14).
    /// LEAVE_WITHOUT_PAY is not among them — it reduces the effective norm instead.
    /// </summary>
    private static readonly HashSet<string> NormCreditTypes = AbsenceClassification.InDeclarationOrder
        .Where(kv => kv.Value == AbsenceNormEffect.Credit)
        .Select(kv => kv.Key)
        .ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// <c>ABSENCE_CALC</c> without the day's planned and worked hours: one line per absence in the
    /// period at its stored hours (<see cref="EffectiveHours"/>), unbounded. Only the Orchestrator's
    /// weekly pipeline reaches it, through a request that carries no config and no entries (QUAL-262);
    /// payroll sends both and gets the configured overload.
    /// </summary>
    public static CalculationResult Evaluate(
        EmploymentProfile profile,
        IReadOnlyList<AbsenceEntry> absences,
        DateOnly periodStart,
        DateOnly periodEnd)
    {
        var lineItems = InPeriod(absences, periodStart, periodEnd)
            .Select(absence => Line(absence, EffectiveHours(absence, profile.PartTimeFraction)))
            .ToList();

        return Result(profile, lineItems);
    }

    /// <summary>
    /// <c>ABSENCE_CALC</c> on the segment's <paramref name="config"/> and time
    /// <paramref name="entries"/>: each absence in the period is paid the hours its day allocates it
    /// (<see cref="AllocateByDay"/>; QUAL-284), the same hours the weekly core credits toward flex.
    /// A day's planned hours are <c>DayNorm.ForDay(day, config.WeeklyNormHours, fraction)</c> and its
    /// worked hours the sum of its entries. A row allocated 0 gets no line: a 0-hour line is noise at
    /// the payroll boundary, and the row is named instead in the timeline's
    /// <see cref="FlexEvaluationResponse.ClippedAbsences"/>, which the same allocation produces. Lines
    /// keep the absences' order.
    /// </summary>
    public static CalculationResult Evaluate(
        EmploymentProfile profile,
        IReadOnlyList<AbsenceEntry> absences,
        DateOnly periodStart,
        DateOnly periodEnd,
        AgreementRuleConfig config,
        IReadOnlyList<TimeEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(entries);

        var workedByDay = entries
            .GroupBy(entry => entry.Date)
            .ToDictionary(day => day.Key, day => day.Sum(entry => entry.Hours));

        var lineItems = AllocateByDay(
                InPeriod(absences, periodStart, periodEnd),
                day => new DayInputs(
                    DayNorm.ForDay(day, config.WeeklyNormHours, profile.PartTimeFraction),
                    workedByDay.GetValueOrDefault(day),
                    profile.PartTimeFraction))
            .Where(row => row.Allocated > 0m)
            .Select(row => Line(row.Absence, row.Allocated))
            .ToList();

        return Result(profile, lineItems);
    }

    /// <summary>What <see cref="AllocateByDay"/> needs to know about one day.</summary>
    internal readonly record struct DayInputs(decimal Planned, decimal Worked, decimal PartTimeFraction);

    /// <summary>An absence with the hours it is stored at and the hours its day allocates it.</summary>
    internal readonly record struct AllocatedAbsence(AbsenceEntry Absence, decimal Stored, decimal Allocated);

    /// <summary>
    /// Pure (QUAL-284): every absence's share of its day, one <see cref="DayAllocation.Allocate"/> per
    /// date, returned in the order given. A row's stored hours are <see cref="EffectiveHours"/> at
    /// that day's fraction; a date's absences reach the allocation in the order given, which is its
    /// tie-break within a code. No customary-day credit reaches the engine yet (ADR-043 D9), so the
    /// custom's hours are 0.
    /// </summary>
    internal static IReadOnlyList<AllocatedAbsence> AllocateByDay(
        IReadOnlyList<AbsenceEntry> absences,
        Func<DateOnly, DayInputs> dayInputs)
    {
        var allocated = new AllocatedAbsence[absences.Count];
        foreach (var day in absences.Select((absence, index) => (absence, index)).GroupBy(x => x.absence.Date))
        {
            var inputs = dayInputs(day.Key);
            var members = day.ToList();
            var rows = members
                .Select(m => new DayAllocationRow(m.absence.AbsenceType, EffectiveHours(m.absence, inputs.PartTimeFraction)))
                .ToList();

            var allocation = DayAllocation.Allocate(inputs.Planned, inputs.Worked, 0m, rows);
            for (var k = 0; k < members.Count; k++)
                allocated[members[k].index] = new AllocatedAbsence(members[k].absence, rows[k].Stored, allocation.Allocated[k]);
        }

        return allocated;
    }

    private static List<AbsenceEntry> InPeriod(IReadOnlyList<AbsenceEntry> absences, DateOnly periodStart, DateOnly periodEnd) =>
        absences.Where(a => a.Date >= periodStart && a.Date <= periodEnd).ToList();

    private static CalculationLineItem Line(AbsenceEntry absence, decimal hours) =>
        new()
        {
            // The line's time type IS the stored absence code, which the payroll wage-type mapping
            // keys on (one vocabulary, QUAL-231).
            TimeType = absence.AbsenceType,
            Hours = hours,
            Rate = 1.0m,
            Date = absence.Date
        };

    private static CalculationResult Result(EmploymentProfile profile, List<CalculationLineItem> lineItems) =>
        new()
        {
            RuleId = RuleId,
            EmployeeId = profile.EmployeeId,
            Success = true,
            LineItems = lineItems
        };

    /// <summary>
    /// The stored hours of the period's credit-class absences, summed with no day bound. Not the flex
    /// credit, which the weekly core takes from each day's <see cref="AllocateByDay"/>; no production
    /// caller.
    /// </summary>
    public static decimal GetNormCreditHours(
        EmploymentProfile profile,
        IReadOnlyList<AbsenceEntry> absences,
        DateOnly periodStart,
        DateOnly periodEnd)
    {
        return absences
            .Where(a => a.Date >= periodStart && a.Date <= periodEnd)
            .Where(a => NormCreditTypes.Contains(a.AbsenceType))
            .Sum(a => EffectiveHours(a, profile.PartTimeFraction));
    }

    /// <summary>
    /// The stored hours of the period's unpaid leave, summed with no day bound. Not the flex
    /// reduction, which the weekly core takes from each day's <see cref="AllocateByDay"/>; no
    /// production caller.
    /// </summary>
    public static decimal GetNormReductionHours(
        EmploymentProfile profile,
        IReadOnlyList<AbsenceEntry> absences,
        DateOnly periodStart,
        DateOnly periodEnd)
    {
        return absences
            .Where(a => a.Date >= periodStart && a.Date <= periodEnd)
            .Where(a => ReducesNorm(a.AbsenceType))
            .Sum(a => EffectiveHours(a, profile.PartTimeFraction));
    }

    public static bool GrantsNormCredit(string absenceType)
    {
        return NormCreditTypes.Contains(absenceType);
    }

    /// <summary>
    /// True for an absence type that reduces the norm instead of crediting it (unpaid leave), as
    /// <see cref="AbsenceClassification"/> classifies it.
    /// </summary>
    public static bool ReducesNorm(string absenceType) => AbsenceClassification.IsReduction(absenceType);

    /// <summary>
    /// Pure (R35): the hours a 0-hour absence stands for — one working day at
    /// <paramref name="partTimeFraction"/>, <c>DayNorm.ForWeekday(37.0, fraction)</c>
    /// (2 decimals, half-to-even). A weekday amount whatever the absence's date, as before.
    /// </summary>
    public static decimal DefaultHoursForZeroHourAbsence(decimal partTimeFraction) =>
        DayNorm.ForWeekday(DefaultCreditWeeklyBasis, partTimeFraction);

    /// <summary>
    /// Pure: the hours an absence counts for — its own hours when positive, else
    /// <see cref="DefaultHoursForZeroHourAbsence"/> at <paramref name="partTimeFraction"/>.
    /// </summary>
    public static decimal EffectiveHours(AbsenceEntry absence, decimal partTimeFraction)
    {
        ArgumentNullException.ThrowIfNull(absence);
        return absence.Hours > 0
            ? absence.Hours
            : DefaultHoursForZeroHourAbsence(partTimeFraction);
    }
}
