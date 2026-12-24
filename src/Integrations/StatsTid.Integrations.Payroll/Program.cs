using StatsTid.Auth;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Outbox;
using StatsTid.Infrastructure.Security;
using StatsTid.Integrations.Payroll.Services;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Interfaces;
using StatsTid.SharedKernel.Models;
using StatsTid.SharedKernel.Security;
using StatsTid.SharedKernel.Segmentation;

var builder = WebApplication.CreateBuilder(args);

// QUAL-008 render fold-in — render the ambient CorrelationId log scope in the default console sink.
builder.Logging.AddSimpleConsole(options => options.IncludeScopes = true);

var connectionString = builder.Configuration.GetConnectionString("EventStore")
    ?? "Host=localhost;Port=5432;Database=statstid;Username=statstid;Password=statstid_dev";

builder.Services.AddSingleton(new DbConnectionFactory(connectionString));

// ── Outbox: dual-binding per ADR-018 D3 + per-service publisher per D2/D6 ──
// Payroll owns period-calculation-* + payroll-export-* + retroactive correction
// streams per ADR-018 D6 stream-ownership table. Since S146 TASK-14604 (R-21) the
// manifest's streams travel through this outbox too: segment-manifest-{manifestId}
// and the legacy period-calc-{employeeId}-{periodStart:yyyy-MM-dd}, enqueued by
// PostgresSegmentManifestStore in one transaction with the segment_manifests row.
builder.Services.AddSingleton(new OutboxServiceContext("payroll"));
builder.Services.AddSingleton<PostgresEventStore>(sp => new PostgresEventStore(
    sp.GetRequiredService<DbConnectionFactory>(),
    sp.GetRequiredService<OutboxServiceContext>()));
builder.Services.AddSingleton<IEventStore>(sp => sp.GetRequiredService<PostgresEventStore>());
builder.Services.AddSingleton<IOutboxEnqueue>(sp => sp.GetRequiredService<PostgresEventStore>());
builder.Services.AddHostedService<OutboxPublisher>();

builder.Services.AddHttpClient();
// The settlement export's dated pay-code lookup (ADR-020 D1).
builder.Services.AddSingleton<WageTypeMappingRepository>();
// S69 TASK-6904 + S71 TASK-7105 (ADR-033 D4; SPRINT-71 R6/R7/R9): the settlement-export
// consumer + its data-access seam. SettlementExportEmitter is ONE BackgroundService with a
// type-discriminated poll over the canonical events table consuming VacationAutoPaidOut (§24,
// reversal-aware since S71), TerminationPayoutRequested (§26 line + the consumer-authoritative
// request OPEN→LINE_STAGED promotion) and SettlementReversed (compensating REVERSAL lines per
// staged bucket, atomic multi-bucket completion at the (source_event_id, bucket) composite inbox
// key). Durable, money-free lines + inbox checkpoints EXACTLY ONCE under the ADR-032 D4 employee
// advisory lock (the SAME lock the Backend close/reversal services + the reconcile endpoint take
// — mutual exclusion, R12). Naturally dormant pre-launch (the D13-gated close emits no events
// yet; §26/reversal events exist only via the HROrAbove operator endpoints). It depends on
// SettlementInboxLineRepository (the inbox/line/events-poll repository) + WageTypeMappingRepository
// (the snapshot-keyed dated lønart lookups, registered above) + TimeProvider + a logger — all in this container.
// S71 adds NO new registration (the three consumers ride this one hosted service).
builder.Services.AddSingleton<SettlementInboxLineRepository>();
builder.Services.AddHostedService<SettlementExportEmitter>();
// S33 TASK-3301 (ADR-023): IEmploymentProfileResolver provides the dated lookup
// that PCS consumes per-segment for replay-deterministic employment-profile
// hydration (ADR-016 D5b consumption-time-lookup). Same dated-vs-live split
// pattern as WageTypeMappingRepository's ADR-018 D14 export-time effective-date
// lookup — adjacent registration mirrors the consumption shape.
// EmploymentProfileResolver ctor-requires UserAgreementCodeRepository for the dated
// agreement-code layer (ADR-023 D2) — registered in the Backend host but missing here
// until the S134 PayrollCalcAuditSmokeTests composed-stack probe 500'd on first
// resolver activation (run 32841900233).
builder.Services.AddSingleton<UserAgreementCodeRepository>();
builder.Services.AddSingleton<IEmploymentProfileResolver, EmploymentProfileResolver>();
// S137 TASK-13702 (ADR-040 D5/D7): the employment-window read PCS consumes when it plans a
// calculation — BuildPlanWithHistoriesAsync asks "employed when?" via GetWindowsAsync and
// turns the answer into EmploymentStarted/EmploymentEnded boundaries + EMPLOYED/NOT_EMPLOYED
// segment typing. Read server-side inside THIS host (D7): the EmploymentProfile wire DTO never
// carries employment dates. Registered next to IEmploymentProfileResolver because the two are
// consulted in D10 order (employed? FIRST, then which profile?) at the same planning seam.
// S146 TASK-14605 (R-36): the Infrastructure in-transaction surface IEmploymentWindowResolverInTx is
// registered too, from the SAME singleton (the Backend host's pattern), so the two reads cannot disagree on
// semantics. Planning still reads outside any lock (self-managed); but this host now has writing transactions
// that need a window read inside them: the flex ledger's under-lock recheck re-derives a month's opening
// balance after the per-employee ledger lock, reading the windows over [the previous month's first day, this
// month's last day] on the caller's (conn, tx), so it sees what a concurrent write committed. The earlier
// "no write transaction for a window read to ride" rationale ended with that recheck.
builder.Services.AddSingleton<EmploymentWindowResolver>();
builder.Services.AddSingleton<IEmploymentWindowResolver>(sp => sp.GetRequiredService<EmploymentWindowResolver>());
builder.Services.AddSingleton<IEmploymentWindowResolverInTx>(sp => sp.GetRequiredService<EmploymentWindowResolver>());
// S137 TASK-13702 (ADR-040 D5): the employee_profiles history read (GetEffectiveFromDatesAsync)
// that feeds the now-ACTIVE EmployeeProfileChange boundary — a mid-period part-time-fraction
// or position change splits the calculation so each span resolves its own dated profile.
// Optional dependency of PeriodCalculationService (null in direct-construction fixtures →
// no profile-change boundaries, pre-S137 behavior).
builder.Services.AddSingleton<EmployeeProfileRepository>();
builder.Services.AddSingleton<PayrollMappingService>();
// The one way a message to payroll is written, in the transaction that records the month (ADR-034, amendment 2026-12-23).
builder.Services.AddSingleton<PayrollDeliveryRepository>();
// ... and the background sender that delivers it until payroll has said yes.
// It follows no redirect: a page that answers 200 is not payroll's yes.
builder.Services.AddHttpClient(nameof(PayrollDeliverySender))
    .UseSocketsHttpHandler((handler, _) => handler.AllowAutoRedirect = false);
