TASK-15073-REPORT

## In plain words

The payslip computed the same month's norm in two different ways. Flex, the figure that affects pay, used the calendar month's norm: 7.40 h for each working day, with public holidays that fall on a weekday (søgnehelligdage) left out (ADR-043 D1). The norm-check row (`NORM_CHECK_37H`) still used the old weekly arithmetic, which ignores holidays. For April 2026 it showed 162.80 h, while flex correctly used 140.60 h.

After this change the row reports the same figure flex uses. The engine's last week-based parts are gone:
- the multi-week norm id `NORM_CHECK_MULTIWEEK`;
- the "norm period in weeks" the row reported;
- the "governing day of the week" lookup, which was the engine's last use of the week calendar.

The engine's core file is renamed `MonthlyTimelineCore.cs`, because the monthly core now lives in it.

No pay line, flex figure, absence credit or payslip changes. The evaluation-model marker (the label stored with each payroll calculation, used to refuse a replay under different arithmetic) stays `monthly-norm-v1`.

## First action

- My worktree HEAD was `5b557e1e` (S149 C-5), behind LOCAL master `7040595c`. I fast-forwarded it to `7040595c`.
- `git diff --stat 11b47f84 HEAD -- src tests frontend docker tools` is empty, so the code is byte-identical to the brief's anchor. No cited line moved before my edits.

## What changed (commit `e104631f` on `worktree-agent-adf6034685b1a4c8b`, not merged)

**`C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-adf6034685b1a4c8b\src\RuleEngine\StatsTid.RuleEngine.Api\Rules\MonthlyTimelineCore.cs`**
- Renamed with `git mv` from `WeeklyTimelineCore.cs` (84 % similarity). The class is now `MonthlyTimelineCore` (`:206`).
- `TimelineNormMode` (`:7-22`): `MultiWeek` removed and the remark made true.
- `EvaluateNorm` (`:288-331`): the sum is `MonthNorm.ForDay` (`:302`) and `BuildResult` no longer receives a norm period.
- `ModeFor` (`:333-346`) reads the day's own piece.
- Removed: `ReportedNormPeriodWeeks`, `GoverningPieceOfWeek`, `_governingByMonday`, and `PieceOn`, whose only caller was `GoverningPieceOfWeek`.
- Remarks made true: `:48`, `:55-61`, the class remark `:144-205` (name, norm-row bullet `:181-192`, days before the period `:193-198`) and the marker paragraph `:258-260`.
- Carried unchanged: `ResolvedPiece`, `FlexDay` (with `FlexCapException`), `TimelineCoreInput`, `TimelineCoreResult`, `TimelineInputException` and `EvaluationModel`.

**`…\Rules\NormCheckRule.cs`**
- Removed `MultiWeekRuleId` and `EffectiveNormPeriodWeeks`.
- `BuildResult` (`:63`) lost its `normPeriodWeeks` parameter and the assignment.
- Class remark rewritten (`:5-21`).

**`…\Rules\RuleRegistry.cs`**
- Removed the alias (was `:61`), the registration (was `:109-110`) and the dispatch arm (was `:274`).
- Count remark now says 16 (`:126`).
- Remarks rewritten at `:20-39` and `:236-251`. While editing `:241-243` I also corrected the already-false "its last day the cutoff"; the legacy call has had no cutoff since TASK-15031.
- `:484`: "context pieces" became "pieces wholly before the period".
- Renamed references at `:300`, `:318`, `:451`, `:477`, `:544`, `:558`.

**Comment-only edits**
- `AbsenceRule.cs:18-19` ("weekly norm/core" → "month norm/monthly core"), `:31` and `:42` (cref renamed).
- `OvertimeRule.cs:5`.
- `Contracts\EvaluateTimelineRequest.cs:16-18`.
- `SharedKernel\…\Calendar\DayNorm.cs:13-17` (it no longer serves the overtime thresholds) and `:22-23`.
- `src\Backend\…\Services\DailyNormCalculator.cs:31`, comment only, under W3-4.

## The norm row as built

| Id | What it reports |
|---|---|
| `NORM_CHECK_37H` | Each evaluated day in `[PeriodStart, PeriodEnd]` under its own piece's `NormModel`: the month norm `MonthNorm.ForDay(day, WeeklyNormHours, fraction)` (0 on a weekend day or a søgnehelligdag), or, under annual activity, `AnnualNorm` (days ÷ 365 per piece, RQ-d) |
| `NORM_CHECK_WEEKLY` (forced) | The month norm on every day, annual days included |
| `NORM_CHECK_ANNUAL` (forced) | The annual norm on every day |

