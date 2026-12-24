using System.Text.Json;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Serialization;

namespace StatsTid.Backend.Api.AuditMappers;

/// <summary>
/// ADR-026 D2. <see cref="IAuditProjectionMapper{TEvent}"/> for <see cref="AbsenceTypeVisibilityChanged"/>.
/// TENANT_TARGETED; target_org_id = the organisation whose choice changed (from the event), never the
/// actor's; target_resource_id = the absence type.
/// </summary>
public sealed class AbsenceTypeVisibilityChangedAuditMapper : IAuditProjectionMapper<AbsenceTypeVisibilityChanged>
{
    public AuditProjectionRowData Map(AbsenceTypeVisibilityChanged @event, AuditProjectionContext context)
    {
        var details = new
        {
            orgId = @event.OrgId,
            absenceType = @event.AbsenceType,
            isHidden = @event.IsHidden,
        };
        return new AuditProjectionRowData(
            VisibilityScope: AuditVisibilityScope.TenantTargeted,
            TargetOrgId: @event.OrgId,
            TargetResourceId: @event.AbsenceType,
            DetailsJson: JsonSerializer.Serialize(details, AuditMapperJsonOptions.Default));
    }
}