builder.Services.AddSingleton(PayrollSenderLimits.Default);
builder.Services.AddHostedService<PayrollDeliverySender>();
builder.Services.AddSingleton<PayrollExportService>();
// S90 / TASK-9004 (ADR-034): the corrections seam over payroll_export_records — reads
// current_effective_lines as the /recalculate diff baseline (B3) and rewrites it in the
// correction tx so a 2nd correction diffs against the 1st correction's result.
builder.Services.AddSingleton<PayrollExportRecordRepository>();
// S146 TASK-14605 (QUAL-188; R-14): the flex ledger's one read — the employee's export records with their
// balance columns — which PeriodCalculationService's opening derivation consumes (self-managed at admission,
// in-transaction for the under-lock recheck). Optional in PCS's constructor but never silent: without this
// registration every calculation of a month holding an EMPLOYED day throws, naming this line.
builder.Services.AddSingleton<IFlexLedgerReader, PostgresFlexLedgerReader>();
// S145 TASK-14508 (rulings R14, R25, R58): payroll reads the employee's recorded hours itself —
// the calculating routes no longer take them from the request. This registers IRecordedHoursReader
// (PeriodCalculationService's optional-but-never-silent hours source: without it every calculation
// throws, naming this line) and the two read-model repositories behind it. The registration lives in
// Services/ProjectionHoursReader.cs, the ONLY Integrations file allowed to name those repositories,
// so this file — which also hosts the endpoints — never does (R58; TASK-14514's hours-repository
// access guard keeps its allowlist to that one file).
builder.Services.AddProjectionHoursReader();
// S146 TASK-14604 (QUAL-205; rulings R-21, R-22): where a calculation's proof is written and read back.
// PostgresSegmentManifestStore writes the manifest event, its segment_manifests row and the legacy
// PeriodCalculationCompleted in ONE transaction through the outbox registered above (IOutboxEnqueue), and
// loads a manifest for a replay (projection first, then the event store, IEventStore read only).
// PeriodCalculationService takes it in place of the IEventStore + DbConnectionFactory pair it used only for
// the manifest.
builder.Services.AddSingleton<ISegmentManifestStore, PostgresSegmentManifestStore>();
builder.Services.AddSingleton<PeriodCalculationService>();
// Each correction's stored answer, one per idempotency token (ADR-034, amendment 2026-12-23).
builder.Services.AddSingleton<PayrollCorrectionRepository>();
builder.Services.AddSingleton<RetroactiveCorrectionService>();
// S45: cross-process audit projection for RetroactiveCorrectionRequested
builder.Services.AddSingleton<AuditProjectionRepository>();
builder.Services.AddSingleton<StatsTid.SharedKernel.Audit.IAuditProjectionMapper<StatsTid.SharedKernel.Events.RetroactiveCorrectionRequested>, StatsTid.Infrastructure.AuditMappers.RetroactiveCorrectionRequestedAuditMapper>();
// S90 (ADR-034 / TASK-9001): cross-process audit projection for PayrollExportGenerated
// — the per-(employee, year, month) payroll-export lock fact, emitted from this
// process (TASK-9002). Mirrors the RetroactiveCorrectionRequested registration above.
builder.Services.AddSingleton<StatsTid.SharedKernel.Audit.IAuditProjectionMapper<StatsTid.SharedKernel.Events.PayrollExportGenerated>, StatsTid.Infrastructure.AuditMappers.PayrollExportGeneratedAuditMapper>();
// S134 TASK-13404 (QUAL-003): the audit_log writer. Before this, the Payroll host
// registered ONLY AuditProjectionRepository (the audit_projection cross-process table),
// so no request through this process ever produced an audit_log row and the ADR-016 D10
// segment_manifests⋈audit_log manifest linkage (persisted via audit_log.details) was
// never created. AuditLogRepository is the SAME singleton the Backend host registers
// (Backend Program.cs:100); it backs the AuditLoggingMiddleware wired into the pipeline
// below (the middleware method-injects this repository per request). Additive: no other
// registration or behaviour changes.
builder.Services.AddSingleton<AuditLogRepository>();
builder.Services.AddSingleton<ApprovalPeriodRepository>();
// ADR-040 D4, ADR-043 D12: the employee's transfer dates. PeriodCalculationService reads the user_organisations
// effective-from dates once per calculation, beside the profile and agreement-code date reads, and cuts the month
// at each transfer so every part asks its own institution. A read-only cross-context read of a Backend-owned
// table (PostgresOrganisationHistoryReader). Optional in PCS's constructor but never silent: without this
// registration every planning or calculating call throws, naming this line.
builder.Services.AddSingleton<IOrganisationHistoryReader, PostgresOrganisationHistoryReader>();
// ADR-043 D2, D4: the employee's flex-scheme membership (every ACTIVE employee_hr_facts row). PeriodCalculationService
// reads it once per calculation beside the transfer dates, cuts the month where the resolved membership changes, and
// freezes each piece's membership and the membership timeline into the month's proof. ADR-043 D9: the institution's
// customary days (every ACTIVE customary_days row of an organisation), frozen per configuration run. Both are read-only
// cross-context reads of Backend-owned tables. Optional in PCS's constructor but never silent: without either
// registration every planning or calculating call that needs it throws, naming these lines.
builder.Services.AddSingleton<IEmployeeHrFactsReader, PostgresEmployeeHrFactsReader>();
builder.Services.AddSingleton<ICustomaryDayReader, PostgresCustomaryDayReader>();
// ADR-043 D6 (HRP-029): whether a manager granted the person a flex-cap exception for the calculated month (an ACTIVE
// flex_cap_exceptions row), frozen on every piece of the month and sent to the rule engine, whose month-end cap test then
// removes nothing. A read-only cross-context read of a Backend-owned table. Optional in PCS's constructor but never silent:
// without this registration every calculation and every pay-inputs recheck throws, naming this line.
builder.Services.AddSingleton<IFlexCapExceptionReader, PostgresFlexCapExceptionReader>();
builder.Services.AddSingleton<LocalConfigurationRepository>();
// S21 TASK-2108 (ADR-017 D9c): hydrates BoundarySources.LocalProfileActivations on
// the legacy [Obsolete] CalculateAsync(profile, …) shim path. Optional dependency on
// PeriodCalculationService — when the repository is unregistered (test fixtures), the
// shim emits no profile-activation boundaries (D9c profile-less callers contract).
builder.Services.AddSingleton<LocalAgreementProfileRepository>();
// QUAL-184, ADR-043 D12, DV-8: the dated agreement configs and position overrides, which the configuration
// lookup requires (one constructor, every repository required), so the host builds under Development's
// ValidateOnBuild and a dropped registration refuses to build. Registering them also fills
// PeriodCalculationService's two optional repository parameters: its planner splits a month at a published
// version's applies-from date (the AgreementConfigPromotion and PositionOverrideEffective boundaries). The lookup
// fills its configLookup parameter: each part is priced on the configuration in force on its own days (ADR-043 D12).
builder.Services.AddSingleton<AgreementConfigRepository>();
builder.Services.AddSingleton<PositionOverrideRepository>();
builder.Services.AddSingleton<ConfigResolutionService>();
builder.Services.AddSingleton<IAgreementConfigLookup>(sp => sp.GetRequiredService<ConfigResolutionService>());

// JWT minting service (TASK-2010): used by HttpRuleClassificationProvider to mint
// service-to-service tokens for the GET /api/rules/classifications fetch. JwtSettings
// is registered transitively by AddStatsTidJwtAuth below; the singleton constructor
// resolves it from DI at first request.
builder.Services.AddSingleton<JwtTokenService>();

// HTTP-backed rule classification provider (TASK-2010 / S20). Replaces the implicit
// EmptyRuleClassificationProvider fallback inside PeriodCalculationService — once this
// registration is in place, D9 rule-side invariants fire on every calculation against
// the live RuleRegistry contents fetched from /api/rules/classifications.
//
// EmptyRuleClassificationProvider (defined in PeriodCalculationService.cs) is retained for
// TESTS ONLY — the constructor fallback when no provider is registered. It is never a stand-in
// for an unreachable Rule Engine: since S144 (TASK-14412, ruling B1) this provider throws
// RuleClassificationsUnavailableException when it cannot fetch the set, and every route that
// plans answers that with a 503 (RulesUnavailable below) — never a silent empty set: payroll plans
// and merges by the strategies its rules declare, so an unknown set read as an empty one would plan
// and merge as though no rule declared anything. (Before S145 B2 the reason was that the planner
// would read it as "no rule forbids a split"; payroll now hands the planner only the rules it
// evaluates, none of which refuses one — R-91.)
builder.Services.AddHttpClient<IRuleClassificationProvider, HttpRuleClassificationProvider>(client =>
{
    var ruleEngineUrl = builder.Configuration["ServiceUrls:RuleEngine"] ?? "http://rule-engine:8080";
    client.BaseAddress = new Uri(ruleEngineUrl);
});

// Resource-scope enforcement for /api/payroll/calculate-and-export (TASK-1902).
// LocalAdmin role alone is not sufficient — the caller's scope must also cover
// the target employee's org. Reuses the same OrgScopeValidator chain the Backend
// uses for its own scope enforcement.
builder.Services.AddSingleton<OrganizationRepository>();
builder.Services.AddSingleton<UserRepository>();
// S147 / TASK-14703 (BC-6, R-30): the validator now takes the server clock (its departed-self clause
// compares the target's last day of employment with the Copenhagen business day), so this host must
// register one or the validator cannot be built and the host does not start. TimeProvider.System is the
// production clock, as in the Backend host; tests override it with a fixed provider (PAT-008). Every other
// service in this container whose constructor takes an OPTIONAL TimeProvider already fell back to
// TimeProvider.System, so they now receive the same clock from the container and behave identically.
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<OrgScopeValidator>();

builder.Services.AddStatsTidJwtAuth(builder.Configuration, builder.Environment);
builder.Services.AddStatsTidPolicies();

var app = builder.Build();

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseAuthentication();
// QUAL-009 / SEC-038 (S134 TASK-13403) — the denial audit-ROW writer, BEFORE UseAuthorization: an
// authorization denial short-circuits the pipeline, so only a before-authz middleware survives to
// record it. Payroll's admin/mutating endpoints (GlobalAdminOnly / LocalAdminOrAbove) are exactly the
// ADMIN-STRICT/MUTATING routes the owner ruling (OQ-1a) wants a row for. Denial-gated (no double-write
// with the allowed-request row that AuditLoggingMiddleware writes below) + best-effort. It
// method-injects AuditLogRepository (registered above by TASK-13404).
app.UseMiddleware<PolicyDenialAuditRowMiddleware>();
app.UseAuthorization();
// S134 TASK-13404 (QUAL-003): audit middleware, registered in the SAME pipeline position as
// the Backend host (Backend Program.cs:487 — after auth/authz so GetActorContext() is populated).
// It runs POST-_next in a swallowing try/catch (an audit-write failure never touches the export
// transaction or the response) and writes one audit_log row per non-/health request. The
// /calculate-and-export endpoint additionally stamps the calc's manifest id into HttpContext.Items
// (PeriodCalculationService.StampAuditContext) BEFORE this middleware persists, so that row's
// audit_log.details carries {"manifest_id":"<guid>"} — creating the ADR-016 D10 linkage.
app.UseMiddleware<AuditLoggingMiddleware>();

app.MapGet("/health", () => Results.Ok(new { status = "healthy", service = "payroll-integration" })).AllowAnonymous(); // containers probe it without a token

// S147 TASK-14716 (SEC-054 step 2; owner OQ-3 = (a)): the raw POST /api/payroll/export and /api/payroll/export-period
// routes are retired, with what only they used (their plan-only guard, their export-context builder and their
// request types). They took pay lines the caller had written, with no approved month behind them and no second
// person, so they were a single-person path to payroll. Every export now goes through /calculate-and-export below:
// an APPROVED month, re-asserted under a row lock with its four-eyes checkpoint inside the export transaction
// (PayrollExportService.ExportAsync requires the period). A request to either retired path answers 404.

// S146 Step 7a (R-56): the log category of the flex-ledger refusal line (FlexLedgerRefused), taken by the two
// calculating handlers, /calculate-and-export and /recalculate.
const string FlexLedgerLogCategory = "StatsTid.Integrations.Payroll.FlexLedger";

// The log category of what only /recalculate does: refusing the caller, and answering by token.
const string RecalculateLogCategory = "StatsTid.Integrations.Payroll.Recalculate";

