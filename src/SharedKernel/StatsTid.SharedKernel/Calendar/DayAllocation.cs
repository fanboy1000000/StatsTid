using StatsTid.SharedKernel.Models;

namespace StatsTid.SharedKernel.Calendar;

/// <summary>
/// One absence row of a day, as <see cref="DayAllocation"/> sees it: its stored code and the hours
/// it is stored at.
/// </summary>
public sealed record DayAllocationRow(string AbsenceType, decimal Stored);

/// <summary>
/// What <see cref="DayAllocation.Allocate"/> hands back: <see cref="Allocated"/> holds each row's
/// allocated hours, index for index with the rows passed in; <see cref="CustomCredited"/> is the hours
/// the day's customary-day credit was given.
/// </summary>
public sealed record DayAllocationResult(IReadOnlyList<decimal> Allocated, decimal CustomCredited);

/// <summary>
/// The one rule for how many of a day's hours each of its absences counts for (QUAL-284; ADR-043 D2).
///
/// <para>
/// <b>Why.</b> Statens arbejdstidsaftale § 7 nr. 2 credits a day of paid absence with the hours the
/// person should have worked that day. A day therefore cannot be worth more than its planned hours:
/// the hours worked come first, and its absences share what is left. The Skema save refuses an
/// absence that does not fit, but only on the day as it stands when saved. When a norm is later
/// lowered back in time, a stored absence no longer fits, and crediting its stored hours would create
/// flex nobody earned (a vacation day saved at 7.4 h on a day now worth 7.0 h). This function bounds
/// every reader of a day's absences instead: the engine's flex credit and pay line, and the Backend's
/// vacation count, so the three cannot disagree. What does not fit is clipped, never silently: the
/// engine names each clipped row (<see cref="ClippedAbsence"/>).
/// </para>
///
/// <para><b>The rule, in order:</b></para>
/// <list type="number">
///   <item><description><b>The budget.</b> room = max(0, planned − round(worked, 2)). Planned is the
///   day's planned hours (<see cref="PlannedHours"/>, already at 2 decimals). Worked is rounded to 2 decimals, half
///   to even, the send gate's rule, so the engine and the Backend agree on every month payroll sees.
///   Its twin is <c>AllocationBalance.Round</c> in the Backend (<c>Math.Round(x, 2)</c>), restated here
///   because SharedKernel cannot reference the Backend.</description></item>
///   <item><description><b>The customary day first:</b> credited min(its hours, room); it nets off the
///   hours worked (ADR-043 D9).</description></item>
///   <item><description><b>Paid codes that draw on no quota</b> (sick days, the child's sick days,
///   parental leave, paid leave), then <b>quota codes</b> (<see cref="AbsenceClassification.QuotaTypes"/>:
///   vacation, særlige feriedage), each class in <see cref="AbsenceClassification.InDeclarationOrder"/>.
///   A row gets min(stored, room). Quota last, so a shrunken day spends the least quota.</description></item>
///   <item><description><b>Whole-day codes</b> (<see cref="AbsenceClassification.FullDayOnlyTypes"/>: care
///   and senior days) take all the room left, whatever they are stored at: a care day after a raise to
///   40 h is worth the 8.0 h day.</description></item>
///   <item><description><b>Unpaid leave last</b>: it lowers the norm by at most the room left,
///   max(0, planned − worked − credited).</description></item>
///   <item><description><b>Ties.</b> Within one code, stored hours descending, then the order the rows
///   were passed in: the Backend passes them in event-id order. A code's total does not depend on the
///   order inside it, so the engine needs no id.</description></item>
/// </list>
///
/// <para>
/// A code outside <see cref="AbsenceClassification"/> neither credits nor reduces, so it takes no
/// room and is allocated its stored hours unchanged.
/// </para>
///
/// <para>
/// <b>Pure (ADR-002).</b> No I/O, no clock, no ambient state; the same rows give the same answer.
/// <b>No OK-version split</b>: the classification and both sets have none (see
/// <see cref="AbsenceClassification"/>), and planned arrives already resolved for the day's agreement
/// and OK version. Hours are expected non-negative, as every caller supplies them.
/// </para>
/// </summary>
public static class DayAllocation
{
    /// <summary>The worked-hours precision of the budget: 2 decimals, the send gate's.</summary>
    private const int WorkedDecimals = 2;

