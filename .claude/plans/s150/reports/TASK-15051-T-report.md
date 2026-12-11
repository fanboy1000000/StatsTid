<!-- 2026-12-10T23:34:28.707Z -->
TASK-15051-T-REPORT

**Result:** My Docker facts and all three re-pinned reds are green at my tip on a local PostgreSQL 16 cluster (162 of 162 in the final run), and the gate is green. Every Docker fact is CI-pending, and CI-W2 is the run of record.

The tip is `ecfeebe3` on branch `worktree-agent-a2f0eb360e7d369fa`, on top of `cc602a52`. It is 7 commits, all starting `S150 TASK-15051-T` and signed with my own harness line. 15 files changed, all under `tests/**`. Nothing is merged or pushed.

The report is also at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15051-T-report.md`. The mutation patches are `L1.patch` to `L9.patch` and `M39.patch` in `...\scratchpad\t15051\`.

## First action
- `git log --oneline -3` printed `cc602a52`, `9a984ca9`, `3f166866`. `git status --short` printed nothing.
- I did not merge master.

## Facts, in the brief's order
Kind F means the fact is red on the merge base `3f166866`; I ran them there. Kind R means green on the base. Class names are contract.

**Fact 1: `Payroll/CustomaryDayRederivationTests`** (4 facts, kind F except (d)). It runs on `Qual284PayrollFixture`: the real Backend, the real Payroll host and the real Rule Engine. The booked vacation is stored by SQL, because that host has no rule-engine stub, so a Skema save is not available. Every change goes through its writer.
- **(a) `CustomOverAVacation_RederivesTheUseToZero_AndPayStopsPayingItAsVacation`.**
  - A 7.40 h vacation is booked on Thursday 24 December 2026 (stored 1.0000, the year's `used` 1.0).
  - The whole-day `GIVEN_TO_ALL` custom is created. The use goes 1.0000 to 0 and `used` goes to 0.
  - There is exactly one `EntitlementBalanceRevalued`: `CUSTOMARY_DAY_CHANGE`, `usedDelta` -1.0, replacement 0.
  - Its `triggeringProfileEventId` equals the write's own `CREATED` event id. This pins declared deviation 3.
  - Payroll for December then has no `ABSENCE_CALC` line and no vacation export line, and `ClippedAbsences` names (24 December, `VACATION`, 7.40, 0).
  - The pay half is kind R on the base, because payroll has credited customs since TASK-15043. It is asserted so the two halves are shown to agree.
- **(b) `WithdrawingTheCustom_BringsTheUseBackToOne`.** Withdrawing from 24 December brings the use back to 1.0000 and `used` to 1.0, with a second event naming the `WITHDRAWN` event (`usedDelta` +1.0).
- **(c) `VoidingANotYetStartedCustom_BringsTheUseBackToOne`.** The custom is valid from 1 December against a host clock of 6 July. Voiding it brings the use back to 1.0000 and `used` to 1.0, with a second event naming the `VOIDED` event.
- **(d) `OfficeHoursBasisFromBeforeTheDay_RederivesAThreeSevenVacationToSixTwentyTwoHundredths`.**
  - A 3.70 h vacation on Monday 1 June counts 0.5000.
  - The profile then sets `OFFICE_HOURS` with a Monday window 08:00-14:00 from 4 May, and the use goes to 0.6167.
  - `used` goes to 0.6167, with one event: `CONFIG_PUBLISHED`, `usedDelta` 0.1167.
  - Which of the two I prove: both halves end to end, the local-profile writer's re-derivation reading TASK-15050's planned figure.
  - It is kind R, not F. It is green on `3f166866`, because that profile writer already re-derived and the planned figure is TASK-15050's.

**Fact 2: `Payroll/ReplayAfterLiveEditsTests`** (4 facts, M-39's fact). It uses `FlexRecordingWorld`: the real Backend for the writers, the real Payroll host with the real Rule Engine, and `ReplayAsync` on the host's own service.
- The month is HK, June 2026.
  - It has a Monday-to-Friday 08:00-16:00 window.
  - It has a `FROM_TIME` 12:00 custom on Friday 19 June, which credits 4.00 h.
  - 7.40 h is worked on every weekday except Friday 12 and Friday 19 June.
- By hand the closing is 148.00 + 4.00 - 162.80 = **-10.80**. The recorded month matched this exactly.
- After recording, three writers act: a whole-day custom on the empty 12th, HR takes the person off the scheme from 22 June, and the Friday window is cut to 08:00-14:00 from 1 June.
- **Headline `ReplayOfARecordedMonth_AfterLiveEditsToCustomsMembershipAndOfficeHours_ReproducesIt`:**
  - It asserts the replay equals the recorded month as full canonical JSON, with manifest ids.
  - It asserts the stored marker `monthly-norm-v1` is unchanged.
  - Kind N for the customs half under M-39. Kind R for the membership and office-hours halves.
- Three non-vacuity facts (kind R) apply each edit before recording instead:
  - `NonVacuity_TheClosureRecordedBeforeTheMonth_MovesTheClosingToMinus340`: closing -3.40, by hand 148 + 7.40 + 4 - 162.80.
  - `NonVacuity_TheShorterFridayRecordedBeforeTheMonth_MovesTheClosingToMinus1280`: closing -12.80.
  - `NonVacuity_TheLeaveRecordedBeforeTheMonth_EndsTheMonthInAnExit`: a `LEFT_SCHEME` exit appears.

**Fact 3: `Config/CustomaryDayFromTimeValidationTests`** (13 facts). It uses `FlexRecordingWorld`. Every refusal is asserted date-free, exact in field and code, and to have written nothing.
- Direction 1, create, kind F:
  - `Create_SingleDateFromTime_OnAFridayWithNoWindow_Refused400_OnPartFromTime`: 400 `OFFICE_HOURS_WINDOW_MISSING` on `PartFromTime`.
  - `Create_RecurringFromTime_WithWindowsOnlyMondayToThursday_Refused400`.
  - `Create_FromTime_WhereTheOrganisationHasNoProfileAtAll_Refused400`.
  - `Create_ClosureDayFromTime_OnAFridayWithNoWindow_Refused400`: both kinds are checked.
  - `Create_FromTime_WhereTheFridayWindowIsOffWholeMinutes_CountsAsNoWindow_Refused400`: profile seeded by SQL, because the writer refuses `NOT_WHOLE_MINUTE`.
  - `Create_RecurringFromTime_WeekendOccurrenceWithNoProfileInForce_Refused400_TheOnlyGap` (deviation 6): Saturday 6 June 2026 has no profile in force and every other occurrence is covered. Starting after the gap gives 201.
- Direction 1, create, kind R:
  - `Create_SingleDateFromTime_OnAMondayWithAWindow_Created201`.
  - `Create_RecurringFromTime_WithAllFiveWindows_Created201`.
  - `Create_SingleDateFromTime_OnASaturdayWithNoProfile_Created201`.
- Direction 1, reinstate, kind F: `Reinstate_AfterTheWindowItNeededWasRemoved_Refused400`. The sequence is create, withdraw, drop the Friday window (200), reinstate (400).
- Direction 2:
  - `ProfilePut_ClearingTheFridayWindow_WhileAFridayFromTimeCustomIsActive_Refused400_NamingTheFridayField`: kind F, 400 `REQUIRED_BY_CUSTOMARY_DAY` on `OfficeHoursFriStart`.
  - `ProfilePut_ClearingAWindowNoCustomNeeds_Saved200`: kind R.
  - `ProfilePut_ThatChangesNothing_IsRefused400_WhileAnActiveFromTimeCustomLacksItsWindow` (deviation 5): kind F. The no-op save is 200 first as a control. The `FROM_TIME` custom is added by SQL, because the writer refuses it. The same save is then 400.

**Fact 4: `Approval/SendCheckClosureDayTests`** (11 facts). It uses the new `SendCheckCalendarTestBase`, with the helpers moved verbatim out of `SendCheckCalendarTests`, plus an optional `partTimeFraction`. Customs are seeded by SQL, as the existing class does.
- May 2026 has 19 expected workdays, and Friday 15 May is the only empty one.
- RQ-h:
  - `WholeDayClosureDay_OnTheOnlyEmptyWeekday_MonthIsSent`: kind F, 200.
  - `SameMonthWithoutTheClosureDay_Refused_Naming0515`: 422 naming 2026-05-15.
  - `PartDayClosure_FromTime_StillRefused_Naming0515` and `PartDayClosure_Hours_StillRefused_Naming0515`: both 422.
- C-1:
  - `PaidHoursCustom_FillingTheDay_Covers_Sent`: HOURS 7.40.
  - `PaidHoursCustom_LeavingRoom_Refused_NamingTheDay`: HOURS 7.39.
  - `PaidFromTimeCustom_AtTheWindowsStart_Covers_Sent`: Thursday window 08:00-16:00, `FROM_TIME` 08:00.
  - `PaidFromTimeCustom_LeavingRoom_Refused_NamingTheDay`: `FROM_TIME` 12:00 gives 4.00 h.
  - `HalfTimer_ScaledHoursCustomNotFillingTheDay_Refused_NamingTheDay`: HOURS 3.70 scales to 1.85 against a 3.70 h day.
  - `HalfTimer_ScaledHoursCustomFillingTheDay_Covers_Sent`: HOURS 7.40 scales to 3.70.
  - `PaidFromTimeCustom_OnAWeekdayWithNoWindow_Refused422_NeverA500`: seeded by SQL, because the writer now refuses such a custom. 422, never a 500.
- Part-day closure and the "leaves room" facts are kind R. The "covers" facts and the closure-covers fact are kind F.

**Fact 5: `Skema/CustomaryDayEmployeeLockRaceTests.OnBehalfSkemaSave_AndACustomsWriteLandingTheSameNewRow_BothComplete_NoDeadlock`**, kind R.
- HR's on-behalf save and the customs write both target the same new `SETTLED_YEAR` row.
- The test holds the employee lock on a third connection and observes both requests queued behind it in `pg_locks`.
- After release the save is 200 and the custom is 201. Neither answers `40P01`, and the row exists once with both writers' triggers.
- The kind is R, not F. No HTTP interleaving can force master's deadlock, and the docstring carries the lock-order argument.
- It does fail on the base for the lock-order reason: master's customs write is never observed waiting on the employee key. At `3f166866` it times out with "Only 0 advisory-lock waiter(s)".

**Fact 6: lock census**
- The customs row in `PayInputsLockCensusTests.cs` now reads `REDERIVES (customs: create, withdraw, reinstate, void)`, labelled `// S150 R-D68`. The literal `Rederive` is found in the endpoint file. The counts stay 21 exclusive and 3 shared.
- `git grep` of `EmployeeConsumptionLock.Acquire` in `src` finds 14 sites, matching the brief.
- `QuotaUseWriterCensusTests.CustomaryDayCreate_Rederives` (kind F) uses a 3.7 h vacation on Wednesday 10 June:
  - the use goes to 0 and `used` falls by 0.5000;
  - one `EntitlementBalanceRevalued` carries `CUSTOMARY_DAY_CHANGE`;
  - the lock order is checked from `pg_locks`: pay-inputs first holding nothing, then the employee lock while holding pay-inputs.