app.MapPost("/api/payroll/calculate-and-export", async (
    CalculateAndExportRequest request,
    PeriodCalculationService calculator,
    PayrollExportService export,
    PayrollDeliveryRepository deliveries,
    ApprovalPeriodRepository approvalRepo,
    OrgScopeValidator scopeValidator,
    // S147 / TASK-14713 (QUAL-230 T5b; R-15) — the employed-month bound for a switched-off subject:
    // the terminated-inclusive subject read and the window read.
    UserRepository userRepo,
    IEmploymentWindowResolver windowResolver,
    // The typed-entry refusal's read of the month's current recorded hours (RefuseTypedEntriesAsync).
    IRecordedHoursReader hoursReader,
    ILoggerFactory loggerFactory,
    HttpContext httpContext,
    CancellationToken ct) =>
{
    // S146 Step 7a (R-56): a flex-ledger refusal is logged where it is answered (FlexLedgerRefused).
    var flexLedgerLogger = loggerFactory.CreateLogger(FlexLedgerLogCategory);

    // Resource-scope guard (TASK-1902): the caller's scope must cover the target
    // employee's org. Pre-fix, LocalAdminOrAbove + the APPROVED-period match below
    // were treated as equivalent to per-org scoping, but the approval guard only
    // checks (employee_id, period) — a LocalAdmin from org A could trigger payroll
    // for any employee in org B whose period happens to be APPROVED. This check
    // closes that vector before the approval lookup or any downstream call.
    // S145 Step 7a W-1 (R-129): role-FLOORED at LocalAdmin, the route's policy floor
    // (SECURITY.md, "The mixed-role scope-floor invariant (S76 / B1)"): a scope only admits
    // the target if it also clears LocalAdmin, so a LocalHR scope over the target's org
    // no longer admits an actor who is LocalAdmin elsewhere.
    // S147 / TASK-14713 (QUAL-230 T5b; owner OQ-2) — the TERMINATED-INCLUSIVE validator, same
    // LocalAdmin floor (an R9c entry). From day 6 after a leaver's last working day the leaver job
    // switches them off; the active-only call then answered "Target employee not found" to every
    // caller, so the leaver's final month could not be paid. For an ACTIVE employee this call is
    // behaviour-identical under the floor. For a switched-off employee it admits only through a scope
    // that is itself LocalHR or above AND clears the LocalAdmin floor — so a LocalAdmin-or-above in
    // scope, never a leader scope. TASK-14703's departed-self clause runs inside it, as before.
    var actor = httpContext.GetActorContext();
    var (allowed, reason) = await scopeValidator.ValidateEmployeeAccessIncludingTerminatedAsync(
        actor, request.Profile.EmployeeId, StatsTid.SharedKernel.Security.StatsTidRoles.LocalAdmin, ct);
    if (!allowed)
    {
        return Results.Json(new
        {
            error = "Access denied",
            reason,
            employeeId = request.Profile.EmployeeId
        }, statusCode: 403);
    }

    // S145 TASK-14508 (R14; placement ruled N1): hours in the body are refused, loudly. Payroll reads
    // the employee's recorded hours itself, so a non-empty Entries/Absences list is never used — and
    // silently ignoring it is exactly the dropped-hours defect class S145 removes. It sits AFTER the
    // org-scope 403 (an out-of-scope caller learns nothing about the body) and BEFORE the approval read
    // below, which is itself a database read: nothing further is read, calculated or written.
    if (RefuseBodyHours(request.Entries, request.Absences) is { } bodyHoursRefusal)
        return bodyHoursRefusal;

    // S146 TASK-14605 (QUAL-188; R-14, AC-C2): an opening flex balance in the body is refused, loudly, beside the
    // hours refusal and for the same reason — the calculation derives the opening from the recorded ledger, so a
    // caller-supplied one would be silently ignored. Same placement (ruling N1): after the org-scope 403, before
    // the approval read and every read the calculation makes; nothing is calculated, written or exported.
    if (RefuseBodyOpeningBalance(request.PreviousFlexBalance) is { } openingRefusal)
        return openingRefusal;

    // S146 R-47 (Codex 5a BLOCKER): the period must be one whole calendar month. Placed after the body refusals and
    // before the approval read, so nothing is read for a malformed period (a legacy WEEKLY APPROVED row answers 400).
    if (RefusePeriodNotAMonth(request.PeriodStart, request.PeriodEnd) is { } periodRefusal)
        return periodRefusal;

    // S147 / TASK-14713 (QUAL-230 T5b; R-15) — the employed-month bound, after the scope check. A
    // switched-off subject is paid only for a month that holds an employed day; any other month answers
    // ADR-040 D3's date-free 422. It sits after the three request-shape refusals above (which read
    // nothing, by their own ruling N1, and which guarantee a whole, well-ordered month for the window
    // read) and before the approval read. An actor the scope check refused got its 403 for every month.
    if (await RefuseMonthWithoutEmployedDayAsync(
            userRepo, windowResolver, loggerFactory, actor,
            request.Profile.EmployeeId, request.PeriodStart, request.PeriodEnd, ct) is { } employedMonthRefusal)
        return employedMonthRefusal;

    // Approval guard: period must be APPROVED before payroll export
    var approval = await approvalRepo.GetByEmployeeAndPeriodAsync(
        request.Profile.EmployeeId, request.PeriodStart, request.PeriodEnd, ct);
    if (approval is null || approval.Status != "APPROVED")
    {
        return Results.Json(new
        {
            error = "Period must be approved before payroll export",
            employeeId = request.Profile.EmployeeId,
            periodStart = request.PeriodStart,
            periodEnd = request.PeriodEnd,
            currentStatus = approval?.Status ?? "NOT_FOUND"
        }, statusCode: 403);
    }

    // The payroll checkpoint of four-eyes, at admission (QUAL-246; SEC-053, SEC-009): an APPROVED month whose approver
    // is its sender or its own employee is not two people's decision and is not paid. Checked on the row just read,
    // before anything is calculated or written: no manifest, no export record, no PayrollExportGenerated, no ADR-026
    // audit row. The export transaction re-checks the same predicate under its row lock (the row can change after this
    // read) and answers the same 409.
    if (PayrollFourEyesException.FailedClause(
            approval.ApprovedBy, approval.EmployeeApprovedBy, approval.SubmittedBy, approval.EmployeeId) is { } fourEyesClause)
    {
        return PayrollFourEyesRefused(loggerFactory, approval.PeriodId, fourEyesClause, "calculate-and-export admission");
    }

    // Typed time is refused by name (QUAL-232, QUAL-202): after the approval and four-eyes checks, before anything is
    // calculated or written — no manifest, no export record, no PayrollExportGenerated, no ADR-026 audit row.
    if (await RefuseTypedEntriesAsync(
            hoursReader, loggerFactory, request.Profile.EmployeeId, request.PeriodStart, request.PeriodEnd,
            "calculate-and-export", ct) is { } typedEntriesRefusal)
        return typedEntriesRefusal;

    // Forward auth header and correlation ID for traceability
    var authHeader = httpContext.Request.Headers.Authorization.FirstOrDefault();
    Guid? correlationId = httpContext.Request.Headers.TryGetValue("X-Correlation-Id", out var corrValues)
        && Guid.TryParse(corrValues.FirstOrDefault(), out var parsedCorr)
            ? parsedCorr
            : null;

    // S134 TASK-13404 (QUAL-003): call the planless CalculateWithOutcomeAsync overload — the
    // outcome-returning sibling of the legacy planless CalculateAsync shim. It builds the SAME
    // PlannedCalculation via the SAME BuildPlanWithHistoriesAsync and runs the SAME core, so
    // outcome.Result is bit-identical to what CalculateAsync(profile, …) returned here before:
    // the export payload / SLS lines are unchanged BY CONSTRUCTION. The outcome additionally
    // exposes the ManifestId and the AuditState, which the provability check below reads.
    // S145 TASK-14508 (R14): no hours are passed — the calculation reads the employee's recorded
    // rows itself (the body's lists were refused above when non-empty).
    PeriodCalculationService.PeriodCalculationOutcome outcome;
    try
    {
        // S146 TASK-14605 (R-14): no opening flex balance is passed — admission derives it from the ledger.
        outcome = await calculator.CalculateWithOutcomeAsync(
            request.Profile,
            request.PeriodStart,
            request.PeriodEnd,
            authHeader,
            correlationId,
            ct);

        // S146 TASK-14604 (QUAL-205; rulings R-22, R-27): no export without its proof. The calculation's
        // manifest (written in one transaction with the legacy summary event) must be stored before anything
        // is exported from the result. ThrowIfNotProvable is the ONE predicate both calculating routes call;
        // it throws ManifestNotPersistedException (→ 503 below) when the manifest was not persisted, or when a
        // successful result carries no manifest. It runs BEFORE StampAuditContext and the export, so a refusal
        // writes no export record, no PayrollExportGenerated, no ADR-026 audit row and no outbox message, and
        // stamps no manifest id. (The HTTP request log still records the failed request, by design.)
        outcome.ThrowIfNotProvable();
    }
    catch (PlannerInvariantViolation ex) when (PayrollPlanRefusalProblem.TryCreate(ex) is { } problem)
    {
        // S144 TASK-14403: the planner REFUSED the month (a whole-period rule would be evaluated in
        // 2+ segments). Since S145 B2 payroll's own rule set never refuses a split month here, so
        // this answers only a rule set that holds such a rule (a test fixture). The plan is built before anything
        // is calculated or written, so no manifest and no export record exist. 422 with the
        // redacted problem (counts + causes, never dates or the employee id); any OTHER planner
        // violation is a bug and falls through as a 500.
        return Results.Json(problem, statusCode: 422);
    }
    catch (FlexLedgerRefusalException ex)
    {
        // S146 TASK-14605 (QUAL-188; R-14): the month's opening flex balance cannot be derived from the recorded
        // ledger — an employed previous month with no ledger record (payroll-prior-month-not-recorded, naming it), or
        // (S147 TASK-14700) an earlier recorded month that is out of date (payroll-prior-month-stale, naming it). A
        // month before the ledger start is no longer refused (S147 TASK-14715): it is paid with flex not tracked. Raised
        // by admission after the planner and before any rule call, so nothing was calculated or written.
        return FlexLedgerRefused(flexLedgerLogger, ex, "calculate-and-export admission");
    }
    catch (RuleClassificationsUnavailableException)
    {
        // S144 TASK-14412 (ruling B1): the rule set could not be fetched, so the month could not be
        // checked. The plan is built before anything is calculated or written → nothing exists to
        // undo. Fixed 503; the upstream detail stays in the provider's log.
        return RulesUnavailable();
    }
    catch (ConfigLookupUnavailableException)
    {
        // ADR-043 D12 (P-13; wave-5 batch-C ruling 12): the agreement configuration in force could not be read. The
        // calculation resolves every piece's configuration before its first rule-engine call, so nothing was
        // calculated, written or exported. Fixed 503; the lookup, or the calculation service's configuration-date
        // read, logged the detail.
        return ConfigUnavailable();
    }
    catch (NoConfigInForceException)
    {
        // ADR-043 D12 (P-13; ruling 12): no published agreement configuration is in force for a day of the month,
        // so the month cannot be calculated as it stands. Refused before any rule-engine call: nothing was
        // calculated, written or exported. Fixed 422; the lookup logged the agreement, OK version and day.
        return ConfigNotInForce();
    }
    catch (StatsTid.SharedKernel.Exceptions.EmployeeProfileNotFoundException)
    {
        // No employment record (profile, agreement code or organisation) covers a day the month evaluates. The
        // calculation service throws it (RecordGap) while it derives the month's inputs, before its first rule-engine
        // call and before the manifest is written; the export transaction opens later. So nothing was calculated,
        // written or exported. Fixed 422 with no date, table or employee id (ADR-040 D7); the server log line
        // employment_record_gap names the missing record. (Inside the export transaction the pay-inputs recheck turns
        // a record gap into payroll-inputs-changed, so this arm never answers for a recording.)
        return EmploymentRecordGap();
    }
    catch (ManifestNotPersistedException)
    {
        // S146 TASK-14604 (QUAL-205): the calculation's manifest was not persisted (the commit of its one
        // transaction was not confirmed), so the result is not provable and is not exported. Nothing was
        // exported. Fixed 503; the cause is in the calculation service's Error log.
        return ManifestNotPersisted();
    }
    catch (WageTypeCodesMissingException ex)
    {
        // At least one pay line has no pay code (QUAL-304). Raised after the rules ran and before the manifest is
        // written, so nothing was recorded or exported and the month can still be reopened. 422 naming each one.
        return WageTypeCodesMissing(ex);
    }

    // Thread the manifest id into HttpContext.Items BEFORE returning, so the AuditLoggingMiddleware —
    // which reads Items AFTER the endpoint runs (post-_next) — writes it into audit_log.details,
    // creating the ADR-016 D10 segment_manifests⋈audit_log linkage. Reached only by a provable outcome
    // (the check above refused the rest). It stamps a PERSISTED manifest only (AuditState.Complete): a
    // calculation refused because a rule-engine call failed (S145 TASK-14511, adjudicator R-6) carries a
    // plan id that resolves in no store, so it is not stamped (S146 TASK-14604).
    PeriodCalculationService.StampAuditContext(httpContext, outcome);

    var result = outcome.Result;

    if (!result.Success)
        return Results.UnprocessableEntity(result);

    // S146 TASK-14605 (QUAL-188; R-3, R-14): the month's flex-ledger write — its record identity, the derived
    // opening and provenance, the engine's closing, and the under-lock recheck. Null exactly when the month holds
    // no EMPLOYED day: then no flex is settled, the calculation produced no line, and no record is written (ADR-034
    // D3). Otherwise the record is written even when there are no lines (an employed zero-line month: lines empty,
    // balances set, corrections-only from then on) — the export used to be skipped for an empty line list. The one
    // exception (S147 TASK-14715, R-17): a month before the ledger start with no lines and no record has its flex not
    // tracked, so it hands off nothing and the export writes no record (ADR-034 D3).
    var flexWrite = calculator.FlexLedgerWriteFor(outcome);
    if (flexWrite is null && result.ExportLines.Count > 0)
    {
        throw new InvalidOperationException(
            "calculate-and-export invariant violated: the calculation produced export lines for a month whose opening " +
            "flex balance was never derived (no EMPLOYED day). Nothing was exported.");
    }

    // Record the month whenever it holds an EMPLOYED day (S146: zero lines included). The export's transaction also queues
    // the message; this request never contacts payroll (ADR-034, amendment 2026-12-23).
    string? exportId = null;
    if (flexWrite is not null)
    {
        // S90 / TASK-9002 (B2 + OQ-1): thread the approval period id so ExportAsync re-asserts
        // status='APPROVED' under FOR UPDATE before writing the lock record — closing the
        // export↔reopen race. The lock is set at COMMIT, together with the queued message.
        var actorId = httpContext.User.FindFirst("sub")?.Value;
        var context = new PayrollExportContext
        {
            PeriodId = approval.PeriodId,
            FlexLedger = flexWrite,
            PayInputsRecheck = calculator.PayInputsRecheckFor(request.Profile, outcome),
            // S146 Step 7a (R-54): the calculation's manifest rides PayrollExportGenerated, so even a record with no
            // lines names it. A committed manifest: this point is past ThrowIfNotProvable and StampAuditContext.
            ManifestId = outcome.ManifestId,
            Source = "CALCULATE_AND_EXPORT",
            ActorId = actorId,
            ActorRole = actor.ActorRole,
            ActorOrgId = actor.OrgId,
            CorrelationId = correlationId,
        };
        ExportResult exportResult;
        try
        {
            exportResult = await export.ExportAsync(result.ExportLines, context, ct);
        }
        catch (FlexLedgerRefusalException ex)
        {
            // S146 TASK-14605 (R-14 "the under-lock recheck"): inside the export transaction, after the ledger lock,
            // the derivation re-ran on in-transaction reads and no longer gave the opening the calculation used
            // (another export or a correction changed the ledger meanwhile: the previous month's record or, since S147
            // TASK-14700, any earlier month in the chain, when the diagnostic names the inner
            // payroll-prior-month-stale). The transaction rolled back:
            // no export record, no PayrollExportGenerated, no audit row. The calculation's own manifest stays, as
            // with the other export-time rechecks. 409 payroll-ledger-changed: retry.
            return FlexLedgerRefused(flexLedgerLogger, ex, "calculate-and-export export");
        }
        catch (PayInputsChangedException ex)
        {
            // S148 PIL (B-2): inside the export transaction, under the shared pay-inputs lock and after the flex recheck,
            // the calculation's derivation ran again and no longer gave the inputs it froze (a pay input dated into the
            // month changed between the calculation and the recording), or could not cover a day of it. The transaction
            // rolled back: no export record, no PayrollExportGenerated, no audit row. The calculation's own manifest
            // stays, as with the other export-time rechecks. 409 payroll-inputs-changed: calculate the month again.
            return PayInputsChanged(loggerFactory, ex, "calculate-and-export export");
        }
        catch (RecordingConfigUnavailableException)
        {
            // S148 PIL (B-2): the pay-inputs recheck could not read the agreement configuration; a failed read is never
            // a pass. The export transaction rolled back, so nothing was exported or recorded; the calculation and its
            // manifest exist, hence the recording-time sentence. Fixed 503; the lookup logged the detail.
            return RecordingConfigUnavailable();
        }
        catch (PayrollFourEyesException ex)
        {
            // The export's row-locked re-check of four-eyes (B2) refused: the approval changed after admission read it.
            // The transaction rolled back: no export record, no PayrollExportGenerated, no audit row. The calculation's
            // own manifest stays, as with the other export-time rechecks. The same 409 as admission's (QUAL-246).
            return PayrollFourEyesRefused(loggerFactory, ex.PeriodId, ex.Clause, "calculate-and-export export");
        }
        catch (PayrollExportConflictException ex)
        {
            // Every other export-time conflict PayrollExportService raises answers this one 409: already exported for
            // this month with different lines, or with the same lines but a different flex balance
            // or recorded flex outcome (S146 R-16; S150 R-5a-139); a line spanning more than one calendar month; a record that vanished mid-transaction
            // (defensive); and a refusal of the approval re-assert under the row lock (B2): the period not found, no
            // longer APPROVED, or not the exported employee's whole calendar month (R-G2, R-G8). A four-eyes failure
            // has its own kind, payroll-four-eyes (caught above; QUAL-246). For an already-exported month the remedy
            // is a correction (/recalculate).
            return Results.Json(new
            {
                result.EmployeeId,
                result.PeriodStart,
                result.PeriodEnd,
                Success = false,
                error = ex.Message,
                kind = "payroll-export-conflict"
            }, statusCode: 409);
        }
        // Null when the month wrote no record (S147 TASK-14715).
        exportId = exportResult.ExportId.Length == 0 ? null : exportResult.ExportId;
    }

    string delivery;
    try
    {
        delivery = await deliveries.ReadMonthDeliveryAsync(
            result.EmployeeId, request.PeriodStart.Year, request.PeriodStart.Month, ct);
    }
    catch (Exception ex) when (ex is not OperationCanceledException && exportId is not null)
    {
        // The caller gets a server error for a month that IS recorded; without this line the log looks as if nothing was.
        loggerFactory.CreateLogger("StatsTid.Integrations.Payroll.Export").LogWarning(
            ex, "Payroll export {ExportId} is recorded, but where its messages stand could not be read. A repeat answers it.",
            exportId);
        throw;
    }

    // S146 TASK-14605 (R-14 case 3b), and since S147 TASK-14715 (SEC-054 step 1; OQ-3 remedy (i)) case 3a: a month
    // before the ledger start ran UNTRACKED, whether it was already recorded (3b) or this is its first export (3a).
    // Its balances stay null and no FLEX_PAYOUT was paid; with no lines and no record nothing was written. The
    // response says so in plain words beside the result.
    var flexNote = outcome.FlexOpening is { IsUntracked: true } untrackedOpening
        ? FlexLedgerOpening.UntrackedNote(untrackedOpening.LedgerStart)
        : null;
    return ExportRecorded(httpContext, result, exportId, delivery, flexNote);
// LocalAdmin is acceptable here because the resource-scope guard above (TASK-1902)
// validates the caller's scope against the target employee's org. The previous
// comment relied on the approval guard for scoping, which Codex showed to be
// incorrect since approval matches only (employee, period). (The raw export routes, which
// bypassed both guards under GlobalAdminOnly, were retired in S147 TASK-14716, SEC-054.)
}).RequireAuthorization("LocalAdminOrAbove");

