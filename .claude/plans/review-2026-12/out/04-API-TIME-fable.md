### API-TIME-1: Store only the work-time intervals the save validated, and refuse the rest
- **Priority:** P1
- **Kind:** defect
- **Severity:** HIGH
- **Invariant or trade-off touched:** Domain correctness; Auditability (the immutable `WorkTimeRegistered` event carries unvalidated data).
- **Why it matters, in plain words:** The Skema save checks a day's clock periods on a filtered copy, then stores the unfiltered original. A period the server cannot read ("ab:cd", "25:00", or an end before the start) is silently skipped by the checks but written to the event and the table. One of the other parsers throws on such a value, so one employee's malformed request can break their own send and their manager's whole team overview. ADR-043 stage 2 will make payroll read these intervals, so this should be closed before that is built.
- **Concrete case:** An employee posts `workTime: [{date: D, intervals: [{start:"08:00",end:"16:00"},{start:"ab",end:"cd"}]}]`.
  - `parsedIntervals` keeps one interval, so the empty-day, overlap and 24-hour checks pass (`SkemaEndpoints.cs:1208-1262`).
  - The write builds the event from `day.Intervals`, both intervals (`:3383-3387`).
  - `POST /api/approval/send` then calls `SumIntervalHours` → `ParseToSeconds("ab")` → `long.Parse` throws → 500 (`ApprovalEndpoints.cs:172-194`, `:2718`).
  - Teamoversigt runs the same sum over every employee in one loop (`:1257`), so the manager's page answers 500 for the whole team; the allocation breakdown does too (`:1675`).
  - Variant: `"25:00"–"26:00"` is dropped by Skema, Balance and Compliance but counted as one hour by the approval copy, so the send gate and the save disagree on worked hours.
- **Where:** `C:\Users\b200895\source\repos\StatsTid\src\Backend\StatsTid.Backend.Api\Endpoints\SkemaEndpoints.cs:1208-1217, 3383-3387`; `...\Endpoints\ApprovalEndpoints.cs:172-194, 1257, 1675, 2718`; `...\Services\QuotaUseDeriver.cs:299-329`; `...\Endpoints\BalanceEndpoints.cs:1513-1540`.
- **The change:**
  1. In the save, refuse (400, naming the date) any interval that does not parse or has `end <= start`, instead of filtering it out.
  2. Build the event from the parsed intervals, in one canonical "HH:mm[:ss]" form.
  3. Replace the three private parser copies with `QuotaUseDeriver.TryParseTimeToSeconds` / `WorkTimeDayHours`, so no reader can throw on stored data.
  4. Pin with one test: a malformed interval is refused and nothing is stored; a second test: team overview survives a legacy malformed row.
- **Size:** S
- **Register status:** KNOWN-BUT-CHANGED QUAL-276 and QUAL-288. QUAL-276 marks "whether a malformed interval can be stored" as `(unproven)`; it is now shown that it can, through the main save route. Both rows are rated M as maintainability; with a reachable 500 on send and on the manager's screen this is a defect, High.

### API-TIME-2: Make approve and reject name the send the manager actually looked at
- **Priority:** P2
- **Kind:** risk (design gap)
- **Severity:** HIGH
- **Invariant or trade-off touched:** Security & access control (four-eyes); Auditability.
- **Why it matters, in plain words:** A month carries two signatures so a second person vouches for the hours. The approve call sends only the period id, and the server checks only the status and that the approver is not the sender. If the employee takes the month back, changes it and sends it again while the manager's screen is open, the manager's click approves hours they never saw. The audit trail then records a valid approval of content nobody reviewed.
- **Concrete case:**
  1. 10:00, the manager opens Teamoversigt; the month is EMPLOYEE_APPROVED with 148 hours.
  2. 10:01, the employee reopens (`EMPLOYEE_APPROVED → DRAFT`), adds 20 hours, and re-sends. The row keeps its `periodId` (`ApprovalEndpoints.cs`, `ExecuteSendAsync`: `periodId = existing.PeriodId`).
  3. 10:02, the manager clicks approve on the stale screen. `TryUpdateStatusConditionalAsync` finds the status in the allowed set and writes APPROVED (`:338-677`).
  Reject behaves the same way.
