# Sprint 154 — the send warning, the project page and a complete audit trail

| | |
|---|---|
| **Status** | **OPEN 2026-12-23.** Requirements under review; two questions are with the owner. |
| **Theme** | A blank weekday warns instead of blocking; the project page works on the organisation the person chose; the audit page shows every change. Findings: QUAL-335, QUAL-336, QUAL-283, QUAL-315, QUAL-316, SEC-080, SEC-048. |
| **Requirements** | `.claude/plans/s154/refinement/`. Rulings: `.claude/plans/s154/rulings/`. |
| **Predecessor** | S153, closed 2026-12-23 at `2dc05fed`. |
| **Base commit (Step 7a)** | `2dc05fed`, S153's close commit. |
| **Orchestrator model** | Opus 5.6 seat, never switched. Drafting: `planner`. Judgment: `reviewer` on Fable 5.2, the floor. Implementation by role name. External lens: Codex. |

## Task ledger

| Task | Outcome | What |
|---|---|---|
| TASK-15400 | DONE (Orchestrator, a CI file and one tool). Step 5a cycle 1: Codex APPROVED, Fable APPROVED-WITH-WARNINGS, the warning corrected. Run `51436002978` (PR #119, `27e7ea79`): all ten parts green, 4206 tests as before, the slowest part 21 min 30 s against 3 h 1 min. That run's documentation check was red only because this log did not exist yet | CI runs the regression tests as ten parts |

## Told, not asked

- A regression test marked as skipped now turns CI red. There are none today.
