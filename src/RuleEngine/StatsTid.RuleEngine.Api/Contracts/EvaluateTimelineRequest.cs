using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Segmentation;

namespace StatsTid.RuleEngine.Api.Contracts;

/// <summary>
/// Body of <c>POST /api/rules/evaluate-timeline</c>: one call evaluates a pay period's overtime row
/// (no lines since <c>monthly-norm-v1</c>), the norm check and flex over the calendar month's norm
/// (ADR-043 D1, D2).
///
/// <para>
/// <c>PeriodStart..PeriodEnd</c> is the pay period. <c>SettlementCutoff</c>, when set, is the leaver's
/// last employed day, which payroll freezes as the employment window's end when that is on or before
/// <c>PeriodEnd</c> (R41): no later day is evaluated, and the stretch on the flex scheme that ends on it
/// ends in the <c>LEAVER</c> exit, its balance closed to 0 (ADR-043 D6); else null. <c>Pieces</c>
/// cover every employed day to evaluate; a piece may also start before the period, because a replay
/// sends a month's pieces exactly as they were frozen (ADR-016 D10), and no result reads a day before
/// <c>PeriodStart</c>; days no piece covers are not evaluated. Each piece carries its own agreement
/// configuration, resolved by the caller; the engine reads none of its own (ADR-043 D12, R-8). A config
/// names one OK version, so a piece lies inside one OK version: the caller cuts at 1 April, and a piece
/// across it is refused. Server-to-server only (payroll); the pieces carry no employment dates beyond
/// what the caller already holds (ADR-040 D7 unaffected).
/// </para>
///
/// <para>
/// A manager's exception to the flex cap for the month (ADR-043 D6; HRP-029) arrives on the pieces
/// (<see cref="TimelinePieceRequest.FlexCapException"/>): every piece holding a day of the period must
/// carry the same value, else the request is refused with the route's fixed sentence. It reaches only
/// the month-end cap test, which then removes nothing; a cap test just before an exit runs as without
/// one (R-D73 item 3). A request without it is evaluated with no exception, so a month recorded without
/// one replays unchanged and the evaluation model stays <c>monthly-norm-v1</c>.
/// </para>
/// </summary>
public sealed class EvaluateTimelineRequest
{
    public required string EmployeeId { get; init; }
    public required DateOnly PeriodStart { get; init; }
    public required DateOnly PeriodEnd { get; init; }
    public DateOnly? SettlementCutoff { get; init; }
    public required List<TimelinePieceRequest> Pieces { get; init; }
    public required List<TimeEntry> Entries { get; init; }
    public required List<AbsenceEntry> Absences { get; init; }

    /// <summary>The opening flex balance. Required: a missing balance must never read as 0.</summary>
    public required decimal PreviousFlexBalance { get; init; }

    /// <summary>
    /// The customary days the caller froze for the period (ADR-043 D9; the runs'
    /// <see cref="FrozenConfigRun.CustomaryDays"/> lists, one list for the whole request): at most one
    /// entry per date, the one custom that counts that day. Only a <c>PAID_DAY_OFF</c> given to
    /// everyone (<c>GIVEN_TO_ALL</c>) is credited, as the first claim on the planned hours the day's work
    /// leaves; an
    /// <c>ON_REQUEST</c> entry and a <c>CLOSURE_DAY</c> credit nothing. Optional: null or absent reads
    /// as no customary day. A null entry or two entries for one date are refused with the route's
    /// fixed sentence.
    /// </summary>
    public List<FrozenCustomaryDay>? CustomaryDays { get; init; }

    /// <summary>
    /// Whether the person is on the flex scheme on the day after <c>PeriodEnd</c>, as the caller resolved
    /// and froze it on the last piece (<see cref="FrozenPiece.OnFlexSchemeDayAfter"/>; ADR-043 D2, O-2: an
    /// exit sits in the month holding the last day on the scheme). False ends a stretch on the scheme that
    /// reaches <c>PeriodEnd</c> in a <c>LEFT_SCHEME</c> exit dated <c>PeriodEnd</c>. Optional: null or absent
    /// is no exit at the period's end.
    /// </summary>
    public bool? OnFlexSchemeDayAfter { get; init; }
}

/// <summary>
/// One stretch of the timeline: the days <c>[From, To]</c> (inclusive) under one part-time
/// fraction, agreement, position, agreement configuration, flex membership and flex-cap exception. The
/// OK version is not sent; the engine derives it from the dates, and the piece's days must all fall
/// under one (A-10).
/// </summary>
public sealed class TimelinePieceRequest
{
    public required DateOnly From { get; init; }
    public required DateOnly To { get; init; }
    public required decimal PartTimeFraction { get; init; }
    public required string AgreementCode { get; init; }
    public string? Position { get; init; }

    /// <summary>
    /// The agreement configuration in force on the piece's days, resolved by the caller for its
    /// agreement, OK version and position (ADR-043 D12, R-8). It must name the piece's agreement
    /// code and the OK version of its days (A-10). Nullable, never <c>required</c>: a piece without
    /// one is refused with the route's fixed sentence, not by the JSON binder.
    /// </summary>
    public AgreementRuleConfig? Config { get; init; }

    /// <summary>
    /// Whether the person is on the flex scheme over the piece, as the caller resolved and froze it
    /// (<see cref="FrozenPiece.OnFlexScheme"/>; ADR-043 D2). A day off the scheme keeps its pay lines,
    /// and its norm, worked hours and credits stay out of flex. Optional: null or absent reads as on.
    /// </summary>
    public bool? OnFlexScheme { get; init; }

    /// <summary>
    /// Whether a manager's exception to the flex cap holds for the month (ADR-043 D6; HRP-029), as the
    /// caller resolved and froze it: the month-end cap test then removes nothing. The same on every piece
    /// holding a day of the period, compared by meaning (true against not true). Optional: null, absent
    /// or false reads as no exception.
    /// </summary>
    public bool? FlexCapException { get; init; }
}
