# Sprint 155 — true figures, true approvals and three closed access gaps

| | |
|---|---|
| **Status** | **OPEN 2026-12-24.** The first wave is merged (`785b8d9d`), the second is being built. Three questions are with the owner; one task (15510) waits for an answer. |
| **Theme** | The yearly overview counts paid absence; Skema follows what was just saved; a leader can take back their own sent month and a rejection has a reason; hours only on real projects; login is the default and nobody handles their own settlement. Findings: QUAL-317, 318, 319, 321, 330, 358, QUAL-BF-027, SEC-065, 081, 083. |
| **Requirements** | `.claude/plans/s155/refinement/REFINEMENT-s155-r2.md`. Rulings: `.claude/plans/s155/rulings/`. Plan: `.claude/plans/PLAN-s155.md`. |
| **Predecessor** | S154, closed 2026-12-24 at `c50530d1`. |
| **Base commit (Step 7a)** | `c50530d1`, S154's close commit. |
| **Orchestrator model** | Opus 5.6 seat. Drafting: `planner`. Judgment: `reviewer` and `adjudicator` on Fable 5.2, the floor. Implementation by role name. External lens: Codex. |

## Plan Review

| Review | Codex | Fable | What changed |
|---|---|---|---|
| Requirements, cycle 1 (draft 1) | APPROVED-WITH-WARNINGS (0/6/1) | APPROVED-WITH-WARNINGS (0/5/6) | `step4-c1.md`; draft 2 |
| Requirements, cycle 2 (draft 2) | APPROVED-WITH-WARNINGS (0/4/0) | APPROVED-WITH-WARNINGS (0/1/4) | `step4-c2.md`, carried into the plan |
| Plan, cycle 1 (Step 0b) | BLOCKED (2/5/0) | APPROVED-WITH-WARNINGS (0/5/7) | `step0b-c1.md`, 18 rulings; draft 2 |
| Plan, cycle 2 (Step 0b) | APPROVED-WITH-WARNINGS (0/1/0) | APPROVED-WITH-WARNINGS (0/1/3) | `step0b-c2.md` |

## Task ledger

| Task | Disposition | What |
|---|---|---|
| TASK-15501-T to 15504-T, 15506-T | DONE (`test-qa`): each written before its code and seen red on a private PostgreSQL 16 for the stated reasons | |
| TASK-15501 | DONE (`security`), merged `c1ae5ca4`. Step 5a: Codex APPROVED-WITH-WARNINGS (met: three more cases), Fable APPROVED | Login is the default on every route |
| TASK-15502, TASK-15505 | DONE (`backend-infrastructure`), merged `c8689403`. Fable APPROVED at Step 5a; Codex APPROVED in an early read of the merged tasks | An approver can be removed; no acting manager through the ordinary route; overtime for one day |
| TASK-15503 | DONE (`backend-infrastructure`), merged `7c8ac804`. Step 5a: Fable APPROVED; Codex BLOCKED in cycle 1 (a body that cannot be read), APPROVED-WITH-WARNINGS in cycle 2 after ruling 14 | Nobody handles their own vacation settlement |
| TASK-15504 | DONE (`backend-infrastructure`), merged `3a2bb250`. Step 5a: both APPROVED-WITH-WARNINGS (met) | Taking back one's own sent month; a reason on rejection; the leader's deadline |
| TASK-15506 | DONE (`backend-infrastructure`), merged `ecc1d8dd`. Fable APPROVED-WITH-WARNINGS at Step 5a (met); Codex APPROVED in the early read | Hours only on a real project, and none too small to store |
| TASK-15511 | DONE (`rule-engine`), merged `7ae0b670`. Fable APPROVED at Step 5a; Codex APPROVED in the early read | One shared sum of a day's difference |
| TASK-15507-T, TASK-15507 | DONE (`test-qa`; `backend-infrastructure`, page row `ux`), merged `fac6c9b7`. Step 5a: Codex APPROVED-WITH-WARNINGS, then APPROVED; Fable the same. Database: 23 new tests green, thirteen deliberate errors | The yearly difference counts absence; a leader sees no figures of a month not sent, or changed while it is read |
| TASK-15508-T, TASK-15508 | DONE (`ux`), merged `c461517d`. Step 5a: Fable APPROVED-WITH-WARNINGS, then APPROVED; Codex APPROVED in the early read | A reason on rejection, the real deadline, the right text when an approver cannot be removed |
| TASK-15509-T, TASK-15509 | DONE (`ux`), merged `4457cd8e`. Step 5a: both BLOCKED in cycle 1; Codex BLOCKED and Fable APPROVED-WITH-WARNINGS in cycle 2; both APPROVED-WITH-WARNINGS in cycle 3; both the same one warning in cycle 4, corrected (ruling 30). Over 50 deliberate errors caught | Skema after a save: figures read again, refused cells named, no typed hours lost, a row for hours on a closed project |
| TASK-15510-T, TASK-15510 | DEFERRED: waits for the owner's answer on QUAL-358 | The leader sees blank days |

### Unproven notes

| Note | Outcome |
|---|---|
| 15506: a test that expects only "422" could hide the new refusal | Refuted: a throwaway run answering 418 (`51500081852`) failed exactly the rule's own five tests |
| 15501: the framework's assembly may hold a delegate that runs a mapped handler | Open: it would have to be built on purpose, in middleware |
| 15501: the container's framework patch may differ from the tests' | Closed side only: a wrong-method call would get 401 |
| 15508: page tests after a forced time zone now run in the machine's own zone | Refuted: the page job is green in the cloud, which runs in UTC (`90e61abb`) |
| 15509-T: one of 2604 page tests failed once in a full run, its name lost | Not seen again in two full runs |

## Told, not asked

- A leader does not see the yearly difference or absence for a month that has not been sent (reversible).
- After a move, hours on the old organisation's projects can be removed but not changed.
- An unreadable request on one's own settlement gets the framework's 400, as on every route (ruling 14).
- The yearly overview can differ from Skema by 0.01 for a day whose absence ends on half a cent, such as 3.125 hours. It never touches pay.
- The yearly overview makes 680 database commands for a year. The new calculation adds none per day; 512 belong to the page's older loop, one read per working day (F16).
