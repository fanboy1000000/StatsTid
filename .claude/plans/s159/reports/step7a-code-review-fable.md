reviewed-by-model: claude-fable-5-2
verdict: APPROVED-WITH-WARNINGS
reviewed-against-commit: cb08154aedb194412ee976abc3269ab8d097cb08
counts: 0 BLOCKER / 1 WARNING / 4 NOTE

Read-only review of the code half of `git diff d93f1101 cb08154a`; nothing was built or run. No file under src, tests, frontend, docker, docs/api or docs/generated changed after `14727f01`, so the green CI run named in the sprint log covers this code.

WARNING: The year overview still says "Til udløb 5 dage" for a year where the employee owes days
In plain words: Rulings 39 C2 and 40 fixed the monthly balance for a vacation year that waits for review. The year overview's own vacation row was not changed. The employee reads "you took 2.52 days too many" at the top of the page and "5 days about to lapse" in the December column below it.
Invariant / Trade-off: Domain correctness; the owner's "the employee must not read 0 or settled where days are owed", and ruling 40's own reason ("its recorded number would say 5 days left to somebody who owed days").
Location: `C:\Users\b200895\source\repos\StatsTid\src\Backend\StatsTid.Backend.Api\Endpoints\BalanceEndpoints.cs:1314-1343` and `C:\Users\b200895\source\repos\StatsTid\frontend\src\pages\ArsoversigtPage.tsx:537-543`.
Concrete case: Criterion 26. Earned 25, brought in 5, taken 20, a `YEAR_END` row in `PENDING_REVIEW` with 5 flagged; the hire date is then corrected to 1 March 2026 (earned 12.48, owes 2.52).
- `GET /summary` gives the employee −2.52 with `forfeitPending` false.
- `GET /year-overview?year=2026` gives the vacation category `expiring: 5`, `forfeitPending: true`, `daysOwed: 0`, because `DaysOwedOnce` judges only `TERMINATION` rows.
- The page then shows "Til udløb 5 dage" under the debt line.
- `YearWaitingForReview_EmployeeAndHrSeeTheDebt_TheLeaderTheRecordedNumber` asserts only the summary, so nothing pins the overview.
Fix: In the category block, for a non-leader read of VACATION, use the same `DebtShownAsync` result as the summary (the overview already reads the cases a few lines later; read once and reuse). Add the overview to the criterion 26 test.
If we skip it: The one page built to tell the employee about the debt contradicts itself in the case the owner named.

NOTE: A withdrawn claim can be withdrawn again
In plain words: At 0 days owed with a stored `WITHDRAWN` decision, a second `WITHDRAWN` is accepted.
Invariant / Trade-off: Auditability (noise only).
Location: `C:\Users\b200895\source\repos\StatsTid\src\Backend\StatsTid.Backend.Api\Endpoints\VacationDebtEndpoints.cs:158-163`; `VacationDebt.StateOf` returns `WITHDRAWN` as a case at 0.
Concrete case: Claim, debt falls to 0, withdraw (version 2). `PUT` with `WITHDRAWN`, the same cause and `If-Match "2"` returns 200, version 3, and a second `VacationDebtDecided` event. The state table allows a withdrawal "only after a claim". The screen offers no button for it, so only a hand-made call reaches it.
Fix: Refuse (422) when the stored outcome is not `CLAIMED`; one test row.
If we skip it: An extra audit row and event that say nothing new.

NOTE (unproven): A leaver's leaving year under a vacation rule that grants the whole year at once shows no debt
In plain words: The debt reader takes "earned" from the year-end valuation, which stores the full quota for an `IMMEDIATE` rule whatever the last day; the termination settlement always counts to the last day.
Invariant / Trade-off: Domain correctness.
Location: `C:\Users\b200895\source\repos\StatsTid\src\Infrastructure\StatsTid.Infrastructure\VacationSettlementService.cs:1950-1954`, used by `VacationDebtReader.cs:185`.
Concrete case: Ali (last day 31 January, 15 days taken) under an `IMMEDIATE` VACATION config: earned 25, no case, where the rule gives 4.60 owed. Every seeded VACATION row is `MONTHLY`, so it does not happen today.
Evidence that would prove it: `POST` of a new VACATION config with `accrualModel: IMMEDIATE` being accepted (`EntitlementConfigEndpoints.cs:244` copies the body; I did not find a refusal).
Fix: Have the reader value a leaver's year by the last day regardless of model, or refuse `IMMEDIATE` for VACATION in the config endpoint.
If we skip it: A debt is silently missed if such a rule is ever created.

NOTE: The mixed-role list test looks only at `items`
In plain words: A person leaked through scope but not computable would land in `cannotCompute`, which the test does not read.
Invariant / Trade-off: Security (test strength).
Location: `C:\Users\b200895\source\repos\StatsTid\tests\StatsTid.Tests.Regression\Security\MixedRoleScopeLeakTests.cs:419-423`.
Concrete case: Remove the org filter from `CandidatesSql` and delete the target's profile: the name leaks under `cannotCompute` and the test stays green. With the seed as written the person is computable, so the test does fail on a plain leak today.
Fix: Assert the id is in neither array.
If we skip it: A narrower leak could pass unnoticed later.

NOTE: What I checked and found sound
In plain words: The areas the brief named hold, apart from the warning above.
Invariant / Trade-off: Security, auditability, domain correctness.
Location: `VacationDebtEndpoints.cs`, `VacationDebtReader.cs`, `VacationDebtDecisionRepository.cs`, `VacationDebt.cs`, `AccrualMath.cs`, `VacationSettlementService.cs:825-916`, `VacationSettlementEndpoints.cs:749-759`.
Concrete case: none; this records what holds.
- **Who may read and decide:** the list filters on the person's current organisation with the HR floor. The `PUT` checks scope including leavers, then own case, then the organisation again under the person's lock. A leader, HR elsewhere and the mixed-role token get 403. The audit page is HR-or-above, so a leader cannot see the decision there.
- **Concurrency and audit:** version, the three numbers, the outcome rule and the waiver check are all read after `EmployeeConsumptionLock`, which the waiver and hire-date edits also take. Row, audit row, event and projection share one transaction. `TwoAtOnce` and `OutboxFails` would fail if that broke.
- **The reason:** it is absent from the event, the projection, the employee's overview and the reader's own row on HR's list.
- **One rule:** list, decision, overview and balance all go through `VacationDebtReader` and `VacationDebt`. The pre-filter on the lowest quota can only set a year aside, never find a debt, because `EarnedToDate` only grows with the quota.
- **Numbers changing afterwards:** any of the three differing gives `CHANGED`; the unit table covers every row of the state table.
- **People without debt:** the only settlement change is a leaver's earlier year with nothing left, now `SETTLED` with 0 days and no event. Five days left still waits for review, pinned by a guard that is green on the base.
- **`noLiveRules`:** it only switches the existing fail-closed throw on for leavers; the reader uses nothing but `Earned` from the snapshot.
- **The month rule:** `LastDayCounted` handles hire and leaving inside a month and future months correctly, and month-end, year-end and last-day callers get the same figure as before.
Fix: none.
If we skip it: nothing.
