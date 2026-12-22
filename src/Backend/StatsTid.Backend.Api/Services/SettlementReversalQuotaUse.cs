using Npgsql;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Outbox;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Interfaces;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Backend.Api.Services;

/// <summary>
/// S150 O-1 (N-3, R3; plan DV-4) — the Backend side of <see cref="ISettlementReversalQuotaUse"/>: the
/// settlement reversal re-derives the reversed year's quota use with the shared derivation
/// (<see cref="ConsumptionCalculator.DeriveUseAsync"/> → <see cref="QuotaUseDeriver.DeriveDay"/>, ADR-032 D1),
/// writes <c>used</c> = the sum of the year's rows (the would-be figure) and pending = 0 (owner Q3 = A), in
/// every reversal mode, before any re-settlement values the year (YEAR_END reads the counted <c>used</c>,
/// TERMINATION sums the rows; <c>VacationSettlementService</c>).
///
/// <para><b>What it reads, and where</b> (Block C; R14, obligation 6). The year's rows and the days' time entries
/// on the caller's transaction; work time on the shared current-days read (its own connection: the reversal
/// writes no work time); each day's dated record through <see cref="IEmploymentProfileResolver"/> after the
/// caller's locks (the reversal writes no profile, organisation or agreement row; its end-date write is not a
/// derivation input); the configuration through the transactional entry on the caller's transaction. The seed
/// of a balance row this step creates comes from <see cref="QuotaUseDeriver.GroupAsync"/>, the dated writers'
/// seed chain.</para>
///
/// <para><b>Only the reversed (type, year) is applied.</b> A day's other absences are passed to the
/// derivation, because they take the day's room first, but only the reversed type's rows are rewritten:
/// the reversal repairs that year and no other.</para>
/// </summary>
public sealed class SettlementReversalQuotaUse : ISettlementReversalQuotaUse
{
    /// <summary>
    /// The <see cref="EntitlementBalanceRevalued.TriggerKind"/> of a reversal's re-derivation (S150 R-D2). It is
    /// not a worklist trigger kind: the reversal is HR's own repair of the settled year, so no worklist row
    /// follows it.
    /// </summary>
    public const string TriggerKind = "SETTLEMENT_REVERSAL";

    private readonly ConsumptionCalculator _consumptionCalculator;
    private readonly QuotaUseDeriver _quotaUseDeriver;
    private readonly IEmploymentProfileResolver _profileResolver;
    private readonly AbsenceProjectionRepository _absenceProjectionRepo;
    private readonly TimeEntryProjectionRepository _timeEntryProjectionRepo;
    private readonly WorkTimeProjectionRepository _workTimeProjectionRepo;
    private readonly EntitlementBalanceRepository _entitlementBalanceRepo;
    private readonly IOutboxEnqueue _outbox;
    private readonly IAuditProjectionMapper<EntitlementBalanceRevalued> _revaluedAuditMapper;
    private readonly AuditProjectionRepository _auditRepo;
    private readonly ILoggerFactory _loggerFactory;

    public SettlementReversalQuotaUse(
        ConsumptionCalculator consumptionCalculator,
        QuotaUseDeriver quotaUseDeriver,
        IEmploymentProfileResolver profileResolver,
        AbsenceProjectionRepository absenceProjectionRepo,
        TimeEntryProjectionRepository timeEntryProjectionRepo,
        WorkTimeProjectionRepository workTimeProjectionRepo,
        EntitlementBalanceRepository entitlementBalanceRepo,
        IOutboxEnqueue outbox,
        IAuditProjectionMapper<EntitlementBalanceRevalued> revaluedAuditMapper,
        AuditProjectionRepository auditRepo,
        ILoggerFactory loggerFactory)
    {
        _consumptionCalculator = consumptionCalculator;
        _quotaUseDeriver = quotaUseDeriver;
        _profileResolver = profileResolver;
        _absenceProjectionRepo = absenceProjectionRepo;
        _timeEntryProjectionRepo = timeEntryProjectionRepo;
        _workTimeProjectionRepo = workTimeProjectionRepo;
        _entitlementBalanceRepo = entitlementBalanceRepo;
        _outbox = outbox;
        _revaluedAuditMapper = revaluedAuditMapper;
        _auditRepo = auditRepo;
        _loggerFactory = loggerFactory;
    }

