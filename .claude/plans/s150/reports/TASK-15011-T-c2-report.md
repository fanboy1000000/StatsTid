TASK-15011-T-c2-REPORT

## In plain words (for a product manager)

This is the cycle-2 round for the test pass of the customary-day writer. It covers the reviewers' warnings (R-5a-74 to R-5a-79) and the new canonical worklist order the backend agent added (R-5a-72). Part 3 below covers the data-bound export clip (R-5a-80, R-5a-89).

- **One more real-world case is pinned.** A custom on 31 March is paid by April, because April's opening week (Mon 30 March to Sun 5 April) holds that day.
- **Every Unit case now has proof it can fail.** All 24 cases of the overlay file have a named mutation or a stated reason. Eleven new local mutations were run (nine for the overlay, two for the comparer), and each turned the intended facts red.
- **A new completeness check covers every member of the configuration**, not only the nine new ones. If someone adds a member and forgets to copy it in the overlay, a test goes red.
- **The worklist row order is pinned three ways:**
  - the comparer itself (Unit);
  - the Skema save (Docker);
  - the customary-day writer (Docker).
- **The merge of `s150-15011-c2` is clean.**
- **Gate, local:** build 0 errors / 146 warnings, Unit 2017/2017, DemoSeed 180/180, Regression `Category!=Docker` 186/186. The golden check is empty. The `src` diff against `2ceb514e` is exactly the two merged files.
- **Nothing Docker was run (no Docker here).** All the new Docker facts compile. Their expected results are listed below, and two of them rest on fixture assumptions I could not run.

## Branch state

| Commit | What |
|---|---|
| `2ceb514e` | start of cycle 2 |
| `f8077069`, `e52c11c6` | R-5a-74, R-5a-77 and R-5a-79 facts (the second fixes a compile error) |
| `3b73556f` | the backend's canonical-order fix (from `s150-15011-c2`) |
| `cdc1e393` | **the merge commit**: `git merge --no-ff s150-15011-c2` made no conflict |
| `3c7e3a68` | the ordering facts |
| `cec6993d` | **the Part 3 merge commit**: `git merge --no-ff s150-15011-c3` |
| `295f6bb8`, `e47f4089` | the Part 3 facts (**the final tip is `e47f4089`**) |

- `git diff --stat 2ceb514e HEAD -- src` shows only `SkemaEndpoints.cs` (14) and `HrBackdateWorklistRepository.cs` (147, the merged parts 1 to 3).
- I did not push or merge.
- Build lock: I waited many times because another agent held it. No stale lock, no MSB4166.

## R-5a-74: the boundary week (Docker, CI-pending)

**New fact in `CustomaryDayWorklistTests`:**
`BoundaryWeek_31March_IsPaidByApril_ListsAprilWithTheDayAsEffectiveFrom`, kind F.
- **Setup:** a single-date custom on Tuesday 31 March 2026, valid from Thursday 1 January 2026. The employee's only exported month is April 2026. April's opening week is Monday 30 March to Sunday 5 April, which holds 31 March.
- **Expected:**
  - Exactly one row, `EXPORTED_MONTH` 2026-4.
  - One trigger, of the write's own CREATED event.
  - `EffectiveFrom` 2026-03-31.
  - No March row, because March is not exported. No settled-year row, because nothing is settled.
- **Spec basis:** S145 R5(a) and R-D24.
- **Weekdays checked:** 31 Mar 2026 is a Tuesday; 30 Mar is a Monday; 5 Apr is a Sunday.
- **Red on `f717007d`:** no customs write lists anything, so the single-row assertion fails on an empty list.

**Two Docker mutations, patches saved, not run.** Both apply cleanly (checked in a detached worktree). L-12 was also compiled; L-11 is a one-token change that was not separately compiled.
- **L-11:** `HrBackdateWorklistRepository.cs:2070`, `var firstExamined = earliestExport;`.
  - Expected red: only `BoundaryWeek_31March_...`. 31 March is never examined, so the list is empty.
