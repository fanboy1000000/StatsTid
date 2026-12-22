reviewed-by-model: claude-fable-5-2

Slice 9, PLATFORM. Read-only static review: nothing was built, run or applied, so every case below is derived from the code and DDL as written. I read the three workflows, both compose files, the hooks and settings, `check_docs.py`, `generate_db_schema.py` and `check_openapi_sync.py` in full. `init.sql` was read in full for lines 1–1250 and by DDL outline plus targeted sections after that. The demo-seed tool, `check_endpoint_contracts.py`, `check_openapi_convention.py` and `check_design_sync.py` were only skimmed or not opened.

### PLATFORM-1: Make role-assignment uniqueness match "revoked rows stay"
- **Priority:** P2
- **Kind:** defect
- **Severity:** HIGH (authorisation surface; Confirmed from the DDL and the endpoint, not executed)
- **Invariant or trade-off touched:** Security & access control; Auditability
- **Why it matters, in plain words:** A role that was revoked can never be given back to the same person on the same organisation; the attempt ends in a server error. The same table also lets a person hold the same global role twice, so revoking one row leaves them a global admin. Both come from one uniqueness rule that does not fit how the table is used.
- **Concrete case:**
  - **Re-grant:** grant `LOCAL_HR` on `STY02` to X, then revoke it. The revoke only sets `is_active = FALSE`, so the row stays. Granting again inserts the same `(user_id, role_id, org_id)` and violates the table-wide UNIQUE. The grant's `catch { Rollback; throw; }` has no 23505 arm and `Program.cs` has no exception mapping, so the answer is 500, permanently.
  - **Duplicate global rows:** global rows have `org_id` NULL, and PostgreSQL treats NULLs as distinct in a UNIQUE. Two grants of `GLOBAL_ADMIN` to one user both succeed. For the same reason the seed's `ON CONFLICT DO NOTHING` never fires for the two `GLOBAL_ADMIN` rows, so every re-application of `init.sql` (which the migration tests do twice) adds two more.
- **Where:** `docker/postgres/init.sql:769` (the UNIQUE), `:1220-1221` (the seed rows); `src/Backend/StatsTid.Backend.Api/Endpoints/AdminEndpoints.cs:3608-3620` (insert, no prior check), `:3677-3681` (rethrow), `:3790-3791` (revoke keeps the row).
- **The change:**
  - Replace the table UNIQUE with a partial unique index: `(user_id, role_id, COALESCE(org_id, '')) WHERE is_active`.
  - Give the seed insert a matching conflict target.
  - Map 23505 on the grant to 409.
  - Pin three facts: re-grant after revoke answers 201; a second identical global grant answers 409; `init.sql` applied twice leaves one `GLOBAL_ADMIN` row per admin.
- **Size:** S
- **Register status:** KNOWN-BUT-CHANGED QUAL-280. Its 2026-11-26 note lists "a re-grant after a revoke" as an unproven race. It is a deterministic sequence, not a race, and the NULL-distinct duplicate is not in the row at all. It deserves its own row.

### PLATFORM-2: Let the database refuse overlapping or inverted dated rows
- **Priority:** P2
- **Kind:** design improvement
- **Severity:** HIGH as a missing backstop on pay inputs (the schema admits the state; no live instance shown)
- **Invariant or trade-off touched:** Domain correctness (dated reads feeding payroll); Auditability
- **Why it matters, in plain words:** "Which agreement, profile, organisation or quota applied on 14 March?" must have exactly one answer, because payroll reads it by date. The database only guarantees one open row and no two rows starting the same day. Two closed rows covering the same day, or a row that ends before it starts, are accepted. Every writer, seed, backfill block and the demo SQL is trusted to get this right.
- **Concrete case:** In `user_agreement_codes`, insert `[2024-01-01, 2025-01-01) = HK` and `[2024-06-01, 2024-09-01) = AC` for one user. Both unique indexes pass. A dated lookup for 2024-07-01 now has two matches and the result depends on row order. Separately, `effective_to = effective_from - 1` is accepted on every dated table except `customary_days`, the only one with a range CHECK (`init.sql:959`).
- **Where:**
  - `docker/postgres/init.sql:141-162` (`wage_type_mappings`)
  - `:494-515` (`employee_profiles`)
  - `:617-636` (`user_agreement_codes`)
  - `:673-686` (`user_organisations`)
  - `:985-1003` (`employee_hr_facts`)
  - `:1816-1821` (`entitlement_configs`)
  - `:2670-2676` (`role_config_overrides`)
  - `:3107-3114` (`employee_entitlement_eligibility`)
  - `local_agreement_profiles` (`:852-904`)
  - The file contains no `EXCLUDE` constraint anywhere.