    private const int NoQuotaCredit = 0;
    private const int QuotaCredit = 1;
    private const int FullDayOnly = 2;
    private const int Reduction = 3;

    /// <summary>
    /// Each classified code's place in the order: its class (the constants above), then its position
    /// in <see cref="AbsenceClassification.InDeclarationOrder"/>. A neutral code has no place.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, (int Class, int Declared)> PlaceByCode = BuildPlaces();

    /// <summary>
    /// Allocates a day's room to its customary-day credit and its absence rows, in the order of the
    /// class summary.
    /// </summary>
    /// <param name="planned">The day's planned hours (<see cref="PlannedHours"/>, 2 decimals).</param>
    /// <param name="worked">The hours worked that day, unrounded; rounded here to 2 decimals.</param>
    /// <param name="customCredit">The day's customary-day hours; 0 where none applies.</param>
    /// <param name="rows">The day's absence rows, the Backend's in event-id order.</param>
    /// <exception cref="ArgumentException"><paramref name="rows"/> holds null or a row without a code.</exception>
    public static DayAllocationResult Allocate(
        decimal planned,
        decimal worked,
        decimal customCredit,
        IReadOnlyList<DayAllocationRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var allocated = new decimal[rows.Count];
        var placed = new List<int>(rows.Count);
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i]?.AbsenceType is not { } code)
                throw new ArgumentException("Every row needs an absence code.", nameof(rows));

            if (PlaceByCode.ContainsKey(code))
                placed.Add(i);
            else
                allocated[i] = rows[i].Stored; // neutral: takes no room, keeps its hours
        }

        var room = Math.Max(0m, planned - Math.Round(worked, WorkedDecimals, MidpointRounding.ToEven));
        var customCredited = Math.Min(customCredit, room);
        room -= customCredited;

        // OrderBy is stable, so rows equal on every key keep the order they were passed in.
        foreach (var i in placed
                     .OrderBy(i => PlaceByCode[rows[i].AbsenceType].Class)
                     .ThenBy(i => PlaceByCode[rows[i].AbsenceType].Declared)
                     .ThenByDescending(i => rows[i].Stored))
        {
            var stored = rows[i].Stored;
            var share = PlaceByCode[rows[i].AbsenceType].Class == FullDayOnly
                ? room
                : Math.Min(stored, room);

            // A row that fits keeps its stored figure itself, decimal scale included (7.4, not the
            // room's 7.40), so a day where everything fits reads byte for byte as stored.
            if (share == stored)
                share = stored;

            allocated[i] = share;
            room -= share;
        }

        return new DayAllocationResult(allocated, customCredited);
    }

    private static Dictionary<string, (int Class, int Declared)> BuildPlaces()
    {
        var places = new Dictionary<string, (int Class, int Declared)>(StringComparer.Ordinal);
        for (var declared = 0; declared < AbsenceClassification.InDeclarationOrder.Count; declared++)
        {
            var (code, effect) = AbsenceClassification.InDeclarationOrder[declared];
            int? cls = effect switch
            {
                AbsenceNormEffect.Reduction => Reduction,
                AbsenceNormEffect.Credit when AbsenceClassification.FullDayOnlyTypes.Contains(code) => FullDayOnly,
                AbsenceNormEffect.Credit when AbsenceClassification.QuotaTypes.Contains(code) => QuotaCredit,
                AbsenceNormEffect.Credit => NoQuotaCredit,
                _ => null,
            };
            if (cls is { } placedClass)
                places[code] = (placedClass, declared);
        }

        return places;
    }
}
