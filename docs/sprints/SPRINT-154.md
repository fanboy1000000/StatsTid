# Sprint 154 — the send warning, the project page and a complete audit trail

| | |
|---|---|
| **Status** | **OPEN 2026-12-23.** All server work and all pages are merged, except the leader's view. One question is with the owner (does the leader see the accepted blank days). |
| **Theme** | A blank weekday warns instead of blocking; the project page works on the organisation the person chose; the audit page shows every change. Findings: QUAL-335, QUAL-336, QUAL-283, QUAL-315, QUAL-316, SEC-080, SEC-048. |
| **Requirements** | `.claude/plans/s154/refinement/`. Rulings: `.claude/plans/s154/rulings/`. |
| **Predecessor** | S153, closed 2026-12-23 at `2dc05fed`. |
| **Base commit (Step 7a)** | `2dc05fed`, S153's close commit. |
| **Orchestrator model** | Opus 5.6 seat, never switched. Drafting: `planner`. Judgment: `reviewer` on Fable 5.2, the floor. Implementation by role name. External lens: Codex. |

## Plan Review

Requirements: `REFINEMENT-s154-r2.md`. Plan: `.claude/plans/PLAN-s154.md`. No `(unproven)` note is carried without an owner in the plan.

| Review | Codex | Fable | What changed |
|---|---|---|---|
| Refinement, cycle 1 (r1) | BLOCKED (2/5/4): what a blank day costs; cutting audit work | APPROVED-WITH-WARNINGS (0/5/9) | `step4-c1.md`; r2 |
| Refinement, cycle 2 (`6085b4cc`) | APPROVED-WITH-WARNINGS (0/3/2) | APPROVED (0/0/4) | `step4-c2.md` |
| Plan, cycle 1 (`bc8ce949`) | APPROVED-WITH-WARNINGS (0/6/1) | APPROVED-WITH-WARNINGS (0/2/10) | `step0b-c1.md`; draft 2 |
| Plan, cycle 2 (`b3f730e6`) | APPROVED-WITH-WARNINGS (0/1/1) | APPROVED-WITH-WARNINGS (0/1/3) | Wording in K3, K4, K6 and risk 6; drafts 2a and 2b |

## Task ledger

