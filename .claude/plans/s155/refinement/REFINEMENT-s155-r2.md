# Refinement: Sprint 155, true figures, true approvals and three closed access gaps

*Draft 2, 2026-12-24, by the Planning Drafter for the Orchestrator. It takes in the rulings in `.claude/plans/s155/rulings/step4-c1.md`. Code cited at `c50530d1`, S154's close. Nothing was built, tested or run: every "today" below comes from reading the code.*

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
| SEC-065 | Confirmed, wider | An HR user can reverse, decide or reconcile their own vacation settlement, and record their own transfer agreement |

**Corrections a builder needs**

| The register says | The code shows |
|---|---|
| 317: `BE:887-904` | The difference is at BE:908-922. The month loop starts at BE:890 |
| 318: "no screen row shows them" | The hours are in the totals, and Skema says "N skjulte rækker har timer". The row itself is hidden because the person never chose it. A leader's grid does show it, by code |
| 319c: one screen | Two: TO:1293 and HR's list for people who have left, FL:392 |
| 330: "the old hours can be sent" | No longer. SP compares the values at the press with the values after saving, and stops if they differ. Pinned by `SkemaPage.hoursRestore.test.tsx:921`. `docs/FRONTEND.md:319-320` still describes the old behaviour |
| 330: `TO:380` | TO:489 |
| 065: "a bare reversal" is what is left | Three more settlement doors are open for oneself, and a fifth lacks the check (D3) |

## Proposed Approach

Four parts. A: figures. B: approvals. C: small wrong rules. D: access. No data is migrated; the database is reseeded.

### Part A: true figures

**A1. The yearly overview counts absence (QUAL-317).** Skema's rule for a day is hours worked, plus the absence the day has room for, plus the credit of a customary day off, minus the norm. The rule is `computeDayDiff` (US:1506-1519). The yearly overview only has hours worked minus norm (BE:920-922), although it already reads the absences for other rows.

- One shared server calculation of "the day's difference" feeds the yearly overview. It reuses the pieces the month read and payroll already share: day allocation, norm per day, customary day, flex membership and the daily flex credit cap.
- Which days count is `[QUESTION 1]`. Drafted as A: **the whole of `computeDayDiff`'s rule**. A day counts if it has work, absence or project hours; if it is a closure day; if its paid customary credit fills the planned hours, even with nothing registered; or if it is a blank day accepted on sending.
- Unpaid leave counts like other absence, up to the room in the day, as in Skema.
- A day with no known norm is left out, as in Skema. Today one such day blanks the whole month (BE:912-914). A month with no known day shows "–".
- Days outside the flex scheme are left out of the total (US:1621). A month wholly outside it shows "–".
- **The page explains itself.** A new row, "Fravær medregnet", shows the hours counted for absence and customary days. Without it a reader sees about 52 hours worked and a difference of 0. "Arbejdstid" keeps showing hours worked.
- Settings are read per stretch of unchanged days, not per day. That is what finding F10 fixed for this very page (`performance-finding-register.md:38`).

**A design consult settles three things before the build:**

1. *Why not the engine's `evaluate-flex`?* Two facts for it. The route takes one profile and one configuration for the whole period (`EvaluateFlexRequest.cs:7-23`), so it cannot price a month where the agreement changes midway. `evaluate-timeline`, which payroll uses, can (`RuleEngine Program.cs:121`). And payroll charges every blank weekday, while option A does not.
2. *Does a month already paid show payroll's recorded figure?* The balance summary already reads it (BE:238-241).
3. *The shape.* The calculation takes several people and a period, so that the leader's list can use it later.

**A2. Balances, warnings and absence follow a save (QUAL-330).** SP re-reads balances and rest warnings only from a "Prøv igen" button (SP:2216, :2233). The absence figures at the top are computed from the month as first loaded (SP:1895).

- When all saves have been answered, the page makes one round of reads: balances, warnings and the month's absences. A save answered while a round is out leads to a new round.
- The month on screen is not replaced; the person may be typing.
- Old figures stay until new ones arrive, with no flicker. Today the warnings vanish while loading (`ComplianceWarnings.tsx:92`), so that changes.
- If a read fails, the page says the figures could not be updated and offers "Prøv igen". A failed read never makes a stored save look failed, and never opens the way for a send that the saves would have stopped.

