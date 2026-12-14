using System.Text.Json.Serialization;

namespace StatsTid.SharedKernel.Models;

/// <summary>
/// Typed response DTO for the flex evaluation endpoint.
/// Includes standard CalculationResult fields (PAT-006) plus flex-specific fields.
///
/// <para>
/// The period's flex is settled one stretch on the flex scheme at a time, at the institution's own caps
/// (ADR-043 D6; the Rule Engine's <c>FlexBalanceRule</c>). <see cref="NewBalance"/> is the closing, and
/// closing = <see cref="PreviousBalance"/> + <see cref="Delta"/> − <see cref="CapRemovedHours"/> −
/// <see cref="ExitForfeitedHours"/> + <see cref="ExitDeficitHours"/>, a null read as 0. The members from
/// <see cref="CapState"/> on are optional, non-positional and omitted from the JSON when null, as
/// <see cref="ClippedAbsences"/> is, so a reader or a stub written without them keeps working.
/// </para>
/// </summary>
public sealed class FlexEvaluationResponse
{
    // Standard fields (PAT-006: unified response format)
    public required string RuleId { get; init; }
    public required string EmployeeId { get; init; }
    public required bool Success { get; init; }

    /// <summary>
    /// The <c>FLEX_PAYOUT</c> lines: one per cap test that paid hours above the plus cap 1:1 under the
    /// configured action <c>PAY_1_1</c>, dated that test's day. Empty when none.
    /// </summary>
    public required List<CalculationLineItem> LineItems { get; init; }
    public string? ErrorMessage { get; init; }

    // Flex-specific fields
    public required decimal PreviousBalance { get; init; }
    public required decimal NewBalance { get; init; }
    public required decimal Delta { get; init; }
    public required decimal WorkedHours { get; init; }
    public required decimal AbsenceNormCredits { get; init; }
    public required decimal EffectiveNorm { get; init; }

    /// <summary>
    /// The hours paid 1:1 under the configured action <c>PAY_1_1</c>, summed over the period's cap tests:
    /// the hours of <see cref="LineItems"/>. 0 when none. No hours are paid above a central cap, which
    /// does not exist (ADR-043 D6).
    /// </summary>
    public required decimal ExcessForPayout { get; init; }

    /// <summary>
    /// Every absence row of the period's evaluated days that counted for less than its stored hours,
    /// because its day's room ran out (<see cref="Calendar.DayAllocation"/>; QUAL-284): by date, then
    /// code. A row that counted for 0 has no <c>ABSENCE_CALC</c> pay line, and is named here. Null, and
    /// so absent from the JSON, when no row was clipped: a response without clips keeps its old shape.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<ClippedAbsence>? ClippedAbsences { get; init; }

    /// <summary>
    /// The outcome of the period's last cap test: <c>NO_CAP_CONFIGURED</c>, <c>WITHIN_CAP</c>,
    /// <c>FORFEITED</c>, <c>PAID_1_1</c> or <c>EXCEPTION</c> (the month-end test kept hours above the plus
    /// cap under a manager's exception, ADR-043 D6; a test before an exit runs as without one, so
    /// <see cref="CapRemovedHours"/> can still be above 0); <c>OFF_SCHEME</c> when the period holds evaluated
    /// days but none on the flex scheme, so no test ran. Null when no day was evaluated.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CapState { get; init; }

    /// <summary>The hours removed above the plus cap, summed over every cap test (0 when none). Null when <see cref="CapState"/> is.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? CapRemovedHours { get; init; }

    /// <summary>The period's exits in date order (<see cref="FlexExit"/>). Null when the period holds none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<FlexExit>? Exits { get; init; }

    /// <summary>The positive balances the exits closed, summed (≥ 0). Null when the period holds no exit.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? ExitForfeitedHours { get; init; }

    /// <summary>
    /// The negative balances the exits closed, as a sum of hours owed (≥ 0): recorded and shown to HR,
    /// never deducted (ADR-043 provisional item 8). Null when the period holds no exit.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? ExitDeficitHours { get; init; }

    /// <summary>The last exit's kind, <c>LEAVER</c> or <c>LEFT_SCHEME</c>. Null when the period holds no exit.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LastExitKind { get; init; }

    /// <summary>The last exit's date. Null when the period holds no exit.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? LastExitDate { get; init; }

    /// <summary>
    /// How far the balance at the month-end cap test lies below the minus cap, <c>max(0, −balance − minus
    /// cap)</c>: recorded and shown to the leader, never deducted (ADR-043 provisional item 11). 0 when the
    /// test ran within the cap; null when no month-end test ran (the last stretch ended in an exit, or no
    /// day was on the scheme) or that day's configuration sets no minus cap.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? MinusCapBreachHours { get; init; }

    /// <summary>
    /// The hours worked on the flex scheme above each day's daily credit cap, summed (0 when none): they
    /// count toward no flex. Null when <see cref="CapState"/> is.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? DailyCapExcessHours { get; init; }
}

/// <summary>
/// One exit from the flex scheme in a pay period (ADR-043 D6; r3.1 S1-6, S1-8): the end of a stretch on
/// the scheme at which the balance, after that stretch's cap test, was closed to 0 — a positive balance
/// forfeited, a negative one recorded as a deficit, never deducted.
/// </summary>
public sealed record FlexExit
{
    /// <summary>The last day on the scheme: a leaver's last employed day, or the day before the first day off.</summary>
    public required DateOnly Date { get; init; }

    /// <summary><c>LEAVER</c> (the employment ended) or <c>LEFT_SCHEME</c> (HR took the person off the flex scheme).</summary>
    public required string Kind { get; init; }

    /// <summary>The balance the exit closed, after the stretch's cap test, signed: positive forfeited, negative a deficit.</summary>
    public required decimal Balance { get; init; }
}
