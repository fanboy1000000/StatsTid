reviewed-by-model: claude-fable-5-2

### API-ADMIN-1: Let entitlements be edited again after an agreement has been cloned or published
- **Priority:** P1
- **Kind:** defect
- **Severity:** HIGH
- **Invariant or trade-off touched:** Domain correctness (vacation and care-day quotas are dated config); Usability
- **Why it matters, in plain words:** The only way to change a live agreement is clone → edit → publish. That flow always leaves a second config row with the same agreement code and OK version. The entitlement editor refuses all edits whenever a second row exists, so after the first change to an agreement its vacation and care-day quotas can never be edited from the screen again.
- **Concrete case:** Seeded HK/OK24 has one ACTIVE row. A GlobalAdmin clones it to a DRAFT with the same key. From then on `POST/PUT/DELETE /api/agreement-configs/{activeId}/entitlements` answer 409 "Entitlements are read-only because multiple configs share this agreement code and version", and the GET reports `entitlementsReadOnly: true`. Publishing does not clear it (the old row stays as ARCHIVED), and drafts can only be archived, never deleted.
- **Where:**
  - `src/Backend/StatsTid.Backend.Api/Endpoints/AgreementEntitlementEndpoints.cs:100-108` (POST), `:309-317` (PUT), `:~600-607` (DELETE)
  - `src/Backend/StatsTid.Backend.Api/Endpoints/AgreementConfigEndpoints.cs:69-71`
  - `src/Infrastructure/StatsTid.Infrastructure/AgreementConfigRepository.cs:137-142` (`GetByAgreementAsync` has no status filter)
- **The change:** Make the rule what its own comment says ("edits must target the canonical (ACTIVE) config"): allow writes when the URL's config is the ACTIVE row for the key, and refuse only on a DRAFT or ARCHIVED sibling. Compute `entitlementsReadOnly` the same way. Pin it with a test: clone, then edit an entitlement on the ACTIVE config; publish, then edit on the new ACTIVE config.
- **Size:** S
- **Register status:** NEW

### API-ADMIN-2: Give the entitlement route the screen actually uses the same number checks as its twin
- **Priority:** P2
- **Kind:** defect
- **Severity:** HIGH (diverged copy on a quota path; a register row claims it fixed)
- **Invariant or trade-off touched:** Domain correctness; Security (SEC-033)
- **Why it matters, in plain words:** Two route families write the same `entitlement_configs` table. S130 added range checks to one of them and recorded SEC-033 as fixed "at all 3 write surfaces". The other family, which is the one the admin screen calls, has none of those checks.
- **Concrete case:** `POST /api/agreement-configs/{id}/entitlements` with `annualQuota: -25` (or `carryoverMax: -1`, `minAge: -1`, `resetMonth: 13` for a non-vacation type) answers 201 and stores the row; there is no DB CHECK on those columns. The same body on `/api/admin/entitlement-configs` answers 400. A VACATION row with `resetMonth: 1` hits the DB CHECK and surfaces as an unhandled 500 here, against a 422 on the twin.
- **Where:**
  - `AgreementEntitlementEndpoints.cs:73-142` and `:283-350` (no `ValidateRanges`, no reset-month guard)
  - `EntitlementConfigEndpoints.cs:172-175`, `:200-207`, `:413-416` (the checks)
  - `src/Backend/StatsTid.Backend.Api/Validation/EntitlementConfigValidator.cs`
- **The change:** Call `EntitlementConfigValidator.ValidateRanges` and the VACATION reset-month 422 guard in the child POST and PUT. Better, extract one shared "write an entitlement config" function that both families call; the child file's header already says it mirrors the other "verbatim". Add the four negative cases as tests on the child route. Amend the SEC-033 row.
- **Size:** S (checks only) / M (one shared write path)
- **Register status:** KNOWN-BUT-CHANGED SEC-033. The row says FIXED at all write surfaces; the child route is a fourth surface it missed.

