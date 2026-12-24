using Npgsql;
using NpgsqlTypes;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Integrations.Payroll.Services;

/// <summary>
/// S90 / TASK-9004 (ADR-034) — the data-access seam for the corrections path against the
/// <c>payroll_export_records</c> manifest. The atomic export path (TASK-9002) is the SOLE writer of
/// the row itself; this repository serves the corrections concern:
/// <list type="bullet">
/// <item><description><see cref="TryReadCurrentEffectiveLinesAsync"/> — reads
/// <c>current_effective_lines</c> as the diff baseline a <c>/recalculate</c> diffs against (B3),
/// returning <c>null</c> when the month was never exported (no row);</description></item>
/// <item><description><see cref="UpdateCurrentEffectiveLinesAsync"/> — rewrites
/// <c>current_effective_lines</c> + <c>content_hash</c> to the corrected lines INSIDE the caller's
/// correction tx, so a SECOND correction diffs against the FIRST correction's result, not the
/// original (B3 — the original-only baseline double-counts correction #1's delta).
/// <c>original_lines</c> is left immutable.</description></item>
/// </list>
///
/// <para>
/// <b>S146 / TASK-14605 (QUAL-188; R-14, R-15) — the flex ledger.</b> The record also carries the month's flex
/// balances (<c>opening_balance</c>, <c>closing_balance</c>, <c>balance_provenance</c>) and the month's flex outcome
/// (the nine <c>flex_*</c> columns, <see cref="RecordedFlexOutcome"/>; ADR-043 D6): all null on a raw record, the
/// balances, the cap state, the two hour figures and the stretches all set on a ledger record, as the CHECK
/// <c>payroll_export_records_balances_paired</c> requires. This type owns their reads and writes:
/// <see cref="ReadFlexLedgerRecordsAsync"/> (the ledger read behind
/// <see cref="IFlexLedgerReader"/>, self-managed or in-transaction), <see cref="AcquireFlexLedgerLocksAsync"/> (the
/// per-employee ledger lock every writer of this table takes as the SECOND statement of its transaction, right after
/// the shared pay-inputs lock, <see cref="PayInputsLock.AcquireSharedAsync"/>),
/// <see cref="TryReadRecordForUpdateAsync"/> (the correction's locked baseline, with the balances, reviewer c3
/// N4), <see cref="UpdateCorrectedRecordAsync"/> (the correction's baseline update, with the balances and the flex
/// outcome) and <see cref="AddFlexOutcomeParameters"/> (the nine columns' values, for that update and the export's
/// insert alike).
/// </para>
/// </summary>
public sealed class PayrollExportRecordRepository
{
    private readonly DbConnectionFactory _connectionFactory;

    public PayrollExportRecordRepository(DbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    /// <summary>
    /// Reads the evolving diff baseline (<c>current_effective_lines</c>) for the
    /// (employee, year, month) export record. Returns <c>null</c> when there is NO record — the
    /// month was never sent to payroll, so there is nothing to correct (the caller rejects with a
    /// clean 4xx; a never-exported month is reopened/edited, not corrected). Returns an (possibly
    /// empty) line list when the record exists.
    /// </summary>
    public async Task<IReadOnlyList<PayrollExportLine>?> TryReadCurrentEffectiveLinesAsync(
        string employeeId, int year, int month, CancellationToken ct = default)
    {
        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            """
            SELECT current_effective_lines::text
            FROM payroll_export_records
            WHERE employee_id = @employeeId AND year = @year AND month = @month
            """, conn);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        cmd.Parameters.AddWithValue("year", year);
        cmd.Parameters.AddWithValue("month", month);

        var result = await cmd.ExecuteScalarAsync(ct);
        if (result is null or DBNull)
            return null;

        return PayrollExportManifest.Deserialize((string)result);
    }

