# Whole-project review by Opus 5.6 and Mythos 5.2 — the shared brief (2026-12-22)

**Owner's request (2026-12-22):**
- A review of the project overall, "with the eyes of the new model", by both Claude Opus 5.6 and Claude Mythos 5.2.
- "I dont want a report. I want actionable improvement suggestions. If something is important, we add it to the
  backlog. And do all 10 slices now."

**Who runs it:** two read-only lenses, `review-opus-5-6` and `review-mythos-5-2` (`.claude/agents/`).
- **Changed 2026-12-22 (owner):** Mythos 5.2 is not available on this account (API 404), so the second lens is Fable, run
  through the `reviewer` agent. Read "Mythos 5.2" below and above as "Fable".
- Each lens reviews every slice independently, without seeing the other's output.
- The Orchestrator then cross-checks, dedupes and ranks the suggestions.
- Important ones go into `ROADMAP.md`'s backlog; a defect also gets its QUAL or SEC register row.
- Nothing else is written up.

**This is not a gate.** It does not replace the Fable reviewer or Codex at Step 4, 0b, 5a or 7a, and it changes no
code.

## What you, the lens, do

1. **Read first:**
   - `docs/CONVENTIONS.md` (the invariants and the audience);
   - `SYSTEM_TARGET.md` (what the product must do);
   - `docs/ARCHITECTURE.md` (the bounded contexts and dependency rules);
   - your slice's method skill: `.claude/skills/quality-audit/SKILL.md` (the 8-dimension taxonomy and the severity
     rubric) for every slice, and also `.claude/skills/threat-model-audit/SKILL.md` for the security slice.
2. **Read your slice's code** (the table below) as deeply as your context allows. Follow a call into another slice when
   correctness depends on it, but report only what lives in your slice or crosses its boundary. Read the tests of your
   slice when you judge whether behaviour is pinned.
3. **Check each suggestion against the registers** (`docs/operations/quality-finding-register.md`,
   `security-finding-register.md`, `performance-finding-register.md`) and `ROADMAP.md`'s backlog.
   - A KNOWN item is reported only if the row is wrong, out of date, or under-rated, and you must say which.
   - Do not re-report known items as new.
4. **Return at most 15 suggestions, best first.** Fewer is fine; never pad. A slice with nothing important says so.

## The suggestion format (your whole final message, after the first-line model self-report)

For each suggestion:

```
### <SLICE>-<n>: <a short title saying what to change>
- **Priority:** P1 (fix before more is built on it) / P2 (should do soon) / P3 (worth doing)
- **Kind:** defect · risk · test gap · design improvement · simplification · doc drift
- **Severity** (the quality-audit rubric; BLOCKER/HIGH/MEDIUM/LOW): …
- **Invariant or trade-off touched:** …
- **Why it matters, in plain words:** 2–4 sentences a product manager follows.
- **Concrete case:** the input or sequence that produces the wrong result or the cost (required for P1/P2 and for any
  defect; without one, mark the item `(unproven)` and say what evidence would prove it).
- **Where:** file:line (several if needed).
- **The change:** what to do, specific enough to brief an implementer.
- **Size:** S (under a day) / M (a task) / L (a sprint or a design round).
- **Register status:** NEW · KNOWN <row id> (and what is wrong with the row) · KNOWN-BUT-CHANGED <row id>.
```

End with one line: `slice-summary: <n> suggestions (P1 <a>, P2 <b>, P3 <c>); the one thing to do first: <title>`.

## The slices