- **L-12:** `HrBackdateWorklistRepository.cs:2076`, `foreach (var export in (await SelectExportedMonthsAsync(...)).Where(e => e.Year == day.Year && e.Month == day.Month))`.
  - Expected red: only `BoundaryWeek_31March_...`. 31 March selects March, which is not exported.
- **Colour table:** L-11 and L-12 redden the same one fact, so neither has a unique red fact. Run them in separate CI-M runs. No other fact has a week that crosses a month, so nothing else turns red.

## R-5a-75: mutation evidence for all 24 Unit cases (`ProfileOverlayLocalSettingsTests`)

All kind N. Mutations run locally at `e52c11c6`. Each failure quote comes from that run.

New local mutations. The files are `ConfigResolutionService.cs` unless noted.

| Id | Change | Red facts | One quoted failure |
|---|---|---|---|
| L-13 | drop `FlexPlusCapHours = profile.FlexPlusCapHours,` | `OnlyThis(FlexPlusCapHours)`, `AllNineSet`, 8 ThisMemberNull | `Expected: "11.25" Actual: "null"` |
| L-14 | drop `FlexDailyCreditCapHours` | `OnlyThis(FlexDailyCreditCapHours)`, `AllNineSet`, 8 ThisMemberNull | `Expected: "3.75" Actual: "null"` |
| L-15 | drop `FlexAboveCapAction` | `OnlyThis(FlexAboveCapAction)`, `AllNineSet`, 8 ThisMemberNull | `Expected: "ABOVE_CAP_ACTION_VALUE" Actual: "null"` |
| L-16 | drop `FlexLeavingAction` | `OnlyThis(FlexLeavingAction)`, `AllNineSet`, 8 ThisMemberNull | `Expected: "LEAVING_ACTION_VALUE" Actual: "null"` |
| L-17 | drop `PaidAbsenceCreditBasis` | `OnlyThis(PaidAbsenceCreditBasis)`, `AllNineSet`, 8 ThisMemberNull | `Expected: "CREDIT_BASIS_VALUE" Actual: "null"` |
| L-18 | Wednesday's window read from Thursday's columns | `OneWeekdayPair_YieldsOneWindowForThatWeekday`, `OnlyThis(OfficeHours)`, `AllNineSet`, 8 ThisMemberNull | `Expected: …"Wednesday 09:00-17:00"… Actual: …"Wednesday 07:00-15:00"…` |
| L-19 | `CentralAgreementConfigs.cs`: AC/OK24 compiled config sets `FlexPlusCapHours = 40m` | `TheCompiledCentralConfigurations_CarryNoneOfTheNine` only | `AC/OK24 carries FlexPlusCapHours: 40` |
| L-20 | `LocalAgreementProfile.cs`: add a property `FlexTestExtra` | `TheEighteenColumnsAndNineMembers_AreTheCompleteSet` only | `Expected: […"FlexSettlementPeriod", "OfficeHoursFriEnd"…] Actual: […"FlexSettlementPeriod", "FlexTestExtra", "OfficeHoursFriEnd"…]` |
| L-21 | drop `MinimumRestHours = baseConfig.MinimumRestHours,` (a member that is none of the nine) | the new completeness fact `TheOverlay_CarriesEveryMember_ExceptTheNineLocalOnlyOnes` only | `The overlay changed: MinimumRestHours` |

Earlier mutations L-1 to L-4 (cycle 1) are unchanged.

**The table of all 24 cases.**

