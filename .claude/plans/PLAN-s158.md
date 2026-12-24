# PLAN: Sprint 158, checks that prove what they claim

*Draft 1, 2026-12-24, by the `planner` (Opus 5.6). It carries out `.claude/plans/s158/refinement/REFINEMENT-s158-r2.md` ("REF", final) with rulings 1 to 35 in `.claude/plans/s158/rulings/orchestrator.md`. Rulings win over REF. Criterion numbers and short names are REF's. Nothing was built or run for this plan; "(unproven)" marks what only a run can settle.*

| | |
|---|---|
| **Status** | Draft 1, for Step 0b |
| **Base commit** | `351438dd`, S157's close. Also the Step 7a base. Work continues on `s158-w0` (`13d0aa20` or later; no code differs) |
| **Orchestrator model** | Opus 5.6 seat, never switched. Drafts: `planner`. Review and rulings on Fable 5.2, the floor. `data-model`, `test-qa` and `constraint-validator` on Sonnet. External lens: Codex |
| **Owner's answers awaited** | The question on vacation first (15610, 15706). Then REF's three questions, one at a time (15806). Nothing waits for them |
| **Size** | 6 tasks: 3 M, 1 S to M, 2 S. No product behaviour, table, route or event changes |
| **CI** | One trial run, one run on K, and the close push |

## Plain-language summary

After S158, four things hold that do not hold today:

- **A sprint can only close on a version that was tested.** The close check asks about the closing version itself, not about the previous sprint's.
- **CI notices more.** It loads the demo data into a real database, and a security scan that breaks no longer looks like a scan that found nothing.
- **The tests that are left can fail.** 38 that could not are deleted.
- **The documents say what the code does.** Above all: access to one organisation does not give access to those below it.

**The special thing about this sprint:** it changes the check that decides whether it may close. "The first close under the new Guard" says how that is kept safe.

## Rules for the build

1. Every task works in its own worktree from `s158-w0`, 15801 too. The brief names the sha, and the agent checks it first.
2. **Red first.** Each new or changed check is seen failing before it counts, and the report quotes the failure. Nobody commits a deliberate error, except on the trial branch.
3. Whoever deletes a test reads its body first and says so (ruling 33).
4. A file has one owner at a time. The Orchestrator alone writes in `docs/`, `.claude/` and `.github/`.
5. All worktrees are gone before the close. The Guard checks that.

## Tasks

| Task, owner | Files | What is built | Criteria | Waits for | Size |
|---|---|---|---|---|---|
| **15801** Orchestrator | `.claude/hooks/sprint-close-guard.ps1`, `.claude/hooks/test-sprint-close-guard.ps1`, `.claude/agents/reviewer.md:17`, `docs/WORKFLOW.md:38, 42, 43, 45` | REF Part A | 1 to 8 | – | M |
| **15802** Orchestrator | `.github/workflows/ci.yml` | REF Part B: the demo step in part 1 of the regression tests, and the scan step | 9 to 11 | – | S |
| **15803** `data-model` (extended into `tools/` and one comment in `init.sql`, cross-domain authorized) | `tools/generate_db_schema.py`, `docker/postgres/init.sql:2314` (comment only). The Orchestrator generates and commits `docs/generated/db-schema.md` at the merge | REF Part B: the Generator, with a `--selftest` like the other tools have | 12 to 14 | – | M |
| **15804** `test-qa` (extended into `frontend/e2e/lazy-routes.spec.ts`, cross-domain authorized) | That file and the fourteen below | REF Part C | 15 to 19 | – | S to M |
| **15805** Orchestrator | ADR-002, 003, 007, 008, 009, 012, 016; `docs/knowledge-base/INDEX.md`, `docs/ARCHITECTURE.md`, `docs/SECURITY.md`; the comments in `ApprovalPeriod.cs` and `ApprovalResponses.cs` | REF Part D | 20 to 22 | – | M |
| **15806** Orchestrator | `SYSTEM_TARGET.md` | REF Part E, only the lines the owner says yes to | 23 | The owner | S |
| **15610, 15706** | As in `PLAN-s157.md` | Join only if the owner answers before W2 ends. Else DEFERRED in the ledger | – | The owner | S, M |
| **15807 to 15809** | Reserved for what the reviews find | | | | |

