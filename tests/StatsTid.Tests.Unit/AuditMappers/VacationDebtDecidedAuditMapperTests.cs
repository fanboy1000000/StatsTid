using System.Text.Json;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.AuditMappers;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Events;

namespace StatsTid.Tests.Unit.AuditMappers;

/// <summary>
/// TASK-15706, criterion 15 (storage): the event's serializer registration and round trip, and the audit-page
/// row. The reason of a decision is in neither.
/// </summary>
public class VacationDebtDecidedAuditMapperTests
{
    private static readonly AuditProjectionContext Context = new(
        ActorId: "HR001",
        ActorPrimaryOrgId: "ORG_A",
        CorrelationId: Guid.NewGuid(),
        OccurredAt: DateTimeOffset.UtcNow,
        ResolvedTargetOrgId: "ORG_EMP");

    private static VacationDebtDecided Event() => new()
    {
        EmployeeId = "EMP042",
        EntitlementYear = 2025,
        Cause = "ERROR_OR_CORRECTION",
        Outcome = "CLAIMED",
        DaysOwed = 3.0125m,
    };

    [Fact]
    public void RoundTrip_PreservesEveryMember()
    {
        var original = Event();

        var result = Assert.IsType<VacationDebtDecided>(
            EventSerializer.Deserialize(original.EventType, EventSerializer.Serialize(original)));

        Assert.Equal("VacationDebtDecided", result.EventType);
        Assert.Equal(original.EventId, result.EventId);
        Assert.Equal("EMP042", result.EmployeeId);
        Assert.Equal(2025, result.EntitlementYear);
        Assert.Equal("ERROR_OR_CORRECTION", result.Cause);
        Assert.Equal("CLAIMED", result.Outcome);
        Assert.Equal(3.0125m, result.DaysOwed);
    }

    [Fact]
    public void Mapper_ProjectsTenantTargetedRow_WithTheFiveEventMembers()
    {
        var row = new VacationDebtDecidedAuditMapper().Map(Event(), Context);

        Assert.Equal(AuditVisibilityScope.TenantTargeted, row.VisibilityScope);
        Assert.Equal("ORG_EMP", row.TargetOrgId);
        Assert.Equal("EMP042", row.TargetResourceId);

        using var details = JsonDocument.Parse(row.DetailsJson);
        var root = details.RootElement;
        // The exact field set: a reason added here would be shown on the audit page.
        Assert.Equal(
            new[] { "kind", "employeeId", "entitlementYear", "cause", "outcome", "daysOwed" },
            root.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal("VacationDebtDecided", root.GetProperty("kind").GetString());
        Assert.Equal("EMP042", root.GetProperty("employeeId").GetString());
        Assert.Equal(2025, root.GetProperty("entitlementYear").GetInt32());
        Assert.Equal("ERROR_OR_CORRECTION", root.GetProperty("cause").GetString());
        Assert.Equal("CLAIMED", root.GetProperty("outcome").GetString());
        Assert.Equal(3.0125m, root.GetProperty("daysOwed").GetDecimal());
    }

    [Fact]
    public void Mapper_NullTolerant_OnActivatorInstance()
    {
        var @event = (VacationDebtDecided)Activator.CreateInstance(typeof(VacationDebtDecided))!;

        var row = new VacationDebtDecidedAuditMapper().Map(@event, Context); // must not NRE

        Assert.Equal(string.Empty, row.TargetResourceId);
        using var details = JsonDocument.Parse(row.DetailsJson);
        Assert.Equal("VacationDebtDecided", details.RootElement.GetProperty("kind").GetString());
    }
}
