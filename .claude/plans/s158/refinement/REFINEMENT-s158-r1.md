# Refinement: Sprint 158, checks that prove what they claim

*Draft 1, 2026-12-24, by the Planning Drafter for the Orchestrator. Rulings: `.claude/plans/s158/rulings/orchestrator.md`, cited as "ruling 1" to "ruling 5". Base: `a1b947b0`, whose product code is the same as at S157's close, `351438dd`. Nothing was built, tested or run: every "today" below comes from reading the code, plus read-only questions to git and GitHub. "(unproven)" marks what only a run can settle.*

| Short name | File |
|---|---|
| Guard, Harness | `.claude/hooks/sprint-close-guard.ps1`, `.claude/hooks/test-sprint-close-guard.ps1` |
| Generator, Schema document | `tools/generate_db_schema.py`, `docs/generated/db-schema.md` |
| ci.yml, init.sql | `.github/workflows/ci.yml`, `docker/postgres/init.sql` |
| Unit/, Regression/ | `tests/StatsTid.Tests.Unit/`, `tests/StatsTid.Tests.Regression/` |
| AE | `src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs` |
| ADR-nnn | the file with that number in `docs/knowledge-base/decisions/` |

## What You Asked For

Four findings from the December review of the whole project: QUAL-326 (the check at sprint close), QUAL-327 (three automated checks), QUAL-328 (tests that cannot fail) and QUAL-329 (documents that describe rules the code has left). Each was written from reading, so each had to be checked again first.

## What You Actually Need

A check is only worth its place if it goes red when something is wrong. The four findings are one problem in four places: something says "this is proven" or "this is how it works", and it is not so. That costs more than having nothing, because people and agents stop looking.

| Finding | Claim | Verdict today |
|---|---|---|
| QUAL-326 | The close check reads master's last run, not the closing version's | Confirmed. Guard:456-466 |
| | Changed source files left out of the close are ignored | Confirmed. Guard:584-586 |
| | Changed source files inside the close are not checked | Confirmed. Same lines |
| | A review that says BLOCKED passes | Confirmed. Guard:314, :321 |
| QUAL-327 | Demo data is never loaded in CI | Confirmed. CI loads only init.sql, ci.yml:228-235 |
| | The schema document leaves out column rules and rules added later | Partly. S157 added the "no two rows may overlap" rules, but only those in one marked part of init.sql |
| | The vulnerability step passes when its own scan fails | Confirmed. ci.yml:82-93 |
| QUAL-328 | Four OK-version tests check only the date lookup | Confirmed |
| | Other tests calculate their own answer | Confirmed, in more files than named |
| | Thirteen audit tests never attempt the audit write | Confirmed |
| | Removing the audit write for a role grant would fail no test | **No longer true.** S154's `AuditRowBesideEventGuardTests` fails |
| QUAL-329 | Decision records and `SECURITY.md` are out of date | Confirmed |
| | "Until then" notes in `SYSTEM_TARGET.md` are out of date | Partly. Six are; the notes about stage 2 are still right |

**Words used throughout.** *K* is the last version of a sprint before its close: all code is in it, and CI runs on it. The *close commit* comes right after K and holds only records. *Master* is the main line; it is moved to the close commit and pushed afterwards. A *mutation* is a deliberate mistake put in the code to see whether a test goes red.

## Proposed Approach

### Part A: the close check asks about the right version (QUAL-326). Size S to M

**What happens today.** The Guard runs just before the close commit is made. At that moment the newest version is K, and the close commit does not exist. Master still points at the previous sprint's close.

| Gap | How a bad close gets through | What the Guard sees |
|---|---|---|
| 1. Wrong run | K's run is red, still running or was never started. The previous sprint was green | Master's newest finished run: the previous close, green. In S157 that was the run for `324a81c5`, while K was `be07cb60` |
| 2. Left out | A fix is made after K and tested locally, but not committed. The close says it is in | ` M src/...` in git's list. The Guard keeps only lines starting with `??` (new files) and drops it |
| 3. Taken in | `git add -A` puts the same change in the close commit. Nobody reviewed it, and CI never saw it | The same line, dropped the same way |
| 4. BLOCKED | A review file says `verdict: BLOCKED` | A verdict line with some text in it, and that is all it asks for |

**Which run is "the run for the commit"?** It can only be K's. The close commit has no run until master is pushed. For the close commit itself, the Guard can only look at what goes into it. If nothing under the source folders differs from K, K's run speaks for the code. That is why gaps 1 to 3 belong together.

