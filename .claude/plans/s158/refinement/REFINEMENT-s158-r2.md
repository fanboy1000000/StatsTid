# Refinement: Sprint 158, checks that prove what they claim

*Final, 2026-12-24 (draft 2, corrected in place after the second review), by the Planning Drafter for the Orchestrator. Rulings: `.claude/plans/s158/rulings/orchestrator.md`, cited as "ruling 1" to "ruling 35". Base: `bdc20232`, whose product code is the same as at S157's close, `351438dd`. Nothing was built, tested or run: every "today" below comes from reading the code, plus read-only questions to git and GitHub. "(unproven)" marks what only a run can settle. What was not opened is listed under Assumptions.*

| Short name | File |
|---|---|
| Guard, Harness | `.claude/hooks/sprint-close-guard.ps1`, `.claude/hooks/test-sprint-close-guard.ps1` |
| Generator, Schema document | `tools/generate_db_schema.py`, `docs/generated/db-schema.md` |
| Demo file | `docker/postgres/99-demo-seed.sql` |
| ci.yml, init.sql | `.github/workflows/ci.yml`, `docker/postgres/init.sql` |
| Unit/, Regression/ | `tests/StatsTid.Tests.Unit/`, `tests/StatsTid.Tests.Regression/` |
| AE | `src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs` |
| ADR-nnn | the file with that number in `docs/knowledge-base/decisions/` |

## What You Asked For

Four findings from the December review of the whole project: QUAL-326 (the check at sprint close), QUAL-327 (three automated checks), QUAL-328 (tests that cannot fail) and QUAL-329 (documents that describe rules the code has left). Each was written from reading, so each was checked again first.

## What You Actually Need

A check is only worth its place if it goes red when something is wrong. The four findings are one problem in four places: something says "this is proven" or "this is how it works", and it is not so. That costs more than having nothing, because people and agents stop looking.

| Finding | Claim | Verdict today |
|---|---|---|
| QUAL-326 | The close check reads master's last run, not the closing version's | Confirmed. Guard:456-466 |
| | Changed source files, left out of the close or inside it, are not checked | Confirmed. Guard:584-586 |
| | A review that says BLOCKED passes | Confirmed. Guard:314, :321 |
| QUAL-327 | Demo data is never loaded in CI | Confirmed. ci.yml:228-235 loads only init.sql, only `docker/docker-compose.demo.yml` mounts the demo file, and nothing under `.github` starts that one |
| | The schema document leaves out column rules and rules added later | Partly. S157 added the "no two rows may overlap" rules, but only those in one marked part of init.sql |
| | The vulnerability step passes when its own scan fails | Confirmed. ci.yml:82-93 |
| QUAL-328 | Four OK-version tests check only the date lookup; others calculate their own answer | Confirmed, in more files than named |
| | Thirteen audit tests never attempt the audit write | Confirmed |
| | Removing the audit write for a role grant would fail no test | **No longer true.** S154's `AuditRowBesideEventGuardTests` fails |
| QUAL-329 | Decision records and `SECURITY.md` are out of date | Confirmed |
| | "Until then" notes in `SYSTEM_TARGET.md` are out of date | Partly. The notes about stage 2 are still right |

**Words used throughout.** *K* is the last version of a sprint before its close: all code is in it, and CI runs on it. The *close commit* comes right after K and holds only records. *Master* is the main line; it is moved to the close commit and pushed afterwards. A *mutation* is a deliberate mistake put in the code to see whether a test goes red.

## Proposed Approach

### Part A: the close check asks about the right version (QUAL-326). Size M

**What happens today.** The Guard runs just before the close commit is made. At that moment the newest version is K, and master still points at the previous sprint's close.

| Gap | How a bad close gets through | What the Guard sees |
|---|---|---|
| 1. Wrong run | K's run is red, still running or was never started | Master's newest finished run: the previous sprint's close, green |
| 2. Left out | A fix is made after K and tested locally, but not committed | ` M src/...` in git's list. The Guard keeps only new files (`??`) and drops it |
| 3. Taken in | `git add -A` puts that change in the close. Nobody reviewed it, and CI never saw it | The same line, dropped the same way |
| 4. BLOCKED | A review file says `verdict: BLOCKED` | A verdict line with some text in it, which is all it asks for |

**Which run is "the run for the commit"?** It can only be K's, because the close commit has no run until master is pushed. A pull-request run tests K *together with* master. So it speaks for K alone only when K already contains master, and the Guard must check that too.

