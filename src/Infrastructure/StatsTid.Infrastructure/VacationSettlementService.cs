using System.Text.Json;
using Microsoft.Extensions.Logging;
using Npgsql;
using StatsTid.Infrastructure.Outbox;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Interfaces;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Infrastructure;

/// <summary>
/// S68 / TASK-6804 (ADR-033 D3/D5/D6) — the atomic vacation-settlement pass. Exposes
/// <see cref="SettleAsync"/>, which the TASK-6805 <c>SettlementCloseService</c> BackgroundService
/// invokes once per due <c>(employee, VACATION, entitlement_year)</c> tuple inside a caller-owned
/// transaction.
///
/// <para>
/// <b>The pass (ALL in ONE caller-owned tx under the advisory lock; ADR-018 D3):</b>
/// <list type="number">
///   <item>acquire <c>pg_advisory_xact_lock(hashtext('employee-' || employeeId))</c> FIRST — the
///     SAME key as the ADR-032 D4 consumption lock, so a racing Skema-save / profile revaluation
///     writing <c>used</c> on the closing year's balance cannot interleave with this close writing
///     next-year <c>carryover_in</c>;</item>
///   <item>in-lock idempotency re-check — if an ACTIVE (non-REVERSED) settlement row already exists
///     for this tuple, no-op (a concurrent poller won the race; ADR-033 single-settle);</item>
///   <item>capture the IMMUTABLE snapshot (ADR-033 D3) — recorded per-absence feriedage, the
///     closed-year balance, the dated config, the §21 transfer-agreement days, impediment=false;</item>
///   <item>PARTITION the disposition — a PURE function of the snapshot (the legal core; matches the
///     S66 D9 <c>expiring</c> mapping);</item>
///   <item>WRITE the settlement row + audit, the §21 <c>carryover_in</c> on next year's balance,
///     emit the events on <c>employee-{id}</c> via the outbox, and the <c>audit_projection</c> row
///     sync-in-tx via <see cref="IAuditProjectionMapperRegistry"/> + <see cref="AuditProjectionRepository"/>.</item>
/// </list>
/// </para>
///
/// <para>
/// <b>Quantity-determinism (ADR-033 D3, priority 2).</b> Every settled quantity is computed from
/// the captured snapshot — never re-derived after capture. The partition is a static pure function
/// (<see cref="Partition"/>); replay reads the recorded snapshot verbatim and reproduces the buckets
/// byte-identically.
/// </para>
///
/// <para>
/// <b>No <c>used</c> mutation / no balance "zeroing" (ADR-032 D2 + ADR-033 D6 clarification).</b>
/// Only §21 writes <c>carryover_in</c> (next year). The §24/§34 disposition lives on the settlement
/// row; <c>used</c> stays pinned to recorded absences and the closing ferieår's monthly <c>saldo</c>
/// is NOT retroactively zeroed (the balance readers special-case a settled year — TASK-6807).
/// </para>
/// </summary>
public sealed class VacationSettlementService
{
    private readonly EntitlementBalanceRepository _balanceRepo;
    private readonly EntitlementConfigRepository _configRepo;
    private readonly UserRepository _userRepo;
    private readonly UserAgreementCodeRepository _agreementCodeRepo;
    private readonly VacationTransferAgreementRepository _transferRepo;
    private readonly VacationSettlementRepository _settlementRepo;
    private readonly IEmploymentProfileResolver _profileResolver;
    private readonly IOutboxEnqueue _outbox;
    private readonly IAuditProjectionMapperRegistry _auditRegistry;
    private readonly AuditProjectionRepository _auditRepo;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<VacationSettlementService> _logger;

    private const string MonthlyAccrualModel = "MONTHLY_ACCRUAL";

    /// <summary>
    /// S80 / TASK-8002 (ADR-033 Slice 2) — the SPECIAL_HOLIDAY (særlige feriedage) entitlement type.
    /// Mirrors <see cref="EntitlementPeriodResolver.SpecialHolidayType"/>; routed to the DEDICATED
    /// §15 stk.2/§17 godtgørelse-only settle path (R4) — NEVER the shared §21/§24/§34 VACATION
    /// partition (whose <c>overCap = disposable − CarryoverMax</c> with CarryoverMax=0 would flag the
    /// whole balance as a §34 candidate → the exact compliance bug R4 forbids).
    /// </summary>
    private const string SpecialHolidayType = EntitlementPeriodResolver.SpecialHolidayType;

    /// <summary>YEAR_END trigger (ADR-033 D5) — the poll-driven boundary close.</summary>
    private const string YearEndTrigger = "YEAR_END";

    /// <summary>TERMINATION trigger (ADR-033 D5/D9; SPRINT-70 R5) — the crystallized leaver settlement.</summary>
    private const string TerminationTrigger = "TERMINATION";

    private const string StateSettled = "SETTLED";
    private const string StatePendingReview = "PENDING_REVIEW";

    /// <summary>The crystallization-basis marker recorded on TERMINATION snapshots: part months are
    /// counted by the day (QUAL-308). Snapshots that carry <c>S26_WHOLE_MONTH</c> were counted by touched
    /// months; each stores its own earned figure and is never recomputed.</summary>
    private const string CrystallizationBasisS26PartMonthByDay = "S26_PART_MONTH_BY_DAY";

    /// <summary>Snapshot JSON options — settle-time inputs persisted verbatim (camelCase, enum-as-string off).</summary>
    private static readonly JsonSerializerOptions SnapshotJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public VacationSettlementService(
        EntitlementBalanceRepository balanceRepo,
        EntitlementConfigRepository configRepo,
        UserRepository userRepo,
        UserAgreementCodeRepository agreementCodeRepo,
        VacationTransferAgreementRepository transferRepo,
        VacationSettlementRepository settlementRepo,
        IEmploymentProfileResolver profileResolver,
        IOutboxEnqueue outbox,
        IAuditProjectionMapperRegistry auditRegistry,
        AuditProjectionRepository auditRepo,
        TimeProvider timeProvider,
        ILogger<VacationSettlementService> logger)
    {
        _balanceRepo = balanceRepo;
        _configRepo = configRepo;
        _userRepo = userRepo;
        _agreementCodeRepo = agreementCodeRepo;
        _transferRepo = transferRepo;
        _settlementRepo = settlementRepo;
        _profileResolver = profileResolver;
        _outbox = outbox;
        _auditRegistry = auditRegistry;
        _auditRepo = auditRepo;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>
    /// Settle one closed <c>(employee, entitlementType, entitlementYear)</c> in the caller-owned
    /// transaction. Idempotent: a no-op if an active settlement already exists (the in-lock
    /// re-check, plus the partial-unique-index 23505 backstop). The caller commits or rolls back —
    /// this method does NOT (so the read-your-write / forced-rollback all-or-nothing contract holds
    /// across the row + carryover + events + audit row).
    /// </summary>
    /// <param name="employeeId">The employee being settled.</param>
    /// <param name="entitlementType">The entitlement type (VACATION in slice 1).</param>
    /// <param name="entitlementYear">The entitlement year being closed (its ferieår-end is the boundary).</param>
    /// <param name="trigger">YEAR_END (poll) or TERMINATION.</param>
    /// <param name="conn">The caller's open connection (the advisory lock is taken on THIS connection).</param>
    /// <param name="tx">The caller's active transaction (all writes participate in it; ADR-018 D3).</param>
    /// <param name="leaverGoLiveFloor">S70 Step-7a B1 (SPRINT-70 R2/D13) — the leaver-level
    /// settlement go-live floor (<c>Settlement:GoLiveDate</c>), re-checked IN-LOCK on the re-read
    /// user: a leaver whose <c>employment_end_date</c> is ≤ this floor is a pre-launch boundary the
    /// system never tracked (manual fallback per D13) and yields the benign
    /// <see cref="SettlementOutcome.NotDueUnderLock"/> no-op. Null = the caller supplied no floor
    /// (direct/test drives); <b>the close service ALWAYS supplies it</b> for Step-B calls.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The settlement outcome (its settled row, <see cref="SettlementOutcome.AlreadySettled"/>,
    /// or the S70 Step-7a benign <see cref="SettlementOutcome.NotDueUnderLock"/> no-op).</returns>
    public async Task<SettlementOutcome> SettleAsync(
        string employeeId,
        string entitlementType,
        int entitlementYear,
        string trigger,
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        DateOnly? leaverGoLiveFloor = null,
        CancellationToken ct = default)
    {
        // (0) S70 / TASK-7004 (SPRINT-70 R5; ADR-033 slice 3a) — the pass now accepts YEAR_END
        // (the S68 auto-partition / the R4 leaver deferred-disposition row) and TERMINATION (the
        // crystallized termination settlement record). Any OTHER trigger still fails loudly.
        if (!string.Equals(trigger, YearEndTrigger, StringComparison.Ordinal)
            && !string.Equals(trigger, TerminationTrigger, StringComparison.Ordinal))
        {
            throw new NotSupportedException(
                $"Vacation settlement trigger '{trigger}' is not supported (YEAR_END / TERMINATION).");
        }

        // (1) Advisory lock FIRST, on the caller's tx connection, held to commit (ADR-032 D4). Same
        // key as EmployeeConsumptionLock (hashtext('employee-' || id)) — serializes vs a racing
        // Skema-save / profile revaluation that writes `used` on the closing year's balance row.
        // (The helper lives in Backend.Api, out of this assembly's scope; the lock VALUE is what
        // matters for mutual exclusion, so the identical SQL is inlined here — DECLARED in the report.)
        await using (var lockCmd = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtext('employee-' || @employeeId))", conn, tx))
        {
            lockCmd.Parameters.AddWithValue("employeeId", employeeId);
            await lockCmd.ExecuteScalarAsync(ct);
        }

        // (2) In-lock idempotency re-check — if a concurrent poller already produced an active
        // (non-REVERSED) settlement for this tuple, no-op (ADR-033 single-settle).
        var existing = await _settlementRepo.GetActiveAsync(conn, tx, employeeId, entitlementType, entitlementYear, ct);
        if (existing is not null)
        {
            // S70 R7b (SPRINT-70) — a TERMINATION whose target ferieår already holds an active row
            // of a DIFFERENT trigger (the YEAR_END close won) is a genuine conflict the 3a reversal
            // gap cannot resolve (reverse-then-re-settle is 3b): REFUSE with a durable loud signal
            // (SettlementManualReviewFlagged + ADR-026 audit + log), write NO vacation_settlements
            // row (the partial-unique single-active index forbids a second active row; the YEAR_END
            // row is left untouched), and return WITHOUT throwing — the close service treats it as
            // handled. Flagged-ONCE idempotency is the R3 any-trigger due-enumeration anti-join
            // (TASK-7005); THIS in-tx guard is the race backstop only. A duplicate TERMINATION
            // (existing.Trigger == TERMINATION) stays the benign AlreadySettled no-op below — the
            // same single-settle race the YEAR_END path swallows.
            if (string.Equals(trigger, TerminationTrigger, StringComparison.Ordinal)
                && !string.Equals(existing.Trigger, TerminationTrigger, StringComparison.Ordinal))
            {
                return await RefuseTerminationConflictAsync(
                    conn, tx, employeeId, entitlementType, entitlementYear, existing, ct);
            }

            _logger.LogInformation(
                "Vacation settlement no-op: active {State} settlement already exists for {EmployeeId}/{Type}/{Year} (in-lock re-check).",
                existing.SettlementState, employeeId, entitlementType, entitlementYear);
            return SettlementOutcome.AlreadySettled(existing);
        }

        // (2b) S71 / TASK-7104 (SPRINT-71 R3) — bare-reversal marker rejection, IN-LOCK. A tuple
        // whose latest reversed row carries `bare_reversal_not_due` is TERMINAL in 3b: the Step-B
        // enumeration's shared anti-join already excludes it, but THIS check is the in-lock twin
        // (the S70 B1 lesson — every enumeration predicate re-evaluated under the lock). Without
        // it, a direct/stale drive would re-settle the tuple at sequence 1 and collide with the
        // REVERSED row's composite PK (a raw 23505 every poll). Benign NotDue: no row, no event,
        // no throw — marker-clearing + the R1 g+1 revival are the REHIRE follow-up's obligation.
        if (await _settlementRepo.HasBareReversalMarkerAsync(conn, tx, employeeId, entitlementType, entitlementYear, ct))
        {
            _logger.LogDebug(
                "Vacation settlement NotDue for {EmployeeId}/{Type}/{Year}: the tuple carries the " +
                "bare-reversal not-due marker (SPRINT-71 R3) — bare reversal is terminal in 3b.",
                employeeId, entitlementType, entitlementYear);
            return SettlementOutcome.NotDueUnderLock();
        }

        // (3) The in-lock employee re-read — UNCONDITIONALLY terminated-inclusive (SPRINT-70 R9d):
        // Step B always runs AFTER Step A's deactivation flip, and the R4 leaver other-ferieår rows
        // settle with trigger=YEAR_END on an inactive employee — an is_active-filtered read would
        // throw on EVERY post-flip settlement. NOT keyed on the trigger (the active-employee case is
        // a strict subset; the pass is system-internal — access control does not ride this filter).
        var user = await _userRepo.GetByIdIncludingTerminatedAsync(conn, tx, employeeId, ct)
            ?? throw new InvalidOperationException(
                $"Vacation settlement: employee {employeeId} not found.");

        // (3·SH) S80 / TASK-8002 — the SPECIAL_HOLIDAY §15 stk.2/§17 godtgørelse fork is handled BELOW,
        // AFTER the in-lock TERMINATION + leaver guards (S80 Step-5a BLOCKER-1: branching it here, before
        // those guards, would settle/pay a tuple that became a leaver/not-due AFTER enumeration but before
        // this lock — a TOCTOU. SPECIAL_HOLIDAY reaches its dedicated godtgørelse path only as an ACTIVE,
        // non-leaver YEAR_END tuple; the leaver fork fails it closed (R12 termination-interaction non-goal)).

        // (3a) S70 TERMINATION fork (SPRINT-70 R5/R6) — the crystallized termination settlement
        // record. Settles to the END DATE (§26 basis, part months by the day), never the ferieår end; writes
        // NO carryover and emits NO §21/§24 events.
        if (string.Equals(trigger, TerminationTrigger, StringComparison.Ordinal))
        {
            // S70 Step-7a BLOCKER B1 (Codex, fix-forward) — re-evaluate the FULL termination-due
            // predicate IN-LOCK on the re-read user BEFORE any write (the R12 contract). The
            // enumeration's due decision (SettlementCloseService.ResolveLeaverTupleTrigger) is
            // taken OUTSIDE this lock; an admin end-date correction can win the lock race and
            // commit state under which this tuple is no longer due — R1 REACTIVATES the user on a
            // correct-to-future date (a reactivated user is NOT a leaver), and a correct-to-passed
            // PRE-GO-LIVE date makes the boundary the D13 manual fallback. ANY clause failure ⇒ the
            // benign NotDue no-op: NO row, NO event, NO throw — the tuple is simply no longer due;
            // the next poll re-enumerates against fresh state (no refire loop) — and NEVER a
            // fall-through to any other settlement path. The predicate is the pure unit-pinned
            // IsTerminationDueUnderLock below.
            if (!IsTerminationDueUnderLock(
                    user.IsActive, user.EmploymentEndDate, entitlementYear, leaverGoLiveFloor, CopenhagenToday()))
            {
                _logger.LogDebug(
                    "Vacation settlement NotDue (TERMINATION) for {EmployeeId}/{Type}/{Year}: the in-lock " +
                    "due re-evaluation failed (isActive={IsActive}, endDate={EndDate}, goLiveFloor={Floor}) — " +
                    "no longer due under lock; corrected state wins (SPRINT-70 Step-7a B1).",
                    employeeId, entitlementType, entitlementYear,
                    user.IsActive, user.EmploymentEndDate, leaverGoLiveFloor);
                return SettlementOutcome.NotDueUnderLock();
            }

            return await SettleTerminationAsync(
                conn, tx, employeeId, entitlementType, entitlementYear, user,
                sequence: 1, superseding: false, ct);
        }

        // (3b) S70 R4 leaver fork + leak-proofing pin R4(b) — the leaver/no-partition decision keys
        // on the IN-LOCK RE-READ employment_end_date vs the Copenhagen business date, NEVER on
        // caller-supplied state (a Step-A flip race can never yield a partitioned settlement for a
        // terminated employee). A leaver's OTHER due ferieår (trigger=YEAR_END on an employee whose
        // end date has passed) gets the fail-closed deferred-disposition PENDING_REVIEW row — NO
        // §21/§24 auto-partition arithmetic is invented for leavers, NO carryover write, NO
        // VacationAutoPaidOut into the S69 §24 staging.
        if (user.EmploymentEndDate is { } leaverEndDate && leaverEndDate < CopenhagenToday())
        {
            // S80 Step-5a BLOCKER-1 — a SPECIAL_HOLIDAY tuple whose employee became a leaver (end date
            // passed) under the lock is NOT settled: the SPECIAL_HOLIDAY×termination godtgørelse
            // interaction is an explicit 8002 NON-GOAL (R12). Fail-closed NotDue — NO godtgørelse, NO
            // VACATION-shaped leaver-deferred row, NO event (a future termination-interaction slice owns it).
            if (string.Equals(entitlementType, SpecialHolidayType, StringComparison.Ordinal))
            {
                _logger.LogDebug(
                    "Vacation settlement NotDue (SPECIAL_HOLIDAY leaver) for {EmployeeId}/{Year}: the " +
                    "SPECIAL_HOLIDAY×leaver godtgørelse interaction is a deferred non-goal (S80 R12).",
                    employeeId, entitlementYear);
                return SettlementOutcome.NotDueUnderLock();
            }

            // S70 Step-7a BLOCKER B1 (Codex, fix-forward) — the SAME R2/D13 go-live floor,
            // re-checked IN-LOCK on the re-read end date. A pre-go-live leaver is the manual
            // fallback (the system never tracked that boundary): it must NEITHER get the
            // deferred-disposition row NOR fall through to the ACTIVE §21/§24 auto-partition
            // below — the benign NotDue no-op is the ONLY exit (pinned no-fall-through).
            if (leaverGoLiveFloor is { } goLiveFloor && leaverEndDate <= goLiveFloor)
            {
                _logger.LogDebug(
                    "Vacation settlement NotDue (leaver-deferred) for {EmployeeId}/{Type}/{Year}: in-lock " +
                    "end date {EndDate} is on/before the go-live floor {Floor} — pre-go-live leaver is the " +
                    "D13 manual fallback; no deferred row, no auto-partition (SPRINT-70 Step-7a B1).",
                    employeeId, entitlementType, entitlementYear, leaverEndDate, goLiveFloor);
                return SettlementOutcome.NotDueUnderLock();
            }

            // YEAR_END is never due for the year that holds the last day, nor for any later year. The
            // poller can have chosen it before the last day was recorded.
            // - The year holding the last day is settled as TERMINATION only (R6): a YEAR_END row would
            //   show a debt as 0 and could not be waived. The next poll chooses TERMINATION.
            // - A later year has no employment in it: a row would ask HR to review 0 earned days. The
            //   next poll does not ask for it (SettlementCloseService.ResolveLeaverTupleTrigger).
            if (entitlementYear >= ResolveTerminationFerieaar(leaverEndDate))
            {
                _logger.LogDebug(
                    "Vacation settlement NotDue (YEAR_END) for {EmployeeId}/{Type}/{Year}: the year holds the " +
                    "last day {EndDate} (settled as TERMINATION) or starts after it.",
                    employeeId, entitlementType, entitlementYear, leaverEndDate);
                return SettlementOutcome.NotDueUnderLock();
            }

            return await SettleLeaverDeferredDispositionAsync(
                conn, tx, employeeId, entitlementType, entitlementYear, user, leaverEndDate, ct);
        }

        // (3·SH) S80 / TASK-8002 (ADR-033 Slice 2, R4 HARD) — the SPECIAL_HOLIDAY §15 stk.2/§17
        // godtgørelse. Reached ONLY for an ACTIVE (non-leaver), non-TERMINATION YEAR_END SPECIAL_HOLIDAY
        // tuple (the TERMINATION + leaver forks above fail it closed). A DEDICATED godtgørelse-only
        // partition + settle that NEVER threads through the shared VACATION Partition()/
        // SettleActiveYearEndAsync — its overCap = disposable − CarryoverMax (CarryoverMax=0 for
        // SPECIAL_HOLIDAY) would flag the whole balance as a §34 candidate → PENDING_REVIEW, the exact
        // compliance bug R4 forbids. NO §21/§24/§34/§22, NO over-cap, NO PENDING_REVIEW: the unused
        // remainder → godtgørelse payout_days; the row settles SETTLED. (The SPECIAL_HOLIDAY auto-close
        // is itself R5-gated DORMANT pre-§15-stk.1 in the close service.)
        if (string.Equals(entitlementType, SpecialHolidayType, StringComparison.Ordinal))
        {
            return await SettleSpecialHolidayGodtgoerelseAsync(
                conn, tx, employeeId, entitlementType, entitlementYear, user, ct);
        }

        // ACTIVE-employee YEAR_END auto-partition — the S68 pass, extracted VERBATIM into
        // SettleActiveYearEndAsync for S71 supersession reuse (TASK-7104). sequence 1 +
        // superseding:false keep this path byte-identical to the pre-S71 behavior.
        return await SettleActiveYearEndAsync(
            conn, tx, employeeId, entitlementType, entitlementYear, user,
            sequence: 1, superseding: false, ct);
    }

    /// <summary>
    /// The ACTIVE-employee YEAR_END auto-partition (the S68 pass, ADR-033 D5/D6/D10 — moved
    /// method-bodily out of <see cref="SettleAsync"/> by S71 / TASK-7104 so
    /// <see cref="ResettleSupersedingAsync"/> can reuse it at the R1 next-generation sequence).
    /// <paramref name="sequence"/> is 1 on the normal first-settlement path;
    /// <paramref name="superseding"/> hardens the supersession context: a 23505 single-settle
    /// collision is RETHROWN (the reversal tx holds the advisory lock and just REVERSED the only
    /// active row — a collision there is a defect, and the whole reversal must roll back), and
    /// the SPRINT-71 R4 supersede-side fail-closed guard refuses a §21 <c>carryover_in</c> write
    /// into a year that itself holds an active settlement row
    /// (<see cref="SupersedingCarryoverConflictException"/> ⇒ FULL rollback by the caller).
    /// </summary>
    private async Task<SettlementOutcome> SettleActiveYearEndAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        string employeeId, string entitlementType, int entitlementYear, User user,
        int sequence, bool superseding, CancellationToken ct)
    {
        // Capture the immutable snapshot (ADR-033 D3). All inputs are pinned as-of the boundary;
        // quantities below are a pure function of this object (no live re-derivation after capture).
        var (snapshot, snapshotJson) = await CaptureSnapshotAsync(
            conn, tx, employeeId, entitlementType, entitlementYear, user,
            terminationCutoff: null, terminationDate: null, deferredDisposition: false, ct);

        // (4) Partition the disposition — pure fn of the snapshot (the legal core; matches S66 D9).
        var partition = Partition(snapshot);

        // (5) Decide state. A §34 forfeiture-candidate (over_cap > 0) must NOT be auto-forfeited in
        // 1a (ADR-033 D10) — flag for human disposition. The §21/§24 buckets ARE executed in BOTH
        // states. (IsFeriehindret is false in slice 1; impediment modeling lands in slice 4.)
        var hasForfeitCandidate = partition.ForfeitDays > 0m;
        var settlementState = hasForfeitCandidate ? "PENDING_REVIEW" : "SETTLED";

        // (6) Atomic writes — settlement row + audit, §21 carryover, events (outbox), audit_projection.
        // sequence: 1 on the first settlement; the S71 supersession path allocates the R1
        // next-generation sequence (2g−1) and passes it in.
        var row = new VacationSettlementRow
        {
            EmployeeId = employeeId,
            EntitlementType = entitlementType,
            EntitlementYear = entitlementYear,
            Sequence = sequence,
            SettlementState = settlementState,
            Trigger = YearEndTrigger,
            SnapshotJson = snapshotJson,
            TransferDays = partition.TransferDays,
            PayoutDays = partition.PayoutDays,
            ForfeitDays = partition.ForfeitDays,
            Version = 1,
        };

        var actorId = $"system:settlement-close:{YearEndTrigger}";
        const string actorRole = "System";

        VacationSettlementRow persisted;
        try
        {
            persisted = await _settlementRepo.InsertAsync(conn, tx, row, snapshotJson, actorId, actorRole, ct);
        }
        catch (DuplicateActiveSettlementException)
        {
            // S71 / TASK-7104 — in the SUPERSEDING context this cannot be a benign race: the
            // reversal tx holds the advisory lock and just REVERSED the tuple's only active row,
            // so an active-index collision means a writer bypassed the R12 lock. Rethrow — the
            // reversal service rolls back the WHOLE tx (R4 full-rollback-on-failed-leg).
            if (superseding) throw;

            // The single-settle backstop fired between the in-lock re-check and the INSERT (a
            // concurrent poller committed first). Swallow benignly ONLY when the winning active row
            // is re-read — then exactly one settlement stands. A NULL re-read is the defect case the
            // three sibling recovery blocks (TERMINATION ~L620, leaver-deferred ~L760, SPECIAL_HOLIDAY
            // ~L916) ALL fail LOUDLY on: the 23505 PROVED an active row existed at insert time, so a
            // null re-read means it vanished mid-race — impossible under the advisory lock, i.e. a real
            // invariant breach, NOT a benign no-op. NEVER report the UNPERSISTED candidate row as
            // settled (a fabricated success) — fail loud (ADR-033 D10) exactly like the siblings, so
            // the close/reversal service surfaces the breach instead of masking it.
            _logger.LogInformation(
                "Vacation settlement no-op: 23505 single-settle backstop for {EmployeeId}/{Type}/{Year}.",
                employeeId, entitlementType, entitlementYear);
            var winner = await _settlementRepo.GetActiveAsync(conn, tx, employeeId, entitlementType, entitlementYear, ct);
            return winner is not null
                ? SettlementOutcome.AlreadySettled(winner)
                : throw new InvalidOperationException(
                    $"Vacation settlement: 23505 single-active collision for {employeeId}/{entitlementType}/" +
                    $"{entitlementYear} (YEAR_END auto-partition), but no active settlement row is visible " +
                    "on re-read — refusing to fabricate an AlreadySettled outcome from the unpersisted candidate row.");
        }

        // §21 carryover (ADR-033 D5/D6) — DERIVED from transfer_days; idempotent (overwrite, not add).
        // In slice 1 the next-year carryover total IS the §21 term (the §22 term is 0). If the
        // next-year row does not exist yet, it is created with next year's OWN year-start quota and
        // with `used` = the Σ already booked into next year (QUAL-196; owner Q4; cycle-3 ruling R1):
        // see ResolveCarryoverSeedQuotaAsync. An existing next-year row keeps its quota and used.
        //
        // WARNING 1 (Codex Step-5a) — SKIP the carryover write when transfer is zero. WriteCarryoverInAsync
        // OVERWRITES next-year carryover_in (SET, not +=); calling it with 0 would CLOBBER any
        // carryover that an independent producer (a future §22 path, a manual seed) may already have
        // written to that next-year row. The §21 term is the ONLY carryover producer in slice 1, and
        // when there is no §21 transfer there is nothing for this pass to contribute — so leave the
        // next-year row untouched. (The >0 case keeps its derived-overwrite shape — re-run idempotent.)
        if (partition.TransferDays > 0m)
        {
            // S71 / TASK-7104 (SPRINT-71 R4) — the supersede-side fail-closed guard: a
            // SUPERSEDING settlement must never write `carryover_in` into a year that itself
            // holds an active settlement row (that year's recorded disposition is final; a
            // retroactive carryover mutation would corrupt it). Throw ⇒ the reversal service
            // rolls back the WHOLE reversal tx (no partial states — the original row stands).
            if (superseding)
            {
                var nextYearActive = await _settlementRepo.GetActiveAsync(
                    conn, tx, employeeId, entitlementType, entitlementYear + 1, ct);
                if (nextYearActive is not null)
                {
                    throw new SupersedingCarryoverConflictException(
                        employeeId, entitlementType, entitlementYear + 1,
                        nextYearActive.SettlementState, nextYearActive.Trigger);
                }
            }

            var seedQuota = await ResolveCarryoverSeedQuotaAsync(
                employeeId, entitlementType, entitlementYear + 1, snapshot.ResetMonth,
                user.AgreementCode, settledYearQuota: snapshot.AnnualQuota, ct);
            await _balanceRepo.WriteCarryoverInAsync(
                conn, tx, employeeId, entitlementType, entitlementYear + 1,
                carryoverDays: partition.TransferDays, seedQuota: seedQuota,
                seedResetMonth: snapshot.ResetMonth, seedAbsenceTypes: [SettledAbsenceType(entitlementType)], ct);
        }

        // Events on employee-{id} (ADR-018 D6) via the outbox + the ADR-026 audit_projection row
        // sync-in-tx per emitted event (ADR-026 D13; the BackgroundService dispatch site — a NEW
        // dispatch pattern that reuses the registry+repo seam, not an endpoint).
        var streamId = $"employee-{employeeId}";
        var auditTargetOrgId = user.PrimaryOrgId; // employee → primary_org_id (TENANT_TARGETED; ADR-033 D-mapping)

        if (partition.TransferDays > 0m)
        {
            var carryoverEvent = new VacationCarryoverExecuted
            {
                EmployeeId = employeeId,
                EntitlementType = entitlementType,
                EntitlementYear = entitlementYear,
                Sequence = sequence,
                Snapshot = snapshot,
                TransferDays = partition.TransferDays,
                ActorId = actorId,
                ActorRole = actorRole,
            };
            await EmitAsync(conn, tx, streamId, carryoverEvent, actorId, auditTargetOrgId, auditTargetOrgId, ct);
        }

        if (partition.PayoutDays > 0m)
        {
            var payoutEvent = new VacationAutoPaidOut
            {
                EmployeeId = employeeId,
                EntitlementType = entitlementType,
                EntitlementYear = entitlementYear,
                Sequence = sequence,
                Snapshot = snapshot,
                PayoutDays = partition.PayoutDays,
                ActorId = actorId,
                ActorRole = actorRole,
            };
            await EmitAsync(conn, tx, streamId, payoutEvent, actorId, auditTargetOrgId, auditTargetOrgId, ct);
        }

        if (hasForfeitCandidate)
        {
            var flaggedEvent = new SettlementManualReviewFlagged
            {
                EmployeeId = employeeId,
                EntitlementType = entitlementType,
                EntitlementYear = entitlementYear,
                Sequence = sequence,
                Snapshot = snapshot,
                FlaggedDays = partition.ForfeitDays,
                ActorId = actorId,
                ActorRole = actorRole,
            };
            await EmitAsync(conn, tx, streamId, flaggedEvent, actorId, auditTargetOrgId, auditTargetOrgId, ct);
        }

        _logger.LogInformation(
            "Vacation settlement {State} for {EmployeeId}/{Type}/{Year}: transfer={Transfer} payout={Payout} forfeit={Forfeit}.",
            settlementState, employeeId, entitlementType, entitlementYear,
            partition.TransferDays, partition.PayoutDays, partition.ForfeitDays);

        return SettlementOutcome.Settled(persisted, partition);
    }

