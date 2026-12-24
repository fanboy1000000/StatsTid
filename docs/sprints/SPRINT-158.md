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

## What was built, and its proof

- **The close check (TASK-15801).** The same test file ran against the old and the new check: the old one let 28 cases through that the new one blocks, among them a review that says BLOCKED and a run that is missing or unfinished. Nine deliberate errors were each caught by their own cases. Table: `.claude/plans/s158/reports/15801.md`.
- **CI (TASK-15802).** The step's own text was tried with good and bad input. A row that overlaps another is refused by S157's own rule, `employee_hr_facts_no_overlap`. `.claude/plans/s158/evidence/`.
- **The schema document (TASK-15803).** All 280 rules were compared with a real database: the same names, kinds and texts. The reader stops on what it cannot read, and 37 deliberate errors each turn its own test red.
- **The tests (TASK-15804).** 73 database tests around the change pass. Eight deliberate errors in the audit rows (whose organisation, who acted, from where) each turn the new test red.
- **The documents (TASK-15805).** The worst line told agents that access to an organisation opens those below it.

## Step 5a (per task)

| Task | Codex | Fable | What changed |
|---|---|---|---|
| 15801 and 15802 | A-W-W 0/4/1, then A-W-W (one known limit) | A-W-W 0/1/9, then see below | Rulings 57, 60, 61: every gate in the record, an error in the check itself blocks, an unreadable solution file is red |
| 15803 | not used | A-W-W 0/3/3, A-W-W 0/1/2, APPROVED | Ruling 53: later column changes, a rule added twice, a test for every stop |
| 15804 | not used | APPROVED (0/0/5) | Ruling 54: two more deliberate errors |
| 15805 | BLOCKED 1/2/1, then APPROVED | A-W-W 0/2/7, 0/1, 0/1 | Rulings 56, 58, 59: my own new sentence in ADR-008 could be read as permission to read downwards |

Constraint validator: 15803 failed on a comment, which was corrected; 15804 passed.

**Notes marked unproven, and what settles them:** GitHub's real answers, the seconds and `gh` found from the hook (the rehearsal); the scan's exit status on a good run on Ubuntu (the trial run); automatic check names in shapes `init.sql` does not have (a comparison with a real database in CI, for the register); `ApplySchemaAsync` left over in two test classes (left alone).

## Task ledger

| Task | Disposition | What |
|---|---|---|
| TASK-15801 | DONE | The close check judges the verdicts, K's own run, all changed source, and that master is in K; it leaves a record |
| TASK-15802 | DONE | CI loads the demo data into a database; a scan that did not run is red; the schema reader's own test runs |
| TASK-15803 | DONE | The schema document shows 280 rules, was 88 |
| TASK-15804 | DONE | 38 tests that could not fail are gone; one that can is new; the norm and the browser test are sharper |
| TASK-15805 | DONE | Seven decision records, INDEX, ARCHITECTURE and SECURITY say what the code does |
| TASK-15806 | OPEN | `SYSTEM_TARGET.md`; waits for the owner |
| TASK-15610 | OPEN | Waits for the owner |
| TASK-15706 | OPEN | Waits for the owner |
