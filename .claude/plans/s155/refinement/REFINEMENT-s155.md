# Refinement: Sprint 155, true figures, true approvals and three closed access gaps

*Draft 1, 2026-12-24, by the Planning Drafter for the Orchestrator. Code cited at `c50530d1`, S154's close. Nothing was built, tested or run: every "today" below comes from reading the code.*

| Short name | File |
|---|---|
| AE, BE, SE, RLE, OE | `ApprovalEndpoints.cs`, `BalanceEndpoints.cs`, `SkemaEndpoints.cs`, `ReportingLineEndpoints.cs`, `OvertimeEndpoints.cs`, all in `src/Backend/StatsTid.Backend.Api/Endpoints/` |
| VSE, SRE, TPE | `VacationSettlementEndpoints.cs`, `SettlementReversalEndpoints.cs`, `TerminationPayoutRequestEndpoints.cs`, same folder |
| SP, US | `frontend/src/pages/SkemaPage.tsx`, `frontend/src/hooks/useSkema.ts` |
| TO, FL | `frontend/src/pages/approval/TeamOversigt.tsx`, `frontend/src/pages/admin/opfoelgning/FollowUpLists.tsx` |

## What You Asked For

Screens and approvals that say and do what is true, and three small access gaps closed.

## What You Actually Need

| Finding | Verdict | What the person meets today |
|---|---|---|
| QUAL-317 | Confirmed, and wider | 15 days of vacation show as about −111 hours in the yearly overview. The current month is also charged for days that have not come yet |
| QUAL-318 | Confirmed, one detail wrong | Hours can be saved on a project that does not exist. They count, and the employee cannot clear them on screen |
| QUAL-319a | Confirmed | A leader presses "Genåbn" on their own sent month and is refused |
| QUAL-319b | Confirmed | Overtime for one single day cannot be pre-approved |
| QUAL-319c | Confirmed, two screens | A month can be rejected with no reason. The dialogs even say "valgfri" (optional) |
| QUAL-319d | Confirmed | When HR lets vacation lapse, the audit trail names the employee's organisation as HR's own |
| QUAL-321 | Confirmed | With two top managers in an organisation, nobody's approver can be removed, and the message gives a false reason |
| QUAL-330 | Partly: four of five parts | Old balances and warnings after a save, "lederfrist 10. marts" when the deadline is 5 April, and an error that does not say which hours were put back. **The month is no longer sent after a refused save** |
| QUAL-BF-027 | Confirmed | "Godkender…" can stay for as long as a read hangs. Fits naturally with QUAL-330 |
| QUAL-358 | Waits for the owner | The leader is not told that a month was sent with blank days |
| SEC-081 | Confirmed; no open route found | Nothing today. A future route that forgets its access rule would be open to everyone |
| SEC-083 | Confirmed | HR can appoint an acting manager, which only an administrator may do |
| SEC-065 | Confirmed, wider | An HR user can reverse, decide or reconcile their own vacation settlement |

**Corrections a builder needs**

| The register says | The code shows |
|---|---|
| 317: `BE:887-904` | The difference is at BE:908-922. The month loop starts at BE:890 |
| 318: "no screen row shows them" | The hours are in the totals, and Skema says "N skjulte rækker har timer". The row itself is hidden because the person never chose it. A leader's grid does show it, by code |
| 319c: one screen | Two: TO:1293 and HR's list for people who have left, FL:392 |
| 330: "the old hours can be sent" | No longer. SP compares the values at the press with the values after saving, and stops if they differ. Pinned by `SkemaPage.hoursRestore.test.tsx:921`. `docs/FRONTEND.md:319-320` still describes the old behaviour |
| 330: `TO:380` | TO:489 |
| 065: "a bare reversal" is what is left | Four more doors in the same settlement flow lack the check (D3) |

## Proposed Approach

Four parts. A: figures. B: approvals. C: small wrong rules. D: access. No data is migrated; the database is reseeded.

### Part A: true figures

**A1. The yearly overview counts paid absence (QUAL-317).** Skema's rule for a day is: hours worked, plus paid absence up to the day's planned hours, minus the norm (US:1506-1519). The yearly overview only has hours worked minus norm (BE:920-922), although it already reads the absences for other rows.

