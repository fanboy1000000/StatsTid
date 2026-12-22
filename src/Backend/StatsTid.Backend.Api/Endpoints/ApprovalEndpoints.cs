using System.Data;
using Microsoft.AspNetCore.Mvc;
using Npgsql;
using StatsTid.Auth;
using StatsTid.Backend.Api.Contracts;
using StatsTid.Backend.Api.Endpoints.Helpers;
using StatsTid.Backend.Api.Services;
using StatsTid.Infrastructure;
using StatsTid.SharedKernel.Calendar;
using StatsTid.Infrastructure.Outbox;
using StatsTid.Infrastructure.Security;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Config;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Exceptions;
using StatsTid.SharedKernel.Interfaces;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Security;

namespace StatsTid.Backend.Api.Endpoints;

public static class ApprovalEndpoints
{
    // RES-003 / SEC-009 — the log category the manager-decision endpoints stamp their segregation-of-
    // duties self-denial WARNING under, so the denied-attempt signal is greppable in one place.
    private const string SelfGuardLogCategory = "StatsTid.Backend.Api.Endpoints.ApprovalEndpoints.SelfGuard";

    // ── S147 / TASK-14713 (QUAL-230 T5b; refinement R-15) — THE EMPLOYED-MONTH BOUND ──────────────────
    //
    // WHY, in plain terms. From the sixth day after a leaver's last working day the leaver job switches
    // them off, and from then on only HR may finish their final month (owner ruling OQ-2). Letting HR
    // address a switched-off employee at all is a deliberate widening (the R9c allowlist), so it is
    // bounded: HR may act only on a month in which that person was actually employed. A month wholly
    // after (or before) the employment is refused with ADR-040 D3's date-free answer.
    //
    // ORDER (R-15): the bound runs AFTER the access gate. An actor the gate refuses therefore gets the
    // same 403 for every month, employed or not — the bound is never reachable as a probe that would
    // let someone without access learn which months a person was employed in.
    //
    // SCOPE: switched-off (is_active = FALSE) subjects only. An active subject — including a leaver in
    // the manager's 5-day grace — is unaffected, exactly as before.
    //
    // One construction site for the five surfaces that apply it: approve, reject and the leader arm of
    // reopen (below) and the Skema month view (SkemaEndpoints). The Payroll host's /calculate-and-export
    // carries its own copy of the same body (it cannot reference this assembly).

    /// <summary>The log category the employed-month bound's refusal WARNING is written under.</summary>
    private const string EmployedMonthBoundLogCategory =
        "StatsTid.Backend.Api.Endpoints.ApprovalEndpoints.EmployedMonthBound";

    /// <summary>The clause name the bound's refusal log line carries (one per clause, the S147 house rule).</summary>
    internal const string EmployedMonthBoundClause = "employed-month-bound";

    /// <summary>
    /// S147 / TASK-14713 (R-15) — the employed-month bound for a subject the caller has ALREADY read
    /// (the Skema month view). Returns <c>null</c> when the request may proceed: the subject is active,
    /// or the month <c>[periodStart, periodEnd]</c> holds at least one employed day
    /// (<see cref="IEmploymentWindowResolver.GetWindowsAsync"/>: end date inclusive, a NULL side
    /// unbounded — ADR-040 D1/D2). Otherwise returns the date-free 422 and logs the clause. Callers run
    /// it only after their access gate admitted the actor.
    /// </summary>
    internal static async Task<IResult?> EmployedMonthBoundAsync(
        User subject,
        IEmploymentWindowResolver windowResolver,
        ILoggerFactory loggerFactory,
        ActorContext actor,
        DateOnly periodStart,
        DateOnly periodEnd,
        string surface,
        CancellationToken ct)
    {
        if (subject.IsActive)
            return null;

        var windows = await windowResolver.GetWindowsAsync(subject.UserId, periodStart, periodEnd, ct);
        if (windows.Count > 0)
            return null;

        // The server log names the clause and the requested month; the response names neither a date
        // nor the employee (ADR-040 D3/D7).
        loggerFactory.CreateLogger(EmployedMonthBoundLogCategory).LogWarning(
            "Refused ({Clause}): actor {ActorId} asked for {PeriodStart:yyyy-MM} of deactivated employee {EmployeeId}, " +
            "which holds no employed day ({Surface})",
            EmployedMonthBoundClause, actor.ActorId, periodStart, subject.UserId, surface);
        return MonthOutsideEmploymentPeriod();
    }

    /// <summary>
    /// S147 / TASK-14713 (R-15) — the same bound for the three decision endpoints, which hold only the
    /// period row: reads the subject terminated-inclusive (an R9c read — a switched-off subject must be
    /// RESOLVED here, not hidden) and applies <see cref="EmployedMonthBoundAsync(User, IEmploymentWindowResolver, ILoggerFactory, ActorContext, DateOnly, DateOnly, string, CancellationToken)"/>.
    /// A missing users row is left to the handler's own downstream reads, unchanged.
    /// </summary>
    private static async Task<IResult?> EmployedMonthBoundAsync(
        UserRepository userRepo,
        IEmploymentWindowResolver windowResolver,
        ILoggerFactory loggerFactory,
        ActorContext actor,
        ApprovalPeriod period,
        string surface,
        CancellationToken ct)
    {
        var subject = await userRepo.GetByIdIncludingTerminatedAsync(period.EmployeeId, ct);
        if (subject is null)
            return null;
        return await EmployedMonthBoundAsync(
            subject, windowResolver, loggerFactory, actor, period.PeriodStart, period.PeriodEnd, surface, ct);
    }

    /// <summary>
    /// S147 / TASK-14713 — THE single construction site for the bound's refusal in this host: ADR-040
    /// D3's date-free answer, at month granularity. Same key, kind and wording family as the send
    /// command's vacuous-month 422 (<c>month_outside_employment_period</c>), with a message that does
    /// not presume the action. Uniform for a month wholly before the start and wholly after the end, and
    /// it carries no date, no employee id and no window field — do not add one (the binary-search
    /// oracle D3 closes).
    /// </summary>
    internal static IResult MonthOutsideEmploymentPeriod()
        => Results.Json(new
        {
            error = "month_outside_employment_period",
            kind = "employment-window",
            message = "Måneden ligger uden for ansættelsesperioden.",
        }, statusCode: 422);

    // S127 / TASK-12705 — the allocation-reconciliation tolerance and the per-day predicate that
    // used to live here as a private const plus three hand-copied inline expressions now live in
    // StatsTid.Backend.Api.AllocationBalance. The three call sites below (the send command's gate,
    // the team-overview hasWarning chip, the allocation-breakdown imbalance flag) all evaluate the
    // rule through AllocationBalance.Evaluate; each still builds its OWN set of days to compare,
    // because the shapes they hold differ and hoisting that loop would cost the read surfaces a
    // roster-wide scan per employee. See AllocationBalance's summary for the full argument.

    /// <summary>
    /// S87-8701 — reads the subset of <c>approval_periods</c> columns the team-overview row needs
    /// (status / version / submitted_at / approved_at [the neutral decisionAt — rejects write it too] /
    /// rejection_reason / agreement_code). A local minimal reader so the endpoint can batch the
    /// whole roster's month in one query.
    /// </summary>
    private static ApprovalPeriod ReadTeamOverviewPeriod(Npgsql.NpgsqlDataReader reader) => new()
    {
        PeriodId = reader.GetGuid(reader.GetOrdinal("period_id")),
        EmployeeId = reader.GetString(reader.GetOrdinal("employee_id")),
        OrgId = reader.GetString(reader.GetOrdinal("org_id")),
        PeriodStart = DateOnly.FromDateTime(reader.GetDateTime(reader.GetOrdinal("period_start"))),
        PeriodEnd = DateOnly.FromDateTime(reader.GetDateTime(reader.GetOrdinal("period_end"))),
        PeriodType = reader.GetString(reader.GetOrdinal("period_type")),
        Status = reader.GetString(reader.GetOrdinal("status")),
        SubmittedAt = reader.IsDBNull(reader.GetOrdinal("submitted_at")) ? null : reader.GetDateTime(reader.GetOrdinal("submitted_at")),
        ApprovedAt = reader.IsDBNull(reader.GetOrdinal("approved_at")) ? null : reader.GetDateTime(reader.GetOrdinal("approved_at")),
        RejectionReason = reader.IsDBNull(reader.GetOrdinal("rejection_reason")) ? null : reader.GetString(reader.GetOrdinal("rejection_reason")),
        AgreementCode = reader.GetString(reader.GetOrdinal("agreement_code")),
        OkVersion = reader.GetString(reader.GetOrdinal("ok_version")),
        Version = reader.GetInt64(reader.GetOrdinal("version")),
    };

    /// <summary>
    /// A read-only transaction whose reads all see the database as it was at the first of them, so a month's
    /// status, version and hours belong together (QUAL-309). <c>READ COMMITTED</c> would take a new snapshot for
    /// every statement. <c>SET TRANSACTION</c> itself takes none.
    /// </summary>
    private static async Task<NpgsqlTransaction> BeginReadSnapshotAsync(NpgsqlConnection conn, CancellationToken ct)
    {
        var snapshot = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        await using var readOnly = new NpgsqlCommand("SET TRANSACTION READ ONLY", conn, snapshot);
        await readOnly.ExecuteNonQueryAsync(ct);
        return snapshot;
    }

    /// <summary>
    /// The refusal of a month whose stored work time holds a period that cannot be read (<see cref="WorkClock"/>;
    /// QUAL-276), naming each such day, or null when every period is readable. Shared by the send and the approval;
    /// <paramref name="message"/> says what the caller must do about it.
    /// </summary>
    private static IResult? UnreadableWorkTimeRefusal(
        IReadOnlyList<WorkTimeProjectionRow> workTimeRows, ILoggerFactory loggerFactory, Func<string, string> message)
    {
        var days = workTimeRows
            .Where(row => WorkClock.LogUnreadable(loggerFactory, row.EmployeeId, row.Date, row.Intervals))
            .Select(row => row.Date)
            .ToList();
        return days.Count == 0
            ? null
            : Results.UnprocessableEntity(new
            {
                error = "work_time_interval_unreadable",
                days = days.Select(d => d.ToString("yyyy-MM-dd")).ToList(),
                message = message(string.Join(", ", days.Select(d => d.ToString("dd-MM-yyyy")))),
            });
    }

    /// <summary>
    /// The 412 of an approve, reject or reopen sent for an old version of the month (ADR-019 D2; QUAL-309),
    /// or null when the caller saw the month as it was. Every other refusal comes first. The transition has
    /// run and holds the row's lock, so this judges the locked row; the caller returns without a commit,
    /// which rolls the transition back.
    /// </summary>
    private static IResult? StaleVersionRefusal(long expectedVersion, ApprovalStatusTransition transition)
        => expectedVersion == transition.PreviousVersion
            ? null
            : Results.Json(new
            {
                error = "Concurrency precondition failed",
                expectedVersion,
                actualVersion = transition.PreviousVersion,
                currentState = transition.PreviousStatus,
            }, statusCode: 412);

    /// <summary>
    /// Derives the persisted <c>approval_method</c> for an approve/reject from the resolved designated
    /// approver AND the S105 / ADR-038 D4 unit-leader classification. Precedence (mirrors the D4
    /// CanApprove order): the EDGE first — when the actor IS the resolved designated approver, the
    /// resolver's method (<c>ACTING_MANAGER</c> / <c>DESIGNATED_MANAGER</c>, incl. the edge-manager's
    /// vikar). Otherwise the SECONDARY unit-leader paths — a direct unit-leader of the employee's own
    /// unit → <c>UNIT_LEADER</c>; an active vikar of such a leader → <c>UNIT_LEADER_VIKAR</c>. Else
    /// <c>ORG_SCOPE_FALLBACK</c> (the HR/Admin org-scope fallback, or no designated approver). Run UNDER
    /// the held advisories at the in-tx authoritative re-derivation (S78 BLOCKER 2), so the unit-leader
    /// resolution observes the frozen committed state (a concurrent <c>UnitLeaderRemoved</c>/member-move
    /// is blocked from committing by the held <c>unit-org-</c> advisory).
    ///
    /// <para>
    /// S147 / TASK-14725 fix-up 3 (fix-up 2's Step 5a, Fable WARNING-1) — the gate's verdict FIRST:
    /// <paramref name="holdsManagerPath"/> is the handler's ONE in-lock evaluation of the authority
    /// predicate (<see cref="DesignatedApproverAuthorizer.IsEffectiveApproverOrUnitLeaderAsync(string, string, DateOnly?, CancellationToken)"/>)
    /// for this actor, subject and date — the same value that decided a manager's admission. When it is
    /// <c>false</c> the method is <c>ORG_SCOPE_FALLBACK</c>; only when it is <c>true</c> do steps (1) and
    /// (2) name WHICH manager path.
    /// </para>
    /// </summary>
    private static async Task<string> DeriveApprovalMethodAsync(
        DesignatedApproverAuthorizer designatedAuthorizer,
        string? actorId, string employeeId, bool holdsManagerPath,
        string? designatedManagerId, string? resolvedMethod,
        DateOnly asOf, CancellationToken ct)
    {
        // (0) S147 / TASK-14725 fix-up 3 — a manager or unit-leader label ONLY when the authority
        //     predicate says the actor holds a manager path over this subject at this date.
        //     WHY. Steps (1) and (2) alone never asked about the SUBJECT: step (1) is `actor == the
        //     resolved approver`, and the resolver walks reporting lines whatever the subject's state.
        //     So an actor admitted as HR (the org-scope arm, floored at LocalHR) who also held a manager
        //     position was recorded as the manager although the predicate refused that path: from D+6
        //     (the manager grace, by date), for a subject switched off by hand with no end date (the
        //     predicate's active-user / active-Organisation re-check), and for any other clause the
        //     predicate holds. Fix-up 2 copied ONE of those clauses (the date) into this method;
        //     asking the predicate's own verdict covers every clause, now and when one is added.
        //     WHICH VALUE. The handler's in-lock evaluation (the same call that refuses a manager the
        //     org-scope arm did not admit), so the label and the admission cannot disagree: they are
        //     one answer from one evaluation under the held advisories, not two separate reads.
        //     WHAT IS UNCHANGED. When the predicate admits, the labels are exactly as before — the
        //     resolver's DESIGNATED_MANAGER / ACTING_MANAGER on the edge, UNIT_LEADER /
        //     UNIT_LEADER_VIKAR on the unit-leader path. designated_approver_id (WHO the reporting line
        //     names) is unchanged; only the method (HOW the actor was entitled) follows the verdict.
        if (!holdsManagerPath || string.IsNullOrEmpty(actorId))
            return "ORG_SCOPE_FALLBACK";

        // (1) The EDGE path — the actor is the single resolved effective approver.
        if (designatedManagerId is not null && actorId == designatedManagerId)
            return resolvedMethod!; // "ACTING_MANAGER" or "DESIGNATED_MANAGER"

        // (2) The SECONDARY unit-leader paths (D4 path-2/3) — classify for an honest audit (NOT the
        //     misleading ORG_SCOPE_FALLBACK, which is HR/Admin scope, not unit-leader authority).
        var unitKind = await designatedAuthorizer.ResolveUnitLeaderApprovalKindAsync(
            actorId, employeeId, asOf: asOf, ct: ct);
        if (unitKind == UnitLeaderApprovalKind.Direct)
            return "UNIT_LEADER";
        if (unitKind == UnitLeaderApprovalKind.Vikar)
            return "UNIT_LEADER_VIKAR";

        // (3) No path named (the predicate admitted, but neither the re-resolved edge nor the unit-leader
        //     resolution names this actor — only possible if state outside the held advisories (a role expiry or revocation) moved between the reads;
        //     the conservative answer is the fallback, never a manager label the reads do not support).
        return "ORG_SCOPE_FALLBACK";
    }

