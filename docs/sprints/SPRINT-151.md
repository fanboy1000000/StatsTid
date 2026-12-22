# Sprint 151 — the test panel, Part 1: switch user (after the opening change)

| | |
|---|---|
| **Status** | **CLOSED 2026-12-22 (C-4)** (opened 2026-12-21). The opening change and Part 1 of the test panel are merged; every planned task is DONE and one unused id is DROPPED. **K is `68d5cab8`.** C-2 on K is green (`51123454105`); the owner's run on the other machine passed, 38 of 38; Step 7a had no blocker on either lens. **QUAL-302 is fixed while the month page is open; what remains is QUAL-337,** which S152 fixes. QUAL-303 is postponed by the owner to the SSO login. |
| **Plan** | `.claude/plans/PLAN-s151.md`, **FINAL**, by the `planner` from the refinement r11; Step 0b's cycles and rulings are in "Plan Review (Step 0b)" and `.claude/plans/s151/rulings/`. |
| **Theme** | **First, the opening change** that S150's close left to S151 (OQ-K-1, and one closed tag's mention). **Then the test panel, Part 1: switch user** (the owner's direction, 2026-12-20). The panel is test equipment, not part of the product. It lets the owner switch between the demo people in one click, for example send a month as an employee, switch to the leader and approve it, through a real login each time. It exists only when started by its own command, never in a production build, in CI's browser tests or on the server side. Parts 2 (chat with Claude) and 3 (investigate a wrong number) are planned later, together. |
| **Owner rulings in force** | **OQ-K-1** (2026-12-20): payroll's missing start-order dependency on the rule engine is S151's first change. **The owner's direction** (2026-12-20, after S150's close, `172e1881`): S151's theme is the test panel, Part 1 first, and R1 comes first. **The test panel's O-1 … O-3** (2026-12-18, `REFINEMENT-test-panel.md:12-16`): the owner is the only tester, on their own machine; from the chat Claude may explain, investigate and log, and may fix small display issues only on a separate branch after a yes, never pay or agreement rules; a wrong number gets a thorough analysis. **O-4** (Opus reviews) was a one-time thing for the refinement's r1 and r2 reviews on the other machine (owner, 2026-12-20, `44f178d2`): **S151 reviews on Fable as normal, and no review-floor waiver is owed.** **The Ponytail ideas are standing rules** (S150 C-5), with the line per `(unproven)` NOTE at each merge a checked step (`docs/WORKFLOW.md` Steps 5c and 7a). **Fix-now-or-later is told, not asked** (2026-12-19). **OR-F7** (2026-11-30): repository-level dependency hygiene waits, so Dependabot PRs #88 and #103 stay open. **QUAL-303** (2026-12-21, asked with options): what the app does when the login runs out with unsaved work is postponed to the full login with Statens SSO and Statens Brugeradministration; "Right now I want us to get the testing feature done". **Where the panel runs** (2026-12-21, asked with four options, the refinement Step 4 BLOCKER B-1): "My other machine". Docker does not run on this machine, so the owner uses the panel on their other machine, where Docker works; the panel's own local browser tests run there before the close, and the close records that run. |
| **Predecessor** | S150: close `74087931`, **close run `50631446374` green** on all seven jobs. C-5 `d3bf98bc`: run `50672167747` green, with the close run's counts and test names. The owner's `172e1881` (the test-panel requirements merged, and the direction): run `50677547965` green, the same tests. |
| **Base commit (Step 7a)** | **`74087931`**, the S150 close commit (`docs/WORKFLOW.md` step 7a). So the post-close commits `d3bf98bc`, `16704cbe`, `172e1881` and `44f178d2` fall inside S151's Step-7a diff. |
| **Orchestrator model** | Opus 5.5 seat, never switched (owner ruling 2026-09-29). Census: `trace` (Sonnet 5.5). Drafting: `planner` (Opus 5.5). Judgment: `reviewer` on Fable 5.2, the floor; requirement questions go to the `adjudicator`. Implementation by role name, on Opus and cheaper. External lens: Codex. |
| **Trials and checks this sprint runs** | No trial is open: the Ponytail trial ended at S150's C-5 with all four parts kept. **New this sprint:** the per-NOTE line at every merge is checked (Step 5c), and Step 7a repeats the cross-check over the sprint. **FAIL-009's ruling is in force:** the routing guard fails closed. The model-routing register gets S151's row at the close. |
| **Refinement** | `.claude/plans/test-panel/REFINEMENT-test-panel.md`, **r11, READY** (Step 4 closed at cycle 5: Codex APPROVED r10, Fable APPROVED r11). Started on the other machine (r1 to r6); r7 absorbed R1's census. See "Refinement record (Step 4)". |
| **Entropy scan (Step 0a)** | 2026-12-21 at `44f178d2`.<br>**Worktrees:** none beyond the main checkout; local branches: master only.<br>**Remote:** origin holds master and the two Dependabot branches of PRs #88 (NuGet; rebased by Dependabot after the close push, its CI green) and #103 (npm), both held by OR-F7. The `test-panel` branch was merged to master (`16704cbe`) and deleted by the owner. **DEBT, removed:** two stale local remote-tracking refs with no remote behind them, `local/master` (`1079924d`, S141) and `origin-local/master` (`d823d630`, S143), both already in master; deleted with `git update-ref -d`.<br>**Untracked:** `.claude/plans/s145/{b0,ca1,ca3,cb1,cb5}/`, `.claude/plans/s146/ADR-043-draft.md` and `Tidligere udbud/`, as at S150, none under `src/`, `tests/`, `tools/` or `frontend/`.<br>**Anti-patterns:** no `FindFirst("scopes")` (FAIL-001); only the two test projects reference the Rule Engine (PAT-005). S150 added six endpoints, and each declares its authorization: `CustomaryDayEndpoints.cs:445` (`LocalAdminOrAbove`), `EmployeeHrFactsEndpoints.cs:266` and `:345` (`HROrAbove`), `FlexCapExceptionEndpoints.cs:73`, `:110` and `:200` (`LeaderOrAbove`). Hard-coded localhost appears only in the frontend's health page (QUAL-023, registered) and the services' `launchSettings.json` development profiles. CLEAN.<br>**KB paths:** 21 citations do not resolve, none of them a new defect. 15 name gitignored `.claude/` files (14 refinements, 1 review pair), provenance pointers that are untracked by design. 5 are the known benign ones: ADR-018's never-created `EventStoreInterfaceTests.cs`, ADR-023's deleted `UserManagement.tsx`, and ADR-025's three unbuilt runbooks. 1 is new: ADR-014 `:95` cites `WeeklyCalculationPipeline.cs`, which S150 removed (TASK-15074, `dc5a27d3`), and the same sentence already carries the dated note that the pipeline is retired. CLEAN.<br>**Shortcuts (PAT-032):** 39 comments under 27 tags; no `shortcut(pending)`. Every tag's register row is open, narrowed or known, and SEC-059's FIXED row names its two comments as known residuals, **except one: DRIFT, fixed in TASK-15110:** `CustomaryDayRederivationWorklistTests.cs:125` named `shortcut(QUAL-BF-013)`, a tag closed at TASK-15051 (found at S150's C-5). After the fix: 26 tags. The comment count stays 39, because the line command never counted that docstring mention (it sits mid-line after `///`); only the tag count read it. The SMALLEST COMPLETE CHANGE block is identical in all nine places (`f57be923033c5ab9`).<br>**Freshness (soft, `tools/check_docs.py`, run locally at S150's C-5):** all hard checks pass. The same five anchored docs trail by more than three sprints: the security, quality and HR follow-up registers, `SPRINT-140.md`, and `docs/sprints/INDEX.md` (**DEBT**, as at S150). |
| **Baseline** | S150 final (close run `50631446374`): Unit 2501 · DemoSeed 203 · Regression 3536 · Smoke 10 · vitest 126 files / 1679 · e2e 7. Build 0 errors / 145 warnings; CA2100 114 (baseline 114). Re-measured at the first gate, never carried forward. |
| **Test Verified** | **The close run `51151379068` on `dbd02ed9` is GREEN on all seven jobs, with C-2's counts** (read 2026-12-22, C-5). **C-2 GREEN,** run `51123454105` on K `68d5cab8` (2026-12-22), all seven jobs green, read from the job logs and trx files: Unit 2501 · DemoSeed 208 · Regression 3536 / 3536 (none skipped) · Smoke 10 · vitest 142 files / 1807 · e2e 8 / 8, with `logout-waits.spec.ts` · the panel's build boundary "both builds clean" · CA2100 114 (baseline 114). **The panel's own tests: 38 of 38, no retries, at `3a38da81` on 2026-12-22, run by the owner on the other machine, not by CI.** K differs from that commit only under `docs/` and `.claude/`. |

## Plain-language summary

S151 does two things. **First, a one-line fix S150 left over.** In the test stack, the payroll service calls the rule
engine but did not say it needs the rule engine started first, so the two could start in the wrong order. Now it says
so. One test comment also still named a shortcut that S150 closed, and now it describes it as history.

**Then, the first part of a test panel.** Testing a time-registration system by hand means following one month through
several people: the employee sends it, the leader approves it, and HR follows up. Today that means logging out and in
for every step, and knowing which demo people belong together. The panel will give the owner a coloured strip saying
who they are, and one click to switch to "my leader" and back, with a real login each time, so access rules and the
audit trail are tested as they are. It is test equipment: it exists only when started by its own command and never in
the product.

The requirements were written while S150 was still being built, and S150 changed the norm, flex and possibly the demo
data. So before any plan is drafted, a check (R1) reads what S150 changed and what in the requirements it made stale.

## Told, not asked (decisions recorded for the owner)

1. **S151's task ids start at TASK-15110.** S150 used TASK-15000 … TASK-15100, so 15101 … 15109 stay unused and keep
   the two sprints' ids apart.
2. **The opening change is made by the Orchestrator under the Small Tasks Exception** (`CLAUDE.md`): three lines in
   `docker/docker-compose.yml`, which is the Orchestrator's own file, and one comment line in a test. Neither changes
   behaviour that a test measures, so no Step 5a review; Step 7a sees both. CI checks the stack still starts.
3. **Two stale local Git references are deleted** (Step 0a, above). Both pointed at old commits already in master.
4. **The O-4 correction** (`44f178d2`, committed after S150's close) rides S151's first push.
5. **R3 is registered as QUAL-302 and fixed in S151 with Part 1** (the owner's 2026-12-19 rule): "Log ud" removes the
   login before the page sends its last typed value, so that value is refused and lost. The correct behaviour is not in
   doubt: it is what "send month" already does before it sends (`SkemaPage.tsx:1449-1453`): send the page's waiting
   saves, wait for the answers, and stop and say so if one failed (adjudication c1, ruling W-1). It is one task with
   its test pass.
6. **The launch recipe's step 1 is fixed** (`.claude/skills/launch-demo-system/SKILL.md`, the Orchestrator's file): it
   skipped the reseed whenever more than 3000 demo users were loaded, which is wrong for a database volume made before
   S150 changed `init.sql`. It now also checks that the volume's schema is current, and reseeds if not.
7. **From the refinement's cycle-1 adjudication** (`.claude/reviews/S151-refinement-adjudication-c1.md`, the
   `adjudicator` on Fable 5.2; no owner question):
   - **"Log ud" follows the ordinary-user rule, not the tester's:** it stops only for a save still unsaved at the
     click, and does not wait when nothing is pending. A save refused earlier and since corrected does not stop it.
     The panel keeps its stricter switch rule on top.
   - **A value typed just before the computer sleeps survives the panel's renewal:** in test mode a request is
     checked when it is about to be sent and held if the login has ended; it is sent after renewal, and a failed
     renewal discards nothing. Panel code only; the product's QUAL-303 stays postponed.
   - **Charlotte's guaranteed rejected month carries no absence,** like Dorte's filled month, so both depend only on
     work time and allocation.
   - **If a guaranteed person is missing in a draw,** the generator skips the guarantee and names the person and the
     reason; a CI test pins all three at the default seed. (Klaus' guarantee skips silently today,
     `DemoGenerator.cs:728`, so the named line is new; found by the r8 drafter.)
   - **A CI step searches the production build** for the panel's names and texts, and fails if one is there.
   - **Growth:** Part 1 grows by one panel mechanism (hold and renew) and about six test cases in CI's existing jobs.
     No new CI job.
8. **From the refinement's cycle-2 adjudication** (`.claude/reviews/S151-refinement-adjudication-c2.md`, the
   `adjudicator` on Fable 5.2; no owner question):
   - **A guard against a replaced login's "not logged in" answer** (Codex's cycle-2 blocker). The server judges a
     login's end on its own clock, so a request the panel let through can still be answered 401, after the panel has
     renewed the login. In test mode the panel remembers which login each request carried. A 401 for a login that has
     since been replaced ends no session, reloads nothing and loses no typed value. A 401 for the current login behaves
     exactly as today. Panel code only. The stated limit: if the browser's and the server's clocks differ by more than
     the margin, a 401 to the current login behaves as in the product (QUAL-303, postponed).
   - **Charlotte's hand-run test repairs its own start state** before it runs (reopen, send, reject with its own
     reason), and the command reads the guaranteed month from the loaded manifest. So a re-run after a fix needs no
     reload.
   - **The owner's recorded run must be on the commit the Step 7a reviews name.** Any later change outside `docs/` and
     `.claude/` needs a new run, or a named line in the sprint log saying why it cannot affect the result.
   - **Growth:** one small panel mechanism (the guard) and about six more CI test cases. No new CI job.

## Task ledger

*Filled as tasks are dispatched. The close guard requires every `TASK-<n>` this log names to appear here with DONE,
CUT, DEFERRED or DROPPED (`docs/WORKFLOW.md` step 7, gate 6).* *The log also cites S150's tasks TASK-15000, TASK-15020, TASK-15051, TASK-15074 and TASK-15100 (Step 0a, the told items and TASK-15110's record), all DONE in S150.*

| Task | Disposition | Merge on master | Note |
|---|---|---|---|
| TASK-15110 | DONE | `a92944b2` (master, local) | The opening change: payroll's `depends_on: rule-engine` (`condition: service_started`, OQ-K-1); the closed tag's mention at `CustomaryDayRederivationWorklistTests.cs:125` reworded as history |
| TASK-15111-T | DONE | `f627a302` | W1: "Log ud"'s tests, written first and shown failing on today's code (AC-3b; QUAL-302); dispatched 2026-12-21 |
| TASK-15111 | DONE | `f627a302` | W1: "Log ud" waits for the page's saves (QUAL-302; point 8); the page-save registry and per-holder lock |
| TASK-15112 | DONE | `733ea31f` | W1: the leader's page reads `?year=&month=` (AC-1c); the cast file |
| TASK-15113 | DONE | `c3ddb573` | W1: the generator's guarantees for Dorte, Klaus and Charlotte (point 2; PC-17); dispatched 2026-12-21 |
| TASK-15113-T | DONE | `c3ddb573` | W1: AC-4's test pass on 15113's branch, with the skip list at seed 43 |
| TASK-15114 | DONE | `6954a5b3` | W2: the panel (gate, strip, tab lock, wrapper, switch, blank page, login page, boundary script) |
| TASK-15115 | DONE | `163b534e` | W2: renewal, the hold and the replaced-login guard (point 5.1 (a)-(e)) |
| TASK-15115-T | DONE | `163b534e` | W2: the guard's test pass |
| TASK-15116 | DONE | `07901baf` | W3: the panel's browser tests and the one command for the owner's machine |
| TASK-15117 | DONE | `f6b56205` | W1 fallout (told): the small items of the 15111 stack's Fable c3 — the uvist-alert pin, the unknown-approval alert text, the single alert slot, comments and a fallback unit test |
| TASK-15118 | DONE | `bfac2be7` | W3 fallout (told): the panel's strip must not cover the app page |
| TASK-15119 | DROPPED | — | fallout id, unused |
| TASK-15241 | DEFERRED | S152 | QUAL-337, from this sprint's Step 7a, goes into S152's month-page task |
| TASK-15244 | DEFERRED | S152 | the panel and test findings from this sprint's Step 7a |