**What is built.**
1. **K contains master.** The Guard asks the remote for master's tip (`git ls-remote origin master`) and requires it to be an ancestor of K. There are three outcomes. The remote does not answer: allowed with a note. It answers, but it cannot be proven that master is in K (the tip is unknown here, is not an ancestor, or git fails on the question): blocked, with both ids. It answers without a master, or with something unreadable: blocked.
2. **K's run is green.** Among the runs of the workflow "StatsTid CI" for K's exact id, whatever started them, the newest by creation time is chosen first and judged after. Anything but finished and green blocks, and the message says which: red, running, cancelled or missing. A rerun counts with its current attempt.
3. This **replaces** the question about master's own run. K contains master, so a fault there shows in K's run. Today a red master blocks even the sprint that repairs it.
4. **No source differs from K.** Any changed, staged, deleted or new file blocks under `src`, `tests`, `tools`, `frontend`, `docker`, `.github`, `.claude/hooks`, `.claude/agents`, `docs/generated` and `docs/api`, and so do `.claude/settings.json`, `.editorconfig`, `StatsTid.sln`, `Directory.Build.props`, `global.json`, `coverlet.runsettings` and `.gitleaks.toml`. Git is asked without rename detection, so a moved file counts under both names. The two `docs` folders are there because CI checks them (ci.yml:139, 455).
5. **The verdict, the model and the commit** are read only from the head of the review file, the lines before the first blank line. The verdict's first word must be APPROVED, APPROVED-WITH-WARNINGS or CLOSE-WITH-WARNINGS; text after it is allowed. No verdict or two verdicts in the head blocks. A quoted line further down can therefore neither block, approve nor stand in for the model or the commit.
6. **Waivers.** Every waiver file must hold a reason; an empty one no longer counts, the one for all gates included. The waiver for new files covers new files only. Changed source and a verdict get a waiver each (`SPRINT-N-source-WAIVED.md`, `SPRINT-N-verdict-WAIVED.md`). The output names what was not proven.
7. **The order and the time.** All local gates are judged first, then the remote is asked, then GitHub. Each of the two questions has a limit of about 15 seconds and never waits for a password. So the Guard itself says "could not ask", inside the 60 seconds after which it is stopped and the close let through. For every close it judges, the Guard also leaves a line in a file under `.claude/telemetry/`: first "started", then the outcome of every gate. The Orchestrator reads it before master is pushed; without a complete line nothing is proven (rulings 36 and 37).
8. **The texts follow:** `docs/WORKFLOW.md:38, 42, 43, 45`, the Guard's own comments (`:9-18, 26-33, 320-321, 559-571`), and `.claude/agents/reviewer.md:17`, which today asks for the verdict as the *last* line; verdict, commit and model shall stand first. WORKFLOW also says that the main review file holds the last cycle only.

**Kept.** If GitHub or the remote cannot be asked at all, the Guard allows with a note (FAIL-009).

**What the Guard promises.** That these things were true when it looked, no more. It does not look at ignored files, at `git commit --amend`, or at a command that edits a file and commits it in one go. The gate that looks for `CI-pending` finds only that exact text (Guard:520-529). The Harness is still run by hand.

**Does it fit how we work?** No close since S141 has held a file under those folders. The verdict's place is new: of the 34 main review files from S141 to S157, 16 have it below the first blank line, S150's two among them. So the rule holds from S158 on, and the reviewer's instruction must change first.

**Rejected.** "Block everything that is not a record": several folders are permanently untracked, for example `Tidligere udbud/`. And `onFailure: block` for this hook: it sees every shell command, so a fault in it would stop all work (ruling 27).

### Part B: three checks that see what they claim (QUAL-327). Size M

**Demo data.** `CommittedDemoSeedTests` compares the committed file with freshly generated text. No database in CI ever reads it. All ten inserts end with `ON CONFLICT DO NOTHING`, and PostgreSQL then also skips, silently, a row that breaks a no-overlap rule. A plain load would therefore miss exactly S157's rules.

*Built:* in part 1 of the regression tests, a second, empty database on the server that already runs there. It gets init.sql, then a copy of the Demo file with those ten lines replaced by `;`, stopping at the first error. The step fails if any `ON CONFLICT` is left in the copy. Nothing is cleaned up: the server disappears with the job, so no cleanup can hide a failure.

*Do init.sql's own rows collide with the demo rows?* No. No `MINX`, `STYX`, `demo_` or `DEMO_SEED` occurs in init.sql, no trigger adds rows, and I found no repeated key inside the Demo file. So every skipped row becomes an error, and counting rows is not needed. A row missing from the file itself is already caught by `CommittedDemoSeedTests`. That the stripped copy loads is (unproven) until it runs.

| | |
|---|---|
| Would catch | A new required column the demo data lacks, a stricter rule its rows break, a repeated key, two rows that overlap in time |
| Would not catch | Faults in the demo data loaded through the running system, or in the services' own start-up data |
| Cost | Under half a minute in one of ten parallel parts (unproven; init.sql alone takes 1 second). The full CI run takes about 24.5 minutes |

*Left as it is:* the file's header says "NEVER mounted in CI" (`SqlEmitter.cs:265`). That line is also in four files that tests compare byte for byte: the Demo file, `golden-legacy-smoke.sql`, and the two `pre-s127` and `pre-s148` files, which must never be regenerated (`LegacyUnchangedByS127Tests.cs`). It also stays true in the narrow sense: CI loads a copy and mounts nothing.

*Rejected:* loading the demo data in the browser tests. It needs a second running system.

**Vulnerability step.** It searches the scan's text for "High" or "Critical". If the scan breaks, the text holds neither, and the step is green. *Built:* it fails when the command's exit status is bad, whatever the text says, and when the number of projects with an answer is not the number of projects in `StatsTid.sln`. That is 16: only lines with `.csproj` count, since 11 of the 27 `Project(` lines are folders. The second rule catches one project failing among good ones. A real log (`.claude/plans/s158/evidence/scan-log-51649355098.txt`) has one line per project: "The given project `X` has no vulnerable packages given the current sources." The sentence for a project *with* a finding is (unproven) until it is taken from a real case. Cost: none.