    /// <summary>
    /// The absence type whose recorded feriedage the settlement counts for an entitlement type: the
    /// settled year's consumption read (<see cref="ReadRecordedFeriedageAsync"/>) and the <c>used</c>
    /// seed of a next-year row the carryover creates (QUAL-196) both key on it, so the two agree.
    /// SPECIAL_HOLIDAY is booked as <see cref="AbsenceTypes.SpecialHolidayAllowance"/>; VACATION,
    /// CARE_DAY and SENIOR_DAY are booked under their own name (the Backend's <c>EntitlementMapping</c>,
    /// which Infrastructure cannot reference, maps exactly these). No absence type maps to CHILD_SICK
    /// (the child's sick days are counted per illness, QUAL-236), so its identity name matches no row.
    /// </summary>
    private static string SettledAbsenceType(string entitlementType) => entitlementType switch
    {
        SpecialHolidayType => AbsenceTypes.SpecialHolidayAllowance,
        _ => entitlementType,
    };

    /// <summary>
    /// QUAL-196 (owner Q4, 2026-11-11; cycle-3 ruling R1) — the <c>total_quota</c> a carryover gives
    /// a next-year balance row it creates: the config in force on the first day of that NEXT year,
    /// never the settled year's quota and never the live row's. Read through the Skema save's
    /// resolver chain with year N+1's start as the operation date: the OK version at that date, the
    /// agreement dated there (else <paramref name="liveAgreementCode"/>), that key's live (open) row
    /// as the chain's live operand, then
    /// <see cref="DatedEntitlementConfigResolver.ResolveDatedConfigAsync"/> at the year start
    /// (ADR-021 D4, ADR-023 D3 graceful). No part-time fraction is applied: VACATION is a flat day
    /// count by law (ADR-031; OA-6).
    ///
    /// <para><b>The graceful chain is confined to this seed.</b> The snapshot's own valuation reads
    /// stay fail-closed (ADR-033 D10); this value only fills <c>total_quota</c> of a row that did not
    /// exist, which the settlement never values. The factory is built here from the two repositories
    /// the service already holds, so the service's constructor (and the R4 isolation pin on it) is
    /// unchanged.</para>
    ///
    /// <para><b>A key with no open row.</b> The chain needs a live operand (the Skema save skips its
    /// quota work without one), but a carryover writes a legal transfer and cannot skip. So when the
    /// key's open row is gone (an admin closed it with no successor), the seed is the dated row in
    /// force at year N+1's start under the same key, read directly: that is still the quota the
    /// year began with. (At the YEAR_END close this reaches only a next-year key that differs from the
    /// employee's current one: with no open row under the current key, the close's own snapshot
    /// capture refuses first, fail-closed, ADR-033 D10. The feriehindring rescue captures nothing,
    /// so it reaches this read for any key.)</para>
    ///
    /// <para><b>OA-5 (ruled 2026-11-11).</b> Only when year N+1's key has no row in force at the year
    /// start at all (neither an open row nor a dated row at that date) does the seed fall back to
    /// <paramref name="settledYearQuota"/>, and the fallback is logged. A legal transfer is never
    /// refused for its seed; a row created that way keeps the settled year's total even if a
    /// next-year config row is added later (QUAL-196's OA-5 residual; unreachable from the seeds,
    /// where every agreement has an open VACATION row under both OK versions).</para>
    /// </summary>
    /// <param name="employeeId">The employee whose next-year row may be created.</param>
    /// <param name="entitlementType">The settled entitlement type (VACATION).</param>
    /// <param name="nextEntitlementYear">The year the carryover lands in (settled year + 1).</param>
    /// <param name="resetMonth">The type's <c>reset_month</c> (the settlement snapshot's).</param>
    /// <param name="liveAgreementCode">The employee's live agreement code — the chain's fallback when
    /// no dated agreement row covers year N+1's start (the Skema save passes the same operand).</param>
    /// <param name="settledYearQuota">The settled year's quota — OA-5's fallback only.</param>
    public async Task<decimal> ResolveCarryoverSeedQuotaAsync(
        string employeeId, string entitlementType, int nextEntitlementYear, int resetMonth,
        string liveAgreementCode, decimal settledYearQuota, CancellationToken ct = default)
    {
        var nextYearStart = EntitlementPeriodResolver
            .ResolveForYear(entitlementType, resetMonth, nextEntitlementYear).AccrualStart;
        var nextYearOkVersion = OkVersionResolver.ResolveVersion(nextYearStart);
        var nextYearAgreement = await _agreementCodeRepo.GetByUserIdAtAsync(employeeId, nextYearStart, ct)
            ?? liveAgreementCode;
        var liveConfig = await _configRepo.GetCurrentOpenAsync(
            entitlementType, nextYearAgreement, nextYearOkVersion, ct);
        if (liveConfig is null)
        {
            // No open row under year N+1's key: the row dated at the year start, same key (see the
            // remarks); OA-5 only when that is missing too.
            var yearStartRow = await _configRepo.GetByTypeAtAsync(
                entitlementType, nextYearAgreement, nextYearOkVersion, nextYearStart, ct);
            if (yearStartRow is not null)
                return yearStartRow.AnnualQuota;

            _logger.LogWarning(
                "Vacation carryover seed (OA-5): no {Type} config in force under agreement {Agreement} / {OkVersion} " +
                "at {NextYearStart} (no open row, no dated row) for {EmployeeId}; a next-year ({NextYear}) balance " +
                "row created by this carryover is seeded with the settled year's quota {SettledYearQuota}.",
                entitlementType, nextYearAgreement, nextYearOkVersion, nextYearStart, employeeId,
                nextEntitlementYear, settledYearQuota);
            return settledYearQuota;
        }

        var yearStartConfig = await new DatedEntitlementConfigResolverFactory(_configRepo, _agreementCodeRepo)
            .Create(employeeId, nextYearOkVersion, liveAgreementCode, nextYearAgreement)
            .ResolveDatedConfigAsync(entitlementType, nextYearStart, nextYearOkVersion, liveConfig, ct);
        return yearStartConfig.AnnualQuota;
    }

