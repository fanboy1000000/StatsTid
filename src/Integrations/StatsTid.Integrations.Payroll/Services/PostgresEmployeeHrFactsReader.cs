using Npgsql;
using StatsTid.Infrastructure;

namespace StatsTid.Integrations.Payroll.Services;

/// <summary>
/// The production <see cref="IEmployeeHrFactsReader"/>: a read-only cross-context read of <c>employee_hr_facts</c>, a
/// table the Backend owns and writes (<c>EmployeeHrFactsRepository</c>, with its audit rows). Payroll only reads it and
/// never writes it, the <see cref="PostgresOrganisationHistoryReader"/> precedent. One literal statement: every ACTIVE
/// row of the person, no date filter (the window is applied by the pure functions that read the rows), no lock.
/// </summary>
public sealed class PostgresEmployeeHrFactsReader : IEmployeeHrFactsReader
{
    private const string MembershipRowsSql =
        """
        SELECT effective_from, effective_to, on_flex_scheme
        FROM employee_hr_facts
        WHERE employee_id = @employeeId
          AND status = 'ACTIVE'
        ORDER BY effective_from
        """;

    private readonly DbConnectionFactory _connectionFactory;

    public PostgresEmployeeHrFactsReader(DbConnectionFactory connectionFactory)
    {
        ArgumentNullException.ThrowIfNull(connectionFactory);
        _connectionFactory = connectionFactory;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<HrFactsMembershipRow>> GetMembershipRowsAsync(
        string employeeId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(employeeId);

        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(MembershipRowsSql, conn);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        var rows = new List<HrFactsMembershipRow>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            rows.Add(new HrFactsMembershipRow(
                reader.GetFieldValue<DateOnly>(0),
                reader.IsDBNull(1) ? null : reader.GetFieldValue<DateOnly>(1),
                reader.IsDBNull(2) ? null : reader.GetBoolean(2)));
        }
        return rows;
    }
}
