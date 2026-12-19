using System.Text.RegularExpressions;
using Npgsql;
using NpgsqlTypes;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using StatsTid.Tests.Regression.TestSupport;

namespace StatsTid.Tests.Regression.Migrations;

/// <summary>
/// S150 / TASK-15040-T (AC-2.4, the CHECK half; REF:186-187) — the database refuses a payroll record that
/// contradicts itself, and accepts every record that does not. Run on the FULL canonical schema
/// (<see cref="StatsTidWebApplicationFactory.ApplyFullSchemaAsync"/>), where the S146 segment's copy of the CHECK is the
/// one that ends up in force.
///
/// <para><b>Plain language.</b> A month's payroll record now stores what the flex scheme decided for the month:
/// whether a cap removed hours, whether the person left (and what happened to the balance), and the month's
/// membership history as readable text. The database enforces the rules that make such a record consistent:
/// a leaver's month closes at 0, a month with no day on the scheme opens and closes at 0, a month that
/// forfeited or paid hours says how many, the four exit columns come together, and a tracked month always
/// carries its stretches text, so an auditor can read why a later change to the history stopped the month.
/// A raw record (an export that tracks no flex) has none of the new columns. Every refusal below is
/// SQLSTATE <c>23514</c> on the named constraint; every valid shape is also proved accepted, so a CHECK
/// that refuses too much fails here too. Dates are the ones REF:187 names: Tuesday 30 June 2026 (June's last
/// day), Tuesday 9 June 2026 (mid-month), and the two last days a hand-written month length gets wrong
/// (29 February 2028, 31 December 2026).</para>
///
/// <para><b>Spec.</b> REF:186-187 (the columns and the CHECK), AC-2.4, the brief's contract list, ruling R-D53 Ruling 1
/// (<c>EXCEPTION</c> joined the vocabulary with TASK-15060; S150 W2e-7, R-D73), TASK-15040's declared deviations accepted at R-D56
/// (the five non-negative hour columns, the <c>IS NOT NULL</c> guards inside the paired CHECK, the
/// month's last day computed as the first of the next month minus one day).</para>
///
/// <para><b>Kind F, CI-pending (Docker, cannot run locally).</b> Red conditions, common to every fact: on master
/// the insert names <c>flex_cap_state</c> (and the other new columns), which do not exist, so Postgres answers
/// <c>42703 undefined_column</c> and <c>Assert.Equal("23514", ex.SqlState)</c> fails with <c>"42703"</c> (a refusal
/// fact), or the insert throws before <c>Assert.Equal(1, rows)</c> (an acceptance fact). After the columns exist, each
/// fact names below the CHECK edit that turns it red. M-25 (CI-M2) drops the <c>LEAVER</c>-closing clause in both
/// places; its one unique red is <see cref="LeaverWithNonZeroClosing_RefusedByCheck"/>.</para>
/// </summary>
[Trait("Category", "Docker")]
public sealed class PayrollExportRecordCheckTests : IClassFixture<PayrollExportRecordCheckTests.Db>
{
    private const string PairedCheck = "payroll_export_records_balances_paired";

    /// <summary>One Postgres container for the class: a fresh (employee, month) per insert keeps the facts apart.</summary>
    public sealed class Db : IAsyncLifetime
    {
        internal TestFixtures.DockerHarness Harness { get; private set; } = null!;
        public async Task InitializeAsync()
        {
            Harness = await TestFixtures.DockerHarness.StartAsync();
            await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(Harness.ConnectionString);
        }
        public async Task DisposeAsync() => await Harness.DisposeAsync();
    }

    private readonly Db _db;
    private static int _row;

    public PayrollExportRecordCheckTests(Db db) => _db = db;

    /// <summary>A record as the columns hold it. The defaults are a valid ledger record of June 2026 (NO_CAP_CONFIGURED, one-run stretches).</summary>
    private sealed record Row(
        int Year = 2026, int Month = 6,
        decimal? Opening = 0m, decimal? Closing = 0m, string? Provenance = "CHAINED",
        string? State = "NO_CAP_CONFIGURED", decimal? Removed = 0m,
        string? ExitKind = null, DateOnly? ExitDate = null, decimal? ExitForfeited = null, decimal? ExitDeficit = null,
        decimal? Breach = null, decimal? DailyExcess = 0m, string? Stretches = "2026-06-01..2026-07-01 ON")
    {
        /// <summary>A raw record: the three balances and the nine flex columns all NULL.</summary>
        public static Row Raw() => new(Opening: null, Closing: null, Provenance: null, State: null, Removed: null,
            DailyExcess: null, Stretches: null);

        /// <summary>The same month with the whole exit quartet set (kind, date, the two sums).</summary>
        public Row Exit(string kind, DateOnly date, decimal forfeited = 0m, decimal deficit = 0m) =>
            this with { ExitKind = kind, ExitDate = date, ExitForfeited = forfeited, ExitDeficit = deficit };
    }

