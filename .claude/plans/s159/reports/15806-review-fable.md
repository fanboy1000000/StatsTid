reviewed-by-model: claude-fable-5-2
verdict: APPROVED-WITH-WARNINGS

TASK-15806, `git diff 7ce39058 HEAD -- SYSTEM_TARGET.md`, checked against the code, the dossier and the owner's three decisions of 2026-12-25 (`docs/sprints/SPRINT-159.md:24-26`). Counts: 0 BLOCKER, 2 WARNING, 4 NOTE.

**True today.** Not checked: "Built in S148/S150" for the flex caps, the holiday calendar and the config resolution rests on the sprint records, as the draft itself says.
- **Monthly norm, built in S150:** `OvertimeRule.cs:5-14` says the month is judged and the weekly bands are retired.
- **+50 % not built:** the same comment says no leader decision is recorded until stage 2, so every hour above the norm is flex.
- **Month states:** `EMPLOYEE_APPROVED` is in the status check (`init.sql:1312`), `SUBMITTED` is kept for old rows, and reopen exists in `ApprovalEndpoints.cs`.
- **Voluntary-hours mark:** nothing sets it; `SkemaDayPanel.tsx:12` says "no VoluntaryUnsocialHours toggle".
- **Child's sick days:** 2 under OK24 and 3 under OK26 with AC provisional (`init.sql:2008-2013`); the call-home hours exist for OK26 (`init.sql:310-312`); the dossier's P-1 gives "3 plus the remaining hours of the call-home day".
- **Owner approval:** both lines that go beyond the draft are covered by the E8 decision ("both lines corrected … no change in how StatsTid works"). I found no requirement changed without a yes.

WARNING T1: The Local Leader's scope cell says less than the code allows
In plain words: The new cell says a leader's scope is "the employees they are the assigned approver for". That is true for approving, but a leader reads by Organisation.
Invariant / Trade-off: Security and access control; the spec must not understate who can read.
Location: `SYSTEM_TARGET.md`, role table, Local Leader row; `E/BalanceEndpoints.cs:102-109` ("self OR org-scope; deliberately NO designated-edge branch").
Concrete case: A leader assigned to Organisation X reads the sent month's balance of an employee in X whom they do not approve. The spec now says they cannot.
Fix: Replace the cell with: `Assigned Organisation(s) for what they may read; approval only for the employees they are the assigned approver for, by reporting line or as unit leader (ADR-027, ADR-035)`
If we skip it: A reader of the spec believes a leader sees only their own people; ruling 24 and SEC-086 say otherwise.

WARNING T2: Line 15 still gives the old hierarchy
In plain words: The first section still lists "Ministry → Styrelse → Afdeling → Team", which the new line 120 replaces.
Invariant / Trade-off: Architectural integrity (one model in the spec).
Location: `SYSTEM_TARGET.md:15` against `:120`.
Concrete case: Line 15 names "Afdeling" as a level; `init.sql:429` allows only direktion, omrade, kontor, team, enhed.
Fix: `Support multi-organization hierarchy (Ministry (MAO) → Organisation → units; ADR-038)`
If we skip it: The spec contradicts itself in its first twenty lines.

NOTES, each with its replacement text
- N1, line 121 sits oddly beside "it never resolves a subtree". Replacement: `Each organization has a parent reference and a materialized path for showing the tree; access never reads it (ADR-035)`. Unproven that nothing else reads the path; grep `materialized_path` in `src/` first.
- N2, line 439 still says "the line retires in S148 stage 1", the wording E1 to E5 removed elsewhere. Replacement for that clause: `Built in S150: the 100 % rate left the calculation; the wage types retire in stage 2`. Unproven for the wage types; check `wage_type_mappings` for `OVERTIME_100` first.
- N3, the "Not built" line stands only under the heading at 290, but items 2 and 3 of the feedback list above it still demand the toggle. Add after that list: `*Items 2 and 3 are not built: see the note under "Voluntary Unsocial Hours".*`
- N4, "Period types: monthly" is now ahead of the code: the database check (`init.sql:1066`) and the API contract (`Contracts/ApprovalResponses.cs:61`, `:83`) still allow `WEEKLY`. No spec text to change; register a clean-up row so the yes to E7w is carried out.

Model: claude-fable-5-2. Only lens; Codex has not reviewed.
