using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Segmentation;

namespace StatsTid.RuleEngine.Api.Rules;

/// <summary>
/// S145 / R34 — the norm mode a legacy caller forces on the core's norm row. <c>null</c> (no force)
/// dispatches on each covered week's <see cref="NormModel"/>, as <c>NORM_CHECK_37H</c> always has.
/// </summary>
public enum TimelineNormMode
{
    /// <summary>Per-day norm sum; reports <c>NormPeriodWeeks</c> 1 (<c>NORM_CHECK_WEEKLY</c>).</summary>
    Weekly,

    /// <summary>Per-day norm sum; reports the config's <c>NormPeriodWeeks</c> (<c>NORM_CHECK_MULTIWEEK</c>).</summary>
    MultiWeek,

    /// <summary>Annual-activity norm, days ÷ 365 per piece; reports no <c>NormPeriodWeeks</c> (<c>NORM_CHECK_ANNUAL</c>).</summary>
    Annual,
}

/// <summary>
/// One stretch of the timeline under one resolved config: the days
/// <c>[From, To]</c> (inclusive), the part-time fraction in force on them, and the agreement
/// config already resolved for them (agreement, OK version of those dates, position), with the
/// flex membership and the manager's flex-cap exception that hold over them. The core
/// never resolves config itself; its callers split their pieces at OK-version dates, and the engine
/// refuses a piece that spans two OK versions (S4, in RuleRegistry.EvaluateTimeline).
/// </summary>
public sealed record ResolvedPiece(
    DateOnly From,
    DateOnly To,
    decimal PartTimeFraction,
    AgreementRuleConfig Config)
{
    /// <summary>
    /// Whether the person is on the flex scheme over the piece (ADR-043 D2, "who is on flex"). A
    /// change of membership is a planner boundary, so one value holds over a whole piece. A day off
    /// the scheme keeps its pay lines but adds nothing to flex. Defaults to on.
    /// </summary>
    public bool OnFlexScheme { get; init; } = true;

    /// <summary>
    /// Whether a manager's exception to the flex cap holds for the piece's month (ADR-043 D6; HRP-029):
    /// the month-end cap test then removes nothing (<see cref="FlexBalanceRule"/>). Each in-period day
    /// carries it to the test (<see cref="FlexDay.FlexCapException"/>); a context day is never read.
    /// Defaults to none.
    /// </summary>
    public bool FlexCapException { get; init; }
}

/// <summary>
/// Everything the core evaluates. <c>PeriodStart..PeriodEnd</c> is the pay period whose flex is
/// settled; <c>SettlementCutoff</c>, when set, is a leaver's last employed day: no day after it is
/// evaluated, and the stretch on the flex scheme that ends on it ends in the <c>LEAVER</c> exit
/// (<see cref="FlexBalanceRule"/>); else null. <c>Pieces</c> cover the days to evaluate; a piece may also
/// cover context days before the period, which no result reads.
/// </summary>
public sealed record TimelineCoreInput(
    string EmployeeId,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    DateOnly? SettlementCutoff,
    IReadOnlyList<ResolvedPiece> Pieces,
    IReadOnlyList<TimeEntry> Entries,
    IReadOnlyList<AbsenceEntry> Absences,
    decimal PreviousFlexBalance,
    TimelineNormMode? ForcedNormMode = null,
    string NormRuleId = NormCheckRule.RuleId)
{
    /// <summary>
    /// The customary days the caller froze for the period (ADR-043 D9): at most one per date, each the one
    /// custom that counts that day. Null reads as no customary day. A custom on a day that is not
    /// evaluated is not read, as an entry or an absence on such a day is not.
    /// </summary>
    public IReadOnlyList<FrozenCustomaryDay>? CustomaryDays { get; init; }

    /// <summary>
    /// Whether the person is on the flex scheme on the day after <c>PeriodEnd</c>, as the caller froze it
    /// (<see cref="FrozenPiece.OnFlexSchemeDayAfter"/>; ADR-043 D2, O-2). False ends a stretch on the scheme
    /// that reaches <c>PeriodEnd</c> in a <c>LEFT_SCHEME</c> exit dated <c>PeriodEnd</c>. Null, not known,
    /// is no exit at the period's end: there is nothing to exit into.
    /// </summary>
    public bool? OnFlexSchemeDayAfter { get; init; }
}

