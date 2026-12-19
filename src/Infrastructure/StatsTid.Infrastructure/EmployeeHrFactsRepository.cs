using System.Text.Json;
using Npgsql;
using NpgsqlTypes;

namespace StatsTid.Infrastructure;

/// <summary>
/// The two facts HR records about a person (ADR-043 D4): the overtime regime and whether the person
/// is on the flex scheme, in the dated table <c>employee_hr_facts</c> and its
/// <c>employee_hr_facts_audit</c>. Rows are end-exclusive (ADR-018 D8); at most one ACTIVE row per
/// person is open (<c>effective_to</c> null), and it may start after today (a scheduled change). A
/// cancelled row not yet started stays in the table as <c>VOIDED</c> with its dates, and every read
/// here skips it (init.sql; R-D18). The reads open their own connection; every lock and write runs
/// on the caller's connection and transaction, so the endpoint commits the row, its audit row, the
/// <c>EmployeeHrFactsChanged</c> outbox event, the audit-projection row and the worklist rows together
/// (ADR-018 D3, ADR-026 D2). Nothing here deletes a row. Every SQL statement is a literal constant.
/// </summary>
public sealed class EmployeeHrFactsRepository
{
    // The audit row's previous_data and new_data: the row serialized camelCase.
    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    private readonly DbConnectionFactory _connectionFactory;

    public EmployeeHrFactsRepository(DbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    /// <summary>
    /// The ACTIVE row covering <paramref name="day"/> (<c>effective_from &lt;= day</c> and
    /// <c>effective_to</c> null or after it; end-exclusive), or null when none does. One deterministic
    /// row: the latest start wins, the discipline of <see cref="UserAgreementCodeRepository.GetByUserIdAtAsync"/>,
    /// since non-overlap of dated rows is a writer-side invariant only.
    /// </summary>
    public async Task<EmployeeHrFactsRow?> GetCoveringAsync(string employeeId, DateOnly day, CancellationToken ct = default)
    {
        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            """
            SELECT * FROM employee_hr_facts
            WHERE employee_id = @employeeId
              AND status = 'ACTIVE'
              AND effective_from <= @day
              AND (effective_to IS NULL OR effective_to > @day)
            ORDER BY effective_from DESC
            LIMIT 1
            """, conn);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        AddTyped(cmd, "day", NpgsqlDbType.Date, day);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Read(reader) : null;
    }

