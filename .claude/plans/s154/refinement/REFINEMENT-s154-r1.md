# Refinement: S154, the send warning, the project page and a complete audit trail (r1)

Date: 2026-12-23. Drafted by the Planning Drafter for the Orchestrator. Code cited at `600569b2` (branch `s153-payroll-delivery`). Nothing was built, tested or run: every statement about the code is confirmed by reading only. What was read but not settled is listed in "Not settled".

Short names: **AE** = `ApprovalEndpoints.cs`, **RLE** = `ReportingLineEndpoints.cs`, **ADM** = `AdminEndpoints.cs`, **PE** = `ProjectEndpoints.cs`, all in `src/Backend/StatsTid.Backend.Api/Endpoints/`. **APR** = `src/Infrastructure/StatsTid.Infrastructure/ApprovalPeriodRepository.cs`. **PP** = `src/Integrations/StatsTid.Integrations.Payroll/Program.cs`. **PES** and **RCS** = `PayrollExportService.cs` and `RetroactiveCorrectionService.cs` in that project's `Services/`. Regression tests are in `tests/StatsTid.Tests.Regression/`.

## Summary

**What goes wrong today**
- A part-timer who is always off on Fridays cannot send a month honestly. Every weekday needs hours or an absence.
- A global administrator opens the project page and works on a ministry where nobody is employed, without being told.
- Some changes never reach the audit page when they are made, or at all: who reports to whom, and every project change. The page's date filter drops the last day. A request that crashes leaves no line in the access log.

**What is true afterwards**
- The person sees the blank days and what they cost in flex, and can send anyway. What they accepted is recorded.
- The administrator chooses the organisation, and each project change is recorded with who, when, before and after.
- The audit page shows every reporting-line change at once, and whole Danish days.

**Size: one sprint.** A is M, B is M to L, C is M. The parts share few files.

**The most important finding.** Payroll already subtracts a blank weekday from flex, but the month page leaves it out of its total. Today that hardly matters, because such a month cannot be sent. If only the block were removed, the person would see +26.64 hours and payroll would record +2.96. The display must change in the same sprint (section A3).

**Two questions for the owner:** may someone accept blank days that have not happened yet, and does the leader see the accepted days.

## What You Asked For

| Part | Finding | In plain words |
|---|---|---|
| A | QUAL-335 | A blank weekday warns instead of blocking. Owner ruled option B. |
| B | QUAL-336, QUAL-283 | The project page: choose the organisation, code order, no projects on a ministry, changes audited. Owner ruled each point. |
| C | QUAL-315 | Reporting-line changes are missing from the audit page when saved. |
| C | QUAL-316 | The audit page's date filter drops the last day and ignores a date it cannot read. |
| C | SEC-080 | A crashed request leaves no line in the access log, and some services log no requests. |
| C | SEC-048 | Payroll's audit rows take the organisation from the caller's request. |

## What You Actually Need

**A: a warning that tells the truth.** The old rule protected against a forgotten sick or vacation day. The warning takes over that job, so it must say what a blank day costs. "Send anyway?" alone is not enough.

**B: the right organisation, and a trace.** The picker solves the wrong-organisation problem. The trace matters because deactivating a project removes it from every employee's choices.

**C: one promise.** If something is changed, the audit page shows it at once. There are two logs, and they are easy to confuse:
- `audit_projection` is what the audit page shows: business changes, one row per event.
- `audit_log` is the access log: one line per request. No screen shows it. SEC-080 is about this one.

### What no longer holds in the findings