/// <summary>
/// One evaluated day's contribution to flex, before the period is settled: its norm
/// (<see cref="MonthNorm.ForDay"/>), its worked hours (the sum of its entries), its credits (the
/// customary day's credited hours plus its paid absences' allocated hours) and its reduction (unpaid
/// leave's allocated hours), with its piece's flex membership and flex-cap exception. A day off the
/// flex scheme carries its figures for the record, and flex adds none of them.
/// </summary>
public sealed record FlexDay(
    DateOnly Day,
    bool OnFlexScheme,
    decimal Norm,
    decimal Worked,
    decimal Credits,
    decimal Reduction)
{
    /// <summary>
    /// Its piece's <see cref="ResolvedPiece.FlexCapException"/>: read by the cap test of the stretch this
    /// day ends, which honours it only at the month end (<see cref="FlexBalanceRule"/>). Defaults to none.
    /// </summary>
    public bool FlexCapException { get; init; }
}

/// <summary>
/// The core's three results: overtime (<c>OVERTIME_CALC</c>, no lines), the norm check (tagged with
/// the input's <c>NormRuleId</c>), and flex, settled stretch by stretch (<see cref="FlexBalanceRule.Settle"/>),
/// plus the <c>FLEX_PAYOUT</c> lines of the configured 1:1 cash action, one per paying cap test in date
/// order (empty when none), every absence row of the period's evaluated days allocated below its stored
/// hours (empty when none; QUAL-284), and each evaluated day's flex figures in date order
/// (<see cref="FlexDay"/>).
/// </summary>
public sealed record TimelineCoreResult(
    CalculationResult Overtime,
    CalculationResult Norm,
    FlexBalanceResult Flex,
    IReadOnlyList<CalculationLineItem> FlexPayouts,
    IReadOnlyList<ClippedAbsence> ClippedAbsences,
    IReadOnlyList<FlexDay> FlexDays);

/// <summary>A structurally invalid core input (inverted period, overlapping pieces, …).</summary>
public sealed class TimelineInputException : ArgumentException
{
    public TimelineInputException(string message) : base(message)
    {
    }

    public TimelineInputException()
    {
    }

    public TimelineInputException(string message, Exception innerException) : base(message, innerException)
    {
    }
}