- **The change:**
  - Add `CREATE EXTENSION btree_gist`.
  - Per dated table, add `CHECK (effective_to IS NULL OR effective_to > effective_from)` and `EXCLUDE USING gist (<natural key> WITH =, daterange(effective_from, effective_to, '[)') WITH &&)`.
  - Make the exclusion `DEFERRABLE INITIALLY DEFERRED` where the close-and-open write order needs it, and limit it to `status = 'ACTIVE'` on `employee_hr_facts`.
  - Start with the two tables payroll reads by date (`user_agreement_codes`, `employee_profiles`).
- **Size:** M
- **Register status:** NEW

### PLATFORM-3: Stop product code riding unreviewed in the close commit
- **Priority:** P2
- **Kind:** risk (governance gap)
- **Severity:** MEDIUM (misleads: "reviewed at HEAD" reads as "the closed sprint was reviewed")
- **Invariant or trade-off touched:** Enforcement layer (the Step 7a contract)
- **Why it matters, in plain words:** The close guard proves both reviews looked at the commit just before the close. It does not look at what the close commit itself contains. Since the records are meant to go into that commit, anything else staged goes in with them, reviewed by nobody.
- **Concrete case:** Both artifacts carry `reviewed-against-commit: <HEAD>`. Edit `src/.../PayrollExportService.cs` or `docker/postgres/init.sql`, then run `git add -A && git commit -m "S152 sprint close"`. Every gate passes. The only gate that looks at the working tree lists untracked (`??`) files under `src tests tools frontend`; modified or staged files are never read, and `docker/` and `.github/` are not among its roots.
- **Where:** `.claude/hooks/sprint-close-guard.ps1:382-425` (staleness against HEAD only), `:584-586` (untracked gate); the harness has no case for it (`.claude/hooks/test-sprint-close-guard.ps1`, T13–T14).
- **The change:**
  - Add a gate that reads `git diff --cached --name-only` (plus `git diff --name-only` when the command uses `-a`) and blocks if any path falls under `src/`, `tests/`, `tools/`, `frontend/`, `docker/` or `.github/`.
  - Give it its own narrow waiver file, like the others.
  - Add `docker` and `.github` to the untracked gate's roots.
  - Add harness cases with an S99 seam.
- **Size:** S
- **Register status:** NEW

### PLATFORM-4: Apply the committed demo seed to the real schema in CI
- **Priority:** P2
- **Kind:** test gap
- **Severity:** MEDIUM (a green pipeline that says nothing about the demo stack)
- **Invariant or trade-off touched:** Enforcement layer; Shipping cadence
- **Why it matters, in plain words:** The demo dataset is the stack the owner tests by hand on the other machine. CI checks that the committed SQL equals what the generator produces, but never runs it against the schema. A schema change can therefore break the demo stack while every job stays green.
- **Concrete case:** Add a NOT NULL column without a default to `customary_days` or `users`, or tighten a CHECK, in `init.sql`. The emitter's hard-coded column lists are unchanged, so `CommittedDemoSeedTests` still passes, as do unit, regression and smoke. `docker compose -f docker-compose.yml -f docker-compose.demo.yml up` then fails inside the Postgres init on `zz-demo-seed.sql`.
- **Where:** `tests/StatsTid.Tests.DemoSeed/CommittedDemoSeedTests.cs:21-31` (text equality only); `tools/StatsTid.DemoSeed/Generation/SqlEmitter.cs:61-236` (eight inserts with fixed column lists); `docker/docker-compose.demo.yml:2-3` ("NEVER referenced by CI"); `.github/workflows/ci.yml:181-188` (applies `init.sql` only).
- **The change:** In `build-and-test`, after the `init.sql` step, create a second database on the same service (`createdb statstid_demo`) and apply `init.sql` then `99-demo-seed.sql` with `ON_ERROR_STOP=1`. A separate database keeps the :5432-coupled regression classes' seed counts intact. It adds seconds.
- **Size:** S
- **Register status:** NEW (QUAL-096 covered running the DemoSeed tests, not applying the SQL)

