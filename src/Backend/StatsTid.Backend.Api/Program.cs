using System.Text.Json;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;
using StatsTid.Auth;
using StatsTid.Backend.Api;
using StatsTid.Backend.Api.AuditMappers;
using StatsTid.Backend.Api.Endpoints;
using StatsTid.Backend.Api.Http;
using StatsTid.Backend.Api.Validators;
using StatsTid.Infrastructure;
using StatsTid.Infrastructure.Audit;
using StatsTid.Infrastructure.Outbox;
using StatsTid.Infrastructure.Security;
using StatsTid.SharedKernel.Audit;
using StatsTid.SharedKernel.Calendar;
using StatsTid.SharedKernel.Events;
using StatsTid.SharedKernel.Interfaces;

// ── S142 / TASK-14211a (owner ruling OQ-11) — the Copenhagen time-zone startup gate. ──
// FIRST statement of the composition root: before the builder, before configuration, before DI.
// If this host cannot answer "which calendar day is it in Copenhagen?", it must not start.
//
// Why refusing to boot is CORRECT here rather than an availability regression: since S142 every
// BUSINESS DATE in StatsTid — employment start/end, the §21 stk.2 vacation-transfer deadline,
// settlement and leaver boundaries — is the Europe/Copenhagen calendar day, not the UTC one. All
// users are Danish, and 00:30 Copenhagen in summer is 22:30 UTC the PREVIOUS day. A host that
// silently fell back to UTC (as CopenhagenBusinessDate used to) would record those dates one day
// early with no signal anywhere. Domain correctness is an inviolable invariant; availability is
// not on the trade-off list. The owner was put this exact trade and ruled: refuse the start.
//
// The probe checks BOTH seasonal offsets (+01:00 CET and +02:00 CEST), so it rejects UTC, a zone
// hardcoded to +01:00 (the original QUAL-005 bug) and one hardcoded to +02:00 alike — a
// winter-only check would have been passed by the very defect it exists to catch. The exception
// message names the zone, both observed offsets and the host fix (tzdata / ICU); an unhandled
// throw here exits the process non-zero with that message on stderr, which is exactly the loud
// signal a slim container image would otherwise have swallowed.
//
// It runs before the `--openapi` doc-only entrypoint too, on purpose: spec generation is a boot,
// and a host too degraded to run is too degraded to describe the API it would have served.
CopenhagenBusinessDate.EnsureHostZoneResolves();

var builder = WebApplication.CreateBuilder(args);

// QUAL-008 render fold-in — the correlation id is an ambient log SCOPE (CorrelationIdMiddleware),
// but the DEFAULT console sink renders scopes only when IncludeScopes is enabled. Turning it on
// here makes every request-scoped log line carry CorrelationId in the console output. Structured
// sinks (Serilog/OpenTelemetry) capture scopes without this; this closes it for the default sink.
builder.Logging.AddSimpleConsole(options => options.IncludeScopes = true);

var connectionString = builder.Configuration.GetConnectionString("EventStore")
    ?? "Host=localhost;Port=5432;Database=statstid;Username=statstid;Password=statstid_dev";

// ── Infrastructure ──
builder.Services.AddSingleton(new DbConnectionFactory(connectionString));

// ── Outbox: dual-binding per ADR-018 D3 + per-service publisher per D2/D6 ──
// PostgresEventStore is the single concrete implementing both IEventStore (read +
// publisher-side append) and IOutboxEnqueue (state-change-site in-tx enqueue).
// The OutboxServiceContext stamps service_id on each enqueued row so the per-
// service OutboxPublisher partitions cleanly. Backend.Api owns Backend's streams
// per ADR-018 D6 stream-ownership table.
builder.Services.AddSingleton(new OutboxServiceContext("backend-api"));
builder.Services.AddSingleton<PostgresEventStore>(sp => new PostgresEventStore(
    sp.GetRequiredService<DbConnectionFactory>(),
    sp.GetRequiredService<OutboxServiceContext>()));
builder.Services.AddSingleton<IEventStore>(sp => sp.GetRequiredService<PostgresEventStore>());
builder.Services.AddSingleton<IOutboxEnqueue>(sp => sp.GetRequiredService<PostgresEventStore>());
builder.Services.AddHostedService<OutboxPublisher>();
builder.Services.AddHostedService<DelegationExpiryService>();
builder.Services.AddHostedService<SettlementCloseService>(); // S68 ADR-033 slice 1a — period-close poller

builder.Services.AddHttpClient();

// ── OpenAPI (S111 / TASK-11101) — DOCUMENT GENERATION ONLY (no Swagger UI exposed in prod —
//    Program.cs never calls UseSwagger/UseSwaggerUI). The schema source for the Fork-B typed client. ──
// Swashbuckle names schema properties with the JSON options the app serializes with: in this
// minimal-API host (MVC is not registered) those are the Http.Json options, whose
// JsonSerializerDefaults.Web default is camelCase — the runtime's own naming, so schema names match
// the wire bytes. Swashbuckle reads Microsoft.AspNetCore.Mvc.JsonOptions only when MVC is
// registered, so the line below shapes neither this app's document nor its runtime serialization.
builder.Services.Configure<Microsoft.AspNetCore.Mvc.JsonOptions>(o =>
    o.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "StatsTid Backend API", Version = "v1" });
    // Nullability from the C# nullable annotations: a nullable scalar member (`string?`, `int?`) gets
    // nullable: true, a non-nullable reference member does not, and a nullable complex member stays a
    // bare $ref, which ResponseStrictTypesFilter wraps (Swashbuckle's
    // JsonSerializerDataContractResolver.IsNullable, applied per property in
    // SchemaGenerator.GenerateSchemaForMember). It marks NO member required: that is
    // NonNullableReferenceTypesAsRequired, not set here (SchemaGenerator.CreateObjectSchema).
    // `required` in the document comes from ResponseStrictTypesFilter on response schemas, and on
    // request schemas only from C# `required` (or [Required]/[JsonRequired]) members. The
    // spec≡runtime gate's nullability check rides this.
    options.SupportNonNullableReferenceTypes();
    // Full-name schema ids — unique across the ~90-endpoint surface (private nested request DTOs in
    // different files share simple names; a collision would crash GetSwagger).
    options.CustomSchemaIds(t => t.FullName!.Replace("+", "."));
    // S113 / TASK-11300 (PAT-012 strict-types) — ONE shared instance registered as BOTH halves:
    // the ISchemaFilter records schemaId→CLR type while schemas generate; the IDocumentFilter then
    // applies required-strictness + [AllowedValues] enums over the response-reachable closure ONLY
    // (request schemas untouched — see the class doc for the truthfulness basis + overlap policy).
    // This single AddSwaggerGen config serves EVERY generation path by construction: the --openapi
    // entrypoint (OpenApiSpecGenerator resolves ISwaggerProvider from this same DI container) and
    // any future UseSwagger — there is no second Swagger configuration anywhere.
    var strictTypes = new ResponseStrictTypesFilter();
    options.SchemaGeneratorOptions.SchemaFilters.Add(strictTypes);
    options.SwaggerGeneratorOptions.DocumentFilters.Add(strictTypes);
});

