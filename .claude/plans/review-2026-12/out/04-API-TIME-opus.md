lens-model: claude-opus-5-6

I read the code only. I ran no builds or tests, so no case below has been reproduced at runtime. I followed every P1/P2 case through the code. "NEW" means a keyword search of the registers and `ROADMAP.md` found no row. I did not read `DailyNormCalculator` in full.

### API-TIME-1: Refuse a working-time interval the system cannot read, instead of storing it
- **Priority:** P1
- **Kind:** defect
- **Severity:** HIGH
- **Invariant or trade-off touched:** Domain correctness; Architectural integrity (one rule, four readers)
- **Why it matters, in plain words:** When an employee saves clock times, the server skips any interval it does not understand. It refuses the day only if nothing usable is left, and then it stores the original list, bad intervals included. The approval screens read that list with stricter code that crashes. One bad row takes down the manager's overview for the whole team. If we skip it, one odd API call blocks a team's approvals until someone clears or overwrites the day.
- **Concrete case:**
  - **Crash:** Save one day with `[{08:00–12:00},{"abc"–"12:00"}]`. The save answers 200. When the employee sends the month, `long.Parse("abc")` throws and the answer is a 500. `GET /api/approval/team-overview` for that month also answers 500 for every employee on the team, even while the month is an unsent draft.
  - **Silent loss:** Save `[{08:00–12:00},{22:00–02:00}]`. It answers 200, but the night interval counts as 0 hours everywhere.
  - **Disagreement:** Save `[{08:00–12:00},{20:00–24:00}]`. The save, balance and compliance code count 4 hours; approval counts 8.
- **Where:**
  - Partial check: `src/Backend/StatsTid.Backend.Api/Endpoints/SkemaEndpoints.cs:1208-1231`
  - Raw list stored: `SkemaEndpoints.cs:3371-3387`
  - Throwing parser: `ApprovalEndpoints.cs:172-195`, used at `:1257`, `:1675` and `:2718`
- **The change:**
  1. Before the transaction, answer 400 with the date if any interval does not parse or does not end after it starts.
  2. Replace the private parsers in Approval, Balance and Compliance with the shared one the save uses.
  3. Test both halves: the refusal, and that a bad row already stored no longer breaks team-overview.
- **Size:** S
- **Register status:** KNOWN-BUT-CHANGED QUAL-276. It marks "whether a malformed interval can be stored" as `(unproven)`; it can, so Medium is too low. QUAL-288 registers the same duplication again with three copies; merge the two rows.

### API-TIME-2: Make approve and reject apply only to the version of the month the leader saw
- **Priority:** P1
- **Kind:** defect
- **Severity:** HIGH
- **Invariant or trade-off touched:** Auditability; Domain correctness (payroll boundary)
- **Why it matters, in plain words:** An approval is a manager saying "I have seen these hours." Today the server checks only that the month is waiting for approval, not that it is still the month on the manager's screen. If the employee took it back and changed it in between, the manager signs figures they never saw, and those go to payroll. If we skip it, the audit trail claims a review that did not happen.
- **Concrete case:** At 10:00 the leader opens the overview. At 10:05 the employee reopens March, and at 10:10 re-sends it with 20 more hours. At 10:15 the leader clicks approve on the old screen. The status is `EMPLOYEE_APPROVED` again, so the answer is 200.
- **Where:**
  - Approve and reject: `ApprovalEndpoints.cs:338-677` (allowed states `:590`) and `:682-926` (`:845`)
  - Employee's reopen: `ApprovalEndpoints.cs:1929-1965`
  - Table without a version column: `docker/postgres/init.sql:1060-1077`; later ALTERs `:1297-1302`, `:2994-3002`
  - Client sends only the period id: `frontend/src/pages/approval/TeamOversigt.tsx:619`
- **The change:**
  1. Add a version to `approval_periods` that increases on every status change.
  2. Return it from team-overview, pending and by-month.
  3. Require it as `If-Match` on approve, reject and the leader's reopen (428 if missing, 412 if stale), and check it inside the conditional UPDATE.
  4. Have the screen reload the row and say the month changed.
- **Size:** M
- **Register status:** NEW

