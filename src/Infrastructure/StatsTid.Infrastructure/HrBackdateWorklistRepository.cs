using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;
using NpgsqlTypes;
using StatsTid.Infrastructure.Outbox;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Events;

namespace StatsTid.Infrastructure;

// ═══════════════════════════════════════════════════════════════════════════════════════════
// S138 / TASK-13803 (ADR-040 D8, Increment 3 — temporal editing): the HR backdate diagnostic
// worklist. THIS FILE holds the storage-shape models, the pure derived-flag logic and the
// repository together (the TASK-13803 dispatch scope names this single Infrastructure file; the
// types are small and belong to one aggregate — split them out when a second consumer appears).
//
// PLAIN-LANGUAGE WHAT: when HR corrects history ("her part-time fraction actually changed on the
// 10th, not today"), the months already SENT TO PAYROLL and the holiday years already SETTLED
// are now stale. Nothing recalculates automatically (ADR-013 — no cascade). Instead each such
// month / year gets a row on this worklist so HR can see exactly what to re-plan (the payroll
// correction path) or reverse-then-re-settle (ADR-033 D4/D5), and then record what they did.
// It is a LIST, not a workflow.
// ═══════════════════════════════════════════════════════════════════════════════════════════

/// <summary>
/// The correction that triggers worklist rows — the FIXED Wave-1 ↔ Wave-2 contract: the two
/// write endpoints (TASK-13802) construct one of these per dated-history write and hand it to
/// <see cref="HrBackdateWorklistRepository.WriteForExportedMonthsAsync"/> and
/// <see cref="HrBackdateWorklistRepository.WriteForSettledYearsAsync"/> in their transaction.
/// S145 (R5(c)): the period reopen builds one too, inside
/// <see cref="HrBackdateWorklistRepository.WriteForPriorMonthReopenedAsync"/>.
/// </summary>
/// <param name="Kind">One of <see cref="WorklistTriggerKinds"/>.</param>
/// <param name="EventId">The causing event — the causal link back to what HR must look at: the
/// correction event (e.g. <c>EmployeeProfileSuperseded</c>) for the three correction kinds, the
/// <c>PeriodReopened</c> event for <see cref="WorklistTriggerKinds.PriorMonthReopened"/>, the
/// <c>UserOrganisationTransferred</c> event for <see cref="WorklistTriggerKinds.OrganisationTransfer"/>,
/// the <c>EmployeeEmploymentStartDateSet</c> or <c>EmployeeEmploymentEndDateSet</c> event for
/// <see cref="WorklistTriggerKinds.EmploymentWindowChange"/>, the <c>EmployeeProfileSoftDeleted</c>
/// event for a profile close (kind <see cref="WorklistTriggerKinds.ProfileChange"/>), and the
/// configuration write's own event for <see cref="WorklistTriggerKinds.ConfigPublished"/>:
/// <c>AgreementConfigPublished</c>, <c>PositionOverrideCreated</c>, <c>PositionOverrideUpdated</c>,
/// <c>PositionOverrideDeactivated</c>, <c>PositionOverrideActivated</c> or
/// <c>LocalAgreementProfileChanged</c>; for <see cref="WorklistTriggerKinds.SkemaSave"/> the save's
/// <c>EntitlementBalanceRevalued</c> for that year, which carries the withheld use and the pending figure;
/// for <see cref="WorklistTriggerKinds.CustomaryDayChange"/> the customs write's own <c>CustomaryDayChanged</c>; and
/// for <see cref="WorklistTriggerKinds.HrFactsChange"/> the HR-facts write's own <c>EmployeeHrFactsChanged</c>.</param>
/// <param name="EffectiveFrom">
/// The EARLIEST DAY whose change can alter the flagged period — the date HR should start looking
/// from. Its meaning is the same for every kind; only where the date comes from differs (S145,
/// widened under the 14504-return ruling so the field does not silently mean two things):
/// <list type="bullet">
///   <item><b>The three correction kinds</b> (<see cref="WorklistTriggerKinds.ProfileChange"/>,
///     <see cref="WorklistTriggerKinds.AgreementCodeChange"/>,
///     <see cref="WorklistTriggerKinds.EmploymentCategoryChange"/>): the correction's effective
///     date — the real backdate, NOT the flagged month's first day. Under R5(a) a backdate in a
///     month's last days also flags the NEXT month, whose opening week settles those days; that
///     next month's trigger still carries the real backdate (e.g. Tue 29 Sep 2026 on the
///     October row).</item>
///   <item><b><see cref="WorklistTriggerKinds.PriorMonthReopened"/></b>: the earliest day of the
///     REOPENED month that the flagged next month's settlement reads — the Monday of that next
///     month's opening week (week-by-week settlement, owner ruling Q3 = F1). September 2026
///     reopened under an exported October gives Mon 28 Sep 2026: October's first week runs
///     Mon 28 Sep – Sun 4 Oct, so 28–30 September are the September days October paid.</item>
///   <item><b><see cref="WorklistTriggerKinds.OrganisationTransfer"/></b> (S148 C-13): the transfer's
///     date — the day the new organisation's rules start to apply, dated back when HR records a move
///     after the fact.</item>
///   <item><b><see cref="WorklistTriggerKinds.EmploymentWindowChange"/></b> (S148 P-27): the first day
///     of the changed interval — min(old, new) of the start date, or of the end date, which reaches
///     one day further because it is also the settlement cutoff. For a start date set from none or
///     cleared to none (open towards the past), the exported-month row carries the Monday of the
///     employee's earliest exported month's opening week, and the settled-year row the earliest day
///     any selected settlement's accrual window opens (1 January of its entitlement year when the
///     window cannot be placed) — never <c>0001-01-01</c> (N-1, NR-P2, NR-P12, NR-P20).</item>
///   <item><b>The profile close</b> (S148 B-4; kind <see cref="WorklistTriggerKinds.ProfileChange"/>):
///     the close's own date, today.</item>
///   <item><b><see cref="WorklistTriggerKinds.ConfigPublished"/></b> (S148 T19): the configuration
///     write's own date, the applies-from day the administrator gave (today when omitted), which is
///     also the date its event carries. One value per write, on every row the write lands: it is
///     NOT each employee's first matching day, which is later for an employee who matched only
///     after the date, or for an OK26 write dated before its OK version begins (ruling A7; the
///     per-employee exactness is given up for the date HR can recognise).</item>
///   <item><b><see cref="WorklistTriggerKinds.SkemaSave"/></b> (S150): the first day of the settled year whose
///     bookings the save changed (a posted, cleared or re-derived row).</item>
///   <item><b><see cref="WorklistTriggerKinds.CustomaryDayChange"/></b> (S150 P-9): the first day the customs
///     write reaches, the custom's first day in <see cref="CustomaryDayReach"/>. One value per write, on every
///     row it lands, as for a configuration write (ruling A7): a row for a later year's day carries the
///     write's first day, not that year's.</item>
///   <item><b><see cref="WorklistTriggerKinds.HrFactsChange"/></b> (S150 P-9, R2): one day before the earliest day
///     whose resolved flex-scheme membership the write changed (<see cref="BackdateWorklistDerivation.HrFactsReachStart"/>),
///     the first day of the write's reach. One value per write, on every row it lands. It is the day before because
///     leaving the scheme settles the flex balance on the last day on it, which a change from the 1st puts in the
///     previous month (O-2).</item>
/// </list>
/// </param>
/// <param name="ActorId">Who made the correction or the reopen (becomes <c>created_by</c> on a new row; recorded per trigger).</param>
public sealed record WorklistTrigger(string Kind, Guid EventId, DateOnly EffectiveFrom, string ActorId);

/// <summary>
/// S148 T19 — a dated configuration write as its worklist hand-off
/// (<see cref="HrBackdateWorklistRepository.WriteForConfigurationChangeAsync"/>) sees it: the key it
/// configures and the day its new version applies from. An agreement-config publish gives the
/// agreement code and OK version; a position override adds <paramref name="PositionCode"/>; an
/// institution's local profile adds <paramref name="OrgId"/>. At most one of the two is set.
/// </summary>
/// <param name="AppliesFrom">The write's own date as the route resolved it (today when omitted): the
/// first day of its reach and the trigger's <see cref="WorklistTrigger.EffectiveFrom"/>.</param>
public sealed record ConfigurationChange(
    string AgreementCode,
    string OkVersion,
    DateOnly AppliesFrom,
    string? PositionCode = null,
    string? OrgId = null);

/// <summary>
/// S150 P-9 — a customary-day write as its worklist hand-off
/// (<see cref="HrBackdateWorklistRepository.WriteForCustomaryDayChangeAsync"/>) sees it: the organisation, the
/// optional agreement scope, the custom's day (a <paramref name="SingleDate"/>, or a
/// <paramref name="RecurringMonth"/> with a <paramref name="RecurringDay"/>), and the stretch
/// <c>[From, ToExclusive)</c> (null = open; ADR-018 D8) in which the write changes that day. The REACH is the
/// custom's days inside the stretch (<see cref="BackdateWorklistDerivation.CustomaryDayDays"/>). Per write:
/// a create from its start, open; a withdrawal from its new end, open (the row was open before); a
/// reinstatement from the new row's start, open; a void over the row's own <c>[valid_from, valid_to)</c>.
/// </summary>
public sealed record CustomaryDayReach(
    string OrgId,
    string? AgreementCode,
    DateOnly? SingleDate,
    int? RecurringMonth,
    int? RecurringDay,
    DateOnly From,
    DateOnly? ToExclusive);

/// <summary>
/// S150 R22 — one employee a <see cref="ConfigurationChange"/> or a <see cref="CustomaryDayReach"/> covers
/// (<see cref="HrBackdateWorklistRepository.GetCoveredEmployeesAsync(NpgsqlConnection, NpgsqlTransaction, ConfigurationChange, CancellationToken)"/>
/// and its customs overload), with the stretches of the change's reach on which their dated rows match it,
/// each half-open <c>[From, ToExclusive)</c> (null = open).
/// </summary>
public sealed record CoveredEmployee(
    string EmployeeId,
    IReadOnlyList<(DateOnly From, DateOnly? ToExclusive)> Intervals);

/// <summary>
/// The kinds of change that can land a worklist row: the three corrections of dated history
/// (refinement rev 4, TASK-13803), the reopen of the month before an exported month (S145,
/// refinement A6, R5(c)), a transfer to another organisation (S148 C-13, P-24), a change of an
/// employment date (S148 P-27), a dated configuration write (S148 T19), a Skema save into a settled
/// year (S150), a customary-day write (S150 P-9), an HR-facts write that changes a person's flex-scheme
/// membership (S150 P-9) and a manager's flex-cap exception granted or revoked (ADR-043 D6). A profile close
/// lands its rows as a <see cref="ProfileChange"/> (S148 B-4).
/// </summary>
public static class WorklistTriggerKinds
{
    public const string ProfileChange = "PROFILE_CHANGE";
    public const string AgreementCodeChange = "AGREEMENT_CODE_CHANGE";
    public const string EmploymentCategoryChange = "EMPLOYMENT_CATEGORY_CHANGE";

    /// <summary>
    /// S145 / R5(c) — month M was reopened while M+1 was already exported, and M+1's opening week
    /// holds days of M. Under week-by-week settlement (Q3 = F1) M+1's export paid that week, using
    /// M's figures as they stood; the reopen lets those figures change, so M+1 may now be stale.
    /// NON-BLOCKING: nothing about M+1's own data stops its re-plan (the one remaining block,
    /// QUAL-209, concerns an agreement change inside a week M+1 settles, and a reopen changes no
    /// agreement row), so <see cref="BackdateWorklistDerivation.RecalcBlockedByForTrigger"/> derives no block.
    /// </summary>
    public const string PriorMonthReopened = "PRIOR_MONTH_REOPENED";

    /// <summary>
    /// S148 C-13 (P-24, A-4, NR-11) — the user edit moved the employee to another organisation from a
    /// date, and that date reaches an exported month or a settled holiday year: from that day the new
    /// organisation's local profile (its weekly norm, its flex cap) applies, so the figures already
    /// sent or settled may be stale. Flag only for pay; nothing is recalculated. The transfer re-derives
    /// the employee's quota use from the date on (S150 P-4), and a settled year whose bookings that
    /// rewrote is reported under this kind on the skip path (<see cref="HrBackdateWorklistRepository.WriteForSkippedSettledYearsAsync"/>).
    /// NON-BLOCKING: a transfer changes no wage-type key, so <see cref="BackdateWorklistDerivation.RecalcBlockedByForTrigger"/>
    /// derives no block.
    /// </summary>
    public const string OrganisationTransfer = "ORGANISATION_TRANSFER";

    /// <summary>
    /// S148 P-27 (B-3, NR-17, NR-19) — an employment start or end date moved, and the days whose
    /// pay that moves reach an exported month or a settled holiday year. The employment dates decide
    /// which days count as employed, and the end date is also the settlement cutoff, so the figures
    /// already sent or settled may be stale. Raised by the start-date PUT, the end-date PUT and a
    /// settlement reversal that corrects the end date. Flag only. NON-BLOCKING: a date change
    /// touches no wage-type key, so <see cref="BackdateWorklistDerivation.RecalcBlockedByForTrigger"/>
    /// derives no block.
    /// </summary>
    public const string EmploymentWindowChange = "EMPLOYMENT_WINDOW_CHANGE";

    /// <summary>
    /// S148 T19 (Q-2 = (a); refinement A-1, A-4) — a configuration payroll reads changed from a date:
    /// an agreement-config publish, a position override's create, edit, activation or deactivation,
    /// or an institution's local-profile write. The days it reaches, while its OK version governs,
    /// may lie in months already sent to payroll or in settled holiday years (whose day counts come
    /// from the configured weekly norm), so those figures may be stale. Raised for every employee who
    /// matched the write on such a day (<see cref="HrBackdateWorklistRepository.WriteForConfigurationChangeAsync"/>).
    /// Flag only for pay; nothing is recalculated. The write re-derives every covered employee's quota
    /// use (S150 P-4), and a settled year whose bookings that rewrote is reported under this kind on the
    /// skip path as well (<see cref="HrBackdateWorklistRepository.WriteForSkippedSettledYearsAsync"/>).
    /// NON-BLOCKING: a configuration write changes no wage-type key, so
    /// <see cref="BackdateWorklistDerivation.RecalcBlockedByForTrigger"/> derives no block.
    /// </summary>
    public const string ConfigPublished = "CONFIG_PUBLISHED";

    /// <summary>
    /// S150 (N-2, owner Q3 = A, R2) — a Skema save changed the booked days of a SETTLED holiday year: it
    /// booked, cleared or re-derived a row there (a save's only date gate is the month lock, so an unsent
    /// month of a settled year still saves). The rows keep their own days, the year's counted <c>used</c>
    /// and the settlement stay frozen, and the difference waits as the balance's pending figure; the row's
    /// trigger carries the stored and would-be use. HR's settlement reversal applies it. Raised on the skip
    /// path only (<see cref="HrBackdateWorklistRepository.WriteForSkippedSettledYearsAsync"/>). A settled-year
    /// row is never an exported-month row, so <see cref="BackdateWorklistDerivation.RecalcBlockedByForTrigger"/>
    /// derives no block.
    /// </summary>
    public const string SkemaSave = "SKEMA_SAVE";

    /// <summary>
    /// S150 P-9 — an institution's customary day was created, withdrawn, reinstated or voided, and a day it
    /// changes lies in a month already sent to payroll or in a settled holiday year. A custom changes what a
    /// day is worth (ADR-043 D9), so the figures already sent or settled may be stale. Raised for every employee
    /// of the organisation (narrowed to the custom's agreement when it has one) whose custom the write changes on
    /// such a day (<see cref="HrBackdateWorklistRepository.WriteForCustomaryDayChangeAsync"/>; S150 W2d-6), pointing
    /// at the write's own <c>CustomaryDayChanged</c>. Flag only for pay. The write re-derives the quota use of those
    /// days (S150 W2d-15), and a settled year whose bookings that rewrote is reported under this kind on the skip
    /// path as well (<see cref="HrBackdateWorklistRepository.WriteForSkippedSettledYearsAsync"/>). NON-BLOCKING: a
    /// custom changes no wage-type key, so <see cref="BackdateWorklistDerivation.RecalcBlockedByForTrigger"/>
    /// derives no block.
    /// </summary>
    public const string CustomaryDayChange = "CUSTOMARY_DAY_CHANGE";

    /// <summary>
    /// S150 P-9 (R2, R5) — an HR-facts write (create, in-place update, supersede, void or replace) changed a person's
    /// resolved flex-scheme membership on some day, and a month already sent to payroll holds the day before the
    /// earliest such day, or a later day. Payroll freezes each month's membership into its proof and cuts the month
    /// where it changes, and leaving the scheme is to settle the flex balance as leaving the job does (owner Q1 = A),
    /// on the last day on it, so the months already sent may be stale. Raised for that person's exported months only,
    /// every one from the month holding the day before the earliest changed day on, open-ended
    /// (<see cref="HrBackdateWorklistRepository.WriteForHrFactsChangeAsync"/>),
    /// pointing at the write's own <c>EmployeeHrFactsChanged</c>; no settled year, because membership is not quota
    /// allocation. A write that changes no day's resolved membership (a regime-only edit, or null to an explicit
    /// "on") lists nothing. Flag only. NON-BLOCKING: membership changes no wage-type key, so
    /// <see cref="BackdateWorklistDerivation.RecalcBlockedByForTrigger"/> derives no block.
    /// </summary>
    public const string HrFactsChange = "HR_FACTS_CHANGE";

    /// <summary>
    /// ADR-043 D6 (HRP-029) — a manager's flex-cap exception for a person and a month was granted or revoked. The
    /// exception decides whether that month's month-end cap test removes the hours above the plus cap, so it can change
    /// the month's flex closing, and every later month opens on that closing. Raised for that person's exported months
    /// only, every one from the exception's month on, open-ended
    /// (<see cref="HrBackdateWorklistRepository.WriteForFlexCapExceptionChangeAsync"/>), pointing at the write's own
    /// <c>FlexCapExceptionChanged</c>; no settled year, because an exception is not quota allocation. Flag only for
    /// pay; nothing is recalculated. NON-BLOCKING: an exception changes no wage-type key, so
    /// <see cref="BackdateWorklistDerivation.RecalcBlockedByForTrigger"/> derives no block.
    /// </summary>
    public const string FlexCapExceptionChange = "FLEX_CAP_EXCEPTION_CHANGE";

    public static bool IsKnown(string? kind) =>
        string.Equals(kind, ProfileChange, StringComparison.Ordinal)
        || string.Equals(kind, AgreementCodeChange, StringComparison.Ordinal)
        || string.Equals(kind, EmploymentCategoryChange, StringComparison.Ordinal)
        || string.Equals(kind, PriorMonthReopened, StringComparison.Ordinal)
        || string.Equals(kind, OrganisationTransfer, StringComparison.Ordinal)
        || string.Equals(kind, EmploymentWindowChange, StringComparison.Ordinal)
        || string.Equals(kind, ConfigPublished, StringComparison.Ordinal)
        || string.Equals(kind, SkemaSave, StringComparison.Ordinal)
        || string.Equals(kind, CustomaryDayChange, StringComparison.Ordinal)
        || string.Equals(kind, HrFactsChange, StringComparison.Ordinal)
        || string.Equals(kind, FlexCapExceptionChange, StringComparison.Ordinal);
}

/// <summary>The two row kinds of <c>hr_backdate_worklist</c> (the <c>kind</c> CHECK).</summary>
public static class WorklistKinds
{
    public const string ExportedMonth = "EXPORTED_MONTH";
    public const string SettledYear = "SETTLED_YEAR";
}

