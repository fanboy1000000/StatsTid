# Sprint 153 — nothing is lost on the way to payroll

| | |
|---|---|
| **Status** | **CLOSED 2026-12-23** (opened the same day). Every task is merged. **K is `600569b2`.** CI-4 on K is green on all seven jobs; Step 7a ended with both lenses APPROVED in cycle 3. **The owner's test run on the other machine was not done,** by the owner's decision; it is not carried further. |
| **Theme** | Payroll delivery: a month can be locked with nothing sent, a repeated export is refused, and a correction's lines exist only in the HTTP answer. Findings: QUAL-305, QUAL-306, QUAL-258. |
| **Input** | `.claude/plans/s153/INPUT-payroll-delivery.md`: the approach and criteria moved out of S152, with the rulings from its first review. |
| **Owner rulings in force** | 2026-12-22 (S152, OQ-3): two sprints, payroll delivery is S153. 2026-12-23: S152 closed without the owner's test run. 2026-12-23, S153: **OQ-1 = B**, HR sees what payroll has not received in a tile, own organisations only; **OQ-2 = b**, nobody corrects their own month, another GlobalAdmin must. Standing: reseed, never migrate; fix now or later is told, not asked. |
| **Predecessor** | S152, closed 2026-12-23 at `533f2b31`. |
| **Base commit (Step 7a)** | `533f2b31`, S152's close commit. |
| **Orchestrator model** | Opus 5.6 seat, never switched. Drafting: `planner`. Judgment: `reviewer` on Fable 5.2, the floor. Implementation by role name. External lens: Codex. |
| **Baseline** | S152's CI-5 on `45640eaf`; measured again at the first gate, never carried forward. |
| **Test Verified** | **CI-4 GREEN,** run `51397471858` on K `600569b2` (2026-12-23), all seven jobs, read from the job logs: Unit 2648 · DemoSeed 222 · Regression 4206, none skipped · Smoke 14 · vitest 167 files / 2340 · browser tests 8 / 8. **Not run for S153:** the test panel's own tests (38) and the hand checks in `.claude/plans/s153/OWNER-RUN.md`. |

## Carried in from S152

- **QUAL-346** first: two clock-time test gaps and two loose sentences (TASK-15300).
- **The owner's test run** on the other machine, not done in S152: `.claude/plans/s152/OWNER-RUN.md`, both parts, with S153's own run.

## Entropy Scan Findings

At `533f2b31`, 2026-12-23:

- **CLEAN:** no `FindFirst("scopes")` in `src/`; the rule engine references only SharedKernel and Auth; no worktree or evidence branch left from S152; the documentation check passes.
- **DEBT:** the old untracked plan drafts from S145, S146 and S152 remain in the main checkout. None is source code.

## Plan Review

Requirements: `.claude/plans/s153/refinement/REFINEMENT-s153-r3.md`. Plan: `.claude/plans/PLAN-s153.md`. Rulings: `.claude/plans/s153/rulings/`.

| Review | Codex | Fable | What changed |
|---|---|---|---|
| Refinement, cycle 1 (`fbebebcd`) | BLOCKED (1/5/2) | APPROVED-WITH-WARNINGS (0/6/10) | `step4-c1.md` |
| Refinement, cycle 2 (`be9ac64a`) | APPROVED-WITH-WARNINGS (0/2/1) | APPROVED-WITH-WARNINGS (0/1/5) | `step4-c2.md`; r3 |
| Plan, cycle 1 (`ec203477`) | BLOCKED (1/5/1): the sender could choose a message already delivered | APPROVED-WITH-WARNINGS (0/5/9) | `step0b-c1.md`; draft 2 |
| Plan, cycle 2 (`59253e9a`) | APPROVED-WITH-WARNINGS (0/1/0) | APPROVED (0/0/2) | Evidence for tests only CI can run; a marker range; two sentences in the owner's run |

`(unproven)` notes carried: CI-1's exact list of red tests (it is built from the test reports); one refused message holds that employee back (chosen, a register row at close).

ADR-034's amendment of 2026-12-23 was written before TASK-15310, as the plan requires.

**Codex's usage limit** stopped Step 5a for a few hours on 2026-12-23. No task was approved on one lens; the owner signed in again and the reviews were run the same day.

## Task ledger

