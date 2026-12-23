namespace StatsTid.SharedKernel.Events;

/// <summary>
/// A project got another name. Never emitted for a rename to the name it already has.
/// Stream: <c>project-{projectId}</c>. TENANT_TARGETED audit, the project's organisation.
/// </summary>
public sealed class ProjectRenamed : DomainEventBase
{
    public override string EventType => "ProjectRenamed";

    public required Guid ProjectId { get; init; }
    public required string OrgId { get; init; }
    public required string ProjectCode { get; init; }
    public required string NameBefore { get; init; }
    public required string NameAfter { get; init; }
}
