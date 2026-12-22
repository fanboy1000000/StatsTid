lens-model: claude-opus-5-6

This review comes from reading the code only. I ran no build, test, database or service. I did not open some small repositories, the resilience folder, most individual audit mappers and most of the slice's tests.

### INFRA-1: Write the audit-log row together with the change for reporting-line events
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability (ADR-026 D2, ADR-018 D3 and D13: event and audit row in one transaction)
- **Why it matters, in plain words:** When HR changes who approves someone's time, the audit log screen shows nothing. The entry appears only after the Backend is restarted, because a start-up job fills in missing rows. That late entry also lacks the actor's own organisation. A separate table, `reporting_line_audit`, does get a row at once, but I found no code under `src` or `frontend/src` that reads it. If we skip it, "who changed this person's approver, and when?" has no answer on the audit screen until someone restarts the service.
- **Concrete case:**
  1. An administrator moves employee E from manager A to manager B. The route enqueues `ReportingLineAssigned` and `ReportingLineSuperseded` with plain `EnqueueAsync`.
  2. Both types have a registered audit mapper, but nothing inserts into `audit_projection`.
  3. `GET /api/admin/audit?eventTypes=ReportingLineAssigned` does not show the change.
  4. After the next restart, `AuditProjectionBackfillService` adds the rows with `ActorPrimaryOrgId: null`. The filter that matches on the actor's organisation still misses them.
  - Bulk import behaves the same way. So does `ManagerVikarEnded` when a transfer closes a stand-in. Every other route that ends a stand-in writes the row correctly.
- **Where:**
  - `src/Backend/StatsTid.Backend.Api/Endpoints/ReportingLineEndpoints.cs:244, 263, 467, 766, 785, 930, 1271, 1624, 1638, 1665, 1693`
  - `src/Backend/StatsTid.Backend.Api/Endpoints/AdminEndpoints.cs:1508, 2784, 2808`
  - Mappers registered at `src/Backend/StatsTid.Backend.Api/Program.cs:355-361`
  - Late fill at `src/Infrastructure/StatsTid.Infrastructure/AuditProjectionBackfillService.cs:237-256`
  - The code already names the trap at `ReportingLineEndpoints.cs:1799-1802`
- **The change:**
  1. Add one infrastructure helper that enqueues an event, maps it and inserts the audit row on the caller's connection and transaction. Use it at the 14 sites above.
  2. Make plain `EnqueueAsync` refuse any event type that has a registered audit mapper, so a new site cannot repeat this. The start-up seeders also use plain `EnqueueAsync` and need a decision first.
  3. Add a test per route that reads `audit_projection` straight after the call.
  4. Add the three reporting-line events to `docs/operations/audit-projection-catalog.md`; they are missing. Also record there whether `ReportingLineManagerDeactivated` and `FallbackTraversalWarning` need audit rows. They have neither a mapper nor a catalog entry.
- **Size:** M
- **Register status:** NEW

### INFRA-2: Stop the start-up rebuild from putting an old holiday-day value back
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness (ADR-032 D2: the stored days per absence are the record of use) and Architectural integrity (rebuilding must equal live state)
- **Why it matters, in plain words:** When someone's working time changes, booked holiday is re-valued, for example from half a day to a full day. Every Backend start replays all past re-valuations from the permanent event log. If the newest one has not been copied to that log yet, the older value overwrites the newer. The booking then says half a day while the balance has counted a full day. If we skip it, a badly timed restart can feed a wrong number into a leaver's settlement.
- **Concrete case:**
  1. Re-valuation R1 sets a booking to 0.5 and is published.
  2. R2 sets it to 1.0. The row, `used` and the outbox commit together.
  3. The Backend stops before the publisher copies R2 to `events`, or the employee's event stream is quarantined.
  4. At start, the rebuild runs before `app.Run()`, so before the publisher. It replays R1 with no order check, and the row goes back to 0.5 while `used` keeps R2's change.
  5. The row is corrected only at a later start after R2 is published. Until then the settlement code sums the wrong rows.
- **Where:**
  - `src/Infrastructure/StatsTid.Infrastructure/ProjectionBackfillService.cs:176-188` (reads `events` only), `:237-241` (unguarded update), `:602-607` (applied on every start)
  - Live write at `src/Infrastructure/StatsTid.Infrastructure/EntitlementBalanceRepository.cs:273-294`
  - Start order at `src/Backend/StatsTid.Backend.Api/Program.cs:620-667`
  - Reader at `src/Infrastructure/StatsTid.Infrastructure/VacationSettlementService.cs:1922-1926`
