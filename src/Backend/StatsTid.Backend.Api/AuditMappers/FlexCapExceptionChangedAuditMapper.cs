using System.Text.Json;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Serialization;
using StatsTid.SharedKernel.Events;

namespace StatsTid.Backend.Api.AuditMappers;

/// <summary>
/// ADR-043 D6 (HRP-029; ADR-026 D2). <see cref="IAuditProjectionMapper{TEvent}"/> for
/// <see cref="FlexCapExceptionChanged"/>. TENANT_TARGETED; target_org_id = the context's resolved target
/// organisation (the person's, as the route's tree lock found it); target_resource_id = the employee id. The
/// details carry every event member, the authority arms (<c>decidedVia</c>, <c>revokedVia</c>) included.
/// </summary>
public sealed class FlexCapExceptionChangedAuditMapper : IAuditProjectionMapper<FlexCapExceptionChanged>
{
    public AuditProjectionRowData Map(FlexCapExceptionChanged @event, AuditProjectionContext context)
    {
        var details = new
        {
            employeeId = @event.EmployeeId,
            exceptionId = @event.ExceptionId,
            action = @event.Action,
            year = @event.Year,
            month = @event.Month,
            status = @event.Status,
            decidedBy = @event.DecidedBy,
            decidedVia = @event.DecidedVia,
            decidedAt = @event.DecidedAt,
            revokedBy = @event.RevokedBy,
            revokedVia = @event.RevokedVia,
            revokedAt = @event.RevokedAt,
            versionBefore = @event.VersionBefore,
            versionAfter = @event.VersionAfter,
        };
        return new AuditProjectionRowData(
            VisibilityScope: AuditVisibilityScope.TenantTargeted,
            TargetOrgId: context.ResolvedTargetOrgId,
            TargetResourceId: @event.EmployeeId,
            DetailsJson: JsonSerializer.Serialize(details, AuditMapperJsonOptions.Default));
    }
}
