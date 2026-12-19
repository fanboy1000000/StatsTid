using System.Globalization;
using Npgsql;
using NpgsqlTypes;
using StatsTid.Integrations.Payroll.Services;

namespace StatsTid.Tests.Regression.TestSupport;

/// <summary>
/// S146 / TASK-14605-T (R-14) — the two ways a Regression fact gives <see cref="PeriodCalculationService"/> a
/// flex ledger now that the opening balance is DERIVED from the recorded months and no longer handed in.
///
/// <para>
/// Plain language: flex is the running balance of hours above or below the norm. Before S146 a test told the
/// calculation "this month opens at X". Now payroll reads the employee's recorded months (the "ledger") and the
/// opening is the previous month's recorded closing (R-14 case 4a, CHAINED), or 0 when the ledger is empty
/// (case 2, LEDGER_START). A fact that is not about that chain hands <see cref="InMemoryFlexLedgerReader"/> with
/// no records ("empty ledger, opens at 0", exactly what <c>previousFlexBalance: 0m</c> said). A fact that needs a
/// non-zero opening hands it an employed previous month with a recorded closing: through the in-memory reader
/// where the fact writes no record, or through <see cref="SeedAsync"/> (a real <c>payroll_export_records</c> row)
/// where the fact runs over the database.
/// </para>
/// </summary>
internal static class FlexLedgerSeed
{
    // S150 TASK-15040 (REF:187): a ledger record carries a cap state, the two hour figures (0 when nothing was removed or
    // excluded) and the month's membership stretches
    // (init.sql, payroll_export_records_balances_paired). The default is a person with no HR-facts change.
    public const string NoCapConfigured = "NO_CAP_CONFIGURED";

    /// <summary>
    /// The stretches text of a month the person is on the flex scheme all through: one run from the month's first
    /// day to the next month's first day, <c>ON</c> (for June 2026: <c>2026-06-01..2026-07-01 ON</c>). This is the
    /// documented format of <c>payroll_export_records.flex_membership_stretches</c>; a seed in another spelling
    /// would read as a stale month once the stale-month walk compares it with today's history.
    /// </summary>
    public static string DefaultStretches(DateOnly month)
    {
        var first = new DateOnly(month.Year, month.Month, 1);
        return string.Create(CultureInfo.InvariantCulture,
            $"{first:yyyy-MM-dd}..{first.AddMonths(1):yyyy-MM-dd} ON");
    }