    /// <summary>
    /// BLOCKER 3 — reads the evolving diff baseline (<c>current_effective_lines</c>) for the
    /// (employee, year, month) export record INSIDE the caller's correction <c>(conn, tx)</c> and
    /// takes a <c>SELECT … FOR UPDATE</c> row lock on the <c>payroll_export_records</c> row. The lock
    /// is HELD through the diff compute + the <see cref="UpdateCurrentEffectiveLinesAsync"/> + commit,
    /// so two concurrent <c>/recalculate</c> calls for the same (employee, month) SERIALIZE: the
    /// second blocks here until the first commits, then reads the FIRST correction's updated baseline
    /// (not the stale pre-correction baseline). Returns <c>null</c> when there is NO record (the month
    /// was never sent to payroll → nothing to correct; the caller rejects with a clean 4xx). Returns a
    /// (possibly empty) line list when the record exists.
    /// </summary>
    public static async Task<IReadOnlyList<PayrollExportLine>?> TryReadCurrentEffectiveLinesForUpdateAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        string employeeId, int year, int month, CancellationToken ct = default) =>
        (await TryReadRecordForUpdateAsync(conn, tx, employeeId, year, month, ct))?.Lines;

    /// <summary>
    /// S146 / TASK-14605 (C4, reviewer c3 N4) — the locked baseline read WITH the month's recorded flex balances:
    /// <see cref="TryReadCurrentEffectiveLinesForUpdateAsync"/>'s <c>SELECT … FOR UPDATE</c> (same row lock, same
    /// serialization of concurrent corrections) returning <c>current_effective_lines</c> together with
    /// <c>opening_balance</c>, <c>closing_balance</c> and <c>balance_provenance</c> (all null on a raw record). The
    /// correction reads the closing BEFORE it from here, inside its own transaction, to record it on the event and
    /// to decide whether the next month must be named. <c>null</c> when there is no record.
    /// </summary>
    public static async Task<LockedExportRecord?> TryReadRecordForUpdateAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        string employeeId, int year, int month, CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT current_effective_lines::text, opening_balance, closing_balance, balance_provenance, export_id
            FROM payroll_export_records
            WHERE employee_id = @employeeId AND year = @year AND month = @month
            FOR UPDATE
            """, conn, tx);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        cmd.Parameters.AddWithValue("year", year);
        cmd.Parameters.AddWithValue("month", month);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;

        return new LockedExportRecord(
            reader.GetGuid(4),
            PayrollExportManifest.Deserialize(reader.IsDBNull(0) ? null : reader.GetString(0)),
            reader.IsDBNull(1) ? null : reader.GetDecimal(1),
            reader.IsDBNull(2) ? null : reader.GetDecimal(2),
            reader.IsDBNull(3) ? null : reader.GetString(3));
    }

    /// <summary>
    /// S146 / TASK-14605 (R-14) — the flex ledger read: every <c>payroll_export_records</c> row of
    /// <paramref name="employeeId"/> with its month, its balance columns, its membership stretches and its last exit's
    /// kind and date (C3-R1: the walk compares the stretches with today's history), ordered by (year, month).
    /// Self-managed when <paramref name="tx"/> is <c>null</c> (the caller's own open connection, admission),
    /// in-transaction otherwise (the under-lock recheck). Both <see cref="IFlexLedgerReader"/> surfaces run this one query.
    /// </summary>
    public static async Task<IReadOnlyList<FlexLedgerRecord>> ReadFlexLedgerRecordsAsync(
        NpgsqlConnection conn, NpgsqlTransaction? tx, string employeeId, CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT year, month, opening_balance, closing_balance, balance_provenance,
                   flex_membership_stretches, flex_exit_kind, flex_exit_date
            FROM payroll_export_records
            WHERE employee_id = @employeeId
            ORDER BY year, month
            """, conn, tx);
        cmd.Parameters.AddWithValue("employeeId", employeeId);

        var records = new List<FlexLedgerRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            records.Add(new FlexLedgerRecord(
                reader.GetInt32(0),
                reader.GetInt32(1),
                reader.IsDBNull(2) ? null : reader.GetDecimal(2),
                reader.IsDBNull(3) ? null : reader.GetDecimal(3),
                reader.IsDBNull(4) ? null : reader.GetString(4))
            {
                FlexMembershipStretches = reader.IsDBNull(5) ? null : reader.GetString(5),
                LastExitKind = reader.IsDBNull(6) ? null : reader.GetString(6),
                LastExitDate = reader.IsDBNull(7) ? null : reader.GetFieldValue<DateOnly>(7),
            });
        }
        return records;
    }

    /// <summary>
    /// S146 / TASK-14605 (R-15; refinement C3) — the per-employee ledger lock. Every writer of
    /// <c>payroll_export_records</c> (<c>/calculate-and-export</c> through
    /// <see cref="PayrollExportService.ExportAsync"/>, and <c>/recalculate</c> through
    /// <see cref="RetroactiveCorrectionService"/>; the raw export routes were writers too until S147 TASK-14716
    /// retired them) calls this as the SECOND statement of its READ COMMITTED writing transaction, right after the shared
    /// pay-inputs lock (<see cref="PayInputsLock.AcquireSharedAsync"/>; S148 PIL, Block C) and before any row lock.
    /// Transaction-scoped (<c>pg_advisory_xact_lock</c>): held to commit or rollback.
    ///
    /// <para>
    /// <b>One statement for several employees, ordered by the KEY</b> (reviewer c3 N2). Both callers pass one employee
    /// today (<c>ExportAsync</c> exports one employee's one month since S147 TASK-14716, owner ruling R-G9; the
    /// correction one profile). Several are locked in one statement, de-duplicated
    /// and ordered by the hashed key value: two ids whose <c>hashtext</c> collides are the same lock, so ordering by
    /// id could take two keys in opposite orders in two calls; ordering by key cannot. The keys are distinct by name
    /// (<c>payroll-ledger-</c> vs the <c>employee-</c> and org keys), and <c>hashtext</c> is 32-bit, so a collision is
    /// possible. A single collision is harmless: it only serializes two unrelated transactions, and no wait cycle can
    /// form, because every writer takes its advisory keys before any row lock (the Backend's reopening of another person's month first
    /// does a plain read, step 1 of <c>ReportingLineRepository.AcquireTreeLockForEmployeeAsync</c>, then takes its
    /// <c>reporting-org-</c> and <c>unit-org-</c> advisory keys before its approval-row lock; the reopening of one's own month, in every role, takes no
    /// advisory key and starts with the approval-row lock, so it cannot join an advisory cycle). A
    /// cycle among advisory locks alone would need two simultaneous collisions taken in opposite orders; Postgres's
    /// deadlock detector would then cancel one transaction, which is safe because both writers are transactional.
    /// Payroll transactions lock in one order: the pay-inputs lock (shared), then this ledger lock, then the rechecks
    /// (reads), then approval rows, then records. The pay-inputs key lives in PostgreSQL's two-integer key space, apart
    /// from these hashed keys, so it can never collide with one. No wait cycle forms through it: every exclusive taker
    /// takes it as its first statement and never takes this ledger lock, so no transaction waits for the ledger lock
    /// while holding the pay-inputs lock exclusive, and none waits for the pay-inputs lock while holding anything.
    /// </para>
    /// </summary>
    public static async Task AcquireFlexLedgerLocksAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, IReadOnlyCollection<string> employeeIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(employeeIds);
        await using var cmd = new NpgsqlCommand(
            """
            SELECT pg_advisory_xact_lock(k)
            FROM (SELECT DISTINCT hashtext('payroll-ledger-' || e) AS k FROM unnest(@employeeIds) AS e ORDER BY k) s;
            """, conn, tx);
        cmd.Parameters.Add(new NpgsqlParameter("employeeIds", NpgsqlDbType.Array | NpgsqlDbType.Text)
        {
            Value = employeeIds.ToArray(),
        });
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// S146 / TASK-14605 (C1; contract 9) — the correction's baseline update WITH the month's flex balances and flex
    /// outcome, in one statement inside the caller's correction <c>(conn, tx)</c>: <c>current_effective_lines</c> and
    /// <c>content_hash</c> exactly as <see cref="UpdateCurrentEffectiveLinesAsync"/> writes them, plus
    /// <c>opening_balance</c>, <c>closing_balance</c>, <c>balance_provenance</c> and the nine <c>flex_*</c> columns
    /// from <paramref name="outcome"/> (<see cref="AddFlexOutcomeParameters"/>). One statement, so the CHECK
    /// <c>payroll_export_records_balances_paired</c> judges the whole corrected row; it refuses a partial row and
    /// <c>UNTRACKED</c>. A correction whose balances stay unchanged (flex not tracked, or a month with no EMPLOYED
    /// day) calls <see cref="UpdateCurrentEffectiveLinesAsync"/> instead, which leaves every flex column as it was.
    /// Returns the number of rows updated.
    /// </summary>
    public static async Task<int> UpdateCorrectedRecordAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        string employeeId, int year, int month,
        IReadOnlyList<PayrollExportLine> newEffectiveLines,
        decimal openingBalance, decimal closingBalance, string provenance,
        RecordedFlexOutcome outcome,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provenance);
        ArgumentNullException.ThrowIfNull(outcome);
        var ordered = PayrollExportManifest.OrderLines(newEffectiveLines);
        var manifestJson = PayrollExportManifest.Serialize(ordered);
        var contentHash = PayrollExportManifest.ComputeContentHash(ordered);

        await using var cmd = new NpgsqlCommand(
            """
            UPDATE payroll_export_records
            SET current_effective_lines = @currentLines::jsonb,
                content_hash = @contentHash,
                opening_balance = @openingBalance,
                closing_balance = @closingBalance,
                balance_provenance = @balanceProvenance,
                flex_cap_state = @flexCapState,
                flex_cap_removed_hours = @flexCapRemovedHours,
                flex_exit_kind = @flexExitKind,
                flex_exit_date = @flexExitDate,
                flex_exit_forfeited_hours = @flexExitForfeitedHours,
                flex_exit_deficit_hours = @flexExitDeficitHours,
                flex_minus_cap_breach_hours = @flexMinusCapBreachHours,
                flex_daily_cap_excess_hours = @flexDailyCapExcessHours,
                flex_membership_stretches = @flexMembershipStretches
            WHERE employee_id = @employeeId AND year = @year AND month = @month
            """, conn, tx);
        cmd.Parameters.Add(new NpgsqlParameter("currentLines", NpgsqlDbType.Jsonb) { Value = manifestJson });
        cmd.Parameters.AddWithValue("contentHash", contentHash);
        cmd.Parameters.Add(new NpgsqlParameter("openingBalance", NpgsqlDbType.Numeric) { Value = openingBalance });
        cmd.Parameters.Add(new NpgsqlParameter("closingBalance", NpgsqlDbType.Numeric) { Value = closingBalance });
        cmd.Parameters.Add(new NpgsqlParameter("balanceProvenance", NpgsqlDbType.Text) { Value = provenance });
        AddFlexOutcomeParameters(cmd, outcome);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        cmd.Parameters.AddWithValue("year", year);
        cmd.Parameters.AddWithValue("month", month);

        return await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// The values of the record's nine <c>flex_*</c> columns, as the parameters <c>@flexCapState</c>,
    /// <c>@flexCapRemovedHours</c>, <c>@flexExitKind</c>, <c>@flexExitDate</c>, <c>@flexExitForfeitedHours</c>,
    /// <c>@flexExitDeficitHours</c>, <c>@flexMinusCapBreachHours</c>, <c>@flexDailyCapExcessHours</c> and
    /// <c>@flexMembershipStretches</c>: from <paramref name="outcome"/> on a ledger record, all NULL when it is
    /// <c>null</c> (a raw record). The one binding both writers use, the export's insert
    /// (<c>PayrollExportService</c>) and the correction's <see cref="UpdateCorrectedRecordAsync"/>, so the two write the
    /// columns alike. Every statement that uses it writes the balances in the same statement.
    /// </summary>
    internal static void AddFlexOutcomeParameters(NpgsqlCommand cmd, RecordedFlexOutcome? outcome)
    {
        cmd.Parameters.Add(Nullable("flexCapState", NpgsqlDbType.Text, outcome?.CapState));
        cmd.Parameters.Add(Nullable("flexCapRemovedHours", NpgsqlDbType.Numeric, outcome?.CapRemovedHours));
        cmd.Parameters.Add(Nullable("flexExitKind", NpgsqlDbType.Text, outcome?.LastExitKind));
        cmd.Parameters.Add(Nullable("flexExitDate", NpgsqlDbType.Date, outcome?.LastExitDate));
        cmd.Parameters.Add(Nullable("flexExitForfeitedHours", NpgsqlDbType.Numeric, outcome?.ExitForfeitedHours));
        cmd.Parameters.Add(Nullable("flexExitDeficitHours", NpgsqlDbType.Numeric, outcome?.ExitDeficitHours));
        cmd.Parameters.Add(Nullable("flexMinusCapBreachHours", NpgsqlDbType.Numeric, outcome?.MinusCapBreachHours));
        cmd.Parameters.Add(Nullable("flexDailyCapExcessHours", NpgsqlDbType.Numeric, outcome?.DailyCapExcessHours));
        cmd.Parameters.Add(Nullable("flexMembershipStretches", NpgsqlDbType.Text, outcome?.FlexMembershipStretches));

        static NpgsqlParameter Nullable(string name, NpgsqlDbType type, object? value) =>
            new(name, type) { Value = value ?? DBNull.Value };
    }

    /// <summary>
    /// B3 — UPDATEs the evolving baseline (<c>current_effective_lines</c> + <c>content_hash</c>) to
    /// the correction's new effective lines, INSIDE the caller-supplied correction <c>(conn, tx)</c>
    /// so it commits atomically with the <c>RetroactiveCorrectionRequested</c> event + audit row.
    /// <c>original_lines</c> stays immutable. The lines are canonicalized (sorted) + serialized via
    /// <see cref="PayrollExportManifest"/> so the rewritten baseline matches the export-time hash
    /// semantics. Returns the number of rows updated (0 if the record vanished — the caller treats
    /// that as a never-exported / not-correctable condition).
    /// </summary>
    public static async Task<int> UpdateCurrentEffectiveLinesAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        string employeeId, int year, int month,
        IReadOnlyList<PayrollExportLine> newEffectiveLines, CancellationToken ct = default)
    {
        var ordered = PayrollExportManifest.OrderLines(newEffectiveLines);
        var manifestJson = PayrollExportManifest.Serialize(ordered);
        var contentHash = PayrollExportManifest.ComputeContentHash(ordered);

        await using var cmd = new NpgsqlCommand(
            """
            UPDATE payroll_export_records
            SET current_effective_lines = @currentLines::jsonb,
                content_hash = @contentHash
            WHERE employee_id = @employeeId AND year = @year AND month = @month
            """, conn, tx);
        cmd.Parameters.Add(new NpgsqlParameter("currentLines", NpgsqlDbType.Jsonb) { Value = manifestJson });
        cmd.Parameters.AddWithValue("contentHash", contentHash);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        cmd.Parameters.AddWithValue("year", year);
        cmd.Parameters.AddWithValue("month", month);

        return await cmd.ExecuteNonQueryAsync(ct);
    }
}

