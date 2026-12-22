lens-model: claude-opus-5-6

I read `init.sql`, the CI workflow, both hooks, the compose files and the main tools, and read GitHub's run history. I ran no build, test or SQL. PostgreSQL behaviour below is read from the scripts, not executed.

### PLATFORM-1: Make the close guard check the CI run of the commit being closed
- **Priority:** P2
- **Kind:** risk
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** the enforcement layer that protects every invariant.
- **Why it matters, in plain words:** A sprint should not close unless its own final code passed CI. The guard asks a different question: was the last run on `master` red? In your workflow, `master` is pushed only after the close. So the guard reads the state from before the sprint, and only a person reading the evidence run catches a red final commit.
- **Concrete case:**
  - S150's final commit K was `bfd90fc4`. Its CI run was a `pull_request` run on `ci/s150-k`.
  - The guard lists only `--branch master --event push`. The newest such run before the close push was on pre-sprint code.
  - Had K's run been red, still running or never started, the guard would still have allowed the close.
  - It also allows a `timed_out` or `cancelled` master run, because only the literal `failure` blocks.
- **Where:** `.claude/hooks/sprint-close-guard.ps1:470-540` (CI-health gate); `docs/WORKFLOW.md:43`.
- **The change:**
  - Add a check that lists runs with `gh run list --commit <HEAD sha>` for the workflow "StatsTid CI".
  - Block unless the newest completed run is `success`. Name the case (red, running, none) in the message.
  - Keep the existing `ci-health` waiver and fail-open when `gh` is unavailable.
  - Treat `timed_out` and `startup_failure` as red in the master check.
  - Add harness cases for red, running, none and green.
- **Size:** S
- **Register status:** NEW. The recorded fail-open decision (FAIL-009, `ROADMAP.md` § Governance / docs) covers a guard that does not start, not one that checks the wrong commit.

### PLATFORM-2: Remove or rewrite the runbook's "recommended" backup-and-restore path
- **Priority:** P2
- **Kind:** defect
- **Severity:** HIGH. By the rubric's wording this is Critical ("followed as written, would corrupt data"). I rate it lower because the section is explicitly post-launch and no such database exists.
- **Invariant or trade-off touched:** auditability; domain correctness.
- **Why it matters, in plain words:** The runbook tells a future operator how to upgrade a database that holds real data. Followed as written, it wipes the database and then restores into one already filled with test users. Most of the real people would not come back, and the command would still look finished.
- **Concrete case:**
  1. `pg_dump` takes a full dump, then `down -v` deletes the volume.
  2. `up -d postgres` runs `init.sql`, which creates every table and inserts 19 seed users.
  3. `psql < backup.sql` runs without `ON_ERROR_STOP`. Every `CREATE TABLE` fails as "already exists".
  4. The `users` load hits the existing `admin01`. A failed `COPY` loads none of its rows, so every real user is missing.
  5. Tables with no seed rows, such as `events`, do load. The result is history without its people, and `psql` exits 0.
- **Where:** `docs/operations/legacy-db-upgrade-runbook.md:27-40`. Two other statements there are also false:
  - Option B says "each sprint's additions are documented below", but the table has no rows for several sprints with schema segments in `init.sql` (S59, S60, S68–S73, S79, S90, S146).
  - The S148 row says its new columns have no upgrade statement at all.
- **The change:**
  - Replace "Post-Launch Upgrade Path" with one true statement: no supported upgrade path exists, databases are reseeded, and a real migration tool is owed before go-live.
  - If a restore recipe is wanted, restore into an empty database, not one built by `init.sql`, with `-v ON_ERROR_STOP=1 --single-transaction`.
  - Link it to the tender item "backup with a tested restore" (VD 72).
- **Size:** S
- **Register status:** NEW. QUAL-012 covered only the line pointers in the same file.

