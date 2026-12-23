# Sprint 152 — the top findings of the whole-project review

| | |
|---|---|
| **Status** | **CLOSED 2026-12-23** (opened 2026-12-22). Every planned task is merged. **K is `45640eaf`.** CI-5 on K is green on all seven jobs; Step 7a ended with both lenses APPROVED in cycle 4. **The owner's test run on the other machine was not done:** the owner chose on 2026-12-23 to push without it. It is carried into S153. |
| **Plan** | `.claude/plans/PLAN-s152.md`, by the `planner`. Rulings: `.claude/plans/s152/rulings/`. |
| **Theme** | The most serious findings of the 2026-12-22 whole-project review: places where the system does something other than what the person sees, and says nothing. Findings: QUAL-259, 276, 288, 304, 307, 309, 310, 311, 312, 313, 314 and SEC-077. |
| **Owner rulings in force** | 2026-12-22: fix the findings in priority order. Role administration gets little work, because Statens Brugeradministration and SSO come before go-live. **OQ-1:** a missing pay code may be added back in time only to fill a gap. **OQ-2:** "7.30" is refused with "Skriv 7,30 eller 7:30". **OQ-3:** two sprints; payroll delivery (QUAL-305, 306, 258) is S153. 2026-11-19, option (a): QUAL-259 is closed by storing each line's pay code in the month's proof. Standing: reseed, never migrate; fix now or later is told, not asked. |
| **Predecessor** | S151, closed 2026-12-22 at `dbd02ed9`. |
| **Base commit (Step 7a)** | S151's close commit, `dbd02ed9`. Work started from `71b3615c`. |
| **Orchestrator model** | Opus 5.6 seat, never switched. Drafting: `planner`. Judgment: `reviewer` on Fable 5.2, the floor. Implementation by role name. External lens: Codex. |
| **Baseline** | S151's final counts, re-measured at the first gate, never carried forward. |
| **Test Verified** | **CI-5 GREEN,** run `51245957204` on K `45640eaf` (2026-12-23), all seven jobs, read from the job logs: Unit 2600 · DemoSeed 222 · Regression 4028, none skipped · Smoke 10 · vitest 167 files / 2280 · browser tests 8 / 8. **Not run for S152:** the test panel's own tests (38) and the seven hand checks in `.claude/plans/s152/OWNER-RUN.md`. |

## Told, not asked (decisions recorded for the owner)

1. **QUAL-259 is built in this sprint.** Filling a gap back in time is only safe when a recorded month keeps its own pay codes.
2. **The old `SUBMITTED` status stays unlocked for saves** (S127 R6 stands). Nothing writes it, and a source check keeps it that way.
3. **The approval work is one unit** and is merged only as a whole, so approving never stops working on the sprint branch.
4. **Older reads that show a leader hours with no sent-month rule stay as they are** (SEC-006).

## Entropy Scan Findings

2026-12-22 at `71b3615c`. The whole-project review of the same day read the code itself; this scan covers the checklist.

- **CLEAN, patterns:** no `FindFirst("scopes")`, no hardcoded localhost address and no project reference to the rule engine under `src`; the only endpoint file without an authorization call is the login. Counted by file, not route by route.
- **CLEAN, KB paths:** no tracked file was deleted or renamed since S150's close, so no reference went stale in that time. Older references were not re-checked.
- **CLEAN, shortcuts:** 41, all registered; none pending. Their rows were not re-read one by one.
- **CLEAN, worktrees and disk:** none beyond the main checkout; 156 GB free.
- **DEBT:** report-only freshness warnings from `tools/check_docs.py` on five documents. Three remote branches belong to the open S151 (`ci/s151-r1`, `ci/s151-w1`, `s151-early-run`).
- **Not done:** orphan detection, and the re-run of PAT-032's identity check.

## Plan Review (Step 0b)

**Refinement, Step 4.** Codex judged source inlined in its prompt throughout, because its shell cannot read files here in read-only mode; it did not search the repository itself.

