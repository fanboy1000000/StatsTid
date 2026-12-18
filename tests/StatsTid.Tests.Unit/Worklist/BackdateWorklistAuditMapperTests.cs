using System.Text.Json;
using StatsTid.Backend.Api.AuditMappers;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Events;

namespace StatsTid.Tests.Unit.Worklist;

/// <summary>
/// S138 / TASK-13803 — projection-shape pins for the two ADR-026 audit mappers of the HR backdate
/// worklist. Each is pinned on: TENANT_TARGETED with target_org_id from the CONTEXT (the employee's
/// home Organisation, resolved in-tx by the repository) and target_resource_id = employee_id; the
/// details field set incl. the <c>action</c> discriminator; and NULL-TOLERANCE (the S66 e0d1dc3
/// lesson — the catalog-driven visibility test builds events via <c>Activator.CreateInstance</c>,
/// bypassing <c>required</c>).
/// </summary>
public sealed class BackdateWorklistAuditMapperTests
{
    private static readonly AuditProjectionContext Context = new(
        ActorId: "hr01",
        ActorPrimaryOrgId: null,
        CorrelationId: Guid.NewGuid(),
        OccurredAt: DateTimeOffset.UtcNow,
        ResolvedTargetOrgId: "STY_TARGET");

    [Fact]
    public void RowCreated_NewRow_ProjectsTenantTargeted_EmployeeResource_CreatedAction()
    {
        var mapper = new BackdateWorklistRowCreatedAuditMapper();
        var worklistId = Guid.NewGuid();
        var exportId = Guid.NewGuid();
        var triggerEventId = Guid.NewGuid();
        var @event = new BackdateWorklistRowCreated
        {
            WorklistId = worklistId,
            EmployeeId = "emp1",
            Kind = "EXPORTED_MONTH",
            Year = 2026,
            Month = 3,
            ExportId = exportId,
            TriggerKind = "PROFILE_CHANGE",
            TriggerEventId = triggerEventId,
            TriggerEffectiveFrom = new DateOnly(2026, 3, 15),
            BaselineContentHash = "h1",
            Appended = false,
            RowVersion = 1,
        };

        var row = mapper.Map(@event, Context);

        Assert.Equal(AuditVisibilityScope.TenantTargeted, row.VisibilityScope);
        Assert.Equal("STY_TARGET", row.TargetOrgId);
        Assert.Equal("emp1", row.TargetResourceId);

        using var details = JsonDocument.Parse(row.DetailsJson);
        var root = details.RootElement;
        Assert.Equal("WORKLIST_ROW_CREATED", root.GetProperty("action").GetString());
        Assert.Equal(worklistId, root.GetProperty("worklistId").GetGuid());
        Assert.Equal("emp1", root.GetProperty("employeeId").GetString());
        Assert.Equal("EXPORTED_MONTH", root.GetProperty("rowKind").GetString());
        Assert.Equal(2026, root.GetProperty("year").GetInt32());
        Assert.Equal(3, root.GetProperty("month").GetInt32());
        Assert.Equal(exportId, root.GetProperty("exportId").GetGuid());
        Assert.Equal("PROFILE_CHANGE", root.GetProperty("triggerKind").GetString());
        Assert.Equal(triggerEventId, root.GetProperty("triggerEventId").GetGuid());
        Assert.Equal("h1", root.GetProperty("baselineContentHash").GetString());
        Assert.False(root.GetProperty("appended").GetBoolean());
        Assert.Equal(1L, root.GetProperty("rowVersion").GetInt64());
    }

    [Fact]
    public void RowCreated_AppendedTrigger_SettledYear_AppendedAction_SettlementBaseline()
    {
        var mapper = new BackdateWorklistRowCreatedAuditMapper();
        var @event = new BackdateWorklistRowCreated
        {
            WorklistId = Guid.NewGuid(),
            EmployeeId = "emp1",
            Kind = "SETTLED_YEAR",
            EntitlementType = "SPECIAL_HOLIDAY",
            EntitlementYear = 2024,
            TriggerKind = "AGREEMENT_CODE_CHANGE",
            TriggerEventId = Guid.NewGuid(),
            TriggerEffectiveFrom = new DateOnly(2026, 2, 1),
            BaselineSettlementSequence = 2,
            BaselineSettlementState = "SETTLED",
            Appended = true,
            RowVersion = 2,
        };

        var row = mapper.Map(@event, Context);

        using var details = JsonDocument.Parse(row.DetailsJson);
        var root = details.RootElement;
        Assert.Equal("WORKLIST_TRIGGER_APPENDED", root.GetProperty("action").GetString());
        Assert.Equal("SETTLED_YEAR", root.GetProperty("rowKind").GetString());
        Assert.Equal("SPECIAL_HOLIDAY", root.GetProperty("entitlementType").GetString());
        Assert.Equal(2024, root.GetProperty("entitlementYear").GetInt32());
        Assert.Equal(2, root.GetProperty("baselineSettlementSequence").GetInt32());
        Assert.Equal("SETTLED", root.GetProperty("baselineSettlementState").GetString());
        Assert.True(root.GetProperty("appended").GetBoolean());
        Assert.Equal(2L, root.GetProperty("rowVersion").GetInt64());
    }