/// <summary>
/// S146 / TASK-14605 — the correction's locked baseline: <c>current_effective_lines</c> and the month's recorded
/// flex balances (all null on a raw record), with the export id its message to payroll names.
/// </summary>
public sealed record LockedExportRecord(
    Guid ExportId,
    IReadOnlyList<PayrollExportLine> Lines,
    decimal? OpeningBalance,
    decimal? ClosingBalance,
    string? Provenance);

/// <summary>
/// The month's flex outcome as a ledger record stores it beside its balances (ADR-043 D6; r3.1 REF:186, S1-6, S1-8),
/// and as both export events carry it (DV-3; NR-1, which adds the dated exit list, not a column). It is copied from the
/// calculation's <see cref="PeriodCalculationResult"/>: every figure is the Rule Engine's flex answer under the same
/// name, never recomputed here, so the record's identity closing = opening + delta − removed − exit-forfeited +
/// exit-deficit holds because the engine's does; the stretches text is the one <see cref="FlexMembershipStretches"/>
/// cut from the month's frozen membership timeline.
///
/// <para>
/// The non-nullable members are the ones the CHECK <c>payroll_export_records_balances_paired</c> requires on every
/// ledger record: the cap state, the removed hours and the daily excess (0, not null, when nothing was removed or left
/// out, as the engine reports them whenever it sets a state; R-D57) and the stretches. The exit members are null
/// together when the month has no exit; the breach is null when it was not measured (R-D46 ruling 2).
/// </para>
/// </summary>
/// <param name="CapState">The outcome of the month's last cap test (<c>flex_cap_state</c>).</param>
/// <param name="CapRemovedHours">The hours removed above the plus cap, summed (<c>flex_cap_removed_hours</c>).</param>
/// <param name="Exits">The month's exits in date order; on the events only, null when none.</param>
/// <param name="LastExitKind">The last exit's kind (<c>flex_exit_kind</c>).</param>
/// <param name="LastExitDate">The last exit's date (<c>flex_exit_date</c>).</param>
/// <param name="ExitForfeitedHours">The positive balances the exits closed, summed (<c>flex_exit_forfeited_hours</c>).</param>
/// <param name="ExitDeficitHours">The negative balances the exits closed, as hours owed (<c>flex_exit_deficit_hours</c>).</param>
/// <param name="MinusCapBreachHours">The month-end minus-cap breach (<c>flex_minus_cap_breach_hours</c>).</param>
/// <param name="DailyCapExcessHours">The worked hours a daily credit cap left out (<c>flex_daily_cap_excess_hours</c>).</param>
/// <param name="FlexMembershipStretches">The month's membership as readable text (<c>flex_membership_stretches</c>).</param>
public sealed record RecordedFlexOutcome(
    string CapState,
    decimal CapRemovedHours,
    IReadOnlyList<FlexExit>? Exits,
    string? LastExitKind,
    DateOnly? LastExitDate,
    decimal? ExitForfeitedHours,
    decimal? ExitDeficitHours,
    decimal? MinusCapBreachHours,
    decimal DailyCapExcessHours,
    string FlexMembershipStretches)
{
    /// <summary>
    /// The outcome <paramref name="result"/> carries, or <c>null</c> when it settled no flex (its cap state is null:
    /// an <c>UNTRACKED</c> month, a month with no EMPLOYED day, or a refused calculation). A result with a cap state
    /// but without the removed hours, the daily excess or the stretches is a defect in the calculation, refused here
    /// with <see cref="InvalidOperationException"/> before anything is written.
    /// </summary>
    public static RecordedFlexOutcome? From(PeriodCalculationResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.CapState is not { } capState)
            return null;

        return new RecordedFlexOutcome(
            capState,
            result.CapRemovedHours ?? throw Incomplete(result, "removed hours"),
            result.Exits,
            result.LastExitKind,
            result.LastExitDate,
            result.ExitForfeitedHours,
            result.ExitDeficitHours,
            result.MinusCapBreachHours,
            result.DailyCapExcessHours ?? throw Incomplete(result, "daily-cap excess"),
            result.FlexMembershipStretches ?? throw Incomplete(result, "membership stretches"));
    }

    private static InvalidOperationException Incomplete(PeriodCalculationResult result, string which) =>
        new($"The calculation of employee '{result.EmployeeId}' settled flex (cap state {result.CapState}) but " +
            $"carries no {which}; a ledger record always stores them. Nothing was written.");
}