### PLATFORM-5: Make the generated schema doc show the constraints the database enforces
- **Priority:** P2
- **Kind:** doc drift
- **Severity:** MEDIUM (misinforms a reader; the doc is routed to the Data Model Agent as truth)
- **Invariant or trade-off touched:** Architectural integrity (single schema source); Enforcement layer (the sync gate passes on an incomplete doc)
- **Why it matters, in plain words:** `db-schema.md` is labelled generated and CI-checked, so readers trust it. It leaves out every column-level CHECK, seven constraints added by `ALTER`, and mangles some defaults. Someone designing a change from it does not see the allowed status values or the employment-window rule.
- **Concrete case:**
  - `approval_periods.status` is listed as `TEXT, default 'DRAFT'` with no vocabulary. The real rule includes `EMPLOYEE_APPROVED` (`init.sql:1301-1303`).
  - `organizations.org_type` shows no `('MAO','ORGANISATION')` rule.
  - `users_employment_window_check`, `approval_periods_approval_method_check`, `reporting_lines_source_check`, `wage_type_mappings_pkey`, `local_agreement_profile_audit_action_check`, `wage_type_mapping_audit_action_check_v2` and `approval_periods_status_check` appear nowhere in the doc.
  - The Default cell for `customary_days.status` reads `'ACTIVE' CONSTRAINT customary_days_status_check` (`db-schema.md:561`; same at `:608`).
  - `init.sql` itself notes the generator's limit and works around it by keeping a second copy of long CHECKs in the CREATE body (the comment above `:5443`).
- **Where:** `tools/generate_db_schema.py:119-148` (`parse_column` drops CHECKs; the default regex at `:144` does not stop at `CONSTRAINT`), `:151-169` (only `ADD COLUMN` is read from ALTERs); `docs/generated/db-schema.md:187, :561, :608`.
- **The change:**
  - Render a column's CHECK in a "Check" cell.
  - Stop the default at `CONSTRAINT`.
  - Collect `ALTER TABLE … ADD CONSTRAINT`, taking the last definition per name and honouring `DROP CONSTRAINT`.
  - Collect `ALTER COLUMN … SET NOT NULL` and `SET DEFAULT`.
  - Add a small self-test fixture for the generator.
  - Afterwards the duplicated CREATE-body copies can go (see PLATFORM-9).
- **Size:** S–M
- **Register status:** NEW

### PLATFORM-6: Have the close guard check the CI run of the commit being closed
- **Priority:** P2
- **Kind:** design improvement
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Enforcement layer
- **Why it matters, in plain words:** The guard's CI check asks whether the last push to master was red. That run belongs to the previous sprint. The run that proves this sprint is the evidence run on the close candidate, and today it is read and recorded by hand.
- **Concrete case:**
  - The candidate's evidence run (a pull-request run on `ci/sN-k`) is red, while the previous sprint's master push is green. `gh run list --branch master --event push` returns `success` and the close is allowed.
  - The second-consecutive-pending gate matches only the literal `CI-pending`. S151's line currently reads "Pending: the first CI run on S151's work." (`docs/sprints/SPRINT-151.md:16`), which the pattern does not match.
- **Where:** `.claude/hooks/sprint-close-guard.ps1:456-466` (master push runs only), `:520-529` (literal match).
- **The change:**
  - Add `gh run list --commit <HEAD sha> --json status,conclusion,event`. Require at least one completed `success` run for that sha and block on `failure`.
  - Keep fail-open on gh or network errors, and keep the existing waiver.
  - Leave the master check as a second signal.
  - Widen the pending match to `(?i)\bpending\b` on the Test Verified line.