/// <summary>
/// The canonical order in which one transaction appends to ONE employee's open worklist rows (ruling R-5a-72):
/// the EXPORTED_MONTH rows first, by (year, month) ascending; then the SETTLED_YEAR rows, by entitlement type
/// (ordinal comparison) then entitlement year, ascending.
///
/// <para>
/// <b>Why.</b> An upsert locks the open row it appends to until its transaction commits. Two writers that append to
/// the same employee's rows in different orders, with nothing else serialising them, could each wait for a row the other
/// holds, and PostgreSQL would abort one, failing a valid request (review finding F3; PAT-015's checklist: two paths take
/// their locks in the same order). The case found was a Skema save (the <c>employee-</c> lock only) against a
/// customary-day write; the customary-day write now takes the <c>employee-</c> lock of every employee it covers, so the two
/// take turns, and this order stays as a second safeguard. Both writers append in it.
/// </para>
///
/// <para>
/// <b>Ordinal, in C#.</b> <c>ORDER BY</c> on a TEXT column follows the database collation, so two databases, or a
/// database and C#, can order entitlement types differently; ordinal comparison has one answer everywhere. The
/// EXPORTED_MONTH arm needs no comparer of its own: (year, month) are integers, ordered the same in SQL and in C#
/// (<c>SortedDictionary&lt;(int Year, int Month), …&gt;</c>, <c>ORDER BY year, month</c>).
/// </para>
/// </summary>
public static class WorklistRowOrder
{
    /// <summary>The SETTLED_YEAR arm: entitlement type by ordinal comparison, then entitlement year, ascending.</summary>
    public static IComparer<(string EntitlementType, int EntitlementYear)> SettledYears { get; } =
        Comparer<(string EntitlementType, int EntitlementYear)>.Create(static (x, y) =>
        {
            var byType = string.CompareOrdinal(x.EntitlementType, y.EntitlementType);
            return byType != 0 ? byType : x.EntitlementYear.CompareTo(y.EntitlementYear);
        });
}

/// <summary>
/// The operator's resolution verbs (the <c>resolution</c> CHECK). S144: <see cref="HandledManually"/>
/// records "HR fixed this month outside the system" — the honest verb for a row whose payroll
/// re-plan is BLOCKED (since S145 Stage B: QUAL-209, an agreement change inside a settled week),
/// where <see cref="Recalculated"/> is refused.
/// </summary>
public static class WorklistResolutions
{
    public const string Recalculated = "RECALCULATED";
    public const string Dismissed = "DISMISSED";
    public const string HandledManually = "HANDLED_MANUALLY";

    public static bool IsKnown(string? resolution) =>
        string.Equals(resolution, Recalculated, StringComparison.Ordinal)
        || string.Equals(resolution, Dismissed, StringComparison.Ordinal)
        || string.Equals(resolution, HandledManually, StringComparison.Ordinal);
}

/// <summary>
/// One element of the row's <c>triggers</c> JSONB array — a correction that touched the row,
/// with the BASELINE it saw at its own append time (never inherited from an earlier trigger):
/// the export record's <c>content_hash</c> for an EXPORTED_MONTH row, the active settlement's
/// <c>sequence</c> + <c>settlement_state</c> for a SETTLED_YEAR row. Serialized camelCase via
/// <see cref="WorklistTriggerJson"/>.
/// <para><paramref name="StoredUse"/> and <paramref name="WouldBeUse"/> (S150 R2, owner Q3 = A) are the settled
/// year's figures as they stood when THIS trigger was appended, on the skip path only
/// (<see cref="HrBackdateWorklistRepository.WriteForSkippedSettledYearsAsync"/>): the frozen counted
/// <c>used</c>, and <c>used</c> + <c>pending_used_delta</c>, the Σ of the year's current rows' days. Null on
/// every other trigger, on a trigger appended before S150, and where the year has no balance row.</para>
/// </summary>
public sealed record StoredWorklistTrigger(
    string Kind,
    Guid EventId,
    DateOnly EffectiveFrom,
    DateTimeOffset AppendedAt,
    string ActorId,
    string? BaselineContentHash,
    int? BaselineSettlementSequence,
    string? BaselineSettlementState,
    decimal? StoredUse = null,
    decimal? WouldBeUse = null);

/// <summary>
/// What the referenced export record / settlement tuple looks like NOW — read alongside the row
/// so the derived flags compare "then" (per-trigger baselines) against "now" without a second
/// round-trip. <see cref="CurrentContentHash"/> is null when the row is not EXPORTED_MONTH (or
/// the export record is gone); the settlement members are null/empty when not SETTLED_YEAR.
/// </summary>
public sealed record WorklistCurrentState(
    string? CurrentContentHash,
    int? HighestSettlementSequence,
    IReadOnlyCollection<int> ReversedSettlementSequences)
{
    public static readonly WorklistCurrentState Empty = new(null, null, Array.Empty<int>());
}

/// <summary>
/// A stored <c>hr_backdate_worklist</c> row + its current-state companion.
/// <paramref name="ResolutionBlockedBy"/> (S144) is the block set STAMPED at resolution — the
/// register ids that were in force on the locked row when HR resolved it (<c>[]</c> when nothing
/// blocked); <c>null</c> while the row is open. It is a recorded fact, distinct from the derived,
/// live <see cref="BackdateWorklistDerivation.RecalcBlockedBy(HrBackdateWorklistRow)"/>. Trailing
/// and optional so DB-free callers that build open rows need not name it.
/// </summary>
public sealed record HrBackdateWorklistRow(
    Guid WorklistId,
    string EmployeeId,
    string Kind,
    int? Year,
    int? Month,
    Guid? ExportId,
    string? EntitlementType,
    int? EntitlementYear,
    IReadOnlyList<StoredWorklistTrigger> Triggers,
    DateTimeOffset CreatedAt,
    string CreatedBy,
    DateTimeOffset? ResolvedAt,
    string? ResolvedBy,
    string? Resolution,
    string? ResolutionReason,
    long Version,
    WorklistCurrentState Current,
    IReadOnlyList<string>? ResolutionBlockedBy = null);

/// <summary>The resolver's identity for <see cref="HrBackdateWorklistRepository.ResolveAsync"/>.</summary>
public sealed record WorklistActor(string ActorId, string? ActorRole, Guid? CorrelationId);

/// <summary>
/// Outcome of <see cref="HrBackdateWorklistRepository.ResolveAsync"/> — the post-write state the
/// endpoint echoes (ETag = <see cref="NewVersion"/>). <see cref="BlockedBy"/> is the block set
/// stamped on the row and carried in the event (S144; <c>[]</c> when nothing blocked).
/// </summary>
public sealed record WorklistResolveResult(
    Guid WorklistId,
    string EmployeeId,
    string Resolution,
    DateTimeOffset ResolvedAt,
    long VersionBefore,
    long NewVersion,
    IReadOnlyList<string> BlockedBy);

/// <summary>Thrown by <see cref="HrBackdateWorklistRepository.ResolveAsync"/> when the row was already resolved (the endpoint maps it to 409).</summary>
public sealed class BackdateWorklistAlreadyResolvedException : Exception
{
    public Guid WorklistId { get; }

    public BackdateWorklistAlreadyResolvedException(Guid worklistId)
        : base($"Backdate worklist row {worklistId} is already resolved.")
    {
        WorklistId = worklistId;
    }
}

/// <summary>
/// S144 — thrown by <see cref="HrBackdateWorklistRepository.ResolveAsync"/> when HR asks to record
/// <see cref="WorklistResolutions.Recalculated"/> on a row whose payroll re-plan is BLOCKED on the
/// locked snapshot (<see cref="BlockedBy"/> = the register ids, e.g. <c>["QUAL-209"]</c>). Nothing
/// has been written when it is thrown. The endpoint maps it to 409 <c>worklist-recalc-blocked</c>;
/// the honest verb for such a row is <see cref="WorklistResolutions.HandledManually"/>.
/// </summary>
public sealed class BackdateWorklistRecalcBlockedException : Exception
{
    public Guid WorklistId { get; }

    public IReadOnlyList<string> BlockedBy { get; }

    public BackdateWorklistRecalcBlockedException(Guid worklistId, IReadOnlyList<string> blockedBy)
        : base($"Backdate worklist row {worklistId} cannot be resolved as {WorklistResolutions.Recalculated}: "
             + $"the payroll re-plan is blocked by {string.Join(", ", blockedBy)}.")
    {
        WorklistId = worklistId;
        BlockedBy = blockedBy;
    }
}

/// <summary>The one JSON codec for the <c>triggers</c> JSONB column (camelCase, nulls omitted).</summary>
public static class WorklistTriggerJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true,
    };

    public static string Serialize(IReadOnlyList<StoredWorklistTrigger> triggers) =>
        JsonSerializer.Serialize(triggers, Options);

    public static IReadOnlyList<StoredWorklistTrigger> Deserialize(string json) =>
        JsonSerializer.Deserialize<List<StoredWorklistTrigger>>(json, Options)
        ?? new List<StoredWorklistTrigger>();
}

/// <summary>
/// The PURE derived-field logic of the worklist (DB-free; pinned in
/// <c>tests/StatsTid.Tests.Unit/Worklist</c>). Everything here is a function of a row + the
/// current state read with it — never of the operator's resolution verb.
///
/// <list type="bullet">
///   <item><b>recalcBlockedBy</b> — which known limitation stops the payroll correction re-plan
///     TODAY for an EXPORTED_MONTH row. Since S145 Stage B there is ONE: <c>QUAL-209</c>, when an
///     AGREEMENT_CODE trigger's <c>effectiveFrom</c> is a non-Monday inside a Monday–Sunday week
///     the month settles (context days before the 1st included). A week cannot be judged under
///     two agreements (Q5 (c)), so payroll refuses that month and HR resolves it by hand. The
///     test is payroll's own shared week rule (<see cref="WeeklyContext.MidWeekAgreementChange"/>
///     over <see cref="WeeklyContext.SettledWeeks"/>), so the worklist and payroll agree on each
///     trigger's own date for an employee employed throughout the month's settled weeks. For
///     hires and leavers they can differ (QUAL-210), and the worklist judges only the open row's
///     own triggers, not an agreement change already resolved on an earlier row of the same month
///     (QUAL-212). A Monday change starts a clean week and never blocks. PROFILE and
///     EMPLOYMENT_CATEGORY triggers no longer block: payroll pays such a month part by part.
///     (Before S145 Stage B it derived <c>QUAL-149</c> / <c>QUAL-150</c> for any such change strictly inside
///     the month; rows resolved then keep those ids in their stamp.) SETTLED_YEAR rows are never
///     blocked this way — their fix is ADR-033's reverse-then-re-settle, not a re-plan. A
///     PRIOR_MONTH_REOPENED trigger (S145 R5(c)) never blocks either: it changes no agreement
///     row.</item>
///   <item><b>recalculatedSince</b> (EXPORTED_MONTH) — per trigger: the export record's CURRENT
///     <c>content_hash</c> differs from the baseline THAT trigger captured (corrections advance
///     the hash in place via <c>PayrollExportRecordRepository.UpdateCurrentEffectiveLinesAsync</c>,
///     so this is exact). Row-level: true only when EVERY trigger's baseline differs — a trigger
///     appended after the last recalc keeps the row honest.</item>
///   <item><b>reversedSince</b> (SETTLED_YEAR) — per trigger: the tuple's highest current
///     <c>sequence</c> exceeds the trigger's baseline sequence (ADR-033 D4/D5's correct fix is
///     ONE tx that marks the old row REVERSED and inserts SETTLED at sequence + 1) OR the
///     baseline row itself is now REVERSED (a bare reversal, no re-settle yet). Row-level: every
///     trigger.</item>
/// </list>
/// </summary>
public static class BackdateWorklistDerivation
{
    /// <summary>
    /// S145 Stage B — the one register id the derivation still yields: an AGREEMENT_CODE_CHANGE dated
    /// on a non-Monday inside a Monday–Sunday week the flagged month settles. Such a week would be
    /// judged under two agreements, which no source rule covers (Q5 (c)), so payroll refuses the
    /// month and HR resolves the row by hand.
    /// </summary>
    public const string RecalcBlockedAgreementMidWeek = "QUAL-209";