- **Days counted:** every evaluated in-period day, on the flex scheme or off it.
- **Unchanged:** actual hours, deviation and fulfilled. `NormPeriodWeeks` is never set.
- **Parity with flex:** the per-day figure is the same function call flex uses (`:365`).
- **April 2026, by hand:**
  - The month has 22 weekdays.
  - Thursday 2, Friday 3 and Monday 6 April are søgnehelligdage, which leaves 19 working days.
  - 19 × 7.40 = **140.60** h, against 22 × 7.40 = 162.80 h before.

## The retired id

- Through `/api/rules/evaluate` (`RuleRegistry.Evaluate`, `:227-233`) it gets the existing answer: HTTP 400 with `Success = false`, `RuleId = "NORM_CHECK_MULTIWEEK"`, and `ErrorMessage` verbatim: `Rule 'NORM_CHECK_MULTIWEEK' not found in registry`.
- A request without a config is refused first, with the config sentence.
- If `EvaluateTimeRule` is called directly, it answers `Unknown time rule: NORM_CHECK_MULTIWEEK`.
- `Get("NORM_CHECK_MULTIWEEK")` throws `KeyNotFoundException`.
- `/api/rules/available/{ok}` no longer lists the id.

## The file and its references (W3-1, W3-2)

- **The comment `shortcut(QUAL-BF-018)`** is kept word for word (verified with `diff`). It now sits at **`MonthlyTimelineCore.cs:275-276`**, was `WeeklyTimelineCore.cs:266-267`. Its register row needs moving in the merge.
- **Test renames:** 26 lines in 17 files, identifier only (24 in code, 2 in `<see cref>`). The word-level diff shows no other token changed.
- **Six lines left for TASK-15073-T.** They name the class in prose or are the test class itself:
  - `OkVersionRuntimeRegressionTests.cs:243`, `:248` (`//`)
  - `PositionOverrideDeactivationPayrollTests.cs:22`
  - `ScreenParityTests.cs:31`
  - `WeeklyTimelineCoreTests.cs:9` and `:47` (the test class)
- **Lines deleted under W3-2:**
  - `RuleRegistryClassificationTests.cs:69` · theory `ShippedRegistry_ClassifiesRule_WithExpectedTripleAndMergeStrategy` · the `MultiWeekRuleId` row. **The removed member was the row's subject.** This drops Unit from 2577 to 2576.
  - `RuleRegistryClassificationTests.cs:122` · `ShippedRegistry_RegistersExactlyTheExpectedInventory` · the argument `NormCheckRule.MultiWeekRuleId,` (`AnnualRuleId` kept). The fact's `17` stays and goes red.
  - `NormPeriodWeeksConstantTests.cs:61-62` · helper `EvaluateMultiWeek` (used by `InSetValues_AreHonoured` and `OutOfSetValues_FallBackToOneWeek_BehaviourPreserved`) · the arguments `TimelineNormMode.MultiWeek` and `NormCheckRule.MultiWeekRuleId` (`0m,` became `0m)).Norm;`, a pure deletion of text). **Removing these arguments takes away what both facts asserted** (the reported norm period); they compile and go red.

## The marker sentence (verbatim, `MonthlyTimelineCore.cs:258-260`)

> From S150 W3 the norm row reports the same calendar-month norm as flex, under this same marker, because the marker is unreleased and no pay line or closing reads the row (R-D88 W3-8; R-5a-139 item 5).

## Remarks made false outside my files (none edited)