| Task | Outcome | What |
|---|---|---|
| TASK-15400 | DONE (Orchestrator, a CI file and one tool). Step 5a cycle 1: Codex APPROVED, Fable APPROVED-WITH-WARNINGS, the warning corrected. Run `51436002978` (PR #119, `27e7ea79`): all ten parts green, 4206 tests as before, the slowest part 21 min 30 s against 3 h 1 min. That run's documentation check was red only because this log did not exist yet | CI runs the regression tests as ten parts |
| TASK-15401-T to 15411-T, 15413-T, 15414-T | DONE (`test-qa`): each written before its code. The first six were red in CI-1 for the predicted reasons, apart from two set-up faults in the tests, corrected (`55631830`, `94dc8a57`) | CI-1: run `51450174213`, PR #120: 6848 passed, 154 failed, all new tests |
| TASK-15401 | DONE (`backend-infrastructure`), merged `4db67bc9`. Step 5a: Codex and Fable approve. Database 100 of 100 | Projects by organisation, with events and audit rows |
| TASK-15402 | DONE (`backend-infrastructure`), merged `5c16444c`. Step 5a: both approve. Database 65 of 65. Declared deviation: two test cases added by the implementer | The audit page's dates are Danish days |
| TASK-15403 | DONE (`backend-infrastructure`), merged `b7d20fef`. Step 5a: Codex APPROVED, Fable APPROVED-WITH-WARNINGS (led to 15413). Database 34 of 34 | The access log says what the caller got |
| TASK-15404 | DONE (`payroll-integration`), merged `f1705c0c`. Step 5a: both approve. Database 25 of 25 | Payroll's audit rows carry the employee's organisation |
| TASK-15405 | DONE (`backend-infrastructure`), head `ed210e07`, merged `628a68c5`. Step 5a: Codex APPROVED-WITH-WARNINGS (met), Fable APPROVED. Database 99 of 99, 18 of 18 after the last tests | A month with blank weekdays can be sent when they are accepted |
| TASK-15406 | DONE (`backend-infrastructure`), merged `785a31a1` and `dc8a8636`. Step 5a: Codex BLOCKED (a race recorded the wrong old leader); both approve in cycle 2. The race test red before the fix, green after | A change of leader is on the audit page |
| TASK-15407 | DONE (`ux`), head `e180eedd`, merged `6bb1915c`. Step 5a: Codex BLOCKED in cycles 1 and 2 (a failed save nobody was told about; a lock of up to 30 seconds), both approve with warnings in cycle 3; the last fix (`e180eedd`) read by the Orchestrator, Step 7a covers it. The Orchestrator changed one line of the tests: the ban on "null" spares "Annuller" | The project page works on the chosen organisation |
| TASK-15408 | DONE (`ux`), merged `d9845e7b`. Step 5a: both approve in cycles 1 and 2 | The audit page's error in Danish |
| TASK-15409 | DONE (`ux`), merged `87da615b` and `f0de6053`. Step 5a: both approve with warnings in cycle 1; cycle 2 Fable APPROVED, Codex APPROVED-WITH-WARNINGS (met). Its focus change broke the wage type page; found by 15411's full run, corrected at `62c0bb37` | The dialog for blank days |
| TASK-15410 | DONE (`ux`), head `acdc9c19`, merged `fb17a170`. Step 5a: both approve with warnings in cycle 1; cycle 2 Codex BLOCKED (a save without an answer was told as not saved); both approve with warnings in cycle 3. The Orchestrator corrected one test line after it (`acdc9c19`). M27 and M28 caught. vitest 2480 | The month page |
| TASK-15411 | DONE (`ux`), merged with 15408. Step 5a: both approve in cycles 1 and 2 | HR sends a leaver's last month with blank days |
| TASK-15412 | DEFERRED: not built, it waits for the owner's answer to question 2 (QUAL-358, ROADMAP) | The leader's view |
| TASK-15413 | DONE (`api-integration`), head `66bbaaa7`, merged `4388b46e`. Step 5a: both APPROVED in cycle 2. Database 28 of 28; two more tests red before the last fix | Opened by 15403's review: a request the caller gave up on ends as cancelled |
| TASK-15414 | DONE (`backend-infrastructure`), head `d6ec315f`, merged `ae8c9f01`. Step 5a: Codex APPROVED-WITH-WARNINGS (met), Fable APPROVED. Database 35 of 35 | A blank project code or name is refused |

| TASK-15415 | DONE (`ux`), head `1a7c91b9`, merged `02080b88`. Three tests red before the fix; vitest 2604. Reviewed at Step 7a cycle 2 | Step 7a: a sent month and a renamed project are shown as such before the next read |

## Step 7a

| Review | Codex | Fable | What changed |
|---|---|---|---|
| Cycle 1 (`56f1ef7d`) | APPROVED on the server; APPROVED-WITH-WARNINGS on the pages (0/2/0) | APPROVED-WITH-WARNINGS (0/5/7), all about documents | TASK-15415; the documents, one fixed error text and one more date test |

The rules check (Constraint Validator) passes, apart from files outside a task's own list. The Orchestrator allowed three of them on the way: a spelling in `ProfileEditor.tsx`, a comment in `FlexCapExceptionAction.tsx` and the wait in `App.opfoelgningRoute.test.tsx`. The other two are style sheets of the task's own pages.

### Unproven notes

| Note | Outcome |
|---|---|
| 15400: parts balanced by count; classes of one fixture in different parts; ten jobs fetching images | Refuted as problems by three full runs: all ten parts green each time |
| 15401: the tiebreak in an employee's own order had no test | Closed: a test and its deliberate error in 15414 |
| 15402: no range over several days | Closed: `RangeOverSeveralDays_HoldsBothEndDays` |
| 15403: a cancelled line drops the manifest's id | Proved by reading, small: QUAL-BF-023 |
| 15405: three set-ups in the tests | Proved right: 99 of 99 on the database |
| 15406 N1: the time of a large import | Open: QUAL-BF-026 |
| 15406 N5: the guard accepts any insert that gets the id | Open: QUAL-355 |
| 15407 N-6, N-11, N-12 and 15410 N5: not seen in a browser | Open: QUAL-BF-025 |
| 15408 and 15411: a refusal nobody can read | Closed: the general sentence, with a test |
| 15409: "du" on the month page | Refuted: the page takes the person from the login |
| 15409: a dialog inside an alert dialog | Refuted: the frontend has no alert dialog |
| 15410 N2 and N8 | Closed in cycles 1 and 2 |
| Step 7a N7: a day emptied after the send | Open, not found: no route seen that removes a registration from a sent month. The same kind as QUAL-BF-017 |

## Told, not asked

- A regression test marked as skipped now turns CI red. There are none today.
- A project's blank code or name is refused; a request the caller gives up on is logged as cancelled; HR's dialog names the person (TASK-15413, 15414 and the rulings in `5a-w1.md`).
- Findings registered: QUAL-355 to QUAL-358, QUAL-BF-023 to QUAL-BF-027, SEC-085.
