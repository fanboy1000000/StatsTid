TASK-15003-T-REPORT

*Saved by the Orchestrator, 2026-12-01: a faithful condensation of the agent's final report. The full text is in the agent transcript. Orchestrator note: the agent wrote "three commits on `5954cdae`"; `git log 5954cdae..fc8f0769` shows two, `3cdfe672` and `fc8f0769`.*

**Branch `s150-15003-t`, tip `fc8f0769`,** on TASK-15003's tip `5954cdae`.
- `3cdfe672` holds the tests; `fc8f0769` fixes the case table's schema note.
- `git diff 5954cdae HEAD -- src` is empty. The golden diff against `784d8a39` is empty: G1 untouched, so G1-R was not triggered.
- The mutation evidence was run at `3cdfe672`. `fc8f0769` changed only the table's schema note, and the 69 Unit facts that read the table pass at the tip.
- **Nothing Docker-gated was run.** Fourteen new Docker facts and nine re-pinned ones are CI-pending.

## First action
The agent's worktree sat at `5b557e1e`. The agent checked out TASK-15003's tip, which contains `784d8a39`. The log showed `5954cdae`, `fdf43df4`, `784d8a39` before its commits.

## The table's `use` column (`tests/StatsTid.Tests.Unit/TestData/day-allocation-cases.json`)

**The rule:**
- use = round(allocated ÷ planned, 4);
- 0 when allocated is 0 and a profile covers the day;
- 1.0 for CARE_DAY or SENIOR_DAY allocated above 0;
- null for a code that draws no quota.

Every value was worked by hand from REF:148 before anything was run.

| Row | Use | Derivation |
|---|---|---|
| `fits-day-unchanged` | 1.0 | 7.4 ÷ 7.4 |
| `register-day-7.4-on-7.0` | 1.0 | 7.0 ÷ 7.0 |
| `vacation-and-special-holiday-on-3.7` | 1.0, 0 | 3.7 ÷ 3.7; the special holiday is allocated 0 |
| `sick-then-vacation-on-7.0` | null, 0.4714 | 3.3 ÷ 7.0 |
| `vacation-listed-before-sick-on-7.0` | 0.4714, null | the same, rows in the other order |
| `unpaid-leave-bounded-after-credits` | null, null | no quota codes |
| `care-day-after-raise-to-40h` | 1.0 | a whole-day code allocated 8.0 |
| `zero-use-day` | null, 0 | vacation allocated 0 |
| `entries-3.33-against-intervals-3.3333` | 0.55 | 4.07 ÷ 7.4 |
| `flagged-other-type-after-raise` | 0.925 | 7.4 ÷ 8.0 |