// ── S73 / TASK-7300 (R1 + R1a) — the NAMED rule-engine client ──
// ONE mechanism for backend→rule-engine auth carriage: all four call families
// (SkemaEndpoints validate-entitlement ×2, ComplianceEndpoints check-compliance,
// OvertimeEndpoints check-overtime-governance) resolve CreateClient(RuleEngineClient.Name).
// The RuleEngineHeaderForwardingHandler forwards the inbound Authorization +
// X-Correlation-Id (FORWARD-when-actor-exists / MINT-when-no-HttpContext partition —
// see the handler doc). R1a: the handler attaches ONLY to this named client — never the
// default builder above, so non-rule-engine outbound clients never carry the user bearer.
builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<RuleEngineHeaderForwardingHandler>();
builder.Services.AddHttpClient(RuleEngineClient.Name, (sp, client) =>
    {
        var config = sp.GetRequiredService<IConfiguration>();
        client.BaseAddress = new Uri(
            config[RuleEngineClient.BaseUrlConfigKey] ?? RuleEngineClient.DefaultBaseUrl);
    })
    .AddHttpMessageHandler<RuleEngineHeaderForwardingHandler>();

// ── Security ──
builder.Services.AddStatsTidJwtAuth(builder.Configuration, builder.Environment);
builder.Services.AddStatsTidPolicies();
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddSingleton<OrgScopeValidator>();

