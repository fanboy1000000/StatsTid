using Npgsql;
using NpgsqlTypes;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Outbox;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Models;
using System.Globalization;
using System.Text.Json;

namespace StatsTid.Integrations.Payroll.Services;

public sealed class PayrollExportService
{
    // ADR-033 slice 1b — fail-closed settlement-line delivery guard.
    // A settlement line is identified by its DATA (not a caller-supplied flag, which would be
    // bypassable): a placeholder sentinel wage_type prefix, or the §24 settlement time_type.
    // The placeholder lønart (SLS_TBD_*) is unverified against SLS and must NEVER leave the
    // system, even once non-sentinel settlement delivery is later enabled via config.
    private const string SettlementSentinelWageTypePrefix = "SLS_TBD_";
    private const string SettlementPayoutTimeType = "VACATION_SETTLEMENT_PAYOUT";

    // Fail-closed config gate for NON-sentinel settlement lines. Absent/not-exactly-"true" ⇒ disabled.
    private const string SettlementLineDeliveryEnabledKey = "Settlement:LineDeliveryEnabled";

    /// <summary>
    /// S147 / TASK-14716 (SEC-054 step 2; AC-054-5) — the message of the <see cref="InvalidOperationException"/>
    /// <see cref="ExportAsync"/> throws for a context that names no approval period (null or <see cref="Guid.Empty"/>).
    /// A programming error, never a response body: the one route that exports always passes the period.
    /// </summary>
    public const string NoPeriodMessage =
        "PayrollExportService.ExportAsync: the export names no approval period (PeriodId is null or empty). Every " +
        "export comes from an approved month, re-asserted APPROVED under a row lock with its four-eyes checkpoint " +
        "(ADR-034 D4; SEC-054: the raw export routes that exported without one were retired in S147). Nothing was " +
        "written.";

    /// <summary>
    /// S147 / TASK-14716 (SEC-054; owner ruling R-G9, 2026-11-04) — the message of the
    /// <see cref="InvalidOperationException"/> <see cref="ExportAsync"/> throws when its lines, or its lines and its
    /// flex-ledger write, belong to more than one <c>(employee, year, month)</c>. An export is exactly one employee's
    /// one calendar month; the one route sends nothing else, so this is a programming error, refused before any
    /// connection opens. Never a response body.
    /// </summary>
    public const string MoreThanOneMonthMessage =
        "PayrollExportService.ExportAsync: the export's lines, and its flex-ledger write when there is one, do not " +
        "all belong to one (employee, year, month). An export is exactly one employee's one calendar month (S147, " +
        "owner ruling R-G9). Nothing was read or written.";

    // The canonical serialization + content hash for the manifest columns lives in
    // PayrollExportManifest so the corrections path (RetroactiveCorrectionService) — which rewrites
    // current_effective_lines (B3) — hashes/serializes IDENTICALLY to this first-export write.

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly DbConnectionFactory _connectionFactory;
    private readonly IOutboxEnqueue _outbox;
    private readonly AuditProjectionRepository _auditRepo;
    private readonly IAuditProjectionMapper<PayrollExportGenerated> _auditMapper;
    private readonly IConfiguration _configuration;
    private readonly ILogger<PayrollExportService> _logger;
    private readonly string _mockPayrollUrl;

    public PayrollExportService(
        IHttpClientFactory httpClientFactory,
        DbConnectionFactory connectionFactory,
        IOutboxEnqueue outbox,
        AuditProjectionRepository auditRepo,
        IAuditProjectionMapper<PayrollExportGenerated> auditMapper,
        IConfiguration configuration,
        ILogger<PayrollExportService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _connectionFactory = connectionFactory;
        _outbox = outbox;
        _auditRepo = auditRepo;
        _auditMapper = auditMapper;
        _configuration = configuration;
        _logger = logger;
        _mockPayrollUrl = configuration["ServiceUrls:MockPayroll"] ?? "http://mock-payroll:8080";
    }