    private const string InsertSql =
        """
        INSERT INTO payroll_export_records
            (export_id, employee_id, year, month, original_lines, current_effective_lines, content_hash,
             opening_balance, closing_balance, balance_provenance,
             flex_cap_state, flex_cap_removed_hours, flex_exit_kind, flex_exit_date,
             flex_exit_forfeited_hours, flex_exit_deficit_hours, flex_minus_cap_breach_hours,
             flex_daily_cap_excess_hours, flex_membership_stretches)
        VALUES
            (gen_random_uuid(), @emp, @year, @month, '[]'::jsonb, '[]'::jsonb, 'hash',
             @opening, @closing, @prov,
             @state, @removed, @exitKind, @exitDate,
             @forfeited, @deficit, @breach,
             @daily, @stretches)
        """;

    private async Task<int> InsertAsync(Row r)
    {
        var n = Interlocked.Increment(ref _row);
        await using var conn = new NpgsqlConnection(_db.Harness.ConnectionString);
        await conn.OpenAsync();
#pragma warning disable CA2100 // constant SQL, values travel as parameters
        await using var cmd = new NpgsqlCommand(InsertSql, conn);
#pragma warning restore CA2100
        cmd.Parameters.AddWithValue("emp", "emp_s150_chk_" + n);
        cmd.Parameters.AddWithValue("year", r.Year);
        cmd.Parameters.AddWithValue("month", r.Month);
        Add(cmd, "opening", NpgsqlDbType.Numeric, r.Opening);
        Add(cmd, "closing", NpgsqlDbType.Numeric, r.Closing);
        Add(cmd, "prov", NpgsqlDbType.Text, r.Provenance);
        Add(cmd, "state", NpgsqlDbType.Text, r.State);
        Add(cmd, "removed", NpgsqlDbType.Numeric, r.Removed);
        Add(cmd, "exitKind", NpgsqlDbType.Text, r.ExitKind);
        Add(cmd, "exitDate", NpgsqlDbType.Date, r.ExitDate);
        Add(cmd, "forfeited", NpgsqlDbType.Numeric, r.ExitForfeited);
        Add(cmd, "deficit", NpgsqlDbType.Numeric, r.ExitDeficit);
        Add(cmd, "breach", NpgsqlDbType.Numeric, r.Breach);
        Add(cmd, "daily", NpgsqlDbType.Numeric, r.DailyExcess);
        Add(cmd, "stretches", NpgsqlDbType.Text, r.Stretches);
        return await cmd.ExecuteNonQueryAsync();
    }

    private static void Add(NpgsqlCommand cmd, string name, NpgsqlDbType type, object? value) =>
        cmd.Parameters.Add(new NpgsqlParameter(name, type) { Value = value ?? DBNull.Value });

    private async Task AssertAcceptedAsync(Row r) => Assert.Equal(1, await InsertAsync(r));

    private async Task AssertRefusedAsync(Row r, string constraint = PairedCheck)
    {
        var ex = await Assert.ThrowsAsync<PostgresException>(() => InsertAsync(r));
        Assert.Equal("23514", ex.SqlState);
        Assert.Equal(constraint, ex.ConstraintName);
    }

    private static string Stretches(int year, int month) =>
        FlexLedgerSeed.DefaultStretches(new DateOnly(year, month, 1));

    // ------------------------------------------------------------------ every valid shape is accepted

    /// <summary>
    /// <b>Kind F, CI-pending.</b> A raw record (the three balances and the nine flex columns all NULL) is accepted:
    /// the first branch of the CHECK (REF:187, "all null on a raw record").
    /// <para><b>Red conditions.</b> Master: <c>42703</c> at the insert. After: a CHECK whose raw branch forgets one of the
    /// nine columns is not this fact's red (it would refuse only a raw record that sets it), but a CHECK that requires
    /// any of them on every row refuses this one (<c>23514</c>).</para>
    /// </summary>
    [Fact]
    public async Task RawRecord_AllNineFlexColumnsNull_Accepted() => await AssertAcceptedAsync(Row.Raw());

    /// <summary>
    /// <b>Kind F, CI-pending.</b> A ledger record <c>NO_CAP_CONFIGURED</c> with the one-run stretches text, no exit,
    /// removed hours 0 and no minus-cap measurement: accepted (REF:187, the valid ledger shape).
    /// <para><b>Red conditions.</b> Master: <c>42703</c>. After: a CHECK that requires a non-null minus-cap breach, an
    /// exit, or removed hours above 0 for every ledger record refuses it (<c>23514</c>).</para>
    /// </summary>
    [Fact]
    public async Task LedgerRecord_NoCapConfigured_OneRunStretches_Accepted() => await AssertAcceptedAsync(new Row());

    /// <summary>
    /// <b>Kind F, CI-pending.</b> A ledger record <c>WITHIN_CAP</c> with a measured minus-cap breach of 0: accepted.
    /// <para><b>Red conditions.</b> Master: <c>42703</c>. After: <c>WITHIN_CAP</c> missing from the vocabulary, or a
    /// breach of 0 refused by the non-negative CHECK written as <c>&gt; 0</c> (<c>23514</c>).</para>
    /// </summary>
    [Fact]
    public async Task LedgerRecord_WithinCap_Accepted() =>
        await AssertAcceptedAsync(new Row(State: "WITHIN_CAP", Opening: 12.5m, Closing: 14m, Breach: 0m));

