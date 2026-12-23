using System.Data;
using Npgsql;
using StatsTid.Auth;
using StatsTid.Backend.Api.Contracts;
using StatsTid.Backend.Api.Endpoints.Helpers;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Outbox;
using StatsTid.Infrastructure.Security;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Security;

namespace StatsTid.Backend.Api.Endpoints;

// ═══════════════════════════════════════════════════════════════════════════════════════════
//  S143 / QUAL-176 — THE CLOCK-SOURCE RULE FOR THE SIX `created_at` STAMPS IN THIS FILE.
//  Read this before changing any of them; each site carries a one-line pointer back here.
//
//  ADR-041 separates two ideas that share the word "date":
//    • an INSTANT is a moment in time (created_at, audit timestamps, outbox ordering). It stays
//      UTC and is NEVER routed through a calendar conversion — turning an instant into a day and
//      back corrupts audit ordering and the audit chain, which is an inviolable invariant.
//    • a BUSINESS DATE is which day something takes effect. It is the Europe/Copenhagen calendar
//      day, derived via CopenhagenBusinessDate.Today(timeProvider) off the injected TimeProvider
//      seam (PAT-008 / PAT-028).
//
//  ALL SIX stamps below are INSTANTS and stay UTC. None is converted to a calendar day at the
//  write. The only thing that differs between them is the SOURCE of the instant — and there are
//  TWO criteria, not one. Stating only the first is what produced the six divergent "BY DESIGN"
//  comments S143 had to reconcile, so both are written out here:
//
//    RULE A (MANDATORY) — DOES ANY READER DERIVE A BUSINESS DATE FROM THIS STAMP?
//      If YES the stamp MUST come off the injected seam, because the displayed date and the date
//      the write recorded have to trace to one clock. This is not a preference; a stamp whose
//      reader shows it as a date is part of a business-date computation.
//      → The two manager_vikar creates (Endpoint 12's self-service delegate, Endpoint 14's admin
//        vikar). GET /api/reporting-lines/delegate (Endpoint 11) reports the delegation's
//        `effectiveFrom` by converting THAT created_at to a Copenhagen calendar day.
//
//    RULE B (PERMITTED, NOT REQUIRED) — IS THE COMPONENT ALREADY ON THE SEAM, AND WOULD A PINNED
//      TEST WANT DETERMINISTIC STAMPS?
//      A component whose business day is already pinned by an injected TimeProvider but whose row
//      stamps come from the wall clock is running two clocks, and a test can pin only one of them.
//      Moving such a stamp is allowed even with no date-deriving reader. It buys determinism; it
//      is never mandatory.
//      → LocalAgreementProfileMigrator (Infrastructure) moved under B, not A.
//
//    The four reporting_lines stamps here (Endpoint 1's assign, Endpoint 2's ACTING assign, the HR
//    import, the manager-removal re-parenting) stay on DateTime.UtcNow. Rule A does not reach them
//    — a reporting line carries its own business dates in effective_from/effective_to, and the one
//    place created_at surfaces (MapLineResponse) passes it through as a raw timestamp. Rule B
//    WOULD reach them (all four handlers already inject timeProvider), so they stay on the real
//    clock BY CHOICE, NOT BY NECESSITY: no test needs them pinned today, and an audit timestamp is
//    worth leaving on the real clock absent a reason. A future task that wants them deterministic
//    may move them under B without contradicting this file.
//
//  QUAL-176 had TWO halves, and both are closed. (1) WRONG SOURCE: both POSTs computed and echoed
//  `effectiveFrom` from the INJECTED provider while stamping created_at from DateTime.UtcNow — one
//  displayed date, two clocks — which made the date the user is shown impossible to pin in a test,
//  the exact unpinnable shape S142 spent a sprint removing. (2) TWO READS: moving the stamp onto the
//  seam left each handler reading that one clock TWICE, ~180 (and ~135) lines apart across a
//  BLOCKING advisory lock, so a midnight tick in the gap still filed a row under one Danish day and
//  displayed it under another. Each handler now takes ONE read — `var now = timeProvider.GetUtcNow()`
//  — with the day derived from that captured moment via CopenhagenBusinessDate.FromInstant
//  (TASK-14311), which is PAT-028's "one operation, one date".
//
//  The two halves need DIFFERENT tests, and one of them is invisible to the usual instrument: a
//  frozen clock (FixedTimeProvider) answers the same value on every call, so it can prove the SOURCE
//  is the injected clock but can never tell one read from two. Both are pinned in
//  tests/StatsTid.Tests.Regression/ReportingLine/DelegationEffectiveFromClockPinTests.cs — three
//  frozen-clock facts for the source, one ADVANCING-clock fact for the single read.
//
//  DO NOT "fix" any of the six by writing DateOnly.FromDateTime(...) at the write, and never derive
//  an instant back from a business date. The conversion is ONE-WAY (ADR-041) — that is the rule the
//  FromInstant direction encodes in its own name.
// ═══════════════════════════════════════════════════════════════════════════════════════════
public static class ReportingLineEndpoints
{
    public static WebApplication MapReportingLineEndpoints(this WebApplication app)
    {
        // ═══════════════════════════════════════════
        // Endpoint 1: POST /api/admin/reporting-lines — Assign/reassign PRIMARY manager
        // ═══════════════════════════════════════════

        app.MapPost("/api/admin/reporting-lines", async (
            AssignReportingLineRequest request,
            ReportingLineRepository repo,
            OrgScopeValidator scopeValidator,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            AuditProjectionRepository auditRepo,
            IAuditProjectionMapper<ReportingLineAssigned> assignedAuditMapper,
            IAuditProjectionMapper<ReportingLineSuperseded> supersededAuditMapper,
            // SEC-062 — the organisation-drift guard's WARNING.
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        // S78 R9 — wrap the whole body in the bounded drift-retry loop: if AcquireTreeLockForEmployeeAsync
        // detects a concurrent cross-styrelse transfer drifted the advisory key, the attempt rolls back
        // (no side effects — the drift check precedes every FOR UPDATE/mutation) and re-runs on a fresh tx.
        await TreeRootDriftRetry.RunAsync(async () =>
        {
            var actor = context.GetActorContext();
            var relationship = string.IsNullOrWhiteSpace(request.Relationship) ? "PRIMARY" : request.Relationship;

            // 1. Validate org scope: actor must cover employee's org. S91 TASK-9102: this tree-page
            //    surface is opened to LocalHR — HROrAbove policy → LocalHR floor (the admitting scope
            //    must itself be HR-or-above; a below-HR scope covering the employee's styrelse cannot
            //    satisfy this writer gate). Org-scope CONTAINMENT is unchanged — an HR actor stays
            //    bounded to its own org subtree (the floor only drops LocalAdmin → LocalHR).
            //    SEC-062: the sibling also returns the organisation it authorised, which the
            //    organisation-drift guard compares with the tree-locked organisation.
            var (allowed, reason, authorisedOrgId) = await scopeValidator.ValidateEmployeeAccessWithOrgAsync(
                actor, request.EmployeeId, StatsTidRoles.LocalHR, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            // 2. Parse ETag concurrency precondition.
            //    If-None-Match: * → first assignment (expectedVersion = null).
            //    If-Match: "<version>" → reassignment (expectedVersion = parsed long).
            if (!EtagHeaderHelper.TryParseIfMatchOrIfNoneMatchStar(
                    context.Request, out var expectedVersion, out var headerError))
                return Results.Json(new { error = headerError }, statusCode: 428);

            // 3. Single-transaction: state + audit + outbox (ADR-018 D3).
            //    S74-7403 B1/B1-companion: the same-tree + manager-active validation now runs
            //    IN-TX, AFTER the tree lock, under ReadCommitted — so a concurrent R10 delete cannot
            //    deactivate the manager between validation and insert and leave an active edge to an
            //    inactive manager (orphan). Order: open tx → resolve employee tree root → acquire
            //    tree lock → validate same-tree/manager-active in-tx → cycle guard → AssignAsync.
            ReportingLine? predecessor;
            ReportingLine persisted;
            try
            {
                await using var conn = connectionFactory.Create();
                await conn.OpenAsync(ct);
                await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
                try
                {
                    // S74-7403 B1 / S78 R9 — TOTAL LOCK ORDER (identical on every path, deadlock-safe):
                    //   (1) tree advisory lock  →  (2) the two user rows id-ordered FOR UPDATE (inside
                    //   ValidateSameOrganisationAsync)  →  (3) cycle guard  →  (4) AssignAsync's slot FOR UPDATE
                    //   on reporting_lines. NO user row is locked before the advisory, so a transaction
                    //   blocked on the advisory holds no user row and cannot deadlock the advisory holder.
                    //
                    // Step 1 (S78 R9): take the tree-wide advisory lock FIRST via the DRIFT-GUARDED
                    // acquire — it derives the employee's tree root UNLOCKED, acquires the advisory, then
                    // RE-DERIVES under the held lock and throws TreeRootDriftException if a concurrent
                    // cross-styrelse transfer moved the employee in between (the TreeRootDriftRetry.RunAsync
                    // wrapper rolls back + retries on a fresh tx). This CLOSES the S74-7403 stale-key
                    // residual: the held advisory key is provably the employee's current tree root, so two
                    // paths on the same employee genuinely mutually exclude even under a simultaneous
                    // transfer. A transaction parked on the advisory holds NO user rows.
                    var employeeTreeRoot = await repo.AcquireTreeLockForEmployeeAsync(conn, tx, request.EmployeeId, ct);

                    // SEC-062 — the organisation-drift guard: the root the acquire returns is the
                    // employee's organisation, stable while we hold the advisory (a transfer takes it
                    // too). It must be the one the scope check authorised (a null authorisation fails
                    // closed), or a transfer committed before the acquire: roll back, 409.
                    if (authorisedOrgId is null
                        || !string.Equals(employeeTreeRoot, authorisedOrgId, StringComparison.Ordinal))
                        return await OrganisationDriftGuard.RefuseAsync(
                            tx, loggerFactory, actor, "POST /api/admin/reporting-lines", ct);

                    // Step 2: validate same-tree + manager-active IN-TX, UNDER the held advisory, and
                    // PIN BOTH the employee + manager `users` rows FOR UPDATE in id-order (B1 — so
                    // neither party can be transferred between this check and the edge insert: the
                    // cross-Organisation edge race; ADR-027 D15, re-keyed by ADR-035 D6). Sees the current
                    // committed user state, so a concurrent deactivation of the manager (committed before
                    // us) makes it read inactive here → 400, no orphan. Returns the AUTHORITATIVE common
                    // tree root.
                    var organisationId = await repo.ValidateSameOrganisationAsync(conn, tx, request.EmployeeId, request.ManagerId, ct);

                    // Step 3: reject an approver that is the employee or any descendant of the
                    // employee (would form a cycle).
                    await repo.GuardNoCycleAsync(conn, tx, request.EmployeeId, request.ManagerId, ct);

                    // Build the ReportingLine model now that the tree root is validated in-tx.
                    var newLine = new ReportingLine
                    {
                        ReportingLineId = Guid.NewGuid(),
                        EmployeeId = request.EmployeeId,
                        ManagerId = request.ManagerId,
                        OrganisationId = organisationId,
                        Relationship = relationship,
                        EffectiveFrom = request.EffectiveFrom,
                        EffectiveTo = null,
                        Source = "MANUAL",
                        Version = 1,
                        CreatedBy = actor.ActorId ?? "system",
                        // REAL CLOCK, deliberately — clock-source rule at the top of this file
                        // (S143 / QUAL-176 re-checked this site and left it here). An AUDIT/creation
                        // INSTANT with NO reader deriving a business date from it: the ONE place
                        // reporting_lines.created_at surfaces is MapLineResponse, which passes it
                        // through as a raw timestamp — no reader converts it to a calendar day. The
                        // line's BUSINESS date is request.EffectiveFrom, which the caller supplies.
                        // (The injected seam itself is S140 / TASK-14001.)
                        CreatedAt = DateTime.UtcNow,
                    };

                    // The line this assignment closes (null for a first one), for the event and the audit rows.
                    // Read under the organisation's reporting lock, which every writer of these lines holds:
                    // versions start again at 1 for a new line, so an earlier read could name another line
                    // that has the same version.
                    predecessor = (await repo.GetActiveByEmployeeInTxAsync(conn, tx, request.EmployeeId, ct))
                        .SingleOrDefault(l => l.Relationship == relationship);
                    persisted = await repo.AssignAsync(conn, tx, expectedVersion, newLine, ct);

                    // Determine audit action.
                    var isSupersession = predecessor is not null;
                    var auditAction = isSupersession ? "SUPERSEDED" : "ASSIGNED";

                    // Audit row.
                    await using var auditCmd = new NpgsqlCommand(
                        """
                        INSERT INTO reporting_line_audit
                            (reporting_line_id, action, actor_id, correlation_id, version_before, version_after, metadata)
                        VALUES
                            (@lineId, @action, @actorId, @correlationId, @versionBefore, @versionAfter, @metadata::jsonb)
                        """, conn, tx);
                    auditCmd.Parameters.AddWithValue("lineId", persisted.ReportingLineId);
                    auditCmd.Parameters.AddWithValue("action", auditAction);
                    auditCmd.Parameters.AddWithValue("actorId", actor.ActorId ?? "system");
                    auditCmd.Parameters.AddWithValue("correlationId", (object?)actor.CorrelationId ?? DBNull.Value);
                    auditCmd.Parameters.AddWithValue("versionBefore", isSupersession ? (object)predecessor!.Version : DBNull.Value);
                    auditCmd.Parameters.AddWithValue("versionAfter", (object)persisted.Version);
                    auditCmd.Parameters.AddWithValue("metadata", (object?)null ?? DBNull.Value);
                    await auditCmd.ExecuteNonQueryAsync(ct);

                    // Outbox event: ReportingLineAssigned for the new line.
                    var streamId = $"reporting-line-{request.EmployeeId}";
                    var assignedEvent = new ReportingLineAssigned
                    {
                        ReportingLineId = persisted.ReportingLineId,
                        EmployeeId = persisted.EmployeeId,
                        ManagerId = persisted.ManagerId,
                        OrganisationId = persisted.OrganisationId,
                        Relationship = persisted.Relationship,
                        EffectiveFrom = persisted.EffectiveFrom,
                        Source = persisted.Source,
                        RowVersion = persisted.Version,
                        ActorId = actor.ActorId,
                        ActorRole = actor.ActorRole,
                        CorrelationId = actor.CorrelationId,
                    };
                    await EmitWithAuditRowAsync(
                        outbox, auditRepo, assignedAuditMapper, conn, tx, actor, streamId, assignedEvent, ct);

                    // If supersession, also emit ReportingLineSuperseded for the closed predecessor.
                    if (isSupersession)
                    {
                        var supersededEvent = new ReportingLineSuperseded
                        {
                            ReportingLineId = predecessor!.ReportingLineId,
                            EmployeeId = predecessor.EmployeeId,
                            PreviousManagerId = predecessor.ManagerId,
                            NewManagerId = persisted.ManagerId,
                            OrganisationId = predecessor.OrganisationId,
                            EffectiveFrom = predecessor.EffectiveFrom,
                            EffectiveTo = persisted.EffectiveFrom,
                            RowVersion = predecessor.Version + 1, // closed predecessor got version bumped
                            ActorId = actor.ActorId,
                            ActorRole = actor.ActorRole,
                            CorrelationId = actor.CorrelationId,
                        };
                        await EmitWithAuditRowAsync(
                            outbox, auditRepo, supersededAuditMapper, conn, tx, actor, streamId, supersededEvent, ct);
                    }

                    await tx.CommitAsync(ct);
                }
                catch
                {
                    await tx.RollbackAsync(ct);
                    throw;
                }
            }
            catch (ReportingCycleException ex)
            {
                // S74 R8 — the chosen manager is the employee or a descendant → 409.
                return Results.Json(new { error = ex.Message }, statusCode: 409);
            }
            catch (CrossOrganisationAssignmentException ex)
            {
                // S74-7403 B1-companion — same-tree validation moved in-tx; the manager and
                // employee belong to different reporting trees → 400.
                return Results.Json(new { error = ex.Message }, statusCode: 400);
            }
            catch (InvalidOperationException ex)
            {
                // S74-7403 W1 — ValidateSameOrganisationAsync (now in-tx) throws when a user/org cannot be
                // resolved (missing/inactive user, or no MAO/ORGANISATION ancestor) → clean 400
                // rather than a 500.
                return Results.BadRequest(new { error = ex.Message });
            }
            catch (OptimisticConcurrencyException ex)
            {
                return Results.Json(new
                {
                    error = "Stale version",
                    expectedVersion = ex.ExpectedVersion,
                    actualVersion = ex.ActualVersion,
                }, statusCode: 412);
            }

            context.Response.Headers.ETag = $"\"{persisted.Version}\"";
            var isFirstAssignment = predecessor is null;
            return isFirstAssignment
                ? Results.Created($"/api/admin/reporting-lines/{persisted.EmployeeId}", MapLineResponse(persisted))
                : Results.Ok(MapLineResponse(persisted));
        })).RequireAuthorization("HROrAbove") // S91 TASK-9102: tree-page surface opened to LocalHR. S78 R9: extra ) closes TreeRootDriftRetry.RunAsync
        // S115 / TASK-11501 — CONDITIONAL 201-or-200 from ONE shared shape (MapLineResponse):
        // 201 Created on first assignment, 200 Ok on supersession. BOTH statuses declared with the
        // SAME schema (the PAT-012 homogeneous multi-2xx set); statuses byte-UNCHANGED.
        .Produces<ReportingLineResponse>(StatusCodes.Status201Created)
        .Produces<ReportingLineResponse>(StatusCodes.Status200OK);

        // ═══════════════════════════════════════════
        // Endpoint 2: DELETE /api/admin/reporting-lines/{employeeId} — Remove PRIMARY line
        // ═══════════════════════════════════════════

        app.MapDelete("/api/admin/reporting-lines/{employeeId}", async (
            string employeeId,
            ReportingLineRepository repo,
            OrgScopeValidator scopeValidator,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            AuditProjectionRepository auditRepo,
            IAuditProjectionMapper<ReportingLineSuperseded> supersededAuditMapper,
            // SEC-062 — the organisation-drift guard's WARNING.
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        // S78 R9 — bounded drift-retry wrapper (see Endpoint 1): a concurrent transfer that drifts the
        // removed person's tree key under the advisory rolls back + retries on a fresh tx.
        await TreeRootDriftRetry.RunAsync(async () =>
        {
            var actor = context.GetActorContext();

            // 1. Validate scope. S91 TASK-9102: tree-page surface opened to LocalHR — HROrAbove
            //    policy → LocalHR floor. Org-scope containment unchanged (HR stays org-bounded).
            //    SEC-062: the sibling also returns the organisation it authorised, which the
            //    organisation-drift guard compares with the tree-locked organisation.
            var (allowed, reason, authorisedOrgId) = await scopeValidator.ValidateEmployeeAccessWithOrgAsync(
                actor, employeeId, StatsTidRoles.LocalHR, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            // 2. Parse If-Match (strict — must have version for DELETE).
            if (!EtagHeaderHelper.TryParseIfMatch(context.Request, out var expectedVersion, out var headerError))
                return Results.Json(new { error = headerError }, statusCode: 428);

            // 3. Atomic tx: remove + audit + outbox.
            ReportingLine closed;
            try
            {
                await using var conn = connectionFactory.Create();
                await conn.OpenAsync(ct);
                // S74-7403 B1: ReadCommitted — the FOR UPDATE slot lock + version check in RemoveAsync
                // and the in-tx root-invariant census all read committed state correctly.
                await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
                try
                {
                    // ── S74-7403 C2-3 / B1 + S78 R9: acquire the tree advisory lock BEFORE the
                    //    root-invariant census, via the DRIFT-GUARDED acquire (the same shared primitive
                    //    the assigns use). Without the lock the census ran un-serialized: it could read a
                    //    one-root state and then a concurrent assign commits a SECOND root the instant
                    //    afterward (ADR-027 D9 ≤1-root violation). Holding the lock for the whole
                    //    census→close serializes this DELETE against every assign in the same tree. S78
                    //    R9 additionally CLOSES the stale-key residual: AcquireTreeLockForEmployeeAsync
                    //    re-derives the removed person's root under the held advisory and signals a retry
                    //    (TreeRootDriftException → TreeRootDriftRetry.RunAsync) if a concurrent cross-styrelse
                    //    transfer moved them, so the key is never stale. Lock order (the SAME global order
                    //    as every path): tree advisory lock FIRST → RemoveAsync's slot FOR UPDATE →
                    //    census. This DELETE pins NO user row (it inserts no edge, so B1's
                    //    cross-tree-edge race does not apply).
                    var deletedTreeRoot = await repo.AcquireTreeLockForEmployeeAsync(conn, tx, employeeId, ct);

                    // SEC-062 — the organisation-drift guard: the acquired root (the person's
                    // organisation, stable under the advisory) must be the one the scope check
                    // authorised (a null authorisation fails closed), or a transfer committed before
                    // the acquire: roll back, 409, nothing written.
                    if (authorisedOrgId is null
                        || !string.Equals(deletedTreeRoot, authorisedOrgId, StringComparison.Ordinal))
                        return await OrganisationDriftGuard.RefuseAsync(
                            tx, loggerFactory, actor, "DELETE /api/admin/reporting-lines/{employeeId}", ct);

                    // S140 / TASK-14001 — `closeDate` omitted DELIBERATELY: this operation has no
                    // other business date of its own, so the repository's injected-TimeProvider
                    // fallback IS the seam (PAT-028's "the fallback exists for callers that
                    // genuinely have no operation-level date"). The row's effective_to and the
                    // event's EffectiveTo both come from the returned row, so they cannot disagree.
                    closed = await repo.RemoveAsync(conn, tx, expectedVersion, employeeId, "PRIMARY", ct: ct);

                    // Root invariant: reject if this creates a second root (Codex S48 W2, scoped to tree per cycle 2 W1).
                    var treeRoot = closed.OrganisationId;
                    await using var rootCheckCmd = new NpgsqlCommand(
                        """
                        SELECT COUNT(*) FROM (
                            SELECT rl_all.employee_id
                            FROM reporting_lines rl_all
                            WHERE rl_all.organisation_id = @treeRoot
                              AND rl_all.effective_to IS NULL
                              AND rl_all.relationship = 'PRIMARY'
                        ) active_subordinates
                        """, conn, tx);
                    rootCheckCmd.Parameters.AddWithValue("treeRoot", treeRoot);
                    var activeSubordinateCount = (long)(await rootCheckCmd.ExecuteScalarAsync(ct))!;
                    if (activeSubordinateCount > 0)
                    {
                        // Tree still has active lines — the just-deleted employee becomes a second root.
                        // Block unless this was the last subordinate (in which case the tree collapses to just the root).
                        // Check if ANY other employee in this tree also lacks a PRIMARY line (would be a second root).
                        await using var multiRootCmd = new NpgsqlCommand(
                            """
                            SELECT COUNT(*) FROM (
                                SELECT DISTINCT rl.manager_id
                                FROM reporting_lines rl
                                WHERE rl.organisation_id = @treeRoot
                                  AND rl.effective_to IS NULL
                                  AND rl.relationship = 'PRIMARY'
                                  AND rl.manager_id NOT IN (
                                      SELECT rl2.employee_id
                                      FROM reporting_lines rl2
                                      WHERE rl2.organisation_id = @treeRoot
                                        AND rl2.effective_to IS NULL
                                        AND rl2.relationship = 'PRIMARY'
                                  )
                            ) tree_roots
                            """, conn, tx);
                        multiRootCmd.Parameters.AddWithValue("treeRoot", treeRoot);
                        var treeRootCount = (long)(await multiRootCmd.ExecuteScalarAsync(ct))!;
                        if (treeRootCount > 1)
                        {
                            await tx.RollbackAsync(ct);
                            return Results.Json(new { error = "Removing this reporting line would create multiple roots in the tree" }, statusCode: 409);
                        }
                    }

                    // Audit row.
                    await using var auditCmd = new NpgsqlCommand(
                        """
                        INSERT INTO reporting_line_audit
                            (reporting_line_id, action, actor_id, correlation_id, version_before, version_after, metadata)
                        VALUES
                            (@lineId, @action, @actorId, @correlationId, @versionBefore, @versionAfter, @metadata::jsonb)
                        """, conn, tx);
                    auditCmd.Parameters.AddWithValue("lineId", closed.ReportingLineId);
                    auditCmd.Parameters.AddWithValue("action", "SUPERSEDED");
                    auditCmd.Parameters.AddWithValue("actorId", actor.ActorId ?? "system");
                    auditCmd.Parameters.AddWithValue("correlationId", (object?)actor.CorrelationId ?? DBNull.Value);
                    auditCmd.Parameters.AddWithValue("versionBefore", (object)expectedVersion);
                    auditCmd.Parameters.AddWithValue("versionAfter", (object)closed.Version);
                    auditCmd.Parameters.AddWithValue("metadata", (object?)null ?? DBNull.Value);
                    await auditCmd.ExecuteNonQueryAsync(ct);

                    // Outbox event: ReportingLineSuperseded with NewManagerId = null.
                    var streamId = $"reporting-line-{employeeId}";
                    var supersededEvent = new ReportingLineSuperseded
                    {
                        ReportingLineId = closed.ReportingLineId,
                        EmployeeId = closed.EmployeeId,
                        PreviousManagerId = closed.ManagerId,
                        NewManagerId = null,
                        OrganisationId = closed.OrganisationId,
                        EffectiveFrom = closed.EffectiveFrom,
                        EffectiveTo = closed.EffectiveTo!.Value,
                        RowVersion = closed.Version,
                        ActorId = actor.ActorId,
                        ActorRole = actor.ActorRole,
                        CorrelationId = actor.CorrelationId,
                    };
                    await EmitWithAuditRowAsync(
                        outbox, auditRepo, supersededAuditMapper, conn, tx, actor, streamId, supersededEvent, ct);

                    await tx.CommitAsync(ct);
                }
                catch
                {
                    await tx.RollbackAsync(ct);
                    throw;
                }
            }
            catch (OptimisticConcurrencyException ex)
            {
                return Results.Json(new
                {
                    error = "Stale version",
                    expectedVersion = ex.ExpectedVersion,
                    actualVersion = ex.ActualVersion,
                }, statusCode: 412);
            }
            catch (InvalidOperationException ex)
            {
                return Results.NotFound(new { error = ex.Message });
            }

            context.Response.Headers.ETag = $"\"{closed.Version}\"";
            return Results.NoContent();
        })).RequireAuthorization("HROrAbove") // S91 TASK-9102: tree-page surface opened to LocalHR. S78 R9: extra ) closes TreeRootDriftRetry.RunAsync
        // S115 / TASK-11501 — true 204: the declared-204-only statement (S112 convention amendment).
        .Produces(StatusCodes.Status204NoContent);

        // ═══════════════════════════════════════════
        // Endpoint 3: GET /api/admin/reporting-lines/tree/{organisationId} — Get tree
        // ═══════════════════════════════════════════

        app.MapGet("/api/admin/reporting-lines/tree/{organisationId}", async (
            string organisationId,
            ReportingLineRepository repo,
            UserRepository userRepo,
            OrgScopeValidator scopeValidator,
            DbConnectionFactory connectionFactory,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // Validate scope covers tree root org. S76 B1: LocalAdminOrAbove policy → LocalAdmin floor.
            var (allowed, reason) = await scopeValidator.ValidateOrgAccessAsync(actor, organisationId, StatsTidRoles.LocalAdmin, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            var lines = await repo.GetTreeAsync(organisationId, ct);

            // Enrich with display names: collect unique user IDs (employees + managers),
            // look them up, build a display-name map.
            var userIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var line in lines)
            {
                userIds.Add(line.EmployeeId);
                userIds.Add(line.ManagerId);
            }

            var displayNames = await LookupDisplayNamesAsync(connectionFactory, userIds, ct);

            // S115 / TASK-11501 — named record (ReportingLineTreeItem) replaces the anonymous shape;
            // BYTE-IDENTICAL wire JSON (same member names/order/nullability, camelCase Web default).
            var enriched = lines.Select(l => new ReportingLineTreeItem(
                ReportingLineId: l.ReportingLineId,
                EmployeeId: l.EmployeeId,
                EmployeeDisplayName: displayNames.GetValueOrDefault(l.EmployeeId),
                ManagerId: l.ManagerId,
                ManagerDisplayName: displayNames.GetValueOrDefault(l.ManagerId),
                OrganisationId: l.OrganisationId,
                Relationship: l.Relationship,
                EffectiveFrom: l.EffectiveFrom,
                Source: l.Source,
                Version: l.Version));

            return Results.Ok(enriched);
        }).RequireAuthorization("LocalAdminOrAbove")
        .Produces<IEnumerable<ReportingLineTreeItem>>(StatusCodes.Status200OK); // S115 — BARE array (stays bare)

        // ═══════════════════════════════════════════
        // Endpoint 4: GET /api/admin/reporting-lines/{employeeId} — Get employee's lines + history
        // ═══════════════════════════════════════════

        app.MapGet("/api/admin/reporting-lines/{employeeId}", async (
            string employeeId,
            ReportingLineRepository repo,
            OrgScopeValidator scopeValidator,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // EmployeeOrAbove: if Employee role, can only view own data.
            var (allowed, reason) = await scopeValidator.ValidateEmployeeAccessAsync(actor, employeeId, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            var active = await repo.GetActiveByEmployeeAsync(employeeId, ct);
            var history = await repo.GetHistoryAsync(employeeId, ct);

            // Set ETag from the first active line's version (PRIMARY takes precedence).
            var primaryLine = active.FirstOrDefault(l => l.Relationship == "PRIMARY");
            if (primaryLine is not null)
                context.Response.Headers.ETag = $"\"{primaryLine.Version}\"";

            // S115 / TASK-11501 — named envelope record { active, history } (BYTE-IDENTICAL wire JSON;
            // both element sets serialize the shared MapLineResponse shape).
            return Results.Ok(new EmployeeReportingLinesResponse(
                Active: active.Select(MapLineResponse).ToList(),
                History: history.Select(MapLineResponse).ToList()));
        }).RequireAuthorization("EmployeeOrAbove")
        .Produces<EmployeeReportingLinesResponse>(StatusCodes.Status200OK); // S115 / TASK-11501

        // ═══════════════════════════════════════════
        // Endpoint 5: GET /api/admin/reporting-lines/{managerId}/reports — Get direct reports
        // ═══════════════════════════════════════════

        app.MapGet("/api/admin/reporting-lines/{managerId}/reports", async (
            string managerId,
            ReportingLineRepository repo,
            OrgScopeValidator scopeValidator,
            DbConnectionFactory connectionFactory,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // Validate scope covers manager's employee data.
            var (allowed, reason) = await scopeValidator.ValidateEmployeeAccessAsync(actor, managerId, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            var reports = await repo.GetDirectReportsAsync(managerId, ct);

            // Enrich with employee display names.
            var employeeIds = new HashSet<string>(reports.Select(r => r.EmployeeId), StringComparer.Ordinal);
            var displayNames = await LookupDisplayNamesAsync(connectionFactory, employeeIds, ct);

            // S115 / TASK-11501 — named record (DirectReportItem) replaces the anonymous shape;
            // BYTE-IDENTICAL wire JSON (no managerDisplayName on this row — shape fidelity).
            var enriched = reports.Select(r => new DirectReportItem(
                ReportingLineId: r.ReportingLineId,
                EmployeeId: r.EmployeeId,
                EmployeeDisplayName: displayNames.GetValueOrDefault(r.EmployeeId),
                ManagerId: r.ManagerId,
                OrganisationId: r.OrganisationId,
                Relationship: r.Relationship,
                EffectiveFrom: r.EffectiveFrom,
                Source: r.Source,
                Version: r.Version));

            return Results.Ok(enriched);
        }).RequireAuthorization("LeaderOrAbove")
        .Produces<IEnumerable<DirectReportItem>>(StatusCodes.Status200OK); // S115 — BARE array (stays bare)

        // ═══════════════════════════════════════════
        // Endpoint 6: POST /api/admin/reporting-lines/{employeeId}/acting — Assign acting manager
        // ═══════════════════════════════════════════

        app.MapPost("/api/admin/reporting-lines/{employeeId}/acting", async (
            string employeeId,
            AssignActingManagerRequest request,
            ReportingLineRepository repo,
            OrgScopeValidator scopeValidator,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            AuditProjectionRepository auditRepo,
            IAuditProjectionMapper<ReportingLineAssigned> assignedAuditMapper,
            IAuditProjectionMapper<ReportingLineSuperseded> supersededAuditMapper,
            // SEC-062 — the organisation-drift guard's WARNING.
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        // S78 R9 — bounded drift-retry wrapper (see Endpoint 1): a concurrent transfer that drifts the
        // employee's tree key under the advisory rolls back + retries on a fresh tx.
        await TreeRootDriftRetry.RunAsync(async () =>
        {
            var actor = context.GetActorContext();

            // 1. Validate scope. S76 B1: LocalAdminOrAbove policy → LocalAdmin floor. SEC-062: the
            //    sibling also returns the organisation it authorised, which the organisation-drift
            //    guard compares with the tree-locked organisation.
            var (allowed, reason, authorisedOrgId) = await scopeValidator.ValidateEmployeeAccessWithOrgAsync(
                actor, employeeId, StatsTidRoles.LocalAdmin, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            // 2. Parse ETag concurrency precondition.
            if (!EtagHeaderHelper.TryParseIfMatchOrIfNoneMatchStar(
                    context.Request, out var expectedVersion, out var headerError))
                return Results.Json(new { error = headerError }, statusCode: 428);

            // 3. Atomic tx.
            //    S74-7403 B1/B1-companion: same-tree + manager-active validation runs IN-TX, after
            //    the tree lock, under ReadCommitted (an ACTING edge to a concurrently-deactivated
            //    manager would be an orphan just like a PRIMARY one). Order: open tx → resolve
            //    employee tree root → acquire tree lock → validate same-tree/manager-active in-tx →
            //    cycle guard → AssignAsync.
            ReportingLine? predecessor;
            ReportingLine persisted;
            try
            {
                await using var conn = connectionFactory.Create();
                await conn.OpenAsync(ct);
                await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
                try
                {
                    // S74-7403 B1 / S78 R9 — TOTAL LOCK ORDER (identical to the PRIMARY assign path):
                    //   advisory → user rows id-ordered FOR UPDATE (in ValidateSameOrganisationAsync) → cycle
                    //   guard → slot. Step 1: take the tree-wide advisory lock FIRST via the DRIFT-GUARDED
                    //   acquire (the ACTING assign path can form a cycle too). It re-derives the
                    //   employee's root under the held lock and signals a retry on a concurrent transfer
                    //   (TreeRootDriftException → TreeRootDriftRetry.RunAsync), so the held key is non-stale
                    //   (S74-7403 residual closed). Parked → no user rows.
                    var employeeTreeRoot = await repo.AcquireTreeLockForEmployeeAsync(conn, tx, employeeId, ct);

                    // SEC-062 — the organisation-drift guard (as on the PRIMARY assign): the acquired
                    // root must be the organisation the scope check authorised (a null authorisation
                    // fails closed), or a transfer committed before the acquire: roll back, 409.
                    if (authorisedOrgId is null
                        || !string.Equals(employeeTreeRoot, authorisedOrgId, StringComparison.Ordinal))
                        return await OrganisationDriftGuard.RefuseAsync(
                            tx, loggerFactory, actor, "POST /api/admin/reporting-lines/{employeeId}/acting", ct);

                    // Step 2: same-tree + manager-active in-tx UNDER the lock; pins BOTH user rows
                    // FOR UPDATE in id-order (B1). Returns the authoritative common tree root.
                    var organisationId = await repo.ValidateSameOrganisationAsync(conn, tx, employeeId, request.ManagerId, ct);

                    // S78 R9 — the S74-7403 stale-key residual is CLOSED on this path too (identical to
                    // the PRIMARY assign): AcquireTreeLockForEmployeeAsync (Step 1) holds the employee's
                    // CURRENT tree root via the drift guard. ValidateSameOrganisationAsync (run ABOVE, after both
                    // user rows are pinned FOR UPDATE) still rejects a cross-tree manager with
                    // CrossOrganisationAssignmentException → 400 (defence-in-depth). Order stays advisory → rows →
                    // slot; the simultaneous-transfer window is eliminated by the drift guard.

                    // Step 3: cycle guard.
                    await repo.GuardNoCycleAsync(conn, tx, employeeId, request.ManagerId, ct);

                    // Build ACTING line now that the tree root is validated in-tx.
                    var newLine = new ReportingLine
                    {
                        ReportingLineId = Guid.NewGuid(),
                        EmployeeId = employeeId,
                        ManagerId = request.ManagerId,
                        OrganisationId = organisationId,
                        Relationship = "ACTING",
                        EffectiveFrom = request.EffectiveFrom,
                        EffectiveTo = null,
                        Source = "MANUAL",
                        Version = 1,
                        CreatedBy = actor.ActorId ?? "system",
                        // REAL CLOCK, deliberately — clock-source rule at the top of this file
                        // (S143 / QUAL-176 re-checked this site and left it here). An AUDIT/creation
                        // INSTANT with NO reader deriving a business date from it. The ACTING line's
                        // BUSINESS date is request.EffectiveFrom. (Seam: S140 / TASK-14001.)
                        CreatedAt = DateTime.UtcNow,
                    };

                    // The line this assignment closes, read under the lock for the same reason as on the
                    // PRIMARY assign.
                    predecessor = (await repo.GetActiveByEmployeeInTxAsync(conn, tx, employeeId, ct))
                        .SingleOrDefault(l => l.Relationship == "ACTING");
                    persisted = await repo.AssignAsync(conn, tx, expectedVersion, newLine, ct);

                    var isSupersession = predecessor is not null;
                    var auditAction = isSupersession ? "SUPERSEDED" : "ACTING_ASSIGNED";

                    // Audit row.
                    await using var auditCmd = new NpgsqlCommand(
                        """
                        INSERT INTO reporting_line_audit
                            (reporting_line_id, action, actor_id, correlation_id, version_before, version_after, metadata)
                        VALUES
                            (@lineId, @action, @actorId, @correlationId, @versionBefore, @versionAfter, @metadata::jsonb)
                        """, conn, tx);
                    auditCmd.Parameters.AddWithValue("lineId", persisted.ReportingLineId);
                    auditCmd.Parameters.AddWithValue("action", auditAction);
                    auditCmd.Parameters.AddWithValue("actorId", actor.ActorId ?? "system");
                    auditCmd.Parameters.AddWithValue("correlationId", (object?)actor.CorrelationId ?? DBNull.Value);
                    auditCmd.Parameters.AddWithValue("versionBefore", isSupersession ? (object)predecessor!.Version : DBNull.Value);
                    auditCmd.Parameters.AddWithValue("versionAfter", (object)persisted.Version);
                    auditCmd.Parameters.AddWithValue("metadata", (object?)null ?? DBNull.Value);
                    await auditCmd.ExecuteNonQueryAsync(ct);

                    // Outbox event.
                    var streamId = $"reporting-line-{employeeId}";
                    var assignedEvent = new ReportingLineAssigned
                    {
                        ReportingLineId = persisted.ReportingLineId,
                        EmployeeId = persisted.EmployeeId,
                        ManagerId = persisted.ManagerId,
                        OrganisationId = persisted.OrganisationId,
                        Relationship = persisted.Relationship,
                        EffectiveFrom = persisted.EffectiveFrom,
                        Source = persisted.Source,
                        RowVersion = persisted.Version,
                        ActorId = actor.ActorId,
                        ActorRole = actor.ActorRole,
                        CorrelationId = actor.CorrelationId,
                    };
                    await EmitWithAuditRowAsync(
                        outbox, auditRepo, assignedAuditMapper, conn, tx, actor, streamId, assignedEvent, ct);

                    // If supersession, emit ReportingLineSuperseded for the closed predecessor.
                    if (isSupersession)
                    {
                        var supersededEvent = new ReportingLineSuperseded
                        {
                            ReportingLineId = predecessor!.ReportingLineId,
                            EmployeeId = predecessor.EmployeeId,
                            PreviousManagerId = predecessor.ManagerId,
                            NewManagerId = persisted.ManagerId,
                            OrganisationId = predecessor.OrganisationId,
                            EffectiveFrom = predecessor.EffectiveFrom,
                            EffectiveTo = persisted.EffectiveFrom,
                            RowVersion = predecessor.Version + 1,
                            ActorId = actor.ActorId,
                            ActorRole = actor.ActorRole,
                            CorrelationId = actor.CorrelationId,
                        };
                        await EmitWithAuditRowAsync(
                            outbox, auditRepo, supersededAuditMapper, conn, tx, actor, streamId, supersededEvent, ct);
                    }

                    await tx.CommitAsync(ct);
                }
                catch
                {
                    await tx.RollbackAsync(ct);
                    throw;
                }
            }
            catch (ReportingCycleException ex)
            {
                // S74 R8 — the chosen acting manager is the employee or a descendant → 409.
                return Results.Json(new { error = ex.Message }, statusCode: 409);
            }
            catch (CrossOrganisationAssignmentException ex)
            {
                // S74-7403 B1-companion — same-tree validation moved in-tx → 400.
                return Results.Json(new { error = ex.Message }, statusCode: 400);
            }
            catch (InvalidOperationException ex)
            {
                // S74-7403 W1 — unresolvable user/org from the in-tx ValidateSameOrganisationAsync → 400.
                return Results.BadRequest(new { error = ex.Message });
            }
            catch (OptimisticConcurrencyException ex)
            {
                return Results.Json(new
                {
                    error = "Stale version",
                    expectedVersion = ex.ExpectedVersion,
                    actualVersion = ex.ActualVersion,
                }, statusCode: 412);
            }

            context.Response.Headers.ETag = $"\"{persisted.Version}\"";
            var isFirstAssignment = predecessor is null;
            return isFirstAssignment
                ? Results.Created($"/api/admin/reporting-lines/{employeeId}/acting", MapLineResponse(persisted))
                : Results.Ok(MapLineResponse(persisted));
        })).RequireAuthorization("LocalAdminOrAbove") // S78 R9: extra ) closes TreeRootDriftRetry.RunAsync
        // S115 / TASK-11501 — CONDITIONAL 201-or-200 from the SAME shared MapLineResponse shape
        // as the PRIMARY assign (ONE record, both statuses declared; statuses byte-UNCHANGED).
        .Produces<ReportingLineResponse>(StatusCodes.Status201Created)
        .Produces<ReportingLineResponse>(StatusCodes.Status200OK);

        // ═══════════════════════════════════════════
        // Endpoint 7: DELETE /api/admin/reporting-lines/{employeeId}/acting — Remove acting manager
        // ═══════════════════════════════════════════

        app.MapDelete("/api/admin/reporting-lines/{employeeId}/acting", async (
            string employeeId,
            ReportingLineRepository repo,
            OrgScopeValidator scopeValidator,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            AuditProjectionRepository auditRepo,
            IAuditProjectionMapper<ReportingLineSuperseded> supersededAuditMapper,
            // SEC-062 — the organisation-drift guard's WARNING.
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        // S78 R9 — bounded drift-retry wrapper (see Endpoint 1), the PRIMARY DELETE's shape: a concurrent
        // transfer that drifts the employee's tree key under the advisory rolls back + retries on a fresh tx.
        await TreeRootDriftRetry.RunAsync(async () =>
        {
            var actor = context.GetActorContext();

            // 1. Validate scope. S76 B1: LocalAdminOrAbove policy → LocalAdmin floor. SEC-062: the
            //    sibling also returns the organisation it authorised, which the organisation-drift
            //    guard compares with the tree-locked organisation.
            var (allowed, reason, authorisedOrgId) = await scopeValidator.ValidateEmployeeAccessWithOrgAsync(
                actor, employeeId, StatsTidRoles.LocalAdmin, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            // 2. Parse If-Match (strict).
            if (!EtagHeaderHelper.TryParseIfMatch(context.Request, out var expectedVersion, out var headerError))
                return Results.Json(new { error = headerError }, statusCode: 428);

            // 3. Atomic tx.
            ReportingLine closed;
            try
            {
                await using var conn = connectionFactory.Create();
                await conn.OpenAsync(ct);
                // S74-7403 B1: ReadCommitted — RemoveAsync's FOR UPDATE slot lock + version check
                // read committed state correctly.
                await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
                try
                {
                    // SEC-062 — the employee's tree advisory FIRST, via the drift-guarded acquire, as on
                    // the PRIMARY DELETE (the file's global order: tree advisory → slot FOR UPDATE). A
                    // transfer takes the same advisory, so the organisation it returns is stable until
                    // we commit. No users-row lock is taken: one would come before the slot lock here,
                    // the reverse of remove-person's order (slot, then the users row). The acquire's
                    // missing or inactive employee reaches the InvalidOperationException 404 below; a
                    // drift retries.
                    var actingTreeRoot = await repo.AcquireTreeLockForEmployeeAsync(conn, tx, employeeId, ct);

                    // The organisation-drift guard: the acquired root must be the organisation the scope
                    // check authorised (a null authorisation fails closed), or a transfer committed
                    // before the acquire: roll back, 409, nothing written.
                    if (authorisedOrgId is null
                        || !string.Equals(actingTreeRoot, authorisedOrgId, StringComparison.Ordinal))
                        return await OrganisationDriftGuard.RefuseAsync(
                            tx, loggerFactory, actor, "DELETE /api/admin/reporting-lines/{employeeId}/acting", ct);

                    // S140 / TASK-14001 — `closeDate` omitted DELIBERATELY (see the PRIMARY DELETE
                    // above): no other business date exists in this operation, so the repository's
                    // injected-TimeProvider fallback is the seam.
                    closed = await repo.RemoveAsync(conn, tx, expectedVersion, employeeId, "ACTING", ct: ct);

                    // Audit row.
                    await using var auditCmd = new NpgsqlCommand(
                        """
                        INSERT INTO reporting_line_audit
                            (reporting_line_id, action, actor_id, correlation_id, version_before, version_after, metadata)
                        VALUES
                            (@lineId, @action, @actorId, @correlationId, @versionBefore, @versionAfter, @metadata::jsonb)
                        """, conn, tx);
                    auditCmd.Parameters.AddWithValue("lineId", closed.ReportingLineId);
                    auditCmd.Parameters.AddWithValue("action", "ACTING_ENDED");
                    auditCmd.Parameters.AddWithValue("actorId", actor.ActorId ?? "system");
                    auditCmd.Parameters.AddWithValue("correlationId", (object?)actor.CorrelationId ?? DBNull.Value);
                    auditCmd.Parameters.AddWithValue("versionBefore", (object)expectedVersion);
                    auditCmd.Parameters.AddWithValue("versionAfter", (object)closed.Version);
                    auditCmd.Parameters.AddWithValue("metadata", (object?)null ?? DBNull.Value);
                    await auditCmd.ExecuteNonQueryAsync(ct);

                    // Outbox event.
                    var streamId = $"reporting-line-{employeeId}";
                    var supersededEvent = new ReportingLineSuperseded
                    {
                        ReportingLineId = closed.ReportingLineId,
                        EmployeeId = closed.EmployeeId,
                        PreviousManagerId = closed.ManagerId,
                        NewManagerId = null,
                        OrganisationId = closed.OrganisationId,
                        EffectiveFrom = closed.EffectiveFrom,
                        EffectiveTo = closed.EffectiveTo!.Value,
                        RowVersion = closed.Version,
                        ActorId = actor.ActorId,
                        ActorRole = actor.ActorRole,
                        CorrelationId = actor.CorrelationId,
                    };
                    await EmitWithAuditRowAsync(
                        outbox, auditRepo, supersededAuditMapper, conn, tx, actor, streamId, supersededEvent, ct);

                    await tx.CommitAsync(ct);
                }
                catch
                {
                    await tx.RollbackAsync(ct);
                    throw;
                }
            }
            catch (OptimisticConcurrencyException ex)
            {
                return Results.Json(new
                {
                    error = "Stale version",
                    expectedVersion = ex.ExpectedVersion,
                    actualVersion = ex.ActualVersion,
                }, statusCode: 412);
            }
            catch (InvalidOperationException ex)
            {
                return Results.NotFound(new { error = ex.Message });
            }

            context.Response.Headers.ETag = $"\"{closed.Version}\"";
            return Results.NoContent();
        })).RequireAuthorization("LocalAdminOrAbove") // S78 R9: extra ) closes TreeRootDriftRetry.RunAsync
        // S115 / TASK-11501 — true 204: the declared-204-only statement (S112 convention amendment).
        .Produces(StatusCodes.Status204NoContent);

        // ═══════════════════════════════════════════
        // Endpoint 8: POST /api/admin/reporting-lines/import — Bulk HR import
        // ═══════════════════════════════════════════

        app.MapPost("/api/admin/reporting-lines/import", async (
            ImportReportingLinesRequest request,
            ReportingLineRepository repo,
            OrgScopeValidator scopeValidator,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            AuditProjectionRepository auditRepo,
            IAuditProjectionMapper<ReportingLineAssigned> assignedAuditMapper,
            IAuditProjectionMapper<ReportingLineSuperseded> supersededAuditMapper,
            IAuditProjectionMapper<ReportingLineBulkImported> bulkImportedAuditMapper,
            ILoggerFactory loggerFactory,
            // S147 / TASK-14703 (NR-1 = (a), census B5) — the departed-self guard's deny-only read + clock.
            UserRepository userRepo,
            TimeProvider timeProvider,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();
            var logger = loggerFactory.CreateLogger("StatsTid.Backend.Api.Endpoints.ReportingLineEndpoints.Import");

            // 1. Basic payload validation.
            if (string.IsNullOrWhiteSpace(request.OrganisationId))
                return Results.BadRequest(new { error = "organisationId is required" });
            if (request.Rows is null || request.Rows.Count == 0)
                return Results.BadRequest(new { error = "rows must not be empty" });

            // S76 B1 — bulk-import org-scope gap. The GlobalAdminOnly policy gates the ROLE but
            // this endpoint previously called NEITHER scope validator, so the actor's scope was
            // never bound to the declared tree root. Require that an ADMIN-grade scope
            // (LocalAdmin floor — a GlobalAdmin's GLOBAL scope clears it; a mixed-role non-admin
            // scope does not) actually covers request.OrganisationId before any write.
            var (treeAllowed, treeReason) = await scopeValidator.ValidateOrgAccessAsync(
                actor, request.OrganisationId, StatsTidRoles.LocalAdmin, ct);
            if (!treeAllowed)
                return Results.Json(new { error = "Access denied", reason = treeReason }, statusCode: 403);

            // 2. Pre-validation pass — collect per-row errors without touching the database.
            var errors = new List<object>();

            // Collect all unique user IDs for batch lookup.
            var allUserIds = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < request.Rows.Count; i++)
            {
                var row = request.Rows[i];
                if (string.IsNullOrWhiteSpace(row.EmployeeId))
                    errors.Add(new { row = i, employeeId = row.EmployeeId, managerId = row.ManagerId, reason = "employeeId is required" });
                else
                    allUserIds.Add(row.EmployeeId);

                if (string.IsNullOrWhiteSpace(row.ManagerId))
                    errors.Add(new { row = i, employeeId = row.EmployeeId, managerId = row.ManagerId, reason = "managerId is required" });
                else
                    allUserIds.Add(row.ManagerId);

                if (!string.IsNullOrWhiteSpace(row.EmployeeId) && !string.IsNullOrWhiteSpace(row.ManagerId) && row.EmployeeId == row.ManagerId)
                    errors.Add(new { row = i, employeeId = row.EmployeeId, managerId = row.ManagerId, reason = "Employee cannot be their own manager" });

                if (string.IsNullOrWhiteSpace(row.EffectiveFrom) || !DateOnly.TryParse(row.EffectiveFrom, out _))
                    errors.Add(new { row = i, employeeId = row.EmployeeId, managerId = row.ManagerId, reason = $"Invalid effectiveFrom date: '{row.EffectiveFrom}'" });
            }

            // If we already have structural errors, return early.
            if (errors.Count > 0)
                return Results.Json(new { error = "Validation failed", errors }, statusCode: 400);

            // S147 / TASK-14703 (QUAL-230 T5a; R-31, census B5, NR-1 = (a)) — a departed person cannot
            // rewrite their OWN reporting line through the bulk import. A row whose employeeId is the
            // actor writes a reporting_lines row keyed on the actor (its subject key); a row whose
            // managerId is the actor only names them as the HOLDER of authority over someone else, which
            // TASK-14712's acting-user rule makes inert from the day after the last day — classified out.
            // The import checks only the tree's ORGANISATION, so the validator's clause never sees it;
            // the guard is inline, after the structural pass and BEFORE the batch lookup and the
            // transaction. If ANY row names the actor as the employee, the actor is read once,
            // terminated-inclusive — a DENY-ONLY read (inventoried on DepartedSubject) — and a departed
            // self refuses the WHOLE import: nothing is written. "Today" is read once, only on a match.
            if (request.Rows.Any(r => DepartedSubject.IsSelf(actor.ActorId, r.EmployeeId)))
            {
                var self = await userRepo.GetByIdIncludingTerminatedAsync(actor.ActorId!, ct);
                if (self is not null && DepartedSubject.IsDeparted(self, CopenhagenBusinessDate.Today(timeProvider)))
                    return DepartedSelfRefusal(logger, actor, "POST /api/admin/reporting-lines/import");
            }

            // Batch lookup: existence + active status.
            Dictionary<string, (bool IsActive, string PrimaryOrgId)> userLookup;
            {
                await using var lookupConn = connectionFactory.Create();
                await lookupConn.OpenAsync(ct);
                await using var lookupCmd = new NpgsqlCommand(
                    "SELECT user_id, is_active, primary_org_id FROM users WHERE user_id = ANY(@ids)",
                    lookupConn);
                lookupCmd.Parameters.AddWithValue("ids", allUserIds.ToArray());
                userLookup = new Dictionary<string, (bool, string)>(StringComparer.Ordinal);
                await using var reader = await lookupCmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                {
                    var userId = reader.GetString(0);
                    var isActive = reader.GetBoolean(1);
                    var primaryOrgId = reader.GetString(2);
                    userLookup[userId] = (isActive, primaryOrgId);
                }
            }

            // Resolve unique org IDs to their Organisation (the advisory key + organisation_id).
            // S95 / ADR-035 slice 4: the tree-WALK is RETIRED — post-S92 a user's Organisation IS their
            // primary_org_id (the former ResolveOrganisationIdAsync always returned the input org), so the
            // mapping is the identity. Every primary_org_id read from an active user above is a real org,
            // so all rows resolve; the per-row "cannot resolve" guard below is now defensively unreachable
            // (kept for shape parity with the single-assign path). The batch request.OrganisationId field
            // stays — by construction every row is single-Organisation.
            var uniqueOrgIds = new HashSet<string>(userLookup.Values.Select(v => v.PrimaryOrgId), StringComparer.Ordinal);
            var orgToTreeRoot = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var orgId in uniqueOrgIds)
                orgToTreeRoot[orgId] = orgId;

            // Validate each row against lookup data.
            for (var i = 0; i < request.Rows.Count; i++)
            {
                var row = request.Rows[i];
                if (string.IsNullOrWhiteSpace(row.EmployeeId) || string.IsNullOrWhiteSpace(row.ManagerId))
                    continue; // Already caught above.

                // Employee exists and active?
                if (!userLookup.TryGetValue(row.EmployeeId, out var empInfo))
                {
                    errors.Add(new { row = i, employeeId = row.EmployeeId, managerId = row.ManagerId, reason = $"Employee '{row.EmployeeId}' not found" });
                    continue;
                }
                if (!empInfo.IsActive)
                {
                    errors.Add(new { row = i, employeeId = row.EmployeeId, managerId = row.ManagerId, reason = $"Employee '{row.EmployeeId}' is inactive" });
                    continue;
                }

                // Manager exists and active?
                if (!userLookup.TryGetValue(row.ManagerId, out var mgrInfo))
                {
                    errors.Add(new { row = i, employeeId = row.EmployeeId, managerId = row.ManagerId, reason = $"Manager '{row.ManagerId}' not found" });
                    continue;
                }
                if (!mgrInfo.IsActive)
                {
                    errors.Add(new { row = i, employeeId = row.EmployeeId, managerId = row.ManagerId, reason = $"Manager '{row.ManagerId}' is inactive" });
                    continue;
                }

                // Both resolve to the same tree root as organisationId?
                if (!orgToTreeRoot.TryGetValue(empInfo.PrimaryOrgId, out var empTreeRoot))
                {
                    errors.Add(new { row = i, employeeId = row.EmployeeId, managerId = row.ManagerId, reason = $"Cannot resolve tree root for employee '{row.EmployeeId}'" });
                    continue;
                }
                if (empTreeRoot != request.OrganisationId)
                {
                    errors.Add(new { row = i, employeeId = row.EmployeeId, managerId = row.ManagerId, reason = $"Employee '{row.EmployeeId}' belongs to tree '{empTreeRoot}', not '{request.OrganisationId}'" });
                    continue;
                }

                if (!orgToTreeRoot.TryGetValue(mgrInfo.PrimaryOrgId, out var mgrTreeRoot))
                {
                    errors.Add(new { row = i, employeeId = row.EmployeeId, managerId = row.ManagerId, reason = $"Cannot resolve tree root for manager '{row.ManagerId}'" });
                    continue;
                }
                if (mgrTreeRoot != request.OrganisationId)
                {
                    errors.Add(new { row = i, employeeId = row.EmployeeId, managerId = row.ManagerId, reason = $"Manager '{row.ManagerId}' belongs to tree '{mgrTreeRoot}', not '{request.OrganisationId}'" });
                    continue;
                }
            }

            if (errors.Count > 0)
                return Results.Json(new { error = "Validation failed", errors }, statusCode: 400);

            // 3. Atomic write pass — single ReadCommitted transaction (S74-7403 B1).
            int imported = 0, superseded = 0, skipped = 0;
            try
            {
                await using var conn = connectionFactory.Create();
                await conn.OpenAsync(ct);
                await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
                try
                {
                    // S74-7403 B1 total lock order, step 1: take the tree advisory lock ONCE upfront on
                    // the batch's declared tree root, BEFORE any user row is pinned. All rows were
                    // pre-validated to resolve to request.OrganisationId, so the whole import belongs to
                    // one tree and serializes through this one lock — bringing the bulk path to parity
                    // with the guarded single assigns under the SAME global order (advisory → user rows
                    // id-ordered FOR UPDATE → cycle guard → slot): the per-row ValidateSameOrganisationAsync
                    // below pins each edge's user pair AFTER this advisory, so a concurrent same-tree
                    // assign (also advisory-first) cannot deadlock against the import.
                    await ReportingLineRepository.AcquireTreeLockAsync(conn, tx, request.OrganisationId, ct);

                    foreach (var row in request.Rows)
                    {
                        var effectiveFrom = DateOnly.Parse(row.EffectiveFrom);

                        // Read current active PRIMARY line via the shared conn/tx.
                        ReportingLine? current;
                        {
                            await using var readCmd = new NpgsqlCommand(
                                """
                                SELECT * FROM reporting_lines
                                WHERE employee_id = @empId
                                  AND relationship = 'PRIMARY'
                                  AND effective_to IS NULL
                                """, conn, tx);
                            readCmd.Parameters.AddWithValue("empId", row.EmployeeId);
                            await using var rdr = await readCmd.ExecuteReaderAsync(ct);
                            current = await rdr.ReadAsync(ct) ? MapReaderForImport(rdr) : null;
                        }

                        // ── S74-7403 B2: VALIDATE EVERY edge IN-TX *BEFORE* the skip-existing check, so
                        //    no edge that results in an insert/supersede can bypass the manager-active +
                        //    same-tree validation. Previously a row whose manager matched the current
                        //    active edge was skipped BEFORE this validation; the validation now runs
                        //    first for every row, and only a TRUE no-op (a still-active existing edge to
                        //    the SAME manager — which inserts/supersedes nothing) is skipped afterward.
                        //    AUTHORITATIVE in-tx manager-active + same-tree validation UNDER the held tree
                        //    lock (ReadCommitted ⇒ sees the current committed user state). The out-of-tx
                        //    pre-validation (the early 400) is only a fast pre-check: a concurrent
                        //    R10-delete could have DEACTIVATED the manager (or an org transfer moved either
                        //    party out of the tree) AFTER that pre-check — inserting an edge to a
                        //    now-inactive manager would be a brand-new D9 orphan. ValidateSameOrganisationAsync
                        //    re-reads is_active = TRUE for both parties (an inactive/missing one →
                        //    InvalidOperationException), that they share a tree root
                        //    (CrossOrganisationAssignmentException otherwise), AND pins BOTH rows FOR UPDATE in
                        //    id-order (B1 — no cross-tree-edge race; under the held advisory, step 2 of the
                        //    order); either exception propagates and rolls the WHOLE batch back. We
                        //    additionally pin the resolved root to the import's declared OrganisationId (a
                        //    same-tree pair that drifted to ANOTHER tree must not be silently imported).
                        var rowTreeRoot = await repo.ValidateSameOrganisationAsync(conn, tx, row.EmployeeId, row.ManagerId, ct);
                        if (!string.Equals(rowTreeRoot, request.OrganisationId, StringComparison.Ordinal))
                            throw new CrossOrganisationAssignmentException(
                                $"Row employee '{row.EmployeeId}'/manager '{row.ManagerId}' now resolves to tree " +
                                $"'{rowTreeRoot}', not the import's declared tree '{request.OrganisationId}'.");

                        if (current is not null && current.ManagerId == row.ManagerId)
                        {
                            // TRUE no-op — same manager already actively assigned (validation above
                            // confirmed both parties active + same-tree). Nothing to insert/supersede.
                            skipped++;
                            continue;
                        }

                        // S74-7403 B2: cycle guard for each imported edge that WILL insert/supersede.
                        // The inserts already applied earlier in this tx are visible here (ReadCommitted,
                        // same tx), so a batch-internal cycle (e.g. row A→B then row B→A) is caught. On a
                        // cycle the ReportingCycleException propagates, rolling the whole import back.
                        await repo.GuardNoCycleAsync(conn, tx, row.EmployeeId, row.ManagerId, ct);

                        var newLine = new ReportingLine
                        {
                            ReportingLineId = Guid.NewGuid(),
                            EmployeeId = row.EmployeeId,
                            ManagerId = row.ManagerId,
                            OrganisationId = request.OrganisationId,
                            Relationship = "PRIMARY",
                            EffectiveFrom = effectiveFrom,
                            EffectiveTo = null,
                            Source = "HR_IMPORT",
                            Version = 1,
                            CreatedBy = actor.ActorId ?? "system",
                            // REAL CLOCK, deliberately — clock-source rule at the top of this file
                            // (S143 / QUAL-176 re-checked this site and left it here). An AUDIT/
                            // creation INSTANT with NO reader deriving a business date from it. The
                            // import's BUSINESS date is `effectiveFrom` from the request payload,
                            // not "today". (Seam: S140 / TASK-14001.)
                            CreatedAt = DateTime.UtcNow,
                        };

                        ReportingLine persisted;
                        if (current is not null)
                        {
                            // Supersede: pass current version for concurrency.
                            persisted = await repo.AssignAsync(conn, tx, current.Version, newLine, ct);
                            superseded++;
                        }
                        else
                        {
                            // First assignment.
                            persisted = await repo.AssignAsync(conn, tx, null, newLine, ct);
                            imported++;
                        }

                        // Audit row for each non-skipped row.
                        await using var auditCmd = new NpgsqlCommand(
                            """
                            INSERT INTO reporting_line_audit
                                (reporting_line_id, action, actor_id, correlation_id, version_before, version_after, metadata)
                            VALUES
                                (@lineId, 'BULK_IMPORTED', @actorId, @correlationId, @versionBefore, @versionAfter, @metadata::jsonb)
                            """, conn, tx);
                        auditCmd.Parameters.AddWithValue("lineId", persisted.ReportingLineId);
                        auditCmd.Parameters.AddWithValue("actorId", actor.ActorId ?? "system");
                        auditCmd.Parameters.AddWithValue("correlationId", (object?)actor.CorrelationId ?? DBNull.Value);
                        auditCmd.Parameters.AddWithValue("versionBefore", current is not null ? (object)current.Version : DBNull.Value);
                        auditCmd.Parameters.AddWithValue("versionAfter", (object)persisted.Version);
                        auditCmd.Parameters.AddWithValue("metadata", (object?)null ?? DBNull.Value);
                        await auditCmd.ExecuteNonQueryAsync(ct);

                        // The same events as a single assignment, so the audit page says who was moved;
                        // the batch event below carries only a count.
                        var streamId = $"reporting-line-{persisted.EmployeeId}";
                        await EmitWithAuditRowAsync(outbox, auditRepo, assignedAuditMapper, conn, tx, actor, streamId, new ReportingLineAssigned
                        {
                            ReportingLineId = persisted.ReportingLineId,
                            EmployeeId = persisted.EmployeeId,
                            ManagerId = persisted.ManagerId,
                            OrganisationId = persisted.OrganisationId,
                            Relationship = persisted.Relationship,
                            EffectiveFrom = persisted.EffectiveFrom,
                            Source = persisted.Source,
                            RowVersion = persisted.Version,
                            ActorId = actor.ActorId,
                            ActorRole = actor.ActorRole,
                            CorrelationId = actor.CorrelationId,
                        }, ct);
                        if (current is not null)
                        {
                            await EmitWithAuditRowAsync(outbox, auditRepo, supersededAuditMapper, conn, tx, actor, streamId, new ReportingLineSuperseded
                            {
                                ReportingLineId = current.ReportingLineId,
                                EmployeeId = current.EmployeeId,
                                PreviousManagerId = current.ManagerId,
                                NewManagerId = persisted.ManagerId,
                                OrganisationId = current.OrganisationId,
                                EffectiveFrom = current.EffectiveFrom,
                                EffectiveTo = persisted.EffectiveFrom,
                                RowVersion = current.Version + 1,
                                ActorId = actor.ActorId,
                                ActorRole = actor.ActorRole,
                                CorrelationId = actor.CorrelationId,
                            }, ct);
                        }
                    }

                    // The summary event for the whole batch.
                    var batchEvent = new ReportingLineBulkImported
                    {
                        BatchId = Guid.NewGuid(),
                        OrganisationId = request.OrganisationId,
                        LineCount = imported + superseded,
                        Source = "HR_IMPORT",
                        ActorId = actor.ActorId,
                        ActorRole = actor.ActorRole,
                        CorrelationId = actor.CorrelationId,
                    };
                    await EmitWithAuditRowAsync(
                        outbox, auditRepo, bulkImportedAuditMapper, conn, tx, actor,
                        $"reporting-line-import-{request.OrganisationId}", batchEvent, ct);

                    await tx.CommitAsync(ct);
                }
                catch
                {
                    await tx.RollbackAsync(ct);
                    throw;
                }
            }
            catch (CrossOrganisationAssignmentException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
            catch (ReportingCycleException ex)
            {
                // S74-7403 B2 — an imported edge (or the batch as a whole) would form a cycle. The
                // whole import rolled back; name the offending edge.
                return Results.Json(new
                {
                    error = "Import would create a reporting cycle; the whole import was rolled back",
                    offendingEmployeeId = ex.EmployeeId,
                    offendingManagerId = ex.ManagerId,
                    detail = ex.Message,
                }, statusCode: 409);
            }
            catch (OptimisticConcurrencyException)
            {
                return Results.Json(new { error = "Concurrent modification detected; retry the import" }, statusCode: 409);
            }
            catch (InvalidOperationException ex)
            {
                // S74-7403 C2-2 — the in-tx ValidateSameOrganisationAsync threw because an edge's manager (or
                // employee) is now inactive/missing, or no MAO/ORGANISATION ancestor resolves. A
                // concurrent R10-delete that deactivated the manager between the out-of-tx pre-check
                // and this in-tx validation lands here → clean 400, whole batch rolled back (no D9
                // orphan inserted to an inactive manager).
                return Results.BadRequest(new { error = "Import failed: a row's manager or employee is no longer active in this tree; refresh and retry", detail = ex.Message });
            }
            catch (Exception ex)
            {
                // SEC-041 (← QUAL-049) — the catch-all for an UNEXPECTED failure (i.e. NOT one of the
                // specific domain/concurrency cases handled above). The previous behaviour had two defects:
                //   (1) INFORMATION LEAK — it echoed the raw `ex.Message` back to the client as `detail`,
                //       which can carry internals (DB/table names, connection text, even row data). The
                //       Security invariant (confidentiality) says the client gets a GENERIC problem body;
                //       the diagnostic text stays server-side.
                //   (2) OBSERVABILITY / AUDIT BLIND SPOT — it logged NOTHING, so an operational failure
                //       vanished silently. We now record the full exception + operation context at Error
                //       level (org + row count + actor — no secrets), so the failure is diagnosable.
                // The wire contract is otherwise unchanged: still a 500 with an `error` string; only the
                // raw `detail` is dropped and the server-side log line is added.
                logger.LogError(ex,
                    "Reporting-line bulk import failed unexpectedly for organisation {OrganisationId} (rowCount={RowCount}, actor={ActorId})",
                    request.OrganisationId, request.Rows?.Count ?? 0, actor.ActorId);
                return Results.Json(new { error = "Import failed" }, statusCode: 500);
            }

            // S115 / TASK-11501 — named record (BYTE-IDENTICAL wire JSON).
            return Results.Ok(new ReportingLineImportResponse(
                Imported: imported,
                Superseded: superseded,
                Skipped: skipped,
                Total: request.Rows.Count));
        }).RequireAuthorization("GlobalAdminOnly")
        .Produces<ReportingLineImportResponse>(StatusCodes.Status200OK); // S115 / TASK-11501

        // ═══════════════════════════════════════════
        // Endpoint 8b: POST /api/admin/reporting-lines/{employeeId}/remove — Remove person
        //   from the afgrænsning WITH mandatory reassignment (S74 R10, ADR-027 D9: NO orphans).
        // ═══════════════════════════════════════════
        //
        // "Fjern medarbejder fra afgrænsning" — soft-deactivates the person AND closes the full
        // edge matrix, never leaving an active reference dangling to an inactive user. The request
        // carries a {reportEmployeeId → replacementApproverId} map. PREFLIGHT-409: if any incoming
        // PRIMARY report lacks a replacement, mutate NOTHING and return 409 with the list of report
        // ids needing reassignment. On commit (ONE atomic tx) the 5-step closure matrix runs:
        //   (1) reassign each incoming PRIMARY edge (manager_id = removed) → the supplied
        //       replacement (supersede old → assign new; ReportingLineSuperseded + ReportingLineAssigned
        //       + reporting_line_audit; the replacement passes same-tree + R8 cycle guard);
        //   (2) close incoming ACTING edges (manager_id = removed) — ReportingLineSuperseded + audit;
        //   (3) close the removed person's OWN outgoing PRIMARY/ACTING edges — Superseded + audit;
        //   (4) close manager_vikar rows where removed is absent_approver OR vikar_user —
        //       ManagerVikarEnded (APPROVER_REMOVED) + the ADR-026 sync-in-tx audit trio;
        //   (5) soft-deactivate the user (is_active = FALSE) + UserUpdated event/users_audit.
        app.MapPost("/api/admin/reporting-lines/{employeeId}/remove", async (
            string employeeId,
            RemoveWithReassignmentRequest request,
            ReportingLineRepository repo,
            ManagerVikarRepository vikarRepo,
            OrgScopeValidator scopeValidator,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            AuditProjectionRepository auditRepo,
            IAuditProjectionMapper<ReportingLineAssigned> assignedAuditMapper,
            IAuditProjectionMapper<ReportingLineSuperseded> supersededAuditMapper,
            IAuditProjectionMapper<ManagerVikarEnded> vikarEndedAuditMapper,
            IAuditProjectionMapper<UserUpdated> userUpdatedAuditMapper,
            // S140 / TASK-14001 — the server-"today" seam (TimeProvider.System in production).
            TimeProvider timeProvider,
            // S147 / TASK-14703 (P-1 (a)) — the derived departed-self guard's deny-only read + log.
            UserRepository userRepo,
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        // S78 R9 — bounded drift-retry wrapper (see Endpoint 1). The 5-step closure derives the removed
        // person's tree root inside the tx (via the drift-guarded acquire); a concurrent transfer that
        // moved them mid-acquire rolls the whole closure back + retries on a fresh tx (the drift check
        // runs BEFORE the in-tx census/closure, so a drifted attempt has NO side effects).
        await TreeRootDriftRetry.RunAsync(async () =>
        {
            var actor = context.GetActorContext();

            // 1. Validate scope: actor must cover the person being removed. S91 TASK-9102: tree-page
            //    surface opened to LocalHR — HROrAbove policy → LocalHR floor. Org-scope containment
            //    unchanged (HR stays bounded to its own org subtree; the replacement-approver edges
            //    below remain same-tree-validated, so reassignment cannot escape the actor's scope).
            //    SEC-062: the sibling also returns the organisation it authorised, which the
            //    organisation-drift guard compares with the tree-locked organisation.
            var (allowed, reason, authorisedOrgId) = await scopeValidator.ValidateEmployeeAccessWithOrgAsync(
                actor, employeeId, StatsTidRoles.LocalHR, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            // 2. Build the replacement map (report employee-id → replacement approver-id).
            //    Empty/null map ⇒ no replacements supplied.
            var replacements = request.Replacements ?? new Dictionary<string, string>();

            // 3. PREFLIGHT (read-only, mutate nothing). Find the person's INCOMING active edges
            //    (reports + acting-of) and the person's OWN outgoing active edges; and any
            //    incoming PRIMARY report that lacks a replacement → 409.
            IReadOnlyList<ReportingLine> incomingEdges = await repo.GetDirectReportsAsync(employeeId, ct);
            var incomingPrimary = incomingEdges.Where(e => e.Relationship == "PRIMARY").ToList();
            var incomingActing = incomingEdges.Where(e => e.Relationship == "ACTING").ToList();

            var missing = incomingPrimary
                .Where(e => !replacements.ContainsKey(e.EmployeeId) ||
                            string.IsNullOrWhiteSpace(replacements[e.EmployeeId]))
                .Select(e => e.EmployeeId)
                .ToList();
            if (missing.Count > 0)
            {
                return Results.Json(new
                {
                    error = "Replacement approver required for each active report before removal (ADR-027 D9: no orphans)",
                    reportsNeedingReassignment = missing,
                    reportsNeedingReassignmentCount = missing.Count,
                }, statusCode: 409);
            }

            // 3b. A replacement may not be the removed person themselves, nor one of the reports it
            //     replaces-for (that would just re-orphan / self-cycle). The R8 cycle guard inside
            //     the tx is the authoritative backstop, but reject the trivially-bad ones up front.
            foreach (var rep in incomingPrimary)
            {
                var replacement = replacements[rep.EmployeeId];
                if (string.Equals(replacement, employeeId, StringComparison.Ordinal))
                    return Results.Json(new
                    {
                        error = $"Replacement approver for '{rep.EmployeeId}' cannot be the person being removed ('{employeeId}')",
                    }, statusCode: 422);
            }

            // S74-7403 B4: the AUTHORITATIVE counts come from the in-tx census, not the preflight
            // snapshot. Declared here so the success response reports the edges actually closed.
            int reportsReassignedCount = 0;
            int actingEdgesClosedCount = 0;
            try
            {
                await using var conn = connectionFactory.Create();
                await conn.OpenAsync(ct);
                // S74-7403 B1: ReadCommitted so each post-lock read sees committed state.
                await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
                try
                {
                    // S140 / TASK-14001 (PAT-028: one operation, one date) — THE single business
                    // date for this 5-step closure, off the injected TimeProvider seam. It is the
                    // `EffectiveFrom` of every replacement PRIMARY line AND (now) the `closeDate`
                    // handed to every RemoveAsync below, whose UPDATE previously read the DATABASE
                    // clock (CURRENT_DATE). One request therefore cannot mix two clocks: the day a
                    // predecessor line closes is the day its successor opens, by construction.
                    //
                    // S142 (census row 23) — that ONE date is the COPENHAGEN calendar day, not the
                    // UTC one. Every user of this system is Danish; an admin removing a manager at
                    // 00:30 local time is on a UTC clock that still says yesterday, and would stamp
                    // yesterday's business date on every line this closure opens AND closes. The
                    // instants written alongside (created_at, the audit row, outbox ordering) stay
                    // UTC and are untouched — only the business DAY moves.
                    var today = CopenhagenBusinessDate.Today(timeProvider);

                    // ── S74-7403 B4 / S78 R9: acquire the removed person's tree lock FIRST via the
                    //    DRIFT-GUARDED acquire, then RE-READ the incoming edge census IN-TX (the
                    //    out-of-tx preflight above is only a fast pre-check). With the tree lock held for
                    //    the whole census→closure→deactivate, no concurrent assign can interleave a NEW
                    //    report assigned to the removed person after the preflight — which would otherwise
                    //    be left pointing at the now-inactive user (a brand-new orphan; ADR-027 D9). S78
                    //    R9: AcquireTreeLockForEmployeeAsync re-derives the removed person's root under the
                    //    held advisory and signals a retry on a concurrent cross-styrelse transfer
                    //    (TreeRootDriftException → TreeRootDriftRetry.RunAsync), so the lock we hold is on their
                    //    CURRENT tree root (no stale key). We then iterate the AUTHORITATIVE in-tx edge
                    //    set (not the preflight snapshot).
                    var removedTreeRoot = await repo.AcquireTreeLockForEmployeeAsync(conn, tx, employeeId, ct);

                    // SEC-062 — the organisation-drift guard, before the in-tx census: the acquired root
                    // (the removed person's organisation, stable under the advisory) must be the one the
                    // scope check authorised (a null authorisation fails closed), or a transfer committed
                    // before the acquire: roll back, 409, nothing written (the person stays active).
                    if (authorisedOrgId is null
                        || !string.Equals(removedTreeRoot, authorisedOrgId, StringComparison.Ordinal))
                        return await OrganisationDriftGuard.RefuseAsync(
                            tx, loggerFactory, actor, "POST /api/admin/reporting-lines/{employeeId}/remove", ct);

                    var incomingEdgesInTx = await repo.GetDirectReportsAsync(conn, tx, employeeId, ct);
                    var incomingPrimaryInTx = incomingEdgesInTx.Where(e => e.Relationship == "PRIMARY").ToList();
                    var incomingActingInTx = incomingEdgesInTx.Where(e => e.Relationship == "ACTING").ToList();
                    reportsReassignedCount = incomingPrimaryInTx.Count;
                    actingEdgesClosedCount = incomingActingInTx.Count;

                    // S147 / TASK-14703 (QUAL-230 T5a; R-31, P-1 (a)) — the DERIVED departed-self guard.
                    // The validator above checked the REMOVED person (a departed actor removing THEMSELVES
                    // is refused there by its R-30 clause). But this closure also rewrites every incoming
                    // report's OWN reporting line — Step 1 supersedes each PRIMARY report's line, Step 2
                    // closes each ACTING edge — so a departed actor who is one of those reports would have
                    // their own reporting_lines row rewritten by their own request. Checked on the
                    // AUTHORITATIVE in-tx census (just read under the held lock) and BEFORE Step 1, the
                    // transaction's first write (the advisory lock above is not a write): if any incoming
                    // edge's employee is the actor, the actor is read in-transaction, terminated-inclusive —
                    // a DENY-ONLY read (inventoried on DepartedSubject) — and a departed self rolls back
                    // and answers 403; nothing has been written. A replacement in the map that names the
                    // actor makes them the HOLDER of authority over someone else (TASK-14712 makes a
                    // departed holder inert) — classified out, no check. Step 4's closure of the removed
                    // person's stand-in rows, which can close the actor's own row when the removed person
                    // is the actor's stand-in, is the P-10 consequence clause — classified out. `today` is
                    // this closure's one date, read above.
                    if (incomingEdgesInTx.Any(e => DepartedSubject.IsSelf(actor.ActorId, e.EmployeeId)))
                    {
                        var self = await userRepo.GetByIdIncludingTerminatedAsync(conn, tx, actor.ActorId!, ct);
                        if (self is not null && DepartedSubject.IsDeparted(self, today))
                        {
                            await tx.RollbackAsync(ct);
                            return DepartedSelfRefusal(
                                loggerFactory.CreateLogger("StatsTid.Backend.Api.Endpoints.ReportingLineEndpoints.Remove"),
                                actor, "POST /api/admin/reporting-lines/{employeeId}/remove");
                        }
                    }

                    // Re-validate IN-TX (under the lock): every incoming PRIMARY edge must have a
                    // supplied replacement. If a NEW unreplaced report appeared since the preflight,
                    // roll back + 409 — the admin retries and the preflight will then surface it.
                    var missingInTx = incomingPrimaryInTx
                        .Where(e => !replacements.ContainsKey(e.EmployeeId) ||
                                    string.IsNullOrWhiteSpace(replacements[e.EmployeeId]) ||
                                    string.Equals(replacements[e.EmployeeId], employeeId, StringComparison.Ordinal))
                        .Select(e => e.EmployeeId)
                        .ToList();
                    if (missingInTx.Count > 0)
                    {
                        await tx.RollbackAsync(ct);
                        return Results.Json(new
                        {
                            error = "A report was assigned to this person concurrently and has no replacement; refresh and retry (ADR-027 D9: no orphans)",
                            reportsNeedingReassignment = missingInTx,
                            reportsNeedingReassignmentCount = missingInTx.Count,
                        }, statusCode: 409);
                    }

                    // ── Step 1: reassign each incoming PRIMARY edge to the supplied replacement.
                    //    Supersede the report's current PRIMARY (held by the removed person) and
                    //    assign a new PRIMARY to the replacement, in the report's own tree. The
                    //    replacement passes same-tree + the R8 cycle guard (tree lock + descendant
                    //    walk). We emit ReportingLineSuperseded (old) + ReportingLineAssigned (new)
                    //    + a reporting_line_audit row, mirroring the normal assign path.
                    foreach (var rep in incomingPrimaryInTx)
                    {
                        var replacement = replacements[rep.EmployeeId];

                        // Same-tree (in-tx so it sees the current committed users) + cycle guard.
                        // S74-7403 B1: ValidateSameOrganisationAsync pins BOTH the report + replacement `users`
                        // rows FOR UPDATE in id-order (no cross-tree-edge race). The OUTER advisory on
                        // the removed person's tree (acquired above, before the census) is ALREADY held
                        // here, and the report (a direct report) + its same-tree replacement are in that
                        // SAME tree by invariant, so these user-row pins fall UNDER the held advisory —
                        // preserving the global order (advisory → user rows id-ordered → slot).
                        //
                        // S74-7403 fix4 — NO inner per-report advisory re-acquire. The prior pass
                        // re-acquired the advisory on repTreeRoot after pinning the rows; that inverts the
                        // global advisory → rows order (rows then advisory) and can DEADLOCK with an
                        // assign already holding repTreeRoot. We rely on ValidateSameOrganisationAsync (which pins
                        // both rows FOR UPDATE) to REJECT — with CrossOrganisationAssignmentException → 400 — any
                        // replacement a concurrent transfer drove cross-tree, so no cross-tree edge is
                        // created and no rows→advisory inversion remains. The residual (a simultaneous
                        // same-new-styrelse transfer) is the same deferred in-lock hardening follow-up.
                        string repTreeRoot;
                        try
                        {
                            repTreeRoot = await repo.ValidateSameOrganisationAsync(conn, tx, rep.EmployeeId, replacement, ct);
                        }
                        catch (CrossOrganisationAssignmentException ex)
                        {
                            await tx.RollbackAsync(ct);
                            return Results.Json(new { error = ex.Message, reportEmployeeId = rep.EmployeeId }, statusCode: 400);
                        }

                        // S74-7403 Step-5a c5: the ONLY tree advisory lock held here is the removed
                        // person's (removedTreeRoot). If this report's CURRENT tree (repTreeRoot) differs,
                        // the report was transferred cross-styrelse while still reporting to the removed
                        // person (a latent cross-tree edge from that transfer). Reassigning it would mutate
                        // a DIFFERENT tree while holding only removedTreeRoot's lock — unserialized against
                        // assigns in repTreeRoot's tree (a cycle-serialization gap). REFUSE rather than
                        // mutate under the wrong lock: surface the transferred report for manual handling
                        // (consistent with R10's preflight-reject + the owner's reject-the-rare-transfer
                        // ruling). The general cross-styrelse-transfer serialization is the deferred in-lock
                        // hardening follow-up.
                        if (!string.Equals(repTreeRoot, removedTreeRoot, StringComparison.Ordinal))
                        {
                            await tx.RollbackAsync(ct);
                            return Results.Json(new
                            {
                                error = "Report has been transferred to a different styrelse and cannot be reassigned in this removal; resolve it manually first, then retry.",
                                reportEmployeeId = rep.EmployeeId,
                            }, statusCode: 409);
                        }

                        await repo.GuardNoCycleAsync(conn, tx, rep.EmployeeId, replacement, ct);

                        var newPrimary = new ReportingLine
                        {
                            ReportingLineId = Guid.NewGuid(),
                            EmployeeId = rep.EmployeeId,
                            ManagerId = replacement,
                            OrganisationId = repTreeRoot,
                            Relationship = "PRIMARY",
                            EffectiveFrom = today,
                            EffectiveTo = null,
                            Source = "MANUAL",
                            Version = 1,
                            CreatedBy = actor.ActorId ?? "system",
                            // REAL CLOCK, deliberately — clock-source rule at the top of this file
                            // (S143 / QUAL-176 re-checked this site and left it here). An AUDIT/
                            // creation INSTANT with NO reader deriving a business date from it. The
                            // BUSINESS date is `today` on EffectiveFrom above, which already comes
                            // off the injected seam. (Seam: S140 / TASK-14001.)
                            CreatedAt = DateTime.UtcNow,
                        };
                        // AssignAsync supersedes the report's current active PRIMARY (held by the
                        // removed person, version = rep.Version) and inserts the new line.
                        var persisted = await repo.AssignAsync(conn, tx, rep.Version, newPrimary, ct);

                        // Audit: SUPERSEDED on the old line, ASSIGNED on the new.
                        await InsertReportingLineAuditAsync(conn, tx, rep.ReportingLineId, "SUPERSEDED",
                            actor, versionBefore: rep.Version, versionAfter: rep.Version + 1, ct);
                        await InsertReportingLineAuditAsync(conn, tx, persisted.ReportingLineId, "ASSIGNED",
                            actor, versionBefore: null, versionAfter: persisted.Version, ct);

                        var streamId = $"reporting-line-{rep.EmployeeId}";
                        await EmitWithAuditRowAsync(outbox, auditRepo, supersededAuditMapper, conn, tx, actor, streamId, new ReportingLineSuperseded
                        {
                            ReportingLineId = rep.ReportingLineId,
                            EmployeeId = rep.EmployeeId,
                            PreviousManagerId = rep.ManagerId,
                            NewManagerId = persisted.ManagerId,
                            OrganisationId = rep.OrganisationId,
                            EffectiveFrom = rep.EffectiveFrom,
                            EffectiveTo = persisted.EffectiveFrom,
                            RowVersion = rep.Version + 1,
                            ActorId = actor.ActorId,
                            ActorRole = actor.ActorRole,
                            CorrelationId = actor.CorrelationId,
                        }, ct);
                        await EmitWithAuditRowAsync(outbox, auditRepo, assignedAuditMapper, conn, tx, actor, streamId, new ReportingLineAssigned
                        {
                            ReportingLineId = persisted.ReportingLineId,
                            EmployeeId = persisted.EmployeeId,
                            ManagerId = persisted.ManagerId,
                            OrganisationId = persisted.OrganisationId,
                            Relationship = persisted.Relationship,
                            EffectiveFrom = persisted.EffectiveFrom,
                            Source = persisted.Source,
                            RowVersion = persisted.Version,
                            ActorId = actor.ActorId,
                            ActorRole = actor.ActorRole,
                            CorrelationId = actor.CorrelationId,
                        }, ct);
                    }

                    // ── Step 2: close incoming ACTING edges (manager_id = removed). No replacement —
                    //    an acting assignment simply ends. ReportingLineSuperseded (NewManagerId=null).
                    //    S74-7403 B4: iterate the IN-TX edge set (a concurrently-added ACTING edge is
                    //    captured too, since the lock was taken before the in-tx census).
                    foreach (var act in incomingActingInTx)
                    {
                        // S140 / TASK-14001 — closed at the closure's ONE date (PAT-028).
                        var closed = await repo.RemoveAsync(
                            conn, tx, act.Version, act.EmployeeId, "ACTING", closeDate: today, ct: ct);
                        await InsertReportingLineAuditAsync(conn, tx, closed.ReportingLineId, "ACTING_ENDED",
                            actor, versionBefore: act.Version, versionAfter: closed.Version, ct);
                        await EmitWithAuditRowAsync(outbox, auditRepo, supersededAuditMapper, conn, tx, actor, $"reporting-line-{act.EmployeeId}", new ReportingLineSuperseded
                        {
                            ReportingLineId = closed.ReportingLineId,
                            EmployeeId = closed.EmployeeId,
                            PreviousManagerId = closed.ManagerId,
                            NewManagerId = null,
                            OrganisationId = closed.OrganisationId,
                            EffectiveFrom = closed.EffectiveFrom,
                            EffectiveTo = closed.EffectiveTo!.Value,
                            RowVersion = closed.Version,
                            ActorId = actor.ActorId,
                            ActorRole = actor.ActorRole,
                            CorrelationId = actor.CorrelationId,
                        }, ct);
                    }

                    // ── Step 3: close the removed person's OWN outgoing edges (where THEY are the
                    //    employee). Both PRIMARY and ACTING. Otherwise the removed person stays
                    //    "reporting to" someone while inactive.
                    var ownEdges = await repo.GetActiveByEmployeeInTxAsync(conn, tx, employeeId, ct);
                    foreach (var own in ownEdges)
                    {
                        // S140 / TASK-14001 — closed at the closure's ONE date (PAT-028).
                        var closed = await repo.RemoveAsync(
                            conn, tx, own.Version, employeeId, own.Relationship, closeDate: today, ct: ct);
                        await InsertReportingLineAuditAsync(conn, tx, closed.ReportingLineId,
                            own.Relationship == "ACTING" ? "ACTING_ENDED" : "SUPERSEDED",
                            actor, versionBefore: own.Version, versionAfter: closed.Version, ct);
                        await EmitWithAuditRowAsync(outbox, auditRepo, supersededAuditMapper, conn, tx, actor, $"reporting-line-{employeeId}", new ReportingLineSuperseded
                        {
                            ReportingLineId = closed.ReportingLineId,
                            EmployeeId = closed.EmployeeId,
                            PreviousManagerId = closed.ManagerId,
                            NewManagerId = null,
                            OrganisationId = closed.OrganisationId,
                            EffectiveFrom = closed.EffectiveFrom,
                            EffectiveTo = closed.EffectiveTo!.Value,
                            RowVersion = closed.Version,
                            ActorId = actor.ActorId,
                            ActorRole = actor.ActorRole,
                            CorrelationId = actor.CorrelationId,
                        }, ct);
                    }

                    // ── Step 4: close manager_vikar rows where the removed user is the absent
                    //    approver OR the stand-in (vikar). ManagerVikarEnded(APPROVER_REMOVED) +
                    //    the ADR-026 D2 sync-in-tx audit trio (EnqueueAndReturnId + Map + InsertAsync).
                    var vikarIds = await GetActiveVikarRowsForUserInTxAsync(conn, tx, employeeId, ct);
                    foreach (var vikarId in vikarIds)
                    {
                        var closed = await vikarRepo.CloseAsync(conn, tx, vikarId, today, ct);
                        if (closed is null) continue; // closed concurrently — nothing to emit.

                        var endedEvent = new ManagerVikarEnded
                        {
                            VikarId = closed.VikarId,
                            AbsentApproverId = closed.AbsentApproverId,
                            VikarUserId = closed.VikarUserId,
                            UntilDate = closed.UntilDate,
                            Reason = closed.Reason,
                            OrganisationId = closed.OrganisationId,
                            EffectiveTo = closed.EffectiveTo!.Value,
                            EndReason = "APPROVER_REMOVED",
                            RowVersion = closed.Version,
                            ActorId = actor.ActorId,
                            ActorRole = actor.ActorRole,
                            CorrelationId = actor.CorrelationId,
                        };
                        var endedOutboxId = await outbox.EnqueueAndReturnIdAsync(
                            conn, tx, $"reporting-line-{closed.AbsentApproverId}", endedEvent, ct);
                        var endedAuditCtx = new AuditProjectionContext(
                            ActorId: actor.ActorId,
                            ActorPrimaryOrgId: actor.OrgId,
                            CorrelationId: actor.CorrelationId,
                            OccurredAt: new DateTimeOffset(endedEvent.OccurredAt),
                            ResolvedTargetOrgId: endedEvent.OrganisationId);
                        var endedAuditRow = vikarEndedAuditMapper.Map(endedEvent, endedAuditCtx);
                        await auditRepo.InsertAsync(conn, tx, endedEvent.EventId, endedOutboxId,
                            endedEvent.EventType, endedAuditRow, endedAuditCtx, ct);
                    }

                    // ── Step 5: soft-deactivate the user. is_active = FALSE + users_audit DEACTIVATED
                    //    + UserUpdated event. (The edge work above REPLACES the plain
                    //    ReportingLineManagerDeactivated-only behaviour of the AdminEndpoints PUT
                    //    deactivation path — here we have already closed both directions.)
                    long newUserVersion;
                    {
                        await using var deactCmd = new NpgsqlCommand(
                            """
                            UPDATE users
                               SET is_active = FALSE, version = version + 1, updated_at = NOW()
                             WHERE user_id = @userId AND is_active = TRUE
                            RETURNING version
                            """, conn, tx);
                        deactCmd.Parameters.AddWithValue("userId", employeeId);
                        var versionObj = await deactCmd.ExecuteScalarAsync(ct);
                        if (versionObj is null)
                        {
                            // Already inactive (or gone) — nothing to deactivate; the edge closure
                            // above is still valid (idempotent cleanup). Roll back to keep the op
                            // all-or-nothing and surface a clear 409.
                            await tx.RollbackAsync(ct);
                            return Results.Json(new { error = $"User '{employeeId}' is not an active user." }, statusCode: 409);
                        }
                        newUserVersion = (long)versionObj;
                    }

                    // users_audit row — action 'UPDATED' (the table's CHECK allows
                    // CREATED/UPDATED/DELETED/SUPERSEDED; deactivation is an is_active UPDATE,
                    // mirroring the AdminEndpoints PUT deactivation audit shape).
                    await using (var userAuditCmd = new NpgsqlCommand(
                        """
                        INSERT INTO users_audit (
                            user_id, action, previous_data, new_data,
                            version_before, version_after, actor_id, actor_role)
                        VALUES (
                            @userId, 'UPDATED', @previousData::jsonb, @newData::jsonb,
                            @versionBefore, @versionAfter, @actorId, @actorRole)
                        """, conn, tx))
                    {
                        userAuditCmd.Parameters.AddWithValue("userId", employeeId);
                        userAuditCmd.Parameters.AddWithValue("previousData",
                            System.Text.Json.JsonSerializer.Serialize(new { isActive = true }));
                        userAuditCmd.Parameters.AddWithValue("newData",
                            System.Text.Json.JsonSerializer.Serialize(new { isActive = false, removedViaReassignment = true }));
                        userAuditCmd.Parameters.AddWithValue("versionBefore", newUserVersion - 1);
                        userAuditCmd.Parameters.AddWithValue("versionAfter", newUserVersion);
                        userAuditCmd.Parameters.AddWithValue("actorId", actor.ActorId ?? "system");
                        userAuditCmd.Parameters.AddWithValue("actorRole", actor.ActorRole ?? "unknown");
                        await userAuditCmd.ExecuteNonQueryAsync(ct);
                    }

                    // UserUpdated event (is_active flip) — the existing user-lifecycle event;
                    // there is no dedicated UserDeactivated event family.
                    // S74-7403 B5: UserUpdated IS cataloged TENANT_TARGETED, so it must carry an
                    // ADR-026 audit_projection row. Use the sync-in-tx trio (EnqueueAndReturnId + Map
                    // + InsertAsync), mirroring the canonical AdminEndpoints PUT user-update path —
                    // a plain EnqueueAsync would emit the event with NO audit_projection row.
                    var userUpdatedEvent = new UserUpdated
                    {
                        UserId = employeeId,
                        ActorId = actor.ActorId,
                        ActorRole = actor.ActorRole,
                        CorrelationId = actor.CorrelationId,
                    };
                    var userUpdatedOutboxId = await outbox.EnqueueAndReturnIdAsync(
                        conn, tx, $"user-{employeeId}", userUpdatedEvent, ct);
                    // ResolvedTargetOrgId: the removed person's tree root (TENANT_TARGETED visibility);
                    // the UserUpdated event carries no PrimaryOrgId here, so the mapper falls back to
                    // this context value (it throws if both are null).
                    var userUpdatedAuditCtx = new AuditProjectionContext(
                        ActorId: actor.ActorId,
                        ActorPrimaryOrgId: actor.OrgId,
                        CorrelationId: actor.CorrelationId,
                        OccurredAt: new DateTimeOffset(userUpdatedEvent.OccurredAt),
                        ResolvedTargetOrgId: removedTreeRoot);
                    var userUpdatedAuditRow = userUpdatedAuditMapper.Map(userUpdatedEvent, userUpdatedAuditCtx);
                    await auditRepo.InsertAsync(conn, tx, userUpdatedEvent.EventId, userUpdatedOutboxId,
                        userUpdatedEvent.EventType, userUpdatedAuditRow, userUpdatedAuditCtx, ct);

                    await tx.CommitAsync(ct);
                }
                catch
                {
                    await tx.RollbackAsync(ct);
                    throw;
                }
            }
            catch (ReportingCycleException ex)
            {
                return Results.Json(new { error = ex.Message }, statusCode: 409);
            }
            catch (CrossOrganisationAssignmentException ex)
            {
                // S74-7403 — a replacement is in a different reporting tree than its report → 400.
                return Results.Json(new { error = ex.Message }, statusCode: 400);
            }
            catch (InvalidOperationException ex)
            {
                // S74-7403 W1 — a replacement (or the removed person) cannot be resolved to an
                // Organisation tree root (missing/inactive user, or no MAO/ORGANISATION ancestor) →
                // clean 400 rather than a 500. The whole closure rolled back.
                return Results.BadRequest(new { error = ex.Message });
            }
            catch (OptimisticConcurrencyException ex)
            {
                return Results.Json(new
                {
                    error = "Stale version — the edge matrix changed concurrently; refresh and retry",
                    expectedVersion = ex.ExpectedVersion,
                    actualVersion = ex.ActualVersion,
                }, statusCode: 412);
            }

            // S115 / TASK-11501 — named record (BYTE-IDENTICAL wire JSON).
            return Results.Ok(new RemoveWithReassignmentResponse(
                Removed: employeeId,
                ReportsReassigned: reportsReassignedCount,
                ActingEdgesClosed: actingEdgesClosedCount));
        })).RequireAuthorization("HROrAbove") // S91 TASK-9102: tree-page surface opened to LocalHR. S78 R9: extra ) closes TreeRootDriftRetry.RunAsync
        .Produces<RemoveWithReassignmentResponse>(StatusCodes.Status200OK); // S115 / TASK-11501

        // ═══════════════════════════════════════════
        // S94 / TASK-9402 (ADR-035 OQ6): the enforcement-mode admin surface (GET + PUT
        // /api/admin/reporting-lines/tree/{organisationId}/settings) was RETIRED here — the
        // REQUIRED-mode enforcement machinery is gone end-to-end (table + repo + 428 gate). The
        // flat-authority model (CanApprove = edge OR HR/Admin-over-emp-Org) needs no per-tree toggle.
        // ═══════════════════════════════════════════

        // ═══════════════════════════════════════════
        // Endpoint 11: GET /api/reporting-lines/delegate — Get active self-delegation status
        // ═══════════════════════════════════════════

        app.MapGet("/api/reporting-lines/delegate", async (
            ReportingLineRepository repo,
            ManagerVikarRepository vikarRepo,
            DbConnectionFactory connectionFactory,
            // S140 / TASK-14001 — the server-"today" seam (TimeProvider.System in production).
            TimeProvider timeProvider,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();
            var actorId = actor.ActorId;
            if (string.IsNullOrEmpty(actorId))
                return Results.Json(new { error = "Actor identity required" }, statusCode: 401);

            // S74 storage cutover: the active self-delegation is now ONE manager_vikar row
            // owned by the actor (absent_approver_id = actor). The contract is byte-stable.
            var vikar = await vikarRepo.GetActiveByApproverAnyDateAsync(actorId, ct);
            if (vikar is null)
            {
                // S116 / TASK-11600 — named record (BYTE-IDENTICAL wire JSON). ONE record for
                // BOTH branches: a STABLE key set, nulls + an empty list on the inactive branch.
                return Results.Ok(new DelegationStatusResponse(
                    Active: false,
                    ActingManagerId: null,
                    EffectiveFrom: null,
                    EffectiveTo: null,
                    DelegatedEmployees: Array.Empty<DelegatedEmployeeItem>()));
            }

            // Re-derive delegatedEmployees[] DYNAMICALLY (R4 / Codex W3): the actor's CURRENT
            // PRIMARY reports for which the vikar is currently effective (until_date >= today),
            // EXCLUDING any report already superseded by an admin (non-self) ACTING line —
            // matching the POST's existing skip. Done in ONE query: actor's active PRIMARY
            // reports LEFT-anti-joined against any active admin ACTING for the same employee.
            // S140 / TASK-14001 — the request's one business date, off the injected TimeProvider
            // seam (PAT-008 / PAT-028). S142 (census row 24): that date is the COPENHAGEN calendar
            // day. `until_date` is an INCLUSIVE Danish business date written by the create handlers
            // (rows 26/28) and swept by DelegationExpiryService (row 42); asking "is this stand-in
            // effective now?" on a different calendar than the one that wrote and expires it would
            // keep an already-expired stand-in answering "active" for the first hour or two of each
            // Danish day.
            var today = CopenhagenBusinessDate.Today(timeProvider);
            var isEffectiveNow = vikar.UntilDate >= today;

            var delegatedEmployeeIds = new List<string>();
            if (isEffectiveNow)
            {
                await using var conn = connectionFactory.Create();
                await conn.OpenAsync(ct);
                await using var cmd = new NpgsqlCommand(
                    """
                    SELECT rl.employee_id
                    FROM reporting_lines rl
                    WHERE rl.manager_id = @actorId
                      AND rl.relationship = 'PRIMARY'
                      AND rl.effective_to IS NULL
                      AND NOT EXISTS (
                          SELECT 1 FROM reporting_lines admin_act
                          WHERE admin_act.employee_id = rl.employee_id
                            AND admin_act.relationship = 'ACTING'
                            AND admin_act.effective_to IS NULL
                            AND admin_act.source <> 'SELF_DELEGATION')
                    ORDER BY rl.employee_id
                    """, conn);
                cmd.Parameters.AddWithValue("actorId", actorId);
                await using var reader = await cmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                    delegatedEmployeeIds.Add(reader.GetString(0));
            }

            var employeeIds = new HashSet<string>(delegatedEmployeeIds, StringComparer.Ordinal);
            var displayNames = await LookupDisplayNamesAsync(connectionFactory, employeeIds, ct);

            // S142 (census row 25) — the delegation's reported start date is a BUSINESS date derived
            // from a stored INSTANT: manager_vikar.created_at is a TIMESTAMPTZ, read back by Npgsql
            // as a UTC DateTime. The instant is NOT moved (instants stay UTC — audit ordering
            // depends on it); what moves is the CALENDAR DAY it is attributed to. It must be the
            // same Copenhagen day the create handlers echoed as `effectiveFrom` (rows 26/28), or a
            // delegation created at 00:30 Danish time answers one date from the POST and the
            // PREVIOUS date from this GET — the QUAL-164 disagreement.
            //
            // S143 / QUAL-176 — THIS IS THE DATE-DERIVING READER the clock-source rule at the top of
            // this file names. Because this line exists, the two manager_vikar creates (Endpoints 12
            // and 14) stamp created_at from the INJECTED TimeProvider rather than DateTime.UtcNow:
            // the displayed date and the echoed date now trace to ONE clock read, which is also what
            // makes this value pinnable in a test (see
            // tests/StatsTid.Tests.Regression/ReportingLine/DelegationEffectiveFromClockPinTests.cs).
            // If a future change stops deriving a date from created_at here, that rule's YES-branch
            // loses its only reader and the two creates may go back to the real clock.
            //
            // The conversion itself is CopenhagenBusinessDate.FromInstant (TASK-14311) — the one
            // sanctioned instant→business-date crossing, and the only copy of the DST arithmetic.
            // This site used to hand-roll it (TimeZoneInfo.ConvertTime through
            // CopenhagenBusinessDate.Zone, with a SpecifyKind to pin the stored value's
            // interpretation); that inline copy was individually plausible and therefore exactly the
            // kind that drifts silently — a local fixed +01:00 assumption is the QUAL-005 bug. The
            // SpecifyKind is not lost, it moved INTO the argument: Npgsql hands back a TIMESTAMPTZ as
            // a UTC-kind DateTime, and stating the kind explicitly stops the DateTimeOffset
            // constructor from silently applying the host's local offset if that ever changes.
            var vikarEffectiveFrom = CopenhagenBusinessDate.FromInstant(
                new DateTimeOffset(DateTime.SpecifyKind(vikar.CreatedAt, DateTimeKind.Utc)));

            // S116 / TASK-11600 — named record (BYTE-IDENTICAL wire JSON; the SAME record as the
            // inactive branch above — the stable key set is what makes ONE record possible).
            return Results.Ok(new DelegationStatusResponse(
                Active: true,
                ActingManagerId: vikar.VikarUserId,
                EffectiveFrom: vikarEffectiveFrom,
                EffectiveTo: vikar.UntilDate,
                DelegatedEmployees: delegatedEmployeeIds.Select(empId => new DelegatedEmployeeItem(
                    EmployeeId: empId,
                    DisplayName: displayNames.GetValueOrDefault(empId)))));
        }).RequireAuthorization("LeaderOrAbove")
        .Produces<DelegationStatusResponse>(StatusCodes.Status200OK); // S116 / TASK-11600

        // ═══════════════════════════════════════════
        // Endpoint 12: POST /api/reporting-lines/delegate — Self-service delegation
        // ═══════════════════════════════════════════

        app.MapPost("/api/reporting-lines/delegate", async (
            DelegateRequest request,
            ReportingLineRepository repo,
            ManagerVikarRepository vikarRepo,
            RoleAssignmentRepository roleRepo,
            OrganizationRepository orgRepo,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            AuditProjectionRepository auditRepo,
            IAuditProjectionMapper<ManagerVikarCreated> vikarCreatedAuditMapper,
            // S140 / TASK-14001 — the server-"today" seam (TimeProvider.System in production).
            TimeProvider timeProvider,
            // S147 / TASK-14703 (P-1, census B14) — the departed-self guard's deny-only read + log.
            UserRepository userRepo,
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        // S78 R9 (BLOCKER 1) — the self-service /delegate CREATE is an employee-current-root mutator
        // (it keys on the SELF-DELEGATING MANAGER's CURRENT tree root, same class as the admin-vikar
        // create + the assigns), so it gets the SAME bounded drift-retry: if the drift-guarded acquire
        // (Step 1b below) detects a concurrent cross-styrelse transfer drifted the advisory key, the
        // attempt rolls back (no side effects — the drift check precedes every FOR UPDATE/mutation) and
        // re-runs on a fresh tx re-keyed on the manager's NEW root. (The /delegate DELETE/revoke keys on
        // the PERSISTED organisation_id for revoke-safety and is deliberately NOT re-keyed.)
        await TreeRootDriftRetry.RunAsync(async () =>
        {
            var actor = context.GetActorContext();
            var actorId = actor.ActorId;
            if (string.IsNullOrEmpty(actorId))
                return Results.Json(new { error = "Actor identity required" }, statusCode: 401);

            // 1. Parse and validate effectiveTo date.
            if (!DateOnly.TryParse(request.EffectiveTo, out var effectiveTo))
                return Results.BadRequest(new { error = $"Invalid effectiveTo date: '{request.EffectiveTo}'" });

            // S140 / TASK-14001 (PAT-028) — the delegation's start date IS "today", read ONCE off
            // the injected TimeProvider seam and reused for both the `effectiveTo > today`
            // validation and the echoed `effectiveFrom` in the response.
            //
            // S142 (census row 26) — "today" is the COPENHAGEN calendar day. This is a
            // VALIDATOR-REFUSAL site: on the UTC clock a manager delegating at 00:30 Danish time is
            // told their own next Danish workday is "not after today" and refused, and the date
            // echoed back is yesterday's. It moves in the SAME commit as the status read (row 25),
            // the revokes (rows 27/29) and the expiry sweep (row 42), so no stand-in can be created
            // on one calendar and expired on another.
            //
            // S143 / QUAL-176 — ONE CLOCK READ serves this whole operation (PAT-028: "one operation,
            // one date"). `now` is the single read; the row's created_at INSTANT is `now` itself, and
            // the BUSINESS DATE is derived from that same captured moment via FromInstant — never by
            // reading the clock a second time.
            //
            // Why one read and not two adjacent ones. Until TASK-14311 this handler read the clock
            // twice, and the two reads sat ~180 lines apart with a BLOCKING advisory lock (Step 1)
            // and half a dozen queries between them. If local midnight ticked in that gap the row was
            // FILED under one Danish day and DISPLAYED under another — the POST echoing today while
            // the GET (which derives the displayed date from created_at) showed tomorrow — with no
            // error anywhere to signal it. Moving the reads adjacent shrank that window but did not
            // close it: two reads of a correct clock still disagree across a tick. One read cannot.
            //
            // The conversion is ONE-WAY (ADR-041): the instant becomes a day here; the day is never
            // converted back into an instant.
            var now = timeProvider.GetUtcNow();
            var createdAtInstant = now.UtcDateTime;
            var effectiveFrom = CopenhagenBusinessDate.FromInstant(now);
            if (effectiveTo <= effectiveFrom)
                return Results.BadRequest(new { error = "effectiveTo must be after today" });

            // 2. Cannot delegate to self.
            if (string.Equals(actorId, request.ActingManagerId, StringComparison.Ordinal))
                return Results.BadRequest(new { error = "Cannot delegate to yourself" });

            // S147 / TASK-14703 (QUAL-230 T5a; R-31, census B14, P-1) — a departed manager cannot appoint
            // a stand-in for THEMSELVES. The row this route writes is keyed on the actor
            // (manager_vikar.absent_approver_id = the actor, its subject key), and the resolver honours
            // that stand-in ahead of escalation (S74 R3a) while the deactivation never closes it — so a
            // departed manager's live token could otherwise decide who signs their team's months after
            // they left. The subject is the actor by construction, so the guard always applies: one
            // terminated-inclusive read of the actor — DENY-ONLY (inventoried on DepartedSubject) — BEFORE
            // the transaction and its tree lock; a departed self answers 403 and no row is written. A
            // self that cannot be read is not refused here (the tree derivation below answers as before).
            // `today` is the handler's ONE clock read: the Copenhagen day of `now`, above.
            {
                var self = await userRepo.GetByIdIncludingTerminatedAsync(actorId, ct);
                if (self is not null && DepartedSubject.IsDeparted(self, effectiveFrom))
                    return DepartedSelfRefusal(
                        loggerFactory.CreateLogger("StatsTid.Backend.Api.Endpoints.ReportingLineEndpoints.DelegateCreate"),
                        actor, "POST /api/reporting-lines/delegate");
            }

            // NOTE (S76 / TASK-7601, Step-7a c1 BLOCKER): the active-vikar 409 pre-check was
            // REMOVED from here and moved IN-LOCK (after the no-reports 400 guard). The D15
            // restructure had hoisted the 409 to PRECEDE the (now in-lock) no-reports 400, which
            // flipped the COMBINED state "active vikar AND zero direct reports" from the ORIGINAL
            // 400 ("no reports to delegate") to a 409 — a contract regression for the live S51
            // self-service UI (R2). Restoring the ORIGINAL relative order (no-reports 400 FIRST,
            // then active-vikar 409) keeps the /delegate error contract byte-stable. The 409 is
            // now read in-lock after directReports (see Step 4b below); the in-tx INSERT collision
            // (uq_manager_vikar_active) remains the authoritative 409.

            // NOTE (S76 / TASK-7601 fix-forward, Step-5a c1 B2): the actor's PRIMARY direct-report
            // list (step 3), the "no reports" guard, AND the vikar eligibility/coverage census
            // (steps 5+6) are NOW read IN-LOCK (inside the tx, after the tree advisory lock) — see
            // below. A pre-lock snapshot of the report list left a phantom gap: a report assigned
            // by a concurrent tx (committed after a pre-lock census but before this tx took the
            // lock) would NOT be coverage-checked yet would be auto-exposed through the vikar. The
            // RESPONSE/contract stays byte-stable (the same 400/409 messages, the same
            // {delegatedCount, skippedCount, actingManagerId, effectiveFrom, effectiveTo} shape).

            // 7. Atomic tx (ADR-018 D3): create ONE manager_vikar row + emit ManagerVikarCreated
            //    + audit, replacing the per-report SELF_DELEGATION ACTING fan-out (S74 storage
            //    cutover). The vikar covers the actor's CURRENT + FUTURE reports automatically;
            //    the resolver derives effective coverage at routing time. delegatedCount /
            //    skippedCount stay in the response (contract-stable): delegated = reports the
            //    vikar effectively covers now (no admin ACTING superseding them); skipped =
            //    reports already held by an admin (non-self) ACTING — matching the old skip at
            //    the per-report fan-out (Codex W3).
            // organisation_id: the actor's reporting tree. The AUTHORITATIVE root comes from the
            // in-tx ValidateSameOrganisationAsync below (S76 / TASK-7601 D15 hardening) — NOT a pre-tx read.
            int delegated = 0, skipped = 0;
            ManagerVikar createdVikar;
            try
            {
            await using (var conn = connectionFactory.Create())
            {
                await conn.OpenAsync(ct);
                // S76 / TASK-7601 (Deliverable B) — FULL D15 lock discipline, mirroring the assign
                // path (S74-7403). ReadCommitted (NOT RepeatableRead): the tx's first statement is the
                // SELECT pg_advisory_xact_lock that BLOCKS until the lock is granted; a RepeatableRead
                // snapshot pinned there would not see a competing vikar/edge committed during the wait.
                // ReadCommitted gives each post-lock statement a fresh snapshot — correct for a
                // lock-serialized critical section (the FOR UPDATE pins + uq_manager_vikar_active still
                // hold). The contract is BYTE-STABLE: request {actingManagerId, effectiveTo}, response
                // {delegatedCount, skippedCount, actingManagerId, effectiveFrom, effectiveTo}, the 409
                // on active, and every 400 message are all unchanged.
                await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
                try
                {
                    // ── D15 TOTAL LOCK ORDER (identical to the assign path): (1) tree advisory lock →
                    //    (2) the two user rows id-ordered FOR UPDATE (inside ValidateSameOrganisationAsync) →
                    //    (3) cycle guard → (4) the manager_vikar INSERT. No user row is locked before the
                    //    advisory, so a tx parked on the advisory holds no user row (deadlock-safe).
                    //
                    // Step 1 (S78 R9 BLOCKER 1): take the tree-wide advisory lock FIRST via the
                    //    DRIFT-GUARDED acquire on the actor's (absent approver's / self-delegating
                    //    manager's) CURRENT tree root. It derives the root UNLOCKED, acquires the advisory,
                    //    then RE-DERIVES under the held lock and throws TreeRootDriftException if a
                    //    concurrent cross-styrelse transfer moved the actor in between (→ the
                    //    TreeRootDriftRetry.RunAsync wrapper rolls back + retries on a fresh tx re-keyed on
                    //    the NEW root). This replaces the prior unguarded ResolveEmployeeTreeRootInTxAsync +
                    //    raw AcquireTreeLockAsync, which could hold a STALE key. The held advisory key is now
                    //    provably the actor's current tree root, so the in-lock D15 discipline below
                    //    (same-tree validation, cycle guard, report/coverage census) all run under a
                    //    non-stale key. The advisory is still taken BEFORE any user-row FOR UPDATE.
                    await repo.AcquireTreeLockForEmployeeAsync(conn, tx, actorId, ct);

                    // Step 2: SECURITY (ADR-027 D2 — S74-7402 B1) — the vikar MUST be in the SAME
                    // styrelse as the absent approver (the actor). Now validated IN-TX under the held
                    // advisory, pinning BOTH user rows FOR UPDATE so neither party can be transferred
                    // between the check and the INSERT (the cross-tree-edge race). Returns the
                    // AUTHORITATIVE common tree root used for the row + event.
                    var organisationId = await repo.ValidateSameOrganisationAsync(conn, tx, actorId, request.ActingManagerId, ct);

                    // Step 3: cycle guard (D15) — a report/descendant of the actor cannot be the vikar
                    // (it would let a subordinate gain approve-authority over the actor's own reports
                    // via the resolver). The actor is the "employee" anchor; the vikar is the "manager".
                    // A NON-descendant leader (the normal self-delegation target) is NOT rejected.
                    await repo.GuardNoCycleAsync(conn, tx, actorId, request.ActingManagerId, ct);

                    // Step 4 (S76 / TASK-7601 fix-forward, Step-5a c1 B2): the actor's PRIMARY direct
                    // reports read IN-LOCK (same conn/tx, under the held advisory). A report assigned
                    // by a concurrent tx that committed before this tx took the lock is SEEN here, so
                    // the coverage census below cannot leave an UNCOVERED report auto-exposed through
                    // the vikar (the phantom gap). The "no reports" 400 stays byte-stable.
                    var directReports = (await repo.GetDirectReportsAsync(conn, tx, actorId, ct))
                        .Where(r => r.Relationship == "PRIMARY").ToList();
                    if (directReports.Count == 0)
                    {
                        await tx.RollbackAsync(ct);
                        return Results.BadRequest(new { error = "You have no direct reports to delegate" });
                    }

                    // Step 4b (S76 / TASK-7601, Step-7a c1 BLOCKER fix): the active-vikar 409
                    // pre-check — relocated to fire AFTER the no-reports 400 guard, restoring
                    // byte-stability with the pre-S76 contract. For an actor with zero direct
                    // reports, /delegate returns 400 ("no reports") REGARDLESS of whether they
                    // hold an active vikar — exactly as the original (S74-close) ordering did. This
                    // is a friendly upfront read (its own connection, same as the original pre-lock
                    // check) — NOT the authority for the 409; the in-tx INSERT collision
                    // (uq_manager_vikar_active, surfaced below) remains the authoritative 409.
                    // Contract-stable message + status unchanged.
                    {
                        var existingVikar = await vikarRepo.GetActiveByApproverAnyDateAsync(actorId, ct);
                        if (existingVikar is not null)
                        {
                            await tx.RollbackAsync(ct);
                            return Results.Json(new { error = "Active self-delegation already exists; revoke it first" }, statusCode: 409);
                        }
                    }

                    // Step 5+6 (IN-LOCK): the acting manager (vikar) holds a qualifying LocalLeader+
                    // role AND its org-scope covers ALL of the actor's CURRENT direct reports. Run on
                    // the SAME conn/tx under the advisory so a concurrent report-assign / role-or-scope
                    // revocation committed before the lock is reflected (byte-identical 400 messages).
                    var (notEligible, uncoveredEmployees) = await EvaluateVikarCoverageInTxAsync(
                        conn, tx, request.ActingManagerId, actorId, repo, ct);
                    if (notEligible)
                    {
                        await tx.RollbackAsync(ct);
                        return Results.BadRequest(new { error = $"Acting manager '{request.ActingManagerId}' does not hold a qualifying role (LocalLeader or above)" });
                    }
                    if (uncoveredEmployees.Count > 0)
                    {
                        await tx.RollbackAsync(ct);
                        return Results.BadRequest(new
                        {
                            error = "Acting manager's org-scope does not cover all direct reports",
                            uncoveredEmployeeIds = uncoveredEmployees,
                            uncoveredCount = uncoveredEmployees.Count,
                        });
                    }

                    // delegatedCount / skippedCount computed INSIDE the write tx (same conn/tx,
                    // under ReadCommitted, after the advisory) so the response reflects the committed
                    // state — a concurrent admin-ACTING change cannot make the response stale (Codex W).
                    foreach (var report in directReports)
                    {
                        await using var existingCmd = new NpgsqlCommand(
                            """
                            SELECT 1 FROM reporting_lines
                            WHERE employee_id = @empId
                              AND relationship = 'ACTING'
                              AND effective_to IS NULL
                              AND source <> 'SELF_DELEGATION'
                            LIMIT 1
                            """, conn, tx);
                        existingCmd.Parameters.AddWithValue("empId", report.EmployeeId);
                        var hasAdminActing = await existingCmd.ExecuteScalarAsync(ct);
                        if (hasAdminActing is not null) skipped++;
                        else delegated++;
                    }

                    var newVikar = new ManagerVikar
                    {
                        VikarId = Guid.NewGuid(),
                        AbsentApproverId = actorId,
                        VikarUserId = request.ActingManagerId,
                        UntilDate = effectiveTo,               // INCLUSIVE "til og med" (R4a)
                        Reason = "ANDET",                       // DelegateRequest carries no reason → default
                        OrganisationId = organisationId,
                        Version = 1,
                        CreatedBy = actorId,
                        // INJECTED SEAM under RULE A (S143 / QUAL-176) — rules at the top of this
                        // file. This stamp MUST move: it HAS a date-deriving reader. GET
                        // /api/reporting-lines/delegate (Endpoint 11) reports this delegation's
                        // `effectiveFrom` by converting THIS created_at to a Copenhagen calendar day.
                        // Until S143 the POST echoed `effectiveFrom` off the injected provider while
                        // the row was stamped from DateTime.UtcNow — one displayed date, two clocks —
                        // which left the displayed value unpinnable in a test.
                        //
                        // REUSES `now`, the handler's ONE clock read (top of this handler); the echoed
                        // `effectiveFrom` is derived from that same captured moment. One read means
                        // the filed date and the displayed date cannot straddle a midnight tick.
                        //
                        // STILL AN INSTANT, STILL UTC (ADR-041): only the SOURCE moved. It is NOT
                        // converted to a calendar day here; the GET does that, once, on read. The
                        // delegation's BUSINESS dates remain `effectiveFrom` and `effectiveTo`.
                        CreatedAt = createdAtInstant,
                    };

                    createdVikar = await vikarRepo.CreateAsync(conn, tx, newVikar, ct);

                    var createdEvent = new ManagerVikarCreated
                    {
                        VikarId = createdVikar.VikarId,
                        AbsentApproverId = createdVikar.AbsentApproverId,
                        VikarUserId = createdVikar.VikarUserId,
                        UntilDate = createdVikar.UntilDate,
                        Reason = createdVikar.Reason,
                        OrganisationId = createdVikar.OrganisationId,
                        RowVersion = createdVikar.Version,
                        ActorId = actor.ActorId,
                        ActorRole = actor.ActorRole,
                        CorrelationId = actor.CorrelationId,
                    };
                    // ADR-018 D3 + ADR-026 D2: event + audit-projection row + state in ONE tx.
                    // EnqueueAndReturnIdAsync captures the outbox_id so audit_projection.outbox_id
                    // aligns with the global outbox sequence; the mapper derives target_org_id from
                    // the event's organisation_id (TENANT_TARGETED).
                    var createdOutboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"reporting-line-{actorId}", createdEvent, ct);
                    var createdAuditCtx = new AuditProjectionContext(
                        ActorId: actor.ActorId,
                        ActorPrimaryOrgId: actor.OrgId,
                        CorrelationId: actor.CorrelationId,
                        OccurredAt: new DateTimeOffset(createdEvent.OccurredAt),
                        ResolvedTargetOrgId: createdEvent.OrganisationId);
                    var createdAuditRow = vikarCreatedAuditMapper.Map(createdEvent, createdAuditCtx);
                    await auditRepo.InsertAsync(conn, tx, createdEvent.EventId, createdOutboxId, createdEvent.EventType, createdAuditRow, createdAuditCtx, ct);

                    await tx.CommitAsync(ct);
                }
                catch (OptimisticConcurrencyException)
                {
                    // Lost the race to a concurrent active create (uq_manager_vikar_active) —
                    // surface the same 409 the upfront check would have.
                    await tx.RollbackAsync(ct);
                    return Results.Json(new { error = "Active self-delegation already exists; revoke it first" }, statusCode: 409);
                }
                catch
                {
                    await tx.RollbackAsync(ct);
                    throw;
                }
            }
            }
            catch (CrossOrganisationAssignmentException)
            {
                // S76 / TASK-7601 (Deliverable B) — same-tree validation moved IN-TX; a cross-tree
                // vikar → the SAME byte-stable 400 the pre-tx ValidateSameOrganisationAsync emitted.
                return Results.BadRequest(new { error = "Vikar must be in the same styrelse (tree) as you" });
            }
            catch (ReportingCycleException)
            {
                // S76 / TASK-7601 — the NEW D15 cycle guard: the chosen vikar is the actor or a
                // descendant. Surfaced as a 400 (a malformed self-delegation choice), consistent with
                // the other in-tx validation rejections on this endpoint (the contract has no 409 for
                // this case — 409 is reserved for the existing active-delegation collision).
                return Results.BadRequest(new { error = "Vikar must not be one of your own reports (a subordinate cannot stand in for you)" });
            }
            catch (InvalidOperationException)
            {
                // ValidateSameOrganisationAsync / AcquireTreeLockForEmployeeAsync throw when a user/org cannot
                // be resolved to an Organisation tree root (inactive/missing user or org, or no
                // MAO/ORGANISATION ancestor) → clean 400 (byte-stable with the prior pre-tx message),
                // never a 500. Layer 2 (the authority predicate) fails closed on the same condition.
                return Results.BadRequest(new { error = "Could not validate the vikar's styrelse (tree); ensure the vikar is an active user in your styrelse" });
            }

            // S116 / TASK-11600 — named record, swapped INSIDE the retry lambda (S115 precedent).
            return Results.Ok(new DelegationCreateResponse(
                DelegatedCount: delegated,
                SkippedCount: skipped,
                ActingManagerId: request.ActingManagerId,
                EffectiveFrom: effectiveFrom,
                EffectiveTo: effectiveTo));
        })).RequireAuthorization("LeaderOrAbove") // S78 R9: extra ) closes TreeRootDriftRetry.RunAsync
        .Produces<DelegationCreateResponse>(StatusCodes.Status200OK); // S116 / TASK-11600

        // ═══════════════════════════════════════════
        // Endpoint 13: DELETE /api/reporting-lines/delegate — Revoke self-delegation
        //
        // S83 / ADR-027 D18→D19 — the self-revoke is now SERIALIZED on the revoke subject's tree
        // under the SHARED revoke-safe drift-guarded acquire (AcquireRevokeTreeLocksAsync). Pre-S83 it
        // took NO advisory at all (just a RepeatableRead snapshot), so a concurrent cross-styrelse
        // transfer of the self-delegating manager, or a key-sharing in-tree mutator, could proceed with
        // no mutual exclusion against the revoke. It now ALWAYS locks the PERSISTED
        // manager_vikar.organisation_id (the immutable revoke-authority anchor — survives an
        // inactive/transferred subject) and, when derivable, the subject's CURRENT root too (drift-
        // guarded). The drift guard wraps the body in TreeRootDriftRetry.RunAsync (a concurrent transfer
        // committing mid-acquire → rollback + retry on a fresh tx). The cheap existence probe is taken
        // PRE-lock (it also carries the persisted root used to KEY the advisory); a missing active row
        // → the existing 404 (behavior-equivalent to the prior post-close null check).
        // ═══════════════════════════════════════════

        app.MapDelete("/api/reporting-lines/delegate", async (
            ReportingLineRepository repo,
            ManagerVikarRepository vikarRepo,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            AuditProjectionRepository auditRepo,
            IAuditProjectionMapper<ManagerVikarEnded> vikarEndedAuditMapper,
            // S140 / TASK-14001 — the server-"today" seam (TimeProvider.System in production).
            TimeProvider timeProvider,
            // S147 / TASK-14703 (P-1, census B15) — the departed-self guard's deny-only read + log.
            UserRepository userRepo,
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();
            var actorId = actor.ActorId;
            if (string.IsNullOrEmpty(actorId))
                return Results.Json(new { error = "Actor identity required" }, statusCode: 401);

            // Cheap pre-lock existence probe — a 404 here avoids taking the tree lock when there is no
            // active self-delegation (a double-revoke / stale UI). It carries the PERSISTED tree root
            // used to KEY the revoke-safe advisory (the actor may have transferred/deactivated, so the
            // persisted column — not a live users derivation — is the stable anchor). For self-
            // delegation the absent approver == the actor, so we key on the actor.
            var probe = await vikarRepo.GetActiveByApproverAnyDateAsync(actorId, ct);
            if (probe is null)
                return Results.NotFound(new { error = "No active self-delegation to revoke" });

            // S140 / TASK-14001 (PAT-028) — the ONE date this revoke closes the row at, off the injected
            // TimeProvider seam; the same value reaches the row's effective_to and (via `closed`) the
            // ManagerVikarEnded event's EffectiveTo.
            // S142 (census row 27) — the COPENHAGEN calendar day: `effective_to` is an end-exclusive
            // business boundary (ADR-018 D9) and must be stamped on the same calendar the create handler
            // (row 26) opened the row on.
            // S147 / TASK-14703 — HOISTED here from inside the transaction so the departed-self guard
            // below and the close read the SAME single value (PAT-028: read before the connection and
            // transaction open). A drift retry reuses it: one operation, one date.
            var today = CopenhagenBusinessDate.Today(timeProvider);

            // S147 / TASK-14703 (QUAL-230 T5a; R-31, census B15, P-1) — a departed manager cannot clear
            // their OWN stand-in row (manager_vikar.absent_approver_id = the actor — the probe above read
            // exactly that). The subject is the actor by construction, so the guard always applies: one
            // terminated-inclusive read of the actor — DENY-ONLY (inventoried on DepartedSubject) — after
            // the probe and BEFORE the transaction; a departed self answers 403 and the row stays open.
            {
                var self = await userRepo.GetByIdIncludingTerminatedAsync(actorId, ct);
                if (self is not null && DepartedSubject.IsDeparted(self, today))
                    return DepartedSelfRefusal(
                        loggerFactory.CreateLogger("StatsTid.Backend.Api.Endpoints.ReportingLineEndpoints.DelegateRevoke"),
                        actor, "DELETE /api/reporting-lines/delegate");
            }

            // S83 — bounded drift-retry wrapper: the in-tx body re-keys from scratch on a concurrent
            // transfer that drifts the subject's current root under the advisory.
            return await TreeRootDriftRetry.RunAsync(async () =>
            {
                await using var conn = connectionFactory.Create();
                await conn.OpenAsync(ct);
                // ReadCommitted: the advisory is the tx's first lock-bearing statement (consistent with
                // the assign/create/admin-revoke paths); a RepeatableRead snapshot pinned before the
                // lock would not observe a competing mutation committed during the lock wait.
                await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
                try
                {
                    // (1) Take the revoke-safe tree advisories FIRST (before any read/mutation): the
                    //     persisted root ALWAYS + the subject's current root when derivable (drift-
                    //     guarded). Serializes this revoke against in-tree mutators / a transfer.
                    await repo.AcquireRevokeTreeLocksAsync(conn, tx, probe.OrganisationId, actorId, ct);

                    // S74 storage cutover: close the actor's single active manager_vikar row + emit
                    // ManagerVikarEnded, one atomic tx (ADR-018 D3). revokedCount stays in the response
                    // (contract-stable) — set to the number of CURRENT PRIMARY reports the vikar covered
                    // (excluding admin-ACTING-superseded ones), or 1 if it covered none but the row existed.
                    // coveredCount read INSIDE the write tx (same conn/tx) so the response reflects the
                    // committed state — no separate-connection staleness (Codex W). It reads active
                    // reporting_lines, unchanged by the vikar close.
                    int coveredCount;
                    await using (var countCmd = new NpgsqlCommand(
                        """
                        SELECT COUNT(*) FROM reporting_lines rl
                        WHERE rl.manager_id = @actorId
                          AND rl.relationship = 'PRIMARY'
                          AND rl.effective_to IS NULL
                          AND NOT EXISTS (
                              SELECT 1 FROM reporting_lines admin_act
                              WHERE admin_act.employee_id = rl.employee_id
                                AND admin_act.relationship = 'ACTING'
                                AND admin_act.effective_to IS NULL
                                AND admin_act.source <> 'SELF_DELEGATION')
                        """, conn, tx))
                    {
                        countCmd.Parameters.AddWithValue("actorId", actorId);
                        coveredCount = Convert.ToInt32(await countCmd.ExecuteScalarAsync(ct) ?? 0);
                    }

                    // `today` — the handler's ONE date (read above the S147 guard; see there).
                    var closed = await vikarRepo.CloseByApproverAsync(conn, tx, actorId, today, ct);
                    if (closed is null)
                    {
                        // Lost a race to a concurrent revoke/expiry between the probe and the lock — the
                        // row is already closed. Byte-stable with the prior post-close null check.
                        await tx.RollbackAsync(ct);
                        return Results.NotFound(new { error = "No active self-delegation to revoke" });
                    }

                    var endedEvent = new ManagerVikarEnded
                    {
                        VikarId = closed.VikarId,
                        AbsentApproverId = closed.AbsentApproverId,
                        VikarUserId = closed.VikarUserId,
                        UntilDate = closed.UntilDate,
                        Reason = closed.Reason,
                        OrganisationId = closed.OrganisationId,
                        EffectiveTo = closed.EffectiveTo!.Value,
                        EndReason = "REVOKED",
                        RowVersion = closed.Version,
                        ActorId = actor.ActorId,
                        ActorRole = actor.ActorRole,
                        CorrelationId = actor.CorrelationId,
                    };
                    // ADR-018 D3 + ADR-026 D2: event + audit-projection row + state in ONE tx.
                    var endedOutboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"reporting-line-{actorId}", endedEvent, ct);
                    var endedAuditCtx = new AuditProjectionContext(
                        ActorId: actor.ActorId,
                        ActorPrimaryOrgId: actor.OrgId,
                        CorrelationId: actor.CorrelationId,
                        OccurredAt: new DateTimeOffset(endedEvent.OccurredAt),
                        ResolvedTargetOrgId: endedEvent.OrganisationId);
                    var endedAuditRow = vikarEndedAuditMapper.Map(endedEvent, endedAuditCtx);
                    await auditRepo.InsertAsync(conn, tx, endedEvent.EventId, endedOutboxId, endedEvent.EventType, endedAuditRow, endedAuditCtx, ct);

                    await tx.CommitAsync(ct);

                    // S116 / TASK-11600 — named record, swapped INSIDE the retry lambda (S115
                    // precedent). A GENUINE 200-with-body — NOT a 204.
                    return Results.Ok(new DelegationRevokeResponse(
                        RevokedCount: coveredCount > 0 ? coveredCount : 1));
                }
                catch
                {
                    await tx.RollbackAsync(ct);
                    throw;
                }
            });
        }).RequireAuthorization("LeaderOrAbove")
        .Produces<DelegationRevokeResponse>(StatusCodes.Status200OK); // S116 / TASK-11600

        // ═══════════════════════════════════════════
        // Endpoint 13b: GET /api/admin/reporting-lines/{managerId}/vikar — the SINGLE-manager active
        // vikar read (S76b / TASK-7603, BLOCKER 3). The unified EditPersonDrawer is opened from the
        // UserManagement LIST (no tree context), so LifecycleSections cannot get `activeVikar` from a
        // tree roster row — without this read an away-manager would show NO vikar and could not revoke
        // it. Serves the manager's OWN active manager_vikar row (effective_to IS NULL) + the stand-in's
        // display name, mirroring the roster's `outgoingVikar` shape; null/200 when none. Read-only /
        // additive. Scope: LocalAdminOrAbove + the admin org-scope covers the manager's primary org
        // (the same floor as the admin-on-behalf POST/DELETE on this path).
        // ═══════════════════════════════════════════

        app.MapGet("/api/admin/reporting-lines/{managerId}/vikar", async (
            string managerId,
            ManagerVikarRepository vikarRepo,
            UserRepository userRepo,
            OrgScopeValidator scopeValidator,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();
            if (string.IsNullOrEmpty(actor.ActorId))
                return Results.Json(new { error = "Actor identity required" }, statusCode: 401);

            // Authorize against the manager's CURRENT primary org at the LocalHR floor (S91 TASK-9102:
            // tree-page surface opened to LocalHR; a below-HR scope covering the styrelse cannot read
            // this surface — mirrors the POST/DELETE gate). Org-scope containment unchanged.
            var managerUser = await userRepo.GetByIdAsync(managerId, ct);
            if (managerUser is null)
                return Results.NotFound(new { error = $"Manager '{managerId}' not found" });
            var (allowed, reason) = await scopeValidator.ValidateOrgAccessAsync(
                actor, managerUser.PrimaryOrgId, StatsTidRoles.LocalHR, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            // S115 / TASK-11501 — named records: the activeVikar member is ALWAYS emitted
            // (null-or-object; a STABLE envelope with one nullable-COMPLEX member — the S113
            // filter auto-excludes it from `required`). BYTE-IDENTICAL wire JSON.
            var active = await vikarRepo.GetActiveByApproverWithVikarNameAsync(managerId, ct);
            if (active is null)
                return Results.Ok(new ActiveVikarResponse(null));

            var (vikar, vikarDisplayName) = active.Value;
            return Results.Ok(new ActiveVikarResponse(new ActiveVikarInfo(
                VikarUserId: vikar.VikarUserId,
                VikarDisplayName: vikarDisplayName,
                UntilDate: vikar.UntilDate,
                Reason: vikar.Reason)));
        }).RequireAuthorization("HROrAbove") // S91 TASK-9102: tree-page surface opened to LocalHR
        .Produces<ActiveVikarResponse>(StatusCodes.Status200OK); // S115 / TASK-11501

        // ═══════════════════════════════════════════
        // Endpoint 14: POST /api/admin/reporting-lines/{managerId}/vikar — admin-on-behalf vikar
        // (S76 / TASK-7601, Deliverable A). An admin plants a stand-in (vikar) for an absent
        // manager. This is an ADR-027 D13/D14 AUTHORIZATION surface: the resulting manager_vikar row
        // GRANTS the vikar approve/reject/reopen authority over the manager's reports. The FULL
        // create-authority contract runs in ONE atomic tx under the tree advisory lock.
        // ═══════════════════════════════════════════

        app.MapPost("/api/admin/reporting-lines/{managerId}/vikar", async (
            string managerId,
            AdminVikarRequest request,
            ReportingLineRepository repo,
            ManagerVikarRepository vikarRepo,
            OrgScopeValidator scopeValidator,
            RoleAssignmentRepository roleRepo,
            OrganizationRepository orgRepo,
            UserRepository userRepo,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            AuditProjectionRepository auditRepo,
            IAuditProjectionMapper<ManagerVikarCreated> vikarCreatedAuditMapper,
            // S140 / TASK-14001 — the server-"today" seam (TimeProvider.System in production).
            TimeProvider timeProvider,
            // S147 / TASK-14703 (P-1, census B16) — the departed-self guard's log.
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        // S78 R9 — bounded drift-retry wrapper (see Endpoint 1). The vikar-CREATE keys on the absent
        // manager's CURRENT tree root (an employee-current derivation, like the assigns) — so it carries
        // the same S74-7403 stale-key risk and gets the drift guard. (The vikar-REVOKE deliberately keys
        // on the PERSISTED organisation_id for revoke-safety and is NOT re-keyed — see that endpoint.)
        await TreeRootDriftRetry.RunAsync(async () =>
        {
            var actor = context.GetActorContext();
            if (string.IsNullOrEmpty(actor.ActorId))
                return Results.Json(new { error = "Actor identity required" }, statusCode: 401);

            // 0. Parse + validate the body.
            if (string.IsNullOrWhiteSpace(request.VikarUserId))
                return Results.BadRequest(new { error = "vikarUserId is required" });
            if (!DateOnly.TryParse(request.EffectiveTo, out var effectiveTo))
                return Results.BadRequest(new { error = $"Invalid effectiveTo date: '{request.EffectiveTo}'" });
            // S140 / TASK-14001 (PAT-028) — the admin-created vikar's start date IS "today", read
            // ONCE off the injected TimeProvider seam and reused for both the `effectiveTo > today`
            // validation and the echoed `effectiveFrom` in the response. This is the read the
            // admin-vikar suite's echoed-date assertion depends on, which is why the seam must
            // reach here.
            //
            // S142 (census row 28) — the COPENHAGEN calendar day, same shape and same reason as the
            // self-service create (row 26): a validator refusal and an echoed business date, both
            // of which must speak the Danish calendar the admin is working in.
            //
            // S143 / QUAL-176 — ONE CLOCK READ for the whole operation, exactly as the self-service
            // create above (PAT-028). `now` is the single read; created_at is `now`, and the BUSINESS
            // DATE comes from that same captured moment via FromInstant. Until TASK-14311 this
            // handler read the clock twice, ~135 lines apart across a BLOCKING advisory lock, so a
            // midnight tick in that gap filed the row under one Danish day and displayed it under
            // another. The conversion is ONE-WAY (ADR-041).
            var now = timeProvider.GetUtcNow();
            var createdAtInstant = now.UtcDateTime;
            var effectiveFrom = CopenhagenBusinessDate.FromInstant(now);
            if (effectiveTo <= effectiveFrom)
                return Results.BadRequest(new { error = "effectiveTo must be after today" });
            // A manager cannot stand in for themselves; the vikar must differ from the manager.
            if (string.Equals(request.VikarUserId, managerId, StringComparison.Ordinal))
                return Results.BadRequest(new { error = "Vikar must differ from the manager" });

            // Reason: the manager_vikar.reason CHECK admits FERIE/SYGDOM/ORLOV/TJENESTEREJSE/ANDET.
            // Default to ANDET when omitted; reject an out-of-set value (422-style 400) rather than
            // surfacing a raw 23514 from the INSERT.
            var reason = string.IsNullOrWhiteSpace(request.Reason) ? "ANDET" : request.Reason!;
            var allowedReasons = new HashSet<string>(StringComparer.Ordinal)
                { "FERIE", "SYGDOM", "ORLOV", "TJENESTEREJSE", "ANDET" };
            if (!allowedReasons.Contains(reason))
                return Results.BadRequest(new { error = $"Invalid reason '{reason}' (FERIE/SYGDOM/ORLOV/TJENESTEREJSE/ANDET)" });

            // S76 / TASK-7601 fix-forward (Step-5a c1 B1) — the manager must EXIST (active). Cheap
            // pre-lock NOT-FOUND so a typo doesn't take the tree lock; the lock-stable org is
            // re-resolved IN-TX below (a transfer cannot move the manager out from under the admin
            // gate between this read and the INSERT).
            var managerUser = await userRepo.GetByIdAsync(managerId, ct);
            if (managerUser is null)
                return Results.NotFound(new { error = $"Manager '{managerId}' not found" });

            // S147 / TASK-14703 (QUAL-230 T5a; R-31, census B16, P-1) — a departed HR or admin actor who is
            // also a manager cannot appoint a stand-in for THEMSELVES through the admin path: when the
            // route's managerId is the actor, the row written is keyed on the actor
            // (manager_vikar.absent_approver_id, its subject key). Inline, before the transaction; it
            // reuses the route's active-only manager read just above (a DEACTIVATED self has already
            // answered 404), so it refuses the self still active but past their last day. A body
            // VikarUserId naming the actor only makes them the HOLDER of authority over someone else's
            // team (TASK-14712 makes a departed holder inert) — classified out, no check. `today` is the
            // handler's ONE clock read: the Copenhagen day of `now`, above.
            if (DepartedSubject.IsSelf(actor.ActorId, managerUser.UserId)
                && DepartedSubject.IsDeparted(managerUser, effectiveFrom))
                return DepartedSelfRefusal(
                    loggerFactory.CreateLogger("StatsTid.Backend.Api.Endpoints.ReportingLineEndpoints.AdminVikarCreate"),
                    actor, "POST /api/admin/reporting-lines/{managerId}/vikar");

            // (v-preflight) Fast 409 if the manager already has an active vikar (friendly upfront
            //     check; the DB partial-unique uq_manager_vikar_active is the by-construction
            //     backstop INSIDE the tx). NOTE: this is a fast-path only — the authoritative
            //     409 is the in-tx INSERT collision (OptimisticConcurrencyException), so a vikar
            //     created by a concurrent tx between here and the lock is still rejected.
            if (await vikarRepo.GetActiveByApproverAnyDateAsync(managerId, ct) is not null)
                return Results.Json(new { error = "Manager already has an active vikar; revoke it first" }, statusCode: 409);

            // The atomic create — FULL D15 lock discipline (mirrors the self-delegate + assign paths).
            // S76 / TASK-7601 fix-forward (Step-5a c1 B1): ALL authorization + coverage now runs
            // INSIDE the tx, AFTER the tree advisory lock. Order: root → lock → admin-scope (in-tx
            // manager org) → vikar-coverage census (in-tx report list) → same-tree → cycle → INSERT.
            // A concurrent report-assign / role-or-scope revocation that commits before this tx takes
            // the lock is SEEN by the in-lock census; one still in flight is BLOCKED on the same tree
            // advisory until this tx commits. So no unauthorized vikar grant can be left committed.
            ManagerVikar createdVikar;
            try
            {
                await using var conn = connectionFactory.Create();
                await conn.OpenAsync(ct);
                // ReadCommitted: the advisory lock is the tx's first statement (see the self-delegate
                // rationale). Lock order: (1) tree advisory → (2) the two user rows id-ordered
                // FOR UPDATE (in ValidateSameOrganisationAsync) → (3) cycle guard → (4) manager_vikar INSERT.
                await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
                try
                {
                    // Step 1 (S78 R9): take the tree-wide advisory lock FIRST (before ANY auth/census
                    //   read) via the DRIFT-GUARDED acquire on the MANAGER's tree root (the absent
                    //   approver). It re-derives the root under the held lock and signals a retry on a
                    //   concurrent cross-styrelse transfer of the manager (TreeRootDriftException →
                    //   TreeRootDriftRetry.RunAsync), so the in-lock admin-scope/coverage/same-tree checks all
                    //   run under the manager's CURRENT, non-stale tree key.
                    var managerTreeRoot = await repo.AcquireTreeLockForEmployeeAsync(conn, tx, managerId, ct);

                    // (i) IN-LOCK admin-scope check. Resolve the manager's CURRENT primary org IN-TX
                    //     (so a concurrent cross-styrelse transfer cannot move them out from under the
                    //     gate) and run the FLOORED ValidateOrgAccessAsync at the LocalHR floor
                    //     (S91 TASK-9102 — tree-page surface opened to LocalHR): a below-HR scope
                    //     covering the manager's styrelse cannot satisfy this gate. Org-scope
                    //     containment unchanged. A scope revocation that committed before the lock is seen.
                    var managerOrgInTx = await ResolveManagerPrimaryOrgInTxAsync(conn, tx, managerId, ct);
                    if (managerOrgInTx is null)
                    {
                        await tx.RollbackAsync(ct);
                        return Results.NotFound(new { error = $"Manager '{managerId}' not found" });
                    }
                    var (orgAllowed, orgReason) = await scopeValidator.ValidateOrgAccessAsync(
                        actor, managerOrgInTx, StatsTidRoles.LocalHR, ct);
                    if (!orgAllowed)
                    {
                        await tx.RollbackAsync(ct);
                        return Results.Json(new { error = "Access denied", reason = orgReason }, statusCode: 403);
                    }

                    // (ii)+(iii) IN-LOCK vikar eligibility + report coverage. The report list is read
                    //     IN-TX UNDER the held advisory (EvaluateVikarCoverageInTxAsync), so a
                    //     concurrent report-assign cannot slip an UNCOVERED report past this check —
                    //     the phantom gap the external lens flagged. Active-ness of the vikar is
                    //     enforced by the per-employee is_active = TRUE reads + the same-tree FOR
                    //     UPDATE below.
                    var (notEligible, uncovered) = await EvaluateVikarCoverageInTxAsync(
                        conn, tx, request.VikarUserId, managerId, repo, ct);
                    if (notEligible)
                    {
                        await tx.RollbackAsync(ct);
                        return Results.BadRequest(new { error = $"Vikar '{request.VikarUserId}' does not hold a qualifying role (LocalLeader or above)" });
                    }
                    if (uncovered.Count > 0)
                    {
                        await tx.RollbackAsync(ct);
                        return Results.BadRequest(new
                        {
                            error = "Vikar's org-scope does not cover all of the manager's reports",
                            uncoveredEmployeeIds = uncovered,
                            uncoveredCount = uncovered.Count,
                        });
                    }

                    // (iv) Step 2: the vikar MUST be SAME-TREE as the manager — validated IN-TX under
                    //      the advisory, pinning BOTH user rows FOR UPDATE (the cross-tree-edge race).
                    //      Returns the AUTHORITATIVE common tree root for the row + event. A cross-tree
                    //      vikar → CrossOrganisationAssignmentException → 400.
                    var organisationId = await repo.ValidateSameOrganisationAsync(conn, tx, managerId, request.VikarUserId, ct);

                    // (iv) Step 3: cycle guard — a report/descendant of the manager cannot be the vikar
                    //      (a subordinate must not gain approve-authority over their own manager's
                    //      reports via the resolver). The manager is the "employee" anchor; the vikar
                    //      is the "manager". → ReportingCycleException → 400.
                    await repo.GuardNoCycleAsync(conn, tx, managerId, request.VikarUserId, ct);

                    var newVikar = new ManagerVikar
                    {
                        VikarId = Guid.NewGuid(),
                        AbsentApproverId = managerId,              // the absent manager (path)
                        VikarUserId = request.VikarUserId,         // the stand-in
                        UntilDate = effectiveTo,                   // INCLUSIVE "til og med" (R4a)
                        Reason = reason,
                        OrganisationId = organisationId,
                        Version = 1,
                        CreatedBy = actor.ActorId,                 // the ADMIN created it (audit trail)
                        // INJECTED SEAM under RULE A (S143 / QUAL-176) — rules at the top of this
                        // file. Same shape and same reason as the self-service create (Endpoint 12):
                        // an admin-created stand-in is read back through the SAME
                        // GET /api/reporting-lines/delegate (Endpoint 11), which derives the
                        // delegation's displayed `effectiveFrom` from THIS created_at. Writer and
                        // reader must therefore share one clock; before S143 the echoed date came
                        // off the injected provider and the stored stamp off DateTime.UtcNow.
                        //
                        // REUSES `now`, the handler's ONE clock read (top of this handler); the echoed
                        // `effectiveFrom` is derived from that same captured moment.
                        //
                        // STILL AN INSTANT, STILL UTC (ADR-041): only the SOURCE moved. The vikar's
                        // BUSINESS dates remain `effectiveFrom` and `effectiveTo` / UntilDate.
                        CreatedAt = createdAtInstant,
                    };

                    // (v) Atomic INSERT — a concurrent second active vikar collides on
                    //     uq_manager_vikar_active (23505) → OptimisticConcurrencyException → 409.
                    createdVikar = await vikarRepo.CreateAsync(conn, tx, newVikar, ct);

                    var createdEvent = new ManagerVikarCreated
                    {
                        VikarId = createdVikar.VikarId,
                        AbsentApproverId = createdVikar.AbsentApproverId,
                        VikarUserId = createdVikar.VikarUserId,
                        UntilDate = createdVikar.UntilDate,
                        Reason = createdVikar.Reason,
                        OrganisationId = createdVikar.OrganisationId,
                        RowVersion = createdVikar.Version,
                        ActorId = actor.ActorId,                   // the ADMIN, not the manager
                        ActorRole = actor.ActorRole,
                        CorrelationId = actor.CorrelationId,
                    };
                    // (vi) ADR-018 D3 + ADR-026 D2: event + audit row + state in ONE tx. The audit
                    //      context actor = the ADMIN (actor.ActorId / actor.OrgId), NOT {managerId} —
                    //      the S71 lesson (the audit row attributes the operator's org, while the
                    //      TARGET org stays the manager's tree via the event's OrganisationId).
                    var createdOutboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"reporting-line-{managerId}", createdEvent, ct);
                    var createdAuditCtx = new AuditProjectionContext(
                        ActorId: actor.ActorId,
                        ActorPrimaryOrgId: actor.OrgId,
                        CorrelationId: actor.CorrelationId,
                        OccurredAt: new DateTimeOffset(createdEvent.OccurredAt),
                        ResolvedTargetOrgId: createdEvent.OrganisationId);
                    var createdAuditRow = vikarCreatedAuditMapper.Map(createdEvent, createdAuditCtx);
                    await auditRepo.InsertAsync(conn, tx, createdEvent.EventId, createdOutboxId, createdEvent.EventType, createdAuditRow, createdAuditCtx, ct);

                    await tx.CommitAsync(ct);
                }
                catch (OptimisticConcurrencyException)
                {
                    await tx.RollbackAsync(ct);
                    return Results.Json(new { error = "Manager already has an active vikar; revoke it first" }, statusCode: 409);
                }
                catch
                {
                    await tx.RollbackAsync(ct);
                    throw;
                }
            }
            catch (CrossOrganisationAssignmentException)
            {
                return Results.BadRequest(new { error = "Vikar must be in the same styrelse (tree) as the manager" });
            }
            catch (ReportingCycleException)
            {
                return Results.BadRequest(new { error = "Vikar must not be one of the manager's own reports (a subordinate cannot stand in for them)" });
            }
            catch (InvalidOperationException)
            {
                return Results.BadRequest(new { error = "Could not validate the vikar's styrelse (tree); ensure both the manager and the vikar are active users in the same styrelse" });
            }

            // S115 / TASK-11501 — named record (BYTE-IDENTICAL wire JSON).
            return Results.Ok(new AdminVikarCreatedResponse(
                VikarId: createdVikar.VikarId,
                ManagerId: managerId,
                VikarUserId: createdVikar.VikarUserId,
                EffectiveFrom: effectiveFrom,
                EffectiveTo: effectiveTo,
                Reason: createdVikar.Reason));
        })).RequireAuthorization("HROrAbove") // S91 TASK-9102: tree-page surface opened to LocalHR. S78 R9: extra ) closes TreeRootDriftRetry.RunAsync
        .Produces<AdminVikarCreatedResponse>(StatusCodes.Status200OK); // S115 / TASK-11501 — a 200 (not 201) by contract

        // ═══════════════════════════════════════════
        // Endpoint 15: DELETE /api/admin/reporting-lines/{managerId}/vikar — admin revokes the
        // manager's active vikar (S76 / TASK-7601, Deliverable A). REVOKE-SAFE: it must stay
        // possible to revoke even after the manager or the vikar has gone INACTIVE — so the
        // revoke-authority anchor is the PERSISTED manager_vikar.organisation_id (NOT
        // ValidateSameOrganisationAsync, which requires ACTIVE users).
        //
        // S76 / TASK-7601 fix-forward (Step-5a c1 B3 + WARNING): the authorize→close pair is now
        // ATOMIC and in-lock. The active row is read FOR UPDATE INSIDE the tx under the tree
        // advisory lock, the actor is authorized against THAT EXACT row's persisted
        // organisation_id (the SOLE anchor — the old "current-manager-org OR persisted-root"
        // fallback is REMOVED; it widened authority across two domains), and only then is the same
        // pinned row closed. A concurrent close/recreate cannot swap the row between authorize and
        // close. Required: (a) the actor's admin scope covers the persisted tree root + (b) an
        // active row exists (else 404). The vikar's current activeness / coverage are NOT re-checked.
        // ═══════════════════════════════════════════

        app.MapDelete("/api/admin/reporting-lines/{managerId}/vikar", async (
            string managerId,
            ReportingLineRepository repo,
            ManagerVikarRepository vikarRepo,
            OrgScopeValidator scopeValidator,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            AuditProjectionRepository auditRepo,
            IAuditProjectionMapper<ManagerVikarEnded> vikarEndedAuditMapper,
            // S140 / TASK-14001 — the server-"today" seam (TimeProvider.System in production).
            TimeProvider timeProvider,
            // S147 / TASK-14703 (P-1, census B17) — the departed-self guard's deny-only read + log.
            UserRepository userRepo,
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();
            if (string.IsNullOrEmpty(actor.ActorId))
                return Results.Json(new { error = "Actor identity required" }, statusCode: 401);

            // Cheap pre-lock existence probe — a 404 here avoids taking the tree lock for a manager
            // with no active vikar (a typo / double-revoke). It carries the persisted tree root used
            // to KEY the advisory lock (the manager may be inactive, so we cannot re-resolve the tree
            // from the users row). The AUTHORITATIVE row is the in-lock FOR UPDATE re-read below.
            // The probe stays OUTSIDE the drift-retry — it is an existence check + the persisted root,
            // both stable across a retry.
            var probe = await vikarRepo.GetActiveByApproverAnyDateAsync(managerId, ct);
            if (probe is null)
                return Results.NotFound(new { error = "No active vikar to revoke for this manager" });

            // S140 / TASK-14001 (PAT-028) — the ONE date this revoke closes the row at, off the injected
            // TimeProvider seam; the same value reaches the row's effective_to and (via `closed`) the
            // ManagerVikarEnded event's EffectiveTo.
            // S142 (census row 29) — the COPENHAGEN calendar day, same reason as the self-service revoke
            // (row 27).
            // S147 / TASK-14703 — HOISTED here from inside the transaction so the departed-self guard
            // below and the close read the SAME single value (PAT-028: read before the connection and
            // transaction open). A drift retry reuses it: one operation, one date.
            var today = CopenhagenBusinessDate.Today(timeProvider);

            // S147 / TASK-14703 (QUAL-230 T5a; R-31, census B17, P-1) — a departed HR or admin actor who is
            // also a manager cannot clear THEIR OWN stand-in row through the admin path: when the route's
            // managerId is the actor, the row closed is keyed on the actor (manager_vikar.absent_approver_id,
            // its subject key). Inline, after the probe and BEFORE the transaction; on a match one
            // terminated-inclusive read of the actor — DENY-ONLY (inventoried on DepartedSubject): it can
            // only refuse — and a departed self answers 403 with the row still open.
            if (DepartedSubject.IsSelf(actor.ActorId, managerId))
            {
                var self = await userRepo.GetByIdIncludingTerminatedAsync(managerId, ct);
                if (self is not null && DepartedSubject.IsDeparted(self, today))
                    return DepartedSelfRefusal(
                        loggerFactory.CreateLogger("StatsTid.Backend.Api.Endpoints.ReportingLineEndpoints.AdminVikarRevoke"),
                        actor, "DELETE /api/admin/reporting-lines/{managerId}/vikar");
            }

            // S83 / ADR-027 D18→D19 — bounded drift-retry wrapper. Pre-S83 this revoke took ONLY the
            // PERSISTED-root advisory; a concurrent cross-styrelse transfer of the manager, or a key-
            // sharing mutator on the manager's CURRENT tree, could proceed on a DIFFERENT key with no
            // mutual exclusion. The revoke-safe acquire now ALSO locks the manager's current root (when
            // derivable, drift-guarded) on top of the always-locked persisted anchor, so a concurrent
            // current-root drift → rollback + retry on a fresh tx.
            return await TreeRootDriftRetry.RunAsync(async () =>
            {
                // Close + emit ManagerVikarEnded + audit (admin actor-org), one atomic tx.
                // Lock order: (1) revoke-safe tree advisories (persisted root + current root when
                // derivable) → (2) the active row FOR UPDATE → (3) authorize vs THAT row's persisted
                // tree root → (4) close.
                ManagerVikar closed;
                await using var conn = connectionFactory.Create();
                await conn.OpenAsync(ct);
                // ReadCommitted: the advisory lock is the tx's first statement (consistent with the
                // assign/create paths); a RepeatableRead snapshot pinned there would not see a competing
                // close/recreate committed during the wait.
                await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
                try
                {
                    // (1) Take the REVOKE-SAFE tree advisories FIRST: the persisted tree root (the
                    //     revoke-safe anchor; survives an inactive manager/vikar) ALWAYS + the manager's
                    //     CURRENT root when derivable (drift-guarded). Serializes the revoke against
                    //     concurrent tree mutations (assigns / recreates) AND a live transfer.
                    await repo.AcquireRevokeTreeLocksAsync(conn, tx, probe.OrganisationId, managerId, ct);

                    // (2) Re-read the active row FOR UPDATE under the lock — THE authoritative row. A
                    //     concurrent close/recreate that committed before this tx took the lock is seen;
                    //     one still in flight is blocked on the same advisory / row pin.
                    var activeVikar = await vikarRepo.GetActiveByApproverForUpdateInTxAsync(conn, tx, managerId, ct);
                    if (activeVikar is null)
                    {
                        // Lost a race to a concurrent revoke/expiry — the row is already closed.
                        await tx.RollbackAsync(ct);
                        return Results.NotFound(new { error = "No active vikar to revoke for this manager" });
                    }

                    // (3) Authorize against the PINNED row's PERSISTED organisation_id — the SOLE
                    //     revoke-authority anchor (WARNING: the prior "current-org OR persisted-root"
                    //     fallback is removed). The actor's scope must cover this exact tree root
                    //     (FLOORED at LocalHR — S91 TASK-9102, tree-page surface opened to LocalHR: a
                    //     below-HR scope covering the styrelse cannot revoke. Containment unchanged).
                    var (treeAllowed, treeReason) = await scopeValidator.ValidateOrgAccessAsync(
                        actor, activeVikar.OrganisationId, StatsTidRoles.LocalHR, ct);
                    if (!treeAllowed)
                    {
                        await tx.RollbackAsync(ct);
                        return Results.Json(new { error = "Access denied", reason = treeReason }, statusCode: 403);
                    }

                    // (4) Close the SAME pinned row (keyed by vikar_id, idempotent under effective_to
                    //     IS NULL). The FOR UPDATE above guarantees this is the row we authorized.
                    //     `today` — the handler's ONE date (read above the S147 guard; see there).
                    var maybeClosed = await vikarRepo.CloseAsync(conn, tx, activeVikar.VikarId, today, ct);
                    if (maybeClosed is null)
                    {
                        // Cannot happen under the FOR UPDATE pin, but stay fail-safe.
                        await tx.RollbackAsync(ct);
                        return Results.NotFound(new { error = "No active vikar to revoke for this manager" });
                    }
                    closed = maybeClosed;

                    var endedEvent = new ManagerVikarEnded
                    {
                        VikarId = closed.VikarId,
                        AbsentApproverId = closed.AbsentApproverId,
                        VikarUserId = closed.VikarUserId,
                        UntilDate = closed.UntilDate,
                        Reason = closed.Reason,
                        OrganisationId = closed.OrganisationId,        // the PINNED row's persisted root
                        EffectiveTo = closed.EffectiveTo!.Value,
                        EndReason = "REVOKED",
                        RowVersion = closed.Version,
                        ActorId = actor.ActorId,                       // the ADMIN
                        ActorRole = actor.ActorRole,
                        CorrelationId = actor.CorrelationId,
                    };
                    var endedOutboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"reporting-line-{managerId}", endedEvent, ct);
                    var endedAuditCtx = new AuditProjectionContext(
                        ActorId: actor.ActorId,
                        ActorPrimaryOrgId: actor.OrgId,                // the ADMIN's org (S71 lesson)
                        CorrelationId: actor.CorrelationId,
                        OccurredAt: new DateTimeOffset(endedEvent.OccurredAt),
                        ResolvedTargetOrgId: endedEvent.OrganisationId);
                    var endedAuditRow = vikarEndedAuditMapper.Map(endedEvent, endedAuditCtx);
                    await auditRepo.InsertAsync(conn, tx, endedEvent.EventId, endedOutboxId, endedEvent.EventType, endedAuditRow, endedAuditCtx, ct);

                    await tx.CommitAsync(ct);

                    // S115 / TASK-11501 — named record; a GENUINE 200-with-body (NOT a 204).
                    return Results.Ok(new AdminVikarRevokedResponse(
                        VikarId: closed.VikarId,
                        ManagerId: managerId,
                        VikarUserId: closed.VikarUserId,
                        Revoked: true));
                }
                catch
                {
                    await tx.RollbackAsync(ct);
                    throw;
                }
            });
        }).RequireAuthorization("HROrAbove") // S91 TASK-9102: tree-page surface opened to LocalHR
        .Produces<AdminVikarRevokedResponse>(StatusCodes.Status200OK); // S115 / TASK-11501

        return app;
    }

    // ── Helper: DepartedSelfRefusal — S147 / TASK-14703 (QUAL-230 T5a; R-31, P-1) ──

    /// <summary>
    /// The inline departed-self refusal for the routes in this file that can write a row keyed on the
    /// actor themselves (the import, the manager-removal derived check, the self-service delegate set and
    /// clear, the admin stand-in set and clear for the actor's own manager_vikar row). The caller has
    /// already established that the actor IS the subject and that the subject has departed
    /// (<see cref="DepartedSubject"/>), BEFORE any write (a refusal inside a transaction rolls it back
    /// first). One WARNING line names the clause and the route; the 403 body carries only the date-free
    /// reason (ADR-040 D7).
    /// </summary>
    private static IResult DepartedSelfRefusal(ILogger logger, ActorContext actor, string route)
    {
        logger.LogWarning(
            "Access denied ({Clause}): Actor={ActorId} Role={ActorRole} Route={Route} CorrelationId={CorrelationId}",
            DepartedSubject.ClauseName, actor.ActorId, actor.ActorRole, route, actor.CorrelationId);
        return Results.Json(new { error = "Access denied", reason = DepartedSubject.DenyReason }, statusCode: 403);
    }

    // ── Helper: event + audit row (also used by AdminEndpoints) ──

    /// <summary>
    /// Queues <paramref name="event"/> and writes its <c>audit_projection</c> row in the caller's transaction
    /// (ADR-018 D3, ADR-026 D2). The row's target organisation comes from the event, through its mapper; the
    /// actor's organisation comes from the login. The two can differ.
    /// </summary>
    internal static async Task EmitWithAuditRowAsync<TEvent>(
        IOutboxEnqueue outbox,
        AuditProjectionRepository auditRepo,
        IAuditProjectionMapper<TEvent> mapper,
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        ActorContext actor,
        string streamId,
        TEvent @event,
        CancellationToken ct)
        where TEvent : DomainEventBase
    {
        var outboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, streamId, @event, ct);
        var auditCtx = new AuditProjectionContext(
            ActorId: actor.ActorId,
            ActorPrimaryOrgId: actor.OrgId,
            CorrelationId: actor.CorrelationId,
            OccurredAt: new DateTimeOffset(@event.OccurredAt));
        var auditRow = mapper.Map(@event, auditCtx);
        await auditRepo.InsertAsync(conn, tx, @event.EventId, outboxId, @event.EventType, auditRow, auditCtx, ct);
    }

    // ── Helper: MapReaderForImport — inline reader mapper for import endpoint ──

    /// <summary>
    /// Maps a <see cref="NpgsqlDataReader"/> to <see cref="ReportingLine"/>.
    /// Duplicated from <see cref="ReportingLineRepository"/> because the private
    /// MapReader is inaccessible from the endpoint file. Used only by the import
    /// endpoint's in-tx read.
    /// </summary>
    private static ReportingLine MapReaderForImport(NpgsqlDataReader reader) => new()
    {
        ReportingLineId = reader.GetGuid(reader.GetOrdinal("reporting_line_id")),
        EmployeeId = reader.GetString(reader.GetOrdinal("employee_id")),
        ManagerId = reader.GetString(reader.GetOrdinal("manager_id")),
        OrganisationId = reader.GetString(reader.GetOrdinal("organisation_id")),
        Relationship = reader.GetString(reader.GetOrdinal("relationship")),
        EffectiveFrom = DateOnly.FromDateTime(reader.GetDateTime(reader.GetOrdinal("effective_from"))),
        EffectiveTo = reader.IsDBNull(reader.GetOrdinal("effective_to"))
            ? null
            : DateOnly.FromDateTime(reader.GetDateTime(reader.GetOrdinal("effective_to"))),
        Source = reader.GetString(reader.GetOrdinal("source")),
        Version = reader.GetInt64(reader.GetOrdinal("version")),
        CreatedBy = reader.GetString(reader.GetOrdinal("created_by")),
        CreatedAt = reader.GetDateTime(reader.GetOrdinal("created_at")),
    };

    // ── Helper: reporting_line_audit row insert (S74 R10 closure) ──

    /// <summary>
    /// Inserts a <c>reporting_line_audit</c> row in the caller's transaction. Mirrors the inline
    /// audit-insert the assign/remove endpoints already do (same columns, same table); factored
    /// out so the R10 delete-with-reassignment closure can write the multiple audit rows its
    /// 5-step matrix produces without repeating the SQL. <paramref name="action"/> must be one of
    /// the <c>reporting_line_audit.action</c> CHECK values (ASSIGNED / SUPERSEDED / ACTING_ASSIGNED
    /// / ACTING_ENDED / BULK_IMPORTED / MANAGER_DEACTIVATED).
    /// </summary>
    private static async Task InsertReportingLineAuditAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        Guid reportingLineId, string action, ActorContext actor,
        long? versionBefore, long? versionAfter, CancellationToken ct)
    {
        await using var auditCmd = new NpgsqlCommand(
            """
            INSERT INTO reporting_line_audit
                (reporting_line_id, action, actor_id, correlation_id, version_before, version_after, metadata)
            VALUES
                (@lineId, @action, @actorId, @correlationId, @versionBefore, @versionAfter, @metadata::jsonb)
            """, conn, tx);
        auditCmd.Parameters.AddWithValue("lineId", reportingLineId);
        auditCmd.Parameters.AddWithValue("action", action);
        auditCmd.Parameters.AddWithValue("actorId", actor.ActorId ?? "system");
        auditCmd.Parameters.AddWithValue("correlationId", (object?)actor.CorrelationId ?? DBNull.Value);
        auditCmd.Parameters.AddWithValue("versionBefore", (object?)versionBefore ?? DBNull.Value);
        auditCmd.Parameters.AddWithValue("versionAfter", (object?)versionAfter ?? DBNull.Value);
        auditCmd.Parameters.AddWithValue("metadata", DBNull.Value);
        await auditCmd.ExecuteNonQueryAsync(ct);
    }

    // ── Helper: vikar-eligibility + report-coverage (IN-TX, IN-LOCK; self-delegate + admin-on-behalf) ──

    /// <summary>
    /// S76 / TASK-7601 fix-forward (Step-5a c1 B1/B2) — the IN-TX, IN-LOCK vikar-eligibility +
    /// report-coverage census. The external lens found that running the
    /// vikar-eligibility + report-coverage census OUTSIDE the tree advisory lock leaves a phantom
    /// gap: a concurrent report-assign (committed AFTER the pre-lock census read but BEFORE the
    /// vikar tx acquires the lock) can slip an UNCOVERED report past the check, committing an
    /// unauthorized vikar grant. This overload runs the ENTIRE census on the caller's
    /// <paramref name="conn"/>/<paramref name="tx"/>, AFTER the held
    /// <see cref="ReportingLineRepository.AcquireTreeLockAsync"/> — so every read (the manager's
    /// CURRENT PRIMARY report list, each report's org, the vikar's qualifying roles, each scope's
    /// org path) reflects the lock-serialized committed state. A report assigned by a tx that
    /// committed before this one took the lock is SEEN here (ReadCommitted, post-lock snapshot);
    /// a tx still in flight is BLOCKED on the same tree advisory until this one commits.
    ///
    /// <para>
    /// The eligibility/coverage SEMANTICS preserve the prior pre-lock TASK-5105 pass
    /// (qualifying-role set = GLOBAL_ADMIN/LOCAL_ADMIN/LOCAL_HR/LOCAL_LEADER, GLOBAL short-circuit,
    /// ORG_ONLY = exact-equals — S93/ADR-035 dropped the ORG_AND_DESCENDANTS prefix branch; the role read mirrors
    /// <see cref="RoleAssignmentRepository.GetByUserIdAsync"/>'s active+unexpired predicate). The
    /// ONLY difference is the connection: the report list is read via the in-tx
    /// <see cref="ReportingLineRepository.GetDirectReportsAsync(NpgsqlConnection, NpgsqlTransaction, string, CancellationToken)"/>
    /// and every supporting read runs on the same conn/tx (no fresh connections), so the census
    /// is atomic with the lock and the subsequent INSERT.
    /// </para>
    /// </summary>
    private static async Task<(bool NotEligible, List<string> UncoveredEmployeeIds)>
        EvaluateVikarCoverageInTxAsync(
            NpgsqlConnection conn, NpgsqlTransaction tx,
            string vikarUserId,
            string absentApproverId,
            ReportingLineRepository repo,
            CancellationToken ct)
    {
        // (a) The candidate's qualifying role assignments — read IN-LOCK so a concurrent role
        //     REVOCATION (a scope removed mid-grant) cannot be missed. Mirrors
        //     RoleAssignmentRepository.GetByUserIdAsync's active+unexpired predicate.
        var qualifyingRoleIds = new HashSet<string>(StringComparer.Ordinal)
            { "GLOBAL_ADMIN", "LOCAL_ADMIN", "LOCAL_HR", "LOCAL_LEADER" };
        var qualifyingAssignments = new List<(string? OrgId, string ScopeType)>();
        // BY DESIGN: `ra.expires_at > NOW()` stays on the DATABASE clock (S140 / TASK-14001) — a
        // role-assignment AUTHORIZATION-EXPIRY compare against a stored TIMESTAMP, not a business
        // date, and self-consistent with the SQL-seeded expiries the suites plant. PAT-028 keeps
        // expiry/maintenance INSTANTS on the database clock; only business DATES move to the seam.
        await using (var roleCmd = new NpgsqlCommand(
            """
            SELECT ra.org_id, ra.scope_type, ra.role_id FROM role_assignments ra
            JOIN roles r ON ra.role_id = r.role_id
            WHERE ra.user_id = @vikarId AND ra.is_active = TRUE
              AND (ra.expires_at IS NULL OR ra.expires_at > NOW())
            """, conn, tx))
        {
            roleCmd.Parameters.AddWithValue("vikarId", vikarUserId);
            await using var reader = await roleCmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var roleId = reader.GetString(2);
                if (!qualifyingRoleIds.Contains(roleId)) continue;
                qualifyingAssignments.Add((
                    reader.IsDBNull(0) ? null : reader.GetString(0),
                    reader.GetString(1)));
            }
        }

        if (qualifyingAssignments.Count == 0)
            return (NotEligible: true, new List<string>());

        // A GLOBAL-scoped qualifying assignment covers everything.
        if (qualifyingAssignments.Any(ra => string.Equals(ra.ScopeType, "GLOBAL", StringComparison.Ordinal)))
            return (NotEligible: false, new List<string>());

        // (b) Resolve each qualifying scope's org materialized_path IN-LOCK.
        var scopeOrgPaths = new List<(string? MaterializedPath, string ScopeType)>();
        foreach (var (orgId, scopeType) in qualifyingAssignments)
        {
            if (orgId is null) continue;
            string? path;
            await using var orgCmd = new NpgsqlCommand(
                "SELECT materialized_path FROM organizations WHERE org_id = @orgId AND is_active = TRUE", conn, tx);
            orgCmd.Parameters.AddWithValue("orgId", orgId);
            path = (await orgCmd.ExecuteScalarAsync(ct)) as string;
            scopeOrgPaths.Add((path, scopeType));
        }

        // (c) The CRITICAL in-lock read: the absent manager's CURRENT PRIMARY reports. Read on the
        //     same conn/tx UNDER the held advisory lock, so a report assigned by a concurrent tx
        //     that committed before this tx took the lock is SEEN — closing the phantom gap.
        var managerReports = (await repo.GetDirectReportsAsync(conn, tx, absentApproverId, ct))
            .Where(r => r.Relationship == "PRIMARY").ToList();

        var uncovered = new List<string>();
        foreach (var report in managerReports)
        {
            string? empOrgPath;
            await using (var empCmd = new NpgsqlCommand(
                """
                SELECT o.materialized_path FROM users u
                JOIN organizations o ON o.org_id = u.primary_org_id
                WHERE u.user_id = @employeeId AND u.is_active = TRUE AND o.is_active = TRUE
                """, conn, tx))
            {
                empCmd.Parameters.AddWithValue("employeeId", report.EmployeeId);
                empOrgPath = (await empCmd.ExecuteScalarAsync(ct)) as string;
            }

            if (empOrgPath is null)
            {
                uncovered.Add(report.EmployeeId);
                continue;
            }

            var covered = false;
            foreach (var (scopePath, scopeType) in scopeOrgPaths)
            {
                if (scopePath is null) continue;
                // S93 / ADR-035 slice 2 (flat role-scope): ORG_ONLY exact-match only; the
                // ORG_AND_DESCENDANTS prefix branch is dropped (coverage = exact membership).
                if (scopeType == "ORG_ONLY" &&
                    string.Equals(empOrgPath, scopePath, StringComparison.Ordinal))
                {
                    covered = true;
                    break;
                }
            }

            if (!covered)
                uncovered.Add(report.EmployeeId);
        }

        return (NotEligible: false, uncovered);
    }

    /// <summary>
    /// S76 / TASK-7601 fix-forward (Step-5a c1 B1) — the IN-TX, IN-LOCK admin-scope check. Resolves
    /// the manager's CURRENT <c>primary_org_id</c> on the caller's conn/tx (under the held tree
    /// advisory lock), so a concurrent cross-styrelse transfer of the manager cannot move them out
    /// from under the admin gate between the check and the INSERT. Returns the manager's in-tx
    /// primary org (so the caller can run the FLOORED
    /// <see cref="OrgScopeValidator.ValidateOrgAccessAsync"/> against the lock-stable value), or
    /// <c>null</c> if the manager is missing/inactive.
    /// </summary>
    private static async Task<string?> ResolveManagerPrimaryOrgInTxAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string managerId, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT primary_org_id FROM users WHERE user_id = @managerId AND is_active = TRUE", conn, tx);
        cmd.Parameters.AddWithValue("managerId", managerId);
        return (await cmd.ExecuteScalarAsync(ct)) as string;
    }

    // ── Helper: in-tx manager_vikar reverse-lookup for the R10 closure ──

    /// <summary>
    /// Returns the active <c>manager_vikar</c> rows (effective_to IS NULL) where the given user is
    /// EITHER the absent approver OR the stand-in vikar — the rows the S74 R10 delete-closure
    /// (step 4) must end. Served by <c>uq_manager_vikar_active</c> (absent side) +
    /// <c>idx_manager_vikar_vikar</c> (stand-in side). In-tx so it participates in the closure tx.
    /// Returns only (vikar_id, version-irrelevant) — the close keys on vikar_id.
    /// </summary>
    private static async Task<List<Guid>> GetActiveVikarRowsForUserInTxAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string userId, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT vikar_id FROM manager_vikar
            WHERE effective_to IS NULL
              AND (absent_approver_id = @userId OR vikar_user_id = @userId)
            ORDER BY vikar_id
            FOR UPDATE
            """, conn, tx);
        cmd.Parameters.AddWithValue("userId", userId);
        var ids = new List<Guid>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            ids.Add(reader.GetGuid(0));
        return ids;
    }

    // ── Helper: look up display names for a batch of user IDs ──

    /// <summary>
    /// Lightweight batch lookup of <c>display_name</c> for a set of user IDs.
    /// Returns a dictionary mapping user_id to display_name. Missing users are
    /// silently excluded (the caller gets a null from <c>GetValueOrDefault</c>).
    /// This is the same direct-SQL-in-read-endpoint pattern used by AdminEndpoints.
    /// </summary>
    private static async Task<Dictionary<string, string>> LookupDisplayNamesAsync(
        DbConnectionFactory connectionFactory,
        IReadOnlyCollection<string> userIds,
        CancellationToken ct)
    {
        var result = new Dictionary<string, string>(userIds.Count, StringComparer.Ordinal);
        if (userIds.Count == 0)
            return result;

        await using var conn = connectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT user_id, display_name FROM users WHERE user_id = ANY(@userIds)", conn);
        cmd.Parameters.AddWithValue("userIds", userIds.ToArray());
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            result[reader.GetString(0)] = reader.GetString(1);
        }
        return result;
    }

    // ── Response mapper ──

    // S115 / TASK-11501 — the shared line shape is now the named ReportingLineResponse record
    // (BYTE-IDENTICAL wire JSON: same member names/order/nullability, camelCase Web default).
    // Serialized by BOTH branches of the two conditional POSTs (201/200) and by the
    // active/history elements of EmployeeReportingLinesResponse.
    private static ReportingLineResponse MapLineResponse(ReportingLine line) => new(
        ReportingLineId: line.ReportingLineId,
        EmployeeId: line.EmployeeId,
        ManagerId: line.ManagerId,
        OrganisationId: line.OrganisationId,
        Relationship: line.Relationship,
        EffectiveFrom: line.EffectiveFrom,
        EffectiveTo: line.EffectiveTo,
        Source: line.Source,
        Version: line.Version,
        CreatedBy: line.CreatedBy,
        CreatedAt: line.CreatedAt);

    // ── Request DTOs (co-located per codebase convention) ──

    private sealed class AssignReportingLineRequest
    {
        public required string EmployeeId { get; init; }
        public required string ManagerId { get; init; }
        public required DateOnly EffectiveFrom { get; init; }
        public string? Relationship { get; init; }
    }

    private sealed class AssignActingManagerRequest
    {
        public required string ManagerId { get; init; }
        public required DateOnly EffectiveFrom { get; init; }
    }

    // ── Import DTOs ──

    private sealed record ImportReportingLinesRequest(string OrganisationId, List<ImportRow> Rows);
    private sealed record ImportRow(string EmployeeId, string ManagerId, string EffectiveFrom);

    // ── Self-service delegation DTOs ──

    private sealed record DelegateRequest(string ActingManagerId, string EffectiveTo);

    // ── Admin-on-behalf vikar DTO (S76 / TASK-7601) ──

    /// <summary>
    /// Body for <c>POST /api/admin/reporting-lines/{managerId}/vikar</c>. <see cref="EffectiveTo"/>
    /// is the INCLUSIVE last-covered day ("til og med", R4a) as an ISO yyyy-MM-dd date string;
    /// <see cref="Reason"/> is optional (defaults to ANDET) and must be one of the
    /// <c>manager_vikar.reason</c> CHECK values when supplied.
    /// </summary>
    private sealed record AdminVikarRequest(string VikarUserId, string EffectiveTo, string? Reason);

    // ── Remove-with-reassignment DTO (S74 R10) ──

    /// <summary>
    /// Body for <c>POST /api/admin/reporting-lines/{employeeId}/remove</c>. The
    /// <see cref="Replacements"/> map carries one entry PER active incoming PRIMARY report of the
    /// person being removed: <c>reportEmployeeId → replacementApproverId</c>. The preflight 409
    /// lists any report missing from this map; the closure reassigns each PRIMARY report to its
    /// supplied replacement (same-tree + cycle-guarded) before deactivating the person.
    /// </summary>
    private sealed record RemoveWithReassignmentRequest(Dictionary<string, string>? Replacements);
}