## Handoff (the Orchestrator rewrites this block at every gate)

| | |
|---|---|
| **As of** | 2026-12-22: **done.** The close commit is `dbd02ed9`; its CI run is green. |
| **Phase** | Closed, C-1 to C-5 done. |
| **Pending gates** | None. |
| **CI** | CI-R1 red as planned; CI-W1 green (`50800795794`); **C-2 green (`51123454105`)**, the first CI run of W2 and W3; **the close run green (`51151379068`)**. |
| **Worktrees** | S152's work is parked as commits on its own branches while S151 closes. |
| **Next action** | None for S151. S152 is running and fixes QUAL-337. |

## R1 — the test-panel refinement checked against S150 (2026-12-21)

A `trace` agent (Sonnet 5.5) read r6 against S150's changes (`5b557e1e..d3bf98bc`) at `44f178d2`. Report:
`.claude/plans/s151/reports/R1-test-panel-vs-S150.md`.

- **Part 1's design stands.** S150 did not touch the login page, `api.ts`, `AuthContext.tsx`, `playwright.config.ts`
  or the correlation-id middleware; in `SkemaPage.tsx` it changed display code only, not the save timing, queue or
  token handling.
- **The cast is unchanged, shown by running the generator.** The full-scale generator, run at `5b557e1e` and at
  `44f178d2` for the same date (output outside the repository), gave identical trees, reporting lines, roles, part-time
  fractions and month outcomes. Klaus (`_0304`) is the guaranteed sent month because he is the lowest-numbered
  non-manager under Marianne (`DemoGenerator.cs:722-726`). S150's draw fingerprint (TASK-15020) pins the smoke scale,
  so on its own it could not have shown this.
- **The committed demo SQL** is `docker/postgres/99-demo-seed.sql`. S150 regenerated only its settings part; the people
  are byte-identical, and the months are not in that file.
- **Facts that changed** (absorbed in r7): line numbers; the generator now leaves 5 June and 24 December empty and
  moves absences off holidays, and the send check counts those days as covered; no new refusal on send, approve,
  reject or reopen; the rule engine's routes need a login token and the whole agreement configuration in the request,
  and pay no longer uses the weekly rule ids; no build stamps the commit on the containers yet; the launch recipe's
  step 1 (fixed, told item 6).
- **R3** had no register row and is now QUAL-302 (told item 5).
- **Needs a decision: none for Part 1.** One for Part 2's plan: a read-only chat session would need a login token to
  call the rule engine, which collides with Part 2's "never the login token". Recorded in r7 as an open question for
  that plan.
- **Not established:** whether work time on a public holiday is refused on save; the full-scale draw for other dates;
  anything that needs Docker.

## Refinement record (Step 4)

**r7** (2026-12-21): drafted by the `planner` (Opus 5.5) from R1's census; change report
`.claude/plans/s151/R7-change-report.md`. The Orchestrator registered the two losses the drafting found: QUAL-302's wording
was tightened (only the app's first calendar read ends a session), and **QUAL-303** (a save after the 8-hour login runs out
is lost on reload) was registered and put to the owner, who postponed it to the full login with Statens SSO.

**Cycle 1, both lenses BLOCKED.**
- **Internal (Fable 5.2):** 1 BLOCKER, 5 WARNING, 5 NOTE (`.claude/reviews/S151-refinement-reviewer-c1.md`).
  - **B-1:** the tests that prove a switch never saves under another person's name need the Docker demo stack, which
    does not run on this machine, and r7 keeps the panel out of CI. **Put to the owner, answered: "My other machine".**
  - **W-1:** the product "Log ud" inherits the tester's strict rules.
  - **W-2 … W-5:** the CI coverage of the logout mechanism, the calendar 401 test, retries, and the production-build check.
  - **N-1 … N-5:** missing criteria, two `(unproven)` NOTEs (generation at other seeds; a save after sleep), and test owners.
- **External (Codex):** 1 BLOCKER, 2 WARNING, 1 NOTE (`.claude/reviews/S151-refinement-codex-c1.raw.md`). The first run
  failed before it started, because PowerShell 5.1 split the prompt at its quotation marks; it was re-run from Git Bash
  with the prompt on standard input.
  - **B1:** renewal after sleep can discard an edit typed in the last second.
  - **W2:** no criterion proves the typing lock.
  - **W3:** the calendar 401 test can exercise the harmless path.
  - **N4 (unproven):** the production-build boundary.
- **Both lenses agree** the design is sound: a switch is a real login from an empty page, with no "act as" path and no
  server change. Every Part 1 file:line in r7 held when opened.
- **Adjudicated** (`.claude/reviews/S151-refinement-adjudication-c1.md`, `adjudicator` on Fable 5.2): every finding
  accepted, most with the exact text r8 must carry, except one half: Fable W-4's "retries off in CI" is declined. CI's
  two retries are an owner ruling (R3/OQ-2, `playwright.config.ts:20-22`), and a deterministic vitest twin carries
  the ordering proof. No owner question; the told items are in "Told, not asked", item 7.