- **Where:** `...\Endpoints\ApprovalEndpoints.cs:338-677` (approve), `:682-926` (reject), `:1877-2177` (reopen), `ExecuteSendAsync` (~`:2380-2900`); `C:\Users\b200895\source\repos\StatsTid\src\Infrastructure\StatsTid.Infrastructure\ApprovalPeriodRepository.cs` (`BuildUpdateStatusCommand`); `approval_periods` in `C:\Users\b200895\source\repos\StatsTid\docker\postgres\init.sql` has no version column.
- **The change:**
  - Give `approval_periods` a send counter or version that `StampSendAsync` and reopen increment.
  - Serve it as an ETag on the period reads.
  - Require `If-Match` on approve and reject: 428 when missing, 412 when stale. This is the convention the flex-cap revoke and settlement endpoints already use (`EtagHeaderHelper`).
  - Add the version to the conditional UPDATE's WHERE so the check is inside the transaction.
  - The frontend refetches on 412.
- **Size:** M
- **Register status:** NEW (no row in the QUAL or SEC registers, or the ROADMAP backlog, covers a stale approve after reopen and re-send; SEC-053 and SEC-009 cover who signs, not what they saw).

### API-TIME-3: Let a leader take back their own sent month
- **Priority:** P2
- **Kind:** defect (traced in code, not executed; one test would confirm)
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Usability; consistency of the approval rules.
- **Why it matters, in plain words:** An employee who sends a month by mistake can reopen it before the manager decides; so can an HR user. By my trace, a user whose role is LocalLeader cannot: the screen shows "Genåbn" and the server answers 403. A manager who sends their own month too early has to ask their own manager to reject it.
- **Concrete case:** A LocalLeader (scopes: LocalLeader only) sends their own March; the status is EMPLOYEE_APPROVED. They call `POST /api/approval/{id}/reopen`.
  - `isEmployee` is false, so the leader arm runs (`ApprovalEndpoints.cs:~1905`).
  - The self guard passes, because it only blocks APPROVED (`:~1978`).
  - The scope check runs with a LocalHR floor; every leader scope is below it and is skipped (`OrgScopeValidator.cs:~445`), so it denies.
  - The fallback `IsEffectiveApproverOrUnitLeaderAsync(actor, self)` returns false for self by design (`DesignatedApproverAuthorizer.cs:~349`).
  - Result: 403.
  The tests pin the Employee and HR cases only (`SelfApprovalGuardTests.cs:443-470`); no test covers a LocalLeader's own month. The handler's comment at `:1970-1977` speaks only of "HR/Admin".
- **Where:** `...\Endpoints\ApprovalEndpoints.cs:1877-2000`; `C:\Users\b200895\source\repos\StatsTid\src\Infrastructure\StatsTid.Infrastructure\Security\OrgScopeValidator.cs:365-466`; `C:\Users\b200895\source\repos\StatsTid\frontend\src\pages\SkemaPage.tsx:1874`; `C:\Users\b200895\source\repos\StatsTid\tests\StatsTid.Tests.Regression\Approval\SelfApprovalGuardTests.cs:437-470`.
- **The change:** Route "the actor is the subject and the status is EMPLOYEE_APPROVED" to the employee arm's rule (own-data check, departed-self floor, source state EMPLOYEE_APPROVED only), whatever the role label. Add the missing test for LocalLeader and LocalAdmin on their own month. Reopening one's own APPROVED month stays refused.
- **Size:** S
- **Register status:** NEW.

