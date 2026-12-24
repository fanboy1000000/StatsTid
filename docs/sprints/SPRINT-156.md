# Sprint 156 — blank days for the leader, honest admin screens and vacation by the day

| | |
|---|---|
| **Status** | **CLOSED 2026-12-24** (opened the same day). **K is `ffb42675`.** The cloud run on K is green on every job; Step 7a ended with both lenses APPROVED in cycle 2. One task is deferred: what a person sees in a month that is not over (TASK-15610) waits for the owner's answer. |
| **Theme** | The leader sees that a month was sent with blank days; admin screens say when something failed; vacation in part months is counted by the day. Findings: QUAL-358, 322, 279, 323, 324, 320, 308, 360, 361, 362, 363. |
| **Plan** | `.claude/plans/PLAN-s156.md` |
| **Requirements** | `.claude/plans/s156/refinement/`. Rulings: `.claude/plans/s156/rulings/`. |
| **Predecessor** | S155, closed 2026-12-24 at `5b59dbe8`. |
| **Base commit (Step 7a)** | `5b59dbe8`, S155's close commit. |
| **Orchestrator model** | Opus 5.6 seat. Drafting: `planner`. Judgment: `reviewer` on Fable 5.2, the floor. Implementation by role name. External lens: Codex. |
| **Test Verified** | **GREEN,** run `51593591656` on K `ffb42675` (2026-12-24), every job, read from the job logs: Unit 2678 · DemoSeed 222 · Regression 4815 in ten parts, none skipped · Smoke 14 · Frontend 3041 · E2E 8. Against S155's K: Unit 2686 - 8, Regression 4659 + 156, Frontend 2728 + 313; the others unchanged. The unit count fell because TASK-15602 deleted an unused calculator with its tests, as planned. |

## Owner rulings

- **QUAL-358: A** (2026-12-24). A mark in the list and the dates in the opened month, no confirmation.
- **QUAL-308 with QUAL-360: A** (2026-12-24). Part months are counted by the day, for both kinds of days. Replaces SPRINT-70 D-B.
- **Open:** what a person sees in a month that is not over.

## Plan Review

| Review | Codex | Fable | What changed |
|---|---|---|---|
| Requirements, cycle 1 (draft 1) | BLOCKED (3/8/2) | APPROVED-WITH-WARNINGS (0/5/8) | `rulings/orchestrator.md` 4 to 22; draft 2 |
| Requirements, cycle 2 (draft 2) | BLOCKED (1/7/0) | APPROVED-WITH-WARNINGS (0/2/3) | Rulings 23 to 30: no retry in place after a half-saved change; draft 3 |
| Requirements, cycle 3 (draft 3) | APPROVED-WITH-WARNINGS (0/2/2) | APPROVED (0/0/7) | Rulings 32 to 38, carried into the plan |
| Plan, cycle 1 (Step 0b) | BLOCKED (3/4/0) | APPROVED-WITH-WARNINGS (0/4/5) | Rulings 42 to 54; draft 2 |
| Plan, cycle 2 (Step 0b) | APPROVED-WITH-WARNINGS (0/1/0) | APPROVED-WITH-WARNINGS (0/1/4) | Rulings 55 to 57, written into the plan |

## Task ledger

Every test task was written before its code by an agent that had not seen the code. CI-1 ran the tests without the fixes: each failed for its stated reason.

