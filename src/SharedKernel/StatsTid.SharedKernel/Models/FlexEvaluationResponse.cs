using System.Text.Json.Serialization;

namespace StatsTid.SharedKernel.Models;

/// <summary>
/// Typed response DTO for the flex evaluation endpoint.
/// Includes standard CalculationResult fields (PAT-006) plus flex-specific fields.
/// </summary>
public sealed class FlexEvaluationResponse
{
    // Standard fields (PAT-006: unified response format)
    public required string RuleId { get; init; }
    public required string EmployeeId { get; init; }
    public required bool Success { get; init; }
    public required List<CalculationLineItem> LineItems { get; init; }
    public string? ErrorMessage { get; init; }

    // Flex-specific fields
    public required decimal PreviousBalance { get; init; }
    public required decimal NewBalance { get; init; }
    public required decimal Delta { get; init; }
    public required decimal WorkedHours { get; init; }
    public required decimal AbsenceNormCredits { get; init; }
    public required decimal EffectiveNorm { get; init; }
    public required decimal ExcessForPayout { get; init; }

    /// <summary>
    /// Every absence row of the period's evaluated days that counted for less than its stored hours,
    /// because its day's room ran out (<see cref="Calendar.DayAllocation"/>; QUAL-284): by date, then
    /// code. A row that counted for 0 has no <c>ABSENCE_CALC</c> pay line, and is named here. Null, and
    /// so absent from the JSON, when no row was clipped: a response without clips keeps its old shape.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<ClippedAbsence>? ClippedAbsences { get; init; }
}