| # | Case | Kind | Proving mutation |
|---|---|---|---|
| 1 | `OnlyThis(FlexSettlementPeriod)` | N | L-2 |
| 2 | `OnlyThis(FlexCapTestPeriod)` | N | L-2 |
| 3 | `OnlyThis(FlexPlusCapHours)` | N | **L-13** |
| 4 | `OnlyThis(FlexMinusCapHours)` | N | L-1 |
| 5 | `OnlyThis(FlexDailyCreditCapHours)` | N | **L-14** |
| 6 | `OnlyThis(FlexAboveCapAction)` | N | **L-15** |
| 7 | `OnlyThis(FlexLeavingAction)` | N | **L-16** |
| 8 | `OnlyThis(OfficeHours)` | N | L-3 (also L-18) |
| 9 | `OnlyThis(PaidAbsenceCreditBasis)` | N | **L-17** |
| 10-17 | `ThisMemberNull` x 8 (all but `FlexMinusCapHours`) | N | L-1 (each of the 8 reds), L-13 to L-17, L-3 and L-18 |
| 18 | `ThisMemberNull(FlexMinusCapHours)` | N | L-2 (its "other eight" include the broken `FlexCapTestPeriod`). Its own null assertion cannot fail under L-1, and no mutation reddens it uniquely. |
| 19 | `AllNineSet_EachMemberHoldsItsOwnValue` | N | L-1, L-2, L-3, L-13 to L-18 |
| 20 | `OneWeekdayPair_YieldsOneWindowForThatWeekday` | N | **L-18** |
| 21 | `ABaseConfigurationValue_IsNotInherited_TheNineAreLocalOnly` | N | L-4 |
| 22 | `TheCompiledCentralConfigurations_CarryNoneOfTheNine` | N | **L-19** (a `src` change in `SharedKernel`, a real one) |
| 23 | `TheEighteenColumnsAndNineMembers_AreTheCompleteSet` | N | **L-20** |
| 24 | `TheOverlay_CarriesEveryMember_ExceptTheNineLocalOnlyOnes` (new, R-5a-77) | N | **L-21** |

Cases 10-17 and 18 are the nine ThisMemberNull rows. Case 18 is the one that stays green under L-1. No case needed a reclassification to R.

## R-5a-76: L-6 and L-7 (the colour table)

L-6 and L-7 redden the same four facts: `CreateWithdrawReinstate_...`, `RecurringCustom_...`, `AgreementScopedCustom_...` and `VoidANotYetStartedCustom_InsideASettledYear_...`. They differ only in which assertion fails first. **Neither has a unique red fact. Run them in separate CI-M runs.** Under L-6 the row-count assertion fails first and would hide L-7's event-id assertion if both were applied. Both patches are kept.

## R-5a-77: overlay completeness over every member

`TheOverlay_CarriesEveryMember_ExceptTheNineLocalOnlyOnes`, modelled on `PositionOverrideMergeCompletenessTests`:
- **Base:** every public property of `AgreementRuleConfig` is set to its own non-default value. Numbers and text differ per member, so a member copied from another is caught. The nine local-only ones are set too, so inheriting one would show.
- **Part 1:** over a profile that sets nothing, the result equals the base on every member except the nine, which are null.
- **Part 2:** over a profile that sets the four columns the overlay legitimately replaces, exactly those four take the profile's values and every other member still equals the base.
- **The four replaced members**, listed explicitly and justified from `ConfigResolutionService.cs:264-300`: `WeeklyNormHours`, `MaxFlexBalance`, `MaxOvertimeHoursPerPeriod` and `OvertimeRequiresPreApproval`. Each is set only when the profile's column is set, else kept from the base.
- **Proof:** L-21 (above).

## R-5a-79: wording

- `CustomaryDayVoidTests.cs`: 24 December 2027 is now "Friday" (24 Dec 2026 is a Thursday, plus 365 days).
- `CustomaryDaysTests.cs:20`: now says four writes, and names the void facts in `CustomaryDayVoidTests`.

## R-5a-72: the ordering facts (merge `cdc1e393`)

The expected values come from the ruling: the settled years by entitlement type (ordinal), then year, and the exported months first.

**1. Unit `WorklistRowOrderTests`** (kind N, 2 tests, green locally):
- `TheTypeIsComparedOrdinally_CapitalZBeforeLowercaseA`.
  - `("Z",1)` before `("a",1)`, and the reverse is positive.
  - **L-22:** the type compared with `StringComparison.InvariantCultureIgnoreCase`.
  - Red: this test. The failing assertion message is "Z (code 90) must sort before a (code 97)."