    public static WebApplication MapApprovalEndpoints(this WebApplication app)
    {
        // ── Send Period (S127 / TASK-12703) ──
        //
        // POST /api/approval/send — the MONTH-KEYED send act, and the FIRST of the two adapters over
        // the one shared command (<see cref="ExecuteSendAsync"/>).
        //
        // RETIRED HERE: POST /api/approval/submit. It took a caller-supplied {periodStart, periodEnd}
        // and wrote SUBMITTED — manager-visible — with NEITHER the workday-coverage check NOR the
        // allocation-reconciliation gate. Two defects fell out of that shape:
        //   • defect 1 — an employee could make a month manager-visible without allocating an hour;
        //   • defect 3 — period identity is the exact tuple (employee_id, period_start, period_end)
        //     (init.sql:892), but the manager's team-overview resolves a period by OVERLAP
        //     (ApprovalPeriodRepository.cs:493-494) while Skema resolves the EXACT month
        //     (SkemaEndpoints.cs:502). A caller-supplied range therefore let a single balanced
        //     weekday stand in for a whole month in the manager's view.
        // The server deriving [monthStart, monthEnd] from (year, month) is what closes defect 3 on
        // the create path; the by-id adapter's whole-month guard closes it on the transition path.
        //
        // Also retired with it: caller-supplied org_id / agreement_code / ok_version / period_type
        // (the old request carried all four). They are SERVER-RESOLVED now — see §3.3 in
        // ExecuteSendAsync — which is a P4 (version-correctness) fix, not a convenience.
        //
        // PeriodSubmitted is RETAINED for replay but is NO LONGER EMITTED by any route: one user
        // action, one event (ADR-012:60) — the send emits PeriodEmployeeApproved only.
        app.MapPost("/api/approval/send", async (
            SendPeriodRequest request,
            ApprovalPeriodRepository approvalRepo,
            UserRepository userRepo,
            UserAgreementCodeRepository userAgreementCodeRepo,
            OrgScopeValidator scopeValidator,
            DbConnectionFactory connectionFactory,
            TimeEntryProjectionRepository timeEntryRepo,
            AbsenceProjectionRepository absenceRepo,
            WorkTimeProjectionRepository workTimeRepo,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<PeriodEmployeeApproved> auditMapper,
            AuditProjectionRepository auditRepo,
            // S147 / TASK-14710 — the send command's departed-subject write floor: its date seam
            // (read once inside the command, PAT-028) and its refusal log.
            TimeProvider timeProvider,
            ILoggerFactory loggerFactory,
            // The coverage step's customary days (ExecuteSendAsync, (5d)): the dated profile, the
            // organisation's custom of the day (ADR-043 D9) and a part day's configuration.
            IEmploymentProfileResolver profileResolver,
            CustomOfTheDay customOfTheDay,
            DailyNormCalculator dailyNormCalculator,
            HttpContext context,
            CancellationToken ct) =>
        {
            // Same (year, month) admission the month-keyed READ surfaces use (:657-659, :1150-1152).
            if (request.Year < 2020 || request.Year > 2100)
                return Results.BadRequest(new { error = "Invalid year. Must be between 2020 and 2100." });
            if (request.Month < 1 || request.Month > 12)
                return Results.BadRequest(new { error = "Invalid month. Must be between 1 and 12." });

            // (1) THE ADAPTER'S period resolution. The range is derived HERE, from (year, month) —
            //     never accepted from the caller. By construction it is a whole calendar month, which
            //     is why this adapter carries no whole-month guard: it cannot produce a partial range.
            var monthStart = new DateOnly(request.Year, request.Month, 1);
            var monthEnd = new DateOnly(request.Year, request.Month,
                DateTime.DaysInMonth(request.Year, request.Month));

            return await ExecuteSendAsync(
                context.GetActorContext(), context.Response, request.EmployeeId, monthStart, monthEnd,
                new SendCommandServices(
                    approvalRepo, userRepo, userAgreementCodeRepo, scopeValidator, connectionFactory,
                    timeEntryRepo, absenceRepo, workTimeRepo, outbox, auditMapper, auditRepo,
                    timeProvider, loggerFactory, profileResolver, customOfTheDay, dailyNormCalculator),
                ct);
        }).RequireAuthorization("EmployeeOrAbove")
        .Produces<PeriodActionResponse>(StatusCodes.Status200OK); // S116 / TASK-11600

        // ── Approve Period ──

        app.MapPost("/api/approval/{periodId}/approve", async (
            Guid periodId,
            ApprovalPeriodRepository approvalRepo,
            ReportingLineRepository reportingLineRepo,
            DesignatedApproverAuthorizer designatedAuthorizer,
            OrgScopeValidator scopeValidator,
            OrganizationRepository orgRepo,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<PeriodApproved> auditMapper,
            AuditProjectionRepository auditRepo,
            UserRepository userRepo,
            WorkTimeProjectionRepository workTimeRepo,
            // S147 / TASK-14713 (R-15) — the employed-month bound's window read.
            IEmploymentWindowResolver windowResolver,
            ILoggerFactory loggerFactory,
            // S140 / TASK-14001 — the server-"today" seam (TimeProvider.System in production).
            TimeProvider timeProvider,
            HttpContext context,
            CancellationToken ct) =>
        // S78 R1 — wrap the whole body in the bounded drift-retry loop: if the in-tx tree lock (since
        // S147 / TASK-14713 the terminated-inclusive AcquireTreeLockForEmployeeIncludingTerminatedAsync;
        // taken as the first lock-bearing statement) detects a concurrent cross-styrelse transfer
        // drifted the employee's tree-root advisory key, the attempt rolls back (no side effects — the
        // drift check precedes the conditional UPDATE and every mutation) and re-runs on a fresh tx.
        await TreeRootDriftRetry.RunAsync(async () =>
        {
            // The version of the month the caller saw (ADR-019 D2; QUAL-309): judged first when it is
            // missing, and last of all when it is old (StaleVersionRefusal).
            if (!EtagHeaderHelper.TryParseIfMatch(context.Request, out var expectedVersion, out var headerError))
                return Results.Json(new { error = headerError }, statusCode: 428);

            var actor = context.GetActorContext();
            var logger = loggerFactory.CreateLogger(SelfGuardLogCategory);

            // S140 / TASK-14001 (PAT-028: one operation, one date) — THE single business-date read
            // for this approve. Everything that asks "who may act NOW" and everything that resolves
            // the designated approver for the persisted audit metadata uses THIS value, so the
            // pre-tx admission gate, the in-lock re-evaluation and the recorded approver can never
            // describe two different days (the handler previously read the clock twice, plus a third
            // time inside the resolver's own fallback).
            //
            // S142 / TASK-14203 — that day is the COPENHAGEN calendar day, off the injected
            // TimeProvider seam. Every user is Danish: a manager approving at 00:30 local time is
            // acting on today's Danish date, but 00:30 CEST is 22:30Z the PREVIOUS day, so the old
            // UTC derivation resolved their authority — and stamped the recorded designated approver
            // — against yesterday for the ~2 hours after Danish midnight.
            var today = CopenhagenBusinessDate.Today(timeProvider);

            var period = await approvalRepo.GetByIdAsync(periodId, ct);
            if (period is null)
                return Results.NotFound(new { error = "Period not found" });

            // ── RES-003 / SEC-009 — SEGREGATION OF DUTIES (self-decision guard) ──────────────────────
            // Nobody manager-approves their OWN period. This EARLY guard — right after the row is loaded,
            // BEFORE the status-eligibility check below — closes the org-scope / HR-Admin fallback
            // self-approval SEC-009 reported (the leg that does NOT route through the authorizer's
            // predicate choke point). Placed before the status check so a self-request on an INELIGIBLE
            // status still self-denies (403) rather than leaking a 409 state-conflict. OQ-2: a structured
            // WARNING log for detection — NOT an audit_log row (a denied action is not a domain event).
            if (ApprovalSelfGuard.IsSelf(actor, period))
            {
                logger.LogWarning(
                    "SEC-009 self-decision denied: actor {ActorId} on own period {PeriodId} (approve)",
                    actor.ActorId, periodId);
                return Results.Json(
                    new { error = "Access denied", reason = "self-approval is not permitted (segregation of duties)" },
                    statusCode: 403);
            }

            // ── S147 / TASK-14704 (SEC-053, OQ-1 = (a)) — FOUR-EYES: the sender cannot approve ─────────
            // Whoever sent this month (EmployeeApprovedBy, else the legacy SubmittedBy) may not also
            // sign it as approved. Same placement as SEC-009's guard and for the same reason: after the
            // load, BEFORE the status check, so a sender asking about an APPROVED month gets 403, not a
            // state-revealing 409. SEC-009 runs first, so its matrix (and its reason text) is unchanged
            // when the employee is also the sender. A structured WARNING; no audit_log row (a denied
            // action is not a domain event — OQ-2 of S130). The in-transaction predicate below closes
            // the reopen-and-re-send race this early check cannot see.
            if (ApprovalSenderGuard.IsSender(actor, period))
            {
                logger.LogWarning(
                    "SEC-053 sender-decision denied: actor {ActorId} sent period {PeriodId} (approve)",
                    actor.ActorId, periodId);
                return Results.Json(
                    new { error = "Access denied", reason = ApprovalSenderGuard.DenialReason },
                    statusCode: 403);
            }

            // Both SUBMITTED (legacy) and EMPLOYEE_APPROVED (new flow) can be manager-approved
            if (period.Status is not ("SUBMITTED" or "EMPLOYEE_APPROVED"))
                return Results.Conflict(new { error = $"Cannot approve period with status {period.Status}. Only SUBMITTED or EMPLOYEE_APPROVED periods can be approved." });

            // Authorize (S94 / ADR-035 OQ4/OQ5 — the flat-authority model): EITHER the actor holds
            // HR/Admin scope over the employee's CURRENT Organisation (the org-scope FALLBACK, now
            // FLOORED at LocalHR and bound to the employee's current primary_org via
            // ValidateEmployeeAccessAsync — exactly HasHrAdminScopeOverEmpOrg) OR the actor holds the
            // effective designated-approver edge for this employee RIGHT NOW (S74 / ADR-027 D4 A3 —
            // the edge grants cross-afdeling authority; asOf = today = "who may act NOW"). The
            // unfloored leader-by-org-scope branch is RETIRED: a non-designated in-scope LEADER must
            // now hold the edge. S78 R1: orgScopeAllowed is hoisted so the in-tx steps know whether
            // the actor was admitted by the HR/Admin fallback or purely by the edge: the in-lock edge
            // re-evaluation refuses only an edge-admitted actor, and the organisation-drift guard
            // (SEC-062) applies only to a scope-admitted one. The fallback is not re-run in-tx; the
            // guard holds its verdict under the tree lock by comparing the organisation it authorised
            // (orgScopeAuthorisedOrgId) with the one the lock found.
            //
            // S147 / TASK-14713 (QUAL-230 T5b; owner OQ-2: HR only from day 6) — the org-scope arm is
            // the TERMINATED-INCLUSIVE validator (S138's send-command swap, the same floor). For an
            // ACTIVE subject it is behaviour-identical to the active-only call it replaces. For a
            // subject the leader job has switched off it admits ONLY through a scope that is itself
            // LocalHR or above, where the active-only call answered "not found" to everyone, HR
            // included, so a leaver's final month could never be approved. TASK-14703's departed-self
            // clause runs inside it.
            //
            // S147 / TASK-14725 (Step 7a W-1; owner rulings 2026-11-05) — "from day 6" is decided BY DATE
            // on both layers, whether or not the leaver job's Step A has switched the leaver off yet:
            //   • this org-scope arm (fix-up 1): the validator treats a subject whose last day employed is
            //     past the 5-day grace (EmploymentEndDateLifecycleWriter.IsPastGrace) as switched off, so
            //     from D+6 it admits only a LocalHR-or-above scope, exactly as after the switch-off;
            //   • the edge arm below: the shared predicate refuses every manager path over such a subject
            //     at `today`.
            // The switch-off (which the active-only reads also see) is now belt and braces. The refusal is
            // this arm's existing 403; it names no date.
            // SEC-062: the sibling also returns the organisation it authorised (set on every admit),
            // which the organisation-drift guard compares with the tree-locked organisation.
            var (orgScopeAllowed, orgScopeReason, orgScopeAuthorisedOrgId) =
                await scopeValidator.ValidateEmployeeAccessIncludingTerminatedWithOrgAsync(actor, period.EmployeeId, StatsTidRoles.LocalHR, ct);
            if (!orgScopeAllowed)
            {
                // S105 / ADR-038 D4 — the edge OR the NEW secondary-unit-leader path (incl. a unit
                // leader's vikar), via the centralized predicate. asOf = today = "who may act NOW"
                // (the handler's single date, read above — PAT-028).
                var hasEdgeOrUnit = await designatedAuthorizer.IsEffectiveApproverOrUnitLeaderAsync(
                    actor.ActorId!, period.EmployeeId, asOf: today, ct: ct);
                if (!hasEdgeOrUnit)
                    return Results.Json(new { error = "Access denied", reason = orgScopeReason }, statusCode: 403);
            }

            // S147 / TASK-14713 (R-15) — the employed-month bound, AFTER the gate and before the
            // transaction (see EmployedMonthBoundAsync). Only a switched-off subject is bounded.
            if (await EmployedMonthBoundAsync(
                    userRepo, windowResolver, loggerFactory, actor, period,
                    "POST /api/approval/{periodId}/approve", ct) is { } approveBoundRefusal)
                return approveBoundRefusal;

            // Resolve designated approver for audit trail (ADR-027 D5). PRE-tx FAST PATH (the in-tx
            // re-derivation under the advisory is the AUTHORITATIVE one — S78 BLOCKER 2). S140 /
            // TASK-14001: `asOf` is now passed EXPLICITLY — omitting it made the resolver read the
            // clock itself, a third date for one operation (PAT-028).
            var (preDesignatedManagerId, preResolvedMethod, _) =
                await reportingLineRepo.ResolveDesignatedApproverAsync(period.EmployeeId, ct, asOf: today);

            // The treeRoot is request-stable and is still needed for the
            // FallbackTraversalWarning.OrganisationId (depth>3) payload below. S95 / ADR-035 slice 4:
            // the tree-WALK (ResolveOrganisationIdAsync) is RETIRED — post-S92 the period's reporting
            // "tree root" IS period.OrgId directly (the walk always returned the input org), so the
            // warning's OrganisationId field (name kept — no event-shape change) is sourced from
            // period.OrgId. (S94 / TASK-9402 already retired the REQUIRED-mode gate here.)
            var treeRoot = period.OrgId;

            // Atomic state-change + audit + outbox enqueue (ADR-018 D3).
            await using var conn = connectionFactory.Create();
            await conn.OpenAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

            // S78 R1 — IN-LOCK edge-auth re-evaluation. Take the period-employee's tree-wide advisory
            // (drift-guarded) as the FIRST lock-bearing statement, THEN re-evaluate the designated edge
            // STRICTLY AFTER the advisory is held. Because the action tx HOLDS the reporting-tree advisory
            // on the period-employee's CURRENT tree root, the KEY-SHARING revokers — reporting-line remove,
            // admin-vikar CREATE, and the employee-current-root mutators (self-/delegate create, acting
            // assign, the assign/transfer paths) — all take the SAME employee-current tree advisory (7800)
            // and so BLOCK before their commit; this re-read then observes the FROZEN committed edge state
            // → true serialization of the revoke-vs-approve race. (NAMED RESIDUAL: the admin-vikar REVOKE
            // [DELETE /…/vikar] deliberately keys on the PERSISTED manager_vikar.organisation_id for
            // revoke-safety, NOT the employee-current root, so a post-transfer revoke can key on a DIFFERENT
            // tree than this approve — the approve-vs-vikar-revoke post-transfer key-mismatch residual.
            // That residual is non-corrupting: the revoke only ENDS an existing edge, and this in-tx
            // re-eval re-reads the committed manager_vikar state under ReadCommitted regardless of which key
            // either side held.) We re-check ONLY the designated edge / unit-leader path for AUTHORITY. The
            // org-scope arm is not re-run in-tx: its pre-tx check is the gate, and the organisation-drift
            // guard directly after the acquire below (SEC-062) holds that verdict under this lock, because a
            // transfer takes the same tree advisory, so the organisation the acquire returns cannot move
            // until we commit. If the actor passed the pre-tx check PURELY via the edge / unit-leader path
            // (org-scope denied), a revoke that committed before we got the lock now flips the re-eval to
            // DENY → 403.
            //
            // S147 / TASK-14713 (R-7) — the TERMINATED-INCLUSIVE overload: the same advisory key and the
            // same drift check, but a switched-off employee still resolves to their Organisation, so HR's
            // day-6 approval does not end in a 500. The shared helper and its reporting-line callers are
            // unchanged.
            var empCurrentOrg = await reportingLineRepo.AcquireTreeLockForEmployeeIncludingTerminatedAsync(conn, tx, period.EmployeeId, ct);

            // SEC-062 — the organisation-drift guard, for an actor the org-scope arm admitted (R3: an
            // actor admitted by the edge alone never meets it). The organisation under the tree lock must
            // be the one the scope check authorised (a null authorisation fails closed), or a transfer
            // committed in between and the actor was never checked for this person: roll back, 409.
            // Before the `unit-org-` lock, so a refused request takes no unit lock.
            if (orgScopeAllowed
                && (orgScopeAuthorisedOrgId is null
                    || !string.Equals(empCurrentOrg, orgScopeAuthorisedOrgId, StringComparison.Ordinal)))
                return await OrganisationDriftGuard.RefuseAsync(
                    tx, loggerFactory, actor, "POST /api/approval/{periodId}/approve", ct);

            // S105 / ADR-038 D4/D8 (BLOCKER fix) — ALSO acquire the employee's current `unit-org-`
            // advisory (keyed on the employee's current Organisation = the verified tree root above), in
            // the D8 total order `reporting-org-` → `unit-org-` → row FOR UPDATE. The NEW path-2 revokers
            // (`UnitLeaderRemoved` / same-Org member-move) serialize on `unit-org-`, a DIFFERENT key from
            // `reporting-org-`; without this, a just-de-designated unit-leader's approve would NOT
            // serialize against the concurrent removal (a stale-authority window). Taken BEFORE the in-lock
            // re-eval of the extended CanApprove so the revoke either commits-first (re-eval denies) or
            // blocks until we release.
            await UnitRepository.AcquireUnitOrgLockAsync(conn, tx, empCurrentOrg, ct);

            // The in-lock re-evaluation reuses the REQUEST's date (`today`, read once at the top —
            // PAT-028). S140 / TASK-14001 corrected the previous comment here, which claimed a fresh
            // "asOf at action-time": there is no second clock read, and a request that straddled the
            // day boundary would otherwise have admitted the actor against one day and recorded the
            // approver against the next. (S142 / TASK-14203 — that boundary is COPENHAGEN midnight
            // now, which is what `today` derives; it used to say UTC midnight.) Only re-check the edge / unit-leader path for AUTHORITY when
            // the pre-tx ORG-scope gate did NOT already admit the actor (orgScopeAllowed): an
            // org-scope-admitted approval does not depend on the edge, so a revoked edge must not
            // flip it to 403 (not the authorizing surface).
            //
            // S147 / TASK-14725 fix-up 3 — the in-lock evaluation now runs for EVERY actor, ONCE, and its
            // answer serves two purposes. (a) The REFUSAL is unchanged: only an actor the org-scope arm did
            // NOT admit is refused on `false`, so an HR approval still never depends on the edge. (b) The
            // same answer names the recorded method (DeriveApprovalMethodAsync step (0)): a manager or
            // unit-leader label only when the predicate holds. Before, an actor admitted as HR never had
            // this question asked, so the label could claim a manager path the predicate refuses (D+6 by
            // date; a subject switched off by hand). For a manager, admission and label are now literally
            // one value; for HR, this is one more evaluation than before (the label's).
            var holdsManagerPath = !string.IsNullOrEmpty(actor.ActorId)
                && await designatedAuthorizer.IsEffectiveApproverOrUnitLeaderAsync(
                    actor.ActorId, period.EmployeeId, asOf: today, ct: ct);
            if (!orgScopeAllowed && !holdsManagerPath)
                return Results.Json(new { error = "Access denied", reason = orgScopeReason }, statusCode: 403);

            // S78 BLOCKER 2 — re-resolve the designated approver + re-derive the approval-method
            // classification UNDER the held advisories (the AUTHORITATIVE values for the persisted audit
            // metadata). The resolver opens its own connection, but ReadCommitted + the held advisories mean
            // it observes the FROZEN committed edge/unit-leader state (a concurrent reassignment /
            // UnitLeaderRemoved is blocked from committing until we release), so this re-derivation reflects
            // the locked tree. S94 / TASK-9402: the REQUIRED-mode 428 re-eval is GONE. S105 / ADR-038 D4:
            // a secondary-unit-leader approval now records UNIT_LEADER / UNIT_LEADER_VIKAR (not the
            // misleading ORG_SCOPE_FALLBACK). S147 / TASK-14725 fix-up 3: gated by holdsManagerPath above.
            var (designatedManagerId, resolvedMethod, depth) =
                await reportingLineRepo.ResolveDesignatedApproverAsync(period.EmployeeId, ct, asOf: today);
            var approvalMethod = await DeriveApprovalMethodAsync(
                designatedAuthorizer, actor.ActorId, period.EmployeeId, holdsManagerPath,
                designatedManagerId, resolvedMethod, today, ct);

            // S78 R2 — the CONDITIONAL status transition is the FIRST mutation in the tx (BEFORE the
            // FallbackTraversalWarning enqueue, audit insert, and action outbox), so a concurrent
            // double-transition loser (null return = 0 rows) short-circuits to a clean 409 with NO side
            // effects. BLOCKER 1: it RETURNs the locked-in pre-update status and the version atomically.
            var transition = await approvalRepo.TryUpdateStatusConditionalAsync(
                conn, tx, periodId, "APPROVED",
                allowedSourceStates: new[] { "SUBMITTED", "EMPLOYEE_APPROVED" },
                actorId: actor.ActorId,
                rejectionReason: null,
                designatedApproverId: designatedManagerId,
                approvalMethod: approvalMethod,
                ct: ct);
            if (transition is null)
            {
                // S147 / TASK-14704 (SEC-053) — the conditional UPDATE now refuses a row for TWO reasons:
                // the source state moved (the S78 double-transition loser → 409), or the locked row's
                // sender IS this actor (the four-eyes predicate → 403). Typically the latter is a month
                // that was reopened and re-sent by this actor after the early guard above read it. The
                // statement holds the row lock to the end of this transaction even when it updated
                // nothing, so this in-transaction re-read sees exactly the row it was refused on; a
                // sender match is answered as the early guard answers it. Nothing has been written.
                var refused = await approvalRepo.GetByEmployeeAndPeriodAsync(
                    conn, tx, period.EmployeeId, period.PeriodStart, period.PeriodEnd, ct);
                if (refused is not null && ApprovalSenderGuard.IsSender(actor, refused))
                {
                    logger.LogWarning(
                        "SEC-053 sender-decision denied in-transaction: actor {ActorId} sent period {PeriodId} (approve)",
                        actor.ActorId, periodId);
                    return Results.Json(
                        new { error = "Access denied", reason = ApprovalSenderGuard.DenialReason },
                        statusCode: 403);
                }
                return Results.Conflict(new { error = "Period status changed concurrently; refresh and retry." });
            }

            // A month with a clock period that cannot be read is not approved (QUAL-276): last of the
            // refusals but the old version, on the row the UPDATE above has locked, and before any audit
            // or outbox row.
            // Returning without a commit rolls the UPDATE back. The read needs no employee lock: the
            // Skema save stores no unreadable period, so none can appear after it.
            var workTimeRows = await workTimeRepo.GetByEmployeeAndDateRangeAsync(
                period.EmployeeId, period.PeriodStart, period.PeriodEnd, ct);
            if (UnreadableWorkTimeRefusal(workTimeRows, loggerFactory, dates =>
                    $"Måneden kan ikke godkendes: arbejdstiden kan ikke læses på {dates}. Måneden skal genåbnes og arbejdsperioderne rettes, før den kan godkendes.")
                is { } unreadable)
                return unreadable;

            if (StaleVersionRefusal(expectedVersion, transition) is { } stale)
                return stale;

            // Emit FallbackTraversalWarning if depth > 3 (ADR-027 D5). AFTER the conditional UPDATE so a
            // 0-row loser writes no warning.
            if (depth > 3)
            {
                var warning = new FallbackTraversalWarning
                {
                    EmployeeId = period.EmployeeId,
                    ResolvedManagerId = designatedManagerId,
                    Depth = depth,
                    OrganisationId = treeRoot,
                    ActorId = actor.ActorId,
                    ActorRole = actor.ActorRole,
                    CorrelationId = actor.CorrelationId,
                };
                await outbox.EnqueueAsync(conn, tx, $"reporting-line-{period.EmployeeId}", warning, ct);
            }

            // Write approval audit (in-tx).
            await approvalRepo.AppendAuditAsync(
                conn, tx, periodId, "APPROVED", actor.ActorId!, actor.ActorRole ?? StatsTidRoles.LocalLeader,
                transition.PreviousVersion, transition.Version, null, ct);

            // Enqueue PeriodApproved event in the same transaction.
            var streamId = $"approval-{period.EmployeeId}-{period.PeriodStart:yyyy-MM-dd}";
            var @event = new PeriodApproved
            {
                PeriodId = periodId,
                EmployeeId = period.EmployeeId,
                OrgId = period.OrgId,
                PeriodStart = period.PeriodStart,
                PeriodEnd = period.PeriodEnd,
                ApprovedBy = actor.ActorId ?? "unknown",
                ActorId = actor.ActorId,
                ActorRole = actor.ActorRole,
                CorrelationId = actor.CorrelationId
            };
            // S44 TASK-4413: capture outbox_id for audit_projection insert
            var outboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, streamId, @event, ct);

            // S147 / TASK-14713 (QUAL-230 T5b) — the audit's target organisation is the SUBJECT's, read
            // TERMINATED-INCLUSIVE (an R9c read): HR approving a switched-off leaver's month must record
            // the leaver's Organisation, where the active-only read returned null and threw. A missing
            // users row is still a data fault and still throws (the transaction rolls back).
            var auditUser = await userRepo.GetByIdIncludingTerminatedAsync(conn, tx, @event.EmployeeId, ct);
            var auditCtx = new AuditProjectionContext(
                ActorId: actor.ActorId,
                ActorPrimaryOrgId: actor.OrgId,
                CorrelationId: actor.CorrelationId,
                OccurredAt: new DateTimeOffset(@event.OccurredAt),
                ResolvedTargetOrgId: auditUser?.PrimaryOrgId
                        ?? throw new InvalidOperationException(
                            $"Audit projection: employee {@event.EmployeeId} not found."));
            var auditRow = auditMapper.Map(@event, auditCtx);
            await auditRepo.InsertAsync(conn, tx, @event.EventId, outboxId, @event.EventType, auditRow, auditCtx, ct);

            await tx.CommitAsync(ct);

            // S116 / TASK-11600 — named record, swapped INSIDE the retry lambda (S115 precedent).
            context.Response.Headers.ETag = $"\"{transition.Version}\"";
            return Results.Ok(new PeriodActionResponse(PeriodId: periodId, Status: "APPROVED", Version: transition.Version));
        })).RequireAuthorization("LeaderOrAbove") // S78 R1: extra ) closes TreeRootDriftRetry.RunAsync
        .Produces<PeriodActionResponse>(StatusCodes.Status200OK); // S116 / TASK-11600

