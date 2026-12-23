# Sprint 153 — nothing is lost on the way to payroll

| | |
|---|---|
| **Status** | **OPEN 2026-12-23, on branch `s153-payroll-delivery`.** Every test is written; the code tasks are being built and reviewed. Nothing merges before CI-1 has confirmed the red tests. |
| **Theme** | Payroll delivery: a month can be locked with nothing sent, a repeated export is refused, and a correction's lines exist only in the HTTP answer. Findings: QUAL-305, QUAL-306, QUAL-258. |
| **Input** | `.claude/plans/s153/INPUT-payroll-delivery.md`: the approach and criteria moved out of S152, with the rulings from its first review. |
| **Owner rulings in force** | 2026-12-22 (S152, OQ-3): two sprints, payroll delivery is S153. 2026-12-23: S152 closed without the owner's test run. 2026-12-23, S153: **OQ-1 = B**, HR sees what payroll has not received in a tile, own organisations only; **OQ-2 = b**, nobody corrects their own month, another GlobalAdmin must. Standing: reseed, never migrate; fix now or later is told, not asked. |
| **Predecessor** | S152, closed 2026-12-23 at `533f2b31`. |
| **Base commit (Step 7a)** | `533f2b31`, S152's close commit. |
| **Orchestrator model** | Opus 5.6 seat, never switched. Drafting: `planner`. Judgment: `reviewer` on Fable 5.2, the floor. Implementation by role name. External lens: Codex. |
| **Baseline** | S152's CI-5 on `45640eaf`; measured again at the first gate, never carried forward. |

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
| TASK-15310-T to 15317-T | written, each before its code (`test-qa`; 15317-T for the tile) | CI-1 is the evidence run: `ci/s153-w0`, PR #115, run `51322147468` |
| TASK-15310 | built (`payroll-integration`), head `685c4cdc`; merged `2ef5609e`. Step 5a: Codex and Fable APPROVED in cycle 1. Database: 23 of 23 on the head, 157 more on `0b85330b`; 7 need Docker | The message is saved with the lock |
| TASK-15311 | built (`payroll-integration`), head `2660ea17`; merged `13f09fdd`. Step 5a: Codex BLOCKED (a redirect counted as a receipt), both APPROVED in cycle 2. Three new tests red before the fix; the one mutation caught | The sender and the stand-in |
| TASK-15312 | built (`payroll-integration`), head `da37dbde`; merged `43d11d38`. Step 5a: both APPROVED-WITH-WARNINGS, rulings carried out. Database: 105 of 105 | Corrections part by part |
| TASK-15313 | built (`payroll-integration`), head `4deb2480`; merged `91106fc6`. Step 5a: Codex and Fable APPROVED-WITH-WARNINGS in cycles 1 and 2 (what the answer says when the database fails at the worst moment), both APPROVED in cycle 3 | Token, message, own month |
| TASK-15314 | built (`payroll-integration`), head `3da0800a`; merged `6b3c3731`. Step 5a: Codex BLOCKED (waiting payouts could still block a ready one), both APPROVED in cycle 2. Three new tests red before the fix; database 60 of 60 and 56 of 56 | A payout waits for its pay code; QUAL-351 |
| TASK-15315 | built (`payroll-integration`), head `a6955f05`; merged `5e2a81dc`. Step 5a: Codex APPROVED, Fable APPROVED-WITH-WARNINGS, rulings carried out. Database: 72 of 72; the one mutation caught | Særlige feriedage go one way only; QUAL-350 |
| TASK-15316 | built (`backend-infrastructure`), head `acb7b212`; merged `0be87ce4`. Step 5a: Codex APPROVED, Fable APPROVED-WITH-WARNINGS (the list read the whole inbox; an index), both APPROVED in cycle 2 | HR's list |
| TASK-15317 | built (`ux`), head `09f23c88`; merged `9d415d8e`. Step 5a: Fable APPROVED-WITH-WARNINGS (a failed read looked like "all received"), APPROVED in cycle 2 | The tile; QUAL-353 |
| TASK-15319 | in progress (`test-qa`) | The tests still owed; the mutation run |
| TASK-15320 | built (`backend-infrastructure`), head `d240c3e0`; merged `59e1d375`. Step 5a: Codex and Fable APPROVED | Opened during Step 5a: nobody records their own month as corrected; QUAL-352 |
| TASK-15321 | built (`backend-infrastructure`), head `29b0bb24`; merged `bbd28aa2`. Read by the Orchestrator; Step 7a covers it. Database: 53 of 53 | The refusal's sentences in one place (Step 5a of 15320) |
| TASK-15318 | built (`ux`), head `813a5470`; merged `a1635524`. Step 5a: Fable APPROVED | HR's text |
