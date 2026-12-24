# StatsTid Architecture

> Service topology, bounded contexts, and dependency rules for the Danish state sector time-registration and payroll platform.

## Service Topology

Eight Docker services compose the runtime (see [ADR-006](knowledge-base/decisions/ADR-006-eight-service-docker-compose.md)):

| Service | Technology | Port | Responsibility |
|---------|-----------|------|----------------|
| **postgres** | PostgreSQL 16 | 5432 | Event store, all application tables, outbox |
| **backend-api** | .NET 10 Minimal API | 5100 | HTTP endpoints for frontend (auth, time, admin, approval, config, skema, etc.) |
| **rule-engine** | .NET 10 Minimal API | 5200 | Pure deterministic rule evaluation: the calendar-month norm and flex (ADR-043 stage 1), absence, compliance, on-call, travel, call-in. Supplement and overtime answer with no pay lines until ADR-043 stage 2 |
| **orchestrator** | .NET 10 | 5300 | Task dispatch (`rule-evaluation`); the weekly calculation pipeline retired in S150 W3 (TASK-15074) |
| **payroll** | .NET 10 Minimal API | 5400 | Wage type mapping, SLS export, period calculation, retroactive corrections |
| **external** | .NET 10 Minimal API | 5500 | Outbound integrations with circuit breaker and backoff |
| **mock-payroll** | .NET 10 | 5600 | Test double for the payroll target system |
| **mock-external** | .NET 10 | 5700 | Test double for external integration targets |

*Ports shown are the **host** ports published by docker-compose (5100–5700); every container listens internally on **8080**, so service-to-service URLs are `http://<service>:8080`.*

All .NET services share JWT HMAC-SHA256 secrets via Docker environment variables ([ADR-007](knowledge-base/decisions/ADR-007-jwt-auth-rbac-correlation-ids.md)).

```
┌──────────┐      ┌──────────────┐  HTTP   ┌──────────────┐
│ Frontend │─────>│  backend-api │────────>│ rule-engine  │
│ (Vite)   │      │   :5100      │         │   :5200      │
└──────────┘      └──────────────┘         └──────────────┘
                                              ^        ^
                                         HTTP │        │ HTTP
                  ┌──────────────┐            │ ┌──────┴───────┐
                  │ orchestrator │────────────┘ │   payroll    │
                  │   :5300      │              │   :5400      │
                  └──────┬───────┘              └──────┬───────┘
                         │ HTTP                        │ HTTP
                         v                             v
                  ┌──────────────┐              ┌──────────────┐
                  │   external   │              │ mock-payroll │
                  │   :5500      │              │   :5600      │
                  └──────┬───────┘              └──────────────┘
                         │ HTTP
                         v
                  ┌──────────────┐
                  │ mock-external│
                  │   :5700      │
                  └──────────────┘

  backend-api, orchestrator, payroll, external ──────> postgres :5432
  (the rule engine has no database, ADR-002; neither have the two mocks)
```

## Bounded Contexts

### SharedKernel (`src/SharedKernel/StatsTid.SharedKernel/`)

Cross-cutting types shared by all services. No business logic, no I/O.