// ── Repositories ──
builder.Services.AddSingleton<AuditLogRepository>();
builder.Services.AddSingleton<UserRepository>();
builder.Services.AddSingleton<RoleAssignmentRepository>();
builder.Services.AddSingleton<OrganizationRepository>();
builder.Services.AddSingleton<LocalConfigurationRepository>();
builder.Services.AddSingleton<LocalAgreementProfileRepository>();
builder.Services.AddSingleton<ApprovalPeriodRepository>();
builder.Services.AddSingleton<ProjectRepository>();
builder.Services.AddSingleton<SkemaRowPreferenceRepository>(); // S72 / TASK-7201 — R4 row-preference container + absence selections
builder.Services.AddSingleton<AbsenceTypeVisibilityRepository>();
builder.Services.AddSingleton<CustomaryDayRepository>();
builder.Services.AddSingleton<AgreementConfigRepository>();
builder.Services.AddSingleton<PositionOverrideRepository>();
builder.Services.AddSingleton<WageTypeMappingRepository>();
builder.Services.AddSingleton<EntitlementConfigRepository>();
builder.Services.AddSingleton<EmployeeProfileRepository>();
builder.Services.AddSingleton<UserAgreementCodeRepository>();
builder.Services.AddSingleton<UserOrganisationRepository>(); // S148 C-13 — the dated organisation's writer (user create, user edit)
builder.Services.AddSingleton<EmployeeHrFactsRepository>(); // S148 C-11 — the dated HR facts (overtime regime, flex membership)
builder.Services.AddSingleton<EmployeeHrFactsResolver>();   // S148 C-11 — the HR facts as of a day
builder.Services.AddSingleton<FlexCapExceptionRepository>(); // ADR-043 D6 (HRP-029) — a manager's flex-cap exceptions, one person and one month
builder.Services.AddSingleton<IEmploymentProfileResolver, EmploymentProfileResolver>();
// S146 / TASK-14602 (QUAL-198) — the team overview's one-query read of every roster employee's
// part-time fraction at month end. Registered under its INTERFACE so a test host can swap in one
// that throws (RemoveAll + AddSingleton) and prove the overview falls back to fraction 1.0 instead
// of answering 500. Stateless over the connection factory ⇒ singleton-safe. Required, not optional:
// the team-overview handler takes it as a parameter, and an unregistered complex parameter on a
// MapGet fails at endpoint-mapping time (see the EmploymentHistoryReadRepository note below).
builder.Services.AddSingleton<IPartTimeFractionBatchReader, PartTimeFractionBatchReader>();
// S146 / TASK-14607 (refinement C5) — the flex ledger's read-only view: each employee's latest
// RECORDED flex closing on the Payroll-owned payroll_export_records (ADR-034 D4: the Backend reads
// it, never writes it). /summary and the year overview take it as a handler parameter (so it must
// be registered — an unregistered complex parameter on a MapGet fails at endpoint-mapping time, see
// the EmploymentHistoryReadRepository note below); the team overview calls its static batch read on
// its own open connection. Stateless over the connection factory ⇒ singleton-safe.
builder.Services.AddSingleton<FlexLedgerReadRepository>();
// S136 / ADR-040 D1 — employment-window fact resolver, dual-binding per the IOutboxEnqueue
// pattern: one concrete, exposed as the SharedKernel self-managed surface AND the
// Infrastructure in-tx surface (the D3 strand/re-hire guards read in-lock through the
// latter). Backend host only; the Payroll host waits for Increment 2 by design.
builder.Services.AddSingleton<EmploymentWindowResolver>();
builder.Services.AddSingleton<IEmploymentWindowResolver>(sp => sp.GetRequiredService<EmploymentWindowResolver>());
builder.Services.AddSingleton<IEmploymentWindowResolverInTx>(sp => sp.GetRequiredService<EmploymentWindowResolver>());
builder.Services.AddSingleton<EntitlementBalanceRepository>();
builder.Services.AddSingleton<TimeEntryProjectionRepository>();
builder.Services.AddSingleton<AbsenceProjectionRepository>();
builder.Services.AddSingleton<WorkTimeProjectionRepository>();
builder.Services.AddSingleton<CompensatoryRestRepository>();
builder.Services.AddSingleton<OvertimeBalanceRepository>();
builder.Services.AddSingleton<OvertimePreApprovalRepository>();
builder.Services.AddSingleton<AuditProjectionRepository>();
builder.Services.AddSingleton<ReportingLineRepository>();
builder.Services.AddSingleton<UnitRepository>(); // S104 ADR-038 D3/D8 — typed units hierarchy + leaders (structure-only, ZERO scope per D5)
builder.Services.AddSingleton<ManagerVikarRepository>(); // S74 ADR-027 Phase 5 — approver-owned vikar storage
builder.Services.AddSingleton<DesignatedApproverAuthorizer>(); // S74 / TASK-7402 — the ONE R5 canonical approve-authority predicate (A3, ADR-027 D4)
builder.Services.AddSingleton<EmployeeEntitlementEligibilityRepository>(); // S59
builder.Services.AddSingleton<VacationTransferAgreementRepository>(); // S68 ADR-033 slice 1a
builder.Services.AddSingleton<VacationSettlementRepository>(); // S68 ADR-033 slice 1a
// S138 / TASK-13803 (ADR-040 D8, Increment 3) — the HR backdate diagnostic worklist. Stateless over the
// DI'd outbox + audit-projection mapper/repo (the EmploymentEndDateLifecycleWriter shape) ⇒ singleton-safe.
builder.Services.AddSingleton<HrBackdateWorklistRepository>();
// The three HR follow-up READ repositories. None writes anything, anywhere: they are diagnostic
// reads over facts other contexts own. None holds a clock — "today" is computed once per request
// in the endpoint and threaded in (PAT-028) — so all are singleton-safe.
builder.Services.AddSingleton<HrFollowUpSettlementReadRepository>(); // TASK-14003 — HRP-005/005b/007/010; stateless over the connection factory + the settlement service's read-only valuation entry point ⇒ singleton-safe
builder.Services.AddSingleton<VacationDebtDecisionRepository>();
builder.Services.AddSingleton<VacationDebtReader>(); // days owed from finished vacation years; the one of these that reads the clock itself
builder.Services.AddSingleton<HrFollowUpApprovalReadRepository>();  // TASK-14004 — HRP-011/012/013/014/015/022
builder.Services.AddSingleton<HrFollowUpPayrollReadRepository>();   // what payroll has not received (ADR-034 D4)
// S141 / TASK-14113 (refinement C2) — the employment-history range reads. Read-only, no clock, no
// state beyond the connection factory ⇒ singleton-safe. (HrFollowUpApprovalReadRepository above also
// holds the singleton ReportingLineRepository for the HRP-013 walk, never its clock: still singleton-safe.)
//
// NOT optional bookkeeping, and the sprint plan was WRONG to frame it as such. Minimal APIs infer an
// unregistered complex parameter as a BODY parameter, and an inferred body on a MapGet throws at
// ENDPOINT-MAPPING time — before any request is served. So without this line the OpenAPI generator
// fails, its CI sync gate fails, and EVERY Docker-gated test in the suite fails at host boot, not
// merely this endpoint's. One service, not the two the plan anticipated: a single read repository
// serves both range reads, because they share the window predicate and must never disagree about
// what "inside the window" means.
builder.Services.AddSingleton<EmploymentHistoryReadRepository>();   // TASK-14113 — C2 employment history
builder.Services.AddSingleton<IAuditProjectionMapperRegistry, AuditProjectionMapperRegistry>();
// S44 TASK-4407..4412 — 6 IAuditProjectionMapper<T> + 6 RegisteredAuditEventType marker pairs.
// Mapper + marker registered together so the registry's RegisteredEventTypeNames filter
// matches the set of mappers actually wired. Adding 6 mappers without their marker would
// leave the backfill blind to them; adding markers without mappers would log NoMapper.
builder.Services.AddSingleton<IAuditProjectionMapper<OrganizationCreated>, OrganizationCreatedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(OrganizationCreated), nameof(OrganizationCreated)));
builder.Services.AddSingleton<IAuditProjectionMapper<OrganizationUpdated>, OrganizationUpdatedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(OrganizationUpdated), nameof(OrganizationUpdated)));
// S98 ADR-035 — GlobalAdmin org-structure ops (soft-delete + re-parent). TENANT_TARGETED;
// target_org_id = the org being deleted/moved (from event payload). Mapper + marker registered
// together (the registry's RegisteredEventTypeNames filter matches the wired mappers).
builder.Services.AddSingleton<IAuditProjectionMapper<OrganizationDeleted>, OrganizationDeletedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(OrganizationDeleted), nameof(OrganizationDeleted)));
builder.Services.AddSingleton<IAuditProjectionMapper<OrganizationMoved>, OrganizationMovedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(OrganizationMoved), nameof(OrganizationMoved)));
builder.Services.AddSingleton<IAuditProjectionMapper<UserCreated>, UserCreatedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(UserCreated), nameof(UserCreated)));
builder.Services.AddSingleton<IAuditProjectionMapper<UserUpdated>, UserUpdatedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(UserUpdated), nameof(UserUpdated)));
builder.Services.AddSingleton<IAuditProjectionMapper<RoleAssignmentGranted>, RoleAssignmentGrantedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(RoleAssignmentGranted), nameof(RoleAssignmentGranted)));
builder.Services.AddSingleton<IAuditProjectionMapper<RoleAssignmentRevoked>, RoleAssignmentRevokedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(RoleAssignmentRevoked), nameof(RoleAssignmentRevoked)));
// S44b TASK-44B-02..05 — 16 IAuditProjectionMapper<T> + 16 RegisteredAuditEventType marker pairs.
// AgreementConfig family (5)
builder.Services.AddSingleton<IAuditProjectionMapper<AgreementConfigCreated>, AgreementConfigCreatedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(AgreementConfigCreated), nameof(AgreementConfigCreated)));
builder.Services.AddSingleton<IAuditProjectionMapper<AgreementConfigUpdated>, AgreementConfigUpdatedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(AgreementConfigUpdated), nameof(AgreementConfigUpdated)));
builder.Services.AddSingleton<IAuditProjectionMapper<AgreementConfigPublished>, AgreementConfigPublishedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(AgreementConfigPublished), nameof(AgreementConfigPublished)));
builder.Services.AddSingleton<IAuditProjectionMapper<AgreementConfigArchived>, AgreementConfigArchivedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(AgreementConfigArchived), nameof(AgreementConfigArchived)));
builder.Services.AddSingleton<IAuditProjectionMapper<AgreementConfigCloned>, AgreementConfigClonedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(AgreementConfigCloned), nameof(AgreementConfigCloned)));
// Period family (5)
builder.Services.AddSingleton<IAuditProjectionMapper<PeriodSubmitted>, PeriodSubmittedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(PeriodSubmitted), nameof(PeriodSubmitted)));
builder.Services.AddSingleton<IAuditProjectionMapper<PeriodApproved>, PeriodApprovedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(PeriodApproved), nameof(PeriodApproved)));
builder.Services.AddSingleton<IAuditProjectionMapper<PeriodRejected>, PeriodRejectedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(PeriodRejected), nameof(PeriodRejected)));
builder.Services.AddSingleton<IAuditProjectionMapper<PeriodEmployeeApproved>, PeriodEmployeeApprovedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(PeriodEmployeeApproved), nameof(PeriodEmployeeApproved)));
builder.Services.AddSingleton<IAuditProjectionMapper<PeriodReopened>, PeriodReopenedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(PeriodReopened), nameof(PeriodReopened)));
// S148 / TASK-14840 (addendum A1 D-5, NR-A5) — the three Skema cell clears: one audit row each, written
// by the Skema save in its own transaction; the startup audit backfill picks them up from the event store.
builder.Services.AddSingleton<IAuditProjectionMapper<TimeEntryCleared>, TimeEntryClearedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(TimeEntryCleared), nameof(TimeEntryCleared)));
builder.Services.AddSingleton<IAuditProjectionMapper<AbsenceCleared>, AbsenceClearedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(AbsenceCleared), nameof(AbsenceCleared)));
builder.Services.AddSingleton<IAuditProjectionMapper<WorkTimeCleared>, WorkTimeClearedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(WorkTimeCleared), nameof(WorkTimeCleared)));
// Overtime family (3)
builder.Services.AddSingleton<IAuditProjectionMapper<OvertimePreApprovalCreated>, OvertimePreApprovalCreatedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(OvertimePreApprovalCreated), nameof(OvertimePreApprovalCreated)));
builder.Services.AddSingleton<IAuditProjectionMapper<OvertimePreApprovalApproved>, OvertimePreApprovalApprovedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(OvertimePreApprovalApproved), nameof(OvertimePreApprovalApproved)));
builder.Services.AddSingleton<IAuditProjectionMapper<OvertimePreApprovalRejected>, OvertimePreApprovalRejectedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(OvertimePreApprovalRejected), nameof(OvertimePreApprovalRejected)));
// UserAgreementCode family (3)
builder.Services.AddSingleton<IAuditProjectionMapper<UserAgreementCodeChanged>, UserAgreementCodeChangedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(UserAgreementCodeChanged), nameof(UserAgreementCodeChanged)));
builder.Services.AddSingleton<IAuditProjectionMapper<UserAgreementCodeSeeded>, UserAgreementCodeSeededAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(UserAgreementCodeSeeded), nameof(UserAgreementCodeSeeded)));
builder.Services.AddSingleton<IAuditProjectionMapper<UserAgreementCodeSuperseded>, UserAgreementCodeSupersededAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(UserAgreementCodeSuperseded), nameof(UserAgreementCodeSuperseded)));
// S44c TASK-44C-01..06 — 25 IAuditProjectionMapper<T> + 25 RegisteredAuditEventType marker pairs.
// PositionOverride family (4)
builder.Services.AddSingleton<IAuditProjectionMapper<PositionOverrideCreated>, PositionOverrideCreatedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(PositionOverrideCreated), nameof(PositionOverrideCreated)));
builder.Services.AddSingleton<IAuditProjectionMapper<PositionOverrideUpdated>, PositionOverrideUpdatedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(PositionOverrideUpdated), nameof(PositionOverrideUpdated)));
builder.Services.AddSingleton<IAuditProjectionMapper<PositionOverrideActivated>, PositionOverrideActivatedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(PositionOverrideActivated), nameof(PositionOverrideActivated)));
builder.Services.AddSingleton<IAuditProjectionMapper<PositionOverrideDeactivated>, PositionOverrideDeactivatedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(PositionOverrideDeactivated), nameof(PositionOverrideDeactivated)));
// WageTypeMapping family (4)
builder.Services.AddSingleton<IAuditProjectionMapper<WageTypeMappingCreated>, WageTypeMappingCreatedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(WageTypeMappingCreated), nameof(WageTypeMappingCreated)));
builder.Services.AddSingleton<IAuditProjectionMapper<WageTypeMappingUpdated>, WageTypeMappingUpdatedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(WageTypeMappingUpdated), nameof(WageTypeMappingUpdated)));
builder.Services.AddSingleton<IAuditProjectionMapper<WageTypeMappingDeleted>, WageTypeMappingDeletedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(WageTypeMappingDeleted), nameof(WageTypeMappingDeleted)));
builder.Services.AddSingleton<IAuditProjectionMapper<WageTypeMappingSuperseded>, WageTypeMappingSupersededAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(WageTypeMappingSuperseded), nameof(WageTypeMappingSuperseded)));
// EntitlementConfig family (4 — incl Seeded, mapper-only)
builder.Services.AddSingleton<IAuditProjectionMapper<EntitlementConfigSeeded>, EntitlementConfigSeededAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(EntitlementConfigSeeded), nameof(EntitlementConfigSeeded)));
builder.Services.AddSingleton<IAuditProjectionMapper<EntitlementConfigCreated>, EntitlementConfigCreatedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(EntitlementConfigCreated), nameof(EntitlementConfigCreated)));
builder.Services.AddSingleton<IAuditProjectionMapper<EntitlementConfigSuperseded>, EntitlementConfigSupersededAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(EntitlementConfigSuperseded), nameof(EntitlementConfigSuperseded)));
builder.Services.AddSingleton<IAuditProjectionMapper<EntitlementConfigSoftDeleted>, EntitlementConfigSoftDeletedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(EntitlementConfigSoftDeleted), nameof(EntitlementConfigSoftDeleted)));
// EmployeeProfile family (5 since S141 / TASK-14104 — the fifth is the retirement of a SCHEDULED
// change, which owner ruling OQ-5 (a) requires to be audited in its own right: deleting a profile
// destroys any change a colleague dated ahead, and a row that was audited into existence must not
// vanish unrecorded).
builder.Services.AddSingleton<IAuditProjectionMapper<EmployeeProfileCreated>, EmployeeProfileCreatedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(EmployeeProfileCreated), nameof(EmployeeProfileCreated)));
builder.Services.AddSingleton<IAuditProjectionMapper<EmployeeProfileUpdated>, EmployeeProfileUpdatedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(EmployeeProfileUpdated), nameof(EmployeeProfileUpdated)));
builder.Services.AddSingleton<IAuditProjectionMapper<EmployeeProfileSuperseded>, EmployeeProfileSupersededAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(EmployeeProfileSuperseded), nameof(EmployeeProfileSuperseded)));
builder.Services.AddSingleton<IAuditProjectionMapper<EmployeeProfileSoftDeleted>, EmployeeProfileSoftDeletedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(EmployeeProfileSoftDeleted), nameof(EmployeeProfileSoftDeleted)));
builder.Services.AddSingleton<IAuditProjectionMapper<EmployeeProfileScheduledChangeRetired>, EmployeeProfileScheduledChangeRetiredAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(EmployeeProfileScheduledChangeRetired), nameof(EmployeeProfileScheduledChangeRetired)));
// S66 / TASK-6604 (ADR-032 D4) — profile-change revaluation balance event (emitted from the
// EmployeeProfile PUT tx onto the employee-{id} stream). TENANT_TARGETED; target = employee_id.
builder.Services.AddSingleton<IAuditProjectionMapper<EntitlementBalanceRevalued>, EntitlementBalanceRevaluedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(EntitlementBalanceRevalued), nameof(EntitlementBalanceRevalued)));
// Local config family (2 — LocalConfigurationChanged is mapper-only)
builder.Services.AddSingleton<IAuditProjectionMapper<LocalAgreementProfileChanged>, LocalAgreementProfileChangedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(LocalAgreementProfileChanged), nameof(LocalAgreementProfileChanged)));
builder.Services.AddSingleton<IAuditProjectionMapper<LocalConfigurationChanged>, LocalConfigurationChangedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(LocalConfigurationChanged), nameof(LocalConfigurationChanged)));
// ADR-024 events (7 — all mapper-only, no emit sites)
builder.Services.AddSingleton<IAuditProjectionMapper<RoleConfigOverrideCreated>, RoleConfigOverrideCreatedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(RoleConfigOverrideCreated), nameof(RoleConfigOverrideCreated)));
builder.Services.AddSingleton<IAuditProjectionMapper<RoleConfigOverrideUpdated>, RoleConfigOverrideUpdatedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(RoleConfigOverrideUpdated), nameof(RoleConfigOverrideUpdated)));
builder.Services.AddSingleton<IAuditProjectionMapper<RoleConfigOverrideSuperseded>, RoleConfigOverrideSupersededAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(RoleConfigOverrideSuperseded), nameof(RoleConfigOverrideSuperseded)));
builder.Services.AddSingleton<IAuditProjectionMapper<RoleConfigOverrideSoftDeleted>, RoleConfigOverrideSoftDeletedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(RoleConfigOverrideSoftDeleted), nameof(RoleConfigOverrideSoftDeleted)));
builder.Services.AddSingleton<IAuditProjectionMapper<MerarbejdeDiscretionary>, MerarbejdeDiscretionaryAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(MerarbejdeDiscretionary), nameof(MerarbejdeDiscretionary)));
builder.Services.AddSingleton<IAuditProjectionMapper<OvertimeNecessityAcknowledged>, OvertimeNecessityAcknowledgedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(OvertimeNecessityAcknowledged), nameof(OvertimeNecessityAcknowledged)));
builder.Services.AddSingleton<IAuditProjectionMapper<ConfigBugCorrected>, ConfigBugCorrectedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(ConfigBugCorrected), nameof(ConfigBugCorrected)));
// S45 — cross-process mapper (lives in Infrastructure, not Backend.Api)
builder.Services.AddSingleton<IAuditProjectionMapper<RetroactiveCorrectionRequested>, StatsTid.Infrastructure.AuditMappers.RetroactiveCorrectionRequestedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(RetroactiveCorrectionRequested), nameof(RetroactiveCorrectionRequested)));
// S48 ADR-027 — reporting-line audit mappers
builder.Services.AddSingleton<IAuditProjectionMapper<ReportingLineAssigned>, ReportingLineAssignedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(ReportingLineAssigned), nameof(ReportingLineAssigned)));
builder.Services.AddSingleton<IAuditProjectionMapper<ReportingLineSuperseded>, ReportingLineSupersededAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(ReportingLineSuperseded), nameof(ReportingLineSuperseded)));
// S49 TASK-4908 — bulk import audit mapper
builder.Services.AddSingleton<IAuditProjectionMapper<ReportingLineBulkImported>, ReportingLineBulkImportedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(ReportingLineBulkImported), nameof(ReportingLineBulkImported)));
// S74 ADR-027 Phase 5 — manager_vikar lifecycle audit mappers (Infrastructure-located, cross-process:
// ManagerVikarEnded is also emitted by the DelegationExpiryService BackgroundService in Infrastructure).
// ManagerVikarCreated from POST /delegate; ManagerVikarEnded from DELETE /delegate + expiry close (SPRINT-74 R4).
builder.Services.AddSingleton<IAuditProjectionMapper<ManagerVikarCreated>, StatsTid.Infrastructure.AuditMappers.ManagerVikarCreatedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(ManagerVikarCreated), nameof(ManagerVikarCreated)));
builder.Services.AddSingleton<IAuditProjectionMapper<ManagerVikarEnded>, StatsTid.Infrastructure.AuditMappers.ManagerVikarEndedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(ManagerVikarEnded), nameof(ManagerVikarEnded)));
// S97 ADR-035 — UserEnhederChanged audit mapper. TENANT_TARGETED; target org from
// context.ResolvedTargetOrgId (the user's primary_org). S103 / TASK-10304 (ADR-038 D10): NO writer
// emits UserEnhederChanged anymore (the legacy tag model is dropped), but the mapper + its
// registration STAY name-keyed for replay-safety of any historical stream.
builder.Services.AddSingleton<IAuditProjectionMapper<UserEnhederChanged>, UserEnhederChangedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(UserEnhederChanged), nameof(UserEnhederChanged)));
// S59 ADR-029 — per-employee entitlement eligibility (mapper lives in Infrastructure, cross-process)
builder.Services.AddSingleton<IAuditProjectionMapper<EmployeeEntitlementEligibilitySet>, StatsTid.Infrastructure.AuditMappers.EmployeeEntitlementEligibilitySetAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(EmployeeEntitlementEligibilitySet), nameof(EmployeeEntitlementEligibilitySet)));
// S68 ADR-033 slice 1a — vacation-settlement audit mappers (Infrastructure-located, cross-process; dispatched from the SettlementCloseService BackgroundService)
builder.Services.AddSingleton<IAuditProjectionMapper<VacationCarryoverExecuted>, StatsTid.Infrastructure.AuditMappers.VacationCarryoverExecutedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(VacationCarryoverExecuted), nameof(VacationCarryoverExecuted)));
builder.Services.AddSingleton<IAuditProjectionMapper<VacationAutoPaidOut>, StatsTid.Infrastructure.AuditMappers.VacationAutoPaidOutAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(VacationAutoPaidOut), nameof(VacationAutoPaidOut)));
builder.Services.AddSingleton<IAuditProjectionMapper<VacationForfeitedToFeriefond>, StatsTid.Infrastructure.AuditMappers.VacationForfeitedToFeriefondAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(VacationForfeitedToFeriefond), nameof(VacationForfeitedToFeriefond)));
builder.Services.AddSingleton<IAuditProjectionMapper<SettlementManualReviewFlagged>, StatsTid.Infrastructure.AuditMappers.SettlementManualReviewFlaggedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(SettlementManualReviewFlagged), nameof(SettlementManualReviewFlagged)));
// S80 ADR-033 slice 2 — særlige-feriedage §15 stk.2/§17 godtgørelse audit mapper (Infrastructure-located,
// cross-process; SaerligeFeriedagePaidOut from the SPECIAL_HOLIDAY godtgørelse close — SPRINT-80 R8).
builder.Services.AddSingleton<IAuditProjectionMapper<SaerligeFeriedagePaidOut>, StatsTid.Infrastructure.AuditMappers.SaerligeFeriedagePaidOutAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(SaerligeFeriedagePaidOut), nameof(SaerligeFeriedagePaidOut)));
// S70 ADR-033 slice 3a — termination-foundation audit mappers (Infrastructure-located, cross-process;
// EmployeeEmploymentEndDateSet from the admin end-date endpoint, EmployeeEndDateDeactivationApplied from
// the SettlementCloseService Step-A flip, TerminationSettled from the settlement pass — SPRINT-70 R10)
builder.Services.AddSingleton<IAuditProjectionMapper<EmployeeEmploymentEndDateSet>, StatsTid.Infrastructure.AuditMappers.EmployeeEmploymentEndDateSetAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(EmployeeEmploymentEndDateSet), nameof(EmployeeEmploymentEndDateSet)));
builder.Services.AddSingleton<IAuditProjectionMapper<EmployeeEndDateDeactivationApplied>, StatsTid.Infrastructure.AuditMappers.EmployeeEndDateDeactivationAppliedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(EmployeeEndDateDeactivationApplied), nameof(EmployeeEndDateDeactivationApplied)));
builder.Services.AddSingleton<IAuditProjectionMapper<TerminationSettled>, StatsTid.Infrastructure.AuditMappers.TerminationSettledAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(TerminationSettled), nameof(TerminationSettled)));
// S71 ADR-033 slice 3b — termination-emission audit mappers (Infrastructure-located, cross-process;
// TerminationPayoutRequested from the §26 request endpoint, TerminationClaimWaived from the waiver
// CAS resolve verb, SettlementReversed from the slice-3b reversal service — SPRINT-71 R5/R6/R10).
// The §7 TerminationModregningApplied event + mapper are PARKED behind the SLS-dialogue task (gate (i)).
builder.Services.AddSingleton<IAuditProjectionMapper<TerminationPayoutRequested>, StatsTid.Infrastructure.AuditMappers.TerminationPayoutRequestedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(TerminationPayoutRequested), nameof(TerminationPayoutRequested)));
builder.Services.AddSingleton<IAuditProjectionMapper<TerminationClaimWaived>, StatsTid.Infrastructure.AuditMappers.TerminationClaimWaivedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(TerminationClaimWaived), nameof(TerminationClaimWaived)));
builder.Services.AddSingleton<IAuditProjectionMapper<VacationDebtDecided>, StatsTid.Infrastructure.AuditMappers.VacationDebtDecidedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(VacationDebtDecided), nameof(VacationDebtDecided)));
builder.Services.AddSingleton<IAuditProjectionMapper<SettlementReversed>, StatsTid.Infrastructure.AuditMappers.SettlementReversedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(SettlementReversed), nameof(SettlementReversed)));
// S79 ADR-033 slice 4 — §22 feriehindring audit mapper (Infrastructure-located, cross-process;
// FeriehindringTransferred from the FERIEHINDRING CAS resolve disposition — SPRINT-79 R1/R3). The
// residual §34 remainder reuses the existing VacationForfeitedToFeriefond mapper (registered above).
builder.Services.AddSingleton<IAuditProjectionMapper<FeriehindringTransferred>, StatsTid.Infrastructure.AuditMappers.FeriehindringTransferredAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(FeriehindringTransferred), nameof(FeriehindringTransferred)));
// S103 ADR-038 D10 — Enhedsspor typed `units` event family (evolves Enhed*). All TENANT_TARGETED;
// target_org_id = the unit's owning Organisation (from the event payload), except UnitRenamed
// (no org id in payload → context.ResolvedTargetOrgId, mirroring UserEnhederChanged). Mapper +
// marker registered together (the registry's RegisteredEventTypeNames filter matches the wired
// mappers). NO writer emits these yet — the units CRUD ships in a later sprint; these land with
// the model so the serializer map + audit catalog are complete (P3 forward-auditability).
builder.Services.AddSingleton<IAuditProjectionMapper<UnitCreated>, UnitCreatedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(UnitCreated), nameof(UnitCreated)));
builder.Services.AddSingleton<IAuditProjectionMapper<UnitRenamed>, UnitRenamedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(UnitRenamed), nameof(UnitRenamed)));
builder.Services.AddSingleton<IAuditProjectionMapper<UnitMoved>, UnitMovedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(UnitMoved), nameof(UnitMoved)));
builder.Services.AddSingleton<IAuditProjectionMapper<UnitDeleted>, UnitDeletedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(UnitDeleted), nameof(UnitDeleted)));
builder.Services.AddSingleton<IAuditProjectionMapper<UnitLeaderDesignated>, UnitLeaderDesignatedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(UnitLeaderDesignated), nameof(UnitLeaderDesignated)));
builder.Services.AddSingleton<IAuditProjectionMapper<UnitLeaderRemoved>, UnitLeaderRemovedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(UnitLeaderRemoved), nameof(UnitLeaderRemoved)));
builder.Services.AddSingleton<IAuditProjectionMapper<UserUnitChanged>, UserUnitChangedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(UserUnitChanged), nameof(UserUnitChanged)));
// S138 / TASK-13803 (ADR-040 D8, Increment 3) — the HR backdate diagnostic worklist pair. Both
// TENANT_TARGETED with target_org_id = the employee's home Organisation (resolved in-tx by the
// repository, which emits through the SharedKernel mapper interface — the Infrastructure-side
// EmploymentEndDateLifecycleWriter precedent). Mapper + marker registered together.
builder.Services.AddSingleton<IAuditProjectionMapper<BackdateWorklistRowCreated>, BackdateWorklistRowCreatedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(BackdateWorklistRowCreated), nameof(BackdateWorklistRowCreated)));
builder.Services.AddSingleton<IAuditProjectionMapper<BackdateWorklistRowResolved>, BackdateWorklistRowResolvedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(BackdateWorklistRowResolved), nameof(BackdateWorklistRowResolved)));
// S148 config stage: the new events' mappers, each registered with its marker (ADR-026 D7).
builder.Services.AddSingleton<IAuditProjectionMapper<UserOrganisationSeeded>, UserOrganisationSeededAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(UserOrganisationSeeded), nameof(UserOrganisationSeeded)));
builder.Services.AddSingleton<IAuditProjectionMapper<UserOrganisationTransferred>, UserOrganisationTransferredAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(UserOrganisationTransferred), nameof(UserOrganisationTransferred)));
builder.Services.AddSingleton<IAuditProjectionMapper<EmployeeEmploymentStartDateSet>, EmployeeEmploymentStartDateSetAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(EmployeeEmploymentStartDateSet), nameof(EmployeeEmploymentStartDateSet)));
builder.Services.AddSingleton<IAuditProjectionMapper<CustomaryDayChanged>, CustomaryDayChangedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(CustomaryDayChanged), nameof(CustomaryDayChanged)));
builder.Services.AddSingleton<IAuditProjectionMapper<EmployeeHrFactsChanged>, EmployeeHrFactsChangedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(EmployeeHrFactsChanged), nameof(EmployeeHrFactsChanged)));
builder.Services.AddSingleton<IAuditProjectionMapper<FlexCapExceptionChanged>, FlexCapExceptionChangedAuditMapper>(); // ADR-043 D6 (HRP-029)
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(FlexCapExceptionChanged), nameof(FlexCapExceptionChanged)));
// Projects: each mapper with its marker (ADR-026 D7).
builder.Services.AddSingleton<IAuditProjectionMapper<ProjectCreated>, ProjectCreatedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(ProjectCreated), nameof(ProjectCreated)));
builder.Services.AddSingleton<IAuditProjectionMapper<ProjectRenamed>, ProjectRenamedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(ProjectRenamed), nameof(ProjectRenamed)));
builder.Services.AddSingleton<IAuditProjectionMapper<ProjectDeactivated>, ProjectDeactivatedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(ProjectDeactivated), nameof(ProjectDeactivated)));
builder.Services.AddSingleton<IAuditProjectionMapper<AbsenceTypeVisibilityChanged>, AbsenceTypeVisibilityChangedAuditMapper>();
builder.Services.AddSingleton(new RegisteredAuditEventType(typeof(AbsenceTypeVisibilityChanged), nameof(AbsenceTypeVisibilityChanged)));