**What is built.**
1. The Guard asks GitHub for the newest "StatsTid CI" run of the exact version it stands on (`gh run list --commit <full id>`). It must be finished and green. Red, running, cancelled or missing blocks, and the message says which. For S157's K this question returned the right run, a pull-request run that ended green.
2. This **replaces** the question about master. K contains master, so a fault in master shows in K's run. Today a red master blocks even the sprint that repairs it.
3. Any difference from K under the source folders blocks: changed, staged, deleted or new. The folder list grows from `src tests tools frontend` with `docker`, `.github`, `.claude/hooks`, `.claude/agents`, `.claude/settings.json` and the build files in the root (`StatsTid.sln`, `Directory.Build.props`, `global.json`, `coverlet.runsettings`, `.gitleaks.toml`). One change closes gaps 2 and 3.
4. Every verdict line in both review files must say APPROVED, APPROVED-WITH-WARNINGS or CLOSE-WITH-WARNINGS. Anything else blocks, unless `SPRINT-N-verdict-WAIVED.md` gives a reason. A list of allowed words is safer than a list of forbidden ones: older files say BLOCKED in at least three ways.
5. `docs/WORKFLOW.md` lines 38, 43 and 45 are changed to say the same, and that all source is in K.

**Kept.** If GitHub cannot be asked at all, the Guard still allows with a note (the standing ruling, FAIL-009). The existing waivers for the run and for untracked files stay.

**Does it fit how we work?** Yes. No close since S141 has held a file under those folders, and all main review files from S150 to S157 have an allowed verdict.

**Rejected.** "Block everything that is not a record": several folders are permanently untracked, for example `Tidligere udbud/`.

**Named, not changed.** A command that edits a file and commits it in one go, and `git commit --amend`. The gate that looks for the text `CI-pending` finds only that exact text (Guard:520-529). The Harness is still run by hand, not in CI.

### Part B: three checks that see what they claim (QUAL-327). Size M

**Demo data.** `CommittedDemoSeedTests` compares the committed file with freshly generated text. No database ever reads it. The file is 10,688 lines, and its inserts skip rows that already exist, so a load without an error does not prove that the rows are there.

*Built:* in part 1 of the regression tests, a second, empty database on the server that already runs there. It gets init.sql, then `docker/postgres/99-demo-seed.sql`, stopping at the first error. The added rows are then counted against the numbers in the file's own header (6 organisations, 3,350 users plus one demo administrator, 3,350 employee roles, 462 other roles, 24 projects). The database is dropped again.

