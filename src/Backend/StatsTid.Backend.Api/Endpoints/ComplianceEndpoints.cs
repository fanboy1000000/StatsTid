using System.Net.Http.Json;
using System.Text.Json;
using StatsTid.Auth;
using StatsTid.Backend.Api.Contracts;
using StatsTid.Backend.Api.Services;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Security;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Exceptions;
using StatsTid.SharedKernel.Interfaces;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Normalization;
using StatsTid.SharedKernel.Security;

namespace StatsTid.Backend.Api.Endpoints;

public static class ComplianceEndpoints
{
    /// <summary>
    /// The RuleId the rule engine's legacy <c>/api/rules/check-compliance</c> entry point echoes
    /// (<c>RestPeriodRule.RuleId</c>). Mirrored as a string because the Backend may not reference
    /// the RuleEngine assembly (PAT-005 keeps that boundary HTTP-only) — used ONLY to construct the
    /// S137 "nothing to check" empty result in the SAME wire shape the rule engine would return.
    /// </summary>
    private const string ComplianceRuleId = "REST_PERIOD_CHECK";

    /// <summary>
    /// S137 / ADR-040 D10 — the first employed day of <c>[monthStart, monthEnd]</c> given the
    /// employment windows overlapping it, or <c>null</c> when the union of
    /// (each window ∩ the month) is EMPTY (no employed day in the month). Since S138
    /// (TASK-13806) the union arithmetic is <see cref="EmploymentWindow.FirstEmployedDayWithin(IReadOnlyList{EmploymentWindow}, DateOnly, DateOnly)"/>
    /// on the record itself (ADR-040 D1/D2 semantics, spells-proof LIST form), pinned by the
    /// Unit-suite <c>ComplianceWindowUnionTests</c> — so this is private again: the HTTP handler
    /// is the only caller, and nothing on an endpoints class needs to be public for a test.
    /// </summary>
    private static DateOnly? FirstEmployedDayInMonth(
        IReadOnlyList<EmploymentWindow> windows, DateOnly monthStart, DateOnly monthEnd)
        => EmploymentWindow.FirstEmployedDayWithin(windows, monthStart, monthEnd);

    /// <summary>What the period read gathered about the employee: an <paramref name="Answer"/> that needs no
    /// check, or the <paramref name="Request"/> to send to the rule engine.</summary>
    private sealed record ComplianceInput(IResult? Answer, object? Request, bool ListMonthStartAsNotChecked);

    /// <summary>The engine's answer with the version of the month it was given.</summary>
    private static CompliancePeriodResponse ToResponse(ComplianceCheckResult result, MonthStamp stamp) => new(
        RuleId: result.RuleId,
        EmployeeId: result.EmployeeId,
        Success: result.Success,
        Violations: result.Violations,
        Warnings: result.Warnings,
        RestNotCheckedDays: result.RestNotCheckedDays,
        PeriodVersion: stamp.Month?.Version);