**A3. A refused save says which cells were not saved (QUAL-330).** Edits typed within the same second are sent together, and the server takes all or nothing. That stays: splitting them would send half a correction. The message tells two things apart:

- *Not saved:* every cell in the refused save, with row, date and the value sent.
- *Put back:* only cells that really show the stored value again. If the person has typed something newer, the page keeps it on purpose (the overlap guard, SP:1293-1306 for cells and SP:1002 for clock times). Such a cell is only called not saved.

At most five cells are named, then "og N mere". A cleared cell is called "fjernet". Today the message lists dates only (SP:284).

**A4. One time limit, and late answers that do no harm (QUAL-BF-027).**

- The 15 seconds that apply after a successful send (US:155) also apply to the reads after a failed send (US:696, :704, :715), after a reopening (US:826-842), to "Læs måneden igen" (SP:2323), after a row change (SP:1794) and to A2's reads. Other pages are not touched.
- Every late answer is checked against the month on screen and against its own number. An older answer never overwrites a newer one, never opens a dialog and never touches another month. Today the blank-days dialog is opened after the read with no such check (US:696-697).

### Part B: approvals

**B1. A leader can take back their own sent month (QUAL-319a).** Who may reopen a month today (AE:2004-2100):

| Who | Own month, sent | Own month, approved | Another person's month |
|---|---|---|---|
| Employee | Yes | No | No |
| **Leader** | **No, by mistake** | No | Yes, as approver or unit leader |
| HR, administrator with access to the organisation | Yes | No | Yes |
| **HR, administrator without access to their own organisation** | **No, by mistake** | No | No |

Nobody may after the month has gone to payroll (ADR-034). The mistake: the server chooses the path by role name (AE:2004) and not by whose month it is. The owner already ruled that taking back one's own not yet approved month is allowed for higher roles too (OQ-1a, quoted at AE:2059).

**The rule after the change: whether the month is one's own decides the path, never the role name.** What each path checks today, and after:

| Check | Employee path today | Leader path today | Own month, every role, after | Another's month, after |
|---|---|---|---|---|
| Version header missing: 428 | Yes | Yes | Yes | Yes |
| Own approved month: 403 | Yes, as "can only reopen EMPLOYEE_APPROVED" | Yes, as "self-reopen", with a warning in the log | Yes. **Both sentences are kept**; existing tests hold each (`MonthVersionGuardTests.cs:54`, `:106`) | – |
| Access | Own record only | HR access to the organisation, or approver or unit leader | It is one's own | As the leader path. **The Employee role is refused first, whatever reporting lines exist** |
| Departed person | Refused: departed rule | Refused: same sentence, from the access check | Refused: departed rule, same sentence | HR may; a leader only in the five days' grace. Unchanged |
| Employed-month bound: 422 | No | Yes, but only for a deactivated person (AE:72) | See below | Yes |
| Wrong status | 403 | 409 | As today for each role | 409 |
| Lock on the organisation, then approver checked again | No | Yes | No: the right does not come from the organisation | Yes |
| Month moved organisation meanwhile: 409 | No | Yes, for HR access | No, same reason | Yes |
| Sent to payroll: 409, under a row lock | Yes | Yes | Yes | Yes |
| Update only from an allowed status | From sent | From sent or approved | **From sent only** | From sent or approved |
| Old version: 412 | Yes | Yes | Yes | Yes |
| Audit and event | Yes | Yes | Yes | Yes |

Nothing is lost for any role. HR on their own month loses two organisation locks, but those protect a right that came from the organisation, and one's own month needs no such right. If somebody approves at the same moment, the update "from sent only" and the version check still stop the reopening.

*The employed-month bound on one's own month:* it answers only for a deactivated person, and a deactivated person's own month is always refused before it. It can therefore never fire there, neither today nor after. The outcome is pinned by a test (B-2); see "Points for the Orchestrator".

The "Genåbn" button is removed on one's own *approved* month (SP:2501-2509), where it can only ever fail.