/// <summary>
/// The Rule Engine's monthly core (ADR-043 stage 1, D1 and D2): one pure function that evaluates a pay
/// period's flex, its overtime row and its norm check over a timeline of days. Every rule route that
/// evaluates them runs it: the timeline payroll calls, and the legacy single-period routes (one
/// arithmetic path, S145 R8). The class keeps its S145 name; its norm row is still the week-based report
/// described below.
///
/// <para>
/// <b>Why.</b> The state agreements measure the norm over the calendar month: 7.4 h for each working
/// day, part-timers pro rata, minus the søgnehelligdage that fall on a weekday (ADR-043 D1, V1: § 4
/// stk. 2). Every hour above it is a flex hour, hour for hour; overtime is due only for hours a leader
/// ordered or accepted, which StatsTid does not record until stage 2 (D2, D3). Example (ADR-043's
/// worked example): an HK full-timer in June 2025 works 7.40 h on each of the 20 working days (Monday
/// 9 June, 2. Pinsedag, is a holiday) and 6 h more one evening: worked 154.00 h, norm 20 × 7.40 =
/// 148.00 h, flex +6.00 h, and no overtime line.
/// </para>
///
/// <para><b>The rules encoded:</b></para>
/// <list type="bullet">
///   <item><description><b>Flex over the period's evaluated days on the scheme</b> (D1, D2): the norm
///   is the sum of <see cref="MonthNorm.ForDay"/> (<c>DayNorm.ForWeekday</c> on a working day, 0 on a
///   weekend day or a søgnehelligdag) for every norm model, annual activity included (ADR-043
///   provisional item 4); worked is the sum of the entries; credits and the reduction are each day's
///   <see cref="DayAllocation"/>; <c>delta = worked + credits − (norm − reduction)</c>. The period is
///   settled one stretch on the scheme at a time, at the institution's own caps, with a leaver's or a
///   scheme-leaver's balance closed to 0 at the exit (<see cref="FlexBalanceRule.Settle"/>; ADR-043 D6):
///   no central cap is read, and a <c>FLEX_PAYOUT</c> line exists only as the configured 1:1 cash
///   action.</description></item>
///   <item><description><b>A day's credits</b> come from its allocation (<see cref="AbsenceRule.DayInputsFor"/>,
///   <see cref="AbsenceRule.AllocateDay"/>), the same one <c>ABSENCE_CALC</c> pays from: planned hours
///   from <see cref="PlannedHours.ForDay"/>, so an absence on a holiday is credited 0; the day's paid
///   customary day given to everyone first, then the absences. Every row allocated below its stored
///   hours is named in <c>ClippedAbsences</c>, on or off the scheme.</description></item>
///   <item><description><b>Flex membership, per day</b> (D2): a day off the scheme adds its norm, worked
///   hours, credits and reduction to nothing; its <c>NORMAL_HOURS</c> lines and its <c>ABSENCE_CALC</c>
///   line are unchanged. Each day's figures are returned in <c>FlexDays</c>.</description></item>
///   <item><description><b><c>OVERTIME_CALC</c> answers with no lines</b>, for every agreement (D2): no
///   hour is decided before stage 2 (D3, D4).</description></item>
///   <item><description><b>The norm row</b> (<c>NORM_CHECK_37H</c> and its aliases) is still S145's
///   report: the per-day <c>DayNorm</c> sum, which does not subtract holidays, or annual activity (days
///   ÷ 365 per piece), chosen per week by its governing day (the Sunday, or the latest evaluated day of
///   the week), over the covered days inside <c>[PeriodStart, PeriodEnd]</c>, with one
///   <c>NORMAL_HOURS</c> line per in-period entry; <c>NormPeriodWeeks</c> is reported for the last
///   covered day. Its norm is not flex's.</description></item>
///   <item><description><b>Days no piece covers are not evaluated</b>, nor days after the cutoff or
///   after <c>PeriodEnd</c>. The cutoff bound holds even when a piece runs past a leaver's last employed
///   day, so no day after it counts in any figure and a stretch on the scheme that reaches it ends there,
///   in the <c>LEAVER</c> exit (R-D50). Context days before the period are read by no result: they add
///   nothing to flex, and a week's governing day is always its latest evaluated day, which lies in the
///   period.</description></item>
/// </list>
///
/// <para>
/// <b>Purity (ADR-002).</b> No I/O, no clock, no ambient state: every input is a parameter and
/// configs arrive already resolved. Same input, same output, byte for byte.
/// </para>
/// </summary>
public static class WeeklyTimelineCore
{
    /// <summary>
    /// The evaluation-model marker recorded with every payroll calculation (replay contract,
    /// refinement A7): a replay whose marker differs from the stored one is refused by name.
    /// It names the arithmetic of EVERY rule endpoint payroll calls (S145 R-21; ADR-016 D10):
    /// this core and the per-segment lane's supplement, on-call and absence rules, although only
    /// the timeline call returns it. Bump it whenever any of those rules' arithmetic changes, or a
    /// rule starts reading another field of an hours row.
    ///
    /// <para>
    /// <b>v2 (S147 / TASK-14708, QUAL-231)</b>, replacing S145's v1 (TASK-14505, the
    /// week-by-week core): the absence credit reads the one SharedKernel classification. A stored
    /// <c>SICK_DAY</c> and the stored child's-sick-day codes (<c>CHILD_SICK_DAY</c>, <c>_2</c>,
    /// <c>_3</c>) are now credited toward the norm, so the same hours give a different flex
    /// closing (and possibly a <c>FLEX_PAYOUT</c> line) than under v1. A manifest recorded under
    /// v1 is therefore refused on replay (<c>replay-evaluation-model-changed</c>, ADR-016 D10),
    /// never silently re-read under the new rule.
    /// </para>
    ///
    /// <para>
    /// <b>v3 (S148 / TASK-14811, QUAL-236)</b>, replacing v2: the classification gains the
    /// child's call-home day (<c>CHILD_SICK_CALL_HOME</c>), credited toward the norm like the
    /// child's sick days, so a period holding call-home hours closes differently than v2 would
    /// close it. A manifest recorded under v2 is therefore refused on replay
    /// (<c>replay-evaluation-model-changed</c>, ADR-016 D10). Nothing else in the arithmetic
    /// changed with v3.
    /// </para>
    ///
    /// <para>
    /// <b>v4 (QUAL-284)</b>, replacing v3: a day's absences count at most the day's per-day norm
    /// minus the hours worked that day (<c>DayAllocation</c>; ADR-043 D2). Flex credits each paid
    /// absence its allocated hours and lowers the norm by unpaid leave's, and
    /// <c>ABSENCE_CALC</c> pays the allocated hours, with no line for a row allocated 0. Where every
    /// absence fits its day, nothing changes; where a norm was lowered back in time, a period closes
    /// differently than v3 would close it, so a manifest recorded under v3 is refused on replay
    /// (<c>replay-evaluation-model-changed</c>, ADR-016 D10).
    /// </para>
    ///
    /// <para>
    /// <b><c>monthly-norm-v1</c> (ADR-043 stage 1)</b>, replacing <c>weekly-timeline-v4</c>: the month
    /// is no longer judged as a row of weeks. Flex takes the calendar month's norm, which a weekday
    /// søgnehelligdag lowers, and every hour above it, hour for hour; <c>OVERTIME_CALC</c> and
    /// <c>SUPPLEMENT_CALC</c> answer with no lines; a day of paid absence is credited its planned hours
    /// (0 on a holiday; under office hours the weekday's window × the fraction); a paid customary day
    /// given to everyone is credited as the day's first claim; a day off the flex scheme stays out of
    /// flex; the month is settled one stretch on the scheme at a time, at the institution's own caps,
    /// with no central cap and no automatic payout, and an exit from the scheme or the job closes the
    /// balance to 0 (<see cref="FlexBalanceRule"/>). Nearly every month closes differently than v4 would
    /// close it, so a manifest recorded under v4 is refused on replay
    /// (<c>replay-evaluation-model-changed</c>, ADR-016 D10). The core is no
    /// longer weekly, so the marker takes a new name rather than a fifth weekly version (ADR-043's
    /// stage map).
    /// </para>
    /// </summary>
    public const string EvaluationModel = "monthly-norm-v1";