// Retroactive correction endpoint: intentionally NOT guarded by period approval.
// Corrections are initiated by admins for already-exported periods where rules or data changed.
// The order of the checks is a contract (ADR-034, amendment 2026-12-23): the body, who is asking, the token, then the rest.
app.MapPost("/api/payroll/recalculate", async (
    RecalculateRequest request,
    RetroactiveCorrectionService correctionService,
    PayrollCorrectionRepository corrections,
    PayrollDeliveryRepository deliveries,
    // The typed-entry refusal's read of the month's current recorded hours (RefuseTypedEntriesAsync).
    IRecordedHoursReader hoursReader,
    ILoggerFactory loggerFactory,
    HttpContext httpContext,
    CancellationToken ct) =>
{
    // S146 Step 7a (R-56): a flex-ledger refusal is logged where it is answered (FlexLedgerRefused).
    var flexLedgerLogger = loggerFactory.CreateLogger(FlexLedgerLogCategory);

    // S145 TASK-14508 (R14): hours in the body are refused, loudly — payroll reads the employee's
    // recorded hours itself. This route has no org-scope check (GlobalAdminOnly) and no approval read,
    // so the refusal comes FIRST: before the idempotency lookup below (a database read) and before
    // anything is calculated or written — no baseline change, correction event, audit row or marker.
    if (RefuseBodyHours(request.Entries, request.Absences) is { } bodyHoursRefusal)
        return bodyHoursRefusal;

    // S146 TASK-14605 (QUAL-188; R-14, AC-C2): an opening flex balance in the body is refused, beside the hours
    // refusal and before any read (the idempotency lookup included): the recalculation derives the opening from
    // the recorded ledger. Nothing is calculated or written.
    if (RefuseBodyOpeningBalance(request.PreviousFlexBalance) is { } openingRefusal)
        return openingRefusal;

    // S146 R-47 (Codex 5a BLOCKER): the period must be one whole calendar month. Placed after the body refusals and
    // before the idempotency lookup (a database read), so nothing is read or written for a malformed period.
    if (RefusePeriodNotAMonth(request.PeriodStart, request.PeriodEnd) is { } periodRefusal)
        return periodRefusal;

    // What a client sends when it never set one. Taken as a token, it would answer every later correction of the month with
    // the first one's result.
    if (request.IdempotencyToken == Guid.Empty)
    {
        return Results.Json(new
        {
            success = false,
            error = "The idempotency token must not be all zeros. Send a new token for each correction, or none. Nothing was calculated, written or exported.",
            kind = "payroll-correction-token-not-accepted"
        }, statusCode: 400);
    }

    // Who is asking. Before the token and every other read, so the refusal says nothing about the month or the person.
    var actor = httpContext.GetActorContext();
    if (RefuseUnidentifiedOrOwnMonth(loggerFactory, actor, request.Profile.EmployeeId) is { } callerRefusal)
        return callerRefusal;

    var authHeader = httpContext.Request.Headers.Authorization.FirstOrDefault();
    Guid? correlationId = httpContext.Request.Headers.TryGetValue("X-Correlation-Id", out var corrValues)
        && Guid.TryParse(corrValues.FirstOrDefault(), out var parsedCorr)
            ? parsedCorr
            : null;

    var token = request.IdempotencyToken ?? Guid.NewGuid();
    if (await corrections.FindAsync(token, ct) is { } known)
        return await AnswerKnownTokenAsync(known);

    string? answer = null;
    IResult? refusal = null;
    System.Runtime.ExceptionServices.ExceptionDispatchInfo? failure = null;
    try
    {
        refusal = await CorrectAsync();
    }
    catch (CorrectionTokenUsedException)
    {
        // The correction itself found the token on another employee or month: known, so not looked up again below.
        return CorrectionTokenUsed();
    }
    catch (Exception ex) when (!ct.IsCancellationRequested)
    {
        // Logged here, because the answer below may be another one and then this error is seen nowhere else.
        loggerFactory.CreateLogger(RecalculateLogCategory).LogError(
            ex, "The correction of {EmployeeId}, {Month:yyyy-MM}, with token {IdempotencyToken} failed.",
            request.Profile.EmployeeId, request.PeriodStart, token);
        failure = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex);
    }

    if (answer is not null)
        return await AnswerAsync(answer);

    // A handled refusal means this call saved nothing, and nobody else can hold a token made for it.
    if (refusal is not null && request.IdempotencyToken is null)
        return refusal;

    // Every other refusal and failure, also an error no branch handles: another request with this token may have committed
    // since the lookup above, or this one's commit may have landed without its reply. The stored answer is then the true
    // one (QUAL-305).
    StoredCorrection? knownNow;
    try
    {
        knownNow = await corrections.FindAsync(token, ct);
    }
    catch (Exception ex) when (!ct.IsCancellationRequested)
    {
        // Unreadable is not "not stored": the refusal could be untrue, so it is logged here and not answered.
        loggerFactory.CreateLogger(RecalculateLogCategory).LogError(
            ex, "Whether the correction with token {IdempotencyToken} is stored could not be read. Not answered to the caller: {Refusal}",
            token, refusal is IValueHttpResult { Value: { } value }
                ? System.Text.Json.JsonSerializer.Serialize(value) : "the error logged above");
        return CorrectionOutcomeUnknown(token);
    }
    if (knownNow is not null)
        return await AnswerKnownTokenAsync(knownNow);
    failure?.Throw();
    return refusal!;

    // Null when the month was corrected; answer then holds the stored text. Otherwise the refusal.
    async Task<IResult?> CorrectAsync()
    {
        // Typed time is refused by name (QUAL-232, QUAL-202): after the token, so a stored correction
        // keeps its answer, and before the correction is calculated — no manifest, no correction event, no baseline
        // or balance change, no ADR-026 audit row, no stored token.
        if (await RefuseTypedEntriesAsync(
                hoursReader, loggerFactory, request.Profile.EmployeeId, request.PeriodStart, request.PeriodEnd,
                "recalculate", ct) is { } typedEntriesRefusal)
            return typedEntriesRefusal;

        RetroactiveCorrectionResult result;
        try
        {
            // S90 / TASK-9004 (B3): the diff baseline is read from payroll_export_records
            // (current_effective_lines), NOT from the request body — corrections require a prior
            // export. A never-exported month throws PayrollExportNotFoundException → a clean 422 below.
            // S145 TASK-14508 (R14): no hours are passed — the recalculation reads the employee's current
            // recorded rows itself. S146 TASK-14605 (R-14): no opening flex balance either — it is derived.
            result = await correctionService.RecalculateAsync(
                request.Profile,
                request.PeriodStart,
                request.PeriodEnd,
                request.Reason,
                actor.ActorId!,
                actor.OrgId,
                authHeader,
                correlationId,
                token,
                request.OkTransitionDate,
                request.PreviousOkVersion,
                ct);
        }
        catch (PayrollExportNotFoundException ex)
        {
            // A correction of a month never sent to payroll — there is nothing to correct; the operator
            // reopens/edits instead (corrections-only-post-lock). Discriminated so the FE can branch.
            return Results.Json(new
            {
                success = false,
                error = ex.Message,
                kind = "payroll-not-exported",
                employeeId = request.Profile.EmployeeId,
                periodStart = request.PeriodStart,
                periodEnd = request.PeriodEnd
            }, statusCode: 422);
        }
        catch (PlannerInvariantViolation ex) when (PayrollPlanRefusalProblem.TryCreate(ex) is { } problem)
        {
            // S144 TASK-14403: the planner REFUSED the month (a whole-period rule would be evaluated in
            // 2+ segments). Since S145 B2 payroll's own rule set never refuses a split month here, so
            // this answers only a rule set that holds such a rule (a test fixture). The
            // correction service plans BEFORE it opens its transaction, so nothing was written: the
            // export baseline, the correction event and the stored token are all untouched. 422
            // with the redacted problem (counts + causes, never dates or the employee id); any OTHER
            // planner violation is a bug and falls through as a 500.
            return Results.Json(problem, statusCode: 422);
        }
        catch (FlexLedgerRefusalException ex)
        {
            // S146 TASK-14605 (QUAL-188; R-14): either admission could not derive the month's opening flex balance
            // (payroll-prior-month-not-recorded: the employed previous month has no ledger record — "export it first",
            // or "correct it first" for a raw one; or, since S147 TASK-14700, payroll-prior-month-stale: an earlier
            // recorded month is out of date, naming the earliest to recalculate first), raised before the correction
            // transaction opens; or the under-lock recheck inside the correction transaction found the ledger changed
            // while the correction was computed (payroll-ledger-changed), and the transaction rolled back. Either way
            // nothing was written: no baseline or balance change, no correction event, no audit row, no stored
            // token (a retry with the same token is not short-circuited). 409 naming the month.
            return FlexLedgerRefused(flexLedgerLogger, ex, "recalculate");
        }
        catch (PayInputsChangedException ex)
        {
            // S148 PIL (B-2): inside the correction transaction, under the shared pay-inputs lock and after the flex
            // recheck, the recalculation's derivation ran again and no longer gave the inputs it froze, or could not cover a
            // day of the month. The transaction rolled back: no baseline or balance change, no correction event, no audit
            // row, no stored token (a retry with the same token is not short-circuited). The recalculation's own
            // manifest stays. 409 payroll-inputs-changed: run the correction again.
            return PayInputsChanged(loggerFactory, ex, "recalculate");
        }
        catch (RecordingConfigUnavailableException)
        {
            // S148 PIL (B-2): the pay-inputs recheck inside the correction transaction could not read the agreement
            // configuration. The transaction rolled back, so nothing was corrected and the export record is unchanged; the
            // recalculation and its manifest exist, hence the recording-time sentence, not ConfigUnavailable()'s. Fixed 503.
            return RecordingConfigUnavailable();
        }
        catch (RuleClassificationsUnavailableException)
        {
            // S144 TASK-14412 (ruling B1): the rule set could not be fetched. The correction service
            // plans (inside CalculateAsync) BEFORE it opens its transaction, so the export baseline, the
            // correction event and the stored token are all untouched. Fixed 503.
            return RulesUnavailable();
        }
        catch (ConfigLookupUnavailableException)
        {
            // ADR-043 D12 (P-13; wave-5 batch-C ruling 12): the agreement configuration in force could not be read. The
            // correction service calculates BEFORE it opens its transaction, so the export baseline, the correction
            // event, the audit row and the stored token are all untouched. Fixed 503, the same body as
            // /calculate-and-export's.
            return ConfigUnavailable();
        }
        catch (NoConfigInForceException)
        {
            // ADR-043 D12 (P-13; ruling 12): no published agreement configuration is in force for a day of the month.
            // Raised before the correction transaction opens, so nothing was written. Fixed 422, the same body as
            // /calculate-and-export's.
            return ConfigNotInForce();
        }
        catch (StatsTid.SharedKernel.Exceptions.EmployeeProfileNotFoundException)
        {
            // No employment record (profile, agreement code or organisation) covers a day the month evaluates. The
            // recalculation throws it (RecordGap) while it derives the month's inputs, before its first rule-engine call and
            // before the correction transaction opens, so nothing was written: no baseline, correction event, audit row or
            // stored token. Fixed 422, the same body as /calculate-and-export's; the server log line
            // employment_record_gap names the missing record. (Inside the correction transaction the pay-inputs recheck
            // turns a record gap into payroll-inputs-changed, so this arm never answers for a recording.)
            return EmploymentRecordGap();
        }
        catch (ManifestNotPersistedException)
        {
            // S146 TASK-14604 (QUAL-205; R-22, R-27): the recalculation's manifest was not persisted, so the
            // correction would link a manifest that exists nowhere. RetroactiveCorrectionService calls
            // ThrowIfNotProvable BEFORE it opens its correction transaction, so nothing was written: no correction
            // event, no ADR-026 audit row, no baseline change and no stored token (a retry with the same
            // token is not short-circuited). Fixed 503, the same body as /calculate-and-export's.
            return ManifestNotPersisted();
        }
        catch (WageTypeCodesMissingException ex)
        {
            // At least one pay line of the recalculation has no pay code (QUAL-304). Raised before the correction
            // transaction opens, so the export record, its balances and the idempotency token are untouched: the same token
            // works once the code is added. 422, the same body as /calculate-and-export's.
            return WageTypeCodesMissing(ex);
        }

        if (!result.Success)
            return Results.UnprocessableEntity(result);

        answer = result.StoredAnswer;
        return null;
    }

    async Task<IResult> AnswerKnownTokenAsync(StoredCorrection stored) =>
        stored.IsFor(request.Profile.EmployeeId, request.PeriodStart.Year, request.PeriodStart.Month)
            ? await AnswerAsync(stored.Answer)
            : CorrectionTokenUsed();

    // The first answer and every repeat: the stored text, plus where the month's messages stand now.
    async Task<IResult> AnswerAsync(string storedAnswer)
    {
        var body = System.Text.Json.Nodes.JsonNode.Parse(storedAnswer)!.AsObject();
        try
        {
            body["delivery"] = await deliveries.ReadMonthDeliveryAsync(
                request.Profile.EmployeeId, request.PeriodStart.Year, request.PeriodStart.Month, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // The correction IS recorded, so the caller gets the token with it: sent again without one, it would be a new
            // correction that finds nothing changed.
            loggerFactory.CreateLogger(RecalculateLogCategory).LogWarning(
                ex, "Correction {CorrectionId} is recorded, but where the month's messages stand could not be read. A repeat with the same token answers it.",
                body["correctionId"]?.ToString());
            return CorrectionSavedAnswerIncomplete(token, body["correctionId"]?.ToString());
        }
        return Results.Ok(body);
    }
}).RequireAuthorization("GlobalAdminOnly");