### API-TIME-3: Make the yearly overview's "Diff. fra norm" count paid absence, as Skema does
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness (ADR-043 absence credit); usability
- **Why it matters, in plain words:** The month screen counts a paid holiday as a normal day, so it does not put you behind. The yearly overview calculates only clocked hours minus the norm, so every holiday or sick day shows as a red minus. If we skip it, the two screens show very different figures for the same month, and employees think they owe hours.
- **Concrete case:** A full-time employee takes 15 vacation days in a past month and works the planned hours on the other days. Skema's difference is about 0. Årsoversigt shows about −111 hours (15 × 7.4) in red.
- **Where:**
  - `BalanceEndpoints.cs:888-904` (`workedHours - normHours`; no absences are read for it)
  - `frontend/src/pages/ArsoversigtPage.tsx:327-338`
  - Skema's rule, for comparison: `computeDayDiff` in `frontend/src/hooks/useSkema.ts`, just above `:1326`
- **The change:** Calculate the monthly figure from the shared day allocation (worked, plus customary-day credit, plus credited absence, minus norm), including the off-flex rule. Test that both screens agree for a month with vacation. If the raw figure is wanted, give it a different label.
- **Size:** M
- **Register status:** NEW

### API-TIME-4: Require a reason when a leader rejects a month
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability; usability
- **Why it matters, in plain words:** The product definition says a rejection must include a reason. The server accepts an empty one, and the dialog labels the field "(valgfri)", meaning optional. If we skip it, employees get months back without knowing what to fix, and the record does not explain the decision.
- **Concrete case:** The leader opens "Afvis måned", leaves the text empty and confirms. The client sends `{"reason":""}`. The answer is 200 and the month is `REJECTED` with a blank reason.
- **Where:** `SYSTEM_TARGET.md:198`; `ApprovalEndpoints.cs:682-926` and `RejectPeriodRequest` at `:2925-2928`; `TeamOversigt.tsx:661-665` and `:1095-1103`
- **The change:** Trim the reason and answer 400 if it is blank or too long. Remove "(valgfri)" and disable the confirm button until there is text. If optional was intended, the owner should change `SYSTEM_TARGET.md` instead.
- **Size:** S
- **Register status:** NEW

### API-TIME-5: Record the right organisation for the HR user who forfeits vacation days
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability
- **Why it matters, in plain words:** When HR forfeits an employee's remaining days, the audit row should say which organisation the HR person belongs to. This branch writes the employee's organisation instead. The three sibling branches in the same file do it correctly. If we skip it, an audit of outside HR users' actions misses exactly these cases, on a decision that costs someone days.
- **Concrete case:** An HR user whose own organisation is A, with scope over B, forfeits days for an employee in B. The audit row says the actor belongs to B.
- **Where:** `VacationSettlementEndpoints.cs:1094` (`ActorPrimaryOrgId: primaryOrgId`); correct siblings at `:793`, `:960` and `:985`. The forfeit event at `:1078` also carries no `ActorId` or `ActorRole`.
- **The change:** Use `actor.OrgId`. Set `ActorId` and `ActorRole` on this event and its siblings at `:776`, `:943` and `:972`. Add a cross-organisation test for each branch.
- **Size:** S
- **Register status:** NEW

### API-TIME-6: Stop HR users deciding their own vacation settlement
- **Priority:** P2
- **Kind:** risk
- **Severity:** LOW (the level SEC-065 gives the same class)
- **Invariant or trade-off touched:** Security & access control
- **Why it matters, in plain words:** The owner ruled that nobody changes their own pay inputs. An HR user can still settle their own leftover vacation, for example by recording that they were prevented from taking it, which keeps days that would otherwise lapse. The register lists only one remaining gap of this kind. If we skip it, the later four-eyes work may close that one and miss these.
- **Concrete case:** An HR user whose own vacation year is `PENDING_REVIEW` posts `/resolve` for their own employee id with `FERIEHINDRING`. The handler checks organisation scope and HR role, never whether the actor is the employee.
- **Where:** `VacationSettlementEndpoints.cs:379-1129` (resolve), `:110-371` (transfer agreement) and the reconcile route ending at `:1463`; `TerminationPayoutRequestEndpoints.cs:112-395`
- **The change:** Add the self-refusal the pay-input writers use (403 for every role, right after the scope check). At minimum, correct the row now.
- **Size:** S
- **Register status:** KNOWN SEC-065. The row is too narrow: it names only "a bare reversal of one's own settlement" as open.