- **Size:** S
- **Register status:** NEW

### PLATFORM-7: A `BLOCKED` or `REFUSED` verdict should not satisfy the close gate
- **Priority:** P3
- **Kind:** design improvement
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Enforcement layer
- **Why it matters, in plain words:** The guard checks that a review exists, is fresh and ran on the right model, but not what it concluded. A sprint cannot close on a cheap review, yet it can close on one that said BLOCKED. Authority staying with the Orchestrator is a stated choice; the point is that overriding a BLOCKED verdict should leave a visible record.
- **Concrete case:** `SPRINT-N-step7a-reviewer.md` holds `verdict: BLOCKED`, the floor model line, and `reviewed-against-commit: <HEAD>`. The guard exits 0. Its own message says "Any non-empty verdict value satisfies the gate".
- **Where:** `.claude/hooks/sprint-close-guard.ps1:314-323`; harness T2 covers only a missing verdict.
- **The change:** Block when either verdict starts with `BLOCKED` or `REFUSED`, unless a `SPRINT-N-verdict-override.md` exists with the owner's reason. Add two harness cases.
- **Size:** S
- **Register status:** NEW

### PLATFORM-8: Run the guard's local gates before its network call
- **Priority:** P3
- **Kind:** risk
- **Severity:** LOW–MEDIUM
- **Invariant or trade-off touched:** Enforcement layer
- **Why it matters, in plain words:** The guard is fail-open by owner ruling (2026-11-26); this does not reopen that. But the one step that can hang, the GitHub query, runs before three purely local gates. If it hangs past the 60-second hook timeout, those gates never run and nothing says so.
- **Concrete case:** `gh run list` stalls on a slow network. The hook is killed at 60 s and the commit proceeds without the untracked-source, worktree and task-ledger gates having run. The file's own comment at `:82-83` states that a timed-out hook fails open.
- **Where:** `.claude/hooks/sprint-close-guard.ps1:456` (gh, unbounded) ahead of `:572-796`; `.claude/settings.json` (`"timeout": 60`, no `onFailure`).
- **The change:** Move the CI-health block to the end of the script, or run `gh` as a job with a 20-second wait and treat a timeout as the existing "could not run; allowing" path.
- **Size:** S
- **Register status:** NEW (the fail-open ruling is known; the ordering is not recorded)

### PLATFORM-9: Split `init.sql` into schema, reference data and dev seed, and squash the legacy blocks
- **Priority:** P3
- **Kind:** simplification
- **Severity:** MEDIUM (blocks or misleads future changes)
- **Invariant or trade-off touched:** Architectural integrity; Shipping cadence
- **Why it matters, in plain words:** One 5,512-line file is the schema, a migration history (68 `DO` blocks, about 40 `ADD CONSTRAINT` re-statements), reference data and 19 test users at once. The owner's standing rule is "reseed, don't migrate", so the migration half is paid for on every schema change without being a real upgrade path. The file itself says a pre-S137 database cannot apply it (`:543-546`).
- **Concrete case:**
  - **Dev seed in a re-appliable file:** re-applying it to a database where an admin moved `mgr01` to another unit runs the unconditional `UPDATE users SET unit_id = …` at `:1194-1195`. It moves four people back with no event or audit row.
  - **Two copies of one rule:** the 30-line `payroll_export_records_balances_paired` CHECK exists at `:4911-4944` and again at `:5468-5500`. Edit only the first and the doc shows the new rule while the database enforces the old one, because the ALTER copy is applied last.
- **Where:** `docker/postgres/init.sql` throughout; `docs/operations/legacy-db-upgrade-runbook.md:12-21` (wipe-and-bootstrap is the recommended path).
- **The change:** A short owner ruling plus a mechanical task.
  - `01-schema.sql`: final-shape CREATEs only, each constraint stated once.
  - `02-reference-data.sql`: roles, rule versions, wage types, holidays, default configs.
  - `03-dev-seed.sql`: organisations, users, units, role rows; mounted only by the dev compose file.
  - Retire the legacy blocks and their pasted-SQL migration tests under the reseed ruling.
  - Record in an ADR that a real migration tool is owed work before production.
  - Do PLATFORM-5 first so the doc survives the squash.