- One shared server calculation of "the day's difference" feeds the yearly overview. It reuses the pieces the month read and payroll already share: the day allocation, the norm per day, the customary day off, flex membership and the daily flex credit cap. The Backend does not call the Rule Engine.
- "Arbejdstid" keeps showing hours worked. Only "Diff. fra norm" changes.
- Days outside the flex scheme are left out, as in Skema's month total (US:1621). A month wholly outside it shows "–".
- Which days count is `[QUESTION 1]`. Drafted as A: the same days as Skema.
- Speed: settings must be read per stretch of unchanged days, not per day. That is what finding F10 fixed for this very page (`performance-finding-register.md:38`).

**A2. Balances, warnings and absence follow a save (QUAL-330).** SP re-reads balances and rest warnings only from a "Prøv igen" button (SP:2216, :2233). The absence figures at the top are computed from the month as first loaded (SP:1895).

- When all saves have been answered, the page reads balances, warnings and the month's absences once. A burst of edits gives one round of reads, not one per cell.
- The month on screen is not replaced; the person may be typing.
- Old figures stay until new ones arrive, with no flicker. Today the warnings vanish while loading (`ComplianceWarnings.tsx:92`), so that changes.
- If the read fails, the page says the figures could not be updated and offers "Prøv igen".

**A3. A refused save says which cells were put back (QUAL-330).** Edits typed within the same second are sent together, and the server takes all or nothing. That stays: splitting them would send half a correction. The message names each cell with row, date and the typed value, at most five and then "og N mere". Today it lists dates only (SP:284).

**A4. One time limit on these reads (QUAL-BF-027).** The 15 seconds that apply after a successful send (US:155) also apply to the reads after a failed send (US:696, :704, :715), after a reopening, to "Læs måneden igen" (SP:2323), after a row change (SP:1794) and to the new reads in A2. Other pages are not touched.

**A5. The leader's list counts paid absence. *Not in the brief, same cause; I would cut this first.*** "Normtimer" adds up project hours only (AE:1263-1270). A person with 15 vacation days therefore shows far too few hours, and pulls down the tile "Norm-opfyldelse" (TO:980-985). It would use A1's calculation, but for a whole team at once. The figure beside it, overtime, comes from the same number (AE:1531), so it would change too. **Proposal: register it as a new finding and do not build it in S155.**

### Part B: approvals

**B1. A leader can take back their own sent month (QUAL-319a).** Who may reopen a month today (AE:2004-2100):

| Who | Own month, sent | Own month, approved | Another person's month |
|---|---|---|---|
| Employee | Yes | No | No |
| **Leader** | **No, by mistake** | No | Yes, as approver or unit leader |
| HR, administrator with access to the organisation | Yes | No | Yes |
| **HR, administrator without access to their own organisation** | **No, by mistake** | No | No |

Nobody may after the month has gone to payroll (ADR-034).

The mistake: the server chooses the "own month" path by role name (AE:2004) and not by whose month it is. The owner already ruled that taking back one's own not yet approved month is allowed for higher roles too (OQ-1a, quoted at AE:2059), so this is no question. Fix: one's own sent month takes the own-month path for every role, with the same rule for people who have left. One's own *approved* month stays refused. Its "Genåbn" button is removed on one's own page (SP:2501-2509), where it can only ever fail.

**B2. A rejection needs a reason (QUAL-319c).** `SYSTEM_TARGET.md:198`: "Rejection must include a reason". The server refuses an empty reason with 400, after the access checks and before anything is written. It trims the text and allows at most 1000 characters (proposal). Both dialogs drop "(valgfri)" and keep the reject button off until there is text. For the overtime pre-approval's own rejection the reason is also optional (OE:544); the requirement speaks of periods, so I leave it and note it.

**B3. The leader sees the real deadline (QUAL-330).** The text is fixed: "lederfrist 10." plus the month shown (TO:489). The rule is month end plus 5 days (`InstitutionalDeadlines.cs:52`, `SYSTEM_TARGET.md:195`). The list gets the month's stored deadline, or the computed one when none is stored, as HR's lists already do.

**B4. The leader is told about blank days (QUAL-358). `[QUESTION 2]`, a separate task.** The days are already stored with the month. With A or C the list gets one more field and a mark, and the opened month names the dates. With B nothing is built. Nothing else in the sprint depends on it.

### Part C: small wrong rules

