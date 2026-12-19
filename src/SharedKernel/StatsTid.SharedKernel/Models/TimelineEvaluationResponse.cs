namespace StatsTid.SharedKernel.Models;

/// <summary>
/// S145 / TASK-14505 — response of the Rule Engine's <c>POST /api/rules/evaluate-timeline</c>.
/// Shared because payroll deserializes it (the <see cref="FlexEvaluationResponse"/> precedent).
///
/// <para>
/// <see cref="Results"/> carries the three per-plan results in a fixed order:
/// <c>OVERTIME_CALC</c> (no lines: every hour above the month's norm is flex until stage 2, ADR-043 D2),
/// <c>NORM_CHECK_37H</c> (norm totals and one <c>NORMAL_HOURS</c> line per in-period entry), and
/// <c>FLEX_BALANCE</c> (a <c>FLEX_PAYOUT</c> line for each cap test that paid hours above the plus cap 1:1
/// under the configured action, or none). <see cref="Flex"/> carries the flex balances, the month's
/// settlement one stretch on the flex scheme at a time (the cap state, the removed hours, the exits and
/// their sums, the minus-cap breach and the daily-cap excess; ADR-043 D6), and the absence rows whose day
/// clipped them (<see cref="FlexEvaluationResponse.ClippedAbsences"/>).
/// <see cref="EvaluationModel"/> names the arithmetic version (<c>monthly-norm-v1</c>, ADR-043 stage 1):
/// payroll records it so a replay can refuse a changed engine by name. The agreement
/// configurations are not echoed: the engine computes only with those the request carries, and payroll
/// freezes what it sent (ADR-043 D12, ADR-016 D10).
/// </para>
/// </summary>
public sealed class TimelineEvaluationResponse
{
    public required List<CalculationResult> Results { get; init; }
    public required FlexEvaluationResponse Flex { get; init; }
    public required string EvaluationModel { get; init; }
}