### API-TIME-4: Check a posted project code against the organisation's projects
- **Priority:** P2
- **Kind:** defect (missing validation)
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness (registration "on task / project", SYSTEM_TARGET § A).
- **Why it matters, in plain words:** The save accepts any text as a project code as long as it is not blank. Hours booked on a mistyped code, another organisation's code or a deactivated project are stored as ordinary hours. They count in the send gate, the manager's overview and payroll, but the grid only renders rows for the organisation's active projects, so the employee may have no row to see or clear them in.
- **Concrete case:** `POST /api/skema/emp1/save` with `entries: [{date: D, projectCode: "NOT-A-PROJECT", hours: 7.4}]` → 200. The only check is `IsNullOrWhiteSpace` (`SkemaEndpoints.cs:1058-1076`); the handler does not inject `ProjectRepository` at all (`:823-881`). The row is current in `time_entries_projection`, and `allocatedByDay` in the send command sums it. The month GET serves project rows from `GetByOrgAsync` / the selections only (`:391-404`).
- **Where:** `...\Endpoints\SkemaEndpoints.cs:823-881, 1058-1076, 3336-3356, 391-404`; `...\Endpoints\ProjectEndpoints.cs:147-170` (deactivate has no "hours exist" handling either).
- **The change:**
  - Before the transaction, resolve the subject's organisation's projects once.
  - Refuse (422, `skema_project_unknown`, naming the code) a posted cell whose code is not an active project of that organisation.
  - Leave clears unrestricted, as absence clears are, so a cell on a since-deactivated project can still be emptied.
  - Decide and pin what the month GET does with stored hours on a project that is no longer in the catalogue: serve the row read-only, so the hours are never invisible.
- **Size:** S–M
- **Register status:** NEW (SEC-051 covers the missing upper bound on hours; QUAL-283 and SEC-070 cover project administration; none covers the code itself).

### API-TIME-5: Stamp a time entry with the OK version of its date, and close two more live-version reads
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness (OK-version transitions, ADR-003); Auditability.
- **Why it matters, in plain words:** Each registration event records which collective-agreement period (OK24 or OK26) it falls under. Absences take this from the date. Hours take it from a column on the user that is set when the user is created and, as far as a search of `src/` shows, never updated. Every hours event written today for a user created under OK24 is permanently labelled OK24, and events cannot be corrected.
- **Concrete case:** Seed user `hr01` has `ok_version = 'OK24'` (`init.sql:1161`). On 2026-12-01 (OK26 since 1 April 2026) they save 7.4 hours and a sick day.
  - `TimeEntryRegistered.OkVersion = user.OkVersion` → "OK24" (`SkemaEndpoints.cs:3349`).
  - `AbsenceRegistered.OkVersion = OkVersionResolver.ResolveVersion(date)` → "OK26" (`:3431`).
  - The comment at `:3345-3348` calls this a deliberate asymmetry.
  The senior-day age gate reads its minimum age the same way, at save (`:1562`) and in the catalogue (`:4042`), while the full-day flag 80 lines earlier was fixed to use the date (`:1477`). With today's seeds both versions say 62, so no wrong answer yet; the two diverge the day an administrator changes one version's row.
- **Where:** `...\Endpoints\SkemaEndpoints.cs:3345-3349, 1561-1562, 4041-4042`; `C:\Users\b200895\source\repos\StatsTid\docker\postgres\init.sql:1156-1162`; `...\Endpoints\AdminEndpoints.cs:1037` (the only write of `users.ok_version`).
- **The change:** Use `OkVersionResolver.ResolveVersion(entry.Date)` for the hours event and `ResolveVersion(absence.Date)` / `(anchor)` for the two senior-day reads. Remove the "deliberate asymmetry" comment. Pin with a test that saves under a user labelled OK24 on an OK26 date.
- **Size:** S
- **Register status:** KNOWN QUAL-148 (the `user.OkVersion` family, "not yet classified per site"). The row does not name these three Skema sites, and does not record that the column is never updated, so today every live read answers the creation-time value. The hours stamp is a write to the event store, not a read, which makes it the most urgent member of the family.