    // ------------------------------------------------------------------
    // S70 / TASK-7004 — the TERMINATION crystallization pass (SPRINT-70 R5/R6/R10/R12).
    // Runs inside SettleAsync's advisory-locked caller tx (the same ADR-032 D4 lock + ADR-018 D3
    // atomicity contract); invoked ONLY from SettleAsync after the in-lock re-check + user re-read.
    // ------------------------------------------------------------------

    /// <summary>
    /// The crystallized TERMINATION settlement record (SPRINT-70 R5). Crystallizes the end-date
    /// ferieår at the employment end date — <c>crystallized = max(0, EarnedToDate(asOf=endDate) +
    /// carryoverIn − consumedToEndDate)</c>, part months by the day (QUAL-308), flat per ADR-031 — and writes
    /// the row per the PINNED state rule: pre-clamp ≥ 0 ⇒ <c>SETTLED</c> with ALL bucket columns
    /// zero (<c>CrystallizedDays</c> lives in the snapshot ONLY — the source 3b's §26 line reads);
    /// pre-clamp NEGATIVE ⇒ <c>PENDING_REVIEW</c> with <c>forfeit_days = |pre-clamp|</c> (the S68
    /// flag convention; the over-taken §7 modregning question is 3b — the row PARKS, and the manual
    /// resolve endpoint 422-rejects TERMINATION rows). Emits <see cref="TerminationSettled"/> for
    /// BOTH outcomes (emitted-no-consumer, R10) + <see cref="SettlementManualReviewFlagged"/> on
    /// the PENDING_REVIEW outcome (the S68 D10 signal convention) — outbox + row + ADR-026 audit
    /// projection in the ONE caller tx. NO carryover write, NO §21/§24 events, NO payroll line
    /// (money-free, ADR-033 D1; the payout is the manual fallback until 3b).
    /// </summary>
    private async Task<SettlementOutcome> SettleTerminationAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        string employeeId, string entitlementType, int entitlementYear, User user,
        int sequence, bool superseding, CancellationToken ct)
    {
        // R5/R4(b) — the crystallization boundary is the IN-LOCK re-read employment_end_date.
        var endDate = user.EmploymentEndDate
            ?? throw new InvalidOperationException(
                $"Vacation settlement: TERMINATION settlement requested for employee {employeeId} " +
                "with no employment_end_date — fail closed (the leaver model is the quantity source).");

        // R6 — the TERMINATION settles the ferieår CONTAINING the end date. A caller-supplied year
        // that disagrees is a caller defect — fail loud (deterministic; never settle the wrong year).
        var targetYear = ResolveTerminationFerieaar(endDate);
        if (targetYear != entitlementYear)
        {
            throw new InvalidOperationException(
                $"Vacation settlement: TERMINATION for employee {employeeId} targets ferieår {targetYear} " +
                $"(end date {endDate:yyyy-MM-dd}, R6), but entitlementYear {entitlementYear} was requested.");
        }

        // R5 — snapshot at the SAME strictly-dated ferieår-start anchors as YEAR_END (fail-closed,
        // no live fallback), valued at the END DATE: Earned asOf=endDate (part months by the day),
        // Used = recorded absences with date ≤ endDate (NOT balance.Used — a post-end-date booking
        // cannot be taken and must not consume; the declared slice-1a divergence).
        var (snapshot, _) = await CaptureSnapshotAsync(
            conn, tx, employeeId, entitlementType, entitlementYear, user,
            terminationCutoff: endDate, terminationDate: endDate, deferredDisposition: false, ct);

        // The crystallization — a PURE function of the captured snapshot (ADR-033 D3); the result is
        // stamped INTO the snapshot (CrystallizedDays) so replay re-derives byte-identically from the
        // stored snapshot alone.
        var crystallization = CrystallizeTermination(snapshot);
        snapshot = snapshot with { CrystallizedDays = crystallization.CrystallizedDays };
        var snapshotJson = JsonSerializer.Serialize(snapshot, SnapshotJson);

        // sequence: 1 on the first settlement; the S71 supersession path (ResettleSupersedingAsync)
        // allocates the R1 next-generation sequence (2g−1) and passes it in.
        var row = new VacationSettlementRow
        {
            EmployeeId = employeeId,
            EntitlementType = entitlementType,
            EntitlementYear = entitlementYear,
            Sequence = sequence,
            SettlementState = crystallization.SettlementState,
            Trigger = TerminationTrigger,
            SnapshotJson = snapshotJson,
            TransferDays = 0m,                                    // R5 row shape: buckets zero;
            PayoutDays = 0m,                                      // CrystallizedDays is snapshot-only.
            ForfeitDays = crystallization.ForfeitFlagDays,        // |pre-clamp| FLAG iff negative (S68 convention).
            Version = 1,
        };

        var actorId = $"system:settlement-close:{TerminationTrigger}";
        const string actorRole = "System";

        VacationSettlementRow persisted;
        try
        {
            persisted = await _settlementRepo.InsertAsync(conn, tx, row, snapshotJson, actorId, actorRole, ct);
        }
        catch (DuplicateActiveSettlementException)
        {
            // S71 / TASK-7104 — in the SUPERSEDING context this cannot be a benign race nor an
            // R7b conflict to flag: the reversal tx holds the advisory lock and just REVERSED
            // the tuple's only active row, so an active-index collision means a writer bypassed
            // the R12 lock. Rethrow — the reversal service rolls back the WHOLE reversal tx
            // (SPRINT-71 R4 full-rollback-on-failed-leg; the original row stands).
            if (superseding) throw;

            // BLOCKER B3 (Codex Step-5a, TASK-7004 fix-forward) — SPRINT-70 R7b in the 23505
            // RECOVERY branch. Tx mechanics (verified): InsertAsync SAVEPOINT-wraps its INSERT and
            // ROLLBACK-TO-SAVEPOINTs before surfacing this exception (VacationSettlementRepository
            // ~L102-176), so the caller tx is USABLE here — the winner re-read and the refusal
            // emissions below ride the SAME tx. Reachability note: a SAME-sequence competing
            // insert violates BOTH the composite PK and the partial-unique ACTIVE index — Postgres
            // guarantees no particular constraint-check order (Codex c2 NOTE), and safety needs
            // none: a PK 23505 is rethrown raw by InsertAsync's discriminating catch (fails loudly
            // to the close service's per-tuple isolation; the NEXT poll's in-lock pre-check
            // refuses it), while an ACTIVE-index 23505 surfaces here and examines the winner.
            // Either path is D10-safe.
            var winner = await _settlementRepo.GetActiveAsync(conn, tx, employeeId, entitlementType, entitlementYear, ct);
            if (winner is null)
            {
                // The 23505 proved an active row existed at insert time; a null re-read means it
                // vanished mid-race. NEVER report the UNPERSISTED candidate row as settled (a
                // fabricated outcome) — fail loud (D10).
                throw new InvalidOperationException(
                    $"Vacation settlement: 23505 single-active collision for {employeeId}/{entitlementType}/" +
                    $"{entitlementYear} (TERMINATION), but no active settlement row is visible on re-read — " +
                    "refusing to fabricate an AlreadySettled outcome from the unpersisted candidate row.");
            }
            if (string.Equals(winner.Trigger, TerminationTrigger, StringComparison.Ordinal))
            {
                // A concurrent TERMINATION won — the benign single-settle race (the same no-op the
                // YEAR_END path swallows); exactly one settlement stands.
                _logger.LogInformation(
                    "Vacation settlement no-op: 23505 single-settle backstop for {EmployeeId}/{Type}/{Year} (TERMINATION).",
                    employeeId, entitlementType, entitlementYear);
                return SettlementOutcome.AlreadySettled(winner);
            }
            // The concurrent winner is ANOTHER trigger (YEAR_END) — the EXACT race R7b's backstop
            // exists for. A benign swallow here would suppress the conflict signal FOREVER: the R3
            // any-trigger due-enumeration anti-join (TASK-7005) excludes this tuple from every
            // future TERMINATION pass, so no later poll would re-raise it (a silent conflict — a
            // D10 violation). Refuse LOUDLY exactly like the in-lock pre-check path.
            return await RefuseTerminationConflictAsync(
                conn, tx, employeeId, entitlementType, entitlementYear, winner, ct);
        }

        // NO carryover write — a TERMINATION crystallizes the final balance; nothing transfers
        // (the no-carryover-writes invariant, SPRINT-70 R4).

        var streamId = $"employee-{employeeId}";
        var auditTargetOrgId = user.PrimaryOrgId;

        // R10 — TerminationSettled for BOTH outcomes (emitted-no-consumer in 3a; mapper + DI from
        // TASK-7001). The §26/§7 bucket day-counts stay 0 — they are 3b payroll-emission scope; the
        // crystallized quantity rides the snapshot (R5).
        var terminationEvent = new TerminationSettled
        {
            EmployeeId = employeeId,
            EntitlementType = entitlementType,
            EntitlementYear = entitlementYear,
            Sequence = sequence,
            Snapshot = snapshot,
            PayoutDays = 0m,
            ModregningDays = 0m,
            UnearnedAdvanceDays = 0m,
            ActorId = actorId,
            ActorRole = actorRole,
        };
        await EmitAsync(conn, tx, streamId, terminationEvent, actorId, auditTargetOrgId, auditTargetOrgId, ct);

        if (string.Equals(crystallization.SettlementState, StatePendingReview, StringComparison.Ordinal))
        {
            // The S68 D10 signal convention — a PENDING_REVIEW close emits the flagged event with
            // the flagged remainder (here the over-taken |pre-clamp|, parked until 3b's §7/waiver).
            var flaggedEvent = new SettlementManualReviewFlagged
            {
                EmployeeId = employeeId,
                EntitlementType = entitlementType,
                EntitlementYear = entitlementYear,
                Sequence = sequence,
                Snapshot = snapshot,
                FlaggedDays = crystallization.ForfeitFlagDays,
                ActorId = actorId,
                ActorRole = actorRole,
            };
            await EmitAsync(conn, tx, streamId, flaggedEvent, actorId, auditTargetOrgId, auditTargetOrgId, ct);
        }

        _logger.LogInformation(
            "Vacation settlement {State} (TERMINATION) for {EmployeeId}/{Type}/{Year}: end date {EndDate}, " +
            "crystallized={Crystallized} (pre-clamp {PreClamp}), forfeitFlag={ForfeitFlag}.",
            crystallization.SettlementState, employeeId, entitlementType, entitlementYear, endDate,
            crystallization.CrystallizedDays, crystallization.PreClamp, crystallization.ForfeitFlagDays);

        return SettlementOutcome.Settled(persisted, partition: null);
    }

    /// <summary>
    /// SPRINT-70 R4 — a leaver's OTHER due ferieår (trigger=YEAR_END, employment end date passed on
    /// the in-lock re-read): the fail-closed deferred-disposition row. NO §21/§24 auto-partition
    /// arithmetic is invented for leavers — the row is written PENDING_REVIEW with
    /// <c>forfeit_days = the FULL disposable</c> (the S68 flag convention — a FLAG, not a §34
    /// disposition), <c>transfer_days = payout_days = 0</c>, snapshot at the SAME strictly-dated
    /// ferieår-start anchors WITH the <c>DeferredDisposition</c> marker. NO carryover write, NO
    /// <see cref="VacationCarryoverExecuted"/>, NO <see cref="VacationAutoPaidOut"/> (nothing may
    /// leak into the S69 §24 staging). Resolved via the EXISTING CAS manual FORFEIT/DEFER workflow
    /// UNCHANGED (DEFER is marker-only in 3a — no resolve disposition writes carryover_in).
    ///
    /// <para>With nothing left (the disposable is 0, also when days are owed) the row is <c>SETTLED</c> with 0
    /// days and no event is sent.</para>
    /// </summary>
    private async Task<SettlementOutcome> SettleLeaverDeferredDispositionAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        string employeeId, string entitlementType, int entitlementYear, User user, DateOnly leaverEndDate,
        CancellationToken ct)
    {
        // Normal YEAR_END boundary valuation (the same operands the D9 reader renders), with the
        // DeferredDisposition marker + the leaver's end date documenting WHY no partition ran.
        var (snapshot, snapshotJson) = await CaptureSnapshotAsync(
            conn, tx, employeeId, entitlementType, entitlementYear, user,
            terminationCutoff: null, terminationDate: leaverEndDate, deferredDisposition: true, ct);

        // The pure partition is computed ONLY for its Disposable figure (the full unpartitioned
        // remainder) — its §21/§24/§34 buckets are deliberately NOT applied (R4 no-partition).
        var disposable = Partition(snapshot).Disposable;

        // Nothing left, or a debt: HR has nothing to decide on this row, so it is settled with 0 days and no
        // event, as for a person still employed. A debt is on HR's own list (VacationDebtReader).
        var nothingLeft = disposable == 0m;

        const int sequence = 1;
        var row = new VacationSettlementRow
        {
            EmployeeId = employeeId,
            EntitlementType = entitlementType,
            EntitlementYear = entitlementYear,
            Sequence = sequence,
            SettlementState = nothingLeft ? StateSettled : StatePendingReview,    // fail-closed (ADR-033 D10)
            Trigger = YearEndTrigger,
            SnapshotJson = snapshotJson,
            TransferDays = 0m,
            PayoutDays = 0m,
            ForfeitDays = disposable,                // the FULL disposable as a FLAG (S68 convention)
            Version = 1,
        };

        var actorId = $"system:settlement-close:{YearEndTrigger}";
        const string actorRole = "System";

        VacationSettlementRow persisted;
        try
        {
            persisted = await _settlementRepo.InsertAsync(conn, tx, row, snapshotJson, actorId, actorRole, ct);
        }
        catch (DuplicateActiveSettlementException)
        {
            _logger.LogInformation(
                "Vacation settlement no-op: 23505 single-settle backstop for {EmployeeId}/{Type}/{Year} (leaver deferred-disposition).",
                employeeId, entitlementType, entitlementYear);
            // B3 consistency (DECLARED, TASK-7004 fix-forward): the winner re-read must never
            // fabricate an outcome from the UNPERSISTED candidate row. No trigger discrimination
            // here — R7b is TERMINATION-specific; ANY active winner for the tuple is the benign
            // single-settle no-op for this YEAR_END-trigger pass. The savepoint in InsertAsync
            // keeps this tx usable (same mechanics as the TERMINATION catch).
            var winner = await _settlementRepo.GetActiveAsync(conn, tx, employeeId, entitlementType, entitlementYear, ct);
            return winner is not null
                ? SettlementOutcome.AlreadySettled(winner)
                : throw new InvalidOperationException(
                    $"Vacation settlement: 23505 single-active collision for {employeeId}/{entitlementType}/" +
                    $"{entitlementYear} (leaver deferred-disposition), but no active settlement row is visible " +
                    "on re-read — refusing to fabricate an AlreadySettled outcome from the unpersisted candidate row.");
        }

        if (nothingLeft)
        {
            _logger.LogInformation(
                "Vacation settlement SETTLED with nothing left (leaver) for {EmployeeId}/{Type}/{Year}.",
                employeeId, entitlementType, entitlementYear);
            return SettlementOutcome.Settled(persisted, partition: null);
        }

        // NO carryover write; NO VacationCarryoverExecuted / VacationAutoPaidOut emissions (R4).
        var streamId = $"employee-{employeeId}";
        var flaggedEvent = new SettlementManualReviewFlagged
        {
            EmployeeId = employeeId,
            EntitlementType = entitlementType,
            EntitlementYear = entitlementYear,
            Sequence = sequence,
            Snapshot = snapshot,
            FlaggedDays = disposable,
            ActorId = actorId,
            ActorRole = actorRole,
        };
        await EmitAsync(conn, tx, streamId, flaggedEvent, actorId, user.PrimaryOrgId, user.PrimaryOrgId, ct);

        _logger.LogInformation(
            "Vacation settlement PENDING_REVIEW (leaver deferred-disposition) for {EmployeeId}/{Type}/{Year}: " +
            "end date {EndDate} passed — full disposable {Disposable} flagged, NO auto-partition (SPRINT-70 R4).",
            employeeId, entitlementType, entitlementYear, leaverEndDate, disposable);

        return SettlementOutcome.Settled(persisted, partition: null);
    }

    // ------------------------------------------------------------------
    // S80 / TASK-8002 (ADR-033 Slice 2, R4/R8) — the SPECIAL_HOLIDAY (særlige feriedage)
    // §15 stk.2/§17 godtgørelse close. Runs inside SettleAsync's advisory-locked caller tx (the
    // SAME ADR-032 D4 lock + ADR-018 D3 atomicity contract); invoked ONLY from SettleAsync's
    // (3·SH) fork after the in-lock re-check + the user re-read. DEDICATED — it never threads
    // through the shared §21/§24/§34 VACATION Partition()/SettleActiveYearEndAsync (R4 HARD).
    // ------------------------------------------------------------------

    /// <summary>
    /// The §15 stk.2/§17 godtgørelse-only settle (SPRINT-80 R4). The unused remainder of the
    /// SPECIAL_HOLIDAY accrual year — <c>max(0, earned − used − planned)</c> (CarryoverIn is always
    /// 0; SPECIAL_HOLIDAY has NO §15 stk.1 carryover modeled yet) — settles ENTIRELY to the
    /// godtgørelse <c>payout_days</c> bucket. The row settles <c>SETTLED</c> with
    /// <c>payout_days = remainder</c> and ALL other buckets (transfer/forfeit) 0:
    /// NO §21/§24/§34/§22, NO over-cap, NO PENDING_REVIEW (the §34 PENDING_REVIEW path the VACATION
    /// <see cref="Partition"/> takes with CarryoverMax=0 is the exact compliance bug this method
    /// avoids — R4). Emits <see cref="SaerligeFeriedagePaidOut"/> (PayoutDays = the remainder) +
    /// its ADR-026 audit projection in the ONE caller tx (R8). Money-free: a DAY-COUNT, SLS owns the
    /// 2½% (§17 ≠ §10's 2,02%; R11/R12). Replay-deterministic: the remainder is a pure function of
    /// the captured snapshot.
    /// </summary>
    private async Task<SettlementOutcome> SettleSpecialHolidayGodtgoerelseAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        string employeeId, string entitlementType, int entitlementYear, User user, CancellationToken ct)
    {
        // The SPECIAL_HOLIDAY period geometry (R10 resolver): calendar accrual (1 Jan Y .. 31 Dec Y),
        // taking window 1 May (Y+1) .. 30 Apr (Y+2), godtgørelse boundary 30 Apr (Y+2). reset_month is
        // irrelevant to SPECIAL_HOLIDAY's geometry (fixed by law) — the resolver ignores it for the type.
        var period = EntitlementPeriodResolver.ResolveForYear(entitlementType, resetMonth: 1, entitlementYear);

        // ══ S141 / TASK-14101 — THE SAME ANCHOR AND THE SAME FAIL-CLOSED POSTURE AS VACATION ══
        // (owner ruling OQ-2 (a), 2026-09-11 — the ruling covers særlige feriedage explicitly, not as
        // a footnote.)
        //
        // THE DEFECT, and why it was harder to see here than on the VACATION path. The shape was
        // identical: agreement, OK version and position were all read AS-OF the accrual start —
        // 1 January of the accrual year — which for a January-to-August hire is a date before they
        // were employed. The difference was only in HOW IT FAILED. VACATION threw, loudly, so the
        // defect announced itself. This path DEGRADED SILENTLY: `?? user.AgreementCode` quietly
        // substituted TODAY's live agreement, and a three-deep config fallback chain quietly
        // substituted TODAY's live config. A mid-year hire's first accrual year therefore settled
        // under whatever agreement the employee happens to be on now — with nothing in the logs,
        // nothing in the audit trail, and a plausible-looking settlement row.
        //
        // WHY THAT SILENT SUBSTITUTION IS NOT COSMETIC — and why the comment that used to stand here
        // was FALSE IN EFFECT. It read: "the godtgørelse is a day-count, not a value, so no §24
        // wage-mapping key is needed here". The §15 stk.2/§17 export emitter contradicts it
        // flatly: it validates `snapshot.AgreementCode`, `snapshot.OkVersion` and
        // `snapshot.SettlementBoundaryDate` fail-closed and then resolves the godtgørelse lønart
        // from exactly those three plus `snapshot.Position`
        // (Integrations.Payroll/Services/SettlementExportEmitter.cs:716-737). So this snapshot IS a
        // wage-mapping key carrier, and a silently-substituted agreement code on it keys a REAL
        // payout line under the wrong agreement — the same ADR-033 D7 breach the VACATION path was
        // made fail-closed to prevent. (The harm is payroll-key CORRECTNESS, not replay determinism:
        // the snapshot is frozen, so a replay reproduces the wrong key faithfully.)
        //
        // THE FIX: anchor at max(accrual start, hire) exactly as VACATION does, and make the key
        // FAIL-CLOSED — the `?? user.AgreementCode` fallback is gone, and so is the live-config
        // chain. A SPECIAL_HOLIDAY year whose dated history cannot be pinned now fails loudly on
        // every poll (per-tuple isolation; it is retried) until an operator repairs the history,
        // rather than staging a wrong-keyed godtgørelse line.
        var accrualStart = period.AccrualStart;
        var anchorDate = AnchorAtOrAfterHire(accrualStart, user.EmploymentStartDate);

        // FAIL-CLOSED, same ruling and same reasoning as the VACATION twin (Orchestrator ruling,
        // S141 wave 1): a hire after the END of the accrual year puts the anchor outside the year
        // being settled, every dated read then succeeds against a period the employee was not
        // employed for, and the result is an audited zero-godtgørelse row for a year they did not
        // work here. Restoring the throw keeps OQ-2 (a) inside the case it was ruled about — the
        // PARTIAL year — rather than extending it to a year with no employment in it at all.
        //
        // The comparand is the ACCRUAL end (31 Dec Y), not `period.Boundary` (30 Apr Y+2): the
        // boundary is when the godtgørelse settles, whereas the accrual window is the period the
        // employee must have overlapped for anything to have accrued at all.
        if (anchorDate > period.AccrualEnd)
        {
            throw new InvalidOperationException(
                $"SPECIAL_HOLIDAY settlement: employee {employeeId} was not employed during accrual year " +
                $"{entitlementYear} — the accrual window runs {accrualStart:yyyy-MM-dd}..{period.AccrualEnd:yyyy-MM-dd} " +
                $"and the employment start date is {user.EmploymentStartDate:yyyy-MM-dd}, which is after it " +
                $"ends. The settlement anchor (the later of the two, {anchorDate:yyyy-MM-dd}) would fall " +
                "outside the year being settled, so the captured agreement/OK-version/config/position key " +
                "would describe a period this settlement does not cover. Capture fails closed rather than " +
                "recording an audited zero-godtgørelse settlement for a year the employee did not work.");
        }

        var okVersion = OkVersionResolver.ResolveVersion(anchorDate);
        var datedAgreement = await _agreementCodeRepo.GetByUserIdAtAsync(employeeId, anchorDate, ct)
            ?? throw new InvalidOperationException(
                $"SPECIAL_HOLIDAY settlement: no dated user_agreement_codes row covers {anchorDate:yyyy-MM-dd} " +
                $"(the settlement anchor — the later of the accrual start and the employment start date) " +
                $"for employee {employeeId}; cannot capture the §15 stk.2/§17 wage-type-mapping agreement_code " +
                "(ADR-033 D7) — settlement capture fails closed rather than keying the godtgørelse payout off " +
                "the employee's current live agreement.");
        var datedConfig =
            await _configRepo.GetByTypeAtAsync(entitlementType, datedAgreement, okVersion, anchorDate, ct)
            ?? throw new InvalidOperationException(
                $"SPECIAL_HOLIDAY settlement: no dated entitlement_configs row covers {anchorDate:yyyy-MM-dd} " +
                $"(the settlement anchor) for {entitlementType} under agreement '{datedAgreement}' " +
                $"(ok_version {okVersion}) for employee {employeeId}; settlement capture fails closed rather " +
                "than valuing the §15 godtgørelse against the employee's current live entitlement config.");

        // Earned at the ACCRUAL END (31 Dec Y) — the resolver's AccrualEnd, NOT the later 30-Apr-(Y+2)
        // settlement boundary. AccrualMath counts only the twelve months of the earning year (QUAL-360), so
        // the later date would give the same figure; the accrual end is the date it is about. Flat
        // day-count (no part-time fraction, ADR-031). MONTHLY_ACCRUAL accrues to the accrual end; an
        // IMMEDIATE config grants the full quota up-front.
        //
        // S137 / ADR-040 D9 — OWNER RULING 2026-08-26 (OQ-1a): the leaver END-cap. Before S137 this
        // line valued a leaver's særlige feriedage to 31 Dec Y REGARDLESS of the leave date, so an
        // employee who left 30 Jun Y was credited a full year's 5 days (over-count: 5.0 instead of
        // 6 × 0,42 = 2,52). The owner ruled this a DELIBERATE settlement-value change on the ADR-033
        // rails, fixed by threading user.EmploymentEndDate as AccrualMath's end-cap: earned now
        // stops at the last employed day (null end ⇒ open-ended, byte-identical to before). Note
        // the S80 BLOCKER-1 leaver guard in SettleAsync still fails a PASSED-end-date SPECIAL_HOLIDAY
        // tuple closed (R12 non-goal); the cap governs the reachable case — an end date recorded but
        // not yet passed at settle time — and makes the value correct by construction when the
        // termination-interaction slice eventually routes leavers here. RED-on-old provenance:
        // SpecialHolidayLeaverAccrualCapTests (mid-year leaver settles 2.52, the old code paid 5.0).
        var earned = string.Equals(datedConfig.AccrualModel, MonthlyAccrualModel, StringComparison.Ordinal)
            ? AccrualMath.EarnedToDate(
                entitlementType, datedConfig.AnnualQuota, accrualStart, user.EmploymentStartDate, period.AccrualEnd,
                user.EmploymentEndDate)
            : datedConfig.AnnualQuota;

        // Used = the recorded SPECIAL_HOLIDAY feriedage within the TAKING window [1 May Y+1, 30 Apr Y+2]
        // (absence_type SPECIAL_HOLIDAY_ALLOWANCE — the consumption mapping; ReadRecordedFeriedageAsync
        // already maps the type). The taking window — NOT the accrual window — is where særlige
        // feriedage are consumed (Cirkulære 021-24 §12 stk.2). Planned = the balance row's planned (0
        // when no row). CarryoverIn is always 0 for SPECIAL_HOLIDAY (no §15 stk.1 modeled).
        var recordedAbsences = await ReadRecordedFeriedageAsync(
            conn, tx, employeeId, entitlementType, period.TakingStart, period.Boundary, ct);
        var used = recordedAbsences.Sum(a => a.Feriedage);

        var balance = await _balanceRepo.GetByEmployeeAndTypeAsync(conn, tx, employeeId, entitlementType, entitlementYear, ct);
        var planned = balance?.Planned ?? 0m;

        var snapshot = new VacationSettlementSnapshot
        {
            RecordedAbsences = recordedAbsences,
            Earned = earned,
            Used = used,
            Planned = planned,
            CarryoverIn = 0m,                              // SPECIAL_HOLIDAY: no §15 stk.1 carryover modeled.
            AnnualQuota = datedConfig.AnnualQuota,
            CarryoverMax = datedConfig.CarryoverMax,       // 0 for SPECIAL_HOLIDAY — but NEVER read as a §34 cap here (R4).
            ResetMonth = datedConfig.ResetMonth,
            OkVersion = okVersion,
            AgreementCode = datedAgreement,
            // Dated position at the S141 anchor — the fourth component of the §15 stk.2/§17 lønart
            // key the emitter resolves off this snapshot, read at the SAME instant as AgreementCode
            // and OkVersion above so the key is internally consistent.
            //
            // ★ FAIL-CLOSED, matching the VACATION path — and the history of this line is worth
            // keeping, because the FIRST ruling on it was wrong.
            //
            // S141 / TASK-14101 reported this read's null-tolerance as an asymmetry, and the
            // Orchestrator initially registered it as a quality finding (QUAL-171) rather than
            // fixing it, reasoning that widening "fail-closed" to `position` exceeded owner ruling
            // OQ-2 (a). **The Step-5a external lens called that a BLOCKER and was right.** The
            // ruling made the SPECIAL_HOLIDAY *snapshot key* fail-closed like VACATION's, and
            // `position` IS one of the four components of that key — the emitter resolves the
            // §15 stk.2/§17 lønart from (time_type, ok_version, agreement_code, position). So
            // closing this hole APPLIES the ruling; it does not widen it. The first reading
            // conflated two different things, which is why the correction is recorded here:
            //   • a MISSING profile row at the anchor — silent wrong data, now throws (this line);
            //   • a RESOLVED profile whose Position is itself null — legitimate, passed through,
            //     exactly as the VACATION path does, because the emitter's '' default mapping is
            //     the deliberate product answer for "no position recorded".
            // Before this, a missing row degraded to null, the emitter coalesced null to "", and
            // the seeded '' default row RESOLVED a mapping — so an absent profile staged a real
            // payout line under a wage type nobody chose. That is the exact defect class this
            // sprint exists to remove: a value that is not the truth being read as though it were.
            Position = (await _profileResolver.GetByEmployeeIdAtAsync(employeeId, anchorDate, ct)
                ?? throw new InvalidOperationException(
                    $"SPECIAL_HOLIDAY settlement: no dated employee_profiles row covers " +
                    $"{anchorDate:yyyy-MM-dd} (the settlement anchor — the later of the accrual " +
                    $"start and the employment start date) for employee {employeeId}; cannot " +
                    "capture the §15 stk.2/§17 wage-type-mapping position (ADR-033 D7) — capture " +
                    "fails closed rather than degrading to the '' default mapping.")).Position,
            // The godtgørelse settlement boundary — 30 Apr (Y+2), the §12 stk.2 afholdelsesperiode end.
            SettlementBoundaryDate = period.Boundary,
            TransferAgreementDays = 0m,                    // no §21 for SPECIAL_HOLIDAY.
            IsFeriehindret = false,                        // no §22 for SPECIAL_HOLIDAY (R4).
        };

        // The godtgørelse remainder — a PURE function of the snapshot (ADR-033 D3 quantity-determinism):
        // the unused, untransferred balance, clamped at ≥ 0. ALL of it is the §15 stk.2/§17 godtgørelse.
        var partition = PartitionSpecialHoliday(snapshot);
        var snapshotJson = JsonSerializer.Serialize(snapshot, SnapshotJson);

        var row = new VacationSettlementRow
        {
            EmployeeId = employeeId,
            EntitlementType = entitlementType,
            EntitlementYear = entitlementYear,
            Sequence = 1,
            SettlementState = StateSettled,                // R4: ALWAYS SETTLED — never PENDING_REVIEW.
            Trigger = YearEndTrigger,                      // the boundary close.
            SnapshotJson = snapshotJson,
            TransferDays = 0m,                             // R4 godtgørelse-only row shape.
            PayoutDays = partition.PayoutDays,             // the §15 stk.2/§17 godtgørelse day-count.
            ForfeitDays = 0m,                              // R4: NO §34 — særlige feriedage are never forfeited.
            Version = 1,
        };

        var actorId = $"system:settlement-close:{YearEndTrigger}";
        const string actorRole = "System";

        VacationSettlementRow persisted;
        try
        {
            persisted = await _settlementRepo.InsertAsync(conn, tx, row, snapshotJson, actorId, actorRole, ct);
        }
        catch (DuplicateActiveSettlementException)
        {
            // The single-settle backstop fired between the in-lock re-check and the INSERT (a concurrent
            // poller committed first). Swallow benignly — exactly one settlement stands (mirrors the
            // YEAR_END path). The winner re-read must never fabricate an outcome from the unpersisted row.
            _logger.LogInformation(
                "SPECIAL_HOLIDAY settlement no-op: 23505 single-settle backstop for {EmployeeId}/{Type}/{Year}.",
                employeeId, entitlementType, entitlementYear);
            var winner = await _settlementRepo.GetActiveAsync(conn, tx, employeeId, entitlementType, entitlementYear, ct);
            return winner is not null
                ? SettlementOutcome.AlreadySettled(winner)
                : throw new InvalidOperationException(
                    $"SPECIAL_HOLIDAY settlement: 23505 single-active collision for {employeeId}/{entitlementType}/" +
                    $"{entitlementYear}, but no active settlement row is visible on re-read — refusing to " +
                    "fabricate an AlreadySettled outcome from the unpersisted candidate row.");
        }

        // NO carryover write (SPECIAL_HOLIDAY has no §15 stk.1 carryover; R4). Emit the godtgørelse
        // event (R8) — the §15 stk.2/§17 payout day-count off the IMMUTABLE snapshot — + its ADR-026
        // audit projection in the ONE caller tx.
        var streamId = $"employee-{employeeId}";
        var auditTargetOrgId = user.PrimaryOrgId;
        var godtgoerelseEvent = new SaerligeFeriedagePaidOut
        {
            EmployeeId = employeeId,
            EntitlementType = entitlementType,
            EntitlementYear = entitlementYear,
            Sequence = 1,
            Snapshot = snapshot,
            PayoutDays = partition.PayoutDays,
            ActorId = actorId,
            ActorRole = actorRole,
        };
        await EmitAsync(conn, tx, streamId, godtgoerelseEvent, actorId, auditTargetOrgId, auditTargetOrgId, ct);

        _logger.LogInformation(
            "SPECIAL_HOLIDAY settlement SETTLED (§15 stk.2/§17 godtgørelse) for {EmployeeId}/{Type}/{Year}: " +
            "earned={Earned} used={Used} planned={Planned} → godtgørelse payout_days={Payout} " +
            "(boundary {Boundary}).",
            employeeId, entitlementType, entitlementYear, earned, used, planned,
            partition.PayoutDays, period.Boundary);

        return SettlementOutcome.Settled(persisted, partition);
    }

    /// <summary>
    /// SPRINT-80 R4 — the SPECIAL_HOLIDAY §15 stk.2/§17 godtgørelse partition. PURE function of the
    /// captured snapshot (ADR-033 D3 quantity-determinism; replay-stable). The unused remainder is the
    /// disposable balance — <c>max(0, Earned + CarryoverIn − Used − Planned)</c> (CarryoverIn is 0 for
    /// SPECIAL_HOLIDAY) — and ALL of it is the godtgørelse <c>PayoutDays</c>. There is NO over-cap, NO
    /// §34 forfeiture, NO §21 transfer: <see cref="SettlementPartition.TransferDays"/> and
    /// <see cref="SettlementPartition.ForfeitDays"/> are ALWAYS 0 (the deliberate divergence from the
    /// VACATION <see cref="Partition"/>, whose <c>overCap = disposable − CarryoverMax</c> with
    /// CarryoverMax=0 would forfeit the whole balance — the compliance bug R4 forbids). Day-count only
    /// (NUMERIC(6,2) precision, ToEven — the D9 convention); money-free (SLS owns the 2½%; R11).
    /// </summary>
    internal static SettlementPartition PartitionSpecialHoliday(VacationSettlementSnapshot s)
    {
        var remainder = Math.Max(0m, s.Earned + s.CarryoverIn - s.Used - s.Planned);
        var payout = Round2(remainder);
        return new SettlementPartition(
            Disposable: payout,
            UnderCap: payout,   // the whole disposable is "under cap" in the godtgørelse-only sense (no §34 ceiling).
            OverCap: 0m,        // NEVER an over-cap remainder (R4 — særlige feriedage are not §34-forfeited).
            TransferDays: 0m,   // no §21 transfer.
            PayoutDays: payout, // ALL of it → the §15 stk.2/§17 godtgørelse.
            ForfeitDays: 0m);   // no §34 forfeiture.
    }

    /// <summary>
    /// SPRINT-70 R7b — the TERMINATION-vs-active-YEAR_END conflict refusal (the in-tx race
    /// backstop behind the R3 any-trigger due-enumeration anti-join). Emits the durable loud
    /// signal (<see cref="SettlementManualReviewFlagged"/> on the conflicting row's identity, no
    /// snapshot — nothing was settled) + its ADR-026 audit row + a warning log, writes NO
    /// <c>vacation_settlements</c> row (the partial-unique single-active index forbids a second
    /// active row; the YEAR_END row is left untouched), and returns WITHOUT throwing. The
    /// documented 3a interim deviation from ADR-033's reverse-then-re-settle (R7c) — the reversal
    /// infrastructure is 3b.
    /// </summary>
    private async Task<SettlementOutcome> RefuseTerminationConflictAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        string employeeId, string entitlementType, int entitlementYear,
        VacationSettlementRow conflicting, CancellationToken ct)
    {
        // Terminated-inclusive read (R9d) — the refusal fires precisely for leavers; the org lookup
        // for the ADR-026 audit context must not dead-end on the is_active filter.
        var user = await _userRepo.GetByIdIncludingTerminatedAsync(conn, tx, employeeId, ct)
            ?? throw new InvalidOperationException(
                $"Vacation settlement: employee {employeeId} not found.");

        var actorId = $"system:settlement-close:{TerminationTrigger}";
        const string actorRole = "System";

        var flaggedEvent = new SettlementManualReviewFlagged
        {
            EmployeeId = employeeId,
            EntitlementType = entitlementType,
            EntitlementYear = entitlementYear,
            Sequence = conflicting.Sequence, // the CONFLICTING row's identity — no new row exists
            Snapshot = null,                 // nothing settled, nothing captured (the row keeps its own)
            FlaggedDays = 0m,                // a conflict signal, not a quantity disposition
            ActorId = actorId,
            ActorRole = actorRole,
        };
        await EmitAsync(conn, tx, $"employee-{employeeId}", flaggedEvent, actorId, user.PrimaryOrgId, user.PrimaryOrgId, ct);

        _logger.LogWarning(
            "Vacation settlement REFUSED (SPRINT-70 R7b): TERMINATION for {EmployeeId}/{Type}/{Year} conflicts " +
            "with an active {Trigger}/{State} settlement (sequence {Sequence}). SettlementManualReviewFlagged " +
            "emitted; NO row written; reverse-then-re-settle requires the 3b reversal infrastructure.",
            employeeId, entitlementType, entitlementYear,
            conflicting.Trigger, conflicting.SettlementState, conflicting.Sequence);

        return SettlementOutcome.Refused(conflicting);
    }

    /// <summary>
    /// SPRINT-70 R6 — the ferieår CONTAINING a termination end date, executable VERBATIM:
    /// <c>entitlementYear = endDate.Month >= 9 ? endDate.Year : endDate.Year - 1</c> (VACATION
    /// <c>reset_month</c> = 9, uniform by DB CHECK per S68 B1). 31 Jan / 31 Aug → the PRIOR
    /// calendar year's ferieår; 1 Sep → the SAME calendar year's ferieår.
    /// </summary>
    internal static int ResolveTerminationFerieaar(DateOnly endDate) =>
        endDate.Month >= 9 ? endDate.Year : endDate.Year - 1;

    /// <summary>
    /// S70 Step-7a BLOCKER B1 (Codex, fix-forward) — the IN-LOCK termination-due predicate,
    /// re-evaluated by <see cref="SettleAsync"/>'s TERMINATION fork against the re-read user
    /// AFTER the R12 advisory lock is held (the enumeration-time decision in
    /// <c>SettlementCloseService.ResolveLeaverTupleTrigger</c> is pre-lock and may be stale).
    /// PURE; unit-pinned per clause:
    /// <list type="number">
    ///   <item><description><paramref name="isActive"/> is FALSE — a reactivated user is NOT a
    ///   leaver (Step B only ever enumerates flipped leavers; the R1 correct-to-future
    ///   re-evaluation REACTIVATES). S147 / TASK-14710 (K-2, OQ-2): a leaver inside the manager's
    ///   5-day grace (D+1 .. D+5) is still active by design, so termination settlement is due only
    ///   from D+6, once Step A has switched them off; a reversal whose corrected end date lands in
    ///   the grace reactivates the leaver, so its re-settle is not due here (K-14);</description></item>
    ///   <item><description><paramref name="employmentEndDate"/> is non-null AND has PASSED on the
    ///   Copenhagen business date (<c>endDate &lt; copenhagenToday</c> — the end date is the LAST
    ///   day employed);</description></item>
    ///   <item><description>the D13 go-live floor: <paramref name="leaverGoLiveFloor"/> is null
    ///   (caller supplied no floor — the close service ALWAYS supplies it) OR the end date falls
    ///   STRICTLY AFTER it (a pre-go-live leaver is the manual fallback);</description></item>
    ///   <item><description>R6 — <paramref name="entitlementYear"/> IS the end-date ferieår
    ///   (<see cref="ResolveTerminationFerieaar"/>).</description></item>
    /// </list>
    /// ANY clause failure ⇒ the caller returns the benign
    /// <see cref="SettlementOutcome.NotDueUnderLock"/> no-op (no row, no event, no throw — the
    /// tuple is simply no longer due; the next poll re-enumerates against fresh state).
    /// </summary>
    public static bool IsTerminationDueUnderLock(
        bool isActive, DateOnly? employmentEndDate, int entitlementYear,
        DateOnly? leaverGoLiveFloor, DateOnly copenhagenToday)
    {
        if (isActive) return false;                                              // (1) reactivated ⇒ not a leaver
        if (employmentEndDate is not { } endDate) return false;                  // (2a) no leaver fact
        if (endDate >= copenhagenToday) return false;                            // (2b) not passed
        if (leaverGoLiveFloor is { } floor && endDate <= floor) return false;    // (3) D13 pre-go-live ⇒ manual fallback
        return ResolveTerminationFerieaar(endDate) == entitlementYear;           // (4) R6 tuple match
    }

    /// <summary>
    /// S71 / TASK-7104 (SPRINT-71 R4) — the supersede-as-YEAR_END in-lock eligibility predicate:
    /// the superseding settlement may run the ACTIVE §21/§24 auto-partition for the tuple year iff
    /// (1) the in-tx CORRECTED user is ACTIVE (the S70 R4 ACTIVE-branch leak-proofing: a
    /// manually-inactive user is never auto-partitioned), (2) the user is NOT a passed-end-date
    /// leaver (the second leak-proofing pin — a leaver must never traverse the §21/§24
    /// auto-partition; a future-dated end date is fine, mirroring the enumeration's ACTIVE
    /// branch), (3) the tuple's §21/§24 boundary (31 Dec of the ferieår-end year — the
    /// <c>SettlementCloseService.IsBoundaryPassed</c> geometry verbatim) falls STRICTLY AFTER the
    /// D13 go-live floor (null floor = clause waived, the direct/test-drive shape), and (4) that
    /// boundary has PASSED on the Copenhagen business date. PURE; unit-pinned.
    /// NOTE (declared): a passed-end-date leaver's OTHER-ferieår deferred-disposition row is NOT
    /// supersede-eligible in 3b — re-creating an identical fail-closed row is pointless and the
    /// pinned R4 eligibility list names only TERMINATION and the ACTIVE-branch YEAR_END; such a
    /// state yields NotDue ⇒ the reversal service full-rolls-back (bare reversal or the existing
    /// FORFEIT/DEFER resolve are the operator's channels there).
    /// </summary>
    public static bool IsYearEndSupersedeDueUnderLock(
        string entitlementType, bool isActive, DateOnly? employmentEndDate, int entitlementYear, int resetMonth,
        DateOnly? supersedeGoLiveFloor, DateOnly copenhagenToday)
    {
        if (!isActive) return false;                                             // (1) ACTIVE branch only
        if (employmentEndDate is { } endDate && endDate < copenhagenToday)
            return false;                                                        // (2) leak-proofing: passed-end-date leaver
        // S80 / TASK-8002 (8001 Step-5a WARNING) — the boundary now comes from the shared
        // EntitlementPeriodResolver, type-aware. VACATION reset_month 9 ⇒ 31 Dec E+1 (BEHAVIOR-IDENTICAL
        // to the prior inline `new DateOnly(entitlementYear, resetMonth, 1).AddYears(1).AddDays(-1)` →
        // 31-Dec-of-end-year derivation). The leftover inline `Month>=resetMonth`-shaped geometry would
        // mis-handle SPECIAL_HOLIDAY supersession (30 Apr Y+2, not 31 Dec) now that 8002 introduces
        // SPECIAL_HOLIDAY settlements — routing through the resolver type-guards it correctly.
        var boundary = EntitlementPeriodResolver
            .ResolveForYear(entitlementType, resetMonth, entitlementYear).Boundary;
        if (supersedeGoLiveFloor is { } floor && boundary <= floor)
            return false;                                                        // (3) D13 pre-go-live boundary ⇒ manual fallback
        return copenhagenToday > boundary;                                       // (4) boundary passed
    }

    /// <summary>
    /// S71 / TASK-7104 (SPRINT-71 R1/R4) — the SUPERSEDING settlement entry point, callable ONLY
    /// from <see cref="SettlementReversalService"/> inside the reversal tx (under the R12 advisory
    /// lock, AFTER the active row was CAS-reversed and any end-date correction applied). NOT
    /// top-level <see cref="SettleAsync"/>: its active-row no-op check would mis-handle the
    /// just-REVERSED tuple, its sequence-1 allocation collides with history, and its own due
    /// dispatch (incl. the leaver-deferred fork) is not the pinned supersession eligibility.
    ///
    /// <para>
    /// Re-reads the employee from the CURRENT in-tx state (the corrected facts win — R4) and
    /// dispatches TRIGGER-SPECIFICALLY: supersede-as-TERMINATION via ALL
    /// <see cref="IsTerminationDueUnderLock"/> clauses (incl. the caller-supplied D13 go-live
    /// floor), else supersede-as-YEAR_END via <see cref="IsYearEndSupersedeDueUnderLock"/>
    /// (boundary-passed + post-go-live + the S70 ACTIVE-branch leak-proofing predicates; the
    /// reset_month geometry resolves via the close-service live-config chain — unresolvable
    /// geometry ⇒ ineligible). NEITHER predicate holding ⇒ the benign
    /// <see cref="SettlementOutcome.NotDueUnderLock"/> — the caller treats the supersession leg
    /// as FAILED and rolls back the WHOLE reversal tx (no partial states). The reused internals
    /// run with <c>superseding: true</c>: 23505 rethrown raw, and the R4 supersede-side
    /// fail-closed carryover guard armed (<see cref="SupersedingCarryoverConflictException"/>).
    /// </para>
    /// </summary>
    /// <param name="conn">The reversal service's open connection (holds the R12 advisory lock).</param>
    /// <param name="tx">The reversal tx (the CAS-reverse + request-VOID + any end-date correction already ride it).</param>
    /// <param name="employeeId">The employee.</param>
    /// <param name="entitlementType">The entitlement type (the reversed row's).</param>
    /// <param name="entitlementYear">The reversed row's tuple year — the supersession re-settles the SAME tuple.</param>
    /// <param name="supersedingSequence">The R1 next-generation row sequence (2g−1), derived from the tuple's recorded history.</param>
    /// <param name="supersedeGoLiveFloor">The D13 go-live floor (caller-supplied; null = clause waived, the direct/test-drive shape).</param>
    /// <param name="ct">Cancellation token.</param>
    internal async Task<SettlementOutcome> ResettleSupersedingAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        string employeeId, string entitlementType, int entitlementYear,
        int supersedingSequence, DateOnly? supersedeGoLiveFloor, CancellationToken ct)
    {
        // The CURRENT in-tx user state (R9d terminated-inclusive; sees the lifecycle write the
        // reversal tx just applied — the corrected facts decide eligibility, never stale input).
        var user = await _userRepo.GetByIdIncludingTerminatedAsync(conn, tx, employeeId, ct)
            ?? throw new InvalidOperationException(
                $"Vacation settlement supersession: employee {employeeId} not found.");
        var today = CopenhagenToday();

        // S80 Step-5a BLOCKER-2 — SPECIAL_HOLIDAY supersession is OUT OF SCOPE for 8002. Routing it to
        // SettleActiveYearEndAsync (the YEAR_END supersede branch below) would hit the shared §34
        // Partition (CarryoverMax=0 → forfeit/PENDING_REVIEW), the R4-forbidden path; there is no
        // dedicated SPECIAL_HOLIDAY supersede-at-sequence path yet. Fail-closed: the reversal service
        // performs the R4 full rollback (the operator's alternative is the bare reversal verb). This is
        // unreachable today — the SPECIAL_HOLIDAY close is R5-gated DORMANT, so no SPECIAL_HOLIDAY
        // settlement exists to reverse+supersede — and is a recorded follow-up.
        if (string.Equals(entitlementType, SpecialHolidayType, StringComparison.Ordinal))
        {
            _logger.LogDebug(
                "Vacation settlement supersession NotDue (SPECIAL_HOLIDAY) for {EmployeeId}/{Year}: " +
                "SPECIAL_HOLIDAY supersession is a deferred non-goal (S80 Step-5a BLOCKER-2); the " +
                "reversal service performs the R4 full rollback.",
                employeeId, entitlementYear);
            return SettlementOutcome.NotDueUnderLock();
        }

        // (a) supersede-as-TERMINATION — ALL clauses incl. the go-live floor (SPRINT-71 R4).
        if (IsTerminationDueUnderLock(
                user.IsActive, user.EmploymentEndDate, entitlementYear, supersedeGoLiveFloor, today))
        {
            return await SettleTerminationAsync(
                conn, tx, employeeId, entitlementType, entitlementYear, user,
                supersedingSequence, superseding: true, ct);
        }

        // (b) supersede-as-YEAR_END — the ACTIVE auto-partition geometry. reset_month resolves on
        // the close-service live-config chain (users.agreement_code + ok_version); no resolvable
        // config ⇒ no geometry ⇒ ineligible (mirrors the enumeration's unconfigured-skip).
        var liveConfig = await _configRepo.GetCurrentOpenAsync(
            entitlementType, user.AgreementCode, user.OkVersion, ct);
        if (liveConfig is not null
            && IsYearEndSupersedeDueUnderLock(
                entitlementType, user.IsActive, user.EmploymentEndDate, entitlementYear,
                liveConfig.ResetMonth, supersedeGoLiveFloor, today))
        {
            return await SettleActiveYearEndAsync(
                conn, tx, employeeId, entitlementType, entitlementYear, user,
                supersedingSequence, superseding: true, ct);
        }

        // Neither trigger-specific predicate holds against the CORRECTED in-tx state ⇒ the
        // supersession leg fails: the reversal service rolls back EVERYTHING (R4 — no reversal
        // either; the original row stands; the operator's alternative is the explicit bare verb).
        _logger.LogDebug(
            "Vacation settlement supersession NotDue for {EmployeeId}/{Type}/{Year}: neither the " +
            "TERMINATION nor the ACTIVE YEAR_END eligibility predicate holds against the corrected " +
            "in-tx state (isActive={IsActive}, endDate={EndDate}, floor={Floor}) — the reversal " +
            "service performs the R4 full rollback.",
            employeeId, entitlementType, entitlementYear,
            user.IsActive, user.EmploymentEndDate, supersedeGoLiveFloor);
        return SettlementOutcome.NotDueUnderLock();
    }

    /// <summary>
    /// SPRINT-70 R5 — the TERMINATION crystallization. PURE function of the captured snapshot
    /// (ADR-033 D3 quantity-determinism; replay-stable): <c>pre-clamp = Earned + CarryoverIn −
    /// Used</c> (Earned = EarnedToDate asOf the end date, part months by the day; Used = recorded absences
    /// ≤ the end date; carryover_in INCLUDED — a previously transferred balance must not vanish),
    /// rounded to the 2dp storage precision (ToEven, the D9 reader convention) BEFORE the sign
    /// decision so the recorded row/state are mutually derivable from stored 2dp quantities. The sum
    /// and its rounding are <see cref="VacationDebt"/>, which the balance views read a debt with too.
    /// PINNED state rule (the agent invents NO legal logic): pre-clamp ≥ 0 ⇒ SETTLED
    /// (<see cref="TerminationCrystallization.CrystallizedDays"/> = pre-clamp; all row buckets
    /// zero); pre-clamp NEGATIVE ⇒ PENDING_REVIEW with the |pre-clamp| forfeit-FLAG (S68
    /// convention) and CrystallizedDays = 0 — parked until 3b's §7/waiver channel.
    /// </summary>
    internal static TerminationCrystallization CrystallizeTermination(VacationSettlementSnapshot s)
    {
        var preClamp = VacationDebt.Remainder(TerminationTrigger, s)!.Value; // always judged for this trigger
        var negative = preClamp < 0m;
        return new TerminationCrystallization(
            PreClamp: preClamp,
            CrystallizedDays: Math.Max(0m, preClamp),
            SettlementState: negative ? StatePendingReview : StateSettled,
            ForfeitFlagDays: VacationDebt.DaysOwed(TerminationTrigger, s));
    }

    // ------------------------------------------------------------------
    // S140 / TASK-14003 (refinement B1, HRP-010) — the READ-ONLY valuation entry point.
    // ------------------------------------------------------------------

    /// <summary>
    /// Captures the ADR-033 D3 valuation snapshot for a <c>(employee, type, ferieår)</c> tuple
    /// WITHOUT settling anything — the read-only entry point onto <see cref="CaptureSnapshotAsync"/>
    /// that the S140 HR follow-up §21 list (HRP-010) uses to obtain
    /// <c>Partition(snapshot).UnderCap</c> (the §21/§24 tranche) for an as-yet-unsettled year.
    ///
    /// <para>
    /// <b>Why this exists rather than a second implementation.</b> "The untaken fifth week" is a
    /// legal day-count. It is already computed, once, by the settlement valuation + the pure
    /// <see cref="Partition"/>. A list that re-derived it would create a SECOND implementation of
    /// a legal quantity, and two implementations of a legal quantity diverge. So the read reuses
    /// the writers' code instead of copying it.
    /// </para>
    ///
    /// <para>
    /// <b>Why it is behaviour-preserving.</b> Nothing inside <see cref="CaptureSnapshotAsync"/>
    /// changed — this is an ADDED sibling entry point, not a code move, so the settlement writers
    /// (<c>SettleActiveYearEndAsync</c>, <c>SettleTerminationAsync</c>,
    /// <c>SettleLeaverDeferredDispositionAsync</c>) call byte-identical code on a byte-identical
    /// path. The existing settlement suites are the pin.
    /// </para>
    ///
    /// <para>
    /// <b>What it deliberately does NOT do.</b> No write of any kind: no settlement row, no
    /// carryover, no outbox event, no audit row. No advisory lock either — a diagnostic read must
    /// not be able to block a settlement, and it needs no mutual exclusion because it persists
    /// nothing. The caller supplies a READ-ONLY transaction and rolls it back.
    /// </para>
    ///
    /// <para>
    /// <b>No <c>asOf</c> parameter, by design.</b> The D9 operands are defined by the FERIEÅR, not
    /// by today: <c>Earned</c> is valued at the ferieår end and <c>Planned</c> comes from the
    /// balance row. "Today" only decides WHICH ferieår is in the §21 window, which is the caller's
    /// decision — so passing a date in here would imply a re-valuation the model does not have.
    /// Called with <c>terminationCutoff: null</c> and <c>deferredDisposition: false</c>, i.e. the
    /// unchanged YEAR_END boundary valuation.
    /// </para>
    ///
    /// <para>
    /// <b>Fails closed, per employee.</b> The capture throws when the dated agreement-code,
    /// entitlement-config or employee-profile history at the ferieår start is missing (ADR-033
    /// D10 — never value against today's live data). That contract is preserved here: the caller
    /// is expected to catch per employee and report a cannot-compute marker rather than swallow
    /// the failure or fail the whole list.
    /// </para>
    ///
    /// <para>The employee is read TERMINATED-INCLUSIVE (SPRINT-70 R9d), the same read the
    /// settlement pass performs: a leaver's ferieår is exactly the case that must still resolve.</para>
    /// </summary>
    /// <param name="noLiveRules">Fail when no vacation rules are dated at the year's start, instead of
    /// falling back to today's: the close's own rule for a leaver.</param>
    internal async Task<VacationSettlementSnapshot> ValuateForReadAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        string employeeId, string entitlementType, int entitlementYear,
        CancellationToken ct = default, bool noLiveRules = false)
    {
        var user = await _userRepo.GetByIdIncludingTerminatedAsync(conn, tx, employeeId, ct)
            ?? throw new InvalidOperationException(
                $"Vacation settlement read-valuation: employee {employeeId} not found.");

        var (snapshot, _) = await CaptureSnapshotAsync(
            conn, tx, employeeId, entitlementType, entitlementYear, user,
            terminationCutoff: null, terminationDate: null, deferredDisposition: noLiveRules, ct);
        return snapshot;
    }

    // ------------------------------------------------------------------
    // Snapshot capture (ADR-033 D3). Reuses the EXACT D9 operands (BalanceEndpoints): the dated
    // config + earned-at-boundary via AccrualMath.EarnedToDate; the closed-year balance; the
    // recorded per-absence feriedage (ADR-032 D2). No re-valuation (ADR-033 D2).
    // ------------------------------------------------------------------

    /// <param name="conn">The caller's open connection.</param>
    /// <param name="tx">The caller's active transaction.</param>
    /// <param name="employeeId">The employee being settled.</param>
    /// <param name="entitlementType">The entitlement type.</param>
    /// <param name="entitlementYear">The entitlement year being settled.</param>
    /// <param name="user">The in-lock employee re-read (terminated-inclusive, R9d).</param>
    /// <param name="terminationCutoff">S70 / TASK-7004 (SPRINT-70 R5): when non-null, the
    /// TERMINATION valuation boundary — the employment end date. Earned crystallizes asOf THIS
    /// date (part months by the day) and <c>Used</c> becomes the SUM of recorded absences with date ≤
    /// it (NOT <c>balance.Used</c> — the declared divergence from the slice-1a scalar: a booking
    /// after the end date cannot be taken and must not consume). Null = the unchanged YEAR_END
    /// boundary valuation (byte-identical to the S68/S69 capture).</param>
    /// <param name="terminationDate">The employment end date stamped on the snapshot
    /// (TERMINATION crystallization AND the R4 leaver deferred-disposition rows); null on
    /// ordinary active-employee YEAR_END captures.</param>
    /// <param name="deferredDisposition">SPRINT-70 R4 — the no-partition marker on a leaver's
    /// other-ferieår fail-closed PENDING_REVIEW snapshot.</param>
    /// <param name="ct">Cancellation token.</param>
    private async Task<(VacationSettlementSnapshot Snapshot, string Json)> CaptureSnapshotAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        string employeeId, string entitlementType, int entitlementYear, User user,
        DateOnly? terminationCutoff, DateOnly? terminationDate, bool deferredDisposition,
        CancellationToken ct)
    {
        // BLOCKER 1 (Codex Step-5a) — the dated entitlement-config resolution MUST reproduce the
        // EXACT chain the S66 D9 `expiring` figure uses (BalanceEndpoints.ResolveDatedConfigAsync),
        // so the settlement's annual_quota + carryover_max match D9 BYTE-FOR-BYTE. The prior code
        // keyed liveConfig on user.AgreementCode (the user's CURRENT live code) and used a bare
        // `?? liveConfig` fallback — so a missing dated row could settle on the WRONG (today's)
        // quota/cap. Below is the verbatim D9 chain:
        //
        //   todayAgreementCode = GetByUserIdAt(today) ?? user.AgreementCode
        //   liveConfig         = GetCurrentOpen(type, todayAgreementCode, user.OkVersion)   ← keyed on TODAY's code
        //                        // D9: may be NULL → bootstrapped from a historical-agreement probe
        //                        //     (`altLive`); NEVER throws. Reproduced below (the resetMonth
        //                        //     bootstrap, steps (a)/(b)/(c)) so a configless TODAY agreement
        //                        //     still settles any CLOSED year D9 renders.
        //   closedConfig       = ResolveDatedConfig(type, closedFerieaarStart, closedOk, liveConfig):
        //       agreement = GetByUserIdAt(closedFerieaarStart) ?? user.AgreementCode
        //       dated     = GetByTypeAt(type, agreement, closedOk, closedFerieaarStart)   → if non-null, RETURN
        //       else if agreement == todayAgreementCode → liveConfig
        //       else → GetCurrentOpen(type, agreement, user.OkVersion) ?? liveConfig
        //
        // NOTE (Step-5a P1/P4): the §24 wage-mapping KEY captured into the snapshot below uses the SAME
        // dated agreement but WITHOUT the `?? user.AgreementCode` fallback — it fails closed on a null
        // dated read (a missing dated row must not key a replay-sensitive payout off today's live code).
        // The VALUATION config-resolution above is unaffected (it only runs when the dated read is
        // non-null, so the fallback was already unreachable on that path).
        //
        // S141 / TASK-14101 (B1) — `todayAgreementCode` is now a genuinely DATED read at today,
        // exactly as the D9 reader does it. What this is in plain terms: "which collective agreement
        // governs this employee TODAY". It is a FALLBACK-branch / liveConfig operand only — the dated
        // PRIMARY path (the legal core that fixes the closed year's quota/cap) is the anchored read
        // further down — but it must still answer the question it claims to answer.
        //
        // Why the old code changed. It called GetCurrentAsync — "the row with effective_to IS NULL",
        // i.e. the OPEN row — and justified that with two claims, BOTH of which are now dead:
        //   (1) "this service has no TimeProvider". It does, and it did when that comment was
        //       written: the field, the constructor parameter and the CopenhagenToday() helper are
        //       all in this class.
        //   (2) "the open row EQUALS GetByUserIdAt(today) for any non-future-dated live agreement".
        //       S141 exists precisely to make future-dated agreement rows possible (ADR-040
        //       Increment 4 lets HR schedule a change ahead). The moment one exists, the OPEN row is
        //       the row starting in the FUTURE, which covers no day today — so the open row and the
        //       row covering today stop being the same row, and the old read would have keyed the
        //       liveConfig probe off an agreement that has not taken effect yet.
        //
        // WHICH CLOCK: the Europe/Copenhagen business day, which is ALSO the D9 reader's day.
        //
        // This read is EXACT-PARITY plumbing for the S66 D9 year-overview reader, so it must use
        // whatever day that reader uses — that is the whole contract of this block. Until S142
        // both sides derived the UTC calendar day, and the comment that stood here argued the UTC
        // day was therefore correct. The argument was sound but the SHARED premise was wrong:
        // "today" for a business date is the DANISH calendar day, because every StatsTid user is
        // Danish and between Danish midnight and UTC midnight (one hour in CET, two in CEST) the
        // UTC calendar still reads YESTERDAY. S142 moved BOTH sides to
        // CopenhagenBusinessDate.Today, so parity is preserved and the shared off-by-one is gone.
        //
        // The old comment's own warning still applies, now in the other direction: if this line
        // and BalanceEndpoints.cs:762 (the year-overview reader's `today`) stop agreeing, the two
        // diverge for one to two hours every night — the window where Copenhagen has ticked over
        // but UTC has not — and the divergence stays invisible until a user_agreement_codes row
        // happens to start on exactly that date, at which point the settlement engine values a
        // closed year under a different agreement than the screen displays. MOVE BOTH OR NEITHER.
        // Pinned by YearOverviewSettlementClockParityTests (Regression, NOT Docker-gated — binds
        // both call sites and evaluates the day against literals at the DST-divergent instants).
        //
        // This is now the SAME clock as the leaver/no-partition decision below (:277, :1242),
        // which was already on CopenhagenToday() as a Danish EMPLOYMENT-law boundary. The two
        // reasons differ — legal boundary there, reader parity here — but after S142 they agree
        // on the answer, which is the point: one business calendar, one day.
        //
        // INSTANTS in this service (audit timestamps, outbox ordering, created_at) stay UTC and
        // must never be routed through CopenhagenToday().
        var today = CopenhagenToday();
        var todayAgreementCode = await _agreementCodeRepo.GetByUserIdAtAsync(employeeId, today, ct)
            ?? user.AgreementCode;

        // reset_month bootstrap (Codex cycle-2 BLOCKER fix) — discover ResetMonth so the boundary
        // can be computed BEFORE the dated read, WITHOUT throwing on a configless *today* agreement.
        //
        // The prior code keyed liveConfig on TODAY's code and THREW when it was null. But the S66 D9
        // reader (BalanceEndpoints.year-overview) NEVER throws: when today's agreement is configless
        // it bootstraps ResetMonth (and the ResolveDatedConfigAsync fallback terminal) from a probe
        // under the historical agreement (BalanceEndpoints ~line 755-792 `altLive`). A CLOSED VACATION
        // year that D9 renders via that bootstrap MUST be settleable — so the throw was wrong (it
        // refused a year D9 displays). reset_month is IMMUTABLE per (entitlement_type, ok_version)
        // natural key (ADR-021 Q1), so its VALUE is identical regardless of which agreement's config
        // supplies it; we may therefore read it from ANY resolvable config for the type, preferring
        // today's agreement (exact D9 parity when it IS configured).
        //
        // (a) today's-agreement live config — the D9 happy path (keyed on TODAY's code).
        var liveConfig = await _configRepo.GetCurrentOpenAsync(entitlementType, todayAgreementCode, user.OkVersion, ct);

        // (b) today configless → bootstrap from a YEAR-START anchor probe, replicating the S66 D9
        // reader EXACTLY (BalanceEndpoints ~lines 774-791, the `altLive` resolution). D9 probes a
        // candidate ferieår-START anchor SET — NOT a mid-ferieår date — skipping any anchor whose
        // agreement equals today's (which is already known configless), and takes the FIRST anchor
        // that yields a live config under its in-force agreement. That config seeds BOTH ResetMonth
        // discovery AND the ResolveDatedConfigAsync fallback terminal below.
        //
        // CYCLE-3 FIX (the defect): the prior single Dec-1 probe did NOT skip today's agreement, so a
        // mid-closed-ferieår switch to a CONFIGLESS agreement resolved the LATER (configless) code at
        // Dec-1 → no config → throw, even though D9 probes the YEAR-START (where the CONFIGURED prior
        // agreement was in force) and still renders that closed year. Mirroring D9's year-start anchor
        // set + `continue`-skip + first-hit precedence fixes the divergence: the service now resolves
        // (does not throw) for EVERY closed VACATION year D9 can render, and throws only where D9 would
        // render an empty row (no config under any agreement at any anchor).
        //
        // ANCHOR SET (D9 parity, expressed against the SETTLED entitlementYear): D9 works from a
        // CALENDAR view-year Y and probes {Jan-1 Y, Sep-1 Y−1, Sep-1 Y} — the three ferieår-starts that
        // can intersect calendar year Y under the two seeded reset geometries (1 and 9). This service is
        // handed the exact entitlementYear E; the ONLY ferieår-start that can BE E (and whose agreement
        // the dated PRIMARY read below uses) is Jan-1 E (reset-1 geometry) or Sep-1 E (reset-9 geometry)
        // — a SUBSET of D9's anchors for the year being settled (Jan-1 E is D9's first anchor when
        // viewing Y=E; Sep-1 E is D9's third when viewing Y=E and its second when viewing Y=E+1).
        // PRECEDENCE matches D9: calendar geometry (Jan-1) first, then the Sep geometry (Sep-1), first
        // hit wins (D9's documented best-effort tie-break). ResetMonth is IMMUTABLE per
        // (entitlement_type, ok_version) natural key (ADR-021 Q1), so its VALUE is identical whichever
        // agreement's config supplies it.
        //
        // S141 / TASK-14101 (A1, owner ruling OQ-2 (a)) — EACH PROBE IS MOVED TO max(anchor, hire),
        // INDIVIDUALLY, and NOT to the shared `anchorDate` computed further down. In plain terms: for
        // someone hired part-way through the holiday year, "1 September" is a date before they worked
        // here, so asking which agreement governed them then has no answer. We ask on their first day
        // instead. The reason the SHARED anchor cannot be used here is ordering, not principle: these
        // probes run BEFORE `resetMonth` is known and therefore before `closedFerieaarStart` exists —
        // they are INPUTS to discovering the period, not consumers of it.
        //
        // DECLARED DIVERGENCE from the "strict subset of D9's anchors" claim above, which this change
        // makes no longer literally true. A hire date is not one of D9's anchors, so for a mid-ferieår
        // hire this probe can now resolve a config under an agreement D9's reader would not have
        // probed (D9 would have read at the year start, missed, and fallen back to user.AgreementCode).
        // The divergence is deliberate and one-directional: it only ever makes MORE closed years
        // settleable, never fewer, and it never changes a settled QUANTITY — liveConfig is used here
        // solely for ResetMonth discovery (an immutable per-(type, ok_version) value) and as the
        // ResolveDatedConfigAsync fallback terminal, which the anchored PRIMARY dated read below now
        // reaches far less often precisely because it, too, asks at the hire.
        if (liveConfig is null)
        {
            var probeAnchors = new[]
            {
                new DateOnly(entitlementYear, 1, 1), // calendar (reset-1) ferieår start for E
                new DateOnly(entitlementYear, 9, 1)  // Sep (reset-9) ferieår start for E
            };
            foreach (var anchor in probeAnchors)
            {
                // OQ-2 (a), per-probe: ask on the employee's first accruing day at or after this
                // candidate year-start. For a pre-hire anchor both probes can collapse onto the same
                // hire date; the second is then a harmless repeat that resolves identically.
                var probeAnchor = AnchorAtOrAfterHire(anchor, user.EmploymentStartDate);
                // ResolveAgreementAtAsync parity: GetByUserIdAtAsync(probeAnchor) ?? user.AgreementCode.
                var anchorAgreement = await _agreementCodeRepo.GetByUserIdAtAsync(employeeId, probeAnchor, ct)
                    ?? user.AgreementCode;
                // D9's `continue`: skip today's code — already known configless (step (a) missed on it).
                if (string.Equals(anchorAgreement, todayAgreementCode, StringComparison.Ordinal))
                    continue;
                // ResolveFallbackLiveAsync parity: GetCurrentOpenAsync(type, anchorAgreement, user.OkVersion).
                var altLive = await _configRepo.GetCurrentOpenAsync(entitlementType, anchorAgreement, user.OkVersion, ct);
                if (altLive is not null)
                {
                    liveConfig = altLive; // ResetMonth discovery + ResolveDatedConfigAsync fallback terminal
                    break;                // first hit wins (D9 precedence)
                }
            }
        }

        // (c) No config resolvable for the type under ANY agreement at ANY probe anchor (today's, OR
        // the agreements in force at Jan-1/Sep-1 of entitlementYear — each moved forward to the hire
        // date when the employee was not yet employed on it, S141 OQ-2 (a)) — a genuinely unconfigured
        // type; a real error, throw. This is EXACTLY D9's terminal: it renders an empty row here
        // (liveConfig still null after the anchor probe). The service settles a real disposition, so it
        // fails loud rather than rendering empty — and the throw condition now covers a SUPERSET of
        // D9's empty-row condition (the hire-anchored probes can resolve where D9's year-start probes
        // would have missed), so the service still settles every closed year D9 renders non-empty.
        if (liveConfig is null)
        {
            throw new VacationYearInputMissingException(VacationYearInput.VacationRules,
                $"Vacation settlement: no entitlement config resolvable for {entitlementType} under " +
                $"today's agreement '{todayAgreementCode}' or the agreements in force at the Jan-1/Sep-1 " +
                $"{entitlementYear} probe anchors (each taken at the later of that date and the " +
                $"employment start date) for employee {employeeId}; the type appears unconfigured " +
                $"(ok_version {user.OkVersion}) — D9 would render an empty row here.");
        }
        var resetMonth = liveConfig.ResetMonth;

        // S80 / TASK-8001 (R10) — the closed accrual-window START for the settled entitlementYear now
        // comes from the shared EntitlementPeriodResolver (BEHAVIOR-IDENTICAL for VACATION: reset_month
        // 9 ⇒ Sep 1 E; reset_month 1 ⇒ Jan 1 E; SPECIAL_HOLIDAY ⇒ Jan 1 E when TASK-8002 settles it).
        //
        // The VALUATION boundary (boundaryDate) is DELIBERATELY the ferieår END date — 31 Aug for
        // VACATION reset_month 9; 31 Dec E for reset_month 1 — NOT the resolver's Boundary (the §21
        // 31-Dec DEADLINE used by IsBoundaryPassed for due-detection). These are two distinct concepts
        // for VACATION: this date is the AccrualMath.EarnedToDate asOf AND the STORED
        // SettlementBoundaryDate snapshot field (the S69 W1 anchor; the §24 wage-mapping asOf). Keeping
        // it the ferieår END preserves the snapshot byte-for-byte (the hard VACATION-unchanged
        // invariant). TASK-8002 supplies SPECIAL_HOLIDAY's own valuation boundary (30 Apr E+2) when it
        // wires the SPECIAL_HOLIDAY settle path — that is OUT of this task's scope.
        var closedFerieaarStart = EntitlementPeriodResolver
            .ResolveForYear(entitlementType, resetMonth, entitlementYear).AccrualStart;
        DateOnly boundaryDate = resetMonth == 1
            ? new DateOnly(entitlementYear, 12, 31)
            : closedFerieaarStart.AddYears(1).AddDays(-1);

        // S70 / TASK-7004 (SPRINT-70 R5) — the VALUATION boundary. YEAR_END values at the ferieår
        // end (unchanged); a TERMINATION values at the employment END DATE (§26 basis, part
        // months by the day): earned crystallizes asOf the end date, and the recorded-absence window is
        // capped at it. The ANCHOR date (agreement/position/quota/okVersion below) is the same in
        // BOTH cases — only the valuation cutoff moves. S141 correction: that shared anchor is no
        // longer the bare ferieår start; see `anchorDate` immediately below.
        var valuationBoundary = terminationCutoff ?? boundaryDate;

        // ══ S141 / TASK-14101 — THE SETTLEMENT ANCHOR (owner ruling OQ-2 (a), 2026-09-11) ══
        //
        // THE PROBLEM, plainly. To settle a holiday year the system has to record which collective
        // agreement, which agreement VERSION (OK24 / OK26) and which position governed the employee
        // — that four-part key is what payroll later maps a payout line onto. It used to ask those
        // questions about the FIRST DAY OF THE HOLIDAY YEAR. For someone hired in May, 1 September
        // of the previous year is a date before they were employed: no dated agreement row and no
        // dated profile row covers it, both reads return nothing, and the fail-closed capture THREW.
        // The consequence for a person using the product was that a mid-year hire's first holiday
        // year could never be settled at all — the compliance tile said "cannot compute" forever.
        //
        // THE RULING. Anchor every one of those reads at the LATER of the holiday-year start and the
        // employment start date, so the whole capture answers one coherent question: WHAT WAS TRUE
        // ON THIS PERSON'S FIRST ACCRUING DAY OF THIS YEAR.
        //
        // WHY THE OK VERSION MOVES TOO, which is the part that is easy to get wrong. It is tempting
        // to date the data at the hire but leave the version at the year start, because the version
        // feels like a property of the year. It is not: the version is one of the three keys of the
        // dated entitlement-config read below, `(agreement, okVersion, asOf)`. Anchoring the data at
        // the hire while leaving the version at the year start asks the database for a
        // (version, date) pair that NEVER COEXISTED — e.g. (OK24, May 2026) when OK24 ended in March
        // 2026. Today that still resolves, but only by luck: the seeded config rows are open-ended,
        // so nothing closes OK24. Give the configs a realistic history and the mismatched pair MISSES
        // and re-introduces exactly the throw this change exists to remove.
        //
        // WHAT DOES *NOT* MOVE, and must not:
        //   • `boundaryDate` / `valuationBoundary` above — the STORED SettlementBoundaryDate. That is
        //     a boundary of the YEAR (or of the employment, on a TERMINATION), not of this person's
        //     participation in it, and moving it would silently restate settled quantities.
        //   • `AccrualMath.EarnedToDate` below still receives `closedFerieaarStart` plus the hire
        //     date as separate arguments and maxes them internally, so the earned figure is
        //     unaffected by this change — deliberately, so the anchor moves the KEY without moving
        //     the QUANTITY. (Where the quantity does change it is because the config the version
        //     resolves to changed, which is the settled-quantity effect the ruling knowingly accepts.)
        //   • `user.OkVersion` at the liveConfig / probe / fallback sites — a THIRD, separate
        //     OK-version input that is the D9-parity fallback terminal, not an anchor.
        //
        // The recorded-absence window below also keeps the bare ferieår start: it is a range over
        // days that were BOOKED, and an employee has no bookings before they were hired, so clamping
        // it would change nothing while making the window mean something different from the year.
        var anchorDate = AnchorAtOrAfterHire(closedFerieaarStart, user.EmploymentStartDate);

        // ── FAIL-CLOSED: the anchor must land INSIDE the year being settled (Orchestrator ruling,
        // S141 wave 1, on the TASK-14101 report's finding 1) ──
        //
        // The case: the hire date falls after the END of the ferieår being settled, so max() lands
        // the anchor outside that year entirely. Every dated read then SUCCEEDS — against a period
        // the employee was not employed for — and `Earned` comes out 0 because AccrualMath finds no
        // accrual months. The output is a recorded, AUDITED settlement row for a year the person did
        // not work here, carrying a payout event of zero. That is not a harmless zero: junk data that
        // LOOKS deliberate is worse than a loud failure, and both domain correctness and auditability
        // are invariants that outrank the convenience of never throwing.
        //
        // Why this is NOT a departure from owner ruling OQ-2 (a). The ruling chose the anchor to fix
        // the employee who WAS employed for part of the year and whose year-start reads therefore
        // missed. It never contemplated a year the employee was not employed for at ALL. The prior
        // behaviour in that case was a throw, and the throw was correct; restoring it keeps the
        // ruling inside the case it was made about. Note this is a RESTORED throw, not a clamp — a
        // clamp would invent a settlement the ruling never authorised.
        //
        // `boundaryDate` (not `valuationBoundary`) is the right comparand: it is the ferieår END in
        // both reset geometries, whereas `valuationBoundary` is pulled EARLIER by a TERMINATION
        // cutoff and would then reject a legitimate leaver whose hire preceded their leave date.
        // Reachability, checked rather than assumed: neither poller branch can generate this tuple —
        // after the QUAL-168 fix the VACATION lower bound is the ferieår OF the hire, and the
        // SPECIAL_HOLIDAY lower bound is the hire's calendar year, which is its accrual year. This
        // guard therefore covers the direct-call shapes (supersession, reversal, test drives).
        //
        // S141 Step-5a — WHY THERE IS NO TEST FOR THE COMPARAND CHOICE, recorded as an argument
        // rather than left as an absence. TASK-14103 was asked for a pin that distinguishes this
        // comparand from `valuationBoundary` and reported it could not construct one honestly. It is
        // right, and the reason is worth keeping: firing the WRONG comparand would require
        // `anchorDate` — the later of the ferieår start and the hire — to fall AFTER the leave date,
        // i.e. an employee hired after they left. That is not a real person, so the wrong branch is
        // unreachable and no fixture can exercise it. This is a REACHABILITY ARGUMENT, NOT A TESTED
        // FACT. If the derivation of `valuationBoundary` or of the termination cutoff ever changes,
        // this argument is what needs re-checking — there is no red test waiting to catch it for you.
        if (anchorDate > boundaryDate)
        {
            throw new InvalidOperationException(
                $"Vacation settlement: employee {employeeId} was not employed during entitlement year " +
                $"{entitlementYear} — the ferieår runs {closedFerieaarStart:yyyy-MM-dd}..{boundaryDate:yyyy-MM-dd} " +
                $"and the employment start date is {user.EmploymentStartDate:yyyy-MM-dd}, which is after it " +
                $"ends. The settlement anchor (the later of the two, {anchorDate:yyyy-MM-dd}) would fall " +
                "outside the year being settled, so the captured agreement/OK-version/config/position key " +
                "would describe a period this settlement does not cover. Capture fails closed rather than " +
                "recording an audited zero-earned settlement for a year the employee did not work.");
        }

        var okVersion = OkVersionResolver.ResolveVersion(anchorDate);

        // The STRICTLY-DATED historical agreement in force at the ANCHOR date (S141: the later of the
        // closed ferieår start and the hire — see `anchorDate` above). This serves TWO distinct roles
        // with DIFFERENT null semantics:
        //
        //  (a) the snapshot's §24 wage-mapping KEY (ADR-033 D7) — must be the strict dated value, NEVER a
        //      live fallback. A WARNING (Step-5a P1/P4) — the prior code put `?? user.AgreementCode` into
        //      the snapshot, so a missing dated row silently keyed the §24 payout off the employee's
        //      CURRENT live code. The harm, stated correctly (S141 correction — the earlier wording here
        //      said "breaking replay determinism", and the refinement inherited that error from this
        //      comment): the snapshot is FROZEN either way, so a replay faithfully reproduces whatever
        //      key was captured. Determinism is not what breaks. What breaks is PAYROLL-KEY CORRECTNESS
        //      — a wrong-agreement lønart on a real payout line — and a deterministically wrong payout
        //      is worse than a flaky one, so the old wording overstated the mechanism while
        //      understating the harm. Fail CLOSED here (symmetric with the Position fail-closed throw
        //      below): a settlement that cannot pin the dated agreement must NOT stage a live/empty-keyed
        //      payout.
        //  (b) the D9-parity VALUATION's config-resolution agreement — which DELIBERATELY falls back to
        //      user.AgreementCode (the verbatim ResolveDatedConfigAsync chain). Computed below from the
        //      same strict value with the fallback re-applied, so the valuation path is byte-for-byte
        //      identical to today.
        var datedAgreementForSnapshot = await _agreementCodeRepo.GetByUserIdAtAsync(employeeId, anchorDate, ct)
            ?? throw new VacationYearInputMissingException(VacationYearInput.Agreement,
                $"Vacation settlement: no dated user_agreement_codes row covers {anchorDate:yyyy-MM-dd} " +
                $"(the settlement anchor — the later of the ferieår start and the employment start date) " +
                $"for employee {employeeId}; cannot capture the §24 wage-type-mapping " +
                "agreement_code (ADR-033 D7) — settlement capture fails closed rather than keying the payout " +
                "off the employee's current live agreement.");

        // ResolveDatedConfigAsync (verbatim D9): dated → today-code? liveConfig → fallback-live ?? liveConfig.
        // Byte-identical to the prior `GetByUserIdAtAsync(...) ?? user.AgreementCode`: the fail-closed throw
        // above means control only reaches here when the dated read was non-null, so the `?? user.AgreementCode`
        // fallback was already an unreachable branch — `agreementCode` takes the same value it took before.
        var agreementCode = datedAgreementForSnapshot;
        var dated = await _configRepo.GetByTypeAtAsync(
            entitlementType, agreementCode, okVersion, anchorDate, ct);
        EntitlementConfig datedConfig;
        if (dated is not null)
        {
            datedConfig = dated;
        }
        // BLOCKER B2 (Codex Step-5a, TASK-7004 fix-forward) — SPRINT-70 R5/R4 + ADR-033 D10: a
        // TERMINATION crystallization AND an R4 leaver-deferred capture resolve their quota at the
        // strictly-dated ferieår-start anchor, FAIL-CLOSED — the D9 live-fallback chain below must
        // never let the CURRENT live quota determine what a leaver crystallized (a later quota
        // amendment must not change a recorded leaver quantity). Same posture as the dated
        // agreement-code throw above. Operational consequence (the D10 posture): a leaver with
        // missing dated config history fails LOUDLY on every settlement poll (per-tuple isolation,
        // retried) until an operator repairs the dated history — never silently valued against
        // today's config. The ACTIVE-employee YEAR_END path below keeps the D9 fallback chain
        // BYTE-IDENTICAL (its established S68 behavior must not change).
        else if (terminationCutoff is not null || deferredDisposition)
        {
            throw new VacationYearInputMissingException(VacationYearInput.VacationRules,
                $"Vacation settlement: no dated entitlement_configs row covers {anchorDate:yyyy-MM-dd} " +
                $"(the settlement anchor — the later of the ferieår start and the employment start date) " +
                $"for {entitlementType} under agreement '{agreementCode}' (ok_version {okVersion}) " +
                $"for employee {employeeId}; cannot resolve the dated quota for a TERMINATION/leaver-deferred " +
                "settlement capture — settlement capture fails closed rather than valuing against the " +
                "employee's current live entitlement config.");
        }
        else if (string.Equals(agreementCode, todayAgreementCode, StringComparison.Ordinal))
        {
            datedConfig = liveConfig; // dated miss under today's agreement → the live (open) row
        }
        else
        {
            // dated miss under a DIFFERENT (historical) agreement → that agreement's live-open row,
            // else liveConfig (D9's ResolveFallbackLiveAsync terminal; keyed on user.OkVersion as D9).
            datedConfig = await _configRepo.GetCurrentOpenAsync(entitlementType, agreementCode, user.OkVersion, ct)
                ?? liveConfig;
        }

        // Closed-year balance — the EXACT D9 operands (ADR-032 D2: balance.Used IS the authoritative
        // recorded-feriedage sum written at booking; carryover_in entered the closed year; planned
        // is untaken-at-boundary). A missing balance row ⇒ zero-state (employee with no consumption).
        var closedBalance = await _balanceRepo.GetByEmployeeAndTypeAsync(conn, tx, employeeId, entitlementType, entitlementYear, ct);
        var closedUsed = closedBalance?.Used ?? 0m;
        var closedCarryoverIn = closedBalance?.CarryoverIn ?? 0m;
        var closedPlanned = closedBalance?.Planned ?? 0m;

        // earned-at-boundary (the D9 operand). Fraction-independent day-count per S63/ADR-031.
        //
        // BLOCKER B1 (Codex Step-5a, TASK-7004 fix-forward) — SPRINT-70 R5: a
        // TERMINATION capture (terminationCutoff != null) crystallizes Earned via
        // EarnedToDate(asOf=endDate) UNCONDITIONALLY — NEVER the accrual-model branch. An IMMEDIATE
        // config grants the full annual quota up-front for CONSUMPTION purposes, but the §26
        // crystallization basis is what was earned to the end date, part months by the day (QUAL-308):
        // someone whose last day is 30 September on an IMMEDIATE config must crystallize 2,08 days,
        // not 25. Nothing enforces MONTHLY for VACATION configs (the S68 B1 lesson: uniform by seed ≠
        // enforced), so the model branch is
        // kept ONLY for terminationCutoff == null — the active-employee YEAR_END close AND the R4
        // leaver-deferred capture, both valued at the ferieår END, where MONTHLY's twelve whole months and
        // IMMEDIATE's full quota coincide for a person employed the whole year (MONTHLY accrues per
        // AccrualMath from max(ferieårStart, employment_start_date); IMMEDIATE is the full quota
        // up-front).
        //
        // Both calls pass the leaving date (ADR-040 D9). Without it the month of leaving would count
        // to its end, and a year valued at its end would credit the months after the last day. In a
        // year valued at its end this holds for monthly earning only: under IMMEDIATE the full quota
        // is stored whatever the last day.
        var earnedAtBoundary = terminationCutoff is not null
            ? AccrualMath.EarnedToDate(entitlementType, datedConfig.AnnualQuota, closedFerieaarStart, user.EmploymentStartDate, valuationBoundary, user.EmploymentEndDate)
            : string.Equals(datedConfig.AccrualModel, MonthlyAccrualModel, StringComparison.Ordinal)
                ? AccrualMath.EarnedToDate(entitlementType, datedConfig.AnnualQuota, closedFerieaarStart, user.EmploymentStartDate, valuationBoundary, user.EmploymentEndDate)
                : datedConfig.AnnualQuota;

        // The recorded per-absence feriedage components (ADR-032 D2) within the closed ferieår, capped
        // at the valuation boundary — the auditable breakdown carried in the snapshot. For VACATION the
        // absence_type IS 'VACATION' (EntitlementMapping). The authoritative "used" scalar stays
        // closedBalance.Used (the D9 operand) for YEAR_END; a TERMINATION uses the recorded SUM ≤ the
        // end date instead (SPRINT-70 R5 — the declared divergence: a post-end-date booking cannot be
        // taken and must not consume).
        var recordedAbsences = await ReadRecordedFeriedageAsync(
            conn, tx, employeeId, entitlementType, closedFerieaarStart, valuationBoundary, ct);
        var usedForSnapshot = terminationCutoff is null
            ? closedUsed
            : recordedAbsences.Sum(a => a.Feriedage);

        // §21 written transfer-agreement days (ADR-033 D8; 0 when no agreement — the law's §24 default).
        var transferAgreement = await _transferRepo.GetByKeyAsync(conn, tx, employeeId, entitlementYear, entitlementType, ct);
        var transferAgreementDays = transferAgreement?.TransferDays ?? 0m;

        // §24 wage-type-mapping natural key (ADR-033 D7 / ADR-020 (time_type, ok_version, agreement_code,
        // position)) captured into the immutable snapshot so the S69 §24 Payroll emitter resolves the
        // lønart off THIS snapshot (replay-deterministic, no live lookup). The `position` component is
        // read from the dated employee_profiles row (ADR-023) AS-OF the S141 `anchorDate` — the SAME
        // instant as agreementCode and okVersion above, so the four key components are
        // snapshot-internally consistent. That internal consistency is the reason the OK version had to
        // move with the data (OQ-2 (a)): a key assembled from two different instants is not a key.
        //
        // FAIL-CLOSED (B3/B5): if no dated profile covers the anchor, THROW — capture must fail
        // loudly rather than silently fall back to live/empty profile data and stage a wrong-keyed payout.
        // (A resolved profile whose Position is itself null/empty IS fine — pass it through; the emitter
        // canonicalizes null→"" for the wage_type_mappings.position '' default.)
        var settlementProfile = await _profileResolver.GetByEmployeeIdAtAsync(employeeId, anchorDate, ct)
            ?? throw new VacationYearInputMissingException(VacationYearInput.Profile,
                $"Vacation settlement: no dated employee_profiles row covers {anchorDate:yyyy-MM-dd} " +
                $"(the settlement anchor — the later of the ferieår start and the employment start date) " +
                $"for employee {employeeId}; cannot capture the §24 wage-type-mapping " +
                "position (ADR-033 D7) — settlement capture fails closed rather than using live/empty data.");
        var settlementPosition = settlementProfile.Position;

        var snapshot = new VacationSettlementSnapshot
        {
            RecordedAbsences = recordedAbsences,
            Earned = earnedAtBoundary,
            // YEAR_END: the balance.Used scalar (the D9 operand — unchanged). TERMINATION: the
            // recorded-absence sum ≤ the end date (SPRINT-70 R5 declared divergence).
            Used = usedForSnapshot,
            Planned = closedPlanned,
            CarryoverIn = closedCarryoverIn,
            AnnualQuota = datedConfig.AnnualQuota,
            CarryoverMax = datedConfig.CarryoverMax,
            ResetMonth = resetMonth,
            OkVersion = okVersion,
            // §24 wage-type natural key (ADR-033 D7 / ADR-020) — all pinned at the S141 `anchorDate`.
            AgreementCode = datedAgreementForSnapshot, // STRICTLY-dated agreement at the anchor (fail-closed, no live fallback — Step-5a P1/P4)
            Position = settlementPosition,             // dated employee_profiles position (ADR-023)
            // The VALUATION boundary. YEAR_END: the FERIEÅR-END accrual boundary (Aug 31 for VACATION
            // reset_month 9; Dec 31 only when reset_month==1) — the inherited S68 valuation boundary,
            // reused as the §24 wage-mapping asOf, UNCHANGED.
            // FOLLOW-UP (S69 Step-7a W1): the LEGAL §24/§21 anchor is 31 Dec (Ferielov §21 stk.2; S65 research
            // docs/references/ferie-transfer-timing-research.md). Inert today (every §24 mapping is open-from-2020,
            // so Aug-31 vs 31-Dec asOf resolve identically); the owner must rule the asOf when the real §24 SLS
            // lønart lands and a dated supersession could fall between Aug 31 and 31 Dec.
            // TERMINATION (S70 R5): the employment END DATE — the crystallization boundary of THIS
            // settlement (no §24 staging ever reads a TERMINATION snapshot; the 3b §26 asOf is 3b scope).
            SettlementBoundaryDate = valuationBoundary,
            TransferAgreementDays = transferAgreementDays,
            IsFeriehindret = false, // slice 1 — §22 not modeled (ADR-033 D10)
            // S70 / TASK-7004 (SPRINT-70 R4/R5) — termination crystallization extensions. All
            // omitted from the serialized JSON when unset, so the ACTIVE-employee YEAR_END snapshot
            // stays byte-identical to its pre-S70 shape. CrystallizedDays is stamped AFTER capture
            // by SettleTerminationAsync (the pure CrystallizeTermination of THIS snapshot).
            TerminationDate = terminationDate,
            CrystallizationBasis = terminationCutoff is null ? null : CrystallizationBasisS26PartMonthByDay,
            DeferredDisposition = deferredDisposition,
        };

        var json = JsonSerializer.Serialize(snapshot, SnapshotJson);
        return (snapshot, json);
    }

    /// <summary>
    /// In-tx read of the recorded per-absence <c>feriedage</c> components (ADR-032 D2) for the
    /// settled entitlement type within the closed ferieår window. VACATION-only in slice 1 — the
    /// <c>absence_type</c> for VACATION entitlement is the literal <c>'VACATION'</c>
    /// (Backend.Api <c>EntitlementMapping</c>); rows with a NULL feriedage (un-backfilled legacy)
    /// are excluded from the components (the authoritative scalar is the balance's <c>used</c>).
    /// </summary>
    private static async Task<IReadOnlyList<RecordedAbsenceFeriedage>> ReadRecordedFeriedageAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        string employeeId, string entitlementType, DateOnly start, DateOnly end, CancellationToken ct)
    {
        var absenceType = SettledAbsenceType(entitlementType);

        // S145 / TASK-14507 (R20) — CURRENT rows only: a re-saved Skema cell is counted once. This
        // sum is money (SPECIAL_HOLIDAY `used`, a TERMINATION's usedForSnapshot), so a replaced row
        // must never reach it.
        await using var cmd = new NpgsqlCommand(
            """
            SELECT event_id, feriedage
            FROM absences_projection
            WHERE employee_id = @employeeId
              AND absence_type = @absenceType
              AND date >= @start AND date <= @end
              AND feriedage IS NOT NULL
              AND superseded_by_outbox_id IS NULL
            ORDER BY outbox_id ASC
            """, conn, tx);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        cmd.Parameters.AddWithValue("absenceType", absenceType);
        cmd.Parameters.AddWithValue("start", start);
        cmd.Parameters.AddWithValue("end", end);

        var list = new List<RecordedAbsenceFeriedage>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            list.Add(new RecordedAbsenceFeriedage(reader.GetGuid(0), reader.GetDecimal(1)));
        return list;
    }

    // ------------------------------------------------------------------
    // The legal partition (ADR-033 D5/D10). PURE function of the snapshot — the same operands as
    // the S66 D9 `expiring` figure (BalanceEndpoints): over_cap == that D9 figure exactly.
    // ------------------------------------------------------------------

    /// <summary>
    /// Partition the closed-year remainder into the §21/§24/§34 buckets. PURE function of the
    /// captured snapshot (ADR-033 D3 quantity-determinism; replay-stable). The arithmetic is done on
    /// exact decimals and each bucket is rounded to 2dp (the <c>NUMERIC(6,2)</c> storage precision)
    /// — <see cref="SettlementPartition.ForfeitDays"/> is computed identically to the S66 D9
    /// <c>expiring</c> figure (BalanceEndpoints): <c>round(max(0, raw − carryover_max), 2)</c>.
    /// </summary>
    /// <remarks>
    /// disposable = max(0, earnedAtBoundary + carryoverIn − used − planned) — this SUBTRACTS planned
    /// to byte-match the D9 <c>transferableRaw</c> (BalanceEndpoints). For a closed year planned is 0,
    /// so this coincides with the prompt's <c>disposable = max(0, earned + carryoverIn − used)</c>;
    /// keeping the planned term makes <c>over_cap</c> identical to D9's <c>expiring</c> regardless.
    /// </remarks>
    internal static SettlementPartition Partition(VacationSettlementSnapshot s)
    {
        var raw = s.Earned + s.CarryoverIn - s.Used - s.Planned;
        var disposable = Math.Max(0m, raw);

        var underCap = Math.Min(disposable, s.CarryoverMax);     // §21 + §24 tranche (≤ 5th-week ceiling)
        var overCap = Math.Max(0m, disposable - s.CarryoverMax); // §34 forfeiture-candidate (== D9 expiring)

        // WARNING 2 (Codex Step-5a) — clamp the agreement-days operand defensively. The DB CHECK
        // (transfer_days >= 0) now blocks STORING a negative agreement, but the partition stays robust
        // regardless of the snapshot source: transfer = max(0, min(agreementDays, underCap)) so a
        // stray negative can never produce a negative transfer/carryover nor inflate payout
        // (payoutDays = underCap − transferDays would otherwise EXCEED underCap on a negative transfer).
        var transferDays = Math.Max(0m, Math.Min(s.TransferAgreementDays, underCap)); // §21 (0 if no agreement)
        var payoutDays = underCap - transferDays;                                      // §24 (the law's default)
        var forfeitDays = overCap;                                                     // §34-candidate

        return new SettlementPartition(
            Disposable: Round2(disposable),
            UnderCap: Round2(underCap),
            OverCap: Round2(overCap),
            TransferDays: Round2(transferDays),
            PayoutDays: Round2(payoutDays),
            ForfeitDays: Round2(forfeitDays));
    }

    // WARNING 3 (Codex Step-5a) — the bucket rounding MUST match the S66 D9 reader, which rounds
    // with Math.Round(x, 2) (default MidpointRounding.ToEven; BalanceEndpoints ~line 902). Using
    // AwayFromZero here would diverge `over_cap` from D9 `expiring` on a .xx5 midpoint. ToEven so
    // ForfeitDays == D9 expiring byte-for-byte (priority 2 / ADR-033 D3 quantity-determinism).
    private static decimal Round2(decimal value) => Math.Round(value, 2, MidpointRounding.ToEven);

    // ------------------------------------------------------------------
    // S141 / TASK-14101 — THE SETTLEMENT ANCHOR (owner ruling OQ-2 (a), 2026-09-11).
    // ------------------------------------------------------------------

    /// <summary>
    /// The settlement anchor: the later of a period start and the employee's hire date — in plain
    /// terms, <b>this employee's first accruing day of that period</b>.
    ///
    /// <para>
    /// Every dated read that assembles a settlement's §24 / §15-stk.2 wage-mapping key (agreement
    /// code, OK version, entitlement config, position) is taken at this instant, so the four key
    /// components describe ONE coherent moment. Asking about the bare period start instead is what
    /// used to break a mid-period hire: it is a date before the employment existed, so the dated
    /// reads miss — the VACATION capture threw and the SPECIAL_HOLIDAY capture silently substituted
    /// today's live values.
    /// </para>
    ///
    /// <para>
    /// A null <paramref name="employmentStart"/> means "no hire date recorded" and is treated as
    /// full-period employment — the anchor is then the period start unchanged, which is the
    /// pre-S141 behaviour and the same convention <c>AccrualMath.EarnedToDate</c> uses. PURE; the
    /// clock is never read here.
    /// </para>
    /// </summary>
    /// <param name="periodStart">The period start being anchored (ferieår start, or the
    /// SPECIAL_HOLIDAY accrual start, or one of the D9 bootstrap probe anchors).</param>
    /// <param name="employmentStart">The HR-managed hire date; null ⇒ unchanged period start.</param>
    private static DateOnly AnchorAtOrAfterHire(DateOnly periodStart, DateOnly? employmentStart) =>
        employmentStart is { } hire && hire > periodStart ? hire : periodStart;

    // ------------------------------------------------------------------
    // S70 / TASK-7004 — Europe/Copenhagen business-date helper (SPRINT-70 R4 leak-proofing pin (b)).
    // The leaver/no-partition decision compares the in-lock re-read employment_end_date against the
    // COPENHAGEN business date (never raw UTC/CURRENT_DATE — the boundary-timezone rule the close
    // service documents). The trigger MAY read the clock; the settled QUANTITY stays a pure function
    // of the captured snapshot — ADR-033 D3. S132 TASK-132-3b (QUAL-005): the DST-correct zone
    // resolution + conversion now lives once in SharedKernel; this is a thin adapter to the injected
    // TimeProvider seam.
    //
    // S142 / census row 53 — this is now the service's ONLY clock→business-day derivation. Callers:
    //   :254 / :277  leaver/no-partition decision      — Danish EMPLOYMENT-law boundary
    //   :1242        supersession due-check            — same boundary
    //   :1489        D9 reader-parity `today` operand  — must equal BalanceEndpoints.cs:762
    // The last one joined in S142: it derived the UTC calendar day while the year-overview reader it
    // mirrors did the same, so the two agreed — on the wrong day, one to two hours every night.
    // Moving the reader to the Copenhagen day without moving this one would have turned a shared
    // off-by-one into a genuine disagreement between the settlement engine and the screen, which is
    // why the two sites are one change. INSTANTS (audit timestamps, outbox ordering, created_at)
    // stay UTC and must never come through here.
    // ------------------------------------------------------------------

    private DateOnly CopenhagenToday() => CopenhagenBusinessDate.Today(_timeProvider);

    // ------------------------------------------------------------------
    // Event-emit + audit_projection sync-in-tx (ADR-018 D3 + ADR-026 D13). The audit row is
    // dispatched FROM this BackgroundService-invoked site via the registry (NOT an endpoint).
    // ------------------------------------------------------------------

    // internal (S71 / TASK-7104): SettlementReversalService reuses this exact outbox +
    // audit_projection dispatch shape for the SettlementReversed emission (same assembly).
    // actorOrgId: the OPERATOR's org for operator-driven events (the request-endpoint /
    // lifecycle-writer convention); the close-service (system-actor) sites pass the employee
    // org for BOTH — the S68 recorded convention, a system actor has no org of its own.
    internal async Task EmitAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx,
        string streamId, IDomainEvent @event, string actorId, string? actorOrgId, string targetOrgId,
        CancellationToken ct)
    {
        // Enqueue first to capture the outbox_id (aligns audit_projection.outbox_id with the global
        // outbox sequence; ADR-026 D13 ordering), then write the projection row in the SAME tx.
        var outboxId = await _outbox.EnqueueAndReturnIdAsync(conn, tx, streamId, @event, ct);

        var auditCtx = new AuditProjectionContext(
            ActorId: actorId,
            ActorPrimaryOrgId: actorOrgId,
            CorrelationId: @event.CorrelationId,
            OccurredAt: new DateTimeOffset(DateTime.SpecifyKind(@event.OccurredAt, DateTimeKind.Utc)),
            ResolvedTargetOrgId: targetOrgId);

        // Registry dispatch (TASK-6803 mappers register separately via DI; we build against the
        // interface). If no mapper is registered for the event type, TryMap returns null — skip the
        // projection row (the event + outbox still commit; mirrors the backfill skip semantics). The
        // event_id UNIQUE + ON CONFLICT DO NOTHING in the repo keeps a re-run idempotent.
        var rowData = _auditRegistry.TryMap(@event, auditCtx);
        if (rowData is null)
        {
            _logger.LogWarning(
                "No audit-projection mapper registered for settlement event {EventType} ({EventId}); audit_projection row skipped.",
                @event.EventType, @event.EventId);
            return;
        }

        await _auditRepo.InsertAsync(conn, tx, @event.EventId, outboxId, @event.EventType, rowData, auditCtx, ct);
    }
}

