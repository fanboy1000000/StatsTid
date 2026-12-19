*Saved verbatim by the Orchestrator on 2026-12-07, from the `backend-infrastructure` agent's final message.*

TASK-15050-REPORT

The Backend now counts a day the way payroll does. A weekday public holiday is worth 0 on the Skema screen, the screens' month figure counts each day at its own part-time fraction, academic staff get the same norm as pay, and the save's day bound, the vacation divisor and the quota count all use pay's planned-hours figure, with a paid customary day taking its share first. The commit is `f19b55ee` on the worktree branch, not merged or pushed. Build and the local suites are green at their baselines. Eight existing tests that only run in CI will turn red, all for causes the rulings intend; they are listed below for TASK-15050-T.

## First action
- The worktree started at `5b557e1e`, behind local master `800dbf99`. I ran `git merge --ff-only master`, so the work is based on `800dbf99`.

## What changed (line ranges at `f19b55ee`)
- **`Services/DailyNormCalculator.cs`**:
  - The class remark (13-36) is rewritten.
  - `ComputeRangeAsync` (147-149, 166-167) uses `MonthNorm.ForDay` and reads no record on a weekend day or a holiday.
  - The old norm helper became `ConfigForProfileAsync` (174-197); the norm and the planned hours are both formed from what it returns.
  - `ComputeNormForProfileAsync` (pooled) now uses `MonthNorm`. New `ResolveConfigForProfileAsync`, pooled and `(conn, tx)` (205-258). The transactional entry now returns the configuration, and its F12 trigger is restated.
  - `ComputeWeekdayNormAtAsync` (281-302) keeps its behaviour.
  - `ComputeMonthNormAsync` (357-450): the summary is rewritten per W2d-3, the academic branch is gone, and each day uses its own fraction.
  - `DatedRecord` gains an optional `PartTimeFraction`, which the timeline reads (702-705, 741, 787, 820-830).
