# Sprint 153 — nothing is lost on the way to payroll

| | |
|---|---|
| **Status** | **OPEN 2026-12-23, on branch `s153-payroll-delivery`.** In refinement. |
| **Theme** | Payroll delivery: a month can be locked with nothing sent, a repeated export is refused, and a correction's lines exist only in the HTTP answer. Findings: QUAL-305, QUAL-306, QUAL-258. |
| **Input** | `.claude/plans/s153/INPUT-payroll-delivery.md`: the approach and criteria moved out of S152, with the rulings from its first review. |
| **Owner rulings in force** | 2026-12-22 (S152, OQ-3): two sprints, payroll delivery is S153. 2026-12-23: S152 closed without the owner's test run. Standing: reseed, never migrate; fix now or later is told, not asked. |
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

## Task ledger

| Task | Outcome | What |
|---|---|---|
| TASK-15300 | DONE (`ux`): merged `79d63c45` (branch head `d8eab272`). Step 5a: Codex two cycles, Fable three, the last APPROVED. Codex did not see the last small round, which closed its only warning. 2310 frontend tests green locally, CI-pending | QUAL-346 |
