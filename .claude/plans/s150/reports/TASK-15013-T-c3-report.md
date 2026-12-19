TASK-15013-T-c3-REPORT

**In plain words.** Cycle 3 asked for the evidence on two facts to be made honest, and that is done. The first-day-of-M fact now names a mutation that really reddens it, and its docstring says plainly what L-15 does and does not prove. The day-after fact now pins the last piece by index and has its L-5 red observed. Test-side only; no `src` change. Gate green. Commits on `s150-15013-t`: `549aabc1`, tip `a6fe17ef` (from `6a79d530`). Nothing pushed. The report file `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15013-T-c3-report.md` holds this same text.

**R-5a-86 (first-day fact).** `MembershipChangeOnTheFirstDayOfM_IsNoCutInsideM_ContextKeepsTheOldValue`:
1. The red condition is rewritten as the reviewers read it. L-15 (`.Skip(1)` removed in `MembershipChangeDates`) adds 1 March, the period's own start, to the plan's dates; the boundary detector's strict lower bound ignores it, so `Assert.Single(plan.Segments)` stays green. L-15 reddens the fact only through the freeze: the context edges take 23 February and add an empty piece at index 0, which fails the piece assertion, and the same artefact reddens every March fact that asserts pieces by index. That is the earlier "red (7)".
2. The docstring states that the "no cut inside M" half is held by the planner's strict lower bound and has no mutation in this stack.
3. A fact-specific mutation existed. **L-17**: the timeline's first row reads the day before the window start (`IsOnFlexScheme(rows, from.AddDays(-1))`; `scratchpad\mut-L-17.patch`), run in a detached scratchpad worktree at `549aabc1` over my three classes (34 facts). Result: 3 red, not one.
   - This fact, on its timeline assertion: `Expected: [(01-03-2026, False)]  Actual: [(01-03-2026, True)]`.
   - Also `WindowEdges_ARowStartingTheDayAfterTheMonthIsHeld_OneStartingLaterIsNot` and `ResolvedMembership_UncoveredDayAndNullAreOn_EndIsExclusive_LatestStartWins`, two timeline-builder facts with a change on the window's first day.
   - So it is this fact's proving mutation for the timeline assertion; it is not exclusive to it. The docstring names L-17 and says that.
4. Correction to the earlier reports' L-15 line: L-15 is no longer claimed to redden the first-day fact's segment assertion. Only the piece-by-index artefact above is claimed.

**R-5a-87 (day-after fact).** `MembershipEditDatedTheDayAfterTheMonth_Refused_NamesTheLastPiece` now asserts ``$"piece {used.Pieces.Count - 1} differs"`` (the last piece, which R-D20 fixes), with a comment. L-5 run against it (same worktree and filter): 2 red, this fact and `DayAfter_ForAStayer…`. Failure quoted: `Assert.Contains() Failure: Sub-string not found … Not found: "piece 1 differs"`. By reading, both sides then hold true, the pieces compare equal, and the timeline refuses with another detail. So L-5 is this fact's single-member red. The docstring is reworded to say the `Contains` pins that the last piece's day-after value catches the edit.

**R-5a-88.** In `MembershipEditedInsideTheMonthAfterTheCalculation_Refused` the parenthetical now reads "observed green under L-14, which removed the piece and timeline comparisons".

**Measured.**
- Build 0 errors / 146 warnings.
- Unit 2025/2025 (no new fact), DemoSeed 180/180, Regression `Category!=Docker` 186/186.
- GOLDEN-CHECK against `f717007d` empty; `git diff --stat 23e21ee8 HEAD -- src` empty.
- Gate ran as background lock-waiting scripts; `dotnet build-server shutdown` ran; the mutation worktree was removed and pruned. No stale lock; no MSB4166.

**Not built / not checked.** Docker facts are still CI-pending (the six listed in the c2 report). **Brief contradictions, Declared deviations, Found not fixed, Shortcuts taken:** none new.