# Refinement: S154, the send warning, the project page and a complete audit trail (r2)

Date: 2026-12-23. Drafted by the Planning Drafter for the Orchestrator. Code cited at `0fdfd4d4` (branch `s154-w0`). Nothing was built, tested or run: every statement about the code comes from reading it. This version carries the rulings on the first review (`rulings/step4-c1.md`) and replaces r1.

Short names: **AE** = `ApprovalEndpoints.cs`, **RLE** = `ReportingLineEndpoints.cs`, **ADM** = `AdminEndpoints.cs`, **PE** = `ProjectEndpoints.cs`, **SE** = `SkemaEndpoints.cs`, all in `src/Backend/StatsTid.Backend.Api/Endpoints/`. **APR** = `src/Infrastructure/StatsTid.Infrastructure/ApprovalPeriodRepository.cs`. **PP** = `src/Integrations/StatsTid.Integrations.Payroll/Program.cs`. **PES** and **RCS** = `PayrollExportService.cs` and `RetroactiveCorrectionService.cs` in that project's `Services/`. Regression tests are in `tests/StatsTid.Tests.Regression/`.

## Summary

**What goes wrong today**
- A part-timer who is always off on Fridays cannot send a month honestly. Every weekday needs hours or an absence.
- A global administrator opens the project page and works on a ministry where nobody is employed, without being told.
- Some changes reach the audit page late or never: who reports to whom, and every project change. The page's date filter drops the last day. A request that crashes leaves no line in the access log.

**What is true afterwards**
- The person sees the blank days and how many hours they count under the norm, and can send anyway. The server records which days were accepted.
- The administrator chooses the organisation. Each project change is recorded with who, when, before and after.
- The audit page shows every reporting-line change at once, and whole Danish days.

**The most important finding.** Payroll already counts a blank weekday as hours under the norm, but the month page leaves it out of its total. Today that hardly matters, because such a month cannot be sent. If only the block were removed, the page would show +26.64 hours in the example below while payroll records +2.96. The display must change in the same sprint.

**Two questions for the owner:** may someone accept blank days that have not happened yet, and does the leader see the accepted days.

**Size:** one sprint. A is M, B is M to L, C is M.

## What You Asked For

