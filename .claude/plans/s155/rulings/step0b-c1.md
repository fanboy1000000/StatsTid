# S155, Step 0b cycle 1: rulings (Orchestrator, 2026-12-24)

Codex BLOCKED (2/5/0). Fable APPROVED-WITH-WARNINGS (0/5/7). Consults: `consults-w0.md`, both rulings taken as written. Reviews: `.claude/reviews/S155-PLAN-0b-c1-*.md`.

1. **K7, rounds (Codex B1).** A new round starts when saves have settled, also while an older round is out. Each read is numbered by itself; an older
   answer never replaces a newer one. Sending never waits for a round.
2. **K4, order (Codex B2).** All five doors: the access check first, then the own-settlement check, then body and headers. On the reversal the check
   moves behind the access check, today's end-date case included. A departed person gets the departed sentence everywhere. Tests for active and departed.
3. **D-1 (both).** The route test demands that each of the six carries the open mark, and nothing else does. Red today by that. The checker's own unit
   test covers an unmarked route and a route with both a rule and an open mark.
4. **B-2's race (Codex).** The wait is bounded and sees an early answer. Today's failure is shown with an admitted HR caller (412 today, 409 after); the
   leader's 403 today is its own row.
5. **A-5 and M21 (both).** Absolute bounds, from the number of unchanged stretches, on configuration reads and on employment-record reads.
6. **A-2 and M19 (both).** The month gets a day where work, customary credit and registered absence are more than the planned hours, and the
   day-by-day table stands in the test. With the consult's two fixture rules.
7. **K1 (both).** The project check holds at the time it is made. Hours saved in the moment a project closes are the same as hours saved a second earlier,
   and C-3's row handles them. Said in K1; no lock.
8. **15506 (Fable).** Size M. The project is seeded once in the shared base classes; the family is named in the list. 15506 merges only after the whole
   Regression suite has run without `skema_project_unknown`: as a cloud run on its branch (about 20 minutes), not locally. That run is CI-0.
9. **C-6** expects 204.
10. **Typed test files (Fable).** The three go to 15508-T and 15510-T; the Orchestrator's regeneration commit adds the field to the row builders, so every
    branch type checks.
11. **ADRs (Fable).** A note in ADR-033 (line 136) at 15503's merge, a superseded mark on ADR-027 D9 at 15502's.
12. **Leaders and unsent months** (consult, Fable). Built as the consult's A: `diff` and `creditedAbsenceHours` are null for a leader-tier reader of a
    month that is not sent; one's own and HR's view are not. The owner is told. A test row and a deliberate error.
13. **The shared calculation.** New task 15511, `rule-engine`: the cap and the sum as one pure function in `SharedKernel/Calendar`, used by
    `FlexBalanceRule.Settle`. Behaviour unchanged; the flex tests are the GUARD. Before 15507.
14. **Zero-hour absence** (consult, unproven). A `trace` finds whether any writer can store one. If so it becomes a task (15512).
15. **Ownership.** `ApiEndpoints.cs`'s path; `useProjects.ts` to 15509; on 15507's branch the Orchestrator regenerates the types.
16. **Two visible differences** are stated in the contracts: a future month shows "–" on the yearly page; a departed leader's own approved month gets the departed sentence.
17. **D-4: six calls confirmed,** plus an invalid and an expired token on an unknown address. They are run first by 15501-T, on the code as it is.
18. **Zero-hour absence: YES** (trace, 2026-12-24). `0,00001` typed in a cell passes the check and is stored as 0.0000; payroll then counts a full
    day, the page none. Fixed in 15506, same file: a posted cell is judged as it is stored, rounded to four decimals, for entries and absences; the existing
    refusal `skema_cell_hours_not_positive`. Tests: 0.000049 is 400 (RED: 200 today), 0.00005 is stored as 0.0001; an own deliberate error. No task 15512
    and no database constraint: the rebuild copies old events. QUAL-333's "nothing stores such a row" is corrected.