    /// <summary>
    /// <b>Kind F, CI-pending.</b> A <c>LEAVER</c> record with closing 0 and the whole exit quartet set is accepted.
    /// <para><b>Red conditions.</b> Master: <c>42703</c>. After: a LEAVER clause written as "closing is non-zero"
    /// refuses it (<c>23514</c>).</para>
    /// </summary>
    [Fact]
    public async Task LedgerRecord_LeaverWithClosingZero_Accepted() =>
        await AssertAcceptedAsync(new Row(Opening: 4m, Closing: 0m).Exit("LEAVER", new DateOnly(2026, 6, 12), forfeited: 4m));

    /// <summary>
    /// <b>Kind F, CI-pending.</b> An <c>OFF_SCHEME</c> record with opening 0 and closing 0 is accepted.
    /// <para><b>Red conditions.</b> Master: <c>42703</c>. After: <c>OFF_SCHEME</c> missing from the vocabulary, or the
    /// clause written to refuse a 0 balance (<c>23514</c>).</para>
    /// </summary>
    [Fact]
    public async Task LedgerRecord_OffScheme_ZeroZero_Accepted() =>
        await AssertAcceptedAsync(new Row(State: "OFF_SCHEME", Opening: 0m, Closing: 0m));

    // ------------------------------------------------------------------ the leaver

    /// <summary>
    /// <b>Kind F, CI-pending. M-25's fact.</b> A ledger record with <c>flex_exit_kind = 'LEAVER'</c> and closing
    /// <b>+2.50</b> is refused (REF:187: closing is 0 for <c>LEAVER</c>; AC-2.4). Nothing else in this class, and no
    /// other CI-M2 mutation's list, refuses a record on the <c>LEAVER</c> clause: the other exit facts use
    /// <c>LEFT_SCHEME</c> or <c>OFF_SCHEME</c>, so this is M-25's unique red.
    /// <para><b>Red conditions.</b> Master: <c>42703</c> at the insert (the exit columns do not exist), so
    /// <c>Assert.Equal("23514", ex.SqlState)</c> fails with <c>"42703"</c>. After: M-25 (the <c>LEAVER</c>-closing
    /// clause dropped in both places) lets the row in, so <c>Assert.ThrowsAsync</c> fails with "no exception".</para>
    /// </summary>
    [Fact]
    public async Task LeaverWithNonZeroClosing_RefusedByCheck() =>
        await AssertRefusedAsync(new Row(Opening: 2.50m, Closing: 2.50m).Exit("LEAVER", new DateOnly(2026, 6, 12), forfeited: 0m));

    // ------------------------------------------------------------------ the scheme exit

    /// <summary>
    /// <b>Kind F, CI-pending.</b> A <c>LEFT_SCHEME</c> exit dated the record month's last day with a non-zero closing
    /// (+2.50) is refused, for a 30-day month (Tuesday 30 June 2026), a leap-year February (Tuesday 29 February 2028) and
    /// a 31-day December (31 December 2026): the month's last day is computed, not assumed (R-D56: first of the next
    /// month, minus one day). With closing 0 the same record is accepted (next fact).
    /// <para><b>Red conditions.</b> Master: <c>42703</c>. After: the clause dropped; a last day hard-coded to 30 or 28
    /// accepts the 31 December and 29 February rows; an interval written without the carry into the next year
    /// breaks the December row.</para>
    /// </summary>
    [Theory]
    [InlineData(2026, 6, "2026-06-30")]
    [InlineData(2028, 2, "2028-02-29")]
    [InlineData(2026, 12, "2026-12-31")]
    public async Task LeftScheme_OnTheLastDay_WithNonZeroClosing_RefusedByCheck(int year, int month, string exitDate) =>
        await AssertRefusedAsync(new Row(Year: year, Month: month, Opening: 2.50m, Closing: 2.50m, Stretches: Stretches(year, month))
            .Exit("LEFT_SCHEME", DateOnly.Parse(exitDate), forfeited: 0m));

    /// <summary>
    /// <b>Kind F, CI-pending.</b> A last-day <c>LEFT_SCHEME</c> record with closing 0 is accepted (REF:187: closing is 0
    /// for a scheme exit on the last day), for the same three month ends.
    /// <para><b>Red conditions.</b> Master: <c>42703</c>. After: the clause written to refuse a last-day exit whatever the
    /// closing (<c>23514</c>).</para>
    /// </summary>
    [Theory]
    [InlineData(2026, 6, "2026-06-30")]
    [InlineData(2028, 2, "2028-02-29")]
    [InlineData(2026, 12, "2026-12-31")]
    public async Task LeftScheme_OnTheLastDay_WithClosingZero_Accepted(int year, int month, string exitDate) =>
        await AssertAcceptedAsync(new Row(Year: year, Month: month, Opening: 2.50m, Closing: 0m, Stretches: Stretches(year, month))
            .Exit("LEFT_SCHEME", DateOnly.Parse(exitDate), forfeited: 2.50m));

