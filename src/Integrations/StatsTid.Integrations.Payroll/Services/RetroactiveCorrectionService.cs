using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Outbox;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Interfaces;
using StatsTid.SharedKernel.Models;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StatsTid.Integrations.Payroll.Services;

/// <summary>
/// Service that re-runs PeriodCalculationService for a past period and produces
/// correction lines by diffing against a previous export. Supports retroactive
/// recalculation with full traceability and event sourcing.
///
/// <para>
/// Segmentation across boundaries (OK-version transitions, agreement-config
/// promotions, position-override effective dates, EU-WTD ruleset transitions,
/// etc.) is now driven entirely by the planner inside
/// <see cref="PeriodCalculationService"/>. This service does NOT segment
/// the period locally any more — it forwards the period as-is to the
/// calculation service, which calls <c>PeriodPlanner.Plan</c> and produces
/// a per-segment, per-line OK-stamped result (S20 wave 1+2 / TASK-2009 /
/// ADR-016 D6).
/// </para>
///
/// <para>
/// <strong>ADR-013 (no-cascade) preservation:</strong> enforced by the planner's
/// geometric bound — <c>PeriodPlanner.Plan</c> never expands the input window
/// (D4 alignment policy can only shrink it; <c>aligned-window</c> rules either
/// pass or reject) — combined with the engine's monthly flex settlement
/// (ADR-043), which reads only the month's own pieces and the opening payroll sends. The planner produces exactly one
/// <c>PlannedCalculation</c> confined to <c>[periodStart, periodEnd]</c>; per-segment
/// rule evaluation never consults a neighbouring period. The merge strategies
/// (RejectIfMultipleSegments for aligned-window rules, UnionDedupe for compliance,
/// Concatenate / Custom for calc rules) are the merge mechanism — not the
/// no-cascade enforcement mechanism.
/// </para>
/// </summary>
public sealed class RetroactiveCorrectionService
{
    private readonly PeriodCalculationService _calculationService;
    private readonly DbConnectionFactory _connectionFactory;
    private readonly IOutboxEnqueue _outbox;
    private readonly AuditProjectionRepository _auditRepo;
    private readonly IAuditProjectionMapper<RetroactiveCorrectionRequested> _auditMapper;
    private readonly PayrollExportRecordRepository _exportRecordRepo;
    private readonly PayrollCorrectionRepository _corrections;
    private readonly PayrollDeliveryRepository _deliveries;
    private readonly TimeProvider _clock;
    private readonly ILogger<RetroactiveCorrectionService> _logger;

