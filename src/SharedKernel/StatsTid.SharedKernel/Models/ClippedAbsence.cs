namespace StatsTid.SharedKernel.Models;

/// <summary>
/// One absence row that counted for less than its stored hours on its day (QUAL-284), because the
/// day's room ran out: a day's absence counts at most the day's planned hours minus the hours worked
/// (<see cref="Calendar.DayAllocation"/>; ADR-043 D2). It is how a clip is never silent: the Rule
/// Engine lists every such row in <see cref="FlexEvaluationResponse.ClippedAbsences"/>, and a row that
/// counted for 0 carries no <c>ABSENCE_CALC</c> pay line, so this record is its only trace.
/// </summary>
public sealed record ClippedAbsence
{
    /// <summary>The absence's date.</summary>
    public required DateOnly Date { get; init; }

    /// <summary>The stored absence code (<see cref="AbsenceTypes"/>).</summary>
    public required string AbsenceType { get; init; }

    /// <summary>
    /// The hours the row is stored at (for a row stored at 0 h, the day it stands for at the
    /// employee's fraction, <c>AbsenceRule.EffectiveHours</c>).
    /// </summary>
    public required decimal Stored { get; init; }

    /// <summary>
    /// The hours the row counted for, below <see cref="Stored"/>: credited toward the norm for a
    /// paid absence, taken off the norm for unpaid leave. 0 when nothing was left for it.
    /// </summary>
    public required decimal Credited { get; init; }
}
