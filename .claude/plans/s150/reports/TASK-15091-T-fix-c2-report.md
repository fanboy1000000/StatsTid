TASK-15091-T-FIX-C2-REPORT

**Worktree start:** `git log` showed `fbe6d459` on top and the status was clean. New commit: `6157f084` (message starts `S150 TASK-15091-T fix c2`, signed with the Sonnet 5.5 Co-Authored-By line). It changes only the two authorised files. Nothing was merged or pushed.

## Item 1: the exit is stated by hand

- **`FlexCases.cs:21-34`:** `FlexCase` gains a record parameter `bool HasExit`. The inferred property is deleted.
- **`Case(...)` helper:** takes `exit = false`.
- **`exit: true` set by hand on:** `IntraMonthOffOn` (both variants), `TwoExits`, `NegativeAtExit`, `Leaver` (all variants), `MonthEnd` when the day after is off (`exit: !dayAfterOn`), `CapThenExit`, `TwoPayingTests`, `ExitIsNotABreach`, `BreachNotSummed`. That is 11 of the rows in `All()`.
- **`AssertToday`:** the call sites at `FlexCapExceptionRuleTests.cs` are unchanged. They now read the explicit flag.
- **New zero-balance exit:** `Leaver(0m)` is added to `All()` after `Leaver(-6m)`, named `leaver-opening-0-day-after-unknown`.
  - Hand figures: one piece 1-17 June, cutoff 17 June, 13 weekdays at 7.40 h, so delta 0.
  - The LEAVER exit dated 17 June stands at balance 0.
  - Forfeited = max(0, 0) = 0 and deficit = max(0, −0) = 0, both expected as 0 and not null.
  - Removed 0, closing 0.
- **How the new fixture is walked:** `WithoutTheMember_EveryFixtureIsToday_MarkerUnchanged` walks it through `All()`.
  - The `NullOrFalse` theory and the identity theories in `FlexStretchIdentityTests` walk it too. That is the +1 in the Unit count.
  - The "twenty-four" in the null/false remark is now "twenty-five", and the member-absent remark names the exit flag and the zero case.
- **Mutation:** the engine serves null for an exit whose totals are 0, patched at `FlexBalanceRule.cs:246-247` as `exits.Count > 0 && (forfeited > 0m || deficit > 0m) ? … : null`.
  - Red: 1 fact failed, 221 others green. It was `WithoutTheMember_EveryFixtureIsToday_MarkerUnchanged`.
  - Message: `leaver-opening-0-day-after-unknown: forfeited null, hand 0` and `leaver-opening-0-day-after-unknown: deficit null, hand 0`. No other fixture failed.
  - Run on the committed fixture set before the commit, with the `src` patch restored afterwards.
- **First, broader mutation (also run):** null whenever a total is 0. It turned 17 cases red, including intra-month rows. I replaced it with the narrower one above, because that one isolates `Leaver(0m)`.

## Item 2: the null row relabelled

- **Location:** the remark of `NullOrFalse_IsNoException_EveryFixtureIsToday`, now at about `FlexCapExceptionRuleTests.cs:358-373`.
- **Kinds:** the false row stays Kind N, and the null row (`asFalse: false`) is now Kind R.
- **What the remark says:** the null row builds the same request as the member-absent run, so it shows only that the engine is deterministic and no change to the engine can turn it red. Null is pinned by hand in `WithoutTheMember_EveryFixtureIsToday_MarkerUnchanged` and `PiecesThatAgreeByMeaning_AreAccepted`. The absent-key request at the route is TASK-15061-T's.

## Item 3: two red conditions run, not inferred

- **L-7 rerun** on the new tip, patched at `RuleRegistry.cs:537-538` by removing both halves of the filter.
  - `APieceWhollyAfterThePeriod_IsNotCompared`: both rows red. This was run before the commit, with the `src` patch restored afterwards.
  - Refusal sentence shown: `TimelineInputException : Every piece holding a day of the period must carry the same FlexCapException.`
  - `AContextPiece_IsNotCompared` also went red on both rows, as its remark says.
- **Payout-line comparison:** left unmutated as declared. The remark now says plainly that it is not mutation-proven.

## Gate (on `6157f084`)

| Check | Result |
|---|---|
| Build | 0 errors, 145 warnings |
| Unit | 2568 passed (2567 + 1, the `Leaver(0m)` case in `All()`) |
| DemoSeed | 203 passed |
| Regression `Category!=Docker` | 220 passed |
| GOLDEN-CHECK against `b251e5fa` (the 99-demo-seed.sql, DemoSeed golden, DrawFingerprint and PayPin golden paths) | prints nothing |
| `git diff --stat fbe6d459 HEAD -- src docker tools frontend docs` | prints nothing |
| `git status --short` | clean |

The two mutations were run only on the Flex-filtered Unit tests, not the whole gate.

## Brief contradictions
None.

## Declared deviations
- **Mutation:** the ruling gave `FlexBalanceRule.cs:246-247` as the mutation target. I used the narrower form (null only when both totals are 0), because the plain "null when 0" form hit many existing fixtures and did not show that `Leaver(0m)` is the pin.
- **Placement:** the zero-balance exit is a row in `All()`, not its own fact. The ruling allowed either.

## Not built / not checked
- **Payout-line comparison:** no mutation exists for it, as declared. It is unproven.
- **Route and wire level:** the absent-key request at the route is TASK-15061-T's.
- **Docker-gated tests:** not run, only `Category!=Docker`.

## Found, not fixed
Nothing new.

## Shortcuts taken
None.

Files:
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\w2e-15091\tests\StatsTid.Tests.Unit\Rules\FlexCases.cs`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\w2e-15091\tests\StatsTid.Tests.Unit\Rules\FlexCapExceptionRuleTests.cs`