- **Size:** L
- **Register status:** NEW as a whole. It touches the known stale-reference family (QUAL-090/272) and the pasted-migration-test finding without duplicating them.

### PLATFORM-10: Make the shortcut check read the row's status
- **Priority:** P3
- **Kind:** design improvement
- **Severity:** LOW–MEDIUM (misinforms: a live limit sits behind a FIXED row)
- **Invariant or trade-off touched:** Enforcement layer (PAT-032)
- **Why it matters, in plain words:** A `shortcut(<id>)` comment marks a limit accepted on purpose, backed by a register row. The check only asks whether the row exists. A row marked FIXED can still back live shortcuts, so anyone triaging open rows never sees those limits.
- **Concrete case:** `shortcut(SEC-059)` is live at `ComplianceEndpoints.cs:193` and `:247`, each with an "upgrade when…" trigger. SEC-059's status cell reads "FIXED (S148 …)". The check passes.
- **Where:** `tools/check_docs.py:269-277` (existence only; file equality only for `QUAL-BF-`).
- **The change:** Read the status cell. Fail, or at least warn, when a tagged row reads FIXED or CLOSED without a `RESIDUAL` marker. Move SEC-059's two residuals to their own open row or mark the row "FIXED, residuals open".
- **Size:** S
- **Register status:** NEW

### PLATFORM-11: Postgres can report healthy before it accepts connections `(unproven)`
- **Priority:** P3
- **Kind:** risk
- **Severity:** LOW–MEDIUM
- **Invariant or trade-off touched:** Reproducibility (Shipping cadence)
- **Why it matters, in plain words:** While the Postgres image runs its init scripts it serves only a local socket. The health probe uses that socket, so it can report healthy while the services, which connect over the network, are still refused. The services have no start-up retry and compose has no restart policy, so one that starts in that window stays down.
- **Concrete case:** On a fresh volume with the demo overlay (`init.sql` plus a 10,688-line seed), the probe at 5 s returns ready during init. `backend-api` starts, its start-up seeders get "connection refused", and the container exits. Evidence that would prove it: `docker compose ps` and the backend log on a cold `down -v && up` with the demo overlay on a slow disk.
- **Where:** `docker/docker-compose.yml:20-24`; no retry in `src/Backend/StatsTid.Backend.Api/Program.cs` start-up; no `restart:` key in the compose file.
- **The change:** Use `pg_isready -h 127.0.0.1 -U statstid -d statstid`, which only succeeds once the real server is listening. Optionally add `restart: on-failure` to the five services.
- **Size:** S
- **Register status:** NEW

### PLATFORM-12: The NuGet vulnerability step passes when the scan itself fails
- **Priority:** P3
- **Kind:** risk
- **Severity:** LOW–MEDIUM
- **Invariant or trade-off touched:** Security & access control (enforcement)
- **Why it matters, in plain words:** The step turns off error handling and greps the output for "High" or "Critical". If the scan cannot run, there is nothing to match and the step is green.
- **Concrete case:** `dotnet list package --vulnerable` exits non-zero because the vulnerability feed is unreachable. The output has no `High … https://` line, both greps miss, and the step ends 0.
- **Where:** `.github/workflows/ci.yml:109-120`.
- **The change:** Capture the exit code and fail on non-zero. Also require either "has no vulnerable packages" or a vulnerability table for each project before reading severities.
- **Size:** S
- **Register status:** NEW (the missing `npm audit` is known and deferred under OR-F7; this is a different defect in the existing step)