app.Run();

// The rule is OwnMonthCorrection's. Reads nothing but the sign-in and the request. Null when the caller may go on.
static IResult? RefuseUnidentifiedOrOwnMonth(ILoggerFactory loggerFactory, ActorContext actor, string employeeId)
{
    var reason = OwnMonthCorrection.RefusalReason(actor.ActorId, employeeId);
    if (reason is null)
        return null;

    loggerFactory.CreateLogger(RecalculateLogCategory).LogWarning(
        "Access denied ({Clause}): {Reason}. Actor={ActorId} Role={ActorRole} Route={Route} CorrelationId={CorrelationId}",
        OwnMonthCorrection.ClauseName, reason, actor.ActorId, actor.ActorRole, "POST /api/payroll/recalculate", actor.CorrelationId);
    return Results.Json(new { error = "Access denied", reason }, statusCode: 403);
}

// The ONE response when a correction was refused or failed and its token then could not be looked up: it may be saved. 503,
// since a repeat settles it once the database can be read. The token is given, because a caller who sent none does not know
// the one made for the call. Both failures are in the log.
static IResult CorrectionOutcomeUnknown(Guid token) =>
    Results.Json(new
    {
        success = false,
        error = "It is not known whether the correction was saved. Sending it again with the same token, given here as idempotencyToken, is safe: a saved correction is answered again, not made twice.",
        kind = "payroll-correction-outcome-unknown",
        idempotencyToken = token
    }, statusCode: 503);