| Task | Disposition | What |
|---|---|---|
| TASK-15600 | DONE (`ux`), merged `de9b9f8a`. No review of its own; read with its first user, 15605 | One way to say "kunne ikke hentes", with "Prøv igen" |
| TASK-15601-T, TASK-15601 | DONE (`backend-infrastructure`, then `ux`), merged `5e14e99f` and `3d889aeb`. Step 5a: Fable APPROVED, both halves | The leader sees a mark for blank days, and their dates in the opened month |
| TASK-15602 | DONE (`rule-engine`), merged `063e5ec5`. Step 5a: Fable APPROVED | One calculation of earned days, same numbers as before; the unused calculator in the Rule Engine deleted |
| TASK-15603 | DONE (`ux`), merged `40321091`. Labels only, no review of its own | The labels for vacation say what the numbers are |
| TASK-15604-T, TASK-15604 | DONE (`backend-infrastructure`), merged `f8f68829`. Step 5a: Codex BLOCKED in cycle 1, APPROVED in cycle 3; Fable APPROVED-WITH-WARNINGS, then APPROVED | A person's agreement code and an organisation's OK version must exist; an e-mail can be cleared |
| TASK-15605-T, TASK-15605, TASK-15606-T, TASK-15606 | DONE (`ux`), merged `fa06c96c`. Step 5a: Fable APPROVED-WITH-WARNINGS (met) | Follow-up, roles and position pages say when a read failed or a row was changed by someone else |
| TASK-15607-T, TASK-15607 | DONE (`ux`), merged `16bdf067`. Step 5a: Fable APPROVED-WITH-WARNINGS, then APPROVED | The local agreement page opens on the version in force, starts changes today and shows the central values |
| TASK-15608-T, TASK-15608 | DONE (`ux`), merged `d3c3329b`. Step 5a: Codex BLOCKED in cycles 1 and 2, APPROVED in cycle 3; Fable APPROVED-WITH-WARNINGS twice (met) | The person drawer sends only what changed, and says what was stored when a save half succeeds |
| TASK-15609-T, TASK-15609 | DONE (`rule-engine`, then `backend-infrastructure`), merged `af389dda`. Step 5a: Codex APPROVED twice; Fable APPROVED-WITH-WARNINGS twice (met) | Vacation is earned by the day; a leaver's debt in the leaving year is shown |
| TASK-15610 | DEFERRED: waits for the owner's answer on the month that is not over | What a person sees during a month |
| TASK-15611-T, TASK-15611 | DONE (`backend-infrastructure`), merged `69f3cc55`. Step 5a: Fable APPROVED-WITH-WARNINGS (met) | Hiding an absence type leaves an event and an audit row; the reads for the local agreement page |
| TASK-15612-T, TASK-15612 | DONE (`backend-infrastructure`), merged `5f5503a1`. Step 5a: Fable APPROVED-WITH-WARNINGS (met) | A clash between units is explained; a pay-code mapping has a full key |
| TASK-15613 | DONE (`ux`), merged `da5f7b14`. From Step 7a, cycle 1 | Fields are off while a save is out, a failed read of organisations is said, and history dates do not depend on the computer's time zone |

The Constraint Validator ran once, over all the code, after the task reviews: 7 PASS, 1 not applicable, 1 FAIL on file scope (ruling 84).

## Step 7a

| Review | Codex | Fable | What changed |
|---|---|---|---|
| Cycle 1 (`b757fc69`) | Server: APPROVED (0/0/1). Pages: APPROVED-WITH-WARNINGS (0/3/0) | APPROVED-WITH-WARNINGS (0/2/7) | Rulings 86 and 87: TASK-15613; the vacation cards say that everything registered is subtracted |
| Cycle 2 (`ffb42675`, K) | APPROVED (0/0/1) | APPROVED (0/0/3) | Nothing in the code |

## Told, not asked

- An empty e-mail clears the address.
- A year that holds a person's last day is settled as a leaving, never as an ordinary year-end; later years are refused too (rulings 81 and 82).
- A leader who approves a month with blank days still sees it under "Advarsler".
- A half-saved change in the person drawer is not retried in place: HR sees what was stored, and the person is opened afresh.
- A backdated change takes the agreement along only when HR ticks it. Part-time and position still go together, and the drawer says so (QUAL-366).
- Demo data and tests are reseeded; no stored settlement is recalculated.
- Findings registered: QUAL-364 to QUAL-369, QUAL-BF-032 to QUAL-BF-034.

## What is true now

- **Vacation in part months is counted by the day,** for vacation and for særlige feriedage, and særlige feriedage stop growing when their year is over. In a month that is not over, the whole month still counts.
- **A leader sees that a month was sent with blank days,** and which.
- **The person drawer never shows one person's data under another's name,** and never sends a value it could not read.
- **Follow-up, roles, positions and the local agreement page say "kunne ikke hentes"** instead of showing nothing or 0.
- **The local agreement page opens on the version in force,** and an untouched date no longer rewrites the past.
- **A person cannot be given an agreement that does not exist.**

**Not true yet:** an organisation's own agreement code is not checked (QUAL-367). A debt in a leaver's *earlier* year shows as 0 (QUAL-369). The pages were not looked at in a real browser by a person (QUAL-BF-025).

The demo data loader is not run in the cloud. It can ask for more vacation than a person hired in late July has earned, only with a rolling September date (ROADMAP, Low).

## Evidence

| Run | Commit | Result |
|---|---|---|
| CI-1 `51575844030` | `s156-w0`, tests without the fixes | Red on purpose: every marked test failed for its stated reason, and nothing else failed. One label was corrected (`6cea659c`) |
| CI-2 `51589178013` | `16bdf067` | Green on every job: Regression 4815 in ten parts, Unit 2678, DemoSeed 222, Smoke 14, the page and end-to-end tests |
| CI-3 `51593591656` | **K `ffb42675`** | Green on every job, in the second attempt. In the first, the smoke job could not fetch the base image from Microsoft's server and never started; only that job had failed |

**Deliberate errors:** see the reports in `.claude/plans/s156/reports/`. On the private database: blank days, agreement codes, absence types, units and vacation, each caught by the tests meant for it.
