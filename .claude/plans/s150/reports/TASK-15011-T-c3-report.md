TASK-15011-T-c3-REPORT

## In plain words (for a product manager)

Both reviewers approved cycle 2 with warnings about the test evidence only. This round fixes three of those:
- **A test that could not fail now can.** The "nothing beyond the latest exported month" test never reached the code it was meant to guard, so no mutation could turn it red. It is now seeded so it does reach it.
- **Four saved mutation patches were stale.** They no longer applied to the current code. They are regenerated, and every saved Docker patch is now checked to apply to the new tip.
- **My cycle-2 report quoted code that had changed.** That is corrected below.

No `src` file changed, and no golden moved. The Docker facts are still CI-pending.

## Branch state

- Tip: **`86d8d7e6`**, one commit on top of `e47f4089`: `S150 TASK-15011-T (5a c3): the January-day fact reaches the per-day selection (R-5a-92); the 2 November companion's wrong remark`. Not pushed, not merged.
- `git diff --stat e47f4089 HEAD -- src` is empty. The commit touches two test files.
- Build lock: I waited for other agents. No stale lock, no MSB4166.

## R-5a-92: the "nothing beyond the latest exported month" fact

**The problem, as the reviewers traced it.** `CustomOnSaturday2January_WithNoJanuaryExport_ListsNothing` seeded November and December 2026. The latest exported month was then December, so `examinedUntil` was 1 January 2027, and the custom's 2 January produced no examined day. `SelectExportedMonthsAsync` was never called for it, so L-30 (which mutates the selection's lower bound) could not redden it. No single mutation could.

**The fix: re-seeded, not added beside.**
- I replaced it rather than keeping both. The old premise ("nothing is listed for a month that was never exported") is true by construction and pins nothing.
- **New name:** `CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn`.
- **Seed:** November 2026, December 2026 and January 2027 exported.
- **The write:** the custom on Saturday 2 January 2027, valid from Wednesday 2 December 2026.
- **Expected:** exactly one row, `EXPORTED_MONTH` (2027, 1).
- **Why:** the day's week (Monday 28 December to Sunday 3 January) starts in December, which is exported. A month is selected by the day's own month, plus the later month that settled its week. It is never selected by the week's first day.
- **Weekdays checked:** 2 Jan 2027 is a Saturday, 28 Dec 2026 is a Monday, 2 Dec 2026 is a Wednesday.

**Kind and red conditions (corrected):**
- **F against `3b73556f`:** there the old clip (1 January 2027) dropped the day, so the list is empty and `Assert.Single` fails.
- **N under L-30:** the selection's lower bound becomes the month of the day's week start. The selection for 2 January then reaches back to 1 December, December is exported, and the list is `[(2026, 12), (2027, 1)]`. `Assert.Single` fails.

**L-30's real reds (colour table corrected).** Fable traced two, and I confirm both. The third is the re-seeded fact:

| Fact | Why it is red under L-30 |
|---|---|
| `WriteForExportedMonths_OpenEnded_From2December_ListsJanuaryExportedAhead_NotNovember` | 2 December 2026 is a Wednesday. Its week starts on Monday 30 November, so `lo` becomes 1 November and November is listed. |
| `WriteForExportedMonths_OpenEnded_SelectsEveryExportedMonthFromTheChangesMonth_EvenOneExportedAhead` | 5 July 2026 is a Sunday. Its week starts on Monday 29 June, so June is listed. |
| `CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn` (re-seeded) | as above |

**Is any of them unique to L-30? No.** Each is also red under another mutation:
- The first two are red under L-28 (the open-ended today clip drops the month exported ahead).
- The re-seeded fact is red under L-26, L-27 and L-29, because each drops the 2 January day.

So L-30 has no unique red fact either. Run it in its own CI-M run. It may also redden existing selection facts whose day starts a week in the previous month; I do not claim those.

**The wrong sentence at `HrBackdateWorklistRepositoryTests.cs:1284-1285`.** It said that a wrong lower bound (the week's, not the month's) "would change the list". It is replaced. The fact starts on Monday 2 November 2026, which is its own week start, so it cannot distinguish a month-based from a week-based lower bound; `..._From2December_...` does.