// The ONE response for a correction that is recorded, but whose full answer could not be put together.
static IResult CorrectionSavedAnswerIncomplete(Guid token, string? correctionId) =>
    Results.Json(new
    {
        success = false,
        error = "The correction is saved, but its full answer could not be read. Send it again with the same token, given here as idempotencyToken, to get the full answer: the correction is not made twice.",
        kind = "payroll-correction-saved-answer-incomplete",
        idempotencyToken = token,
        correctionId
    }, statusCode: 503);

// The ONE response for a token already used to correct another employee or month. It names nobody.
static IResult CorrectionTokenUsed() =>
    Results.Json(new
    {
        success = false,
        error = CorrectionTokenUsedException.ErrorSentence,
        kind = CorrectionTokenUsedException.KindValue
    }, statusCode: 409);

// S144 TASK-14412 (Step 7a cycle 2, ruling B1) — the ONE response for "the Rule Engine's rule
// classification set could not be obtained, so the period could not be planned". 503 because the
// cause is a dependency outage and the caller should retry. The body is FIXED: no employee id, no
// dates, and never the upstream status or body (the provider logs those; the route never echoes
// them). Shared by /calculate-and-export and /recalculate (S147 TASK-14716 retired the raw routes' plan-only
// guard, its third user).
static IResult RulesUnavailable() =>
    Results.Json(new
    {
        success = false,
        error = "The rule set could not be obtained from the Rule Engine, so the period could not be checked. Nothing was calculated, written or exported. Retry when the Rule Engine is reachable.",
        kind = "payroll-rules-unavailable"
    }, statusCode: 503);

// S148 PIL (B-2; batch-D ruling 4) — the ONE response for "the pay-inputs recheck could not read the agreement
// configuration while a month was being recorded" (RecordingConfigUnavailableException). The same kind as
// ConfigUnavailable(), with a sentence true at recording time: the calculation and its manifest exist, but the export's
// or the correction's transaction rolled back, so nothing was exported, corrected or recorded. 503 because the cause is
// a dependency outage and the caller should retry. The body is FIXED (contract): no agreement code, no date, no employee
// id, never the database error (the lookup logs it). Shared by /calculate-and-export and /recalculate.
static IResult RecordingConfigUnavailable() =>
    Results.Json(new
    {
        success = false,
        error = "The agreement configuration could not be read while this month was being recorded. Nothing was exported or corrected, and no export record was written or changed. Retry when the configuration database is reachable.",
        kind = "payroll-config-unavailable"
    }, statusCode: 503);

// ADR-043 D12 (P-13; wave-5 batch-C ruling 12) — the ONE response for "the agreement configuration lookup could not
// read the configuration database" (ConfigLookupUnavailableException). 503 because the cause is a dependency outage
// and the caller should retry. The body is FIXED (contract): no agreement code, no date, no employee id, never the
// database error (the lookup, or the calculation service's configuration-date read, logs it). Shared by
// /calculate-and-export and /recalculate.
static IResult ConfigUnavailable() =>
    Results.Json(new
    {
        success = false,
        error = "The agreement configuration could not be read, so the period could not be calculated. Nothing was calculated, written or exported. Retry when the configuration database is reachable.",
        kind = "payroll-config-unavailable"
    }, statusCode: 503);

// ADR-043 D12 (P-13; ruling 12) — the ONE response for "no published agreement configuration is in force for a day of
// the period" (NoConfigInForceException). 422 because the month's own inputs cannot be calculated as they stand (the
// payroll-activity-type-refused and employment-window precedent); 409 is kept for conflicts with another period. The
// body is FIXED (contract): no agreement code and no date (ADR-040 D7); the lookup logs both. Shared by
// /calculate-and-export and /recalculate.
static IResult ConfigNotInForce() =>
    Results.Json(new
    {
        success = false,
        error = "No published agreement configuration is in force for a day of this period. Nothing was calculated, written or exported. A configuration administrator must publish one.",
        kind = "payroll-config-not-in-force"
    }, statusCode: 422);