    /// <summary>
    /// <b>Kind F, CI-pending.</b> A mid-month <c>LEFT_SCHEME</c> (Tuesday 9 June 2026) with closing <b>+5.00</b> is
    /// accepted: a later stretch of the month earned it (AC-2.6). Likewise 28 February 2028, the day before a leap
    /// year's last day.
    /// <para><b>Red conditions.</b> Master: <c>42703</c>. After: the clause applied to every <c>LEFT_SCHEME</c>
    /// regardless of its date (<c>23514</c>), or a last day computed as 28 February in a leap year (refuses the 28 February row).</para>
    /// </summary>
    [Theory]
    [InlineData(2026, 6, "2026-06-09")]
    [InlineData(2028, 2, "2028-02-28")]
    public async Task LeftScheme_MidMonth_WithNonZeroClosing_Accepted(int year, int month, string exitDate) =>
        await AssertAcceptedAsync(new Row(Year: year, Month: month, Opening: 0m, Closing: 5.00m, Stretches: Stretches(year, month))
            .Exit("LEFT_SCHEME", DateOnly.Parse(exitDate), forfeited: 0m));

    // ------------------------------------------------------------------ OFF_SCHEME

    /// <summary>
    /// <b>Kind F, CI-pending.</b> An <c>OFF_SCHEME</c> record with a non-zero balance is refused: opening +1.00 with
    /// closing 0, and opening 0 with closing +1.00 (REF:187: OFF_SCHEME implies opening = closing = 0).
    /// <para><b>Red conditions.</b> Master: <c>42703</c>. After: the clause dropped, or checking only one of the two
    /// balances (the other row is accepted).</para>
    /// </summary>
    [Theory]
    [InlineData(1.00, 0.0)]
    [InlineData(0.0, 1.00)]
    public async Task OffScheme_WithNonZeroBalance_RefusedByCheck(double opening, double closing) =>
        await AssertRefusedAsync(new Row(State: "OFF_SCHEME", Opening: (decimal)opening, Closing: (decimal)closing));

    // ------------------------------------------------------------------ stretches and cap state on a ledger record

    /// <summary>
    /// <b>Kind F, CI-pending.</b> A ledger record without its stretches text (NULL) is refused (REF:187 and C3-R1: a ledger
    /// record has its stretches set). An empty text is refused too: it names no stretch, so it cannot tell an auditor
    /// why a month was refused.
    /// <para><b>Red conditions.</b> Master: <c>42703</c>. After: the stretches clause dropped (NULL accepted), or
    /// written as <c>IS NOT NULL</c> only (the empty text is accepted), or left without the <c>IS NOT NULL</c> guard so the
    /// clause evaluates to NULL and Postgres passes it.</para>
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task LedgerRecord_WithoutStretches_RefusedByCheck(string? stretches) =>
        await AssertRefusedAsync(new Row(Stretches: stretches));

    /// <summary>
    /// <b>Kind F, CI-pending.</b> A ledger record without a cap state is refused (REF:187: on a ledger record the state is
    /// set). TASK-15040 declared the <c>IS NOT NULL</c> guard inside the CHECK: <c>NULL IN (...)</c> is NULL, which
    /// Postgres treats as passing, so without the guard this row would be accepted.
    /// <para><b>Red conditions.</b> Master: <c>42703</c>. After: the <c>IS NOT NULL</c> guard removed (the row is accepted).</para>
    /// </summary>
    [Fact]
    public async Task LedgerRecord_WithoutCapState_RefusedByCheck() =>
        await AssertRefusedAsync(new Row(State: null));

    // ------------------------------------------------------------------ a raw record with any one new column

    /// <summary>
    /// <b>Kind F, CI-pending.</b> A raw record (the three balances NULL) with any ONE of the nine flex columns set is
    /// refused: one row per column (REF:187: all null on a raw record).
    /// <para><b>Red conditions.</b> Master: <c>42703</c>. After: the raw branch of the CHECK missing the named column
    /// (that row is accepted).</para>
    /// </summary>
    [Theory]
    [InlineData("flex_cap_state")]
    [InlineData("flex_cap_removed_hours")]
    [InlineData("flex_exit_kind")]
    [InlineData("flex_exit_date")]
    [InlineData("flex_exit_forfeited_hours")]
    [InlineData("flex_exit_deficit_hours")]
    [InlineData("flex_minus_cap_breach_hours")]
    [InlineData("flex_daily_cap_excess_hours")]
    [InlineData("flex_membership_stretches")]
    public async Task RawRecord_WithOneNewColumnSet_RefusedByCheck(string column)
    {
        var raw = Row.Raw();
        var row = column switch
        {
            "flex_cap_state" => raw with { State = "WITHIN_CAP" },
            "flex_cap_removed_hours" => raw with { Removed = 1.00m },
            "flex_exit_kind" => raw with { ExitKind = "LEAVER" },
            "flex_exit_date" => raw with { ExitDate = new DateOnly(2026, 6, 12) },
            "flex_exit_forfeited_hours" => raw with { ExitForfeited = 1.00m },
            "flex_exit_deficit_hours" => raw with { ExitDeficit = 1.00m },
            "flex_minus_cap_breach_hours" => raw with { Breach = 1.00m },
            "flex_daily_cap_excess_hours" => raw with { DailyExcess = 1.00m },
            "flex_membership_stretches" => raw with { Stretches = "2026-06-01..2026-07-01 ON" },
            _ => throw new ArgumentOutOfRangeException(nameof(column)),
        };
        await AssertRefusedAsync(row);
    }