**Fact 7: `Worklist/CustomaryDaySettledYearReportTests.CustomOverABookingInASettledYear_LandsTheSkipReportThenTheDatePrediction_NeverMerged`**
- It is red on the base and pinned as built.
- The (VACATION, 2025) `SETTLED_YEAR` row gets exactly two triggers, in this order:
  1. the skip-path report, with `storedUse` 1.0 and `wouldBeUse` 0.0;
  2. the date-path prediction, with no figures.
- Both carry the write's event id and are dated 2026-03-11.
- The March row has one trigger. The booking is rewritten to 0, `used` stays 1.0, and `pending_used_delta` is -1.0.

**Fact 8: the existing customs hand-off facts.** All 17 are green, and I edited no fact body. I ran them on the cluster at tip.
- `CustomaryDayWorklistTests`:
  - `CreateWithdrawReinstate_EachWriteListsMarchAndTheSettledYear_OneTriggerEach`
  - `RecurringCustom_ListsEachReachedMonthAndSettledYearOnce_FirstReachedDayOnEveryRow`
  - `AgreementScopedCustom_ListsOnlyThatAgreementsEmployeesOfTheOrganisation`
  - `BoundaryWeek_31March_IsPaidByApril_ListsAprilWithTheDayAsEffectiveFrom`
  - `TwoSettledYearsOfDifferentTypes_AreAppendedInCanonicalOrder_AfterTheExportedMonth`
  - `CustomOnTheMinistry_ReachesNoEmployeeOfItsInstitutions`
  - `WithdrawFromAfterTheDay_ReachesNoDay_ListsNothing`
  - `CustomOnSaturday2January_WithJanuaryExportedAhead_ListsJanuary`
  - `CustomOnSaturday2January_SelectsJanuary_NeverTheDecemberItsWeekStartsIn` (R-5a-92's guard)
- `CustomaryDayVoidTests` (6):
  - `VoidANotYetStartedCustom_BeyondEveryPaidMonthAndSettledYear_WritesTheFourRecordsAndNothingElse`
  - `VoidANotYetStartedCustom_InsideASettledYear_ListsTheSettledYear_OneTrigger`
  - `VoidAStartedCustom_Refused409_NothingWritten`
  - `AVoidedCustom_NoLongerBlocksItsDay`
  - `AVoidedCustom_IsListedWithItsStatus_AndRefusesWithdrawReinstateAndVoid_NothingWritten`
  - `Void_SelfScope_TheLocalAdminFloorHolds_NothingWritten`
- `CustomaryDayOnRequestTests` (2):
  - `OnRequestCustom_RefusedOnCreateAndUpdate`
  - `ReinstateOfAGivenToAllRow_StillAccepted`

**Fact 9, the "upgraded" branch: `Worklist/CustomaryDayWorklistNarrowingTests`** (5 facts). The label names that W2d-6 reverses R-D24's instruction. I also edited the comments of `CustomaryDayWorklistTests.cs` and `CustomaryDayWriteTestBase.AssertTrigger` for that reason.
- `CustomOutrankedByAnotherOnTheDay_ListsNoRowForThatEmployee_ButListsTheOneItWins` (kind F): an HK-scoped custom first, then an all-agreements custom on the same day. The HK employee gets no new trigger, and the AC employee is listed.
- `DayOnePastTheEndDate_ListsNoRow` and `DayBeforeTheStartDate_ListsNoRow` (kind F).
- `TheEndDateItself_IsListed` (deviation 7) and `TheStartDateItself_IsListed` (kind R).

**Fact 10, the three reds:** see the next section.

**Docker facts for CI-W2, by name.** All are `[Trait("Category","Docker")]`.
- 40 new: 11 + 13 + 4 + 4 + 6 + 1 + 1.
- 1 renamed re-pin, plus 2 edited re-pins, below.
- All CI-pending.

## Mutations
They ran in a detached probe worktree at `cc602a52` sources with my test files as of `7417027b`. The later commits are docstring and `Assert.Single` changes only. They ran against the local cluster. The probe is removed.

| Id | Patch (function) | Expected, and observed |
|---|---|---|
| **M-39** | `PeriodCalculationService.ReplayAsync`, one line after `var inputs = FrozenEvaluationInputs(plan, frozen);`: `inputs = inputs with { CustomaryDays = await ResolvePieceCustomsAsync(frozen.Pieces, ct) };` | Red: only `ReplayAfterLiveEditsTests.ReplayOfARecordedMonth_...ReproducesIt`, with closing -3.4000 against the recorded -10.8000. Run with 30 replay facts across 6 classes: 1 red. |
| 15051-T/L-1 | `CustomaryDayEndpoints.RederiveAndListAsync`: `dayFilter: day => ChangesDay(employeeId, day)` becomes `day => false` | Red, 5 as predicted: the three Rederivation facts (a, b, c), the settled-year report fact, `CustomaryDayCreate_Rederives`. (d) and the 8 old worklist facts stay green. |
| L-2 | `ApprovalEndpoints.WithoutCustomCoveredDaysAsync`: delete the `CLOSURE_DAY`/`WHOLE_DAY` case | Red, 2: `WholeDayClosureDay_OnTheOnlyEmptyWeekday_MonthIsSent`, `December24_WholeDayClosureDay_Covers_Sent` (422). |
| L-3 | `CustomaryDayEndpoints` reinstate route: `if (false && await LacksOfficeHoursWindowAsync(...))` | Red, 1: `Reinstate_AfterTheWindowItNeededWasRemoved_Refused400` (got 201). |
| L-4 | `WithoutCustomCoveredDaysAsync`: `&& hours >= planned` becomes `&& false` | Red, 3: the HOURS-fills, FROM_TIME-at-start and half-timer-fills facts. |
| L-5 | `WithoutCustomCoveredDaysAsync`: the closure case matches any part | Red, 2: both part-day closure facts (got 200). |
| L-6 | `ConfigEndpoints`: `if (missingWindows.Count > 99)` | Red, 2: the Friday-clearing and no-op PUT facts (got 200). |
| L-7 | `RederiveAndListAsync.ChangesDay`: `return true;` replaces `ReferenceEquals(winner, written)` | Red, 1: `CustomOutrankedByAnotherOnTheDay_...`. |
| L-8 | `ChangesDay`: the employment test becomes `day < DateOnly.MinValue` | Red, 2: the end-date-plus-one and start-date-minus-one facts. |
| L-9 | `LockCoveredEmployeesAsync`: drop `AcquireManyAsync` | Red, 2, by timeout: the race fact and `CustomaryDayCreate_Rederives` (lock-order half). |

- M-39's unique red is the headline fact. The other mutations in CI-M2 (M-16, M-19, M-25 to M-30, M-34, M-42) do not touch the replay's customs read. I did not run them.
- M-39 also turns three Unit facts red, outside my files:
  - `MembershipBoundaryFreezeTests.W0Manifest_WithoutTheWaveOneMembers_Replays_OnAServiceWithNeitherReader`
  - `PayrollFlexInputsRequestTests.Replay_SendsTheFrozenValues_NotTheLiveOnes`
  - `PayrollFlexInputsRequestTests.Replay_OfAProofWithoutCustoms_SendsAnEmptyCustomsList_AndNoMembership`

## Re-pins, all labelled `// S150 R-D68:`
- **`Config/CustomaryDaysTests.CreateWithdrawReinstate_EachAudited`.**
  - Before: red at `cc602a52`, because the clock-time create answered 400.
  - Change: STY01 first gets Monday-to-Friday 08:00-16:00 windows through the profile writer, then the unchanged sequence runs.
  - After: green.
- **`Payroll/ClockTimeCustomRefusalTests.FromTimeCustom_OnAFridayWithNoOfficeHours_RefusesTheMonth_422_NothingWritten`.**
  - Before: red, because `AddCustomAsync` asserted 201.
  - Change: the Friday custom is seeded by SQL, with the reason in the docstring.
  - After: green. The Saturday fact is untouched and green.
- **`Approval/SendCheckCalendarTests.December24_ClosureDay_NotCovered` is now `December24_WholeDayClosureDay_Covers_Sent`.**
  - Before: red, expecting 422.
  - After: 200, labelled with RQ-h and W2d-8.
  - It was the only fact in the class that said a closure day covers nothing. The part-day facts stay as they were.

## Local PostgreSQL evidence
- A throwaway PG16 cluster on port 55652, with `init.sql` applied (exit 0). It is stopped and deleted.
- I redirected `Testcontainers.PostgreSql` to it with an untracked shim that exists only in the probe and is never committed. Each fact gets its own database.
- The three port-5432 classes were never included. Each run was filtered by class name.
- At `cc602a52`, with the original tests, all three reds fail.
- At the merge base `3f166866`, my 67 Docker facts split 23 red and 44 green:
  - the 23 red are exactly the facts I labelled F;
  - the R facts, the re-pinned facts and the headline replay fact are green.
- At my tip: 162 of 162 in 14 m 17 s. That is all new facts, the re-pins, the whole of `QuotaUseWriterCensusTests`, the customs void, on-request, validation and access classes, and the 17 existing hand-off facts.
- The kinds were first labelled R for deviations 5 and 6 and for QUAL-289. The base run showed them red there, so they are now labelled F with "pinned as built".

## Measured
- A local mutation run costs about 1.5 to 5 minutes. The final 162-fact run took 14 m 17 s, dominated by per-fact Backend host boots.
- Gate times: build 1 m 7 s, Unit 7 s, DemoSeed 4 s, Regression non-Docker 11 s.

## Brief contradictions
1. R-D68 says "a window ending before it starts counts as no window (direction 1, 400)". That window cannot exist. `init.sql:891-895`, the `local_agreement_profiles_office_hours_*_check` CHECKs, require start < end and both set or neither. I pinned the reachable half, a start off whole minutes, via SQL.
2. The brief's AC-2.13 says kind F for fact 1 as a whole.
   - The re-derivation halves are F.
   - The pay half of (a) is R on the base, since TASK-15043 already credits customs.
   - (d) is R on the base, as described under fact 1.
3. Fact 6 asks for the lock order "pay inputs, then employee- × n, then the row locks". Row locks are not observable from `pg_locks`, so I pin the order up to the employee lock. The rest is in the race fact's docstring and in code reading.
4. The brief's fact 5 allows F only if an interleaving reproduces the deadlock. None can be forced through HTTP, so it is kind R, as the brief itself permits.

## Declared deviations
- **Renamed:** `December24_ClosureDay_NotCovered` to `December24_WholeDayClosureDay_Covers_Sent`.
- **Moved:** the private helpers of `SendCheckCalendarTests` now live in the new `SendCheckCalendarTestBase`, verbatim apart from `partTimeFraction`.
- **Classes of mine beyond the contract names:**
  - `CustomaryDaySettledYearReportTests` and `CustomaryDayWorklistNarrowingTests` in `Worklist/CustomaryDayRederivationWorklistTests.cs`.
  - `CustomaryDayEmployeeLockRaceTests`.
  - `CustomaryDayRederivationTests` lives in `Payroll/`, because it needs the payroll fixture.
- **Shared helper edits:** `FlexRecordingWorld` gets `TryAddCustomAsync`, `PostCustomRouteAsync`, `TrySaveProfileAsync` and `OpenProfileVersionAsync`, and `ExecAsync` is now `internal`.
- **Comment-only edits:** the class remarks in `CustomaryDayWorklistTests`, `SendCheckCalendarTests` and `PayInputsLockCensusTests`, and the docstring of `CustomaryDayWriteTestBase.AssertTrigger`.
- **Pinned as built, not as I would choose:** deviations 3, 5, 6 and 7 are pinned as TASK-15051 built them. Step 5a judges them.

## Not built / not checked
- Every Docker fact is CI-pending. I ran none in Docker.
- **Not built:**
  - a pin on the count of `employee-` call sites (14, reported above);
  - a forced-deadlock reproduction;
  - a mutation of my own for the membership and office-hours halves of fact 2;
  - row-lock-order assertions beyond the employee lock;
  - a fact for "a window ending before its start" (impossible, see contradiction 1).
- **Not run:** Smoke, e2e, OpenAPI and the docs tools. The CI-M2 mutations I do not own were not re-run.

## Found, not fixed (outside my files)
- `frontend/src/hooks/useSkema.ts:1263-1267`, the `customFillsDay` remark, is false now. The send agrees with the screen.
- `src/SharedKernel/StatsTid.SharedKernel/Calendar/CustomaryDayHours.cs:33-37` still says the customs editor checks no window.
- `docs/knowledge-base/decisions/ADR-043-overtime-flex-monthly-norm.md` D9's note (`:495`, `:472`) is stale for closure days and filling customs.
- Already in TASK-15051's report: `HrBackdateWorklistRepository.cs:1140-1142` and the NU1903 restore failure.

## Shortcuts taken
None.

## Gate results
| Step | Result |
|---|---|
| 1. Build | `dotnet build StatsTid.sln -m:2 --no-incremental -p:WarningsNotAsErrors=NU1903` gives 0 errors and 166 warnings. That is the 145 baseline plus 21 NU1903, with no new warnings. My first build had two xUnit2013 warnings in my file, which I fixed. |
| 2. Suites | Unit 2533/2533, DemoSeed 203/203, Regression `Category!=Docker` 220/220. All equal baselines; I added no non-Docker facts. |
| Lock census | The static census passes at 21 exclusive and 3 shared, as part of the 220. |
| 3. GOLDEN-CHECK | `git diff --stat 3f166866 HEAD -- <goldens, seed, fingerprints>` prints nothing. |
| 4. Source check | `git diff --stat cc602a52 HEAD -- src docker tools frontend docs` prints nothing. |