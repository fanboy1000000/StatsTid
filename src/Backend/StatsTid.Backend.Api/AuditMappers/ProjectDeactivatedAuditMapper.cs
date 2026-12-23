using System.Text.Json;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Serialization;

namespace StatsTid.Backend.Api.AuditMappers;

/// <summary>
/// ADR-026 D2. <see cref="IAuditProjectionMapper{TEvent}"/> for <see cref="ProjectDeactivated"/>.
/// TENANT_TARGETED; target_org_id = the project's organisation (from the event), never the
/// actor's; target_resource_id = the project id.
/// </summary>
public sealed class ProjectDeactivatedAuditMapper : IAuditProjectionMapper<ProjectDeactivated>
{
    public AuditProjectionRowData Map(ProjectDeactivated @event, AuditProjectionContext context)
    {
        var details = new
        {
            projectId = @event.ProjectId,
            projectCode = @event.ProjectCode,
            nameBefore = @event.NameBefore,
            nameAfter = @event.NameAfter,
        };
        return new AuditProjectionRowData(
            VisibilityScope: AuditVisibilityScope.TenantTargeted,
            TargetOrgId: @event.OrgId,
            TargetResourceId: @event.ProjectId.ToString(),
            DetailsJson: JsonSerializer.Serialize(details, AuditMapperJsonOptions.Default));
    }
}