    /// <summary>
    /// True when <paramref name="date"/> is after the 1st and on or before the last day of (year, month).
    /// Since S145 Stage B the block derivation no longer uses it (the week rule replaced it); it is
    /// kept as a plain month fencepost.
    /// <para><b>Kept deliberately; do not delete as dead code.</b> It has no production caller since
    /// TASK-14521, but it is the substitute of the Unit mutation MB-6 (TASK-14528; run by TASK-14524
    /// re-spawn 2): MB-6 swaps <see cref="RecalcBlockedByForTrigger"/>'s agreement arm back to this
    /// Stage A predicate. The facts that rest on MB-6 are verified by that swap, so deleting this
    /// method would leave the mutation with nothing to substitute.</para>
    /// </summary>
    public static bool IsStrictlyInsideMonth(DateOnly date, int year, int month)
    {
        var first = new DateOnly(year, month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        return date > first && date <= last;
    }

    /// <summary>
    /// The blocking register id for ONE trigger of an EXPORTED_MONTH row keyed (year, month), or
    /// null when that trigger does not block the re-plan. Only an AGREEMENT_CODE_CHANGE can block:
    /// it yields <see cref="RecalcBlockedAgreementMidWeek"/> exactly when payroll's shared week rule
    /// (<see cref="WeeklyContext.MidWeekAgreementChange"/> over the month's
    /// <see cref="WeeklyContext.SettledWeeks"/>) calls its date a mid-week change.
    /// </summary>
    public static string? RecalcBlockedByForTrigger(string triggerKind, DateOnly effectiveFrom, int year, int month) =>
        triggerKind switch
        {
            WorklistTriggerKinds.AgreementCodeChange =>
                IsAgreementChangeInsideSettledWeek(effectiveFrom, year, month) ? RecalcBlockedAgreementMidWeek : null,
            // S145 Stage B (refinement :702): payroll pays a profile or category split part by part,
            // so neither blocks the re-plan any more (before S145 Stage B: QUAL-149).
            WorklistTriggerKinds.ProfileChange => null,
            WorklistTriggerKinds.EmploymentCategoryChange => null,
            // S145 R5(c): a reopen of the previous month changes no agreement row, so it never
            // blocks the re-plan. Stated explicitly rather than left to the default arm.
            WorklistTriggerKinds.PriorMonthReopened => null,
            // S148 C-13: a transfer changes no wage-type key, so it never blocks the re-plan.
            WorklistTriggerKinds.OrganisationTransfer => null,
            // S148 P-27: a date change touches no wage-type key, so it never blocks the re-plan.
            WorklistTriggerKinds.EmploymentWindowChange => null,
            // S148 T19: a configuration write changes no wage-type key, so it never blocks the re-plan.
            WorklistTriggerKinds.ConfigPublished => null,
            // S150 P-9: a customary day changes no wage-type key, so it never blocks the re-plan.
            WorklistTriggerKinds.CustomaryDayChange => null,
            // S150 P-9: flex-scheme membership changes no wage-type key, so it never blocks the re-plan.
            WorklistTriggerKinds.HrFactsChange => null,
            // ADR-043 D6: a flex-cap exception changes no wage-type key, so it never blocks the re-plan.
            WorklistTriggerKinds.FlexCapExceptionChange => null,
            _ => null,
        };

    /// <summary>
    /// The SAME question payroll asks before it calculates a month (Q5 (c)), for one change date:
    /// is <paramref name="changeDate"/> a non-Monday inside one of the Monday–Sunday weeks the
    /// month (year, month) settles? Those weeks include the context days before the 1st, so this
    /// catches an interior weekday, a weekday 1st, and the previous month's last days on the next
    /// month's row (R5(a)) — and lets a change in the month's last days pass when its week is
    /// settled by the next month.
    ///
    /// <para>
    /// <b>No settlement cutoff and no hire filter (QUAL-210, ruled at B.0, R-55).</b> Payroll also
    /// passes the leaver's last day as the cutoff and drops hire-dated rows (R43); the worklist has
    /// neither input. So it can under-block a leaver whose last partial week holds the change, and
    /// over-block a hire-dated agreement row on a non-Monday. Both cases are registered and pinned.
    /// </para>
    /// </summary>
    private static bool IsAgreementChangeInsideSettledWeek(DateOnly changeDate, int year, int month)
    {
        var first = new DateOnly(year, month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        return WeeklyContext.MidWeekAgreementChange(
            WeeklyContext.SettledWeeks(first, last, cutoff: null), new[] { changeDate });
    }

    /// <summary>The SET (distinct, stable order) of blocking register ids over all triggers of the row; empty for SETTLED_YEAR rows.</summary>
    public static IReadOnlyList<string> RecalcBlockedBy(HrBackdateWorklistRow row) =>
        RecalcBlockedBy(row.Kind, row.Year, row.Month, row.Triggers);

    /// <summary>
    /// The derivation CORE (S144): the SET (distinct, ordinal-sorted) of blocking register ids over
    /// <paramref name="triggers"/> for a row of <paramref name="kind"/> keyed (year, month); empty
    /// unless the kind is EXPORTED_MONTH with both keys present. The row overload (the read path)
    /// and <see cref="HrBackdateWorklistRepository.ResolveAsync"/> (the locked snapshot) both call
    /// THIS, so what HR is shown as blocked and what the resolve refuses cannot drift apart (PAT-026).
    /// </summary>
    public static IReadOnlyList<string> RecalcBlockedBy(
        string kind, int? year, int? month, IReadOnlyList<StoredWorklistTrigger> triggers)
    {
        if (!string.Equals(kind, WorklistKinds.ExportedMonth, StringComparison.Ordinal)
            || year is not int y || month is not int m)
            return Array.Empty<string>();

        var set = new List<string>(2);
        foreach (var t in triggers)
        {
            var id = RecalcBlockedByForTrigger(t.Kind, t.EffectiveFrom, y, m);
            if (id is not null && !set.Contains(id, StringComparer.Ordinal))
                set.Add(id);
        }
        set.Sort(StringComparer.Ordinal);
        return set;
    }

    /// <summary>Per-trigger: the current export hash is known and differs from the trigger's captured baseline.</summary>
    public static bool RecalculatedSinceForTrigger(string? currentContentHash, string? baselineContentHash) =>
        currentContentHash is not null
        && baselineContentHash is not null
        && !string.Equals(currentContentHash, baselineContentHash, StringComparison.Ordinal);

    /// <summary>Per-trigger over a row; null when the row is not EXPORTED_MONTH.</summary>
    public static bool? RecalculatedSinceForTrigger(HrBackdateWorklistRow row, StoredWorklistTrigger trigger) =>
        string.Equals(row.Kind, WorklistKinds.ExportedMonth, StringComparison.Ordinal)
            ? RecalculatedSinceForTrigger(row.Current.CurrentContentHash, trigger.BaselineContentHash)
            : null;

    /// <summary>Row-level: EVERY trigger's baseline differs from the current hash; null when not EXPORTED_MONTH.</summary>
    public static bool? RecalculatedSince(HrBackdateWorklistRow row)
    {
        if (!string.Equals(row.Kind, WorklistKinds.ExportedMonth, StringComparison.Ordinal))
            return null;
        if (row.Triggers.Count == 0)
            return false;
        foreach (var t in row.Triggers)
        {
            if (!RecalculatedSinceForTrigger(row.Current.CurrentContentHash, t.BaselineContentHash))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Per-trigger: a later settlement sequence exists (re-settle leg) OR the baseline row is now
    /// REVERSED (bare-reversal leg). <c>null</c> = UNKNOWN: the trigger carries no baseline.
    ///
    /// <para>
    /// Why null and not false (S138 post-close, Codex NOTE absorbed): a trigger has no baseline only
    /// on the degraded write path — the caller reported a skip but this repository's stricter lookup
    /// saw no active settlement, so the row was raised as a note that the settlement state is
    /// inconsistent rather than 500-ing away a valid correction. Answering <c>false</c> there tells
    /// HR "nothing has been reversed since", which is a claim the system cannot make. A diagnostic
    /// list that reassures when it does not know is worse than one that says so. The wire field is
    /// already <c>bool?</c> (null = not applicable on EXPORTED_MONTH rows), so "unknown" rides the
    /// same nullable without a contract change.
    /// </para>
    /// </summary>
    public static bool? ReversedSinceForTrigger(
        int? highestCurrentSequence, IReadOnlyCollection<int> reversedSequences, int? baselineSequence)
    {
        if (baselineSequence is not int baseline)
            return null;
        if (highestCurrentSequence is int highest && highest > baseline)
            return true;
        return reversedSequences.Contains(baseline);
    }

    /// <summary>Per-trigger over a row; null when the row is not SETTLED_YEAR, or when the trigger has no baseline (unknown).</summary>
    public static bool? ReversedSinceForTrigger(HrBackdateWorklistRow row, StoredWorklistTrigger trigger) =>
        string.Equals(row.Kind, WorklistKinds.SettledYear, StringComparison.Ordinal)
            ? ReversedSinceForTrigger(
                row.Current.HighestSettlementSequence,
                row.Current.ReversedSettlementSequences,
                trigger.BaselineSettlementSequence)
            : null;

    /// <summary>
    /// Row-level: EVERY trigger's baseline settlement has been superseded or reversed.
    /// <c>false</c> as soon as one trigger is definitely NOT reversed; <c>null</c> when the row is not
    /// SETTLED_YEAR, or when no trigger is definitely-not-reversed but at least one is UNKNOWN (no
    /// baseline) — the row cannot honestly claim "all reversed" from a baseline it never saw.
    /// </summary>
    public static bool? ReversedSince(HrBackdateWorklistRow row)
    {
        if (!string.Equals(row.Kind, WorklistKinds.SettledYear, StringComparison.Ordinal))
            return null;
        if (row.Triggers.Count == 0)
            return false;
        var anyUnknown = false;
        foreach (var t in row.Triggers)
        {
            var reversed = ReversedSinceForTrigger(
                row.Current.HighestSettlementSequence,
                row.Current.ReversedSettlementSequences,
                t.BaselineSettlementSequence);
            if (reversed is false)
                return false;
            if (reversed is null)
                anyUnknown = true;
        }
        return anyUnknown ? null : true;
    }

    /// <summary>
    /// S145 / R5(a) — the exclusive upper bound of an exported-month selection, extended to the
    /// Monday after the week containing <c>toExclusive − 1</c> (the interval's last day).
    ///
    /// <para>
    /// <b>Plain language.</b> Payroll settles each Monday–Sunday week with the month that holds
    /// its Sunday (owner ruling Q3 = F1). So a backdate on Tuesday 29 September 2026 that stops at
    /// 1 October still changes the week Mon 28 Sep – Sun 4 Oct, which OCTOBER paid. Rounding the
    /// bound up to that week's following Monday (5 October) brings October into the selection.
    /// An interval that already ends on a week boundary (its last day a Sunday, so the bound is a
    /// Monday) is returned unchanged: no later month settled any of its days.
    /// </para>
    ///
    /// <para>
    /// Widening from <c>toExclusive − 1</c>, not from <c>toExclusive</c>, is the point: the bound
    /// is exclusive, so a bound of Monday 28 September means the last corrected day is Sunday 27,
    /// whose week ends that day — widening from the bound itself would wrongly reach 5 October.
    /// </para>
    /// </summary>
    public static DateOnly SettlingMondayAfter(DateOnly toExclusive) =>
        WeeklyContext.WeekEnd(toExclusive.AddDays(-1)).AddDays(1);

    /// <summary>
    /// S145 / R5(c) — what reopening the month that starts at (or contains)
    /// <paramref name="reopenedPeriodStart"/> can reach in the NEXT month: that next month's key and
    /// the trigger's <c>EffectiveFrom</c>, or <c>null</c> when the next month opens on a Monday and
    /// so its settlement reads no day of the reopened month.
    ///
    /// <para>
    /// <b>Plain language.</b> When the next month M+1 starts mid-week, its opening Monday–Sunday
    /// week begins in M, and M+1 settles that whole week (Q3 = F1): M+1's pay used M's last few
    /// days. Reopening M lets those days change, so M+1 — if already exported — may be stale.
    /// <c>EffectiveFrom</c> is the Monday of M+1's opening week: the first day of M that M+1's
    /// settlement reads, so the earliest day whose change can alter M+1 (Orchestrator ruling at
    /// TASK-14504's return; the spec was silent). September 2026 → October, Mon 28 Sep 2026.
    /// May 2026 → <c>null</c> (1 June 2026 is a Monday).
    /// </para>
    /// </summary>
    public static (int Year, int Month, DateOnly EffectiveFrom)? NextMonthReachOfReopen(DateOnly reopenedPeriodStart)
    {
        var nextMonthStart = new DateOnly(reopenedPeriodStart.Year, reopenedPeriodStart.Month, 1).AddMonths(1);
        var openingMonday = WeeklyContext.WeekStart(nextMonthStart);
        if (openingMonday == nextMonthStart)
            return null;
        return (nextMonthStart.Year, nextMonthStart.Month, openingMonday);
    }

    /// <summary>
    /// S148 P-27 (NR-19 as amended by C-2 (c4); N-1) — the interval an employment END-date change
    /// hands to both worklist writers, or <c>null</c> when the date did not change (both null
    /// included), so nothing is listed. It is <c>[min(old, new), max(old, new) + 1 day)</c>: one day
    /// earlier than the first day whose employed status changes, because the end date is also the
    /// settlement cutoff that decides which month pays a leaver's last partial week, so the month
    /// whose last day is the earlier end date can change too. A null side is unbounded (an open end
    /// runs into the future): <c>From</c> is then the dated side and <c>ToExclusive</c> is null. The
    /// trigger's <c>EffectiveFrom</c> is <c>From</c>. Shared by the end-date PUT and the settlement
    /// reversal's end-date correction.
    /// </summary>
    public static (DateOnly From, DateOnly? ToExclusive)? EmploymentEndDateChangeInterval(
        DateOnly? oldEndDate, DateOnly? newEndDate)
    {
        if (oldEndDate == newEndDate)
            return null;
        if (oldEndDate is not { } oldEnd)
            return (newEndDate!.Value, null);
        if (newEndDate is not { } newEnd)
            return (oldEnd, null);
        return (oldEnd < newEnd ? oldEnd : newEnd, (oldEnd > newEnd ? oldEnd : newEnd).AddDays(1));
    }

    /// <summary>
    /// S148 T19 (refinement A-1) — the REACH of a configuration write: the days from
    /// <paramref name="appliesFrom"/> on which <paramref name="okVersion"/> governs
    /// (<see cref="OkVersionResolver.ResolveVersion"/> returns it), as <c>[From, ToExclusive)</c> with a
    /// null upper bound when the version governs from there on; <c>null</c> when it never governs on or
    /// after the date (a version string the resolver never returns lists nothing).
    ///
    /// <para>
    /// <b>Plain language.</b> Every configuration is keyed by its OK version, and a new version is never
    /// dated before its predecessor, so a write is the one in force from its date until its OK version
    /// stops applying. An OK24 write dated Monday 5 January 2026 reaches [5 January 2026, 1 April 2026);
    /// an OK26 write dated then reaches from 1 April 2026, open-ended.
    /// </para>
    ///
    /// <para>
    /// <b>How, without restating the resolver's dates.</b> The resolver's answer can change only on a
    /// period's first day or on the day after its last (before the first period and after the last it
    /// clamps), so it is constant between two consecutive such days; asking it on those days finds where
    /// the version starts and stops governing, with no per-day loop.
    /// </para>
    /// </summary>
    public static (DateOnly From, DateOnly? ToExclusive)? OkVersionReach(string okVersion, DateOnly appliesFrom)
    {
        var changeDays = new SortedSet<DateOnly>();
        foreach (var (start, end, _) in OkVersionResolver.ResolveVersionsForPeriod(DateOnly.MinValue, DateOnly.MaxValue))
        {
            changeDays.Add(start);
            if (end < DateOnly.MaxValue)
                changeDays.Add(end.AddDays(1));
        }

        DateOnly? from = Governs(appliesFrom) ? appliesFrom : null;
        if (from is null)
        {
            foreach (var day in changeDays)
            {
                if (day > appliesFrom && Governs(day))
                {
                    from = day;
                    break;
                }
            }
        }
        if (from is not { } reachFrom)
            return null;

        foreach (var day in changeDays)
        {
            if (day > reachFrom && !Governs(day))
                return (reachFrom, day);
        }
        return (reachFrom, null);

        bool Governs(DateOnly day) =>
            string.Equals(OkVersionResolver.ResolveVersion(day), okVersion, StringComparison.Ordinal);
    }

    /// <summary>
    /// S148 T19 (refinement A-1) — one employee's MATCHING INTERVALS for a configuration write: the
    /// days inside <paramref name="reach"/> on which every dimension of the write matches that
    /// employee's dated rows on the same day. <paramref name="agreementCodeRows"/> are the employee's
    /// <c>user_agreement_codes</c> rows carrying the write's agreement code; <paramref name="secondDimensionRows"/>
    /// are the rows carrying the write's position (<c>employee_profiles</c>) or organisation
    /// (<c>user_organisations</c>), or <c>null</c> for an agreement-config publish, which matches on the
    /// agreement code alone. Every interval is half-open with a null upper bound meaning open-ended
    /// (ADR-018 D8); a row that covers no day of the reach contributes nothing.
    ///
    /// <para>
    /// Starts are compared as dates in C# (BC-11): an agreement-code row that began "since always"
    /// may be stored as <c>-infinity</c> or <c>0001-01-01</c>, and an organisation row as
    /// <c>0001-01-01</c>; both read back as <see cref="DateOnly.MinValue"/> and are clipped to the
    /// reach by comparison, never matched against each other.
    /// </para>
    /// </summary>
    public static IReadOnlyList<(DateOnly From, DateOnly? ToExclusive)> MatchingIntervals(
        (DateOnly From, DateOnly? ToExclusive) reach,
        IEnumerable<(DateOnly From, DateOnly? ToExclusive)> agreementCodeRows,
        IEnumerable<(DateOnly From, DateOnly? ToExclusive)>? secondDimensionRows)
    {
        var second = secondDimensionRows?.ToList();
        var result = new List<(DateOnly From, DateOnly? ToExclusive)>();
        foreach (var agreementRow in agreementCodeRows)
        {
            if (Intersect(reach, agreementRow) is not { } inReach)
                continue;
            if (second is null)
            {
                result.Add(inReach);
                continue;
            }
            foreach (var row in second)
            {
                if (Intersect(inReach, row) is { } both)
                    result.Add(both);
            }
        }
        result.Sort((a, b) => a.From.CompareTo(b.From));
        return result;
    }

    /// <summary>The intersection of two half-open intervals (null upper bound = open), or <c>null</c> when it is empty.</summary>
    private static (DateOnly From, DateOnly? ToExclusive)? Intersect(
        (DateOnly From, DateOnly? ToExclusive) a, (DateOnly From, DateOnly? ToExclusive) b)
    {
        var from = a.From > b.From ? a.From : b.From;
        DateOnly? to = a.ToExclusive is not { } aTo ? b.ToExclusive
            : b.ToExclusive is not { } bTo ? aTo
            : (aTo < bTo ? aTo : bTo);
        return to is { } end && end <= from ? null : (from, to);
    }

    /// <summary>
    /// Whether the half-open correction interval <c>[from, toExclusive)</c> (null upper = open-ended)
    /// touches the CLOSED calendar window <c>[windowStart, windowEndInclusive]</c>.
    /// </summary>
    public static bool IntervalIntersectsClosedWindow(
        DateOnly from, DateOnly? toExclusive, DateOnly windowStart, DateOnly windowEndInclusive) =>
        from <= windowEndInclusive && (toExclusive is null || toExclusive.Value > windowStart);

    /// <summary>
    /// <b>Half (b) of the settled-year date rule — the GEOMETRY.</b> Does the correction interval
    /// touch the entitlement year's ACCRUAL window OR its TAKING window (per-type geometry from the
    /// shared <see cref="EntitlementPeriodResolver"/> — SPECIAL_HOLIDAY's entitlement year is the
    /// accrual year whose taking window opens the FOLLOWING May, S80/8001; <paramref name="resetMonth"/>
    /// is ignored for it)? A fraction backdate into either window can change that year's consumption
    /// or earning under a frozen ADR-033 disposition (refinement discovery 6). Composed with half (a)
    /// by <see cref="SettledYearThreatened"/> — neither half is the rule on its own.
    /// </summary>
    public static bool SettledYearIntersects(
        string entitlementType, int resetMonth, int entitlementYear, DateOnly from, DateOnly? toExclusive)
    {
        var period = EntitlementPeriodResolver.ResolveForYear(entitlementType, resetMonth, entitlementYear);
        return IntervalIntersectsClosedWindow(from, toExclusive, period.AccrualStart, period.AccrualEnd)
            || IntervalIntersectsClosedWindow(from, toExclusive, period.TakingStart, period.Boundary);
    }

    /// <summary>
    /// <b>Half (a) of the settled-year date rule — the settlement's VALUATION BOUNDARY.</b>
    ///
    /// <para>
    /// Plain language: a settlement is a photograph. At one moment we valued a holiday year and
    /// froze the numbers (ADR-033). A correction can only make that photograph wrong if it changes
    /// something on or before the LAST DAY the settlement counted. So this half asks exactly one thing:
    /// <i>does the correction reach back past the moment we froze this settlement?</i>
    /// </para>
    ///
    /// <para>
    /// <b>Unknown boundary ⇒ this half says "maybe", i.e. true.</b>
    /// <paramref name="settlementBoundaryDate"/> is <c>null</c> when the settlement's snapshot
    /// carries no usable <c>settlementBoundaryDate</c> (an unset value serializes as
    /// <c>0001-01-01</c> and is treated as absent — the same fail-closed reading as the §26 payout
    /// path). We cannot place the valuation boundary, so we do not let this half exonerate the
    /// settlement: "the flag is the honesty".
    /// </para>
    ///
    /// <para>
    /// NOT the whole rule — see <see cref="SettledYearThreatened"/>. Alone it over-flags: a narrow
    /// correction deep in the past predates EVERY settlement frozen since, so correcting one week of
    /// 2020 would flag 2020, 2021, 2022 and every year after it.
    /// </para>
    /// </summary>
    /// <param name="correctedIntervalStart">The written row's <c>effective_from</c> — the earliest day the correction changes.</param>
    /// <param name="settlementBoundaryDate">The ACTIVE settlement's valuation boundary — the LAST DAY it counted,
    /// inclusive — or <c>null</c> when it cannot be read.</param>
    public static bool CorrectionReachesSettlementBoundary(
        DateOnly correctedIntervalStart, DateOnly? settlementBoundaryDate) =>
        settlementBoundaryDate is not { } boundary || correctedIntervalStart <= boundary;

    /// <summary>
    /// S138 / TASK-13810 (owner ruling 2026-09-03, amending OQ-2 (i)) — <b>THE settled-year DATE
    /// rule: both halves, conjoined.</b> A row is raised when the correction reaches back before the
    /// settlement's valuation boundary AND the corrected interval actually overlaps that year's
    /// entitlement window.
    ///
    /// <para>
    /// <b>Why it takes both, in plain language.</b> Each half alone over-flags, on a DIFFERENT axis,
    /// and the two failure modes are independent — so neither one is a "narrower version" of the
    /// other and dropping either brings its own false positives back:
    /// <list type="bullet">
    ///   <item><b>Geometry alone</b> fires for an ordinary PRESENT-DAY edit, because a settled year's
    ///     taking window commonly still runs months past today (VACATION's runs to 31 December). "Her
    ///     fraction changes today" would raise a row about a year nothing can have changed.</item>
    ///   <item><b>The boundary test alone</b> fires for EVERY settlement valued after an old correction.
    ///     Correcting one week of 2020 would raise a row for 2020, 2021, 2022 and every year since —
    ///     six dismissals where one row is true.</item>
    /// </list>
    /// Conjoined they say the only thing that is actually true of a threatened settlement:
    /// <i>this correction reaches into a year that was already frozen.</i> A diagnostic list that is
    /// usually wrong is one HR learns to ignore, at which point it also stops surfacing the genuine
    /// rows — which is the failure this whole worklist exists to prevent.
    /// </para>
    ///
    /// <para>
    /// This is the DATE rule only. A SETTLED_YEAR row is ALSO raised, unconditionally and with no
    /// geometry test at all, whenever a re-derivation ACTUALLY rewrote a settled (type, year) group's
    /// rows while withholding its counted use — see
    /// <see cref="HrBackdateWorklistRepository.WriteForSkippedSettledYearsAsync"/>, which explains
    /// why that path must not be conjoined with anything.
    /// </para>
    /// </summary>
    public static bool SettledYearThreatened(
        string entitlementType,
        int resetMonth,
        int entitlementYear,
        DateOnly from,
        DateOnly? toExclusive,
        DateOnly? settlementBoundaryDate) =>
        CorrectionReachesSettlementBoundary(from, settlementBoundaryDate)
        && SettledYearIntersects(entitlementType, resetMonth, entitlementYear, from, toExclusive);

    /// <summary>
    /// S150 P-9 — the days of a customary-day write's reach inside <c>[from, toExclusive)</c> (null = open), in date
    /// order: the custom's single date, or its month and day in every year, on or after the later of
    /// <paramref name="from"/> and <see cref="CustomaryDayReach.From"/> and before the earlier of the two ends
    /// (end-exclusive, ADR-018 D8). A recurring 29 February falls in leap years only. Lazy: the open reach of a
    /// recurring custom runs to the last year the date type holds, so a caller bounds it or takes what it needs.
    /// </summary>
    public static IEnumerable<DateOnly> CustomaryDayDays(CustomaryDayReach reach, DateOnly from, DateOnly? toExclusive)
    {
        ArgumentNullException.ThrowIfNull(reach);
        var lo = reach.From > from ? reach.From : from;
        DateOnly? hi = reach.ToExclusive is not { } reachEnd ? toExclusive
            : toExclusive is not { } end ? reachEnd
            : (reachEnd < end ? reachEnd : end);

        if (reach.SingleDate is { } single)
        {
            if (single >= lo && (hi is null || single < hi.Value))
                yield return single;
            yield break;
        }
        if (reach.RecurringMonth is not { } month || reach.RecurringDay is not { } day)
            yield break;

        for (var year = lo.Year; year <= DateOnly.MaxValue.Year; year++)
        {
            if (day > DateTime.DaysInMonth(year, month))
                continue; // 29 February in a common year.
            var date = new DateOnly(year, month, day);
            if (hi is { } stop && date >= stop)
                yield break;
            if (date >= lo)
                yield return date;
        }
    }

    /// <summary>
    /// S150 P-9 — every day the settled-year date rule can find in a settlement of <paramref name="entitlementType"/>'s
    /// <paramref name="entitlementYear"/>, whatever its reset month: the hull of its accrual and taking windows
    /// (<see cref="EntitlementPeriodResolver.ResolveForYear"/>) over the twelve reset months, as
    /// <c>[From, ToExclusive)</c>. For a single day outside it, half (b) of <see cref="SettledYearThreatened"/> is
    /// false under every reset month, so a caller testing a custom's days one by one stops there; inside it the
    /// date rule decides as usual, conservatively when the reset month cannot be read.
    /// </summary>
    public static (DateOnly From, DateOnly ToExclusive) SettledYearSpan(string entitlementType, int entitlementYear)
    {
        var first = DateOnly.MaxValue;
        var last = DateOnly.MinValue;
        for (var resetMonth = 1; resetMonth <= 12; resetMonth++)
        {
            var period = EntitlementPeriodResolver.ResolveForYear(entitlementType, resetMonth, entitlementYear);
            if (period.AccrualStart < first) first = period.AccrualStart;
            if (period.TakingStart < first) first = period.TakingStart;
            if (period.AccrualEnd > last) last = period.AccrualEnd;
            if (period.Boundary > last) last = period.Boundary;
        }
        return (first, last.AddDays(1));
    }

    /// <summary>
    /// S150 P-9 (R2, R5) — the first day of an HR-facts write's REACH: one day before the earliest day whose RESOLVED
    /// flex-scheme membership differs between the person's ACTIVE timeline before the write (<paramref name="before"/>)
    /// and after it (<paramref name="after"/>), or null when no day differs, so the write lists nothing.
    ///
    /// <para>
    /// <b>Plain language.</b> Only a change of what a day resolves to matters: a regime-only edit, or "not recorded"
    /// turned into an explicit "on", changes no day. The reach starts one day earlier than the first changed day
    /// because leaving the scheme settles the flex balance on the last day on it: a change from 1 June exits on
    /// 31 May, in May's record (O-2), and undoing it later changes May's record back. Off from Monday 1 June 2026
    /// over an "on" history gives Sunday 31 May 2026; a void of that change gives the same.
    /// </para>
    ///
    /// <para>
    /// <b>Resolved</b> as payroll reads it: the covering row whose start is latest, its answer with null read as on;
    /// a day no row covers is on (<c>IsOnFlexScheme</c>, R5). A resolved timeline changes only on a row's first day or
    /// on the day its end excludes, so the earliest differing day is one of those days and they are tested in date
    /// order. A VOIDED row is skipped, as every reader skips it.
    /// </para>
    /// </summary>
    public static DateOnly? HrFactsReachStart(IReadOnlyList<EmployeeHrFactsRow> before, IReadOnlyList<EmployeeHrFactsRow> after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        var boundaries = new SortedSet<DateOnly>();
        foreach (var row in before.Concat(after))
        {
            boundaries.Add(row.EffectiveFrom);
            if (row.EffectiveTo is { } end)
                boundaries.Add(end);
        }

        foreach (var day in boundaries)
        {
            if (ResolvedOnFlexScheme(before, day) != ResolvedOnFlexScheme(after, day))
                return day == DateOnly.MinValue ? day : day.AddDays(-1); // one day before: the exit day (O-2)
        }
        return null;
    }

    /// <summary>The membership <paramref name="rows"/> resolve to on <paramref name="day"/>: the ACTIVE covering row
    /// with the latest start, null read as on; no covering row is on.</summary>
    private static bool ResolvedOnFlexScheme(IReadOnlyList<EmployeeHrFactsRow> rows, DateOnly day)
    {
        EmployeeHrFactsRow? covering = null;
        foreach (var row in rows)
        {
            if (string.Equals(row.Status, "ACTIVE", StringComparison.Ordinal)
                && row.EffectiveFrom <= day
                && (row.EffectiveTo is null || row.EffectiveTo.Value > day)
                && (covering is null || row.EffectiveFrom > covering.EffectiveFrom))
                covering = row;
        }
        return covering?.OnFlexScheme ?? true;
    }
}

/// <summary>
/// S138 / TASK-13803 — DB-facing surface for <c>hr_backdate_worklist</c>: the two IN-TRANSACTION
/// writers the Wave-2 correction endpoints call (fixed signatures), the reads the HR endpoints
/// serve, and the resolve write. Every write emits its event on <c>employee-{employeeId}</c>
/// through the atomic outbox in the CALLER'S transaction (ADR-018 D3) and projects the ADR-026
/// audit row in the same tx (D12) — the <c>EmploymentEndDateLifecycleWriter</c> precedent for an
/// Infrastructure-side emitter. This repository NEVER commits or rolls back the caller's tx.
///
/// <para>
/// <b>Cross-context READS only (ADR-034).</b> <c>payroll_export_records</c> is Payroll-owned:
/// this repository reads it (the ApprovalEndpoints precedent) to select exported months and
/// capture the baseline hash; it never writes it and the worklist carries no FK to it.
/// </para>
///
/// <para>
/// <b>Selection semantics.</b> Exported months = every export record of the employee whose
/// (year, month) intersects <c>[from, toExclusive)</c>; a null upper bound is open-ended and
/// selects every exported month from <c>from</c>'s month on, however far ahead of the calendar.
/// Nothing refuses sending, approving or exporting a month before it has begun, so no clock
/// bounds a selection here; the employee's export records do (ruling R-5a-80).
/// S145 (R5(a)): a BOUNDED upper bound is extended to the Monday after the week holding the
/// interval's last day (<see cref="BackdateWorklistDerivation.SettlingMondayAfter"/>), so the
/// month that SETTLED that week — the next month, when the week runs into it — is selected too.
/// </para>
///
/// <para>
/// <b>The reopen hook (S145, R5(c), R36).</b> <see cref="WriteForPriorMonthReopenedAsync"/> is a
/// separate single-month writer: reopening M flags exactly M+1 (when M+1 is exported and its
/// opening week holds days of M), never through the widened selection above — widening
/// <c>[1 Oct, 1 Nov)</c> would reach Monday 2 November 2026 and wrongly flag November too.
/// </para>
///
/// <para>
/// <b>Settled years — TWO independent paths (S138 / TASK-13810, owner ruling 2026-09-03 amending
/// OQ-2 (i)).</b> Both write the SAME row kind against the SAME partial UNIQUE, so a year reached
/// by both in one request ends up as ONE row with TWO triggers.
/// <list type="number">
///   <item><b>The DATE path</b> (<see cref="WriteForSettledYearsAsync"/>) — every
///     (entitlement_type, entitlement_year) with an ACTIVE settlement row (highest sequence,
///     state ≠ REVERSED — PENDING_REVIEW counts: it is a frozen disposition in progress) that the
///     correction THREATENS. "Threatens" is TWO conditions conjoined: the correction starts before
///     the settlement's VALUATION BOUNDARY — the last day it counted (the settle-time snapshot's
///     <c>settlementBoundaryDate</c>) AND the corrected interval overlaps that year's accrual or
///     taking window. Each alone over-flags on a different axis — see
///     <see cref="BackdateWorklistDerivation.SettledYearThreatened"/>. When either half cannot be
///     evaluated (an unreadable boundary; no live config to place the window) that half flags
///     CONSERVATIVELY: a dismissable false positive beats a silently-missed stale settlement —
///     "the flag is the honesty".</item>
///   <item><b>The SKIP path</b> (<see cref="WriteForSkippedSettledYearsAsync"/>) — every settled group
///     whose rows the caller's re-derivation ACTUALLY rewrote while withholding the year's counted
///     <c>used</c> (owner Q3 = A), with NO date test of any kind and with the year's stored and would-be
///     use on the trigger. This is what keeps a withheld change from being silent, and it is
///     deliberately unconditional where the date path is conjoined (that path predicts; this one
///     reports).</item>
/// </list>
/// Only re-deriving callers use the second path: the Skema save, the profile correction, the
/// agreement-code and users writers in <c>AdminEndpoints</c>, the agreement-config publish, the local
/// profile, the position overrides and, since S150 TASK-15051, the customs writer. A caller that
/// re-derives nothing uses the date path alone — the asymmetry is spelled out on
/// <see cref="WriteForSkippedSettledYearsAsync"/>.
/// </para>
///
/// <para>
/// <b>Append-on-open.</b> An open row already existing for the key (the partial UNIQUE) receives
/// the trigger APPENDED to <c>triggers</c> (baseline captured NOW, not inherited) and a version
/// bump; the same <see cref="BackdateWorklistRowCreated"/> event type is emitted with
/// <c>Appended = true</c>. Single-statement <c>INSERT … ON CONFLICT … DO UPDATE</c> against the
/// partial index, so two writers racing on the same key cannot both insert.
/// </para>
/// </summary>
public sealed class HrBackdateWorklistRepository
{
    private readonly DbConnectionFactory _connectionFactory;
    private readonly IOutboxEnqueue _outbox;
    private readonly IAuditProjectionMapper<BackdateWorklistRowCreated> _createdAuditMapper;
    private readonly IAuditProjectionMapper<BackdateWorklistRowResolved> _resolvedAuditMapper;
    private readonly AuditProjectionRepository _auditRepo;
    private readonly TimeProvider _timeProvider;

    public HrBackdateWorklistRepository(
        DbConnectionFactory connectionFactory,
        IOutboxEnqueue outbox,
        IAuditProjectionMapper<BackdateWorklistRowCreated> createdAuditMapper,
        IAuditProjectionMapper<BackdateWorklistRowResolved> resolvedAuditMapper,
        AuditProjectionRepository auditRepo,
        TimeProvider timeProvider)
    {
        _connectionFactory = connectionFactory;
        _outbox = outbox;
        _createdAuditMapper = createdAuditMapper;
        _resolvedAuditMapper = resolvedAuditMapper;
        _auditRepo = auditRepo;
        _timeProvider = timeProvider;
    }

    // ── SQL (literal constants only — CA2100 discipline; one statement per method) ──────────

    // Cross-context READ of the Payroll-owned lock table (ADR-034): the employee's export
    // records whose month-start falls in [lo, hi). make_date(year, month, 1) is the month key.
    private const string SelectExportedMonthsSql =
        """
        SELECT export_id, year, month, content_hash
        FROM payroll_export_records
        WHERE employee_id = @employeeId
          AND make_date(year, month, 1) >= @lo
          AND make_date(year, month, 1) < @hi
        ORDER BY year, month
        """;

    // Cross-context READ, as above: the first day of the employee's EARLIEST exported month, or
    // NULL when nothing is exported (S148 NR-P2: the lower bound of a start date open towards the past).
    private const string SelectEarliestExportedMonthSql =
        """
        SELECT MIN(make_date(year, month, 1))
        FROM payroll_export_records
        WHERE employee_id = @employeeId
        """;

    // Cross-context READ, as above: every export record of many employees in one statement (the customary-day hand-off,
    // performance finding F14), each employee's in (year, month) order.
    private const string SelectExportedMonthsOfEmployeesSql =
        """
        SELECT employee_id, export_id, year, month, content_hash
        FROM payroll_export_records
        WHERE employee_id = ANY(@employeeIds)
        ORDER BY employee_id, year, month
        """;

    // SelectActiveSettlementsSql's selection for many employees in one statement (the customary-day hand-off, F14): the
    // same two predicates, the employee named in each row.
    private const string SelectActiveSettlementsOfEmployeesSql =
        """
        SELECT v.employee_id, v.entitlement_type, v.entitlement_year, v.sequence, v.settlement_state,
               v.snapshot ->> 'settlementBoundaryDate' AS settlement_boundary_date
        FROM vacation_settlements v
        WHERE v.employee_id = ANY(@employeeIds)
          AND v.settlement_state <> 'REVERSED'
          AND v.sequence = (
                SELECT MAX(s.sequence)
                FROM vacation_settlements s
                WHERE s.employee_id = v.employee_id
                  AND s.entitlement_type = v.entitlement_type
                  AND s.entitlement_year = v.entitlement_year)
        ORDER BY v.employee_id, v.entitlement_type, v.entitlement_year
        """;

    // SelectSubjectSql for many employees in one statement (the customary-day hand-off, F14).
    private const string SelectSubjectsSql =
        """
        SELECT user_id, primary_org_id, agreement_code, ok_version
        FROM users
        WHERE user_id = ANY(@employeeIds)
        """;

    // The ACTIVE settlement per tuple: highest sequence AND not REVERSED (the ADR-033 D5 state
    // machine keeps the two aligned; both predicates are stated so a drift would exclude, not
    // include).
    //
    // S138 / TASK-13810 — the row also yields its VALUATION BOUNDARY (the LAST DAY it counted,
    // INCLUSIVE — S138 Step-7a corrected both the name and the comparison): the immutable settle-time
    // snapshot's `settlementBoundaryDate` (VacationSettlementSnapshot.SettlementBoundaryDate — the
    // asOf the settlement was valued at). Read as JSONB TEXT and parsed in C# rather than cast with
    // `::date` in SQL, so a legacy or malformed value degrades to "unknown" (⇒ flag conservatively)
    // instead of failing the whole correction with a Postgres cast error.
    private const string SelectActiveSettlementsSql =
        """
        SELECT v.entitlement_type, v.entitlement_year, v.sequence, v.settlement_state,
               v.snapshot ->> 'settlementBoundaryDate' AS settlement_boundary_date
        FROM vacation_settlements v
        WHERE v.employee_id = @employeeId
          AND v.settlement_state <> 'REVERSED'
          AND v.sequence = (
                SELECT MAX(s.sequence)
                FROM vacation_settlements s
                WHERE s.employee_id = v.employee_id
                  AND s.entitlement_type = v.entitlement_type
                  AND s.entitlement_year = v.entitlement_year)
        ORDER BY v.entitlement_type, v.entitlement_year
        """;

    // The live (open) entitlement config's reset month for (type, agreement, ok) — the same
    // predicate as EntitlementConfigRepository.GetCurrentOpenAsync. Places the entitlement-period
    // window for half (b) of the settled-year date rule.
    private const string SelectLiveResetMonthSql =
        """
        SELECT reset_month
        FROM entitlement_configs
        WHERE entitlement_type = @entitlementType
          AND agreement_code = @agreementCode
          AND ok_version = @okVersion
          AND effective_to IS NULL
        """;

    // S150 R2 (owner Q3 = A) — a settled year's two figures for the skip path's trigger, read on the caller's tx
    // after its rewrite: the frozen counted `used`, and the pending figure the rewrite set (used + pending =
    // the year's would-be use).
    private const string SelectBalanceFiguresSql =
        """
        SELECT used, pending_used_delta
        FROM entitlement_balances
        WHERE employee_id = @employeeId
          AND entitlement_type = @entitlementType
          AND entitlement_year = @entitlementYear
        """;

    // Subject facts — deliberately NO is_active filter (HR corrects deactivated leavers; the
    // terminated-inclusive role gate governs WHO may write, not which employees exist).
    // primary_org_id is the ADR-026 audit projection's TARGET tenant; agreement_code / ok_version
    // key the live entitlement config whose reset_month places the window.
    private const string SelectSubjectSql =
        """
        SELECT primary_org_id, agreement_code, ok_version
        FROM users
        WHERE user_id = @employeeId
        """;

    // S148 T19 — the configuration hand-off's three reads, one per dimension table: every row
    // carrying the write's value that overlaps the reach [@reachStart, @reachEnd) (NULL = open),
    // half-open [effective_from, effective_to) (ADR-018 D8). No is_active filter: a leaver's paid
    // months can be stale too. Starts are compared only with the reach's real dates here; the
    // clipping is MatchingIntervals', in C#.
    private const string SelectAgreementCodeRowsInReachSql =
        """
        SELECT user_id, effective_from, effective_to
        FROM user_agreement_codes
        WHERE agreement_code = @value
          AND (effective_to IS NULL OR effective_to > @reachStart)
          AND (@reachEnd IS NULL OR effective_from < @reachEnd)
        ORDER BY user_id, effective_from
        """;

    private const string SelectPositionRowsInReachSql =
        """
        SELECT employee_id, effective_from, effective_to
        FROM employee_profiles
        WHERE position = @value
          AND (effective_to IS NULL OR effective_to > @reachStart)
          AND (@reachEnd IS NULL OR effective_from < @reachEnd)
        ORDER BY employee_id, effective_from
        """;

    private const string SelectOrganisationRowsInReachSql =
        """
        SELECT user_id, effective_from, effective_to
        FROM user_organisations
        WHERE org_id = @value
          AND (effective_to IS NULL OR effective_to > @reachStart)
          AND (@reachEnd IS NULL OR effective_from < @reachEnd)
        ORDER BY user_id, effective_from
        """;

    // Insert-or-append against the EXPORTED_MONTH partial unique (one OPEN row per month).
    // @trigger is a ONE-ELEMENT jsonb array so `||` appends the element on conflict.
    private const string UpsertExportedMonthSql =
        """
        INSERT INTO hr_backdate_worklist
            (worklist_id, employee_id, kind, year, month, export_id, triggers, created_by)
        VALUES
            (@worklistId, @employeeId, 'EXPORTED_MONTH', @year, @month, @exportId, @trigger, @actorId)
        ON CONFLICT (employee_id, year, month) WHERE resolved_at IS NULL AND kind = 'EXPORTED_MONTH'
        DO UPDATE SET triggers = hr_backdate_worklist.triggers || EXCLUDED.triggers,
                      version  = hr_backdate_worklist.version + 1
        RETURNING worklist_id, version
        """;

    // Insert-or-append against the SETTLED_YEAR partial unique (one OPEN row per year).
    private const string UpsertSettledYearSql =
        """
        INSERT INTO hr_backdate_worklist
            (worklist_id, employee_id, kind, entitlement_type, entitlement_year, triggers, created_by)
        VALUES
            (@worklistId, @employeeId, 'SETTLED_YEAR', @entitlementType, @entitlementYear, @trigger, @actorId)
        ON CONFLICT (employee_id, entitlement_type, entitlement_year) WHERE resolved_at IS NULL AND kind = 'SETTLED_YEAR'
        DO UPDATE SET triggers = hr_backdate_worklist.triggers || EXCLUDED.triggers,
                      version  = hr_backdate_worklist.version + 1
        RETURNING worklist_id, version
        """;

    // The ONE read: rows + their current-state companions. Parameter-driven predicates (typed
    // NULL = "no filter") keep this a single literal statement for every read shape.
    private const string SelectRowsSql =
        """
        SELECT w.worklist_id, w.employee_id, w.kind, w.year, w.month, w.export_id,
               w.entitlement_type, w.entitlement_year, w.triggers::text AS triggers_text,
               w.created_at, w.created_by, w.resolved_at, w.resolved_by, w.resolution,
               w.resolution_reason, w.resolution_blocked_by, w.version,
               per.content_hash AS current_content_hash,
               vs.highest_sequence,
               vs.reversed_sequences
        FROM hr_backdate_worklist w
        JOIN users u ON u.user_id = w.employee_id
        LEFT JOIN payroll_export_records per ON per.export_id = w.export_id
        LEFT JOIN LATERAL (
            SELECT MAX(s.sequence) AS highest_sequence,
                   COALESCE(ARRAY_AGG(s.sequence) FILTER (WHERE s.settlement_state = 'REVERSED'), ARRAY[]::INT[]) AS reversed_sequences
            FROM vacation_settlements s
            WHERE w.kind = 'SETTLED_YEAR'
              AND s.employee_id = w.employee_id
              AND s.entitlement_type = w.entitlement_type
              AND s.entitlement_year = w.entitlement_year
        ) vs ON TRUE
        WHERE (@openOnly = FALSE OR w.resolved_at IS NULL)
          AND (@employeeId IS NULL OR w.employee_id = @employeeId)
          AND (@allOrgs OR u.primary_org_id = ANY(@orgIds))
          AND (@worklistId IS NULL OR w.worklist_id = @worklistId)
        ORDER BY w.created_at,
                 -- Rows raised by ONE correction share a created_at by construction (PAT-024: one
                 -- clock per transaction), so created_at alone leaves them tied and the old
                 -- worklist_id tiebreak ordered a HUMAN's list by random UUID. Order the tie by the
                 -- PERIOD the row is about — the only order that means anything to the person
                 -- working the list — and keep worklist_id last so the sort stays total.
                 -- (S138 Step-7a CI: two month-ordering pins failed on exactly this.)
                 COALESCE(w.year, w.entitlement_year) NULLS LAST,
                 w.month NULLS FIRST,
                 w.entitlement_type NULLS FIRST,
                 w.worklist_id
        """;

    // Resolve, step 1: lock the row (FOR UPDATE) — the canonical snapshot for the If-Match check
    // AND (S144) for the block derivation: the triggers are read UNDER the lock, as text, and
    // parsed by the same WorklistTriggerJson codec the read path uses (SelectRowsSql).
    private const string LockRowSql =
        """
        SELECT employee_id, kind, year, month, export_id, entitlement_type, entitlement_year,
               jsonb_array_length(triggers) AS trigger_count, triggers::text AS triggers_text,
               resolved_at, version
        FROM hr_backdate_worklist
        WHERE worklist_id = @worklistId
        FOR UPDATE
        """;

    // Resolve, step 2: the guarded versioned write (ADR-019 D2 — WHERE version = expected).
    // S144: every resolution stamps the lock-time block set (@blockedBy, '{}' when none — never
    // NULL on a resolved row; hr_backdate_worklist_resolution_paired enforces it).
    private const string ResolveRowSql =
        """
        UPDATE hr_backdate_worklist
        SET resolved_at = NOW(),
            resolved_by = @actorId,
            resolution = @resolution,
            resolution_reason = @reason,
            resolution_blocked_by = @blockedBy,
            version = version + 1
        WHERE worklist_id = @worklistId
          AND resolved_at IS NULL
          AND version = @expectedVersion
        RETURNING resolved_at, version
        """;

    // ── The two IN-TX writers (FIXED signatures — consumed verbatim by TASK-13802) ───────────

    /// <summary>
    /// Lands / appends an EXPORTED_MONTH row for every <c>payroll_export_records</c> row of the
    /// employee whose month intersects <c>[from, toExclusive)</c> (null = open-ended: every exported
    /// month from <c>from</c>'s month on, R-5a-80), with a bounded <paramref name="toExclusive"/> extended to the
    /// Monday after the week holding the interval's last day (S145 R5(a), <see cref="BackdateWorklistDerivation.SettlingMondayAfter"/>):
    /// a backdate effective Tuesday 29 September 2026 bounded at 1 October flags September AND
    /// October, because October settled the week Mon 28 Sep – Sun 4 Oct. Every row's trigger
    /// carries the real backdate (<see cref="WorklistTrigger.EffectiveFrom"/>), not the flagged
    /// month's first day. Emits <see cref="BackdateWorklistRowCreated"/> per affected row in the
    /// caller's tx. Returns the affected row ids (new or appended), in month order.
    /// </summary>
    public async Task<IReadOnlyList<Guid>> WriteForExportedMonthsAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        string employeeId,
        WorklistTrigger trigger,
        DateOnly from,
        DateOnly? toExclusive,
        CancellationToken ct)
    {
        ValidateTrigger(trigger);
        var exports = await SelectExportedMonthsAsync(conn, tx, employeeId, from, toExclusive, ct);
        return await UpsertAndEmitExportedMonthsAsync(conn, tx, employeeId, trigger, exports, ct);
    }

    /// <summary>
    /// The exported-month SELECTION of <see cref="WriteForExportedMonthsAsync"/>, read in the caller's
    /// tx: the employee's export records whose month intersects <c>[from, toExclusive)</c>, a bounded
    /// interval widened to the Monday after its last week (R5(a)), an open-ended one through the
    /// employee's latest exported month, whatever the calendar says (R-5a-80). Empty for an empty
    /// interval. Shared with the configuration hand-off, which takes the union of several intervals'
    /// selections (S148 T19, ruling A8). The customary-day hand-off applies the same rule to one day at a time on
    /// the export records it read for every covered employee at once (<see cref="ExportedMonthsSelectedBy"/>, F14).
    /// </summary>
    private static async Task<IReadOnlyList<ExportedMonth>> SelectExportedMonthsAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        string employeeId,
        DateOnly from,
        DateOnly? toExclusive,
        CancellationToken ct)
    {
        if (toExclusive is { } upper && upper <= from)
            return Array.Empty<ExportedMonth>();

        var lo = new DateOnly(from.Year, from.Month, 1);
        // S145 R5(a): a BOUNDED interval reaches the month that SETTLED its last week. Writers pass
        // the written row's own interval, so without this a backdate in a month's closing days
        // would never flag the next month, which paid that week (week-by-week settlement, Q3 = F1).
        // Only ever widens; an interval whose last day is a Sunday is left as it is.
        //
        // An OPEN-ENDED interval has no upper bound: the correction reaches every later month, and a
        // later month can already be exported, because nothing compares a sent, approved or exported
        // month with the calendar. So the employee's export records are the only bound (R-5a-80).
        // DateOnly.MaxValue lies above every month start, whether Npgsql binds it as 'infinity' (its
        // default) or as 9999-12-31.
        var hi = toExclusive is { } bound
            ? BackdateWorklistDerivation.SettlingMondayAfter(bound)
            : DateOnly.MaxValue;
        if (hi <= lo)
            return Array.Empty<ExportedMonth>();

        return await ReadExportedMonthsAsync(conn, tx, employeeId, lo, hi, ct);
    }

    /// <summary>
    /// S145 / R5(c) (refinement A6; R36) — the reopen hook. Called by the period-reopen handler in
    /// ITS transaction, after the payroll-export lock read and the state transition, with the
    /// <c>PeriodReopened</c> event's id. When the month after the reopened one (M+1) opens
    /// mid-week — so its opening Monday–Sunday week holds days of the reopened month M — and M+1
    /// has a <c>payroll_export_records</c> row, lands (or appends to) exactly M+1's EXPORTED_MONTH
    /// row, trigger kind <see cref="WorklistTriggerKinds.PriorMonthReopened"/> (non-blocking),
    /// <c>EffectiveFrom</c> = the Monday of M+1's opening week
    /// (<see cref="BackdateWorklistDerivation.NextMonthReachOfReopen"/>). Writes nothing when M+1
    /// opens on a Monday or is not exported. Emits <see cref="BackdateWorklistRowCreated"/> and its
    /// ADR-026 audit row in the caller's tx, like every other writer here.
    ///
    /// <para>
    /// <b>Why a separate single-month writer (R36).</b> The reopen reaches the very next month
    /// only. It deliberately does NOT go through <see cref="WriteForExportedMonthsAsync"/>, whose
    /// R5(a) widening is right for a backdate but wrong here: October 2026 ends on a Saturday, so
    /// widening October's <c>[1 Oct, 1 Nov)</c> would reach Monday 2 November and flag November,
    /// which a reopen of September cannot have touched.
    /// </para>
    /// </summary>
    /// <param name="reopenedPeriodStart">The reopened approval period's start; its calendar month is M.</param>
    /// <param name="periodReopenedEventId">The <c>PeriodReopened</c> event id — the trigger's causal link.</param>
    /// <param name="actorId">Who reopened the period.</param>
    /// <returns>The affected row id (new or appended), or an empty list when nothing was flagged.</returns>
    public async Task<IReadOnlyList<Guid>> WriteForPriorMonthReopenedAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        string employeeId,
        DateOnly reopenedPeriodStart,
        Guid periodReopenedEventId,
        string actorId,
        CancellationToken ct)
    {
        if (BackdateWorklistDerivation.NextMonthReachOfReopen(reopenedPeriodStart) is not { } reach)
            return Array.Empty<Guid>();

        var trigger = new WorklistTrigger(
            WorklistTriggerKinds.PriorMonthReopened, periodReopenedEventId, reach.EffectiveFrom, actorId);
        ValidateTrigger(trigger);

        // Exactly M+1: [first of M+1, first of M+2), UNWIDENED (R36).
        var lo = new DateOnly(reach.Year, reach.Month, 1);
        var hi = lo.AddMonths(1);
        var exports = await ReadExportedMonthsAsync(conn, tx, employeeId, lo, hi, ct);
        return await UpsertAndEmitExportedMonthsAsync(conn, tx, employeeId, trigger, exports, ct);
    }

    /// <summary>The shared tail of both EXPORTED_MONTH entry points: one upsert + one event (and
    /// its ADR-026 audit row) per selected export record, in the caller's tx. Nothing is read or
    /// written when <paramref name="exports"/> is empty.</summary>
    private async Task<IReadOnlyList<Guid>> UpsertAndEmitExportedMonthsAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        string employeeId,
        WorklistTrigger trigger,
        IReadOnlyList<ExportedMonth> exports,
        CancellationToken ct)
    {
        if (exports.Count == 0)
            return Array.Empty<Guid>();

        var subject = await ReadSubjectAsync(conn, tx, employeeId, ct);
        var appendedAt = _timeProvider.GetUtcNow();
        var ids = new List<Guid>(exports.Count);

        foreach (var export in exports)
        {
            var stored = new StoredWorklistTrigger(
                Kind: trigger.Kind,
                EventId: trigger.EventId,
                EffectiveFrom: trigger.EffectiveFrom,
                AppendedAt: appendedAt,
                ActorId: trigger.ActorId,
                BaselineContentHash: export.ContentHash,
                BaselineSettlementSequence: null,
                BaselineSettlementState: null);

            var (worklistId, version) = await UpsertExportedMonthAsync(
                conn, tx, employeeId, export, stored, trigger.ActorId, ct);

            var created = new BackdateWorklistRowCreated
            {
                WorklistId = worklistId,
                EmployeeId = employeeId,
                Kind = WorklistKinds.ExportedMonth,
                Year = export.Year,
                Month = export.Month,
                ExportId = export.ExportId,
                TriggerKind = trigger.Kind,
                TriggerEventId = trigger.EventId,
                TriggerEffectiveFrom = trigger.EffectiveFrom,
                BaselineContentHash = export.ContentHash,
                Appended = version > 1,
                RowVersion = version,
                ActorId = trigger.ActorId,
            };
            await EmitAsync(conn, tx, employeeId, subject.PrimaryOrgId, created, _createdAuditMapper, ct);
            ids.Add(worklistId);
        }

        return ids;
    }