**Schema document.** Agents who change the database read it. Today it hides rules:

| Missing | Example in the document today |
|---|---|
| Allowed values written on a column | `approval_periods.status` shows only "TEXT, 'DRAFT'" (:696) |
| Rules added or removed later | About 33 `ADD CONSTRAINT` lines outside S157's marked part |
| Whole index expressions | `idx_units_active_name` loses `lower(name)` (:217 against init.sql:439-441) |
| Clean defaults | `customary_days.status` has a rule's name inside its default (:577) |

*Built:* the Generator (`:119-169`, `:284`) prints column rules, applies added and removed rules in file order, reads to the matching bracket, and ends a default at `CONSTRAINT`. There is one rule per name. A rule on a column has the automatic name `<table>_<column>_check`, so dropping that name removes it: the four states at init.sql:1067 give way to the five at 1310-1312. Unnamed primary keys and unique rules get their automatic names too (`_pkey`, `_key`), or the key of `wage_type_mappings` would show twice (init.sql:152, 2488-2492). An added rule it cannot read stops it.

*Rejected:* reading the rules from a live database. Then nobody could generate the document without one.

### Part C: fewer tests, and the ones left can fail (QUAL-328). Size S to M

**What is built.** 38 test methods are deleted, two are renamed and four are strengthened. Draft 1 said 48; ten pin a default value and stay (rulings 15 and 23).

**The thirteen audit tests** (`Regression/PhaseE/`). Each calls an event queue that is built to fail, and then checks that no audit row exists. The test never tries to write one. Delete all: `AuditProjectionCutoverTests.cs:237, 263, 283, 307`; `AuditProjectionFamilyCutoverTests.cs:200, 220, 248, 276`; `AuditProjectionCatalogCloseTests.cs:215, 235, 255, 284`; `AuditProjectionCrossProcessTests.cs:97`.

What stays: the tests that undo a real audit row (`AuditProjectionCutoverTests.cs:330, 377`, `AuditProjectionSyncInTxTests.cs:157`), and the endpoint tests with the failing queue (`Hosting/AdminAtomicHttpTests.cs:73, 107` and its siblings). Those endpoint tests show that the change, its event and the older audit table are undone together. They do not look at `audit_projection`. The deletion loses nothing, since the thirteen proved nothing about it either. Whoever deletes a test reads its body first and says so in the report (ruling 33).

**The audit row for a role grant.** S154's guard sees that the write is there, not that the row is right. `Regression/Admin/RoleAssignmentGrantRevokeEndpointTests.cs:88` (grant) and `:155` (revoke) check another table, `role_assignment_audit`. *Built:* both also check the `audit_projection` row: event type, the organisation it belongs to, and who did it.

**The OK-version tests** (`Regression/OkVersionRuntimeRegressionTests.cs`; its heading claims "runtime paths" and is corrected):

| Line, name | What it proves | Do |
|---|---|---|
| 173 `AbsenceStraddleTransition_RequiresCallerSplit` | The date lookup, as the tests at 108-158 do | Delete |
| 210 `WeeklyCalculate_…` | The lookup, for a route deleted in S33 | Delete |
| 259 `PayrollRetroactive_OkTransitionDateSplitsPeriod` | The real calculation, but the test splits the period itself | Rename. Real chain: `Payroll/OkTransitionFlexChainTests.cs` |
| 366 `PeriodCalculationService_LogsDrift…` | The lookup; no service, no log | Delete. No test of that log line was found |
| 403 `RetroactiveCorrection_…` | The lookup | Delete. Real cover: `Unit/Payroll/OkVersionCanonicalizationTests.cs:33` |

**The other 21:**

| File | Delete (line) | Why |
|---|---|---|
| `Unit/Sprint13BalanceTests.cs` | 57, 80, 94 | Own arithmetic. The last is an overtime rule the product no longer has |
| `Unit/Sprint5ModelTests.cs` | 165, 359, 396 | Own subtraction. `Unit/Payroll/CorrectionLineBuilderTests.cs` tests the real one |
| `Regression/RegressionTests.cs` | 707 | Own subtraction, same cover |
| `Unit/Sprint5ModelTests.cs` | 115 | Reads back what it set |
| `Unit/Sprint11Tests.cs` | 369, 412, 438, 459 | Reads back what it set |
| `Unit/Sprint4ModelTests.cs` | 123, 143 | Reads back what it set |
| `Unit/Sprint14PositionOverrideTests.cs` | 132 | Reads back what it set |
| `Unit/Security/Sprint6SecurityTests.cs` | 452, 469 | Reads back what it set |
| `Unit/Sprint7ApprovalTests.cs` | 43, 70, 98 | Reads back what it set, and that unset fields are empty |
| `Unit/Security/Sprint6SecurityTests.cs` | 202 | Reads back what it set. The empty fields it checks are also checked by `Sprint7ApprovalTests` 19, which stays |

