using Npgsql;
using StatsTid.Auth;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Outbox;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Interfaces;
using StatsTid.SharedKernel.Models;

namespace StatsTid.Backend.Api.Services;

/// <summary>One absence row of a day as the quota-use derivation sees it.</summary>
/// <param name="EventId">The row's event id, the tie-break within a code (<see cref="DayAllocation"/>).</param>
/// <param name="AbsenceType">The stored absence code.</param>
/// <param name="Hours">The hours the row is stored at.</param>
/// <param name="RecordedUse">The row's recorded days (<c>absences_projection.feriedage</c>), kept when no dated
/// profile covers the day.</param>
public sealed record QuotaUseRow(Guid EventId, string AbsenceType, decimal Hours, decimal? RecordedUse);

/// <summary>
/// One absence row of one entitlement type that a save posts or clears, as the quota gate's judged change
/// sees it (<see cref="QuotaUseDeriver.JudgeChange"/>).
/// </summary>
/// <param name="PostedHours">The hours the save posts the row at; null for a clear.</param>
/// <param name="PostedDays">The days the posted row records (0 for a clear).</param>
/// <param name="ReplacedHours">The hours of the current row the save replaces or clears; null when the save
/// creates the row (no current row of its cell).</param>
/// <param name="ReplacedDays">That current row's stored days (0 when there is none, or when it stores none).</param>
public readonly record struct SavedQuotaRow(
    decimal? PostedHours, decimal PostedDays, decimal? ReplacedHours, decimal ReplacedDays);

/// <summary>
/// What the quota gate judges for one entitlement type and year of a save (S150 R-5a-8; N-1 (a)).
/// <see cref="Gated"/> is the change of the rows the save creates or raises; <see cref="Judged"/> is J, that
/// change plus what the save gives back. The gate fires only when both are above 0 (<see cref="Fires"/>) and
/// then refuses when the would-be use before the save + J exceeds the cap + carryover.
/// </summary>
public readonly record struct QuotaJudgement(decimal Gated, decimal Judged)
{
    /// <summary>True when the save creates or raises a booking (<see cref="Gated"/> above 0) and its judged
    /// change J is above 0: only then is the save judged against the cap.</summary>
    public bool Fires => Gated > 0m && Judged > 0m;
}

/// <summary>
/// The quota-use rows of one (entitlement type, entitlement year) a writer re-derived, keyed and seeded the way
/// every re-deriving writer keys a row (<see cref="QuotaUseDeriver.GroupAsync"/>).
/// </summary>
public sealed class QuotaUseGroup
{
    public required string EntitlementType { get; init; }
    public required int EntitlementYear { get; init; }

    /// <summary>The <c>reset_month</c> that keyed the year (the live config's at the group's first date).</summary>
    public required int SeedResetMonth { get; init; }

    /// <summary>The <c>total_quota</c> of a balance row a write creates: the config in force at the year's start,
    /// pro-rated by the group's first date's (in-hand) fraction where that config says so.</summary>
    public required decimal SeedQuota { get; init; }

    /// <summary>The absence codes the Backend's <see cref="EntitlementMapping"/> sends to the type.</summary>
    public required IReadOnlyCollection<string> SeedAbsenceTypes { get; init; }

    /// <summary>The rows and each one's new use.</summary>
    public List<(AbsenceProjectionRow Row, decimal NewUse)> Rows { get; } = new();

    /// <summary>Σ (new use − recorded use) over the rows.</summary>
    public decimal UsedDelta => Rows.Sum(r => r.NewUse - QuotaUseDeriver.RecordedOrLegacy(r.Row));

    /// <summary>The rows whose use moved, as replacements.</summary>
    public IReadOnlyList<AbsenceFeriedageReplacement> ChangedReplacements =>
        Rows.Where(r => r.NewUse != QuotaUseDeriver.RecordedOrLegacy(r.Row))
            .Select(r => new AbsenceFeriedageReplacement(r.Row.EventId, r.NewUse))
            .ToList();

    /// <summary>The first date of the group, its earliest row's.</summary>
    public DateOnly FirstDate => Rows.Min(r => r.Row.Date);
}

