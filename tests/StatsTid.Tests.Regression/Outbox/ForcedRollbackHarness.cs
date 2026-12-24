using System.Data;
using Npgsql;
using StatsTid.Infrastructure.Outbox;
using StatsTid.SharedKernel.Events;

namespace StatsTid.Tests.Regression.Outbox;

/// <summary>
/// S24 TASK-2408 forced-rollback harness for the per-endpoint atomic-outbox proof
/// (ADR-018 D3). Provides three reusable pieces every <c>*AtomicTests</c> class
/// composes against:
///
/// <list type="bullet">
///   <item><description><see cref="ThrowingOutboxEnqueue"/> — drop-in replacement for the
///   production <see cref="IOutboxEnqueue"/> that throws on every <see cref="EnqueueAsync"/>
///   call so the surrounding state-change transaction must roll back if the endpoint
///   honors the atomic-outbox contract.</description></item>
///   <item><description>Schema DDL extension (<see cref="ForcedRollbackSchema"/>) that
///   layers onto <see cref="Segmentation.TestFixtures.DockerHarness.SchemaDdl"/> the
///   tables every Phase-2 endpoint touches: state tables (<c>approval_periods</c>,
///   <c>agreement_configs</c>, <c>position_override_configs</c>, <c>wage_type_mappings</c>,
///   <c>overtime_balances</c>, <c>overtime_pre_approvals</c>, <c>timer_sessions</c>) and
///   audit tables (<c>approval_audit</c>, <c>agreement_config_audit</c>,
///   <c>position_override_config_audit</c>, <c>wage_type_mapping_audit</c>) plus the
///   <c>organizations</c> + <c>positions</c> FK parents. Mirrors
///   <see cref="Infrastructure.TxContractTests"/>' Phase-1 schema byte-for-byte (the same
///   <c>init.sql</c> rows); schema drift between this DDL and production must be mirrored
///   here.</description></item>
///   <item><description>Four DB assertion helpers (<see cref="AssertNoStateMutationAsync"/>,
///   <see cref="AssertNoAuditRowAsync"/>, <see cref="AssertNoEventRowAsync"/>,
///   <see cref="AssertNoOutboxRowAsync"/>) that count rows matching a filter and assert
///   the count is zero. Used by every test post-rollback to prove no side-effect leaked
///   outside the rolled-back transaction.</description></item>
/// </list>
///
/// <para>
/// Legacy test shape (the <c>*AtomicTests</c> under this <c>Outbox/</c> folder): each test
/// arranges fixture state, then MIRRORS the endpoint's orchestration verbatim in the test body —
/// open a connection, begin a tx, call the repository's <c>(conn, tx)</c> overload, append the
/// audit row (Pattern B only), call <see cref="ThrowingOutboxEnqueue.EnqueueAsync"/>, and expect
/// <see cref="InvalidOperationException"/>. The unhandled throw before <c>tx.CommitAsync</c> means
/// PostgreSQL rolls back the transaction; the four post-action assertions then pin that no state
/// row, no audit row, no canonical event row, and no outbox row was visible to a fresh connection.
/// </para>
///
/// <para>
/// KNOWN LIMITATION of that hand-mirrored shape (QUAL-016, S131 quality sweep): because the test
/// re-types the endpoint's save sequence instead of INVOKING the shipped endpoint, it only proves
/// "my hand-typed sequence rolls back" — NOT that the real endpoint does. If the endpoint's
/// orchestration drifts (commits before enqueue, opens its own connection/tx, is deleted), these
/// tests stay green. The contract under test (atomic rollback when the outbox throws) IS the same
/// at the orchestration surface and the wire surface, but only a wire-driven test pins the wiring.
/// </para>
///
/// <para>
/// THE WIRE-DRIVEN SHAPE these convert to: a booting <see cref="Hosting.StatsTidWebApplicationFactory"/>
/// (S27) boots the real <c>Backend.Api</c> against a Postgres testcontainer; a converted test posts
/// to the REAL endpoint over authenticated HTTP through
/// <see cref="Hosting.StatsTidWebApplicationFactory.WithThrowingOutbox"/> (or
/// <see cref="Hosting.StatsTidWebApplicationFactory.WithThrowOnSecondEnqueueOutbox"/> for the
/// dual-emit publish), expects the 5xx the escaped throw produces, then reuses the same
/// <c>AssertNo*Async</c> helpers below to pin no leakage. Proven precedent: S127's
/// <c>Approval.SendAtomicityTests</c>; the QUAL-016 spike conversion
/// <c>Hosting.AgreementConfigCreateAtomicHttpTests</c> (Pattern B). The assertion helpers below are
/// harness-agnostic — they read a fresh connection and are reused unchanged by BOTH shapes.
/// </para>
/// </summary>
internal static class ForcedRollbackHarness
{
    /// <summary>
    /// Forced-failure <see cref="IOutboxEnqueue"/> decorator. Every call to
    /// <see cref="EnqueueAsync"/> throws <see cref="InvalidOperationException"/> with a
    /// stable message so tests can assert against it. Used to drive the converted
    /// endpoint's atomic-outbox path through its rollback branch — the production path
    /// is "<c>repo.SomeAsync(conn, tx, ...)</c> + <c>repo.AppendAuditAsync(conn, tx, ...)</c>
    /// + <c>outbox.EnqueueAsync(conn, tx, ...)</c> + <c>tx.CommitAsync()</c>", and a throw
    /// at the third step before the commit forces PostgreSQL to roll back the
    /// transaction on dispose.
    /// </summary>
    public sealed class ThrowingOutboxEnqueue : IOutboxEnqueue
    {
        public const string ThrowMessage = "Forced rollback for testing";

