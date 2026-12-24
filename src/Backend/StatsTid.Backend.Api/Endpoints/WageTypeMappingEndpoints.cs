using System.Data;
using System.Text.Json;
using Npgsql;
using StatsTid.Auth;
using StatsTid.Backend.Api.Contracts;
using StatsTid.Backend.Api.Endpoints.Helpers;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Outbox;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Backend.Api.Endpoints;

public static class WageTypeMappingEndpoints
{
    public static WebApplication MapWageTypeMappingEndpoints(this WebApplication app)
    {
        // ═══════════════════════════════════════════
        // 1. GET /api/admin/wage-type-mappings — List all wage type mappings
        //    The list response includes `version` per row so the frontend can compose
        //    `If-Match: "<version>"` for the next mutation. There is no GET-by-id surface
        //    on this resource (composite primary key), so the list response is the single
        //    source of truth for ETag composition.
        // ═══════════════════════════════════════════
        app.MapGet("/api/admin/wage-type-mappings", async (
            WageTypeMappingRepository repo,
            CancellationToken ct) =>
        {
            var mappings = await repo.GetAllAsync(ct);
            return Results.Ok(mappings.Select(MapToResponse).ToList());
        }).RequireAuthorization("GlobalAdminOnly")
        .Produces<IEnumerable<WageTypeMappingResponse>>(StatusCodes.Status200OK); // S118 / TASK-11800 — BARE array

        // ═══════════════════════════════════════════
        // 2. GET /api/admin/wage-type-mappings/agreement/{agreementCode}/{okVersion} — Get by agreement
        //    Same shape as the list — `version` per row in body (no single ETag header
        //    since multiple rows are returned).
        // ═══════════════════════════════════════════
        app.MapGet("/api/admin/wage-type-mappings/agreement/{agreementCode}/{okVersion}", async (
            string agreementCode,
            string okVersion,
            WageTypeMappingRepository repo,
            CancellationToken ct) =>
        {
            var mappings = await repo.GetByAgreementAsync(agreementCode, okVersion, ct);
            return Results.Ok(mappings.Select(MapToResponse).ToList());
        }).RequireAuthorization("GlobalAdminOnly")
        .Produces<IEnumerable<WageTypeMappingResponse>>(StatusCodes.Status200OK); // S118 / TASK-11800 — BARE array

        // ═══════════════════════════════════════════
        // 3. POST /api/admin/wage-type-mappings — Create mapping
        //
        // Every branch below takes the key's next version (never one an earlier row had), so an If-Match
        // from before a delete, a change or a fill cannot match a later row (ADR-019).
        //
        // S29 / TASK-2908 — ADR-020 D2 three-case routing under a same-tx natural-key
        // `SELECT ... FOR UPDATE WHERE effective_to = today` lock:
        //
        //   Case A (0 rows — no closed-on-today predecessor)
        //     → fresh INSERT, CREATED audit, WageTypeMappingCreated outbox event.
        //
        //   In every case the partial-unique-index `idx_wtm_natural_key_open WHERE effective_to
        //   IS NULL` enforces at-most-one-open-row: when an open row exists (a concurrent create or
        //   an open-ended fill came first), the write surfaces as PostgresException 23505 → 412.
        //
        //   Case B (1 row, predecessor.effective_from < today)
        //     → predecessor stays closed at (predecessor.effective_from, today). Fresh INSERT
        //     new open row at (effective_from=today). CREATED audit (the
        //     predecessor's DELETED was already audited at its own DELETE request).
        //     WageTypeMappingCreated outbox event.
        //
        //   Case C (1 row, predecessor.effective_from = today — zero-width [today, today))
        //     → UPDATE-and-reopen: stamp effective_to = NULL on the closed-today row, bump
        //     version, apply new field values from body. UPDATED audit (collapses the prior
        //     DELETE-plus-current-CREATE intent per ADR-020 D2). WageTypeMappingUpdated
        //     outbox event.
        //
        // Same-day-only-edit validator (cycle 3 user adjudication — symmetric forbid; refinement
        // L127): `body.EffectiveFrom != today` is rejected with 422 BEFORE the tx opens. 422
        // (RFC 4918), not 400 — explicit predicate-shape contrast with the S22 PUT validator
        // which rejects only `> today` with 400.
        //
        // ADR-018 D3 atomic write: the state mutation, audit-row INSERT, and outbox enqueue
        // all commit in a single PostgreSQL transaction; the publisher drains at-least-once
        // (ADR-018 D4). Sets `ETag: "<version>"` on the 201 response so the next PUT/DELETE
        // can If-Match on this version. The transaction's first statement is the per-key write
        // lock (WageTypeMappingRepository.AcquireWriteLockAsync), as in the other three writes.
        // ═══════════════════════════════════════════
        app.MapPost("/api/admin/wage-type-mappings", async (
            CreateWageTypeMappingRequest body,
            WageTypeMappingRepository repo,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<WageTypeMappingCreated> createdMapper,
            IAuditProjectionMapper<WageTypeMappingUpdated> updatedMapper,
            AuditProjectionRepository auditRepo,
            // S142 / TASK-14201 — the server-"today" seam. DI supplies TimeProvider.System in
            // production; a fixed provider in tests. Injected so the Copenhagen business date
            // below is pinnable (PAT-008); it was previously read off the ambient wall clock.
            TimeProvider timeProvider,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();
            var actorId = actor.ActorId ?? "unknown";
            var actorRole = actor.ActorRole ?? "unknown";

            // 1. Same-day-only-edit validator (refinement L127, cycle 3 symmetric forbid).
            //    POST defaults a missing body.EffectiveFrom to today (preserves the common
            //    admin-create-now case); any other supplied date → 422.
            //    S142 / TASK-14201 (census row 32): "today" is the EUROPE/COPENHAGEN calendar
            //    day, not the UTC one. effective_from is a BUSINESS date, so between Danish
            //    midnight and UTC midnight the UTC day was still yesterday and this equality
            //    validator REFUSED the date on the admin's own calendar.
            var today = CopenhagenBusinessDate.Today(timeProvider);
            var requestedEffectiveFrom = body.EffectiveFrom ?? today;
            if (requestedEffectiveFrom != today)
            {
                return Results.UnprocessableEntity(new
                {
                    error = "effective_from must equal today (same-day-only edits permitted in S29)",
                    suppliedEffectiveFrom = requestedEffectiveFrom,
                    today = today,
                });
            }

            if (string.IsNullOrWhiteSpace(body.WageType))
                return WageTypeMissing();
            if (HasBlankKey(body.TimeType, body.AgreementCode, body.OkVersion))
                return MappingKeyMissing();

            var position = body.Position ?? "";
            var streamId = $"wage-type-mapping-{body.AgreementCode}-{body.OkVersion}-{body.TimeType}";

            await using var conn = connectionFactory.Create();
            await conn.OpenAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            try
            {
                await WageTypeMappingRepository.AcquireWriteLockAsync(
                    conn, tx, body.AgreementCode, body.OkVersion, body.TimeType, ct);

                // 2. Acquire the natural-key lock on any row CLOSED-TODAY (effective_to = today).
                //    Routes the three ADR-020 D2 cases:
                //      0 rows                                → Case A (no predecessor closed today)
                //      1 row, effective_from < today         → Case B (cross-day reopen)
                //      1 row, effective_from = today         → Case C (zero-width reopen / UPDATE)
                //    Two rows can end today: a longer one and the empty [today, today). The empty one
                //    decides, because it holds the key's start date of today.
                WageTypeMapping? closedToday = null;
                await using (var lockCmd = new NpgsqlCommand(
                    """
                    SELECT mapping_id, time_type, wage_type, ok_version, agreement_code, position,
                           description, version, effective_from, effective_to
                    FROM wage_type_mappings
                    WHERE time_type = @timeType
                      AND ok_version = @okVersion
                      AND agreement_code = @agreementCode
                      AND position = @position
                      AND effective_to = @today
                    ORDER BY effective_from DESC
                    LIMIT 1
                    FOR UPDATE
                    """, conn, tx))
                {
                    lockCmd.Parameters.AddWithValue("timeType", body.TimeType);
                    lockCmd.Parameters.AddWithValue("okVersion", body.OkVersion);
                    lockCmd.Parameters.AddWithValue("agreementCode", body.AgreementCode);
                    lockCmd.Parameters.AddWithValue("position", position);
                    lockCmd.Parameters.AddWithValue("today", today);
                    await using var reader = await lockCmd.ExecuteReaderAsync(ct);
                    if (await reader.ReadAsync(ct))
                    {
                        closedToday = new WageTypeMapping
                        {
                            MappingId = reader.GetGuid(0),
                            TimeType = reader.GetString(1),
                            WageType = reader.GetString(2),
                            OkVersion = reader.GetString(3),
                            AgreementCode = reader.GetString(4),
                            Position = reader.GetString(5),
                            Description = reader.IsDBNull(6) ? null : reader.GetString(6),
                            Version = reader.GetInt64(7),
                            EffectiveFrom = reader.GetFieldValue<DateOnly>(8),
                            EffectiveTo = reader.IsDBNull(9) ? null : reader.GetFieldValue<DateOnly>(9),
                        };
                    }
                }

                long persistedVersion;
                string auditAction;
                string? previousDataJson;
                IDomainEvent @event;

                if (closedToday is null)
                {
                    // ── Case A — no closed-today predecessor → fresh INSERT.
                    var mapping = new WageTypeMapping
                    {
                        TimeType = body.TimeType,
                        WageType = body.WageType,
                        OkVersion = body.OkVersion,
                        AgreementCode = body.AgreementCode,
                        Position = position,
                        Description = body.Description,
                        EffectiveFrom = today,
                    };
                    persistedVersion = await repo.CreateAsync(conn, tx, mapping, ct);
                    auditAction = "CREATED";
                    previousDataJson = null;
                    @event = new WageTypeMappingCreated
                    {
                        TimeType = body.TimeType,
                        WageType = body.WageType,
                        OkVersion = body.OkVersion,
                        AgreementCode = body.AgreementCode,
                        Position = position,
                        EffectiveFrom = today,
                        ActorId = actorId,
                        ActorRole = actorRole,
                        CorrelationId = actor.CorrelationId,
                    };
                }
                else if (closedToday.EffectiveFrom < today)
                {
                    // ── Case B — cross-day reopen. Predecessor stays closed at
                    //     (effective_from, today); INSERT new open row at (today, NULL).
                    //
                    //   Note: the predecessor's own DELETED audit was emitted at its DELETE
                    //   request; we do NOT re-audit it now. We audit ONLY the new row as
                    //   CREATED + emit WageTypeMappingCreated.
                    var mapping = new WageTypeMapping
                    {
                        TimeType = body.TimeType,
                        WageType = body.WageType,
                        OkVersion = body.OkVersion,
                        AgreementCode = body.AgreementCode,
                        Position = position,
                        Description = body.Description,
                        EffectiveFrom = today,
                    };
                    persistedVersion = await repo.CreateAsync(conn, tx, mapping, ct);
                    auditAction = "CREATED";
                    previousDataJson = null;
                    @event = new WageTypeMappingCreated
                    {
                        TimeType = body.TimeType,
                        WageType = body.WageType,
                        OkVersion = body.OkVersion,
                        AgreementCode = body.AgreementCode,
                        Position = position,
                        EffectiveFrom = today,
                        ActorId = actorId,
                        ActorRole = actorRole,
                        CorrelationId = actor.CorrelationId,
                    };
                }
                else
                {
                    // ── Case C — zero-width close-then-reopen on the same day. The row
                    //     has effective_from = effective_to = today (a DELETE earlier today
                    //     followed by a re-CREATE). Collapse intent into an in-place UPDATE
                    //     that reopens the row (effective_to = NULL), bumps version, and
                    //     replaces the field values. UPDATED audit, WageTypeMappingUpdated.
                    persistedVersion = await repo.ReopenAsync(
                        conn, tx, closedToday.MappingId, body.WageType, body.Description, effectiveTo: null, ct);
                    auditAction = "UPDATED";
                    previousDataJson = JsonSerializer.Serialize(closedToday);
                    @event = new WageTypeMappingUpdated
                    {
                        TimeType = body.TimeType,
                        WageType = body.WageType,
                        OkVersion = body.OkVersion,
                        AgreementCode = body.AgreementCode,
                        Position = position,
                        EffectiveFrom = today,
                        ActorId = actorId,
                        ActorRole = actorRole,
                        CorrelationId = actor.CorrelationId,
                    };
                }

                // 3. Audit + outbox (ADR-018 D3 atomic — same conn+tx). A created row has no version
                //    before it (null); a reopened one records the transition.
                await repo.AppendAuditAsync(
                    conn, tx,
                    body.TimeType, body.OkVersion, body.AgreementCode, position,
                    auditAction, previousDataJson, JsonSerializer.Serialize(body),
                    actorId, actorRole,
                    versionBefore: auditAction == "UPDATED" ? closedToday!.Version : null,
                    versionAfter: persistedVersion, ct);
                // S44 TASK-4413: capture outbox_id for audit_projection insert
                // (ADR-026 D2 sync-in-tx projection write — atomic with the
                // wage_type_mappings row + outbox row per ADR-018 D3/D13).
                // GLOBAL_TENANT_VISIBLE — no ResolvedTargetOrgId.
                var outboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, streamId, @event, ct);

                var auditCtx = new AuditProjectionContext(
                    ActorId: actor.ActorId,
                    ActorPrimaryOrgId: actor.OrgId,
                    CorrelationId: actor.CorrelationId,
                    OccurredAt: new DateTimeOffset(@event.OccurredAt));
                var auditRow = @event is WageTypeMappingCreated createdEvt
                    ? createdMapper.Map(createdEvt, auditCtx)
                    : updatedMapper.Map((WageTypeMappingUpdated)@event, auditCtx);
                await auditRepo.InsertAsync(conn, tx, @event.EventId, outboxId, @event.EventType, auditRow, auditCtx, ct);

                await tx.CommitAsync(ct);

                // S118 / TASK-11800: the 201 already built this exact shape from request
                // locals (the fork-free-create precedent) — it now builds the shared record.
                context.Response.Headers.ETag = $"\"{persistedVersion}\"";
                return Results.Created(
                    $"/api/admin/wage-type-mappings/agreement/{body.AgreementCode}/{body.OkVersion}",
                    new WageTypeMappingResponse(
                        TimeType: body.TimeType,
                        WageType: body.WageType,
                        OkVersion: body.OkVersion,
                        AgreementCode: body.AgreementCode,
                        Position: position,
                        Description: body.Description,
                        Version: persistedVersion));
            }
            catch (PostgresException ex) when (
                ex.SqlState == "23505" && ex.ConstraintName == "idx_wtm_natural_key_open")
            {
                // An open row for the same natural key came first. Roll back and surface 412 (current
                // state changed under us); the caller's retry can read the open row and proceed.
                await tx.RollbackAsync(ct);
                var currentState = await repo.GetByKeyAsync(
                    body.TimeType, body.OkVersion, body.AgreementCode, position, ct);
                return Results.Json(new
                {
                    error = "Concurrency precondition failed",
                    message = "Another mapping was created concurrently for this natural key; refresh and retry.",
                    currentState = currentState is null ? null : MapToResponse(currentState),
                }, statusCode: 412);
            }
            catch
            {
                if (tx.Connection is not null)
                    await tx.RollbackAsync(ct);
                throw;
            }
        }).RequireAuthorization("GlobalAdminOnly")
        .Produces<WageTypeMappingResponse>(StatusCodes.Status201Created); // S118 / TASK-11800

