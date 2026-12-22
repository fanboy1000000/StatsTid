using System.Text.Json;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Serialization;
using StatsTid.SharedKernel.Events;

namespace StatsTid.Backend.Api.AuditMappers;

public sealed class WageTypeMappingUpdatedAuditMapper : IAuditProjectionMapper<WageTypeMappingUpdated>
{
    public AuditProjectionRowData Map(WageTypeMappingUpdated @event, AuditProjectionContext context)
    {
        var details = new
        {
            timeType = @event.TimeType,
            wageType = @event.WageType,
            okVersion = @event.OkVersion,
            agreementCode = @event.AgreementCode,
            position = @event.Position,
            effectiveFrom = @event.EffectiveFrom,
            effectiveTo = @event.EffectiveTo,
        };
        return new AuditProjectionRowData(
            VisibilityScope: AuditVisibilityScope.GlobalTenantVisible,
            TargetOrgId: null,
            TargetResourceId: $"{@event.TimeType}:{@event.AgreementCode}:{@event.OkVersion}:{@event.Position}",
            DetailsJson: JsonSerializer.Serialize(details, AuditMapperJsonOptions.Default));
    }
}