    public static WebApplication MapComplianceEndpoints(this WebApplication app)
    {
        // ── GET /api/compliance/{employeeId}/period — Check compliance for a period ──
        app.MapGet("/api/compliance/{employeeId}/period", async (
            string employeeId,
            int year,
            int month,
            UserRepository userRepo,
            IHttpClientFactory httpClientFactory,
            TimeEntryProjectionRepository timeEntryProjectionRepo,
            // The clock intervals typed in Skema: the rest checks' input (ADR-043 D10).
            WorkTimeProjectionRepository workTimeProjectionRepo,
            IEmploymentProfileResolver profileResolver,
            // The dated records of the checked window and the configuration in force on each day that
            // carries work, resolved once per stretch (ADR-043 D12; ruling 18).
            DbConnectionFactory connectionFactory,
            Services.DailyNormCalculator dailyNormCalculator,
            // S137 / ADR-040 D7/D10 — the employment-window fact, read server-side (never on the wire).
            IEmploymentWindowResolver windowResolver,
            OrgScopeValidator scopeValidator,
            DesignatedApproverAuthorizer designatedAuthorizer,
            // S128 / TASK-12804 (RES-002) — period resolution for the leader-tier month gate.
            ApprovalPeriodRepository approvalRepo,
            // S141 / TASK-14105 — the fail-closed "no employment record covers this date" path is
            // now a CAUGHT, NAMED condition rather than an unhandled throw, so it has to log itself:
            // catching an exception that the framework used to log is only an improvement if the
            // diagnosis survives. Same ILoggerFactory handler-parameter idiom as AdminEndpoints /
            // ApprovalEndpoints.
            ILoggerFactory loggerFactory,
            // S142 / TASK-14205 — the server-"today" seam (TimeProvider.System in production; a
            // date-sensitive test host registers a FIXED provider). This handler used to read the
            // ambient DateTime.UtcNow, which is a correct-looking clock NO TEST CAN PIN: a fixed-clock
            // host would have been silently ignored here, so any date assertion written against it
            // would have passed without exercising anything. Taking the provider by injection is what
            // makes the Copenhagen conversion below observable.
            TimeProvider timeProvider,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            // Access control
            if (actor.ActorRole == StatsTidRoles.Employee && employeeId != actor.ActorId)
                return Results.Json(new { error = "Access denied" }, statusCode: 403);

            if (actor.ActorRole != StatsTidRoles.Employee)
            {
                // S88-8801 B2 — ADDITIVE designated-approver OR-branch (mirrors the approve endpoint's
                // OR-pattern, ApprovalEndpoints:263-271). The team-overview roster is the DESIGNATED-
                // approver set, which (ADR-027 D13) admits cross-afdeling vikar/escalation approvers
                // whose org-scope does NOT cover the employee; without this branch their lazy Advarsel
                // fetch on the expandable detail row would 403 (a systematic hole masked as a transient
                // fault). org-scope stays the primary gate; the edge only ADDS access — every existing
                // caller (employee-self / HR / org-scope) is preserved.
                var (allowed, reason) = await scopeValidator.ValidateEmployeeAccessAsync(actor, employeeId, ct);
                if (!allowed)
                {
                    // S105 / ADR-038 D4 — the edge OR the secondary-unit-leader path (the same centralized
                    // predicate the team-overview roster + allocation-breakdown gate use, so a unit leader
                    // who can ACT can also lazy-fetch the Advarsel detail). org-scope stays the primary gate.
                    //
                    // S142 / TASK-14205 — "today" is the COPENHAGEN business day (census row 13).
                    // This is the `asOf` date an authority window is measured against: a stand-in
                    // arrangement that runs "until the 15th" ends at the end of the Danish 15th, not
                    // at 01:00 or 02:00 Danish time on the 16th. On the old UTC day a unit leader
                    // acting after Danish midnight was authorised against YESTERDAY — which both
                    // grants an expired authority and denies one that started today. Same clock as
                    // the writers that record those authority rows, so the two can never disagree
                    // about which day a delegation belongs to.
                    var today = CopenhagenBusinessDate.Today(timeProvider);
                    var hasEdgeOrUnit = await designatedAuthorizer.IsEffectiveApproverOrUnitLeaderAsync(
                        actor.ActorId!, employeeId, asOf: today, ct: ct);
                    if (!hasEdgeOrUnit)
                        return Results.Json(new { error = "Access denied", reason }, statusCode: 403);
                }
            }

            var user = await userRepo.GetByIdAsync(employeeId, ct);
            if (user is null)
                return Results.NotFound(new { error = "Employee not found" });

            var daysInMonth = DateTime.DaysInMonth(year, month);
            var monthStart = new DateOnly(year, month, 1);
            var monthEnd = new DateOnly(year, month, daysInMonth);

            // ── S128 / TASK-12804 (RES-002) — THE LEADER MONTH GATE on this sibling read ────────
            // The manager-visibility rule (a manager sees NOTHING of a month the employee has not
            // sent — S124/TASK-12402; REJECTED withheld too since S127/R1) now covers this read:
            // its compliance verdicts are derived from the same in-progress registrations the rule
            // withholds. S128 rulings: R1 TIERED — self and HR-or-above (the corrective tier) are
            // exempt, decided by the shared ApprovalReadTier; R5 NARROW-ONLY — the population
            // admitted above (self / org-scope / the S88-8801 B2 designated edge) is untouched, the
            // gate only SUBTRACTS within it; R6 = 403 via the shared Skema-shape construction site.
            // Fail-closed: no period row ⇒ withheld. The work-interval read below applies the same rule
            // to the two days before the month, so the previous month's status is part of the stamp.
            //
            // Every read of the employee's registrations and records is inside the stable read, and the status
            // is read again after the last of them, so the findings are those of the version shown (QUAL-309).
            // The rule engine is called afterwards, with what was read, and never while a try is open.
            var leaderTierRead = await ApprovalReadTier.IsLeaderTierReadAsync(scopeValidator, actor, employeeId, ct);
            var read = await StableMonthRead.RunAsync<MonthStamp, ComplianceInput>(
                token => MonthStamp.ReadAsync(
                    approvalRepo, employeeId, monthStart, withPrevious: leaderTierRead, withNext: false, token),
                stamp => !leaderTierRead || ApprovalVisibility.IsSubmittedToManager(stamp.Month?.Status),
                ReadInputAsync, ct);
            if (read.Outcome == StableMonthOutcome.NotAllowed)
                return ApprovalReadTier.MonthNotSubmittedForbidden();
            if (read.Outcome == StableMonthOutcome.Changing)
                return StableMonthRead.MonthChangingConflict();
            var input = read.Content!;
            if (input.Answer is not null)
                return input.Answer;

            // Call Rule Engine via HTTP (PAT-005).
            // S73 / TASK-7300 (R1): the NAMED rule-engine client — BaseAddress +
            // Authorization/X-Correlation-Id forwarding are wired centrally in Program.cs
            // (RuleEngineClient / RuleEngineHeaderForwardingHandler). This was one of the
            // BARE call sites of the S73 incident (no bearer → rule engine 401 → 503 here).
            var httpClient = httpClientFactory.CreateClient(Http.RuleEngineClient.Name);
            var jsonOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

            var response = await httpClient.PostAsJsonAsync(
                "/api/rules/check-compliance", input.Request, jsonOptions, ct);

            if (!response.IsSuccessStatusCode)
                return Results.Json(new { error = "Compliance check service unavailable" }, statusCode: 503);

            var result = await response.Content.ReadFromJsonAsync<ComplianceCheckResult>(jsonOptions, ct);

            // S120 / TASK-12000 — OWNER RULING #3 (dead-branch class, the S118-ruling-#1
            // lineage; ONE ruling, TWO ops — see the governance sibling): a null here means
            // ReadFromJsonAsync deserialized a literal-null 2xx body from the rule engine —
            // PROVEN defensive dead code (RestPeriodRule.Evaluate returns a non-nullable
            // ComplianceCheckResult and the endpoint Results.Ok's it; a garbled body throws →
            // 500; unavailability is the 503 above). 502 upstream-invalid (the SkemaEndpoints
            // null-deserialization idiom) makes the declared 200 STRUCTURALLY the full result.
            if (result is null)
                return Results.Json(new { error = "Invalid compliance check response" }, statusCode: 502);

            if (input.ListMonthStartAsNotChecked)
            {
                // Merged into the engine's list, distinct and ascending as that list is; reported
                // only, so Success and the findings are the engine's.
                result = new ComplianceCheckResult
                {
                    RuleId = result.RuleId,
                    EmployeeId = result.EmployeeId,
                    Success = result.Success,
                    Violations = result.Violations,
                    Warnings = result.Warnings,
                    RestNotCheckedDays = result.RestNotCheckedDays
                        .Append(monthStart).Distinct().Order().ToList(),
                };
            }

            return Results.Ok(ToResponse(result, read.Stamp));

            async Task<ComplianceInput> ReadInputAsync(MonthStamp stamp, CancellationToken ct)
            {
                static ComplianceInput Answered(IResult answer) => new(answer, null, false);

                // ── S137 / ADR-040 D7 + D10 — ask "employed?" BEFORE asking "what profile?" ────────
                // WHY: since S136 a new employee's profile row starts at the HIRE date (not at the
                // beginning of time), so resolving the profile at monthStart for a mid-month hire hits
                // the resolver's fail-closed null → EmployeeProfileNotFoundException → 500 — for a
                // perfectly ordinary month. And a month entirely BEFORE the hire (or entirely AFTER the
                // leave date) has nothing to check at all. So the window is consulted first, server-side
                // (D7: employment dates never enter the wire DTO, the error body, or the response), and
                // the profile is resolved at the FIRST employed day of the month. The check itself keeps
                // whole-month geometry (ADR-040 Assumption 3 / D6): periodStart/periodEnd are still the
                // calendar month — Increment 1's write gates already keep out-of-window entries from
                // existing, so the rule engine sees exactly the employed span's registrations.
                //
                // Specified over ALL returned windows (the union of each window ∩ the month) so the
                // deferred spells increment (re-hire) needs no consumer change here: today the resolver
                // returns 0-or-1 windows; an EMPTY list means "known — no employed day in this month"
                // (never "no information", per the IEmploymentWindowResolver contract).
                var windows = await windowResolver.GetWindowsAsync(employeeId, monthStart, monthEnd, ct);
                var firstEmployedDay = FirstEmployedDayInMonth(windows, monthStart, monthEnd);
                if (firstEmployedDay is null)
                {
                    // Nothing to check: no employed day falls inside this month. Return the EXISTING
                    // wire shape with zero violations — no profile resolution, no rule-engine call.
                    // (Same fields the rule engine would echo for an empty period; no new wire fields.)
                    return Answered(Results.Ok(ToResponse(new ComplianceCheckResult
                    {
                        RuleId = ComplianceRuleId,
                        EmployeeId = employeeId,
                        Success = true,
                        Violations = Array.Empty<ComplianceViolation>(),
                        Warnings = Array.Empty<ComplianceViolation>(),
                    }, stamp)));
                }

                // Fetch time entries from projection (sync-in-tx with the POST that wrote them — read-your-write per ADR-018 D12).
                // ADR-039 D5b (GAP-B, no dropped hours at a period edge): both reads below — the time
                // entries and the work intervals — start two days before the month, [monthStart-2 .. monthEnd],
                // except the work intervals for a leader when the previous month is not submitted (below).
                // For the hours checks: a midnight-crossing entry filed on the LAST day of the PREVIOUS
                // month (e.g. 31-Mar 23:00→02:00) carries post-midnight hours that belong (by wall clock
                // + ADR-003) to THIS month's first day; the read fetches it, the normalizer splits it into
                // a day-D + day-D+1 half, and RestPeriodRule's own period filter [monthStart..monthEnd]
                // keeps exactly the halves that belong to this month (a crossing on monthEnd yields a
                // next-month half the NEXT month picks up via ITS OWN widened read — no double count).
                // For the rest checks: every work end in the month is judged on the 24 elapsed hours
                // before it (QUAL-253), and the day before the 1st can be 23 hours long (the night the
                // clocks go forward), so a work end on the 1st can look back into the day before that.
                var readStart = monthStart.AddDays(-2);
                // The previous month's last day: the not-checked marker below asks whether it was an
                // employed day. It stays on this day, not on readStart.
                var previousMonthEnd = monthStart.AddDays(-1);
                // shortcut(SEC-059): a leader's time-entry read starts two days before the month even when the previous month is not submitted (RES-002), harmless while no entry carries clock times or the voluntary flag; upgrade when either gains a writer
                var timeEntryRows = await timeEntryProjectionRepo.GetByEmployeeAndDateRangeAsync(employeeId, readStart, monthEnd, ct);
                var timeEntries = timeEntryRows
                    .Select(r => new TimeEntry
                    {
                        EmployeeId = r.EmployeeId,
                        Date = r.Date,
                        Hours = r.Hours,
                        StartTime = r.StartTime,
                        EndTime = r.EndTime,
                        TaskId = r.TaskId,
                        ActivityType = r.ActivityType,
                        AgreementCode = r.AgreementCode,
                        OkVersion = r.OkVersion,
                        VoluntaryUnsocialHours = r.VoluntaryUnsocialHours,
                        // ADR-039 D4 — the immutable source event id, which the normalizer below gives
                        // both halves of a midnight-crossing entry as their shared id. No rest check
                        // reads it: the rest checks measure the work intervals read below (ADR-043 D10).
                        SourceStintId = r.EventId,
                    })
                    .ToList();

                // ADR-039 — normalize midnight-crossing entries on the COMPLIANCE INPUT (before
                // shipping to the rule engine), so post-midnight hours are attributed to the correct
                // calendar day / OK-version (D3) and the per-day hours checks count them on D+1. Same
                // pure, shared implementation as the payroll calc path (D6). The projection rows above
                // are DISPLAY-faithful and untouched (D5a) — this transform derives the hours checks'
                // view only. A crossing shift on the last day of the queried month yields a D+1 half in
                // the next month; RestPeriodRule's own period filter drops it here (those hours belong
                // to the next period).
                var normalizedEntries = MidnightCrossingNormalizer.Normalize(timeEntries);

                // The rest checks' input (ADR-043 D10, QUAL-234): the clock intervals the employee typed
                // in Skema, current days only, over the entries' dates (the leader exception below). Read after
                // the access, month and employment-window gates above, so a refused or windowless
                // request reads none. Each interval WorkClock can read, the rule the Skema
                // save applies, is sent on the date it was entered on (ADR-039's per-day rule); one it
                // cannot read is left out and logged;
                // the rule engine joins a night shift's two halves at midnight itself.
                //
                // A manager sees nothing of a month the employee has not submitted (RES-002), and the
                // two days before the month belong to the previous month, so one previous-month status
                // decides both. For a leader-tier read the intervals start at monthStart unless the
                // previous month is submitted, decided by the month gate's own predicate. On a withheld
                // read no interval dated monthStart-2 or monthStart-1 is read, sent to the engine or
                // reflected in the answer; the engine counts those days as rest. A finding still
                // reported for a work end dated monthStart is built from the sent month alone: its value
                // is an upper bound on the true rest, so it is a true finding, possibly understated.
                // Once the previous month is sent, the same read judges it in full (nothing is stored).
                // Meanwhile the answer lists monthStart as not checked (below).
                var previousMonthWithheld = leaderTierRead
                    && !ApprovalVisibility.IsSubmittedToManager(stamp.Previous?.Status);
                // shortcut(SEC-059): on a leader's withheld read a night shift begun before the month starts at monthStart 00:00, so it can add a worked day to the weekly check and its voluntary status rests on the month's days alone (monthStart is listed as not checked); upgrade when the voluntary flag gains a writer
                var intervalReadStart = previousMonthWithheld ? monthStart : readStart;
                var workTimeRows = await workTimeProjectionRepo.GetByEmployeeAndDateRangeAsync(employeeId, intervalReadStart, monthEnd, ct);
                var workIntervals = new List<object>();
                var monthStartHasKeptInterval = false;
                foreach (var row in workTimeRows)
                {
                    Services.WorkClock.LogUnreadable(loggerFactory, employeeId, row.Date, row.Intervals);
                    foreach (var iv in row.Intervals)
                    {
                        if (Services.WorkClock.TryReadInterval(iv.Start, iv.End, out TimeOnly start, out TimeOnly end))
                        {
                            workIntervals.Add(new { date = row.Date, start, end });
                            if (row.Date == monthStart)
                                monthStartHasKeptInterval = true;
                        }
                    }
                }

                // The marker for the withheld days: the leader's answer must not look compliant for a
                // rest it could not measure (the fail-open class owner ruling R-22 keeps the list
                // against). monthStart is listed when the days before were withheld, the day before was
                // an employed day (else a new hire's first month would carry the notice for good), and
                // monthStart has at least one kept interval. Only work ends dated monthStart look back
                // before the month (the 1st is never a clock-change day), and each is carried by an
                // interval on monthStart, so that condition covers both withheld days. It never depends
                // on whether the days before have intervals, so it reveals nothing of the unsubmitted month.
                var listMonthStartAsNotChecked = previousMonthWithheld
                    && monthStartHasKeptInterval
                    && await windowResolver.GetStatusAsync(employeeId, previousMonthEnd, ct) == EmploymentWindowStatus.EMPLOYED;

                // ADR-023 D1+D3 cutover: resolve fully-hydrated dated profile via
                // EmploymentProfileResolver. Non-PCS rule-engine HTTP caller →
                // fail-closed (S141: a CAUGHT, NAMED condition — see below — rather than an
                // unhandled throw). Replaces hardcoded WeeklyNormHours=37.0m +
                // EmploymentCategory="STANDARD" defaults. Post-S137 (ADR-040 D4) every field the
                // resolver returns is dated: part-time fraction / position / employment_category
                // from employee_profiles, agreement_code from user_agreement_codes, and ok_version
                // resolved from the as-of DATE itself (QUAL-147 closed — no per-caller overlay).
                // S137 / ADR-040 D10 — the as-of is the FIRST EMPLOYED DAY of the month (see the
                // window read above): monthStart for a windowless / already-employed employee (the
                // pre-S137 anchor, byte-identical), the hire date for a mid-month hire.
                // ADR-040 D7 (S137 Step-7a Codex WARNING, absorbed): the fail-closed exception is
                // anchored on monthStart — CALLER INPUT — not on firstEmployedDay. For a mid-month
                // hire firstEmployedDay IS the hire date, and EmployeeProfileNotFoundException puts
                // its as-of date in the message, which reaches exception logs and could reach a
                // detailed 500 body — an employment date must not leak through either. The resolver
                // was still asked at firstEmployedDay (the correct D10 as-of); only the reported
                // anchor is the month the caller named. Diagnostics keep the month + employee id.
                // ── S141 / TASK-14105 (refinement B8) — THE FAIL-CLOSED PATH IS NOW CAUGHT AND NAMED ──
                // WHY THIS CHANGED. Until S141 this read could only fail this way through a seeding or
                // backfill defect, so an anonymous 500 was an acceptable "should never happen". S141
                // lets HR date an employment change in the FUTURE, which makes "no employment record
                // covers this date" a state the product itself can produce — and then this endpoint
                // would answer an unhandled 500, with no body and no name, every day until the
                // scheduled record starts. An operator reading that could not tell a broken server from
                // an employee whose records have a hole.
                //
                // ONE CONDITION, ONE NAME. The resolver can report the same underlying state two ways:
                // `null` when no employee_profiles row covers the date, and a thrown
                // EmployeeProfileNotFoundException when a profile row covers it but no
                // user_agreement_codes row does (its documented data-integrity fail-loud). Both are
                // "this employee has no complete employment record on this date", so both land on ONE
                // named condition here instead of two different escapes.
                //
                // STILL FAIL-CLOSED, AND STILL A 500 (ADR-023 D3). Refusing to compute is the correct
                // answer — a compliance verdict built on a guessed profile would be worse than no
                // verdict. What changes is only that the refusal now says what it is. Whether this
                // deserves a 4xx rather than a 500, now that the product can create the state
                // deliberately, is a contract question raised to the Orchestrator, not decided here.
                //
                // ADR-040 D7: the body carries NO employment date and no as-of date. The log keeps the
                // caller's own year/month plus the employee id, exactly as the exception message did —
                // the resolver is still ASKED at firstEmployedDay (the correct D10 as-of), and that
                // date is still never reported.
                var complianceLogger = loggerFactory.CreateLogger("StatsTid.Compliance");
                EmploymentProfile? profile = null;
                EmployeeProfileNotFoundException? coverageFault = null;
                try
                {
                    profile = await profileResolver.GetByEmployeeIdAtAsync(employeeId, firstEmployedDay.Value, ct);
                }
                catch (EmployeeProfileNotFoundException ex)
                {
                    coverageFault = ex;
                }

                // The one employment_record_gap answer (ruling 18): the first employed day without a
                // record, and a day of the checked window that carries work without one, give the same body
                // and the same date-free log. THE EXCEPTION IS DELIBERATELY NOT ATTACHED (S141 / TASK-14114):
                // `EmployeeProfileNotFoundException` embeds its as-of date in its MESSAGE, and that date can be
                // the hire date, which this log must never carry (ADR-040 D7). The discriminator recovers the
                // only thing the exception told us: WHICH record is missing (employment_profile when no profile
                // row covers the day; when one does, the resolver's exception on the first employed day is
                // reported as agreement_code, and a work day names agreement_code or organisation). That
                // distinction is what HR needs and it carries no date. `scope` names which day, without its date.
                ComplianceInput EmploymentRecordGap(string missingRecord, string scope)
                {
                    complianceLogger.LogError(
                        "employment_record_gap: compliance read for {EmployeeId} {Year}-{Month:00} cannot be " +
                        "computed because no effective-dated employment record covers {Scope}. Missing record: " +
                        "{MissingRecord}. This employee should appear on the HR follow-up 'cannot register' list " +
                        "(HRP-015), which names which record is missing and whether a scheduled one will close it.",
                        employeeId, year, month, scope, missingRecord);

                    return Answered(Results.Json(
                        new
                        {
                            error = "employment_record_gap",
                            reason = "No employment record covers this period for this employee. "
                                   + "An HR administrator must repair the employment profile or the agreement-code "
                                   + "history before compliance can be checked.",
                        },
                        statusCode: 500));
                }

                if (profile is null)
                {
                    return EmploymentRecordGap(
                        coverageFault is null ? "employment_profile" : "agreement_code",
                        "the first employed day of the month");
                }

                // ── The agreement configurations in force across the window (ADR-043 D12; RR-7) ──
                // The engine reads no configuration of its own: it judges each work end by the minimum rest in
                // force on its own date, so the request carries dated runs { from, to, agreementCode, config }.
                // Only the days of [readStart, monthEnd] that carry an entry or an interval are resolved
                // (ruling 18; the engine needs a run for exactly those days up to periodEnd, S10), each with its
                // own dated record (agreement, position, organisation; never users.primary_org_id) at its own
                // OK version, the full chain. The records are read once for the window and each configuration
                // once per stretch (DailyNormCalculator), so consecutive work days of one stretch share one run;
                // the runs carry no registration, so a leader's withheld days reveal nothing (RES-002). A day
                // that carries work with no complete record is the record gap above. A lookup refusal leaves
                // the handler before the engine call and the Backend's one mapping answers it (B4).
                var daysWithWork = normalizedEntries.Select(entry => entry.Date)
                    .Concat(workTimeRows
                        .Where(row => row.Intervals.Any(iv => Services.WorkClock.TryReadInterval(iv.Start, iv.End, out _)))
                        .Select(row => row.Date))
                    .Where(date => date <= monthEnd)
                    .Distinct()
                    .Order()
                    .ToList();

                Services.DatedRecordTimeline records;
                await using (var recordConn = connectionFactory.Create())
                {
                    await recordConn.OpenAsync(ct);
                    records = await Services.DatedRecordTimeline.ReadAsync(
                        recordConn, new[] { employeeId }, readStart, monthEnd, ct);
                }

                var configRuns = new List<(DateOnly From, DateOnly To, string AgreementCode, AgreementRuleConfig Config)>();
                foreach (var day in daysWithWork)
                {
                    var (record, missingRecord) = records.On(employeeId, day);
                    if (record is null)
                        return EmploymentRecordGap(missingRecord!, "a day of the checked window that carries work");

                    var config = await dailyNormCalculator.ResolveConfigAsync(
                        record.OrgId, record.AgreementCode, record.Position, day, monthEnd, ct);
                    // One stretch's configuration is one object, so a work day joins the run before it only when it
                    // lies in the same stretch (and so the same agreement and OK version).
                    if (configRuns.Count > 0 && ReferenceEquals(configRuns[^1].Config, config))
                        configRuns[^1] = configRuns[^1] with { To = day };
                    else
                        configRuns.Add((day, day, record.AgreementCode, config));
                }

                // A month with no day carrying work still asks the engine (its answer is then empty), and the engine
                // refuses a request without runs (S6): one run for the first employed day, the day `profile` above
                // was resolved for.
                if (configRuns.Count == 0)
                {
                    var (record, missingRecord) = records.On(employeeId, firstEmployedDay.Value);
                    if (record is null)
                        return EmploymentRecordGap(missingRecord!, "the first employed day of the month");
                    configRuns.Add((firstEmployedDay.Value, firstEmployedDay.Value, record.AgreementCode,
                        await dailyNormCalculator.ResolveConfigAsync(
                            record.OrgId, record.AgreementCode, record.Position, firstEmployedDay.Value,
                            firstEmployedDay.Value, ct)));
                }

                var complianceRequest = new
                {
                    profile,
                    entries = normalizedEntries,
                    periodStart = monthStart,
                    periodEnd = monthEnd,
                    workIntervals,
                    configs = configRuns
                        .Select(run => new { from = run.From, to = run.To, agreementCode = run.AgreementCode, config = run.Config })
                        .ToList(),
                };

                return new ComplianceInput(null, complianceRequest, listMonthStartAsNotChecked);
            }
        }).RequireAuthorization("EmployeeOrAbove")
        // The rule engine's members unchanged, plus the month's version.
        .Produces<CompliancePeriodResponse>(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status403Forbidden) // S128 / TASK-12804 — the leader-tier month gate
        .Produces(StatusCodes.Status409Conflict); // the month kept changing while it was read (QUAL-309)

        // ── GET /api/compliance/{employeeId}/compensatory-rest — Get compensatory rest entries ──
        app.MapGet("/api/compliance/{employeeId}/compensatory-rest", async (
            string employeeId,
            CompensatoryRestRepository compensatoryRestRepo,
            OrgScopeValidator scopeValidator,
            HttpContext context,
            CancellationToken ct) =>
        {
            var actor = context.GetActorContext();

            if (actor.ActorRole == StatsTidRoles.Employee && employeeId != actor.ActorId)
                return Results.Json(new { error = "Access denied" }, statusCode: 403);

            if (actor.ActorRole != StatsTidRoles.Employee)
            {
                var (allowed, reason) = await scopeValidator.ValidateEmployeeAccessAsync(actor, employeeId, ct);
                if (!allowed)
                    return Results.Json(new { error = "Access denied", reason }, statusCode: 403);
            }

            var entries = await compensatoryRestRepo.GetByEmployeeAsync(employeeId, ct);
            // S120 / TASK-12000 — named record (BYTE-IDENTICAL wire JSON; a BARE ARRAY).
            return Results.Ok(entries.Select(e => new CompensatoryRestItem(
                Id: e.Id,
                EmployeeId: e.EmployeeId,
                SourceDate: e.SourceDate,
                CompensatoryDate: e.CompensatoryDate,
                Hours: e.Hours,
                Status: e.Status,
                CreatedAt: e.CreatedAt)));
        }).RequireAuthorization("EmployeeOrAbove")
        .Produces<IEnumerable<CompensatoryRestItem>>(StatusCodes.Status200OK); // S120 / TASK-12000

        return app;
    }
}