**B2. A rejection needs a reason (QUAL-319c).** `SYSTEM_TARGET.md:198`: "Rejection must include a reason". The server trims the text and refuses an empty one, or one above 1000 characters, with 400. Both dialogs drop "(valgfri)" and keep the reject button off until there is text. The order of answers, first to last:

428 version header missing → 404 unknown → 403 own month, or sent by oneself → 409 wrong status → 403 no access → 422 outside employment → **400 reason** → 412 old version.

For the overtime pre-approval's own rejection the reason is also optional (OE:544). The requirement speaks of periods, so it is left as it is.

**B3. The leader sees the real deadline (QUAL-330).** The text is fixed: "lederfrist 10." plus the month shown (TO:489). The rule is month end plus 5 days (`InstitutionalDeadlines.cs:52`, `SYSTEM_TARGET.md:195`). The list gets the month's stored deadline, or the computed one when none is stored, as HR's lists already do.

**B4. The leader is told about blank days (QUAL-358). `[QUESTION 2]`, a separate task.** The days are already stored with the month. With A or C the list gets one more field and a mark, and the opened month names the dates. With B nothing is built. Nothing else in the sprint depends on it.

### Part C: small wrong rules

**C1. Hours only on a real project (QUAL-318).** The save checks only that the code is not blank (SE:1070).

- Hours are refused, with the date and the code, unless the code is an active project in the employee's organisation. That is the same list Skema offers. The whole save is refused, as for other errors.
- Clearing is allowed also on an unknown project, a closed one and one from a former organisation. That lifts *only* the project check. The rules on employment, sent and approved months and payroll still apply.
- Skema shows such a row with its code, read-only, with a way to remove the hours. The refusal and this row belong together: without the row, a person whose project is closed cannot get rid of the hours.
- **Known limit, told to the owner.** Anna moves from X to Y on 15 March. On 20 March she corrects 3 March, when she worked on X's project. She can remove those hours but not change the amount. Adding hours there is already impossible today, because Skema offers only the current organisation's projects.
- Up to 15 regression test files, and the smoke test (`SmokeTests.cs:149`, `:185`), use made-up codes. The task delivers one shared helper that creates a real project for a test, and is merged before any task whose tests save hours.

**C2. Overtime for one day (QUAL-319b).** `>=` becomes `>` in OE:195. The reader already includes both end dates (`OvertimePreApprovalRepository.cs:33`), and the table has no rule against it.

**C3. The right organisation in the audit trail (QUAL-319d).** VSE:1094 uses the actor's organisation, as the three sibling places do (VSE:793, :960, :985).

**C4. An approver can be removed (QUAL-321).** RLE:397-438 counts all top managers in the organisation and refuses above one, whoever is being removed. The rule comes from ADR-027 D9, and ADR-035 (line 43) marks it as superseded. The check and the unused `RootInvariantViolationException` are deleted. The false sentence (`ApproverSection.tsx:216`) goes too: the same status can also mean that the person changed organisation meanwhile, so the text becomes "reload and try again". Afterwards the person's months are approved by HR or an administrator, which ADR-035 already allows, or by their unit leader.

### Part D: access

**D1. Login is the default (SEC-081).** Of 179 routes in the five services, 173 name an access rule. The six without are meant to be open: login (`AuthEndpoints.cs:16`) and one `/health` per service. The full list is in the appendix.

- All five services share one place for access rules (`AuthorizationPolicies.cs:11-58`). It gets a **fallback policy**: the rule the framework uses for a route that names none. It requires login. The six routes are marked as open; otherwise login stops working, and Docker and CI see every container as down.
- **Addresses that do not exist answer as today.** The framework also runs the fallback when no route matched, so the policy counts itself as met in that case. The policy is given the request and can see which route was found. All five services find the route before the access check (none calls `UseRouting` itself, so the framework puts it first).
- **"No route matched" has three forms, not one.** For an unknown address no route is found. For a known address with the wrong method (405) or the wrong content type (415), the framework puts in a small stand-in route of its own, with no rule. Checking only for "nothing found" would turn those 405s into 401s. The policy therefore asks whether one of *our* routes was found: login is required if so, otherwise not.
- `PolicyDenialClassifier.cs` is not touched. A forgotten rule on a real route gives 401 and a denial in the log and audit table, as for other refused calls.
- "Logged in" is still too little for, say, an HR route. A test per service therefore walks all routes. A route fails if it has no named rule, or allows anonymous access, unless it is on the exact list of six (service, method, address).