        public Task EnqueueAsync(
            NpgsqlConnection conn,
            NpgsqlTransaction tx,
            string streamId,
            IDomainEvent @event,
            CancellationToken ct = default)
        {
            throw new InvalidOperationException(ThrowMessage);
        }

        // S27 TASK-2703: same forced-rollback semantics on the new overload.
        // Throws the same InvalidOperationException(ThrowMessage) so any S27
        // atomic-projection test that wires this double through an
        // EnqueueAndReturnIdAsync call site sees identical rollback behavior
        // to the existing EnqueueAsync sites.
        public Task<long> EnqueueAndReturnIdAsync(
            NpgsqlConnection conn,
            NpgsqlTransaction tx,
            string streamId,
            IDomainEvent @event,
            CancellationToken ct = default)
        {
            throw new InvalidOperationException(ThrowMessage);
        }
    }

    /// <summary>
    /// S121 / TASK-12102 — throw-on-SECOND-call variant of <see cref="ThrowingOutboxEnqueue"/>
    /// for DUAL-EMIT orchestrations (the publish endpoint's ADR-019 D1 supersession flow:
    /// state → PUBLISHED audit → outbox enqueue #1 → ARCHIVED audit → outbox enqueue #2 →
    /// commit). <see cref="ThrowingOutboxEnqueue"/> throws on EVERY call and therefore never
    /// reaches the archive leg — this decorator DELEGATES the first call to a REAL
    /// <see cref="IOutboxEnqueue"/> (so the first outbox row genuinely lands IN-TX) and throws
    /// <see cref="InvalidOperationException"/> with the same
    /// <see cref="ThrowingOutboxEnqueue.ThrowMessage"/> on the second and any later call. A
    /// fault AFTER the archive leg must roll back the WHOLE tx — including the first,
    /// successfully-inserted outbox row — which is exactly what the post-rollback
    /// <c>AssertNoOutboxRowAsync</c> on the FIRST stream pins.
    /// </summary>
    public sealed class ThrowOnSecondCallOutboxEnqueue : IOutboxEnqueue
    {
        private readonly IOutboxEnqueue _inner;
        private int _calls;

        public ThrowOnSecondCallOutboxEnqueue(IOutboxEnqueue inner) => _inner = inner;

        public Task EnqueueAsync(
            NpgsqlConnection conn,
            NpgsqlTransaction tx,
            string streamId,
            IDomainEvent @event,
            CancellationToken ct = default)
        {
            ThrowIfNotFirst();
            return _inner.EnqueueAsync(conn, tx, streamId, @event, ct);
        }

        public Task<long> EnqueueAndReturnIdAsync(
            NpgsqlConnection conn,
            NpgsqlTransaction tx,
            string streamId,
            IDomainEvent @event,
            CancellationToken ct = default)
        {
            ThrowIfNotFirst();
            return _inner.EnqueueAndReturnIdAsync(conn, tx, streamId, @event, ct);
        }

