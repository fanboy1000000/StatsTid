*Saved verbatim by the Orchestrator on 2026-12-03, from the `test-qa` agent's final message (Step 5a cycle 3).*

TASK-15031-T-C3-REPORT

Cycle 3 is committed as `20753f07` on top of `58368568`, tests only. The message starts `S150 TASK-15031-T (5a c3)` and ends with my Sonnet 5.5 Co-Authored-By line. I did not merge or push. The local gate is green. The AC-C1k fact is CI-pending and I could not run it, so I checked its create by reading the code.

## 1. AC-C1k's create dates
The file is `tests/StatsTid.Tests.Regression/Payroll/PositionOverrideDeactivationPayrollTests.cs`.

- **Create date.** The override create is now dated Monday `2026-05-04`. It was Friday 1 May, which the Monday rule refuses (`PositionOverrideRepository.cs` → `AppliesFromRules.RequireMondayForChangedFields`).
- **Deactivation date.** The deactivation is now Monday `2026-05-11`.
  - A deactivation also changes the in-force weekly norm (35 back to none), so the Monday rule applies to it too.
  - 11 May is not before the create's 4 May, which satisfies the "not before predecessor" rule.
- **Docstring.** It now gives both Mondays and the reason.
- **Hand values:** unchanged. A closes 168.80 and B closes 160.00.
  - A: norm 22 × 7.00 = 154.00, worked 162.80, delta +8.80, and 160.00 + 8.80 = 168.80.
  - B: norm 162.80, delta 0, closing 160.00. June is after 11 May, so B's override is already deactivated.

**Create rules checked by reading.**
- **Monday rule:** the create is dated 4 May (a Monday).
- **Not before predecessor:** the key (AC, OK26, `SPECIALIST`) has no seeded override, only RESEARCHER and DEPARTMENT_HEAD are seeded, so there is no predecessor.
- **Single-ACTIVE index:** no other override exists for the key, so there is no conflict.
- **Body shape:** it is the shared `OverrideBody` (normPeriodWeeks 4, `weeklyNormHours` 35.0, `maxFlexBalance` null). The seeded RESEARCHER row also has a null `max_flex_balance`, so null is a legal value.
- **Position:** `SPECIALIST` is in the seeded positions list for AC.

## Every other create in the stack's Docker facts
I diffed `8151e7a6..HEAD` over `tests/StatsTid.Tests.Regression` for override, configuration, profile and appliesFrom writes. I checked each and none is a date-rule risk:
- **WP4:** `SetEmploymentWindowAsync` is an `employment_end_date` update, not a configuration create, so the Monday rule does not apply.
- **WP11:** a flex-ledger seed plus employee and approval seeds. No configuration create.
- **`FlexCapCrossingTests`:** no override or configuration create. A flex-ledger seed (May closing 98), an approved-month seed, the Skema save and the recalculate route. The recalculate reopens June by removing its approval row.
- **FX1 and FX2:** only the docstrings and names changed. Their `SupersedeProfileAsync` calls (effective Monday 7 September and Monday 14 September) are existing and untouched. Both dates are Mondays.
- **`MonthlyCoreRouteTests`:** in-process engine calls, with no database and no configuration create.
- **`PositionOverrideDeactivationPayrollTests`:** the one real override create and deactivation. That is the fixed pair above.

## 2. The warning that disappeared (146 → 145)
I built `2ae38201` and the new tip with `--no-incremental` and diffed the unique warning lines. The base gives 146 and the tip 145. The only difference is this warning, from the old version of the fact:

`tests\StatsTid.Tests.Regression\Payroll\PositionOverrideDeactivationPayrollTests.cs(82,9): warning xUnit2029: Do not use Assert.Empty to check if a value does not exist in a collection. Use Assert.DoesNotContain instead.`

It was the old `Assert.Empty(payouts)` over a filtered `FLEX_PAYOUT` list, which the rewrite no longer has. Nothing else moved: the tip's 145 is the base's 146 minus this one. The only other diff line is the build's own timestamp line.

## 3. Gate (tip `20753f07`), same lock wrapper, foreground, `-m:2`
- **Build:** 0 errors and 145 warnings, against the baseline of 146 (the one fewer is the warning above).
- **Unit:** 2223 of 2223 pass.
- **DemoSeed:** 202 of 202 pass.
- **Regression `Category!=Docker`:** 213 of 213 pass.
- **Lock census:** `PayInputsLockCallSiteCensusTests` passes, so the pay-inputs lock stays at 21 exclusive and 3 shared.
- **GOLDEN-CHECK and `git diff --stat 8151e7a6 HEAD -- src tools docker frontend`:** both print nothing. The tree is clean.

## Docker facts for CI-W2 (all CI-pending)
The list is unchanged from cycle 2 apart from AC-C1k's dates:
- `PositionOverrideDeactivationPayrollTests.DeactivatedBeforeMonth_StopsApplying_WeeklyNormReverts`: A 168.80, B 160.00. It is red if payroll ignores the deactivation (B 168.80) or never reads a database override (A 160.00).
- `WeeklyPayrollTests.Leaver_LastDayWed30Sep_PaysNoOvertime_SeptemberClosesAtZero_Forfeits480` (WP4).
- `WeeklyPayrollTests.Flex_TwoMonths_NoCentralCap_SeptemberCloses105_NoPayout_OctoberFed105` (WP11).
- `FlexCapCrossingTests.Export_StoredSickDayCredit_CarriesTheBalanceOverTheOldCentralCap_NoPayout`.
- `FlexCapCrossingTests.Correction_StoredSickDayCredit_CarriesTheBalanceOverTheOldCentralCap_AddsNoFlexPayoutLine`.
- `SplitMonthPayrollTests.Flex_AcToDepartmentHeadMidMonth_ClosesAt190_NoCapRead` (FX2).
- `SplitMonthPayrollTests.Flex_SplitAfterWeek1_95Plus10Minus8_ClosesAt97_NoPayout` (FX1, premise only).

## Not built / not checked, brief contradictions, found-not-fixed, shortcuts
- **AC-C1k route rules:** I checked the override create's date and route rules by reading `PositionOverrideRepository.cs` and the shared body helper. The create route has other validations I did not read end to end.
- **Nothing else new.**

Not written: `...\scratchpad\reports\TASK-15031-T-c3-report.md`, because the instruction says not to write report files. This message is the report.
