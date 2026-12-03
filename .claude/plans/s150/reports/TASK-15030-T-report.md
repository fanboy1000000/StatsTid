*Saved verbatim by the Orchestrator on 2026-12-03, from the `test-qa` agent's final message.*

TASK-15030-T-REPORT

Branch `worktree-agent-a0bace71e2038bdc9` (the Orchestrator's `s150-15030`): one commit, `eccbcd5f`, on `eb7cfb7a`. It touches `tests/**` only. Not merged, not pushed. The commit ends `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`. A short copy of this report is at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15030-T-report.md`.

**Headline.** The monthly core is pinned from the spec: June 2025 closes +6.00 h, there is no overtime, merarbejde or supplement line, and the marker is `monthly-norm-v1`. All 34 failing weekly-core facts are re-pinned or retired. One gap needs your decision: about 15 Docker facts on the real engine still pin weekly overtime and will be red at CI. I did not edit them (see "Found, not fixed").

## First action
- HEAD `eb7cfb7a`, tree clean. `git log --oneline -3` showed `eb7cfb7a`, `ae6127fd` and `10964ad6`.

## Gate (tip `eccbcd5f`)
- **Build:** 0 errors, 146 warnings (baseline 146), `--no-incremental`, `-m:2`, under the lock.
- **Unit:** 2161/2161. That is 2114, minus 3 retired, plus 50 added.
- **DemoSeed:** 202/202.
- **Regression `Category!=Docker`:** 205/205. That is 186, plus 19 added (`MonthlyCoreRouteTests`); the 7 failing facts are re-pinned in place.
- **Lock census:** 21 exclusive and 3 shared (`PayInputsLockCensusTests.EveryPayInputsLockCallSite_HasADisposition` green).
- **GOLDEN-CHECK:** prints nothing.
- **`git diff --stat eb7cfb7a HEAD -- src tools docker frontend`:** prints nothing.
- **Marker census:** `git grep "weekly-timeline-v4" -- src tests` prints 8 lines, all classified below.
- **Docker facts:** `Replay_V4ManifestUnderV1Engine_RefusesReplayEvaluationModelChanged` is CI-pending. No other Docker fact was edited, except marker literals in files shared with local facts (see the census).

## Facts added or re-pinned
All F facts were run on master `10964ad6` (the test tree copied onto it, the N file left out). Each failed there as quoted. All are local (not Docker) unless stated.

**`MonthlyCoreTests`, Unit.** It is a partial class: `MonthlyCoreTests.cs` holds the F and R facts, `MonthlyCoreTests.Customs.cs` the N facts.

| Fact | Kind | Spec value and derivation | Master failure |
|---|---|---|---|
| `June2025WorkedExample_ClosesPlus6` | F | Norm 21 weekdays − 9 June = 20 × 7.40 = 148.00. Worked 20 × 7.40 + 6.00 = 154.00. Delta and closing +6.00. | norm Expected 148,00 Actual 155,40; delta Expected 6,00 Actual −1,40 |
| `June2025_HK_NoOvertimeLine` | F | Overtime result is a success with no line, on the timeline and the legacy route. | week 16–22 June held OVERTIME_50 3.00 + OVERTIME_100 3.00 dated 22-06-2025 |
| `June2025_AC_NoMerarbejdeLine` | F | No MERARBEJDE or overtime line; flex delta +6.00. | `MERARBEJDE 6,00` dated 22-06-2025 |
| `June2025_HK_SupplementCalcIsEmpty` | F | `SUPPLEMENT_CALC` success with no line over the 17:00–23:00 entry. | `EVENING_SUPPLEMENT 6, 1,25` |
| `SickDayOnAHoliday_AllocatedZero_NoLine_Clipped` | F | Monday 6 April 2026: norm 0, credit 0, no line, clipped (SICK_DAY, 7.4, 0). | line `SICK_DAY 7,4` emitted |
| `OfficeHours_FullTimer_SickDayAllocatedTheWindow_NormUnchanged` | F | Window 08:00–14:00 gives planned 6.00; the line is 6.00; norm 7.40; delta 6.00 − 7.40 = −1.40; clipped 7.4 to 6.00. | line Actual 7,4 |
| `OfficeHours_HalfTimer_PlannedIsWindowTimesFraction_375` | F | 450 × 0.5 ÷ 60 = 3.75; norm 3.70; delta +0.05. | Expected 3,75 Actual 3,70 |
| `AnnualActivityAgreements_SettleFlexOnTheMonthNorm` (AC_RESEARCH, AC_TEACHING) | F | Norm 148.00, worked 148.00, closing 0.00. | norm Actual 155,40; delta Actual −7,40 |
| `AbsenceRoute_RefusesAFractionOutsideZeroToOne` (0 and 1.01) | F | Fixed sentence "The profile's PartTimeFraction must be greater than 0 and at most 1." | `No exception was thrown` |
| `UnknownBasis_OnAWorkingDay_IsRefusedByName` | F | `"FOO"` is refused with the basis sentence on both entry points. | `No exception was thrown` |
| `LegacyRule_OnTheCore_RefusesAFractionOfZero_AsAFailedResult` (OVERTIME_CALC, NORM_CHECK_37H) | F | A failed result carrying the fraction sentence (deviation 6). | `Assert.False() ... Actual: True` |
| `TimelineRoute_RefusesAPieceFractionOutsideZeroToOne` (0 and 1.01) | R | The existing refusal. | passes on master, as an R fact should |
| `EmptyBasis_ReadsAsParagraph7Nr2_NoRefusal` | R | `""` reads as § 7 nr. 2: a sick day of 7.4 on 8 June 2026 is allocated 7.4, with no refusal. | passes on master, as an R fact should |

**N facts in `MonthlyCoreTests.Customs.cs`.** Fixture: HK OK26, one piece on Friday 5 June 2026, norm and planned 7.40.
- **`WholeDayCustom_IsCreditedFirst_VacationUnderItIsClippedToZero`:** custom credited 7.40, vacation allocated 0 and named in `ClippedAbsences` (2026-06-05, VACATION, 7.4, 0), no `ABSENCE_CALC` line, delta 0.00.
- **`WholeDayCustom_NetsOffWorkedHours`:** 3.00 h worked credits 4.40, delta 0.00; 8.00 h worked credits 0, delta +0.60.
- **`HoursCustom_ScalesByTheFraction_RoundedOnceHalfToEven`** (the R-D46 values):
  - 3.70 h, fraction 1.0, 5.00 h worked: 2.40, delta 0.00.
  - 3.70 h, fraction 0.5, 1.00 h worked: 1.85, delta −0.85.
  - 3.25 h, fraction 0.5, no work: 1.625 rounds half to even to 1.62, delta −2.08.
- **`FromTimeCustom_IsTheWindowAfterTheTime_ScaledByTheFraction`** (Friday window 08:00–16:00 unless stated, no work):

  | Basis | Fraction | From | Credited | Delta |
  |---|---|---|---|---|
  | OFFICE_HOURS | 1.0 | 12:00 | 4.00 | −3.40 |
  | OFFICE_HOURS | 0.5 | 12:00 | 2.00 | −1.70 |
  | none | 1.0 | 12:00 | 4.00 | −3.40 |
  | none | 0.5 | 12:00, window to 15:40 (220 min) | 1.83 | −1.87 |
  | OFFICE_HOURS | 1.0 | 07:00 | 8.00 | +0.60 |
  | OFFICE_HOURS | 1.0 | 16:00 | 0 | −7.40 |

  The 15:40 row rounds once: 220 × 0.5 ÷ 60 = 1.8333, so 1.83 (rounding the hours first would give 1.84).
- **`FromTimeCustom_OnAFridayWithNoWindow_IsRefusedByName`:** refused with the window sentence.
- **`FromTimeCustom_OnAHolidayOrWeekend_IsWorthZero_NotRefused`:** Good Friday 3 April and Saturday 6 June 2026 give credit 0, norm 0, delta 0, and nothing is refused.
- **`FrozenOnRequestCustom_CreditsNothing`** (name is contract; R7):
  - Vacation 7.4 with an `ON_REQUEST` custom: credit 7.4, not clipped, its `ABSENCE_CALC` line 7.4, delta 0.00.
  - Without the vacation: credit 0, delta −7.40.
- **`ClosureDay_CreditsNothing_TheNormStillCounts`:** credit 0, delta −7.40.
- **`OffSchemeDays_StayOutOfFlex_ButNotOutOfPay`:** 1–9 June off, 10–30 June on, 8.00 h on all 22 weekdays.
  - On-scheme weekdays: 3 + 5 + 5 + 2 = 15.
  - Worked 120.00, norm 111.00, delta and closing +9.00.
  - The `NORMAL_HOURS` lines still number 22 and sum 176.00.
- **`OffSchemeDay_KeepsItsAbsenceLine_AndChangesNoFlexFigure`:** a 7.4 sick day on the off Wednesday 3 June still pays 7.4 through the absence route. Flex credits stay 0, norm 111.00, delta −111.00, nothing clipped.
- **`AbsentCustomsAndMembership_ReadAsNoCustomAndOnTheScheme`:** absent customs and membership read as no custom and on the scheme. This is the R-D43 optional-member pin.
- **`AnUnreadableCustomaryDay_IsRefusedByName_OnBothEntryPoints`:** 12 cases.
  - Covered: every day-function sentence and the list sentence (null entry, duplicate date), each on the timeline and absence entry points.
  - The 12th case: an office-hours window ending before it starts. With basis `OFFICE_HOURS` this gets the basis sentence; with no basis it gets the window sentence. I pinned both.
- **`CustomaryDays_WithoutAConfigAndEntries_AreRefusedByName`:** the sixth sentence.

**`MonthlyCoreRouteTests`, Regression host, in process, not Docker.** 19 facts. Master failures quoted from the Regression run on master.
- **`Timeline_AnswersThreeRowsInOrder_TheMarker_AndTheMonthsFlex`:** ADR-043's example over HTTP.
  - Rows `OVERTIME_CALC`, `NORM_CHECK_37H`, `FLEX_BALANCE`, in that order (kind R).
  - Overtime row empty.
  - `evaluationModel` `monthly-norm-v1`.
  - Worked 154.00, norm 148.00, delta and new balance +6.00.
  - Master: overtime row `Expected: 0 Actual: 2`; marker `Actual: "weekly-timeline-v4"`.
- **`Timeline_UnreadableInput_Is400FixedSentence_Never500`** (6 cases) and **`AbsenceRoute_UnreadableInput_Is400FixedSentence_Never500`** (6 cases). Each answers 400 with a body of `success` and `error` only, never 500. Master: `Expected: BadRequest Actual: OK`.
- **`AbsenceRoute_CustomsWithoutConfigAndEntries_Is400`.** Master: `Expected: BadRequest Actual: OK`.
- **`AbsenceRoute_FractionOutsideZeroToOne_Is400`** (0 and 1.01). Master: `Expected: BadRequest Actual: OK`.
- **`Timeline_FractionOutsideZeroToOne_Is400`** (2 cases): kind R, passes on master.
- **`LegacyAndFlexRoutes_FractionOfZero_Is400_NotA500`.** Master: flex route `Expected: BadRequest Actual: OK`.

**Docker, CI-pending.**
- **`Replay_V4ManifestUnderV1Engine_RefusesReplayEvaluationModelChanged`** (RP8c, beside RP8b). A month recorded under `weekly-timeline-v4` is refused `replay-evaluation-model-changed` once the engine answers `monthly-norm-v1`. Kind R: the guard exists, and RP8b pins it for v3. Red conditions: MD-34.

## Mutations
Each ran in a detached worktree at `eccbcd5f`. The change was applied with a script. I ran the full Unit suite. Afterwards the worktree was clean and removed (`git worktree remove --force`, then prune). None is a Docker mutation. I did not run Regression under mutation, because none of its facts asserts a credited value.

| Id | Change | Facts red | One assertion failure |
|---|---|---|---|
| **M-43** | the core credits an `ON_REQUEST` custom too (`AbsenceRule.CustomHours`) | `FrozenOnRequestCustom_CreditsNothing` (only) | `Assert.Empty() Failure: Collection was not empty [ClippedAbsence { Date = 05-06-2026, AbsenceType = VACATION, Stored = 7,4, Credited = 0,00 }]` |
| **15030-T/L-1** | `HOURS` not scaled by the fraction (`CustomaryDayHours.cs`) | `HoursCustom…` (3.70 × 0.5, 3.25 × 0.5) | `Expected: 1,85 Actual: 2,70`; `Expected: 1,62 Actual: 3,25` |
| **L-2** | the window part not scaled | `FromTimeCustom…` (OFFICE_HOURS 0.5, none 0.5 at 15:40) | `Expected: 2 Actual: 4,0`; `Expected: 1,83 Actual: 3,67` |
| **L-3** | no-window refusal runs before the holiday and weekend check | `FromTimeCustom_OnAHolidayOrWeekend…` (both days) | `AgreementConfigRefusedException : A customary day from a clock time needs a well-formed office-hours window on its weekday.` |
| **L-4** | a closure day credited like a paid day | `ClosureDay_CreditsNothing…` | `Expected: 0 Actual: 7,40`; `Expected: -7,40 Actual: 0,00` |
| **L-5** | membership ignored (`OnFlexScheme = true`) | `OffSchemeDays…`, `OffSchemeDay_KeepsItsAbsenceLine…` | `Expected: 120,00 Actual: 176,00`; `Expected: 111,00 Actual: 162,80` |
| **L-6** | the empty basis passed through | `EmptyBasis_ReadsAsParagraph7Nr2…` | `AgreementConfigRefusedException : The agreement configuration's PaidAbsenceCreditBasis must be PARAGRAPH_7_NR_2, OFFICE_HOURS or none, …` |
| **L-7** | the custom's credit passed to the allocation as 0 | 10 facts: `WholeDayCustom_IsCreditedFirst…`, `WholeDayCustom_NetsOffWorkedHours (3)`, `HoursCustom…` (3.70/1.0/5, 3.70/0.5, 3.25/0.5), `FromTimeCustom…` (5 rows) | `WholeDayCustom_IsCreditedFirst…`: `Assert.Single() Failure: The collection was empty` (vacation not clipped); `HoursCustom…`: `Expected: 2,4 Actual: 0` |

The two L-5 facts were red in my run; the delta row (+9.00 against +13.20) was cut off in the output.

## Marker census
At base there were 23 lines in 14 files.
- **14 code literals** moved to `monthly-norm-v1`, labelled `// S150 r3.1 S1-2: v4 -> v1`. Each stands for the live engine's marker:
  - stubs and defaults: `FlexLedgerHostHarness:166`, `ReplayEchoRuleEngine:66` (default), `TestFixtures:449`, `EmploymentWindowPcsFixture:514`, `SplitMonthPcsTests:94`;
  - recorded plan inputs built by the test: `MembershipRecheckTests:291` and `:333`, `PayInputsRecheckTests:82`, `FrozenConfigRoundTripTests:330`, `PlanInputsStageOneMembersTests:122`;
  - W0-manifest facts: `W0ManifestReplayTests:93`, `MembershipBoundaryFreezeTests:510` (re-pinned to the live marker, as ruled: a proof stored without wave 1's members still replays under the same marker);
  - the marker pins: `EvaluationModelMarkerTests:35`, `RestPeriodNotCheckedTests:304`.
- **8 doc lines moved to v1** (they described the live marker): `ReplayEchoRuleEngine:47`; `ReplayFrozenInputsTests:347`, `:375`, `:377`; `TestFixtures:386`; `W0ManifestReplayTests:9`; `EmploymentWindowPcsFixture:482`; `MembershipBoundaryFreezeTests:480`.
- **1 history line kept:** `RestPeriodNotCheckedTests:295`.
- **No hit stood for a manifest recorded under an older marker,** so no existing fact had to change to expect a refusal. The v1, v3 and v4 refusals are RP8, RP8b and the new RP8c.

At the tip, 8 lines remain:
- **`WeeklyTimelineCore.cs:208`** (src): TASK-15030's v1 history paragraph.
- **`EvaluationModelMarkerTests:38` and `:41`:** my v4 → v1 history comment.
- **`RestPeriodNotCheckedTests:295`:** history.
- **`ReplayFrozenInputsTests:404` and `:423`:** RP8c, the v4 manifest recorded under an older marker, expected refused.
- **`MonthlyCoreRouteTests:27` and `:124`:** comments saying what master answers.

## Renames (old → new)
- `Timeline_EvaluationModel_IsWeeklyTimelineV4` → `Timeline_EvaluationModel_IsMonthlyNormV1`.
- `RestPeriodNotCheckedTests.ReplayMarker_IsWeeklyTimelineV4_RestCheckMovedNone` → `ReplayMarker_IsMonthlyNormV1_RestCheckMovedNone`.
- `ReplayFrozenInputsTests.Replay_V3ManifestUnderV4Engine_…` → `Replay_V3ManifestUnderV1Engine_RefusesReplayEvaluationModelChanged`. The old name would have lied.
- The 34-fact re-pins below also renamed 21 facts; the old and new names are in each row.

## The weekly core's tests, one by one
Each fact failed on master as quoted from the Unit and Regression runs on `10964ad6`.

**`SupplementRuleTests`: 7 re-pinned to `Assert.Empty` (S1-10), 1 retired.**
- The rest keep their inputs; each name now ends `…ReturnsNoSupplementLine`.
- Re-pinned: `HK_EveningWork_ReturnsEveningSupplement` → `HK_EveningWork_ReturnsNoSupplementLine`, `HK_NightWork_ReturnsNightSupplement` → `HK_NightWork_ReturnsNoSupplementLine`, `HK_SaturdayWork_ReturnsWeekendSupplement_AtSaturdayRate` → `HK_SaturdayWork_ReturnsNoSupplementLine`, `HK_SundayWork_ReturnsWeekendSupplement_AtSundayRate` → `HK_SundayWork_ReturnsNoSupplementLine`, `HK_HolidayWork_ReturnsHolidaySupplement` → `HK_HolidayWork_ReturnsNoSupplementLine`, `Holiday_TakesPrecedence_OverWeekend` → `Holiday_OnASaturday_ReturnsNoSupplementLine`, and `PROSA_EveningWork_SameAsHK` (name kept).
- Retired: `HK_StoreBededag2023_UnderOK24Config_EarnsHolidaySupplement`. Its premise, a holiday supplement line, is gone. The calendar half, Store Bededag 2023 as a holiday whatever the OK version, is already pinned at `DanishCalendarTests.cs:82-83`.

**`OvertimeRuleTests`: 5 re-pinned (REF:20).** I added an `EvaluateCore` helper so each also pins where the hours went.
- `AC_ExcessHours_ProducesMerarbejde_NotOvertime` → `AC_ExcessHours_ProducesNoMerarbejde_TheyAreFlex`: 40.00 against 37.00, no line, delta +3.00.
- `HK_38Hours_ProducesOvertime50Only` → `HK_38Hours_ProducesNoOvertime_TheHourIsFlex`: delta +1.00.
- `HK_42Hours_ProducesOvertime50_And_Overtime100` → `HK_42Hours_ProducesNoOvertimeAtEitherTier_TheyAreFlex`: 42.00, delta +5.00.
- `PROSA_Overtime_SameAsHK` (name kept): 39.00, delta +2.00.
- `PartTime50_ProRatedThresholds` (name kept): norm 18.50, worked 20.00, delta +1.50.

**`WeeklyTimelineCoreTests`: 7 re-pinned, 2 retired.** Later assertions that had never run were judged and added.
- `…PaysOvertime50_300_DatedSunday20Sep_Only` → `…PaysNoOvertime_TheThreeHoursAreFlex`: delta +3.00 kept.
- `Core_ClosingWeek_SettledByOctober_Dated4Oct_SeptemberPaysNothing` → `…PaysNoOvertime_SeptemberFlexPlus480_OctoberCountsOnlyItsOwnDays`: September +4.80, October 162.80 and delta 0, no October lines.
- `Core_Leaver_LastDayTue29Sep_Pays120And200_Dated29Sep` → `…_PaysNoOvertime_NormCoversEmployedDaysOnly`:
  - Norm 21 × 7.40 = 155.40; worked 158.60; delta +3.20.
  - Judged and added: flex norm and delta.
- `Core_Starter_Thu3Sep_OpeningWeekNormOnlyEmployedDays_1480` → `…_Thu3Sep_NoOvertime_NormOnlyEmployedDays_1480`:
  - Norm 20 × 7.40 = 148.00; worked 149.20; delta +1.20.
  - Judged and added: flex norm and delta.
- `Core_OpeningWeekFractionChange_Tue1Sep_Norm3140_Thr3396_HK256And604` → `…Tue1Sep_HK_NoOvertime_Norm13200_FlexPlus800`:
  - Norm 22 × 6.00 = 132.00; worked 4 × 8 + 18 × 6 = 140.00; delta +8.00.
  - 7.40 × 0.811 = 6.0014, which is 6.00.
- `Core_OpeningWeekFractionChange_Tue1Sep_AC_Merarbejde860` → `…Tue1Sep_AC_NoMerarbejde_FlexPlus800`: AC, delta +8.00.
- `Core_MidWeekFractionChange_Wed16Sep_Norm3280_Thr3547_HK267And453_AC720` → `…Wed16Sep_NoOvertime_FlexPlus720_HKAndAC`:
  - Norm 11 × 7.40 + 11 × 6.00 = 147.40; worked 82.60 + 72.00 = 154.60; delta +7.20 for HK and AC.
- Retired: `Core_TailCrossing_OctoberPays300_Dated4Oct` and `Core_OkBoundaryWeek_SyntheticOk26_PerDayConfig_Norm3640_Overtime50_360`.
  - A week crossing a month end, and a week crossing the OK boundary, no longer exist: no settlement of a week, no overtime line, and a month lies inside one OK version.
  - Their surviving halves are pinned by `Core_ClosingWeek_…` and the other OK-version facts.

**`LegacyDispatchOnCoreTests`: 2 re-pinned.**
- `…OpeningPartialWeekNorm2960` → `…OpeningPartialWeek_PaysNoOvertime`: empty lines.
- `…ClosingPartialWeekSettledOnPeriodEnd_Dated30Sep` → `…ClosingPartialWeek_PaysNoOvertime`: empty lines.

**`WeeklyPipelineOnCoreTests`: 1 re-pinned.**
- `…SameHours_DatedSunday` → `…PaysNoOvertimeLine`: overtime result is a success with no line. The norm row (37.00, 40.00, 5 lines) is unchanged and passes.

**Marker: 2** (see the renames).

**Regression, 7 re-pinned.**
- `RegressionTests`:
  - `RetroactiveCorrection_UpdatesCalculation`: delta 0 before and +2.00 after the added 2 h; no line either time.
  - `AC_NeverProducesOvertime`: 5 × 12 = 60.00, no line, delta +23.00.
  - `HK_ProducesOvertime_NotMerarbejde` → `HK_ProducesNoOvertimeAndNoMerarbejde_TheExcessIsFlex`: 45.00, delta +8.00.
  - `PayrollChain_ACEmployee_ProducesMerarbejde_NoOvertime` → `…ProducesNoMerarbejde_NoOvertime`: delta 8 kept.
  - `PayrollChain_HKEmployee_ProducesOvertime_WithSupplements` → `…ProducesNoOvertimeAndNoSupplementLines`: 42.00, delta +5.
  - `PayrollChain_TraceabilityProof_EveryLineItemHasRuleId`: lines now trace to exactly `ABSENCE_CALC` and `NORM_CHECK_37H`; overtime and supplement carry none.
- `OkVersionRuntimeRegressionTests.PayrollRetroactive_OkTransitionDateSplitsPeriod`: both segments have no line.
  - Segment 1 (30–31 March): delta +1.20.
  - Segment 2 (1–5 April): norm 7.40 only, because 2 and 3 April are Skærtorsdag and Langfredag; worked 40.00; delta +32.60.

**Added to three passing Regression facts** (`OkVersionTransition_OK24ToOK26_RecalculatesCorrectly`, `HistoricalReplay_ProducesSameResult`, `DeterminismProof_100Iterations_IdenticalResults`):
- They went vacuous, comparing two empty line lists. I added flex-delta pins: +3.00, +2.00 and +5.50, with run-to-run equality.

**Unchanged (c), by file:**
- `FlexBalanceRuleTests`, `NormCheckRuleTests`, `NormPeriodWeeksConstantTests`, `Sprint11Tests`, `Sprint4ModelTests`, `Sprint5ModelTests`, `SinglePlanEvaluationMergerTests`, `PcsNeverSilentTests`, `AbsenceClassificationTests`: name the core or a code in a mapping, and are green.
- `ScreenParityTests` and `DayAllocationCaseTableTests`: unedited and green, as ruled.
- `MonthAsWeekCharacterizationTests`: green; it characterizes the retired month-as-one-week defect with its own arithmetic, not the core.
- `NORM_CHECK_*` facts: TASK-15073's.
- The planner files (`PlannerCellTests`, `PlannerPerfBudgetTests`, `DatedWtmKeyPlannerTests`, `EmploymentBoundaryPlannerTests`): TASK-15073-T's.
- Regression files that name a code in a wage-type mapping or a stub engine: `WageTypeMappingEndpointTests`, `WageTypeMappingRegressionTests`, `Settlement24WageMappingSchemaTests`, `AgreementCodeMarqueeTests`, `LocalProfileActivationKeyTests`, `TransferPayrollNormTests`, `BoundaryScenarioTests`, `EmploymentEdgesTimelineTests`.

The census at the tip lists 42 files (40 at base plus my new ones).

## The part customs
I pinned R-D46 Ruling 1 as pasted: `HOURS` and `FROM_TIME` scale by the fraction, round once half to even, and the window is read whatever the basis. All values match the ruling's hand-worked numbers. The ruling's three named mutations (not scaled, `HOURS` not scaled, no-window refusal before the holiday check) are L-2, L-1 and L-3.

## Measured
- **Unit suite on master with my test tree:** 38 red. They are my F facts, the re-pins, and the 3 marker facts. I quoted the F failures above.
- **Regression `Category!=Docker` on master:** 24 red. These are my F and re-pinned facts; the two timeline-fraction cases pass, as R facts should.
- **No gate item moved.** Warnings stay at 146.

## Brief contradictions
- **No contradiction on a required value.** The brief's census says 40 files at master; at the tip it is 42 after my new files.
- **Expected value I derived rather than took from the brief:**
  - The half-timer office-hours sick day: delta +0.05. Norm is 3.70 and the window credit 3.75.
  - The 15:40 round-once row: delta −1.87, derived by hand (the ruling gives only the credit, 1.83).
- **A malformed window under `OFFICE_HOURS`** gets the credit-basis sentence, not the window sentence. The day's planned hours read the window first. I pinned both cases by name and report it as the built behaviour.
- **Brief claim: the 12 cases refuse a part without its time or hours.** The ruling, the report and the code agree.

## Declared deviations
- The 21 renames above. Test names are contract only where the brief gives them, and none of those was renamed.
- `MonthlyCoreTests` is a partial class in two files. This lets the F facts compile and run on master without the N facts.
- Unit-level pins cover each refusal sentence on both entry points. The 400 answers are in `MonthlyCoreRouteTests`, one class beside the existing route tests, reusing its host and its `PostAsync` pattern copied (it is private there).
- Brief item 7's "no overtime and no supplement lines" appears as both overtime-result and `SUPPLEMENT_CALC` facts.

## Not built / not checked
- **No Docker fact was run.** RP8c is CI-pending.
- **Mutations ran on Unit only.** None of the Regression route facts asserts a credited value, so none would turn red.
- **No ADR-043 stage 2 or TASK-15031 fact.** Plus-cap behaviour after TASK-15031 is not pinned.
- **The `NORM_CHECK_37H` row's annual figure** for AC_RESEARCH is not pinned (TASK-15073's).
- **Customs on a day with no entry or absence and no piece covering the day** are not evaluated, as the brief states.
- **I did not re-run the plain xunit display names.** The theory display for double inputs reads like `3,7000000000000002`; this is cosmetic.

## Found, not fixed
1. **About 15 Docker facts on the real engine still pin the weekly arithmetic and will be red at CI.** I did not edit them. I cannot run Docker, and the facts also assert flex, payout and export figures that move with the monthly norm and payroll's still-running F1 machinery. Their new truth for the overtime lines is "no line"; the rest needs a CI run.
   - **`WeeklyPayrollTests.cs`:**
     - `TwoMonths_ClosingWeek_SeptemberPaysNothing_OctoberPays300And180_Dated4Oct`
     - `TwoMonths_TailCrossing_OctoberPays300_Dated4Oct`
     - `AugustToOctober_NoDuplicateNoGap_OvertimeEqualsWeeklyExcessOfSettledWeeks`
     - `Leaver_LastDayWed30Sep_SeptemberPaysClosingWeek_Dated30Sep`
     - `OkBoundary_April2026_OvertimeDated5April_OK26Key_ContextCarries30And31March`
     - `OpeningWeekFractionChange_Tue1Sep_OneSegmentMonth_Pays256And604_Dated6Sep`
     - `OpeningWeekFractionChange_Tue1Sep_AC_Merarbejde860`
     - probably `Flex_TwoMonths_SeptemberPaysOut500Dated30Sep_OctoberFed100_NoPayout`
   - **`SplitMonthPayrollTests.cs`:**
     - `AgreementChangeMon16Mar_HkOvertimeThenAcMerarbejde_MapsSls0210ThenSls0310`
     - `SplitWeek_FractionChangeWed16Sep_HK_Pays267And453_Dated20Sep`
     - `SplitWeek_FractionChangeWed16Sep_AC_Merarbejde720`
     - probably `PositionChangeMon16Mar_MapsEachSegmentUnderItsOwnPositionWageTypes` and `Replay_SplitMonth_FractionChangeWed16Sep_ByteIdentical_…`
   - **`SplitMonthHostTests.cs`:** `CalculateAndExport_September_FractionChangeWed16Sep_PaysSplitWeek267And453_Dated20Sep_RealEngine`.
   - **`PayrollHostRealEngineTests.cs`:** `CalculateAndExport_October_HoursFromProjections_ClosingWeekPaidDated4Oct_RealEngine`. Its September HK and AC at-norm siblings are green.

   Route these to a Docker-run pass, or to W3's F1 retirement tasks if they own them. I am not certain which.
2. **The brief's census is stale in one place:** the 40 files at master include `EmploymentWindowPcsFixture.cs`, which holds a live-marker stub, not a weekly pin (changed for the marker only).

## Shortcuts taken
- None.

## Git
Commit `eccbcd5f`, 24 files, +1683 −237, all under `tests/`.

Key files, all under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a0bace71e2038bdc9\tests\`:
- `StatsTid.Tests.Unit\Rules\MonthlyCoreTests.cs` (new)
- `StatsTid.Tests.Unit\Rules\MonthlyCoreTests.Customs.cs` (new)
- `StatsTid.Tests.Regression\Hosting\MonthlyCoreRouteTests.cs` (new)
- `StatsTid.Tests.Regression\Segmentation\ReplayFrozenInputsTests.cs` (RP8c)
- `StatsTid.Tests.Unit\Rules\EvaluationModelMarkerTests.cs`