    public static TimelineCoreResult Evaluate(TimelineCoreInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var timeline = Timeline.Create(input);

        var inPeriodDays = timeline.InPeriodDays();
        var norm = EvaluateNorm(input, timeline, inPeriodDays);
        var (flex, payouts, clipped, flexDays) = EvaluateFlex(input, timeline, inPeriodDays);

        // OVERTIME_CALC stays a row of the timeline answer, with no lines (ADR-043 D2, stage 1).
        // shortcut(QUAL-BF-018): an hour a leader ordered or accepted counts as flex like any other, with no
        // +50 % and no overtime account; upgrade when stage 2 records decided hours (ADR-043 D3, D4, D8).
        var overtime = new CalculationResult
        {
            RuleId = OvertimeRule.RuleId,
            EmployeeId = input.EmployeeId,
            Success = true,
            LineItems = []
        };

        return new TimelineCoreResult(overtime, norm, flex, payouts, clipped, flexDays);
    }

    // -------------------------------------------------------------------------------------
    // Norm check — the period's own covered days only (R6).
    // -------------------------------------------------------------------------------------
    private static CalculationResult EvaluateNorm(
        TimelineCoreInput input, Timeline timeline, IReadOnlyList<CoveredDay> inPeriodDays)
    {
        var perDayNorm = 0m;
        var annualDaysByPiece = new int[timeline.PieceCount];

        foreach (var covered in inPeriodDays)
        {
            if (ModeFor(input, timeline, covered.Day) == TimelineNormMode.Annual)
                annualDaysByPiece[covered.PieceIndex]++;
            else
                perDayNorm += DayNorm.ForDay(
                    covered.Day, covered.Piece.Config.WeeklyNormHours, covered.Piece.PartTimeFraction);
        }

        var normHours = perDayNorm;
        for (var i = 0; i < annualDaysByPiece.Length; i++)
        {
            if (annualDaysByPiece[i] == 0)
                continue;
            var piece = timeline.PieceAt(i);
            normHours += NormCheckRule.AnnualNorm(piece.Config, piece.PartTimeFraction, annualDaysByPiece[i]);
        }

        var lineItems = new List<CalculationLineItem>();
        var actualHours = 0m;
        foreach (var entry in input.Entries)
        {
            if (!timeline.IsInPeriodAndEvaluated(entry.Date))
                continue;
            actualHours += entry.Hours;
            lineItems.Add(NormCheckRule.NormalHoursLine(entry));
        }

        return NormCheckRule.BuildResult(
            input.NormRuleId,
            input.EmployeeId,
            lineItems,
            ReportedNormPeriodWeeks(input, timeline, inPeriodDays),
            normHours,
            actualHours);
    }