**15804's files.** `Regression/PhaseE/`: `AuditProjectionCutoverTests`, `AuditProjectionFamilyCutoverTests`, `AuditProjectionCatalogCloseTests`, `AuditProjectionCrossProcessTests`. `Regression/`: `OkVersionRuntimeRegressionTests`, `RegressionTests`, `Admin/RoleAssignmentGrantRevokeEndpointTests`. `Unit/`: `Sprint4ModelTests`, `Sprint5ModelTests`, `Sprint7ApprovalTests`, `Sprint11Tests`, `Sprint13BalanceTests`, `Sprint14PositionOverrideTests`, `Security/Sprint6SecurityTests`.

**Why one agent for 15804.** `test-qa` owns `tests/**`, and `frontend/**` belongs to `ux`. The browser test needs a few lines and two labels, and it is a test. A second agent would cost more than the edit. The scope is widened by that one file, and nothing else in `frontend/`.

**Knowledge-base entries for the briefs:** 15803: FAIL-003. 15804: PAT-019 (a rollback test must go through the real route), ADR-026, ADR-035, FAIL-003. 15801: FAIL-003, FAIL-009.

### What a builder must know

**15801**
- **Leave the start of the Guard alone.** The code above `# --- Resolve artifact paths` decides which commands the Guard cares about. Only comments change there.
- **The head, in one move.** Right after a review file is read, `$content` is cut to the lines before the first blank line. Then verdict, model and commit all come from the head, and the block that Harness case T26 pins is not touched.
- **Order:** review files, CI-pending, source files, worktrees, ledger. Then the remote. Then GitHub.
- **A time limit that works.** On this machine `gh` is a `.cmd` file. It is started through `cmd.exe`, with output to temporary files, and at the limit the whole process tree is ended (`taskkill /T`), or the real program lives on. `GIT_TERMINAL_PROMPT=0` does not stop the Git credential manager from opening a window, so `GCM_INTERACTIVE=never` is set as well.
- **A last line on success:** K's id, the run's number and result, master's tip. If that line is missing, the Guard did not finish.
- **Which waiver covers what:** `ci-health` covers K's run and master; `source` changed files; `untracked` new files; `verdict` the verdict.
- **Harness seams:** prepared text for GitHub's answer, the remote's answer and git's file list, and a prepared slow answer. Honoured for S99 only, like today's. The expected number of cases in the last lines (37 today) is raised.
- **`reviewer.md`:** the model stays the first line, then verdict, then commit. The order within the head does not matter to the Guard.

**15802**
- The demo step takes host, port and user from `PG*` variables. Then the very same text runs locally on port 55660.
- The scan step counts lines with `.csproj` in `StatsTid.sln`, and answers by "The given project". A project *with* a finding may be worded differently. **First** make a real case in a throwaway worktree: add a package version with a known High finding, run the scan, and keep text and exit status in `evidence/`. Do the same with a package source that does not answer. If either cannot be made locally, the sentence is read in the tool's source, and the log says so.
- GitHub runs a step with `bash -e`. The local trials do too.

**15803**
- Python is the one that comes with pgAdmin; there is no other.
- The agent leaves `docs/` alone and gives the generated text in its report.
- At the merge the Orchestrator adds `python tools/generate_db_schema.py --selftest` to the `docs-consistency` job. Cost: about a second.

**15805**
- `ApprovalResponses.cs` has `///` comments too. If they reach `docs/api/openapi.json`, that file is generated again in the same commit.

## Order of work

| Wave | Side by side | Ends with |
|---|---|---|
| **W1** | Orchestrator: 15801, then 15802. `data-model`: 15803. `test-qa`: 15804 | Each merged after its review. 15801 is merged as soon as it is reviewed, so that it can be rehearsed |
| **W2** | Orchestrator: 15805, and 15806 if answered | Merged |
| **W3** | – | The trial run and the rehearsal |
| **W4** | – | K, its run, Step 7a, the close |

No task needs another's code. 15801, 15802 and 15805 follow each other only because one pair of hands does them. Builds share one lock. Only 15804 builds much.

**CI, as few runs as possible.** A full run takes about 24.5 minutes.

| Run | Content | Expected |
|---|---|---|
| **Trial**, `ci/s158-try` | Everything merged, plus one deliberate error: an ordinary address misspelled in `lazy-routes.spec.ts`. The browser tests cannot run on this machine | **One red job, the browser tests, on that address.** All else green, the demo step and the scan step with their real output. It is also K's dress rehearsal |
| **K**, `ci/s158-k` | The final version | All green |
| **The close push** to master | The close commit | Green. No Guard looks at this run until S159's, so the Orchestrator reads it |

The demo step and the scan step are *not* made red in CI. Both run locally as the same text, against PostgreSQL 16 and prepared output, and that is enough. A red scan step would also stop the job before its tests. `docs/sprints/SPRINT-158.md` must exist before the trial, or the documentation job is red.

