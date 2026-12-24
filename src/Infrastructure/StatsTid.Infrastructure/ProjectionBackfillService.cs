using System.Data;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Infrastructure;

// =============================================================================
// S27 Phase 4c.6 / Step 7a cycle 1 BLOCKER fix —
// Single source of truth for projection backfill.
// =============================================================================
//
// Rebuilds `time_entries_projection`, `absences_projection` and `work_time_projection`
// from the canonical `events` log and then the outbox rows that are not published yet
// (the replayed event types are listed on the class summary below). Re-runnable
// against an empty projection or a complete one —
// `ON CONFLICT (event_id) DO NOTHING` makes the backfill idempotent (see the S145
// block below for the one partial state it cannot repair).
//
// This service is the canonical backfill implementation. Three call sites:
//
//   1. Backend.Api startup (Program.cs) — invoked as a one-shot after the
//      schema seeders run, BEFORE the host begins serving GETs. Required
//      because the migrated GET handlers (TimeEndpoints, SkemaEndpoints,
//      BalanceEndpoints, ComplianceEndpoints) read EXCLUSIVELY from the
//      projection tables; a deploy against an existing events table without
//      this hook would surface empty GETs until ops manually ran the tool.
//
//   2. tools/ProjectionBackfill console app — wraps this service for ad-hoc
//      ops use (point at any DB connstr, dump counters to stdout).
//
//   3. ProjectionBackfillTests (Docker-gated regression) — pins the
//      idempotency contract by exercising this same code path.
//
// Mirrors the S20 SegmentManifestProjectionRebuilder pattern (single-tx
// replay from the event store; counters returned to the caller). Differs in
// two ways:
//
//   1. No TRUNCATE — TimeEntryRegistered / AbsenceRegistered events flow in
//      from sync POST handlers (TASK-2706/2707) on the live system, so a
//      TRUNCATE here would race with normal traffic. Idempotent UPSERT
//      (ON CONFLICT DO NOTHING) is safer for online use.
//   2. C# deserialization — payload shape uses optional fields (StartTime,
//      EndTime, TaskId, ActivityType, ActorId, ActorRole, CorrelationId) and
//      pure-SQL extraction would be brittle. EventSerializer handles the
//      camelCase + nullable-DateTime / TimeOnly / Guid edge cases for us.
//
// S145 / TASK-14507 (A0, R22, R48) — SKEMA SUPERSESSION ON REBUILD.
//   A Skema save REPLACES its cell (time entry: employee + date + task; absence:
//   employee + date + absence type): the live write marks the cell's earlier Skema
//   row `superseded_by_outbox_id = <new outbox_id>` and inserts the new row. A
//   rebuild must reach the identical current set, so each event is replayed the
//   same way, in stream order:
//     * an event whose Source resolves to SKEMA: MARK FIRST (the repository's
//       shared MarkSupersededSkemaCellSql: same cell, Skema rows only, not yet
//       marked, and only rows with a SMALLER outbox_id), THEN insert. Never insert
//       first: the partial unique index admits one current Skema row per cell, so
//       inserting the replacement before retiring its predecessor would collide.
//     * an event with no Source (every POST /api/time-entries event and every
//       pre-S145 event) is TIME_POST: inserted only, never marks, never marked.
//   Why stream order is outbox order for a cell: Skema and POST /api/time-entries
//   both write to `employee-{id}` and both take the employee's consumption lock
//   before enqueueing, so one employee's cell events sit in one stream in the
//   order their outbox ids were allocated.
//   Idempotent: on a re-run every INSERT conflicts on event_id, and every mark
//   finds its predecessor already marked (superseded_by_outbox_id IS NULL fails),
//   so nothing changes. No TRUNCATE, as before.
//   NOT recoverable here: a hand-deleted OLDER row of a cell whose NEWER row is
//   still current. Replaying the older event, its mark matches nothing (the only
//   current row of the cell has a LARGER outbox_id), and its insert, as a second
//   current Skema row, collides with the partial unique index. The run fails
//   loudly with a unique violation (23505), its transaction rolls back, and the
//   Backend host does not start. Recovery: stop every Backend first (a save made
//   between the emptying and the rebuild would be a newer row, and the collision is
//   back); then truncate both hours projections (time_entries_projection and
//   absences_projection) and start again, so the rebuild runs from empty; or reseed.
//   The live write path cannot produce this state (each row is written in the same
//   transaction as its event).
//
// CELL CLEARS ON REBUILD (owner Q2; addendum A1 D-4). A Skema save can empty a cell:
//   * TimeEntryCleared / AbsenceCleared retire the cell's current Skema row with the
//     same MarkSupersededSkemaCellSql, the clear's own outbox_id as the marker, and
//     insert nothing. Replayed exactly so: a cell registered again after its clear
//     stays current (its row's outbox_id is larger than the clear's).
//   * WorkTimeCleared keeps the day's row and marks it: WorkTimeProjectionRepository.
//     ClearDaySql sets cleared_by_outbox_id and outbox_id to the clear's outbox_id, only
//     for a current day whose outbox_id is <= the clear's, so a replayed clear never
//     retires a day registered after it. The upsert below sets the marker back to NULL.
//   Why the work-time row is kept rather than deleted: this rebuild runs at every
//   Backend start and replays the day's older registrations before its clear, which may be
//   unreadable and skipped. Over populated tables every cleared row is still there: an
//   entry or absence replay conflicts on event_id, and a work-time replay meets
//   the kept row, whose advanced outbox_id refuses the older registration. A re-run
//   changes nothing (the marks find nothing current to retire; the work-time clear finds
//   the marker already set).
//
// EVENTS NOT PUBLISHED YET (QUAL-274; ADR-018 D13). A save commits its event to the outbox, and the
// publisher copies it into `events` afterwards; a row that failed too often is never copied until
// somebody repairs it. Both kinds are committed facts, so both are replayed.
//   Why after the log: every writer of the replayed types holds the employee's lock from before its
//   outbox row to its commit, and the publisher copies one stream in outbox order, so an
//   employee's unpublished event is later than each of their published ones. The claim holds for
//   the replayed types only.
//   One snapshot for both reads: a row published between them would otherwise be in neither.