- **The change:**
  1. Smallest fix: apply a replayed re-valuation only to absence rows inserted in the same run. Rows that already existed hold the live value.
  2. Fuller fix: QUAL-274's option (a), where the rebuild also reads the Backend's own unpublished outbox rows in order. That closes both gaps.
  3. Add a test with R1 published, R2 unpublished and a populated table, asserting that R2's value survives. `Adr032BackfillFeriedageTests` covers only the published, from-empty case.
  4. Correct the comments at `:78-80`, `:98-101` and `:229-230`, which say a re-run changes nothing.
- **Size:** S for the small fix, M for option (a)
- **Register status:** KNOWN-BUT-CHANGED QUAL-274. The row says "Populated tables are safe: the start-up rebuild only adds missing rows". That is wrong for re-valuations, so the row is under-rated.

### INFRA-3: Make the audit log's date filter include the whole last day, in Danish time
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability; also usability
- **Why it matters, in plain words:** An auditor who picks "to 15 January" gets nothing from 15 January itself. Picking the same day in both boxes gives an almost certainly empty list, which reads as "nothing happened". A date the server cannot read is silently dropped, so the auditor sees an unfiltered list and believes it is filtered. If we skip it, the screen gives confident wrong answers about who did what.
- **Concrete case:**
  - The screen uses `<input type="date">`, so it sends `from=2026-01-15&to=2026-01-15`. Both become midnight, and the SQL asks for `occurred_at >= midnight AND occurred_at <= midnight`.
  - `from=garbage` becomes "no filter" instead of a 400.
  - (unproven) A value with an offset, such as `from=2026-01-01T00:00:00+01:00`, should fail with a 500, because Npgsql refuses a non-UTC `DateTimeOffset` for `timestamptz`. A bare date on a host set to Danish time should do the same. One request against a real database would prove it.
- **Where:**
  - `src/Backend/StatsTid.Backend.Api/Endpoints/AuditEndpoints.cs:43-44`
  - `src/Infrastructure/StatsTid.Infrastructure/AuditProjectionRepository.cs:269-278`
  - `frontend/src/pages/admin/AuditLogView.tsx:70-71, 160-174`
- **The change:**
  1. Accept `from` and `to` as `DateOnly`, and answer 400 when one cannot be read.
  2. Convert both to UTC instants at the Copenhagen day boundary.
  3. Query the half-open range `occurred_at >= start(from) AND occurred_at < start(to + 1 day)`.
  4. Test one event at 23:30 Danish time on the last day, and one just after midnight.
- **Size:** S
- **Register status:** NEW. F4 covers this query's cost, not its answers.

### INFRA-4: Delete the repository methods that ignore or erase the dated history
- **Priority:** P3
- **Kind:** simplification
- **Severity:** LOW
- **Invariant or trade-off touched:** Domain correctness (dated configuration) and the payroll boundary
- **Why it matters, in plain words:** Wage types and holiday quotas keep a history so that old months can be recalculated correctly. A few unused methods still behave as if there were only one version, and one of them deletes the whole history. Nothing calls them today. If we skip it, they remain the shorter, more obvious call for the next developer to pick.
- **Concrete case:** No live case, since none has a production caller.
  - `WageTypeMappingRepository.DeleteAsync` runs `DELETE` with no `effective_to` condition. One call would remove every past mapping for that key.
  - `EntitlementConfigRepository.GetByTypeAsync` has no date condition and returns the first row found, so it can return an old quota after a change.
- **Where:**
  - `src/Infrastructure/StatsTid.Infrastructure/WageTypeMappingRepository.cs:319-348`
  - `src/Infrastructure/StatsTid.Infrastructure/EntitlementConfigRepository.cs:63-76`
  - `src/Infrastructure/StatsTid.Infrastructure/EntitlementConfigRepository.cs:24-35`: returns every version, and both callers filter it by hand (`src/Backend/StatsTid.Backend.Api/Endpoints/BalanceEndpoints.cs:257, 562`)
  - `src/Infrastructure/StatsTid.Infrastructure/EntitlementBalanceRepository.cs:495-514`: the overload without a transaction, marked "no production caller"
- **The change:** Delete the first, second and fourth. Point the two balance callers at the existing `GetOpenByAgreementAsync`, then delete `GetByAgreementAsync`.
- **Size:** S
- **Register status:** NEW for these methods. QUAL-177 and QUAL-244 are the same class elsewhere.

