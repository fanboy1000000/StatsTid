*Saved verbatim by the Orchestrator on 2026-12-03, from the `test-qa` agent's final message.*

TASK-15022-T-REPORT

The tip is **`0c48eec1`**, one commit on `3bf50b7d`, on branch `worktree-agent-ac6053a286e4a6d00` (the Orchestrator's `s150-15022`). It is not merged or pushed, and nothing under `docs/` was touched. Every gate item is green, and the legacy golden diff is exactly the three note blocks. All six mutations went red on the facts the brief names.

## In plain words
- **The six moves are pinned.** World 47 (December 2025) moved `0002`, `0004`, `0016` and `0030` to Monday 29 December. World 45 (June 2026) moved `0021` and `0023` to Monday 8 June. These match trace N-B exactly, with no extras, and the manifest carries the after dates.
- **The move rules are pinned too.** An absence never lands on a day someone already has an absence, never on a day an earlier move took, wraps to Tuesday 2 December when nothing is left after it, and fails by name when no day is free.
- **No random draw was added.** `DrawFingerprintTests` is untouched and green. When I put the move inside the picking loop (M-17), both worlds turned red.
- **The demo holiday tests measure the right thing now.** They check that the generator's expected workdays equal what the send check counts as covered: the calendar's holidays, plus a whole paid `GIVEN_TO_ALL` custom. The retired table is gone from them.
- **The legacy golden moved only in the three note blocks.**

## First action
HEAD was `3bf50b7d` and the tree was clean, as the brief said.

## Facts (all local, none Docker; every expected value is from the spec)
| Fact | Kind | Asserts |
|---|---|---|
| `MovedAbsenceLogTests.Worlds47And45_EqualTraceNB` | N | Both worlds' logs equal trace N-B's six moves (person, type, before, after), sorted by employee, nothing else. |
| `MovedAbsenceLogTests.TheManifestCarriesTheAfterDates_AndNoLongerTheBeforeDates` (two worlds) | N | Each moved absence is on its after date in the manifest and off its before date. |
| `MovePassTests.MovePass_NeverLandsOnAnOriginalPick` | N | Picks 25 and 29 December give 30 and 29. |
| `MovePass_AnEarlierMoveBlocksALaterOne` | N | Picks 25 and 26 give 29 and 30. |
| `MovePass_WrapsToTheMonthsEarliestFreeNonBoundaryDay` | N | Picks 26, 29 and 30 give 2, 29 and 30 December. Day 1 and day 31 are boundaries. |
| `MovePass_AWorkingPickStays_AndTheOrderIsKept` | N | Working picks are unchanged and keep their order. |
| `MovePass_NoFreeDay_FailsByName` | N | `InvalidOperationException` whose message names the employee, `2025-12` and `2025-12-25`. |
| `MovePass_AClosureDayIsAWorkingDay_NotMovedOffAndAValidTarget` | N | An absence on a closure day stays, and the 25th may land on one. |
| `MovePassTests.DemoWorkdayRule_OnlyAWholePaidGivenToAllCustomOfThePersonsOwnOrgRemovesAWorkday` | N | Own-org customs only; another org's custom is ignored; a closure day does not remove a workday. |
| `DanishHolidaysTests.DemoHolidays_EqualTheCalendarOfAdr043D9_Exactly` (2023, 2024, 2025, 2026) | R | Literal date lists from the spec. 2023 holds Friday 5 May as Store Bededag. The other years hold ten. |
| `DanishHolidaysTests.ComputedHolidays_ExtendBeyondTheSeededYears` | R | 2027 holds ten, and 5 June is not among them. |
| `DanishHolidaysTests.IsExpectedWorkday_...` | R | Gains Friday 5 June 2026 as a working day of the calendar. |
| `DanishHolidaysTests.DemoWorkdayRule_EqualsTheSendChecksExpectedWorkdays` (December 2025, June 2026, May 2026) | N | Every weekday that is neither a holiday nor covered by a custom is a demo workday. |
| `AllocatedMonthTests.EveryActivityMonth_CoversEveryExpectedWorkday` and `NoWorkTime_...` | R | Extended to the two pinned worlds, with the coverage predicate re-derived the send check's way. |
| `AllocatedMonthTests.DecemberWorld_HoldsNoWorkOn24December_AndJuneWorld_NoneOn5June` | N | No work or allocation on 24 December in world 47 or 5 June in world 45, while 23 December and 4 June carry work. |
| `AllocatedMonthTests.Fill_SkipsADayTheRuleRejects_AWholePaidCustomDay` | N | A day the rule rejects carries no work or allocation. |

Date derivations:
- **December 2025:** 24 is a custom, 25 and 26 are holidays, 27 and 28 are the weekend, and 29 and 30 are working days. 1 and 31 are boundaries.
- **2023 Easter** is 9 April, so Store Bededag (Easter + 26) is Friday 5 May.
- **June 2026:** Friday 5 June is the paid custom, 6 and 7 June are the weekend, and Monday 8 June is a working day.

## The mutations
All ran in a detached worktree at `4913d007`, the commit before my comment-only amend, which touched no `tools/` file. The worktree was removed and pruned afterwards. None is a Docker mutation.
| Id | Change | Facts red | One assertion failure |
|---|---|---|---|
| **M-17** | `PickNonBoundaryWeekday` redraws on a holiday, 24 December or 5 June | `DrawFingerprintTests` December and June, plus the log fact and the manifest-dates theory (log empty) | "December2025: draw fingerprint moved … Expected f4047f2e…, got bb0009b9…" |
| **M-18** | `taken` starts empty, so a moved-to day may equal a pick | `MovePass_NeverLandsOnAnOriginalPick` (the named red), plus the NoFreeDay and wrap facts | "Expected [30-12-2025, 29-12-2025], Actual [29-12-2025, 29-12-2025]" |
| **`15022-T/L-1`** | `Fill` called without the rule | The 24 December / 5 June fact and `NoWorkTime_…` for both pinned worlds | "Assert.DoesNotContain() Failure: Filter matched in collection" |
| **`15022-T/L-2`** | The move pass uses the calendar only, not the custom | `Worlds47And45_EqualTraceNB` and the world 45 manifest-dates theory | Expected the two world 45 moves, actual `List<Move> []` |
| **`15022-T/L-3`** | `DemoWorkdayRule` ignores the org filter | The rule fact, and `DemoWorkdayRule_EqualsTheSendChecksExpectedWorkdays` for December and May | `MovePassTests.DemoWorkdayRule_…` fails with "Assert.True() Failure" |
| **`15022-T/L-4`** | A closure day is treated as a non-workday | `MovePass_AClosureDay…`, `EveryActivityMonth_CoversEveryExpectedWorkday` for seed 42 (smoke and full), `NoOverrideConfig_Manifest_IsByteIdenticalToPreChangeGolden` | "Assert.True() Failure"; the manifest golden also drifts (15 May to 18 May) |

## The goldens
- **How `golden-legacy-smoke.sql` was captured.** I wrote a temporary fact that ran the legacy-smoke generator (seed 42, 2026-06-15), LF-normalised the output and wrote it to the scratchpad. I copied that file unedited over the golden and deleted the temporary fact before committing.
- **Its diff is 11 lines added and 8 removed, in exactly three blocks, hunks at `:130`, `:152` and `:168`.** The new text is the same as TASK-15022's seed:
  - local profiles: "payroll freezes the plus cap into each month's configuration, but nothing in pay acts on it yet…";
  - customs: "Payroll freezes the customs into each month's proof. The demo's generated activity honours the two paid days off…";
  - HR facts: "Payroll freezes flex membership into each month's proof, and a change of membership cuts the payroll month; nothing settles flex by membership in pay yet…".
  
  No other line changed, so there was no STOP.
- **Did not move:** `golden-legacy-smoke.manifest.json`, `pre-s127-legacy-smoke.*`, `pre-s148-legacy-smoke.sql`, and `DrawFingerprintTests.cs`.
- **`GoldenLegacyPinTests` remark:** I added an "S150 / TASK-15022-T — DELIBERATE REGENERATION" paragraph.

## Re-pinned values (labels in the files)
- **`DanishHolidaysTests`, `// S150 DV-5:`:** `2025-06-05` and `2026-06-05` leave the lists, and 2024 loses its `06-05` row. 2027 changes from 11 to 10.
- **`DanishHolidaysTests`, `// S150 ADR-043 D9:`:** a 2023 row holding Store Bededag (Friday 5 May 2023), and a 5 June check (Grundlovsdag is not a calendar holiday).
- **`AllocatedMonthTests`, `// S150 BC-15:`:** the coverage predicate and the two pinned worlds.

## Census
`git grep -n danish_public_holidays -- tests/StatsTid.Tests.DemoSeed` prints nothing. It had two hits at master, `DanishHolidaysTests.cs:9` and `AllocatedMonthTests.cs:13`. I reworded one comment of mine that had re-created a hit.

## Measured
- **Build:** 0 errors, 146 warnings, against 146.
- **Unit:** 2114 of 2114.
- **DemoSeed:** 202 of 202. That is 182 plus 20 new, and it includes both `DrawFingerprintTests` facts, unedited. At TASK-15022's tip, 177 of 182 passed.
- **New facts, 20:** 7 in `MovePassTests`, 3 in `MovedAbsenceLogTests`, 4 in `DanishHolidaysTests` (one more year row plus three rule rows), and 6 in `AllocatedMonthTests` (two more rows in each of two theories, plus the 24 December fact and the `Fill` fact).
- **Regression `Category!=Docker`:** 186 of 186.
- **GOLDEN-CHECK against `44b587e4`:** lists `docker/postgres/99-demo-seed.sql` (TASK-15022's, already in `3bf50b7d`) and `golden-legacy-smoke.sql` (mine). `DrawFingerprintTests.cs` does not appear.
- **`git diff --stat 3bf50b7d HEAD -- src tools docker frontend`** prints nothing.

## Brief contradictions
- **`AllocatedMonthTests.cs:13`** (the `danish_public_holidays` citation) and **`:11`** (`ApprovalEndpoints.cs:1387-1506`) were stale. The `:27` tolerance citation was stale too: the tolerance is now `AllocationBalance.Tolerance`. I rewrote all three to cite names (`ExecuteSendAsync` steps 5d and 5e, `AllocationBalance`) instead of line numbers.
- **The ledger says "`DanishHolidaysTests` re-pointed"** and lists three "match" cases. The three-row theory became a four-row one (2023 added), so the three cases are now four.

## Declared deviations
- **Renamed:** `NoWorkTime_IsRegisteredOnAnAbsenceDay_OrAWeekend_OrAHoliday` became `…_OrAHoliday_OrACoveredCustomDay`, and its parameters are now (scale, seed, referenceDate). `EveryActivityMonth_CoversEveryExpectedWorkday` kept its name and gained the same parameters.
- **`ComputedHolidays_MatchTheInitSqlSeededRows_Exactly`** became `DemoHolidays_EqualTheCalendarOfAdr043D9_Exactly`, because its premise (the table) is gone.
- **The six direct `Fill` callers need no edit.** TASK-15022 gave `Fill`'s rule parameter a default, so I did not touch them.

## Not built / not checked
- **No Docker-gated test was written or run.** The demo load against TASK-15023's send check, and PIN-1 failing by design, are CI-pending.
- **The tip changed by one amend** (`4913d007` to `0c48eec1`). It reworded one comment and touched no `tools/` file. The mutations were not re-run on `0c48eec1`. I re-ran DemoSeed after the amend (202 of 202), but not Unit or Regression.
- **The full world's 69 moved absences** (29 of them onto the 15 May closure day) have no fact. Only the CI load shows them.
- **The wrap in the real generator has no fact.** The pinned worlds never wrap, so only the pure-function fact covers it.

## Found, not fixed
- **`Program.cs:95`** relabels a move-pass failure as "disjointness", and the current-culture date formatting at `DemoGenerator.cs:78`, `:420`, `:564`, `:587-588`, `:690` and `:777`. Both are TASK-15022's own report items, already carried to TASK-15045.
- **`AllocatedMonthTests` and the new facts do not pin culture.** Only `MovedAbsenceLogTests` does, as `DrawFingerprintTests` does. Low.

## Shortcuts taken
None.

## Gate results
- **Build:** 0 errors, 146 warnings.
- **Unit:** 2114.
- **DemoSeed:** 202.
- **Regression `Category!=Docker`:** 186.
- **GOLDEN-CHECK:** as above, clean.
- **Source diff:** none under `src`, `tools`, `docker` or `frontend`.
- **Census:** nothing.

**Files, all under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-ac6053a286e4a6d00\tests\StatsTid.Tests.DemoSeed\`:**
- `MovePassTests.cs` (new)
- `MovedAbsenceLogTests.cs` (new)
- `DanishHolidaysTests.cs`
- `AllocatedMonthTests.cs`
- `GoldenLegacyPinTests.cs`
- `Golden\golden-legacy-smoke.sql`

The short report copy is at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15022-T-report.md`.