/// <summary>
/// Counters returned by <see cref="ProjectionBackfillService.RunAsync"/>.
/// Allows callers (startup hook, console app, regression tests) to assert on
/// the per-table insert / conflict / fallback-warning split.
/// </summary>
public sealed record ProjectionBackfillResult(
    int Scanned,
    int InsertedTime,
    int InsertedAbsences,
    int ConflictsTime,
    int ConflictsAbsences,
    int FallbackWarnings,
    int UnknownEventTypes,
    // S56 TASK-5603: work_time_projection backfill counters. Optional (defaulted)
    // so existing 7-arg positional callers (console app, startup, pre-S56 tests)
    // keep compiling. work_time_projection is LATEST-WINS keyed (employee_id, date),
    // so "Applied" = upsert affected a row; "Skipped" = the outbox_id<=guard blocked
    // a stale-event overwrite (a no-op, not an error).
    int AppliedWorkTime = 0,
    int SkippedWorkTime = 0,
    // S145 / TASK-14507: rows the rebuild marked superseded (a Skema re-save replaying over its
    // predecessor). Optional (defaulted) for the same positional-caller reason as above. A re-run
    // against a populated table marks nothing, so both are 0 on a second pass.
    int SupersededTime = 0,
    int SupersededAbsences = 0,
    // S148 / TASK-14840: rows the rebuild retired by replaying a cell clear (TimeEntryCleared,
    // AbsenceCleared, WorkTimeCleared). Optional (defaulted) for the same positional-caller reason.
    // A re-run against a populated table retires nothing, so all three are 0 on a second pass.
    int ClearedTime = 0,
    int ClearedAbsences = 0,
    int ClearedWorkTime = 0,
    // Events read from the outbox because they are not in the log yet; part of Scanned.
    int FromOutbox = 0,
    // Events skipped because they could not be read; each has an Error line. UnknownEventTypes is part of it.
    int Unreadable = 0);

/// <summary>
/// Replays the Skema registration events (<c>TimeEntryRegistered</c>, <c>AbsenceRegistered</c>,
/// <c>WorkTimeRegistered</c>), <c>EntitlementBalanceRevalued</c>, and since S148 the cell clears
/// (<c>TimeEntryCleared</c>, <c>AbsenceCleared</c>, <c>WorkTimeCleared</c>) into the projection tables:
/// first from the canonical <c>events</c> log in stream order, then the unpublished outbox rows in
/// outbox order. An event that cannot be read is skipped, logged as an Error and counted. Idempotent
/// via <c>ON CONFLICT (event_id) DO NOTHING</c>. Tolerant of an empty events
/// table (returns all-zero counters; no error).
/// </summary>
public sealed class ProjectionBackfillService
{
    private readonly DbConnectionFactory _connectionFactory;
    private readonly ILogger<ProjectionBackfillService> _logger;

    // S22 deploy date — ADR-018 (transactional outbox) shipped on commit
    // a278f34 on 2026-05-05. Any event whose `stored_at >= this` should have
    // a matching outbox_events row; if the LEFT JOIN comes back NULL for such
    // an event, we warn-log because that's anomalous (manual event insertion,
    // mid-tx crash before the outbox row landed, etc.). Pre-S22 events
    // legitimately have no outbox row and we silently fall back to
    // stream_version for ordering.
    private const string S22DeployDate = "2026-05-05";
    private static readonly DateTime S22DeployUtc = DateTime.SpecifyKind(
        DateTime.Parse(S22DeployDate, CultureInfo.InvariantCulture),
        DateTimeKind.Utc);

    // SQL: stream-aligned read of TimeEntryRegistered + AbsenceRegistered
    // events joined to their outbox row (LEFT JOIN — pre-S22 events have no
    // outbox). Ordered by (stream_id, stream_version) so per-stream replay
    // determinism is preserved per ADR-016 D10.
    //
    // S59 / TASK-5905 — DELIBERATELY EXCLUDES EmployeeEntitlementEligibilitySet.
    // This backfill replays only the event_id-keyed projections (time / absence:
    // one row per event; since S145 a Skema cell's earlier rows are retained but
    // marked superseded) + the (employee,date) latest-wins worktime projection. The
    // employee_entitlement_eligibility table is a DATED, version-guarded
    // supersession lineage (mirrors employee_profiles / wage_type_mappings) that
    // is the AUTHORITATIVE store written directly by the admin endpoint inside the
    // event-emit transaction — it is NOT a derived read-model rebuilt here (none of
    // the sibling dated tables are). Its audit-projection rows ARE rebuilt, but via
    // the registry-driven AuditProjectionBackfillService (the
    // EmployeeEntitlementEligibilitySet mapper is registered in DI), not here.
    // Adding it to this replay would risk creating eligibility rows absent a source
    // event, which the opt-in / no-migration contract (refinement R1) forbids.
    private const string ReplayedTypes = @"'TimeEntryRegistered', 'AbsenceRegistered', 'WorkTimeRegistered', 'EntitlementBalanceRevalued',
                                    'TimeEntryCleared', 'AbsenceCleared', 'WorkTimeCleared'";