- `TheTypeDecidesFirst_ThenTheYear`.
  - `("SPECIAL_HOLIDAY",2025)` before `("VACATION",2023)`, and `("VACATION",2023)` before `("VACATION",2024)`. Equal pairs compare 0. Sorting gives `[SPECIAL_HOLIDAY 2025, VACATION 2023, VACATION 2024]`.
  - **L-23:** the year compared before the type.
  - Red: this test. Failure: `Expected: True Actual: False`.

**2. Docker `SkemaSaveWorklistOrderTests.SettledYearsOfTwoTypes_ListedInCanonicalOrder_NotInRequestOrder`** (kind F, new file, based on `QuotaUseWriterTestBase`):
- **Setup:** an HK employee. VACATION 2025 and SPECIAL_HOLIDAY 2024 are both settled `YEAR_END` by SQL. One save posts VACATION on Tue 10 Mar 2026 and then SPECIAL_HOLIDAY_ALLOWANCE on Wed 11 Mar 2026.
- **Expected:** the `BackdateWorklistRowCreated` events on `employee-{emp}`, ordered by `outbox_id`, come out `SPECIAL_HOLIDAY-2024` then `VACATION-2025`.
- **Red before the fix:** the save listed its years in request order (VACATION first).
- **Docker mutation L-24:** `SkemaEndpoints.cs:3568-3569`, the sort removed (`foreach (… in settledReports)`). Expected red: this fact only.

**3. Docker `CustomaryDayWorklistTests.TwoSettledYearsOfDifferentTypes_AreAppendedInCanonicalOrder_AfterTheExportedMonth`** (kind N):
- **Setup:** one employee with March 2026 exported, (VACATION, 2025) settled with boundary 2026-12-31, and (SPECIAL_HOLIDAY, 2024) settled with boundary 2026-04-30.
- **The write:** a custom for Wed 11 March 2026 reaches all three.
- **Expected:** the events come out `EXPORTED_MONTH 2026-3`, `SETTLED_YEAR SPECIAL_HOLIDAY-2024`, `SETTLED_YEAR VACATION-2025`.
- **Docker mutation L-25:** `HrBackdateWorklistRepository.cs:2143`, `OrderBy` becomes `OrderByDescending`. Expected red: this fact only.
- It is a pin, not F: the old writer also appended in type order (as you said, only a reversal shows a difference).
- To support it I added an optional `entitlementType` parameter (default VACATION) to `SeedSettledYearAsync`, and a `WorklistEventOrderAsync` helper, in `CustomaryDayWriteTestBase`.

**4. The optional two-transaction deadlock fact: not built.**
- It cannot be made deterministic with the held-lock pattern. That pattern observes a wait on an advisory lock (`pg_locks`) at a request's first statement.
- The lock here is a row lock on a worklist row, taken in the middle of two requests' later upserts. The tests have no way to pause either server route between its first and second upsert.
- Any version would depend on timing.
- The ordering facts 2 and 3 pin the order directly instead.
- The one-row NEW-row case is not pinned, as instructed.

### Colour table for the new Docker mutations

| Mutation | Setup path | Assertion path | Unique red | Same-path CI-M2 mutations |
|---|---|---|---|---|
| L-11 | create route, customs hand-off, exported-month selection | row list | `BoundaryWeek_31March_...` (shared with L-12, no unique red between them) | none |
| L-12 | same | same | same fact | none |
| L-24 | `SkemaSaveWorklistOrderTests` setup: Skema save into two settled years | outbox event order | that fact | none |
| L-25 | create route, settled-year upsert | outbox event order | the customs order fact | none; separate from L-6 and L-7 (different assertion) |