// ── Services ──
builder.Services.AddSingleton<ConfigResolutionService>();
builder.Services.AddSingleton<IAgreementConfigLookup>(sp => sp.GetRequiredService<ConfigResolutionService>()); // the same singleton: the dated, fail-closed configuration lookup (P-13)
builder.Services.AddSingleton<IAgreementConfigTransactionalLookup>(sp => sp.GetRequiredService<ConfigResolutionService>()); // the same singleton, read on a caller's (conn, tx): DailyNormCalculator's transactional entry (S150 R14)
builder.Services.AddSingleton<StatsTid.Infrastructure.VacationSettlementService>(); // S68 ADR-033 slice 1a — the atomic settlement pass
// S71 / TASK-7104 (ADR-033 slice 3b) — the reversal surface: the §26 payout-request repository
// (created by 7104, consumed by the 7102 request endpoint + the reversal's R6 VOID), the ONE
// shared employment-end-date lifecycle writer (SPRINT-71 R4 — consumed by the reversal service
// now, by the 7102-refactored end-date PUT later), and the operator-authorized reversal service
// (driven by the 7102 reversal endpoint). All stateless over DI'd repos ⇒ singleton-safe.
builder.Services.AddSingleton<StatsTid.Infrastructure.TerminationPayoutRequestRepository>();
builder.Services.AddSingleton<StatsTid.Infrastructure.EmploymentEndDateLifecycleWriter>();
builder.Services.AddSingleton<StatsTid.Infrastructure.SettlementReversalService>();
// S65 / TASK-6502 — shared per-day "Arbejdstid"-norm resolver (extracted from the Skema
// month read; also consumed by the Balance year-overview read). It keeps no state on the
// instance: the configuration stretches it reuses live per request, in the current
// HttpContext's Items reached through IHttpContextAccessor, so nothing outlives or crosses
// a request, and that is why a singleton is safe.
builder.Services.AddSingleton<StatsTid.Backend.Api.Services.DailyNormCalculator>();
// S150 W2d-1 — the customary day that counts on a day for an employee, read by payroll's keys (ADR-043 D9). It
// keeps no state on the instance: each caller's reader memoizes one request or one transaction. Singleton-safe.
builder.Services.AddSingleton<StatsTid.Backend.Api.Services.CustomOfTheDay>();
// S66 / TASK-6603 — vacation-consumption (feriedage) calculator (ADR-032 D1/D3) and the day's planned hours
// (ADR-043 D2): the shared DailyNormCalculator's configuration (one resolution, no drift), the dated profile
// resolver for the day's record, and the custom above for the day's first claimant. Stateless (per-call caches) ⇒
// singleton-safe.
builder.Services.AddSingleton<StatsTid.Backend.Api.Services.ConsumptionCalculator>();
// The year overview's difference from the norm, day by day as Skema shows it. Stateless ⇒ singleton-safe.
builder.Services.AddSingleton<StatsTid.Backend.Api.Services.DayDifference>();
// S150 P-4 — the quota use derived from the day's state: the rule, the dated writers' re-derivation and the
// open / settled-year apply steps (QuotaUseDeriver). Stateless over DI'd singletons ⇒ singleton-safe.
builder.Services.AddSingleton<StatsTid.Backend.Api.Services.QuotaUseDeriver>();
// S150 O-1 (DV-4) — the settlement reversal's re-derivation: declared in Infrastructure, implemented with the derivation above.
builder.Services.AddSingleton<StatsTid.Infrastructure.ISettlementReversalQuotaUse, StatsTid.Backend.Api.Services.SettlementReversalQuotaUse>();
// S81 / TASK-8101 (R3) — singleton factory for the per-request graceful dated-entitlement-config
// resolver (hoisted byte-for-byte from the YearOverview handler's former local functions). The
// resolver INSTANCE is per-request (its agreement-by-date + live-by-(type,agreement) caches are
// request-scoped); the FACTORY (holding the two singleton repos) is the singleton.
builder.Services.AddSingleton<StatsTid.Infrastructure.DatedEntitlementConfigResolverFactory>();
// S65 / TASK-6502 — THE server "today" seam. Introduced for the year-overview endpoint, it is
// now the project-wide way to read "today": the Skema row-preferences PUT, the balance
// year-overview, the HR backdate worklist, the CopenhagenBusinessDate callers, and (S139 /
// TASK-13907) the employee-profile, agreement-code and approval-period paths all resolve their
// current date through it. TimeProvider.System is the production default and is what a plain host
// gets; a date-sensitive test host registers a FIXED provider instead so those paths observe the
// clock the suite pins.
//
// S142 / ADR-041 — this seam supplies INSTANTS; the calendar day is not a per-caller choice.
// Every BUSINESS date in the product is now `CopenhagenBusinessDate.Today(timeProvider)`, the
// Danish calendar day, because every user is Danish and between Danish midnight and UTC midnight
// the UTC calendar still reads YESTERDAY. Instants taken straight off this provider — created_at,
// updated_at, audit timestamps, outbox ordering, token expiry — stay UTC and must never be routed
// through that helper, because turning an instant into a calendar day and back corrupts ordering.
//
// The sentence this replaces said each caller "keeps its own day derivation (UTC day, or the
// Copenhagen business date where that convention applies)". That described the split S142 removed,
// and it sat at the seam every date-sensitive path is wired through — the single most likely place
// for a future author to learn the retired rule. Found at the last Step-7a gate.
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ProfileAlignmentValidator>();
builder.Services.AddSingleton<ProjectionBackfillService>();
builder.Services.AddSingleton<AuditProjectionBackfillService>();

