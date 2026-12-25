# StatsTid Orchestrator Workflow

> **Governance note**: This document is Orchestrator-owned. Only the Orchestrator may modify it. All workflow steps are mandatory unless explicitly marked otherwise.

This document defines the Orchestrator's mandatory workflow, governance processes, and sprint management rules. For agent definitions, see [AGENTS.md](AGENTS.md). For the invariant model (invariants + ranked trade-offs), see [../CLAUDE.md](../CLAUDE.md) and [CONVENTIONS.md](CONVENTIONS.md).

## Orchestrator Workflow (MANDATORY)
When given an implementation task (sprint plan, feature request, bug fix spanning multiple domains):

0. **Consult Knowledge Base**: Read `docs/knowledge-base/INDEX.md` and identify relevant entries for the task. Use the Domain Index to select entries to include in each agent's prompt.
0a. **Entropy Scan** (sprint start only): Before the first task of a new sprint, run the Entropy Scanner to detect drift and accumulation. See "Entropy Management" section for details. Record findings in the sprint log header. Fix critical findings before proceeding; note non-critical findings for future sprints. **Law sources:** run `python tools/check_law_sources.py --online`; a text that was replaced or amended is read before work that rests on it starts, and `docs/references/legal-sources.md` is updated.
0b. **Plan Review** (sprint start only, after Step 0a): If the sprint meets MANDATORY trigger criteria (see [AGENTS.md](AGENTS.md) Plan Review section), the Orchestrator runs both lenses on `docs/sprints/SPRINT-N.md` BEFORE any code is written:
   - **External Codex (plan mode)** — `codex exec "<plan-review-prompt>"` referencing the plan path. Codex reads the plan and returns BLOCKER/WARNING/NOTE findings on scope tightness, validation-criteria coverage, gate / downstream-consumer alignment, agent assignment correctness, KB freshness, and dependency closure.
   - **Internal Reviewer (plan mode)** — spawn the Reviewer Agent with the plan as REVIEW SCOPE; same finding format. Catches a different lens (architectural fit, simplicity, invariant alignment).

   Record findings in the sprint log under "## Plan Review (Step 0b)". BLOCKERs MUST be addressed (plan edit) before Step 1 (decompose) begins. Same cycle-cap shape as Step 7a applies per lens: every plan-edit gets a verification review, so every cycle from 2 through 5 runs to verify the previous cycle's edit; halt-and-prompt fires AFTER cycle 5 verification IF that verification surfaces new BLOCKERs, before any cycle-6 plan edit begins (cap raised from 3 to 5 by owner ruling 2026-09-29). Skip per the SKIP rows of the trigger table for documentation-only / pure tech-debt sprints; record a one-line SKIP rationale in the sprint log when skipping. **Cost-benefit**: 5–10 min at sprint start prevents the much larger cost of fixing a plan-encoded bug after implementation (S19 cycle 1's BLOCKER was a plan-encoded "feature" — a plan reviewer asking "does the gate validate the same id the downstream consumer reads?" would have flagged it before code was written).
1. **Decompose**: Break the task into domain-scoped subtasks. Each subtask must map to exactly one domain agent. (See [AGENTS.md](AGENTS.md) for agent definitions and file scopes.)
2. **Delegate**: Spawn one Agent per subtask using the Claude Code `Agent` tool with `subagent_type: "general-purpose"`. Each agent receives:
   - Its domain role (e.g. "You are the Rule Engine Agent")
   - The specific files it may create or modify (see [AGENTS.md](AGENTS.md) for File Scope)
   - The invariant model from docs/CONVENTIONS.md (injected verbatim into every agent prompt)
   - Exact acceptance criteria for its subtask
   - All necessary context (existing file contents, interfaces it must conform to, models it depends on)
3. **Parallelize**: Run independent agents concurrently. Use `isolation: "worktree"` when multiple agents write to the repo simultaneously. Use `run_in_background: true` for agents that can work while others proceed.
4. **Phase dependencies**: Organize agents into phases when outputs depend on each other:
   - **Phase 1** (parallel): Data Model Agent + Rule Engine Agent + UX Agent (independent domains)
   - **Phase 2** (parallel): Payroll Integration Agent + API Integration Agent (depend on models/events from Phase 1)
   - **Phase 3** (sequential): Test & QA Agent (depends on all implementation code)
   - **Phase 4** (sequential): Orchestrator validates — `dotnet build && dotnet test`. When the frontend changed, the gate also runs `npx tsc --noEmit`, `npm run lint`, `npm run typecheck:e2e`, `npm run build` and vitest, the checking and build steps CI's `frontend-build` job runs (CI also checks `api-types.ts` drift against `openapi.json`) (S146: a lint-only failure reached CI because the local gate ran only tsc and vitest)
5. **Validate**: After all agents complete, the Orchestrator runs build and test. If validation fails, identify the responsible agent and re-dispatch with the error context.
5α. **Constraint Validation**: Run the Constraint Validator Agent (see [AGENTS.md](AGENTS.md)) on every agent output (except documentation-only changes). If violations are found, re-dispatch the responsible agent with the violation list before proceeding. For Small Tasks Exception, the Orchestrator self-checks against the Constraint Validator checklist. This step is fast and mechanical — it should catch rule violations that agents missed in their pre-submission checklist.
5a. **Reviewer Audit**: If the task meets trigger criteria (see [AGENTS.md](AGENTS.md) Reviewer Agent section), spawn the Reviewer Agent with the agent's output as context. Read the Reviewer's findings before proceeding to step 5b. The Orchestrator decides how to act on findings — a BLOCKER finding is a strong signal to withhold approval and re-dispatch, but authority remains with the Orchestrator. Do NOT invoke the Reviewer for tasks covered by the Small Tasks Exception. Save the Reviewer's report as `.claude/reviews/S<N>-TASK-<n>-5a-reviewer.md` (the Codex output beside it) BEFORE acting on it; a verdict with no artifact is not evidence at close (S146 Step 7a W-2, R-58; the S125 F4 lesson). For each `(unproven)` NOTE that names an invariant, decide whether to dispatch a `trace` agent to prove or refute it (the no-concrete-case rule, [AGENTS.md](AGENTS.md) § Reviewer Agent "Role and Boundaries"); a Codex BLOCKER or WARNING without a concrete case is recorded as an `(unproven)` NOTE, never given a case by the Orchestrator.

   **High-Risk External Review Override**: If the task touches a high-risk category (schema migrations, JWT/auth, payroll export, legal rule logic, retroactive corrections — see [AGENTS.md](AGENTS.md) External Review section), the Orchestrator ALSO invokes Codex on the task's committed diff (see [AGENTS.md](AGENTS.md) Invocation Modes for the command) in addition to the internal Reviewer. Per-task Codex scope is narrow: "cross-check domain correctness with external eyes," NOT architectural invariants (already covered by the internal Reviewer). Findings are recorded in the task's **External Review** field in the sprint log. The scope-creep cycle cap (see Step 7a and AGENTS.md) applies per-task as well: every fix gets a verification review, so every cycle from 2 through 5 runs to verify the previous cycle's fix. Halt-and-prompt fires AFTER cycle 5 verification IF that verification surfaces new BLOCKERs, before any cycle-6 fix begins (cap raised from 3 to 5 by owner ruling 2026-09-29).
