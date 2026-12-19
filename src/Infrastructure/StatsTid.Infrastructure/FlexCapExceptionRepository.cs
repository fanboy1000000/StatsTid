using Npgsql;

namespace StatsTid.Infrastructure;

/// <summary>
/// A manager's flex-cap exceptions (ADR-043 D6, HRP-029) in <c>flex_cap_exceptions</c>: for one person and one calendar
/// month, the month-end cap test removes nothing. A row is <c>ACTIVE</c> or <c>REVOKED</c>; at most one ACTIVE row per
/// person and month (the partial unique index). A revoke never deletes: the row stays REVOKED with who revoked it, by
/// which authority and when, so the table is its own history. The read opens its own connection; every lock and write
/// runs on the caller's connection and transaction, so the route commits the row, the <c>FlexCapExceptionChanged</c>
/// outbox event, the audit-projection row and the worklist rows together (ADR-018 D3, ADR-026 D2). Every SQL statement
/// is a literal constant.
/// </summary>
public sealed class FlexCapExceptionRepository
{
    public const string Active = "ACTIVE";
    public const string Revoked = "REVOKED";

    /// <summary>Recorded when the combined predicate did not hold under the locks, so the org-scope arm (LocalHR or above over the person) was the authority.</summary>
    public const string ViaHrScope = "HR_SCOPE";
    /// <summary>Recorded when the combined predicate held under the locks (the designated approver, a stand-in or a unit leader), including when the org-scope arm also admits the actor.</summary>
    public const string ViaManagerPath = "MANAGER_PATH";

    private readonly DbConnectionFactory _connectionFactory;