    /// <summary>
    /// S90 / TASK-9002 (ADR-034) — the ATOMIC payroll export of ONE month: one employee's one calendar month,
    /// recorded, locked and announced in one <c>(conn, tx)</c>.
    ///
    /// <para>
    /// <b>One month per call (S147 / TASK-14716, SEC-054; owner ruling R-G9, 2026-11-04).</b> Every line, and the
    /// flex-ledger write when there is one, belongs to ONE <c>(employee, year, month)</c>; a call that mixes them is a
    /// programming error, refused before any connection opens (<see cref="MoreThanOneMonthMessage"/>). Until S147 this
    /// method grouped a call's lines by <c>(employee, year, month)</c> and wrote one record per group, for the raw
    /// <c>/export-period</c>. That route is retired, and the approval period is now required and re-checked as the
    /// exported month's own (R-G2/R-G8), so a second group could never pass; the multi-group shape was removed.
    /// </para>
    ///
    /// <para>
    /// <b>Before the transaction</b>, in order, reading and writing nothing:
    /// <list type="number">
    /// <item><description>the fail-closed <c>GuardSettlementLineDelivery</c> FIRST (ADR-034 D2; settlement lines must
    /// throw before any write);</description></item>
    /// <item><description>the line-shape rules: a line spanning two calendar months is the existing
    /// <see cref="PayrollExportConflictException"/>; lines, or a flex-ledger write, of more than one
    /// <c>(employee, year, month)</c> throw <see cref="InvalidOperationException"/>
    /// (<see cref="MoreThanOneMonthMessage"/>; R-G9);</description></item>
    /// <item><description>(S147 / TASK-14716, SEC-054 step 2) the approval period is required
    /// (<see cref="PayrollExportContext.PeriodId"/>): a context without one (null or <see cref="Guid.Empty"/>) throws
    /// <see cref="InvalidOperationException"/> (<see cref="NoPeriodMessage"/>). Every export comes from an approved
    /// month;</description></item>
    /// <item><description>with a flex-ledger write, the calculation's manifest is required (S146 Step 7a, R-54), and so is
    /// the pay-inputs recheck (<see cref="PayrollExportContext.PayInputsRecheck"/>; S148 PIL);</description></item>
    /// <item><description>a call with no lines and no flex-ledger write (a direct service call only; the one route
    /// always sends a flex-ledger write) has nothing to export: <c>Success = true</c>, no export id, and no connection
    /// is opened.</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>In ONE READ COMMITTED <c>(conn, tx)</c></b>, in order:
    /// <list type="number">
    /// <item><description>the pay-inputs lock, SHARED, the FIRST statement (S148 PIL, Block C; <see cref="PayInputsLock"/>):
    /// recordings run side by side and take turns with every writer of a pay input, which takes it exclusive;</description></item>
    /// <item><description>the employee's flex-ledger lock, the second (the flex ledger, below);</description></item>
    /// <item><description>with a flex-ledger write, the under-lock recheck of the opening (below);</description></item>
    /// <item><description>with a pay-inputs recheck (the calculating route), the calculation's derivation run again and
    /// compared with what it froze; a difference refuses with <see cref="PayInputsChangedException"/>
    /// <c>payroll-inputs-changed</c>, a failed configuration read with <see cref="RecordingConfigUnavailableException"/>;</description></item>
    /// <item><description>(S145 / TASK-14512 Do 7) when the calculation required the PREVIOUS month to be APPROVED
    /// (<see cref="PayrollExportContext.PriorMonthToRecheck"/>), that is re-asserted under <c>SELECT … FOR SHARE</c>,
    /// before this month's own row lock; a previous month no longer APPROVED aborts the tx with
    /// <see cref="PriorMonthNotApprovedException"/>;</description></item>
    /// <item><description>(B2) the period is re-locked <c>FOR UPDATE</c>: it must be this month's own approval (the
    /// same employee and the whole calendar month; R-G2/R-G8), <c>APPROVED</c>, and pass the four-eyes checkpoint
    /// (S147 TASK-14704); otherwise the tx aborts;</description></item>
    /// <item><description>the record-less <c>UNTRACKED</c> zero-line month writes nothing from here on (below);</description></item>
    /// <item><description>a deterministic <c>content_hash</c> over the month's lines, then the INSERT into
    /// <c>payroll_export_records</c>, idempotent on <c>UNIQUE(employee_id, year, month)</c>: same hash → NO-OP
    /// (the existing export id, no duplicate, no re-emit; R-16 also compares the balance triple and the flex outcome,
    /// below); DIFFERENT
    /// hash → aborts with an "already exported, use a correction" error;</description></item>
    /// <item><description>on a new record, <see cref="PayrollExportGenerated"/> to <c>outbox_events</c> on
    /// <c>employee-{id}</c> plus the ADR-026 audit row, in the same tx.</description></item>
    /// </list>
    /// COMMIT sets the lock (OQ-1 "export committed"), independent of delivery.
    /// </para>
    ///
    /// <para>
    /// AFTER commit (best-effort, unchanged delivery), and only for a NEW record with lines: the
    /// <c>outbox_messages</c> 'pending' envelope + the synchronous HTTP POST to mock-payroll + the status update.
    /// There is NO background payroll dispatcher (B1), so this stays the delivery path; the lock does NOT depend on
    /// it. A same-hash no-op (already delivered), a newly recorded zero-line month and a month that wrote no record
    /// deliver nothing: <c>Success = true</c>, no envelope.
    /// </para>
    ///
    /// <para>
    /// <b>S146 / TASK-14605 — the flex ledger (QUAL-188; R-3, R-14, R-15, R-16).</b>
    /// <list type="bullet">
    /// <item><description><b>The ledger lock, second.</b> The second statement of the transaction, right after the
    /// shared pay-inputs lock, takes the employee's ledger lock
    /// (<see cref="PayrollExportRecordRepository.AcquireFlexLedgerLocksAsync"/>), before the previous month's
    /// <c>FOR SHARE</c>, the current approval's <c>FOR UPDATE</c> and the record insert. Every export takes it (this
    /// method is a writer of <c>payroll_export_records</c>).</description></item>
    /// <item><description><b>The recheck</b> (calculating route only, <see cref="PayrollExportContext.FlexLedger"/>
    /// set). Right after the lock, the derivation runs again on in-transaction reads
    /// (<see cref="FlexLedgerWrite.RecheckUnderLock"/>); a different (opening, provenance) or a refusal aborts the
    /// whole transaction with <see cref="FlexLedgerRefusalException"/> <c>payroll-ledger-changed</c>.</description></item>
    /// <item><description><b>The balances</b> are written with the record (opening, closing, provenance), and with them,
    /// in the same INSERT, the month's flex outcome (<see cref="FlexLedgerWrite.FlexOutcome"/>: the nine <c>flex_*</c>
    /// columns), which <see cref="PayrollExportGenerated"/> mirrors with the dated exit list; all null under
    /// <c>UNTRACKED</c> and when the context carries no flex-ledger write (a direct service call; the one route
    /// always sends one).</description></item>
    /// <item><description><b>The manifest</b> (S146 Step 7a, R-54). The calculating route's
    /// <see cref="PayrollExportContext.ManifestId"/> rides the <see cref="PayrollExportGenerated"/> event and its audit
    /// row (<c>manifestId</c>), so a record with no lines still names the calculation that produced its closing; a
    /// calculating-route context without one (null or <see cref="Guid.Empty"/>) is refused before the transaction
    /// opens.</description></item>
    /// <item><description><b>A zero-line month</b> (R-3): the calculating route passes the record's identity in
    /// <see cref="FlexLedgerWrite"/>, so a month with an EMPLOYED day but no lines still writes its record (lines
    /// empty, balances set, corrections-only from then on). The empty line set hashes like any other line set through
    /// <see cref="PayrollExportManifest.ComputeContentHash"/> (the canonical JSON <c>[]</c>), defined once there. Nothing
    /// is delivered for it (no lines). The exception (S147 TASK-14715, R-17): an <c>UNTRACKED</c> month with no lines
    /// and no record hands off neither lines nor a closing, so no record is written (ADR-034 D3). It still runs every
    /// check above in the same transaction (the shared pay-inputs lock, the ledger lock, the flex-opening recheck, the
    /// pay-inputs recheck, the previous month's <c>FOR SHARE</c>, the APPROVED <c>FOR UPDATE</c> re-assert with the
    /// four-eyes checkpoint), and only then, finding no record under the
    /// lock, skips the insert, the event, the audit row and the delivery; the transaction commits having written
    /// nothing, and the result is <c>Success = true</c> with no export id.</description></item>
    /// <item><description><b>The same-hash no-op</b> (R-16, widened by R-5a-139) additionally compares the derived
    /// (opening, provenance) and the computed closing with the recorded triple, and the month's flex outcome with the
    /// record's nine <c>flex_*</c> columns (<see cref="RecordedFlexMatches"/>); any difference is the existing
    /// <see cref="PayrollExportConflictException"/> ("the month's flex changed; use a correction"). <c>UNTRACKED</c>
    /// against an all-null record is equal, ignoring the computed closing.</description></item>
    /// </list>
    /// </para>
    /// </summary>
    public async Task<ExportResult> ExportAsync(
        IReadOnlyList<PayrollExportLine> lines,
        PayrollExportContext context,
        CancellationToken ct = default)
    {
        // ADR-033 slice 1b: fail-closed outbound delivery guard. This runs BEFORE any write
        // so a misconfigured settlement delivery attempt fails loudly and NOTHING is written.
        // Non-settlement lines (NORMAL_HOURS, OVERTIME, FLEX_PAYOUT, …) are unaffected.
        GuardSettlementLineDelivery(lines);

        // A line whose PeriodStart/PeriodEnd do NOT normalise to a single calendar month spans months and is
        // rejected: a record is one (employee, year, month) and cannot represent a month-spanning line.
        foreach (var line in lines)
        {
            if (line.PeriodStart.Year != line.PeriodEnd.Year || line.PeriodStart.Month != line.PeriodEnd.Month)
            {
                throw new PayrollExportConflictException(
                    $"Export line for employee '{line.EmployeeId}' spans more than one calendar month " +
                    $"({line.PeriodStart:yyyy-MM-dd}..{line.PeriodEnd:yyyy-MM-dd}); a payroll-export record is " +
                    $"per (employee, year, month) and cannot represent a month-spanning line.");
            }
        }

        // S147 TASK-14716 (SEC-054; owner ruling R-G9) — one (employee, year, month) per call. The month is the
        // flex-ledger write's when there is one (the calculating route's record identity, R-3), else the first
        // line's; every line must belong to it. Lines of two months or two employees, or lines outside the flex
        // write's month, are a programming error: the one route sends one employee's one whole month by construction.
        // Refused here, with the line-shape rule above, before the period check and before any connection opens.
        var flex = context.FlexLedger;
        ExportMonthKey? monthKey = flex is not null
            ? new ExportMonthKey(flex.EmployeeId, flex.Year, flex.Month)
            : lines.Count > 0 ? MonthKeyOf(lines[0]) : null;
        foreach (var line in lines)
        {
            if (MonthKeyOf(line) != monthKey)
            {
                throw new InvalidOperationException(MoreThanOneMonthMessage);
            }
        }

        // S147 TASK-14716 (SEC-054 step 2; owner OQ-3 = (a)) — every export comes from an approved month. The raw
        // /export and /export-period routes, which exported without an approval period and so skipped the APPROVED
        // re-assert and its four-eyes checkpoint, are retired; the one caller, /calculate-and-export, always passes
        // the month's period. A context without one is therefore a programming error, refused here: after the
        // line-shape rules above, and before the transaction opens, so nothing is read, locked or written. This is
        // what makes the B2 re-assert below unconditional, and why the record-less UNTRACKED zero-line branch
        // (S147 TASK-14715) always runs after it. An empty Guid counts as no period, as for the manifest below.
        if (context.PeriodId is not { } periodId || periodId == Guid.Empty)
        {
            throw new InvalidOperationException(NoPeriodMessage);
        }

        // S146 Step 7a (R-54): the calculating route's export names the manifest of the calculation that produced
        // it, carried onto PayrollExportGenerated. A record with no lines (R-3's employed zero-line month) has no
        // other carrier of that link, so an export without it is refused here, before the transaction opens. An
        // empty Guid counts as no manifest, the meaning StampAuditContext gives it ("no persisted manifest").
        if (flex is not null && (context.ManifestId is not { } manifestId || manifestId == Guid.Empty))
        {
            throw new InvalidOperationException(
                "PayrollExportService.ExportAsync: the calculating route's export names no manifest (null or empty); " +
                "a recorded closing must link the calculation that produced it (ADR-016 D10). Nothing was written.");
        }

        // S148 PIL (B-2): the calculating route's export rechecks its pay inputs under the shared pay-inputs lock. A
        // calculating context without the recheck would record without it, the silent path the lock exists to close, so
        // it is refused here, never skipped. A direct service call without a flex-ledger write is unchanged.
        if (flex is not null && context.PayInputsRecheck is null)
        {
            throw new InvalidOperationException(
                "PayrollExportService.ExportAsync: the calculating route's export carries no pay-inputs recheck " +
                "(PayrollExportContext.PayInputsRecheck is null). Pass PeriodCalculationService.PayInputsRecheckFor(profile, " +
                "outcome) beside the flex-ledger write, so the recording checks under the pay-inputs lock that the inputs " +
                "it calculated with have not changed. Nothing was written.");
        }

        // No lines and no flex-ledger write: nothing to export (a direct service call only; the one route always
        // sends a flex-ledger write). As before, no record and Success = true; since R-G9, without a connection.
        if (monthKey is not { } key)
        {
            return new ExportResult { ExportId = string.Empty, Success = true, MessageId = Guid.Empty };
        }

        // S147 TASK-14715 (SEC-054 step 1; owner OQ-3 remedy (i), R-17; fix-up 1, R-F1) — a month before the ledger
        // start with no lines (UNTRACKED) hands payroll nothing: no lines, and no closing for the next month, because
        // its flex is not tracked. When it also has no record, ADR-034 D3's own rule applies: nothing handed off, no
        // record. That is decided INSIDE the transaction below, after the same checks every calculating export runs,
        // so only the write is skipped. (S146 R-3: with a flex-ledger write and no lines, any other month still gets
        // its zero-line record.)
        var untrackedZeroLine = flex is not null && lines.Count == 0 && flex.IsUntracked;

        var monthLines = PayrollExportManifest.OrderLines(lines);
        var exportedAt = DateTimeOffset.UtcNow;

        // ── ATOMIC: one (conn, tx) for the month. The outcome stays null when the record-less UNTRACKED zero-line
        // month writes nothing. ──
        (Guid ExportId, bool IsNew)? outcome = null;
        await using (var conn = _connectionFactory.Create())
        {
            await conn.OpenAsync(ct);
            // READ COMMITTED, stated (PAT-015): each statement after the lock sees what committed while this waited.
            await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct);

            // S148 PIL (Block C) — the pay-inputs lock, SHARED, is the FIRST statement; the employee's ledger lock is the
            // second (ADR-034 D4), then the rechecks (reads), then the previous month's FOR SHARE, this month's approval
            // FOR UPDATE and the record. Recordings hold it side by side; a writer of a pay input waits for them, and
            // they wait for a writer. No wait cycle can form: every exclusive taker takes it as its first statement and
            // never takes payroll-ledger- (only payroll does), the two shared takers (this export and the correction)
            // take it first and payroll-ledger- second, so a transaction waiting for it holds nothing, and two shared
            // holders never wait for each other on it (they serialize per employee on payroll-ledger-, as before). When
            // this request asks for it, it holds no lock on any connection: the calculation and its manifest committed
            // before, and the route's own reads finished on their own connections (Block C (1)).
            await PayInputsLock.AcquireSharedAsync(conn, tx, ct);

            // S146 TASK-14605 (R-15; C3) — the ledger lock, second. It precedes every row lock below (the previous
            // month's FOR SHARE, the current approval's FOR UPDATE, the record insert's UNIQUE key), so payroll
            // transactions lock in one order: advisory locks (pay inputs, then the ledger), then approval rows, then
            // records. Every export takes it: this is a writer of payroll_export_records, as is the correction
            // (RetroactiveCorrectionService), which takes the same two locks in the same order.
            await PayrollExportRecordRepository.AcquireFlexLedgerLocksAsync(conn, tx, new[] { key.EmployeeId }, ct);

            // S146 TASK-14605 (R-14) — the under-lock recheck. The opening the calculation used was derived before
            // the calculation, outside any lock; another writer may have recorded or corrected the previous month
            // since. The SAME function runs again here on in-transaction reads (records and employment windows),
            // after the lock, so it sees everything committed before the lock was granted. A different (opening,
            // provenance) pair, or a refusal, throws FlexLedgerRefusalException payroll-ledger-changed and the
            // whole transaction rolls back: no record, no event, no audit row.
            if (flex is not null)
            {
                await flex.RecheckUnderLock(conn, tx, ct);
            }

            // S148 PIL (B-2) — the pay-inputs recheck, after the flex recheck. The calculation's derivation runs again and
            // must give the inputs it froze; a difference, or a day it cannot cover, throws PayInputsChangedException
            // payroll-inputs-changed, a failed configuration read RecordingConfigUnavailableException, and the whole
            // transaction rolls back: no record, no event, no audit row. Its reads run on connections of their own and
            // never take the pay-inputs lock (Block C (3)); the shared lock this transaction holds is what keeps them
            // stable. Required on the calculating route (checked before the transaction opened).
            if (context.PayInputsRecheck is { } payInputsRecheck)
            {
                await payInputsRecheck(ct);
            }

            // S145 TASK-14512 Do 7 — the PREVIOUS month first. When the calculation's admission required the
            // previous month to be APPROVED (calculate-and-export threads it), re-check that approval here,
            // under a row lock held to COMMIT, BEFORE the current month's own FOR UPDATE below. Every export
            // thus locks an earlier month's approval row before a later one's, and a reopen locks exactly one
            // approval row (its own month's, after advisory locks no export takes), so no wait cycle can form.
            // When the calculation required no previous month, there is nothing to recheck.
            if (context.PriorMonthToRecheck is { } priorMonth)
            {
                await AssertPriorMonthApprovedForShareAsync(
                    conn, tx, key.EmployeeId, priorMonth.PeriodStart, priorMonth.PeriodEnd, ct);
            }

            // B2 — re-assert APPROVED under FOR UPDATE, with the four-eyes checkpoint, on the export's approval
            // period, after checking it is this month's own approval (R-G2/R-G8). Unconditional since S147
            // TASK-14716 (SEC-054 step 2): the period is required (checked before the transaction opened), so no
            // export reaches the write below without this re-assert.
            await AssertPeriodApprovedForUpdateAsync(conn, tx, periodId, key, ct);

            // S147 TASK-14715 (R-17; fix-up 1, R-F1) — the record-less UNTRACKED zero-line month. It has passed every
            // check above that any calculating export runs, in the same order and with the same refusals: the
            // pay-inputs and ledger locks, the two under-lock rechecks, the previous month's FOR SHARE recheck, and
            // this month's APPROVED FOR UPDATE re-assert with the four-eyes checkpoint. Only the write is skipped: when
            // the month has no record, nothing is handed off (ADR-034 D3), so no record, event, audit row or envelope.
            // The month stays reopenable, a re-export writes nothing again and /recalculate refuses it as never
            // exported. The read runs under the ledger lock that every writer of payroll_export_records takes before
            // it touches a record, so it sees every record committed before the lock was granted and none can appear
            // until this transaction ends. A month that already HAS a record (case 3b, a re-run) goes on as before: the
            // insert meets the record and the content compare answers 409 "use a correction" when the recorded lines
            // differ.
            var recordLess = untrackedZeroLine && !await MonthHasRecordAsync(conn, tx, key, ct);
            if (!recordLess)
            {
                var contentHash = PayrollExportManifest.ComputeContentHash(monthLines);
                var manifestJson = PayrollExportManifest.Serialize(monthLines);

                // S146 TASK-14605 (C1): the balances this record stores — the calculating route's, for its month,
                // unless flex is not tracked (UNTRACKED is never stored); none when the context carries no flex-ledger
                // write (a direct service call; the one route always sends one). A tracked month stores its flex
                // outcome with them (ADR-043 D6), in the same INSERT, so the CHECK judges the whole row.
                var balances = flex is not null && !flex.IsUntracked && flex.FlexOutcome?.CapState != "OFF_SCHEME"
                    ? new RecordedBalances(
                        flex.OpeningBalance ?? throw MissingBalance(flex, "opening"),
                        flex.ClosingBalance ?? throw MissingBalance(flex, "closing"),
                        flex.Provenance,
                        flex.FlexOutcome ?? throw new InvalidOperationException(
                            $"PayrollExportService.ExportAsync: the calculating route's flex-ledger write for employee " +
                            $"'{flex.EmployeeId}' {flex.Year}-{flex.Month:D2} is {flex.Provenance} but carries no flex " +
                            "outcome; a tracked month always stores its cap state, hours and membership stretches. " +
                            "Nothing was written."))
                    : null;

                // INSERT with idempotency. ON CONFLICT (employee_id, year, month) DO NOTHING +
                // RETURNING distinguishes the first write (a row comes back) from a conflict
                // (no row → read the existing row and compare hashes).
                var insertedExportId = await TryInsertRecordAsync(
                    conn, tx, key, periodId, context, exportedAt, contentHash, manifestJson, balances, ct);

                if (insertedExportId is { } exportId)
                {
                    // First write → emit the event + audit row in the SAME tx.
                    var @event = new PayrollExportGenerated
                    {
                        EmployeeId = key.EmployeeId,
                        Year = key.Year,
                        Month = key.Month,
                        ExportId = exportId,
                        ContentHash = contentHash,
                        ExportedAt = exportedAt,
                        // S147 TASK-14716: always set now (the period is required); the event's member stays nullable
                        // because events written before S147 by the retired raw routes carry none.
                        PeriodId = periodId,
                        ActorId = context.ActorId,
                        ActorRole = context.ActorRole,
                        CorrelationId = context.CorrelationId,
                        // S146 TASK-14605 (C1): what the record stores — null under UNTRACKED or with no flex-ledger write.
                        OpeningFlexBalance = balances?.Opening,
                        ClosingFlexBalance = balances?.Closing,
                        FlexProvenance = balances?.Provenance,
                        // S146 Step 7a (R-54): the calculation's manifest — null only with no flex-ledger write.
                        ManifestId = context.ManifestId,
                        // QUAL-284 (NR-1): the absence rows the calculation counted below their stored hours, beside the
                        // flex mirror; null when none was clipped (the key is then absent) or with no flex-ledger write.
                        ClippedAbsences = flex?.ClippedAbsences,
                        // DV-3, NR-1: the month's flex outcome exactly as the record stores it, plus the dated exit list;
                        // all null (left out of the JSON) when the record stores no balance.
                        CapState = balances?.Outcome.CapState,
                        CapRemovedHours = balances?.Outcome.CapRemovedHours,
                        Exits = balances?.Outcome.Exits,
                        LastExitKind = balances?.Outcome.LastExitKind,
                        LastExitDate = balances?.Outcome.LastExitDate,
                        ExitForfeitedHours = balances?.Outcome.ExitForfeitedHours,
                        ExitDeficitHours = balances?.Outcome.ExitDeficitHours,
                        MinusCapBreachHours = balances?.Outcome.MinusCapBreachHours,
                        DailyCapExcessHours = balances?.Outcome.DailyCapExcessHours,
                        FlexMembershipStretches = balances?.Outcome.FlexMembershipStretches,
                    };
                    var streamId = $"employee-{key.EmployeeId}";
                    var outboxId = await _outbox.EnqueueAndReturnIdAsync(conn, tx, streamId, @event, ct);

                    var auditCtx = new AuditProjectionContext(
                        ActorId: context.ActorId,
                        ActorPrimaryOrgId: context.ResolvedTargetOrgId,
                        CorrelationId: context.CorrelationId,
                        OccurredAt: new DateTimeOffset(@event.OccurredAt),
                        ResolvedTargetOrgId: context.ResolvedTargetOrgId);
                    var auditRow = _auditMapper.Map(@event, auditCtx);
                    await _auditRepo.InsertAsync(conn, tx, @event.EventId, outboxId, @event.EventType, auditRow, auditCtx, ct);

                    outcome = (exportId, IsNew: true);
                }
                else
                {
                    // Conflict: a record already exists for this (employee, year, month). Read it
                    // and compare the content hash for idempotency.
                    var existingRecord = await ReadExistingRecordAsync(conn, tx, key, ct);
                    if (!string.Equals(existingRecord.ContentHash, contentHash, StringComparison.Ordinal))
                    {
                        throw new PayrollExportConflictException(
                            $"Employee '{key.EmployeeId}' already has a payroll export for {key.Year}-{key.Month:D2} " +
                            $"with different content; use a correction (/api/payroll/recalculate) to amend an exported month.");
                    }

                    // S146 TASK-14605 (R-16; contract 8), widened by R-5a-139: on the calculating route the same lines are
                    // not enough — the derived (opening, provenance), the computed closing and the month's flex outcome
                    // (the nine flex_* columns this export would write) must equal what the record holds, or the month's
                    // flex changed and only a correction may change it (a changed minus cap can move the breach, a new cap
                    // the cap state, an HR change the membership text, with the lines and the balances as they were).
                    // UNTRACKED (a month before the ledger start, whose record holds no balance and no flex outcome: a
                    // case-3a calculating export since S147 TASK-14715, or a month the retired raw routes recorded) is equal
                    // to an all-null record whatever the computed closing; a context with no flex-ledger write keeps the
                    // content-hash compare alone.
                    if (flex is not null && !RecordedFlexMatches(flex, existingRecord))
                    {
                        throw new PayrollExportConflictException(
                            $"Employee '{key.EmployeeId}' already has a payroll export for {key.Year}-{key.Month:D2} " +
                            "with the same lines but a different flex balance or recorded flex outcome: the month's flex " +
                            "changed; use a correction (/api/payroll/recalculate) to amend an exported month.");
                    }

                    // Same hash → idempotent no-op: the existing export id, emit NOTHING.
                    outcome = (existingRecord.ExportId, IsNew: false);
                }
            }

            await tx.CommitAsync(ct);
        }

