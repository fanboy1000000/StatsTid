namespace StatsTid.SharedKernel.Events;

/// <summary>
/// TASK-15706: HR decided, or changed the decision, about vacation days a person owes from a finished
/// vacation year. It records the decision only: StatsTid moves no days and deducts no pay because of it.
///
/// <para>
/// <b>The reason is left out on purpose.</b> It is HR's free text and stays in
/// <c>vacation_debt_decisions</c> and its audit table. Who decided and when come from the base class.
/// </para>
///
/// <para>Stream: <c>employee-{EmployeeId}</c>.</para>
/// </summary>
public sealed class VacationDebtDecided : DomainEventBase
{
    public override string EventType => "VacationDebtDecided";

    public required string EmployeeId { get; init; }

    /// <summary>The vacation year, named by the calendar year it starts in (2025 = 2025/26).</summary>
    public int EntitlementYear { get; init; }

    /// <summary><c>AGREED_ADVANCE</c> or <c>ERROR_OR_CORRECTION</c>.</summary>
    public required string Cause { get; init; }

    /// <summary><c>CLAIMED</c>, <c>GIVEN_UP</c> or <c>WITHDRAWN</c>.</summary>
    public required string Outcome { get; init; }

    /// <summary>The days owed when the decision was made; 0 for a withdrawn claim.</summary>
    public decimal DaysOwed { get; init; }
}
