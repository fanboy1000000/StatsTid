namespace StatsTid.SharedKernel.Events;

/// <summary>
/// An organisation's administrator hid an absence type, or showed a hidden one again. Written only
/// when the stored choice changed.
/// Stream: <c>org-{orgId}</c>. TENANT_TARGETED audit, the organisation itself.
/// </summary>
public sealed class AbsenceTypeVisibilityChanged : DomainEventBase
{
    public override string EventType => "AbsenceTypeVisibilityChanged";

    public required string OrgId { get; init; }
    public required string AbsenceType { get; init; }
    public required bool IsHidden { get; init; }
}
