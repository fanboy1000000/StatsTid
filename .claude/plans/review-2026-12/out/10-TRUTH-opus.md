lens-model: claude-opus-5-6

Everything below comes from reading code and searching. I ran no build or test. Where I say "no test covers this", it means a search found none.

### TRUTH-1: Give a failed payroll delivery a way to be sent again, before QUAL-258 is fixed
- **Priority:** P1
- **Kind:** defect
- **Severity:** HIGH
- **Invariant or trade-off touched:** Integration isolation & delivery; Domain correctness (the payroll boundary)
- **Why it matters, in plain words:** Exporting a month does two things: it locks the month, then it sends the pay lines to payroll. If the sending fails, the month stays locked and nothing sends it again. A retry is refused with an untrue message ("different content; use a correction"). The planned fix for that message (QUAL-258) would make things worse: the retry would then report success although payroll never got the month.
- **Concrete case:**
  1. June has pay lines. `/calculate-and-export` commits the record and payroll answers 503. The envelope becomes `failed` and the caller gets 422.
  2. The caller retries and gets 409 "different content", because every line carries a fresh manifest id (QUAL-258).
  3. The caller follows the advice and runs a correction. Corrections only produce lines where hours or amounts differ, so an unchanged June produces none.
  4. After a QUAL-258 fix, step 2 reaches the same-hash branch instead. That branch returns `Success = true` without checking whether delivery ever happened.
- **Where:**
  - `src/Integrations/StatsTid.Integrations.Payroll/Services/PayrollExportService.cs:463` (lock commits), `:476-482` (the comment "was delivered already" is false after a failed send), `:491-504` (the send), `:143` ("NO background payroll dispatcher")
  - `src/Integrations/StatsTid.Integrations.Payroll/Program.cs:581`
  - `src/Integrations/StatsTid.Integrations.Payroll/Services/RetroactiveCorrectionService.cs:769-770`
  - `src/Integrations/StatsTid.Integrations.External/Services/EventConsumerService.cs:98` (re-reads failed envelopes, but only for `destination = 'external'`)
- **The change:**
  - Store the export id on the `outbox_messages` envelope.
  - In the same-content branch, look up that envelope. If it is not `delivered`, re-send the stored payload under the same export id and report the real outcome.
  - Write the envelope in the same transaction as the export record. Today it is written after the commit, so a crash in between leaves no envelope at all.
  - Write the test first, with a payroll stub that fails once: export, 422, retry, delivered exactly once, one export record.
  - Put this in the same task as QUAL-258, or before it. Correct the two "already delivered" comments (`:144`, `:476`).
- **If we skip it:** a short payroll outage leaves a locked month that payroll never received, and the obvious next fix hides it.
- **Size:** M
- **Register status:** KNOWN in part, and under-rated.
  - `docs/operations/hr-follow-up-process-register.md` (O-row "Failed ordinary payroll delivery") records only "No surface". Its code pointer (`:232-243`) is out of date.
  - QUAL-258 says "Nothing wrong is written" and does not consider a failed delivery.
  - QUAL-062 (failure logged at Information) is still true, now at `:495`.
  - The missing re-send, and the danger in fixing QUAL-258 alone, are NEW.