    public RetroactiveCorrectionService(
        PeriodCalculationService calculationService,
        DbConnectionFactory connectionFactory,
        IOutboxEnqueue outbox,
        AuditProjectionRepository auditRepo,
        IAuditProjectionMapper<RetroactiveCorrectionRequested> auditMapper,
        PayrollExportRecordRepository exportRecordRepo,
        PayrollCorrectionRepository corrections,
        PayrollDeliveryRepository deliveries,
        TimeProvider clock,
        ILogger<RetroactiveCorrectionService> logger)
    {
        _calculationService = calculationService;
        _connectionFactory = connectionFactory;
        _outbox = outbox;
        _auditRepo = auditRepo;
        _auditMapper = auditMapper;
        _exportRecordRepo = exportRecordRepo;
        _corrections = corrections;
        _deliveries = deliveries;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Recalculates a past period and produces correction lines by diffing against
    /// the previously-exported lines. All segmentation is delegated to the planner
    /// inside <see cref="PeriodCalculationService"/>.
    ///
    /// <para>
    /// <strong>S90 / TASK-9004 (ADR-034 / B3) — the manifest IS the diff baseline.</strong>
    /// The diff baseline is NO LONGER caller-supplied: it is READ from
    /// <c>payroll_export_records.current_effective_lines</c> for the (employee, year, month) the
    /// period falls in (the month derived from <paramref name="periodStart"/>). A month with NO
    /// export record (never sent to payroll) is rejected with
    /// <see cref="PayrollExportNotFoundException"/> — a never-exported month is reopened/edited, NOT
    /// corrected (corrections-only-post-lock). After the correction computes its new effective lines,
    /// the baseline is UPDATED to that corrected state IN THE SAME tx that emits the correction event
    /// + audit row, so a SECOND correction diffs against the FIRST correction's result (no
    /// double-count). <c>original_lines</c> stays immutable.
    /// </para>
    ///
    /// <para>
    /// <paramref name="okTransitionDate"/> and <paramref name="previousOkVersion"/>
    /// are kept on the public signature for backward compatibility (the
    /// <c>/api/payroll/recalculate</c> endpoint contract), but they no longer drive
    /// a manual two-segment recalculation. The planner derives segmentation from
    /// <see cref="OkVersionResolver"/> on its own. The two parameters are now
    /// purely informational and feed into <see cref="OkVersionCanonicalization.Resolve"/>
    /// so the audit event records the canonical (date-resolved) OK versions
    /// instead of (potentially stale) caller-supplied values.
    /// </para>
    ///
    /// <para>
    /// <strong>ADR-013 (no-cascade)</strong>: the planner produces one
    /// <c>PlannedCalculation</c> bounded by <c>[periodStart, periodEnd]</c>;
    /// nothing in the call graph cascades into neighbouring periods. ADR-013's
    /// constraint is enforced by the planner's geometric bound (Plan never
    /// expands the input window) and the engine's monthly flex settlement
    /// (ADR-043), which reads only the month's own pieces and the opening payroll sends — NOT by this service, and NOT by any merge strategy. The merge
    /// strategies in PCS handle within-period segment merging only.
    /// </para>
    /// <para>
    /// <strong>ADR-016 D6</strong>: the previous local two-segment
    /// recalculation (<c>RecalculateWithVersionSplitAsync</c>) was retired by
    /// TASK-2009; segmentation is the planner's responsibility, end-to-end.
    /// </para>
    /// <para>
    /// <strong>S145 / TASK-14508 (rulings R14 and R25) — no hours parameters.</strong> The correction
    /// recalculates on the employee's CURRENT recorded hours, which
    /// <see cref="PeriodCalculationService"/> reads itself (through its
    /// <see cref="IRecordedHoursReader"/>) when this service calls it — before the correction
    /// transaction opens, so no hours read ever runs under the export record's FOR UPDATE lock.
    /// Keeping an hours-taking overload would keep the defect class R14 removes: a caller could leave
    /// out a day and nobody would notice.
    /// </para>
    /// <para>
    /// <strong>S145 / TASK-14512 — admission, and the next month.</strong> A recalculation is a forward
    /// calculation, so <see cref="PeriodCalculationService"/>'s admission runs in full: the planner's
    /// split refusal and the ledger's months-in-order refusals (<see cref="FlexLedgerRefusalException"/>) all
    /// propagate from the calculation call below,
    /// BEFORE the correction transaction opens, so a refused correction writes nothing (no baseline change,
    /// event, audit row or idempotency marker). And Q7 (b), as S146 narrowed it (C4, R-48; R-D88 W3-7): when the
    /// correction leaves the next month's opening stale and the next month has an export record, the result, the
    /// event and the audit row name the next month's pay period
    /// (<see cref="RetroactiveCorrectionResult.NextPeriodToRecalculateStart"/> / <c>…End</c>); see the flex ledger
    /// paragraph below.
    /// </para>
    /// <para>
    /// <strong>S146 / TASK-14604 (QUAL-205) — no correction without its proof.</strong> The correction event links
    /// the recalculation's manifest (S145 R-19), so the manifest must exist. When it was not persisted,
    /// <see cref="PeriodCalculationService.PeriodCalculationOutcome.ThrowIfNotProvable"/> throws
    /// <see cref="ManifestNotPersistedException"/> before the correction transaction opens: nothing is written.
    /// </para>
    /// <para>
    /// <strong>S146 / TASK-14605 (QUAL-188; R-14, R-15, R-10) — the flex ledger.</strong> No opening balance is
    /// passed: the recalculation's admission derives it from the recorded ledger (and may refuse with
    /// <see cref="FlexLedgerRefusalException"/> before the transaction opens). The correction transaction (READ COMMITTED)
    /// takes the shared pay-inputs lock as its FIRST statement and the per-employee ledger lock as its second (S148 PIL,
    /// Block C), before the record's <c>FOR UPDATE</c>, then re-runs the derivation on in-transaction reads and requires
    /// the (opening, provenance) its OWN calculation used (<c>payroll-ledger-changed</c> otherwise), and then rechecks its
    /// pay inputs (<see cref="PeriodCalculationService.RecheckPayInputsUnderLockAsync"/>; <c>payroll-inputs-changed</c>
    /// otherwise). It records the month's corrected balances and flex outcome (the <c>flex_*</c> columns, ADR-043 D6)
    /// beside <c>current_effective_lines</c>; the event and the result carry the opening used and the closing before and
    /// after, and the event the flex outcome after (R-D53 ruling 2); and the next month is named when the closing
    /// changed (C4). Under <c>UNTRACKED</c> (a month
    /// before the ledger start, whose record holds no balance: a case-3a calculating export since S147 TASK-14715, or
    /// a month the raw export routes recorded before S147 TASK-14716 retired them) <c>FLEX_PAYOUT</c> is excluded from
    /// both sides of the diff, so no
    /// flex correction line is emitted and a payout already made is never clawed back; the balances stay
    /// null. A month that lost every EMPLOYED day (a windows edit) derives no opening (the function's precondition):
    /// its line diff is corrected, its recorded balances stay unchanged, and its event says so (no opening used,
    /// no provenance, the same closing before and after; reviewer c3 N7, decided: leave unchanged, not refuse),
    /// and the next month is named when M held a ledger triple (R-48).
    /// </para>
    /// <para>
    /// <strong>Once per token, and on its way to payroll (ADR-034, amendment 2026-12-23; QUAL-305, QUAL-306).</strong>
    /// The correction transaction also stores the answer under <paramref name="idempotencyToken"/> and, when there are
    /// lines, queues the message to payroll. A call whose token is already stored returns that stored answer and writes
    /// nothing. Without a token the service makes one, so the call is a correction of its own.
    /// </para>
    /// </summary>
    /// <exception cref="CorrectionTokenUsedException">The token was used for another employee or month; nothing was
    /// written.</exception>
    /// <exception cref="ManifestNotPersistedException">The recalculation's manifest was not persisted (or a
    /// successful result carries none); nothing was written.</exception>
    /// <exception cref="FlexLedgerRefusalException">The month's opening could not be derived (admission), or the
    /// ledger changed while the correction was computed (the under-lock recheck); nothing was written.</exception>
    public async Task<RetroactiveCorrectionResult> RecalculateAsync(
        EmploymentProfile profile,
        DateOnly periodStart,
        DateOnly periodEnd,
        string reason,
        string actorId,
        string? authorizationHeader = null,
        Guid? correlationId = null,
        Guid? idempotencyToken = null,
        DateOnly? okTransitionDate = null,
        string? previousOkVersion = null,
        CancellationToken ct = default)
    {
        // S146 R-47 — the service's own invariant: a correction is of one whole calendar month (ADR-034 D5). The route
        // refuses a partial period with 400 payroll-period-not-a-month before any read; reaching this service with one is
        // a programmer error, never a month to correct: it would replace the month's diff baseline with a partial period's
        // lines and store a partial period's closing as the month's, which the next month opens from.
        if (!FlexLedgerOpening.IsWholeCalendarMonth(periodStart, periodEnd))
        {
            throw new InvalidOperationException(
                $"RetroactiveCorrectionService invariant violated: the period " +
                $"[{periodStart.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)}.." +
                $"{periodEnd.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)}] " +
                $"for employee '{profile.EmployeeId}' is not one whole calendar month (R-47). Nothing was written.");
        }

        // Coherent-pair validation: either both split inputs are present or neither.
        // Mismatched inputs indicate a caller bug and must not silently fall through.
        // This guard is independent of segmentation — it pins the public contract of
        // the /api/payroll/recalculate endpoint and is unaffected by the planner-driven
        // rewrite.
        if (okTransitionDate.HasValue ^ previousOkVersion is not null)
        {
            return new RetroactiveCorrectionResult
            {
                EmployeeId = profile.EmployeeId,
                PeriodStart = periodStart,
                PeriodEnd = periodEnd,
                CorrectionLines = [],
                Success = false,
                ErrorMessage = "OkTransitionDate and PreviousOkVersion must both be provided or both omitted."
            };
        }

        // S90 / TASK-9004 (B3) — the diff baseline is the PERSISTED manifest, not caller input.
        // The (employee, year, month) this period falls in. The month/year are derived from periodStart
        // (consistent with how PayrollExportService keys a record by line.PeriodStart).
        var corrYear = periodStart.Year;
        var corrMonth = periodStart.Month;
        var token = idempotencyToken ?? Guid.NewGuid();

        // Pre-compute existence gate (corrections-only-post-lock): a month with NO export record was
        // never sent to payroll → there is nothing to correct; reject BEFORE the (expensive) rule-engine
        // compute so the operator reopens/edits instead. This is a cheap, non-locking probe; the
        // AUTHORITATIVE baseline used for the diff is re-read under FOR UPDATE inside the correction tx
        // below (BLOCKER 3 — so two concurrent /recalculate calls serialize on the same row).
        var preCheckBaseline = await _exportRecordRepo.TryReadCurrentEffectiveLinesAsync(
            profile.EmployeeId, corrYear, corrMonth, ct);
        if (preCheckBaseline is null)
        {
            throw new PayrollExportNotFoundException(
                $"Måneden er ikke sendt til lønkørsel (medarbejder '{profile.EmployeeId}', {corrYear}-{corrMonth:D2}) " +
                $"— der er intet at korrigere; genåbn i stedet.");
        }

        // Canonicalise OK versions from the period/transition dates so the audit event
        // reflects what the calculation actually used (ADR-003 / TASK-1904). The pure
        // resolution lives in OkVersionCanonicalization so the per-branch behaviour can
        // be unit-tested without standing up the service stack — Codex first-pass S19
        // review flagged that pinning OkVersionResolver alone left the service-level
        // choice (resolver vs. profile.OkVersion) untested.
        var canonical = OkVersionCanonicalization.Resolve(
            profile.OkVersion, periodStart, okTransitionDate, previousOkVersion);
        string canonicalCurrentOkVersion = canonical.CurrentOkVersion;
        string? canonicalPreviousOkVersion = canonical.PreviousOkVersion;

        if (canonical.PreviousDrifted)
        {
            _logger.LogWarning(
                "Caller-supplied PreviousOkVersion '{Supplied}' differs from date-resolved '{Resolved}' for transition {Transition}. Using resolved value.",
                previousOkVersion, canonical.PreviousOkVersion, okTransitionDate);
        }
        if (canonical.CurrentDrifted)
        {
            _logger.LogWarning(
                "Caller-supplied profile.OkVersion '{Supplied}' differs from date-resolved '{Resolved}' (path={Path}). Using resolved value in audit event.",
                profile.OkVersion, canonical.CurrentOkVersion,
                okTransitionDate.HasValue && previousOkVersion is not null ? "split" : "single-version");
        }

        // ---------------------------------------------------------------
        // Planner-driven recalculation (S20 wave 1+2 / ADR-016 D6).
        //
        // The shim overload of CalculateAsync internally calls
        // PeriodPlanner.Plan(...) and returns a PeriodCalculationResult whose
        // ExportLines are already per-segment, per-line OK-stamped. There is
        // no need (and it would be wrong) to segment locally here — the
        // planner detects boundaries from OkVersionResolver and produces 1
        // segment for non-straddling periods or 2+ segments for straddling
        // ones. The previously-hand-coded two-segment recalculation
        // (RecalculateWithVersionSplitAsync) was retired by TASK-2009.
        //
        // The shim overload is [Obsolete]-marked because TASK-2010 will
        // migrate the export boundary to construct PlannedCalculation
        // directly. We are inside the migration path here, so the call is
        // intentional and the warning is suppressed locally only — do NOT
        // suppress at file scope.
        //
        // S145 TASK-14508 (R14): no hours are passed — PCS reads the employee's current recorded
        // rows itself over [the day before periodStart, periodEnd]. This call still
        // runs BEFORE the correction transaction below, so the hours read (like planning) holds no
        // lock and a refusal or failure here leaves the baseline, the event and the marker untouched.
        //
        // S145 ruling R-11: the OUTCOME-returning sibling (the same CalculatePlanlessAsync body, so the
        // result and its export lines are bit-identical to the planless CalculateAsync — the switch
        // /calculate-and-export made in S134, QUAL-003). The outcome carries the calculation's frozen
        // inputs (PlanInputs), which is where the correction event's agreement and position come from.
        // ---------------------------------------------------------------
        //
        // S146 TASK-14605 (R-14): no opening balance is passed. Admission derives it from the recorded ledger,
        // after the existing checks and before any rule call; a refusal (FlexLedgerRefusalException, 409) leaves
        // nothing behind, like every other admission refusal above.
#pragma warning disable CS0618 // RetroactiveCorrectionService intentionally calls the [Obsolete] shim overload during the TASK-2009 / TASK-2010 migration; remove once the service constructs PlannedCalculation explicitly.
        var outcome = await _calculationService.CalculateWithOutcomeAsync(
            profile, periodStart, periodEnd,
            authorizationHeader, correlationId, ct);
#pragma warning restore CS0618

        // S146 TASK-14604 (QUAL-205; rulings R-22, R-27): the recalculation's proof — its manifest, written in one
        // transaction with the legacy summary event — must be stored before anything is corrected from it.
        // ThrowIfNotProvable is the ONE predicate both calculating routes call; it throws
        // ManifestNotPersistedException (the endpoint answers 503 payroll-manifest-not-persisted) when the manifest
        // was not persisted, or when a successful result carries no manifest. It runs BEFORE the correction
        // transaction below opens, so a refusal writes nothing: no correction event, no ADR-026 audit row, no
        // baseline change and no idempotency marker. A failed recalculation (Success == false) passes and is
        // answered below as before.
        outcome.ThrowIfNotProvable();

        var newResult = outcome.Result;

        if (!newResult.Success)
        {
            return new RetroactiveCorrectionResult
            {
                EmployeeId = profile.EmployeeId,
                PeriodStart = periodStart,
                PeriodEnd = periodEnd,
                CorrectionLines = [],
                Success = false,
                ErrorMessage = $"Recalculation failed: {newResult.ErrorMessage}"
            };
        }

        // S146 TASK-14605 (R-14): the opening admission derived. null when the month holds no EMPLOYED day (the
        // function's precondition, reviewer c3 N7): no flex is settled and the record's balances stay unchanged.
        var flexOpening = outcome.FlexOpening;
        var untracked = flexOpening?.IsUntracked == true;

        // ADR-043 D6 (R-D53 ruling 2): the month's flex outcome, from the recalculation this correction writes to the
        // record, for both the corrected record's flex_* columns and the event's ten members. Only a tracked month
        // settles flex: null with no opening (no EMPLOYED day) or under UNTRACKED, exactly where OpeningFlexBalanceUsed
        // is null. Built here, before the transaction opens, so a recalculation that settled flex without its outcome
        // is refused with nothing written.
        var recordedOutcome = flexOpening is null || untracked
            ? null
            : RecordedFlexOutcome.From(newResult) ?? throw new InvalidOperationException(
                $"RetroactiveCorrectionService invariant violated: the recalculation for employee " +
                $"{profile.EmployeeId} derived a {flexOpening.Provenance} opening but settled no flex outcome. " +
                $"ManifestId={outcome.ManifestId}.");

        var resolvedOrgId = profile.OrgId
            ?? throw new InvalidOperationException(
                $"Audit projection: employee {profile.EmployeeId} has no OrgId; cannot resolve target_org_id.");
        // S145 ruling R-19: the manifest this recalculation persisted, straight from the outcome. Never derived
        // from the first rule result: a month with no EMPLOYED day evaluates nothing and has no rule results,
        // yet its manifest is still written, and the event must still link it.
        var manifestId = outcome.ManifestId;

        // S145 rulings R-10 / R-11 — what the calculation actually RAN under: the frozen piece of the first
        // EMPLOYED segment (null when no segment is EMPLOYED, so nothing ran under any agreement or position).
        // Every successful calculation freezes its inputs, so a success without them is a programmer error:
        // refuse loudly here, BEFORE the correction transaction opens (nothing is written), never fall back to
        // the caller's profile and never dereference blindly.
        var frozenInputs = outcome.PlanInputs
            ?? throw new InvalidOperationException(
                $"RetroactiveCorrectionService invariant violated: the recalculation for employee " +
                $"{profile.EmployeeId} succeeded without frozen inputs (PlanInputs), so the correction event " +
                $"cannot record what ran. ManifestId={outcome.ManifestId}.");
        var ran = PeriodCalculationService.FirstEmployedSegmentPiece(frozenInputs.Pieces, periodStart);

        // ── BLOCKER 2 + 3 — the baseline read + diff + event + audit + baseline-UPDATE + stored
        // answer + message to payroll are ONE MANDATORY, SERIALIZED transactional unit. ──
        //
        // BLOCKER 3: the AUTHORITATIVE diff baseline is re-read under SELECT … FOR UPDATE INSIDE this
        // tx and the row lock is HELD through the diff compute + the UpdateCurrentEffectiveLinesAsync
        // + the COMMIT. Two concurrent /recalculate calls for the same (employee, month) therefore
        // SERIALIZE: the second blocks on the FOR UPDATE until the first commits, then reads the
        // FIRST correction's updated baseline (no last-update-wins / no diff against a stale baseline).
        //
        // BLOCKER 2: the event enqueue + audit insert + baseline UPDATE are LOAD-BEARING (they advance
        // the diff baseline so the NEXT correction does not double-count). A failure of ANY of them
        // must FAIL the whole call (rethrow → the endpoint maps a 5xx) and roll the tx back — it must
        // NEVER be swallowed into a phantom Success=true (which would hand the caller correction lines
        // while leaving the baseline un-advanced → the exact B3 double-count this sprint prevents).
        RetroactiveCorrectionResult result;
        await using (var conn = _connectionFactory.Create())
        {
            await conn.OpenAsync(ct);
            // READ COMMITTED, stated (PAT-015): each statement after the lock sees what committed while this waited.
            await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct);

            // S148 PIL (Block C) — the pay-inputs lock, SHARED, is the FIRST statement, as in the export: then the
            // ledger lock, the rechecks (reads) and the record's FOR UPDATE. A writer of a pay input waits for this
            // correction, and it waits for a writer. No wait cycle can form: every exclusive taker takes it as its first
            // statement and never takes payroll-ledger- (only payroll does), and the two shared takers take it first and
            // payroll-ledger- second. When this request asks for it, it holds no lock on any connection: the
            // recalculation and its manifest committed before, and the route's idempotency probe and this service's
            // record probe finished on their own connections (Block C (1)).
            await PayInputsLock.AcquireSharedAsync(conn, tx, ct);

            // S146 TASK-14605 (R-15; C3) — the per-employee ledger lock, second, before the record's FOR UPDATE below,
            // as in every writer of payroll_export_records: a correction of M and an export of M+1 (which reads M's
            // closing) serialize here, whichever comes first.
            await PayrollExportRecordRepository.AcquireFlexLedgerLocksAsync(conn, tx, new[] { profile.EmployeeId }, ct);

            // Saves a second call with the same token the rechecks, when the first committed while this one waited. The
            // guard is TryInsertAsync below.
            if (await _corrections.FindAsync(conn, tx, token, ct) is { } alreadyStored)
                return StoredResult(alreadyStored, profile.EmployeeId, corrYear, corrMonth);

            // S146 TASK-14605 (R-14) — the under-lock recheck: the same function on in-transaction reads must give
            // the (opening, provenance) THIS correction's calculation used — not M's recorded values, which are
            // what a correction may be correcting. A month with no EMPLOYED day derived nothing and has nothing to
            // re-check. Throws FlexLedgerRefusalException payroll-ledger-changed (the transaction rolls back).
            if (flexOpening is not null)
            {
                await _calculationService.RecheckFlexOpeningUnderLockAsync(
                    conn, tx, profile.EmployeeId, new DateOnly(corrYear, corrMonth, 1), flexOpening,
                    PeriodCalculationService.FlexLedgerRoute.Correction, ct);
            }

            // S148 PIL (B-2) — the pay-inputs recheck, after the flex recheck and always: a month with no EMPLOYED day
            // too, because an employment-date change can make one employed. The recalculation's derivation runs again and
            // must give the inputs it froze; otherwise PayInputsChangedException payroll-inputs-changed (or, for a failed
            // configuration read, RecordingConfigUnavailableException) and the transaction rolls back: no baseline or
            // balance change, no correction event, no audit row, no idempotency marker. Its reads run on connections of
            // their own and never take the pay-inputs lock (Block C (3)); the shared lock held here keeps them stable.
            await _calculationService.RecheckPayInputsUnderLockAsync(
                profile, periodStart, periodEnd, frozenInputs,
                PeriodCalculationService.PayInputsRoute.Correction, ct);

            // BLOCKER 3 — the authoritative baseline, read + locked inside the tx. A null here means
            // the record vanished between the pre-check probe and this lock (concurrent deletion) →
            // fail loud (corrections-only-post-lock; nothing is committed).
            // S146 TASK-14605 (C4, reviewer c3 N4): the same locked read now also returns the month's recorded
            // balances, so the closing BEFORE this correction is read inside this transaction.
            var lockedRecord = await PayrollExportRecordRepository.TryReadRecordForUpdateAsync(
                conn, tx, profile.EmployeeId, corrYear, corrMonth, ct);
            if (lockedRecord is null)
            {
                throw new PayrollExportNotFoundException(
                    $"Payroll-eksportrækken for medarbejder '{profile.EmployeeId}' ({corrYear}-{corrMonth:D2}) " +
                    $"forsvandt under korrektionen; korrektionen blev rullet tilbage.");
            }
            var lockedBaseline = lockedRecord.Lines;

            // S146 TASK-14605 (R-14 case 3b; reviewer c3 W4) — under UNTRACKED, FLEX_PAYOUT leaves BOTH sides of the
            // diff: the recalculation already dropped it (PCS), and the baseline's is set aside here, so a payout
            // that was really paid produces no correction line and is never clawed back. The set-aside payout lines
            // stay in the new effective baseline: nothing reversed them, so they are still what payroll holds
            // (current_effective_lines = the original with every correction line applied, key by key).
            // This is correct only because M < S is permanent: no month before the ledger start can ever become a
            // ledger record (case 3a pays a first export untracked and never stores: a record without balances when it
            // has lines, none when it has no lines (S147 TASK-14715); case 3b never stores; case 2 applies only to an
            // empty ledger; and no code deletes a record), so every later correction of M is UNTRACKED again and never
            // diffs a tracked FLEX_PAYOUT against the set-aside one.
            var diffBaseline = lockedBaseline;
            var diffNew = newResult.ExportLines;
            var newEffectiveLines = newResult.ExportLines;
            if (untracked)
            {
                diffBaseline = lockedBaseline.Where(l => !IsFlexPayout(l)).ToList();
                diffNew = newResult.ExportLines.Where(l => !IsFlexPayout(l)).ToList();
                newEffectiveLines = diffNew.Concat(lockedBaseline.Where(IsFlexPayout)).ToList();
            }

            // Diff the new export lines against the LOCKED baseline, part by part (ADR-034 D5, QUAL-347).
            var correctionLines = CorrectionLineBuilder.Build(profile.EmployeeId, diffBaseline, diffNew);
            var changedHours = CorrectionLineBuilder.NetChangedHours(diffBaseline, diffNew);

            // S146 TASK-14605 (C1) — the month's closing before and after this correction. Tracked: the engine's
            // closing. UNTRACKED: none (never stored). No EMPLOYED day: unchanged (nothing was settled).
            var closingBefore = lockedRecord.ClosingBalance;
            var closingAfter = flexOpening is null
                ? closingBefore
                : untracked ? null : newResult.ClosingFlexBalance;

            // Q7 (b), the closing test (S146 TASK-14605 C4, R-10; R-48; R-D88 W3-7): does this correction leave the NEXT
            // month's opening stale? A plain read inside this tx (READ COMMITTED); it takes no lock and writes nothing to the
            // next month — the response, the event and the audit row only name it. Stale when this correction changed M's
            // closing, which M+1 opened at; and (R-48, 5a: Fable W1 = Codex W2) when M lost every EMPLOYED day while holding
            // a ledger triple — M+1 may have CHAINED from that closing, and a fresh derivation of M+1 now gives REHIRE 0
            // (case 4c), so M+1 is stale although M's closing did not move. M's triple stays as M was paid at (N7 (a)). A raw
            // M (no triple) is not named: M+1 cannot have chained from it (case 4b refuses).
            var nextMonthOpeningStale = closingBefore != closingAfter
                || (flexOpening is null && lockedRecord.OpeningBalance is not null);
            var nextPeriod = await NextPeriodToRecalculateAsync(
                conn, tx, profile.EmployeeId, corrYear, corrMonth, nextMonthOpeningStale, ct);

            // Emit RetroactiveCorrectionRequested (MANDATORY — see BLOCKER 2 above).
            // The audit trail records what actually ran, never what the request body said:
            //   • AgreementCode and Position come from the calculation's frozen inputs — the first EMPLOYED
            //     segment's piece (`ran`, above), the agreement and position the engine was actually sent
            //     (S145 rulings R-10, R-11). Empty agreement and null position when no segment is EMPLOYED;
            //   • the OK versions are the canonical (date-resolved) ones.
            // ManifestId joins this event to SegmentManifestCreated for the actual N-segment plan (closes
            // Codex P2 / Reviewer audit-event NOTE: the OkVersion/PreviousOkVersion pair only describes the
            // canonicalized 2-version view — full segmentation is recoverable via the manifest).
            var correctionEvent = new RetroactiveCorrectionRequested
            {
                EmployeeId = profile.EmployeeId,
                OriginalPeriodStart = periodStart,
                OriginalPeriodEnd = periodEnd,
                AgreementCode = ran?.AgreementCode ?? string.Empty,
                OkVersion = canonicalCurrentOkVersion,
                Reason = reason,
                CorrectedByActorId = actorId,
                CorrectionLineCount = correctionLines.Count,
                TotalDifferenceHours = changedHours,
                CorrelationId = correlationId,
                IdempotencyToken = token,
                PreviousOkVersion = canonicalPreviousOkVersion,
                Position = ran?.Position,
                ManifestId = manifestId,
                // Q7 (b)'s closing test: the next month's pay period, when it must be recalculated
                // too (null otherwise). The audit mapper carries both into the audit row's details.
                NextPeriodToRecalculateStart = nextPeriod?.Start,
                NextPeriodToRecalculateEnd = nextPeriod?.End,
                // S146 TASK-14605 (C1; makes ADR-013 item 2 true): the opening this recalculation used, the month's
                // closing before and after, and the opening's provenance. UNTRACKED: no opening, no closing after,
                // provenance UNTRACKED (flex not tracked). No EMPLOYED day: no opening, no provenance, and the same
                // closing before and after (the balances were left unchanged, reviewer c3 N7), and the next month is
                // named when M held a ledger triple (R-48).
                OpeningFlexBalanceUsed = flexOpening is null || untracked ? null : flexOpening.Balance,
                ClosingFlexBalanceBefore = closingBefore,
                ClosingFlexBalanceAfter = closingAfter,
                FlexProvenance = flexOpening?.Provenance,
                // QUAL-284 (NR-1): the absence rows the recalculation counted below their stored hours; null when none
                // was clipped, and then absent from the event.
                ClippedAbsences = newResult.ClippedAbsences,
                // DV-3, NR-1 (R-D53 ruling 2): the month's flex outcome after this correction, exactly as the update
                // below writes it to the record, plus the dated exit list; all ten null when this correction settles no
                // flex (no EMPLOYED day, or UNTRACKED). The values before are on the previous event for the month.
                CapState = recordedOutcome?.CapState,
                CapRemovedHours = recordedOutcome?.CapRemovedHours,
                Exits = recordedOutcome?.Exits,
                LastExitKind = recordedOutcome?.LastExitKind,
                LastExitDate = recordedOutcome?.LastExitDate,
                ExitForfeitedHours = recordedOutcome?.ExitForfeitedHours,
                ExitDeficitHours = recordedOutcome?.ExitDeficitHours,
                MinusCapBreachHours = recordedOutcome?.MinusCapBreachHours,
                DailyCapExcessHours = recordedOutcome?.DailyCapExcessHours,
                FlexMembershipStretches = recordedOutcome?.FlexMembershipStretches,
            };

            var streamId = $"retro-correction-{profile.EmployeeId}-{periodStart:yyyy-MM-dd}";
            var outboxId = await _outbox.EnqueueAndReturnIdAsync(conn, tx, streamId, correctionEvent, ct);
            var auditCtx = new AuditProjectionContext(
                ActorId: actorId,
                ActorPrimaryOrgId: resolvedOrgId,
                CorrelationId: correlationId,
                OccurredAt: new DateTimeOffset(correctionEvent.OccurredAt),
                ResolvedTargetOrgId: resolvedOrgId);
            var auditRow = _auditMapper.Map(correctionEvent, auditCtx);
            await _auditRepo.InsertAsync(conn, tx, correctionEvent.EventId, outboxId, correctionEvent.EventType, auditRow, auditCtx, ct);

            // B3 — evolve the diff baseline IN THE SAME tx (still under the held FOR UPDATE lock):
            // current_effective_lines := the corrected lines, so a SECOND correction diffs against THIS
            // correction's result (no double-count). original_lines is left immutable. The corrected
            // lines are newResult.ExportLines (what a future correction must diff against). A 0-row
            // update means the record vanished mid-tx — fail loud rather than silently desync.
            // S146 TASK-14605 (C1): a tracked month's balances are written in the same statement, and with them its flex
            // outcome (the nine flex_* columns, so the CHECK judges the whole corrected row; a raw month after the
            // ledger start fills its nulls here, R-14 4a); under UNTRACKED and for a month with no EMPLOYED day the
            // balances and the outcome are left as they are (null, resp. unchanged) and only the lines move.
            var rowsUpdated = flexOpening is not null && !untracked
                ? await PayrollExportRecordRepository.UpdateCorrectedRecordAsync(
                    conn, tx, profile.EmployeeId, corrYear, corrMonth, newEffectiveLines,
                    flexOpening.Balance,
                    closingAfter ?? throw new InvalidOperationException(
                        $"RetroactiveCorrectionService invariant violated: the recalculation for employee " +
                        $"{profile.EmployeeId} derived a {flexOpening.Provenance} opening but carries no closing " +
                        $"balance. ManifestId={outcome.ManifestId}."),
                    flexOpening.Provenance, recordedOutcome!, ct)
                : await PayrollExportRecordRepository.UpdateCurrentEffectiveLinesAsync(
                    conn, tx, profile.EmployeeId, corrYear, corrMonth, newEffectiveLines, ct);
            if (rowsUpdated == 0)
            {
                throw new PayrollExportNotFoundException(
                    $"Payroll-eksportrækken for medarbejder '{profile.EmployeeId}' ({corrYear}-{corrMonth:D2}) " +
                    $"forsvandt under korrektionen; korrektionen blev rullet tilbage.");
            }

            // The answer and the message, in this same transaction: a lost answer can be asked for again with the token,
            // and what payroll must hear is queued exactly when the baseline moves.
            var correctionId = Guid.NewGuid();
            var correctedAt = _clock.GetUtcNow();
            result = new RetroactiveCorrectionResult
            {
                CorrectionId = correctionId,
                IdempotencyToken = token,
                EmployeeId = profile.EmployeeId,
                PeriodStart = periodStart,
                PeriodEnd = periodEnd,
                CorrectionLines = correctionLines,
                Success = true,
                NextPeriodToRecalculateStart = nextPeriod?.Start,
                NextPeriodToRecalculateEnd = nextPeriod?.End,
                // S146 TASK-14605: the same flex members as the event, plus a plain statement when flex was not
                // tracked (R-14 case 3b) or not settled (no EMPLOYED day, reviewer c3 N7).
                OpeningFlexBalanceUsed = flexOpening is null || untracked ? null : flexOpening.Balance,
                ClosingFlexBalanceBefore = closingBefore,
                ClosingFlexBalanceAfter = closingAfter,
                FlexProvenance = flexOpening?.Provenance,
                FlexNote = flexOpening is null
                    ? NoEmployedDayFlexNote
                    : untracked ? FlexLedgerOpening.UntrackedNote(flexOpening.LedgerStart) : null,
                // QUAL-284 (NR-1): the same clip list as the event, so the response names every absence the recalculation
                // counted below its stored hours; null when none was clipped.
                ClippedAbsences = newResult.ClippedAbsences,
            }.AsStored();

            if (!await _corrections.TryInsertAsync(conn, tx, new StoredCorrection(
                    correctionId, token, profile.EmployeeId, corrYear, corrMonth, result.StoredAnswer!, correctedAt), ct))
            {
                // Another correction took the token meanwhile and has committed. This one leaves nothing.
                await tx.RollbackAsync(ct);
                var winner = await _corrections.FindAsync(token, ct)
                    ?? throw new InvalidOperationException(
                        $"The token {token} was refused as already used, but no stored correction has it. Nothing was written.");
                return StoredResult(winner, profile.EmployeeId, corrYear, corrMonth);
            }

            if (correctionLines.Count > 0)
            {
                var exportId = await ReadExportIdAsync(conn, tx, profile.EmployeeId, corrYear, corrMonth, ct);
                await _deliveries.EnqueueAsync(conn, tx, PayrollMessage.ForCorrection(
                    correctionId, exportId, manifestId, profile.EmployeeId, corrYear, corrMonth,
                    correctionLines, correctedAt), ct);
            }

            // COMMIT releases the locks. Any throw above disposes the transaction without it and propagates (BLOCKER 2: no
            // swallow), so the token stays free.
            await tx.CommitAsync(ct);
        }

        _logger.LogInformation(
            "Retroactive correction for {EmployeeId} period {PeriodStart}-{PeriodEnd}: {LineCount} correction lines{SplitInfo}",
            profile.EmployeeId, periodStart, periodEnd, result.CorrectionLines.Count,
            okTransitionDate.HasValue ? $" (split at {okTransitionDate.Value:yyyy-MM-dd}, {canonicalPreviousOkVersion} → {canonicalCurrentOkVersion})" : "");

        return result;
    }

