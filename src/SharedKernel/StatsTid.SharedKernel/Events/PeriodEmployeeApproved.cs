namespace StatsTid.SharedKernel.Events;

public sealed class PeriodEmployeeApproved : DomainEventBase
{
    public override string EventType => "PeriodEmployeeApproved";
    public required Guid PeriodId { get; init; }
    public required string EmployeeId { get; init; }
    public required string OrgId { get; init; }
    public required DateOnly PeriodStart { get; init; }
    public required DateOnly PeriodEnd { get; init; }
    /// <summary>
    /// The blank weekdays the sender accepted, as the server worked them out at the send; empty when there were
    /// none (QUAL-335). Null only on an event stored before the field existed.
    /// </summary>
    public IReadOnlyList<DateOnly>? BlankWeekdays { get; init; }
}