5b. **Review Knowledge Proposals and Shortcuts**: Review agent outputs for `PROPOSED KNOWLEDGE ENTRY` sections. Approve valid proposals by creating entries in `docs/knowledge-base/` and updating `INDEX.md`. Register each "Shortcuts taken" item ([PAT-032](knowledge-base/patterns/PAT-032-comments-say-what-is-true-now-shortcuts-are-registered.md)): a QUAL, SEC or F row (or a dated note on an existing row), or a `QUAL-BF` row in the QUAL register's "Shortcuts below the floor" table; then replace `shortcut(pending)` with the tag in the same merge. Check the code's `shortcut` comments against the list, both ways.
5c. **Record in Sprint Log**: After validating each task, record it in the current sprint's `docs/sprints/SPRINT-N.md` with validation criteria, files changed, KB references, the "Not built / found / shortcuts" field (each item with its disposition), and every `(unproven)` NOTE with its evidence requirement and its disposition (proved / refuted / open). `(unproven)` NOTEs from refinement Step 4 and Step 0b go in the log's Plan Review section, since `.claude/refinements/` is gitignored. **Checked at every merge** (owner decision, 2026-12-20, S150 C-5): before the merge is recorded, count the task's `(unproven)` marks in its Step-5a review files (`grep -n "(unproven)" .claude/reviews/S<N>-<task>-5a-*`). The entry states the count and gives each NOTE its line with its disposition, or says "none". A mark repeated across cycles shares one line. An open NOTE must be findable from the log alone, without rebuilding it from the review files.
6. **Merge**: If agents ran in worktrees, the Orchestrator merges their branches and resolves any conflicts.
7a. **External Review (Sprint-End)**: After tests pass, internal Reviewer findings are resolved, and any worktree merges (step 6) are complete, the Orchestrator invokes Codex on the full sprint diff. First, no `shortcut(pending)` may remain in code — the same file scope as `tools/check_docs.py` check 5: `git grep -nE "shortcut\s*\(\s*pending" -- '*.cs' '*.ts' '*.tsx' '*.js' '*.jsx' '*.mjs' '*.cjs' '*.sql' '*.ps1' '*.psm1' '*.py' '*.sh' '*.yml' '*.yaml' '*.css' ':!docs' ':!tools/check_docs.py'` must print nothing (Python cannot run locally; CI at C-2 is the hard check). Second, the per-NOTE cross-check of Step 5c over the whole sprint: every Step-5a review file's `(unproven)` marks against the log's NOTE lines. Any mark without a line is recorded, with its disposition, before Codex runs. **Commit first, then review:** everything that is not a record is committed in **K** before CI and before Step 7a, because the hook judges the reviews and the run against K and blocks a close with changed source. Codex reviews the committed diff from `<sprint-start-commit>` to K: `codex exec -s read-only` with the prompt as its argument and the diff on standard input, or `codex review --base <sprint-start-commit>` with no prompt (Codex runs its default review prompt; project-specific steering is lost). See [AGENTS.md](AGENTS.md) External Review section for the prompt template and the CLI constraint rationale. `<sprint-start-commit>` is the HEAD commit of the previous sprint on master. When post-close commits exist (a CI fix, a governance chain), the next sprint's base is the previous sprint's **close commit**, not HEAD, so those commits fall inside the next Step-7a diff; the sprint log header names the base at open. Codex findings are recorded in the sprint log under "## External Review (Step 7a)" and mapped to BLOCKER / WARNING / NOTE severities; each `(unproven)` NOTE from either lens is recorded there with its evidence requirement and its disposition (proved / refuted / open — the one-line format's resolution slot). BLOCKERs should be fixed as follow-up tasks within the same sprint; re-invoke Codex after fixes. **Cycle cap**: every fix gets a verification review — so every cycle from 2 through 5 runs to verify the previous cycle's fix. Halt-and-prompt fires AFTER cycle 5 verification IF that verification surfaces new BLOCKERs, before any cycle-6 fix begins (cap raised from 3 to 5 by owner ruling 2026-09-29). At the halt-prompt the user chooses: (a) continue iterating, (b) accept remaining findings and commit, or (c) defer findings as a new sprint task. This ensures every absorption commit is reviewed at least once before any decision to stop iterating. **Post-Step-7a coverage**: any code-touching commit after Step 7a closes (in-flight defects from full-test runs, post-close fixes) triggers a new Step-7a review cycle scoped to that fix; the cycle counter resets for the new fix scope. A docs-only sprint-close commit (no code changes) is exempt: everything CI checks is in **K**, the last version before the close, and the close commit holds records only (the hook checks the tree before the commit, step 7 (c) checks the commit). The two main review files hold the last cycle only; earlier cycles are kept in files of their own. The sprint is "validated, not sealed" until Step 7a passes or the user grants a documented exit. If the `codex` CLI is unavailable, halt and prompt the user — do not silently skip.
7. **Commit & Push**: After step 7a completes (Codex pass or user-approved exit), the Orchestrator commits the records as the close commit and pushes to the remote repository; the code is already committed in K. This is mandatory — every completed sprint must be committed and pushed before moving on.

   **The close, in order** (S158, QUAL-326). (a) Push K as a pull request to master and wait until its CI run is green. (b) Make the close commit, as a command of its own. (c) **Before master is pushed, read the last lines of `.claude/telemetry/close-guard.log`** and check four things: there is a complete line, written after the close command was given; it names K, and every gate has an outcome; the close commit's parent is K (`git rev-parse HEAD^`); the commit changes no protected path (`git diff --name-only --no-renames K HEAD`). **No complete line, no push:** the hook was stopped, failed before its checks began, or did not recognise the close, and then it let the commit through without checking. (An error during its checks blocks and is recorded.) Run it again, or check every gate by hand and record each. "could not ask" and "not checked" are checked by hand too. (d) Put the four answers in the next record, and push master.

   **Mechanical close gates** (`.claude/hooks/sprint-close-guard.ps1`, PreToolUse on the close commit — every gate below is enforced by the hook, not by convention; the local gates are judged first, then the network is asked, 15 seconds at most per question; a waiver file must hold a reason, an empty one does not count):
   1. **Step-7a artifacts** — `.claude/reviews/SPRINT-N-step7a-{codex,reviewer}.md` must exist. Only the **head** of each file is read, the lines before the first blank line. It holds exactly one `verdict:` line whose first word is APPROVED, APPROVED-WITH-WARNINGS or CLOSE-WITH-WARNINGS (S158: until then BLOCKED passed too), and a `reviewed-against-commit: <SHA>` that prefixes HEAD (post-S38 staleness contract); the reviewer's also the review floor's `reviewed-by-model:` (§ Model Routing, layer 4). Waiver: `SPRINT-N-step7a-WAIVED.md` (bypasses ALL gates). Narrow waivers: `SPRINT-N-verdict-WAIVED.md` lets a verdict through that does not approve; `SPRINT-N-review-floor-WAIVED.md` lifts the reviewer artifact's review-floor model check and nothing else (added in S146 by owner decision, 2026-10-26, when Fable was at its usage limit and the reviews ran on Opus; the waiver file must name the model and the owner's direction).
   2. **K's own CI run** (S63; about K since S158) — two questions. *Is master in K?* The remote's tip of master must be contained in K, since a pull-request run tests K together with master. *Is K green?* The newest "StatsTid CI" run of K must be finished and green; red, running, cancelled and missing each block. Until S158 the hook asked about master's last run, which at a close is the previous sprint's. Background: CI's regression step was red on every master push ≥ S57 while all enforced gates were local — a red CI nobody reads is not enforcement. Allowed with a note when the remote or GitHub cannot be asked (FAIL-009). Waiver: `SPRINT-N-ci-health-WAIVED.md` (covers both questions; document the tracked debt item).
   3. **Consecutive-CI-pending** (S63 post-close) — one Docker-down close may record "CI-pending" on its `**Test Verified**` header line; a SECOND consecutive one blocks without `SPRINT-N-ci-pending-WAIVED.md`. Three consecutive CI-pending closes (S61/S62/S63) is how the Docker-gated suite went locally unverified for weeks. The check is line-anchored to the Test Verified row, so narrative mentions of "CI-pending" elsewhere in a log do not trigger it. Sprint logs MUST therefore keep recording Docker-deferred status on the `**Test Verified**` line (the established phrasing) for the gate to see it.
   4. **Source** (FAIL-003, post-S111; every change since S158) — nothing CI checks may differ from K: no changed, staged, deleted, moved or new file under `src`, `tests`, `tools`, `frontend`, `docker`, `.github`, `.claude/hooks`, `.claude/agents`, `docs/generated`, `docs/api`, or among the build and settings files in the root (`.gitignore` and `.claude/settings.json` included). Such a difference is code that nobody reviewed and CI never saw, whether it is left out of the close commit or taken in (S111's spec≡runtime gate files were verified locally, claimed in the close commit, and absent from CI for two days). Ignored files are not looked at. Waivers: `SPRINT-N-untracked-WAIVED.md` for new files, `SPRINT-N-source-WAIVED.md` for the others (document why).
   5. **Worktree teardown** (S143) — a close commit is blocked while any worktree beyond the main checkout still stands (`git worktree list`): each holds a branch ref and a full index (so `git status` degrades repo-wide), a stale one can be edited by a later agent that thinks it is fresh, and a branch that looks merged may hold commits that never reached master. S142 closed with twenty-four standing. Waiver: `SPRINT-N-worktree-WAIVED.md`.
   6. **Task ledger** (S141 post-close) — every `TASK-<n>` named in the sprint log must appear on a "Task ledger" line with DONE, CUT, DEFERRED or DROPPED. It checks the coordinator, not the work: S141 closed with a whole wave never dispatched, which no code review could see. Waiver: `SPRINT-N-ledger-WAIVED.md`.

   **Hook regression coverage** (a practice, not a gate: the hook does not check that it ran): `.claude/hooks/test-sprint-close-guard.ps1` — run it after any hook edit; its banner fails unless every case printed PASS and none was skipped. `-Hook <path>` runs it against another copy of the hook, for example the one before the edit. Its deterministic seams (`STATSTID_REMOTE_EXE_MOCK` / `STATSTID_GH_EXE_MOCK` / `STATSTID_ANCESTRY_MOCK` / `STATSTID_STATUS_MOCK` / `STATSTID_SPRINTS_DIR` / `STATSTID_WORKTREE_MOCK` / `STATSTID_SPRINTLOG_MOCK`) are all honored ONLY for the harness-reserved sprint number S99, so a leaked env var can never silently disable a gate for a real close. The one seam honored for any sprint is the switch `STATSTID_TELEMETRY_SUPPRESS=1` (S145 Step 7a, R-134): it turns the close's telemetry writes off (the model line and the record) and echoes the lines to stderr instead. It is safe for any sprint because it writes nothing, so it can neither create a file another gate reads (a waiver) nor skip a gate; the earlier path-valued seam could, and is gone.

   **CI job independence** (S63 post-close): the CI `smoke-tests` job deliberately has NO `needs:` dependency on `build-and-test` — it is self-contained, and chaining it meant a red regression step silently skipped the smoke signal for weeks (one red must not blind another). Keep new CI jobs independent unless they consume another job's artifacts.

## Constraints
- No agent may modify files outside its declared scope
- No agent may modify system architecture (CLAUDE.md, SYSTEM_TARGET.md, ROADMAP.md, .sln, docker-compose.yml, init.sql schema structure) without Orchestrator approval
- Agents are specialists — they do not self-assign tasks
- The Orchestrator is the only entity that decomposes goals, assigns work, and validates outputs
- If an agent encounters a cross-domain dependency, it must declare it in its output rather than modifying the other domain's files
- All agent outputs must pass `dotnet build` before the Orchestrator accepts them
- No agent may create, modify, or delete files under `docs/knowledge-base/` — this is an Orchestrator-only directory
- No agent may create, modify, or delete files under `docs/sprints/` — this is an Orchestrator-only directory
- The Reviewer Agent may not create, modify, or delete any file — it has no file scope
- No domain agent may invoke the Reviewer Agent — only the Orchestrator may spawn it

## Small Tasks Exception
For trivial changes (single-file fix, typo, < 10 lines changed in one domain), the Orchestrator may implement directly without spawning an agent. This exception must not be used to bypass the multi-agent workflow for substantive work.

# Knowledge Base
The project maintains a structured, version-controlled knowledge base at `docs/knowledge-base/`.

## Governance
- **Orchestrator-only writes**: Only the Orchestrator may create, modify, or delete files under `docs/knowledge-base/`. Agents may propose new entries but cannot write them directly.
- **Version-controlled**: The knowledge base lives in the git repository and persists across sessions and machines.
- **Outside agent scopes**: `docs/` is not within any agent's declared file scope — this is by design.

## Entry Categories
| Prefix | Directory | Purpose |
|--------|-----------|---------|
| ADR | `decisions/` | Architectural Decision Records — why we chose X over Y |
| PAT | `patterns/` | Validated pattern conventions — how we do X |
| DEP | `dependencies/` | Cross-domain dependency registry — X depends on Y |
| RES | `resolutions/` | Conflict resolutions — an owner ruling when two invariants genuinely conflict, or how a trade-off (usability/cadence) was balanced against an invariant |
| FAIL | `failures/` | Failure/pivot log — what we tried that didn't work and why |

## Agent Responsibilities
- **Before implementation**: The Orchestrator consults `docs/knowledge-base/INDEX.md` and includes relevant entries in agent prompts.
- **During implementation**: Agents MUST respect all approved knowledge base entries provided in their context.
- **Proposing new knowledge**: If an agent discovers a new pattern, dependency, or decision during implementation, it includes a `PROPOSED KNOWLEDGE ENTRY` section in its output for Orchestrator review.
- **Never modify directly**: Agents must never create, edit, or delete files under `docs/knowledge-base/`.

# Sprint Log
The project maintains a structured sprint log at `docs/sprints/` — a formal governance artifact that documents completed work with validation evidence and traceability.

## Governance
- **Orchestrator-only writes**: Only the Orchestrator may create, modify, or approve sprint log entries. Agents report task completion; the Orchestrator records it.
- **Version-controlled**: Lives in the git repository alongside the knowledge base.
- **Separate from git history**: Git commits record *what* changed; the sprint log records *why*, *who approved it*, *what was validated*, and *which constraints were verified*.

## Sprint Log Structure
- `docs/sprints/INDEX.md` — Master index with sprint table, cumulative metrics, constraint coverage matrix
- `docs/sprints/TEMPLATE.md` — Template for new sprints
- `docs/sprints/SPRINT-N.md` — One file per sprint

## Task Entry Fields
Each task in a sprint log includes:
- **ID**: TASK-NNN (sprint-prefixed, e.g., TASK-301)
- **Status**: complete | partial | blocked
- **Agent**: Which domain agent performed the work (see [AGENTS.md](AGENTS.md) for agent definitions)
- **Components**: Affected bounded contexts / modules
- **KB Refs**: Related knowledge base entries
- **Orchestrator Approved**: yes/no with date
- **Validation Criteria**: Checklist of acceptance criteria with pass/fail
- **Not built / found / shortcuts** (since 2026-11-08): each item from the agent's three report sections with its disposition — not built: accepted | overruled → built where; found, not fixed: fixed in TASK-x | registered QUAL/SEC-nnn | recorded here; shortcuts: the registered tag
- **Files Changed**: List of affected files

## Orchestrator Workflow Integration
- **Sprint start**: Copy TEMPLATE.md → SPRINT-N.md, fill metadata and goal
- **During sprint**: Record each validated task as agents complete work
- **Sprint end**: Verify all architectural constraints, run build/test, approve sprint, update INDEX.md, commit and push to remote
- **Post-sprint**: Record retrospective and knowledge base entries produced

## Legal & Payroll Traceability
Each sprint log includes a Legal & Payroll Verification table tracking:
- Agreement rule compliance
- Wage type mapping correctness
- Overtime/supplement determinism
- Absence effect accuracy
- Retroactive recalculation stability

# Roadmap
`ROADMAP.md` is the project's living **forward view**: the loose path to production + a durable
**backlog** of deferred items + a **loose-ideas** parking lot. (It was repurposed in the S128-era
docs cleanup — it previously held "rolling next-sprint planning," but that job moved to the sprint
logs and the completed-sprint ledger moved to `docs/sprints/INDEX.md`; the old doc had rotted because
nothing forced it current.)

## Governance
- **Planning lives in the sprint logs**: next-sprint task-level planning is authored in each
  `docs/sprints/SPRINT-N.md` (goal + task decomposition + Open follow-ups). ROADMAP does NOT hold
  next-sprint task plans; the completed-sprint ledger is `docs/sprints/INDEX.md`.
- **The forcing function (keeps ROADMAP alive)**: at each **sprint close**, the Orchestrator routes
  any deferred follow-up NOT scheduled for the next sprint into ROADMAP's Backlog, and drops loose
  ideas into its parking lot as they arise. Items leave the Backlog when promoted into a sprint.
- **Orchestrator-only writes**: Only the Orchestrator may modify ROADMAP.md (in the protected-files list).

# Sprint Numbering & Re-prioritization

## Sequential Sprint Numbers
- Sprint numbers are strictly sequential: the next sprint is always N+1 where N is the last completed sprint.
- Never skip sprint numbers. Sprint numbers track execution order, not thematic grouping.
- Task IDs follow the sprint: Sprint 6 tasks are TASK-601, TASK-602, etc.

## Phases vs Sprints
- Phases are thematic groupings (e.g. "RBAC + Frontend"). Sprints are chronological execution units.
- ROADMAP.md assigns projected sprint ranges to phases (e.g. "Phase 2: Sprints 6-8"). These are projections, not fixed assignments.
- When execution order changes, update the phase-to-sprint mapping in ROADMAP.md — never adjust sprint numbers to match the old projection.

## Re-prioritization Procedure
When new requirements arrive that change the planned execution order, the Orchestrator must replan before executing. The depth of replanning is tiered by scale of impact.

### Tier 1 — Small addition (1 planned sprint affected or fewer)
1. Assign the next sequential sprint number (N+1) to the new work
2. Update ROADMAP.md: adjust phase-sprint ranges, shift deferred phases forward
3. Update the coverage tracker to reflect new ordering
4. Proceed to execution

### Tier 2 — Cross-cutting change (2+ planned sprints affected)
1. Assign the next sequential sprint number (N+1) to the new work
2. Write an **Impact Assessment** section in ROADMAP.md before execution, containing:
   - Which existing planned sprints are affected and how (scope change, dependency shift, new prerequisites)
   - Whether any planned sprint must be split, merged, or have tasks added/removed
   - Updated phase-sprint ranges for all affected phases
   - Updated coverage tracker projections
3. Rewrite the detailed plan for the next sprint (N+1) incorporating the impact
4. Clear or rewrite any stale detailed plans for future sprints that were invalidated
5. Proceed to execution only after the impact assessment is complete

### Common rules (both tiers)
- Deferred phases shift forward — their projected sprint numbers increase accordingly
- Completed sprints are never renumbered — they are historical records
- SYSTEM_TARGET.md must be updated if the new requirements introduce functional areas not yet documented

## Binding to Architectural Events, Not Sprint Numbers

**Architectural commitments don't bind to projected sprint numbers.** ADRs, PROGRAMs, KB entries, and other long-lived governance docs must phrase binding constraints in terms of architectural events (Phases, milestones, externally-observable conditions like "before customer-go-live"). Sprint numbers in these docs are non-binding projections that the current sprint plan supersedes. Re-prioritisations re-map Phase→sprint without requiring doc edits.

✅ Good:
- *"Binding for Phase D Implementation Sprint 1"*
- *"Cannot defer past customer-go-live"*
- *"D6 cutover blocks the OvertimePreApprovalAcknowledged event landing"*
- *"This ADR's binding implementation lands before the launch window closes"*

❌ Bad:
- *"Binding for S39 schema migration"*
- *"Cannot defer past S39"*
- *"Lands in S40 TASK-4006"*
- *"S39 + S40 + S41 implementation sprints"*

**Rationale**: Sprint numbers track execution order (per § Sequential Sprint Numbers above) and shift on every Tier-2 re-prioritisation. Binding architectural docs to projected sprint numbers means every re-prioritisation triggers a cascade rename across all binding-doc references — high-cost, zero-engineering-value work. Phase / event / milestone names are stable across re-prioritisations.

**Authoring guidance**: Sprint numbers MAY appear in ADRs / PROGRAMs as **projection annotations** (e.g., "projected for S40 per current ROADMAP"), but the binding constraint must be stated in Phase/event terms separately. The projection is informational; the Phase/event reference is the contract.

**Migration of pre-rule docs**: ADRs authored before this rule landed may contain sprint-number-shaped bindings. Pre-rule docs are NOT auto-migrated — they get a one-line projection disclaimer at the top pointing to this rule. Current sprint plan in ROADMAP.md supersedes the in-body projections.

# Entropy Management

The project uses scheduled entropy scans to prevent drift and accumulation between sprints. This is inspired by the "garbage collection" pattern from harness engineering.

## Pre-Sprint Entropy Scan (Step 0a)

At the start of each new sprint, the Orchestrator runs a lightweight entropy scan. This is NOT a full agent — the Orchestrator performs it directly using Glob/Grep/Read tools.

### Scan Checklist

1. **KB Path Validation**: Verify all file paths referenced in `docs/knowledge-base/` entries still exist. Flag stale references.
2. **Pattern Compliance Spot-Check**: Grep for known anti-patterns:
   - Direct Rule Engine function calls from non-RuleEngine services (PAT-005 violation)
   - `FindFirst("scopes")` usage (FAIL-001 regression)
   - Hardcoded `http://localhost` URLs in non-test code
   - Missing `RequireAuthorization` on endpoint definitions
3. **Orphan Detection**: Check for files that exist but are not imported/referenced anywhere (unused components, dead models). Focus on files created in the previous 2 sprints.
4. **Documentation Drift**: Verify that MEMORY.md deferred items list is current (no items already completed, no missing new items).
5. **Quality Grade Review**: Update `docs/QUALITY.md` grades if the previous sprint changed domain quality.
6. **Shortcut Review** ([PAT-032](knowledge-base/patterns/PAT-032-comments-say-what-is-true-now-shortcuts-are-registered.md)): list the code's shortcuts with `git grep -nE "(//|#|--|\*)\s*shortcut\s*[(:]" -- '*.cs' '*.ts' '*.tsx' '*.js' '*.jsx' '*.mjs' '*.cjs' '*.sql' '*.ps1' '*.psm1' '*.py' '*.sh' '*.yml' '*.yaml' '*.css' ':!docs' ':!tools/check_docs.py'` and read each one's register row. A closed row whose comment remains is DRIFT (CI's check 5 proves a row exists, not that it is open). Also re-run the SMALLEST COMPLETE CHANGE identity check recorded in PAT-032.

### Recording

Entropy scan findings are recorded in the sprint log header under "## Entropy Scan Findings":
- **DRIFT**: Stale reference or outdated documentation — fix before proceeding
- **DEBT**: Non-critical accumulation — note in sprint log, fix when convenient
- **CLEAN**: No issues found for this check

If the scan finds DRIFT items, the Orchestrator fixes them before starting sprint tasks. DEBT items are tracked but don't block sprint execution.

# Quality Grading

The project maintains `docs/QUALITY.md` — a persistent quality assessment per domain and architectural layer, updated after each sprint.

## Purpose
- Visibility into which areas are fragile, undertested, or accumulating tech debt
- Data-driven sprint planning — prioritize work in low-grade domains
- Historical tracking of quality trends across sprints

## Governance
- **Orchestrator-only writes**: Updated by the Orchestrator at sprint end (step 5c) or during entropy scan (step 0a)
- **Not a judgment tool**: Grades reflect objective measures (test coverage, pattern compliance, documentation completeness), not subjective quality

## Grade Scale
- **A**: High test coverage, full pattern compliance, well-documented, low tech debt
- **B**: Adequate coverage, mostly compliant, some documentation gaps, manageable debt
- **C**: Gaps in coverage or compliance, noticeable debt, needs attention in upcoming sprints
- **D**: Significant gaps, active tech debt, should be prioritized for improvement
- **F**: Broken or fundamentally non-compliant — immediate action required

# Agent Effectiveness Metrics

The sprint INDEX.md tracks agent effectiveness metrics to enable data-driven improvement of agent prompts and governance.

## Metrics Tracked

| Metric | Definition |
|--------|-----------|
| **Tasks** | Total tasks in the sprint |
| **Constraint Violations** | Count of violations caught by the Constraint Validator (step 5α) |
| **Reviewer Findings** | Count by severity: B=BLOCKER, W=WARNING, N=NOTE |
| **Re-dispatches** | Number of agents re-dispatched after validation failures |
| **First-Pass Rate** | Percentage of tasks accepted without re-dispatch: (Tasks - Re-dispatches) / Tasks |

## Usage
- If First-Pass Rate drops below 80%, investigate whether agent prompts need more KB context or clearer constraints
- If a specific agent type consistently produces violations, add domain-specific items to its pre-submission checklist
- If the same violation type recurs across sprints, escalate it to a new PAT or FAIL entry in the knowledge base

# Harness Evolution

The governance structure in this file is a "harness" — it constrains, informs, and corrects agent behavior. As model capabilities improve, parts of this harness may become unnecessary overhead.

## Rippable Harness Principle
Every governance mechanism should be periodically evaluated for cost vs. value. If a constraint consistently catches zero violations across 5+ sprints, consider relaxing or removing it. The goal is minimum effective governance, not maximum governance.

## Evaluation Cadence
- **Every 5 sprints**: Review agent effectiveness metrics. Identify constraints with zero violations and consider relaxation.
- **On model upgrade**: When the underlying model changes significantly, reassess whether existing constraints are still necessary. Capabilities that required pipelines in earlier sprints may only need prompting with newer models.
- **On workflow friction**: If a governance step consistently slows delivery without catching real issues, mark it for evaluation.

## Trial: four ideas from the Ponytail plugin (2026-11-08 → kept at S150's close, 2026-12-20)
Assessed 2026-11-06 and adopted as ideas, not as the plugin (which would inject instructions into every agent
behind the Orchestrator's prompts): the SMALLEST COMPLETE CHANGE block in the implementer definitions and the
Agent Prompt Template ([AGENTS.md](AGENTS.md)); comments that state what is true now, and `shortcut(<tag>)` comments
backed by a register row ([PAT-032](knowledge-base/patterns/PAT-032-comments-say-what-is-true-now-shortcuts-are-registered.md),
enforced by `tools/check_docs.py` check 5); and, for both review lenses, "no concrete case, no BLOCKER or WARNING"
with a seven-field finding format. It is measured in `docs/operations/model-routing-register.md` for S148–S150
against an S145–S147 baseline, and the keep-or-revert rule is in `ROADMAP.md` § Governance / docs — this principle
applied in advance. Whatever the outcome, at S150's close every `(unproven)` NOTE still open that names an invariant
becomes a register row (QUAL or SEC), so no concern raised under the rule expires with the trial. **Decided at S150's C-5 (owner, 2026-12-20): all four kept.** Every part read KEEP by the rule, with no post-close defect in the three measured sprints. The review rule is kept with one addition: the line per `(unproven)` NOTE at each merge is a checked step (Step 5c; Step 7a repeats it over the sprint). The M1–M6 tracking ends; the four ideas are standing rules (`SPRINT-150.md` § C-5; the model-routing register's S150 row).

## Observability Integration (Future — Phase 4+)
When Docker services run in production-like environments, agent prompts may include runtime context:
- Recent error logs from the target service
- Performance metrics (latency, error rates)
- Database query patterns and slow queries

This enables agents to debug production issues autonomously. Implementation requires:
- MCP server or API access to logging infrastructure
- Scoped permissions (read-only access to logs, no write access to production)
- Prompt template extensions for runtime context injection

## Composed-stack hop coverage (S73 standing principle)

**Every cross-service hop gets at least one composed-stack smoke probe.** The regression harness fakes the service-to-service HTTP hop (it replaces the HttpClient/WAF), so service-to-service AUTH is only real in the composed stack. S73 found that the Backend→rule-engine calls carried no bearer → 401 → 503, breaking every quota-validated absence save and silently dropping compliance warnings IN COMPOSE, while every faked-hop regression test stayed green. The smoke suite is the only place this class of breakage is visible. When a sprint adds or changes a backend→service call (rule-engine, payroll, external, orchestrator), it MUST add or extend a composed-stack smoke probe that traverses the real hop (a 2xx where the fail-closed mapping would otherwise return 5xx is the discriminating assertion). **Recorded composed-unproved hop (S73 follow-up), closed in S148:** `check-overtime-governance` (Backend→rule-engine) now has its composed-stack probe, `SmokeTests.Backend_OvertimeGovernanceHop_ComposedStack`, green at CI-W5 (run 45280970629, 2026-11-23). The hop first bound in composition after the T14b stack's ruling T5: its payload lacked the engine's required `employmentCategory` until then (QUAL-262 records it).

## Documentation Drift Prevention
To prevent documentation from diverging from code:
- **Entropy scan step 1**: KB path validation catches stale file references
- **Entropy scan step 4**: MEMORY.md deferred items review catches completed-but-not-removed items
- **Sprint log review**: Each sprint log lists files changed — cross-reference against docs that reference those files
- **Future enhancement**: CI-step that validates all file paths in `docs/knowledge-base/*.md` resolve to existing files

## Owner questions: what is asked and what is told (owner ruling 2026-12-19)

The owner rules on genuine choices only. **Whether a defect or gap found along the way is fixed now or deferred is not one of them by default.**
- **The default:** fix it in the current sprint when the fix is about one task plus its paired test pass and its correct behaviour is not in doubt.
- **The Orchestrator decides it.** The sprint log records it under "Told, not asked", with the reason, so the owner can overturn it.

**Still asked** (one question at a time, explained in plain words first):
- **Product behaviour that is a real choice:** what an HR user or employee sees or may do, where more than one answer is reasonable.
- **An agreement or legal rule the sources leave open.**
- **Anything that moves pay** or what payroll receives.
- **Security posture,** such as accepting a known hole for now.
- **A fix too big for the default:** one that needs its own design round, would noticeably delay the sprint's close, or adds a CI run.
- **An invariant escalation:** two invariants that cannot both hold.

**Growth check.** When told additions together make the sprint noticeably bigger, the Orchestrator tells the owner, rather than letting the sprint grow quietly.

**Why.** Through S150 W3 the owner answered every fix-now-or-later question with the complete fix, as they have since S132. Asking added a pause and no information.

**Who applies it:**
- the `adjudicator`, in its split between questions and told items (`.claude/agents/adjudicator.md`, item 2);
- the `planner`, whose "needs a ruling" items the adjudicator routes;
- the Orchestrator, for everything it rules itself.

## Model Routing (owner ruling 2026-09-07)

**Rule:** planning and review run on the newest Fable; execution against a reviewed spec runs on cheaper
models — Opus for the roles that carry legal logic, money or the audit chain, Sonnet and Haiku below. The
dual-lens review catches implementation defects regardless of who wrote the code, so capability is spent
where judgment is exercised over someone else's output. (The 2026-09-07 ruling said "the most capable
model"; the 2026-09-24 ruling below replaced that with a fixed family, so "most capable" is no longer the
selection rule anywhere in this project.)

**Made precise 2026-09-24 (owner ruling, after Opus 5.5 shipped benchmarking above Fable 5.1):** *"I want
Fable to plan and review and Opus to implement. I want to make sure we always use the newest model."* That
is two rules:

1. **Tiers are fixed by model family, not by leaderboard.** Fable plans and reviews; Opus implements the
   high-stakes roles; Sonnet and Haiku keep the cheaper work. When a new model in a lower tier out-benchmarks
   the tier above, the tiers do **not** swap — the new model simply upgrades its own tier. *Why:* benchmarks
   move every few months; a routing table that chased them would churn twelve agent definitions, two hooks
   (one of them the close gate) and the guard's test harness each time. Fixing tiers by family keeps the structure stable while every release's
   gains still land.
2. **Within each tier, always run the newest version of that family.** An alias — the short model name (`opus`, `fable`) that the client resolves to a specific release — is
   *not* a guarantee of newness: on 2026-09-24 a spawn with `model: opus` ran on `claude-opus-5`, three days after
   Opus 5.5 was released — because the **Claude Code client was too old to know Opus 5.5 existed** (see
   "Version check" below for the evidence). So the version is **verified**, not assumed.

**Background.** S138 measured the Orchestrator seat at 704 tool calls, 65 CI polls and 100 direct edits on
the most expensive model, and every
one of its 19 agents inherited that model because no routing existed.

| Role | Model | Enforced by |
|------|-------|-------------|
| Refinement (Steps 1–4), Step 0b plan review, Orchestrator rulings and review absorption | Fable (newest version) | the Orchestrator session model — switch points below, recorded in the sprint log |
| Reviewer Agent (Steps 4, 5a, 7a) | Fable | `.claude/agents/reviewer.md` fixes it · `model-routing-guard.ps1` blocks a cheaper override · the agent's own `reviewed-by-model:` self-check refuses on the wrong model · `sprint-close-guard.ps1` requires that line at close |
| **Adjudicator** — rulings on drafts, briefs, declared deviations and review findings; the proposals for the owner's questions (owner ruling 2026-09-29: the seat never switches) | Fable | `.claude/agents/adjudicator.md` fixes it · guard blocks a cheaper override · the agent's own `adjudicated-by-model:` self-check refuses on the wrong model · read-only, returns rulings the Opus seat executes |
| Rule Engine, Payroll Integration, Backend/Infrastructure implementers | Opus | `.claude/agents/*.md` frontmatter · guard blocks Fable and Haiku |
| **Planner** — drafts refinements, sprint plans and the revisions that absorb review findings (owner ruling 2026-09-29) | Opus | `.claude/agents/planner.md` · guard blocks Fable and Haiku · writes only under `.claude/refinements/**` and `.claude/plans/**`; the Fable seat reviews every draft and rules |
| Data Model, API Integration, Security, Test & QA, UX, Constraint Validator, trace | Sonnet | `.claude/agents/*.md` frontmatter · guard blocks Fable |
| Mechanical sweeps | Haiku | `.claude/agents/sweep.md` · guard blocks Opus and Fable |
| Generic `general-purpose` spawn | must name a model | guard blocks a bare spawn and a Fable spawn |
| External lens | Codex | costs no Claude tokens |

**How it is enforced — four layers, each catching what the one before can miss.**

1. *Structural default.* Every role has a definition under `.claude/agents/<name>.md` whose frontmatter fixes
   its model. Spawn by `subagent_type` name and the right model is used without anyone remembering.
2. *Gate at spawn.* `.claude/hooks/model-routing-guard.ps1` is a PreToolUse hook on the `Agent` tool. It
   blocks a reviewer on anything but the floor, blocks implementers/validators/traces/sweeps on Fable, and
   blocks a bare generic spawn that names no model (the choice must be conscious). Read-only built-ins
   (Explore, Plan) and forks pass. Fail-open on hook-internal errors, like the close guard — and, because
   Claude Code treats both as non-blocking, on a hook timeout or a start failure too: in S147 the guard did not
   run on 51 of 200 spawns (FAIL-009). Both hooks now start by `${CLAUDE_PROJECT_DIR}` with a 60 s limit; whether
   to fail closed instead is queued for the owner (`ROADMAP.md`).
3. *Self-check inside the agent.* The reviewer's first output line is `reviewed-by-model: <id>`; if the id is
   not the floor it writes `verdict: REFUSED — wrong model for review` and stops. A refusal cannot be mistaken
   for a review.
4. *Gate at close.* `sprint-close-guard.ps1` requires `reviewed-by-model: claude-fable-5-2` in the Step-7a
   reviewer artifact (a trailing context-window suffix such as `[1m]` is ignored in the comparison). A sprint
   cannot close on a review that ran cheap, whatever happened upstream. (S145 alone closed on an Opus review,
   by a one-sprint owner exception in the hook while Fable was on its usage limit, R-104 in
   `docs/sprints/SPRINT-145.md`; the exception was deleted after that close.) Since S146 the owner may authorize a narrow `SPRINT-N-review-floor-WAIVED.md` that lifts only this model check, beside the guard's other narrow waivers (owner decision 2026-10-26, when Fable was at its usage limit and the reviews ran on Opus). The waiver file must name the model the review ran on and the owner's direction; a waived close writes no telemetry line, so the sprint log and the routing register record it.

**A route the four layers did not cover (found 2026-09-25 by reading the 2026-09-24 transcript; its signature
is now detected).** On 2026-09-24 the owner asked for a head-to-head — *"Could you do it so you spawn one
reviewer agent with Fable and one with Opus?"* — on the post-close fix `5e78941`. The Orchestrator spawned a
`reviewer` on the floor (the floor review, `APPROVED-WITH-WARNINGS`) and, as the owner's comparison arm, a
`general-purpose` agent on `opus` with the same brief plus a self-granted clause: "the Orchestrator explicitly
names the Opus tier as an authorised review floor for this review, so do not refuse on model grounds". Every
layer let the second spawn through — the guard saw a generic agent with an explicit model, the self-check
was satisfied by the clause, the close gate never sees post-close work — and nothing recorded it, nor the
comparison's outcome. The owner's request made the run legitimate (see "The switch points are honoured"
below: an owner-directed phase is recorded as their call, with their words); the *clause* and the *silence*
were the defects. The first record of this event (`bbf1e3a`) got it wrong — it called the Opus run a
self-granted below-floor review and said no floor review existed — and was corrected in
`docs/sprints/SPRINT-143.md` the same day.

*What changed.* The guard now blocks **any spawn other than `reviewer`** (and the read-only built-ins and
forks, which pass before the check) whose prompt carries the reviewer-brief signature — the placeholder
instruction `reviewed-by-model: <…>`, or a self-granted "authorised (review) floor" / "do not refuse on model
grounds" clause. Review work spawns `reviewer`, which has no cheaper mode. This is **detection of a
signature, not a closed door**: a review brief that avoids both phrases still passes, so routing discipline
remains the real control; and a legitimate brief that must quote the placeholder *or one of the clauses*
(rare — hook maintenance, or a brief that cites this very paragraph) is a false positive that costs one
re-issue with the brief rephrased. The guard has no harness of its own; its seam cases (`general-purpose`, `trace`
and `backend-infrastructure` with the signature → BLOCK; a literal `reviewed-by-model: claude-fable-5-1`
fixture edit → ALLOW; bare `reviewer` → ALLOW; bare generic → BLOCK) were exercised by hand on 2026-09-25 — from the repo cwd, which was a mistake: the guard writes telemetry to `<cwd>/.claude/telemetry`, so those runs sit in the live log as fake BLOCKs (excluded by line range in the register's method note). Run seam cases from a scratch cwd.

*The sanctioned way to run a Fable-vs-Opus comparison, when the owner asks for one.* Spawn `reviewer` for
the floor review as usual. For the comparison arm spawn `general-purpose` with an explicit `model`, and give
it the review brief **without** the self-check block and **without** any "authorised floor" clause — ask it
for findings in the same BLOCKER/WARNING/NOTE format and to state its model in a line that is not
`reviewed-by-model:` (e.g. `comparison-arm-model: <id>`), so neither the detector nor the close gate mistakes
it for a floor review. `general-purpose` has editing tools and `reviewer`'s tool list does not (its `Bash` could still write, so this is an instruction, not a guarantee, for both), so tell the arm it is read-only and record a content baseline before it starts, stored OUTSIDE the workspace — `git diff --binary HEAD > "$TEMP/pre.patch"` (`--binary`, so a re-edited binary is caught) plus a checksum list of untracked files (`git ls-files --others --exclude-standard -z | xargs -0 sha256sum > "$TEMP/pre.untracked"`; `-z/-0` so filenames with spaces survive) — run under `set -o pipefail` so a failed `git ls-files` is not masked by the pipeline's last command, check both commands succeeded, and compare both after it returns. Identical `git status` output alone proves nothing: a file the sprint had already modified can be modified again without its status changing. Keep the comparison arm's output **out of the Step-7a reviewer artifact** under
`.claude/reviews/` — the close gate parses that file's `reviewed-by-model:` line, and a comparison arm's
output there would block the close rather than count as a floor review; put it in the sprint log instead.
Record there: the owner's words, both agent ids, both verdicts, and what the comparison showed. The register's signal 3 counts a guard BLOCK on the detector alongside blocks on
`reviewer` spawns.

**Version check — the newest model in each tier (owner ruling 2026-09-24).** Layers 3 and 4 pin the
*reviewer* to an exact Fable id, so the review tier IS version-checked — exactly as well as that pin is
maintained, and no better. Layers 1 and 2 check the *family* only, through an alias, for every other role;
the alias resolves outside the project. So for the implementation tiers no layer checks the version, and
this is a checklist with a record, like the Orchestrator seat:

- **Step zero — three actions before blaming an alias.** (1) Run `claude update`. (2) Verify the *running*
  session's client, which can be one behind the installed one: the transcript's `"version"` field
  (`grep -o '"version":"2\.[0-9.]*"' <session>.jsonl | sort -u`), not `claude --version`. (3) Confirm the
  model each spawned tier actually ran on, from its self-report or transcript. *Why:* on 2026-09-24 the older
  Claude Code could not use the requested model, and pinning did not fix it. *What was observed* (the
  2026-09-24 session transcript, re-read 2026-09-25 after both review lenses disagreed about it): the session
  ran on client **2.1.263**. The alias
  `opus` resolved to the newest Opus *that client knew*, which was Opus 5. A *pin* — the full model id
  written into a role's definition file in place of the alias — was tried twice in
  `backend-infrastructure.md`: at 13:38Z `model: claude-opus-5-5` was written and a spawn **seconds later**
  ran on `claude-opus-5` (self-report `claude-opus-5[1m]`); at 13:40Z the file was changed to
  `model: claude-sonnet-5` and a spawn seconds later returned `HTTP 400 … Claude Code 2.1.263 does not
  support this model; version 2.1.280 or newer is required … model sent to the API: claude-opus-5-5` — the
  **first** pin's value, not the file's current one. The next day, on client 2.1.281, the alias resolved to
  `claude-opus-5-5` with no pin at all. Two things follow directly: a pin **does** reach the API (the 400
  names it), and Opus 5.5 **does** need 2.1.280+ (the 400 says so). *Inferred at the time, and observed on client 2.1.322
  (2026-11-10, "Last verified" below):* a spawn made after editing a definition can still run on the
  previous definition, on 2.1.322 until the session restarts — the "silent" first spawn is most simply explained as its pin not yet being loaded,
  rather than as an unknown id falling through to the session model (the documentation's resolution order,
  per-spawn `model` → frontmatter → `CLAUDE_CODE_SUBAGENT_MODEL` → main conversation's model, does not say
  what an unknown id does). The `[1m]` suffix on that first spawn's self-report was read at the time as the session model's signature; it is not — a current client's alias-`opus` spawn self-reports `claude-opus-5-5[1m]` too, so the suffix cannot establish a session-model fallback; where it comes from is not established. Either way the lesson is the same: a pin is not known to be in effect until a
  spawn's self-report says so; on a stale client the pin that reached the API failed loudly (400), and the
  first spawn ran on a model other than the pinned one with no error at all — which is why the self-report
  comparison after any pin is mandatory. A stale client is a cause a pin does not fix.
- **Current newest per tier** (update this line when a release ships; it is the reference the checks below
  compare against): Fable **`claude-fable-5-2`** · Opus **`claude-opus-5-5`** · Sonnet **`claude-sonnet-5-5`** ·
  Haiku **`claude-haiku-5-5`** *(corrected at S148's C-5: the S148 `sweep` agents ran on it, read from the subagent transcripts)*. A self-report may carry a context-window suffix (`claude-opus-5-5[1m]`);
  the suffix is ignored when comparing. *(Sonnet corrected from `claude-sonnet-5` at the S144 close: from client
  2.1.284 on, all ten S144 Sonnet-tier spawns resolved to `claude-sonnet-5-5`, read from the subagent transcripts.)*
- **Last verified 2026-11-10 (client 2.1.322), with the floor bump to Fable 5.2:** after the client update
  (2.1.301 → 2.1.322, a restart), the alias `fable` resolved to `claude-fable-5-2` in three probes. Those three
  spawns ran 1–5 minutes after the five-place edit, in the same session, and all three still read the old
  self-check (`claude-fable-5-1`), although the file on disk was changed. After a second restart, a
  `reviewer` probe and an `adjudicator` probe self-reported `claude-fable-5-2` and read the new floor. So on this
  client **an agent-definition edit reaches spawns only in a session started after it**. A floor bump (or any pin)
  therefore ends with a restart and then the self-report comparison. It does not end with the edit.
- **Previously verified 2026-09-25 (client 2.1.281):** a `backend-infrastructure` spawn (alias `opus`) ran on
  `claude-opus-5-5`, confirmed both by self-report and by the subagent transcript's `"model"` field — the
  client had been updated 2.1.263 → 2.1.281 between the sessions, so no pin was needed. The same day a full id
  *temporarily* pinned in a definition file (`trace.md`, `model: claude-sonnet-5`, applied and reverted around
  the spawn, never committed) spawned and self-reported that id. That shows a full id is *accepted* by a
  current client; it does not show that a pin overrides an alias, because the alias resolved to the same
  model. On the stale client the day before, the same kind of pin produced a spawn on a model other than the pinned
  one, with no error reported (see step zero).
- **At the sprint's first spawn of each tier**, confirm the model the agent actually ran on. For the reviewer
  this is free: its first line is `reviewed-by-model: <id>`. For every other role, read the id from the
  subagent transcript (`"model":"claude-…"` in `<session-id>\subagents\agent-<id>.jsonl` under
  `%USERPROFILE%\.claude\projects\C--Users-b200895-source-repos-StatsTid\` — the command is in
  [the routing register](operations/model-routing-register.md)), or ask the agent to print its model id as
  its first output line.
- **If a tier resolved to an older version on a current client**, the documented remedy is to pin the full
  model id (e.g. `model: claude-opus-5-5`) in that role's `.claude/agents/<name>.md` frontmatter, re-dispatch
  by role name, and record it in the sprint log — **but do not trust the pin until a spawn proves it**: a pin
  reaches the API (the 2026-09-24 400 names the pinned id), yet a spawn made seconds after the edit ran on a
  model other than the pinned one (most likely the previous definition — inferred, see step zero), and no pin
  has yet been observed to change the model an alias would have given. So a
  pin is always followed by the self-report or transcript comparison above, against the id that was pinned;
  a mismatch means the pin was not in effect for that spawn — re-spawn once before concluding anything. (The Agent tool's per-spawn `model` field accepts only the four
  aliases — **tested 2026-09-25 on client 2.1.281**: `model: claude-sonnet-5` on a `trace` spawn was
  rejected at input validation with the allowed values `sonnet | opus | haiku | fable`; 2.1.281 is the session's *running* client per its transcript — `claude --version` printed 2.1.282, the *installed* one, because the session started before the update, the distinction step zero teaches. The documentation's
  "or full ID" applies to the definition frontmatter — so the definition file is the one place a full id can
  be set; and the spawn guard reads only that per-spawn field, never a definition's frontmatter, so a pinned
  definition is neither validated nor blocked by it.) Unpin back to the alias once the alias catches
  up. Treat the whole event as a routing deviation, not a cosmetic one — the owner's rule is "always the
  newest", not "the right family".
- **The close gate's reviewer pin** (`sprint-close-guard.ps1`, layer 4) enforces the *configured* Fable id
  (`$reviewFloor`), which is the newest only while someone maintains it. When a new Fable ships, bump **five**
  things in ONE commit: the reference list above, `$reviewFloor` in the close guard, the literal id in the
  reviewer's self-check (`.claude/agents/reviewer.md`), the literal id in the adjudicator's self-check
  (`.claude/agents/adjudicator.md`), and the fixtures in the guard's own test harness
  (`.claude/hooks/test-sprint-close-guard.ps1`, which hard-codes the id — the omission that cost five harness
  tests in S141). There is no other route to a new floor — the reviewer accepts no successor named only in a
  prompt, because the close gate would refuse that review at close. Then run the harness, **restart the
  session**, and confirm the floor with a `reviewer` probe and an `adjudicator` probe, each reporting both
  the model it runs on and the floor its definition names. Before a restart, a probe still reads the
  old definition ("Last verified" above).
- The register row for each sprint records the **resolved** id per tier, not the alias, and the client
  version the session ran on.

**The Orchestrator's own model cannot be hooked — so the seat never switches (owner ruling 2026-09-29).** The
session model is set by the owner at launch. Switching it mid-session was the switch-point rule below (2026-09-07,
made binding 2026-09-25); on 2026-09-29, at the first dispatch of S144, the owner said switching clears their
context and ruled, in their words: **"I want a setup so I dont have to switch models."** The setup:

| Concern | Who does it | Model | Why |
|---|---|---|---|
| The seat — decomposes, briefs, dispatches, merges, runs gates, regenerates contracts, watches CI, relays rulings and asks the owner's questions | the Orchestrator session, **started on Opus and never switched** | Opus (a session that happens to be on Fable finishes on Fable) | coordination is the tool-call-heavy stretch (S138: 704 calls, 100 direct edits); it needs continuity of context more than it needs the floor model |
| Drafting — refinements, sprint plans, the revisions that absorb findings | `planner` | Opus | synthesis against a brief (ruling of the same day, above) |
| Judgment — rulings on drafts, briefs, declared deviations and review findings; the proposals for the owner's questions | `adjudicator` (read-only; returns rulings and questions the seat executes and asks) | Fable, guard-enforced | prevention at the source is kept: the proposal is still drafted on the floor; only the seat that relays it is not |
| Review — Steps 4, 0b, 5a, 7a | `reviewer` | Fable, guard-enforced, close-gate-checked | unchanged |
| Implementation, tests, screens, sweeps | the domain roles | per definition | unchanged |

**Handoff by design.** Because a restart, a crash or a forced compaction can strike any long session, the seat
writes a short **handoff block** into the sprint log at every wave gate — dispatched tasks and their worktrees,
merged shas, pending gates, open rulings, the next action — and any session, new or resumed (`claude
--continue` reopens the last session with its context), starts by reading it. The plan (`.claude/plans/`, tracked)
and the sprint log are the state; the conversation is not.

**The former switch-point rule, kept as history.** From 2026-09-07 the seat was meant to run Fable for
refinement, plan approval, review absorption and rulings, and Opus for dispatch and close; S141–S143 ran every
phase on Opus and logged a "disclosed deviation" each time; on 2026-09-25 the owner chose to make the switch
points binding ("Follow the rule: Fable" — prevention at the source over catching the error in review, at the
Fable-token cost); on 2026-09-29 the same intent was re-housed in agents so that the seat need never switch.
The facts established that day: Fable 5.1, Opus 5.5 and Sonnet 5 all have 1M context windows, so a switch
cannot force compaction for lack of room; `/model`'s context behaviour is undocumented; the Orchestrator's own
context survived the owner's in-session switch on the 25th. The owner's experience is the ruling's basis.

The sprint log header keeps its `**Orchestrator model**` row — now one model per session, with the
`planner`/`adjudicator`/`reviewer` spawns listed — so the retrospective can see the routing held. Direct
Orchestrator edits under `src/**` or `tests/**` beyond the Small Tasks Exception are delegated (to
`backend-infrastructure`, `test-qa`, `sweep`…), not typed.

**Two rules that came out of the same S138 review.** Post-close commits that touch `src/**` get the external
lens before the next close (two remediation commits changed a production query unreviewed; the close guard
only gates the close commit). And CI is watched with ONE background command and its completion notification,
never polled.

**Monitoring the routing (owner ruling 2026-09-07, thin version).** Both guards write one telemetry line per
event to `.claude/telemetry/model-routing.log` (local, gitignored). At close, the retrospective adds the
sprint's row to [`docs/operations/model-routing-register.md`](operations/model-routing-register.md) — spawns by
model, guard blocks, review findings by lens, CI runs to green, post-close defects — from artifacts the close
guard already requires. Spawn counts come from the subagent transcripts, reconciled against the log's `ALLOW`
lines, because the log shows only what the guard saw (FAIL-009). Read for direction over three sprints; the register names the three signals that put
the routing back on the entropy-scan agenda. No per-task attribution, no score, no CI gate: at ten tasks a
sprint the numbers cannot carry more.
