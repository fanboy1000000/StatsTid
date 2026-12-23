namespace StatsTid.SharedKernel.Events;

/// <summary>
/// A project was created in an organisation.
/// Stream: <c>project-{projectId}</c>. TENANT_TARGETED audit, the project's organisation.
/// </summary>
public sealed class ProjectCreated : DomainEventBase
{
    public override string EventType => "ProjectCreated";

    public required Guid ProjectId { get; init; }
    public required string OrgId { get; init; }
    public required string ProjectCode { get; init; }
    /// <summary>Always null: a new project has no earlier name.</summary>
    public string? NameBefore { get; init; }
    public required string NameAfter { get; init; }
}
