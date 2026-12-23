# Sprint 153 — nothing is lost on the way to payroll

| | |
|---|---|
| **Status** | **OPEN 2026-12-23, on branch `s153-payroll-delivery`.** Plan approved; the first test tasks (W0) are running. |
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

## Task ledger

| Task | Outcome | What |
|---|---|---|
| TASK-15300 | DONE (`ux`): merged `79d63c45` (branch head `d8eab272`). Step 5a: Codex two cycles, Fable three, the last APPROVED. Codex did not see the last small round, which closed its only warning. 2310 frontend tests green locally, CI-pending | QUAL-346 |
| TASK-15310-T, 15311-T, 15312-T, 15313-T | in progress (`test-qa`) | The tests first: the message, the sender, corrections part by part, token and own month |