    [Fact]
    public void RowResolved_ProjectsTenantTargeted_EmployeeResource_ResolvedActionWithVersionTransition()
    {
        var mapper = new BackdateWorklistRowResolvedAuditMapper();
        var worklistId = Guid.NewGuid();
        var @event = new BackdateWorklistRowResolved
        {
            WorklistId = worklistId,
            EmployeeId = "emp1",
            Kind = "EXPORTED_MONTH",
            Year = 2026,
            Month = 3,
            ExportId = Guid.NewGuid(),
            Resolution = "RECALCULATED",
            Reason = "Re-planned",
            TriggerCount = 2,
            VersionBefore = 2,
            VersionAfter = 3,
        };

        var row = mapper.Map(@event, Context);

        Assert.Equal(AuditVisibilityScope.TenantTargeted, row.VisibilityScope);
        Assert.Equal("STY_TARGET", row.TargetOrgId);
        Assert.Equal("emp1", row.TargetResourceId);

        using var details = JsonDocument.Parse(row.DetailsJson);
        var root = details.RootElement;
        Assert.Equal("WORKLIST_ROW_RESOLVED", root.GetProperty("action").GetString());
        Assert.Equal(worklistId, root.GetProperty("worklistId").GetGuid());
        Assert.Equal("RECALCULATED", root.GetProperty("resolution").GetString());
        Assert.Equal("Re-planned", root.GetProperty("reason").GetString());
        Assert.Equal(2, root.GetProperty("triggerCount").GetInt32());
        Assert.Equal(2L, root.GetProperty("versionBefore").GetInt64());
        Assert.Equal(3L, root.GetProperty("versionAfter").GetInt64());
    }

    /// <summary>
    /// <b>F (Unit; AC-3.7, R-D91).</b> The audit row of a resolution holds exactly these keys and no block list, even
    /// when the event it projects is a stored one that still carries the retired list (read through the production
    /// <see cref="EventSerializer"/>, so the fact never names the removed member). The set is the mapper's contract as
    /// TASK-15092's report states it (the resolve event's remaining members; the optional keys are omitted when null),
    /// written as a list, so a member added back under any name fails.
    /// <para><b>Red conditions.</b> On TASK-15092's parent (<c>08d4f3d7</c>) the stored list maps onto the event and the
    /// details carry it, so the set comparison fails; a key dropped or renamed fails it too. (Mutation <c>15092-T/L-4</c>,
    /// the member restored on the event, does not trip it: the mapper's own line stays removed.)</para>
    /// </summary>
    [Fact]
    public void RowResolved_DetailsHoldExactlyTheExpectedKeys_AndNoBlockList()
    {
        var mapper = new BackdateWorklistRowResolvedAuditMapper();
        var @event = Assert.IsType<BackdateWorklistRowResolved>(EventSerializer.Deserialize("BackdateWorklistRowResolved",
            """
            {
              "eventType": "BackdateWorklistRowResolved",
              "worklistId": "11111111-1111-1111-1111-111111111111",
              "employeeId": "emp1",
              "kind": "EXPORTED_MONTH",
              "year": 2026,
              "month": 3,
              "exportId": "22222222-2222-2222-2222-222222222222",
              "resolution": "HANDLED_MANUALLY",
              "reason": "Paid out by hand",
              "blockedBy": ["QUAL-149"],
              "triggerCount": 2,
              "versionBefore": 2,
              "versionAfter": 3,
              "eventId": "aaaaaaaa-0000-0000-0000-000000000010",
              "occurredAt": "2026-03-20T08:00:00Z",
              "version": 1
            }
            """));

        using var details = JsonDocument.Parse(mapper.Map(@event, Context).DetailsJson);
        var keys = details.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();

        // S150 R-D91: the keys the resolution's audit row holds, for an exported-month row (the entitlement keys are omitted when null).
        var expected = new[]
        {
            "action", "worklistId", "employeeId", "rowKind", "year", "month", "exportId", "resolution", "reason",
            "triggerCount", "versionBefore", "versionAfter",
        }.OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(expected, keys);
    }

    [Fact]
    public void BothMappers_NullTolerant_OnActivatorBuiltEvents()
    {
        var created = (BackdateWorklistRowCreated)Activator.CreateInstance(typeof(BackdateWorklistRowCreated))!;
        var resolved = (BackdateWorklistRowResolved)Activator.CreateInstance(typeof(BackdateWorklistRowResolved))!;

        var createdRow = new BackdateWorklistRowCreatedAuditMapper().Map(created, Context);
        var resolvedRow = new BackdateWorklistRowResolvedAuditMapper().Map(resolved, Context);

        Assert.Equal(AuditVisibilityScope.TenantTargeted, createdRow.VisibilityScope);
        Assert.Equal(AuditVisibilityScope.TenantTargeted, resolvedRow.VisibilityScope);
        Assert.Null(createdRow.TargetResourceId);
        Assert.Null(resolvedRow.TargetResourceId);
        Assert.Equal("STY_TARGET", createdRow.TargetOrgId);
        Assert.Equal("STY_TARGET", resolvedRow.TargetOrgId);
        using var createdDetails = JsonDocument.Parse(createdRow.DetailsJson);
        using var resolvedDetails = JsonDocument.Parse(resolvedRow.DetailsJson);
        Assert.Equal(JsonValueKind.Object, createdDetails.RootElement.ValueKind);
        Assert.Equal(JsonValueKind.Object, resolvedDetails.RootElement.ValueKind);
    }
}