| Claim | What the code shows |
|---|---|
| QUAL-335: "a blank day has 0 worked and 0 allocated hours, so it never fails the allocation gate" | Not true of every day the check names. The check looks at project hours and absences only (AE:2753-2759), not clock times. A day with clock times and no project hours is listed as missing today, and would then fail the allocation gate. The test at `Outbox/AllocationPredicateCharacterizationTests.cs:391-415` shows it. Section A1 solves this. |
| QUAL-335: line numbers | Coverage step AE:2669-2782 (was 2588-2701). Employment-period refusal AE:2737-2745 (was 2647-2664). Allocation gate from AE:2784 (was 2703). `WithoutCustomCoveredDaysAsync` AE:2323, called at AE:2768 (was 2242, 2687). Roster comment AE:1549-1555 (was 1478-1484). `useSkema.ts:129-134` and `:218-239`; `SkemaPage.tsx:173-176`. |
| QUAL-335: the census | Misses HR's send button (`FollowUpLists.tsx:263-276`) and two test files: `SendCheckClosureDayTests.cs`, `SendCommandNoWriteTests.cs`. |
| QUAL-336: where things are | `ConfigManagement.tsx` is in `frontend/src/pages/config/`; `StructuralModels.cs` is in `tools/StatsTid.DemoSeed/Model/`. The `SkemaEndpoints.cs` comments are at :415-421 and :517-523. |
| QUAL-336: "no screen reads `sortOrder`" | The name is now used for the person's own row order (`SkemaPage.tsx:1718`, `:1726`, `:1893`; `SkemaGrid.tsx:261`, `:269`). The uses I read are not the organisation's sort order, so the ruling stands. |
| QUAL-315: "write no audit row" | Imprecise. `reporting_line_audit` rows are written (for example RLE:212-226). The `audit_projection` row is missing. |
| QUAL-315: "stand-in changes do write theirs" | Not when the manager is transferred: ADM:2808 queues `ManagerVikarEnded` without an audit row. |
| QUAL-315: the list of places | Two more: ADM:1508 (a new user's first line) and ADM:2784 (lines closed by a transfer). |
| QUAL-315: "have the outbox publisher write it" (second suggested fix) | ADR-026 rejected that design. The first suggestion, the same transaction, is the pattern. |
| QUAL-316: line numbers | The dates are parsed at `AuditEndpoints.cs:41-42`, not 43-44. |
| SEC-080: "two services" | Three: Orchestrator, External and the Rule Engine. Payroll registers the log at PP:241, not 238. |
| SEC-048: the routes | `/export` and `/export-period` were retired in S147. Two remain: `/calculate-and-export` (PP:259) and `/recalculate` (PP:619). |
| SEC-048: only the target organisation | The actor's organisation is also taken from the request, on both routes (PES:398-403, RCS:551-556). |

All other claims in the rows and the two documents held where I checked them. QUAL-283 holds in full. The open point in QUAL-315, whether a restart fills the gap, is confirmed by reading: `AuditProjectionBackfillService` runs at each Backend start (Backend `Program.cs:641`). Its rows lack the actor's organisation.

## Proposed Approach

### A. A blank weekday warns (QUAL-335)

#### A1. What counts as blank, and the order of the checks

**A blank weekday has nothing on it:** no project hours, no absence, no clock times, and no closure day or paid day off that covers it. The list is otherwise worked out as today.

A day with clock times but no project hours leaves the blank list. The allocation check refuses it, which is also the more useful message.

**The hard refusals run first:** employment period, unreadable clock times (AE:2797-2802), allocation. The warning comes last. Otherwise someone accepts four blank days and is then refused for another reason.

#### A2. How "send anyway" reaches the server

1. A send without acknowledgement still answers 422 with today's body, plus `kind: "coverage"` and the flex hours the blank days cost.
2. The page shows the days and asks.
3. The page sends again with `acknowledgedBlankDays`: the dates it showed.
4. The server works the list out again under the employee's lock. If a blank day is not among the acknowledged dates, it answers 422 with the new list. Acknowledged days that have since been filled are ignored.

An old client can therefore not skip the warning by accident. Both send routes take the new field: `/api/approval/send` (AE:300, body AE:3010) and `/employee-approve` (AE:1874), which has no body today and gets an optional one.

#### A3. What a blank day costs, and what the page hides today

Example: March 2026, 22 weekdays, no public holidays. The person works 0.8 of full time, Monday to Thursday, 7.40 hours a day. Norm per weekday is 37 × 0.8 ÷ 5 = 5.92, so the month's norm is 22 × 5.92 = 130.24 (`DayNorm.cs:46-47`, `MonthNorm.cs:39-40`). They are on the flex scheme.

| The month | Worked | Credited | Payroll's flex | "Denne måned" on the page |
|---|---|---|---|---|
| 18 days worked, 4 Fridays blank | 133.20 | 0 | **+2.96** | **+26.64** |
| One Wednesday sick, not registered | 125.80 | 0 | **−4.44** | +25.16 |
| The same Wednesday, registered as sick | 125.80 | 5.92 | **+1.48** | +25.16 |

- Payroll counts each blank weekday as 0 hours minus the norm (`MonthlyTimelineCore.cs:352-424`). No pay line is made for the day.
- The four Fridays cost 23.68 hours, and the longer Mondays to Thursdays win back 26.64. The result is right for a fixed day off.
- **Forgetting to register the sick day costs 5.92 hours of flex.** The page shows the same figure in both cases, so the person cannot see the mistake. A forgotten vacation day also leaves the vacation balance wrong.
- The page leaves blank days out on purpose (`useSkema.ts:1405`, `:1503-1512`). Closure days already count.

**Proposed.** The dialog names the hours. When the month has been sent, each blank weekday shows minus its norm in the difference row and counts in the grid's total and the Flex card. Before sending, the page stays as today, so days still ahead do not look like debt.

**Suggested text** (final wording: UX):
> Du har ikke registreret noget på fre 6., fre 13., fre 20. og fre 27. Dagene tæller som 0 timer og trækker 23,7 timer fra din flex. Var du syg eller på ferie, så registrér det først. Send alligevel?

The flex sentence is left out for days off the flex scheme, where a blank day changes no flex (`MonthlyTimelineCore.cs:176-178`), and when the norm cannot be worked out.

#### A4. Every place that relies on the rule

| Place | Today | After |
|---|---|---|
| The employee's send (`SkemaPage.tsx:1940-2017`) | Error with the dates | Dialog; "Send alligevel" or "Tilbage" |
| HR's send for a leaver (`FollowUpLists.tsx:263-276`) | Error **without** the dates: the text returns `message` first (`:200`), and the real answer always has one. The test uses a body without it and stays green. | The same dialog, worded for sending on another's behalf; the dates always shown |
| Approve (AE:350-700) | Never checks blank days | Unchanged |
| The leader's list and month detail | Hours against norm; a warning mark for allocation only. Nothing names blank days. | Question 2. The comment at AE:1549-1555 is corrected in any case. |
| HR's follow-up lists (`HrFollowUpApprovalReadRepository.cs`) | Status and deadline only | Unchanged. Fewer months should end up late. |
| Payroll export (PP:259 onward) | No blank-day check | Unchanged |
| Flex and monthly norm (ADR-043 D1) | A blank weekday is minus its norm | Unchanged |
| A leaver's last month | The balance closes at the exit; a deficit is recorded, never deducted (`FlexBalanceRule.cs:214-224`) | Unchanged, but blank days change that figure. HR's dialog says so. |
| Year overview (`BalanceEndpoints.cs:904-922`) | Worked minus norm for the whole month, so blank days already count | Unchanged |
| Rest-time check | Reads only days with work (`ComplianceEndpoints.cs:451-456`) | Unchanged |
| Demo loader (`DemoLoader.cs:757-779`) and the E2E approval journey | Fill every weekday | Unchanged |

A wholly blank month also only warns: a full-timer's March would cost 162.80 hours. The owner saw and declined the variant that blocks empty weeks.

#### A5. What is recorded

The accepted days go into the same transaction as the send, in three places:
- an added optional field on the event `PeriodEmployeeApproved`, so old events still read;
- the audit row's details, through `PeriodEmployeeApprovedAuditMapper`;
- the `approval_audit` comment (APR:2100-2121).

If the leader is to see them (question 2), `approval_periods` also gets `blank_weekdays DATE[] NOT NULL DEFAULT '{}'`. It is written in `StampSendAsync` (APR:2054), replaced at each send and emptied when the month returns to draft (APR:1930). It arrives by reseed.

### B. The project page (QUAL-336 with QUAL-283)

**As ruled by the owner:**
- A picker of organisations, labelled "Navn (ID)". The person's own is preselected if it is in the list, or the only entry if there is one. Otherwise: "Vælg en organisation for at se dens projekter."
- Projects in code order, plain character order everywhere. "Sortering" is gone. An employee's own arrangement is kept.
- Creating a project on something that is not an organisation answers 400, after the access check, and stores nothing.
- Create, rename and deactivate are audited.

**Server**
- `GetByOrgAsync` (`ProjectRepository.cs:15-23`) and the order without own arrangement (`:111`) sort by code.
- The 400 goes after the access check in `POST` (PE:53-55), copied from ADM:910-911. Rename and deactivate keep working on old ministry projects, so they can be tidied up.
- Three new events: `ProjectCreated`, `ProjectRenamed`, `ProjectDeactivated`. The pattern is ADR-018 D3 and ADR-026 D2: change, event and audit row in one transaction, through `EnqueueAndReturnIdAsync`, a mapper and `AuditProjectionRepository.InsertAsync`. ADM:382 is a sibling to copy.
- The audit row is visible to the project's organisation. The resource is the project id. Details: code, name before and after.
- The old row is read with `FOR UPDATE` in the same transaction. Nothing is recorded when nothing changed: the same name, or a project already inactive.
- The comments at `init.sql:1339-1353` and in `StructuralModels.cs:89-92` are updated.

**Page** (`ProjectManagement.tsx`, `useProjects.ts`)
- The list comes from `GET /api/admin/organizations` (ADM:64-97) through `useOrganizations`, filtered to organisations.
- The card's title names the organisation. Changing organisation closes open forms.
- Loading, error with retry, and empty states. Search on code or name. Sortable headers with `aria-sort`.
- "Deaktiveret" instead of "Slettet"; æ, ø and å on this page. Codes are compared with `<`, never `localeCompare`.
- 403 on a write: "Du har ikke adgang til at ændre projekter i denne organisation."

**One addition, told:** a code that is already used, also by a deactivated project, crashes with a 500 today (`UNIQUE (org_id, project_code)`, `init.sql:1254-1264`). It becomes 409 with a Danish text. The finding lists it as backlog; the create path is being rewritten anyway.

### C. A complete audit trail

#### C1. Reporting lines (QUAL-315)

**Writes without an audit row:**

| Where | What |
|---|---|
| RLE:244, :263, :467, :766, :785, :930, :1271, :1624, :1638, :1665, :1693 | Assigning, replacing, removing and bulk-importing lines |
| ADM:1508 | A new user's first line |
| ADM:2784, :2808 | Lines closed, and a stand-in ended, by a transfer |
| ADM:2616; `EmploymentEndDateLifecycleWriter.cs:201`; `SettlementCloseService.cs:574` | `ReportingLineManagerDeactivated`: no mapper, so never on the page |
| AE:665, :925 | `FallbackTraversalWarning`: no mapper, so never on the page |
| PE:41, :117, :147 | Projects (part B) |

- The first three rows switch to `EnqueueAndReturnIdAsync` and write the audit row in the same transaction. The mappers exist (Backend `Program.cs:354-368`).
- The bulk import records one event with only a count (RLE:1261-1270), so the page cannot say who was moved. It also gets one event and one audit row per moved person.
- The two events without a mapper need a decision from the Orchestrator (last section).
- **A guard test** fails when an event type that has a mapper is queued without its audit row. The startup seeders are the only exceptions, listed by name.
- `docs/operations/audit-projection-catalog.md` has no rows for reporting-line events. The Orchestrator adds them, and the three project events.

#### C2. The date filter (QUAL-316)

- Dates must be `yyyy-MM-dd`. Anything else answers 400, and so does a "from" after the "to". The precedent is `SettlementReversalEndpoints.cs:316-325`.
- The range runs from the start of the first day to the start of the day after the last, in Danish time (`CopenhagenBusinessDate.Zone`), end excluded. Today the first day is not a Danish day either.
- `CopenhagenBusinessDate` has no "start of day" function, so one is added there. It must be right on the two days a year the clock changes.
- `AuditLogView.tsx` shows the 400 as a readable error. It is the only caller I found.

#### C3. The access log (SEC-080): fits here, no decision needed

- The log line is written after `await _next(context)` (`AuditLoggingMiddleware.cs:38`), so a crash skips it. New: on a crash, write a line with result "failure", status 500 (or the status already sent) and the error's type name, never its message. Then let the error continue unchanged.
- The Orchestrator and External services get the access log and the log of refused requests. That also closes what remains of SEC-038.
- **The Rule Engine stays out.** It has no database and must stay pure (ADR-002).

#### C4. Payroll's audit organisation (SEC-048): fits here, no decision needed

- The target organisation is read from the employee's own record, in the same transaction. That is what the catalogue already promises (lines 118-119).
- The actor's organisation comes from the login, not the request.
- Changed: PP:521, PES:398-403, RCS:354-356 and RCS:551-556. S153 has just rewritten these files, so S153 must be merged first.

### Tasks, order and overlaps

| Task | What | Role | Size | After |
|---|---|---|---|---|
| A1 | Send: warning, acknowledgement, record, stored days | backend-infrastructure | M | |
| A2 | Month page: dialog, and blank days in the sent month's flex | ux | M | A1 |
| A3 | HR's dialog; the leader's view (question 2) | ux | S | A1 |
| B1 | Projects: order, 400, 409, events, transaction | backend-infrastructure | M | |
| B2 | Project page | ux | M | B1's contract |
| C1 | Reporting-line and user audit rows, guard test | backend-infrastructure | M | |
| C2 | Date filter, server and page | backend-infrastructure, ux | S | |
| C3 | Access log | backend-infrastructure | S | |
| C4 | Payroll audit organisation | payroll-integration | S | S153 merged |

Tests are written before the code in each task. **Wave 1:** A1, B1, C2, C3, C4. **Wave 2:** A2, A3, B2, C1. C1 waits because it shares files with B1.

| Shared file | Tasks |
|---|---|
| Backend `Program.cs`, `EventSerializer` | B1, C1 |
| `docker/postgres/init.sql` | A1 (column), B1 (comments) |
| `docs/api/openapi.json`, `frontend/src/lib/api-types.ts` | A1, B1, C2. Regenerated by the Orchestrator, never merged by hand. |
| `AE` | A1; C1 only if `FallbackTraversalWarning` gets a mapper |
| Audit catalogue, registers, `db-schema.md` | Orchestrator only |

**If time runs short, cut in this order:** C3 for the two services, then the bulk import's per-person rows, then C4. Never cut A5 (the record) or the flex display in A2.

## Open Questions (decisions only you can make)

### 1. May someone accept blank days that have not happened yet?

**Background.** Nothing checks that a month is over before it is sent. I found no such check in the send (AE:2433-2782) or on the button (`SkemaPage.tsx:2325-2368`). The blank-day rule has worked as one by accident: on 3 December most weekdays are still blank, so the month cannot be sent. With a plain warning, one click sends all of December on the 3rd. The month is then locked, and those days count as 0 hours unless someone reopens it. Your ruling was about days off; it did not mention days ahead.

| Option | Good | Bad |
|---|---|---|
| (a) Blank days that have passed, and today, warn. Blank days still ahead block as now. | Keeps the protection. A month filled in ahead, for example with vacation, can still be sent early. | Someone off on Friday the 31st cannot send until that Friday. |
| (b) All blank days warn. Days ahead are named separately. | One rule. Send whenever you like. | A month can be sent and paid with weeks missing, on one click. |

**Recommendation: (a).** The cost is a wait of a day or so at month end. Option (b) can lead to a wrong flex balance and a payroll correction. The two differ by one condition in A1 and one text in A2.

### 2. Does the leader see which blank days were accepted?

**Background.** The leader approves the month. Today they could trust that every weekday had something on it. After this change they cannot, and nothing tells them. The leader often knows whether "Friday" is a fixed day off or a forgotten sick day.

| Option | Good | Bad |
|---|---|---|
| (a) A small mark in the list, and the dates in the month's detail | The leader can ask before approving. No extra click. | One new column and some screen work. A part-timer's mark returns every month. |
| (b) Only on the audit page | Least to build | The leader approves without knowing. |
| (c) As (a), plus a confirmation when approving | Hardest to overlook | An extra click every month for every part-timer, soon clicked without reading. |

**Recommendation: (a).** Choosing (b) removes the column and half of A3.

## Assumptions (correct me if wrong)

1. HR may accept blank days for a leaver, with the same warning. The record shows HR as the one who accepted.
2. No reason is asked for. One click, as ruled.
3. A returned or reopened month warns again at the next send.
4. Project changes are visible to those who can see that organisation's audit rows.
5. Projects get no version token. QUAL-283 mentions its absence; the owner's document says no schema change. The last rename wins, and both are recorded.
6. Projects already on a ministry stay until the demo data is changed. The `sort_order` column stays, unused.
7. The database is reseeded, never migrated. Audit rows are not repaired backwards.
8. An audit row's organisation is where the employee belongs when the row is written, not in the month concerned.

## Acceptance Criteria (checklist)

"Red first" means shown to fail on the base commit.

**A. Send**

| # | Criterion | Test |
|---|---|---|
| A-1 | A month with four blank Fridays, sent without acknowledgement, answers 422 with `kind: "coverage"`, exactly the four dates and the flex hours. Nothing is stored. | `Approval/SendCheckCalendarTests`, `SendCommandNoWriteTests` |
| A-2 | The same month with the four dates acknowledged is sent, on both routes. Red first. | `SendCommandBehaviourTests` |
| A-3 | If a fifth day has become blank, the answer is 422 naming all five. An acknowledged day since filled does not matter. | `SendCommandBehaviourTests` |
| A-4 | Clock times without project hours: refused by the allocation check, with or without acknowledgement. | `AllocationPredicateCharacterizationTests` :391, turned round |
| A-5 | A month with both an allocation fault and blank days is refused for the allocation first. | `AllocationGateTests` |
| A-6 | A month outside employment is refused also with an acknowledgement. | `SendCommandTerminatedSubjectTests` |
| A-7 | Whole closure days and covering paid days off are never listed. A part closure day is. | `SendCheckClosureDayTests` |
| A-8 | The event, the audit row and `approval_audit` hold the accepted dates. An event stored without the field still reads. | New regression test; event round-trip unit test |
| A-9 | The hours in the 422 equal what payroll subtracts for those days: 23.68 in the example, with payroll's month at +2.96. | New regression test against `calculate-and-export` |
| A-10 | The dialog names dates and hours. "Tilbage" sends nothing. "Send alligevel" sends the shown dates. No flex sentence for a person off the scheme. | `SkemaPage.test.tsx` |
| A-11 | In a sent month the Flex card and the grid show +2.96 in the example. Red first (+26.64). An unsent month is unchanged. | `useSkema` and `BalanceSummary` tests |
| A-12 | HR's list shows the dates when the answer has the server's real body, `message` included. Red first. | `FollowUpLists.leaverActions.test.tsx` |
| A-13 | Question 1 (a): a blank weekday after today refuses also when acknowledged; today and earlier can be accepted. | `SendCheckCalendarTests` with a fixed clock |
| A-14 | Question 2 (a): the leader sees the mark and dates only for a month that has been sent. They go when it is reopened. | Team overview regression test; `TeamOversigt` test |

**B. Projects**

| # | Criterion | Test |
|---|---|---|
| B-1 | The list and the employee's default order follow the code, also when `sort_order` disagrees. Red first. Codes of letters only, equal length. | `SkemaRowPreferencesFallbackRegressionTests` with new data; new repository test |
| B-2 | An employee's own order is kept. | `SkemaRowPreferencesMonthGetTests` |
| B-3 | A global administrator creating on MIN01 gets 400 and nothing is stored. A local administrator of an organisation gets 403. | `ProjectOrgBindingTests` |
| B-4 | Create, rename and deactivate each give one event and one audit row, in the project's organisation, with names before and after. No change gives none. | New regression test |
| B-5 | If the audit row cannot be written, the project is not changed. | New regression test with an injected fault |
| B-6 | A used code answers 409, also when the project is deactivated. | New regression test |
| B-7 | `demo_admin` gets nothing preselected and sees no ministry. A person in STYX1 gets STYX1. A project created with STYX2 chosen is sent to STYX2. | `ProjectManagement` test |
| B-8 | Switching organisation closes open forms. Search, sorting, empty, error and 403 states work. No request body has `sortOrder`. | `ProjectManagement` test |

**C. Audit trail**

| # | Criterion | Test |
|---|---|---|
| C-1 | Each write in the first three rows of the table in C1 gives an `audit_projection` row at once, with the actor's organisation, without a restart. Red first. | `ReportingLineWriteLifecycleTests`, `AdminVikarOnBehalfTests`, a new one for create and transfer |
| C-2 | A bulk import of three people gives a row for each of them, plus the summary row. | `ReportingLineWriteLifecycleTests` |
| C-3 | A restart adds no duplicate rows. | Backfill regression test |
| C-4 | The guard test fails when one place is put back to plain `EnqueueAsync`. | New architecture unit test, shown red once |
| C-5 | An event at 23:59 Danish time on the last day is included, one at 00:00 the next day is not. Also on 29 March and 25 October 2026. Red first. | New audit endpoint test |
| C-6 | "31-12-2026", "abc" and from after to answer 400, and the page shows it. | Audit endpoint test; `AuditLogView` test |
| C-7 | A route that throws leaves one `audit_log` line with "failure", and the caller gets the same answer as before. The line does not hold the error's message. Red first. | New middleware test |
| C-8 | A normal and a refused request to Orchestrator and External each leave one line. | Host tests for both services |
| C-9 | A payroll request with a wrong `OrgId` gives an audit row in the employee's real organisation, with the actor's own, on both routes. Red first. | `Payroll/PayrollExportRecordTests`, `RetroactiveCorrectionManifestTests` |

**Gates:** build, CA2100, OpenAPI drift, vitest, tsc, lint, typecheck:e2e, `check_docs`, touched regression classes in CI.

## Risks & Conflicts

| Risk | What we do |
|---|---|
| The warning becomes a habit, and forgotten sick days slip through | It names dates and hours, and mentions sickness and vacation. The leader's mark is the second check (question 2). |
| The page and payroll disagree on the hours | A-9 and A-11 tie both to the same example. |
| Many tests assert today's 422 | Those for the refusal stay, because the first answer is still 422. They get a twin with the acknowledgement. |
| A weekday without an employment record can now be accepted, and payroll stops the month later | The dialog leaves out the hours. Payroll still refuses, as it does for any missing record. |
| People paid by a yearly norm: how a blank day should count is an open expert question (ADR-043 item 21) | The figure shown is payroll's own. The question stays open. |
| More audit rows from large bulk imports | One row per moved person, in one transaction. |
| Logging in two more services | A failed log line never stops a request (`AuditLoggingMiddleware.cs:61-65`). |
| C4 touches payroll files S153 rewrote | Starts after S153 is merged. |

**Invariants.** No conflict found. Auditability is strengthened. A5 and B follow ADR-018 and ADR-026. Part A changes neither pay nor flex calculation. ADR-028 (lines 71-72) says the coverage and allocation checks "must both pass"; the Orchestrator amends that sentence.

## Not in this sprint

- Options A, C, D and B+D for blank days, and a stored pattern of working weekdays (declined by the owner).
- What a sick day on a long day is credited, and a public holiday on a fixed day off (ADR-043 item 20).
- Dropping `sort_order` and removing the ministries' projects from the demo data.
- Any change to roles or who may manage projects.
- A screen for the access log. An access log in the Rule Engine. Crashes before the log is reached, for example during login checks.
- Re-checking months already sent when a closure day changes later (`QUAL-BF-017`).

## Not settled

- Whether the audit page's own tests or the catalogue check react to the new catalogue rows.
- Whether the API refuses an unknown `sortOrder` field, or ignores it. The page stops sending it either way.
- Whether some screen orders the organisation's project list by `sortOrder`. I found none in the uses I read.
- Which organisation `SettlementExportEmitter` files its audit rows under. C4's builder checks it.
- What the balance summary's worked-hours figure tells a person with blank days. It sums project hours (`BalanceEndpoints.cs:206`); how the page presents it was not checked.

## Needs a ruling from the Orchestrator

1. **The two events without a mapper.** My lean: `ReportingLineManagerDeactivated` and `FallbackTraversalWarning` are listed in the catalogue as "not shown", with the reason. The first follows from a deactivation that is itself audited; the second is a warning, not a change. But ADR-027 (line 70) calls the second "auditable", so leaving it out needs a sentence there.
2. **Bulk import per person** goes beyond QUAL-315's text. My lean: include it. Without it the page still cannot say who was moved.
3. **409 for a used project code** was backlog in the finding. My lean: include it.

## Readiness: NEEDS CLARIFICATION

Questions 1 and 2 decide parts of A1, A2 and A3. B and C can be planned now.

To go deeper, consider: a UX pass on the dialog texts, and a check of the hours in A-9 with the Rule Engine role.

## Revision history

- **r1, 2026-12-23.** First version.