    /// <summary>
    /// The mode a covered day is evaluated under: the forced mode, else its week's governing
    /// config's <see cref="NormModel"/> (annual activity → annual; weekly hours → per-day sum
    /// reported with the config's norm-period length).
    /// </summary>
    private static TimelineNormMode ModeFor(TimelineCoreInput input, Timeline timeline, DateOnly day)
    {
        if (input.ForcedNormMode is { } forced)
            return forced;

        return timeline.GoverningPieceOfWeek(day).Config.NormModel == NormModel.ANNUAL_ACTIVITY
            ? TimelineNormMode.Annual
            : TimelineNormMode.MultiWeek;
    }

    private static int? ReportedNormPeriodWeeks(
        TimelineCoreInput input, Timeline timeline, IReadOnlyList<CoveredDay> inPeriodDays)
    {
        if (inPeriodDays.Count == 0)
            return input.ForcedNormMode == TimelineNormMode.Weekly ? 1 : null;

        var lastDay = inPeriodDays[^1].Day;
        return ModeFor(input, timeline, lastDay) switch
        {
            TimelineNormMode.Annual => null,
            TimelineNormMode.Weekly => 1,
            _ => NormCheckRule.EffectiveNormPeriodWeeks(
                timeline.GoverningPieceOfWeek(lastDay).Config.NormPeriodWeeks),
        };
    }