### PLATFORM-3: Load the demo seed into a real database in CI
- **Priority:** P2
- **Kind:** test gap
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** shipping cadence; usability of the demo and the test panel.
- **Why it matters, in plain words:** The demo world is what you click through and what the test panel runs on. CI proves the demo file matches its generator, but never that the database accepts it. A schema change can break the demo while everything is green, and you find out on the other machine.
- **Concrete case:**
  - Someone adds a required column to `customary_days`, or narrows a CHECK that a demo row violates, and updates the init.sql seeds and product code.
  - `CommittedDemoSeedTests` compares text with text, so it passes. The DemoSeed test project has no database access.
  - The demo stack then fails while Postgres starts. The volume is left half-initialised, and the next start skips the init scripts.
- **Where:** `tests/StatsTid.Tests.DemoSeed/CommittedDemoSeedTests.cs:21-33`; `.github/workflows/ci.yml:181-188` (only `init.sql` is applied); `docker/docker-compose.demo.yml:23-26`.
- **The change:**
  - In `build-and-test`, after "Apply init.sql", create a second database on the same Postgres service.
  - Apply `init.sql` and then `99-demo-seed.sql`, both with `ON_ERROR_STOP=1`.
  - Assert the row counts against the file's own header. The file uses `ON CONFLICT DO NOTHING`, which hides skipped rows.
- **Size:** S
- **Register status:** NEW. QUAL-096 made CI run the DemoSeed tests, not the SQL.

### PLATFORM-4: Make the generated schema document show the rules the database enforces
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** architectural integrity. This is the schema document given to the Data Model agent.
- **Why it matters, in plain words:** `db-schema.md` says it is generated and that CI fails if it drifts. It leaves out many of the rules in the database, such as the allowed statuses of an approval period. An agent planning from it sees a free-text field, and CI says "in sync" even when those rules change.
- **Concrete case:**
  - `approval_periods.status` appears as `TEXT, not null, default 'DRAFT'`. The five allowed values appear nowhere, and `EMPLOYEE_APPROVED` is absent from the whole document.
  - Removing a value from `approval_periods_status_check` produces an identical document, so the check stays green.
  - `users_employment_window_check` and `reporting_lines_source_check` are also missing.
  - `idx_units_active_name` is printed cut off after `COALESCE(...)`, losing `lower(name)`, so the case-insensitive uniqueness rule is invisible.
- **Where:** `tools/generate_db_schema.py:119-148` (inline CHECKs dropped), `:151-171` (only `ADD COLUMN` is read), `:174-192` (the index pattern stops at the first closing bracket); `docker/postgres/init.sql:1301-1303`, `:439`.
- **The change:**
  - Render inline CHECKs.
  - Apply `ALTER TABLE … DROP/ADD CONSTRAINT` in file order, so the last definition wins.
  - Match brackets properly for index expressions.
  - A sturdier alternative is to generate from the live catalog in the CI job that already applies `init.sql`.
- **Size:** M
- **Register status:** NEW in the registers. The runbook's S136 row admits the `ALTER` constraint gap as a "known generator limitation"; the inline CHECKs and the cut-off index are recorded nowhere I found.

### PLATFORM-5: Block a close that leaves changed source files uncommitted
- **Priority:** P3
- **Kind:** risk
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** the enforcement layer.
- **Why it matters, in plain words:** The guard refuses a close when new files are not in git, so that "what passed locally is what is committed". It ignores edited files and does not look in `docker/`. The same mistake can happen with an edit instead of a new file.
- **Concrete case:** `src/…/X.cs` is edited and the local suite is green, but the close stages only `docs/`. Git reports ` M src/…/X.cs`. The guard keeps only `??` lines and allows the close. An untracked or edited file under `docker/postgres/` is not examined at all.
- **Where:** `.claude/hooks/sprint-close-guard.ps1`, the untracked-source gate (`git status --porcelain -- src tests tools frontend`, then the `'^\?\?'` filter).
- **The change:**
  - Add `docker` and `.github` to the paths.
  - Also block on any path with an unstaged change (second status column not blank).
  - The hook runs before a chained `git add`, so exempt paths the command itself stages, or require staging first.
  - Add harness cases.
- **Size:** S
- **Register status:** NEW. It extends FAIL-003.