        private void ThrowIfNotFirst()
        {
            if (Interlocked.Increment(ref _calls) > 1)
                throw new InvalidOperationException(ThrowingOutboxEnqueue.ThrowMessage);
        }
    }

    /// <summary>
    /// SQL DDL covering every table the Phase-2 forced-rollback tests touch. Idempotent
    /// (uses <c>CREATE TABLE IF NOT EXISTS</c>) so it's safe to re-apply on the same
    /// container across test classes. Mirrors <c>docker/postgres/init.sql</c> for the
    /// covered rows; schema drift in those tables must be mirrored here.
    /// </summary>
    public const string ForcedRollbackSchema = """
        CREATE TABLE IF NOT EXISTS organizations (
            org_id              TEXT        PRIMARY KEY,
            org_name            TEXT        NOT NULL,
            org_type            TEXT        NOT NULL CHECK (org_type IN ('MAO', 'ORGANISATION')),
            parent_org_id       TEXT        REFERENCES organizations(org_id),
            materialized_path   TEXT        NOT NULL,
            agreement_code      TEXT        NOT NULL DEFAULT 'AC',
            ok_version          TEXT        NOT NULL DEFAULT 'OK24',
            is_active           BOOLEAN     NOT NULL DEFAULT TRUE,
            created_at          TIMESTAMPTZ NOT NULL DEFAULT NOW(),
            updated_at          TIMESTAMPTZ NOT NULL DEFAULT NOW()
        );

        CREATE TABLE IF NOT EXISTS positions (
            position_code   TEXT        PRIMARY KEY,
            display_label   TEXT        NOT NULL,
            agreement_code  TEXT        NOT NULL,
            is_active       BOOLEAN     NOT NULL DEFAULT true,
            created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW()
        );

        CREATE TABLE IF NOT EXISTS approval_periods (
            period_id           UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
            employee_id         TEXT        NOT NULL,
            org_id              TEXT        NOT NULL REFERENCES organizations(org_id),
            period_start        DATE        NOT NULL,
            period_end          DATE        NOT NULL,
            period_type         TEXT        NOT NULL CHECK (period_type IN ('WEEKLY', 'MONTHLY')),
            status              TEXT        NOT NULL DEFAULT 'DRAFT' CHECK (status IN ('DRAFT', 'EMPLOYEE_APPROVED', 'SUBMITTED', 'APPROVED', 'REJECTED')),
            submitted_at        TIMESTAMPTZ,
            submitted_by        TEXT,
            approved_by         TEXT,
            approved_at         TIMESTAMPTZ,
            rejection_reason    TEXT,
            employee_approved_at TIMESTAMPTZ,
            employee_approved_by TEXT,
            employee_deadline   DATE,
            manager_deadline    DATE,
            -- The approval-routing columns ApprovalPeriodRepository.UpdateStatusAsync writes on the
            -- APPROVED/REJECTED paths (ADR-027).
            designated_approver_id TEXT,
            approval_method     TEXT        DEFAULT 'PRE_REPORTING_LINE'
                                            CHECK (approval_method IN ('DESIGNATED_MANAGER', 'ORG_SCOPE_FALLBACK', 'ACTING_MANAGER', 'PRE_REPORTING_LINE', 'UNIT_LEADER', 'UNIT_LEADER_VIKAR')),
            agreement_code      TEXT        NOT NULL,
            ok_version          TEXT        NOT NULL,
            created_at          TIMESTAMPTZ NOT NULL DEFAULT NOW(),
            version             BIGINT      NOT NULL DEFAULT 1,
            blank_weekdays      DATE[]      NOT NULL DEFAULT '{}',
            UNIQUE (employee_id, period_start, period_end)
        );
        CREATE INDEX IF NOT EXISTS idx_approval_employee ON approval_periods(employee_id);
        CREATE INDEX IF NOT EXISTS idx_approval_org ON approval_periods(org_id);
        CREATE INDEX IF NOT EXISTS idx_approval_status ON approval_periods(status);
        CREATE INDEX IF NOT EXISTS idx_approval_period ON approval_periods(period_start, period_end);
        CREATE INDEX IF NOT EXISTS idx_approval_employee_period_end ON approval_periods (employee_id, period_end DESC);

        CREATE TABLE IF NOT EXISTS approval_audit (
            audit_id            BIGSERIAL   PRIMARY KEY,
            period_id           UUID        NOT NULL,
            action              TEXT        NOT NULL CHECK (action IN ('CREATED', 'SUBMITTED', 'APPROVED', 'REJECTED', 'REOPENED')),
            actor_id            TEXT        NOT NULL,
            actor_role          TEXT        NOT NULL,
            comment             TEXT,
            timestamp           TIMESTAMPTZ NOT NULL DEFAULT NOW(),
            version_before      BIGINT      NULL,
            version_after       BIGINT      NULL
        );
        CREATE INDEX IF NOT EXISTS idx_approval_audit_period ON approval_audit(period_id);

        CREATE TABLE IF NOT EXISTS agreement_configs (
            config_id               UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
            agreement_code          TEXT        NOT NULL,
            ok_version              TEXT        NOT NULL,
            status                  TEXT        NOT NULL DEFAULT 'DRAFT' CHECK (status IN ('DRAFT', 'ACTIVE', 'ARCHIVED')),
            weekly_norm_hours       DECIMAL     NOT NULL,
            norm_model              TEXT        NOT NULL DEFAULT 'WEEKLY_HOURS',
            annual_norm_hours       DECIMAL     NOT NULL DEFAULT 1924,
            has_overtime            BOOLEAN     NOT NULL,
            has_merarbejde          BOOLEAN     NOT NULL,
            evening_supplement_enabled  BOOLEAN NOT NULL DEFAULT FALSE,
            night_supplement_enabled    BOOLEAN NOT NULL DEFAULT FALSE,
            weekend_supplement_enabled  BOOLEAN NOT NULL DEFAULT FALSE,
            holiday_supplement_enabled  BOOLEAN NOT NULL DEFAULT FALSE,
            evening_start           INT         NOT NULL DEFAULT 17,
            evening_end             INT         NOT NULL DEFAULT 23,
            night_start             INT         NOT NULL DEFAULT 23,
            night_end               INT         NOT NULL DEFAULT 6,
            evening_rate            DECIMAL     NOT NULL DEFAULT 1.25,
            night_rate              DECIMAL     NOT NULL DEFAULT 1.50,
            weekend_saturday_rate   DECIMAL     NOT NULL DEFAULT 1.50,
            weekend_sunday_rate     DECIMAL     NOT NULL DEFAULT 2.0,
            holiday_rate            DECIMAL     NOT NULL DEFAULT 2.0,
            on_call_duty_enabled    BOOLEAN     NOT NULL DEFAULT FALSE,
            on_call_duty_rate       DECIMAL     NOT NULL DEFAULT 0.33,
            call_in_work_enabled    BOOLEAN     NOT NULL DEFAULT FALSE,
            call_in_minimum_hours   DECIMAL     NOT NULL DEFAULT 3.0,
            call_in_rate            DECIMAL     NOT NULL DEFAULT 1.0,
            travel_time_enabled     BOOLEAN     NOT NULL DEFAULT FALSE,
            working_travel_rate     DECIMAL     NOT NULL DEFAULT 1.0,
            non_working_travel_rate DECIMAL     NOT NULL DEFAULT 0.5,
            max_daily_hours         DECIMAL     NOT NULL DEFAULT 13.0,
            minimum_rest_hours      DECIMAL     NOT NULL DEFAULT 11.0,
            rest_period_derogation_allowed BOOLEAN NOT NULL DEFAULT FALSE,
            weekly_max_hours_reference_period INT NOT NULL DEFAULT 17,
            voluntary_unsocial_hours_allowed BOOLEAN NOT NULL DEFAULT TRUE,
            default_compensation_model TEXT NOT NULL DEFAULT 'AFSPADSERING' CONSTRAINT agreement_configs_default_compensation_model_check CHECK (default_compensation_model IN ('AFSPADSERING', 'UDBETALING')),
            employee_compensation_choice BOOLEAN NOT NULL DEFAULT FALSE,
            max_overtime_hours_per_period DECIMAL NOT NULL DEFAULT 0,
            overtime_requires_pre_approval BOOLEAN NOT NULL DEFAULT FALSE,
            created_by              TEXT        NOT NULL DEFAULT 'SYSTEM_SEED',
            created_at              TIMESTAMPTZ NOT NULL DEFAULT NOW(),
            updated_at              TIMESTAMPTZ NOT NULL DEFAULT NOW(),
            published_at            TIMESTAMPTZ,
            archived_at             TIMESTAMPTZ,
            -- S148 C-2: mandatory, no DEFAULT, as init.sql (a default here once masked a NOT NULL column).
            applies_from            DATE        NOT NULL,
            cloned_from_id         UUID        REFERENCES agreement_configs(config_id),
            description             TEXT,
            version                 BIGINT      NOT NULL DEFAULT 1
        );

        CREATE TABLE IF NOT EXISTS agreement_config_audit (
            audit_id        BIGSERIAL   PRIMARY KEY,
            config_id       UUID        NOT NULL,
            action          TEXT        NOT NULL CHECK (action IN ('CREATED', 'UPDATED', 'PUBLISHED', 'ARCHIVED', 'CLONED')),
            previous_data   JSONB,
            new_data        JSONB,
            actor_id        TEXT        NOT NULL,
            actor_role      TEXT        NOT NULL,
            timestamp       TIMESTAMPTZ NOT NULL DEFAULT NOW(),
            version_before  BIGINT,
            version_after   BIGINT
        );

        CREATE TABLE IF NOT EXISTS position_override_configs (
            override_id         UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
            agreement_code      TEXT        NOT NULL,
            ok_version          TEXT        NOT NULL,
            position_code       TEXT        NOT NULL REFERENCES positions(position_code),
            status              TEXT        NOT NULL DEFAULT 'ACTIVE' CHECK (status IN ('ACTIVE', 'INACTIVE')),
            weekly_norm_hours   DECIMAL,
            created_by          TEXT        NOT NULL DEFAULT 'SYSTEM_SEED',
            created_at          TIMESTAMPTZ NOT NULL DEFAULT NOW(),
            updated_at          TIMESTAMPTZ NOT NULL DEFAULT NOW(),
            description         TEXT,
            version             BIGINT      NOT NULL DEFAULT 1,
            -- S148 C-2: mandatory, no DEFAULT, as init.sql.
            applies_from        DATE        NOT NULL
        );

        -- S148 NR-P8: the override's append-only version history, as init.sql (every override writer
        -- inserts a version row from TASK-14818 on).
        CREATE TABLE IF NOT EXISTS position_override_config_versions (
            version_id          BIGSERIAL   PRIMARY KEY,
            override_id         UUID        NOT NULL REFERENCES position_override_configs(override_id),
            applies_from        DATE        NOT NULL,
            state               TEXT        NOT NULL CHECK (state IN ('ACTIVE', 'INACTIVE')),
            weekly_norm_hours   DECIMAL,
            recorded_at         TIMESTAMPTZ NOT NULL DEFAULT clock_timestamp(),
            recorded_by         TEXT        NOT NULL
        );
        CREATE INDEX IF NOT EXISTS idx_position_override_config_versions_read
            ON position_override_config_versions (override_id, applies_from, recorded_at);

        CREATE UNIQUE INDEX IF NOT EXISTS idx_position_override_active_unique
            ON position_override_configs (agreement_code, ok_version, position_code)
            WHERE status = 'ACTIVE';

        CREATE TABLE IF NOT EXISTS position_override_config_audit (
            audit_id        BIGSERIAL   PRIMARY KEY,
            override_id     UUID        NOT NULL,
            action          TEXT        NOT NULL CHECK (action IN ('CREATED', 'UPDATED', 'ACTIVATED', 'DEACTIVATED')),
            previous_data   JSONB,
            new_data        JSONB,
            actor_id        TEXT        NOT NULL,
            actor_role      TEXT        NOT NULL,
            timestamp       TIMESTAMPTZ NOT NULL DEFAULT NOW(),
            version_before  BIGINT,
            version_after   BIGINT
        );

        CREATE TABLE IF NOT EXISTS wage_type_mapping_audit (
            audit_id        BIGSERIAL   PRIMARY KEY,
            time_type       TEXT        NOT NULL,
            ok_version      TEXT        NOT NULL,
            agreement_code  TEXT        NOT NULL,
            position        TEXT        NOT NULL DEFAULT '',
            action          TEXT        NOT NULL CHECK (action IN ('CREATED', 'UPDATED', 'DELETED', 'SUPERSEDED')),
            previous_data   JSONB,
            new_data        JSONB,
            actor_id        TEXT        NOT NULL,
            actor_role      TEXT        NOT NULL,
            timestamp       TIMESTAMPTZ NOT NULL DEFAULT NOW(),
            version_before  BIGINT,
            version_after   BIGINT
        );

        CREATE TABLE IF NOT EXISTS overtime_balances (
            balance_id          UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
            employee_id         TEXT        NOT NULL,
            agreement_code      TEXT        NOT NULL,
            period_year         INT         NOT NULL,
            accumulated         DECIMAL     NOT NULL DEFAULT 0,
            paid_out            DECIMAL     NOT NULL DEFAULT 0,
            afspadsering_used   DECIMAL     NOT NULL DEFAULT 0,
            compensation_model  TEXT        NOT NULL DEFAULT 'AFSPADSERING' CONSTRAINT overtime_balances_compensation_model_check CHECK (compensation_model IN ('AFSPADSERING', 'UDBETALING')),
            updated_at          TIMESTAMPTZ NOT NULL DEFAULT NOW(),
            UNIQUE (employee_id, period_year)
        );

        CREATE TABLE IF NOT EXISTS overtime_pre_approvals (
            id                  UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
            employee_id         TEXT        NOT NULL,
            period_start        DATE        NOT NULL,
            period_end          DATE        NOT NULL,
            max_hours           DECIMAL     NOT NULL,
            approved_by         TEXT,
            approved_at         TIMESTAMPTZ,
            status              TEXT        NOT NULL DEFAULT 'PENDING' CHECK (status IN ('PENDING', 'APPROVED', 'REJECTED')),
            reason              TEXT,
            created_at          TIMESTAMPTZ NOT NULL DEFAULT NOW()
        );

        CREATE TABLE IF NOT EXISTS timer_sessions (
            session_id      UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
            employee_id     TEXT        NOT NULL,
            date            DATE        NOT NULL,
            check_in_at     TIMESTAMPTZ NOT NULL,
            check_out_at    TIMESTAMPTZ,
            is_active       BOOLEAN     NOT NULL DEFAULT TRUE,
            created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW()
        );

        CREATE TABLE IF NOT EXISTS wage_type_mappings (
            mapping_id      UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
            time_type       TEXT        NOT NULL,
            wage_type       TEXT        NOT NULL CHECK (wage_type ~ '\S'),
            ok_version      TEXT        NOT NULL,
            agreement_code  TEXT        NOT NULL,
            position        TEXT        NOT NULL DEFAULT '',
            description     TEXT,
            created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW(),
            version         BIGINT      NOT NULL DEFAULT 1,
            effective_from  DATE        NOT NULL,
            effective_to    DATE
        );

        CREATE UNIQUE INDEX IF NOT EXISTS idx_wtm_natural_key_open
            ON wage_type_mappings (time_type, ok_version, agreement_code, position)
            WHERE effective_to IS NULL;

        CREATE UNIQUE INDEX IF NOT EXISTS idx_wtm_natural_key_history
            ON wage_type_mappings (time_type, ok_version, agreement_code, position, effective_from);

        -- The dated-row rules of init.sql, last segment. After the unique indexes, as there: PostgreSQL
        -- checks the older index first, and a clash of start days must answer 23505. Guarded, because
        -- both copies of this table can be applied to one database.
        CREATE EXTENSION IF NOT EXISTS btree_gist;
        DO $$
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM pg_constraint
                           WHERE conrelid = 'wage_type_mappings'::regclass
                             AND conname = 'wage_type_mappings_end_not_before_start') THEN
                ALTER TABLE wage_type_mappings ADD CONSTRAINT wage_type_mappings_end_not_before_start
                    CHECK (effective_to IS NULL OR effective_to >= effective_from);
            END IF;
            IF NOT EXISTS (SELECT 1 FROM pg_constraint
                           WHERE conrelid = 'wage_type_mappings'::regclass
                             AND conname = 'wage_type_mappings_no_overlap') THEN
                ALTER TABLE wage_type_mappings ADD CONSTRAINT wage_type_mappings_no_overlap
                    EXCLUDE USING gist (time_type WITH =, ok_version WITH =, agreement_code WITH =, position WITH =,
                                        daterange(effective_from, effective_to, '[)') WITH &&);
            END IF;
        END
        $$;
        """;