All Docker patches are in `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\`, named `task-local-15011-T_L-<n>.at-e47f4089.patch` for n = 5, 6, 7, 8, 9, 10, 11, 12, 24, 25, 26, 27, 28, 29, 30 (the last five are Part 3). The source patches `15011-T_L-<n>.patch` also exist for n = 1 to 30.

The hunks for the new ones:
- L-11: `-var firstExamined = WeeklyContext.WeekStart(earliestExport);` / `+var firstExamined = earliestExport;`.
- L-12: `foreach (var export in await SelectExportedMonthsAsync(conn, tx, employeeId, day, day.AddDays(1), today, ct))` becomes `…(await SelectExportedMonthsAsync(...)).Where(e => e.Year == day.Year && e.Month == day.Month)`.
- L-24: `foreach (var (reportType, reportYear, revaluedEventId, from) in settledReports` plus its `.OrderBy(...)` line becomes `… in settledReports)`.
- L-25: `.OrderBy(s => (s.EntitlementType, s.EntitlementYear), WorklistRowOrder.SettledYears)` becomes `.OrderByDescending(…)`.

## Measured / Gate (after the merge of part 1, at `3c7e3a68`)

- **Build:** 0 errors / **146** warnings. This was the full build at the merged tip; a later incremental build printed 0 warnings because no project recompiled.
- **Unit:** **2017/2017**. That is 1991 base, plus 23 from cycle 1, plus 1 for the completeness fact, plus 2 for the comparer.
- **DemoSeed:** 180/180.
- **Regression `Category!=Docker`:** **186/186**.
- **GOLDEN-CHECK:** empty.
- **`git diff --stat 2ceb514e HEAD -- src`:** only the merged `SkemaEndpoints.cs` and `HrBackdateWorklistRepository.cs`.
- `dotnet build-server shutdown` was run. The mutation worktrees were removed and pruned.

## Brief contradictions

None. As ruled, the earlier contradiction 3 (the boundary "valid from today") is dropped: the binding rule is `valid_from > today`, so a custom from today has started, and my pin already follows it.

## Declared deviations

- `CustomaryDayWriteTestBase.SeedSettledYearAsync` gained an optional parameter (existing callers unchanged).
- I put the new Skema-save fact in its own file, `Skema/SkemaSaveWorklistOrderTests.cs`, because it needs `QuotaUseWriterTestBase`.

## Not built / not checked

- **Every new Docker fact is CI-pending, never run:** `BoundaryWeek_31March_...`, `TwoSettledYearsOfDifferentTypes_...`, `SettledYearsOfTwoTypes_ListedInCanonicalOrder_...`. All compile. Expected result: green on the tip.
- **Fixture assumptions I could not run** (the first two are in the Skema-save fact; the third is in the customs-order fact):
  - **(a)** A Skema save of Wed 11 March 2026 as `SPECIAL_HOLIDAY_ALLOWANCE` falls in entitlement year 2024 for the HK employee. This follows the resolver's rule that the taking window opens on 1 May. If the year differs, the SPECIAL_HOLIDAY row does not appear and the fact fails visibly on the actual list.
  - **(b)** Booking into a settled SPECIAL_HOLIDAY year works with no pre-seeded balance row. This follows the existing VACATION "no balance row" fact.
  - **(c)** For the customs-order fact, a SPECIAL_HOLIDAY settlement is selected by the date rule for 11 March 2026 (inside the taking window, on or before its boundary).
- The optional deadlock fact (see above).
- Still not pinned, by design: missing rows where customs precedence or the employment window would exclude an employee.

## Found, not fixed

Nothing new in `src`. The MAO NOTE stays found-not-fixed.

## Shortcuts taken

None.

---

# Part 3: R-5a-80 / R-5a-89, the data-bound export clip

## In plain words (for a product manager)

Nothing in the product stops a month that has not begun from being sent, approved and exported. On Wednesday 2 December 2026, January 2027 can already be paid. The worklist used to stop at the end of the current month, so a change reaching that January was not listed, and HR missed a paid month. The backend now bounds the search by the employee's own export records. The tests:
- **Three existing Docker facts encoded the old premise.** Each asserted that a month exported ahead is NOT listed. They are re-pinned to the new rule, with the old and new values recorded below.
- **New facts pin the new rule at three places:** the repository, the customary-day writer, and the employee-profile PUT.
- **Five Docker mutations are saved with their expected reds.** They are not run, because Docker is unavailable here.
- **Gate, local:** build 0 errors / 146 warnings, Unit 2017/2017, DemoSeed 180/180, Regression `Category!=Docker` 186/186, golden check empty.

## The merge

`git merge --no-ff s150-15011-c3` made **merge commit `cec6993d`**. There was no conflict. It changed only `HrBackdateWorklistRepository.cs` (+59 / -36).

Branch tip: `e47f4089`. The commits since the merge are:
- `295f6bb8`: the re-pins and the new facts.
- `e47f4089`: replaces one `Assert.Equal(1, ids.Count)` with `Assert.Single(ids)`. xUnit's analyzer had added a 147th build warning; this restores 146.

`git diff --stat 2ceb514e HEAD -- src` shows only `SkemaEndpoints.cs` (14) and `HrBackdateWorklistRepository.cs` (147, the merged parts 1 to 3).

## R-5a-89 item 1: the three re-pinned facts (each labelled `// S150 R-5a-80:`)