        // The lock is now committed (OQ-1). A month that wrote no record (S147 TASK-14715's record-less UNTRACKED
        // zero-line month) names no export id and has nothing to deliver.
        if (outcome is not { } written)
        {
            return new ExportResult { ExportId = string.Empty, Success = true, MessageId = Guid.Empty };
        }

        var exportIdText = written.ExportId.ToString();

        // ── POST-COMMIT delivery (best-effort, UNCHANGED): the lock does NOT depend on this. ──
        // A same-hash no-op (no new record) was delivered already and must not be re-delivered; a newly recorded
        // zero-line month (S146 R-3: the calculating route's employed month with no lines) hands payroll nothing, its
        // record existing for the ledger and the lock. Neither writes an envelope or POSTs: Success = true.
        if (!written.IsNew || monthLines.Count == 0)
        {
            return new ExportResult { ExportId = exportIdText, Success = true, MessageId = Guid.Empty };
        }

        // A new record with lines: deliver this month's lines.
        var payload = new { exportId = exportIdText, lines = (IReadOnlyList<PayrollExportLine>)monthLines, exportedAt = exportedAt.UtcDateTime };
        var messageId = await WriteToOutboxAsync("payroll", payload, ct);

        var client = _httpClientFactory.CreateClient();
        try
        {
            var response = await client.PostAsJsonAsync($"{_mockPayrollUrl}/api/payroll/receive", payload, ct);
            var success = response.IsSuccessStatusCode;

            await UpdateOutboxStatusAsync(messageId, success ? "delivered" : "failed", ct);
            _logger.LogInformation("Payroll export {ExportId}: {Status}", exportIdText, success ? "delivered" : "failed");

            // The export RECORD (the lock) is committed regardless of delivery success: a failed
            // downstream POST leaves a 'failed' outbox_messages envelope for ops, NOT an unlocked
            // month. Success here reflects the (best-effort) delivery, not the lock.
            return new ExportResult { ExportId = exportIdText, Success = success, MessageId = messageId };
        }
        catch (Exception ex)
        {
            await UpdateOutboxStatusAsync(messageId, "failed", ct, ex.Message);
            _logger.LogError(ex, "Payroll export {ExportId} delivery failed (record committed)", exportIdText);
            return new ExportResult { ExportId = exportIdText, Success = false, MessageId = messageId };
        }
    }

    // -------------------------------------------------------------------
    //  In-tx helpers
    // -------------------------------------------------------------------

    /// <summary>
    /// B2 — re-locks the approval period row (<c>FOR UPDATE</c>) and re-asserts
    /// <c>status='APPROVED'</c>. The held row lock blocks a concurrent reopen's status flip from
    /// committing until this export tx commits, closing the export↔reopen TOCTOU window. A period
    /// that is missing or not APPROVED at this point aborts the whole export tx.
    ///
    /// <para><b>S147 / TASK-14716 fix-up 1 (ruling R-G2), exact since fix-up 2 (ruling R-G8) — the period IS the
    /// whole exported month.</b> Since the period became required, it is what makes every export "an approved month
    /// with two signers"; so the locked row must be the approval of THIS month: its <c>employee_id</c> equals the
    /// exported employee (Ordinal), and it is the exported whole calendar month — <c>period_start</c> is the 1st and
    /// <c>period_end</c> the last day of the key's <c>(Year, Month)</c>. A period that merely lies inside the month
    /// (for example a legacy <c>WEEKLY</c> approval of 6–12 April for April's lines) is not the month and is refused:
    /// calculating exports take only whole months (ADR-034 D3 amendment 2), and <c>/calculate-and-export</c> refuses
    /// any other period before it reads an approval (<c>Program.cs:296</c>, <c>RefusePeriodNotAMonth</c>). Otherwise
    /// the export throws the existing conflict (→ 409, <see cref="PeriodNotTheExportedMonthMessage"/>) and rolls back.
    /// The check runs right after the not-found check and before the status and four-eyes checks: another period's
    /// approval says nothing about this month, whatever its status. On <c>/calculate-and-export</c> it always holds
    /// by construction (the period is read by the request's employee and exact whole-month dates, and every line
    /// belongs to that employee and month); it guards any other caller of <see cref="ExportAsync"/>.</para>
    ///
    /// <para><b>The payroll checkpoint of four-eyes (SEC-053, owner ruling OQ-1 = (a); SEC-009; QUAL-246).</b>
    /// Payroll is where an approval turns into money, so it re-checks the two segregation-of-duties rules on the
    /// locked row rather than trusting that every path that wrote <c>APPROVED</c> enforced them: the approver
    /// (<c>approved_by</c>) must be neither the month's sender nor its employee. The rule has one home,
    /// <see cref="PayrollFourEyesException.FailedClause"/>, which <c>/calculate-and-export</c> also runs at admission,
    /// before calculating, on the row it reads; this re-check under the row lock is the race guard for an approval
    /// that changed after admission. A match throws <see cref="PayrollFourEyesException"/> (→ 409
    /// <c>payroll-four-eyes</c>, the same answer as admission's), which rolls the whole export back. It runs last,
    /// after the status check: a month that is not APPROVED is refused for that.</para>
    /// </summary>
    private static async Task AssertPeriodApprovedForUpdateAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid periodId, ExportMonthKey key, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT status, approved_by, employee_approved_by, submitted_by, employee_id, period_start, period_end
              FROM approval_periods
             WHERE period_id = @periodId
               FOR UPDATE
            """, conn, tx);
        cmd.Parameters.AddWithValue("periodId", periodId);

        // The sender stamps are read raw: who the sender is (employee_approved_by, else submitted_by) is decided in
        // PayrollFourEyesException.FailedClause, the one home admission also calls (RES-003 item 4).
        string? status = null;
        string? approvedBy = null;
        string? employeeApprovedBy = null;
        string? submittedBy = null;
        string? employeeId = null;
        var periodStart = default(DateOnly);
        var periodEnd = default(DateOnly);
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            if (await reader.ReadAsync(ct))
            {
                status = reader.GetString(0);
                approvedBy = reader.IsDBNull(1) ? null : reader.GetString(1);
                employeeApprovedBy = reader.IsDBNull(2) ? null : reader.GetString(2);
                submittedBy = reader.IsDBNull(3) ? null : reader.GetString(3);
                employeeId = reader.GetString(4);
                periodStart = reader.GetFieldValue<DateOnly>(5);
                periodEnd = reader.GetFieldValue<DateOnly>(6);
            }
        }

        if (status is null)
        {
            throw new PayrollExportConflictException(
                $"Approval period '{periodId}' (employee '{key.EmployeeId}', {key.Year}-{key.Month:D2}) not found at export time.");
        }
        // S147 TASK-14716 fix-up 1 (R-G2), made exact by fix-up 2 (R-G8): the locked period must BE the exported
        // month's own approval — the same employee, and that whole calendar month (start = the 1st, end = the last
        // day) — before its status or approver means anything. A period merely inside the month (a legacy WEEKLY
        // approval of 6–12 April for April's lines) is not the month: calculating exports take only whole months
        // (ADR-034 D3 amendment 2; /calculate-and-export refuses any other period before reading an approval,
        // RefusePeriodNotAMonth in Payroll Program.cs).
        var monthStart = new DateOnly(key.Year, key.Month, 1);
        var monthEnd = new DateOnly(key.Year, key.Month, DateTime.DaysInMonth(key.Year, key.Month));
        if (!string.Equals(employeeId, key.EmployeeId, StringComparison.Ordinal)
            || periodStart != monthStart
            || periodEnd != monthEnd)
        {
            throw new PayrollExportConflictException(PeriodNotTheExportedMonthMessage(
                periodId, employeeId!, periodStart, periodEnd, key.EmployeeId, key.Year, key.Month));
        }
        if (!string.Equals(status, "APPROVED", StringComparison.Ordinal))
        {
            throw new PayrollExportConflictException(
                $"Approval period '{periodId}' is '{status}', not APPROVED, at export time; payroll export aborted.");
        }
        if (PayrollFourEyesException.FailedClause(approvedBy, employeeApprovedBy, submittedBy, employeeId) is { } clause)
        {
            throw new PayrollFourEyesException(periodId, clause);
        }
    }

    /// <summary>
    /// S147 / TASK-14716 fix-up 1 (ruling R-G2) — the message of the <see cref="PayrollExportConflictException"/>
    /// (→ 409 <c>payroll-export-conflict</c>) thrown when the export's approval period is not the approval of the
    /// month being exported: another employee's, or not exactly that whole calendar month (another month, or a
    /// shorter period inside it; fix-up 2, R-G8). It names the period id, the period's employee and dates, and the
    /// exported employee and month. Public so a test can assert it exactly.
    /// Unreachable through <c>/calculate-and-export</c>, which reads the period by the request's own employee and
    /// month; it is a programming-error guard for any other caller of <see cref="ExportAsync"/>.
    /// </summary>
    public static string PeriodNotTheExportedMonthMessage(
        Guid periodId, string periodEmployeeId, DateOnly periodStart, DateOnly periodEnd,
        string exportEmployeeId, int year, int month) =>
        $"Approval period '{periodId}' belongs to employee '{periodEmployeeId}', " +
        $"{periodStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.." +
        $"{periodEnd.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}, but the export is for employee " +
        $"'{exportEmployeeId}', {year.ToString("D4", CultureInfo.InvariantCulture)}-" +
        $"{month.ToString("D2", CultureInfo.InvariantCulture)}: the period is not the exported month's own approval " +
        "(an export must come from that month's approval); payroll export aborted.";

    /// <summary>
    /// S145 / TASK-14512 Do 7 — closes the reopen-vs-export race on the PREVIOUS month (adjudicator R-4 on
    /// TASK-14509). Re-reads the previous month's approval status under <c>SELECT … FOR SHARE</c> inside
    /// the export transaction and requires <c>APPROVED</c>; a missing row or any other status throws
    /// <see cref="PriorMonthNotApprovedException"/>, which rolls the whole export back.
    ///
    /// <para>
    /// <b>The race (plain language).</b> October's first week holds September's last days, so October is
    /// calculated only while September is APPROVED (TASK-14512 Do 2). A reopen of September locks
    /// September's approval row and, in the same transaction, writes a worklist row for October if October
    /// is already exported. Without this recheck an October export could read September as APPROVED a
    /// moment before the reopen committed, the reopen could read "October not exported" a moment before the
    /// export committed, and both would commit: October paid on a September being withdrawn, and no
    /// worklist row telling HR.
    /// </para>
    ///
    /// <para>
    /// <b>Why a row lock, and why it is enough.</b> A plain SELECT under READ COMMITTED would not wait for
    /// the reopen. <c>FOR SHARE</c> conflicts with the reopen's <c>FOR UPDATE</c> on the same row, so the
    /// two transactions serialize: if the reopen holds the row, this read waits for its commit and then
    /// reads the committed status (DRAFT) and refuses; if this export holds the row, the reopen waits until
    /// the export commits and then — its next statement seeing committed data — finds October's export
    /// record and writes the worklist row. <c>FOR SHARE</c> rather than <c>FOR UPDATE</c> because the export
    /// only reads the row: two exports may share it, and nothing here ever upgrades the lock.
    /// </para>
    ///
    /// <para>
    /// <b>Lock order.</b> This is taken before the current month's row lock
    /// (<see cref="AssertPeriodApprovedForUpdateAsync"/>), so every export locks an earlier month before a
    /// later one. The reopen takes its advisory locks (which no export takes) and then exactly one approval
    /// row lock, its own month's, before it reads the export records (a plain read, no lock). No
    /// transaction ever holds a later month's approval row while waiting for an earlier one's, so no wait
    /// cycle can form.
    /// </para>
    /// </summary>
    private static async Task AssertPriorMonthApprovedForShareAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        string employeeId, DateOnly periodStart, DateOnly periodEnd, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT status FROM approval_periods
            WHERE employee_id = @employeeId AND period_start = @periodStart AND period_end = @periodEnd
            FOR SHARE
            """, conn, tx);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        cmd.Parameters.AddWithValue("periodStart", periodStart);
        cmd.Parameters.AddWithValue("periodEnd", periodEnd);
        var status = await cmd.ExecuteScalarAsync(ct) as string;

        if (!string.Equals(status, "APPROVED", StringComparison.Ordinal))
        {
            throw new PriorMonthNotApprovedException(
                periodStart,
                periodEnd,
                $"Payroll export aborted: the previous month of employee '{employeeId}' " +
                $"({periodStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.." +
                $"{periodEnd.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}) is " +
                $"'{status ?? "(no approval row)"}', not " +
                "APPROVED, at export time (re-checked under a row lock; it was withdrawn after the calculation " +
                "read it). Nothing was exported.");
        }
    }

    /// <summary>
    /// Inserts the lock/manifest record with <c>ON CONFLICT (employee_id, year, month) DO NOTHING
    /// RETURNING export_id</c>. Returns the new export id on a first write, or <c>null</c> when the
    /// UNIQUE key already exists (the caller then reads + hash-compares for idempotency).
    /// <para>S147 / TASK-14716: <paramref name="periodId"/> is the export's required approval period, so every record
    /// written from now on carries one. The column stays nullable for the records the retired raw routes wrote.</para>
    /// </summary>
    private static async Task<Guid?> TryInsertRecordAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, ExportMonthKey key, Guid periodId, PayrollExportContext context,
        DateTimeOffset exportedAt, string contentHash, string manifestJson, RecordedBalances? balances,
        CancellationToken ct)
    {
        var exportId = Guid.NewGuid();
        // S146 TASK-14605 (C1): the three balance columns and the nine flex_* columns in this one statement, all set as
        // the CHECK payroll_export_records_balances_paired requires (a calculating route's tracked month; the flex outcome,
        // RecordedFlexOutcome) or all null (UNTRACKED, or no flex-ledger write); the CHECK refuses anything between.
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO payroll_export_records (
                export_id, period_id, employee_id, year, month, exported_at,
                original_lines, current_effective_lines, content_hash, source,
                opening_balance, closing_balance, balance_provenance,
                flex_cap_state, flex_cap_removed_hours, flex_exit_kind, flex_exit_date,
                flex_exit_forfeited_hours, flex_exit_deficit_hours, flex_minus_cap_breach_hours,
                flex_daily_cap_excess_hours, flex_membership_stretches
            ) VALUES (
                @exportId, @periodId, @employeeId, @year, @month, @exportedAt,
                @originalLines::jsonb, @currentLines::jsonb, @contentHash, @source,
                @openingBalance, @closingBalance, @balanceProvenance,
                @flexCapState, @flexCapRemovedHours, @flexExitKind, @flexExitDate,
                @flexExitForfeitedHours, @flexExitDeficitHours, @flexMinusCapBreachHours,
                @flexDailyCapExcessHours, @flexMembershipStretches
            )
            ON CONFLICT (employee_id, year, month) DO NOTHING
            RETURNING export_id
            """, conn, tx);
        cmd.Parameters.Add(new NpgsqlParameter("openingBalance", NpgsqlDbType.Numeric) { Value = (object?)balances?.Opening ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("closingBalance", NpgsqlDbType.Numeric) { Value = (object?)balances?.Closing ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("balanceProvenance", NpgsqlDbType.Text) { Value = (object?)balances?.Provenance ?? DBNull.Value });
        PayrollExportRecordRepository.AddFlexOutcomeParameters(cmd, balances?.Outcome);
        cmd.Parameters.AddWithValue("exportId", exportId);
        cmd.Parameters.AddWithValue("periodId", periodId);
        cmd.Parameters.AddWithValue("employeeId", key.EmployeeId);
        cmd.Parameters.AddWithValue("year", key.Year);
        cmd.Parameters.AddWithValue("month", key.Month);
        cmd.Parameters.AddWithValue("exportedAt", exportedAt);
        cmd.Parameters.Add(new NpgsqlParameter("originalLines", NpgsqlDbType.Jsonb) { Value = manifestJson });
        cmd.Parameters.Add(new NpgsqlParameter("currentLines", NpgsqlDbType.Jsonb) { Value = manifestJson });
        cmd.Parameters.AddWithValue("contentHash", contentHash);
        cmd.Parameters.AddWithValue("source", context.Source);

        var result = await cmd.ExecuteScalarAsync(ct);
        return result is null or DBNull ? null : (Guid)result;
    }

    private static async Task<ExistingRecord> ReadExistingRecordAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, ExportMonthKey key, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT export_id, content_hash, opening_balance, closing_balance, balance_provenance,
                   flex_cap_state, flex_cap_removed_hours, flex_exit_kind, flex_exit_date,
                   flex_exit_forfeited_hours, flex_exit_deficit_hours, flex_minus_cap_breach_hours,
                   flex_daily_cap_excess_hours, flex_membership_stretches
            FROM payroll_export_records
            WHERE employee_id = @employeeId AND year = @year AND month = @month
            """, conn, tx);
        cmd.Parameters.AddWithValue("employeeId", key.EmployeeId);
        cmd.Parameters.AddWithValue("year", key.Year);
        cmd.Parameters.AddWithValue("month", key.Month);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            // Should not happen (we got here on a UNIQUE conflict), but fail loud if it does.
            throw new PayrollExportConflictException(
                $"Payroll export record for employee '{key.EmployeeId}' {key.Year}-{key.Month:D2} vanished mid-transaction.");
        }
        return new ExistingRecord(
            reader.GetGuid(0),
            reader.GetString(1),
            reader.IsDBNull(2) ? null : reader.GetDecimal(2),
            reader.IsDBNull(3) ? null : reader.GetDecimal(3),
            reader.IsDBNull(4) ? null : reader.GetString(4),
            new RecordedFlexColumns(
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetDecimal(6),
                reader.IsDBNull(7) ? null : reader.GetString(7),
                reader.IsDBNull(8) ? null : reader.GetFieldValue<DateOnly>(8),
                reader.IsDBNull(9) ? null : reader.GetDecimal(9),
                reader.IsDBNull(10) ? null : reader.GetDecimal(10),
                reader.IsDBNull(11) ? null : reader.GetDecimal(11),
                reader.IsDBNull(12) ? null : reader.GetDecimal(12),
                reader.IsDBNull(13) ? null : reader.GetString(13)));
    }

    /// <summary>
    /// S147 / TASK-14715 (R-17; fix-up 1, R-F1) — whether the month already has a record, read inside the export
    /// transaction after the ledger lock and the approval checks. Asked only for an <c>UNTRACKED</c> month with no
    /// lines. Every writer of <c>payroll_export_records</c> takes the employee's ledger lock before it touches a record
    /// (the second statement of its transaction, after the shared pay-inputs lock), so this read sees every record
    /// committed before the lock was granted, and none can appear until the transaction ends.
    /// </summary>
    private static async Task<bool> MonthHasRecordAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, ExportMonthKey key, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT EXISTS (
                SELECT 1 FROM payroll_export_records
                WHERE employee_id = @employeeId AND year = @year AND month = @month)
            """, conn, tx);
        cmd.Parameters.AddWithValue("employeeId", key.EmployeeId);
        cmd.Parameters.AddWithValue("year", key.Year);
        cmd.Parameters.AddWithValue("month", key.Month);
        return await cmd.ExecuteScalarAsync(ct) is true;
    }

    /// <summary>
    /// S146 / TASK-14605 (R-16; contract 8), widened by R-5a-139 — the same-hash re-run's flex compare: what this export
    /// would write beside its lines must equal what the record holds. A tracked month matches only when the recorded
    /// opening, provenance and closing equal the derived opening, its provenance and the computed closing, AND the nine
    /// recorded <c>flex_*</c> columns equal the month's flex outcome (<see cref="FlexLedgerWrite.FlexOutcome"/>, the
    /// values the INSERT would bind): decimals compared as numbers, the kinds and the stretches text ordinally, a NULL
    /// equal only to a NULL. The dated exit list is not a column and is not compared; the last exit's kind and date and
    /// the two exit sums, which are, stand for it. <c>UNTRACKED</c> matches an all-null record (the triple and the nine)
    /// and ignores the computed closing (a month before the ledger start keeps no balance and no flex outcome, whether
    /// its record came from a case-3a calculating export, S147 TASK-14715, or from the retired raw routes, so there is
    /// nothing to compare it with). A mismatch answers the "use a correction" 409, and a correction can always clear it:
    /// this compare runs only for a calculation that settled flex or ran <c>UNTRACKED</c> (a month with no EMPLOYED day
    /// sends no flex-ledger write and never reaches it), and a correction of a tracked month rewrites the triple and the
    /// nine from its own recalculation (<see cref="PayrollExportRecordRepository.UpdateCorrectedRecordAsync"/>).
    /// </summary>
    private static bool RecordedFlexMatches(FlexLedgerWrite flex, ExistingRecord recorded)
    {
        if (flex.IsUntracked)
        {
            return recorded.OpeningBalance is null
                && recorded.ClosingBalance is null
                && recorded.Provenance is null
                && recorded.Flex == RecordedFlexColumns.Of(null);
        }

        return recorded.OpeningBalance == flex.OpeningBalance
            && recorded.ClosingBalance == flex.ClosingBalance
            && string.Equals(recorded.Provenance, flex.Provenance, StringComparison.Ordinal)
            && recorded.Flex == RecordedFlexColumns.Of(flex.FlexOutcome);
    }

    private static InvalidOperationException MissingBalance(FlexLedgerWrite flex, string which) =>
        new($"PayrollExportService.ExportAsync: the calculating route's flex-ledger write for employee " +
            $"'{flex.EmployeeId}' {flex.Year}-{flex.Month:D2} is {flex.Provenance} but carries no {which} balance; " +
            "a tracked month always has both. Nothing was written.");

    /// <summary>
    /// The one <c>(employee, year, month)</c> an export call writes (S147 TASK-14716, owner ruling R-G9; until then
    /// <c>ExportGroupKey</c>, one of several groups per call). Its string member compares Ordinal (the record's
    /// default equality), as the record's UNIQUE key does.
    /// </summary>
    private readonly record struct ExportMonthKey(string EmployeeId, int Year, int Month);

    /// <summary>The month of a line: its employee and the calendar month of its <c>PeriodStart</c>.</summary>
    private static ExportMonthKey MonthKeyOf(PayrollExportLine line) =>
        new(line.EmployeeId, line.PeriodStart.Year, line.PeriodStart.Month);

    private sealed record RecordedBalances(decimal Opening, decimal Closing, string Provenance, RecordedFlexOutcome Outcome);

    private sealed record ExistingRecord(
        Guid ExportId, string ContentHash, decimal? OpeningBalance, decimal? ClosingBalance, string? Provenance,
        RecordedFlexColumns Flex);

    /// <summary>
    /// The nine <c>flex_*</c> columns of one record, each nullable as the column is: what a record holds, or what an export
    /// would write (<see cref="Of"/>), for <see cref="RecordedFlexMatches"/>. Value equality, member by member, with each
    /// member's default comparer: a <c>decimal</c> compares as a number (<c>2.0</c> equals <c>2.00</c>), a string
    /// ordinally, and a null equals only a null.
    /// </summary>
    private readonly record struct RecordedFlexColumns(
        string? CapState,
        decimal? CapRemovedHours,
        string? ExitKind,
        DateOnly? ExitDate,
        decimal? ExitForfeitedHours,
        decimal? ExitDeficitHours,
        decimal? MinusCapBreachHours,
        decimal? DailyCapExcessHours,
        string? MembershipStretches)
    {
        /// <summary>
        /// The nine values an export writes for <paramref name="outcome"/>, exactly as
        /// <see cref="PayrollExportRecordRepository.AddFlexOutcomeParameters"/> binds them: all null for <c>null</c>.
        /// </summary>
        public static RecordedFlexColumns Of(RecordedFlexOutcome? outcome) => new(
            outcome?.CapState,
            outcome?.CapRemovedHours,
            outcome?.LastExitKind,
            outcome?.LastExitDate,
            outcome?.ExitForfeitedHours,
            outcome?.ExitDeficitHours,
            outcome?.MinusCapBreachHours,
            outcome?.DailyCapExcessHours,
            outcome?.FlexMembershipStretches);
    }

    // ADR-033 slice 1b — one of three independent locks (the others: the D13 go-live gate keeps
    // the emitter dormant pre-launch; no delivery path is wired to settlement lines this sprint).
    // This is the OUTBOUND guard: settlement export lines must not enter outbox_messages this
    // sprint, and a placeholder sentinel lønart must NEVER be deliverable even once delivery is
    // later enabled. Refuse LOUDLY (throw) rather than silently drop — a silent drop would hide a
    // real misconfigured delivery attempt.
    private void GuardSettlementLineDelivery(IReadOnlyList<PayrollExportLine> lines)
    {
        foreach (var line in lines)
        {
            // Discriminator strength (Step-7a FIX 4 — future-hardening). The `SLS_TBD_` sentinel-wage_type
            // prefix is the NON-bypassable guard for slice 1b: the emitter ALWAYS stamps the sentinel
            // lønart on a §24 line, so an `isSentinel` match below cannot be omitted by a caller. The
            // SourceTimeType == VACATION_SETTLEMENT_PAYOUT check is only a SECONDARY discriminator that IS
            // caller-omissible (a caller could construct a settlement line without setting SourceTimeType).
            // ⇒ When a FUTURE slice wires real delivery and replaces the sentinel with a real §24 SLS code,
            // the sentinel match disappears and this guard would rest on the omissible SourceTimeType
            // alone — at that point the discriminator MUST be strengthened to a non-omissible typed
            // line-kind (or settlement lines must move to a dedicated settlement delivery path). No
            // behavior change this sprint (the sentinel is still the load-bearing, unconditional refusal).
            var isSentinel = line.WageType is not null
                && line.WageType.StartsWith(SettlementSentinelWageTypePrefix, StringComparison.Ordinal);
            var isSettlementLine = isSentinel
                || string.Equals(line.SourceTimeType, SettlementPayoutTimeType, StringComparison.Ordinal);

            if (!isSettlementLine)
                continue;

            // The placeholder sentinel lønart is unverified against SLS — refuse unconditionally,
            // regardless of the delivery flag.
            if (isSentinel)
            {
                throw new InvalidOperationException(
                    $"Settlement export line delivery is disabled (ADR-033 slice 1b): placeholder sentinel " +
                    $"lønart wage_type='{line.WageType}' can never enter the outbox.");
            }

            // Non-sentinel settlement line: gated by config, fail-closed (absent/not-"true" ⇒ disabled).
            if (!SettlementLineDeliveryEnabled())
            {
                throw new InvalidOperationException(
                    $"Settlement export line delivery is disabled (ADR-033 slice 1b); line " +
                    $"wage_type='{line.WageType}' cannot enter the outbox. Set '{SettlementLineDeliveryEnabledKey}'=true to enable.");
            }
        }
    }

    private bool SettlementLineDeliveryEnabled() =>
        string.Equals(_configuration[SettlementLineDeliveryEnabledKey], "true", StringComparison.Ordinal);

    private async Task<Guid> WriteToOutboxAsync(string destination, object payload, CancellationToken ct)
    {
        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);

        var messageId = Guid.NewGuid();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO outbox_messages (message_id, destination, payload, status)
            VALUES (@messageId, @destination, @payload::jsonb, 'pending')
            """, conn);
        cmd.Parameters.AddWithValue("messageId", messageId);
        cmd.Parameters.AddWithValue("destination", destination);
        cmd.Parameters.AddWithValue("payload", JsonSerializer.Serialize(payload));

        await cmd.ExecuteNonQueryAsync(ct);
        return messageId;
    }

    private async Task UpdateOutboxStatusAsync(Guid messageId, string status, CancellationToken ct, string? error = null)
    {
        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);

        var sql = status == "delivered"
            ? "UPDATE outbox_messages SET status = @status, delivered_at = NOW(), attempt_count = attempt_count + 1 WHERE message_id = @messageId"
            : "UPDATE outbox_messages SET status = @status, last_attempt_at = NOW(), attempt_count = attempt_count + 1, error_message = @error WHERE message_id = @messageId";

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("messageId", messageId);
        cmd.Parameters.AddWithValue("status", status);
        if (status != "delivered")
            cmd.Parameters.AddWithValue("error", (object?)error ?? DBNull.Value);

        await cmd.ExecuteNonQueryAsync(ct);
    }
}