### API-TIME-6: Split the Skema save handler before stage 2 adds to it
- **Priority:** P2
- **Kind:** design improvement
- **Severity:** MEDIUM (changeability on the one path that writes all registrations)
- **Invariant or trade-off touched:** Architectural integrity; Domain correctness (indirectly).
- **Why it matters, in plain words:** One function enforces every registration rule. It is now about 2,950 lines, with local functions that close over some thirty variables and two exception types used to leave the transaction. Items 1, 5 and 7 here are the same mistake in different places: a value checked in one part is not the value used in another. A shape with explicit stages would make that mistake hard to write. ADR-043 stage 2 (the employee's "ordered or necessary" marks) will add to this handler.
- **Concrete case:** The cost is visible in this review: the intervals validated at `:1208` are not the intervals written at `:3383`; the cap computed at `:2184` before the lock is the cap enforced at `:3494` inside it.
- **Where:** `...\Endpoints\SkemaEndpoints.cs:823-3769`.
- **The change:** Extract three types and leave the endpoint as an adapter, without changing behaviour:
  1. `SkemaSaveRequestParser`: shape, month bounds, vocabulary, intervals. It returns a validated value object, which is the only thing later stages may read.
  2. `SkemaSaveAdvisoryCheck`: the pre-lock checks and the rule-engine calls.
  3. `SkemaSaveTransaction`: lock, authoritative re-reads, guards, writes, balance pass.
  Use the existing endpoint tests as the safety net.
- **Size:** L
- **Register status:** KNOWN-BUT-CHANGED QUAL-126. The row says "a single 1,294-line lambda" at `:559-1852`; it is now 2,947 lines at `:823-3769`, having more than doubled since registration. Update the row's figures and consider raising it.

### API-TIME-7: Inside the lock, use what the lock found, not the snapshot taken before it
- **Priority:** P3
- **Kind:** risk, plus one comment that is wrong
- **Severity:** MEDIUM `(unproven)` for outcome
- **Invariant or trade-off touched:** Domain correctness (quota valuation); the house rule that the check inside the lock is the authoritative one (PAT-015).
- **Why it matters, in plain words:** The save reads the employee, the agreement code and the quota caps before it takes the employee lock, waits for the lock, and then enforces and stamps with those earlier values. Other writers (agreement-code change, transfer, entitlement config) can commit while it waits. The save re-reads the approval status and the employment window inside the lock, but not these.
- **Concrete case:** Request A (a save) passes the pre-check with agreement AC and cap 25. An agreement-code PUT to HK, dated at the month start, takes the lock, re-derives the stored rows and commits. A then gets the lock and:
  - stamps `AgreementCode = "AC"` on its new events (`:3344`, `:3430`);
  - enforces `data.GuardCap` from `entitlementData`, which is written only at `:2184` before the lock and read at `:3494`;
  - passes `user.PrimaryOrgId` from the pre-lock read to the in-lock valuation (`:2950`, `:3189`).
  Evidence that would prove a wrong stored figure: a two-connection test that parks the save on the advisory lock while the PUT commits, then compares the stamped code and the applied cap with the new agreement.
  The comment at `:2707-2709` says the in-lock guard "re-enforces the cap against the fresh values". Only the per-row days are fresh; the cap is the pre-lock one.
- **Where:** `...\Endpoints\SkemaEndpoints.cs:1018-1020, 2184, 2707-2709, 2760-2762, 2950, 3189, 3344, 3430, 3479, 3494`.
- **The change:** After the lock, re-read the dated agreement code on `(conn, tx)` and take the organisation from `lockedSubject`. Either recompute each type's cap in the lock, or compare the pre-lock config row id/version with an in-lock read and answer a retryable 409 on a difference. Correct the comment.
- **Size:** M
- **Register status:** NEW (SEC-062 covers the authorisation half of the same pattern, not the valuation inputs).

### API-TIME-8: Validate year and month on the three month routes that do not
- **Priority:** P3
- **Kind:** defect (error contract)
- **Severity:** LOW–MEDIUM
- **Invariant or trade-off touched:** API contract consistency.
- **Why it matters, in plain words:** The same bad input gets a clean 400 on the approval and balance routes and an unhandled 500 on the Skema and compliance routes. Clients and monitoring cannot tell a typo from a server fault.
- **Concrete case:** `GET /api/skema/emp1/month?year=2026&month=13` → `DateTime.DaysInMonth(2026, 13)` throws `ArgumentOutOfRangeException` (`SkemaEndpoints.cs:351`). The same happens for the save with `"month": 0` (`:995`) and for `GET /api/compliance/emp1/period?year=0&month=1` (`ComplianceEndpoints.cs:120`). The siblings refuse first (`ApprovalEndpoints.cs:314-317`, `BalanceEndpoints.cs:79-80`).
- **Where:** the lines above. The accepted ranges also differ: 2020–2100 (approval), 2000–2100 (balance), 1–9999 (`FlexCapExceptionEndpoints.cs` `ValidateMonth`).
- **The change:** One shared `MonthAdmission.TryResolve(year, month, out monthStart, out monthEnd, out IResult refusal)` with one range and one body, used by every month-keyed route in the slice.
- **Size:** S
- **Register status:** NEW.

### API-TIME-9: Tell a second editor when a cell or a day changed under them
- **Priority:** P3
- **Kind:** design improvement
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Usability (no lost input); the "two saves" focus of this slice.
- **Why it matters, in plain words:** A save replaces each posted cell with no check that the cell is still what the sender saw. Two savers take turns on the employee lock, so nothing is corrupted and every event is kept, but the later save silently wins. The realistic pair is HR correcting a day on the employee's behalf while the employee has the month open. Work time is replaced a whole day at a time, so the loss can be a full interval.
- **Concrete case:** HR and the employee both load the month. HR adds `12:30–16:00` to the 14th and saves. The employee, whose screen still shows only `08:00–12:00`, changes it to `08:00–11:30` and saves; the day is upserted with their one interval (`workTimeProjectionRepo.UpsertAsync`, `SkemaEndpoints.cs:~3398`) and HR's addition is gone from the current state. No 409 is raised: the handler has no version or If-Match anywhere (grep for etag/if-match in the file returns nothing).
- **Where:** `...\Endpoints\SkemaEndpoints.cs:823-3769`; the mark-superseded statements in `TimeEntryProjectionRepository.cs:50-58` and its absence twin.
- **The change:** Serve each cell's and each work-time day's current `outbox_id` (already stored) in the month GET. Let the save carry the id it replaces. Inside the lock, answer 409 naming the cells whose current id differs; the frontend refetches and re-applies. Make it optional at first (absent = today's behaviour) so the frontend can adopt it cell type by cell type.
- **Size:** M
- **Register status:** NEW (QUAL-242 and QUAL-303 cover saves lost by navigation or login expiry, not by a concurrent editor).

### API-TIME-10: Refuse a cell posted twice in one save, for hours and work time as for absences
- **Priority:** P3
- **Kind:** defect (inconsistent validation)
- **Severity:** LOW
- **Invariant or trade-off touched:** API contract; Auditability (needless events).
- **Why it matters, in plain words:** "One save says one thing about a cell" is enforced for absences (422) and for clears (400), but not for posted hours or work-time days. A duplicate is accepted, writes two events, and the later array position silently wins.
- **Concrete case:** `entries: [{D, "P1", 4}, {D, "P1", 3}]`. `postedEntryCells` is a `HashSet`, so the duplicate collapses unnoticed (`SkemaEndpoints.cs:1102-1103`). Both rows are inserted; the second insert supersedes the first within the transaction (`TimeEntryProjectionRepository.cs:50-58`). Stored: 3 hours, two `TimeEntryRegistered` events, `saved: 2`. The same holds for two `workTime` entries on one date.
- **Where:** `...\Endpoints\SkemaEndpoints.cs:1102-1103, 1132-1133`; compare `:1331-1345` (absences) and `:1105-1116` (clears).
- **The change:** Refuse with the existing 400 family (`skema_cell_posted_twice`, date and key) before the transaction, for `Entries` and `WorkTime`.
- **Size:** S
- **Register status:** NEW.

### API-TIME-11: Give every Skema save and send refusal one machine-readable code
- **Priority:** P3
- **Kind:** design improvement (error contract)
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** API contract; Usability (the right Danish message shown).
- **Why it matters, in plain words:** The frontend has to guess which refusal it received from the shape of the body, because the `error` field is sometimes a code, sometimes an English sentence, sometimes Danish, and sometimes absent. That guessing has already shown the wrong message once.
- **Concrete case:** In one handler:
  - `error = "skema_cell_hours_not_positive"` (code, 400);
  - `"Duplicate absence type on same day"` and `"Total absence hours exceed norm day"` (English sentences, 422);
  - `"Entitlement quota exceeded"` (422);
  - `"Cannot save entries for a period with status …"` (409, status interpolated into the key).
  In the send command: `error = "Ikke alle arbejdsdage er dækket"` (Danish), and the allocation refusal has `kind` but no `error`. The same class of fault also splits across status codes: an empty work-time day is 400, overlapping intervals 422.
- **Where:** `...\Endpoints\SkemaEndpoints.cs:1061-1262, 1337-1432, 3741-3748`; `...\ApprovalPeriodSaveLock.cs:39-40`; `...\Endpoints\ApprovalEndpoints.cs` (send command refusals).
- **The change:** Add a stable `code` to every refusal body of these two commands, keeping today's fields so nothing breaks. List the codes in the OpenAPI spec. Then move `useSkema` to switch on `code`. Rule for status: 400 for a malformed request, 422 for a well-formed one the rules refuse.
- **Size:** M
- **Register status:** KNOWN QUAL-140. The row describes the consumer (the hook discriminating by body shape); the cause is the API's mixed conventions, which the row does not name.

### API-TIME-12: Keep the employee lock in one place
- **Priority:** P3
- **Kind:** simplification
- **Severity:** LOW–MEDIUM (changeability on a concurrency primitive)
- **Invariant or trade-off touched:** Architectural integrity; Domain correctness if the copies ever diverge.
- **Why it matters, in plain words:** The save, the send, settlement, reversal and payroll's inbox exclude each other only because each spells the same lock key by hand. The shared helper lives in the Backend project, where Infrastructure and Payroll cannot reach it, so they carry their own copies. A change to one copy would silently stop two writers excluding each other, and no test would fail.
- **Concrete case:** `pg_advisory_xact_lock(hashtext('employee-' || @id))` is written out in `VacationSettlementEndpoints.cs:1271`, `ProjectRepository.cs:151`, `SettlementCloseService.cs:503`, `SettlementReversalService.cs:197`, `VacationSettlementService.cs:172` and `SettlementInboxLineRepository.cs:138`, beside `EmployeeConsumptionLock.cs:54`.
- **Where:** as listed; `...\Services\EmployeeConsumptionLock.cs`.
- **The change:** Move `EmployeeConsumptionLock` to Infrastructure, next to `PayInputsLock`. Replace the six inline statements. Payroll may keep a literal if the read-only cross-context rule requires it, but then pin it with a test that asserts the SQL text equals the helper's.
- **Size:** S
- **Register status:** NEW.

### API-TIME-13: Carry the request's correlation id on the two overtime events
- **Priority:** P3
- **Kind:** defect (observability)
- **Severity:** LOW
- **Invariant or trade-off touched:** Auditability (tracing one action across logs and events).
- **Why it matters, in plain words:** Every other event in the slice carries the id of the request that caused it, so an action can be followed from the HTTP log to the event. These two mint a random one, so the event cannot be tied to the request.
- **Concrete case:** `POST /api/overtime/{id}/compensate` builds `OvertimeCompensationApplied` with `CorrelationId = Guid.NewGuid()` (`OvertimeEndpoints.cs:723`); the pre-approval creation does the same (`:223`). The request's id is in `actor.CorrelationId`, which the drift-guard log in the same handler uses.
- **Where:** `...\Endpoints\OvertimeEndpoints.cs:223, 723`.
- **The change:** Use `actor.CorrelationId`. If this surface retires with ADR-043 stage 2 first, drop this item.
- **Size:** S
- **Register status:** NEW (QUAL-008 and QUAL-065 cover logs and propagation between services, not these two event stamps).

**Coverage note.**
- Read in depth: the Skema save's validation, lock entry, writes and balance pass; approval send, approve, reject and reopen; flex-cap exceptions; reconcile-payout; overtime compensate; projects; time reads; the helpers and locks.
- Sampled only (routes, validation and exception handling): Balance, Compliance, the HR follow-up lists, BackdateWorklist, SettlementReversal, TerminationPayoutRequest, and the vacation-settlement resolve handler.
- Not read: `DailyNormCalculator`, `ConsumptionCalculator`, `CustomOfTheDay`, and the Skema save's in-lock guard block (about lines 3000–3240).

slice-summary: 13 suggestions (P1 1, P2 5, P3 7); the one thing to do first: Store only the work-time intervals the save validated, and refuse the rest