    private const string SelectSql = @"
        SELECT
            events.event_id,
            events.event_type,
            events.data,
            events.stream_version,
            outbox_events.outbox_id,
            events.stored_at
        FROM events
        LEFT JOIN outbox_events ON events.event_id = outbox_events.event_id
        WHERE events.event_type IN (" + ReplayedTypes + @")
        ORDER BY events.stream_id, events.stream_version
    ";

    // The rows the publisher has not copied yet, stuck ones included (no test on `attempts`).
    private const string SelectUnpublishedSql = @"
        SELECT o.event_id, o.event_type, o.event_payload, o.outbox_id, o.created_at
        FROM outbox_events o
        WHERE o.published_at IS NULL
          AND o.event_type IN (" + ReplayedTypes + @")
          AND NOT EXISTS (SELECT 1 FROM events e WHERE e.event_id = o.event_id)
        ORDER BY o.outbox_id
    ";

    // S56 TASK-5603: camelCase matches WorkTimeProjectionRepository.IntervalsJsonOptions
    // so the JSONB shape written by backfill is byte-identical to the live POST path.
    private static readonly JsonSerializerOptions IntervalsJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    // S145 / TASK-14507 — `source` is HoursSource.Resolve(event.Source), exactly as the live insert.
    private const string InsertTimeSql = @"
        INSERT INTO time_entries_projection (
            event_id, employee_id, date, hours, start_time, end_time,
            task_id, activity_type, agreement_code, ok_version,
            voluntary_unsocial_hours, occurred_at, actor_id, actor_role,
            correlation_id, outbox_id, source
        ) VALUES (
            @eventId, @employeeId, @date, @hours, @startTime, @endTime,
            @taskId, @activityType, @agreementCode, @okVersion,
            @voluntaryUnsocialHours, @occurredAt, @actorId, @actorRole,
            @correlationId, @outboxId, @source
        )
        ON CONFLICT (event_id) DO NOTHING
    ";

    private const string InsertAbsSql = @"
        INSERT INTO absences_projection (
            event_id, employee_id, date, absence_type, hours, feriedage,
            agreement_code, ok_version, occurred_at,
            actor_id, actor_role, correlation_id, outbox_id, source
        ) VALUES (
            @eventId, @employeeId, @date, @absenceType, @hours, @feriedage,
            @agreementCode, @okVersion, @occurredAt,
            @actorId, @actorRole, @correlationId, @outboxId, @source
        )
        ON CONFLICT (event_id) DO NOTHING
    ";

    // ADR-032 D2 replay contract: apply EntitlementBalanceRevalued replacement sets so a
    // from-events rebuild equals live state byte-identically, INCLUDING post-revaluation.
    // Keyed on the ABSENCE event_id (NOT the revaluation event); idempotent on re-run
    // (overwrites with the same recorded value). Replays are applied AFTER all absence
    // INSERTs so the target row is guaranteed present whatever order the events are read
    // in. Both AbsenceRegistered and EntitlementBalanceRevalued ride the employee's
    // `employee-{id}` stream (the revaluation by EmployeeProfileEndpoints, not on the
    // PUT's employee-profile-{id} stream), so this is robustness to any ordering, not a
    // cross-stream interleave: a revaluation never has to wait for an absence that the
    // sort happens to place after it.
    private const string ApplyRevaluationSql = @"
        UPDATE absences_projection
           SET feriedage = @feriedage
         WHERE event_id = @absenceEventId
    ";

    // S56 TASK-5603: LATEST-WINS upsert — IDENTICAL to WorkTimeProjectionRepository.UpsertAsync.
    // Replaying in (stream_id, stream_version) order with the outbox_id<= guard yields the
    // correct final per-(employee,date) state; re-running is idempotent (equal outbox_id
    // re-applies the same values; a newer live row is never clobbered by an older replayed event).
    // A day registered again after its clear is current again: the update sets the marker to NULL.
    private const string UpsertWorkTimeSql = @"
        INSERT INTO work_time_projection (
            employee_id, date, intervals,
            occurred_at, actor_id, actor_role, correlation_id, outbox_id
        ) VALUES (
            @employeeId, @date, @intervals,
            @occurredAt, @actorId, @actorRole, @correlationId, @outboxId
        )
        ON CONFLICT (employee_id, date) DO UPDATE SET
            intervals = EXCLUDED.intervals,
            occurred_at = EXCLUDED.occurred_at,
            actor_id = EXCLUDED.actor_id,
            actor_role = EXCLUDED.actor_role,
            correlation_id = EXCLUDED.correlation_id,
            outbox_id = EXCLUDED.outbox_id,
            cleared_by_outbox_id = NULL
        WHERE work_time_projection.outbox_id <= EXCLUDED.outbox_id
    ";

    // One hours rebuild at a time in the whole database. Two at once can update the same rows in opposite orders
    // (40P01), or meet a row the other changed after their snapshot (40001), and a Backend whose rebuild fails does
    // not start. Two-key advisory locks have a key space of their own, so this never meets the one-key
    // hashtext('employee-' ...) and organisation locks; the other two-key lock is PayInputsLock's (148, 1).
    private const string TakeRebuildLockSql = "SELECT pg_advisory_lock(157, 1)";
    private const string ReleaseRebuildLockSql = "SELECT pg_advisory_unlock(157, 1)";

