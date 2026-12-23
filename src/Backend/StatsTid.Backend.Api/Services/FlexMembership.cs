using StatsTid.Infrastructure;

namespace StatsTid.Backend.Api.Services;

/// <summary>
/// Whether a person is on the flex scheme on a day, from HR's dated facts (ADR-043 D2, D4): the Backend's one
/// reading, so the month screen and the send refusal agree. Payroll resolves the same rule on its own rows
/// (<c>PeriodCalculationService.IsOnFlexScheme</c>).
/// </summary>
internal static class FlexMembership
{
    /// <summary>
    /// The answer of the row in force on <paramref name="day"/> (end-exclusive, ADR-018 D8; the latest start wins,
    /// <see cref="EmployeeHrFactsRepository.GetCoveringAsync"/>'s rule). No row, or a row that does not answer, is on.
    /// <paramref name="rowsByStart"/> comes ordered by start
    /// (<see cref="EmployeeHrFactsRepository.GetOverlappingAsync"/>), so the last row in force is the latest.
    /// </summary>
    internal static bool IsOnScheme(IReadOnlyList<EmployeeHrFactsRow> rowsByStart, DateOnly day) =>
        rowsByStart.LastOrDefault(row =>
            row.EffectiveFrom <= day && (row.EffectiveTo is null || row.EffectiveTo > day))?.OnFlexScheme ?? true;
}