/// <summary>
/// S68 / TASK-6804 — the §21/§24/§34 partition of a closed vacation year (the legal core; ADR-033
/// D5/D10). PURE result of <see cref="VacationSettlementService.Partition"/>. All day-counts are
/// rounded to the <c>NUMERIC(6,2)</c> storage precision. <see cref="ForfeitDays"/> equals the S66
/// D9 <c>expiring</c> figure (the over-cap §34-candidate bucket).
/// </summary>
public sealed record SettlementPartition(
    decimal Disposable,
    decimal UnderCap,
    decimal OverCap,
    decimal TransferDays,
    decimal PayoutDays,
    decimal ForfeitDays);

/// <summary>
/// S70 / TASK-7004 (SPRINT-70 R5; ADR-033 D9 slice 3a) — the TERMINATION crystallization result.
/// PURE result of <see cref="VacationSettlementService.CrystallizeTermination"/>:
/// <see cref="PreClamp"/> = <c>round2(Earned + CarryoverIn − Used)</c> of the captured snapshot;
/// <see cref="CrystallizedDays"/> = <c>max(0, PreClamp)</c> (snapshot-only — the row's bucket
/// columns are all zero on SETTLED); <see cref="SettlementState"/> per the PINNED rule (SETTLED
/// unless the pre-clamp is negative); <see cref="ForfeitFlagDays"/> = <c>|PreClamp|</c> iff
/// negative (the S68 forfeit-FLAG convention — parked PENDING_REVIEW until 3b's §7/waiver
/// channel), else 0. Day-counts only, NUMERIC(6,2) precision (money-free, ADR-033 D1).
/// </summary>
public sealed record TerminationCrystallization(
    decimal PreClamp,
    decimal CrystallizedDays,
    string SettlementState,
    decimal ForfeitFlagDays);