// SEC-020 (S130) — auth fails CLOSED. The default is TRUE, so an absent/forgotten config selects
// the DB/BCrypt branch (no seeded match ⇒ Unauthorized), NEVER the hardcoded in-memory credential
// table (admin01/"admin" = GlobalAdmin). The in-memory dev path in AuthEndpoints is now reachable
// ONLY by an explicit opt-in (Auth:UseDatabase=false); a missing env var must never serve it.
var useDbAuth = builder.Configuration.GetValue<bool>("Auth:UseDatabase", true);

var app = builder.Build();

// ── S111 / TASK-11101 — the no-DB OpenAPI doc-only entrypoint (a Step-0b BLOCKER, both lenses). ──
// `swagger tofile` against the normal host FAILS: the seeders/backfills below + the 3 hosted services
// all need the EventStore DB. Instead we MAP the endpoints (which needs the services REGISTERED, not a
// DB CONNECTION — minimal-API handlers resolve their dependencies PER-REQUEST, and GetSwagger never
// invokes a handler) and write the spec, then RETURN — BEFORE any seeder/backfill runs and before
// app.Run() (so the registered hosted services are never STARTED). Net: `dotnet run -- --openapi`
// generates docs/api/openapi.json with NO database running.
if (args.Contains("--openapi"))
{
    ApiEndpoints.MapAll(app, useDbAuth);
    await OpenApiSpecGenerator.WriteAsync(app, args);
    return;
}