    // -------------------------------------------------------------------------------------
    // Flex — each evaluated day's figures, then the period settled one stretch on the scheme at a
    // time, each cap test at its own day's configuration (FlexBalanceRule.Settle).
    // -------------------------------------------------------------------------------------
    private static (FlexBalanceResult Flex, IReadOnlyList<CalculationLineItem> Payouts, IReadOnlyList<ClippedAbsence> Clipped, IReadOnlyList<FlexDay> Days) EvaluateFlex(
        TimelineCoreInput input, Timeline timeline, IReadOnlyList<CoveredDay> inPeriodDays)
    {
        var absencesByDay = input.Absences
            .Where(absence => timeline.IsInPeriodAndEvaluated(absence.Date))
            .GroupBy(absence => absence.Date)
            .ToDictionary(day => day.Key, day => (IReadOnlyList<AbsenceEntry>)day.ToList());

        var days = new List<(FlexDay Day, AgreementRuleConfig Config)>(inPeriodDays.Count);
        var clipped = new List<ClippedAbsence>();

        foreach (var (day, piece, _) in inPeriodDays)
        {
            var dayNorm = MonthNorm.ForDay(day, piece.Config.WeeklyNormHours, piece.PartTimeFraction);
            var dayWorked = timeline.HoursOn(day);
            var dayCredits = 0m;
            var dayReduction = 0m;

            var dayAbsences = absencesByDay.GetValueOrDefault(day) ?? [];
            var custom = timeline.CustomOn(day);
            if (dayAbsences.Count > 0 || custom is not null)
            {
                // The day's planned hours, custom and fraction come from its own piece alone, which
                // payroll freezes with the month (ADR-016 D10, ADR-043 D12).
                var allocated = AbsenceRule.AllocateDay(
                    dayAbsences,
                    AbsenceRule.DayInputsFor(day, piece.Config, piece.PartTimeFraction, dayWorked, custom));

                dayCredits = allocated.CustomCredited;
                foreach (var row in allocated.Rows)
                {
                    if (AbsenceRule.GrantsNormCredit(row.Absence.AbsenceType))
                        dayCredits += row.Allocated;
                    else if (AbsenceRule.ReducesNorm(row.Absence.AbsenceType))
                        dayReduction += row.Allocated;

                    if (row.Allocated < row.Stored)
                    {
                        clipped.Add(new ClippedAbsence
                        {
                            Date = row.Absence.Date,
                            AbsenceType = row.Absence.AbsenceType,
                            Stored = row.Stored,
                            Credited = row.Allocated,
                        });
                    }
                }
            }

            days.Add((new FlexDay(day, piece.OnFlexScheme, dayNorm, dayWorked, dayCredits, dayReduction)
            {
                FlexCapException = piece.FlexCapException,
            }, piece.Config));
        }

        var (flex, payouts) = FlexBalanceRule.Settle(
            input.EmployeeId,
            input.PreviousFlexBalance,
            days,
            input.PeriodEnd,
            input.SettlementCutoff,
            input.OnFlexSchemeDayAfter);

        // By value, so the list does not depend on the order the rows were read in.
        var clippedInOrder = clipped
            .OrderBy(c => c.Date)
            .ThenBy(c => c.AbsenceType, StringComparer.Ordinal)
            .ThenByDescending(c => c.Stored)
            .ThenByDescending(c => c.Credited)
            .ToList();

        return (flex, payouts, clippedInOrder, days.ConvertAll(d => d.Day));
    }

    // -------------------------------------------------------------------------------------
    // The timeline: which piece covers a day, the hours and the custom on it, and each week's
    // governing day.
    // -------------------------------------------------------------------------------------
    private readonly record struct CoveredDay(DateOnly Day, ResolvedPiece Piece, int PieceIndex);

    private sealed class Timeline
    {
        private readonly ResolvedPiece[] _pieces;
        private readonly DateOnly _periodStart;
        private readonly DateOnly _periodEnd;
        private readonly DateOnly? _cutoff;
        private readonly Dictionary<DateOnly, decimal> _hoursByDay;
        private readonly IReadOnlyDictionary<DateOnly, FrozenCustomaryDay> _customsByDay;
        private readonly Dictionary<DateOnly, ResolvedPiece> _governingByMonday = new();

        private Timeline(
            ResolvedPiece[] pieces,
            DateOnly periodStart,
            DateOnly periodEnd,
            DateOnly? cutoff,
            Dictionary<DateOnly, decimal> hoursByDay,
            IReadOnlyDictionary<DateOnly, FrozenCustomaryDay> customsByDay)
        {
            _pieces = pieces;
            _periodStart = periodStart;
            _periodEnd = periodEnd;
            _cutoff = cutoff;
            _hoursByDay = hoursByDay;
            _customsByDay = customsByDay;
        }

        public int PieceCount => _pieces.Length;

        public ResolvedPiece PieceAt(int index) => _pieces[index];