| Part | Finding | In plain words |
|---|---|---|
| A | QUAL-335 | A blank weekday warns instead of blocking (the owner's option B) |
| B | QUAL-336, QUAL-283 | The project page: choose the organisation, code order, no projects on a ministry, changes audited. The owner ruled each point. |
| C | QUAL-315 | Reporting-line changes are missing from the audit page when saved |
| C | QUAL-316 | The audit page's date filter drops the last day and ignores a date it cannot read |
| C | SEC-080 | A crashed request leaves no line in the access log, and some services log no requests |
| C | SEC-048 | Payroll's audit rows take the organisation from the caller's request |

## What You Actually Need

**A: a warning that tells the truth.** The old rule also caught forgotten sick and vacation days. The warning takes over that job, so it must say what a blank day costs.

**B: the right organisation, and a trace.** Deactivating a project removes it from every employee's choices, so it must be possible to see who did it.

**C: one promise.** Every event that has an audit mapper (the code that turns an event into a line on the audit page) reaches the page at once. Two logs are easy to confuse:
- `audit_projection` is what the audit page shows: business changes, one row per event.
- `audit_log` is the access log: one line per request. No screen shows it. SEC-080 is about this one.

### Corrections to the findings that a builder needs

| Finding | What the code shows |
|---|---|
| QUAL-335 | A day with clock times but no project hours is on today's missing list (AE:2753-2759), and would then fail the allocation check. A1 solves this. The coverage step is AE:2669-2782, the allocation check from AE:2784. |
| QUAL-335 | The census misses HR's send button (`FollowUpLists.tsx:263-276`) and two test files, `SendCheckClosureDayTests` and `SendCommandNoWriteTests`. "Mine perioder" sends nothing; the comment at AE:1871-1872 that says so is out of date. |
| QUAL-336 | No screen I read orders the organisation's projects by `sortOrder`; the project page only displays it (`ProjectManagement.tsx:208`). The other uses are the employee's own row order. |
| QUAL-315 | Two more places: ADM:1508 (a new user's first line) and ADM:2784 (lines closed by a transfer). A stand-in ended by a transfer has no audit row either (ADM:2808). |
| SEC-080 | Three services lack the log, not two: Orchestrator, External and the Rule Engine. |
| SEC-048 | Two routes remain: `/calculate-and-export` (PP:259) and `/recalculate` (PP:619). The actor's organisation is also taken from the request (PES:398-403, RCS:551-556). |

## Proposed Approach

### A. A blank weekday warns (QUAL-335)

#### A1. What counts as blank, and the order of the checks

**A blank weekday has zero worked hours, zero hours on projects and no absence,** and no closure day or paid day off that covers it. It is about hours, not rows: a stored row of 0 hours is still blank. Public holidays and days outside the employment are left out, as today.

**The other refusals run first:** employment period, unreadable clock times (AE:2797-2802), allocation. The blank-day check comes last. Otherwise someone accepts four days and is then refused for another reason. A day with clock times but no project hours is now refused by the allocation check, which is also the more useful message.

#### A2. The answer to a send with blank days

The first send still answers 422 with today's fields, and three more:
- `kind: "coverage"`;
- for each blank day, whether it can be accepted, and if not, why;
- the hours the acceptable blank days count under the norm.

**A day that cannot be accepted:**

| Reason | Text to the person | Why no click can help |
|---|---|---|
| No employment record covers the day | "Der mangler oplysninger om din ansættelse den …. Kontakt HR." | Payroll refuses the month |
| A paid day off counted by office hours, on a weekday with no office hours set up | The same kind of text: contact HR | Payroll refuses the month. This is my extension of ruling 7. |
| **[QUESTION 1]** The day is still ahead | "Du kan først sende, når … er gået, eller når du har registreret noget på dagen." | Only under option (a) |

With one such day there is no "Send alligevel". The text says what to do instead.

> **The one place question 1 changes:** the third row, a single condition in the function that decides whether a day can be accepted. Option (a) keeps it. Option (b) removes it, and the dialog names the days ahead separately. The middle option turns it into a second tick.

#### A3. How "send anyway" reaches the server

1. The page shows the days and asks.
2. "Send alligevel" sends again with `acknowledgedBlankDays`: the dates that were shown.
3. The server works the list out again under the employee's lock (AE:2478). If a blank day is not among the acknowledged dates, or cannot be accepted, it answers 422 with the new list.
4. Otherwise the month is sent. **What is recorded is the server's own list, never the browser's dates.** An acknowledged day that has since been filled appears in no record.

An old client therefore cannot skip the warning by accident. Both send routes take the field: `/api/approval/send` (AE:300) and `/employee-approve` (AE:1874), which has no body today and gets an optional one. Saving a day in the month page takes the same lock (SE:2763), so a save lands either wholly before the send or wholly after it.

**The page keeps its guards.** "Send alligevel" runs the same function as the first click (`SkemaPage.tsx:1940-2017`), so month, login and unsaved cells are checked again. The dialog belongs to one month and closes when the month changes.

#### A4. What a blank day costs

**The hours are payroll's own figure for the day:** the norm, minus what the day is credited, and nothing on a day off the flex scheme (`MonthlyTimelineCore.cs:352-424`). It is not simply "minus the norm": a part-paid day off with a norm of 7.40 and a credit of 3.70 costs 3.70.

**Example.** March 2026 has 22 weekdays and no public holidays. The person works 0.8 of full time, Monday to Thursday, 7.40 hours a day, on the flex scheme. The norm per weekday is 37 × 0.8 ÷ 5 = 5.92, so the month's norm is 130.24.

| The month | Worked | Credited | Payroll's flex | "Denne måned" on the page today |
|---|---|---|---|---|
| 18 days worked, 4 Fridays blank | 133.20 | 0 | **+2.96** | **+26.64** |
| One Wednesday sick, not registered | 125.80 | 0 | **−4.44** | +25.16 |
| The same Wednesday, registered as sick | 125.80 | 5.92 | **+1.48** | +25.16 |

The four Fridays count 23.68 hours under the norm, and the longer Mondays to Thursdays win back 26.64. That is right for a fixed day off. But **forgetting to register the sick day costs 5.92 hours**, and the page shows the same figure in both cases.

**Can the server work the hours out cheaply? Yes.** It needs no call to the Rule Engine and no copied rule. The calculation uses shared pure functions that the Backend already calls: `MonthNorm.ForDay`, `ConsumptionCalculator.PlannedHoursOn`, `CustomOfTheDay.ValueOn` and `DayAllocation`. The month page's own read already uses these inputs per day (SE:492-505, :633-660). What the send must add:
- the agreement's configuration for every blank day, not only for part-paid days off as today (AE:2364);
- one read of the person's flex membership for the month (`EmployeeHrFactsRepository.GetOverlappingAsync`). The rule for reading it exists in payroll (`PeriodCalculationService.cs:2203-2218`) and in the month page (SE:774). It becomes one shared Backend helper, not a third copy.

**If the hours cannot be worked out:**
- No employment record, or no office hours set up: the hard refusal in A2.
- The configuration cannot be read: today's general answer for that fault (503, or 500 `config_not_in_force`), and nothing is stored. This is new for a plain blank day.
- The total is 0 or less, or every blank day is off the scheme: the sentence about hours is left out.

Flex membership is not under the send's lock, so the shown hours can be a moment old. They are only shown, never stored.

**Suggested text** (final wording: UX):
> Du har ikke registreret noget på fre 6., fre 13., fre 20. og fre 27. Dagene tæller som 23,7 timer under din norm. Var du syg eller på ferie, så registrér det først. Send alligevel?

It says "under din norm", not "fra din flexsaldo", because a cap on the balance can change what the balance loses.

#### A5. What the sent month shows

When the month has been sent, the server gives the page the stored blank days. **The page never works them out itself.** For exactly those days it uses its ordinary daily difference (`useSkema.ts`, `computeDayDiff`), which today is left empty on a blank day. The grid's total and the Flex card then follow, since both read the same function. Days off the scheme stay out of the total.

Before sending, the page is as today, so days still ahead do not look like debt. A returned or reopened month shows no marks: the server gives the days only in the sent states, `SUBMITTED`, `EMPLOYEE_APPROVED` and `APPROVED` (`ApprovalVisibility.IsSubmittedToManager`).

Why stored and not derived: someone who left on Friday 13 March would otherwise be shown a debt for 16 to 31 March, when they were no longer employed.

#### A6. What is recorded

In the same transaction as the send, the server's list goes to three places:
- an added optional field on the event `PeriodEmployeeApproved`, so old events can still be read;
- the audit row's details, through `PeriodEmployeeApprovedAuditMapper`;
- a new column, `approval_periods.blank_weekdays DATE[] NOT NULL DEFAULT '{}'`. It is written in `StampSendAsync` (APR:2054), replaced at each send and emptied when the month returns to draft. It arrives by reseed, and A5 needs it whatever the answer to question 2 is.

The `approval_audit` comment stays as it is.

#### A7. What the leader sees

> **The one place question 2 changes:** task A4. Under (a), the team overview row gets a mark, "4 tomme dage", and the opened month lists the dates. Under (b), task A4 is dropped. Under (c), approving also asks for a confirmation.

In every case the comment at AE:1549-1555 is corrected: the leader's warning mark covers allocation only.

#### A8. The other places that touch the rule

| Place | After |
|---|---|
| HR's send for a leaver (`FollowUpLists.tsx:263-276`) | The same dialog, worded for sending on another's behalf. The dates are always shown. Today they are lost: the text function returns `message` first (`:200`), and the real answer always has one. The dialog also says that blank days change the closing flex balance. |
| Approve, payroll export, monthly norm, HR's follow-up lists, rest-time check, year overview | Unchanged. Payroll and the year overview already count blank days. |
| Demo loader and the E2E approval journey | Unchanged. They fill every weekday. |

A wholly blank month also only warns: a full-timer's March would count 162.80 hours under the norm. The owner saw and declined the variant that blocks empty weeks.

### B. The project page (QUAL-336 with QUAL-283)

**As ruled by the owner**
- A picker of organisations, labelled "Navn (ID)". The person's own is preselected if it is in the list, or the only entry if there is one. Otherwise: "Vælg en organisation for at se dens projekter."
- Projects in code order, plain character order everywhere. "Sortering" is gone. An employee's own arrangement is kept.
- Creating a project on something that is not an organisation answers 400, after the access check, and stores nothing.
- Create, rename and deactivate are audited.

**Server**
- `GetByOrgAsync` and the default order for employees (`ProjectRepository.cs:20`, `:111`) sort by code.
- Both request types (PE:178-189) lose `SortOrder`. Rename writes only the name, so `sort_order` keeps its stored value; a new project gets the default 0. A client that still sends the field is expected to have it ignored.
- The 400 goes after the access check in `POST` (PE:53-55), copied from ADM:910-911. Rename and deactivate keep working on old ministry projects, so they can be tidied up.
- Three new events: `ProjectCreated`, `ProjectRenamed`, `ProjectDeactivated`. Change, event and audit row are written in one transaction (ADR-018 D3, ADR-026 D2).
- The three write methods in `ProjectRepository` each open their own connection today. They take the caller's transaction instead.
- The old row is read with `FOR UPDATE`, bound to the organisation in the address. A project id from another organisation still answers the same 404. Nothing is recorded when nothing changed.
- The audit row belongs to the project's organisation. Details: code, name before and after.
- A code that is already used, also by a deactivated project, answers 409 with a Danish text instead of today's 500.
- Comments that say the page sets the order are corrected: `init.sql:1339-1353`, `StructuralModels.cs:89-92`, `ProjectRepository.cs:95-101`, SE:415-421 and :517-523.

**Page** (`ProjectManagement.tsx`, `useProjects.ts`)
- The list comes from `GET /api/admin/organizations` (ADM:64-97), filtered to organisations.
- The card's title names the organisation. Changing organisation closes open forms.
- Loading, error with retry, and empty states. Search on code or name. Sortable headers with `aria-sort`.
- "Deaktiveret" instead of "Slettet"; æ, ø and å on this page. Codes are compared with `<`, never `localeCompare`.
- 403 on a write: "Du har ikke adgang til at ændre projekter i denne organisation."

**Existing assertions that must change.** Six check that the update stored a new sort order: `ProjectOrgBindingTests` :203, :225, :249 and `S119ProjectSpecRuntimeTests` :143, :154, :238. They become "the name changed, and `sort_order` is as it was". On the page side, `projectsConfigTypedWire.test.ts:150-178` and the test data in `ProjectManagement.test.tsx:40-41` change too.

### C. A complete audit trail

#### C1. Reporting lines (QUAL-315)

| Where | What | After |
|---|---|---|
| RLE:244, :263, :467, :766, :785, :930, :1271, :1624, :1638, :1665, :1693 | Assigning, replacing, removing and importing lines | Audit row in the same transaction |
| ADM:1508 | A new user's first line | Same |
| ADM:2784, :2808 | Lines closed, and a stand-in ended, by a transfer | Same |
| ADM:2616; `EmploymentEndDateLifecycleWriter.cs:201`; `SettlementCloseService.cs:574` | `ReportingLineManagerDeactivated` | Stays off the page: it follows from a deactivation that is itself audited |
| AE:665, :925 | `FallbackTraversalWarning` | Stays off the page: a warning that changes nothing |

- The mappers exist (Backend `Program.cs:354-368`).
- **Bulk import** records only a count today, so the page cannot say who was moved. It also gets one audit row per moved person, beside the summary row.
- **A guard test** fails when an event with an audit mapper is queued without its audit row. It also fails when the event's audit id is asked for and thrown away. The start-up seeders are the only exceptions, listed by name.
- The Orchestrator lists the two "not shown" events in the audit catalogue with the reasons, and adds a sentence to ADR-027, whose line 70 calls the second one "auditable".
- **Catalogue rows land with their code.** `PhaseE/AuditProjectionParityTests` and `AuditProjectionVisibilityTests` compare the catalogue with the events and mappers. The two "not shown" events go in the catalogue's existing list of such events, not in its table.

#### C2. The date filter (QUAL-316)

- Dates must be `yyyy-MM-dd`. Anything else answers 400, and so does a "from" after the "to".
- The range runs from the start of the first Danish day to the start of the day after the last, end excluded.
- **One "start of the Danish day"** is added to `CopenhagenBusinessDate`. The two copies that exist (`CalendarEndpoints.cs:166-167`, `HrFollowUpApprovalReadRepository.cs:829-836`) move to it in the same task. The class text (:131-136) becomes: never re-derive a stored instant; a bound for a query is allowed.
- `AuditLogView.tsx` shows the 400 as a readable error.

#### C3. The access log (SEC-080)

- The line is written after the request has run (`AuditLoggingMiddleware.cs:38`), so a crash skips it. New: on a crash, write a line with result "failure", the status, and the error's type name, never its message. The error then continues unchanged.
- **A request the client gave up** is logged as "cancelled", not as a server failure.
- If the answer had already started, the line holds the status that was sent.
- A log line that cannot be written never changes the answer.
- Orchestrator and External get the access log and the log of refused requests. That also closes what remains of SEC-038.
- **The Rule Engine stays out.** It has no database and must stay pure (ADR-002).

#### C4. Payroll's audit organisation (SEC-048)

- The audit row belongs to **the employee's current organisation**, read in the transaction that writes the row. The actor's organisation comes from the login.
- **The lock this needs is already there.** A transfer takes the pay-inputs lock alone as its first step (ADM:1877). Both payroll routes hold the same lock shared, from their first statement until they commit (PES:280, RCS:402). The organisation therefore cannot change in between, as long as it is read on payroll's own transaction after that step.
- Changed: PP:521, PES:398-403, RCS:354-356 and :551-556. The actor's organisation is passed into both services.
- `SettlementExportEmitter` writes no audit rows, so nothing changes there.

### Tasks and order

| Task | What | Role | Size | After |
|---|---|---|---|---|
| TASK-15400 | CI runs the regression tests as ten parts. In progress, reviewed by both lenses. | Orchestrator | S | First |
| A1 | Send: check order, answer, acknowledgement, record, column, stored days in the month read | backend-infrastructure | M | |
| A2 | Month page: dialog, and the sent month's flex | ux | M | A1 |
| A3 | HR's dialog | ux | S | A1 |
| A4 | The leader's view **[QUESTION 2]** | backend-infrastructure, ux | S | A1 |
| B1 | Projects: order, 400, 409, events, transaction | backend-infrastructure | M | |
| B2 | Project page | ux | M | B1 |
| C1 | Reporting-line and user audit rows, guard test | backend-infrastructure | M | B1 (shared files) |
| C2 | Date filter, server and page | backend-infrastructure, ux | S | |
| C3 | Access log | backend-infrastructure | S | |
| C4 | Payroll's audit organisation | payroll-integration | S | |

Tests are written before the code in each task. **Wave 1:** A1, B1, C2, C3, C4. **Wave 2:** A2, A3, A4, B2, C1.

| Shared file | Tasks |
|---|---|
| Backend `Program.cs`, `EventSerializer` | B1, C1 |
| `docker/postgres/init.sql` | A1 (column), B1 (comments) |
| `docs/api/openapi.json`, `frontend/src/lib/api-types.ts` | A1, A4, B1, C2. Regenerated by the Orchestrator, never merged by hand. |
| Audit catalogue, ADRs, registers, `db-schema.md` | Orchestrator only |

**If the sprint gets too big,** whole findings move out and stay open. No audit or security work is trimmed inside a finding.

## Open Questions (decisions only you can make)

### 1. May someone accept blank days that have not happened yet?

**Background.** Nothing checks that a month is over before it is sent. The blank-day rule has worked as such a check by accident: on 3 December most weekdays are still blank, so the month cannot be sent. With a plain warning, one click sends all of December on the 3rd. The month is then locked, and the days count as 0 hours unless someone reopens it. Your ruling was about days off; it did not mention days ahead.

| Option | Good | Bad |
|---|---|---|
| (a) Blank days up to and including today warn. Blank days ahead block as now. | Keeps the protection. A month filled in ahead, for example with vacation, can still be sent early. | Someone with a fixed day off must wait until the month's last one. **That can be weeks:** a person who is off on Fridays and starts a leave on 11 March still has three blank Fridays ahead, and cannot send until 27 March, in the middle of the leave. |
| Middle: as (a), but days ahead can be accepted with a second tick | No waiting | It is one more click past the same protection |
| (b) All blank days warn. Days ahead are named separately. | One rule. Send whenever you like. | A month can be sent and paid with weeks missing, on one click |

**Recommendation: (a).** A wait is visible and harmless. A month sent too early gives a wrong flex balance and perhaps a payroll correction. If people going on leave matter more to you, choose the middle option rather than (b).

### 2. Does the leader see which blank days were accepted?

**Background.** The leader approves the month. Today they can trust that every weekday has something on it. After this change they cannot. The leader often knows whether "Friday" is a fixed day off or a forgotten sick day.

| Option | Good | Bad |
|---|---|---|
| (a) A small mark in the list, and the dates in the opened month | The leader can ask before approving. No extra click. | Some screen work. A part-timer's mark returns every month. |
| (b) No mark | Least to build | **The leader is not told at all.** An ordinary leader cannot open the audit page, which needs an HR role. Only HR can look it up. |
| (c) As (a), plus a confirmation when approving | Hardest to overlook | An extra click every month for every part-timer, soon clicked without reading |

**Recommendation: (a).** Choosing (b) saves task A4 only. The stored days are needed anyway, for the sent month's flex.

## Assumptions (correct me if wrong)

1. HR may accept blank days for a leaver, with the same warning. The record shows HR as the one who accepted.
2. No reason is asked for. One click, as ruled.
3. A returned or reopened month warns again at the next send.
4. Projects get no version token. The last rename wins, and both are recorded.
5. Projects already on a ministry stay until the demo data is changed. The `sort_order` column stays, unused by the page.
6. The database is reseeded, never migrated. Old audit rows are not repaired.
7. An audit row's organisation is where the employee belongs when the row is written, not in the month concerned.

## Acceptance Criteria (checklist)

"Red first" means shown to fail on the base commit.

**A. Send**

| # | Criterion | Test |
|---|---|---|
| A-1 | A month with four blank Fridays, sent without acknowledgement, answers 422 with `kind: "coverage"`, exactly the four dates, each marked acceptable, and 23.68 hours. Nothing is stored. | `Approval/SendCheckCalendarTests`, `SendCommandNoWriteTests` |
| A-2 | With the four dates acknowledged the month is sent, on both routes. Red first. | `SendCommandBehaviourTests` |
| A-3 | A fifth day that has become blank gives 422 naming all five. | `SendCommandBehaviourTests` |
| A-4 | The event, the audit row and the column hold the server's list. An acknowledged day since filled, and a date that was never blank, appear in none of them. | New regression test |
| A-5 | An event stored without the new field can still be read. The `approval_audit` comment is unchanged. | Event unit test; the test in A-4 |
| A-6 | A day with a stored row of 0 hours is blank. | `SendCheckCalendarTests` |
| A-7 | Clock times without project hours are refused by the allocation check, with or without acknowledgement. A month with both faults is refused for the allocation first. | `AllocationPredicateCharacterizationTests:391`, turned round; `AllocationGateTests` |
| A-8 | A month outside the employment is refused also with an acknowledgement. | `SendCommandTerminatedSubjectTests` |
| A-9 | A weekday without an employment record is refused also when acknowledged, marked not acceptable, with its own reason. The same for a paid day off with no office hours set up. | `SendCheckCalendarTests`, `SendCheckClosureDayTests` |
| A-10 | Whole closure days and covering paid days off are never listed. A part closure day is. | `SendCheckClosureDayTests` |
| A-11 | The hours in the 422 equal what payroll subtracts, in four cases: March (23.68, payroll's month +2.96); a part-paid day off (norm 7.40, credit 3.70, cost 3.70); a change of working-time fraction within the month; a month partly off the flex scheme. | New regression test against `calculate-and-export` |
| A-12 | If the configuration cannot be read, the send fails and nothing is stored. | New regression test |
| A-13 | A save to a day during the send, on both routes: either the send sees the saved day, or the save is refused because the month is locked. Never a sent month whose stored list names a filled day. | `SendConcurrencyTests` |
| A-14 | A send that is rolled back leaves no event, no audit row and no stored list. | `SendAtomicityTests` |
| A-15 | The dialog names dates and hours "under din norm". "Tilbage" sends nothing. No sentence about hours when the days are off the scheme. | `SkemaPage.test.tsx` |
| A-16 | With a day that cannot be accepted there is no "Send alligevel", and the text says what to do. | `SkemaPage.test.tsx` |
| A-17 | If another month is chosen while the dialog is open, nothing is sent. With a save in flight, "Send alligevel" waits for it or stops. | `SkemaPage.test.tsx` |
| A-18 | In a sent month the Flex card and the grid show +2.96 in the example. Red first (+26.64). An unsent month is unchanged. | `useSkema` and `BalanceSummary` tests |
| A-19 | A leaver whose last day is Friday 13 March: the sent month shows no debt for 16 to 31 March. | `useSkema` test; month-read regression test |
| A-20 | A returned or reopened month gives no stored days to any reader. | Month-read regression test |
| A-21 | HR's list shows the dates when the answer has the server's real body, `message` included. Red first. | `FollowUpLists.leaverActions.test.tsx` |
| A-22 | **[QUESTION 1 (a)]** A blank weekday after today refuses also when acknowledged. Today and earlier can be accepted. | `SendCheckCalendarTests` with a fixed clock |
| A-23 | **[QUESTION 2 (a)]** The leader sees the mark and the dates only for a sent month. They go when it is returned or reopened. | Team overview regression test; `TeamOversigt` test |

**B. Projects**

| # | Criterion | Test |
|---|---|---|
| B-1 | The list and the employee's default order follow the code, also when `sort_order` disagrees. Red first. | `SkemaRowPreferencesFallbackRegressionTests` (three tests assert the old order); new repository test |
| B-2 | An employee's own order is kept. | `SkemaRowPreferencesMonthGetTests` |
| B-3 | A global administrator creating on a ministry gets 400 and nothing is stored. A local administrator without access gets 403. | `ProjectOrgBindingTests` |
| B-4 | A rename changes the name and leaves `sort_order` alone, also when the body still sends `sortOrder`. | The six assertions listed in B |
| B-5 | Create, rename and deactivate each give one event and one audit row, in the project's organisation, with names before and after. No change gives none. | New regression test |
| B-6 | If the audit row cannot be written, the project is not changed. | New regression test with an injected fault |
| B-7 | Rename or deactivate with a project id from another organisation answers the same 404 as an unknown id, and records nothing. | `ProjectOrgBindingTests` |
| B-8 | A used code answers 409, also when the project is deactivated. | New regression test |
| B-9 | `demo_admin` gets nothing preselected and sees no ministry. A person in STYX1 gets STYX1. A project created with STYX2 chosen is sent to STYX2. | `ProjectManagement.test.tsx` |
| B-10 | Switching organisation closes open forms. Search, sorting, empty, error and 403 states work. No request body has `sortOrder`. | `ProjectManagement.test.tsx`, `projectsConfigTypedWire.test.ts` |

**C. Audit trail**

| # | Criterion | Test |
|---|---|---|
| C-1 | Each write in the first three rows of C1's table gives an audit row at once, with the actor's organisation, without a restart. Red first. | `ReportingLineWriteLifecycleTests`, `AdminVikarOnBehalfTests`, a new one for create and transfer |
| C-2 | A bulk import of three people gives a row for each of them, plus the summary row. | `ReportingLineWriteLifecycleTests` |
| C-3 | A restart adds no duplicate rows. | Backfill regression test |
| C-4 | The guard test fails when one place is put back to a plain queue call, and when an audit id is thrown away. | New architecture unit test, both shown red once |
| C-5 | **Who may see the new rows.** For each new family (projects, reporting lines, payroll) the row is hidden from HR in another organisation, and from a person who is HR in A and leader in B when the row belongs to B. | New audit endpoint tests, one per family |
| C-6 | The catalogue agrees with the code, and the two "not shown" events are in neither the table nor the audit page. | `PhaseE/AuditProjectionParityTests`, `AuditProjectionVisibilityTests` |
| C-7 | The first and last instant of the range are included, the instants just outside are not. Also on 29 March and 25 October 2026, and with only "from" or only "to". Red first. | New audit endpoint test; `CopenhagenBusinessDateTests` |
| C-8 | The calendar and HR's follow-up list answer as before with the shared function. | `CalendarServerDayTests`, `HrFollowUpApprovalEndpointTests` |
| C-9 | "31-12-2026", "abc" and from after to answer 400, and the page shows it. | Audit endpoint test; new `AuditLogView` test |
| C-10 | In the real Backend, Payroll, Orchestrator and External hosts, a request that crashes leaves one "failure" line without the error's message, and the caller gets the same answer as before. Red first. | Host tests |
| C-11 | A crash after the answer has started leaves a line with the status that was sent. A failed log write does not change the answer. | Host tests |
| C-12 | A request the client gave up is logged as "cancelled". | Host test |
| C-13 | A normal and a refused request to Orchestrator and External each leave one line. | Host tests |
| C-14 | A payroll request with a wrong `OrgId`, from an actor in a third organisation, gives an audit row in the employee's real organisation with the actor's own, on both routes. Red first. | `Payroll/PayrollExportRecordTests`, `RetroactiveCorrectionManifestTests` |
| C-15 | A transfer during a payroll run waits, and the audit row has the organisation from before it. A run after the transfer has the new one. | `Concurrency/PayInputsLockRaceTests` |

**Gates:** build, CA2100, OpenAPI drift, vitest, tsc, lint, typecheck:e2e, `check_docs`, touched regression classes in CI.

## Risks & Conflicts

| Risk | What we do |
|---|---|
| The warning becomes a habit, and forgotten sick days slip through | It names dates and hours, and mentions sickness and vacation. The leader's mark is the second check (question 2). |
| The page and payroll disagree on the hours | A-11 and A-18 tie both to the same example |
| Many tests assert today's 422 | They stay, because the first answer is still 422. They get a twin with the acknowledgement. |
| A send now needs the configuration for every blank day, so a fault there stops it | Nothing is stored and the person can try again (A-12) |
| People paid by a yearly norm: how a blank day should count is an open expert question (ADR-043 item 21) | The figure shown is payroll's own. The question stays open. |
| Logging in two more services | A failed log line never stops a request (C-11) |

**Invariants.** No conflict found. Auditability is strengthened. Part A changes neither pay nor flex calculation. ADR-028 (lines 71-72) says the coverage and allocation checks "must both pass"; the Orchestrator amends that sentence.

## Not in this sprint

- The other options for blank days, and a stored pattern of working weekdays (declined by the owner).
- What a sick day on a long day is credited, and a public holiday on a fixed day off (ADR-043 item 20).
- Dropping the `sort_order` column, and removing the ministries' projects from the demo data.
- Any change to who may manage projects.
- A screen for the access log, an access log in the Rule Engine, and crashes before the log is reached.
- Re-checking sent months when a closure day changes later (`QUAL-BF-017`).

## Still not settled

- That the server ignores an unknown `sortOrder` field. I found no setting that refuses it, but it was read, not run. B-4 proves it.
- How the access log behaves on a crash in each real host. C-10 to C-12 prove it.
- An old time entry with hours but no project would count as blank here, while payroll may count its hours. I found no route that creates one today: the month page always sets the project (SE:3369).

## Rulings that do not hold

**Ruling 23, in part.** It says that under option (b) of question 2 the leader does not see the accepted days at all. The leader's opened month is drawn by the same grid and the same read as the employee's (`ManagerSkemaGrid.tsx:38`, `:134-147`). When that read serves the stored days (ruling 6), the leader sees −5.92 on each blank Friday and a total of +2.96, also under (b). There is just no mark and no explanation.

Hiding the days from leaders would leave their total at +26.64 while payroll records +2.96, so I do not propose it. The draft gives every reader the right figures, and (b) means "no mark". The owner's choice is the same. **The Orchestrator is asked to confirm this reading.**

The other rulings hold. Two were made more exact:
- **Ruling 7** is extended to a paid day off with no office hours set up, because payroll refuses that month too.
- **Ruling 17** needs no new lock (C4).

## Readiness: NEEDS CLARIFICATION

Questions 1 and 2 are open. Each changes one marked place, so all tasks except A4 can be planned now.

## Revision history

- **r2, 2026-12-23.** Carries the 23 rulings of `step4-c1.md` and the four of `refinement-r1.md`. Part A: payroll's own figure per day, the server's list as the record, per-date answers, stored days in the sent month. The cut order is gone. New criteria for races, rollback, denial, clock changes and real hosts. r1's open points were settled from the code.
- **r1, 2026-12-23.** First version.