// The ONE response for "no employment record covers a day of this period" (EmployeeProfileNotFoundException, the
// calculation service's employment_record_gap refusal; the T14b stack's 5a ruling T13). 422 because the month's own
// inputs cannot be calculated as they stand, the ConfigNotInForce() precedent. The body is FIXED (contract): no date, no
// table name and no employee id (ADR-040 D7); the server log line employment_record_gap names the missing record. Both
// calculating routes raise it before anything is written. Shared by /calculate-and-export and /recalculate.
static IResult EmploymentRecordGap() =>
    Results.Json(new
    {
        success = false,
        error = "No employment record covers a day of this period for this employee. Nothing was calculated, written or exported. An HR administrator must repair the employment record.",
        kind = "payroll-employment-record-gap"
    }, statusCode: 422);

// S146 TASK-14604 (QUAL-205; rulings R-22, R-27) — the ONE response for "the calculation's manifest was not
// persisted, so its result is not provable and is not used". Both calculating routes answer it when
// PeriodCalculationOutcome.ThrowIfNotProvable throws, before any payroll write. 503 because the usual cause is
// the Payroll database being unavailable for the manifest's transaction, and the caller should retry. The body is
// FIXED (ManifestNotPersistedException.ErrorSentence): no employee id, no date, no manifest id, never the
// underlying database error (the calculation service logs that).
static IResult ManifestNotPersisted() =>
    Results.Json(new
    {
        success = false,
        error = ManifestNotPersistedException.ErrorSentence,
        kind = ManifestNotPersistedException.KindValue
    }, statusCode: 503);

// The ONE response for "a pay line has no pay code" (QUAL-304; WageTypeCodesMissingException). 422 because the month cannot
// be paid as the mappings stand. No employee id, and no date but the bounds of each gap in the mapping history: the day a
// code was looked up on can be a hire date (ADR-040 D7). Shared by /calculate-and-export and /recalculate.
static IResult WageTypeCodesMissing(WageTypeCodesMissingException ex) =>
    Results.Json(new
    {
        success = false,
        error = WageTypeCodesMissingException.ErrorSentence,
        kind = WageTypeCodesMissingException.KindValue,
        unmappedLines = ex.UnmappedLines
    }, statusCode: 422);

// The ONE response for "this month's approval is not two people's decision" (QUAL-246; SEC-053, SEC-009). 409 because
// the month is in a state the operator can fix (reopen it and have someone else approve it) and retry. Shared by
// /calculate-and-export's admission check and the export transaction's row-locked re-check (PayrollFourEyesException),
// so a given case answers alike at both. The body is FIXED (PayrollFourEyesException.ErrorSentence): no employee id, no
// date and no period id (ADR-040 D7). The server log names the clause that fired, the approval period id and the site;
// the refusal itself writes nothing, so the log line is its record beside the HTTP request's own audit_log row.
static IResult PayrollFourEyesRefused(ILoggerFactory loggerFactory, Guid periodId, string clause, string site)
{
    loggerFactory.CreateLogger("StatsTid.Integrations.Payroll.FourEyes").LogWarning(
        "Refused ({Clause}): approval period {PeriodId} is not two people's decision ({Site})",
        clause, periodId, site);
    return Results.Json(new
    {
        success = false,
        error = PayrollFourEyesException.ErrorSentence,
        kind = PayrollFourEyesException.KindValue
    }, statusCode: 409);
}

// The ONE refusal for "this month holds recorded time typed as something other than ordinary work" (QUAL-232, QUAL-202).
// Payroll pays a stored time entry as ordinary work only when its ActivityType is null or "NORMAL" (Ordinal). Any other
// type is paid wrongly by today's rules (an on-call hour at the reduced on-call rate AND as a fully worked hour), so the
// month is refused by name instead of paid; a historical "timer" row is refused too (ADR-028 D5). No route registers a
// typed entry (the Skema save writes NORMAL itself), so this is defence in depth over rows already stored.
// The window is the calculation's own hours read — the same reader, the same CURRENT rows and the same
// [PeriodCalculationService.HoursReadStart(periodStart), periodEnd] (ADR-016 D10) — so a typed row on the day before the
// month is refused exactly when the calculation would read it. Both calculating routes call it before
// anything is calculated, so a refusal writes nothing; replay never does (evaluation, never admission: ADR-016 D10 R42).
// A blank employee id cannot hold stored entries, so it is left to the route's own outcome. 422 because the request is
// well formed but the month's data cannot be paid. The body is FIXED: no employee id, no date, no row data (ADR-040 D7);
// the server log names the employee, the period and the refused rows' event ids and types.
// shortcut(QUAL-BF-003): a month holding a stored typed row has no in-product remedy (no route removes or re-types a stored
// entry), so it stays refused; upgrade when a database holding typed rows is carried forward instead of reseeded.
static async Task<IResult?> RefuseTypedEntriesAsync(
    IRecordedHoursReader hoursReader,
    ILoggerFactory loggerFactory,
    string employeeId,
    DateOnly periodStart,
    DateOnly periodEnd,
    string route,
    CancellationToken ct)
{
    if (string.IsNullOrWhiteSpace(employeeId))
        return null;

    var recorded = await hoursReader.ReadCurrentAsync(
        employeeId, PeriodCalculationService.HoursReadStart(periodStart), periodEnd, ct);
    var typed = recorded.Entries
        .Where(e => e.ActivityType is not null && !string.Equals(e.ActivityType, "NORMAL", StringComparison.Ordinal))
        .ToList();
    if (typed.Count == 0)
        return null;

    loggerFactory.CreateLogger("StatsTid.Integrations.Payroll.ActivityType").LogWarning(
        "Refused ({Kind}): employee {EmployeeId}, period {PeriodStart:yyyy-MM-dd}..{PeriodEnd:yyyy-MM-dd} holds {Count} " +
        "recorded time entries typed other than NORMAL: {TypedEntries} ({Route})",
        "payroll-activity-type-refused", employeeId, periodStart, periodEnd, typed.Count,
        string.Join(", ", typed.Select(e => $"{e.EventId}:{e.ActivityType}")), route);
    return Results.Json(new
    {
        success = false,
        error = "The month holds recorded hours of an activity type other than ordinary work (such as on-call duty, a call-in or travel). Payroll calculates a month only when all its recorded working hours are ordinary work, so this month is refused. Nothing was calculated, written or exported.",
        kind = "payroll-activity-type-refused"
    }, statusCode: 422);
}

// S145 TASK-14508 (R14) — the ONE refusal for "this request carries hours". Payroll reads the
// employee's recorded, current hours itself, so a caller-supplied hours list is no longer an input.
// An absent or EMPTY list is accepted (callers built for the old contract send empty lists); a
// NON-EMPTY list answers 400 rather than being silently ignored, because silently dropped hours is
// exactly the defect class S145 fixes — and unlike the quiet deprecation of the optional
// PreviousExportLines field (RecalculateRequest below), hours were never optional to the result.
// The body is FIXED: it echoes neither the refused entries' dates nor the employee id. Shared by
// /calculate-and-export and /recalculate; returns null when the request carries no hours.
static IResult? RefuseBodyHours(List<TimeEntry>? entries, List<AbsenceEntry>? absences) =>
    (entries is { Count: > 0 } || absences is { Count: > 0 })
        ? Results.Json(new
        {
            success = false,
            error = "Hours are not accepted in the request. Payroll reads the employee's recorded hours itself; send the request without entries and absences. Nothing was calculated, written or exported.",
            kind = "payroll-entries-not-accepted"
        }, statusCode: 400)
        : null;

// S146 TASK-14605 (QUAL-188; R-14, AC-C2) — the ONE refusal for "this request carries an opening flex balance".
// The calculating routes derive a month's opening from the recorded ledger (the previous month's recorded closing,
// or 0 at the ledger start or after a gap in employment); a caller-supplied opening is no longer an input. Any
// non-null value, 0 included, answers 400 rather than being silently ignored — silently ignoring it would hide a
// caller that still believes it controls the balance. An absent or null field is accepted. The body is FIXED: it
// echoes neither the refused value nor the employee id. Shared by /calculate-and-export and /recalculate; returns
// null when the request carries no opening.
static IResult? RefuseBodyOpeningBalance(decimal? previousFlexBalance) =>
    previousFlexBalance is not null
        ? Results.Json(new
        {
            success = false,
            error = "An opening flex balance is not accepted in the request. Payroll derives each month's opening flex balance from the recorded ledger (the previous month's recorded closing balance); send the request without previousFlexBalance. Nothing was calculated, written or exported.",
            kind = "payroll-opening-balance-not-accepted"
        }, statusCode: 400)
        : null;

// S146 TASK-14605 fix-up (ruling R-47; Codex 5a BLOCKER) — the ONE refusal for "this period is not one whole calendar
// month". Payroll records, locks and corrects a calendar month (ADR-034 D3/D5), and since S146 the month's export record
// carries the flex balance the month closed at, which the next month opens from (R-14). A partial period would store its
// own closing as the month's and the next month would chain from it; on the correction route it would also replace the
// month's diff baseline with a partial period's lines. Both calculating routes therefore accept only periodStart = the
// 1st and periodEnd = the last day of the same month. 400 like the two body refusals (the request's shape, not the
// month's data). The body is FIXED: no employee id, no dates.
static IResult? RefusePeriodNotAMonth(DateOnly periodStart, DateOnly periodEnd) =>
    FlexLedgerOpening.IsWholeCalendarMonth(periodStart, periodEnd)
        ? null
        : Results.Json(new
        {
            success = false,
            error = "The period must be one whole calendar month: periodStart the first day and periodEnd the last day of the same month. Payroll records, locks and corrects a calendar month, and the flex ledger chains from the month's closing balance, so a partial period cannot be calculated and exported or corrected. Nothing was calculated, written or exported.",
            kind = "payroll-period-not-a-month"
        }, statusCode: 400);

