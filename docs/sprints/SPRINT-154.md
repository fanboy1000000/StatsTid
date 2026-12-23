# Sprint 154 — the send warning, the project page and a complete audit trail

| | |
|---|---|
| **Status** | **OPEN 2026-12-23.** The plan is approved; the first tests are being written. One question is with the owner (does the leader see the accepted blank days). |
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

## Told, not asked

- A regression test marked as skipped now turns CI red. There are none today.