- **Models/** -- Immutable domain models and value objects (init-only properties per [PAT-001](knowledge-base/patterns/PAT-001-immutable-models-init-only.md))
- **Events/** -- Domain events extending `DomainEventBase` with actor tracking ([PAT-004](knowledge-base/patterns/PAT-004-domain-events-extend-base-with-actor-tracking.md))
- **Interfaces/** -- Repository and service contracts
- **Security/** -- `StatsTidRoles`, `RoleScope`, role hierarchy constants
- **Calendar/** -- `DanishCalendar`, the one Danish holiday authority (keyed by date; ADR-043 D9), `MonthNorm`, `PlannedHours`, `CustomaryDayHours`, `DayFlex`, the one sum of a day's difference (hours after the daily cap, plus credited absence, minus the norm; S155), and `DayAllocation`, the one rule for how much of a day each of its absences counts for (QUAL-284; ADR-043 D2): the engine's absence line, the Skema save and the quota recount all call it, so pay and the vacation count cannot disagree; work-day calculations ([DEP-001](knowledge-base/dependencies/DEP-001-rule-engine-depends-on-sharedkernel-calendar.md))
- **Config/** -- `CentralAgreementConfigs`, `PositionOverrideConfigs`: the agreement configurations compiled into the code. They are not what pay uses: the published database rows are, resolved per day and handed to the Rule Engine in each request (ADR-014, ADR-043 D12; since S148). `CentralAgreementConfigs` is the reference the seeded rows are pinned against (PIN-2) and what the two legacy callers still send (QUAL-262: the overtime-governance warning and the Orchestrator's `rule-evaluation` dispatcher; three until S150 retired the weekly pipeline). `PositionOverrideConfigs` is empty since S150: AC's four overrides set only the retired 4-week period, and `init.sql` seeds none
- **Audit/** -- Audit-projection contracts: `AuditProjectionRowData`, `IAuditProjectionMapper<T>`, visibility-scope types (ADR-026)
- **Segmentation/** -- Temporal period segmentation planner + manifest value types (ADR-016)
- **Normalization/** -- `MidnightCrossingNormalizer` — calc/compliance input-boundary day-attribution normalizer (ADR-039)
- **Serialization/** -- `AuditMapperJsonOptions` — the single canonical audit-payload `JsonSerializerOptions` shared by every `IAuditProjectionMapper` across Backend.Api + Infrastructure (QUAL-027; cross-cutting wire-format config, not business logic — lives here because Infrastructure cannot reference Backend.Api)
- **Exceptions/** -- Shared domain exception types

### Auth (`src/Auth/StatsTid.Auth/`)

Pure auth primitives shared by all API services. No DB dependency. Extracted from `Infrastructure/Security/` in commit b4fc670 so the RuleEngine purity invariant (ADR-002) can be enforced by the .NET assembly graph rather than by inspection.

- `ActorContext` + `GetActorContext` extension on `HttpContext`
- `JwtValidationSetup.AddStatsTidJwtAuth` (JWT bearer config; honors both `ASPNETCORE_ENVIRONMENT` and `DOTNET_ENVIRONMENT`)
- `AuthorizationPolicies.AddStatsTidPolicies` (6 named policies: `GlobalAdminOnly`, `LocalAdminOrAbove`, `HROrAbove`, `LeaderOrAbove`, `EmployeeOrAbove`, `Authenticated`)
- `JwtTokenService` (token issuance — used only by Backend's `/api/auth/login`)
- `ScopeAuthorizationHandler` + `ScopeRequirement` (role + scope authorization)
- `CorrelationIdMiddleware` (request correlation ID propagation)

`OrgScopeValidator` and `AuditLoggingMiddleware` stay in `Infrastructure/Security/` because they depend on `OrganizationRepository` / `UserRepository` / `AuditLogRepository` (DB-bound).

### RuleEngine (`src/RuleEngine/StatsTid.RuleEngine.Api/`)

Pure deterministic rule evaluation. Zero I/O, zero database access ([ADR-002](knowledge-base/decisions/ADR-002-pure-function-rule-engine.md)). Project references SharedKernel + Auth only — Infrastructure is structurally unreachable.

- **Rules/** -- `MonthlyTimelineCore` (the core every pay calculation runs through: the calendar-month norm, flex settled stretch by stretch, the institution's flex cap at month end, and the exits; ADR-043 stage 1, renamed from the weekly core in S150), `NormCheckRule`, `SupplementRule` and `OvertimeRule` (both answer with no lines until stage 2), `AbsenceRule`, `FlexBalanceRule`, `RestPeriodRule`, `OnCallDutyRule`, `CallInWorkRule`, `TravelTimeRule`, and `RuleRegistry` (the rule-classification registry, 16 rules)
- **No configuration of its own** -- every rule evaluation takes its agreement config from the request: the configs the caller resolved for each day (ADR-043 D12, since S148; the former `Config/AgreementConfigProvider` is deleted)
- **Contracts/** -- rule request/response DTOs (QUAL-080: the doc previously named a nonexistent `Services/` folder here)
- OK version resolved by entry date, not current date ([ADR-003](knowledge-base/decisions/ADR-003-ok-version-resolved-by-entry-date.md))
- All endpoints return `CalculationResult`-compatible responses ([PAT-006](knowledge-base/patterns/PAT-006-unified-rule-endpoint-response-format.md))

### Backend API (`src/Backend/StatsTid.Backend.Api/`)

HTTP gateway for the frontend. Endpoint groups organized by domain. The table is a selection, not a list: 33 files under `Endpoints/` hold routes (S158).

| Group | Responsibility |
|-------|----------------|
| `AuthEndpoints` | Login. There is no refresh: a token lasts 8 hours by default |
| `TimeEndpoints` | Reads only; hours are saved through `SkemaEndpoints` |
| `AdminEndpoints` | Org, user, role management (18 routes) |
| `ApprovalEndpoints` | Two-step period approval ([ADR-012](knowledge-base/decisions/ADR-012-two-step-approval-flow.md)) |
| `ConfigEndpoints` | Local config with central constraint validation |
| `SkemaEndpoints` | The employee's month: read it, save hours and absence |
| `ProjectEndpoints` | Project management per org unit |
| `BalanceEndpoints` | Employee balance summary |
| `AgreementConfigEndpoints` | Agreement config lifecycle (GlobalAdmin) |
| `PositionOverrideEndpoints` | Position override management |
| `WageTypeMappingEndpoints` | Wage type mapping administration |
| `FlexCapExceptionEndpoints` | A manager's or HR's exception to the flex cap for one person and one month: read, grant, revoke (`LeaderOrAbove`, the self check first; ADR-043 D6, HRP-029; S150) |

### Infrastructure (`src/Infrastructure/StatsTid.Infrastructure/`)

Persistence, security services, and cross-cutting infrastructure.

- **(project root)** -- Npgsql-based repositories (no EF Core), at the Infrastructure project root (NOT a `Repositories/` subfolder — QUAL-080 corrected): `PostgresEventStore` (the event store; renamed from the former `EventStoreRepository`), `OrganizationRepository`, `UserRepository`, `RoleAssignmentRepository`, `LocalConfigurationRepository`, `ApprovalPeriodRepository`, `ProjectRepository`, `AgreementConfigRepository`, etc.
- **Security/** -- `OrgScopeValidator` (org-scope enforcement on all endpoints)
- **Services/** -- `ConfigResolutionService` (central + position override + local merge per [ADR-010](knowledge-base/decisions/ADR-010-local-config-merge-at-service-layer.md)) (the agreement-config seeder was retired in S148: `init.sql` seeds every config)
- **EventSerializer** -- Explicit type map registration for all domain events ([DEP-003](knowledge-base/dependencies/DEP-003-event-serializer-must-register-all-types.md))

### Integrations/Payroll (`src/Integrations/StatsTid.Integrations.Payroll/`)

Payroll export pipeline, isolated from the rule engine.

- **PeriodCalculationService** -- Calls Rule Engine via HTTP, aggregates results ([PAT-005](knowledge-base/patterns/PAT-005-period-calculation-service-http-rule-evaluation.md))
- **PayrollMappingService** -- Maps rule outputs to SLS wage type codes (position-aware precedence)
- **SlsExportFormatter** -- Pipe-delimited SLS file output (`InvariantCulture` for determinism)
- **RetroactiveCorrectionService** -- OK version split recalculation, correction export with HC|/C|/TC| prefixes ([ADR-013](knowledge-base/decisions/ADR-013-retroactive-corrections-single-period-no-cascade.md))
- **ProjectionHoursReader** -- the one Payroll type allowed to name the Backend-owned hours repositories: payroll reads `time_entries_projection` and `absences_projection` read-only and never writes them (ADR-016 D10's read-only cross-context contract, on the ADR-034 D4 precedent). Decided (ADR-043 D10, D3, 2026-10-29): the contract grows to Skema's work intervals (`work_time_projection`) and then to the records of decided hours, each frozen by value into the calculation's manifest, with `ProjectionHoursReader` staying the one Payroll type that names the Backend repositories; that is ADR-043 stage 2, not yet built
- **Three more read-only Backend tables (S150)** -- `PostgresEmployeeHrFactsReader` (`employee_hr_facts`: flex membership), `PostgresCustomaryDayReader` (`customary_days`) and `PostgresFlexCapExceptionReader` (`flex_cap_exceptions`: a manager's or HR's one-month exception to the flex cap). Each uses literal SQL on its own connection, never writes, and its value is frozen into the month's manifest and re-checked before recording (ADR-016 D10's S150 notes)
- **The flex record (S150)** -- every recorded month in `payroll_export_records` stores its flex outcome next to the balances, in the same statement: the cap state, the hours removed at the cap, the exit (kind, date, forfeited hours, deficit), the minus-cap breach, the daily-cap excess and the membership stretches (`FlexMembershipStretches`). Both export events carry it, and a table CHECK refuses every shape the engine cannot produce (ADR-043 D2, D6)

### Integrations/External (`src/Integrations/StatsTid.Integrations.External/`)

Outbound integrations to external systems. Async, event-driven, idempotent.

- Circuit breaker and exponential backoff for resilience
- External failures never impact the deterministic core
- Delivery tracking via outbox pattern ([ADR-004](knowledge-base/decisions/ADR-004-outbox-pattern-guaranteed-delivery.md))
- Months and corrections go to payroll another way: the message is saved in `payroll_deliveries` together with the month's lock, and the Payroll service's own sender posts it, in order for each employee, until payroll says yes ([ADR-034](knowledge-base/decisions/ADR-034-payroll-export-lock.md), amendment 2026-12-23)

### Frontend (`frontend/`)

React 19 SPA with TypeScript and Vite ([ADR-011](knowledge-base/decisions/ADR-011-frontend-design-system-and-component-strategy.md)).

- **components/** -- Design system (IBM Plex Sans, `#066b43` primary [oes.dk green, re-skinned S57], CSS Modules + custom properties)
- **pages/** -- Skema (monthly spreadsheet), Min Tid (employee hub), admin pages, approval dashboard
- **contexts/** -- `AuthContext` (JWT decode, role scopes, agreement code)
- **hooks/** -- `useSkema`, `useProjects`, `useAgreementConfigs`, etc. (timer retired S56/ADR-028)
- **lib/** -- `apiClient` (typed `ApiResult<T>`), `roles.ts` (role hierarchy + `hasMinRole()`)
- Guards: `RequireAuth` (redirect to login) + `RequireRole` (minimum role check)

## Dependency Rules

```
Types (SharedKernel)
  └── Config (CentralAgreementConfigs, PositionOverrideConfigs)
       └── Repository (Infrastructure)
            └── Service (ConfigResolutionService, PeriodCalculationService)
                 └── Runtime (Backend API, Orchestrator)
                      └── UI (Frontend)
```

*Note (S147, 2026-10-29; as built since S148).* The Config layer holds the compiled configs. Under ADR-043 D12, payroll resolves the database configs for each day and passes them in the engine's request, so the compiled configs are the seed's reference (PIN-2) and the source for the two legacy callers of QUAL-262 only.

**Hard rules:**

1. **Rule Engine depends ONLY on SharedKernel + Auth** ([DEP-001](knowledge-base/dependencies/DEP-001-rule-engine-depends-on-sharedkernel-calendar.md)). No database, no HTTP calls, no file I/O. Enforced by the assembly graph since b4fc670: `StatsTid.RuleEngine.Api.csproj` references SharedKernel + Auth only, so any DB-touching type is unreachable at compile time.
2. **Backend and Payroll call Rule Engine via HTTP only** -- never direct function calls ([PAT-005](knowledge-base/patterns/PAT-005-period-calculation-service-http-rule-evaluation.md)).
3. **Payroll depends on Rule Engine output types** ([DEP-002](knowledge-base/dependencies/DEP-002-payroll-depends-on-rule-engine-outputs.md)), not its internals.
4. **EventSerializer requires explicit type map registration** for every domain event ([DEP-003](knowledge-base/dependencies/DEP-003-event-serializer-must-register-all-types.md)).
5. **Frontend communicates with Backend API only** via relative `/api/` paths proxied by Vite in development and Docker networking in production.
6. **External integration failures must never impact the deterministic core** -- circuit breakers and outbox guarantee isolation.

## Technology Stack

| Layer | Technology | Notes |
|-------|-----------|-------|
| Backend services | .NET 10 Minimal APIs, C# 14 | No controllers, no MVC; the platform and the version rule: [ADR-045](knowledge-base/decisions/ADR-045-dotnet-10-platform-and-refresh-proof-standard.md) |
| Database | PostgreSQL 16, Npgsql | No EF Core ([ADR-001](knowledge-base/decisions/ADR-001-event-sourcing-postgresql-npgsql.md)) |
| Event sourcing | Append-only event store + outbox | [ADR-001](knowledge-base/decisions/ADR-001-event-sourcing-postgresql-npgsql.md), [ADR-004](knowledge-base/decisions/ADR-004-outbox-pattern-guaranteed-delivery.md) |
| Serialization | System.Text.Json with explicit type map | [ADR-005](knowledge-base/decisions/ADR-005-explicit-type-map-polymorphic-serialization.md) |
| Authentication | JWT HMAC-SHA256 with scope-embedded claims | [ADR-007](knowledge-base/decisions/ADR-007-jwt-auth-rbac-correlation-ids.md), [ADR-009](knowledge-base/decisions/ADR-009-scope-embedded-jwt.md) |
| Org hierarchy | Materialized path in PostgreSQL | [ADR-008](knowledge-base/decisions/ADR-008-materialized-path-org-hierarchy.md) |
| Frontend | React 19 + TypeScript + Vite | [ADR-011](knowledge-base/decisions/ADR-011-frontend-design-system-and-component-strategy.md) |
| Styling | CSS Modules + CSS custom properties | designsystem.dk-inspired tokens |
| Orchestration | Docker Compose | [ADR-006](knowledge-base/decisions/ADR-006-eight-service-docker-compose.md) |
| Testing | xUnit (.NET), vitest + @testing-library/react (frontend) | see [docs/sprints/INDEX.md](sprints/INDEX.md) for current counts |

## Configuration Patterns

**Service discovery:** Inter-service URLs configured via `IConfiguration["ServiceUrls:RuleEngine"]` (etc.), set through Docker environment variables.

**Agreement config resolution chain** ([ADR-010](knowledge-base/decisions/ADR-010-local-config-merge-at-service-layer.md), [ADR-014](knowledge-base/decisions/ADR-014-agreement-configs-database-backed.md)):

```
Central config (DB, dated: the published version in force each day)
  └── Position override (DB, dated versions; none seeded since S150)
       └── Local profile (per institution, DB-stored, dated)
            = Effective config passed to Rule Engine, day by day
```

- Central configs are DB-backed with lifecycle: `DRAFT -> ACTIVE -> ARCHIVED` ([ADR-014](knowledge-base/decisions/ADR-014-agreement-configs-database-backed.md))
- For each day of a month, payroll resolves the published agreement config, the position override and the institution's local profile in force that day, passes them to the pure engine in the request, and freezes every value it used into the calculation's manifest (ADR-043 D12, ADR-014 on the pay path; since S148). Nothing on the pay path falls back to the compiled configs; a missing or unreadable configuration refuses the month. The compiled `CentralAgreementConfigs` are the reference the seed is pinned against (PIN-2) and what the two legacy callers of QUAL-262 still send
- Config merging happens at the service layer (`ConfigResolutionService`), never inside the rule engine

**Period approval flow** ([ADR-012](knowledge-base/decisions/ADR-012-two-step-approval-flow.md)):

```
DRAFT -> EMPLOYEE_APPROVED -> APPROVED
                           -> REJECTED
APPROVED -> REOPEN -> DRAFT (manager can reopen)
```

## Key Architectural Decisions

All architectural decision records (ADR), validated patterns (PAT), cross-domain dependencies
(DEP), failure analyses (FAIL), and research resolutions (RES) are indexed in
**[knowledge-base/INDEX.md](knowledge-base/INDEX.md)** — the complete, CI-checked index
(`tools/check_docs.py` fails the `docs` job if an entry on disk is missing from it). Consult the
index, not any per-document copy: an earlier revision of this file hand-maintained a subset of
these tables, which silently froze at ADR-014 while the KB grew past ADR-038 — the pointer
replaced the tables so this file can no longer drift.

Foundational reading order for a new contributor: ADR-001 (event sourcing), ADR-002 (pure-function
rule engine), ADR-018 (transactional outbox), ADR-007/009 (JWT + scope model), ADR-038 (the
as-built org/unit hierarchy).