        // ── Reject Period ──

        app.MapPost("/api/approval/{periodId}/reject", async (
            Guid periodId,
            RejectPeriodRequest request,
            ApprovalPeriodRepository approvalRepo,
            ReportingLineRepository reportingLineRepo,
            DesignatedApproverAuthorizer designatedAuthorizer,
            OrgScopeValidator scopeValidator,
            OrganizationRepository orgRepo,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<PeriodRejected> auditMapper,
            AuditProjectionRepository auditRepo,
            UserRepository userRepo,
            // S147 / TASK-14713 (R-15) — the employed-month bound's window read.
            IEmploymentWindowResolver windowResolver,
            ILoggerFactory loggerFactory,
            // S140 / TASK-14001 — the server-"today" seam (TimeProvider.System in production).
            TimeProvider timeProvider,
            HttpContext context,
            CancellationToken ct) =>
        // S78 R1 — bounded drift-retry wrapper (same shape as approve).
        await TreeRootDriftRetry.RunAsync(async () =>
        {
            // The version of the month the caller saw (ADR-019 D2; QUAL-309): judged first when it is
            // missing, and last of all when it is old (StaleVersionRefusal).
            if (!EtagHeaderHelper.TryParseIfMatch(context.Request, out var expectedVersion, out var headerError))
                return Results.Json(new { error = headerError }, statusCode: 428);

            var actor = context.GetActorContext();
            var logger = loggerFactory.CreateLogger(SelfGuardLogCategory);

            // S140 / TASK-14001 (PAT-028) — THE single business-date read for this reject; the same
            // shape as approve. The pre-tx admission gate, the in-lock re-evaluation and the recorded
            // designated approver all use THIS value.
            // S142 / TASK-14203 — the COPENHAGEN calendar day, for the reason spelled out on approve.
            var today = CopenhagenBusinessDate.Today(timeProvider);

            var period = await approvalRepo.GetByIdAsync(periodId, ct);
            if (period is null)
                return Results.NotFound(new { error = "Period not found" });

            // ── RES-003 / SEC-009 — SEGREGATION OF DUTIES (self-decision guard) ──────────────────────
            // Reject is a manager DECISION: nobody rejects their OWN period. Same early placement as
            // approve (after load, BEFORE the status check) so a self-request on an ineligible status
            // still self-denies (403), never a state-leaking 409. OQ-2: WARNING log, no audit_log row.
            if (ApprovalSelfGuard.IsSelf(actor, period))
            {
                logger.LogWarning(
                    "SEC-009 self-decision denied: actor {ActorId} on own period {PeriodId} (reject)",
                    actor.ActorId, periodId);
                return Results.Json(
                    new { error = "Access denied", reason = "self-rejection is not permitted (segregation of duties)" },
                    statusCode: 403);
            }

            // ── S147 / TASK-14704 (SEC-053, OQ-1 = (a)) — FOUR-EYES: the sender cannot reject ──────────
            // A reject is the other manager signature on the month, so the same rule as approve: the
            // sender is refused, after SEC-009's guard and BEFORE the status check (403, never 409).
            if (ApprovalSenderGuard.IsSender(actor, period))
            {
                logger.LogWarning(
                    "SEC-053 sender-decision denied: actor {ActorId} sent period {PeriodId} (reject)",
                    actor.ActorId, periodId);
                return Results.Json(
                    new { error = "Access denied", reason = ApprovalSenderGuard.DenialReason },
                    statusCode: 403);
            }

            // Both SUBMITTED (legacy) and EMPLOYEE_APPROVED (new flow) can be rejected
            if (period.Status is not ("SUBMITTED" or "EMPLOYEE_APPROVED"))
                return Results.Conflict(new { error = $"Cannot reject period with status {period.Status}. Only SUBMITTED or EMPLOYEE_APPROVED periods can be rejected." });

            // Authorize (S94 / ADR-035 OQ4/OQ5 — same flat-authority model as approve): the HR/Admin
            // fallback (floored at LocalHR, bound to the employee's CURRENT Organisation via
            // ValidateEmployeeAccessAsync) OR the effective designated-approver edge at today (S74 /
            // ADR-027 D4 A3). The unfloored leader-by-org-scope branch is RETIRED. S78 R1: orgScopeAllowed
            // hoisted for the in-tx steps: the edge re-eval and the organisation-drift guard (same as
            // approve).
            //
            // S147 / TASK-14713 (QUAL-230 T5b; OQ-2) — the TERMINATED-INCLUSIVE validator at the same
            // LocalHR floor, for the reason spelled out on approve: HR may reject a switched-off leaver's
            // month from day 6. S147 / TASK-14725 (+ fix-up 1) — "day 6" is decided by DATE on both this
            // org-scope arm (the validator treats a past-grace subject as switched off) and the edge arm
            // (the shared predicate's manager-grace check), whether or not Step A has run; see approve.
            // SEC-062: the sibling also returns the organisation it authorised (as on approve).
            var (orgScopeAllowed, orgScopeReason, orgScopeAuthorisedOrgId) =
                await scopeValidator.ValidateEmployeeAccessIncludingTerminatedWithOrgAsync(actor, period.EmployeeId, StatsTidRoles.LocalHR, ct);
            if (!orgScopeAllowed)
            {
                // S105 / ADR-038 D4 — the edge OR the NEW secondary-unit-leader path, centralized
                // predicate, at the handler's single date (read above — PAT-028).
                var hasEdgeOrUnit = await designatedAuthorizer.IsEffectiveApproverOrUnitLeaderAsync(
                    actor.ActorId!, period.EmployeeId, asOf: today, ct: ct);
                if (!hasEdgeOrUnit)
                    return Results.Json(new { error = "Access denied", reason = orgScopeReason }, statusCode: 403);
            }

            // S147 / TASK-14713 (R-15) — the employed-month bound, AFTER the gate and before the
            // transaction (same as approve).
            if (await EmployedMonthBoundAsync(
                    userRepo, windowResolver, loggerFactory, actor, period,
                    "POST /api/approval/{periodId}/reject", ct) is { } rejectBoundRefusal)
                return rejectBoundRefusal;

            // Resolve designated approver for audit trail (ADR-027 D5). PRE-tx FAST PATH; the in-tx
            // re-derivation under the advisory is the AUTHORITATIVE one (S78 BLOCKER 2). S140 /
            // TASK-14001: `asOf` passed EXPLICITLY (it was the resolver's own clock read before).
            var (preDesignatedManagerId, preResolvedMethod, _) =
                await reportingLineRepo.ResolveDesignatedApproverAsync(period.EmployeeId, ct, asOf: today);

            // treeRoot is request-stable and still needed for the FallbackTraversalWarning (depth>3)
            // below. S95 / ADR-035 slice 4: the tree-WALK is RETIRED — the period's "tree root" IS
            // period.OrgId directly (field name kept; no event-shape change). (S94 / TASK-9402 already
            // retired the REQUIRED-mode 428 gate here.)
            var treeRoot = period.OrgId;

            // Atomic state-change + audit + outbox enqueue (ADR-018 D3).
            await using var conn = connectionFactory.Create();
            await conn.OpenAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

            // S78 R1 — in-lock edge-auth re-evaluation (same shape as approve): advisory FIRST, then
            // re-check the designated edge / unit-leader path under the held lock; the org-scope arm is
            // not re-run, and the organisation-drift guard below holds its verdict under the lock
            // (SEC-062, as on approve). S105 / ADR-038 D4/D8 — ALSO acquire the employee's current
            // `unit-org-` advisory (D8 order `reporting-org-` → `unit-org-` → row FOR UPDATE) so a
            // concurrent `UnitLeaderRemoved`/member-move serializes against this reject.
            // S147 / TASK-14713 (R-7) — the terminated-inclusive overload (same key, same drift check).
            var empCurrentOrg = await reportingLineRepo.AcquireTreeLockForEmployeeIncludingTerminatedAsync(conn, tx, period.EmployeeId, ct);

            // SEC-062 — the organisation-drift guard, for a scope-admitted actor only (as on approve):
            // the tree-locked organisation must be the authorised one (null fails closed), else 409.
            // Before the `unit-org-` lock.
            if (orgScopeAllowed
                && (orgScopeAuthorisedOrgId is null
                    || !string.Equals(empCurrentOrg, orgScopeAuthorisedOrgId, StringComparison.Ordinal)))
                return await OrganisationDriftGuard.RefuseAsync(
                    tx, loggerFactory, actor, "POST /api/approval/{periodId}/reject", ct);

            await UnitRepository.AcquireUnitOrgLockAsync(conn, tx, empCurrentOrg, ct);
            // The in-lock re-evaluation reuses the request's single date (`today`, read at the top —
            // PAT-028); it was a second clock read before (S140 / TASK-14001).
            // S147 / TASK-14725 fix-up 3 — evaluated for EVERY actor, once: it refuses only an actor the
            // org-scope arm did not admit (unchanged), and the same answer names the recorded method (a
            // manager or unit-leader label only when it holds). See approve.
            var holdsManagerPath = !string.IsNullOrEmpty(actor.ActorId)
                && await designatedAuthorizer.IsEffectiveApproverOrUnitLeaderAsync(
                    actor.ActorId, period.EmployeeId, asOf: today, ct: ct);
            if (!orgScopeAllowed && !holdsManagerPath)
                return Results.Json(new { error = "Access denied", reason = orgScopeReason }, statusCode: 403);

            // S78 BLOCKER 2 — re-resolve + re-classify UNDER the held advisories (the authoritative values
            // for the persisted audit metadata). Same rationale as approve: a concurrent reassignment /
            // UnitLeaderRemoved is blocked from committing, so the resolver observes the frozen locked tree.
            // S94 / TASK-9402: the REQUIRED-mode 428 re-eval is GONE. S105 / ADR-038 D4: a
            // secondary-unit-leader reject records UNIT_LEADER / UNIT_LEADER_VIKAR. S147 / TASK-14725
            // fix-up 3: gated by holdsManagerPath above.
            var (designatedManagerId, resolvedMethod, depth) =
                await reportingLineRepo.ResolveDesignatedApproverAsync(period.EmployeeId, ct, asOf: today);
            var approvalMethod = await DeriveApprovalMethodAsync(
                designatedAuthorizer, actor.ActorId, period.EmployeeId, holdsManagerPath,
                designatedManagerId, resolvedMethod, today, ct);

            // S78 R2 — the CONDITIONAL status transition is the FIRST mutation (BEFORE the warning, audit,
            // and outbox), so a null (0-row) double-transition loser short-circuits to a clean 409, no side
            // effects. BLOCKER 1: it RETURNs the locked-in pre-update status (the accurate old status).
            var transition = await approvalRepo.TryUpdateStatusConditionalAsync(
                conn, tx, periodId, "REJECTED",
                allowedSourceStates: new[] { "SUBMITTED", "EMPLOYEE_APPROVED" },
                actorId: actor.ActorId,
                rejectionReason: request.Reason,
                designatedApproverId: designatedManagerId,
                approvalMethod: approvalMethod,
                ct: ct);
            if (transition is null)
            {
                // S147 / TASK-14704 (SEC-053) — tell the four-eyes refusal (403) from the source-state
                // loser (409) by re-reading the row the conditional statement left locked (same shape
                // and reasoning as approve). Nothing has been written.
                var refused = await approvalRepo.GetByEmployeeAndPeriodAsync(
                    conn, tx, period.EmployeeId, period.PeriodStart, period.PeriodEnd, ct);
                if (refused is not null && ApprovalSenderGuard.IsSender(actor, refused))
                {
                    logger.LogWarning(
                        "SEC-053 sender-decision denied in-transaction: actor {ActorId} sent period {PeriodId} (reject)",
                        actor.ActorId, periodId);
                    return Results.Json(
                        new { error = "Access denied", reason = ApprovalSenderGuard.DenialReason },
                        statusCode: 403);
                }
                return Results.Conflict(new { error = "Period status changed concurrently; refresh and retry." });
            }

            if (StaleVersionRefusal(expectedVersion, transition) is { } stale)
                return stale;

            // Emit FallbackTraversalWarning if depth > 3 (ADR-027 D5). AFTER the conditional UPDATE.
            if (depth > 3)
            {
                var warning = new FallbackTraversalWarning
                {
                    EmployeeId = period.EmployeeId,
                    ResolvedManagerId = designatedManagerId,
                    Depth = depth,
                    OrganisationId = treeRoot,
                    ActorId = actor.ActorId,
                    ActorRole = actor.ActorRole,
                    CorrelationId = actor.CorrelationId,
                };
                await outbox.EnqueueAsync(conn, tx, $"reporting-line-{period.EmployeeId}", warning, ct);
            }

            // Write approval audit (in-tx).
            await approvalRepo.AppendAuditAsync(
                conn, tx, periodId, "REJECTED", actor.ActorId!, actor.ActorRole ?? StatsTidRoles.LocalLeader,
                transition.PreviousVersion, transition.Version, request.Reason, ct);

            // Enqueue PeriodRejected event in the same transaction.
            var streamId = $"approval-{period.EmployeeId}-{period.PeriodStart:yyyy-MM-dd}";
            var @event = new PeriodRejected
            {
                PeriodId = periodId,
                EmployeeId = period.EmployeeId,
                OrgId = period.OrgId,
                PeriodStart = period.PeriodStart,
                PeriodEnd = period.PeriodEnd,
                RejectedBy = actor.ActorId ?? "unknown",
                RejectionReason = request.Reason,
                ActorId = actor.ActorId,
                ActorRole = actor.ActorRole,
                CorrelationId = actor.CorrelationId
            };
            // S44 TASK-4413: capture outbox_id for audit_projection insert
            var outboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, streamId, @event, ct);

            // S147 / TASK-14713 — the audit's target organisation is the subject's, read terminated-
            // inclusive (an R9c read), for the reason spelled out on approve.
            var auditUser = await userRepo.GetByIdIncludingTerminatedAsync(conn, tx, @event.EmployeeId, ct);
            var auditCtx = new AuditProjectionContext(
                ActorId: actor.ActorId,
                ActorPrimaryOrgId: actor.OrgId,
                CorrelationId: actor.CorrelationId,
                OccurredAt: new DateTimeOffset(@event.OccurredAt),
                ResolvedTargetOrgId: auditUser?.PrimaryOrgId
                        ?? throw new InvalidOperationException(
                            $"Audit projection: employee {@event.EmployeeId} not found."));
            var auditRow = auditMapper.Map(@event, auditCtx);
            await auditRepo.InsertAsync(conn, tx, @event.EventId, outboxId, @event.EventType, auditRow, auditCtx, ct);

            await tx.CommitAsync(ct);

            // S116 / TASK-11600 — named record, swapped INSIDE the retry lambda (S115 precedent).
            context.Response.Headers.ETag = $"\"{transition.Version}\"";
            return Results.Ok(new PeriodRejectResponse(
                PeriodId: periodId, Status: "REJECTED", Reason: request.Reason, Version: transition.Version));
        })).RequireAuthorization("LeaderOrAbove") // S78 R1: extra ) closes TreeRootDriftRetry.RunAsync
        .Produces<PeriodRejectResponse>(StatusCodes.Status200OK); // S116 / TASK-11600

        // ── Get Pending Periods ──

        app.MapGet("/api/approval/pending", async (
            [FromQuery(Name = "my-reports")] bool? myReports,
            ApprovalPeriodRepository approvalRepo,
            ReportingLineRepository reportingLineRepo,
            OrganizationRepository orgRepo,
            OrgScopeValidator scopeValidator,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            if (actor.Scopes is null || actor.Scopes.Length == 0)
                return Results.Json(new { error = "Access denied", reason = "No scopes assigned" }, statusCode: 403);

            // When my-reports=true, return only periods for employees where the actor
            // is the designated approver (ACTING-precedence), intersected with org scope.
            if (myReports == true)
            {
                var myReportPeriods = await approvalRepo.GetPendingForDesignatedReportsAsync(
                    actor.ActorId!, actor.Scopes, ct);

                // S116 / TASK-11600 — named record (BYTE-IDENTICAL wire JSON; the shared
                // pending/by-month 9-field element).
                var myResult = myReportPeriods.Select(p => new ApprovalPeriodListItem(
                    PeriodId: p.PeriodId,
                    EmployeeId: p.EmployeeId,
                    OrgId: p.OrgId,
                    PeriodStart: p.PeriodStart,
                    PeriodEnd: p.PeriodEnd,
                    PeriodType: p.PeriodType,
                    Status: p.Status,
                    SubmittedAt: p.SubmittedAt,
                    AgreementCode: p.AgreementCode,
                    Version: p.Version)).ToList();

                return Results.Ok(myResult);
            }

            var allPending = new List<ApprovalPeriod>();
            var seenIds = new HashSet<Guid>();

            foreach (var scope in actor.Scopes)
            {
                // SEC-077: a role below leader lists nobody's month, a GLOBAL scope included.
                if (!StatsTidRoles.IsAtLeast(scope.Role, StatsTidRoles.LocalLeader))
                    continue;

                IReadOnlyList<ApprovalPeriod> scopePending;

                if (scope.ScopeType == "GLOBAL")
                {
                    // GLOBAL scope: get all pending periods (use "/" as root path prefix)
                    scopePending = await approvalRepo.GetPendingByOrgPathAsync("/", ct);
                }
                else if (scope.ScopeType == "ORG_ONLY" && scope.OrgId is not null)
                {
                    // ORG_ONLY: get pending for that specific org (S93/ADR-035: exact membership,
                    // no subtree).
                    scopePending = await approvalRepo.GetPendingByOrgAsync(scope.OrgId, ct);
                }
                else
                {
                    continue;
                }

                // Deduplicate across scopes
                foreach (var period in scopePending)
                {
                    if (seenIds.Add(period.PeriodId))
                        allPending.Add(period);
                }
            }

            // S116 / TASK-11600 — named record (the SAME shared element as the my-reports branch).
            var result = allPending.Select(p => new ApprovalPeriodListItem(
                PeriodId: p.PeriodId,
                EmployeeId: p.EmployeeId,
                OrgId: p.OrgId,
                PeriodStart: p.PeriodStart,
                PeriodEnd: p.PeriodEnd,
                PeriodType: p.PeriodType,
                Status: p.Status,
                SubmittedAt: p.SubmittedAt,
                AgreementCode: p.AgreementCode,
                Version: p.Version)).ToList();

            return Results.Ok(result);
        }).RequireAuthorization("LeaderOrAbove")
        .Produces<IEnumerable<ApprovalPeriodListItem>>(StatusCodes.Status200OK); // S116 / TASK-11600 — a BARE ARRAY

        // ── Get Periods by Month ──

        app.MapGet("/api/approval/by-month", async (
            [FromQuery] int year,
            [FromQuery] int month,
            [FromQuery(Name = "my-reports")] bool? myReports,
            ApprovalPeriodRepository approvalRepo,
            ReportingLineRepository reportingLineRepo,
            OrganizationRepository orgRepo,
            OrgScopeValidator scopeValidator,
            HttpContext context,
            CancellationToken ct) =>
        {
            if (year < 2020 || year > 2100)
                return Results.BadRequest(new { error = "Invalid year. Must be between 2020 and 2100." });
            if (month < 1 || month > 12)
                return Results.BadRequest(new { error = "Invalid month. Must be between 1 and 12." });

            var actor = context.GetActorContext();

            if (actor.Scopes is null || actor.Scopes.Length == 0)
                return Results.Json(new { error = "Access denied", reason = "No scopes assigned" }, statusCode: 403);

            // When my-reports=true, return only periods for employees where the actor
            // is the designated approver (ACTING-precedence), intersected with org scope.
            if (myReports == true)
            {
                var myReportPeriods = await approvalRepo.GetByMonthForDesignatedReportsAsync(
                    actor.ActorId!, actor.Scopes, year, month, ct);

                // S116 / TASK-11600 — named record (BYTE-IDENTICAL wire JSON; the shared
                // pending/by-month 9-field element).
                var myResult = myReportPeriods.Select(p => new ApprovalPeriodListItem(
                    PeriodId: p.PeriodId,
                    EmployeeId: p.EmployeeId,
                    OrgId: p.OrgId,
                    PeriodStart: p.PeriodStart,
                    PeriodEnd: p.PeriodEnd,
                    PeriodType: p.PeriodType,
                    Status: p.Status,
                    SubmittedAt: p.SubmittedAt,
                    AgreementCode: p.AgreementCode,
                    Version: p.Version)).ToList();

                return Results.Ok(myResult);
            }

            var allPeriods = new List<ApprovalPeriod>();
            var seenIds = new HashSet<Guid>();

            foreach (var scope in actor.Scopes)
            {
                // SEC-077: a role below leader lists nobody's month, a GLOBAL scope included.
                if (!StatsTidRoles.IsAtLeast(scope.Role, StatsTidRoles.LocalLeader))
                    continue;

                IReadOnlyList<ApprovalPeriod> scopePeriods;

                if (scope.ScopeType == "GLOBAL")
                {
                    // GLOBAL scope: get all periods (use "/" as root path prefix)
                    scopePeriods = await approvalRepo.GetByMonthAndOrgPathAsync("/", year, month, ct);
                }
                else if (scope.ScopeType == "ORG_ONLY" && scope.OrgId is not null)
                {
                    // ORG_ONLY: get periods for that specific org (S93/ADR-035: exact membership,
                    // no subtree).
                    scopePeriods = await approvalRepo.GetByMonthAndOrgAsync(scope.OrgId, year, month, ct);
                }
                else
                {
                    continue;
                }

                // Deduplicate across scopes
                foreach (var period in scopePeriods)
                {
                    if (seenIds.Add(period.PeriodId))
                        allPeriods.Add(period);
                }
            }

            // S116 / TASK-11600 — named record (the SAME shared element as the my-reports branch).
            var result = allPeriods.Select(p => new ApprovalPeriodListItem(
                PeriodId: p.PeriodId,
                EmployeeId: p.EmployeeId,
                OrgId: p.OrgId,
                PeriodStart: p.PeriodStart,
                PeriodEnd: p.PeriodEnd,
                PeriodType: p.PeriodType,
                Status: p.Status,
                SubmittedAt: p.SubmittedAt,
                AgreementCode: p.AgreementCode,
                Version: p.Version)).ToList();

            return Results.Ok(result);
        }).RequireAuthorization("LeaderOrAbove")
        .Produces<IEnumerable<ApprovalPeriodListItem>>(StatusCodes.Status200OK); // S116 / TASK-11600 — a BARE ARRAY

        // ── S87-8701 — Team Overview aggregate (leader Teamoversigt) ──
        //
        // GET /api/approval/team-overview?year=&month= (LeaderOrAbove). One row per employee in the
        // ACTOR's designated-act-authority set (ADR-027 D13 see == act): the roster comes from the
        // SAME designated-candidate CTE → R5 predicate the approval queries use, LEFT JOINed to the
        // (year,month) period so a zero-period report still appears as a DRAFT row (periodId=null).
        // It is NOT org-scope and NOT /reports — a non-leader / a leader with no reports gets an
        // empty set. The balance/norm/ferie/flex/warning fields are computed via BATCHED, set-based
        // reads over the team's employee-ids (NOT 40× the full /summary; NOT a re-implementation of
        // the dated-OK/entitlement resolution — the S81 split-brain is left untouched, the
        // authoritative full Saldi stay on /summary, lazy-on-expand = P2/S88). NO rule-engine call:
        // hasWarning mirrors ONLY the ALLOCATION arm of the approve gate (a deliberate P1 narrowing).
        app.MapGet("/api/approval/team-overview", async (
            [FromQuery] int year,
            [FromQuery] int month,
            ApprovalPeriodRepository approvalRepo,
            // normExpected's configured weekly norm per day, resolved once per stretch (B-9, N-3).
            DailyNormCalculator dailyNormCalculator,
            DbConnectionFactory connectionFactory,
            // S140 / TASK-14001 — the server-"today" seam (TimeProvider.System in production).
            TimeProvider timeProvider,
            // S146 / TASK-14602 (QUAL-198) — the roster's part-time fractions at month end, behind
            // an interface so a test host can make the read fail (see (2h)); and the logger the
            // read's best-effort fallback reports through.
            IPartTimeFractionBatchReader partTimeFractionReader,
            ILoggerFactory loggerFactory,
            HttpContext context,
            CancellationToken ct) =>
        {
            if (year < 2020 || year > 2100)
                return Results.BadRequest(new { error = "Invalid year. Must be between 2020 and 2100." });
            if (month < 1 || month > 12)
                return Results.BadRequest(new { error = "Invalid month. Must be between 1 and 12." });

            var actor = context.GetActorContext();
            if (string.IsNullOrEmpty(actor.ActorId))
                return Results.Json(new { error = "Access denied", reason = "No actor identity" }, statusCode: 403);

            // (1) The roster = the actor's designated-act-authority set for (year, month), with
            //     zero-period DRAFT rows. The repo derives it from the candidate CTE → R5 predicate
            //     (NOT org-scope, NOT /reports), so this is inherently designated-approver-scoped: a
            //     non-approver / a leader with no reports gets an empty roster (NOT an org-scope leak).
            var roster = await approvalRepo.GetTeamOverviewRosterAsync(actor.ActorId, year, month, ct);
            if (roster.Count == 0)
                // S116 / TASK-11600 — named record; the empty-roster early return serializes the
                // SAME envelope shape ({ employees: [] }) as the assembled site below.
                return Results.Ok(new TeamOverviewResponse(Array.Empty<TeamOverviewEmployeeRow>()));

            var employeeIds = roster.Select(r => r.EmployeeId).Distinct().ToArray();

            var monthStart = new DateOnly(year, month, 1);
            var monthEnd = new DateOnly(year, month, DateTime.DaysInMonth(year, month));
            // VACATION is schema-pinned to reset_month = 9 (init.sql CHECK), so the ferieår for the
            // requested month is the SAME keying the /summary EntitlementPeriodResolver path uses for
            // VACATION — derived here without re-implementing the dated-config resolution.
            var vacationYear = month >= 9 ? year : year - 1;
            // S140 / TASK-14001 — the request's one business date, off the injected TimeProvider
            // seam (PAT-008 / PAT-028). S142 / TASK-14203 — derived as the COPENHAGEN calendar day,
            // so the roster shows the reporting edges and stand-ins in force on the Danish today
            // (the repository's candidate CTE derives the same day, so gate and roster agree).
            var today = CopenhagenBusinessDate.Today(timeProvider);

            // (2) ONE bounded query per field, set-based over the team's employee-ids (≤ ~40 rows) —
            //     NOT a per-employee /summary loop, NOT a per-employee event replay.
            //     Every read on this connection, (2a) to (2h2), sees one database snapshot: a month the
            //     employee takes back meanwhile is shown as it was sent, never with the hours typed since
            //     (QUAL-309). Read outside it: the roster (who is listed; its period id is not used), and the
            //     part-time fractions and configurations behind the norm. None of them holds an hour.
            await using var conn = connectionFactory.Create();
            await conn.OpenAsync(ct);
            await using var snapshot = await BeginReadSnapshotAsync(conn, ct);

            // (2a) The month's period per employee (status / version / submittedAt / decisionAt [= approved_at;
            //      rejects write it too] / rejectionReason / agreement): the roster's rule, the latest-starting
            //      period that touches the month, asked again here so that the snapshot answers it.
            var periodByEmployee = new Dictionary<string, ApprovalPeriod>(StringComparer.Ordinal);
            await using (var cmd = new NpgsqlCommand(
                """
                SELECT DISTINCT ON (employee_id) *
                FROM approval_periods
                WHERE employee_id = ANY(@ids) AND period_start <= @end AND period_end >= @start
                ORDER BY employee_id, period_start DESC
                """, conn))
            {
                cmd.Parameters.AddWithValue("ids", employeeIds);
                cmd.Parameters.AddWithValue("start", monthStart);
                cmd.Parameters.AddWithValue("end", monthEnd);
                await using var reader = await cmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                {
                    var p = ReadTeamOverviewPeriod(reader);
                    periodByEmployee[p.EmployeeId] = p;
                }
            }

            // (2b) normRegistered = summed time_entries_projection hours per employee for the month.
            var registeredByEmployee = new Dictionary<string, decimal>(StringComparer.Ordinal);
            await using (var cmd = new NpgsqlCommand(
                """
                SELECT employee_id, COALESCE(SUM(hours), 0) AS total
                FROM time_entries_projection
                WHERE employee_id = ANY(@ids) AND date >= @start AND date <= @end
                  AND superseded_by_outbox_id IS NULL
                GROUP BY employee_id
                """, conn))
            {
                cmd.Parameters.AddWithValue("ids", employeeIds);
                cmd.Parameters.AddWithValue("start", monthStart);
                cmd.Parameters.AddWithValue("end", monthEnd);
                await using var reader = await cmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                    registeredByEmployee[reader.GetString(0)] = reader.GetDecimal(1);
            }

            // (2c) allocated(NORMAL + non-null TaskId) hours per (employee, date) for the month —
            //      the ALLOCATION arm of the approve gate (ApprovalEndpoints ~:960). Used WITH the
            //      work-time worked hours below to compute hasWarning = (worked − allocated) > tol.
            var allocatedByEmployeeDay = new Dictionary<(string, DateOnly), decimal>();
            await using (var cmd = new NpgsqlCommand(
                """
                SELECT employee_id, date, COALESCE(SUM(hours), 0) AS allocated
                FROM time_entries_projection
                WHERE employee_id = ANY(@ids) AND date >= @start AND date <= @end
                  AND activity_type = 'NORMAL' AND task_id IS NOT NULL
                  AND superseded_by_outbox_id IS NULL
                GROUP BY employee_id, date
                """, conn))
            {
                cmd.Parameters.AddWithValue("ids", employeeIds);
                cmd.Parameters.AddWithValue("start", monthStart);
                cmd.Parameters.AddWithValue("end", monthEnd);
                await using var reader = await cmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                    allocatedByEmployeeDay[(reader.GetString(0),
                        DateOnly.FromDateTime(reader.GetDateTime(1)))] = reader.GetDecimal(2);
            }

            // (2d) worked(interval hours) per (employee, date) from work_time_projection: a day's
            // clock periods are its only work-time record (ADR-043 D10, D-2.4). Current days only:
            // a cleared day is kept with cleared_by_outbox_id set and counts nothing (addendum A1 D-4).
            var workedByEmployeeDay = new Dictionary<(string, DateOnly), decimal>();
            await using (var cmd = new NpgsqlCommand(
                """
                SELECT employee_id, date, intervals
                FROM work_time_projection
                WHERE employee_id = ANY(@ids) AND date >= @start AND date <= @end
                  AND cleared_by_outbox_id IS NULL
                """, conn))
            {
                cmd.Parameters.AddWithValue("ids", employeeIds);
                cmd.Parameters.AddWithValue("start", monthStart);
                cmd.Parameters.AddWithValue("end", monthEnd);
                await using var reader = await cmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                {
                    var empId = reader.GetString(0);
                    var date = DateOnly.FromDateTime(reader.GetDateTime(1));
                    var intervals = WorkTimeProjectionRepository.ReadIntervals(reader.GetString(2));
                    var worked = WorkClock.StoredDayHours(loggerFactory, empId, date, intervals);
                    var key = (empId, date);
                    workedByEmployeeDay[key] = workedByEmployeeDay.TryGetValue(key, out var ex) ? ex + worked : worked;
                }
            }

            // (2e) ferieUsed/ferieTotal = entitlement_balances VACATION used/total_quota for the
            //      ferieår of the requested month (ADR-032 ferieår-correct — NOT vacationDaysUsed).
            var ferieByEmployee = new Dictionary<string, (decimal Used, decimal Total)>(StringComparer.Ordinal);
            await using (var cmd = new NpgsqlCommand(
                """
                SELECT employee_id, used, total_quota
                FROM entitlement_balances
                WHERE employee_id = ANY(@ids) AND entitlement_type = 'VACATION' AND entitlement_year = @vacYear
                """, conn))
            {
                cmd.Parameters.AddWithValue("ids", employeeIds);
                cmd.Parameters.AddWithValue("vacYear", vacationYear);
                await using var reader = await cmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                    ferieByEmployee[reader.GetString(0)] = (reader.GetDecimal(1), reader.GetDecimal(2));
            }

            // (2f) flex = each roster employee's latest RECORDED closing and its month — S146 /
            //      TASK-14607 (refinement C5, AC-C9). ONE bounded, set-based read of the Payroll-owned
            //      flex ledger (payroll_export_records rows carrying balances; READ-ONLY cross-context,
            //      ADR-034 D4, the same contract as (2g2) below) on this request's connection: the
            //      newest ledger record per employee, raw records (no balances) ignored. The SAME query
            //      serves /summary and the year-overview tile, so a leader's row and the employee's own
            //      screen can never pick a different "latest" month. An employee with no ledger record
            //      is absent from the map ⇒ "none" below, never a made-up 0. Before S146 this read the
            //      latest flex-balance event per stream, which nothing ever wrote, so every row read 0.
            //      The same row also carries that month's recorded flex outcome (the cap state and the
            //      hours removed at the cap, the exits, the minus-cap breach, the daily excess; S150
            //      TASK-15054), with no further statement.
            //
            //      Read for every roster employee; the OQ-5 withholding happens at row assembly (3),
            //      server-side, exactly like the other withheld figures, the outcome included.
            var recordedFlexByEmployee = await FlexLedgerReadRepository
                .GetLatestClosingsAsync(conn, employeeIds, ct);

            // (2g) awayToday = an absence covering TODAY. PER-EMPLOYEE FAULT-ISOLATED: a failure of
            //      THIS read degrades EVERY row's awayToday to false (never a whole-table 500); a
            //      successful read populates the set and a missing employee is simply false. The savepoint
            //      keeps the failure to this read: without it PostgreSQL refuses every later statement of
            //      the snapshot transaction.
            var awayTodaySet = new HashSet<string>(StringComparer.Ordinal);
            var awayTodayAvailable = true;
            const string awayTodaySavepoint = "away_today";
            await snapshot.SaveAsync(awayTodaySavepoint, ct);
            try
            {
                await using var cmd = new NpgsqlCommand(
                    """
                    SELECT DISTINCT employee_id
                    FROM absences_projection
                    WHERE employee_id = ANY(@ids) AND date = @today
                      AND superseded_by_outbox_id IS NULL
                    """, conn);
                cmd.Parameters.AddWithValue("ids", employeeIds);
                cmd.Parameters.AddWithValue("today", today);
                await using var reader = await cmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                    awayTodaySet.Add(reader.GetString(0));
            }
            catch (Exception)
            {
                // Fault-isolated: the awayToday signal is best-effort. Degrade the flag to false for
                // ALL rows rather than failing the whole team-overview load.
                awayTodayAvailable = false;
                awayTodaySet.Clear();
                await snapshot.RollbackAsync(awayTodaySavepoint, ct);
            }

            // (2g2) payrollExported = the employee has a payroll_export_records row for (year, month).
            //       S90/TASK-9005 — a READ-ONLY cross-context lookup of the Payroll-owned lock table
            //       (ADR-034: the Backend reads this, NEVER writes it). The row's EXISTENCE per
            //       (employee_id, year, month) == "sent to lønkørsel" → the FE hides Genåbn for these
            //       rows (the month is corrections-only post-export). ONE batched set-based read over
            //       the team's employee-ids (the same shape as the reads above), NOT a per-row query.
            var payrollExportedByEmployee = new Dictionary<string, DateTime>(StringComparer.Ordinal);
            await using (var cmd = new NpgsqlCommand(
                """
                SELECT employee_id, exported_at
                FROM payroll_export_records
                WHERE employee_id = ANY(@ids) AND year = @year AND month = @month
                """, conn))
            {
                cmd.Parameters.AddWithValue("ids", employeeIds);
                cmd.Parameters.AddWithValue("year", year);
                cmd.Parameters.AddWithValue("month", month);
                await using var reader = await cmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                    payrollExportedByEmployee[reader.GetString(0)] = reader.GetDateTime(1);
            }

            // (2h) normExpected = over the month's days d, the sum of MonthNorm.ForDay(d, W_d, f_d), the function the
            //      Rule Engine settles flex with (ADR-043 D1, QUAL-226), each day rounded by the per-day helper
            //      (ADR-002 S145 amendment), a weekday søgnehelligdag 0: W_d the weekly norm the dated lookup gives
            //      for d with d's own dated record (agreement, position, organisation; the position override and the
            //      local profile included) at d's OK version, f_d that record's own part-time fraction (S150 W2d-3).
            //      The same function as /summary (DailyNormCalculator.ComputeMonthNormAsync), so the two screens
            //      agree, and with payroll on every day of employment that a record covers. Outside the employment
            //      window they can differ (S150 R-5a-142; QUAL-226's residual): a day no record covers, before a
            //      mid-month hire, uses the month-end record and the month-end fraction (2h1), a stand-in; and after
            //      an exit a record can still cover a day, whose norm counts here while payroll skips the day as not
            //      employed, because hiding it would reveal the exit day, an employment date (ADR-040 D7; W2d-14). No
            //      record at month end uses the row's agreement (the period's, else the users row's), central only,
            //      and f = 1.0 (N-2). Set-based over the roster: the records in three reads (2h2), each configuration
            //      once per stretch shared by every row (N-3). A lookup refusal fails the whole response through the
            //      Backend's one mapping (B4): never a compiled value or a floor.

            // (2h1) Each roster employee's part-time fraction at MONTH END (the dated profile, the same
            //       as-of /summary uses). It is only the stand-in for a day no dated record covers (2h):
            //       every day a record covers uses that record's own fraction (W2d-3). PER-ROSTER
            //       FAULT-ISOLATED, the awayToday idiom (2g): a failure of THIS read degrades only the
            //       days no record covers to fraction 1.0 (the full-time norm), on every row, and is
            //       logged, never a whole-table 500. A successful read with no covering row for an
            //       employee is the same graceful 1.0 as /summary's `?? 1.0m` (ADR-023 D3). The one
            //       thing NOT swallowed is the request's own cancellation: a client that has gone away
            //       gets no degraded answer to discard.
            IReadOnlyDictionary<string, decimal> fractionByEmployee;
            try
            {
                fractionByEmployee = await partTimeFractionReader.GetFractionsAtAsync(employeeIds, monthEnd, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                const string teamOverviewLogCategory = "StatsTid.Backend.Api.Endpoints.ApprovalEndpoints.TeamOverview";
                loggerFactory.CreateLogger(teamOverviewLogCategory).LogWarning(
                    ex,
                    "Team overview {Year}-{Month}: the part-time fraction read failed for {RosterCount} roster employees; " +
                    "normExpected falls back to fraction 1.0 (the full-time norm) on the days no dated record covers.",
                    year, month, employeeIds.Length);
                fractionByEmployee = new Dictionary<string, decimal>(StringComparer.Ordinal);
            }

            // (2h2) Each roster employee's dated records over the month, read once (employee_profiles,
            //       user_agreement_codes, user_organisations; set-based on this connection). A profile day
            //       without its agreement-code or organisation row counts as a day no record covers (ADR-023 D3:
            //       this screen renders).
            var datedRecords = await DatedRecordTimeline.ReadAsync(conn, employeeIds, monthStart, monthEnd, ct);
            await snapshot.CommitAsync(ct);

            // (3) Assemble one row per roster employee.
            var employees = new List<TeamOverviewEmployeeRow>(roster.Count);
            foreach (var r in roster)
            {
                var period = periodByEmployee.GetValueOrDefault(r.EmployeeId);
                var status = period?.Status ?? "DRAFT";
                var agreement = period?.AgreementCode ?? r.UsersAgreementCode;

                // decisionAt is NEUTRAL: rejects write approved_at too (no stored rejectedAt), so
                // status disambiguates approve vs reject. Only surfaced for APPROVED/REJECTED rows.
                DateTime? decisionAt = status is "APPROVED" or "REJECTED" ? period?.ApprovedAt : null;
                var rejectionReason = status == "REJECTED" ? period?.RejectionReason : null;

                // The employee's own norm, each day at its own record's fraction (S150 W2d-3); the month-end
                // fraction (2h1; 1.0 when that read found no covering profile row or failed) only on a day no
                // record covers. The row's agreement (the period's, else the users row's) is used only on a
                // month with no record at its end (N-2).
                var partTimeFraction = fractionByEmployee.TryGetValue(r.EmployeeId, out var fraction) ? fraction : 1.0m;
                var normExpected = await dailyNormCalculator.ComputeMonthNormAsync(
                    day => datedRecords.On(r.EmployeeId, day).Record,
                    monthStart, monthEnd, partTimeFraction, agreement, ct);

                // S124 / TASK-12402 — the manager-visibility rule. `submittedToManager` is keyed on
                // STATUS, not on `r.PeriodId`: a REAL DRAFT period row (created-but-not-submitted, or
                // one that came back to DRAFT) must be blanked exactly like the synthetic zero-period
                // row. Keying on periodId would blank only the synthetic case and leak the real one.
                //
                // ── S127 / TASK-12703 — AMENDING THE S124 REJECTED RULING (owner ruling R1) ──
                // S124 decided the opposite of what this code now does, and its reasoning was written
                // here verbatim:
                //
                //     "REJECTED counts as submitted: the employee DID send it, the leader decided on
                //      these very numbers, and hiding them afterwards would erase the basis of that
                //      decision."
                //
                // That is answered, not deleted. The answer is that a REJECTED month is not a decided
                // month — it is one the employee is actively editing again. The Skema save, the one
                // registration writer, accepts writes into a REJECTED period (only EMPLOYEE_APPROVED and
                // APPROVED lock the grid), so the figures a manager reads off a rejected row are NOT "these
                // very numbers" the decision was taken on; they are whatever the employee has typed since.
                // Showing them presents in-progress work as if it were a submission, which is exactly
                // what ruling R1 forbids ("a manager never sees a month the employee could not
                // certify"). The BASIS of the decision is preserved by what stays visible on the row —
                // the row still carries Status, SubmittedAt, DecisionAt and RejectionReason (see the
                // TeamOverviewEmployeeRow construction below, where only the five month-derived
                // figures are gated on `submittedToManager`) — and by the audit trail, which is the
                // durable record of what was decided. What is withheld is only the live,
                // still-moving month figures.
                //
                // Scope of the reversal (S127 ruling R5, PARTIALLY superseded by S128): this
                // predicate originally governed TWO display surfaces — this row and the Skema leader
                // tier (the `leaderTierRead` gate, SkemaEndpoints, located by symbol). S128/TASK-12804
                // then lifted the tiering into ApprovalReadTier and gated THREE of the sibling reads
                // (allocation-breakdown, compliance/period, balance/summary) with the same predicate —
                // leader-tier 403 on non-submitted months. The REMAINING siblings (raw time entries,
                // absences, balance year-overview/series, compensatory-rest, the overtime reads)
                // still have NO period-status gate; that remainder is RECORDED in RES-002 with the
                // corrected census (9 reads there; 8 since S146 / TASK-14607 deleted GET
                // /api/flex-balance). Since S146 the year overview's flex tile carries the real latest
                // recorded closing, under that same RES-002 posture. Describe enforcement as PARTIAL.
                var submittedToManager = ApprovalVisibility.IsSubmittedToManager(status);

                var normRegistered = registeredByEmployee.GetValueOrDefault(r.EmployeeId, 0m);
                var overtime = Math.Max(0m, normRegistered - normExpected);

                var (ferieUsed, ferieTotal) = ferieByEmployee.GetValueOrDefault(r.EmployeeId, (0m, 0m));
                // S146 / TASK-14607 (owner ruling OQ-5) — the flex column. An unsubmitted month keeps
                // it WITHHELD (the `submittedToManager ? … : null` gate at the row below, unchanged);
                // a submitted month shows the latest recorded closing with its month, or "none" when
                // nothing is recorded. The state is computed from the SAME two inputs as the gated
                // balance, month and outcome (submittedToManager, recordedFlex), so the four members
                // agree.
                var recordedFlex = recordedFlexByEmployee.GetValueOrDefault(r.EmployeeId);
                var flexBalanceState = !submittedToManager
                    ? TeamOverviewFlexBalanceState.Withheld
                    : recordedFlex is null
                        ? TeamOverviewFlexBalanceState.None
                        : TeamOverviewFlexBalanceState.Recorded;
                var awayToday = awayTodayAvailable && awayTodaySet.Contains(r.EmployeeId);

                // payrollExported = the month is sent to lønkørsel (a payroll_export_records row
                // exists for this employee + (year, month)). The FE gates the reopen control on this.
                var payrollExported = payrollExportedByEmployee.TryGetValue(r.EmployeeId, out var exportedAt);

                // hasWarning = the cheap allocation-imbalance warning (ANY day in the month is
                // imbalanced by the shared per-day predicate). Mirrors the allocation arm of the send
                // gate SYMMETRICALLY — both under- AND over-allocation are un-sendable (S87 Step-7a) —
                // and since S127/TASK-12705 that is no longer a claim about two copies agreeing: the
                // verdict comes from AllocationBalance.Evaluate, the same call the gate makes. NO
                // rule-engine / compliance call. A named P1 narrowing: it does NOT mirror the
                // coverage/uncovered-days arm, so false ≠ sendable.
                //
                // The day-set construction stays local and stays SHAPED FOR THIS SURFACE: the two
                // dictionaries are keyed by (employeeId, date) because they were batched across the
                // whole roster in one query, so the cheap probe is to walk the month's ~31 days and
                // look each candidate up. Asking a shared helper for "the days either map mentions for
                // this employee" would mean scanning the roster-wide key set once per employee.
                var hasWarning = false;
                var daysWithEither = new HashSet<DateOnly>();
                for (var d = monthStart; d <= monthEnd; d = d.AddDays(1))
                {
                    if (workedByEmployeeDay.ContainsKey((r.EmployeeId, d)) ||
                        allocatedByEmployeeDay.ContainsKey((r.EmployeeId, d)))
                        daysWithEither.Add(d);
                }
                foreach (var d in daysWithEither)
                {
                    var day = AllocationBalance.Evaluate(
                        workedByEmployeeDay.GetValueOrDefault((r.EmployeeId, d), 0m),
                        allocatedByEmployeeDay.GetValueOrDefault((r.EmployeeId, d), 0m));
                    if (day.IsImbalanced)
                    {
                        hasWarning = true;
                        break;
                    }
                }

                // S116 / TASK-11600 — named record (the handler-assembled Teamoversigt row; 18 fields
                // until S146 / TASK-14607 added flexBalanceMonth and flexBalanceState, 21 since S150 /
                // TASK-15054 added flexOutcome).
                employees.Add(new TeamOverviewEmployeeRow(
                    PeriodId: period?.PeriodId,
                    PeriodVersion: period?.Version,
                    EmployeeId: r.EmployeeId,
                    DisplayName: r.DisplayName,
                    Agreement: agreement,
                    Status: status,
                    SubmittedAt: period?.SubmittedAt,
                    DecisionAt: decisionAt,
                    RejectionReason: rejectionReason,
                    NormExpected: normExpected,
                    // The five month-derived fields are withheld unless the employee actually sent
                    // the period. Withheld SERVER-side, so the value never reaches the client at all —
                    // blanking in the view would leave it readable in the network response, which is
                    // presentation, not access control.
                    NormRegistered: submittedToManager ? normRegistered : null,
                    // OQ-5: withheld on an unsubmitted month; on a submitted one, null only when no
                    // month is recorded. flexBalanceState names which null it is.
                    FlexBalance: submittedToManager ? recordedFlex?.ClosingBalance : null,
                    FlexBalanceMonth: submittedToManager ? recordedFlex?.MonthLabel : null,
                    FlexBalanceState: flexBalanceState,
                    Overtime: submittedToManager ? overtime : null,
                    FerieUsed: submittedToManager ? ferieUsed : null,
                    FerieTotal: ferieTotal,
                    AwayToday: awayToday,
                    HasWarning: submittedToManager ? hasWarning : null,
                    PayrollExported: payrollExported,
                    PayrollExportedAt: payrollExported ? exportedAt : (DateTime?)null,
                    // OQ-5: withheld exactly as FlexBalance, from the same two inputs, so it is set
                    // exactly when flexBalanceState is "recorded".
                    FlexOutcome: submittedToManager && recordedFlex is not null
                        ? BalanceEndpoints.FlexOutcomeOf(recordedFlex)
                        : null));
            }

            return Results.Ok(new TeamOverviewResponse(employees));
        }).RequireAuthorization("LeaderOrAbove")
        .Produces<TeamOverviewResponse>(StatusCodes.Status200OK); // S116 / TASK-11600

        // ── S88-8801 — Allocation breakdown (the leder-oversigt expandable detail's Fordeling) ──
        //
        // GET /api/approval/{employeeId}/allocation-breakdown?year=&month= (LeaderOrAbove). The
        // per-employee project-allocation slice the team-overview detail row lazy-fetches on expand.
        // AUTH (B1/B2 predicate): designated-approver-scoped via DesignatedApproverAuthorizer
        // .IsEffectiveDesignatedApproverAsync(actorId, employeeId, today) — the SAME predicate the S87
        // team-overview roster filters through (ApprovalPeriodRepository:432), so breakdown-authorized
        // == roster: no 403 on a row the leader can see, and no org-scope leak (NOT ValidateEmployeeAccessAsync).
        //
        // The figures REPLICATE the S87 aggregate's per-(employee,day) worked/allocated maps for THIS
        // employee (a per-employee slice of :910-957) so the result is PROVABLY identical to the row:
        //   hasAllocationImbalance — the AUTHORITATIVE per-day ANY check: iterate the days with either
        //     worked or allocated and ask AllocationBalance.Evaluate — the SAME call the aggregate's
        //     hasWarning loop and the send gate make (S127/TASK-12705; before that it was a third
        //     hand-copy of the expression, held to the other two by this comment alone).
        //     It MUST NOT be derived from the under/over sums — summing sub-tolerance daily deltas could
        //     trip a sum past tol where the per-day ANY check (and thus the table chip) would not.
        //   underAllocated / overAllocated — DISPLAY-only directional sums over the per-rounded-day deltas.
        //   allocations[] — month-sum NORMAL+non-null-TaskId hours grouped by TaskId (a display aid,
        //     sums to allocated).
        app.MapGet("/api/approval/{employeeId}/allocation-breakdown", async (
            string employeeId,
            [FromQuery] int year,
            [FromQuery] int month,
            DesignatedApproverAuthorizer designatedAuthorizer,
            DbConnectionFactory connectionFactory,
            // S128 / TASK-12804 (RES-002) — the leader-tier month gate's two collaborators: the
            // tier classification (ApprovalReadTier) and the period resolution for this month.
            OrgScopeValidator scopeValidator,
            ApprovalPeriodRepository approvalRepo,
            ILoggerFactory loggerFactory,
            // S140 / TASK-14001 — the server-"today" seam (TimeProvider.System in production).
            TimeProvider timeProvider,
            HttpContext context,
            CancellationToken ct) =>
        {
            if (year < 2020 || year > 2100)
                return Results.BadRequest(new { error = "Invalid year. Must be between 2020 and 2100." });
            if (month < 1 || month > 12)
                return Results.BadRequest(new { error = "Invalid month. Must be between 1 and 12." });

            var actor = context.GetActorContext();
            if (string.IsNullOrEmpty(actor.ActorId))
                return Results.Json(new { error = "Access denied", reason = "No actor identity" }, statusCode: 403);

            // AUTH (B1): the designated-approver edge OR the S105 / ADR-038 D4 secondary-unit-leader path
            // — exactly the centralized predicate the team-overview roster filters through, so a row the
            // leader can see (incl. a unit-led member) is always breakdown-authorized (no org-scope leak).
            // S140 / TASK-14001: the request's one business date, off the injected TimeProvider seam.
            // S142 / TASK-14203: the COPENHAGEN calendar day — this predicate is the SAME one the
            // team-overview roster filters through, so both must name the same day or a leader could
            // see a row here they are then denied on (or vice versa) after Danish midnight.
            var today = CopenhagenBusinessDate.Today(timeProvider);
            var authorized = await designatedAuthorizer.IsEffectiveApproverOrUnitLeaderAsync(
                actor.ActorId!, employeeId, asOf: today, ct: ct);
            if (!authorized)
                return Results.Json(new { error = "Access denied" }, statusCode: 403);

            var monthStart = new DateOnly(year, month, 1);
            var monthEnd = new DateOnly(year, month, DateTime.DaysInMonth(year, month));

            // ── S128 / TASK-12804 (RES-002) — THE LEADER MONTH GATE on this sibling read ────────
            // The manager-visibility rule (a manager sees NOTHING of a month the employee has not
            // sent — S124/TASK-12402, re-affirmed S127/R1 for REJECTED) was enforced at the two
            // display surfaces only; this endpoint served the same figures to the same leader-tier
            // actors ungated (the R5 hole ApprovalVisibility's remarks documented as open). Closed
            // here per S128 owner rulings: R1 TIERED (self / HR-or-above exempt; the shared
            // ApprovalReadTier classification — self cannot actually reach this population, which
            // has no self branch), R5 NARROW-ONLY (the edge-only population above is untouched;
            // this gate only SUBTRACTS within it), R6 = 403 (the Skema month-GET precedent shape,
            // one shared construction site). Fail-closed: no period row ⇒ withheld.
            // The period is read for every caller, in the same database snapshot as the hours below: they are
            // the hours of the version shown, and never those of a month taken back meanwhile (QUAL-309).
            var leaderTierRead = await ApprovalReadTier.IsLeaderTierReadAsync(scopeValidator, actor, employeeId, ct);
            await using var conn = connectionFactory.Create();
            await conn.OpenAsync(ct);
            await using var snapshot = await BeginReadSnapshotAsync(conn, ct);
            var period = await approvalRepo.GetByEmployeeAndPeriodAsync(
                conn, snapshot, employeeId, monthStart, monthEnd, ct);
            if (leaderTierRead && !ApprovalVisibility.IsSubmittedToManager(period?.Status))
                return ApprovalReadTier.MonthNotSubmittedForbidden();

            // (a) allocated(NORMAL + non-null TaskId) hours per DAY for this employee — same SQL as the
            //     aggregate's per-(employee,day) allocation read (:914-930), filtered to this employee.
            var allocatedByDay = new Dictionary<DateOnly, decimal>();
            await using (var cmd = new NpgsqlCommand(
                """
                SELECT date, COALESCE(SUM(hours), 0) AS allocated
                FROM time_entries_projection
                WHERE employee_id = @id AND date >= @start AND date <= @end
                  AND activity_type = 'NORMAL' AND task_id IS NOT NULL
                  AND superseded_by_outbox_id IS NULL
                GROUP BY date
                """, conn))
            {
                cmd.Parameters.AddWithValue("id", employeeId);
                cmd.Parameters.AddWithValue("start", monthStart);
                cmd.Parameters.AddWithValue("end", monthEnd);
                await using var reader = await cmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                    allocatedByDay[DateOnly.FromDateTime(reader.GetDateTime(0))] = reader.GetDecimal(1);
            }

            // (b) worked(interval hours) per DAY from work_time_projection — the same read as the team
            // overview's (2d): a day's clock periods are its only work-time record (ADR-043 D10, D-2.4),
            // current days only (a cleared day counts nothing, addendum A1 D-4).
            var workedByDay = new Dictionary<DateOnly, decimal>();
            await using (var cmd = new NpgsqlCommand(
                """
                SELECT date, intervals
                FROM work_time_projection
                WHERE employee_id = @id AND date >= @start AND date <= @end
                  AND cleared_by_outbox_id IS NULL
                """, conn))
            {
                cmd.Parameters.AddWithValue("id", employeeId);
                cmd.Parameters.AddWithValue("start", monthStart);
                cmd.Parameters.AddWithValue("end", monthEnd);
                await using var reader = await cmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                {
                    var date = DateOnly.FromDateTime(reader.GetDateTime(0));
                    var intervals = WorkTimeProjectionRepository.ReadIntervals(reader.GetString(1));
                    WorkClock.LogUnreadable(loggerFactory, employeeId, date, intervals);
                    var workedDay = WorkClock.UnroundedDayHours(intervals.Select(i => (i.Start, i.End)));
                    workedByDay[date] = workedByDay.TryGetValue(date, out var ex) ? ex + workedDay : workedDay;
                }
            }

            // (c) allocations[] — month-sum NORMAL+non-null-TaskId hours grouped by TaskId (display bars;
            //     sums to allocated). Stable order by taskId for deterministic rendering.
            var allocations = new List<AllocationBreakdownItem>();
            await using (var cmd = new NpgsqlCommand(
                """
                SELECT task_id, COALESCE(SUM(hours), 0) AS hours
                FROM time_entries_projection
                WHERE employee_id = @id AND date >= @start AND date <= @end
                  AND activity_type = 'NORMAL' AND task_id IS NOT NULL
                  AND superseded_by_outbox_id IS NULL
                GROUP BY task_id
                ORDER BY task_id
                """, conn))
            {
                cmd.Parameters.AddWithValue("id", employeeId);
                cmd.Parameters.AddWithValue("start", monthStart);
                cmd.Parameters.AddWithValue("end", monthEnd);
                await using var reader = await cmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                    allocations.Add(new AllocationBreakdownItem(TaskId: reader.GetString(0), Hours: reader.GetDecimal(1)));
            }

            // (d) The month totals + the per-day directional sums + the AUTHORITATIVE per-day ANY check.
            //
            // ⚠ The two month totals are reported RAW — summed before any rounding — and TASK-12700's
            // characterization baseline PINS them that way (case C5 is the only row where raw and
            // rounded diverge). Rounding happens per day, inside the comparison below, and must stay
            // there: routing these two sums through the shared per-day predicate would change the wire
            // response and turn that baseline red.
            var worked = workedByDay.Values.Sum();
            var allocated = allocatedByDay.Values.Sum();

            var daysWithEither = new HashSet<DateOnly>();
            foreach (var d in workedByDay.Keys) daysWithEither.Add(d);
            foreach (var d in allocatedByDay.Keys) daysWithEither.Add(d);

            decimal underAllocated = 0m;
            decimal overAllocated = 0m;
            var hasAllocationImbalance = false;
            foreach (var d in daysWithEither)
            {
                // AUTHORITATIVE imbalance = the SAME per-day call the table hasWarning and the send
                // gate make (both directions). NOT derived from the summed under/over (B1 drift) —
                // which is why the directional sums are taken from the SAME evaluated day rather than
                // recomputed: one rounding, one verdict, three figures.
                var day = AllocationBalance.Evaluate(
                    workedByDay.GetValueOrDefault(d, 0m),
                    allocatedByDay.GetValueOrDefault(d, 0m));
                underAllocated += day.UnderAllocated;
                overAllocated += day.OverAllocated;
                if (day.IsImbalanced)
                    hasAllocationImbalance = true;
            }

            // S116 / TASK-11600 — named record (BYTE-IDENTICAL wire JSON).
            return Results.Ok(new AllocationBreakdownResponse(
                Allocations: allocations,
                Worked: worked,
                Allocated: allocated,
                UnderAllocated: Math.Round(underAllocated, 2),
                OverAllocated: Math.Round(overAllocated, 2),
                HasAllocationImbalance: hasAllocationImbalance,
                PeriodVersion: period?.Version));
        }).RequireAuthorization("LeaderOrAbove")
        .Produces<AllocationBreakdownResponse>(StatusCodes.Status200OK) // S116 / TASK-11600
        .Produces(StatusCodes.Status403Forbidden); // S128 / TASK-12804 — the leader-tier month gate

        // ── Get Employee Periods ──

        app.MapGet("/api/approval/{employeeId}", async (
            string employeeId,
            ApprovalPeriodRepository approvalRepo,
            OrgScopeValidator scopeValidator,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // Employee: only own periods
            if (actor.ActorRole == StatsTidRoles.Employee && employeeId != actor.ActorId)
                return Results.Json(new { error = "Access denied", reason = "Employee can only view own periods" }, statusCode: 403);

            // Higher roles: validate scope covers the employee
            if (actor.ActorRole != StatsTidRoles.Employee)
            {
                var (allowed, reason) = await scopeValidator.ValidateEmployeeAccessAsync(actor, employeeId, ct);
                if (!allowed)
                    return Results.Json(new { error = "Access denied", reason }, statusCode: 403);
            }

            var periods = await approvalRepo.GetByEmployeeAsync(employeeId, ct);

            // S116 / TASK-11600 — named record (BYTE-IDENTICAL wire JSON; the WIDER 15-field
            // per-employee period row — deliberately NOT the shared pending/by-month element).
            var result = periods.Select(p => new EmployeePeriodItem(
                PeriodId: p.PeriodId,
                EmployeeId: p.EmployeeId,
                OrgId: p.OrgId,
                PeriodStart: p.PeriodStart,
                PeriodEnd: p.PeriodEnd,
                PeriodType: p.PeriodType,
                Status: p.Status,
                AgreementCode: p.AgreementCode,
                OkVersion: p.OkVersion,
                SubmittedAt: p.SubmittedAt,
                ApprovedBy: p.ApprovedBy,
                ApprovedAt: p.ApprovedAt,
                RejectionReason: p.RejectionReason,
                CreatedAt: p.CreatedAt,
                Version: p.Version)).ToList();

            return Results.Ok(result);
        }).RequireAuthorization("EmployeeOrAbove")
        .Produces<IEnumerable<EmployeePeriodItem>>(StatusCodes.Status200OK); // S116 / TASK-11600 — a BARE ARRAY

        // ── Employee Approve Period — the BY-ID send adapter (S127 / TASK-12703) ──
        //
        // The SECOND adapter over the same command, not a second implementation. Its only job is to
        // turn a period_id into the (employeeId, monthStart, monthEnd) triple the command is keyed on,
        // and to refuse ranges the command cannot honestly represent.
        //
        // Its caller is the re-send button on *Mine perioder*, which renders on DRAFT or REJECTED
        // (MyPeriods.tsx:324) — SUBMITTED rows reach it too, because a legacy row's only route to the
        // certified state is through this command (§3.2).
        app.MapPost("/api/approval/{periodId}/employee-approve", async (
            Guid periodId,
            ApprovalPeriodRepository approvalRepo,
            UserRepository userRepo,
            UserAgreementCodeRepository userAgreementCodeRepo,
            OrgScopeValidator scopeValidator,
            DbConnectionFactory connectionFactory,
            TimeEntryProjectionRepository timeEntryRepo,
            AbsenceProjectionRepository absenceRepo,
            WorkTimeProjectionRepository workTimeRepo,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<PeriodEmployeeApproved> auditMapper,
            AuditProjectionRepository auditRepo,
            // S147 / TASK-14710 — see the /send adapter: the command's departed-subject floor.
            TimeProvider timeProvider,
            ILoggerFactory loggerFactory,
            // See the /send adapter: the coverage step's customary days.
            IEmploymentProfileResolver profileResolver,
            CustomOfTheDay customOfTheDay,
            DailyNormCalculator dailyNormCalculator,
            HttpContext context,
            CancellationToken ct) =>
        {
            // (1) THE ADAPTER PRE-READ. /send carries employeeId in the body; this route carries only
            //     a period_id, so it must read the row to learn (a) the employee — the ADVISORY LOCK
            //     KEY, which must be known BEFORE the lock is taken — and (b) the range, for the
            //     whole-month guard below.
            //
            //     This read is deliberately OUTSIDE the lock and needs NO drift guard, and that is a
            //     property of the schema rather than an assumption: employee_id, period_start and
            //     period_end are written ONLY by an INSERT. No production UPDATE touches them —
            //     BuildUpdateStatusCommand's status switch writes status/timestamps/decision fields,
            //     StampSendAsync writes the send stamp + the three resolved dimensions, and
            //     UpdateDeadlinesAsync writes the two deadlines. There is no production DELETE at all.
            //     So the triple this read yields cannot go stale, and the AUTHORITATIVE read of
            //     everything that CAN change (status, and the row's existence) happens inside the lock
            //     in the shared command.
            var period = await approvalRepo.GetByIdAsync(periodId, ct);
            if (period is null)
                return Results.NotFound(new { error = "Period not found" });

            // (1b) THE WHOLE-MONTH GUARD (defect 3, transition path). Exact-tuple uniqueness
            //      (init.sql:892) lets a canonical full-month row and an overlapping partial row
            //      coexist, and the manager's overlap join takes ORDER BY ap.period_start DESC
            //      (ApprovalPeriodRepository.cs:493-495) — so a partial row that transitioned would
            //      be what the manager sees for the whole month.
            //
            //      A BOUNDARY check, deliberately NOT a period_type check: a WEEKLY row that happens
            //      to span an exact calendar month is ACCEPTED. Checking the type instead would make
            //      every legacy WEEKLY row permanently unsendable, which is a different decision with
            //      its own migration cost (refinement AC-10).
            //
            //      This guard runs BEFORE the command's role floor, because it is part of resolving
            //      the period rather than of deciding it. The body therefore echoes NO period data:
            //      the 404 above is pre-existing pre-authorization disclosure, and there is no reason
            //      to widen it. The only caller already holds the row it is sending.
            if (!IsWholeCalendarMonth(period.PeriodStart, period.PeriodEnd))
                return Results.Conflict(new
                {
                    error = "Cannot send a period that is not a whole calendar month.",
                    kind = "not-whole-month",
                });

            return await ExecuteSendAsync(
                context.GetActorContext(), context.Response, period.EmployeeId, period.PeriodStart, period.PeriodEnd,
                new SendCommandServices(
                    approvalRepo, userRepo, userAgreementCodeRepo, scopeValidator, connectionFactory,
                    timeEntryRepo, absenceRepo, workTimeRepo, outbox, auditMapper, auditRepo,
                    timeProvider, loggerFactory, profileResolver, customOfTheDay, dailyNormCalculator),
                ct);
        }).RequireAuthorization("EmployeeOrAbove")
        .Produces<PeriodActionResponse>(StatusCodes.Status200OK); // S116 / TASK-11600

        // ── Reopen Period ──

        app.MapPost("/api/approval/{periodId}/reopen", async (
            Guid periodId,
            ReopenPeriodRequest request,
            ApprovalPeriodRepository approvalRepo,
            ReportingLineRepository reportingLineRepo,
            DesignatedApproverAuthorizer designatedAuthorizer,
            OrgScopeValidator scopeValidator,
            DbConnectionFactory connectionFactory,
            IOutboxEnqueue outbox,
            IAuditProjectionMapper<PeriodReopened> auditMapper,
            AuditProjectionRepository auditRepo,
            UserRepository userRepo,
            // S147 / TASK-14713 (R-15) — the leader arm's employed-month bound reads the window.
            IEmploymentWindowResolver windowResolver,
            ILoggerFactory loggerFactory,
            // S140 / TASK-14001 — the server-"today" seam (TimeProvider.System in production).
            TimeProvider timeProvider,
            HttpContext context,
            CancellationToken ct) =>
        // S78 R1 — bounded drift-retry wrapper. The LEADER arm takes the advisory + in-tx edge re-eval;
        // the EMPLOYEE arm takes NO advisory (it carries no designated-edge authority — a self-action),
        // but BOTH arms get the R2 conditional UPDATE. The tree lock (since S147 / TASK-14713 the
        // terminated-inclusive AcquireTreeLockForEmployeeIncludingTerminatedAsync) only runs on the
        // Leader arm, so the drift-retry only ever fires for the Leader arm.
        await TreeRootDriftRetry.RunAsync(async () =>
        {
            // The version of the month the caller saw (ADR-019 D2; QUAL-309): judged first when it is
            // missing, and last of all when it is old (StaleVersionRefusal).
            if (!EtagHeaderHelper.TryParseIfMatch(context.Request, out var expectedVersion, out var headerError))
                return Results.Json(new { error = headerError }, statusCode: 428);

            var actor = context.GetActorContext();
            var logger = loggerFactory.CreateLogger(SelfGuardLogCategory);

            // S140 / TASK-14001 (PAT-028) — THE single business-date read for this reopen. Declared
            // at handler scope because BOTH of the Leader arm's authority checks need it (the pre-tx
            // admission gate and the in-lock re-evaluation, which sit in different blocks), and since
            // S147 / TASK-14710 the Employee arm's departed-subject write floor reads it too. It was
            // two separate clock reads before.
            // S142 / TASK-14203 — the COPENHAGEN calendar day, for the reason spelled out on approve.
            var today = CopenhagenBusinessDate.Today(timeProvider);

            var period = await approvalRepo.GetByIdAsync(periodId, ct);
            if (period is null)
                return Results.NotFound(new { error = "Period not found" });

            var isEmployee = actor.ActorRole == StatsTidRoles.Employee;
            // S78 R1: track whether the Leader arm was admitted by org-scope (for the in-tx re-eval and
            // the organisation-drift guard, with the organisation that admission authorised — SEC-062)
            // and the allowed conditional-UPDATE source-state set (R2), which differs per arm.
            var orgScopeAdmittedLeaderArm = false;
            string? orgScopeAuthorisedOrgId = null;
            string? orgScopeReason = null;
            string[] allowedSourceStates;

            if (isEmployee)
            {
                // Employee can only reopen own EMPLOYEE_APPROVED period. The A3 edge-authority
                // OR-branch is DELIBERATELY ABSENT here — granting it to the employee arm would
                // over-grant employees (a designated edge is a MANAGER privilege).
                var (allowed2, reason2) = await scopeValidator.ValidateEmployeeAccessAsync(actor, period.EmployeeId, ct);
                if (!allowed2)
                    return Results.Json(new { error = "Access denied", reason = reason2 }, statusCode: 403);

                // ── S147 / TASK-14710 (QUAL-230 T5a point 3; R-24; OQ-2) — the departed-subject
                // write floor, AFTER the gate above and BEFORE the status check (access before state,
                // the house order). The gate admits an Employee through the validator's own-data
                // branch, which reads no subject, so until now a leaver's still-valid token could
                // reopen their own month; under the 5-day manager grace (deactivation on D+6) it
                // could do so for five more days. The subject read is AFTER the gate and ACTIVE-ONLY
                // by design: during the grace (D+1 .. D+5) the leaver is still active and the floor's
                // end-date arm refuses them; after D+6 no leaver token exists (login is refused from
                // D+1, a token lives 480 minutes). A null read means the subject is not active, i.e.
                // departed, so it is refused (fail-closed; this also covers a manual deactivation with
                // no end date) under the clause the floor itself would pick for a departed subject:
                // the departed-self clause when the actor is the subject (the identity arm wins — S147
                // fix-up 1), else the role arm, since an Employee is below LocalHR. The body follows
                // that clause. The leader arm below is unchanged (R-32: TASK-14703's validator clause).
                var reopenSubject = await userRepo.GetByIdAsync(period.EmployeeId, ct);
                var reopenFloorClause = reopenSubject is null
                    ? (DepartedSubject.IsSelf(actor.ActorId, period.EmployeeId)
                        ? DepartedSubjectWriteFloor.SelfClause
                        : DepartedSubjectWriteFloor.BelowLocalHrClause)
                    : DepartedSubjectWriteFloor.RefusingClause(reopenSubject, actor, today);
                if (reopenFloorClause is not null)
                    return DepartedSubjectWriteFloor.Refusal(
                        loggerFactory, actor, period.EmployeeId, reopenFloorClause,
                        "POST /api/approval/{periodId}/reopen (employee arm)");

                if (period.Status != "EMPLOYEE_APPROVED")
                    return Results.Json(new { error = "Access denied", reason = "Employee can only reopen EMPLOYEE_APPROVED periods" }, statusCode: 403);

                // EMPLOYEE arm: only EMPLOYEE_APPROVED → DRAFT.
                allowedSourceStates = new[] { "EMPLOYEE_APPROVED" };
            }
            else
            {
                // ── RES-003 / SEC-009 — SEGREGATION OF DUTIES on the LEADER-arm reopen ────────────────
                // A leader-tier actor may not reopen a period they themselves own — but ONLY once it is
                // manager-DECIDED (APPROVED). Reopening one's OWN not-yet-manager-approved month
                // (EMPLOYEE_APPROVED → DRAFT) is a legitimate PRE-APPROVAL self-undo (owner ruling
                // OQ-1a): a higher-role (HR/Admin) user filing their own timesheet ALWAYS routes through
                // THIS Leader arm — the employee arm above is gated on the exact "Employee" role label —
                // so blanket-blocking would strand their own self-correction, the same self-undo the
                // employee arm permits. Scope the guard to the APPROVED source state only. (The employee
                // arm is deliberately untouched.)
                if (ApprovalSelfGuard.IsSelf(actor, period) && period.Status == "APPROVED")
                {
                    logger.LogWarning(
                        "SEC-009 self-decision denied: actor {ActorId} on own period {PeriodId} (reopen-of-APPROVED)",
                        actor.ActorId, periodId);
                    return Results.Json(
                        new { error = "Access denied", reason = "self-reopen of an approved period is not permitted (segregation of duties)" },
                        statusCode: 403);
                }

                // Leader+: authorize (S94 / ADR-035 OQ4/OQ5 — the same flat-authority model as
                // approve/reject) via the HR/Admin fallback (floored at LocalHR, bound to the
                // employee's CURRENT Organisation via ValidateEmployeeAccessAsync) OR the effective
                // designated-approver edge at today (S74 / ADR-027 D4 A3). The unfloored
                // leader-by-org-scope branch is RETIRED. This OR-branch lives ONLY in the Leader+ arm.
                //
                // S147 / TASK-14713 (QUAL-230 T5b; OQ-2) — the TERMINATED-INCLUSIVE validator at the
                // same LocalHR floor, for the reason spelled out on approve: from day 6 HR may reopen a
                // switched-off leaver's month (until it is sent to payroll — the export lock below is
                // unchanged); "day 6" is decided by DATE on both this org-scope arm and the edge arm
                // (S147 / TASK-14725 + fix-up 1), whether or not Step A has run; see approve. TASK-14703's
                // departed-self clause runs inside this overload, so a departed HR-tier self reopening
                // their own month is refused there, before the HR gate, as on the active-only call.
                // SEC-062: the sibling also returns the organisation it authorised (as on approve).
                var (allowed2, reason2, authorisedOrgId2) =
                    await scopeValidator.ValidateEmployeeAccessIncludingTerminatedWithOrgAsync(actor, period.EmployeeId, StatsTidRoles.LocalHR, ct);
                orgScopeAdmittedLeaderArm = allowed2;
                orgScopeAuthorisedOrgId = authorisedOrgId2;
                orgScopeReason = reason2;
                if (!allowed2)
                {
                    // S105 / ADR-038 D4 — the edge OR the NEW secondary-unit-leader path (Leader arm
                    // only), at the handler's single date (read above — PAT-028).
                    var hasEdgeOrUnit = await designatedAuthorizer.IsEffectiveApproverOrUnitLeaderAsync(
                        actor.ActorId!, period.EmployeeId, asOf: today, ct: ct);
                    if (!hasEdgeOrUnit)
                        return Results.Json(new { error = "Access denied", reason = reason2 }, statusCode: 403);
                }

                // S147 / TASK-14713 (R-15) — the employed-month bound, AFTER the leader arm's gate and
                // before the status check and the transaction (see EmployedMonthBoundAsync).
                if (await EmployedMonthBoundAsync(
                        userRepo, windowResolver, loggerFactory, actor, period,
                        "POST /api/approval/{periodId}/reopen (leader arm)", ct) is { } reopenBoundRefusal)
                    return reopenBoundRefusal;

                if (period.Status is not ("EMPLOYEE_APPROVED" or "APPROVED"))
                    return Results.Conflict(new { error = $"Cannot reopen period with status {period.Status}. Only EMPLOYEE_APPROVED or APPROVED periods can be reopened." });

                // LEADER arm: EMPLOYEE_APPROVED or APPROVED → DRAFT.
                allowedSourceStates = new[] { "EMPLOYEE_APPROVED", "APPROVED" };
            }

            // Atomic state-change + audit + outbox enqueue (ADR-018 D3).
            await using var conn = connectionFactory.Create();
            await conn.OpenAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

            // S78 R1 — the LEADER arm only: advisory FIRST, then in-tx edge re-eval (the org-scope arm is
            // not re-run; the organisation-drift guard below holds its verdict under the lock, SEC-062).
            // The EMPLOYEE arm carries no designated-edge authority (a self-action gated by
            // ValidateEmployeeAccessAsync), so it takes NEITHER the advisory, the re-eval nor the guard.
            if (!isEmployee)
            {
                // S105 / ADR-038 D4/D8 — advisory order `reporting-org-` → `unit-org-` → row FOR UPDATE
                // (the payroll-export FOR UPDATE below). The NEW `unit-org-` advisory serializes the
                // reopen against a concurrent `UnitLeaderRemoved`/member-move on the employee's unit tree.
                // S147 / TASK-14713 (R-7) — the terminated-inclusive overload (same key, same drift check).
                var empCurrentOrg = await reportingLineRepo.AcquireTreeLockForEmployeeIncludingTerminatedAsync(conn, tx, period.EmployeeId, ct);

                // SEC-062 — the organisation-drift guard, for a leader arm the org-scope check admitted
                // (R3; as on approve): the tree-locked organisation must be the authorised one (null
                // fails closed), else 409. Before the `unit-org-` lock.
                if (orgScopeAdmittedLeaderArm
                    && (orgScopeAuthorisedOrgId is null
                        || !string.Equals(empCurrentOrg, orgScopeAuthorisedOrgId, StringComparison.Ordinal)))
                    return await OrganisationDriftGuard.RefuseAsync(
                        tx, loggerFactory, actor, "POST /api/approval/{periodId}/reopen (leader arm)", ct);

                await UnitRepository.AcquireUnitOrgLockAsync(conn, tx, empCurrentOrg, ct);
                if (!orgScopeAdmittedLeaderArm)
                {
                    // Reuses the request's single date (`today`, read at the top — PAT-028); it was a
                    // second clock read before (S140 / TASK-14001).
                    var stillAuthorized = await designatedAuthorizer.IsEffectiveApproverOrUnitLeaderAsync(
                        actor.ActorId!, period.EmployeeId, asOf: today, ct: ct);
                    if (!stillAuthorized)
                        return Results.Json(new { error = "Access denied", reason = orgScopeReason }, statusCode: 403);
                }
            }

            // ── S90 / TASK-9003 (B2) — the PAYROLL-EXPORT LOCK gate (ADR-034) ──
            // Once a month has been sent to payroll (a payroll_export_records row exists for the period's
            // (employee, year, month)), it can NO LONGER be reopened — corrections only, for ALL roles
            // (OQ-2: no recall, no admin reopen). The check is ADDITIVE and lives INSIDE this tx, AFTER the
            // advisory acquire and BEFORE the conditional UPDATE, so it composes with the existing S78/S83
            // hardening without disturbing it.
            //
            // PLACEMENT (B2 — the export↔reopen TOCTOU race): we DO NOT read the lock at the pre-tx load
            // (:1581). We first take a ROW lock on the approval period (SELECT … FOR UPDATE), which
            // SERIALIZES against the TASK-9002 export tx's own `SELECT … FOR UPDATE` on the same row — so an
            // export commit and a reopen can never interleave on the same period; whichever takes the row
            // lock first wins and the other observes the committed outcome. ONLY THEN do we read
            // payroll_export_records, guaranteeing we see the export's committed lock row (or its absence).
            // The row lock is taken for BOTH arms (the employee arm reaches only EMPLOYEE_APPROVED, which is
            // pre-export, so it will rarely match — but we apply the gate UNIFORMLY: cheap and correct).
            await using (var rowLockCmd = new NpgsqlCommand(
                "SELECT status FROM approval_periods WHERE period_id = @pid FOR UPDATE", conn, tx))
            {
                rowLockCmd.Parameters.AddWithValue("pid", periodId);
                await rowLockCmd.ExecuteScalarAsync(ct);
            }

            // ADR-034 READ-ONLY CROSS-CONTEXT CONTRACT — the Backend READS the Payroll-owned
            // payroll_export_records table to resolve the lock; it must NEVER WRITE it (the Payroll service
            // is the sole writer, TASK-9002). Inlined on the existing (conn, tx) — no Payroll project
            // reference (same DB). The lock key is the period's (employee_id, year, month).
            await using (var lockCmd = new NpgsqlCommand(
                """
                SELECT 1 FROM payroll_export_records
                WHERE employee_id = @emp AND year = @y AND month = @m
                """, conn, tx))
            {
                lockCmd.Parameters.AddWithValue("emp", period.EmployeeId);
                lockCmd.Parameters.AddWithValue("y", period.PeriodStart.Year);
                lockCmd.Parameters.AddWithValue("m", period.PeriodStart.Month);
                var exported = await lockCmd.ExecuteScalarAsync(ct);
                if (exported is not null)
                {
                    // Discriminated 409 (kind="payroll-locked"), distinct from the status-conflict 409
                    // below. Fires for EVERY role (OQ-2 corrections-only). No mutation has run yet.
                    return Results.Json(new
                    {
                        error = "Period locked",
                        kind = "payroll-locked",
                        reason = "Måneden er sendt til lønkørsel — brug en korrektion.",
                    }, statusCode: 409);
                }
            }

            // S78 R2 — the CONDITIONAL status transition is the FIRST (and only) STATE mutation before the
            // audit + outbox; a null (0-row) loser of a concurrent double-transition short-circuits to a
            // clean 409.
            // S78 BLOCKER 1 — the conditional UPDATE RETURNs the LOCKED-IN pre-update status (captured
            // atomically with FOR UPDATE), so PeriodReopened.PreviousStatus records the status that was
            // actually present at the locked transition — NOT the stale pre-tx read (period.Status). This
            // resolves the approve-then-reopen flip: when a concurrent approve commits between this request's
            // pre-tx read and its locked UPDATE, the reopen's allowed source set still includes APPROVED so
            // the transition runs and reports APPROVED, and the version is what refuses it (412). If the
            // approve has NOT yet committed, it sees the pre-tx status (e.g. EMPLOYEE_APPROVED); a row
            // already moved fully out of the allowed set returns null → a clean 409.
            var transition = await approvalRepo.TryUpdateStatusConditionalAsync(
                conn, tx, periodId, "DRAFT", allowedSourceStates, actor.ActorId, ct: ct);
            if (transition is null)
                return Results.Conflict(new { error = "Period status changed concurrently; refresh and retry." });

            if (StaleVersionRefusal(expectedVersion, transition) is { } stale)
                return stale;

            // Write audit trail (in-tx).
            await approvalRepo.AppendAuditAsync(
                conn, tx, periodId, "REOPENED", actor.ActorId!, actor.ActorRole ?? StatsTidRoles.Employee,
                transition.PreviousVersion, transition.Version, request.Reason, ct);

            // Enqueue PeriodReopened event in the same transaction.
            var streamId = $"approval-{period.EmployeeId}-{period.PeriodStart:yyyy-MM-dd}";
            var @event = new PeriodReopened
            {
                PeriodId = periodId,
                EmployeeId = period.EmployeeId,
                OrgId = period.OrgId,
                PeriodStart = period.PeriodStart,
                PeriodEnd = period.PeriodEnd,
                Reason = request.Reason,
                PreviousStatus = transition.PreviousStatus,
                ActorId = actor.ActorId,
                ActorRole = actor.ActorRole,
                CorrelationId = actor.CorrelationId
            };
            // S44 TASK-4413: capture outbox_id for audit_projection insert
            var outboxId = await outbox.EnqueueAndReturnIdAsync(conn, tx, streamId, @event, ct);

            // S147 / TASK-14713 — the audit's target organisation is the subject's, read terminated-
            // inclusive (an R9c read), for the reason spelled out on approve. Both arms share this read;
            // the Employee arm only ever reaches it for an active subject (its write floor above refuses
            // a departed one), so the swap changes nothing there.
            var auditUser = await userRepo.GetByIdIncludingTerminatedAsync(conn, tx, @event.EmployeeId, ct);
            var auditCtx = new AuditProjectionContext(
                ActorId: actor.ActorId,
                ActorPrimaryOrgId: actor.OrgId,
                CorrelationId: actor.CorrelationId,
                OccurredAt: new DateTimeOffset(@event.OccurredAt),
                ResolvedTargetOrgId: auditUser?.PrimaryOrgId
                        ?? throw new InvalidOperationException(
                            $"Audit projection: employee {@event.EmployeeId} not found."));
            var auditRow = auditMapper.Map(@event, auditCtx);
            await auditRepo.InsertAsync(conn, tx, @event.EventId, outboxId, @event.EventType, auditRow, auditCtx, ct);

            await tx.CommitAsync(ct);

            // S116 / TASK-11600 — named record, swapped INSIDE the retry lambda (S115 precedent).
            context.Response.Headers.ETag = $"\"{transition.Version}\"";
            return Results.Ok(new PeriodActionResponse(PeriodId: periodId, Status: "DRAFT", Version: transition.Version));
        })).RequireAuthorization("EmployeeOrAbove") // S78 R1: extra ) closes TreeRootDriftRetry.RunAsync
        .Produces<PeriodActionResponse>(StatusCodes.Status200OK); // S116 / TASK-11600

        return app;
    }

    // ── The shared send command (S127 / TASK-12703) ──────────────────────────────────────────────

    /// <summary>
    /// S127 / TASK-12703 — the source states a send may transition FROM.
    ///
    /// <para><c>SUBMITTED</c> is a member deliberately: it is the ONLY route the 138 legacy rows
    /// written by the retired <c>/submit</c> have to the certified state, and admitting them is also
    /// what makes the follow-up UPDATE's dimension correction (§3.3) reach them. It introduces no
    /// downgrade — <c>EMPLOYEE_APPROVED</c> and <c>APPROVED</c> stay excluded, so a second send of an
    /// already-sent month is a 409, never a walk backwards.</para>
    /// </summary>
    private static readonly string[] AllowedSendSourceStates = { "DRAFT", "SUBMITTED", "REJECTED" };

    /// <summary>
    /// Is <paramref name="start"/>..<paramref name="end"/> exactly one calendar month — first day to
    /// last day, same month? A BOUNDARY predicate: it says nothing about <c>period_type</c>, so a
    /// WEEKLY row spanning an exact month passes (refinement AC-10).
    /// </summary>
    private static bool IsWholeCalendarMonth(DateOnly start, DateOnly end) =>
        start.Day == 1
        && end.Year == start.Year
        && end.Month == start.Month
        && end.Day == DateTime.DaysInMonth(start.Year, start.Month);

    /// <summary>
    /// The send check's step (5d) 4b: <paramref name="days"/>, expected workdays no registration
    /// covers, less those the employee's customary day of the day covers (ADR-043 D9). A day is covered
    /// when the custom that counts is:
    /// <list type="bullet">
    ///   <item><description>a whole-day closure day (RQ-h; S150 W2d-8): the institution is closed, flex covers
    ///   the day and its norm still counts (D-12.P6), so an empty day is no forgotten registration. A part-day
    ///   closure covers nothing: the open part of the day is an ordinary working morning;</description></item>
    ///   <item><description>a paid day off given to everyone whose hours on the day fill the day's planned hours
    ///   (D-12.P4, P5; S150 C-1): a whole-day one always, and an <c>HOURS</c> or <c>FROM_TIME</c> one when
    ///   <see cref="CustomOfTheDay.ValueOn"/>'s hours are at least the day's planned hours
    ///   (<see cref="ConsumptionCalculator.PlannedHoursOn"/>, the figure the Skema save's day bound and the month read
    ///   use) and those are above 0. Payroll credits such a day whole, so it leaves nothing to register. Hours that
    ///   cannot be computed (a <c>FROM_TIME</c> custom on a weekday with no office-hours window) cover nothing, and
    ///   payroll refuses the month until it is repaired (W2d-4).</description></item>
    /// </list>
    /// A part day that leaves room and an <c>ON_REQUEST</c> custom cover nothing.
    /// <para><b>The keys are payroll's</b> (S150 R-D30): each day's organisation and agreement come from
    /// the dated profile in force on it (ADR-040 D4), and the custom that counts is
    /// <see cref="CustomOfTheDay"/>'s, the Backend's one custom of the day (W2d-16): that exact
    /// organisation's rows (R-D22: a custom stored on a MAO reaches no one), voided rows skipped,
    /// <see cref="CustomaryDayPrecedence.Select"/>. Payroll freezes a piece's customs under the same keys
    /// with the same function (<c>PeriodCalculationService.ResolvePieceCustomsAsync</c>), so the send check,
    /// the Skema screen and pay pick the same custom for every day, across a transfer or an agreement
    /// change. A part day's hours are read under the day's own dated configuration, through the profile in
    /// hand: one configuration resolution per such day, none for any other.</para>
    /// <para><b>No record, no cover.</b> A day with no profile (the resolver's null), or a record gap
    /// (its <see cref="EmployeeProfileNotFoundException"/>), stays uncovered, so the 422 names it;
    /// never a 500.</para>
    /// <para><b>No lock of its own.</b> The resolver, the customs and the configuration read on their own
    /// pooled connections, as the projection reads at step 3 do. The profile, agreement-code, organisation and
    /// customs writers take this employee's <c>employee-</c> lock (a customs write takes it for every employee
    /// it covers), so the send's lock (step (3)) holds them off until the send commits. One customs read per
    /// organisation.</para>
    /// </summary>
    private static async Task<List<DateOnly>> WithoutCustomCoveredDaysAsync(
        string employeeId, IReadOnlyList<DateOnly> days, SendCommandServices svc, CancellationToken ct)
    {
        var customs = svc.Customs.OnPool();
        var uncovered = new List<DateOnly>();
        // shortcut(QUAL-BF-016): one dated-profile resolution (two reads) per uncovered day, on pooled
        // connections while the send holds its employee- lock; upgrade when a month's send latency is
        // measured as a problem (one dated-record read over the month instead of one per day).
        foreach (var day in days)
        {
            EmploymentProfile? profile;
            try
            {
                profile = await svc.ProfileResolver.GetByEmployeeIdAtAsync(employeeId, day, ct);
            }
            catch (EmployeeProfileNotFoundException)
            {
                // Discarded, not logged: its message carries the date, which can be an employment
                // date (ADR-040 D7; PeriodCalculationService.TryResolveDatedProfileAsync does the same).
                profile = null;
            }

            if (profile?.OrgId is not { } orgId)
            {
                uncovered.Add(day);
                continue;
            }

            // shortcut(QUAL-BF-017): a month already sent is not re-checked when a custom it relied on changes
            // afterwards (the customs write takes the employee- lock, so the two no longer overlap, but a later
            // withdrawal leaves the sent month as sent, and HR's worklist names only an exported month); upgrade when
            // such a month is flagged or re-checked on a customs change.
            var custom = await customs.SelectAsync(orgId, profile.AgreementCode, day, ct);
            bool covered;
            switch (custom)
            {
                case { Kind: "CLOSURE_DAY", Part: "WHOLE_DAY" }:
                case { Kind: "PAID_DAY_OFF", PaidMode: "GIVEN_TO_ALL", Part: "WHOLE_DAY" }:
                    covered = true;
                    break;
                case { Kind: "PAID_DAY_OFF", PaidMode: "GIVEN_TO_ALL" }:
                    var config = await svc.DailyNormCalculator.ResolveConfigForProfileAsync(profile, day, orgId, ct);
                    var planned = ConsumptionCalculator.PlannedHoursOn(day, config, profile.PartTimeFraction);
                    covered = planned > 0m
                        && CustomOfTheDay.ValueOn(day, custom, config, profile.PartTimeFraction).Hours is { } hours
                        && hours >= planned;
                    break;
                default:
                    covered = false;
                    break;
            }
            if (!covered)
                uncovered.Add(day);
        }
        return uncovered;
    }

    /// <summary>
    /// The services <see cref="ExecuteSendAsync"/> needs, bundled so the two adapters can hand the
    /// command one argument instead of eleven. Each adapter builds it from its OWN injected minimal-API
    /// parameters — this record is never model-bound, so it is invisible to the OpenAPI generator.
    /// </summary>
    private sealed record SendCommandServices(
        ApprovalPeriodRepository ApprovalRepo,
        UserRepository UserRepo,
        UserAgreementCodeRepository UserAgreementCodeRepo,
        OrgScopeValidator ScopeValidator,
        DbConnectionFactory ConnectionFactory,
        TimeEntryProjectionRepository TimeEntryRepo,
        AbsenceProjectionRepository AbsenceRepo,
        WorkTimeProjectionRepository WorkTimeRepo,
        IOutboxEnqueue Outbox,
        IAuditProjectionMapper<PeriodEmployeeApproved> AuditMapper,
        AuditProjectionRepository AuditRepo,
        // S147 / TASK-14710 — the departed-subject write floor at (5a′): the command reads the
        // Copenhagen date ONCE from this seam (PAT-028) and logs a refusal under the floor's category.
        TimeProvider TimeProvider,
        ILoggerFactory LoggerFactory,
        // The coverage step (5d): a day's organisation and agreement from the dated profile (ADR-040
        // D4), that organisation's custom of the day (ADR-043 D9; W2d-16), and for a part day the day's
        // configuration. All read on their own connections.
        IEmploymentProfileResolver ProfileResolver,
        CustomOfTheDay Customs,
        DailyNormCalculator DailyNormCalculator);

    /// <summary>
    /// S127 / TASK-12703 — THE send command. Both routes end here: <c>POST /api/approval/send</c>
    /// (month-keyed) and <c>POST /api/approval/{periodId}/employee-approve</c> (by id). Everything
    /// after period resolution — lock, floor, validation, transition, timestamps, resolved dimensions,
    /// event, audit — is this one code path, with NO route-specific branches.
    ///
    /// <para><b>The invariant it exists to hold:</b> every transition into a manager-visible state
    /// goes through one validated command, keyed on a whole month, executed under the per-employee
    /// advisory lock that every request-path projection writer holds. Two qualifications, each
    /// stated because leaving one out would overclaim: <c>ProjectionBackfillService</c> is NOT
    /// enrolled (a deliberate carve-out, refinement §3.4); and legacy <c>SUBMITTED</c> rows stay
    /// manager-approvable WITHOUT validation (owner ruling R6 — the hole is accepted, not closed).
    /// The one registration writer, the Skema save, re-reads the period's status under this same
    /// lock, so a save that lands AFTER a send is refused.</para>
    ///
    /// <para><b>Ordering is the contract.</b> The by-id route's checks all used to run BEFORE its
    /// transaction opened, which made them advisory. Required order, both adapters:
    /// (1) adapter pre-read → (2) tx at READ COMMITTED → (3) advisory lock, first statement →
    /// (4) authoritative re-read by natural key → (5) role floor + the ADR-040 D3 subject-state
    /// floor (S138), then coverage, then allocation → (6) conditional transition, follow-up UPDATE,
    /// event, audit.</para>
    /// </summary>
    /// <param name="response">Receives the month's new version as <c>ETag</c> when the send succeeds.</param>
    /// <param name="monthStart">The first day of the month. Server-derived on both adapters.</param>
    /// <param name="monthEnd">The last day of that same month.</param>
    private static async Task<IResult> ExecuteSendAsync(
        ActorContext actor,
        HttpResponse response,
        string employeeId,
        DateOnly monthStart,
        DateOnly monthEnd,
        SendCommandServices svc,
        CancellationToken ct)
    {
        // S147 / TASK-14710 (PAT-028) — THE single business-date read for this send, before the
        // transaction opens; the departed-subject write floor at (5a′) is its one consumer. Read here,
        // in the command both adapters share, so send and employee-approve cannot differ.
        var today = CopenhagenBusinessDate.Today(svc.TimeProvider);

        // ── (2) THE TRANSACTION — ISOLATION PINNED EXPLICITLY, NOT THE DEFAULT OVERLOAD ──────────
        //
        // READ COMMITTED (not RepeatableRead) is load-bearing, and the whole concurrency argument
        // below rests on it: the tx's first statement is a pg_advisory_xact_lock that BLOCKS until the
        // lock is granted, and the loser of a create race must, on the very next read, SEE the
        // winner's committed INSERT. A RepeatableRead snapshot is pinned BEFORE the lock is granted,
        // so the loser would still miss that row, take the create arm, and collide. READ COMMITTED
        // gives each post-lock statement a fresh snapshot — correct for a lock-serialized critical
        // section. Same hazard, same pin, as ReportingLineEndpoints.cs:1787 / :2470,
        // ReportingLineRepository.cs:216-223 and SettlementCloseService.cs:363-367.
        //
        // Corollary, and a real trap: NEVER pass an ApprovalAuthorityContext on this transaction.
        // DesignatedApproverAuthorizer.EnsureContextIsSnapshotBound (:465) THROWS unless it is given
        // RepeatableRead or stronger, because memoized authority answers are only equivalent to
        // re-querying inside a pinned snapshot. This command therefore resolves no approval authority
        // at all — its authorization is org-scope + the role floor, which is a per-request verdict.
        await using var conn = svc.ConnectionFactory.Create();
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        // ── (3) THE PER-EMPLOYEE ADVISORY LOCK — FIRST STATEMENT IN THE TRANSACTION ──────────────
        //
        // The SAME lock Skema's writer takes (ADR-032 D4). Not a second lock: a second advisory key
        // would add a lock-order edge for nothing. Held to commit.
        //
        // What it buys: every read this command makes afterwards observes state that no enrolled
        // request-path writer can move before we commit. The projection reads below run on their
        // repositories' OWN connections, which is fine and is the same reasoning ADR-032 D4 records
        // for the profile resolver — the lock serializes the WRITERS, and because it is acquired
        // BEFORE those reads are issued, whatever they see committed is still what is committed when
        // this transaction commits.
        await EmployeeConsumptionLock.AcquireAsync(conn, tx, employeeId, ct);

        // ── (4) THE AUTHORITATIVE RE-READ, INSIDE THE LOCK, BY NATURAL KEY ───────────────────────
        //
        // By natural key and not by id, on BOTH adapters. The loser of a create race has no id to
        // read by — "what row exists for (employee, month)?" is the only question that survives the
        // race, and it is the question the unique constraint answers (init.sql:892).
        var existing = await svc.ApprovalRepo.GetByEmployeeAndPeriodAsync(
            conn, tx, employeeId, monthStart, monthEnd, ct);

        // ── (5a) THE ROLE FLOOR (owner ruling R4) ────────────────────────────────────────────────
        //
        // "A leader may not send for another employee." Self, or LocalHR-and-above acting for
        // another. A LocalLeader sending for someone else gets 403 — an AUTHORIZATION decision, not a
        // 422: they are not permitted to perform the act at all, which is a different statement from
        // "the month is not ready".
        //
        // Mechanism: the per-scope roleFloor parameter (OrgScopeValidator.cs:56-112) — a scope below
        // the floor never admits, so a mixed-role actor's LEADER scope cannot carry the send while
        // their HR scope, if any, still can. SELF IS EXEMPT and that exemption is load-bearing: a
        // LocalLeader is also an employee who sends their OWN month; they are not Employee-role, so
        // they fall through to this branch, and an unconditional floor would lock every leader out of
        // their own timesheet. The live idiom is SkemaEndpoints.cs:637-641.
        if (actor.ActorRole == StatsTidRoles.Employee && employeeId != actor.ActorId)
            return Results.Json(
                new { error = "Access denied", reason = "Employee can only send own periods" },
                statusCode: 403);

        // SEC-062 — set below for a send on another person's behalf (the actor is not the subject):
        // the organisation the scope check authorised, which the organisation-drift guard at (5a′)
        // compares with the subject's locked row. A send of one's own month takes no row lock and
        // meets no guard (the self exemption, as the role floor's).
        var sendOnBehalf = false;
        string? sendAuthorisedOrgId = null;

        if (actor.ActorRole != StatsTidRoles.Employee)
        {
            // ── S138 / TASK-13805 — TERMINATED-INCLUSIVE validator swap (ADR-040 D3) ─────────────
            // The shared ValidateEmployeeAccessAsync resolves its target ACTIVE-ONLY, so a
            // deactivated leaver was 403 "Target employee not found" even to in-scope HR — the first
            // half of the "leaver-send dead-end" (see (5a′) below for the whole story). The
            // IncludingTerminated validator is behaviour-IDENTICAL for an ACTIVE target under the
            // same floor (the S127 R2/R4 matrix is byte-preserved, self-exemption included) and
            // additionally admits a TERMINATED subject only through a scope that is ITSELF LocalHR
            // or above (R9b primary-role gate + R9f1 per-scope floor, GLOBAL and CoversOrg branches
            // alike). Employee-role actors never reach this branch (handled above); an actor with no role
            // or only Employee scopes is admitted to nobody's record but their own (SEC-077).
            var sendFloor = string.Equals(employeeId, actor.ActorId, StringComparison.Ordinal)
                ? null
                : StatsTidRoles.LocalHR;
            var (allowed, reason, authorisedOrgId) = await svc.ScopeValidator.ValidateEmployeeAccessIncludingTerminatedWithOrgAsync(
                actor, employeeId, sendFloor, ct);
            if (!allowed)
                return Results.Json(new { error = "Access denied", reason }, statusCode: 403);

            // A floor is set exactly when the actor is not the subject.
            sendOnBehalf = sendFloor is not null;
            sendAuthorisedOrgId = authorisedOrgId;
        }

        // ── (5a′) THE SUBJECT READ — TERMINATED-INCLUSIVE, IN-LOCK — AND THE ADR-040 D3 FLOOR ────
        //
        // S138 / TASK-13805 — closes the "leaver-send dead-end" S136 deferred (SPRINT-136 "Open
        // follow-ups"; the TASK-13606 named deferral that used to sit at (5d) below).
        //
        // WHY, in plain terms: when an employee leaves, payroll still has to close out their FINAL
        // month — that last, partially-employed month is exactly the one payroll needs certified.
        // But leaving flips users.is_active to FALSE, and until S138 this command read its subject
        // through ACTIVE-ONLY paths in two places: the scope validator at (5a), whose target read
        // filtered is_active (in-scope HR got 403 "Target employee not found"), and the subject read
        // here, which returned null (even a GlobalAdmin got 404 "Employee not found"). Net effect: a
        // departed employee's month could be sent by NOBODY — a payroll-correctness dead-end, not a
        // security feature. Both reads now use the S70 R9c terminated-INCLUSIVE pair the two
        // registration writers adopted in S136 / TASK-13603, so the leaver is ADDRESSABLE, and
        // ADR-040 D3 then decides WHO may act:
        //   • is_active governs the ACTOR's login/session only — it is not a data-visibility fact;
        //   • the SUBJECT's deactivation selects the role floor: LocalHR or above. For HR-tier actors
        //     the validator above already enforced it per ADMITTING SCOPE, so a sub-HR leader in
        //     scope, HR out of scope, and a mixed HR@A + Leader@B token are all 403 there;
        //   • the self-exemption YIELDS to subject deactivation: a terminated employee's own
        //     still-valid JWT (up to 8h) cannot send — SEC-046 stays closed. Employee-role actors
        //     never reach the validator (the own-periods short-circuit above), so THIS check is the
        //     load-bearing closure for them. It is a deliberate 403 (a decision, auditable) where
        //     the old active-only read produced an accidental 404 — the same status change S136
        //     recorded for the Skema save. For non-Employee actors this re-check is defence in
        //     depth, and it can still refuse an actor the validator let through: R9b's primary-role
        //     gate covers only a deactivated row, so for a subject inside the manager's grace
        //     (still active, past their last day) a mixed-role token passes the validator and is
        //     refused here by the primary-role arm, the outcome R9b intends (S147 TASK-14710
        //     review N-3).
        //
        // WHY THIS IS THE AUTHORITATIVE CHECK, with no advisory/authoritative two-step: the S136
        // writers read the subject BEFORE their transaction and had to RE-READ it under the lock
        // (S136 Step-5a Codex B1). This command never reads the subject before the lock — the lock
        // is the tx's first statement at (3), and BOTH subject reads run after it: the validator's
        // on a pooled connection (autocommit, sees the latest commit) and this one on (conn, tx)
        // under the ReadCommitted pin. The deactivation writers (the employment-date PUTs' R1
        // lifecycle, the Step-A settlement flip) commit under this SAME EmployeeConsumptionLock, so
        // no deactivation can land between these reads and our commit; any is_active writer NOT
        // enrolled in the lock is still seen at its latest committed state by this in-tx read. The
        // floor is enforced on THIS row, and the same row feeds (5c)/(5d) — one users-row read per
        // send, as before. Placed BEFORE the (5b) status gate because it is an ACCESS decision, and
        // this command's own ordering (like the writers' in-tx order rule) puts access ahead of
        // status: an unauthorised actor is refused before learning what state the month is in.
        //
        // What did NOT change: the employment WINDOW binds every actor at (5d), HR included (a
        // fully post-employment month is still the date-free 422); the (5b) source-state gate, the
        // coverage and allocation gates, the payroll-export lock and the S127 send-command family
        // are untouched; the R4 floor for ACTIVE subjects is byte-identical, so the S127
        // authorization matrix and the windowless characterization pin stay green. No employment
        // date enters any response body (D3 redaction).
        //
        // SEC-062 — on another person's behalf this read locks the subject's row (FOR UPDATE, the
        // terminated-inclusive overload) and the organisation-drift guard follows its 404, before every
        // other check here: the scope check above read the subject on its own connection, before this
        // transaction took the subject's `employee-` lock, which a transfer also takes
        // (`AdminEndpoints.cs`, the user edit), so only the row read here, under the lock, is stable. It must be in the
        // organisation the check authorised (a null authorisation fails closed), or the request rolls
        // back with 409. A send of one's own month keeps the plain read and meets no guard.
        var user = sendOnBehalf
            ? (await svc.UserRepo.GetByIdWithVersionIncludingTerminatedAsync(conn, tx, employeeId, ct))?.User
            : await svc.UserRepo.GetByIdIncludingTerminatedAsync(conn, tx, employeeId, ct);
        if (user is null)
            return Results.NotFound(new { error = "Employee not found" });

        if (sendOnBehalf
            && (sendAuthorisedOrgId is null
                || !string.Equals(user.PrimaryOrgId, sendAuthorisedOrgId, StringComparison.Ordinal)))
            return await OrganisationDriftGuard.RefuseAsync(
                tx, svc.LoggerFactory, actor, "send command (POST /api/approval/send, employee-approve)", ct);

        // S147 / TASK-14710 (QUAL-230 T5a point 3; R-21, R-24; OQ-2) — the D3 test
        // (`!IsActive && below LocalHR`) is REPLACED by the shared DepartedSubjectWriteFloor: refuse
        // when the subject has DEPARTED (deactivated, OR their last day employed lies before
        // `today`) AND (the actor IS the subject OR the actor is below LocalHR). Under the owner's
        // 5-day manager grace a leaver stays is_active until D+6, so the old test would let a token
        // issued on D send (or employee-approve) the leaver's own month; their own access must end on
        // D+1, whatever their role. HR sending a leaver's month for them is unchanged.
        var floorClause = DepartedSubjectWriteFloor.RefusingClause(user, actor, today);
        if (floorClause is not null)
        {
            // Nothing has been written; the disposed tx rolls back. The body follows the clause that
            // fired, the same on every write surface (S147 fix-up 1): departed-self → TASK-14703's
            // DepartedSubject.DenyReason; the role arm → the writers' D3 sentence, unchanged. Both
            // name STATUS, never a date (the S136 Reviewer-N1 "status oracle" residual, accepted as
            // bounded); the server log names the clause that fired.
            return DepartedSubjectWriteFloor.Refusal(
                svc.LoggerFactory, actor, user.UserId, floorClause, "send command (POST /api/approval/send, employee-approve)");
        }

        // ── (5b) THE SOURCE-STATE GATE ───────────────────────────────────────────────────────────
        //
        // Read off the AUTHORITATIVE in-lock row, so the message names the status that is really
        // there. This is NOT the enforcement point — the conditional UPDATE at (6) is, and it stays
        // load-bearing: writers that do NOT hold the employee- advisory (manager approve/reject, the
        // leader arm of reopen) can still commit a status change between this read and that UPDATE.
        // This gate exists to give the common case an honest 409 instead of the generic one.
        if (existing is not null && !AllowedSendSourceStates.Contains(existing.Status))
            return Results.Conflict(new
            {
                error = $"Cannot send period with status {existing.Status}. " +
                        "Only DRAFT, SUBMITTED, or REJECTED periods can be sent.",
            });

        // ── (5c) THE SERVER-RESOLVED DIMENSIONS (P4) ─────────────────────────────────────────────
        //
        // org_id / agreement_code / ok_version are resolved HERE and carried through the follow-up
        // UPDATE at (6), so they are written on the create arm AND corrected on the transition arm.
        // That second half is the point: the retired /submit took all three straight off the request
        // body and INSERTed them, and AllowedSendSourceStates admits exactly those rows (SUBMITTED) as
        // sources — so a re-send now REPAIRS a wrong stored value rather than preserving it.
        //
        //   • agreement_code — AT THE MONTH BEING SENT, mirroring Skema (SkemaEndpoints.cs:675-677).
        //     users.agreement_code is a live-only cache; reading it would stamp today's agreement onto
        //     a March month sent in April. The dated lookup is the authority, with the cache as the
        //     documented graceful fallback (ADR-023 D3) for a user created after the period.
        //   • ok_version   — OkVersionResolver at monthStart, NOT today. The OK24→OK26 boundary is
        //     2026-04-01, so a March 2026 month sent in April must record OK24.
        //   • org_id       — the employee's CURRENT primary org (deliberate). It is the same value the
        //     audit projection resolves as ResolvedTargetOrgId, so the row and its audit trail cannot
        //     disagree about which organisation the month belongs to.
        //
        // The subject row is the one read in-lock at (5a′) — S138 moved the read up there because
        // it became an ACCESS input (the D3 floor); the dimensions below are resolved off that same
        // row, so there is still exactly one users-row read per send.
        var orgId = user.PrimaryOrgId;
        var agreementCode =
            await svc.UserAgreementCodeRepo.GetByUserIdAtAsync(employeeId, monthStart, ct)
            ?? user.AgreementCode;
        var okVersion = OkVersionResolver.ResolveVersion(monthStart);

        // ── (5d) WORKDAY COVERAGE VALIDATION — WINDOW-AWARE (ADR-040 D6), ON THE ONE CALENDAR (ADR-043 D9) ──
        // Every expected workday in the month must be covered: by at least one time entry or absence
        // registration, or by the customary day that counts for the subject on that day when it is a
        // whole-day closure day (flex covers it, RQ-h) or a paid day off given to everyone that fills the
        // day's planned hours (step 4b; ADR-043 D9, D-12.P4: such a day is credited automatically, so
        // nothing need be registered on it). A day is EXPECTED when it is a weekday, not a holiday in
        // DanishCalendar, and the subject is EMPLOYED on it. Without the window intersection at step 2,
        // a mid-month hire could never cover their pre-hire weekdays once the D3 registration gates
        // refuse out-of-window writes, so their first month could never be sent and D6's "a
        // partially-employed month is approvable as a whole" would be unreachable by construction.
        // Fires BEFORE the allocation gate; the {missingDays} 422 shape is unchanged, and for a
        // windowless employee (both dates NULL — D2 unbounded) the intersection is the identity (the
        // standing characterization pin in AllocationPredicateCharacterizationTests). Both subject reads
        // at (5a′) are terminated-inclusive, so the window reaches a leaver's final month.

        // 1. The holidays are DanishCalendar's (ADR-043 D9): the closed list of søgnehelligdage, keyed
        //    by date, for every year, with no database read. Grundlovsdag (5 June) and 24 December are
        //    not holidays; an institution that gives them off records a customary day (step 4b).

        // 2. Expected workdays: weekdays, minus DanishCalendar's holidays, INTERSECTED with the
        //    employment window (ADR-040 D6 — the window enters the send gate as a filter on what is
        //    expected, never as a change to the month's whole-geometry). A customary day is NOT
        //    subtracted: it stays an expected workday, which step 4b may count as covered.
        //
        //    WINDOW SOURCE — the in-tx subject row, not a second read. The user row at (5a′) was
        //    read on THIS (conn, tx) under the advisory lock, and UserRepository.ReadUser hydrates
        //    User.EmploymentStartDate/EmploymentEndDate from the same users columns
        //    IEmploymentWindowResolverInTx would SELECT on the same (conn, tx) — so consulting the
        //    resolver here would be a second identical in-lock read of the same row for no extra
        //    consistency (one users-row read per send is the right shape; never a per-day DB loop).
        //    The in-memory test below replicates EmploymentWindowResolver.Evaluate EXACTLY:
        //    NULL = unbounded on that side (D2), end date INCLUSIVE — the last day employed (D1),
        //    date == start and date == end are both EMPLOYED. If this section ever stops having the
        //    subject row in hand, switch to IEmploymentWindowResolverInTx on (conn, tx) — never a
        //    self-managed read, which would sit outside the lock (the PAT-015 race).
        //
        //    ⚠ SPELLS-INCREMENT REVISIT (S136 Step-7a Reviewer W1): this inlined predicate BAKES IN
        //    the single-spell interval assumption that the Skema gate's per-date resolver usage
        //    deliberately avoids (ADR-040 D1: consumers must not assume the window's shape). Correct
        //    today — storage IS one spell — but when employment becomes a spells LIST (the re-hire
        //    increment), this loop would silently count a mid-career gap month as employed while the
        //    writers refuse it. When the spells storage lands, replace this in-memory test with
        //    per-date IEmploymentWindowResolverInTx calls on this same (conn, tx), like the writers.
        var expectedWorkdays = new List<DateOnly>();
        for (var d = monthStart; d <= monthEnd; d = d.AddDays(1))
        {
            if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                continue;
            if (DanishCalendar.IsHoliday(d))
                continue;
            // ADR-040 D1/D2: before a set start, or after a set (inclusive) end ⇒ NOT_EMPLOYED ⇒
            // the day is not expected. A NULL side passes through unbounded.
            if (user.EmploymentStartDate.HasValue && d < user.EmploymentStartDate.Value)
                continue;
            if (user.EmploymentEndDate.HasValue && d > user.EmploymentEndDate.Value)
                continue;
            expectedWorkdays.Add(d);
        }

        // 2b. THE VACUOUS CASE REFUSES (ADR-040 D6; refinement Reviewer-N1 — dual-lens ruling). An
        //     empty intersection means the month lies entirely outside the employment window.
        //     Falling through instead would make such a month vacuously SENDABLE (zero expected
        //     workdays ⇒ zero uncovered days ⇒ coverage passes on an empty month) — but a fully
        //     non-employed month carries nothing approvable, so it is refused outright. The body is
        //     DATE-FREE per D3's redaction rule: employment dates are HR-scoped (User.cs), and an
        //     error shape that echoed them could be binary-searched by probing months. A windowless
        //     employee cannot reach this branch: D2 makes the intersection the identity, no month has
        //     every weekday a holiday in DanishCalendar, and a customary day never leaves the list.
        if (expectedWorkdays.Count == 0)
        {
            return Results.UnprocessableEntity(new
            {
                error = "month_outside_employment_period",
                kind = "employment-window",
                message = "Måneden ligger uden for ansættelsesperioden og kan ikke sendes til godkendelse.",
            });
        }

        // 3. Time entries and absences for the employee + month.
        var timeEntries = await svc.TimeEntryRepo.GetByEmployeeAndDateRangeAsync(
            employeeId, monthStart, monthEnd, ct);
        var absences = await svc.AbsenceRepo.GetByEmployeeAndDateRangeAsync(
            employeeId, monthStart, monthEnd, ct);

        // 4. Which workdays carry at least one registration.
        var entryDates = new HashSet<DateOnly>(timeEntries.Select(e => e.Date));
        var absenceDates = new HashSet<DateOnly>(absences.Select(a => a.Date));

        var uncoveredDays = expectedWorkdays
            .Where(d => !entryDates.Contains(d) && !absenceDates.Contains(d))
            .ToList();

        // 4b. The day's customary day covers it when it is a whole-day closure day or a paid day off
        //     given to everyone that fills the day's planned hours (ADR-043 D9, D-12.P4, P6; S150 R-D30,
        //     R-D22, RQ-h, W2d-8, C-1). Asked only of the days registrations leave uncovered, which are all
        //     inside the employment window (ADR-040 D10: "employed?" before "what profile?"). See
        //     WithoutCustomCoveredDaysAsync for the rule and the keys. A covered day still counts in
        //     totalWorkdays and coveredDays below; only missingDays loses it.
        if (uncoveredDays.Count > 0)
            uncoveredDays = await WithoutCustomCoveredDaysAsync(employeeId, uncoveredDays, svc, ct);

        // 5. Reject if any workday is uncovered.
        if (uncoveredDays.Count > 0)
        {
            var coveredCount = expectedWorkdays.Count - uncoveredDays.Count;
            return Results.UnprocessableEntity(new
            {
                error = "Ikke alle arbejdsdage er dækket",
                message = "Følgende arbejdsdage mangler registreringer",
                missingDays = uncoveredDays.Select(d => d.ToString("yyyy-MM-dd")).ToList(),
                coveredDays = coveredCount,
                totalWorkdays = expectedWorkdays.Count,
            });
        }

        // ── (5e) ALLOCATION-RECONCILIATION GATE (TASK-5604; the owner's reported defect) ─────────
        // HARD precondition ALONGSIDE coverage: for EVERY day in the month, recorded worked hours
        // (work_time_projection: interval hours alone, ADR-043 D10, D-2.4) must match allocated project hours
        // (NORMAL time entries with a non-null TaskId) within rounding tolerance. Deterministic and
        // read-only over projections — no events, no rule-engine call (P2). Absences are excluded
        // (they are not time_entries). The NORMAL + non-null-TaskId allowlist mirrors the grid's
        // allocation predicate so this gate and the frontend "Ikke fordelt" row agree (historical
        // activity_type='timer' and null-TaskId rows excluded).

        // worked(day): interval hours from work_time_projection.
        var workTimeRows = await svc.WorkTimeRepo.GetByEmployeeAndDateRangeAsync(
            employeeId, monthStart, monthEnd, ct);

        // A period that cannot be read would count 0 below, so it is refused by name before the
        // comparison can blame the project hours for it (QUAL-276).
        if (UnreadableWorkTimeRefusal(workTimeRows, svc.LoggerFactory, dates =>
                $"Måneden kan ikke sendes til godkendelse: arbejdstiden kan ikke læses på {dates}. Ret arbejdsperioderne, og send måneden igen.")
            is { } unreadable)
            return unreadable;

        var workedByDay = new Dictionary<DateOnly, decimal>();
        foreach (var row in workTimeRows)
        {
            var worked = WorkClock.DayHours(row.Intervals.Select(i => (i.Start, i.End)));
            workedByDay[row.Date] = workedByDay.TryGetValue(row.Date, out var existingWorked)
                ? existingWorked + worked
                : worked;
        }

        // allocated(day): reuse the time-entry list already loaded for coverage (no re-query);
        // filter to NORMAL + non-null TaskId.
        var allocatedByDay = new Dictionary<DateOnly, decimal>();
        foreach (var entry in timeEntries)
        {
            if (entry.ActivityType != "NORMAL" || entry.TaskId is null)
                continue;
            allocatedByDay[entry.Date] = allocatedByDay.TryGetValue(entry.Date, out var existingAlloc)
                ? existingAlloc + entry.Hours
                : entry.Hours;
        }

        // Compare every day with either worked or allocated hours. Days with worked==0 AND
        // allocated==0 are implicitly balanced (skipped). The verdict, the rounded figures the 422
        // echoes back and the direction all come from ONE AllocationBalance.Evaluate call — the same
        // call the team-overview chip and the allocation-breakdown flag make, so a month that shows a
        // warning to the manager is exactly a month this gate refuses (S127/TASK-12705).
        var unbalancedDays = new List<object>();
        foreach (var date in workedByDay.Keys.Union(allocatedByDay.Keys).OrderBy(d => d))
        {
            var day = AllocationBalance.Evaluate(
                workedByDay.GetValueOrDefault(date),
                allocatedByDay.GetValueOrDefault(date));
            if (day.IsBalanced)
                continue;
            unbalancedDays.Add(new
            {
                date = date.ToString("yyyy-MM-dd"),
                worked = day.Worked,
                allocated = day.Allocated,
                direction = day.Direction,
            });
        }

        if (unbalancedDays.Count > 0)
        {
            return Results.UnprocessableEntity(new
            {
                kind = "allocation",
                unbalancedDays,
            });
        }

        // ── (6) THE STATE CHANGE — create-if-absent, then ONE conditional transition ─────────────
        //
        // Nothing above this line has mutated anything, so every rejection path leaves the row (or
        // the absence of a row) exactly as it found it: the transaction is disposed without a commit
        // and rolls back, and no audit or outbox row was written either.
        Guid periodId;
        if (existing is null)
        {
            // The create arm. The row is born DRAFT and transitions below, so there is exactly ONE
            // transition statement for both arms rather than two spellings of the same rule.
            //
            // ON CONFLICT … DO NOTHING RETURNING, never catch(23505)-and-continue: a unique violation
            // ABORTS the PostgreSQL transaction (25P02 on every subsequent statement), and this
            // command must keep working after losing a race — it still has audit and outbox rows to
            // write. PAT-013.
            //
            // Because the existence read at (4) is INSIDE the lock, a null here is defence in depth
            // rather than the primary loser path: after this change the only production writer of
            // approval_periods rows is this command, and it holds the lock. The honest disposition
            // for a null is a 409 — some other transaction owns that natural key now.
            var created = await svc.ApprovalRepo.TryCreateIfAbsentAsync(conn, tx, new ApprovalPeriod
            {
                PeriodId = Guid.NewGuid(), // ignored — TryCreateIfAbsentAsync mints the id it returns
                EmployeeId = employeeId,
                OrgId = orgId,
                PeriodStart = monthStart,
                PeriodEnd = monthEnd,
                PeriodType = "MONTHLY",
                Status = "DRAFT",
                AgreementCode = agreementCode,
                OkVersion = okVersion,
            }, ct);

            if (created is null)
                return Results.Conflict(new { error = "Period status changed concurrently; refresh and retry." });

            periodId = created.Value;
        }
        else
        {
            periodId = existing.PeriodId;
        }

        // THE conditional transition. Replaces the unconditional UpdateStatusAsync the by-id route
        // used to call: the guard is what makes a concurrent decision a clean 409 instead of a silent
        // overwrite of someone else's transition. It row-locks (FOR UPDATE in its subselect, plus the
        // UPDATE itself) and PostgreSQL holds row locks to end-of-transaction — which is what lets
        // the follow-up UPDATE below carry no source-state guard of its own.
        //
        // On the create arm this transitions the row this transaction just INSERTed; FOR UPDATE on
        // one's own uncommitted row is legal and returns 'DRAFT'.
        var transition = await svc.ApprovalRepo.TryUpdateStatusConditionalAsync(
            conn, tx, periodId, "EMPLOYEE_APPROVED", AllowedSendSourceStates, actor.ActorId, ct: ct);
        if (transition is null)
            return Results.Conflict(new { error = "Period status changed concurrently; refresh and retry." });

        // THE FOLLOW-UP UPDATE. Two jobs the status switch cannot do:
        //   (a) the EMPLOYEE_APPROVED SET branch leaves submitted_at NULL (it writes only
        //       employee_approved_at/by), and submitted_at means THE SEND ACT, not "the old endpoint
        //       ran" — ADR-012:60 makes the employee's self-approval the submission act, and the
        //       deadlines a few lines down already re-stamp on every send. BOTH adapters stamp,
        //       including a reopen → re-send: reopen NULLs the whole decision record and DRAFT is not
        //       manager-visible, so a re-send is a genuinely new send.
        //   (b) it carries the three server-resolved dimensions onto the transition arm, where they
        //       would otherwise be computed and discarded (§3.3).
        // No source-state guard here is correct, not an omission: the conditional statement above
        // holds this row's lock to end-of-transaction.
        await svc.ApprovalRepo.StampSendAsync(
            conn, tx, periodId, actor.ActorId!, orgId, agreementCode, okVersion, ct);

        // Deadlines (in-tx). monthEnd IS the month's last day — both adapters guarantee it — so this
        // is the same +2 / +5 the by-id route has always written. S140 / TASK-14004: the offsets now
        // come from InstitutionalDeadlines (SharedKernel) rather than being written literally here,
        // so this stamping site, the Skema period-creation read, and the HR follow-up reads' computed
        // fallback all derive the two dates from ONE named rule. Values unchanged (the owner-ratified
        // PROVISIONAL institutional defaults; SYSTEM_TARGET §G).
        var (employeeDeadline, managerDeadline) = InstitutionalDeadlines.ForMonthEnd(monthEnd);
        await svc.ApprovalRepo.UpdateDeadlinesAsync(
            conn, tx, periodId, employeeDeadline, managerDeadline, ct);

        // Audit trail (in-tx). The action stays the LITERAL "SUBMITTED": approval_audit.action's
        // CHECK (init.sql:903) has no EMPLOYEE_APPROVED member, and this route has always written
        // "SUBMITTED" here. A new vocabulary would need the CHECK widened first.
        //
        // The COMMENT is conditional, and only because R4 makes the non-self case a SANCTIONED path:
        // an HR user may now legitimately send for another employee, and writing the unconditional
        // "Employee self-approval" onto that row would be a false audit statement (P3). The self
        // comment is unchanged, so the dominant path stays byte-stable.
        var isSelfSend = string.Equals(employeeId, actor.ActorId, StringComparison.Ordinal);
        await svc.ApprovalRepo.AppendAuditAsync(
            conn, tx, periodId, "SUBMITTED", actor.ActorId!, actor.ActorRole ?? StatsTidRoles.Employee,
            // A first send creates the row above, so there was no version before it.
            existing is null ? null : transition.PreviousVersion, transition.Version,
            isSelfSend
                ? "Employee self-approval"
                : $"Sent on behalf of {employeeId}",
            ct);

        // ONE outbox event: PeriodEmployeeApproved. One user action, one event (ADR-012:60).
        // PeriodSubmitted is retained for replay and no longer emitted. PeriodType is deliberately
        // NOT added to this event — nothing consumes details.periodType, and adding it would make the
        // audit-detail shape non-uniform across replayed history.
        var streamId = $"approval-{employeeId}-{monthStart:yyyy-MM-dd}";
        var @event = new PeriodEmployeeApproved
        {
            PeriodId = periodId,
            EmployeeId = employeeId,
            // The RESOLVED org, matching the row this transaction just corrected — not a stale
            // caller-supplied value read back off a legacy row.
            OrgId = orgId,
            PeriodStart = monthStart,
            PeriodEnd = monthEnd,
            ActorId = actor.ActorId,
            ActorRole = actor.ActorRole,
            CorrelationId = actor.CorrelationId
        };
        // S44 TASK-4413: capture outbox_id for the audit_projection insert (ADR-026 D2 sync-in-tx
        // projection write — atomic with the approval_periods row + outbox row per ADR-018 D3/D13).
        var outboxId = await svc.Outbox.EnqueueAndReturnIdAsync(conn, tx, streamId, @event, ct);

        var auditCtx = new AuditProjectionContext(
            ActorId: actor.ActorId,
            ActorPrimaryOrgId: actor.OrgId,
            CorrelationId: actor.CorrelationId,
            OccurredAt: new DateTimeOffset(@event.OccurredAt),
            // The employee row was read in-tx at (5a′) and its absence already returned 404, so this
            // is the same value org_id was just set to — no second lookup, no way to disagree.
            ResolvedTargetOrgId: user.PrimaryOrgId);
        var auditRow = svc.AuditMapper.Map(@event, auditCtx);
        await svc.AuditRepo.InsertAsync(
            conn, tx, @event.EventId, outboxId, @event.EventType, auditRow, auditCtx, ct);

        await tx.CommitAsync(ct);

        response.Headers.ETag = $"\"{transition.Version}\"";
        return Results.Ok(new PeriodActionResponse(
            PeriodId: periodId, Status: "EMPLOYEE_APPROVED", Version: transition.Version));
    }

    // ── Request DTOs ──

    private sealed class ReopenPeriodRequest
    {
        public string? Reason { get; init; }
    }

    /// <summary>
    /// S127 / TASK-12703 — the <c>POST /api/approval/send</c> body. Replaces the retired
    /// <c>SubmitPeriodRequest</c>, which carried SEVEN caller-supplied fields; five of them are gone
    /// because the server is the authority on all five:
    /// <c>periodStart</c>/<c>periodEnd</c> → derived from (year, month); <c>orgId</c>,
    /// <c>agreementCode</c>, <c>okVersion</c> → resolved in <see cref="ExecuteSendAsync"/>;
    /// <c>periodType</c> → always MONTHLY on a created row.
    /// </summary>
    private sealed class SendPeriodRequest
    {
        public required string EmployeeId { get; init; }
        public required int Year { get; init; }
        public required int Month { get; init; }
    }

    private sealed class RejectPeriodRequest
    {
        public required string Reason { get; init; }
    }
}
