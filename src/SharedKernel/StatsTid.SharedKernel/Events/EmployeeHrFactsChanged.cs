namespace StatsTid.SharedKernel.Events;

/// <summary>
/// S148 C-11 (ADR-043 D4). A write to the dated <c>employee_hr_facts</c> row of a person (the
/// overtime regime and "on the flex scheme"). Carries the row's state AFTER the write. Emitted on
/// the employee's stream; rides ONE transaction with the row, its <c>employee_hr_facts_audit</c>
/// row and the outbox append (ADR-018 D3). Emitted since S148 by the HR-facts PUT (TASK-14836,
/// <c>EmployeeHrFactsEndpoints</c>). Every nullable member is NON-required (S66 round-trip
/// lesson).
/// </summary>
public sealed class EmployeeHrFactsChanged : DomainEventBase
{
    public override string EventType => "EmployeeHrFactsChanged";

    public required string EmployeeId { get; init; }
    public required Guid FactsId { get; init; }

    /// <summary>CREATED, UPDATED, SUPERSEDED, VOIDED (a row not yet started, cancelled; its status becomes VOIDED) or REPLACED (a row not yet started, voided and replaced by a new row in one write).
    /// Which row <see cref="FactsId"/> names follows SUPERSEDED's convention, the event carrying the row state
    /// AFTER the write: SUPERSEDED and REPLACED name the NEW row in <see cref="FactsId"/> and the row it replaced
    /// in <see cref="PrecedingFactsId"/> (for REPLACED, the voided row; the predecessor, the ACTIVE row that ended
    /// on the voided row's start, now ends on the new row's start). VOIDED names the voided row in
    /// <see cref="FactsId"/> and, in <see cref="PrecedingFactsId"/>, the predecessor it reopened (its end cleared,
    /// so it is the open row again), or null when no row was reopened and the person has no open row.</summary>
    public required string Action { get; init; }

    public string? OvertimeRegime { get; init; }
    public bool? OnFlexScheme { get; init; }
    public required DateOnly EffectiveFrom { get; init; }
    public DateOnly? EffectiveTo { get; init; }

    public Guid? PrecedingFactsId { get; init; }
    public long? VersionBefore { get; init; }
    public required long VersionAfter { get; init; }
}
