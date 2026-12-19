TASK-15091-T-REPORT

All 31 new facts pass at the branch tip and 12 mutations each turn at least one of them red. Docker was not involved. No `src/**` file was touched.

## First action
- `git -C <worktree> log --oneline -3` showed `26bca01b`, `8a989e8c`, `b251e5fa`, and `git status --short` was clean.
- C: had 4.7 GB free at the start and 4.5 GB at the end.

## Commits on `s150-15091` (not merged, not pushed)
- `99903782`: the facts and the `FlexCases` change.
- `cc124cc4`: remark wording naming the mutations.

## Facts
- **File:** `tests/StatsTid.Tests.Unit/Rules/FlexCapExceptionRuleTests.cs`, class `FlexCapExceptionRuleTests`. It is deliberately not `FlexCapExceptionTests`, which is AC-2.20's Docker class.
- **Method:** every expected value was worked by hand from ADR-043 D6, r3.1 and R-D73 item 3. Each fact's docstring carries the hand figures and its red conditions.
- **N** means the fact names `FlexCapException`, so it is proved by a mutation.

| Fact | Kind | What it pins |
|---|---|---|
| `MonthEndTest_AboveTheCap_RemovesNothing_StateException_NoCashLine` (forfeit and `PAY_1_1`) | N | `EXCEPTION`, removed 0, no cash line, closing 40.00 (1a, 1b) |
| `MonthEndTest_WithNothingToRemove_KeepsItsOrdinaryState` | N | cap 50 gives `WITHIN_CAP`, no cap gives `NO_CAP_CONFIGURED` (1e) |
| `MinusCapBreach_IsStillMeasured_InAnExceptionMonth` | N | breach 5.00, state `NO_CAP_CONFIGURED`, closing -15.00 (1f, per R-D73 item 2) |
| `TestBeforeAnExit_IsUnchangedByTheException` (10 rows) | N | with and without the exception: removed 13, exit forfeits 37, closing 0, 13.00 h line on the exit day for `PAY_1_1` |
| `ExitThenRejoin_PreExitTestRemoves_MonthEndTestSaysException` (forfeit and `PAY_1_1`) | N | `EXCEPTION` with removed 13.00 and closing 40.00; identity 50+40-13-37=40 |
| `PiecesThatDisagreeByMeaning_AreRefused` (4 rows) | N | exact sentence "Every piece holding a day of the period must carry the same FlexCapException." |
| `PiecesThatAgreeByMeaning_AreAccepted` (3 rows) | N | false with null gives `FORFEITED` 3.00 / 37.00; true with true gives `EXCEPTION` 0 / 40.00 |
| `AContextPiece_IsNotCompared` (2 rows) | N | a context piece is not compared |
| `WithoutTheMember_EveryFixtureIsToday_MarkerUnchanged` | R | all 24 `FlexCases` fixtures give today's figures; the marker is `monthly-norm-v1` |
| `NullOrFalse_IsNoException_EveryFixtureIsToday` (2 rows) | N | the same 24 fixtures with null and with false |
| `AnOffSchemeExceptionMonth_ReadsOffScheme` | N | `WhollyOff` with the exception reads `OFF_SCHEME` |
| `AnUnreadableFlexSetting_IsStillRefused_InAnExceptionMonth` | N | `PAYOUT` refused with the existing sentence |

- **Pre-exit rows:** each of the three scenarios (exit on the 9th, exit on 30 June, leaver with a 17 June cutoff) runs with the exception on and, in four rows, without it; every row expects the same figures.
- **Order of the refusal:** as ruled, nothing pins the order between the refusal and the core's structural checks.

## Fact 1f
`NO_CAP_CONFIGURED`, as R-D73 item 2 rules. The breach 5.00, the closing -15.00, removed 0 and no exit are asserted too.

## The fixture change in `FlexCases.cs`
`P` gains an optional `bool? FlexCapException = null` after `Config`, and `Request` maps it. No existing call names it, so no existing expectation moved.

## Mutations
- **Method:** each was a one-line `sed` in this worktree on the tip `99903782`, run against the class, and followed by `git checkout -- <file>`.
- **Edits:** the exact line changes are in `scratchpad\mut.out` and the per-run logs `scratchpad\mut-L-<n>.log`.
- **Status:** the worktree was clean afterwards.

| Id | Change | Red (of 31) | One failure |
|---|---|---|---|
| L-1 | the pre-exit test also honours the exception (option (a)) | 8: the 6 exception rows of the exit theory, both exit-and-rejoin rows | `Expected: "FORFEITED"` |
| L-2 | the exception honoured only at a test before an exit | 12 | `Expected: "FORFEITED"` |
| L-3 | the exception never honoured | 6 | `Expected: "EXCEPTION"` |
| L-4 | `EXCEPTION` stated where nothing would be removed | 3 | `Expected: "NO_CAP_CONFIGURED"`, actual `"EXCEPTION"` |
| L-5 | the pieces are not compared | 4 | `Assert.Throws() Failure: No exception was thrown` |
| L-6 | raw values compared, so false against null is refused | 2 | `TimelineInputException : Every piece holding a day…` |
| L-7 | context pieces compared too | 2 | `TimelineInputException : Every piece holding a day…` |
| L-8 | false read as an exception | 2 | `plus-cap-37-forfeit (false): state EXCEPTION`, removed 0 against hand 3, closing 40,00 against hand 37 |
| L-9 | the off-scheme state taken from the exception | 1 | `Expected: "OFF_SCHEME"`, actual `"EXCEPTION"` |
| L-10 | the exception returns before the settings check | 1 | `No exception was thrown` |
| L-11 | the month-end test removes the hours but states `EXCEPTION` | 6 | `Expected: 0`, actual `3,00` |
| L-12 | the exit is skipped under the exception | 8 | `Assert.Single() Failure: The collection was empty` |

L-1 to L-3 are the brief's three, and L-4 to L-10 the planner's additions. L-11 and L-12 are mine.

## Measured
- **Build:** under the lock with `-m:2 --no-incremental`, exit 0, 0 errors, 145 warnings (the baseline).
- **Unit:** 2564 passed, 0 failed. That is 2533 plus my 31.
- **DemoSeed:** 203 passed.
- **Regression `Category!=Docker`:** 220 passed.
- **GOLDEN-CHECK against `b251e5fa`:** prints nothing.
- **`git diff --stat 26bca01b HEAD -- src docker tools frontend docs`:** prints nothing.
- **Diff against `26bca01b`:** 2 files, +377/-1, `tests/**` only.

## Brief contradictions
1. The brief's fact 1 values (every cap test honours the exception) are superseded by R-D73 item 3 (b), as the dispatch rulings say.
2. The brief reads the exit and null/zero fields as plain decimals. `ExitForfeitedHours` and `ExitDeficitHours` are `decimal?`, null when there is no exit, so the hand value 0 is compared as `?? 0m`.
3. The brief expects the `Run()` of a fixture to carry the exception. `FlexCase.Run` is unchanged and the exception is applied by mapping pieces (`With(...)`).

## Declared deviations
None. No test was renamed.

## Not built / not checked
- **No route-level fact** and no Docker fact.
- **Not run:** the other `FlexCases` classes, beyond their running inside the full Unit suite.
- **Not pinned, as ruled:** the order between the refusal and the core's structural checks.

## Found, not fixed
- The first test attempt hit the shared build lock held by another agent for 300 s and never ran. It was re-run.
- No finding in `src/**`.

## Shortcuts taken
None.

The progress file is at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15091-T-report.md`. It holds only a short summary, so this message is the full report.