### TRUTH-2: Mark the old authority decisions (ADR-007, 008, 009, 012) as narrowed, and correct their agent instructions
- **Priority:** P2
- **Kind:** doc drift
- **Severity:** HIGH
- **Invariant or trade-off touched:** Security & access control
- **Why it matters, in plain words:** The product dropped the idea that rights over one organisation reach everything below it. The old decision record still tells agents to build it that way, and the index lists it as plainly "approved". Agents are briefed from that index, so this text can become code.
- **Concrete case:** A Security agent building a new scoped read is given ADR-008. It follows "use `targetPath.StartsWith(scopePath)` (see `RoleScope.CoversOrg`)". A LocalHR user with a scope on `/MIN1/` then sees `/MIN1/STY1/`. The real `RoleScope.CoversOrg` refuses that, because it compares for exact equality.
- **Where:**
  - `docs/knowledge-base/decisions/ADR-008-materialized-path-org-hierarchy.md:7,20,30`
  - `docs/knowledge-base/decisions/ADR-009-scope-embedded-jwt.md:11` ("and descendants") and its Rationale ("re-login or refresh"; there is no refresh route)
  - `docs/knowledge-base/decisions/ADR-012-two-step-approval-flow.md:38` (approval by organisation scope and the 428 confirmation, both retired in S94), `:33` (omits reopening an APPROVED month), `:54` (cites the retired `POST /api/time-entries`)
  - ADR-007's Agent Guidance ("Maintain the four-role hierarchy"; there are five roles, and the four it names include the legacy Admin, Manager and ReadOnly)
  - `docs/knowledge-base/INDEX.md:16,17,20,142,243`
  - The code: `src/SharedKernel/StatsTid.SharedKernel/Security/RoleScope.cs`
- **The change:**
  - Add an "Amended by ADR-035" banner to ADR-008, 009 and 012.
  - Replace ADR-008's guidance with "exact Organisation match through `RoleScope.CoversOrg` / `OrgScopeValidator`; never prefix-match".
  - Correct ADR-007's role list.
  - Change the INDEX status to "approved, narrowed by ADR-035", and add ADR-035 to the `authorization`, `rbac`, `scopes` and Security rows.
- **If we skip it:** the next agent briefed from the index may rebuild retired access rules, and only review would catch it.
- **Size:** S
- **Register status:** NEW

### TRUTH-3: Prove that granting or revoking a role, and creating or editing an organisation, reaches the audit view
- **Priority:** P2
- **Kind:** test gap
- **Severity:** HIGH
- **Invariant or trade-off touched:** Auditability; Security & access control
- **Why it matters, in plain words:** Thirteen tests are named "if the save fails, no audit row is left behind". None of them ever tries to write an audit row, so finding none proves nothing. For role changes, no other test checks that the real endpoint writes its row to the audit view.
- **Concrete case:** Delete the `auditRepo.InsertAsync(...)` call at `AdminEndpoints.cs:3674` (role grant). By search, no test fails. The event names `RoleAssignmentGranted`, `RoleAssignmentRevoked` and `OrganizationUpdated` appear only in tests that perform the audit insert themselves, or in serializer tests. The role endpoint tests check a different table, `role_assignment_audit`.
- **Where:**
  - Never attempt the audit write, all in `tests/StatsTid.Tests.Regression/PhaseE/`: `AuditProjectionCutoverTests.cs:237,263,283,307`; `AuditProjectionFamilyCutoverTests.cs:200,220,248,276`; `AuditProjectionCatalogCloseTests.cs:215,235,255,284`; `AuditProjectionCrossProcessTests.cs:97`
  - Production writes: `src/Backend/StatsTid.Backend.Api/Endpoints/AdminEndpoints.cs:3674` (grant), `:3846` (revoke)
  - The two `*_SecondEnqueueFails_*` tests (`AuditProjectionCutoverTests.cs:330,377`) do write a row and roll it back. Keep them.
- **The change:**
  - Add an `audit_projection` assertion (event type, target organisation, actor) to the existing endpoint tests in `RoleAssignmentGrantRevokeEndpointTests.cs`, and to an organisation create/update endpoint test.
  - Delete the 13 empty tests where a `WithThrowingOutbox()` endpoint test already exists (organisation create, role grant, agreement config, position override). Convert the others to that pattern.
  - Confirm each new assertion by removing the production line once and seeing it fail.
- **If we skip it:** the audit view can silently lose role changes while the suite stays green.
- **Size:** M
- **Register status:** KNOWN-BUT-CHANGED QUAL-016. That row says such tests "pin repo contracts". These 13 pin nothing, which is worse than the row states. I could not confirm that its member list includes the PhaseE files.

