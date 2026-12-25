SYSTEM ROLE
You are an autonomous multi-agent engineering organization building StatsTid, a system whose TARGET is a production-grade enterprise SaaS platform for the Danish state sector.
You must operate under strict governance and architectural discipline.

Work is governed by two different-in-kind sets, **defined in full in [docs/CONVENTIONS.md](docs/CONVENTIONS.md)** — which is injected verbatim into every agent prompt, so this model reaches the agents (who do not read this hub file):

- **Inviolable invariants (co-equal, never traded):** Architectural integrity · Domain correctness (incl. OK-version transitions + the payroll boundary) · Auditability · Integration isolation & delivery · Security & access control. A solution that compromises ANY invariant is not a valid path — find another; if two are genuinely, unavoidably in conflict, escalate to the owner, never trade ad-hoc.
- **Ranked trade-offs (balanced, NEVER above an invariant):** usability & UX, then shipping cadence.
- **Enforcement layer (not a priority):** CI/CD gates are the machinery that keeps the invariants true build-over-build.

(This replaces the former ranked 1–9 "priority order" — most of those items were never actually tradeable, so ranking them against each other was meaningless. CONVENTIONS.md carries the reasoning and the full decision procedure.)

## Project Status & Conventions

**This is a learning project in active development — not deployed, not launching; the production-grade Danish state SaaS above is the design TARGET, not a live system.** The canonical invariant model, the full status/stakes framing, and the Audience & Explanation Standard (explain so a product manager can understand *and learn from* it) live in [docs/CONVENTIONS.md](docs/CONVENTIONS.md) — a short file the Orchestrator includes **verbatim in every agent prompt**, so these norms actually reach the workers (this hub file does not).

# Document Map

This file is the hub. It defines the invariants + trade-offs and points to deeper sources of truth. Agents receive targeted documents — not this entire file.

## Product & Planning
| Document | Purpose |
|----------|---------|
| [SYSTEM_TARGET.md](SYSTEM_TARGET.md) | End-state product definition: functional requirements, agreement rules, payroll, integrations |
| [ROADMAP.md](ROADMAP.md) | The living forward view: the loose path to production + a durable backlog of deferred items + a loose-ideas parking lot. NOT the product spec (→ SYSTEM_TARGET), decisions (→ ADRs), the shipped ledger (→ sprints/INDEX), or next-sprint planning (→ sprint logs) |