### INFRA-5: Let the database refuse overlapping dated rows for one person
- **Priority:** P3
- **Kind:** design improvement
- **Severity:** LOW (unproven)
- **Invariant or trade-off touched:** Architectural integrity; Domain correctness
- **Why it matters, in plain words:** A person's profile, agreement and organisation are stored as periods that must not overlap. Only the application code ensures that; the database would accept two profiles for the same day. The code already works around this with "take the newest" clauses, and QUAL-263 records two readers that would pick differently. If we skip it, a future writer's mistake shows up as wrong pay instead of a refused save.
- **Concrete case:** (unproven) I found no writer that produces an overlap. Evidence would be a write sequence that leaves two rows covering one day, or a query over seeded and test databases that finds one.
- **Where:**
  - `docker/postgres/init.sql:494` (`employee_profiles`), `:617` (`user_agreement_codes`), `:673` (`user_organisations`)
  - The gap is stated at `src/Infrastructure/StatsTid.Infrastructure/ApprovalPeriodRepository.cs:1140-1147`
- **The change:** Add `EXCLUDE USING gist (<person> WITH =, daterange(effective_from, effective_to) WITH &&)` to the three tables, using the `btree_gist` extension. Zero-length rows from cancelled changes stay legal, because an empty range overlaps nothing. Check that each writer closes the old row before inserting the new one. ADR-017 already names this as the way forward once changes can be dated ahead.
- **Size:** M
- **Register status:** NEW. It would remove the condition behind QUAL-263.

### INFRA-6: Correct the comments that describe the wrong transaction and audit behaviour
- **Priority:** P3
- **Kind:** doc drift
- **Severity:** LOW
- **Invariant or trade-off touched:** Auditability and Architectural integrity (PAT-032: comments say what is true now)
- **Why it matters, in plain words:** These comments sit on the code that protects concurrent writes and the audit trail, which is where a developer relies on them most. If we skip it, someone may reason from a guarantee that is not there.
- **Concrete case:**
  - `ReportingLineRepository`'s header says writes run at `RepeatableRead`. The code opens `ReadCommitted`.
  - `AuditProjectionBackfillService`'s header and `Program.cs` say no audit mappers exist yet. `Program.cs` registers dozens.
  - `AuditProjectionRepository`'s summary says the query method is deferred. It is in the same file.
- **Where:**
  - `src/Infrastructure/StatsTid.Infrastructure/ReportingLineRepository.cs:15-17` against `:252` and `:383`
  - `src/Infrastructure/StatsTid.Infrastructure/AuditProjectionBackfillService.cs:34-39`
  - `src/Backend/StatsTid.Backend.Api/Program.cs:631-638`
  - `src/Infrastructure/StatsTid.Infrastructure/AuditProjectionRepository.cs:31-33`
- **The change:** Rewrite each to the present behaviour. For the reporting-line header, say why `ReadCommitted` is right: reads after a lock wait must see what was committed during the wait.
- **Size:** S
- **Register status:** NEW

### INFRA-7: Check the holiday cap against the live row, not an earlier snapshot
- **Priority:** P3
- **Kind:** simplification
- **Severity:** LOW (unproven)
- **Invariant or trade-off touched:** Domain correctness
- **Why it matters, in plain words:** The statement that stops someone booking more days than they have is described as safe against two saves at once. It is not safe by itself, because it checks a copy of the balance taken when the statement began. The one production caller says it runs under the employee's lock, so nothing goes wrong today. If we skip it, a future caller that trusts the comment could let a balance exceed its cap.
- **Concrete case:** (unproven) Two unlocked transactions each add 1 day with 1 day left. The second waits for the row, then adds its day to the updated `used`, but its check still reads the old value and passes. A two-connection test without the employee lock would prove it.
- **Where:** `src/Infrastructure/StatsTid.Infrastructure/EntitlementBalanceRepository.cs:616-631`; caller at `src/Backend/StatsTid.Backend.Api/Endpoints/SkemaEndpoints.cs:3616`
- **The change:** Drop the `WITH current` part and write `AND used + @deltaDays <= @guardCap + carryover_in` directly in the `UPDATE`. `OvertimeBalanceRepository.cs:86-90` already does it this way.
- **Size:** S
- **Register status:** NEW

slice-summary: 7 suggestions (P1 0, P2 3, P3 4); the one thing to do first: Write the audit-log row together with the change for reporting-line events