/// <summary>
/// S90 / TASK-9002 — the actor/source/period context threaded into the atomic
/// <see cref="PayrollExportService.ExportAsync(IReadOnlyList{PayrollExportLine}, PayrollExportContext, CancellationToken)"/>.
///
/// <para>
/// <see cref="PeriodId"/> is REQUIRED (S147 / TASK-14716, SEC-054 step 2): the export re-asserts
/// <c>status='APPROVED'</c> on it under <c>FOR UPDATE</c>, with the four-eyes checkpoint (B2), for every
/// export. The raw <c>/export</c> + <c>/export-period</c>, which bypassed approval by passing a null
/// <see cref="PeriodId"/>, were retired; <see cref="PayrollExportService.ExportAsync"/> now throws for a
/// context without one (<see cref="PayrollExportService.NoPeriodMessage"/>).
/// </para>
/// </summary>
public sealed class PayrollExportContext
{
    /// <summary>
    /// The approval period of the month being exported; required (S147 / TASK-14716). Nullable only so that a
    /// missing one reaches <see cref="PayrollExportService.ExportAsync"/>'s explicit refusal (null or
    /// <see cref="Guid.Empty"/> throws before anything is read or written) rather than a silent default.
    /// </summary>
    public Guid? PeriodId { get; init; }