/// <summary>
/// S150 P-4 (r3.1 REF:147-159; QUAL-284) — a booking's quota use follows its day. In plain words: a vacation,
/// særlige feriedage, care or senior day counts against the year's quota by the hours the day allowed it,
/// divided by the day's planned hours, and that count is recomputed whenever anything that feeds the day
/// changes. Before, the count was fixed when the booking was saved (hours ÷ the day's hours), so a norm lowered
/// back in time, work typed or cleared on the day, or a second absence left it stale.
///
/// <para><b>The rule (REF:148)</b>, <see cref="DeriveDay"/>, over <see cref="DayAllocation"/> (the same
/// allocation the Rule Engine's flex credit and pay line use, so pay and quota cannot disagree):</para>
/// <list type="bullet">
///   <item><description>use = 0 when the row is allocated 0 and a dated profile covers the day (a weekend day or a
///   søgnehelligdag, a day its work fills, a whole paid customary day, a day another absence fills first);</description></item>
///   <item><description>1.0 for a full-day-only row (<see cref="AbsenceClassification.FullDayOnlyTypes"/>, care
///   and senior days, the owner's ruling D-A) allocated above 0;</description></item>
///   <item><description>else round(allocated ÷ planned, 4), the one rounding of
///   <see cref="ConsumptionCalculator.ToFeriedage"/>;</description></item>
///   <item><description>no covering profile: the row keeps its recorded days.</description></item>
/// </list>
/// Planned is the day's planned hours at 2 decimals (<see cref="ConsumptionCalculator.RoundBasisTwoDp"/>), and the
/// day's paid customary day given to everyone claims its hours first (RQ-f): the figures the Skema day bound reads, so
/// the bound and the divisor agree (REF:132 item 7). Worked is rounded
/// alike on both sides too: <see cref="DayAllocation"/> rounds it to 2 decimals half to even, and the day bound
/// judges <c>AllocationBalance.Round(worked)</c> (S150 R-5a-24). So the bound's room is the allocation's room, and
/// on a day the Skema save's guards accept every POSTED paid row is allocated its stored hours: an ordinary row
/// because the day's paid hours fit the room; a posted whole-day row because the full-day guard makes it the
/// day's planned hours (the dated flag or a D-A code; S150 R-5a-35). The save's quota check before the lock
/// therefore reads the days the lock records. A KEPT whole-day row may be allocated more or less than it is
/// stored at; its use is 1.0 when it is allocated above 0, otherwise 0, and kept rows are outside the judged
/// change J (<see cref="JudgeChange"/>).
///
/// <para><b>Who re-derives, and how they read (Block C; R14, R19, R24).</b> Every re-deriving transaction reads
/// the configuration through the transactional entry on its own <c>(conn, tx)</c>
/// (<see cref="ConsumptionCalculator.FullDayHoursForProfileAsync(NpgsqlConnection, NpgsqlTransaction, EmploymentProfile, DateOnly, string, CancellationToken)"/>),
/// the rows to re-derive and the day's entries on the same transaction (work time on the shared current-days read,
/// committed state after the locks), and its own change to the employee's record in hand. The Skema save derives its touched days itself (it knows the day as it will stand after the save);
/// a dated writer calls <see cref="RederiveIntervalAsync"/>. Both apply a (type, year) group through
/// <see cref="ApplyOpenYearAsync"/> or <see cref="ApplySettledYearAsync"/>.</para>
///
/// <para><b>A re-derived rise is ungated</b> (N-1 (a); ADR-032 D4): it is the delayed effect of a dated change,
/// not a booking, so it may leave the remaining days negative, which stays visible.</para>
///
/// <para><b>A settled holiday year</b> (owner Q3 = A, R2, R15): the rows still get their own days, but the
/// year's counted <c>used</c> and the settlement stay frozen; the difference is set as the balance's pending
/// figure and reported on HR's SETTLED_YEAR worklist row, which the settlement reversal applies.</para>
/// </summary>
public sealed class QuotaUseDeriver
{
    private readonly ConsumptionCalculator _consumptionCalculator;
    private readonly IEmploymentProfileResolver _profileResolver;
    private readonly AbsenceProjectionRepository _absenceProjectionRepo;
    private readonly TimeEntryProjectionRepository _timeEntryProjectionRepo;
    private readonly WorkTimeProjectionRepository _workTimeProjectionRepo;
    private readonly EntitlementBalanceRepository _entitlementBalanceRepo;
    private readonly EntitlementConfigRepository _entitlementConfigRepo;
    private readonly DatedEntitlementConfigResolverFactory _datedConfigResolverFactory;
    private readonly VacationSettlementRepository _settlementRepo;
    private readonly IOutboxEnqueue _outbox;
    private readonly IAuditProjectionMapper<EntitlementBalanceRevalued> _revaluedAuditMapper;
    private readonly AuditProjectionRepository _auditRepo;

