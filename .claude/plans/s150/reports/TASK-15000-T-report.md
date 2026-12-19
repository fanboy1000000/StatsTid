# TASK-15000-T report (test-qa, verbatim; branch `s150-15000-t`, tip `ed03a61a`, on TASK-15000's `2b787308`; worktree `.claude/worktrees/t-15000`)

**Branch:** `s150-15000-t`, tip `ed03a61a` (one commit on TASK-15000's `2b787308`). Worktree: `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\t-15000`.

All gates are green and the 34 new facts each turn red under a named mutation (§ Mutations). Every Docker-gated check is CI-pending.

**First action.** The main checkout's local master was `61b6acbd`. I created branch `s150-15000-t` from `2b78730859939d5581c97dca226d9b26848e4cbf` in my own worktree. `git log --oneline -3` there showed `2b787308`, `61b6acbd` and `31c7ed6a`.

### Files changed (all under `tests/**`)
- `tests\StatsTid.Tests.Unit\TestData\day-allocation-cases.json` (new)
- `tests\StatsTid.Tests.Unit\Rules\DayAllocationCaseTableTests.cs` (new)
- `tests\StatsTid.Tests.Unit\Rules\DayAllocationRoundingTests.cs` (new)
- `tests\StatsTid.Tests.Unit\Rules\ScreenParityTests.cs`
- `tests\StatsTid.Tests.Regression\Hosting\EvaluateAbsenceAllocationRouteTests.cs` (new)
- the marker-census files listed below

### The table
Schema 1, 10 rows, with the schema note stating that `use` arrives with TASK-15003-T. Each row's figures are derived by hand from P-1. `closure`, `onFlexScheme` and `customHours` are present but unread before W2/W2d.

| Row | Derivation |
|---|---|
| fits-day-unchanged | room 7.4, VACATION 7.4, so allocated 7.4; credited 7.4; difference 0 |
| register-day-7.4-on-7.0 | room 7.0, so min(7.4, 7.0) = 7.0; difference 0 |
| vacation-and-special-holiday-on-3.7 | both quota codes, VACATION first in the declaration order; room 3.7, so VACATION 3.7, SPECIAL_HOLIDAY 0 |
| sick-then-vacation-on-7.0 | SICK_DAY (no quota) first: 3.7, room 3.3; VACATION min(3.7, 3.3) = 3.3; credited 7.0 |
| vacation-listed-before-sick-on-7.0 | same rows in the other order; allocated is index-aligned, so [3.3, 3.7] |
| unpaid-leave-bounded-after-credits | room 7.4 − 4.0 = 3.4; SICK 2.0 (room 1.4); unpaid min(7.4, 1.4) = 1.4; difference 4.0 + 2.0 + 1.4 − 7.4 = 0 |
| care-day-after-raise-to-40h | CARE_DAY takes all the room: 8.0; credited 8.0; difference 0 |
| zero-use-day | planned 3.7; SICK 3.7, room 0, so VACATION 0; credited 3.7; difference 0 |
| entries-3.33-against-intervals-3.3333 | round(3.33) = round(200/60) = 3.33; room 4.07; VACATION min(7.4, 4.07) = 4.07; difference 3.33 + 4.07 − 7.4 = 0 |
| flagged-other-type-after-raise | VACATION with the flag is not whole-day: min(7.4, 8.0) = 7.4; difference 7.4 − 8.0 = −0.6 |

No midpoint is reachable: the values are 3.33 against 3.3333, and 1.67 against 1.6667.

### The facts (34 new Unit, 5 new Regression non-Docker)
Kind N for every fact that names `DayAllocation` or `ClippedAbsences`. Each docstring carries its red conditions.

- **`DayAllocationCaseTableTests`**, 31 Unit facts:
  - 1 non-vacuity fact: the table is found, is schema 1, and holds the 10 W0 ids.
  - 3 theories over the 10 rows: `Allocate_EachRow_GetsTheTableAllocation`, `Core_PerDayCredit_DifferenceAndClipList_MatchTheTable` and `AbsenceRule_Lines_CarryAllocatedHours_AndNoLineForARowAllocatedZero`.
  - The core is run on a one-day period.
- **`DayAllocationRoundingTests`**: 2 facts, the table's row and 1.67 against 100 min.
- **`ScreenParityTests.OverBoundDay_ScreenEqualsPayroll`**:
  - It runs the real `DailyNormCalculator` on a 35 h week against the core's credit for VACATION 7.4.
  - Both sides must give 7.0, the difference 0 and the row named as clipped (7.4 stored, 7.0 credited).
  - I generalised the private test lookup to take an optional config.
- **`EvaluateAbsenceAllocationRouteTests`**, 5 Regression facts that are not Docker-gated:
  - the line carries 7.0;
  - a row allocated 0 has no line;
  - the timeline names it in `clippedAbsences`;
  - a clip-free day omits the member (kind R);
  - a half-sent request gets a 400 with the exact sentence, in both directions.
  - `EngineConfigRequiredTests` is untouched and green.
- **Marker facts, kind F:**
  - `EvaluationModelMarkerTests.Timeline_EvaluationModel_IsWeeklyTimelineV3` is now `..._IsWeeklyTimelineV4`.
  - `RestPeriodNotCheckedTests.ReplayMarker_IsWeeklyTimelineV3_RestCheckMovedNone` is now `..._IsWeeklyTimelineV4_...`.
  - The master failure, reproduced by setting the src constant back to v3: `Expected: "weekly-timeline-v4"  Actual: "weekly-timeline-v3"`.

### Mutations
Every mutation ran in a detached worktree at `ed03a61a`. The worktree was reverted with `git checkout -- .`, then removed and pruned. None gave a compile error. All reds are the new facts unless noted.

| Id | Change | Facts red | One assertion quoted |
|---|---|---|---|
| M-1 | `DayAllocation.cs`: `: Math.Min(stored, room)` → `: stored` | 24 Unit: `Allocate_EachRow` ×6, `Core_PerDay` ×7 (all but the care-day row and the flagged row), `AbsenceRule_Lines` ×7, the 2 Rounding facts, and `OverBoundDay`. 3 Regression route facts: `ConfigAndEntries_Line`, `ARowAllocatedZero`, `Timeline_Names...` | `Allocate_EachRow(register-day)`: `Expected: [7,0]  Actual: [7,4]` |
| M-2 | `NoQuotaCredit = 1`, `QuotaCredit = 0` | 9 Unit: sick-then-vacation, vacation-listed-before-sick and zero-use, in each of the three theories. 2 Regression: `ARowAllocatedZero`, `Timeline_Names...` | `Allocate_EachRow(sick-then-vacation)`: `Expected: [3,7, 3,3]  Actual: [3,3, 3,7]` |
| M-3 | `AbsenceClassification.FullDayOnlyTypes` gains `AbsenceTypes.Vacation` | 6 new Unit: `flagged-other-type-after-raise` and `vacation-and-special-holiday-on-3.7`, in each theory. Also the existing `WeeklyTimelineCoreTests.Core_Flex_Fraction0811_ZeroHourVacationCredits600_UnpaidReduces600` | `Allocate_EachRow(flagged)`: `Expected: [7,4]  Actual: [8,0]` |
| M-4 | `Math.Round(worked, 2, ToEven)` → `worked` | the 2 `DayAllocationRoundingTests` | `Expected: 4,07  Actual: 4,0666666666666666666666666667` |
| M-5 | `AbsenceRule`: drop `.Where(row => row.Allocated > 0m)` | 2 Unit (zero-use and quota-pair, in `AbsenceRule_Lines`). 1 Regression: `ARowAllocatedZero_HasNoLine` | `Expected: [("SICK_DAY", 3,7)]  Actual: [("SICK_DAY", 3,7), ("VACATION", 0,00)]` |
| M-6 | `DayAllocation`: the unpaid class gets `stored`, not `Math.Min(stored, room)` | 3 Unit: `unpaid-leave-bounded-after-credits` in each theory | `Allocate_EachRow(unpaid)`: `Expected: [2,0, 1,4]  Actual: [2,0, 7,4]` |

### Marker census
`git grep -n "weekly-timeline-v3" -- src tests` at `2b787308` gave 16 lines in 12 files. TASK-15000 had already moved the two `src` hits.

- **(a) Moved to v4, 14 lines in 9 test files**, each labelled `// S150 r3.1 P-5: v3 -> v4`:
  - code literals (9 lines), which are stubs standing for the live engine:
    - `FlexLedgerHostHarness.cs:166`
    - `TestFixtures.cs:446`
    - `EmploymentWindowPcsFixture.cs:479`
    - `SplitMonthPcsTests.cs:94`
    - `ReplayEchoRuleEngine.cs:66`
    - `PayInputsRecheckTests.cs:82`
    - `FrozenConfigRoundTripTests.cs:307`
    - the two marker assertions, `EvaluationModelMarkerTests.cs:29` and `RestPeriodNotCheckedTests.cs:302`
  - doc comments describing today's marker (4 lines): `ReplayEchoRuleEngine.cs:47`, `ReplayFrozenInputsTests.cs:347`, `TestFixtures.cs:383` and `EmploymentWindowPcsFixture.cs:449`.
  - `ReplayFrozenInputsTests.cs` is touched only in its comment; its fact still uses v1 as the old recording.
- **(b) 1 line stays:** `RestPeriodNotCheckedTests.cs:293`, a history comment ("S148 moved it to v3"), which is true as history.
- **After my change:** the census prints that one (b) line.

### Measured
| Suite | Result |
|---|---|
| Build | 0 errors, 146 unique warnings (the baseline) |
| Unit | 1898/1898 (1864 + 34) |
| DemoSeed | 180/180 |
| Regression `Category!=Docker` | 184/184 (179 + 5), including `EvaluateAbsence_RequestWithoutConfig_Still200` unedited |

- **GOLDEN-CHECK** (`git diff --stat 61b6acbd HEAD` over the four golden paths): prints nothing.
- **`git diff --stat 2b787308 HEAD -- src`:** prints nothing.

### Brief contradictions
None. I spot-checked these pointers against the code:
- `RestParityTableTests` reads the table through the repo root.
- The marker test sits at `:29`.
- `EngineConfigRequiredTests.cs:218-248` holds `EvaluateAbsence_RequestWithoutConfig_Still200`.
- The census hits match BC-5's 10 test files (one file, `ReplayFrozenInputsTests.cs`, sits in the report's own 10).

