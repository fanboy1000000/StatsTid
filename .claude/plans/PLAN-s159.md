# PLAN: Sprint 159, law sources we can trust, and vacation earned when the month ends

*Draft 2, 2026-12-25, by the Orchestrator, after Fable's review (0/5/5).*

* It carries out `.claude/plans/s159/refinement/REFINEMENT-s159-r2.md` ("REF"); criterion numbers are REF's. Rulings win over REF.*

| | |
|---|---|
| **Base commit** | `d93f1101`, S158's close, is the Step 7a base; the research commit `59e5122b` is part of the range on purpose. Worktrees start from the tip of `s159-w0` |
| **Models** | Opus 5.6 seat, never switched. Review on Fable 5.2, the floor; Codex external. `backend-infrastructure` on Opus; `data-model`, `ux`, `constraint-validator` and research on Sonnet |
| **Size** | 6 tasks: 15903 is M (about 45 lines in a dozen files), the others S. One response gets two fields. No table, route or event changes |
| **CI** | One run on K, and the close push. No trial run: the new check runs locally with the same command |

## Plain-language summary

After S159 one list says which law texts StatsTid rests on, and a script says whether they are still in force. A legal question is researched by a fixed method before the owner gets a recommendation. The vacation number on the year overview counts only months that have ended, and says to which date.

## Tasks

| Task, owner | Files | What | Criteria | Waits for |
|---|---|---|---|---|
| **15901** Orchestrator | `docs/references/legal-sources.md`, `CLAUDE.md`, `docs/CONVENTIONS.md`, `docs/WORKFLOW.md`, `.claude/skills/law-research/SKILL.md` | Parts A and C | 3 | – |
| **15902** `data-model` (extended into `tools/`, cross-domain authorized) | `tools/check_law_sources.py`; the call from `tools/check_docs.py`. The Orchestrator adds `--selftest` to `ci.yml` | Part B | 1, 2 | The table's form, given in the brief |
| **15903** Orchestrator | The citations in Part D: documents, comments only in `EntitlementConfigEndpoints.cs`, `RestPeriodRule.cs` and `init.sql` (six lines), and the bracket in `SYSTEM_TARGET.md:276`. Then Part E's records: ADR-030:68, `danish-agreements.md:204`, `ROADMAP.md:168` | Part D | 4 | 15901; the records wait for 15610 |
| **15610** `backend-infrastructure` (extended into `AccrualMath.cs`, its tests and the generated `api-types.ts`, cross-domain authorized; one agent, because the rule and the date must be one thing; the endpoint never works the date out itself) | `AccrualMath.cs`, `BalanceEndpoints.cs`, its response contract, `docs/api/openapi.json`, `frontend/src/lib/api-types.ts` (generated), `AccrualMathTests.cs`, `LeaverDebtBalanceTests.cs`, year-overview tests | Part E, server | 5, 6, 7 | – |
| **15904** `ux` | `ArsoversigtPage.tsx`, its tests, the typed-wire test and fixtures | Part E, the text | 7 | 15610's contract |
| **15905** research (Sonnet), then a check of quotes by another | A dossier | Part F | 8 | 15901's skill |
| **15906** research (Sonnet), check of quotes by the Orchestrator | `docs/references/` only | The claims that cite the AC agreement of 2019, checked against the one that replaced it (ruling 16) | 4 | – |
| **15907 to 15909** | Reserved for what the reviews find | | | |

## Waves

- **W1, side by side:** 15901, 15902, 15610.
- **W2, side by side:** 15903, 15904, 15905.
- **W3:** K, the full CI run and Step 7a at the same time. Then the close.

Each building agent has its own worktree from a named sha and checks it first. Heavy builds share the build lock. Database tests run in CI and on the private local cluster, never on port 5432.

## Red first
- 15610: eight of criterion 5's rows fail on today's code before the rule changes. Four already pass (30 September, 31 October, the leaver on the 20th, the hire read on the 31st): they are guards for "the month counts on its last day". The grid of criterion 6 is made with the old function first and compared after.
- 15902: each self-test case fails with its handling removed.
- Deliberate errors for 15610, each caught by its own test: "over" as the calendar month (a leaver loses the last month); today's rule put back; a month that counts only from the day after its last day (the four guards go red); `EARNED` returned for a whole-year configuration; the text's date taken from the calendar and not the person; `EARNED` returned for a settled year.

## Reviews
Step 5a: 15610 with 15904 by both lenses, since it is a number a person acts on. 15902 by both. 15901 with 15903 by Fable, who checks claims against sections. 15905 by the check of quotes, then Fable. Step 7a by both.

## Risks
- **15901 and 15902 meet at the table's form.** It is fixed in 15902's brief before either starts.
- **`check_docs.py` is red between 15902 and 15903.** 15902 is merged after 15903.
- **The generated client** must come from the server's own description, never by hand.