    public QuotaUseDeriver(
        ConsumptionCalculator consumptionCalculator,
        IEmploymentProfileResolver profileResolver,
        AbsenceProjectionRepository absenceProjectionRepo,
        TimeEntryProjectionRepository timeEntryProjectionRepo,
        WorkTimeProjectionRepository workTimeProjectionRepo,
        EntitlementBalanceRepository entitlementBalanceRepo,
        EntitlementConfigRepository entitlementConfigRepo,
        DatedEntitlementConfigResolverFactory datedConfigResolverFactory,
        VacationSettlementRepository settlementRepo,
        IOutboxEnqueue outbox,
        IAuditProjectionMapper<EntitlementBalanceRevalued> revaluedAuditMapper,
        AuditProjectionRepository auditRepo)
    {
        _consumptionCalculator = consumptionCalculator;
        _profileResolver = profileResolver;
        _absenceProjectionRepo = absenceProjectionRepo;
        _timeEntryProjectionRepo = timeEntryProjectionRepo;
        _workTimeProjectionRepo = workTimeProjectionRepo;
        _entitlementBalanceRepo = entitlementBalanceRepo;
        _entitlementConfigRepo = entitlementConfigRepo;
        _datedConfigResolverFactory = datedConfigResolverFactory;
        _settlementRepo = settlementRepo;
        _outbox = outbox;
        _revaluedAuditMapper = revaluedAuditMapper;
        _auditRepo = auditRepo;
    }

    /// <summary>
    /// The rule (REF:148) for one day: each row's use, index for index with <paramref name="rows"/>; null for a
    /// row that draws on no quota (<see cref="AbsenceClassification.QuotaTypes"/>). Pure (ADR-002).
    /// </summary>
    /// <param name="fullDayHours">The day's planned hours (0 on a weekend day or a søgnehelligdag); null when no
    /// dated profile covers the day, which leaves every row at its recorded days. Rounded here to 2 decimals.</param>
    /// <param name="worked">The hours worked that day, unrounded (<see cref="DayAllocation"/> rounds them).</param>
    /// <param name="rows">Every absence row of the day, quota or not: the others take room first.</param>
    /// <param name="customHours">The day's customary-day claim (<see cref="DayCustom.Credit"/>), allocated before any
    /// row (RQ-f; ADR-043 D9), so a vacation under a whole paid day off uses nothing; 0 where no custom applies.
    /// Both production callers pass it (<see cref="ConsumptionCalculator.DeriveUseAsync"/>, the Skema save's touched
    /// days).</param>
    public static IReadOnlyList<decimal?> DeriveDay(
        decimal? fullDayHours, decimal worked, IReadOnlyList<QuotaUseRow> rows, decimal customHours = 0m)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var uses = new decimal?[rows.Count];
        if (fullDayHours is not { } basis)
        {
            // No dated profile covers the day: left as recorded (the profile route's rule since S138, REF:148).
            for (var i = 0; i < rows.Count; i++)
                uses[i] = AbsenceClassification.QuotaTypes.Contains(rows[i].AbsenceType) ? rows[i].RecordedUse : null;
            return uses;
        }

        var planned = ConsumptionCalculator.RoundBasisTwoDp(basis)!.Value;
        var allocated = AllocateDay(planned, worked, customHours, rows).Allocated;

        for (var i = 0; i < rows.Count; i++)
        {
            if (!AbsenceClassification.QuotaTypes.Contains(rows[i].AbsenceType))
                continue;
            uses[i] = allocated[i] <= 0m
                ? 0m
                : AbsenceClassification.FullDayOnlyTypes.Contains(rows[i].AbsenceType)
                    ? 1.0m
                    : ConsumptionCalculator.ToFeriedage(allocated[i], planned)!.Value; // allocated > 0 ⇒ planned > 0
        }

