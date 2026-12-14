using Npgsql;
using StatsTid.Infrastructure;

namespace StatsTid.Integrations.Payroll.Services;

/// <summary>
/// The production <see cref="IFlexCapExceptionReader"/>: a read-only cross-context read of <c>flex_cap_exceptions</c>, a
/// table the Backend owns and writes (the exception writer, under the pay-inputs lock; ADR-043 D6, HRP-029). Payroll only
/// reads it and never writes it, the <see cref="PostgresCustomaryDayReader"/> precedent (ADR-016 D10's read-only contract).
/// One literal statement: does an ACTIVE row exist for the person and month (the table's partial unique index
/// <c>idx_flex_cap_exceptions_active</c> allows at most one), no lock.
/// </summary>
public sealed class PostgresFlexCapExceptionReader : IFlexCapExceptionReader
{
    private const string HasActiveSql =
        """
        SELECT EXISTS (
            SELECT 1
            FROM flex_cap_exceptions
            WHERE employee_id = @employeeId
              AND year = @year
              AND month = @month
              AND status = 'ACTIVE')
        """;

    private readonly DbConnectionFactory _connectionFactory;

    public PostgresFlexCapExceptionReader(DbConnectionFactory connectionFactory)
    {
        ArgumentNullException.ThrowIfNull(connectionFactory);
        _connectionFactory = connectionFactory;
    }

    /// <inheritdoc />
    public async Task<bool> HasActiveAsync(string employeeId, int year, int month, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(employeeId);

        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(HasActiveSql, conn);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        cmd.Parameters.AddWithValue("year", year);
        cmd.Parameters.AddWithValue("month", month);
        return await cmd.ExecuteScalarAsync(ct) is true;
    }
}