**C1. Hours only on a real project (QUAL-318).** The save checks only that the code is not blank (SE:1070).

- Hours are refused, with the date and the code, unless the code is an active project in the employee's organisation. That is the same list Skema offers. The whole save is refused, as for other errors.
- Clearing is always allowed, also on an unknown or closed project.
- The same thing happens legitimately when a project is closed, or when a person moves to another organisation. Skema therefore shows such a row with its code, read-only, with a way to remove the hours. The person cannot change the amount; they move the hours to an open project. This follows the register's own proposal.
- Up to 15 regression test files use made-up codes. Those that save through the API need a real project. The planner counts them first.

**C2. Overtime for one day (QUAL-319b).** `>=` becomes `>` in OE:195. The reader already includes both end dates (`OvertimePreApprovalRepository.cs:33`), and the table has no rule against it.

**C3. The right organisation in the audit trail (QUAL-319d).** VSE:1094 uses the actor's organisation, as the three sibling places do (VSE:793, :960, :985).

**C4. An approver can be removed (QUAL-321).** RLE:397-438 counts all top managers in the organisation and refuses above one, whoever is being removed. The rule comes from ADR-027 D9, and ADR-035 (line 43) marks it as superseded. The check and the unused `RootInvariantViolationException` are deleted. The false sentence (`ApproverSection.tsx:216`) goes too: the same status can also mean that the person changed organisation meanwhile, so the text becomes "reload and try again". Afterwards the person's months are approved by HR or an administrator, which ADR-035 already allows, or by their unit leader.

### Part D: access

**D1. Login is the default (SEC-081).** Of 179 routes in the five services, 173 name an access rule. The six without are meant to be open: login (`AuthEndpoints.cs:16`) and one `/health` per service. The full list is in the appendix.

- All five services share one place for access rules (`AuthorizationPolicies.cs:11-58`). It gets a default: no rule means login is required. The six routes are marked as open.
- "Logged in" is still too little for, say, an HR route. A test per service therefore walks all routes and fails if one has neither a named rule nor a place on the list of six.

| Service | What the default would break if nothing else is done |
|---|---|
| Backend | Login itself, and `/health` |
| Payroll, External, Orchestrator, Rule Engine | `/health`. Docker and CI ask it without login, so the containers would never count as started |
| All five | Someone *not* logged in who asks for an address that does not exist gets 401 instead of 404. Logged-in users see no difference |
| Backend, Payroll, External, Orchestrator | Each such call would also be logged as a denied administrator action and written to the audit table (`PolicyDenialClassifier.cs:66-72`). That already happens for refused calls to real addresses, but the default would extend it to every random address. **So an unknown address without login is classed as routine: no audit row** |

**D2. Only an administrator appoints an acting manager (SEC-083).** An acting manager approves instead of the ordinary one.

| Door | Who today | After |
|---|---|---|
| Ordinary manager: assign, remove | HR and up | Same |
| Acting manager, own route: appoint, end (RLE:637, :850) | Local administrator and up | Same |
| **Acting manager through the ordinary route (RLE:87, :106)** | **HR and up** | **Refused for all: 400** |
| Import of many lines (RLE:981) | Global administrator, ordinary managers only | Same |
| Stand-in for a manager (RLE:2626); for oneself (RLE:2057) | HR and up; leaders and up | Same |

No screen uses the side door. An empty value or `PRIMARY` still works. Anything else gets 400 and is not quietly turned into an ordinary manager. Today a misspelt value ends in a server error.

**D3. Nobody decides their own vacation settlement (SEC-065).** The owner has ruled that nobody changes their own pay inputs; a second administrator does (A-18, P-26, and 2026-11-18). All five doors below are open to HR and up, and none refuses the person themselves:

| Door | Today for oneself |
|---|---|
| Reverse a settlement (SRE:95) | Refused only when an end date is corrected in the same call (SRE:126-137) |
| Decide a settlement (VSE:381) | Allowed |
| Record a transfer agreement (VSE:368, :371) | Allowed |
| Reconcile a payout (VSE:1220) | Allowed |
| Request payout on leaving (TPE:92) | Allowed while still employed; a departed person is already refused |