    /// <summary>
    /// S145 / TASK-14512 Do 7 — the previous month's pay period the calculation's admission required to be
    /// APPROVED (calculate-and-export only, from <c>PeriodCalculationOutcome.PriorMonthApprovalRequired</c>);
    /// <c>null</c> when the check did not apply. When set, the export
    /// re-checks that approval under a row lock, before the current month's, inside its transaction.
    /// </summary>
    public (DateOnly PeriodStart, DateOnly PeriodEnd)? PriorMonthToRecheck { get; init; }

    /// <summary>
    /// S146 / TASK-14605 (QUAL-188; R-3, R-14, R-16) — the calculating route's flex-ledger write: the record's
    /// identity, the derived opening and provenance, the computed closing, the month's flex outcome (ADR-043 D6), the
    /// calculation's clip list (QUAL-284), and the under-lock recheck. Set ONLY by
    /// <c>/calculate-and-export</c>, from <see cref="PeriodCalculationService.FlexLedgerWriteFor"/>, for a month
    /// holding an EMPLOYED day, which is the only month that route exports. <c>null</c> only on a direct service
    /// call (no route sends one since the raw routes were retired, S147 TASK-14716); its record then holds null
    /// balances.
    /// </summary>
    public FlexLedgerWrite? FlexLedger { get; init; }