    // ------------------------------------------------------------------ FORFEITED / PAID_1_1 imply removed hours

    /// <summary>
    /// <b>Kind F, CI-pending.</b> A <c>FORFEITED</c> or <c>PAID_1_1</c> record with removed hours 0 or NULL is refused
    /// (REF:187: those states imply removed hours &gt; 0). The NULL rows are refused by the ledger branch's not-null
    /// requirement on removed hours (R-5a-132 item 1), which replaced TASK-15040's <c>COALESCE</c>.
    /// <para><b>Red conditions.</b> Master: <c>42703</c>. After: the clause dropped, written as <c>&gt;= 0</c> (the 0 row is
    /// accepted), or, for the NULL rows, with the not-null requirement dropped (the row is accepted: <c>NULL &gt; 0</c> passes).</para>
    /// </summary>
    [Theory]
    [InlineData("FORFEITED", "0")]
    [InlineData("FORFEITED", null)]
    [InlineData("PAID_1_1", "0")]
    [InlineData("PAID_1_1", null)]
    public async Task ForfeitedOrPaid_WithRemovedHoursZeroOrNull_RefusedByCheck(string state, string? removed) =>
        await AssertRefusedAsync(new Row(State: state, Removed: removed is null ? null : decimal.Parse(removed, System.Globalization.CultureInfo.InvariantCulture)));

    /// <summary>
    /// <b>Kind F, CI-pending.</b> A <c>FORFEITED</c> or <c>PAID_1_1</c> record with removed hours <b>3.00</b> is accepted.
    /// <para><b>Red conditions.</b> Master: <c>42703</c>. After: a vocabulary missing <c>PAID_1_1</c> or <c>FORFEITED</c>
    /// (<c>23514</c>), or the clause refusing any positive value.</para>
    /// </summary>
    [Theory]
    [InlineData("FORFEITED")]
    [InlineData("PAID_1_1")]
    public async Task ForfeitedOrPaid_WithRemovedHours3_Accepted(string state) =>
        await AssertAcceptedAsync(new Row(State: state, Removed: 3.00m));

    // ------------------------------------------------------------------ the exit quartet comes together

    /// <summary>
    /// <b>Kind F, CI-pending.</b> A partly set exit quartet is refused (REF:187: the exit kind, date and two sums are all
    /// NULL or all set): the kind without the date, the date without the sums, the kind and date without the sums, the
    /// sums without the kind, and one sum alone.
    /// <para><b>Red conditions.</b> Master: <c>42703</c>. After: the <c>num_nonnulls</c> clause dropped or loosened (the
    /// partial row is accepted).</para>
    /// </summary>
    [Theory]
    [InlineData("KindOnly")]
    [InlineData("DateOnly")]
    [InlineData("KindAndDate")]
    [InlineData("SumsOnly")]
    [InlineData("OneSumOnly")]
    public async Task ExitQuartet_PartlySet_RefusedByCheck(string shape)
    {
        var date = new DateOnly(2026, 6, 9);
        var row = shape switch
        {
            "KindOnly" => new Row(Closing: 5m) with { ExitKind = "LEFT_SCHEME" },
            "DateOnly" => new Row(Closing: 5m) with { ExitDate = date },
            "KindAndDate" => new Row(Closing: 5m) with { ExitKind = "LEFT_SCHEME", ExitDate = date },
            "SumsOnly" => new Row(Closing: 5m) with { ExitForfeited = 0m, ExitDeficit = 0m },
            "OneSumOnly" => new Row(Closing: 5m) with { ExitKind = "LEFT_SCHEME", ExitDate = date, ExitForfeited = 0m },
            _ => throw new ArgumentOutOfRangeException(nameof(shape)),
        };
        await AssertRefusedAsync(row);
    }

    // ------------------------------------------------------------------ the vocabulary

    /// <summary>
    /// <b>Kind F, CI-pending.</b> A cap state outside the vocabulary is refused: <c>PAYOUT</c> (the old name of the 1:1
    /// action, never a cap state) and a lower-case spelling.
    /// <para><b>Red conditions.</b> Master: <c>42703</c>. After: the state list dropped, or compared case-insensitively.</para>
    /// </summary>
    [Theory]
    [InlineData("PAYOUT")]
    [InlineData("within_cap")]
    public async Task CapState_OutsideTheVocabulary_RefusedByCheck(string state) =>
        await AssertRefusedAsync(new Row(State: state, Removed: 3.00m));