All five answer 403 with the existing refusal (`AdminEndpoints.cs:4235`), right after the access check, and log a warning. No screen calls these doors today. A consequence: an institution with a single HR user needs an administrator for that person's settlement. Two signatures on *other people's* settlements (SEC-060) and shutting off one's own account (SEC-067) are not included.

## Tasks and order

| Task | What | Role | Size | After |
|---|---|---|---|---|
| 15501 | D1 default and route test, all services | security | M | – |
| 15502 | D2, C4 server | backend-infrastructure | S | – |
| 15503 | D3, C3 | backend-infrastructure | S | – |
| 15504 | B1, B2, B3 server | backend-infrastructure | M | – |
| 15505 | C2 | backend-infrastructure | XS | – |
| 15506 | C1 server, and the tests' project codes | backend-infrastructure, test-qa | M | – |
| 15507 | A1 server and page | backend-infrastructure, then ux | M | – |
| 15508 | B2, B3 dialogs and list; C4 text | ux | S | 15502, 15504 |
| 15509 | A2, A3, A4, B1 button, C1 row | ux | L | 15504, 15506 |
| 15510 | B4, only on answer A or C | backend-infrastructure, then ux | S | 15504, 15508, Question 2 |

**Order.** Wave 1: 15501, 15502, 15503 and 15507. Wave 2: 15504, 15505 and 15506. Wave 3: 15508 and 15509. Then 15510.

**Shared files.** AE, `ApprovalResponses.cs` and TO: 15504, 15508, then 15510. SP and US: 15509 alone. VSE: 15503 alone. `openapi.json`, `api-types.ts`, `docs/FRONTEND.md`, registers and ADR notes: the Orchestrator only.

