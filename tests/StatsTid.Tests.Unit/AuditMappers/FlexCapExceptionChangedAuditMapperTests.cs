using System.Text.Json;
using StatsTid.Backend.Api.AuditMappers;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Events;

namespace StatsTid.Tests.Unit.AuditMappers;

/// <summary>
/// S150 TASK-15060-T (fact 8; ADR-043 D6, HRP-029; ADR-026 D2) - the audit-projection row of a flex-cap exception's grant and
/// revoke (<see cref="FlexCapExceptionChanged"/>).
///
/// <para><b>In plain language.</b> Every grant and every revoke of a manager's flex-cap exception leaves one audit row, so an
/// auditor can read afterwards who decided which person's month, under which authority (HR's scope or the manager's own line),
/// and when it was revoked. The row is visible to the administrators of the person's organisation (TENANT_TARGETED), is filed
/// under that organisation, and is about the person (the target is the person's id). Its details carry every member of the
/// event; the audit details never carry a null (the house options omit it), so a grant has no revoke members and a revoke has
/// all of them.</para>
///
/// <para><b>Kind N</b> (names <see cref="FlexCapExceptionChangedAuditMapper"/>, which TASK-15060 creates; a compile error is not
/// RED). Proved by the task-local mutations <c>15060-T/L-1</c> (the mapper leaves <c>decidedVia</c> out of the details) and
/// <c>15060-T/L-2</c> (the mapper files the row under the actor's organisation instead of the person's), run in a detached
/// worktree.</para>
/// </summary>
public class FlexCapExceptionChangedAuditMapperTests
{
    private static readonly DateTimeOffset DecidedAt = new(2026, 6, 30, 9, 15, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset RevokedAt = new(2026, 7, 2, 11, 45, 0, TimeSpan.Zero);

    private static readonly AuditProjectionContext Context = new(
        ActorId: "mgr_actor",
        ActorPrimaryOrgId: "ORG_ACTOR",
        CorrelationId: Guid.NewGuid(),
        OccurredAt: DateTimeOffset.UtcNow,
        ResolvedTargetOrgId: "ORG_PERSON");

    private static readonly string[] GrantKeys =
    {
        "employeeId", "exceptionId", "action", "year", "month", "status", "decidedBy", "decidedVia", "decidedAt", "versionAfter",
    };

    private static readonly string[] RevokeKeys =
        GrantKeys.Concat(new[] { "revokedBy", "revokedVia", "revokedAt", "versionBefore" }).ToArray();

    /// <summary>
    /// A grant, from the spec: TENANT_TARGETED; the person's organisation as the context resolved it (not the actor's); the
    /// person's id as the target; the details hold exactly the ten members a grant has, with their values, and no revoke member
    /// (null members are omitted from the details).
    /// <para><b>Red conditions (N).</b> <c>15060-T/L-1</c> drops <c>decidedVia</c>: the key-set assertion fails. <c>15060-T/L-2</c>
    /// files the row under <c>ORG_ACTOR</c>: the target-organisation assertion fails.</para>
    /// </summary>
    [Fact]
    public void Grant_ProjectsATenantTargetedRowAboutThePerson_WithEveryGrantMember()
    {
        var exceptionId = Guid.NewGuid();
        var @event = new FlexCapExceptionChanged
        {
            EmployeeId = "emp_person",
            ExceptionId = exceptionId,
            Action = "GRANTED",
            Year = 2026,
            Month = 3,
            Status = "ACTIVE",
            DecidedBy = "mgr_actor",
            DecidedVia = "MANAGER_PATH",
            DecidedAt = DecidedAt,
            VersionBefore = null,
            VersionAfter = 1,
        };

        var row = new FlexCapExceptionChangedAuditMapper().Map(@event, Context);

        Assert.Equal(AuditVisibilityScope.TenantTargeted, row.VisibilityScope);
        Assert.Equal("ORG_PERSON", row.TargetOrgId);
        Assert.Equal("emp_person", row.TargetResourceId);

        using var details = JsonDocument.Parse(row.DetailsJson);
        var root = details.RootElement;
        Assert.Equal(GrantKeys.OrderBy(k => k, StringComparer.Ordinal), root.EnumerateObject().Select(p => p.Name).OrderBy(k => k, StringComparer.Ordinal));
        Assert.Equal("emp_person", root.GetProperty("employeeId").GetString());
        Assert.Equal(exceptionId, root.GetProperty("exceptionId").GetGuid());
        Assert.Equal("GRANTED", root.GetProperty("action").GetString());
        Assert.Equal(2026, root.GetProperty("year").GetInt32());
        Assert.Equal(3, root.GetProperty("month").GetInt32());
        Assert.Equal("ACTIVE", root.GetProperty("status").GetString());
        Assert.Equal("mgr_actor", root.GetProperty("decidedBy").GetString());
        Assert.Equal("MANAGER_PATH", root.GetProperty("decidedVia").GetString());
        Assert.Equal(DecidedAt, root.GetProperty("decidedAt").GetDateTimeOffset());
        Assert.Equal(1, root.GetProperty("versionAfter").GetInt64());
    }

    /// <summary>
    /// A revoke, from the spec: the details hold exactly the fourteen members, the revoke's three (who, under which authority,
    /// when) and the version before (1) and after (2) included, with the grant's members unchanged on the row.
    /// <para><b>Red conditions (N).</b> A mapper that leaves a revoke member out (for example <c>revokedVia</c>, W2e-12) fails the
    /// key-set assertion.</para>
    /// </summary>
    [Fact]
    public void Revoke_ProjectsEveryMemberOfTheEvent_TheRevokeAuthorityIncluded()
    {
        var exceptionId = Guid.NewGuid();
        var @event = new FlexCapExceptionChanged
        {
            EmployeeId = "emp_person",
            ExceptionId = exceptionId,
            Action = "REVOKED",
            Year = 2026,
            Month = 3,
            Status = "REVOKED",
            DecidedBy = "hr_actor",
            DecidedVia = "HR_SCOPE",
            DecidedAt = DecidedAt,
            RevokedBy = "mgr_actor",
            RevokedVia = "MANAGER_PATH",
            RevokedAt = RevokedAt,
            VersionBefore = 1,
            VersionAfter = 2,
        };

        var row = new FlexCapExceptionChangedAuditMapper().Map(@event, Context);

        Assert.Equal(AuditVisibilityScope.TenantTargeted, row.VisibilityScope);
        Assert.Equal("ORG_PERSON", row.TargetOrgId);
        Assert.Equal("emp_person", row.TargetResourceId);

        using var details = JsonDocument.Parse(row.DetailsJson);
        var root = details.RootElement;
        Assert.Equal(RevokeKeys.OrderBy(k => k, StringComparer.Ordinal), root.EnumerateObject().Select(p => p.Name).OrderBy(k => k, StringComparer.Ordinal));
        Assert.Equal("REVOKED", root.GetProperty("action").GetString());
        Assert.Equal("REVOKED", root.GetProperty("status").GetString());
        Assert.Equal("hr_actor", root.GetProperty("decidedBy").GetString());
        Assert.Equal("HR_SCOPE", root.GetProperty("decidedVia").GetString());
        Assert.Equal("mgr_actor", root.GetProperty("revokedBy").GetString());
        Assert.Equal("MANAGER_PATH", root.GetProperty("revokedVia").GetString());
        Assert.Equal(RevokedAt, root.GetProperty("revokedAt").GetDateTimeOffset());
        Assert.Equal(1, root.GetProperty("versionBefore").GetInt64());
        Assert.Equal(2, root.GetProperty("versionAfter").GetInt64());
    }

    /// <summary>
    /// Null tolerance (the S66 lesson: the catalog-driven visibility test builds events with <c>Activator.CreateInstance</c>, which
    /// bypasses the <c>required</c> members): <c>Map</c> does not throw on such an instance, still answers TENANT_TARGETED under
    /// the context's organisation, and its details are valid JSON.
    /// <para><b>Red conditions (N).</b> A mapper that dereferences a required reference member (for example
    /// <c>@event.EmployeeId.Trim()</c>) throws <see cref="NullReferenceException"/> here.</para>
    /// </summary>
    [Fact]
    public void Mapper_IsNullTolerant_OnAnActivatorBuiltEvent()
    {
        var @event = (FlexCapExceptionChanged)Activator.CreateInstance(typeof(FlexCapExceptionChanged))!;

        var row = new FlexCapExceptionChangedAuditMapper().Map(@event, Context);

        Assert.Equal(AuditVisibilityScope.TenantTargeted, row.VisibilityScope);
        Assert.Equal("ORG_PERSON", row.TargetOrgId);
        using var details = JsonDocument.Parse(row.DetailsJson);
        Assert.Equal(JsonValueKind.Object, details.RootElement.ValueKind);
    }
}
