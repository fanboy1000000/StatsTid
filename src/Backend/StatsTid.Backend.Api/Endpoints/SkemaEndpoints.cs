using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using StatsTid.Auth;
using StatsTid.Backend.Api.Contracts;
using StatsTid.Backend.Api.Endpoints.Helpers;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Outbox;
using StatsTid.Infrastructure.Security;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Exceptions;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Interfaces;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Security;
// ── Danish absence type labels ──
// S147 / TASK-14701 (QUAL-235) — Skema and the admin visibility list (ConfigEndpoints) read the
// ONE shared map in Services/AbsenceTypeLabels.cs, so a code labelled there is labelled on every
// absence-type surface. S147 / TASK-14708 (review follow-up A-2) — every label site below calls
// its LabelFor (label, else the code itself), so that fallback is spelled in one place; this alias
// replaces the former private dictionary field of the same name, which shadowed the class.
using AbsenceTypeLabels = StatsTid.Backend.Api.Services.AbsenceTypeLabels;
using MonthStamp = StatsTid.Backend.Api.Services.MonthStamp;
using StableMonthOutcome = StatsTid.Backend.Api.Services.StableMonthOutcome;
using StableMonthRead = StatsTid.Backend.Api.Services.StableMonthRead;
using WorkClock = StatsTid.Backend.Api.Services.WorkClock;

namespace StatsTid.Backend.Api.Endpoints;

public static class SkemaEndpoints
{
    // ── Base absence types common to all agreements ──
    // S147 / TASK-14708 (QUAL-231): the codes are the SharedKernel AbsenceTypes constants (the
    // stored spelling; the engine credits by the same vocabulary).
    // S147 / TASK-14701 (QUAL-235): SPECIAL_HOLIDAY_ALLOWANCE (særlige feriedage) joins the base
    // list, beside VACATION. It is listed for every agreement, but ComputeAbsenceCatalogAsync
    // serves it only where a SPECIAL_HOLIDAY entitlement config resolves at the catalogue anchor
    // (gate (c) there). That gate is a DISPLAY affordance, mirroring the SENIOR_DAY gate's dated
    // read; it is not the check that values a save. The save's quota check keys on the live open
    // config row instead (GetCurrentOpenAsync in the save path); with no live row the save records
    // HasNoLiveConfig (QuotaPreCheckPlan.WithoutLiveConfig): the absence is still saved, no quota
    // is checked and no balance moves.
    private static readonly string[] BaseAbsenceTypes =
    [
        AbsenceTypes.SickDay, AbsenceTypes.Vacation, AbsenceTypes.SpecialHolidayAllowance,
        AbsenceTypes.CareDay, AbsenceTypes.ChildSick1, AbsenceTypes.ParentalLeave,
        AbsenceTypes.SeniorDay, AbsenceTypes.LeaveWithPay, AbsenceTypes.LeaveWithoutPay
    ];

    /// <summary>
    /// The absence types the catalogue lists for an agreement at a date: the base list in its
    /// order, with the child's-sick slot (<see cref="AbsenceTypes.ChildSick1"/>'s place) replaced
    /// by <paramref name="childSickCodesOffered"/>, the codes that agreement's dated CHILD_SICK
    /// config offers at that date (<see cref="ChildSickCodesOfferedAsync"/>): OK24 day 1 and 2;
    /// OK26 the call-home day and day 1 to 3; none without a dated row (QUAL-236).
    /// </summary>
    private static List<string> GetAbsenceTypesForAgreement(IReadOnlyList<string> childSickCodesOffered)
    {
        var types = new List<string>(BaseAbsenceTypes.Length + childSickCodesOffered.Count);
        foreach (var type in BaseAbsenceTypes)
        {
            if (string.Equals(type, AbsenceTypes.ChildSick1, StringComparison.Ordinal))
                types.AddRange(childSickCodesOffered);
            else
                types.Add(type);
        }
        return types;
    }

    /// <summary>
    /// The child's-sick codes <paramref name="agreementCode"/> offers on <paramref name="date"/>:
    /// the CHILD_SICK row dated at that date under that date's OK version (the dated read gate (c)
    /// of <see cref="ComputeAbsenceCatalogAsync"/> makes for SPECIAL_HOLIDAY), turned into codes by
    /// <c>DefaultEntitlementConfigs.ChildSickCodesOffered</c> (day 1 up to min(whole quota, 3), and
    /// the call-home day where its OK version grants it). The one read the catalogue (at its
    /// anchor), the save's per-code check (at the row's own date) and the illness chain (at day
    /// 1's date) share, so the three cannot disagree (QUAL-236; ADR-021, ADR-014).
    /// </summary>
    private static async Task<IReadOnlyList<string>> ChildSickCodesOfferedAsync(
        EntitlementConfigRepository entitlementConfigRepo, string agreementCode, DateOnly date, CancellationToken ct)
        => StatsTid.SharedKernel.Config.DefaultEntitlementConfigs.ChildSickCodesOffered(
            await entitlementConfigRepo.GetByTypeAtAsync(
                "CHILD_SICK", agreementCode, OkVersionResolver.ResolveVersion(date), date, ct));

    // ── Absence type → entitlement type mapping + StandardDayHours ──
    // S65 / TASK-6502 — promoted to the shared Backend.Api EntitlementMapping so the new
    // Balance year-overview read consumes the SAME map / divisor (no second copy, no second
    // 7.4 literal; Step-0b Codex W1). Local aliases keep the existing call sites below
    // unchanged.
    private static readonly IReadOnlyDictionary<string, string?> AbsenceToEntitlementType =
        StatsTid.Backend.Api.Services.EntitlementMapping.AbsenceToEntitlementType;

    private const decimal StandardDayHours = StatsTid.Backend.Api.Services.EntitlementMapping.StandardDayHours;

    /// <summary>
    /// Resolve an absence type to its entitlement type (null = no entitlement gating),
    /// delegating to the shared <see cref="StatsTid.Backend.Api.Services.EntitlementMapping"/>.
    /// </summary>
    private static string? GetEntitlementType(string absenceType)
        => StatsTid.Backend.Api.Services.EntitlementMapping.GetEntitlementType(absenceType);

    /// <summary>
    /// S59 / TASK-5907 — pure integer-age computation as-of a date from a birth date.
    /// No <c>DateTime.Now</c>; deterministic so both the GET display filter (anchor =
    /// month-end) and the POST gate (anchor = absence date) read the same way. Returns the
    /// completed years lived as-of <paramref name="asOf"/> (i.e. the birthday must have
    /// already occurred on/before <paramref name="asOf"/> in that year).
    /// </summary>
    private static int AgeAsOf(DateOnly birthDate, DateOnly asOf)
    {
        var age = asOf.Year - birthDate.Year;
        // Subtract one if this year's birthday has not yet been reached on the as-of date.
        if (asOf < birthDate.AddYears(age))
            age--;
        return age;
    }

    // S80 / TASK-8001 (R10) — the Backend-local ResolveEntitlementYear / ResolveEntitlementYearStart
    // helpers were removed. The entitlement (accrual) year + its accrual-window start now come from the
    // single shared StatsTid.SharedKernel.Calendar.EntitlementPeriodResolver (already imported via the
    // `using StatsTid.SharedKernel.Calendar;` above), which expresses the SPECIAL_HOLIDAY third geometry
    // (calendar accrual + 1 May–30 Apr taking window) the raw reset_month branches could not. VACATION +
    // every other type stay BEHAVIOR-IDENTICAL (the "Month ≥ reset_month" keying lives in the resolver).

    // ── S60 / TASK-6005 — monthly-accrual model constant ──

    /// <summary>The "MONTHLY_ACCRUAL" accrual_model string (ADR-030).</summary>
    private const string MonthlyAccrualModel = "MONTHLY_ACCRUAL";

    // ── S73 / TASK-7301 — the full-day-only basis projection (R2 + R3) ──

    /// <summary>
    /// S73 / TASK-7301 — the ONE 2-decimal projection of the day's planned hours
    /// (<see cref="StatsTid.Backend.Api.Services.ConsumptionCalculator"/> <c>fullDayHours</c>; ADR-043 D2),
    /// shared by the full-day-only guard's <c>requiredHours</c>, the all-types cap and the paid-absence
    /// day bound (pre-tx + in-lock sites) and the month GET's served <c>consumptionBasis</c> array and
    /// planned hours — the SPRINT-73 R3 served==guard IDENTITY holds by construction because every surface
    /// routes the same calculator value through this single rounding site. Half to even, <c>DayNorm</c>'s
    /// convention (<c>ConsumptionCalculator.RoundBasisTwoDp</c>; S150 R-5a-7), and every basis the calculator
    /// forms is already at 2 decimals that way (<c>PlannedHours.ForDay</c>, the engine's call for every norm
    /// model), so the guards, the quota divisor and the Rule Engine's pay read one figure per day (REF:132
    /// item 7). Null (no dated profile) passes through — the guard skips it (the anchor-422 family owns it)
    /// and the GET serves null per R3.
    /// </summary>
    private static decimal? RoundBasis(decimal? fullDayHours)
        // ONE rounding convention shared with the consumption divisor and the quota derivation: delegate
        // to the calculator's RoundBasisTwoDp, so the guard's requiredHours, the served consumptionBasis,
        // the day bound's planned hours and the divisor are mutually consistent.
        // (Null / non-positive pass through; positive ⇒ 2 decimals, half to even.)
        => StatsTid.Backend.Api.Services.ConsumptionCalculator.RoundBasisTwoDp(fullDayHours);

    /// <summary>
    /// S150 R-5a-35 (owner ruling D-A) — whether a row of <paramref name="absenceType"/> is a whole day: its dated
    /// entitlement config's flag says so (<paramref name="datedFlag"/>, false when no config of its type covers the
    /// date), OR its code is a whole-day code by D-A (<see cref="AbsenceClassification.FullDayOnlyTypes"/>: care and
    /// senior days). D-A is a product rule, not a configuration default (the CHECK
    /// <c>entitlement_configs_full_day_only_types</c>), so a care or senior day dated where no config covers it is
    /// still a whole day, as pay (<c>DayAllocation</c>) and the quota count (<c>QuotaUseDeriver</c>) treat it. The
    /// ONE predicate of the full-day guard before the transaction, the in-lock guard's indices and the month
    /// catalogue, so the screen, the guard and the count agree on every date.
    /// </summary>
    private static bool IsWholeDay(string absenceType, bool datedFlag) =>
        datedFlag || AbsenceClassification.FullDayOnlyTypes.Contains(absenceType);

    /// <summary>
    /// S150 R-5a-8 (N-1 (a)) — what the quota gate judges for <paramref name="entitlementType"/> in this save:
    /// every posted row of the type (its days, <paramref name="postedDays"/>, index for index with
    /// <paramref name="posted"/>, against the current Skema row of its cell in <paramref name="currentCells"/>,
    /// if any) and every cleared row of the type that has a current row (<paramref name="clearedCells"/>), handed
    /// to <see cref="StatsTid.Backend.Api.Services.QuotaUseDeriver.JudgeChange"/>. A row the save does not post
    /// or clear is not passed: its re-derived change is applied ungated. The ONE builder of the advisory pre-check
    /// and the in-lock balance pass (PAT-015), so the two judge the same change.
    /// </summary>
    private static StatsTid.Backend.Api.Services.QuotaJudgement JudgeSave(
        IReadOnlyList<SkemaAbsence> posted, Func<int, decimal> postedDays,
        IReadOnlyCollection<AbsenceProjectionRow> currentCells,
        IReadOnlySet<(DateOnly Date, string AbsenceType)> clearedCells, string entitlementType)
    {
        var rows = new List<StatsTid.Backend.Api.Services.SavedQuotaRow>();
        for (var i = 0; i < posted.Count; i++)
        {
            if (!string.Equals(GetEntitlementType(posted[i].AbsenceType), entitlementType, StringComparison.Ordinal))
                continue;
            var current = currentCells.FirstOrDefault(r =>
                r.Date == posted[i].Date && string.Equals(r.AbsenceType, posted[i].AbsenceType, StringComparison.Ordinal));
            rows.Add(new StatsTid.Backend.Api.Services.SavedQuotaRow(
                posted[i].Hours, postedDays(i), current?.Hours, current?.Feriedage ?? 0m));
        }
        foreach (var cleared in currentCells)
        {
            if (clearedCells.Contains((cleared.Date, cleared.AbsenceType))
                && string.Equals(GetEntitlementType(cleared.AbsenceType), entitlementType, StringComparison.Ordinal))
                rows.Add(new StatsTid.Backend.Api.Services.SavedQuotaRow(
                    PostedHours: null, PostedDays: 0m, cleared.Hours, cleared.Feriedage ?? 0m));
        }
        return StatsTid.Backend.Api.Services.QuotaUseDeriver.JudgeChange(rows);
    }

    /// <summary>
    /// S150 C3-R2 (owner Q3 = A) — the use a booking is judged against: the year's counted <c>used</c> plus the
    /// pending figure (<c>pending_used_delta</c>), which is 0 outside a settled holiday year and in a settled
    /// one holds every change since the settlement. The ONE expression of the advisory pre-check and the
    /// in-lock settled-year gate.
    /// </summary>
    private static decimal WouldBeUsed(decimal used, decimal pendingUsedDelta) => used + pendingUsedDelta;

    /// <summary>
    /// S150 R-5a-23 — the <c>remaining</c> every quota refusal states, advisory and in-lock, open and settled
    /// year alike: the figure the gate judged against, the cap with carryover (<paramref name="capWithCarryover"/>)
    /// less the would-be use before the save (<see cref="WouldBeUsed"/>; <c>used</c> in an open year), at
    /// 2 decimals and never below 0. With <c>requested</c> = J (<see cref="JudgeSave"/>), the refusal states
    /// exactly what was judged: J does not fit in what remains.
    /// </summary>
    private static decimal RefusalRemaining(decimal capWithCarryover, decimal wouldBeBefore) =>
        Math.Round(Math.Max(0m, capWithCarryover - wouldBeBefore), 2);

    // S128 / TASK-12803 — the S127/TASK-12704 IsPeriodLockedForSave / PeriodLockedForSaveConflict
    // pair moved VERBATIM to the shared StatsTid.Backend.Api.ApprovalPeriodSaveLock (the
    // ApprovalVisibility precedent: one predicate, one 409 construction site) so
    // POST /api/time-entries (retired in S148) could enforce the SAME lock without a hand-copied
    // status list. The two call sites below (pre-transaction fast path + in-lock authoritative
    // re-read) are unchanged in behavior — same predicate body, same 409 body, byte-identical wire.

    // S61 / TASK-6101 — the Backend-local EarnedToDate/MonthIndex mirror was removed. The pure
    // earned-to-date math is now the single shared copy in StatsTid.SharedKernel.Calendar.AccrualMath
    // (already imported via the `using StatsTid.SharedKernel.Calendar;` above). PAT-005 is unaffected:
    // AccrualMath is a dependency-free SharedKernel leaf both the Backend and the Rule Engine already
    // reference, NOT the RuleEngine assembly (the validate-entitlement boundary stays HTTP-only).