## Deliberate errors

One at a time. Each must be caught by what is named, with a fitting message.

| # | Task | The error | Caught by | Criterion |
|---|---|---|---|---|
| M1 | 15801 | All new Harness cases against the **old** Guard, other gates green | They are allowed there, except protections that existed | 7 |
| M2 | 15801 | Finished runs are picked out before the newest is chosen | Older green beside newer running | 1 |
| M3 | 15801 | The workflow's name is not checked | Green from another workflow | 1 |
| M4 | 15801 | A git failure on "is master in K" counts as "could not ask" | The unknown tip | 2 |
| M5 | 15801 | The network questions are moved first | A changed file with an unreachable network | 3 |
| M6 | 15801 | The whole file is read, not the head | The quoted BLOCKED, and the model further down | 5 |
| M7 | 15801 | The waiver for new files covers changed ones; an empty waiver counts | Criterion 6's cases | 6 |
| M8 | 15802 | An overlapping `employee_hr_facts` row; a broken CHECK; a repeated user; one `ON CONFLICT` spelled differently | The demo step, four times | 10 |
| M9 | 15802 | The six prepared scan outputs | The scan step | 11 |
| M10 | 15803 | A column's rule is not removed by its automatic name; the key of `wage_type_mappings` shows twice; an unreadable rule is skipped | `--selftest`, first run against the old Generator | 12, 13 |
| M11 | 15804 | In `AdminEndpoints.cs` (`:3767-3775`, `:3936-3947`): wrong organisation, then wrong actor, in grant and in revoke | The two endpoint tests, four times | 16 |
| M12 | 15804 | In `NormCheckRule.cs`: divisor 366; result rounded to two decimals | The norm test | 17 |
| M13 | 15804 | The misspelled address | The trial run | 18 |

## The criteria, and who meets them

| Criterion | Task | How it is shown |
|---|---|---|
| 1 to 6 | 15801 | Harness, M2 to M7 |
| 7 | 15801 | M1, as a table in the report |
| 8 | 15801 | The close itself; first the rehearsal |
| 9 | 15802 | The trial's log, with the seconds |
| 10, 11 | 15802 | M8, M9 |
| 12, 13 | 15803 | `--selftest`; three lines read in the document; `check_docs.py` |
| 14 | 15803 | One comparison with a real database |
| 15 | 15804 | The diff: 38 gone, ten kept. The report's word on each body |
| 16, 17 | 15804 | M11, M12 |
| 18 | 15804 | M13 |
| 19 | 15804 | The reviewer |
| 20, 21 | 15805 | A search, recorded; the reviewer against the code |
| 22 | 15805 | `check_docs.py`, on K |
| 23 | 15806 | The diff against the owner's answer |

## The private database

PostgreSQL 16 is installed. 15802, 15803 and M11 share one throwaway cluster. **Never port 5432.**

1. The Orchestrator makes it in the session's scratchpad: `initdb -U statstid -E UTF8 --locale=C --auth=trust`, then `pg_ctl` with port **55660**, listening on 127.0.0.1 only. `PGCLIENTENCODING=UTF8`, or the Danish letters break on Windows.
2. One database per use: `demo_ok`, `demo_overlap`, `demo_check`, `demo_repeat`, `demo_left` for M8; `schema_cmp` for criterion 14. All but `schema_cmp` are dropped after their trial.
3. **Criterion 14:** init.sql is loaded into `schema_cmp`, and `pg_constraint` is compared with the document: all names, and for rules with a list of allowed values the values too.
4. M11 runs the two endpoint tests through the local connection patch used in S157. The patch is in the brief and is never committed. The class is first run without an error, so that it is known to be green there.
5. The cluster is stopped and its folder deleted before the trial run. Each test class leaves about 14 MB behind, so work stops if the disk falls below 20 GB free.

## The first close under the new Guard

### When does a changed Guard start to count?

**At once, when the file changes in the main checkout.** The hook starts PowerShell on that file for every shell command, also for those of the agents in worktrees. A change in a worktree counts for nobody until it is merged. `.claude/settings.json` is not changed at all (ruling 27). `.claude/agents/reviewer.md` may be read only when a session starts (unproven), so the Step 7a brief says itself what the head must look like.

### How is a broken Guard kept from stopping the work?

| Fault | What happens | Protection |
|---|---|---|
| It does not parse, or crashes | PowerShell ends with 1. The command goes through, with a message | Checked with PowerShell's parser and the Harness before the merge. At a close, the last line is missing |
| It blocks ordinary commands | All shell work stops, for the agents too | The code that decides this is not touched, and the diff is checked for it. New Harness cases: a plain command, and a plain commit, pass without a word |
| It hangs | Up to 60 seconds, only at a close | The two limits |

