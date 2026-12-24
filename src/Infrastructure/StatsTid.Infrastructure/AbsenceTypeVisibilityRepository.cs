using Npgsql;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Infrastructure;

public sealed class AbsenceTypeVisibilityRepository
{
    private readonly DbConnectionFactory _connectionFactory;

    public AbsenceTypeVisibilityRepository(DbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<IReadOnlyList<AbsenceTypeVisibility>> GetByOrgAsync(string orgId, CancellationToken ct = default)
    {
        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT * FROM absence_type_visibility WHERE org_id = @orgId", conn);
        cmd.Parameters.AddWithValue("orgId", orgId);

        var results = new List<AbsenceTypeVisibility>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            results.Add(new AbsenceTypeVisibility
            {
                Id = reader.GetGuid(reader.GetOrdinal("id")),
                OrgId = reader.GetString(reader.GetOrdinal("org_id")),
                AbsenceType = reader.GetString(reader.GetOrdinal("absence_type")),
                IsHidden = reader.GetBoolean(reader.GetOrdinal("is_hidden")),
                SetBy = reader.GetString(reader.GetOrdinal("set_by"))
            });
        }
        return results;
    }

    /// <summary>
    /// Stores the choice in the caller's transaction and says whether it changed anything; the caller
    /// writes the event and its audit row only when it did. The statement itself decides: a stored row
    /// is compared under its row lock, so of two equal writes at once only one answers true. A type
    /// without a row is visible, so showing it stores nothing.
    /// </summary>
    public async Task<bool> SetVisibilityAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        string orgId, string absenceType, bool isHidden, string actorId, CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO absence_type_visibility AS stored (org_id, absence_type, is_hidden, set_by, set_at)
            SELECT @orgId, @absenceType, @isHidden, @setBy, NOW()
            WHERE @isHidden OR EXISTS (
                SELECT 1 FROM absence_type_visibility
                WHERE org_id = @orgId AND absence_type = @absenceType)
            ON CONFLICT (org_id, absence_type)
            DO UPDATE SET is_hidden = EXCLUDED.is_hidden, set_by = EXCLUDED.set_by, set_at = EXCLUDED.set_at
            WHERE stored.is_hidden <> EXCLUDED.is_hidden
            """, conn, tx);
        cmd.Parameters.AddWithValue("orgId", orgId);
        cmd.Parameters.AddWithValue("absenceType", absenceType);
        cmd.Parameters.AddWithValue("isHidden", isHidden);
        cmd.Parameters.AddWithValue("setBy", actorId);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }
}
