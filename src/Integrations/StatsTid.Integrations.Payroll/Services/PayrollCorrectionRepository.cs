using Npgsql;
using StatsTid.Infrastructure;

namespace StatsTid.Integrations.Payroll.Services;

/// <summary>
/// The stored answers of corrections (<c>payroll_corrections</c>), one per idempotency token, so a repeated request gets
/// the first one's answer (ADR-034, amendment 2026-12-23; QUAL-305). The row is written in the correction's own
/// transaction: a correction that was rolled back leaves its token free.
/// </summary>
public sealed class PayrollCorrectionRepository(DbConnectionFactory connectionFactory)
{
    private const string FindSql =
        """
        SELECT correction_id, idempotency_token, employee_id, year, month, answer, created_at
        FROM payroll_corrections
        WHERE idempotency_token = @token
        """;

    /// <summary>The correction stored under the token, or null. Reads on its own connection, so only what has committed.</summary>
    public async Task<StoredCorrection?> FindAsync(Guid token, CancellationToken ct)
    {
        await using var conn = connectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(FindSql, conn);
        return await ReadAsync(cmd, token, ct);
    }

    /// <summary>As <see cref="FindAsync(Guid, CancellationToken)"/>, in the caller's transaction.</summary>
    public async Task<StoredCorrection?> FindAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid token, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(FindSql, conn, tx);
        return await ReadAsync(cmd, token, ct);
    }

    /// <summary>
    /// Stores the answer in the caller's transaction. False when the token is taken: the insert waits for another
    /// transaction holding the same token, so false means that one has committed.
    /// </summary>
    public async Task<bool> TryInsertAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, StoredCorrection row, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO payroll_corrections (
                correction_id, idempotency_token, employee_id, year, month, answer, created_at)
            VALUES (@correctionId, @token, @employeeId, @year, @month, @answer, @createdAt)
            ON CONFLICT DO NOTHING
            """, conn, tx);
        cmd.Parameters.AddWithValue("correctionId", row.CorrectionId);
        cmd.Parameters.AddWithValue("token", row.IdempotencyToken);
        cmd.Parameters.AddWithValue("employeeId", row.EmployeeId);
        cmd.Parameters.AddWithValue("year", row.Year);
        cmd.Parameters.AddWithValue("month", row.Month);
        cmd.Parameters.AddWithValue("answer", row.Answer);
        cmd.Parameters.AddWithValue("createdAt", row.CreatedAt);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    private static async Task<StoredCorrection?> ReadAsync(NpgsqlCommand cmd, Guid token, CancellationToken ct)
    {
        cmd.Parameters.AddWithValue("token", token);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct)
            ? new StoredCorrection(
                reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetInt32(3), reader.GetInt32(4),
                reader.GetString(5), reader.GetFieldValue<DateTimeOffset>(6))
            : null;
    }
}

/// <summary>
/// One correction's answer. <see cref="Answer"/> is the <see cref="RetroactiveCorrectionResult"/> as JSON, without where
/// the month's messages stand, which changes after the correction.
/// </summary>
public sealed record StoredCorrection(
    Guid CorrectionId, Guid IdempotencyToken, string EmployeeId, int Year, int Month, string Answer, DateTimeOffset CreatedAt)
{
    /// <summary>True when the token was used for this employee and month; otherwise the request is refused.</summary>
    public bool IsFor(string employeeId, int year, int month) =>
        string.Equals(EmployeeId, employeeId, StringComparison.Ordinal) && Year == year && Month == month;
}

/// <summary>The token was already used to correct another employee or month. The message names nobody.</summary>
public sealed class CorrectionTokenUsedException() : Exception(ErrorSentence)
{
    public const string KindValue = "payroll-correction-token-used";

    public const string ErrorSentence =
        "This idempotency token has already been used for another correction. Nothing was corrected. Send the correction with a new token.";
}
