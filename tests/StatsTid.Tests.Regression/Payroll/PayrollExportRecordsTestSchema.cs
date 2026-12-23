using Npgsql;

namespace StatsTid.Tests.Regression.Payroll;

/// <summary>
/// S90 / TASK-9002 — DDL extending the baseline DockerHarness schema with the tables the
/// payroll export and correction use beyond the outbox + audit tables:
/// <c>payroll_export_records</c> (the per-(employee, year, month) lock + manifest + idempotency
/// row), <c>payroll_deliveries</c> (the messages to payroll), <c>payroll_corrections</c> (the stored answers)
/// and <c>approval_periods</c> (for the B2 <c>FOR UPDATE</c> APPROVED re-check).
///
/// <para>
/// Copies <c>docker/postgres/init.sql</c>'s CREATE of <c>payroll_export_records</c> text for text (the columns, their
/// column CHECKs and the paired CHECK <c>payroll_export_records_balances_paired</c>); the harness-drift guard
/// (<c>HarnessDdlMatchesInitSqlTests</c>) compares all four. <c>approval_periods.org_id</c> FKs <c>organizations</c>, supplied
/// by <see cref="PhaseE.AuditProjectionTestSchema"/> (applied alongside in the test fixture).
/// Schema drift between this DDL and production must be mirrored here.
/// </para>
/// </summary>
internal static class PayrollExportRecordsTestSchema
{
    public const string Ddl = """
        CREATE TABLE IF NOT EXISTS payroll_export_records (
            export_id                UUID          PRIMARY KEY,
            period_id                UUID          NULL,
            employee_id              TEXT          NOT NULL,
            year                     INT           NOT NULL,
            month                    INT           NOT NULL,
            exported_at              TIMESTAMPTZ   NOT NULL DEFAULT NOW(),
            original_lines           JSONB         NOT NULL,
            current_effective_lines  JSONB         NOT NULL,
            content_hash             TEXT          NOT NULL,
            source                   TEXT          NOT NULL DEFAULT 'CALCULATE_AND_EXPORT',
            opening_balance          NUMERIC       NULL,
            closing_balance          NUMERIC       NULL,
            balance_provenance       TEXT          NULL,
            -- S150 TASK-15040 (REF:187): the nine flex columns and the CHECK, copied from init.sql's CREATE.
            flex_cap_state              TEXT          NULL,
            flex_cap_removed_hours      NUMERIC       NULL CHECK (flex_cap_removed_hours >= 0),
            flex_exit_kind              TEXT          NULL,
            flex_exit_date              DATE          NULL,
            flex_exit_forfeited_hours   NUMERIC       NULL CHECK (flex_exit_forfeited_hours >= 0),
            flex_exit_deficit_hours     NUMERIC       NULL CHECK (flex_exit_deficit_hours >= 0),
            flex_minus_cap_breach_hours NUMERIC       NULL CHECK (flex_minus_cap_breach_hours >= 0),
            flex_daily_cap_excess_hours NUMERIC       NULL CHECK (flex_daily_cap_excess_hours >= 0),
            flex_membership_stretches   TEXT          NULL,
            CONSTRAINT uq_payroll_export_employee_month UNIQUE (employee_id, year, month),
            CONSTRAINT payroll_export_records_balances_paired CHECK (
                (opening_balance IS NULL AND closing_balance IS NULL AND balance_provenance IS NULL
                    AND flex_cap_state IS NULL AND flex_cap_removed_hours IS NULL
                    AND flex_exit_kind IS NULL AND flex_exit_date IS NULL
                    AND flex_exit_forfeited_hours IS NULL AND flex_exit_deficit_hours IS NULL
                    AND flex_minus_cap_breach_hours IS NULL AND flex_daily_cap_excess_hours IS NULL
                    AND flex_membership_stretches IS NULL)
                OR (opening_balance IS NOT NULL AND closing_balance IS NOT NULL AND balance_provenance IS NOT NULL
                    AND balance_provenance IN ('LEDGER_START', 'CHAINED', 'REHIRE')
                    AND flex_cap_state IS NOT NULL AND flex_cap_state IN ('NO_CAP_CONFIGURED', 'WITHIN_CAP', 'FORFEITED', 'PAID_1_1', 'EXCEPTION', 'OFF_SCHEME')
                    AND flex_cap_removed_hours IS NOT NULL AND flex_daily_cap_excess_hours IS NOT NULL
                    AND (flex_cap_state NOT IN ('FORFEITED', 'PAID_1_1') OR flex_cap_removed_hours > 0)
                    AND flex_membership_stretches IS NOT NULL
                    AND flex_membership_stretches ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}\.\.[0-9]{4}-[0-9]{2}-[0-9]{2} (ON|OFF)(; [0-9]{4}-[0-9]{2}-[0-9]{2}\.\.[0-9]{4}-[0-9]{2}-[0-9]{2} (ON|OFF))*$'
                    AND num_nonnulls(flex_exit_kind, flex_exit_date, flex_exit_forfeited_hours, flex_exit_deficit_hours) IN (0, 4)
                    AND (flex_exit_kind IS NULL OR flex_exit_kind IN ('LEAVER', 'LEFT_SCHEME'))
                    AND (flex_exit_date IS NULL
                         OR flex_exit_date BETWEEN make_date(year, month, 1) AND ((make_date(year, month, 1) + INTERVAL '1 month')::date - 1))
                    AND (flex_exit_kind IS DISTINCT FROM 'LEAVER' OR closing_balance = 0)
                    AND (flex_exit_kind IS DISTINCT FROM 'LEFT_SCHEME'
                         OR flex_exit_date <> ((make_date(year, month, 1) + INTERVAL '1 month')::date - 1)
                         OR closing_balance = 0)
                    AND (flex_cap_state <> 'OFF_SCHEME'
                         OR (opening_balance = 0 AND closing_balance = 0
                             AND flex_cap_removed_hours = 0 AND flex_daily_cap_excess_hours = 0
                             AND flex_exit_kind IS NULL))
                    AND (flex_minus_cap_breach_hours IS NULL
                         OR (flex_exit_kind IS DISTINCT FROM 'LEAVER'
                             AND flex_exit_date IS DISTINCT FROM ((make_date(year, month, 1) + INTERVAL '1 month')::date - 1))))
            )
        );

        CREATE INDEX IF NOT EXISTS idx_payroll_export_records_period
            ON payroll_export_records (period_id);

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
            -- The payroll export's four-eyes re-check reads COALESCE(employee_approved_by, submitted_by) (SEC-053).
            employee_approved_by TEXT,
            employee_deadline   DATE,
            manager_deadline    DATE,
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

        CREATE TABLE IF NOT EXISTS payroll_deliveries (
            delivery_seq     BIGSERIAL    PRIMARY KEY,
            message_id       UUID         NOT NULL UNIQUE,
            kind             TEXT         NOT NULL CHECK (kind IN ('EXPORT', 'CORRECTION')),
            employee_id      TEXT         NOT NULL,
            year             INT          NOT NULL,
            month            INT          NOT NULL CHECK (month BETWEEN 1 AND 12),
            body             TEXT         NOT NULL,
            created_at       TIMESTAMPTZ  NOT NULL,
            next_attempt_at  TIMESTAMPTZ  NOT NULL,
            attempt_count    INT          NOT NULL DEFAULT 0 CHECK (attempt_count >= 0),
            last_attempt_at  TIMESTAMPTZ  NULL,
            last_status_code INT          NULL,
            last_error       TEXT         NULL,
            delivered_at     TIMESTAMPTZ  NULL
        );
        CREATE INDEX IF NOT EXISTS idx_payroll_deliveries_pending
            ON payroll_deliveries (employee_id, delivery_seq) WHERE delivered_at IS NULL;
        CREATE INDEX IF NOT EXISTS idx_payroll_deliveries_month
            ON payroll_deliveries (employee_id, year, month);

        CREATE TABLE IF NOT EXISTS payroll_corrections (
            correction_id     UUID         PRIMARY KEY,
            idempotency_token UUID         NOT NULL UNIQUE,
            employee_id       TEXT         NOT NULL,
            year              INT          NOT NULL,
            month             INT          NOT NULL CHECK (month BETWEEN 1 AND 12),
            answer            TEXT         NOT NULL,
            created_at        TIMESTAMPTZ  NOT NULL
        );
        """;

    public static async Task ApplyAsync(string connectionString, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(Ddl, conn);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// The employee's <c>users</c> row (the table comes from <see cref="PhaseE.AuditProjectionTestSchema"/>): payroll reads the
    /// organisation of its audit row there. Idempotent.
    /// </summary>
    public static async Task SeedUserAsync(
        string connectionString, string employeeId, string orgId, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO users (user_id, username, password_hash, display_name, primary_org_id)
            VALUES (@id, @id, 'dev-only', @id, @org)
            ON CONFLICT (user_id) DO NOTHING
            """, conn);
        cmd.Parameters.AddWithValue("id", employeeId);
        cmd.Parameters.AddWithValue("org", orgId);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