| | |
|---|---|
| Would catch | A new required column the demo data lacks, a stricter rule its rows break, or two demo rows that overlap in time (S157's new rules) |
| Would not catch | Faults in the part of the demo data that is loaded through the running system, or in the services' own start-up data |
| Cost | Under half a minute in one of ten parallel parts (unproven; init.sql alone takes 1 second). The full CI run takes about 24.5 minutes |

*Rejected:* loading the demo data in the browser tests. It needs a second running system, and those tests rely on the small data set.

**Vulnerability step.** It searches the scan's text for "High" or "Critical". If the scan breaks, the text holds neither, and the step is green.

*Built:* the step fails when the scan command fails, and when the output has neither the "no vulnerable packages" nor the "has the following vulnerable packages" sentence. Cost: none. Whether an unreachable package server gives an error code is (unproven), and that is why both are asked.

**Schema document.** This document is given to agents who change the database. Today it hides rules:

| Missing | Example in the document today |
|---|---|
| Allowed values written on a column | `approval_periods.status` shows only "TEXT, 'DRAFT'" (Schema document:696). `EMPLOYEE_APPROVED` is nowhere in the file |
| Rules added or removed later | About 33 `ADD CONSTRAINT` lines outside S157's marked part, for example init.sql:1311 |
| Whole index expressions | `idx_units_active_name` stops in the middle and loses `lower(name)` (:217 against init.sql:439-441) |
| Clean defaults | `customary_days.status` has a rule's name inside its default (:577) |

*Built:* the Generator (`:119-169`, `:284`) prints column rules, applies added and removed rules in file order so that the last one wins, reads to the matching bracket, and ends a default at `CONSTRAINT`. It stops with an error on an added rule it cannot read, as S157's part already does. The document is then generated again.

*Rejected:* reading the rules from a live database. It is more exact, but then nobody could generate the document without one.

### Part C: fewer tests, and the ones left can fail (QUAL-328). Size S to M

**What is built.** Mostly deletion: 48 test methods go, two are renamed and four are strengthened.

**The thirteen audit tests** (`Regression/PhaseE/`). Each calls an event queue that is built to fail, and then checks that no audit row exists. The test never tries to write one, so the row could not exist. Delete all: `AuditProjectionCutoverTests.cs:237, 263, 283, 307`; `AuditProjectionFamilyCutoverTests.cs:200, 220, 248, 276`; `AuditProjectionCatalogCloseTests.cs:215, 235, 255, 284`; `AuditProjectionCrossProcessTests.cs:97`.

The real cover is in tests that call the product's own endpoints with the failing queue: `Hosting/AdminAtomicHttpTests.cs:73` (organisation created) and `:107` (role granted), the agreement, position and wage-type tests in the same folder, and `Approval/SendAtomicityTests.cs`. The real undo tests stay: `AuditProjectionCutoverTests.cs:330, 377` and `AuditProjectionSyncInTxTests.cs:157`. No such endpoint test was found for organisation updated, role revoked, employment profile, entitlement settings, a person's change of agreement or a payroll correction. The thirteen did not cover those either, so nothing is lost.

**The audit row for a role grant.** S154's guard reads source text. It sees that the write is there, not that the row is right. The endpoint tests `Regression/Admin/RoleAssignmentGrantRevokeEndpointTests.cs:88` (grant) and `:155` (revoke) check another table, `role_assignment_audit`. *Built:* both also check the `audit_projection` row: event type, the organisation it belongs to, and who did it.

**The OK-version tests** (`Regression/OkVersionRuntimeRegressionTests.cs`):

| Line, name | What it proves | Do | Real cover |
|---|---|---|---|
| 173 `AbsenceStraddleTransition_RequiresCallerSplit` | The date lookup | Delete | Tests at 108-158 in the same file |
| 210 `WeeklyCalculate_…` | The lookup, for a route deleted in S33 | Delete | None needed |
| 259 `PayrollRetroactive_OkTransitionDateSplitsPeriod` | The real calculation, but the test itself splits the period | Rename to say so | `Payroll/OkTransitionFlexChainTests.cs` |
| 366 `PeriodCalculationService_LogsDrift…` | The lookup; no service, no log | Delete | None: no test of that log line was found |
| 403 `RetroactiveCorrection_…` | The lookup | Delete | `Unit/Payroll/OkVersionCanonicalizationTests.cs:33` |

The class's heading claims "runtime paths" and is corrected.

**Tests that calculate their own answer, or read back what they just set:**

| File | Delete (line) | Why, and what covers it |
|---|---|---|
| `Unit/Sprint13BalanceTests.cs` | 57, 80, 94 | Own arithmetic. The last is an overtime rule the product no longer has |
| `Unit/Sprint7ApprovalTests.cs` | 19, 43, 70, 98 | Set and read back. The endpoint tests cover the states |
| `Unit/Sprint5ModelTests.cs` | 115, 143, 165, 359, 396 | Own subtraction. `Unit/Payroll/CorrectionLineBuilderTests.cs` tests the real one, up, down and unchanged |
| `Unit/Sprint11Tests.cs` | 369, 391, 412, 438, 459, 479 | Set and read back |
| `Unit/Sprint14PositionOverrideTests.cs` | 132, 151 | Set and read back |
| `Unit/Sprint4ModelTests.cs` | 105, 123, 143 | Set and read back |
| `Unit/Security/Sprint6SecurityTests.cs` | 179, 202, 231, 406, 428, 452, 469 | Set and read back |
| `Regression/RegressionTests.cs` | 707 | Own subtraction, same cover as Sprint5 |

**Two repairs and one rename.**
- `Sprint11Tests.cs:200`, a full year's norm, accepts any figure above 0. The settled rule is yearly hours × part-time share × days ÷ 365, unrounded (`NormCheckRule.cs:40-46`). For 1,924 hours and the 366 days of 2024 that is 1,929.27 hours, and the test asks for it.
- `frontend/e2e/lazy-routes.spec.ts` looks for "Siden blev ikke fundet" on one address only, so any other page may show it and pass. All other addresses now fail on it. Three labels name pages the addresses only redirect away from (`/admin/ledelseslinjer`, `/global/organisation`, `/global/entitlement-configs`; `App.tsx:118, 157, 161`); two of them name the wrong page and are corrected.
- `RegressionTests.cs:93` says "OK24 to OK26, recalculates correctly". It calculates two separate weeks and never crosses the date. Rename.

**Named, not changed.** Tests that call a calculation twice and compare (QUAL-113). The first two tests in `Sprint5ModelTests` are weak, but harmless.

### Part D: documents that brief agents (QUAL-329). Size M

Agents read these before they write code. ADR-008 still tells them that access to an organisation also gives access to those below it. That is the most serious line, because code written from it would open data to the wrong people. A decision record is history, so its reasoning stays. The wrong instruction is corrected in place and dated.

| Where | Says today | Correct | Shown by |
|---|---|---|---|
| ADR-008:3, 20, 30 | Access covers everything below; "use `StartsWith`" | The organisation must match exactly | `RoleScope.cs:14-25`; ADR-035 |
| ADR-009:11, 20 | "and descendants"; "re-login or refresh" | An explicit list of organisations; a new login only | Same; `AuthEndpoints.cs:16` is the only route |
| ADR-007:18, 38, 40 | Four roles; put `[Authorize]` on endpoints | Five roles; every route names a policy and is closed if it names none | `StatsTidRoles.cs:5-9`; `docs/SECURITY.md:264-267` |
| ADR-012:20-34 | Only a manager can reopen, and only a sent month | An employee can take back their own sent month. A manager or HR can reopen a sent or approved month until it is sent to payroll | AE:2039-2075, 2123-2127, 2203 |
| ADR-012:38 | A manager may act by organisation | The assigned approver, or HR by organisation | ADR-035; `docs/SECURITY.md:214-216` |
| ADR-012:54 | The lock is also on `POST /api/time-entries` | That route went in S148 | `TimeEndpoints.cs:15, 73` has only reads |
| ADR-002:28, 33; ADR-003:32 | Prove a rule by calling it twice with the same input | Test against hand-worked figures. QUAL-113 found the other kind empty | `quality-finding-register.md:291` |
| ADR-003:27 | Version dates must be configurable | They are written in the code | `OkVersionResolver.cs:16-20` |
| ADR-016:6, 161 | "Proposed"; `audit_log.payload_jsonb` | Approved and in use; the column is `details` | init.sql:379. The comment at init.sql:2314 has the same error |
| `knowledge-base/INDEX.md:16, 17, 143, 194, 198, 244` | ADR-008 and 009 "approved"; ADR-035 not listed under access, roles or security | "Narrowed by ADR-035", and ADR-035 added | ADR-035 |
| `ARCHITECTURE.md:95-110` | "Token refresh"; "time registration CRUD"; "8 CRUD endpoints"; 12 groups | Login only; reads only; 18 routes. State that the table is a selection: the folder has 36 files | `AuthEndpoints.cs`, `TimeEndpoints.cs`, `AdminEndpoints.cs` |
| `ApprovalPeriod.cs:11`, `ApprovalResponses.cs:10-12` and the lines citing init.sql:882, 1119 | Four states; line numbers that have moved | Five states; the rule's name | init.sql:1311-1312 |

**`docs/SECURITY.md`.** It has about 30 references of the form `File.cs:123`. Only three clearly point at the right line; most have moved, some by hundreds of lines. *Built:* each number is replaced by the name of the method or guard, which survives edits (lines 112 to 257 of the document). Also:
- `:175-177` describes access by tree, retired in S93 to S95. It is marked as history, with the current rule first.
- `:220` cites a test class, `S100EnhedHierarchyTests`, that does not exist. The sentence loses the claim, or names a test that does exist.

**Rejected.** A script that checks line references: names solve it without one (ruling 4).

**Named, not changed.** `ARCHITECTURE.md` calls the External service "idempotent". The review did not question it, and it was not checked here.

### Part E: the owner's product specification (QUAL-329). Size S

Nothing in `SYSTEM_TARGET.md` changes before the owner has seen this list (ruling 3). E1 to E8 bring the text up to what is already decided and built. No requirement changes. Struck or replaced words are quoted; the rest of each note stays.

| No. | Line | Old text | New text | Why |
|---|---|---|---|---|
| E1 | 46, 173 | "Decided; built in S148 stage 1. Until then payroll still judges each Monday–Sunday week, and no public holiday lowers the norm." and, at 173, "Decided; built in S148's config stage (the setting) and stage 1 (its effect on pay)." | "Built in S148 (the setting) and S150 (its effect on pay)." | S150 built the monthly norm |
| E2 | 53, 174 | "Until then pay runs on today's central caps, and flex above them is paid out." (174: "still runs") | "Built in S148 (the settings) and S150 (their effect on pay)." | `FlexBalanceRule.cs:13-17`: hours above the institution's cap are lost and shown |
| E3 | 67 | "Decided; built in S148 stage 1. Until then payroll pays the weekly 50 % / 100 % bands" | "Decided; built in stage 2. Until then every hour above the month's norm goes to flex, with no +50 %" | `OvertimeRule.cs:10`. It also contradicts line 403, which is right |
| E4 | 95 | "Until then the code keeps three separate holiday lists, and all three count Grundlovsdag as a holiday." | "Built in S148 (the table) and S150 (one calendar, and the effect on pay)." | `DanishCalendar.cs:16` |
| E5 | 216 | "Until then the rule engine reads configs compiled into the code, so these editors change screens and booking but not pay, and from S148 stage 0 they say so (…)." | "Built in S148." | S148: payroll calculates with the published settings of each day |
| E6 | 120, 123, 124, 128-134, 143-145, 149 | "Ministry → Styrelse → Afdeling → Team"; HR in one organisation "covers the entire ministry subtree"; "+ descendants"; "org subtree" | "Ministry (MAO) → Organisation → units, to any depth"; "HR for several organisations is given each of them by name"; "the organisations assigned". The example tree is redrawn, and the note at 149, which explains the old words away, becomes one sentence | ADR-035, ADR-038; `RoleScope.cs:14-25` |
| E7 | 191, 192, 202 | "weekly or monthly"; "DRAFT → SUBMITTED → APPROVED or REJECTED"; a leader approves "in their assigned organizational scope" | "monthly"; "DRAFT → EMPLOYEE_APPROVED → APPROVED or REJECTED. A month can be reopened until it is sent to payroll. SUBMITTED is only on old rows"; "for the employees they are the assigned approver for (see above)" | AE:2840, 2865, 2123-2127, 2297; line 194 already says it right |
| E8 | 350 | "agreement-specific (configurable: `ChildSickDaysEntitlement` = 1, 2, or 3)" | "2 days per illness under OK24, 3 under OK26 (for AC staff under OK26 provisional)" | init.sql:2008-2014. The named setting does not exist |
| E9 | before 290 | (nothing) | "*Not built. The rest check would respect the mark, but nothing lets an employee set it. ADR-043 and ADR-044 (D6) have it changed or withdrawn; see QUAL-255.*" | `RestPeriodRule.cs:317` reads it; no page or route writes it. The requirement itself is left alone |

Checked and still right: lines 64, 237, 240, 403, 412, 416, 431 and 433, all about stage 2 or later. Lines 234 to 260 were updated in S150.

## Tasks and order

| Task | Content | Size | Who | After |
|---|---|---|---|---|
| 15801 | Part A: Guard, Harness, WORKFLOW text | S to M | Orchestrator (hooks and docs) | |
| 15802 | Part B: demo data and the vulnerability step in ci.yml | S | Orchestrator | |
| 15803 | Part B: the Generator and the new Schema document | M | Data Model; the Orchestrator commits the document | |
| 15804 | Part C: all tests | S to M | Test & QA | |
| 15805 | Part D: documents and three comments in code | M | Orchestrator; no agent may write in `docs/` | 15801 |
| 15806 | Part E: the approved lines | S | Orchestrator | The owner's yes |

15801 to 15804 share no files and can run side by side. **Cut order if the sprint gets too big:** the schema document first, then the "set and read back" deletions. Parts A and D stay.

TASK-15610 and TASK-15706 join only if the owner answers in time (ruling 2). Nothing here depends on them.

## Open Questions

None on how to build. One thing waits for the owner: **may lines E1 to E9 be changed as proposed?** A yes or no per line is enough. *Lean:* yes to all. Without an answer the sprint closes without 15806, and QUAL-329 stays open for that part.

## Assumptions

1. The close is still made as today: K is pushed as a pull request and gets its run, and the close commit follows K directly.
2. Master does not move between K's run and the close. A pull-request run tests K together with master, so if master moved, the run would speak about something else.
3. Deleting a test that cannot fail lowers the test count but not the cover. The sprint log states the number.

## Acceptance Criteria

**Part A.** Verified by new cases in the Harness, with GitHub's and git's answers replaced by prepared text.
- [ ] 1. K's run green: the close is allowed. Red, running, cancelled and missing: each blocks, and the message names the case and K's id. A green run from another workflow does not count.
- [ ] 2. GitHub cannot be asked: allowed with a note. The run waiver still works.
- [ ] 3. A changed, a staged, a deleted and a new file under `src` each block, and so does a changed file under `docker`. Changed files in `docs/` and `.claude/plans/` do not.
- [ ] 4. `verdict: BLOCKED`, `REFUSED` and an unknown word block, also as the second verdict line in a file. The three allowed words pass. The verdict waiver lets BLOCKED through and is named in the output.
- [ ] 5. All earlier Harness cases pass, except those about master's run, which are rewritten. Each new blocking case is shown to be allowed by the old Guard.
- [ ] 6. S158's own close is allowed, and the output names K's run.

**Part B.**
- [ ] 7. CI loads the demo data, and the counts match the file's header. Verified by the CI log, which also gives the seconds it took.
- [ ] 8. A demo row that breaks a rule, and a missing demo row, each turn the step red. Shown once on a trial branch or a local database, and recorded in the sprint log.
- [ ] 9. The vulnerability step is red when the scan command fails and when its output has neither sentence; High still fails and Low still warns. Verified by running the step's script on four prepared outputs.
- [ ] 10. The Schema document shows the five states of `approval_periods.status`, all of `idx_units_active_name`, and `'ACTIVE'` alone as the default of `customary_days.status`. Verified by `tools/check_docs.py` in CI and by reading the three lines.
- [ ] 11. A rule removed and added again shows once, with its last text. An added rule the Generator cannot read stops it. Verified by the Generator's own small test on prepared SQL.
- [ ] 12. The rules in the document match those a real database holds after init.sql. Verified once by comparing names against a throwaway database, not on port 5432; differences go in the sprint log.

**Part C.**
- [ ] 13. The 48 listed methods are gone, and nothing else is. Verified by the diff.
- [ ] 14. The grant and revoke tests go red when the audit row gets the wrong organisation, and when it gets the wrong actor. Verified by mutation, recorded.
- [ ] 15. The full-year norm test expects 1,929.27 (1,924 × 366 ÷ 365) and goes red if the divisor becomes 366.
- [ ] 16. `lazy-routes.spec.ts` goes red when an ordinary address is misspelled in its list. Verified once in a trial CI run or a local browser run.
- [ ] 17. No test name or heading in the two OK-version files and at `RegressionTests.cs:93` claims more than the test does. Verified by the reviewer.

**Parts D and E.**
- [ ] 18. A search of `docs/SECURITY.md` for `.cs:` followed by a number finds none, and every name that replaced a number exists in that file. Verified by a one-off search, recorded.
- [ ] 19. Each row in Part D's table is corrected. ADR-007, 008, 009 and 012 say at the top what changed and when. Verified by the reviewer against the code named in the row.
- [ ] 20. `tools/check_docs.py` passes in CI.
- [ ] 21. `SYSTEM_TARGET.md` differs only in lines the owner approved. Verified by the diff against the owner's answer.

## Risks & Conflicts

| Risk | What we do |
|---|---|
| The Guard blocks a good close, because GitHub's list is late or the wrong run is picked. In S144 a filtered list gave an old answer | No filter on status; the choice is made in the Guard and tested. The waiver is the way out |
| The Guard breaks and blocks every commit, or lets all through | It judges only close commits today, and that part is not touched. Criterion 5 |
| CI goes red because the package server is down | Accepted: the scan did not happen. Run it again |
| The demo step uses the same server as other tests | Its own database, dropped before the tests start |
| A deleted test covered something after all | Each deletion above says why. The reviewer reads the bodies, not the names |
| New references go stale again | Names instead of numbers. No promise beyond that |

**Against the invariants.** Auditability gets stronger (criterion 14). Access control is not changed, only described correctly. No product code changes, except three comments.

## Points for the Orchestrator

1. **The master question goes away.** It has been a gate since S63. K's run covers it, but it is a change to a standing gate and should be told to the owner, not only logged.
2. **"No run found" becomes a block.** Today it is allowed. It is not the same as "GitHub cannot be asked", which stays allowed under FAIL-009.
3. **Register text.** QUAL-327's line numbers in ci.yml have moved (now 82-93 and 228-235). QUAL-328's sentence about the role grant was overtaken by S154. Both rows need a note at close.
4. **The comment at init.sql:2314** is a one-line comment fix, but it is in the schema file. It can go with 15803.

## Readiness

Ready for review. Parts A to D can be planned now. Part E waits for the owner, and nothing waits for Part E.

## Revision history

- **Draft 1, 2026-12-24.** First version. All claims in QUAL-326 to 329 checked against `a1b947b0`.