| Task | Outcome | What |
|---|---|---|
| TASK-15300 | DONE (`ux`): merged `79d63c45` (branch head `d8eab272`). Step 5a: Codex two cycles, Fable three, the last APPROVED. Codex did not see the last small round, which closed its only warning. 2310 frontend tests green locally, CI-pending | QUAL-346 |
| TASK-15310-T to 15317-T | DONE (`test-qa`; 15317-T for the tile): each written before its code and red in CI-1 | CI-1: run `51322147468`, PR #115 |
| TASK-15310 | DONE (`payroll-integration`), head `685c4cdc`; merged `2ef5609e`. Step 5a: Codex and Fable APPROVED in cycle 1. Database: 23 of 23 on the head, 157 more on `0b85330b`; 7 need Docker | The message is saved with the lock |
| TASK-15311 | DONE (`payroll-integration`), head `2660ea17`; merged `13f09fdd`. Step 5a: Codex BLOCKED (a redirect counted as a receipt), both APPROVED in cycle 2. Three new tests red before the fix; the one mutation caught | The sender and the stand-in |
| TASK-15312 | DONE (`payroll-integration`), head `da37dbde`; merged `43d11d38`. Step 5a: both APPROVED-WITH-WARNINGS, rulings carried out. Database: 105 of 105 | Corrections part by part |
| TASK-15313 | DONE (`payroll-integration`), head `4deb2480`; merged `91106fc6`. Step 5a: Codex and Fable APPROVED-WITH-WARNINGS in cycles 1 and 2 (what the answer says when the database fails at the worst moment), both APPROVED in cycle 3 | Token, message, own month |
| TASK-15314 | DONE (`payroll-integration`), head `3da0800a`; merged `6b3c3731`. Step 5a: Codex BLOCKED (waiting payouts could still block a ready one), both APPROVED in cycle 2. Three new tests red before the fix; database 60 of 60 and 56 of 56 | A payout waits for its pay code; QUAL-351 |
| TASK-15315 | DONE (`payroll-integration`), head `a6955f05`; merged `5e2a81dc`. Step 5a: Codex APPROVED, Fable APPROVED-WITH-WARNINGS, rulings carried out. Database: 72 of 72; the one mutation caught | Særlige feriedage go one way only; QUAL-350 |
| TASK-15316 | DONE (`backend-infrastructure`), head `acb7b212`; merged `0be87ce4`. Step 5a: Codex APPROVED, Fable APPROVED-WITH-WARNINGS (the list read the whole inbox; an index), both APPROVED in cycle 2 | HR's list |
| TASK-15317 | DONE (`ux`), head `09f23c88`; merged `9d415d8e`. Step 5a: Fable APPROVED-WITH-WARNINGS (a failed read looked like "all received"), APPROVED in cycle 2 | The tile; QUAL-353 |
| TASK-15319 | DONE (`test-qa`): merged `53ea0bf1` and `600569b2`. No product code | The tests still owed, and the deliberate errors: every one is caught (below) |
| TASK-15322 | DONE (`payroll-integration`), head `f9b4f988`; merged `2141782d`; one follow-up in `K` by the Orchestrator. Five tests red before the fix, 19 of 19 after. Reviewed at Step 7a | Step 7a: a leaked connection, a saved correction's answer, one clock |
| TASK-15323 | DONE (`ux`), head `0be6bfba`; merged `04cc021d`. vitest 2340; six deliberate errors caught. Reviewed at Step 7a | Step 7a: HR's payroll list reads again when opened; the empty list's sentence |
| TASK-15324 | DROPPED: a reserved number, not needed | |
| TASK-15320 | DONE (`backend-infrastructure`), head `d240c3e0`; merged `59e1d375`. Step 5a: Codex and Fable APPROVED | Opened during Step 5a: nobody records their own month as corrected; QUAL-352 |
| TASK-15321 | DONE (`backend-infrastructure`), head `29b0bb24`; merged `bbd28aa2`. Read by the Orchestrator; Step 7a covers it. Database: 53 of 53 | The refusal's sentences in one place (Step 5a of 15320) |
| TASK-15318 | DONE (`ux`), head `813a5470`; merged `a1635524`. Step 5a: Fable APPROVED | HR's text |

## What is true now

- **A month cannot be locked with nothing sent.** The message to payroll is saved in the same step as the lock. A sender in the payroll service delivers it, tries again with growing pauses, and keeps each
  employee's messages in order.
