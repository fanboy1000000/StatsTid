using System.Text.Json;
using StatsTid.Auth;
using StatsTid.Backend.Api.Contracts;
using StatsTid.Backend.Api.Endpoints.Helpers;
using StatsTid.Backend.Api.Validation;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Outbox;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Backend.Api.Endpoints;

public static class AgreementConfigEndpoints
{
    public static WebApplication MapAgreementConfigEndpoints(this WebApplication app)
    {
        // ═══════════════════════════════════════════
        // 1. GET /api/agreement-configs — List all configs, optionally filter by status
        //    The list response includes `version` per row so the frontend can compose
        //    `If-Match: "<version>"` for the next mutation without a separate by-id GET.
        // ═══════════════════════════════════════════
        app.MapGet("/api/agreement-configs", async (
            string? status,
            AgreementConfigRepository agreementConfigRepo,
            CancellationToken ct) =>
        {
            IReadOnlyList<AgreementConfigEntity> configs;

            if (!string.IsNullOrWhiteSpace(status))
            {
                var normalized = status.Trim().ToUpperInvariant();
                if (normalized is not ("DRAFT" or "ACTIVE" or "ARCHIVED"))
                    return Results.BadRequest(new { error = "Invalid status filter. Must be DRAFT, ACTIVE, or ARCHIVED" });

                configs = await agreementConfigRepo.GetByStatusAsync(normalized, ct);
            }
            else
            {
                configs = await agreementConfigRepo.GetAllAsync(ct);
            }

            return Results.Ok(configs.Select(MapEntityToResponse).ToList());
        }).RequireAuthorization("GlobalAdminOnly")
        .Produces<IEnumerable<AgreementConfigResponse>>(StatusCodes.Status200OK); // S118 / TASK-11800 — BARE array

        // ═══════════════════════════════════════════
        // 2. GET /api/agreement-configs/{configId:guid} — Get single config by ID
        //    Sets `ETag: "<version>"` so the frontend can use it as the next If-Match.
        // ═══════════════════════════════════════════
        app.MapGet("/api/agreement-configs/{configId:guid}", async (
            Guid configId,
            AgreementConfigRepository agreementConfigRepo,
            EntitlementConfigRepository entitlementConfigRepo,
            HttpContext context,
            CancellationToken ct) =>
        {
            var entity = await agreementConfigRepo.GetByIdAsync(configId, ct);
            if (entity is null)
                return Results.NotFound(new { error = "Agreement config not found" });

            // Fetch open entitlement configs for this agreement's (agreement_code, ok_version).
            var entitlements = await entitlementConfigRepo.GetOpenByAgreementAsync(
                entity.AgreementCode, entity.OkVersion, ct);

            // True exactly when the three quota writes would refuse this row: one rule decides both.
            var siblingConfigs = await agreementConfigRepo.GetByAgreementAsync(
                entity.AgreementCode, entity.OkVersion, ct);
            var entitlementsReadOnly = !AgreementQuotaEditRule.Decide(
                configId, siblingConfigs.Select(c => (c.ConfigId, c.Status)).ToList()).MayEdit;

            context.Response.Headers.ETag = $"\"{entity.Version}\"";
            return Results.Ok(MapEntityToResponseWithEntitlements(entity, entitlements, entitlementsReadOnly));
        }).RequireAuthorization("GlobalAdminOnly")
        .Produces<AgreementConfigWithEntitlementsResponse>(StatusCodes.Status200OK); // S118 / TASK-11800 — ruling #2: embedded rows now carry fullDayOnly

        // ═══════════════════════════════════════════
        // 3. GET /api/agreement-configs/{agreementCode}/{okVersion} — Get all versions for agreement
        //    List response — `version` per row in body (no single ETag header — there are
        //    multiple rows). Frontend composes If-Match from the row it intends to mutate.
        // ═══════════════════════════════════════════
        app.MapGet("/api/agreement-configs/{agreementCode}/{okVersion}", async (
            string agreementCode,
            string okVersion,
            AgreementConfigRepository agreementConfigRepo,
            CancellationToken ct) =>
        {
            var configs = await agreementConfigRepo.GetByAgreementAsync(agreementCode, okVersion, ct);
            return Results.Ok(configs.Select(MapEntityToResponse).ToList());
        }).RequireAuthorization("GlobalAdminOnly")
        .Produces<IEnumerable<AgreementConfigResponse>>(StatusCodes.Status200OK); // S118 / TASK-11800 — BARE array

        // ═══════════════════════════════════════════
        // 4. POST /api/agreement-configs — Create new DRAFT config
        //    Sets `ETag: "1"` on the 201 response (DB DEFAULT for first-create) so the
        //    next PUT/Publish/Archive can If-Match on this version. No If-* parsing —
        //    create endpoints have no preceding row to assert against.
        // ═══════════════════════════════════════════
        app.MapPost("/api/agreement-configs", async (
            AgreementConfigRequest request,
            AgreementConfigRepository agreementConfigRepo,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<AgreementConfigCreated> createdMapper,
            AuditProjectionRepository auditRepo,
            TimeProvider timeProvider,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            var (valid, validationError) = ValidateRequest(request);
            if (!valid)
                return Results.BadRequest(new { error = validationError });

            if (!TryParseNormModel(request.NormModel, out var normModel))
                return Results.BadRequest(new { error = "Invalid normModel. Must be WEEKLY_HOURS or ANNUAL_ACTIVITY" });

            // A DRAFT's applies_from is a placeholder no read uses (B5; the publish writes the
            // version's date), set explicitly to today so the insert never binds the entity default.
            var entity = BuildEntityFromRequest(
                request, normModel, actor.ActorId ?? "system", CopenhagenBusinessDate.Today(timeProvider));

            // Atomic state-change + audit + outbox enqueue (ADR-018 D3 atomic-outbox shape).
            // Create uses the v2 AppendAuditAsync overload — the first-create has no prior
            // version-transition to record (version_before is NULL by design).
            //
            // S118 / TASK-11800 (owner ruling #1, the dead-branch class): the INSERT now runs
            // via CreateReturningAsync (INSERT … RETURNING *) INSIDE this same transaction —
            // the post-commit re-read and its `created is not null ? … : {configId}` fork are
            // structurally dead. The audit/outbox/audit-projection appends stay in-tx AFTER
            // the INSERT, byte-order unchanged (moving them would be a P3 violation).
            Guid configId;
            AgreementConfigEntity created;
            await using (var conn = connectionFactory.Create())
            {
                await conn.OpenAsync(ct);
                await using var tx = await conn.BeginTransactionAsync(ct);

                created = await agreementConfigRepo.CreateReturningAsync(conn, tx, entity, ct);
                configId = created.ConfigId;

                // The CREATED row records the created row (RETURNING *), every setting, the defaults
                // it stored included (T98-5).
                await agreementConfigRepo.AppendAuditAsync(
                    conn, tx, configId, "CREATED", null, SerializeForAudit(created),
                    actor.ActorId ?? "system", actor.ActorRole ?? "GLOBAL_ADMIN", ct);

                var @event = new AgreementConfigCreated
                {
                    ConfigId = configId,
                    AgreementCode = request.AgreementCode,
                    OkVersion = request.OkVersion,
                    ActorId = actor.ActorId,
                    ActorRole = actor.ActorRole,
                    CorrelationId = actor.CorrelationId,
                };
                // S44 TASK-4413: capture outbox_id for audit_projection insert
                // (ADR-026 D2 sync-in-tx projection write — atomic with the
                // agreement_configs row + outbox row per ADR-018 D3/D13).
                var outboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"agreement-config-{configId}", @event, ct);

                var auditCtx = new AuditProjectionContext(
                    ActorId: actor.ActorId,
                    ActorPrimaryOrgId: actor.OrgId,
                    CorrelationId: actor.CorrelationId,
                    OccurredAt: new DateTimeOffset(@event.OccurredAt));
                var auditRow = createdMapper.Map(@event, auditCtx);
                await auditRepo.InsertAsync(conn, tx, @event.EventId, outboxId, @event.EventType, auditRow, auditCtx, ct);

                await tx.CommitAsync(ct);
            }

            // ETag for the 201 response — sourced from the RETURNING-hydrated row (DB DEFAULT 1
            // on first-create; the `?? 1L` fallback died with the re-read, ruling #1).
            context.Response.Headers.ETag = $"\"{created.Version}\"";
            return Results.Created($"/api/agreement-configs/{configId}",
                MapEntityToResponse(created));
        }).RequireAuthorization("GlobalAdminOnly")
        .Produces<AgreementConfigResponse>(StatusCodes.Status201Created); // S118 / TASK-11800 — ruling #1: ALWAYS the full entity

