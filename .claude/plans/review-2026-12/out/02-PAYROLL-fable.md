reviewed-by-model: claude-fable-5-2

Scope read: all of `src/Integrations/**` and `src/Orchestrator/**`, plus `Outbox/` and `Resilience/` in Infrastructure. `PeriodCalculationService.cs` (5,514 lines) was read in its evaluation, mapping, planning-shim and failure paths, not line by line. `FlexLedgerOpening`, `PostgresSegmentManifestStore`, `HoursDigest` and the replay path were not re-read. Nothing was built or run; every P1/P2 below was checked against the cited lines.

Paths are relative to `C:\Users\b200895\source\repos\StatsTid\`. "Payroll/" means `src/Integrations/StatsTid.Integrations.Payroll/`.

### PAYROLL-1: Store and hand off a correction's delta lines; today they exist only in the HTTP response
- **Priority:** P1
- **Kind:** defect
- **Severity:** HIGH
- **Invariant or trade-off touched:** Domain correctness (payroll boundary), Auditability
- **Why it matters, in plain words:** A correction of an already-paid month works out what payroll must add or take back. That delta is returned to the caller and written nowhere: not on the event, not in a table, not sent to payroll. The record's baseline moves forward in the same transaction, so the delta cannot be produced a second time.
- **Concrete case:** A GlobalAdmin posts `/api/payroll/recalculate` for June. The transaction commits (baseline advanced, token marked), then the response is lost. A retry with the same token answers 200 "Correction already processed" with no lines. A retry with a new token diffs against the advanced baseline and yields zero lines. Only `original_lines` versus `current_effective_lines` remains, which gives the cumulative change, not the per-correction one. On the happy path the admin must hand-carry the JSON to `/api/payroll/export-corrections`, which formats whatever lines the caller sends.
- **Where:**
  - `Payroll/Services/RetroactiveCorrectionService.cs:459-461` (lines built), `:491-536` (event carries only a count and a total), `:567-568` (baseline advanced), `:599-600` (marker written as `'delivered'` with payload `'{}'`), `:631-637` (lines returned only).
  - `Payroll/Program.cs:673-680` (same-token answer), `:830-847` (formatter takes caller lines).
- **The change:**
  - Persist the correction lines in the correction transaction, either on `RetroactiveCorrectionRequested` or in a `payroll_correction_records` row keyed by the event id, with the baseline before and after.
  - Make the same-token replay return the stored lines.
  - Make `/export-corrections` take a correction id and format the stored lines, never caller-supplied ones.
  - Stop writing a `'delivered'` row for something never delivered.
- **Size:** M
- **Register status:** NEW (ADR-034 D5 and ADR-013 describe corrections but nothing registers the unpersisted delta).

### PAYROLL-2: Refuse the month when a pay line has no wage-type mapping, instead of dropping the line
- **Priority:** P1
- **Kind:** defect
- **Severity:** HIGH (the rubric's fail-open clause could argue Critical; the Orchestrator should rule)
- **Invariant or trade-off touched:** Domain correctness (payroll boundary)
- **Why it matters, in plain words:** When a calculated line has no mapping to a payroll code, the code logs a warning and skips the line. The month still exports as a success and locks, so payroll never hears about those hours. The same file refuses a month when one rule call fails, for exactly this reason; a missing mapping is the same class and is let through.
- **Concrete case:**
  - Seed gap: `PARENTAL_LEAVE` is mapped only for AC, HK and PROSA (`docker/postgres/init.sql:238-240, 313-315`). `AC_RESEARCH` and `AC_TEACHING` have no row (`:1415-1428`). `AbsenceRule` emits the absence type as the line's time type (`AbsenceRule.cs:296`), so that line is dropped. I did not verify that Skema offers this absence type to those agreements.
  - Independent of the seed: an admin end-dates the HK/OK26 `VACATION` mapping from 1 November. Every HK November export then drops its vacation lines, succeeds and locks.
- **Where:** `Payroll/Services/PeriodCalculationService.cs:5004-5011` (warn and `continue`); contrast `:1894-1941` (failed rule call refuses) and `Payroll/Services/SettlementExportEmitter.cs:327-336` (settlement path fails closed).
- **The change:**
  - Collect unmapped (time type, OK version, agreement, date) tuples during mapping.
  - If any exist, return a refused result before the manifest is written, with a fixed 422 `payroll-wage-type-unmapped` on both calculating routes.
  - If some engine lines are informational by design, mark them explicitly rather than by absence of a row.
  - Add a seed test that every absence type and agreement pair the system offers has a mapping in both OK versions.
- **Size:** S to M
- **Register status:** NEW

### PAYROLL-3: Write the delivery envelope in the export transaction and add a dispatcher that retries it
- **Priority:** P2
- **Kind:** defect (the gap) and design improvement (the dispatcher)
- **Severity:** HIGH
- **Invariant or trade-off touched:** Integration isolation and delivery; Domain correctness (payroll boundary)
- **Why it matters, in plain words:** The month is locked in one transaction, and only afterwards is the "send this to payroll" envelope written on a second connection, followed by one HTTP attempt. If anything fails in between, the month is locked, payroll got nothing, and no row says so. A repeat export is then treated as already delivered.
- **Concrete case:** The caller disconnects right after the commit. The request's cancellation token is passed to `WriteToOutboxAsync`, which throws, so no envelope exists. Or the POST fails and the `failed` update itself is cancelled, leaving the envelope `pending` forever; nothing polls `destination='payroll'`. A retry of a zero-line month answers Success. A retry of a month with lines answers 409 "different content" (QUAL-258). Either way nothing is re-sent. The comment at `:476` says a same-hash no-op "was delivered already", which the code does not establish.
- **Where:** `Payroll/Services/PayrollExportService.cs:463` (commit), `:476-482`, `:486-507`, `:882-917`; `Payroll/Program.cs:569-584` (the 422 says "payroll export failed" although the record is committed).
- **The change:**
  - Insert the envelope inside the atomic transaction, same connection.
  - Deliver from a background dispatcher that claims rows inside a transaction, retries with backoff, uses the circuit breaker, and sends the export id as idempotency key.
  - Answer a delivery failure as 202 "recorded, delivery pending", not 422.
  - Correct the comment at `:476`.
- **Size:** M
- **Register status:** KNOWN-BUT-CHANGED. The HRP register's O-row "Failed ordinary payroll delivery" covers only the `failed` envelope and cites stale lines (`:232-243`). The no-envelope and stuck-`pending` cases are not recorded. ROADMAP's tender epic E8 plans delivery receipts but waits on the SLP specifications; the in-transaction envelope does not need to wait.

### PAYROLL-4: Move `PayrollExportGenerated` off the Backend-owned `employee-{id}` stream
- **Priority:** P2
- **Kind:** defect (an ADR rule the code breaks)
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Architectural integrity; Integration isolation and delivery (per-stream ordering)
- **Why it matters, in plain words:** The outbox design promises ordered events per stream on the condition that each stream has one writing service. ADR-018 D6 gives `employee-{employeeId}` to the Backend and says a cross-service writer needs a global publisher first. Payroll writes to that stream anyway.
- **Concrete case:** The Backend commits a settlement event on `employee-E` while its publisher is in its 1-second quiet sleep. Payroll commits the export event 200 ms later and its publisher fires first. The canonical stream then holds the export before the earlier-committed Backend event. The quarantine rule is also per service (`OutboxPublisher.cs:217-224`), so a stuck Payroll row does not hold back Backend rows on the same stream. No version collision occurs, because the stream row lock still serialises the two publishers. I found no consumer that produces a wrong figure from this order (unproven as a wrong outcome; proven as a broken rule).
- **Where:** `Payroll/Services/PayrollExportService.cs:415-416`; ADR-018 D6 table and its closing paragraph (`docs/knowledge-base/decisions/ADR-018*.md:263-274`); the publisher's "unreachable under D6" comment at `src/Infrastructure/StatsTid.Infrastructure/Outbox/OutboxPublisher.cs:299-303`.
- **The change:** Enqueue on `payroll-export-{employeeId}`, which the D6 table already assigns to Payroll (reseed, no migration). Add an architecture test that fails when a stream-id prefix is enqueued from two service assemblies. Alternatively, amend D6 by owner ruling and state what ordering is no longer promised.
- **Size:** S
- **Register status:** NEW

### PAYROLL-5: Take the audit row's organisations from the employee's record and the token, not the request body
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability; Security and access control
- **Why it matters, in plain words:** The audit row for an export or a correction is filed under the organisation the caller typed in the body. An org-scoped audit search can therefore miss it or show it to the wrong organisation.
- **Concrete case:** A LocalAdmin of MIN01 exports their own employee with `profile.orgId = "STY05"`. The scope check passes, because it uses the employee id. The audit row gets `target_org_id = STY05` and `actor_primary_org_id = STY05`. MIN01's audit view misses its own admin's export.
- **Where:** `Payroll/Program.cs:508`; `Payroll/Services/PayrollExportService.cs:418-423` (both org fields set from `ResolvedTargetOrgId`); `Payroll/Services/RetroactiveCorrectionService.cs:342-344, 540-545`.
- **The change:** Use the dated organisation the calculation already froze (`FrozenPiece.OrgId` of the first employed piece) as the target. Use the JWT `org_id` claim as the actor's organisation. Stop reading `Profile.OrgId` on both routes.
- **Size:** S
- **Register status:** KNOWN SEC-048, under-rated and incomplete in two ways. The row calls the routes "GlobalAdmin / scope-guarded", but `/calculate-and-export` is `LocalAdminOrAbove`. The row also does not record that the actor's own organisation column is filled from the same body value. Its line citations are stale.

### PAYROLL-6: Remove `OkTransitionDate` and `PreviousOkVersion` from `/recalculate`
- **Priority:** P2
- **Kind:** defect and simplification
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability; Domain correctness (OK-version)
- **Why it matters, in plain words:** A comment says the correction event records what actually ran, never what the request said. But the event's OK versions are resolved from a transition date the caller supplies, and nothing checks that the date lies in the corrected month. The calculation itself ignores both fields.
- **Concrete case:** Correct June 2026 (calculated under OK26) with `okTransitionDate = 2025-01-01` and `previousOkVersion = "OK24"`. The event and its audit row say `OkVersion = OK24`. A whole calendar month can never straddle a transition (they fall on 1 April), so the split inputs can never be right.
- **Where:** `Payroll/Services/RetroactiveCorrectionService.cs:197-208, 236-253, 497, 504`; `:730-738` (`ProduceCorrectionLines` accepts both parameters and never reads them); `Payroll/Services/OkVersionCanonicalization.cs:54-64`; `Payroll/Program.cs:1212-1223`; the comment at `RetroactiveCorrectionService.cs:483-487`.
- **The change:** Drop both request fields and the two dead parameters. Stamp the event's OK version from the frozen pieces or the period start. Refuse the fields with a 400 if sent, as the other retired body fields are.
- **Size:** S
- **Register status:** NEW

### PAYROLL-7: Pin the outbox publisher's recovery arms and the payroll delivery failure path with tests
- **Priority:** P2
- **Kind:** test gap
- **Severity:** HIGH (sole guard of an invariant-adjacent behaviour)
- **Invariant or trade-off touched:** Integration isolation and delivery
- **Why it matters, in plain words:** The claim that an event is published once even after a crash rests on one code branch no test reaches. The same holds for what happens when payroll's receiver says no.
- **Concrete case:**
  - No test seeds an `events` row under an unpublished outbox row's `event_id` and asserts mark-published with no duplicate.
  - No test reaches the correlation-mismatch arm.
  - No test makes a real publish fail and asserts the attempt count and the halted stream; the two quarantine tests seed `attempts = 10` directly.
  - Every payroll test answers the delivery POST with 200, so a regression that reported a failed delivery as success would pass.
- **Where:** `OutboxPublisher.cs:290-317, 325-340, 445-484`; `tests/StatsTid.Tests.Regression/Outbox/OutboxPublisherTests.cs:185-200, 250`; `tests/StatsTid.Tests.Regression/Payroll/PayrollExportRecordTests.cs:542-546`; `tests/StatsTid.Tests.Regression/Payroll/PayrollHostFactory.cs:79-82`.
- **The change:** Add four publisher tests (recovery, mismatch, real failure then retry, bookkeeping). Add two export tests (non-200 and thrown exception: record committed, envelope `failed`, response as specified).
- **Size:** M
- **Register status:** NEW

### PAYROLL-8: Decide the External host's queue: delete it or make it the payroll dispatcher
- **Priority:** P3
- **Kind:** simplification and risk
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Architectural integrity; Integration isolation and delivery
- **Why it matters, in plain words:** The only code with retries, dead-lettering and a circuit breaker polls a queue nothing writes to. The path that does deliver (payroll) has none of it. Its "lock" would also not work if the queue were ever used.
- **Concrete case:** No code inserts `outbox_messages` with `destination='external'`. `FOR UPDATE SKIP LOCKED` runs without a transaction, so the row locks end with the statement; two instances would both deliver the same message. Failed rows are retried every 5 seconds with no backoff, and a half-open breaker lets a whole batch of 10 through.
- **Where:** `src/Integrations/StatsTid.Integrations.External/Services/EventConsumerService.cs:38-43, 90-102`; `DeliveryTracker.cs`; `src/Infrastructure/StatsTid.Infrastructure/Resilience/CircuitBreaker.cs`.
- **The change:** Fold this into PAYROLL-3: one dispatcher, claims in a transaction, backoff from `last_attempt_at`, single-probe half-open. Delete the unused consumer otherwise. Give the idempotency marker its own table instead of a fake `'delivered'` message row.
- **Size:** M
- **Register status:** NEW for the dead queue and the lock. QUAL-032 (unused `ExponentialBackoff`) is KNOWN and still accurate.

### PAYROLL-9: Bind the correction idempotency token to the request it guards
- **Priority:** P3
- **Kind:** risk
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness (payroll boundary)
- **Why it matters, in plain words:** A token is checked only for existence. Reusing it for a different employee or month is answered "already processed" and nothing is corrected.
- **Concrete case:** Token T corrects employee A's June. A scripted client reuses T for employee B's June and gets 200 `success: true`, with no calculation. Separately, two concurrent same-token calls end with the second as a 500 from the unique violation, not the "already processed" answer.
- **Where:** `Payroll/Program.cs:670-680`; `src/Infrastructure/StatsTid.Infrastructure/Resilience/IdempotencyGuard.cs:22-28`; `RetroactiveCorrectionService.cs:597-603`.
- **The change:** Store employee, month and a request hash with the token. Answer 409 on a mismatch. Map the in-transaction 23505 to the replay answer.
- **Size:** S
- **Register status:** NEW

### PAYROLL-10: Use the request's minted correlation id on both payroll routes
- **Priority:** P3
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability
- **Why it matters, in plain words:** When a caller sends no correlation header, the middleware mints an id for the logs, but the two payroll routes re-parse the header and pass null. The manifest, export and correction events and the audit rows then carry no id linking them to the request's log lines.
- **Concrete case:** Any `/calculate-and-export` call without `X-Correlation-Id`.
- **Where:** `Payroll/Program.cs:367-370, 664-667`; the External host does it correctly at `External/Program.cs:104` (`actor.CorrelationId`).
- **The change:** Read `actor.CorrelationId` in both handlers.
- **Size:** S
- **Register status:** NEW (a sibling of QUAL-065, which concerns the Backend to Rule Engine hop).

### PAYROLL-11: Give the rule-classification fetch a timeout, and stop caching it for the life of the process
- **Priority:** P3
- **Kind:** risk
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness; Usability (availability)
- **Why it matters, in plain words:** Payroll fetches the rule list once and keeps it until restart. It fetches it with a blocking call inside a lock, with the default 100-second timeout.
- **Concrete case:** The Rule Engine hangs. Every export request queues on the lock and each waits up to 100 seconds in turn, holding a thread. Separately, a Rule Engine deploy that changes a rule's merge strategy is not seen by a running payroll host (unproven as a wrong figure; proof would be a deploy changing a strategy without a payroll restart).
- **Where:** `Payroll/Services/HttpRuleClassificationProvider.cs` (`GetClassifications` and `TryFetchClassifications`: lock, `_httpClient.Send`, cache never cleared); `Payroll/Program.cs:194-198` (no timeout set).
- **The change:** Set a short client timeout. Refresh on a TTL or compare a rule-set version returned by the timeline call. Fail fast while a fetch is in flight.
- **Size:** S
- **Register status:** NEW (QUAL-185 fixed the "empty means unavailable" half only).

### PAYROLL-12: Retire the Orchestrator service, or name its caller
- **Priority:** P3
- **Kind:** simplification
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Architectural integrity; shipping cadence
- **Why it matters, in plain words:** A whole service, a table and about 900 lines exist for one allowed task that no product code calls. It stores request and response bodies (hours, profile) per call with no retention, and evaluates with the compiled rules, not the published ones.
- **Concrete case:** The only reference outside the service is the health dashboard ping (`frontend/src/pages/HealthDashboard.tsx:14`). The `external-integration` route, agent name and validator arm are unreachable, because `AllowedExecuteTaskTypes` holds only `rule-evaluation` (`OrchestratorScopeHelpers.cs:48-51`; `TaskDispatcher.cs:19, 45`; `OutputValidator.cs:29, 46-50`). A task whose final update fails stays `assigned`.
- **Where:** `src/Orchestrator/**`.
- **The change:** Put a retirement decision to the owner (service, table, compose entry, ADR-006 count). If it stays, delete the dead arms and add retention.
- **Size:** M
- **Register status:** KNOWN QUAL-262 for the compiled-config half. The row does not say the service has no caller or that half its dispatcher is unreachable.

### PAYROLL-13: Correct what ARCHITECTURE.md says about SLS output and the External context
- **Priority:** P3
- **Kind:** doc drift
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Architectural integrity (documents as truth)
- **Why it matters, in plain words:** The architecture document describes an SLS file and a resilient delivery pipeline. The code posts its own JSON once, and the resilient pipeline has no producer.
- **Concrete case:**
  - "SlsExportFormatter -- Pipe-delimited SLS file output" (`docs/ARCHITECTURE.md:127`): `SlsExportFormatter.Format` has no production caller; only `FormatCorrections` is used, by a route that formats caller-supplied lines.
  - "Async, event-driven, idempotent … Circuit breaker and exponential backoff … Delivery tracking via outbox pattern" (`:135-139`) and hard rule 6 (`:172`): see PAYROLL-8.
  - The topology diagram draws orchestrator to external (`:34-40`), which is no longer an allowed task.
- **Where:** As cited; `Payroll/Services/SlsExportFormatter.cs:28`.
- **The change:** Rewrite the three passages to the as-built state. Delete `Format`, or mark it as the future SLP formatter. Record a consult item for the domain slice: `SICK_DAY` and `PARENTAL_LEAVE` both map to `SLS_0540` (`init.sql:238, 1322`).
- **Size:** S
- **Register status:** NEW (ROADMAP E9 already says the export "posts StatsTid's own JSON to a mock"; the architecture document was not updated to match).

### PAYROLL-14: Do not spend the settlement emitter's retry budget on a configuration gap
- **Priority:** P3
- **Kind:** risk
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness (payroll boundary); Usability
- **Why it matters, in plain words:** A settlement payout whose wage-type mapping is missing is retried every 30 seconds and becomes permanently dead-lettered after ten tries. An administrator has about five minutes to add the mapping, and nothing revives the event afterwards.
- **Concrete case:** A `VacationAutoPaidOut` event arrives for an agreement with no §24 mapping at the boundary date. Ten polls later the event is terminal. Adding the mapping at minute six stages no line.
- **Where:** `Payroll/Services/SettlementExportEmitter.cs:107, 116, 327-336, 955-962`; `Payroll/Services/SettlementInboxLineRepository.cs:617-626`.
- **The change:** Give deterministic failures a parked status that does not count attempts and is re-tried when a mapping changes or on an operator action. Keep the budget for transient faults.
- **Size:** S to M
- **Register status:** KNOWN, the HRP register's O-row "Settlement export inbox dead-letter". The row does not state the five-minute budget or that a later fix cannot revive the event.

slice-summary: 14 suggestions (P1 2, P2 5, P3 7); the one thing to do first: Refuse the month when a pay line has no wage-type mapping, instead of dropping the line (PAYROLL-2; small, and it closes a silent loss at the payroll boundary), then PAYROLL-1.