### PLATFORM-6: Give `init.sql` one definition per rule and retire the upgrade blocks
- **Priority:** P3
- **Kind:** simplification
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** architectural integrity; shipping cadence.
- **Why it matters, in plain words:** Your standing decision is "reseed, don't migrate". The schema file still carries years of upgrade steps, so one rule can be written two or three times and only the last copy counts. Someone who edits the visible copy changes nothing.
- **Concrete case:**
  - `vacation_settlements_disposition_state` is defined at lines 3523, 4082 and 4220.
  - Adding a disposition only to the table definition at 3523 has no effect. On a fresh database the block at 4217 drops it and puts back the older list.
  - One such pair needed its own test to keep the copies equal (`PayrollExportRecordCheckTests`). I found no equivalent for the vacation constraints.
  - About 940 lines are `DO` blocks. No code under `src/` or `tools/` reads the 41 `schema_migrations` entries.
- **Where:** `docker/postgres/init.sql:3523`, `:4079-4082`, `:4217-4220`, `:4914` and `:5469-5471`; `tests/StatsTid.Tests.Regression/Migrations/**`.
- **The change:**
  - Fold every `ALTER` and guarded block into its `CREATE TABLE`, and correct the seed rows instead of updating them afterwards.
  - Prove equivalence by comparing `pg_dump --schema-only` and the seed rows before and after.
  - Delete the migration tests whose only subject is a removed block.
  - Do it together with PLATFORM-4, which it makes much simpler.
- **Size:** M
- **Register status:** NEW. QUAL-014 concerns the migration tests, not the duplicate definitions.

### PLATFORM-7: Let the database refuse overlapping dated rows
- **Priority:** P3
- **Kind:** design improvement
- **Severity:** MEDIUM `(unproven)`: I found no product path that writes an overlap. A concurrent-write or backdating test that produces two rows covering one day would prove it.
- **Invariant or trade-off touched:** domain correctness; auditability.
- **Why it matters, in plain words:** Pay looks up "the rule in force on this day" and assumes there is exactly one. Only application code keeps that true. If two rows ever covered the same day, the lookup would pick one without saying so.
- **Concrete case:**
  - The database accepts a closed local profile for 1 January to 1 July and an open one from 1 March, for the same institution and agreement. The only unique rule concerns open rows.
  - `InForceSql` then matches both for 1 April. It has no ordering, so which flex cap pay uses is undefined.
- **Where:** `docker/postgres/init.sql:852-903` (`local_agreement_profiles`, which also lacks the "one row per start date" index its sibling tables have); the same gap in `employee_profiles`, `user_agreement_codes`, `user_organisations`, `employee_hr_facts`, `entitlement_configs` and `wage_type_mappings`; `LocalAgreementProfileRepository.cs:92-95` ("Rows of one triple never overlap") and `:118-127`.
- **The change:**
  - Add `btree_gist` and one `EXCLUDE` constraint per dated table on its key and `daterange(effective_from, effective_to, '[)')`.
  - Cancelled zero-length rows are empty ranges, so they do not conflict.
  - Limit `employee_hr_facts` to `ACTIVE` rows.
  - Check that writers close the old row before inserting the new one.
- **Size:** M
- **Register status:** NEW. ADR-017 line 115 names this constraint as an option only for scheduled-future profiles.

### PLATFORM-8: Fix or remove the audit option of the projection backfill tool
- **Priority:** P3
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** auditability.
- **Why it matters, in plain words:** This is the command an operator would use to rebuild the audit view. Its audit option does nothing and reports success. The Backend does the real rebuild at start-up, so no data is lost, but the tool misleads whoever relies on it.
- **Concrete case:** `dotnet run --project tools/ProjectionBackfill -- --connection … --target audit_projection` registers no mappers. The service sees an empty list, skips the scan, prints `scanned=0, inserted=0` and exits 0. The 89 mapper registrations live in the Backend's `Program.cs`, which the tool does not reference.
- **Where:** `tools/ProjectionBackfill/Program.cs:19-22`, `:92-107`; `AuditProjectionBackfillService.cs:140-147`. Their "Sub-Sprint 1 has no mappers" comments are also out of date.
- **The change:** Remove `audit_projection` and `all` from the tool, and say that restarting the Backend rebuilds the audit view. If the option is kept, move the registrations into a shared method and exit non-zero when no mapper is registered.
- **Size:** S
- **Register status:** NEW

