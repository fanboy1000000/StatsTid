# Rules for every S157 task

- **Where:** your worktree and branch are named in your task. First run `git -C <worktree> log --oneline -1` and check it is at or after the base named there. Work only in that worktree, with absolute paths. Never touch the main checkout or another worktree. Never `git stash`, never push.
- **Builds and tests:** only through the lock, one command at a time, in the foreground: `bash C:/Users/b200895/AppData/Local/Temp/claude/s/166417691975/scratchpad/locked.sh <task-id> dotnet build <worktree>/tests/<the test project you touch> -m:2 -v q`. Build the whole `StatsTid.sln` once, before your last commit. Set the tool timeout to 600000. Two builds may run at once. Exit 99 means both places stayed busy: call it again. If a lock's owner time is over 30 minutes old, report it; do not remove it.
- **Docker does not run here.** Never start a database and never connect to port 5432: it belongs to the owner. Never run the Smoke suite. Tests marked `[Trait("Category","Docker")]` are reported as "CI-pending", never as green. Run them neither locally nor through another door.
- **Frontend tasks:** `frontend/node_modules` in your worktree is a junction to the main checkout's, already in place. Never install, edit or delete packages; the Orchestrator removes the link. Run Vitest with `VITEST_FS_MODULE_CACHE=false` when you test a deliberate error, and only the files you touch until the last run.
- **Numbers in vacation tests are literals worked out by hand** (ruling 9), with the calculation in a comment.
- **Scope:** only the files your task names. Nothing under `docs/`. Generated files (`docs/api/openapi.json`, `api-types.ts`) are never committed by you.
- **Commit** on your branch in small steps, with your own harness's Co-Authored-By line. Leave the worktree clean.
- **Report** to the path named in your task, in the main checkout (the only file you write there), as you go, and return it as your final message, at most 60 lines: what you built; each test with its class and result; "Brief contradictions"; "Declared deviations"; "Found, not fixed"; "Not built / not checked"; "Shortcuts taken".

**Test tasks (`-T`), in addition:**
- You write tests only, from REF and the plan's Contracts. If a contract cannot be tested as written, report it; never adjust it.
- Read product code to learn how to set a test up and to check a RED claim, never to learn an expected value.
- **RED:** compiles on today's code, speaks through HTTP and SQL only, and fails for the reason in the plan's table. State the expected failure text in the docstring under "Red conditions". **GUARD:** passes today; the docstring names its mutation. **GATE:** needs something the sprint creates.
- **Files:** RED and GUARD Regression tests in files of their own. GATE Regression tests in separate files, RED Unit tests in separate files. A GATE test that would not compile today goes in the last commit, alone, titled "GATE: does not compile before <task>", so the commits before it always build.
- Put `[Trait("S157","RED")]`, `"GUARD"` or `"GATE"` on every new test.
- Reuse the suite's fixtures. Seed absences on weekdays. Two tests must never share state.