| # | Slice | Code | Focus |
|---|---|---|---|
| 1 | **DOMAIN** | `src/RuleEngine/**`, `src/SharedKernel/**`; their tests under `tests/` | Domain correctness: determinism and purity; agreement rules (AC, HK, PROSA) against `docs/references/danish-agreements.md` and the S146–S148 research dossiers; OK-version transitions; the calendar-month norm and flex (ADR-043) |
| 2 | **PAYROLL** | `src/Integrations/**`, `src/Orchestrator/**`, the payroll and outbox parts of `src/Infrastructure/**` (payroll export, outbox, delivery) | The payroll boundary (every paid figure provable); exactly-once and per-stream ordering via the outbox; idempotency; retries and circuit breaking |
| 3 | **INFRA** | `src/Infrastructure/**` (except slice 2's parts) | Event sourcing and projections; the audit chain (ADR-026); transactions, isolation and locks; repository correctness; dated (temporal) reads and writes |
| 4 | **API-TIME** | `src/Backend/StatsTid.Backend.Api/Endpoints/{Skema,Time,Approval,Balance,Calendar,Compliance,Overtime,Project,VacationSettlement,SettlementReversal,TerminationPayoutRequest,HrFollowUpApproval,HrFollowUpSettlement,BackdateWorklist,FlexCapException}Endpoints.cs`, `Endpoints/Helpers/**`, `Services/**`, `ApprovalPeriodSaveLock.cs`, `ApprovalReadTier.cs`, `ApprovalVisibility.cs`, `AllocationBalance.cs` | The time, Skema, approval and settlement flows: validation, concurrency (two saves, two approvers), error contracts, versioned writes |
| 5 | **API-ADMIN** | The other `Endpoints/*.cs` (Admin, AgreementConfig, AgreementEntitlement, Audit, Auth, Config, CustomaryDay, EmployeeHrFacts, EmployeeProfile, EmploymentDate, EmploymentHistory, EntitlementConfig, EntitlementEligibility, PositionOverride, ReportingLine, Unit, WageTypeMapping), `Contracts/**`, `AuditMappers/**`, `Program.cs`, `OpenApiSpecGenerator.cs`, `ResponseStrictTypesFilter.cs`, `Http/**` | Org, people and config administration; dated config; the API contract (OpenAPI, strict types); startup wiring |
| 6 | **SECURITY** | Cross-cutting: `src/Auth/**`, every endpoint's authorisation and org-scope checks, middleware, JWT handling, `docker/docker-compose*.yml` and configs for secrets, `frontend/src/lib/api.ts` and `contexts/AuthContext.tsx` | Authentication, authorisation, org-scope validation, confidentiality (STRIDE, OWASP Top 10, the red-team personas), with `docs/SECURITY.md` as the stated model. A deferred-by-choice hardening item (CONVENTIONS "owed work") is noted, not re-litigated |
| 7 | **FE-PRODUCT** | `frontend/src/{pages (not admin/ or config/), components (not admin/ or config/), hooks, lib, contexts, api}` | Correct state and saves (no lost input), error handling, accessibility, Danish texts, the design system (`docs/FRONTEND.md`) |
| 8 | **FE-ADMIN** | `frontend/src/pages/{admin,config}/**`, `frontend/src/components/{admin,config}/**`, `frontend/src/testpanel/**`, `frontend/e2e/**`, `frontend/e2e-testpanel/**`, `frontend/vite.config.ts`, `frontend/scripts/**` | The admin and config screens; the test panel (test mode only, PAT-033); the browser tests' honesty |
| 9 | **PLATFORM** | `docker/**` (`postgres/init.sql`, the compose files, the demo seed), `.github/workflows/**`, `tools/**` (`check_docs.py`, `generate_db_schema.py`, `StatsTid.DemoSeed`), `.claude/hooks/**` | Schema integrity (constraints, indexes, the reseed-don't-migrate stance); CI's real coverage; the governance machinery's gaps; reproducibility |
| 10 | **TRUTH** | `tests/**` (sample across Unit, Regression, Smoke, DemoSeed: do tests assert what their names claim; vacuous or self-fulfilling tests; missing negative cases) and `docs/ARCHITECTURE.md`, `docs/SECURITY.md`, `docs/FRONTEND.md`, `SYSTEM_TARGET.md`, `docs/knowledge-base/decisions/ADR-*.md` against the code | Tests and documents that claim more than the code does |
