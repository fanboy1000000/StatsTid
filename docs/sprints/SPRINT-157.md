# Sprint 157 — what is stored stays right

| | |
|---|---|
| **Status** | **CLOSED 2026-12-24.** K is `be07cb60`. |
| **Theme** | A rebuild forgets nothing; one day has one answer; hours sent are hours shown; a debt is shown as a debt; an organisation's agreement must exist. Findings: QUAL-274, 325, 338, 369, 367. |
| **Plan** | `.claude/plans/PLAN-s157.md`, the file reviewed at Step 0b. |
| **Requirements** | `.claude/plans/s157/refinement/`. Rulings: `.claude/plans/s157/rulings/`. |
| **Predecessor** | S156, closed 2026-12-24 at `324a81c5`. |
| **Base commit (Step 7a)** | `324a81c5`, S156's close commit. |
| **Orchestrator model** | Opus 5.6 seat. Drafting: `planner`. Judgment: `reviewer` on Fable 5.2, the floor. Implementation by role name. External lens: Codex. |
| **Test Verified** | **GREEN,** run `51641636144` on K `be07cb60` (2026-12-24), every job, read from the job logs: Unit 2717 · DemoSeed 222 · Regression 5125 in ten parts, none skipped · Smoke 14 · Frontend 3166 · E2E 8. Against S156's K: Unit 2678 + 39, Regression 4815 + 310, Frontend 3041 + 125. |

## Owner rulings

- **Open:** what a person sees in a month that is not over (TASK-15610, from S156).
- **Next:** what HR can do with vacation days owed from an earlier year.

## Plan Review

| Review | Codex | Fable | What changed |
|---|---|---|---|
| Requirements, cycle 1 (draft 1) | BLOCKED (2/11/2) | BLOCKED (1/10) | Rulings 10 to 19: no numbering of saves; read, compare, send |
| Requirements, cycle 2 (draft 2) | BLOCKED (1/3/4) | APPROVED-WITH-WARNINGS (0/2/9) | Rulings 23 to 32: vacation days, status and version are compared too |
| Requirements, cycle 3 (draft 3) | BLOCKED (1/0/1) | Not asked again | Ruling 36: a save's answer never moves the last known month in silence; checked at Step 0b |
| Plan, cycle 1 (Step 0b) | BLOCKED (2/4/2) | APPROVED-WITH-WARNINGS (0/5/10) | Rulings 45 to 56 |
| Plan, cycle 2 (draft 2) | APPROVED-WITH-WARNINGS (0/2/1) | APPROVED-WITH-WARNINGS (0/1/7) | Rulings 58 to 67. The plan is approved |

**A declared exception:** the census of the database rules (TASK-15701, first half) began while the plan was in review (ruling 44). It is a trial on a branch that is never merged.

## Task ledger

Every test task was written before its code by an agent that had not seen the code. CI-1 ran the tests without the fixes: each failed for its stated reason. The Constraint Validator ran before the review of eight tasks: 15701 to 15705, 15707, 15709 and 15710. TASK-15708 and TASK-15711 had no check of their own.

| Task | Disposition | What |
|---|---|---|
| TASK-15701-T, TASK-15701 | DONE (`test-qa`, `backend-infrastructure`), merged `2e16a576`. Step 5a: Codex BLOCKED, then APPROVED-WITH-WARNINGS (met); Fable APPROVED-WITH-WARNINGS (met) | The database refuses two rows for the same day in eleven tables |
| TASK-15702-T, TASK-15702 | DONE (`test-qa`, `backend-infrastructure`), merged `1a8132f3`. Step 5a: Codex BLOCKED, then APPROVED-WITH-WARNINGS (met); Fable APPROVED at the second look | A rebuild also reads what is not yet published, and names what it cannot read |
| TASK-15703-T, TASK-15703 | DONE (`test-qa`, `backend-infrastructure`), merged `2e41b331` and `9a0f738d`. Step 5a: Fable APPROVED-WITH-WARNINGS, then APPROVED | A new approver cannot start before the person belonged to the organisation, or before the current approver did |
| TASK-15704-T, TASK-15704 | DONE (`test-qa`, `backend-infrastructure`), merged `f838e90c`. Step 5a: Codex BLOCKED, then APPROVED-WITH-WARNINGS (met); Fable APPROVED | The server refuses to send a month whose content is not the one the page read |
| TASK-15705-T, TASK-15705 | DONE (`ux`, two agents), merged `1c431010`. Step 5a: Codex BLOCKED, then APPROVED-WITH-WARNINGS (met); Fable APPROVED-WITH-WARNINGS twice (met) | The page reads the month again before it sends it, and names what changed |
| TASK-15706 | DEFERRED: waits for the owner's answer on vacation days owed from an earlier year | What HR can do with such a debt |
| TASK-15707-T, TASK-15707 | DONE (`test-qa`, `backend-infrastructure`), merged `b4a66c38`. Step 5a: Fable APPROVED-WITH-WARNINGS (met) | An organisation's agreement must exist |
| TASK-15708 | DONE (`backend-infrastructure`), merged `99d0f31f`. Reviewed with 15701 | One shared answer when the database refuses an overlap |
| TASK-15709-T, TASK-15709 | DONE (`test-qa`, `backend-infrastructure`), merged `16182efa`. Step 5a: Codex APPROVED-WITH-WARNINGS (met); Fable APPROVED | A leaver's debt in the leaving year is shown as owed, not as days left |
| TASK-15710 | DONE (`ux`), merged `5aefb174`. Step 5a: Fable BLOCKED, then APPROVED-WITH-WARNINGS, then APPROVED | The page offers the first possible day for a new approver, and an answer belongs to its person |
| TASK-15711 | DONE (`ux`), merged `e55a025c`. No review of its own; read at Step 7a | The yearly overview says "Skylder 2 dage" for a debt in a closed year |
| TASK-15712 | DONE (`ux`), merged `ac0f8c5c`. From Step 7a, cycle 1 | The approver picker belongs to one person, sends only a leader who is shown, and keeps the keyboard inside |
| TASK-15713 | DONE (`backend-infrastructure`), merged `5a3612e3`. From Step 7a, cycle 1 | Only one rebuild of the hours tables runs at a time |
| TASK-15714 | DONE (`backend-infrastructure`), merged `68a44245`. From Step 7a, cycle 1 | A scheduled approver change ends when the person is moved or removed |
| TASK-15610 | DEFERRED: from S156, waits for the owner's answer on the month that is not over | What a person sees during a month |