| Cycle | Fable | Codex | Outcome |
|---|---|---|---|
| 1 (r1) | BLOCKED 3 / 5 / 7 | BLOCKED 2 / 6 / 3 | `step4-c1.md`; QUAL-259 brought in |
| 2 (r3) | APPROVED-WITH-WARNINGS 0 / 1 / 6 | BLOCKED 1 / 0 / 3 | `step4-c2.md`; a leader could be shown unsent hours |
| 3 (r4) | APPROVED-WITH-WARNINGS 0 / 1 / 0 | APPROVED 0 / 0 / 1 | `step0b-c1.md`; one text edit |

**Plan, Step 0b.**

| Cycle | Fable | Codex | Outcome |
|---|---|---|---|
| 1 (draft 1) | APPROVED-WITH-WARNINGS 0 / 3 / 5 | BLOCKED 1 / 4 / 1 | `step0b-c1.md`; the approval work becomes one unit on its own branch |
| 2 (draft 2) | APPROVED-WITH-WARNINGS 0 / 4 / 7 | BLOCKED 1 / 4 / 1 | `step0b-c2.md`; every existing refusal keeps its place |
| 3 (draft 3) | APPROVED 0 / 0 / 4 | APPROVED-WITH-WARNINGS 0 / 1 / 1 | `step0b-c3.md`; FINAL |

**`(unproven)` NOTEs carried.** Codex cycle 3: rounding tolerance, which routes use which validator core, event-to-audit dates, the view fixture's clean-up, the single expected browser failure. Open; each is settled at the Step 5a or CI run the plan names.

## Task ledger

In the plan: `.claude/plans/PLAN-s152.md` § "Task ledger". Outcomes are recorded here as tasks are merged.

| Task | Outcome | What |
|---|---|---|
| TASK-15200 | DONE, merged `e9d73034` | with 15220 |
| TASK-15201 | DONE, merged `37eff4c1` | with 15241 |
| TASK-15210 | DONE, merged `8ba9de09` | clock times |
| TASK-15211 | DONE, merged `87781a68` | an Employee role gives no authority |
| TASK-15212 | DONE, merged `88912d2b` | the month's version |
| TASK-15213 | DONE, merged `9935d80b` | a leader's five reads |
| TASK-15214 | DONE, merged `fe4b8196` | the demo loader |
| TASK-15220 | DONE, merged `e9d73034` | missing pay codes |
| TASK-15221 | DONE, merged `511cf98e` | a month keeps its pay codes |
| TASK-15222 | DONE, merged `be2566e1` | filling a missing pay code |
| TASK-15223 | DONE, merged `0fbc4e7f` | the screen for it |
| TASK-15230 | DONE, merged `0e265ee6` | who may edit an agreement's quotas |
| TASK-15231 | DONE, merged `f5bed21c` | the agreement editor |
| TASK-15241 | DONE, merged `37eff4c1` | hours on the month page |
| TASK-15242 | DONE, merged `80707ecb` | the leader's overview |
| TASK-15243 | DONE, merged `892e62f8` | every screen approves the month it showed |
| TASK-15244 | DONE, merged `8fc32099` | the test panel's checks |
| TASK-15250 | DONE, merged `1a95422b` | frozen worked months |
| TASK-15260 to 15264 | DROPPED, unused | reserved for fallout |
| TASK-15270 | DONE, last commit `3325c2f0` | Step 7a's fixes |

**CI-1, the evidence run (`5643c95d`, run `51042188462`, 2026-12-22).** Red on exactly the 101 cases marked `S152=RED`, on today's code; no other of 6558 tests failed. Smoke, E2E, frontend and the CA2100 count green. The documentation check was red on the one temporary marker that branch carried. PR #110 closed unmerged.

**Database evidence before each merge.** Docker does not run on this machine, so the Regression classes a task touches ran on a private PostgreSQL 16. Classes that start their own container ran only in CI-1, or run in CI-2.

### TASK-15230: who may edit an agreement's quotas (`backend-infrastructure`, Opus; **MERGED** `0e265ee6`)

- **Now true:** the ACTIVE version's quotas can be edited, or a draft's when none is ACTIVE; the read flag and the writes use one rule, decided under the lock a publish takes. Both routes check the same numbers (QUAL-310).
- **Evidence:** 28 of 28 on the final head; six of six database mutations caught.
- **Step 5a:** Fable and Codex APPROVED-WITH-WARNINGS, closed in the fix-up. `(unproven)`: 1 + 1.