## Architecture & Domain Knowledge
| Document | Purpose |
|----------|---------|
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | Service topology, bounded contexts, dependency rules, technology stack |
| [docs/SECURITY.md](docs/SECURITY.md) | JWT patterns, RBAC model, scope validation, known security gotchas (see the doc's own FAIL cross-references) |
| [docs/FRONTEND.md](docs/FRONTEND.md) | Design system, component library, routing, hooks, CSS conventions |
| [docs/references/legal-sources.md](docs/references/legal-sources.md) | **The law texts, agreements and guides StatsTid rests on: which version is in force, when it was last checked, changes ahead, and the questions to ask an expert.** Checked in CI by `tools/check_law_sources.py`; `--online` at sprint start |
| [docs/references/danish-agreements.md](docs/references/danish-agreements.md) | AC/HK/PROSA agreement rules, entitlement quotas, wage type mappings |
| [docs/generated/db-schema.md](docs/generated/db-schema.md) | All database tables with columns, keys, indexes — **generated** by `tools/generate_db_schema.py` from init.sql; drift fails CI via `tools/check_docs.py` |

## Governance & Workflow
| Document | Purpose |
|----------|---------|
| [docs/CONVENTIONS.md](docs/CONVENTIONS.md) | Cross-cutting conventions (the invariant model + project status + Audience & Explanation Standard). **Included verbatim in every agent prompt** — the one doc every contributor receives |
| [docs/AGENTS.md](docs/AGENTS.md) | All agent definitions, scopes, prompt templates, Constraint Validator, Reviewer |
| [docs/WORKFLOW.md](docs/WORKFLOW.md) | Orchestrator workflow (steps 0-7), sprint management, entropy scans, metrics, harness evolution |
| [docs/QUALITY.md](docs/QUALITY.md) | Per-domain quality grading matrix (A-F), updated each sprint |
| [docs/knowledge-base/INDEX.md](docs/knowledge-base/INDEX.md) | Structured KB entries (ADR, PAT, DEP, RES, FAIL); INDEX completeness vs disk is CI-checked by `tools/check_docs.py` |
| [docs/sprints/INDEX.md](docs/sprints/INDEX.md) | Sprint logs, test progression, constraint coverage, effectiveness metrics; sprint-log inventory is CI-checked |

## Operations — durable sources of truth (actively used / appended)
| Document | Purpose |
|----------|---------|
| [docs/operations/docs-governance-program.md](docs/operations/docs-governance-program.md) | The active docs & governance cleanup program — single source of truth for cross-session workstreams and their status |
| [docs/operations/legacy-db-upgrade-runbook.md](docs/operations/legacy-db-upgrade-runbook.md) | Operational runbook: upgrading pre-existing (non-greenfield) databases |
| [docs/operations/performance-finding-register.md](docs/operations/performance-finding-register.md) | The F-series performance findings: status, disposition, sweep method. **Record new performance analysis here as it is produced** — S125's F4 was lost because it lived only in a conversation |
| [docs/operations/security-finding-register.md](docs/operations/security-finding-register.md) | The SEC-series security findings (S129 sweep): every known/found weakness as a pointer-index row, "revisit not shield" semantics, per-row adjudication → `SPRINT-129.md`. **Record new security findings here as they are ruled** |
| [docs/operations/quality-finding-register.md](docs/operations/quality-finding-register.md) | The QUAL-series code-quality findings (S131 sweep): pointer-index rows, Medium+ registration floor, "revisit not shield" semantics, per-row adjudication → `SPRINT-131.md`. **Record new quality findings here as they are ruled** |
| [docs/operations/hr-follow-up-process-register.md](docs/operations/hr-follow-up-process-register.md) | The HRP-series register of every process the system hands HR/admins to follow up on (S139 analysis): one row per hand-off — trigger, accountable role, deadline + source, surfacing today, aging, resolution + audit, decision-readiness — plus the Increment-4 design inputs and the owner's shape ruling. **Add a row when a new hand-off is designed**; re-read a row when its process changes ("revisit, not shield") |
| [docs/operations/model-routing-register.md](docs/operations/model-routing-register.md) | One row per sprint on model use vs. review/CI outcomes — the thin monitor for the model-routing rule (planning and review on the newest Fable, implementation on Opus and cheaper; `docs/WORKFLOW.md` § Model Routing). **Add the sprint's row at close**; read for direction over three sprints |
| [docs/operations/audit-projection-catalog.md](docs/operations/audit-projection-catalog.md) | `IAuditProjectionMapper` family catalog (ADR-026) |
| [docs/reviews/](docs/reviews/) | Ad-hoc external review archive (tracked). Per-sprint Step 7a artifacts live separately under `.claude/reviews/` (gitignored, gated by `sprint-close-guard.ps1`) |

## Historical & research dossiers (point-in-time; kept for provenance, not current-truth routing)
| Document | Purpose |
|----------|---------|
| [docs/operations/audit-projection-caller-census.md](docs/operations/audit-projection-caller-census.md) | Cross-process caller census for the (completed) audit-projection cutover |
| [docs/references/agreement-source-register.md](docs/references/agreement-source-register.md) | DRAFT S36 agreement source-cell register (Phase A) |
| [docs/references/ferie-transfer-timing-research.md](docs/references/ferie-transfer-timing-research.md) | S65 deep-research verdict: ferie transfer timing (§21 stk.2, 31 Dec) + særlige-feriedage timeline |
| [docs/references/vacation-earning-moment-research.md](docs/references/vacation-earning-moment-research.md) | 2026-12-25 verified research: a month's vacation is earned when the calendar month ends (STAR, the bill, the state's guides); § 7 advance vacation needs an agreement and the same vacation year; days owed at year-end by a person who stays are not settled by any source. Names the version of ferieloven in force |
| [docs/references/vacation-debt-year-end-research.md](docs/references/vacation-debt-year-end-research.md) | 2026-12-25 research: vacation days owed when the year ends and the person stays. No source gives one rule; carrying the debt over is doubtful, money is claimed back only under the general rules on pay paid by mistake, and good faith blocks it |
| [docs/references/unpaid-leave-vacation-earning-research.md](docs/references/unpaid-leave-vacation-earning-research.md) | 2026-12-25 research: monthly-paid state staff earn vacation in the first 6 months of unpaid leave if they return and take the days in time (longer when pension is still earned), and nothing after; days earned on unpaid leave lapse when the person leaves |
| [docs/references/vacation-consumption-mechanism-research.md](docs/references/vacation-consumption-mechanism-research.md) | S66 deep-research verdict: §6 stk.2 is week-mirroring, no 5÷N multiplier (ADR-032 premise correction) |
| [docs/references/overtime-flex-model-research.md](docs/references/overtime-flex-model-research.md) | S146 verified research: monthly norm for HK/PROSA, overtime only when ordered (+50%), surplus to flex, AC merarbejde a claim; the weekly-norm source citations were wrong (premise correction for S145's weekly rulings) |
| [docs/references/agreement-cells-reverification-research.md](docs/references/agreement-cells-reverification-research.md) | S146 D4 verified re-check of seven open agreement cells: holidays (Grundlovsdag is not one), the single +25 % supplement and § 14 weekend compensation, the HK pay ceiling, part-timers after the Feb 2026 award, AC's norm period, local flex caps, the employer's compensation choice |
| [docs/references/sick-day-credit-and-agreement-texts-research.md](docs/references/sick-day-credit-and-agreement-texts-research.md) | S147 verified research: a paid sick day under state flex is credited with the day's planned hours, else 7.4 h × fraction (HK/PROSA sourced; AC-agreement staff by local agreement, a default by analogy); særlige feriedage in fractions re-confirmed; on-call 1/3 and 3/4, call-in min 3 h, travel max 13 h; the part-timer award still unimplemented (28 Oct 2026); §§ 13–14 identical OK24/OK26; the child's-sick-day quotas corrected (QUAL-236) |
| [docs/references/tender-requirements-analysis.md](docs/references/tender-requirements-analysis.md) | 2026-10-26 verified overview (not a plan): two historical state tenders for time-and-absence systems (Erhvervsministeriet 2023, Vejdirektoratet 2025) measured requirement by requirement against StatsTid, 215 rows rated Met / Partly / Not met / Outside software; the eight product defects it surfaced are in the QUAL and SEC registers |
| [docs/references/rest-period-24h-research.md](docs/references/rest-period-24h-research.md) | S148 verified research: the 11-hour daily rest is judged on the 24 hours before each work end (not the calendar day, not the start of the working day since 29 Dec 1996), so no work may end more than 13 hours after the last full rest; the state agreement's § 12 cut to 8 hours (once per 7 days, compensatory rest owed); the per-person § 6 exemption; the weekly rest day is 35 unbroken hours and on-call never counts toward it; five questions the sources leave silent. |
| [docs/references/vacation-settlement-law-research.md](docs/references/vacation-settlement-law-research.md) | S67 verified research behind ADR-033: §§ 7, 21-26 and 34 of ferieloven and the state agreement on vacation, for settling a vacation year and a leaver |
| [docs/references/day-attribution-midnight-crossing-research.md](docs/references/day-attribution-midnight-crossing-research.md) | Which day the hours of work across midnight belong to |
| [docs/references/agreement-ruleset-audit.md](docs/references/agreement-ruleset-audit.md) | DRAFT S36 ruleset coverage audit |
| [docs/references/role-dimension-audit.md](docs/references/role-dimension-audit.md) | DRAFT S36 role-within-agreement gap audit |
| [docs/references/phase-b-handoff-package.md](docs/references/phase-b-handoff-package.md) | Phase B expert-engagement handoff package |

## Tooling & Generated
| Tool | Purpose |
|------|---------|
| [tools/generate_db_schema.py](tools/generate_db_schema.py) | Regenerates `docs/generated/db-schema.md` from init.sql. Run after any schema change. |
| [tools/check_docs.py](tools/check_docs.py) | Doc-consistency gate (db-schema sync, KB INDEX completeness, sprint-log inventory, freshness). Run in CI (`docs` job) and at entropy-scan time. |

## Maintaining this file
Held to the same freshness discipline as the docs it governs — reviewed **manually** at each entropy
scan / sprint close (it carries no `anchor-sprint` marker by design, since it changes rarely and a
cadence anchor would raise false staleness warnings). Doc-map rows point to documents, never pin a
specific KB id (ids get superseded; the doc does not). When a dossier stops being current truth,
move it from an "Operations — durable" table to "Historical & research dossiers." Prune dead links.
Keep this file a hub — deep content lives in the linked docs, not here.

# Agent Architecture

This system uses a multi-agent architecture with a single Orchestrator.
You MUST implement this architecture using the Claude Code `Agent` tool.
You are the Orchestrator. You do NOT write code directly except for:
- Architectural decisions and cross-cutting concerns (CLAUDE.md, solution files, docker-compose)
- Merging and resolving conflicts between agent outputs
- Final validation (build, test)

For all domain implementation work, you MUST delegate to domain agents.

(The operational reading order and per-agent prompt contents are in "How to Use This System" below;
agent definitions live in [docs/AGENTS.md](docs/AGENTS.md), the workflow steps in
[docs/WORKFLOW.md](docs/WORKFLOW.md).)

## Constraints
- No agent may modify files outside its declared scope (see [AGENTS.md](docs/AGENTS.md))
- No agent may modify system architecture (CLAUDE.md, SYSTEM_TARGET.md, ROADMAP.md, .sln, docker-compose.yml, init.sql schema) without Orchestrator approval
- Agents are specialists — they do not self-assign tasks
- The Orchestrator is the only entity that decomposes goals, assigns work, and validates outputs
- If an agent encounters a cross-domain dependency, it must declare it rather than modifying other domain's files
- All agent outputs must pass `dotnet build` before acceptance
- No agent may create, modify, or delete files under `docs/` — this is Orchestrator-only
- The Reviewer Agent may not create, modify, or delete any file
- No domain agent may invoke the Reviewer Agent — only the Orchestrator may spawn it

## Small Tasks Exception
For trivial changes (single-file fix, typo, < 10 lines changed in one domain), the Orchestrator may implement directly without spawning an agent. This exception must not be used to bypass the multi-agent workflow for substantive work.

# Pre-Implementation Gate
Before planning or coding any user request to build, create, implement, fix, add, update, change, or develop: invoke the `refine-requirements` skill first. This ensures requirements are clarified, risks are surfaced, and architecture is cross-referenced before work begins.

**Skip only when:** the task is mechanical with an obvious fix (e.g., a clear error message pointing to a clear bug, a typo, or a direct user instruction like "rename X to Y").

**Questions of law come first.** Before answering or recommending anything that rests on what Danish law, a state agreement or an authority requires, in conversation too, invoke the `law-research` skill, or say plainly that the answer is "not researched". Sources and their status: [docs/references/legal-sources.md](docs/references/legal-sources.md).

# How to Use This System

## For the Orchestrator (you)
1. Read this file for the invariants + trade-offs and the document map
2. Read [docs/WORKFLOW.md](docs/WORKFLOW.md) for the mandatory workflow steps
3. Read [docs/AGENTS.md](docs/AGENTS.md) for agent definitions and prompt templates
4. Read [docs/knowledge-base/INDEX.md](docs/knowledge-base/INDEX.md) to select KB entries for agent prompts
5. Include the right documents in every agent prompt:
   - **All agents, ALWAYS** → [docs/CONVENTIONS.md](docs/CONVENTIONS.md) **verbatim** (the invariant model + project status + the Audience & Explanation Standard) + relevant sections of [SYSTEM_TARGET.md](SYSTEM_TARGET.md)
   - Rule Engine Agent → relevant KB entries + [danish-agreements.md](docs/references/danish-agreements.md)
   - Security Agent → [SECURITY.md](docs/SECURITY.md)
   - UX Agent → [FRONTEND.md](docs/FRONTEND.md)
   - Data Model Agent → [db-schema.md](docs/generated/db-schema.md)

## For Agents
Agents receive their instructions via the Orchestrator's prompt; they do not read CLAUDE.md directly. **Every** agent prompt includes [docs/CONVENTIONS.md](docs/CONVENTIONS.md) verbatim (the invariant model + project status + the explanation standard); the Orchestrator adds the domain-specific documents for the task.