## Step 7a

| Review | Codex | Fable | What changed |
|---|---|---|---|
| Cycle 1 (`1c431010`) | Server: APPROVED-WITH-WARNINGS (0/1/0). Pages: BLOCKED (1/0/0) | APPROVED-WITH-WARNINGS (0/2/3) | Rulings 108 to 110: TASK-15712 to TASK-15714; a debt is said with its two decimals; ADR-046 names the seeds |
| Cycle 2 (`be07cb60`, K) | APPROVED-WITH-WARNINGS (0/1/3) | APPROVED (0/0/3) | Nothing in the code; QUAL-378 registered, and sentences in the records |

## Told, not asked

- **An existing database must be rebuilt from scratch**, also on the other machine: the old demo data holds an overlap that the new rules refuse.
- A month is not sent when it changed after it was last shown. The person is told what changed, and the next press sends it.
- If somebody else has already sent or approved the month, the page says that, and names what else has changed. It no longer asks for a button that is gone.
- A new approver cannot start before the person belonged to the organisation, or before the current approver did. The page offers the first possible day.
- When a person is moved or removed, a scheduled approver change ends with it.
- A cancelled future approver leaves the old approver's end date standing (ruling 30).
- Findings registered: QUAL-370 to QUAL-378 (QUAL-376 was fixed in the sprint). QUAL-378 is the one warning left from Step 7a: a removed manager can stay in the history of a person whose next approver is already scheduled. Approvals are right.

## What is true now

- **A rebuild forgets nothing.** It also reads what is stored but not yet published, and names what it cannot read.
- **One day has one answer.** The database refuses two rows for the same day in eleven tables (ADR-046).
- **Hours a person sends from the month page are the hours shown.** The page reads the month again before it sends it, and the server refuses any other content. HR's send from the follow-up list is not compared, by design.
- **A debt is shown as a debt** in the year a person leaves, not as days left.
- **An organisation cannot be given an agreement that is not in force.**

**Not true yet:** a leaver can hardly see their own debt, since they cannot log in, and HR has no place for it (TASK-15706 waits for the owner). A late save is still stored; it is only no longer sent unseen (QUAL-338). A leaver's *earlier* year still shows 0 (QUAL-369), and so does the year-end of a person who is still employed (QUAL-372). Nobody has looked at the pages in a real browser (QUAL-BF-025).

## Evidence

| Run | Commit | Result |
|---|---|---|
| CI-1 (draft PR 130) | the tests without the fixes | Red on purpose: all 62 marked tests failed for their stated reason, and otherwise only the four that were expected to |
| CI-2a `51627875735` | `2f9891d6`, the server | Green, except the frontend's type check, which waited for TASK-15705 |
| CI-2 `51638322948` | `1c431010`, everything | One test red: it expected the answer that ruling 96 had replaced (ruling 110) |
| CI-3 `51641636144` | **K `be07cb60`** | Green on every job: Regression 5125 in ten parts, Unit 2717, DemoSeed 222, Smoke 14, page tests 3166, end-to-end 8 |

**Deliberate errors:** run on the private database for the token, the database rules, the rebuilds, the approver lines, an organisation's agreement and the vacation debt, and in the page tests for the month page and the approver dialogs. Each was caught by the tests meant for it, some only after a test had been added.