## R-5a-93: the saved Docker patches

I regenerated the four stale patches against the new tip, in a detached worktree. Part 2 had changed those lines.

| Patch | New text |
|---|---|
| L-6 | delete `ids.AddRange(await UpsertAndEmitSettledYearsAsync(conn, tx, employeeId, subject, trigger, ordered, ct));` (now `HrBackdateWorklistRepository.cs:2155`) |
| L-7 | `var trigger = new WorklistTrigger(WorklistTriggerKinds.CustomaryDayChange, Guid.NewGuid(), firstDay[0], actorId);` (`:2107`) |
| L-11 | `var firstExamined = exported.EarliestMonthStart;` (`:2122`, in place of `WeeklyContext.WeekStart(exported.EarliestMonthStart)`) |
| L-12 | `foreach (var export in (await SelectExportedMonthsAsync(conn, tx, employeeId, day, day.AddDays(1), ct)).Where(e => e.Year == day.Year && e.Month == day.Month))` (`:2129`, the call without `today`) |

**`git apply --check` at `86d8d7e6`, every saved Docker patch:**

| Patch | Result |
|---|---|
| L-5 | applies |
| L-6 | applies |
| L-7 | applies |
| L-8 | applies |
| L-9 | applies |
| L-10 | applies |
| L-11 | applies |
| L-12 | applies |
| L-24 | applies |
| L-25 | applies |
| L-26 | applies |
| L-27 | applies |
| L-28 | applies |
| L-29 | applies |
| L-30 | applies |

I also compiled them: L-6, L-7 and L-11 together, and L-12 alone, against `src/Infrastructure`: 0 errors each. L-26 to L-30 were compile-checked together in cycle 2.

The files are `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\task-local-15011-T_L-<n>.at-86d8d7e6.patch`, for n = 5, 6, 7, 8, 9, 10, 11, 12, 24, 25, 26, 27, 28, 29, 30. The older `.at-<sha>` names are removed.

## Report corrections (code quoted before part 2)

My c2 report quoted pre-part-2 code in two places. The current code at `86d8d7e6` is:

- **The boundary-week mutations** (c2 report "R-5a-74", the L-11 / L-12 hunks and the colour table):
  - **L-11 is now** `var firstExamined = exported.EarliestMonthStart;` at `HrBackdateWorklistRepository.cs:2122` (it read `var firstExamined = earliestExport;` at `:2070`; the variable is now the span read's `exported`).
  - **L-12 is now** the `.Where(e => e.Year == day.Year && e.Month == day.Month)` on `await SelectExportedMonthsAsync(conn, tx, employeeId, day, day.AddDays(1), ct)` at `:2129`. It had a `today` argument at `:2076`; the call no longer takes one.
  - Their expected reds are unchanged: only `BoundaryWeek_31March_...`. The `.at-e47f4089` copies were the stale ones, and they are gone.
- **The L-12 hunk and the L-6 / L-7 line numbers** in the c2 report's "hunks for the new ones" list: use the table above. The Orchestrator records the erratum for the earlier reports.

## Gate (tip `86d8d7e6`)

| Step | Result |
|---|---|
| Build `dotnet build StatsTid.sln -m:2` | 0 errors, **146** warnings |
| Unit | **2017/2017** |
| DemoSeed | **180/180** |
| Regression `Category!=Docker` | **186/186** |
| GOLDEN-CHECK | empty |
| `git diff --stat e47f4089 HEAD -- src` | empty |
| `git diff --stat 2ceb514e HEAD -- src` | only `SkemaEndpoints.cs` and `HrBackdateWorklistRepository.cs` (the merged parts 1 to 3) |

`dotnet build-server shutdown` was run. The mutation worktree was removed and pruned.

## Not built / not checked

- **The re-seeded fact is CI-pending, never run.** It compiles. Expected: green on the tip, red on `3b73556f`, and red under L-26, L-27, L-29, L-30.
- **The mutation reds are predicted from reading the code, not observed.** No Docker here.
- **Brief contradictions:** none. **Declared deviations:** none. **Found, not fixed:** nothing new. **Shortcuts taken:** none.

Report file: `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15011-T-c3-report.md`