**Kept because they pin a default:** `Sprint5ModelTests` 143; `Sprint11Tests` 391, 479; `Sprint6SecurityTests` 179, 231, 406, 428; `Sprint7ApprovalTests` 19; `Sprint4ModelTests` 105; `Sprint14PositionOverrideTests` 151.

**Two repairs and one rename.**
- `Sprint11Tests.cs:200`, a full year's norm, accepts any figure above 0. It will ask for today's formula: yearly hours × part-time share × days ÷ 365, unrounded (`NormCheckRule.cs:40-46`), which for 1,924 hours and the 366 days of 2024 is 1929.2712328767, compared to ten decimals. Nobody has decided that this *is* the right rule (QUAL-334; ADR-043, provisional item 21). So the test's name and comment say "provisional", and "CorrectNorm" goes.
- `frontend/e2e/lazy-routes.spec.ts` looks for "Siden blev ikke fundet" on one address only, so any other page may show it and pass. All other addresses now fail on it. Two labels name a page the address only redirects away from (`/admin/ledelseslinjer`, `/global/entitlement-configs`; `App.tsx:118, 161`) and are corrected.
- `RegressionTests.cs:93` says "OK24 to OK26, recalculates correctly". It calculates two separate weeks and never crosses the date. Rename.

**Named, not changed.** Tests that call a calculation twice and compare (QUAL-113).

### Part D: documents that brief agents (QUAL-329). Size M

Agents read these before they write code. ADR-008 still tells them that access to an organisation also gives access to those below it. That is the most serious line, because code written from it would open data to the wrong people. A decision record is history, so its reasoning stays; the wrong instruction is corrected in place and dated.

| Where | Says today | Correct | Shown by |
|---|---|---|---|
| ADR-008:3, 20, 30 | Access covers everything below; "use `StartsWith`" | The organisation must match exactly | `RoleScope.cs:14-25`; ADR-035 |
| ADR-009:11, 20 | "and descendants"; "re-login or refresh" | An explicit list of organisations; a new login only | Same; `AuthEndpoints.cs:16` |
| ADR-007:18, 38, 40 | Four roles; put `[Authorize]` on endpoints | Five roles; every route names a policy and is closed if it names none | `StatsTidRoles.cs:5-9`; `docs/SECURITY.md:264-267` |
| ADR-012:20-33 | Only a manager can reopen, and only a sent month | An employee can take back their own sent month. A manager or HR can reopen a sent or approved month until it is exported. Nobody can reopen their own approved month | AE:2039-2075, 2123-2127, 2203 |
| ADR-012:23, 34 | A rejected month becomes DRAFT when it is next saved | It stays REJECTED while it is edited, and is sent again from there. Saving does not change the status, and a rejected month cannot be reopened | `ApprovalPeriodSaveLock.cs:19-23`; AE:2123, 2297; no status write in `SkemaEndpoints.cs` |
| ADR-012:38 | A manager may act by organisation | The assigned approver, or HR by organisation | ADR-035:67 |
| ADR-012:54 | The lock is also on `POST /api/time-entries` | That route went in S148 | `TimeEndpoints.cs:15, 73` has only reads |
| ADR-002:28, 33; ADR-003:32 | Prove a rule by calling it twice with the same input | Test against hand-worked figures | QUAL-113 |
| ADR-003:27 | Version dates must be configurable | They are written in the code | `OkVersionResolver.cs:16-20` |
| ADR-016:6, 161 | "Proposed"; `audit_log.payload_jsonb` | Approved and in use; the column is `details` | init.sql:379. The comment at init.sql:2314 goes with 15803 |
| `knowledge-base/INDEX.md:16, 17, 143, 194, 198, 244` | ADR-008 and 009 "approved"; ADR-035 not listed under access, roles or security | "Narrowed by ADR-035", and ADR-035 added | ADR-035 |
| `ARCHITECTURE.md:95-110` | "Token refresh"; "time registration CRUD"; "8 CRUD endpoints"; 12 groups | Login only; reads only; 18 routes. State that the table is a selection: 33 files hold routes | The endpoint files |
| `ApprovalPeriod.cs:11`; `ApprovalResponses.cs`, comments citing init.sql:882, 1119 | Four states; line numbers that have moved | Five states; the rule's name | init.sql:1311-1312 |

**`docs/SECURITY.md`** has about 30 references of the form `File.cs:123`, and a script found only three that clearly point at the right line. *Built:* each number becomes the name of the method or guard, which survives edits (lines 112 to 257). Also:
- `:175-177` describes access by tree, retired in S93 to S95. It is marked as history, with the current rule first.
- `:220` cites `S100EnhedHierarchyTests`, which does not exist. The sentence loses the claim, or names a test that does.

**Rejected.** A script that checks line references: names solve it without one (ruling 4).

### Part E: the owner's product specification (QUAL-329). Size S

Nothing in `SYSTEM_TARGET.md` changes before the owner has said yes, after the question on vacation (rulings 3 and 9). The list has two groups. Each line is shown whole. **[-text-] goes out, {+text+} comes in**, and the rest stays: read without the {+ +} it is today's line, read without the [- -] it is the new one.

#### Group 1: the text catches up with what is already decided