    /// <summary>
    /// <b>Kind F, CI-pending. S150 R-D53 Ruling 1, W2e-7, R-D73: the reversal of the fact once named
    /// <c>ExceptionCapState_IsRefused_UntilTheExceptionWorkAddsIt</c>.</b> A ledger record with
    /// <c>flex_cap_state = 'EXCEPTION'</c>, otherwise valid (removed hours 0), is accepted: the manager's flex-cap exception
    /// (ADR-043 D6) adds the sixth state to the vocabulary, in both places the CHECK is written.
    /// <para><b>Red conditions.</b> At <c>bac5e7bb</c> the vocabulary lists five states, so the insert is refused with 23514 on
    /// <c>payroll_export_records_balances_paired</c> and the row count assertion never runs. A vocabulary that lost the state
    /// again fails the same way.</para>
    /// </summary>
    [Fact]
    public async Task ExceptionCapState_IsAccepted() =>
        await AssertAcceptedAsync(new Row(State: "EXCEPTION"));

    /// <summary>
    /// <b>Kind F, CI-pending. S150 R-D53 Ruling 1, W2e-7, R-D73 (owner answer OQ-W2e-1 = (b)).</b> A record with
    /// <c>flex_cap_state = 'EXCEPTION'</c> and removed hours <b>3.00</b> is accepted: only the month-end test honours an
    /// exception, so an earlier test of the month, just before an exit, may have removed hours while the month-end test
    /// says <c>EXCEPTION</c>. There is no "an exception removes nothing" clause.
    /// <para><b>Red conditions.</b> At <c>bac5e7bb</c> the state is outside the vocabulary (23514). A clause forcing removed
    /// hours to 0 under <c>EXCEPTION</c> (the struck W2e-5) fails the acceptance.</para>
    /// </summary>
    [Fact]
    public async Task ExceptionCapState_WithRemovedHoursAboveZero_IsAccepted() =>
        await AssertAcceptedAsync(new Row(State: "EXCEPTION", Removed: 3.00m));

    /// <summary>
    /// <b>Kind F, CI-pending.</b> An exit kind outside the vocabulary is refused (<c>QUIT</c>), with the quartet complete.
    /// <para><b>Red conditions.</b> Master: <c>42703</c>. After: the kind list dropped (the row is accepted).</para>
    /// </summary>
    [Fact]
    public async Task ExitKind_OutsideTheVocabulary_RefusedByCheck() =>
        await AssertRefusedAsync(new Row(Closing: 5m).Exit("QUIT", new DateOnly(2026, 6, 9)));

    // ------------------------------------------------------------------ the five non-negative hour columns (R-D56)

    /// <summary>
    /// <b>Kind F, CI-pending.</b> Each of the five hour columns refuses a negative value on its own column CHECK
    /// (SQLSTATE 23514, constraint <c>payroll_export_records_&lt;column&gt;_check</c>) and accepts 0. TASK-15040 declared
    /// these five <c>&gt;= 0</c> checks (REF:186 defines the exit sums as non-negative; the others follow from their formulas).
    /// <para><b>Red conditions.</b> Master: <c>42703</c>. After: the column's CHECK dropped (the negative row is accepted)
    /// or written as <c>&gt; 0</c> (the zero row is refused).</para>
    /// </summary>
    [Theory]
    [InlineData("flex_cap_removed_hours")]
    [InlineData("flex_exit_forfeited_hours")]
    [InlineData("flex_exit_deficit_hours")]
    [InlineData("flex_minus_cap_breach_hours")]
    [InlineData("flex_daily_cap_excess_hours")]
    public async Task HourColumn_NegativeIsRefused_ZeroIsAccepted(string column)
    {
        // A ledger record that is otherwise valid; the exit quartet is complete (mid-month LEFT_SCHEME, closing 5) so each exit sum can be set.
        Row With(decimal v) => column switch
        {
            "flex_cap_removed_hours" => new Row(Removed: v),
            "flex_exit_forfeited_hours" => new Row(Closing: 5m).Exit("LEFT_SCHEME", new DateOnly(2026, 6, 9), forfeited: v),
            "flex_exit_deficit_hours" => new Row(Closing: 5m).Exit("LEFT_SCHEME", new DateOnly(2026, 6, 9), deficit: v),
            "flex_minus_cap_breach_hours" => new Row(Breach: v),
            "flex_daily_cap_excess_hours" => new Row(DailyExcess: v),
            _ => throw new ArgumentOutOfRangeException(nameof(column)),
        };

        await AssertAcceptedAsync(With(0m));
        await AssertRefusedAsync(With(-0.01m), "payroll_export_records_" + column + "_check");
    }

    // ------------------------------------------------------------------ S150 5a cycle 2 (R-5a-132): the clauses the engine's guarantees became

    /// <summary>
    /// <b>Kind F, CI-pending. R-5a-132 item 1.</b> A ledger record refuses a NULL removed-hours figure and a NULL
    /// daily-excess figure: a tracked month always has both, 0 when nothing was removed or excluded. The bordering accepted
    /// rows are 0 and 0 (<see cref="LedgerRecord_NoCapConfigured_OneRunStretches_Accepted"/>) and a positive pair.
    /// <para><b>Red conditions.</b> Master: <c>42703</c>. After: the <c>IS NOT NULL</c> line dropped (the NULL row is
    /// accepted: with <c>NO_CAP_CONFIGURED</c> nothing else looks at the figure).</para>
    /// </summary>
    [Theory]
    [InlineData("removed")]
    [InlineData("dailyExcess")]
    public async Task LedgerRecord_WithNullRemovedOrDailyExcess_RefusedByCheck(string which)
    {
        await AssertRefusedAsync(which == "removed" ? new Row(Removed: null) : new Row(DailyExcess: null));
        await AssertAcceptedAsync(new Row(Removed: 1.50m, DailyExcess: 2.25m)); // borders the clause: both set and positive
    }

