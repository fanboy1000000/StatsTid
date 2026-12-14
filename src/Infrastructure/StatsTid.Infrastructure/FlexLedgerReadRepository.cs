using System.Globalization;
using Npgsql;

namespace StatsTid.Infrastructure;

/// <summary>
/// S146 / TASK-14607 — one employee's latest RECORDED flex closing: the newest ledger record on
/// <c>payroll_export_records</c> for that employee, as the three flex screens show it, with that
/// same month's recorded flex outcome.
///
/// <para>
/// <b>Plain language.</b> Flex is the running balance of hours worked above or below the norm.
/// Since TASK-14605 each paid month's export record carries what the month opened at and closed
/// at. The employee's "Flex saldo", the year overview's flex tile and the leader's team overview
/// show the closing of the newest such month, labelled with that month — "the balance as of the
/// last settled month" — instead of a flex-balance event that nothing ever wrote (S146 deletes the
/// event type), which made every screen read 0. The record also holds what flex settlement did
/// that month besides the movement (ADR-043 D6): whether the institution's cap was hit and how many
/// hours it removed, an exit, the minus-cap breach and the hours a daily cap left out. The balance
/// summary and the team overview serve those beside the balance, so a balance that dropped at the
/// cap can be shown with its reason; the year overview's tile serves the balance and month only.
/// </para>
/// </summary>
/// <param name="Year">The recorded month's year.</param>
/// <param name="Month">The recorded month (1–12).</param>
/// <param name="OpeningBalance">The flex balance the month opened at (<c>opening_balance</c>).</param>
/// <param name="ClosingBalance">The flex balance the month closed at (<c>closing_balance</c>) — the
/// figure the screens show.</param>
/// <param name="CapState">The outcome of the month's LAST cap test alone (<c>flex_cap_state</c>), never
/// null on a ledger record: <c>NO_CAP_CONFIGURED</c> (no plus cap in force at that test),
/// <c>WITHIN_CAP</c>, <c>FORFEITED</c> (that test removed the hours above the plus cap),
/// <c>PAID_1_1</c> (it removed them and paid them out 1:1), <c>EXCEPTION</c> (the month-end test of a
/// month holding a manager's exception, ADR-043 D6: it would have removed hours above the plus cap and
/// kept them) or <c>OFF_SCHEME</c> (no day of the month on the flex scheme; no test ran). Each stretch
/// on the scheme has its own cap test and the engine keeps the last one's state
/// (<c>FlexBalanceRule</c>), so the state does not say whether hours were removed this month: read
/// <paramref name="CapRemovedHours"/> for that.</param>
/// <param name="CapRemovedHours">The hours removed above the plus cap, summed over every cap test of
/// the month, forfeited or paid (<c>flex_cap_removed_hours</c>); 0, never null, when nothing was
/// removed. It is above 0 for <c>FORFEITED</c> and <c>PAID_1_1</c>, and can also be above 0 under
/// <c>WITHIN_CAP</c>, <c>NO_CAP_CONFIGURED</c> or <c>EXCEPTION</c> (never <c>OFF_SCHEME</c>) when an
/// earlier stretch of the month was capped: off and back on the scheme in one month (with a cap that
/// changes in between, also under <c>NO_CAP_CONFIGURED</c>). Under <c>EXCEPTION</c> that earlier test
/// is the one just before the exit, which the exception does not change (owner answer OQ-W2e-1 =
/// (b)). With one stretch there is one cap test, so removed hours above 0 then always carry
/// <c>FORFEITED</c> or <c>PAID_1_1</c> (S150 Step 5a, R-5a-154, R-5a-155).</param>
/// <param name="ExitKind">The month's LAST exit's kind (<c>flex_exit_kind</c>): <c>LEAVER</c> (the
/// person's employment ended) or <c>LEFT_SCHEME</c> (they left the flex scheme); null when the month
/// had no exit.</param>
/// <param name="ExitDate">The month's last exit's date (<c>flex_exit_date</c>), served only for a
/// <c>LEFT_SCHEME</c> exit, where it is the last day on the scheme (a membership date). Null for a
/// <c>LEAVER</c> exit, whose date is the last employed day, an employment date this read never
/// returns (ADR-040 D7; S150 ruling W2d-14), and null when the month had no exit.</param>
/// <param name="ExitForfeitedHours">The positive balances the month's exits closed, summed over every
/// exit (<c>flex_exit_forfeited_hours</c>); null exactly when the month had no exit.</param>
/// <param name="ExitDeficitHours">The negative balances the month's exits closed, summed as hours
/// owed, never deducted (<c>flex_exit_deficit_hours</c>); null exactly when the month had no
/// exit.</param>
/// <param name="MinusCapBreachHours">How far the balance at the month-end cap test lay below the minus
/// cap, recorded and never deducted (<c>flex_minus_cap_breach_hours</c>): 0 when the test ran within
/// the cap, null when no month-end test ran (the month's last stretch on the scheme ended in an exit,
/// mid-month or on its last day, or no day was on the scheme) or no minus cap was in force. Null and 0
/// are two different answers.</param>
/// <param name="DailyCapExcessHours">The hours worked on the scheme above each day's daily credit cap,
/// summed: work that counted toward no flex (<c>flex_daily_cap_excess_hours</c>); 0, never null,
/// when nothing was left out.</param>
public sealed record RecordedFlexClosing(
    int Year,
    int Month,
    decimal OpeningBalance,
    decimal ClosingBalance,
    string CapState,
    decimal CapRemovedHours,
    string? ExitKind,
    DateOnly? ExitDate,
    decimal? ExitForfeitedHours,
    decimal? ExitDeficitHours,
    decimal? MinusCapBreachHours,
    decimal DailyCapExcessHours)
{
    /// <summary>The recorded month as <c>"YYYY-MM"</c> (invariant digits) — the ONE encoding of the
    /// month label every flex screen puts on the wire, so the three cannot drift apart.</summary>
    public string MonthLabel =>
        string.Create(CultureInfo.InvariantCulture, $"{Year:D4}-{Month:D2}");

    /// <summary>The month's movement, <c>closing − opening</c>: the change that produced
    /// <see cref="ClosingBalance"/>, so <c>ClosingBalance − Delta</c> is the balance before it.</summary>
    public decimal Delta => ClosingBalance - OpeningBalance;
}