### TRUTH-4: Remove the payroll and balance tests that only check their own arithmetic
- **Priority:** P2
- **Kind:** test gap
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness (the payroll boundary)
- **Why it matters, in plain words:** Several tests with reassuring names calculate the answer inside the test and compare it with itself. They stay green whatever the product does. One presents itself as proof of "retroactive correction arithmetic integrity" and never calls the correction service.
- **Concrete case:** Swap the subtraction in `RetroactiveCorrectionService` so that it computes original minus corrected. `CorrectionExportLine_DiffMatchesBetweenOriginalAndCorrected` still passes. The test that does run the service is `RetroactiveCorrectionWindowTests.cs:189-191`, and it covers only a claw-back (a negative difference).
- **Where:**
  - `tests/StatsTid.Tests.Regression/RegressionTests.cs:707`
  - `tests/StatsTid.Tests.Unit/Sprint5ModelTests.cs:165,359,396`
  - `tests/StatsTid.Tests.Unit/Sprint13BalanceTests.cs:57,80,94` (weekday count, expected hours and overtime, with no production call)
  - `tests/StatsTid.Tests.Unit/Sprint7ApprovalTests.cs:19,43,70,98` (labelled "state machine tests", but they set a status and read it back)
  - `tests/StatsTid.Tests.Unit/Sprint11Tests.cs:200` (`…FullYear_CorrectNorm` asserts only that the norm is above zero)
- **The change:**
  - Delete the echo tests.
  - Add one test through the real service with an upward correction, one with an unchanged wage type (no line expected), and one with a wage type that appears only in the new result.
  - Give the full-year norm test an exact expected figure.
- **If we skip it:** the test count overstates what is protected, and an error in upward corrections could pass.
- **Size:** S
- **Register status:** KNOWN-BUT-CHANGED QUAL-095. Its file list is out of date: `TaskDispatcherTests`, `ReportingLineTests` and `Sprint7ScopeTests` now test real code, while the files above are not listed.

### TRUTH-5: Make the audit-log promise true, or narrow it
- **Priority:** P2
- **Kind:** doc drift
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability
- **Why it matters, in plain words:** The security document says the audit log "records all security-relevant operations". Three of the five services never write to it, including two that accept commands. A reader would look in the log, find nothing, and wrongly conclude that nothing happened.
- **Concrete case:** A GlobalAdmin calls `POST /api/external/send`, which sends data out of the system. No `audit_log` row is written. The same holds for `POST /api/orchestrator/execute`. Where the logging does exist, it writes after the request finishes with no `finally`, so a request whose exception passes through it leaves no row either.
- **Where:**
  - `docs/SECURITY.md:288`
  - `src/Integrations/StatsTid.Integrations.External/Program.cs:41,55`
  - `src/Orchestrator/StatsTid.Orchestrator/Program.cs:38,52`
  - `src/Infrastructure/StatsTid.Infrastructure/Security/AuditLoggingMiddleware.cs`
- **The change:**
  - Register `AuditLoggingMiddleware` in the External and Orchestrator hosts, with one test per host.
  - Write the row in a `finally`, recording status 500 on an exception.
  - Reword `:288` to name the hosts covered, and say that "append-only" is a convention and not enforced by the database (ROADMAP E11).
  - Update the SEC-038 and QUAL-009 rows.
- **If we skip it:** the document keeps promising a trail that two command routes do not leave.
- **Size:** S
- **Register status:** KNOWN-BUT-CHANGED SEC-038 and QUAL-009. Both say only the Backend has the audit middleware. Payroll now registers it too, and both hosts log policy denials, so the remaining gap is smaller than the rows say. The missing row on an exception is NEW.

### TRUTH-6: Mark the voluntary-hours requirement as not built and under reconsideration
- **Priority:** P2
- **Kind:** doc drift
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness
- **Why it matters, in plain words:** The product specification says employees can mark late work as their own choice, which switches off the rest-period check for that entry. Nothing lets them do this, and a later decision says the idea will be rerouted or retired. The specification mentions neither fact, so someone could build a feature the project has moved away from.
- **Concrete case:** An employee works until 23:00 by choice and starts at 08:00. The specification says no violation is recorded. The system records one, because the only place that creates a time entry never sets the flag. A frontend test even pins that no toggle exists.
- **Where:**
  - `SYSTEM_TARGET.md:278-306`
  - `src/Backend/StatsTid.Backend.Api/Endpoints/SkemaEndpoints.cs:3337-3354`
  - `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/RestPeriodRule.cs:307-320` (reads the flag)
  - `frontend/src/components/__tests__/SkemaDayPanel.test.tsx:307`