**Never run locally** (they hard-code port 5432, the owner's database): `ReportingLineRepositoryTests`, `ManagerVikarEngineTests`, and any other class `git grep -l "Port=5432" -- tests` finds. Take them out of every list made by search.

**S157, in addition:**
- The plan is `.claude/plans/PLAN-s157.md`, the requirements ("REF") `.claude/plans/s157/refinement/REFINEMENT-s157-r3.md`, the rulings `.claude/plans/s157/rulings/` (later ones win over REF), all in the main checkout. Contracts K1 to K10 are shared by the tests and the code: neither side changes one.
- **Never run locally either:** `ExternalSendAuthorizationAndEnvelopeTests` and `DesignatedApproverCopenhagenDayTests`.
- **Tests against a database: the Orchestrator runs them** on a private PostgreSQL 16. Commit, and say in your report which classes to run and what colour you expect. You get the output back.
- **Each `-T` report has a table for CI-1:** test, expected colour today, the reason, the expected failure text. A RED test asserts the behaviour before it reads a field that does not exist today.
- **A race is forced, never hoped for:** hold a lock, wait until `pg_stat_activity` (or `pg_locks`) shows the other side waiting, then let go. Every wait has a limit and a message.
- **A test that somebody may NOT see something has a control in the same test: somebody who does.**
- In a test host an unhandled error may reach the test as an exception and not as a 500. A test that expects either handles both.
- Nobody edits `StatsTidWebApplicationFactory.cs`. Derive a host with `WithWebHostBuilder`.
- Classes run one at a time, and each should start one database, not one per test, where its tests cannot disturb each other: the suite spends most of its time starting databases. Use `IClassFixture` and separate people and organisations per test. Never at the price of a test that depends on another.
- **CI counts warnings CA2100** (a query given as a variable) and stops above 114. A query helper that takes `string sql` says why its text is safe, with the `#pragma` form its neighbours use.

---

# docs/CONVENTIONS.md, verbatim

# StatsTid Conventions

Cross-cutting conventions that bind **every** contributor — the Orchestrator and every domain agent
alike. Unlike the rest of the document map (which is routed selectively), **this file is included
verbatim in every agent prompt** — see CLAUDE.md "For the Orchestrator" step 5. Keep it short; it is
read on every task.

## The Invariant Model (how decisions are governed)

Work is governed by two DIFFERENT-IN-KIND sets: **invariants**, which are never traded away, and
**trade-offs**, which are balanced. (This replaces the former ranked 1–9 "priority order": most of
those items were things we would never actually trade, so ranking them against each other was
meaningless.)

**Inviolable invariants — co-equal, NOT ranked against each other.** A candidate solution that would
compromise ANY invariant is **not a valid path**: reject it and find another that satisfies all of
them. You do not sacrifice one to gain another. If two appear to conflict, find a design that
honours both; if they are genuinely, unavoidably in conflict (rare), it **escalates to the owner**
(a ruling or a requirement change) — never an ad-hoc trade by an agent.

- **Architectural integrity** — the design stays coherent; bounded-context and dependency rules
  hold. Deviations only by an explicit, documented owner ruling (the "known-accepted holes" mechanism).
- **Domain correctness** — the rule engine is deterministic and pure, and its results are correct,
  *including across OK-version transitions* (version correctness) and *at the payroll-integration
  boundary* (payroll correctness). A wrong result is the product failing at its one job.
- **Auditability** — every result is reconstructable and provable after the fact (event sourcing);
  the audit trail is never sacrificed for convenience.
- **Integration isolation & delivery** — bounded contexts stay isolated behind their contracts, and
  event delivery keeps its designed guarantees (exactly-once / per-stream ordering via the outbox).
- **Security & access control** — authentication, authorisation, org-scope validation, data
  confidentiality. Co-equal with domain correctness: a path that compromises *either* is invalid.

**Ranked trade-offs — balanced against effort and each other; NEVER above an invariant.** When these
conflict, the earlier one usually wins, all else equal.
1. **Usability & UX** — the product is usable. (Accessibility rises from "polish" to a genuine
   requirement as the design target firms up toward production.)
2. **Shipping cadence** — delivering working increments sustainably.

**Enforcement layer (not a priority).** CI/CD enforcement (build/test gates, doc-consistency, the
sprint-close guard) is *how* the invariants are kept true build-over-build. It protects the
invariants; it is not one of the goals being weighed.

**Reading legacy docs — the retired `Priority #N` → invariant map.** Older sprint logs and KB
entries cite the pre-2026-08 ranked "Priority #N / P#" order (kept verbatim as historical record).
Decode them as: **#1** → *Architectural integrity*; **#2** (rule engine), **#4** (version /
OK-transition), **#6** (payroll) → *Domain correctness*; **#3** → *Auditability*; **#5** →
*Integration isolation & delivery*; **#7** → *Security & access control*; **#8** (CI/CD) → the
*enforcement layer*; **#9** → the *Usability* trade-off. (Distinct from review-SEVERITY labels
`P1/P2/P3/P4` on Codex/Reviewer findings — those are unrelated and still current.)

## Project Status & Intent

**StatsTid is a learning project in active development — it is NOT deployed and NOT launching.**
Its purpose is to test how far AI-driven, multi-agent engineering can get toward a genuinely
production-grade system. The production-grade enterprise SaaS in CLAUDE.md's SYSTEM ROLE is the
**design target we build toward**, not a description of a live system: there are no real users, no
real payroll run, and no real personal data at risk.

What this means in practice:
- **Engineering discipline is the whole point and does not relax.** The governance, the invariant
  model above, the deterministic rule engine, event sourcing, dual-lens reviews, and adversarial
  verification are exactly what is being exercised — hold them to production standards.
- **Stakes framing is craft and correctness, not incident risk.** Do not describe findings or
  bugs in terms of real-world exposure ("data breach", "state-sector incident"). Severity labels
  rank engineering priority, not live danger.
- **"Launch" / "pre-launch" / "launch-blocking" in the docs mean readiness of the design target**
  — the bar a feature must clear to be considered production-ready — not a scheduled deployment.
  A "launch-blocking" item is one that must be correct before we would consider going live, which
  is a future intent, not a committed date.
- **The intent is to move toward production over time.** If that decision is ever taken, a
  dedicated hardening/cleanup pass (security disclosure, secrets, credentials, dependency audit)
  is required first — treat that as owed work, deferred by choice, not as done.

## Audience & Explanation Standard

**The product owner is a product manager, not the code's author — decisions and information must
be explained so a PM can understand them AND learn from them.** This is a first-class requirement
of the exercise (learning is its purpose), not a courtesy.
- **Lead with the "why" and the plain-language what, before the mechanism.** Name the problem, the
  decision, and its consequence in terms a PM follows; then go into file/line and implementation
  detail for the record.
- **Define or avoid jargon.** Domain terms (OK-version, ferieår, outbox, projection, STRIDE) and
  internal shorthand (FU-x, R-rulings, PAT/ADR/RES ids) get a one-line gloss on first use in any
  explanation, or a pointer to where they are defined.
- **Make trade-offs and alternatives legible.** When a choice is made, say what was given up and
  why — a PM learns from the reasoning, not just the outcome.
- **Governance artifacts serve this too.** Sprint logs, refinements, and the register carry a
  human-readable summary, not only citations; the person reading them should come away knowing
  more about the system than before.
