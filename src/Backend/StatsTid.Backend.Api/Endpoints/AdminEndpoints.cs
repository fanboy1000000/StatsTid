using System.Data;
using System.Text.Json;
using Npgsql;
using StatsTid.Auth;
using StatsTid.Backend.Api.Contracts;
using StatsTid.Backend.Api.Endpoints.Helpers;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Outbox;
using StatsTid.Infrastructure.Security;
using StatsTid.Infrastructure.Temporal;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Exceptions;
using StatsTid.SharedKernel.Interfaces;
using StatsTid.SharedKernel.Security;

namespace StatsTid.Backend.Api.Endpoints;

public static class AdminEndpoints
{
    // ── Valid org types (S92/ADR-035 flatten: MAO root -> ORGANISATION) ──
    private static readonly HashSet<string> ValidOrgTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "MAO", "ORGANISATION"
    };

    // S141 / TASK-14104 — `FutureDatedAgreementCodeError` is GONE, with the two refusals that used
    // it (the users PUT's agreement branch and the dedicated agreement-code PUT). ADR-040
    // Increment 4 makes dating a change ahead the point of the feature, and these were two of the
    // three ENDPOINT validators that refused it before the request ever reached the writer — so
    // lifting only the repository guards would have shipped the date picker dead. A refusal message
    // with no refusal behind it is worse than absent: the next reader would take it as evidence the
    // policy still exists. The DATE-FREE discipline it carried is NOT gone and still governs what
    // remains — the writer's employment-start-floor refusal must never echo the employee's hire date
    // to the wire (ADR-040 D7; an HR-scoped field, same handling class as the birth date).

    /// <summary>
    /// S138 / TASK-13802 — the missing-date refusal shared by both agreement-code surfaces. It
    /// OUTLIVES the future-dating refusal deliberately: this one names a MALFORMED REQUEST (a
    /// non-nullable <c>DateOnly</c> that was omitted binds <c>0001-01-01</c>, which would route as a
    /// correction covering all recorded history), not a policy about which dates are allowed.
    /// </summary>
    private const string MissingEffectiveFromError =
        "EffectiveFrom is required and must be a real date.";

    /// <summary>The missing-code refusal of the three routes that write a person's agreement code.</summary>
    private const string MissingAgreementCodeError = "AgreementCode is required.";

    // ── Role ID to hierarchy-level mapping for privilege check ──
    private static readonly Dictionary<string, int> RoleHierarchy = new(StringComparer.OrdinalIgnoreCase)
    {
        ["GLOBAL_ADMIN"] = 1,
        ["LOCAL_ADMIN"] = 2,
        ["LOCAL_HR"] = 3,
        ["LOCAL_LEADER"] = 4,
        ["EMPLOYEE"] = 5
    };

    public static WebApplication MapAdminEndpoints(this WebApplication app)
    {
        // ═══════════════════════════════════════════
        // Organization Endpoints
        // ═══════════════════════════════════════════

        // 1. GET /api/admin/organizations — List organizations visible to actor
        app.MapGet("/api/admin/organizations", async (
            OrganizationRepository orgRepo,
            OrgScopeValidator scopeValidator,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // GlobalAdmin with GLOBAL scope: return all
            if (HasGlobalScope(actor))
            {
                var all = await orgRepo.GetAllAsync(ct);
                return Results.Ok(all.Select(MapOrgResponse));
            }

            // Scoped roles: filter to orgs within actor's scope
            var allOrgs = await orgRepo.GetAllAsync(ct);
            var visibleOrgs = new List<object>();

            foreach (var org in allOrgs)
            {
                // S76 B1: HROrAbove policy → LocalHR floor (a non-HR scope covering the org
                // cannot widen this admin list).
                var (allowed, _) = await scopeValidator.ValidateOrgAccessAsync(actor, org.OrgId, StatsTidRoles.LocalHR, ct);
                if (allowed)
                    visibleOrgs.Add(MapOrgResponse(org));
            }

            return Results.Ok(visibleOrgs);
        }).RequireAuthorization("HROrAbove")
        // S111 / TASK-11101 — BARE ARRAY: the response is an array whose ELEMENT is OrgListItem, so the
        // collection-ness must be IEnumerable<OrgListItem> (NOT OrgListItem). The per-route spec≡runtime
        // gate fails RED if this lies about array-ness.
        .Produces<IEnumerable<OrgListItem>>(StatusCodes.Status200OK);

        // 2. POST /api/admin/organizations — Create organization
        app.MapPost("/api/admin/organizations", async (
            CreateOrganizationRequest request,
            OrganizationRepository orgRepo,
            OrgScopeValidator scopeValidator,
            DbConnectionFactory dbFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<OrganizationCreated> auditMapper,
            AuditProjectionRepository auditRepo,
            AgreementConfigRepository agreementConfigRepo,
            TimeProvider timeProvider,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // Validate org type
            if (!ValidOrgTypes.Contains(request.OrgType))
                return Results.BadRequest(new { error = $"Invalid orgType. Must be one of: {string.Join(", ", ValidOrgTypes)}" });

            var orgType = request.OrgType.ToUpperInvariant();

            // S99/TASK-9900: resolve the optional fields server-side so the name-only
            // Create dialog works. AgreementCode/OkVersion are VESTIGIAL on the org tree
            // ("overenskomst is NOT a property of the org tree" per design_handoff_organisation)
            // — they do not drive employee agreements — so default them to the system
            // defaults ('AC'/'OK24', see docker/postgres/init.sql): the code when blank, the
            // version when left out or null. A version that is sent, blank included, must be a known
            // one (checked below), because the create-person form takes it from the organisation.
            // The code must be in force with that version, because the organisation's settings
            // page looks the pair up.
            var agreementCode = string.IsNullOrWhiteSpace(request.AgreementCode) ? "AC" : request.AgreementCode;
            var okVersion = request.OkVersion ?? "OK24";

            // S99/TASK-9900: OrgId is OPTIONAL — when blank the BACKEND owns the
            // id-generation policy (NOT the FE). Format: "ORG" + the first 8 hex chars of
            // a GUID, uppercased (e.g. "ORG3F9A1C7D"). ~4.3e9 of entropy in 8 hex chars;
            // a rare PK/partial-unique collision (23505) is handled by a bounded
            // re-generate retry around the INSERT below. The owner can revisit the format.
            var explicitOrgId = !string.IsNullOrWhiteSpace(request.OrgId);
            var orgId = explicitOrgId ? request.OrgId! : GenerateOrgId();

            // S92/ADR-035 type-scoped parent rules:
            //   MAO          = root         → MUST NOT have a parent.
            //   ORGANISATION = under a MAO  → MUST have a parent, and that parent MUST be a MAO.
            if (orgType == "MAO" && request.ParentOrgId is not null)
                return Results.BadRequest(new { error = "A MAO is a root organization and must not have a parent." });
            if (orgType == "ORGANISATION" && request.ParentOrgId is null)
                return Results.BadRequest(new { error = "An ORGANISATION must have a MAO parent." });

            // Compute materialized path. The path is parameterized on the (possibly
            // generated) orgId — recomputed inside the retry loop if a collision forces a
            // re-generate (an explicit orgId never re-generates → its path is stable).
            string materializedPath;
            string? parentMaterializedPath = null;
            if (request.ParentOrgId is not null)
            {
                // Validate actor scope covers parent org. S76 B1: LocalAdminOrAbove policy →
                // LocalAdmin floor (the admitting scope must itself be admin).
                var (allowed, reason) = await scopeValidator.ValidateOrgAccessAsync(actor, request.ParentOrgId, StatsTidRoles.LocalAdmin, ct);
                if (!allowed)
                    return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

                var parentOrg = await orgRepo.GetByIdAsync(request.ParentOrgId, ct);
                if (parentOrg is null)
                    return Results.BadRequest(new { error = "Parent organization not found" });

                // S92/ADR-035: an ORGANISATION's parent must be a MAO (the only valid
                // non-root level). MAO never reaches this branch (rejected above).
                if (orgType == "ORGANISATION" && parentOrg.OrgType != "MAO")
                    return Results.BadRequest(new { error = $"An ORGANISATION's parent must be a MAO (got {parentOrg.OrgType})." });

                parentMaterializedPath = parentOrg.MaterializedPath;
                materializedPath = $"{parentMaterializedPath}{orgId}/";
            }
            else
            {
                // Top-level org (a MAO root) — only GlobalAdmin should create these
                if (!HasGlobalScope(actor))
                    return Results.Json(new { error = "Access denied", reason = "Only GlobalAdmin can create top-level organizations" }, statusCode: 403);

                materializedPath = $"/{orgId}/";
            }

            // Check if org already exists. For an EXPLICIT orgId this is a hard conflict
            // (the caller chose the id). For a GENERATED orgId a collision here is vanishingly
            // rare and the INSERT's 23505 retry below also covers the race; we still
            // pre-check to surface the explicit-id conflict early.
            var existing = await orgRepo.GetByIdAsync(orgId, ct);
            if (existing is not null)
            {
                if (explicitOrgId)
                    return Results.Conflict(new { error = $"Organization '{orgId}' already exists" });
                // Generated id collided on the pre-check — regenerate and recompute the path.
                orgId = GenerateOrgId();
                materializedPath = parentMaterializedPath is not null
                    ? $"{parentMaterializedPath}{orgId}/"
                    : $"/{orgId}/";
            }

            // The last refusals before the transaction: the version, then the pair to be stored, defaults included.
            if (OkVersionRefusal(okVersion) is { } versionRefusal)
                return versionRefusal;
            if (await AgreementCodeInForceCheck.PairRefusalAsync(
                    agreementConfigRepo, agreementCode, okVersion, CopenhagenBusinessDate.Today(timeProvider), ct)
                is { } agreementRefusal)
                return agreementRefusal;

            // Atomic INSERT + outbox-emit per ADR-018 D3 (S26 TASK-2605a prototype):
            // inline organizations INSERT and OrganizationCreated outbox enqueue ride
            // a single explicit transaction; commit at end of try, rollback on throw.
            //
            // S99/TASK-9900: bounded retry around the unique-violation (23505). For a
            // GENERATED orgId a rare PK / is_active-partial-unique collision re-generates
            // the id and re-runs against a FRESH transaction (a rolled-back tx is not
            // reusable). For an EXPLICIT orgId the caller's id is authoritative — a
            // collision is a hard 409 (the pre-check above already returns it; this
            // surfaces a race-window collision as the same conflict).
            const int maxAttempts = 5;
            for (var attempt = 1; ; attempt++)
            {
                var now = DateTime.UtcNow;
                await using var conn = dbFactory.Create();
                await conn.OpenAsync(ct);
                await using var tx = await conn.BeginTransactionAsync(ct);

                try
                {
                    // S110 / TASK-11003 — close the create-side TOCTOU against a concurrent MAO soft-delete.
                    // The out-of-tx GetByIdAsync(parent) above proved the MAO was active at READ time, but a
                    // concurrent DELETE could lock + count(0 children) + soft-delete + commit between that read
                    // and this INSERT. The child INSERT's FK takes only FOR KEY SHARE, which proves the parent
                    // MAO EXISTS — NOT that it is active — so an active ORGANISATION could land under a
                    // just-deleted MAO (orphaned). Re-check the parent's is_active UNDER A SHARED ROW LOCK
                    // (FOR SHARE) inside THIS tx: FOR SHARE conflicts with the delete's FOR UPDATE, so the two
                    // serialize. If the delete committed first, the parent is no longer an ACTIVE row here →
                    // null → 422; otherwise we hold the parent shared and the delete blocks behind us until we
                    // commit a valid child. (MAO-create has no parent → no re-check; a MAO is a root.)
                    if (request.ParentOrgId is not null)
                    {
                        var activeParent = await orgRepo.LockActiveByIdForShareAsync(conn, tx, request.ParentOrgId, ct);
                        if (activeParent is null)
                        {
                            await tx.RollbackAsync(ct);
                            return Results.UnprocessableEntity(new { error = "Ministerområdet er slettet." });
                        }
                    }

                    await using var cmd = new NpgsqlCommand(
                        """
                        INSERT INTO organizations (org_id, org_name, org_type, parent_org_id, materialized_path, agreement_code, ok_version, is_active, created_at, updated_at)
                        VALUES (@orgId, @orgName, @orgType, @parentOrgId, @materializedPath, @agreementCode, @okVersion, TRUE, @now, @now)
                        """, conn, tx);
                    cmd.Parameters.AddWithValue("orgId", orgId);
                    cmd.Parameters.AddWithValue("orgName", request.OrgName);
                    cmd.Parameters.AddWithValue("orgType", orgType);
                    cmd.Parameters.AddWithValue("parentOrgId", (object?)request.ParentOrgId ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("materializedPath", materializedPath);
                    cmd.Parameters.AddWithValue("agreementCode", agreementCode);
                    cmd.Parameters.AddWithValue("okVersion", okVersion);
                    cmd.Parameters.AddWithValue("now", now);
                    await cmd.ExecuteNonQueryAsync(ct);

                    // Emit domain event in-tx (BEFORE CommitAsync) so the organizations row
                    // and the outbox row commit atomically per ADR-018 D3.
                    var @event = new OrganizationCreated
                    {
                        OrgId = orgId,
                        OrgName = request.OrgName,
                        OrgType = orgType,
                        ParentOrgId = request.ParentOrgId,
                        MaterializedPath = materializedPath,
                        AgreementCode = agreementCode,
                        OkVersion = okVersion,
                        ActorId = actor.ActorId,
                        ActorRole = actor.ActorRole,
                        CorrelationId = actor.CorrelationId
                    };
                    // S44 TASK-4413: capture outbox_id for audit_projection insert
                    // (ADR-026 D2 sync-in-tx projection write — atomic with the
                    // organizations row + outbox row per ADR-018 D3/D13).
                    var outboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"org-{orgId}", @event, ct);

                    var auditCtx = new AuditProjectionContext(
                        ActorId: actor.ActorId,
                        ActorPrimaryOrgId: actor.OrgId,
                        CorrelationId: actor.CorrelationId,
                        OccurredAt: new DateTimeOffset(@event.OccurredAt));
                    var auditRow = auditMapper.Map(@event, auditCtx);
                    await auditRepo.InsertAsync(conn, tx, @event.EventId, outboxId, @event.EventType, auditRow, auditCtx, ct);

                    await tx.CommitAsync(ct);
                    break;
                }
                catch (PostgresException pex) when (pex.SqlState == PostgresErrorCodes.UniqueViolation)
                {
                    await tx.RollbackAsync(ct);

                    // An explicit caller-chosen id collided → hard conflict (don't re-generate).
                    if (explicitOrgId)
                        return Results.Conflict(new { error = $"Organization '{orgId}' already exists" });

                    // A generated id collided (extremely rare) → regenerate, recompute the
                    // path, and retry against a fresh transaction up to maxAttempts.
                    if (attempt >= maxAttempts)
                        throw;
                    orgId = GenerateOrgId();
                    materializedPath = parentMaterializedPath is not null
                        ? $"{parentMaterializedPath}{orgId}/"
                        : $"/{orgId}/";
                }
                catch
                {
                    await tx.RollbackAsync(ct);
                    throw;
                }
            }

            // S112 / TASK-11201 — named record (OrganizationResponse) replaces the anonymous shape;
            // BYTE-IDENTICAL wire JSON (same member names/order/nullability, camelCase Web default).
            return Results.Created($"/api/admin/organizations/{orgId}", new OrganizationResponse(
                orgId, request.OrgName, orgType, request.ParentOrgId, materializedPath, agreementCode, okVersion));
        }).RequireAuthorization("LocalAdminOrAbove")
        .Produces<OrganizationResponse>(StatusCodes.Status201Created);

        // 2b. PUT /api/admin/organizations/{orgId} — Update organization
        app.MapPut("/api/admin/organizations/{orgId}", async (
            string orgId,
            UpdateOrganizationRequest request,
            OrganizationRepository orgRepo,
            OrgScopeValidator scopeValidator,
            DbConnectionFactory dbFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<OrganizationUpdated> auditMapper,
            AuditProjectionRepository auditRepo,
            AgreementConfigRepository agreementConfigRepo,
            TimeProvider timeProvider,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // For the 404 only; the values come from the locked row below.
            if (await orgRepo.GetByIdAsync(orgId, ct) is null)
                return Results.NotFound(new { error = "Organization not found" });

            // Validate actor scope covers this org. S76 B1: LocalAdminOrAbove policy → LocalAdmin floor.
            var (allowed, reason) = await scopeValidator.ValidateOrgAccessAsync(actor, orgId, StatsTidRoles.LocalAdmin, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            // Null or left out: unchanged. An empty text counts as sent.
            if (request.OkVersion is not null && OkVersionRefusal(request.OkVersion) is { } versionRefusal)
                return versionRefusal;

            // Atomic UPDATE + outbox-emit per ADR-018 D3 (S26 TASK-2605b):
            // inline organizations UPDATE and OrganizationUpdated outbox enqueue ride
            // a single explicit transaction; commit at end of try, rollback on throw.
            var now = DateTime.UtcNow;
            OrganizationResponse updated;
            await using var conn = dbFactory.Create();
            await conn.OpenAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(ct);

            try
            {
                // Fields left out keep what the locked row holds, so a rename cannot undo a change of
                // agreement that was committed while it waited.
                var org = await orgRepo.LockActiveByIdAsync(conn, tx, orgId, ct);
                if (org is null)
                {
                    await tx.RollbackAsync(ct);
                    return Results.NotFound(new { error = "Organization not found" });
                }

                updated = new OrganizationResponse(
                    orgId,
                    request.OrgName ?? org.OrgName,
                    org.OrgType,
                    org.ParentOrgId,
                    org.MaterializedPath,
                    request.AgreementCode ?? org.AgreementCode,
                    request.OkVersion ?? org.OkVersion);

                // An unchanged pair is not asked about: an organisation whose agreement has ended can still be
                // renamed. A blank code that is sent is refused even when blank is what is stored.
                var pairChanges = updated.AgreementCode != org.AgreementCode || updated.OkVersion != org.OkVersion;
                var blankSent = request.AgreementCode is not null && string.IsNullOrWhiteSpace(request.AgreementCode);
                if ((pairChanges || blankSent)
                    && await AgreementCodeInForceCheck.PairRefusalAsync(
                        conn, tx, agreementConfigRepo, updated.AgreementCode, updated.OkVersion,
                        CopenhagenBusinessDate.Today(timeProvider), ct) is { } agreementRefusal)
                {
                    await tx.RollbackAsync(ct);
                    return agreementRefusal;
                }

                await using var cmd = new NpgsqlCommand(
                    """
                    UPDATE organizations
                    SET org_name = @orgName,
                        agreement_code = @agreementCode,
                        ok_version = @okVersion,
                        updated_at = @now
                    WHERE org_id = @orgId AND is_active = TRUE
                    """, conn, tx);
                cmd.Parameters.AddWithValue("orgName", updated.OrgName);
                cmd.Parameters.AddWithValue("agreementCode", updated.AgreementCode);
                cmd.Parameters.AddWithValue("okVersion", updated.OkVersion);
                cmd.Parameters.AddWithValue("now", now);
                cmd.Parameters.AddWithValue("orgId", orgId);
                await cmd.ExecuteNonQueryAsync(ct);

                // Emit domain event in-tx (BEFORE CommitAsync) so the organizations row
                // and the outbox row commit atomically per ADR-018 D3.
                var @event = new OrganizationUpdated
                {
                    OrgId = orgId,
                    OrgName = request.OrgName,
                    AgreementCode = request.AgreementCode,
                    OkVersion = request.OkVersion,
                    ActorId = actor.ActorId,
                    ActorRole = actor.ActorRole,
                    CorrelationId = actor.CorrelationId
                };
                // S44 TASK-4413: capture outbox_id + audit_projection insert
                var outboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"org-{orgId}", @event, ct);
                var auditCtx = new AuditProjectionContext(
                    ActorId: actor.ActorId,
                    ActorPrimaryOrgId: actor.OrgId,
                    CorrelationId: actor.CorrelationId,
                    OccurredAt: new DateTimeOffset(@event.OccurredAt));
                var auditRow = auditMapper.Map(@event, auditCtx);
                await auditRepo.InsertAsync(conn, tx, @event.EventId, outboxId, @event.EventType, auditRow, auditCtx, ct);

                await tx.CommitAsync(ct);
            }
            catch
            {
                await tx.RollbackAsync(ct);
                throw;
            }

            // S112 / TASK-11201 — named record (OrganizationResponse) replaces the anonymous shape;
            // BYTE-IDENTICAL wire JSON (same member names/order/nullability, camelCase Web default).
            return Results.Ok(updated);
        }).RequireAuthorization("LocalAdminOrAbove")
        .Produces<OrganizationResponse>(StatusCodes.Status200OK);

        // 2c. DELETE /api/admin/organizations/{orgId} — S98 / ADR-035 GlobalAdmin org SOFT-delete.
        //
        // GlobalAdmin-floored (the NEW structural ops are GlobalAdmin-only; the existing
        // create/rename stay LocalAdmin+ — S98 WARNING 2). NO If-Match: there is NO version column
        // on organizations (Step-0b BLOCKER A) — these are low-contention GlobalAdmin ops, and the
        // existing rename PUT is last-writer-wins too. Concurrency safety comes from an in-tx
        // SELECT … FOR UPDATE on the org row (serializes concurrent structural ops) + the
        // blocked-if-employees count + the is_active=FALSE flip all in ONE tx.
        //
        // Blocked-if-employees (422 + employeeCount): an ORGANISATION blocks if any active user is
        // homed on it; a MAO blocks if any active user lives anywhere beneath it (the MAO-subtree
        // LIKE). Empty → allowed. A soft-deleted org disappears from GetByIdAsync/GetAllAsync, so
        // the create/transfer home guards already reject it (Step-0b BLOCKER B — no new guard).
        //
        // S110 / TASK-11003 — additionally, a MAO blocks (422 + organisationCount) when it has active
        // CHILD Organisations (an "empty" MAO with no direct users would otherwise orphan them under an
        // inactive root). The symmetric create-side TOCTOU (an active org inserted under a MAO being
        // deleted) is closed by the org-create FOR-SHARE active-parent re-check.
        app.MapDelete("/api/admin/organizations/{orgId}", async (
            string orgId,
            OrganizationRepository orgRepo,
            DbConnectionFactory dbFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<OrganizationDeleted> auditMapper,
            AuditProjectionRepository auditRepo,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // GlobalAdmin floor — mirror the MAO-create gate (HasGlobalScope). 403 otherwise.
            if (!HasGlobalScope(actor))
                return Results.Json(new { error = "Access denied", reason = "Only GlobalAdmin can delete organizations" }, statusCode: 403);

            var now = DateTime.UtcNow;
            await using var conn = dbFactory.Create();
            await conn.OpenAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(ct);

            try
            {
                // SELECT … FOR UPDATE the ACTIVE org row — serializes concurrent structural ops;
                // null → absent or already soft-deleted → 404.
                var org = await orgRepo.LockActiveByIdAsync(conn, tx, orgId, ct);
                if (org is null)
                {
                    await tx.RollbackAsync(ct);
                    return Results.NotFound(new { error = "Organization not found" });
                }

                // Blocked-if-employees: consistent count under the held org row.
                var employeeCount = await orgRepo.CountActiveEmployeesBlockingDeleteAsync(conn, tx, org, ct);
                if (employeeCount > 0)
                {
                    await tx.RollbackAsync(ct);
                    return Results.UnprocessableEntity(new
                    {
                        error = $"Kan ikke slette organisationen — den indeholder {employeeCount} medarbejder(e).",
                        employeeCount,
                    });
                }

                // S110 / TASK-11003 — the MAO-vs-child-orgs lifecycle guard (the pre-existing S98 gap).
                // An "empty" MAO (no direct active users → the block above passes) could still have active
                // CHILD Organisations; soft-deleting it would orphan them under an inactive MAO. Block the
                // delete (422) when the MAO has any active child Organisation. The count runs under the
                // FOR-UPDATE'd MAO row (consistent); the existing active-user block is unchanged. The
                // CREATE-side TOCTOU (an active org inserted under a MAO being deleted) is closed
                // symmetrically by the org-create FOR-SHARE active-parent re-check.
                if (string.Equals(org.OrgType, "MAO", StringComparison.Ordinal))
                {
                    var childOrgCount = await orgRepo.CountActiveChildOrganisationsAsync(conn, tx, org, ct);
                    if (childOrgCount > 0)
                    {
                        await tx.RollbackAsync(ct);
                        return Results.UnprocessableEntity(new
                        {
                            error = "Ministerområdet har aktive organisationer — flyt eller slet dem først.",
                            organisationCount = childOrgCount,
                        });
                    }
                }

                // Flip is_active=FALSE in the same tx.
                await orgRepo.SoftDeleteAsync(conn, tx, orgId, now, ct);

                // Emit OrganizationDeleted + the audit-projection row (ADR-018 D3 + ADR-026 D2).
                var @event = new OrganizationDeleted
                {
                    OrgId = org.OrgId,
                    OrgName = org.OrgName,
                    OrgType = org.OrgType,
                    ActorId = actor.ActorId,
                    ActorRole = actor.ActorRole,
                    CorrelationId = actor.CorrelationId,
                };
                var outboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"org-{orgId}", @event, ct);
                var auditCtx = new AuditProjectionContext(
                    ActorId: actor.ActorId,
                    ActorPrimaryOrgId: actor.OrgId,
                    CorrelationId: actor.CorrelationId,
                    OccurredAt: new DateTimeOffset(@event.OccurredAt));
                var auditRow = auditMapper.Map(@event, auditCtx);
                await auditRepo.InsertAsync(conn, tx, @event.EventId, outboxId, @event.EventType, auditRow, auditCtx, ct);

                await tx.CommitAsync(ct);
            }
            catch
            {
                await tx.RollbackAsync(ct);
                throw;
            }

            return Results.NoContent();
        }).RequireAuthorization("HROrAbove") // policy floor; GlobalAdmin enforced in-handler (HasGlobalScope)
        .Produces(StatusCodes.Status204NoContent); // S112 / TASK-11201 — declared-204 (no body, intentionally)

        // 2d. PUT /api/admin/organizations/{orgId}/move — S98 / ADR-035 GlobalAdmin org RE-PARENT.
        //
        // GlobalAdmin-floored. ORGANISATION only (a MAO is a root → 422). The target newParentOrgId
        // MUST be an active MAO (else 422). Reject no-op (newParent == current parent → 400) and
        // self-parent (newParent == orgId → 400). NO If-Match (no version column — BLOCKER A).
        //
        // In ONE tx: SELECT … FOR UPDATE the org + read the new parent → set parent_org_id +
        // RECOMPUTE the moved row's OWN materialized_path = newParent.path || orgId || '/'. NO
        // descendant cascade (Organisations are leaves). The path rewrite is LOAD-BEARING (BLOCKER
        // 1): ApprovalPeriodRepository.GetMedarbejderRosterForTreeAsync / GetPeriodStatusProjection-
        // ForTreeAsync scope by materialized_path LIKE — an unrewritten path silently drops the
        // org's employees from the tree-roster reads. (The vikar reader is exact-equality → safe.)
        app.MapPut("/api/admin/organizations/{orgId}/move", async (
            string orgId,
            MoveOrganizationRequest request,
            OrganizationRepository orgRepo,
            DbConnectionFactory dbFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<OrganizationMoved> auditMapper,
            AuditProjectionRepository auditRepo,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            if (!HasGlobalScope(actor))
                return Results.Json(new { error = "Access denied", reason = "Only GlobalAdmin can move organizations" }, statusCode: 403);

            if (request is null || string.IsNullOrWhiteSpace(request.NewParentOrgId))
                return Results.BadRequest(new { error = "newParentOrgId is required." });

            if (string.Equals(request.NewParentOrgId, orgId, StringComparison.Ordinal))
                return Results.BadRequest(new { error = "An organization cannot be moved under itself." });

            var now = DateTime.UtcNow;
            await using var conn = dbFactory.Create();
            await conn.OpenAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(ct);

            try
            {
                // SELECT … FOR UPDATE the ACTIVE org being moved; null → 404.
                var org = await orgRepo.LockActiveByIdAsync(conn, tx, orgId, ct);
                if (org is null)
                {
                    await tx.RollbackAsync(ct);
                    return Results.NotFound(new { error = "Organization not found" });
                }

                // Only an ORGANISATION moves — a MAO is a root.
                if (!string.Equals(org.OrgType, "ORGANISATION", StringComparison.Ordinal))
                {
                    await tx.RollbackAsync(ct);
                    return Results.UnprocessableEntity(new { error = "Ministeransvarsområder kan ikke flyttes (kun organisationer kan flyttes)." });
                }

                // No-op: already under this parent.
                if (string.Equals(org.ParentOrgId, request.NewParentOrgId, StringComparison.Ordinal))
                {
                    await tx.RollbackAsync(ct);
                    return Results.BadRequest(new { error = "Organization is already under this parent." });
                }

                // S98 Step-7a FIX 1 (P4 move-vs-delete-of-new-parent race) — LOCK the new parent MAO
                // IN THE SAME TX (SELECT … FOR UPDATE on the ACTIVE row) rather than reading it on a
                // separate connection outside the tx. Otherwise a concurrent GlobalAdmin soft-delete of
                // the target MAO could commit between an out-of-tx read and this move's COMMIT, leaving
                // an active ORGANISATION parented under (and path-rooted at) an is_active=false MAO.
                // With the FOR-UPDATE lock the delete serializes behind us: it blocks until we commit,
                // OR (if it committed first) our LockActiveByIdAsync sees no ACTIVE row → 422.
                //
                // Lock order: the MOVED org is locked first (above), the new parent second. The two are
                // DISTINCT roles (an ORGANISATION can never be its own MAO parent — self-parent already
                // rejected at :423, and a MAO can't be moved at :442), so this fixed moved→parent order
                // is consistent and deadlock-free across concurrent moves (cf. the S95 dual-row id-sorted
                // pin for the symmetric same-Organisation case; here the roles are asymmetric).
                var newParent = await orgRepo.LockActiveByIdAsync(conn, tx, request.NewParentOrgId, ct);
                if (newParent is null)
                {
                    await tx.RollbackAsync(ct);
                    return Results.UnprocessableEntity(new { error = "New parent organization not found." });
                }
                if (!string.Equals(newParent.OrgType, "MAO", StringComparison.Ordinal))
                {
                    await tx.RollbackAsync(ct);
                    return Results.UnprocessableEntity(new { error = $"An ORGANISATION's parent must be a MAO (got {newParent.OrgType})." });
                }

                var oldParentOrgId = org.ParentOrgId;
                var oldMaterializedPath = org.MaterializedPath;

                // Re-parent + recompute the moved row's own materialized_path in the same tx.
                var newMaterializedPath = await orgRepo.ReparentAsync(conn, tx, orgId, newParent, now, ct);

                // Emit OrganizationMoved (old+new parent + old+new path for replay) + audit row.
                var @event = new OrganizationMoved
                {
                    OrgId = orgId,
                    OldParentOrgId = oldParentOrgId,
                    NewParentOrgId = newParent.OrgId,
                    OldMaterializedPath = oldMaterializedPath,
                    NewMaterializedPath = newMaterializedPath,
                    ActorId = actor.ActorId,
                    ActorRole = actor.ActorRole,
                    CorrelationId = actor.CorrelationId,
                };
                var outboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"org-{orgId}", @event, ct);
                var auditCtx = new AuditProjectionContext(
                    ActorId: actor.ActorId,
                    ActorPrimaryOrgId: actor.OrgId,
                    CorrelationId: actor.CorrelationId,
                    OccurredAt: new DateTimeOffset(@event.OccurredAt));
                var auditRow = auditMapper.Map(@event, auditCtx);
                await auditRepo.InsertAsync(conn, tx, @event.EventId, outboxId, @event.EventType, auditRow, auditCtx, ct);

                await tx.CommitAsync(ct);

                // S112 / TASK-11201 — named record (OrganizationResponse) replaces the anonymous shape;
                // BYTE-IDENTICAL wire JSON (same member names/order/nullability, camelCase Web default).
                return Results.Ok(new OrganizationResponse(
                    orgId,
                    org.OrgName,
                    org.OrgType,
                    newParent.OrgId,
                    newMaterializedPath,
                    org.AgreementCode,
                    org.OkVersion));
            }
            catch
            {
                await tx.RollbackAsync(ct);
                throw;
            }
        }).RequireAuthorization("HROrAbove") // policy floor; GlobalAdmin enforced in-handler (HasGlobalScope)
        .Produces<OrganizationResponse>(StatusCodes.Status200OK); // S112 / TASK-11201

        // 2e. GET /api/admin/organizations/tree — S98 / ADR-035 aggregated MAO→Organisation forest.
        //
        // Returns the forest with per-node employeeCount (Organisation = its own active users;
        // MAO = Σ its Organisations). SET-BASED — one GROUP BY over users, the orgs
        // fetched active, the forest assembled in C# (NO N+1). Visibility-bounded: GlobalAdmin → all;
        // scoped roles → their GetAccessibleOrgsAsync(LocalHR) set (the same per-org floor as the
        // GET-list endpoint above). HROrAbove read floor.
        app.MapGet("/api/admin/organizations/tree", async (
            OrganizationRepository orgRepo,
            OrgScopeValidator scopeValidator,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // Visibility set: null → unrestricted (GlobalAdmin); otherwise the exact accessible-org
            // ids (LocalHR-floored, same gate as the GET-list endpoint). Employees/below-floor → [].
            var accessible = await scopeValidator.GetAccessibleOrgsAsync(actor, StatsTidRoles.LocalHR, ct);
            HashSet<string>? visible = accessible is null ? null : new HashSet<string>(accessible, StringComparer.Ordinal);

            // Fetch the active orgs + the set-based employee-count aggregate.
            var allOrgs = await orgRepo.GetAllAsync(ct);
            var empCounts = await orgRepo.GetActiveEmployeeCountByOrgAsync(ct);

            // An Organisation is visible if it ∈ the accessible set (or unrestricted). A MAO is
            // visible if unrestricted OR it has at least one visible child Organisation (a scoped
            // HR sees the MAO header for the Organisations it can reach). The MAO count sums ONLY
            // its visible children's counts.
            bool OrgVisible(string id) => visible is null || visible.Contains(id);

            var organisationsByParent = allOrgs
                .Where(o => string.Equals(o.OrgType, "ORGANISATION", StringComparison.Ordinal))
                .GroupBy(o => o.ParentOrgId ?? string.Empty, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

            // S101/TASK-10101: the forest nodes are the named OrgTreeMaoNode / OrgTreeOrganisationNode.
            // The visibility filter + the per-MAO rollup are UNCHANGED. S103/TASK-10304: the per-
            // Organisation enhed nesting is retired with the legacy Enhed tables (unit display returns
            // in Enhedsspor Phase 3).
            var forest = new List<OrgTreeMaoNode>();
            foreach (var mao in allOrgs.Where(o => string.Equals(o.OrgType, "MAO", StringComparison.Ordinal))
                                       .OrderBy(o => o.MaterializedPath, StringComparer.Ordinal))
            {
                var children = organisationsByParent.TryGetValue(mao.OrgId, out var kids) ? kids : new List<StatsTid.SharedKernel.Models.Organization>();

                var visibleChildren = children
                    .Where(c => OrgVisible(c.OrgId))
                    .OrderBy(c => c.MaterializedPath, StringComparer.Ordinal)
                    .Select(c => new OrgTreeOrganisationNode(
                        OrgId: c.OrgId,
                        OrgName: c.OrgName,
                        OrgType: c.OrgType,
                        ParentOrgId: c.ParentOrgId,
                        MaterializedPath: c.MaterializedPath,
                        AgreementCode: c.AgreementCode,
                        OkVersion: c.OkVersion,
                        EmployeeCount: empCounts.TryGetValue(c.OrgId, out var n) ? n : 0L))
                    .ToList();

                // GlobalAdmin sees every MAO (even childless); a scoped role only sees a MAO that
                // has at least one visible child Organisation.
                if (visible is not null && visibleChildren.Count == 0)
                    continue;

                forest.Add(new OrgTreeMaoNode(
                    OrgId: mao.OrgId,
                    OrgName: mao.OrgName,
                    OrgType: mao.OrgType,
                    ParentOrgId: mao.ParentOrgId,
                    MaterializedPath: mao.MaterializedPath,
                    AgreementCode: mao.AgreementCode,
                    OkVersion: mao.OkVersion,
                    EmployeeCount: visibleChildren.Sum(c => (long)c.EmployeeCount),
                    Organisations: visibleChildren));
            }

            return Results.Ok(new OrgTreeResponse(forest));
        }).RequireAuthorization("HROrAbove")
        .Produces<OrgTreeResponse>(StatusCodes.Status200OK); // S111 / TASK-11101 — envelope { tree: [...] }

        // ═══════════════════════════════════════════
        // User Endpoints
        // ═══════════════════════════════════════════

        // 3. GET /api/admin/organizations/{orgId}/users — List users in org
        app.MapGet("/api/admin/organizations/{orgId}/users", async (
            string orgId,
            UserRepository userRepo,
            OrgScopeValidator scopeValidator,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // Validate actor scope covers target org. S76 B1: HROrAbove policy → LocalHR floor.
            var (allowed, reason) = await scopeValidator.ValidateOrgAccessAsync(actor, orgId, StatsTidRoles.LocalHR, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            // S35 Step 7a cycle 1 absorption (Codex WARNING-1) — list rows now
            // carry primaryOrgId (for the UI table render at L368) AND version
            // (so the frontend `User` interface in useAdmin.ts stays honest
            // about its row-version field). The edit flow still re-fetches via
            // the per-user GET endpoint to bind the ETag header before PUT;
            // list-row version is for type-honesty and forward-compat, not the
            // source of truth on the next PUT.
            var users = await userRepo.GetByOrgWithVersionAsync(orgId, ct);

            // NEVER return password hashes
            // S115 / TASK-11501 — named record (OrgUserListItem) replaces the anonymous row;
            // BYTE-IDENTICAL wire JSON (bare array stays bare).
            var response = users.Select(row => new OrgUserListItem(
                UserId: row.User.UserId,
                Username: row.User.Username,
                DisplayName: row.User.DisplayName,
                Email: row.User.Email,
                PrimaryOrgId: row.User.PrimaryOrgId,
                AgreementCode: row.User.AgreementCode,
                EmploymentCategory: row.User.EmploymentCategory,
                Version: row.Version));

            return Results.Ok(response);
        }).RequireAuthorization("HROrAbove")
        .Produces<IEnumerable<OrgUserListItem>>(StatusCodes.Status200OK); // S115 — BARE array (stays bare)

        // 3b. GET /api/admin/users/{userId} — Read single user with ETag
        //
        // S35 / TASK-3506 — admin-strict If-Match GET partner per ADR-019 D2
        // (4th application after S25 agreement_configs / position_override_configs /
        // wage_type_mappings; closest sibling precedent at
        // EmployeeProfileEndpoints.cs:105-142 GET). Stamps `ETag: "<version>"` from
        // the same atomic snapshot it serializes (TASK-3505's non-tx
        // GetByIdWithVersionAsync overload) so the admin UI's subsequent PUT can
        // compose a coherent If-Match. RBAC HROrAbove matches the existing PUT +
        // POST on the same resource (cycle-1 Reviewer WARNING absorption: NOT
        // LocalAdminOrAbove — keeps read access aligned with the GET-list endpoint
        // above; admin-strict If-Match enforcement happens on the PUT below).
        // NEVER returns password_hash — body shape mirrors the list-endpoint
        // projection above (L280-288) plus okVersion/employmentCategory/version.
        app.MapGet("/api/admin/users/{userId}", async (
            string userId,
            UserRepository userRepo,
            // S141 / TASK-14104 (refinement B0) — the scheduled agreement-code change rides along.
            UserAgreementCodeRepository userAgreementCodeRepo,
            OrgScopeValidator scopeValidator,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            var hit = await userRepo.GetByIdWithVersionAsync(userId, ct);
            if (hit is null)
                return Results.NotFound(new { error = "User not found" });
            var (user, version) = hit.Value;

            // S76 B1: HROrAbove policy → LocalHR floor.
            var (allowed, reason) = await scopeValidator.ValidateOrgAccessAsync(actor, user.PrimaryOrgId, StatsTidRoles.LocalHR, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            // ── S141 / TASK-14104 (refinement B0, owner requirement 2026-09-11) ──
            // Read AFTER the scope check, deliberately: it is the same subject and the same tenant
            // data, but a read that runs before authorisation is a habit worth not forming.
            //
            // This read is DELIBERATELY tolerant of "no row covers today". `user.AgreementCode` is
            // the live cache and is NOT NULL, so this endpoint has always answered for such a user
            // and must keep doing so — turning a 200 into a 404 here would be a behaviour regression
            // dressed as a correctness fix, and the state has its own detector (S141's B8,
            // TASK-14105). The profile GET 404s for the equivalent shape because its whole body
            // comes from the covering row; here only this one additive member does, so a null is the
            // honest answer: nothing is scheduled that we can name.
            var agreementHit = await userAgreementCodeRepo.GetAsOfTodayWithScheduledAsync(userId, ct);
            var scheduledAgreement = agreementHit?.Scheduled is { } s
                ? new ScheduledAgreementCodeChangeDto(s.EffectiveFrom, s.EffectiveTo, s.AgreementCode)
                : null;

            context.Response.Headers.ETag = $"\"{version}\"";

            // S112 / TASK-11201 — named record (UserDetailResponse) replaces the anonymous shape.
            // S141 / TASK-14104 — one ADDITIVE, nullable member; every existing client reads the
            // same nine fields in the same order and is unaffected.
            return Results.Ok(new UserDetailResponse(
                user.UserId,
                user.Username,
                user.DisplayName,
                user.Email,
                user.PrimaryOrgId,
                user.AgreementCode,
                user.OkVersion,
                user.EmploymentCategory,
                version,
                scheduledAgreement));
        }).RequireAuthorization("HROrAbove")
        .Produces<UserDetailResponse>(StatusCodes.Status200OK);

        // 4. POST /api/admin/users — Create user
        app.MapPost("/api/admin/users", async (
            CreateUserRequest request,
            OrgScopeValidator scopeValidator,
            OrganizationRepository orgRepo,
            DbConnectionFactory dbFactory,
            IOutboxEnqueue outbox,
            UserAgreementCodeRepository userAgreementCodeRepo,
            AgreementConfigRepository agreementConfigRepo,
            ReportingLineRepository reportingLineRepo,
            // S143 / TASK-14308 (QUAL-177, owner ruling OQ-4) — the create-person handler writes the
            // employee_profiles row through this repository's CreateAsync, the single write path shared
            // by the two create-a-person routes (this endpoint and the boot backfill seeder); it used
            // to carry its own INSERT statement (step (2) below). Not the ONLY insert into the table:
            // the dated writer's Case A also produces a net-new row, by design.
            EmployeeProfileRepository employeeProfileRepo,
            // S148 C-13 (ADR-040 D4) — writes the person's first dated organisation row, step (2e).
            UserOrganisationRepository userOrganisationRepo,
            IAuditProjectionMapper<UserCreated> auditMapper,
            IAuditProjectionMapper<EmployeeProfileCreated> profileCreatedMapper,
            IAuditProjectionMapper<UserAgreementCodeSeeded> uacSeededMapper,
            IAuditProjectionMapper<UserOrganisationSeeded> orgSeededMapper,
            IAuditProjectionMapper<ReportingLineAssigned> lineAssignedMapper,
            AuditProjectionRepository auditRepo,
            ILoggerFactory loggerFactory,
            // S139 / TASK-13907 — the server-"today" seam (TimeProvider.System in production).
            // Read exactly ONCE below into `effectiveFrom`, which then supplies every dated value
            // of this create that starts today: the profile row's effective_from, the defaulted
            // employment start, the agreement-code effective_from and the reporting-line
            // effective_from. The organisation row is the one dated value that does not: it starts
            // at the fixed 0001-01-01 (step (2e), NR-P7). The AUDIT timestamps below deliberately
            // keep DateTime.UtcNow.
            //
            // S142 / TASK-14202 — the INSTANT this provider yields is still UTC; the CALENDAR DAY
            // derived from it below is now the Europe/Copenhagen day (CopenhagenBusinessDate). The
            // audit stamps are unaffected: an instant is not a date.
            TimeProvider timeProvider,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();
            var logger = loggerFactory.CreateLogger("StatsTid.Backend.Api.Endpoints.AdminEndpoints.UsersPost");

            // Validate actor scope covers target org. S91 TASK-9102: tree-page surface opened to
            // LocalHR — HROrAbove policy → LocalHR floor. Org-scope containment unchanged (HR stays
            // bounded to its own org subtree; the optional create+assign approver below remains
            // same-tree-validated, so the new edge cannot escape the actor's scope).
            var (allowed, reason) = await scopeValidator.ValidateOrgAccessAsync(actor, request.PrimaryOrgId, StatsTidRoles.LocalHR, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            // S95 / ADR-035 slice 4 — ORGANISATION-HOME GUARD. A user must sit on an ORGANISATION
            // (employees live on Organisations, not on MAOs — the flat-authority model). Reject a
            // primary_org_id whose org_type is not ORGANISATION (mirrors the S93 grant-MAO-reject).
            // This makes "users sit on Organisations" invariant by-construction via the guarded
            // endpoint; raw-SQL seeds (init.sql / demo) comply by construction.
            var homeOrg = await orgRepo.GetByIdAsync(request.PrimaryOrgId, ct);
            if (homeOrg is null)
                return Results.BadRequest(new { error = "Primary org not found." });
            if (!string.Equals(homeOrg.OrgType, "ORGANISATION", StringComparison.Ordinal))
                return Results.BadRequest(new { error = "A user's primary org must be an Organisation (a MAO holds no employees)." });

            // Hash password with BCrypt
            var passwordHash = BCrypt.Net.BCrypt.HashPassword(request.Password);

            // Open the connection up-front: pre-flight existence check runs OUTSIDE the
            // tx (read-only, no atomicity benefit and would only extend tx duration —
            // S26 TASK-2605b Reviewer NOTE 1+2). The same connection then carries the
            // tx for the atomic INSERT + outbox emit per ADR-018 D3.
            var now = DateTime.UtcNow;
            await using var conn = dbFactory.Create();
            await conn.OpenAsync(ct);

            // Check if user already exists (pre-flight, outside tx)
            await using (var checkCmd = new NpgsqlCommand(
                "SELECT COUNT(*) FROM users WHERE user_id = @userId OR username = @username", conn))
            {
                checkCmd.Parameters.AddWithValue("userId", request.UserId);
                checkCmd.Parameters.AddWithValue("username", request.Username);
                var existingCount = (long)(await checkCmd.ExecuteScalarAsync(ct))!;
                if (existingCount > 0)
                    return Results.Conflict(new { error = "User with this ID or username already exists" });
            }

            // Atomic 4-way INSERT + outbox-emit per ADR-018 D3 + S31 TASK-3108:
            // (1) users INSERT, (2) employee_profiles INSERT, (3) UserCreated outbox
            // enqueue, (4) EmployeeProfileCreated outbox enqueue — all ride a single
            // explicit transaction on the same connection; commit at end of try,
            // rollback on throw. S31 invariant: every active user has exactly one
            // live employee_profiles row. Field defaults mirror EmployeeProfileSeeder
            // (TASK-3106): part_time_fraction=1.000, position=NULL; HR overrides via TASK-3107
            // PUT /api/admin/employee-profiles/{employeeId}.
            //
            // S143 / TASK-14308 — THE DATE DOES **NOT** MIRROR THE SEEDER, and this comment used to
            // claim it did ("EffectiveFrom uses 0001-01-01 anchor (same as backfill)"). The code has
            // stamped TODAY here since S33 / TASK-3312b, so the sentence had been false for a hundred
            // sprints and directly contradicted the S137 ruling twenty lines below it. The two paths
            // differ ON PURPOSE: a BACKFILL covers employees who already existed and must therefore
            // resolve for historical dates (hence the 0001-01-01 anchor), while an admin create is a
            // steady-state event whose profile genuinely begins today — and a today-stamp is what
            // keeps a same-day PUT on the same-day UPDATE route rather than a cross-day supersession.
            // Both dates now travel to the same writer, EmployeeProfileRepository.CreateAsync, as a
            // stated argument.
            // S137 / TASK-13708 (OWNER RULING 2026-09-02) — ONE date for the whole create.
            // `effectiveFrom` (today in Copenhagen) is the profile row's effective_from (S33 today-stamp,
            // step (2) below) AND the EmployeeProfileCreated event's EffectiveFrom (step (4)),
            // AND — when the request omits a hire date — the stored employment_start_date
            // (step (1)). Computed ONCE here so the three can never disagree (e.g. a midnight
            // straddle between two separate UtcNow reads would otherwise leave a profile
            // boundary one day off its employment edge — exactly the unplannable shape the
            // ruling exists to prevent).
            //
            // WHY the default (plain language): S137 made profile effective dates payroll
            // segment boundaries. A new hire created WITHOUT a hire date used to get a profile
            // row dated today but an UNBOUNDED employment window (NULL = ADR-040 D2 "unbounded
            // past"). The creation month then contained a mid-month profile boundary with no
            // employment edge to explain it — the planner treated it as a genuine split of a
            // whole-window rule (two EMPLOYED segments) and REFUSED the month, and the compliance
            // check resolved the profile at month-start (before the row existed) and hit the old
            // profile-not-found 500. With the hire date recorded, the same date is an
            // EmploymentStarted edge that outranks the profile-change cause in the tie-break, the
            // pre-hire span is typed NOT_EMPLOYED, and the month plans. The owner ruled (fork
            // presented: register / default / reject): "unknown hire date" means "hired today".
            // An explicitly supplied date is stored verbatim as before. Seeded/legacy users whose
            // employment_start_date is already NULL are NOT backfilled — D2 semantics are
            // unchanged for them; this only changes what a NEW admin create stores when the
            // field is omitted.
            //
            // S139 / TASK-13907 — the clock SOURCE is the injected TimeProvider
            // (TimeProvider.System in production), not the wall clock. Step-5a EXTENDED the S137
            // "ONE date" rule above to the create's other two dated writes: the agreement-code row
            // and the new PRIMARY reporting line now REUSE this value instead of each reading the
            // clock again, so "the three can never disagree" is true of every today-dated cell this
            // request writes, not just the first three. (The organisation row reads no clock at all:
            // it starts at the fixed 0001-01-01, step (2e).)
            //
            // S142 / TASK-14202 (census row 1) — THE DAY CHANGED, NOT THE CLOCK. This used to be
            // `DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime)` — the UTC calendar day.
            // Every user of this product is Danish, and Copenhagen is one hour (CET) or two (CEST)
            // ahead of UTC, so between Danish midnight and UTC midnight the UTC day is still
            // YESTERDAY in Denmark. An HR admin creating a new hire at 00:30 local therefore dated
            // that person's ENTIRE record — employment start, profile interval, agreement interval,
            // manager edge, and all three mirroring events — one day early, every night of the year.
            // The value is now the Copenhagen calendar day off the same injected instant
            // (DST-correct; see CopenhagenBusinessDate). The instant itself stays UTC, and so does
            // every audit / `created_at` stamp below it: moving an INSTANT would reorder the audit
            // chain, which is an inviolable invariant, and is a different change from this one.
            //
            // SHIPS IN ONE COMMIT WITH UserAgreementCodeRepository's own `Today()` (census row 52),
            // for a concrete reason. That repository re-derives "today" itself to decide which row
            // feeds the `users.agreement_code` cache and — via GetCurrentAsync — the agreement code
            // the LOGIN TOKEN carries. Had only one of the two moved, a user created at 23:30Z would
            // hold an agreement row starting on the Copenhagen day while the repository still asked
            // for the UTC day: no row would cover "today", and login would fall through
            // AuthEndpoints' `canonicalAgreementCode ?? dbUser.AgreementCode` defensive fallback
            // until UTC midnight — a silent inconsistency logged as a warning, not a failure.
            var effectiveFrom = CopenhagenBusinessDate.Today(timeProvider);
            var employmentStartDateDefaulted = request.EmploymentStartDate is null;
            var employmentStartDate = request.EmploymentStartDate ?? effectiveFrom;

            // Last before the transaction, after the 409 for a known number: the OK version, then the agreement
            // code. The code is checked on today, the first day of the row written below, also when the hire date
            // is earlier.
            if (OkVersionRefusal(request.OkVersion) is { } versionRefusal)
                return versionRefusal;
            if (string.IsNullOrWhiteSpace(request.AgreementCode))
                return Results.BadRequest(new { error = MissingAgreementCodeError });
            if (await AgreementCodeInForceCheck.RefusalAsync(
                    agreementConfigRepo, request.AgreementCode, effectiveFrom, effectiveFrom, ct) is { } codeRefusal)
                return codeRefusal;

            var email = NormaliseEmail(request.Email);

            // S138 Step-5a (Reviewer BLOCKER, absorbed): the committed `users.version` for THIS
            // create. The users INSERT below writes version 1, but step (2c) then routes through
            // UserAgreementCodeRepository, which since S138 owns the `users.agreement_code` cache
            // and bumps `users.version` with it — so the row commits at 2, not 1. The 201 must hand
            // the caller the token the row ACTUALLY has, or the admin UI's very next PUT composes a
            // stale If-Match and 412s. Sourced from the party that performed the bump (never
            // recomputed as "expected + 1") — the same one-authority-per-fact rule the users PUT uses.
            long createdUsersVersion = 1L;

            // READ COMMITTED, stated explicitly (PAT-015): the first statement waits for the pay-inputs lock, and
            // everything after it must see what committed during the wait.
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

            try
            {
                // (0) S150 R23 — the pay-inputs lock exclusive, the FIRST statement; nothing is held before it on this
                // or any other connection (the scope check, the organisation read and the existence check above have
                // finished). A new employee's agreement-code, organisation and profile rows decide which employees a
                // dated configuration write covers; a re-deriving writer reads that set under this lock and locks
                // those employees (Block C, R17), so a creation must not land in the middle of one. Lock order: pay
                // inputs → reporting-org- (step 6, with an approver) → the users rows.
                await PayInputsLock.AcquireExclusiveAsync(conn, tx, ct);

                // (1) users INSERT
                await using var cmd = new NpgsqlCommand(
                    """
                    INSERT INTO users (user_id, username, password_hash, display_name, email, primary_org_id, agreement_code, ok_version, employment_category, employment_start_date, is_active, created_at, updated_at)
                    VALUES (@userId, @username, @passwordHash, @displayName, @email, @primaryOrgId, @agreementCode, @okVersion, 'Standard', @employmentStartDate, TRUE, @now, @now)
                    """, conn, tx);
                cmd.Parameters.AddWithValue("userId", request.UserId);
                cmd.Parameters.AddWithValue("username", request.Username);
                cmd.Parameters.AddWithValue("passwordHash", passwordHash);
                cmd.Parameters.AddWithValue("displayName", request.DisplayName);
                cmd.Parameters.AddWithValue("email", (object?)email ?? DBNull.Value);
                cmd.Parameters.AddWithValue("primaryOrgId", request.PrimaryOrgId);
                cmd.Parameters.AddWithValue("agreementCode", request.AgreementCode);
                cmd.Parameters.AddWithValue("okVersion", request.OkVersion);
                // S136 stored NULL here when omitted (ADR-040 D2 "unbounded past"). S137 /
                // TASK-13708 owner ruling 2026-09-02: omitted ⇒ the profile's effective_from
                // (today) — never NULL from this path any more. See the block above the tx for why.
                cmd.Parameters.AddWithValue("employmentStartDate", employmentStartDate);
                cmd.Parameters.AddWithValue("now", now);
                await cmd.ExecuteNonQueryAsync(ct);

                // (1b) users_audit CREATED row in-tx — S35 / TASK-3506 closes the
                // last unprotected admin write surface under the ADR-019 D8
                // every-CREATE-gets-a-CREATED-audit-row invariant. Mirrors the
                // employee_profile_audit CREATED row below (L411-422) + the
                // user_agreement_codes_audit CREATED row at L456-477. users.version
                // is schema DEFAULT 1 from TASK-3501; version_before NULL (no
                // predecessor); version_after = 1. password_hash deliberately
                // EXCLUDED from new_data — audit JSONB must never carry credentials.
                // new_data is a HAND-ENUMERATED subset (not a full-row snapshot): every field the
                // create request can set must be listed here or its origin is unprovable later.
                // employmentStartDate (ADR-040) is the EFFECTIVE STORED value — S137 / TASK-13708
                // defaults an omitted hire date to the profile's effective_from, so recording the
                // as-sent value (S136 behaviour: JSON null when omitted) would no longer match the
                // row. employmentStartDateDefaulted (S137, additive) tells an auditor whether that
                // date was supplied by the admin (false) or defaulted by the system (true) — without
                // it a defaulted date and a coincidentally-supplied same date are indistinguishable
                // after the fact.
                var userNewData = JsonSerializer.Serialize(new
                {
                    displayName = request.DisplayName,
                    email,
                    primaryOrgId = request.PrimaryOrgId,
                    agreementCode = request.AgreementCode,
                    employmentStartDate,
                    employmentStartDateDefaulted,
                });
                await using (var userAuditCmd = new NpgsqlCommand(
                    """
                    INSERT INTO users_audit (
                        user_id, action,
                        previous_data, new_data,
                        version_before, version_after,
                        actor_id, actor_role)
                    VALUES (
                        @userId, 'CREATED',
                        NULL, @newData::jsonb,
                        NULL, 1,
                        @actorId, @actorRole)
                    """, conn, tx))
                {
                    userAuditCmd.Parameters.AddWithValue("userId", request.UserId);
                    userAuditCmd.Parameters.AddWithValue("newData", userNewData);
                    userAuditCmd.Parameters.AddWithValue("actorId", actor.ActorId ?? "unknown");
                    userAuditCmd.Parameters.AddWithValue("actorRole", actor.ActorRole ?? "unknown");
                    await userAuditCmd.ExecuteNonQueryAsync(ct);
                }

                // (2) employee_profiles INSERT — S31 invariant: every active user has
                // exactly one live profile row (effective_to IS NULL).
                // S33 in-flight defect fix: stamp effective_from = today (the Copenhagen day
                // since S142 / TASK-14202; the UTC day before that) instead of
                // using the schema DEFAULT '0001-01-01'. Under TASK-3302's new 3-case
                // routing, default-seeded rows would trigger Case C cross-day supersession
                // on the first PUT (because '0001-01-01' < today), creating a brand-new
                // successor row at version=1 instead of UPDATE-in-place at version=2.
                // Stamping today aligns same-day-edit semantics with admin expectations.
                // S137 / TASK-13708 — the stamp is the shared `effectiveFrom` computed above the
                // tx: the SAME value the users row stores as employment_start_date when the request
                // omitted a hire date (row/row parity by construction, see the block above the tx).
                // S137 / ADR-040 D4 (TASK-13704) — employment_category is populated same-tx
                // from the users value via a scalar subselect inside CreateAsync (the users INSERT
                // at (1) above wrote it in THIS transaction, so the subselect sees it; today that
                // value is the hardcoded 'Standard', and the subselect keeps this site
                // correct-by-construction if (1) ever changes). dated==live is the S137
                // invariant; users' category is write-once until Increment 3, so
                // copy-from-users == copy-from-predecessor by construction.
                //
                // S143 / TASK-14308 (QUAL-177, owner ruling OQ-4) — THIS USED TO BE AN INLINE
                // INSERT. It now routes through EmployeeProfileRepository.CreateAsync, the single
                // write path for a net-new profile row, which is a (conn, tx) overload and therefore
                // rides THIS transaction: the four-way atomic unit below is untouched, and a 23505
                // on idx_employee_profiles_live still surfaces to this handler's catch as before.
                //
                // THE DATE IS PASSED, NOT RE-READ. `effectiveFrom` is the single pre-transaction
                // value computed above — the S137 owner ruling "ONE date for the whole create".
                // CreateAsync used to read the Copenhagen clock itself; had it kept doing so, wiring
                // this path through it would have introduced a SECOND clock read inside the one
                // create whose entire purpose is that there is exactly one, so a midnight straddle
                // could again leave the users row, the profile row and the event a day apart. That
                // is why the consolidation needed a signature change rather than a move.
                var (profileId, profileVersion) = await employeeProfileRepo.CreateAsync(
                    conn, tx,
                    new EmployeeProfileCreateRequest(
                        EmployeeId: request.UserId,
                        PartTimeFraction: 1.000m,
                        Position: null,
                        EffectiveFrom: effectiveFrom),
                    ct);

                // (2b) employee_profile_audit CREATED row in-tx (Step 7a P2 fix —
                // every admin-created profile MUST have an origin audit row to keep
                // the audit chain complete from day one). Mirrors the UPDATED audit
                // shape at EmployeeProfileEndpoints.cs PUT path. previous_data is
                // NULL (no predecessor), version_before is NULL (no prior version),
                // version_after = the version the write actually produced (1).
                // S143 / TASK-14308 — version_after was the literal `1`; it is now taken from
                // CreateAsync's return, the party that performed the write. Same value, but it can
                // no longer disagree with the row — the one-authority-per-fact rule already applied
                // to `createdUsersVersion` above.
                var profileNewData = JsonSerializer.Serialize(new
                {
                    partTimeFraction = 1.000m,
                    position = (string?)null,
                });
                await using (var profileAuditCmd = new NpgsqlCommand(
                    """
                    INSERT INTO employee_profile_audit (
                        profile_id, employee_id, action,
                        previous_data, new_data,
                        version_before, version_after,
                        actor_id, actor_role)
                    VALUES (
                        @profileId, @employeeId, 'CREATED',
                        NULL, @newData::jsonb,
                        NULL, @versionAfter,
                        @actorId, @actorRole)
                    """, conn, tx))
                {
                    profileAuditCmd.Parameters.AddWithValue("profileId", profileId);
                    profileAuditCmd.Parameters.AddWithValue("employeeId", request.UserId);
                    profileAuditCmd.Parameters.AddWithValue("newData", profileNewData);
                    profileAuditCmd.Parameters.AddWithValue("versionAfter", profileVersion);
                    profileAuditCmd.Parameters.AddWithValue("actorId", actor.ActorId ?? "unknown");
                    profileAuditCmd.Parameters.AddWithValue("actorRole", actor.ActorRole ?? "unknown");
                    await profileAuditCmd.ExecuteNonQueryAsync(ct);
                }

                // (2c) user_agreement_codes Case A INSERT in-tx (S34 / TASK-3407,
                // ADR-023 D2 option (b)) — extends the existing S31 4-way atomicity
                // to 6-way: users + employee_profiles + employee_profile_audit +
                // user_agreement_codes + user_agreement_codes_audit + 3 outboxes.
                // Routes through UserAgreementCodeRepository.SupersedeAndCreateAsync
                // with expectedVersion=null → Case A (Created) because POST creates a
                // brand-new user with no predecessor row. EffectiveFrom = today (the
                // Copenhagen day, S142 / TASK-14202)
                // mirrors the employee_profiles today-stamp convention at L383 (S33
                // in-flight defect fix — keeps same-day-edit semantics aligned).
                // Diverges from the seeder's '0001-01-01' anchor because admin-POST
                // is a steady-state path, not a history-covering bootstrap.
                //
                // S139 / TASK-13907 (Step-5a) — this REUSES the once-computed `effectiveFrom`
                // rather than reading the clock again. It was a second `DateTime.UtcNow` read
                // before, which quietly contradicted the S137 "computed ONCE so the three can
                // never disagree" rule above: a create crossing midnight could date the
                // profile row the 7th and the agreement row the 8th, leaving the agreement
                // uncovered for the employee's first day. Same date by construction now.
                // S142 / TASK-14202 — the midnight that matters is now COPENHAGEN midnight, which
                // is exactly why the shared variable matters: both rows cross it together.
                var agreementToday = effectiveFrom;
                var agreementResult = await userAgreementCodeRepo.SupersedeAndCreateAsync(
                    conn, tx,
                    new UserAgreementCodeSupersedeRequest(
                        UserId: request.UserId,
                        AgreementCode: request.AgreementCode,
                        EffectiveFrom: agreementToday),
                    expectedVersion: null,
                    ct);

                // (2d) user_agreement_codes_audit CREATED row in-tx. Mirrors the
                // backfill seeder's audit shape (UserAgreementCodeBackfillSeeder) so
                // the admin-POST path and the seeder path leave audit rows of the
                // same shape. previous_data NULL (no predecessor); version_before
                // NULL; version_after = 1 (Case A baseline per ADR-020 D2).
                var agreementNewData = JsonSerializer.Serialize(new
                {
                    userId = request.UserId,
                    agreementCode = request.AgreementCode,
                    effectiveFrom = agreementToday.ToString("yyyy-MM-dd"),
                });
                await using (var agreementAuditCmd = new NpgsqlCommand(
                    """
                    INSERT INTO user_agreement_codes_audit (
                        assignment_id, user_id, action,
                        previous_data, new_data,
                        version_before, version_after,
                        actor_id, actor_role)
                    VALUES (
                        @assignmentId, @userId, 'CREATED',
                        NULL, @newData::jsonb,
                        NULL, @versionAfter,
                        @actorId, @actorRole)
                    """, conn, tx))
                {
                    agreementAuditCmd.Parameters.AddWithValue("assignmentId", agreementResult.AssignmentId);
                    agreementAuditCmd.Parameters.AddWithValue("userId", request.UserId);
                    agreementAuditCmd.Parameters.AddWithValue("newData", agreementNewData);
                    agreementAuditCmd.Parameters.AddWithValue("versionAfter", agreementResult.Version);
                    agreementAuditCmd.Parameters.AddWithValue("actorId", actor.ActorId ?? "unknown");
                    agreementAuditCmd.Parameters.AddWithValue("actorRole", actor.ActorRole ?? "unknown");
                    await agreementAuditCmd.ExecuteNonQueryAsync(ct);
                }

                // (2d′) S138 Step-5a (Reviewer BLOCKER, absorbed) — the paired users_audit row for
                // the cache refresh's version bump. The writer above owns `users.agreement_code`
                // and moves `users.version` with it; S138's standing rule is that a cache refresh
                // IS a users-row write and therefore owes an audit row (honoured on the users PUT,
                // the dedicated agreement-code endpoint and the profile PUT). Without this the
                // version chain skips 1 → 2 with nothing recording why, which is precisely the
                // "reconstructable after the fact" property the audit trail exists to hold.
                if (agreementResult.UsersCacheWritten)
                {
                    createdUsersVersion = agreementResult.UsersVersionAfter ?? createdUsersVersion;
                    var cachePrev = JsonSerializer.Serialize(new { agreementCode = agreementResult.PreviousAgreementCodeCache });
                    var cacheNew = JsonSerializer.Serialize(new { agreementCode = agreementResult.NewAgreementCodeCache });
                    await using var cacheAuditCmd = new NpgsqlCommand(
                        """
                        INSERT INTO users_audit (
                            user_id, action,
                            previous_data, new_data,
                            version_before, version_after,
                            actor_id, actor_role)
                        VALUES (
                            @userId, 'UPDATED',
                            @previousData::jsonb, @newData::jsonb,
                            @versionBefore, @versionAfter,
                            @actorId, @actorRole)
                        """, conn, tx);
                    cacheAuditCmd.Parameters.AddWithValue("userId", request.UserId);
                    cacheAuditCmd.Parameters.AddWithValue("previousData", cachePrev);
                    cacheAuditCmd.Parameters.AddWithValue("newData", cacheNew);
                    cacheAuditCmd.Parameters.AddWithValue(
                        "versionBefore", (object?)agreementResult.UsersVersionBefore ?? DBNull.Value);
                    cacheAuditCmd.Parameters.AddWithValue(
                        "versionAfter", (object?)agreementResult.UsersVersionAfter ?? DBNull.Value);
                    cacheAuditCmd.Parameters.AddWithValue("actorId", actor.ActorId ?? "unknown");
                    cacheAuditCmd.Parameters.AddWithValue("actorRole", actor.ActorRole ?? "unknown");
                    await cacheAuditCmd.ExecuteNonQueryAsync(ct);
                }

                // (2e) S148 C-13 (ADR-040 D4) — the person's first dated organisation row and its
                // user_organisations_audit CREATED row, in this transaction (the event is step (5b)).
                // It starts at 0001-01-01, NOT at `effectiveFrom` like every other dated row here
                // (NR-P7, DV-7): HR may later move this person's start date, profile and agreement code
                // back to their real first day, before today, and no route can move an organisation
                // row earlier — so the row must already cover those days, or the dated lookup would
                // find a profile with no organisation and refuse them. The backfill seeder uses the
                // same anchor through the same write path.
                var organisationRow = await userOrganisationRepo.InsertFirstRowAsync(
                    conn, tx, request.UserId, request.PrimaryOrgId,
                    actor.ActorId ?? "unknown", actor.ActorRole ?? "unknown", ct);

                // (3) UserCreated outbox emit in-tx (BEFORE CommitAsync) so the
                // users row and the outbox row commit atomically per ADR-018 D3.
                var @event = new UserCreated
                {
                    UserId = request.UserId,
                    Username = request.Username,
                    DisplayName = request.DisplayName,
                    PrimaryOrgId = request.PrimaryOrgId,
                    AgreementCode = request.AgreementCode,
                    OkVersion = request.OkVersion,
                    ActorId = actor.ActorId,
                    ActorRole = actor.ActorRole,
                    CorrelationId = actor.CorrelationId
                };
                // S44 TASK-4413: UserCreated enqueue converted to capture outbox_id +
                // audit_projection insert (ADR-026 D2 sync-in-tx). EmployeeProfileCreated
                // below converted in S44c TASK-4413c. UserAgreementCodeSeeded below
                // converted in S44b TASK-4413b.
                var userCreatedOutboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"user-{request.UserId}", @event, ct);
                var userCreatedAuditCtx = new AuditProjectionContext(
                    ActorId: actor.ActorId,
                    ActorPrimaryOrgId: actor.OrgId,
                    CorrelationId: actor.CorrelationId,
                    OccurredAt: new DateTimeOffset(@event.OccurredAt));
                var userCreatedAuditRow = auditMapper.Map(@event, userCreatedAuditCtx);
                await auditRepo.InsertAsync(conn, tx, @event.EventId, userCreatedOutboxId, @event.EventType, userCreatedAuditRow, userCreatedAuditCtx, ct);

                // (4) EmployeeProfileCreated outbox emit in-tx. Stream
                // employee-profile-{employeeId} per ADR-018 D6 + S31.
                // S143 / TASK-14308 — this used to claim EffectiveFrom "matches EmployeeProfileSeeder's
                // 0001-01-01 anchor": the third and last copy of a sentence that stopped being true in
                // S33 (see the corrected block above the tx). It does NOT match the seeder. It matches
                // THE ROW THIS HANDLER JUST WROTE — today, in Copenhagen — which is the parity that
                // actually matters (ADR-018 D3), and the next paragraph is the absorption that
                // established it.
                // S33 Step 7a cycle 2 convergent BLOCKER absorption: event's EffectiveFrom
                // must match the row's stamped effective_from (ADR-018 D3 atomic-outbox
                // row/event parity). After TASK-3312b's admin-POST today-stamp, the row at
                // L383 carries today; pre-fix this event claimed '0001-01-01' (seeder
                // convention from S31 TASK-3108). Phase 4e replay consumers reconstructing
                // employee profile timelines from the event stream now see consistent state.
                // S137 / TASK-13708 — parity is now BY CONSTRUCTION: the event carries the same
                // `effectiveFrom` variable the row was stamped with (previously a second, independent
                // UtcNow read that could straddle midnight). Event schema unchanged (DEP-003).
                var profileEvent = new EmployeeProfileCreated
                {
                    ProfileId = profileId,
                    EmployeeId = request.UserId,
                    PartTimeFraction = 1.000m,
                    Position = null,
                    EffectiveFrom = effectiveFrom,
                    ActorId = actor.ActorId,
                    ActorRole = actor.ActorRole,
                    CorrelationId = actor.CorrelationId,
                };
                // S44c TASK-4413c: EmployeeProfileCreated cutover to
                // EnqueueAndReturnIdAsync + audit_projection insert (ADR-026 D2
                // sync-in-tx). TENANT_TARGETED — ResolvedTargetOrgId from the
                // request's PrimaryOrgId (the user being created).
                var profileOutboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"employee-profile-{request.UserId}", profileEvent, ct);
                var profileAuditCtx = new AuditProjectionContext(
                    ActorId: actor.ActorId,
                    ActorPrimaryOrgId: actor.OrgId,
                    CorrelationId: actor.CorrelationId,
                    OccurredAt: new DateTimeOffset(profileEvent.OccurredAt),
                    ResolvedTargetOrgId: request.PrimaryOrgId);
                var profileAuditRow = profileCreatedMapper.Map(profileEvent, profileAuditCtx);
                await auditRepo.InsertAsync(conn, tx, profileEvent.EventId, profileOutboxId, profileEvent.EventType, profileAuditRow, profileAuditCtx, ct);

                // (5) UserAgreementCodeSeeded outbox emit in-tx (S34 / TASK-3407,
                // ADR-023 D2). Same canonical user-{userId} stream as UserCreated
                // (TASK-3309 + backfill seeder convention) so the per-user lineage
                // replays in one walk. Seeded — NOT Changed/Superseded — because this
                // is the FIRST-EVER agreement-code assignment for the user (Step 0b
                // BLOCKER 1 absorption: no predecessor; matches the backfill seeder's
                // bootstrap semantic). EffectiveFrom = today (the Copenhagen day since S142 /
                // TASK-14202) mirrors the row's stamped effective_from at L432 (ADR-018 D3
                // atomic-outbox row/event parity) — same variable, so parity is by construction.
                var agreementSeededEvent = new UserAgreementCodeSeeded
                {
                    UserId = request.UserId,
                    AgreementCode = request.AgreementCode,
                    EffectiveFrom = agreementToday,
                    RowVersion = agreementResult.Version,
                    ActorId = actor.ActorId,
                    ActorRole = actor.ActorRole,
                    CorrelationId = actor.CorrelationId,
                };
                // S44b TASK-4413b: UserAgreementCodeSeeded cutover to
                // EnqueueAndReturnIdAsync + audit_projection insert (ADR-026 D2
                // sync-in-tx). TENANT_TARGETED — ResolvedTargetOrgId from the
                // request's PrimaryOrgId (the user being created).
                var uacSeededOutboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"user-{request.UserId}", agreementSeededEvent, ct);
                var uacSeededCtx = new AuditProjectionContext(
                    ActorId: actor.ActorId,
                    ActorPrimaryOrgId: actor.OrgId,
                    CorrelationId: actor.CorrelationId,
                    OccurredAt: new DateTimeOffset(agreementSeededEvent.OccurredAt),
                    ResolvedTargetOrgId: request.PrimaryOrgId);
                var uacSeededRow = uacSeededMapper.Map(agreementSeededEvent, uacSeededCtx);
                await auditRepo.InsertAsync(conn, tx, agreementSeededEvent.EventId, uacSeededOutboxId, agreementSeededEvent.EventType, uacSeededRow, uacSeededCtx, ct);

                // (5b) S148 C-13 — UserOrganisationSeeded for the row written at (2e), on the same
                // user-{userId} stream, with its inline audit projection row (ADR-026 D2), TENANT_TARGETED
                // at the request's organisation. Its values come from the row as read back, so row and
                // event cannot disagree (ADR-018 D3).
                var organisationSeededEvent = new UserOrganisationSeeded
                {
                    UserId = request.UserId,
                    AssignmentId = organisationRow.AssignmentId,
                    OrgId = organisationRow.OrgId,
                    EffectiveFrom = organisationRow.EffectiveFrom,
                    RowVersion = organisationRow.Version,
                    ActorId = actor.ActorId,
                    ActorRole = actor.ActorRole,
                    CorrelationId = actor.CorrelationId,
                };
                var orgSeededOutboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"user-{request.UserId}", organisationSeededEvent, ct);
                var orgSeededCtx = new AuditProjectionContext(
                    ActorId: actor.ActorId,
                    ActorPrimaryOrgId: actor.OrgId,
                    CorrelationId: actor.CorrelationId,
                    OccurredAt: new DateTimeOffset(organisationSeededEvent.OccurredAt),
                    ResolvedTargetOrgId: request.PrimaryOrgId);
                var orgSeededRow = orgSeededMapper.Map(organisationSeededEvent, orgSeededCtx);
                await auditRepo.InsertAsync(conn, tx, organisationSeededEvent.EventId, orgSeededOutboxId, organisationSeededEvent.EventType, orgSeededRow, orgSeededCtx, ct);

                // (6) S74 R9 — OPTIONAL atomic create+assign. When an approverId is supplied,
                //     create the new person's PRIMARY reporting line under it in the SAME tx, so
                //     the create+assign is all-or-nothing and the person is never an orphan via
                //     this path. ValidateSameOrganisationAsync/cycle-guard run in-tx (the (conn,tx)
                //     overloads see the just-inserted user row, which fresh-connection reads
                //     could not). Emits ReportingLineAssigned + a reporting_line_audit row,
                //     EXACTLY like the normal assign path (ReportingLineEndpoints assign).
                if (!string.IsNullOrWhiteSpace(request.ApproverId))
                {
                    // S74-7403 B1 — TOTAL LOCK ORDER (identical to the assign endpoints, deadlock-safe):
                    //   advisory → user rows id-ordered FOR UPDATE (in ValidateSameOrganisationAsync) →
                    //   cycle guard → slot. NO user row is locked before the advisory.
                    //
                    // Step 1a: derive the advisory key from the NEW user's Organisation. S95 / ADR-035
                    // slice 4: the tree-WALK is RETIRED — the new user's Organisation IS its
                    // primary_org_id (request.PrimaryOrgId), fixed by THIS tx's INSERT above (already
                    // exclusively held, invisible to any concurrent transfer until COMMIT) — so the key
                    // cannot drift and no post-validation re-acquire is needed.
                    string rlTreeRoot;
                    try
                    {
                        var newUserTreeRoot = request.PrimaryOrgId;

                        // Step 1b: take the tree advisory lock FIRST (parked → no user rows held).
                        await ReportingLineRepository.AcquireTreeLockAsync(conn, tx, newUserTreeRoot, ct);

                        // Step 2: same-Organisation validation UNDER the advisory — pins BOTH the new user
                        // AND the approver `users` rows FOR UPDATE in id-order (B1: a concurrent
                        // cross-Organisation transfer of the approver cannot create a cross-Organisation
                        // edge, ADR-027 D2). Returns the authoritative common Organisation (==
                        // newUserTreeRoot, since the new user's org is fixed). W1: throws
                        // InvalidOperationException when the approver (or the new user's org) cannot be
                        // resolved → clean 400 below.
                        rlTreeRoot = await reportingLineRepo.ValidateSameOrganisationAsync(
                            conn, tx, request.UserId, request.ApproverId!, ct);
                    }
                    catch (InvalidOperationException ioEx)
                    {
                        await tx.RollbackAsync(ct);
                        return Results.BadRequest(new { error = ioEx.Message });
                    }

                    // Step 3: R8 cycle guard — descendant walk under the held tree lock. A brand-new
                    // person has no descendants yet, but we run it for consistency (and it self-cycle-
                    // rejects approverId == userId with a friendly 4xx instead of a DB CHECK 23514).
                    await reportingLineRepo.GuardNoCycleAsync(conn, tx, request.UserId, request.ApproverId!, ct);

                    var newLine = new SharedKernel.Models.ReportingLine
                    {
                        ReportingLineId = Guid.NewGuid(),
                        EmployeeId = request.UserId,
                        ManagerId = request.ApproverId!,
                        OrganisationId = rlTreeRoot,
                        Relationship = "PRIMARY",
                        // S139 / TASK-13907 (Step-5a) — DATED field: the SAME once-computed
                        // `effectiveFrom` as the profile row, the employment start and the
                        // agreement row (it was its own DateTime.UtcNow read before). A manager
                        // edge dated a day later than the hire would leave the person's first day
                        // without an approver. `CreatedAt` below stays DateTime.UtcNow BY DESIGN
                        // — it is an audit/bookkeeping stamp, not a temporal boundary.
                        EffectiveFrom = effectiveFrom,
                        EffectiveTo = null,
                        Source = "MANUAL",
                        Version = 1,
                        CreatedBy = actor.ActorId ?? "system",
                        CreatedAt = DateTime.UtcNow,
                    };
                    // First assignment for a brand-new user — expectedCurrentVersion = null.
                    var persistedLine = await reportingLineRepo.AssignAsync(conn, tx, null, newLine, ct);

                    await using (var rlAuditCmd = new NpgsqlCommand(
                        """
                        INSERT INTO reporting_line_audit
                            (reporting_line_id, action, actor_id, correlation_id, version_before, version_after, metadata)
                        VALUES
                            (@lineId, 'ASSIGNED', @actorId, @correlationId, NULL, @versionAfter, NULL)
                        """, conn, tx))
                    {
                        rlAuditCmd.Parameters.AddWithValue("lineId", persistedLine.ReportingLineId);
                        rlAuditCmd.Parameters.AddWithValue("actorId", actor.ActorId ?? "system");
                        rlAuditCmd.Parameters.AddWithValue("correlationId", (object?)actor.CorrelationId ?? DBNull.Value);
                        rlAuditCmd.Parameters.AddWithValue("versionAfter", (object)persistedLine.Version);
                        await rlAuditCmd.ExecuteNonQueryAsync(ct);
                    }

                    await ReportingLineEndpoints.EmitWithAuditRowAsync(outbox, auditRepo, lineAssignedMapper, conn, tx, actor, $"reporting-line-{request.UserId}", new ReportingLineAssigned
                    {
                        ReportingLineId = persistedLine.ReportingLineId,
                        EmployeeId = persistedLine.EmployeeId,
                        ManagerId = persistedLine.ManagerId,
                        OrganisationId = persistedLine.OrganisationId,
                        Relationship = persistedLine.Relationship,
                        EffectiveFrom = persistedLine.EffectiveFrom,
                        Source = persistedLine.Source,
                        RowVersion = persistedLine.Version,
                        ActorId = actor.ActorId,
                        ActorRole = actor.ActorRole,
                        CorrelationId = actor.CorrelationId,
                    }, ct);
                }

                await tx.CommitAsync(ct);
            }
            catch (CrossOrganisationAssignmentException ex)
            {
                // S74 R9 — the supplied approver is in a different Organisation → 400, nothing
                // committed (the whole create+assign rolls back atomically).
                await tx.RollbackAsync(ct);
                return Results.Json(new { error = ex.Message }, statusCode: 400);
            }
            catch (ReportingCycleException ex)
            {
                // S74 R9 — the supplied approver is the new person (self-cycle) → 409, nothing
                // committed.
                await tx.RollbackAsync(ct);
                return Results.Json(new { error = ex.Message }, statusCode: 409);
            }
            catch (ConcurrentSeedConflictException ex)
            {
                // S35 / TASK-3502 — Case A concurrent-create race on
                // user_agreement_codes (partial-unique-index 23505). Two concurrent
                // admin POSTs for the same user_id can both route through
                // UserAgreementCodeRepository.SupersedeAndCreateAsync Case A (no
                // predecessor) and collide on idx_user_agreement_codes_live; the
                // loser surfaces here. Map to 409 Conflict per RFC 7232 §4.1 —
                // symmetric to OptimisticConcurrencyException → 412 elsewhere.
                await tx.RollbackAsync(ct);
                logger.LogWarning(
                    "Admin POST /api/admin/users lost a concurrent-create race on user_agreement_codes for user_id='{UserId}' (SqlState 23505); returning 409 Conflict",
                    ex.UserId);
                return Results.Conflict(new
                {
                    error = "User agreement-code assignment exists due to a concurrent-create race; refresh and retry.",
                    userId = ex.UserId,
                    hint = "retry — concurrent seed/create raced"
                });
            }
            catch (PostgresException pgEx) when (pgEx.SqlState == "23505")
            {
                // S35 Step 7a close — in-flight defect absorption. The pre-flight
                // existence check at L382-390 runs OUTSIDE the tx, so two concurrent
                // admin POSTs for the same user_id can both pass it before either
                // commits. The users INSERT then races at users_pkey (or
                // users_username_key) BEFORE the user_agreement_codes INSERT has
                // a chance to fire — so the TASK-3502 ConcurrentSeedConflictException
                // catch above never runs on this path. Map the typed PostgresException
                // (users_pkey 23505 or users_username_key 23505) to 409 Conflict for
                // symmetry with the pre-flight check at L389 and the
                // ConcurrentSeedConflictException path above; ConstraintName
                // disambiguates the two races in the log line.
                await tx.RollbackAsync(ct);
                logger.LogWarning(
                    "Admin POST /api/admin/users lost a concurrent-create race on users for user_id='{UserId}' (constraint={ConstraintName}, SqlState 23505); returning 409 Conflict",
                    request.UserId, pgEx.ConstraintName);
                return Results.Conflict(new
                {
                    error = "User with this ID or username already exists due to a concurrent-create race; refresh and retry.",
                    userId = request.UserId,
                    hint = "retry — concurrent users-row create raced"
                });
            }
            catch
            {
                await tx.RollbackAsync(ct);
                throw;
            }

            // S35 / TASK-3506 — stamp ETag: "1" on the 201 response so the admin
            // UI's subsequent PUT can compose a coherent If-Match without a
            // round-trip through the new GET. S138 Step-5a: the value is the COMMITTED version,
            // not the schema default — step (2c) routes through the agreement writer, which owns
            // the users.agreement_code cache and bumps users.version with it, so a create commits
            // at 2. Hard-coding "1" here handed the caller a token the row no longer had.
            // Precedents: S25 AgreementConfigEndpoints L78/104/143 +
            // PositionOverrideEndpoints L64.
            context.Response.Headers.ETag = $"\"{createdUsersVersion}\"";
            // S112 / TASK-11201 — named record (UserCreatedResponse) replaces the anonymous shape;
            // BYTE-IDENTICAL wire JSON (same member names/order/nullability, camelCase Web default).
            return Results.Created($"/api/admin/users/{request.UserId}", new UserCreatedResponse(
                request.UserId,
                request.Username,
                request.DisplayName,
                email,
                request.PrimaryOrgId,
                request.AgreementCode,
                request.OkVersion,
                createdUsersVersion));
        }).RequireAuthorization("HROrAbove") // S91 TASK-9102: tree-page surface opened to LocalHR
        .Produces<UserCreatedResponse>(StatusCodes.Status201Created); // S112 / TASK-11201

        // 5. PUT /api/admin/users/{userId} — Update user
        //
        // S34 / TASK-3407 (ADR-023 D2 option (b)) — extends the S33 / TASK-3309
        // UserAgreementCodeChanged emission with full versioned-history routing
        // when agreement_code mutates. The DTO grows a required
        // EffectiveFrom: DateOnly (the same-day-only validator it once had is long gone —
        // S141 / TASK-14104; the handler's own dates are Copenhagen days since S142); on mutation the
        // handler routes through UserAgreementCodeRepository.SupersedeAndCreateAsync
        // (Case B same-day in-place vs Case C cross-day supersession against the
        // seeder-backfilled '0001-01-01' predecessor) and emits:
        //   • UserAgreementCodeChanged — ALWAYS when mutated (preserved S33
        //     narrow-signal precedent for Phase 4e replay-data trail).
        //   • UserAgreementCodeSuperseded — ADDITIONALLY on Case C (dual emission
        //     per S25 publish-supersession precedent).
        // The audit row's action discriminates Updated vs Superseded vs Created.
        // The users.agreement_code denormalized cache UPDATE rides the same
        // atomic tx per the UserAgreementCodeRepository canonical-write contract.
        // No-agreement_code-mutation path is UNCHANGED from S33 — just users
        // UPDATE + UserUpdated outbox in one tx.
        app.MapPut("/api/admin/users/{userId}", async (
            string userId,
            UpdateUserRequest request,
            UserRepository userRepo,
            OrgScopeValidator scopeValidator,
            OrganizationRepository orgRepo,
            IOutboxEnqueue outbox,
            DbConnectionFactory dbFactory,
            UserAgreementCodeRepository userAgreementCodeRepo,
            AgreementConfigRepository agreementConfigRepo,
            // S148 C-13 (ADR-040 D4) — the transfer's dated organisation write.
            UserOrganisationRepository userOrganisationRepo,
            // S138 / TASK-13803 — the HR diagnostic worklist writers (in-tx).
            HrBackdateWorklistRepository worklistRepo,
            // S150 P-4 (TASK-15004) — the quota use re-derived under an organisation or agreement-code change.
            StatsTid.Backend.Api.Services.QuotaUseDeriver quotaUseDeriver,
            ReportingLineRepository reportingLineRepo,
            UnitRepository unitRepo,
            ManagerVikarRepository vikarRepo,
            IAuditProjectionMapper<UserUpdated> auditMapper,
            IAuditProjectionMapper<UserAgreementCodeChanged> uacChangedMapper,
            IAuditProjectionMapper<UserAgreementCodeSuperseded> uacSupersededMapper,
            IAuditProjectionMapper<UserOrganisationTransferred> orgTransferredMapper,
            IAuditProjectionMapper<UserUnitChanged> userUnitMapper,
            IAuditProjectionMapper<UnitLeaderRemoved> leaderRemovedMapper,
            IAuditProjectionMapper<ReportingLineSuperseded> lineSupersededMapper,
            IAuditProjectionMapper<ManagerVikarEnded> vikarEndedMapper,
            AuditProjectionRepository auditRepo,
            ILoggerFactory loggerFactory,
            // S139 / TASK-13907, widened S140 / TASK-14009 — the server-"today" seam
            // (TimeProvider.System in production). S142 / TASK-14202: the instant stays UTC, the
            // DAY derived from it is the Europe/Copenhagen day. It serves EVERY business date this
            // handler decides, and there are TWO. S141 / TASK-14104 changed WHICH two: the future-dating
            // validator is gone (Increment 4 makes a future date legal), and in its place is owner
            // ruling OQ-6's "does a row starting after TODAY truncate this write?" test — the one
            // that separates a SCHEDULED change, which a carry-forward may rewrite, from ordinary
            // closed history, which it must not. The second is unchanged: the cross-Organisation
            // transfer fan-out's `today` (the date it closes reporting lines and vikar rows at).
            // Both now read ONE hoisted value. The handler's ONE real-clock value is the `now` audit
            // stamp at the top of the transaction — see the BY DESIGN note there for the exact scope
            // of that exemption and why nothing may derive a DATE from it. S147 / TASK-14703 adds a
            // third reader of the same value: the departed-self guard (is the actor, acting on their
            // own record, past their last day?). S148 C-13 adds a fourth: a transfer's date (an
            // omitted date means today, a later one is refused).
            TimeProvider timeProvider,
            HttpContext context,
            CancellationToken ct) =>
        // S78 R9 (R3) — bounded drift-retry wrapper. When this PUT is a cross-styrelse TRANSFER (it
        // changes primary_org_id) it acquires the reporting-tree advisory for BOTH the OLD + NEW roots
        // via the drift-guarded acquire BEFORE the users-row FOR UPDATE; if a concurrent transfer of the
        // same user drifts the OLD root under the advisory, the attempt rolls back (no side effects — the
        // drift check precedes the FOR UPDATE + the UPDATE) and retries on a fresh tx.
        await TreeRootDriftRetry.RunAsync(async () =>
        {
            var actor = context.GetActorContext();
            var logger = loggerFactory.CreateLogger("StatsTid.Backend.Api.Endpoints.AdminEndpoints.UsersPut");

            // Look up existing user
            var existingUser = await userRepo.GetByIdAsync(userId, ct);
            if (existingUser is null)
                return Results.NotFound(new { error = "User not found" });

            // S35 / TASK-3506 — admin-strict If-Match parse per ADR-019 D2 (4th
            // application after S25 agreement_configs / position_override_configs /
            // wage_type_mappings; closest sibling precedent at
            // EmployeeProfileEndpoints.cs:206-208). Rejects missing / malformed /
            // If-None-Match: * with 428. Parsed BEFORE the scope check is
            // intentional ordering — header validation has no side effects and
            // mirrors the EmployeeProfileEndpoints PUT shape; the FOR-UPDATE re-read
            // + version comparison happens INSIDE the tx below so the locked-row
            // snapshot is canonical (closes audit-trail race where pre-tx
            // existingUser becomes stale by commit time).
            if (!EtagHeaderHelper.TryParseIfMatch(
                    context.Request, out var expectedVersion, out var headerError))
                return Results.Json(new { error = headerError }, statusCode: 428);

            // Validate actor scope covers user's current org. S91 TASK-9102: tree-page surface opened
            // to LocalHR — HROrAbove policy → LocalHR floor. Org-scope containment unchanged.
            var (allowedCurrent, reasonCurrent) = await scopeValidator.ValidateOrgAccessAsync(actor, existingUser.PrimaryOrgId, StatsTidRoles.LocalHR, ct);
            if (!allowedCurrent)
                return Results.Json(new { error = "Access denied", reason = reasonCurrent }, statusCode: 403);

            // If org is changing, validate actor scope covers new org too (same LocalHR floor). A
            // transfer still requires the actor to cover BOTH the old AND the new org — an HR actor
            // cannot move a user into a styrelse it does not cover (containment preserved on transfer).
            if (request.PrimaryOrgId is not null && request.PrimaryOrgId != existingUser.PrimaryOrgId)
            {
                var (allowedNew, reasonNew) = await scopeValidator.ValidateOrgAccessAsync(actor, request.PrimaryOrgId, StatsTidRoles.LocalHR, ct);
                if (!allowedNew)
                    return Results.Json(new { error = "Access denied", reason = reasonNew }, statusCode: 403);

                // S95 / ADR-035 slice 4 — ORGANISATION-HOME GUARD (transfer). The new home must be an
                // ORGANISATION (employees live on Organisations, not MAOs). Reject a transfer to a
                // non-ORGANISATION primary_org_id (mirrors the create guard + the S93 grant-MAO-reject).
                var newHomeOrg = await orgRepo.GetByIdAsync(request.PrimaryOrgId, ct);
                if (newHomeOrg is null)
                    return Results.BadRequest(new { error = "Primary org not found." });
                if (!string.Equals(newHomeOrg.OrgType, "ORGANISATION", StringComparison.Ordinal))
                    return Results.BadRequest(new { error = "A user's primary org must be an Organisation (a MAO holds no employees)." });
            }

            // ONE clock read for the whole handler (S139 / TASK-13907's "compute once" rule). Four
            // consumers: the S147 departed-self guard right below, owner ruling OQ-6's test for whether
            // the row that truncated an agreement write is a SCHEDULED change or ordinary history, the
            // transfer's date and its future-date refusal (S148 C-13), and the cross-Organisation
            // transfer fan-out's four dated writes far below. Reading the provider twice would not be
            // the same instant.
            //
            // S147 / TASK-14703 (BC-P1) — HOISTED here from just above the transaction, unchanged, so the
            // guard below reads the same single value; the two older consumers still read it.
            //
            // S142 / TASK-14202 (census row 2) — the Copenhagen calendar day, not the UTC one. Both
            // consumers are BUSINESS dates and both were wrong for the hour or two each night when
            // the two calendars disagree: OQ-6 would call a change the Danish admin scheduled for
            // "tomorrow" a row starting after today when it is not (or the reverse), and the
            // transfer fan-out would STAMP its reporting-line and stand-in close dates a day before
            // the transfer that caused them. The `now` audit stamp below stays UTC BY DESIGN.
            var today = CopenhagenBusinessDate.Today(timeProvider);

            // S147 / TASK-14703 (QUAL-230 T5a; R-31, census B1) — a departed person cannot change their
            // own user record (agreement code, home Organisation, unit, active flag). This route checks
            // the ORGANISATION, not the employee, so the validator's departed-self clause never sees it;
            // the guard is inline, after both scope checks and before any write. It reuses the route's
            // active-only subject read (a DEACTIVATED self has already answered 404 above), so what it
            // refuses is the self still active but past their last day. The transfer arm's closure of the
            // stand-in rows of the user being moved, when that user is the actor's own stand-in, is the
            // P-10 consequence clause — classified out, no extra check.
            if (DepartedSubject.IsSelf(actor.ActorId, existingUser.UserId)
                && DepartedSubject.IsDeparted(existingUser, today))
                return DepartedSelfRefusal(logger, actor, "PUT /api/admin/users/{userId}");

            // S138 / TASK-13802 — the agreement-code branch is now entered whenever the request
            // CARRIES a code, and whether it actually MUTATED anything is decided by the WRITER
            // (its `IsNoOp`, computed inside the lock against the row COVERING the requested date).
            //
            // Why the change: the pre-S138 predicate compared the request against the LIVE cache
            // (`users.agreement_code` = the code as of today). For a today-dated write that is
            // right, but for a BACKDATE it is exactly wrong — "she was actually on HK from the
            // 10th, and back on AC since the 20th" carries a code equal to today's and would have
            // silently no-op'd, losing a real correction to history (refinement recon discovery 8).
            // The writer compares against the covering row instead, which is right in both cases.
            var agreementCodeSupplied = request.AgreementCode is not null;

            // ── S141 / TASK-14104 — THE FUTURE-DATE REFUSAL IS LIFTED HERE ──
            // What used to sit below the presence guard: `if (request.EffectiveFrom > today) return
            // 422`. It was one of the three ENDPOINT validators that refused a future date before
            // the request reached the writer (the others: the profile PUT, and the dedicated
            // agreement-code PUT further down this file). ADR-040 Increment 4 makes dating a change
            // ahead the feature, so it goes — and with it the reason it was ever needed: a
            // not-yet-effective row would have been read as "current" by the login token and the
            // live `users.*` caches, which wave 1 (TASK-14102) converted to as-of-today reads.
            //
            // The PRESENCE guard STAYS and is still gated on the agreement-code path: `EffectiveFrom`
            // is a non-nullable DateOnly, so a request that OMITS it binds the .NET default
            // 0001-01-01, which would route as a correction covering ALL recorded history
            // (0001-01-01 is also the backfill seeder's start). A missing date is a malformed
            // request, not a policy question — which is precisely why it outlives the refusal above
            // it. Gating on `agreementCodeSupplied` preserves the no-mutation path verbatim: when
            // the admin is only updating display_name or email, EffectiveFrom is irrelevant.
            //
            // "Today" is still needed further down (the transfer fan-out), still read off the
            // injected TimeProvider (S139 / TASK-13907) — but since S142 / TASK-14202 it is the
            // Europe/Copenhagen calendar day, not the UTC one. The frontend's own
            // `new Date().toISOString().slice(0,10)` UTC extraction (TASK-3409) is the browser half
            // of the same defect and is another task's scope; it does not gate the agreement-code
            // path, which no longer compares the client's date to `today` (that refusal was lifted in
            // S141 / TASK-14104). A TRANSFER does compare it: an organisation change dated after
            // today is refused inside the transaction (S148 C-13), because the access anchor
            // users.primary_org_id would otherwise disagree with the dated organisation until then.
            if (agreementCodeSupplied && request.EffectiveFrom == default)
                return Results.UnprocessableEntity(new { error = MissingEffectiveFromError });

            // The last refusals before the transaction. No code sent (left out or null): nothing to check.
            if (agreementCodeSupplied && string.IsNullOrWhiteSpace(request.AgreementCode))
                return Results.BadRequest(new { error = MissingAgreementCodeError });
            if (agreementCodeSupplied
                && await AgreementCodeInForceCheck.RefusalAsync(
                    agreementConfigRepo, request.AgreementCode!, request.EffectiveFrom, today, ct) is { } codeRefusal)
                return codeRefusal;

            // (`today` — the handler's ONE clock read — is read above the S147 departed-self guard.)

            // NOTE (S138, deliberately unchanged): this endpoint stays ACTIVE-ONLY. Its
            // `is_active` / `isDeactivating` choreography is the sanctioned deactivation path, and
            // widening the lock here would open a reactivation side-door. HR corrects a DEPARTED
            // employee's agreement code through the dedicated terminated-inclusive endpoint below
            // (`PUT /api/admin/users/{userId}/agreement-code`).

            // Atomic UPDATE + outbox-emit per ADR-018 D3 (S26 TASK-2605b):
            // inline users UPDATE and UserUpdated outbox enqueue ride a single
            // explicit transaction; commit at end of try, rollback on throw.
            //
            // S34 / TASK-3407 extends the tx with — when agreement_code mutated —
            // user_agreement_codes routing via SupersedeAndCreateAsync + audit row +
            // UserAgreementCodeChanged + (on Case C) UserAgreementCodeSuperseded all
            // in the SAME atomic tx (ADR-018 D3 atomic-outbox contract). The
            // users.agreement_code denormalized cache UPDATE is part of the same tx
            // per the canonical-write contract on UserAgreementCodeRepository.
            //
            // BY DESIGN: an AUDIT/maintenance TIMESTAMP stays on the real clock, and stays UTC
            // (S140 / TASK-14009; reaffirmed S142 / TASK-14202 — re-basing an instant on a local
            // calendar would corrupt outbox ordering and the audit chain).
            // `now` is bound as @now into `updated_at` on the users UPDATE and is used for NOTHING
            // else — it records when the row was actually written. It is NOT a business date and
            // nothing may derive one from it: this handler's business dates read `timeProvider`
            // through the one `today` above (among them the transfer's date and its future-date
            // refusal below, and the transfer fan-out's `today`; TASK-14009). PAT-028: instants
            // stay real, dates move to the seam.
            var now = DateTime.UtcNow;
            await using var conn = dbFactory.Create();
            await conn.OpenAsync(ct);
            // S78 R5 — EXPLICIT ReadCommitted (do not rely on the Npgsql driver default). REPEATABLE
            // READ would pin the snapshot BEFORE the advisory and silently defeat the tree lock (the
            // S74-7403 lesson): the post-acquire OLD-root re-derivation must see a transfer that
            // committed during the advisory wait, which only ReadCommitted provides.
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

            // S35 Step 7a cycle 1 absorption (Reviewer W2) — hoist the four
            // post-update field values out of the try block so the 200 response
            // body sources them from the FOR-UPDATE'd lockedUser snapshot
            // (assigned below inside the try) rather than the pre-tx existingUser
            // snapshot. Mirrors the EmployeeProfileEndpoints PUT precedent which
            // builds the response from canonical post-update state. The seed
            // values from existingUser are dead in any 200 path — every commit
            // overwrites them inside the try before the response builder runs;
            // they exist only so the compiler can prove definite assignment.
            // 412/409/throw all return early before the response builder.
            string newDisplayName = existingUser.DisplayName;
            string? newEmail = existingUser.Email;
            string newPrimaryOrgId = existingUser.PrimaryOrgId;
            string newAgreementCode = existingUser.AgreementCode;
            // S138 / TASK-13802 — the post-commit users token, hoisted for the same reason as the
            // four fields above. It can no longer be recomputed as `expectedVersion + 1` outside
            // the try: under the ONE-BUMP rule the bump may have been performed by the agreement
            // WRITER, and we take the value from its own observation (`UsersVersionAfter`).
            long newUserVersion = expectedVersion + 1;

            try
            {
                // S148 PIL — the pay-inputs lock exclusive, the FIRST statement, when the request
                // carries an organisation or an agreement code (both pay inputs). Decided from the
                // request alone, the one presence-based decision (refinement B-6): it must be made
                // before the locked read, so a stale snapshot cannot skip it; every edit-drawer save
                // carries both fields and so takes it (B-7). Nothing is held before it on this or any
                // other connection (the reads above have finished). Lock order: pay inputs → employee-
                // → reporting-org- → unit-org- → the users row → the agreement-code and organisation
                // rows → the re-derived quota rows and balances → the worklist rows. A tree-root drift
                // retry rolls this transaction back and runs the whole handler again, so it takes these
                // locks first again.
                //
                // S150 R26 (Block C) — the edited employee's employee- lock directly after it, under the
                // same condition: an organisation or agreement-code change re-derives the employee's quota
                // use below, which the lock serialises against a Skema save of theirs. Before every other
                // lock, so it never follows a row lock.
                if (request.PrimaryOrgId is not null || request.AgreementCode is not null)
                {
                    await PayInputsLock.AcquireExclusiveAsync(conn, tx, ct);
                    await StatsTid.Backend.Api.Services.EmployeeConsumptionLock.AcquireManyAsync(conn, tx, new[] { userId }, ct);
                }

                // S78 R3/R9 — CROSS-STYRELSE TRANSFER serialization. When this PUT moves primary_org_id
                // to a different org, acquire the reporting-tree advisory for BOTH the OLD (current) and
                // NEW (target) tree roots — id-ordered, deadlock-safe — BEFORE the users-row FOR UPDATE
                // below (advisory → rows order, matching the assign/remove paths so transfer-vs-assign
                // cannot invert). AcquireTreeLocksForTransferAsync re-derives the OLD root under the held
                // locks and throws TreeRootDriftException (→ the drift-retry wrapper rolls back + retries)
                // if a concurrent transfer of THIS user committed in the unlocked-read → advisory window.
                // This closes the S74-7403 stale-key residual from the TRANSFER side: an assign/remove in
                // either tree now blocks against the move. We use request.PrimaryOrgId vs the pre-tx
                // existingUser snapshot only to DECIDE whether to lock; the locked-row FOR UPDATE +
                // If-Match check below remains the authoritative version gate. A stale snapshot (the
                // locked row's organisation differs from it) means neither these locks nor the scope
                // checks above cover the request; the organisation-drift guard after the If-Match
                // check refuses that case with 409.
                if (request.PrimaryOrgId is not null &&
                    !string.Equals(request.PrimaryOrgId, existingUser.PrimaryOrgId, StringComparison.Ordinal))
                {
                    await reportingLineRepo.AcquireTreeLocksForTransferAsync(conn, tx, userId, request.PrimaryOrgId, ct);

                    // S104 / ADR-038 D8 — the TOTAL lock order is all `reporting-org-` advisories (above,
                    // id-sorted) → all `unit-org-` advisories (here, id-sorted) → the users-row FOR UPDATE
                    // (below). The transfer takes BOTH the OLD + NEW Organisations' `unit-org-` advisories
                    // so it serializes with structural unit-moves / leader-designations / same-Org member
                    // moves in EITHER Organisation (the moved user is leaving the OLD unit tree + may land
                    // in the NEW one). Distinct + id-sorted (deadlock-safe across concurrent transfers).
                    foreach (var unitOrg in new[] { existingUser.PrimaryOrgId, request.PrimaryOrgId }
                                 .Distinct(StringComparer.Ordinal)
                                 .OrderBy(o => o, StringComparer.Ordinal))
                    {
                        await UnitRepository.AcquireUnitOrgLockAsync(conn, tx, unitOrg, ct);
                    }
                }

                // S35 / TASK-3506 — in-tx FOR-UPDATE re-read of the users row.
                // Atomic row + version snapshot under a row-level lock prevents the
                // audit-trail race where the pre-tx existingUser snapshot at the top
                // of the handler is stale by commit time. Mirrors the
                // EmployeeProfileEndpoints PUT pattern: lockedUser is canonical for
                // (a) the If-Match precondition check below, (b) null-fallback
                // resolution on the UPDATE statement, and (c) the users_audit row's
                // previous_data JSONB. Closes item #4 stale-snapshot pattern noted
                // in S34 deferred — pre-S34 inherited outer-users-UPDATE used
                // pre-tx existingUser for null-coalescing fallbacks, which could
                // pick up stale data under concurrent admin edits.
                //
                // Lock order (S78): pay inputs and employee- (above, S148 and S150, when the request
                // carries an organisation or a code) → tree advisory (above, on transfer) → users (this
                // read) → user_organisations (the timeline lock below, on a transfer; S148 C-13)
                // → user_agreement_codes (the agreementPredecessor read below, on
                // the mutation branch). users is the foreign-key parent in conventional
                // admin write flows; locking the parent first avoids deadlocks against the
                // UserAgreementCodeBackfillSeeder (UserAgreementCodeBackfillSeeder.cs:107-117)
                // which reads users plain (no lock) before INSERTing into
                // user_agreement_codes. The seeder cannot deadlock against this
                // handler because it never holds a users row lock.
                var lockedHit = await userRepo.GetByIdWithVersionAsync(conn, tx, userId, ct);
                if (lockedHit is null)
                    throw new OptimisticConcurrencyException(
                        $"User '{userId}' no longer exists (concurrent soft-delete?)",
                        expectedVersion: expectedVersion,
                        actualVersion: null);
                var (lockedUser, lockedVersion) = lockedHit.Value;

                if (lockedVersion != expectedVersion)
                    throw new OptimisticConcurrencyException(
                        $"User '{userId}' version is {lockedVersion}, but If-Match: \"{expectedVersion}\"; refresh and retry.",
                        expectedVersion: expectedVersion,
                        actualVersion: lockedVersion);

                // Organisation drift (S148 TASK-14820 Step 5a R1; SEC-062).
                // The scope checks above and the transfer advisories were decided on the pre-transaction
                // read, so a locked row in another organisation means neither covers this request: a
                // transfer back, a rename or an agreement-code change of a person the actor was never
                // checked for. Refused whatever the request carries. A concurrency precondition like the
                // 412 above, so it comes before every refusal below, the self-transfer 403 included.
                if (!string.Equals(lockedUser.PrimaryOrgId, existingUser.PrimaryOrgId, StringComparison.Ordinal))
                {
                    await tx.RollbackAsync(ct);
                    logger.LogWarning(
                        "Conflict ({Clause}): Actor={ActorId} Role={ActorRole} Route={Route} CorrelationId={CorrelationId}",
                        OrgScopeValidator.OrganisationDriftClauseName, actor.ActorId, actor.ActorRole, "PUT /api/admin/users/{userId}", actor.CorrelationId);
                    return Results.Conflict(new
                    {
                        error = OrgScopeValidator.OrganisationDriftReason,
                    });
                }

                // ═══ S104 / ADR-038 D8 — CROSS-ORGANISATION TRANSFER pre-checks (canonical, post-lock) ═══
                // A transfer is a unit-change that crosses Organisations and, since S148 C-13, a dated
                // change of the employee's organisation history. Decided against the FOR-UPDATE'd
                // lockedUser (the version-matched canonical home), never on the request merely CARRYING
                // an organisation (B-6): the edit drawer sends the unchanged organisation, the agreement
                // code and one date on every save, so with the organisation unchanged nothing below runs
                // — no date rule, no self refusal, no organisation row. The unit-org advisories for both
                // the OLD + NEW Organisations are already held (acquired above, after the reporting-org pair).
                var isTransfer = request.PrimaryOrgId is not null &&
                    !string.Equals(request.PrimaryOrgId, lockedUser.PrimaryOrgId, StringComparison.Ordinal);
                var currentUnitId = await unitRepo.GetUserUnitIdInTxAsync(conn, tx, userId, ct);
                var newUnitId = currentUnitId; // non-transfer PUT: unit_id is untouched (no-op write).

                // S148 C-13 — the transfer's date: the request's one EffectiveFrom, the same member the
                // agreement branch uses (one request, one date). Omitted, it binds default(DateOnly) and
                // means today; an explicit 0001-01-01 reads the same. Only a transfer reads it.
                var transferDate = request.EffectiveFrom == default ? today : request.EffectiveFrom;
                UserOrganisationRow? liveOrganisation = null; // the locked open organisation row (a transfer only)
                if (isTransfer)
                {
                    // ── S148 C-13 — the transfer's refusals, in this order: authorization before
                    // validation, so a self-transfer is refused whatever its date. Each is decided here,
                    // before any write, and rolls the transaction back. Both 400s share one body shape.
                    static IResult TransferDateRefusal(Validators.FieldValidationError error) => Results.BadRequest(new
                    {
                        error = "Transfer date validation failed",
                        fields = new[]
                        {
                            new
                            {
                                field = error.Field,
                                code = error.Code,
                                nearestValid = error.NearestValid?.Select(d => d.ToString("O")).ToArray(),
                            },
                        },
                    });

                    // (1) Nobody transfers themselves (A-18; RES-003): the organisation decides whose
                    // local profile (weekly norm, flex cap) applies to the person's own pay, and nobody
                    // signs off their own pay input (the S147 four-eyes ruling). Every role, GlobalAdmin
                    // included. The one shared self predicate; the body's reason is date-free (ADR-040 D7)
                    // and the WARNING names the clause. A departed self has already been refused above.
                    if (ApprovalSelfGuard.IsSelf(actor, userId))
                    {
                        await tx.RollbackAsync(ct);
                        logger.LogWarning(
                            "Access denied ({Clause}): Actor={ActorId} Role={ActorRole} Route={Route} CorrelationId={CorrelationId}",
                            "self-transfer", actor.ActorId, actor.ActorRole, "PUT /api/admin/users/{userId}", actor.CorrelationId);
                        return Results.Json(new
                        {
                            error = "Access denied",
                            reason = "Own organisation cannot be changed; a second administrator must perform this change",
                        }, statusCode: 403);
                    }

                    // (2) Not in the future (nearestValid = today): until that day the access anchor
                    // users.primary_org_id, written now, would disagree with the dated organisation.
                    var futureDateError = Validators.ProfileAlignmentValidator.ValidateEffectiveFromTemporality(transferDate, today);
                    if (futureDateError is not null)
                    {
                        await tx.RollbackAsync(ct);
                        return TransferDateRefusal(futureDateError);
                    }

                    // (3) Not before the start of the open organisation row (nearestValid = that start).
                    // The timeline is locked here, after the users row and before any write (open row
                    // first, then history): this handler and the dedicated agreement-code route both take
                    // the users row FOR UPDATE before any dated row, so they never interleave on them.
                    // The seeder and the user create give every active user an open row; none is a
                    // record defect, refused loudly rather than papered over with an invented history.
                    var organisationTimeline = await userOrganisationRepo.LockTimelineAsync(conn, tx, userId, ct);
                    liveOrganisation = organisationTimeline.FirstOrDefault(r => r.EffectiveTo is null)
                        ?? throw new InvalidOperationException(
                            $"User '{userId}' has no open user_organisations row; the transfer cannot date the change.");
                    if (transferDate < liveOrganisation.EffectiveFrom)
                    {
                        // shortcut(QUAL-BF-008): a transfer cannot be dated before the start of the employee's current organisation row, so a wrongly dated earlier transfer cannot be corrected in the product; upgrade when organisation history gets a correction path (NR-12, A-16)
                        await tx.RollbackAsync(ct);
                        return TransferDateRefusal(new Validators.FieldValidationError(
                            Field: "EffectiveFrom",
                            Code: "BEFORE_CURRENT_ORGANISATION",
                            NearestValid: new[] { liveOrganisation.EffectiveFrom }));
                    }

                    // (c) the manager-side fan-out — BLOCK (422) the transfer of a user who still
                    // MANAGES active reports (owner-decided: re-assign the reports first rather than
                    // silently orphan them cross-Organisation).
                    var activeReports = await reportingLineRepo.GetDirectReportsAsync(conn, tx, userId, ct);
                    if (activeReports.Count > 0)
                    {
                        await tx.RollbackAsync(ct);
                        return Results.UnprocessableEntity(new
                        {
                            error = "Cannot transfer a user who still manages active reports; re-assign their reports first.",
                            activeReportCount = activeReports.Count,
                        });
                    }

                    // The new home unit (null = home directly at the new Organisation). A non-null unit
                    // MUST be ACTIVE + belong to the NEW Organisation (request.PrimaryOrgId). The old
                    // unit_id (in the OLD Organisation) is ALWAYS reset on a transfer.
                    if (request.UnitId is Guid targetUnitId)
                    {
                        var targetUnit = await unitRepo.GetActiveUnitInTxAsync(conn, tx, targetUnitId, ct);
                        if (targetUnit is null)
                        {
                            await tx.RollbackAsync(ct);
                            return Results.UnprocessableEntity(new { error = "The target unit does not exist or is deleted." });
                        }
                        if (!string.Equals(targetUnit.OrganisationId, request.PrimaryOrgId, StringComparison.Ordinal))
                        {
                            await tx.RollbackAsync(ct);
                            return Results.UnprocessableEntity(new { error = "The target unit must belong to the new Organisation." });
                        }
                    }
                    newUnitId = request.UnitId;
                }

                // ═══ S138 / TASK-13802 — the agreement-code write, hoisted AHEAD of the users
                // UPDATE (it used to run after it) ═══
                //
                // Why the move: the writer (TASK-13801) now owns BOTH the `users.agreement_code`
                // cache and the `users.version` bump, because the cache means "the code as of
                // TODAY" and only the writer knows which row covers today after a split. Running
                // it BEFORE the endpoint's own `UPDATE users` is what lets us keep the ONE-BUMP
                // rule (see below) — we must know whether the writer wrote before we decide
                // whether the endpoint's UPDATE should bump. The EMISSIONS (the audit row, the
                // Changed / Superseded events) stay in their original position further down, so
                // the outbox order UserUpdated → UserAgreementCodeChanged is preserved.
                //
                // S34 / TASK-3407 — predecessor snapshot read in-tx (only when a code is
                // supplied), FOR UPDATE so the row lock is held from snapshot through to the
                // writer's own timeline lock (re-entrant within the same tx). It supplies the
                // defence-in-depth `expectedVersion` below; every "before"-shaped FACT now comes
                // from the writer's own COVERING pre-image instead (S138 recon discovery 8).
                AgreementPredecessorSnapshot? agreementPredecessor = null;
                SaveUserAgreementCodeResult? agreementResult = null;
                if (agreementCodeSupplied)
                {
                    await using (var preCmd = new NpgsqlCommand(
                        """
                        SELECT assignment_id, agreement_code, effective_from, version
                        FROM user_agreement_codes
                        WHERE user_id = @userId AND effective_to IS NULL
                        FOR UPDATE
                        """, conn, tx))
                    {
                        preCmd.Parameters.AddWithValue("userId", userId);
                        await using var preReader = await preCmd.ExecuteReaderAsync(ct);
                        if (await preReader.ReadAsync(ct))
                        {
                            agreementPredecessor = new AgreementPredecessorSnapshot(
                                AssignmentId: preReader.GetGuid(0),
                                AgreementCode: preReader.GetString(1),
                                EffectiveFrom: preReader.GetFieldValue<DateOnly>(2),
                                Version: preReader.GetInt64(3));
                        }
                        // If null: no live row exists — the backfill seeder didn't run for this
                        // user, or the user predates S34. The writer routes case A and INSERTs a
                        // fresh row since expectedVersion is then null. The safety net keeps the
                        // PUT resilient against stragglers; admin POST always seeds the row.
                    }

                    // S138 / TASK-13802 — the generalized dated write. `expectedVersion` keeps its
                    // pre-S138 defence-in-depth meaning (the open AGREEMENT ROW's version, observed
                    // under the FOR UPDATE above — NOT the client token, which is `users.version`
                    // and was validated against `lockedVersion` further up). The employment-start
                    // floor rides along so a correction cannot predate the hire (date-free refusal).
                    agreementResult = await userAgreementCodeRepo.SupersedeAndCreateAsync(
                        conn, tx,
                        new UserAgreementCodeSupersedeRequest(
                            UserId: userId,
                            AgreementCode: request.AgreementCode!,
                            EffectiveFrom: request.EffectiveFrom,
                            EmploymentStartDate: lockedUser.EmploymentStartDate),
                        expectedVersion: agreementPredecessor?.Version,
                        ct);
                }

                // S138 — "did the agreement code actually change?" is the WRITER's verdict, never a
                // comparison against the live cache. `IsNoOp` means the request equalled the row
                // COVERING the requested date, so nothing at all was written (no row, no version
                // bump, no cache write) — and the endpoint skips the audit row, both events and the
                // worklist. Conversely a BACKDATED code equal to today's code is NOT a no-op: it
                // changes history, so it writes.
                var agreementCodeMutated = agreementResult is { IsNoOp: false };

                // S148 P-26 — nobody changes their own agreement code (A-18, NR-16; RES-003): a second
                // administrator does. Decided on the writer's verdict under the lock, never on the
                // request carrying a code, so the edit drawer re-sending one's own unchanged code
                // with an e-mail fix still answers 200. Every role, GlobalAdmin included. The
                // departed-self refusal has already answered above; the organisation's own self
                // refusal (the self-transfer 403) sits earlier in this transaction. Roll back
                // (undoing the agreement write) and answer 403 before the users UPDATE.
                if (agreementCodeMutated && ApprovalSelfGuard.IsSelf(actor, userId))
                {
                    await tx.RollbackAsync(ct);
                    return SelfChangeRefusal(logger, actor, "PUT /api/admin/users/{userId}");
                }

                // S35 / TASK-3506 — null-fallbacks resolve against the locked row (lockedUser),
                // NOT the stale pre-tx existingUser — closes audit-trail drift item #4 from S34
                // deferred. The four newX values (declared outside the try block per Step 7a
                // cycle 1 Reviewer W2 absorption) are assigned here so the response builder can
                // source them from the locked-row snapshot.
                //
                // ═══ S138 / TASK-13802 — THE ONE-BUMP RULE ═══
                // `users.version` is the client's single concurrency token for this aggregate, and
                // it must move EXACTLY ONCE per request — no more (a double bump would 412 the
                // caller's own next edit and mint a token nobody was handed) and no less. Two
                // parties can now write the users row in one transaction, so exactly one of them
                // owns the bump:
                //   • the request carries an agreement-code change the WRITER actually wrote
                //     ⇒ the REPOSITORY owns the bump (it refreshes `users.agreement_code` from the
                //       row covering today and bumps atomically with the agreement row), and the
                //       endpoint's `UPDATE users` below omits `version = version + 1`;
                //   • otherwise (no code supplied, or the writer no-op'd)
                //     ⇒ the endpoint's `UPDATE users` performs the single bump, exactly as before.
                // Either way the post-commit token is `lockedVersion + 1`, which is what the ETag,
                // the `users_audit.version_after` column and the response body all carry. When the
                // writer ran, we source it from `UsersVersionAfter` (its own observation) rather
                // than recomputing it — one authority per fact.
                //
                // The endpoint's UPDATE also DROPS `agreement_code` from its SET list entirely:
                // the cache means "the code as of TODAY" and only the writer knows which row
                // covers today after a split, so writing the REQUEST value here would corrupt the
                // cache on every historical correction.
                var newVersion = agreementResult?.UsersVersionAfter ?? (lockedVersion + 1);
                newUserVersion = newVersion;
                newDisplayName = request.DisplayName ?? lockedUser.DisplayName;
                // Missing or null: unchanged. Empty or only spaces: cleared, stored as null.
                newEmail = request.Email is null ? lockedUser.Email : NormaliseEmail(request.Email);
                newPrimaryOrgId = request.PrimaryOrgId ?? lockedUser.PrimaryOrgId;
                newAgreementCode = agreementResult?.NewAgreementCodeCache ?? lockedUser.AgreementCode;

                // S52 / ADR-027 deferred — detect user deactivation (was active,
                // request explicitly sets is_active = false). lockedUser.IsActive is
                // always true here (the FOR-UPDATE read above filtered is_active = TRUE).
                var newIsActive = request.IsActive ?? lockedUser.IsActive;
                var isDeactivating = lockedUser.IsActive && !newIsActive;

                // Two LITERAL statements, each passed straight to its own constructor (never a
                // variable, never a concatenation — CA2100 discipline): identical apart from the
                // `version = version + 1` clause the one-bump rule selects.
                await using var cmd = agreementCodeMutated
                    ? new NpgsqlCommand(
                        """
                        UPDATE users
                        SET display_name = @displayName,
                            email = @email,
                            primary_org_id = @primaryOrgId,
                            unit_id = @unitId,
                            is_active = @isActive,
                            updated_at = @now
                        WHERE user_id = @userId AND is_active = TRUE
                        """, conn, tx)
                    : new NpgsqlCommand(
                        """
                        UPDATE users
                        SET display_name = @displayName,
                            email = @email,
                            primary_org_id = @primaryOrgId,
                            unit_id = @unitId,
                            is_active = @isActive,
                            version = version + 1,
                            updated_at = @now
                        WHERE user_id = @userId AND is_active = TRUE
                        """, conn, tx);
                cmd.Parameters.AddWithValue("displayName", newDisplayName);
                cmd.Parameters.AddWithValue("email", (object?)newEmail ?? DBNull.Value);
                cmd.Parameters.AddWithValue("primaryOrgId", newPrimaryOrgId);
                // S104 / ADR-038 D8 — on a TRANSFER newUnitId = request.UnitId (the old-Organisation
                // unit_id is reset); on a non-transfer PUT newUnitId = currentUnitId (an untouched no-op).
                cmd.Parameters.AddWithValue("unitId", (object?)newUnitId ?? DBNull.Value);
                cmd.Parameters.AddWithValue("isActive", newIsActive);
                cmd.Parameters.AddWithValue("now", now);
                cmd.Parameters.AddWithValue("userId", userId);
                await cmd.ExecuteNonQueryAsync(ct);

                // S35 / TASK-3506 — users_audit UPDATED row in-tx (ADR-018 D3
                // atomic-outbox + ADR-019 D8 version-transition columns). Mirrors
                // the employee_profile_audit shape at EmployeeProfileEndpoints.cs
                // L347-371 + the user_agreement_codes_audit shape at L858-884 below.
                // previous_data JSONB = locked row state (pre-UPDATE);
                // new_data JSONB = post-UPDATE state; version_before = lockedVersion
                // = predecessor; version_after = newVersion = lockedVersion + 1.
                // password_hash deliberately EXCLUDED — audit JSONB must never
                // carry credentials.
                var previousUserData = JsonSerializer.Serialize(new
                {
                    displayName = lockedUser.DisplayName,
                    email = lockedUser.Email,
                    primaryOrgId = lockedUser.PrimaryOrgId,
                    agreementCode = lockedUser.AgreementCode,
                });
                var newUserData = JsonSerializer.Serialize(new
                {
                    displayName = newDisplayName,
                    email = newEmail,
                    primaryOrgId = newPrimaryOrgId,
                    agreementCode = newAgreementCode,
                });
                await using (var userAuditCmd = new NpgsqlCommand(
                    """
                    INSERT INTO users_audit (
                        user_id, action,
                        previous_data, new_data,
                        version_before, version_after,
                        actor_id, actor_role)
                    VALUES (
                        @userId, 'UPDATED',
                        @previousData::jsonb, @newData::jsonb,
                        @versionBefore, @versionAfter,
                        @actorId, @actorRole)
                    """, conn, tx))
                {
                    userAuditCmd.Parameters.AddWithValue("userId", userId);
                    userAuditCmd.Parameters.AddWithValue("previousData", previousUserData);
                    userAuditCmd.Parameters.AddWithValue("newData", newUserData);
                    userAuditCmd.Parameters.AddWithValue("versionBefore", lockedVersion);
                    userAuditCmd.Parameters.AddWithValue("versionAfter", newVersion);
                    userAuditCmd.Parameters.AddWithValue("actorId", actor.ActorId ?? "unknown");
                    userAuditCmd.Parameters.AddWithValue("actorRole", actor.ActorRole ?? "unknown");
                    await userAuditCmd.ExecuteNonQueryAsync(ct);
                }

                // Emit domain event in-tx (BEFORE CommitAsync) so the users row
                // and the outbox row commit atomically per ADR-018 D3. UserUpdated
                // fires on EVERY PUT regardless of agreement_code mutation
                // (preserved S31 / S33 contract).
                var @event = new UserUpdated
                {
                    UserId = userId,
                    DisplayName = newDisplayName,
                    Email = newEmail,
                    PrimaryOrgId = newPrimaryOrgId,
                    AgreementCode = newAgreementCode,
                    ActorId = actor.ActorId,
                    ActorRole = actor.ActorRole,
                    CorrelationId = actor.CorrelationId
                };
                // S44 TASK-4413: UserUpdated enqueue converted to capture outbox_id +
                // audit_projection insert (ADR-026 D2 sync-in-tx). UserAgreementCodeChanged +
                // UserAgreementCodeSuperseded enqueues below converted in S44b TASK-4413b.
                // ResolvedTargetOrgId fallback to newPrimaryOrgId — PUT may carry null
                // PrimaryOrgId (no change requested); mapper requires SOME non-null value.
                var userUpdatedOutboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"user-{userId}", @event, ct);
                var userUpdatedAuditCtx = new AuditProjectionContext(
                    ActorId: actor.ActorId,
                    ActorPrimaryOrgId: actor.OrgId,
                    CorrelationId: actor.CorrelationId,
                    OccurredAt: new DateTimeOffset(@event.OccurredAt),
                    ResolvedTargetOrgId: newPrimaryOrgId);
                var userUpdatedAuditRow = auditMapper.Map(@event, userUpdatedAuditCtx);
                await auditRepo.InsertAsync(conn, tx, @event.EventId, userUpdatedOutboxId, @event.EventType, userUpdatedAuditRow, userUpdatedAuditCtx, ct);

                // ── S150 P-4 (R14, R26) — this request's own changes, in hand, for the re-derivations below ──
                // An organisation or agreement-code change moves the norm the employee's bookings are counted
                // against (ADR-032 D1, ADR-043 D2), so each change re-derives the quota use over the days it
                // reaches (TASK-15004). The dated resolver reads committed history on its own connection and
                // cannot see this transaction's rows, so each day's committed record gets this request's values:
                // the new organisation from the transfer date on (and as the fallback organisation, R26), the
                // new code on the days its rows now cover (filled in once the write and any carry-forward ran).
                var agreementReach = new List<(DateOnly From, DateOnly? To)>();
                bool InAgreementReach(DateOnly day) =>
                    agreementReach.Any(r => day >= r.From && (r.To is null || day < r.To));
                SharedKernel.Models.EmploymentProfile InHand(SharedKernel.Models.EmploymentProfile dated, DateOnly day) =>
                    dated with
                    {
                        AgreementCode = InAgreementReach(day) ? request.AgreementCode! : dated.AgreementCode,
                        OrgId = isTransfer && day >= transferDate ? newPrimaryOrgId : dated.OrgId,
                    };
                var rederiveAuditCtx = new AuditProjectionContext(
                    ActorId: actor.ActorId,
                    ActorPrimaryOrgId: actor.OrgId,
                    CorrelationId: actor.CorrelationId,
                    OccurredAt: DateTimeOffset.UtcNow,
                    ResolvedTargetOrgId: newPrimaryOrgId);

                // S34 / TASK-3407 (ADR-023 D2 option (b)) — agreement_code routing.
                // Extends the S33 / TASK-3309 narrow-signal UserAgreementCodeChanged
                // emission with full versioned-history routing through
                // SupersedeAndCreateAsync. The repo's ADR-020 D2 3-case routing
                // selects:
                //   • Case B (Updated)    — live row's effective_from == the write's own date;
                //                           UPDATE-in-place with version bump.
                //   • Case C (Superseded) — live row's effective_from < the write's date (e.g.
                //                           seeder-backfilled '0001-01-01' or earlier
                //                           admin edit); close predecessor + INSERT
                //                           new live row at predecessor.Version + 1.
                //   • Case A (Created)    — no live row exists (pre-S34 straggler);
                //                           INSERT fresh row at v=1.
                // Audit row action mirrors the outcome (UPDATED / SUPERSEDED /
                // CREATED). UserAgreementCodeChanged emits ALWAYS when mutated
                // (preserved S33 contract); UserAgreementCodeSuperseded emits
                // ADDITIONALLY on Case C (dual emission per S25 publish-supersession
                // precedent — Phase 4e replay consumers see the "agreement code
                // changed" signal AND the cross-day supersession lifecycle event).
                if (agreementCodeMutated)
                {
                    // S138 / TASK-13802 — the write itself already happened above (hoisted so the
                    // one-bump rule can see its verdict); what remains here is the NARRATION, in
                    // its original position so the outbox order UserUpdated → UserAgreementCodeChanged
                    // is byte-for-byte preserved.
                    var agreementWrite = agreementResult!;

                    // S138 — every "before"-shaped fact comes from the writer's COVERING pre-image
                    // (the row that actually covered the requested date), not from the open row.
                    var agreementCovering = agreementWrite.Covering;

                    // Audit row — action + version-transition columns discriminated by the ROUTED
                    // case, still inside the 4-valued action CHECK (no enum widening):
                    //   B' in-place edit                   → UPDATED
                    //   C' split (open OR history covering)→ SUPERSEDED
                    //   nothing closed (A / E / G / T)     → CREATED
                    // version_before / version_after stay the agreement ROW's own version — the
                    // existing contract of this audit table (the CLIENT token is `users.version`,
                    // narrated by the users_audit row instead). NULL before when no row covered.
                    var auditAction = agreementWrite.Kind switch
                    {
                        TemporalWriteKind.Updated => "UPDATED",
                        TemporalWriteKind.Superseded or TemporalWriteKind.Inserted => "SUPERSEDED",
                        _ => "CREATED",
                    };
                    var auditVersionBefore = agreementCovering?.Version;
                    var previousData = agreementCovering is null
                        ? null
                        : JsonSerializer.Serialize(new
                        {
                            userId,
                            agreementCode = agreementCovering.AgreementCode,
                            effectiveFrom = agreementCovering.EffectiveFrom.ToString("yyyy-MM-dd"),
                            effectiveTo = agreementCovering.EffectiveTo?.ToString("yyyy-MM-dd"),
                        });
                    var newData = JsonSerializer.Serialize(new
                    {
                        userId,
                        agreementCode = request.AgreementCode,
                        effectiveFrom = request.EffectiveFrom.ToString("yyyy-MM-dd"),
                        effectiveTo = agreementWrite.NewEffectiveTo?.ToString("yyyy-MM-dd"),
                        // S141 / TASK-14104 — names this row as the write HR asked for, so the OQ-6
                        // carry-forward row that may follow it in the same transaction is
                        // distinguishable. See AgreementAuditSource.
                        source = AgreementAuditSource.AdminEdit,
                    });
                    await using (var agreementAuditCmd = new NpgsqlCommand(
                        """
                        INSERT INTO user_agreement_codes_audit (
                            assignment_id, user_id, action,
                            previous_data, new_data,
                            version_before, version_after,
                            actor_id, actor_role)
                        VALUES (
                            @assignmentId, @userId, @action,
                            @previousData::jsonb, @newData::jsonb,
                            @versionBefore, @versionAfter,
                            @actorId, @actorRole)
                        """, conn, tx))
                    {
                        agreementAuditCmd.Parameters.AddWithValue("assignmentId", agreementWrite.AssignmentId);
                        agreementAuditCmd.Parameters.AddWithValue("userId", userId);
                        agreementAuditCmd.Parameters.AddWithValue("action", auditAction);
                        agreementAuditCmd.Parameters.AddWithValue("previousData",
                            previousData is null ? (object)DBNull.Value : previousData);
                        agreementAuditCmd.Parameters.AddWithValue("newData", newData);
                        agreementAuditCmd.Parameters.AddWithValue("versionBefore",
                            auditVersionBefore is null ? (object)DBNull.Value : auditVersionBefore.Value);
                        agreementAuditCmd.Parameters.AddWithValue("versionAfter", agreementWrite.Version);
                        agreementAuditCmd.Parameters.AddWithValue("actorId", actor.ActorId ?? "unknown");
                        agreementAuditCmd.Parameters.AddWithValue("actorRole", actor.ActorRole ?? "unknown");
                        await agreementAuditCmd.ExecuteNonQueryAsync(ct);
                    }

                    // S33 / TASK-3309 (preserved) — UserAgreementCodeChanged narrow
                    // signal emits ALWAYS when agreement_code mutated, regardless of
                    // outcome (Case A / B / C). Phase 4e replay-data trail consumers
                    // pattern-match on this event type without parsing every
                    // UserUpdated event's old-vs-new diff.
                    //
                    // S34 Step 7a cycle 2 absorption (Codex BLOCKER-1) — OldAgreementCode
                    // is sourced from the FOR-UPDATE'd predecessor row (canonical "before"
                    // value), not from the pre-tx existingUser snapshot. Mirrors the
                    // identical fix on the audit `previous_data` JSONB above + the
                    // UserAgreementCodeSuperseded event payload below — all three sites
                    // now flow off the same locked row state.
                    // S138 / TASK-13802 — OldAgreementCode is the COVERING row's code (what the
                    // requested date actually said before this write), falling back to the locked
                    // users row only when nothing covered the date at all (a gap / first-ever row).
                    var agreementChangedEvent = new UserAgreementCodeChanged
                    {
                        UserId = userId,
                        OldAgreementCode = agreementCovering?.AgreementCode ?? lockedUser.AgreementCode,
                        NewAgreementCode = request.AgreementCode!,
                        EffectiveFrom = request.EffectiveFrom,
                        ActorId = actor.ActorId,
                        ActorRole = actor.ActorRole,
                        CorrelationId = actor.CorrelationId
                    };
                    // S44b TASK-4413b: UserAgreementCodeChanged cutover to
                    // EnqueueAndReturnIdAsync + audit_projection insert (ADR-026 D2
                    // sync-in-tx). TENANT_TARGETED — ResolvedTargetOrgId from
                    // newPrimaryOrgId (the user's effective PrimaryOrgId after this PUT).
                    var uacChangedOutboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"user-{userId}", agreementChangedEvent, ct);
                    var uacChangedCtx = new AuditProjectionContext(
                        ActorId: actor.ActorId,
                        ActorPrimaryOrgId: actor.OrgId,
                        CorrelationId: actor.CorrelationId,
                        OccurredAt: new DateTimeOffset(agreementChangedEvent.OccurredAt),
                        ResolvedTargetOrgId: newPrimaryOrgId);
                    var uacChangedRow = uacChangedMapper.Map(agreementChangedEvent, uacChangedCtx);
                    await auditRepo.InsertAsync(conn, tx, agreementChangedEvent.EventId, uacChangedOutboxId, agreementChangedEvent.EventType, uacChangedRow, uacChangedCtx, ct);

                    // S34 / TASK-3407 (NEW) — UserAgreementCodeSuperseded emits
                    // ADDITIONALLY on Case C (cross-day supersession). Dual emission
                    // with UserAgreementCodeChanged per the S25 publish-supersession
                    // precedent — Phase 4e replay consumers reconstruct the
                    // predecessor close + successor insert lifecycle without
                    // inferring it from (effective_from, effective_to) deltas. Same
                    // canonical user-{userId} stream per TASK-3309 + backfill seeder
                    // convention. Under end-exclusive semantics (ADR-018 D9), the
                    // predecessor's effective_to == new row's effective_from.
                    //
                    // S138 / TASK-13802 — the split now has TWO shapes and both emit it:
                    // `Superseded` = the covering row was the OPEN one (the classic cross-day
                    // supersession; NewEffectiveTo null), `Inserted` = the covering row was a
                    // HISTORY row (D8's insert-between; NewEffectiveTo carries where the new row
                    // ends, and the rows after it are untouched).
                    if (agreementWrite.Kind is TemporalWriteKind.Superseded or TemporalWriteKind.Inserted)
                    {
                        var supersededEvent = new UserAgreementCodeSuperseded
                        {
                            PredecessorAssignmentId = agreementCovering!.AssignmentId,
                            NewAssignmentId = agreementWrite.AssignmentId,
                            UserId = userId,
                            PredecessorEffectiveFrom = agreementCovering.EffectiveFrom,
                            PredecessorEffectiveTo = request.EffectiveFrom,
                            NewEffectiveFrom = request.EffectiveFrom,
                            NewEffectiveTo = agreementWrite.NewEffectiveTo,
                            OldAgreementCode = agreementCovering.AgreementCode,
                            NewAgreementCode = request.AgreementCode!,
                            VersionBefore = agreementCovering.Version,
                            VersionAfter = agreementWrite.Version,
                            ActorId = actor.ActorId,
                            ActorRole = actor.ActorRole,
                            CorrelationId = actor.CorrelationId,
                        };
                        // S44b TASK-4413b: UserAgreementCodeSuperseded cutover to
                        // EnqueueAndReturnIdAsync + audit_projection insert (ADR-026
                        // D2 sync-in-tx). TENANT_TARGETED — same ResolvedTargetOrgId
                        // as UserAgreementCodeChanged above (newPrimaryOrgId). Only
                        // emitted on Case C (cross-day supersession).
                        var uacSupersededOutboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"user-{userId}", supersededEvent, ct);
                        var uacSupersededCtx = new AuditProjectionContext(
                            ActorId: actor.ActorId,
                            ActorPrimaryOrgId: actor.OrgId,
                            CorrelationId: actor.CorrelationId,
                            OccurredAt: new DateTimeOffset(supersededEvent.OccurredAt),
                            ResolvedTargetOrgId: newPrimaryOrgId);
                        var uacSupersededRow = uacSupersededMapper.Map(supersededEvent, uacSupersededCtx);
                        await auditRepo.InsertAsync(conn, tx, supersededEvent.EventId, uacSupersededOutboxId, supersededEvent.EventType, uacSupersededRow, uacSupersededCtx, ct);
                    }

                    // ── S138 / TASK-13803 + TASK-13802 — the HR diagnostic worklist ──
                    // Nothing recalculates automatically (ADR-013). What an agreement-code
                    // correction owes payroll and HR is VISIBILITY: every already-EXPORTED month
                    // and every ACTIVE-settlement holiday year the written interval touches gets a
                    // worklist row (or a trigger appended to an open one), written in THIS
                    // transaction alongside its outbox event. Interval = the row the writer
                    // produced, [NewEffectiveFrom, NewEffectiveTo) — null upper bound = open.
                    var agreementTrigger = new WorklistTrigger(
                        WorklistTriggerKinds.AgreementCodeChange,
                        agreementChangedEvent.EventId,
                        agreementWrite.NewEffectiveFrom ?? request.EffectiveFrom,
                        actor.ActorId ?? "unknown");
                    var agreementWorklistFrom = agreementWrite.NewEffectiveFrom ?? request.EffectiveFrom;
                    await worklistRepo.WriteForExportedMonthsAsync(
                        conn, tx, userId, agreementTrigger, agreementWorklistFrom, agreementWrite.NewEffectiveTo, ct);
                    await worklistRepo.WriteForSettledYearsAsync(
                        conn, tx, userId, agreementTrigger, agreementWorklistFrom, agreementWrite.NewEffectiveTo, ct);

                    // ── S141 / TASK-14104 (owner ruling OQ-6 (a)) — carry into the scheduled change ──
                    // The agreement code is the SECOND dated field the edit drawer writes, on every
                    // save, so the truncation problem lands here exactly as it does on the profile
                    // fields: an edit made today ENDS where a scheduled code change begins, and on
                    // that day the code reverts by itself — taking the payroll wage-type key with it
                    // (ADR-020). Covering only the profile fields would have left the owner's defect
                    // one field over. See ResolveAgreementCarryForwardTarget for the two conditions.
                    agreementReach.Add((agreementWorklistFrom, agreementWrite.NewEffectiveTo));
                    var carryTarget = ResolveAgreementCarryForwardTarget(
                        request.CarryForwardToScheduledChange == true, agreementWrite, today);
                    if (carryTarget is { } carryFrom)
                    {
                        // A second write with a first day of its own, so the code is asked for on that day too, on
                        // this transaction. Refused: the first write is rolled back with it. A planned row that already
                        // has the code is not written, and refuses nothing.
                        if (await userAgreementCodeRepo.WouldChangeAsync(conn, tx, userId, request.AgreementCode!, carryFrom, ct)
                            && await AgreementCodeInForceCheck.RefusalAsync(
                                conn, tx, agreementConfigRepo, request.AgreementCode!, carryFrom, today, ct) is { } plannedRefusal)
                        {
                            await tx.RollbackAsync(ct);
                            return plannedRefusal;
                        }

                        SaveUserAgreementCodeResult carry;
                        (newVersion, carry) = await ApplyAgreementCarryForwardAsync(
                            conn, tx, userAgreementCodeRepo, worklistRepo, outbox, auditRepo,
                            uacChangedMapper, uacSupersededMapper,
                            userId, request.AgreementCode!, carryFrom,
                            lockedUser.EmploymentStartDate, newVersion,
                            lockedUser.AgreementCode, newPrimaryOrgId, actor, ct);
                        // The ETag and the response body must carry the LAST token this request
                        // produced. `newVersion` was already copied into `newUserVersion` above (it
                        // is hoisted outside the try so the response builder can see it), so the
                        // copy has to be refreshed here or the drawer would be handed a number this
                        // very request has already superseded and its next save would 412.
                        newUserVersion = newVersion;
                        if (!carry.IsNoOp)
                            agreementReach.Add((carry.NewEffectiveFrom ?? carryFrom, carry.NewEffectiveTo));
                    }

                    // ── S150 P-4 (TASK-15004) — the quota use re-derived under the new code ──
                    // Over the days the code now covers (the written row, and the scheduled row a carry-forward
                    // rewrote), in this transaction, with one EntitlementBalanceRevalued per (type, year)
                    // (AGREEMENT_CODE_CHANGE, pointing at this write's event). A settled year's rows get their own
                    // days while its counted `used` stays frozen and its pending figure is set (owner Q3 = A); those
                    // years are reported on HR's worklist under the same trigger. The code at a year start, which a
                    // balance row this creates is seeded from, is this write's own row, so it comes in hand too
                    // (R-5a-16).
                    var agreementSettled = await quotaUseDeriver.RederiveIntervalAsync(
                        conn, tx, userId,
                        agreementReach.Min(r => r.From),
                        agreementReach.Any(r => r.To is null) ? null : agreementReach.Max(r => r.To),
                        InHand, fallbackOrgId: newPrimaryOrgId, liveAgreementCode: newAgreementCode,
                        WorklistTriggerKinds.AgreementCodeChange, agreementChangedEvent.EventId,
                        actor, rederiveAuditCtx, ct,
                        agreementInHand: day => InAgreementReach(day) ? request.AgreementCode : null);
                    await worklistRepo.WriteForSkippedSettledYearsAsync(
                        conn, tx, userId, agreementTrigger, agreementSettled, ct);
                }

                // S52 / ADR-027 deferred — when deactivating a user who is a manager,
                // emit ReportingLineManagerDeactivated events for each active reporting
                // line where they are the manager. The read + enqueue happen inside the
                // same atomic tx so the events are consistent with the user's new
                // is_active = false state.
                if (isDeactivating)
                {
                    var managedLines = await reportingLineRepo.GetDirectReportsAsync(conn, tx, userId, ct);
                    foreach (var line in managedLines)
                    {
                        var deactivatedEvent = new ReportingLineManagerDeactivated
                        {
                            ReportingLineId = line.ReportingLineId,
                            EmployeeId = line.EmployeeId,
                            ManagerId = line.ManagerId,
                            OrganisationId = line.OrganisationId,
                            ActorId = actor.ActorId,
                            ActorRole = actor.ActorRole,
                            CorrelationId = actor.CorrelationId,
                        };
                        await outbox.EnqueueAsync(conn, tx, $"reporting-line-{line.EmployeeId}", deactivatedEvent, ct);
                    }
                }

                // ═══ S104 / ADR-038 D8 — CROSS-ORGANISATION TRANSFER re-sync (the dated organisation
                // write, then the unit + edge fan-out) ═══
                // Runs AFTER the users UPDATE + UserUpdated emit, BEFORE COMMIT. All under the held
                // reporting-org + unit-org advisories for both Organisations (acquired at the top) and the
                // organisation timeline lock (taken in the pre-checks). The organisation write is dated
                // `transferDate`; the fan-out after it keeps its one `today` (C-13: the reporting history
                // records who managed when, and moving it back could withdraw an approval authority that
                // was real at the time).
                if (isTransfer)
                {
                    // ── S148 C-13 (ADR-040 D4; A-2) — the dated organisation write, on the open row
                    // locked in the pre-checks. The shape is decided by the date alone: equal to the open
                    // row's start → that row's organisation is replaced in place (audit UPDATED); later →
                    // the open row is closed at the date and a new one opened (audit SUPERSEDED). The row,
                    // its audit row (written by the repository), the event and its projection row ride
                    // this transaction (ADR-018 D3, ADR-026 D2). users.primary_org_id was written above
                    // and stays the access anchor; with no future or before-the-open-row transfer, the
                    // newest row always covers today, so the column remains the cache of today's row.
                    var organisationWrite = await userOrganisationRepo.TransferAsync(
                        conn, tx, userId, liveOrganisation!, newPrimaryOrgId, transferDate,
                        actor.ActorId ?? "unknown", actor.ActorRole ?? "unknown", ct);

                    // OldOrgId is the open ROW's organisation (the pre-image this write replaced, as the
                    // audit row's previous_data records it), not the locked users row's: the event
                    // narrates the organisation history. VersionBefore/VersionAfter: the open row's
                    // version before the write, and the version of the row live after it.
                    var organisationTransferred = new UserOrganisationTransferred
                    {
                        UserId = userId,
                        AssignmentId = organisationWrite.AssignmentId,
                        PredecessorAssignmentId = organisationWrite.PredecessorAssignmentId,
                        OldOrgId = liveOrganisation!.OrgId,
                        NewOrgId = newPrimaryOrgId,
                        EffectiveFrom = transferDate,
                        InPlace = organisationWrite.InPlace,
                        VersionBefore = liveOrganisation.Version,
                        VersionAfter = organisationWrite.VersionAfter,
                        ActorId = actor.ActorId,
                        ActorRole = actor.ActorRole,
                        CorrelationId = actor.CorrelationId,
                    };
                    // Always projected HERE, in this transaction, at the NEW organisation (as UserUpdated
                    // above): the startup audit backfill would resolve this event by the user's organisation
                    // at backfill time, which is never the designed path.
                    var orgTransferredOutboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"user-{userId}", organisationTransferred, ct);
                    var orgTransferredCtx = new AuditProjectionContext(
                        ActorId: actor.ActorId,
                        ActorPrimaryOrgId: actor.OrgId,
                        CorrelationId: actor.CorrelationId,
                        OccurredAt: new DateTimeOffset(organisationTransferred.OccurredAt),
                        ResolvedTargetOrgId: newPrimaryOrgId);
                    var orgTransferredRow = orgTransferredMapper.Map(organisationTransferred, orgTransferredCtx);
                    await auditRepo.InsertAsync(conn, tx, organisationTransferred.EventId, orgTransferredOutboxId, organisationTransferred.EventType, orgTransferredRow, orgTransferredCtx, ct);

                    // The hand-off (P-24, A-4, NR-11): a transfer dated back into a month already sent to
                    // payroll, or into a settled holiday year, flags it on HR's worklist under its own
                    // trigger. Open-ended: the new organisation applies from the date onward. Flag only for
                    // pay — nothing is recalculated (ADR-013, ADR-040 D8), and the trigger never blocks the
                    // re-plan; the quota use is re-derived just below (S150 P-4).
                    var transferTrigger = new WorklistTrigger(
                        WorklistTriggerKinds.OrganisationTransfer,
                        organisationTransferred.EventId,
                        transferDate,
                        actor.ActorId ?? "unknown");
                    await worklistRepo.WriteForExportedMonthsAsync(
                        conn, tx, userId, transferTrigger, transferDate, null, ct);
                    await worklistRepo.WriteForSettledYearsAsync(
                        conn, tx, userId, transferTrigger, transferDate, null, ct);

                    // ── S150 P-4 (TASK-15004) — the quota use re-derived under the new organisation ──
                    // From the transfer date on, open-ended: the new organisation's local profile can set another
                    // weekly norm. One EntitlementBalanceRevalued per (type, year) (ORGANISATION_TRANSFER, pointing at
                    // the transfer's event); settled years as above. Days the agreement re-derivation already
                    // rewrote under both changes come out unchanged here, so no booking's use moves twice.
                    var transferSettled = await quotaUseDeriver.RederiveIntervalAsync(
                        conn, tx, userId, transferDate, null,
                        InHand, fallbackOrgId: newPrimaryOrgId, liveAgreementCode: newAgreementCode,
                        WorklistTriggerKinds.OrganisationTransfer, organisationTransferred.EventId,
                        actor, rederiveAuditCtx, ct,
                        agreementInHand: day => InAgreementReach(day) ? request.AgreementCode : null);
                    await worklistRepo.WriteForSkippedSettledYearsAsync(
                        conn, tx, userId, transferTrigger, transferSettled, ct);

                    // S140 / TASK-14009 (PAT-028: one operation, one date) — the FAN-OUT's single
                    // BUSINESS date, read off the INJECTED TimeProvider seam, NOT from the audit
                    // stamp `now` above. It is the only date this fan-out writes, and it writes it
                    // four times: the closed reporting line's `effective_to` (the `closeDate:`
                    // argument below), the ReportingLineSuperseded event's `EffectiveTo`, the closed
                    // `manager_vikar` rows' date, and each ManagerVikarEnded's `EffectiveTo`. One
                    // value reaches all four, so the rows and the events that must reconstruct them
                    // cannot disagree (ADR-018 D3 / auditability).
                    //
                    // TASK-14009's move was source-only: `now` was `DateTime.UtcNow` and the
                    // provider is TimeProvider.System in production, so it yielded the same UTC day
                    // from a source a date-sensitive test host can fix (PAT-008). S142 / TASK-14202
                    // then moved the DAY itself onto the Copenhagen calendar. S139 converted only
                    // this handler's future-dating validator; deriving a business DATE from the
                    // audit stamp is what hid this site from that pass.
                    //
                    // S141 / TASK-14104 — `today` is now read ONCE for the whole handler (see its
                    // declaration near the top) rather than a second time here. Two reads of the
                    // same provider are not the same instant: a request crossing the day boundary
                    // can land on different days, and this handler's consumers of it — among them the
                    // OQ-6 scheduled-vs-history test, the transfer date's default and future-date
                    // refusal, and this fan-out's four dated writes — would then disagree about what
                    // day it is inside one transaction. S142 / TASK-14202: the
                    // boundary those four STAMPS cross is Copenhagen midnight, not UTC midnight.

                    // (a) Clear the moved user's OLD-unit `unit_leaders` rows + emit UnitLeaderRemoved per
                    // row (a transferred leader must lose the old-unit designation — the D3 member-invariant
                    // across Organisations). The leadership org is the OLD Organisation (lockedUser's home).
                    var lostLeadership = await unitRepo.RemoveAllLeadershipForUserAsync(conn, tx, userId, ct);
                    foreach (var ledUnitId in lostLeadership)
                    {
                        var leaderRemoved = new UnitLeaderRemoved
                        {
                            UnitId = ledUnitId,
                            UserId = userId,
                            OrganisationId = lockedUser.PrimaryOrgId,
                            ActorId = actor.ActorId,
                            ActorRole = actor.ActorRole,
                            CorrelationId = actor.CorrelationId,
                        };
                        var lrOutboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"unit-{ledUnitId}", leaderRemoved, ct);
                        var lrCtx = new AuditProjectionContext(
                            ActorId: actor.ActorId,
                            ActorPrimaryOrgId: actor.OrgId,
                            CorrelationId: actor.CorrelationId,
                            OccurredAt: new DateTimeOffset(leaderRemoved.OccurredAt));
                        var lrRow = leaderRemovedMapper.Map(leaderRemoved, lrCtx);
                        await auditRepo.InsertAsync(conn, tx, leaderRemoved.EventId, lrOutboxId, leaderRemoved.EventType, lrRow, lrCtx, ct);
                    }

                    // (b) Re-anchor the user's OWN employee-side reporting edges: a cross-Organisation
                    // PRIMARY/ACTING edge is FORBIDDEN (the ADR-027/S95 same-Organisation reporting
                    // invariant), so close each with NO successor (ReportingLineSuperseded, NewManagerId
                    // null) and write its audit row at the closed line's organisation, the OLD one. The
                    // manager-SIDE fan-out is already blocked (422 with-reports above), so only the user's
                    // incoming edges remain.
                    var ownEdges = await reportingLineRepo.GetActiveByEmployeeInTxAsync(conn, tx, userId, ct);
                    foreach (var edge in ownEdges)
                    {
                        // S140 / TASK-14001 (PAT-028) — close at the transfer's OWN date (`today`,
                        // read once off the TimeProvider seam above), so the row's effective_to and
                        // the event's `EffectiveTo ?? today` below are provably the SAME value. The
                        // repository previously stamped the row from the DATABASE clock while the
                        // event fell back to `today` — one operation, two clocks. TASK-14009 then
                        // moved `today` itself onto the seam, so all three now agree BY SOURCE.
                        var closed = await reportingLineRepo.RemoveAsync(
                            conn, tx, edge.Version, userId, edge.Relationship, closeDate: today, ct: ct);
                        var superseded = new ReportingLineSuperseded
                        {
                            ReportingLineId = closed.ReportingLineId,
                            EmployeeId = userId,
                            PreviousManagerId = closed.ManagerId,
                            NewManagerId = null,
                            OrganisationId = closed.OrganisationId,
                            EffectiveFrom = closed.EffectiveFrom,
                            EffectiveTo = closed.EffectiveTo ?? today,
                            RowVersion = closed.Version,
                            ActorId = actor.ActorId,
                            ActorRole = actor.ActorRole,
                            CorrelationId = actor.CorrelationId,
                        };
                        await ReportingLineEndpoints.EmitWithAuditRowAsync(
                            outbox, auditRepo, lineSupersededMapper, conn, tx, actor, $"reporting-line-{userId}", superseded, ct);
                    }

                    // (b') Re-anchor the user's vikar rows (as absent approver OR as stand-in): vikar is
                    // same-Organisation-bound (D12), so a transfer closes them (ManagerVikarEnded,
                    // APPROVER_REMOVED), each with its audit row at the vikar row's organisation.
                    var closedVikars = await vikarRepo.CloseAllInvolvingUserAsync(conn, tx, userId, today, ct);
                    foreach (var vikar in closedVikars)
                    {
                        var vikarEnded = new ManagerVikarEnded
                        {
                            VikarId = vikar.VikarId,
                            AbsentApproverId = vikar.AbsentApproverId,
                            VikarUserId = vikar.VikarUserId,
                            UntilDate = vikar.UntilDate,
                            Reason = vikar.Reason,
                            OrganisationId = vikar.OrganisationId,
                            EffectiveTo = vikar.EffectiveTo ?? today,
                            EndReason = "APPROVER_REMOVED",
                            RowVersion = vikar.Version,
                            ActorId = actor.ActorId,
                            ActorRole = actor.ActorRole,
                            CorrelationId = actor.CorrelationId,
                        };
                        await ReportingLineEndpoints.EmitWithAuditRowAsync(
                            outbox, auditRepo, vikarEndedMapper, conn, tx, actor, $"manager-vikar-{vikar.VikarId}", vikarEnded, ct);
                    }

                    // (d) Emit UserUnitChanged (the structural membership move) + its audit row. The derived
                    // OrganisationId is the NEW Organisation (= the recomputed primary_org_id, newPrimaryOrgId).
                    var userUnitChanged = new UserUnitChanged
                    {
                        UserId = userId,
                        OldUnitId = currentUnitId,
                        NewUnitId = newUnitId,
                        OrganisationId = newPrimaryOrgId,
                        ActorId = actor.ActorId,
                        ActorRole = actor.ActorRole,
                        CorrelationId = actor.CorrelationId,
                    };
                    var uucOutboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"user-{userId}", userUnitChanged, ct);
                    var uucCtx = new AuditProjectionContext(
                        ActorId: actor.ActorId,
                        ActorPrimaryOrgId: actor.OrgId,
                        CorrelationId: actor.CorrelationId,
                        OccurredAt: new DateTimeOffset(userUnitChanged.OccurredAt));
                    var uucRow = userUnitMapper.Map(userUnitChanged, uucCtx);
                    await auditRepo.InsertAsync(conn, tx, userUnitChanged.EventId, uucOutboxId, userUnitChanged.EventType, uucRow, uucCtx, ct);
                }

                await tx.CommitAsync(ct);
            }
            catch (OptimisticConcurrencyException ex)
            {
                // S35 / TASK-3506 — explicit If-Match enforcement (admin-strict per
                // ADR-019 D2). S34 cycle-1 absorption added expectedVersion threading
                // through SupersedeAndCreateAsync but never the endpoint mapping;
                // this completes the contract — 412 Precondition Failed with
                // structured expectedVersion/actualVersion body, rather than the
                // generic 500 the older catch-all would produce. Closes the latent
                // finding from TASK-3502. Mirrors EmployeeProfileEndpoints PUT
                // L282-291 precedent — explicit `await tx.RollbackAsync(ct)` BEFORE
                // returning 412, per S35 cycle-1 absorption (don't rely on
                // disposal-time rollback; users_audit + outbox emits may have
                // happened on the agreement-code branch and disciplined rollback is
                // the canonical pattern).
                await tx.RollbackAsync(ct);
                return Results.Json(new
                {
                    error = "Concurrency precondition failed",
                    expectedVersion = ex.ExpectedVersion,
                    actualVersion = ex.ActualVersion,
                }, statusCode: 412);
            }
            catch (TemporalWriteRejectedException ex)
            {
                // The writer's remaining pure refusal: a date BEFORE the employee's employment start.
                // S141 / TASK-14104 — the future-dating refusal is GONE from this list; the router no
                // longer raises it and the validator above no longer pre-empts it. What survives
                // surfaces as a 422 whose body is DATE-FREE by construction — the exception's own
                // messages never carry a date, so the hire date cannot leak (ADR-040 D7).
                await tx.RollbackAsync(ct);
                return Results.UnprocessableEntity(new { error = ex.Message });
            }
            catch (ConcurrentSeedConflictException ex)
            {
                // S35 / TASK-3502 — Case A concurrent-create race on
                // user_agreement_codes (partial-unique-index 23505). Reachable on
                // the PUT path only via the pre-S34 straggler safety-net
                // (agreementPredecessor null → SupersedeAndCreateAsync routes Case A
                // with expectedVersion=null per L786); two concurrent PUTs both
                // observing "no live row" can collide on idx_user_agreement_codes_live.
                // Map to 409 Conflict — symmetric to OptimisticConcurrencyException
                // → 412 (version-mismatch path on Cases B/C).
                await tx.RollbackAsync(ct);
                logger.LogWarning(
                    "Admin PUT /api/admin/users/{UserId} lost a concurrent-create race on user_agreement_codes (SqlState 23505); returning 409 Conflict",
                    ex.UserId);
                return Results.Conflict(new
                {
                    error = "User agreement-code assignment exists due to a concurrent-create race; refresh and retry.",
                    userId = ex.UserId,
                    hint = "retry — concurrent seed/create raced"
                });
            }
            catch
            {
                await tx.RollbackAsync(ct);
                throw;
            }

            // S35 / TASK-3506 — stamp ETag: "<newVersion>" + carry `version` in
            // the body so the admin UI can compose the next If-Match without
            // re-GETting. ADR-019 D2 explicit ETag contract.
            //
            // S138 / TASK-13802 — the token is now taken from the local assigned INSIDE the tx
            // (the ONE-BUMP rule: when the agreement writer wrote, IT owned the bump and reported
            // `UsersVersionAfter`; otherwise the endpoint's own UPDATE bumped). It is still
            // mechanically `expectedVersion + 1` in both branches — exactly one bump per request —
            // but it is now SOURCED from the party that performed it rather than recomputed.
            //
            // S35 Step 7a cycle 1 absorption (Reviewer W2) — body fields are
            // sourced from the four newX locals (hoisted above the try block,
            // assigned inside the try from `request.X ?? lockedUser.X`), NOT
            // from `request.X ?? existingUser.X`. This makes the response
            // unambiguously consistent with the UPDATE statement, the
            // users_audit `new_data` JSONB, and the UserUpdated event payload
            // — all four sites now flow off the same FOR-UPDATE'd lockedUser
            // snapshot rather than relying on the global If-Match invariant
            // to make existingUser converge with lockedUser. Mirrors the
            // EmployeeProfileEndpoints PUT precedent (builds response inside tx).
            context.Response.Headers.ETag = $"\"{newUserVersion}\"";
            // S112 / TASK-11201 — named record (UserUpdatedResponse) replaces the anonymous shape;
            // BYTE-IDENTICAL wire JSON (same member names/order/nullability, camelCase Web default).
            return Results.Ok(new UserUpdatedResponse(
                userId,
                newDisplayName,
                newEmail,
                newPrimaryOrgId,
                newAgreementCode,
                newUserVersion));
        })).RequireAuthorization("HROrAbove") // S91 TASK-9102: tree-page surface opened to LocalHR. S78 R9: extra ) closes TreeRootDriftRetry.RunAsync
        .Produces<UserUpdatedResponse>(StatusCodes.Status200OK); // S112 / TASK-11201

        // ═══════════════════════════════════════════
        // 5b. PUT /api/admin/users/{userId}/agreement-code
        //     — S138 / TASK-13802 (ADR-040 D8 as amended 2026-09-02). NEW.
        //
        // WHAT THIS IS FOR, in plain language. HR sometimes learns after the fact that a person was
        // on a different collective agreement than the record says — including a person who has
        // since LEFT. Their final months are exactly the ones payroll still has to get right, so
        // "we can't touch leavers" is not an acceptable answer. The general
        // PUT /api/admin/users/{userId} cannot serve that case: it also owns the `is_active`
        // switch, and widening its lock to reach a deactivated subject would hand anyone with that
        // route a way to REACTIVATE a departed employee as a side effect of an unrelated edit. So
        // the leaver correction gets its own narrow surface instead — two fields, no lifecycle
        // switch, terminated-inclusive reads behind a LocalHR floor. It cannot reactivate anyone,
        // and the leaver's OWN token cannot use it (the terminated-inclusive validator refuses
        // Employee-only actors outright — SEC-046).
        //
        // It is otherwise the users PUT's agreement branch, in full: the `<= today` validator, the
        // same dated writer, `UserAgreementCodeChanged` always plus `UserAgreementCodeSuperseded`
        // when a row was split, the `user_agreement_codes_audit` row, the `users_audit` row for
        // the `users.version` bump the writer performs, the ADR-026 audit projections, and both HR
        // worklist writers over the written interval.
        //
        // Where a LEAVER's token comes from (S138 Step-5a, Reviewer NOTE — stated because it is not
        // obvious and the obvious guess is wrong): this endpoint exists precisely to correct a
        // DEPARTED employee, but `GET /api/admin/users/{userId}` is active-only and 404s for exactly
        // that subject. The terminated-inclusive source is
        // `GET /api/admin/employees/{employeeId}/employment-end-date`, which stamps the same
        // `users.version`. The profile side has no such asymmetry — S138 widened its GET alongside
        // its PUT — but the users GET was deliberately NOT widened: its DTO carries
        // `employment_end_date`, so widening it is an ADR-040 D7 judgement this sprint did not need
        // to make, whereas the profile row carries no employment dates at all.
        //
        // Concurrency: If-Match on `users.version` — the ONE client token for this aggregate
        // (`user_agreement_codes.version` is a repository-internal row version and is never issued
        // to a client). 428 missing/malformed, 412 stale, 404 unknown user, 403 out of scope or
        // (S148 P-26) the actor changing their own code, 422 missing date or before the employment
        // start (the latter DATE-FREE), 400 for a missing code or one not in force (on the
        // planned change's start too, when it is carried there), 409 on a lost insert race or
        // (SEC-062) organisation drift.
        //
        // S141 / TASK-14104 (ADR-040 Increment 4) — two changes here. The FUTURE-DATE REFUSAL IS
        // LIFTED: this was the third of three endpoint validators that refused a date ahead before
        // the writer ever saw it. And owner ruling OQ-6 (a) arrives: when a code change is already
        // scheduled, a correction made today ends where that change begins and then reverts by
        // itself — so the request carries HR's answer to which they meant, and a "carry forward"
        // answer performs a SECOND routed write at the scheduled change's own start.
        // ═══════════════════════════════════════════
        app.MapPut("/api/admin/users/{userId}/agreement-code", async (
            string userId,
            UpdateUserAgreementCodeRequest request,
            UserRepository userRepo,
            OrgScopeValidator scopeValidator,
            DbConnectionFactory dbFactory,
            UserAgreementCodeRepository userAgreementCodeRepo,
            AgreementConfigRepository agreementConfigRepo,
            HrBackdateWorklistRepository worklistRepo,
            // S150 P-4 (TASK-15004) — the quota use re-derived under the new code.
            StatsTid.Backend.Api.Services.QuotaUseDeriver quotaUseDeriver,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<UserAgreementCodeChanged> uacChangedMapper,
            IAuditProjectionMapper<UserAgreementCodeSuperseded> uacSupersededMapper,
            AuditProjectionRepository auditRepo,
            // S148 — the WARNING lines of the organisation-drift guard (SEC-062) and P-26's refusal.
            ILoggerFactory loggerFactory,
            // S139 / TASK-13907 — the server-"today" seam (TimeProvider.System in production).
            // S141 / TASK-14104: its consumer is no longer the future-dating validator (lifted) but
            // owner ruling OQ-6's test for whether the row truncating this write is a SCHEDULED
            // change or ordinary history. S142 / TASK-14202: the day it yields is the
            // Europe/Copenhagen one.
            TimeProvider timeProvider,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();
            var logger = loggerFactory.CreateLogger("StatsTid.Backend.Api.Endpoints.AdminEndpoints.AgreementCodePut");

            // Subject resolution FIRST, terminated-inclusive — a departed employee must resolve as
            // a real subject here, not dead-end as a 404 (the whole point of the endpoint).
            var subject = await userRepo.GetByIdIncludingTerminatedAsync(userId, ct);
            if (subject is null)
                return Results.NotFound(new { error = "User not found" });

            // Cross-org binding with the LocalHR floor. For a TERMINATED subject the ADMITTING
            // scope must itself be LocalHR or above (the S76 B1 / R9f1 invariant), so a leader
            // scope covering the org cannot reach a leaver, and an Employee-only actor — including
            // the leaver themselves — is refused outright (SEC-046). The refusal names the STATUS
            // only; it never carries a date. SEC-062: the sibling also returns the organisation it
            // authorised (its own read, not `subject` above), which the organisation-drift guard
            // compares with the locked row.
            var (allowed, reason, authorisedOrgId) = await scopeValidator.ValidateEmployeeAccessIncludingTerminatedWithOrgAsync(
                actor, userId, StatsTidRoles.LocalHR, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            if (string.IsNullOrWhiteSpace(request.AgreementCode))
                return Results.BadRequest(new { error = MissingAgreementCodeError });

            // Presence first (see the users PUT for the reasoning): an omitted non-nullable
            // DateOnly binds 0001-01-01, which any-past-date legality would otherwise turn into a
            // correction covering all recorded history. This guard is a MALFORMED-REQUEST check and
            // stays.
            if (request.EffectiveFrom == default)
                return Results.UnprocessableEntity(new { error = MissingEffectiveFromError });

            // S141 / TASK-14104 — the third and last ENDPOINT future-date refusal, lifted here.
            // Backdating, today AND the future are all legal now (ADR-040 Increment 4). `today` is
            // still read below: it is what separates a SCHEDULED change from ordinary history when
            // owner ruling OQ-6 decides whether a carry-forward is even meaningful.
            //
            // S142 / TASK-14202 (census row 3) — the Copenhagen calendar day. Same reasoning as the
            // users PUT above: OQ-6 asks "does a row starting after TODAY truncate this write?", and
            // "today" has to mean the day the Danish admin is living in, or the answer flips for the
            // hour or two each night when the two calendars disagree.
            var today = CopenhagenBusinessDate.Today(timeProvider);

            // Admin-strict If-Match on `users.version` (ADR-019 D2) — 428 on missing / malformed /
            // If-None-Match: *.
            if (!EtagHeaderHelper.TryParseIfMatch(
                    context.Request, out var expectedVersion, out var headerError))
                return Results.Json(new { error = headerError }, statusCode: 428);

            // The last refusal before the transaction.
            if (await AgreementCodeInForceCheck.RefusalAsync(
                    agreementConfigRepo, request.AgreementCode, request.EffectiveFrom, today, ct) is { } codeRefusal)
                return codeRefusal;

            var actorId = actor.ActorId ?? "unknown";
            var actorRole = actor.ActorRole ?? "unknown";
            var streamId = $"user-{userId}";

            await using var conn = dbFactory.Create();
            await conn.OpenAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            try
            {
                // S148 PIL — the pay-inputs lock exclusive, the FIRST statement: an agreement code is
                // a pay input. Nothing is held before it on this or any other connection (the reads
                // above have finished). Lock order: pay inputs → employee- → the users row → the
                // agreement-code rows → the re-derived quota rows and balances → the worklist rows.
                await PayInputsLock.AcquireExclusiveAsync(conn, tx, ct);

                // S150 R26 (Block C) — the employee's employee- lock directly after it, before any row
                // lock: the new code re-derives the employee's quota use below, which this lock
                // serialises against a Skema save of theirs.
                await StatsTid.Backend.Api.Services.EmployeeConsumptionLock.AcquireManyAsync(conn, tx, new[] { userId }, ct);

                // In-tx FOR-UPDATE re-read of the users row, terminated-INCLUSIVE. This locked
                // snapshot — not the pre-tx read above — is canonical for the If-Match check, the
                // employment-start floor and the audit row's previous_data. Lock order matches the
                // general users PUT: users first (after the pay-inputs and employee- locks), then
                // user_agreement_codes (the writer's own timeline lock), so the two handlers cannot
                // deadlock against each other.
                var lockedHit = await userRepo.GetByIdWithVersionIncludingTerminatedAsync(conn, tx, userId, ct);
                if (lockedHit is null)
                {
                    await tx.RollbackAsync(ct);
                    return Results.NotFound(new { error = "User not found" });
                }
                var (lockedUser, lockedVersion) = lockedHit.Value;
                if (lockedVersion != expectedVersion)
                {
                    await tx.RollbackAsync(ct);
                    return Results.Json(new
                    {
                        error = "Concurrency precondition failed",
                        expectedVersion,
                        actualVersion = lockedVersion,
                    }, statusCode: 412);
                }

                // SEC-062 — the organisation-drift guard. The scope check above read the user on its
                // own connection before this transaction; the locked row must still be in the
                // organisation that check authorised (a null authorisation fails closed), or a
                // transfer committed in between and the actor was never checked for this person.
                // A concurrency precondition like the 412, so it answers before the writer and
                // P-26's 403. The body names no organisation and no date.
                if (authorisedOrgId is null
                    || !string.Equals(lockedUser.PrimaryOrgId, authorisedOrgId, StringComparison.Ordinal))
                {
                    await tx.RollbackAsync(ct);
                    logger.LogWarning(
                        "Conflict ({Clause}): Actor={ActorId} Role={ActorRole} Route={Route} CorrelationId={CorrelationId}",
                        OrgScopeValidator.OrganisationDriftClauseName, actor.ActorId, actor.ActorRole,
                        "PUT /api/admin/users/{userId}/agreement-code", actor.CorrelationId);
                    return Results.Conflict(new { error = OrgScopeValidator.OrganisationDriftReason });
                }

                // The generalized dated write (TASK-13801): routes against the row COVERING the
                // requested date, refreshes `users.agreement_code` from the row covering TODAY
                // (never from the request — a historical correction leaves it untouched by
                // construction) and bumps `users.version` atomically with the agreement row. That
                // bump IS the client token's move; nothing else in this handler touches
                // `users.version`, so there is exactly ONE bump per request.
                //
                // `expectedVersion: null` on purpose — the repository's own optimistic check is on
                // the AGREEMENT ROW's internal version, which no client holds. The client's
                // precondition was already enforced above against `users.version` under the
                // FOR-UPDATE lock, which is the token this aggregate actually issues.
                SaveUserAgreementCodeResult result;
                try
                {
                    result = await userAgreementCodeRepo.SupersedeAndCreateAsync(
                        conn, tx,
                        new UserAgreementCodeSupersedeRequest(
                            UserId: userId,
                            AgreementCode: request.AgreementCode,
                            EffectiveFrom: request.EffectiveFrom,
                            EmploymentStartDate: lockedUser.EmploymentStartDate),
                        expectedVersion: null,
                        ct);
                }
                catch (TemporalWriteRejectedException ex)
                {
                    // Before the employment start. DATE-FREE (ADR-040 D7 — the hire date must never
                    // reach the wire). S141 / TASK-14104: future-dating is no longer among the
                    // writer's refusals, so this catch has one cause rather than two.
                    await tx.RollbackAsync(ct);
                    return Results.UnprocessableEntity(new { error = ex.Message });
                }
                catch (ConcurrentSeedConflictException ex)
                {
                    await tx.RollbackAsync(ct);
                    return Results.Conflict(new
                    {
                        error = "User agreement-code assignment changed concurrently; refresh and retry.",
                        userId = ex.UserId,
                    });
                }

                // S148 P-26 — nobody changes their own agreement code (A-18, NR-16; RES-003): a second
                // administrator does. Decided on the writer's verdict under the lock, so a request
                // equal to the covering row (a no-op) still answers 200 below. Every role,
                // GlobalAdmin included; a departed self was refused by the validator above. Roll back
                // (undoing the write) and answer 403.
                if (!result.IsNoOp && ApprovalSelfGuard.IsSelf(actor, userId))
                {
                    await tx.RollbackAsync(ct);
                    return SelfChangeRefusal(logger, actor, "PUT /api/admin/users/{userId}/agreement-code");
                }

                // The same-values no-op (the S23 shape): the request equalled the row already
                // covering that date, so nothing was written — no row, no event, no bump. 200 with
                // the UNCHANGED token, because the requested state already holds. Note the
                // comparison is against the COVERING row: a backdated code equal to TODAY's code
                // is a real change to history and does NOT land here.
                //
                // S138 / TASK-13810 (owner ruling 2026-09-03) — THE SHARED RESPONSE RULE, stated so
                // the next reader sees a rule and not a coincidence: both correction endpoints
                // answer with the state AS OF TODAY. Here that is `lockedUser.AgreementCode`, the
                // live `users.agreement_code` cache, which by the writer's cache rule always mirrors
                // the row covering today. The profile PUT was changed to match (it used to echo the
                // values written). Consequence, intended: after a purely historical correction the
                // body does NOT reflect what the caller just sent — the written interval is on the
                // timeline and in the emitted events; the body is about today.
                if (result.IsNoOp)
                {
                    await tx.CommitAsync(ct);
                    context.Response.Headers.ETag = $"\"{lockedVersion}\"";
                    return Results.Ok(new UserAgreementCodeUpdatedResponse(
                        userId,
                        lockedUser.AgreementCode,
                        result.NewEffectiveFrom ?? request.EffectiveFrom,
                        result.NewEffectiveTo,
                        NoOp: true,
                        lockedVersion));
                }

                var covering = result.Covering;
                var newUsersVersion = result.UsersVersionAfter ?? (lockedVersion + 1);
                var writtenFrom = result.NewEffectiveFrom ?? request.EffectiveFrom;

                // user_agreement_codes_audit — action per the ROUTED case, inside the existing
                // 4-valued CHECK (no enum widening): B' in-place → UPDATED; C' split (open OR
                // history covering row) → SUPERSEDED; nothing closed (A / E / G / T) → CREATED.
                // version_before/after stay the agreement ROW's own version, this table's existing
                // contract; the CLIENT token's transition is narrated by the users_audit row below.
                var auditAction = result.Kind switch
                {
                    TemporalWriteKind.Updated => "UPDATED",
                    TemporalWriteKind.Superseded or TemporalWriteKind.Inserted => "SUPERSEDED",
                    _ => "CREATED",
                };
                var previousData = covering is null
                    ? null
                    : JsonSerializer.Serialize(new
                    {
                        userId,
                        agreementCode = covering.AgreementCode,
                        effectiveFrom = covering.EffectiveFrom.ToString("yyyy-MM-dd"),
                        effectiveTo = covering.EffectiveTo?.ToString("yyyy-MM-dd"),
                    });
                var newData = JsonSerializer.Serialize(new
                {
                    userId,
                    agreementCode = request.AgreementCode,
                    effectiveFrom = writtenFrom.ToString("yyyy-MM-dd"),
                    effectiveTo = result.NewEffectiveTo?.ToString("yyyy-MM-dd"),
                    // S141 / TASK-14104 — names this row as the write HR asked for, so the OQ-6
                    // carry-forward row that may follow it in the same transaction is
                    // distinguishable. See AgreementAuditSource.
                    source = AgreementAuditSource.AdminEdit,
                });
                await using (var agreementAuditCmd = new NpgsqlCommand(
                    """
                    INSERT INTO user_agreement_codes_audit (
                        assignment_id, user_id, action,
                        previous_data, new_data,
                        version_before, version_after,
                        actor_id, actor_role)
                    VALUES (
                        @assignmentId, @userId, @action,
                        @previousData::jsonb, @newData::jsonb,
                        @versionBefore, @versionAfter,
                        @actorId, @actorRole)
                    """, conn, tx))
                {
                    agreementAuditCmd.Parameters.AddWithValue("assignmentId", result.AssignmentId);
                    agreementAuditCmd.Parameters.AddWithValue("userId", userId);
                    agreementAuditCmd.Parameters.AddWithValue("action", auditAction);
                    agreementAuditCmd.Parameters.AddWithValue("previousData",
                        previousData is null ? (object)DBNull.Value : previousData);
                    agreementAuditCmd.Parameters.AddWithValue("newData", newData);
                    agreementAuditCmd.Parameters.AddWithValue("versionBefore",
                        covering is null ? (object)DBNull.Value : covering.Version);
                    agreementAuditCmd.Parameters.AddWithValue("versionAfter", result.Version);
                    agreementAuditCmd.Parameters.AddWithValue("actorId", actorId);
                    agreementAuditCmd.Parameters.AddWithValue("actorRole", actorRole);
                    await agreementAuditCmd.ExecuteNonQueryAsync(ct);
                }

                // users_audit — the writer's cache refresh IS a users-row write (ADR-018 D7 /
                // ADR-019 D8): it moved `users.version`, so the transition owes an audit row even
                // when the cached CODE itself is unchanged (a historical-only correction still
                // moves the token, and a stale users ETag must therefore 412 afterwards).
                // password_hash deliberately excluded — audit JSONB never carries credentials.
                var previousUserData = JsonSerializer.Serialize(new
                {
                    agreementCode = result.PreviousAgreementCodeCache ?? lockedUser.AgreementCode,
                    source = AgreementAuditSource.AdminEdit,
                });
                var newUserData = JsonSerializer.Serialize(new
                {
                    agreementCode = result.NewAgreementCodeCache ?? lockedUser.AgreementCode,
                    source = AgreementAuditSource.AdminEdit,
                });
                await using (var userAuditCmd = new NpgsqlCommand(
                    """
                    INSERT INTO users_audit (
                        user_id, action,
                        previous_data, new_data,
                        version_before, version_after,
                        actor_id, actor_role)
                    VALUES (
                        @userId, 'UPDATED',
                        @previousData::jsonb, @newData::jsonb,
                        @versionBefore, @versionAfter,
                        @actorId, @actorRole)
                    """, conn, tx))
                {
                    userAuditCmd.Parameters.AddWithValue("userId", userId);
                    userAuditCmd.Parameters.AddWithValue("previousData", previousUserData);
                    userAuditCmd.Parameters.AddWithValue("newData", newUserData);
                    userAuditCmd.Parameters.AddWithValue("versionBefore", result.UsersVersionBefore ?? lockedVersion);
                    userAuditCmd.Parameters.AddWithValue("versionAfter", newUsersVersion);
                    userAuditCmd.Parameters.AddWithValue("actorId", actorId);
                    userAuditCmd.Parameters.AddWithValue("actorRole", actorRole);
                    await userAuditCmd.ExecuteNonQueryAsync(ct);
                }

                // UserAgreementCodeChanged — the narrow signal, emitted on EVERY real write (the
                // preserved S33 contract), on the canonical user-{userId} stream. OldAgreementCode
                // is the COVERING row's code (what the requested date actually said before this
                // write), falling back to the locked users row only when nothing covered the date.
                // ADR-026 audit projection is TENANT_TARGETED — the org comes from the
                // TERMINATED-INCLUSIVE read, so a departed employee's correction still projects
                // into their home org.
                var agreementChangedEvent = new UserAgreementCodeChanged
                {
                    UserId = userId,
                    OldAgreementCode = covering?.AgreementCode ?? lockedUser.AgreementCode,
                    NewAgreementCode = request.AgreementCode,
                    EffectiveFrom = writtenFrom,
                    ActorId = actor.ActorId,
                    ActorRole = actor.ActorRole,
                    CorrelationId = actor.CorrelationId,
                };
                var changedOutboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, streamId, agreementChangedEvent, ct);
                var changedCtx = new AuditProjectionContext(
                    ActorId: actor.ActorId,
                    ActorPrimaryOrgId: actor.OrgId,
                    CorrelationId: actor.CorrelationId,
                    OccurredAt: new DateTimeOffset(agreementChangedEvent.OccurredAt),
                    ResolvedTargetOrgId: lockedUser.PrimaryOrgId);
                var changedRow = uacChangedMapper.Map(agreementChangedEvent, changedCtx);
                await auditRepo.InsertAsync(conn, tx, agreementChangedEvent.EventId, changedOutboxId, agreementChangedEvent.EventType, changedRow, changedCtx, ct);

                // UserAgreementCodeSuperseded — ADDITIONALLY when a row was actually CLOSED, in
                // both split shapes: `Superseded` = the covering row was the OPEN one (the classic
                // cross-day supersession; NewEffectiveTo null), `Inserted` = the covering row was
                // a HISTORY row (D8's insert-between; NewEffectiveTo says where the new row ends,
                // and the rows after it are untouched). Dual emission per the S25 precedent.
                if (result.Kind is TemporalWriteKind.Superseded or TemporalWriteKind.Inserted)
                {
                    var supersededEvent = new UserAgreementCodeSuperseded
                    {
                        PredecessorAssignmentId = covering!.AssignmentId,
                        NewAssignmentId = result.AssignmentId,
                        UserId = userId,
                        PredecessorEffectiveFrom = covering.EffectiveFrom,
                        PredecessorEffectiveTo = writtenFrom,
                        NewEffectiveFrom = writtenFrom,
                        NewEffectiveTo = result.NewEffectiveTo,
                        OldAgreementCode = covering.AgreementCode,
                        NewAgreementCode = request.AgreementCode,
                        VersionBefore = covering.Version,
                        VersionAfter = result.Version,
                        ActorId = actor.ActorId,
                        ActorRole = actor.ActorRole,
                        CorrelationId = actor.CorrelationId,
                    };
                    var supersededOutboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, streamId, supersededEvent, ct);
                    var supersededCtx = new AuditProjectionContext(
                        ActorId: actor.ActorId,
                        ActorPrimaryOrgId: actor.OrgId,
                        CorrelationId: actor.CorrelationId,
                        OccurredAt: new DateTimeOffset(supersededEvent.OccurredAt),
                        ResolvedTargetOrgId: lockedUser.PrimaryOrgId);
                    var supersededRow = uacSupersededMapper.Map(supersededEvent, supersededCtx);
                    await auditRepo.InsertAsync(conn, tx, supersededEvent.EventId, supersededOutboxId, supersededEvent.EventType, supersededRow, supersededCtx, ct);
                }

                // The HR diagnostic worklist (TASK-13803) — every already-EXPORTED month and every
                // settled holiday year the correction reaches back into, written in THIS tx with
                // its outbox event. Nothing recalculates automatically (ADR-013); the list is what
                // tells HR which months and years the correction made stale.
                //
                // The date rule here PREDICTS which months and settled years the correction reaches.
                // The code is also an input to the day's planned hours (the agreement's norm, ADR-032 D3),
                // so the quota use is re-derived below, after any carry-forward, and the settled years
                // whose rows that rewrote, with `used` withheld (owner Q3 = A), are REPORTED through the
                // third writer, WriteForSkippedSettledYearsAsync, under this same trigger (S150 P-4).
                var trigger = new WorklistTrigger(
                    WorklistTriggerKinds.AgreementCodeChange,
                    agreementChangedEvent.EventId,
                    writtenFrom,
                    actorId);
                await worklistRepo.WriteForExportedMonthsAsync(
                    conn, tx, userId, trigger, writtenFrom, result.NewEffectiveTo, ct);
                await worklistRepo.WriteForSettledYearsAsync(
                    conn, tx, userId, trigger, writtenFrom, result.NewEffectiveTo, ct);

                // ── S141 / TASK-14104 (owner ruling OQ-6 (a)) — carry into the scheduled change ──
                // Same question as on the users PUT, asked on the surface that exists for LEAVERS:
                // a correction made today ends where a scheduled code change begins, and on that day
                // the code reverts by itself. See ResolveAgreementCarryForwardTarget for the two
                // conditions, and ApplyAgreementCarryForwardAsync for what the second write owes.
                var agreementReach = new List<(DateOnly From, DateOnly? To)> { (writtenFrom, result.NewEffectiveTo) };
                var carryTarget = ResolveAgreementCarryForwardTarget(
                    request.CarryForwardToScheduledChange == true, result, today);
                if (carryTarget is { } carryFrom)
                {
                    // A second write with a first day of its own, so the code is asked for on that day too, on
                    // this transaction. Refused: the first write is rolled back with it. A planned row that already
                    // has the code is not written, and refuses nothing.
                    if (await userAgreementCodeRepo.WouldChangeAsync(conn, tx, userId, request.AgreementCode, carryFrom, ct)
                        && await AgreementCodeInForceCheck.RefusalAsync(
                            conn, tx, agreementConfigRepo, request.AgreementCode, carryFrom, today, ct) is { } plannedRefusal)
                    {
                        await tx.RollbackAsync(ct);
                        return plannedRefusal;
                    }

                    SaveUserAgreementCodeResult carry;
                    (newUsersVersion, carry) = await ApplyAgreementCarryForwardAsync(
                        conn, tx, userAgreementCodeRepo, worklistRepo, outbox, auditRepo,
                        uacChangedMapper, uacSupersededMapper,
                        userId, request.AgreementCode, carryFrom,
                        lockedUser.EmploymentStartDate, newUsersVersion,
                        lockedUser.AgreementCode, lockedUser.PrimaryOrgId, actor, ct);
                    if (!carry.IsNoOp)
                        agreementReach.Add((carry.NewEffectiveFrom ?? carryFrom, carry.NewEffectiveTo));
                }

                // ── S150 P-4 (R14; TASK-15004) — the quota use re-derived under the new code ──
                // Over the days the code now covers (the written row, and the scheduled row a carry-forward
                // rewrote), in this transaction, with one EntitlementBalanceRevalued per (type, year)
                // (AGREEMENT_CODE_CHANGE, pointing at this write's event). The dated resolver reads committed
                // history on its own connection and cannot see this transaction's rows, so the new code is
                // handed in for each day, and for a year start a balance row this creates is seeded from
                // (R-5a-16). A settled year's rows get their own days while its counted `used` stays frozen
                // and its pending figure is set (owner Q3 = A); those years are reported on HR's worklist.
                bool InAgreementReach(DateOnly day) =>
                    agreementReach.Any(r => day >= r.From && (r.To is null || day < r.To));
                var settledGroups = await quotaUseDeriver.RederiveIntervalAsync(
                    conn, tx, userId,
                    agreementReach.Min(r => r.From),
                    agreementReach.Any(r => r.To is null) ? null : agreementReach.Max(r => r.To),
                    inHand: (dated, day) => InAgreementReach(day) ? dated with { AgreementCode = request.AgreementCode } : dated,
                    fallbackOrgId: lockedUser.PrimaryOrgId,
                    liveAgreementCode: result.NewAgreementCodeCache ?? lockedUser.AgreementCode,
                    WorklistTriggerKinds.AgreementCodeChange, agreementChangedEvent.EventId, actor,
                    new AuditProjectionContext(
                        ActorId: actor.ActorId,
                        ActorPrimaryOrgId: actor.OrgId,
                        CorrelationId: actor.CorrelationId,
                        OccurredAt: DateTimeOffset.UtcNow,
                        ResolvedTargetOrgId: lockedUser.PrimaryOrgId),
                    ct,
                    agreementInHand: day => InAgreementReach(day) ? request.AgreementCode : null);
                await worklistRepo.WriteForSkippedSettledYearsAsync(conn, tx, userId, trigger, settledGroups, ct);

                await tx.CommitAsync(ct);

                // The ETag is the token after the LAST write this request performed — the
                // carry-forward's, when HR chose it. Handing back the first write's number would give
                // the client a value this same request has already superseded.
                context.Response.Headers.ETag = $"\"{newUsersVersion}\"";
                // S138 / TASK-13810 — the SHARED RESPONSE RULE (see the no-op branch above):
                // `NewAgreementCodeCache` is the code on the row covering TODAY, which the writer
                // just refreshed the cache from — never the requested code. Behaviour UNCHANGED by
                // TASK-13810; the profile PUT was brought to this same rule.
                return Results.Ok(new UserAgreementCodeUpdatedResponse(
                    userId,
                    result.NewAgreementCodeCache ?? lockedUser.AgreementCode,
                    writtenFrom,
                    result.NewEffectiveTo,
                    NoOp: false,
                    newUsersVersion));
            }
            catch (OptimisticConcurrencyException ex)
            {
                await tx.RollbackAsync(ct);
                return Results.Json(new
                {
                    error = "Concurrency precondition failed",
                    expectedVersion = ex.ExpectedVersion,
                    actualVersion = ex.ActualVersion,
                }, statusCode: 412);
            }
            catch
            {
                if (tx.Connection is not null)
                    await tx.RollbackAsync(ct);
                throw;
            }
        }).RequireAuthorization("HROrAbove")
        .Produces<UserAgreementCodeUpdatedResponse>(StatusCodes.Status200OK);

        // ═══════════════════════════════════════════
        // Role Assignment Endpoints
        // ═══════════════════════════════════════════

        // 6. GET /api/admin/users/{userId}/roles — List role assignments
        app.MapGet("/api/admin/users/{userId}/roles", async (
            string userId,
            UserRepository userRepo,
            RoleAssignmentRepository roleRepo,
            OrgScopeValidator scopeValidator,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // Look up the target user to get their org
            var targetUser = await userRepo.GetByIdAsync(userId, ct);
            if (targetUser is null)
                return Results.NotFound(new { error = "User not found" });

            // Validate actor scope covers user's org. S76 B1: HROrAbove policy → LocalHR floor.
            var (allowed, reason) = await scopeValidator.ValidateOrgAccessAsync(actor, targetUser.PrimaryOrgId, StatsTidRoles.LocalHR, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            var assignments = await roleRepo.GetByUserIdAsync(userId, ct);

            // S112 / TASK-11201 — named record (UserRoleAssignmentItem) replaces the anonymous
            // element shape; the response stays a BARE ARRAY (Produces<IEnumerable<T>> — the
            // collection-ness is load-bearing). BYTE-IDENTICAL wire JSON.
            var response = assignments.Select(a => new UserRoleAssignmentItem(
                a.AssignmentId,
                a.RoleId,
                a.OrgId,
                a.ScopeType,
                a.AssignedBy,
                a.AssignedAt,
                a.ExpiresAt));

            return Results.Ok(response);
        }).RequireAuthorization("HROrAbove")
        .Produces<IEnumerable<UserRoleAssignmentItem>>(StatusCodes.Status200OK); // BARE array — NOT an envelope

        // 7. POST /api/admin/roles/grant — Grant role assignment
        app.MapPost("/api/admin/roles/grant", async (
            GrantRoleRequest request,
            UserRepository userRepo,
            OrgScopeValidator scopeValidator,
            OrganizationRepository orgRepo,
            DbConnectionFactory dbFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<RoleAssignmentGranted> auditMapper,
            AuditProjectionRepository auditRepo,
            // S147 / TASK-14703 (R-31) — the departed-self guard's clock and log.
            TimeProvider timeProvider,
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // Validate scope type first — the shape gate below keys off ScopeType, not OrgId.
            // S93 / ADR-035 slice 2 (flat role-scope): ORG_AND_DESCENDANTS is dropped.
            if (request.ScopeType is not ("GLOBAL" or "ORG_ONLY"))
                return Results.BadRequest(new { error = "Invalid scopeType. Must be GLOBAL or ORG_ONLY" });

            // S85 / TASK-8501 (P7 privilege-escalation fix). Gate "global" on ScopeType, NOT
            // on `OrgId is null`. The pre-S85 guard keyed global-ness off OrgId, so a LocalAdmin
            // could grant {scopeType:'GLOBAL', orgId:'STY01'} — a non-null org let the
            // ValidateOrgAccessAsync branch admit it, yet RoleScope.CoversOrg treats ANY GLOBAL
            // scope as all-org access → effective global escalation. Now:
            //   (A) shape: GLOBAL ⟹ OrgId IS NULL + HasGlobalScope(actor); non-GLOBAL ⟹ OrgId
            //       non-null + the org-scope check.
            if (request.ScopeType == "GLOBAL")
            {
                if (request.OrgId is not null)
                    return Results.BadRequest(new { error = "A GLOBAL-scoped role assignment must not carry an orgId (org_id must be null)." });
                if (!HasGlobalScope(actor))
                    return Results.Json(new { error = "Access denied", reason = "Only GlobalAdmin can grant global-scoped roles" }, statusCode: 403);
            }
            else
            {
                if (request.OrgId is null)
                    return Results.BadRequest(new { error = "A non-GLOBAL-scoped role assignment requires an orgId." });
                // Validate actor scope covers target org. S76 B1: LocalAdminOrAbove policy → LocalAdmin floor.
                var (allowed, reason) = await scopeValidator.ValidateOrgAccessAsync(actor, request.OrgId, StatsTidRoles.LocalAdmin, ct);
                if (!allowed)
                    return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

                // S93 / ADR-035 slice 2 — OQ1 (Codex BLOCKER). An ORG_ONLY grant's org_id MUST
                // resolve to an ORGANISATION. A MAO is not an authority unit: a MAO-typed scope
                // confers org-STRUCTURE admin (it passes the create-under-MAO / MAO-update gates),
                // not inert roster reach. Reject it at grant.
                var targetOrg = await orgRepo.GetByIdAsync(request.OrgId, ct);
                if (targetOrg is null)
                    return Results.BadRequest(new { error = "Target org not found." });
                if (!string.Equals(targetOrg.OrgType, "ORGANISATION", StringComparison.Ordinal))
                    return Results.BadRequest(new { error = "A non-GLOBAL (ORG_ONLY) role assignment requires an Organisation org_id (a MAO is not a valid scope target)." });
            }

            // S85 / TASK-8501 (B) role↔scope coupling. AuthEndpoints.MapRoleIdToName maps an
            // inherently-global role_id (GLOBAL_ADMIN) → the JWT primary role (ActorRole), and the
            // GlobalAdminOnly policy checks the ROLE, not the scope. So a GLOBAL_ADMIN row with a
            // non-GLOBAL scope would still mint an effective GlobalAdmin on the holder's next login.
            // Require GLOBAL_ADMIN ⟹ ScopeType=='GLOBAL' + OrgId IS NULL + HasGlobalScope(actor).
            if (string.Equals(request.RoleId, "GLOBAL_ADMIN", StringComparison.OrdinalIgnoreCase))
            {
                if (request.ScopeType != "GLOBAL" || request.OrgId is not null)
                    return Results.BadRequest(new { error = "GLOBAL_ADMIN must be granted with scopeType=GLOBAL and no orgId." });
                if (!HasGlobalScope(actor))
                    return Results.Json(new { error = "Access denied", reason = "Only GlobalAdmin can grant the GLOBAL_ADMIN role" }, statusCode: 403);
            }

            // Validate target user exists
            var targetUser = await userRepo.GetByIdAsync(request.UserId, ct);
            if (targetUser is null)
                return Results.NotFound(new { error = "Target user not found" });

            // S147 / TASK-14703 (QUAL-230 T5a; R-31, census B2) — a departed admin cannot grant
            // THEMSELVES a role: the token keeps its claims until it expires (SEC-003), but the
            // role_assignments row would be a false authority record, and the record is what
            // auditability protects. This route checks the ORGANISATION (or GLOBAL), not the employee, so
            // the validator's clause never sees it; the guard is inline, after both scope branches and the
            // subject read, before any write. It reuses the active-only subject read (a DEACTIVATED self
            // has already answered 404 above). "Today" is read once, only when the identity matches.
            if (DepartedSubject.IsSelf(actor.ActorId, targetUser.UserId)
                && DepartedSubject.IsDeparted(targetUser, CopenhagenBusinessDate.Today(timeProvider)))
                return DepartedSelfRefusal(
                    loggerFactory.CreateLogger("StatsTid.Backend.Api.Endpoints.AdminEndpoints.RolesGrant"),
                    actor, "POST /api/admin/roles/grant");

            // Validate role ID is valid
            if (!RoleHierarchy.ContainsKey(request.RoleId))
                return Results.BadRequest(new { error = $"Invalid roleId. Must be one of: {string.Join(", ", RoleHierarchy.Keys)}" });

            // Validate privilege hierarchy: cannot grant a role with higher privilege than actor's own
            var actorLevel = GetActorHighestPrivilegeLevel(actor);
            var targetRoleLevel = RoleHierarchy[request.RoleId];
            if (targetRoleLevel < actorLevel)
                return Results.Json(new { error = "Access denied", reason = "Cannot grant a role with higher privilege than your own" }, statusCode: 403);

            // Insert role assignment + audit
            var assignmentId = Guid.NewGuid();
            var now = DateTime.UtcNow;

            await using var conn = dbFactory.Create();
            await conn.OpenAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(ct);

            try
            {
                // Insert role assignment
                await using var assignCmd = new NpgsqlCommand(
                    """
                    INSERT INTO role_assignments (assignment_id, user_id, role_id, org_id, scope_type, assigned_by, assigned_at, expires_at, is_active)
                    VALUES (@assignmentId, @userId, @roleId, @orgId, @scopeType, @assignedBy, @assignedAt, @expiresAt, TRUE)
                    """, conn, tx);
                assignCmd.Parameters.AddWithValue("assignmentId", assignmentId);
                assignCmd.Parameters.AddWithValue("userId", request.UserId);
                assignCmd.Parameters.AddWithValue("roleId", request.RoleId);
                assignCmd.Parameters.AddWithValue("orgId", (object?)request.OrgId ?? DBNull.Value);
                assignCmd.Parameters.AddWithValue("scopeType", request.ScopeType);
                assignCmd.Parameters.AddWithValue("assignedBy", actor.ActorId ?? "system");
                assignCmd.Parameters.AddWithValue("assignedAt", now);
                assignCmd.Parameters.AddWithValue("expiresAt", (object?)request.ExpiresAt ?? DBNull.Value);
                await assignCmd.ExecuteNonQueryAsync(ct);

                // Insert audit record. S85 / TASK-8501: aligned to the real role_assignment_audit
                // schema (init.sql:663) — audit_id is BIGSERIAL (auto), timestamp DEFAULT NOW()
                // (omit both); action 'GRANTED' (the CHECK vocabulary, not 'GRANT'); actor_id +
                // NOT-NULL actor_role columns (matching the users_audit idiom); details is JSONB
                // (a small object via ::jsonb, not a free-text string — the original 22P02 cause).
                var grantDetails = JsonSerializer.Serialize(new
                {
                    summary = $"Granted {request.RoleId} on {request.OrgId ?? "GLOBAL"} ({request.ScopeType}) to {request.UserId}",
                    roleId = request.RoleId,
                    orgId = request.OrgId,
                    scopeType = request.ScopeType,
                    userId = request.UserId,
                });
                await using var auditCmd = new NpgsqlCommand(
                    """
                    INSERT INTO role_assignment_audit (assignment_id, action, actor_id, actor_role, details)
                    VALUES (@assignmentId, 'GRANTED', @actorId, @actorRole, @details::jsonb)
                    """, conn, tx);
                auditCmd.Parameters.AddWithValue("assignmentId", assignmentId);
                auditCmd.Parameters.AddWithValue("actorId", actor.ActorId ?? "system");
                auditCmd.Parameters.AddWithValue("actorRole", actor.ActorRole ?? "unknown");
                auditCmd.Parameters.AddWithValue("details", grantDetails);
                await auditCmd.ExecuteNonQueryAsync(ct);

                // Emit domain event in-tx (BEFORE CommitAsync) so role_assignments
                // + role_assignment_audit + outbox commit atomically per ADR-018 D3
                // (S26 TASK-2605b narrower variant — existing tx already wraps state
                // + audit; only the emission moves inside).
                var @event = new RoleAssignmentGranted
                {
                    AssignmentId = assignmentId,
                    UserId = request.UserId,
                    RoleId = request.RoleId,
                    OrgId = request.OrgId,
                    ScopeType = request.ScopeType,
                    ActorId = actor.ActorId,
                    ActorRole = actor.ActorRole,
                    CorrelationId = actor.CorrelationId
                };
                // S44 TASK-4413: RoleAssignmentGranted cutover. Mapper requires
                // ResolvedTargetOrgId = user's primary_org_id (NOT in event payload —
                // event carries the scope OrgId distinct from user's primary org per
                // catalog L59). targetUser fetched at L1410 carries PrimaryOrgId.
                var grantOutboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"user-{request.UserId}", @event, ct);
                var grantAuditCtx = new AuditProjectionContext(
                    ActorId: actor.ActorId,
                    ActorPrimaryOrgId: actor.OrgId,
                    CorrelationId: actor.CorrelationId,
                    OccurredAt: new DateTimeOffset(@event.OccurredAt),
                    ResolvedTargetOrgId: targetUser.PrimaryOrgId);
                var grantAuditRow = auditMapper.Map(@event, grantAuditCtx);
                await auditRepo.InsertAsync(conn, tx, @event.EventId, grantOutboxId, @event.EventType, grantAuditRow, grantAuditCtx, ct);

                await tx.CommitAsync(ct);
            }
            catch
            {
                await tx.RollbackAsync(ct);
                throw;
            }

            // S112 / TASK-11201 — named record (RoleGrantResponse) replaces the anonymous shape;
            // BYTE-IDENTICAL wire JSON (same member names/order/nullability, camelCase Web default).
            return Results.Created($"/api/admin/users/{request.UserId}/roles", new RoleGrantResponse(
                assignmentId,
                request.UserId,
                request.RoleId,
                request.OrgId,
                request.ScopeType,
                actor.ActorId,
                now,
                request.ExpiresAt));
        }).RequireAuthorization("LocalAdminOrAbove")
        .Produces<RoleGrantResponse>(StatusCodes.Status201Created);

        // 8. POST /api/admin/roles/revoke — Revoke role assignment
        app.MapPost("/api/admin/roles/revoke", async (
            RevokeRoleRequest request,
            RoleAssignmentRepository roleRepo,
            UserRepository userRepo,
            OrgScopeValidator scopeValidator,
            DbConnectionFactory dbFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<RoleAssignmentRevoked> auditMapper,
            AuditProjectionRepository auditRepo,
            // S147 / TASK-14703 (R-31, F2) — the departed-self guard's clock and log.
            TimeProvider timeProvider,
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // Look up the assignment to revoke
            // We need to find the assignment by ID — read it directly via Npgsql
            await using var lookupConn = dbFactory.Create();
            await lookupConn.OpenAsync(ct);
            await using var lookupCmd = new NpgsqlCommand(
                "SELECT assignment_id, user_id, role_id, org_id, scope_type, assigned_by, assigned_at, expires_at, is_active FROM role_assignments WHERE assignment_id = @assignmentId",
                lookupConn);
            lookupCmd.Parameters.AddWithValue("assignmentId", request.AssignmentId);
            await using var reader = await lookupCmd.ExecuteReaderAsync(ct);

            if (!await reader.ReadAsync(ct))
                return Results.NotFound(new { error = "Role assignment not found" });

            var assignmentUserId = reader.GetString(reader.GetOrdinal("user_id"));
            var assignmentRoleId = reader.GetString(reader.GetOrdinal("role_id"));
            var assignmentOrgId = reader.IsDBNull(reader.GetOrdinal("org_id")) ? null : reader.GetString(reader.GetOrdinal("org_id"));
            var assignmentScopeType = reader.GetString(reader.GetOrdinal("scope_type"));
            var isActive = reader.GetBoolean(reader.GetOrdinal("is_active"));
            await reader.CloseAsync();
            await lookupConn.CloseAsync();

            if (!isActive)
                return Results.BadRequest(new { error = "Role assignment is already revoked" });

            // Validate actor scope covers the assignment's org. S76 B1: LocalAdminOrAbove policy → LocalAdmin floor.
            // S85 / TASK-8501: gate global-ness on the stored scope_type, NOT on `org_id is null`
            // (the shape CHECK keeps them equivalent, but keying on scope_type matches the grant
            // guard and is robust to any legacy/divergent row).
            if (assignmentScopeType == "GLOBAL")
            {
                // Revoking a GLOBAL scope — only GlobalAdmin
                if (!HasGlobalScope(actor))
                    return Results.Json(new { error = "Access denied", reason = "Only GlobalAdmin can revoke global-scoped roles" }, statusCode: 403);
            }
            else if (assignmentOrgId is not null)
            {
                var (allowed, reason) = await scopeValidator.ValidateOrgAccessAsync(actor, assignmentOrgId, StatsTidRoles.LocalAdmin, ct);
                if (!allowed)
                    return Results.Json(new { error = "Access denied", reason }, statusCode: 403);
            }
            else
            {
                // Defensive: a non-GLOBAL scope with a null org_id is a malformed row (the shape
                // CHECK forbids it). Refuse rather than silently admit a de-privileging operation.
                if (!HasGlobalScope(actor))
                    return Results.Json(new { error = "Access denied", reason = "Cannot determine org scope for this assignment" }, statusCode: 403);
            }

            // S147 / TASK-14703 (QUAL-230 T5a; R-31, census B3, F2 — the Codex cycle-5 WARNING) — a
            // departed admin cannot revoke an assignment of THEIR OWN. The request carries only the
            // assignment id, so the subject is the assignment's user (`assignmentUserId`), compared
            // Ordinal with the actor after the scope checks. This route reads no subject before it writes
            // (its only user read sits after the UPDATE, for the audit's target organisation), so on a
            // match the actor's record is read HERE, before the transaction, terminated-inclusive — a
            // DENY-ONLY read (inventoried on DepartedSubject): it can only refuse, and a self that cannot
            // be read at all is not refused here. A departed self (deactivated, or past their last day)
            // answers 403 and the assignment stays active. "Today" is read once, only on a match.
            if (DepartedSubject.IsSelf(actor.ActorId, assignmentUserId))
            {
                var self = await userRepo.GetByIdIncludingTerminatedAsync(assignmentUserId, ct);
                if (self is not null && DepartedSubject.IsDeparted(self, CopenhagenBusinessDate.Today(timeProvider)))
                    return DepartedSelfRefusal(
                        loggerFactory.CreateLogger("StatsTid.Backend.Api.Endpoints.AdminEndpoints.RolesRevoke"),
                        actor, "POST /api/admin/roles/revoke");
            }

            // Deactivate assignment + insert audit
            var now = DateTime.UtcNow;
            await using var conn = dbFactory.Create();
            await conn.OpenAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(ct);

            try
            {
                await using var deactivateCmd = new NpgsqlCommand(
                    "UPDATE role_assignments SET is_active = FALSE WHERE assignment_id = @assignmentId", conn, tx);
                deactivateCmd.Parameters.AddWithValue("assignmentId", request.AssignmentId);
                await deactivateCmd.ExecuteNonQueryAsync(ct);

                // Insert audit record. S85 / TASK-8501: aligned to the real role_assignment_audit
                // schema — action 'REVOKED' (CHECK vocabulary), actor_id + NOT-NULL actor_role,
                // details as JSONB (::jsonb), audit_id/timestamp auto. See the grant-path note.
                var revokeDetails = JsonSerializer.Serialize(new
                {
                    summary = $"Revoked {assignmentRoleId} from {assignmentUserId}"
                        + (request.Reason is not null ? $". Reason: {request.Reason}" : ""),
                    roleId = assignmentRoleId,
                    userId = assignmentUserId,
                    reason = request.Reason,
                });
                await using var auditCmd = new NpgsqlCommand(
                    """
                    INSERT INTO role_assignment_audit (assignment_id, action, actor_id, actor_role, details)
                    VALUES (@assignmentId, 'REVOKED', @actorId, @actorRole, @details::jsonb)
                    """, conn, tx);
                auditCmd.Parameters.AddWithValue("assignmentId", request.AssignmentId);
                auditCmd.Parameters.AddWithValue("actorId", actor.ActorId ?? "system");
                auditCmd.Parameters.AddWithValue("actorRole", actor.ActorRole ?? "unknown");
                auditCmd.Parameters.AddWithValue("details", revokeDetails);
                await auditCmd.ExecuteNonQueryAsync(ct);

                // Emit domain event in-tx (BEFORE CommitAsync) so role_assignments
                // + role_assignment_audit + outbox commit atomically per ADR-018 D3
                // (S26 TASK-2605b narrower variant — existing tx already wraps state
                // + audit; only the emission moves inside).
                var @event = new RoleAssignmentRevoked
                {
                    AssignmentId = request.AssignmentId,
                    UserId = assignmentUserId,
                    RoleId = assignmentRoleId,
                    Reason = request.Reason,
                    ActorId = actor.ActorId,
                    ActorRole = actor.ActorRole,
                    CorrelationId = actor.CorrelationId
                };
                // S44 TASK-4413: RoleAssignmentRevoked cutover. Mapper requires
                // ResolvedTargetOrgId = the affected user's primary_org_id (catalog
                // L59). Look up the user record now to obtain it (the original
                // assignment lookup at L1532 only carried user_id, not org).
                var revokeOutboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"user-{assignmentUserId}", @event, ct);
                var affectedUser = await userRepo.GetByIdAsync(conn, tx, assignmentUserId, ct);
                var revokeAuditCtx = new AuditProjectionContext(
                    ActorId: actor.ActorId,
                    ActorPrimaryOrgId: actor.OrgId,
                    CorrelationId: actor.CorrelationId,
                    OccurredAt: new DateTimeOffset(@event.OccurredAt),
                    ResolvedTargetOrgId: affectedUser?.PrimaryOrgId
                        ?? throw new InvalidOperationException(
                            $"RoleAssignmentRevoked: affected user {assignmentUserId} disappeared mid-revoke; cannot resolve primary_org_id for audit projection."));
                var revokeAuditRow = auditMapper.Map(@event, revokeAuditCtx);
                await auditRepo.InsertAsync(conn, tx, @event.EventId, revokeOutboxId, @event.EventType, revokeAuditRow, revokeAuditCtx, ct);

                await tx.CommitAsync(ct);
            }
            catch
            {
                await tx.RollbackAsync(ct);
                throw;
            }

            // S112 / TASK-11201 — named record (RoleRevokeResponse) replaces the anonymous shape;
            // BYTE-IDENTICAL wire JSON (same member names/order/nullability, camelCase Web default).
            return Results.Ok(new RoleRevokeResponse(
                request.AssignmentId,
                assignmentUserId,
                assignmentRoleId,
                true,
                actor.ActorId,
                now,
                request.Reason));
        }).RequireAuthorization("LocalAdminOrAbove")
        .Produces<RoleRevokeResponse>(StatusCodes.Status200OK);

        // ═══════════════════════════════════════════
        // S74-7404 R11a — GET /api/admin/reporting-lines/tree/{organisationId}/period-status
        //   Per-styrelse period-status projection for the redesigned Medarbejder-administration
        //   tree (FE Phases 2-3): each employee's last-closed-month status (OPEN/SUBMITTED/
        //   APPROVED) for the status badge + the per-manager pending count for the filter tiles.
        //   Read-only / additive. Scope: LocalAdminOrAbove + org-scope covers the tree root
        //   (mirrors the sibling GET .../tree/{organisationId}).
        // ═══════════════════════════════════════════
        app.MapGet("/api/admin/reporting-lines/tree/{organisationId}/period-status", async (
            string organisationId,
            ApprovalPeriodRepository approvalRepo,
            OrganizationRepository orgRepo,
            OrgScopeValidator scopeValidator,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // Scope must cover the tree-root org (same gate as the tree read). S76 B1:
            // LocalAdminOrAbove policy → LocalAdmin floor.
            var (allowed, reason) = await scopeValidator.ValidateOrgAccessAsync(actor, organisationId, StatsTidRoles.LocalAdmin, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            // Resolve the tree-root org → its materialized_path prefix (the styrelse subtree the
            // projection is scoped over).
            var treeRootOrg = await orgRepo.GetByIdAsync(organisationId, ct);
            if (treeRootOrg is null)
                return Results.NotFound(new { error = $"Organization {organisationId} not found" });

            var projection = await approvalRepo.GetPeriodStatusProjectionForTreeAsync(
                treeRootOrg.MaterializedPath, ct);

            // S115 / TASK-11501 — named envelope record (BYTE-IDENTICAL wire JSON: same member
            // names/order, camelCase Web default; dictionary keys pass through verbatim).
            return Results.Ok(new TreePeriodStatusResponse(
                Employees: projection.Employees.Select(e => new TreePeriodStatusEmployee(
                    EmployeeId: e.EmployeeId,
                    DisplayName: e.DisplayName,
                    Status: e.Status)).ToList(),
                PendingCountByManager: projection.PendingCountByManager));
        }).RequireAuthorization("LocalAdminOrAbove")
        .Produces<TreePeriodStatusResponse>(StatusCodes.Status200OK); // S115 / TASK-11501

        // ═══════════════════════════════════════════
        // S75-7500 (R1-R3) — GET /api/admin/reporting-lines/tree/{organisationId}/medarbejdere
        //   The consolidated medarbejder-roster read backing the redesigned Medarbejder-
        //   administration STRUCTURAL tree (FE Phase 2, tasks 7501/7502 consume this contract).
        //   Per active styrelse user: { employeeId, displayName, position,
        //   structuralApproverId (the RAW active PRIMARY edge — the TREE KEY, NO
        //   resolver), periodStatus (OPEN/SUBMITTED/APPROVED — the same last-closed-month rule as
        //   the period-status read), outgoingVikar (the person's OWN active manager_vikar row |
        //   null), isRoot, isOrphan (the R3 deterministic rule) } + the styrelse
        //   pendingCountByManager (the existing S74 gated tally, reused as-is). Read-only /
        //   additive. Scope: LocalAdminOrAbove + org-scope covers the tree root (mirrors the
        //   sibling GET .../tree/{organisationId} + .../period-status).
        // ═══════════════════════════════════════════
        app.MapGet("/api/admin/reporting-lines/tree/{organisationId}/medarbejdere", async (
            string organisationId,
            ApprovalPeriodRepository approvalRepo,
            OrganizationRepository orgRepo,
            OrgScopeValidator scopeValidator,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // Scope must cover the tree-root org (same gate as the tree + period-status reads).
            // S91 TASK-9102: tree-page roster opened to LocalHR — HROrAbove policy → LocalHR floor.
            // Org-scope containment unchanged (HR sees only its own org subtree's roster).
            var (allowed, reason) = await scopeValidator.ValidateOrgAccessAsync(actor, organisationId, StatsTidRoles.LocalHR, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            // Resolve the tree-root org → its materialized_path prefix (the styrelse subtree the
            // roster is scoped over).
            var treeRootOrg = await orgRepo.GetByIdAsync(organisationId, ct);
            if (treeRootOrg is null)
                return Results.NotFound(new { error = $"Organization {organisationId} not found" });

            var roster = await approvalRepo.GetMedarbejderRosterForTreeAsync(
                treeRootOrg.MaterializedPath, ct);

            // S111 / TASK-11101 — the prior anonymous shape is now the named RosterResponse record
            // (BYTE-IDENTICAL wire JSON: member order + nullability preserved), so .Produces<RosterResponse>
            // carries a real schema. The serialized response is unchanged (RosterEndpointContractTests pin it).
            return Results.Ok(new RosterResponse(
                Employees: roster.Employees.Select(e => new RosterEmployeeRow(
                    EmployeeId: e.EmployeeId,
                    DisplayName: e.DisplayName,
                    Position: e.Position,
                    StructuralApproverId: e.StructuralApproverId,
                    PeriodStatus: e.PeriodStatus,
                    OutgoingVikar: e.OutgoingVikar is null ? null : new RosterOutgoingVikar(
                        VikarUserId: e.OutgoingVikar.VikarUserId,
                        VikarDisplayName: e.OutgoingVikar.VikarDisplayName,
                        UntilDate: e.OutgoingVikar.UntilDate,
                        Reason: e.OutgoingVikar.Reason),
                    IsRoot: e.IsRoot,
                    IsOrphan: e.IsOrphan,
                    // S106 / TASK-10602 — the unit tag + the nullable reporting-line etag.
                    UnitId: e.UnitId,
                    UnitName: e.UnitName,
                    LeaderIds: e.LeaderIds,
                    PrimaryReportingLineVersion: e.PrimaryReportingLineVersion,
                    // S141 / TASK-14116 (B0, owner requirement) — the heads-up that a change is
                    // already dated ahead for this person. null = nothing scheduled. The roster
                    // already shows TODAY's position (wave 1); this says one is coming.
                    ScheduledChangeFrom: e.ScheduledChangeFrom)).ToList(),
                PendingCountByManager: roster.PendingCountByManager,
                // S140 / TASK-14004 (QUAL-163) — the past-deadline SUBSET of the tally above, so the
                // "efter frist" tile can state a number that actually means past deadline. The
                // existing pendingCountByManager keeps its meaning; this is additive.
                PendingPastDeadlineCountByManager: roster.PendingPastDeadlineCountByManager,
                // S106 / TASK-10602 — the DISPLAY-ONLY by-id name resolution (upward-ref +
                // cross-unit-leader chips), keyed by user_id.
                NameResolution: roster.NameResolution.ToDictionary(
                    kv => kv.Key,
                    kv => new RosterNameRef(
                        UserId: kv.Value.UserId,
                        DisplayName: kv.Value.DisplayName,
                        Position: kv.Value.Position,
                        UnitName: kv.Value.UnitName,
                        // S141 / TASK-14116 (B0) — the same marker on a referenced person's chip:
                        // it carries a job title, so it owes the same "a change is coming".
                        ScheduledChangeFrom: kv.Value.ScheduledChangeFrom))));
        }).RequireAuthorization("HROrAbove") // S91 TASK-9102: tree-page roster opened to LocalHR
        .Produces<RosterResponse>(StatusCodes.Status200OK); // S111 / TASK-11101

        // ═══════════════════════════════════════════
        // S74-7404 R11b — GET /api/admin/users/search — server-side person-search (the 2000+
        //   approver/person picker). Case-insensitive q on display_name/username; scope-filtered
        //   to the caller's RBAC org-scope; paginated (limit/offset, sane default+cap); excludes
        //   self + descendants server-side when excludeEmployeeId is supplied (the cycle-prevention
        //   mirror for the picker — a person cannot pick themselves or a subordinate as approver).
        //   Read-only. minRole LocalAdmin (admin surface). A REAL paginated DB query.
        //   S124 / TASK-12401 — plus the OPTIONAL `organisationId` narrowing (see the call below):
        //   an ADDITIONAL conjunct intersected with the RBAC scope, never a substitute for it.
        // ═══════════════════════════════════════════
        app.MapGet("/api/admin/users/search", async (
            string? q,
            string? excludeEmployeeId,
            string? organisationId,
            int? limit,
            int? offset,
            ApprovalPeriodRepository approvalRepo,
            ReportingLineRepository reportingLineRepo,
            OrgScopeValidator scopeValidator,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // Pagination: default 50, cap 200; offset >= 0.
            var pageLimit = Math.Clamp(limit ?? 50, 1, 200);
            var pageOffset = Math.Max(offset ?? 0, 0);

            // Scope filter: the accessible-org set (null = GLOBAL/unrestricted, [] = nobody).
            // S91 TASK-9102: tree-page picker opened to LocalHR — HROrAbove policy → LocalHR floor —
            // a mixed-role actor's below-HR scope covering org B must NOT widen the picker into B's
            // roster. Org-scope containment unchanged (the picker stays bounded to HR's own subtree).
            var accessibleOrgs = await scopeValidator.GetAccessibleOrgsAsync(actor, StatsTidRoles.LocalHR, ct);

            // Self + descendant exclusion (cycle-prevention mirror): reuse 7403's bounded
            // descendant walk via the new read-only GetDescendantIdsAsync sibling.
            var excluded = new HashSet<string>(StringComparer.Ordinal);
            if (!string.IsNullOrWhiteSpace(excludeEmployeeId))
            {
                excluded.Add(excludeEmployeeId);
                foreach (var d in await reportingLineRepo.GetDescendantIdsAsync(excludeEmployeeId, ct))
                    excluded.Add(d);
            }

            // S103 / TASK-10304 — the S97 optional enhed-id filter is retired with the legacy Enhed
            // tag tables (the search no longer joins them; the unit model returns in a later phase).
            //
            // S124 / TASK-12401 — the OPTIONAL `organisationId` narrowing. The approver/vikar
            // picker passes the SUBJECT's Organisation because ValidateSameOrganisationAsync
            // (ADR-027 D2, :1180) rejects any cross-Organisation edge — so an unscoped picker was
            // offering choices the server would always 400. It NARROWS ONLY: it is handed to the
            // repo ALONGSIDE `accessibleOrgs`, which still applies, so the two INTERSECT. A scoped
            // actor passing a FOREIGN org id therefore gets an empty page, never that org's
            // roster. Deliberately NOT validated against the accessible set + 403'd: a 403 here
            // would answer "does org X exist / am I scoped to it" for any id the caller cares to
            // probe, which is a worse disclosure than the empty result it replaces.
            var (items, total) = await approvalRepo.SearchPeopleAsync(
                q ?? string.Empty, accessibleOrgs, excluded, pageLimit, pageOffset, organisationId, ct);

            // S112 / TASK-11201 — named records (UserSearchResponse envelope + UserSearchItem rows)
            // replace the anonymous shapes; BYTE-IDENTICAL wire JSON (same member names/order,
            // camelCase Web default; { items, total, limit, offset } stays an ENVELOPE).
            return Results.Ok(new UserSearchResponse(
                items.Select(i => new UserSearchItem(
                    i.UserId,
                    i.DisplayName,
                    i.PrimaryOrgName)).ToList(),
                total,
                pageLimit,
                pageOffset));
        }).RequireAuthorization("HROrAbove") // S91 TASK-9102: tree-page picker opened to LocalHR
        .Produces<UserSearchResponse>(StatusCodes.Status200OK); // S112 / TASK-11201

        // ═══════════════════════════════════════════
        // S106 / TASK-10603 — GET /api/admin/search — the scoped units + people SEARCH read for the
        //   merged-admin overlay. Returns the design's TWO-section shape ({ units, people }) — each
        //   row carrying the node's full PATH (the breadcrumb). Server-side because the FE lazy-loads
        //   per Organisation and a client filter cannot see un-loaded people.
        //
        //   SCOPE (ADR-038 D5 / P7) — the SAME admission the existing users/search + the forest read
        //   use: the accessible-org set via GetAccessibleOrgsAsync(LocalHR) (null = GLOBAL/unrestricted,
        //   [] = nobody). UNITS are bounded by their immutable organisation_id ∈ that set — NO per-unit
        //   visibility predicate (a unit is searchable ONLY because its Organisation is admitted). PEOPLE
        //   are bounded by primary_org_id ∈ that set. A scoped HR gets NO cross-Organisation results.
        //   Both a matched unit's ancestor chain and a matched person's home-unit chain stay WITHIN that
        //   one accessible Organisation (units belong to exactly one org), so the in-memory PATH build
        //   leaks nothing. Paginated/capped per section (default 50 / cap 200), mirroring users/search.
        //   HROrAbove read floor (LocalHR floor enforced via the role-floored accessible-org set).
        // ═══════════════════════════════════════════
        app.MapGet("/api/admin/search", async (
            string? q,
            int? limit,
            int? offset,
            UnitRepository unitRepo,
            ApprovalPeriodRepository approvalRepo,
            OrganizationRepository orgRepo,
            OrgScopeValidator scopeValidator,
            CancellationToken ct,
            HttpContext context) =>
        {
            var actor = context.GetActorContext();

            // Pagination: default 50, cap 200 per section; offset >= 0 (the users/search convention).
            var pageLimit = Math.Clamp(limit ?? 50, 1, 200);
            var pageOffset = Math.Max(offset ?? 0, 0);

            // Scope: the accessible-org set (null = GLOBAL/unrestricted, [] = nobody). HROrAbove policy
            // → LocalHR floor (the SAME role-floored admission as users/search + the forest read) — a
            // mixed-role actor's below-HR scope covering org B must NOT widen the search into B.
            var accessibleOrgs = await scopeValidator.GetAccessibleOrgsAsync(actor, StatsTidRoles.LocalHR, ct);

            var term = q ?? string.Empty;

            // The two scope-bounded SQL reads (each capped + paginated). S110 / TASK-11002: the EXACT
            // per-section totals (computed by the matched→total→page CTE) are now SURFACED into the
            // response (unitsTotal/peopleTotal) so the overlay can show an honest "N flere" truncation
            // signal — a capped section is no longer mistaken for complete.
            var (unitHits, unitsTotal) = await unitRepo.SearchUnitsAsync(term, accessibleOrgs, pageLimit, pageOffset, ct);
            var (peopleHits, peopleTotal) = await approvalRepo.SearchPeopleForOverlayAsync(term, accessibleOrgs, pageLimit, pageOffset, ct);

            // Cheap in-memory lookups for the PATH build (units ≪ people; orgs are few) — exactly the
            // forest read's approach. The matched rows are ALREADY scope-filtered; a matched unit's
            // ancestors + a matched person's home-unit chain are in the SAME (accessible) Organisation,
            // so these global maps leak nothing (we only ever index by an admitted org/unit).
            var orgNames = (await orgRepo.GetAllAsync(ct))
                .ToDictionary(o => o.OrgId, o => o.OrgName, StringComparer.Ordinal);
            var unitsById = (await unitRepo.ListAllActiveAsync(ct))
                .ToDictionary(u => u.UnitId, u => u);

            string OrgName(string orgId) => orgNames.TryGetValue(orgId, out var n) ? n : orgId;

            // The ancestor chain of unit names from the unit identified by `startUnitId` UP to a
            // top-level unit, returned ROOT-first (top-level → … → the start unit). A depth backstop
            // guards against a malformed cycle (the cycle guard prevents real ones).
            List<string> UnitNameChain(Guid? startUnitId)
            {
                var chain = new List<string>();
                var pid = startUnitId;
                var guard = 0;
                while (pid is Guid p && unitsById.TryGetValue(p, out var u) && guard++ < 64)
                {
                    chain.Add(u.Name);
                    pid = u.ParentUnitId;
                }
                chain.Reverse();
                return chain;
            }

            // A unit's PATH excludes its OWN name (shown separately): [OrgName, ...ancestor unit names].
            var units = unitHits.Select(u =>
            {
                var path = new List<string> { OrgName(u.OrganisationId) };
                path.AddRange(UnitNameChain(u.ParentUnitId)); // ancestors above the unit
                return new UnitSearchResult(
                    UnitId: u.UnitId,
                    OrganisationId: u.OrganisationId,
                    Type: u.Type,
                    Name: u.Name,
                    Path: path);
            }).ToList();

            // A person's PATH is [OrgName, ...home-unit chain down to + including the home unit] (the
            // unit chain is their container; their displayName is the leaf). UnitName = the home-unit leaf.
            var people = peopleHits.Select(pp =>
            {
                var unitChain = UnitNameChain(pp.UnitId); // includes the home unit (if any)
                var path = new List<string> { OrgName(pp.PrimaryOrgId) };
                path.AddRange(unitChain);
                var unitName = pp.UnitId is Guid uid && unitsById.TryGetValue(uid, out var hu) ? hu.Name : null;
                return new PersonSearchResult(
                    UserId: pp.UserId,
                    // S107 / TASK-10704 — surface the person's primary Organisation id so the merged-admin
                    // FE filters search people by the Afgrænsning scope SET (NOT fragile path text). Already
                    // carried on OverlayPersonRow.PrimaryOrgId (the PATH build uses it); just propagate.
                    OrganisationId: pp.PrimaryOrgId,
                    DisplayName: pp.DisplayName,
                    Position: pp.Position,
                    UnitName: unitName,
                    Path: path,
                    // S141 / TASK-14116 (B0, owner requirement) — the search overlay is where HR
                    // picks a person to act on, so a hit with a change already dated ahead must say
                    // so. null = nothing scheduled. Carried from the same paged statement that
                    // produced the row, so the marker and the position always describe one moment.
                    ScheduledChangeFrom: pp.ScheduledChangeFrom);
            }).ToList();

            return Results.Ok(new SearchResponse(units, people, unitsTotal, peopleTotal));
        }).RequireAuthorization("HROrAbove")
        .Produces<SearchResponse>(StatusCodes.Status200OK); // S111 / TASK-11101 — two-section envelope

        return app;
    }

    // ── Helper Methods ──

    // S99/TASK-9900: server-side org-id generation for the name-only Create dialog.
    // Format: "ORG" + the first 8 hex chars of a GUID, uppercased (e.g. "ORG3F9A1C7D").
    // The id-generation POLICY lives in the backend (NOT the FE). 8 hex chars give ~4.3e9
    // of entropy → collisions are vanishingly rare; the create handler additionally
    // pre-checks existence and retries on a 23505 unique-violation. The owner can revisit
    // this format later (e.g. a sequence or a name-derived slug) without an FE change.
    private static string GenerateOrgId()
        => "ORG" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    /// <summary>
    /// S147 / TASK-14703 (QUAL-230 T5a; R-31, P-1) — the inline departed-self refusal for the routes
    /// in this file that reach a person without the validator's employee overloads (the users PUT, role
    /// grant, role revoke). The caller has already established that the actor IS the subject and that
    /// the subject has departed (<see cref="DepartedSubject"/>), BEFORE any write. One WARNING line names
    /// the clause and the route; the 403 body carries only the date-free reason (ADR-040 D7).
    /// </summary>
    private static IResult DepartedSelfRefusal(ILogger logger, ActorContext actor, string route)
    {
        logger.LogWarning(
            "Access denied ({Clause}): Actor={ActorId} Role={ActorRole} Route={Route} CorrelationId={CorrelationId}",
            DepartedSubject.ClauseName, actor.ActorId, actor.ActorRole, route, actor.CorrelationId);
        return Results.Json(new { error = "Access denied", reason = DepartedSubject.DenyReason }, statusCode: 403);
    }

    /// <summary>S148 P-26 — the clause name the self-change refusal's WARNING carries.</summary>
    internal const string SelfChangeClauseName = "self-change";

    /// <summary>S148 P-26 — the one date-free reason all four self-change refusals answer with.</summary>
    internal const string SelfChangeReason =
        "Own agreement code and employee profile cannot be modified; a second administrator must perform this change";

    /// <summary>
    /// S148 P-26 (A-18, NR-16; RES-003) — the 403 a writer answers when the actor changes their own
    /// pay inputs (agreement code, fraction, position, category) or closes their own profile: a
    /// second administrator performs such a change. Shared by the user edit, the dedicated
    /// agreement-code route, the profile PUT and the profile close, so the body and the WARNING are
    /// one. The caller rolls back first when inside a transaction.
    /// </summary>
    internal static IResult SelfChangeRefusal(ILogger logger, ActorContext actor, string route)
    {
        logger.LogWarning(
            "Access denied ({Clause}): Actor={ActorId} Role={ActorRole} Route={Route} CorrelationId={CorrelationId}",
            SelfChangeClauseName, actor.ActorId, actor.ActorRole, route, actor.CorrelationId);
        return Results.Json(new { error = "Access denied", reason = SelfChangeReason }, statusCode: 403);
    }

    private static bool HasGlobalScope(ActorContext actor)
    {
        if (actor.Scopes is null || actor.Scopes.Length == 0)
        {
            // Fallback: check if actor role is GlobalAdmin (for non-DB auth mode)
            return string.Equals(actor.ActorRole, StatsTidRoles.GlobalAdmin, StringComparison.Ordinal);
        }

        // S76 / TASK-7600 B3: a GLOBAL scope only admits a GlobalAdmin operation if the scope
        // ITSELF carries GlobalAdmin role. Pre-fix this returned true for ANY GLOBAL scope
        // regardless of role — the mixed-role leak class (a non-admin GLOBAL scope, e.g.
        // GLOBAL+LocalLeader, would pass the GlobalAdmin-only gates this helper guards:
        // top-level org create, global role grant/revoke). The no-scopes fallback above is
        // already role-correct (checks ActorRole == GlobalAdmin).
        return actor.Scopes.Any(s =>
            s.ScopeType == "GLOBAL" && StatsTidRoles.IsAtLeast(s.Role, StatsTidRoles.GlobalAdmin));
    }

    private static int GetActorHighestPrivilegeLevel(ActorContext actor)
    {
        // Check explicit role first
        var roleLevel = StatsTidRoles.GetHierarchyLevel(actor.ActorRole ?? StatsTidRoles.Employee);

        // Check scopes for any higher-privilege role
        if (actor.Scopes is { Length: > 0 })
        {
            foreach (var scope in actor.Scopes)
            {
                var scopeLevel = StatsTidRoles.GetHierarchyLevel(scope.Role);
                if (scopeLevel < roleLevel)
                    roleLevel = scopeLevel;
            }
        }

        return roleLevel;
    }

    // S101/TASK-10101: named record (OrgListItem) replaces the anonymous shape — BYTE-IDENTICAL
    // wire JSON (camelCase via JsonSerializerDefaults.Web). The members mirror the prior anonymous
    // fields exactly. okVersion is the S76b additive read field (the unified-editor create flow
    // needs CreateUserRequest.OkVersion; consumers ignore unknown fields).
    private static OrgListItem MapOrgResponse(StatsTid.SharedKernel.Models.Organization org) => new(
        OrgId: org.OrgId,
        OrgName: org.OrgName,
        OrgType: org.OrgType,
        ParentOrgId: org.ParentOrgId,
        MaterializedPath: org.MaterializedPath,
        AgreementCode: org.AgreementCode,
        OkVersion: org.OkVersion);

    /// <summary>The 400 for an OK version the resolver has no period for, or <c>null</c> for a known one.</summary>
    private static IResult? OkVersionRefusal(string? okVersion)
    {
        if (okVersion is not null && OkVersionResolver.IsKnown(okVersion))
            return null;
        return Results.BadRequest(new
        {
            error = "ok_version_unknown",
            message = string.IsNullOrWhiteSpace(okVersion)
                ? "Angiv en OK-version."
                : $"OK-versionen {okVersion} findes ikke.",
        });
    }

    /// <summary>An e-mail as it is stored: blank is no e-mail (null), anything else is trimmed.</summary>
    private static string? NormaliseEmail(string? email) =>
        string.IsNullOrWhiteSpace(email) ? null : email.Trim();

    // ── Request DTOs (co-located) ──

    private sealed class CreateOrganizationRequest
    {
        // S99/TASK-9900: OrgId/AgreementCode/OkVersion are OPTIONAL so the redesigned
        // Organisation page's name-only Create dialog (per design_handoff_organisation)
        // works. The backend generates a stable OrgId and defaults the (vestigial)
        // agreement/ok when these are null/blank. An explicit value still works
        // (backward-compatible). OrgName + OrgType remain required; ParentOrgId follows
        // the existing MAO-root / ORGANISATION-needs-MAO-parent validation.
        public string? OrgId { get; init; }
        public required string OrgName { get; init; }
        public required string OrgType { get; init; }
        public string? ParentOrgId { get; init; }
        public string? AgreementCode { get; init; }
        public string? OkVersion { get; init; }
    }

    private sealed class UpdateOrganizationRequest
    {
        public string? OrgName { get; init; }
        public string? AgreementCode { get; init; }
        public string? OkVersion { get; init; }
    }

    // S98 / ADR-035 — org re-parent request. The target MUST be an active MAO (validated in-handler);
    // the moved org MUST be an ORGANISATION (a MAO is a root). NO version/If-Match (no version column).
    private sealed class MoveOrganizationRequest
    {
        public required string NewParentOrgId { get; init; }
    }

    private sealed class CreateUserRequest
    {
        public required string UserId { get; init; }
        public required string Username { get; init; }
        public required string Password { get; init; }
        public required string DisplayName { get; init; }
        public string? Email { get; init; }
        public required string PrimaryOrgId { get; init; }
        // Optional on the wire so that a left-out code reaches the handler, which refuses it in words.
        public string? AgreementCode { get; init; }
        public required string OkVersion { get; init; }

        // S136 / ADR-040 — OPTIONAL hire date (the wire contract is unchanged since S136).
        // S137 / TASK-13708 (owner ruling 2026-09-02): omitted ⇒ the handler DEFAULTS
        // users.employment_start_date to the first profile row's effective_from (today) —
        // "unknown hire date" means "hired today" — so a new hire's creation month is
        // plannable by construction (an EmploymentStarted edge, not an unexplained profile
        // boundary). The audit CREATED row records that the date was defaulted. Seeded/legacy
        // NULLs keep ADR-040 D2's "unbounded past" meaning; this path no longer writes NULL.
        // No end date exists at create, so no cross-field ordering guard applies here.
        public DateOnly? EmploymentStartDate { get; init; }

        // S74 R9 — OPTIONAL atomic create+assign. When supplied, the create tx ALSO creates the
        // new person's PRIMARY reporting line under this approver (same tree, cycle-guarded),
        // emitting ReportingLineAssigned + a reporting_line_audit row — all in the SAME tx, so a
        // person is never left an orphan via the admin create path (the FE always supplies it per
        // OQ-2a). Omitted ⇒ behaviour unchanged (no reporting line).
        public string? ApproverId { get; init; }
    }

    private sealed class UpdateUserRequest
    {
        public string? DisplayName { get; init; }
        public string? Email { get; init; }
        public string? PrimaryOrgId { get; init; }
        public string? AgreementCode { get; init; }
        /// <summary>
        /// S34 / TASK-3407 (ADR-023 D2 option (b)) — required.
        /// <b>S141 / TASK-14104 — THE FUTURE-DATE REFUSAL IS LIFTED. Any date is now legal here:</b>
        /// past (backdating, since S138 / TASK-13802), today, and — new in S141, ADR-040 Increment 4 —
        /// a date AHEAD, so HR can schedule a change. The pre-S138 rule was the ADR-023 D8
        /// same-day-only narrowing; the pre-S141 rule was "nothing later than today".
        /// <para>
        /// This sentence said the opposite until S141 caught it, and it is worth recording why the
        /// correction was late: the sprint plan named TWO doc comments to fix on this change and
        /// there were THREE. The third was found by the frontend agent building the date picker,
        /// reading this field to learn what it was allowed to send — which is exactly the reader a
        /// stale contract comment misleads, and exactly the reader least able to tell that the
        /// handler eleven hundred lines above now says the opposite.
        /// </para>
        /// <b>S142 / TASK-14202 — "today" on the SERVER is now the Europe/Copenhagen calendar day</b>
        /// (still read from the injected <see cref="TimeProvider"/>, as since S139 / TASK-13907, rather
        /// than <c>DateTime.UtcNow</c>). The deferral this comment used to record — "the owner has ruled
        /// that business dates should move to the Danish calendar day … deferred to its own work" — IS
        /// this sprint; the handler's server-side dates have moved. <b>The frontend half has moved too,
        /// in TASK-14209 — both calendars now agree.</b> The client sends a date derived from
        /// <c>copenhagenToday()</c> (<c>frontend/src/lib/copenhagenDate.ts</c>); the raw
        /// <c>new Date().toISOString().slice(0,10)</c> extraction it used to use is gone from the
        /// frontend's production code entirely. **If you need "today" when calling this endpoint, use
        /// that helper — never `toISOString()`, and never the browser's own day. Both are different
        /// wrong calendars.**
        ///
        /// <para><i>This paragraph was written in wave 1, was true then, and was still asserting the
        /// frontend sent UTC three waves after it stopped. It is corrected here because THIS is the
        /// field a frontend author reads to learn what they may send — the same reader class the
        /// paragraph above records being misled by a stale contract comment. A comment that describes
        /// a mid-sprint state and is never revisited becomes a false instruction the moment the sprint
        /// moves past it.</i></para>
        /// <para>
        /// On the agreement-code path nothing COMPARES the supplied date to the server's today any more
        /// (the refusal was lifted in S141 / TASK-14104). <b>A transfer does (S148 C-13).</b> When
        /// <c>PrimaryOrgId</c> changes the user's organisation, this is also the transfer's date (one
        /// request, one date): omitted (the type's default, <c>0001-01-01</c>) means today; a date after
        /// the server's today answers 400 <c>EFFECTIVE_FROM_NOT_TODAY_OR_PAST</c>, and a date before the
        /// start of the user's current organisation row answers 400 <c>BEFORE_CURRENT_ORGANISATION</c>.
        /// So a client that sends a date with a transfer must name the Copenhagen day.
        /// </para>
        /// drives ADR-020 D2 3-case routing in
        /// <c>UserAgreementCodeRepository.SupersedeAndCreateAsync</c> when
        /// <c>AgreementCode</c> mutates against an existing live row (Case B
        /// same-day in-place vs Case C cross-day supersession against a seeder-
        /// backfilled <c>'0001-01-01'</c> predecessor).
        /// </summary>
        public DateOnly EffectiveFrom { get; init; }
        /// <summary>
        /// S52 / ADR-027 deferred item — optional. When explicitly set to <c>false</c>
        /// on a currently-active user, the handler emits
        /// <see cref="ReportingLineManagerDeactivated"/> events for each active
        /// reporting line where the user is the manager.
        /// </summary>
        public bool? IsActive { get; init; }

        /// <summary>
        /// S141 / TASK-14104 (owner ruling OQ-6 (a)) — OPTIONAL. HR's answer to "what did you mean
        /// by today?" when a change to the AGREEMENT CODE is already scheduled ahead.
        ///
        /// <para>
        /// <b>Plain language.</b> HR corrects someone's agreement code today; a code change is
        /// already dated for 1 November. Does the correction apply UNTIL that change (and then
        /// revert), or should it carry into the scheduled change as well? Only HR can answer, so the
        /// drawer asks and sends the answer here. <c>true</c> = carry it forward; <c>null</c> or
        /// <c>false</c> = apply until the scheduled change only.
        /// </para>
        ///
        /// <para>
        /// <b>Why the default is "do not carry".</b> Absent means the client did not know about the
        /// prompt — an older frontend, a script, a test. The safe reading of silence is the pre-S141
        /// behaviour, which is incomplete but never destructive. Defaulting the other way would let a
        /// client that never asked HR anything overwrite a colleague's scheduled decision. It is
        /// ignored unless the write is actually truncated by a row starting after today, so a client
        /// may set it without reasoning about the timeline.
        /// </para>
        /// </summary>
        public bool? CarryForwardToScheduledChange { get; init; }

        /// <summary>
        /// S104 / ADR-038 D8 (Enhedsspor) — the target structural unit on a CROSS-Organisation
        /// transfer (interpreted ONLY when <see cref="PrimaryOrgId"/> changes — a same-Organisation
        /// unit-change goes through <c>PUT /api/admin/users/{id}/unit</c>, TASK-10403). On a transfer
        /// the user's old <c>unit_id</c> (in the OLD Organisation) is always reset: <c>null</c> homes
        /// them directly at the new Organisation; a non-null unit must be ACTIVE + belong to the NEW
        /// <see cref="PrimaryOrgId"/>. The derived <c>primary_org_id</c> equals the new Organisation
        /// either way.
        /// </summary>
        public Guid? UnitId { get; init; }
    }

    private sealed class GrantRoleRequest
    {
        public required string UserId { get; init; }
        public required string RoleId { get; init; }
        public string? OrgId { get; init; }
        public required string ScopeType { get; init; }
        public DateTime? ExpiresAt { get; init; }
    }

    private sealed class RevokeRoleRequest
    {
        public required Guid AssignmentId { get; init; }
        public string? Reason { get; init; }
    }

    // ════════════════════════════════════════════════════════════════════════════════
    //  S141 / TASK-14104 (owner ruling OQ-6 (a)) — the agreement-code carry-forward
    // ════════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Decide whether an agreement-code write should carry into the change already SCHEDULED after
    /// it, and if so, name the day that change begins.
    ///
    /// <para>
    /// <b>The problem this answers, in plain language.</b> HR corrects someone's agreement code
    /// today while a code change is already dated for 1 November. The correction becomes a row that
    /// ENDS on 1 November, so on that date the code silently reverts — and the agreement code is the
    /// key the payroll wage-type mapping is resolved under (ADR-020), so the reversion is not
    /// cosmetic. Nobody chose it and no screen showed it. Owner ruling OQ-6 (a): ask HR which they
    /// meant, and act on the answer.
    /// </para>
    ///
    /// <para>
    /// <b>Two conditions, both necessary.</b> HR must have asked (the request field — silence means
    /// the safe, pre-S141 reading), AND the write must actually have been truncated by a row that
    /// starts strictly AFTER today. The second is what separates a SCHEDULED change, which has not
    /// happened yet and can legitimately be rewritten, from ordinary closed HISTORY, which a
    /// backdated insert-between also truncates against and which carrying into would silently
    /// rewrite the past. OQ-6 never contemplated that and nobody asked for it.
    /// </para>
    ///
    /// <para>
    /// <b>Which "today" (S142 / TASK-14202).</b> <paramref name="today"/> is the EUROPE/COPENHAGEN
    /// calendar day, passed in by both calling handlers (this function reads no clock — PAT-025). It
    /// has to be the Danish day: the question "does a row start strictly after today?" is asked about
    /// a change HR scheduled on a Danish calendar, so answering it on the UTC day flips the verdict
    /// for the hour or two each night when the two disagree — turning a scheduled change into
    /// history, or the reverse.
    /// </para>
    /// </summary>
    private static DateOnly? ResolveAgreementCarryForwardTarget(
        bool requested, SaveUserAgreementCodeResult write, DateOnly today)
        => requested && !write.IsNoOp && write.NewEffectiveTo is { } boundary && boundary > today
            ? boundary
            : null;

    /// <summary>
    /// Perform the OQ-6 carry-forward: a SECOND routed agreement-code write, dated at the scheduled
    /// change's own start, so the code HR just set also governs the period that change opens.
    ///
    /// <para>
    /// <b>Why a second routed write and not a new repository method.</b> Nothing about this is new
    /// behaviour — it is a second use of the existing dated writer, landing on its in-place-edit case
    /// because the date is exactly where the scheduled row starts. Building a bespoke method would
    /// have created a second place for the routing, the cache rule and the token bump to be got
    /// subtly wrong.
    /// </para>
    ///
    /// <para>
    /// <b>Why it owes a FULL set of records.</b> It is a state-changing write like any other, so
    /// ADR-018 D3 gives it its event in the same transaction, ADR-026 its audit-projection row, and
    /// ADR-013 its HR worklist rows for the exported months and settled years its interval touches.
    /// Writing it "lightly" would have produced a timeline row nobody could explain.
    /// </para>
    ///
    /// <para>
    /// <b>Why the token moves again — and why that is not a breach of the one-bump rule.</b> That
    /// rule exists so TWO PARTIES cannot both bump for ONE logical write (the endpoint's own
    /// <c>UPDATE users</c> and the repository's cache refresh). Here there are genuinely two writes,
    /// so there are two transitions and two <c>users_audit</c> rows — the invariant worth keeping is
    /// "every token transition has an audit row", which a single spanning row would break. What the
    /// caller MUST do is stamp the LAST token as the ETag: hand back the first write's number and the
    /// client's very next save 412s against a bump this same request performed.
    /// </para>
    /// </summary>
    /// <returns>The <c>users.version</c> after this write, or <paramref name="tokenBefore"/>
    /// unchanged when the carry-forward turned out to be a no-op (HR asked to propagate a code the
    /// scheduled row already carries — nothing written, nothing to record); and the routed write's
    /// result, whose interval the caller's quota-use re-derivation covers (S150 P-4).</returns>
    private static async Task<(long TokenAfter, SaveUserAgreementCodeResult Carry)> ApplyAgreementCarryForwardAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        UserAgreementCodeRepository userAgreementCodeRepo,
        HrBackdateWorklistRepository worklistRepo,
        IOutboxEnqueue outbox,
        AuditProjectionRepository auditRepo,
        IAuditProjectionMapper<UserAgreementCodeChanged> uacChangedMapper,
        IAuditProjectionMapper<UserAgreementCodeSuperseded> uacSupersededMapper,
        string userId,
        string agreementCode,
        DateOnly carryFrom,
        DateOnly? employmentStartDate,
        long tokenBefore,
        string fallbackAgreementCode,
        string targetOrgId,
        ActorContext actor,
        CancellationToken ct)
    {
        var actorId = actor.ActorId ?? "unknown";
        var actorRole = actor.ActorRole ?? "unknown";
        var streamId = $"user-{userId}";

        // `expectedVersion: null` on purpose, and for a sharper reason than on the first write: the
        // repository's own optimistic check is against the AGREEMENT ROW's internal version, which no
        // client holds and which this handler has not re-read since the first write reshaped the
        // timeline. Asserting a number we have not observed would be a guess dressed as a guard. The
        // client's precondition was enforced once, against `users.version`, under the users FOR
        // UPDATE lock; the writer holds the timeline lock for the rest.
        var carry = await userAgreementCodeRepo.SupersedeAndCreateAsync(
            conn, tx,
            new UserAgreementCodeSupersedeRequest(
                UserId: userId,
                AgreementCode: agreementCode,
                EffectiveFrom: carryFrom,
                EmploymentStartDate: employmentStartDate),
            expectedVersion: null,
            ct);

        // HR asked to propagate a code the scheduled row already carries. Nothing was written, so
        // nothing is audited and the token has not moved. Recording it would manufacture an audit row
        // describing a change that did not happen.
        if (carry.IsNoOp)
            return (tokenBefore, carry);

        var covering = carry.Covering;
        var tokenAfter = carry.UsersVersionAfter ?? tokenBefore;
        var writtenFrom = carry.NewEffectiveFrom ?? carryFrom;

        // user_agreement_codes_audit — action per the ROUTED case, inside the existing 4-valued
        // CHECK. In practice this is UPDATED (the date is exactly where the scheduled row starts, so
        // the router edits it in place), but the switch is total rather than assumed: an assumption
        // about routing that silently stops holding is how a wrong audit action ships.
        // version_before/after stay the agreement ROW's own version — this table's existing contract;
        // the CLIENT token's transition is narrated by the users_audit row below.
        var auditAction = carry.Kind switch
        {
            TemporalWriteKind.Updated => "UPDATED",
            TemporalWriteKind.Superseded or TemporalWriteKind.Inserted => "SUPERSEDED",
            _ => "CREATED",
        };
        var previousData = covering is null
            ? null
            : JsonSerializer.Serialize(new
            {
                userId,
                agreementCode = covering.AgreementCode,
                effectiveFrom = covering.EffectiveFrom.ToString("yyyy-MM-dd"),
                effectiveTo = covering.EffectiveTo?.ToString("yyyy-MM-dd"),
            });
        var newData = JsonSerializer.Serialize(new
        {
            userId,
            agreementCode,
            effectiveFrom = writtenFrom.ToString("yyyy-MM-dd"),
            effectiveTo = carry.NewEffectiveTo?.ToString("yyyy-MM-dd"),
            // The discriminator that tells this row apart from the primary write's row: same actor,
            // same instant, same action, different cause. One is what HR typed; the other is what
            // owner ruling OQ-6 then did with it.
            source = AgreementAuditSource.ScheduledCarryForward,
        });
        await using (var agreementAuditCmd = new NpgsqlCommand(
            """
            INSERT INTO user_agreement_codes_audit (
                assignment_id, user_id, action,
                previous_data, new_data,
                version_before, version_after,
                actor_id, actor_role)
            VALUES (
                @assignmentId, @userId, @action,
                @previousData::jsonb, @newData::jsonb,
                @versionBefore, @versionAfter,
                @actorId, @actorRole)
            """, conn, tx))
        {
            agreementAuditCmd.Parameters.AddWithValue("assignmentId", carry.AssignmentId);
            agreementAuditCmd.Parameters.AddWithValue("userId", userId);
            agreementAuditCmd.Parameters.AddWithValue("action", auditAction);
            agreementAuditCmd.Parameters.AddWithValue("previousData",
                previousData is null ? (object)DBNull.Value : previousData);
            agreementAuditCmd.Parameters.AddWithValue("newData", newData);
            agreementAuditCmd.Parameters.AddWithValue("versionBefore",
                covering is null ? (object)DBNull.Value : covering.Version);
            agreementAuditCmd.Parameters.AddWithValue("versionAfter", carry.Version);
            agreementAuditCmd.Parameters.AddWithValue("actorId", actorId);
            agreementAuditCmd.Parameters.AddWithValue("actorRole", actorRole);
            await agreementAuditCmd.ExecuteNonQueryAsync(ct);
        }

        // users_audit — the writer's cache refresh IS a users-row write (ADR-018 D7 / ADR-019 D8):
        // it moved `users.version`, so the transition owes its own audit row. Note the cached CODE
        // is typically UNCHANGED here: the cache follows the row covering TODAY, and this write
        // touches a FUTURE row. That is the correct behaviour and exactly why the `source` field
        // matters — without it an auditor sees a token transition with identical before- and
        // after-images and no explanation. password_hash deliberately excluded: audit JSONB never
        // carries credentials.
        var previousUserData = JsonSerializer.Serialize(new
        {
            agreementCode = carry.PreviousAgreementCodeCache ?? fallbackAgreementCode,
            source = AgreementAuditSource.ScheduledCarryForward,
        });
        var newUserData = JsonSerializer.Serialize(new
        {
            agreementCode = carry.NewAgreementCodeCache ?? fallbackAgreementCode,
            source = AgreementAuditSource.ScheduledCarryForward,
        });
        await using (var userAuditCmd = new NpgsqlCommand(
            """
            INSERT INTO users_audit (
                user_id, action,
                previous_data, new_data,
                version_before, version_after,
                actor_id, actor_role)
            VALUES (
                @userId, 'UPDATED',
                @previousData::jsonb, @newData::jsonb,
                @versionBefore, @versionAfter,
                @actorId, @actorRole)
            """, conn, tx))
        {
            userAuditCmd.Parameters.AddWithValue("userId", userId);
            userAuditCmd.Parameters.AddWithValue("previousData", previousUserData);
            userAuditCmd.Parameters.AddWithValue("newData", newUserData);
            userAuditCmd.Parameters.AddWithValue("versionBefore", carry.UsersVersionBefore ?? tokenBefore);
            userAuditCmd.Parameters.AddWithValue("versionAfter", tokenAfter);
            userAuditCmd.Parameters.AddWithValue("actorId", actorId);
            userAuditCmd.Parameters.AddWithValue("actorRole", actorRole);
            await userAuditCmd.ExecuteNonQueryAsync(ct);
        }

        // UserAgreementCodeChanged — the narrow signal, on the canonical user-{userId} stream,
        // emitted on every real write (the preserved S33 contract). OldAgreementCode is the COVERING
        // row's code: what the scheduled period was going to say before HR carried the correction
        // into it.
        var changedEvent = new UserAgreementCodeChanged
        {
            UserId = userId,
            OldAgreementCode = covering?.AgreementCode ?? fallbackAgreementCode,
            NewAgreementCode = agreementCode,
            EffectiveFrom = writtenFrom,
            ActorId = actor.ActorId,
            ActorRole = actor.ActorRole,
            CorrelationId = actor.CorrelationId,
        };
        var changedOutboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, streamId, changedEvent, ct);
        var changedCtx = new AuditProjectionContext(
            ActorId: actor.ActorId,
            ActorPrimaryOrgId: actor.OrgId,
            CorrelationId: actor.CorrelationId,
            OccurredAt: new DateTimeOffset(changedEvent.OccurredAt),
            ResolvedTargetOrgId: targetOrgId);
        var changedRow = uacChangedMapper.Map(changedEvent, changedCtx);
        await auditRepo.InsertAsync(conn, tx, changedEvent.EventId, changedOutboxId, changedEvent.EventType, changedRow, changedCtx, ct);

        // UserAgreementCodeSuperseded — ADDITIONALLY when a row was actually CLOSED (dual emission
        // per the S25 publish-supersession precedent). Unusual on this path but mapped rather than
        // assumed away, for the same reason the action switch above is total.
        if (carry.Kind is TemporalWriteKind.Superseded or TemporalWriteKind.Inserted)
        {
            var supersededEvent = new UserAgreementCodeSuperseded
            {
                PredecessorAssignmentId = covering!.AssignmentId,
                NewAssignmentId = carry.AssignmentId,
                UserId = userId,
                PredecessorEffectiveFrom = covering.EffectiveFrom,
                PredecessorEffectiveTo = writtenFrom,
                NewEffectiveFrom = writtenFrom,
                NewEffectiveTo = carry.NewEffectiveTo,
                OldAgreementCode = covering.AgreementCode,
                NewAgreementCode = agreementCode,
                VersionBefore = covering.Version,
                VersionAfter = carry.Version,
                ActorId = actor.ActorId,
                ActorRole = actor.ActorRole,
                CorrelationId = actor.CorrelationId,
            };
            var supersededOutboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, streamId, supersededEvent, ct);
            var supersededCtx = new AuditProjectionContext(
                ActorId: actor.ActorId,
                ActorPrimaryOrgId: actor.OrgId,
                CorrelationId: actor.CorrelationId,
                OccurredAt: new DateTimeOffset(supersededEvent.OccurredAt),
                ResolvedTargetOrgId: targetOrgId);
            var supersededRow = uacSupersededMapper.Map(supersededEvent, supersededCtx);
            await auditRepo.InsertAsync(conn, tx, supersededEvent.EventId, supersededOutboxId, supersededEvent.EventType, supersededRow, supersededCtx, ct);
        }

        // The HR diagnostic worklist over the interval this write produced (ADR-013: nothing
        // recalculates automatically; what HR is owed is VISIBILITY). A carry-forward's interval
        // starts in the FUTURE, so it will usually touch no exported month and no settled year and
        // raise nothing — which is the correct outcome, not a reason to skip the call. It CAN raise
        // rows when a taking window that is already settled extends into that interval.
        var trigger = new WorklistTrigger(
            WorklistTriggerKinds.AgreementCodeChange, changedEvent.EventId, writtenFrom, actorId);
        await worklistRepo.WriteForExportedMonthsAsync(
            conn, tx, userId, trigger, writtenFrom, carry.NewEffectiveTo, ct);
        await worklistRepo.WriteForSettledYearsAsync(
            conn, tx, userId, trigger, writtenFrom, carry.NewEffectiveTo, ct);

        return (tokenAfter, carry);
    }

    /// <summary>
    /// S141 / TASK-14104 — the <c>source</c> discriminator stamped into the audit JSONB written by
    /// the two agreement-code write surfaces.
    ///
    /// <para>
    /// <b>Why it exists.</b> Owner ruling OQ-6 lets ONE request perform TWO routed writes, and the
    /// second one's <c>users_audit</c> row has identical before- and after-images (the cached code
    /// follows the row covering TODAY, and a carry-forward touches a FUTURE row). An auditor would
    /// otherwise see two rows from one actor at one instant with the same action and no way to tell
    /// which is which. <c>action</c> cannot say — both audit tables constrain it with a four-valued
    /// CHECK and widening that is a schema change S141 deliberately does not take (refinement
    /// Assumption 3) — so the payload carries the discriminator instead.
    /// </para>
    /// </summary>
    private static class AgreementAuditSource
    {
        /// <summary>The write HR asked for, through either agreement-code surface.</summary>
        public const string AdminEdit = "ADMIN_AGREEMENT_CODE_PUT";

        /// <summary>The second, DERIVED write of an OQ-6 carry-forward: the corrected code
        /// propagated into the change that was already scheduled.</summary>
        public const string ScheduledCarryForward = "SCHEDULED_CHANGE_CARRY_FORWARD";
    }

    /// <summary>
    /// S34 / TASK-3407 — local snapshot record for the user_agreement_codes
    /// predecessor row state read in-tx by the PUT handler BEFORE routing through
    /// <see cref="UserAgreementCodeRepository.SupersedeAndCreateAsync"/>. Carries
    /// enough fields to (a) build the user_agreement_codes_audit row's
    /// <c>previous_data</c> JSONB + <c>version_before</c> column, and (b) hydrate
    /// the <see cref="UserAgreementCodeSuperseded"/> event payload on Case C
    /// (cross-day supersession) without a second SELECT. Mirrors the
    /// EmployeeProfileEndpoints PUT path's <c>PredecessorSnapshot</c>.
    /// </summary>
    private sealed record AgreementPredecessorSnapshot(
        Guid AssignmentId,
        string AgreementCode,
        DateOnly EffectiveFrom,
        long Version);
}