### TASK-15231: the agreement editor (`ux`, Sonnet; **MERGED** `f5bed21c`)

- **Now true:** leaving, publishing, archiving and "Log ud" ask before unsaved edits are lost; an emptied number is refused, not stored as 0; fields are locked while a save is out; every refusal has a Danish sentence. The retired quota page is deleted (QUAL-310, 311).
- **Evidence:** vitest 1880 of 1880. The browser's Back button still leaves without asking (QUAL-332).
- **Step 5a:** Fable, three cycles, APPROVED. `(unproven)`: 0.

### TASK-15220, with TASK-15200: missing pay codes (`payroll-integration`, Opus; **MERGED** `e9d73034`)

- **Now true:** a month with a line that has no pay code is refused with 422 and the missing combinations; nothing is recorded or exported. The five missing codes of both AC variants are seeded (QUAL-304).
- **Evidence:** 350 passed locally; ten of ten database mutations caught.
- **Step 5a:** Codex BLOCKED (a race between the lookup and the gap read), then both APPROVED in cycle 2. `(unproven)`: 1 + 2.

### TASK-15210: clock times (`backend-infrastructure`, Opus; **MERGED** `8ba9de09`)

- **Now true:** one reading of clock times; the save, the send and the approval refuse an unreadable period; pages that read an old one count 0, mark it and log it. A cell over 24 hours is refused (QUAL-276, 288).
- **Evidence:** 138 of 138 on the final head, 229 of 229 in the wider run just before it; eleven of eleven database mutations caught.
- **Step 5a:** Codex BLOCKED twice, APPROVED in cycle 3; Fable APPROVED-WITH-WARNINGS, closed. `(unproven)`: 2 + 1.

**Constraint validator on these four:** every code check passes; 20 files outside the ledger rows read and accepted (ruling 55).

**An unsteady test found on the way:** `LeaverAccrualEndCapTests` raced the job that switches leavers off. The job is off in that class now (ruling 50).

### TASK-15211: an Employee role gives no authority over others (`security`, Sonnet; **MERGED** `87781a68`)

- **Now true:** reach over colleagues comes only from a role that is high enough in that organisation; one's own record keeps working (SEC-077). Reads that ask for no minimum role are named in the closing note.
- **Evidence:** 567 passed in the wide run, whose one failure was the leaver race above; 65 of 65 on the final head; nine of nine mutations caught.
- **Step 5a:** Fable BLOCKED, then APPROVED in cycle 2; Codex APPROVED-WITH-WARNINGS, closed. `(unproven)`: 2 + 1.

### TASK-15221: a month keeps its pay codes (`payroll-integration`, Opus; **MERGED** `511cf98e`)

- **Now true:** the month's proof stores each line's pay code, and a replay reads only those (QUAL-259).
- **Evidence:** 142 passed; five of five database mutations caught.
- **Step 5a:** Fable APPROVED; Codex BLOCKED (an empty code), APPROVED in cycle 2 on condition that 15222 merges with it, as it did. `(unproven)`: 1 + 1.

### TASK-15222: filling a missing pay code (`backend-infrastructure`, Opus; **MERGED** `be2566e1`)

- **Now true:** a missing code can be added back in time, only for days nothing covers; an empty code is refused. A mapping's version is never used twice, so a stale change cannot overwrite a newer one (QUAL-304, 282).
- **Evidence:** 126 of 136 passed; the other ten need Docker and first run in CI-2. Both version mutations and Codex's own mutation caught.
- **Step 5a:** Fable BLOCKED, APPROVED in cycles 2 and 3; Codex BLOCKED (QUAL-282), APPROVED in cycle 2. `(unproven)`: 2 + 2, Codex's last settled in ruling 59.

### TASK-15223: the screen for it (`ux`, Sonnet; **MERGED** `0fbc4e7f`)

- **Now true:** an administrator can fill a gap from the mapping page, with every refusal in Danish. Codex did not review it (not planned).
- **Step 5a:** Fable APPROVED in cycle 2. `(unproven)`: 1.