Expected values come from R-5a-80 and the existing selection rule: an open-ended write from a month lists every exported month from that month on. Nothing refuses an early send.

| | Old | New | What changed and why |
|---|---|---|---|
| (a) `HrBackdateWorklistRepositoryTests` | `WriteForExportedMonths_OpenEnded_SelectsThroughCurrentCopenhagenMonth_NotBeyond`. Exports 2026-6, 2026-7, 2026-8 and 2999-1; open-ended from 5 Jul 2026. Asserted 2 rows, `(2026,7), (2026,8)`; the 2999-1 export "pins the clip". | `WriteForExportedMonths_OpenEnded_SelectsEveryExportedMonthFromTheChangesMonth_EvenOneExportedAhead`. Same seeds. Asserts **3** ids and rows `(2026,7), (2026,8), (2999,1)`. June is still not listed (before the change's month). | The docstring is rewritten. The Copenhagen-versus-UTC paragraphs are gone because the selection no longer reads a clock. The pinned instant stays only to show the answer does not depend on it. The `LastEveningOfJuly...` constant's remark and its cref are updated. |
| (b) `HrBackdateWorklistRepositoryTests` | `WriteForExportedMonths_OpenEnded_ClipIsNotWidenedIntoNextMonth`. Exports 2026-7, 2026-8 and 2026-9; open-ended from 5 Jul. Asserted `(2026,7), (2026,8)`. The test also asserted that 31 Aug 2026 is a Monday. | **Renamed, kept as a distinct fact:** `WriteForExportedMonths_OpenEnded_ListsTheNextMonthExportedAhead_WithTheCurrentOnes`. Asserts `(2026,7), (2026,8), (2026,9)` and the ids equal the rows. | Its subject, the clip, is gone. I kept it rather than folding it into (a): it pins the realistic case, the NEXT month exported ahead, beside (a)'s far-future 2999. The Monday premise assertion is dropped because it only supported "not widened". |
| (c) `ScheduledProfileChangeEndpointTests` | `PUT_FutureDated_InALaterMonth_RaisesNoWorklistRows`. Clock Wed 12 Mar 2025; exports Mar and May 2025; PUT dated Mon 12 May 2025. Asserted no `EXPORTED_MONTH` rows. | `PUT_FutureDated_InALaterMonth_ListsTheMonthExportedAhead_NotTheEarlierOne`. Asserts exactly one row, `(2025, 5)`, with one trigger of kind `PROFILE_CHANGE` and `effectiveFrom` `2025-05-12`. March 2025 is not listed. `SETTLED_YEAR` stays empty. | The docstring is rewritten: the old "structurally excludes a later month" remark is replaced by the new rule. I added a premise assertion that `F.AddMonths(2)` is 12 May 2025. This is the report's fixture (b1). |

**Red conditions of the re-pinned and new repository facts.** They are red on `3b73556f`, where the clip drops the early month. Mutation L-28 reproduces that.

## R-5a-89 item 2: the new facts

The weekdays were checked with `date -d`: Wed 2 Dec 2026, Mon 30 Nov 2026, Thu 31 Dec 2026, Sat 2 Jan 2027, and Wed 12 Mar 2025 and Mon 12 May 2025. The week Mon 28 Dec 2026 to Sun 3 Jan 2027 has its Sunday in January, so January 2027 settles it (S145 R5(a)).

**(a) New class `CustomaryDayWorklistAheadTests`** (clock Wed 2 Dec 2026, through a new `HostClock` override in `CustomaryDayWriteTestBase`):
- `CustomOnSaturday2January_WithJanuaryExportedAhead_ListsJanuary`, **kind F**.
  - Exports: November 2026 and January 2027.
  - A custom for Sat 2 Jan 2027, valid from Wed 2 Dec 2026.
  - **Expected:** exactly one row, `EXPORTED_MONTH` (2027, 1), with one trigger. The trigger has kind `CUSTOMARY_DAY_CHANGE`, the CREATED event's id, `EffectiveFrom` 2027-01-02 and the actor. Nothing for November and nothing settled.
  - **Red on `3b73556f`:** the examined days stop at 1 Jan 2027, so the list is empty.
- `CustomOnSaturday2January_WithNoJanuaryExport_ListsNothing`, **kind R**.
  - Exports: November and December 2026.
  - The same custom lists no `EXPORTED_MONTH` row. January was never exported, and a January day never selects December.
  - It is green on `3b73556f` too, because the old clip also ended on 1 Jan 2027.

**(b2) Repository level**, in `HrBackdateWorklistRepositoryTests`:
- `WriteForExportedMonths_OpenEnded_From2December_ListsJanuaryExportedAhead_NotNovember`, **kind F**.
  - Exports: Nov 2026 and Jan 2027; clock Wed 2 Dec 2026.
  - An open-ended write from 2 Dec 2026 gives one id and rows `[(2027, 1)]`.
  - Red on `3b73556f`: zero rows.
- `WriteForExportedMonths_OpenEnded_From2November_ListsNovemberAndJanuary_NothingForTheUnexportedDecember`, **kind F**. This is the report's optional companion.
  - From 2 Nov 2026, the rows are `[(2026,11), (2027,1)]`. Nothing for the unexported December.
  - Red on `3b73556f`: only `[(2026,11)]`.

**(b1)** is the re-pinned (c) above.

## R-5a-89 item 3: the Docker task-local mutations (patches saved, not run)

All five patches apply together and compile (checked in a detached worktree at `295f6bb8`). Each is saved as `task-local-15011-T_L-<n>.at-e47f4089.patch` in `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\`. The reds below are predicted from the code, not observed.

| Id | Change | Facts expected red |
|---|---|---|
| **L-26** (m1) | the customs loop clipped at today again: `Earlier(toExclusive, FirstDayOfNextMonth(today))` | `CustomOnSaturday2January_WithJanuaryExportedAhead_ListsJanuary` only |
| **L-27** (m2) | `var examinedUntil = exported.LatestMonthStart;` (an exclusive end one month early) | that same fact, plus every customs fact whose latest export is the month holding the day: `CreateWithdrawReinstate_...`, `RecurringCustom_...`, `AgreementScopedCustom_...`, `TwoSettledYearsOfDifferentTypes_...`. Their March 2026 world drops its March day. |
| **L-28** | the open-ended branch clipped at today again (`hi = FirstDayOfNextMonth(CopenhagenBusinessDate.Today(_timeProvider))`; the selection method loses `static` so it can read the provider) | (a) `..._EvenOneExportedAhead`, (b) `..._ListsTheNextMonthExportedAhead_...`, (b2) `..._From2December_...`, the optional companion `..._From2November_...`, and (c) `PUT_FutureDated_InALaterMonth_ListsTheMonthExportedAhead_...` |
| **L-29** (m3) | the span read returns the earliest month as the latest (`GetFieldValue<DateOnly>(0)` twice) | the same new customs fact, plus `RecurringCustom_...` (March 2025 and March 2026 exported: the 2026 month is dropped) |
| **L-30** | in the shared per-day selection, `lo` is taken from the day's week-start month, so a January day reaches back into December | `CustomOnSaturday2January_WithNoJanuaryExport_ListsNothing`. It may also redden existing selection facts whose day starts a week in the previous month; that is not claimed to be unique. |

L-30 has a purpose beyond the three the Orchestrator named: it is the only mutation that turns the kind-R fact red.

**Colour table**

| Pair or group | Shares its only red? |
|---|---|
| L-26 and L-29 | **Yes.** Each reddens `CustomOnSaturday2January_WithJanuaryExportedAhead_ListsJanuary`. L-29 adds `RecurringCustom_...`, but that fact is also red under L-27. So **neither L-26 nor L-29 has a unique red fact.** Run L-26, L-27 and L-29 in separate runs. |
| L-27 | Its extra reds (`CreateWithdrawReinstate_...`, `AgreementScopedCustom_...`, `TwoSettledYearsOfDifferentTypes_...`) belong to no other of these mutations, so it has unique reds. It also shares the new customs fact with L-26 and L-29. |
| L-28 | Unique. Nothing else touches the open-ended branch, and the per-day customs selection is bounded, so the customs facts stay green. |
| L-30 | Unique red: the kind-R fact. |

**What this shows about the customs-loop bound.**
- **Direction.** L-26, L-27 and L-29 each break the examined-days bound in a different direction: restore the clock, cut a month short, mis-read the latest month. All three drop the same single row, so the one new customs fact catches all of them.
- **No upper-bound fact.** No fact can turn red because the bound is too wide. A wider bound examines days that select nothing, so any wider bound is exact too. This is the reason the kind-R fact exists only to pin the selection's exactness.

## Part 3 gate (tip `e47f4089`)

| Step | Result |
|---|---|
| Build `dotnet build StatsTid.sln -m:2` | 0 errors, **146** warnings. The first run at `295f6bb8` gave 147, from the xUnit analyzer on `Assert.Equal(1, ids.Count)`; fixed in `e47f4089`. |
| Unit | **2017/2017** (unchanged: no Unit fact added) |
| DemoSeed | 180/180 |
| Regression `Category!=Docker` | **186/186** |
| GOLDEN-CHECK | empty |
| `git diff --stat 2ceb514e HEAD -- src` | only `SkemaEndpoints.cs` and `HrBackdateWorklistRepository.cs` |

`dotnet build-server shutdown` was run. The mutation worktree was removed and pruned. Build lock: I waited, with no stale lock.

## Part 3: not built / not checked

- **Every Docker fact in Part 3 is CI-pending and was never run.** That covers the two new customs facts, the three re-pinned facts and the two new repository facts. All compile. Expected result: green on the tip, red on `3b73556f` except the kind-R fact.
- **The mutation reds are predictions** from reading the code, not observations. The patches compile.
- **Fixture assumption:** the customs facts assume the STY01/HK employee seeded by `SeedPersonAsync` (membership open from the start of time) stays covered on Sat 2 Jan 2027. That follows the coverage rule the earlier facts already rely on.
- **Not done, by design:** no mutation turns a too-wide examined-day bound red (see above). The c3 report's "Found, not fixed 2" (the dead `today` argument in the customs routes, the stale remarks) is the Backend's and is not a test matter.
- **Brief contradictions:** none. The cycle-1 contradiction 3 stays dropped.

Report file: `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15011-T-c2-report.md`