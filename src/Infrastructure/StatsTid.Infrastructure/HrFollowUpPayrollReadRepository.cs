using Npgsql;
using NpgsqlTypes;

namespace StatsTid.Infrastructure;

/// <summary>
/// One month, correction or payout payroll has not received. <paramref name="EmployeeId"/> is null only
/// for an event that could not be read. <paramref name="ErrorDetail"/> is filled for global scope only.
/// </summary>
public sealed record HrPayrollUndeliveredRow(
    string Kind,
    string? EmployeeId,
    string? DisplayName,
    string? OrgId,
    int? Year,
    int? Month,
    string? EntitlementType,
    int? EntitlementYear,
    DateTimeOffset WaitingSince,
    int Attempts,
    string? Reason,
    string? MissingPayCode,
    string? ErrorDetail);

/// <summary>
/// What payroll has not received, for HR's follow-up list. Reads payroll's tables and never writes them,
/// and never reads a message's text (ADR-034 D4). Stateless, so a singleton.
/// </summary>
public sealed class HrFollowUpPayrollReadRepository(DbConnectionFactory connectionFactory)
{
    // One statement, so the count and the rows describe the same moment.
    //
    // '_EVENT' is SettlementInboxLineRepository.EventLevelBucket in the Payroll service: the inbox row that
    // says a payout waits or was given up.
    //
    // The settlement row decides whether a payout is still open: the inbox learns of a reversal or a manual
    // settlement at the machine's next try, and never once it has given up. The join is a LEFT JOIN because
    // an unreadable event names no settlement, and a given-up reversal has an even sequence, which no
    // settlement row has. Both are for global scope.
    //
    // hr_visible: HR sees a given-up payout only when it can clear it, which is what
    // POST .../reconcile-payout (VacationSettlementEndpoints) accepts. Keep the two alike. The route differs
    // in two ways that cannot matter: it also looks for a PROCESSED inbox row, but payroll writes that in
    // the same transaction as the line; and it names two buckets, but a settlement that is not a termination
    // has lines in no others.
    //
    // The bucket and processing_status conditions repeat idx_settlement_payroll_inbox_open (init.sql), so
    // that finished rows are not read.
    private const string SelectUndeliveredSql =
        """
        WITH undelivered AS (
            SELECT d.message_id AS item_id, d.kind, d.employee_id, d.year, d.month,
                   NULL::text AS entitlement_type, NULL::int AS entitlement_year,
                   d.created_at AS waiting_since, d.attempt_count AS attempts,
                   CASE WHEN d.attempt_count = 0 THEN NULL
                        WHEN d.last_status_code IS NULL THEN 'UNREACHABLE'
                        WHEN d.last_status_code BETWEEN 400 AND 499 THEN 'REFUSED'
                        ELSE 'PAYROLL_FAULT' END AS reason,
                   NULL::text AS missing_pay_code, d.last_error, TRUE AS hr_visible
            FROM payroll_deliveries d
            WHERE d.delivered_at IS NULL
            UNION ALL
            SELECT i.source_event_id, 'PAYOUT', i.employee_id, NULL, NULL,
                   i.entitlement_type, i.entitlement_year,
                   i.created_at, i.attempts,
                   CASE i.processing_status WHEN 'DEAD_LETTER' THEN 'GIVEN_UP' ELSE 'WAITING_PAY_CODE' END,
                   i.missing_pay_code, i.last_error,
                   i.processing_status = 'RETRY_PENDING'
                   OR (s.settlement_state = 'SETTLED' AND s.payout_days > 0 AND s.trigger <> 'TERMINATION'
                       AND NOT EXISTS (
                           SELECT 1 FROM settlement_export_lines l
                           WHERE l.employee_id = s.employee_id AND l.entitlement_type = s.entitlement_type
                             AND l.entitlement_year = s.entitlement_year AND l.sequence = s.sequence))
            FROM settlement_payroll_inbox i
            LEFT JOIN vacation_settlements s
                   ON s.employee_id = i.employee_id AND s.entitlement_type = i.entitlement_type
                  AND s.entitlement_year = i.entitlement_year AND s.sequence = i.sequence
            WHERE i.bucket = '_EVENT'
              AND i.processing_status IN ('DEAD_LETTER', 'RETRY_PENDING')
              AND (i.processing_status = 'DEAD_LETTER' OR i.missing_pay_code IS NOT NULL)
              AND s.settlement_state IS DISTINCT FROM 'REVERSED'
              AND s.payout_reconciled_at IS NULL
        )
        SELECT x.kind, x.employee_id, u.display_name, u.primary_org_id, x.year, x.month,
               x.entitlement_type, x.entitlement_year, x.waiting_since, x.attempts, x.reason,
               x.missing_pay_code, CASE WHEN @allOrgs THEN x.last_error END AS error_detail
        FROM undelivered x
        LEFT JOIN users u ON u.user_id = x.employee_id
        WHERE @allOrgs OR (u.primary_org_id = ANY(@orgIds) AND x.hr_visible)
        ORDER BY x.waiting_since, x.employee_id, x.item_id
        """;

    /// <summary>
    /// The open items, oldest first. <paramref name="accessibleOrgIds"/> is matched against the person's
    /// current organisation, leavers included; null means global scope: everyone, with payroll's raw error.
    /// </summary>
    public async Task<IReadOnlyList<HrPayrollUndeliveredRow>> GetUndeliveredAsync(
        IReadOnlyCollection<string>? accessibleOrgIds, CancellationToken ct = default)
    {
        await using var conn = connectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(SelectUndeliveredSql, conn);
        cmd.Parameters.Add(new NpgsqlParameter("allOrgs", NpgsqlDbType.Boolean) { Value = accessibleOrgIds is null });
        cmd.Parameters.Add(new NpgsqlParameter("orgIds", NpgsqlDbType.Array | NpgsqlDbType.Text)
        {
            Value = accessibleOrgIds?.ToArray() ?? Array.Empty<string>(),
        });

        var rows = new List<HrPayrollUndeliveredRow>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            rows.Add(new HrPayrollUndeliveredRow(
                Kind: reader.GetString(0),
                EmployeeId: Text(1),
                DisplayName: Text(2),
                OrgId: Text(3),
                Year: Number(4),
                Month: Number(5),
                EntitlementType: Text(6),
                EntitlementYear: Number(7),
                WaitingSince: reader.GetFieldValue<DateTimeOffset>(8),
                Attempts: reader.GetInt32(9),
                Reason: Text(10),
                MissingPayCode: Text(11),
                ErrorDetail: Text(12)));
        }
        return rows;

        string? Text(int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
        int? Number(int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetInt32(ordinal);
    }
}