**Constraint validator:** every code check passes; files outside the rows accepted in ruling 61.

**The merged code `0fbc4e7f`:** Unit 2578, DemoSeed 208, vitest 1914, CA2100 count 114 of 114, documentation check and API description in step. **CI-2 runs without TASK-15250,** which holds only tests and comes with CI-3.

### TASK-15250: frozen worked months (`test-qa`, Sonnet; **MERGED** `1a95422b`)

- **Now true:** 25 fixed months, 13 of them worked out by hand before they were run, fail when the monthly arithmetic changes under the same model marker (QUAL-307). The figures say "unchanged"; known errors and provisional defaults among them are named in the tests.
- **Evidence:** Unit 2592 of 2592 on the merged code; seven temporary errors in the arithmetic, each caught. The first 20 months missed one of them (the rounding of a day), which is why there are more.
- **Step 5a:** Codex and Fable APPROVED-WITH-WARNINGS; Fable again in cycle 2, whose one warning is closed and was checked by the Orchestrator. Both worked out the hand months themselves. `(unproven)`: 1 + 3.
- **Constraint check:** the change is eight test files; the checklist was run by the Orchestrator, not by the validator. PASS.
- **Lost time:** the task stood still from 12:21 to 16:32 on a command that never ran (ruling 63).
- **Found:** QUAL-333, QUAL-334.
- **Not covered:** forced annual or weekly norm modes, pieces reaching outside the period, a month that mixes yearly and weekly pieces, a gap between two pieces.

**CI-2 (`58da4614`, run `51087147946`):** one failure in 6718 tests, an outdated table copy in the test harness; corrected (`73c175be`, ruling 73). **S151 closed at `dbd02ed9` and is merged here** (`4e08125d`); vitest 1914 of 1914 on the merged code.

### TASK-15212: the month's version (`backend-infrastructure`, Opus; **MERGED** into `s152-approval`, `88912d2b`)

- **Now true on the approval branch:** every status change raises the month's version by one. Approve, reject and reopen act only on the version the person saw; otherwise 412. The audit row names the version before and after (QUAL-309, server part). A send carries no version (ruling 70).
- **Evidence:** Unit 2593 of 2593. Database tests on the local PostgreSQL 16: every class that touches the month's tables or the pay code table, found by search, passes, except `MonthVersionReadsGateTests`, which needed TASK-15213. 68 tests need Docker and run in CI-3.
- **Step 5a:** cycle 1 Codex APPROVED-WITH-WARNINGS, Fable BLOCKED (three test copies of `approval_periods` lacked the column). Cycle 2 Fable APPROVED, Codex APPROVED-WITH-WARNINGS; its audit-count warning fixed in `0274efff`, checked by the Orchestrator (ruling 76). `(unproven)` in cycle 2: 1 (Codex) + 1 (Fable), both closed by the records at close and by CI-3.
- **Constraint check:** PASS.
- **Reseed (the whole sprint):** `approval_periods.version`; `approval_audit.version_before` and `version_after`; the CHECK against a blank `wage_type_mappings.wage_type` and 20 new mapping rows; and the stored proof's new content, `wageTypeCodes` in `plan_inputs_jsonb`. A month recorded before S152 cannot be replayed.

### Port 5432 (ruling 78)

A wide local test run reached the owner's database once, through a class with the address built in. It tried to delete its own invented ids and stopped. Such classes are now left out of every local run.

### TASK-15242: the leader's overview (`ux`, Sonnet; **MERGED** `80707ecb`)

- **Now true:** "Godkend valgte" approves only the ticked months on screen, and the number on it is the number sent. Ticks go when the month changes and when a row is no longer waiting for approval. Failures are named with person and reason and stay; an answer that never came is called unknown (QUAL-314).
- **Found and fixed:** an approval that finished after a month change loaded the old month's people under the new month's heading.
- **Evidence:** vitest 1942 of 1942 in 148 files; types, lint and build clean. Each new test was seen red.
- **Step 5a:** Fable APPROVED-WITH-WARNINGS (4), all fixed; cycle 2 APPROVED. `(unproven)`: 1 + 2, taken by TASK-15243 (ruling 84). **Constraint check:** PASS.
- **Not checked:** the screen in a real browser.