*A simpler way was considered: only the route test, with no fallback. It leaves unknown addresses alone by itself, but protects only while the test runs. The fallback also protects a route the test cannot see, and costs one policy in one place.*

**D2. Only an administrator appoints an acting manager (SEC-083).** An acting manager approves instead of the ordinary one.

| Door | Who today | After |
|---|---|---|
| Ordinary manager: assign, remove | HR and up | Same |
| Acting manager, own route: appoint, end (RLE:637, :850) | Local administrator and up | Same |
| **Acting manager through the ordinary route (RLE:87, :106)** | **HR and up** | **Refused for all: 400** |
| Import of many lines (RLE:981) | Global administrator, ordinary managers only | Same |
| Stand-in for a manager (RLE:2626); for oneself (RLE:2057) | HR and up; leaders and up | Same |

No screen uses the side door. An empty value or `PRIMARY` still works. Anything else gets 400 and is not quietly turned into an ordinary manager.

**D3. Nobody handles their own vacation settlement (SEC-065). `[QUESTION 3]`, drafted as A.** All five doors are open to HR and up:

| Door | Today for an active HR user, on oneself |
|---|---|
| Reverse a settlement (SRE:95) | Open. Refused only when an end date is corrected in the same call (SRE:126-137) |
| Decide a settlement (VSE:381) | Open |
| Record a transfer agreement (VSE:368, :371) | Open |
| Mark a payout as reconciled (VSE:1220) | Open |
| Request payout on leaving (TPE:92) | **Cannot succeed.** The request needs an end date that has passed (TPE, step 7). From that day the person counts as departed (`DepartedSubject.cs:115`) and is refused at the access check. Before it, the answer is 404 or 422 |

- All five answer 403, right after the access check and before the version header, and log a warning. On the reversal the check sits where the end-date check is today and covers both ways of reversing.
- The refusal has its own sentence, for example: "Own vacation settlement cannot be handled by the person it concerns; a second administrator must do it". The existing one speaks of agreement code and profile (`AdminEndpoints.cs:4225`).
- **Two recorded decisions are reversed,** and their comments change with the code: "there is NO self-target exclusion on this endpoint" (TPE:78-79) and "a bare reversal … is NOT excluded" (SRE:44-45).
- No screen calls these doors today.
- Two signatures on *other people's* settlements (SEC-060) and shutting off one's own account (SEC-067) are not included.

## Tasks and order

| Task | What | Role | Size | After |
|---|---|---|---|---|
| 15506 | C1 server, the shared project helper, the tests' project codes | backend-infrastructure, test-qa | M | – |
| 15501 | D1 fallback and route test, all services | security | M | 15506 |
| 15502 | D2, C4 server | backend-infrastructure | S | 15506 |
| 15503 | D3, C3 | backend-infrastructure | S | 15506 |
| 15504 | B1, B2, B3 server | backend-infrastructure | M | 15506 |
| 15505 | C2 | backend-infrastructure | XS | 15506 |
| 15507 | A1 server, then the page with the new row | backend-infrastructure, then ux | L | 15506, design consult |
| 15508 | B2, B3 dialogs and list; C4 text | ux | S | 15502, 15504 |
| 15509 | A2, A3, A4, B1 button, C1 row | ux | L | 15504, 15506 |
| 15510 | B4, only on answer A or C | backend-infrastructure, then ux | S | 15504, 15508, Question 2 |

**Order.** 15506 first and alone; the consult on A1 runs meanwhile. Wave 1: 15501, 15502, 15503, 15504. Wave 2: 15505, 15507, 15508, 15509. Then 15510.

**Shared files.** AE, `ApprovalResponses.cs` and TO: 15504, 15508, then 15510. SP and US: 15509 alone. VSE: 15503 alone. SE: 15506 alone. `openapi.json`, `api-types.ts`, `docs/FRONTEND.md`, registers and ADR notes: the Orchestrator only.