// S147 / TASK-14713 (QUAL-230 T5b; refinement R-15) — the employed-month bound on /calculate-and-export, the
// Payroll host's copy of the Backend's ApprovalEndpoints.EmployedMonthBoundAsync (this host cannot reference that
// assembly). WHY: from day 6 after a leaver's last working day the leaver job switches them off, and the scope check
// above now reaches a switched-off employee (an R9c widening, LocalAdmin-floored). The widening is bounded to months
// in which that person was actually employed. Returns null when the request may proceed: the subject is active (a
// leaver in the manager's 5-day grace included — unchanged), or the month holds an employed day (the window's end date
// inclusive, a NULL side unbounded — ADR-040 D1/D2). Otherwise ADR-040 D3's date-free answer: a 422 with the same key,
// kind and message as the Backend's, plus the success member every sibling body here carries — no date, no employee id,
// no window field (the binary-search oracle D3 closes). The server log names the clause and the requested month. A
// missing users row cannot reach here (the scope check answered "not found"); it is left to the flow, unchanged.
static async Task<IResult?> RefuseMonthWithoutEmployedDayAsync(
    UserRepository userRepo,
    IEmploymentWindowResolver windowResolver,
    ILoggerFactory loggerFactory,
    ActorContext actor,
    string employeeId,
    DateOnly periodStart,
    DateOnly periodEnd,
    CancellationToken ct)
{
    var subject = await userRepo.GetByIdIncludingTerminatedAsync(employeeId, ct);
    if (subject is null || subject.IsActive)
        return null;

    var windows = await windowResolver.GetWindowsAsync(employeeId, periodStart, periodEnd, ct);
    if (windows.Count > 0)
        return null;

    loggerFactory.CreateLogger("StatsTid.Integrations.Payroll.EmployedMonthBound").LogWarning(
        "Refused ({Clause}): actor {ActorId} asked for {PeriodStart:yyyy-MM} of deactivated employee {EmployeeId}, " +
        "which holds no employed day (POST /api/payroll/calculate-and-export)",
        "employed-month-bound", actor.ActorId, periodStart, employeeId);
    return Results.Json(new
    {
        success = false,
        error = "month_outside_employment_period",
        kind = "employment-window",
        message = "Måneden ligger uden for ansættelsesperioden.",
    }, statusCode: 422);
}

// S146 TASK-14605 (QUAL-188; R-14) — the ONE response for a flex-ledger refusal. 409 because the month itself is
// fine but the ledger is in a state the operator can fix (export or correct the named month first) or that a retry
// resolves (the ledger changed while this request was computed). The body carries the named month as yyyy-MM — a
// pay month, never an employment date — plus the members every sibling body has (success, error, kind). The
// sentence is fixed per kind: no employee id and no date. Shared by /calculate-and-export (admission and the
// export's under-lock recheck) and /recalculate (admission and the correction's under-lock recheck).
//
// S146 Step 7a (R-56): the refusal is logged first, as a Warning on the caller's FlexLedger-category logger, with
// the exception, its kind, the route that answered (calculate-and-export admission | calculate-and-export export |
// recalculate), the named month and the diagnostic message, which never reaches the response. A refusal is by
// design a non-event (R-14), so this is a diagnosability line, not an audit row. The 409 body is unchanged.
static IResult FlexLedgerRefused(ILogger logger, FlexLedgerRefusalException ex, string route)
{
    logger.LogWarning(ex, "Flex ledger refusal {Kind} on {Route}, month {Month}: {Diagnostic}",
        ex.Kind, route, ex.MonthText, ex.Message);
    return Results.Json(new
    {
        success = false,
        error = ex.ErrorSentence,
        kind = ex.Kind,
        month = ex.MonthText
    }, statusCode: 409);
}

// S148 PIL (B-2; batch-D ruling 3) — the ONE response for a refusal of the pay-inputs recheck (PayInputsChangedException):
// the inputs a calculation used changed while it was being recorded, so the export or the correction rolled back. 409
// because a retry resolves it: it calculates on the new inputs. The body carries the recorded month as yyyy-MM (a pay
// month, never an employment date or a value) and the route's fixed sentence (contract), no employee id and no date.
// Logged first as a Warning with the kind, the route, the month and the diagnostic (the first difference), which never
// reaches the response (the R-56 precedent above). Shared by /calculate-and-export's export and /recalculate.
static IResult PayInputsChanged(ILoggerFactory loggerFactory, PayInputsChangedException ex, string route)
{
    loggerFactory.CreateLogger("StatsTid.Integrations.Payroll.PayInputs").LogWarning(
        ex, "Pay-inputs recheck refusal {Kind} on {Route}, month {Month}: {Diagnostic}",
        PayInputsChangedException.KindValue, route, ex.MonthText, ex.Message);
    return Results.Json(new
    {
        success = false,
        error = ex.ErrorSentence,
        kind = PayInputsChangedException.KindValue,
        month = ex.MonthText
    }, statusCode: 409);
}

// The success body of /calculate-and-export: the result exactly as Results.Ok(result) would serialize it (the host's own
// JSON options), plus exportId (null when no record was written), delivery (where the month's messages to payroll stand)
// and, only for a month whose flex is not tracked, flexNote (R-14 cases 3a and 3b). Built from the serialized result
// rather than a hand-listed copy of its members, so a member added to PeriodCalculationResult later can never be left out.
static IResult ExportRecorded(
    HttpContext httpContext, PeriodCalculationResult result, string? exportId, string delivery, string? flexNote)
{
    var jsonOptions = httpContext.RequestServices
        .GetRequiredService<Microsoft.Extensions.Options.IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>()
        .Value.SerializerOptions;
    var body = System.Text.Json.JsonSerializer.SerializeToNode(result, jsonOptions)!.AsObject();
    body["exportId"] = exportId;
    body["delivery"] = delivery;
    if (flexNote is not null)
        body["flexNote"] = flexNote;
    return Results.Ok(body);
}

public sealed class CalculateAndExportRequest
{
    public required EmploymentProfile Profile { get; init; }

    /// <summary>
    /// NOT AN INPUT (S145 / TASK-14508, R14). Payroll reads the employee's recorded hours itself.
    /// Optional so that callers built for the old contract, which send an empty list, still bind; an
    /// absent or empty list is accepted, a NON-EMPTY list is refused with 400
    /// <c>payroll-entries-not-accepted</c> (never silently ignored).
    /// </summary>
    public List<TimeEntry>? Entries { get; init; }

    /// <summary>NOT AN INPUT (S145 / TASK-14508, R14) — as <see cref="Entries"/>.</summary>
    public List<AbsenceEntry>? Absences { get; init; }

    public required DateOnly PeriodStart { get; init; }
    public required DateOnly PeriodEnd { get; init; }

    /// <summary>
    /// NOT AN INPUT (S146 / TASK-14605, R-14). The month's opening flex balance is derived from the recorded
    /// ledger. Nullable so that an absent or null field still binds; ANY value (0 included) is refused with 400
    /// <c>payroll-opening-balance-not-accepted</c> before anything is read, calculated or written.
    /// </summary>
    public decimal? PreviousFlexBalance { get; init; }
}

public sealed class RecalculateRequest
{
    public required EmploymentProfile Profile { get; init; }

    /// <summary>
    /// NOT AN INPUT (S145 / TASK-14508, R14). The recalculation reads the employee's current recorded
    /// hours itself. An absent or empty list is accepted; a NON-EMPTY list is refused with 400
    /// <c>payroll-entries-not-accepted</c> before anything is read or written.
    /// </summary>
    public List<TimeEntry>? Entries { get; init; }

    /// <summary>NOT AN INPUT (S145 / TASK-14508, R14) — as <see cref="Entries"/>.</summary>
    public List<AbsenceEntry>? Absences { get; init; }

    public required DateOnly PeriodStart { get; init; }
    public required DateOnly PeriodEnd { get; init; }

    /// <summary>
    /// NOT AN INPUT (S146 / TASK-14605, R-14) — as <see cref="CalculateAndExportRequest.PreviousFlexBalance"/>: the
    /// recalculation derives the opening from the recorded ledger; any value is refused with 400
    /// <c>payroll-opening-balance-not-accepted</c> before anything is read or written.
    /// </summary>
    public decimal? PreviousFlexBalance { get; init; }

    /// <summary>
    /// DEPRECATED (S90 / TASK-9004 / B3). The correction diff baseline is now read from
    /// <c>payroll_export_records.current_effective_lines</c>, NOT from the request body — so a
    /// SECOND correction diffs against the FIRST correction's result (no double-count), and the
    /// manifest does not have to be re-supplied (and could not be kept correct caller-side anyway).
    /// Retained as an OPTIONAL field so pre-S90 callers that still send it deserialize without error;
    /// the value is IGNORED.
    /// </summary>
    public List<PayrollExportLine>? PreviousExportLines { get; init; }

    public required string Reason { get; init; }
    public Guid? IdempotencyToken { get; init; }

    /// <summary>
    /// When an OK version transition occurs mid-period, this is the date on which
    /// the new OK version takes effect. Entries before this date use PreviousOkVersion;
    /// entries on or after use Profile.OkVersion. Null means no version split.
    /// </summary>
    public DateOnly? OkTransitionDate { get; init; }

    /// <summary>
    /// The old OK version that applied before OkTransitionDate.
    /// Required when OkTransitionDate is set; ignored otherwise.
    /// </summary>
    public string? PreviousOkVersion { get; init; }
}

// Program is internal by design: in the test projects, `Program` means Backend.Api's public Program
// alone. ASP.NET Core's PublicProgramSourceGenerator makes a top-level Program public unless the app
// declares Program itself, so this declaration keeps it internal (ADR-045).
internal partial class Program { }