    /// <summary>
    /// The pay-inputs recheck (S148 PIL, B-2): the calculation's derivation run again and compared with what it froze,
    /// called inside the export transaction right after the flex recheck, under the shared pay-inputs lock. It throws
    /// <see cref="PayInputsChangedException"/> (409 <c>payroll-inputs-changed</c>) or
    /// <see cref="RecordingConfigUnavailableException"/> (503). It takes only a cancellation token because its reads run on
    /// connections of their own, never in the export's transaction (Block C (3)). Set by <c>/calculate-and-export</c> from
    /// <see cref="PeriodCalculationService.PayInputsRecheckFor"/>, and required whenever <see cref="FlexLedger"/> is set:
    /// <see cref="PayrollExportService.ExportAsync"/> refuses a calculating-route export without it before its
    /// transaction opens, so no calculating export records without the check.
    /// </summary>
    public Func<CancellationToken, Task>? PayInputsRecheck { get; init; }

    /// <summary>
    /// S146 Step 7a (R-54; TASK-14610) — the manifest of the calculation whose figures this export stores
    /// (ADR-016 D10), carried onto <see cref="PayrollExportGenerated.ManifestId"/>: calculate-and-export only.
    /// Required whenever <see cref="FlexLedger"/> is set — <see cref="PayrollExportService.ExportAsync"/>
    /// refuses a calculating-route export that names no manifest (null or <see cref="Guid.Empty"/>), before its
    /// transaction opens, because a record with no lines (the employed zero-line month) has no other carrier of the
    /// link.
    /// </summary>
    public Guid? ManifestId { get; init; }