    public static WebApplication MapSkemaEndpoints(this WebApplication app)
    {
        // ── GET /api/skema/{employeeId}/month — Composite monthly spreadsheet data ──

        app.MapGet("/api/skema/{employeeId}/month", async (
            string employeeId,
            int year,
            int month,
            UserRepository userRepo,
            UserAgreementCodeRepository userAgreementCodeRepo,
            ProjectRepository projectRepo,
            // S72 / TASK-7201 — R4 row-preference container + absence selections (read side
            // for the new `rowPreferences` / `catalogs` fields below).
            SkemaRowPreferenceRepository rowPreferenceRepo,
            AbsenceTypeVisibilityRepository visibilityRepo,
            ApprovalPeriodRepository approvalRepo,
            // S59 / TASK-5907 — per-employee CHILD_SICK eligibility (dated read) and the
            // resolved SENIOR_DAY config (MinAge) for the DOB-derived senior age gate.
            EmployeeEntitlementEligibilityRepository eligibilityRepo,
            EntitlementConfigRepository entitlementConfigRepo,
            // S27 TASK-2706 GET migration: Skema month reads now serve from
            // time_entries_projection + absences_projection (TASK-2702 schema,
            // TASK-2704 repos) instead of the event stream. Projections commit
            // in the same tx as the events (POST atomic-tx wrap below) so
            // read-your-write is preserved without waiting for the publisher
            // drain. The Skema GET handler does NOT consume FlexBalanceUpdated
            // (Time/Balance own that stream); IEventStore is no longer needed
            // by this handler.
            TimeEntryProjectionRepository timeEntryProjectionRepo,
            AbsenceProjectionRepository absenceProjectionRepo,
            // TASK-5603 — self-recorded work time read-model + per-day norm resolution.
            WorkTimeProjectionRepository workTimeProjectionRepo,
            // S65 / TASK-6502 — per-day norm resolution extracted into the shared
            // DailyNormCalculator (consumed here + by the Balance year-overview read). The
            // prior inline IEmploymentProfileResolver + ConfigResolutionService loop now lives
            // in that service; the behavior is preserved byte-for-byte.
            StatsTid.Backend.Api.Services.DailyNormCalculator dailyNormCalculator,
            // S73 / TASK-7301 (R3) — the served per-day consumptionBasis array is derived from
            // THE SAME ConsumptionCalculator path the full-day-only save guard uses (the
            // served==guard identity; never a second copy of the ADR-032 formula). S150 P-3: the
            // same path serves each day's planned hours and customary day.
            StatsTid.Backend.Api.Services.ConsumptionCalculator consumptionCalculator,
            // S150 P-3 (C3-R4) — the person's dated flex membership, served per day.
            EmployeeHrFactsRepository hrFactsRepo,
            OrgScopeValidator scopeValidator,
            DesignatedApproverAuthorizer designatedAuthorizer,
            // S140 / TASK-14001 — the server-"today" seam (TimeProvider.System in production); it
            // backs the leader-tier authority `asOf` below. Every other date this handler serves is
            // derived from the requested (year, month), not from "today".
            TimeProvider timeProvider,
            // S147 / TASK-14713 (QUAL-230 T5b; R-15) — the employed-month bound for a switched-off
            // subject HR opens from day 6: the window read and the refusal's log.
            IEmploymentWindowResolver windowResolver,
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // Employee can only access own data
            if (actor.ActorRole == StatsTidRoles.Employee && employeeId != actor.ActorId)
                return Results.Json(new { error = "Access denied", reason = "Employee can only access own data" }, statusCode: 403);

            // S124 / TASK-12405 — true when the caller reached this read as a LEADER over someone
            // else. Self and HR-or-above are false: neither is month-gated.
            //
            // S128 / TASK-12804 (RES-002) — the tier decision itself (self / HR-or-above corrective
            // tier / leader tier, incl. the deliberate non-Employee self-read scope-resolution skip)
            // moved VERBATIM into the shared ApprovalReadTier.IsLeaderTierReadAsync — the
            // ApprovalVisibility / ApprovalPeriodSaveLock lift pattern — so the RES-002 sibling
            // reads (allocation-breakdown, compliance /period, balance /summary) classify actors
            // through the SAME member instead of hand-copying this block. Same checks, same order,
            // same scopeValidator calls: the behavior diff here is EMPTY. The tier rationale
            // (TASK-12403/12404 and the Step-7a Codex BLOCKER) lives on ApprovalReadTier.
            //
            // S147 / TASK-14713 (QUAL-230 T5b; BC-P15; owner OQ-2: HR only from day 6) — THIS view
            // classifies through the TERMINATED-INCLUSIVE twin, which the year overview uses too (R9c entries),
            // so HR can open a switched-off leaver's final month. For an active employee it gives the
            // same tiers as the shared IsLeaderTierReadAsync (unchanged, and still used by the
            // breakdown, balance and compliance reads). It also says whether the HR check itself
            // admitted the actor (hrTierRead), which is the only tier allowed to resolve a
            // switched-off employee at the subject read below.
            var (leaderTierRead, hrTierRead) = await ApprovalReadTier.ClassifyMonthViewTierIncludingTerminatedAsync(
                scopeValidator, actor, employeeId, ct);

            if (leaderTierRead)
            {
                // The leader tier's ACCESS decision (unchanged; only the tier CLASSIFICATION moved):
                // a covering below-HR scope admits, else the designated-approver / unit-leader edge —
                // the S88-8801 B2 shape both sibling reads on this expander already carry
                // (ComplianceEndpoints; ApprovalEndpoints allocation-breakdown): the Teamoversigt
                // roster is the DESIGNATED-APPROVER set (ADR-027 D13 / ADR-038 D4), which admits
                // cross-afdeling vikar + escalation approvers and peer unit-leaders whose ORG_ONLY
                // role-scope does NOT name the employee's org. Without it the leader's grid 403s for
                // exactly that population — a hole masked as a transient "could not load".
                var (allowed, reason) = await scopeValidator.ValidateEmployeeAccessAsync(actor, employeeId, ct);
                if (!allowed)
                {
                    // S140 / TASK-14001 — "who may act NOW" reads the injected TimeProvider (PAT-008
                    // seam); the only business-date read on this handler's path. S142 / TASK-14203 —
                    // it is the COPENHAGEN calendar day, the same day the Teamoversigt roster and the
                    // allocation-breakdown gate derive, so this expander cannot admit or deny against
                    // a different calendar than the sibling reads it mirrors.
                    var today = CopenhagenBusinessDate.Today(timeProvider);
                    var hasEdgeOrUnit = await designatedAuthorizer.IsEffectiveApproverOrUnitLeaderAsync(
                        actor.ActorId!, employeeId, asOf: today, ct: ct);
                    if (!hasEdgeOrUnit)
                        return Results.Json(new { error = "Access denied", reason }, statusCode: 403);
                }
            }

            var daysInMonth = DateTime.DaysInMonth(year, month);
            var monthStart = new DateOnly(year, month, 1);
            var monthEnd = new DateOnly(year, month, daysInMonth);

            // ── S124 / TASK-12405 — THE LEADER MONTH GATE (Step-7a Codex BLOCKER) ──────────────
            // A leader may read this month's grid ONLY once the employee has SENT it. Both this gate
            // and the team-overview withholding call the SAME `ApprovalVisibility` member, so the two
            // surfaces cannot drift: a row whose figures are withheld must not have its full grid
            // readable through the back door. (Step-7a internal lens: these had been two hand-copied
            // literal lists bound only by a comment — the shared member is the actual mechanism.)
            //   • no period at all → nothing was ever sent → denied.
            //   • DRAFT (i.e. a reopened month, since the create path submits in the same tx) → denied.
            // Fail-CLOSED: an unrecognised future status is NOT readable by a leader.
            //
            // Every read about the employee below is inside the stable read, and the status is read again after
            // the last of them, so the hours shown are those of the version shown (QUAL-309). A leader is also
            // shown the neighbouring months' edge days, so their status is read the same way.
            var read = await StableMonthRead.RunAsync<MonthStamp, IResult>(
                token => MonthStamp.ReadAsync(
                    approvalRepo, employeeId, monthStart, withPrevious: leaderTierRead, withNext: leaderTierRead, token),
                stamp => !leaderTierRead || ApprovalVisibility.IsSubmittedToManager(stamp.Month?.Status),
                ReadMonthAsync, ct);
            return read.Outcome switch
            {
                StableMonthOutcome.Read => read.Content!,
                StableMonthOutcome.NotAllowed => ApprovalReadTier.MonthNotSubmittedForbidden(),
                _ => StableMonthRead.MonthChangingConflict(),
            };

            async Task<IResult> ReadMonthAsync(MonthStamp stamp, CancellationToken ct)
            {
                // Get employee profile.
                //
                // S147 / TASK-14713 (QUAL-230 T5b) — read TERMINATED-INCLUSIVE (an R9c read) so HR can open a
                // switched-off leaver's month. Who may see a switched-off employee here is decided by the
                // tier above, not by this read: only an actor the HR check admitted (hrTierRead). Everyone
                // else who reaches this line for a switched-off employee — the person themselves (the self
                // short-circuit never consults a validator) — gets exactly the 404 the active-only read
                // gave them before. (The leader tier never reaches it for a switched-off employee: its
                // access check above answers 403.)
                var user = await userRepo.GetByIdIncludingTerminatedAsync(employeeId, ct);
                if (user is null || (!user.IsActive && !hrTierRead))
                    return Results.NotFound(new { error = "Employee not found" });

                // S147 / TASK-14713 (R-15) — the employed-month bound, AFTER the tier-and-access block and
                // beside the subject read: a switched-off employee is shown to HR only for a month that holds
                // an employed day; any other month answers ADR-040 D3's date-free 422. An active employee is
                // unaffected (the shared bound returns null for them).
                if (await ApprovalEndpoints.EmployedMonthBoundAsync(
                        user, windowResolver, loggerFactory, actor, monthStart, monthEnd,
                        "GET /api/skema/{employeeId}/month", ct) is { } monthBoundRefusal)
                    return monthBoundRefusal;

                // S34 / TASK-3411 — ADR-023 D2 binding cutover for agreement_code on past-month
                // queries. The absence-types list shown for a past month must reflect the
                // agreement that was in effect at the START of that month (e.g. a user who
                // switched AC → HK today should still see, when viewing September, the absence
                // types AC's dated entitlement configs gave, not HK's, applied retroactively).
                //
                // ADR-023 D3 (Skema = graceful-fallback consumer on the GET path): null dated
                // lookup falls through to live `user.AgreementCode`. Defensive only — the
                // TASK-3403 backfill seeder guarantees every user has a covering row, but the
                // fallback keeps the GET informational even if a user was created after the
                // period being viewed.
                var pastEffectiveAgreementCode = await userAgreementCodeRepo.GetByUserIdAtAsync(
                    employeeId, monthStart, ct);
                var agreementCode = pastEffectiveAgreementCode ?? user.AgreementCode;

                // ── The employee's project rows (S72 / Step-5a B1+B2 rework) ──
                // The R4 container state is read FIRST because BOTH the legacy `projects`
                // field's condition and the selection read's ORDER BY depend on it.
                var preferencesConfigured = await rowPreferenceRepo.ContainerExistsAsync(employeeId, ct);

                // Container present ⇒ the PER-USER order (ups.sort_order, project_code): the
                // user's own arrangement. Container-less ⇒ project_code order, as in the org read;
                // ups.sort_order is then a backfilled number the user never chose, so it is not
                // consulted.
                var selectedProjects = await projectRepo.GetSelectedByEmployeeAsync(
                    employeeId, user.PrimaryOrgId, orderByUserPreference: preferencesConfigured, ct);

                // B1: when the container EXISTS the selections are authoritative EVEN WHEN
                // EMPTY (R4) — the legacy `projects` field serves the SAME visible set as
                // `rowPreferences.projects` below (catalog ∩ selections, possibly EMPTY; no
                // fallback). The all-org fallback applies ONLY when the container does not
                // exist (the pre-S72 population, whose behavior is unchanged). Pre-B1 the
                // fallback keyed off selectedProjects.Count alone, so a configured-empty (or
                // configured-with-only-stale-selections) user was served ALL org projects on
                // this row-serving read path — violating container-authoritative-even-empty.
                var projects = preferencesConfigured || selectedProjects.Count > 0
                    ? selectedProjects
                    : await projectRepo.GetByOrgAsync(user.PrimaryOrgId, ct);

                // Build absence types list (filtered by agreement, org visibility, then
                // per-employee eligibility). S72 / TASK-7201: the chain itself moved VERBATIM
                // into ComputeAbsenceCatalogAsync (one copy, also consumed by the new
                // row-preferences PUT validation + the `catalogs` field below); the served shape
                // and order are byte-identical to the pre-S72 inline block. Anchor = MONTH-END
                // (the established S59 display anchor).
                // shortcut(QUAL-BF-011): the særlige-feriedage row is decided once, at month end, so a config ending mid-month offers no row that month, even on the days it still covers; upgrade when the catalogue is decided per day
                var absenceCatalog = await ComputeAbsenceCatalogAsync(
                    employeeId, agreementCode, user, monthEnd,
                    visibilityRepo, eligibilityRepo, entitlementConfigRepo, ct);
                // S73 / TASK-7301 (R3): every absence-type DTO surface carries fullDayOnly — this
                // legacy field is the same projection as catalogs.absenceTypes below (one
                // computation, two projections; keeping them identical prevents the S72-B1
                // cross-surface-drift class).
                var absenceTypes = absenceCatalog
                    .Select(c => new SkemaAbsenceTypeRow(c.Type, c.Label, c.FullDayOnly))
                    .ToList();

                // S27 TASK-2706 GET migration: read time entries + absences from the
                // sync-in-tx projections (committed in the same atomic tx as the
                // outbox enqueue per ADR-018 D12) instead of the event stream. This
                // eliminates the post-S26 read-your-write gap that surfaced when the
                // POST handler was made atomic but reads still waited for publisher
                // drain. ORDER BY outbox_id ASC (inside the repos) preserves
                // per-employee monotonic ordering across rows on the same date.
                var entriesRows = await timeEntryProjectionRepo.GetByEmployeeAndDateRangeAsync(
                    employeeId, monthStart, monthEnd, ct);
                var entries = entriesRows
                    .Select(e => new SkemaEntryRow(
                        Date: e.Date,
                        ProjectCode: e.TaskId,
                        Hours: e.Hours))
                    .ToList();

                // The rows are served below, after the day's planned hours and customary day, which their
                // credited hours read.
                var absencesRows = await absenceProjectionRepo.GetByEmployeeAndDateRangeAsync(
                    employeeId, monthStart, monthEnd, ct);

                // ── TASK-5603 self-recorded work time ("Arbejdstid") ──
                // Latest-wins per-day rows from work_time_projection (read-your-write
                // satisfied: the atomic POST upserts in the same tx as the
                // WorkTimeRegistered event). Intervals are already deserialized by the repo.
                var workTimeRows = await workTimeProjectionRepo.GetByEmployeeAndDateRangeAsync(
                    employeeId, monthStart, monthEnd, ct);
                foreach (var row in workTimeRows)
                    WorkClock.LogUnreadable(loggerFactory, employeeId, row.Date, row.Intervals);
                var workTime = workTimeRows
                    .Select(w => new SkemaWorkTimeDayRow(
                        Date: w.Date,
                        Intervals: w.Intervals.Select(ToIntervalRow).ToList()))
                    .ToList();

                // ── TASK-5603 per-day norm (dailyNorm) ──
                // PURE READ — no rule-engine HTTP call, no rule logic (P2). Each day's share of the month norm
                // (DailyNormCalculator: MonthNorm.ForDay under the day's dated record, configuration and OK version):
                // 0 on a weekend day or a søgnehelligdag, null on a working day no dated profile covers, the
                // configured weekly norm × the fraction ÷ 5 otherwise, for every norm model. The function the
                // engine settles flex with (ADR-043 D1; QUAL-226), so the screen and the payslip agree day by day on every
                // day of employment a record covers; outside the employment window they can differ (DailyNormCalculator's
                // remark; S150 R-5a-142).
                var dailyNormEntries = await dailyNormCalculator.ComputeRangeAsync(
                    employeeId, monthStart, monthEnd, user.PrimaryOrgId, ct);
                var dailyNorm = dailyNormEntries
                    .Select(n => new SkemaDayHoursRow(n.Date, n.Hours))
                    .ToList();

                // ── S72 / TASK-7201 — R4 catalog-vs-visible row preferences ──
                // TWO server-computed sets (SPRINT-72 R4):
                //   • CATALOG (addable) — selection-INDEPENDENT: the org's active projects (the
                //     existing org read) + the existing filtered absence-type chain exactly as
                //     served in `absenceTypes` above. Removed rows stay re-addable.
                //   • VISIBLE — container present ⇒ catalog ∩ selections (authoritative EVEN WHEN
                //     EMPTY; stale selections never resurrect org-hidden/inactive/ineligible
                //     rows); container absent ⇒ today's fallback (selections if any, else the
                //     full catalog — exactly what the legacy `projects` field serves).
                // Served sortOrder = the DENSE effective position (0..n-1) in the R4 read order,
                // not the raw stored value (raw legacy-backfilled values may carry duplicates).
                // (preferencesConfigured was read ABOVE, before the selection read — B1+B2.)

                // Catalog projects: always the full org read. `projects` can be reused ONLY in
                // the container-less-no-selections case, where it already IS the org read (no
                // second query); for configured users `projects` is the visible set (possibly
                // empty) and must never masquerade as the catalog.
                var catalogProjects = preferencesConfigured || selectedProjects.Count > 0
                    ? await projectRepo.GetByOrgAsync(user.PrimaryOrgId, ct)
                    : projects;

                // Visible projects: identical to the legacy `projects` field BY CONSTRUCTION
                // post-B1 (configured ⇒ selections authoritative even when empty — the
                // GetSelectedByEmployeeAsync JOIN is catalog ∩ selections; container-less ⇒
                // today's fallback). One set, two projections.
                var visibleProjects = projects;

                // Visible absence rows: container present ⇒ selections ∩ catalog in selection
                // order; container absent ⇒ the full filtered catalog in its served order.
                var catalogTypeSet = new HashSet<string>(
                    absenceCatalog.Select(c => c.Type), StringComparer.Ordinal);
                var visibleAbsenceTypes = preferencesConfigured
                    ? (await rowPreferenceRepo.GetAbsenceSelectionsAsync(employeeId, ct))
                        .Where(s => catalogTypeSet.Contains(s.AbsenceType))
                        .Select(s => s.AbsenceType)
                        .ToList()
                    : absenceCatalog.Select(c => c.Type).ToList();

                // S73 / TASK-7301 (R3): the visible rows carry the SAME fullDayOnly the catalog
                // serves — one resolution (inside ComputeAbsenceCatalogAsync), N projections.
                // Every visible type is in the catalog by construction (the ∩ above), so the
                // lookup always hits; the false fallback is defensive only.
                var fullDayOnlyByType = absenceCatalog.ToDictionary(
                    c => c.Type, c => c.FullDayOnly, StringComparer.Ordinal);

                // S120 / TASK-12000 — the project rows REUSE the S119 ProjectResponse (byte-identical
                // 4-member shape; sibling rule); the container record is SHARED with the
                // row-preferences PUT's 200 body (one shape, two surfaces).
                var rowPreferences = new SkemaRowPreferencesResponse(
                    Configured: preferencesConfigured,
                    Projects: visibleProjects
                        .Select((p, i) => new ProjectResponse(
                            ProjectId: p.ProjectId,
                            ProjectCode: p.ProjectCode,
                            ProjectName: p.ProjectName,
                            SortOrder: i))
                        .ToList(),
                    AbsenceTypes: visibleAbsenceTypes
                        .Select((t, i) => new SkemaRowPreferenceAbsenceRow(
                            Type: t,
                            Label: AbsenceTypeLabels.LabelFor(t),
                            FullDayOnly: fullDayOnlyByType.TryGetValue(t, out var fdo) && fdo,
                            SortOrder: i))
                        .ToList());

                var catalogs = new SkemaCatalogs(
                    // Addable projects in the org read's order (project_code); sortOrder here is
                    // the stored number, which orders nothing (as in the `projects` field).
                    Projects: catalogProjects
                        .Select(p => new ProjectResponse(
                            ProjectId: p.ProjectId,
                            ProjectCode: p.ProjectCode,
                            ProjectName: p.ProjectName,
                            SortOrder: p.SortOrder))
                        .ToList(),
                    // The SAME filtered chain (and order) the existing `absenceTypes` field
                    // serves — one computation, two projections. S73 / TASK-7301 (R3): the
                    // catalog surface carries fullDayOnly.
                    AbsenceTypes: absenceCatalog
                        .Select(c => new SkemaAbsenceTypeRow(c.Type, c.Label, c.FullDayOnly))
                        .ToList());

                // ── S72 / TASK-7201 — R10 fullDayNormAtMonthEnd scalar ──
                // The employee's WEEKDAY full-day norm (WeeklyNorm × fraction / 5, 2 decimals)
                // resolved via the dated profile + config at the viewed month's LAST day,
                // INDEPENDENT of that day's weekend placement (the calculator applies no
                // weekend-0 short-circuit here). Null when no dated employment profile covers the
                // day (or it has no covering agreement row) or for ANNUAL_ACTIVITY — fail-soft, the
                // FE em-dashes the hours headline. A configuration-lookup refusal is not fail-soft:
                // it fails the whole month read through the Backend's one mapping, a 503 or the
                // named 500 config_not_in_force (P-13).
                // PURE READ (P2): dated stores only, no rule-engine call.
                var fullDayNormAtMonthEnd = await dailyNormCalculator.ComputeWeekdayNormAtAsync(
                    employeeId, monthEnd, user.PrimaryOrgId, ct);

                // ── S73 / TASK-7301 — the R3 per-day dated consumptionBasis array; S150 P-3 the day's custom ──
                // One entry per day of the viewed month: { date, hours|null } where hours is the day's
                // planned hours (ADR-043 D2) from THE SAME ConsumptionCalculator path the full-day save
                // guard, the day bound and the vacation divisor read (0 on a weekend day or a søgnehelligdag,
                // null where no dated profile covers a working day, PlannedHours.ForDay otherwise, for every
                // norm model), rounded through the SHARED RoundBasis site — the served value IS the guard's
                // requiredHours (the R3 served==guard identity). The FE snap reads consumptionBasis[date]; it
                // never does client norm math. Neither dailyNorm (the norm share) nor the
                // fullDayNormAtMonthEnd scalar is overloaded for this (R3). The same read gives the day's
                // customary day (CustomOfTheDay: payroll's keys, each organisation's customs read once), which
                // the days member and the absences' credited hours serve below. Fail-soft like the R10
                // scalar above: the S34 data-integrity fail-loud (profile row without a covering
                // agreement row) must never 500 a read — that day serves null and no custom, and the
                // save-path guards keep fail-louding.
                var customs = consumptionCalculator.CustomReader();
                var basisByDate = new Dictionary<DateOnly, StatsTid.Backend.Api.Services.ConsumptionCalculator.DayBasis>();
                var consumptionBasis = new List<SkemaDayHoursRow>(daysInMonth);
                for (var basisDay = monthStart; basisDay <= monthEnd; basisDay = basisDay.AddDays(1))
                {
                    StatsTid.Backend.Api.Services.ConsumptionCalculator.DayBasis basis;
                    try
                    {
                        basis = await consumptionCalculator.DayBasisAsync(
                            employeeId, basisDay, user.PrimaryOrgId, customs, ct);
                    }
                    catch (EmployeeProfileNotFoundException)
                    {
                        basis = default;
                    }
                    basisByDate[basisDay] = basis;
                    consumptionBasis.Add(new SkemaDayHoursRow(basisDay, RoundBasis(basis.Planned)));
                }

                // ── The saved absence rows, each with the hours its day credits it (S150 DV-9) ──
                // Per day: DayAllocation over the day's stored rows in event-id order (QuotaUseDeriver.AllocateDay,
                // the call the recorded use is derived with), the day's planned hours, the worked figure the
                // stored-day derivation reads (the larger of the day's project hours and its interval hours,
                // QuotaUseDeriver's) and the customary day's claim (a custom whose hours cannot be computed claims 0,
                // W2d-4). A day no dated profile covers serves null.
                var creditedByEventId = new Dictionary<Guid, decimal?>();
                foreach (var absenceDay in absencesRows.GroupBy(r => r.Date))
                {
                    var dayRows = absenceDay.ToList();
                    var dayBasis = basisByDate.GetValueOrDefault(absenceDay.Key);
                    if (dayBasis.Planned is not { } planned)
                    {
                        foreach (var row in dayRows)
                            creditedByEventId[row.EventId] = null;
                        continue;
                    }

                    var worked = Math.Max(
                        entriesRows.Where(e => e.Date == absenceDay.Key).Sum(e => e.Hours),
                        workTimeRows.Where(w => w.Date == absenceDay.Key).Sum(w =>
                            WorkClock.DayHours(w.Intervals.Select(i => (i.Start, i.End)))));
                    var allocated = StatsTid.Backend.Api.Services.QuotaUseDeriver.AllocateDay(
                        RoundBasis(planned)!.Value, worked, dayBasis.Custom.Credit,
                        dayRows.Select(r => new StatsTid.Backend.Api.Services.QuotaUseRow(r.EventId, r.AbsenceType, r.Hours, r.Feriedage))
                            .ToList()).Allocated;
                    for (var k = 0; k < dayRows.Count; k++)
                        creditedByEventId[dayRows[k].EventId] = allocated[k];
                }

                var absences = absencesRows
                    .Select(e => new SkemaAbsenceRow(
                        Date: e.Date,
                        AbsenceType: e.AbsenceType,
                        Hours: e.Hours,
                        // S72 / TASK-7201 (R10) — the ADR-032 recorded per-absence feriedage,
                        // served verbatim from absences_projection (nullable passthrough: ADR-032
                        // persists null on zero-norm days / non-entitlement rows; the FE skips
                        // null-valued rows when summing — SPRINT-72 R10 / Reviewer N4).
                        Feriedage: e.Feriedage,
                        CreditedHours: creditedByEventId.GetValueOrDefault(e.EventId)))
                    .ToList();

                // The month's approval period, null when the month has none. SkemaApprovalInfo is its own record:
                // no record in ApprovalResponses.cs has the same members.
                var period = stamp.Month;

                // ── S72 / TASK-7201 — boundary-day workTime (SPRINT-72 R6 input) ──
                // EXACTLY three extra days — the last two days of the previous month and the first day
                // of the next month — so the client-side §J 11-hour rest analysis has the
                // adjacent registrations at month edges: a work end on the 1st is judged on the 24
                // hours before it, and the day before the 1st can be 23 hours long (QUAL-253). Same row
                // shape as `workTime`, in ascending date order; days without a registration serve no
                // row (consistent with the month array).
                // Each boundary day belongs to its own month, and a manager sees nothing of a month
                // the employee has not submitted (RES-002): for a leader-tier read boundary rows are
                // served only when their month is submitted, by the month gate's own predicate
                // (ApprovalVisibility.IsSubmittedToManager, above); one previous-month status decides
                // both previous days. The employee and HR-or-above get all three.
                // Read after the month gate above, so a leader refused there costs none of these reads.
                var prevBoundaryDay = monthStart.AddDays(-1);
                var nextBoundaryDay = monthEnd.AddDays(1);
                var servePrevBoundary = !leaderTierRead || ApprovalVisibility.IsSubmittedToManager(stamp.Previous?.Status);
                var serveNextBoundary = !leaderTierRead || ApprovalVisibility.IsSubmittedToManager(stamp.Next?.Status);
                var prevBoundaryRows = servePrevBoundary
                    ? await workTimeProjectionRepo.GetByEmployeeAndDateRangeAsync(
                        employeeId, monthStart.AddDays(-2), prevBoundaryDay, ct)
                    : Array.Empty<WorkTimeProjectionRow>();
                var nextBoundaryRows = serveNextBoundary
                    ? await workTimeProjectionRepo.GetByEmployeeAndDateRangeAsync(
                        employeeId, nextBoundaryDay, nextBoundaryDay, ct)
                    : Array.Empty<WorkTimeProjectionRow>();
                foreach (var row in prevBoundaryRows.Concat(nextBoundaryRows))
                    WorkClock.LogUnreadable(loggerFactory, employeeId, row.Date, row.Intervals);
                var boundaryWorkTime = prevBoundaryRows.Concat(nextBoundaryRows)
                    .Select(w => new SkemaWorkTimeDayRow(
                        Date: w.Date,
                        Intervals: w.Intervals.Select(ToIntervalRow).ToList()))
                    .ToList();

                // ── S0-4 — the minimum rest in force on each day of [monthStart, monthEnd + 1] (RR-7) ──
                // The screen's instant rest warning judges each work end by the minimum rest of its own date,
                // as the compliance check does; a finding can be dated monthEnd + 1 (a night shift begun on the
                // month's last day) and never before the month (ruling 17). The month's days use the daily-norm
                // rows' resolution (each day's own dated record, the full chain; null where no dated record covers
                // the day), so a lookup refusal fails the month through the Backend's one mapping (B4). A record gap
                // (a profile row without its agreement-code or organisation row) serves null on a weekend day or a
                // søgnehelligdag only: a working-day gap already fails the month through the daily-norm rows above
                // (5a ruling T8), which read no record on a day that carries no norm.
                // monthEnd + 1 never fails the month: its next OK version's configuration may not be published
                // yet, so no record or no configuration in force there serves null; an unreadable configuration
                // still propagates. Configuration values, not registrations: served to a leader too (RES-002). The same
                // per-day configurations give each day's flex daily credit cap below (days[]).
                var monthConfigs = await dailyNormCalculator.ResolveConfigsAsync(
                    employeeId, monthStart, monthEnd, user.PrimaryOrgId, ct);
                var minimumRest = monthConfigs
                    .Select(d => new SkemaDayHoursRow(d.Date, d.Config?.MinimumRestHours))
                    .ToList();
                decimal? nextBoundaryMinimumRest;
                try
                {
                    nextBoundaryMinimumRest = (await dailyNormCalculator.ResolveConfigsAsync(
                        employeeId, nextBoundaryDay, nextBoundaryDay, user.PrimaryOrgId, ct))[0].Config?.MinimumRestHours;
                }
                catch (NoConfigInForceException)
                {
                    // Ruling 17: a ruled catch of a lookup refusal (B4's exception), this type on this day only. The
                    // lookup's Error log line for this refusal is expected: the month is still served (5a ruling T11).
                    nextBoundaryMinimumRest = null;
                }
                minimumRest.Add(new SkemaDayHoursRow(nextBoundaryDay, nextBoundaryMinimumRest));

                // ── S150 P-3 — what the screen needs to count each day as payroll does (C3-R3, C3-R4) ──
                // Per day: the planned hours (the consumptionBasis figure), the customary day read above (a closure
                // day; a paid day off given to everyone with its hours unclipped, null when they cannot be computed,
                // W2d-4) and the flex membership of HR's dated record (null, or no record, is on; the resolution
                // payroll freezes). Read after the month gate, so a leader refused there costs none of these reads;
                // configuration, membership and credit figures of the month only, no employment date (ADR-040 D7).
                // The person's HR-facts rows overlapping the month are read in one statement, so every day is resolved
                // from one committed state, never a mix of before and after an HR write (S150 R-5a-142).
                // The day's flex daily credit cap (S150 R-5a-144) is the day's own configuration's, from monthConfigs
                // above: each day's own dated record, the same full-chain key (organisation, agreement, position, the
                // day's OK version) and the request's stretches the day's norm and planned hours are resolved from, the
                // configuration payroll freezes for the day (ADR-043 D12; R-D30). Every day a record covers carries it,
                // weekend days and søgnehelligdage included, as payroll caps work on them too; null where no cap is
                // configured or no record covers the day. Display only: the bound, the allocation and creditedHours
                // never read it.
                var hrFactsRows = await hrFactsRepo.GetOverlappingAsync(employeeId, monthStart, monthEnd, ct);
                var days = new List<SkemaDayRow>(daysInMonth);
                for (var factsDay = monthStart; factsDay <= monthEnd; factsDay = factsDay.AddDays(1))
                {
                    var dayBasis = basisByDate[factsDay];
                    days.Add(new SkemaDayRow(
                        Date: factsDay,
                        PlannedHours: RoundBasis(dayBasis.Planned),
                        ClosureDay: dayBasis.Custom.IsClosureDay,
                        CustomaryDay: dayBasis.Custom.IsPaidDayOff,
                        CustomaryDayHours: dayBasis.Custom.IsPaidDayOff ? dayBasis.Custom.Hours : 0m,
                        OnFlexScheme: StatsTid.Backend.Api.Services.FlexMembership.IsOnScheme(hrFactsRows, factsDay),
                        FlexDailyCreditCapHours: monthConfigs[factsDay.DayNumber - monthStart.DayNumber].Config?.FlexDailyCreditCapHours));
                }

                SkemaApprovalInfo? approval = period is not null
                    ? new SkemaApprovalInfo(
                        PeriodId: period.PeriodId,
                        Status: period.Status,
                        EmployeeDeadline: period.EmployeeDeadline,
                        ManagerDeadline: period.ManagerDeadline,
                        EmployeeApprovedAt: period.EmployeeApprovedAt,
                        RejectionReason: period.RejectionReason,
                        Version: period.Version,
                        BlankWeekdays: ApprovalVisibility.IsSubmittedToManager(period.Status)
                            ? period.BlankWeekdays
                            : Array.Empty<DateOnly>())
                    : null;

                // Compute deadlines. S140 / TASK-14004: the +2 / +5 offsets are no longer written
                // literally here — they come from InstitutionalDeadlines (SharedKernel), the ONE named
                // source of truth the send flow's stamping site and the new HR follow-up reads' computed
                // fallback also consume. The values are the owner-ratified PROVISIONAL institutional
                // defaults (SYSTEM_TARGET §G names cutoff dates as per-institution configuration that
                // does not exist yet); nothing about this read's behaviour changes.
                var (employeeDeadline, managerDeadline) = InstitutionalDeadlines.ForMonthEnd(monthEnd);

                // S120 / TASK-12000 — named record (BYTE-IDENTICAL wire JSON; the skema family
                // carries NO ruled delta).
                return Results.Ok(new SkemaMonthResponse(
                    Year: year,
                    Month: month,
                    DaysInMonth: daysInMonth,
                    Projects: projects.Select(p => new ProjectResponse(
                        ProjectId: p.ProjectId,
                        ProjectCode: p.ProjectCode,
                        ProjectName: p.ProjectName,
                        SortOrder: p.SortOrder)).ToList(),
                    AbsenceTypes: absenceTypes,
                    Entries: entries,
                    Absences: absences,
                    WorkTime: workTime,
                    DailyNorm: dailyNorm,
                    Approval: approval,
                    EmployeeDeadline: employeeDeadline,
                    ManagerDeadline: managerDeadline,
                    // ── S72 / TASK-7201 additive fields (ALL existing fields above are
                    // byte-unchanged; the redesigned FE consumes these four) ──
                    RowPreferences: rowPreferences,
                    Catalogs: catalogs,
                    BoundaryWorkTime: boundaryWorkTime,
                    FullDayNormAtMonthEnd: fullDayNormAtMonthEnd,
                    // ── S73 / TASK-7301 additive field (SPRINT-73 R3) ──
                    ConsumptionBasis: consumptionBasis,
                    // ── S0-4 — the minimum rest in force per day (RR-7, ruling 17) ──
                    MinimumRest: minimumRest,
                    // ── S150 P-3 — each day's planned hours, customary day and flex membership ──
                    Days: days,
                    // The rows served above, before anything is dropped from them, and the month served beside them.
                    MonthToken: StatsTid.Backend.Api.Services.MonthContent.From(
                        entriesRows, absencesRows, workTimeRows, period).Token()));
            }
        }).RequireAuthorization("EmployeeOrAbove")
        .Produces<SkemaMonthResponse>(StatusCodes.Status200OK) // S120 / TASK-12000
        .Produces(StatusCodes.Status409Conflict); // the month kept changing while it was read (QUAL-309)

        // ── POST /api/skema/{employeeId}/save — Batch save entries and absences ──

        app.MapPost("/api/skema/{employeeId}/save", async (
            string employeeId,
            SaveSkemaRequest request,
            UserRepository userRepo,
            UserAgreementCodeRepository userAgreementCodeRepo,
            ApprovalPeriodRepository approvalRepo,
            // S136 / TASK-13603 — the in-lock employment-window read (ADR-040 D1–D3; the
            // (conn, tx) surface only — the SharedKernel self-managed twin would read OUTSIDE
            // the advisory lock). See the in-lock gate inside the transaction below.
            IEmploymentWindowResolverInTx employmentWindowResolver,
            EntitlementConfigRepository entitlementConfigRepo,
            EntitlementBalanceRepository entitlementBalanceRepo,
            ProjectRepository projectRepo,
            // S59 / TASK-5907 — per-employee CHILD_SICK eligibility (dated read) for the
            // pre-transaction absence eligibility gate.
            EmployeeEntitlementEligibilityRepository eligibilityRepo,
            IHttpClientFactory httpClientFactory,
            // S27 TASK-2706 atomic POST: state-change site moved off
            // IEventStore.AppendAsync and onto IOutboxEnqueue.EnqueueAndReturnIdAsync
            // (ADR-018 D3). The outer transaction wraps every event emit + the
            // entitlement_balances UPDATE + the projection INSERTs together so
            // a quota breach (SkemaQuotaBreachException) rolls back the entire
            // bundle (TASK-2706 (d) bundle-rollback semantic). Projection writes
            // happen inside the same tx (sync-in-tx, ADR-018 D12) so the GET
            // handler above sees this save's rows immediately on the next read.
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            TimeEntryProjectionRepository timeEntryProjectionRepo,
            AbsenceProjectionRepository absenceProjectionRepo,
            WorkTimeProjectionRepository workTimeProjectionRepo,
            // S148 / TASK-14840 (addendum A1 D-5, NR-A5) — one audit_projection row per cell clear,
            // written in this save's transaction (ADR-026 D2 endpoint-direct dispatch).
            IAuditProjectionMapper<TimeEntryCleared> timeEntryClearedAuditMapper,
            IAuditProjectionMapper<AbsenceCleared> absenceClearedAuditMapper,
            IAuditProjectionMapper<WorkTimeCleared> workTimeClearedAuditMapper,
            AuditProjectionRepository auditRepo,
            // S60 / TASK-6005 — dated employment profile for the part_time_fraction used in
            // the MONTHLY_ACCRUAL earned-to-date / bookableLimit computation.
            IEmploymentProfileResolver profileResolver,
            // S81 / TASK-8102 (R1) — year-start-aligned dated entitlement-config resolution for the
            // pre-transaction quota validation (the GRACEFUL family; mirrors the year-overview path).
            DatedEntitlementConfigResolverFactory datedConfigResolverFactory,
            // ADR-032 consumption calculator, the per-day basis (composes DailyNormCalculator, the shared
            // norm seam). Before the lock: the D3 per-day norm cap, the full-day guard and the advisory
            // quota figures. Inside the lock, on this save's (conn, tx) (S150 R19): the basis the guards,
            // the day bound and the child's-sick check read, and the planned hours of step 2c's derivation
            // (QuotaUseDeriver.DeriveDay), whose figure is what AbsenceRegistered.Feriedage records and
            // the balance change sums.
            StatsTid.Backend.Api.Services.ConsumptionCalculator consumptionCalculator,
            // S150 P-4 — the touched days' quota use re-derived, and the open / settled-year apply steps
            // (QuotaUseDeriver); a settled year's withheld use is reported on HR's worklist.
            StatsTid.Backend.Api.Services.QuotaUseDeriver quotaUseDeriver,
            HrBackdateWorklistRepository worklistRepo,
            OrgScopeValidator scopeValidator,
            // S147 / TASK-14710 (QUAL-230 T5a point 3) — the departed-subject write floor's date
            // (read ONCE below, PAT-028) and its refusal log.
            TimeProvider timeProvider,
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // S147 / TASK-14710 (PAT-028) — THE single business-date read for this save; both
            // DepartedSubjectWriteFloor checks below (the advisory pre-check and the in-lock
            // re-check) use it.
            var today = CopenhagenBusinessDate.Today(timeProvider);

            // Employee can only save own data
            if (actor.ActorRole == StatsTidRoles.Employee && employeeId != actor.ActorId)
                return Results.Json(new { error = "Access denied", reason = "Employee can only save own data" }, statusCode: 403);

            // SEC-062 — set below for a save on another person's behalf (the actor is not the subject):
            // the organisation the scope check authorised, which the organisation-drift guard in the
            // transaction compares with the subject's locked row. A save of one's own data takes no row
            // lock and meets no guard (the self exemption, as the write floor's).
            var saveOnBehalf = false;
            string? saveAuthorisedOrgId = null;

            if (actor.ActorRole != StatsTidRoles.Employee)
            {
                // ── S124 / TASK-12404 — owner ruling 2026-07-30 ──────────────────────────────
                // "A manager can never edit an employee's registrations. Only HR and admins can."
                //
                // Before this, ANY non-Employee actor whose org-scope covered the target could write
                // another employee's time data — which includes LocalLeader. The floor lifts that to
                // LocalHR-or-above (LocalHR / LocalAdmin / GlobalAdmin) via the EXISTING per-scope
                // roleFloor mechanism (OrgScopeValidator:88-91): a scope below the floor never admits,
                // so a mixed-role actor's LEADER scope cannot carry the write while their HR scope,
                // if any, still can.
                //
                // SELF IS EXEMPT, and that exemption is load-bearing: a LocalLeader is also an
                // employee who registers their OWN time. They are not Employee-role, so they fall
                // through to this scope branch — applying the HR floor unconditionally would have
                // locked every leader out of their own timesheet.
                //
                // READS are untouched. A leader must still review the full month grid of a submitted
                // period (TASK-12403) — this narrows WRITES only.
                //
                // ── S136 / TASK-13603 — TERMINATED-INCLUSIVE validator swap (ADR-040 D3) ─────────
                // Surface 3 of the S70 R9c allowlist extension this task makes (mandatory
                // Security-invariant review; surfaces 1+2 were on POST /api/time-entries, retired
                // in S148). The shared
                // ValidateEmployeeAccessAsync resolves its target ACTIVE-ONLY, so a deactivated
                // leaver 403'd ("Target employee not found") even for in-scope HR BEFORE the subject
                // read below could 404 — locking HR out of the routine final-month correction (the
                // leaver's last in-window facts). The IncludingTerminated validator is
                // behavior-identical for ACTIVE targets under the same writeFloor (the S124 floor +
                // self-exemption above are byte-preserved) and admits a TERMINATED subject only via
                // its R9b/R9f1 gates: the ADMITTING scope must itself be LocalHR or above.
                // Employee-role actors never reach this branch (handled above); an actor with no
                // role or only Employee scopes is admitted to nobody's record but their own (SEC-077).
                var writeFloor = string.Equals(employeeId, actor.ActorId, StringComparison.Ordinal)
                    ? null
                    : StatsTidRoles.LocalHR;
                var (allowed, reason, authorisedOrgId) = await scopeValidator.ValidateEmployeeAccessIncludingTerminatedWithOrgAsync(
                    actor, employeeId, writeFloor, ct);
                if (!allowed)
                    return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

                // A floor is set exactly when the actor is not the subject.
                saveOnBehalf = writeFloor is not null;
                saveAuthorisedOrgId = authorisedOrgId;
            }

            // Get employee profile for agreement info.
            //
            // ── S136 / TASK-13603 — terminated-INCLUSIVE subject read (ADR-040 D3 / SEC-046) ─────
            // Was the ACTIVE-ONLY GetByIdAsync, which 404'd a deactivated leaver for EVERYONE — HR
            // included (the accident the validator swap above un-blocks), and 404'd the terminated
            // SELF only by that same accident rather than by decision. The R9c terminated-inclusive
            // read resolves the leaver's row so HR CAN write in-window facts for them; the explicit
            // D3 role floor below is what refuses everyone else, deliberately.
            var user = await userRepo.GetByIdIncludingTerminatedAsync(employeeId, ct);
            if (user is null)
                return Results.NotFound(new { error = "Employee not found" });

            // ADR-040 D3: the SELF-EXEMPTION YIELDS TO SUBJECT DEACTIVATION. is_active governs
            // login/session for the ACTOR; the SUBJECT's deactivation state selects the write
            // floor — HROrAbove, even when subject == actor (a deactivated self is not exempt; the
            // SEC-046 rule, one predicate across both registration writers). Employee-role actors
            // bypass the scope validator entirely (the own-data branch above), so THIS check is the
            // load-bearing one for them; for non-Employee actors the IncludingTerminated validator
            // already enforced the stronger PER-SCOPE floor (R9f1) — this primary-role re-check is
            // defense-in-depth there and can still refuse an actor the validator let through: R9b's
            // primary-role gate covers only a deactivated row, so for a subject inside the manager's
            // grace (still active, past their last day) a mixed-role token passes the validator and
            // is refused here by the primary-role arm, the outcome R9b intends (S147 TASK-14710
            // review N-3).
            //
            // S136 Step-5a (Codex BLOCKER 1) — this pre-transaction check is the ADVISORY FAST
            // PATH (advisory-then-authoritative, the house pattern the month-lock fast path below
            // already follows): it reads on a pooled connection, outside the write transaction and
            // outside EmployeeConsumptionLock, so a deactivation that commits while this request
            // waits on the lock is invisible to it. The AUTHORITATIVE D3 floor is the in-lock
            // subject-state re-check inside the transaction below.
            //
            // S147 / TASK-14710 (QUAL-230 T5a point 3; R-21, R-24; OQ-2) — the D3 test
            // (`!IsActive && below LocalHR`) is REPLACED by the shared DepartedSubjectWriteFloor:
            // refuse when the subject has DEPARTED (deactivated, OR their last day employed lies
            // before today) AND (the actor IS the subject OR the actor is below LocalHR). Why: under
            // the owner's 5-day manager grace a leaver stays is_active until D+6, so the old test
            // would let a token issued on D keep saving the leaver's own month; their own access must
            // end on D+1, whatever their role. HR saving for someone else who has left is unchanged.
            // The date-free 403 body follows the clause that fired (S147 fix-up 1): departed-self →
            // DepartedSubject.DenyReason; the role arm → D3's sentence, unchanged. The log names it.
            var advisoryFloorClause = DepartedSubjectWriteFloor.RefusingClause(user, actor, today);
            if (advisoryFloorClause is not null)
                return DepartedSubjectWriteFloor.Refusal(
                    loggerFactory, actor, user.UserId, advisoryFloorClause, "POST /api/skema/{employeeId}/save");

            // Check approval period status
            var daysInMonth = DateTime.DaysInMonth(request.Year, request.Month);
            var monthStart = new DateOnly(request.Year, request.Month, 1);
            var monthEnd = new DateOnly(request.Year, request.Month, daysInMonth);

            // S34 / TASK-3411 — ADR-023 D2 binding cutover for agreement_code on past-month
            // saves. Employees can edit prior-period Skema entries before manager approval;
            // for those saves, the quota/entitlement validation + the AgreementCode field
            // stamped onto TimeEntryRegistered / AbsenceRegistered events MUST reflect the
            // agreement that was in effect on the first day of the month being saved — not
            // today's live cache. Without this, an AC → HK switch today would cause last
            // month's vacation save to validate against (and be stamped with) HK's quota
            // rules instead of AC's.
            //
            // ADR-023 D3 (Skema POST = graceful-fallback consumer): null dated lookup falls
            // through to live `user.AgreementCode`. Defensive only — TASK-3403 backfill
            // covers every user — but the fallback keeps the POST functional in the edge
            // case where a user is created after the period being saved.
            //
            // Quota-breach 422 trichotomy (S26 / ADR-018 D13 — atomic-rollback + 422 + clean
            // state + read-your-write) is preserved: this cutover only changes which row of
            // entitlement_configs is selected for validation; the atomic-tx wrap, the
            // SkemaQuotaBreachException → 422 mapping, and the projection RYW guarantee are
            // unchanged.
            var pastEffectiveAgreementCode = await userAgreementCodeRepo.GetByUserIdAtAsync(
                employeeId, monthStart, ct);
            var agreementCode = pastEffectiveAgreementCode ?? user.AgreementCode;

            // S127 / TASK-12704 — this is the PRE-TRANSACTION fast path, and it is advisory: it reads
            // on its own connection, outside the write transaction and outside EmployeeConsumptionLock,
            // so a send that commits between here and the write is invisible to it. The AUTHORITATIVE
            // check is the in-lock re-read inside the transaction below. Both route through
            // IsPeriodLockedForSave / PeriodLockedForSaveConflict so they cannot drift.
            var period = await approvalRepo.GetByEmployeeAndPeriodAsync(employeeId, monthStart, monthEnd, ct);
            if (ApprovalPeriodSaveLock.IsPeriodLockedForSave(period))
                return ApprovalPeriodSaveLock.PeriodLockedForSaveConflict(period!);

            // The cells this save empties (request.Cleared; owner Q2, addendum A1 D-1). Each passes
            // every gate the save has, in the save's order, before any write (D-2): the checks below,
            // the employment-window gate and the approval re-read inside the lock.
            var clearedEntries = request.Cleared?.Entries ?? Array.Empty<SkemaClearedEntry>();
            var clearedAbsences = request.Cleared?.Absences ?? Array.Empty<SkemaClearedAbsence>();
            var clearedWorkTime = request.Cleared?.WorkTime ?? Array.Empty<SkemaClearedWorkTimeDay>();

            // ── Cell shape (S145 A0, R24; owner Q2) ──
            // A Skema save REPLACES each posted cell (see the insert loops below), and EMPTIES each
            // cleared one, so every posted cell must carry a real value and every cell must have one
            // meaning. These shapes are refused with a plain 400, for EVERY cell of the save BEFORE
            // anything else happens (before the rule-engine call, the advisory lock and the
            // transaction), so one bad cell fails the whole save and nothing is written:
            //   (1) posted hours <= 0, for an entry or an absence. A 0-hour CURRENT row would be
            //       counted by the strand check, served by the GETs and emitted as a 0-hour
            //       NORMAL_HOURS line, so a cell never stores 0: emptying it is a clear (the
            //       Cleared member), which inserts no row at all. 0 never means "remove" here, so a
            //       hand-built or stale request carrying 0 cannot delete silently.
            //       Judged as the hours are stored (CellHoursAsStored): 0.00001 would be a 0 row.
            //       Nor more than 24: "730" typed for 7:30 is not 730 hours. An absence has the limit
            //       too, because the day's planned hours cap it only where a dated profile covers the
            //       day.
            //   (2) an entry, posted or cleared, whose projectCode is null, empty or whitespace
            //       (IsNullOrWhiteSpace). `required string` only demands that the property is
            //       PRESENT, so an explicit JSON null passes model binding and would key a cell by
            //       no task at all.
            //   (3) a cell both posted and cleared, or cleared twice, in one save
            //       (skema_cell_cleared_and_posted, skema_cell_cleared_twice), naming the date and
            //       the cell key: one save says one thing about a cell.
            // The cell date echoed back is the request's own registration date, never an
            // employment date (ADR-040 D7).
            foreach (var entry in request.Entries ?? Array.Empty<SkemaEntry>())
            {
                if (string.IsNullOrWhiteSpace(entry.ProjectCode))
                    return Results.BadRequest(new
                    {
                        error = "skema_entry_project_code_missing",
                        date = entry.Date,
                        message = $"Registreringen for {entry.Date:dd-MM-yyyy} mangler en projektkode."
                    });
                if (CellHoursAsStored(entry.Hours) <= 0m)
                    return Results.BadRequest(new
                    {
                        error = "skema_cell_hours_not_positive",
                        date = entry.Date,
                        projectCode = entry.ProjectCode,
                        hours = entry.Hours,
                        message = $"Timer for {entry.Date:dd-MM-yyyy} skal være større end 0."
                    });
                if (entry.Hours > 24m)
                    return Results.BadRequest(new
                    {
                        error = "skema_cell_hours_over_24",
                        date = entry.Date,
                        projectCode = entry.ProjectCode,
                        hours = entry.Hours,
                        message = $"Timer for {entry.Date:dd-MM-yyyy} kan højst være 24."
                    });
            }
            foreach (var absence in request.Absences ?? Array.Empty<SkemaAbsence>())
            {
                if (CellHoursAsStored(absence.Hours) <= 0m)
                    return Results.BadRequest(new
                    {
                        error = "skema_cell_hours_not_positive",
                        date = absence.Date,
                        absenceType = absence.AbsenceType,
                        hours = absence.Hours,
                        message = $"Timer for {absence.Date:dd-MM-yyyy} skal være større end 0."
                    });
                if (absence.Hours > 24m)
                    return Results.BadRequest(new
                    {
                        error = "skema_cell_hours_over_24",
                        date = absence.Date,
                        absenceType = absence.AbsenceType,
                        hours = absence.Hours,
                        message = $"Timer for {absence.Date:dd-MM-yyyy} kan højst være 24."
                    });
            }
            foreach (var cleared in clearedEntries)
            {
                if (string.IsNullOrWhiteSpace(cleared.ProjectCode))
                    return Results.BadRequest(new
                    {
                        error = "skema_entry_project_code_missing",
                        date = cleared.Date,
                        message = $"Registreringen for {cleared.Date:dd-MM-yyyy} mangler en projektkode."
                    });
            }

            // (3) One meaning per cell. The sets built here are the cleared cells every later step
            // keys on (the replaced-feriedage read, the bound, the child's-sick judge, the clears).
            var postedEntryCells = new HashSet<(DateOnly Date, string ProjectCode)>(
                (request.Entries ?? Array.Empty<SkemaEntry>()).Select(e => (e.Date, e.ProjectCode)));
            var clearedEntryCells = new HashSet<(DateOnly Date, string ProjectCode)>();
            foreach (var cleared in clearedEntries)
            {
                var cell = (cleared.Date, cleared.ProjectCode);
                if (postedEntryCells.Contains(cell) || !clearedEntryCells.Add(cell))
                    return Results.BadRequest(new
                    {
                        error = postedEntryCells.Contains(cell) ? "skema_cell_cleared_and_posted" : "skema_cell_cleared_twice",
                        date = cleared.Date,
                        projectCode = cleared.ProjectCode,
                        message = $"Projektet {cleared.ProjectCode} den {cleared.Date:dd-MM-yyyy} må kun gemmes eller fjernes én gang pr. gemning."
                    });
            }
            var postedAbsenceCells = new HashSet<(DateOnly Date, string AbsenceType)>(
                (request.Absences ?? Array.Empty<SkemaAbsence>()).Select(a => (a.Date, a.AbsenceType)));
            var clearedAbsenceCells = new HashSet<(DateOnly Date, string AbsenceType)>();
            foreach (var cleared in clearedAbsences)
            {
                var cell = (cleared.Date, cleared.AbsenceType);
                if (postedAbsenceCells.Contains(cell) || !clearedAbsenceCells.Add(cell))
                    return Results.BadRequest(new
                    {
                        error = postedAbsenceCells.Contains(cell) ? "skema_cell_cleared_and_posted" : "skema_cell_cleared_twice",
                        date = cleared.Date,
                        absenceType = cleared.AbsenceType,
                        message = $"Fraværet {cleared.AbsenceType} den {cleared.Date:dd-MM-yyyy} må kun gemmes eller fjernes én gang pr. gemning."
                    });
            }
            var postedWorkTimeDates = new HashSet<DateOnly>(
                (request.WorkTime ?? Array.Empty<SkemaWorkTimeDay>()).Select(d => d.Date));
            var clearedWorkTimeDates = new HashSet<DateOnly>();
            foreach (var cleared in clearedWorkTime)
            {
                if (postedWorkTimeDates.Contains(cleared.Date) || !clearedWorkTimeDates.Add(cleared.Date))
                    return Results.BadRequest(new
                    {
                        error = postedWorkTimeDates.Contains(cleared.Date) ? "skema_cell_cleared_and_posted" : "skema_cell_cleared_twice",
                        date = cleared.Date,
                        message = $"Arbejdstiden den {cleared.Date:dd-MM-yyyy} må kun gemmes eller fjernes én gang pr. gemning."
                    });
            }

            // ── Entry/absence date-range validation (S145 / Step 7a B-1, R-128) ──
            // The sibling of the S56 work-time check below, for the same reason: the approval-lock
            // check above is scoped to the REQUESTED month, so a date outside [monthStart, monthEnd]
            // would be written without that lock governing it. Since S145 (TASK-14507) a save
            // REPLACES the cell it posts, and the mark-superseded statements
            // (TimeEntryProjectionRepository / AbsenceProjectionRepository.MarkSupersededSkemaCellSql)
            // key on employee, date, task or absence type, and source, with NO period condition. So
            // an October save carrying a September cell would retire and rewrite a cell of an
            // already APPROVED or exported September, whose recorded hours payroll reads (R14).
            // Refused here, before the rule-engine call, the advisory lock and the transaction, so
            // nothing is written and no event is emitted. With the work-time check below, all three
            // arrays (Entries, Absences, WorkTime) are now month-bounded. A clear retires with the
            // same unbounded mark, so every cleared date is held to the month too, one code for all
            // three cleared arrays (addendum A1 D-1 rule 1). The date in the message is the request's
            // own registration date, never an employment date (ADR-040 D7).
            foreach (var cellDate in (request.Entries ?? Array.Empty<SkemaEntry>()).Select(e => e.Date)
                .Concat((request.Absences ?? Array.Empty<SkemaAbsence>()).Select(a => a.Date))
                .Concat(clearedEntries.Select(c => c.Date))
                .Concat(clearedAbsences.Select(c => c.Date))
                .Concat(clearedWorkTime.Select(c => c.Date)))
            {
                if (cellDate < monthStart || cellDate > monthEnd)
                    return Results.BadRequest(new
                    {
                        error = "skema_cell_date_out_of_range",
                        message = $"Skema date {cellDate:yyyy-MM-dd} is outside the requested period {request.Year}-{request.Month:D2}."
                    });
            }

            // ── Work-time date-range validation (S56 / Step 7a BLOCKER fix) ──
            // The approval-lock check above is scoped to the REQUESTED month. Reject any
            // work-time day outside [monthStart, monthEnd] up front (before the tx) so that
            // lock governs every written date. Without this, a save targeting an unlocked
            // month could smuggle in a date belonging to an already-approved/locked month and
            // overwrite its work_time_projection row, bypassing the period lock. (Since S145
            // Step 7a the Entries and Absences arrays are held to the same month, just above.)
            if (request.WorkTime is not null)
            {
                foreach (var day in request.WorkTime)
                {
                    if (day.Date < monthStart || day.Date > monthEnd)
                        return Results.BadRequest(new
                        {
                            error = "work_time_date_out_of_range",
                            message = $"Work-time date {day.Date:yyyy-MM-dd} is outside the requested period {request.Year}-{request.Month:D2}."
                        });

                    // ── S58 TASK-5802 per-day work-time bounds (Arbejdstid only) ──
                    // Authoritative guard mirroring the inline absence "exceed norm day"
                    // cap below: a physical input invariant (24h/day), NOT an agreement/OK
                    // rule, so it stays in the Backend endpoint — no rule-engine hop.
                    // A day's worked time is its clock periods alone (ADR-043 D10, D-2.4), so
                    // two checks, in order: (2) intervals on a day cannot overlap (each
                    // interval would otherwise double-count); (3) the day's interval hours
                    // cannot exceed 24h. Exactly 24,0 t is allowed. There is no check (1):
                    // it guarded manual hours, which are retired; the labels are kept so
                    // existing cites stay valid.

                    // Every period must be readable (WorkClock; QUAL-276): what is checked below is
                    // exactly what is stored. A period sent as JSON null is unreadable too.
                    var parsedIntervals = new List<(TimeOnly Start, TimeOnly End)>();
                    foreach (var iv in day.Intervals ?? Array.Empty<SkemaWorkInterval>())
                    {
                        if (!WorkClock.TryReadInterval(iv?.Start, iv?.End, out TimeOnly start, out TimeOnly end))
                            return Results.BadRequest(new
                            {
                                error = "work_time_interval_unreadable",
                                date = day.Date,
                                message = $"Arbejdstiden for {day.Date:dd-MM-yyyy} har en arbejdsperiode, der ikke kan læses. Skriv start og slut som tt:mm, med slut efter start."
                            });
                        parsedIntervals.Add((start, end));
                    }

                    // (W-a, owner Q2; addendum A1 D-1 rule 5, NR-A3) A posted day must hold at least
                    // one period. A day is emptied by a clear (cleared.workTime),
                    // never by posting it empty: an empty day is what a client sends by mistake (a
                    // stale or mid-typing send), and the server does not read it as an intent to
                    // remove. It is also the work-time form of the posted-hours <= 0 rule above: no
                    // 0-hour day is ever stored.
                    if (parsedIntervals.Count == 0)
                        return Results.BadRequest(new
                        {
                            error = "skema_work_time_day_empty",
                            date = day.Date,
                            message = $"Arbejdstiden for {day.Date:dd-MM-yyyy} har ingen arbejdsperiode. En dag uden perioder fjernes, den gemmes ikke tom."
                        });

                    // (2) Overlapping intervals: sort by start, reject if any interval starts
                    // strictly before the previous one ends. Touching boundaries (==) are OK.
                    parsedIntervals.Sort((a, b) => a.Start.CompareTo(b.Start));
                    for (var i = 1; i < parsedIntervals.Count; i++)
                    {
                        if (parsedIntervals[i].Start < parsedIntervals[i - 1].End)
                            return Results.Json(new
                            {
                                error = "work_time_intervals_overlap",
                                date = day.Date,
                                message = $"Arbejdsperioderne for {day.Date:dd-MM-yyyy} overlapper hinanden."
                            }, statusCode: 422);
                    }

                    // (3) Total worked hours > 24, on interval hours alone. A backstop that no
                    // input and no test reaches today: WorkClock accepts hours 0-23
                    // only and check (2) refuses overlaps first, so a day's intervals top out at
                    // 86 399 s, which rounds to 24,00. It guards the 24-hour rule in case the
                    // interval parser changes.
                    var totalHours = WorkClock.DayHours(day.Intervals!.Select(i => (i.Start, i.End)));
                    if (totalHours > 24m)
                        return Results.Json(new
                        {
                            error = "work_time_exceeds_day",
                            date = day.Date,
                            totalHours,
                            maxHours = 24,
                            message = $"Arbejdstid for {day.Date:dd-MM-yyyy} må ikke overstige 24 timer (registreret: {FormatHoursMinutes(totalHours)})."
                        }, statusCode: 422);
                }
            }

            // ── The absence vocabulary gate (S147 / TASK-14708, QUAL-231; NR-4) ──
            // Every absence code must be one of the SharedKernel vocabulary (AbsenceTypes), each
            // classified exactly once in AbsenceClassification. Why: payroll passes the stored code
            // to the Rule Engine unchanged, and the engine credits or reduces by that one
            // classification. A code outside it would be saved, exported, and then silently count
            // as neither — exactly the kind of drift QUAL-231 was (Skema stored SICK_DAY and
            // CHILD_SICK_DAY while the engine's list spelled other codes). The grid only posts
            // codes it was served, so this refuses a hand-built or stale request. Refused here,
            // before any absence lookup, the rule-engine call, the advisory lock and the
            // transaction, so nothing is written. The body names the code, never a date (the gate
            // is about the code, not the day). A cleared code passes the same gate, and only it: a
            // clear is never refused because the agreement no longer offers the code (the per-code
            // and eligibility checks below judge posted rows), addendum A1 D-1 rule 3.
            foreach (var absenceType in (request.Absences ?? Array.Empty<SkemaAbsence>()).Select(a => a.AbsenceType)
                .Concat(clearedAbsences.Select(c => c.AbsenceType)))
            {
                if (!AbsenceClassification.IsKnown(absenceType))
                    return Results.Json(new
                    {
                        error = "absence_type_unknown",
                        absenceType,
                        message = $"Fraværstypen '{absenceType}' findes ikke."
                    }, statusCode: 422);
            }

            // ── Hours only on a real project (QUAL-318) ──
            // A posted entry's code must be an active project of the employee's current organisation,
            // the list Skema offers; hours on any other code would count without a row to show them.
            // Cleared entries are not checked, so hours on a project since closed, or left behind in a
            // former organisation, can always be removed. The check holds when it is made and takes no
            // lock: hours saved while the project is being closed equal hours saved just before.
            // On a save for somebody else it is the organisation the access check admitted: after a move
            // in between, the answer must not tell about the new organisation's projects.
            if (request.Entries is { Length: > 0 } postedEntries)
            {
                var activeProjectCodes = (await projectRepo.GetByOrgAsync(saveAuthorisedOrgId ?? user.PrimaryOrgId, ct))
                    .Select(p => p.ProjectCode).ToHashSet(StringComparer.Ordinal);
                foreach (var entry in postedEntries)
                {
                    if (!activeProjectCodes.Contains(entry.ProjectCode))
                        return Results.Json(new
                        {
                            error = "skema_project_unknown",
                            date = entry.Date,
                            projectCode = entry.ProjectCode,
                            message = $"Timerne den {entry.Date:dd-MM-yyyy} kan ikke gemmes: {entry.ProjectCode} er ikke et aktivt projekt i medarbejderens organisation."
                        }, statusCode: 422);
                }
            }

            // ── The child's-sick per-code check (QUAL-236) ──
            // A child's-sick code is saved only on a date whose own list offers it: the agreement
            // this save validates against (dated at the month start, above) under that date's OK
            // version, through the one read the catalogue makes (ChildSickCodesOfferedAsync). OK24
            // offers day 1 and 2; OK26 the call-home day and day 1 to 3; an agreement with no dated
            // CHILD_SICK row offers none. The grid posts only codes it was served, so this refuses a
            // hand-built or stale request (HK's day 3 under OK24, a call-home day under OK24).
            // After the vocabulary gate, so an unknown code still answers absence_type_unknown
            // first; before every other absence check, the rule-engine calls, the lock and the
            // transaction, so nothing is written. The body keeps the opt-in refusal's error and
            // shape, so the screen shows its Danish message, and adds kind = "child-sick-not-offered"
            // to tell the two apart; its date is the row's own registration date (ADR-040 D7).
            {
                var childSickOfferedByDate = new Dictionary<DateOnly, IReadOnlyList<string>>();
                foreach (var absence in request.Absences ?? Array.Empty<SkemaAbsence>())
                {
                    if (!StatsTid.SharedKernel.Config.DefaultEntitlementConfigs.ChildSickCodes.Contains(absence.AbsenceType))
                        continue;
                    if (!childSickOfferedByDate.TryGetValue(absence.Date, out var offered))
                    {
                        offered = await ChildSickCodesOfferedAsync(entitlementConfigRepo, agreementCode, absence.Date, ct);
                        childSickOfferedByDate[absence.Date] = offered;
                    }
                    if (!offered.Contains(absence.AbsenceType))
                        return Results.Json(new
                        {
                            error = "absence_type_not_eligible",
                            absenceType = absence.AbsenceType,
                            date = absence.Date,
                            message = $"{AbsenceTypeLabels.LabelFor(absence.AbsenceType)} kan ikke registreres den {absence.Date:dd-MM-yyyy}: overenskomsten giver ikke ret til den på denne dato.",
                            kind = "child-sick-not-offered",
                        }, statusCode: 422);
                }
            }

            // ── Per-day absence validation (S47 TASK-2C) ──
            // Reject early if the request contains duplicate absence types on the same day
            // or if total absence hours for any single day exceed the standard norm (7.4h).
            if (request.Absences is not null && request.Absences.Length > 0)
            {
                var absencesByDateAndType = request.Absences
                    .GroupBy(a => new { a.Date, a.AbsenceType });
                foreach (var group in absencesByDateAndType)
                {
                    if (group.Count() > 1)
                    {
                        return Results.Json(new
                        {
                            error = "Duplicate absence type on same day",
                            date = group.Key.Date,
                            absenceType = group.Key.AbsenceType,
                            count = group.Count(),
                        }, statusCode: 422);
                    }
                }

                // ── S66 / TASK-6603 — ADR-032 D3 per-day cap (replaces the flat 7.4 cap) ──
                // The day's total absence hours (all types — today's grouping) is capped at the
                // employee's planned hours for the day (fullDayHours; ADR-043 D2, PlannedHours.ForDay for
                // every norm model), not the flat 7.4h. A half-time employee's day caps at 3.7h; a full-time
                // 5-day employee at 7.4h where no office hours are set. fullDayHours resolution:
                //   • a working day with planned hours > 0 ⇒ that figure is the cap;
                //   • a weekend day or a søgnehelligdag (planned 0) ⇒ entitlement-consuming rows are
                //     rejected (you cannot consume a feriedag on a non-working day); NON-entitlement rows
                //     are capped here at the legacy flat 7.4 only (a sick/leave hour on a Saturday is not
                //     gated by an entitlement) — the paid-absence day bound below then refuses every hour
                //     of absence on a zero-planned day (QUAL-240, RQ-f), so none of these is saved;
                //   • no dated profile covering the day (null) ⇒ NOT enforced here — the existing
                //     anchor-422 family below (employment_profile_missing) owns that rejection;
                //     do NOT relax it.
                // This guard runs PRE-TX as fast advisory UX (a clean 422 before opening the tx);
                // the AUTHORITATIVE enforcement is the in-lock re-derivation + CheckAndAdjustAsync
                // (a stale norm here is benign — the in-lock guard re-enforces). Kept pre-tx (not
                // folded into the lock) so the common reject path stays a cheap pre-tx 422,
                // coherent with the sibling duplicate-type / day-norm / eligibility guards already
                // here; no coherence is lost because the in-lock path is the source of truth.
                // BESIDE this cap, not inside it, sits the paid-absence day bound (ADR-043 D2;
                // FindPaidAbsenceDayBoundBreachAsync, after the quota pre-check): this cap sums only
                // the request's own absences, of every type; the bound judges the day as it will
                // stand after the save (stored rows plus posted ones), every absence class that takes
                // room, against planned minus worked minus the customary day's credit, on every date
                // the save touches, absences or not. Both stay: this cap keeps its weekend answers and
                // its cheap 422 before the quota check. The bound runs after every refusal here, so on a
                // date both refuse this cap's body answers first.
                {
                    var absencesByDate = request.Absences.GroupBy(a => a.Date);
                    foreach (var dayGroup in absencesByDate)
                    {
                        var date = dayGroup.Key;
                        var fullDayHours = await consumptionCalculator.FullDayHoursAsync(
                            employeeId, date, user.PrimaryOrgId, ct);

                        // No-profile day: defer to the anchor-422 family (do not enforce here).
                        if (fullDayHours is null)
                            continue;

                        if (fullDayHours.Value > 0m)
                        {
                            // Working day: total hours (all types) capped at the day's planned hours.
                            // S73 / TASK-7301 (H1) — cap against the SAME RoundBasis-rounded basis
                            // the full-day rule + served consumptionBasis use (one rounding site, no
                            // second convention), so the exact full omsorgsdag is bookable. Every
                            // basis is already at 2 decimals half to even (PlannedHours.ForDay,
                            // S150 R-5a-7), so the projection keeps it unchanged.
                            var cappedHours = RoundBasis(fullDayHours)!.Value;
                            var totalHours = dayGroup.Sum(a => a.Hours);
                            if (totalHours > cappedHours)
                                return Results.Json(new
                                {
                                    error = "Total absence hours exceed norm day",
                                    date,
                                    totalHours,
                                    maxHours = cappedHours,
                                }, statusCode: 422);
                        }
                        else
                        {
                            // Zero-planned day (a weekend day or a søgnehelligdag): entitlement-consuming
                            // rows cannot be booked (no feriedag is consumable on a non-working day, RQ-f).
                            // Non-entitlement rows keep the legacy flat-7.4 cap here; the day bound
                            // refuses them after it.
                            var offendingRows = dayGroup
                                .Where(a => GetEntitlementType(a.AbsenceType) is not null)
                                .ToList();
                            if (offendingRows.Count > 0)
                                return Results.Json(new
                                {
                                    error = "Entitlement absence on a non-working day",
                                    date,
                                    absenceTypes = offendingRows.Select(a => a.AbsenceType).ToArray(),
                                    message = $"Ferie/særlige feriedage kan ikke registreres på en arbejdsfri dag ({date:dd-MM-yyyy}).",
                                }, statusCode: 422);

                            var nonEntitlementHours = dayGroup.Sum(a => a.Hours);
                            if (nonEntitlementHours > StandardDayHours)
                                return Results.Json(new
                                {
                                    error = "Total absence hours exceed norm day",
                                    date,
                                    totalHours = nonEntitlementHours,
                                    maxHours = StandardDayHours,
                                }, statusCode: 422);
                        }
                    }
                }

                // ── S73 / TASK-7301 — the R2 FULL-DAY-ONLY guard (pre-tx advisory mirror) ──
                // Owner ruling D-A (2026-06-13): CARE_DAY + SENIOR_DAY are whole days. For an
                // absence row that is a whole day (IsWholeDay: its entitlement type's dated
                // entitlement_configs.full_day_only, read DATED per ROW at the absence date via the
                // SENIOR_DAY GetByTypeAtAsync anchor precedent — NOT the quota read's year-start
                // anchor — OR a whole-day code by D-A even where no config covers the date, S150
                // R-5a-35), the row's hours
                // must equal the day's planned hours EXACTLY (2-dec via the shared
                // RoundBasis site; the SAME ConsumptionCalculator path as the D3 cap above,
                // for every norm model). Otherwise: typed 422
                // `absence_full_day_only` carrying requiredHours (== the month GET's served
                // consumptionBasis value for the day — the R3 identity).
                //
                // Placement (deliberate): AFTER the D3 norm cap, so a full day PLUS any other
                // same-day absence keeps surfacing the total-cap 422 (the D-A ratified
                // arithmetic consequence: a full omsorgsdag/seniordag is the day's ONLY
                // absence; same-day WORK hours remain legal — work entries are not absences
                // and never enter this guard). Skips what the sibling guards own: a null basis
                // (no dated profile) → the anchor-422 employment_profile_missing family below;
                // a zero basis (a weekend day or a søgnehelligdag) → the D3 non-working-day 422
                // above already rejected every entitlement row. Like its D3 sibling this pre-tx site is the
                // cheap advisory mirror; the in-lock B3 re-check inside the save tx is the
                // AUTHORITATIVE enforcement point (the S70 B1 in-lock re-evaluation lesson).
                {
                    var fullDayFlagCache = new Dictionary<(string EntitlementType, DateOnly Date), bool>();
                    var fullDayBasisCache = new Dictionary<DateOnly, decimal?>();
                    foreach (var absence in request.Absences)
                    {
                        if (GetEntitlementType(absence.AbsenceType) is not { } fdEntitlementType)
                            continue; // non-entitlement rows are never full-day gated.

                        if (!fullDayFlagCache.TryGetValue((fdEntitlementType, absence.Date), out var isFullDayOnly))
                        {
                            // S73 / TASK-7301 (H2) — resolve the OK version FROM the absence date
                            // (OkVersionResolver), NOT the live user.OkVersion: an OK26-current
                            // employee editing an OK24-dated absence must read the OK24 config row
                            // (the same temporal anchor as the AbsenceRegistered.OkVersion stamp at
                            // the emission site). The asOf date stays absence.Date.
                            var fdConfig = await entitlementConfigRepo.GetByTypeAtAsync(
                                fdEntitlementType, agreementCode,
                                OkVersionResolver.ResolveVersion(absence.Date), absence.Date, ct);
                            isFullDayOnly = fdConfig?.FullDayOnly ?? false;
                            fullDayFlagCache[(fdEntitlementType, absence.Date)] = isFullDayOnly;
                        }
                        // The dated flag, or a whole-day code by D-A (IsWholeDay; S150 R-5a-35).
                        if (!IsWholeDay(absence.AbsenceType, isFullDayOnly))
                            continue;

                        if (!fullDayBasisCache.TryGetValue(absence.Date, out var basis))
                        {
                            basis = await consumptionCalculator.FullDayHoursAsync(
                                employeeId, absence.Date, user.PrimaryOrgId, ct);
                            fullDayBasisCache[absence.Date] = basis;
                        }
                        if (basis is null || basis.Value <= 0m)
                            continue; // null → anchor-422 family; zero → D3 non-working-day 422 above.

                        var requiredHours = RoundBasis(basis)!.Value;
                        if (absence.Hours != requiredHours)
                            return Results.Json(new
                            {
                                error = "absence_full_day_only",
                                absenceType = absence.AbsenceType,
                                date = absence.Date,
                                requiredHours,
                                message = AbsenceTypeLabels.FullDayOnlyMessage(absence.AbsenceType, requiredHours, absence.Date),
                            }, statusCode: 422);
                    }
                }

                // ── S59 / TASK-5907 per-employee eligibility gate (pre-transaction, atomic) ──
                // Authoritative reject-before-write check, alongside the duplicate/day-norm
                // guards above. Reads are dated as-of EACH absence's own date — NOT wall-clock
                // save time — so past-period saves and replays are deterministic (P4, ADR-020).
                // Anchor difference vs the GET filter is INTENTIONAL: GET (display) uses
                // month-end; POST (authoritative) uses absence.Date per row. They are not
                // required to agree mid-month (refinement line 19/20, SPRINT-59 TASK-5907).
                {
                    // SENIOR_DAY age gate is decided BY the rule engine (PAT-005 / ADR-002):
                    // the Backend only derives the integer age and passes MinAge +
                    // EmployeeAgeAsOfAbsenceDate; DOB never crosses the rule-engine boundary.
                    // S73 / TASK-7300 (R1): the NAMED rule-engine client — BaseAddress +
                    // Authorization/X-Correlation-Id forwarding are wired centrally in
                    // Program.cs (RuleEngineClient / RuleEngineHeaderForwardingHandler).
                    var seniorHttpClient = httpClientFactory.CreateClient(Http.RuleEngineClient.Name);
                    var seniorJsonOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

                    foreach (var absence in request.Absences)
                    {
                        var gateEntitlementType = GetEntitlementType(absence.AbsenceType);

                        // (a) CHILD_SICK — Backend fact-gate (not rule-engine logic): reject a
                        //     child's-sick code (DefaultEntitlementConfigs.ChildSickCodes, the
                        //     call-home day included; the entitlement mapping sends none of them to a
                        //     quota, QUAL-236) if the employee is ineligible as-of THIS absence's
                        //     date. Absent row ⇒ ineligible (same opt-in default as the GET filter).
                        if (StatsTid.SharedKernel.Config.DefaultEntitlementConfigs.ChildSickCodes.Contains(absence.AbsenceType))
                        {
                            var eligible = (await eligibilityRepo
                                .GetEligibleAsOfAsync(employeeId, "CHILD_SICK", absence.Date, ct)).Eligible;
                            if (!eligible)
                                return Results.Json(new
                                {
                                    error = "absence_type_not_eligible",
                                    absenceType = absence.AbsenceType,
                                    entitlementType = "CHILD_SICK",
                                    date = absence.Date,
                                    message = $"Medarbejderen er ikke berettiget til {AbsenceTypeLabels.LabelFor(absence.AbsenceType)} på {absence.Date:dd-MM-yyyy}."
                                }, statusCode: 422);
                        }

                        // (b) SENIOR_DAY — DOB-derived age gate, validated PER ROW (a 62nd
                        //     birthday falling mid-month correctly allows later-dated rows and
                        //     rejects earlier ones in the same save). Null DOB ⇒ fail-closed:
                        //     pass a null age so the rule engine rejects (it already fail-closes
                        //     on null age when MinAge is set, TASK-5904).
                        else if (string.Equals(gateEntitlementType, "SENIOR_DAY", StringComparison.Ordinal))
                        {
                            // S59 / Step-7a BLOCKER 2 — resolve the SENIOR_DAY config AS-OF THIS
                            // row's absence date (not the live/open row), so min_age is read at
                            // the same anchor as the per-row age computation below (determinism,
                            // P4 / ADR-020). Mirrors the dated quota read (GetByTypeAtAsync)
                            // further down. agreementCode is the past-effective code already
                            // resolved for this save (ADR-023 D2).
                            var seniorConfig = await entitlementConfigRepo.GetByTypeAtAsync(
                                "SENIOR_DAY", agreementCode, user.OkVersion, absence.Date, ct);
                            int? seniorMinAge = seniorConfig?.MinAge;

                            if (seniorMinAge is not null)
                            {
                                // Derived integer age as-of THIS row's date; null when DOB unknown.
                                int? ageAsOf = user.BirthDate is { } dob ? AgeAsOf(dob, absence.Date) : null;

                                var seniorRequest = new
                                {
                                    annualQuota = 0m,
                                    used = 0m,
                                    planned = 0m,
                                    carryoverIn = 0m,
                                    requestedDays = 0m,
                                    partTimeFraction = 1.0m,
                                    proRateByPartTime = false,
                                    isPerEpisode = false,
                                    perEpisodeLimit = (decimal?)null,
                                    minAge = seniorMinAge,
                                    employeeAgeAsOfAbsenceDate = ageAsOf
                                };

                                var seniorResponse = await seniorHttpClient.PostAsJsonAsync(
                                    "/api/rules/validate-entitlement", seniorRequest, seniorJsonOptions, ct);
                                if (!seniorResponse.IsSuccessStatusCode)
                                    return Results.Json(new { error = "Entitlement validation service unavailable" }, statusCode: 503);

                                var seniorResult = await seniorResponse.Content
                                    .ReadFromJsonAsync<EntitlementValidationResult>(seniorJsonOptions, ct);
                                if (seniorResult is null)
                                    return Results.Json(new { error = "Invalid entitlement validation response" }, statusCode: 502);

                                if (!seniorResult.Allowed)
                                    return Results.Json(new
                                    {
                                        error = "absence_type_not_eligible",
                                        absenceType = absence.AbsenceType,
                                        entitlementType = "SENIOR_DAY",
                                        date = absence.Date,
                                        message = ageAsOf is null
                                            ? $"Seniordag kan ikke registreres på {absence.Date:dd-MM-yyyy}: fødselsdato er ikke registreret."
                                            : $"Seniordag kan ikke registreres på {absence.Date:dd-MM-yyyy}: medarbejderen er under {seniorMinAge.Value} år."
                                    }, statusCode: 422);
                            }
                        }
                    }
                }
            }

            // ── Pre-compute entitlement data for validation and post-save adjustment ──
            // Aggregate requested hours per entitlement type.
            // S60 / TASK-6005 — the atomic guard now takes a carryover-EXCLUDED GuardCap and a
            // separate SeedQuota (= annual entitlement). GuardCap is the per-type business
            // bookableLimit MINUS carryover (for IMMEDIATE types it equals the annual
            // effectiveQuota, so behavior is unchanged); SeedQuota seeds total_quota on a
            // first-INSERT with the annual entitlement (its invariant meaning, ADR-021 D6 / P3).
            // ResetMonth (QUAL-196) is the reset_month that keyed EntitlementYear: it fixes the year's
            // date window for the used-seed of a balance row the in-lock write creates.
            // A null SeedQuota (and, for an IMMEDIATE type, a null GuardCap) marks a pro-rated type the
            // save only clears whose dated profile could not be resolved (addendum A1 D-6, N-1): the
            // balance pass then reads both from the existing row, and creates none.
            var entitlementData = new Dictionary<string, (decimal RequestedDays, int EntitlementYear, decimal? GuardCap, decimal? SeedQuota, int ResetMonth)>(StringComparer.Ordinal);

            // S73 / TASK-7301 Step-7a B1 — resolve which absence rows are FULL-DAY-ONLY, the rows the
            // in-lock full-day guard (B3) judges and ComputeAsync divides by the 2-dec rounded basis: a
            // row is when IsWholeDay says so, its dated entitlement config's flag (SPRINT-73 R2) OR a
            // whole-day code by D-A (S150 R-5a-35) — the SAME predicate the pre-tx full-day guard
            // evaluates. Reads the dated entitlement config per (type, date), OK version resolved FROM
            // the absence date (the H2 anchor). The (conn, tx) overload reads under the in-lock tx so a
            // config supersession that committed before the lock is visible to the guard; the pre-lock
            // provisional call passes null,null (advisory only). Every basis is at 2 decimals half to
            // even (S150 R-5a-7), so the rounded divisor equals the basis and moves no advisory figure.
            // The guard makes a posted whole-day row exactly the day's planned hours, which is why it is
            // allocated its stored hours in the lock and records 1.0 there (step 2c counts CARE_DAY and
            // SENIOR_DAY 1.0 by code, AbsenceClassification.FullDayOnlyTypes) as the advisory 1.0 does.
            // A row with no dated config (or a false flag) and an ordinary code ⇒ NOT full-day-only.
            async Task<IReadOnlySet<int>> ResolveFullDayOnlyIndicesAsync(
                NpgsqlConnection? conn, NpgsqlTransaction? tx)
            {
                var indices = new HashSet<int>();
                if (request.Absences is null)
                    return indices;
                var flagCache = new Dictionary<(string EntitlementType, DateOnly Date), bool>();
                for (var i = 0; i < request.Absences.Length; i++)
                {
                    var absence = request.Absences[i];
                    if (GetEntitlementType(absence.AbsenceType) is not { } entitlementType)
                        continue; // non-entitlement rows are never full-day gated.
                    if (!flagCache.TryGetValue((entitlementType, absence.Date), out var isFullDayOnly))
                    {
                        var version = OkVersionResolver.ResolveVersion(absence.Date);
                        var cfg = conn is not null
                            ? await entitlementConfigRepo.GetByTypeAtAsync(
                                conn, tx!, entitlementType, agreementCode, version, absence.Date, ct)
                            : await entitlementConfigRepo.GetByTypeAtAsync(
                                entitlementType, agreementCode, version, absence.Date, ct);
                        isFullDayOnly = cfg?.FullDayOnly ?? false;
                        flagCache[(entitlementType, absence.Date)] = isFullDayOnly;
                    }
                    // The dated flag, or a whole-day code by D-A (IsWholeDay; S150 R-5a-35).
                    if (IsWholeDay(absence.AbsenceType, isFullDayOnly))
                        indices.Add(i);
                }
                return indices;
            }

            // ── S145 / TASK-14507 (A0, R23 as amended by W1) — the replaced cells' stored feriedage ──
            // A Skema save REPLACES each posted absence cell (employee, date, absence type) and EMPTIES
            // each cleared one: the cell's CURRENT Skema row, if there is one, is marked superseded by
            // the insert or by the clear below. So the quota must move by the SIGNED change, per
            // entitlement type:
            //     delta = Σ new feriedage − Σ stored feriedage of the current rows this save replaces
            //             or clears.
            // "Stored" is absences_projection.feriedage, i.e. after any ADR-032 D4 revaluation: exactly
            // what entitlement_balances.used holds for those rows. An unchanged re-save therefore
            // moves `used` only by its row's re-derived days (step 2c, S150 P-4), a reduction gives days
            // back, and a clear gives back exactly what the row holds, never a recomputation (addendum
            // A1 D-6). The same rows give the quota gate its judged change J (JudgeSave, S150 R-5a-8).
            // Read twice, like the valuation, and
            // both times on the caller's transaction: first in phase 2 of the pre-check, on its short
            // read-only REPEATABLE READ snapshot, which the pre-check's balance reads share, so the
            // advisory J is over one real state; then the AUTHORITATIVE re-read under the
            // consumption lock, before the first write, which drives the clears and the balance write.
            // A null stored feriedage counts 0, mirroring the `?? 0m` with which the replaced save
            // added it to `used`. Additive (TIME_POST) rows are never replaced or cleared, so the
            // repository read returns Skema rows only.
            async Task<IReadOnlyList<AbsenceProjectionRow>> ReadCurrentAbsenceCellsAsync(
                NpgsqlConnection conn, NpgsqlTransaction tx)
            {
                var posted = request.Absences ?? Array.Empty<SkemaAbsence>();
                if (clearedAbsenceCells.Count == 0 && !posted.Any(a => GetEntitlementType(a.AbsenceType) is not null))
                    return Array.Empty<AbsenceProjectionRow>(); // nothing cleared, nothing posted consumes quota.
                var cellDates = posted.Select(a => a.Date).Concat(clearedAbsenceCells.Select(c => c.Date)).ToList();
                var currentRows = await absenceProjectionRepo.GetCurrentSkemaRowsAsync(
                    conn, tx, employeeId, cellDates.Min(), cellDates.Max(), ct);
                // A current cell this save neither posts nor clears stays exactly as it is.
                return currentRows
                    .Where(r => postedAbsenceCells.Contains((r.Date, r.AbsenceType))
                        || clearedAbsenceCells.Contains((r.Date, r.AbsenceType)))
                    .ToList();
            }

            static Dictionary<string, decimal> ReplacedFeriedageByType(IEnumerable<AbsenceProjectionRow> replacedRows)
            {
                var byType = new Dictionary<string, decimal>(StringComparer.Ordinal);
                foreach (var row in replacedRows)
                {
                    if (!AbsenceToEntitlementType.TryGetValue(row.AbsenceType, out var replacedType) || replacedType is null)
                        continue; // non-entitlement absence types consume no quota.
                    byType[replacedType] = byType.GetValueOrDefault(replacedType) + (row.Feriedage ?? 0m);
                }
                return byType;
            }

            // The cleared absence cells that draw on an entitlement balance, by type: a type the save
            // only clears still gets a quota plan (requested 0), so the in-lock balance pass can give
            // its days back (addendum A1 D-6).
            var clearedEntitlementTypes = clearedAbsences
                .Select(c => AbsenceToEntitlementType.TryGetValue(c.AbsenceType, out var t) ? t : null)
                .OfType<string>()
                .ToHashSet(StringComparer.Ordinal);

            if (request.Absences is { Length: > 0 } || clearedEntitlementTypes.Count > 0)
            {
                // ── ADR-032 D2 PROVISIONAL per-row days (pre-lock) ──
                // Each posted row's provisional days are hours ÷ that day's basis (ComputeAsync). They feed
                // the judged change J (JudgeSave, S150 R-5a-8) that the rule-engine advisory validation is
                // asked about as its requestedDays; J is not the Σ of the posted rows' days, since it counts
                // only created or raised rows and give-backs. Every POSTED paid row of a day the guards
                // accept is allocated its stored hours in the lock, so it records exactly these days and the
                // advisory J equals the in-lock J: an ordinary row because the day's paid hours fit the
                // room (the day bound, judged on round(worked, 2) since S150 R-5a-24); a whole-day row
                // because the full-day guard makes it the day's planned hours (IsWholeDay, R-5a-35), so it
                // records 1.0 both here and in the lock. A KEPT whole-day row may be allocated more or less
                // than it is stored at; its use is 1.0 when it is allocated above 0, otherwise 0 (a legacy
                // part-day kept row a whole-day row before it crowds out), and kept rows are outside J. The provisional
                // values are computed OUTSIDE the lock (the rule-engine HTTP call must never sit inside the
                // lock — ADR-032 D2). A stale
                // provisional advisory result is benign: the in-lock guard re-derives the AUTHORITATIVE
                // values and re-enforces (the :910-area TOCTOU comment, extended below for the D2 two-phase
                // contract).
                var postedForQuota = request.Absences ?? Array.Empty<SkemaAbsence>();
                var provisionalFullDayOnly = await ResolveFullDayOnlyIndicesAsync(null, null);
                var provisional = postedForQuota.Length > 0
                    ? await consumptionCalculator.ComputeAsync(
                        employeeId,
                        postedForQuota.Select(a => (a.Date, a.Hours)).ToList(),
                        user.PrimaryOrgId, ct, provisionalFullDayOnly)
                    : (IReadOnlyList<StatsTid.Backend.Api.Services.ConsumptionCalculator.Consumption>)
                        Array.Empty<StatsTid.Backend.Api.Services.ConsumptionCalculator.Consumption>();

                var requestedByEntitlementType = new Dictionary<string, decimal>(StringComparer.Ordinal);
                for (var i = 0; i < postedForQuota.Length; i++)
                {
                    var absence = postedForQuota[i];
                    if (!AbsenceToEntitlementType.TryGetValue(absence.AbsenceType, out var entitlementType) || entitlementType is null)
                        continue;
                    // S66 / TASK-6603 FIX-FORWARD (B1 pre-tx mirror) — fail-CLOSED for entitlement
                    // rows on a no-profile day: a null fullDayHours (⇒ null Feriedage) means this
                    // consuming row cannot be valued, so reject NOW with the employment_profile_missing
                    // 422 family (cheap UX — a clean pre-tx reject) instead of letting it contribute a
                    // silent 0 to the provisional sum. The in-lock B1 check remains the authoritative
                    // enforcement point (a profile may still race away between here and the lock); this
                    // pre-tx mirror just fast-fails the common no-profile case.
                    if (provisional[i].FullDayHours is null)
                        return Results.Json(new
                        {
                            error = "employment_profile_missing",
                            absenceType = entitlementType,
                            date = absence.Date,
                            message = $"Kan ikke validere Ferie/særlige feriedage for {absence.Date:dd-MM-yyyy}: ansættelsesprofil mangler."
                        }, statusCode: 422);
                    var rowFeriedage = provisional[i].Feriedage ?? 0m;
                    if (!requestedByEntitlementType.ContainsKey(entitlementType))
                        requestedByEntitlementType[entitlementType] = 0m;
                    requestedByEntitlementType[entitlementType] += rowFeriedage;
                }

                // A type the save only clears joins the plans with 0 requested days, after the posted
                // types (addendum A1 D-6). Its signed delta is then ≤ 0, so it never asks the quota
                // rule and is never refused for quota; it is planned only so the in-lock balance pass
                // has its year, caps and seed quota for the give-back.
                var postedEntitlementTypes = new HashSet<string>(requestedByEntitlementType.Keys, StringComparer.Ordinal);
                foreach (var clearedType in clearedEntitlementTypes)
                    requestedByEntitlementType.TryAdd(clearedType, 0m);

                // S73 / TASK-7300 (R1): the NAMED rule-engine client (see the senior-gate site
                // above) — bearer + correlation forwarding live in the central handler.
                var httpClient = httpClientFactory.CreateClient(Http.RuleEngineClient.Name);
                var jsonOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

                // ── S145 / TASK-14507 (Step-5a cycles 1-2) — the quota pre-check runs in THREE phases ──
                // In plain terms: the pre-check needs two numbers that must agree with each other (the
                // balance, and the feriedage of the cells this save replaces), plus a call to the rule
                // engine. Reading the two numbers on separate connections at separate moments could pair
                // values that were never true at once (cycle-1 BLOCKER); holding one transaction open
                // across the rule-engine HTTP call would pin a pooled connection while waiting on another
                // service (cycle-2 WARNING). So:
                //   Phase 1 — per entitlement type, in the dictionary's order, every read and derivation
                //             that needs no balance, on pooled connections as before. It returns NOTHING:
                //             where the single loop used to `continue` (no live config) or answer the
                //             profile-missing 422, it RECORDS that outcome on the type's plan. It stops at
                //             the first recorded refusal, because the single loop never reached a later
                //             type either.
                //   Phase 2 — one short read-only REPEATABLE READ snapshot: the replaced-cells read and
                //             the balance of every type phase 1 planned (all but the no-config skips).
                //             Nothing else runs inside it: no config read, no profile read, no HTTP.
                //   Phase 3 — per type, in the same order, the single loop's decisions replayed with no
                //             connection held: the recorded skip, the recorded 422, the signed delta, the
                //             rule-engine call for delta > 0 (503 / 502 / 422 unchanged), entitlementData.
                // The refusal order is the single loop's: for type k, the profile-missing 422 answers only
                // if no earlier type's rule-engine call refused first, and before type k's own call.
                var preCheckPlans = new List<QuotaPreCheckPlan>();

                // ── Phase 1 ──────────────────────────────────────────────────────────────────────────
                foreach (var (entitlementType, totalRequestedDays) in requestedByEntitlementType)
                {
                    // The type's anchor: its earliest posted or cleared row. A save is month-bounded and
                    // every reset falls on a 1st, so posted and cleared rows of a type share one year.
                    var firstAbsenceDate = postedForQuota
                        .Where(a => AbsenceToEntitlementType.TryGetValue(a.AbsenceType, out var et) && et == entitlementType)
                        .Select(a => a.Date)
                        .Concat(clearedAbsences
                            .Where(c => AbsenceToEntitlementType.TryGetValue(c.AbsenceType, out var et) && et == entitlementType)
                            .Select(c => c.Date))
                        .Min();
                    var clearsOnly = !postedEntitlementTypes.Contains(entitlementType);

                    // ── S30 TASK-3008 two-step pattern (ADR-021 D2 + ADR-016 D5b "fifth pattern") ──
                    // ── S81 / TASK-8102 (R1/R2) — dated-anchor correctness cutover ──
                    // The two-step read is now anchored on the OPERATION DATE (firstAbsenceDate), not
                    // today's live key, on BOTH dimensions (OK version + agreement code):
                    //   Step 1 (R2): read the LIVE (open) row to derive ResetMonth at the OPERATION-DATE
                    //     key — OkVersionResolver.ResolveVersion(firstAbsenceDate) + the agreement dated
                    //     at firstAbsenceDate (NOT user.OkVersion + the month-start agreement). reset_month
                    //     is frozen WITHIN a natural key by the TASK-3007 admin-scope 422 guard (ADR-021
                    //     D5), so reading the live-open row of the operation-date key is safe — and for the
                    //     unconstrained IMMEDIATE calendar types, whose reset_month CAN diverge across keys
                    //     after an OK/agreement change (D5 freezes only EDITS, not new-key CREATEs), the
                    //     operation-date key is the correct-by-construction source of the consumed
                    //     entitlement year (SPRINT-81 §Design decision — re-derivation, not the seed
                    //     type-uniformity assumption).
                    //   Step 2 (R1): the quota config is read at the entitlement-year-START key — the
                    //     year-start-dated OK version AND the year-start-dated agreement — via the shared
                    //     DatedEntitlementConfigResolver (ADR-023 D3 graceful chain: dated row →
                    //     operation-date-agreement liveConfig → historical-agreement live row → liveConfig).
                    // This unifies the (formerly misaligned: live OK + month-start agreement) Skema quota
                    // validation onto the year-overview's year-start-aligned convention. PRE-transaction
                    // check (runs before BeginTransactionAsync below), so the non-tx read overload suffices.
                    var opDateOkVersion = OkVersionResolver.ResolveVersion(firstAbsenceDate);
                    var opDateAgreement = await userAgreementCodeRepo.GetByUserIdAtAsync(
                        employeeId, firstAbsenceDate, ct) ?? user.AgreementCode;

                    var liveConfig = await entitlementConfigRepo.GetCurrentOpenAsync(
                        entitlementType, opDateAgreement, opDateOkVersion, ct);
                    if (liveConfig is null)
                    {
                        // Recorded: the single loop's `continue` (no pre-check, no entitlementData).
                        preCheckPlans.Add(QuotaPreCheckPlan.WithoutLiveConfig(entitlementType));
                        continue;
                    }

                    // S80 / TASK-8001 (R2/R10) — the entitlement (accrual) year + its accrual-window
                    // start come from the SHARED EntitlementPeriodResolver. VACATION + every other
                    // type are BEHAVIOR-IDENTICAL to the old ResolveEntitlementYear/Start (the
                    // "Month ≥ reset_month" ferieår keying). SPECIAL_HOLIDAY uses the two-calendar-year
                    // taking-window mapping (1 May Y+1 .. 30 Apr Y+2): a May–Dec booking keys to accrual
                    // year T−1, a Jan–Apr booking to T−2 — and accrual is anchored to 1 Jan (R1), so the
                    // EarnedToDate ferieaarStart below is the resolver's AccrualStart, NOT reset_month/1.
                    var entPeriod = EntitlementPeriodResolver.Resolve(
                        entitlementType, liveConfig.ResetMonth, firstAbsenceDate);
                    var entitlementYear = entPeriod.EntitlementYear;
                    var entitlementYearStart = entPeriod.AccrualStart;

                    // Step 2 (R1): dated read at the entitlement-year-START key (year-start OK +
                    // year-start agreement), via the shared resolver. This is the config row that was
                    // IN EFFECT on the day the current entitlement year started — what quota validation
                    // must use (annual_quota / carryover_max as they stood at year-start). The resolver
                    // encapsulates the ADR-023 D3 graceful fallback (never 500): a dated miss for a
                    // year-start OK that came into existence mid-year, or a year-start agreement with no
                    // dated row, falls through to the live config rather than silently skipping the check.
                    // todayAgreementCode operand = opDateAgreement (the agreement liveConfig was read
                    // under): so when the year-start agreement equals it, the resolver returns this exact
                    // liveConfig; when it differs, it values against the historical agreement's own row.
                    var datedConfigResolver = datedConfigResolverFactory.Create(
                        employeeId, opDateOkVersion, user.AgreementCode, opDateAgreement);
                    var config = await datedConfigResolver.ResolveDatedConfigAsync(
                        entitlementType, entitlementYearStart,
                        OkVersionResolver.ResolveVersion(entitlementYearStart), liveConfig, ct);

                    // (The type's balance is read in phase 2, on the snapshot.)

                    // ── S60 / TASK-6005 — dated part-time fraction at the per-type batch anchor ──
                    // Source the part_time_fraction from the dated employment profile AS-OF
                    // firstAbsenceDate (the per-type batch anchor, the MIN absence date for this
                    // entitlement type), dropping the prior hard-coded 1.0m.
                    //
                    // S60 Step-7a fix (W2): the profile is required for MONTHLY_ACCRUAL types (the
                    // fail-closed guard of ADR-031 D4; the fraction itself does not scale the earned
                    // days) and for pro-rated types (ProRateByPartTime), whose quota it scales. For
                    // IMMEDIATE, non-pro-rated types (e.g. CARE_DAY) the fraction is irrelevant to
                    // the cap, so a missing profile must NOT newly block registration (it didn't
                    // pre-S60) — fall back to 1.0 gracefully. Only hard-fail (422) when the fraction
                    // actually matters, so part-time accrual is never silently mis-computed against a
                    // fabricated full-time fraction (the Balance summary seam stays graceful in all
                    // cases per ADR-023 D3; this is the per-seam asymmetry).
                    var isMonthlyAccrual = string.Equals(
                        config.AccrualModel, MonthlyAccrualModel, StringComparison.Ordinal);
                    var fractionMatters = isMonthlyAccrual || config.ProRateByPartTime;
                    // Only resolve the dated profile when the fraction is load-bearing. For IMMEDIATE
                    // non-pro-rated types (e.g. CARE_DAY) the fraction is irrelevant, so SKIP the
                    // resolver entirely (Step-7a cycle-2 fix) — it can THROW
                    // EmployeeProfileNotFoundException (employee_profiles row but no dated
                    // user_agreement_codes row), which would otherwise 500 those absences where
                    // pre-S60 the hard-coded 1.0 let them through. When the fraction DOES matter, a
                    // null OR a throw ⇒ a clean 422 (cannot validate the cap without the fraction).
                    // A type the save only CLEARS validates no cap and is never refused for a missing
                    // profile (addendum A1 D-6, N-1): its fraction matters only to the seed quota of a
                    // balance row the give-back would create, i.e. for a pro-rated type. Unresolvable
                    // there, the plan records that it has no seed quota, and the balance pass gives the
                    // days back only into an existing row.
                    EmploymentProfile? datedProfile = null;
                    var seedQuotaUnresolved = false;
                    if (clearsOnly ? config.ProRateByPartTime : fractionMatters)
                    {
                        try
                        {
                            datedProfile = await profileResolver.GetByEmployeeIdAtAsync(
                                employeeId, firstAbsenceDate, ct);
                        }
                        catch (EmployeeProfileNotFoundException)
                        {
                            datedProfile = null;
                        }
                        if (datedProfile is null && clearsOnly)
                        {
                            seedQuotaUnresolved = true;
                        }
                        else if (datedProfile is null)
                        {
                            // Recorded, not returned: phase 3 answers it at this type's turn, after any
                            // earlier type's rule-engine refusal, exactly as the single loop did. No
                            // later type was ever reached, so phase 1 stops here.
                            preCheckPlans.Add(QuotaPreCheckPlan.Refused(entitlementType, entitlementYear,
                                Results.Json(new
                                {
                                    error = "employment_profile_missing",
                                    absenceType = entitlementType,
                                    date = firstAbsenceDate,
                                    message = $"Kan ikke validere Ferie/særlige feriedage for {firstAbsenceDate:dd-MM-yyyy}: ansættelsesprofil mangler."
                                }, statusCode: 422)));
                            break;
                        }
                    }
                    var partTimeFraction = datedProfile?.PartTimeFraction ?? 1.0m;

                    var effectiveQuota = config.ProRateByPartTime
                        ? config.AnnualQuota * partTimeFraction
                        : config.AnnualQuota;

                    // ── S60 / TASK-6005 — per-type business bookableLimit (carryover-INCLUSIVE) ──
                    // For MONTHLY_ACCRUAL types the rejection cap is dynamic and per-type (ADR-030):
                    //   VACATION        = earned + stillAccruableInFerieår + carryoverIn (forskud OK).
                    //                     earned + stillAccruable == EarnedToDate evaluated at the
                    //                     LAST day of the ferieår (the full accruable amount
                    //                     for this employee — the annual quota for a whole-ferieår
                    //                     hire; pro-rated for a mid-ferieår hire who can't borrow into
                    //                     the next ferieår). Manager approval of the period IS the §7
                    //                     forskudsferie agreement (ADR-030 / refinement New-Q-A).
                    //   SPECIAL_HOLIDAY = earned-to-date AS-OF firstAbsenceDate + carryoverIn — NO
                    //                     forskud (ferieaftale §13 stk.4). Booking beyond earned is
                    //                     rejected (422) at both the pre-tx check and the atomic guard.
                    //   IMMEDIATE types = effectiveQuota + carryoverIn (unchanged).
                    // asOf = firstAbsenceDate (the existing per-type batch anchor). ferieaarStart =
                    // entitlementYearStart (derived from reset_month). employmentStart = the HR-managed
                    // User.EmploymentStartDate (null ⇒ full-ferieår, never fail-closed — ADR-030).
                    // The repo guardCap is carryover-EXCLUDED (CheckAndAdjustAsync re-adds carryover
                    // once); the rule-engine BookableLimit below is the carryover-INCLUSIVE business cap.
                    // (isMonthlyAccrual computed above with the profile-missing guard.)
                    // S145 / TASK-14507 (cycle 2) — the accruable cap is computed here; the carryover it
                    // is added to comes from the balance, so bookableLimit is formed in phase 3.
                    decimal accruableCap = 0m;
                    decimal guardCap;
                    if (isMonthlyAccrual)
                    {
                        // ── S63 / TASK-6302 — ADR-031 flat (fraction-independent) accrual cutover ──
                        // The accruable cap is the day-count AccrualMath gives, by whole months and days,
                        // INDEPENDENT of the part-time fraction (Ferieloven §5 stk.1: a part-timer
                        // earns the same NUMBER of vacation days as a full-timer). ADR-031 supersedes
                        // ADR-030 D8's per-month piecewise fraction weighting, so the S62
                        // fraction-history fetch + its belt-and-suspenders empty-history 422 are gone.
                        // EarnedToDate takes no fraction (the day-count never scales by it).
                        // The surviving fail-closed guard is the ANCHOR
                        // profile-missing 422 above (driven by GetByEmployeeIdAtAsync under
                        // fractionMatters, which stays TRUE for these types via isMonthlyAccrual) —
                        // an accrual-window guard, not a fraction guard (ADR-031 D4; ADR-023 D3 Skema
                        // fail-closed polarity). The window/D6 logic is unchanged; only the fraction
                        // drops out.
                        if (string.Equals(entitlementType, "VACATION", StringComparison.Ordinal))
                        {
                            // earned + stillAccruable == accruable over the whole ferieår ==
                            // EarnedToDate at the ferieår's last day (forskud over the whole ferieår;
                            // manager approval IS the §7 forskudsferie agreement). With no
                            // fraction in it, this equals the FLAT annual quota for a whole-ferieår hire
                            // and the amount from the hire date for a mid-ferieår hire (D6).
                            // The leaving date is NOT passed, on purpose: whether a person with a known
                            // last day may book more than they earn by that day is an undecided product
                            // question ("Forskudsferie (§7 advance-vacation) cap for LEAVERS" in ROADMAP.md),
                            // so the limit ignores that day.
                            var ferieaarEnd = entitlementYearStart.AddYears(1).AddDays(-1);
                            accruableCap = AccrualMath.EarnedToDate(
                                entitlementType, config.AnnualQuota, entitlementYearStart,
                                user.EmploymentStartDate, ferieaarEnd, employmentEnd: null);
                        }
                        else
                        {
                            // SPECIAL_HOLIDAY (and any other MONTHLY_ACCRUAL type) — no forskud
                            // (ferieaftale §13 stk.4): capped at earned-to-date AS-OF the absence
                            // date (asOf stays firstAbsenceDate, NOT the ferieår end).
                            // S137 / ADR-040 D9 — user.EmploymentEndDate is passed, as in
                            // the Balance reads. Bookings after the last day are refused earlier, so it
                            // never moves the as-of date. For SPECIAL_HOLIDAY it changes nothing new: the
                            // days are taken after the earning year. For another monthly type a last day
                            // later in the absence month lowers the limit: that month is a part month.
                            accruableCap = AccrualMath.EarnedToDate(
                                entitlementType, config.AnnualQuota, entitlementYearStart,
                                user.EmploymentStartDate, firstAbsenceDate, user.EmploymentEndDate);
                        }

                        guardCap = accruableCap;                       // carryover-EXCLUDED
                    }
                    else
                    {
                        // IMMEDIATE types: cap unchanged (annual effectiveQuota). No BookableLimit
                        // override — the rule keys off (effectiveQuota + carryover) as before.
                        guardCap = effectiveQuota;
                    }

                    preCheckPlans.Add(new QuotaPreCheckPlan
                    {
                        EntitlementType = entitlementType,
                        RequestedDays = totalRequestedDays,
                        FirstAbsenceDate = firstAbsenceDate,
                        EntitlementYear = entitlementYear,
                        EntitlementYearStart = entitlementYearStart,
                        Config = config,
                        PartTimeFraction = partTimeFraction,
                        EffectiveQuota = effectiveQuota,
                        IsMonthlyAccrual = isMonthlyAccrual,
                        AccruableCap = accruableCap,
                        GuardCap = guardCap,
                        SeedQuotaUnresolved = seedQuotaUnresolved,
                    });
                }

                // ── Phase 2: one short read-only snapshot ─────────────────────────────────────────────
                // S145 / TASK-14507 (R23; Step-5a cycles 1-2). The advisory read of what this save
                // replaces and EVERY balance read of the pre-check share this one REPEATABLE READ
                // snapshot, so the would-be use and the judged change J (whose replaced and cleared rows'
                // days come from this read) are figures of one real state of the
                // database. Read on separate connections, a concurrent save of the same cell landing
                // between the two reads would pair numbers that were never true at once, and since S145
                // that can make the pre-check STRICTER than the truth (a stale refusal), not only more
                // lenient. Explicitly READ ONLY (SET TRANSACTION READ ONLY as its first statement; it
                // takes no snapshot, so the first SELECT still does). It takes no advisory lock and no
                // row lock: only the ACCESS SHARE table lock that any read takes, which conflicts only
                // with ACCESS EXCLUSIVE (most DDL, TRUNCATE, VACUUM FULL, an explicit LOCK TABLE) and
                // never with a save. Only these reads run inside it, and it is
                // disposed at the end of this scope: no config read, no profile read and no HTTP call
                // happens while it is open. Skipped when no type was planned (nothing to read).
                IReadOnlyList<AbsenceProjectionRow> provisionalCurrentCells = Array.Empty<AbsenceProjectionRow>();
                var preCheckBalances = new Dictionary<(string EntitlementType, int EntitlementYear), EntitlementBalance?>();
                if (preCheckPlans.Any(p => !p.HasNoLiveConfig))
                {
                    await using var preCheckConn = connectionFactory.Create();
                    await preCheckConn.OpenAsync(ct);
                    await using var preCheckTx = await preCheckConn.BeginTransactionAsync(
                        System.Data.IsolationLevel.RepeatableRead, ct);
                    await using (var readOnlyCmd = new NpgsqlCommand("SET TRANSACTION READ ONLY", preCheckConn, preCheckTx))
                        await readOnlyCmd.ExecuteNonQueryAsync(ct);

                    provisionalCurrentCells = await ReadCurrentAbsenceCellsAsync(preCheckConn, preCheckTx);
                    foreach (var plan in preCheckPlans)
                    {
                        if (plan.HasNoLiveConfig)
                            continue;
                        preCheckBalances[(plan.EntitlementType, plan.EntitlementYear)] =
                            await entitlementBalanceRepo.GetByEmployeeAndTypeAsync(
                                preCheckConn, preCheckTx, employeeId, plan.EntitlementType, plan.EntitlementYear, ct);
                    }
                }

                // ── Phase 3: the decisions, in the single loop's order, no connection held ───────────
                foreach (var plan in preCheckPlans)
                {
                    if (plan.HasNoLiveConfig)
                        continue; // the single loop's `continue`: no pre-check, no entitlementData.
                    if (plan.Refusal is not null)
                        return plan.Refusal; // the single loop's profile-missing 422, at the same turn.

                    var entitlementType = plan.EntitlementType;
                    var requestedDays = plan.RequestedDays;
                    var config = plan.Config!;

                    var balance = preCheckBalances[(entitlementType, plan.EntitlementYear)];
                    var carryoverIn = balance?.CarryoverIn ?? 0m;
                    // carryover-INCLUSIVE business cap for MONTHLY_ACCRUAL types (see phase 1); IMMEDIATE
                    // types carry no BookableLimit override.
                    decimal? bookableLimit = plan.IsMonthlyAccrual ? plan.AccruableCap + carryoverIn : null;

                    // ── S150 R-5a-8 (N-1 (a)) — the quota pre-check judges J, the in-lock gate's own figure ──
                    // JudgeSave over the save's posted and cleared rows of the type, on the provisional days
                    // (hours ÷ the day's basis; the recorded figure whenever a booking fits its day) and the
                    // snapshot's current cells. The rule is asked ONLY when the save creates or raises a row
                    // (Gated > 0) and J > 0: an unchanged re-save, a reduction or a clear is never refused,
                    // not at an exhausted quota, and not when a revaluation left `used` above the cap (the
                    // rule rejects whenever remainingAfter < 0, already true with `used` above the cap and
                    // nothing requested). J counts the created or raised rows and every give-back (a cleared
                    // row, a lowered row's fall), so a mixed save whose J is ≤ 0 passes; it excludes a row
                    // re-posted at the same hours whatever its days do, so the same edit is judged alike
                    // whether or not the client re-sends that cell. Nothing else is lost by the skip: this
                    // call carries no age gate or per-episode limit (perEpisodeLimit is null; the SENIOR_DAY
                    // age gate is its own call above). The other validation of the pre-check (the dated
                    // config, the profile-missing 422) and the AUTHORITATIVE in-lock check still run for
                    // every type. The rule sees `used` = the would-be use before the save, frozen `used` +
                    // the pending figure (WouldBeUsed; 0 pending outside a settled holiday year, C3-R2), and
                    // requestedDays = J, so it judges exactly what the in-lock gate judges.
                    var judgement = JudgeSave(
                        request.Absences ?? Array.Empty<SkemaAbsence>(),
                        i => provisional[i].Feriedage ?? 0m, provisionalCurrentCells, clearedAbsenceCells, entitlementType);
                    if (judgement.Fires)
                    {
                        var wouldBeBefore = WouldBeUsed(balance?.Used ?? 0m, balance?.PendingUsedDelta ?? 0m);

                        // Call Rule Engine via HTTP (PAT-005 compliance). Accrual inputs are carried so
                        // the rule applies the per-type cap; the warning-threshold + per-episode branches
                        // stay on the ANNUAL quota (no spurious early-ferieår warnings).
                        var validationRequest = new
                        {
                            annualQuota = config.AnnualQuota,
                            used = wouldBeBefore,
                            planned = balance?.Planned ?? 0m,
                            carryoverIn,
                            requestedDays = judgement.Judged,
                            partTimeFraction = plan.PartTimeFraction,
                            proRateByPartTime = config.ProRateByPartTime,
                            isPerEpisode = config.IsPerEpisode,
                            perEpisodeLimit = (decimal?)null,
                            accrualModel = config.AccrualModel,
                            ferieaarStart = (DateOnly?)plan.EntitlementYearStart,
                            employmentStart = user.EmploymentStartDate,
                            asOfDate = (DateOnly?)plan.FirstAbsenceDate,
                            bookableLimit
                        };

                        var response = await httpClient.PostAsJsonAsync(
                            "/api/rules/validate-entitlement", validationRequest, jsonOptions, ct);

                        if (!response.IsSuccessStatusCode)
                            return Results.Json(new { error = "Entitlement validation service unavailable" }, statusCode: 503);

                        var validationResult = await response.Content.ReadFromJsonAsync<EntitlementValidationResult>(jsonOptions, ct);
                        if (validationResult is null)
                            return Results.Json(new { error = "Invalid entitlement validation response" }, statusCode: 502);

                        if (!validationResult.Allowed)
                        {
                            // S150 R-5a-23 — the figures the gate judged: J, and the cap with carryover less
                            // the would-be use before the save (never below 0). The rule's own limit is that
                            // cap (BookableLimit, or effectiveQuota + carryover); `planned` has no writer.
                            return Results.Json(new
                            {
                                error = "Entitlement quota exceeded",
                                absenceType = entitlementType,
                                remaining = RefusalRemaining(plan.GuardCap + carryoverIn, wouldBeBefore),
                                requested = Math.Round(judgement.Judged, 2),
                                message = validationResult.Message
                            }, statusCode: 422);
                        }
                    }

                    // GuardCap is carryover-EXCLUDED (CheckAndAdjustAsync re-adds carryover once);
                    // SeedQuota = annual effectiveQuota (seeds total_quota on a first-INSERT only).
                    // ResetMonth = the live row's reset_month that keyed the year in phase 1: the year
                    // starts on the 1st of that month (EntitlementPeriodResolver; SPECIAL_HOLIDAY's
                    // window ignores it), so the month of EntitlementYearStart is that reset_month.
                    // An unresolved seed quota (a clear-only pro-rated type, phase 1) leaves the seed, and
                    // an IMMEDIATE type's fraction-scaled cap, to the existing row (the balance pass).
                    entitlementData[entitlementType] = (requestedDays, plan.EntitlementYear,
                        plan.SeedQuotaUnresolved && !plan.IsMonthlyAccrual ? null : plan.GuardCap,
                        plan.SeedQuotaUnresolved ? null : plan.EffectiveQuota,
                        plan.EntitlementYearStart.Month);
                }
            }

            // ── The paid-absence day bound (ADR-043 D2, D9; S1-5, RQ-f; QUAL-237, QUAL-240, QUAL-231's residual) ──
            // A day of paid absence is worth the hours the person would have worked that day, and
            // payroll credits paid absence as worked time; a day holding more would add flex hours
            // nobody worked. So for EVERY date this save posts a cell on (a date of any posted entry,
            // absence or work-time day) the day as it will stand after the save must hold
            //     absence hours of every class that takes room <= max(0, planned - round(worked, 2) - custom),
            // custom = min(the day's paid customary-day hours, max(0, planned - round(worked, 2))): the room
            // DayAllocation hands the day's absences after the custom, its first claimant (S150 R-5a-24,
            // RQ-f). So paid absence on a søgnehelligdag (planned 0) or on a whole paid customary day (room 0)
            // is refused, like a weekend. A second check then allocates the day as pay does (DayAllocation over
            // the kept and posted rows) and refuses when an absence code the save posts gets less than its stored
            // hours (S150 R-5a-142): a kept whole-day row takes all the room the credits leave, which the
            // stored-hours sum cannot see after a back-dated raise, so unpaid leave beside it would be cut to 0.
            // The first check stays as it is: it keeps a kept whole-day row at its stored hours, so work typed
            // onto a stored care or senior day is still refused (ADR-043 D2's S148 note, owner Q1). On a day both
            // checks and the full-day guard accept, every POSTED row is allocated its stored hours and the quota
            // check before the lock reads the days the lock records: an ordinary row because the day's absence
            // hours fit the room and the allocation; a posted whole-day row because the full-day guard makes it
            // the day's planned hours (R-5a-35). A KEPT whole-day row may be allocated more or less than it is
            // stored at; its use is 1.0 when it is allocated above 0, otherwise 0, and kept rows are outside the
            // judged change J.
            // "As it will stand" = the day's stored current rows that the save neither replaces nor
            // clears, plus the posted rows. A posted absence replaces the current Skema row of its
            // (date, type), a posted entry that of its (date, task), a posted work-time day the stored
            // day (the writes below apply cells in posted order, so a cell posted twice ends at its
            // later value); a cleared cell is gone, and a cleared work-time day counts 0 interval
            // hours; TIME_POST rows are never replaced or cleared, so they always count (the
            // repositories' MarkSupersededSkemaCellSql). A replaced cell is never counted beside its
            // replacement, so re-saving one cell keeps passing, and a save that clears a mistaken sick
            // day and posts the day's work is judged with the sick day gone.
            // A date the save only CLEARS is not judged (addendum A1 D-8, NR-A6): a clear only lowers
            // the day (it removes paid absence, or worked time, which only raises the room), so it can
            // never create or worsen a breach, and judging it could only lock a day already over the
            // bound, the day a person most needs to repair.
            //   • The classes that take room (DayAllocation's): the credit class (AbsenceClassification.IsCredit)
            //     and unpaid leave (IsReduction), which pay allocates last, so a day may not hold more of it
            //     than the room the credits leave. A code outside the classification takes no room.
            //   • Worked: the larger of the day's project hours (entries) and its interval hours, so
            //     the check holds whichever of the two the employee fills in first, rounded to 2 dp half
            //     to even (AllocationBalance.Round, the send gate's rule and DayAllocation's twin), since
            //     entry hours arrive and are stored as typed, not at 2 dp. Interval hours follow the work-time check
            //     above (positive-duration intervals, seconds to hours at 2 dp); a day's clock periods
            //     are its only work-time record (ADR-043 D10, D-2.4).
            //   • Planned: the day's planned hours, the figure the all-types cap uses (PlannedHours.ForDay
            //     through the ConsumptionCalculator; 0 on a weekend day or a søgnehelligdag), compared through
            //     RoundBasis like both caps, so an exact rounded full day stays bookable. A null basis (no
            //     dated profile covers the day) is not bounded, as both caps skip it.
            //   • The custom: the day's paid customary day given to everyone (CustomOfTheDay, payroll's keys),
            //     read before the transaction on pooled connections, inside the lock on this save's (conn, tx)
            //     through a reader made inside this call, so the in-lock check never reuses the advisory read
            //     and sees a customs write it waited for. A clock-time custom whose hours cannot be computed (no
            //     office-hours window) claims 0 (W2d-4); a closure day and an on-request entry claim nothing.
            // Why at the save rather than in payroll: the employee is told at once, before anything is
            // saved, and no engine arithmetic changes (ADR-043 D2). A mistaken cell that blocks the
            // day's work, a full-day care or senior day included, is emptied with a clear, alone or in
            // the same save as the work.
            // It runs twice. Here, after every other pre-transaction refusal, as the cheap advisory
            // 422 on unlocked reads: every refusal decided before the transaction keeps today's
            // answer, and on a date both refuse the all-types cap answers first. Two refusals decided
            // only inside the lock do not take precedence over the bound: the employment-window gate
            // and the authoritative quota guard. That is chosen, as for the month lock at the
            // employment-window gate's comment in the transaction below: all of them refuse
            // fail-closed, nothing is written either way, and the bound's body carries no employment
            // date. Then AUTHORITATIVELY inside the per-employee lock, before any write, where two
            // concurrent saves can no longer each judge the day without the other. The refusal keeps
            // the all-types cap's error string and shape, so the grid still shows its absence alert,
            // and adds kind = "paid-absence-day-bound", plannedHours, workedHours and customaryDayCredit
            // (the custom's claim on the day, so the alert can say why a customary day has no room); its
            // date is the request's own registration date (ADR-040 D7). Returns null when every touched
            // date holds, else that 422 body. `basisAlreadyRead` lets the in-lock call reuse the per-date
            // basis and custom its authoritative consumption read under the same lock, instead of reading
            // them twice.
            async Task<object?> FindPaidAbsenceDayBoundBreachAsync(
                NpgsqlConnection? conn, NpgsqlTransaction? tx,
                IReadOnlyList<StatsTid.Backend.Api.Services.ConsumptionCalculator.Consumption> basisAlreadyRead)
            {
                var postedEntries = request.Entries ?? Array.Empty<SkemaEntry>();
                var postedAbsences = request.Absences ?? Array.Empty<SkemaAbsence>();
                var postedWorkTime = request.WorkTime ?? Array.Empty<SkemaWorkTimeDay>();
                var touchedDates = new SortedSet<DateOnly>(
                    postedEntries.Select(e => e.Date)
                        .Concat(postedAbsences.Select(a => a.Date))
                        .Concat(postedWorkTime.Select(d => d.Date)));
                if (touchedDates.Count == 0)
                    return null;

                // Inside the lock the absence rows are read on the save's own (conn, tx); before the
                // transaction on a pooled connection (advisory only). The entries and work time come
                // from ReadStoredWorkAsync, on the same two paths.
                var storedAbsences = conn is not null
                    ? await absenceProjectionRepo.GetByEmployeeAndDateRangeAsync(
                        conn, tx!, employeeId, touchedDates.Min, touchedDates.Max, ct)
                    : await absenceProjectionRepo.GetByEmployeeAndDateRangeAsync(
                        employeeId, touchedDates.Min, touchedDates.Max, ct);
                var (storedEntries, storedWorkTime) = await ReadStoredWorkAsync(
                    conn, tx, touchedDates.Min, touchedDates.Max);

                var basisByDate = new Dictionary<DateOnly, StatsTid.Backend.Api.Services.ConsumptionCalculator.DayBasis>();
                foreach (var consumption in basisAlreadyRead)
                    basisByDate[consumption.Date] = new(consumption.FullDayHours, consumption.Custom);

                // Inside the lock on this save's (conn, tx), made here, after the lock (Block C, R14); before the
                // transaction on pooled connections (advisory).
                var customs = conn is not null
                    ? consumptionCalculator.CustomReader(conn, tx!)
                    : consumptionCalculator.CustomReader();

                foreach (var date in touchedDates)
                {
                    var postedAbsencesOfDay = postedAbsences.Where(a => a.Date == date).ToList();
                    var keptAbsencesOfDay = storedAbsences
                        .Where(r => r.Date == date)
                        .Where(r => !(r.Source == HoursSource.Skema
                            && (postedAbsencesOfDay.Any(a => a.AbsenceType == r.AbsenceType)
                                || clearedAbsenceCells.Contains((r.Date, r.AbsenceType)))))
                        .ToList();
                    var absenceHours =
                        postedAbsencesOfDay.Where(a => TakesRoom(a.AbsenceType)).Sum(a => a.Hours)
                        + keptAbsencesOfDay.Where(r => TakesRoom(r.AbsenceType)).Sum(r => r.Hours);
                    if (absenceHours <= 0m)
                        continue; // no absence on the day: nothing to bound.

                    // Worked at the send gate's 2 decimals, half to even, exactly as DayAllocation rounds it
                    // (S150 R-5a-24, R-5a-33; RQ-c): the bound's room is the allocation's room, so every posted
                    // row of a day it accepts is allocated its stored hours (a posted whole-day row because
                    // the full-day guard makes it the planned day; a kept whole-day row may differ, its use
                    // being 1.0 when allocated above 0, otherwise 0).
                    var workedHours = AllocationBalance.Round(WorkedHoursOnDay(date, storedEntries, storedWorkTime));

                    // Inside the lock on this save's (conn, tx) through the transactional entry (S150 R19);
                    // before the transaction on the request path (advisory).
                    if (!basisByDate.TryGetValue(date, out var basis))
                        basis = conn is not null
                            ? await consumptionCalculator.DayBasisAsync(
                                conn, tx!, employeeId, date, user.PrimaryOrgId, customs, ct)
                            : await consumptionCalculator.DayBasisAsync(
                                employeeId, date, user.PrimaryOrgId, customs, ct);
                    if (basis.Planned is null)
                        continue; // no dated profile covers the day: not bounded, as both caps skip it.

                    var plannedHours = RoundBasis(basis.Planned)!.Value;
                    var roomBeforeCustom = Math.Max(0m, plannedHours - workedHours);
                    var customaryDayCredit = Math.Min(basis.Custom.Credit, roomBeforeCustom);
                    var maxHours = roomBeforeCustom - customaryDayCredit;
                    if (absenceHours > maxHours)
                        return BoundBreach(date, absenceHours, maxHours, plannedHours, workedHours, customaryDayCredit);

                    // Second check (S150 R-5a-142): the day as pay allocates it. DayAllocation hands a whole-day code
                    // (care or senior day) all the room the credit rows leave, so a KEPT whole-day row the stored-hours
                    // sum above counts at its stored figure can claim more after a back-dated raise, and unpaid leave,
                    // allocated last, then gets nothing. So each absence code this save posts on the day must be
                    // allocated its stored hours; a code below them is refused, its stored hours as totalHours and
                    // what the allocation gives it as maxHours. Per code, because a code's total does not depend on
                    // the order of its rows (posted rows have no event id yet). On a day the first check accepts, only
                    // unpaid leave beside a kept whole-day row can fail it: credit rows are allocated before whole-day
                    // rows, and without a whole-day row every row fits whenever the stored hours fit the room.
                    var dayRows = keptAbsencesOfDay.Select(r => new DayAllocationRow(r.AbsenceType, r.Hours))
                        .Concat(postedAbsencesOfDay.Select(a => new DayAllocationRow(a.AbsenceType, a.Hours)))
                        .ToList();
                    var allocated = DayAllocation.Allocate(plannedHours, workedHours, basis.Custom.Credit, dayRows).Allocated;
                    foreach (var code in postedAbsencesOfDay.Where(a => TakesRoom(a.AbsenceType)).Select(a => a.AbsenceType).Distinct())
                    {
                        var codeRows = Enumerable.Range(0, dayRows.Count).Where(i => dayRows[i].AbsenceType == code).ToList();
                        var codeHours = codeRows.Sum(i => dayRows[i].Stored);
                        var codeAllocated = codeRows.Sum(i => allocated[i]);
                        if (codeAllocated < codeHours)
                            return BoundBreach(date, codeHours, codeAllocated, plannedHours, workedHours, customaryDayCredit);
                    }
                }
                return null;

                static object BoundBreach(
                    DateOnly date, decimal totalHours, decimal maxHours, decimal plannedHours, decimal workedHours,
                    decimal customaryDayCredit) => new
                    {
                        error = "Total absence hours exceed norm day",
                        date,
                        totalHours,
                        maxHours,
                        kind = "paid-absence-day-bound",
                        plannedHours,
                        workedHours,
                        customaryDayCredit,
                    };

                // DayAllocation's classes: a credit row and unpaid leave take room; a code outside the
                // classification takes none.
                static bool TakesRoom(string absenceType) =>
                    AbsenceClassification.IsCredit(absenceType) || AbsenceClassification.IsReduction(absenceType);
            }

            // The stored project entries and work-time days of [from, to] that the save's worked figure
            // reads. Inside the lock the entries are read on the save's own (conn, tx); before the
            // transaction on a pooled connection (advisory only). Work time has only a self-connecting
            // read: inside the lock it still sees every committed day, because every writer of
            // work_time_projection but the offline backfill is this save, under this same lock (the
            // ADR-032 D4 separate-connection rationale).
            async Task<(IReadOnlyList<TimeEntryProjectionRow> Entries, IReadOnlyList<WorkTimeProjectionRow> WorkTime)> ReadStoredWorkAsync(
                NpgsqlConnection? conn, NpgsqlTransaction? tx, DateOnly from, DateOnly to)
            {
                var storedEntries = conn is not null
                    ? await timeEntryProjectionRepo.GetByEmployeeAndDateRangeAsync(
                        conn, tx!, employeeId, from, to, ct)
                    : await timeEntryProjectionRepo.GetByEmployeeAndDateRangeAsync(
                        employeeId, from, to, ct);
                var storedWorkTime = await workTimeProjectionRepo.GetByEmployeeAndDateRangeAsync(
                    employeeId, from, to, ct);
                foreach (var row in storedWorkTime)
                    WorkClock.LogUnreadable(loggerFactory, employeeId, row.Date, row.Intervals);
                return (storedEntries, storedWorkTime);
            }

            // The hours worked on one date as the day will stand after this save: the one worked figure
            // of the save, read by the paid-absence day bound and the call-home rule alike. It is the
            // larger of the day's project hours and its interval hours, so a check holds whichever of
            // the two the employee fills in first. Project hours: the posted entries (a cell posted twice
            // ends at its later value) plus the stored entries no posted cell replaces and no cleared cell
            // empties (a posted or cleared entry retires the current Skema row of its (date, task);
            // TIME_POST rows always count). Interval hours: the posted work-time day, else 0 for a
            // cleared day, else the stored one, each by WorkClock.DayHours.
            decimal WorkedHoursOnDay(
                DateOnly date, IReadOnlyList<TimeEntryProjectionRow> storedEntries,
                IReadOnlyList<WorkTimeProjectionRow> storedWorkTime)
            {
                var postedHoursByTask = new Dictionary<string, decimal>(StringComparer.Ordinal);
                foreach (var entry in (request.Entries ?? Array.Empty<SkemaEntry>()).Where(e => e.Date == date))
                    postedHoursByTask[entry.ProjectCode] = entry.Hours;
                var projectHours = postedHoursByTask.Values.Sum()
                    + storedEntries
                        .Where(r => r.Date == date)
                        .Where(r => !(r.Source == HoursSource.Skema && r.TaskId is not null
                            && (postedHoursByTask.ContainsKey(r.TaskId) || clearedEntryCells.Contains((date, r.TaskId)))))
                        .Sum(r => r.Hours);

                var postedDay = (request.WorkTime ?? Array.Empty<SkemaWorkTimeDay>()).LastOrDefault(d => d.Date == date);
                var intervalHours = postedDay is not null
                    ? WorkClock.DayHours(
                        (postedDay.Intervals ?? Array.Empty<SkemaWorkInterval>()).Select(i => (i.Start, i.End)))
                    : clearedWorkTimeDates.Contains(date)
                        ? 0m
                        : storedWorkTime
                            .Where(w => w.Date == date)
                            .Sum(w => WorkClock.DayHours(w.Intervals.Select(i => (i.Start, i.End))));

                return Math.Max(projectHours, intervalHours);
            }

            // ── The illness chain's resulting state (QUAL-236, R-3) ──
            // The absence rows of [from, to] as they will stand after this save: the stored current
            // rows the save neither replaces nor clears, plus the posted rows, built exactly as the
            // paid-absence day bound builds a day (a posted absence replaces, and a cleared one
            // removes, only the current Skema row of its own (date, type); TIME_POST rows are never
            // replaced or cleared). Inside the lock the stored rows are read on the save's own
            // (conn, tx), before the transaction on a pooled connection. The one place the chain's
            // state is built (addendum A1 D-9).
            async Task<List<(DateOnly Date, string AbsenceType)>> ChildSickChainResultingRowsAsync(
                NpgsqlConnection? conn, NpgsqlTransaction? tx, DateOnly from, DateOnly to)
            {
                var postedAbsences = request.Absences ?? Array.Empty<SkemaAbsence>();
                var storedAbsences = conn is not null
                    ? await absenceProjectionRepo.GetByEmployeeAndDateRangeAsync(conn, tx!, employeeId, from, to, ct)
                    : await absenceProjectionRepo.GetByEmployeeAndDateRangeAsync(employeeId, from, to, ct);
                var rows = storedAbsences
                    .Where(r => !(r.Source == HoursSource.Skema
                        && (postedAbsences.Any(a => a.Date == r.Date && a.AbsenceType == r.AbsenceType)
                            || clearedAbsenceCells.Contains((r.Date, r.AbsenceType)))))
                    .Select(r => (r.Date, r.AbsenceType))
                    .ToList();
                rows.AddRange(postedAbsences.Select(a => (a.Date, a.AbsenceType)));
                return rows;
            }

            // ── The child's-sick judge: the illness chain, then rule A, then rule B (QUAL-236) ──
            // Three rules on the same resulting state (ChildSickChainResultingRowsAsync), each refusing
            // with the opt-in refusal's error and shape plus its own kind, naming a registration date
            // (never an employment date, ADR-040 D7). They run in this order: on a save more than one
            // refuses, the chain answers first, then rule A, then rule B.
            //
            // THE ILLNESS CHAIN (R-3, R-12; kind "child-sick-chain").
            // A child's sick days are counted per illness, in calendar days from the first whole sick
            // day: day 2 is the calendar day after day 1 and day 3 the one after day 2, working day or
            // not (021-26, 020-26 and 027-26 § 14 remarks). So a CHILD_SICK_DAY_n on date x (n = 2, 3)
            // needs, for each k < n, the day-k code on x − (n − k) in the resulting state, OR that day
            // to have no room for paid absence before work: zero planned hours (a weekend day or a
            // søgnehelligdag), or a paid customary day given to everyone whose hours fill the planned
            // day. Such a day is used up: no row can be credited there, and the paid-absence bound
            // refuses one (RQ-f). A day whose planned hours are unknown (no dated profile, a null
            // basis) is not used up: it needs its row (fail-closed); so does a custom whose hours
            // cannot be computed, which claims 0 (W2d-4).
            // The illness also keeps the OK version of its first whole sick day x − (n − 1): when the
            // list as of that day (ChildSickCodesOfferedAsync, the save's agreement) does not offer
            // day n, the row is refused even where its own date offers it (an illness from 30 March
            // 2026 has OK24's two days, so a day 3 on 1 April is refused). The call-home day needs no
            // partner day and is not part of the chain.
            // Judged: every row of day 2 or 3 on a date holding a posted or cleared absence or within
            // the two calendar days after one (the dates whose chain this save can change), on the
            // resulting state, read across a month boundary (the stored rows of 30 and 31 March judge a
            // 1 April save). So clearing day 1 while day 2 stands is refused, naming day 2: an illness
            // is removed from its last day back (addendum A1 D-9). Entries and work time change no
            // input of the chain, so their dates are not judged. The refusal names the dependent date
            // (the day-n row's date).
            //
            // RULE A: AN ILLNESS DOES NOT START ON THE DAY AFTER A CHILD'S SICK DAY (owner ruling Q5,
            // 2026-11-12; kind "child-sick-illness-start"). The circular defines day 1 as the first whole
            // sick day and day 2 as the calendar day straight after it, and the call-home day as the day
            // the child falls ill after the parent met for work (research :196-197). So a day directly
            // after a child's sick day belongs to the same illness: a CHILD_SICK_DAY on date d is
            // refused when d − 1 holds CHILD_SICK_DAY, _2 or _3 (day 1 straight after a call-home day is
            // how an illness goes on, and is accepted), and a CHILD_SICK_CALL_HOME on d is refused when
            // d − 1 holds any child's-sick code. Plain adjacency: no planned-hours exception here.
            // Judged on the chain's dates, so a child row posted on d − 1 before a stored day 1 on d is
            // caught when d is judged. Without it, day 1 registered on five days in a row would pay five.
            //
            // RULE B: A CALL-HOME DAY NEEDS REGISTERED WORK THE SAME DAY (owner ruling Q5; kind
            // "child-sick-call-home-without-work"). The call-home day is the day the parent met for work
            // and was called home, so a CHILD_SICK_CALL_HOME on date d is refused unless the hours worked
            // on d, as the day will stand after the save (WorkedHoursOnDay, the paid-absence bound's own
            // figure), are above 0. Judged on every date the save touches whose resulting state holds a
            // call-home row: a posted or cleared absence, entry or work-time day, because entries and work
            // time are this rule's inputs. A save brings a day's work to 0 only by clearing it (a posted
            // project cell is always above 0, and a posted work-time day with no period is refused), so
            // clearing the work of a stored call-home day is refused here.
            //
            // Runs like the paid-absence bound: advisory before the transaction, authoritatively inside
            // the per-employee lock, each right after the bound (on a date both refuse, the bound answers
            // first). Returns null when every rule holds, else the first 422 body.
            // shortcut(QUAL-250): the illness chain reads this employee's rows only; the other parent's child's sick days are not modelled; upgrade when Phase B rules how the two parents' days combine (A-16, QUAL-236)
            // shortcut(QUAL-BF-006): illnesses are told apart only by the day code chosen and calendar adjacency (days off and gap days are not checked against an earlier illness); upgrade when Phase B rules how an illness is identified
            async Task<object?> FindChildSickChainBreachAsync(
                NpgsqlConnection? conn, NpgsqlTransaction? tx,
                IReadOnlyList<StatsTid.Backend.Api.Services.ConsumptionCalculator.Consumption> basisAlreadyRead)
            {
                // The chain and rule A judge the posted and cleared absence dates and the two days after
                // each; rule B every date the save touches, cleared cells included.
                var absenceDates = new SortedSet<DateOnly>(
                    (request.Absences ?? Array.Empty<SkemaAbsence>()).Select(a => a.Date)
                        .Concat(clearedAbsences.Select(c => c.Date)));
                var touchedDates = new SortedSet<DateOnly>(
                    (request.Entries ?? Array.Empty<SkemaEntry>()).Select(e => e.Date)
                        .Concat(absenceDates)
                        .Concat((request.WorkTime ?? Array.Empty<SkemaWorkTimeDay>()).Select(d => d.Date))
                        .Concat(clearedEntries.Select(c => c.Date))
                        .Concat(clearedWorkTime.Select(c => c.Date)));
                if (touchedDates.Count == 0)
                    return null;

                var held = (await ChildSickChainResultingRowsAsync(
                        conn, tx, touchedDates.Min.AddDays(-2), touchedDates.Max.AddDays(2)))
                    .ToHashSet();
                var judgedDates = new SortedSet<DateOnly>(
                    absenceDates.SelectMany(d => new[] { d, d.AddDays(1), d.AddDays(2) }));

                var basisByDate = new Dictionary<DateOnly, StatsTid.Backend.Api.Services.ConsumptionCalculator.DayBasis>();
                foreach (var consumption in basisAlreadyRead)
                    basisByDate[consumption.Date] = new(consumption.FullDayHours, consumption.Custom);
                // Inside the lock on this save's (conn, tx), made here, after the lock (Block C, R14); before the
                // transaction on pooled connections (advisory).
                var customs = conn is not null
                    ? consumptionCalculator.CustomReader(conn, tx!)
                    : consumptionCalculator.CustomReader();

                string[] dayCodes = [AbsenceTypes.ChildSick1, AbsenceTypes.ChildSick2, AbsenceTypes.ChildSick3];
                foreach (var date in judgedDates)
                {
                    for (var n = 2; n <= 3; n++)
                    {
                        var dayNCode = dayCodes[n - 1];
                        if (!held.Contains((date, dayNCode)))
                            continue;

                        // Each earlier day of the illness, nearest first.
                        for (var k = n - 1; k >= 1; k--)
                        {
                            var dayK = date.AddDays(k - n);
                            if (held.Contains((dayK, dayCodes[k - 1])))
                                continue;
                            if (!basisByDate.TryGetValue(dayK, out var basis))
                            {
                                // In-lock on this save's (conn, tx), the transactional entry (S150 R19);
                                // before the transaction on the request path (advisory).
                                basis = conn is not null
                                    ? await consumptionCalculator.DayBasisAsync(
                                        conn, tx!, employeeId, dayK, user.PrimaryOrgId, customs, ct)
                                    : await consumptionCalculator.DayBasisAsync(
                                        employeeId, dayK, user.PrimaryOrgId, customs, ct);
                                basisByDate[dayK] = basis;
                            }
                            if (basis.Planned is { } planned && planned - basis.Custom.Credit <= 0m)
                                continue; // no room for paid absence before work: the day is used up and needs no row.
                            return new
                            {
                                error = "absence_type_not_eligible",
                                absenceType = dayNCode,
                                date,
                                message = $"{AbsenceTypeLabels.LabelFor(dayNCode)} den {date:dd-MM-yyyy} kræver {AbsenceTypeLabels.LabelFor(dayCodes[k - 1])} den {dayK:dd-MM-yyyy}: dagene i et sygdomsforløb er på hinanden følgende kalenderdage.",
                                kind = "child-sick-chain",
                            };
                        }

                        // The illness keeps the OK version of its first whole sick day.
                        var dayOne = date.AddDays(1 - n);
                        var offeredAtDayOne = await ChildSickCodesOfferedAsync(
                            entitlementConfigRepo, agreementCode, dayOne, ct);
                        if (!offeredAtDayOne.Contains(dayNCode))
                            return new
                            {
                                error = "absence_type_not_eligible",
                                absenceType = dayNCode,
                                date,
                                message = $"{AbsenceTypeLabels.LabelFor(dayNCode)} den {date:dd-MM-yyyy} kan ikke registreres: sygdomsforløbet begyndte den {dayOne:dd-MM-yyyy}, og overenskomsten gav på den dato ikke ret til den.",
                                kind = "child-sick-chain",
                            };
                    }
                }

                // Rule A: no day 1 and no call-home day directly after a child's sick day.
                foreach (var date in judgedDates)
                {
                    var dayBefore = date.AddDays(-1);
                    if (held.Contains((date, AbsenceTypes.ChildSick1))
                        && dayCodes.Any(code => held.Contains((dayBefore, code))))
                        return new
                        {
                            error = "absence_type_not_eligible",
                            absenceType = AbsenceTypes.ChildSick1,
                            date,
                            message = $"Barns 1. sygedag den {date:dd-MM-yyyy} kan ikke registreres: dagen før ({dayBefore:dd-MM-yyyy}) er registreret som barns sygdom, så dagen hører til samme sygdomsforløb.",
                            kind = "child-sick-illness-start",
                        };
                    if (held.Contains((date, AbsenceTypes.ChildSickCallHome))
                        && StatsTid.SharedKernel.Config.DefaultEntitlementConfigs.ChildSickCodes.Any(code => held.Contains((dayBefore, code))))
                        return new
                        {
                            error = "absence_type_not_eligible",
                            absenceType = AbsenceTypes.ChildSickCallHome,
                            date,
                            message = $"Hjemkaldelsesdagen den {date:dd-MM-yyyy} kan ikke registreres: dagen før ({dayBefore:dd-MM-yyyy}) er registreret som barns sygdom, så dagen hører til samme sygdomsforløb.",
                            kind = "child-sick-illness-start",
                        };
                }

                // Rule B: a call-home day needs work above 0 the same day, on the save's worked figure.
                var callHomeDates = touchedDates.Where(d => held.Contains((d, AbsenceTypes.ChildSickCallHome))).ToList();
                if (callHomeDates.Count > 0)
                {
                    var (storedEntries, storedWorkTime) = await ReadStoredWorkAsync(
                        conn, tx, callHomeDates[0], callHomeDates[^1]);
                    foreach (var date in callHomeDates)
                    {
                        if (WorkedHoursOnDay(date, storedEntries, storedWorkTime) > 0m)
                            continue;
                        return new
                        {
                            error = "absence_type_not_eligible",
                            absenceType = AbsenceTypes.ChildSickCallHome,
                            date,
                            message = $"Hjemkaldelsesdagen den {date:dd-MM-yyyy} kræver registreret arbejde samme dag: det er dagen, hvor barnet blev sygt, efter at du var mødt på arbejde.",
                            kind = "child-sick-call-home-without-work",
                        };
                    }
                }
                return null;
            }

            var advisoryBoundBreach = await FindPaidAbsenceDayBoundBreachAsync(
                conn: null, tx: null,
                basisAlreadyRead: Array.Empty<StatsTid.Backend.Api.Services.ConsumptionCalculator.Consumption>());
            if (advisoryBoundBreach is not null)
                return Results.Json(advisoryBoundBreach, statusCode: 422);

            var advisoryChainBreach = await FindChildSickChainBreachAsync(
                conn: null, tx: null,
                basisAlreadyRead: Array.Empty<StatsTid.Backend.Api.Services.ConsumptionCalculator.Consumption>());
            if (advisoryChainBreach is not null)
                return Results.Json(advisoryChainBreach, statusCode: 422);

            var streamId = $"employee-{employeeId}";
            var savedCount = 0;
            IReadOnlyList<SkemaSavedDay> savedDays = [];

            // ── S27 TASK-2706 atomic outer transaction (ADR-018 D3 + D12) ──
            // All TimeEntryRegistered + AbsenceRegistered + EntitlementBalanceAdjusted
            // outbox enqueues, the matching time_entries_projection +
            // absences_projection INSERTs, and the entitlement_balances UPDATE
            // commit together — or roll back together (e.g. on a concurrent-
            // modification quota breach surfaced inside the loop, which throws
            // SkemaQuotaBreachException and triggers tx.RollbackAsync).
            //
            // Per-event ordering invariant: outbox enqueue FIRST (returning the
            // freshly-allocated outbox_id BIGSERIAL), projection INSERT SECOND
            // (consuming outbox_id). This keeps the projection's per-employee
            // monotonic ordering aligned with the global outbox sequence so
            // replay-from-events backfill (TASK-2705) joins cleanly.
            //
            // BEHAVIOR CHANGE vs S26 silent-skip (deferred from S26 Step 7a
            // cycle 2; see SPRINT-27.md TASK-2706 description): pre-S27 a
            // post-validation quota race silently `continue`d the failing
            // entitlement type, returning 200 OK with events committed but
            // no matching balance adjustment. Post-S27 the same race throws
            // SkemaQuotaBreachException → outer tx.RollbackAsync → 422 with
            // body shape matching the pre-validation 422 path so the frontend
            // useSkema.ts retry contract is unchanged. Bundle-rollback: ALL
            // prior TimeEntryRegistered events from the same handler call
            // are rolled back too (whole save is atomic), even quota-unrelated
            // time entries the user typed alongside the breaching absence.
            //
            // S66 / TASK-6603 — ADR-032 D2 TWO-PHASE consumption contract extends this TOCTOU
            // story: the provisional per-row feriedage + rule-engine advisory validation above run
            // PRE-LOCK (the HTTP call must never sit inside the lock). Inside the tx we FIRST take
            // the per-employee advisory lock (D4), THEN re-derive the AUTHORITATIVE per-row
            // feriedage from the dated profile/norm read NOW (so a racing profile-PUT that
            // committed before our lock is visible). The authoritative values stamp
            // AbsenceRegistered.Feriedage AND drive the CheckAndAdjustAsync delta (one valuation,
            // reused — Σ event Feriedage == guard delta). A stale PROVISIONAL advisory result is
            // benign for the WRITE, because the in-lock guard re-enforces the cap against the fresh
            // values. S145 / TASK-14507: the pre-check's phase-2 snapshot is closed before its
            // rule-engine calls (phase 3) and before this transaction opens, and since a re-save can
            // now REDUCE `used`, a reduction can land between that snapshot and our lock. So a stale
            // advisory result can also be a refusal the fresh state would not make: a spurious 422
            // the client may retry, never a wrong write.
            try
            {
                await using var conn = connectionFactory.Create();
                await conn.OpenAsync(ct);
                // ── S127 / TASK-12704 — PIN ReadCommitted EXPLICITLY (PAT-015) ────────────────────
                // Behaviour-neutral (this is what the default overload already resolves to), but the
                // in-lock re-reads below now DEPEND on it and must not depend on a default. This tx's
                // first statement is the blocking `SELECT pg_advisory_xact_lock(...)`; under
                // REPEATABLE READ the snapshot would be taken BEFORE the lock is granted, so the
                // winner's commit — the exact thing we blocked for — would be invisible, and BOTH
                // in-lock re-reads (the S127 approval-status re-read and the S66/D2 authoritative
                // feriedage re-derive) would silently read pre-lock state. ReadCommitted gives each
                // post-lock statement a fresh snapshot. Corollary: never pass an
                // ApprovalAuthorityContext on this transaction (it throws unless RepeatableRead).
                await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct);
                try
                {
                    // ── S66 / TASK-6603 — ADR-032 D2/D4 two-phase consumption cutover ──
                    // PHASE 2 (in-lock authoritative). FIRST acquire the per-employee advisory
                    // lock — before ANY read/write in this tx, so it precedes any FOR UPDATE and is
                    // held to commit (D4). This serializes against a racing profile-PUT revaluation
                    // (TASK-6604, which reuses this same helper).
                    await StatsTid.Backend.Api.Services.EmployeeConsumptionLock.AcquireAsync(
                        conn, tx, employeeId, ct);

                    // ── S136 Step-5a (Codex BLOCKER 1 — the SEC-046 race) — THE AUTHORITATIVE
                    // SUBJECT-STATE RE-CHECK, IN-LOCK ─────────────────────────────────────────────
                    // The D3 write floor above was decided from the UNLOCKED pre-transaction subject
                    // read (the advisory fast path). The deactivation writers — the employment-date
                    // PUTs' R1 lifecycle and the Step-A settlement flip — commit under this SAME
                    // EmployeeConsumptionLock, so a deactivation can land while this save waits on
                    // the acquire above; without this re-read a still-live Employee token would
                    // write for a just-deactivated subject. Re-read is_active on THIS (conn, tx) —
                    // under the lock, seeing the winner's commit via the ReadCommitted pin — and
                    // re-enforce the SAME D3 floor, same 403 shape as the pre-check. Only the
                    // subject's state is consulted here (IsActive, and since S147 / TASK-14710 the
                    // end date the departed-subject floor reads): the pre-tx `user` snapshot keeps
                    // feeding the agreement / norm inputs exactly as before (access-control only).
                    //
                    // SEC-062 — on another person's behalf this read locks the subject's row (FOR
                    // UPDATE, the terminated-inclusive overload) and the organisation-drift guard
                    // follows its 404, before the floor refusal and everything else: the scope check
                    // read the subject on its own connection, and a transfer takes no `employee-`
                    // lock, so only the locked row is stable. It must be in the organisation the check
                    // authorised (a null authorisation fails closed), or the save rolls back with 409.
                    // A save of one's own data keeps the plain read and meets no guard.
                    var lockedSubject = saveOnBehalf
                        ? (await userRepo.GetByIdWithVersionIncludingTerminatedAsync(conn, tx, employeeId, ct))?.User
                        : await userRepo.GetByIdIncludingTerminatedAsync(conn, tx, employeeId, ct);
                    if (lockedSubject is null)
                    {
                        // The row vanished between the pre-check and the lock (no production path
                        // hard-deletes users; defensive symmetry with the pre-check's 404).
                        await tx.RollbackAsync(ct);
                        return Results.NotFound(new { error = "Employee not found" });
                    }
                    if (saveOnBehalf
                        && (saveAuthorisedOrgId is null
                            || !string.Equals(lockedSubject.PrimaryOrgId, saveAuthorisedOrgId, StringComparison.Ordinal)))
                        return await OrganisationDriftGuard.RefuseAsync(
                            tx, loggerFactory, actor, "POST /api/skema/{employeeId}/save", ct);
                    // S147 / TASK-14710 — the SAME DepartedSubjectWriteFloor as the pre-check
                    // (departed subject AND (self OR below LocalHR)), on the in-lock row and the
                    // handler's single `today`. The deactivation can still land while we wait on the
                    // lock (a manual deactivation, a past-grace end date entered by HR, Step A on D+6);
                    // the end-date arm needs no lock — it is a date already on the row.
                    var lockedFloorClause = DepartedSubjectWriteFloor.RefusingClause(lockedSubject, actor, today);
                    if (lockedFloorClause is not null)
                    {
                        // No write has been issued yet; rollback explicitly and refuse with the
                        // pre-check's exact 403 shape (one contract, whichever check fires).
                        await tx.RollbackAsync(ct);
                        return DepartedSubjectWriteFloor.Refusal(
                            loggerFactory, actor, lockedSubject.UserId, lockedFloorClause,
                            "POST /api/skema/{employeeId}/save (in-lock)");
                    }

                    // ── S136 / TASK-13603 — THE EMPLOYMENT-WINDOW GATE (ADR-040 D1–D3), IN-LOCK ────
                    // Every date this save would write — across ALL THREE arrays: Entries, Absences,
                    // AND WorkTime — must lie inside the subject's employment window. When S136 added
                    // it, this was the FIRST date gate Entries and Absences had (only WorkTime was
                    // month-bounded then, by the S56 pre-tx check above). Since S145 Step 7a (B-1,
                    // R-128) all three arrays are month-bounded by the pre-tx checks above, so every
                    // date reaching this gate lies in the requested month. Refusal is date-free via
                    // the shared EmploymentWindowGate (ONE predicate + ONE 422 construction site; see
                    // that class for the do-not-add-date-fields rule).
                    //
                    // Placement is the LOCK REGIME (S136 refinement, Codex-B1): the employment-date
                    // PUTs acquire this SAME EmployeeConsumptionLock as their first in-tx statement,
                    // so evaluating the window HERE — after our acquire, on the (conn, tx) resolver
                    // overload, under this tx's ReadCommitted pin — is the authoritative check: a
                    // concurrent window-edit/registration pair cannot interleave into out-of-window
                    // data (the same three-ingredient PAT-015 story as the approval re-read below).
                    //
                    // IN-TX ORDER RULE (fixed total order): EmployeeConsumptionLock acquisition FIRST,
                    // then the D3 subject-state re-check above, then this window gate, then the
                    // approval-period status check; the worklist rows come last, appended in
                    // WorklistRowOrder's canonical order (the settled years by entitlement type,
                    // ordinal, then year; this save writes no EXPORTED_MONTH row), because other
                    // writers append to the same rows and two transactions taking those row locks
                    // in different orders deadlock (R-5a-72; F3, PAT-015). A customary-day write
                    // takes this employee lock too, before any row lock (S150 TASK-15051, R-5a-85),
                    // so it and this save take turns. WITHIN THIS TRANSACTION the window outranks the approval status
                    // deliberately — non-employment is the strongest fact about a date (the ADR-040
                    // D5 tie-break spirit).
                    //
                    // S136 Step-5a truth-up (Codex WARNING): that precedence holds only INSIDE the
                    // tx. This endpoint also runs a PRE-TX month-lock
                    // fast path (the advisory approval read further up), so an out-of-window date
                    // in a locked month is answered 409 THERE, before this gate ever runs — a
                    // CHOSEN divergence, not an accident: both paths refuse fail-closed, and the
                    // fast path saves opening a transaction for the common locked-month case. Do
                    // not "fix" the fast path to re-establish window-first precedence end-to-end.
                    //
                    // Evaluated PER DISTINCT DATE through the resolver rather than min/max-collapsed:
                    // interval reasoning ("min and max employed ⇒ all between employed") is only
                    // valid for the current single-spell storage, and ADR-040 D1's whole point is
                    // that consumers must not bake that assumption in — when the spells increment
                    // ships (re-hire), gaps between spells make it wrong. The resolver call is a
                    // single-row indexed read on this tx's connection; a save carries at most 31
                    // distinct dates (all three arrays are month-bounded, see above).
                    // A cleared cell's date is judged too (addendum A1 D-2): a clear writes on that
                    // date (its event and the retired row's marker), so it answers the same date-free
                    // 422 outside the window.
                    var registrationDates = new SortedSet<DateOnly>();
                    foreach (var entry in request.Entries ?? Array.Empty<SkemaEntry>())
                        registrationDates.Add(entry.Date);
                    foreach (var absence in request.Absences ?? Array.Empty<SkemaAbsence>())
                        registrationDates.Add(absence.Date);
                    foreach (var day in request.WorkTime ?? Array.Empty<SkemaWorkTimeDay>())
                        registrationDates.Add(day.Date);
                    registrationDates.UnionWith(clearedEntries.Select(c => c.Date));
                    registrationDates.UnionWith(clearedAbsences.Select(c => c.Date));
                    registrationDates.UnionWith(clearedWorkTime.Select(c => c.Date));
                    foreach (var registrationDate in registrationDates)
                    {
                        var windowStatus = await employmentWindowResolver.GetStatusAsync(
                            conn, tx, employeeId, registrationDate, ct);
                        if (StatsTid.Backend.Api.Services.EmploymentWindowGate.IsOutsideEmploymentWindow(windowStatus))
                        {
                            // No write has been issued yet (this precedes every enqueue/INSERT in
                            // the tx); rollback explicitly and return the shared date-free 422.
                            await tx.RollbackAsync(ct);
                            return StatsTid.Backend.Api.Services.EmploymentWindowGate.OutsideEmploymentPeriod();
                        }
                    }

                    // ── S127 / TASK-12704 — THE AUTHORITATIVE APPROVAL-STATUS RE-READ ─────────────
                    // After the lock, before ANY write. Holding the lock is necessary but NOT
                    // sufficient: the pre-transaction check above ran on its own connection, outside
                    // this transaction and outside the lock. A send command — which takes THIS SAME
                    // lock — can have validated and committed EMPLOYEE_APPROVED while we blocked on
                    // the acquire; without re-reading we would commit entries into a month that is
                    // already manager-visible, on a read that is now stale. That is the write half of
                    // refinement §1 defect 4.
                    //
                    // The (conn, tx) overload is REQUIRED (TASK-12702): the connection-owning overload
                    // opens a private connection, which sits outside this transaction and therefore
                    // outside the lock's protection — it would re-introduce the same staleness.
                    //
                    // Exact month, natural key ([monthStart, monthEnd]) — identical arguments to the
                    // pre-transaction read, so the two askings resolve the same row. It sees the
                    // winner's commit only because this transaction pins ReadCommitted above
                    // (PAT-015) — under RepeatableRead this re-read would be a no-op.
                    //
                    // Returns the pre-transaction path's 409 verbatim via the shared construction site
                    // — the frontend sees one contract regardless of which check fired. Returning here
                    // rather than throwing leaves the transaction uncommitted; `await using var tx`
                    // disposes on the way out and rolls back, before any write has been issued.
                    var inLockPeriod = await approvalRepo.GetByEmployeeAndPeriodAsync(
                        conn, tx, employeeId, monthStart, monthEnd, ct);
                    if (ApprovalPeriodSaveLock.IsPeriodLockedForSave(inLockPeriod))
                    {
                        await tx.RollbackAsync(ct);
                        return ApprovalPeriodSaveLock.PeriodLockedForSaveConflict(inLockPeriod!);
                    }

                    // ── THE IN-LOCK ORDER (addendum A1 D-4) ──────────────────────────────────────────
                    // (1) one authoritative read of every cell the save posts or clears (here); (2) the
                    // guards on the resulting state: the all-types cap, the full-day guard, the bound,
                    // the child's-sick judge; (3) the clears; (4) the posted writes; (5) one balance pass
                    // over the posted and cleared entitlement types. Nothing reads "current" rows after
                    // the first retire or insert: the step-2 guards read before any write, and the
                    // balance writer's seed sum in step 5 is a separate read of its own (QUAL-196).
                    //
                    // Step 1. On this (conn, tx), under the lock, so a save of the same employee that
                    // committed while we waited is visible and none can interleave. Every value a clear
                    // carries (the retired registration's event id, its hours, its feriedage) and the
                    // replaced feriedage of the balance delta come from this read, never from the
                    // advisory reads before the transaction. A cleared cell with no current row is a
                    // no-op: no event, no audit row, no balance change.
                    var currentAbsenceCells = await ReadCurrentAbsenceCellsAsync(conn, tx);
                    var replacedByEntitlementType = ReplacedFeriedageByType(currentAbsenceCells);
                    var absenceRowsToClear = currentAbsenceCells
                        .Where(r => clearedAbsenceCells.Contains((r.Date, r.AbsenceType)))
                        .ToDictionary(r => (r.Date, r.AbsenceType));
                    var entryRowsToClear = new Dictionary<(DateOnly Date, string ProjectCode), TimeEntryProjectionRow>();
                    if (clearedEntryCells.Count > 0)
                    {
                        var currentEntries = await timeEntryProjectionRepo.GetByEmployeeAndDateRangeAsync(
                            conn, tx, employeeId, clearedEntryCells.Min(c => c.Date), clearedEntryCells.Max(c => c.Date), ct);
                        foreach (var row in currentEntries)
                        {
                            // The clear retires Skema rows only (the shared mark's source = 'SKEMA').
                            if (row.Source == HoursSource.Skema && row.TaskId is not null
                                && clearedEntryCells.Contains((row.Date, row.TaskId)))
                                entryRowsToClear[(row.Date, row.TaskId)] = row;
                        }
                    }
                    var workTimeDaysToClear = (await workTimeProjectionRepo.GetCurrentDaysAsync(
                            conn, tx, employeeId, clearedWorkTimeDates, ct))
                        .ToDictionary(d => d.Date);

                    // THEN re-read the AUTHORITATIVE per-day basis INSIDE the lock. This re-read is the
                    // whole point of D2's two phases: a profile PUT that committed before we acquired the
                    // lock MUST now be visible. The profile resolver opens its OWN connection (not enrolled
                    // in this tx) — that is fine: the advisory lock serializes the WRITERS, so the resolver
                    // observes whatever committed before the lock, never a half-written racing PUT (D4
                    // separate-connection rationale; obligation 6). The configuration is read on THIS
                    // (conn, tx) through the transactional entry (S150 R19): never the request's stretch
                    // cache, which may hold a figure read before the wait. The basis feeds the in-lock
                    // guards below and the touched days' derivation; the recorded per-row days are the
                    // derivation's (step 2c), which the guard delta sums (the single-valuation identity:
                    // Σ event Feriedage == the type's posted side of the delta).
                    // S73 / TASK-7301 Step-7a B1 — resolve the full-day-only rows UNDER the lock
                    // (in-tx dated config read) so the authoritative consumption divisor for those
                    // rows is the SAME rounded basis the in-lock full-day guard requires: an exact
                    // full day records EXACTLY 1.0 feriedage (Σ over two full days = 2.0, never
                    // 2.0008 that would spuriously breach the 2-day CARE_DAY quota).
                    var authoritativeFullDayOnly = request.Absences is { Length: > 0 }
                        ? await ResolveFullDayOnlyIndicesAsync(conn, tx)
                        : (IReadOnlySet<int>)new HashSet<int>();
                    var authoritativeConsumption = request.Absences is { Length: > 0 }
                        ? await consumptionCalculator.ComputeAsync(
                            conn, tx, employeeId,
                            request.Absences.Select(a => (a.Date, a.Hours)).ToList(),
                            user.PrimaryOrgId, ct, authoritativeFullDayOnly)
                        : (IReadOnlyList<StatsTid.Backend.Api.Services.ConsumptionCalculator.Consumption>)
                            Array.Empty<StatsTid.Backend.Api.Services.ConsumptionCalculator.Consumption>();

                    // ── S66 / TASK-6603 FIX-FORWARD — in-lock authoritative re-checks (ADR-032 D2/D3) ──
                    // The pre-tx guards (the D3 per-day norm cap and the per-type batch anchor's
                    // profile-missing 422, both further up) ran BEFORE the advisory lock against a
                    // possibly-stale norm. A profile PUT (TASK-6604) that committed between those
                    // checks and THIS recompute lowered or
                    // removed fullDayHours — so the authoritative values just re-derived inside the lock
                    // are the source of truth and MUST be re-validated here (the racing-save loser gets a
                    // clean 422, never a 500 or an unvalued persist). On any violation we throw
                    // SkemaConsumptionValidationException → outer tx.RollbackAsync → the SAME 422 body the
                    // matching pre-tx guard returns. The pre-tx guards stay the cheap common fast path
                    // (unchanged semantics); this is the enforcement point.
                    if (request.Absences is { Length: > 0 })
                    {
                        // B1 — fail-closed per row: an entitlement-consuming row with a null
                        // authoritative fullDayHours (no dated profile covers the date under the in-lock
                        // read) must abort the save with the employment_profile_missing 422 family — never
                        // persist a null-valued (Feriedage=null) consuming row that contributes a ZERO
                        // guard delta (the old `?? 0m` fail-open hole). Non-entitlement rows are unaffected
                        // (they legitimately carry null Feriedage by design).
                        for (var i = 0; i < request.Absences.Length; i++)
                        {
                            var absence = request.Absences[i];
                            if (GetEntitlementType(absence.AbsenceType) is null)
                                continue; // non-entitlement row — null fullDayHours is fine.
                            if (authoritativeConsumption[i].FullDayHours is null)
                                throw new SkemaConsumptionValidationException(new
                                {
                                    error = "employment_profile_missing",
                                    absenceType = GetEntitlementType(absence.AbsenceType),
                                    date = absence.Date,
                                    message = $"Kan ikke validere Ferie/særlige feriedage for {absence.Date:dd-MM-yyyy}: ansættelsesprofil mangler."
                                });
                        }

                        // B2 — re-check the D3 all-types daily-hours cap against the AUTHORITATIVE
                        // fullDayHours (a racing PUT may have lowered the norm since the pre-tx check, which
                        // would persist a per-row dayEquivalent > 1.0). Per date, mirroring the pre-tx D3
                        // guard's branches: positive planned hours ⇒ Σ all-types hours ≤ fullDayHours; zero
                        // (a weekend day or a søgnehelligdag) ⇒ entitlement rows already rejected by B1's sibling pre-tx weekend guard
                        // path, but a racing norm→0 is re-caught here (entitlement rows ⇒ 422; non-entitlement
                        // rows keep the legacy flat-7.4 cap); null fullDayHours for entitlement rows is owned
                        // by B1 above, and a null on a purely non-entitlement date defers to the pre-tx
                        // anchor family (no in-lock cap to apply). fullDayHours is constant per date (cached
                        // in ComputeAsync), so the first row's value represents the date.
                        // The in-lock paid-absence day bound (ADR-043 D2) runs after this block, outside
                        // it, so it also judges saves with no absences; on a date both refuse, this cap's
                        // body answers first. Of the non-entitlement rows the zero-planned branch admits up
                        // to the flat 7.4, none is then saved: the bound refuses every hour of absence on a
                        // zero-planned day (RQ-f).
                        var authByDate = request.Absences
                            .Select((a, i) => (a.Date, a.AbsenceType, a.Hours, authoritativeConsumption[i].FullDayHours))
                            .GroupBy(r => r.Date);
                        foreach (var dayGroup in authByDate)
                        {
                            var date = dayGroup.Key;
                            var fullDayHours = dayGroup.First().FullDayHours;
                            if (fullDayHours is null)
                                continue; // entitlement rows handled by B1; non-entitlement defers to anchor family.

                            if (fullDayHours.Value > 0m)
                            {
                                // S73 / TASK-7301 (H1) — in-lock mirror of the pre-tx D3 cap:
                                // compare against the SAME RoundBasis-rounded basis (ADR-032 D1)
                                // the full-day rule uses, so the exact rounded full day is bookable.
                                var cappedHours = RoundBasis(fullDayHours)!.Value;
                                var totalHours = dayGroup.Sum(r => r.Hours);
                                if (totalHours > cappedHours)
                                    throw new SkemaConsumptionValidationException(new
                                    {
                                        error = "Total absence hours exceed norm day",
                                        date,
                                        totalHours,
                                        maxHours = cappedHours,
                                    });
                            }
                            else
                            {
                                // Zero-norm day (racing norm→0): entitlement rows cannot be booked.
                                var offendingRows = dayGroup
                                    .Where(r => GetEntitlementType(r.AbsenceType) is not null)
                                    .ToList();
                                if (offendingRows.Count > 0)
                                    throw new SkemaConsumptionValidationException(new
                                    {
                                        error = "Entitlement absence on a non-working day",
                                        date,
                                        absenceTypes = offendingRows.Select(r => r.AbsenceType).ToArray(),
                                        message = $"Ferie/særlige feriedage kan ikke registreres på en arbejdsfri dag ({date:dd-MM-yyyy}).",
                                    });

                                var nonEntitlementHours = dayGroup.Sum(r => r.Hours);
                                if (nonEntitlementHours > StandardDayHours)
                                    throw new SkemaConsumptionValidationException(new
                                    {
                                        error = "Total absence hours exceed norm day",
                                        date,
                                        totalHours = nonEntitlementHours,
                                        maxHours = StandardDayHours,
                                    });
                            }
                        }

                        // B3 (S73 / TASK-7301) — the R2 FULL-DAY-ONLY re-check. The IN-LOCK
                        // site is REQUIRED (the S70 B1 lesson: ANY enumeration-time predicate
                        // must be re-evaluated under the lock). Mirrors the pre-tx guard
                        // (same skip set, same 422 body) reading the AUTHORITATIVE in-lock
                        // fullDayHours re-derived above, so a racing profile-PUT that changed
                        // the day's basis between the pre-tx mirror and this lock is re-enforced
                        // here (the racing-save loser gets the same clean 422, never an
                        // exact-by-stale-basis persist). Null basis is owned by B1 (fail-closed);
                        // zero-norm by B2's weekend branch.
                        //
                        // S73 Step-7a cycle-2 B1 (TOCTOU) — the full-day predicate is read EXACTLY
                        // ONCE in-lock: `authoritativeFullDayOnly` was resolved above (the in-lock call)
                        // by ResolveFullDayOnlyIndicesAsync(conn, tx) AND fed to the in-lock
                        // ComputeAsync that produced `authoritativeConsumption`. The guard REUSES
                        // that same index set rather than querying entitlement_configs a second
                        // time. entitlement_configs is GLOBAL (not under the per-employee D4
                        // advisory lock); under READ COMMITTED a concurrent GlobalAdmin config
                        // creation between two independent reads could otherwise make the divisor
                        // (raw) and the guard (fullDayOnly=true) disagree — re-introducing the
                        // 1.0004 divergence in that race. ONE snapshot ⇒ divisor and guard agree
                        // by construction: a row is full-day-divided IFF it is full-day-guarded.
                        {
                            for (var i = 0; i < request.Absences.Length; i++)
                            {
                                var absence = request.Absences[i];
                                if (!authoritativeFullDayOnly.Contains(i))
                                    continue; // non-entitlement OR not full-day-only — same snapshot as the divisor.

                                var basis = authoritativeConsumption[i].FullDayHours;
                                if (basis is null || basis.Value <= 0m)
                                    continue; // null → B1 (fail-closed); zero-norm → B2's weekend branch.

                                var requiredHours = RoundBasis(basis)!.Value;
                                if (absence.Hours != requiredHours)
                                    throw new SkemaConsumptionValidationException(new
                                    {
                                        error = "absence_full_day_only",
                                        absenceType = absence.AbsenceType,
                                        date = absence.Date,
                                        requiredHours,
                                        message = AbsenceTypeLabels.FullDayOnlyMessage(absence.AbsenceType, requiredHours, absence.Date),
                                    });
                            }
                        }
                    }

                    // ── The paid-absence day bound, AUTHORITATIVE (ADR-043 D2) ──
                    // The same rule as the advisory check before the transaction
                    // (FindPaidAbsenceDayBoundBreachAsync), judged here on the day as committed while
                    // this save holds the per-employee lock: a save of the same employee that committed
                    // while we waited is visible (the ReadCommitted pin above), and none of our own rows
                    // is written yet, so the replaced-cell exclusion sees exactly the rows this save
                    // will replace. Outside the absences block, so a save with no absences (work added
                    // to a day holding paid absence) is judged too; after B1-B3, so on a date both
                    // refuse the all-types cap answers first. Planned reuses the basis the authoritative
                    // consumption read under this lock. A breach throws, the catch below rolls the
                    // whole save back, and the answer is the advisory check's 422 body. The bound is
                    // judged before the writes, so it answers before the quota guard that runs with them.
                    var lockedBoundBreach = await FindPaidAbsenceDayBoundBreachAsync(
                        conn, tx, authoritativeConsumption);
                    if (lockedBoundBreach is not null)
                        throw new SkemaConsumptionValidationException(lockedBoundBreach);

                    // ── The child's-sick judge, AUTHORITATIVE (QUAL-236; FindChildSickChainBreachAsync) ──
                    // The same illness chain, rule A and rule B as the advisory check, judged on the
                    // absence, entry and work-time rows as committed while this save holds the
                    // per-employee lock, before any write, right after the bound (so on a date both
                    // refuse, the bound answers first). Planned hours reuse the basis the authoritative
                    // consumption read under this lock. A breach throws, the catch below rolls the save
                    // back, and the answer is the advisory check's 422 body.
                    var lockedChainBreach = await FindChildSickChainBreachAsync(
                        conn, tx, authoritativeConsumption);
                    if (lockedChainBreach is not null)
                        throw new SkemaConsumptionValidationException(lockedChainBreach);

                    // Step 2c. THE TOUCHED DAYS' QUOTA USE (S150 P-4; r3.1 REF:148-150). Every quota row on a
                    // day this save touches gets the use that day, as it will stand after the save, allows it
                    // (QuotaUseDeriver.DeriveDay over DayAllocation): a posted row records it in its
                    // AbsenceRegistered.Feriedage (step 4); a row the save neither posts nor clears whose use
                    // moves is re-derived in step 5 (EntitlementBalanceRevalued, SKEMA_SAVE). A day is TOUCHED
                    // only when this transaction emits an event for it (obligation 9): a posted entry,
                    // work-time day or absence, or a clear that retires a current row (step 1's read); a clear
                    // of nothing touches nothing, so every touched day has an event to name as the trigger.
                    // Read before any write, on this (conn, tx) under the lock: the stored absences and entries
                    // (the work time on its own connection, see ReadStoredWorkAsync), the dated record through
                    // the resolver (committed state, obligation 6), the configuration through the
                    // transactional entry (R19) and the day's custom on this (conn, tx), reusing the basis and
                    // custom the authoritative read above took for the posted days; the custom is allocated
                    // first (RQ-f). The day's absences are the bound's: the stored current rows the save neither
                    // replaces nor clears, then the posted rows; worked is the save's one worked figure
                    // (WorkedHoursOnDay). A day with no quota row derives nothing; a day no dated profile
                    // covers keeps every row as recorded.
                    var postedForWrite = request.Absences ?? Array.Empty<SkemaAbsence>();
                    var postedAbsenceEventIds = postedForWrite.Select(_ => Guid.NewGuid()).ToArray();
                    var derivedPostedUse = new decimal?[postedForWrite.Length];
                    var rederivedRows = new List<(AbsenceProjectionRow Row, decimal NewUse, EmploymentProfile Profile)>();
                    var touchedDates = new SortedSet<DateOnly>(
                        (request.Entries ?? Array.Empty<SkemaEntry>()).Select(e => e.Date)
                            .Concat((request.WorkTime ?? Array.Empty<SkemaWorkTimeDay>()).Select(d => d.Date))
                            .Concat(postedForWrite.Select(a => a.Date))
                            .Concat(entryRowsToClear.Keys.Select(k => k.Date))
                            .Concat(workTimeDaysToClear.Keys)
                            .Concat(absenceRowsToClear.Keys.Select(k => k.Date)));
                    if (touchedDates.Count > 0)
                    {
                        var touchedBasis = new Dictionary<DateOnly, StatsTid.Backend.Api.Services.ConsumptionCalculator.DayBasis>();
                        foreach (var consumption in authoritativeConsumption)
                            touchedBasis[consumption.Date] = new(consumption.FullDayHours, consumption.Custom);
                        // The day's custom, its first claimant (RQ-f), read on this (conn, tx) after the lock.
                        var touchedCustoms = consumptionCalculator.CustomReader(conn, tx);
                        var storedDayAbsences = await absenceProjectionRepo.GetByEmployeeAndDateRangeAsync(
                            conn, tx, employeeId, touchedDates.Min, touchedDates.Max, ct);
                        var (storedDayEntries, storedDayWork) = await ReadStoredWorkAsync(
                            conn, tx, touchedDates.Min, touchedDates.Max);
                        foreach (var date in touchedDates)
                        {
                            var keptRows = storedDayAbsences
                                .Where(r => r.Date == date)
                                .Where(r => !(r.Source == HoursSource.Skema
                                    && (postedAbsenceCells.Contains((r.Date, r.AbsenceType))
                                        || clearedAbsenceCells.Contains((r.Date, r.AbsenceType)))))
                                .ToList();
                            var postedOfDay = Enumerable.Range(0, postedForWrite.Length)
                                .Where(i => postedForWrite[i].Date == date)
                                .ToList();
                            if (!keptRows.Any(r => AbsenceClassification.QuotaTypes.Contains(r.AbsenceType))
                                && !postedOfDay.Any(i => AbsenceClassification.QuotaTypes.Contains(postedForWrite[i].AbsenceType)))
                                continue;

                            var datedProfile = await profileResolver.GetByEmployeeIdAtAsync(employeeId, date, ct);
                            StatsTid.Backend.Api.Services.ConsumptionCalculator.DayBasis dayBasis = default;
                            if (datedProfile is not null && !touchedBasis.TryGetValue(date, out dayBasis))
                                dayBasis = await consumptionCalculator.DayBasisForProfileAsync(
                                    conn, tx, datedProfile, date, user.PrimaryOrgId, touchedCustoms, ct);

                            var dayRows = keptRows
                                .Select(r => new StatsTid.Backend.Api.Services.QuotaUseRow(r.EventId, r.AbsenceType, r.Hours, r.Feriedage))
                                .Concat(postedOfDay.Select(i => new StatsTid.Backend.Api.Services.QuotaUseRow(
                                    postedAbsenceEventIds[i], postedForWrite[i].AbsenceType, postedForWrite[i].Hours, null)))
                                .ToList();
                            var uses = StatsTid.Backend.Api.Services.QuotaUseDeriver.DeriveDay(
                                datedProfile is null ? null : dayBasis.Planned,
                                WorkedHoursOnDay(date, storedDayEntries, storedDayWork), dayRows,
                                dayBasis.Custom.Credit);
                            for (var k = 0; k < keptRows.Count; k++)
                            {
                                if (uses[k] is { } use
                                    && use != StatsTid.Backend.Api.Services.QuotaUseDeriver.RecordedOrLegacy(keptRows[k]))
                                    rederivedRows.Add((keptRows[k], use, datedProfile!));
                            }
                            for (var k = 0; k < postedOfDay.Count; k++)
                                derivedPostedUse[postedOfDay[k]] = uses[keptRows.Count + k];
                        }
                    }

                    // The first event this transaction emits for each date, in append order (R26): the
                    // triggering event a re-derived or settled group names. Noted at every date-bearing
                    // enqueue below (the clears, then the posted entries, work time and absences).
                    var firstEventOnDate = new Dictionary<DateOnly, (int Order, Guid EventId)>();
                    void NoteEvent(DateOnly date, Guid eventId) =>
                        firstEventOnDate.TryAdd(date, (firstEventOnDate.Count, eventId));
                    Guid FirstEventOn(IEnumerable<DateOnly> dates) =>
                        dates.Where(firstEventOnDate.ContainsKey)
                            .Select(d => firstEventOnDate[d])
                            .MinBy(e => e.Order)
                            .EventId;

                    // Step 3. THE CLEARS (owner Q2; addendum A1 D-3, D-4, D-5). For each cleared cell with
                    // a current row from step 1: enqueue its …Cleared event FIRST (allocating the outbox
                    // id, ADR-018 D3), then retire the row with that id (exactly one row, else the
                    // repository throws and the save rolls back), then the event's audit row, all in this
                    // transaction. The event rides employee-{id}, the stream of the registration it
                    // retires, which committed earlier under this same lock and so holds a smaller outbox
                    // id (ADR-018 D5). Nothing is inserted: the row is kept, marked, for replay and audit.
                    // A clear adds no saved count (`saved` counts registration events). The audit row's
                    // target organisation is the employee's, from the in-lock subject read above
                    // (terminated-inclusive, so HR's clear for a leaver records the leaver's org).
                    var clearAuditTargetOrgId = lockedSubject.PrimaryOrgId;
                    async Task WriteClearAuditRowAsync<TEvent>(
                        TEvent clearEvent, long clearOutboxId, IAuditProjectionMapper<TEvent> mapper)
                        where TEvent : DomainEventBase
                    {
                        var auditCtx = new AuditProjectionContext(
                            ActorId: actor.ActorId,
                            ActorPrimaryOrgId: actor.OrgId,
                            CorrelationId: actor.CorrelationId,
                            OccurredAt: new DateTimeOffset(clearEvent.OccurredAt),
                            ResolvedTargetOrgId: clearAuditTargetOrgId);
                        await auditRepo.InsertAsync(conn, tx, clearEvent.EventId, clearOutboxId,
                            clearEvent.EventType, mapper.Map(clearEvent, auditCtx), auditCtx, ct);
                    }

                    foreach (var cleared in clearedEntries)
                    {
                        if (!entryRowsToClear.TryGetValue((cleared.Date, cleared.ProjectCode), out var row))
                            continue; // nothing current to remove: a removal of nothing records nothing.
                        var clearEvent = new TimeEntryCleared
                        {
                            EmployeeId = employeeId,
                            Date = row.Date,
                            TaskId = row.TaskId!,
                            ClearedEventId = row.EventId,
                            ClearedHours = row.Hours,
                            ActorId = actor.ActorId,
                            ActorRole = actor.ActorRole,
                            CorrelationId = actor.CorrelationId
                        };
                        var clearOutboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, streamId, clearEvent, ct);
                        NoteEvent(row.Date, clearEvent.EventId);
                        await timeEntryProjectionRepo.RetireSkemaCellAsync(
                            conn, tx, employeeId, row.Date, row.TaskId!, clearOutboxId, ct);
                        await WriteClearAuditRowAsync(clearEvent, clearOutboxId, timeEntryClearedAuditMapper);
                    }

                    foreach (var cleared in clearedWorkTime)
                    {
                        if (!workTimeDaysToClear.TryGetValue(cleared.Date, out var day))
                            continue;
                        var clearEvent = new WorkTimeCleared
                        {
                            EmployeeId = employeeId,
                            Date = day.Date,
                            // The registration whose outbox id the row held at step 1; the clear below
                            // advances that id to its own (addendum A1 D-3).
                            ClearedEventId = day.RegisteredEventId,
                            ClearedHours = WorkClock.StoredDayHours(loggerFactory, employeeId, day.Date, day.Intervals),
                            ActorId = actor.ActorId,
                            ActorRole = actor.ActorRole,
                            CorrelationId = actor.CorrelationId
                        };
                        var clearOutboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, streamId, clearEvent, ct);
                        NoteEvent(day.Date, clearEvent.EventId);
                        await workTimeProjectionRepo.ClearDayAsync(conn, tx, employeeId, day.Date, clearOutboxId, ct);
                        await WriteClearAuditRowAsync(clearEvent, clearOutboxId, workTimeClearedAuditMapper);
                    }

                    // The entitlement types whose cleared rows were retired, in order: step 5 gives their
                    // stored feriedage back (replacedByEntitlementType holds it, from step 1).
                    var clearedBalanceTypes = new List<string>();
                    foreach (var cleared in clearedAbsences)
                    {
                        if (!absenceRowsToClear.TryGetValue((cleared.Date, cleared.AbsenceType), out var row))
                            continue;
                        AbsenceToEntitlementType.TryGetValue(row.AbsenceType, out var clearedType);
                        var clearEvent = new AbsenceCleared
                        {
                            EmployeeId = employeeId,
                            Date = row.Date,
                            AbsenceType = row.AbsenceType,
                            ClearedEventId = row.EventId,
                            ClearedHours = row.Hours,
                            // What is stored is what is given back (ADR-032 D2), never a recomputation;
                            // null for a type that draws on no balance.
                            ClearedFeriedage = clearedType is null ? null : row.Feriedage,
                            ActorId = actor.ActorId,
                            ActorRole = actor.ActorRole,
                            CorrelationId = actor.CorrelationId
                        };
                        var clearOutboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, streamId, clearEvent, ct);
                        NoteEvent(row.Date, clearEvent.EventId);
                        await absenceProjectionRepo.RetireSkemaCellAsync(
                            conn, tx, employeeId, row.Date, row.AbsenceType, clearOutboxId, ct);
                        await WriteClearAuditRowAsync(clearEvent, clearOutboxId, absenceClearedAuditMapper);
                        if (clearedType is not null && !clearedBalanceTypes.Contains(clearedType))
                            clearedBalanceTypes.Add(clearedType);
                    }

                    // Step 4. The posted writes, in this order: entries, work time, absences.

                    // Save time entries (outbox enqueue + projection INSERT inside outer tx).
                    //
                    // S145 / TASK-14507 (A0) — a Skema save REPLACES the cell. Each posted entry still
                    // appends its own TimeEntryRegistered (events stay append-only), now stamped
                    // Source = SKEMA; the projection insert then retires the cell's current Skema row
                    // (mark, then insert) so exactly one current row remains per (date, task). Cells
                    // are processed in posted order, so a cell posted twice in one save ends at the
                    // later value.
                    if (request.Entries is not null)
                    {
                        foreach (var entry in request.Entries)
                        {
                            var @event = new TimeEntryRegistered
                            {
                                EmployeeId = employeeId,
                                Date = entry.Date,
                                Hours = entry.Hours,
                                TaskId = entry.ProjectCode,
                                ActivityType = "NORMAL",
                                AgreementCode = agreementCode,
                                // S66 / TASK-6603 ASYMMETRY (DELIBERATE): TimeEntryRegistered.OkVersion
                                // stays live user.OkVersion — entry-date OK stamping is out of ADR-032
                                // D2 scope (D2 covers absence consumption only). Only
                                // AbsenceRegistered.OkVersion was moved to OkVersionResolver(entry-date).
                                OkVersion = user.OkVersion,
                                Source = HoursSource.Skema,
                                ActorId = actor.ActorId,
                                ActorRole = actor.ActorRole,
                                CorrelationId = actor.CorrelationId
                            };
                            // Per-event ordering: enqueue FIRST (allocates outbox_id), projection SECOND.
                            var outboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, streamId, @event, ct);
                            NoteEvent(entry.Date, @event.EventId);
                            await timeEntryProjectionRepo.InsertAsync(conn, tx, @event, outboxId, ct);
                            savedCount++;
                        }
                    }