**To keep the sprint medium.** I leave out A5. If more must go, in this order: A3; A4; the row for closed projects in C1 (the server's refusal stays); 15510. Part D and B1 to B3 are not cut.

## Open Questions

### Question 1: which days count in the yearly difference?

**Background.** The yearly overview charges every weekday in the current month, including days that have not come. On 3 December a full-time employee is about 130 hours behind, although nothing is wrong. Skema counts only days with something registered. In both, a finished day left blank is the difficult case: nobody knows whether the person was off or forgot.

| Option | On 3 December, with 1 and 2 December worked in full | Good | Bad |
|---|---|---|---|
| **A. The same days as Skema:** registered days, closure days, and blank days the person accepted when sending | 0 | The two screens always agree. The figure is about what is registered | A finished month never sent, with ten blank days, shows no shortfall |
| B. Every weekday up to and including today | About −7 (today not yet filled in) | Forgotten days are visible | Differs from Skema until the month is sent. Every morning starts with a minus |

**Recommendation: A.** Two screens with different figures for the same month is the very error being fixed. The warning about blank days already comes on sending, and once the month is sent both count them. If unanswered, A is built. `[QUESTION 1]` changes only A1's choice of days.

### Question 2 (open since S154): is the leader told that a month was sent with blank days?

**Background.** Since S154 a person can send a month with blank weekdays behind them after a warning. The hours are missing in their flex. The leader sees the missing hours on the days in the opened month, but not that the person knew and accepted it. Example: Anna sends March with four blank days.

| Option | The leader sees | Good | Bad |
|---|---|---|---|
| **A** | "4 tomme dage" in the list, and the dates in the opened month | Can ask Anna before approving | One more mark in the list |
| B | Nothing more than today | Nothing to build | Easily approved without being noticed, above all when approving many at once |
| C | As A, plus a confirmation when approving, also for many at once | Cannot be missed | One more click every time; such dialogs are soon clicked away |

**Recommendation: A.** It gives the knowledge where the decision is made, without slowing the ordinary month.

**Answered already, so not asked:** own sent month (OQ-1a), reason on rejection (`SYSTEM_TARGET.md:198`), more than one top manager (ADR-035), who appoints an acting manager (the acting route's existing rule), own settlement (A-18, P-26).

## Assumptions

1. The database is reseeded. Nothing cleans up hours already stored on made-up codes.
2. "The employee's organisation" in C1 is the current one, as in Skema's own project list.
3. The yearly difference is information. No pay follows from it, and payroll is not changed.
4. The deadline remains month end plus 5 days, the provisional rule from 2026-09-08.
5. The administration of roles is not touched; Statens Brugeradministration and single sign-on come before go-live.

## Acceptance Criteria

*"Red first" means the test is shown to fail on `c50530d1`.*

| # | Criterion | Test |
|---|---|---|
| A-1 | A finished month with 15 full vacation days and the rest worked to the norm shows difference 0. Red first | `YearOverviewTests` |
| A-2 | For one month with work, vacation, unpaid leave, a closure day, a day above the credit cap and an accepted blank day, the yearly difference equals Skema's month total. The expected figure is worked out by hand and used in both tests. Red first | `YearOverviewTests`, `useSkema` test |
| A-3 | (Question 1 = A) On 3 December with two days worked in full, December shows 0. Red first | `YearOverviewTests`, fixed day |
| A-4 | A month wholly outside the flex scheme shows "–". "Arbejdstid" is unchanged by absence | `YearOverviewTests`, `ArsoversigtPage.test.tsx` |
| A-5 | A year with absence on 60 days makes no more settings reads than one with absence on a single day | regression test that counts reads |
| A-6 | After a saved vacation day, the vacation card, the absence figures and the rest warnings are new without changing month. Red first | SkemaPage test |
| A-7 | Five quick edits give one round of reads. The old figures stay visible meanwhile, and a value being typed is not overwritten | SkemaPage test |
| A-8 | If the read fails, the page says so and "Prøv igen" works. Red first | SkemaPage test |
| A-9 | A refused save with two cells names both, with row, date and typed value. Red first | SkemaPage test |
| A-10 | A read that never answers after a failed send, a reopening, "Læs måneden igen" or a row change releases the page after 15 seconds with a message. Red first | SkemaPage test, simulated clock |
| A-11 | The existing tests at `SkemaPage.hoursRestore.test.tsx:905-990` (no sending after a refused save) stay green, unchanged | same |
| B-1 | A leader, and an HR user without access to their own organisation, reopens their own sent month: 200, draft, audited. Red first | approval regression test |
| B-2 | Own approved month: 403 for every role. A departed person's own month: still refused. Another person's month without authority: 403 | same, one row per role |
| B-3 | "Genåbn" is not shown on one's own approved month. Red first | SkemaPage test |
| B-4 | Rejecting with an empty reason or only spaces: 400, and period, event and audit are untouched. Without access the answer is still 403. Red first | approval regression test |
| B-5 | In both dialogs reject is off until there is text, and "valgfri" is gone. Red first | TO and FL tests |
| B-6 | March shows 5 April; a stored deadline that differs wins over the computed one. Red first | team overview regression test, TO test |
| B-7 | (Question 2 = A or C) A month sent with four blank days shows the mark and the four dates; a month not sent shows and returns nothing | team overview regression test, TO test |
| C-1 | Hours on an unknown project, a closed one or another organisation's: 422 with date and code, nothing in the save stored. Red first | Skema save regression test |
| C-2 | Clearing hours on a closed or unknown project works | same |
| C-3 | Hours on a closed project appear with their code, cannot be changed and can be removed. Red first | SkemaPage test |
| C-4 | A pre-approval from and to the same day is created and found for that day. End before start: 400. Red first | overtime regression test |
| C-5 | HR in organisation X lets vacation lapse for a person in Y: the audit row has X for the actor and Y for the target. Red first | settlement regression test |
| C-6 | With two top managers in the organisation, a third person's approver can be removed. Red first | reporting-line regression test |
| C-7 | A 409 on removal never says "øverst i linjen" | ApproverSection test |
| D-1 | In each of the five services every route has a named rule or is one of the six. An added route without a rule makes the test fail | route test per service |
| D-2 | A test route with no rule answers 401 without login. Red first | per service |
| D-3 | Login and the five `/health` answer without login | same; CI's container start |
| D-4 | An unknown address without login gives 401 and no audit row. A logged-in caller still gets 404 | test in the four services that write denial rows |
| D-5 | HR posting `relationship: ACTING`: 400, no line, event or audit row. So does an administrator, and an unknown value. Empty and `PRIMARY` work. Red first | reporting-line regression test |
| D-6 | Each of the five settlement doors: 403 on one's own record for HR, local and global administrator, also without a version header; nothing written, one warning logged. Another HR user is not refused by this check. Red first | settlement regression tests, one row per door and role |

## Risks & Conflicts

- **A1 is a third place that adds up a day** (payroll, Skema, now the server). A-2 holds them to one hand-computed figure. If payroll's rule changes, all three must follow.
- **A2 adds reads after saves**, and the month read is heavy. One round per burst limits it. The planner checks the performance register for the page's current budget.
- **A2 touches SkemaPage's save order**, the code that produced most review findings in S152 to S154. That is why 15509 is alone in those files. A-11 is the fence.
- **C1 can turn many tests red** that only used an arbitrary code. Only the test data changes, never an expected result.
- **D1 stops every container from starting** if one `/health` is missed. D-3 catches it.
- **ADR text:** ADR-035 line 43 says the one-top rule is gone, while line 78 still mentions columns kept for it. The Orchestrator adds a note; no decision changes.

## Readiness

**READY**, except 15510, which waits for Question 2. Question 1 has a default.

To go deeper, consider: a design consult on where A1's shared calculation lives, and a security consult on D1.

## Appendix: all routes and their access rule

*Counted by script from the code, not by asking a running service. D-1's test does that. "And up" means the named role and every role above it.*

| Service | Rule | Number | Routes |
|---|---|---|---|
| Backend | **Open** | 2 | `/health` (`ApiEndpoints.cs:18`), `POST /api/auth/login` (`AuthEndpoints.cs:16`) |
| Backend | Logged in | 1 | `GET /api/calendar/today` |
| Backend | Employee and up | 27 | **ApprovalEndpoints**: POST /approval/send :300, GET /approval/{employeeId} :1824, POST /approval/{periodId}/employee-approve :1878, POST /approval/{periodId}/reopen :1958<br>**BalanceEndpoints**: GET /balance/{employeeId}/summary :39, GET /balance/{employeeId}/series :527, GET /balance/{employeeId}/year-overview :696<br>**ComplianceEndpoints**: GET /compliance/{employeeId}/period :57, GET /compliance/{employeeId}/compensatory-rest :520<br>**ConfigEndpoints**: GET /config/constraints :29, GET /config/{orgId} :57, GET /config/{orgId}/profile/{agreementCode}/{okVersion} :602, GET /config/{orgId}/profile/{agreementCode}/{okVersion}/history :629, GET /config/{orgId}/absence-types :654<br>**OvertimeEndpoints**: GET /overtime/{employeeId}/balance :28, GET /overtime/{employeeId}/governance :68, GET /overtime/{employeeId}/pre-approvals :293, GET /overtime/{employeeId}/compensation-choice :801, PUT /overtime/{employeeId}/compensation-choice :870<br>**ProjectEndpoints**: GET /projects/{orgId} :21, GET /projects/{orgId}/available :115<br>**ReportingLineEndpoints**: GET /admin/reporting-lines/{employeeId} :561<br>**SkemaEndpoints**: GET /skema/{employeeId}/month :235, POST /skema/{employeeId}/save :831, PUT /skema/{employeeId}/row-preferences :3805<br>**TimeEndpoints**: GET /time-entries/{employeeId} :15, GET /absences/{employeeId} :73 |
| Backend | Leader and up | 18 | **ApprovalEndpoints**: POST /approval/{periodId}/approve :353, POST /approval/{periodId}/reject :719, GET /approval/pending :979, GET /approval/by-month :1070, GET /approval/team-overview :1178, GET /approval/{employeeId}/allocation-breakdown :1646<br>**FlexCapExceptionEndpoints**: GET /flex-cap-exceptions/{employeeId} :73, POST /flex-cap-exceptions/{employeeId} :110, POST /flex-cap-exceptions/{employeeId}/{exceptionId:guid}/revoke :200<br>**OvertimeEndpoints**: POST /overtime/pre-approval :166, GET /overtime/pre-approvals :349, PUT /overtime/pre-approval/{id}/approve :412, PUT /overtime/pre-approval/{id}/reject :544, POST /overtime/{employeeId}/compensate :660<br>**ReportingLineEndpoints**: GET /admin/reporting-lines/{managerId}/reports :595, GET /reporting-lines/delegate :1938, POST /reporting-lines/delegate :2057, DELETE /reporting-lines/delegate :2420 |
| Backend | HR and up | 64 | **AdminEndpoints**: GET /admin/organizations :64, DELETE /admin/organizations/{orgId} :423, PUT /admin/organizations/{orgId}/move :534, GET /admin/organizations/tree :665, GET /admin/organizations/{orgId}/users :743, GET /admin/users/{userId} :797, POST /admin/users :854, PUT /admin/users/{userId} :1633, PUT /admin/users/{userId}/agreement-code :2977, GET /admin/users/{userId}/roles :3466, GET /admin/reporting-lines/tree/{organisationId}/medarbejdere :3931, GET /admin/users/search :4013, GET /admin/search :4092<br>**AuditEndpoints**: GET /admin/audit :21<br>**BackdateWorklistEndpoints**: GET /hr/backdate-worklist :63, POST /hr/backdate-worklist/{worklistId:guid}/resolve :109<br>**EmployeeHrFactsEndpoints**: GET /admin/employees/{employeeId}/hr-facts :78, PUT /admin/employees/{employeeId}/hr-facts :124, POST /admin/employees/{employeeId}/hr-facts/{factsId:guid}/void :266, POST /admin/employees/{employeeId}/hr-facts/{factsId:guid}/replace :345<br>**EmployeeProfileEndpoints**: GET /admin/employee-profiles/{employeeId} :185, PUT /admin/employee-profiles/{employeeId} :317, DELETE /admin/employee-profiles/{employeeId} :1451<br>**EmploymentDateEndpoints**: GET /admin/employees/{employeeId}/employment-start-date :76, PUT /admin/employees/{employeeId}/employment-start-date :145, GET /admin/employees/{employeeId}/employment-end-date :440, PUT /admin/employees/{employeeId}/employment-end-date :516<br>**EmploymentHistoryEndpoints**: GET /hr/employees/{employeeId}/history :121<br>**EntitlementEligibilityEndpoints**: PUT /admin/employees/{employeeId}/entitlement-eligibility/{entitlementType} :119, GET /admin/employees/{employeeId}/entitlement-eligibility/{entitlementType} :333, GET /admin/employees/{employeeId}/birth-date :395, PUT /admin/employees/{employeeId}/birth-date :440<br>**HrFollowUpApprovalEndpoints**: GET /hr/follow-up/past-deadline :93, GET /hr/follow-up/leaver-final-month :133, GET /hr/follow-up/approved-not-exported :164, GET /hr/follow-up/uncovered-approvers :193, GET /hr/follow-up/cannot-register :249<br>**HrFollowUpPayrollEndpoints**: GET /hr/follow-up/payroll-undelivered :19<br>**HrFollowUpSettlementEndpoints**: GET /hr/follow-up/settlement-reviews :137, GET /hr/follow-up/termination-payouts-unrequested :188, GET /hr/follow-up/transfer-agreements-needed :231, GET /vacation-transfer-agreements/{employeeId} :339<br>**ReportingLineEndpoints**: POST /admin/reporting-lines :87, DELETE /admin/reporting-lines/{employeeId} :324, POST /admin/reporting-lines/{employeeId}/remove :1414, GET /admin/reporting-lines/{managerId}/vikar :2579, POST /admin/reporting-lines/{managerId}/vikar :2626, DELETE /admin/reporting-lines/{managerId}/vikar :2918<br>**SettlementReversalEndpoints**: POST /admin/employees/{employeeId}/settlement-reversal :95<br>**TerminationPayoutRequestEndpoints**: POST /admin/employees/{employeeId}/termination-payout-request :92<br>**UnitEndpoints**: GET /admin/units :55, GET /admin/units/forest :95, POST /admin/units :184, PUT /admin/units/{id} :288, PUT /admin/units/{id}/move :371, DELETE /admin/units/{id} :485, POST /admin/units/{id}/leaders :646, DELETE /admin/units/{id}/leaders/{userId} :751, PUT /admin/users/{userId}/unit :834<br>**VacationSettlementEndpoints**: POST /vacation-transfer-agreements/{employeeId} :368, PUT /vacation-transfer-agreements/{employeeId} :371, POST /vacation-settlements/{employeeId}/{entitlementType}/{entitlementYear:int}/resolve :381, GET /vacation-settlements/payout-pending :1137, POST /vacation-settlements/{employeeId}/{entitlementType}/{entitlementYear:int}/reconcile-payout :1220 |
| Backend | Local administrator and up | 21 | **AdminEndpoints**: POST /admin/organizations :100, PUT /admin/organizations/{orgId} :312, POST /admin/roles/grant :3505, POST /admin/roles/revoke :3704, GET /admin/reporting-lines/tree/{organisationId}/period-status :3882<br>**ConfigEndpoints**: PUT /config/{orgId}/profile/{agreementCode}/{okVersion} :123, POST /config/{orgId}/absence-types/visibility :691<br>**CustomaryDayEndpoints**: GET /config/{orgId}/customary-days :92, POST /config/{orgId}/customary-days :110, POST /config/{orgId}/customary-days/{customId:guid}/withdraw :209, POST /config/{orgId}/customary-days/{customId:guid}/reinstate :312, POST /config/{orgId}/customary-days/{customId:guid}/void :445<br>**PositionOverrideEndpoints**: GET /admin/position-overrides :25, GET /admin/position-overrides/{overrideId:guid} :38, GET /admin/position-overrides/agreement/{agreementCode}/{okVersion} :58<br>**ProjectEndpoints**: POST /projects/{orgId} :46, PUT /projects/{orgId}/{projectId} :153, DELETE /projects/{orgId}/{projectId} :214<br>**ReportingLineEndpoints**: GET /admin/reporting-lines/tree/{organisationId} :510, POST /admin/reporting-lines/{employeeId}/acting :637, DELETE /admin/reporting-lines/{employeeId}/acting :850 |
| Backend | Global administrator | 28 | **AgreementConfigEndpoints**: GET /agreement-configs :24, GET /agreement-configs/{configId:guid} :52, GET /agreement-configs/{agreementCode}/{okVersion} :83, POST /agreement-configs :100, POST /agreement-configs/{configId:guid}/clone :187, PUT /agreement-configs/{configId:guid} :325, POST /agreement-configs/{configId:guid}/publish :473, POST /agreement-configs/{configId:guid}/archive :727<br>**AgreementEntitlementEndpoints**: GET /agreement-configs/{configId:guid}/entitlements :49, POST /agreement-configs/{configId:guid}/entitlements :76, PUT /agreement-configs/{configId:guid}/entitlements/{entitlementConfigId:guid} :294, DELETE /agreement-configs/{configId:guid}/entitlements/{entitlementConfigId:guid} :592<br>**EntitlementConfigEndpoints**: GET /admin/entitlement-configs :70, GET /admin/entitlement-configs/{configId:guid} :85, POST /admin/entitlement-configs :152, PUT /admin/entitlement-configs/{configId:guid} :387, DELETE /admin/entitlement-configs/{configId:guid} :682<br>**PositionOverrideEndpoints**: POST /admin/position-overrides :92, PUT /admin/position-overrides/{overrideId:guid} :260, POST /admin/position-overrides/{overrideId:guid}/deactivate :467, POST /admin/position-overrides/{overrideId:guid}/activate :628<br>**ReportingLineEndpoints**: POST /admin/reporting-lines/import :981<br>**WageTypeMappingEndpoints**: GET /admin/wage-type-mappings :27, GET /admin/wage-type-mappings/agreement/{agreementCode}/{okVersion} :41, POST /admin/wage-type-mappings :91, PUT /admin/wage-type-mappings :378, DELETE /admin/wage-type-mappings :560, POST /admin/wage-type-mappings/gap-fills :694 |
| Rule Engine | **Open** | 1 | `/health` (`Program.cs:28`) |
| Rule Engine | Logged in | 9 | all under `/api/rules/` (`Program.cs:30-203`) |
| Payroll | **Open** | 1 | `/health` (`Program.cs:243`) |
| Payroll | Local administrator and up | 1 | `POST /api/payroll/calculate-and-export` (`:259`) |
| Payroll | Global administrator | 1 | `POST /api/payroll/recalculate` (`:619`) |
| External | **Open** | 1 | `/health` (`Program.cs:51`) |
| External | Global administrator | 1 | `POST /api/external/send` (`:61`) |
| Orchestrator | **Open** | 1 | `/health` (`Program.cs:47`) |
| Orchestrator | Employee and up | 2 | `POST /api/orchestrator/execute` (`:57`), `GET /api/orchestrator/tasks/{id}` (`:88`) |

The two mock services in Docker have no login and are outside the product.

## Revision history

| Version | Date | Change |
|---|---|---|
| Draft 1 | 2026-12-24 | First version |