**E1. The monthly norm is built** (S150).

~~~text
46: > *(S147, 2026-10-29: ADR-043 D1, D6; owner-approved spec update.)* In plain words: the hours a person owes are counted per calendar month, not per week, and a weekday public holiday lowers them. This is the state's own rule for HK and PROSA (§ 4 stk. 2; `docs/references/overtime-flex-model-research.md` V1); for AC it is a labelled default, because the AC agreement sets no period (`docs/references/agreement-cells-reverification-research.md` C5). Replaces "Irregular norm periods (e.g. 4-week norm)" and its S146 contradiction note. [-Decided; built in S148 stage 1. Until then payroll still judges each Monday–Sunday week, and no public holiday lowers the norm.-]{+Built in S150.+}
173: > *(S147, 2026-10-29: ADR-043 D1, D6; owner-approved spec update.)* In plain words: the norm period is no longer a number of weeks an institution picks. The state's rule is the calendar month; a local agreement may set another settlement period (*"medmindre andet er aftalt"*). S148 builds the one value `month`; other values are recorded for the domain expert (ADR-043 provisional item 19). Replaces "Norm period length (1/4/8/12 weeks)" and its S146 contradiction note. [-Decided; built in S148's config stage (the setting) and stage 1 (its effect on pay).-]{+Built in S148 (the setting) and S150 (its effect on pay).+}
~~~

**E2. The institution's own flex caps are built** (S148, S150; `FlexBalanceRule.cs:13-17`).

~~~text
53: > *(S147, 2026-10-30: ADR-043 D6; owner-approved spec update.)* In plain words: there is no central state flex agreement (PAV 19.5.1), so the central "maximum saldo" had no source, and flex above a cap is forfeited and shown rather than paid out automatically. Replaces "Maximum saldo" and "Automatic payout rules". [-Decided; built in S148's config stage (the settings) and stage 1 (their pay effect). Until then pay runs on today's central caps, and flex above them is paid out.-]{+Built in S148 (the settings) and S150 (their pay effect).+}
174: 2. **Flex Rules** — each institution's own, in dated local settings, with no central flex cap: the plus cap, the minus cap and the daily credit cap (each unset unless the institution sets it), the cap-test period, the action above the cap (forfeit and record by default; or a manager's exception, a transfer to the overtime account, 1:1 cash by agreement), the leaving action, the paid-absence credit basis, office hours (an optional clock window per weekday), customary days off (§ C), warning thresholds. Whether a person is on the flex scheme at all is a dated fact HR records per person. *(S147, 2026-10-29: ADR-043 D6, D2, D3, D9; owner-approved spec update. In plain words: there is no central state flex agreement (PAV 19.5.1), so the central caps had no source; "within central limit" and "payout triggers" are withdrawn, and flex above a cap is forfeited and shown, not paid. [-Decided; the settings are built in S148's config stage, their pay effect in stage 1. Until then pay still runs on today's central caps, and flex above them is paid out.-]{+Built in S148 (the settings) and S150 (their pay effect); the transfer to the overtime account comes with stage 2.+})*
~~~

**E3. The +50 % is not built** (`OvertimeRule.cs:10`). Line 67 also contradicts line 403, which is right.