| Location | Owner |
|---|---|
| `HttpRuleClassificationProvider.cs:65-66` (17 classifications) | TASK-15070 |
| `PeriodCalculationService.cs:4101`, `:4110`, `:4157` | TASK-15070 |
| `CalculationResultMerger.cs:204`, `MergeStrategy.cs:48`, `Span.cs:22`, `SplitBehavior.cs:20` | TASK-15070 |
| `AgreementConfigRepository.cs:727-734` (`:731` names `WeeklyTimelineCore`) | TASK-15071 |
| **Not in the brief:** `CalculationResult.cs:11` ("populated by NormCheckRule") | TASK-15070 |
| **Not in the brief:** `AgreementRuleConfig.cs:7-14` (W3-4's recorded window) | TASK-15072 |
| **Not in the brief:** `AgreementConfigEndpoints.cs:990-993` ("falls back to a 1-week norm… shared with NormCheckRule") | TASK-15072 |
| `ROADMAP.md:827` (names `WeeklyTimelineCore.cs`) | the Orchestrator |

Test prose made false, all TASK-15073-T's:
- `RegressionTests.cs:67-69`
- `NormCheckRuleTests.cs:41-49`, `:65-68`
- `NormPeriodWeeksConstantTests.cs:38-44`
- `LegacyDispatchOnCoreTests.cs:136-143`, `:176-182`

## Censuses (true counts)

| Census | Before | After | Notes |
|---|---|---|---|
| 1 (`NORM_CHECK_MULTIWEEK…WeeklyContext` in `src/RuleEngine` and `Calendar`) | 25 | 1 | The one left is `Calendar/WeeklyContext.cs:24`, TASK-15076's (b) |
| 2 (`multi-?week`) | 19 | 7 | None in my files. PCS ×3 and the four Segmentation remarks belong to TASK-15070 (b) |
| 3 (`WeeklyTimelineCore` in `src tests`) | 47 (15 src + 32 tests in 18 files) | 7 | `AgreementConfigRepository.cs:731` (TASK-15071, b) plus the 6 test prose lines (TASK-15073-T, b) |
| 4 (norm-row and registry-count readers in `tests`) | 185 hits, 26 files | 184, 26 files | Classified below |

Census 4 classification:
- **Red, Unit:** the 27 listed under "Failing tests".
- **Red, Docker (CI-pending):** `WeeklyPayrollTests.cs:648-649` (WP9; per W3-9 it belongs to 15073-T).
- **Green, Docker, months with no weekday holiday and one norm model:**
  - `WeeklyPayrollTests:605-606`, `:676-677`
  - `PayrollHostRealEngineTests:168-169`
  - `SplitMonthHostTests:168`
  - `DatedConfigPayrollTests:134` (the helper)
- **Green, Docker, stub engine:** `EmployeeProfileMarqueeTests` (14 hits).
- **Green, configuration member (TASK-15072-T):** `S122CompensationVocabularyTests:175`, `DatedConfigBoundaryTests:265`, `FrozenConfigReplayTests:350`, `PositionOverrideMergeCompletenessTests`, `Sprint12AgreementConfigTests`, `Sprint14PositionOverrideTests`.
- **Green, synthetic merges (TASK-15070-T):** `SplitMonthPcsTests`, `SinglePlanEvaluationMergerTests`.
- **Green, run:** `EngineConfigFromRequestTests`, `MonthAsWeekCharacterizationTests`, `ScreenParityTests`, `RegressionTests`, `EngineConfigRequiredTests`, `PayrollSegmentRequestWithoutConfigTests`.

## Failing tests, with causes, for TASK-15073-T

**Unit (27; Unit total 2549 passed / 27 failed / 2576):**
- **A week holding a weekday holiday.** Monday 1 April 2024 is 2. påskedag, so the spec gives 29.60 = 4 × 7.40:
  - `NormCheckRuleTests.FullWeek_37Hours_NormFulfilled` (`:98`, 37.0 → 29.60)
  - `NormCheckRuleTests.PartialWeek_BelowNorm_NotFulfilled` (`:118`, −14.8 → −7.40)
  - `NormCheckRuleTests.PartTime_50Percent_ReducedNorm` (`:139`, 18.5 → 14.80)
  - `Sprint11Tests.NormCheckRule_WeeklyHours_UnchangedBehavior_Regression` (`:343`, 37.0 → 29.60)
- **Reads `NormPeriodWeeks` from an engine result, which is now null:**
  - `NormCheckRuleTests`: `Evaluate_NormPeriodWeeks4_FullTime_NormIs148` (`:198`), `…PartTime80_NormIs118Point4` (`:225`), `Evaluate_InvalidNormPeriodWeeks_FallsBackTo1` (`:251`), `Evaluate_ConfigAwareOverload_PassesThroughNormPeriodWeeks` (`:274`), `Evaluate_ResultIncludesAllNormMetadata` (`:298`), `Evaluate_NormPeriodWeeks4_BelowNorm_ShowsDeviation` (`:329`)
  - `LegacyDispatchOnCoreTests.Legacy_NormCheckWeekly_OnFourWeekConfig_ForcesWeeklyMode_TagsOwnId` (`:155`; its middle third calls the retired id, which now answers not-found)
  - `LegacyDispatchOnCoreTests.Legacy_NormCheckAnnual_OnWeeklyConfig_ForcesAnnualMode_TagsOwnId` (`:203`)
  - `WeeklyTimelineCoreTests.Core_WeekWithNormPeriodWeeksChange_SundayModeGoverns` (`:526`; its subject, the governing day, is retired; totals 29.60 and 162.80 unchanged)
  - `WeeklyTimelineCoreTests.Core_PiecesBeyondPeriodEnd_DoNotGovern` (`:577`; only its norm-period lines; the rest of its subject survives)
  - `NormPeriodWeeksConstantTests`: 11 cases (W3-9's limit applies: any re-pin moves to `NormCheckRuleTests`)
- **Registry 17 → 16:** `RuleRegistryClassificationTests.ShippedRegistry_RegistersExactlyTheExpectedInventory` (`:133`) and `RuleRegistryStageBClassificationTests…KeepAlignedWindow` (`:77`).

**Docker, expected red, CI-pending:**
- `WeeklyPayrollTests.WindowContract_PositionChangeTue1Sep_SundayModeReported_NoExportLineChange` (WP9).
- `PublishedOnlyInForcePayrollTests.May2026PaysPublishedVersion_NotTheDraft` (`:62`): May 2026 holds Thursday 14 May (Kristi himmelfartsdag) and Monday 25 May (2. pinsedag), so 155.40 → 19 × 7.40 = 140.60.

**Stayed green:** `EvaluationModelMarkerTests`, the static lock census (23 exclusive, 3 shared), DemoSeed, Regression non-Docker.

## Measured

| Gate | Result | Baseline |
|---|---|---|
| Build `-m:2` | 0 errors, 145 warnings; no new warning id | 145 |
| Rebuild after a final comment-only edit | 0 errors (incremental) | — |
| Unit | 2576 total: 2549 passed, 27 failed | 2577 (−1 is the deleted theory row) |
| DemoSeed | 203 / 203 | 203 |
| Regression `Category!=Docker` | 220 / 220 | 220 |

## Brief contradictions

- **Census 4 cannot see every norm-row reader.** `DatedConfigPayrollTests.cs:133-134`'s `NormTotal` helper feeds 7 Docker facts, and one goes red (the May 2026 fact above).
- **Gate 2 cites `RuleRegistryClassificationTests.cs:134`.** It is `:133` on my branch; my own `:69` deletion moved it.
- **`AbsenceRule.cs:18-19`** also named the core ("the weekly core") but was not among the brief's `:31` and `:42`. I edited it; it is a remark in an authorized file.
- **The plan's `NormPeriodWeeks` table lists `DayNorm.cs:14` as one occurrence.** At master `DayNorm.cs` holds none; the line named the overtime thresholds. Contract 8 had it right.
- No required-behaviour claim contradicted.

## Declared deviations

- **Contract 5** built as W3-1 (a).
- **Contract 10** built as W3-2.
- **The comment grant** built as W3-4.
- I read W3-1's "code and `<see cref>`" narrowly, so the 6 prose and test-class lines are left for TASK-15073-T.
- Every proposal was built as drafted:
  - every evaluated day counts, on the flex scheme or off it;
  - each day is read under its own piece's `NormModel`;
  - `NORM_CHECK_WEEKLY` keeps its id, alias and classification;
  - days before the period are still accepted and read by nothing;
  - the retired id gets the existing not-found answer.
- An unforced, non-annual day now resolves to `TimelineNormMode.Weekly`, the mode's name kept as contract 5 requires.
- **Small additions inside my files:**
  - `PieceOn` removed, because its only caller went;
  - "context day/pieces" wording replaced at `MonthlyTimelineCore.cs:48` and `RuleRegistry.cs:484`.

## Not built / not checked

- **Not built:**
  - no test, and no M-35 mutation (both TASK-15073-T's);
  - no change to `NORM_CHECK_WEEKLY`'s classification;
  - no configuration member (TASK-15072);
  - no payroll change (TASK-15070);
  - `WeeklyContext.cs` untouched (TASK-15076);
  - no new refusal for the retired id;
  - `DayNorm.ForDay` not deleted.
- **Not checked:**
  - every Docker fact is CI-pending; the outcomes above are reasoned, not run;
  - `tools/check_docs.py` was not run (no Python locally). It will flag the shortcut comment's file until the register row for QUAL-BF-018 moves in the merge.

## Found, not fixed

1. **`DayNorm.ForDay` has no production caller now** (`src\SharedKernel\StatsTid.SharedKernel\Calendar\DayNorm.cs:52-53`). It ignores søgnehelligdage, so a future caller would reintroduce this defect. Only `DayNormTests` use it. Suggested fix: delete it with its tests, or register a QUAL row.
2. **`RuleRegistry.cs:87-88`** still says "overtime keeps Window (its week)"; the overtime row has had no week since stage 1. Low.
3. **The names `NORM_CHECK_WEEKLY` and `TimelineNormMode.Weekly` now denote a month norm.** They are bound to the id kept under ADR-043 provisional item 18. Note only.

## Shortcuts taken

None.

## Gate results

1. Build: 0 errors, 145 warnings.
2. Suites: as in "Measured"; every red listed with its cause.
3. GOLDEN-CHECK against `7040595c`: empty.
4. Diff against `7040595c` of `frontend docs docker tools src/Integrations src/Infrastructure src/Orchestrator`: empty. Under `src/Backend` only `DailyNormCalculator.cs:31`; under `tests` only the W3-1 and W3-2 lines.
5. `git grep -n "WeeklyContext\b" -- src/RuleEngine`: prints nothing.
6. Censuses: classified above.