    /// <summary>
    /// The originating endpoint: CALCULATE_AND_EXPORT. (EXPORT and EXPORT_PERIOD remain only on records the raw
    /// routes wrote before they were retired in S147 TASK-14716.)
    /// </summary>
    public required string Source { get; init; }

    /// <summary>The acting user (JWT sub) for the audit row + the event actor field.</summary>
    public string? ActorId { get; init; }

    /// <summary>The acting role for the event actor field.</summary>
    public string? ActorRole { get; init; }

    /// <summary>The target employee's resolved org (employee → primary_org_id) for the audit row.</summary>
    public string? ResolvedTargetOrgId { get; init; }

    public Guid? CorrelationId { get; init; }
}

/// <summary>
/// S146 / TASK-14605 (QUAL-188; rulings R-3, R-14, R-16) — what the calculating route hands
/// <see cref="PayrollExportService.ExportAsync"/> about the month's flex balance.
///
/// <para>
/// <b>Plain language.</b> The calculation derived the month's opening balance from the recorded ledger before it
/// ran, and the engine returned the closing. The export stores both on the month's record, but only after checking,
/// under the per-employee ledger lock, that the ledger still gives the same opening: if another export or a
/// correction recorded the previous month in between, the stored balance would be built on a stale opening, so the
/// export refuses (<c>payroll-ledger-changed</c>) and the caller retries.
/// </para>
///
/// <para>
/// <b>Members.</b> The record's identity (<see cref="EmployeeId"/>, <see cref="Year"/>, <see cref="Month"/>), so a
/// month with an EMPLOYED day but no lines still writes its record (R-3); the derived
/// <see cref="OpeningBalance"/> and <see cref="Provenance"/> and the computed <see cref="ClosingBalance"/> (both
/// balances null under <c>UNTRACKED</c>, which is never stored); the month's <see cref="FlexOutcome"/>, stored beside
/// the balances and mirrored onto the event; the calculation's clip list
/// (<see cref="ClippedAbsences"/>), which rides the event beside the balances; and <see cref="RecheckUnderLock"/>, the
/// derivation's in-transaction re-run, owned by <see cref="PeriodCalculationService"/>
/// (<see cref="PeriodCalculationService.RecheckFlexOpeningUnderLockAsync"/>), which the export calls right after the
/// ledger lock. Built by <see cref="PeriodCalculationService.FlexLedgerWriteFor"/>.
/// </para>
/// </summary>
public sealed class FlexLedgerWrite
{
    /// <summary>The employee of the record.</summary>
    public required string EmployeeId { get; init; }

    /// <summary>The record's year (the calendar month of the period start).</summary>
    public required int Year { get; init; }

    /// <summary>The record's month (1..12).</summary>
    public required int Month { get; init; }

    /// <summary><c>LEDGER_START</c>, <c>CHAINED</c>, <c>REHIRE</c> or <c>UNTRACKED</c>.</summary>
    public required string Provenance { get; init; }

    /// <summary>The derived opening balance; <c>null</c> under <c>UNTRACKED</c>.</summary>
    public decimal? OpeningBalance { get; init; }

    /// <summary>
    /// The engine's closing balance (<c>Flex.NewBalance</c>: the month settled stretch by stretch, never cut down to a
    /// cap; ADR-043 D6); <c>null</c> under <c>UNTRACKED</c>.
    /// </summary>
    public decimal? ClosingBalance { get; init; }

    /// <summary>
    /// The month's flex outcome (<see cref="RecordedFlexOutcome.From"/> of the calculation's result): stored in the
    /// record's nine <c>flex_*</c> columns in the same INSERT as the balances, and mirrored with the dated exit list onto
    /// <see cref="PayrollExportGenerated"/> (DV-3, NR-1). <c>null</c> under <c>UNTRACKED</c>; a tracked write without it
    /// is refused before anything is written.
    /// </summary>
    public RecordedFlexOutcome? FlexOutcome { get; init; }

    /// <summary>
    /// The calculation's clip list (<see cref="PeriodCalculationResult.ClippedAbsences"/>; QUAL-284, NR-1), carried onto
    /// <see cref="PayrollExportGenerated.ClippedAbsences"/>; not stored on the record. <c>null</c> when no row was clipped.
    /// Set under <c>UNTRACKED</c> too: the month's <c>ABSENCE_CALC</c> lines are bounded whether or not flex is tracked.
    /// </summary>
    public IReadOnlyList<ClippedAbsence>? ClippedAbsences { get; init; }