### PLATFORM-9: Run the test panel's no-Docker browser tests in CI
- **Priority:** P3
- **Kind:** test gap
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** the enforcement layer; shipping cadence.
- **Why it matters, in plain words:** Half of the panel's browser tests supply their own fake server and take about a minute and a half. They run only when someone remembers. A later change to login or the page header can break the panel and stay unnoticed until your next manual run.
- **Concrete case:** A change to the app header's height rule lets the panel strip cover the page. `ac1-strip.spec.ts` would fail, but CI only type-checks `e2e-testpanel/**`, so every job stays green.
- **Where:** `.github/workflows/ci.yml:309-330`; `frontend/scripts/run-panel-tests.mjs:13-24`; `frontend/e2e-testpanel/own-answers/`.
- **The change:** In `frontend-build`, or a small job of its own, install Chromium and run `npm run test:panel -- --own-answers-only`. Keep the demo-stack half on your other machine.
- **Size:** S
- **Register status:** NEW. S151's plan chose "no job is added" for that sprint; this is a follow-up, not a correction of it.

### PLATFORM-10: Correct the demo instructions that describe two fixed defects as current
- **Priority:** P3
- **Kind:** doc drift
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** usability; auditability of the demo data.
- **Why it matters, in plain words:** The launch guide tells the operator to ignore a failed check that was fixed long ago. If that check fails today, something is really wrong, and the guide says to treat it as green. The demo tool also says the "grant role" function is broken, and uses that to justify roles with no audit history.
- **Concrete case:**
  - The skill says to treat a lone `demo_users_off_org=1` as green because it is `demo_admin`. The verifier now excludes `demo_admin`, so a 1 means a wrongly placed demo user.
  - The grant endpoint now writes `'GRANTED'`, so the "every call 500s" claim is false.
- **Where:** `.claude/skills/launch-demo-system/SKILL.md`, "KNOWN-BENIGN verify exit 5"; `DemoVerifier.cs:122-138`; `AdminEndpoints.cs:3625-3639`; `tools/StatsTid.DemoSeed/README.md:138-144`; `SqlEmitter.cs:12`, `:140`, `:269`; `DemoGenerator.cs:354`; `DemoLoader.cs:250`.
- **The change:** Delete the "known-benign" paragraph and correct the grant-endpoint text in all five files. Regenerate the demo SQL and any golden file that contains the text. Separately, decide whether the demo should now grant roles through the API.
- **Size:** S
- **Register status:** KNOWN QUAL-087 for the README, but under-scoped: the claim is also in three source files and in the generated SQL. The launch-guide part is NEW.

### PLATFORM-11: Run the hook tests in CI, and give the routing guard some
- **Priority:** P3
- **Kind:** test gap
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** the enforcement layer.
- **Why it matters, in plain words:** The two guards enforce your governance rules. The close guard has a good test script, but running it is a habit, not a check. The routing guard has no tests, although it blocks agent launches when it fails.
- **Concrete case:** An edit to `model-routing-guard.ps1` drops `adjudicator` from `$ReviewRoles`. An adjudicator spawned with `model: opus` then reaches the "unrecognised role" branch and is allowed, below the review floor. No test fails.
- **Where:** `.claude/hooks/model-routing-guard.ps1:66-72`, last lines; `.claude/hooks/test-sprint-close-guard.ps1`; `docs/WORKFLOW.md:49`; no reference to either in `.github/`.
- **The change:**
  - Add a table-driven `test-model-routing-guard.ps1` with one row per role and model, plus the reviewer-brief signature.
  - Run both scripts in a small `windows-latest` job, only when `.claude/hooks/**` changes.
  - First check that the close-guard harness runs on a clean checkout, since it writes files under `.claude/reviews`.
- **Size:** S
- **Register status:** NEW

slice-summary: 11 suggestions (P1 0, P2 4, P3 7); the one thing to do first: Make the close guard check the CI run of the commit being closed