        // ═══════════════════════════════════════════
        // 5. POST /api/agreement-configs/{configId:guid}/clone — Clone existing config as new DRAFT
        //    Sets `ETag: "1"` on the 201 response. No If-* parsing — clone is a create-from-source.
        // ═══════════════════════════════════════════
        app.MapPost("/api/agreement-configs/{configId:guid}/clone", async (
            Guid configId,
            string? agreementCode,
            string? okVersion,
            AgreementConfigRepository agreementConfigRepo,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<AgreementConfigCloned> clonedMapper,
            AuditProjectionRepository auditRepo,
            TimeProvider timeProvider,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            var source = await agreementConfigRepo.GetByIdAsync(configId, ct);
            if (source is null)
                return Results.NotFound(new { error = "Source agreement config not found" });

            var cloneAgreementCode = !string.IsNullOrWhiteSpace(agreementCode) ? agreementCode : source.AgreementCode;
            var cloneOkVersion = !string.IsNullOrWhiteSpace(okVersion) ? okVersion : source.OkVersion;

            var cloneEntity = new AgreementConfigEntity
            {
                ConfigId = Guid.Empty, // Will be assigned by repo
                AgreementCode = cloneAgreementCode,
                OkVersion = cloneOkVersion,
                Status = AgreementConfigStatus.DRAFT,
                WeeklyNormHours = source.WeeklyNormHours,
                NormModel = source.NormModel,
                AnnualNormHours = source.AnnualNormHours,
                HasOvertime = source.HasOvertime,
                HasMerarbejde = source.HasMerarbejde,
                EveningSupplementEnabled = source.EveningSupplementEnabled,
                NightSupplementEnabled = source.NightSupplementEnabled,
                WeekendSupplementEnabled = source.WeekendSupplementEnabled,
                HolidaySupplementEnabled = source.HolidaySupplementEnabled,
                EveningStart = source.EveningStart,
                EveningEnd = source.EveningEnd,
                NightStart = source.NightStart,
                NightEnd = source.NightEnd,
                EveningRate = source.EveningRate,
                NightRate = source.NightRate,
                WeekendSaturdayRate = source.WeekendSaturdayRate,
                WeekendSundayRate = source.WeekendSundayRate,
                HolidayRate = source.HolidayRate,
                OnCallDutyEnabled = source.OnCallDutyEnabled,
                OnCallDutyRate = source.OnCallDutyRate,
                CallInWorkEnabled = source.CallInWorkEnabled,
                CallInMinimumHours = source.CallInMinimumHours,
                CallInRate = source.CallInRate,
                TravelTimeEnabled = source.TravelTimeEnabled,
                WorkingTravelRate = source.WorkingTravelRate,
                NonWorkingTravelRate = source.NonWorkingTravelRate,
                MaxDailyHours = source.MaxDailyHours,
                MinimumRestHours = source.MinimumRestHours,
                RestPeriodDerogationAllowed = source.RestPeriodDerogationAllowed,
                WeeklyMaxHoursReferencePeriod = source.WeeklyMaxHoursReferencePeriod,
                VoluntaryUnsocialHoursAllowed = source.VoluntaryUnsocialHoursAllowed,
                // S122 / TASK-12200 field-loss fix: the four overtime-governance fields were
                // dropped from the clone, so a cloned config PERSISTED the CLR-default compensation
                // model instead of the source's. The repo InsertSql writes default_compensation_model,
                // so the copied value lands.
                DefaultCompensationModel = source.DefaultCompensationModel,
                EmployeeCompensationChoice = source.EmployeeCompensationChoice,
                MaxOvertimeHoursPerPeriod = source.MaxOvertimeHoursPerPeriod,
                OvertimeRequiresPreApproval = source.OvertimeRequiresPreApproval,
                CreatedBy = actor.ActorId ?? "system",
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
                ClonedFromId = source.ConfigId,
                Description = source.Description,
                // A DRAFT's applies_from is a placeholder no read uses (B5; the publish writes the
                // version's date), set explicitly to today so the insert never binds the entity default.
                AppliesFrom = CopenhagenBusinessDate.Today(timeProvider),
            };

            // Atomic state-change + audit + outbox enqueue (ADR-018 D3 atomic-outbox shape).
            // S118 / TASK-11800 (owner ruling #1): clone shares the agreement-config repo
            // create path — CreateReturningAsync kills the same post-commit re-read fork here.
            // The audit/outbox/audit-projection appends stay in-tx AFTER the INSERT, byte-order
            // unchanged.
            Guid newConfigId;
            AgreementConfigEntity created;
            await using (var conn = connectionFactory.Create())
            {
                await conn.OpenAsync(ct);
                await using var tx = await conn.BeginTransactionAsync(ct);

                created = await agreementConfigRepo.CreateReturningAsync(conn, tx, cloneEntity, ct);
                newConfigId = created.ConfigId;

                await agreementConfigRepo.AppendAuditAsync(
                    conn, tx, newConfigId, "CLONED", null, $"{{\"sourceConfigId\":\"{configId}\"}}",
                    actor.ActorId ?? "system", actor.ActorRole ?? "GLOBAL_ADMIN", ct);

                var @event = new AgreementConfigCloned
                {
                    ConfigId = newConfigId,
                    SourceConfigId = configId,
                    AgreementCode = cloneAgreementCode,
                    OkVersion = cloneOkVersion,
                    ActorId = actor.ActorId,
                    ActorRole = actor.ActorRole,
                    CorrelationId = actor.CorrelationId,
                };
                // S44 TASK-4413: capture outbox_id for audit_projection insert
                // (ADR-026 D2 sync-in-tx projection write).
                var outboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"agreement-config-{newConfigId}", @event, ct);

                var auditCtx = new AuditProjectionContext(
                    ActorId: actor.ActorId,
                    ActorPrimaryOrgId: actor.OrgId,
                    CorrelationId: actor.CorrelationId,
                    OccurredAt: new DateTimeOffset(@event.OccurredAt));
                var auditRow = clonedMapper.Map(@event, auditCtx);
                await auditRepo.InsertAsync(conn, tx, @event.EventId, outboxId, @event.EventType, auditRow, auditCtx, ct);

                await tx.CommitAsync(ct);
            }

            // ETag for the 201 response — sourced from the RETURNING-hydrated row (same
            // fork-death as POST /create, ruling #1).
            context.Response.Headers.ETag = $"\"{created.Version}\"";
            return Results.Created($"/api/agreement-configs/{newConfigId}",
                MapEntityToResponse(created));
        }).RequireAuthorization("GlobalAdminOnly")
        .Produces<AgreementConfigResponse>(StatusCodes.Status201Created); // S118 / TASK-11800 — ruling #1: ALWAYS the full entity

        // ═══════════════════════════════════════════
        // 6. PUT /api/agreement-configs/{configId:guid} — Update DRAFT config
        //    Admin-strict If-Match: "<version>" required (rejects If-None-Match: *).
        //    Stale → 412 with body {expectedVersion, actualVersion, currentState}.
        //    Missing → 428 Precondition Required with hint.
        //    A body naming another AgreementCode or OkVersion → 409, nothing written (T98-4).
        //    A member the body leaves out or sends as null keeps its stored value (QUAL-294).
        //    Sets ETag: "<new-version>" on 200.
        // ═══════════════════════════════════════════
        app.MapPut("/api/agreement-configs/{configId:guid}", async (
            Guid configId,
            AgreementConfigRequest request,
            AgreementConfigRepository agreementConfigRepo,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<AgreementConfigUpdated> updatedMapper,
            AuditProjectionRepository auditRepo,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // 1. Parse If-Match (admin-strict mode — rejects If-None-Match: *).
            //    Missing or malformed → 428 Precondition Required with the helper's hint.
            if (!EtagHeaderHelper.TryParseIfMatch(
                    context.Request, out var expectedVersion, out var headerError))
                return Results.Json(new { error = headerError }, statusCode: 428);

            // 2. Pre-flight existence + status check: a clean 404/409 before the transaction opens,
            //    and the stored key for the key rule below. It is read before the transaction and
            //    without a lock, so it is never the source of a merge or of the audit row (T98-3).
            var existing = await agreementConfigRepo.GetByIdAsync(configId, ct);
            if (existing is null)
                return Results.NotFound(new { error = "Agreement config not found" });

            if (existing.Status != AgreementConfigStatus.DRAFT)
                return Results.Json(new { error = "Only DRAFT configs can be updated" }, statusCode: 409);

            var (valid, validationError) = ValidateRequest(request);
            if (!valid)
                return Results.BadRequest(new { error = validationError });

            if (!TryParseNormModel(request.NormModel, out var normModel))
                return Results.BadRequest(new { error = "Invalid normModel. Must be WEEKLY_HOURS or ANNUAL_ACTIVITY" });

            // The key rule (T98-4; the owner's SEC-034 rule for the position-override save): a row's
            // agreement_code and ok_version never change (no statement updates them), so the pre-flight
            // row is a sound source here. A body naming another key is refused before anything is written;
            // the event and the audit row name the stored key in any case.
            if (!string.Equals(request.AgreementCode, existing.AgreementCode, StringComparison.Ordinal) ||
                !string.Equals(request.OkVersion, existing.OkVersion, StringComparison.Ordinal))
            {
                return Results.Json(new
                {
                    error = "An agreement configuration's AgreementCode and OkVersion cannot change; clone it to the other key instead.",
                }, statusCode: 409);
            }

            // 3. Atomic state-change + audit (with version-transition pair) + outbox enqueue
            //    (ADR-018 D3), in one transaction: (a) the draft row read under its lock; (b) the row to
            //    write, merged from the request and that locked row; (c) the v3 UpdateDraftAsync, which
            //    locks the same row again, checks its status and the If-Match version (a missing row, a
            //    row no longer a draft or a stale version: OptimisticConcurrencyException, 412, nothing
            //    written) and writes every setting it is given but the key; (d) the audit row; (e) the event.
            SaveAgreementConfigResult saveResult;
            try
            {
                await using var conn = connectionFactory.Create();
                await conn.OpenAsync(ct);
                await using var tx = await conn.BeginTransactionAsync(ct);
                try
                {
                    // (a) The stored draft under its lock, in this transaction (T98-3): the source of
                    //     every member the request does not carry, and the audit row's before.
                    var stored = await agreementConfigRepo.GetForUpdateAsync(
                        conn, tx, configId, expectedVersion, ct);

                    // (b) The row to write: the request over the stored draft. The draft UPDATE writes no
                    //     applies_from; the entity keeps the stored placeholder.
                    var updatedEntity = BuildEntityFromRequest(
                        request, normModel, stored.CreatedBy, stored.AppliesFrom, stored);

                    // (c) Status and version checked under the same lock; RETURNING * is the stored row after.
                    saveResult = await agreementConfigRepo.UpdateDraftAsync(
                        conn, tx, configId, expectedVersion, updatedEntity, ct);

                    // (d) v3 audit overload — the stored row before and after, every setting
                    //     (T98-5), with the version-transition pair (versionBefore = expectedVersion,
                    //     versionAfter = saveResult.Version; TASK-2501 schema).
                    await agreementConfigRepo.AppendAuditAsync(
                        conn, tx, configId, "UPDATED",
                        SerializeForAudit(stored), SerializeForAudit(saveResult.Config),
                        actor.ActorId ?? "system", actor.ActorRole ?? "GLOBAL_ADMIN",
                        versionBefore: expectedVersion, versionAfter: saveResult.Version, ct);

                    // (e) The event names the stored key, never the request's (T98-4).
                    var @event = new AgreementConfigUpdated
                    {
                        ConfigId = configId,
                        AgreementCode = saveResult.Config.AgreementCode,
                        OkVersion = saveResult.Config.OkVersion,
                        ActorId = actor.ActorId,
                        ActorRole = actor.ActorRole,
                        CorrelationId = actor.CorrelationId,
                    };
                    // S44 TASK-4413: capture outbox_id for audit_projection insert
                    // (ADR-026 D2 sync-in-tx projection write).
                    var outboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"agreement-config-{configId}", @event, ct);

                    var auditCtx = new AuditProjectionContext(
                        ActorId: actor.ActorId,
                        ActorPrimaryOrgId: actor.OrgId,
                        CorrelationId: actor.CorrelationId,
                        OccurredAt: new DateTimeOffset(@event.OccurredAt));
                    var auditRow = updatedMapper.Map(@event, auditCtx);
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
                // ADR-019 (pending) / ADR-018 D7: 412 Precondition Failed with the actual
                // current state surfaced for the caller's retry logic.
                var currentState = await agreementConfigRepo.GetByIdAsync(configId, ct);
                return Results.Json(new
                {
                    error = "Concurrency precondition failed",
                    expectedVersion = ex.ExpectedVersion,
                    actualVersion = ex.ActualVersion,
                    currentState = currentState is null ? null : MapEntityToResponse(currentState),
                }, statusCode: 412);
            }

            // 4. Set ETag for the next If-Match and return the post-write snapshot.
            context.Response.Headers.ETag = $"\"{saveResult.Version}\"";
            return Results.Ok(MapEntityToResponse(saveResult.Config));
        }).RequireAuthorization("GlobalAdminOnly")
        .Produces<AgreementConfigResponse>(StatusCodes.Status200OK); // S118 / TASK-11800

        // ═══════════════════════════════════════════
        // 7. POST /api/agreement-configs/{configId:guid}/publish — Publish DRAFT → ACTIVE, dated
        //    Admin-strict If-Match required. Same 412/428/ETag contract as PUT. An optional
        //    body carries `appliesFrom` (QUAL-182, ADR-043 D12): omitted means today in
        //    Copenhagen; a future date, one before the key's newest published version, or a
        //    non-Monday for a Monday-only field answers 400 with nothing written. Atomically
        //    archives the prior ACTIVE for (agreement_code, ok_version), which stays in force
        //    for its own days, and activates the DRAFT from that date, in a single tx that also
        //    lists, on HR's correction worklist, every exported month and settled holiday year
        //    the new version reaches (S148 T19, Q-2 = (a)). Concurrent state-change (S24 Step 7a
        //    P1) manifests as 412.
        // ═══════════════════════════════════════════
        app.MapPost("/api/agreement-configs/{configId:guid}/publish", async (
            Guid configId,
            AgreementConfigPublishRequest? request,
            AgreementConfigRepository agreementConfigRepo,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<AgreementConfigPublished> publishedMapper,
            IAuditProjectionMapper<AgreementConfigArchived> archivedMapper,
            AuditProjectionRepository auditRepo,
            HrBackdateWorklistRepository worklistRepo,
            // S150 P-4 (TASK-15004) — every covered employee's quota use re-derived under the new version.
            UserRepository userRepo,
            StatsTid.Backend.Api.Services.QuotaUseDeriver quotaUseDeriver,
            TimeProvider timeProvider,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // 1. Parse If-Match.
            if (!EtagHeaderHelper.TryParseIfMatch(
                    context.Request, out var expectedVersion, out var headerError))
                return Results.Json(new { error = headerError }, statusCode: 428);

            // 2. Pre-flight existence read — surfaces 404 for genuinely-missing configs and
            //    captures (agreement_code, ok_version) for outbox event payloads. Status is
            //    NOT pre-checked: a stale-If-Match request against a non-DRAFT row must
            //    surface as 412 via v3 PublishAsync's OCE (Step 7a cycle 1 P2 fix), not as
            //    409 — frontend banner-with-retry only triggers on 412.
            var existing = await agreementConfigRepo.GetByIdAsync(configId, ct);
            if (existing is null)
                return Results.NotFound(new { error = "Agreement config not found" });

            // 2b. The applies-from date: "today" is the Copenhagen business day, read once (PAT-028,
            //     ADR-041); an absent body, {} and {"appliesFrom": null} all mean today. A future date
            //     is refused here (R-18); the predecessor and Monday rules need the key lock and are
            //     decided inside PublishAsync.
            var (appliesFrom, dateRefusal) = AppliesFromValidation.Resolve(
                request?.AppliesFrom, CopenhagenBusinessDate.Today(timeProvider));
            if (dateRefusal is not null)
                return dateRefusal;

            // 3. Atomic publish (ADR-018 D3): archive prior ACTIVE + activate DRAFT + audit
            //    (with version-transition pair) + outbox enqueue + the covered employees' quota-use
            //    re-derivation + the worklist hand-off, all in a single tx. Lock order (Block C): the
            //    pay-inputs lock (0) → the covered employees' employee- locks (0b) → the key's rows FOR
            //    UPDATE → the re-derived quota rows and balances → the worklist rows. The v3
            //    PublishAsync(conn, tx, configId, expectedVersion, appliesFrom, ...) takes the key
            //    lock (every row of the key FOR UPDATE, ruling B4),
            //    enforces ETag/If-Match + status='DRAFT' (OptimisticConcurrencyException → 412), then
            //    the date rules (AppliesFromRefusedException → 400), before it writes.
            //
            //    When the publish supersedes a prior ACTIVE config (saveResult.ArchivedId
            //    non-null), ADR-019 D1 mandates that we also emit a matching ARCHIVED audit
            //    row + AgreementConfigArchived outbox event for the archived config — both
            //    inside this same tx so the supersession atomicity holds end-to-end (Step 7a
            //    cycle 1 B1 fix).
            SaveAgreementConfigResult saveResult;
            try
            {
                await using var conn = connectionFactory.Create();
                await conn.OpenAsync(ct);
                // READ COMMITTED, stated explicitly (PAT-015): the first statement waits for the
                // pay-inputs lock, and the worklist read after it must see a payroll recording that
                // committed during the wait; under REPEATABLE READ the snapshot would predate it.
                await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct);
                try
                {
                    // (0) S148 PIL — the pay-inputs lock exclusive, the FIRST statement; nothing is held
                    // before it on this or any other connection (the pre-flight read above has finished).
                    // Lock order: pay inputs → employee- × n → the key's rows FOR UPDATE → the quota rows
                    // and balances → the worklist rows.
                    await PayInputsLock.AcquireExclusiveAsync(conn, tx, ct);

                    // (0b) S150 R17, R22, R26 (Block C) — the employee- lock of every employee the new
                    // version covers on a day in its reach, with or without bookings, in one statement,
                    // before the key's rows. The set is the worklist hand-off's own (GetCoveredEmployeesAsync),
                    // read here under the pay-inputs lock, which user creation and every writer of an
                    // agreement code, position or organisation also take, so it cannot change before the
                    // commit. The key is the pre-flight read's: a config row's key never changes.
                    // shortcut(F13): the publish holds one employee- lock per covered employee for its whole transaction, so a Skema save of any of them waits for it, and the locks fill PostgreSQL's shared lock table, which caps how many one transaction can hold (default PostgreSQL 16: 12,000 taken, 30,000 failed "out of shared memory"), so a publish covering more cannot complete (performance register, O-4); upgrade before any dataset above about 10,000 covered employees per write, or when CI shows the wait
                    var configChange = new ConfigurationChange(existing.AgreementCode, existing.OkVersion, appliesFrom);
                    var covered = await worklistRepo.GetCoveredEmployeesAsync(conn, tx, configChange, ct);
                    await StatsTid.Backend.Api.Services.EmployeeConsumptionLock.AcquireManyAsync(
                        conn, tx, covered.Select(c => c.EmployeeId).ToList(), ct);

                    saveResult = await agreementConfigRepo.PublishAsync(
                        conn, tx, configId, expectedVersion, appliesFrom, actor.ActorId ?? "system", ct);

                    // The PUBLISHED row records the version's date (AC-C2d, AC-C2l): the resolved
                    // date, so an omitted one is recorded as today, never null.
                    await agreementConfigRepo.AppendAuditAsync(
                        conn, tx, configId, "PUBLISHED",
                        null,
                        $"{{\"archivedConfigId\":\"{saveResult.ArchivedId}\",\"appliesFrom\":\"{appliesFrom.ToString("O")}\"}}",
                        actor.ActorId ?? "system", actor.ActorRole ?? "GLOBAL_ADMIN",
                        versionBefore: expectedVersion, versionAfter: saveResult.Version, ct);

                    var @event = new AgreementConfigPublished
                    {
                        ConfigId = configId,
                        AgreementCode = existing.AgreementCode,
                        OkVersion = existing.OkVersion,
                        ArchivedConfigId = saveResult.ArchivedId,
                        ActorId = actor.ActorId,
                        ActorRole = actor.ActorRole,
                        CorrelationId = actor.CorrelationId,
                    };
                    // S44 TASK-4413: capture outbox_id for audit_projection insert
                    // (ADR-026 D2 sync-in-tx projection write).
                    var publishOutboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"agreement-config-{configId}", @event, ct);

                    var publishAuditCtx = new AuditProjectionContext(
                        ActorId: actor.ActorId,
                        ActorPrimaryOrgId: actor.OrgId,
                        CorrelationId: actor.CorrelationId,
                        OccurredAt: new DateTimeOffset(@event.OccurredAt));
                    var publishAuditRow = publishedMapper.Map(@event, publishAuditCtx);
                    await auditRepo.InsertAsync(conn, tx, @event.EventId, publishOutboxId, @event.EventType, publishAuditRow, publishAuditCtx, ct);

                    // ADR-019 D1: when a prior ACTIVE was archived as part of this publish,
                    // emit the matching ARCHIVED audit + outbox for the archived config_id.
                    //
                    // SEC-035: the emission decision is now a FAIL-LOUD gate. The repo assigns
                    // ArchivedId + ArchivedVersion together from a single `RETURNING config_id,
                    // version` row (both NOT NULL), so today the pair is only ever both-null (no
                    // ACTIVE superseded → skip) or both-set (one superseded → emit) — a divergent
                    // pair cannot occur. But Auditability is inviolable: a FUTURE repo change that
                    // produced one-null-one-set must NEVER silently skip the archival audit.
                    // EvaluateArchivalAudit THROWS on divergence; the throw propagates to the inner
                    // `catch { Rollback; throw }` below, rolling back the WHOLE publish (fail-closed)
                    // rather than committing a supersession with no archival audit row.
                    if (EvaluateArchivalAudit(saveResult.ArchivedId, saveResult.ArchivedVersion)
                        == ArchivalAuditDecision.Emit)
                    {
                        var archivedId = saveResult.ArchivedId!.Value;
                        var archivedVersion = saveResult.ArchivedVersion!.Value;
                        // S121 / TASK-12100 (deferred defect #3): previous/new data are JSON
                        // documents (::jsonb cast in the repo) — bare strings 22P02'd and
                        // rolled back EVERY supersession publish. Hand-built single-key JSON
                        // per the file convention (CLONED/PUBLISHED sites). The supersession
                        // leg's previous status is structurally ACTIVE — the repo archives
                        // only status='ACTIVE' rows on this path.
                        await agreementConfigRepo.AppendAuditAsync(
                            conn, tx, archivedId, "ARCHIVED",
                            "{\"status\":\"ACTIVE\"}", "{\"status\":\"ARCHIVED\"}",
                            actor.ActorId ?? "system", actor.ActorRole ?? "GLOBAL_ADMIN",
                            versionBefore: archivedVersion - 1, versionAfter: archivedVersion, ct);

                        var archivedEvent = new AgreementConfigArchived
                        {
                            ConfigId = archivedId,
                            AgreementCode = existing.AgreementCode,
                            OkVersion = existing.OkVersion,
                            ActorId = actor.ActorId,
                            ActorRole = actor.ActorRole,
                            CorrelationId = actor.CorrelationId,
                        };
                        // S44 TASK-4413: capture outbox_id for audit_projection insert
                        // (dual-emit — second audit row for the superseded config).
                        var archivedOutboxId = await outbox.EnqueueAndReturnIdAsync(
                            conn, tx, $"agreement-config-{archivedId}", archivedEvent, ct);

                        var archivedAuditCtx = new AuditProjectionContext(
                            ActorId: actor.ActorId,
                            ActorPrimaryOrgId: actor.OrgId,
                            CorrelationId: actor.CorrelationId,
                            OccurredAt: new DateTimeOffset(archivedEvent.OccurredAt));
                        var archivedAuditRow = archivedMapper.Map(archivedEvent, archivedAuditCtx);
                        await auditRepo.InsertAsync(conn, tx, archivedEvent.EventId, archivedOutboxId, archivedEvent.EventType, archivedAuditRow, archivedAuditCtx, ct);
                    }

                    // S150 P-4 (TASK-15004) — the quota use of every covered employee re-derived under the
                    // new version (read on this transaction, the transactional entry, R14), over the hull of
                    // the days the version covers for them, so each (type, year) gets one
                    // EntitlementBalanceRevalued (CONFIG_PUBLISHED, pointing at the publish's event). A
                    // settled year's rows get their own days while its counted `used` stays frozen and its
                    // pending figure is set (owner Q3 = A); those years are reported on HR's worklist.
                    var configTrigger = new WorklistTrigger(
                        WorklistTriggerKinds.ConfigPublished, @event.EventId, appliesFrom, actor.ActorId ?? "unknown");
                    foreach (var (coveredId, intervals) in covered)
                    {
                        var holder = await userRepo.GetByIdIncludingTerminatedAsync(conn, tx, coveredId, ct)
                            ?? throw new InvalidOperationException($"Covered employee '{coveredId}' has no users row.");
                        var settledGroups = await quotaUseDeriver.RederiveIntervalAsync(
                            conn, tx, coveredId,
                            intervals.Min(i => i.From),
                            intervals.Any(i => i.ToExclusive is null) ? null : intervals.Max(i => i.ToExclusive),
                            inHand: null, fallbackOrgId: holder.PrimaryOrgId, liveAgreementCode: holder.AgreementCode,
                            WorklistTriggerKinds.ConfigPublished, @event.EventId, actor,
                            new AuditProjectionContext(
                                actor.ActorId, actor.OrgId, actor.CorrelationId, DateTimeOffset.UtcNow, holder.PrimaryOrgId),
                            ct);
                        await worklistRepo.WriteForSkippedSettledYearsAsync(
                            conn, tx, coveredId, configTrigger, settledGroups, ct);
                    }

                    // The hand-off (S148 T19, Q-2 = (a)), last before the commit: every exported month
                    // and settled holiday year the new version reaches, for every employee on the
                    // agreement code on such a day, is listed on HR's worklist under CONFIG_PUBLISHED,
                    // pointing at the publish's own event and dated the publish's date. Flag only for pay;
                    // nothing is recalculated (ADR-043 D12), and the trigger never blocks the re-plan.
                    // The key is the activated row's, read under the key lock.
                    await worklistRepo.WriteForConfigurationChangeAsync(
                        conn, tx,
                        new ConfigurationChange(saveResult.Config.AgreementCode, saveResult.Config.OkVersion, appliesFrom),
                        @event.EventId, actor.ActorId ?? "unknown", ct);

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
                var currentState = await agreementConfigRepo.GetByIdAsync(configId, ct);
                return Results.Json(new
                {
                    error = "Concurrency precondition failed",
                    expectedVersion = ex.ExpectedVersion,
                    actualVersion = ex.ActualVersion,
                    currentState = currentState is null ? null : MapEntityToResponse(currentState),
                }, statusCode: 412);
            }
            catch (AppliesFromRefusedException ex)
            {
                // Refused under the key lock, before any write; the inner catch rolled back.
                return AppliesFromValidation.BadRequest(ex);
            }

            // 4. Set ETag for the next If-Match (now pointing at the activated row's
            //    post-publish version) and return the publish-result envelope.
            //    S118 / TASK-11800: the bespoke lifecycle envelope is now a named record —
            //    ALL keys always emitted, archivedConfigId/publishedAt nullable-valued
            //    (nullable-always-present, never optional-key).
            context.Response.Headers.ETag = $"\"{saveResult.Version}\"";
            return Results.Ok(new AgreementConfigPublishResponse(
                ConfigId: configId,
                Status: "ACTIVE",
                ArchivedConfigId: saveResult.ArchivedId,
                PublishedAt: saveResult.Config.PublishedAt,
                AppliesFrom: saveResult.Config.AppliesFrom));
        }).RequireAuthorization("GlobalAdminOnly")
        .Produces<AgreementConfigPublishResponse>(StatusCodes.Status200OK); // S118 / TASK-11800

        // ═══════════════════════════════════════════
        // 8. POST /api/agreement-configs/{configId:guid}/archive — Archive a DRAFT config
        //    Admin-strict If-Match required. Same 412/428/ETag contract as PUT. An ACTIVE
        //    config answers 409 and nothing is written (A-6): under dated versions it is
        //    replaced by publishing a successor, never archived.
        // ═══════════════════════════════════════════
        app.MapPost("/api/agreement-configs/{configId:guid}/archive", async (
            Guid configId,
            AgreementConfigRepository agreementConfigRepo,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<AgreementConfigArchived> archivedMapper,
            AuditProjectionRepository auditRepo,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // 1. Parse If-Match.
            if (!EtagHeaderHelper.TryParseIfMatch(
                    context.Request, out var expectedVersion, out var headerError))
                return Results.Json(new { error = headerError }, statusCode: 428);

            // 2. Pre-flight existence read — surfaces 404 for genuinely-missing configs and
            //    captures (agreement_code, ok_version) for the outbox event payload. The audit
            //    row's previousData status comes from the FOR-UPDATE-locked row via
            //    saveResult.PreviousStatus (S121 / TASK-12100), NOT from this racy pre-flight
            //    read. Already-archived is NOT pre-checked: a stale-If-Match request against an already-ARCHIVED row
            //    must surface as 412 via v3 ArchiveAsync's OCE (Step 7a cycle 1 P2 fix), not
            //    as 409 — frontend banner-with-retry only triggers on 412.
            var existing = await agreementConfigRepo.GetByIdAsync(configId, ct);
            if (existing is null)
                return Results.NotFound(new { error = "Agreement config not found" });

            // 3. Atomic archive (ADR-018 D3) — v3 ArchiveAsync(conn, tx, configId,
            //    expectedVersion, ...) enforces ETag/If-Match optimistic concurrency. The v3
            //    path also rejects already-ARCHIVED via OCE so callers see a uniform 412
            //    contract on both stale-version and double-archive cases, and refuses an
            //    ACTIVE row on its locked status (ActiveConfigArchiveRefusedException → 409),
            //    whatever the If-Match (B7).
            SaveAgreementConfigResult saveResult;
            try
            {
                await using var conn = connectionFactory.Create();
                await conn.OpenAsync(ct);
                await using var tx = await conn.BeginTransactionAsync(ct);
                try
                {
                    saveResult = await agreementConfigRepo.ArchiveAsync(
                        conn, tx, configId, expectedVersion, actor.ActorId ?? "system", ct);

                    // S121 / TASK-12100 (deferred defect #3): previous/new data are JSON
                    // documents (::jsonb cast in the repo) — bare strings 22P02'd and rolled
                    // back EVERY direct archive. Hand-built single-key JSON per the file
                    // convention (CLONED/PUBLISHED sites). previousData carries the TRUE
                    // pre-archive status (DRAFT: an ACTIVE row is refused, A-6) from the
                    // FOR-UPDATE-locked row (saveResult.PreviousStatus — the sanctioned repo
                    // result-member extension), NOT the racy pre-flight `existing` read.
                    await agreementConfigRepo.AppendAuditAsync(
                        conn, tx, configId, "ARCHIVED",
                        $"{{\"status\":\"{saveResult.PreviousStatus}\"}}", "{\"status\":\"ARCHIVED\"}",
                        actor.ActorId ?? "system", actor.ActorRole ?? "GLOBAL_ADMIN",
                        versionBefore: expectedVersion, versionAfter: saveResult.Version, ct);

                    var @event = new AgreementConfigArchived
                    {
                        ConfigId = configId,
                        AgreementCode = existing.AgreementCode,
                        OkVersion = existing.OkVersion,
                        ActorId = actor.ActorId,
                        ActorRole = actor.ActorRole,
                        CorrelationId = actor.CorrelationId,
                    };
                    // S44 TASK-4413: capture outbox_id for audit_projection insert
                    // (ADR-026 D2 sync-in-tx projection write).
                    var outboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, $"agreement-config-{configId}", @event, ct);

                    var auditCtx = new AuditProjectionContext(
                        ActorId: actor.ActorId,
                        ActorPrimaryOrgId: actor.OrgId,
                        CorrelationId: actor.CorrelationId,
                        OccurredAt: new DateTimeOffset(@event.OccurredAt));
                    var auditRow = archivedMapper.Map(@event, auditCtx);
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
                var currentState = await agreementConfigRepo.GetByIdAsync(configId, ct);
                return Results.Json(new
                {
                    error = "Concurrency precondition failed",
                    expectedVersion = ex.ExpectedVersion,
                    actualVersion = ex.ActualVersion,
                    currentState = currentState is null ? null : MapEntityToResponse(currentState),
                }, statusCode: 412);
            }
            catch (ActiveConfigArchiveRefusedException)
            {
                // Refused on the locked status, before any write; the inner catch rolled back.
                return Results.Json(new
                {
                    error = "Only a draft can be archived. Publish a successor to replace the active configuration.",
                }, statusCode: 409);
            }

            // S118 / TASK-11800: the bespoke lifecycle envelope is now a named record —
            // ALL keys always emitted, archivedAt nullable-valued (nullable-always-present).
            context.Response.Headers.ETag = $"\"{saveResult.Version}\"";
            return Results.Ok(new AgreementConfigArchiveResponse(
                ConfigId: configId,
                Status: "ARCHIVED",
                ArchivedAt: saveResult.Config.ArchivedAt));
        }).RequireAuthorization("GlobalAdminOnly")
        .Produces<AgreementConfigArchiveResponse>(StatusCodes.Status200OK); // S118 / TASK-11800

        return app;
    }

    // ── Response Mapping ──

    // S118 / TASK-11800 (PAT-012 retrofit Pass 5): the named 44-member AgreementConfigResponse
    // record (camelCase via JsonSerializerDefaults.Web). Also embedded (untyped) in the 412
    // error-body `currentState` envelopes, which stay anonymous per the S118 exclusions.
    private static AgreementConfigResponse MapEntityToResponse(AgreementConfigEntity e) => new(
        ConfigId: e.ConfigId,
        AgreementCode: e.AgreementCode,
        OkVersion: e.OkVersion,
        Status: e.Status.ToString(),
        // Row-version optimistic-concurrency token (TASK-2501 schema, ADR-019 pending).
        // Surfaced in body for list responses where multiple rows preclude a single ETag
        // header; by-id GET also sets the matching ETag header.
        Version: e.Version,
        // Norm settings
        WeeklyNormHours: e.WeeklyNormHours,
        NormModel: e.NormModel.ToString(),
        AnnualNormHours: e.AnnualNormHours,
        // Overtime settings
        HasOvertime: e.HasOvertime,
        HasMerarbejde: e.HasMerarbejde,
        // Supplement toggles
        EveningSupplementEnabled: e.EveningSupplementEnabled,
        NightSupplementEnabled: e.NightSupplementEnabled,
        WeekendSupplementEnabled: e.WeekendSupplementEnabled,
        HolidaySupplementEnabled: e.HolidaySupplementEnabled,
        // Supplement time windows
        EveningStart: e.EveningStart,
        EveningEnd: e.EveningEnd,
        NightStart: e.NightStart,
        NightEnd: e.NightEnd,
        // Supplement rates
        EveningRate: e.EveningRate,
        NightRate: e.NightRate,
        WeekendSaturdayRate: e.WeekendSaturdayRate,
        WeekendSundayRate: e.WeekendSundayRate,
        HolidayRate: e.HolidayRate,
        // On-call duty
        OnCallDutyEnabled: e.OnCallDutyEnabled,
        OnCallDutyRate: e.OnCallDutyRate,
        // Call-in work
        CallInWorkEnabled: e.CallInWorkEnabled,
        CallInMinimumHours: e.CallInMinimumHours,
        CallInRate: e.CallInRate,
        // Travel time
        TravelTimeEnabled: e.TravelTimeEnabled,
        WorkingTravelRate: e.WorkingTravelRate,
        NonWorkingTravelRate: e.NonWorkingTravelRate,
        // Working time compliance
        MaxDailyHours: e.MaxDailyHours,
        MinimumRestHours: e.MinimumRestHours,
        RestPeriodDerogationAllowed: e.RestPeriodDerogationAllowed,
        WeeklyMaxHoursReferencePeriod: e.WeeklyMaxHoursReferencePeriod,
        VoluntaryUnsocialHoursAllowed: e.VoluntaryUnsocialHoursAllowed,
        // Metadata
        CreatedBy: e.CreatedBy,
        CreatedAt: e.CreatedAt,
        UpdatedAt: e.UpdatedAt,
        PublishedAt: e.PublishedAt,
        // The version's applies-from date (QUAL-182): only a published version has one; a draft's
        // stored date is a placeholder no read uses (B5), so an unpublished row shows null (B-5).
        AppliesFrom: e.PublishedAt is null ? null : e.AppliesFrom,
        ArchivedAt: e.ArchivedAt,
        ClonedFromId: e.ClonedFromId,
        Description: e.Description);

    /// <summary>
    /// Extended response mapper for the GET by-ID endpoint — includes inline entitlements and
    /// the read-only flag. The parent agreement config's ETag is still the sole HTTP ETag header;
    /// each entitlement's <c>version</c> field is in the body only (for the frontend to compose
    /// child <c>If-Match</c> headers on per-entitlement mutations).
    /// </summary>
    private static AgreementConfigWithEntitlementsResponse MapEntityToResponseWithEntitlements(
        AgreementConfigEntity e,
        IReadOnlyList<EntitlementConfig> entitlements,
        bool entitlementsReadOnly) => new(
        ConfigId: e.ConfigId,
        AgreementCode: e.AgreementCode,
        OkVersion: e.OkVersion,
        Status: e.Status.ToString(),
        Version: e.Version,
        // Norm settings
        WeeklyNormHours: e.WeeklyNormHours,
        NormModel: e.NormModel.ToString(),
        AnnualNormHours: e.AnnualNormHours,
        // Overtime settings
        HasOvertime: e.HasOvertime,
        HasMerarbejde: e.HasMerarbejde,
        // Supplement toggles
        EveningSupplementEnabled: e.EveningSupplementEnabled,
        NightSupplementEnabled: e.NightSupplementEnabled,
        WeekendSupplementEnabled: e.WeekendSupplementEnabled,
        HolidaySupplementEnabled: e.HolidaySupplementEnabled,
        // Supplement time windows
        EveningStart: e.EveningStart,
        EveningEnd: e.EveningEnd,
        NightStart: e.NightStart,
        NightEnd: e.NightEnd,
        // Supplement rates
        EveningRate: e.EveningRate,
        NightRate: e.NightRate,
        WeekendSaturdayRate: e.WeekendSaturdayRate,
        WeekendSundayRate: e.WeekendSundayRate,
        HolidayRate: e.HolidayRate,
        // On-call duty
        OnCallDutyEnabled: e.OnCallDutyEnabled,
        OnCallDutyRate: e.OnCallDutyRate,
        // Call-in work
        CallInWorkEnabled: e.CallInWorkEnabled,
        CallInMinimumHours: e.CallInMinimumHours,
        CallInRate: e.CallInRate,
        // Travel time
        TravelTimeEnabled: e.TravelTimeEnabled,
        WorkingTravelRate: e.WorkingTravelRate,
        NonWorkingTravelRate: e.NonWorkingTravelRate,
        // Working time compliance
        MaxDailyHours: e.MaxDailyHours,
        MinimumRestHours: e.MinimumRestHours,
        RestPeriodDerogationAllowed: e.RestPeriodDerogationAllowed,
        WeeklyMaxHoursReferencePeriod: e.WeeklyMaxHoursReferencePeriod,
        VoluntaryUnsocialHoursAllowed: e.VoluntaryUnsocialHoursAllowed,
        // Metadata
        CreatedBy: e.CreatedBy,
        CreatedAt: e.CreatedAt,
        UpdatedAt: e.UpdatedAt,
        PublishedAt: e.PublishedAt,
        // The row mapper's rule (B-5, QUAL-182): an unpublished row shows null.
        AppliesFrom: e.PublishedAt is null ? null : e.AppliesFrom,
        ArchivedAt: e.ArchivedAt,
        ClonedFromId: e.ClonedFromId,
        Description: e.Description,
        // Inline entitlements — open rows for this (agreement_code, ok_version) pair.
        // Each entitlement includes its own version for the frontend to compose child If-Match.
        Entitlements: entitlements.Select(MapEntitlementToResponse).ToList(),
        // True when another agreement_configs row shares this (agreement_code, ok_version),
        // meaning entitlement edits should be disabled on this config's detail page to avoid
        // ambiguity about which config "owns" the entitlements.
        EntitlementsReadOnly: entitlementsReadOnly);

    /// <summary>
    /// Maps an <see cref="EntitlementConfig"/> to the inline response shape used by the
    /// GET by-ID endpoint's <c>entitlements</c> array.
    /// S118 / TASK-11800 (owner ruling #2, the drift-repair class): this was the DRIFTED
    /// 15-member inline copy that OMITTED <c>fullDayOnly</c> — it now delegates to the ONE
    /// shared <see cref="EntitlementConfigResponse.FromModel"/> shape (the by-id embedded
    /// rows GAIN <c>fullDayOnly</c>, additive; read-side display-only this pass).
    /// </summary>
    private static EntitlementConfigResponse MapEntitlementToResponse(EntitlementConfig c) =>
        EntitlementConfigResponse.FromModel(c);

    // ── Validation ──

    private static (bool Valid, string? Error) ValidateRequest(AgreementConfigRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.AgreementCode))
            return (false, "AgreementCode is required");
        if (string.IsNullOrWhiteSpace(r.OkVersion))
            return (false, "OkVersion is required");
        if (r.WeeklyNormHours <= 0 || r.WeeklyNormHours > 50)
            return (false, "WeeklyNormHours must be > 0 and <= 50");
        // SEC-033: money/compliance-adjacent norm knobs must be positive. AnnualNormHours drives the
        // pro-rated annual norm; MaxDailyHours and MinimumRestHours drive the working-time compliance
        // checks — MinimumRestHours = 0 is the flagship corruption (it DISABLES the daily-rest check,
        // which tests `restHours < MinimumRestHours`). Non-negativity only; no invented upper ceiling.
        // The two compliance members are checked only when sent: one left out or sent as null keeps the
        // stored value, checked when it was written, or on a create takes a valid default (QUAL-294).
        if (r.AnnualNormHours <= 0)
            return (false, "AnnualNormHours must be > 0");
        if (r.MaxDailyHours is <= 0m)
            return (false, "MaxDailyHours must be > 0");
        if (r.MinimumRestHours is <= 0m)
            return (false, "MinimumRestHours must be > 0");
        if (r.EveningRate < 0 || r.NightRate < 0 || r.WeekendSaturdayRate < 0 || r.WeekendSundayRate < 0 || r.HolidayRate < 0)
            return (false, "Supplement rates must be >= 0");
        if (r.OnCallDutyRate < 0 || r.CallInRate < 0 || r.WorkingTravelRate < 0 || r.NonWorkingTravelRate < 0)
            return (false, "Rates must be >= 0");
        if (r.CallInMinimumHours < 0)
            return (false, "CallInMinimumHours must be >= 0");
        if (r.EveningStart < 0 || r.EveningStart > 23)
            return (false, "EveningStart must be 0-23");
        if (r.EveningEnd < 0 || r.EveningEnd > 23)
            return (false, "EveningEnd must be 0-23");
        if (r.NightStart < 0 || r.NightStart > 23)
            return (false, "NightStart must be 0-23");
        if (r.NightEnd < 0 || r.NightEnd > 23)
            return (false, "NightEnd must be 0-23");
        if (string.IsNullOrWhiteSpace(r.NormModel))
            return (false, "NormModel is required");

        return (true, null);
    }

    private static bool TryParseNormModel(string value, out NormModel result)
    {
        result = default;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        return Enum.TryParse(value.Trim(), ignoreCase: true, out result);
    }

    // ── Entity Builder ──

    /// <summary>
    /// The row a create inserts (<paramref name="stored"/> null) or a draft save writes (<paramref name="stored"/>
    /// the draft row the save read under its lock in its own transaction; T98-1, T98-3, QUAL-294). The 26
    /// required rate and rule members come from the request. A save keeps every other stored setting the
    /// request does not carry: each of the five compliance members and <c>Description</c> the request leaves
    /// out or sends as null (an empty <c>Description</c> stores ""), and the four overtime-governance members,
    /// which no request carries. It also keeps the stored key (the key rule refused any other, T98-4) and clone
    /// source. On a create a member the request leaves out takes the default: 13.0, 11.0, false, 17 and true
    /// for the five, NULL for <c>Description</c>, and for the four the entity's and the columns' defaults
    /// (AFSPADSERING, false, 0, false).
    /// </summary>
    private static AgreementConfigEntity BuildEntityFromRequest(
        AgreementConfigRequest r, NormModel normModel, string createdBy, DateOnly appliesFrom,
        AgreementConfigEntity? stored = null)
    {
        return new AgreementConfigEntity
        {
            ConfigId = Guid.Empty, // Assigned by repo
            AgreementCode = stored?.AgreementCode ?? r.AgreementCode,
            OkVersion = stored?.OkVersion ?? r.OkVersion,
            Status = AgreementConfigStatus.DRAFT,
            WeeklyNormHours = r.WeeklyNormHours,
            NormModel = normModel,
            AnnualNormHours = r.AnnualNormHours,
            HasOvertime = r.HasOvertime,
            HasMerarbejde = r.HasMerarbejde,
            EveningSupplementEnabled = r.EveningSupplementEnabled,
            NightSupplementEnabled = r.NightSupplementEnabled,
            WeekendSupplementEnabled = r.WeekendSupplementEnabled,
            HolidaySupplementEnabled = r.HolidaySupplementEnabled,
            EveningStart = r.EveningStart,
            EveningEnd = r.EveningEnd,
            NightStart = r.NightStart,
            NightEnd = r.NightEnd,
            EveningRate = r.EveningRate,
            NightRate = r.NightRate,
            WeekendSaturdayRate = r.WeekendSaturdayRate,
            WeekendSundayRate = r.WeekendSundayRate,
            HolidayRate = r.HolidayRate,
            OnCallDutyEnabled = r.OnCallDutyEnabled,
            OnCallDutyRate = r.OnCallDutyRate,
            CallInWorkEnabled = r.CallInWorkEnabled,
            CallInMinimumHours = r.CallInMinimumHours,
            CallInRate = r.CallInRate,
            TravelTimeEnabled = r.TravelTimeEnabled,
            WorkingTravelRate = r.WorkingTravelRate,
            NonWorkingTravelRate = r.NonWorkingTravelRate,
            MaxDailyHours = r.MaxDailyHours ?? stored?.MaxDailyHours ?? 13.0m,
            MinimumRestHours = r.MinimumRestHours ?? stored?.MinimumRestHours ?? 11.0m,
            RestPeriodDerogationAllowed = r.RestPeriodDerogationAllowed ?? stored?.RestPeriodDerogationAllowed ?? false,
            WeeklyMaxHoursReferencePeriod = r.WeeklyMaxHoursReferencePeriod ?? stored?.WeeklyMaxHoursReferencePeriod ?? 17,
            VoluntaryUnsocialHoursAllowed = r.VoluntaryUnsocialHoursAllowed ?? stored?.VoluntaryUnsocialHoursAllowed ?? true,
            DefaultCompensationModel = stored?.DefaultCompensationModel ?? "AFSPADSERING",
            EmployeeCompensationChoice = stored?.EmployeeCompensationChoice ?? false,
            MaxOvertimeHoursPerPeriod = stored?.MaxOvertimeHoursPerPeriod ?? 0m,
            OvertimeRequiresPreApproval = stored?.OvertimeRequiresPreApproval ?? false,
            CreatedBy = createdBy,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            ClonedFromId = stored?.ClonedFromId,
            Description = r.Description ?? stored?.Description,
            AppliesFrom = appliesFrom,
        };
    }

    // ── Audit Serialization ──

    // A stored row, every setting: the 28 required request members, the five compliance members, the four
    // overtime-governance members and Description (38). The save's before and after and the create's row
    // (T98-5). The keys are the member names as written.
    private static string SerializeForAudit(AgreementConfigEntity e) =>
        JsonSerializer.Serialize(new
        {
            e.AgreementCode, e.OkVersion, e.WeeklyNormHours,
            NormModel = e.NormModel.ToString(), e.AnnualNormHours,
            e.HasOvertime, e.HasMerarbejde,
            e.EveningSupplementEnabled, e.NightSupplementEnabled, e.WeekendSupplementEnabled, e.HolidaySupplementEnabled,
            e.EveningStart, e.EveningEnd, e.NightStart, e.NightEnd,
            e.EveningRate, e.NightRate, e.WeekendSaturdayRate, e.WeekendSundayRate, e.HolidayRate,
            e.OnCallDutyEnabled, e.OnCallDutyRate, e.CallInWorkEnabled, e.CallInMinimumHours, e.CallInRate,
            e.TravelTimeEnabled, e.WorkingTravelRate, e.NonWorkingTravelRate,
            e.MaxDailyHours, e.MinimumRestHours, e.RestPeriodDerogationAllowed,
            e.WeeklyMaxHoursReferencePeriod, e.VoluntaryUnsocialHoursAllowed,
            e.DefaultCompensationModel, e.EmployeeCompensationChoice,
            e.MaxOvertimeHoursPerPeriod, e.OvertimeRequiresPreApproval,
            e.Description,
        });

    // ── SEC-035: fail-loud supersession-audit gate ──

    /// <summary>
    /// SEC-035 — whether a publish that superseded a prior-ACTIVE config must ALSO emit the
    /// ARCHIVED audit row + AgreementConfigArchived outbox event for the archived config.
    /// </summary>
    public enum ArchivalAuditDecision
    {
        /// <summary>No prior ACTIVE was archived (id + version both null) — skip the archival emit (as today).</summary>
        None,

        /// <summary>A prior ACTIVE was archived (id + version both set) — emit the archival audit + outbox (as today).</summary>
        Emit,
    }

    /// <summary>
    /// SEC-035 fail-loud gate for the supersession archival emit. <see cref="SaveAgreementConfigResult.ArchivedId"/>
    /// and <see cref="SaveAgreementConfigResult.ArchivedVersion"/> are assigned together from a
    /// single <c>RETURNING config_id, version</c> row (both NOT NULL), so today the pair is only
    /// ever both-null or both-set. Extracted as a pure, DB-free function so the divergence path is
    /// unit-testable (the real repo cannot produce a divergent pair, so this THROW is the only way
    /// to reach the fail-loud branch).
    /// </summary>
    /// <returns>
    /// <see cref="ArchivalAuditDecision.None"/> when both are null (no supersession);
    /// <see cref="ArchivalAuditDecision.Emit"/> when both are set (emit the archival audit + outbox).
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when exactly one of the pair is null (divergence). Silently skipping the archival
    /// audit would break the inviolable Auditability invariant — so the publish fails closed: the
    /// endpoint's inner <c>catch { Rollback; throw }</c> rolls back the ENTIRE publish.
    /// </exception>
    public static ArchivalAuditDecision EvaluateArchivalAudit(Guid? archivedId, long? archivedVersion)
    {
        var hasId = archivedId is not null;
        var hasVersion = archivedVersion is not null;

        return (hasId, hasVersion) switch
        {
            (false, false) => ArchivalAuditDecision.None,
            (true, true) => ArchivalAuditDecision.Emit,
            _ => throw new InvalidOperationException(
                "supersession invariant violated: archived id/version diverged — refusing to publish without the archival audit row"),
        };
    }

    // ── Request DTOs ──

    /// <summary>
    /// The publish's optional body (the house pattern of <c>OvertimeApprovalRequest?</c>): the date the
    /// version applies from. Absent, <c>{}</c> or null means today in Copenhagen (A-14).
    /// </summary>
    public record AgreementConfigPublishRequest(DateOnly? AppliesFrom);

    /// <summary>
    /// The create's and the draft save's body (T98-1, T98-2, QUAL-294). A save replaces each member it carries.
    /// The 28 <c>required</c> members are always carried; a save's <c>AgreementCode</c> and <c>OkVersion</c> must
    /// equal the stored row's (409 otherwise, T98-4). A member the body leaves out or sends as null, which only
    /// the five compliance members and <c>Description</c> may be, keeps the stored value on a save and takes the
    /// default on a create; an empty <c>Description</c> stores "". The four overtime-governance members are not
    /// in the request: a save keeps them, the clone copies them, a create gives them the defaults.
    /// </summary>
    private sealed class AgreementConfigRequest
    {
        public required string AgreementCode { get; init; }
        public required string OkVersion { get; init; }
        public string? Description { get; init; }
        public required string NormModel { get; init; }

        // Norm settings
        public required decimal WeeklyNormHours { get; init; }
        public required decimal AnnualNormHours { get; init; }

        // Overtime settings
        public required bool HasOvertime { get; init; }
        public required bool HasMerarbejde { get; init; }

        // Supplement toggles
        public required bool EveningSupplementEnabled { get; init; }
        public required bool NightSupplementEnabled { get; init; }
        public required bool WeekendSupplementEnabled { get; init; }
        public required bool HolidaySupplementEnabled { get; init; }

        // Supplement time windows (hour of day)
        public required int EveningStart { get; init; }
        public required int EveningEnd { get; init; }
        public required int NightStart { get; init; }
        public required int NightEnd { get; init; }

        // Supplement rates
        public required decimal EveningRate { get; init; }
        public required decimal NightRate { get; init; }
        public required decimal WeekendSaturdayRate { get; init; }
        public required decimal WeekendSundayRate { get; init; }
        public required decimal HolidayRate { get; init; }

        // On-call duty
        public required bool OnCallDutyEnabled { get; init; }
        public required decimal OnCallDutyRate { get; init; }

        // Call-in work
        public required bool CallInWorkEnabled { get; init; }
        public required decimal CallInMinimumHours { get; init; }
        public required decimal CallInRate { get; init; }

        // Travel time
        public required bool TravelTimeEnabled { get; init; }
        public required decimal WorkingTravelRate { get; init; }
        public required decimal NonWorkingTravelRate { get; init; }

        // Working time compliance: optional; null or absent keeps the stored value (a create: the default)
        public decimal? MaxDailyHours { get; init; }
        public decimal? MinimumRestHours { get; init; }
        public bool? RestPeriodDerogationAllowed { get; init; }
        public int? WeeklyMaxHoursReferencePeriod { get; init; }
        public bool? VoluntaryUnsocialHoursAllowed { get; init; }
    }
}