    /// <summary>
    /// Applies <see cref="ForcedRollbackSchema"/> against the supplied connection string
    /// and seeds the FK parents the Phase-2 endpoints reference (one organization, one
    /// position). Idempotent — safe to call multiple times across test classes on the
    /// same container.
    /// </summary>
    public static async Task ApplySchemaAsync(string connectionString, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using (var cmd = new NpgsqlCommand(ForcedRollbackSchema, conn))
            await cmd.ExecuteNonQueryAsync(ct);

        // Seed FK parents reused across all Pattern-B tests.
        await using (var seedOrg = new NpgsqlCommand(
            """
            INSERT INTO organizations (org_id, org_name, org_type, materialized_path, agreement_code, ok_version)
            VALUES ('STY02', 'STY02 Test Org', 'ORGANISATION', '/STY02/', 'HK', 'OK24')
            ON CONFLICT (org_id) DO NOTHING
            """, conn))
            await seedOrg.ExecuteNonQueryAsync(ct);
        await using (var seedPos = new NpgsqlCommand(
            """
            INSERT INTO positions (position_code, display_label, agreement_code)
            VALUES ('DEPARTMENT_HEAD', 'Kontorchef', 'AC')
            ON CONFLICT (position_code) DO NOTHING
            """, conn))
            await seedPos.ExecuteNonQueryAsync(ct);
    }