**Five rows added** (the review's table gaps), each with its `use` and the engine lane's expected columns:

| Row | What it holds | Use |
|---|---|---|
| `senior-day-after-raise-to-40h` | allocated 8.0 | 1.0 |
| `weekend-planned-0` | VACATION and CARE_DAY, both allocated 0 | 0, 0 |
| `care-day-shares-day-with-work` | worked 3.0 of 7.4; care allocated 4.4 | 1.0 |
| `care-day-after-sick-on-7.4` | sick 3.7; care allocated 3.7 | null, 1.0 |
| `senior-day-crowded-out-by-sick` | planned 3.7; sick 3.7; senior allocated 0 | 0 |

## Facts

**The full Unit run is 1942/1942,** 40 more than the 1902 on TASK-15003's tip.

### Unit, run locally

- **`QuotaUseCaseTableTests`** (kind N, M-7):
  - `Table_HoldsAUseForEveryRow_NumberForAQuotaCode_NullForTheRest`;
  - `DeriveDay_EachRow_GetsTheTableUse` (15 theory rows);
  - `DeriveDay_WorkGivenAsIntervals_GetsTheSameTableUse` (work as 09:00–12:20);
  - `EntriesAndIntervals_AreRoundedAlike_SameUse` (the RQ-c pin: 3.33 and 3.3333 both give 0.55);
  - `NoCoveringProfile_LeavesEveryQuotaRowAsRecorded` (kind F);
  - `EveryClassifiedCode_HasAPlaceInTheAllocationOrder` (kind R, the item-2 fact).
- **`QuotaTypeSetTests.EqualsEntitlementMappingNonNullValues`** and **`FullDayOnlySetTests.EqualsFullDayOnlyGuard`** (kind R, in `QuotaAndFullDayOnlySetTests.cs`):
  - Each compares the SharedKernel set with the Backend source and with the spec's literal set.
  - Backend types are read by reflection, because Backend.Api declares no `InternalsVisibleTo`.
- **`TransactionalDerivationTests`** (kind N):
  - `TransactionalDerivation_UsesTransactionConfig` gives 3.7 ÷ 7.0 = 0.5286 with 0 pooled and 1 transactional reads (M-44).
  - `TransactionalDerivation_IgnoresRequestStretchCache` runs with an HTTP context and an earlier pooled read in the request (M-46).
- **`EntitlementBalanceRevaluedAuditMapperTests.EntitlementBalanceRevaluedAuditMapper_CarriesTriggerKindWithheldPendingAfter`** (kind N, `15003-T/M-3`):
  - A settled-year event gives `triggerKind` SKEMA_SAVE, `usedDelta` 0, withheld 0.0286 and pending-after 0.5286.
  - An open-year event reads PROFILE_CHANGE and carries neither settled-year figure.

### Docker, CI-pending (all new, all `[Trait("Category","Docker")]`)

**`QuotaUseRederivationTests`** (`Skema/QuotaUseRederivationTests.cs`; its own `QuotaUse` fixture and collection):
- `HalfDay_NormLoweredAfterBooking_WorkOnlySave_UseGoesFrom05000To05286_HoursKept` (kind F).
- `HalfDay_NormLoweredAfterBooking_WithThreePointSevenWorked_UseGoesTo04714` (kind F).
- `HalfDay_ClearedWork_UseBackTo05286_SkemaSaveTrigger` (kind F).
- `ClearingMistakenWork_RaiseUngated_RemainingNegative`: used 24.98 + 0.0286 = 25.0086, remaining −0.0086 (M-8).

**`SettledYearSkemaSaveTests`** (`Skema/SettledYearSkemaSaveTests.cs`; dates 10, 11 and 12 March 2026):
- (a) `WithinRemaining_Succeeds_RowStoresOwnDays_UsedUntouched_PendingSet_ReportedWithStoredAndWouldBe` (kind F).
- (b) `SecondSaveBeyondRemaining_RefusedWithOrdinaryQuotaError` (kind N, M-9): it asserts only the refusal.
- (c) `ClearInSettledYear_PendingEqualsRowsSumMinusUsed` (kind N, M-10): it asserts only pending.
- (d) `AfterTheClear_ALaterBookingFits` (kind N).
- `SettledYearSave_EmitsRevaluedWithheld_NoAdjusted` (M-45).
- `SettledYearSequence_EachStepEmitsRevaluedWithheld_NoAdjusted` (M-45).
- `FirstSaveIntoSettledYearWithoutBalanceRow_UsedZero_PendingOne_NextBookingFits` (M-37).
- `SettledYear_AfterEveryWrite_UsedPlusPendingEqualsRowsSum`: Σ literals 22.5, 23.0, 22.5, 22.0.
- `PendingColumn_DefaultsToZero_IsSetAbsolutely_AndReadsBack`: the round trip, moved from 15001-T.

**Settled-year setup:**
- Used is frozen by SQL, plus one filler booking on Monday 2 March carrying exactly those days, so used + pending = Σ rows from the start.
- (b) and (d) use frozen used 23.5 and 24.0; (c) and the sequence use 21.5.

**Why these Unit facts carry no master failure:** the new Unit facts name types that did not exist before the sprint. A master run is then a compile error, not a RED, so they are kind N or R, proved by mutation. `NoCoveringProfile_...` is labelled F with its RED argued from REF:148.

## Local mutations

Each was run in a detached worktree at `3cdfe672`, reverted, and then the worktree was pruned. Every build had 0 errors.

- **M-7** (`QuotaUseDeriver.DeriveDay`: `ToFeriedage(allocated, planned)` → `ToFeriedage(rows[i].Hours, planned)`): **6 red.**
  - `DeriveDay_EachRow_GetsTheTableUse` for four rows:
    - `register-day-7.4-on-7.0`: Expected [1,0], Actual [1,0571];
    - `sick-then-vacation-on-7.0`: Expected [null, 0,4714], Actual [null, 0,5286];
    - `vacation-listed-before-sick-on-7.0`;
    - `entries-3.33-against-intervals-3.3333`: Expected [0,55], Actual [1].
  - `DeriveDay_WorkGivenAsIntervals_GetsTheSameTableUse` (the entries-3.33 row).
  - `EntriesAndIntervals_AreRoundedAlike_SameUse`.
- **M-44** (the transactional entry resolves without the `(conn, tx)` lambda, reading the pool): **2 red.**
  - `TransactionalDerivation_UsesTransactionConfig`: Expected [0,5286], Actual [0,5]; pooled reads expected 0, actual 1; transactional reads expected 1, actual 0.
  - `TransactionalDerivation_IgnoresRequestStretchCache`.
- **M-46** (`new RequestStretchSet()` → `RequestStretches()`): **exactly 1 red.**
  - `TransactionalDerivation_IgnoresRequestStretchCache`: Expected [0,5286], Actual [0,5]; transactional reads expected 1, actual 0.
  - `UsesTransactionConfig` stays green.
- **The pass's own mutations** (`15003-T/M-n`):
  - **M-1** (CARE_DAY removed from `QuotaTypes`): `QuotaTypeSetTests` and four table rows red (care-day ×3, weekend).
  - **M-2** (SENIOR_DAY removed from `FullDayOnlyTypes`): `FullDayOnlySetTests` and the new `senior-day-after-raise-to-40h` row red in both lanes. The old table could not see this one.
  - **M-3** (the mapper drops `pendingUsedDeltaAfter`): the mapper fact red.
  - **M-5** (LEAVE_WITH_PAY unplaced in `DayAllocation`): `EveryClassifiedCode_HasAPlaceInTheAllocationOrder` red, "LEAVE_WITH_PAY has no place in the allocation order: allocated 7,4".

## CI-M0 patches (against `3cdfe672`)

Copied by the Orchestrator to `.claude/plans/s150/ci-m0/15003-T-M-{8,9,10,37,45}.patch`. The Backend builds clean under M-8 and M-45. M-9, M-10 and M-37 are one-liners and were not built.

- **M-8** (`SkemaEndpoints.cs` ~:3489, open-year branch): a gate before `ApplyOpenYearAsync` throws `SkemaQuotaBreachException` when `UsedDelta > 0` and `Used + UsedDelta > TotalQuota + CarryoverIn`. Expected red: `ClearingMistakenWork_RaiseUngated_RemainingNegative` only.
- **M-9** (`SkemaEndpoints.cs:181`): `WouldBeUsed(used, pending) => used + pending` → `=> used`. That expression is behind both gates. Expected red: (b).
- **M-10** (`EntitlementBalanceRepository.SetPendingUsedDeltaAsync`): `SET pending_used_delta = @rowsSum - used` → `GREATEST(pending_used_delta, @rowsSum - used)`. Expected red: (c), (d), the sequence fact and the after-every-write fact.
- **M-37** (the same method's balance-row insert): `used` is seeded from the posted rows' sum instead of 0. Expected red: the first-save fact, and the re-pinned `PUT_TodayDatedEdit_WhoseRevaluationSkipsASettledGroup_RaisesASettledYearRow`.
- **M-45** (the settled-year branch before its `continue`, ~:3388): adds an `EntitlementBalanceAdjusted` (`NewUsed = frozenUsed`, `NewRemaining = 0`). Expected red: both event facts.

## Colour table (obligation 1)

M-8, M-9, M-10, M-37 and M-45 are derived from the patches and were not run. M-11, M-12, M-13, M-36, M-40 and M-47 are predicted.

| Fact | M-8 | M-9 | M-10 | M-37 | M-45 | M-11–13, M-40 (pred.) | M-36 (pred.) | M-47 (pred.) |
|---|---|---|---|---|---|---|---|---|
| `HalfDay_..._WorkOnlySave` | . | . | . | . | . | . | . | . |
| `HalfDay_..._WithThreePointSevenWorked` | . | . | . | . | . | . | . | . |
| `HalfDay_ClearedWork_...` | . | . | . | . | . | . | . | . |
| `ClearingMistakenWork_RaiseUngated_...` | **R** | . | . | . | . | . | . | . |
| (a) | . | . | . | . | . | . | . | . |
| (b) | . | **R** | . | . | . | . | . | . |
| (c) | . | . | **R** | . | . | . | . | . |
| (d) | . | . | R | . | . | . | . | . |
| `SettledYearSave_EmitsRevaluedWithheld_NoAdjusted` | . | . | . | . | **R** | . | . | . |
| `SettledYearSequence_...` | . | . | R | . | R | . | . | . |
| `FirstSaveIntoSettledYearWithoutBalanceRow_...` | . | . | . | **R** | . | . | . | . |
| `SettledYear_AfterEveryWrite_...` | . | . | R | . | . | . | . | . |
| `PendingColumn_DefaultsToZero_...` | . | . | . | . | . | . | . | . |
| all 40 local Unit facts | . | . | . | . | . | . | . | . |

**Predicted columns:**
- **M-36:** red only on the re-pinned settled profile facts (`PUT_Backdate_SkipsSettledSpecialHolidayYear_...`, `...ReachingATerminationSettledYear_...`).
- **M-47:** none of these facts. Its unique red is 15004-T's.
- **M-37:** among the re-pinned Docker facts, `PUT_TodayDatedEdit_...` is red.
- **Not checked:** pre-existing Docker suites under these mutations.

**Unique reds:**

| Mutation | Unique red |
|---|---|
| M-8 | the ungated-rise fact |
| M-9 | (b) |
| M-10 | (c) |
| M-37 | the first-save fact |
| M-45 | `SettledYearSave_EmitsRevaluedWithheld_NoAdjusted` (its frozen list is both event facts) |
| M-44 | `UsesTransactionConfig` |
| M-46 | `IgnoresRequestStretchCache` |

## Re-pinned values (each labelled `// S150 REF:148` or `// S150 R2`)

**The old values assumed a full day becomes 2.0 after a fraction drop.** The re-pins book 3.7 h instead: 0.5 at full time, 1.0 on the half-time day. Past and "untouched" rows are seeded as 3.7 h too, so a wrongful revaluation fails them.

1. **`Adr032RevaluationTests.FractionChange_RevaluesFutureAbsence_PastUntouched_EmitsEventAndAudit`:**
   - 3.7 h, 0.5 before → 1.0 after;
   - used 1.0, the replacement 1.0;
   - the past row stays at 0.5.
2. **`Adr032RevaluationTests.SpecialHolidayFractionChange_RevaluesAccrualYearTMinus2_NotCalendarYear`:** 0.5 → 1.0; used 1.0.
3. **Ninth fact, not on TASK-15003's list: `Adr032RevaluationTests.FractionChange_RevaluationPastCap_Succeeds_NoClampNo500`.**
   - 24 bookings of 3.7 h go 12.0 → 24.0.
   - `total_quota` is lowered to 20.0 by SQL after booking, so the 24.0 stays past the cap.
   - A new helper, `SetBalanceTotalQuotaAsync`.
4. **`ProfileBackdatingEndpointTests.PUT_Backdate_RevaluesOnlyInsideTheWrittenInterval`:** seed 0.5; inside 1.0; outside 0.5.
5. **`PUT_Backdate_SkipsSettledSpecialHolidayYear_AndRaisesSettledYearWorklistRow`** (`// S150 R2`, Q3 = A):
   - seed 3.7 h, 0.5, used 0.5;
   - after the write the row stores its own days, 1.0;
   - used stays 0.5, and pending is 0.5 (new helper `ReadBalancePendingAsync`).
   - The old "keeps its recorded 1.0" is false under Q3 = A.
6. **`PUT_TodayDatedEdit_WhoseRevaluationSkipsASettledGroup_RaisesASettledYearRow`:** the seed as in 5; the row is 1.0; the created balance row has used 0 and pending 1.0.
7. **`ScheduledProfileChangeEndpointTests.PUT_FutureDated_RevaluesFromItsEffectiveDate_NotBefore_NotPastNextScheduledRow`:** before 0.5; inside 1.0; past-next 0.5.
8. **`...ReachingATerminationSettledYear_DoesRaiseASettledYearRow_ViaTheSkipPath`:** seed 3.7 h, 0.5; the row is 1.0; the worklist row is asserted as before.
9. **`RevaluationBalanceSeedTests.MissingRow_RevaluationSeedsFromCurrentRows`:**
   - bookings of 3.7 h, so the premise Σ is 1.0;
   - after: a, c and d give used 2.0, and b gives 1.0;
   - total_quota, Remaining and ferieTotal are unchanged.

**Not checked:** other Docker suites that mention revaluation, 26 files in all, including `SkemaQuotaResaveTests` (17 facts), `Adr032BackfillFeriedageTests` and `TransferHandOffTests`. They were not hand-traced. Any that depend on a full day doubling after a fraction drop would move too.

## Measured
- **Build** (`-m:2`, incremental): 0 errors, 146 warnings.
- **Suites:** Unit 1942/1942; DemoSeed 180/180; Regression `Category!=Docker` 185/185.
- **Diffs:** GOLDEN-CHECK is empty, and so is the `src` diff against `5954cdae`.

## Brief contradictions
- **Eight Docker facts to re-pin: there were nine.** `FractionChange_RevaluationPastCap_...` also broke, and it was fixed.
- **Facts 5 and 6 "both assert the pool was never called":** fact 6 makes one pooled read as its premise. It asserts the pooled count stays at 1 after the transactional entry. Fact 5 asserts 0.
- **"0.4714 with 3.7 h worked":**
  - The paid-absence day bound refuses a save that posts work beyond the stored vacation's room.
  - The state is reachable only through a norm lowered after the bookings plus a save that clears something.
  - It was built with entries of 3.7 h plus a 3.7 h clock period cleared after the 35 h version applies. That setup is untried in Docker.
- **TASK-15003's report says a settled-year created row's `used` is 0 "on every path":** it is asserted on the profile route (fact 6) and the Skema save (R2 fact 3) only, as ruled.

## Declared deviations
- **`DayAllocationCaseTableTests.cs`** (TASK-15000-T's file):
  - `ReadTable` goes from private to internal, so the Backend lane reuses it;
  - the five new ids are added to `W0Ids`, so the engine lane asserts them too (+15 theory cases). Both lanes agree.
- **The table's schema note:** its "use" sentence is rewritten.
- **Names:**
  - Used exactly as the brief gave them: (b), (c), the two event facts, R2's two facts.
  - Chosen by the agent: (a), (d), and the four `QuotaUseRederivationTests` names.
- **Configuration seeding:**
  - The 35 h version is inserted as an ARCHIVED published row (the one-ACTIVE index is untouched) and removed in a `finally`.
  - The `QuotaUse` fixture has its own container.

## Not built / not checked

**Docker facts, never run locally.** Open assumptions for CI:
- the ARCHIVED-row insert is accepted;
- the Skema save accepts entries and work time in one request;
- HK's accrual and bookable limit let a settled-year booking of 1.0 at frozen used 24.0 through the advisory pre-check;
- the 422 body contains "quota";
- the stored payload's property names `triggerKind`, `withheldUsedDelta` and `pendingUsedDeltaAfter`.

**Also not checked:**
- The CI-M0 colours (derived; M-9 and M-10 not even built) and the predicted columns.
- The pre-existing Docker suites under any CI-M0 mutation.
- The new rows were not read by vitest. TASK-15005's reader sees five new cases and `use` fields, including `null` and a `planned: 0` row.
- No end-date or publish route facts (TASK-15004-T).

## Found, not fixed (outside `tests/**`)
- **Stale after Q3 = A:** `AbsenceCleared.cs:7` and `AdminEndpoints.cs:3268-3272` (already in TASK-15003's report).
- **`SkemaCellClearQuotaTests`' "Red conditions" text** still describes pre-S150 behaviour at points.

## Shortcuts taken
None.

## Gate results
- **Build:** 0 errors, 146 warnings.
- **Suites:** Unit 1942, DemoSeed 180, Regression `Category!=Docker` 185.
- **Diffs:** GOLDEN-CHECK and the `src` diff are both empty.