    // The wait is for another host's whole rebuild, which Npgsql's 30 seconds per command says nothing about.
    // Bounded all the same: a holder that is stuck then gives a start that fails, not one that hangs in silence.
    private const int RebuildLockTimeoutSeconds = 600;

    public ProjectionBackfillService(
        DbConnectionFactory connectionFactory,
        ILogger<ProjectionBackfillService> logger)
    {
        _connectionFactory = connectionFactory;
        _logger = logger;
    }

    /// <summary>For tests: runs between the read of the log and the read of the outbox. Null in production.</summary>
    public Func<CancellationToken, Task>? BetweenReads { get; set; }

    /// <summary>
    /// Replays the event log and the unpublished outbox rows into the projection tables. Idempotent.
    /// Tolerant of empty tables (returns all-zero counters). Waits for a rebuild that another host is running.
    /// </summary>
    public async Task<ProjectionBackfillResult> RunAsync(CancellationToken ct = default)
    {
        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);

        try
        {
            // Before the transaction: its first statement, the wait included, fixes the snapshot, which would then
            // be older than what the rebuild waited for has written.
            await TakeRebuildLockAsync(conn, ct);
            // RepeatableRead: one snapshot for the read of `events` and the read of `outbox_events`, or a row
            // published between them is in neither. The price: a projection row that a live save on another,
            // running Backend changes after the snapshot fails the rebuild with 40001 when it writes that row.
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            return await ReplayAsync(conn, tx, ct);
        }
        finally
        {
            // Also when taking the lock failed: a wait cancelled as the lock was granted may hold it. Releasing a
            // lock that is not held only gives a warning in PostgreSQL's log.
            await ReleaseRebuildLockAsync(conn);
        }
    }

    private static async Task TakeRebuildLockAsync(NpgsqlConnection conn, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(TakeRebuildLockSql, conn) { CommandTimeout = RebuildLockTimeoutSeconds };
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// The lock belongs to the session, and a pooled connection keeps its session, so closing it is not enough.
    /// Not cancellable. A connection that broke has lost its session, and the lock with it.
    /// </summary>
    private static async Task ReleaseRebuildLockAsync(NpgsqlConnection conn)
    {
        if (conn.State != ConnectionState.Open) return;
        await using var cmd = new NpgsqlCommand(ReleaseRebuildLockSql, conn);
        await cmd.ExecuteNonQueryAsync(CancellationToken.None);
    }

    private async Task<ProjectionBackfillResult> ReplayAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, CancellationToken ct)
    {
        // Pre-stage the INSERT commands so we don't pay the prepare cost on
        // every row.
        await using var insertTimeCmd = new NpgsqlCommand(InsertTimeSql, conn, tx);
        insertTimeCmd.Parameters.Add("eventId", NpgsqlDbType.Uuid);
        insertTimeCmd.Parameters.Add("employeeId", NpgsqlDbType.Text);
        insertTimeCmd.Parameters.Add("date", NpgsqlDbType.Date);
        insertTimeCmd.Parameters.Add("hours", NpgsqlDbType.Numeric);
        insertTimeCmd.Parameters.Add("startTime", NpgsqlDbType.Time);
        insertTimeCmd.Parameters.Add("endTime", NpgsqlDbType.Time);
        insertTimeCmd.Parameters.Add("taskId", NpgsqlDbType.Text);
        insertTimeCmd.Parameters.Add("activityType", NpgsqlDbType.Text);
        insertTimeCmd.Parameters.Add("agreementCode", NpgsqlDbType.Text);
        insertTimeCmd.Parameters.Add("okVersion", NpgsqlDbType.Text);
        insertTimeCmd.Parameters.Add("voluntaryUnsocialHours", NpgsqlDbType.Boolean);
        insertTimeCmd.Parameters.Add("occurredAt", NpgsqlDbType.TimestampTz);
        insertTimeCmd.Parameters.Add("actorId", NpgsqlDbType.Text);
        insertTimeCmd.Parameters.Add("actorRole", NpgsqlDbType.Text);
        insertTimeCmd.Parameters.Add("correlationId", NpgsqlDbType.Uuid);
        insertTimeCmd.Parameters.Add("outboxId", NpgsqlDbType.Bigint);
        insertTimeCmd.Parameters.Add("source", NpgsqlDbType.Text);

        // S145 / TASK-14507 — the per-event supersession marks (the live repositories' SQL, verbatim).
        await using var markTimeCmd = new NpgsqlCommand(
            TimeEntryProjectionRepository.MarkSupersededSkemaCellSql, conn, tx);
        markTimeCmd.Parameters.Add("outboxId", NpgsqlDbType.Bigint);
        markTimeCmd.Parameters.Add("employeeId", NpgsqlDbType.Text);
        markTimeCmd.Parameters.Add("date", NpgsqlDbType.Date);
        markTimeCmd.Parameters.Add("taskId", NpgsqlDbType.Text);

        await using var markAbsCmd = new NpgsqlCommand(
            AbsenceProjectionRepository.MarkSupersededSkemaCellSql, conn, tx);
        markAbsCmd.Parameters.Add("outboxId", NpgsqlDbType.Bigint);
        markAbsCmd.Parameters.Add("employeeId", NpgsqlDbType.Text);
        markAbsCmd.Parameters.Add("date", NpgsqlDbType.Date);
        markAbsCmd.Parameters.Add("absenceType", NpgsqlDbType.Text);

        await using var insertAbsCmd = new NpgsqlCommand(InsertAbsSql, conn, tx);
        insertAbsCmd.Parameters.Add("eventId", NpgsqlDbType.Uuid);
        insertAbsCmd.Parameters.Add("employeeId", NpgsqlDbType.Text);
        insertAbsCmd.Parameters.Add("date", NpgsqlDbType.Date);
        insertAbsCmd.Parameters.Add("absenceType", NpgsqlDbType.Text);
        insertAbsCmd.Parameters.Add("hours", NpgsqlDbType.Numeric);
        insertAbsCmd.Parameters.Add("feriedage", NpgsqlDbType.Numeric);
        insertAbsCmd.Parameters.Add("agreementCode", NpgsqlDbType.Text);
        insertAbsCmd.Parameters.Add("okVersion", NpgsqlDbType.Text);
        insertAbsCmd.Parameters.Add("occurredAt", NpgsqlDbType.TimestampTz);
        insertAbsCmd.Parameters.Add("actorId", NpgsqlDbType.Text);
        insertAbsCmd.Parameters.Add("actorRole", NpgsqlDbType.Text);
        insertAbsCmd.Parameters.Add("correlationId", NpgsqlDbType.Uuid);
        insertAbsCmd.Parameters.Add("outboxId", NpgsqlDbType.Bigint);
        insertAbsCmd.Parameters.Add("source", NpgsqlDbType.Text);

        // ADR-032 D2 — replacement-set applicator (absence-event-keyed feriedage overwrite).
        await using var applyRevalCmd = new NpgsqlCommand(ApplyRevaluationSql, conn, tx);
        applyRevalCmd.Parameters.Add("feriedage", NpgsqlDbType.Numeric);
        applyRevalCmd.Parameters.Add("absenceEventId", NpgsqlDbType.Uuid);

        await using var upsertWorkTimeCmd = new NpgsqlCommand(UpsertWorkTimeSql, conn, tx);
        upsertWorkTimeCmd.Parameters.Add("employeeId", NpgsqlDbType.Text);
        upsertWorkTimeCmd.Parameters.Add("date", NpgsqlDbType.Date);
        upsertWorkTimeCmd.Parameters.Add("intervals", NpgsqlDbType.Jsonb);
        upsertWorkTimeCmd.Parameters.Add("occurredAt", NpgsqlDbType.TimestampTz);
        upsertWorkTimeCmd.Parameters.Add("actorId", NpgsqlDbType.Text);
        upsertWorkTimeCmd.Parameters.Add("actorRole", NpgsqlDbType.Text);
        upsertWorkTimeCmd.Parameters.Add("correlationId", NpgsqlDbType.Uuid);
        upsertWorkTimeCmd.Parameters.Add("outboxId", NpgsqlDbType.Bigint);

        // S148 / TASK-14840 — the work-time clear (the live repository's SQL, verbatim).
        await using var clearWorkTimeCmd = new NpgsqlCommand(
            WorkTimeProjectionRepository.ClearDaySql, conn, tx);
        clearWorkTimeCmd.Parameters.Add("outboxId", NpgsqlDbType.Bigint);
        clearWorkTimeCmd.Parameters.Add("employeeId", NpgsqlDbType.Text);
        clearWorkTimeCmd.Parameters.Add("date", NpgsqlDbType.Date);

        // Buffer rows from the SELECT before issuing INSERTs. We can't run
        // INSERT statements while a DataReader is open on the same
        // connection in Npgsql.
        var rows = new List<(Guid EventId, string EventType, string Data, int StreamVersion, long? OutboxId, DateTime StoredAt)>();
        await using (var selectCmd = new NpgsqlCommand(SelectSql, conn, tx))
        await using (var reader = await selectCmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                rows.Add((
                    EventId: reader.GetGuid(0),
                    EventType: reader.GetString(1),
                    Data: reader.GetString(2),
                    StreamVersion: reader.GetInt32(3),
                    OutboxId: reader.IsDBNull(4) ? null : reader.GetInt64(4),
                    StoredAt: reader.GetDateTime(5)
                ));
            }
        }

        if (BetweenReads is not null)
            await BetweenReads(ct);

        int fromOutbox = 0;
        await using (var unpublishedCmd = new NpgsqlCommand(SelectUnpublishedSql, conn, tx))
        await using (var reader = await unpublishedCmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                rows.Add((
                    EventId: reader.GetGuid(0),
                    EventType: reader.GetString(1),
                    Data: reader.GetString(2),
                    StreamVersion: 0, // none yet, and never read: the row has its outbox id
                    OutboxId: reader.GetInt64(3),
                    StoredAt: reader.GetDateTime(4)
                ));
                fromOutbox++;
            }
        }

        int scanned = 0;
        int insertedTime = 0;
        int insertedAbs = 0;
        int conflictsTime = 0;
        int conflictsAbs = 0;
        int fallbackWarns = 0;
        int unknownEventTypes = 0;
        int unreadable = 0;
        int appliedWorkTime = 0;
        int skippedWorkTime = 0;
        int supersededTime = 0;
        int supersededAbs = 0;
        int clearedTime = 0;
        int clearedAbs = 0;
        int clearedWorkTime = 0;

        // ADR-032 D2 — buffer EntitlementBalanceRevalued replacement sets in event order
        // (the log by stream_id, stream_version, then the unpublished rows). Applied AFTER the absence
        // INSERTs so every targeted absence row exists whatever the event ordering;
        // last-wins within event order replays the live state (later revaluations supersede
        // earlier ones for the same absence — the live profile-PUT path overwrites in place).
        var revaluations = new List<AbsenceFeriedageReplacement>();

        foreach (var row in rows)
        {
            scanned++;

            // Resolve outbox_id: prefer the real outbox row; fall back to
            // stream_version for pre-S22 events. Warn-log post-S22 events
            // that surprisingly have no outbox row (anomalous in steady
            // state per ADR-018).
            long outboxId;
            if (row.OutboxId.HasValue)
            {
                outboxId = row.OutboxId.Value;
            }
            else
            {
                outboxId = row.StreamVersion;
                if (row.StoredAt >= S22DeployUtc)
                {
                    fallbackWarns++;
                    _logger.LogWarning(
                        "Post-S22 event {EventId} (stored_at={StoredAt:O}) has no matching outbox_events row; falling back to stream_version={StreamVersion}. This is anomalous in steady state.",
                        row.EventId, row.StoredAt, row.StreamVersion);
                }
            }

            IDomainEvent domainEvent;
            try
            {
                domainEvent = EventSerializer.Deserialize(row.EventType, row.Data);
            }
            catch (Exception ex)
            {
                // InvalidOperationException is EventSerializer's "unknown type": impossible while
                // its map and ReplayedTypes agree.
                if (ex is InvalidOperationException) unknownEventTypes++;
                unreadable++;
                LogSkipped(_logger, row.EventId, row.EventType, row.Data, CannotBeRead(ex));
                continue;
            }

            if (!HasWhatTheReplayNeeds(domainEvent, row.Data))
            {
                unreadable++;
                LogSkipped(_logger, row.EventId, row.EventType, row.Data, CannotBeRead(null));
                continue;
            }

            if (domainEvent is TimeEntryRegistered te)
            {
                // S145 / TASK-14507 (R48) — a SKEMA event retires its cell's predecessor FIRST,
                // then inserts; a TIME_POST event is inserted only.
                var teSource = HoursSource.Resolve(te.Source);
                if (string.Equals(teSource, HoursSource.Skema, StringComparison.Ordinal))
                {
                    markTimeCmd.Parameters["outboxId"].Value = outboxId;
                    markTimeCmd.Parameters["employeeId"].Value = te.EmployeeId;
                    markTimeCmd.Parameters["date"].Value = te.Date;
                    markTimeCmd.Parameters["taskId"].Value = (object?)te.TaskId ?? DBNull.Value;
                    supersededTime += await markTimeCmd.ExecuteNonQueryAsync(ct);
                }

                insertTimeCmd.Parameters["eventId"].Value = te.EventId;
                insertTimeCmd.Parameters["employeeId"].Value = te.EmployeeId;
                insertTimeCmd.Parameters["date"].Value = te.Date;
                insertTimeCmd.Parameters["hours"].Value = te.Hours;
                insertTimeCmd.Parameters["startTime"].Value = (object?)te.StartTime ?? DBNull.Value;
                insertTimeCmd.Parameters["endTime"].Value = (object?)te.EndTime ?? DBNull.Value;
                insertTimeCmd.Parameters["taskId"].Value = (object?)te.TaskId ?? DBNull.Value;
                insertTimeCmd.Parameters["activityType"].Value = (object?)te.ActivityType ?? DBNull.Value;
                insertTimeCmd.Parameters["agreementCode"].Value = te.AgreementCode;
                insertTimeCmd.Parameters["okVersion"].Value = te.OkVersion;
                insertTimeCmd.Parameters["voluntaryUnsocialHours"].Value = te.VoluntaryUnsocialHours;
                // Normalize OccurredAt to UTC — DomainEventBase defaults to
                // DateTime.UtcNow, but DB-roundtripped events may come back
                // as Unspecified-kind from JSON. Postgres timestamptz wants
                // a UTC value; DateTime.SpecifyKind is safe because the
                // event store always stores UTC per ADR-005.
                insertTimeCmd.Parameters["occurredAt"].Value = te.OccurredAt.Kind == DateTimeKind.Utc
                    ? te.OccurredAt
                    : DateTime.SpecifyKind(te.OccurredAt, DateTimeKind.Utc);
                insertTimeCmd.Parameters["actorId"].Value = (object?)te.ActorId ?? DBNull.Value;
                insertTimeCmd.Parameters["actorRole"].Value = (object?)te.ActorRole ?? DBNull.Value;
                insertTimeCmd.Parameters["correlationId"].Value = (object?)te.CorrelationId ?? DBNull.Value;
                insertTimeCmd.Parameters["outboxId"].Value = outboxId;
                insertTimeCmd.Parameters["source"].Value = teSource;

                var affected = await insertTimeCmd.ExecuteNonQueryAsync(ct);
                if (affected == 1) insertedTime++;
                else conflictsTime++;
            }
            else if (domainEvent is AbsenceRegistered ab)
            {
                // S145 / TASK-14507 (R48) — same mark-then-insert as the time-entry branch.
                var abSource = HoursSource.Resolve(ab.Source);
                if (string.Equals(abSource, HoursSource.Skema, StringComparison.Ordinal))
                {
                    markAbsCmd.Parameters["outboxId"].Value = outboxId;
                    markAbsCmd.Parameters["employeeId"].Value = ab.EmployeeId;
                    markAbsCmd.Parameters["date"].Value = ab.Date;
                    markAbsCmd.Parameters["absenceType"].Value = ab.AbsenceType;
                    supersededAbs += await markAbsCmd.ExecuteNonQueryAsync(ct);
                }

                insertAbsCmd.Parameters["eventId"].Value = ab.EventId;
                insertAbsCmd.Parameters["employeeId"].Value = ab.EmployeeId;
                insertAbsCmd.Parameters["date"].Value = ab.Date;
                insertAbsCmd.Parameters["absenceType"].Value = ab.AbsenceType;
                insertAbsCmd.Parameters["hours"].Value = ab.Hours;
                // ADR-032 D2 — materialize the authoritative per-absence feriedage.
                // Post-S66 events carry it in the payload; pre-S66 null-payload events
                // fall back to the convention in force when written: hours / 7.4 rounded
                // 4dp — byte-identical to the init.sql legacy backfill (ROUND(hours/7.4,4))
                // so a from-events rebuild equals the upgraded table.
                insertAbsCmd.Parameters["feriedage"].Value = ab.Feriedage.HasValue
                    ? ab.Feriedage.Value
                    : Math.Round(ab.Hours / 7.4m, 4, MidpointRounding.AwayFromZero);
                insertAbsCmd.Parameters["agreementCode"].Value = ab.AgreementCode;
                insertAbsCmd.Parameters["okVersion"].Value = ab.OkVersion;
                insertAbsCmd.Parameters["occurredAt"].Value = ab.OccurredAt.Kind == DateTimeKind.Utc
                    ? ab.OccurredAt
                    : DateTime.SpecifyKind(ab.OccurredAt, DateTimeKind.Utc);
                insertAbsCmd.Parameters["actorId"].Value = (object?)ab.ActorId ?? DBNull.Value;
                insertAbsCmd.Parameters["actorRole"].Value = (object?)ab.ActorRole ?? DBNull.Value;
                insertAbsCmd.Parameters["correlationId"].Value = (object?)ab.CorrelationId ?? DBNull.Value;
                insertAbsCmd.Parameters["outboxId"].Value = outboxId;
                insertAbsCmd.Parameters["source"].Value = abSource;

                var affected = await insertAbsCmd.ExecuteNonQueryAsync(ct);
                if (affected == 1) insertedAbs++;
                else conflictsAbs++;
            }
            else if (domainEvent is WorkTimeRegistered wt)
            {
                upsertWorkTimeCmd.Parameters["employeeId"].Value = wt.EmployeeId;
                upsertWorkTimeCmd.Parameters["date"].Value = wt.Date;
                upsertWorkTimeCmd.Parameters["intervals"].Value =
                    JsonSerializer.Serialize(wt.Intervals, IntervalsJsonOptions);
                upsertWorkTimeCmd.Parameters["occurredAt"].Value = wt.OccurredAt.Kind == DateTimeKind.Utc
                    ? wt.OccurredAt
                    : DateTime.SpecifyKind(wt.OccurredAt, DateTimeKind.Utc);
                upsertWorkTimeCmd.Parameters["actorId"].Value = (object?)wt.ActorId ?? DBNull.Value;
                upsertWorkTimeCmd.Parameters["actorRole"].Value = (object?)wt.ActorRole ?? DBNull.Value;
                upsertWorkTimeCmd.Parameters["correlationId"].Value = (object?)wt.CorrelationId ?? DBNull.Value;
                upsertWorkTimeCmd.Parameters["outboxId"].Value = outboxId;

                // affected==1 → inserted or updated; affected==0 → outbox_id<= guard
                // blocked a stale-event overwrite (a no-op, not a conflict error).
                var affected = await upsertWorkTimeCmd.ExecuteNonQueryAsync(ct);
                if (affected == 1) appliedWorkTime++;
                else skippedWorkTime++;
            }
            else if (domainEvent is TimeEntryCleared tc)
            {
                // S148 / TASK-14840 — the live clear's mark, with the clear's outbox_id; no insert.
                markTimeCmd.Parameters["outboxId"].Value = outboxId;
                markTimeCmd.Parameters["employeeId"].Value = tc.EmployeeId;
                markTimeCmd.Parameters["date"].Value = tc.Date;
                markTimeCmd.Parameters["taskId"].Value = tc.TaskId;
                clearedTime += await markTimeCmd.ExecuteNonQueryAsync(ct);
            }
            else if (domainEvent is AbsenceCleared ac)
            {
                markAbsCmd.Parameters["outboxId"].Value = outboxId;
                markAbsCmd.Parameters["employeeId"].Value = ac.EmployeeId;
                markAbsCmd.Parameters["date"].Value = ac.Date;
                markAbsCmd.Parameters["absenceType"].Value = ac.AbsenceType;
                clearedAbs += await markAbsCmd.ExecuteNonQueryAsync(ct);
            }
            else if (domainEvent is WorkTimeCleared wc)
            {
                // The guarded clear: 0 rows when the day is already cleared, absent, or registered
                // again after this clear (its outbox_id is larger), each a no-op, not an error.
                clearWorkTimeCmd.Parameters["outboxId"].Value = outboxId;
                clearWorkTimeCmd.Parameters["employeeId"].Value = wc.EmployeeId;
                clearWorkTimeCmd.Parameters["date"].Value = wc.Date;
                clearedWorkTime += await clearWorkTimeCmd.ExecuteNonQueryAsync(ct);
            }
            else if (domainEvent is EntitlementBalanceRevalued rev)
            {
                // ADR-032 D2 — defer the per-absence feriedage overwrites; they ride
                // employee-{id} streams and must land AFTER all absence INSERTs. Preserve
                // event order (the log, then the unpublished rows) so later
                // revaluations win for the same absence. NOTE: the entitlement_balances
                // `used` counter is NOT rebuilt here (see method-level observation) — this
                // service rebuilds only the event_id-keyed absence projection; the counter
                // is the authoritative store written by the live path, never replayed.
                revaluations.AddRange(rev.Replacements);
            }
            // Any other type is impossible given the SELECT WHERE clause;
            // the unknown-type branch above already handles deserialization
            // mismatches.
        }

        // ADR-032 D2 — apply the buffered replacement sets in event order. Each UPDATE is
        // keyed on the absence event_id; a missing target row (revaluation for an absence
        // outside this projection — should not happen) is a silent 0-row no-op here (the
        // live D4 path enforces row-count==set-size and rolls back on mismatch; the rebuild
        // is best-effort idempotent, mirroring the ON CONFLICT DO NOTHING insert posture).
        foreach (var repl in revaluations)
        {
            applyRevalCmd.Parameters["feriedage"].Value = repl.NewFeriedage;
            applyRevalCmd.Parameters["absenceEventId"].Value = repl.AbsenceEventId;
            await applyRevalCmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);

        return new ProjectionBackfillResult(
            Scanned: scanned,
            InsertedTime: insertedTime,
            InsertedAbsences: insertedAbs,
            ConflictsTime: conflictsTime,
            ConflictsAbsences: conflictsAbs,
            FallbackWarnings: fallbackWarns,
            UnknownEventTypes: unknownEventTypes,
            AppliedWorkTime: appliedWorkTime,
            SkippedWorkTime: skippedWorkTime,
            SupersededTime: supersededTime,
            SupersededAbsences: supersededAbs,
            ClearedTime: clearedTime,
            ClearedAbsences: clearedAbs,
            ClearedWorkTime: clearedWorkTime,
            FromOutbox: fromOutbox,
            Unreadable: unreadable);
    }

    /// <summary>
    /// The serializer refuses a missing required member but accepts a JSON null for one, and a content
    /// that is null altogether. Written to a NOT NULL column, one such event would fail the whole rebuild
    /// and stop the Backend from starting.
    /// </summary>
    private static bool HasWhatTheReplayNeeds(IDomainEvent? domainEvent, string data) => domainEvent switch
    {
        TimeEntryRegistered e => e.EmployeeId is not null && e.AgreementCode is not null && e.OkVersion is not null,
        AbsenceRegistered e => e.EmployeeId is not null && e.AbsenceType is not null
            && e.AgreementCode is not null && e.OkVersion is not null,
        WorkTimeRegistered e => e.EmployeeId is not null && e.Intervals is not null,
        TimeEntryCleared e => e.EmployeeId is not null && e.TaskId is not null,
        AbsenceCleared e => e.EmployeeId is not null && e.AbsenceType is not null,
        WorkTimeCleared e => e.EmployeeId is not null,
        EntitlementBalanceRevalued => EveryReplacementIsWhole(data),
        _ => false,
    };

    /// <summary>
    /// Read from the JSON, not from the event: the serializer fills a missing number in as 0 and a missing
    /// target as an empty id, and an explicit 0 is a valid number of days. One damaged replacement makes the
    /// whole revaluation unreadable.
    /// </summary>
    private static bool EveryReplacementIsWhole(string data)
    {
        using var content = JsonDocument.Parse(data);
        return content.RootElement.TryGetProperty("replacements", out var replacements)
            && replacements.ValueKind == JsonValueKind.Array
            && replacements.EnumerateArray().All(r =>
                r.ValueKind == JsonValueKind.Object
                && r.TryGetProperty("absenceEventId", out var target)
                && target.ValueKind == JsonValueKind.String && target.TryGetGuid(out _)
                && r.TryGetProperty("newFeriedage", out var days)
                && days.ValueKind == JsonValueKind.Number);
    }

    /// <summary>The reason for content that cannot be read: the kind of error only, since its message can quote the content.</summary>
    internal static string CannotBeRead(Exception? ex) =>
        $"its content cannot be read ({ex?.GetType().Name ?? "a value is missing"})";

    /// <summary>
    /// The one Error line of an event a rebuild had to skip: the event, the reason, and the person and the date
    /// where the content still gives them. Never throws: the event is already damaged, and a failure here would
    /// stop the rebuild. Shared with <see cref="AuditProjectionBackfillService"/>.
    /// </summary>
    internal static void LogSkipped(ILogger logger, Guid eventId, string eventType, string data, string reason)
    {
        var employeeId = "unknown";
        var date = "unknown";
        try
        {
            using var content = JsonDocument.Parse(data);
            employeeId = Member(content.RootElement, "employeeId");
            // A damaged date is content like any other: shown only when it is one.
            date = DateOnly.TryParseExact(Member(content.RootElement, "date"), "yyyy-MM-dd", out var day)
                ? day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                : "unknown";
        }
        catch (Exception)
        {
            // For example nested deeper than the reader allows. The line still names the event.
        }

        logger.LogError(
            "Rebuild skipped event {EventId} type={EventType} employee={EmployeeId} date={Date}: {Reason}, so the rebuilt tables lack it.",
            eventId, eventType, employeeId, date, reason);

        static string Member(JsonElement root, string name) =>
            root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.String
                ? value.GetString()!
                : "unknown";
    }
}
