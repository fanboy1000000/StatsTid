using System.Text.Json;
using Npgsql;

namespace StatsTid.Infrastructure;

/// <summary>
/// TASK-15706. Data access for <c>vacation_debt_decisions</c>: HR's decision about vacation days a person
/// owes from a finished vacation year, one row per person and year.
///
/// <para>
/// <b>Transaction (ADR-018 D3).</b> Every method runs on the caller's connection and transaction; the caller
/// commits. <see cref="InsertAsync"/> and <see cref="UpdateAsync"/> write the
/// <c>vacation_debt_decision_audit</c> row themselves, so a decision cannot be stored without it. Its JSON
/// holds the whole row, the reason included.
/// </para>
/// </summary>
public sealed class VacationDebtDecisionRepository
{
    private const string Columns =
        "employee_id, entitlement_year, cause, outcome, reason, earned, brought_in, taken, " +
        "version, decided_by, decided_at";

    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    /// <summary>The decision for one person and vacation year, or null when there is none.</summary>
    public async Task<VacationDebtDecisionRow?> GetAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        string employeeId, int entitlementYear, CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            $"SELECT {Columns} FROM vacation_debt_decisions " +
            "WHERE employee_id = @employeeId AND entitlement_year = @entitlementYear", conn, tx);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        cmd.Parameters.AddWithValue("entitlementYear", entitlementYear);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? ReadRow(reader) : null;
    }

    /// <summary>Every decision, all years, for the given people.</summary>
    public async Task<IReadOnlyList<VacationDebtDecisionRow>> GetForEmployeesAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        IReadOnlyCollection<string> employeeIds, CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            $"SELECT {Columns} FROM vacation_debt_decisions WHERE employee_id = ANY(@employeeIds)", conn, tx);
        cmd.Parameters.AddWithValue("employeeIds", employeeIds.ToArray());
        var rows = new List<VacationDebtDecisionRow>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            rows.Add(ReadRow(reader));
        return rows;
    }

    /// <summary>
    /// The first decision for a person and year, at version 1 (<paramref name="row"/>'s own version is not
    /// used). A second one fails on the primary key: the caller checks first, under the person's lock.
    /// </summary>
    public async Task<VacationDebtDecisionRow> InsertAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        VacationDebtDecisionRow row, string actorRole, CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            "INSERT INTO vacation_debt_decisions (employee_id, entitlement_year, cause, outcome, reason, " +
            "earned, brought_in, taken, decided_by, decided_at) " +
            "VALUES (@employeeId, @entitlementYear, @cause, @outcome, @reason, " +
            "@earned, @broughtIn, @taken, @decidedBy, @decidedAt) " +
            $"RETURNING {Columns}", conn, tx);
        AddValues(cmd, row);

        VacationDebtDecisionRow inserted;
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            if (!await reader.ReadAsync(ct))
                throw new InvalidOperationException("The insert into vacation_debt_decisions returned no row.");
            inserted = ReadRow(reader);
        }

        await AppendAuditAsync(conn, tx, "CREATED", previous: null, inserted, actorRole, ct);
        return inserted;
    }

    /// <summary>
    /// Replaces the decision <paramref name="previous"/> (read in this transaction) with
    /// <paramref name="next"/> and raises the version by one. Returns null, and writes nothing, when the
    /// stored row is no longer at <paramref name="previous"/>'s version.
    /// </summary>
    public async Task<VacationDebtDecisionRow?> UpdateAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        VacationDebtDecisionRow previous, VacationDebtDecisionRow next, string actorRole,
        CancellationToken ct = default)
    {
        if (previous.EmployeeId != next.EmployeeId || previous.EntitlementYear != next.EntitlementYear)
            throw new ArgumentException("A decision cannot move to another person or vacation year.", nameof(next));

        await using var cmd = new NpgsqlCommand(
            "UPDATE vacation_debt_decisions SET cause = @cause, outcome = @outcome, reason = @reason, " +
            "earned = @earned, brought_in = @broughtIn, taken = @taken, " +
            "decided_by = @decidedBy, decided_at = @decidedAt, version = version + 1 " +
            "WHERE employee_id = @employeeId AND entitlement_year = @entitlementYear " +
            "AND version = @expectedVersion " +
            $"RETURNING {Columns}", conn, tx);
        AddValues(cmd, next);
        cmd.Parameters.AddWithValue("expectedVersion", previous.Version);

        VacationDebtDecisionRow updated;
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            if (!await reader.ReadAsync(ct))
                return null;
            updated = ReadRow(reader);
        }

        await AppendAuditAsync(conn, tx, "UPDATED", previous, updated, actorRole, ct);
        return updated;
    }

    private static void AddValues(NpgsqlCommand cmd, VacationDebtDecisionRow row)
    {
        cmd.Parameters.AddWithValue("employeeId", row.EmployeeId);
        cmd.Parameters.AddWithValue("entitlementYear", row.EntitlementYear);
        cmd.Parameters.AddWithValue("cause", row.Cause);
        cmd.Parameters.AddWithValue("outcome", row.Outcome);
        cmd.Parameters.AddWithValue("reason", row.Reason);
        cmd.Parameters.AddWithValue("earned", row.Earned);
        cmd.Parameters.AddWithValue("broughtIn", row.BroughtIn);
        cmd.Parameters.AddWithValue("taken", row.Taken);
        cmd.Parameters.AddWithValue("decidedBy", row.DecidedBy);
        cmd.Parameters.AddWithValue("decidedAt", row.DecidedAt);
    }

    private static async Task AppendAuditAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string action,
        VacationDebtDecisionRow? previous, VacationDebtDecisionRow current, string actorRole,
        CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            "INSERT INTO vacation_debt_decision_audit (employee_id, entitlement_year, action, " +
            "previous_data, new_data, version_before, version_after, actor_id, actor_role) " +
            "VALUES (@employeeId, @entitlementYear, @action, @previousData::jsonb, @newData::jsonb, " +
            "@versionBefore, @versionAfter, @actorId, @actorRole)", conn, tx);
        cmd.Parameters.AddWithValue("employeeId", current.EmployeeId);
        cmd.Parameters.AddWithValue("entitlementYear", current.EntitlementYear);
        cmd.Parameters.AddWithValue("action", action);
        cmd.Parameters.AddWithValue("previousData",
            previous is null ? DBNull.Value : JsonSerializer.Serialize(previous, AuditJson));
        cmd.Parameters.AddWithValue("newData", JsonSerializer.Serialize(current, AuditJson));
        cmd.Parameters.AddWithValue("versionBefore", (object?)previous?.Version ?? DBNull.Value);
        cmd.Parameters.AddWithValue("versionAfter", current.Version);
        cmd.Parameters.AddWithValue("actorId", current.DecidedBy);
        cmd.Parameters.AddWithValue("actorRole", actorRole);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static VacationDebtDecisionRow ReadRow(NpgsqlDataReader reader) => new()
    {
        EmployeeId = reader.GetString(0),
        EntitlementYear = reader.GetInt32(1),
        Cause = reader.GetString(2),
        Outcome = reader.GetString(3),
        Reason = reader.GetString(4),
        Earned = reader.GetDecimal(5),
        BroughtIn = reader.GetDecimal(6),
        Taken = reader.GetDecimal(7),
        Version = reader.GetInt64(8),
        DecidedBy = reader.GetString(9),
        DecidedAt = reader.GetFieldValue<DateTimeOffset>(10),
    };
}

/// <summary>One row of <c>vacation_debt_decisions</c>. Init-only (PAT-001).</summary>
public sealed record VacationDebtDecisionRow
{
    public required string EmployeeId { get; init; }
    public required int EntitlementYear { get; init; }

    /// <summary><c>AGREED_ADVANCE</c> or <c>ERROR_OR_CORRECTION</c>.</summary>
    public required string Cause { get; init; }

    /// <summary><c>CLAIMED</c>, <c>GIVEN_UP</c> or <c>WITHDRAWN</c>.</summary>
    public required string Outcome { get; init; }

    /// <summary>HR's free text. Never in an event, the audit page or a log.</summary>
    public required string Reason { get; init; }

    /// <summary>With <see cref="BroughtIn"/> and <see cref="Taken"/>: the numbers the decision was made on, unrounded.</summary>
    public required decimal Earned { get; init; }
    public required decimal BroughtIn { get; init; }
    public required decimal Taken { get; init; }

    public long Version { get; init; } = 1;
    public required string DecidedBy { get; init; }

    /// <summary>From the application's clock, offset zero (the column is TIMESTAMPTZ).</summary>
    public required DateTimeOffset DecidedAt { get; init; }
}
