using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Integrations.Payroll.Services;

/// <summary>
/// The production <see cref="ICustomaryDayReader"/>: a read-only cross-context read of <c>customary_days</c>, a table
/// the Backend owns and writes (<c>CustomaryDayRepository</c>, with its audit rows). Payroll only reads it and never
/// writes it, the <see cref="PostgresOrganisationHistoryReader"/> precedent. One literal statement: every ACTIVE row of
/// the organisation, no date filter (validity is the precedence function's, per day), no lock, in the repository's
/// own order (<c>CustomaryDayRepository.GetByOrgAsync</c>), so the input order the precedence function's tie rule
/// reads is fixed.
/// </summary>
public sealed class PostgresCustomaryDayReader : ICustomaryDayReader
{
    private const string ByOrgSql =
        """
        SELECT agreement_code, single_date, recurring_month, recurring_day, kind, part,
               part_from_time, part_hours, paid_mode, valid_from, valid_to
        FROM customary_days
        WHERE org_id = @orgId
          AND status = 'ACTIVE'
        ORDER BY valid_from, recurring_month, recurring_day, single_date, custom_id
        """;

    private readonly DbConnectionFactory _connectionFactory;

    public PostgresCustomaryDayReader(DbConnectionFactory connectionFactory)
    {
        ArgumentNullException.ThrowIfNull(connectionFactory);
        _connectionFactory = connectionFactory;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CustomaryDay>> GetByOrgAsync(string orgId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(orgId);

        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(ByOrgSql, conn);
        cmd.Parameters.AddWithValue("orgId", orgId);
        var rows = new List<CustomaryDay>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            rows.Add(new CustomaryDay(
                AgreementCode: reader.IsDBNull(0) ? null : reader.GetString(0),
                SingleDate: reader.IsDBNull(1) ? null : reader.GetFieldValue<DateOnly>(1),
                RecurringMonth: reader.IsDBNull(2) ? null : reader.GetInt16(2),
                RecurringDay: reader.IsDBNull(3) ? null : reader.GetInt16(3),
                Kind: reader.GetString(4),
                Part: reader.GetString(5),
                PartFromTime: reader.IsDBNull(6) ? null : reader.GetFieldValue<TimeOnly>(6),
                PartHours: reader.IsDBNull(7) ? null : reader.GetDecimal(7),
                PaidMode: reader.IsDBNull(8) ? null : reader.GetString(8),
                ValidFrom: reader.GetFieldValue<DateOnly>(9),
                ValidTo: reader.IsDBNull(10) ? null : reader.GetFieldValue<DateOnly>(10),
                IsVoided: false));
        }
        return rows;
    }
}
