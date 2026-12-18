using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Segmentation;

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
/// screen and the month norm use. It applies in <see cref="Evaluate"/>,
/// <see cref="GetNormCreditHours"/>, <see cref="GetNormReductionHours"/> and the monthly core.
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
/// <c>weekly-timeline-v2</c> with this change (<see cref="MonthlyTimelineCore.EvaluationModel"/>).
/// </para>
///
/// <para>
/// <b>How much an absence counts for (QUAL-284; ADR-043 D2).</b> A day's absences share the day's
/// planned hours minus the hours worked, after the day's paid customary day has taken its claim, in
/// <see cref="DayAllocation"/>'s order, starting from each row's stored hours (<see cref="EffectiveHours"/>).
/// The Skema save already holds a day to that bound, but only as the day stood when it was saved; a
/// norm lowered back in time leaves a stored row larger than its day, and the engine then counts only
/// what fits. <see cref="DayInputsFor"/> reads a day's planned hours and its custom's hours, and
/// <see cref="AllocateDay"/> does the split, once, for both readers: the core's flex credit
/// (<see cref="MonthlyTimelineCore"/>) and this rule's pay lines (the configured
/// <see cref="Evaluate(EmploymentProfile, IReadOnlyList{AbsenceEntry}, DateOnly, DateOnly, AgreementRuleConfig, IReadOnlyList{TimeEntry}, IReadOnlyList{FrozenCustomaryDay})"/>),
/// so payroll pays what flex credits. The four-argument <see cref="Evaluate(EmploymentProfile, IReadOnlyList{AbsenceEntry}, DateOnly, DateOnly)"/>
/// has no planned or worked hours and still pays stored hours; in production only the
/// Orchestrator's weekly pipeline reaches it (QUAL-262).
/// </para>
///
/// <para>
/// <b>A day's planned hours</b> are <see cref="PlannedHours.ForDay"/> (ADR-043 D2, "one served
/// planned-hours figure"): 0 on a weekend day or a søgnehelligdag, the weekday's office-hours window ×
/// the fraction where the credit basis is <c>OFFICE_HOURS</c> (provisional item 14), else § 7 nr. 2. So
/// an absence on a holiday is allocated 0, has no pay line, and is named among the clipped rows.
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
    /// (<see cref="AllocateDay"/>; QUAL-284), the same hours the core credits toward flex. A day's
    /// planned hours and its custom's hours are <see cref="DayInputsFor"/>'s, at the profile's fraction;
    /// its worked hours are the sum of its entries. A row allocated 0 gets no line: a 0-hour line is noise
    /// at the payroll boundary, and the row is named instead in the timeline's
    /// <see cref="FlexEvaluationResponse.ClippedAbsences"/>, which the same allocation produces, rows a
    /// custom displaced included. The custom itself is a flex credit, never a line (ADR-043 D9). Lines
    /// keep the absences' order.
    /// </summary>
    /// <param name="customaryDays">The period's customary days, at most one per date; null or empty
    /// when none applies.</param>
    /// <exception cref="AgreementConfigRefusedException">A customary day, the credit basis or an
    /// office-hours window cannot be read (<see cref="DayInputsFor"/>, <see cref="CustomsByDate"/>).</exception>
    public static CalculationResult Evaluate(
        EmploymentProfile profile,
        IReadOnlyList<AbsenceEntry> absences,
        DateOnly periodStart,
        DateOnly periodEnd,
        AgreementRuleConfig config,
        IReadOnlyList<TimeEntry> entries,
        IReadOnlyList<FrozenCustomaryDay>? customaryDays = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(entries);

        var workedByDay = entries
            .GroupBy(entry => entry.Date)
            .ToDictionary(day => day.Key, day => day.Sum(entry => entry.Hours));
        var customs = CustomsByDate(customaryDays);

        var lineItems = AllocateByDay(
                InPeriod(absences, periodStart, periodEnd),
                day => DayInputsFor(
                    day, config, profile.PartTimeFraction, workedByDay.GetValueOrDefault(day), customs.GetValueOrDefault(day)))
            .Where(row => row.Allocated > 0m)
            .Select(row => Line(row.Absence, row.Allocated))
            .ToList();

        return Result(profile, lineItems);
    }

    /// <summary>
    /// What <see cref="AllocateDay"/> needs to know about one day: its planned hours, its worked hours
    /// (unrounded), the fraction its 0-hour rows are read at, and its customary day's hours before
    /// clipping (0 where none is credited).
    /// </summary>
    internal readonly record struct DayInputs(decimal Planned, decimal Worked, decimal PartTimeFraction, decimal CustomHours);

    /// <summary>An absence with the hours it is stored at and the hours its day allocates it.</summary>
    internal readonly record struct AllocatedAbsence(AbsenceEntry Absence, decimal Stored, decimal Allocated);

    /// <summary>One day's allocation: each absence row's share, in the order given, and the custom's credited hours.</summary>
    internal sealed record DayAllocated(IReadOnlyList<AllocatedAbsence> Rows, decimal CustomCredited);

    // The customary-day vocabulary payroll freezes (FrozenCustomaryDay; the customary_days CHECKs).
    private const string PaidDayOffKind = "PAID_DAY_OFF";
    private const string ClosureDayKind = "CLOSURE_DAY";
    private const string GivenToAllMode = "GIVEN_TO_ALL";
    private const string OnRequestMode = "ON_REQUEST";

    // Fixed, value-free refusal sentences (SEC-039): the values themselves are never echoed.
    private const string DayConfigRefused =
        "The agreement configuration's PaidAbsenceCreditBasis must be PARAGRAPH_7_NR_2, OFFICE_HOURS or none, " +
        "and each office-hours window must start and end on whole minutes and end after it starts.";
    private const string CustomWindowRefused =
        "A customary day from a clock time needs a well-formed office-hours window on its weekday.";
    private const string CustomPartRefused =
        "A customary day needs a part of WHOLE_DAY, FROM_TIME with a clock time on a whole minute, or HOURS with hours of at least 0.";
    private const string CustomKindRefused =
        "A customary day needs Kind PAID_DAY_OFF with PaidMode GIVEN_TO_ALL or ON_REQUEST, or Kind CLOSURE_DAY.";
    private const string CustomsListRefused =
        "CustomaryDays may not contain null or two entries for one day.";

    /// <summary>
    /// Pure: <paramref name="day"/>'s inputs, read from <paramref name="config"/> and
    /// <paramref name="partTimeFraction"/> alone, which payroll freezes with the piece (ADR-016 D10,
    /// ADR-043 D12), so a replay reproduces the planned hours and the custom from the manifest.
    /// <list type="bullet">
    ///   <item><description><b>Planned:</b> <see cref="PlannedHours.ForDay"/>. An empty credit-basis string
    ///   reads as not set; any other value goes through, so <c>PlannedHours</c> refuses an unknown
    ///   one.</description></item>
    ///   <item><description><b>The custom:</b> only a paid day off given to everyone is credited, at
    ///   <see cref="CustomaryDayHours.ForDay"/> (ADR-043 D9, provisional item 15). An on-request entry
    ///   credits nothing (D9's on-request mode is not built; refinement ruling R7), and a closure day
    ///   credits nothing: its norm counts, so an empty closure day costs the day's norm in flex.</description></item>
    /// </list>
    /// </summary>
    /// <exception cref="AgreementConfigRefusedException">On a day either function reads: the basis is
    /// unknown, a window is malformed, or the custom's kind, mode or part cannot be read, each with its
    /// fixed sentence.</exception>
    internal static DayInputs DayInputsFor(
        DateOnly day,
        AgreementRuleConfig config,
        decimal partTimeFraction,
        decimal worked,
        FrozenCustomaryDay? custom)
    {
        var basis = config.PaidAbsenceCreditBasis is "" ? null : config.PaidAbsenceCreditBasis;

        decimal planned;
        try
        {
            planned = PlannedHours.ForDay(day, config.WeeklyNormHours, partTimeFraction, basis, config.OfficeHours);
        }
        catch (ArgumentException ex)
        {
            throw new AgreementConfigRefusedException(DayConfigRefused, ex);
        }

        return new DayInputs(planned, worked, partTimeFraction, CustomHours(day, config, partTimeFraction, basis, custom));
    }

    private static decimal CustomHours(
        DateOnly day,
        AgreementRuleConfig config,
        decimal partTimeFraction,
        string? basis,
        FrozenCustomaryDay? custom)
    {
        if (custom is null)
            return 0m;

        switch (custom.Kind, custom.PaidMode)
        {
            case (PaidDayOffKind, GivenToAllMode):
                break;
            case (PaidDayOffKind, OnRequestMode):
            case (ClosureDayKind, _):
                return 0m;
            default:
                throw new AgreementConfigRefusedException(CustomKindRefused);
        }

        try
        {
            return CustomaryDayHours.ForDay(
                day, custom.Part, custom.PartFromTime, custom.PartHours,
                config.WeeklyNormHours, partTimeFraction, basis, config.OfficeHours);
        }
        catch (ArgumentException ex)
        {
            throw new AgreementConfigRefusedException(
                ex.ParamName == "officeHours" ? CustomWindowRefused : CustomPartRefused, ex);
        }
    }

    /// <summary>
    /// Pure: the customary days by date. Null reads as none. Payroll has already chosen the one custom
    /// that counts on a day, so a list with a null entry or two entries for one date is refused.
    /// </summary>
    /// <exception cref="AgreementConfigRefusedException">A null entry, or two entries for one date.</exception>
    internal static IReadOnlyDictionary<DateOnly, FrozenCustomaryDay> CustomsByDate(
        IReadOnlyList<FrozenCustomaryDay>? customaryDays)
    {
        var byDate = new Dictionary<DateOnly, FrozenCustomaryDay>();
        foreach (var custom in customaryDays ?? [])
        {
            if (custom is null || !byDate.TryAdd(custom.Date, custom))
                throw new AgreementConfigRefusedException(CustomsListRefused);
        }

        return byDate;
    }

    /// <summary>
    /// Pure (QUAL-284): one day's <see cref="DayAllocation.Allocate"/>, the custom first. A row's stored
    /// hours are <see cref="EffectiveHours"/> at the day's fraction; the rows reach the allocation in the
    /// order given, which is their tie-break within a code.
    /// </summary>
    internal static DayAllocated AllocateDay(IReadOnlyList<AbsenceEntry> dayAbsences, DayInputs inputs)
    {
        var rows = dayAbsences
            .Select(absence => new DayAllocationRow(absence.AbsenceType, EffectiveHours(absence, inputs.PartTimeFraction)))
            .ToList();

        // The custom is the day's first claim on the room left after the work (DayAllocation's step 2).
        // shortcut(QUAL-BF-019): working on a paid customary day earns no more than an ordinary day, because
        // the custom only takes the room the work leaves; upgrade when the expert answers ADR-043
        // provisional item 15.
        var allocation = DayAllocation.Allocate(inputs.Planned, inputs.Worked, inputs.CustomHours, rows);
        var allocated = new AllocatedAbsence[rows.Count];
        for (var k = 0; k < rows.Count; k++)
            allocated[k] = new AllocatedAbsence(dayAbsences[k], rows[k].Stored, allocation.Allocated[k]);

        return new DayAllocated(allocated, allocation.CustomCredited);
    }

    /// <summary>
    /// Pure (QUAL-284): every absence's share of its day, one <see cref="AllocateDay"/> per date,
    /// returned in the order given; a date's absences keep the order given.
    /// </summary>
    internal static IReadOnlyList<AllocatedAbsence> AllocateByDay(
        IReadOnlyList<AbsenceEntry> absences,
        Func<DateOnly, DayInputs> dayInputs)
    {
        var allocated = new AllocatedAbsence[absences.Count];
        foreach (var day in absences.Select((absence, index) => (absence, index)).GroupBy(x => x.absence.Date))
        {
            var members = day.ToList();
            var result = AllocateDay(members.Select(m => m.absence).ToList(), dayInputs(day.Key));
            for (var k = 0; k < members.Count; k++)
                allocated[members[k].index] = result.Rows[k];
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
    /// credit, which the core takes from each day's <see cref="AllocateDay"/>; no production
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
    /// reduction, which the core takes from each day's <see cref="AllocateDay"/>; no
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
