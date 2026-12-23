using Npgsql;
using StatsTid.Auth;
using StatsTid.Backend.Api.Contracts;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Outbox;
using StatsTid.Infrastructure.Security;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Interfaces;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Security;

namespace StatsTid.Backend.Api.Endpoints;

public static class ProjectEndpoints
{
    public static WebApplication MapProjectEndpoints(this WebApplication app)
    {
        // ── GET /api/projects/{orgId} — List active projects for org ──

        app.MapGet("/api/projects/{orgId}", async (
            string orgId,
            ProjectRepository projectRepo,
            OrgScopeValidator scopeValidator,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            var (allowed, reason) = await scopeValidator.ValidateOrgAccessAsync(actor, orgId, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            var projects = await projectRepo.GetByOrgAsync(orgId, ct);

            return Results.Ok(projects.Select(p => new ProjectResponse(
                ProjectId: p.ProjectId,
                ProjectCode: p.ProjectCode,
                ProjectName: p.ProjectName,
                SortOrder: p.SortOrder)));
        }).RequireAuthorization("EmployeeOrAbove")
        .Produces<IEnumerable<ProjectResponse>>(StatusCodes.Status200OK); // S119 / TASK-11900 — BARE array (unmaterialized Select)

        // ── POST /api/projects/{orgId} — Create project ──

        app.MapPost("/api/projects/{orgId}", async (
            string orgId,
            CreateProjectRequest request,
            ProjectRepository projectRepo,
            OrganizationRepository orgRepo,
            OrgScopeValidator scopeValidator,
            DbConnectionFactory dbFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<ProjectCreated> auditMapper,
            AuditProjectionRepository auditRepo,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // S76 / TASK-7600 B1: LocalAdminOrAbove writer → LocalAdmin floor (mixed-role
            // scope-leak close; a covering non-admin scope cannot satisfy this admin gate).
            var (allowed, reason) = await scopeValidator.ValidateOrgAccessAsync(actor, orgId, StatsTidRoles.LocalAdmin, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            // `required` refuses a missing member, not a null or blank one.
            if (string.IsNullOrWhiteSpace(request.ProjectCode) || string.IsNullOrWhiteSpace(request.ProjectName))
                return Results.BadRequest(new { error = "Projektet skal have både en kode og et navn." });

            // After the access check, so a caller without access learns nothing about the organisation.
            var org = await orgRepo.GetByIdAsync(orgId, ct);
            if (!string.Equals(org?.OrgType, "ORGANISATION", StringComparison.Ordinal))
                return Results.BadRequest(new { error = "Et projekt kan kun oprettes på en organisation, ikke på et ministerium." });

            var project = new Project
            {
                ProjectId = Guid.NewGuid(),
                OrgId = orgId,
                ProjectCode = request.ProjectCode,
                ProjectName = request.ProjectName,
                CreatedBy = actor.ActorId ?? "system"
            };

            // Leaving without a commit rolls back, here and in the two writes below.
            await using var conn = dbFactory.Create();
            await conn.OpenAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(ct);

            if (!await projectRepo.CreateAsync(conn, tx, project, ct))
                return Results.Conflict(new { error = "Projektkoden er allerede brugt i organisationen, måske af et deaktiveret projekt." });

            await RecordAsync(conn, tx, project.ProjectId, new ProjectCreated
            {
                ProjectId = project.ProjectId,
                OrgId = orgId,
                ProjectCode = project.ProjectCode,
                NameAfter = project.ProjectName,
                ActorId = actor.ActorId,
                ActorRole = actor.ActorRole,
                CorrelationId = actor.CorrelationId
            }, actor, outbox, auditMapper, auditRepo, ct);
            await tx.CommitAsync(ct);

            return Results.Created($"/api/projects/{orgId}/{project.ProjectId}", new ProjectResponse(
                ProjectId: project.ProjectId,
                ProjectCode: project.ProjectCode,
                ProjectName: project.ProjectName,
                SortOrder: project.SortOrder));
        }).RequireAuthorization("LocalAdminOrAbove")
        .Produces<ProjectResponse>(StatusCodes.Status201Created); // S119 / TASK-11900 — the list-row sibling (S112 rule)

        // ── GET /api/projects/{orgId}/available — List projects with per-employee selection flag ──

        app.MapGet("/api/projects/{orgId}/available", async (
            string orgId,
            ProjectRepository projectRepo,
            OrgScopeValidator scopeValidator,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            var (allowed, reason) = await scopeValidator.ValidateOrgAccessAsync(actor, orgId, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            var projects = await projectRepo.GetByOrgAsync(orgId, ct);
            var selectedIds = await projectRepo.GetSelectionIdsAsync(actor.ActorId!, ct);

            return Results.Ok(projects.Select(p => new AvailableProjectResponse(
                ProjectId: p.ProjectId,
                ProjectCode: p.ProjectCode,
                ProjectName: p.ProjectName,
                SortOrder: p.SortOrder,
                Selected: selectedIds.Contains(p.ProjectId))).ToList());
        }).RequireAuthorization("EmployeeOrAbove")
        .Produces<IEnumerable<AvailableProjectResponse>>(StatusCodes.Status200OK); // S119 / TASK-11900 — BARE array

        // ── POST / DELETE /api/projects/{orgId}/select/{projectId} — RETIRED (S147) ──
        //
        // S147 / TASK-14710 (QUAL-230 T5a; rulings R-23, R-33). The two deprecated single-row
        // project-selection routes (deprecated since S72 / TASK-7201, R14; no screen had used them
        // since the S72 R9 sweep retired ProjectPicker) are DELETED, with their repository methods
        // and ProjectSelectionResponse. Why now: the leaver rule (OQ-2) refuses every own-record write
        // a departed employee's still-valid token could make, and these routes keyed on the caller
        // (actor.ActorId) with no subject read, so the write floor had nothing to check. Both paths
        // now answer 404. The one selection writer is PUT /api/skema/{employeeId}/row-preferences,
        // which carries the floor.

        // ── PUT /api/projects/{orgId}/{projectId} — Update project ──

        app.MapPut("/api/projects/{orgId}/{projectId}", async (
            string orgId,
            Guid projectId,
            UpdateProjectRequest request,
            ProjectRepository projectRepo,
            OrgScopeValidator scopeValidator,
            DbConnectionFactory dbFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<ProjectRenamed> auditMapper,
            AuditProjectionRepository auditRepo,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // S76 / TASK-7600 B1: LocalAdminOrAbove writer → LocalAdmin floor (mixed-role
            // scope-leak close; a covering non-admin scope cannot satisfy this admin gate).
            var (allowed, reason) = await scopeValidator.ValidateOrgAccessAsync(actor, orgId, StatsTidRoles.LocalAdmin, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            // As in the POST: a null or blank name is refused before the project is looked up.
            if (string.IsNullOrWhiteSpace(request.ProjectName))
                return Results.BadRequest(new { error = "Projektet skal have et navn." });

            await using var conn = dbFactory.Create();
            await conn.OpenAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(ct);

            // SEC-070: the read is bound to the URL's organisation, which the gate above checked,
            // so an admin of one organisation cannot rename another organisation's project by its
            // id. "No such project" and "another organisation's project" get the same 404, so the
            // answer reveals nothing about another organisation's projects.
            var project = await projectRepo.LockByIdAsync(conn, tx, orgId, projectId, ct);
            if (project is null)
                return Results.NotFound(new { error = "Project not found" });

            // An unchanged name is not a change: it succeeds and records nothing.
            if (!string.Equals(project.ProjectName, request.ProjectName, StringComparison.Ordinal))
            {
                await projectRepo.RenameAsync(conn, tx, orgId, projectId, request.ProjectName, ct);
                await RecordAsync(conn, tx, projectId, new ProjectRenamed
                {
                    ProjectId = projectId,
                    OrgId = orgId,
                    ProjectCode = project.ProjectCode,
                    NameBefore = project.ProjectName,
                    NameAfter = request.ProjectName,
                    ActorId = actor.ActorId,
                    ActorRole = actor.ActorRole,
                    CorrelationId = actor.CorrelationId
                }, actor, outbox, auditMapper, auditRepo, ct);
                await tx.CommitAsync(ct);
            }

            return Results.Ok(new ProjectUpdateResponse(ProjectId: projectId, Updated: true));
        }).RequireAuthorization("LocalAdminOrAbove")
        .Produces<ProjectUpdateResponse>(StatusCodes.Status200OK); // S119 / TASK-11900

        // ── DELETE /api/projects/{orgId}/{projectId} — Soft deactivate project ──

        app.MapDelete("/api/projects/{orgId}/{projectId}", async (
            string orgId,
            Guid projectId,
            ProjectRepository projectRepo,
            OrgScopeValidator scopeValidator,
            DbConnectionFactory dbFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<ProjectDeactivated> auditMapper,
            AuditProjectionRepository auditRepo,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // S76 / TASK-7600 B1: LocalAdminOrAbove writer → LocalAdmin floor (mixed-role
            // scope-leak close; a covering non-admin scope cannot satisfy this admin gate).
            var (allowed, reason) = await scopeValidator.ValidateOrgAccessAsync(actor, orgId, StatsTidRoles.LocalAdmin, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            await using var conn = dbFactory.Create();
            await conn.OpenAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(ct);

            // SEC-070: bound to the URL's organisation, as the PUT above; the same 404 for "no such
            // project" and "another organisation's project".
            var project = await projectRepo.LockByIdAsync(conn, tx, orgId, projectId, ct);
            if (project is null)
                return Results.NotFound(new { error = "Project not found" });

            // A repeated deactivation is not a change: it answers 204 and records nothing.
            if (project.IsActive)
            {
                await projectRepo.DeactivateAsync(conn, tx, orgId, projectId, ct);
                await RecordAsync(conn, tx, projectId, new ProjectDeactivated
                {
                    ProjectId = projectId,
                    OrgId = orgId,
                    ProjectCode = project.ProjectCode,
                    NameBefore = project.ProjectName,
                    NameAfter = project.ProjectName,
                    ActorId = actor.ActorId,
                    ActorRole = actor.ActorRole,
                    CorrelationId = actor.CorrelationId
                }, actor, outbox, auditMapper, auditRepo, ct);
                await tx.CommitAsync(ct);
            }

            return Results.NoContent();
        }).RequireAuthorization("LocalAdminOrAbove")
        .Produces(StatusCodes.Status204NoContent); // S119 / TASK-11900 — declared-204 body-less

        return app;
    }

    /// <summary>
    /// The event on <c>project-{projectId}</c> (ADR-018 D3) and its audit row (ADR-026 D2), in the
    /// transaction of the change they record.
    /// </summary>
    private static async Task RecordAsync<TEvent>(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        Guid projectId,
        TEvent @event,
        ActorContext actor,
        IOutboxEnqueue outbox,
        IAuditProjectionMapper<TEvent> auditMapper,
        AuditProjectionRepository auditRepo,
        CancellationToken ct)
        where TEvent : DomainEventBase
    {
        var outboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"project-{projectId}", @event, ct);
        var auditCtx = new AuditProjectionContext(
            ActorId: actor.ActorId,
            ActorPrimaryOrgId: actor.OrgId,
            CorrelationId: actor.CorrelationId,
            OccurredAt: new DateTimeOffset(@event.OccurredAt));
        var auditRow = auditMapper.Map(@event, auditCtx);
        await auditRepo.InsertAsync(conn, tx, @event.EventId, outboxId, @event.EventType, auditRow, auditCtx, ct);
    }

    // ── Request DTOs ──

    private sealed class CreateProjectRequest
    {
        public required string ProjectCode { get; init; }
        public required string ProjectName { get; init; }
    }

    private sealed class UpdateProjectRequest
    {
        public required string ProjectName { get; init; }
    }
}