    /// <summary>The answer already stored under a token, if it was used for this employee and month.</summary>
    private static RetroactiveCorrectionResult StoredResult(
        StoredCorrection stored, string employeeId, int year, int month) =>
        stored.IsFor(employeeId, year, month)
            ? RetroactiveCorrectionResult.FromStored(stored.Answer)
            : throw new CorrectionTokenUsedException();

    /// <summary>The id of the month's export record, which the message to payroll names. The caller holds the row's lock.</summary>
    private static async Task<Guid> ReadExportIdAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string employeeId, int year, int month, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT export_id FROM payroll_export_records
            WHERE employee_id = @employeeId AND year = @year AND month = @month
            """, conn, tx);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        cmd.Parameters.AddWithValue("year", year);
        cmd.Parameters.AddWithValue("month", month);
        return (Guid)(await cmd.ExecuteScalarAsync(ct))!;
    }

    /// <summary>
    /// S146 / TASK-14605 (reviewer c3 N7) — the statement a correction of a month with no EMPLOYED day carries: the
    /// opening derivation's precondition does not hold, so no flex is settled and the record's balances are left
    /// as they were.
    /// </summary>
    public const string NoEmployedDayFlexNote =
        "flex not settled: the month holds no employed day; the recorded balances are unchanged";

    /// <summary>True for an export line that pays out flex above the cap (<c>FLEX_PAYOUT</c>).</summary>
    private static bool IsFlexPayout(PayrollExportLine line) =>
        string.Equals(line.SourceTimeType, FlexLedgerOpening.FlexPayoutTimeType, StringComparison.Ordinal);

    /// <summary>
    /// Q7 (b), owner ruling, as narrowed to its closing test (S146 TASK-14605 C4, R-10; R-48; R-D88 W3-7). The pay
    /// period of the month AFTER the corrected one, when this correction left that month's opening stale and that
    /// month is exported; otherwise <c>null</c>.
    ///
    /// <para>
    /// <b>Why (plain language).</b> M+1 opened at M's recorded closing flex balance (R-14 case 4a). When this
    /// correction changed that closing (any difference including a first value where there was none), or when M lost
    /// every EMPLOYED day while holding a ledger triple (R-48: M+1 may have chained from that closing and would now
    /// derive <c>REHIRE 0</c>), M+1's opening is stale (<paramref name="nextMonthOpeningStale"/>). Correcting M corrects
    /// M only (ADR-034 D5), and the system cannot correct M+1 by itself; it tells the admin to recalculate it too (the
    /// HR follow-up HRP-003 points there). ADR-013 holds: nothing recalculates M+1 automatically.
    /// </para>
    ///
    /// <para>
    /// <b>The rule.</b> Name M+1 if and only if its opening is stale AND a <c>payroll_export_records</c> row exists for
    /// M+1 (there is nothing to go stale in a month never exported). M is the calendar month of the period start, as
    /// for the baseline. Nothing is written to M+1 — the response, the event and the audit row only point at it. A
    /// month's last weekday plays no part: the month norm settles every month on its own days (ADR-043 D1), so no
    /// month pays part of another.
    /// </para>
    /// </summary>
    private static async Task<(DateOnly Start, DateOnly End)?> NextPeriodToRecalculateAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        string employeeId, int year, int month, bool nextMonthOpeningStale, CancellationToken ct)
    {
        if (!nextMonthOpeningStale)
            return null;

        var monthStart = new DateOnly(year, month, 1);
        var nextStart = monthStart.AddMonths(1);
        await using var cmd = new NpgsqlCommand(
            """
            SELECT EXISTS (
                SELECT 1 FROM payroll_export_records
                WHERE employee_id = @employeeId AND year = @year AND month = @month)
            """, conn, tx);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        cmd.Parameters.AddWithValue("year", nextStart.Year);
        cmd.Parameters.AddWithValue("month", nextStart.Month);
        var nextExported = await cmd.ExecuteScalarAsync(ct) is true;

        return nextExported ? (nextStart, nextStart.AddMonths(1).AddDays(-1)) : null;
    }
}

public sealed class RetroactiveCorrectionResult
{
    private static readonly JsonSerializerOptions StoredJsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// The text stored in <c>payroll_corrections.answer</c>. The first answer and every repeat are built from it. Null on a
    /// refusal, which is not stored. Internal, so it is never part of the JSON.
    /// </summary>
    internal string? StoredAnswer { get; private set; }

    internal static RetroactiveCorrectionResult FromStored(string answer)
    {
        var result = JsonSerializer.Deserialize<RetroactiveCorrectionResult>(answer, StoredJsonOptions)
            ?? throw new InvalidOperationException("A stored correction holds no answer.");
        result.StoredAnswer = answer;
        return result;
    }

    /// <summary>This result as a repeat will read it back, so the text is known to be readable before it is saved.</summary>
    internal RetroactiveCorrectionResult AsStored() => FromStored(JsonSerializer.Serialize(this, StoredJsonOptions));

    /// <summary>The correction's own id, also the id of its message to payroll. Absent on a refusal.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? CorrectionId { get; init; }

    /// <summary>The request's token, or the one made for it. Absent on a refusal.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? IdempotencyToken { get; init; }

    public required string EmployeeId { get; init; }
    public required DateOnly PeriodStart { get; init; }
    public required DateOnly PeriodEnd { get; init; }
    public required IReadOnlyList<CorrectionExportLine> CorrectionLines { get; init; }
    public required bool Success { get; init; }
    public string? ErrorMessage { get; init; }

    /// <summary>
    /// Q7 (b)'s closing test (S146 C4, R-48; R-D88 W3-7): the first day of the NEXT month's pay period when this
    /// correction left that month's opening flex balance stale (it changed this month's closing, or this month lost
    /// every employed day while holding a ledger record) and the next month has a payroll export record — the admin
    /// should recalculate that month too. <c>null</c> otherwise. A pay-period date, never an employment date.
    /// Serialized as <c>nextPeriodToRecalculateStart</c>.
    /// </summary>
    public DateOnly? NextPeriodToRecalculateStart { get; init; }

    /// <summary>
    /// Q7 (b)'s closing test: the last day of the next month's pay period; set together with
    /// <see cref="NextPeriodToRecalculateStart"/>. Serialized as <c>nextPeriodToRecalculateEnd</c>.
    /// </summary>
    public DateOnly? NextPeriodToRecalculateEnd { get; init; }

    /// <summary>
    /// S146 / TASK-14605 — the opening flex balance the recalculation used (derived from the ledger). <c>null</c>
    /// when flex is not tracked (<c>UNTRACKED</c>) or the month holds no EMPLOYED day. Serialized as
    /// <c>openingFlexBalanceUsed</c>.
    /// </summary>
    public decimal? OpeningFlexBalanceUsed { get; init; }

    /// <summary>S146 / TASK-14605 — the month's recorded closing balance before this correction (<c>null</c> on a raw record).</summary>
    public decimal? ClosingFlexBalanceBefore { get; init; }

    /// <summary>
    /// S146 / TASK-14605 — the month's closing balance after this correction (the engine's closing, the month settled
    /// stretch by stretch, never cut down to a cap; ADR-043 D6);
    /// <c>null</c> under <c>UNTRACKED</c>; equal to <see cref="ClosingFlexBalanceBefore"/> for a month with no
    /// EMPLOYED day (left unchanged).
    /// </summary>
    public decimal? ClosingFlexBalanceAfter { get; init; }

    /// <summary>
    /// S146 / TASK-14605 — where the opening came from: <c>LEDGER_START</c>, <c>CHAINED</c>, <c>REHIRE</c> or
    /// <c>UNTRACKED</c>; <c>null</c> for a month with no EMPLOYED day.
    /// </summary>
    public string? FlexProvenance { get; init; }

    /// <summary>
    /// S146 / TASK-14605 — a plain statement when the month's flex was not tracked
    /// ("flex not tracked: the month precedes the ledger start S", R-14 case 3b) or not settled (no EMPLOYED day);
    /// <c>null</c> otherwise.
    /// </summary>
    public string? FlexNote { get; init; }

    /// <summary>
    /// The absence rows of the recalculated period that counted for less than their stored hours because their day's
    /// room ran out (<see cref="ClippedAbsence"/>; QUAL-284, NR-1): the recalculation's
    /// <see cref="PeriodCalculationResult.ClippedAbsences"/>, as on <see cref="RetroactiveCorrectionRequested"/>. A row
    /// that counted for 0 has no <c>ABSENCE_CALC</c> line, so this list is where the response names it. For unpaid
    /// leave <c>Credited</c> is the hours taken off the norm, not paid credit. Null when no row was clipped, and then
    /// absent from the JSON.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ClippedAbsence>? ClippedAbsences { get; init; }
}

/// <summary>
/// S90 / TASK-9004 (ADR-034 / B3) — raised when <c>/recalculate</c> is asked to correct a month
/// that has NO <c>payroll_export_records</c> row (never sent to payroll). A never-exported month is
/// reopened/edited, not corrected (corrections-only-post-lock) — the endpoint maps this to a clean
/// 4xx ("Måneden er ikke sendt til lønkørsel — der er intet at korrigere; genåbn i stedet.").
/// </summary>
public sealed class PayrollExportNotFoundException : Exception
{
    public PayrollExportNotFoundException(string message) : base(message) { }
}
