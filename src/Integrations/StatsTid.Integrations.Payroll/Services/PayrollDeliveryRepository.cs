using System.Text.Json;
using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Integrations.Payroll.Services;

/// <summary>
/// The one way a message to payroll is written (<c>payroll_deliveries</c>), and the read of where a month's messages
/// stand (ADR-034, amendment 2026-12-23; QUAL-306). The message is saved in the transaction that records the month, so
/// the month and its message exist together or not at all.
/// </summary>
public sealed class PayrollDeliveryRepository(
    DbConnectionFactory connectionFactory, IConfiguration configuration, TimeProvider clock)
{
    // Settlement pay codes are placeholders, unverified against SLS (ADR-033): never sent, whatever the configuration.
    private const string SettlementSentinelWageTypePrefix = "SLS_TBD_";
    private const string SettlementPayoutTimeType = "VACATION_SETTLEMENT_PAYOUT";

    // Gate for settlement lines with a real pay code. Fail-closed: anything but exactly "true" means disabled.
    private const string SettlementLineDeliveryEnabledKey = "Settlement:LineDeliveryEnabled";

    /// <summary>
    /// Throws if any line is a settlement line that may not be sent. It judges the line's own data, not a flag a caller
    /// could leave out, and throws rather than dropping the line, which would hide a wrong delivery attempt.
    /// <para>The pay code's prefix is the check a caller cannot leave out; the pay type can be null. When settlement
    /// lines get real pay codes, they need a line kind that cannot be left out before they are sent.</para>
    /// </summary>
    public void RefuseSettlementLines(IEnumerable<(string? WageType, string? SourceTimeType)> lines)
    {
        foreach (var (wageType, sourceTimeType) in lines)
        {
            if (wageType is not null && wageType.StartsWith(SettlementSentinelWageTypePrefix, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Settlement export line delivery is disabled (ADR-033 slice 1b): placeholder sentinel " +
                    $"lønart wage_type='{wageType}' can never enter the outbox.");
            }

            if (string.Equals(sourceTimeType, SettlementPayoutTimeType, StringComparison.Ordinal)
                && !string.Equals(configuration[SettlementLineDeliveryEnabledKey], "true", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Settlement export line delivery is disabled (ADR-033 slice 1b); line " +
                    $"wage_type='{wageType}' cannot enter the outbox. Set '{SettlementLineDeliveryEnabledKey}'=true to enable.");
            }
        }
    }

    /// <summary>
    /// Queues the message inside the caller's transaction, due at once. The caller holds the employee's ledger lock
    /// (<see cref="PayrollExportRecordRepository.AcquireFlexLedgerLocksAsync"/>), so <c>delivery_seq</c> follows the
    /// order in which the employee's messages commit. A message without lines is a programming error.
    /// </summary>
    public async Task EnqueueAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, PayrollMessage message, CancellationToken ct)
    {
        RefuseSettlementLines(message.Lines);
        if (message.Lines.Count == 0)
            throw new ArgumentException("A message to payroll must have at least one line.", nameof(message));

        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO payroll_deliveries (message_id, kind, employee_id, year, month, body, created_at, next_attempt_at)
            VALUES (@messageId, @kind, @employeeId, @year, @month, @body, @now, @now)
            """, conn, tx);
        cmd.Parameters.AddWithValue("messageId", message.MessageId);
        cmd.Parameters.AddWithValue("kind", message.Kind);
        cmd.Parameters.AddWithValue("employeeId", message.EmployeeId);
        cmd.Parameters.AddWithValue("year", message.Year);
        cmd.Parameters.AddWithValue("month", message.Month);
        cmd.Parameters.AddWithValue("body", message.Body);
        cmd.Parameters.AddWithValue("now", clock.GetUtcNow());
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// Where all the month's messages stand: <c>PENDING</c> while any is undelivered, <c>DELIVERED</c> when all are,
    /// <c>NOTHING_TO_SEND</c> when there is none. Reads on its own connection: call it after the commit.
    /// </summary>
    public async Task<string> ReadMonthDeliveryAsync(string employeeId, int year, int month, CancellationToken ct)
    {
        await using var conn = connectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            """
            SELECT CASE
                WHEN COUNT(*) = 0 THEN 'NOTHING_TO_SEND'
                WHEN COUNT(delivered_at) = COUNT(*) THEN 'DELIVERED'
                ELSE 'PENDING' END
            FROM payroll_deliveries
            WHERE employee_id = @employeeId AND year = @year AND month = @month
            """, conn);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        cmd.Parameters.AddWithValue("year", year);
        cmd.Parameters.AddWithValue("month", month);
        return (string)(await cmd.ExecuteScalarAsync(ct))!;
    }
}

/// <summary>
/// One message to payroll. <see cref="Body"/> is the exact text that is stored and sent. Built only by the two
/// factories, so the lines the settlement refusal reads are always the lines in the text.
/// </summary>
public sealed record PayrollMessage
{
    private static readonly JsonSerializerOptions BodyJsonOptions = new(JsonSerializerDefaults.Web);

    private PayrollMessage(
        Guid messageId, string kind, string employeeId, int year, int month, string body,
        IReadOnlyList<(string? WageType, string? SourceTimeType)> lines)
    {
        MessageId = messageId;
        Kind = kind;
        EmployeeId = employeeId;
        Year = year;
        Month = month;
        Body = body;
        Lines = lines;
    }

    public Guid MessageId { get; }
    public string Kind { get; }
    public string EmployeeId { get; }
    public int Year { get; }
    public int Month { get; }
    public string Body { get; }
    internal IReadOnlyList<(string? WageType, string? SourceTimeType)> Lines { get; }

    /// <summary>A month's export. The message id is the export id.</summary>
    public static PayrollMessage ForExport(
        Guid exportId, string employeeId, int year, int month,
        IReadOnlyList<PayrollExportLine> lines, DateTimeOffset exportedAt)
    {
        const string kind = "EXPORT";
        var body = JsonSerializer.Serialize(
            new { messageId = exportId, kind, exportId, lines, exportedAt = exportedAt.UtcDateTime }, BodyJsonOptions);
        return new(exportId, kind, employeeId, year, month, body,
            lines.Select(l => ((string?)l.WageType, l.SourceTimeType)).ToList());
    }

    /// <summary>
    /// A correction of an exported month. The message id is the correction's own; <paramref name="exportId"/> names the
    /// month's export record and <paramref name="manifestId"/> the calculation behind the correction.
    /// </summary>
    public static PayrollMessage ForCorrection(
        Guid correctionId, Guid exportId, Guid manifestId, string employeeId, int year, int month,
        IReadOnlyList<CorrectionExportLine> lines, DateTimeOffset correctedAt)
    {
        const string kind = "CORRECTION";
        var body = JsonSerializer.Serialize(
            new { messageId = correctionId, kind, exportId, manifestId, lines, correctedAt = correctedAt.UtcDateTime },
            BodyJsonOptions);
        return new(correctionId, kind, employeeId, year, month, body,
            lines.Select(l => ((string?)l.WageType, l.SourceTimeType)).ToList());
    }
}