**To keep the sprint medium,** if something must go: first A3, then 15510. C1 is not split: 15506 is not merged to the main branch without the row in 15509. Part D and B1 to B3 are not cut.

**Not in this sprint.** The leader's "Normtimer" and the tile "Norm-opfyldelse" also ignore absence (AE:1263-1270, TO:980-985). The Orchestrator registers it now, with an open product question: the overtime figure beside it comes from the same number (AE:1531) and would change too. Part-month vacation (QUAL-308) gets its own refinement.

## Open Questions

*One at a time, each as its own text.*

### Question 1: which days count in the yearly difference?

The yearly overview shows, month by month, how far a person is above or below their norm. Today it charges every weekday in the current month, also those that have not come. On 3 December a full-time employee is about 130 hours behind, although nothing is wrong. Skema counts only days where something is known: work, absence, a closed day, or a blank day the person accepted on sending.

| Option | On 3 December, with 1 and 2 December worked in full | Good | Bad |
|---|---|---|---|
| **A. The same days as Skema** | 0 | The two screens always agree | A finished month never sent, with ten blank days, shows no shortfall |
| B. Every weekday up to and including today | About −7 (today not yet filled in) | Forgotten days are visible | Differs from Skema until the month is sent. Every morning starts with a minus |

**Recommendation: A.** Two screens with different figures for the same month is the very error being fixed. The person is warned about blank days on sending, and from then on they count. *Unanswered: A is built.*

### Question 2 (open since S154): is the leader told that a month was sent with blank days?

A person can send a month with blank weekdays behind them after a warning. The hours are then missing in their flex. The leader can see hours missing in the opened month, but not that the person knew and accepted it. Example: Anna sends March with four blank days.

| Option | The leader sees | Good | Bad |
|---|---|---|---|
| **A** | "4 tomme dage" in the list, and the dates in the opened month | Can ask Anna before approving | One more mark in the list |
| B | Nothing more than today | Nothing to build | Easily approved without being noticed, above all when approving many at once |
| C | As A, plus a confirmation when approving, also for many at once | Cannot be missed | One more click every time; such dialogs are soon clicked away |

**Recommendation: A.** It gives the knowledge where the decision is made, without slowing the ordinary month. *Unanswered: nothing is built, and it moves to a later sprint.*

### Question 3: may an HR user handle their own vacation settlement?

At year end the system settles a person's vacation: what is carried over, paid out or lost. HR can decide, reverse and mark such settlements, and record agreements to carry days over. Today an HR user can do this for themselves. Example: Bo in HR has five days that would lapse, and chooses for himself that they are carried over. You have ruled that nobody changes their own pay inputs, but in S148 the reversal of one's own settlement was left open.

| Option | What it means | Good | Bad |
|---|---|---|---|
| **A. All five actions are closed for oneself** | A second HR user or an administrator does it | One rule that is easy to explain. The trail always shows two people | An institution with one HR user needs an administrator for that person |
| B. Only the reversal is closed | Bo can still decide his own five days | Smallest change | The action that matters most stays open |
| C. None | As today | Nothing to build | One person decides about their own money, seen only in the audit trail |

**Recommendation: A.** It follows the rule you have made for other pay inputs. *Unanswered: A is built. It only tightens access and is easily reversed.*