        public static Timeline Create(TimelineCoreInput input)
        {
            if (input.EmployeeId is null)
                throw new TimelineInputException("EmployeeId is required.");
            if (string.IsNullOrWhiteSpace(input.NormRuleId))
                throw new TimelineInputException("NormRuleId is required.");
            if (input.Pieces is null || input.Entries is null || input.Absences is null)
                throw new TimelineInputException("Pieces, Entries and Absences are required.");
            if (input.PeriodStart > input.PeriodEnd)
                throw new TimelineInputException("PeriodStart is after PeriodEnd.");

            foreach (var piece in input.Pieces)
            {
                if (piece is null || piece.Config is null)
                    throw new TimelineInputException("Every piece needs a resolved config.");
                if (piece.From > piece.To)
                    throw new TimelineInputException("A piece's From is after its To.");

                // The month norm and the planned hours read the fraction as a share of full time, so
                // every route that reaches the core is held to (0, 1] (the timeline route checks it
                // first, in RuleRegistry.EvaluateTimeline, with the same sentence).
                if (piece.PartTimeFraction <= 0m || piece.PartTimeFraction > 1m)
                    throw new TimelineInputException("A piece's PartTimeFraction must be greater than 0 and at most 1.");
            }

            // Stable order by start date; adjacent pieces may touch but never share a day.
            var sorted = input.Pieces.OrderBy(p => p.From).ToArray();
            for (var i = 1; i < sorted.Length; i++)
            {
                if (sorted[i].From <= sorted[i - 1].To)
                    throw new TimelineInputException("Timeline pieces overlap.");
            }

            var hoursByDay = new Dictionary<DateOnly, decimal>();
            foreach (var entry in input.Entries)
            {
                if (entry is null)
                    throw new TimelineInputException("Entries may not contain null.");
                hoursByDay[entry.Date] = hoursByDay.TryGetValue(entry.Date, out var sum)
                    ? sum + entry.Hours
                    : entry.Hours;
            }

            foreach (var absence in input.Absences)
            {
                if (absence is null)
                    throw new TimelineInputException("Absences may not contain null.");
            }

            return new Timeline(
                sorted, input.PeriodStart, input.PeriodEnd, input.SettlementCutoff, hoursByDay,
                AbsenceRule.CustomsByDate(input.CustomaryDays));
        }

        /// <summary>The piece covering <paramref name="day"/>, or null when no piece covers it or it is after the cutoff or after <c>PeriodEnd</c>.</summary>
        public ResolvedPiece? PieceOn(DateOnly day)
        {
            var index = PieceIndexOn(day);
            return index < 0 ? null : _pieces[index];
        }

        public bool IsInPeriodAndEvaluated(DateOnly day) =>
            day >= _periodStart && day <= _periodEnd && PieceIndexOn(day) >= 0;

        public decimal HoursOn(DateOnly day) =>
            _hoursByDay.TryGetValue(day, out var hours) ? hours : 0m;

        /// <summary>The customary day on <paramref name="day"/>, or null when none.</summary>
        public FrozenCustomaryDay? CustomOn(DateOnly day) => _customsByDay.GetValueOrDefault(day);

        /// <summary>The evaluated days inside <c>[PeriodStart, PeriodEnd]</c>, in calendar order.</summary>
        public IReadOnlyList<CoveredDay> InPeriodDays()
        {
            var days = new List<CoveredDay>();
            for (var day = _periodStart; day <= _periodEnd; day = day.AddDays(1))
            {
                var index = PieceIndexOn(day);
                if (index >= 0)
                    days.Add(new CoveredDay(day, _pieces[index], index));
            }
            return days;
        }

        /// <summary>
        /// The piece of the governing day of the Monday–Sunday week containing
        /// <paramref name="dayInWeek"/>: the latest evaluated day of that week (its Sunday when
        /// the Sunday is evaluated). The caller guarantees <paramref name="dayInWeek"/> is
        /// evaluated, so the week has at least one evaluated day.
        /// </summary>
        public ResolvedPiece GoverningPieceOfWeek(DateOnly dayInWeek)
        {
            var monday = WeeklyContext.WeekStart(dayInWeek);
            if (_governingByMonday.TryGetValue(monday, out var cached))
                return cached;

            for (var day = monday.AddDays(6); day >= monday; day = day.AddDays(-1))
            {
                var piece = PieceOn(day);
                if (piece is not null)
                {
                    _governingByMonday[monday] = piece;
                    return piece;
                }
            }

            throw new InvalidOperationException("A governing day was requested for a week with no evaluated day.");
        }

        private int PieceIndexOn(DateOnly day)
        {
            if (_cutoff is { } cutoff && day > cutoff)
                return -1;
            if (day > _periodEnd)
                return -1;

            for (var i = 0; i < _pieces.Length; i++)
            {
                if (day < _pieces[i].From)
                    return -1; // sorted: no later piece can cover an earlier day
                if (day <= _pieces[i].To)
                    return i;
            }

            return -1;
        }
    }
}