### Declared deviations
- **Two renames, old → new:**
  - `Timeline_EvaluationModel_IsWeeklyTimelineV3` → `..._IsWeeklyTimelineV4`.
  - `ReplayMarker_IsWeeklyTimelineV3_RestCheckMovedNone` → `..._IsWeeklyTimelineV4_...`.
  - The brief names only the first. A fact named V3 that asserts v4 would mislead, so I renamed both.
- **Brief reading:** I took the stubs that "stand for the live engine" as (a) and moved them to v4, following the S148 precedent in the same lines. TASK-15000's report had called them "15000-T's (b)".
- **Table schema:** the JSON uses key `schema` (not `schemaVersion`).
- **Route facts:** they sit in a new file, because `EngineConfigRequiredTests` had to stay unedited.

### Not built / not checked
- Not built, by the brief's scope:
  - the `use` column (TASK-15003-T);
  - the W2d rows;
  - the vitest reader;
  - the Backend lane.
- `fullDayOnlyFlag` is in the table but this lane cannot pass it to the engine, which has no such input. The row's `allocated` shows the flag changes nothing.
- **"v3 refused by name" on replay** is covered only by the existing `Replay_EvaluationModelChanged_...` fact, which is Docker-gated (CI-pending). Locally I only pin the v4 constant.
- **CI-pending, never run locally:** PIN-1 2/2 and the Docker-gated replay facts.
- **Payroll's request carrying the new members** is TASK-15002-T's pin.
- **No fact for a config that is not the profile's own** on the absence route.

### Found, not fixed
- None new. TASK-15000 already reported that `AbsenceRule.GetNormCreditHours` and `GetNormReductionHours` have no production caller.

### Shortcuts taken
None.

### Gate results
1. Build: 0 errors, 146 warnings.
2. Unit, DemoSeed and Regression `Category!=Docker`: all green, as above.
3. Golden diff: empty.
4. `src` diff against TASK-15000's tip: empty.
5. Marker census: only the one (b) hit remains.