### TASK-15244: the test panel's checks (`ux`, Sonnet; **MERGED** `8fc32099`)

- **Now true:** the panel switches only to demo people, by every path. A test fails on any import of the panel from product code,
  also after a comment on the same line. The panel command passes only when exactly the expected number of tests ran and
  every one passed. AC-1b reads the correction back from the server; the logout test holds every save itself.
- **Closes S151's Step 7a warnings on the panel,** except "Bliv på siden" unlocking at once, which TASK-15241 builds.
- **S151's open question:** the browser's Back does not bring the previous person's page back. Refuted for Chromium; other browsers not checked.
- **Evidence:** vitest 1935 of 1935 in 149 files at `55e60195`; own answers 33 of 33 on the committed head `d5849808`.
- **Step 5a:** Fable APPROVED-WITH-WARNINGS twice (2, then 2), all fixed; the last fix was read by the Orchestrator (ruling 87). `(unproven)`: 2 + 0. **Checklist:** PASS.
- **Not checked:** the 5 demo-stack tests, incl. AC-1b's new read-back. They need Docker and come with the owner's next panel run.

### TASK-15213: a leader's five reads of a changing month (`backend-infrastructure`, Opus; **MERGED into `s152-approval`** `9935d80b`)

- **Now true, on five reads** (team overview, allocation breakdown, Skema month, compliance, balance summary): a leader never sees hours typed
  after a month was taken back, and the version shown belongs to the hours beside it. A month that keeps changing answers 409 `month_changing` after three tries.
- **Not covered:** the older reads without a sent-month rule, among them the year overview (SEC-006, postponed by the owner). In the team overview, the
  norm's configuration is read just after the hours.
- **Evidence:** Unit 2600 of 2600; 27 database classes on a private PostgreSQL 16, 301 of 303, and the two test faults fixed and rerun green. The database results are CI-pending.
- **Step 5a:** Codex BLOCKED (1 / 2), its blocker outside the task (ruling 85); Fable APPROVED-WITH-WARNINGS (1), fixed. `(unproven)`: 1 + 1. **Constraint check:** PASS.
- **Port 5432:** one wide run touched the owner's database once; nothing was changed in it (ruling 78).

### TASK-15214: the demo loader sends the month's version (`backend-infrastructure`, Opus; **MERGED into `s152-approval`** `fe4b8196`)

- **Now true:** the loader approves or rejects the version it sent itself, or the one it read on a resumed load. A refusal counts as a failure.
- **Evidence:** DemoSeed 222 of 222; 13 mutations caught. PIN-1 is CI-pending. **Step 5a:** Fable APPROVED; its two notes became tests. **Checklist:** PASS.