- **`Services/ConsumptionCalculator.cs`**, largely rewritten: `PlannedHoursOn` and `CreditBasisOf` (an empty basis reads as "not set", as the engine reads it); a new `DayBasis` (planned hours plus the day's custom); `DayBasisAsync` ×2 and `DayBasisForProfileAsync`; `CustomReader()` ×2; an optional `CustomOfTheDay?` in the constructor; `Consumption` gains `Custom`. `DeriveUseAsync` resolves the custom inside, with its signature unchanged. `AcademicDayHours` is removed.
- **`Services/CustomOfTheDay.cs`** (new, 1-187): the `DayCustom` struct, the `CustomOfTheDay` service with a per-organisation reader (pooled or on a transaction), and the pure `ValueOn`.
- **`Services/QuotaUseDeriver.cs`**: `DeriveDay(…, decimal customHours = 0m)` (173-205) and a new `AllocateDay` (211-236); class remark lines 91-101.
- **`Infrastructure/CustomaryDayRepository.cs`**: one `(conn, tx)` overload of `GetByOrgAsync` sharing the same SQL constant (30-58), plus the class remark (9-10).
- **`Endpoints/SkemaEndpoints.cs`**:
  - Month read: the HR-facts repository is injected (266-270); the per-day basis loop and each absence row's credited hours (564-640); `days[]` (731-752, 799-801).
  - The bound's remark and rule (2175-2330), with `shortcut(QUAL-BF-001)` removed.
  - The child's-sick chain's "used up" day (2429-2534).
  - The touched-days derivation (3091-3149).
  - Remarks at 130-140, 457-462, 1331-1441 and 2941-2952.
- **`Contracts/SkemaResponses.cs`**: `SkemaAbsenceRow.CreditedHours`, the new `SkemaDayRow`, `SkemaMonthResponse.Days`, and the doc text.
- **`Program.cs`** 473-479: the `CustomOfTheDay` registration and the rewritten remark.
- **Comment lines only** (W2d-9): `BalanceEndpoints.cs` 164-172 and 883-884, `ApprovalEndpoints.cs` 1343-1354 and 1398-1401, `EntitlementMapping.cs` 31-43. I checked that these three files have no changed non-comment line.

## The norm, the planned hours and the custom as built
- **The norm** (`dailyNorm`, the year overview, the balance summary and team overview month figure) is `MonthNorm.ForDay(day, W, f)` for every norm model. A working day with no dated profile is null.
- **The planned hours** (`consumptionBasis`, `days[].plannedHours`, the all-types cap, the full-day guard, the bound, the provisional quota figure and the derivation) are `PlannedHours.ForDay(day, W, f, basis, officeHours)`. This is the engine's own call in `AbsenceRule.DayInputsFor`, taken from the full configuration chain and the dated fraction.
- **The custom** comes from `CustomOfTheDay`, using payroll's keys:
  - The keys are the dated record's organisation and agreement, `CustomaryDayPrecedence.Select`, with voided rows skipped.
  - Only a paid day off given to everyone credits, at `CustomaryDayHours.ForDay`.
  - A closure day is flagged and credits 0. An on-request entry credits 0.
  - A weekend day or a holiday carries no custom.

Three days worked by hand:
1. **A weekday holiday**, Thursday 14 May 2026, full-timer on 37 h.
   - Norm 0, planned 0. Both `dailyNorm` and `consumptionBasis` were 7.40 before.
   - A vacation day is refused as "Entitlement absence on a non-working day".
   - A 7.4 h sick day passes the flat cap, then the bound refuses it: maximum 0, `plannedHours` 0.
2. **Office-hours credit, 08:00–15:30 window, fraction 0.5.**
   - Planned = round(450 min × 0.5 ÷ 60, 2) = 3.75.
   - The norm stays round(37 × 0.5 ÷ 5) = 3.70, because paid absence never changes the norm.
   - A 3.75 h vacation counts as 1.0 day.
3. **A whole paid customary day with 3 h typed**, full-timer.
   - Planned 7.40. The custom's hours are served unclipped at 7.40.
   - Room before the custom = 7.40 − 3.00 = 4.40, so the custom is credited min(7.40, 4.40) = 4.40.
   - That leaves no room for absence: any absence is refused, with `customaryDayCredit` 4.40 in the refusal body.
   - The day's difference is 3 + 4.4 − 7.4 = 0.

## R-5a-19: the academic day
Under W2d-2 the Backend and the engine make the same call, `PlannedHours.ForDay`, with the configuration's own `WeeklyNormHours` for every norm model. They read the same configuration (ADR-043 D12) and the same dated fraction. `AcademicDayHours` and its fixed 37 are gone, so the two figures cannot diverge.

## R-5a-33: worked-hours rounding
The bound still rounds worked hours with `AllocationBalance.Round(WorkedHoursOnDay(…))`; that line is unchanged. The derivation and the served credited hours pass worked hours unrounded to `DayAllocation`, which rounds them to 2 decimals, half to even. The rounding is unchanged.

## The served fields
- **`days[]`** has one row per day of the month (`SkemaDayRow`):
  - `plannedHours`: the `consumptionBasis` figure; null where no dated profile covers a working day.
  - `closureDay`: true when the custom that counts is a closure day.
  - `customaryDay`: true when a paid day off given to everyone counts that day.
  - `customaryDayHours`: unclipped; 0 when no custom counts; null when one counts but its hours cannot be computed.
  - `onFlexScheme`: from HR's dated record; no record or no value means on.
- **`absences[].creditedHours`**: what `QuotaUseDeriver.AllocateDay` gives the row, from the day's planned hours, the derivation's worked figure and the custom's credit. Null when no dated profile covers the day.
- **A `FROM_TIME` custom with no office-hours window** (W2d-4): only the office-hours refusal of such a custom maps to null hours. The day is still marked, the month read returns 200, and the bound and derivation count the custom as 0 credit.
- None of the new members carries an employment date. They are read after the leader month gate, except the customs read, which happens in the existing basis loop.

## Censuses
- **Census 1, 44 hits.**
  - 39 are in my files (SkemaEndpoints 16, ConsumptionCalculator 11, DailyNormCalculator 9, QuotaUseDeriver 3).
  - 5 are callers left unchanged:
    - `ApprovalEndpoints:1403` and `BalanceEndpoints:181` (`ComputeMonthNormAsync`) and `BalanceEndpoints:881` (`ComputeRangeAsync`) compile unchanged; their figures change as contract 1 intends.
    - `ApprovalEndpoints:1348` is the remark I rewrote.
    - `BalanceEndpoints:1383` is the month-end scalar, unchanged.
- **Census 2, 5 hits.**
  - `ConsumptionCalculator:27` and `DailyNormCalculator:302` are mine (a remark, and the month-end scalar W2d-2 keeps).
  - `BalanceEndpoints:802` and `:827` are a weekly display figure no W2d row names.
  - `IPartTimeFractionBatchReader.cs:7` is a stale doc line outside my files (see "Found, not fixed").
- **Census 3, 29 hits.**
  - 12 are mine (`CustomOfTheDay.cs` 9, `SkemaResponses` 2, `SkemaEndpoints:749` 1). The derivation's old `customCredit: 0m` is gone.
  - 3 are the send check's own copy in `ApprovalEndpoints` (2221, 2279, 2286), which TASK-15051 routes through my service.
  - 4 are payroll, 2 are the engine and 8 are SharedKernel; all unchanged.
- **Census 4, 32 test files.** The reds are below; all others are argued to stay green: March or June 2026 dates, no unpaid leave, no customs, and academic configurations at 37 h. The eight Unit files pass locally.

## Tests that will turn red, for TASK-15050-T
All are Docker-gated or CI-only, argued from the code rather than run.
1. **`ScreenMonthNormTests.FractionChange16March2026_Shows81Point40`**: the test expects 81.40. With each day at its own fraction (W2d-3) the figure is 10 × 7.40 + 12 × 3.70 = **118.40**, on both screens.
2. **`LeaverAccrualEndCapTests.Summary_NormHours_UseTheOkVersionOfTheMonthRead_NotTheLiveUsersColumn`**: April 2026 expects 22 ÷ 5 × 37 = 162.80. Three weekday holidays (2, 3 and 6 April) count 0, so the figure is 19 × 7.40 = **140.60**.
3. **`YearOverviewTests.OkVersionStraddle_2026Cutover_NormHoursPerSideCorrect_EntitlementConfigAnchorsAtYearStart`**: January is 6.00 × 21 (1 January counts 0) and May is 7.00 × 19 (14 and 25 May), so the per-weekday cross-check fails too.
4. **`YearOverviewTests.AnnualActivity_AcademicProfile_NormHoursNullAllMonths`**: academic staff now get a figure every month (W2d-2).
5. **`S120SkemaSpecRuntimeTests.Month_Get200_FullCompositeTree_ApprovalNullBranch`**: its exact key set of 18 is now 19 with `days`.
6. **`DatedRecordTimelineParityTests.EveryDay_OnEqualsTheResolver_OverlapAndThreeGapKinds`**: the timeline's records now carry `PartTimeFraction`, and the test's expected records do not.
7. **Smoke `Backend_RuleEngineHop_AbsenceAndCompliance_ComposedStack`**, depending on the date: `PickUniqueFutureWeekdays` books vacation on the first weekday on or after 1 January. When 1 January falls on a weekday (about 5 days in 7) that is Nytårsdag, and the save now answers 422.
8. **e2e `skema-registration.spec.ts`** can flake: its mid-month band includes 17 May 2027 and 13, 14 and 17 April 2028. I estimate about 1 run in 40 fails.

Still green, for a different reason: `SkemaMonthlyAccrualGuardTests.ImmediateCareDay_BeyondQuota_Rejected422` posts on 6 April 2026, which is now refused as a non-working day rather than for exceeding the day. The OpenAPI drift checks will be red until the REGEN.

## Measured
- **Month read** (no lock is taken):
  - Customs: 1 pooled read per organisation the month's records name, usually 1.
  - Flex membership: 1 pooled HR-facts read per day, 28–31.
  - Profile and configuration reads are unchanged per working day, and a weekday holiday now reads none.
- **Save before the lock:** at most 3 pooled customs reads per organisation (the provisional quota figure, the advisory bound, the advisory chain).
- **Save inside the employee lock**, on its `(conn, tx)`: up to 4 customs reads per organisation, one per freshly made reader (the authoritative consumption, the bound, the chain, the derivation). No extra profile or configuration-layer reads; the new read replaces the old one-for-one.
- **Re-deriving writers:** `DeriveUseAsync` adds 1 customs read on the transaction per re-derived working day, beside F12's three layer reads. This is marked `shortcut(pending)`.
- **W2d-10:** the transactional entry itself adds no read.

## Brief contradictions
- The brief says `consumptionBasis` and the planned hours are separate fields. They are one figure. I serve it twice (in `consumptionBasis` and in `days[].plannedHours`), computed once.
- `ComputeNormForProfileAsync` (pooled) now has no production caller. I kept it because `ScreenParityTests` and `TransactionalDerivationTests` call it.

## Declared deviations
- The rulings as built: W2d-1 (the custom resolved inside `DeriveUseAsync`, signature unchanged), W2d-2, W2d-3, W2d-4, W2d-9, W2d-10. W2d-16: TASK-15051 can call `CustomOfTheDay.OnPool().SelectAsync(org, agreement, day)` and test the result for a whole paid day off given to everyone.
- New members default to "no custom" so that existing test code still compiles:
  - `DeriveDay`'s `customHours` defaults to 0, and both production callers pass it.
  - `DatedRecord.PartTimeFraction` is optional; a hand-built record reads the month-end fraction.
  - `ConsumptionCalculator`'s custom service is optional; without it nothing is read and no day has a custom.
- `QuotaUseDeriver.AllocateDay` was extracted inside the granted file, so the month read and the derivation share one allocation call.
- **Not in the brief:** the child's-sick chain now treats a day whose paid custom fills the planned day as used up. Without this, my bound change would refuse an illness that spans a whole customary day.
- The refusal body gains `customaryDayCredit` (the brief's hint).
- The comment-only edits run slightly past the granted line ranges, to `ApprovalEndpoints:1401` and `EntitlementMapping:31-39`.
- A record gap on a weekday holiday no longer fails the month (a nuance of ruling T8), because no record is read for a day that carries no norm.

## Not built / not checked
- No Docker test or real database figure was run locally; everything Docker-gated is CI-pending.
- The screen is TASK-15052's. The OpenAPI REGEN is the Orchestrator's.
- I did not build a range read of the HR-facts timeline. That needs `EmployeeHrFactsRepository`, which is outside my scope.

## Found, not fixed
- `ApprovalEndpoints.cs:1355-1376`: the (2h1) remark and the log text still say every row falls back to 1.0. It now applies only to days no record covers; this is for TASK-15054.
- `IPartTimeFractionBatchReader.cs:7`: the doc is stale for the same reason.
- `fullDayNormAtMonthEnd` can now mislead under office hours: 3.70 against the divisor's 3.75 at fraction 0.5.
- A care or senior day cannot be booked on a day carrying a part-day paid custom: the full-day guard demands the whole planned day, and the bound allows planned minus the custom. It is the same consequence as the owner's 2026-11-10 ruling on worked hours.
- Stale test comments: `TeamOverviewAggregateTests:536-538`, `Adr032ConsumptionPinTests:196-198` and `:439-440`, `SkemaFullDayOnlyGuardTests:29` and `:187`, `PartTimeNormExpectedTests:21`, `ScreenMonthNormTests:100`.

## Shortcuts taken
- `ConsumptionCalculator.cs:274`: one customs read per re-derived day. The upgrade comes with F12's upgrade. Low.
- `SkemaEndpoints.cs:737`: one HR-facts read per day of the month. The upgrade is a range read on the repository. Low.
- Retired: `shortcut(QUAL-BF-001)`.

## Gate results
- Build: 0 errors, 145 warnings (baseline 145, none new).
- Unit 2259/2259, DemoSeed 203/203, Regression `Category!=Docker` 220/220.
- GOLDEN-CHECK and the diff over tests, frontend, docs, docker and tools both print nothing.
- No lock was added: lock census unchanged at 21 exclusive and 3 shared.

The working report is at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15050-report.md` (an earlier, shorter draft; this message is the complete report).
