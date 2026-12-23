using Microsoft.Extensions.Logging;
using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.Tests.Regression.Hosting;
using StatsTid.Tests.Regression.Segmentation;
using Fx = StatsTid.Tests.Regression.Settlement.SettlementEmitterFixture;

namespace StatsTid.Tests.Regression.Settlement;

/// <summary>
/// S153 / TASK-15314 (REF P-10, P-10b, P-10c; plan C1, C8) — payouts waiting for a pay code, on the injected
/// clock. The clock is years away from the database's <c>NOW()</c>, so a stored time or a "due" check that uses
/// the database clock fails here. GATE: the emitter takes a <see cref="TimeProvider"/> and the inbox has
/// <c>next_attempt_at</c> and <c>missing_pay_code</c>.
/// </summary>
[Trait("Category", "Docker")]
public sealed class SettlementPayoutWaitingGateTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Start = new(2031, 3, 3, 9, 0, 0, TimeSpan.Zero);
    private const string AddedCode = "SLS_TBD_S153";

    private readonly MutableClock _clock = new() { Now = Start };
    private readonly ErrorLog _log = new();
    private TestFixtures.DockerHarness _harness = null!;
    private string Cs => _harness.ConnectionString;
    private DbConnectionFactory Factory => new(Cs);

    public async Task InitializeAsync()
    {
        _harness = await TestFixtures.DockerHarness.StartAsync();
        await StatsTidWebApplicationFactory.ApplyFullSchemaAsync(Cs);
    }

    public async Task DisposeAsync()
    {
        if (_harness is not null)
            await _harness.DisposeAsync();
    }

    /// <summary>
    /// One drain: the row waits, no try is used, it names what is missing
    /// (<c>"{pay type}, {agreement}, {OK version}"</c>, plus the position when there is one), is created at the
    /// clock's now and is next due 30 seconds later.
    /// <para><b>Red conditions</b> (GATE): count the wait as a try (attempts 1); leave the position out; take the
    /// times from the database clock.</para>
    /// </summary>
    [Theory]
    [Trait("S153", "GATE")]
    [InlineData(PayoutKind.AutoPayout, null, "VACATION_SETTLEMENT_PAYOUT, ZZ_S153, OK24")]
    [InlineData(PayoutKind.Termination, null, "VACATION_TERMINATION_PAYOUT, ZZ_S153, OK24")]
    [InlineData(PayoutKind.SpecialHoliday, null, "SPECIAL_HOLIDAY_SETTLEMENT_PAYOUT, ZZ_S153, OK24")]
    [InlineData(PayoutKind.AutoPayout, "RESEARCHER", "VACATION_SETTLEMENT_PAYOUT, ZZ_S153, OK24, RESEARCHER")]
    public async Task MissingPayCode_IsStoredAsWaiting_WithTheCodeItLacks(
        PayoutKind kind, string? position, string expected)
    {
        var payout = await Fx.SeedPayoutAsync(Cs, Factory, kind, position: position);

        await DrainAsync(BuildEmitter());

        var row = await ReadWaitingRowAsync(payout.EventId);
        Assert.Equal("RETRY_PENDING", row.Status);
        Assert.Equal(0, row.Attempts);
        Assert.Equal(expected, row.MissingPayCode);
        Assert.Equal(Start, row.CreatedAt);
        Assert.Equal(Start.AddSeconds(30), row.NextAttemptAt);
        Assert.Equal(0L, await Fx.TotalLineCountAsync(Cs, payout.EmployeeId));
    }

    /// <summary>
    /// The pause is the row's age, held between 30 seconds and 1 hour, and a row is not read again before it is
    /// due (due at exactly <c>next_attempt_at</c>).
    /// <para><b>Red conditions</b> (GATE): a fixed pause; drop either bound; drop the "not due" filter (the drain
    /// one second early moves <c>next_attempt_at</c>); reset <c>created_at</c> on a later try.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task Pause_IsTheRowsAge_BetweenThirtySecondsAndOneHour()
    {
        var payout = await Fx.SeedPayoutAsync(Cs, Factory, PayoutKind.AutoPayout);
        var emitter = BuildEmitter();

        await DrainAsync(emitter);                                         // age 0 -> 30 s
        Assert.Equal(Start.AddSeconds(30), (await ReadWaitingRowAsync(payout.EventId)).NextAttemptAt);

        _clock.Now = Start.AddSeconds(29);                                 // not due
        await DrainAsync(emitter);
        Assert.Equal(Start.AddSeconds(30), (await ReadWaitingRowAsync(payout.EventId)).NextAttemptAt);

        _clock.Now = Start.AddSeconds(30);                                 // due: age 30 s -> 30 s
        await DrainAsync(emitter);
        Assert.Equal(Start.AddSeconds(60), (await ReadWaitingRowAsync(payout.EventId)).NextAttemptAt);

        _clock.Now = Start.AddMinutes(10);                                 // age 10 min -> 10 min
        await DrainAsync(emitter);
        Assert.Equal(Start.AddMinutes(20), (await ReadWaitingRowAsync(payout.EventId)).NextAttemptAt);

        _clock.Now = Start.AddHours(3);                                    // age 3 h -> 1 h
        await DrainAsync(emitter);
        var row = await ReadWaitingRowAsync(payout.EventId);
        Assert.Equal(Start.AddHours(4), row.NextAttemptAt);
        Assert.Equal(Start, row.CreatedAt);
        Assert.Equal(0, row.Attempts);
    }

    /// <summary>
    /// The 30 second floor on a row that already exists: a wait written again when the row is 10 seconds old is
    /// due 30 seconds after that write, not 10. The drain cannot show it, since a waiting row is not due sooner.
    /// <para><b>Red conditions</b> (GATE): drop the lower bound where the existing row is updated.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task WaitingWrittenAgainOnAYoungRow_PausesThirtySeconds()
    {
        var payout = await Fx.SeedPayoutAsync(Cs, Factory, PayoutKind.AutoPayout);
        var repo = new SettlementInboxLineRepository(Factory);
        var identity = new SettlementIdentity(payout.EmployeeId, Fx.VacationType, 2024, 1, Fx.AutoPayoutBucket);

        await repo.WriteWaitingAsync(payout.EventId, identity, AddedCode, "no code", Start, CancellationToken.None);
        await repo.WriteWaitingAsync(
            payout.EventId, identity, AddedCode, "no code", Start.AddSeconds(10), CancellationToken.None);

        Assert.Equal(Start.AddSeconds(40), (await ReadWaitingRowAsync(payout.EventId)).NextAttemptAt);
    }

    /// <summary>
    /// REF P-10: after twelve due drains the code is added; the SAME emitter (no restart) prepares the line,
    /// once, and nothing was logged as an Error while it waited.
    /// <para><b>Red conditions</b> (GATE): count waiting as a try (dead-lettered, no line); log each wait as
    /// Error; keep a looked-up "no code" answer in the emitter.</para>
    /// </summary>
    [Theory]
    [Trait("S153", "GATE")]
    [InlineData(PayoutKind.AutoPayout)]
    [InlineData(PayoutKind.Termination)]
    [InlineData(PayoutKind.SpecialHoliday)]
    public async Task CodeAddedWhileWaiting_IsPreparedOnce_WithoutRestart_AndNoError(PayoutKind kind)
    {
        var payout = await Fx.SeedPayoutAsync(Cs, Factory, kind);
        var emitter = BuildEmitter();
        for (var drain = 0; drain < 12; drain++)
        {
            await DrainAsync(emitter);
            _clock.Now = _clock.Now.AddHours(1).AddSeconds(1);
        }
        Assert.Equal(0L, await Fx.TotalLineCountAsync(Cs, payout.EmployeeId));
        Assert.Equal(0, (await ReadWaitingRowAsync(payout.EventId)).Attempts);

        await Fx.InsertPayCodeAsync(Cs, kind, AddedCode);
        await DrainAsync(emitter);
        _clock.Now = _clock.Now.AddHours(2);
        await DrainAsync(emitter);                                         // nothing left to do

        var line = await Fx.ReadLineAsync(Cs, payout.EmployeeId, year: Fx.YearOf(kind),
            bucket: Fx.BucketOf(kind), entitlementType: Fx.EntitlementTypeOf(kind));
        Assert.NotNull(line);
        Assert.Equal(AddedCode, line!.Value.WageType);
        Assert.Equal(5m, line.Value.Hours);
        Assert.Equal(1L, await Fx.TotalLineCountAsync(Cs, payout.EmployeeId));
        var rows = await Fx.InboxRowsAsync(Cs, payout.EventId);
        Assert.Equal("PROCESSED", rows[Fx.BucketOf(kind)]);
        Assert.Equal("PROCESSED", rows[Fx.EventLevelBucket]);
        Assert.Empty(_log.Errors);
    }

    /// <summary>
    /// Any other cause (here: a snapshot without an agreement code) ends after ten tries, with exactly one Error
    /// in the log, also after further drains.
    /// <para><b>Red conditions</b> (GATE): log each failure as Error (ten); log nothing on giving up (zero); log
    /// on every later drain.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task OtherCause_IsGivenUpAfterTenTries_WithOneErrorInTheLog()
    {
        var emp = await Fx.SeedEmployeeAsync(Cs, "emp_s153_");
        var eventId = await Fx.WriteAutoPaidOutEventAsync(Factory, emp, payoutDays: 5m, agreementCode: null);
        var emitter = BuildEmitter();

        for (var drain = 0; drain < 12; drain++)
            await DrainAsync(emitter);

        Assert.Equal("DEAD_LETTER", await Fx.InboxStatusAsync(Cs, eventId));
        Assert.Equal(10, await Fx.InboxAttemptsAsync(Cs, eventId));
        Assert.Single(_log.Errors);
    }

    /// <summary>
    /// A waiting row that then fails for another reason stops being "waiting": both new columns are cleared and
    /// the try is counted.
    /// <para><b>Red conditions</b> (GATE): keep <c>missing_pay_code</c> or <c>next_attempt_at</c> on the other
    /// failure.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task OtherFailureAfterWaiting_ClearsTheWaitingColumns_AndCountsTheTry()
    {
        var payout = await Fx.SeedPayoutAsync(Cs, Factory, PayoutKind.AutoPayout);
        var emitter = BuildEmitter();
        await DrainAsync(emitter);
        await Fx.InsertPayCodeAsync(Cs, PayoutKind.AutoPayout, AddedCode);
        await ExecuteAsync(
            $"""
            CREATE FUNCTION s153_refuse_line() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF NEW.employee_id = '{payout.EmployeeId}' THEN RAISE EXCEPTION 'S153 induced line failure'; END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER s153_refuse_line BEFORE INSERT ON settlement_export_lines
                FOR EACH ROW EXECUTE FUNCTION s153_refuse_line();
            """);

        _clock.Now = Start.AddMinutes(1);
        await DrainAsync(emitter);

        var row = await ReadWaitingRowAsync(payout.EventId);
        Assert.Equal("RETRY_PENDING", row.Status);
        Assert.Equal(1, row.Attempts);
        Assert.Null(row.MissingPayCode);
        Assert.Null(row.NextAttemptAt);
    }

    /// <summary>
    /// REF P-10b: 100 payouts that are not due stand in front of one that is ready. One drain (the poll takes
    /// 100) prepares the ready one and writes nothing on the others.
    /// <para><b>Red conditions</b> (GATE): drop the "not due" filter — the ready payout is not reached
    /// (<c>Expected: "PROCESSED", Actual: null</c>).</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task HundredPayoutsNotDue_DoNotHoldBackAReadyOne()
    {
        var waitingEmployee = await Fx.SeedEmployeeAsync(Cs, "emp_s153_");
        for (var sequence = 1; sequence <= 100; sequence++)
        {
            var eventId = await Fx.WriteAutoPaidOutEventAsync(
                Factory, waitingEmployee, payoutDays: 5m, agreementCode: Fx.NoCodeAgreement, sequence: sequence);
            await ExecuteAsync(
                """
                INSERT INTO settlement_payroll_inbox
                    (source_event_id, employee_id, entitlement_type, entitlement_year, sequence, bucket,
                     processing_status, attempts, missing_pay_code, next_attempt_at, created_at, updated_at)
                VALUES (@id, @e, 'VACATION', 2024, @seq, '_EVENT', 'RETRY_PENDING', 0,
                        'VACATION_SETTLEMENT_PAYOUT, ZZ_S153, OK24', @next, @created, @created)
                """,
                ("id", eventId), ("e", waitingEmployee), ("seq", sequence),
                ("next", Start.AddHours(1)), ("created", Start));
        }
        var readyEmployee = await Fx.SeedEmployeeAsync(Cs, "emp_s153_ok_");
        var ready = await Fx.WriteAutoPaidOutEventAsync(Factory, readyEmployee, payoutDays: 5m);

        await Fx.ProcessOnceAsync(BuildEmitter(),
            until: async () => await Fx.InboxStatusAsync(Cs, ready) == "PROCESSED");

        Assert.Equal("PROCESSED", await Fx.InboxStatusAsync(Cs, ready));
        Assert.Equal(1L, await Fx.TotalLineCountAsync(Cs, readyEmployee));
        Assert.Equal(100L, await ScalarAsync(
            """
            SELECT COUNT(*) FROM settlement_payroll_inbox
            WHERE employee_id = @e AND processing_status = 'RETRY_PENDING' AND attempts = 0
              AND next_attempt_at = @next AND updated_at = @created
            """,
            ("e", waitingEmployee), ("next", Start.AddHours(1)), ("created", Start)));
        Assert.Equal(0L, await Fx.TotalLineCountAsync(Cs, waitingEmployee));
    }

    /// <summary>
    /// 100 payouts that lack a pay code and ARE due (a year-end close, first drain) stand in front of a ready one.
    /// The same drain still reaches it, and each of the 100 now waits.
    /// <para><b>Red conditions</b> (GATE): read one batch per drain — the ready payout is not reached
    /// (<c>Expected: "PROCESSED", Actual: null</c>).</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task HundredDuePayoutsWithoutACode_DoNotHoldBackAReadyOne()
    {
        var (waitingEmployee, readyEmployee, ready) = await SeedHundredThenAReadyOneAsync(Fx.NoCodeAgreement);

        await Fx.ProcessOnceAsync(BuildEmitter(),
            until: async () => await Fx.InboxStatusAsync(Cs, ready) == "PROCESSED");

        Assert.Equal("PROCESSED", await Fx.InboxStatusAsync(Cs, ready));
        Assert.Equal(1L, await Fx.TotalLineCountAsync(Cs, readyEmployee));
        Assert.Equal(100L, await ScalarAsync(
            """
            SELECT COUNT(*) FROM settlement_payroll_inbox
            WHERE employee_id = @e AND processing_status = 'RETRY_PENDING' AND attempts = 0
              AND next_attempt_at = @next
            """,
            ("e", waitingEmployee), ("next", Start.AddSeconds(30))));
    }

    /// <summary>
    /// As above, but the waiting write itself fails for all 100, so they stay due with no row. The ready one
    /// behind them is still prepared.
    /// <para><b>Red conditions</b> (GATE): start each batch from the first due event instead of after the last one
    /// read — the ready payout is not reached (<c>Expected: "PROCESSED", Actual: null</c>).</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task HundredPayoutsWhoseWaitingWriteFails_DoNotHoldBackAReadyOne()
    {
        var (waitingEmployee, readyEmployee, ready) = await SeedHundredThenAReadyOneAsync(Fx.NoCodeAgreement);
        await ExecuteAsync(
            """
            CREATE FUNCTION s153_refuse_waiting() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'S153 induced waiting-write failure';
            END $$;
            CREATE TRIGGER s153_refuse_waiting BEFORE INSERT OR UPDATE ON settlement_payroll_inbox
                FOR EACH ROW WHEN (NEW.missing_pay_code IS NOT NULL) EXECUTE FUNCTION s153_refuse_waiting();
            """);

        await Fx.ProcessOnceAsync(BuildEmitter(),
            until: async () => await Fx.InboxStatusAsync(Cs, ready) == "PROCESSED");

        Assert.Equal("PROCESSED", await Fx.InboxStatusAsync(Cs, ready));
        Assert.Equal(1L, await Fx.TotalLineCountAsync(Cs, readyEmployee));
        Assert.Equal(0L, await ScalarAsync(
            "SELECT COUNT(*) FROM settlement_payroll_inbox WHERE employee_id = @e", ("e", waitingEmployee)));
    }

    /// <summary>
    /// 100 payouts that fail for another cause use exactly one try each per drain, and the ready one behind them
    /// is prepared in the same drain.
    /// <para><b>Red conditions</b> (GATE): start each batch from the first due event — either the 100 use several
    /// tries (<c>Expected: 100, Actual: 0</c>), or, with tried events left out after the read, the ready payout is
    /// not reached (<c>Expected: "PROCESSED", Actual: null</c>).</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task HundredPayoutsFailingForAnotherCause_UseOneTryEach_AndDoNotHoldBackAReadyOne()
    {
        var (failingEmployee, readyEmployee, ready) = await SeedHundredThenAReadyOneAsync(agreementCode: null);

        await Fx.ProcessOnceAsync(BuildEmitter(),
            until: async () => await Fx.InboxStatusAsync(Cs, ready) == "PROCESSED");

        Assert.Equal(100L, await ScalarAsync(
            """
            SELECT COUNT(*) FROM settlement_payroll_inbox
            WHERE employee_id = @e AND processing_status = 'RETRY_PENDING' AND attempts = 1
            """,
            ("e", failingEmployee)));
        Assert.Equal("PROCESSED", await Fx.InboxStatusAsync(Cs, ready));
        Assert.Equal(1L, await Fx.TotalLineCountAsync(Cs, readyEmployee));
    }

    /// <summary>
    /// A payout another copy finished first is not made waiting (C8): the late waiting write leaves only the
    /// finished row.
    /// <para><b>Red conditions</b> (GATE): remove the finished check in <c>WriteWaitingAsync</c> — a second,
    /// RETRY_PENDING row appears at <c>_EVENT</c>.</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task WaitingWriteForAFinishedPayout_WritesNothing()
    {
        var payout = await Fx.SeedPayoutAsync(Cs, Factory, PayoutKind.AutoPayout, agreementCode: "AC");
        await DrainAsync(BuildEmitter());
        Assert.Equal("PROCESSED", await Fx.InboxStatusAsync(Cs, payout.EventId));

        await new SettlementInboxLineRepository(Factory).WriteWaitingAsync(
            payout.EventId,
            new SettlementIdentity(payout.EmployeeId, Fx.VacationType, 2024, 1, Fx.AutoPayoutBucket),
            "VACATION_SETTLEMENT_PAYOUT, AC, OK24", "late waiting write", Start, CancellationToken.None);

        var row = Assert.Single(await Fx.InboxRowsAsync(Cs, payout.EventId));
        Assert.Equal(Fx.AutoPayoutBucket, row.Key);
        Assert.Equal("PROCESSED", row.Value);
    }

    /// <summary>
    /// A payout that collides with another event's line is given up at once, with exactly one Error in the log.
    /// <para><b>Red conditions</b> (GATE): log the collision itself as an Error too (two).</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task Collision_IsGivenUpAtOnce_WithOneErrorInTheLog()
    {
        var emp = await Fx.SeedEmployeeAsync(Cs, "emp_s153_");
        var first = await Fx.WriteAutoPaidOutEventAsync(Factory, emp, payoutDays: 9m);
        var second = await Fx.WriteAutoPaidOutEventAsync(Factory, emp, payoutDays: 5m); // the same settlement

        await DrainAsync(BuildEmitter());

        Assert.Equal("PROCESSED", await Fx.InboxStatusAsync(Cs, first));
        Assert.Equal("DEAD_LETTER", await Fx.InboxStatusAsync(Cs, second));
        Assert.Equal(1, await Fx.InboxAttemptsAsync(Cs, second));
        Assert.Single(_log.Errors);
    }

    /// <summary>
    /// A payout is a Warning in the log the first time it is found waiting, and Information on later tries.
    /// <para><b>Red conditions</b> (GATE): log every wait as a Warning (three).</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task Waiting_IsAWarningTheFirstTime_ThenInformation()
    {
        var payout = await Fx.SeedPayoutAsync(Cs, Factory, PayoutKind.AutoPayout);
        var emitter = BuildEmitter();
        for (var drain = 0; drain < 3; drain++)
        {
            await DrainAsync(emitter);
            _clock.Now = _clock.Now.AddHours(1).AddSeconds(1);
        }

        var levels = _log.Entries.Where(e => e.Message.Contains(payout.EventId.ToString())).Select(e => e.Level);
        Assert.Equal([LogLevel.Warning, LogLevel.Information, LogLevel.Information], levels);
    }

    /// <summary>
    /// REF P-10c: a payout reversed, or settled by hand, while it waits is skipped once the code exists. A second
    /// waiting payout of the same kind, left alone, is prepared: the code did arrive. §26 has no settled-by-hand
    /// route, so reversal only.
    /// <para><b>Red conditions</b> (GATE): remove the reversal check, or the hand-settled check (§24 and
    /// §15 stk.2/§17): a line is prepared for the first payout.</para>
    /// </summary>
    [Theory]
    [Trait("S153", "GATE")]
    [InlineData(PayoutKind.AutoPayout, false, "SKIPPED_VOIDED")]
    [InlineData(PayoutKind.AutoPayout, true, "SKIPPED_RECONCILED")]
    [InlineData(PayoutKind.SpecialHoliday, false, "SKIPPED_VOIDED")]
    [InlineData(PayoutKind.SpecialHoliday, true, "SKIPPED_RECONCILED")]
    [InlineData(PayoutKind.Termination, false, "SKIPPED_VOIDED")]
    public async Task ReversedOrSettledByHandWhileWaiting_IsSkippedWhenTheCodeArrives(
        PayoutKind kind, bool byHand, string expectedStatus)
    {
        var handled = await Fx.SeedPayoutAsync(Cs, Factory, kind);
        var untouched = await Fx.SeedPayoutAsync(Cs, Factory, kind);
        var emitter = BuildEmitter();
        await DrainAsync(emitter);
        Assert.Equal("RETRY_PENDING", (await ReadWaitingRowAsync(handled.EventId)).Status);

        await ExecuteAsync(
            (byHand
                ? "UPDATE vacation_settlements SET payout_reconciled_at = NOW(), payout_reconciled_by = 'operator_qa', "
                : "UPDATE vacation_settlements SET settlement_state = 'REVERSED', ")
            + "version = version + 1 WHERE employee_id = @e AND entitlement_type = @t AND entitlement_year = @y",
            ("e", handled.EmployeeId), ("t", Fx.EntitlementTypeOf(kind)), ("y", Fx.YearOf(kind)));
        await Fx.InsertPayCodeAsync(Cs, kind, AddedCode);
        _clock.Now = Start.AddHours(2);
        await DrainAsync(emitter);

        var rows = await Fx.InboxRowsAsync(Cs, handled.EventId);
        Assert.Equal(expectedStatus, rows[Fx.EventLevelBucket]);
        Assert.Equal(0L, await Fx.TotalLineCountAsync(Cs, handled.EmployeeId));
        Assert.Equal(1L, await Fx.TotalLineCountAsync(Cs, untouched.EmployeeId));
    }

    // ─────────────────────────────── helpers ───────────────────────────────

    /// <summary>
    /// A drain reads no further than the highest position it saw at its start, so events arriving while it runs
    /// cannot keep it from ending (ruling 15314-c1). The read is called directly with the first event's position as
    /// that limit.
    /// <para><b>Red conditions</b> (GATE): drop <c>global_position &lt;= @upToPosition</c> (both come back).</para>
    /// </summary>
    [Fact]
    [Trait("S153", "GATE")]
    public async Task Read_StopsAtTheUpperPosition()
    {
        var first = await Fx.SeedPayoutAsync(Cs, Factory, PayoutKind.AutoPayout);
        var second = await Fx.SeedPayoutAsync(Cs, Factory, PayoutKind.AutoPayout);
        var repo = new SettlementInboxLineRepository(Factory);

        var both = await repo.GetUnconsumedSettlementEventsAsync(100, Start, 0, long.MaxValue, CancellationToken.None);
        Assert.Equal(new[] { first.EventId, second.EventId }, both.Select(e => e.EventId));

        var upToFirst = await repo.GetUnconsumedSettlementEventsAsync(
            100, Start, 0, both[0].GlobalPosition, CancellationToken.None);
        Assert.Equal(new[] { first.EventId }, upToFirst.Select(e => e.EventId));
    }

    private SettlementExportEmitter BuildEmitter() => new(
        new SettlementInboxLineRepository(Factory), new WageTypeMappingRepository(Factory), _clock, _log);

    /// <summary>One full batch of due payouts for the given agreement, then one that has its pay code.</summary>
    private async Task<(string HundredEmployee, string ReadyEmployee, Guid Ready)> SeedHundredThenAReadyOneAsync(
        string? agreementCode)
    {
        var hundred = await Fx.SeedEmployeeAsync(Cs, "emp_s153_");
        for (var sequence = 1; sequence <= 100; sequence++)
            await Fx.WriteAutoPaidOutEventAsync(
                Factory, hundred, payoutDays: 5m, agreementCode: agreementCode, sequence: sequence);
        var readyEmployee = await Fx.SeedEmployeeAsync(Cs, "emp_s153_ok_");
        return (hundred, readyEmployee, await Fx.WriteAutoPaidOutEventAsync(Factory, readyEmployee, payoutDays: 5m));
    }

    private Task DrainAsync(SettlementExportEmitter emitter) => Fx.DrainWithSentinelAsync(Cs, Factory, emitter);

    private sealed record WaitingRow(
        string Status, int Attempts, string? MissingPayCode, DateTimeOffset CreatedAt, DateTimeOffset? NextAttemptAt);

    private async Task<WaitingRow> ReadWaitingRowAsync(Guid eventId)
    {
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT processing_status, attempts, missing_pay_code, created_at, next_attempt_at
            FROM settlement_payroll_inbox WHERE source_event_id = @id AND bucket = '_EVENT'
            """, conn);
        cmd.Parameters.AddWithValue("id", eventId);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), "no '_EVENT' inbox row for the payout");
        return new WaitingRow(
            reader.GetString(0), reader.GetInt32(1), reader.IsDBNull(2) ? null : reader.GetString(2),
            reader.GetFieldValue<DateTimeOffset>(3),
            reader.IsDBNull(4) ? null : reader.GetFieldValue<DateTimeOffset>(4));
    }

    private async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
#pragma warning disable CA2100 // every text is a literal of this class, once with an id the class made (DDL takes no parameters).
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task<long> ScalarAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new NpgsqlConnection(Cs);
        await conn.OpenAsync();
#pragma warning disable CA2100 // every text is a literal of this class, once with an id the class made (DDL takes no parameters).
        await using var cmd = new NpgsqlCommand(sql, conn);
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync());
    }

    private sealed class MutableClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class ErrorLog : ILogger<SettlementExportEmitter>
    {
        public System.Collections.Concurrent.ConcurrentQueue<string> Errors { get; } = new();

        public System.Collections.Concurrent.ConcurrentQueue<(LogLevel Level, string Message)> Entries { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Enqueue((logLevel, formatter(state, exception)));
            if (logLevel >= LogLevel.Error)
                Errors.Enqueue(formatter(state, exception));
        }
    }
}