    /// <summary>
    /// The DATE path (owner ruling 2026-09-03, amending OQ-2 (i); conjunction ruled the same day):
    /// lands / appends a SETTLED_YEAR row for every (entitlement_type, entitlement_year) of the
    /// employee that has an ACTIVE settlement the correction THREATENS — i.e. the correction starts
    /// on or before that settlement's valuation boundary AND the corrected interval overlaps that year's
    /// accrual or taking window. Both halves are required; see
    /// <see cref="BackdateWorklistDerivation.SettledYearThreatened"/> for why each alone over-flags
    /// on its own axis. Emits <see cref="BackdateWorklistRowCreated"/> per affected row in the
    /// caller's tx. Returns the affected row ids.
    /// </summary>
    public async Task<IReadOnlyList<Guid>> WriteForSettledYearsAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        string employeeId,
        WorklistTrigger trigger,
        DateOnly from,
        DateOnly? toExclusive,
        CancellationToken ct)
    {
        ValidateTrigger(trigger);
        if (toExclusive is { } upper && upper <= from)
            return Array.Empty<Guid>();

        var active = await ReadActiveSettlementsAsync(conn, tx, employeeId, ct);
        if (active.Count == 0)
            return Array.Empty<Guid>();

        var subject = await ReadSubjectAsync(conn, tx, employeeId, ct);
        var resetMonthByType = new Dictionary<string, int?>(StringComparer.Ordinal);
        var selected = new List<ActiveSettlement>(active.Count);

        foreach (var settlement in active)
        {
            if (await ThreatensSettledYearAsync(conn, tx, subject, settlement, from, toExclusive, resetMonthByType, ct))
                selected.Add(settlement);
        }
        if (selected.Count == 0)
            return Array.Empty<Guid>();

        return await UpsertAndEmitSettledYearsAsync(conn, tx, employeeId, subject, trigger, selected, ct);
    }

    /// <summary>
    /// S148 P-27 (N-1 as amended by NR-P2) — the first day of the employee's earliest exported month,
    /// read in the caller's tx, or <c>null</c> when no month is exported. A start date set from none or
    /// cleared to none changes every day before the dated side; this is where its exported-month
    /// selection begins (the caller takes the Monday of that month's opening week, the first day the
    /// month's settlement reads), and with no exported month there is no exported-month call.
    /// </summary>
    public async Task<DateOnly?> ReadEarliestExportedMonthStartAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string employeeId, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(SelectEarliestExportedMonthSql, conn, tx);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct) || reader.IsDBNull(0))
            return null;
        return reader.GetFieldValue<DateOnly>(0);
    }

    /// <summary>
    /// S148 P-27 (N-1 as amended by NR-P12 and NR-P20) — the DATE path for a start date OPEN TOWARDS
    /// THE PAST: set from none to a date, or cleared to none, so every day before
    /// <paramref name="toExclusive"/> (the dated side) changes its employed status. The selection is
    /// <see cref="WriteForSettledYearsAsync"/>'s, run from <see cref="DateOnly.MinValue"/>: the
    /// two-part rule picks exactly the threatened years. It is made whether or not any month is
    /// exported, because settled years are selected independently of exports.
    ///
    /// <para>
    /// What differs is the trigger's <c>EffectiveFrom</c>, which must name a real day ("the earliest
    /// day whose change can alter the flagged period"): the earliest LOOK-FROM day among the selected
    /// settlements. A settlement's look-from day is its accrual window's first day, or 1 January of
    /// its entitlement year when the window cannot be placed (no live reset month for the employee's
    /// agreement and OK version — the selection keeps such a settlement conservatively). 1 January is
    /// a true lower bound, because every accrual window starts in its entitlement year; in that rare
    /// case the day can be up to eleven months early, never meaningless and never <c>0001-01-01</c>.
    /// </para>
    ///
    /// Writes nothing when nothing is selected. Emits <see cref="BackdateWorklistRowCreated"/> per
    /// affected row in the caller's tx. Returns the affected row ids.
    /// </summary>
    public async Task<IReadOnlyList<Guid>> WriteForSettledYearsOpenTowardsThePastAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        string employeeId,
        string triggerKind,
        Guid eventId,
        string actorId,
        DateOnly toExclusive,
        CancellationToken ct)
    {
        // Validated before any read, like the other writers; EffectiveFrom is set from the selection below.
        var trigger = new WorklistTrigger(triggerKind, eventId, toExclusive, actorId);
        ValidateTrigger(trigger);

        var active = await ReadActiveSettlementsAsync(conn, tx, employeeId, ct);
        if (active.Count == 0)
            return Array.Empty<Guid>();

        var subject = await ReadSubjectAsync(conn, tx, employeeId, ct);
        var resetMonthByType = new Dictionary<string, int?>(StringComparer.Ordinal);
        var selected = new List<ActiveSettlement>(active.Count);
        DateOnly? earliestLookFrom = null;

        foreach (var settlement in active)
        {
            if (!await ThreatensSettledYearAsync(
                    conn, tx, subject, settlement, DateOnly.MinValue, toExclusive, resetMonthByType, ct))
                continue;
            selected.Add(settlement);

            var resetMonth = await ResolveResetMonthAsync(
                conn, tx, subject, settlement.EntitlementType, resetMonthByType, ct);
            var lookFrom = resetMonth is { } placed
                ? EntitlementPeriodResolver.ResolveForYear(settlement.EntitlementType, placed, settlement.EntitlementYear).AccrualStart
                : new DateOnly(settlement.EntitlementYear, 1, 1);
            if (earliestLookFrom is null || lookFrom < earliestLookFrom.Value)
                earliestLookFrom = lookFrom;
        }
        if (earliestLookFrom is not { } effectiveFrom)
            return Array.Empty<Guid>();

        return await UpsertAndEmitSettledYearsAsync(
            conn, tx, employeeId, subject, trigger with { EffectiveFrom = effectiveFrom }, selected, ct);
    }

    /// <summary>
    /// S138 / TASK-13810 — the SKIP path, and the more important half of the 2026-09-03 ruling, with the
    /// mechanism of owner ruling S150 Q3 = A (R2).
    ///
    /// <para>
    /// <b>Plain language.</b> The date rule above asks "could this correction have changed what the
    /// settlement froze?". This one answers a question that needs no guessing: the re-derivation
    /// ALREADY rewrote a settled holiday year's bookings to their true days but withheld the change
    /// from the year's counted <c>used</c>, which stays frozen with the settlement; the difference waits
    /// as the balance's pending figure until HR's settlement reversal applies it. A withheld change
    /// that nobody is told about is worse than a false positive — the system would quietly hold back a
    /// change HR believes it made. So every such group gets a row, whatever the dates say, and its
    /// trigger carries the year's stored use (<c>used</c>) and would-be use (<c>used</c> + pending), read
    /// on the caller's transaction after its rewrite (<see cref="StoredWorklistTrigger.StoredUse"/>,
    /// <see cref="StoredWorklistTrigger.WouldBeUse"/>; null when the year has no balance row).
    /// </para>
    ///
    /// <para>
    /// <b>Why both paths are needed.</b> A TODAY-forward fraction change cannot alter anything the
    /// settlement valued, so the date rule (correctly) raises nothing — yet it CAN still hit a
    /// settled year, because absences already booked into the FUTURE fall inside a taking window
    /// that is still open, and those belong to a (type, year) group whose counted use is withheld.
    /// A Skema save into an unsent month of a settled year is the same case. Without this path the
    /// withholding would be silent.
    /// </para>
    ///
    /// <para>
    /// <b>Why this path is UNCONDITIONAL while the date path is CONJOINED.</b> The date path
    /// (<see cref="WriteForSettledYearsAsync"/>) is a PREDICTION — it reasons from dates about what
    /// a correction might have disturbed — so it must be as accurate as we can make it, which took
    /// two conjoined tests (valuation boundary AND window overlap; see
    /// <see cref="BackdateWorklistDerivation.SettledYearThreatened"/>). This path is not a
    /// prediction at all: it is a REPORT of something the code already did. Adding a geometry test
    /// here would mean second-guessing an action that has definitely happened — the re-derivation
    /// withheld this group's counted use — and the only possible outcome of that is to withhold a
    /// correction AND withhold the notice. So this path takes no date test of any kind.
    /// </para>
    ///
    /// <para>
    /// <b>The trigger-kind asymmetry, stated here because this is where the two rules diverge.</b>
    /// Every writer that changes an input of a day's planned hours runs a re-derivation (S150 P-4), so it
    /// can have a withholding to report and uses BOTH paths: a PROFILE correction (part-time fraction or
    /// position), an AGREEMENT_CODE change (the agreement's norm is an input, besides the wage-type key it
    /// moves), an ORGANISATION_TRANSFER (the organisation's local profile), and a configuration write
    /// (<see cref="WorklistTriggerKinds.ConfigPublished"/>). A Skema save uses this path alone (kind
    /// <see cref="WorklistTriggerKinds.SkemaSave"/>). An EMPLOYMENT_CATEGORY change runs none and keeps the
    /// date path alone: category is not an input to the divisor — full-day hours come from
    /// `DailyNormCalculator`, whose inputs are the day's OK version and the dated agreement code,
    /// position, part-time fraction and organisation, and category is not among them. Category selects
    /// <c>role_config_overrides</c> instead, which the norm path does not read.
    /// </para>
    ///
    /// <para>
    /// <b>Tripwire (S138 Step-7a, Reviewer WARNING — this paragraph previously claimed category
    /// corrections revalue, which the endpoint never did).</b> If employment category ever becomes
    /// an input to norm resolution, the profile PUT owes a revaluation for a category-only change
    /// AND owes this path its skipped groups. Today it correctly calls neither.
    /// </para>
    ///
    /// <para>
    /// <b>One row, however many paths hit it.</b> This reuses the SETTLED_YEAR row kind, the same
    /// partial UNIQUE on the open row and the same append-a-trigger upsert, so a year selected by
    /// BOTH paths in one request yields ONE worklist row carrying TWO triggers — two independent
    /// reasons, honestly recorded, not two rows for HR to work twice.
    /// </para>
    /// </summary>
    /// <param name="skipped">
    /// The (entitlement type, entitlement year) groups whose counted use the caller's re-derivation
    /// withheld because an ACTIVE settlement exists. The baseline sequence/state captured on the trigger
    /// is read from that settlement in the caller's transaction; a tuple the stricter selection read
    /// cannot find degrades to a row with no baseline (see the body), never a failed write.
    /// </param>
    public async Task<IReadOnlyList<Guid>> WriteForSkippedSettledYearsAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        string employeeId,
        WorklistTrigger trigger,
        IReadOnlyCollection<(string EntitlementType, int EntitlementYear)> skipped,
        CancellationToken ct)
    {
        ValidateTrigger(trigger);
        ArgumentNullException.ThrowIfNull(skipped);
        if (skipped.Count == 0)
            return Array.Empty<Guid>();

        var subject = await ReadSubjectAsync(conn, tx, employeeId, ct);
        var active = await ReadActiveSettlementsAsync(conn, tx, employeeId, ct);
        var byKey = new Dictionary<(string, int), ActiveSettlement>(active.Count);
        foreach (var settlement in active)
            byKey[(settlement.EntitlementType, settlement.EntitlementYear)] = settlement;

        var selected = new List<ActiveSettlement>(skipped.Count);
        var seen = new HashSet<(string, int)>();
        foreach (var (type, year) in skipped)
        {
            if (!seen.Add((type, year)))
                continue; // the caller may list a group once per changed dimension; one row, one trigger.
            if (!byKey.TryGetValue((type, year), out var settlement))
            {
                // S138 Step-7a (Reviewer WARNING, absorbed) — do NOT throw here.
                //
                // The re-derivation withheld this group's use because IT saw an active settlement, using
                // `VacationSettlementRepository.GetActiveAsync`'s predicate (`state <> 'REVERSED'`).
                // This lookup reads the STRICTER selection predicate (that, AND highest sequence).
                // Today the ADR-033 D5 state machine plus the single-active unique index keep the
                // two aligned, so a disagreement is unreachable through production writes — but the
                // schema permits it, and throwing here would roll the whole transaction back and
                // answer 500, DESTROYING a valid correction because a diagnostic row could not be
                // decorated. That trade is backwards: the correction is the user's work, the row is
                // our note about it.
                //
                // A stricter-than-the-caller lookup must therefore degrade, not fail. Raise the row
                // with no baseline — `reversedSince` then reads as "unknown", which is the honest
                // answer when the settlement state is inconsistent, and a diagnostic list is exactly
                // the right place for an inconsistency to surface.
                selected.Add(new ActiveSettlement(type, year, Sequence: null, SettlementState: null,
                    SettlementBoundaryDate: null));
                continue;
            }
            selected.Add(settlement);
        }

        // S150 R2 (owner Q3 = A): every skipped group is a settled year whose rows the caller rewrote, `used`
        // frozen and the pending figure set; each trigger carries the year's figures as they stand now
        // (PAT-026: the baseline at append), read on the caller's tx after its rewrite.
        var figures = new Dictionary<(string, int), (decimal Stored, decimal WouldBe)>(selected.Count);
        foreach (var settlement in selected)
        {
            await using var cmd = new NpgsqlCommand(SelectBalanceFiguresSql, conn, tx);
            cmd.Parameters.AddWithValue("employeeId", employeeId);
            cmd.Parameters.AddWithValue("entitlementType", settlement.EntitlementType);
            cmd.Parameters.AddWithValue("entitlementYear", settlement.EntitlementYear);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                var used = reader.GetDecimal(0);
                figures[(settlement.EntitlementType, settlement.EntitlementYear)] = (used, used + reader.GetDecimal(1));
            }
        }

        return await UpsertAndEmitSettledYearsAsync(conn, tx, employeeId, subject, trigger, selected, ct, figures);
    }

    /// <summary>The shared tail of both SETTLED_YEAR entry points: one upsert + one event per
    /// selected settlement, in the caller's tx, against the SAME partial UNIQUE (so a year reached
    /// by both paths appends rather than duplicates). <paramref name="figures"/> holds the stored and
    /// would-be use per year on the skip path; the date path passes none.</summary>
    private async Task<IReadOnlyList<Guid>> UpsertAndEmitSettledYearsAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        string employeeId,
        Subject subject,
        WorklistTrigger trigger,
        IReadOnlyList<ActiveSettlement> selected,
        CancellationToken ct,
        IReadOnlyDictionary<(string, int), (decimal Stored, decimal WouldBe)>? figures = null)
    {
        if (selected.Count == 0)
            return Array.Empty<Guid>();

        var appendedAt = _timeProvider.GetUtcNow();
        var ids = new List<Guid>(selected.Count);

        foreach (var settlement in selected)
        {
            (decimal Stored, decimal WouldBe)? yearFigures =
                figures is not null && figures.TryGetValue((settlement.EntitlementType, settlement.EntitlementYear), out var f)
                    ? f
                    : null;
            var stored = new StoredWorklistTrigger(
                Kind: trigger.Kind,
                EventId: trigger.EventId,
                EffectiveFrom: trigger.EffectiveFrom,
                AppendedAt: appendedAt,
                ActorId: trigger.ActorId,
                BaselineContentHash: null,
                BaselineSettlementSequence: settlement.Sequence,
                BaselineSettlementState: settlement.SettlementState,
                StoredUse: yearFigures?.Stored,
                WouldBeUse: yearFigures?.WouldBe);

            var (worklistId, version) = await UpsertSettledYearAsync(
                conn, tx, employeeId, settlement, stored, trigger.ActorId, ct);

            var created = new BackdateWorklistRowCreated
            {
                WorklistId = worklistId,
                EmployeeId = employeeId,
                Kind = WorklistKinds.SettledYear,
                EntitlementType = settlement.EntitlementType,
                EntitlementYear = settlement.EntitlementYear,
                TriggerKind = trigger.Kind,
                TriggerEventId = trigger.EventId,
                TriggerEffectiveFrom = trigger.EffectiveFrom,
                BaselineSettlementSequence = settlement.Sequence,
                BaselineSettlementState = settlement.SettlementState,
                Appended = version > 1,
                RowVersion = version,
                ActorId = trigger.ActorId,
            };
            await EmitAsync(conn, tx, employeeId, subject.PrimaryOrgId, created, _createdAuditMapper, ct);
            ids.Add(worklistId);
        }

        return ids;
    }

    // ── The configuration hand-off (S148 T19) ───────────────────────────────────────────────

    /// <summary>
    /// S148 T19 (Q-2 = (a); refinement A-1, A-4) — the hand-off of a dated configuration write: an
    /// agreement-config publish, a position override's create, edit, activation or deactivation, or
    /// an institution's local-profile write. Called once per write, last in the write's transaction,
    /// after the route has taken the pay-inputs lock (<see cref="PayInputsLock"/>) at its head.
    ///
    /// <para>
    /// <b>Plain language.</b> A configuration dated into the past changes the rules for days payroll
    /// may already have paid, and nothing recalculates by itself (ADR-043 D12; ADR-013). So every
    /// month already sent to payroll, and every settled holiday year, that the write reaches for an
    /// employee it applies to, is listed on HR's worklist under <see cref="WorklistTriggerKinds.ConfigPublished"/>,
    /// pointing at the write's own event. A GlobalAdmin recalculates; a settled year is flagged here and
    /// its settlement is never revalued. The writer's own re-derivation (S150 P-4) rewrites that year's
    /// bookings to their own days and sets its pending figure, with its counted <c>used</c> frozen (owner
    /// Q3 = A); HR's settlement reversal applies the pending figure.
    /// </para>
    ///
    /// <para>
    /// <b>Who and which periods.</b> The REACH is the days from <see cref="ConfigurationChange.AppliesFrom"/>
    /// on which its OK version governs (<see cref="BackdateWorklistDerivation.OkVersionReach"/>). An
    /// employee is listed when the write's dimensions match their dated rows on the same day inside the
    /// reach (<see cref="BackdateWorklistDerivation.MatchingIntervals"/>): the agreement code
    /// (<c>user_agreement_codes</c>); and the position (<c>employee_profiles</c>) for an override, or the
    /// organisation (<c>user_organisations</c>) for a local profile. Each matching interval selects
    /// exported months by <see cref="WriteForExportedMonthsAsync"/>'s rule (a bounded interval widened
    /// to the month that settled its last week, an open-ended one through the employee's latest exported
    /// month, R-5a-80) and threatened settled years by <see cref="WriteForSettledYearsAsync"/>'s date rule.
    /// Every dated write, not only a past-dated one: a write dated today reaches an exported month only when
    /// the current month, or a later one exported ahead of the calendar, is already exported.
    /// </para>
    ///
    /// <para>
    /// <b>Once per (employee, month) and per (employee, year) per write</b> (ruling A8). The upserts
    /// append without de-duplicating, so the selections of one employee's intervals are united first
    /// and each month and year gets one trigger and one event, however many intervals reach it.
    /// </para>
    ///
    /// <para>
    /// <b>The one definition of "in force".</b> The reach and the matching describe the same days the
    /// dated lookups price (<c>AgreementConfigRepository.GetInForceAsync</c>,
    /// <c>PositionOverrideRepository.GetInForceAsync</c>, the local profile's dated read, with
    /// <see cref="OkVersionResolver"/> for the OK version): the write is in force from its date
    /// because a new version is never dated before its predecessor. One asymmetry over-lists, never
    /// under-lists: payroll applies a local profile only on a day with an employment record, while the
    /// organisation match here needs none.
    /// </para>
    ///
    /// <para>
    /// <b>One connection.</b> Every read and write runs on the caller's <paramref name="conn"/>/<paramref name="tx"/>,
    /// after the pay-inputs lock, so a recording that committed while the write waited is seen (PAT-015:
    /// the caller's transaction is READ COMMITTED). It opens no other connection and takes no advisory lock.
    /// </para>
    /// </summary>
    /// <param name="eventId">The write's own event (the trigger's causal link).</param>
    /// <param name="actorId">Who made the write.</param>
    /// <returns>The affected row ids (new or appended): per employee in id order, the exported months
    /// in month order, then the settled years.</returns>
    public async Task<IReadOnlyList<Guid>> WriteForConfigurationChangeAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        ConfigurationChange change,
        Guid eventId,
        string actorId,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (change.PositionCode is not null && change.OrgId is not null)
            throw new ArgumentException("A configuration write has a position or an organisation, never both.", nameof(change));

        // EffectiveFrom is the write's own date on every row it lands (ruling A7).
        var trigger = new WorklistTrigger(WorklistTriggerKinds.ConfigPublished, eventId, change.AppliesFrom, actorId);
        ValidateTrigger(trigger);

        var ids = new List<Guid>();
        foreach (var (employeeId, intervals) in await GetCoveredEmployeesAsync(conn, tx, change, ct))
        {
            // Exported months: the union of every interval's selection, one row each (A8).
            var exports = new SortedDictionary<(int Year, int Month), ExportedMonth>();
            foreach (var (from, toExclusive) in intervals)
            {
                foreach (var export in await SelectExportedMonthsAsync(conn, tx, employeeId, from, toExclusive, ct))
                    exports.TryAdd((export.Year, export.Month), export);
            }
            ids.AddRange(await UpsertAndEmitExportedMonthsAsync(
                conn, tx, employeeId, trigger, exports.Values.ToList(), ct));

            // Settled years: each ACTIVE settlement any interval threatens, once (A8). Flag only.
            var active = await ReadActiveSettlementsAsync(conn, tx, employeeId, ct);
            if (active.Count == 0)
                continue;
            var subject = await ReadSubjectAsync(conn, tx, employeeId, ct);
            var resetMonthByType = new Dictionary<string, int?>(StringComparer.Ordinal);
            var selected = new List<ActiveSettlement>(active.Count);
            foreach (var settlement in active)
            {
                foreach (var (from, toExclusive) in intervals)
                {
                    if (await ThreatensSettledYearAsync(conn, tx, subject, settlement, from, toExclusive, resetMonthByType, ct))
                    {
                        selected.Add(settlement);
                        break;
                    }
                }
            }
            ids.AddRange(await UpsertAndEmitSettledYearsAsync(conn, tx, employeeId, subject, trigger, selected, ct));
        }

        return ids;
    }

    /// <summary>
    /// S150 R22 — the employees a dated configuration write COVERS, each with the stretches of the write's
    /// reach on which their dated rows match it: the one matching <see cref="WriteForConfigurationChangeAsync"/>
    /// lists by (it calls this), so the employees a re-deriving writer locks and the employees whose paid
    /// months and settled years the worklist names cannot differ (Block C's affected set, R17). The reach is
    /// <see cref="BackdateWorklistDerivation.OkVersionReach"/>; an employee is covered when the agreement code
    /// (<c>user_agreement_codes</c>) and, for an override, the position (<c>employee_profiles</c>) or, for a
    /// local profile, the organisation (<c>user_organisations</c>) carry the write's values on the same day
    /// inside it (<see cref="BackdateWorklistDerivation.MatchingIntervals"/>), with or without registrations.
    /// No <c>is_active</c> filter: a leaver's paid months can be stale too.
    ///
    /// <para>Read on the caller's <paramref name="conn"/>/<paramref name="tx"/> and nothing else: it takes no
    /// lock and opens no connection. A re-deriving writer reads it under the pay-inputs lock, before its
    /// employee locks (Block C); user creation takes the pay-inputs lock too (R23), so the set cannot grow
    /// under it. Employees come back in ordinal id order, each interval half-open
    /// <c>[From, ToExclusive)</c> (null = open).</para>
    /// </summary>
    public async Task<IReadOnlyList<CoveredEmployee>> GetCoveredEmployeesAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        ConfigurationChange change,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (change.PositionCode is not null && change.OrgId is not null)
            throw new ArgumentException("A configuration write has a position or an organisation, never both.", nameof(change));

        if (BackdateWorklistDerivation.OkVersionReach(change.OkVersion, change.AppliesFrom) is not { } reach)
            return Array.Empty<CoveredEmployee>();

        Dictionary<string, List<(DateOnly From, DateOnly? ToExclusive)>> agreementRows;
        await using (var cmd = new NpgsqlCommand(SelectAgreementCodeRowsInReachSql, conn, tx))
            agreementRows = await ReadRowsInReachAsync(cmd, change.AgreementCode, reach, ct);
        if (agreementRows.Count == 0)
            return Array.Empty<CoveredEmployee>();

        Dictionary<string, List<(DateOnly From, DateOnly? ToExclusive)>>? secondRows = null;
        if (change.PositionCode is { } positionCode)
        {
            await using var cmd = new NpgsqlCommand(SelectPositionRowsInReachSql, conn, tx);
            secondRows = await ReadRowsInReachAsync(cmd, positionCode, reach, ct);
        }
        else if (change.OrgId is { } orgId)
        {
            await using var cmd = new NpgsqlCommand(SelectOrganisationRowsInReachSql, conn, tx);
            secondRows = await ReadRowsInReachAsync(cmd, orgId, reach, ct);
        }

        var covered = new List<CoveredEmployee>();
        foreach (var (employeeId, rows) in agreementRows.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            IEnumerable<(DateOnly From, DateOnly? ToExclusive)>? second = null;
            if (secondRows is not null)
            {
                if (!secondRows.TryGetValue(employeeId, out var employeeSecondRows))
                    continue;
                second = employeeSecondRows;
            }

            var intervals = BackdateWorklistDerivation.MatchingIntervals(reach, rows, second);
            if (intervals.Count > 0)
                covered.Add(new CoveredEmployee(employeeId, intervals));
        }

        return covered;
    }

    /// <summary>
    /// Runs one of the configuration hand-off's dimension reads (<paramref name="cmd"/>, built on the
    /// caller's tx from one of the three literal statements): the rows carrying <paramref name="value"/>
    /// that overlap <paramref name="reach"/>, grouped by employee, each as its half-open
    /// <c>[effective_from, effective_to)</c>.
    /// </summary>
    private static async Task<Dictionary<string, List<(DateOnly From, DateOnly? ToExclusive)>>> ReadRowsInReachAsync(
        NpgsqlCommand cmd, string value, (DateOnly From, DateOnly? ToExclusive) reach, CancellationToken ct)
    {
        cmd.Parameters.Add(new NpgsqlParameter("value", NpgsqlDbType.Text) { Value = value });
        cmd.Parameters.Add(new NpgsqlParameter("reachStart", NpgsqlDbType.Date) { Value = reach.From });
        cmd.Parameters.Add(new NpgsqlParameter("reachEnd", NpgsqlDbType.Date)
        {
            Value = reach.ToExclusive is { } end ? end : DBNull.Value,
        });

        var byEmployee = new Dictionary<string, List<(DateOnly From, DateOnly? ToExclusive)>>(StringComparer.Ordinal);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var employeeId = reader.GetString(0);
            if (!byEmployee.TryGetValue(employeeId, out var rows))
            {
                rows = new List<(DateOnly From, DateOnly? ToExclusive)>();
                byEmployee[employeeId] = rows;
            }
            rows.Add((reader.GetFieldValue<DateOnly>(1), reader.IsDBNull(2) ? null : reader.GetFieldValue<DateOnly>(2)));
        }
        return byEmployee;
    }

    // ── The customary-day hand-off (S150 P-9) ───────────────────────────────────────────────

    /// <summary>
    /// S150 P-9 — the hand-off of a customary-day write (create, withdraw, reinstate, void): the date path. Called once
    /// per write, last in the write's transaction, after the route has taken the pay-inputs lock
    /// (<see cref="PayInputsLock"/>) at its head, the <c>employee-</c> lock of every covered employee, and re-derived
    /// their quota use (S150 W2d-15).
    ///
    /// <para>
    /// <b>Plain language.</b> A customary day (24 December off, say) changes what that day is worth, and pay does not
    /// recalculate by itself (ADR-013). So every month already sent to payroll, and every settled holiday year, that
    /// holds a day on which the write changes an employee's custom is listed on HR's worklist under
    /// <see cref="WorklistTriggerKinds.CustomaryDayChange"/>, pointing at the write's own event. The write has already
    /// re-derived the bookings of those days; a settled year whose counted use that withheld got its skip-path report
    /// (<see cref="WriteForSkippedSettledYearsAsync"/>), and this date path then appends its own trigger to the same row
    /// when a changed day threatens the settlement, so such a year carries two triggers of this write (QUAL-289).
    /// </para>
    ///
    /// <para>
    /// <b>Which days, who, which periods.</b> The REACH is the custom's own days inside the write's stretch
    /// (<see cref="BackdateWorklistDerivation.CustomaryDayDays"/>), never the whole stretch: a recurring 24 December
    /// reaches one day a year. The employees are <paramref name="covered"/>, the caller's
    /// <see cref="GetCoveredEmployeesAsync(NpgsqlConnection, NpgsqlTransaction, CustomaryDayReach, CancellationToken)"/>, the
    /// set it locked (R22). A reached day of an employee's matching stretches counts only when
    /// <paramref name="changesDay"/> says the write changes that employee's custom on it (S150 W2d-6: the written custom is
    /// the one the precedence picks for the employee's agreement that day, and the employee is employed; an undecidable day
    /// counts); the caller's re-derivation reads the same answer, so the bookings rewritten and the periods listed are one
    /// set. Each such day selects exported months by <see cref="WriteForExportedMonthsAsync"/>'s rule for that one day
    /// (widened to the month that settled its week, S145 R5(a)) and threatened settled years by
    /// <see cref="WriteForSettledYearsAsync"/>'s date rule for that one day. The days examined are bounded without
    /// changing the answer: for exported months, from the Monday of the employee's earliest exported month's opening week
    /// (an earlier day's week ends before any exported month starts) to the last day of the employee's latest exported
    /// month (a later day's own month starts after every exported month, and a day never selects a month before its own).
    /// No clock bounds them: a month can be exported before it begins (R-5a-80). For a settled year, inside
    /// <see cref="BackdateWorklistDerivation.SettledYearSpan"/>.
    /// </para>
    ///
    /// <para>
    /// <b>Set-based reads</b> (performance finding F14). Every covered employee's export records, active settlements and
    /// subject are read in one statement each, and the month selection runs on the records in hand; the reset months are
    /// read once per (agreement, OK version, type) for the whole write. Per employee, only a listed period costs more: its
    /// upsert and event, and one subject read for the exported months (<see cref="UpsertAndEmitExportedMonthsAsync"/>).
    /// </para>
    ///
    /// <para>
    /// <b>Once per (employee, month) and per (employee, year) per write</b> (ruling A8), however many days reach
    /// it. <see cref="WorklistTrigger.EffectiveFrom"/> is the write's first reached day on every row (as ruling A7
    /// for a configuration write). A reach that holds no day (a single date before the stretch) lists nothing.
    /// </para>
    ///
    /// <para>
    /// <b>Row order.</b> Per employee, in the canonical order of <see cref="WorklistRowOrder"/> (ruling R-5a-72): the
    /// exported months by (year, month), then the settled years by entitlement type (ordinal comparison) then year. The
    /// caller holds the employee's <c>employee-</c> lock, which a Skema save also takes, so the two no longer meet on these
    /// rows (R-5a-85); the one order stays as a second safeguard. The settlement read's <c>ORDER BY</c> follows the
    /// database collation, so the settled years are sorted here, in C#.
    /// </para>
    ///
    /// <para>
    /// <b>One connection.</b> Every read and write runs on the caller's <paramref name="conn"/>/<paramref name="tx"/>,
    /// after the pay-inputs lock (PAT-015: the caller's transaction is READ COMMITTED). It opens no other connection
    /// and takes no advisory lock.
    /// </para>
    /// </summary>
    /// <param name="covered">The employees the write covers, with their matching stretches (the caller's lock set).</param>
    /// <param name="changesDay">Whether the write changes the employee's custom on the day; asked only of reached days in
    /// the employee's matching stretches. Pure and in memory: the caller decides from what it read under its locks.</param>
    /// <param name="eventId">The write's own <c>CustomaryDayChanged</c> (the trigger's causal link).</param>
    /// <param name="actorId">Who made the write.</param>
    /// <returns>The affected row ids (new or appended): per employee in <paramref name="covered"/>'s order, the exported
    /// months in month order, then the settled years in <see cref="WorklistRowOrder.SettledYears"/> order.</returns>
    public async Task<IReadOnlyList<Guid>> WriteForCustomaryDayChangeAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        CustomaryDayReach reach,
        IReadOnlyList<CoveredEmployee> covered,
        Func<string, DateOnly, bool> changesDay,
        Guid eventId,
        string actorId,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(reach);
        ArgumentNullException.ThrowIfNull(covered);
        ArgumentNullException.ThrowIfNull(changesDay);

        var firstDay = BackdateWorklistDerivation.CustomaryDayDays(reach, reach.From, reach.ToExclusive).Take(1).ToList();
        if (firstDay.Count == 0 || covered.Count == 0)
            return Array.Empty<Guid>();
        var trigger = new WorklistTrigger(WorklistTriggerKinds.CustomaryDayChange, eventId, firstDay[0], actorId);
        ValidateTrigger(trigger);

        var employeeIds = covered.Select(c => c.EmployeeId).ToArray();
        var exportsByEmployee = await ReadExportedMonthsOfAsync(conn, tx, employeeIds, ct);
        var settlementsByEmployee = await ReadActiveSettlementsOfAsync(conn, tx, employeeIds, ct);
        var subjects = settlementsByEmployee.Count == 0
            ? new Dictionary<string, Subject>(StringComparer.Ordinal)
            : await ReadSubjectsOfAsync(conn, tx, settlementsByEmployee.Keys.ToArray(), ct);
        // ResolveResetMonthAsync caches per type for one subject's (agreement, OK version); one cache per such pair
        // serves every employee who shares it.
        var resetMonthsBySubject = new Dictionary<(string AgreementCode, string OkVersion), Dictionary<string, int?>>();

        var ids = new List<Guid>();
        foreach (var (employeeId, intervals) in covered)
        {
            bool Changes(DateOnly day) => changesDay(employeeId, day);

            // Exported months: each changed day's own selection, united so each month gets one trigger (A8).
            var exports = new SortedDictionary<(int Year, int Month), ExportedMonth>();
            if (exportsByEmployee.TryGetValue(employeeId, out var employeeExports))
            {
                // A day selects its own month and the month that settled its week (R5(a)), so the first day that
                // can select one is the Monday of the earliest exported month's opening week, and the last is the
                // latest exported month's last day. The records are in (year, month) order.
                var firstExamined = WeeklyContext.WeekStart(MonthStart(employeeExports[0]));
                var examinedUntil = FirstDayOfNextMonth(MonthStart(employeeExports[^1]));
                foreach (var (from, toExclusive) in intervals)
                {
                    foreach (var day in BackdateWorklistDerivation.CustomaryDayDays(
                                 reach, Later(from, firstExamined), Earlier(toExclusive, examinedUntil)))
                    {
                        if (!Changes(day))
                            continue;
                        foreach (var export in ExportedMonthsSelectedBy(employeeExports, day).Where(e => e.Year == day.Year && e.Month == day.Month))
                            exports.TryAdd((export.Year, export.Month), export);
                    }
                }
            }
            ids.AddRange(await UpsertAndEmitExportedMonthsAsync(
                conn, tx, employeeId, trigger, exports.Values.ToList(), ct));

            // Settled years: each ACTIVE settlement a changed day threatens, once (A8). The date path.
            if (!settlementsByEmployee.TryGetValue(employeeId, out var active))
                continue;
            var subject = subjects.TryGetValue(employeeId, out var read)
                ? read
                // Fail-loud, as ReadSubjectAsync: a covered employee without a users row is a caller bug.
                : throw new InvalidOperationException(
                    $"Backdate worklist: no users row for employee '{employeeId}' — cannot resolve the audit target org.");
            if (!resetMonthsBySubject.TryGetValue((subject.AgreementCode, subject.OkVersion), out var resetMonthByType))
            {
                resetMonthByType = new Dictionary<string, int?>(StringComparer.Ordinal);
                resetMonthsBySubject[(subject.AgreementCode, subject.OkVersion)] = resetMonthByType;
            }
            var selected = new List<ActiveSettlement>(active.Count);
            foreach (var settlement in active)
            {
                if (await CustomaryDayThreatensSettledYearAsync(
                        conn, tx, subject, settlement, reach, intervals, Changes, resetMonthByType, ct))
                    selected.Add(settlement);
            }
            // The canonical row order (WorklistRowOrder, R-5a-72), sorted in C#, never by the collation.
            var ordered = selected
                .OrderBy(s => (s.EntitlementType, s.EntitlementYear), WorklistRowOrder.SettledYears)
                .ToList();
            ids.AddRange(await UpsertAndEmitSettledYearsAsync(conn, tx, employeeId, subject, trigger, ordered, ct));
        }

        return ids;
    }

    /// <summary>
    /// S150 P-9, R22 — the employees a customary-day write COVERS, beside the configuration overload: the set the
    /// customs writer locks and re-derives (Block C's affected set, R17), and the one it hands to
    /// <see cref="WriteForCustomaryDayChangeAsync"/>, which lists by it. An employee is covered when they belonged to the
    /// custom's organisation (<c>user_organisations</c>) and, for a custom narrowed to one agreement, carried that
    /// agreement code (<c>user_agreement_codes</c>), on the same day, on at least one day of the reach
    /// (<see cref="BackdateWorklistDerivation.CustomaryDayDays"/>), with or without registrations. Membership is
    /// the exact organisation, as for a local profile. No <c>is_active</c> filter: a leaver's paid months can be
    /// stale too.
    ///
    /// <para>Each employee comes back with the stretches of the write's <c>[From, ToExclusive)</c> on which their rows
    /// match (<see cref="BackdateWorklistDerivation.MatchingIntervals"/>, the organisation rows in the second
    /// dimension's place when there is an agreement scope and in the first when there is none); at least one
    /// holds a custom day. Read on the caller's <paramref name="conn"/>/<paramref name="tx"/> and nothing else: it
    /// takes no lock and opens no connection. Employees come back in ordinal id order.</para>
    /// </summary>
    public async Task<IReadOnlyList<CoveredEmployee>> GetCoveredEmployeesAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        CustomaryDayReach reach,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(reach);
        var stretch = (reach.From, reach.ToExclusive);

        Dictionary<string, List<(DateOnly From, DateOnly? ToExclusive)>> organisationRows;
        await using (var cmd = new NpgsqlCommand(SelectOrganisationRowsInReachSql, conn, tx))
            organisationRows = await ReadRowsInReachAsync(cmd, reach.OrgId, stretch, ct);
        if (organisationRows.Count == 0)
            return Array.Empty<CoveredEmployee>();

        Dictionary<string, List<(DateOnly From, DateOnly? ToExclusive)>>? agreementRows = null;
        if (reach.AgreementCode is { } agreementCode)
        {
            await using var cmd = new NpgsqlCommand(SelectAgreementCodeRowsInReachSql, conn, tx);
            agreementRows = await ReadRowsInReachAsync(cmd, agreementCode, stretch, ct);
        }

        var covered = new List<CoveredEmployee>();
        foreach (var (employeeId, rows) in organisationRows.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            IReadOnlyList<(DateOnly From, DateOnly? ToExclusive)> intervals;
            if (agreementRows is null)
                intervals = BackdateWorklistDerivation.MatchingIntervals(stretch, rows, secondDimensionRows: null);
            else if (agreementRows.TryGetValue(employeeId, out var codeRows))
                intervals = BackdateWorklistDerivation.MatchingIntervals(stretch, codeRows, rows);
            else
                continue;

            if (intervals.Any(i => BackdateWorklistDerivation.CustomaryDayDays(reach, i.From, i.ToExclusive).Any()))
                covered.Add(new CoveredEmployee(employeeId, intervals));
        }

        return covered;
    }

    /// <summary>
    /// The settled-year date rule for a customary-day write: true when one of the custom's days in the employee's
    /// matching stretches, inside the year's <see cref="BackdateWorklistDerivation.SettledYearSpan"/>, on which the write
    /// changes the employee's custom (<paramref name="changes"/>, S150 W2d-6), threatens the settlement as a one-day
    /// correction (<see cref="ThreatensSettledYearAsync"/>).
    /// </summary>
    private static async Task<bool> CustomaryDayThreatensSettledYearAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Subject subject, ActiveSettlement settlement, CustomaryDayReach reach,
        IReadOnlyList<(DateOnly From, DateOnly? ToExclusive)> intervals, Func<DateOnly, bool> changes,
        Dictionary<string, int?> resetMonthByType, CancellationToken ct)
    {
        var span = BackdateWorklistDerivation.SettledYearSpan(settlement.EntitlementType, settlement.EntitlementYear);
        foreach (var (from, toExclusive) in intervals)
        {
            foreach (var day in BackdateWorklistDerivation.CustomaryDayDays(
                         reach, Later(from, span.From), Earlier(toExclusive, span.ToExclusive)))
            {
                if (changes(day)
                    && await ThreatensSettledYearAsync(conn, tx, subject, settlement, day, day.AddDays(1), resetMonthByType, ct))
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// <see cref="SelectExportedMonthsAsync"/>'s selection for the one-day interval <c>[day, day + 1)</c>, on one employee's
    /// export records in hand: the months whose first day lies in <c>[the first of the day's month, the Monday after the
    /// day's week)</c> (<see cref="BackdateWorklistDerivation.SettlingMondayAfter"/>, S145 R5(a)).
    /// </summary>
    private static IEnumerable<ExportedMonth> ExportedMonthsSelectedBy(IReadOnlyList<ExportedMonth> exports, DateOnly day)
    {
        var lo = new DateOnly(day.Year, day.Month, 1);
        var hi = BackdateWorklistDerivation.SettlingMondayAfter(day.AddDays(1));
        return exports.Where(e => MonthStart(e) >= lo && MonthStart(e) < hi);
    }

    private static DateOnly MonthStart(ExportedMonth export) => new(export.Year, export.Month, 1);

    private static DateOnly Later(DateOnly a, DateOnly b) => a > b ? a : b;

    /// <summary>The earlier of an end that may be open (null) and a finite one.</summary>
    private static DateOnly Earlier(DateOnly? a, DateOnly b) => a is { } end && end < b ? end : b;

    // ── The HR-facts hand-off (S150 P-9, R2) ────────────────────────────────────────────────

    /// <summary>
    /// S150 P-9 (R2) — the hand-off of an HR-facts write (create, in-place update, supersede, void, replace). Called
    /// once per write, last in the write's transaction, after the route has taken the pay-inputs lock
    /// (<see cref="PayInputsLock"/>) at its head and the person's facts rows after it.
    ///
    /// <para>
    /// <b>Plain language.</b> Whether a person is on the flex scheme is a dated pay input, and nothing recalculates by
    /// itself (ADR-013). So every month of the person's already sent to payroll, from one day before the earliest day
    /// the write changed the person's resolved membership on, is listed on HR's worklist under
    /// <see cref="WorklistTriggerKinds.HrFactsChange"/>, pointing at the write's own <c>EmployeeHrFactsChanged</c>.
    /// The reach's first day is <see cref="BackdateWorklistDerivation.HrFactsReachStart"/>, comparing
    /// <paramref name="before"/> (the ACTIVE rows the write locked) with <paramref name="after"/> (the ACTIVE rows read
    /// again after the write, on the same transaction); it is also the trigger's
    /// <see cref="WorklistTrigger.EffectiveFrom"/>. No changed day, nothing listed.
    /// </para>
    ///
    /// <para>
    /// <b>Which months.</b> Open-ended, by <see cref="WriteForExportedMonthsAsync"/>'s rule: every exported month from
    /// the reach's month on, with no upper bound and no clock, because every later flex-ledger month chains the changed
    /// one and a month can be exported before it begins (R-5a-80). Exported months only: membership is not quota
    /// allocation, so no settled year is listed (R-D12). One trigger per month per write (ruling A8): the person has
    /// one export record per month. The rows are upserted in (year, month) order, the selection's <c>ORDER BY</c>,
    /// the canonical order's EXPORTED_MONTH arm (<see cref="WorklistRowOrder"/>, R-5a-72).
    /// </para>
    ///
    /// <para>
    /// <b>One connection.</b> Every read and write runs on the caller's <paramref name="conn"/>/<paramref name="tx"/>
    /// (PAT-015: the caller's transaction is READ COMMITTED). It opens no other connection and takes no lock of its own.
    /// </para>
    /// </summary>
    /// <param name="eventId">The write's own <c>EmployeeHrFactsChanged</c> (the trigger's causal link).</param>
    /// <param name="actorId">Who made the write.</param>
    /// <returns>The affected row ids (new or appended), in month order.</returns>
    public async Task<IReadOnlyList<Guid>> WriteForHrFactsChangeAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        string employeeId,
        IReadOnlyList<EmployeeHrFactsRow> before,
        IReadOnlyList<EmployeeHrFactsRow> after,
        Guid eventId,
        string actorId,
        CancellationToken ct)
    {
        if (BackdateWorklistDerivation.HrFactsReachStart(before, after) is not { } from)
            return Array.Empty<Guid>();

        var trigger = new WorklistTrigger(WorklistTriggerKinds.HrFactsChange, eventId, from, actorId);
        return await WriteForExportedMonthsAsync(conn, tx, employeeId, trigger, from, toExclusive: null, ct);
    }

    // ── The flex-cap exception hand-off (ADR-043 D6, HRP-029) ───────────────────────────────

    /// <summary>
    /// The hand-off of a flex-cap exception's grant or revoke. Called once per write, last in the write's transaction,
    /// after the route has taken the pay-inputs lock (<see cref="PayInputsLock"/>) at its head.
    ///
    /// <para>
    /// <b>Plain language.</b> An exception decides whether the month-end cap test of (<paramref name="year"/>,
    /// <paramref name="month"/>) removes the hours above the plus cap, so it can change that month's flex closing, and
    /// every later month opens on it. Nothing recalculates by itself (ADR-013), so every month of the person's already
    /// sent to payroll, from the exception's month on, open-ended, is listed on HR's worklist under
    /// <see cref="WorklistTriggerKinds.FlexCapExceptionChange"/>, pointing at the write's own
    /// <c>FlexCapExceptionChanged</c>. The trigger's <see cref="WorklistTrigger.EffectiveFrom"/> is the month's first day.
    /// Exported months only, by <see cref="WriteForExportedMonthsAsync"/>'s open-ended rule (R-5a-80): an exception is
    /// not quota allocation, so no settled year is listed.
    /// </para>
    ///
    /// <para>
    /// <b>One connection.</b> Every read and write runs on the caller's <paramref name="conn"/>/<paramref name="tx"/>
    /// (PAT-015: the caller's transaction is READ COMMITTED). It opens no other connection and takes no lock of its own.
    /// </para>
    /// </summary>
    /// <param name="eventId">The write's own <c>FlexCapExceptionChanged</c> (the trigger's causal link).</param>
    /// <param name="actorId">Who made the write.</param>
    /// <returns>The affected row ids (new or appended), in month order.</returns>
    public async Task<IReadOnlyList<Guid>> WriteForFlexCapExceptionChangeAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        string employeeId,
        int year,
        int month,
        Guid eventId,
        string actorId,
        CancellationToken ct)
    {
        var from = new DateOnly(year, month, 1);
        var trigger = new WorklistTrigger(WorklistTriggerKinds.FlexCapExceptionChange, eventId, from, actorId);
        return await WriteForExportedMonthsAsync(conn, tx, employeeId, trigger, from, toExclusive: null, ct);
    }

    // ── Reads (self-managed connection) ─────────────────────────────────────────────────────

    /// <summary>The employee's OPEN rows (with current state), oldest first, then by the PERIOD the row concerns.</summary>
    public Task<IReadOnlyList<HrBackdateWorklistRow>> GetOpenAsync(string employeeId, CancellationToken ct = default) =>
        QueryAsync(employeeId, openOnly: true, accessibleOrgIds: null, worklistId: null, ct);

    /// <summary>The employee's rows, open AND resolved (with current state), oldest first, then by the PERIOD the row concerns.</summary>
    public Task<IReadOnlyList<HrBackdateWorklistRow>> GetAllAsync(string employeeId, CancellationToken ct = default) =>
        QueryAsync(employeeId, openOnly: false, accessibleOrgIds: null, worklistId: null, ct);

    /// <summary>
    /// OPEN rows of every employee whose <c>users.primary_org_id</c> is in
    /// <paramref name="accessibleOrgIds"/> — the actor's HR-floored accessible-org set from
    /// <c>OrgScopeValidator.GetAccessibleOrgsAsync(actor, LocalHR)</c>: <c>null</c> = unrestricted
    /// (GlobalAdmin), an EMPTY set = nothing (the endpoint 403s before reaching here).
    /// </summary>
    public Task<IReadOnlyList<HrBackdateWorklistRow>> GetOpenForOrgSubtreeAsync(
        IReadOnlyCollection<string>? accessibleOrgIds, CancellationToken ct = default) =>
        QueryAsync(employeeId: null, openOnly: true, accessibleOrgIds, worklistId: null, ct);

    /// <summary>Open AND resolved rows over the accessible-org set (see <see cref="GetOpenForOrgSubtreeAsync"/>).</summary>
    public Task<IReadOnlyList<HrBackdateWorklistRow>> GetAllForOrgSubtreeAsync(
        IReadOnlyCollection<string>? accessibleOrgIds, CancellationToken ct = default) =>
        QueryAsync(employeeId: null, openOnly: false, accessibleOrgIds, worklistId: null, ct);

    /// <summary>One row by id (open or resolved) with its version — the resolve endpoint's pre-read; null when absent.</summary>
    public async Task<HrBackdateWorklistRow?> GetByIdWithVersionAsync(Guid worklistId, CancellationToken ct = default)
    {
        var rows = await QueryAsync(employeeId: null, openOnly: false, accessibleOrgIds: null, worklistId, ct);
        return rows.Count == 0 ? null : rows[0];
    }

    // ── Resolve (in-tx) ─────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Records HR's resolution on an OPEN row under the ADR-019 D2 precondition: locks the row,
    /// compares <paramref name="expectedVersion"/> (throws <see cref="OptimisticConcurrencyException"/>
    /// on a stale token, <see cref="KeyNotFoundException"/> when the id is unknown,
    /// <see cref="BackdateWorklistAlreadyResolvedException"/> when already resolved), derives the
    /// block set from the locked snapshot (S144 — throws <see cref="BackdateWorklistRecalcBlockedException"/>,
    /// before any write, when <paramref name="resolution"/> is RECALCULATED and the set is non-empty),
    /// writes <c>resolved_at/by/resolution/reason</c> + the stamp <c>resolution_blocked_by</c>
    /// (for EVERY verb — RECALCULATED, DISMISSED, HANDLED_MANUALLY) + bumps <c>version</c>, and emits
    /// <see cref="BackdateWorklistRowResolved"/> (+ its ADR-026 row) in the caller's tx. The event
    /// is the audit record of the resolution (no <c>*_audit</c> table by design).
    /// </summary>
    public async Task<WorklistResolveResult> ResolveAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        Guid worklistId,
        long expectedVersion,
        string resolution,
        string reason,
        WorklistActor actor,
        CancellationToken ct)
    {
        if (!WorklistResolutions.IsKnown(resolution))
            throw new ArgumentOutOfRangeException(nameof(resolution), resolution,
                $"Resolution must be {WorklistResolutions.Recalculated}, {WorklistResolutions.Dismissed} "
                + $"or {WorklistResolutions.HandledManually}.");

        var locked = await LockRowAsync(conn, tx, worklistId, ct)
            ?? throw new KeyNotFoundException($"Backdate worklist row {worklistId} not found.");

        if (locked.ResolvedAt is not null)
            throw new BackdateWorklistAlreadyResolvedException(worklistId);

        if (locked.Version != expectedVersion)
        {
            throw new OptimisticConcurrencyException(
                $"Backdate worklist row {worklistId}: expected version {expectedVersion}, actual {locked.Version}.",
                expectedVersion, locked.Version);
        }

        // S144 — the block, derived from the LOCKED snapshot by the same function the read path
        // uses. Deliberately AFTER the version guard: a stale token means the caller holds an
        // outdated row, so they get 412 (re-read) rather than a verdict about data they no longer
        // see. RECALCULATED on a blocked row is refused before any write or emission; every other
        // verb (DISMISSED included) proceeds and records the set that was in force.
        var blockedBy = BackdateWorklistDerivation.RecalcBlockedBy(locked.Kind, locked.Year, locked.Month, locked.Triggers);
        if (string.Equals(resolution, WorklistResolutions.Recalculated, StringComparison.Ordinal) && blockedBy.Count > 0)
            throw new BackdateWorklistRecalcBlockedException(worklistId, blockedBy);

        var (resolvedAt, newVersion) = await UpdateResolvedAsync(
            conn, tx, worklistId, expectedVersion, resolution, reason, blockedBy, actor.ActorId, ct);

        var subject = await ReadSubjectAsync(conn, tx, locked.EmployeeId, ct);

        var resolved = new BackdateWorklistRowResolved
        {
            WorklistId = worklistId,
            EmployeeId = locked.EmployeeId,
            Kind = locked.Kind,
            Year = locked.Year,
            Month = locked.Month,
            ExportId = locked.ExportId,
            EntitlementType = locked.EntitlementType,
            EntitlementYear = locked.EntitlementYear,
            Resolution = resolution,
            Reason = reason,
            TriggerCount = locked.TriggerCount,
            BlockedBy = blockedBy,
            VersionBefore = locked.Version,
            VersionAfter = newVersion,
            ActorId = actor.ActorId,
            ActorRole = actor.ActorRole,
            CorrelationId = actor.CorrelationId,
        };
        await EmitAsync(conn, tx, locked.EmployeeId, subject.PrimaryOrgId, resolved, _resolvedAuditMapper, ct);

        return new WorklistResolveResult(worklistId, locked.EmployeeId, resolution, resolvedAt, locked.Version, newVersion, blockedBy);
    }

    // ── internals ───────────────────────────────────────────────────────────────────────────

    private sealed record ExportedMonth(Guid ExportId, int Year, int Month, string ContentHash);

    /// <summary>
    /// The ACTIVE settlement of one (type, year) tuple, as the worklist sees it. <c>SettlementBoundaryDate</c> is the
    /// valuation boundary — the last day it counted — read out of its immutable snapshot; <c>null</c> when the snapshot carries
    /// no usable value (⇒ the date predicate flags conservatively). <paramref name="Sequence"/> and
    /// <paramref name="SettlementState"/> are nullable ONLY for the degraded shape S138 Step-7a
    /// introduced: the skip path is told a group was withheld but this repository's stricter
    /// selection predicate cannot see the row (an inconsistent settlement state the schema permits
    /// and the state machine forbids). The row is still raised — with no baseline, so
    /// <c>reversedSince</c> reads "unknown" — rather than throwing away the caller's correction.
    /// </summary>
    private sealed record ActiveSettlement(
        string EntitlementType, int EntitlementYear, int? Sequence, string? SettlementState, DateOnly? SettlementBoundaryDate);

    private sealed record Subject(string PrimaryOrgId, string AgreementCode, string OkVersion);

    private sealed record LockedRow(
        string EmployeeId, string Kind, int? Year, int? Month, Guid? ExportId,
        string? EntitlementType, int? EntitlementYear, int TriggerCount,
        IReadOnlyList<StoredWorklistTrigger> Triggers, DateTimeOffset? ResolvedAt, long Version);

    private static void ValidateTrigger(WorklistTrigger trigger)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        if (!WorklistTriggerKinds.IsKnown(trigger.Kind))
            throw new ArgumentOutOfRangeException(nameof(trigger), trigger.Kind, "Unknown worklist trigger kind.");
        if (string.IsNullOrWhiteSpace(trigger.ActorId))
            throw new ArgumentException("Worklist trigger requires an actor id.", nameof(trigger));
    }

    private static DateOnly FirstDayOfNextMonth(DateOnly date) =>
        new DateOnly(date.Year, date.Month, 1).AddMonths(1);

    private static async Task<IReadOnlyList<ExportedMonth>> ReadExportedMonthsAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string employeeId, DateOnly lo, DateOnly hi, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(SelectExportedMonthsSql, conn, tx);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        cmd.Parameters.AddWithValue("lo", lo);
        cmd.Parameters.AddWithValue("hi", hi);
        var result = new List<ExportedMonth>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            result.Add(new ExportedMonth(
                ExportId: reader.GetGuid(0),
                Year: reader.GetInt32(1),
                Month: reader.GetInt32(2),
                ContentHash: reader.GetString(3)));
        }
        return result;
    }

    /// <summary>Every export record of <paramref name="employeeIds"/>, in one statement on the caller's tx, grouped by
    /// employee, each list in (year, month) order; an employee with none is absent.</summary>
    private static async Task<Dictionary<string, List<ExportedMonth>>> ReadExportedMonthsOfAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string[] employeeIds, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(SelectExportedMonthsOfEmployeesSql, conn, tx);
        cmd.Parameters.Add(EmployeeIdsParameter(employeeIds));
        var byEmployee = new Dictionary<string, List<ExportedMonth>>(StringComparer.Ordinal);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var employeeId = reader.GetString(0);
            if (!byEmployee.TryGetValue(employeeId, out var exports))
                byEmployee[employeeId] = exports = new List<ExportedMonth>();
            exports.Add(new ExportedMonth(
                ExportId: reader.GetGuid(1),
                Year: reader.GetInt32(2),
                Month: reader.GetInt32(3),
                ContentHash: reader.GetString(4)));
        }
        return byEmployee;
    }

    /// <summary><see cref="ReadActiveSettlementsAsync"/> for <paramref name="employeeIds"/>, in one statement on the caller's
    /// tx, grouped by employee; an employee with none is absent.</summary>
    private static async Task<Dictionary<string, List<ActiveSettlement>>> ReadActiveSettlementsOfAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string[] employeeIds, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(SelectActiveSettlementsOfEmployeesSql, conn, tx);
        cmd.Parameters.Add(EmployeeIdsParameter(employeeIds));
        var byEmployee = new Dictionary<string, List<ActiveSettlement>>(StringComparer.Ordinal);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var employeeId = reader.GetString(0);
            if (!byEmployee.TryGetValue(employeeId, out var settlements))
                byEmployee[employeeId] = settlements = new List<ActiveSettlement>();
            settlements.Add(new ActiveSettlement(
                EntitlementType: reader.GetString(1),
                EntitlementYear: reader.GetInt32(2),
                Sequence: reader.GetInt32(3),
                SettlementState: reader.GetString(4),
                SettlementBoundaryDate: ParseSettlementBoundaryDate(reader.IsDBNull(5) ? null : reader.GetString(5))));
        }
        return byEmployee;
    }

    /// <summary><see cref="ReadSubjectAsync"/> for <paramref name="employeeIds"/>, in one statement on the caller's tx; an
    /// employee without a users row is absent, and the caller fails loud as <see cref="ReadSubjectAsync"/> does.</summary>
    private static async Task<Dictionary<string, Subject>> ReadSubjectsOfAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string[] employeeIds, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(SelectSubjectsSql, conn, tx);
        cmd.Parameters.Add(EmployeeIdsParameter(employeeIds));
        var subjects = new Dictionary<string, Subject>(StringComparer.Ordinal);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            subjects[reader.GetString(0)] = new Subject(reader.GetString(1), reader.GetString(2), reader.GetString(3));
        return subjects;
    }

    private static NpgsqlParameter EmployeeIdsParameter(string[] employeeIds) =>
        new("employeeIds", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = employeeIds };

    private static async Task<IReadOnlyList<ActiveSettlement>> ReadActiveSettlementsAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string employeeId, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(SelectActiveSettlementsSql, conn, tx);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        var result = new List<ActiveSettlement>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            result.Add(new ActiveSettlement(
                EntitlementType: reader.GetString(0),
                EntitlementYear: reader.GetInt32(1),
                Sequence: reader.GetInt32(2),
                SettlementState: reader.GetString(3),
                SettlementBoundaryDate: ParseSettlementBoundaryDate(reader.IsDBNull(4) ? null : reader.GetString(4))));
        }
        return result;
    }

    private static async Task<int?> ReadLiveResetMonthAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string entitlementType, string agreementCode, string okVersion, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(SelectLiveResetMonthSql, conn, tx);
        cmd.Parameters.AddWithValue("entitlementType", entitlementType);
        cmd.Parameters.AddWithValue("agreementCode", agreementCode);
        cmd.Parameters.AddWithValue("okVersion", okVersion);
        var value = await cmd.ExecuteScalarAsync(ct);
        return value is null or DBNull ? null : Convert.ToInt32(value);
    }

    /// <summary>
    /// The snapshot's <c>settlementBoundaryDate</c> as a date, or <c>null</c> when it cannot be
    /// trusted. Two "unusable" shapes are folded together deliberately: the key is ABSENT (a legacy
    /// or hand-seeded snapshot), or it is present but holds <c>0001-01-01</c> — the .NET
    /// <c>default(DateOnly)</c> an uninitialized snapshot serializes. Both mean "we do not know when
    /// this settlement was frozen", and both make the caller flag conservatively. Same fail-closed
    /// reading as the §26 termination-payout path's <c>SettlementBoundaryDate == default</c> guard.
    /// </summary>
    private static DateOnly? ParseSettlementBoundaryDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        if (!DateOnly.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            return null;
        return parsed == default ? null : parsed;
    }

    private static async Task<Subject> ReadSubjectAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string employeeId, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(SelectSubjectSql, conn, tx);
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            // Fail-loud: every caller resolves the subject before correcting its history, so a
            // missing users row here is a caller bug, not a domain state (the
            // EmploymentWindowResolver stance).
            throw new InvalidOperationException(
                $"Backdate worklist: no users row for employee '{employeeId}' — cannot resolve the audit target org.");
        }
        return new Subject(reader.GetString(0), reader.GetString(1), reader.GetString(2));
    }

    /// <summary>
    /// The per-settlement DATE rule: both halves of
    /// <see cref="BackdateWorklistDerivation.SettledYearThreatened"/>, with the freeze-moment half
    /// evaluated FIRST as a short-circuit — it is free, and it is the half that exonerates the
    /// common case (an ordinary today-dated edit), so that request never touches
    /// <c>entitlement_configs</c> at all.
    /// </summary>
    private static async Task<bool> ThreatensSettledYearAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Subject subject, ActiveSettlement settlement,
        DateOnly from, DateOnly? toExclusive, Dictionary<string, int?> resetMonthByType, CancellationToken ct)
    {
        // Half (a) — the valuation boundary. Cheap, and decisive for the present-day edit.
        if (!BackdateWorklistDerivation.CorrectionReachesSettlementBoundary(from, settlement.SettlementBoundaryDate))
            return false;

        // Half (b) — the entitlement-window geometry. Needs the live reset_month to place the window.
        var resetMonth = await ResolveResetMonthAsync(
            conn, tx, subject, settlement.EntitlementType, resetMonthByType, ct);
        if (resetMonth is null)
            return true; // conservative on THIS half only: the window cannot be placed, and (a) already held.

        return BackdateWorklistDerivation.SettledYearThreatened(
            settlement.EntitlementType, resetMonth.Value, settlement.EntitlementYear,
            from, toExclusive, settlement.SettlementBoundaryDate);
    }

    /// <summary>
    /// The reset month that places an entitlement type's window for this subject, cached per type
    /// for one call: SPECIAL_HOLIDAY's geometry is fixed (1 Jan accrual / 1 May taking; the resolver
    /// ignores the value, so 1 is returned), every other type reads the live config. <c>null</c> when
    /// no live config exists, i.e. the window cannot be placed.
    /// </summary>
    private static async Task<int?> ResolveResetMonthAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Subject subject, string entitlementType,
        Dictionary<string, int?> resetMonthByType, CancellationToken ct)
    {
        if (EntitlementPeriodResolver.IsSpecialHoliday(entitlementType))
            return 1;

        if (!resetMonthByType.TryGetValue(entitlementType, out var cached))
        {
            cached = await ReadLiveResetMonthAsync(
                conn, tx, entitlementType, subject.AgreementCode, subject.OkVersion, ct);
            resetMonthByType[entitlementType] = cached;
        }
        return cached;
    }

    private static async Task<(Guid WorklistId, long Version)> UpsertExportedMonthAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string employeeId, ExportedMonth export,
        StoredWorklistTrigger stored, string actorId, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(UpsertExportedMonthSql, conn, tx);
        cmd.Parameters.AddWithValue("worklistId", Guid.NewGuid());
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        cmd.Parameters.AddWithValue("year", export.Year);
        cmd.Parameters.AddWithValue("month", export.Month);
        cmd.Parameters.AddWithValue("exportId", export.ExportId);
        cmd.Parameters.Add(new NpgsqlParameter("trigger", NpgsqlDbType.Jsonb)
        {
            Value = WorklistTriggerJson.Serialize(new[] { stored }),
        });
        cmd.Parameters.AddWithValue("actorId", actorId);
        return await ReadUpsertResultAsync(cmd, ct);
    }

    private static async Task<(Guid WorklistId, long Version)> UpsertSettledYearAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string employeeId, ActiveSettlement settlement,
        StoredWorklistTrigger stored, string actorId, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(UpsertSettledYearSql, conn, tx);
        cmd.Parameters.AddWithValue("worklistId", Guid.NewGuid());
        cmd.Parameters.AddWithValue("employeeId", employeeId);
        cmd.Parameters.AddWithValue("entitlementType", settlement.EntitlementType);
        cmd.Parameters.AddWithValue("entitlementYear", settlement.EntitlementYear);
        cmd.Parameters.Add(new NpgsqlParameter("trigger", NpgsqlDbType.Jsonb)
        {
            Value = WorklistTriggerJson.Serialize(new[] { stored }),
        });
        cmd.Parameters.AddWithValue("actorId", actorId);
        return await ReadUpsertResultAsync(cmd, ct);
    }

    private static async Task<(Guid WorklistId, long Version)> ReadUpsertResultAsync(NpgsqlCommand cmd, CancellationToken ct)
    {
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            throw new InvalidOperationException("Backdate worklist upsert returned no row.");
        return (reader.GetGuid(0), reader.GetInt64(1));
    }

    private async Task<IReadOnlyList<HrBackdateWorklistRow>> QueryAsync(
        string? employeeId, bool openOnly, IReadOnlyCollection<string>? accessibleOrgIds, Guid? worklistId, CancellationToken ct)
    {
        if (accessibleOrgIds is { Count: 0 })
            return Array.Empty<HrBackdateWorklistRow>();

        await using var conn = _connectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(SelectRowsSql, conn);
        cmd.Parameters.Add(new NpgsqlParameter("openOnly", NpgsqlDbType.Boolean) { Value = openOnly });
        cmd.Parameters.Add(new NpgsqlParameter("employeeId", NpgsqlDbType.Text) { Value = (object?)employeeId ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("allOrgs", NpgsqlDbType.Boolean) { Value = accessibleOrgIds is null });
        cmd.Parameters.Add(new NpgsqlParameter("orgIds", NpgsqlDbType.Array | NpgsqlDbType.Text)
        {
            Value = accessibleOrgIds?.ToArray() ?? Array.Empty<string>(),
        });
        cmd.Parameters.Add(new NpgsqlParameter("worklistId", NpgsqlDbType.Uuid) { Value = (object?)worklistId ?? DBNull.Value });

        var rows = new List<HrBackdateWorklistRow>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            rows.Add(ReadRow(reader));
        return rows;
    }

    private static HrBackdateWorklistRow ReadRow(NpgsqlDataReader reader)
    {
        var reversedOrdinal = reader.GetOrdinal("reversed_sequences");
        var reversed = reader.IsDBNull(reversedOrdinal)
            ? Array.Empty<int>()
            : reader.GetFieldValue<int[]>(reversedOrdinal);

        // S144: NULL while open; the stamped set ('{}' → empty) once resolved.
        var blockedByOrdinal = reader.GetOrdinal("resolution_blocked_by");
        IReadOnlyList<string>? resolutionBlockedBy = reader.IsDBNull(blockedByOrdinal)
            ? null
            : reader.GetFieldValue<string[]>(blockedByOrdinal);

        return new HrBackdateWorklistRow(
            WorklistId: reader.GetGuid(reader.GetOrdinal("worklist_id")),
            EmployeeId: reader.GetString(reader.GetOrdinal("employee_id")),
            Kind: reader.GetString(reader.GetOrdinal("kind")),
            Year: GetNullableInt32(reader, "year"),
            Month: GetNullableInt32(reader, "month"),
            ExportId: GetNullableGuid(reader, "export_id"),
            EntitlementType: GetNullableString(reader, "entitlement_type"),
            EntitlementYear: GetNullableInt32(reader, "entitlement_year"),
            Triggers: WorklistTriggerJson.Deserialize(reader.GetString(reader.GetOrdinal("triggers_text"))),
            CreatedAt: ToUtcOffset(reader.GetFieldValue<DateTime>(reader.GetOrdinal("created_at"))),
            CreatedBy: reader.GetString(reader.GetOrdinal("created_by")),
            ResolvedAt: GetNullableTimestamp(reader, "resolved_at"),
            ResolvedBy: GetNullableString(reader, "resolved_by"),
            Resolution: GetNullableString(reader, "resolution"),
            ResolutionReason: GetNullableString(reader, "resolution_reason"),
            Version: reader.GetInt64(reader.GetOrdinal("version")),
            Current: new WorklistCurrentState(
                CurrentContentHash: GetNullableString(reader, "current_content_hash"),
                HighestSettlementSequence: GetNullableInt32(reader, "highest_sequence"),
                ReversedSettlementSequences: reversed),
            ResolutionBlockedBy: resolutionBlockedBy);
    }

    private static async Task<LockedRow?> LockRowAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid worklistId, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(LockRowSql, conn, tx);
        cmd.Parameters.AddWithValue("worklistId", worklistId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;
        return new LockedRow(
            EmployeeId: reader.GetString(reader.GetOrdinal("employee_id")),
            Kind: reader.GetString(reader.GetOrdinal("kind")),
            Year: GetNullableInt32(reader, "year"),
            Month: GetNullableInt32(reader, "month"),
            ExportId: GetNullableGuid(reader, "export_id"),
            EntitlementType: GetNullableString(reader, "entitlement_type"),
            EntitlementYear: GetNullableInt32(reader, "entitlement_year"),
            TriggerCount: reader.GetInt32(reader.GetOrdinal("trigger_count")),
            Triggers: WorklistTriggerJson.Deserialize(reader.GetString(reader.GetOrdinal("triggers_text"))),
            ResolvedAt: GetNullableTimestamp(reader, "resolved_at"),
            Version: reader.GetInt64(reader.GetOrdinal("version")));
    }

    private static async Task<(DateTimeOffset ResolvedAt, long NewVersion)> UpdateResolvedAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid worklistId, long expectedVersion,
        string resolution, string reason, IReadOnlyList<string> blockedBy, string actorId, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(ResolveRowSql, conn, tx);
        cmd.Parameters.AddWithValue("worklistId", worklistId);
        cmd.Parameters.AddWithValue("expectedVersion", expectedVersion);
        cmd.Parameters.AddWithValue("resolution", resolution);
        cmd.Parameters.AddWithValue("reason", reason);
        // Typed text[] so an EMPTY set lands as '{}' (never NULL, never an untyped-array error).
        cmd.Parameters.Add(new NpgsqlParameter("blockedBy", NpgsqlDbType.Array | NpgsqlDbType.Text)
        {
            Value = blockedBy.ToArray(),
        });
        cmd.Parameters.AddWithValue("actorId", actorId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            // The FOR UPDATE snapshot said open + version-matched; a zero-row UPDATE here means the
            // row changed under the lock — impossible under READ COMMITTED with the lock held, so
            // surface it as a concurrency failure rather than a silent no-op.
            throw new OptimisticConcurrencyException(
                $"Backdate worklist row {worklistId}: the guarded resolve matched no row.", expectedVersion, null);
        }
        return (ToUtcOffset(reader.GetFieldValue<DateTime>(0)), reader.GetInt64(1));
    }

    private async Task EmitAsync<TEvent>(
        NpgsqlConnection conn, NpgsqlTransaction tx, string employeeId, string targetOrgId,
        TEvent @event, IAuditProjectionMapper<TEvent> mapper, CancellationToken ct)
        where TEvent : DomainEventBase
    {
        // ADR-018 D3: same tx as the row write. ADR-018 D6: the consolidated employee stream.
        var outboxId = await _outbox.EnqueueAndReturnIdAsync(conn, tx, $"employee-{employeeId}", @event, ct);

        // ADR-026 D2/D12: the sync-in-tx audit projection row. The actor's own org is not part of
        // the fixed writer contract (WorklistTrigger carries only the actor id) → null; the
        // TARGET org (the employee's home Organisation) is what the tenant-visibility filter needs.
        var auditCtx = new AuditProjectionContext(
            ActorId: @event.ActorId,
            ActorPrimaryOrgId: null,
            CorrelationId: @event.CorrelationId,
            OccurredAt: ToUtcOffset(@event.OccurredAt),
            ResolvedTargetOrgId: targetOrgId);
        var rowData = mapper.Map(@event, auditCtx);
        await _auditRepo.InsertAsync(conn, tx, @event.EventId, outboxId, @event.EventType, rowData, auditCtx, ct);
    }

    private static DateTimeOffset ToUtcOffset(DateTime value) =>
        new(DateTime.SpecifyKind(value, DateTimeKind.Utc), TimeSpan.Zero);

    private static int? GetNullableInt32(NpgsqlDataReader reader, string column)
    {
        var ordinal = reader.GetOrdinal(column);
        return reader.IsDBNull(ordinal) ? null : reader.GetInt32(ordinal);
    }

    private static Guid? GetNullableGuid(NpgsqlDataReader reader, string column)
    {
        var ordinal = reader.GetOrdinal(column);
        return reader.IsDBNull(ordinal) ? null : reader.GetGuid(ordinal);
    }

    private static string? GetNullableString(NpgsqlDataReader reader, string column)
    {
        var ordinal = reader.GetOrdinal(column);
        return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    }

    private static DateTimeOffset? GetNullableTimestamp(NpgsqlDataReader reader, string column)
    {
        var ordinal = reader.GetOrdinal(column);
        return reader.IsDBNull(ordinal) ? null : ToUtcOffset(reader.GetFieldValue<DateTime>(ordinal));
    }
}