                    // ── TASK-5603 self-recorded work time ("Arbejdstid") ──
                    // Dedicated branch (NOT the project-entry / absence classifier).
                    // Each day emits a latest-wins WorkTimeRegistered event: enqueue
                    // FIRST (allocates outbox_id), then UpsertAsync SECOND consuming that
                    // id — same per-event ordering invariant as the time-entry branch
                    // above, all inside the outer atomic tx (ADR-018 D3/D13). Re-saving a
                    // day emits a NEW event; latest-wins is resolved by the projection's
                    // outbox_id guard so a stale replay cannot clobber a newer row.
                    if (request.WorkTime is not null)
                    {
                        foreach (var day in request.WorkTime)
                        {
                            var intervals = (day.Intervals ?? Array.Empty<SkemaWorkInterval>())
                                .Select(i => new WorkInterval { Start = i.Start, End = i.End })
                                .ToList();

                            var @event = new WorkTimeRegistered
                            {
                                EmployeeId = employeeId,
                                Date = day.Date,
                                Intervals = intervals,
                                ActorId = actor.ActorId,
                                ActorRole = actor.ActorRole,
                                CorrelationId = actor.CorrelationId
                            };
                            // Per-event ordering: enqueue FIRST (allocates outbox_id), projection SECOND.
                            var outboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, streamId, @event, ct);
                            NoteEvent(day.Date, @event.EventId);
                            await workTimeProjectionRepo.UpsertAsync(conn, tx, @event, outboxId, ct);
                            savedCount++;
                        }
                    }

                    // Save absences. The signed balance delta in step 5 takes what they replace from step
                    // 1's read (replacedByEntitlementType), made before the first write.
                    var savedByEntitlementType = new Dictionary<string, decimal>(StringComparer.Ordinal);
                    if (request.Absences is not null)
                    {

                        for (var i = 0; i < request.Absences.Length; i++)
                        {
                            var absence = request.Absences[i];
                            var hasEntitlement = AbsenceToEntitlementType.TryGetValue(
                                absence.AbsenceType, out var entitlementType) && entitlementType is not null;

                            // ── ADR-032 D2 authoritative per-row feriedage, S150 P-4 ──
                            // Entitlement-consuming rows carry the use step 2c derived for them in-lock
                            // (allocated ÷ planned on the day as it stands after this save); non-entitlement
                            // absence types (null entitlement mapping, e.g. SICK_DAY / PARENTAL_LEAVE /
                            // LEAVE_*) carry null Feriedage (they consume no entitlement). The same value
                            // drives the balance delta below (single-valuation identity). The event id was
                            // fixed in step 2c, where it broke ties within a code on the day.
                            decimal? rowFeriedage = hasEntitlement
                                ? derivedPostedUse[i]
                                : null;

                            var @event = new AbsenceRegistered
                            {
                                EventId = postedAbsenceEventIds[i],
                                EmployeeId = employeeId,
                                Date = absence.Date,
                                AbsenceType = absence.AbsenceType,
                                Hours = absence.Hours,
                                AgreementCode = agreementCode,
                                // S66 / TASK-6603 — ADR-032 D2 + TASK-1801 precedent: OK version is
                                // stamped from the ABSENCE ENTRY DATE (when the absence occurs), not
                                // the live user.OkVersion, so replays/retroactive saves resolve the
                                // version that was in force on that day deterministically.
                                OkVersion = OkVersionResolver.ResolveVersion(absence.Date),
                                Feriedage = rowFeriedage,
                                // S145 / TASK-14507 (A0) — a Skema save replaces the cell: the insert
                                // below retires the cell's current Skema row before adding this one.
                                Source = HoursSource.Skema,
                                ActorId = actor.ActorId,
                                ActorRole = actor.ActorRole,
                                CorrelationId = actor.CorrelationId
                            };
                            // Per-event ordering: enqueue FIRST (allocates outbox_id), projection SECOND.
                            var outboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, streamId, @event, ct);
                            NoteEvent(absence.Date, @event.EventId);
                            await absenceProjectionRepo.InsertAsync(conn, tx, @event, outboxId, ct);
                            savedCount++;

                            if (hasEntitlement)
                            {
                                if (!savedByEntitlementType.ContainsKey(entitlementType!))
                                    savedByEntitlementType[entitlementType!] = 0m;
                                // Σ the AUTHORITATIVE per-row feriedage (replaces sum-hours-then-÷7.4).
                                // No re-division: the per-row valuation already divided by the day's
                                // real fullDayHours (ADR-032 D2 — single valuation, no NO re-division).
                                savedByEntitlementType[entitlementType!] += rowFeriedage ?? 0m;
                            }
                        }
                    }

                    // Step 5. ONE BALANCE PASS over the posted entitlement types and the types whose
                    // cleared rows step 3 retired (addendum A1 D-4, D-6), then over the (type, year) groups
                    // of the rows step 2c re-derived. Outside the absences block, so a save that only clears
                    // gives its days back too; a cleared cell that retired nothing brings its type no
                    // balance change. Atomically check quota and adjust balances via the (conn, tx)
                    // overloads from S26 TASK-2603(a), so every UPDATE participates in the outer tx. A
                    // breach (concurrent modification raced past the pre-validation HTTP check) throws to
                    // roll back the entire save, the clears with it (S27 TASK-2706).
                    //
                    // S150 (owner Q3 = A; R2, R15) — a SETTLED holiday year (an active settlement, which a
                    // save can reach because its only date gate is the month lock, N-2): the rows above keep
                    // their own days, but the year's counted `used` and the settlement are never touched;
                    // instead the pending figure is set (Σ the year's rows − `used`), exactly ONE
                    // EntitlementBalanceRevalued is emitted for the group (UsedDelta 0, the withheld use, the
                    // pending figure after; its replacements are the re-derived rows of the year) and NO
                    // EntitlementBalanceAdjusted, and the year is reported on HR's worklist (SKEMA_SAVE). A
                    // save there that creates or raises a booking is judged as in an open year (J, R-5a-8)
                    // against the would-be use before the save, `used` + the pending figure the last write set
                    // (WouldBeUsed), and refused with the ordinary quota error.
                    var rederivedGroups = rederivedRows.Count == 0
                        ? (IReadOnlyList<StatsTid.Backend.Api.Services.QuotaUseGroup>)Array.Empty<StatsTid.Backend.Api.Services.QuotaUseGroup>()
                        : await quotaUseDeriver.GroupAsync(employeeId, rederivedRows, user.AgreementCode, ct);
                    var appliedGroups = new HashSet<StatsTid.Backend.Api.Services.QuotaUseGroup>();
                    var settledReports = new List<(string EntitlementType, int EntitlementYear, Guid RevaluedEventId, DateOnly From)>();
                    var balanceAuditCtx = new AuditProjectionContext(
                        ActorId: actor.ActorId,
                        ActorPrimaryOrgId: actor.OrgId,
                        CorrelationId: actor.CorrelationId,
                        OccurredAt: timeProvider.GetUtcNow(), // each event's own OccurredAt replaces it
                        ResolvedTargetOrgId: lockedSubject.PrimaryOrgId);

                    var balanceTypes = savedByEntitlementType.Keys
                        .Concat(clearedBalanceTypes.Where(t => !savedByEntitlementType.ContainsKey(t)))
                        .ToList();
                    foreach (var entitlementType in balanceTypes)
                    {
                        if (!entitlementData.TryGetValue(entitlementType, out var data))
                            continue; // no live config: skipped, as the booking consumed nothing either.

                        // S66 / TASK-6603 — the new side of the delta IS the Σ authoritative per-row
                        // feriedage (already day-equivalents from the in-lock valuation). NO
                        // re-division by StandardDayHours (ADR-032 D2 single valuation): this is
                        // the same value Σ'd into the emitted AbsenceRegistered.Feriedage above. A type
                        // the save only clears posts nothing: 0.
                        //
                        // S145 / TASK-14507 (R23) — the delta is SIGNED: new minus the stored
                        // feriedage of the current rows this save replaced or cleared (step 1, under
                        // the lock). Re-saving a cell unchanged moves `used` by 0; a reduction moves
                        // it down; a clear gives back exactly the cleared rows' stored feriedage. A
                        // first booking replaces nothing, so it is the full new value, exactly as before.
                        var totalFeriedage = savedByEntitlementType.GetValueOrDefault(entitlementType);
                        var replacedDays = replacedByEntitlementType.GetValueOrDefault(entitlementType);
                        var deltaDays = totalFeriedage - replacedDays;

                        // QUAL-196 (owner Q1, 2026-11-11) — the seed inputs of a balance row this
                        // write creates: the absence types the mapping sends to this entitlement
                        // type and the reset_month that keyed the year. The rows above are already
                        // written and the cleared ones retired, so the writer seeds `used` at the Σ
                        // before this save (a give-back into a missing row ends at the right value).
                        var seedAbsenceTypes = AbsenceToEntitlementType
                            .Where(m => string.Equals(m.Value, entitlementType, StringComparison.Ordinal))
                            .Select(m => m.Key)
                            .ToArray();

                        // A clear-only pro-rated type whose dated profile could not be resolved has no
                        // seed quota (phase 1; addendum A1 D-6, N-1): its days go back into an existing
                        // row only, which also supplies an IMMEDIATE type's fraction-scaled cap. No row:
                        // nothing was ever counted against it, so nothing is created; the skip is logged.
                        decimal seedQuota;
                        decimal guardCap;
                        if (data.SeedQuota is { } plannedSeedQuota)
                        {
                            seedQuota = plannedSeedQuota;
                            guardCap = data.GuardCap!.Value;
                        }
                        else
                        {
                            var existingBalance = await entitlementBalanceRepo.GetByEmployeeAndTypeAsync(
                                conn, tx, employeeId, entitlementType, data.EntitlementYear, ct);
                            if (existingBalance is null)
                            {
                                loggerFactory.CreateLogger("StatsTid.Backend.Api.Endpoints.SkemaEndpoints").LogWarning(
                                    "Skema save for {EmployeeId}: cleared {EntitlementType} {EntitlementYear} has no balance row and no resolvable dated profile for its seed quota; no balance row created, nothing given back",
                                    employeeId, entitlementType, data.EntitlementYear);
                                continue;
                            }
                            seedQuota = existingBalance.TotalQuota;
                            guardCap = data.GuardCap ?? existingBalance.TotalQuota;
                        }

                        // S150 R-5a-8 (N-1 (a)) — the gate judges J (JudgeSave, the advisory pre-check's own
                        // builder, on the in-lock derived days and step 1's current cells): the rows the save
                        // creates or raises, plus its give-backs (a cleared row, a lowered row's fall). It
                        // fires only when a row is created or raised (Gated > 0) and J > 0, and refuses when
                        // the would-be use before the save + J exceeds the cap + carryover. A row re-posted at
                        // the same hours, and a row the save does not post (the re-derived rows), are not
                        // judged whatever their days do; `used` still moves by the full signed change.
                        var judgement = JudgeSave(
                            postedForWrite, i => derivedPostedUse[i] ?? 0m, currentAbsenceCells,
                            clearedAbsenceCells, entitlementType);

                        if (await quotaUseDeriver.IsSettledAsync(conn, tx, employeeId, entitlementType, data.EntitlementYear, ct))
                        {
                            // The settled branch (see the step's remark): the re-derived rows of the same
                            // year join this group's one event.
                            var sameYear = rederivedGroups.FirstOrDefault(g =>
                                string.Equals(g.EntitlementType, entitlementType, StringComparison.Ordinal)
                                && g.EntitlementYear == data.EntitlementYear);
                            if (sameYear is not null)
                                appliedGroups.Add(sameYear);
                            var groupDates = postedForWrite
                                .Where(a => string.Equals(GetEntitlementType(a.AbsenceType), entitlementType, StringComparison.Ordinal))
                                .Select(a => a.Date)
                                .Concat(absenceRowsToClear.Values
                                    .Where(r => string.Equals(GetEntitlementType(r.AbsenceType), entitlementType, StringComparison.Ordinal))
                                    .Select(r => r.Date))
                                .Concat(sameYear?.Rows.Select(r => r.Row.Date) ?? Enumerable.Empty<DateOnly>())
                                .ToList();
                            var (settledRevalued, frozenUsed, pendingBefore, _) = await quotaUseDeriver.ApplySettledYearAsync(
                                conn, tx, employeeId, entitlementType, data.EntitlementYear,
                                sameYear?.ChangedReplacements ?? Array.Empty<AbsenceFeriedageReplacement>(),
                                seedQuota, data.ResetMonth, seedAbsenceTypes,
                                WorklistTriggerKinds.SkemaSave, FirstEventOn(groupDates), actor, balanceAuditCtx, ct);

                            if (judgement.Fires)
                            {
                                // The would-be use before the save, frozen `used` + the pending figure as the
                                // last write set it (C3-R2; 0 and 0 for a balance row this save created), + J
                                // against the cap with carryover (added once, as the open year's guard does).
                                // Refused with the ordinary quota error; the rollback undoes the rewrite above.
                                var wouldBeBefore = WouldBeUsed(frozenUsed, pendingBefore);
                                var settledBalance = await entitlementBalanceRepo.GetByEmployeeAndTypeAsync(
                                    conn, tx, employeeId, entitlementType, data.EntitlementYear, ct);
                                var capWithCarryover = guardCap + (settledBalance?.CarryoverIn ?? 0m);
                                if (wouldBeBefore + judgement.Judged > capWithCarryover)
                                    throw new SkemaQuotaBreachException(
                                        entitlementType,
                                        requestedDays: judgement.Judged,
                                        currentUsed: wouldBeBefore,
                                        effectiveQuota: capWithCarryover);
                            }

                            settledReports.Add((entitlementType, data.EntitlementYear, settledRevalued.EventId, groupDates.Min()));
                            continue;
                        }

                        bool success;
                        decimal newUsed;
                        if (judgement.Fires)
                        {
                            // A save that creates or raises a row, with J > 0: judged in ONE guarded
                            // statement under the lock while `used` moves by the full signed change Δ.
                            // The statement guards `used + Δ <= cap + carryover`; given the cap
                            // guardCap + (Δ − J), that reads `used + J <= guardCap + carryover` (S150
                            // R-5a-8). A missing row's seed (Σ − Δ) is judged the same way.
                            // S60 / TASK-6005 — split guard: GuardCap (carryover-EXCLUDED per-type
                            // bookable cap; the WHERE-clause re-adds carryover once) + SeedQuota
                            // (= annual entitlement, seeds total_quota on a first-INSERT only).
                            (success, newUsed) = await entitlementBalanceRepo.CheckAndAdjustAsync(
                                conn, tx, employeeId, entitlementType, data.EntitlementYear,
                                deltaDays, guardCap + (deltaDays - judgement.Judged), seedQuota,
                                seedResetMonth: data.ResetMonth, seedAbsenceTypes: seedAbsenceTypes, ct);
                        }
                        else
                        {
                            // Nothing created or raised, or J ≤ 0 (a reduction, a give-back, a re-post whose
                            // day changed, N-1 (a)): ungated, in this transaction.
                            // A reduction gives days back and is never refused, not even when an
                            // ADR-032 D4 revaluation already left `used` above the cap (the guard would
                            // refuse `used + delta <= cap` there although the save lowers `used`).
                            newUsed = await entitlementBalanceRepo.AdjustUsedAsync(
                                conn, tx, employeeId, entitlementType, data.EntitlementYear,
                                deltaDays, seedQuota,
                                seedResetMonth: data.ResetMonth, seedAbsenceTypes: seedAbsenceTypes, ct);
                            success = true;
                        }

                        if (!success)
                        {
                            // S27 TASK-2706 (c) quota-race fix: throw to roll back the entire save
                            // atomically (bundle-rollback per ADR-018 D3). Replaces pre-S27 silent
                            // `continue` that returned 200 OK with inconsistent state. `newUsed`
                            // here is the current used balance (the (conn, tx) overload routes the
                            // failure-path read through the same snapshot — see EntitlementBalanceRepository
                            // CheckAndAdjustInternalAsync). Caught at the outer try/catch below
                            // and mapped to a 422 response. S150 R-5a-23: the refusal states what the
                            // guard judged — requested J, and remaining = the per-type bookable cap with
                            // carryover (as the guard adds it once) less `used` before the save (the
                            // would-be use of an open year), never below 0.
                            var breachBalance = await entitlementBalanceRepo.GetByEmployeeAndTypeAsync(
                                conn, tx, employeeId, entitlementType, data.EntitlementYear, ct);
                            throw new SkemaQuotaBreachException(
                                entitlementType,
                                requestedDays: judgement.Judged,
                                currentUsed: newUsed,
                                effectiveQuota: guardCap + (breachBalance?.CarryoverIn ?? 0m));
                        }

                        // Read the carryover via the (conn, tx) overload so it observes the same
                        // snapshot under the outer tx (ADR-018 D3 + S26 TASK-2603(a) refinement W3).
                        var balance = await entitlementBalanceRepo.GetByEmployeeAndTypeAsync(
                            conn, tx, employeeId, entitlementType, data.EntitlementYear, ct);
                        var carryoverIn = balance?.CarryoverIn ?? 0m;
                        // Remaining for the audit event mirrors the enforced cap: the per-type
                        // GuardCap (carryover-EXCLUDED) + carryover − newUsed. For IMMEDIATE types
                        // GuardCap == annual effectiveQuota, so this is unchanged from pre-S60.
                        var newRemaining = guardCap + carryoverIn - newUsed;

                        var balanceEvent = new EntitlementBalanceAdjusted
                        {
                            EmployeeId = employeeId,
                            EntitlementType = entitlementType,
                            EntitlementYear = data.EntitlementYear,
                            DeltaDays = deltaDays,
                            NewUsed = newUsed,
                            NewRemaining = Math.Round(newRemaining, 2),
                            // A type the save only clears says so; a type it posts keeps the
                            // registration reason, a clear in the same save included.
                            Reason = savedByEntitlementType.ContainsKey(entitlementType)
                                ? "Absence registered via Skema save"
                                : "Absence cleared via Skema save",
                            ActorId = actor.ActorId,
                            ActorRole = actor.ActorRole,
                            CorrelationId = actor.CorrelationId
                        };
                        // One EntitlementBalanceAdjusted per type whose posted or cleared rows moved an
                        // OPEN year's `used` (a settled year's type took the branch above and emits none).
                        // No projection write for it: entitlement_balances is a write-back projection
                        // mutated by CheckAndAdjustAsync / AdjustUsedAsync above (not event-derived); the
                        // event captures the balance transition for audit/replay only.
                        await outbox.EnqueueAndReturnIdAsync(conn, tx, streamId, balanceEvent, ct);
                    }

                    // The re-derived rows' groups not applied above: rows the save neither posted nor
                    // cleared, whose use step 2c moved (N-1 (a): applied ungated). An open year: the rows'
                    // days and `used` move by the delta, one EntitlementBalanceRevalued (SKEMA_SAVE); a
                    // settled year: as the branch above, without a request of its own to judge.
                    foreach (var group in rederivedGroups.Where(g => !appliedGroups.Contains(g)))
                    {
                        var groupDates = group.Rows.Select(r => r.Row.Date).ToList();
                        if (await quotaUseDeriver.IsSettledAsync(conn, tx, employeeId, group.EntitlementType, group.EntitlementYear, ct))
                        {
                            var (settledRevalued, _, _, _) = await quotaUseDeriver.ApplySettledYearAsync(
                                conn, tx, employeeId, group.EntitlementType, group.EntitlementYear,
                                group.ChangedReplacements, group.SeedQuota, group.SeedResetMonth, group.SeedAbsenceTypes,
                                WorklistTriggerKinds.SkemaSave, FirstEventOn(groupDates), actor, balanceAuditCtx, ct);
                            settledReports.Add((group.EntitlementType, group.EntitlementYear, settledRevalued.EventId, groupDates.Min()));
                        }
                        else
                        {
                            await quotaUseDeriver.ApplyOpenYearAsync(
                                conn, tx, employeeId, group, WorklistTriggerKinds.SkemaSave, FirstEventOn(groupDates),
                                actor, balanceAuditCtx, ct);
                        }
                    }

                    // Each settled year this save wrote into is reported on HR's worklist (SKEMA_SAVE),
                    // with the year's stored and would-be use; the trigger points at the year's
                    // EntitlementBalanceRevalued and dates from the group's first changed day.
                    foreach (var (reportType, reportYear, revaluedEventId, from) in settledReports
                                 .OrderBy(r => (r.EntitlementType, r.EntitlementYear), WorklistRowOrder.SettledYears))
                    {
                        await worklistRepo.WriteForSkippedSettledYearsAsync(
                            conn, tx, employeeId,
                            new WorklistTrigger(WorklistTriggerKinds.SkemaSave, revaluedEventId, from, actor.ActorId ?? "unknown"),
                            new[] { (reportType, reportYear) }, ct);
                    }

                    // The answer's days: the touched days' absences as this save leaves them, read after its last
                    // write (it may have revalued rows it did not post) and still under the lock, so no other save
                    // is in them.
                    if (touchedDates.Count > 0)
                    {
                        var storedAbsences = (await absenceProjectionRepo.GetByEmployeeAndDateRangeAsync(
                            conn, tx, employeeId, touchedDates.Min, touchedDates.Max, ct)).ToLookup(r => r.Date);
                        savedDays = touchedDates
                            .Select(date => new SkemaSavedDay(date, storedAbsences[date]
                                .Select(r => new SkemaSavedAbsence(r.Date, r.AbsenceType, r.Hours, r.Feriedage))
                                .ToList()))
                            .ToList();
                    }

                    await tx.CommitAsync(ct);
                }
                catch
                {
                    await tx.RollbackAsync(ct);
                    throw;
                }
            }
            catch (SkemaQuotaBreachException ex)
            {
                // 422 body shape mirrors the pre-validation 422 above (error / absenceType /
                // remaining / requested / message) so frontend useSkema.ts retry semantics
                // are unchanged. S150 R-5a-23: both throw sites pass the figures the gate judged —
                // RequestedDays = J, CurrentUsed = the would-be use before the save, EffectiveQuota =
                // the cap with carryover — so `remaining` is what the person has left, never below 0.
                return Results.Json(new
                {
                    error = "Entitlement quota exceeded",
                    absenceType = ex.EntitlementType,
                    remaining = RefusalRemaining(ex.EffectiveQuota, ex.CurrentUsed),
                    requested = Math.Round(ex.RequestedDays, 2),
                    message = ex.Message
                }, statusCode: 422);
            }
            catch (SkemaConsumptionValidationException ex)
            {
                // One of the five in-lock re-checks refused the save before any write, and the inner
                // catch has rolled the transaction back: B1 (employment profile missing), B2 (the
                // all-types cap) or B3 (full-day-only), each re-run because a profile change can race
                // the save (ADR-032 D2/D3); the paid-absence day bound (ADR-043 D2), refused mostly
                // because another save of the same employee committed while this one waited for the
                // lock; or the child's-sick judge (QUAL-236: the illness chain, rule A on where an illness
                // starts, rule B on the call-home day's work), judged on the rows as committed under the
                // lock. The throw site already shaped the body to match its pre-tx sibling
                // byte-for-byte; surface it unchanged so the race loser gets a clean validation 422
                // (never a 500) and the frontend contract holds.
                return Results.Json(ex.Body, statusCode: 422);
            }

            // The 422/400/409 error fan stays untyped (S120 Explicit exclusions).
            return Results.Ok(new SkemaSaveResponse(Saved: savedCount, Days: savedDays));
        }).RequireAuthorization("EmployeeOrAbove")
        .Produces<SkemaSaveResponse>(StatusCodes.Status200OK); // S120 / TASK-12000

        // ── PUT /api/skema/{employeeId}/row-preferences — R4 full-replacement write ──
        // S72 / TASK-7201. The manager-modal's save: the body is the FULL replacement set of
        // visible project + absence rows. SELF-ONLY authorization (Step-5a B3, below).
        // Write-side validation against the CURRENT catalog (R4: additions validated;
        // org-hidden/inactive/ineligible rows are rejected 422 listing offenders). ONE
        // transaction: container upsert (initialized_at on first write) + DELETE-and-INSERT
        // selections with DENSE sort_order 0..n-1 in submitted order. Plain UN-EVENTED rows
        // (R4 — view preference, not domain state: NO outbox event, NO audit projection; the
        // ProjectRepository selection precedent). Month-independent: ADR-012 locks
        // registrations, not preferences (R5) — no approval-period check here, by design.
        app.MapPut("/api/skema/{employeeId}/row-preferences", async (
            string employeeId,
            RowPreferencesRequest request,
            UserRepository userRepo,
            UserAgreementCodeRepository userAgreementCodeRepo,
            ProjectRepository projectRepo,
            SkemaRowPreferenceRepository rowPreferenceRepo,
            AbsenceTypeVisibilityRepository visibilityRepo,
            EmployeeEntitlementEligibilityRepository eligibilityRepo,
            EntitlementConfigRepository entitlementConfigRepo,
            TimeProvider timeProvider,
            // S147 / TASK-14710 — the departed-subject write floor's refusal log.
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // ── S72 / Step-5a B3 (owner-adjudicated): this PUT is SELF-ONLY ──
            // Row preferences are PERSONAL VIEW STATE (which rows the employee sees on
            // their own Skema), so least privilege says ONLY the employee themself writes
            // them — a DELIBERATE deviation from the save endpoint's authorization family:
            // the covering-scope branch is removed for this WRITE only (the month GET's
            // read auth is untouched; leaders still review the full record per R12, and
            // preference filtering never applies to the approval surface anyway). No role scope,
            // however senior, writes another person's preferences.
            // Ordinal comparison; a null ActorId never equals a route id (fail-closed).
            if (!string.Equals(actor.ActorId, employeeId, StringComparison.Ordinal))
                return Results.Json(new { error = "Access denied", reason = "Row preferences are self-service only" }, statusCode: 403);

            var user = await userRepo.GetByIdAsync(employeeId, ct);
            if (user is null)
                return Results.NotFound(new { error = "Employee not found" });

            // Catalog anchor = server today (TimeProvider seam, never the wall clock
            // directly — the PAT-008 convention). Preferences are month-independent view
            // state (un-evented, no replay), so a today-anchored catalog validation is the
            // honest "current catalog" check; the month GET keeps its month-end display
            // anchor and re-intersects on every read, so a type that later leaves the
            // catalog is filtered there regardless of what was accepted here.
            //
            // S142 / TASK-14203, owner ruling OQ-6 — the anchor is nevertheless the COPENHAGEN
            // calendar day. This site is the honest exception in the sweep: nothing durable is
            // persisted from it (the argument above still holds), so it moves for CONSISTENCY, not
            // for correctness. The reason that is worth a line of code: leaving one "today" on the
            // retired UTC calendar with no stated reason is exactly how a later reader concludes the
            // rule has exceptions and writes the next one the old way. It is also not entirely
            // inert — `today` selects the employee's agreement code below, and agreement changes are
            // dated, so on the boundary day the two calendars can pick different catalogs to
            // validate against.
            var today = CopenhagenBusinessDate.Today(timeProvider);

            // S147 / TASK-14710 (QUAL-230 T5a point 3; R-24; OQ-2) — the departed-subject write
            // floor, after the self check and the subject read, on the handler's single `today`
            // (the read above). This route is self-only, so the floor reduces to "has the actor
            // left?": a leaver's still-valid token cannot change their own preferences from the day
            // after their last working day, whatever their role. The subject read above stays
            // active-only: during the grace (D+1 .. D+5) the leaver is still active and reaches this
            // floor; a deactivated self already answers 404 there, as before.
            var floorClause = DepartedSubjectWriteFloor.RefusingClause(user, actor, today);
            if (floorClause is not null)
                return DepartedSubjectWriteFloor.Refusal(
                    loggerFactory, actor, user.UserId, floorClause, "PUT /api/skema/{employeeId}/row-preferences");

            var prefAgreementCode = await userAgreementCodeRepo.GetByUserIdAtAsync(employeeId, today, ct)
                ?? user.AgreementCode;

            var submittedProjects = request.Projects ?? Array.Empty<RowPreferenceProjectItem>();
            var submittedAbsenceTypes = request.AbsenceTypes ?? Array.Empty<RowPreferenceAbsenceItem>();

            // ── Write-side validation (R4) against the CURRENT catalogs ──
            // Projects: the org's ACTIVE catalog (GetByOrgAsync filters is_active).
            // Absence types: the SAME filtered chain the month GET serves (one shared
            // implementation — ComputeAbsenceCatalogAsync), anchored at today.
            var orgProjects = await projectRepo.GetByOrgAsync(user.PrimaryOrgId, ct);
            var projectsById = orgProjects.ToDictionary(p => p.ProjectId);
            var absenceCatalog = await ComputeAbsenceCatalogAsync(
                employeeId, prefAgreementCode, user, today,
                visibilityRepo, eligibilityRepo, entitlementConfigRepo, ct);
            var catalogTypeSet = new HashSet<string>(
                absenceCatalog.Select(c => c.Type), StringComparer.Ordinal);

            var invalidProjectIds = submittedProjects
                .Select(p => p.ProjectId)
                .Where(id => !projectsById.ContainsKey(id))
                .Distinct()
                .ToArray();
            var invalidAbsenceTypes = submittedAbsenceTypes
                .Select(a => a.AbsenceType)
                .Where(t => !catalogTypeSet.Contains(t))
                .Distinct()
                .ToArray();
            // Duplicates are rejected too (defensive: a duplicate would otherwise surface as
            // a PK violation 500 from the replacement INSERT — never an acceptable failure
            // mode for a validation problem).
            var duplicateProjectIds = submittedProjects
                .GroupBy(p => p.ProjectId)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToArray();
            var duplicateAbsenceTypes = submittedAbsenceTypes
                .GroupBy(a => a.AbsenceType, StringComparer.Ordinal)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToArray();

            if (invalidProjectIds.Length > 0 || invalidAbsenceTypes.Length > 0
                || duplicateProjectIds.Length > 0 || duplicateAbsenceTypes.Length > 0)
            {
                return Results.Json(new
                {
                    error = "row_preferences_invalid",
                    invalidProjectIds,
                    invalidAbsenceTypes,
                    duplicateProjectIds,
                    duplicateAbsenceTypes,
                    message = "Mindst én række er ikke i det aktuelle katalog eller er angivet flere gange."
                }, statusCode: 422);
            }

            // Dense 0..n-1 in submitted order: stable sort by the submitted sortOrder
            // (ties broken by array position — a well-formed dense submission is preserved
            // verbatim), then re-number densely.
            var orderedProjects = submittedProjects
                .Select((p, i) => (p.ProjectId, p.SortOrder, Index: i))
                .OrderBy(p => p.SortOrder).ThenBy(p => p.Index)
                .Select((p, dense) => (p.ProjectId, SortOrder: dense))
                .ToList();
            var orderedAbsenceTypes = submittedAbsenceTypes
                .Select((a, i) => (a.AbsenceType, a.SortOrder, Index: i))
                .OrderBy(a => a.SortOrder).ThenBy(a => a.Index)
                .Select((a, dense) => (a.AbsenceType, SortOrder: dense))
                .ToList();

            // ONE tx: container upsert + DELETE-and-INSERT both selection tables. Un-evented.
            await rowPreferenceRepo.ReplaceAsync(employeeId, orderedProjects, orderedAbsenceTypes, ct);

            // The new effective rowPreferences (same shape as the month GET's field). Every
            // submitted row was validated against the catalog above, so visible == the
            // submitted set in dense order — no re-read needed.
            // S73 / TASK-7301 (R3): the response keeps the month GET's absence-type DTO shape —
            // fullDayOnly included (today-anchored, the same catalog computation) — so the FE's
            // post-save replacement state never drops the flag (the S72-B1 drift class).
            var prefFullDayOnlyByType = absenceCatalog.ToDictionary(
                c => c.Type, c => c.FullDayOnly, StringComparer.Ordinal);
            // S120 / TASK-12000 — the SHARED container record (the month GET's rowPreferences
            // shape; sibling rule — one shape, two surfaces). BYTE-IDENTICAL wire JSON.
            return Results.Ok(new SkemaRowPreferencesResponse(
                Configured: true,
                Projects: orderedProjects
                    .Select(p =>
                    {
                        var project = projectsById[p.ProjectId];
                        return new ProjectResponse(
                            ProjectId: project.ProjectId,
                            ProjectCode: project.ProjectCode,
                            ProjectName: project.ProjectName,
                            SortOrder: p.SortOrder);
                    })
                    .ToList(),
                AbsenceTypes: orderedAbsenceTypes
                    .Select(a => new SkemaRowPreferenceAbsenceRow(
                        Type: a.AbsenceType,
                        Label: AbsenceTypeLabels.LabelFor(a.AbsenceType),
                        FullDayOnly: prefFullDayOnlyByType.TryGetValue(a.AbsenceType, out var fdo) && fdo,
                        SortOrder: a.SortOrder))
                    .ToList()));
        }).RequireAuthorization("EmployeeOrAbove")
        .Produces<SkemaRowPreferencesResponse>(StatusCodes.Status200OK); // S120 / TASK-12000

        return app;
    }

    // ── S58 TASK-5802 work-time validation helpers ──

    // A stored period as the month read serves it: its text untouched, marked when it cannot be read.
    private static SkemaWorkIntervalRow ToIntervalRow(WorkInterval i) =>
        new(i.Start, i.End, Invalid: !WorkClock.TryReadInterval(i.Start, i.End, out _));

    /// <summary>
    /// A cell's hours as the projection tables keep them (NUMERIC(8,4)). PostgreSQL rounds a half away
    /// from zero; <see cref="Math.Round(decimal, int)"/>'s default would round 0.00005 to 0.
    /// </summary>
    private static decimal CellHoursAsStored(decimal hours)
        => Math.Round(hours, 4, MidpointRounding.AwayFromZero);

    // Danish "Xt Ym" formatting for validation messages (e.g. 25.5 -> "25t 30m").
    private static string FormatHoursMinutes(decimal hours)
    {
        var totalMinutes = (int)Math.Round(hours * 60m, MidpointRounding.AwayFromZero);
        var h = totalMinutes / 60;
        var m = totalMinutes % 60;
        return m == 0 ? $"{h}t" : $"{h}t {m}m";
    }

    // ── S72 / TASK-7201 — the addable absence-type CATALOG (one shared chain) ──

    /// <summary>
    /// One addable absence type: the type code + its Danish display label.
    /// S73 / TASK-7301 (R3): <paramref name="FullDayOnly"/> carries <c>IsWholeDay</c> (S150 R-5a-35): the dated
    /// <c>entitlement_configs.full_day_only</c> flag resolved at the catalog anchor, or a CARE_DAY / SENIOR_DAY code — served on
    /// every absence-type DTO surface (catalog AND visible rows) so the FE renders the
    /// "hele dage" notes and snaps entries to the served consumption basis.
    /// </summary>
    private sealed record AbsenceCatalogEntry(string Type, string Label, bool FullDayOnly);

    /// <summary>
    /// The ADDABLE absence-type catalog — the EXISTING filter chain extracted VERBATIM from
    /// the month GET's inline block (S72 / TASK-7201; SPRINT-72 R4 "reuse the existing chain,
    /// do not reimplement"): agreement (<see cref="GetAbsenceTypesForAgreement"/>, with the
    /// child's-sick codes the agreement's dated CHILD_SICK config offers at the anchor,
    /// <see cref="ChildSickCodesOfferedAsync"/>; QUAL-236) → org
    /// <c>absence_type_visibility</c> → per-employee eligibility. SELECTION-INDEPENDENT: the
    /// user's row preferences never feed this — removed rows stay re-addable. Consumed by the
    /// month GET (anchor = MONTH-END, the established S59 display anchor) and the
    /// row-preferences PUT validation (anchor = server today).
    ///
    /// <para>The pre-S72 semantics are preserved byte-for-byte (the eligibility notes below
    /// moved with the code):</para>
    /// <list type="bullet">
    ///   <item><b>S59 / TASK-5907 display filter:</b> a DISPLAY affordance only; the POST
    ///     gate per absence.Date is authoritative. The POST gate intentionally uses a
    ///     different anchor (per-row absence.Date); the two are NOT required to agree
    ///     mid-month (refinement line 19, SPRINT-59 TASK-5907).</item>
    ///   <item><b>(a) CHILD_SICK:</b> drop every child's-sick code
    ///     (<c>DefaultEntitlementConfigs.ChildSickCodes</c>, the call-home day included) when the
    ///     employee is ineligible as-of the anchor. Absent eligibility row ⇒ ineligible (opt-in
    ///     default).</item>
    ///   <item><b>(b) SENIOR_DAY:</b> DOB-derived age gate — hide when under the resolved
    ///     SENIOR_DAY MinAge as-of the anchor, OR when BirthDate is missing (fail-closed).
    ///     S59 / Step-7a BLOCKER 2: the SENIOR_DAY config is resolved AS-OF the anchor (not
    ///     the live/open row) so min_age and the age computation share the same anchor
    ///     (determinism, P4 / ADR-020).</item>
    ///   <item><b>(c) SPECIAL_HOLIDAY (S147 / TASK-14701, QUAL-235):</b> the særlige-feriedage
    ///     row (<c>SPECIAL_HOLIDAY_ALLOWANCE</c>) is served only when a <c>SPECIAL_HOLIDAY</c>
    ///     entitlement config resolves for the agreement at the anchor (dated read, OK version
    ///     resolved from the anchor). Org visibility hides it like any other type.</item>
    /// </list>
    /// </summary>
    private static async Task<List<AbsenceCatalogEntry>> ComputeAbsenceCatalogAsync(
        string employeeId,
        string agreementCode,
        User user,
        DateOnly anchor,
        AbsenceTypeVisibilityRepository visibilityRepo,
        EmployeeEntitlementEligibilityRepository eligibilityRepo,
        EntitlementConfigRepository entitlementConfigRepo,
        CancellationToken ct)
    {
        // Org-level absence type visibility.
        var visibilityEntries = await visibilityRepo.GetByOrgAsync(user.PrimaryOrgId, ct);
        var hiddenTypes = new HashSet<string>(
            visibilityEntries.Where(v => v.IsHidden).Select(v => v.AbsenceType),
            StringComparer.Ordinal);

        // (a) CHILD_SICK eligibility as-of the anchor.
        var childSickEligible = (await eligibilityRepo
            .GetEligibleAsOfAsync(employeeId, "CHILD_SICK", anchor, ct)).Eligible;

        // (b) SENIOR_DAY DOB-derived age gate, config resolved as-of the same anchor.
        var seniorConfig = await entitlementConfigRepo.GetByTypeAtAsync(
            "SENIOR_DAY", agreementCode, user.OkVersion, anchor, ct);
        var seniorMinAge = seniorConfig?.MinAge;
        var seniorVisible = seniorMinAge is null // no age gate configured ⇒ unrestricted
            || (user.BirthDate is { } dob && AgeAsOf(dob, anchor) >= seniorMinAge.Value);

        // (c) SPECIAL_HOLIDAY — S147 / TASK-14701 (QUAL-235): særlige feriedage are served only
        //     where the employee's agreement configures them. Same dated repository read as gate
        //     (b) (GetByTypeAtAsync at the catalogue anchor), with the OK version IN FORCE at the
        //     anchor (OkVersionResolver.ResolveVersion(anchor)) — the S73 H2 convention the served
        //     fullDayOnly flag below and the save path's consumption reads use. No dated row ⇒ not
        //     served (fail-closed). The resolved row also seeds the served fullDayOnly flag below:
        //     one read, so the gate and the flag can never come from two different rows.
        //     S147 / TASK-14708 (review follow-up A-1): this gate is a DISPLAY affordance, like
        //     gate (b)'s dated read; it does not decide whether a save is counted against a quota.
        //     The save's quota check keys on the live open config row (GetCurrentOpenAsync in the
        //     save path). With no live row the save records HasNoLiveConfig
        //     (QuotaPreCheckPlan.WithoutLiveConfig): the absence is still saved, no quota is
        //     checked and no balance moves.
        var specialHolidayConfig = await entitlementConfigRepo.GetByTypeAtAsync(
            "SPECIAL_HOLIDAY", agreementCode, OkVersionResolver.ResolveVersion(anchor), anchor, ct);
        var specialHolidayConfigured = specialHolidayConfig is not null;

        // Agreement → visibility → eligibility, in the established order. The child's-sick codes
        // are the ones the dated CHILD_SICK config offers at the anchor, under the anchor's OK
        // version (as gate (c) reads SPECIAL_HOLIDAY): an April 2026 month (OK26) offers the
        // call-home day and day 1 to 3, a March 2026 month (OK24) day 1 and 2 (QUAL-236).
        var childSickCodesOffered = await ChildSickCodesOfferedAsync(entitlementConfigRepo, agreementCode, anchor, ct);
        var agreementAbsenceTypes = GetAbsenceTypesForAgreement(childSickCodesOffered);
        var filteredTypes = agreementAbsenceTypes
            .Where(t => !hiddenTypes.Contains(t))
            .Where(t => childSickEligible
                || !StatsTid.SharedKernel.Config.DefaultEntitlementConfigs.ChildSickCodes.Contains(t))
            .Where(t => seniorVisible || !string.Equals(t, AbsenceTypes.SeniorDay, StringComparison.Ordinal))
            .Where(t => specialHolidayConfigured
                || !string.Equals(GetEntitlementType(t), "SPECIAL_HOLIDAY", StringComparison.Ordinal))
            .ToList();

        // ── S73 / TASK-7301 (R3) — the served fullDayOnly flag, per entitlement type ──
        // Resolved DATED at the SAME anchor as the rest of this catalog chain (month-end on
        // the GET, today on the row-preferences PUT) — a DISPLAY affordance like the S59
        // eligibility filter above; the POST save guard reads the flag per absence ROW date
        // and stays authoritative (the established display/gate anchor split). One dated read
        // per distinct entitlement type. The served value is IsWholeDay's (S150 R-5a-35): the
        // dated flag, or a whole-day code by D-A, so care and senior days are served whole-day
        // on every date, as the save's guard judges them.
        //
        // S73 / TASK-7301 (H2) — the OK version is resolved FROM the anchor date
        // (OkVersionResolver.ResolveVersion(anchor)), matching the convention the month GET's
        // OTHER served dated fields use: dailyNorm + the consumptionBasis array resolve OK per
        // day via OkVersionResolver inside DailyNormCalculator, NOT user.OkVersion. SENIOR_DAY
        // flows through this same loop (it is NOT pre-seeded from the scope-guarded min_age
        // read above, whose user.OkVersion anchor is pre-existing S59 behavior and out of this
        // fix's scope) so every served fullDayOnly value shares this one OK-version convention.
        var fullDayOnlyByEntitlementType = new Dictionary<string, bool>(StringComparer.Ordinal);

        // S147 / TASK-14701 — SPECIAL_HOLIDAY IS pre-seeded (unlike SENIOR_DAY): gate (c) above
        // made exactly the read this loop would make (same type, agreement, anchor-resolved OK
        // version and anchor), so its row's flag is reused rather than read a second time.
        if (specialHolidayConfig is not null)
            fullDayOnlyByEntitlementType["SPECIAL_HOLIDAY"] = specialHolidayConfig.FullDayOnly;

        var catalog = new List<AbsenceCatalogEntry>(filteredTypes.Count);
        foreach (var t in filteredTypes)
        {
            var fullDayOnly = false;
            if (GetEntitlementType(t) is { } entitlementType)
            {
                if (!fullDayOnlyByEntitlementType.TryGetValue(entitlementType, out fullDayOnly))
                {
                    var datedConfig = await entitlementConfigRepo.GetByTypeAtAsync(
                        entitlementType, agreementCode,
                        OkVersionResolver.ResolveVersion(anchor), anchor, ct);
                    fullDayOnly = datedConfig?.FullDayOnly ?? false;
                    fullDayOnlyByEntitlementType[entitlementType] = fullDayOnly;
                }
            }

            // The dated flag, or a whole-day code by D-A (IsWholeDay; S150 R-5a-35), as the save's guard
            // judges the row on the same date.
            catalog.Add(new AbsenceCatalogEntry(
                t, AbsenceTypeLabels.LabelFor(t), IsWholeDay(t, fullDayOnly)));
        }

        return catalog;
    }

    // ── Request DTOs ──

    // S72 / TASK-7201 — PUT /api/skema/{employeeId}/row-preferences body: the FULL
    // replacement set. A null array is treated as the EMPTY set (full replacement
    // semantics); submitting both empty is the legal "configured, zero visible rows" state.
    private sealed class RowPreferencesRequest
    {
        public RowPreferenceProjectItem[]? Projects { get; init; }
        public RowPreferenceAbsenceItem[]? AbsenceTypes { get; init; }
    }

    private sealed class RowPreferenceProjectItem
    {
        public required Guid ProjectId { get; init; }
        public int SortOrder { get; init; }
    }

    private sealed class RowPreferenceAbsenceItem
    {
        public required string AbsenceType { get; init; }
        public int SortOrder { get; init; }
    }

    private sealed class SaveSkemaRequest
    {
        public required int Year { get; init; }
        public required int Month { get; init; }
        public SkemaEntry[]? Entries { get; init; }
        public SkemaAbsence[]? Absences { get; init; }

        // TASK-5603 — optional self-recorded work-time block ("Arbejdstid").
        // Routed through a DEDICATED handler branch (NOT the project-entry /
        // absence classifier). Each day emits a latest-wins WorkTimeRegistered
        // event; re-saving a day supersedes the prior row via the projection's
        // outbox_id guard.
        public SkemaWorkTimeDay[]? WorkTime { get; init; }

        // The cells this save EMPTIES (owner Q2; addendum A1 D-1), one typed array per cell family,
        // keyed as the save replaces cells: (date, project code), (date, absence type), the day. A
        // cleared cell's current Skema row is kept and marked retired by the clear's own event, and
        // nothing is inserted; a cell with no current row is a no-op. Hours are never posted as 0 to
        // remove a cell: 0 or less stays a 400, and a removal is this member.
        public SkemaCleared? Cleared { get; init; }
    }

    private sealed class SkemaCleared
    {
        public SkemaClearedEntry[]? Entries { get; init; }
        public SkemaClearedAbsence[]? Absences { get; init; }
        public SkemaClearedWorkTimeDay[]? WorkTime { get; init; }
    }

    private sealed class SkemaClearedEntry
    {
        public required DateOnly Date { get; init; }
        public required string ProjectCode { get; init; }
    }

    private sealed class SkemaClearedAbsence
    {
        public required DateOnly Date { get; init; }
        public required string AbsenceType { get; init; }
    }

    private sealed class SkemaClearedWorkTimeDay
    {
        public required DateOnly Date { get; init; }
    }

    private sealed class SkemaEntry
    {
        public required DateOnly Date { get; init; }
        public required string ProjectCode { get; init; }
        public required decimal Hours { get; init; }
    }

    // TASK-5603 — one day's self-recorded work time: a list of wall-clock
    // intervals, the day's only work-time record (ADR-043 D10, D-2.4). A body
    // member beyond these two is ignored by the binder, not refused. Mirrors the
    // WorkTimeRegistered event shape (EmployeeId is taken from the route, not
    // the body, so it cannot be spoofed).
    private sealed class SkemaWorkTimeDay
    {
        public required DateOnly Date { get; init; }
        public SkemaWorkInterval[]? Intervals { get; init; }
    }

    private sealed class SkemaWorkInterval
    {
        public required string Start { get; init; }
        public required string End { get; init; }
    }

    private sealed class SkemaAbsence
    {
        public required DateOnly Date { get; init; }
        public required string AbsenceType { get; init; }
        public required decimal Hours { get; init; }
    }

    /// <summary>
    /// S145 / TASK-14507 (Step-5a cycle 2) — one entitlement type's quota pre-check as phase 1 of the
    /// save handler planned it: everything the per-type decision needs that does not depend on the
    /// balance, or the outcome phase 1 recorded instead of returning (phase 3 replays it in order).
    /// <see cref="HasNoLiveConfig"/> is the old loop's <c>continue</c> (no pre-check, no
    /// entitlementData); <see cref="Refusal"/> is the profile-missing 422, answered at this type's
    /// turn. Exactly one of the two, or neither for a fully planned type.
    /// </summary>
    private sealed class QuotaPreCheckPlan
    {
        public required string EntitlementType { get; init; }
        public decimal RequestedDays { get; init; }
        public DateOnly FirstAbsenceDate { get; init; }
        public int EntitlementYear { get; init; }
        public DateOnly EntitlementYearStart { get; init; }
        public EntitlementConfig? Config { get; init; }
        public decimal PartTimeFraction { get; init; }
        public decimal EffectiveQuota { get; init; }
        public bool IsMonthlyAccrual { get; init; }
        /// <summary>The carryover-EXCLUDED accruable cap of a MONTHLY_ACCRUAL type (0 otherwise);
        /// phase 3 adds the snapshot's carryover to form the rule-engine BookableLimit.</summary>
        public decimal AccruableCap { get; init; }
        public decimal GuardCap { get; init; }
        /// <summary>A type the save only clears, pro-rated, whose dated profile could not be resolved:
        /// it has no seed quota of its own (addendum A1 D-6, N-1).</summary>
        public bool SeedQuotaUnresolved { get; init; }
        public bool HasNoLiveConfig { get; init; }
        public IResult? Refusal { get; init; }

        public static QuotaPreCheckPlan WithoutLiveConfig(string entitlementType) =>
            new() { EntitlementType = entitlementType, HasNoLiveConfig = true };

        public static QuotaPreCheckPlan Refused(string entitlementType, int entitlementYear, IResult refusal) =>
            new() { EntitlementType = entitlementType, EntitlementYear = entitlementYear, Refusal = refusal };
    }

    private sealed class EntitlementValidationResult
    {
        public bool Allowed { get; init; }
        public string Status { get; init; } = "";
        public decimal EffectiveQuota { get; init; }
        public decimal RemainingAfter { get; init; }
        public string? Message { get; init; }
    }
}
