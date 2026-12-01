using System.Text.Json;
using StatsTid.Backend.Api.AuditMappers;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Events;

namespace StatsTid.Tests.Unit.AuditMappers;

/// <summary>
/// S150 TASK-15003-T (R21; AC-0.7) — the audit row of <see cref="EntitlementBalanceRevalued"/> says what caused the
/// re-count and, for a settled holiday year, how much was withheld and what is still pending.
///
/// <para><b>Plain language.</b> When a booking's days change in a holiday year that is already settled, the year's
/// counted total stays frozen and a "pending" figure records the difference. The audit row for that change must say
/// so: which kind of write caused it (a Skema save), how much was withheld (0.0286 days) and what the pending figure
/// is afterwards (0.5286). Without them an auditor could not reconstruct why the counted total did not move. In an
/// open year the two figures do not exist and the row carries neither; an event stored before the trigger kind
/// existed reads as a profile change, the only writer then.</para>
///
/// <para>The details are read by member name from the JSON the mapper writes, and the figures are the ones the
/// event was built with (never copied from the mapper's output). <b>Kind N</b> (the mapper's new members). Proved
/// red by the mutation 15003-T/M-3 (the mapper drops <c>pendingUsedDeltaAfter</c> from its details).</para>
///
/// <para>Red conditions: <c>triggerKind</c> not the event's, <c>withheldUsedDelta</c> or <c>pendingUsedDeltaAfter</c>
/// missing or swapped in a settled-year event, either present in an open-year event, or the default trigger kind not
/// <c>PROFILE_CHANGE</c>.</para>
/// </summary>
public class EntitlementBalanceRevaluedAuditMapperTests
{
    private static readonly AuditProjectionContext Ctx = new(
        ActorId: "EMP-1",
        ActorPrimaryOrgId: "STY01",
        CorrelationId: Guid.Empty,
        OccurredAt: DateTimeOffset.UnixEpoch,
        ResolvedTargetOrgId: "STY01");

    private static readonly Guid Row = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid Trigger = Guid.Parse("66666666-7777-8888-9999-000000000000");

    [Fact]
    public void EntitlementBalanceRevaluedAuditMapper_CarriesTriggerKindWithheldPendingAfter()
    {
        var settled = new EntitlementBalanceRevalued
        {
            EmployeeId = "EMP-1",
            EntitlementType = "VACATION",
            EntitlementYear = 2025,
            Replacements = [new AbsenceFeriedageReplacement(Row, 0.5286m)],
            UsedDelta = 0m,
            TriggeringProfileEventId = Trigger,
            TriggerKind = "SKEMA_SAVE",
            WithheldUsedDelta = 0.0286m,
            PendingUsedDeltaAfter = 0.5286m,
        };
        var open = new EntitlementBalanceRevalued
        {
            EmployeeId = "EMP-1",
            EntitlementType = "VACATION",
            EntitlementYear = 2025,
            Replacements = [new AbsenceFeriedageReplacement(Row, 0.5286m)],
            UsedDelta = 0.0286m,
            TriggeringProfileEventId = Trigger,
        };

        var settledRow = new EntitlementBalanceRevaluedAuditMapper().Map(settled, Ctx);
        var openRow = new EntitlementBalanceRevaluedAuditMapper().Map(open, Ctx);
        using var settledDetails = JsonDocument.Parse(settledRow.DetailsJson);
        using var openDetails = JsonDocument.Parse(openRow.DetailsJson);
        var s = settledDetails.RootElement;
        var o = openDetails.RootElement;

        Assert.Multiple(
            () => Assert.Equal(AuditVisibilityScope.TenantTargeted, settledRow.VisibilityScope),
            () => Assert.Equal("EMP-1", settledRow.TargetResourceId),
            // the settled year's rewrite: the kind, the used delta of 0, what was withheld and what is pending after
            () => Assert.Equal("SKEMA_SAVE", s.GetProperty("triggerKind").GetString()),
            () => Assert.Equal(0m, s.GetProperty("usedDelta").GetDecimal()),
            () => Assert.Equal(0.0286m, s.GetProperty("withheldUsedDelta").GetDecimal()),
            () => Assert.Equal(0.5286m, s.GetProperty("pendingUsedDeltaAfter").GetDecimal()),
            // an open year: the event's default kind, and neither settled-year figure
            () => Assert.Equal("PROFILE_CHANGE", o.GetProperty("triggerKind").GetString()),
            () => Assert.Equal(0.0286m, o.GetProperty("usedDelta").GetDecimal()),
            () => Assert.False(o.TryGetProperty("withheldUsedDelta", out _)),
            () => Assert.False(o.TryGetProperty("pendingUsedDeltaAfter", out _)));
    }
}