    // ─── DB assertion helpers ────────────────────────────────────────────────

    /// <summary>
    /// Asserts no row in <paramref name="tableName"/> matches <paramref name="filterSql"/>
    /// (a parameter-free <c>WHERE</c>-clause body) — i.e. the converted endpoint's state
    /// table mutation must NOT have leaked outside the rolled-back tx. Reads on a fresh
    /// connection so MVCC isolation guarantees we see only committed data.
    /// </summary>
    public static async Task AssertNoStateMutationAsync(
        string connectionString, string tableName, string filterSql, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            $"SELECT COUNT(*) FROM {tableName} WHERE {filterSql}", conn);
        var count = Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));
        Assert.Equal(0L, count);
    }

    /// <summary>
    /// Asserts no row in <paramref name="auditTableName"/> matches <paramref name="filterSql"/>
    /// — i.e. the audit row the converted endpoint emits in-tx (Pattern B endpoints) must
    /// NOT have leaked outside the rolled-back tx. Pattern C tests (Overtime, Timer) do not
    /// emit audit rows and skip this assertion.
    /// </summary>
    public static async Task AssertNoAuditRowAsync(
        string connectionString, string auditTableName, string filterSql, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            $"SELECT COUNT(*) FROM {auditTableName} WHERE {filterSql}", conn);
        var count = Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));
        Assert.Equal(0L, count);
    }

    /// <summary>
    /// Asserts no row in the canonical <c>events</c> table has a matching
    /// <paramref name="streamId"/>. The forced-rollback throw happens BEFORE the outbox
    /// publisher would ever drain the row to canonical events, so this assertion is
    /// trivially true for the rollback path; it pins the contract that the publisher
    /// never published a non-existent outbox row.
    /// </summary>
    public static async Task AssertNoEventRowAsync(
        string connectionString, string streamId, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM events WHERE stream_id = @streamId", conn);
        cmd.Parameters.AddWithValue("streamId", streamId);
        var count = Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));
        Assert.Equal(0L, count);
    }

    /// <summary>
    /// Asserts no row in <c>outbox_events</c> has a matching <paramref name="streamId"/>
    /// — the load-bearing assertion of the rolled-back atomic-outbox contract. If the
    /// throw ran AFTER <c>tx.CommitAsync</c> (or if <c>EnqueueAsync</c> opened its own
    /// auto-commit tx), the outbox row would survive on a fresh connection and this
    /// assertion would fail.
    /// </summary>
    public static async Task AssertNoOutboxRowAsync(
        string connectionString, string streamId, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM outbox_events WHERE stream_id = @streamId", conn);
        cmd.Parameters.AddWithValue("streamId", streamId);
        var count = Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));
        Assert.Equal(0L, count);
    }
}