/// <summary>
/// S68 / TASK-6804 — the outcome of <see cref="VacationSettlementService.SettleAsync"/>. Either a
/// fresh settlement (with its persisted row + partition), an idempotent no-op (an active
/// settlement already existed — the in-lock re-check or the 23505 single-settle backstop), or the
/// S70 Step-7a benign <see cref="NotDue"/> no-op (the in-lock due re-evaluation failed — nothing
/// exists and nothing was written).
/// </summary>
public sealed record SettlementOutcome
{
    /// <summary><c>true</c> when this call produced a new settlement; <c>false</c> on the idempotent no-op.</summary>
    public required bool DidSettle { get; init; }

    /// <summary>The active settlement row (freshly inserted, the pre-existing one on a no-op, or
    /// the CONFLICTING row on an R7b refusal). Null ONLY on the <see cref="NotDue"/> outcome —
    /// no row exists for the tuple and none was written.</summary>
    public required VacationSettlementRow? Row { get; init; }

    /// <summary>The computed §21/§24/§34 partition — present only on a PARTITIONED YEAR_END
    /// settlement (<see cref="DidSettle"/> true). Null on the no-op, on a TERMINATION
    /// crystallization, and on an S70 R4 leaver deferred-disposition row (no partition is
    /// computed for leavers — SPRINT-70 R4).</summary>
    public SettlementPartition? Partition { get; init; }