**Answered already, so not asked:** own sent month (OQ-1a), reason on rejection (`SYSTEM_TARGET.md:198`), more than one top manager (ADR-035), who appoints an acting manager (the acting route's existing rule).

## Assumptions

1. The database is reseeded. Nothing cleans up hours already stored on made-up codes.
2. "The employee's organisation" in C1 is the current one, as in Skema's own project list.
3. The yearly difference is information. No pay follows from it, and payroll is not changed.
4. The deadline remains month end plus 5 days, the provisional rule from 2026-09-08.
5. The administration of roles is not touched; Statens Brugeradministration and single sign-on come before go-live.

## Acceptance Criteria

*"Red first": the test is shown to fail on `c50530d1`. "GUARD": it passes there too, and must keep passing.*

| # | Criterion | Test |
|---|---|---|
| A-1 | A finished month with 15 full vacation days and the rest worked to the norm shows difference 0, and "Fravær medregnet" shows 111. Red first | `YearOverviewTests`, `ArsoversigtPage.test.tsx` |
| A-2 | Three figures agree for one month: the yearly overview, Skema's month total, and **the engine's flex movement** through `evaluate-timeline`. All are also held to one hand-computed figure. The month has work, vacation, unpaid leave, a whole care day, a closure day, a part and a full customary day (the full one with nothing registered), a day above the credit cap, an accepted blank day, and changes of flex membership and of agreement in the middle. It has no other blank day, because payroll charges those and option A does not. Red first | `YearOverviewTests`, `useSkema` test, and a screen-against-engine test after `ScreenMonthNormTests` |
| A-3 | (Question 1 = A) On 3 December with two days worked in full, December shows 0. Red first | `YearOverviewTests`, fixed day |
| A-4 | A month where a person starts on the 15th shows the sum of the known days, as Skema does. A month wholly outside the flex scheme shows "–". "Arbejdstid" is unchanged by absence. First part red first | `YearOverviewTests`, `ArsoversigtPage.test.tsx` |
| A-5 | A year with absence on 60 days makes no more settings reads than one with absence on a single day | regression test that counts reads |
| A-6 | After a saved vacation day, the vacation card, the absence figures and the rest warnings are new without changing month. Red first | SkemaPage test |
| A-7 | Five quick edits give one round of reads. The old figures stay visible meanwhile, and a value being typed is not overwritten | SkemaPage test |
| A-8 | A second save answered while the first round is held gives a new round. When the first round answers last, the newer figures stay. Red first | SkemaPage test, held reads |
| A-9 | A failed re-read says so, and "Prøv igen" works. The save still counts as stored. Red first | SkemaPage test |
| A-10 | "Godkend måned" pressed while re-reads hang or have failed: it is sent if the saves are stored, and stopped if a save was refused or is unanswered | SkemaPage test, held reads |
| A-11 | March's read hangs after a failed send, and the person opens April. When March answers, no dialog opens and April is unchanged. The same for the reads after a reopening and a row change, and for A2's reads. Red first for the dialog | SkemaPage test, held reads |
| A-12 | A read that never answers after a failed send, a reopening, "Læs måneden igen" or a row change releases the page after 15 seconds with a message. Red first | SkemaPage test, simulated clock |
| A-13 | A refused save with two cells names both, with row, date and value. Seven cells give five and "og 2 mere". A cleared cell is called "fjernet", and clock times are named as such. Red first | SkemaPage test |
| A-14 | A cell where something newer was typed is called not saved and never put back, and the newer value stays. The same for clock times. Red first | SkemaPage test |
| A-15 | `SkemaPage.hoursRestore.test.tsx:905-990` (no sending after a refused save) stays green, unchanged. GUARD | same |
| B-1 | A leader, and an HR user without access to their own organisation, reopens their own sent month: 200, draft, audited. Red first | approval regression test |
| B-2 | Own month, for Employee, leader and HR. Missing version 428; old version 412; approved 403; sent to payroll 409; somebody else approves in between: 403, 409 or 412, and the approval stands. A departed or deactivated person gets 403 with the departed sentence, never 422. In every case nothing is written. GUARD, except that a leader, and HR without access, get 403 today where 409 or 412 is asked | same, one row per role and case |
| B-3 | Another's month. A person with the Employee role is refused also when they are recorded as the approver. A leader who is the approver, and HR with access, reopen another's *approved* month: 200. Missing and old version, and a month sent to payroll, are refused. GUARD | same |
| B-4 | "Genåbn" is not shown on one's own approved month. Red first | SkemaPage test |
| B-5 | A rejection with an empty reason, only spaces, or 1001 characters gives 400, and period, event and audit are untouched. 1000 characters pass, and spaces around the text are not stored. Red first | approval regression test |
| B-6 | With an empty reason *and* another error, the other error is answered: missing version 428, wrong status 409, no access 403. With an empty reason and an old version: 400 | same |
| B-7 | In both dialogs reject is off until there is text, and "valgfri" is gone. Red first | TO and FL tests |
| B-8 | March shows 5 April; a stored deadline that differs wins over the computed one. Red first | team overview regression test, TO test |
| B-9 | (Question 2 = A or C) A month sent with four blank days shows the mark and the four dates; a month not sent shows and returns nothing | team overview regression test, TO test |
| C-1 | Hours on an unknown project, a closed one or another organisation's: 422 with date and code, nothing in the save stored. Red first | Skema save regression test |
| C-2 | Clearing works on an unknown project, a closed one and a former organisation's. In a sent or approved month, one sent to payroll, or outside employment, clearing is refused as today. GUARD | same |
| C-3 | Hours on each of the three kinds of project appear with their code, cannot be changed and can be removed. Red first | SkemaPage test |
| C-4 | A pre-approval from and to the same day is created and found for that day. End before start: 400. Red first | overtime regression test |
| C-5 | HR in organisation X lets vacation lapse for a person in Y: the audit row has X for the actor and Y for the target. Red first | settlement regression test |
| C-6 | With two top managers in the organisation, a third person's approver can be removed. Red first | reporting-line regression test |
| C-7 | A 409 on removal never says "øverst i linjen" | ApproverSection test |
| D-1 | In each of the five services every route has a named rule and does not allow anonymous access, or is one of the exact six. An added route with no rule makes the test fail, and so does one with both a rule and anonymous access | route test per service |
| D-2 | A real route with no rule: GET and POST both answer 401 without login. Red first | per service |
| D-3 | Login and the five `/health` answer without login. GUARD | same; CI's container start |
| D-4 | Without login: GET and POST to an unknown address, a known address with the wrong method, and one with the wrong content type. Same answer, log lines and audit rows as on `c50530d1`. GUARD | all five services |
| D-5 | HR posting `relationship: ACTING`: 400, no line, event or audit row. So does an administrator, and an unknown value. Empty and `PRIMARY` work. Red first | reporting-line regression test |
| D-6 | (Question 3 = A) Reversal, decision, transfer agreement and reconciliation: 403 with the settlement sentence on one's own record, for HR, local and global administrator, also without a version header. Nothing written, one warning logged. Another HR user is not refused by this check. Red first | settlement regression tests, one row per door and role |
| D-7 | Request for payout on leaving, on oneself. Departed: 403 as today. GUARD. Active: 403 instead of 404 or 422; the test says that no request could be made before either | `TerminationPayoutRequestEndpointTests` |

## Risks & Conflicts

- **A1 is a third place that adds up a day** (payroll, Skema, now the server). A-2 now holds all three to one figure, so a changed payroll rule turns a test red.
- **A2 adds reads after saves**, and the month read is heavy. One round per burst limits it. The planner checks the performance register for the page's current budget.
- **A2 to A4 touch SkemaPage's save and send order**, the code that produced most review findings in S152 to S154. That is why 15509 is alone in those files. A-8 to A-12 and A-15 are the fence.
- **C1 can turn many tests red** that only used an arbitrary code. That is why it goes first. Only the test data changes, never an expected result.
- **D1 stops every container from starting** if one `/health` is missed. D-3 catches it.
- **ADR text:** ADR-035 line 43 says the one-top rule is gone, while line 78 still mentions columns kept for it. The Orchestrator adds a note; no decision changes.

## Points for the Orchestrator

1. **Ruling 4, the employed-month bound on one's own month.** The ruling asks for it for every role. In the code it never fires there (B1). Drafted: no call is added, and B-2 pins the outcome. Adding the call would be a check no test can turn red. *To confirm.*
2. **Ruling 1** holds, with one addition: 405 and 415 need the same exemption as unknown addresses (D1, D-4).

## Readiness

**READY for planning**, once point 1 is confirmed. Questions 1 and 3 have defaults; only 15510 waits, for Question 2. The design consult on A1 comes before 15507, and a security consult on D1 before 15501.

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
| Draft 1 | 2026-12-24 | First version (`REFINEMENT-s155.md`) |
| Draft 2 | 2026-12-24 | Rulings 1 to 12 of `rulings/step4-c1.md`. D1: unknown addresses answer as today. D3 is now Question 3. B1: the checks of both paths side by side. A2 to A4: rules for late answers. A1: the engine as third leg, and a row for counted absence. 15506 first. The leader's list is out |
