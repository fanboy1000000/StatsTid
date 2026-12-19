TASK-15093-T-FIX-C1-REPORT

The fix is committed as `c12fd608` on `worktree-agent-a5f2cc7a2dc45069f`, not merged, and the gate is green. `git log --oneline -3` at the start printed `17af8131` (the Orchestrator's two comment-only src edits), `5e4cc951` and `80a08bb5`. `git diff --stat 17af8131 HEAD -- src` is empty, so only tests changed.

## Remark corrections
- **Codex WARNING 2.** Three remarks now say a request without both members is refused with the fixed 400 "An agreement configuration is required.": `PayrollAbsenceRequestTests.cs:16` and `:67`, and `PayrollCalcAuditSmokeTests.cs:134` (the remark only; no Smoke assertion changed).
- **Fable NOTE, garbled remark.** `EngineConfigRequiredTests.cs:275` now says the two other matrix rows pass on the parent too, so they are kept behaviour (kind R).
- **Fable WARNING, evidence remarks.** The remarks at `AbsenceRuleTests.cs:68`, `AbsenceClassificationTests.cs:173` and `RegressionTests.cs:316` now name only the reds the logs show.

## Mutations
Each was applied to `src`, run on the Unit and Regression subsets, then reverted. `git diff --stat -- src` was empty after each.

- **L-10** (the configured `Evaluate` returns no lines): 42 Unit and 6 Regression reds.
  - **Unit:**
    - `Vacation_ProducesVacationTimeType`, `ChildSick_ProducesCorrectTimeType`, `Evaluate_ChildSick2_…`, `Evaluate_ChildSick3_…` and `Evaluate_SpecialHolidayAllowance_…`.
    - `Evaluate_WithHoursWorkedThatDay_LineIsTheRoomLeft`, all 5 rows.
    - `Evaluate_StoredHoursBelowTheRoom_AreKept`, `PartTime_ProRatedAbsenceHours` and the new `Evaluate_AbsencesOutsideThePeriod_GiveNoLine`.
    - The golden theory, **all 12 rows including VACATION**.
    - `…_WithHoursWorked_IsTheRoomLeft`, all 12 rows.
    - Five `MonthlyCoreTests`.
  - **Regression:**
    - `PayrollChain_TraceabilityProof_EveryLineItemHasRuleId` (the absence leg).
    - `PayrollChain_AbsenceScenarios_AllNewTypesCorrect` and `…_DayBoundCutsTheMondayRow`.
    - `EvaluateAbsence_RequestWithoutConfigOrEntries_Refused400FixedSentence` (its 7.40 control line).
    - `ARowAllocatedZero_HasNoLine` and `ConfigAndEntries_LineCarriesTheAllocatedHours`.
  - The AC chain's empty-list assertion is not red under it, as expected.
- **L-11** (`Result()` stamps rule id "X"): 0 Unit reds and 3 Regression reds.
  - `PayrollChain_ACEmployee_ProducesNoMerarbejde_NoOvertime`, which is the restored rule-id assertion, red as intended.
  - `PayrollChain_TraceabilityProof_EveryLineItemHasRuleId`.
  - `PayrollChain_AbsenceScenarios_AllNewTypesCorrect`.
  - The AC chain's `Assert.Empty(absenceResult.LineItems)` is not mutation-proven, because no realistic mutation adds a line for no absence. The remark at `RegressionTests.cs:316` says so.
- **L-12** (`InPeriod` removed from `Evaluate`): 1 Unit red, `Evaluate_AbsencesOutsideThePeriod_GiveNoLine`, and 0 Regression reds.

## Corrected evidence sentence
The earlier sentence "Every re-pinned fact is red under at least one of these" was wrong. It is replaced by this:
- Under L-1 to L-9, `Vacation_ProducesVacationTimeType` and the golden theory's VACATION row were red under none, because L-3's fixed type is "VACATION" itself.
- They are red under L-10, which reddens `Vacation_ProducesVacationTimeType` and all 12 rows of the golden theory.
- The AC chain's rule-id assertion is red under L-11.
- The AC chain's empty-list assertion is the only restored pin not mutation-proven.

## The new fact
`AbsenceRuleTests.Evaluate_AbsencesOutsideThePeriod_GiveNoLine` (kind R, since the filter exists on the parent).
- **Setup:** AC OK24, period Tuesday 9 to Thursday 11 April 2024, no work. A 7.4 h vacation is dated Monday 8 (the day before), Wednesday 10 (inside) and Friday 12 (the day after).
- **Derivation:** planned is 37.0 ÷ 5 = 7.40 on each of those weekdays, so room is 7.40 and each row would be paid min(7.4, 7.40) = 7.40. Without the filter that is three lines. With it, exactly one line: Wednesday 10 April, 7.40.
- **Red condition:** L-12 gives three lines.

## Counts
- **Build:** 0 errors, 145 warnings (`--no-incremental`).
- **Unit:** 2500 + 1 new fact = **2501**.
- **DemoSeed:** 203.
- **Regression `Category!=Docker`:** 224, unchanged, since no Regression fact was added.
- **GOLDEN-CHECK (`16a628b5..HEAD`):** empty.

## Searches
- **Narrowed W3c-14** (`GetNormCreditHours|GetNormReductionHours|RequestWithoutConfig_Still200`, in `src` and `tests`): prints nothing.
- **RETIRE-CHECK:** prints only the allow-list files: `LocalAgreementProfileMigrator`, `EndExclusiveMigrationTests`, `LegacyProfileSchema`, `ProfileMigrationTests`, the two retired-member test files and the two PreWaveOne JSON fixtures.
- **BLOCK-CHECK:** prints only `BackdateWorklistS144SchemaTests.cs:66`.
- **Widened spelling check:** I did not re-run it separately. RETIRE-CHECK's hit list contains the two PreWaveOne JSON fixtures, the files the check was previously reported to print.

## Found, not fixed
Nothing new.