### API-TIME-7: Allow an overtime pre-approval for a single day
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness; usability
- **Why it matters, in plain words:** Ordering overtime for one evening is probably the most common case, and the server refuses it. The rest of the code treats the end date as included, so one day is a valid period. If we skip it, people must request two days to get one, and the record shows a wider approval than was meant. Stage 2 will base overtime pay on ordered hours.
- **Concrete case:** `periodStart` = `periodEnd` = 12 March, 3 hours. The answer is 400 "periodStart must be before periodEnd".
- **Where:** `OvertimeEndpoints.cs:190-191`; inclusive reader at `src/Infrastructure/StatsTid.Infrastructure/OvertimePreApprovalRepository.cs:33`
- **The change:** Refuse only when start is after end, reword the message, and test one-day and inverted periods.
- **Size:** S
- **Register status:** NEW

### API-TIME-8: Keep the request's tracking id on overtime events, and index compensations in the audit log
- **Priority:** P3
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability
- **Why it matters, in plain words:** Each request carries an id that ties together everything it caused. Two overtime routes invent a new one, which breaks that link. The route that pays out overtime or converts it to time off also writes no row in the searchable audit table. If we skip it, tracing a payout means searching raw events by hand.
- **Concrete case:** Compensate 5 hours as `PAYOUT` with correlation id X. The `OvertimeCompensationApplied` event carries an unrelated id, and `audit_projection` has no row for it.
- **Where:** `OvertimeEndpoints.cs:223` and `:723` (`Guid.NewGuid()`); `:764-770` (event enqueued with no audit insert)
- **The change:** Use `actor.CorrelationId` in both places. Add an audit mapper for `OvertimeCompensationApplied` and insert its row in the same transaction. Do it together with QUAL-272.
- **Size:** S
- **Register status:** NEW (QUAL-272 covers only the compensation-choice route)

### API-TIME-9: Check that a project exists before accepting hours on it
- **Priority:** P3
- **Kind:** risk
- **Severity:** LOW
- **Invariant or trade-off touched:** Domain correctness; Integration isolation & delivery
- **Why it matters, in plain words:** Hours can be saved on any project code, including one that does not exist, and they still count as correctly allocated when the month is sent. The grid does show such a row by its code, so it is not hidden. If we skip it, invalid codes will surface as errors in the planned Navision Stat export, long after approval.
- **Concrete case:** Save 7.4 hours on `projectCode: "FINDES-IKKE"`. The answer is 200, and the day passes the allocation check.
- **Where:** `SkemaEndpoints.cs:1058-1076`; `ApprovalEndpoints.cs:2726-2734`
- **The change:** Answer 422 for a code that is not among the employee's organisation's projects. Still allow edits to hours already stored on a project that was later deactivated or belongs to a former organisation.
- **Size:** S
- **Register status:** NEW

### API-TIME-10: Answer 400, not 500, for an impossible month
- **Priority:** P3
- **Kind:** defect
- **Severity:** LOW
- **Invariant or trade-off touched:** usability (error contract)
- **Why it matters, in plain words:** Approval and balance routes politely refuse month 13. Skema and compliance crash on it. If we skip it, a simple client mistake looks like a server fault in the logs.
- **Concrete case:** The Skema month read, the Skema save and the compliance check with `month=13` each reach `DateTime.DaysInMonth(year, 13)`, which throws. I found no general exception handler, so the answer is a 500.
- **Where:** `SkemaEndpoints.cs:351` and `:995`; `ComplianceEndpoints.cs:120`; the existing check at `BalanceEndpoints.cs:79`
- **The change:** Move the Balance check into one shared helper and use it on every year/month route.
- **Size:** S
- **Register status:** NEW

### API-TIME-11: Correct two small record errors in this area
- **Priority:** P3
- **Kind:** doc drift
- **Severity:** LOW
- **Invariant or trade-off touched:** Architectural integrity (agents are briefed from these documents)
- **Why it matters, in plain words:** Agents plan from these texts. The architecture page describes a write route that no longer exists, and one register row ends with another row's text. If we skip it, someone may be briefed against the wrong thing.
- **Concrete case:** `docs/ARCHITECTURE.md` lists `TimeEndpoints` as "Time registration CRUD", but the file has only two GET routes. The QUAL-292 row (save before the first agreement record) ends with a file reference and an "owner ruling" about HR facts, which appear to belong to QUAL-291.
- **Where:** `docs/ARCHITECTURE.md` (endpoint table); `docs/operations/quality-finding-register.md` (rows QUAL-291 and QUAL-292)
- **The change:** Describe `TimeEndpoints` as read-only and name Skema as the writer. Move the stray cells back to QUAL-291.
- **Size:** S
- **Register status:** NEW

slice-summary: 11 suggestions (P1 2, P2 5, P3 4); the one thing to do first: Refuse a working-time interval the system cannot read, instead of storing it