    /// <summary>
    /// <b>Kind F, CI-pending. R-5a-132 item 2a.</b> An exit dated outside the record's own month is refused: the day
    /// before the month, the day after it, and the same day the year before (for a <c>LEFT_SCHEME</c> with closing 5, and
    /// for a <c>LEAVER</c> with closing 0, so the refusal is the date's and not the closing's). The month's first day and its
    /// last day (with closing 0) are accepted.
    /// <para><b>Red conditions.</b> Master: <c>42703</c>. After: the <c>BETWEEN</c> clause dropped (every refused row is
    /// accepted), or bounded on one side only (the day-before or day-after row is accepted).</para>
    /// </summary>
    [Theory]
    [InlineData("2026-05-31")]
    [InlineData("2026-07-01")]
    [InlineData("2025-06-09")]
    public async Task ExitDate_OutsideTheRecordsMonth_RefusedByCheck(string date)
    {
        var d = DateOnly.Parse(date);
        await AssertRefusedAsync(new Row(Closing: 5m).Exit("LEFT_SCHEME", d));
        await AssertRefusedAsync(new Row(Closing: 0m).Exit("LEAVER", d));
        await AssertAcceptedAsync(new Row(Closing: 5m).Exit("LEFT_SCHEME", new DateOnly(2026, 6, 1)));   // the first day
        await AssertAcceptedAsync(new Row(Opening: 2.5m, Closing: 0m).Exit("LEFT_SCHEME", new DateOnly(2026, 6, 30), forfeited: 2.5m)); // the last day
    }

    /// <summary>
    /// <b>Kind F, CI-pending. R-5a-132 item 2b.</b> An <c>OFF_SCHEME</c> month has no exit, removes no hours and excludes no
    /// daily hours: a complete exit quartet, removed hours 1.00 and daily excess 1.00 are each refused (opening and closing
    /// 0 throughout, so the refusal is the new part of the clause, not the balances). <c>OFF_SCHEME</c> with 0, 0 and no exit
    /// is accepted (<see cref="LedgerRecord_OffScheme_ZeroZero_Accepted"/>).
    /// <para><b>Red conditions.</b> Master: <c>42703</c>. After: the clause cut back to opening = closing = 0 (all three rows
    /// are accepted).</para>
    /// </summary>
    [Theory]
    [InlineData("exit")]
    [InlineData("removed")]
    [InlineData("dailyExcess")]
    public async Task OffScheme_WithAnExitOrRemovedOrExcludedHours_RefusedByCheck(string what)
    {
        var off = new Row(State: "OFF_SCHEME", Opening: 0m, Closing: 0m);
        var row = what switch
        {
            "exit" => off.Exit("LEFT_SCHEME", new DateOnly(2026, 6, 9)),
            "removed" => off with { Removed = 1.00m },
            _ => off with { DailyExcess = 1.00m },
        };
        await AssertRefusedAsync(row);
    }

    /// <summary>
    /// <b>Kind F, CI-pending. R-5a-132 item 2c.</b> No minus-cap breach is recorded when the month ends in an exit: a
    /// <c>LEAVER</c> with a breach (0 and 1.50) and a <c>LEFT_SCHEME</c> dated the month's last day with a breach (0) are
    /// refused. Bordering rows accepted: a mid-month <c>LEFT_SCHEME</c> with breach 3.00 (a later stretch is tested at month
    /// end), a month with no exit and breach 0 or 2.00, and a <c>LEAVER</c> with the breach NULL.
    /// <para><b>Red conditions.</b> Master: <c>42703</c>. After: the clause dropped (every refused row is accepted), written
    /// for <c>LEAVER</c> only (the last-day row is accepted) or for every exit (the mid-month row is refused).</para>
    /// </summary>
    [Fact]
    public async Task Breach_WhenTheMonthEndsInAnExit_RefusedByCheck_ElseAccepted()
    {
        var leaver = new Row(Closing: 0m).Exit("LEAVER", new DateOnly(2026, 6, 12));
        await AssertRefusedAsync(leaver with { Breach = 0m });
        await AssertRefusedAsync(leaver with { Breach = 1.50m });
        await AssertRefusedAsync(new Row(Opening: 2.5m, Closing: 0m).Exit("LEFT_SCHEME", new DateOnly(2026, 6, 30), forfeited: 2.5m) with { Breach = 0m });

        await AssertAcceptedAsync(leaver);                                                                           // breach NULL
        await AssertAcceptedAsync(new Row(Closing: 5m).Exit("LEFT_SCHEME", new DateOnly(2026, 6, 9)) with { Breach = 3.00m });
        await AssertAcceptedAsync(new Row(Breach: 0m));
        await AssertAcceptedAsync(new Row(Breach: 2.00m));
    }