        // ═══════════════════════════════════════════
        // 4. PUT /api/admin/wage-type-mappings — Update mapping
        //
        // S29 / TASK-2908 — routes through `SupersedeAndCreateAsync` per ADR-020 D2. The repo
        // dispatch logic (Assumption #15) routes between two branches based on
        // `newMapping.EffectiveFrom == predecessor.EffectiveFrom`:
        //
        //   Same-day (predecessor.EffectiveFrom == today, body.EffectiveFrom == today)
        //     → in-place UPDATE on the open row + version bump. UPDATED audit;
        //     WageTypeMappingUpdated outbox event.
        //
        //   Cross-day (predecessor.EffectiveFrom < today, body.EffectiveFrom == today)
        //     → close predecessor at (effective_to = today) + INSERT new open row at
        //     (effective_from = today; an empty row already on that day is reopened).
        //     SUPERSEDED audit; WageTypeMappingSuperseded outbox event. This is the typical admin
        //     flow for day-old / seed predecessors.
        //
        // The cycle 3 symmetric-forbid validator constrains the REQUESTED effective_from to
        // today; the predecessor's age determines the routing. Backdates (body.EffectiveFrom
        // < predecessor.EffectiveFrom) are unreachable through the validator (today > any
        // past day).
        //
        // ADR-018 D3 atomic write — repo state mutation, audit-row INSERT, and outbox enqueue
        // all commit in a single tx; publisher drains at-least-once.
        //
        // Admin-strict If-Match: "<version>" required (rejects If-None-Match: *).
        // Stale → 412 with body {expectedVersion, actualVersion, currentState}.
        // Missing → 428 Precondition Required with hint.
        // Sets ETag: "<new-version>" on 200.
        // ═══════════════════════════════════════════
        app.MapPut("/api/admin/wage-type-mappings", async (
            UpdateWageTypeMappingRequest body,
            WageTypeMappingRepository repo,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<WageTypeMappingUpdated> updatedMapper,
            IAuditProjectionMapper<WageTypeMappingSuperseded> supersededMapper,
            AuditProjectionRepository auditRepo,
            // S142 / TASK-14201 — the server-"today" seam (TimeProvider.System in production).
            TimeProvider timeProvider,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();
            var actorId = actor.ActorId ?? "unknown";
            var actorRole = actor.ActorRole ?? "unknown";

            // 1. Same-day-only-edit validator (refinement L127, cycle 3 symmetric forbid) —
            //    runs BEFORE opening the tx. S121 / TASK-12100 (owner ruling #1): PUT
            //    body.EffectiveFrom is now OPTIONAL — omitted defaults to server today
            //    (compute-once; the ONLY body.EffectiveFrom read in this handler); an
            //    explicitly-sent value != today still 422s (S29 semantics unchanged).
            //    S142 / TASK-14201 (census row 33): "today" is the EUROPE/COPENHAGEN calendar
            //    day. Same reasoning as the POST — this is the value an omitted EffectiveFrom
            //    is defaulted to and stored as, and the value echoed in the 422 body.
            var today = CopenhagenBusinessDate.Today(timeProvider);
            var requestedEffectiveFrom = body.EffectiveFrom ?? today;
            if (requestedEffectiveFrom != today)
            {
                return Results.UnprocessableEntity(new
                {
                    error = "effective_from must equal today (same-day-only edits permitted in S29)",
                    suppliedEffectiveFrom = requestedEffectiveFrom,
                    today = today,
                });
            }

            if (string.IsNullOrWhiteSpace(body.WageType))
                return WageTypeMissing();
            if (HasBlankKey(body.TimeType, body.AgreementCode, body.OkVersion))
                return MappingKeyMissing();

            // 2. Parse If-Match (admin-strict mode — rejects If-None-Match: *).
            //    Missing or malformed → 428 Precondition Required with the helper's hint.
            if (!EtagHeaderHelper.TryParseIfMatch(
                    context.Request, out var expectedVersion, out var headerError))
                return Results.Json(new { error = headerError }, statusCode: 428);

            var position = body.Position ?? "";
            var newMapping = new WageTypeMapping
            {
                TimeType = body.TimeType,
                WageType = body.WageType,
                OkVersion = body.OkVersion,
                AgreementCode = body.AgreementCode,
                Position = position,
                Description = body.Description,
                EffectiveFrom = requestedEffectiveFrom,
            };

            // 3. Atomic supersession + audit (version-transition pair) + outbox enqueue
            //    (ADR-018 D3). SupersedeAndCreateAsync routes same-day vs cross-day inside
            //    the repo under SELECT ... FOR UPDATE.
            SaveWageTypeMappingResult saveResult;
            bool isCrossDay;
            try
            {
                await using var conn = connectionFactory.Create();
                await conn.OpenAsync(ct);
                await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
                try
                {
                    // The write lock comes before the read of the row, so a change that waited for a
                    // fill sees the filled row, and the audit's previous_data is the row it replaces.
                    await WageTypeMappingRepository.AcquireWriteLockAsync(
                        conn, tx, body.AgreementCode, body.OkVersion, body.TimeType, ct);
                    var previous = await repo.GetByKeyAsync(
                        conn, tx, body.TimeType, body.OkVersion, body.AgreementCode, position, ct);
                    if (previous is null)
                    {
                        await tx.RollbackAsync(ct);
                        return Results.NotFound(new { error = "Wage type mapping not found" });
                    }

                    saveResult = await repo.SupersedeAndCreateAsync(
                        conn, tx, newMapping, expectedCurrentVersion: expectedVersion, ct);

                    // Cross-day → SUPERSEDED + WageTypeMappingSuperseded; same-day → UPDATED
                    // + WageTypeMappingUpdated. Routing matches the repo's internal branch.
                    isCrossDay = previous.EffectiveFrom < requestedEffectiveFrom;
                    var auditAction = isCrossDay ? "SUPERSEDED" : "UPDATED";

                    await repo.AppendAuditAsync(
                        conn, tx,
                        body.TimeType, body.OkVersion, body.AgreementCode, position,
                        auditAction,
                        JsonSerializer.Serialize(previous),
                        JsonSerializer.Serialize(body),
                        actorId, actorRole,
                        versionBefore: expectedVersion, versionAfter: saveResult.Version, ct);

                    IDomainEvent @event = isCrossDay
                        ? new WageTypeMappingSuperseded
                        {
                            TimeType = body.TimeType,
                            WageType = body.WageType,
                            OkVersion = body.OkVersion,
                            AgreementCode = body.AgreementCode,
                            Position = position,
                            ActorId = actorId,
                            ActorRole = actorRole,
                            CorrelationId = actor.CorrelationId,
                        }
                        : new WageTypeMappingUpdated
                        {
                            TimeType = body.TimeType,
                            WageType = body.WageType,
                            OkVersion = body.OkVersion,
                            AgreementCode = body.AgreementCode,
                            Position = position,
                            EffectiveFrom = saveResult.Mapping.EffectiveFrom,
                            EffectiveTo = saveResult.Mapping.EffectiveTo,
                            ActorId = actorId,
                            ActorRole = actorRole,
                            CorrelationId = actor.CorrelationId,
                        };
                    // S44 TASK-4413: capture outbox_id for audit_projection insert
                    // (ADR-026 D2 sync-in-tx projection write — atomic with the
                    // wage_type_mappings row + outbox row per ADR-018 D3/D13).
                    // GLOBAL_TENANT_VISIBLE — no ResolvedTargetOrgId.
                    var outboxId = await outbox.EnqueueAndReturnIdAsync(
                        conn, tx,
                        $"wage-type-mapping-{body.AgreementCode}-{body.OkVersion}-{body.TimeType}",
                        @event, ct);

                    var auditCtx = new AuditProjectionContext(
                        ActorId: actor.ActorId,
                        ActorPrimaryOrgId: actor.OrgId,
                        CorrelationId: actor.CorrelationId,
                        OccurredAt: new DateTimeOffset(@event.OccurredAt));
                    var auditRow = isCrossDay
                        ? supersededMapper.Map((WageTypeMappingSuperseded)@event, auditCtx)
                        : updatedMapper.Map((WageTypeMappingUpdated)@event, auditCtx);
                    await auditRepo.InsertAsync(conn, tx, @event.EventId, outboxId, @event.EventType, auditRow, auditCtx, ct);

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
                // ADR-018 D7: 412 Precondition Failed with the actual current state surfaced
                // for the caller's retry logic.
                var currentState = await repo.GetByKeyAsync(
                    body.TimeType, body.OkVersion, body.AgreementCode, position, ct);
                return Results.Json(new
                {
                    error = "Concurrency precondition failed",
                    expectedVersion = ex.ExpectedVersion,
                    actualVersion = ex.ActualVersion,
                    currentState = currentState is null ? null : MapToResponse(currentState),
                }, statusCode: 412);
            }

            // 4. Set ETag for the next If-Match and return the post-write snapshot.
            context.Response.Headers.ETag = $"\"{saveResult.Version}\"";
            return Results.Ok(MapToResponse(saveResult.Mapping));
        }).RequireAuthorization("GlobalAdminOnly")
        .Produces<WageTypeMappingResponse>(StatusCodes.Status200OK); // S118 / TASK-11800

        // ═══════════════════════════════════════════
        // 5. DELETE /api/admin/wage-type-mappings — Soft-delete mapping
        //
        // ADR-018 D3 atomic write — see POST handler above for rationale.
        //
        // Soft-delete via `effective_to = today` (ADR-020 D2): the closed row keeps its earlier
        // days' code. Admin-strict If-Match: "<version>" required. 204 No Content on
        // success — NO ETag header (resource gone; nothing to ETag).
        // ═══════════════════════════════════════════
        app.MapDelete("/api/admin/wage-type-mappings", async (
            string timeType,
            string okVersion,
            string agreementCode,
            string? position,
            WageTypeMappingRepository repo,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<WageTypeMappingDeleted> deletedMapper,
            AuditProjectionRepository auditRepo,
            // S142 / TASK-14201 — the server-"today" seam (TimeProvider.System in production).
            TimeProvider timeProvider,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();
            var actorId = actor.ActorId ?? "unknown";
            var actorRole = actor.ActorRole ?? "unknown";
            var pos = position ?? "";

            // 1. Parse If-Match (admin-strict mode).
            if (!EtagHeaderHelper.TryParseIfMatch(
                    context.Request, out var expectedVersion, out var headerError))
                return Results.Json(new { error = headerError }, statusCode: 428);

            // 2. Atomic soft-delete (ADR-018 D3 + ADR-020 D2). SoftDeleteAsync stamps
            //    effective_to = today under SELECT ... FOR UPDATE.
            try
            {
                await using var conn = connectionFactory.Create();
                await conn.OpenAsync(ct);
                await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
                try
                {
                    // The write lock comes before the read of the row, whose data the audit row keeps.
                    await WageTypeMappingRepository.AcquireWriteLockAsync(
                        conn, tx, agreementCode, okVersion, timeType, ct);
                    var existing = await repo.GetByKeyAsync(
                        conn, tx, timeType, okVersion, agreementCode, pos, ct);

                    // The effective_to stamp is a BUSINESS date (end-exclusive, ADR-018 D9), so it is
                    // the EUROPE/COPENHAGEN calendar day off the injected TimeProvider, not the UTC day.
                    var today = CopenhagenBusinessDate.Today(timeProvider);
                    if (existing is null || !await repo.SoftDeleteAsync(
                            conn, tx, timeType, okVersion, agreementCode, pos, expectedVersion, today, ct))
                    {
                        await tx.RollbackAsync(ct);
                        return Results.NotFound(new { error = "Wage type mapping not found" });
                    }

                    // v3 audit overload — captures the version transition for replay
                    // determinism. DELETE doesn't bump version (the row is closed in place);
                    // we record (versionBefore = expectedVersion, versionAfter = expectedVersion)
                    // — the audit row marks the closure at that version.
                    await repo.AppendAuditAsync(
                        conn, tx,
                        timeType, okVersion, agreementCode, pos,
                        "DELETED",
                        JsonSerializer.Serialize(existing),
                        null,
                        actorId, actorRole,
                        versionBefore: expectedVersion, versionAfter: expectedVersion, ct);

                    var @event = new WageTypeMappingDeleted
                    {
                        TimeType = timeType,
                        OkVersion = okVersion,
                        AgreementCode = agreementCode,
                        Position = pos,
                        ActorId = actorId,
                        ActorRole = actorRole,
                        CorrelationId = actor.CorrelationId,
                    };
                    // S44 TASK-4413: capture outbox_id for audit_projection insert
                    // (ADR-026 D2 sync-in-tx projection write — atomic with the
                    // wage_type_mappings row + outbox row per ADR-018 D3/D13).
                    // GLOBAL_TENANT_VISIBLE — no ResolvedTargetOrgId.
                    var outboxId = await outbox.EnqueueAndReturnIdAsync(
                        conn, tx,
                        $"wage-type-mapping-{agreementCode}-{okVersion}-{timeType}",
                        @event, ct);

                    var auditCtx = new AuditProjectionContext(
                        ActorId: actor.ActorId,
                        ActorPrimaryOrgId: actor.OrgId,
                        CorrelationId: actor.CorrelationId,
                        OccurredAt: new DateTimeOffset(@event.OccurredAt));
                    var auditRow = deletedMapper.Map(@event, auditCtx);
                    await auditRepo.InsertAsync(conn, tx, @event.EventId, outboxId, @event.EventType, auditRow, auditCtx, ct);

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
                // 412 Precondition Failed with the actual current state. The row still
                // exists at this point (the OCC threw before the DELETE), so re-read it.
                var currentState = await repo.GetByKeyAsync(timeType, okVersion, agreementCode, pos, ct);
                return Results.Json(new
                {
                    error = "Concurrency precondition failed",
                    expectedVersion = ex.ExpectedVersion,
                    actualVersion = ex.ActualVersion,
                    currentState = currentState is null ? null : MapToResponse(currentState),
                }, statusCode: 412);
            }

            // 204 No Content — no body, no ETag header (resource gone).
            return Results.NoContent();
        }).RequireAuthorization("GlobalAdminOnly")
        .Produces(StatusCodes.Status204NoContent); // S118 / TASK-11800 — declared-204 (no body, intentionally)

        // ═══════════════════════════════════════════
        // 6. POST /api/admin/wage-type-mappings/gap-fills — Give past days without a code a code
        //
        // Payroll looks a code up on a segment's first day, so a month whose days lack one stays refused
        // until the gap is filled (QUAL-304). The other writes accept today only; this route is the one
        // that dates a mapping back, and it only fills gaps: a stretch that touches a day payroll's lookup
        // already answers (the position's row, or the general one) is refused whole.
        //
        // It does not take PayInputsLock. A calculation reads all its codes in one statement, so it either
        // refuses at the gap or records the filled code. A fill may cover days of a recorded month (its
        // mapping was deleted afterwards); a replay of that month reads the codes stored in its proof
        // (QUAL-259), while a later correction is a fresh calculation and may use the filled code.
        //
        // An empty row [from, from) holds the start date's unique key, so it is reopened (UPDATED
        // audit, WageTypeMappingUpdated); otherwise a row is inserted (CREATED audit,
        // WageTypeMappingCreated). ADR-018 D3 atomic write, as above.
        // ═══════════════════════════════════════════
        app.MapPost("/api/admin/wage-type-mappings/gap-fills", async (
            FillWageTypeMappingGapRequest body,
            WageTypeMappingRepository repo,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<WageTypeMappingCreated> createdMapper,
            IAuditProjectionMapper<WageTypeMappingUpdated> updatedMapper,
            AuditProjectionRepository auditRepo,
            TimeProvider timeProvider,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();
            var actorId = actor.ActorId ?? "unknown";
            var actorRole = actor.ActorRole ?? "unknown";

            // The end is the first day NOT covered, so it may be today: nothing is mapped from a future
            // date, and a later end would only leave a new gap after it.
            var today = CopenhagenBusinessDate.Today(timeProvider);
            if (body.EffectiveFrom >= today || body.EffectiveTo <= body.EffectiveFrom || body.EffectiveTo > today)
            {
                return Results.UnprocessableEntity(new
                {
                    error = "gap_fill_dates_invalid",
                    suppliedEffectiveFrom = body.EffectiveFrom,
                    suppliedEffectiveTo = body.EffectiveTo,
                    today,
                    message = "Startdatoen skal ligge før i dag. Slutdatoen skal ligge efter startdatoen og må ikke ligge efter i dag.",
                });
            }

            if (string.IsNullOrWhiteSpace(body.WageType))
                return WageTypeMissing();
            if (HasBlankKey(body.TimeType, body.AgreementCode, body.OkVersion))
                return MappingKeyMissing();

            var position = body.Position ?? "";

            await using var conn = connectionFactory.Create();
            await conn.OpenAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            try
            {
                await WageTypeMappingRepository.AcquireWriteLockAsync(
                    conn, tx, body.AgreementCode, body.OkVersion, body.TimeType, ct);

                var coveredDate = await repo.GetFirstCoveredDayAsync(
                    conn, tx, body.TimeType, body.OkVersion, body.AgreementCode, position,
                    body.EffectiveFrom, body.EffectiveTo, ct);
                if (coveredDate is not null)
                {
                    await tx.RollbackAsync(ct);
                    return Results.Conflict(new
                    {
                        error = "gap_fill_day_covered",
                        coveredDate,
                        message = $"Der er allerede en lønart den {coveredDate:dd-MM-yyyy}. Kun dage uden lønart kan udfyldes. Intet er gemt.",
                    });
                }

                var emptyRow = await repo.GetEmptyRowAsync(
                    conn, tx, body.TimeType, body.OkVersion, body.AgreementCode, position, body.EffectiveFrom, ct);

                long persistedVersion;
                IDomainEvent @event;
                if (emptyRow is null)
                {
                    persistedVersion = await repo.CreateAsync(conn, tx, new WageTypeMapping
                    {
                        TimeType = body.TimeType,
                        WageType = body.WageType,
                        OkVersion = body.OkVersion,
                        AgreementCode = body.AgreementCode,
                        Position = position,
                        Description = body.Description,
                        EffectiveFrom = body.EffectiveFrom,
                        EffectiveTo = body.EffectiveTo,
                    }, ct);
                    await repo.AppendAuditAsync(
                        conn, tx,
                        body.TimeType, body.OkVersion, body.AgreementCode, position,
                        "CREATED", null, JsonSerializer.Serialize(body),
                        actorId, actorRole,
                        versionBefore: null, versionAfter: persistedVersion, ct);
                    @event = new WageTypeMappingCreated
                    {
                        TimeType = body.TimeType,
                        WageType = body.WageType,
                        OkVersion = body.OkVersion,
                        AgreementCode = body.AgreementCode,
                        Position = position,
                        EffectiveFrom = body.EffectiveFrom,
                        EffectiveTo = body.EffectiveTo,
                        ActorId = actorId,
                        ActorRole = actorRole,
                        CorrelationId = actor.CorrelationId,
                    };
                }
                else
                {
                    persistedVersion = await repo.ReopenAsync(
                        conn, tx, emptyRow.MappingId, body.WageType, body.Description, body.EffectiveTo, ct);
                    await repo.AppendAuditAsync(
                        conn, tx,
                        body.TimeType, body.OkVersion, body.AgreementCode, position,
                        "UPDATED", JsonSerializer.Serialize(emptyRow), JsonSerializer.Serialize(body),
                        actorId, actorRole,
                        versionBefore: emptyRow.Version, versionAfter: persistedVersion, ct);
                    @event = new WageTypeMappingUpdated
                    {
                        TimeType = body.TimeType,
                        WageType = body.WageType,
                        OkVersion = body.OkVersion,
                        AgreementCode = body.AgreementCode,
                        Position = position,
                        EffectiveFrom = body.EffectiveFrom,
                        EffectiveTo = body.EffectiveTo,
                        ActorId = actorId,
                        ActorRole = actorRole,
                        CorrelationId = actor.CorrelationId,
                    };
                }

                var outboxId = await outbox.EnqueueAndReturnIdAsync(
                    conn, tx,
                    $"wage-type-mapping-{body.AgreementCode}-{body.OkVersion}-{body.TimeType}",
                    @event, ct);
                var auditCtx = new AuditProjectionContext(
                    ActorId: actor.ActorId,
                    ActorPrimaryOrgId: actor.OrgId,
                    CorrelationId: actor.CorrelationId,
                    OccurredAt: new DateTimeOffset(@event.OccurredAt));
                var auditRow = @event is WageTypeMappingCreated createdEvt
                    ? createdMapper.Map(createdEvt, auditCtx)
                    : updatedMapper.Map((WageTypeMappingUpdated)@event, auditCtx);
                await auditRepo.InsertAsync(conn, tx, @event.EventId, outboxId, @event.EventType, auditRow, auditCtx, ct);

                await tx.CommitAsync(ct);

                context.Response.Headers.ETag = $"\"{persistedVersion}\"";
                return Results.Created(
                    $"/api/admin/wage-type-mappings/agreement/{body.AgreementCode}/{body.OkVersion}",
                    new WageTypeMappingGapFillResponse(
                        TimeType: body.TimeType,
                        WageType: body.WageType,
                        OkVersion: body.OkVersion,
                        AgreementCode: body.AgreementCode,
                        Position: position,
                        Description: body.Description,
                        Version: persistedVersion,
                        EffectiveFrom: body.EffectiveFrom,
                        EffectiveTo: body.EffectiveTo));
            }
            catch
            {
                if (tx.Connection is not null)
                    await tx.RollbackAsync(ct);
                throw;
            }
        }).RequireAuthorization("GlobalAdminOnly")
        .Produces<WageTypeMappingGapFillResponse>(StatusCodes.Status201Created);

        return app;
    }

    /// <summary>
    /// A mapping without a pay code is refused on every write: payroll would export the blank text as a code. The table
    /// has the same rule as a CHECK.
    /// </summary>
    private static IResult WageTypeMissing() => Results.UnprocessableEntity(new
    {
        error = "wage_type_missing",
        message = "Angiv en lønart. Feltet må ikke være tomt.",
    });

    /// <summary>
    /// Payroll looks a code up by these three, so a mapping with a blank one is never found. The values can be null:
    /// <c>required</c> refuses a field that is left out, not one sent as null.
    /// </summary>
    private static bool HasBlankKey(string? timeType, string? agreementCode, string? okVersion) =>
        string.IsNullOrWhiteSpace(timeType)
        || string.IsNullOrWhiteSpace(agreementCode)
        || string.IsNullOrWhiteSpace(okVersion);

    private static IResult MappingKeyMissing() => Results.UnprocessableEntity(new
    {
        error = "mapping_key_missing",
        message = "Angiv tidstype, overenskomst og OK-version. Felterne må ikke være tomme.",
    });

    // ── Response Mapping ──

    /// <summary>
    /// Map the entity to the admin response shape — surfaces <c>version</c> for the
    /// frontend to compose <c>If-Match</c> on subsequent mutations (ADR-019 pending).
    /// S118 / TASK-11800: the anonymous shape became the named 7-member
    /// <see cref="WageTypeMappingResponse"/> record — an EXACT shape-copy (BYTE-IDENTICAL
    /// wire JSON). Also embedded (untyped) in the 412 error-body `currentState` envelopes,
    /// which stay anonymous per the S118 exclusions.
    /// </summary>
    private static WageTypeMappingResponse MapToResponse(WageTypeMapping m) => new(
        TimeType: m.TimeType,
        WageType: m.WageType,
        OkVersion: m.OkVersion,
        AgreementCode: m.AgreementCode,
        Position: m.Position,
        Description: m.Description,
        Version: m.Version);

    // ── Request DTOs (co-located) ──

    /// <summary>
    /// POST request body. <see cref="EffectiveFrom"/> is OPTIONAL — when omitted, the
    /// endpoint defaults it to today (preserves the common admin-create-now case). When
    /// supplied, the same-day-only-edit validator (refinement L127) requires it == today.
    /// </summary>
    private sealed class CreateWageTypeMappingRequest
    {
        public required string TimeType { get; init; }
        public required string WageType { get; init; }
        public required string OkVersion { get; init; }
        public required string AgreementCode { get; init; }
        public string? Position { get; init; }
        public string? Description { get; init; }

        // S29 / TASK-2908: optional same-day-only field. Defaulted to today by the endpoint
        // when omitted; rejected with 422 when supplied with any other value.
        public DateOnly? EffectiveFrom { get; init; }
    }

    /// <summary>
    /// PUT request body. <see cref="EffectiveFrom"/> is OPTIONAL (S121 / TASK-12100, owner
    /// ruling #1) — when omitted, the endpoint defaults it to server today (kills the
    /// client-computes-today midnight race). When supplied, the same-day-only-edit validator
    /// (refinement L127) still requires it == today (S29 semantics unchanged).
    /// </summary>
    private sealed class UpdateWageTypeMappingRequest
    {
        public required string TimeType { get; init; }
        public required string WageType { get; init; }
        public required string OkVersion { get; init; }
        public required string AgreementCode { get; init; }
        public string? Position { get; init; }
        public string? Description { get; init; }

        // S29 / TASK-2908 → S121 / TASK-12100 (ruling #1): optional, server-defaulted to
        // today when omitted. Validator rejects explicitly-sent != today with 422.
        public DateOnly? EffectiveFrom { get; init; }
    }

    /// <summary>
    /// Gap-fill request body. <see cref="EffectiveFrom"/> is the first day covered, and <see cref="EffectiveTo"/> the
    /// first day NOT covered; left out, the fill is open-ended.
    /// </summary>
    private sealed class FillWageTypeMappingGapRequest
    {
        public required string TimeType { get; init; }
        public required string WageType { get; init; }
        public required string OkVersion { get; init; }
        public required string AgreementCode { get; init; }
        public string? Position { get; init; }
        public string? Description { get; init; }
        public required DateOnly EffectiveFrom { get; init; }
        public DateOnly? EffectiveTo { get; init; }
    }
}