- **`(unproven)` NOTEs, with their dispositions:**
  - **Fable N-2** (the guarantee "fails by name" could break generation at another `--seed`): **refuted by design**.
    The guarantee now skips with a named line instead of failing (Klaus' skips silently), and AC-4 pins the default
    seed. No trace needed.
  - **Fable N-4** (a save timer can fire with an ended login after sleep): **proved concrete** by Codex B1's case, and
    absorbed by the hold-and-renew guarantee.
  - **Codex N4** (the production-build boundary): **settled by design**. AC-5 becomes a named CI step with listed
    strings, shown red once by a deliberate import.
- **r8** (2026-12-21, the `planner`; change report `.claude/plans/s151/R8-change-report.md`) carries every ruling. The
  drafter found that the page's flush treats a refused save (422) as settled: it puts the stored value back, shows the
  reason and reports success (`SkemaPage.tsx:900-905`, `:963-993`). **The Orchestrator's reading of ruling W-1, for
  cycle 2 to test:** a save refused during the logout's wait stops the logout, so the reason is not lost with the page,
  and the flush must report refusals for that. A value refused before the click and never corrected does not stop it,
  because the page has already put the stored value back and nothing is pending. QUAL-302's resolution now says "was
  refused" too.
**Cycle 2 on r8** (`154efa70`):
- **Internal (Fable 5.2): APPROVED-WITH-WARNINGS,** 0 BLOCKER, 3 WARNING, 6 NOTE (1 unproven)
  (`.claude/reviews/S151-refinement-reviewer-c2.md`). It finds all eleven cycle-1 findings closed and the renewal design
  sound. Its warnings:
  - **W-1:** r8 does not carry the second half of the refusal reading.
  - **W-2:** Charlotte's browser test works once per demo load, but the procedure says "fix and re-run".
  - **W-3:** the owner's recorded run is not tied to the commit that closes.
- **External (Codex): BLOCKED,** 1 BLOCKER (`.claude/reviews/S151-refinement-codex-c2.raw.md`). Its other three cycle-1
  findings are closed, and it confirms the Orchestrator's refusal reading against the code. The blocker: renewing in
  place still lets a "not logged in" answer to a request sent with the old login clear the new login, by both paths,
  because nothing compares the login a request carried with the current one. Its case is a browser clock that trails
  the server.
- **The lenses disagree on the renewal design.** The `adjudicator` rules both reviews together.
- **Adjudicated** (`.claude/reviews/S151-refinement-adjudication-c2.md`): every finding accepted. **Codex's blocker
  stands, and Fable's "no late 401 can arrive" is overruled.** It held only while the browser's and the server's
  clocks agree, and the cycle-1 adjudication's own required sentence said the same and was wrong. It is replaced by
  guarantee (e), the replaced-login guard. Told items in "Told, not asked", item 8.
- **`(unproven)` NOTE Fable N-5** (whether the other machine has the Playwright browser, node packages and .NET for
  the one command): **open.** The evidence is the first run there. By design the command checks its prerequisites
  first and names anything missing with the command that installs it.
**r9** (2026-12-21, the `planner`; change report `.claude/plans/s151/R9-change-report.md`) carries every cycle-2 ruling.
The drafter searched `src/` for every route that answers 401: none does so after changing anything, which makes the
resend safe. It also corrected the audit-log fact row: the audit step covers reads too.

**Cycle 3 on r9** (`1cd3f37a`): **both lenses APPROVED-WITH-WARNINGS, no blocker.**
- **Internal (Fable 5.2):** 0 / 3 / 4, one unproven (`.claude/reviews/S151-refinement-reviewer-c3.md`). It confirms
  Codex's blocker and all nine of its own cycle-2 findings closed.
  - **W-1:** of the two ways r9 let the plan handle an ignored 401, one loses a value typed just before a month change.
  - **W-2:** case 4 does not check that the stored login survives.
  - **W-3:** AC-1's repair covers an approved month but not a sent one.
- **External (Codex):** 0 / 1 / 1 (`.claude/reviews/S151-refinement-codex-c3.raw.md`). Its blocker is closed, and it
  finds the resend safe.
  - **W-1:** the red run must switch the guard off too, or it cannot go red.
  - **N-1:** the audit-log claim is still too absolute.
- **The Orchestrator absorbed every warning and note as r10, without an adjudication.** Each has one evident fix, and
  the one choice made, the resend inside the same request, is the cycle-2 adjudicator's own lean. The edits are listed
  in r10's review record. Cycle 4 verifies them on both lenses.
- **`(unproven)` NOTE Fable N-2** (a request slow in transit is the same case as a clock difference): **settled by
  wording.** The limit now names transit time too; no evidence is needed.

**Cycle 4 on r10** (`7400a00a`, the edits only):
- **Codex: APPROVED,** clean (`.claude/reviews/S151-refinement-codex-c4.raw.md`).
- **Fable: APPROVED-WITH-WARNINGS,** 0 / 1 / 2 (`.claude/reviews/S151-refinement-reviewer-c4.md`). **W-1:** the two CI
  cases for the guard still accepted handing the 401 to the page, which r10 had just forbidden. Two notes on wording.
- **r11:** the Orchestrator's three edits for them. Cases 1 and 2 now require the resend, the final answer and the app
  rendering. A request that is not re-sent ends as an ordinary failure. The resend is stated as the rule.

**Cycle 5 on r11** (`7e9e79b0`, the internal lens only, the last cycle under the cap): **Fable APPROVED**, 0 / 0 / 1
(`.claude/reviews/S151-refinement-reviewer-c5.md`). The report omitted its model line; the Orchestrator added it from
the transcript, where every message is `claude-fable-5-2`. Its note goes to the plan: case 2's held answer must be
delivered within the calendar read's 10-second limit (`useCalendarBootstrap.ts:40`).

**The refinement is READY at r11.** Step 4 took five cycles. Both lenses' blockers came in the first two:
- cycle 1: Fable's "nowhere to run the tests", answered by the owner (O-5);
- cycle 1: Codex's "renewal after sleep";
- cycle 2: Codex's "a replaced login's 401".

Cycles 3 to 5 tightened tests and sentences. Codex's last word is APPROVED on r10, and r11 only tightened two of its
tests and two sentences.

## Plan Review (Step 0b)

**Draft 1** (`b311519f`, the `planner`; report `.claude/plans/s151/PLAN-draft1-report.md`): TASK-15111 … 15116 in three
waves, three paired passes (15111-T, 15113-T, 15115-T), fallout ids 15117 … 15119, five CI runs. The Orchestrator ruled
its six questions on their leans (`.claude/plans/s151/rulings/plan-d1-questions.md`):
- Chromium installed here;
- the early owner run offered;
- AC-5's red run local;
- Codex at Step 5a for TASK-15114, not 15116;
- TASK-15110 DONE at CI-R1;
- CI-W2 folded into C-2.

**Cycle 1** (2026-12-21):
- **External (Codex): BLOCKED,** 1 BLOCKER, 3 WARNING, 1 NOTE unproven (`.claude/reviews/S151-plan-codex-c1.raw.md`).
  - **The BLOCKER:** the gate keyed on Vite's mode alone, so `vite build --mode testpanel` would have put the panel in a
    production build.
  - **The warnings:**
    - "Log ud"'s two flushes could forget a refusal between them, with two 15 s budgets;
    - a hanging write could lock a switch forever;
    - AC-5's red run came before texts a later task creates.
- **Internal (Fable 5.2): APPROVED-WITH-WARNINGS,** 0 / 6 / 7, one unproven (`.claude/reviews/S151-plan-reviewer-c1.md`).
  It confirms coverage, the red-first placement and the build boundary.
  - **The warnings:**
    - the page lock has three users and no rule for who releases it;
    - DV-1 has no test that can fail without it;
    - the logout notice's Escape key and role;
    - the CI logout test can pass on a retry;
    - MB-1 had no guaranteed place to run;
    - several tests lack a named mutation.
- **The Orchestrator's rulings** (`.claude/plans/s151/rulings/step0b-c1.md`): every finding accepted. No requirement in
  r11 changes, so no adjudication was needed.
  - **The gate:** it is `command === 'serve' && mode === 'testpanel'`, and AC-5 searches both production builds.
  - **"Log ud":** captures both save sets once, under one 15 s deadline.
  - **A failed or hanging write** ends the switch's wait.
  - **The panel's texts** are constants owned by TASK-15114.
  - **The page lock** is counted per holder, with a lock-only entry for the renewal hold.
  - **New pins and mutations:**
    - MN-3 … MN-5;
    - MR-5 … MR-7;
    - the Escape case;
    - nonce values in the CI logout test.
  - **Moot:** Fable's W-5. Playwright's Chromium was installed here on 2026-12-21 (ruling Q-1), so MB-1 runs here.
- **`(unproven)` NOTEs:**
  - **Codex C-N1** (renewal needs a lock-only interface): **accepted as design**, merged with Fable W-1. No evidence
    needed.
  - **Fable N-4** (the generator's skip line has no pin): **open, with a step.** PRE-1 also runs the generator at a
    second seed; if a guarantee skips there, 15113-T pins it, otherwise the report says so.
- **DV-1 and DV-2 confirmed:** DV-1 with Fable W-2's tests; DV-2 in the coordinated form.
**Draft 2** (`c7980552`, the `planner`; report `.claude/plans/s151/PLAN-draft2-report.md`) carries every cycle-1 ruling.

**Cycle 2 on draft 2:** **both lenses APPROVED-WITH-WARNINGS, no blocker.**
- **Codex,** 0 / 1 / 1 (`.claude/reviews/S151-plan-codex-c2.raw.md`). A probe with the installed bundler showed that the
  red fixture could lose unused text exports.
- **Fable,** 0 / 1 / 4, one unproven (`.claude/reviews/S151-plan-reviewer-c2.md`). The per-holder lock count had no
  home, and a lock was lost when the page was left and re-entered. It re-ran the 401 search of `src/`, which confirms the
  plan.
- **Both keep all six of the drafter's † mutations;** MF-7 and MN-7 are reworded.
- **The Orchestrator's edits make the plan FINAL** (`f4b7075c`; § "Step 0b cycle 2 → final" in the plan):
  - the holder count lives in `pageSaves.ts`, with its own test and mutation MF-9;
  - the red fixture uses every text;
  - a vitest case ties the term list to the text module.

**Cycle 3 on the final edits:**
- **Codex: APPROVED**, no findings (`.claude/reviews/S151-plan-codex-c3.raw.md`).
- **Fable: APPROVED-WITH-WARNINGS,** 0 / 2 / 2 (`.claude/reviews/S151-plan-reviewer-c3.md`). The report omitted its model
  line; the Orchestrator added it from the transcript, where every message is `claude-fable-5-2`.
  - **W-1:** the lock count now outlives a logout, and no rule says who releases.
  - **W-2:** the red fixture would not keep `/__test/`.
  - **Its own words:** "Both are one-sentence fixes to briefs and need no further cycle from this lens if they are ruled
    in".
- **Ruled into the final plan:**
  - a holder counts whether or not a page is registered, and its release decrements once;
  - `Header` releases its holder on every path, with two more cases and MF-10;
  - the blank page's path is a constant in the text module;
  - the term-list test covers every export minus a named product list.
- **No cycle 4.** TASK-15111's and TASK-15114's Step 5a reviews verify these edits in the code.

**Step 0b is closed: the plan is FINAL.** Codex's last word is APPROVED; Fable's last warnings are ruled in.

**`(unproven)` NOTEs at the close of Step 0b:**
- **Fable c2 N-2** (Vite may write the mode name into the test-mode build): **open** until TASK-15114's first boundary
  run. A red there is reported with its match, never cured by dropping the term.
- **Fable c1 N-4** (the generator's skip line has no pin): **proved by PRE-1** (below). At seed 43 all three guarantees
  skip, so TASK-15113-T pins the skip list there (M-D2).

## PRE-1 — the generator at three dates and a second seed (2026-12-21)

The full-scale generator ran four times, each with output outside the repository
(`C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\pre1\`), and each exited 0:
- **Seed 42, at 2026-06-15, 2026-12-01 and 2027-01-01:** Dorte (`_1986`), Klaus (`_0304`) and Charlotte (`_1424`) report
  to `demo_styx1_0025` and are not managers. So the three AC-4 dates all generate, and every guarantee applies.
- **Seed 43, at 2026-12-01:** all three report elsewhere (`_0024`, `_0013`, `_0018`). So at seed 43 every guarantee
  skips, and the skip path runs (PC-17; M-D2 is live).
- `git status` showed no change in the repository from the runs.

## Wave 1 — "Log ud", the leader's page, the cast file and the demo data

Briefs `.claude/plans/s151/TASK-15111-T.md`, `-15111.md`, `-15112.md`, `-15113.md`, `-15113-T.md` (the `planner`, from
the FINAL plan), with the Orchestrator's rulings at dispatch (`.claude/plans/s151/rulings/w1-dispatch.md`):
- **Q-1:** Klaus' guarantee names `demo_styx1_0304`. At seed 42 it is the same person, and no pin moves (PIN-1's worlds
  are smoke scale, `PinnedWorlds.cs:17`).
- **Q-2:** a comment-only edit of `ScaleConfig.cs:64-74` is authorized.
- **Q-3 and Q-4:** the report path and the build lock.
- **The worktree junction:** an agent makes it itself if it is missing.

### TASK-15111-T — "Log ud"'s tests, written first (`ux`, Sonnet; returned 2026-12-21)

- **Branch** `worktree-agent-aae2fe23d1f7aa71b`, tip `c4c5e016`: one commit on local master `49a398c8`, three test-only
  files: `Header.logoutWaits.test.tsx` (13 cases), `frontend/e2e/logout-waits.spec.ts`, and the additive helper
  `frontend/e2e/helpers/workingDay.ts`. Report `.claude/plans/s151/reports/TASK-15111-T-report.md`.
- **Red on today's code, as required:**
  - **All ten F cases fail by an assertion.** Each first checks that the login is still stored right after the click,
    and today `logout` removes it at once.
  - **The three R cases pass.**
  - **The full vitest run on the base:** 127 files and 1692 tests, with exactly those ten failing.
  - `tsc`, lint, `typecheck:e2e` and the build exit 0.
- **The browser test** writes as `emp003`, whom no other spec uses, in a month and with values derived from the run
  nonce and the retry number. It is "CI-pending (CI-R1)": three facts to confirm there are listed in the report.
- **Found, not fixed:** none.

**CI-R1** (red by design): `ci/s151-r1` = `c4c5e016`, draft PR #107, run `50789708665`. Expected:
- `e2e-tests` red on exactly `logout-waits.spec.ts`;
- `frontend-build` red at "Run vitest" on exactly the ten F cases;
- every other job green, including Smoke and the E2E stack started from TASK-15110's compose file.

**CI-R1, read by hand** (run `50789708665` on `c4c5e016`). The jobs that have finished are red or green exactly as
planned:
- **`e2e-tests`: red on exactly `logout-waits.spec.ts`,** on all three attempts (the configured retries). After the
  fresh login the "Fra" field is empty (`expect(locator).toHaveValue(expected) failed … value=""`): the value typed
  before "Log ud" was lost. This is QUAL-302's symptom, shown in a real browser against the stack. **7 passed:** every
  other browser test.
- **`frontend-build`: red at "Run vitest" on exactly the ten F cases** of `Header.logoutWaits.test.tsx`:
  - "10 failed | 1682 passed (1692)";
  - "1 failed | 126 passed (127)" test files.

  The steps before it (OpenAPI freshness, lint, the e2e typecheck and the build) are green, so the test files compile
  on the base.
- **Smoke: green.** The E2E stack started too. Both use `docker/docker-compose.yml` with TASK-15110's start-order
  line, so **TASK-15110 is DONE** (Q-5, ruled).
- **Green:** `docs`, `gitleaks`, `lizard`.
- **`build-and-test`: green,** with the base's counts (CI-R1 is base plus test files): Unit 2501, DemoSeed 203,
  Regression 3536 / 3536, 0 errors / 145 warnings.
- **CI-R1 is complete, exactly as planned:** the two planned reds and nothing else. AC-3b's browser test and vitest twin
  are shown red on today's code in CI. The PR #107 evidence stays open until the close (closed unmerged before the
  master push).

**TASK-15111** (the fix) was dispatched into 15111-T's worktree, on its branch, as the brief names.

### TASK-15113 — the generator's guarantees (`backend-infrastructure`, Opus; returned 2026-12-21)

- **Branch** `worktree-agent-af8c3f027f3aabbc5`, tip `e993b979`, on local master `49a398c8`. Four files under
  `tools/StatsTid.DemoSeed/`: `DemoGenerator.cs`, `Program.cs`, `README.md`, and `ScaleConfig.cs`, which is comment
  only (Q-2). Report `.claude/plans/s151/reports/TASK-15113-report.md`. The harness refused the agent's write to the main
  checkout, so the report went to the scratchpad fallback (Q-3) and the Orchestrator copied it in.
- **What it does:**
  - Klaus (`_0304`, a sent month), Dorte (`_1986`, a filled month not sent, no absence) and Charlotte (`_1424`, a rejected
    month, no absence) each get their guarantee by name (Q-1). No random number is drawn.
  - A guarantee whose person is not an active non-manager report of `demo_styx1_0025` is skipped and recorded in
    `SkippedGuarantees`, and the command prints one `guarantee skipped: <user> — <reason>` line per skip. The exit code
    stays 0, because 15113-T's CI test is what fails on a skip (FAIL-006).
- **Measured:**
  - The build: 0 errors, 145 warnings, CA2100 114.
  - DemoSeed 203/203 with no test edited.
  - The generator at seed 43 prints three named skips; at seed 42 it prints none at any of the three dates.
  - Everyone else's manifest data is identical to PRE-1's base output at every seed-42 date.
  - The SQL generated for 2026-06-15 is byte-identical to the committed file.
  - GOLDEN-CHECK printed nothing.
- **Cross-domain needs:**
  - `GeneratorStructuralTests.cs:244-246`'s comment becomes false when W2 changes the login page: given to 15113-T.
  - The launch skill's persona list: the Orchestrator's O-7.
- **Found, not fixed:** `tools/StatsTid.DemoSeed/README.md:52-53` calls the manifest "committed", but it is gitignored.
  A one-line fix within 15113's own file, made at the stack's merge (told).

**TASK-15112** (the leader page's month and the cast file) was dispatched from local master `d17a100a`.

### TASK-15112 — the leader's page reads `?year=&month=`; the cast file (`ux`, Sonnet; **MERGED** `733ea31f`)

- **Branch** `worktree-agent-a548dbf8073f73409`, commit `2101f9af`. Three files:
  - `TeamOversigt.tsx`: 15 lines in, 3 out;
  - `__tests__/TeamOversigt.monthParam.test.tsx`: new, 8 cases;
  - `frontend/src/testpanel/testpanel-cast.json`: new, schema 1, seven people, data only, imported by nothing.

  Report `.claude/plans/s151/reports/TASK-15112-report.md`.
- **The behaviour:** the page opens on the address's month with the month grid's checks, each field on its own
  (`TeamOversigt.tsx:455-460`, the same as `SkemaPage.tsx:321-332`). This was the brief's open point, already settled at
  dispatch: "the same range checks as the month grid" means each field on its own. The arrows do not write to the
  address.
- **Red first:**
  - **The F case** ("opens on ?year=2024&month=11") failed on the base by the revert patch: "Expected … November 2024 /
    Received: Marts 2026".
  - **The seven R cases** were green on the base.
  - **MT-1** (the range comparisons removed) turned five R cases red. The two non-integer cases stayed green, as
    expected, since the integer check remained.
- **Merge row:**
  - task 15112 · branch `worktree-agent-a548dbf8073f73409`;
  - build ✓ · **5α PASS**, the `constraint-validator` on Sonnet (every check, frozen files untouched, the test-mode
    boundary held, `api.ts` and `AuthContext.tsx` unchanged);
  - **5a internal SKIP:** a pure UI change with no backend change (`docs/AGENTS.md:406`), as the plan's review table
    says; Step 7a sees it;
  - **5a Codex:** none (not a high-risk category);
  - **`(unproven)` count: none** (no Step-5a review file);
  - mutation MT-1 run on the branch · merged `733ea31f`.
- **GATE on master `733ea31f`:** `tsc` 0, lint 0, `typecheck:e2e` 0, build 0; **vitest 127 files / 1687 tests,
  all green** (1679 + 8). GOLDEN-CHECK printed nothing.
- **Found, not fixed:** none. The cast's two spot-checked rows match `99-demo-seed.sql` (5α). The demo password
  `password` matches the login page's and the launch skill's.

### TASK-15111 — "Log ud" waits (`ux`, Sonnet; returned 2026-12-21)

- **On 15111-T's branch:** commits `53fd57f4` and `9d729d5a` (tip). Report `.claude/plans/s151/reports/TASK-15111-report.md`.
- **What it does:**
  - **The registry** `frontend/src/lib/pageSaves.ts` exports `lock`, `flushAndLock`, `registerPageSaves`,
    `isPageLocked`, `subscribePageSaves`, `SaveOutcome` and `worstOutcome`. It counts holders whether or not a page is
    registered, and each release frees once.
  - **The month grid** answers each save saved, refused or failed, and registers one coordinated flush with one
    15-second deadline. It reads the registry's lock into `editLocked` and refuses row-preference changes while locked.
  - **The header** waits, and shows "Ikke alt er gemt" with "Log ud alligevel" and "Bliv på siden". Escape, ✕ and the
    overlay act as "Bliv på siden". It releases its holder on every path.
- **Measured:**
  - **15111-T's 13 cases are green, unedited.**
  - Vitest 129 files / 1704 tests on the branch.
  - `tsc`, lint, `typecheck:e2e` and build exit 0.
  - **MF-1 … MF-10 each turned a test red,** plus MF-11, the agent's own, for the row-preference guard. The first MF-4
    attempt stayed green because the flag was set in the wrong place; it was redone, and its two cases went red.
- **Found, not fixed:** after a failed flush, the saves are re-queued with no timer, so "Bliv på siden" retries only on
  the next edit. "Send month" behaves the same today; QUAL-242 covers this family. Dispositioned at the stack's merge.
- **Step 5α on the stack** (the `constraint-validator`, Sonnet): every check passed but one, a documentation gap. The
  e2e spec's docstring stated no kind and no red conditions. The Orchestrator added them on the branch (`9547c0a6`,
  comment only: kind F, shown red in CI-R1). No file outside the authorized lists; `api.ts`, `AuthContext.tsx` and
  `Dialog.tsx` unchanged; no existing expected value changed.
- **Step 5a cycle 1, both on `9547c0a6`:**
  - **Codex** (JWT/auth: session ending): **BLOCKED**, 1 BLOCKER (`.claude/reviews/S151-TASK-15111-5a-codex.md`).
  - **Fable 5.2: BLOCKED,** 1 BLOCKER, 1 WARNING, 6 NOTES, 4 of them `(unproven)` (`.claude/reviews/S151-TASK-15111-5a-reviewer.md`;
    the report omitted its model line, and the Orchestrator added it from the transcript, where every message is
    `claude-fable-5-2`).
- **The BLOCKER, found by both:** after the 15-second timeout the timed-out saves leave tracking
  (`SkemaPage.tsx:1148`; `flushBounded` `:822-827`). So "Bliv på siden" then "Log ud" again logs out at once while a
  save is still outstanding. A timed-out "Godkend måned" then a first "Log ud" does the same (Fable's route B). Saves
  queued behind a hung one can then go out without a login: QUAL-302 again, by a longer route.
- **The Orchestrator's rulings, R-5a-1** (`.claude/plans/s151/rulings/r5a-15111-c1.md`):
  - **Built in the fix-up:**
    - a record of sent-or-queued, unsettled saves, kept apart from the timeouts' release, with two new cases and their
      mutations;
    - the registry test's overclaim corrected;
    - a "Logger ud…" waiting label;
    - the notice's first focus on "Bliv på siden";
    - small test and order fixes.
  - **Evidence steps:**
    - the lock-stops-typing mutation;
    - a pin for the preference flush's refusal;
    - a probe for an approval request under way at the "Log ud" click (reported, not fixed).
  - **Recorded only:** the no-timer re-queue after a failed save, as a QUAL-242 note. The fix-up went to TASK-15111's
    agent on the same branch; cycle 2 verifies it.
- **`(unproven)` marks in the stack's 5a files so far: 4, all Fable's** (Codex 0). Each gets its line at the merge,
  after cycle 2.

**The 15111 stack, fix-up 1** (TASK-15111's agent, R-5a-1; commits `1a0ead06`, `59f76844`, `ad91e4e2`; report §
"Fix-up 1"):
- **The BLOCKER is fixed.** `SkemaPage.tsx` keeps `unsettledSavesRef`, a record of saves sent or queued and not yet
  answered. The timeouts still stop waiting for a save, but never remove it from this record, and the coordinated flush
  builds its set from the record. Both routes are now covered:
  - **Route A:** timeout → "Bliv på siden" → "Log ud".
  - **Route B:** a timed-out "Godkend måned" → "Log ud".
- **Two new cases in `Header.logoutHung.test.tsx`,** red on the old logic and green with the fix. **MF-12** (the record
  cleared on the flush's timeout) turns route A red; **MF-13** (cleared on `flushBounded`'s release) turns route B red.
- **The smaller items:**
  - the registry docstring corrected;
  - "Logger ud…" with `aria-busy` while waiting;
  - "Bliv på siden" first and focused (MF-14);
  - the unmount-during-wait case (MF-15);
  - `release()` before `logout()`;
  - MF-2's deviation recorded.
- **Evidence steps:**
  - **Item 6:** the lock-stops-typing mutation (MF-16) turns 15111-T's typing case red, so that case is not vacuous.
  - **Item 7:** the prefs-only refusal mutation (MF-17) turns two existing pins red, so no new pin was needed.
  - **Item 8 (Fable's `(unproven)` NOTE): PROVED.** "Godkend måned" pressed while a save is held, then "Log ud": the
    approval POST leaves with no `Authorization` header and is lost. The control without "Log ud" carries the token.
    The gap predates this change.
- **Measured:** vitest 130 files / 1708 tests green; `tsc`, lint, `typecheck:e2e` and build 0.

**Fix-up 2, ordered by the Orchestrator (told, the owner's fix-now rule):** item 8's defect is fixed in this stack. It
is the QUAL-302 family (logout losing work), one task with its tests, and its correct behaviour mirrors point 8, so it
is not in doubt. "Log ud" waits for a page action already under way, "send month" or a row-preference change, under the
same single 15-second deadline as the saves. A new action cannot start while "Log ud" holds the lock. Three cases, each
with a mutation. Cycle 2 on both lenses then reviews fix-ups 1 and 2 together.

**Fix-up 2** (`c745c348`, `c7bffd9b`): "Log ud" waits for "Godkend måned" and a row-preference change already under
way (`actionsRef` and `trackAction`), under the same single 15-second deadline.
- `handleApprove` refuses while a holder holds the lock.
- **Three cases,** red on the earlier code ("`expected [ null ] to deeply equal …`": the request left without a login)
  and green after. MF-18, MF-19 and MF-20 each turn their case red.
- **Measured:** vitest 130 files / 1711 tests; `tsc`, lint, `typecheck:e2e` and build 0.
- **Declared deviation, accepted:** `frontend/src/hooks/useSkema.ts` is outside the authorized list but inside `ux`'s
  scope. `employeeApprove` and `submitAndApprove` now return `'ok' | 'rejected' | 'failed'`, so the page can tell a 500
  from success. Only `handleApprove` reads it; Fable c2 checked the other callers.

**Step 5a cycle 2, on `c7bffd9b`:**
- **Codex: APPROVED, clean** (`.claude/reviews/S151-TASK-15111-5a-codex-c2.md`). Both routes are closed, with no
  tracking or lock leak.
- **Fable 5.2: APPROVED-WITH-WARNINGS,** 0 / 1 / 5, two `(unproven)` (`.claude/reviews/S151-TASK-15111-5a-reviewer-c2.md`).
  - Every cycle-1 item is closed, and there is no remaining path for "Log ud" to remove the login while a save or a
    tracked action is unsent or unanswered.
  - **Its W:** when the approval or a row-preference change is what failed during the wait, the notice still says
    "registrations were not saved", which is untrue.
- **Fix-up 3, ruled by the Orchestrator (told):** the page says what actually failed. The product text (Danish) is set
  by the Orchestrator:
  - **saves** keep today's line;
  - **the approval:** "Din måned er måske ikke sendt til godkendelse. Hvis du logger ud nu, kan afsendelsen gå tabt.";
  - **a row-preference change:** "Din ændring af rækkerne blev ikke gemt. Hvis du logger ud nu, kan den gå tabt.";
  - **more than one kind:** each line, saves first;
  - the page's "uvist" save alert appears only when a save is actually hung.
- **The two `(unproven)` NOTEs** (an action held past 15 s; no stray GET after logout) get their mutation runs, with a
  case added where a mutation survives. Two comment fixes are included.

**A pattern to record:** three Fable `reviewer` reports this sprint (refinement c5, plan c3, and 15111 c1 and c2) omitted
the required `reviewed-by-model:` first line even when the prompt asked for it. Each time the Orchestrator added it from
the transcript, labelled as added. The close guard reads that line, so this is checked at every save.

**Fix-up 3** (`26413808`): the page says what actually failed.
- The flush reports which kinds did not settle (`SaveKind`, `SaveReport`; `flushAndLock()` also returns `kinds`, an
  additive change for TASK-15114 and 15115). The header shows one line per kind, saves first, in the ruled Danish text.
  The "uvist" save alert appears only when a save is hung.
- **Mutations:** MF-21, MF-22 and MF-23 each turn their case red. **MF-24** (actions outside the deadline) and **MF-25**
  (logout before the preference refetch) **survived on the old cases**, so cases were added; both are now red under
  their mutation.
- **Measured:** vitest 130 / 1714 on the branch; `tsc`, lint, `typecheck:e2e` and build 0.

**Step 5a cycle 3, on `26413808`:**
- **Codex: APPROVED, clean** (`.claude/reviews/S151-TASK-15111-5a-codex-c3.md`).
- **Fable 5.2: APPROVED,** 0 / 0 / 4, one `(unproven)` (`.claude/reviews/S151-TASK-15111-5a-reviewer-c3.md`; this time with
  its model line). It confirms: no path ends the session while a save or tracked action is unsent or unanswered, and
  the `pageSaves.ts` change is additive.

### The 15111 stack — **MERGED** `f627a302`

- **Merge row:**
  - TASK-15111-T + TASK-15111 · branch `worktree-agent-aae2fe23d1f7aa71b`;
  - build ✓ · **5α:** one docstring gap, fixed `9547c0a6`, then PASS;
  - **5a-R:** Fable c1 BLOCKED → c2 APPROVED-WITH-WARNINGS → c3 APPROVED;
  - **5a-C:** Codex c1 BLOCKED → c2 APPROVED → c3 APPROVED (JWT/auth);
  - **`(unproven)` count: 7** (below); mutations MF-1 … MF-25 on the branch · merged `f627a302`.
- **The `(unproven)` NOTEs, each with its disposition** (all Fable's; Codex raised none):
  - **c1, an approval or preference request under way at the click** (evidence: a probe asserting the request's
    `Authorization` header): **proved** (the header was null), **fixed** by fix-up 2.
  - **c1, no mutation shows the lock stops typing** (evidence: remove `heldByRegistry` from `editLocked`): **refuted.**
    MF-16 turns 15111-T's typing case red, so the case is not vacuous.
  - **c1, the preference flush's refusal has no pin** (evidence: a prefs-only refusal mutation): **refuted.** MF-17
    turns two existing pins red.
  - **c1, which control the notice focuses first:** **settled by design.** "Bliv på siden" is first and focused,
    pinned by MF-14.
  - **c2, no test holds an action past 15 s** (evidence: MF-24): **proved** (MF-24 survived), a case added.
  - **c2, no stray GET after logout** (evidence: MF-25): **proved** (MF-25 survived), a case added.
  - **c3, the "uvist" save alert only when a save is hung has no test** (evidence: revert `SkemaPage.tsx:1184` and run):
    **open.** The case goes into TASK-15117 (below).
- **GATE on master `f627a302`:** `tsc` 0, lint 0, `typecheck:e2e` 0, build 0; **vitest 131 files / 1722 tests, all
  green**. GOLDEN-CHECK printed nothing; `api.ts`, `AuthContext.tsx` and `Dialog.tsx` are unchanged.
- **QUAL-302 is fixed in code.** Its browser test, red in CI-R1, is due green at CI-W1.

**TASK-15117 (fallout, `ux`; told, the owner's fix-now rule): the remaining small items of Fable c3, one task.**
1. The open `(unproven)` NOTE: a case where a row-preference PUT is never answered. At 15 s the row line shows, and no
   "Kunne ikke gemme" alert is on the page; shown red by reverting `SkemaPage.tsx:1184`.
2. The page alert for an unanswered approval says the outcome is unknown, not that it failed. The Orchestrator sets the
   product text: "Det er uvist, om måneden blev sendt til godkendelse ({måned}): Serveren svarede ikke inden for 15
   sekunder."
3. With a save and an approval both unanswered, the page keeps the save alert (registrations first) rather than letting
   the approval alert overwrite it.
4. The `Header.tsx:19-20` comment, the `makeMonthForTest` alias, and a direct unit test of `flushAndLock()`'s
   bare-outcome fallback.

Its own Step 5α and 5a; it merges before W2's TASK-15114 touches `pageSaves.ts`'s callers.

### TASK-15117 — the small items after the "Log ud" fix (`ux`, Sonnet; **MERGED** `f6b56205`)

- **The brief** is the Orchestrator's (`.claude/plans/s151/TASK-15117.md`). Branch `worktree-agent-a13a8cfbefa528364`,
  commit `8e06a89e`, plus the Orchestrator's docstring line `fcbbe08f`. Report `.claude/plans/s151/reports/TASK-15117-report.md`.
- **Built:**
  - the "uvist only when a save is hung" rule is pinned (a hung row-preference PUT shows the row line and no "Kunne
    ikke gemme" alert);
  - an unanswered approval's alert reads "Det er uvist, om måneden blev sendt til godkendelse ({måned}): Serveren svarede
    ikke inden for 15 sekunder." (the Orchestrator's text);
  - a hung save keeps the page's one alert;
  - the comment, alias and bare-outcome fallback test.
- **Mutations:** M1 … M4 each turn their new test red. Item 3's scenario had to be reordered after a first draft passed
  under M3; Fable confirmed the final order is real and reachable.
- **Merge row:**
  - TASK-15117 · build ✓ · **5α PASS** · **5a-R:** Fable c1 **APPROVED** 0 / 0 / 1 (its note, the docstring, fixed at the
    merge `fcbbe08f`) · **5a-C:** none (messages and tests only; the session-ending logic is unchanged);
  - **`(unproven)` count: none**;
  - mutations M1 … M4 · merged `f6b56205`.
- **It closes c3's open `(unproven)` NOTE** on the 15111 stack ("the uvist save alert only when a save is hung has no
  test"): **proved and pinned.** Reverting `SkemaPage.tsx:1184` turns the new case red.
- **GATE on master `f6b56205`:** `tsc`, lint, `typecheck:e2e` and build 0; **vitest 131 files / 1726 tests**, all green.
  Covered by CI at C-2 (CI-W1 ran on `dc2d94b3`, before this merge).

### TASK-15113-T — AC-4's test pass (`test-qa`, Sonnet; returned 2026-12-21)

- **On 15113's branch, after merging master `733ea31f`** (for the cast file; merge `d590553e`): commits `b9d298f9`
  and `66e6e41c`. Report `.claude/plans/s151/reports/TASK-15113-T-report.md`.
- **What it adds:**
  - `TestPanelCastTests.Full_Seed42_TheCastExistsAndTheThreeGuaranteedMonthsHold` (kind F, a Theory over 2026-06-15,
    2026-12-01 and 2027-01-01). It reads the cast file from the test output, checks every person, and checks the
    guaranteed months.
  - `Full_Seed43_AllThreeGuaranteesAreRecordedAsSkipped` (kind N, M-D2).
  - One `None` link in the csproj.
  - The ordered comment-only rewording at `GeneratorStructuralTests.cs:244-245`.
- **Red first:**
  - The Theory failed on the reverted generator at all three dates ("`demo_styx1_1986` must have exactly one … entry
    (has 0)").
  - **M-D1** (Charlotte's absences not cleared) and **M-D2** (the skip not recorded) each turned their target red.
- **Measured:** the build 0 errors / 145 warnings / CA2100 114; **DemoSeed 207/207** (203 + 4); GOLDEN-CHECK nothing.

**The stack's Step 5α** (the `constraint-validator`, Sonnet): **PASS.**
- Every file is authorized per commit.
- `ScaleConfig.cs` and `GeneratorStructuralTests.cs` change in comments only.
- No frozen file moved, and no random draw was added.

**Step 5a cycle 1, internal** (Fable 5.2; no Codex, since no high-risk category): **APPROVED-WITH-WARNINGS**, 0 / 1 / 6,
two of them `(unproven)` (`.claude/reviews/S151-TASK-15113-5a-reviewer.md`).
- **What it verified itself:** no extra draw; nobody else's data moves, from its own manifest comparison; the SQL is
  byte-identical; the smoke-scale pins are untouched; the loader gets what it needs.
- **W-1:** the README put `demo_admin` in STYX1, but it is homed at MINX.
- **N-5:** README:52-53 still called the manifest committed.
- **N-1:** Dorte's `clearAbsences` is unpinned, because she has no random month on the three dates.
- **N-2 (unproven):** the outcome overwrite may be unpinned.
- **N-3 (unproven):** "report of the leader" is not the same as "in her unit".
- **N-4:** Dorte's full time and the shared password are not compared.
- **N-6:** two record-only points.

**The Orchestrator's rulings:**
- **W-1 and N-5:** fixed by the Orchestrator on the branch (`a67c79bb`, README only). The sentence now says the six
  `demo_styx1_*` people are in STYX1 and `demo_admin` is homed at MINX, and that the steps generate the manifest.
  **r11's "all in STYX1" carries the same slip;** it is corrected in the refinement at the next refinement touch, and
  the cast file is right.
- **N-1 … N-4:** sent back to 15113-T's agent, told:
  - a fourth date where Dorte has a random month, with its mutation;
  - the outcome-overwrite mutation run;
  - a unit-membership assertion;
  - the no-fraction and password assertions.
- **N-6:** record only.
- **The `(unproven)` NOTEs:**
  - **N-2:** its evidence is the mutation run in the fix-up.
  - **N-3:** its fix is the assertion; the evidence that would prove the hypothesis (a seed with a sideways case among
    the three) is not sought, because the assertion guards it either way.

**The 15113-T fix-up** (`a90db618`, TASK-15113-T's agent):
- **N-1:** a fourth Theory row, 2026-04-01, where Dorte has a random month with two absences. The mutation
  `clearAbsences: false` turns that row red.
- **N-2:** the outcome-overwrite mutation is killed by two rows: Klaus at 2027-01-01, and Dorte at 2026-04-01.
- **N-3:** the unit-membership assertion.
- **N-4:** the no-fraction and password assertions.
- **Measured:** DemoSeed 208/208; the build 0 errors / 145 warnings.

**Step 5a cycle 2** (Fable 5.2, the fix-up only): **APPROVED-WITH-WARNINGS**, 0 / 1 / 2, one `(unproven)`
(`.claude/reviews/S151-TASK-15113-5a-reviewer-c2.md`). Every cycle-1 finding is closed.
- **W-2:** the test's docstring still said "three dates" and missed the new red conditions.
- **N-7 (unproven):** the new test comment says "the team page lists by unit".

The Orchestrator checked N-7 against the code: the team overview's roster is the leader's designated-approver set,
which follows the reporting line, not the unit (`ApprovalEndpoints.cs:1146-1150`). The docstring and that comment were
corrected on the branch (`cfe2dd6b`, comment only).

### The 15113 stack — **MERGED** `c3ddb573`

- **Merge row:**
  - TASK-15113 + TASK-15113-T · branch `worktree-agent-af8c3f027f3aabbc5`;
  - build ✓ · **5α PASS** · **5a-R:** Fable c1 APPROVED-WITH-WARNINGS, then c2 APPROVED-WITH-WARNINGS, both cycles'
    findings absorbed · **5a-C:** none (no high-risk category; the plan's table);
  - **`(unproven)` count: 3** (below);
  - mutations M-D1, M-D2, the `clearAbsences` mutation and the overwrite mutation run on the branch · merged `c3ddb573`.
- **The `(unproven)` NOTEs, each with its disposition:**
  - **c1 N-2** (the outcome overwrite may be unpinned; evidence: delete `DemoGenerator.cs:764` and run the suite):
    **refuted.** The mutation turns two rows red (Klaus 2027-01-01, Dorte 2026-04-01), so the overwrite is pinned.
  - **c1 N-3** ("report of the leader" is not "in her unit"; a sideways move could take a guaranteed person off her team
    page with AC-4 green): **refuted.** The team page lists the designated-approver set, which follows the reporting
    line (`ApprovalEndpoints.cs:1146-1150`), so a unit move does not take anyone off it. The unit is pinned as well.
  - **c2 N-7** (the test comment's "lists by unit" may be wrong): **proved, and fixed.** The comment was wrong; it now
    names the reporting line (`cfe2dd6b`).
- **GATE on master `c3ddb573`:** `dotnet build -m:2` 0 errors, **145 warnings** (the baseline); **DemoSeed 208/208**;
  GOLDEN-CHECK printed nothing.
- **For later:** r11's line "First cast, all in STYX1" carries the same slip as the README did (`demo_admin` is homed
  at MINX). It is corrected at the next refinement touch; the cast file and the README are right.

## Wave 2 — the panel

Briefs `.claude/plans/s151/TASK-15114.md`, `-15115.md`, `-15115-T.md` (the `planner`), with the Orchestrator's rulings at
dispatch (`.claude/plans/s151/rulings/w2-dispatch.md`):
- **Q-1: "Anden demobruger" takes any username.** Every local user is test data and shares the demo password; a
  `demo_…`-only check would guard nothing.
- **P-1 … P-10:** the drafter's proposals, accepted.

### TASK-15114 — the panel (`ux`, Sonnet; returned 2026-12-21)

- **Branch** `worktree-agent-ac0a87a254d9461df`, commits `3be085da` and `85f3f5f9` on `2899024f`; 27 files under
  `frontend/`. Report `.claude/plans/s151/reports/TASK-15114-report.md`.
- **What it builds:**
  - **The gate:** `__TESTPANEL__` = `command === 'serve' && mode === 'testpanel'` (`vite.config.ts`). In that mode only,
    port 3002 with `strictPort` on localhost, and the `/__test/` middleware.
  - **The product code reaches the panel** only in `main.tsx` and `LoginPage.tsx`, behind the gate. The login page's
    hard-coded persona list is gone.
  - **The panel** under `src/testpanel/**`: the strip, the tab lock, the request record, the switch, the blank page, the
    notice slot and every text in `texts.ts`.
  - **The boundary script** `scripts/check-build-boundary.mjs`.
- **The boundary:**
  - Both production builds are clean: all 23 absent terms absent, and "Log ud alligevel" present.
  - **The red fixture found all 23 terms,** each with its match printed.
  - **MN-7** (the gate from the mode alone) turns the test-mode build red.
  - **Fable c2 N-2 (unproven: Vite may write the mode name into the test-mode build): refuted.** The first clean
    `--mode testpanel` production build carries no "testpanel".
- **Measured:** vitest 136 files / 1756 tests (+5 files / +30 tests); `tsc`, lint, `typecheck:e2e`, build and the
  boundary script 0. MN-1 … MN-6 and 18 named mutations each turned their case red.
- **One `shortcut(pending)`:** `storedLogin.ts:4-5`. The blank page writes the app's stored-login keys itself; to be
  upgraded at the Statens SSO login (QUAL-303). Registered at the merge.

**Step 5α** (the `constraint-validator`): every check passed but one. The six new test files state their kind but not
their red conditions; the brief had put those in the report. **Ruled:** the convention (`docs/AGENTS.md:182`) holds,
and the files state them.

**Step 5a cycle 1, on `85f3f5f9`:**
- **Codex** (JWT/auth: test logins and the build boundary): **APPROVED-WITH-WARNINGS**, 0 / 2 / 0.
  - A cancelled switch can leave the grid locked.
  - The boundary scanner misses escaped forms such as `\u00c5`.
- **Fable 5.2: APPROVED-WITH-WARNINGS,** 0 / 2 / 7, one `(unproven)`. It confirms the boundary from its own scan of the
  built output, and that the switch is a real login in the ruled order.
  - **W-1:** the same lock leak, found independently.
  - **W-2:** no test fails if the switch leaves before the product flush has answered.
  - **The notes:** "Skift alligevel" during the flush; the blank page untested; the lock handover (unproven); the path
    in two places; the shortcut row's wording; upper-case escapes; the plain-link switch.
- **The Orchestrator's rulings, R-5a-2** (`.claude/plans/s151/rulings/r5a-15114-c1.md`):
  - **Built in fix-up 1:**
    1. per-attempt release;
    2. escape decoding in the scanner, unit-tested;
    3. a late-flush pin;
    4. "Skift alligevel" waits for the product flush;
    5. the blank page made testable, with three cases;
    6. the path-equality check;
    7. red conditions in the test files.
  - **Recorded:**
    - the lock handover, open until TASK-15116;
    - the QUAL-BF registration, at the merge;
    - the plain-link switch, recorded beside Part 2's AC-8 (the line was missing there until the close).
  - **The fix-up** went back to TASK-15114's agent.

**Fix-up 1** (`447057eb`): items 1-7 built.
- Per-attempt `Attempt` objects in the switcher.
- `decodeEscapes` before case-folding, tested through the real `scanFiles`.
- The hand-resolved flush pin.
- "Skift alligevel" disabled with `aria-busy` until the product flush answers or 15 s pass.
- `blankEntry.ts` with `runBlankPage(locks?, go?)` and three cases.
- The config-literal check, and red conditions in every test file.
- **Mutations:** F1, F2-1/2, F3, F4a/b, BL-1/2/3 and VC-1 are each red; the earlier MN, M, R, L, P and T mutations were
  re-run and are still red.
- **The boundary, re-run:** clean on both builds; the red run finds all 23 terms in each build (46 failures).
- **Measured:** vitest 138 files / 1765 tests; `tsc`, lint, `typecheck:e2e`, build and the boundary script 0.

**Step 5a cycle 2, on `447057eb`:**
- **Codex: APPROVED, clean** (`.claude/reviews/S151-TASK-15114-5a-codex-c2.md`).
- **Fable 5.2: APPROVED,** 0 / 0 / 5 (`.claude/reviews/S151-TASK-15114-5a-reviewer-c2.md`). It walked every
  cancelled-attempt path, and its own default build at the tip carries none of the 23 terms. The notes:
  - **N-1:** three rarer written forms the scanner could not see (doubled backslashes, entities, combining marks), none
    possible in today's build.
  - **N-2:** `proceed()`'s own guard is unpinned.
  - **N-3:** the blank page's script path is unpinned.
  - **N-4:** the worktree's `dist` is the red fixture's build.
  - **N-5:** a comment wording.
- **Absorbed by the Orchestrator on the branch** (`d8fedf03`, a Small Tasks change, test-proved):
  - the scanner decodes a run of backslashes and normalises to NFC. Its new case is red with the old pattern ("expected
    [] to deeply equal [ 'allerede åben…' ]") and green after;
  - `proceed()` is pinned directly;
  - the script path is pinned;
  - the comment is corrected.
  - The panel tests: 7 files / 40 tests green.
  - **Entities are not decoded:** no panel text reaches an `.html` or `.svg` file. **N-4:** the merge gate's build
    replaces the stale `dist`.
- **The shortcut is registered** as **QUAL-BF-021** (`docs/operations/quality-finding-register.md`, below the Medium
  floor; Fable N-5's wording) and re-tagged in the code (`c8bd7085`).
- **O-5:** AC-5's CI step "Test-panel build boundary (AC-5)" is added to `frontend-build` after "Build frontend"
  (`.github/workflows/ci.yml`). It is committed with the merge, since the script reaches master only then.
- **The merge waits for CI-W1** (no W2 merge before it is green).

### CI-W1 — **GREEN on all seven jobs** (run `50800795794` on `dc2d94b3`, draft PR #108)

Read by hand:
- **The C# suites:** Unit 2501, **DemoSeed 208** (203 + AC-4's five), **Regression 3536 / 3536**, PIN-1
  (`DemoPayLinesPinTests`) 2 / 2.
- **vitest:** 131 files / 1722.
- **e2e: 8 passed, with `logout-waits.spec.ts` green.** "A work period and a project-hours value typed just before
  'Log ud' are saved, not lost". The same test was red on all three attempts in CI-R1. **QUAL-302's fix is shown end to
  end in a real browser against the stack.**
- **Smoke, docs, gitleaks, lizard:** green.

### TASK-15114 — **MERGED** `6954a5b3`

- **Merge row:**
  - TASK-15114 · branch `worktree-agent-ac0a87a254d9461df`;
  - build ✓ · **5α:** one gap (red conditions), fixed in fix-up 1;
  - **5a-R:** Fable c1 APPROVED-WITH-WARNINGS → c2 APPROVED (its notes absorbed, `d8fedf03`);
  - **5a-C:** Codex c1 APPROVED-WITH-WARNINGS → c2 APPROVED (JWT/auth);
  - **`(unproven)` count: 1** (below);
  - mutations MN-1 … MN-7, F1 … F4, BL-1 … BL-3, VC-1 and the scanner's doubled-backslash case · merged `6954a5b3`,
    which carries AC-5's CI step and QUAL-BF-021.
- **The `(unproven)` NOTE:**
  - **c1 N-3** (the tab lock's handover between the app page and the blank page may show the second-tab notice in the
    only tab): **open.** The evidence is TASK-15116's own-answers switch test, run with zero retries.
- **GATE on master `6954a5b3`:** `tsc`, lint, `typecheck:e2e` and build 0; **the boundary script: both builds clean**;
  **vitest 138 files / 1766 tests**, all green. GOLDEN-CHECK printed nothing.
- **The worktree is pruned,** its junction unlinked first.
- **TASK-15115** (renewal, the hold and the replaced-login guard) was dispatched with the seams section of 15114's report
  pasted in.

### TASK-15115 — renewal, the hold and the replaced-login guard (`ux`, Sonnet; returned 2026-12-21)

- **Branch** `worktree-agent-a37e9a8c1ab5065c9`, tip `b36c2882`, which merges master `7bc274d0`. All under
  `frontend/src/testpanel/`. Report `.claude/plans/s151/reports/TASK-15115-report.md`, written to the scratchpad
  fallback (the harness refused the main-checkout write) and copied in.
- **`loginKeeper.ts`, new:**
  - hourly renewal as the same person (the stored login's `sub`), through `ownFetch`;
  - **the hold:** a request that would leave with an ended login, or one ending within 120 s, is held, with `lock()`
    only, never `flushAndLock()`, releasing only its own holder;
  - the 30-second check, and the check on `visibilitychange` and `focus` (DV-1);
  - **the verdict for a 401 to a replaced login:** it reaches neither session-ending path, and the request is resent
    once with the same person's new login (guarantee (e)).
- **The other changes:** `requestRecord.ts` takes the keeper (hold, header rewrite, at most one resend inside the same
  call); `storedLogin.ts` gains `storedLoginToken()`; `start.tsx` wires the keeper. No new text.
- **Measured:** vitest 139 files / 1788 tests (+22); `tsc`, lint, `typecheck:e2e`, build and the boundary script 0;
  GOLDEN-CHECK nothing; `texts.ts` unchanged.
- **Mutations:** MR-1, MR-4, MR-5, MR-6 and MR-7 (a temporary patch to `pageSaves.ts`, never committed), plus 14
  named mutations, each red on its case. Case 8 (after "Log ud", neither the 30-second check nor a wake sends anything)
  has no mutation of its own: it pins behaviour only.
- **Its shortcut:** `loginKeeper.ts:33` `shortcut(QUAL-303)`. The login's end is judged by the browser's clock with a
  120-second margin (r11's stated limit). It is tagged to the existing QUAL-303 row; O-6 adds the dated note there at
  the merge.
- **TASK-15115-T** was dispatched into 15115's worktree, on its branch, with only the "Seams" section of 15115's report
  pasted in (P-9).

### TASK-15115-T — the guard's test pass (`ux`, Sonnet; returned 2026-12-21)

- **`replacedLoginGuard.test.tsx`** (`8c428584`), six kind-N cases through the real `apiClient`, `AuthProvider` and
  `RequireAuth` with its calendar hook:
  - case 1: a write, renewal A → B, the 401 → B kept, resent with B, only the final answer;
  - case 2: the same for the first calendar read;
  - case 3: the controls, where a current-login 401 behaves as today;
  - case 4: after "Log ud", or with C stored → nothing sent again.
- **Mutations:**
  - MR-2 (the guard off) turns cases 1, 2 and 4 red. Case 4 was unpredicted; Fable explains it is correct.
  - MR-3 turns case 4(ii) red.
  - Two named controls turn case 3 and case 4(i) red.
- **Measured:** vitest 140 files / 1794 tests; every gate 0.

**The stack's Step 5α: PASS.** One wording gap: `loginKeeper.test.tsx` states its kind but not the words "Red
conditions".

**Step 5a cycle 1, on `8c428584`:**
- **Codex** (JWT/auth: renewal and 401 handling): **BLOCKED**, 2 BLOCKER, 3 WARNING (`.claude/reviews/S151-TASK-15115-5a-codex.md`).
  - **B1:** a resend's own 401 bypasses the verdict, so a second replacement during the resend could end the newer
    session.
  - **B2:** a resend bypasses the expiry hold.
  - **The warnings:**
    - a hold joining an in-flight hourly renewal leaves typing unlocked;
    - "Log ud" during a hanging renewal leaves the keeper's holder;
    - a stopped keeper can still store a renewal's answer.
- **Fable 5.2: APPROVED-WITH-WARNINGS,** 0 / 2 / 8, two `(unproven)` (`.claude/reviews/S151-TASK-15115-5a-reviewer.md`).
  It traced every 401 path and found guarantee (e) holds within the stated limit, with no deadlock.
  - **W-1:** a failed renewal's state outlives "Log ud" plus a new login within 30 s.
  - **W-2:** DV-1's "after Log ud" case cannot fail.
  - **The notes:**
    - two that overlap Codex;
    - a hanging renewal has no deadline;
    - the returned token's subject is unchecked (unproven);
    - a 401 to the still-stored login during renewal (unproven, conformant);
    - `apiFetchWithEtag` is not exercised;
    - red conditions;
    - the report's stale "written to the scratchpad" line. It was written there; the Orchestrator copied it into the main
      checkout.
- **The Orchestrator's rulings, R-5a-3** (`.claude/plans/s151/rulings/r5a-15115-c1.md`):
  - **Built in fix-up 1:**
    1. a resend's own 401 passes the verdict;
    2. a resend passes the hold;
    3. a hold always locks;
    4. the keeper's state follows the stored login's token;
    5. `stop()` before storing;
    6. a 15 s deadline on the renewal;
    7. the returned token's subject checked;
    8. DV-1's after-"Log ud" case made able to fail;
    9. red conditions.
  - **Recorded:**
    - Fable N-5: open, the evidence is TASK-15116's sleep test;
    - N-6: covered by TASK-15116's real pages;
    - N-8.
- **The fix-up** went back to TASK-15115's agent.

**Fix-up 1 (returned 2026-12-21; `d48366ba`, the master merge `dc773794`, `a680c236`):**
- **All nine ruled items are built:**
  - A resend's own 401 passes the verdict against the login stored at that moment; a stale one ends as a failure with
    no third request. It is tested through `apiClient` and the first calendar read, in the new `resendGuard.test.tsx`.
  - A resend passes the hold.
  - A held request locks even when an hourly renewal is in flight.
  - The keeper remembers the token its state belongs to, and settles as gone when the stored login is gone or changed.
  - `stop()` is checked before storing.
  - The renewal has a 15 s deadline.
  - The returned token's subject is checked.
  - DV-1's after-"Log ud" case is rebuilt so that MR-4 turns it red.
  - Red conditions are stated, with a case-to-mutation table.
- **Mutations:**
  - Each new case was shown red by a named mutation.
  - The first report's MR-4 run had been contaminated by module state leaking between tests; it was re-run clean.
  - The 19 earlier mutations were re-run and are still red.
- **Declared:**
  - The deadline uses `AbortController` + `setTimeout`, so fake timers can drive it.
  - The hold release's non-null-person check cannot be reached by a case: a decodable login always has a subject.
  - A `fetch` that ignores the abort signal is not cut. This is unchecked in a browser and falls to TASK-15116.
  - The agent did not find Fable's cycle-1 file in its worktree; it worked from the rulings, which summarise it.
- **Measured:** vitest 141 files / 1802 tests; `tsc`, lint, `typecheck:e2e`, build and the boundary script 0.
- **Scope, checked by the Orchestrator:** only `frontend/src/testpanel/**`. `texts.ts` and `replacedLoginGuard.test.tsx`
  are unchanged, and the only shortcut is still `loginKeeper.ts:33`.
- **Step 5a cycle 2** is running on `a680c236`, on both lenses.

**Step 5a cycle 2, on `a680c236`:**
- **Codex: BLOCKED,** 1 BLOCKER, 1 WARNING (`.claude/reviews/S151-TASK-15115-5a-c2-codex.md`). All five of its cycle-1
  findings are fixed in code.
  - **B1, proven:** Codex reproduced it in a read-only, in-memory probe with the real keeper and wrapper. A renewal's
    answer compares only the person, not the exact stored token. The order: "Log ud", then a new login as the same
    person, then the old renewal answering before any check. The old renewal then overwrites the new login and
    releases a request held from before the logout.
  - **W:** the "Log ud while the renewal hangs" case passes because of the 15 s deadline, not because of
    reconciliation.
- **Fable 5.2: APPROVED-WITH-WARNINGS,** 0 / 1 / 4, two unproven (`.claude/reviews/S151-TASK-15115-5a-c2-reviewer.md`).
  - It confirms every cycle-1 finding of both lenses is fixed. There is no deadlock and no third send, and guarantee
    (e) is whole through both paths.
  - **W-1:** the same weak test as Codex's W.
  - **N-1:** the same defect as Codex's B1, which Fable had marked unproven.
  - **The other notes:**
    - the rebuilt DV-1 case is red only under a narrow mutation;
    - a stale test comment;
    - the ruled "join a pending renewal" order is covered only in two halves.
- **The Orchestrator's rulings, R-5a-4** (`.claude/plans/s151/rulings/r5a-15115-c2.md`). Fix-up 2:
  1. the renewal's answer follows the exact token and epoch, with cases for a held first send and a held resend;
  2. the hanging-renewal case is driven by a wake before the deadline;
  3. the DV-1 case lets the keeper read the login first;
  4. the comment is made true;
  5. the joining resend gets its own case.
  - Fix-up 2 went back to TASK-15115's agent.

**Fix-up 2 (returned 2026-12-21; the master merge `4dc1d506`, the change `807efb0a`):**
1. **A renewal follows the exact token.** `login()` captures the token it set out to renew. Its answer is obsolete
   if:
   - the keeper has stopped;
   - its epoch moved;
   - any other token is stored, even the same person's.

   The check runs before storing and also on the failure paths: a non-2xx answer, a deadline or a network error after a
   swap counts as "gone". Two cases (a held first send and a held resend) are red under M-9, the person-only
   comparison restored. An added epoch case is red under M-10e and M-4c.
2. **The hanging-renewal logout case** is now driven by a `focus` wake inside the deadline; it is red under M-4a.
3. **The DV-1 case** lets the keeper read the login first; it is red under MR-4.
4. **The 30-second case** asserts the renewal still running at 14 999 ms and failed at the deadline; it is red under
   M-12 and M-6d.
5. **The joining resend** has its own case; it is red under M-J.

Every earlier mutation was re-run and is still red. vitest 141 files / 1806 tests. `tsc`, lint, `typecheck:e2e`, build
and the boundary script all exit 0. The Orchestrator checked the scope: the panel's files only, and `texts.ts` and
`replacedLoginGuard.test.tsx` are unchanged. **Step 5a cycle 3** is running on `807efb0a`, on both lenses.

**Step 5a cycle 3, on `807efb0a`: both lenses APPROVED.**
- **Codex: APPROVED, clean** (`.claude/reviews/S151-TASK-15115-5a-c3-codex.md`). B1 and W2 are fixed, and it found no
  new deadlock, holder leak, cross-person send, swallowed current-login 401 or third send.
- **Fable 5.2: APPROVED,** 0 / 0 / 2 (`.claude/reviews/S151-TASK-15115-5a-c3-reviewer.md`). Every cycle-2 finding of
  both lenses is fixed. It traced each named mutation by hand.
  - **N-1:** the test seam `renewNow()` was described "as the hourly timer does it", but it starts a renewal
    unconditionally.
  - **N-2:** the test header's wording of M-10e was narrower than the mutation that was run.
  - Both notes were absorbed by the Orchestrator as comment-only fixes (`09c61284`, no behaviour change).

**The merge (`163b534e`, `--no-ff`) and the gate on master:** vitest 141 files / 1806 tests; `tsc`, lint,
`typecheck:e2e` and build all 0; the boundary script reports both builds clean. The stack took 3 Step-5a cycles and 2
fix-ups.

**Merge checklist item 7 — `(unproven)` marks, per task:**
- **TASK-15115: 4, none open.**
  - Fable c1 N-4 (the returned token's subject) was settled by design in fix-up 1 item 7.
  - Fable c1 N-5 (a 401 to the still-stored login during a renewal) is **closed as conformant:** r11 (e) prescribes
    exactly that path, and the shortcut states it as a limit (`rulings/w3-dispatch.md`, addendum).
  - Fable c2 N-1 was proven by Codex's in-memory probe and fixed in fix-up 2.
  - Fable c2 N-2 (DV-1's narrow mutation) was fixed in fix-up 2.
  - Codex: none.
- **TASK-15115-T: 0.**

**The rest of the record:**
- **Shortcut:** `frontend/src/testpanel/loginKeeper.ts:33` `shortcut(QUAL-303)`, the only one. **O-6 is done:**
  QUAL-303's dated S151 note names the panel's test-mode renewal, the unchanged product, and the shortcut.
- **Handed to TASK-15116** (the W3 addendum):
  - one own-answers case for a renewal that never answers, the real-browser evidence for the 15 s deadline;
  - one late-401 case through `apiFetchWithEtag` (Fable c1 N-6).
- **Recorded:** the agent twice looked for Fable's review files in its worktree's `.claude/reviews/`. They live only in
  the main checkout, and it worked from the rulings. Later prompts name the main-checkout path.


## Wave 3 — the panel's browser tests and the one command

- **The brief:** `.claude/plans/s151/TASK-15116.md`, drafted by the `planner` (`44e5e9cd`). Its report is
  `.claude/plans/s151/W3-brief-report.md`.
- **Three corrections to the plan, accepted** (`rulings/w3-dispatch.md`):
  - the sender of a save is read from the request log `audit_log`, since the event audit has no rows for these saves;
  - the "demo loaded?" check reads Dorte's work time;
  - start-state repairs go through the API with real logins.
- **The drafter's questions, ruled:**
  - **Q-1:** the own-answers group runs three times here with zero retries. That is the evidence for TASK-15114 c1
    N-3.
  - **Q-2:** every own-answers test gets its own named break, shown red.
  - **Q-3:** a covered control is reported, not worked around. A fix would be fallout task TASK-15118 (told).
- **The addendum at dispatch, after the 15115 stack merged:**
  - the base is `b243babe`;
  - one own-answers case for a renewal that never answers;
  - one late-401 case through `apiFetchWithEtag`;
  - Fable N-5 is closed as conformant.
- **TASK-15116** (`ux`, a fresh spawn in an isolated worktree) was dispatched 2026-12-21.

### TASK-15116 — the panel's browser tests and the one command (`ux`, Sonnet; returned 2026-12-21)

- **Branch and report:**
  - Branch `worktree-agent-a22b35bd8715c0dce`, tip `4c87b033` (`9922ce76`, the master merge `37963b04`, `4c87b033`).
  - Report `.claude/plans/s151/reports/TASK-15116-report.md`, written to the scratchpad fallback and copied in.
- **What it adds** (14 files, nothing under `frontend/src/`):
  - `playwright.testpanel.config.ts`;
  - `e2e-testpanel/own-answers/` (a fake server, helpers, 4 specs);
  - `e2e-testpanel/demo-stack/` (support, 3 specs);
  - `scripts/run-panel-tests.mjs`;
  - `package.json`'s `test:panel` line;
  - `tsconfig.e2e.json`.

  `--list` shows 23 tests: 5 demo-stack and 18 own-answers, the latter being the brief's 16 plus the addendum's two.
- **Measured here:**
  - The own-answers group ran **three times with zero retries: 18/18 each.**
  - Every own-answers test is red under at least one named break (TM-1 … TM-8).
  - **MB-1 red:** with the guard off and the switch logging in inside the app, both late-401 tests failed on the new
    login, with Klaus's stored login removed. The plan's "either half alone stays green" claim is shown for the
    ordinary read only, because the constructed in-app variant cannot restart the held first calendar read.
  - The command without Docker stops before any test, names Docker with its start command, and exits 1.
  - `tsc`, lint, `typecheck:e2e`, build and the boundary script all exit 0; vitest 141 / 1806.
- **Open items:**
  - **TASK-15114 c1 Fable N-3 (unproven), refuted:** 45 tab-lock handovers over the three runs, and the second-tab
    notice showed 0 times in the only tab. The limits are stated: one machine, and 3 full switch handovers per run.
  - **Refinement c2 N-5** (can the other machine run it) stays open until the owner's first run.
- **Not run:** the demo-stack group (AC-1, AC-1b, AC-2 ×3) is owner-pending, since Docker does not run here. Its
  selectors come from the brief and the sources; none has executed against the real pages.
- **Brief contradictions, all handled in the tests:**
  - a locked grid renders read-only text, not disabled inputs;
  - `Page.crash` kills the whole browser, so the test uses `chrome://crash`;
  - a month read waits behind the held save.
- **Found, not fixed (ruled in advance, Q-3):** **the strip covers "Godkend måned".** At 1280×720 the cast row wraps to
  three rows, so the strip is 147 px tall (y 573-720), and the button sits at y 598-640. The page has no scroll room
  left, and `click({ trial: true })` reports that the strip intercepts pointer events (screenshot
  `.claude/plans/s151/reports/TASK-15116-covered-control.png`). AC-1 and AC-1b press it, so they would fail on the
  owner's machine. It was not worked around.

### TASK-15118 — the strip must not cover the app page (fallout, told; `ux`)

- **Ruled in advance at W3 dispatch (Q-3) and told under the owner's fix-now rule.** r11 says only that "a coloured
  strip shows who you are", drawn outside the loading gate; it fixes neither its position nor its height. So this is a
  fix inside the requirement.
- **Brief** `.claude/plans/s151/TASK-15118.md`, written by the Orchestrator:
  - The rule: the strip never covers a control of the app page, at 1280×720 and 1024×768.
  - The fix stays in the panel's files only, with no new text. If a product file would be needed, the agent stops.
  - A kind-F browser test `ac1-strip.spec.ts` on TASK-15116's fake server, run red on `4c87b033` first.
  - A regression pin: the strip is still visible on the loading screen.
- **Dispatched 2026-12-21** in an isolated worktree on top of TASK-15116's tip. TASK-15116's Step 5α and Step 5a run in
  parallel on both lenses. The reviewers are asked to check every demo-stack selector against the real code, since
  the owner's run is the first time those tests execute.

**TASK-15116's Step 5α: PASS.**
- The database script refuses anything but a SELECT and reaches the database through the demo stack's container,
  never this machine's own PostgreSQL service.
- No product file changed.
- The fixed waits and the `.first()` calls are noted for the reviewers.

**Step 5a cycle 1, on `4c87b033`: BLOCKED on both lenses.**
- **Codex: BLOCKED,** 1 BLOCKER, 3 WARNING, 1 NOTE (`.claude/reviews/S151-TASK-15116-5a-codex.md`).
  - **B1:** AC-2's clearing save omits the required `year` and `month`, so all three demo AC-2 tests would fail in
    setup.
  - **The warnings:**
    - a panel server already on port 3002 from another checkout would be tested while the command prints this
      checkout's commit;
    - the audit check counts rows rather than matching each save;
    - a slow start can carry the 130-second-login tests into the renewal margin early.
  - **The note:** the repairs restore journey prerequisites, not the seed's exact outcomes.
- **Fable 5.2: BLOCKED,** 2 BLOCKER, 1 WARNING, 6 NOTE, 4 unproven (`.claude/reviews/S151-TASK-15116-5a-reviewer.md`).
  - **B1:** the same as Codex B1.
  - **B2:** the demo-stack landing check gives up at 5 s, while the switch correctly waits about 7.5 s for the two held
    saves and the quiet time.
  - **W1:** the not-up message prints a command that is not the recipe's Step 1 (the overlay added, `--build`
    dropped).
  - **The notes:**
    - the default 30 s test limit;
    - the tight 130-second login;
    - port 3002;
    - "refuted" is too strong for the tab-lock evidence;
    - the killed-tab break is red at setup only;
    - two wording points.
  - **Its selector check:** every other selector, text, route, role and table in AC-1, AC-1b and AC-2 matches the
    code.
- **The Orchestrator's rulings, R-5a-5** (`.claude/plans/s151/rulings/r5a-15116-c1.md`). **Fix-up 1:**
  1. the clearing save carries year and month, typed;
  2. a 30 s landing wait;
  3. `reuseExistingServer: false`, and the command refuses when port 3002 is busy, so the recorded commit is the code
     tested;
  4. each AC-2 save is matched to its own `audit_log` row by `correlation_id`;
  5. the page clock is frozen before navigation;
  6. the not-up message prints the recipe's Step 1 exactly;
  7. a 90 s demo-stack limit;
  8. start-state assertions, with the repairs described truthfully;
  9. the wording points.
- **Recorded:**
  - **The tab-lock handover (TASK-15114 c1 N-3)** is **closed on evidence: not reproduced in 45 handovers** (9
    app-to-blank, 36 blank-to-app and new-tab). The command prints the count on every run. This corrects the word
    "refuted" above.
  - **TM-1b** is red at setup only.
- **Fix-up 1** went back to TASK-15116's agent.

**TASK-15118 returned (2026-12-21;** branch `worktree-agent-afc15e58a6db75688`, `e263c29a` on top of `4c87b033`; report
`.claude/plans/s151/reports/TASK-15118-report.md`**).**
- **The fix:**
  - **`Panel.tsx`** gains a `useReserveSpace` hook. While the strip is mounted it sets `--testpanel-strip-height` (the
    measured height, kept current by a `ResizeObserver`) and `data-testpanel-reserved` on `<html>`, and removes both on
    unmount.
  - **`panel.module.css`** gains one rule that shortens the app's shell, `#root`'s direct child, to the window height
    minus the strip.
  - **Why the shell and not the body:** padding on the body was tried first and stayed red. `AppLayout.module.css:4`
    makes the shell exactly one window tall, and it scrolls inside its own `.main`, so the page itself never scrolls.
- **The tests:** `ac1-strip.spec.ts`.
  - (a) and (b), kind F, are red on `4c87b033` with "intercepts pointer events" at 1280×720 and 1024×768, and green
    after the fix.
  - (c), kind R (the strip on the loading screen), is red under MR-1, where `start.tsx` does not render the panel.
- **Gate:** all 0. vitest 141 / 1806, unedited; the own-answers group 21/21 with zero retries.
- **Declared:**
  - A `ResizeObserver` guard for jsdom. Without it, 20 of TASK-15114's unedited cases fail.
  - **A shortcut, untagged in the code:** the rule assumes the shell is `#root`'s direct child, and uses `!important`
    over its `height: 100vh`.
  - The leader's page was not checked.
- **The Orchestrator's observation at return:** product dialogs are fixed and centred on the window (`Dialog.module.css`:
  `max-height: 85vh`, `z-index: 101`), and the strip is above them at 10000. A tall dialog's lower part may still sit
  under the strip.
- **TASK-15118's Step 5α and Step 5a cycle 1** are running on both lenses. Both lenses are asked about the dialogs,
  toasts and the leader's detail view, and about the shortcut's tag.

**TASK-15118's Step 5α: VIOLATIONS 1.**
- **The violation:** the declared shortcut is untagged (PAT-032). The Orchestrator registered it as **QUAL-BF-022**
  (`docs/operations/quality-finding-register.md`, Low, in no production build).
- **Otherwise PASS:** three files changed, the boundary holds, and no frozen file or existing test changed.

**Step 5a cycle 1, on `e263c29a`: BLOCKED on both lenses.**
- **Codex: BLOCKED,** 1 BLOCKER, 1 NOTE (unproven) (`.claude/reviews/S151-TASK-15118-5a-codex.md`).
  - **B1:** the day drawer is portalled to `body` and pinned to the window, so its footer is not inside the shortened
    shell. "Færdig" sits at y 664–706 under the strip at 1280×720. The demo-stack AC-1b and AC-2 press it.
- **Fable 5.2: BLOCKED,** 1 BLOCKER, 3 WARNING, 3 NOTE (`.claude/reviews/S151-TASK-15118-5a-reviewer.md`).
  - **BLOCKER-1:** the same drawer case, plus every toast, which is drawn entirely under the strip.
  - **W-1:** `#root > *` also stretches the toast library's hidden wrapper, `#root`'s second child, adding 426 px of
    blank page scroll.
  - **W-2:** nothing pins the hook's resize tracking or cleanup.
  - **W-3:** the shortcut is untagged.
  - **Notes:**
    - tall dialogs and the login page's last cast entry (unproven);
    - the loading screen, error screen, leader's detail, second tab and product build are confirmed fine;
    - the report's account of the screens outside the layout is half right.
- **The Orchestrator's rulings, R-5a-6** (`.claude/plans/s151/rulings/r5a-15118-c1.md`).
  - **The design:** keep the shortened shell for the page, and put the strip's stacking order **below every layer the
    product pins to the window**, so drawers, dialogs, toasts and popovers always show above it.
    - **Alternatives set aside:** per-layer rules (brittle), and a containing block around `body` (non-standard DOM;
      interferes with the scroll lock).
    - **Given up:** the strip cannot be pressed while a product overlay is open.
  - **Fix-up 1:**
    - the stacking order;
    - the shell rule targets the shell only;
    - a page that scrolls can scroll its last part above the strip;
    - kind-F pins for the drawer's "Færdig", the "Ikke alt er gemt" notice and a toast, at both sizes;
    - the hook pinned in the browser and in vitest, with mutations A and B shown red;
    - `shortcut(QUAL-BF-022)`;
    - the comments corrected.
- **Fix-up 1** went back to TASK-15118's agent.

**TASK-15118 fix-up 1 (returned 2026-12-21; `f6f9a4f6`):**
- **The strip's stacking order is 10000 → 50,** from a survey of the product's window-pinned layers:
  - the lowest are the fixed scrims at 60 in OrgStructureDialogs, RetLeaderPicker and UnitDrawer;
  - then Dialog and Drawer 100/101, DropdownMenu and Select 110, Tooltip 150, Toast 200, the config editors 1000 and
    SearchOverlay 9000;
  - the StrukturPanel toolbar at 5 is sticky inside the shell.
- **The shell rule** targets `#root > :first-child`. The "page exactly the window tall" pin was red on `e263c29a`
  (scrollHeight 1146 against 720) and is green now.
- **The document** gets a bottom padding of the strip's height while mounted, for the login, loading and error screens
  (`min-height: 100vh`).
- **The pins:**
  - **(d) the drawer's "Færdig":** red on `e263c29a` at both sizes, green now.
  - **(e) "Log ud alligevel":** green on the base too, because Radix's modal sets `pointer-events: none` on `body`,
    which the strip inherits. It is kept as a reachability pin.
  - **The login page's last cast entry:** green on the base too, kept as a regression pin.
  - **(f) a toast:** not built, since no toast fires on Dorte's pages with the fake server.
- **The hook is pinned:**
  - a browser case (wide, then narrowed: MA-1 red at both sizes);
  - `reserveSpace.test.tsx` with a stubbed `ResizeObserver` (mutations A and B red).
- **`shortcut(QUAL-BF-022)`** is tagged in `panel.module.css`.
- **Gate:**
  - `tsc`, lint, build and the boundary script are 0;
  - `typecheck:e2e` is 0 after an unused import was removed;
  - vitest 142 / 1807 (+1 file, +1 test);
  - the own-answers group passed, run before the import removal; `ac1-strip` alone was re-run afterwards.
- **Step 5a cycle 2** is running on `f6f9a4f6`, on both lenses.

**TASK-15118 Step 5a cycle 2, on `f6f9a4f6`:**
- **Codex: APPROVED-WITH-WARNINGS,** 0 / 1 / 2 (`.claude/reviews/S151-TASK-15118-5a-c2-codex.md`).
  - **Its search:** every cycle-1 finding is fixed. No product layer that is fixed or portalled sits at z-index ≤ 50 or
    has none.
  - **W:** two test comments claim red runs that the report disproves.
  - **Notes:** "Prøv igen" sits behind a product modal; the loading and error screens gain scroll.
- **Fable 5.2: BLOCKED,** 1 / 1 / 4 (`.claude/reviews/S151-TASK-15118-5a-c2-reviewer.md`).
  - **Confirmed:** the survey is complete, and the drawer, blank-scroll and hook pins are sound.
  - **BLOCKER-1, new with this task:** `height … !important` on `#root > :first-child` also fixes the login page
    wrapper's height. The roughly 1050 px of centred content then overflows above the document's top, so the title and
    the "Log ind" heading are cut off and the notes stay under the strip. The ruled item 3's pin passes either way.
  - **W-1:** the same false comments as Codex's W.
  - **Notes:**
    - the QUAL-BF-022 row describes the old rule;
    - the notices under the new order stay within the trade-off;
    - small leftovers.
- **The Orchestrator's rulings, R-5a-7** (`.claude/plans/s151/rulings/r5a-15118-c2.md`). **Fix-up 2:**
  - `max-height` instead of `height !important`, so the shell is clamped and the document-scrolled screens grow with
    their content;
  - two kind-F login pins at both sizes (the title's top at or below 0; the last note above the strip at the end),
    red on `f6f9a4f6`;
  - the "Log ud alligevel" case relabelled kind R;
  - the comments made true;
  - the `offsetHeight` getter restored;
  - one full own-answers run;
  - **merge local master first.**
- **Accepted, not built:**
  - "Prøv igen" can be pressed once a product overlay is closed. That is the ruled trade-off, and r11 point 5.1 (c)
    holds.
  - The cosmetic scroll on the loading and error screens.
- **Fix-up 2** went back to TASK-15118's agent.

**TASK-15118 fix-up 2 (returned 2026-12-21; the master merge `7b6f976f` with no conflict, the change `0a31d506`):**
- **A declared deviation from item 1, measured.** The ruled plain `#root > :first-child { max-height }` does not let
  the login page grow: `min-height: 100vh` beats `max-height`, so the wrapper stays one window tall. The heading sat at
  y −452 at the end of the scroll.
- **The rule is now** `#root > :first-child:has(> header) { max-height: … }`, without `!important`. It matches the app
  shell only: `AppLayout.tsx:12` renders the app's `<header>` as its direct child. The login, loading and error
  screens and the toast wrapper keep `height: auto`. `:has()` is already used in `AppLayout.module.css`.
- **Two kind-F login pins at both sizes,** each waiting for the lazily loaded cast list. They replace the old pin, which
  passed either way.
  - (a) The h1's top at or below 0 at scroll 0: red on `f6f9a4f6` at −218 and −194.
  - (b) The last tester note above the strip at the end of the scroll: red at −92 and −124.
  - Both are green now.
- **"Log ud alligevel"** is relabelled kind R. The comments and the report are made true, and the `offsetHeight`
  descriptor is restored.
- **Gate:** all 0; vitest 142 / 1807; the own-answers group through the command `RESULT: PASS at 7b6f976f`, with AC-2
  3/3, AC-3 15/15 and 26 handovers.
- **The agent did not find Fable's cycle-2 file, again.** The Orchestrator saved each review file just after sending
  the fix-up message, and the agent read the reviews folder first. From now on, review files are saved before the
  fix-up is sent.
- **Step 5a cycle 3** is running on `0a31d506`, on both lenses.

**TASK-15118 Step 5a cycle 3, on `0a31d506`: both lenses APPROVED.**
- **Codex: APPROVED, clean** (`.claude/reviews/S151-TASK-15118-5a-c3-codex.md`).
  - **Its first attempt hit Codex's usage limit partway through.** The message said "try again at 7:24 PM"; the log is
    kept as `.claude/reviews/S151-TASK-15118-5a-c3-codex-attempt1-usage-limit.log`. It was rerun after the reset on the
    same tip and prompt.
  - It confirmed that every protected route nests under the single `AppLayout`, whose first element is the `<header>`.
    So the selector matches the shell only.
- **Fable 5.2: APPROVED,** 0 / 0 / 4 (`.claude/reviews/S151-TASK-15118-5a-c3-reviewer.md`). It confirmed the agent's
  deviation: its own cycle-2 `max-height` fix was wrong, because `min-height` wins over `max-height`.
  - **NOTE-1:** the full run was recorded at the merge commit. Settled by the post-merge gate below.
  - **NOTE-2:** the QUAL-BF-022 row was stale. It is rewritten for the merged rule: the cap, the padding and the
    stacking, with both product facts it relies on.
  - **NOTE-3:** pin (b) ran without the fake server. Absorbed.
  - **NOTE-4:** an overlong comment line. Absorbed.
- **The Orchestrator's absorbed changes** (`c758a9d3`): pin (b) asserts no unexpected request, and the comment is
  re-wrapped.

**The merge (`bfac2be7`, `--no-ff`) and the gate on master:**
- vitest 142 / 1807; `tsc`, lint, `typecheck:e2e`, build and the boundary script all 0;
- `npm run test:panel -- --own-answers-only`: 33 passed, 26 handovers, `RESULT: PASS (own answers only) at
  bfac2be70ad3`.
- **"Working folder not clean"** here is this checkout's long-standing untracked folders (`.claude/plans/s145/…`,
  `.claude/plans/s146/ADR-043-draft.md`, "Tidligere udbud/"), not code.
- TASK-15118 took 3 Step-5a cycles and 2 fix-ups.

**Found at the gate and fixed by the Orchestrator (told; the small-task exception, one file, 5 lines):**
- **The defect:** the command's summary had no row for own-answers AC-1, which TASK-15118's 15 strip tests carry. They
  ran and decided the result through Playwright's exit code, but the recorded counts omitted them.
- **The fix in `frontend/scripts/run-panel-tests.mjs`:** own answers now counts AC-1, AC-2 and AC-3, and any test under
  no criterion row is printed as "other".
- **The re-run:** own answers AC-1 15/15, AC-2 3/3, AC-3 15/15, `RESULT: PASS`; lint 0.

**Merge checklist item 7 — `(unproven)` marks for TASK-15118: 2, none open.**
- Codex c1 (other window-pinned surfaces): fixed by the stacking order, and Codex c2 found none at 50 or below.
- Fable c3 NOTE-1 (the commit of the full run): settled by the gate above.
- Fable c1 NOTE-1 is the same item as Codex c1.

**The early owner run (Q-2), 2026-12-21.**
- **The offer:** the Orchestrator offered the early run, because the five demo-stack tests have never executed and
  reading alone found three defects in them.
- **The owner's answer:** "Lets just go. I will fix mistakes on the other machine. Lets have a few stops as possible
  before I can go to the other machine".
- **The branch:** master `3a38da81` was pushed to `s151-early-run`. There is no PR, and CI runs only on master
  pushes and PRs to master, so this costs no CI. The instructions are the launch recipe's Step 5.
- **What comes back:** fixes the owner makes there come back on that branch and are merged here before K. C-2b's
  recorded run on K follows. If K differs from the early run's commit only in documents and merged fixes already run
  there, a named line in this log says so (r11 "Recording").

**TASK-15116 fix-up 1 (returned 2026-12-21; `abd778bd`, the master merge `ec63f069`):** all nine ruled items are built.
- **The clearing save** is typed as `SaveSkemaRequest`, with year and month.
- **The demo-stack landing wait** is 30 s.
- **`reuseExistingServer: false`.** The command refuses before any test when port 3002 is listening. The printed
  refusal, exit 1, is quoted in the report.
- **Each AC-2 save is matched to exactly one `audit_log` row** by the `X-Correlation-Id` the server returns
  (`CorrelationIdMiddleware.cs:64`, stored by `AuditLoggingMiddleware.cs:50`), with Dorte as actor and a 2xx status.
- **The 130-second tests freeze the page clock before navigation.** `ac3-renewal` ran 7/7 three times with zero
  retries, and TM-8 and TM-4 are still red. The frozen start exposed a counting race in the `apiFetchWithEtag` test,
  which is now fixed.
- **The not-up message** prints the recipe's Step 1 exactly. It is quoted from the code only, since it cannot be
  produced on this machine.
- **The demo-stack limit** is 90 s.
- **Start-state assertions** are in place, with the repairs described as journey prerequisites, not seed outcomes.
- **The browser install command** was verified here (`npm --prefix frontend exec -- playwright install --dry-run
  chromium`, exit 0).
- **Measured:** the gate is 0 and vitest 141/1806. The own-answers group through the command passed 18/18 with zero
  retries, working folder clean, `RESULT: PASS (own answers only)`.
- **Step 5a cycle 2** is running on `ec63f069`, on both lenses.

**Step 5a cycle 2, on `ec63f069`: both lenses APPROVED.**
- **Codex: APPROVED,** 0 / 0 / 2 (`.claude/reviews/S151-TASK-15116-5a-c2-codex.md`). Every cycle-1 finding of both lenses
  is fixed.
  - **What it traced:** the correlation id, from `CorrelationIdMiddleware.cs:63-64` through `ActorContext.cs:24` to
    `AuditLoggingMiddleware.cs:50`, over the dev server's same-origin proxy. The frozen clock cannot reach the margin.
  - **Note:** the report still carried the old instructions above the corrected ones.
  - **Note (unproven):** a listener appearing on port 3002 after the check.
- **Fable 5.2: APPROVED,** 0 / 0 / 4, one unproven (`.claude/reviews/S151-TASK-15116-5a-c2-reviewer.md`).
  - **N1 (unproven):** the two 5 s waits right after "Log ind" meet a cold first load.
  - **N2:** three clock comments were stale.
  - **N3:** the printed commit vouches for the frontend, not the backend containers.
  - **N4:** the port-3002 message names any listener as "a panel server".
- **Absorbed by the Orchestrator** (`3525c605`, typecheck:e2e, tsc and lint 0):
  - N1: 30 s on both waits after "Log ind";
  - N2: the comments made true;
  - N4: the message reads "Something is already listening on port 3002, most likely a panel server …";
  - Codex's note: the report's four stale passages are marked superseded.
- **Carried into O-7:** N3. The launch recipe and the close procedure say "rebuild the stack at the commit under test
  (`up -d --build`) before the recorded run".
- **Codex's startup race:** closed. The panel server's `strictPort` (`vite.config.ts:41`) and `reuseExistingServer:
  false` stop a run whose server cannot bind (Fable c2, port 3002).

**The merge (`07901baf`, `--no-ff`) and the gate on master:**
- vitest 141 / 1806;
- `tsc`, lint, `typecheck:e2e`, build and the boundary script all 0;
- **`npm run test:panel -- --own-answers-only`: own answers AC-2 3/3 and AC-3 15/15, 15 handovers, `RESULT: PASS (own
  answers only) at 07901baffdc4`.** "Working folder not clean" was the Orchestrator's uncommitted report edit,
  committed with this record.
- TASK-15116 took 2 Step-5a cycles and 1 fix-up.

**Merge checklist item 7 — `(unproven)` marks for TASK-15116: 6, none open.**
- Fable c1 N-1 (the 30 s limit): fixed with 90 s.
- Fable c1 N-2 (the tight 130 s login): fixed by the frozen clock.
- Fable c1 N-3 (a server from another checkout): fixed by the refusal.
- Fable c1 N-6 (the install command): fixed, and verified with a dry run.
- Codex c2 (the startup race): closed by `strictPort`.
- Fable c2 N1 (cold first load): absorbed.

The refinement's c2 N-5 (can the other machine run the command) stays open until the owner's first run (C-2b).

**O-7 — the launch recipe (`.claude/skills/launch-demo-system/SKILL.md`), done 2026-12-21 at TASK-15116's merge:**
- **The cast replaces the five logins.** The table of seven comes from `testpanel-cast.json`, with each person's use and
  guaranteed month. `demo_admin` is homed at `MINX`, which corrects r11's "all in STYX1" slip; the refinement itself is
  corrected at its next touch. Outside test mode the login page lists no one.
- **Test mode:** the access table adds http://localhost:3002.
- **Prerequisites:** `npm --prefix frontend ci` once, and Playwright's browser, using the command verified in
  TASK-15116's fix-up.
- **Step 3** adds `dev:test` → http://localhost:3002, with "stop it before Step 5".
- **New Step 5, the panel's browser tests,** on the owner's other machine and recorded at each close that touches the
  panel or login:
  - fetch the named branch;
  - **rebuild the stack at that commit** (Fable c2 N3 on TASK-15116);
  - stop `dev:test`;
  - run `npm --prefix frontend run test:panel` and send the whole output back, with the trace folder for any failure;
  - "reload" means Step 2;
  - without Docker, `--own-answers-only`.
- **CI:** the "Typecheck Playwright layer" step's name in `.github/workflows/ci.yml` now names `e2e-testpanel/**` and
  `playwright.testpanel.config.ts`, which `tsconfig.e2e.json` already includes. It is a name change only.

## Wave 0 — the opening change

### TASK-15110 — payroll's start order, and a closed tag's mention (Orchestrator, Small Tasks Exception)

| Field | Value |
|---|---|
| **Status** | made 2026-12-21; validated by S151's first CI run |
| **Agent** | Orchestrator |
| **Components** | `docker/docker-compose.yml` (the test and demo stack); one Regression test's comment |
| **KB refs** | PAT-032 (shortcut comments say what is true now) |
| **Constraint Validator / Step 5a** | not run: the Small Tasks Exception. Step 7a covers the diff. |
| **Not built / found / shortcuts** | none |
| **(unproven) NOTEs** | none (no Step-5a review) |

**What and why.** Payroll reads the rule engine at `http://rule-engine:8080` (`Program.cs:196`), but its `depends_on`
named only Postgres and the mock payroll system. S150's Step 7a (Fable NOTE 2) found it; the owner ruled it S151's
first change (OQ-K-1). The backend already declares the same dependency (S150, Fable NOTE 1 at the merge of
`275454db`). The test comment's `shortcut(QUAL-BF-013)` named a tag closed at TASK-15051; the sentence is history, so
it now says so without the tag, and CI's check 5 and the shortcut count stop reading it.

**Validation.**
- [x] The compose file parses (js-yaml), and every service's start order reads as intended: payroll now depends on
  `postgres` (healthy), `mock-payroll` and `rule-engine` (started), as the backend and orchestrator already do.
- [x] `git grep "shortcut(QUAL-BF-013)"` finds nothing in `src/` or `tests/`.
- [ ] S151's first CI run: Smoke and E2E start the stack from this file.

**Files changed.**
- `docker/docker-compose.yml`: `rule-engine: condition: service_started` under payroll's `depends_on`.
- `tests/StatsTid.Tests.Regression/Worklist/CustomaryDayRederivationWorklistTests.cs:125`: "(`shortcut(QUAL-BF-013)`)"
  → "(the limit QUAL-BF-013 recorded, closed at TASK-15051)".

## Sprint close

### In plain words

S151 built the test panel the owner asked for (Part 1 of the testing feature), and fixed a lost-entry defect on the way.
- **Before:**
  - testing a flow meant logging out, typing another login and finding a month in the right state;
  - "Log ud" could lose a value typed in the second before it (QUAL-302).
- **Now, in test mode** (`npm run dev:test`, http://localhost:3002):
  - a strip at the bottom shows who you are and switches between seven named people in one click;
  - the demo always holds a month to send (Dorte), one to approve (Klaus) and one to correct (Charlotte);
  - "Log ud" waits for the last saves everywhere, in the product too, and says what did not get through.
- **The proof that the tool never ships:** CI searches two production builds for every text the panel shows, and the
  search was shown to fail on a build that did carry the panel. It proves the panel's texts and cast absent, not every
  line of its code (PAT-033).
- **The proof that it works:** 33 browser tests that play the server themselves. 30 were each shown red under
  their own break. Of the other three, two are reachability checks no break was named for, and one (the killed tab)
  was red only in its setup. The 5 journeys against the real demo passed on the owner's other machine; they have
  never been shown red.

**What Part 1 does not do:** the product's login still ends after 8 hours, and a save after that is lost (QUAL-303).
The owner postponed this to the Statens SSO login. The panel works around it in test mode only.

### What shipped, wave by wave

- **W0:** TASK-15110, payroll's start waits for the rule engine.
- **W1:**
  - TASK-15111-T, TASK-15111 and TASK-15117: "Log ud" (QUAL-302 FIXED);
  - TASK-15112: the leader's page reads its month from the address (AC-1c);
  - TASK-15113 and TASK-15113-T: the demo guarantees by name and the cast file.
- **W2:**
  - TASK-15114: the panel behind one compile-time gate, and CI's boundary step;
  - TASK-15115 and TASK-15115-T: its login renewal, the hold and the replaced-login guard.
- **W3:**
  - TASK-15116: the browser tests and the one command `test:panel`;
  - TASK-15118 (fallout): the strip covers no control.
- **Docs:**
  - FRONTEND.md: the page-save registry and test mode;
  - the launch recipe: the cast and Step 5;
  - KB PAT-033 and PAT-034;
  - registers: QUAL-302 FIXED, QUAL-303 registered and postponed, QUAL-242 noted, QUAL-BF-021 and QUAL-BF-022.

### C-1 — O-8 (2026-12-21)

- **QUALITY:** the S151 re-grade (`docs/QUALITY.md`). Frontend and Test Suite held at A ▲; CI/Tooling and Governance
  are observations.
- **The sprint INDEX:** S151's row, in progress, with the C-2 and owner-run figures as placeholders.
- **KB:** PAT-033 (test-only code behind one compile-time gate, proven absent by a two-build search) and PAT-034 (a
  page lock counted per holder, with a lock-only entry). Both are approved and indexed (`6772afd4`).
- **Open `(unproven)` NOTEs naming an invariant → rows: none.** Every task-level NOTE has its disposition at its merge
  (item 7 lines). The one open NOTE is the refinement's c2 N-5 (can the other machine run the command). It names no
  invariant, and the owner's run settles it.
- **The refinement's r11 slip** "First cast, all in STYX1" is corrected in place, with a dated note: `demo_admin` is
  homed at `MINX`.
- **The ledger:** every TASK id has a disposition. TASK-15119 is DROPPED, unused.
- **The close guard blocked one Orchestrator command:** a heredoc that carried this section's heading together with
  the sprint id. Nothing ran, since the hook blocks before the command. The section was then appended from a file.

### The close, step by step

- **The early owner run (Q-2), on `s151-early-run` (`3a38da81`), 2026-12-22:** run by the owner on the other machine, not by CI. `RESULT: PASS`, 38 of 38 with no retries: demo stack AC-1 1, AC-1b 1, AC-2 3; own answers AC-1 15, AC-2 3, AC-3 15. The stack was rebuilt and reseeded at that commit. The refinement's c2 N-5 is settled: the other machine can run the command. Report: `.claude/plans/s151/reports/early-owner-run-2026-12-22.md`.
- **Two owner findings came with it** (`.claude/plans/owner-findings/`): a blank weekday blocks the sending of a month, and the project admin page. Neither is part of S151. They are registered on the S152 branch as QUAL-335 and QUAL-336.
- **K:** the commit that writes this line. The early run asked for no fix.
- **C-2, CI on K:** run `51123454105` on K `68d5cab8` (2026-12-22), all seven jobs green, read from the job logs and trx files. Unit 2501 · DemoSeed 208 · Regression 3536 · Smoke 10 · vitest 142 files / 1807 · e2e 8. The boundary step printed "both builds clean", so the CI labels on AC-2, AC-3, AC-3c and AC-5 now hold.
- **C-2b, the recorded run on K:** the early run counts as it. K differs from `3a38da81` only under `docs/` and `.claude/` (plans, records, two review agent definitions); no product code, test, tool or CI file changed.
- **C-3, Step 7a on both lenses, base `74087931`, on K:** Codex APPROVED-WITH-WARNINGS (two parts), Fable 5.2 APPROVED-WITH-WARNINGS. No blocker, one cycle. **The most important finding (QUAL-337):** a save still waiting when the person leaves the month page is lost at "Log ud", or sent under the next login. It is older than S151, but the records called it closed. The records are corrected here; the code and test fixes go to S152 (TASK-15241, TASK-15244), because a change to K would need a new CI run and a new run by the owner. Every finding's ruling: `.claude/plans/s151/rulings/step7a-c1.md`.
- **C-4, the close:** documents only, on top of K. S152's work was parked as commits on its own branches and its worktrees removed first, so no waiver was needed.
- **C-5, 2026-12-22:** the close run `51151379068` is green on all seven jobs with C-2's counts: Unit 2501 · DemoSeed 208 · Regression 3536 / 3536 · Smoke 10 · vitest 1807 · e2e 8 · "both builds clean". The model-routing row is written, the handoff is closed, and the evidence branches `ci/s151-r1`, `ci/s151-w1`, `ci/s151-k` and `s151-early-run` are deleted (every commit on them is on master).