    /// <summary>
    /// Writes ONE ledger record (a calculating route's row: all three balance columns set) for
    /// <paramref name="month"/>, so the next month's derivation reads <paramref name="closing"/> as its CHAINED
    /// opening. The harness must have <c>payroll_export_records</c> (<c>PayrollExportRecordsTestSchema</c>).
    /// Throws when a record for (employee, year, month) already exists (S146 TASK-14606, N4): a conflicting seed is loud.
    /// </summary>
    public static async Task SeedAsync(
        string connectionString, string employeeId, DateOnly month, decimal closing,
        decimal opening = 0m, string provenance = FlexLedgerOpening.LedgerStart, CancellationToken ct = default,
        string? contentHash = null,
        // S150 TASK-15040 (REF:187): the cap state and the stretches text the CHECK requires on a ledger record.
        string capState = NoCapConfigured, string? stretches = null,
        // S150 TASK-15054-T: the month's recorded flex outcome beyond the cap state (init.sql, payroll_export_records_balances_paired).
        // The caller supplies values the CHECK accepts (the exit columns all set or all null, a LEAVER closing at 0, a breach null
        // after an exit that ends the month); the CHECK refuses the rest, so a seed that breaks it fails loudly.
        decimal capRemovedHours = 0m, decimal dailyCapExcessHours = 0m, string? exitKind = null, DateOnly? exitDate = null,
        decimal? exitForfeitedHours = null, decimal? exitDeficitHours = null, decimal? minusCapBreachHours = null)
    {
        // S146 TASK-14606: <paramref name="contentHash"/> lets a fact seed a record whose lines hash equals what a
        // calculation of the same (empty) line set computes, so a re-run reaches the triple compare instead of the
        // hash compare. Default: the placeholder the earlier facts used.
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO payroll_export_records (
                export_id, period_id, employee_id, year, month, exported_at,
                original_lines, current_effective_lines, content_hash, source,
                opening_balance, closing_balance, balance_provenance,
                flex_cap_state, flex_cap_removed_hours, flex_daily_cap_excess_hours, flex_membership_stretches,
                flex_exit_kind, flex_exit_date, flex_exit_forfeited_hours, flex_exit_deficit_hours, flex_minus_cap_breach_hours
            ) VALUES (
                @id, NULL, @emp, @year, @month, NOW(),
                '[]'::jsonb, '[]'::jsonb, @hash, 'CALCULATE_AND_EXPORT',
                @opening, @closing, @prov,
                @capState, @removed, @excess, @stretches,
                @exitKind, @exitDate, @exitForfeited, @exitDeficit, @breach
            )
            ON CONFLICT (employee_id, year, month) DO NOTHING
            """, conn);
        cmd.Parameters.AddWithValue("id", Guid.NewGuid());
        cmd.Parameters.AddWithValue("emp", employeeId);
        cmd.Parameters.AddWithValue("year", month.Year);
        cmd.Parameters.AddWithValue("month", month.Month);
        cmd.Parameters.AddWithValue("hash", contentHash ?? "s146-flex-ledger-seed");
        cmd.Parameters.Add(new NpgsqlParameter("opening", NpgsqlDbType.Numeric) { Value = opening });
        cmd.Parameters.Add(new NpgsqlParameter("closing", NpgsqlDbType.Numeric) { Value = closing });
        cmd.Parameters.AddWithValue("prov", provenance);
        cmd.Parameters.AddWithValue("capState", capState);
        cmd.Parameters.AddWithValue("stretches", stretches ?? DefaultStretches(month));
        cmd.Parameters.Add(new NpgsqlParameter("removed", NpgsqlDbType.Numeric) { Value = capRemovedHours });
        cmd.Parameters.Add(new NpgsqlParameter("excess", NpgsqlDbType.Numeric) { Value = dailyCapExcessHours });
        cmd.Parameters.Add(new NpgsqlParameter("exitKind", NpgsqlDbType.Text) { Value = (object?)exitKind ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("exitDate", NpgsqlDbType.Date) { Value = exitDate.HasValue ? exitDate.Value : DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("exitForfeited", NpgsqlDbType.Numeric) { Value = (object?)exitForfeitedHours ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("exitDeficit", NpgsqlDbType.Numeric) { Value = (object?)exitDeficitHours ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("breach", NpgsqlDbType.Numeric) { Value = (object?)minusCapBreachHours ?? DBNull.Value });
        // S146 TASK-14606 (Step 5a N4): a conflicting seed must be LOUD. ON CONFLICT DO NOTHING alone would leave the
        // earlier row in place and let the fact run on a ledger it did not write.
        var rows = await cmd.ExecuteNonQueryAsync(ct);
        if (rows != 1)
        {
            throw new InvalidOperationException(
                $"FlexLedgerSeed.SeedAsync expected to insert one record for {employeeId} {month:yyyy-MM}, inserted {rows}: " +
                "a record for that month already exists (use FlexLedgerFill.FillBalancesAsync to give it balances).");
        }
    }
}

/// <summary>
/// S146 / TASK-14605-T — turns an existing raw-recorded month into a LEDGER record in place: one UPDATE sets
/// the three balance columns together (the CHECK needs all or none) and leaves the record's lines, hash and source
/// exactly as the fact wrote them. Returns once the row is updated; fails the fact when no row exists.
/// </summary>
internal static class FlexLedgerFill
{
    public static async Task FillBalancesAsync(
        string connectionString, string employeeId, DateOnly month, decimal opening, decimal closing,
        string provenance = FlexLedgerOpening.LedgerStart, CancellationToken ct = default,
        // S150 TASK-15040 (REF:187): the cap state and stretches text the CHECK requires beside the balances.
        string capState = FlexLedgerSeed.NoCapConfigured, string? stretches = null)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            """
            UPDATE payroll_export_records
               SET opening_balance = @opening, closing_balance = @closing, balance_provenance = @prov,
                   flex_cap_state = @capState, flex_cap_removed_hours = 0, flex_daily_cap_excess_hours = 0,
                   flex_membership_stretches = @stretches
             WHERE employee_id = @emp AND year = @year AND month = @month
            """, conn);
        cmd.Parameters.AddWithValue("emp", employeeId);
        cmd.Parameters.AddWithValue("year", month.Year);
        cmd.Parameters.AddWithValue("month", month.Month);
        cmd.Parameters.Add(new NpgsqlParameter("opening", NpgsqlDbType.Numeric) { Value = opening });
        cmd.Parameters.Add(new NpgsqlParameter("closing", NpgsqlDbType.Numeric) { Value = closing });
        cmd.Parameters.AddWithValue("prov", provenance);
        cmd.Parameters.AddWithValue("capState", capState);
        cmd.Parameters.AddWithValue("stretches", stretches ?? FlexLedgerSeed.DefaultStretches(month));
        var rows = await cmd.ExecuteNonQueryAsync(ct);
        if (rows != 1)
            throw new InvalidOperationException($"FillBalancesAsync expected one record for {employeeId} {month:yyyy-MM}, updated {rows}.");
    }
}

/// <summary>
/// S146 / TASK-14605-T (R-14) — the in-memory <see cref="IFlexLedgerReader"/> for Regression facts that calculate
/// but never write a record (the Regression twin of <c>StatsTid.Tests.Unit.Payroll.InMemoryFlexLedgerReader</c>).
/// Built with no records it is the "empty ledger" (the month opens at LEDGER_START 0, R-14 case 2); built with one
/// <see cref="LedgerRecord"/> of the previous month it yields that closing as a CHAINED opening (case 4a). Both
/// surfaces answer from the same list.
/// </summary>
internal sealed class InMemoryFlexLedgerReader : IFlexLedgerReader
{
    private readonly List<FlexLedgerRecord> _records = new();

    public InMemoryFlexLedgerReader(params FlexLedgerRecord[] records) => _records.AddRange(records);

    /// <summary>Adds one record (a fact that seeds the ledger after the service is built).</summary>
    public InMemoryFlexLedgerReader Add(FlexLedgerRecord record)
    {
        _records.Add(record);
        return this;
    }

    /// <summary>
    /// A ledger record for the month holding <paramref name="month"/> that closed at <paramref name="closing"/>, with its
    /// membership stretches: <paramref name="stretches"/>, or, when it is null, <see cref="FlexLedgerSeed.DefaultStretches"/>
    /// (on the scheme all through). The stale-month walk compares a recorded month's stretches with the person's
    /// membership history cut to that month (C3-R1, ADR-043 D6), so a record without them is a stale month.
    /// </summary>
    // S150 R-D62: the seeded ledger record carries its month's stretches (the walk compares them, S included).
    public static FlexLedgerRecord LedgerRecord(
        DateOnly month, decimal closing, decimal opening = 0m, string? stretches = null) =>
        new(month.Year, month.Month, opening, closing, FlexLedgerOpening.LedgerStart)
        {
            FlexMembershipStretches = stretches ?? FlexLedgerSeed.DefaultStretches(month),
        };

    /// <summary>The reader whose only record is the ledger record of the month BEFORE <paramref name="month"/>.</summary>
    public static InMemoryFlexLedgerReader ClosedAt(DateOnly month, decimal closing, string? stretches = null) =>
        new(LedgerRecord(month.AddMonths(-1), closing, stretches: stretches));

    public Task<IReadOnlyList<FlexLedgerRecord>> ReadRecordsAsync(string employeeId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<FlexLedgerRecord>>(
            _records.OrderBy(r => r.Year).ThenBy(r => r.Month).ToList());

    public Task<IReadOnlyList<FlexLedgerRecord>> ReadRecordsAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string employeeId, CancellationToken ct = default) =>
        ReadRecordsAsync(employeeId, ct);
}