    /// <summary>
    /// The person's ACTIVE rows in force on any day of <c>[from, to]</c> (<c>effective_from &lt;= to</c> and
    /// <c>effective_to</c> null or after <c>from</c>; end-exclusive), ordered by start, in one statement, so a caller
    /// resolving each day of the range reads one committed state (S150 R-5a-142). A caller picks a day's row with
    /// <see cref="GetCoveringAsync"/>'s rule: the row with <c>effective_from &lt;= day &lt; effective_to</c>, the latest
    /// start winning.
    /// </summary>
    public async Task<IReadOnlyList<EmployeeHrFactsRow>> GetOverlappingAsync(
        string employeeId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            """
            SELECT * FROM employee_hr_facts
            WHERE employee_id = @employeeId
              AND status = 'ACTIVE'
              AND effective_from <= @to
              AND (effective_to IS NULL OR effective_to > @from)
            ORDER BY effective_from
            """, conn);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        AddTyped(cmd, "from", NpgsqlDbType.Date, from);
        AddTyped(cmd, "to", NpgsqlDbType.Date, to);
        var rows = new List<EmployeeHrFactsRow>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            rows.Add(Read(reader));
        return rows;
    }

    /// <summary>The person's open ACTIVE row (it may start after today), or null when none is open.</summary>
    public async Task<EmployeeHrFactsRow?> GetLiveAsync(string employeeId, CancellationToken ct = default)
    {
        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT * FROM employee_hr_facts WHERE employee_id = @employeeId AND status = 'ACTIVE' AND effective_to IS NULL",
            conn);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Read(reader) : null;
    }

    /// <summary>
    /// Locks every ACTIVE row of the person <c>FOR UPDATE</c> and returns them, the person's timeline,
    /// ordered by start. The writer takes it after the pay-inputs lock and the person's <c>users</c> row,
    /// and reads it again after its write, on the same transaction, so the worklist hand-off compares the
    /// timeline before the write with the one after it (R2). A voided row is never written again, so it
    /// is neither locked nor returned.
    /// </summary>
    public async Task<IReadOnlyList<EmployeeHrFactsRow>> LockTimelineAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string employeeId, CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT * FROM employee_hr_facts
            WHERE employee_id = @employeeId AND status = 'ACTIVE'
            ORDER BY effective_from
            FOR UPDATE
            """, conn, tx);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        var rows = new List<EmployeeHrFactsRow>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            rows.Add(Read(reader));
        return rows;
    }

    /// <summary>
    /// The highest version any row of the person has carried, voided rows included, or 0 when the
    /// person has no row. A create takes the next one, so the concurrency token never repeats: after the
    /// only row is voided, a client still holding its version cannot match a newly created row (ADR-019).
    /// The one read here that does not skip a voided row, on purpose: it reads the token's history, not
    /// what is in force. The caller holds the person's <c>users</c> row.
    /// </summary>
    public async Task<long> ReadHighestVersionAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string employeeId, CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT COALESCE(MAX(version), 0) FROM employee_hr_facts WHERE employee_id = @employeeId", conn, tx);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));
    }

    /// <summary>Inserts an open ACTIVE row at <paramref name="version"/> and returns it as stored.</summary>
    public async Task<EmployeeHrFactsRow> InsertAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string employeeId, string? overtimeRegime, bool? onFlexScheme,
        DateOnly effectiveFrom, long version, CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO employee_hr_facts (employee_id, overtime_regime, on_flex_scheme, effective_from, version)
            VALUES (@employeeId, @overtimeRegime, @onFlexScheme, @effectiveFrom, @version)
            RETURNING *
            """, conn, tx);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        AddTyped(cmd, "overtimeRegime", NpgsqlDbType.Text, overtimeRegime);
        AddTyped(cmd, "onFlexScheme", NpgsqlDbType.Boolean, onFlexScheme);
        AddTyped(cmd, "effectiveFrom", NpgsqlDbType.Date, effectiveFrom);
        cmd.Parameters.AddWithValue("version", version);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        await reader.ReadAsync(ct);
        return Read(reader);
    }

    /// <summary>Sets the two values of an ACTIVE row (<c>version</c> + 1) and returns it as stored. The
    /// caller holds the row's lock.</summary>
    public async Task<EmployeeHrFactsRow> UpdateInPlaceAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid factsId, string? overtimeRegime, bool? onFlexScheme,
        CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            """
            UPDATE employee_hr_facts
            SET overtime_regime = @overtimeRegime, on_flex_scheme = @onFlexScheme,
                version = version + 1, updated_at = now()
            WHERE facts_id = @factsId AND status = 'ACTIVE'
            RETURNING *
            """, conn, tx);
        AddTyped(cmd, "overtimeRegime", NpgsqlDbType.Text, overtimeRegime);
        AddTyped(cmd, "onFlexScheme", NpgsqlDbType.Boolean, onFlexScheme);
        cmd.Parameters.AddWithValue("factsId", factsId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            throw new InvalidOperationException($"HR facts row {factsId} was not found under its row lock.");
        return Read(reader);
    }

    /// <summary>Ends an ACTIVE row on <paramref name="effectiveTo"/> (end-exclusive). Its version is
    /// unchanged: the successor carries the next version. The caller holds the row's lock.</summary>
    public async Task CloseAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid factsId, DateOnly effectiveTo, CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            """
            UPDATE employee_hr_facts SET effective_to = @effectiveTo, updated_at = now()
            WHERE facts_id = @factsId AND status = 'ACTIVE'
            """, conn, tx);
        AddTyped(cmd, "effectiveTo", NpgsqlDbType.Date, effectiveTo);
        cmd.Parameters.AddWithValue("factsId", factsId);
        if (await cmd.ExecuteNonQueryAsync(ct) != 1)
            throw new InvalidOperationException($"HR facts row {factsId} was not found under its row lock.");
    }

    /// <summary>
    /// Voids an ACTIVE row (<c>status</c> VOIDED, <c>version</c> + 1) and returns it as stored: it keeps
    /// its values and dates, and leaves both unique indexes, so its predecessor can be reopened, or a
    /// replacement inserted on its date, in the same transaction (init.sql). The caller holds the row's
    /// lock and has checked that it has not started.
    /// </summary>
    public async Task<EmployeeHrFactsRow> VoidAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid factsId, CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            """
            UPDATE employee_hr_facts
            SET status = 'VOIDED', version = version + 1, updated_at = now()
            WHERE facts_id = @factsId AND status = 'ACTIVE'
            RETURNING *
            """, conn, tx);
        cmd.Parameters.AddWithValue("factsId", factsId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            throw new InvalidOperationException($"HR facts row {factsId} was not active under its row lock.");
        return Read(reader);
    }

    /// <summary>
    /// Makes an ACTIVE row the open row again (<c>effective_to</c> null) at <paramref name="version"/>,
    /// the aggregate's next version, and returns it as stored: the predecessor of a voided open row. Run
    /// after <see cref="VoidAsync"/>, which takes the voided row out of the open-row index. The caller
    /// holds the row's lock.
    /// </summary>
    public async Task<EmployeeHrFactsRow> ReopenAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid factsId, long version, CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            """
            UPDATE employee_hr_facts
            SET effective_to = NULL, version = @version, updated_at = now()
            WHERE facts_id = @factsId AND status = 'ACTIVE'
            RETURNING *
            """, conn, tx);
        cmd.Parameters.AddWithValue("version", version);
        cmd.Parameters.AddWithValue("factsId", factsId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            throw new InvalidOperationException($"HR facts row {factsId} was not found under its row lock.");
        return Read(reader);
    }

    /// <summary>One <c>employee_hr_facts_audit</c> row (CREATED, UPDATED, SUPERSEDED, VOIDED or REPLACED)
    /// on the row <paramref name="after"/>: the row before the write (null on a create; for REPLACED the
    /// voided row) and after, as JSON with its status, and the aggregate's version pair. A void that
    /// reopened its predecessor passes it as <paramref name="reopenedFactsId"/>, written into the new data
    /// as <c>reopenedFactsId</c>: the row is keyed to the voided row, and the reopened one (its end cleared,
    /// the next version) gets no audit row of its own (R-5a-95).</summary>
    public async Task InsertAuditAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string action,
        EmployeeHrFactsRow? before, EmployeeHrFactsRow after,
        string actorId, string actorRole, CancellationToken ct = default, Guid? reopenedFactsId = null)
    {
        var newData = JsonSerializer.SerializeToNode(after, AuditJson)!.AsObject();
        if (reopenedFactsId is { } reopened)
            newData["reopenedFactsId"] = reopened;

        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO employee_hr_facts_audit
                (facts_id, employee_id, action, previous_data, new_data,
                 version_before, version_after, actor_id, actor_role)
            VALUES
                (@factsId, @employeeId, @action, @previousData, @newData,
                 @versionBefore, @versionAfter, @actorId, @actorRole)
            """, conn, tx);
        cmd.Parameters.AddWithValue("factsId", after.FactsId);
        cmd.Parameters.AddWithValue("employeeId", after.EmployeeId);
        cmd.Parameters.AddWithValue("action", action);
        AddTyped(cmd, "previousData", NpgsqlDbType.Jsonb,
            before is null ? null : JsonSerializer.Serialize(before, AuditJson));
        AddTyped(cmd, "newData", NpgsqlDbType.Jsonb, newData.ToJsonString(AuditJson));
        AddTyped(cmd, "versionBefore", NpgsqlDbType.Bigint, before?.Version);
        cmd.Parameters.AddWithValue("versionAfter", after.Version);
        cmd.Parameters.AddWithValue("actorId", actorId);
        cmd.Parameters.AddWithValue("actorRole", actorRole);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    // Typed, so a null inserts and compares with the column's type.
    private static void AddTyped(NpgsqlCommand cmd, string name, NpgsqlDbType type, object? value) =>
        cmd.Parameters.Add(new NpgsqlParameter(name, type) { Value = value ?? DBNull.Value });

    private static EmployeeHrFactsRow Read(NpgsqlDataReader reader)
    {
        var regime = reader.GetOrdinal("overtime_regime");
        var flex = reader.GetOrdinal("on_flex_scheme");
        var to = reader.GetOrdinal("effective_to");
        return new EmployeeHrFactsRow(
            FactsId: reader.GetGuid(reader.GetOrdinal("facts_id")),
            EmployeeId: reader.GetString(reader.GetOrdinal("employee_id")),
            OvertimeRegime: reader.IsDBNull(regime) ? null : reader.GetString(regime),
            OnFlexScheme: reader.IsDBNull(flex) ? null : reader.GetBoolean(flex),
            EffectiveFrom: reader.GetFieldValue<DateOnly>(reader.GetOrdinal("effective_from")),
            EffectiveTo: reader.IsDBNull(to) ? null : reader.GetFieldValue<DateOnly>(to),
            Version: reader.GetInt64(reader.GetOrdinal("version")),
            Status: reader.GetString(reader.GetOrdinal("status")));
    }
}

/// <summary>A stored <c>employee_hr_facts</c> row. A null value is "not recorded";
/// <see cref="EffectiveTo"/> is end-exclusive (ADR-018 D8), null while the row is open;
/// <see cref="Status"/> is ACTIVE or VOIDED.</summary>
public sealed record EmployeeHrFactsRow(
    Guid FactsId,
    string EmployeeId,
    string? OvertimeRegime,
    bool? OnFlexScheme,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    long Version,
    string Status);