- **Exporting the same month again is safe.** It answers with the same export id and where the message stands. Changed lines are still refused.
- **Corrections reach payroll,** part by part when a month was split, each with its own message. A repeated call with the same token gives the stored answer.
- **Nobody corrects their own month,** in payroll or in HR's work list.
- **A holiday payout without a pay code waits** and is prepared when the code comes. Særlige feriedage go one way only, by machine or by hand.
- **HR sees what payroll has not received** in the tile "Ikke modtaget af løn", own organisations only.

**Not true yet:** prepared holiday payouts are not sent to payroll, because their pay codes are still placeholders (ADR-033, QUAL-350). The receiver is a stand-in, not a real payroll system (QUAL-354 lists what to decide first).

## Evidence

| Run | Commit | Result |
|---|---|---|
| CI-1 `51322147468` | `de4473d8` | Red as planned: 43 Regression tests and 3 smoke tests, each with the expected text. The rest green (`.claude/plans/s153/ci-1.md`) |
| CI-2 `51344256874` | `b2140594` | Green on all seven jobs; the first proof of the whole journey to payroll in Docker |
| CI-3 `51373405776` | `2141782d` | Green on all seven jobs: Unit 2648, DemoSeed 222, Regression 4204 (3 h 1 min), none skipped |
| CI-4 `51397471858` | **K `600569b2`** | Green on all seven jobs: Unit 2648, DemoSeed 222, Regression 4206 (3 h 1 min), none skipped; Smoke 14; vitest 2340; browser tests 8 |

**Deliberate errors: 211 in the plan's list and 5 for Step 7a's fixes, every one caught in the end** (`.claude/plans/s153/reports/15319.md`). Three were missed at first. The product was right each time, and
each got a test, then was run again and caught: the log line for each try, the 30 second minimum before a waiting payout is tried again, and the hand route's check for a payout already prepared.

## External Review (Step 7a)

Base `533f2b31`. Rulings: `.claude/plans/s153/rulings/step7a-c1.md`.

**Cycle 1 at `bb4a9006`.** Codex in two parts, payroll (1 warning) and screens (1 warning); Fable 2 warnings, 7 notes. No BLOCKER. Neither found a line reaching payroll twice, never, out of order or with a wrong amount.

- **WARNING, fixed (Codex; older than S153):** a payout that gave up waiting for its lock kept its database connection. Enough of them could have stopped the sender.
- **WARNING, fixed (Fable):** a saved correction could be answered with a server error and no way to its answer.
- **WARNING, fixed (Codex):** HR's tile kept the number from when the page was opened.
- **WARNING, fixed (Fable):** "Alt er modtaget af løn." was said while prepared payouts are not sent. Now "Alle eksporterede måneder og rettelser er modtaget af løn."
- **NOTES:** one clock for the export's time, fixed; records corrected; the rest ruled.

**Cycle 2 at `2141782d`.** Fable APPROVED (4 notes). Codex APPROVED-WITH-WARNINGS (1): the run sheet; refuted, and withdrawn by Codex in cycle 3. Codex was stopped for an hour by its usage limit and asked again; nothing was approved without it.

**Cycle 3 at `600569b2`, K.** Both lenses APPROVED. Notes: the run sheet's timed steps (fixed on the owner's branch and here); a failure while closing could hide the first error, `(unproven)`, left.

## Told, not asked

- "Måned/år" became "Periode" in HR's list, and the empty list's sentence was changed at Step 7a.
- Opening the list reads it again; there is no timer and no reading again when the window gets focus.
- The sprint grew by TASK-15318, 15320, 15321, 15322 and 15323, all from reviews.

## Close

- **The owner's test run:** not done. The owner decided on 2026-12-23 to continue without it, for S152 and S153 both. CI proves the journey to payroll in Docker and the approval in a real browser. **Seen by no one in a real browser:** HR's tile while payroll is down, S152's clock-time order, and the test panel's 38 tests on this version. `s153-owner-run` (`c2c14665`) and `.claude/plans/s153/OWNER-RUN.md` stay valid if someone wants to run them.
- **Open from this sprint:** QUAL-350, QUAL-351, QUAL-353 and QUAL-354. **For later, no hurry:** may a GlobalAdmin *dismiss* their own month in the work list?
