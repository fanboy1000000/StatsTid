reviewed-by-model: claude-fable-5-2

Slice 10 (TRUTH), second lens. Coverage: all four test projects were scanned by pattern (skips, environment gating, swallowed exceptions, assertion-less tests). I read in full both Smoke files, the root-level legacy Unit files, `OkVersionRuntimeRegressionTests.cs`, and a sample of DemoSeed, Unit/Rules and Regression/Payroll. Documents checked against code: `ARCHITECTURE.md`, `SECURITY.md`, `FRONTEND.md`, `SYSTEM_TARGET.md`, ADR-001 to 016 and ADR-034. ADR-017 to 045 were read only at status-line level. The tests written from about S133 onward are consistently honest (hand-derived figures, stated red conditions); nearly everything below sits in older tests or in documents. Every item was verified by opening the code. All paths are under `C:\Users\b200895\source\repos\StatsTid\`.

### TRUTH-1: Make a retried payroll export actually deliver, and pin the failed-delivery path
- **Priority:** P2
- **Kind:** defect · test gap · doc drift
- **Severity:** HIGH
- **Invariant or trade-off touched:** Integration isolation & delivery; Domain correctness (payroll boundary)
- **Why it matters, in plain words:** When the pay system is unreachable at the moment a month is exported, the month is locked and the lines are marked "failed". Nothing ever sends them again. If the operator repeats the same call, the system answers "success" without sending anything. The documents describe delivery as tracked and guaranteed.
- **Concrete case:**
  1. The pay target is down and March is exported for emp001. The record is committed and the month locked (`:463`); the POST fails and the envelope is marked `failed` (`:504`), with `Success=false`.
  2. The operator repeats the call. The lines hash the same, so `IsNew: false` (`:459`), and `if (!written.IsNew …) return Success = true` (`:479`) skips the POST and leaves the envelope `failed`.
  3. The only poller of `outbox_messages` filters `destination = 'external'` (`EventConsumerService.cs:98`), so `payroll` envelopes are never retried.
  4. The envelope is also written after the commit (`:486`), so a crash between `:463` and `:486` leaves a locked month with no envelope at all.
  5. No test makes the delivery fail: every host harness answers 200 on `/api/payroll/receive`.
- **Where:** `C:\Users\b200895\source\repos\StatsTid\src\Integrations\StatsTid.Integrations.Payroll\Services\PayrollExportService.cs:459-506`; `C:\Users\b200895\source\repos\StatsTid\src\Integrations\StatsTid.Integrations.External\Services\EventConsumerService.cs:94-101`; `C:\Users\b200895\source\repos\StatsTid\docs\ARCHITECTURE.md:139,172`
- **The change:**
  - Write the envelope inside the export transaction.
  - On an idempotent repeat, read the envelope's status and re-send when it is not `delivered`, or answer "recorded, not delivered" instead of success.
  - Add a host test: delivery returns 500, then a retry, asserting what was sent and what was answered.
  - State in `ARCHITECTURE.md` that delivery is best-effort today.
- **Size:** M
- **Register status:** KNOWN, but the row is under-stated: the O-row "Failed ordinary payroll delivery" in `docs/operations/hr-follow-up-process-register.md:211-213` and ADR-034 D2's "handed off ≠ delivered". The row says "no surface"; it does not say that a retry reports success with nothing sent, or that the envelope is not transactional. It has no QUAL row.

### TRUTH-2: Rewrite or delete the four OK-version "runtime" tests that only test the date lookup
- **Priority:** P2
- **Kind:** test gap (name claims more than the assertion)
- **Severity:** HIGH (OK-version transitions are invariant-adjacent; rubric: vacuous test)
- **Invariant or trade-off touched:** Domain correctness (OK-version transitions)
- **Why it matters, in plain words:** Four tests are named after what payroll and the correction service do at the OK24 to OK26 change. Each one only calls the date-to-version lookup and never touches the service it names. Anyone reading the test list believes the service behaviour is pinned; it is not pinned in this file.
- **Concrete case:**
  - `PeriodCalculationService_LogsDriftWhenEntryDateMismatchesPeriodOk` (`:365-377`) asserts three resolver results. A search of `PeriodCalculationService.cs` for "drift", "mismatch" and "resolves to a different" finds only unrelated lines, so that warning appears to be gone and the test stays green regardless.
  - `RetroactiveCorrection_SingleVersionAuditUsesPeriodStartResolution` (`:402-415`) asserts `"OK26" == resolver(2026-05-01)` and `"OK24" != "OK26"`. If the service went back to trusting the caller's version, it would still pass.
  - `AbsenceStraddleTransition_RequiresCallerSplit` (`:172-190`) proves the opposite of its name, by its own comment, and cites `POST /api/absences`, which no longer exists.
  - `WeeklyCalculate_WeekContainingTransition_ResolvedByWeekStart` (`:209-225`) pins a rule for an endpoint deleted in S33.
  - In test 8 (`:271-273`) the test splits the entries itself with `.Where(e => e.Date < transitionDate)`, so the product's split is not what is tested.
- **Where:** `C:\Users\b200895\source\repos\StatsTid\tests\StatsTid.Tests.Regression\OkVersionRuntimeRegressionTests.cs:172-190, 209-225, 271-273, 365-377, 402-415`
- **The change:** Delete tests 7, 9 and 10. Their real pins are `tests/StatsTid.Tests.Unit/Payroll/OkVersionCanonicalizationTests.cs` and `tests/StatsTid.Tests.Regression/Payroll/OkTransitionFlexChainTests.cs`. Rename test 6 to what it asserts. Rename the class to `OkVersionResolverBoundaryTests` and fix the header's "runtime paths" claim.
- **Size:** S
- **Register status:** NEW (no row names this file)

### TRUTH-3: Finish QUAL-095: about 30 legacy tests still assert their own setup, and two assert rules the product has dropped
- **Priority:** P2
- **Kind:** test gap (mock-echo family)
- **Severity:** HIGH (family, owner-promoted in 2026-08)
- **Invariant or trade-off touched:** Enforcement layer (test counts overstate protection)
- **Why it matters, in plain words:** S133 cleaned four files of tests that build an object and then check the values they just typed in. The same pattern survives in seven sibling files. Two of them compute a formula inside the test and call it the product's norm and overtime calculation; the product no longer uses that formula.
- **Concrete case:**
  - `Sprint13BalanceTests.NormHoursExpected_CalculatesCorrectly` (`:79-86`) asserts `(weekdays / 5.0m) * weeklyNorm` computed in the test. A search of `BalanceEndpoints.cs` and `ApprovalEndpoints.cs` finds no such expression any more.
  - `OvertimeHours_CalculatesCorrectly` (`:92-98`) asserts `Math.Max(0, actual - expected)` as "overtime", while the engine now sends every surplus hour to flex.
  - `Sprint7ApprovalTests` (`:18-121`) holds four "state machine" tests that set `Status = "DRAFT"` and assert `"DRAFT"`.
  - `Sprint6SecurityTests` (`:179-260, 406-486`) holds seven `*_Model_Constructs*` tests in a file named Security.
  - Also: `Sprint5ModelTests:115-194, 359-446` (the diff is subtracted in the test), `Sprint11Tests:369-500`, `Sprint14PositionOverrideTests:132-162`, `Sprint4ModelTests:105-189`.
  - `Sprint11Tests:663-724` are QUAL-113's shape (same call twice).
  - None of these can fail on a product regression.
- **Where:** `C:\Users\b200895\source\repos\StatsTid\tests\StatsTid.Tests.Unit\` — `Sprint13BalanceTests.cs`, `Sprint7ApprovalTests.cs`, `Sprint5ModelTests.cs`, `Sprint11Tests.cs`, `Sprint14PositionOverrideTests.cs`, `Sprint4ModelTests.cs`, `Security\Sprint6SecurityTests.cs`
- **The change:** Delete the echo tests and keep the real serializer round-trips and formatter tests. Move the survivors into files named for what they test. Record the count removed.
- **Size:** S
- **Register status:** KNOWN QUAL-095, and the row is out of date. It is listed as FIXED (S133) at `docs/operations/quality-finding-register.md:80`, but the fix covered only the four files the row names. QUAL-113's row names only `RegressionTests.cs`.

### TRUTH-4: Decide what the monthly "SLS file" is: the formatter the docs and tests describe is never called by the export
- **Priority:** P2
- **Kind:** doc drift · design improvement
- **Severity:** MEDIUM (misinforms a reader; payroll-boundary tests on unreachable code)
- **Invariant or trade-off touched:** Domain correctness (payroll boundary); Auditability (the "Export File" link of the trace)
- **Why it matters, in plain words:** The documents say payroll produces a pipe-delimited SLS file and that every paid figure traces through to an export file. The monthly export actually sends a JSON object to the pay target. The file formatter for ordinary months has no production caller, yet tests about the file's format, checksum and mixed-version content run against it.
- **Concrete case:**
  - `SlsExportFormatter.Format` (`SlsExportFormatter.cs:28`) has zero callers in `src`. The only production use of the class is `FormatCorrections` at `Program.cs:837`, a stateless endpoint that formats whatever lines the caller posts.
  - The export sends `new { exportId, lines, exportedAt }` (`PayrollExportService.cs:485-491`).
  - `MixedVersionExportTests.cs:90` and `Sprint5ModelTests.cs:221-347` call `Format` themselves, so "the SLS output is correct across OK versions" is proven about text no export produces.
  - Doc sentences contradicted: `ARCHITECTURE.md:127`; `SYSTEM_TARGET.md:498`.
- **Where:** `C:\Users\b200895\source\repos\StatsTid\src\Integrations\StatsTid.Integrations.Payroll\Services\SlsExportFormatter.cs:28`; `…\Payroll\Program.cs:827-846`; `…\Payroll\Services\PayrollExportService.cs:485-491`; `C:\Users\b200895\source\repos\StatsTid\docs\ARCHITECTURE.md:127`
- **The change:** Owner choice, to be made with the ROADMAP "pay-system delivery" epic: either the export stores and delivers the formatted file (so the trace is real), or the docs say "JSON lines to a stand-in; file format parked" and the `Format` tests are labelled as pinning a parked formatter.
- **Size:** S for the doc route, M for the build route
- **Register status:** NEW (the same class as QUAL-037, which covers the replay surface)

### TRUTH-5: Enforce "append-only" in the database for the event store and the audit tables
- **Priority:** P2
- **Kind:** risk · design improvement
- **Severity:** MEDIUM `(unproven as a defect)`
- **Invariant or trade-off touched:** Auditability
- **Why it matters, in plain words:** Auditability rests on events and audit rows never being changed. Today that is a habit of the code, not a property of the database, and no test or scan would notice a future `UPDATE events`.
- **Concrete case:** `(unproven)` No product code mutates these tables today: a search of `src`, `tools` and `docker` for UPDATE or DELETE on `events`, `audit_log`, `audit_projection` and `*_audit` finds only `outbox_events` bookkeeping. `docker/postgres/init.sql` contains no `CREATE TRIGGER`, `CREATE RULE` or `REVOKE`. The sentences this leaves unsupported are ADR-007 "Audit log table has no UPDATE/DELETE — only INSERT" and `SECURITY.md:288`. Proof of a defect would be any code path or migration block that rewrites a row.
- **Where:** `C:\Users\b200895\source\repos\StatsTid\docker\postgres\init.sql:21, 366, 2832` (and the 20 `*_audit` tables); `C:\Users\b200895\source\repos\StatsTid\docs\knowledge-base\decisions\ADR-007-jwt-auth-rbac-correlation-ids.md`
- **The change:** Add one trigger function that raises on UPDATE or DELETE and attach it to `events`, `audit_log`, `audit_projection` and the `*_audit` tables; this is cheap under reseed-don't-migrate. Add one Docker test that attempts an UPDATE and expects the refusal. Check the test fixtures' cleanup first.
- **Size:** S–M
- **Register status:** NEW

### TRUTH-6: Make "every endpoint requires authorization" true by default
- **Priority:** P2
- **Kind:** risk · test gap
- **Severity:** MEDIUM `(unproven as a defect)`
- **Invariant or trade-off touched:** Security & access control
- **Why it matters, in plain words:** The security document says every endpoint must name a policy. Nothing enforces it: a new route that forgets the call is public, and no test lists the routes to check.
- **Concrete case:** `(unproven)` My per-file count of route registrations against `RequireAuthorization` calls is consistent with only `/health` and `/api/auth/login` being open. The gap is the mechanism: `AuthorizationPolicies.cs:11-58` sets no `FallbackPolicy`, and no test reads `EndpointDataSource`. A new `app.MapGet("/api/x", …)` with no policy would answer anonymous callers and every suite would stay green.
- **Where:** `C:\Users\b200895\source\repos\StatsTid\src\Auth\StatsTid.Auth\AuthorizationPolicies.cs:11-58`; `C:\Users\b200895\source\repos\StatsTid\docs\SECURITY.md:261`
- **The change:** Set `FallbackPolicy = RequireAuthenticatedUser()` in `AddStatsTidPolicies`, with explicit `AllowAnonymous()` on `/health` and login in each host. Add one test per host that enumerates endpoints and fails on any without authorization metadata other than those two.
- **Size:** S
- **Register status:** NEW (no SEC row mentions a fallback policy)

### TRUTH-7: Bring the approval lifecycle in the spec, the model comment and the API contract in line with the code
- **Priority:** P2
- **Kind:** doc drift
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Architectural integrity (one stated workflow); Usability (the contract clients read)
- **Why it matters, in plain words:** Three documents describe three different approval workflows, and the product spec's version is the one the code left at S9. A reader planning work on approvals from `SYSTEM_TARGET.md` starts from a state and a period type the product never produces.
- **Concrete case:**
  - `SYSTEM_TARGET.md:191-192`: "Period types: weekly or monthly" and "DRAFT → SUBMITTED → APPROVED or REJECTED".
  - Code: the send writes `EMPLOYEE_APPROVED` (`ApprovalEndpoints.cs:2819`) and `PeriodType = "MONTHLY"` is the only value written (`:2794`). No `/submit` route exists; `SUBMITTED` survives only as an accepted legacy input (`:421`).
  - ADR-012's transition table has no APPROVED → DRAFT reopen, which the code allows (`:2024-2028`).
  - `ApprovalPeriod.cs:11` comment lists "DRAFT, SUBMITTED, APPROVED, REJECTED".
  - `ApprovalResponses.cs:58-61` cites `init.sql:882` and `:1119`; the CHECKs are at `:1066` and `:1303`.
- **Where:** `C:\Users\b200895\source\repos\StatsTid\SYSTEM_TARGET.md:191-192`; `…\docs\knowledge-base\decisions\ADR-012-two-step-approval-flow.md`; `…\src\SharedKernel\StatsTid.SharedKernel\Models\ApprovalPeriod.cs:11`; `…\src\Backend\StatsTid.Backend.Api\Contracts\ApprovalResponses.cs:58-61`
- **The change:** Correct §H (owner-approved spec edit) to the as-built machine, which `ARCHITECTURE.md:209-212` already shows. Add the APPROVED reopen and the employee's own reopen to ADR-012 as an amendment. Fix the model comment and drop the line pins.
- **Size:** S
- **Register status:** NEW

### TRUTH-8: Remove or rewrite the "until then" notes in SYSTEM_TARGET that describe the system before S148
- **Priority:** P3
- **Kind:** doc drift
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Audience & Explanation Standard
- **Why it matters, in plain words:** The spec's 2026-10 notes each end with what the code does "until then". After S148 to S150 most of those sentences are false in the present tense, and one note contradicts another about whether +50 % overtime is built.
- **Concrete case:**
  - `:46` "Until then payroll still judges each Monday–Sunday week": the monthly core is built.
  - `:53` and `:174` "flex above them is paid out": forfeiture is built.
  - `:95` "the code keeps three separate holiday lists, and all three count Grundlovsdag": `DanishCalendar` is the one authority, and `SupplementRuleTests.cs:159` pins Grundlovsdag as not a holiday.
  - `:216` "Until then the rule engine reads configs compiled into the code": false since S148.
  - `:67` says the flat +50 % is "built in S148 stage 1", while `:403` and `ARCHITECTURE.md:13` say no +50 % exists until stage 2.
- **Where:** `C:\Users\b200895\source\repos\StatsTid\SYSTEM_TARGET.md:46, 53, 67, 95, 174, 216`
- **The change:** Replace each "Until then …" with "Built in S1xx" or "Not yet built: stage 2", and fix `:67` to match `:403`. Add an "until then" phrase check to the close checklist.
- **Size:** S
- **Register status:** NEW

### TRUTH-9: Replace SECURITY.md's line-number pins with symbol names, and gate them
- **Priority:** P3
- **Kind:** doc drift
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Security & access control (the stated model must be checkable)
- **Why it matters, in plain words:** The security document proves its claims by pointing at exact lines. More than half the pointers I sampled now land on unrelated code, so a reviewer cannot confirm the guard exists without searching.
- **Concrete case:** Of about 35 pins checked, about 23 miss. Examples: `ApprovalEndpoints.cs:357` (self-guard) is now a comment about a retry loop; `:653` is `};`; `:1891` is a parameter line; `ApprovalPeriodRepository.cs:1939` (the sender predicate) is the DRAFT arm; `OrgScopeValidator.cs:349-350` and `:385` are blank lines; `UserRepository.cs:445`, `SettlementCloseService.cs:517` and `OvertimeEndpoints.cs:387, :483` are all unrelated. Still correct: `ApprovalVisibility.cs:59-60`, `DesignatedApproverAuthorizer.cs:401`, `ComplianceEndpoints.cs:243-249`. `SECURITY.md:217` also cites a pinning test, `S100EnhedHierarchyTests`, that exists nowhere in `tests/`.
- **Where:** `C:\Users\b200895\source\repos\StatsTid\docs\SECURITY.md:120, 141, 169, 184-192, 205, 217, 253-255`
- **The change:** Cite method or guard names (for example `ApprovalSelfGuard` in the approve handler), not lines. Extend `tools/check_docs.py` so a `File.cs:NNN` pin in a current-truth doc must either carry `at <sha>` or resolve to a named symbol on that line. The register already proposes this for `init.sql:NNN` (`quality-finding-register.md:69-70`).
- **Size:** M
- **Register status:** NEW for SECURITY.md

### TRUTH-10: Say plainly that the External integration context is a scaffold, or make it real
- **Priority:** P3
- **Kind:** doc drift · test gap
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Integration isolation & delivery
- **Why it matters, in plain words:** The architecture document presents outbound integrations as asynchronous, idempotent, with circuit breaker, exponential backoff and delivery tracking. In the code nothing ever queues a message for it, there is no backoff, and its "locked" read does not lock.
- **Concrete case:**
  - No code inserts `destination = 'external'`: the only writers of `outbox_messages` are `PayrollExportService.cs:890` and `RetroactiveCorrectionService.cs:599`.
  - `ExponentialBackoff` has no caller (already QUAL-032); retries run every 5 seconds until 10 attempts.
  - `GetPendingMessagesWithLockAsync` runs `FOR UPDATE SKIP LOCKED` with no transaction (`EventConsumerService.cs:91-110`), so the lock ends with the statement and two instances would both send the same row.
  - The send carries no idempotency key (`ExternalApiClient.cs:21-30`).
  - The diagram's orchestrator → external arrow is refused by the allow-list (`OrchestratorScopeHelpers.cs:48`).
  - No test covers the consumer or the tracker, and `CircuitBreakerTests.cs` never reaches HalfOpen or `ExecuteAsync`.
- **Where:** `C:\Users\b200895\source\repos\StatsTid\docs\ARCHITECTURE.md:32-46, 133-139`; `C:\Users\b200895\source\repos\StatsTid\src\Integrations\StatsTid.Integrations.External\Services\EventConsumerService.cs:91-110`
- **The change:** Now: one paragraph in `ARCHITECTURE.md` ("scaffold: no producer, fixed 5 s retry, not safe for two instances"), and remove the dead arrow. When the integration epic starts: transactional claim, backoff, idempotency key, tests.
- **Size:** S (doc) / L (build, already on the ROADMAP)
- **Register status:** KNOWN in part (QUAL-032; the HRP O-row on the dead-letter). NEW: no producer, the non-locking read, the doc's present-tense claims.

### TRUTH-11: Stop silently using OK26 for dates after 31 March 2028, and correct ADR-003
- **Priority:** P3
- **Kind:** design improvement · doc drift
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness (OK-version transitions)
- **Why it matters, in plain words:** The agreement periods are two hard-coded date ranges. A date beyond the last one is quietly treated as OK26 for good, and a test pins that. The ADR says the boundaries must be configurable and the spec says a Global Admin manages transitions; neither is true.
- **Concrete case:** `OkVersionResolver.ResolveVersion(2028-04-03)` returns "OK26" (`OkVersionResolver.cs:16-39`; pinned by `OkVersionRuntimeRegressionTests.cs:158-163`). When OK28 exists, every entry after 1 April 2028 is calculated and exported under OK26 with no warning until someone edits the array. ADR-003 Consequences: "OK version boundaries must be configurable (not hardcoded dates)".
- **Where:** `C:\Users\b200895\source\repos\StatsTid\src\SharedKernel\StatsTid.SharedKernel\Calendar\OkVersionResolver.cs:16-39`; `…\docs\knowledge-base\decisions\ADR-003-ok-version-resolved-by-entry-date.md`
- **The change:** Small step: amend ADR-003 to say "compiled constant, by decision" and make payroll refuse (or flag in the manifest) a month beyond the last known period rather than clamping. Larger step, a backlog item: dated OK periods as data.
- **Size:** S / L
- **Register status:** NEW (QUAL-147 and QUAL-148 concern the stored `ok_version` column, not the boundary table)

### TRUTH-12: Correct the small false statements in ARCHITECTURE.md and the foundational ADRs
- **Priority:** P3
- **Kind:** doc drift
- **Severity:** MEDIUM (as a family)
- **Invariant or trade-off touched:** Architectural integrity (agents are briefed from these files)
- **Why it matters, in plain words:** These are the documents every agent prompt draws on. Each item is small, but together they brief agents with a four-role model, a refresh endpoint that does not exist and a test style the project has ruled worthless.
- **Concrete case:**
  - `ARCHITECTURE.md:99` "Login, token refresh": `AuthEndpoints.cs:16` maps only login, and ADR-009 relies on "re-login or refresh".
  - `ARCHITECTURE.md:101` "8 CRUD endpoints": `AdminEndpoints.cs` maps 18.
  - `ARCHITECTURE.md:95-110` lists 12 endpoint groups of 32.
  - `ARCHITECTURE.md:167` says "No database, no HTTP calls, no file I/O. Enforced by the assembly graph": the graph blocks only Infrastructure. Nothing blocks a clock, `HttpClient` or file call in `src/RuleEngine`, and no source-scan guard like `BusinessDateCalendarGuardTests` exists for it. The engine is clean today.
  - ADR-007 "four roles: Admin, Manager, Employee, ReadOnly" and "Maintain the four-role hierarchy… Use `[Authorize]`": five roles and `RequireAuthorization` in code, with no amendment.
  - ADR-002 and ADR-003 Agent Guidance require "determinism proof tests (same input → same output across multiple invocations)", exactly the shape QUAL-113 ruled vacuous.
  - ADR-016 `:159` and `init.sql:2283` name `audit_log.payload_jsonb`; the column is `details` (`init.sql:379`).
- **Where:** `C:\Users\b200895\source\repos\StatsTid\docs\ARCHITECTURE.md:95-110, 167`; `…\docs\knowledge-base\decisions\ADR-002…, ADR-003…, ADR-007…, ADR-009…, ADR-016…:159`; `…\docker\postgres\init.sql:2283`
- **The change:** One Orchestrator docs pass. Add a dated amendment note to ADR-002, 003, 007 and 009. Add a rule-engine purity source scan (forbidden: `DateTime.Now/UtcNow`, `HttpClient`, `File.`, `Random`, `Environment.`) to `tests/StatsTid.Tests.Unit/ArchitectureConstraints`.
- **Size:** S
- **Register status:** NEW (QUAL-080 covers other `ARCHITECTURE.md` lines; QUAL-091 covers ADR-023)

### TRUTH-13: Rename or correct `FlexDelta` on correction lines: the comment says "balance delta", the value is payout hours
- **Priority:** P3
- **Kind:** defect (wrong comment and field meaning) · doc drift
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness (payroll boundary); Auditability
- **Why it matters, in plain words:** A correction line carries a field that reads as "how much the flex balance moved". It actually holds the hours paid out in cash, which is zero in almost every case since flex above the cap is now forfeited. ADR-013 still tells administrators to use it as the signal for correcting later months.
- **Concrete case:** A correction moves March's closing flex from 10 to 12 with no 1:1 cash action. `ExtractFlexDelta` sums the `FLEX_BALANCE` result's line items (`RetroactiveCorrectionService.cs:717-729`), which are payout lines only (`FlexBalanceRule.cs:65`), so the flex line's `FlexDelta` is 0 (`:801`). The method comment says "Extracts the flex balance delta". ADR-013's own 2026-10 footnote admits the mismatch, but its Consequences section still calls the field "the signal". `Sprint11Tests.cs:369-435` "pins" the field by setting and reading it.
- **Where:** `C:\Users\b200895\source\repos\StatsTid\src\Integrations\StatsTid.Integrations.Payroll\Services\RetroactiveCorrectionService.cs:712-729, 801`; `…\docs\knowledge-base\decisions\ADR-013-retroactive-corrections-single-period-no-cascade.md` (Consequences)
- **The change:** Either fill the field from the event's `ClosingFlexBalanceAfter − Before`, which exists since S146, or rename it `FlexPayoutHours`. Fix the comment and ADR-013's Consequences. Replace the echo tests with one correction test asserting the value.
- **Size:** S
- **Register status:** NEW as a finding (ADR-013's footnote records the fact; no QUAL row)

### TRUTH-14: Make the composed-stack smoke test prove that an export reaches the pay target
- **Priority:** P3
- **Kind:** test gap
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Integration isolation & delivery
- **Why it matters, in plain words:** The smoke test named "MockPayroll receives export" posts a hand-made payload straight to the stand-in and checks that the stand-in says OK. It tests the test double, not the product. No test anywhere looks at what the stand-in actually received from a real export.
- **Concrete case:** `SmokeTests.MockPayroll_ReceivesExport` (`:194-203`) never calls the payroll service. `PayrollCalcAuditSmokeTests` runs a real March export with one 7.4 h absence line but asserts only the response and the audit row. `docker/mock-payroll/Program.cs` already offers `GET /api/payroll/received`, and no file under `tests/` or `frontend/e2e*` calls it. If the payroll service's delivery URL or payload broke, CI would stay green.
- **Where:** `C:\Users\b200895\source\repos\StatsTid\tests\StatsTid.Tests.Smoke\SmokeTests.cs:194-203`; `…\tests\StatsTid.Tests.Smoke\PayrollCalcAuditSmokeTests.cs:125-150`; `…\docker\mock-payroll\Program.cs`
- **The change:** In `PayrollCalcAuditSmokeTests`, after the 200, read `/api/payroll/received` and assert an entry with this call's `exportId` and the 7.4 h line. Delete or rename `MockPayroll_ReceivesExport`. Do it together with TRUTH-1.
- **Size:** S
- **Register status:** NEW

slice-summary: 14 suggestions (P1 0, P2 7, P3 7); the one thing to do first: Make a retried payroll export actually deliver, and pin the failed-delivery path