~~~text
67: Overtime at a flat +50 %, only for hours a leader ordered or accepted (§ L) *(S147, 2026-10-30: ADR-043 D4, D3; owner-approved spec update. Replaces "50% / 100% supplement". Decided; [-built in S148 stage 1. Until then payroll pays the weekly 50 % / 100 % bands-]{+built in stage 2. Until then every hour above the month's norm goes to flex, with no +50 %+})*
~~~

**E4. One holiday calendar is built** (`DanishCalendar.cs:16`; customary days: `AbsenceRule.cs:135-140`).

~~~text
95: > *(S147, 2026-10-29: ADR-043 D9; owner-approved spec update.)* In plain words: not every special day is a public holiday. Grundlovsdag, 24 and 31 December and 1 May are not (`docs/references/agreement-cells-reverification-research.md` C1); without a recorded local custom they are ordinary working days. Holidays are keyed by date, not by agreement version (Store Bededag ended by law on 1 January 2024). A paid customary day is credited like a day of paid absence; it does not lower the norm. [-Decided; the customary-days table is built in S148's config stage, and the calendar split and its pay effect in stage 1. Until then the code keeps three separate holiday lists, and all three count Grundlovsdag as a holiday.-]{+Built in S148 (the customary-days table) and S150 (one holiday calendar, and the effect on pay).+}
~~~

**E5. The editors' settings reach pay** (S148; `ConfigResolutionService.cs:21-32`).

~~~text
216: > *(S147, 2026-10-29: ADR-043 D12; owner-approved spec update.)* In plain words: what a GlobalAdmin publishes here, and what an institution sets in its local profile, is what payroll calculates with. For each day of a month, payroll resolves the published agreement config, the position override and the institution's local profile in force that day (central → position → local) at the service layer, and passes them to the pure rule engine in the request; every value a calculation used is frozen into its proof. Each published agreement config and position override carries an "applies from" date. A publish never changes an exported month; an exported month changes only by an explicit correction. [-Decided; built in S148's config stage. Until then the rule engine reads configs compiled into the code, so these editors change screens and booking but not pay, and from S148 stage 0 they say so ("affects screens and booking; does not yet affect pay").-]{+Built in S148.+}
~~~

**E6. Access follows named organisations, not the tree** (ADR-035, ADR-038; `RoleScope.cs:14-25`; the unit kinds: init.sql:429). A local leader's right follows from being the assigned approver.

~~~text
120: Hierarchical organization types: [-Ministry → Styrelse (agency) → Afdeling (department) → Team-]{+Ministry (MAO) → Organisation (for example a styrelse) → units of five kinds: direktion, område, kontor, team, enhed (ADR-038)+}
123: Some ministries have centralized HR[- placed in a child organization (e.g. a styrelse) that covers the entire ministry subtree-]{+; each HR person is assigned every Organisation they serve by name, and gets no access from the place in the tree (ADR-035)+}
124: [-Subtree resolution must be efficient (single query) for scope-based authorization-]{+Scope-based authorization compares the target Organisation with the assigned ones; it never resolves a subtree (ADR-035)+}
129: Finansministeriet (Ministry)
130: ├── Økonomistyrelsen [-(Styrelse) — may host centralized HR for all of Finansministeriet-]{+(Organisation) — its HR staff can be assigned the other Organisations by name+}
131: ├── Statens It [-(Styrelse)-]{+(Organisation)+}
132: │   ├── Drift [-(Afdeling)-]{+(unit)+}
133: │   └── Udvikling [-(Afdeling)-]{+(unit)+}
134: └── Digitaliseringsstyrelsen [-(Styrelse)-]{+(Organisation)+}
143: | **Local Admin** | [-Assigned org(s) + descendants-]{+Assigned Organisation(s)+} | Configure local settings within central agreement constraints, manage local users |
144: | **Local HR** | [-Explicitly assigned org subtree-]{+Assigned Organisation(s)+} | View/edit all employees' time registrations within scope, organization statistics, employee management |
145: | **Local Leader** | [-Assigned team/org-]{+The employees they are the assigned approver for, by reporting line or as unit leader (ADR-027, ADR-035)+} | Approve/reject time registration periods, employee oversight (sick days, vacation balances) |
149: > **Current model — ADR-035 flat authority (S93):** authority follows an EXPLICIT set of one-or-more Organisations, never the org tree.[- The `ORG_AND_DESCENDANTS` / subtree language in this section and the "+ descendants" / "subtree" wording in the role table above describe the SUPERSEDED design — the bounding by an org-set is kept, only the subtree/ancestor inheritance is removed. Read "descendants"/"subtree" here as "the explicit Organisation set."-]
~~~

**E7. The states of a month, and whom a leader approves** (AE:2123-2127, 2297, 2865). Line 202 follows line 194, which is already approved.

~~~text
192: Period status lifecycle: [-DRAFT → SUBMITTED → APPROVED or REJECTED-]{+DRAFT → EMPLOYEE_APPROVED → APPROVED or REJECTED. A sent or approved month can be reopened to DRAFT until it is exported to payroll; a rejected month is edited and sent again. SUBMITTED exists only on older rows+}
202: A leader may only approve periods for [-employees in their assigned organizational scope-]{+the employees they are the assigned approver for (see above)+}
~~~

**E9. The mark for voluntary hours has no way in.** The rest check reads it (`RestPeriodRule.cs:317`), but no page or route sets it. A new line under the heading at 290; the requirement itself is left alone:

~~~text
{+*Not built. The rest check would respect the mark, but nothing lets an employee set it. ADR-043 and ADR-044 (D6) have it changed or withdrawn; see QUAL-255.*+}
~~~

#### Group 2: two changes of a requirement

**E7w. Weekly periods.** The code only ever creates monthly periods (AE:2840). But no decision was found that retires weekly ones, and init.sql:1066 still allows them. A yes takes weekly periods out of the product.

~~~text
191: Period types: [-weekly or monthly-]{+monthly+}
~~~

**E8. Child's sick days.** The named setting does not exist. The value is set per agreement in the entitlement settings (init.sql:2008-2014): 2 or 3 days in today's data.

~~~text
350: - 2nd and 3rd sick day: [-agreement-specific (configurable: `ChildSickDaysEntitlement` = 1, 2, or 3)-]{+set per agreement and version in the entitlement settings; today 2 days per illness under OK24, 3 under OK26 (AC under OK26 provisional)+}
~~~

Checked and still right: lines 64, 121, 237, 240, 403, 412, 416, 431 and 433.

## Tasks and order

| Task | Content | Size | Who | After |
|---|---|---|---|---|
| 15801 | Part A: Guard, Harness, WORKFLOW, reviewer instruction | M | Orchestrator | |
| 15802 | Part B: demo data and the vulnerability step in ci.yml | S | Orchestrator | |
| 15803 | Part B: the Generator, the new Schema document, the comment at init.sql:2314 | M | Data Model; the Orchestrator commits the document | |
| 15804 | Part C: all tests | S to M | Test & QA | |
| 15805 | Part D: documents and the comments in code | M | Orchestrator; no agent may write in `docs/` | 15801 |
| 15806 | Part E: the approved lines | S | Orchestrator | The owner's yes |

15801 to 15804 share no files and can run side by side. **Cut order if the sprint gets too big:** the schema document first, then the "reads back" deletions. Parts A and D stay. TASK-15610 and TASK-15706 join only if the owner answers in time (ruling 2).

## Open Questions

None on how to build. The owner is asked, one at a time and after the question on vacation:
1. May group 1 (E1 to E7 and E9) be changed as shown? *Lean:* yes.
2. May weekly periods leave the specification (E7w)? Yes: the text matches the product. No: the line stays, and the missing weekly period is a known gap. *Lean:* yes.
3. May line 350 get the new wording (E8)? *Lean:* yes. It keeps "set per agreement".

Without answers the sprint closes without 15806, and QUAL-329 stays open for that part.

## Assumptions

1. The close is still made as today: K is pushed as a pull request and gets its run, and the close commit follows K directly.
2. Deleting a test that cannot fail lowers the test count but not the cover. The sprint log states the number.
3. **Not opened for this draft:** the bodies of nine of the thirteen audit tests and the inside of the `Hosting/` tests (the Fable reviewer read all 48 bodies and describes the `Hosting/` tests); the target of each line reference in `SECURITY.md` beyond the script's search. That E1, E2, E4 and E5 are built rests on the sprint records and the code named, not on a run.

## Acceptance Criteria

**Part A.** Verified by new cases in the Harness, with GitHub's and git's answers replaced by prepared text.
- [ ] 1. K's run green: allowed. Red, running, cancelled and missing: each blocks, and the message names the case and K's id. An older green run beside a newer running one blocks. A green run from another workflow does not count.
- [ ] 2. Master's tip not in K, a tip the local repository does not know, and git failing on the question: each blocks and names both ids. An answer without a master, and an unreadable one, block.
- [ ] 3. GitHub or the remote cannot be asked, or answers too slowly: allowed with a note, and within the time limit. A changed source file with an unreachable network blocks, on the file.
- [ ] 4. A changed, a staged, a deleted and a new file under `src` each block. So do a changed `docs/api/openapi.json`, and a file moved out of `src` and one moved into it. Changed files in `docs/sprints/` and `.claude/plans/` do not.
- [ ] 5. In the head, `BLOCKED`, `REFUSED`, an unknown word, no verdict and two verdicts each block. `APPROVED-WITH-WARNINGS (0 BLOCKER, 2 WARNING)` passes. An approved file that quotes `verdict: BLOCKED` further down passes, and a file with APPROVED only further down blocks. So does one whose model or commit line stands only further down.
- [ ] 6. The waiver for new files does not let a changed file through; the source waiver does. An empty waiver of any kind does not count. The output names each thing that was waived.
- [ ] 7. All earlier Harness cases pass, except those about master's run, which are rewritten. Each case of newly blocked behaviour is also run against the old Guard with every other gate green, and is allowed there. A protection that was there before, such as a new file under `src`, blocks in both.
- [ ] 8. S158's own close is allowed, and the record it leaves is complete and names K, its run and master's tip.

**Part B.**
- [ ] 9. CI loads the stripped demo copy without an error. Verified by the CI log, which also gives the seconds.
- [ ] 10. Each of these turns the step red: an overlapping `employee_hr_facts` row, a row that breaks a CHECK, a repeated user, and an `ON CONFLICT` the stripping missed. Shown once on a trial branch or a throwaway database, not on port 5432, and recorded.
- [ ] 11. The vulnerability step is red for: a bad exit status with a reassuring text; a good status with one project's answer missing; High; Critical. It warns on Low and Moderate, and is green for a real good log. Verified by running the step's script on prepared outputs, with status and text set apart.
- [ ] 12. The Schema document shows exactly one rule for `approval_periods.status`, the five-state one; all of `idx_units_active_name`; and `'ACTIVE'` alone as the default of `customary_days.status`. Verified by reading the lines and by `tools/check_docs.py` in CI.
- [ ] 13. A rule removed and added again shows once, with its last text. A column's rule dropped by its automatic name is gone, and the key of `wage_type_mappings` shows once. An added rule the Generator cannot read stops it. Verified by the Generator's own small test on prepared SQL.
- [ ] 14. The document's rules match those a real database holds after init.sql: the names for all, and for rules with a list of allowed values also the values. Verified once against a throwaway database; differences go in the sprint log.

**Part C.**
- [ ] 15. The 38 listed methods are gone, the ten named defaults tests are still there, and nothing else is deleted. Verified by the diff and by the report's word on each body read.
- [ ] 16. The grant and revoke tests go red when the audit row gets the wrong organisation, and when it gets the wrong actor. Verified by mutation, recorded.
- [ ] 17. The full-year norm test expects 1929.2712328767 to ten decimals, goes red if the divisor becomes 366 or the result is rounded to two decimals, and says "provisional" with QUAL-334.
- [ ] 18. `lazy-routes.spec.ts` goes red when an ordinary address in its list is misspelled. Verified once in a trial run.
- [ ] 19. No test name or heading in `OkVersionRuntimeRegressionTests.cs` and at `RegressionTests.cs:93` claims more than the test does. Verified by the reviewer.

**Parts D and E.**
- [ ] 20. A search of `docs/SECURITY.md` for `.cs:` followed by a number finds none, and every name that replaced a number exists in the source file the sentence cites. Verified by a one-off search, recorded.
- [ ] 21. Each row in Part D's table is corrected. ADR-007, 008, 009 and 012 say at the top what changed and when. Verified by the reviewer against the code named in the row.
- [ ] 22. `tools/check_docs.py` passes in CI.
- [ ] 23. `SYSTEM_TARGET.md` differs only in lines the owner approved, and each reads exactly as shown in Part E. Verified by the diff.

## Risks & Conflicts

| Risk | What we do |
|---|---|
| The Guard blocks a good close, because GitHub's list is late. In S144 a filtered list gave an old answer | No filter on status. The waiver is the way out |
| A reviewer puts the verdict last, from habit | The instruction changes with the Guard; the message says where the verdict belongs |
| The Guard's questions hang. Its time limit is 60 seconds, and then the close is allowed | Ruling 26: local gates first, about 15 seconds per question, and the Guard itself prints the note |
| CI goes red because the package server is down | Accepted: the scan did not happen. Run it again |
| A deleted test covered something after all | Each deletion says why. The reviewer reads the bodies, not the names |

**Against the invariants.** Auditability gets stronger (criterion 16). Access control is not changed, only described correctly. No product code changes, except comments.

## Points for the Orchestrator

1. **Settled by ruling 23:** four more tests that pin a default stay.
2. **`reviewer.md:17` asks for the verdict last.** Ruling 12 cannot work without changing it, so it is in 15801.
3. **At the close:** tell the owner that K's run replaces master's (ruling 6), and note in the register that QUAL-327's line numbers have moved and that S154 overtook QUAL-328's sentence on the role grant.

## Readiness

Final. Both reviewers approved draft 2, and rulings 26 to 35 are in. Parts A to D are planned in `.claude/plans/PLAN-s158.md`. Part E waits for the owner, and nothing waits for Part E.

## Revision history

- **Draft 1, 2026-12-24.** First version. All claims in QUAL-326 to 329 checked against `a1b947b0`.
- **Draft 2, 2026-12-24.** After the first review (Codex BLOCKED 1/8/2, Fable APPROVED-WITH-WARNINGS 0/6/10) and rulings 6 to 22:

| Finding | Taken in at |
|---|---|
| Codex 1, Fable 1: master must be in K | Part A, 1; criterion 2. The old assumption 2 is gone |
| Codex 2: which run | Part A, 2; criterion 1; "What the Guard promises" |
| Codex 3, Fable note 1: the verdict | Part A, 5; criterion 5 |
| Codex 4, Fable note 2: waivers | Part A, 6; criterion 6 |
| Codex 5, Fable 6: protected paths, renames, ignored files | Part A, 4; criterion 4 |
| Codex 6, Fable note 4: defaults | Part C: 38, not 48, and a reason per test; criterion 15 |
| Codex 7, Fable 4: the norm | Part C, repairs; criterion 17. "Settled" is gone |
| Codex 8, Fable 3: rules by name and value | Part B, schema; criteria 12 to 14 |
| Codex 9: sharper criteria | Criteria 7, 11 and 20 |
| Codex 10, Fable note 9: scan and demo fixtures | Part B; criteria 9 to 11 |
| Codex 11: claims beyond the evidence | Assumption 3; the demo row in the verdict table |
| Fable 2: overlapping demo rows | Part B: the copy without "on conflict"; the count is gone; criterion 10 |
| Fable 5: Part E | Whole lines, two groups, three questions. E6's "to any depth" was wrong: there are five kinds of unit |
| Fable note 3: the Guard's own text | Part A, 7 |
| Fable note 5: what the endpoint tests show | Part C, "What stays" |
| Fable note 6: ADR-012 | Part D: one's own approved month; the rejected month, now read in the code |
| Fable note 7: the demo header | Part B, "Left as it is" |
| Fable note 8: 33 files with routes | Part D |
| Fable note 10: rulings cited | Header |

No finding was left out or disputed.

- **Draft 2, corrected in place, 2026-12-24. Final.** After the second review (Codex 0/1/4 and Fable 0/1/4, both APPROVED-WITH-WARNINGS) and rulings 26 to 35:

| Finding | Taken in at |
|---|---|
| Codex W1: criterion 7 | Criterion 7 |
| Codex N1: three outcomes for master | Part A, 1; criterion 2 |
| Codex N2: the claim on demo data | Verdict table (ruling 35) |
| Codex N3, Fable note 4: the scan's answers | Part B, vulnerability step (ruling 34) |
| Codex N4: read each body | Part C; criterion 15 |
| Fable's warning: order and time | Part A, 7; criterion 3; Risks; "Rejected" (ruling 27) |
| Fable note 1: automatic names | Part B, schema; criterion 13 |
| Fable note 2: three lines from the head | Part A, 5; criterion 5 |
| Fable note 3: rulings cited | Header |

- **One addition, 2026-12-24,** from the plan's review: the Guard's record (rulings 36 and 37), in Part A, 7, and criterion 8.