    /// <inheritdoc />
    public async Task RederiveAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        string employeeId,
        string entitlementType,
        int entitlementYear,
        int resetMonth,
        string employeeOrgId,
        string liveAgreementCode,
        Guid reversalEventId,
        string actorId,
        string actorRole,
        string? actorOrgId,
        Guid? correlationId,
        CancellationToken ct)
    {
        // The year's rows: the window and the absence codes of the balance's own sum
        // (EntitlementBalanceRepository.SetPendingUsedDeltaAsync), so `used` below lands on exactly that figure.
        var period = EntitlementPeriodResolver.ResolveForYear(entitlementType, resetMonth, entitlementYear);
        var (from, to) = EntitlementPeriodResolver.IsSpecialHoliday(entitlementType)
            ? (period.TakingStart, period.Boundary)
            : (period.AccrualStart, period.AccrualEnd);
        var absenceTypes = EntitlementMapping.AbsenceToEntitlementType
            .Where(m => string.Equals(m.Value, entitlementType, StringComparison.Ordinal))
            .Select(m => m.Key)
            .ToArray();

        var rows = await _absenceProjectionRepo.GetByEmployeeAndDateRangeAsync(conn, tx, employeeId, from, to, ct);
        var dates = rows.Where(r => absenceTypes.Contains(r.AbsenceType))
            .Select(r => r.Date).Distinct().OrderBy(d => d).ToList();

        // shortcut(QUAL-BF-012): this day loop mirrors QuotaUseDeriver.RederiveIntervalAsync's (the rows, the day's work, the dated record, DeriveUseAsync), restricted to one entitlement type; upgrade when QuotaUseDeriver may be edited beyond S150 R-5a-16's parameter, by one public day-derivation method both call
        var derived = new List<(AbsenceProjectionRow Row, decimal NewUse, EmploymentProfile Profile)>();
        if (dates.Count > 0)
        {
            var entries = await _timeEntryProjectionRepo.GetByEmployeeAndDateRangeAsync(
                conn, tx, employeeId, dates[0], dates[^1], ct);
            var workTime = await _workTimeProjectionRepo.GetByEmployeeAndDateRangeAsync(
                employeeId, dates[0], dates[^1], ct);
            foreach (var date in dates)
            {
                var profile = await _profileResolver.GetByEmployeeIdAtAsync(employeeId, date, ct);
                if (profile is null)
                    continue; // no profile covers the day: its rows keep their recorded days (REF:148).

                var dayRows = rows.Where(r => r.Date == date).ToList();
                var worked = Math.Max(
                    entries.Where(e => e.Date == date).Sum(e => e.Hours),
                    workTime.Where(w => w.Date == date)
                        .Sum(w => WorkClock.StoredDayHours(_loggerFactory, employeeId, date, w.Intervals)));
                var uses = await _consumptionCalculator.DeriveUseAsync(
                    conn, tx, profile, date, profile.OrgId ?? employeeOrgId, worked,
                    dayRows.Select(r => new QuotaUseRow(r.EventId, r.AbsenceType, r.Hours, r.Feriedage)).ToList(), ct);
                for (var i = 0; i < dayRows.Count; i++)
                {
                    if (uses[i] is { } use && absenceTypes.Contains(dayRows[i].AbsenceType))
                        derived.Add((dayRows[i], use, profile));
                }
            }
        }

        // Every row whose stored days differ from its derived days, a row stored without days included: `used`
        // is set to the stored sum below, so each row must store what it is counted at.
        var replacements = derived.Where(d => d.Row.Feriedage != d.NewUse)
            .Select(d => new AbsenceFeriedageReplacement(d.Row.EventId, d.NewUse))
            .ToList();

        var balance = await _entitlementBalanceRepo.GetByEmployeeAndTypeAsync(
            conn, tx, employeeId, entitlementType, entitlementYear, ct);
        if (balance is null && derived.Count == 0)
            return; // nothing booked and nothing counted: no row to create, nothing to apply.

        // The total_quota of a balance row this step creates (bookings with no balance row; S150 R-5a-30 found no
        // writer that leaves one): the dated writers' seed chain. An existing row never reads it.
        var seedQuota = balance is not null
            ? 0m
            : (await _quotaUseDeriver.GroupAsync(employeeId, derived, liveAgreementCode, ct))
                .SingleOrDefault(g => string.Equals(g.EntitlementType, entitlementType, StringComparison.Ordinal)
                    && g.EntitlementYear == entitlementYear)?.SeedQuota ?? 0m;

        // The rows' own days, then `used` := Σ rows and pending := 0 through the balance's two existing writers:
        // the pending method states Σ rows − used (creating a missing row at used 0), the ungated revaluation
        // moves `used` by exactly that, and the pending method then finds 0.
        await _entitlementBalanceRepo.ApplyFeriedageReplacementsAsync(conn, tx, replacements, ct);
        var (usedBefore, pendingBefore, rowsLessUsed) = await _entitlementBalanceRepo.SetPendingUsedDeltaAsync(
            conn, tx, employeeId, entitlementType, entitlementYear, seedQuota, resetMonth, absenceTypes, ct);
        if (rowsLessUsed != 0m)
        {
            await _entitlementBalanceRepo.ApplyRevaluationAsync(
                conn, tx, employeeId, entitlementType, entitlementYear, rowsLessUsed,
                Array.Empty<AbsenceFeriedageReplacement>(), seedQuota, resetMonth, absenceTypes, ct);
        }
        var (usedAfter, _, pendingAfter) = await _entitlementBalanceRepo.SetPendingUsedDeltaAsync(
            conn, tx, employeeId, entitlementType, entitlementYear, seedQuota, resetMonth, absenceTypes, ct);

        if (balance is not null && replacements.Count == 0 && usedAfter == usedBefore && pendingBefore == pendingAfter)
            return; // the rows, `used` and pending all stand: nothing to report.

        // One EntitlementBalanceRevalued on the consolidated employee-{id} stream (ADR-018 D6) and its ADR-026
        // audit row, in the caller's transaction (ADR-018 D3). UsedDelta is the counted total's real move; the
        // withheld use is the pending figure's change (released, so ≤ 0 after a settled year's bookings rose).
        var revalued = new EntitlementBalanceRevalued
        {
            EmployeeId = employeeId,
            EntitlementType = entitlementType,
            EntitlementYear = entitlementYear,
            Replacements = replacements,
            UsedDelta = usedAfter - usedBefore,
            TriggeringProfileEventId = reversalEventId,
            TriggerKind = TriggerKind,
            WithheldUsedDelta = pendingAfter - pendingBefore,
            PendingUsedDeltaAfter = pendingAfter,
            ActorId = actorId,
            ActorRole = actorRole,
            CorrelationId = correlationId,
        };
        var outboxId = await _outbox.EnqueueAndReturnIdAsync(conn, tx, $"employee-{employeeId}", revalued, ct);
        var auditCtx = new AuditProjectionContext(
            ActorId: actorId,
            ActorPrimaryOrgId: actorOrgId,
            CorrelationId: correlationId,
            OccurredAt: new DateTimeOffset(revalued.OccurredAt),
            ResolvedTargetOrgId: employeeOrgId);
        await _auditRepo.InsertAsync(
            conn, tx, revalued.EventId, outboxId, revalued.EventType,
            _revaluedAuditMapper.Map(revalued, auditCtx), auditCtx, ct);
    }
}