    /// <summary>
    /// The derivation's re-run on in-transaction reads, called inside the export transaction right after the
    /// ledger lock; throws <see cref="FlexLedgerRefusalException"/> <c>payroll-ledger-changed</c> when the ledger
    /// no longer gives the (opening, provenance) the calculation used.
    /// </summary>
    public required Func<NpgsqlConnection, NpgsqlTransaction, CancellationToken, Task> RecheckUnderLock { get; init; }

    /// <summary>True under <c>UNTRACKED</c>: no balance is stored.</summary>
    public bool IsUntracked => string.Equals(Provenance, FlexLedgerOpening.Untracked, StringComparison.Ordinal);
}

/// <summary>
/// S90 / TASK-9002 — a 409-mappable conflict raised by the atomic export path: a month-spanning
/// line, a period that is not the exported month's own approval (S147 R-G2/R-G8), a period not found
/// or not APPROVED at export time (B2), or a same-key/different-content re-export (idempotency). The
/// endpoint maps this to a 409 <c>payroll-export-conflict</c>. A four-eyes failure is not one of these: it
/// is <see cref="PayrollFourEyesException"/>, with its own kind (QUAL-246).
/// </summary>
public sealed class PayrollExportConflictException : Exception
{
    public PayrollExportConflictException(string message) : base(message) { }
}

/// <summary>
/// The pay-inputs recheck refused a recording (S148 PIL, refinement B-2): under the pay-inputs lock, the inputs the
/// calculation used are no longer what a fresh derivation gives (a pay input dated into the month changed between the
/// calculation and the recording), or the fresh derivation cannot cover a day of the month. Raised by
/// <see cref="PeriodCalculationService.RecheckPayInputsUnderLockAsync"/> inside the export's or the correction's
/// transaction, which rolls back: nothing is recorded, and only the calculation's own manifest stays.
///
/// <para><b>The response.</b> Both calculating routes answer 409 <c>{ success:false, error, kind:"payroll-inputs-changed",
/// month:"yyyy-MM" }</c>: <c>error</c> is the route's fixed sentence (<see cref="ExportSentence"/> or
/// <see cref="CorrectionSentence"/>; no employee id, no date and no value), <c>month</c> the recorded month, a pay month,
/// never an employment date (ADR-040 D7). <see cref="Exception.Message"/> is the diagnostic for the server log (the first
/// difference: which member and which piece) and never reaches a response. It derives from <see cref="Exception"/>
/// directly, so no other export-time arm can catch it.</para>
/// </summary>
public sealed class PayInputsChangedException : Exception
{
    /// <summary>The discriminator of the host's 409 body.</summary>
    public const string KindValue = "payroll-inputs-changed";

    /// <summary>The 409 sentence on <c>/calculate-and-export</c> (contract).</summary>
    public const string ExportSentence =
        "The inputs this calculation used changed while it was being recorded; calculate the month again. Nothing was " +
        "exported and no export record was written.";

    /// <summary>The 409 sentence on <c>/recalculate</c> (contract).</summary>
    public const string CorrectionSentence =
        "The inputs this correction used changed while it was being recorded; run the correction again. Nothing was " +
        "corrected and the export record is unchanged.";

    public PayInputsChangedException(DateOnly month, string errorSentence, string message)
        : base(message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorSentence);
        Month = new DateOnly(month.Year, month.Month, 1);
        ErrorSentence = errorSentence;
    }

    /// <summary>The first day of the month whose recording was refused.</summary>
    public DateOnly Month { get; }

    /// <summary>The month as the host's 409 body carries it (<c>yyyy-MM</c>).</summary>
    public string MonthText => Month.ToString(FlexLedgerRefusalException.MonthFormat, CultureInfo.InvariantCulture);

    /// <summary>The route's fixed sentence of the host's 409 body.</summary>
    public string ErrorSentence { get; }
}

/// <summary>
/// The pay-inputs recheck could not read the agreement configuration while a month was being recorded (S148 PIL; the
/// lookup's <see cref="ConfigLookupUnavailableException"/>, kept as <see cref="Exception.InnerException"/>). A failed read
/// is never a pass: the export's or the correction's transaction rolls back and nothing is recorded. Both calculating
/// routes answer it with the recording-time 503 <c>payroll-config-unavailable</c>, whose sentence is true at recording
/// time (the calculation and its manifest exist). It does not derive from <see cref="ConfigLookupUnavailableException"/>,
/// so the calculation-time arm, which says nothing was calculated, cannot catch it.
/// </summary>
public sealed class RecordingConfigUnavailableException : Exception
{
    public RecordingConfigUnavailableException(ConfigLookupUnavailableException innerException)
        : base("The agreement configuration could not be read by the pay-inputs recheck while a month was being " +
               "recorded; nothing was recorded.", innerException)
    {
    }
}

/// <summary>
/// The payroll checkpoint of four-eyes (SEC-053, owner ruling OQ-1 = (a); SEC-009; QUAL-246): a month whose approval
/// was given by the person who sent the month, or by the employee whose month it is, is not two people's decision, so
/// payroll does not pay it.
///
/// <para><b>Who the sender is.</b> <c>employee_approved_by</c> (the send / employee-approve stamp), else the legacy
/// <c>submitted_by</c>: the rule of the Backend's approve guard (<c>ApprovalSenderGuard.SenderOf</c>) and of its
/// transactional predicate (<c>COALESCE(employee_approved_by, submitted_by)</c>). Ids compare Ordinal, and a null or
/// empty id never matches, so a month with no sender stamp passes the sender half.</para>
///
/// <para><b>One predicate, two sites.</b> <see cref="FailedClause"/> is the rule's one home in Payroll (RES-003 item 4:
/// a hand-copied mirror of an approval predicate is where a guard gets dropped). <c>/calculate-and-export</c> runs it
/// at admission on the approval row it reads, before anything is calculated or written, and answers the 409 itself.
/// The export transaction runs it again on the row it locks <c>FOR UPDATE</c>, the race guard for an approval that
/// changed after admission, and throws this exception, which the route maps to the same 409. Both sites check the
/// sender equality first, then the employee equality.</para>
///
/// <para><b>The response.</b> 409 <c>{ success:false, error, kind:"payroll-four-eyes" }</c> with the fixed
/// <see cref="ErrorSentence"/>, the same for both clauses: no employee id, no date and no period id (ADR-040 D7). The
/// server log names the clause and the period id. <see cref="Exception.Message"/> is for diagnosis and never reaches a
/// response.</para>
/// </summary>
public sealed class PayrollFourEyesException : Exception
{
    /// <summary>The discriminator of the host's 409 body.</summary>
    public const string KindValue = "payroll-four-eyes";

    /// <summary>
    /// The fixed sentence of the host's 409 body, for either clause. It contains no date, no id and no digit, so it can
    /// never leak one. It claims only what is true at both sites: at admission nothing was calculated either, but at
    /// the export transaction the calculation's manifest already exists.
    /// </summary>
    public const string ErrorSentence =
        "The month cannot be exported to payroll: it was approved by the person who sent it, or by the employee " +
        "whose month it is. Payroll needs two different people behind every paid month, one who sends it and " +
        "another who approves it (four-eyes). Have the month reopened, sent again and approved by someone other " +
        "than its sender and its employee, then try again. Nothing was exported to payroll.";

    /// <summary>The clause for an approver who is the month's sender (four-eyes, SEC-053).</summary>
    public const string ApproverIsSender = "approver-is-sender";

    /// <summary>The clause for an approver who is the month's own employee (segregation of duties, SEC-009).</summary>
    public const string ApproverIsEmployee = "approver-is-employee";

    public PayrollFourEyesException(Guid periodId, string clause)
        : base(clause == ApproverIsSender
            ? $"Approval period '{periodId}' was approved by the person who sent it (four-eyes); payroll export aborted."
            : $"Approval period '{periodId}' was approved by its own employee (segregation of duties); payroll export aborted.")
    {
        PeriodId = periodId;
        Clause = clause;
    }

    /// <summary>The approval period that failed the check, for the server log only.</summary>
    public Guid PeriodId { get; }

    /// <summary><see cref="ApproverIsSender"/> or <see cref="ApproverIsEmployee"/>, for the server log only.</summary>
    public string Clause { get; }

    /// <summary>
    /// The four-eyes rule on an approval row's raw columns. Returns the clause that fails, checking the sender first
    /// (<see cref="ApproverIsSender"/>: <paramref name="approvedBy"/> equals <paramref name="employeeApprovedBy"/>, else
    /// <paramref name="submittedBy"/> when that is null) and then the employee (<see cref="ApproverIsEmployee"/>), or
    /// <c>null</c> when the approval is two people's decision. Call it only on an APPROVED row.
    /// </summary>
    public static string? FailedClause(
        string? approvedBy, string? employeeApprovedBy, string? submittedBy, string? employeeId)
    {
        if (SameActor(approvedBy, employeeApprovedBy ?? submittedBy))
            return ApproverIsSender;
        if (SameActor(approvedBy, employeeId))
            return ApproverIsEmployee;
        return null;
    }

    // Ordinal, and a null or empty id never matches (the Backend guards' rule).
    private static bool SameActor(string? a, string? b) =>
        !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) && string.Equals(a, b, StringComparison.Ordinal);
}

public sealed class ExportResult
{
    public required string ExportId { get; init; }
    public required bool Success { get; init; }
    public Guid MessageId { get; init; }
}
