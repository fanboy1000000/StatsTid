TASK-15091-T-FIX-C1-REPORT

R-5a-159 items 1-4 are closed in one commit, `fbe6d459`, on `s150-15091` on top of `cc124cc4`. The worktree was clean at the start and is clean now. Nothing was merged or pushed, and no `src` file differs from `cc124cc4`. Every mutation went red, and its red is quoted below.

**Worktree and commit:** `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\w2e-15091`. The start-of-task log showed `cc124cc4` on top and the status was clean. The commit signs as `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`. It is one commit, not several, because the edits in `FlexCapExceptionRuleTests.cs` interleave.

Files touched: `tests/StatsTid.Tests.Unit/Rules/FlexCapExceptionRuleTests.cs` and `tests/StatsTid.Tests.Unit/Rules/FlexCases.cs`.

## Items

**Item 1: a piece wholly after the period is not compared.**
- **Fact:** `APieceWhollyAfterThePeriod_IsNotCompared`, a theory with two rows, inserted before the "Fact 3" divider in `FlexCapExceptionRuleTests.cs`.
- **Kind:** N.
- **Hand figures:** the plus-cap fixture, opening 30, +10, balance 40, cap 37. The pieces are June 1-30 and `P(31, 61)`, which is 1-31 July.
  - June true, July null: `EXCEPTION`, removed 0, closing 40.00, no refusal.
  - June null, July true (my addition, the mirror row): `FORFEITED`, removed 3, closing 37.
- **Mutation M1:** delete `piece.From <= request.PeriodEnd &&` at `RuleRegistry.cs:538`.
  - Red: 2 failures of 34. Both rows of `APieceWhollyAfterThePeriod_IsNotCompared` failed (`june: True, after: null, "EXCEPTION", 0, 40` and `june: null, after: True, "FORFEITED", 3, 37`).
  - The 31 earlier facts stay green, so the existing facts did not notice this half of the filter.

**Item 2: the minus-cap breach in an `EXCEPTION` month.**
- **Fact:** `MinusCapBreach_IsZeroNotNull_InAnExceptionMonthThatKeptHours`.
- **Kind:** N.
- **Hand figures:** `Cfg(plus: 37m, minus: 10m)` with the exception, balance 40. Expect `EXCEPTION`, removed 0, closing 40.00, and breach max(0, -40-10) = 0, asserted as `0m`, not null.
- **Mutation M2:** `testState != CapException &&` added to the `else if` at `FlexBalanceRule.cs:225`.
  - Red: 1 failure of 34, that fact, `Expected: 0 / Actual: null`.

**Item 3: null and zero are no longer the same.**
- **`FlexCases.cs`:** gained `FlexCase.HasExit => Forfeited > 0m || Deficit > 0m`. Every fixture with an exit forfeits or records a deficit above zero.
- **Absent-member fact:** `AssertToday` is now exact. The exit members are null where the fixture has no exit and the hand value where it has one. The `?? 0m` is gone.
- **`MonthEndTest_AboveTheCap_…`:** gained `Assert.Null` on `ExitForfeitedHours` and `ExitDeficitHours`.
- **`NullOrFalse_IsNoException_EveryFixtureIsToday`:** for all 24 fixtures, the null form and the false form are each compared with the same fixture's absent-member run (`c.Run()`) on all the brief's fields: state, removed, forfeited, deficit, breach, closing, delta, and every payout line's date and hours. Null stays null.
- **Kinds:** N for the null and false rows, R for the absent run.
- **Mutations M3a and M3b:** `ExitForfeitedHours` and `ExitDeficitHours` at `FlexBalanceRule.cs:246` and `:247`, each changed to `: 0m`.
  - Red: both mutations gave 3 failures of 34: `MonthEndTest_AboveTheCap_RemovesNothing…` (both rows, `Expected: null / Actual: 0`) and `WithoutTheMember_EveryFixtureIsToday_MarkerUnchanged`.
  - `NullOrFalse` stays green under them, as expected, because its baseline is mutated the same way.
- **Re-check of L-8 on the rewritten theory:** `FlexCapException = piece.FlexCapException != null` at `RuleRegistry.cs`.
  - Red: 2 failures of 34, `NullOrFalse…(asFalse: True)` and `PiecesThatAgreeByMeaning_AreAccepted(null, False …)`.
  - `NullOrFalse` messages: `plus-cap-37-forfeit (false): state EXCEPTION, with the member absent FORFEITED`, `removed 0 ... 3,00`, `closing 40,00 ... 37,00`.

**Item 4: remarks.**
- The `PAY_1_1` rows now read `PAID_1_1`, and L-2 reads the same states as L-3.
- The four-of-six control rows are named.
- L-2 reads a total removed of 3 (the month-end test removes 3 from 40).
- "all three rows" is now "all four rows".
- `FlexCases.cs:46` drops "no existing call names it".
- I checked every other red condition in the file against `mut.out` and found nothing else to correct. The new remarks use labels L-13 and L-14 for M1 and M2, which are not in the old L-1 to L-12 series.
- One unproven remark claimed a core that skips the breach under an exception reads null. I proved it with M5: `else if (!honoursException && …)` at `:225` turned `MinusCapBreach_IsStillMeasured…` and the new fact red (2 failures of 34, `Expected: 5,00 / Actual: null`).

## Gate

- **Build:** `StatsTid.sln -m:2 --no-incremental`, 0 errors, 145 warnings.
- **Unit:** 2567 passed, 0 failed. That is 2564 plus 3 new test cases: two rows of `APieceWhollyAfterThePeriod_IsNotCompared` and `MinusCapBreach_IsZeroNotNull_InAnExceptionMonthThatKeptHours`. The `FlexCapExceptionRuleTests` class went from 31 to 34.
- **DemoSeed:** 203 passed.
- **Regression `Category!=Docker`:** 220 passed.
- **GOLDEN-CHECK against `b251e5fa`:** prints nothing.
- **`git diff --stat cc124cc4 HEAD -- src docker tools frontend docs`:** prints nothing.
- **`git status --short`:** clean.
- **Interruption:** the memory reaper killed two of my background wait-loops. The mutation script itself ran on to `ALLDONE`, and I restarted nothing.

## Brief contradictions

- Item 3 asks me to compare the null form with the member-absent run. In C# a null member and an absent one are the same value, so the null rows of `NullOrFalse` cannot distinguish them. I built them as ruled. The JSON key-absent form is only proven at the route, which is the carry to TASK-15061-T.
- In the item-3 mutation line, `FlexBalanceRule.cs:246-249` holds four lines, two of them (`LastExitKind` and `LastExitDate`) not exit totals. Only 246-247 are the exit members.

## Declared deviations

- The mirror row (June null, July true) in item 1, added to the one row the brief named.
- The `HasExit` helper in `FlexCases.cs`, which is within the authorized files.

## Not built / not checked

- A route-level JSON-absent fact (TASK-15061-T, Docker).
- I did not mutate the line-bound payout-line comparison in `NullOrFalse`. It is covered only through the state field in L-8.

## Found, not fixed

Nothing new.

## Shortcuts taken

None.

The report file `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15091-T-fix-c1-report.md` holds only a pointer line to this message. The raw mutation output is at `C:\Users\b200895\AppData\Local\Temp\claude\s\266079993579\scratchpad\muts.out`.