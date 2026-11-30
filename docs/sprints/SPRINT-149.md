# Sprint 149 — the dependency refresh: every dependency current, on .NET 10, and nothing changed

| | |
|---|---|
| **Status** | **CLOSED 2026-11-30 (C-4)** (opened 2026-11-27). The plan is **FINAL** (draft 3.2, plus "final + 1" … "final + 7") after Step 0b READY on both lenses at cycle 5. **Everything planned is merged, and StatsTid runs on .NET 10:** waves 0–3 on master (W3 `c70c81a8`; A0 = `719e7996`), wave 4 merged as `2d89559c`, wave 5 done (TASK-14917, TASK-14916, the CI edits, ADR-045). Every task is DONE; the four unused fallout ids are DROPPED. **The close candidate is K `6fbfa02c`. C-2 on K is green on all seven jobs** (run `46396951654`), and **Step 7a cleared it in cycle 1** (Codex APPROVED; Fable APPROVED-WITH-WARNINGS, every warning absorbed docs-only). The close commit is a docs-only child of K. Owner rulings: OR-F6 (accept + follow-up) and OR-F7 (repository-level dependency hygiene waits for production). |
| **Plan** | `.claude/plans/PLAN-s149.md` **FINAL (draft 3.2)**: Step 0b READY on both lenses on 2026-11-27 after five cycles (see "Plan Review (Step 0b)"). Drafts 1–3 by the `planner` (Opus 5.5), 3.1 and 3.2 by the Orchestrator. From here it changes only by ruling, each change a "final + n" row of its Revision history. **20 dispatch ids** (TASK-14900 … 14919; TASK-14920 was added by "final + 4", for 21), six of them reserved for the runtime wave's fallout (14909–14911, 14917–14919) and DROPPED if unused, plus 3 paired test passes (14903-T, 14904-T, 14905-T); eight CI runs |
| **Theme** | Bring every dependency to current in one deliberate refresh: the NuGet and npm packages, the GitHub Actions, CI's Node, and the .NET runtime and its base images (.NET 8 → .NET 10). **Nothing may change in behaviour**: no pay figure, seeded row, API contract, persisted hash or access decision. That is proven by pins, some of them new and taken on .NET 8 before anything moves. Dependabot is then set up so this backlog does not quietly rebuild. |
| **Owner rulings in force** | **"Lets do all the updates now"** (2026-11-26), after the Orchestrator's recommendation to split the 34 stale Dependabot pull requests into a small batch now and the .NET 10 move later. **Q1 = (a) "Updates are S149"** (2026-11-27, AskUserQuestion): S149 is the refresh alone; S150 takes over the old S149, QUAL-284 first and then stage 1. This **supersedes** the ruling of 2026-11-26, "Register High; S149 first" (recorded in ROADMAP § 1, in its Tier-2 Impact Assessment, and on the QUAL-284 register row). **Q2 = (a) ".NET 10"** (2026-11-27): .NET 11 and its framework-tied packages are recorded hold-backs. **The merged `add-claude-github-actions-1772139476170` branch was deleted** (owner-approved 2026-11-26; it was fully contained in master, 2,052 commits behind). |
| **Predecessor** | S148: close `df582c20`, **CI GREEN `45781374620`** (all seven jobs). C-5 `d092595f` pushed, **CI GREEN `45815604149`** (all seven jobs; Unit 1848, DemoSeed 180, Regression 2978, read from the job log by suite name). |
| **Base commit (Step 7a)** | **`df582c20`**, the S148 close commit (`docs/WORKFLOW.md` step 7a), so the post-close commit `d092595f` falls inside S149's Step-7a diff |
| **Orchestrator model** | Opus 5.5 seat, never switched (owner ruling 2026-09-29). Drafting: `planner` (Opus 5.5). Judgment: `reviewer` on Fable 5.2 (the refinement's cycle 1 artifact carries `reviewed-by-model: claude-fable-5-2`). Implementation by role name, on Opus and cheaper. |
| **Trials and checks this sprint runs** | **The Ponytail-ideas trial, second measured sprint** (decided at S150's close): M1–M6 in this sprint's model-routing register row. **FAIL-009's ruling is in force:** the routing guard fails closed (`"onFailure": "block"`, applied 2026-11-26). The telemetry log's synthetic `ALLOW` line at `2026-11-26T11:57:03Z` (S148 C-5's pipe test) is not a spawn and is not counted. |
| **Refinement** | `.claude/refinements/REFINEMENT-s149-dependency-refresh.md`, **r2, READY** (2026-11-27). See "Refinement record" below. |
| **Entropy scan (Step 0a)** | 2026-11-27 at `d092595f`.<br>**Worktrees:** none beyond the main checkout; local branches: master only.<br>**Remote:** the stale `add-claude-github-actions-…` branch is deleted (closing S148's DEBT); Dependabot's 34 update branches remain, and close with their pull requests in W5.<br>**Untracked:** `.claude/plans/s145/{b0,ca1,ca3,cb1,cb5}/`, `.claude/plans/s146/ADR-043-draft.md` and `Tidligere udbud/`, as at S148, none under `src/`, `tests/`, `tools/` or `frontend/`. **DRIFT, fixed in this sprint's opening commit:** `.claude/plans/s148/C5-routing-row-draft.md` is cited by FAIL-009 and `SPRINT-148.md` but was never committed.<br>**Anti-patterns:** no `FindFirst("scopes")` (FAIL-001); no project outside the Rule Engine references it (PAT-005). Every endpoint without a visible authorization call is `/health` or `/api/auth/login`, both anonymous by design. Hard-coded localhost appears only in the frontend's health page, which is QUAL-023, registered.<br>**KB paths:** 258 cited, 6 non-resolving, all benign and as at S148: an elided path in PAT-010, ADR-018's `EventStoreInterfaceTests.cs` (the ADR says "never created"), ADR-023's `UserManagement.tsx` (deleted since), and the three runbooks ADR-025 designs but never built.<br>**Shortcuts (PAT-032):** 23 comments under 16 tags *(corrected at C-5: this said 24; the docs job and `git grep` both count 23 at `d092595f`)*. Each tag's register row is open, except SEC-059, whose FIXED row names its two `ComplianceEndpoints.cs` comments as known residuals to revisit. CLEAN. The SMALLEST COMPLETE CHANGE block is identical in all nine places (`f57be923033c5ab9`).<br>**Freshness (soft, CI's docs job on `d092595f`):** five anchored docs trail by more than three sprints: the security, quality and HR follow-up registers, `SPRINT-140.md`, and `docs/sprints/INDEX.md` (**DEBT**, as at S148). The design-sync advisory ("the UI kit changed since the last Claude Design sync", PAT-011) is **DEBT**. |
| **Baseline** | S148 final (`SPRINT-148.md`): Unit 1848 · DemoSeed 180 · Regression 2978 (CI) · Smoke 10 · vitest 122 files / 1405 · e2e green. Build 0 errors / 126 warnings; CA2100 distinct 114 locally, 115 in CI's ratchet. Re-measured at the first gate, never carried forward |
| **Test Verified** | **C-2 GREEN `46396951654`** on K `6fbfa02c` (2026-11-30), all seven jobs, read from the job logs and the trx files by name, all on `net10.0`: Unit 1864 · DemoSeed 180 · **Regression 3009 / 3009** (executed 3009, Skipped 0; `TokenPathPinTests` 14 / 14; PIN-1 2 / 2) · Smoke 10 · frontend build (lint, build, vitest 122 files / 1409) · e2e 7 · docs · gitleaks · lizard. CA2100 114 (baseline 114). **Locally on K:** FROZEN-CHECK clean; P-3 (i) equal after the allow-list and byte-identical; P-3 (ii) empty; Codex's Step 7a re-run: build 0 errors / 146 warnings, Unit 1864. **Close run `46421335263` GREEN** on `853012af` (the push to master), all seven jobs, read the same way: Unit 1864 · DemoSeed 180 · **Regression 3009 / 3009** (Skipped 0; `TokenPathPinTests` 14 / 14; PIN-1 2 / 2) · build 0 errors · CA2100 114 (baseline 114) · Smoke 10 · frontend build (lint, build, vitest 122 files / 1409) · e2e 7 · docs · gitleaks · lizard. Smoke and E2E are from attempt 2: on attempt 1 both failed before any test ran, because the runner could not reach Ubuntu's package mirror (`apt-get update` timed out building the mock-payroll and mock-external images); they were rerun unchanged. |

## Plain-language summary

S149 is a maintenance sprint, and it holds itself to the same evidence standard as a feature sprint. It changes no product behaviour, which is exactly what it must prove.

The system has been built on .NET 8 since the start. Microsoft stopped supporting .NET 8 on 10 November 2026. Since May, Dependabot (GitHub's update robot) had opened 34 update proposals that nobody triaged. They were also only part of the picture: Dependabot opens at most a handful per kind of package, so updates such as Vite 5 → 8 and Swashbuckle 6 → 10 never appeared. *(Corrected at close: this said "Swashbuckle 6 → 11"; 10.3.1 was taken and 11 is held back, ADR-045 D3.)*

The owner asked for all of it now. So S149 moves everything to current:
- the backend to .NET 10, the long-term-support release;
- the database driver, the login-token library, the API-description generator and the test tools to their current versions;
- the frontend to React 19, react-router 8 and Vite 8 *(corrected at close: this said "React Router 7")*;
- CI to current GitHub Actions and Node 24.

The difficulty is proving that nothing changed. Some changes would be invisible to today's tests. One example: payroll stores a fingerprint (a hash) of each export, so it can tell a repeated export from a new one. Today's tests compute the expected fingerprint on whatever runtime they run on, so if .NET 10 produced different bytes, both sides would move together and every test would stay green. So the sprint's first step, while still on .NET 8, records the actual values as fixed expected answers.

Then the pieces move one at a time:
1. the login-token library, on its own and checked by the security agent;
2. the other libraries;
3. the .NET 10 runtime itself, last.

If anything breaks, there is only one possible cause. The database stays on PostgreSQL 16. Moving it is a behaviour change of its own and gets its own sprint.

## Task ledger

*Filled as tasks are dispatched. The close guard requires every `TASK-<n>` this log names to appear here with DONE, CUT, DEFERRED or DROPPED (`docs/WORKFLOW.md` step 7, gate 6).*

| Task | Disposition | Merge on master | Note |
|---|---|---|---|
| TASK-14900 | DONE | `93da6dc7` | wave 0, the persisted-bytes goldens G-1 … G-5 |
| TASK-14901 | DONE | `b6efa4a2` | wave 0, the login pins L-1 … L-13 (with L-5b, L-9a, L-9b) and L-11 |
| TASK-14902 | DONE | `90abdfa7` | wave 0, CI hygiene: the Actions' newest majors, Node 24 |
| TASK-14903 | DONE | `43d29385` | wave 1, IdentityModel 8.23.0 and JwtBearer 8.0.34 (`40bf9308`); the written check P-4, re-issued twice |
| TASK-14903-T | DONE | `43d29385` | wave 1 paired pass (`673f42b6`, fix-ups `66716a20`, `f1a3efbd`): Smoke JsonWebTokens, the case fact, the 401 header pins, the payload shape |
| TASK-14912 | DONE | `2d89559c` (W4 merge) | wave 4, the frontend toolchain (`5db63311`) |
| TASK-14913 | DONE | `2d89559c` (W4 merge) | wave 4, the React 19 family (`466cf5b4`); QUAL-285 registered |
| TASK-14914 | DONE | `2d89559c` (W4 merge) | wave 4, react-router 8.5.3 (`f8dbd39e`) |
| TASK-14904 | DONE | `cb26e557` | wave 2, Npgsql 10.0.4 |
| TASK-14904-T | DONE | `cb26e557` | wave 2 paired pass: the tests census (12 (a) fixed), the S106 counter |
| TASK-14905 | DONE | `717c0786` | wave 2, Swashbuckle 10.3.1; REGEN `2de18023` |
| TASK-14905-T | DONE | `717c0786` | wave 2 paired pass: the filter tests translated, mutations for every absent shape |
| TASK-14906 | DONE | `0c8db9c5` | wave 2, the test tooling (QUAL-286 registered) |
| TASK-14907 | DONE | `73b2ff64` | wave 2, BCrypt 4.2.0 (SEC-075 registered) |
| TASK-14915 | DONE | `2d89559c` (W4 merge) | wave 4, Playwright 1.65.1 (`85ee2e51`); wave 4 complete on the branch |
| TASK-14908 | DONE | `c70c81a8` | wave 3, the platform flip to .NET 10 (sweep), `0030ed36` on the W3 branch: the table's edits made; 142 CS0433 (`Program` ambiguous) in Regression |
| TASK-14909 | DONE | `c70c81a8` | wave-3 fallout: the ambiguous `Program` (restore every `Program`'s .NET 8 accessibility) and the two end-of-line ".NET 8" comments (R-2) |
| TASK-14920 | DONE | `2d89559c` (W4 merge) | wave-4 fallout from CI-W4 (plan "final + 4"): the Teamoversigt month stepper made pure (`2e753bb4`, fix-up `0fcd68d2`, c2 NOTE `c37c8cb7`); RED-first, one-click included |
| TASK-14917 | DONE | `616d504f` | wave-5 fallout from the W4 merge GATE (plan "final + 6"): three dev-only npm advisories, pre-existing, fixed lockfile-only (`@redocly/openapi-core` 1.34.24, `js-yaml` 4.3.2, `brace-expansion` 2.1.8); gate `npm audit` 0, P-3 (ii) empty |
| TASK-14916 | DONE | `56276d33` | wave 5, `dependabot.yml` (Orchestrator): two groups per ecosystem, the eight hold-back `ignore` rules (AC-D1), docker as one entry over the seven Dockerfile folders |
| TASK-14910 | DROPPED | — | reserved wave-1/2 fallout id, unused |
| TASK-14911 | DROPPED | — | reserved wave-1/2 fallout id, unused |
| TASK-14918 | DROPPED | — | reserved fallout id, unused |
| TASK-14919 | DROPPED | — | reserved fallout id, unused |

## Handoff (the Orchestrator rewrites this block at every gate)

| | |
|---|---|
| **As of** | 2026-11-30, C-5 done |
| **Phase** | **Closed.** C-1 … C-5 done. |
| **Tasks** | Every task DONE (14900–14909, 14912–14917, 14920 and the -T passes); 14910, 14911, 14918 and 14919 DROPPED (unused fallout ids). |
| **Pins** | A0 = `719e7996`. All W0 pins green at CI-W0, CI-W1, CI-W2, CI-W3 (on .NET 10) and C-2 (on K). FROZEN-CHECK clean on K. |
| **SDK** | 10.0.404, selected by `global.json` `10.0.100` + `latestFeature`. |
| **Pending gates** | None. |
| **CI** | Green: CI-W0 `45997941910`, CI-W1 `46037401544`, CI-W2 `46269829410`, **CI-W3 `46285840828`**, **CI-W4b `46284902760`**, **C-2 `46396951654`** (on K), **the close push `46421335263`**. Read: CI-W4 `46270971829` (one flaky journey, fixed by TASK-14920). Red as designed: the mutation run `46269727655`. Evidence PRs #75, #76, #77 closed unmerged; #78 (C-2) was marked merged by the push (C-5). |
| **Worktrees** | The main checkout only; master the only local branch; `ci/s149-k` and the 34 Dependabot branches deleted. |
| **Judgment model** | Fable 5.2 available; no stand-in artefacts. |
| **Open rulings** | None. |
| **Next action** | None for S149. S150 opens with QUAL-284, then stage 1 (owner ruling Q1; ROADMAP). |

## Refinement record (Step 4)

**r1** (2026-11-26, Orchestrator) was written after the owner's "Lets do all the updates now". It used the facts gathered that day: the installed SDKs, all 16 csproj on `net8.0`, the 7 Dockerfiles, the CI actions and Node 20, `dotnet list package --outdated` and `npm outdated`, the Swashbuckle → `openapi.json` → `api-types.ts` chain, and the Testcontainers fixtures.

**Cycle 1, both lenses**
- **Codex:** `.claude/reviews/S149-refinement-codex.raw.md`. 0 BLOCKER, 3 WARNING, 2 NOTE.
- **Fable `reviewer`:** `.claude/reviews/S149-refinement-reviewer-c1.md`, `reviewed-by-model: claude-fable-5-2`. 0 BLOCKER, 7 WARNING, 9 NOTE; **APPROVED-WITH-WARNINGS**.

The two lenses agreed on the two largest points:
- .NET 10's login library (JwtBearer 10) requires IdentityModel 8, so the "runtime-only" wave was not runtime-only.
- No existing test can detect a change in persisted serialized bytes: `PayrollExportManifest.ComputeContentHash` → `payroll_export_records.content_hash`, `HoursDigest` and `EventSerializer`. Every test computes both sides in the same process.

**r2** (2026-11-27) absorbs every finding. The refinement's closing section lists each change.
- **The order.** The literal goldens go first, on .NET 8. Then IdentityModel 8 on .NET 8, owned by the security agent. Then the other libraries on .NET 8. The runtime moves last.
- **New acceptance criteria.**
  - The OpenAPI criterion is an empty `api-types.ts` diff against `df582c20`, plus an allow-listed comparison of the parsed spec.
  - A correct Npgsql inventory: the `-infinity` default, and untyped `date` reads that return `DateOnly`. The "legacy timestamp switch" r1 named does not exist.
- **New rules and limits.**
  - An explicit out-of-scope section: Postgres 16, xunit v3, and parts 1, 2 and 4 of the ROADMAP dependency item.
  - An `ignore` rule for every hold-back.
  - The CA2100 ratchet may not rise without a ruling.
- **New records.** Re-pointing every S149 reference after Q1, and a completed docs list.

**Owner answers (2026-11-27):** Q1 = (a) "Updates are S149"; Q2 = (a) ".NET 10". r2 is **READY**.

## Plan Review (Step 0b)

**Draft 1** (2026-11-27, `planner` on Opus 5.5) came from refinement r2. **Every target version was re-verified** against nuget.org, npm, GitHub releases, Node's schedule and .NET's release metadata. That re-check changed four of the refinement's targets:
- **React Router 8**, not 7, because v8 removed `react-router-dom`;
- **Swashbuckle 10.3.1**, not 11, because 11 runs only on .NET 10/11 and would force a second filter rewrite;
- **jsdom 30, jest-dom 7 and TypeScript 5.9**, held back under the young-major rule or for lack of tool support.

It also found a breakage the refinement had missed. Npgsql 10 renamed its tracing tags, so the performance test's query counter would count zero, and two of its four checks would pass without measuring anything. W2 repairs the counter and adds a "count is above zero" check.

The draft has 13 brief contradictions, and six questions (NR-1 … NR-6).
- **The Orchestrator ruled NR-1, NR-2, NR-4, NR-5 and NR-6 (a), as drafted**, before Step 0b:
  - NR-1: the event goldens cover all 113 registered types, with a fact that fails when a new type has no golden;
  - NR-2: the filter test is translated one-for-one, and a comparison of the whole `openapi.json` carries "unchanged";
  - NR-4: xunit 2.9.3's new analyzer warnings are reported and registered, not fixed;
  - NR-5: every young major is held back, with a revisit date;
  - NR-6: the Tier-2 Impact Assessment gets its three missing parts.
- **NR-3 went to the owner** (AskUserQuestion, 2026-11-27): **(b) "Install it"**, the .NET 10.0.4xx SDK on the owner's machine before W3, so local and CI build with the same SDK band.
  - The first attempt (`winget`, 2026-11-27 11:48) failed at Windows' elevation prompt (installer exit 1602, "Failed to elevate"). The owner runs it, or approves the prompt, before W3. That is plan step O-0.
  - **O-0 done (2026-11-27):** the owner ran `winget install --id Microsoft.DotNet.SDK.10 --exact --version 10.0.404`, which reported "Successfully installed". `dotnet --list-sdks` now shows **8.0.423, 10.0.302 and 10.0.404**, installed side by side. The repo root still resolves 8.0.423 (`global.json` `8.0.0` with `latestFeature`) until W3's F-1. After that it resolves the 4xx band, the same band as CI's `10.0.x`.

**Brief contradiction landed in the docs:** the ROADMAP's dependency item said "CI runs no vulnerability scan". In fact `ci.yml:107-118` runs `dotnet list package --vulnerable --include-transitive` and fails on High or Critical; it is npm that has no audit. Corrected in the ROADMAP working tree.

**Cycle 1, both lenses, on draft 1**
- **Codex:** `.claude/reviews/S149-0b-codex-c1.raw.md`. 0 BLOCKER, 3 WARNING; READY-WITH-WARNINGS.
  - W1: the frontend wave's isolation contradicted the general merge instructions.
  - W2: the key-length pin tested token issuance, not the validator.
  - W3: the mutation worktrees started from master, before the new tests existed.
- **Fable `reviewer`:** `.claude/reviews/S149-0b-reviewer-c1.md`, `reviewed-by-model: claude-fable-5-2`. 0 BLOCKER, 3 WARNING, 8 NOTE; APPROVED-WITH-WARNINGS (READY-WITH-WARNINGS).
  - W1: two tasks would hand back a solution that does not build (an NU1605 downgrade; the Unit filter test).
  - W2: the runtime wave had no fallout owner for SharedKernel, the Rule Engine and Auth.
  - W3: the reason for leaving the two SHA-256 id derivations unpinned was false; the existing fact compares two calls in the same process.
  - N1–N8: the OpenAPI comparison repeated at W3; one "unedited" command over every frozen path; Npgsql 9.0's breaking changes classified too; the four `vi.mock` strings; the restore audit; a shape column for the filter-test translation; `required` arrays compared as sets; a CI budget of eight runs, not seven.

**Orchestrator rulings on cycle 1: every finding absorbed.** NR-1's second half was re-ruled to pin the two derivations (new golden G-5). Fable N5 was pre-ruled: if the .NET 10 SDK's restore audit turns a Low or Moderate advisory (NU1901/NU1902) into an error, `WarningsNotAsErrors` for those two codes is added, matching CI's existing policy. It is applied only if it fires (F-10).

**Draft 2** (2026-11-27, `planner`) absorbs all 14 findings, mapped in its section "Step 0b cycle 1 → draft 2". The plan grew from 957 to 1,078 lines.

**Cycle 2, both lenses, on draft 2 (verification)**
- **Codex:** `.claude/reviews/S149-0b-codex-c2.raw.md`. Its three cycle-1 warnings are **CLOSED**. One new WARNING and one NOTE (unproven); READY-WITH-WARNINGS.
  - **The WARNING.** The new "`required` as a set" comparison turned members into text before comparing them. Codex changed `"label"` to `["label"]` in memory, and the helper reported zero differences: a malformed schema would pass.
  - **The NOTE.** The freeze check on the golden-data `ItemGroup` reads a textual diff, so an edit far enough from the matched line could escape it.
- **Fable `reviewer`:** `.claude/reviews/S149-0b-reviewer-c2.md`, `reviewed-by-model: claude-fable-5-2`. All 11 of its cycle-1 findings are **CLOSED**. One new WARNING and three NOTEs; READY-WITH-WARNINGS.
  - **The WARNING.** The plan freezes the wave-0 test files, and it also requires that no test file mention ".NET 8" after W3. Yet its own wording ("captured on .NET 8") would put that phrase into the frozen files.
  - **The NOTEs.** The conditional F-10 edit should not sit inside a Haiku sweep. M-9 should not need a second `node_modules` install. The plan's growth is proportionate.

**Orchestrator rulings on cycle 2: every finding absorbed.**
- **The comparison.** Set comparison applies only to a schema's `required` keyword, and only to string members, with no coercion. Example payloads are compared in order.
- **The golden data.** It moves to its own imported file, and FROZEN-CHECK covers that whole file.
- **The frozen files.** They name no runtime version ("the pre-refresh runtime", citing ADR-045).
- **F-10.** The sweep reports the restore line, and the Orchestrator applies F-10.
- **M-9.** It runs in place inside the W4 worktree.

**Draft 3** (2026-11-27, `planner`) absorbs cycle 2.
- **The comparison helper is rewritten:** set semantics apply only to the schema `required` keyword, with string members only. All seven read-only checks behave as required.
- **The golden data:** `Goldens.props`, with M-12 to test its freeze check.
- **The frozen files** name "the pre-refresh runtime".
- **F-10** belongs to the Orchestrator, and **M-9** runs in place.

The plan is now 1,124 lines.

**Cycle 3, both lenses, on draft 3 (verification)**
- **Codex** (`.claude/reviews/S149-0b-codex-c3.raw.md`). Its cycle-2 WARNING is **CLOSED**: it re-ran `"label"` → `["label"]`, → `42`, and `required` → a string. 1 new WARNING and 1 NOTE (unproven); READY-WITH-WARNINGS.
- **Fable** (`.claude/reviews/S149-0b-reviewer-c3.md`, `reviewed-by-model: claude-fable-5-2`). Its four cycle-2 items are **CLOSED**. It ran the helper against twelve synthetic variants, and each one gave the expected exit code. 1 new WARNING; READY-WITH-WARNINGS.
- **Both lenses found the same defect:** M-12 cannot go red. Its mutation is uncommitted, while FROZEN-CHECK compares two commits, and before A0 exists that check does not apply at all.
- **Codex's NOTE:** the `Import` check matched a substring, so `<Import Project="Goldens.props" Condition="false" />` would pass.

**Orchestrator rulings on cycle 3:**
- **M-12 is dropped.** A whole-file diff of a committed file is complete by construction.
- **FROZEN-CHECK line 3 becomes an exact-line match.** The pattern was tested: it accepts the plain import and rejects one with `Condition="false"`. A disabled import would also fail loudly, because the golden facts would lose their data files.

The edits were small and mechanical, so the **Orchestrator made draft 3.1** itself (its section "Step 0b cycle 3 → draft 3.1").

**Cycle 4, both lenses, on draft 3.1 (verification)**
- **Codex** (`.claude/reviews/S149-0b-codex-c4.raw.md`): both of its cycle-3 findings are **CLOSED**, and it found nothing new; **READY**.
- **Fable** (`.claude/reviews/S149-0b-reviewer-c4.md`, `reviewed-by-model: claude-fable-5-2`): its cycle-3 WARNING is **CLOSED**. It raised one new WARNING; READY-WITH-WARNINGS.
  - **The Orchestrator's own mistake:** FROZEN-CHECK line 3 used `git grep -x`, which does not exist (`error: unknown switch 'x'`, exit 129). The Orchestrator had tested the pattern with plain `grep`, which does have `-x`.

**Ruling:** anchor the pattern instead. The Orchestrator re-tested it on this machine's git 2.55 in a throwaway repository. It prints only the plain import; it matches neither a commented-out copy nor `Condition="false"`; it still matches a CRLF file. **Draft 3.2** (Orchestrator) has the anchored pattern.

**Cycle 5, both lenses, on draft 3.2 (verification), the last the cap allows**
- **Codex** (`.claude/reviews/S149-0b-codex-c5.raw.md`): its cycle-4 verdict stands. It re-tested the command in a throwaway repository on git 2.55: the plain import matched (exit 0); the commented-out and `Condition="false"` variants did not (exit 1); mixed LF and CRLF files gave only the plain import. 0 B / 0 W / 0 N; **READY**.
- **Fable** (`.claude/reviews/S149-0b-reviewer-c5.md`, `reviewed-by-model: claude-fable-5-2`): its cycle-4 WARNING is **CLOSED**, re-tested the same way. One cosmetic NOTE: the plan's header still said "draft 3". **APPROVED (READY)**.

**Step 0b is READY on both lenses.** The plan is **FINAL at draft 3.2** (2026-11-27), with its header updated per Fable's NOTE. The cycle cap was never reached: no cycle raised a BLOCKER. Across the five cycles:
- **Codex:** 3 W, then 1 W / 1 N, then 1 W / 1 N, then 0, then 0.
- **Fable:** 3 W / 8 N, then 1 W / 3 N, then 1 W, then 1 W, then 1 N.

**`(unproven)` NOTEs carried from refinement Step 4** (`docs/WORKFLOW.md` 5c; `.claude/refinements/` is gitignored):
- **Fable N2: Node 26 is probably the active LTS, not 24.** Evidence that settles it: the Node release schedule. The planner checks it, and if confirmed, Node 24 is a recorded hold-back (for parity with the local machine). Disposition: **settled at plan time:** Node 26 is newer, and Node 24 is a recorded hold-back for local parity (the plan's hold-back table; ADR-045 D3). *(Closed at Step 7a, W-3.)*
- **Fable N4: Swashbuckle 6.6.2 may not run on .NET 10.** Disposition: **moot**. Under r2's order, Swashbuckle moves on .NET 8 before the runtime does.
- **Fable N7: time-zone data on the Ubuntu-based .NET 10 images.** `CopenhagenBusinessDate.cs:212-240` throws if the zone is missing. Evidence that settles it: Smoke and e2e green on the .NET 10 images. Disposition: **open**, settled at W3's CI evidence run.

**`(unproven)` NOTEs from Step 0b cycle 1**
- **Fable N1: the API contract was compared only once, on .NET 8.** Evidence that settles it: any difference from `--openapi` on .NET 10. Disposition: **absorbed**; the comparison now also runs at W3's GATE and at C-2. **Settled:** P-3 (i) on .NET 10 at the W3 GATE and again on K: the generated document is byte-identical to the committed one. *(Closed at Step 7a, W-3.)*
- **Fable N3: Npgsql 9.0's breaking changes were not checked.** Evidence that settles it: each 9.0 item classified in TASK-14904's brief. Disposition: **absorbed**; **settled:** TASK-14904 classified the 9.0 and 10.0 breaking changes item by item (its section, "The breaking changes"). *(Closed at Step 7a, W-3.)*
- **Fable N5: the .NET 10 SDK's restore audit could add a gate.** Evidence that settles it: any NU1901/NU1902 line in the flip's restore output. Disposition: **pre-ruled** as F-10; **open** until W3.

## Wave 0: the "nothing changed" pins, on the pre-refresh runtime

*Plain language.* Before any dependency moves, wave 0 writes down how the system behaves today, as tests with fixed expected answers. After CI-W0 these tests are **frozen**: no task may ever edit them. If an upgrade turns one red, the upgrade is wrong. The test is never "updated to match".
- **TASK-14900** pins the bytes the system *stores* and later hashes or replays: every event's JSON, the payroll export's manifest and its content hash (how payroll recognises a repeated export), the proof digests, the frozen plan inputs, and two derived ids.
- **TASK-14901** pins how a login token is *validated*: which tokens are accepted or refused, and what the application sees from an accepted one.

Each was reviewed until it could be frozen safely. That is why the review cycles below are longer than usual: a frozen file gets no second chance.

### TASK-14900: the persisted-bytes goldens (test-qa)

**Merge row**

| Item | Value |
|---|---|
| Branch | `worktree-agent-aabf294ee7d7412ff` (pruned) |
| Build | 0 errors / 126 warnings |
| 5α | PASS (c1 `5deef874`, c2 `0dfd1432`) |
| Security consult | — |
| 5a reviewer | APPROVED (c2) |
| 5a Codex | APPROVED (c2) |
| Mutation sha | `0dfd1432` |
| Merged | `93da6dc7` |

**What it built.** 14 facts and 5 data files under `tests/StatsTid.Tests.Unit/Serialization/Goldens/`, `Goldens.props`, and one `Import` line.
- **G-1:** event JSON for all **113** registered event types, with **two lines per type**: one fully populated, one with alternate optional members null (226 lines). It is checked by serialize, by replay-read, and by coverage.
- **G-2:** the payroll manifest's order, its JSON, and its **content hash**, which has its own fact.
- **G-3:** the proof digests.
- **G-4:** `PlanInputs`.
- **G-5:** a config id and a stint id.

Every literal is unedited capture output. Both lenses independently recomputed the G-2 hashes and the G-3 digests with `sha256sum`, and they match.

**Mutations.** On the reviewed tip `0dfd1432`, each of these turned its golden red: M-1, M-2, M-2b (added by ruling), M-3, M-4, M-10 and M-11.

**Measured**
- G-1: 113 keys, 226 lines.
- Data files: G1 119,160 bytes, G2 1,322, G3 903, G4 6,866, G5 168.
- Unit: 1848 → 1862 on the branch.
- Four facts read only the data file. They are labelled "capture sanity" and are not counted as pins.

**M1 (cycles per chain) and M2 (cycle-1 findings: blockers / warnings / notes)**

| Chain | Cycles | Cycle-1 findings |
|---|---|---|
| Codex | 2 | 0 / 2 / 0 |
| Fable 5.2 | 2 | 1 / 1 / 4 |
| 5α | 2 | PASS |

- **Codex's two warnings:** the populated `PlanInputs` on the event path; M-2 never reached the hash.
- **Fable's blocker:** half the optional members were never written, and the docstring was false.
- **Fable's warning:** the segment snapshot was pinned as `{}`.
- **Fable's notes:** file-only facts; reflection order; no JSON `false`; a pre-existing culture-sensitive sort key.

The rulings are in `.claude/reviews/S149-TASK-14900-5a-rulings-c1.md` (R-1 … R-8). One fix-up absorbed all of them.

**M4: the `(unproven)` NOTEs**
- **Fable c1 N2: the `#nulls` lines depend on `NullabilityInfoContext`.**
  - Constructor and member order were made explicit (R-5). The populated lines do not depend on it.
  - Evidence that would prove it: a W1 or W3 red where a serialize fact fails while its replay fact stays green. That would mean the factory drifted, not the stored bytes.
  - Disposition: **settled, no drift:** the G-1 facts, serialize and replay alike, were green at CI-W1, CI-W2 and on .NET 10 at CI-W3 (C-1). *(Closed at Step 7a, W-3.)*
- **Fable c2: a frozen file could fail to *compile* when the compiler or xunit moves.**
  - Evidence that would prove it: a compile error or new analyzer warning under `Serialization/Goldens/` in the first W1 or W2 build.
  - Disposition: **settled, it did not happen:** every build through C-2 had 0 errors, and none of CI-W3's 146 warning sites is in a frozen file (re-checked: 0). *(Closed at Step 7a, W-3.)*

**M5 and M6.** No "Not built" item was overruled. Two review findings of missing machinery trace to the never-extras column: every map key with a *populated* instance, and the hash reached by its own fact. No shortcuts.

**Found, not fixed (R-7).** `PayrollExportManifest.SortKey` (`:33`) formats `Hours` and `Amount` with the host culture.
- **Orchestrator assessment: Low**, below the QUAL register's floor.
- The JSON bytes, and so the hash, are culture-invariant. Only the ordering key varies.
- Ordinal comparison sorts both `,` and `.` below the digits and below `|`. So the order is the same in practice: the golden's `3,1,0,2` holds under `da-DK` and under invariant culture.

### TASK-14901: the login pins (test-qa)

**Merge row**

| Item | Value |
|---|---|
| Branch | `worktree-agent-af39b926de57ee5cd` (pruned) |
| Build | 0 / 126 |
| 5α | PASS (c1 `d51c2d0b`, c2 `f4c8cfae`) |
| Security consult | GAPS → CLEAN-WITH-RESIDUALS (c2) |
| 5a reviewer | APPROVED (c3) |
| 5a Codex | APPROVED (c3) |
| Mutation sha | `f4c8cfae` |
| Merged | `b6efa4a2` |

**What it built.** `TokenPathPinTests.cs` (Regression, non-Docker) runs an in-memory host with the real `AddStatsTidJwtAuth`, and a probe that returns `GetActorContext()`.

| Fact | What it pins |
|---|---|
| L-1 | the legacy issuer |
| L-10 | `JsonWebTokenHandler` |
| L-2 | unmapped claim types; `Identity.Name` = `sub`; `IsInRole("local_hr")` = false |
| L-3 | wrong issuer |
| L-4 | wrong audience |
| L-7 | wrong key |
| L-8 | `alg none` |
| L-5 | expired 5 min ago → 401 |
| L-5b | expired 100 s ago → 401; detects a skew of two minutes or more |
| L-6 | expired 20 s ago → 200 |
| L-9a | the key-length minimum at issuance |
| L-9b | the key-length minimum at the validator, with hand-built tokens |
| L-12 | no `exp` → 401 |
| L-13 | `nbf` 10 min ahead → 401 |

`PasswordHashPinTests.cs` (Unit) is L-11, BCrypt: the seeded hash verifies, and new hashes use cost 11.

**Outcomes captured on the pre-refresh runtime, now frozen**
- **L-9a:** a 31-byte key throws; a 32-byte key mints.
- **L-9b:** a 31-byte key → 401, probe not reached; a 32-byte key → 200, probe reached.
- **L-12:** 401, probe not reached.
- **L-13:** 401, probe not reached.

**Mutations on `f4c8cfae`**
- M-5 → L-4 red. It was applied as `ValidateAudience = settings.Issuer == null`, because analyzer CA5404 blocks the literal `false` at compile time; Codex confirmed the expression is equivalent.
- M-6 → L-2 red, and L-1 and L-10 with it.
- M-7 → L-5, L-5b and L-13 red.
- M-7b (added by ruling) → only L-5b red.

Regression non-Docker went from 148 to 162.

**M1 and M2**

| Chain | Cycles | Cycle-1 findings |
|---|---|---|
| Codex | 3 | 1 / 4 / 0 |
| Fable 5.2 | 3 | 0 / 4 / 4 |
| 5α | 2 | PASS |
| Security consult | 2 | GAPS |

- **Codex's blocker:** a future `nbf` and a missing `exp` were unpinned.
- **Codex's four warnings:**
  - the skew bracket was loose;
  - `NameClaimType` was unpinned;
  - issuer and audience came from the environment;
  - L-6 had only a 30 s margin.
- **Fable's four warnings:**
  - L-5 sat on the library's 5-minute default;
  - the consult's case-sensitivity pin would freeze an outcome W1 is known to change;
  - the fix shapes;
  - the L-11 kind statements.

The rulings are in `.claude/reviews/S149-TASK-14901-5a-rulings-c1.md` (R-1 … R-9) and `-c2.md` (R2-1 … R2-4). Two fix-ups absorbed them.

**The case-sensitivity ruling (R-5), recorded here for W1**
- **The change.** IdentityModel 8 makes claim-*name* lookups case-sensitive (`CaseSensitiveClaimsIdentity`). The plan accepts this as a known change (P-4 point 7). It is safe because a census shows every lookup in `src` uses exact casing.
- **What the consult proposed.** A frozen pin, "a token with `Role` and `Sub` capitalised still resolves". That pin would have gone red at W1 with no legal way forward.
- **What is frozen instead.** Only the half that holds on both versions: claim *values* compare exactly.
- **Where the rest goes.** The miscased-name token becomes a **mandatory, non-frozen W1 fact in TASK-14903-T**, asserting the post-upgrade behaviour (plan "final + 1"; the consult asked for it to be mandatory).
- **Pre-upgrade behaviour,** from the consult and Fable's reading: such a token resolves today.

**M4: the `(unproven)` NOTEs**
- **Fable c1 N7, L-9a caught only `ArgumentException`.** **Closed by R-9**, which uses `ThrowsAny` with a control.
- **Fable c2 N2, L-11's cost pin assumes BCrypt 4.2.0 keeps cost 11.** The evidence is TASK-14907 running L-11 against 4.2.0. **Settled:** TASK-14907 found 74 members with 0 IL differences and `DefaultRounds = 11` in 4.2.0, and L-11 passed unedited, again on the `net10.0` asset at the W3 GATE. *(Closed at Step 7a, W-3.)*
- **Fable c2 N3, three facts minted already-expired tokens through the library.** **Closed by R2-3**: the tokens are hand-built now.

**The consult's residuals.** These are recorded as known limits of a test host, not as defects:
- the pin host has no real middleware stack and no policies;
- the `Testing` environment's in-memory key means the dev-fallback and fail-fast branches are not run;
- the production issuance path (`AuthEndpoints.cs:69`) is not run;
- the explicit issuer and audience mean the `?? "statstid"` defaults are not pinned;
- the L-9 literals detect movement but do not say which direction is safe, so the W1 and W3 consults judge.

**M5 and M6.** No "Not built" item was overruled. Several review findings of missing machinery trace to the never-extras column: the negative cases, and both minting handlers. No shortcuts.

### TASK-14902: CI hygiene (sweep, `CI workflows (cross-domain authorized)`)

**Merge row**

| Item | Value |
|---|---|
| Branch | `worktree-agent-a249d051642f33665` (pruned) |
| 5α | PASS |
| 5a reviewer | APPROVED (c1) |
| 5a Codex | — (not marked) |
| Merged | `90abdfa7` |

**What changed:** 24 lines in the three workflow files.
- `checkout` v4 → v7 (9 sites)
- `setup-dotnet` v4 → v6 (2)
- `setup-node` v4 → v7 (2)
- `setup-python` v5 → v7 (2)
- `upload-artifact` v4 → v7 (7)
- `node-version` '20' → '24' (2)

`dotnet-version: '8.0.x'` is untouched until W3. The Orchestrator confirmed every target tag upstream with `git ls-remote`.

**The review.** Fable read the upstream release notes for every major crossed and found no changed default or removed input that alters what a step does here:
- fetch depth and credentials;
- artifact names, hidden files and overwrite;
- no npm auto-cache, since `frontend/package.json` has no `packageManager`;
- the `engines` ranges admit Node 24.

**M1 and M2.** One cycle per chain.
- 5α: PASS.
- Fable: 0 B, 0 W, 4 N.

**M4: the `(unproven)` NOTEs**
- **N2: the gates check as much as before.** Disposition: **closed at CI-W0** (all six hold; see "CI-W0" below). The evidence, in order:
  1. every `@v7` and `@v6` step resolves;
  2. `setup-node` gives Node `v24.x` and prints no auto-cache line;
  3. `setup-dotnet` installs 8.0.x;
  4. the suite totals match the last green master run;
  5. the four artifacts are non-empty, and no step prints "No files were found";
  6. gitleaks and docs check out the full history.
- **N3: the two Claude workflows are not exercised by a master push.** Disposition: **closed at CI-W0, with a residual.** The planned evidence cannot arrive: "Claude Code Review" is disabled in the repository's settings, so no pull request fires it (see "CI-W0" below).

**Other notes**
- **N1:** the new `setup-dotnet` would reject today's `global.json` (`8.0.0` + `rollForward`) **if** it read the file. It does not, because `dotnet-version` is explicit, and W3 sets `10.0.100`, which is valid. No action.
- **N4:** `ROADMAP.md`'s "CI already warns that GitHub's Node 20 action runtime is deprecated" becomes stale. It is rewritten at close. `@types/node` moves in W4.

### Wave 0 GATE: master `c2c21fde`, after both merges and the plan's "final + 1"
- Build: 0 errors, 126 warnings.
- Unit: **1864** (1848 + 14 goldens + 2 L-11).
- DemoSeed: **180**.
- Regression `Category!=Docker`: **162** (148 + 14).
- FROZEN-CHECK line 1, the older pins against `df582c20`: prints nothing.
- The `Import` grep prints exactly one line.
- The version grep over the W0 frozen files prints nothing.
- `Directory.Build.props` is unchanged.
- CA2100 was not re-measured: the diff is test-only and contains no SQL.
- Both merged worktrees are pruned; `git worktree list` shows only the main checkout.

### CI-W0: green, so A0 = `719e7996`

*Plain language.* CI-W0 is the first check on GitHub's Linux machines. It runs every test, including the database tests that cannot run on this computer, with the new GitHub Actions and Node 24. It came back green. Its commit, `719e7996`, is now **A0**. The wave-0 pins are frozen from A0, and every later wave is checked against it.

- **The run:** `45997941910`. It ran as draft PR #71 on `ci/s149-w0` at `719e7996`; GitHub tested the merge commit `9322b699` onto `d092595f`. **All seven jobs are green.** PR #71 is closed unmerged, `ci/s149-w0` is deleted, and `origin/master` is still `d092595f`.
- **Suites, read from the trx files by name:**
  - Unit 1864 of 1864;
  - DemoSeed 180 of 180;
  - Regression **2992 of 2992**, with the Docker facts included and every fact executed: S148's 2978 plus wave 0's 14;
  - Smoke 10 of 10;
  - frontend: vitest 122 files and 1405 tests; e2e 7 passed.
- **The wave-0 pins in CI:** all 14 `TokenPathPinTests` facts (L-1 … L-13 with L-5b) passed by name. Unit has no failure, so G-1 … G-5 and L-11 passed too.
- **Build:** 0 errors and 126 warnings. CA2100 has 114 distinct sites against the ratchet's baseline of 115. The step prints its "count fell" warning, as it did at S148's close (see "Found, not fixed").

**TASK-14902's N2, settled: the gates check as much as before**
1. **Every new Action resolves.** `checkout@v7` in all 7 jobs, `setup-dotnet@v6` ×2, `setup-node@v7` ×2, `setup-python@v7` ×2, and `upload-artifact@v7` ×4.
2. **Node is v24.22.3** (npm 11.19.1), taken from the runner's tool cache. No cache-restore or cache-save line appears, which confirms there is no npm auto-cache.
3. **`setup-dotnet` installs SDK 8.0.428.**
4. **The suite totals match** S148's close run, plus wave 0's additions.
5. **Artifacts:**
   - `test-results` is 2.59 MB, three trx files;
   - `coverage-cobertura` is 307 KB;
   - `smoke-test-results` is 2.6 KB, 10 tests;
   - `lizard-ccn-report` holds a **0-byte** report, but S148's close run `45781374620` had the same 150-byte artifact, so the Actions bump did not cause it (see "Found, not fixed");
   - no step prints "No files were found".
6. **Full history:** gitleaks and docs both check out with `fetch-depth: 0`.

**Disposition:** closed. The Actions and Node 24 change nothing about what CI checks.

**TASK-14902's N3, settled differently than planned.** No pull request can exercise the two Claude workflows today:
- "Claude Code Review" is **disabled in the repository's settings** (`disabled_manually`); its last run was 2026-09-30.
- "Claude Code" runs only when a comment mentions `@claude`.

So PR #71 fired neither. **Disposition:** closed, with a residual. The new `checkout@v7` step in both files first runs when the owner re-enables the review workflow or mentions `@claude`. A failure there would block no other job.

**Found, not fixed (both in CI, neither caused by S149)**
- **The complexity report is empty.** `lizard src/ -l cs -C 15 --warnings_only` finishes in 0.1 s and writes nothing, here and at S148's close. So for at least one sprint the "Cyclomatic complexity report" job has been green while measuring nothing.
  - **Cause `(unproven)`:** lizard's C# language is named `csharp`, so `-l cs` probably selects no files. The evidence that would prove it: the same command with `-l csharp` prints functions.
  - **Disposition:** proposed for W5's CI change (TASK-14916), after W3, because the runtime move can change what lizard sees. This needs a "final + n" ruling at W5's dispatch.
- **The CA2100 ratchet baseline is one too high** (115, while the build shows 114). This is the step's own "ratchet down" warning, carried since S148.
  - **Disposition:** ratchet it at W5, after W3's build re-measures the count on .NET 10.

## Wave 1 and wave 4, in parallel

*Plain language.* Two independent tracks start from A0.
- **Wave 1** moves the login-token library alone, while the system still runs on .NET 8, so a broken login can have only one cause.
- **Wave 4** moves the frontend's tools and libraries. It works on its own branch, `s149/w4`, so the frontend changes stay out of master until both CI-W4 and CI-W3 are green. Each wave-4 task is reviewed and gated on that branch, and the branch merges once at the end.

### TASK-14903 + TASK-14903-T: the login-token library to IdentityModel 8.23.0, on .NET 8 (security; paired test-qa)

*Plain language.* Every request carries a login token, which Microsoft's IdentityModel library checks. It moves from 7.1.2 to 8.23.0, and its ASP.NET wrapper (JwtBearer) moves from 8.0.8 to 8.0.34. The move happens alone, while everything else stays on .NET 8, so any login difference has exactly one cause. All fifteen frozen login pins stayed green unedited, and no login decision changed.

The new library does change two things a careful observer can see. Both are named and accepted:
1. **Claim *names* are matched case-sensitively.** A token carrying `Role` instead of `role` no longer resolves. This was accepted in the plan (P-4 point 7), because every lookup in StatsTid uses the exact name: the census found 21 hits, all exact or not a lookup.
2. **A 401 for a wrong audience no longer repeats the token's audience back.** Before, the response's explanation line said `The audience 'someone-else' is invalid`; now it says `The audience '(null)' is invalid`. The refusal is identical, and nothing in StatsTid reads that line. The old text was reachable without a valid signature, so the new library's scrub is a hardening. The plan did not foresee this one: Codex found it at review, and the Orchestrator accepted it by ruling R-1. It is the sprint's **second known change**, recorded as plan "final + 2".

**Merge row**

| Item | Value |
|---|---|
| Branch | `worktree-agent-a9507258fcabb1c26`: `40bf9308` (14903), `673f42b6` (14903-T), fix-ups `66716a20` (c1) and `f1a3efbd` (c2) |
| Build | 0 errors / 126 warnings (no new warning; no NU19xx line) |
| 5α | PASS (c1, on the union) |
| Security check (P-4) | sourced re-issue (cycle 1: first written from memory, returned for sources); re-issued again after 5a c1 with sub-point 3b; plus an Orchestrator addendum (R2-6). `.claude/reviews/S149-TASK-14903-security-check.md` |
| 5a reviewer | c1 CHANGES-REQUIRED → c2 APPROVED-WITH-WARNINGS → **c3 APPROVED** (4 NOTEs on the records, applied) |
| 5a Codex | c1 CHANGES-REQUIRED → c2 APPROVED → **c3 APPROVED** (2 NOTEs on the records, applied) |
| Mutation shas | M-CS at `673f42b6`; M-CH and M-PS at `66716a20` |
| Merged | **`43d29385`** (`--no-ff` onto `8510d958`) |

**What changed**
- `src/Auth/StatsTid.Auth/StatsTid.Auth.csproj`:
  - JwtBearer 8.0.8 → **8.0.34**;
  - explicit `Microsoft.IdentityModel.Protocols.OpenIdConnect` **8.23.0** and `System.IdentityModel.Tokens.Jwt` **8.23.0**, which pull in the rest of the family.
  - `dotnet list package --include-transitive` shows all seven family packages at 8.23.0 in all ten projects that resolve them.
- `tests/StatsTid.Tests.Unit/StatsTid.Tests.Unit.csproj:15`: JwtBearer → 8.0.34. One version across the graph, else NU1605.
- `tests/StatsTid.Tests.Smoke/StatsTid.Tests.Smoke.csproj:14`: JsonWebTokens 7.5.1 → 8.23.0, so the Smoke helper mints with the production library.
- **No `.cs` file in `src` changed.** `JwtValidationSetup.cs` and `JwtTokenService.cs` needed nothing.
- **Three new non-frozen pins,** under `tests/StatsTid.Tests.Regression/Security/`:
  - `CaseSensitiveClaimNamesTests` (1 fact): a token with `Sub` and `Role` capitalised authenticates, but resolves neither claim.
  - `TokenChallengeHeaderTests` (15 facts): the whole `WWW-Authenticate` header for each listed refusal shape, asserted on the raw header.
  - `IssuedTokenPayloadShapeTests` (1 fact): the issued token's 11 keys and their JSON kinds, which the browser decodes.

  The header file's docstring says that a red after a later library move means "report and rule". The plan's "final + 2" row applies the same rule to the payload file, whose own docstring does not repeat it.

**Measured**
- Regression `Category!=Docker`: 162 → **179** (1 + 15 + 1 new facts).
- Unit: **1864** (unchanged).
- **Old-library run.** The same test files were run against IdentityModel 7.1.2 + JwtBearer 8.0.8 at `780d0dcf`, with the versions confirmed from `project.assets.json`. Exactly three facts differ:
  - `L4_WrongAudience` and `Kid_WrongKey_WrongAudience`: the old text is `The audience 'someone-else' is invalid`;
  - `CaseSensitiveClaimNamesTests`: the old library resolved the miscased claims, with Actual `"LOCAL_HR"`.

  Every other header text and the payload shape are identical on both.
- **Mutations:**
  - M-CS: the `UseClaimsIdentityType` switch turns the case fact red.
  - M-CH: `IncludeErrorDetails = false` turns 13 of 14 header facts red, and `NoToken` correctly stays green. This was run at `66716a20`, when the file had 14 facts. The 15th, `NbfAfterExp_LifetimeInvalid` (added at `f1a3efbd`), also asserts an `error_description`, so it would go red too. That is by argument; M-CH was not re-run.
  - M-PS: `scopes` issued as a string turns the payload fact red on its kind.

**Rulings.** Cycle 1 is `S149-TASK-14903-5a-rulings-c1.md` (R-1 … R-7); cycle 2 is `-c2.md` (R2-1 … R2-6).
- **R-1:** the second known change, described above. Fix (a) was the header pins with the old-library run; fix (b) was P-4 sub-point 3b.
- **R-2:** the census count corrected to 21. "Dead fallback" became "unused by our issuer".
- **R-3, SEC-074 (new, Low):** the 401 still repeats a wrong *issuer* on both library versions, and a caller with any key can choose that text. A double quote in it closes the quoted description, so the caller can add header parameters (source-traced). This is pre-existing and registered, not fixed: S149 changes no behaviour beyond its named changes.
- **R-4:** the issued-payload shape is pinned.
- **R-5:** the case fact's "the old library resolved both claims" is now measured, not inferred.
- **R-6:** `JwtBearerHandler.cs` is byte-identical at aspnetcore `v8.0.8`, `v8.0.34` and `v10.0.0`. So the challenge texts can move at W3 only through IdentityModel, which is already 8.23.0. The W3 security consult re-hashes at the tag it takes.
- **R-7, found, not fixed (Low):**
  - The browser's copy of the scope list is always empty. `frontend/src/lib/jwt.ts` treats `scopes` as a JSON string, but the token carries an array, so `parseScopes` falls back to `[]`.
  - Nothing reads it today (`useAuth().scopes` has no consumer).
  - Whoever first uses scopes in the UI must fix `parseScopes`.

**M1 and M2**

| Chain | Cycles | Cycle-1 findings |
|---|---|---|
| Codex | 3 | 1 / 0 / 1 |
| Fable 5.2 | 3 | 1 / 0 / 5 |
| 5α | 1 | PASS |
| Security check (P-4) | 3 issues | returned once for sources, re-issued once for 3b |

**M4: the `(unproven)` NOTEs**
- **Fable c1, the browser decodes the payload, unpinned:** closed by R-4. The shape is identical on both libraries.
- **Fable c1 and SEC-074, a control character in the echoed issuer might turn a 401 into a 500 on Kestrel:** open, on the register. The evidence would be one request against a real Kestrel host.
- **Fable c2, the parsed header might hide whitespace:** closed by R2-5. The raw and parsed headers never differed.

**M5 and M6.**
- No "Not built" item was overruled.
- One shortcut is reported, not marked in code because no `.cs` changed: issuance stays on the legacy `JwtSecurityTokenHandler`, which is supported and not obsolete in 8.23.0. It is a "revisit before production" line in P-4 point 6.
- Review findings that trace to missing machinery: the header channel. P-4's template had no line for "observable side channels of a refusal". The W3 consult's re-read now includes 3b.

### Wave 1 GATE: master `43d29385`, after the merge
- Build: `dotnet build StatsTid.sln -m:2 --no-incremental` gives 0 errors and **126 warnings**. That is unchanged, with no NU19xx line. SDK 8.0.423 (`dotnet --version` at the root).
- CA2100: **114** distinct sites, unchanged.
- Unit: **1864**.
- DemoSeed: **180**.
- Regression `Category!=Docker`: **179** (162 + 17).
- FROZEN-CHECK:
  - line 1 (the older pins against `df582c20`) prints nothing;
  - line 2 (the W0 pins against A0 `719e7996`) prints nothing;
  - line 3 prints exactly one `Import` line.
  - The version grep over the W0 frozen files prints nothing.
- The wave-1 worktree and its branch are pruned. Disk: 7.9 GB free.
- **CI-W1 is next,** on a throwaway branch and draft PR, before wave 2 merges anything.

### CI-W1: green

- **The run:** `46037401544`, on draft PR #72 (`ci/s149-w1` at `1bdc39db`, master after the wave-1 records). **All seven jobs are green.** PR #72 is closed unmerged, and the branch is deleted.
- **Suites, read from the trx files by name:**
  - Unit 1864;
  - DemoSeed 180;
  - Regression **3009 of 3009**: CI-W0's 2992 plus wave 1's 17, Docker facts included;
  - Smoke 10. The Smoke helper now mints with JsonWebTokens 8.23.0, so the composed stack accepts library-8 tokens end to end;
  - vitest 122 / 1405;
  - e2e 7.
- **The new pins, by name:**
  - `TokenPathPinTests` 14/14;
  - `CaseSensitiveClaimNamesTests` 1/1;
  - `TokenChallengeHeaderTests` 15/15;
  - `IssuedTokenPayloadShapeTests` 1/1.
- **Build:** 0 errors and 126 warnings. CA2100 has 114 distinct sites, against the ratchet's baseline of 115, the known W5 item.
- **Wave 2 is unblocked:** TASK-14904 and TASK-14905 are dispatched.

### TASK-14912: the frontend toolchain (ux), accepted on `s149/w4`

**Merge row**

| Item | Value |
|---|---|
| Branch | `s149/w4` (worktree `StatsTid-s149-w4`), commit `5db63311` on A0 |
| Gate on the branch (Orchestrator, after the agent's clean `npm ci`) | tsc 0 · lint 0 · typecheck:e2e 0 · build 0 (301 modules) · vitest **122 files / 1405 tests**, nothing skipped (738 s locally) |
| 5α | PASS (c1) |
| 5a reviewer | APPROVED-WITH-WARNINGS (c1); dispositions in `S149-TASK-14912-5a-rulings-c1.md` |
| 5a Codex | — (not on this task's checklist) |
| M-9 | red at `5db63311`: `useForest.ts 89:11 error … no-restricted-syntax` (the no-`as` rule) |
| Accepted | on `s149/w4` at `5db63311`. Master merge comes with the whole branch. |

**What changed.** Only `frontend/package.json` and `package-lock.json`:
- vite 5 → **8.4.0**;
- @vitejs/plugin-react → **6.3.0**;
- vitest 4 → **5.1.2**;
- jsdom → **30.1.3**;
- @types/node → **24.19.4**;
- eslint 9 → **10.15.0**;
- @typescript-eslint/parser → **8.74.0**;
- TypeScript **held at 5.9.3**.

No config file needed a change. The lockfile went from 413 to 304 entries: Vite 8 builds with rolldown and Lightning CSS instead of rollup and esbuild. Install scripts dropped from four to two (fsevents only).

**Measured**
- Vitest: 122 / 1405 before and after.
- Wall time locally: 829 s before and 613 s after (the agent's runs), and 738 s on the Orchestrator's re-run. All of these were on a loaded machine; CI-W0 took 133 s.
- **`npm audit` (lockfile only) went from 21 advisories (1 critical: vitest; 10 high) to 6.** The 6 that remain:
  - the react-router family, which TASK-14914 replaces;
  - js-yaml, through openapi-typescript 7.13.0, which is already at its latest version;
  - brace-expansion 2.0–2.1.6.

  The plan's AC-V3 records whatever is still open at C-1.

**What the review established.**
- **Lint checks exactly what it did before:**
  - the same 34 files;
  - identical rule configurations, compared by hash;
  - all four rule families bite on ESLint 9 and 10 alike, so the check goes beyond M-9's single rule.
- **Vitest's defaults changed in two ways, neither weakening a test:**
  - `clearMocks` is now on by default (R-3; the eight `beforeAll` hooks only set a time zone);
  - the default reporter is now `minimal` (R-4).

**Rulings** (`S149-TASK-14912-5a-rulings-c1.md`)
- **R-1, a consequence of Vite 8: the oldest browsers the built app supports moved from 2020-era to early-2023 versions.** The new floor is Chrome and Edge 111, Firefox 114 and Safari 16.4; Vite 5's was Chrome 87 and Safari 14.
  - No product document states a browser requirement; the tenders ask only for "browser-based" access.
  - The new floor is three years behind current browsers, and the owner asked for current tooling.
  - So the floor is **accepted and recorded**, and `docs/FRONTEND.md` gets a "Supported browsers" line at close.
  - Reported to the owner. Keeping the old floor is a one-line `build.target` setting.
- **R-2: no gate runs the *built* app.** The browser tests drive the development server.
  - CI-W4's evidence branch runs the browser journeys a second time against `vite build` + `vite preview`, as an EVIDENCE-ONLY patch, and W4 merges only with that evidence.
  - A ROADMAP backlog row asks for this in master CI.
  - The stale "`vite preview` has no proxy" text is fixed: `FRONTEND.md:278` at close, and `playwright.config.ts:7` in TASK-14915's brief.
- **R-5:** Vite's warning about loading the config file natively is about a future major. It is deferred, with a ROADMAP row that prefers renaming to `.mts`.
- **R-7:** the later wave-4 tasks re-check the seven toolchain versions after their `npm install`.

**M1 and M2**
- 5α: 1 cycle, PASS.
- Fable 5.2: 1 cycle, with 0 blockers, 2 warnings and 6 notes.

**M4: the `(unproven)` NOTEs**
- **N-1, `clearMocks`:** the evidence that would prove a weakened test is a `not.toHaveBeenCalled()` whose offending call happens in `beforeAll` or at module scope. The reviewer found none. **Closed, recorded.**

**M5 and M6.** No "Not built" item was overruled. No shortcuts.

**Found, not fixed (Low, below the QUAL floor)**
- `eslint.config.mjs:102` lists `src/hooks/useFlexBalance.ts`, which does not exist.
- `vite.config.ts` is in no tsconfig, so a renamed `test:` option would not fail `tsc`.
- The report's line about an esbuild postinstall warning describes the pre-change install, not the committed lockfile.

### TASK-14913: the React 19 family (ux), accepted on `s149/w4`

*Plain language.* React, the library the whole frontend is built on, moved from 18 to 19. With it moved its type definitions, the testing helpers, the six Radix building blocks (dialogs, menus, selects, tabs, toasts, tooltips) and the font package. Nothing the app uses was removed in React 19, so no app code changed, and all 1405 tests pass.

The review found two things worth knowing:
1. **On first visit, the loading placeholder for an on-demand page now stays at least about 300 ms.** That is React 19's deliberate anti-flicker rule, where React 18 swapped in the page as soon as its code arrived. The router move (TASK-14914) changes the same behaviour again, so the owner rules on the combined result at the end of wave 4. This touches the open performance finding F6.
2. **One safety test stopped catching the bug it was written for.** QUAL-241's test caught a revert of its fix every time on React 18 (6 of 6), and never on React 19 (0 of 6). React 19 now finishes ordinary updates inside the same step as the commit. Two incidental triggers on Skema close the timing gap the bug needed, either one alone: a same-value state reset in the page itself, and a Radix component's mount. So the bug cannot occur today, but nothing would notice if the gap reopened. The test is kept, labelled honestly, and QUAL-285 records when to re-arm it.

**Merge row**

| Item | Value |
|---|---|
| Branch | `s149/w4`: `35a8c8eb`, then comment fix-ups `c6627455` (c1) and `466cf5b4` (c2) |
| Gate on the branch | agent: tsc, lint, typecheck:e2e and build all 0; vitest **122 / 1405** after a clean `npm ci`, with 0 `Warning:`/`act(` lines before and after. Orchestrator at `35a8c8eb`: tsc, lint, typecheck:e2e and build all 0 (302 modules). Fix-ups are comment-only; single file `SkemaPage.test.tsx` 79/79 |
| 5α | PASS (c1, 7 of 7) |
| 5a reviewer | c1 APPROVED-WITH-WARNINGS → c2 CHANGES-REQUIRED (the comment's cause) → **c3 APPROVED** |
| 5a Codex | — (not on this task's checklist) |
| Accepted | on `s149/w4` at **`466cf5b4`**. Master merge comes with the whole branch. |

**What changed**
- `frontend/package.json` and `package-lock.json`:
  - react and react-dom **19.3.1**;
  - @types/react **19.3.3**, @types/react-dom **19.3.0**;
  - @testing-library/react **16.3.3**, user-event **14.6.13**, jest-dom **7.0.1** (8 held, young);
  - Radix dialog **1.3.1**, dropdown-menu **2.2.1**, select **2.4.1**, tabs **1.2.1**, toast **1.3.1**, tooltip **1.4.1**;
  - @fontsource/ibm-plex-sans **5.3.0**.
- Test comments only, in `staleResponseGuard.test.ts:3`, `:122-123` and `SkemaPage.test.tsx:887`ff. No executable line, expected value or `setup.ts` changed. The toolchain stayed locked, per TASK-14912's R-7.
- **The census of React 19 removals:** 20 hits, none a removed API.

**Rulings** (`S149-TASK-14913-5a-rulings-c1.md`: R-1 … R-5, "R-3, continued", and Cycle 2 R2-1 … R2-3)
- **R-1:** the ~300 ms placeholder hold (`FALLBACK_THROTTLE_MS`). Recorded now; the **owner rules at W4's end** on the combined React 19 + React Router 8 behaviour (F6). TASK-14914's brief was extended to describe it.
- **R-2: the Radix minors' small visible defaults, accepted.**
  - A dialog's overlay closes on click release, not on press.
  - `aria-describedby` and `aria-labelledby` are emitted only when a Description or Title exists.
  - Tooltip's role now sits on the visible content.
  - Toast updates run in a transition.
- **R-3 and R2-1, R2-2: the QUAL-241 pin.**
  - Measured: 6 of 6 red on React 18.3.1 (an A0 worktree, junctioned to the main checkout's install) and 0 of 6 on 19.3.1. A revert run over the whole file leaves 79 of 79 green.
  - The cause is React 19's end-of-commit sync flush, which also renders Default-lane updates (`react-dom-client.development.js:1151` against React 18's `:5339-5342`), plus either trigger: `SkemaPage.tsx:518` or the Radix Presence mount. The pin is red 4 of 4 only with both triggers removed (Fable c2, by in-memory transform).
  - **Labelled `⚠ NON-DISCRIMINATING under React 19 as this page is built today`,** with a "revisit when" list.
  - **QUAL-285 registered (M).** QUAL-241's row points to it.
- **R2-3: Vitest 5 caches transformed modules on disk.** Every later frontend mutation runs with `VITEST_FS_MODULE_CACHE=false`, and no probe edits `node_modules`. Fable verified that the probe's two temporary `node_modules` edits were restored exactly, sha512 against the lockfile.
- **R-4:** vitest wall time locally went from 579 s to 747 s. Uninvestigated; compared at CI-W4.
- **R-5:** the docs still say React 18 (`ARCHITECTURE.md:138`, `:179`, `FRONTEND.md:5`), and are fixed at close (O-6).

**M1 and M2**
- 5α: 1 cycle, PASS.
- Fable 5.2: 3 cycles; cycle 1 had 0 blockers, 1 warning and 4 notes.

**M4: the `(unproven)` NOTEs**
- **Fable c1, the `SkemaPage.test.tsx:887` provenance:** became R-3 and was proven (the pin went quiet). Closed by the label and QUAL-285.
- **Fable c1, the wall-time rise:** open until CI-W4.
- **Fable c2, whether the fix has any discriminating pin:** proven none (79 of 79). Closed, QUAL-285.
- **Fable c3, "cannot occur" on later data commits:** open. Only the first commit was measured, and QUAL-285 now says so.

**M5 and M6.** No "Not built" item was overruled. No shortcuts.

### TASK-14914: react-router 8.5.3 replacing react-router-dom 6.30.3 (ux), accepted on `s149/w4`

*Plain language.* The router, the part of the frontend that maps addresses to pages, moved from React Router 6 to 8. Version 8 removed the old `react-router-dom` package, so all 60 references moved to `react-router`: 54 imports, 4 test mocks and 2 comments. Every page sits at the same address and behaves the same, and all 1405 tests pass. The router's three moderate security advisories are gone, and `npm audit` went from 6 findings to 3.

Version 7 switched on a behaviour that could have changed what users see: every navigation runs in a React "transition", which can keep the old page on screen while the next one loads. The first report concluded exactly that. Fable's review found it does **not** happen in this app. The error boundary around the page area is keyed on the address (`RouteErrorBoundary.tsx:82`), so every navigation starts a fresh loading boundary, and the placeholder shows as before. A re-measurement with the real layout confirmed it. So the router changes nothing a user sees. The only loading change in wave 4 is React 19's ~0.3 s placeholder hold, which the owner ruled on (below).

**Merge row**

| Item | Value |
|---|---|
| Branch | `s149/w4`: `a7bcf496`, then the comment fix-up `f8dbd39e` |
| Gate on the branch | agent: tsc, lint, typecheck:e2e and build all 0; vitest **122 / 1405** after a clean `npm ci`, with the cache off. The fix-up is comment-only (tsc and lint 0) |
| 5α | PASS (c1, 7 of 7) |
| 5a reviewer | c1 CHANGES-REQUIRED (the lazy-route description) → **c2 APPROVED** |
| 5a Codex | — (not on this task's checklist) |
| Accepted | on `s149/w4` at **`f8dbd39e`**. Master merge comes with the whole branch. |

**Rulings** (`S149-TASK-14914-5a-rulings-c1.md`)
- **R-1:** the comment at `AppLayout.tsx` now says why the placeholder shows on navigation: the boundary's key. It also warns that changing the key changes the behaviour. The report's rows were corrected:
  - in declarative mode `navigate()` returns nothing;
  - a new 8.3.1 row: a cross-origin `navigate()` or `<Navigate>` throws. Every StatsTid call site starts with `/`, so it has no effect.
- **R-2:** the other transition effects were measured and are benign: the nav highlight moves with the content, there is no duplicate history entry, the later click wins, and the error card is unchanged. Login → shell is (unproven) until CI-W4's `login.spec.ts`.
- **R-3:** `docs/FRONTEND.md:7` ("react-router-dom v6") is fixed at close.

**M1 and M2**
- 5α: 1 cycle, PASS.
- Fable 5.2: 2 cycles; cycle 1 had 1 blocker, 0 warnings and 4 notes.

**M4: the `(unproven)` NOTEs**
- **The login → shell transition on the real app** (the calendar gate in `RequireAuth.tsx`): open until CI-W4.

**M5 and M6.** No "Not built" item was overruled. No shortcuts.

### Owner ruling OR-F6 (2026-11-29): the loading placeholder under React 19, "Accept + follow-up"

Asked by AskUserQuestion after the prose explanation, once TASK-14914's review had settled the facts. The ruling covers React 19's minimum ~0.3 s hold of the empty route placeholder, which applies only when a page's code is not yet loaded: on first load and on each page's first visit in a session.
- **Accepted** as React's intended anti-flicker behaviour, and recorded on performance finding F6, dated 2026-11-29.
- **Follow-up:** preload every page's code after login, so first visits are instant too. This is queued as F6's leading candidate remedy (ROADMAP § 2, Usability) for a later sprint.

S149 stays a no-behaviour-change sprint. The real-bundle figure comes from CI-W4's preview run.

## Wave 2: the other libraries, still on .NET 8

*Plain language.* Wave 2 moves the remaining libraries one task at a time, while the runtime stays on .NET 8:
- the database driver (Npgsql);
- the API-description generator (Swashbuckle);
- the test tools;
- the password-hashing library.

Each move's risks are checked on its own. Wave 3 then moves only the runtime.

### TASK-14904 + TASK-14904-T: the database driver Npgsql 8.0.3 → 10.0.4 (backend-infrastructure; paired test-qa)

*Plain language.* Every database read and write goes through Npgsql. Npgsql 10 changed one thing that could silently change values: a `date` or `time` column read "untyped" (without saying which .NET type is wanted) now comes back as a different .NET type.
- **Production code (`src`, `tools`):** every untyped read was checked, 101 of them, and **none reads a date or time column**. The typed date and time conversion code is identical between the two versions, compared in the library source.
- **The tests:** 12 untyped date reads would have broken, 9 of them by crashing. Each now reads the date with an explicit type, and **no expected value changed**.
- **Npgsql 10 also renamed its tracing labels.** So the S106 performance guard, which counts database round-trips, would have counted zero and passed two of its limits vacuously. It now uses the new labels, and every measured block also asserts the count is above zero.

**Merge row**

| Item | Value |
|---|---|
| Branch | `worktree-agent-af3e57ea7bd5df68e`: `d7f406b7` (14904), `ce2d2aae` (14904-T); a census addendum, report only |
| Build | 0 errors / 126 warnings; CA2100 114; no NU16xx/NU19xx; `--vulnerable` clean |
| 5α | PASS (c1, union) |
| 5a reviewer | APPROVED-WITH-WARNINGS (c1); the warning (census arithmetic) closed by the addendum, Orchestrator-verified (610 at `d7f406b7`, 601 at `ce2d2aae`) |
| 5a Codex | APPROVED (c1) |
| Mutation | the `count > 0` mutation runs on CI (`ci/s149-w2-mut`, beside CI-W2; ruling R-2) |
| Merged | **`cb26e557`** |

**What changed**
- Npgsql 10.0.4 in `src/Infrastructure/…/StatsTid.Infrastructure.csproj`, the Regression and Smoke test csproj, and `tools/StatsTid.DemoSeed`. It sits in one version across 11 projects.
- Three "Npgsql 8 maps…" comments are now version-free. The infinity workaround stays: Npgsql 10 still converts `±infinity` by default (`PgSerializerOptions.cs:57`).
- 10 test files read their `date` columns with `GetFieldValue<DateOnly>`.
- `S106SeedScalePerfTests.DbCommandCounter` now filters on `server.port` and `db.query.text`, counts command spans only (it excludes Npgsql 10's new connection-open spans), and asserts `count > 0` beside FOREST, ROSTER, SEARCH and TILE-COUNT.

**The census (AC-N1)**
- **`src`/`tools`:** 101 hits; (a) 0.
- **`tests`:** 610 hits = 12 (a) fixed + 1 (a′) + 597 (b).
  - The (a′) hit is `EndExclusiveMigrationTests.cs:248`. Its text form changes, but the comparison is snapshot against snapshot, so its meaning does not.
- **The breaking changes** of Npgsql 9.0 and 10.0 are classified item by item. Two apply:
  - `Connection Lifetime` now defaults to 1 hour. StatsTid holds no session state: every advisory lock is transaction-scoped.
  - A harmless Kerberos log line on Linux.

**Rulings** (`S149-TASK-14904-5a-rulings-c1.md`, R-1 … R-5)
- **R-1:** the census addendum.
- **R-2:** the counter's edge cases are recorded. On port 5432 the counter fails loudly, never vacuously. The connection-span filter has no pin of its own; that is accepted. The `count > 0` mutation runs on CI.
- **R-3:** GSS probing per connection open is checked at CI-W2 (wall-clock against CI-W1).
- **R-4:** AC-N2 and AC-N3 are met only with CI-W2's run id.
- **R-5:** `ADR-040:105` still says "Npgsql 8", and is fixed at close.

**M1 and M2**
- 5α: 1 cycle.
- Codex: 1 cycle; cycle-1 findings 0 blockers / 0 warnings / 2 notes.
- Fable 5.2: 1 cycle; cycle-1 findings 0 blockers / 1 warning / 4 notes.

**M4: the `(unproven)` NOTEs**
- Codex: port-5432 reachability. **Open,** recorded; the failure is loud.
- Fable: the connection-span filter has no pin. **Accepted residual.**
- Fable: the GSS-probe cost. **Open until CI-W2.**

**M5 and M6.** No "Not built" item was overruled. No shortcuts.

**GATE after the merge** (`cb26e557`):
- build: 0 errors / 126 warnings; CA2100 114;
- Unit 1864, DemoSeed 180, Regression `Category!=Docker` 179;
- FROZEN-CHECK: lines 1 and 2 print nothing, and line 3 prints one line.
- The worktree is pruned. **TASK-14906 is dispatched.**

### TASK-14905 + TASK-14905-T: the API-description generator Swashbuckle 6.6.2 → 10.3.1 (backend-infrastructure; paired test-qa)

*Plain language.* `docs/api/openapi.json` describes StatsTid's API. The frontend's typed client is generated from it, so it is the contract between backend and frontend. Swashbuckle writes it. Version 10 rests on a rewritten object model (Microsoft.OpenApi 2), so our filter that marks response fields `required` or `nullable` had to be rewritten.

**The document came out the same, with two allowed differences:**
- the OpenAPI patch version, `3.0.1` → `3.0.4` (AL-1);
- a top-level list of tag names that Swashbuckle 10 now adds on purpose (AL-2).

AL-2 was **accepted by Orchestrator ruling as an exact-value allow-list entry.** Only that exact list passes the comparison, and any other change to tags still fails it. The frontend types regenerated from the new document are **identical**.

The filter's 14 unit tests were translated one for one. Each can still fail, including on shapes the real document does not contain. Two of them needed re-arming, because Swashbuckle 10 now marks nullable number elements by itself:
- the scalar rule is still caught, by its `string?` fact;
- the nested-list fact now uses a `string?` element.

**Merge row**

| Item | Value |
|---|---|
| Branch | `worktree-agent-ae0ced40add456733`: `78596a3e` and `d96ea7e9` (14905); `d907816c`, `62dcb4a1` and `e8f6252c` (14905-T) |
| Build | 0 errors / 126 warnings; CA2100 114; build-time document generation stays off (`OpenApiGenerateDocumentsOnBuild=false`) |
| 5α | PASS (c1, union) |
| 5a reviewer | APPROVED-WITH-WARNINGS (c1); the warning (AL-2's record) closed by this entry and the plan corrections |
| 5a Codex | APPROVED (c1) |
| Mutation tip | `e8f6252c` (first run `62dcb4a1`): M-8, M-8a … M-8i, M-8g2 |
| Merged | **`717c0786`**; REGEN `2de18023` |

**AL-2: the ruling** (`S149-TASK-14905-rulings-stop.md` R-1; plan "final + 3")
- Swashbuckle 10.3.1 declares `"tags": [{"name": "StatsTid.Backend.Api"}]` (`SwaggerGenerator.cs:539-556`). Every operation already carried that tag.
- No path, operation, parameter or schema changes, and no consumer reads it: `check_openapi_sync.py`, `check_openapi_convention.py`, `SpecRuntimeMatcherTests` and openapi-typescript were checked.
- `compare-openapi.mjs` drops `/tags` only when the base lacks it and the new document has exactly that value. Fable verified that renamed, extra, described or empty tag lists, and a changed per-operation tag, all still fail.
- The alternative was rejected: stripping the list in code would only hide a library change.

**REGEN** (at the merge, Orchestrator):
- `dotnet run … -- --openapi` rewrote `docs/api/openapi.json`.
- **P-3 (i)** against `df582c20`: exit 0 (116 paths, 227 schemas). The textual diff is exactly AL-1 and AL-2.
- **P-3 (ii)**: `npm run gen:api` gives an `api-types.ts` diff against `df582c20` that is empty, ignoring line endings. The file was restored, not committed, because its only difference was line endings.

**Rulings**
- **STOP rulings** (`S149-TASK-14905-rulings-stop.md`):
  - R-1: AL-2.
  - R-2: `Program.cs:2`'s `using` (required by 2.x).
  - R-3: Swashbuckle 10 marks `decimal?` items itself.
  - R-4: a false `Program.cs` comment is fixed. The inert `Mvc.JsonOptions` line is recorded (Low). The PAT-012 S120 text is due at close.
- **-T STOP ruling** (`S149-TASK-14905-T-rulings-stop.md` R-T1): the nested-items fact is re-armed with a `string?` element, and M-8g is now red.
- **Cycle 1** (`S149-TASK-14905-5a-rulings-c1.md`):
  - R-1: AL-2 recorded here, and the plan corrected at four places.
  - R-2: REGEN.
  - R-3: **found, not fixed (Low).** `MarkNullable`'s untyped-element arm (`ResponseStrictTypesFilter.cs:392-393`) has no pin. No such member exists today, and a pin would need a new fact.
  - R-5: the description now follows the minimal-API JSON options. PAT-012 gets a sentence at close.
  - R-6: mutation shas.

**M1 and M2**
- 5α: 1 cycle.
- Codex: 1 cycle; cycle-1 findings 0 blockers / 0 warnings / 1 note.
- Fable 5.2: 1 cycle; cycle-1 findings 0 blockers / 1 warning / 4 notes.
- Two pre-review STOP rulings: AL-2 and R-T1.

**M4: the `(unproven)` NOTEs**
- Fable: a later naming-policy change would make the filter skip members. **Open,** recorded for PAT-012.

**M5 and M6.** No "Not built" item was overruled. No shortcuts.

**GATE after the merge** (`717c0786` + REGEN):
- build: 0 errors / 126 warnings; CA2100 114;
- Unit 1864, DemoSeed 180, Regression `Category!=Docker` 179;
- FROZEN-CHECK clean.

### TASK-14906: the test tooling (test-qa)

*Plain language.* The tools that find, run and host the tests moved to their newest xunit-2 versions:
- xunit 2.9.3, its runner 4.0.1, the test SDK 18.12.0 and coverlet 10.1.1;
- Testcontainers 4.17.0, which starts a real PostgreSQL in Docker for the database tests.

The 18 database fixtures now name their image in the builder's constructor (`postgres:16-alpine`, as before). Two old vulnerability workarounds (explicit pins) came out, because the new tools no longer pull in the vulnerable packages; the vulnerability scan is clean without them. **The same tests are found and pass:** Unit 1864, DemoSeed 180, Regression non-Docker 179, before and after. The Docker-gated total is checked at CI-W2.

**Merge row**

| Item | Value |
|---|---|
| Branch | `worktree-agent-a4dfce38635d34ca9`: `64e45aa6` |
| Build | 0 errors / **150** warnings = 126 + 24 new xunit.analyzers (xUnit2031 ×21, xUnit2029 ×2, xUnit2030 ×1); CA2100 114; `--vulnerable` clean in all four test projects |
| 5α | PASS (c1) |
| 5a reviewer | APPROVED-WITH-WARNINGS (c1); the warning (SEC-026's record) closed by a dated note |
| 5a Codex | — (test-only; the count check is its guard) |
| Merged | **`0c8db9c5`** |

**Rulings and records**
- **SEC-026** gets a dated note. The explicit SSH.NET override is gone; Testcontainers 4.17.0 floors SSH.NET at the patched 2026.0.0, and CI's vulnerable gate stays the guard.
- **QUAL-286 is registered (M)** for the 24 analyzer warnings, per NR-4 (a). Fable read every xUnit2029/2030 site: all are style, and none hides a weaker test.
- **Fable read the release notes the agent skipped:** xunit 2.6–2.9.3, runner 2.5.4–4.0.1, coverlet 8–10.1.1 and Testcontainers 4.0–4.17. It found no mechanism that would discover fewer tests. Coverage still collects under coverlet 10, run locally: 1,419 classes. Testcontainers' wait strategy, connection string and defaults are unchanged at source.

**CI-W2 must show** (Fable's NOTEs):
- Regression Total = CI-W1's 3009 + 0 new facts (14904-T and 14905-T add none to Regression), with Skipped 0 and Failed 0; Unit, DemoSeed and Smoke totals equal to CI-W1's;
- the "Collect coverage" step **succeeding in its own log**, with an `Attachments: …coverage.cobertura.xml` line, and the `coverage-cobertura` artifact near CI-W1's 307,400 bytes. That step is `continue-on-error`, so a green job alone proves nothing;
- no `ContainerNotRunningException` and no Docker API-version errors.

Coverage percentages will shift for tool reasons (coverlet 10.1 counts records and auto-properties differently), so S149's baseline is not comparable with S148's.

**M1 and M2**
- 5α: 1 cycle.
- Fable 5.2: 1 cycle; cycle-1 findings 0 blockers / 1 warning / 5 notes.

**M4: the `(unproven)` NOTEs**
- Fable: since Testcontainers 4.2.0, host ports are no longer bound to IPv4 only, so cross-fixture IPv6 confusion is possible. **Open**; CI-W2 would show it as "relation does not exist" or foreign rows.

**M5 and M6.** No "Not built" item was overruled. No shortcuts. The agent did not read the release notes its brief named; Fable did, so the gap is closed, and this is recorded under M6.

**GATE after the merge** (`0c8db9c5`):
- build: 0 errors / 150 warnings (126 + 24 analyzers); CA2100 114;
- Unit 1864, DemoSeed 180, Regression `Category!=Docker` 179;
- FROZEN-CHECK clean, with line 3 now at `:21` (the pins above it were removed; the import line itself is byte-identical).

### TASK-14907: the password-hashing library BCrypt.Net-Next 4.1.0 → 4.2.0 (backend-infrastructure)

*Plain language.* Login passwords are stored as BCrypt hashes. The library moved from 4.1.0 to 4.2.0, and **nothing about hashing changed:**
- the compiled hashing code is identical, method by method;
- new hashes still use cost 11 and the `$2a$` format;
- every existing hash still verifies.

The only change is packaging: the library's DLL file was renamed, and nothing in StatsTid refers to it by name. The frozen login pin L-11 passed unedited.

**Merge row**

| Item | Value |
|---|---|
| Branch | `worktree-agent-a241df7a08aaf460f`: `c08d2e05` (one line) |
| Build | 0 errors / 150 warnings (126 + QUAL-286's 24); CA2100 114 |
| 5α | PASS (c1) |
| 5a reviewer | APPROVED (c1) |
| 5a Codex | APPROVED (c1) |
| Merged | **`73b2ff64`** |

**The evidence** (ruling R-1, `S149-TASK-14907-5a-rulings-c1.md`):
- Fable compared the **compiled code (IL) of every method** in the 4.1.0 and 4.2.0 DLLs, for both the `netstandard2.1` asset that .NET 8 loads and the `net10.0` asset that wave 3 will load: **74 members, 0 differences.** The constants are `DefaultRounds = 11` and `DefaultHashVersion = 'a'`.
- This is the proof of "no behaviour change". The package was packed from a working tree, not its tag, so a source comparison at the tags alone would not be.
- Codex confirmed independently that all seven compiled source files have identical git blobs across the tags.
- The renamed assembly has the same strong-name key and references. Nothing loads it by name, and the deps files list only the new file.

**Rulings and records**
- **R-3:** L-11 pins the cost (11) but allows `$2[aby]$`. The letter is proven unchanged by the binary constant; a letter pin is a later decision, because L-11 is frozen.
- **R-4:** **SEC-075 is registered (Low): user creation accepts any password, even an empty one,** with no minimum length and no 72-byte bound (`AdminEndpoints.cs:914`). It is pre-existing, revisited with SEC-020 (local login against SSO), and not fixed in S149.
- **Fable N2 (correction):** the report's "only the `HAS_SPAN` path could differ" is wrong. `HAS_SPAN` is set for both assets; the differing define is `NET2_1`. L-11 runs against the `net10.0` asset at W3.

**M1 and M2**
- 5α: 1 cycle.
- Codex: 1 cycle; 0 blockers / 0 warnings / 3 notes.
- Fable 5.2: 1 cycle; 0 blockers / 0 warnings / 5 notes.

**M4.** No `(unproven)` NOTE. **M5 and M6.** No "Not built" item was overruled. No shortcuts.

### Wave 2 GATE: master `73b2ff64`, after all five merges

- Build `--no-incremental`: 0 errors and **150 warnings**: 126, plus 24 xunit.analyzers warnings, QUAL-286. CA2100 is 114. No NU16xx or NU19xx line.
- Unit **1864**, DemoSeed **180**, Regression `Category!=Docker` **179**.
- FROZEN-CHECK:
  - line 1 prints nothing;
  - line 2 prints nothing;
  - line 3 prints one line, the `Import` at `:21`.
- **Libraries now on master:**
  - IdentityModel 8.23.0 and JwtBearer 8.0.34 (wave 1);
  - Npgsql 10.0.4;
  - Swashbuckle 10.3.1;
  - xunit 2.9.3, runner 4.0.1, Test.Sdk 18.12.0 and coverlet 10.1.1;
  - Testcontainers 4.17.0;
  - BCrypt 4.2.0;
  - **the runtime still .NET 8.**
- **CI-W2 is next,** with the companion mutation run `ci/s149-w2-mut` (TASK-14904 ruling R-2).

### TASK-14915: the browser-test runner @playwright/test 1.61.0 → 1.65.1 (ux), accepted on `s149/w4`

*Plain language.* The real-browser journeys (login, Skema, approvals, organisation, the on-demand pages) run on Playwright. It moved to 1.65.1. All four releases' notes were read and checked against StatsTid's specs and app code, and **nothing needed changing.** One stale comment ("`vite preview` has no proxy") was made true.

That rewrite first described CI-W4's preview run as already done. A comment cannot report a run that has not happened, so both review lenses sent it back, and it now states only the capability.

**Merge row**

| Item | Value |
|---|---|
| Branch | `s149/w4`: `dba41043`, then the comment fix-up `85ee2e51` |
| Gate on the branch | tsc, lint, typecheck:e2e and build all 0 (376 modules); vitest **122 / 1405** after a clean `npm ci`, with the cache off. The fix-up is comment-only (tsc, lint and typecheck:e2e 0) |
| 5α | c1 **FAIL** (check 3: the comment's past-tense CI claim); the fix verified by the Orchestrator against the ruled wording |
| 5a reviewer | APPROVED-WITH-WARNINGS (c1); the warning (the same comment) closed by `85ee2e51` |
| Accepted | on `s149/w4` at **`85ee2e51`**. **Wave 4 is complete on the branch.** |

**Rulings** (`S149-TASK-14915-5a-rulings-c1.md`)
- **R-1:** the comment states the capability, not the event.
- **R-2: the build's 376 modules come from TASK-14914, not this task.** react-router 8 ships as many small ESM files where 6.x shipped three bundles. Fable's bundle check found one copy each of `react`, `react-dom` and `react-router`, and nothing dev-only or server-only (main chunk 406 kB).
- **R-3:** the `screen` (1.64) and aria-name (1.65) rows were re-checked against `frontend/src`: no effect.
- **R-4: CI-W4's preview pass must prove its target.** The evidence step fails unless port 3001 serves the **built** `index.html` (`/assets/index-…`, not `/src/main.tsx`), and unless every `pw:api` navigation goes to `:3001`.

**M1 and M2**
- 5α: 1 cycle, FAIL, then fixed.
- Fable 5.2: 1 cycle; 0 blockers / 1 warning / 4 notes.

**M5 and M6.** No "Not built" item was overruled. No shortcuts.

### Wave 2's mutation run: the S106 counter cannot pass on zero

- **The run:** `46269727655`, on draft PR #73 (`ci/s149-w2-mut`, closed unmerged). It mutated `server.port` → `db.connection_string` in the counter and ran only `S106SeedScalePerfTests`.
- **The result:** `build-and-test` **red, as designed**, with 4 of the 9 tests red:
  - FOREST, SEARCH and ROSTER failed on the new `count > 0` ("The command counter saw no commands…");
  - TILE-COUNT failed on its pre-existing, zero-sensitive `Assert.Equal(1, 0)`.
- **AC-N3's non-vacuity is proven.** TASK-14904 R-2 is closed.

### CI-W4: dispatched

The run is on draft PR #75 (`ci/s149-w4`, `5f572328` = `s149/w4` `85ee2e51` + one EVIDENCE-ONLY `ci.yml` step that runs the e2e journeys again against `vite preview :3001`).

**The reading list** (TASK-14912 R-2 and the CI-W4 list, TASK-14914, TASK-14915 R-4):
- **`npm ci`:** no `EBADENGINE`.
- **Build:** "376 modules transformed".
- **Vitest:** 122 / 1405, with nothing skipped.
- **Install:** Chromium 159.0.8154.6.
- **e2e, dev-server pass:** 7 journeys green.
- **e2e, preview pass:** built `index.html` confirmed, every navigation to `:3001`, 7 green, and the lazy-routes summary at `failures: 0 | chunk errors: 0`.
- **Logs:** no `ECONNREFUSED`, no "External navigation is not allowed", and no retries beyond CI-W0's level.
- **`login.spec.ts`:** reaches `/tid/registrering` (TASK-14914's open login → shell item).
- **Backend suites:** equal to CI-W0's (A0's backend).

### CI-W2: green

*Plain language.* Wave 2 (database driver, API generator, test tools, password library) passed the full Linux run, including the database tests this machine cannot run. All three worries left open for this run are settled, two of them better than feared:
- **The speed tests count real commands.** No test can pass on an empty count.
- **The new driver did not slow the suite.** It ran an hour faster.
- **The coverage file grew** because the new coverage tool now measures code the old one skipped.

**The run**
- **Run:** `46269829410`, on draft PR #74 (`ci/s149-w2` at `b8957485`, master after the wave-2 records).
- **Jobs:** all seven are green. PR #74 is closed unmerged, and the branch is deleted. The stale remote refs of `ci/s149-w1`, `ci/s149-w2` and `ci/s149-w2-mut` are pruned.

**Suites, read from the trx files by name**
- **Unit 1864, DemoSeed 180, Smoke 10:** all equal to CI-W1.
- **Regression 3009 of 3009:** Skipped 0, Failed 0. That is CI-W1's 3009, plus 0, as TASK-14906 predicted. Every Docker fact ran on Testcontainers 4.17.0 and Npgsql 10.0.4.

**Gates**
- **Build:** 0 errors / **150** warnings (126 + 24 xunit.analyzers, QUAL-286). CA2100 has **114** distinct sites against the ratchet's 115, the known W5 item.
- **OpenAPI drift gate:** `[ok] committed spec in sync with the live endpoint surface (116 paths, 227 schemas)`.
- **The other jobs:** the docs, frontend-build (with the `api-types.ts` freshness gate), e2e, Smoke, gitleaks and lizard jobs are all green.

**The acceptance items**
- **AC-N2 met:** the infinity facts (`ProfileCreateSingleWritePathTests`, `UserAgreementCodeBackfillSeederTests`) passed on Npgsql 10.0.4 inside the 3009.
- **AC-N3 met:** the S106 counter saw real commands, and all four bounds held. The output, verbatim:
  - `FOREST: 4 commands, 2 ms; orgs=13 units=79 …`;
  - `ROSTER (Org1): 4 commands, 24 ms; rows=2000 …`;
  - `SEARCH (scoped to Org1, term 'Perf'): 4 commands, 8 ms; …`.

  The mutation run `46269727655` already proved that a zero count fails. TASK-14904 R-4 is closed with this run id.
- **No container failures:**
  - no `ContainerNotRunningException` in any trx;
  - no Docker API-version error (daemon and client both on API 1.54);
  - the only "relation … does not exist" lines are init.sql's own idempotent `NOTICE … skipping` lines.
- **Fable's IPv6 NOTE (TASK-14906 M4) is closed:** there are no missing-relation failures and no foreign rows.

**TASK-14904 R-3, GSS probing: no slowdown**

| Run | Regression wall-clock | Sum of the test bodies |
|---|---|---|
| CI-W0 `45997941910` | 2 h 24 m (2992 tests) | — |
| CI-W1 `46037401544` | 2 h 15 m | 14.1 min |
| **CI-W2 `46269829410`** | **1 h 14 m** | **12.8 min** |

- **Where the time goes:** the test bodies themselves take about 13–14 minutes in both runs. The rest is outside the test bodies: fixture and container start-up and runner overhead. Both runs ran one class at a time. So the hour saved is in start-up, not in the tests.
- **What the plan checked:** only for a slowdown, and there is none. The cause of the speed-up is **not established**. It is not a gate, so it is recorded and not chased.
- **Fable's GSS NOTE (TASK-14904) is closed.**

**The coverage evidence: the step works, and the file is bigger for a known reason**

The "Collect coverage" step **succeeded in its own log**, with `Attachments: …/TestResults/Coverage/0391d9c6-…/coverage.cobertura.xml`, and the artifact uploaded. The artifact is **446,925 bytes, not "near 307,400"** as the reading list expected. The Orchestrator compared the two files class by class and line by line (CI-W1 against CI-W2):

| | CI-W1 (coverlet 6) | CI-W2 (coverlet 10.1.1) |
|---|---|---|
| Packages | 7 | 7, the same |
| Classes | 786 | 1,419 |
| Lines counted | 37,363 | 52,628 |
| Lines hit | 5,463 (14.62 %) | 6,350 (12.07 %) |
| Branch rate | 53.2 % | 29.5 % |

- **The growth is async method bodies.** All 680 new classes are compiler-generated async state machines (`<Method>d__N`). Of the 15,420 newly counted lines, 15,212 sit inside them. **Coverlet 6 did not measure the inside of async methods at all; coverlet 10 does.**
- **47 classes are no longer reported.** All are records, or classes holding only auto-property initializers. The 38 lines that lost their hit count are record declarations and initializer lines, with no logic (for example `public sealed record FieldChange(…)` and `DomainEventBase`'s `EventId` default).
- **One file lost 70 hit lines, and it is a rewrite.** That file is `ResponseStrictTypesFilter.cs`, which TASK-14905 rewrote. It has **108 lines hit in both runs**; the line numbers moved.
- **No line with logic lost coverage.**

The headline percentages fall because the denominator now includes async code, not because tests cover less. S149's coverage baseline is therefore not comparable with S148's, which was already noted at TASK-14906. No document quotes a coverage percentage.

**Wave 3 is unblocked:** TASK-14908 (the platform flip) is dispatched.

### CI-W4: one new flaky journey, so not green on its reading list; TASK-14920 dispatched

*Plain language.* The frontend branch (React 19, react-router 8, Vite 8, Vitest 5, Playwright 1.65) passed almost everything on Linux:
- the build and all 1,405 unit tests;
- a second browser pass against the **built** app, which proved its own target.

One real-browser journey, the approval flow, failed twice against the dev server before passing on its third try. Master on React 18 has never needed a retry for it. A flaky test is a signal, not noise, so it was traced. The likely cause is a 2-line bug from S87 in the team-overview month stepper: when "Next" crosses December, the year can jump by two in development mode. It is now TASK-14920, which must prove the cause with a failing test before it fixes anything.

**The run**
- **Run:** `46270971829`, on draft PR #75 (`ci/s149-w4` at `5f572328` = `s149/w4` `85ee2e51` + the EVIDENCE-ONLY preview step).
- **Jobs:** all seven are green (a flaky test counts as passed). PR #75 is closed unmerged, and the branch is deleted.

**The reading list, item by item**

| Item | Result |
|---|---|
| `npm ci` | no `EBADENGINE` in either job ✓ |
| Build | `✓ 376 modules transformed.` (frontend-build and the preview step) ✓ |
| Vitest | `Test Files 122 passed (122)`, `Tests 1405 passed (1405)`, nothing skipped ✓. Wall time **85.45 s** against CI-W0's ~133 s, so the `(unproven)` React 19 slowdown NOTE is closed: there is none |
| Browser install | Chrome for Testing **159.0.8154.6** ✓ |
| e2e, dev-server pass | **6 passed, 1 flaky** ✗: `approval.spec.ts:310` failed on attempt 1 ("stepTeamOversigtTo: never reached Marts 2029") and retry #1 ("… April 2029"), then passed on retry #2. Lazy routes `23 checked \| failures: 0 \| chunk errors: 0` |
| e2e, preview pass | `vite preview :3001` served the **built** `index.html` (`/assets/index-D1WWIPpO.js`, `/assets/index-Dpbg1-5W.css`); **7 passed** (22.9 s) first time; `pw:api` navigations to `:3001`: **39**, to `:3000`: **0**; lazy routes `failures: 0 \| chunk errors: 0` ✓. TASK-14912 R-2 and TASK-14915 R-4 are met |
| Logs | no `ECONNREFUSED`, no "External navigation is not allowed" ✓. Retries: **not** at CI-W0's level (see above) ✗ |
| `login.spec.ts` | "emp001 logs in and lands on the registration dashboard" green in both passes ✓. TASK-14914's open login → shell item is closed |
| Backend suites | Unit 1864, DemoSeed 180, Regression **2992 of 2992** (A0's backend, so CI-W0's 2992; 2 h 16 m), Smoke 10; build 0 errors / 126 warnings, CA2100 114; OpenAPI drift gate in sync (116 paths, 227 schemas) ✓ |

**The flaky journey, traced**
- **The history:** six master runs on React 18 ran the journey 7 / 7 with no retry, 17.7–23.8 s each: S148's close `45781374620`, its C-5 `45815604149`, CI-W0, CI-W1, CI-W2 and the mutation run. CI-W4's dev-server pass took 45.5 s with the two failures.
- **What the error means:** the helper clicks "Næste →" on the leader's Teamoversigt until the month label reads the target month. "Never reached" means it used every click its limit allows and never saw that label: the stepper went **past** the month.
- **The suspect:** the stepper's two handlers (`frontend/src/pages/approval/TeamOversigt.tsx:471-476`, unchanged since S87). Each calls `setYear` from **inside** the function passed to `setMonth`.
  - React requires that function to be pure, because it may call it twice. In development under `<React.StrictMode>` (`main.tsx:12`) it does, by design, to expose exactly this kind of impurity.
  - A double call bumps the year twice at a December crossing (December 2028 → January 2030).
  - The journey steps from late 2026 to 2029 and crosses December three times, so a retry can pass by luck. The production bundle does not double-call, which fits the clean preview pass.
- **Not established:** why React 18 never showed it. React sometimes computes the new state at click time and skips calling the function again at render, so timing differences between the versions could explain it.
- **The ruling:** plan "final + 4". The journey and its retry limit stay unchanged as the detector; the code is fixed. **TASK-14920** (`ux`, on `s149/w4`) must first make the bug fail in a StrictMode unit test, and only then make the updaters pure. A census of any other impure updater is report-only. **CI-W4b** re-runs this whole list on the new tip.

### TASK-14920: the Teamoversigt month stepper skipped a year in development (ux), accepted on `s149/w4`

*Plain language.* The leader's team overview has "← Forrige" and "Næste →" buttons that step one month. Since S87 the step crossed a year boundary by changing the year from **inside** the function that computes the new month.
- **Why that matters:** React may run that function twice, and in development it does so on purpose, to expose exactly this kind of side effect.
- **What went wrong:** on React 19 the second run moved the year again, so December 2026 → "Januar 2028".
- **How it was proven:** a test reproduced it before any code changed.
- **The fix:** year and month are now **one value**, stepped by one function that only computes, so running it twice changes nothing.
- **What users see:** nothing different. The production build never ran it twice, which is why the preview pass and real use were never affected.

**Merge row**

| Item | Value |
|---|---|
| Branch | `s149/w4`: `2e753bb4` (the fix and two pins), `0fcd68d2` (fix-up c1: two one-click pins, a true comment, a trailing await), `c37c8cb7` (the Orchestrator's comment-only c2 NOTE) |
| The change | `TeamOversigt.tsx`: `useState(() => parseTodayYearMonth(calendarToday))` holds `{ year, month }`, and `goPrevMonth` / `goNextMonth` call `setYm(p => …)` with a pure conditional. No other read of `year` or `month` changed. |
| RED, on the old stepper | All four StrictMode pins red, verbatim: two clicks Nov→Jan "Received: Januar 2028" (expected 2027); two clicks Feb→Dec "Received: December 2024" (expected 2025); **one click** Dec→Jan "Januar 2028"; **one click** Jan→Dec "December 2024" |
| GREEN | `TeamOversigt.test.tsx` 49 / 49 |
| Gate, run by the Orchestrator alone on the machine at `c37c8cb7` | tsc, lint and typecheck:e2e all 0; build "376 modules transformed"; `VITEST_FS_MODULE_CACHE=false npx vitest run`: **122 files / 1409 tests** passed (1405 + 4), 515.7 s |
| 5α | PASS (c1) |
| 5a reviewer | c1 APPROVED-WITH-WARNINGS; **c2 APPROVED** |
| Accepted | on `s149/w4` at **`c37c8cb7`** |

**Rulings** (`S149-TASK-14920-5a-rulings-c1.md`, `-c2.md`)
- **R-1, amended by R2-1: how CI-W4b is read.** The journey picks its target month from the clock, so a target the old code could still reach (2028) would pass either way.
  - **Target year 2029, green on the first attempt:** a real browser confirms the mechanism is gone.
  - **Target in 2028, green:** shows only that nothing else broke.
  - **Red in `stepTeamOversigtTo`:** the explanation is incomplete.
  - **A pass on a retry:** not a clean pass.
- **R-2: the pins sit on the user's path.** Fable read React 19's source and found that StrictMode re-runs an updater during render even for a single click. The one-click pins then proved it: one click across December fails on the old code. **The unit pins now carry the proof, deterministically.**
- **Why React 18 never showed it:** Fable's reading of the React 18.3.1 source is that it has no extra updater call. It renders twice and throws the first pass away, so the year moved by one.
- **Why it looked flaky, not broken:** the journey's clock-picked target is sometimes a 2028 month the old code could still reach. The two CI-W4 failures were both 2029 targets.
- **R-3:** the act warning came from the failing RED run, not from the committed tests. Zero warning lines on the committed code.
- **R-4: the census, sprint-log note only.** Below the quality register's Medium floor, so not registered.
  - `PersonDrawer.tsx:368-391`: five same-component setters with constant values inside an updater. Idempotent, so not observable. The file contradicts its own comment at `:379-382`, so tidy it when next touched.
  - `SkemaPage.tsx:1168-1170`: `++panelIdRef.current` inside an updater burns row-key ids, which stay unique.
  - There is no `useReducer` in `frontend/src`, and no setter not named `set*`.
- **R-5: commit trailers.** The briefs dictated "Opus 5.5" while the `ux` role runs on Sonnet (`.claude/agents/ux.md:4`). From fix-up c1 on, each agent names its own model. History is not rewritten.

**M1 and M2**
- 5α: 1 cycle, PASS.
- Fable 5.2: 2 cycles. Cycle 1: 0 blockers / 1 warning / 4 notes. Cycle 2: 0 / 0 / 3, APPROVED.

**M4: the `(unproven)` NOTEs.** Fable c1's two `(unproven)` NOTEs were settled by evidence: the one-click RED proved the first, and the zero-warning count disproved the second.

**M5 and M6**
- No "Not built" item was overruled. No shortcuts.
- M6: the brief-dictated trailer was inaccurate (R-5).
- Two runs were stopped for low memory: fix-up c1's full vitest run, overlapping a .NET build. Neither was a failure. The Orchestrator re-ran the gate alone.

### CI-W4b: dispatched

The run is on draft PR #76 (`ci/s149-w4b` at `636622f0`) = `s149/w4` `c37c8cb7` plus two EVIDENCE-ONLY changes:
- the dev-server pass runs with `--trace on`, and its traces are uploaded (`e2e-dev-pass-traces`), so R-1's target month can be read from the approval journey's `team-overview?year=…&month=…` requests;
- the same preview step as CI-W4.

**The reading list:** CI-W4's list in full, with "no retries beyond CI-W0's level" applied strictly, plus R-1 as amended.

### CI-W4b: green on its full reading list; the stepper fix confirmed in a real browser

Run `46284902760` on `ci/s149-w4b` `636622f0`. **All seven jobs green on the first attempt.** PR #76 was closed unmerged and its branch deleted.

| Item | Result |
|---|---|
| `npm ci` | no `EBADENGINE` in either job ✓ |
| Build | `✓ 376 modules transformed.` ✓ |
| Vitest | `Test Files 122 passed (122)`, `Tests 1409 passed (1409)` (CI-W4's 1405 + TASK-14920's 4), nothing skipped; 90.78 s ✓ |
| Browser install | Chrome for Testing **159.0.8154.6** ✓ |
| e2e, dev-server pass (`--trace on`) | **7 passed (45.7 s), no retry, no flaky** ✓. Lazy routes `23 checked \| failures: 0 \| chunk errors: 0` |
| e2e, preview pass | the **built** bundle (`/assets/index-COLo2yVF.js`, `/assets/index-Dpbg1-5W.css`); **7 passed** (21.5 s) first time; `pw:api` navigations to `:3001`: **39**, to `:3000`: **0** ✓ |
| Logs | no `ECONNREFUSED`, no "External navigation is not allowed"; **no retries** in either pass, so CI-W0's level, applied strictly ✓ |
| `login.spec.ts` | green in both passes ✓ |
| Backend suites | Unit 1864, DemoSeed 180, Regression **2992 of 2992** (A0's backend on `net8.0`; 2 h 20 m), Smoke 10 ("All 7 .NET services healthy."); build 0 errors / 126 warnings, CA2100 114; OpenAPI drift gate in sync (116 paths, 227 schemas) ✓ |

**TASK-14920 R-1, as amended by R2-1: the target month, read from the trace**

*Plain language.* The browser test clicks "Næste →" on the leader's team overview until it reaches a month picked from the clock. Each click makes the page fetch that month's data, so the trace's list of fetches shows every month the page actually displayed.

- **The method:** the approval journey's trace (artifact `e2e-dev-pass-traces`) was read with a small script that lists every `team-overview?year=…&month=…` request in time order (scratchpad `tracemonths.js`).
- **What it shows:** two walks, one for the rejection and one for the approval. Each fetches **every month from November 2026 to February 2029, in order**: 28 months, three December crossings, no month skipped or repeated, every response 200. The first and last months are fetched twice in each walk.
- **The verdict:** the target is **February 2029**, a 2029 target the old stepper could not reliably reach, and the journey was green on the first attempt. Under R-1, **a real browser confirms the mechanism is gone.**

**The verdict:** CI-W4b is green on CI-W4's whole list, applied strictly, and on R-1. With CI-W3 also green (below), `s149/w4` may merge into master (plan, Block W4).

## Wave 3: the platform flip, .NET 8 → .NET 10

*Plain language.* Microsoft ended support for .NET 8 on 10 November 2026. Wave 3 moved StatsTid to **.NET 10**, the current long-term-support release. The move touched:
- the SDK version and all 16 projects;
- the 7 Docker base images;
- CI's .NET version;
- three framework-tied packages;
- the comments that named ".NET 8".

It was done in two steps:
1. **A mechanical sweep** made exactly the planned edits and stopped at the first red build.
2. **A fix task** then dealt with the only fallout, a name clash, by putting things back exactly as they were on .NET 8.

**The result:** the same tests pass in the same numbers, the API description generated on .NET 10 is **byte-identical** to the committed one, and four independent checks found no change in behaviour.

### TASK-14908: the flip (sweep)

- **The edits:** the table F-1 … F-9 and F-11 (`.claude/plans/s149/TASK-14908.md`): 51 files, 69 / 69 lines; commit `0030ed36`. The agent listed every site before editing.
- **The build was red, as allowed:** **142 × CS0433**, all in Regression, all "the type 'Program' exists in both 'StatsTid.Backend.Api' and 'StatsTid.Integrations.External'". It stopped there and fixed nothing.
- **Two sites left for a decision, correctly:** the end-of-line ".NET 8" comments in `AuditResponses.cs:5` and `RosterContracts.cs:18`, where the brief's "delete '.NET 8 '" rule had no clean match. The Orchestrator ruled them in TASK-14909 (R-2): drop the trailing " .NET 8" and the space before it.
- **M6, by the sweep (Haiku 5.5):** it named its own model in the commit trailer, rather than the brief's dictated "Opus 5.5". That is correct, and it exposed the brief's error (TASK-14920 R-5).

### TASK-14909 + fix-up c0: the ambiguous `Program` (backend-infrastructure)

*Plain language.* Each web service starts from a file the compiler wraps in a class named `Program`. The tests start the Backend in memory through that class, so only the Backend's `Program` was public. ASP.NET Core 10 adds a code generator that makes **every** such `Program` public unless the project declares the class itself. So the tests suddenly saw five `Program` classes and could not tell which one they meant. The fix adds one line, `internal partial class Program { }`, to each other service. That is the generator's own tested opt-out, and it restores every `Program` to its .NET 8 visibility.

- **The mechanism, sourced:**
  - `PublicProgramSourceGenerator` in `Microsoft.AspNetCore.App.SourceGenerators.dll`, resolved from the 10.0.15 targeting pack.
  - The generator: `dotnet/aspnetcore` **v10.0.15** `src/Framework/AspNetCoreAnalyzers/src/SourceGenerators/PublicTopLevelProgramGenerator.cs:26-38`. It fires only for a compiler-synthesized `Program` with a single declaration (`:35`).
  - The opt-out is pinned by the generator's own test, `PublicTopLevelProgramGeneratorTests.cs:78-94` (`internal partial class Program { }` → no output).
  - No MSBuild-property opt-out exists in SDK 10.0.404 or the targeting pack.
- **The census:** metadata of every compiled assembly, .NET 8 against .NET 10 (`progvis` reader, scratchpad).
  - Every web project except the Backend went from internal to public: mock-external, mock-payroll, External, Payroll, Orchestrator and RuleEngine.Api.
  - So did **`tools/ProjectionBackfill`**, which gets the generator through Infrastructure's FrameworkReference.
  - Backend.Api stayed public (explicit, `Program.cs:660`). The DemoSeed tool stayed internal.
  - **Why the compiler named only External:** CS0433 has two assembly slots, and Roslyn orders the candidates ordinally by name (`Binder_Symbols.cs:2038`, `:1962-1983`). Backend.Api and External come first.
- **The fix:**
  - `d6aa735c`: the declaration plus a comment in the six web `Program.cs` files, and R-2's two comment lines.
  - Fix-up `2439ef86`: ProjectionBackfill (authorization widened, R-1), and the Backend's four comment lines `Program.cs:656-659`, which were no longer true on .NET 10 (R-2). Line 660 is byte-identical.
  - **No test-side change.**
- **After the fix,** the metadata shows every `Program` at its .NET 8 accessibility.

### The W3 reviews

| Check | Result |
|---|---|
| 5α (union) | **PASS** (`S149-W3-stack-5alpha-c1.md`) |
| W3 security consult (P-4 re-read) | **UNCHANGED** (`S149-W3-security-consult.md`) |
| 5a internal (Fable 5.2) | **APPROVED-WITH-WARNINGS** (c1) |
| 5a Codex | **APPROVED** (c1). It reran the build and the local suites itself, with identical numbers. |
| Rulings | `S149-W3-stack-5a-rulings-c1.md` |
| Merged | **`c70c81a8`** |

**The security consult, in short:**
- **The login code that decides who gets in is unchanged.** `JwtBearerHandler.cs` is the same blob at 8.0.34 and 10.0.15 (`c880cb55…`, 16515 bytes, SHA-256 `6af7762d…`).
- **What did change:**
  - `JwtBearerOptions.cs` differs only by `Events = new JwtBearerEvents();`, a no-op default.
  - `JwtBearerConfigureOptions.cs` changes config binding only. StatsTid has no `Authentication:Schemes` section.
- **The libraries:** IdentityModel stays **8.23.0** in all three projects. JwtBearer 10.0.15's nuspec floors it at 8.19.2.
- **The pins:** all seven P-4 verdicts are unchanged. L-9b's deciding check is IdentityModel's `CryptoProviderFactory.cs:555-598`, also unchanged.
- **ASP.NET Core 9 and 10's documented breaking changes:** none touches StatsTid's access control. There is no cookie scheme, no forwarded headers, and no reflection over `Program`.

**Rulings**
- **R-1 (Fable WARNING) → plan "final + 5":** ADR-045 (O-5) must state the `Program` rule. Eight comments cite it, and the plan's description of ADR-045 did not include it.
- **R-2: CS1998 is gone from the .NET 10 compiler.**
  - The cause, confirmed by both lenses: SDK 8.0.423's compiler has `WRN_AsyncLacksAwaits` and 10.0.404's does not. The check moved to IDE0390 and IDE0391, which report only when enabled, and StatsTid does not enable them.
  - The consequence: an `async` method without `await` no longer fails the build.
  - O-7 records the baseline as **146**, and a ROADMAP line records the option.
- **R-3: the stale `ci.yml` comments.** Both lenses found that the "the runtime image lacks curl" comments (`ci.yml:231-237`, `:347-350`) were already false: every Dockerfile installs curl. They are fixed at W5, after CI-W3 shows what `docker compose ps` reports.
- **R-4 to R-6: the evidence CI-W3 must show.**
  - The image change: Debian 12 → Ubuntu 24.04, ICU 72 → 74, still root on port 8080, tzdata present.
  - Possible transitive vulnerability advisories.
  - The Linux Docker-backed facts.
  - Two inspected changes with no demonstrated case are recorded as residual: .NET 10's default `HttpClient` handler, and `BackgroundService.ExecuteAsync` scheduling.

**M1 and M2**
- 5α: 1 cycle, PASS.
- Fable 5.2: 1 cycle, 0 blockers / 1 warning / 7 notes.
- Codex: 1 cycle, 0 / 0 / 3, APPROVED.
- Security consult: 0 / 0 / 3.

**M4: the `(unproven)` NOTEs**
- Fable: timezone and ICU data in the image; container health, which CI never shows; transitive vulnerability audits.
- Codex: Linux behaviour and P-3 were pending. P-3 is now settled by the GATE below.
- All open items are read on CI-W3.

**M5 and M6**
- No "Not built" item was overruled. No shortcuts.
- One build was stopped for low memory, overlapping a frontend run. It was not a failure, and it was rerun alone.

### W3 GATE: master `c70c81a8`, on .NET 10

- **The toolchain:** `dotnet --version` **10.0.404** (`global.json` `10.0.100`, `latestFeature`).
- **The build** (`--no-incremental`): **0 errors / 146 warnings**: CA2100 114, xUnit2031 21, xUnit1031 4, xUnit2029 2, xUnit2013 2, xUnit2030 1, CS0618 1, CS0108 1. That is the .NET 8 table minus CS1998 ×4. There is no NU or NETSDK line.
- **The suites:** Unit **1864**, DemoSeed **180**, Regression `Category!=Docker` **179**. Every run line reads `(net10.0)`.
- **L-11 on the `net10.0` asset:** BCrypt.Net-Next 4.2.0 resolves `lib/net10.0/BCrypt-Net-Next.dll` (`project.assets.json`). `L11_SeededHash_VerifiesSeedPassword_AndRejectsWrongOne` and `L11_HashPassword_ThenVerify_RoundTrips` both pass.
- **P-3 (i) on .NET 10:** `[ok] equal after the allow-list (116 paths, 227 schemas)`, exit 0. The generated document is **byte-identical** to the committed `docs/api/openapi.json`.
- **The verifying grep** prints nothing.
- **FROZEN-CHECK:**
  - line 1 prints nothing;
  - line 2 prints nothing;
  - line 3 prints one line, the `Import` at `:21`.
- **CI-W3 is next,** with the reading list from the rulings, items A-1 … E-1.

### CI-W3: green on its full reading list (A-1 … E-1)

Run `46285840828` on `ci/s149-w3` `a6ab448f`, which is master `58b13dce` plus the EVIDENCE-ONLY step D-5 (30 lines in `ci.yml`, nothing else). **All seven jobs green on the first attempt.** PR #77 was closed unmerged and its branch deleted.

*Plain language.* This is the first full Linux run of StatsTid on .NET 10. It runs everything the local machine cannot: the database-backed tests, the seven Docker images on their new Ubuntu base, and the smoke and browser tests against the running system. Every count equals the last run's on .NET 8, and the containers show exactly what the reviews predicted.

| Item | Result |
|---|---|
| **A-1** | setup-dotnet `10.0.x` → SDK **10.0.404**, runtime 10.0.15, in both build-and-test and smoke ✓ |
| **A-2** | all five test-run lines read `(net10.0)`; the trx files are `…_net10.0.trx`; no `net8.0` ✓ |
| **B-1** | `0 Error(s)`; no CS0433, no CS0262 ✓ |
| **B-2** | no `NU19xx` and no `NETSDK` line. The vulnerable-package step (`--include-transitive`) reports "no vulnerable packages" for all 16 projects ✓. **W3 R-5 is closed:** no transitive advisory |
| **B-3** | distinct warning sites by code equal the 146 table exactly: CA2100 114, xUnit2031 21, xUnit1031 4, xUnit2013 2, xUnit2029 2, CS0618 1, xUnit2030 1, CS0108 1. No new code ✓ |
| **B-4** | `CA2100 distinct sites: 114 (baseline 115)`, plus the ratchet's own warning to lower the baseline to 114 (the W5 "final + n" item) ✓ |
| **B-5** | `[ok] committed spec in sync with the live endpoint surface (116 paths, 227 schemas)` ✓ |
| **C-1** | Unit **1864 / 1864**. G-1 … G-5 named and passed: `G1EventSerializerGoldenTests`, `G2PayrollManifestGoldenTests`, `G3HoursDigestGoldenTests`, `G4PlanInputsGoldenTests`, `G5DerivedIdGoldenTests` ✓ |
| **C-2** | DemoSeed **180 / 180** ✓ |
| **C-3** | Regression **3009 / 3009**: executed 3009, Skipped 0, Failed 0, Docker facts included. `TokenPathPinTests` **14** passed; `TokenChallengeHeaderTests` 15 passed ✓ |
| **C-4** | Regression wall time **1 h 21 m**, against CI-W2's 1 h 14 m (+7 min, about 9 %). Recorded. Before wave 2 the same suite took 2 h 15 m – 2 h 24 m, so the runtime move did not bring that back |
| **C-5** | "Collect coverage" attached `coverage.cobertura.xml`; the artifact is 454,681 bytes (CI-W2: 446,925) ✓ |
| **D-1** | both jobs resolve `sdk:10.0@sha256:8c6edfb26c85153f236d26efebd9ad349aec403583f343f201ee67838b23658d` and `aspnet:10.0@sha256:aac50ceef10391e78a899e3d2ccd00bbafa2dcb56ccf4586cbccf00edb84fc21` ✓ |
| **D-2** | the apt lines read `noble` (34 per job); `bookworm` appears nowhere. "Setting up curl" prints **once** per job, not seven times: BuildKit runs the identical curl-install step once and shares the layer between images (step `#24` is listed under both payroll and orchestrator). D-5 shows curl in all seven running containers, which is the direct evidence ✓ |
| **D-3** | "All 7 .NET services healthy." in both jobs ✓ |
| **D-4** | Smoke **10 / 10**; e2e **7 passed** (24.7 s), equal to CI-W2's 7. Master's frontend is still React 18 here (317 modules; vitest 122 / 1405) ✓ |
| **D-5** | see below ✓ |
| **E-1** | FROZEN-CHECK at master `58b13dce` (the run's code minus the evidence step): lines 1 and 2 print nothing; line 3 prints the one `Import` at `:21` ✓ |

**D-5, the evidence step: what the containers really are**
- **Health:** after the wait loop, `docker compose ps` reports all eight services `running healthy` in both jobs: the seven .NET services and Postgres.
- **The seven .NET containers, every one:**
  - Ubuntu **24.04** (`noble`);
  - `/usr/bin/curl` present;
  - `/usr/share/zoneinfo/Europe/Copenhagen` present;
  - `LANG` and `LC_ALL` unset.
- **Postgres:** Alpine 3.24.4, `LANG=en_US.utf8`, no curl. That is the image's own healthcheck, unchanged.
- **What this settles:**
  - W3 R-4's predicted image change, as observed.
  - Fable's `(unproven)` NOTEs on container health and tzdata.
  - The ground for **R-3**. Compose reports every service healthy, so the `ci.yml` comments saying the runtime image lacks curl and the healthchecks stay "unhealthy permanently" are false. W5 rewrites them to say what this run showed.
- **ICU 74 was not printed.** The image it ships in is shown, and the services start. The pins for Danish number text run on the CI runner's own ICU, not in the containers, and Smoke and e2e, the suites that use the images, assert no culture-formatted text. *(Reworded at Step 7a, N-3: this said "the suites that pin number and date text pass on it".)*

**W3 R-6's residual items** (.NET 10's default `HttpClient` handler; `BackgroundService.ExecuteAsync` scheduling): no case appeared. Regression 3009, Smoke 10 and e2e 7, the backstop the ruling named, are green.

**The verdict:** CI-W3 is green on A-1 … E-1. With CI-W4b green, `s149/w4` merges into master (plan, Block W4), and the full GATE and FROZEN-CHECK run there.

## Wave 4 merged: the frontend refresh joins .NET 10 on master

*Plain language.* The frontend work (React 19, the new router, the newer browser-test runner and the stepper fix) was built on its own branch so that the backend waves' evidence stayed backend-only. With CI-W3 and CI-W4b both green, the two halves now meet on master. The branch touches only `frontend/`, and master's changes since A0 touch nothing there, so the merge had no overlap.

### W4 merge GATE: master `2d89559c`

- **The merge:** `s149/w4` `c37c8cb7` into master `fc27fe49` (`--no-ff`, as Block W4 allows); `git merge-tree` reported no conflict, and no file is changed on both sides.
- **Backend** (unchanged by the merge, run in full anyway):
  - build `--no-incremental`: **0 errors / 146 warnings**;
  - Unit **1864**, DemoSeed **180**, Regression `Category!=Docker` **179**, every run line `(net10.0)`.
- **Frontend** (clean `npm ci` on master):
  - `tsc` 0, lint 0, `typecheck:e2e` 0;
  - build `✓ 376 modules transformed.`;
  - `VITEST_FS_MODULE_CACHE=false npx vitest run`: **122 files / 1409 tests** passed, 430.8 s.
- **The verifying grep** prints nothing.
- **FROZEN-CHECK:** lines 1 and 2 print nothing; line 3 prints the one `Import` at `:21`.
- **Worktrees:** the merged W3 agent worktree and `StatsTid-s149-w4` (a real `node_modules` folder, not a junction) were removed, with their merged branches. Only the main checkout remains.
- **First end-to-end meeting of the halves:** the browser suite against the .NET 10 backend runs at C-2 on K (plan, Block W4).

### A finding at the GATE: three dev-only npm advisories, pre-existing (plan "final + 6")

`npm ci` reported **3 high-severity advisories**. All three are dev-only, and all are in the lockfile since before S149:
- **`js-yaml` 4.2.0:** quadratic CPU on crafted YAML (GHSA-52cp-r559-cp3m, GHSA-5p4m-2wfm-xmqj, GHSA-2883-xcg3-v3hh).
- **`brace-expansion` 2.1.1:** six denial-of-service advisories on crafted glob patterns, for example GHSA-3jxr-9vmj-r5cp.
- **`@redocly/openapi-core` 1.34.17:** listed only because it depends on the vulnerable `js-yaml` and `brace-expansion`.

The facts:
- **Pre-existing, not introduced by W4.** The same versions are in the lockfile at A0 `719e7996` and at master `fc27fe49` before the merge. W4 in fact moved ESLint's own `brace-expansion` copies to 5.1.0.
- **Dev-only.** The single path is `openapi-typescript` 7.13.0 (the `npm run gen:api` tool) → `@redocly/openapi-core` → `js-yaml` 4.2.0 and `minimatch` 5.1.9 → `brace-expansion` 2.1.1. Nothing on that path ships in the bundle. The tool reads only the repository's own `docs/api/openapi.json`.
- **CI has no `npm audit` step,** so no run showed this. The .NET side's vulnerable-package step is clean (CI-W3 B-2).
- **The fix is lockfile-only.** `npm audit fix --dry-run` changes exactly three packages within their semver ranges: `@redocly/openapi-core` 1.34.17 → 1.34.24, `js-yaml` 4.2.0 → 4.3.2, `brace-expansion` 2.1.1 → 2.1.8.

**The ruling (plan "final + 6"):** fixed in W5, as **TASK-14917** (the first unused fallout id). The owner's "do all the updates now" covers it, and it is the same class of update as the Dependabot backlog. Its gate:
- `npm audit` reports 0 vulnerabilities;
- **P-3 (ii)**: `npm run gen:api`, then `api-types.ts` diffed against `df582c20`, must be empty, because the bumped `@redocly/openapi-core` is the parser `gen:api` uses;
- the frontend gate.

## Wave 5: Dependabot set up, and the last fixes

### TASK-14917: the three dev-only npm advisories (Orchestrator, Small Tasks exception), DONE `616d504f`

*Plain language.* A developer tool that turns the API description into TypeScript types (`npm run gen:api`) depended on two old helper libraries with known denial-of-service bugs. These bugs could only be triggered by feeding the tool crafted input, and the tool only ever reads our own API file. So the risk was small, but the fix is a routine version bump, so it is done.

- **The change:** `frontend/package-lock.json` only, 10 lines out and 10 in, exactly what `npm audit fix --dry-run` listed. `package.json` is untouched.
  - `@redocly/openapi-core` 1.34.17 → **1.34.24**;
  - `js-yaml` 4.2.0 → **4.3.2**;
  - `brace-expansion` 2.1.1 → **2.1.8**.
- **The gate** (plan "final + 6"):
  - `npm audit`: **found 0 vulnerabilities**;
  - **P-3 (ii):** `npm run gen:api` with the bumped parser regenerates `api-types.ts` **equal to `df582c20`** (`git diff --quiet` exit 0; the files on disk differed only in line endings, and the checkout was restored);
  - `tsc` 0, lint 0, `typecheck:e2e` 0; build `✓ 376 modules transformed.`;
  - `VITEST_FS_MODULE_CACHE=false npx vitest run`: **122 / 1409**, 432.2 s.
- **Why the Orchestrator made it:** a lockfile-only patch bump in one domain, with no source change. The Small Tasks exception applies. Step 7a reviews it with the rest of the sprint.

### Why the Dependabot backlog built up (read before TASK-14916)

The owner asked what the config must change so the backlog cannot rebuild. The facts, from GitHub:
- **Dependabot has opened 34 PRs in total, all on 2026-05-24,** the day after S39 switched it on. It has opened none since.
- **The open-PR caps filled that day:** nuget 10 of 10, npm 5 of 5, github-actions 5 of 5. Dependabot opens no new version-update PR while a cap is full, so it went silent for six months, through .NET 8's end of support.
- **The PRs could not merge one at a time.** One PR per package and per Dockerfile split coupled moves apart. The .NET 8 → 10 images alone came as 14 PRs (7 folders × `dotnet/sdk` and `dotnet/aspnet`), and any one of them on its own breaks the build.
- **GitHub's Dependabot alerts and security updates are switched off** on the repository: the alerts API answers "Dependabot alerts are disabled", and automated security fixes report `enabled: false`. That is why TASK-14917's advisories surfaced only at an `npm ci`.

### Owner ruling OR-F7 (2026-11-30): repository-level dependency hygiene waits for production

The Orchestrator recommended two additions beyond TASK-14916: an `npm audit` step in CI beside the .NET vulnerable-package step, and a sprint-opening checklist line in `docs/WORKFLOW.md`, "merge or close open Dependabot PRs". It also named turning on GitHub's Dependabot alerts and security updates, a repository setting only the owner can change.

> "No lets wait because we are not in production, lets just focus on the system for now."

**Recorded as deferred** (neither ruled out nor scheduled): the `npm audit` CI step, the sprint-opening Dependabot line, and the GitHub alert settings. They are revisited if the project moves toward production. A ROADMAP backlog line carries them at close (O-7). TASK-14916 proceeds as planned.

### TASK-14916: `dependabot.yml` (Orchestrator), DONE `56276d33`

*Plain language.* Dependabot now sends at most two PRs a week per kind of package: one bundling every small update, one bundling every major one. Packages that must move together arrive together. A minor-and-patch bundle that is green in CI can be merged; a major bundle is a prompt to plan the move under ADR-045 D4, never merged whole when it carries a library the frozen pins guard (the database driver, the login library, the API generator). *(Corrected at Step 7a, W-2: this said "so a green CI run means the PR can be merged".)* Versions we deliberately hold back are named in the file, so they never sit open as PRs we will not merge.

- **Groups:** per ecosystem (nuget, npm, github-actions, docker), `*-minor-patch` (`update-types: minor, patch`) and `*-major` (`major`), both `patterns: ["*"]`.
- **Ignore rules:** the eight from the plan's hold-back table, side by side (**AC-D1**):

  | Hold-back | Rule in `dependabot.yml` |
  |---|---|
  | .NET 11-tied packages | nuget `Microsoft.AspNetCore.*` and `Microsoft.Extensions.*`, `>= 11.0.0` |
  | .NET 11 images | docker `dotnet/sdk` and `dotnet/aspnet`, `>= 11.0` |
  | Npgsql 11 | nuget `Npgsql`, `>= 11.0.0` |
  | Swashbuckle 11 | nuget `Swashbuckle.AspNetCore*`, `>= 11.0.0` |
  | jsdom 31 | npm `jsdom`, `>= 31.0.0` |
  | @testing-library/jest-dom 8 | npm `@testing-library/jest-dom`, `>= 8.0.0` |
  | TypeScript 6 and 7 | npm `typescript`, `>= 6.0.0` |
  | @types/node 25+ | npm `@types/node`, `>= 25.0.0` |
  | Node 26 in CI; PostgreSQL 17/18; the SDK in `global.json` | no rule possible or needed (the table's reasons); ROADMAP lines only |

  The docker dependency names are the ones Dependabot itself used in PRs #8–#25 (`dotnet/sdk`, `dotnet/aspnet`).
- **Docker:** one entry with `directories:` over the seven folders that hold a Dockerfile. The old `/docker` entry pointed at a folder with no Dockerfile and scanned nothing. A check script confirmed every tracked `Dockerfile` is covered (7 of 7). No compose ecosystem, as planned.
- **The check:** the file parses (`js-yaml`), each ecosystem has exactly the two groups, and the rules equal the table (scratchpad `depcheck.js`).
- **What only GitHub can show:** whether Dependabot accepts the file. It validates the config once the file reaches the default branch, which happens at the close push. The C-5 read after the push checks the repository's Dependabot status for a config error.

### W5 CI edits (Orchestrator), `5ef1b7c6` (plan "final + 7")

- **The lizard report.** `-l cs` → **`-l csharp`**.
  - **Why:** lizard's `-l` takes a language **name**; its help text lists each language by `language_names[0]` (lizard master `lizard_core/options.py:55-63`), and C#'s is `csharp` (`lizard_languages/csharp.py:28-29`, where `cs` is only the file extension). So `-l cs` matched no language, and the "Cyclomatic complexity report" job has been green while measuring nothing since S39 (`aed01ad5`, the only commit with that command).
  - **Proven at C-2** (run `46396951654`): the report lists 103 warning lines, 79 distinct, of which **60 are methods above CCN 15** (the largest `SkemaEndpoints::MapSkemaEndpoints`, CCN 320); the rest are lizard's length warnings. *(Closed at Step 7a, N-2.)*
  - **A consequence, recorded:** the quality-audit skill (`.claude/skills/quality-audit/SKILL.md:183`) quoted the same command and called the artifact the "EXHAUSTIVE" universe for C# complexity. It is corrected to say so. S131's sweep substituted a pattern-level branch census for its complexity dimension (`SPRINT-131.md:160-166`), so the empty artifact was not its only coverage. The next quality sweep reads a real report.
- **The CA2100 ratchet:** `BASELINE=115` → **114**, the count since S148, as the step's own "count fell" warning asked.
- **W3 R-3, the healthcheck comments.** Both "the runtime image lacks curl / unhealthy permanently" comments now say what CI-W3 showed: every service Dockerfile installs curl, and `docker compose ps` reported all eight services healthy. The two step names lose "compose healthchecks are broken". The host-side wait loop stays the gate, unchanged. Moving to `--wait` would be a separate change.
- **The check:** `ci.yml` parses, with all seven jobs. The CI behaviour of the three edits is read at C-2.

### W5 continued: ADR-045 and the DemoSeed declaration (O-5), `6d25909b`

- **ADR-045 is drafted, checked and applied** (`docs/knowledge-base/decisions/ADR-045-dotnet-10-platform-and-refresh-proof-standard.md` and its INDEX row). It covers:
  - D1, the platform: .NET 10, owner Q2;
  - D2, the version rule;
  - D3, the hold-backs;
  - D4, the proof standard for a refresh that must change nothing, binding on every future refresh or platform move;
  - D5, the `Program` rule.
- **How it was drafted:** by the planner (Opus 5.5) into `.claude/plans/s149/ADR-045-draft.md`, with a source table of 113 claims. The Orchestrator spot-checked the riskiest claims (support dates, the four "nothing changed" exceptions, the CS1998 consequence) against their sources.
- **The drafter's report raised six points, all resolved:**
  - **D5 had an exception:** `tools/StatsTid.DemoSeed` uses top-level statements without the declaration. Ruled **(a)**: it gets `internal partial class Program { }` with the comment, so the rule holds as R-1 wrote it ("including the tools") and nobody needs the reference graph to apply it.
    - The line changes no visibility; the class was already internal.
    - Build 0 / 146; DemoSeed **180** (the committed-seed facts included); Regression non-Docker **179**.
    - The Regression tests reference the tool (`Regression.csproj:49`), so it is pinned like the four `src` services.
  - **`dependabot.yml:11`** pointed at `docs/ROADMAP.md`; it is `ROADMAP.md`. Fixed.
  - **The TypeScript hold-back** now names both tools in its revisit trigger, in the ADR and in `dependabot.yml`.
  - **Not every hold-back has an `ignore` rule** (Node 26, PostgreSQL), and **wave 4 needed two CI runs.** The ADR states both accurately.
- **The ADR's two marked placeholders** (the close date and C-2's run id, and the INDEX row's date) were filled in the close commit (C-4).

### The close-time records (O-3, O-4, O-5's rest, O-6, O-7)

| Item | Done | Commit |
|---|---|---|
| O-3 | `ADR-040:105`: a dated note, "still true on Npgsql 10.x" | `09704489` |
| O-4 | `PAT-012:62`: a dated note on Swashbuckle 10's nullable items, plus the naming-source sentence (TASK-14905 STOP R-3/R-4; c1 R-5) | `09704489` |
| O-5's rest | `ARCHITECTURE.md:12-18`, `:173` → .NET 10, C# 14, ADR-045 linked. `SECURITY.md:275` and FAIL-001 (title, `:19`, `:28`, `:57`; INDEX title) → "ASP.NET Core 8 and later", plus IdentityModel 8's `CaseSensitiveClaimsIdentity`. FAIL-001's file name stays | `09704489` |
| O-6 | `ARCHITECTURE.md:138`, `:179` and `FRONTEND.md:5`, `:7`: React 19, react-router 8. FRONTEND gains the "Supported browsers" line (TASK-14912 R-1), the corrected preview-proxy text (`:278`, R-2) and the 7 journeys. `ADR-011:73` gets a dated note | `09704489` |
| O-7 | ROADMAP: S149 done, S150 next; the dependency item's S149 outcome and OR-F7; one backlog line per hold-back (reason, revisit, the rule's text); xunit v3; the built-in OpenAPI generator; IDE0390/IDE0391; the built-app e2e pass (TASK-14912 R-2); Vite's native config (R-5). The OR-F6 preload row already exists (§ 2, Usability). `docs/QUALITY.md`: the S149 re-grade, the warning baseline 146 with CS1998's reason, anchor 149. This log's `:22` and `:27` corrected | the close candidate K |
| O-7 registers | QUAL-285, QUAL-286 (NR-4's xunit analyzer warnings), SEC-074, SEC-075 and F6 were registered when found. F-10 did not fire: CI-W3 B-2 and AC-V3 are clean. No accepted suppression or shortcut | — |

### AC-V1 … AC-V3 and AC-D1, at C-1

- **AC-V1** (the W3 stack): 16 / 16 projects on `net10.0`; `global.json` `10.0.100` + `latestFeature`; 7 / 7 Dockerfiles on `sdk:10.0` / `aspnet:10.0`; CI `10.0.x`; local and CI both on SDK **10.0.404**. The verifying grep prints nothing ✓
- **AC-V2, `dotnet list package --outdated`:** only hold-backs remain ✓
  - `Microsoft.AspNetCore.Authentication.JwtBearer`, `Microsoft.AspNetCore.Mvc.Testing` and `Microsoft.Extensions.Logging.Abstractions`, 10.0.15 → 11.0.0 (.NET 11);
  - `Npgsql` 10.0.4 → 11.0.0;
  - `Swashbuckle.AspNetCore` 10.3.1 → 11.0.1;
  - the other nine projects report no updates.
- **AC-V2, `npm outdated`:** only hold-backs remain ✓
  - `@testing-library/jest-dom` 8.0.0, `@types/node` 26.6.11, `jsdom` 31.0.1, `typescript` 7.0.2.
  - **One catch-up taken:** `eslint` 10.15.0 → **10.16.0**, a minor released after TASK-14912. Lockfile only, within `package.json`'s range, with `@eslint/config-array` 0.23.7 and that package's own `brace-expansion` copy 5.1.2 (eslint's own copy stays 5.1.0). Lint 0. Commit `3a27a5fb`.
- **AC-V3:** `dotnet list package --vulnerable --include-transitive` reports "no vulnerable packages" for all 16 projects. `npm audit --omit=dev` and the full `npm audit`: **found 0 vulnerabilities** ✓
- **AC-D1:** the side-by-side table under TASK-14916 ✓

### The close candidate

- **K:** `6fbfa02c`, the commit carrying these records.
- **C-2 on K:** run `46396951654`, green on all seven jobs (read below).
- **Locally on K:** FROZEN-CHECK prints nothing, nothing and the one `Import` line at `:21`. P-3 (i): "[ok] equal after the allow-list (116 paths, 227 schemas)", and the generated document is byte-identical to the committed one. P-3 (ii): `npm run gen:api` leaves `api-types.ts` equal to `df582c20`'s (the diff exits 0). The `shortcut(pending)` grep prints nothing.
- **C-3, Step 7a** (base `df582c20`, both lenses): cleared in cycle 1 (read below).

### C-2 judged, 2026-11-30: green on all seven jobs, run `46396951654` on K `6fbfa02c`

*Plain language.* This is the first CI run of the whole sprint together: the .NET 10 backend, the React 19 frontend, and wave 5's CI and Dependabot edits. Every job passed, and every pin that guards a pay figure, a stored record or a login decision passed by name.

Draft PR #78 on `ci/s149-k`; headSha `6fbfa02c` (K) confirmed. Read from the job logs and the trx files (the `test-results` artifact) by name.
- **Counts, all on `net10.0`:**
  - Unit 1864 / 1864; DemoSeed 180 / 180; **Regression 3009 / 3009**: executed 3009, Skipped 0, Failed 0, the Docker facts included.
  - Smoke 10 / 10; e2e 7 passed; frontend-build green, with vitest 122 files and 1409 tests.
  - gitleaks green.
- **The pins, by name:**
  - `TokenPathPinTests` 14 / 14 (L-1 … L-13 with L-5b);
  - PIN-1 2 / 2 (`DemoPayLinesPinTests.World20260115_December2025_EqualsGolden`, `…World20260715_June2026_EqualsGolden`);
  - the goldens G-1 … G-5 (`Serialization.Goldens`, 14 facts) and `PasswordHashPinTests` (L-11, 2 facts) in Unit;
  - `GoldenLegacyPinTests` 2 / 2 and `CommittedDemoSeedTests` 1 / 1 in DemoSeed.
- **The ratchet:** `CA2100 distinct sites: 114 (baseline 114)`, with no "count fell" warning, so W5's lowered baseline holds.
- **The OpenAPI drift gate:** "[ok] committed spec in sync with the live endpoint surface (116 paths, 227 schemas)".
- **Coverage:** the Unit coverage run attached `coverage.cobertura.xml`, uploaded as `coverage-cobertura`.
- **lizard, the first run with W5's fix:** 103 warning lines, 79 distinct, 60 of them methods above CCN 15 (Step 7a N-2 below).
- **The docs job:** every hard check passed:
  - db-schema in sync (74 tables); the KB INDEX (93 entries, ADR-045 included); the sprint inventory through S149;
  - the shortcut registry (23, all registered); the endpoint contracts; the OpenAPI convention gate (150 typed, 3 grandfathered).
  - Report-only: four anchored docs trail by more than three sprints (the security, quality and HR follow-up registers, and `SPRINT-140.md`), **DEBT** as at S148. The sprint INDEX no longer trails. The design-sync advisory (4 files drifted) is **DEBT**.
- **Timing:** build-and-test took 2 h 28 min, Regression 2 h 25 min of it. Regression took 1 h 22 min at CI-W3 and 2 h 21 min at CI-W4b.
- **CI-verified from here:** everything merged after CI-W3 and CI-W4b: the W4 merge, TASK-14917, TASK-14916, the W5 CI edits, the DemoSeed declaration and the eslint catch-up.
- PR #78 is closed unmerged, and `ci/s149-k` deleted, at C-5.

### C-3, Step 7a: both lenses clear the sprint (cycle 1), base `df582c20`, K `6fbfa02c`

*Plain language.* Two independent reviewers read everything S149 changed, from the last sprint's close to the close candidate, looking for anything the per-task reviews could not see. Neither found a way a pay figure, stored record, API contract, stored hash or login decision moved without a pin or CI catching it. The internal reviewer found three places where the records said more than the evidence showed. All three are fixed in this close commit's documents, so no code changed and no new candidate was needed.

| Lens | Verdict | B / W / N | Artifact |
|---|---|---|---|
| Codex (external) | **APPROVED** | 0 / 0 / 2 | `.claude/reviews/SPRINT-149-step7a-codex.md` |
| `reviewer` (internal, Fable 5.2) | **APPROVED-WITH-WARNINGS** | 0 / 3 / 5 | `.claude/reviews/SPRINT-149-step7a-reviewer.md` |
| Rulings | | | `.claude/reviews/SPRINT-149-step7a-rulings-c1.md` |

- **Codex re-ran the build (0 / 146) and Unit (1864) itself.** It checked the protected files, every test change, the Dependabot options against GitHub's reference, and lizard's language name at its tagged source.
- **The plan's exact Codex command did not work here.** Codex's first attempt, `codex review --base df582c20` as the plan names it, reviewed nothing: its read-only sandbox rejected every `git` command, and its "no findings" was a placeholder. It is kept as `SPRINT-149-step7a-codex-attempt1-blocked.log` and not counted. The counted run uses the invocation every S149 Step 5a Codex review used (`codex exec`, sandbox bypassed, an explicit read-only instruction).

**The rulings, all documents-only (in this close commit):**
- **W-1 (ADR-045 listed four exceptions to "nothing changed"):** two added. The browser floor (TASK-14912 R-1) and the Radix minors' visible defaults (TASK-14913 R-2), each with who ruled it.
- **W-2 (a grouped major PR is not "mergeable on green"):**
  - TASK-14916's plain-language line is corrected.
  - ADR-045 D3 gains the rule: a major proposal carrying a pinned-surface library is a prompt to plan a refresh under D4, never merged whole.
  - The ROADMAP hold-back line says the same.
  - The Orchestrator's message to the owner said a green grouped PR "can be merged"; the close report corrects it.
- **W-3 (six `(unproven)` NOTEs still read "open"):** each now carries its closing evidence (Node 24 hold-back; P-3 (i) byte-identical; Npgsql's items classified; G-1 green on .NET 10; no frozen file among the 146 warning sites; BCrypt cost 11 unchanged). QUAL-286's "confirm first" is marked confirmed.
- **N-1 and Codex N1 (C-2's Regression):** settled. Read by name in C-2 above: 3009 / 3009 with Skipped 0, `TokenPathPinTests` 14, PIN-1 2 / 2, the coverage attachment, and the ratchet at 114 (baseline 114) with no "count fell" warning.
- **N-2 (lizard):** closed. C-2's report lists 60 methods above CCN 15.
- **N-3 (ICU on the images):** ADR-045 and CI-W3's line reworded to what was observed. The number-text pins run on the CI runner, not in the containers. A residual is recorded.
- **N-4:** the header, ADR-045's evidence row and the eslint line corrected. `ci.yml:233-234`'s "the container healthchecks … call `curl`" (Postgres' own does not) is **found, not fixed (Low)**: a comment in a non-document file, left for the next `ci.yml` edit rather than making a K′.
- **N-5 and Codex N2 (GitHub accepting `dependabot.yml`):** read at C-5, after the push.

**M1 and M2 (Step 7a):** Codex 1 cycle (plus the blocked attempt), 0 / 0 / 2. Fable 5.2 1 cycle, 0 / 3 / 5. No BLOCKER, so no verification cycle; each fix was checked by the Orchestrator against its cited lines.

### C-4, the close (2026-11-30)

A docs-only child of K `6fbfa02c`. It holds:
- C-2's judgement;
- Step 7a's record and its documents-only fixes (ADR-045, ROADMAP's hold-back line, QUAL-286, this log);
- every filled placeholder: the close date in ADR-045 and both INDEX rows, the C-2 run id in ADR-045 D4 and the sprint INDEX, and K in this log.

FROZEN-CHECK and the `shortcut(pending)` grep were re-run on K at the close: clean.

**Owed at C-5:**
- the push to master, and the `**Test Verified**` line with the close run id;
- the model-routing register's S149 row, with "log ALLOW N / transcripts M";
- the 34 Dependabot PRs (#2 … #35) closed, each naming the commit that replaced it (AC-D2);
- GitHub's reading of `dependabot.yml`: no config error, and all seven docker folders (Step 7a N-5, Codex N2);
- PR #78 closed unmerged, and `ci/s149-k` deleted;
- the handoff closed.

### C-5, 2026-11-30

- **Test Verified:** the close commit `853012af` was pushed (`d092595f..853012af`, 80 commits, the sprint's first master push). Its CI run `46421335263` is **green on all seven jobs** with C-2's counts, read from the job logs and the trx files by name: Unit 1864 · DemoSeed 180 · Regression 3009 / 3009 (`TokenPathPinTests` 14, PIN-1 2 / 2) · CA2100 114 · Smoke 10 · vitest 1409 · e2e 7. **Attempt 1 was red on Smoke and E2E for a reason outside the code:** at 12:45Z the runner could not reach `archive.ubuntu.com`, so `apt-get update` failed while building the mock-payroll and mock-external images, and neither job ran a test. The commit changes documents only, and C-2 built the same images. Both jobs were rerun unchanged (attempt 2, 15:19Z) and passed. Not a finding.
- **The push marked PR #78 merged.** #78 was C-2's evidence PR: `ci/s149-k` at K. The push put K on master as the close commit's parent, so GitHub recorded #78 as merged at the push's second (12:43:14Z, "merge commit" `6fbfa02c`). No merge was performed, and master's history stays linear. **Lesson:** close the evidence PR before the master push. `ci/s149-k` is deleted.
- **AC-D2: the 34 Dependabot PRs #2 … #35 are closed,** each with a comment naming the commit that replaced it:
  - the Actions, `90abdfa7` (TASK-14902);
  - the images and the framework-tied packages, `c70c81a8` (the W3 merge);
  - the frontend, each task's commit and the W4 merge `2d89559c`;
  - the NuGet packages, each task's merge (`43d29385`, `cb26e557`, `0c8db9c5`, `73b2ff64`).
  - Their 34 branches are deleted, and `gh pr list --state open` is empty.
- **GitHub's reading of `dependabot.yml` (Step 7a N-5, Codex N2): accepted.** The push started four Dependabot update runs, one per entry, and all four succeeded:
  - `nuget in /.` (`46421340763`), `npm_and_yarn in /frontend` (`46421341632`), `github_actions in /.` (`46421342038`);
  - `docker` over all seven folders, named in the run's title (`46421343351`).
  - They opened no pull request: every dependency is current or held back by an `ignore` rule. Both NOTEs are settled.
- **The model-routing register's S149 row.** Drafted by a `planner` (`.claude/plans/s149/C5-routing-row-draft.md`, its report beside it; `.claude/reviews/` is outside the planner's write scope). **"log ALLOW 61 / transcripts 61"**, one to one, with no BLOCK: in its first sprint failing closed, the routing guard checked every launch and refused none. The register's `anchor-sprint` moves from 147 to 149 (S148's C-5 missed it).
- **The Orchestrator's rulings on the drafter's questions:**
  - **(1) No `adjudicator` ran in S149: a disclosed deviation.** The plan sends requirement questions to it (`PLAN-s149.md:507-509`). Three seat rulings added a user-visible change to "nothing changed": TASK-14903 R-1, TASK-14912 R-1 and TASK-14913 R-2. The drafter named only the first; the other two are ADR-045's exceptions added at Step 7a (W-1). Each was re-reviewed on Fable 5.2. TASK-14905 AL-2, an allow-list entry in a comparison tool, stays within the seat's remit. Requirement questions go to the `adjudicator` again from S150.
  - **(2) M5:** not reconstructable for S149. The log traces the missing-machinery findings "to the never-extras column" without naming a cause. From S150, each M5 line names its cause: the block, the brief or the implementer.
  - **(3) M4:** 34 is the primary figure from S149 on (every `(unproven)` mark, as checklist item 10 records them), with S148's heading-only count (28) beside it.
- **Record gaps the row found:**
  - Two `(unproven)` NOTEs were not carried into the M4 entries: TASK-14913 cycle 3's React 18.3 history paragraph, and TASK-14915 cycle 1's "exact figure of 77" (that entry has no M4 line). Both reviewers said no fix was needed, and the row counts them.
  - Step 0a's "24 comments under 16 tags" is 23 (corrected inline).
- **The handoff is closed.**
- **Teardown:** the main checkout only; master the only local branch; `ci/s149-k` and the Dependabot branches deleted.