### PLATFORM-13: Run the hook harness in CI and give the routing guard one
- **Priority:** P3
- **Kind:** test gap
- **Severity:** LOW–MEDIUM
- **Invariant or trade-off touched:** Enforcement layer
- **Why it matters, in plain words:** The two guards are the workflow's mechanical backbone. The close guard has about 30 regression cases, run only when someone remembers ("a practice, not a gate", `docs/WORKFLOW.md:49`). The routing guard has no cases at all, only a hand-run example in its header.
- **Concrete case:**
  - An edit to `model-routing-guard.ps1` that breaks the `$ReviewRoles` branch, so a `reviewer` spawn with `model: sonnet` is allowed, reaches master with every CI job green.
  - The routing table has no entry for the two agent types committed on 2026-12-22 (`review-opus-5-6`, `review-mythos-5-2`). They fall to "unrecognised role", although the header says the table is kept in step with WORKFLOW.md.
- **Where:** `.claude/hooks/model-routing-guard.ps1:34-37, :65-72, :158-162`; `.github/workflows/ci.yml` (no hook job).
- **The change:**
  - Add a `windows-latest` job running `powershell -File .claude/hooks/test-sprint-close-guard.ps1`; its seams already avoid `gh`.
  - Add a small table-driven `test-model-routing-guard.ps1` (payload → exit code) and run it in the same job.
  - Add the two review roles to the table with their intended models.
- **Size:** S–M
- **Register status:** NEW

### PLATFORM-14: Three comments that state something no longer true
- **Priority:** P3
- **Kind:** doc drift
- **Severity:** LOW
- **Invariant or trade-off touched:** PAT-032 (comments say what is true now)
- **Why it matters, in plain words:** Each sends a reader to a place or a column that is not there.
- **Concrete case:**
  - `.gitleaks.toml` says the dev hashes are at `init.sql:831-837` and "all 7 dev test users". There are 19, at `:1156-1175`.
  - `init.sql:394`, `:1111` and the user table header at `:1131-1134` describe `employee_profiles.enhed_label` as where the unit name lives. The column was removed in S103 (`:599`, `:4605`) and is absent from `db-schema.md`.
  - The compose comment in `ci.yml:75` cites `docker-compose.yml:9-14 exactly`; the range is the image through the password, which holds today but is a line pin that will drift.
- **Where:** as listed.
- **The change:** Correct the three comments. Name the anchor ("the seed users INSERT") instead of line numbers.
- **Size:** S
- **Register status:** NEW instances of the known stale-reference family (QUAL-090 / QUAL-272); I did not confirm those rows list these lines.

Checked and not reported, because the registers already hold them correctly: the committed dev JWT key and DB password (SEC rows), the Claude workflows' secret on public triggers (SEC-019), the missing `npm audit` and Dependabot alerts (ROADMAP, OR-F7), database-level append-only protection for events and audit (ROADMAP), test-harness DDL copies drifting from `init.sql`, the Regression step's duration (F11), and the missing `approval_periods.employee_id` foreign key. CI's skip census is clean: no skipped or env-gated .NET test, and no skipped frontend test.

Relevant files:
- `C:\Users\b200895\source\repos\StatsTid\docker\postgres\init.sql`
- `C:\Users\b200895\source\repos\StatsTid\docker\docker-compose.yml`
- `C:\Users\b200895\source\repos\StatsTid\docker\docker-compose.demo.yml`
- `C:\Users\b200895\source\repos\StatsTid\.github\workflows\ci.yml`
- `C:\Users\b200895\source\repos\StatsTid\.claude\hooks\sprint-close-guard.ps1`
- `C:\Users\b200895\source\repos\StatsTid\.claude\hooks\model-routing-guard.ps1`
- `C:\Users\b200895\source\repos\StatsTid\.claude\settings.json`
- `C:\Users\b200895\source\repos\StatsTid\tools\generate_db_schema.py`
- `C:\Users\b200895\source\repos\StatsTid\tools\check_docs.py`
- `C:\Users\b200895\source\repos\StatsTid\docs\generated\db-schema.md`
- `C:\Users\b200895\source\repos\StatsTid\src\Backend\StatsTid.Backend.Api\Endpoints\AdminEndpoints.cs`
- `C:\Users\b200895\source\repos\StatsTid\tests\StatsTid.Tests.DemoSeed\CommittedDemoSeedTests.cs`

slice-summary: 14 suggestions (P1 0, P2 6, P3 8); the one thing to do first: Make role-assignment uniqueness match "revoked rows stay" (PLATFORM-1)