### API-ADMIN-3: Refuse an agreement code that has no configuration when HR creates a person or changes their agreement
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness (the pay path's config lookup)
- **Why it matters, in plain words:** A person's agreement code decides which rules pay them. HR can type any text and it is stored as the person's agreement, dated. As I read the config lookup (the Skema and payroll consumers are outside this slice and were not traced), it has nothing to resolve for that person, so their saves and their payroll month would be refused until someone works out why.
- **Concrete case:** `PUT /api/admin/users/emp001/agreement-code` with `{ "agreementCode": "hk", "effectiveFrom": <today> }` (lower-case typo) is accepted; the only check is "not blank". `POST /api/admin/users` with `agreementCode: "XYZ"` is likewise accepted and also writes an unchecked `okVersion`.
- **Where:**
  - `src/Backend/StatsTid.Backend.Api/Endpoints/AdminEndpoints.cs:3018-3019` (non-blank only)
  - `AdminEndpoints.cs:1046-1047`, `:1204-1209` (create, no check)
  - `CustomaryDayEndpoints.cs:134-135` already has the helper `AgreementCodeExistsAsync`
- **The change:** In both handlers, and in the users PUT's agreement branch, refuse with 422 any agreement code with no `agreement_configs` row. Reuse the customary-day helper, moved somewhere shared. Decide whether `okVersion` on create is still needed at all; if kept, validate it the same way.
- **Size:** S
- **Register status:** NEW (same class as SEC-069, employment category free text, and QUAL-202)

### API-ADMIN-4: Make role re-grant and revoke answer properly instead of 500
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Security & access control (role administration); error contract
- **Why it matters, in plain words:** Once a role has been revoked from someone, it can never be given back: the old row stays in the table and the table allows one row per person, role and organisation. An admin just sees a server error. The same happens for an expired role, and revoking a role from a deactivated person also crashes.
- **Concrete case:**
  - Grant LOCAL_HR@ORG1 to u1, revoke it, grant it again. The plain INSERT hits `UNIQUE (user_id, role_id, org_id)`, the handler only rolls back and rethrows, and the answer is 500. This is sequential, not a race.
  - The same happens when the earlier grant merely expired (`expires_at` passed, `is_active` still TRUE).
  - A leaver deactivated at D+6 still holds active role rows. `POST /api/admin/roles/revoke` on one of them reads the user with `is_active = TRUE`, gets null, and throws "disappeared mid-revoke", so the answer is 500.
  - `roleId: "local_hr"` passes the case-insensitive role check, then fails the foreign key, also 500.
- **Where:**
  - `AdminEndpoints.cs:3608-3621` (INSERT), `:3678-3682` (rethrow), `:3588` (case-insensitive lookup)
  - `AdminEndpoints.cs:3836-3844` (revoke throws)
  - `docker/postgres/init.sql:769`
  - `src/Infrastructure/StatsTid.Infrastructure/UserRepository.cs:99-103`
- **The change:** On grant, reactivate the existing inactive or expired row (new `assigned_by`, `assigned_at`, `expires_at`), or make the unique index partial on `is_active`. Answer 409 for a live duplicate. Normalise `roleId` to the canonical spelling. On revoke, read the user including inactive ones, and fold in QUAL-280's `AND is_active = TRUE` plus a row-count check.
- **Size:** S
- **Register status:** KNOWN QUAL-280. The row is under-rated: it lists the re-grant as an "unproven race", but it is deterministic and proven by reading. The expired-row and deactivated-user cases are not in the row, and its line numbers are stale.

### API-ADMIN-5: Write the audit-log row for manager assignments when they happen, not at the next restart
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability
- **Why it matters, in plain words:** Who approves whose time is decided by reporting lines. Every other admin change writes its row to the HR audit log in the same transaction. The reporting-line events (assigned, superseded, bulk-imported) are only queued, so the audit screen shows them only after the service is next restarted and the start-up backfill catches up.
- **Concrete case:** HR assigns a new manager through `POST /api/admin/reporting-lines`, then opens `GET /api/admin/audit?eventTypes=ReportingLineAssigned`. No row appears, and none will until the next boot. The same holds for the approver set at user create and for the lines closed by a transfer.
- **Where:**
  - `ReportingLineEndpoints.cs:243` and `:1638` (and the other `EnqueueAsync` sites in that file)
  - `AdminEndpoints.cs:1508`, `:2784`
  - `Program.cs:355-361` (mappers registered, injected by no endpoint)
  - `docs/operations/audit-projection-catalog.md` has no row for the ReportingLine family
- **The change:** At each reporting-line emit site, use `EnqueueAndReturnIdAsync` plus the mapper plus `auditRepo.InsertAsync`. The vikar events in the same file already do this at `:2285-2293`. Add the three events to the catalog. Add a test that asserts the audit row exists straight after the request.
- **Size:** M
- **Register status:** NEW

### API-ADMIN-6: Validate wage-type mappings before storing them
- **Priority:** P2
- **Kind:** risk
- **Severity:** MEDIUM (payroll boundary; the stored row is proven, the export effect is not)
- **Invariant or trade-off touched:** Domain correctness at the payroll boundary
- **Why it matters, in plain words:** A wage-type mapping tells payroll which SLS code a kind of hours is paid under. The create and edit routes accept any text, including an empty code or a misspelt time type.
- **Concrete case:** `POST /api/admin/wage-type-mappings` with `wageType: ""`, or `timeType: "NORMAL_HOURS "` with a trailing space, answers 201. The table has `NOT NULL` only. The export consequence is `(unproven)`: I saw no emptiness check in `PayrollMappingService`, but did not trace the export. One export test with a blank mapping would settle it.
- **Where:**
  - `WageTypeMappingEndpoints.cs:86-125`, `:407-470`, `:738-770`
  - `docker/postgres/init.sql:143-144`
- **The change:** Refuse a blank or whitespace `timeType`, `wageType`, `agreementCode` or `okVersion` with 400. Check the agreement and OK version against `agreement_configs`. Check `timeType` against the rule engine's known output types (a SharedKernel constant set) and `wageType` against a pattern such as `SLS_\d{4}`. Also remove the sprint id from the user-facing message "same-day-only edits permitted in S29".
- **Size:** S
- **Register status:** NEW (SEC-033 covered numbers only)

### API-ADMIN-7: Answer a clear 409 when moving or deleting a unit creates a duplicate name
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Usability; error contract
- **Why it matters, in plain words:** Unit names must be unique among siblings. Create and rename report a clash clearly. Move and delete do not: delete lifts the children one level up, and if a name clashes there the admin gets a server error and no hint about what to rename.
- **Concrete case:** An organisation has top-level units "Kontor A" (with child "Team 1") and "Team 1". `DELETE /api/admin/units/{Kontor A}` lifts the child to top level, hits `idx_units_active_name`, and answers 500. `PUT /api/admin/units/{id}/move` under a parent that already has the same name does the same.
- **Where:**
  - `UnitEndpoints.cs:439` and `:462-471` (move catches only the cycle exception)
  - `UnitEndpoints.cs:580` and `:631` (delete)
  - `src/Infrastructure/StatsTid.Infrastructure/UnitRepository.cs:489-499`
  - `docker/postgres/init.sql:439-441`
- **The change:** Catch 23505 in both handlers and answer 409, naming the clashing unit (the create handler's message works). Add two tests.
- **Size:** S
- **Register status:** NEW

### API-ADMIN-8: Either finish or remove the three config routes nothing calls
- **Priority:** P3
- **Kind:** simplification / design improvement
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability; Architectural integrity
- **Why it matters, in plain words:** Hiding an absence type changes what every employee in an institution can pick in Skema. The route that does it writes one row with an upsert and nothing else: no event, no audit row, no history, no check that the type exists. It also has no screen. Two neighbouring read routes are unused too.
- **Concrete case:** `POST /api/config/ORG1/absence-types/visibility` with `{ "absenceType": "VACATION", "isHidden": true }` removes vacation from every ORG1 employee's Skema catalogue (`SkemaEndpoints.cs:~4031`). Nothing appears in the audit log, and a later un-hide erases the only trace (`set_by` is overwritten). `absenceType: "nonsense"` is also stored.
- **Where:**
  - `ConfigEndpoints.cs:691-713` (the write)
  - `ConfigEndpoints.cs:654-688` (required query parameters `agreementCode` and `okVersion` at `:656-657` are never read)
  - `ConfigEndpoints.cs:57-102` (resolves config from the organisation's agreement code, which `AdminEndpoints.cs:119-126` calls vestigial)
  - `src/Infrastructure/StatsTid.Infrastructure/AbsenceTypeVisibilityRepository.cs`
- **The change:** Owner choice. Either delete the three routes and the table's writer, or make the visibility write a proper dated config change (validate against `AbsenceTypeLabels`, event plus audit-projection row in one transaction) and give it a screen. In both cases delete `GET /api/config/{orgId}`.
- **Size:** S (remove) / M (finish)
- **Register status:** NEW

### API-ADMIN-9: Stop the start-up audit backfill re-reading the whole event log on every boot
- **Priority:** P3
- **Kind:** risk
- **Severity:** MEDIUM `(unproven)` — timing not measured
- **Invariant or trade-off touched:** Shipping cadence; availability at start-up
- **Why it matters, in plain words:** Before the API serves its first request, it loads every audit-relevant event ever stored into memory and tries to insert each one again, one database call per event. Start-up time and memory therefore grow with the life of the system.
- **Concrete case:** The select has no "not yet projected" filter. With N stored audit events, each boot costs N row reads into one list plus N `INSERT … ON CONFLICT DO NOTHING` round trips in one transaction. Evidence that would prove the cost: boot time against a seeded 100k-event store.
- **Where:**
  - `Program.cs:639-647`
  - `src/Infrastructure/StatsTid.Infrastructure/AuditProjectionBackfillService.cs:105-116`, `:150-170`
- **The change:** Add an anti-join (`WHERE NOT EXISTS (SELECT 1 FROM audit_projection p WHERE p.event_id = events.event_id)`) and stream the reader instead of buffering. Record the item in the performance register.
- **Size:** S
- **Register status:** NEW (the performance register has no start-up row)

### API-ADMIN-10: Tidy the login response
- **Priority:** P3
- **Kind:** defect
- **Severity:** LOW
- **Invariant or trade-off touched:** API contract
- **Why it matters, in plain words:** The login answer tells the client when the session ends, but that time is hard-coded to 8 hours while the real token lifetime is configurable. A null username is likely to crash the unauthenticated login route instead of being refused.
- **Concrete case:**
  - With `Jwt__ExpirationMinutes=60` the token dies after an hour while `expiresAt` says eight.
  - `{"username": null, "password": "x"}` binds (`required` only demands the key be present) and reaches `AddWithValue("username", null)`. I expect a 500; this is `(unproven)` because nothing was run. One request settles it.
- **Where:**
  - `AuthEndpoints.cs:159`, `:196` (hard-coded 480); `AuthEndpoints.cs:62`
  - `src/Auth/StatsTid.Auth/JwtValidationSetup.cs:60`
  - `src/Backend/StatsTid.Backend.Api/Contracts/LoginRequest.cs:5-6`
- **The change:** Have `JwtTokenService` return the expiry it used and put that in the response. Answer 401 for a null or blank username or password before touching the database. Consider turning on `RespectNullableAnnotations` for request binding, so every `required string` in the admin DTOs refuses JSON null with a 400. That flag also affects writing, so trial it under the spec≡runtime gate first.
- **Size:** S
- **Register status:** NEW

### API-ADMIN-11: Make the audit-log list honest about paging and bad dates
- **Priority:** P3
- **Kind:** defect
- **Severity:** LOW
- **Invariant or trade-off touched:** API contract
- **Why it matters, in plain words:** The audit list quietly corrects a bad page size but reports back the number the caller sent. A mistyped date filter is ignored, so the caller gets the whole log and believes it is filtered.
- **Concrete case:** `GET /api/admin/audit?pageSize=100000&page=0` serves page 1 with 500 rows but answers `page: 0, pageSize: 100000`. `?from=2026-13-01` returns unfiltered rows with a 200.
- **Where:**
  - `AuditEndpoints.cs:40-41`, `:63-64`
  - `src/Infrastructure/StatsTid.Infrastructure/AuditProjectionRepository.cs:164-166`
- **The change:** Clamp in the endpoint and echo the clamped values. Answer 400 for an unparseable `from` or `to`, parsed with the invariant culture.
- **Size:** S
- **Register status:** NEW

### API-ADMIN-12: Refuse blank names on organisations and people
- **Priority:** P3
- **Kind:** defect
- **Severity:** LOW
- **Invariant or trade-off touched:** Usability; data quality
- **Why it matters, in plain words:** An organisation can be created or renamed with an empty name, and a person can be created with an empty id, username or display name. `required` only demands that the key is present.
- **Concrete case:** `PUT /api/admin/organizations/ORG1` with `{"orgName": ""}` answers 200 and the tree shows a nameless node. `POST /api/admin/users` with `displayName: " "` answers 201.
- **Where:** `AdminEndpoints.cs:113-143` and `:355` (organisation); `:891-933` (user create, no text checks)
- **The change:** Trim, and answer 400 on blank `orgName`, `userId`, `username` and `displayName`. Restrict `userId` and an explicit `orgId` to a safe character set: both are embedded in stream ids, URLs and the materialized path, where a `/` in `orgId` would add a path segment.
- **Size:** S
- **Register status:** NEW (SEC-075 covers the password only; QUAL-281 covers the rename race only)

### API-ADMIN-13: Correct comments and one doc table that state things the code no longer does
- **Priority:** P3
- **Kind:** doc drift
- **Severity:** MEDIUM (misinforms a reader)
- **Invariant or trade-off touched:** Auditability of the codebase (PAT-032)
- **Why it matters, in plain words:** These are the lines a new contributor reads first, and each says something false today.
- **Concrete case / Where:**
  - `Program.cs:415-420` and `:573-577` say no writer emits the unit events and the units CRUD "ships in a later sprint". `UnitEndpoints.cs` emits all of them.
  - `Program.cs:630-638` narrates "Sub-Sprint 1 has zero markers → fast-path no-op"; about a hundred markers are now registered.
  - `Program.cs:81-82` is a line whose own comment says it shapes neither the document nor the runtime. Delete the line.
  - `AgreementEntitlementEndpoints.cs:26-30` says edits "must target the canonical (ACTIVE) config"; the code refuses those too (see API-ADMIN-1).
  - `AdminEndpoints.cs:595` cites ":423" and ":442" for checks that sit at `:553` and `:572`.
  - `docs/ARCHITECTURE.md:99` lists "token refresh" (no such route exists). `:101` says AdminEndpoints has "8 CRUD endpoints" (it maps 17). The table omits the Unit, ReportingLine, EmployeeProfile, EmploymentDate, CustomaryDay and HrFacts groups.
- **The change:** Rewrite each to what is true now. In ARCHITECTURE.md, replace the hand-kept table with a pointer to `ApiEndpoints.MapAll`.
- **Size:** S
- **Register status:** NEW

### API-ADMIN-14: Remove the audit mappers for events nothing can emit
- **Priority:** P3
- **Kind:** simplification
- **Severity:** LOW
- **Invariant or trade-off touched:** Architectural integrity (dead wiring)
- **Why it matters, in plain words:** Ten event types have a mapper and a start-up registration but no code that creates them. They are kept "for replay safety of historical streams", but the project's standing rule is reseed, don't migrate, so there are no historical streams.
- **Concrete case:** A search of `src` for `new <Event>` outside the mappers finds no creation site for `RoleConfigOverrideCreated/Updated/Superseded/SoftDeleted`, `MerarbejdeDiscretionary`, `OvertimeNecessityAcknowledged`, `ConfigBugCorrected`, `LocalConfigurationChanged`, `EntitlementConfigSeeded` or `UserEnhederChanged`. A seeder that writes rows by SQL would not show up in that search, so check `EntitlementConfigSeeded` before deleting.
- **Where:** `Program.cs:305-306`, `:334-350`, `:369-374`; the matching files under `AuditMappers/`
- **The change:** Delete the mapper, marker, serializer entry and catalog row for each type confirmed to have no emitter, together with QUAL-038's dormant repository. Or record one owner ruling that ADR-024 dormancy is kept.
- **Size:** S
- **Register status:** KNOWN QUAL-038 covers the repository only; the mappers and registrations are not in the row.

Not examined in depth: the users PUT (`AdminEndpoints.cs:1632-2924`, already QUAL-129), `EmployeeProfileEndpoints`, `EmploymentDateEndpoints`, `EmployeeHrFactsEndpoints`, `EmploymentHistoryEndpoints`, `PositionOverrideEndpoints`, and `Contracts/**` beyond the types the handlers above use.

slice-summary: 14 suggestions (P1 1, P2 6, P3 7); the one thing to do first: Let entitlements be edited again after an agreement has been cloned or published
