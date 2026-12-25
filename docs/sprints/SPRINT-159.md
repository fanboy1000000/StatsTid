# Sprint 159 — law sources we can trust, and vacation earned when the month ends

| | |
|---|---|
| **Status** | **OPEN** since 2026-12-25. **It cannot close before Codex has reviewed the plan and all the finished work** (see below) |
| **Theme** | We know which law text is in force before we rest anything on it, and a month's vacation counts when the month has ended. |
| **Plan** | `.claude/plans/PLAN-s159.md` |
| **Requirements** | `.claude/plans/s159/refinement/REFINEMENT-s159-r2.md`. Rulings: `.claude/plans/s159/rulings/`. |
| **Predecessor** | S158, closed 2026-12-24 at `d93f1101`. |
| **Base commit (Step 7a)** | `d93f1101`, S158's close commit. |
| **Orchestrator model** | Opus 5.6 seat. Judgment: `reviewer` on Fable 5.2, the floor. Research: Sonnet. Implementation by role name. External lens: Codex, from 30 December. |

## The exception: Codex comes last

Codex reached its usage limit after the first review of the requirements, and answers again from 30 December 2026. The owner decided on 2026-12-25: build now with Fable as the only reviewer, and do not close the sprint before Codex has reviewed the plan and everything built. It holds for this sprint only.

## Owner rulings

- **2026-12-25, vacation in a month that is not over:** a month counts when it has ended (option A). It was put again after the research, because the first recommendation rested on too few passages.
- **2026-12-25, law questions are researched first,** from a kept list of sources and with a fixed method (the `law-research` skill).
- **Open:** what HR can do with days owed from an earlier year (TASK-15706), after TASK-15905. Then whether the leader's approval counts as the agreement on vacation in advance. Then the lines in `SYSTEM_TARGET.md` (TASK-15806).

## Plan Review

| Review | Codex | Fable | What changed |
|---|---|---|---|
| Requirements, cycle 1 (draft 1) | BLOCKED (2/5/0) | APPROVED-WITH-WARNINGS (0/7/6) | Draft 2; rulings 1 to 7 |
| Requirements and plan, cycle 2 (draft 2) | **not run: usage limit. Owed** | APPROVED-WITH-WARNINGS (0/5/5) | Rulings 8 to 13 |

## Task ledger

| Task | What | State |
|---|---|---|
| TASK-15901 | The list of law sources and the law research skill | built |
| TASK-15902 | The check of the list | built, in review |
| TASK-15903 | Old references replaced, and five that named the wrong section | built, in review |
| TASK-15610 | A month's vacation counts when the month has ended | in work |
| TASK-15904 | The texts on the vacation tile | waits for 15610 |
| TASK-15905 | Research: days owed when the person stays | in work |
| TASK-15906 | Research: the claims that cite the AC agreement of 2019 | done: 16 claims, the section numbers were wrong from the start; the three contradicted ones were known (QUAL-216, 232, 236) |
| TASK-15706 | HR sees and settles days owed from an earlier year | waits for the owner |
| TASK-15806 | Lines in `SYSTEM_TARGET.md` | waits for the owner |