    /// <summary>
    /// S70 / TASK-7004 (SPRINT-70 R7b) — <c>true</c> when a TERMINATION pass was REFUSED because
    /// the target ferieår already held an active settlement of another trigger (the loud
    /// <c>SettlementManualReviewFlagged</c> signal + audit were emitted; NO row was written;
    /// <see cref="Row"/> carries the untouched conflicting row). The close service treats this as
    /// handled (<see cref="DidSettle"/> is <c>false</c>).
    /// </summary>
    public bool RefusedConflict { get; init; }

    /// <summary>
    /// S70 Step-7a B1 — <c>true</c> when the in-lock due re-evaluation
    /// (<see cref="VacationSettlementService.IsTerminationDueUnderLock"/> on the TERMINATION fork,
    /// or the leaver-deferred go-live floor re-check) found the tuple NO LONGER due: a competing
    /// mutation (an admin end-date correction per R1, typically) won the lock race and the
    /// corrected state wins. NOTHING was written and NO event was emitted; <see cref="Row"/> is
    /// null. The next poll re-enumerates against fresh state.
    /// </summary>
    public bool NotDue { get; init; }

    public static SettlementOutcome Settled(VacationSettlementRow row, SettlementPartition? partition) =>
        new() { DidSettle = true, Row = row, Partition = partition };