- **The change:** Add a marker at the top of the section: "Not built. The flag has no writer; ADR-043 and ADR-044 D6 have it rerouted or retired, and QUAL-255 proposes a per-person exemption instead." Leave the final wording to the owner when QUAL-255 is decided.
- **If we skip it:** an agent given this section will treat a contested idea as a firm requirement.
- **Size:** S
- **Register status:** KNOWN QUAL-255. The row covers the missing exemption correctly but does not say that the specification still demands the old flag.

### TRUTH-7: Bring child-sick-day and approval-status text in the specification up to date
- **Priority:** P3
- **Kind:** doc drift
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness
- **Why it matters, in plain words:** The specification still describes child sick days as 1, 2 or 3 depending on the agreement. That was found to be wrong and was fixed in the product. It also describes an approval flow the product has replaced.
- **Concrete case:** An agent given this section configures AC with 1 day under OK24. The seeded value is 2 days per illness under OK24 and 3 under OK26, for all agreements. The setting it names, `ChildSickDaysEntitlement`, does not appear in any C# file under `src`.
- **Where:** `SYSTEM_TARGET.md:348-352` against `docker/postgres/init.sql:1976-1982,2015-2020`; `SYSTEM_TARGET.md:191-192` (DRAFT → SUBMITTED → APPROVED) against ADR-012 (DRAFT → EMPLOYEE_APPROVED → APPROVED).
- **The change:**
  - State the 2- and 3-day values, the call-home hours under OK26, and that AC's OK26 value is provisional.
  - Replace the status flow and note SUBMITTED as legacy.
  - Check whether weekly periods can still be created before keeping "weekly or monthly". I did not check this.
- **If we skip it:** a corrected legal value could be "fixed" back to the wrong one from the specification.
- **Size:** S
- **Register status:** NEW as a specification gap; related to QUAL-236, which is fixed in code.

### TRUTH-8: Describe the external-integration service as a skeleton, and fix its lock before first use
- **Priority:** P3
- **Kind:** risk
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Integration isolation & delivery
- **Why it matters, in plain words:** The architecture document calls this service "async, event-driven, idempotent" with growing retry delays and tracked delivery. In practice nothing puts messages in its queue, the delays are fixed, and the lock meant to prevent double sending does not hold. It is harmless while unused. The risk is that someone trusts the description and starts using it.
- **Concrete case:** Once something queues an external message, run two copies of the service. Each selects the row with `FOR UPDATE SKIP LOCKED`, but outside a transaction, so the lock is released before the send. Both copies send it.
- **Where:**
  - `docs/ARCHITECTURE.md:16` and the "Integrations/External" section (about `:131-139`), which cites the superseded ADR-004
  - `src/Integrations/StatsTid.Integrations.External/Services/EventConsumerService.cs:95-101`
- **The change:**
  - Now: rewrite the section as "consumer skeleton: no producer, fixed 5 s poll, circuit breaker only".
  - Before the first producer: claim rows with an `UPDATE … SET status = 'sending' … RETURNING` and a lease time, and test it with two consumers.
- **If we skip it:** the first real external integration starts with duplicate sends that the document says cannot happen.
- **Size:** S for the text, M for the claim logic
- **Register status:** The unused backoff helper is KNOWN QUAL-032. The ineffective lock, the missing producer and the untested consumer are NEW.