/// <summary>
/// S146 / TASK-14607 (refinement C5, AC-C9; ADR-034 D4) — the Backend's read-only view of the flex
/// ledger. ONE query serves both shapes: the single read (<c>/summary</c>, the year overview) is
/// the batch read with one id, so a person's own screen and their leader's team overview can never
/// pick a different "latest" month, and the outcome they show is always the balance's own month's.
///
/// <para>
/// <b>Cross-context, read-only.</b> <c>payroll_export_records</c> belongs to the Payroll context,
/// which is its only writer (ADR-034 D4). The Backend already reads it read-only for the reopen
/// lock and the team overview's <c>payrollExported</c> flag; this is one more SELECT under the same
/// contract. This file holds no statement that changes any table, and it does not reference the
/// Payroll context's own ledger reader (a separate bounded context): the column semantics are
/// restated here, and the shared database schema is the contract between the two.
/// </para>
///
/// <para>
/// <b>What "latest recorded closing" means</b> (TASK-14601 / TASK-14605 terms):
/// <list type="bullet">
///   <item>A <i>ledger record</i> is a row with <c>opening_balance IS NOT NULL</c>. A CHECK
///   (<c>payroll_export_records_balances_paired</c>) makes the three balance columns, and since S150
///   TASK-15040 the flex outcome columns, all-null on a raw record and set on a ledger record (the exit
///   columns together or not at all; the minus-cap breach optional), so <c>closing_balance</c> is set on
///   every ledger record.</item>
///   <item>A <i>raw</i> record (written by the raw export routes before S147 retired them, before
///   the ledger existed, or, since S147 TASK-14715, by a calculating export of a month before the
///   ledger start, flex not tracked) carries no balances and is ignored, even when it is the
///   employee's newest month.</item>
///   <item>The latest one is the ledger record with the greatest <c>(year, month)</c>. The key
///   <c>UNIQUE (employee_id, year, month)</c> makes that order total, so the pick is deterministic.
///   Its index narrows the read to the requested employees, but it is ascending while the query
///   sorts year and month DESCENDING and filters on <c>opening_balance IS NOT NULL</c>, so the
///   planner may still sort the matched rows — immaterial at roster size (a few dozen employees,
///   one row per paid month each).</item>
///   <item>A month in which the employee was employed but registered nothing still writes a ledger
///   record (no lines, balances set); it is a valid latest closing like any other.</item>
/// </list>
/// An employee with no ledger record has no entry: the caller shows "ingen afregnet måned"
/// ("no settled month"), never a made-up 0.
/// </para>
///
/// <para>
/// <b>The month's flex outcome</b> (TASK-15040's columns, restated here because this file does not
/// reference payroll's code; the meaning of each is on <see cref="RecordedFlexClosing"/>'s
/// parameters). The CHECK guarantees their shape on every ledger record: the cap state, the removed
/// hours and the daily excess are set; the exit's kind, date and two sums are all set or all null;
/// the minus-cap breach may be null. The record keeps the month's LAST exit's kind and date and the
/// SUMS over every exit; the dated list of every exit rides the two export events, which this read
/// does not reach. The membership stretches (<c>flex_membership_stretches</c>) are not read: they
/// are the evidence payroll's stale-month check compares, not a figure any screen shows.
/// </para>
///
/// <para>
/// <b>What kind of figure it is.</b> Two Payroll routes put balances on a record. The calculating
/// export writes them only for a month it re-asserts APPROVED under the approval row's lock
/// (ADR-034 D4). The correction route (GlobalAdmin only, no approval read) recomputes a month
/// already sent to payroll, and may fill the balances on a month the raw export routes recorded
/// before S147 retired them (they bypassed approval and were GlobalAdmin only). Either way the figure is a
/// payroll fact fixed when that route committed, for a month already sent to payroll (which the
/// reopen refuses from then on, ADR-034 D5), not a running total of what the employee is typing.
/// Who may read whose figure is decided by the existing scope-checked handlers that call this,
/// not here.
/// </para>
///
/// <para>
/// <b>Shape.</b> A singleton over the connection factory (stateless; no clock, no writes, no
/// events, no employment dates: a <c>LEAVER</c> exit's date is nulled inside the query, so it never
/// leaves the database through this read). The single read opens its own connection; the batch read rides
/// the caller's open connection, because the team overview already holds one for its other
/// set-based reads (the shape of the <c>PostgresEventStore</c> batch read it replaces there).
/// </para>
/// </summary>
public sealed class FlexLedgerReadRepository
{
    // The ONE query. Parameterized (CA2100): the employee ids travel as a bound array. A LEAVER
    // exit's date is the last employed day, so it is nulled here, for every caller (ADR-040 D7; S150
    // ruling W2d-14); a LEFT_SCHEME exit's date is a membership date and is returned.
    private const string LatestClosingSql =
        """
        SELECT DISTINCT ON (employee_id) employee_id, year, month, opening_balance, closing_balance,
               flex_cap_state, flex_cap_removed_hours, flex_exit_kind,
               CASE WHEN flex_exit_kind = 'LEAVER' THEN NULL ELSE flex_exit_date END,
               flex_exit_forfeited_hours, flex_exit_deficit_hours,
               flex_minus_cap_breach_hours, flex_daily_cap_excess_hours
        FROM payroll_export_records
        WHERE employee_id = ANY(@ids)
          AND opening_balance IS NOT NULL
        ORDER BY employee_id, year DESC, month DESC
        """;