    public FlexCapExceptionRepository(DbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    /// <summary>
    /// The person's exceptions, ACTIVE and REVOKED, ordered by month and then by when they were decided; only
    /// (<paramref name="year"/>, <paramref name="month"/>)'s when both are given.
    /// </summary>
    public async Task<IReadOnlyList<FlexCapExceptionRow>> GetForEmployeeAsync(
        string employeeId, int? year, int? month, CancellationToken ct = default)
    {
        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            """
            SELECT * FROM flex_cap_exceptions
            WHERE employee_id = @employeeId
              AND (@year::int IS NULL OR (year = @year::int AND month = @month::int))
            ORDER BY year, month, decided_at, exception_id
            """, conn);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        cmd.Parameters.Add(new NpgsqlParameter("year", NpgsqlTypes.NpgsqlDbType.Integer) { Value = (object?)year ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("month", NpgsqlTypes.NpgsqlDbType.Integer) { Value = (object?)month ?? DBNull.Value });
        var rows = new List<FlexCapExceptionRow>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            rows.Add(Read(reader));
        return rows;
    }

    /// <summary>The person's ACTIVE exception for the month, locked <c>FOR UPDATE</c>, or null when none is ACTIVE.</summary>
    public async Task<FlexCapExceptionRow?> LockActiveForMonthAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string employeeId, int year, int month, CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT * FROM flex_cap_exceptions
            WHERE employee_id = @employeeId AND year = @year AND month = @month AND status = 'ACTIVE'
            FOR UPDATE
            """, conn, tx);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        cmd.Parameters.AddWithValue("year", year);
        cmd.Parameters.AddWithValue("month", month);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Read(reader) : null;
    }

    /// <summary>The person's exception <paramref name="exceptionId"/>, ACTIVE or REVOKED, locked <c>FOR UPDATE</c>, or
    /// null when the person has no exception with that id.</summary>
    public async Task<FlexCapExceptionRow?> LockAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string employeeId, Guid exceptionId, CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT * FROM flex_cap_exceptions
            WHERE exception_id = @exceptionId AND employee_id = @employeeId
            FOR UPDATE
            """, conn, tx);
        cmd.Parameters.AddWithValue("exceptionId", exceptionId);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Read(reader) : null;
    }

    /// <summary>Inserts an ACTIVE exception at version 1 and returns it as stored. The caller holds the month's lock
    /// (<see cref="LockActiveForMonthAsync"/> found none).</summary>
    public async Task<FlexCapExceptionRow> InsertAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string employeeId, int year, int month,
        string decidedBy, string decidedVia, CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO flex_cap_exceptions (employee_id, year, month, decided_by, decided_via)
            VALUES (@employeeId, @year, @month, @decidedBy, @decidedVia)
            RETURNING *
            """, conn, tx);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        cmd.Parameters.AddWithValue("year", year);
        cmd.Parameters.AddWithValue("month", month);
        cmd.Parameters.AddWithValue("decidedBy", decidedBy);
        cmd.Parameters.AddWithValue("decidedVia", decidedVia);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        await reader.ReadAsync(ct);
        return Read(reader);
    }

    /// <summary>Sets an ACTIVE exception REVOKED (who, by which authority, now; <c>version</c> + 1) and returns it as
    /// stored. The caller holds the row's lock and has checked that it is ACTIVE.</summary>
    public async Task<FlexCapExceptionRow> RevokeAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid exceptionId, string revokedBy, string revokedVia,
        CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            """
            UPDATE flex_cap_exceptions
            SET status = 'REVOKED', revoked_by = @revokedBy, revoked_via = @revokedVia, revoked_at = now(),
                version = version + 1
            WHERE exception_id = @exceptionId AND status = 'ACTIVE'
            RETURNING *
            """, conn, tx);
        cmd.Parameters.AddWithValue("revokedBy", revokedBy);
        cmd.Parameters.AddWithValue("revokedVia", revokedVia);
        cmd.Parameters.AddWithValue("exceptionId", exceptionId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            throw new InvalidOperationException($"Flex cap exception {exceptionId} was not active under its row lock.");
        return Read(reader);
    }

    private static FlexCapExceptionRow Read(NpgsqlDataReader reader)
    {
        var revokedBy = reader.GetOrdinal("revoked_by");
        var revokedVia = reader.GetOrdinal("revoked_via");
        var revokedAt = reader.GetOrdinal("revoked_at");
        return new FlexCapExceptionRow(
            ExceptionId: reader.GetGuid(reader.GetOrdinal("exception_id")),
            EmployeeId: reader.GetString(reader.GetOrdinal("employee_id")),
            Year: reader.GetInt32(reader.GetOrdinal("year")),
            Month: reader.GetInt32(reader.GetOrdinal("month")),
            Status: reader.GetString(reader.GetOrdinal("status")),
            DecidedBy: reader.GetString(reader.GetOrdinal("decided_by")),
            DecidedVia: reader.GetString(reader.GetOrdinal("decided_via")),
            DecidedAt: reader.GetFieldValue<DateTimeOffset>(reader.GetOrdinal("decided_at")),
            RevokedBy: reader.IsDBNull(revokedBy) ? null : reader.GetString(revokedBy),
            RevokedVia: reader.IsDBNull(revokedVia) ? null : reader.GetString(revokedVia),
            RevokedAt: reader.IsDBNull(revokedAt) ? null : reader.GetFieldValue<DateTimeOffset>(revokedAt),
            Version: reader.GetInt64(reader.GetOrdinal("version")));
    }
}

/// <summary>A stored <c>flex_cap_exceptions</c> row: one person and one month (<see cref="Month"/> 1 to 12).
/// <see cref="Status"/> is ACTIVE or REVOKED; the three revoke members are set exactly when it is REVOKED.
/// <see cref="DecidedVia"/> and <see cref="RevokedVia"/> are HR_SCOPE or MANAGER_PATH.</summary>
public sealed record FlexCapExceptionRow(
    Guid ExceptionId,
    string EmployeeId,
    int Year,
    int Month,
    string Status,
    string DecidedBy,
    string DecidedVia,
    DateTimeOffset DecidedAt,
    string? RevokedBy,
    string? RevokedVia,
    DateTimeOffset? RevokedAt,
    long Version);