    /// <summary>
    /// <b>Kind F, CI-pending. R-5a-132 item 2d.</b> The stretches text must be one or more
    /// <c>yyyy-MM-dd..yyyy-MM-dd ON|OFF</c> runs joined by a semicolon and one space, nothing before or after. Refused: NULL
    /// (the case the probe caught: <c>NULL ~ pattern</c> is NULL and a NULL clause passes a CHECK), a trailing separator, a
    /// leading space, a trailing space, a trailing newline, two spaces before the state, a lower-case state, a join without
    /// the space, slash dates, free text, a single date with no range, a lone space. Accepted: two runs, a run of one day
    /// written <c>d..d</c> between two others, and an <c>OFF</c> run.
    /// <para><b>Red conditions.</b> Master: <c>42703</c>. After: the regular expression dropped or unanchored (the shape
    /// rows are accepted), or the <c>IS NOT NULL</c> guard before it dropped (the NULL row is accepted).</para>
    /// </summary>
    [Fact]
    public async Task Stretches_MustMatchTheFormat_NullAndMalformedRefused_WellFormedAccepted()
    {
        foreach (var bad in new string?[]
        {
            null,
            "2026-06-01..2026-07-01 ON; ",
            " 2026-06-01..2026-07-01 ON",
            "2026-06-01..2026-07-01 ON ",
            "2026-06-01..2026-07-01 ON\n",
            "2026-06-01..2026-07-01  ON",
            "2026-06-01..2026-07-01 on",
            "2026-06-01..2026-06-09 ON;2026-06-10..2026-07-01 OFF",
            "2026/06/01..2026/07/01 ON",
            "on the scheme all month",
            "2026-06-01 ON",
            " ",
        })
        {
            await AssertRefusedAsync(new Row(Stretches: bad));
        }

        await AssertAcceptedAsync(new Row(Stretches: "2026-06-01..2026-06-09 ON; 2026-06-10..2026-07-01 OFF"));
        await AssertAcceptedAsync(new Row(Stretches: "2026-06-01..2026-06-08 ON; 2026-06-09..2026-06-09 OFF; 2026-06-10..2026-07-01 ON"));
        await AssertAcceptedAsync(new Row(Stretches: "2026-06-01..2026-07-01 OFF"));
    }
}

/// <summary>
/// S150 / TASK-15040-T (REF:187; PLAN-s150.md:210's two places) — the paired CHECK's text is the same in the two places
/// <c>init.sql</c> carries it. Local fact (reads <c>init.sql</c> as text), kind R.
///
/// <para><b>Plain language.</b> The CHECK is written twice: in the table's CREATE and in the S146 upgrade segment (which
/// drops and re-adds it, and runs last on a fresh database, so the segment's copy is the one in force). If a later
/// edit changes one place only, a database built fresh and one upgraded in place would refuse different records.
/// <c>HarnessDdlMatchesInitSqlTests</c> compares the harness copy with the fresh database, i.e. with the segment's copy
/// only, so it does not see the CREATE's copy drift; this fact does. No fact of this kind existed
/// (<c>PayrollExportBalancesSchemaTests</c> tests behaviour, not text).</para>
///
/// <para><b>Red conditions.</b> A later edit of one place only (a vocabulary value, a clause, a column) makes the two
/// bodies differ after whitespace is collapsed; a CHECK renamed in one place leaves one of the two extractors without
/// a match and the fact fails on that assertion.</para>
/// </summary>
public sealed class PayrollExportRecordCheckInitSqlTextTests
{
    [Fact]
    public void The_paired_CHECK_reads_the_same_in_the_CREATE_and_in_the_segment()
    {
        var sql = CanonicalInitSql.Read();

        // The CREATE's "CONSTRAINT <name> CHECK (" (not preceded by ADD) and the segment's "ADD CONSTRAINT <name> CHECK (".
        var create = Regex.Matches(sql, @"(?<!ADD\s+)CONSTRAINT\s+payroll_export_records_balances_paired\s+CHECK\s*\(");
        var segment = Regex.Matches(sql, @"ADD\s+CONSTRAINT\s+payroll_export_records_balances_paired\s+CHECK\s*\(");
        Assert.Single(create);
        Assert.Single(segment);

        var a = Body(sql, create[0]);
        var b = Body(sql, segment[0]);
        Assert.Contains("num_nonnulls", a); // the extraction found the CHECK body, not an empty or partial span
        Assert.Equal(a, b);
    }

    // The text between the CHECK's opening parenthesis and its matching close, whitespace collapsed.
    private static string Body(string sql, Match start)
    {
        var depth = 1;
        var i = start.Index + start.Length;
        var from = i;
        for (; i < sql.Length && depth > 0; i++)
        {
            if (sql[i] == '(') depth++;
            else if (sql[i] == ')') depth--;
        }
        Assert.Equal(0, depth);
        return Regex.Replace(sql[from..(i - 1)], @"\s+", " ").Trim();
    }
}