    private readonly DbConnectionFactory _dbFactory;

    public FlexLedgerReadRepository(DbConnectionFactory dbFactory)
    {
        _dbFactory = dbFactory;
    }

    /// <summary>
    /// The single read: <paramref name="employeeId"/>'s latest recorded closing, or <c>null</c> when
    /// the employee has no ledger record. Runs the batch query with one id.
    /// </summary>
    public async Task<RecordedFlexClosing?> GetLatestClosingAsync(
        string employeeId, CancellationToken ct = default)
    {
        await using var conn = _dbFactory.Create();
        await conn.OpenAsync(ct);
        var byEmployee = await GetLatestClosingsAsync(conn, new[] { employeeId }, ct);
        return byEmployee.TryGetValue(employeeId, out var closing) ? closing : null;
    }

    /// <summary>
    /// The batch read: <c>employee_id → latest recorded closing</c> for each of
    /// <paramref name="employeeIds"/> that has a ledger record, in ONE round-trip on the caller's
    /// open <paramref name="conn"/> (never committed, rolled back or closed here). An employee with
    /// no ledger record is absent from the result; an empty input returns an empty map without
    /// touching the database.
    /// </summary>
    public static async Task<IReadOnlyDictionary<string, RecordedFlexClosing>> GetLatestClosingsAsync(
        NpgsqlConnection conn, IReadOnlyCollection<string> employeeIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(conn);
        ArgumentNullException.ThrowIfNull(employeeIds);

        var result = new Dictionary<string, RecordedFlexClosing>(StringComparer.Ordinal);
        if (employeeIds.Count == 0)
            return result;

        await using var cmd = new NpgsqlCommand(LatestClosingSql, conn);
        cmd.Parameters.AddWithValue("ids", employeeIds.ToArray());

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            // The cap state, the removed hours and the daily excess are set on every ledger record (the
            // CHECK), so they are read as non-null; the exit columns and the breach may be null.
            result[reader.GetString(0)] = new RecordedFlexClosing(
                Year: reader.GetInt32(1),
                Month: reader.GetInt32(2),
                OpeningBalance: reader.GetDecimal(3),
                ClosingBalance: reader.GetDecimal(4),
                CapState: reader.GetString(5),
                CapRemovedHours: reader.GetDecimal(6),
                ExitKind: reader.IsDBNull(7) ? null : reader.GetString(7),
                ExitDate: reader.IsDBNull(8) ? null : reader.GetFieldValue<DateOnly>(8),
                ExitForfeitedHours: reader.IsDBNull(9) ? null : reader.GetDecimal(9),
                ExitDeficitHours: reader.IsDBNull(10) ? null : reader.GetDecimal(10),
                MinusCapBreachHours: reader.IsDBNull(11) ? null : reader.GetDecimal(11),
                DailyCapExcessHours: reader.GetDecimal(12));
        }

        return result;
    }
}