// ── Seed entitlement configs if DB is empty ──
{
    var dbFactory = app.Services.GetRequiredService<DbConnectionFactory>();
    var logger = app.Services.GetRequiredService<ILogger<Program>>();
    await EntitlementConfigSeeder.SeedAsync(dbFactory, logger);
}

// ── S31 / TASK-3106: seed employee_profiles for any active user with no profile row at all ──
// Runs AFTER agreement/entitlement seeders + AFTER init.sql users seed.
// Idempotent: NOT EXISTS predicate skips users with any profile row, open or closed. A person
// whose profile HR closed while they stay employed is a record gap HR repairs, never a default
// (QUAL-267, QUAL-265).
// Each new row commits with an EmployeeProfileCreated outbox event atomically
// (ADR-018 D5). Default values (part_time_fraction=1.0, position=NULL) — admins re-enter
// correct values post-S31 via the /api/admin/employee-profiles/{employeeId} PUT (TASK-3107).
// S143 correction: this line also listed weekly_norm_hours=37.0. `employee_profiles` has no
// such column — it was dropped in S53, and the weekly norm belongs to `agreement_configs`,
// where it is a property of the AGREEMENT rather than of the person. The same stale claim
// sat in EmployeeProfileSeeder's class doc; both are corrected.
// S143 / TASK-14308 (QUAL-177, owner ruling OQ-4) — the seeder now takes the DI-registered
// EmployeeProfileRepository because it writes its rows through that repository's CreateAsync, the
// single write path shared by the two create-a-person routes, this seeder and the admin
// create-person endpoint (it used to carry its own INSERT statement). Resolved
// from the container rather than newed up so the seeder shares the one configured TimeProvider with
// the rest of the app.
{
    var dbFactory = app.Services.GetRequiredService<DbConnectionFactory>();
    var outbox = app.Services.GetRequiredService<IOutboxEnqueue>();
    var profileRepository = app.Services.GetRequiredService<EmployeeProfileRepository>();
    var logger = app.Services.GetRequiredService<ILogger<Program>>();
    await EmployeeProfileSeeder.SeedAsync(dbFactory, outbox, profileRepository, logger);
}