**The way back.** The hook sees only shell commands, not the tools that edit files. So the old Guard, kept as a copy in the scratchpad, can always be written back without a shell.

### What must be true for S158 to close

| Of | It must hold |
|---|---|
| **K** | It is the version we stand on, with nothing committed after it. Pushed as pull request `ci/s158-k`, and its newest "StatsTid CI" run is finished and green. No changed or new file under the protected folders. That includes the Guard, `docs/generated` and `docs/api`, so all of these are in K |
| **The two review files** | In the head, before the first blank line: one allowed verdict and K's id; in the reviewer's file also `claude-fable-5-2`. The reviewer cannot write files, so the Orchestrator writes them and checks the head |
| **Master** | The remote's master is contained in K. It is `351438dd` today, so nobody pushes master before the close |
| **The rest** | Every task has a disposition, 15610 and 15706 too. No worktree is left |

### The rehearsal

The Guard is run by hand with a prepared close command **read from a file**, since the text itself would set off the live Guard. `STATSTID_TELEMETRY_SUPPRESS=1` keeps the rehearsal out of the log. It asks the real GitHub and the real remote.

1. **On the trial version,** in its worktree, with rehearsal review files and waivers for worktree and ledger that exist only there: before the push it must say *missing*, during the run *running*, afterwards *red*.
2. **On K,** when everything is in place: it must pass, and the last line must name the right run and master. Only then is the close made.

### If the new Guard is wrong at that moment

| What we see | What we do |
|---|---|
| **It blocks, and the facts are in order** | Prove the fact by hand (`gh run list --commit`, `git ls-remote`, `git merge-base --is-ancestor`, `git status`). Write the *narrow* waiver for that gate, with the proof and the fault in it. Close, tell the owner, register the fault for S159. Never the waiver for all gates |
| **It would let a bad close through** | We do not close. This is what the sprint promises. Repair, new K, both lenses on the change, new run |
| **It says "could not ask", or the last line is missing** | The close would be allowed, but nothing is proven. Check the two facts by hand and record them **before master is pushed**; the close commit is still only local |

After K the Guard is not edited. That is a changed source file, and the Guard would rightly block it.

## Reviews

| Task | `constraint-validator` | Fable at 5a | Codex at 5a | What to look at |
|---|---|---|---|---|
| **15801** | – | Yes | Yes | Every way through each gate. The start of the Guard is unchanged. The order |
| **15802** | – | Yes | With 15801 | Can any failure end green? |
| **15803** | Yes | Yes | 7a | One rule per name; what it cannot read stops it |
| **15804** | Yes | Yes | 7a | The deleted bodies, not the names |
| **15805** | – | Yes | 7a | Each new sentence against the code |

The Orchestrator both writes and tests 15801, which is why both lenses read it before the merge. Both lenses at 7a, on K.

## At the close

**The owner is told, not asked:**
- The close check now asks about K's own run instead of master's, and it is stricter: a missing run blocks (rulings 6 and 7).
- If GitHub cannot be reached, a close is still allowed, with a note.
- CI is slower by the demo step's measured seconds.
- 38 tests are gone, so the count falls. None of them could fail because of the product.
- What a yearly norm should be is still not decided (QUAL-334). The test only records today's formula.
- Whether any waiver was used, and why.

**The Orchestrator records:** QUAL-326 to 329 in the register, with the two notes on QUAL-327's line numbers and QUAL-328's role grant. QUAL-329 stays open for the lines the owner has not answered. QUALITY, the sprint INDEX, `SPRINT-158.md` and the model-routing row.

## What is cut first

1. 15803, the schema document. QUAL-327 then stays open for that part.
2. In 15804, the deletions of tests that only read back what they set.

15801, 15802, the audit checks in 15804, and 15805 stay.

## Risks, dearest first

1. **The Guard is wrong at the close.** The rehearsal on real answers, and the table above.
2. **K has to be made again** because of a Step 7a finding. The trial run is the dress rehearsal, and 5a has read everything before.
3. **The stripped demo file does not load** (unproven). It is tried locally on the first day of 15802.
4. **The Generator meets a rule it cannot read.** It stops and says which. If the list grows, it is cut.
5. **The scan's wording changes** with a new version of the tool. The step then goes red, which is the safe way to fail.

## Revision history

- **Draft 1, 2026-12-24.** First version, from REF (final) and rulings 1 to 35.
