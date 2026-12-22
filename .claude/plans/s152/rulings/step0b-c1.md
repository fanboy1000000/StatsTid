# S152: Step 4 cycle 3 and Step 0b cycle 1, rulings by the Orchestrator (2026-12-22)

Refinement r4: Codex APPROVED; Fable APPROVED-WITH-WARNINGS (A1). Fable withdrew its cycle-2 view on the read order.
Plan draft 1: Codex BLOCKED (1 / 4 / 1); Fable APPROVED-WITH-WARNINGS (0 / 3 / 5).
Files: `.claude/reviews/S152-c3-codex-inlined.md` (inlined source), `.claude/reviews/S152-c3-reviewer.md`.

## Refinement (text edits; verified in the next plan review, no cycle of its own)
1. **A1, accepted.** The second status read is the last database read about the employee in the request, wherever the
   re-read rule applies. AC-28 gains a balance-summary case that pauses after the hours and before the entitlement read.

## Plan
2. **Codex BLOCKER with Fable N3 and B3, accepted: approval is one unit.** 15212, 15213, 15214 and 15243 live on their own
   integration branch, cut from the sprint branch. It merges to the sprint branch only as a whole, after S151 closes and
   its own CI run is green. The plan separates "can be built now" from "can be merged now" for every task.
3. **Fable B3: one CI run is added** on that branch after 15214 and before W3, with the browser tests expected red until
   15243 named beforehand. The budget becomes 6 plus 1 in reserve.
4. **Codex WARNING on 15201, accepted.** 15201 is built and reviewed now and merges together with 15241. Fable's reading
   (a marked cell beats a cut-off one) is true, but a finished task must not leave the wrong stored value in place.
5. **Codex on CI-2, Fable B1 and N2, accepted.** CI-1 runs on a throwaway branch (today's code plus all test branches, never
   merged). Unfinished test pairs stay off the sprint branch. The plan lists every new test as RED with its reason or
   GUARD, expected green; each guard, and each test that cannot be red for the right reason today, names the mutation
   and the assertion it must trip at the task's gate. AC-9's unit test moves to its task's gate.
6. **Codex and Fable B2: contracts first.** The plan fixes, before any test is written: the version's JSON field on each read
   and both send answers, and the header form (ADR-019's quoted number); the stored codes' member name and entry
   shape; the fill's route, body and refusals; the "ugyldig" mark in the Skema month read (Fable N5). The planner
   proposes them from the code's conventions. 15222-T then moves to W0.
7. **Codex on quotas, accepted.** `AgreementConfigEndpoints.cs` (the read flag) joins 15230's scope, tested through publish
   and archive.
8. **Codex NOTE on races, accepted.** One pause schedule per case, neighbouring months and three collisions included. Where
   a pause cannot be made from a test's own transaction, say so and choose another proof.
9. **Fable N1 and N4, accepted.** 15200 may touch the payroll host factory; 15243's scope includes `SkemaPage.tsx`.
10. **Codex's evidence NOTE** goes into the task briefs: Step 5a on 15212, 15221, 15222 and 15241 opens the paths Codex
    could not see (`FreezePlanInputs`, the pay-input recheck, both send handlers, the mapping events, the read-back).

## Addendum on draft 2's questions (2026-12-22)
11. **The date in the refused-month answer.** ADR-040 D7 is not loosened. The answer gives the days without a code, from
    the mapping history (`uncoveredFrom`, `uncoveredTo`), never the segment's first day. These are facts about the pay
    codes, and exactly the bounds a gap fill needs.
12. **Mutations that need a database** run on the local PostgreSQL 16 where they can. The rest run in one CI run on a
    throwaway branch (CI-M), never on the owner's machine; dropped if none is left.
13. **`month_changing`,** with an underscore, like the Backend's other codes.
14. The three classes RED, GUARD and GATE, and the separate gap-fill route, are accepted. The Orchestrator made the
    edits for 11 to 13 directly in the plan and the refinement (r5).