// ── S103 / TASK-10304 / ADR-038 (Enhedsspor Phase 1a): the S97 Enhed backfill seeder is
// retired with the legacy Enhed tag tables + the free-text display column on employee profiles
// (dropped in init.sql, greenfield reseed — ADR-038 D9). The `units` model + its CRUD + any unit
// backfill ship in a later phase. The Enhed* event records + their EventSerializer registrations
// + audit mappers STAY name-keyed for replay-safety (D10).

// ── S34 / TASK-3403: seed user_agreement_codes for any active user lacking a live row ──
// Phase 4e (ADR-023 D2 option (b)) bootstrap backfill — reads each user's current
// users.agreement_code scalar and inserts a matching live history row at
// effective_from='0001-01-01' (history-covering default per S33 Step 7a cycle 1
// absorption; stamping today would leave pre-deployment periods uncovered and
// break replay determinism). Idempotent NOT EXISTS predicate + per-row atomic tx
// (row INSERT + audit CREATED + UserAgreementCodeSeeded outbox event). Catches
// PostgresException(SqlState=23505) on partial-unique-index race for concurrent-
// startup safety — ships the fix inline that S31 EmployeeProfileSeeder deferred
// to Phase 4e (candidate #2).
{
    var dbFactory = app.Services.GetRequiredService<DbConnectionFactory>();
    var outbox = app.Services.GetRequiredService<IOutboxEnqueue>();
    var logger = app.Services.GetRequiredService<ILogger<Program>>();
    await UserAgreementCodeBackfillSeeder.SeedAsync(dbFactory, outbox, logger);
}