    public static SettlementOutcome AlreadySettled(VacationSettlementRow existing) =>
        new() { DidSettle = false, Row = existing, Partition = null };

    public static SettlementOutcome Refused(VacationSettlementRow conflicting) =>
        new() { DidSettle = false, Row = conflicting, Partition = null, RefusedConflict = true };

    /// <summary>The S70 Step-7a B1 benign no-op — the tuple is no longer due under the lock
    /// (no row, no event, no throw; see <see cref="NotDue"/>).</summary>
    public static SettlementOutcome NotDueUnderLock() =>
        new() { DidSettle = false, Row = null, Partition = null, NotDue = true };
}

/// <summary>
/// S71 / TASK-7104 (SPRINT-71 R4) — raised by the SUPERSEDING settlement path when its §21
/// partition would write <c>carryover_in</c> into a year that itself holds an active
/// (non-REVERSED) settlement row: that year's recorded disposition is final, and a retroactive
/// carryover mutation would corrupt it. The reversal service catches this and performs the R4
/// FULL rollback (no reversal either — the original row stands; the operator is told why).
/// </summary>
public sealed class SupersedingCarryoverConflictException : Exception
{
    public string EmployeeId { get; }
    public string EntitlementType { get; }

    /// <summary>The year the §21 carryover would have been written INTO (reversed-year + 1).</summary>
    public int ConflictingYear { get; }

    public string ConflictingState { get; }
    public string ConflictingTrigger { get; }

    public SupersedingCarryoverConflictException(
        string employeeId, string entitlementType, int conflictingYear,
        string conflictingState, string conflictingTrigger)
        : base(
            $"Superseding settlement for (employee_id='{employeeId}', type='{entitlementType}') would " +
            $"write §21 carryover_in into year {conflictingYear}, which holds an active " +
            $"{conflictingTrigger}/{conflictingState} settlement row — fail closed (SPRINT-71 R4 " +
            "supersede-side guard); the whole reversal rolls back.")
    {
        EmployeeId = employeeId;
        EntitlementType = entitlementType;
        ConflictingYear = conflictingYear;
        ConflictingState = conflictingState;
        ConflictingTrigger = conflictingTrigger;
    }
}