**CI-3 started 2026-12-22:** run `51177205540` on `5db71307` (PR #113). The combined branch: Unit 2600, DemoSeed 222, vitest 1968 in 150 files. One browser test is expected red
(`approval.spec.ts`, where the leader rejects), because the screens do not send the version yet.

### TASK-15241 with 15201: hours on the month page (`ux`, Sonnet; **MERGED** `37eff4c1`)

- **Now true:** "7:30" and "7,30" are 7,5 hours; "7.30" is refused with its own text. Text that cannot be read is marked, and the earlier value is saved back.
  A half-typed period leaves the stored one alone (QUAL-312, 313).
- **The page never guesses what is stored.** After a lost answer it reads the month. Until then "Godkend måned" is stopped, sums show "?", and hours the person typed stay on
  screen, marked "Ikke bekræftet". One record per cell holds this (`lib/cellRecords.ts`).
- **Saves survive leaving the page** and are never sent without a login or under another person's (QUAL-337). "Bliv på siden" unlocks at once, which closes S151's last panel warning.
- **Evidence:** vitest 2095 of 2095 at `ddb91785`. A generated test runs 4,000 random orders of typing, answers and reads against a model server; it found one hole the reviews had not (a restore stored last and never read).
- **Step 5a, four cycles:** Codex BLOCKED 6 / 3, BLOCKED 3 / 2, BLOCKED 1 / 2, APPROVED; Fable 4 W, BLOCKED 1 / 2, 2 W, APPROVED (rulings 82, 92 to 94). `(unproven)`: 3 + 3. **Constraint check:** PASS.
- **Left open, told to the owner:** a save whose connection broke can land after the read-back; only the server can refuse it (QUAL-338).
- **Not checked:** a real browser. The owner's panel run should include a renewal lock arriving with "7:" in a focused cell (Fable N3).

### TASK-15243: every screen approves the month it showed (`ux`, Sonnet; **MERGED into `s152-approval`** `892e62f8`)

- **Now true:** approve, reject and reopen send the version of the month on screen: the leader's row, bulk and panel, HR's leaver list, the employee's own reopen, and the
  test panel's helper. The agent's own search for callers gave the same list as the refinement.
- **When the month has changed since,** the screen says "Måneden er ændret, siden du åbnede den", loads it again and sends nothing by itself. A tick holds the version it was made on.
- **The leader's panel** lets a decision through only when its three reads agree with the row. It shows no hours beside "Måneden er ved at blive ændret".
- **One decision at a time.** An answer that never came, or a server fault, is called unknown and the list is loaded again.
- **Evidence:** vitest 2208 of 2208 in 160 files at `7cba5237`; 31 mutations caught. **Step 5a:** Codex BLOCKED (1 / 3), then APPROVED; Fable APPROVED-WITH-WARNINGS (4), then APPROVED
  (rulings 96 to 98). Neither found an order that approves an unseen version. `(unproven)`: 2 + 2. **Constraint check:** PASS.
- **Not checked:** a real browser. CI-4 runs the browser test that was red in CI-3; the owner's panel run covers the helper.

**The whole of S152 is together at `892e62f8`:** its server code is CI-3's, its frontend is `7cba5237`'s, byte for byte.

### CI-3: the approval work without its screens (run `51177205540` on `5db71307`, 2026-12-22)

- **Green:** Unit 2600, DemoSeed 222, Regression 4028, Smoke 10, vitest 1968, both frontend builds, documents, secret scan. None skipped.
- **Red as planned, and only that:** the browser test `approval.spec.ts:433`, where the leader rejects; that version's screen did not send the month's version. The other seven pass.
- **Read by name:** the pay lines of the whole demo year are unchanged (`DemoPayLinesPinTests`, 2); the race classes pass, with no server error (500) in any test's output
  (Fable N4, ruling 75); the month's version (80 tests in five classes); `ComplianceEmploymentWindowTests` (6); the `SUBMITTED` source check (1).
- **Time:** the Regression tests took 2 h 55 min.

### Database mutations (2026-12-23, `test-qa`)

86 deliberate mistakes in the pay, access, clock-time and quota code were run on a private PostgreSQL at `892e62f8`; 85 were caught. The last (P-S8) changes nothing a caller sees.
All could run locally, so CI-M was dropped (ruling 100). One limit was found: the demo pay pin guards only the pay codes that approved demo months use. The table:
`.claude/plans/s152/reports/mutations-db.md`.

### CI-4: everything together (run `51211628255` on `bb02e91e`, 2026-12-23)

Green on all seven jobs, nothing skipped: Unit 2600, DemoSeed 222, Regression 4028, Smoke 10, vitest 2208 in 160 files, browser tests 8 of 8 with no retry. `approval.spec.ts`,
red in CI-3, passes: the leader rejects, then approves, in a real browser.

### CI-5: the final version (run `51245957204` on K `45640eaf`, 2026-12-23)

Green on all seven jobs, nothing skipped: Unit 2600, DemoSeed 222, Regression 4028 (1 h 37 min), Smoke 10, vitest 2280 in 167 files, browser tests 8 of 8 with no retry.

## External Review (Step 7a)

**Cycle 1 at `bb02e91e`, base `dbd02ed9`.** Codex in three parts: approval and access APPROVED-WITH-WARNINGS (1), payroll and quotas APPROVED, screens APPROVED-WITH-WARNINGS (3).
Fable APPROVED-WITH-WARNINGS (1). No BLOCKER. Ruling 101:

- **WARNING, fixed (Fable):** "Mine perioder" sent a month without the month page's stop on unknown hours.
- **WARNING, fixed (Codex; older than S152):** after a conflict on the pay-code page, an open edit could overwrite a colleague's change that was never shown.
- **WARNING, fixed (Codex):** a lost answer was called "not saved" on the pay-code page and in the quota section.
- **WARNING, refuted (Codex):** the balance strip's absence figures come from the server's rows, not from unconfirmed typing.
- **WARNING, recorded as a limit (Codex):** a month still open can be read in the middle of a save. The reads protect a sent month (QUAL-309).
- **NOTE, fixed (Fable):** two refusals reached the employee as raw JSON; outdated comments; this log's header and the INDEX row.
- **NOTE `(unproven)`, refuted (Codex, 4):** impossible stored intervals, save against send, the mapping's other writers, quota parity. The diff did not show those paths. Fable read them in the repository, and
  the race and parity classes are green.
- **NOTE `(unproven)`, closed (Fable):** the API description names no `If-Match`; that is the convention for every route.

TASK-15260 to 15264, reserved for fallout, were not used. The fixes are TASK-15270.

**Cycle 2 at `dfeee0b5`** (TASK-15270, `ux`, Sonnet). Both lenses APPROVED-WITH-WARNINGS (2 + 2); cycle 1's points closed, both refutations hold. Ruling 102, all fixed in `2ac42a8e`:

- **WARNING (Fable; older than S152):** a month page opened again showed old hours as settled while an earlier page's slow save was still out, so other hours than those shown could be sent.
- **WARNING (Codex):** after a lost answer the quota dialog dropped later typing and blamed another person.
- **WARNING (Codex):** "Kvoterne er hentet igen" was said before the read had finished.
- **WARNING (Fable):** an unregistered shortcut tag. Gone; the round's one new tag is registered under QUAL-330.
- **NOTE `(unproven)`, closed (Codex):** the month link opens the right person's month. The address holds no person, and the page shows the logged-in one (Fable, read in the code).
- **Evidence:** vitest 2269 in 166 files; 29 mutations caught.

**Cycle 3 at `d3b9e3fd`.** Codex BLOCKED (1 + 1), Fable APPROVED-WITH-WARNINGS (1). Ruling 103, all fixed in `3325c2f0`:

- **BLOCKER (Codex; came with cycle 2's fix):** a late read of a day's clock times could replace a newer saved time on screen, while the newer one was stored and sent.
  Clock times now have the hours' guard, tested with random orders of typing, saving and reading.
- **WARNING (Fable):** the notice "another value was stored" was shown when the typed clock times had been kept. The same fix.
- **WARNING (Codex):** a new quota that met an existing type showed the stored fixed fields and sent the typed ones.
- **NOTE, fixed (Fable, 3):** two hand steps in `OWNER-RUN.md`; QUAL-338's conditions.
- **Changed for the employee:** a clock-time save without an answer now stops "Godkend måned" for its month, as for hours.
- **Evidence:** vitest 2280 in 167 files; 13 mutations, 12 caught. The survivor drops a waiting write in a case the agent could not reach from the screen.

**Cycle 4 at `45640eaf`, the final K.** Both lenses APPROVED. Ruling 104. Five notes, none about what is sent, registered as QUAL-346:

- **NOTE (Codex; Fable `(unproven)`):** the surviving mutation's path can be reached: a failed save's retry waits, and a later refusal empties the day. The code handles it; a test is missing.
- **NOTE (Codex):** the random test can end without its last comparison of screen and storage. That it hides a fault is `(unproven)`.
- **NOTE (Fable, 2):** two alert sentences are loose for clock times.

## Close (2026-12-23)

- **Without the owner's test run,** by the owner's decision. CI drives the leader's reject and approve in a real browser, but not the clock-time order of cycle 3 or the test panel's changed helper.
  Those rest on component tests and the reviews. The steps in `OWNER-RUN.md` stay valid and go with S153's run.
- **Still open from S152:** QUAL-338 and QUAL-346. The Step 5a `(unproven)` counts are on each task; those of Step 7a are listed above with what became of them.
- **Next:** S153, payroll delivery (`.claude/plans/s153/INPUT-payroll-delivery.md`).
