namespace StatsTid.SharedKernel.Events;

/// <summary>
/// A project was closed (<c>is_active = FALSE</c>), which removes it from every employee's choices.
/// The name does not change, so both names are the same.
/// Stream: <c>project-{projectId}</c>. TENANT_TARGETED audit, the project's organisation.
/// </summary>
public sealed class ProjectDeactivated : DomainEventBase
{
    public override string EventType => "ProjectDeactivated";

    public required Guid ProjectId { get; init; }
    public required string OrgId { get; init; }
    public required string ProjectCode { get; init; }
    public required string NameBefore { get; init; }
    public required string NameAfter { get; init; }
}
