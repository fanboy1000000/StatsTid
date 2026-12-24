# Sprint 158 — checks that prove what they claim

| | |
|---|---|
| **Status** | **IN PROGRESS** (opened 2026-12-24) |
| **Theme** | A check goes red when something is wrong, and a document says what the code does. Findings: QUAL-326 to 329. |
| **Plan** | `.claude/plans/PLAN-s158.md`, the file reviewed at Step 0b. |
| **Requirements** | `.claude/plans/s158/refinement/`. Rulings: `.claude/plans/s158/rulings/`. |
| **Predecessor** | S157, closed 2026-12-24 at `351438dd`. |
| **Base commit (Step 7a)** | `351438dd`, S157's close commit. |
| **Orchestrator model** | Opus 5.6 seat. Drafting: `planner`. Judgment: `reviewer` on Fable 5.2, the floor. Implementation by role name. External lens: Codex. |

## Owner rulings

- **Open:** what a person sees in a month that is not over (TASK-15610). Then what HR can do with days owed from an earlier year (TASK-15706). Then the lines in `SYSTEM_TARGET.md` (TASK-15806).

## Plan Review

| Review | Codex | Fable | What changed |
|---|---|---|---|
| Requirements, cycle 1 (draft 1) | BLOCKED (1/8/2) | APPROVED-WITH-WARNINGS (0/6/10) | Rulings 10 to 22: master must be in K; the demo data is loaded without "on conflict" |
| Requirements, cycle 2 (draft 2) | APPROVED-WITH-WARNINGS (0/1/4) | APPROVED-WITH-WARNINGS (0/1/4) | Rulings 26 to 35: local checks first, a time limit on each question |
| Plan, cycle 1 (Step 0b) | BLOCKED (2/6/2) | APPROVED-WITH-WARNINGS (0/2/9) | Rulings 36 to 47: the close check leaves a record, and it is read before master is pushed |
| Plan, cycle 2 (draft 2) | APPROVED-WITH-WARNINGS (0/1/1) | APPROVED-WITH-WARNINGS (0/1/5) | Rulings 48 to 51. The plan is approved |

## Task ledger

| Task | Disposition | What |
|---|---|---|
| TASK-15801 | OPEN | The close check |
| TASK-15802 | OPEN | Demo data and the vulnerability step in CI |
| TASK-15803 | OPEN | The schema document |
| TASK-15804 | OPEN | The tests |
| TASK-15805 | OPEN | The documents |
| TASK-15806 | OPEN | `SYSTEM_TARGET.md`; waits for the owner |
| TASK-15610 | OPEN | Waits for the owner |
| TASK-15706 | OPEN | Waits for the owner |