### TRUTH-9: Replace line-number pointers in the security document with method names
- **Priority:** P3
- **Kind:** doc drift
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Security & access control
- **Why it matters, in plain words:** The security document backs its claims by pointing at exact lines of code. Many now land on blank lines or unrelated code, so nobody can confirm the claim without searching.
- **Concrete case:** A reviewer checking the separation-of-duties rule follows `ApprovalPeriodRepository.cs:1939` and lands on an unrelated error.
- **Where:** `docs/SECURITY.md:169,184,186,187,191,205,253,254`
- **The change:**
  - Cite `File.cs` plus the method name.
  - Add a soft check to `tools/check_docs.py` that every cited file and symbol exists. I read the first 150 lines and its list of checks; none covers pointers.
- **If we skip it:** the pointers rot again after each large sprint.
- **Size:** S
- **Register status:** KNOWN-BUT-CHANGED QUAL-084. The row counts three bad pointers in the residuals map. The rot now also covers the separation-of-duties section.

### TRUTH-10: Correct the architecture document's endpoint table
- **Priority:** P3
- **Kind:** doc drift
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Architectural integrity
- **Why it matters, in plain words:** The table is the first thing a new contributor reads to learn what the backend offers. It lists features that do not exist and leaves out most of those that do.
- **Concrete case:** The table promises "Login, token refresh", but the only auth route is login. It promises "Time registration CRUD", but only reads remain there, because writing goes through the Skema save. It lists 12 endpoint groups; there are 32 endpoint files.
- **Where:** `docs/ARCHITECTURE.md:97-110`
- **The change:** Fix those two rows, drop the "8 CRUD endpoints" count, and replace the hand-kept list with a link to the generated `docs/api/openapi.json` plus one line per domain.
- **If we skip it:** each sprint widens the gap.
- **Size:** S
- **Register status:** KNOWN QUAL-081. Its "11 of 24" is out of date; it is now 12 of 32.

### TRUTH-11: Rename the "OK24 to OK26 transition" regression test, or make it test a transition
- **Priority:** P3
- **Kind:** test gap
- **Severity:** LOW
- **Invariant or trade-off touched:** Domain correctness (OK-version transitions)
- **Why it matters, in plain words:** The test is named as proof that crossing from one agreement period to the next works. It runs two separate calculations, one per version, and never crosses the boundary.
- **Concrete case:** Break the splitting of a period that spans 1 April 2026. This test stays green, because neither of its calculations spans that date. Other tests may catch the break: `OkVersionRuntimeRegressionTests` exists, but I did not read it.
- **Where:** `tests/StatsTid.Tests.Regression/RegressionTests.cs:93`
- **The change:** Check whether `OkVersionRuntimeRegressionTests` covers a boundary-crossing month. If so, delete this test; if not, give it a period that crosses 1 April 2026.
- **If we skip it:** readers count it as cover it does not give.
- **Size:** S
- **Register status:** NEW. QUAL-113 covers the repeat-call determinism tests in the same file, not this.

### TRUTH-12: Tidy small wrong facts in the frontend document and ADR-016
- **Priority:** P3
- **Kind:** doc drift
- **Severity:** LOW
- **Invariant or trade-off touched:** none directly (documentation upkeep)
- **Why it matters, in plain words:** These are small contradictions that make readers doubt the rest. ADR-016 matters most: its status still says "proposed", although the payroll calculation is built on it.
- **Concrete case:** `docs/FRONTEND.md` gives 33 data hooks in one place and 28 in another; there are 33 files. An agent told to respect only approved decisions could treat ADR-016 as optional.
- **Where:**
  - `docs/FRONTEND.md:366` against `:225`
  - `docs/FRONTEND.md:161-185` (the route table omits `/admin/opfoelgning` and `/godkend/overtid`)
  - `docs/FRONTEND.md:283` (says 5 spec files; there are 6)
  - the ADR-016 status row in `docs/knowledge-base/decisions/`
- **The change:** Correct the three frontend facts, dropping counts where possible, and set ADR-016 to approved with its amendment dates.
- **If we skip it:** minor confusion only.
- **Size:** S
- **Register status:** NEW

slice-summary: 12 suggestions (P1 1, P2 5, P3 6); the one thing to do first: Give a failed payroll delivery a way to be sent again, before QUAL-258 is fixed