        return uses;
    }

    /// <summary>
    /// <see cref="DayAllocation.Allocate"/> over one day's rows handed over in event-id order: each row's allocated
    /// hours, index for index with <paramref name="rows"/>, and the custom's credited hours. Within one code the order
    /// is stored hours descending (DayAllocation's own), then the event id, so the outcome does not depend on the
    /// caller's order. The one allocation call of the quota derivation (<see cref="DeriveDay"/>) and the Skema month
    /// read's served per-row credited hours, so the recorded use and the screen read the same split (DV-9). Pure.
    /// </summary>
    /// <param name="planned">The day's planned hours, 2 decimals.</param>
    /// <param name="worked">The hours worked that day, unrounded.</param>
    /// <param name="customHours">The day's customary-day claim; 0 where none applies.</param>
    /// <param name="rows">Every absence row of the day.</param>
    public static DayAllocationResult AllocateDay(
        decimal planned, decimal worked, decimal customHours, IReadOnlyList<QuotaUseRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var order = Enumerable.Range(0, rows.Count).OrderBy(i => rows[i].EventId).ToArray();
        var allocation = DayAllocation.Allocate(
            planned, worked, customHours,
            order.Select(i => new DayAllocationRow(rows[i].AbsenceType, rows[i].Hours)).ToList());

        var allocated = new decimal[rows.Count];
        for (var k = 0; k < order.Length; k++)
            allocated[order[k]] = allocation.Allocated[k];
        return new DayAllocationResult(allocated, allocation.CustomCredited);
    }

    /// <summary>
    /// S150 R-5a-8 (N-1 (a): the gate "applies to a row whose hours the save creates or raises"; S145 R23 and
    /// R4: give-backs count) — the change the quota gate judges for one entitlement type and year of a save,
    /// from every row of that type the save posts or clears. Pure; the ONE computation of the advisory
    /// pre-check and the in-lock gate, so the two judge the same change.
    /// <list type="bullet">
    ///   <item><description>A row the save CREATES (no current row) or RAISES (more hours than the current
    ///   row): its new days less the replaced row's stored days count in <see cref="QuotaJudgement.Gated"/>
    ///   and in J.</description></item>
    ///   <item><description>A give-back counts in J: a cleared row (minus its stored days), and a row posted
    ///   at LOWER hours whose change is negative.</description></item>
    ///   <item><description>Excluded, either sign: a row re-posted at the SAME hours; and a positive change
    ///   on a lowered row. A row the save does not post (the touched days' re-derivation) is never passed
    ///   in: its change is the delayed effect of the day's other edits, applied ungated.</description></item>
    /// </list>
    /// So the same edit is judged alike whether or not the client re-sends an unchanged cell. Given up: a
    /// side-effect fall on an unchanged row does not make room for a booking in the same save; a second save
    /// does.
    /// </summary>
    public static QuotaJudgement JudgeChange(IEnumerable<SavedQuotaRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var gated = 0m;
        var judged = 0m;
        foreach (var row in rows)
        {
            if (row.PostedHours is not { } postedHours)
            {
                // A clear gives the current row's stored days back (a clear of nothing gives nothing).
                if (row.ReplacedHours is not null)
                    judged -= row.ReplacedDays;
                continue;
            }

            var change = row.PostedDays - row.ReplacedDays;
            if (row.ReplacedHours is not { } replacedHours || postedHours > replacedHours)
            {
                gated += change; // created or raised: a booking.
                judged += change;
            }
            else if (postedHours < replacedHours && change < 0m)
            {
                judged += change; // lowered: a give-back.
            }
            // Re-posted at the same hours, or lowered with days that rose: not judged.
        }

        return new QuotaJudgement(gated, judged);
    }

    /// <summary>
    /// A row's recorded days, the old side of a re-derivation's delta: its <c>feriedage</c>, or for a row
    /// recorded before ADR-032 D2 (null) the convention then in force, hours ÷ 7.4 at 4 decimals.
    /// </summary>
    public static decimal RecordedOrLegacy(AbsenceProjectionRow row) =>
        row.Feriedage ?? Math.Round(row.Hours / EntitlementMapping.StandardDayHours, 4, MidpointRounding.AwayFromZero);

    /// <summary>
    /// One work-time day's hours, the Skema convention (ADR-043 D10): positive-duration intervals only, their
    /// seconds summed and converted to hours at 2 decimals. The one implementation behind the Skema save's worked
    /// figure and the re-derivation of a stored day.
    /// </summary>
    public static decimal WorkTimeDayHours(IEnumerable<(string Start, string End)> intervals)
    {
        var seconds = 0;
        foreach (var (start, end) in intervals)
        {
            if (TryParseTimeToSeconds(start, out var startSec)
                && TryParseTimeToSeconds(end, out var endSec)
                && endSec > startSec)
                seconds += endSec - startSec;
        }
        return Math.Round(seconds / 3600m, 2);
    }

    /// <summary>
    /// Parses an "HH:MM" / "HH:MM:SS" wall-clock string to seconds since midnight, as the frontend's
    /// calcIntervalHours does (split on ':', seconds optional). False for a malformed or out-of-range value,
    /// so such an interval is skipped (the frontend ignores intervals it cannot measure).
    /// </summary>
    public static bool TryParseTimeToSeconds(string? value, out int seconds)
    {
        seconds = 0;
        if (string.IsNullOrWhiteSpace(value)) return false;
        var parts = value.Split(':');
        if (parts.Length < 2) return false;
        if (!int.TryParse(parts[0], out var h) || !int.TryParse(parts[1], out var m)) return false;
        var s = 0;
        if (parts.Length >= 3 && !int.TryParse(parts[2], out s)) return false;
        if (h < 0 || h > 23 || m < 0 || m > 59 || s < 0 || s > 59) return false;
        seconds = h * 3600 + m * 60 + s;
        return true;
    }

    /// <summary>
    /// A dated writer's re-derivation (r3.1 REF:151): the profile PUT, the user edit, the agreement-code PUT, the
    /// agreement-config publish, the local profile, the four position-override writes and the four customary-day
    /// writes. Every quota row of the employee dated in <c>[from, toExclusive)</c> (null = open) on a day
    /// <paramref name="dayFilter"/> admits is re-derived
    /// under the writer's own change, and each (type, year) group whose use moved is applied in the caller's
    /// transaction, with one <see cref="EntitlementBalanceRevalued"/> and its ADR-026 audit row per group.
    ///
    /// <para><b>What it reads, and where</b> (Block C; R14, obligation 6). The rows to re-derive and the day's time
    /// entries: on <paramref name="conn"/>/<paramref name="tx"/>; the day's work time on the shared current-days
    /// read (its own connection, committed state after the caller's locks; no re-deriving writer writes work
    /// time), as the Skema save's worked figure reads it. The employee's dated record of
    /// each day: through <see cref="IEmploymentProfileResolver"/>, which sees the committed state after the
    /// caller's locks, with the writer's own change substituted by <paramref name="inHand"/>, given the record and
    /// its day (the profile PUT's new fraction and position; a user edit's organisation and agreement code, each
    /// on the days its own written rows cover; an agreement-code writer's code; a configuration writer passes
    /// none, since it writes no part of the record), so every later
    /// read in this call uses the substituted record. The configuration: through
    /// the transactional entry, never a pooled read or the request's cache. <paramref name="fallbackOrgId"/> is
    /// the organisation a record without one keys on (the new one, for a user edit that changes it).</para>
    ///
    /// <para><b>A day no committed profile covers is left as recorded</b> — S138's ruled deferral, kept: for a
    /// GAP-FILL (the profile router's cases E and G) no pre-write row covers those dates, so their bookings keep
    /// their recorded days instead of being re-derived under the corrected values. Exposure is small (a gap exists
    /// only after a delete-then-recreate) and the recorded values are stale, not wrong; the fix is to build the
    /// in-hand record from the PRECEDING row's unchanged dimensions, registered as owed work because it changes
    /// what a correction writes. This skip raises no worklist row, so the worklist must not be read as covering
    /// it.</para>
    ///
    /// <para><b>An open year</b> (<see cref="ApplyOpenYearAsync"/>): the rows' days and <c>used</c> move by the
    /// delta, ungated. <b>A settled year</b> (<see cref="ApplySettledYearAsync"/>): the rows get their own days,
    /// <c>used</c> is withheld and pending is set; the group is returned so the caller reports it on HR's worklist
    /// (<see cref="HrBackdateWorklistRepository.WriteForSkippedSettledYearsAsync"/>). A group whose rows did not
    /// move was withheld from no one and is neither applied nor returned.</para>
    /// </summary>
    /// <param name="agreementInHand">The agreement code the writer's own change gives a day, or null where its change
    /// does not cover the day: for a writer of the employee's agreement code, whose row the seed's year-start read
    /// would otherwise read committed (<see cref="GroupAsync"/>; S150 R-5a-16).</param>
    /// <param name="dayFilter">The days of the stretch to re-derive, or null for every day. A customary-day write passes the
    /// custom's days whose resolved custom it changes for the employee (S150 W2d-6, W2d-15): the filter is asked only of the
    /// days that hold a quota row, so an open recurring reach costs this call's one row read, never a loop over its days.</param>
    /// <returns>The settled (type, year) groups whose counted use was withheld; empty when none.</returns>
    public async Task<IReadOnlyList<(string EntitlementType, int EntitlementYear)>> RederiveIntervalAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        string employeeId,
        DateOnly from,
        DateOnly? toExclusive,
        Func<EmploymentProfile, DateOnly, EmploymentProfile>? inHand,
        string fallbackOrgId,
        string liveAgreementCode,
        string triggerKind,
        Guid triggeringEventId,
        ActorContext actor,
        AuditProjectionContext auditCtx,
        CancellationToken ct,
        Func<DateOnly, string?>? agreementInHand = null,
        Func<DateOnly, bool>? dayFilter = null)
    {
        // The interval is end-EXCLUSIVE (ADR-018 D8); the row read is inclusive on both ends.
        var lastDay = toExclusive is { } upper ? upper.AddDays(-1) : DateOnly.MaxValue;
        if (lastDay < from)
            return Array.Empty<(string, int)>();

        var rows = await _absenceProjectionRepo.GetByEmployeeAndDateRangeAsync(conn, tx, employeeId, from, lastDay, ct);
        var quotaDates = rows.Where(r => AbsenceClassification.QuotaTypes.Contains(r.AbsenceType))
            .Select(r => r.Date).Distinct()
            .Where(d => dayFilter is null || dayFilter(d))
            .OrderBy(d => d).ToList();
        if (quotaDates.Count == 0)
            return Array.Empty<(string, int)>();

        // The day's work, as the Skema save's worked figure reads it: entries on this transaction; work time on
        // the read every work-time reader uses (current days, its own connection), which after the caller's
        // locks sees the committed state, and no re-deriving writer writes work time (obligation 6).
        var entries = await _timeEntryProjectionRepo.GetByEmployeeAndDateRangeAsync(
            conn, tx, employeeId, quotaDates[0], quotaDates[^1], ct);
        var workTime = await _workTimeProjectionRepo.GetByEmployeeAndDateRangeAsync(
            employeeId, quotaDates[0], quotaDates[^1], ct);

        var derived = new List<(AbsenceProjectionRow Row, decimal NewUse, EmploymentProfile Profile)>();
        foreach (var date in quotaDates)
        {
            var datedProfile = await _profileResolver.GetByEmployeeIdAtAsync(employeeId, date, ct);
            if (datedProfile is null)
                continue; // no committed profile covers the day: left as recorded (the deferral above).
            var profile = inHand is null ? datedProfile : inHand(datedProfile, date);

            var dayRows = rows.Where(r => r.Date == date).ToList();
            var worked = Math.Max(
                entries.Where(e => e.Date == date).Sum(e => e.Hours),
                workTime.Where(w => w.Date == date).Sum(w => WorkTimeDayHours(w.Intervals.Select(i => (i.Start, i.End)))));
            var uses = await _consumptionCalculator.DeriveUseAsync(
                conn, tx, profile, date, profile.OrgId ?? fallbackOrgId, worked,
                dayRows.Select(r => new QuotaUseRow(r.EventId, r.AbsenceType, r.Hours, r.Feriedage)).ToList(), ct);
            for (var i = 0; i < dayRows.Count; i++)
            {
                if (uses[i] is { } use)
                    derived.Add((dayRows[i], use, profile));
            }
        }

        var settledGroups = new List<(string EntitlementType, int EntitlementYear)>();
        foreach (var group in await GroupAsync(employeeId, derived, liveAgreementCode, ct, agreementInHand))
        {
            if (group.ChangedReplacements.Count == 0)
                continue; // every row's use is unchanged (e.g. full-time to full-time): nothing to apply.

            if (await IsSettledAsync(conn, tx, employeeId, group.EntitlementType, group.EntitlementYear, ct))
            {
                await ApplySettledYearAsync(
                    conn, tx, employeeId, group.EntitlementType, group.EntitlementYear, group.ChangedReplacements,
                    group.SeedQuota, group.SeedResetMonth, group.SeedAbsenceTypes,
                    triggerKind, triggeringEventId, actor, auditCtx, ct);
                settledGroups.Add((group.EntitlementType, group.EntitlementYear));
            }
            else
            {
                await ApplyOpenYearAsync(conn, tx, employeeId, group, triggerKind, triggeringEventId, actor, auditCtx, ct);
            }
        }

        return settledGroups;
    }

    /// <summary>
    /// Groups re-derived rows by (entitlement type, entitlement year), with each group's seed inputs. The year is
    /// keyed by the live (open) entitlement config's <c>reset_month</c> for the row's type, agreement and OK
    /// version through <see cref="EntitlementPeriodResolver"/> (the Skema and Balance paths' keying: VACATION's
    /// ferieår, SPECIAL_HOLIDAY's taking window); a row whose type has no live config cannot be keyed and is
    /// dropped. The seed (QUAL-196, owner Q1 and Q4; cycle-3 ruling R2): the config in force at the start of the
    /// group's own year, read through the Skema save's chain (<see cref="DatedEntitlementConfigResolverFactory"/>
    /// at the year start, under the year-start OK version and the agreement dated there, with the group's
    /// first-date live row as the chain's live operand), pro-rated by the first date's record's fraction where
    /// that config says so. <paramref name="liveAgreementCode"/> is the chain's live agreement fallback (the
    /// user's current code). Entitlement configs are read on pooled connections: no re-deriving writer writes
    /// them. The agreement at the year start is read the same way, except where <paramref name="agreementInHand"/>
    /// names it: a writer of the employee's agreement code hands over its own uncommitted row there (S150
    /// R-5a-16, R14), and the chain then continues from that code exactly as
    /// <see cref="DatedEntitlementConfigResolver.ResolveDatedConfigAsync"/> continues from its own read.
    /// </summary>
    public async Task<IReadOnlyList<QuotaUseGroup>> GroupAsync(
        string employeeId,
        IEnumerable<(AbsenceProjectionRow Row, decimal NewUse, EmploymentProfile Profile)> rows,
        string liveAgreementCode,
        CancellationToken ct,
        Func<DateOnly, string?>? agreementInHand = null)
    {
        var liveConfigCache = new Dictionary<string, EntitlementConfig?>(StringComparer.Ordinal);
        var keyed = new Dictionary<(string Type, int Year), List<(AbsenceProjectionRow Row, decimal NewUse, EmploymentProfile Profile, EntitlementConfig LiveConfig)>>();
        foreach (var (row, newUse, profile) in rows)
        {
            if (EntitlementMapping.GetEntitlementType(row.AbsenceType) is not { } entitlementType)
                continue;

            var cacheKey = $"{entitlementType}|{profile.AgreementCode}|{profile.OkVersion}";
            if (!liveConfigCache.TryGetValue(cacheKey, out var liveConfig))
            {
                liveConfig = await _entitlementConfigRepo.GetCurrentOpenAsync(
                    entitlementType, profile.AgreementCode, profile.OkVersion, ct);
                liveConfigCache[cacheKey] = liveConfig;
            }
            if (liveConfig is null)
                continue; // no config for this type, agreement and OK version: the year cannot be keyed.

            var year = EntitlementPeriodResolver.Resolve(entitlementType, liveConfig.ResetMonth, row.Date).EntitlementYear;
            if (!keyed.TryGetValue((entitlementType, year), out var list))
                keyed[(entitlementType, year)] = list = new();
            list.Add((row, newUse, profile, liveConfig));
        }

        var groups = new List<QuotaUseGroup>(keyed.Count);
        foreach (var ((entitlementType, year), list) in keyed)
        {
            var anchor = list.MinBy(r => r.Row.Date);
            var seedResetMonth = anchor.LiveConfig.ResetMonth;
            var yearStart = EntitlementPeriodResolver.ResolveForYear(entitlementType, seedResetMonth, year).AccrualStart;
            var yearStartOkVersion = OkVersionResolver.ResolveVersion(yearStart);
            var datedConfigResolver = _datedConfigResolverFactory
                .Create(employeeId, anchor.Profile.OkVersion, liveAgreementCode, anchor.Profile.AgreementCode);
            var yearStartConfig = agreementInHand?.Invoke(yearStart) is { } heldAgreement
                ? await _entitlementConfigRepo.GetByTypeAtAsync(entitlementType, heldAgreement, yearStartOkVersion, yearStart, ct)
                    ?? (string.Equals(heldAgreement, anchor.Profile.AgreementCode, StringComparison.Ordinal)
                        ? anchor.LiveConfig
                        : await datedConfigResolver.ResolveFallbackLiveAsync(entitlementType, heldAgreement, ct)
                            ?? anchor.LiveConfig)
                : await datedConfigResolver.ResolveDatedConfigAsync(
                    entitlementType, yearStart, yearStartOkVersion, anchor.LiveConfig, ct);

            var group = new QuotaUseGroup
            {
                EntitlementType = entitlementType,
                EntitlementYear = year,
                SeedResetMonth = seedResetMonth,
                SeedQuota = yearStartConfig.ProRateByPartTime
                    ? yearStartConfig.AnnualQuota * anchor.Profile.PartTimeFraction
                    : yearStartConfig.AnnualQuota,
                SeedAbsenceTypes = EntitlementMapping.AbsenceToEntitlementType
                    .Where(m => string.Equals(m.Value, entitlementType, StringComparison.Ordinal))
                    .Select(m => m.Key)
                    .ToArray(),
            };
            group.Rows.AddRange(list.Select(r => (r.Row, r.NewUse)));
            groups.Add(group);
        }

        return groups;
    }

    /// <summary>
    /// Whether the (type, year) has an ACTIVE settlement (PENDING_REVIEW counts; REVERSED does not), read on the
    /// caller's transaction after its employee lock.
    /// </summary>
    public async Task<bool> IsSettledAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string employeeId, string entitlementType, int entitlementYear,
        CancellationToken ct) =>
        await _settlementRepo.GetActiveAsync(conn, tx, employeeId, entitlementType, entitlementYear, ct) is not null;

    /// <summary>
    /// An OPEN year's group (ADR-032 D4): the rows' recorded days and the year's <c>used</c> move by the group's
    /// delta through the ungated <see cref="EntitlementBalanceRepository.ApplyRevaluationAsync"/> (it may push
    /// <c>used</c> past the cap: N-1 (a)), then one <see cref="EntitlementBalanceRevalued"/> with the replacement
    /// set (every row of the group) and its audit row, all in the caller's transaction (ADR-018 D3).
    /// </summary>
    public async Task<EntitlementBalanceRevalued> ApplyOpenYearAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        string employeeId,
        QuotaUseGroup group,
        string triggerKind,
        Guid triggeringEventId,
        ActorContext actor,
        AuditProjectionContext auditCtx,
        CancellationToken ct)
    {
        var replacements = group.Rows.Select(r => new AbsenceFeriedageReplacement(r.Row.EventId, r.NewUse)).ToList();
        var usedDelta = group.UsedDelta;
        await _entitlementBalanceRepo.ApplyRevaluationAsync(
            conn, tx, employeeId, group.EntitlementType, group.EntitlementYear, usedDelta, replacements,
            seedQuota: group.SeedQuota, seedResetMonth: group.SeedResetMonth, seedAbsenceTypes: group.SeedAbsenceTypes, ct);
        return await EmitRevaluedAsync(
            conn, tx, employeeId, group.EntitlementType, group.EntitlementYear, replacements, usedDelta,
            withheldUsedDelta: null, pendingUsedDeltaAfter: null, triggerKind, triggeringEventId, actor, auditCtx, ct);
    }

    /// <summary>
    /// A SETTLED year's write (owner Q3 = A; R2, R15): <paramref name="replacements"/> (the existing rows whose
    /// days moved; it may be empty when only posted or cleared rows changed) are written to the rows
    /// (<see cref="EntitlementBalanceRepository.ApplyFeriedageReplacementsAsync"/>); <c>used</c> is never touched,
    /// nor the settlement; the pending figure is SET to Σ the year's current rows − <c>used</c>
    /// (<see cref="EntitlementBalanceRepository.SetPendingUsedDeltaAsync"/>, which also creates a missing balance
    /// row at <c>used</c> = 0 and <paramref name="seedQuota"/>); then exactly one
    /// <see cref="EntitlementBalanceRevalued"/> for the group: <c>UsedDelta</c> 0, the withheld use = pending after
    /// − pending before (the write's net change in the rows' days), pending after, and its audit row. The caller
    /// emits no <c>EntitlementBalanceAdjusted</c> for the year and reports the group on HR's worklist.
    /// </summary>
    /// <returns>The event, the frozen <c>used</c>, and the pending figure before the write (0 for a balance
    /// row it created) and after it: the would-be use before the save is <c>used</c> + pending before.</returns>
    public async Task<(EntitlementBalanceRevalued Event, decimal Used, decimal PendingBefore, decimal PendingAfter)> ApplySettledYearAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        string employeeId,
        string entitlementType,
        int entitlementYear,
        IReadOnlyList<AbsenceFeriedageReplacement> replacements,
        decimal seedQuota,
        int seedResetMonth,
        IReadOnlyCollection<string> seedAbsenceTypes,
        string triggerKind,
        Guid triggeringEventId,
        ActorContext actor,
        AuditProjectionContext auditCtx,
        CancellationToken ct)
    {
        await _entitlementBalanceRepo.ApplyFeriedageReplacementsAsync(conn, tx, replacements, ct);
        var (used, pendingBefore, pendingAfter) = await _entitlementBalanceRepo.SetPendingUsedDeltaAsync(
            conn, tx, employeeId, entitlementType, entitlementYear, seedQuota, seedResetMonth, seedAbsenceTypes, ct);
        var revalued = await EmitRevaluedAsync(
            conn, tx, employeeId, entitlementType, entitlementYear, replacements, usedDelta: 0m,
            withheldUsedDelta: pendingAfter - pendingBefore, pendingUsedDeltaAfter: pendingAfter,
            triggerKind, triggeringEventId, actor, auditCtx, ct);
        return (revalued, used, pendingBefore, pendingAfter);
    }

    // One EntitlementBalanceRevalued on the consolidated employee-{id} stream (ADR-018 D6) and its ADR-026 audit
    // row, in the caller's transaction (ADR-018 D3).
    private async Task<EntitlementBalanceRevalued> EmitRevaluedAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        string employeeId,
        string entitlementType,
        int entitlementYear,
        IReadOnlyList<AbsenceFeriedageReplacement> replacements,
        decimal usedDelta,
        decimal? withheldUsedDelta,
        decimal? pendingUsedDeltaAfter,
        string triggerKind,
        Guid triggeringEventId,
        ActorContext actor,
        AuditProjectionContext auditCtx,
        CancellationToken ct)
    {
        var revalued = new EntitlementBalanceRevalued
        {
            EmployeeId = employeeId,
            EntitlementType = entitlementType,
            EntitlementYear = entitlementYear,
            Replacements = replacements,
            UsedDelta = usedDelta,
            TriggeringProfileEventId = triggeringEventId,
            TriggerKind = triggerKind,
            WithheldUsedDelta = withheldUsedDelta,
            PendingUsedDeltaAfter = pendingUsedDeltaAfter,
            ActorId = actor.ActorId,
            ActorRole = actor.ActorRole,
            CorrelationId = actor.CorrelationId,
        };
        var outboxId = await _outbox.EnqueueAndReturnIdAsync(conn, tx, $"employee-{employeeId}", revalued, ct);
        var revaluedAuditCtx = auditCtx with { OccurredAt = new DateTimeOffset(revalued.OccurredAt) };
        await _auditRepo.InsertAsync(
            conn, tx, revalued.EventId, outboxId, revalued.EventType,
            _revaluedAuditMapper.Map(revalued, revaluedAuditCtx), revaluedAuditCtx, ct);
        return revalued;
    }
}