// ── S148 C-13 (ADR-040 D4): seed user_organisations for any active user lacking an open row ──
// Gives each such user one row holding their users.primary_org_id from 0001-01-01, so every past day
// has an organisation and EmploymentProfileResolver (which refuses a profile day with no organisation
// row) answers the organisation the user holds today, as it did before the organisation was dated
// (NR-P7). The only source of the rows of users inserted by SQL (init.sql's seed users, the demo world).
// Per-user atomic tx (row + audit CREATED + UserOrganisationSeeded outbox event); a concurrent-startup
// 23505 is skipped. Runs after the users exist and before the projection and audit backfills (the
// latter projects the seed events).
{
    var dbFactory = app.Services.GetRequiredService<DbConnectionFactory>();
    var outbox = app.Services.GetRequiredService<IOutboxEnqueue>();
    var logger = app.Services.GetRequiredService<ILogger<Program>>();
    await UserOrganisationBackfillSeeder.SeedAsync(dbFactory, outbox, logger);
}

// ── S27 Phase 4c.6 / Step 7a cycle 1 BLOCKER fix ──
// Apply projection backfill (idempotent; one-shot per startup).
// No-op when projections already mirror events, those not yet published included. Required because the
// migrated GET handlers (TimeEndpoints, SkemaEndpoints, BalanceEndpoints,
// ComplianceEndpoints) read exclusively from projection tables; without
// this startup hook, a deploy against an existing events table would
// surface empty GETs until ops manually ran tools/ProjectionBackfill.
// Runs AFTER schema seeders (which create the projection tables) and
// BEFORE app.Run() (which serves GETs that depend on populated projections).
using (var scope = app.Services.CreateScope())
{
    var backfill = scope.ServiceProvider.GetRequiredService<ProjectionBackfillService>();
    var result = await backfill.RunAsync();
    app.Logger.LogInformation(
        "Projection backfill on startup: scanned={Scanned}, time inserted={InsertedTime}, absences inserted={InsertedAbsences}, conflicts={Conflicts}, fallback warnings={Warnings}, not yet published={FromOutbox}, unreadable={Unreadable}",
        result.Scanned, result.InsertedTime, result.InsertedAbsences,
        result.ConflictsTime + result.ConflictsAbsences, result.FallbackWarnings, result.FromOutbox, result.Unreadable);
}

// ── S43 / ADR-026 D7 audit projection backfill (single source of truth) ──
// Unconditional invocation per S27 precedent (no row-count gate; Step 0b
// cycle 1 BLOCKER B2 absorption — a row-count gate would prevent S44's
// newly-mappable events from backfilling once their mappers land).
// Idempotent via AuditProjectionRepository's ON CONFLICT (event_id) DO NOTHING.
// Sub-Sprint 1 (S43) has zero RegisteredAuditEventType markers → backfill
// triggers the fast-path no-op exit (Step 7a cycle 1 Codex W1 absorption).
// Sub-Sprint 2 progressively adds RegisteredAuditEventType + mapper pairs;
// each restart picks up newly-covered events idempotently.
using (var scope = app.Services.CreateScope())
{
    var auditBackfill = scope.ServiceProvider.GetRequiredService<AuditProjectionBackfillService>();
    var result = await auditBackfill.RunAsync();
    app.Logger.LogInformation(
        "Audit projection backfill on startup: scanned={Scanned}, inserted={Inserted}, conflicts={Conflicts}, noMapper={NoMapper}, nullOutboxSkipped={NullOutboxSkipped}, unknown={Unknown}, errors={Errors}",
        result.Scanned, result.Inserted, result.Conflicts, result.NoMapper,
        result.NullOutboxSkipped, result.UnknownEventTypes, result.DeserializationErrors);
}

// ── Middleware ──
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseAuthentication();
// QUAL-009 / SEC-038 — the denial audit-ROW writer, registered BEFORE UseAuthorization on purpose:
// an authorization denial short-circuits the pipeline, so a middleware placed AFTER authorization
// (like AuditLoggingMiddleware below) never runs on a 403/401. Sitting here, this middleware is
// still on the stack when authorization short-circuits and writes an audit_log row for admin-strict
// /mutating denials only (deny-by-default). It is denial-gated, so it never double-writes with the
// allowed-request row that AuditLoggingMiddleware writes downstream.
app.UseMiddleware<PolicyDenialAuditRowMiddleware>();
app.UseAuthorization();
app.UseMiddleware<AuditLoggingMiddleware>();
app.UseMiddleware<ConfigLookupRefusalMiddleware>(); // the configuration lookup's two refusals → a fixed 503 or named 500 (P-13); inside the audit logger, so its row records the answered status
app.UseMiddleware<DatedRowOverlapMiddleware>(); // the database refused two rows for the same day (23P01) → one shared 409; inside the audit logger for the same reason

// ── Health + Endpoint Groups (S111 / TASK-11101: the SAME mapping the --openapi entrypoint uses, so
//    the generated spec always reflects the exact runtime surface — they can never drift). ──
ApiEndpoints.MapAll(app, useDbAuth);

app.Run();

// Anchors WebApplicationFactory<Program> in the tests on this app. ASP.NET Core's
// PublicProgramSourceGenerator would also make this Program public, but it skips a project that
// declares Program itself, so this line keeps the test anchor independent of the generator. The other
// apps declare `internal partial class Program`, so `Program` in the tests means this one (ADR-045).
public partial class Program { }
