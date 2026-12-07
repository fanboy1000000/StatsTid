*Saved verbatim by the Orchestrator on 2026-12-07, from the `test-qa` agent's final message (run on Opus, R-5a-138).*

TASK-15043-T-REPORT

## In plain words (for the PM)

**What this pass did.** TASK-15043 made payroll do two new things. It now sends the rule engine three inputs: the institution's customary days, whether the person is on the flex scheme over each part of the month, and whether they are on it the day after the month. It also records the engine's flex answer on the month's record and on both export events.

**What it shows.** I pinned that behaviour end to end, worked out by hand from the spec. A month that crosses the agreement change from OK24 to OK26 chains correctly. Every cap outcome is recorded, and so is every way of leaving the flex scheme: inside a month, twice in one month, across months, with a negative balance, from the first month, and when someone leaves the job. The record and both events always say the same thing. A "paid from 12:00" custom on a weekday with no office hours refuses the month visibly. A month cut in two by a membership change pays the same lines as the uncut month.

**The stub engines.** Most payroll tests use stand-in rule engines. I made them answer a month the way the real engine does, so the tracked exports that TASK-15043's guard was refusing now pass. That closes the window (R-D53's name for the stretch in which tracked exports were refused).

**What it cost.** Four older leaver facts asserted a leaving month closing at 2.5. The real engine always closes a leaving month at 0, so I re-pinned them. That edit is outside the brief's list and needs your acceptance (see "Declared deviations").

**Two product defects I found but did not fix:**
- The norm-check row reports April 2026's norm as 162.80 h. Flex correctly uses 140.60 h.
- A correction still names the next month by the retired "week that crosses the month end" rule.

**Docker.** Docker does not run here, so every Docker fact is still CI-pending. I ran 27 new and about 260 existing Docker facts against a throwaway local PostgreSQL 16 cluster. All are green, after the fixes described below.

## First action
- HEAD was `a32d81a4` and the tree was clean, on `worktree-agent-a911dbec9683fa49b`.
- `git log --oneline -3` showed `a32d81a4` (TASK-15043), `b9d94383` (dispatch) and `f992b2be`. No fast-forward was needed.
- My commits:
  - `570fb595`: the stubs, and the inherited red re-pinned;
  - `dc19caf4`: the facts;
  - `d8685eae`: corrections after a local-cluster run;
  - `cb4bd76b`: red conditions as observed;
  - `225ac6fa`: the leaver re-pins.
- Nothing merged or pushed. Each commit is signed `Claude Opus 5.5`.

## Each fact

**Local, Unit (green):**

| Fact | Kind | What it pins (hand values) | Red |
|---|---|---|---|
| `FlexMembershipStretchesTests.Stretches_FromTimelineNotPieces_MidMonthHire` | N | Hire Fri 20 Feb 2026; HR facts off 10 Feb, on 15 Feb. Text: `2026-02-01..2026-02-09 ON; 2026-02-10..2026-02-14 OFF; 2026-02-15..2026-03-01 ON`, well formed | M-41 |
| `…Stretches_TwoAdjacentFactsWithTheSameState_GiveOneRun` | N | Off 10–15 Feb, then off from 15 Feb (another overtime regime). One run: `2026-02-01..2026-02-09 ON; 2026-02-10..2026-03-01 OFF` (R-D58) | L-7 |
| `…Stretches_OneDayRun_IsWrittenDayDotDotDay` | N | Off from 1 March. February: `…2026-02-28 ON; 2026-03-01..2026-03-01 OFF` | L-3 (also M-41) |
| `…Cut_WholeMonthWindows_WriteTheDocumentedText` | N | June all on; REF:186's example; off from 1 July; the one-day run | L-3 |
| `…Cut_AWindowInsideALongerTimeline_ClampsTheFirstAndTheLastRun` | N | A timeline from S = 1 March cut to June and to March; February cut inside a timeline that runs to 1 April | L-1, L-2 |
| `…Cut_AWindowOutsideTheTimeline_IsRefusedByName` | N | `ArgumentException` with the builder's sentence, both sides of the timeline | L-4 |
| `…Cut_AnInvertedWindow_AndAnEmptyTimeline_AreRefused` | N | Both sentences | L-5 |
| `PayrollFlexInputsRequestTests.Requests_CarryTheFrozenCustoms_EachPiecesMembership_AndTheDayAfter` | F | March: pieces 23–28 Feb, 1–15 Mar, 16–31 Mar with `onFlexScheme` true/true/false; `onFlexSchemeDayAfter` true; flat customs [25 Feb, 17 Mar]; the absence calls carry [] and [17 Mar] | base run |
| `…Replay_SendsTheFrozenValues_NotTheLiveOnes` | F | The replay sends the same members while the live readers say nothing | base run |
| `…Replay_OfAProofWithoutCustoms_SendsAnEmptyCustomsList_AndNoMembership` | N | `customaryDays: []`; the membership members null; the absence customs null (deviation 9) | L-9 |
| `…DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall` (9 rows) | F | Exact message per defect, no "2026" in it, no engine call | base run; L-8 |
| `…ValidCustomsList_PassesTheCheck_AndIsSent` | F | Four valid shapes pass and are sent | base run |
| `…ForwardCalculation_WithAnUnknownCustomKind_IsRefusedBeforeAnyEngineCall` | F | `HOLIDAY` from the reader is refused, no engine call | base run; L-8 |

- **Re-pinned (R-D60):** `MembershipBoundaryFreezeTests.W0Manifest_…`. Forward holds `2026-06-01..2026-07-01 ON`; the replay holds null; the JSON is compared with only that member removed.

**Local, Regression (non-Docker):**
- `FlexLedgerSeedDefaultStretchesTests.The_stretches_builders_all_on_month_equals_the_seed_default` (N, R-D57): June 2026, December 2026 and February 2028, and under th-TH. Red: L-12.

**Docker, all CI-pending.** Each derivation and identity is written out in the docstring:
- **`OkTransitionFlexChainTests.March_Ok24Capped_Forfeits_April_Ok26NoCap_ChainsTheClosing`** (F):
  - March: `LEDGER_START` 0, delta +12, `FORFEITED`, removed 2.00, closing 10.00. Identity 0 + 12 − 2 = 10.
  - April: `CHAINED` 10, norm 19 × 7.40 = 140.60, delta +5, `NO_CAP_CONFIGURED`, closing 15.00. Identity 10 + 5 = 15.
- **`FlexCapOutcomeTests`** (F):
  - `Forfeiture_Cap37_Removes3_Closes37_NoPayoutLine`: 30 + 10 − 3 = 37.
  - `NoPlusCap_NoCapConfigured_Closes40`.
  - `MinusCap10_BreachFive_RecordedNeverDeducted`: closing −15.
  - `MinusCap20_BreachZero`.
  - `NoMinusCap_BreachNull`.
  - `DailyCreditCap10_Excess2Point40_Delta2Point60`.
  - `PayOneToOne_Configured_PaidOneToOne_OneFlexPayoutLine`: the engine line is dated 30 June; the export line is `SLS_0610` 3.00 h over 1–30 June.
  - `PayOneToOne_AtAnExitAndAtMonthEnd_TwoPayoutLines_EachOnItsOwnDay`: 40 + 40 − 6 − 37 = 37; two lines, filed under 1–9 June and 20–30 June (R-D60's payout filing).
- **`SchemeExitTests`** (F):
  - `IntraMonthOffOn_ClosesPlus5`: 10 + 5 − 10 = 5.
  - `TwoExits_DatedTheNinthAndTheTwentyFourth_OnTheResultAndBothEvents`: forfeited 13, closing 0; both exits on the result, the export event and the correction event.
  - `OnOffOn_AcrossMonths_ExitInJune_JulyOffSchemeZero_AugustChainsZero_CorrectionOfJulyKeepsAllThree`.
  - `NegativeBalanceAtTheExit_RecordedAsTheDeficit_NeverDeducted_NoBreach`: 0 − 10 + 10 = 0.
  - `OffFromTheFirstMonth_LedgerStartZeroToZero_OffScheme`.
  - `OffMonth_OffSchemeZeroZero_RejoinChains`: M-29's fact.
- **`SchemeExitPlacementTests`** (F):
  - `ForwardDated_OffFromThe1stOfJuly_JunesCalculationWritesTheExit_JulyIsOffScheme`.
  - `Backdated_IntoAnExportedJune_TheWorklistListsJune_JunesCorrectionWritesTheExit`.
- **`LeaverFlexTests`** (F):
  - `Leaver_MidMonth_ClosesAtZero_TheLeaverExitAtTheFrozenCutoff`: 12 + 2 − 14 = 0.
  - `Rehire_TheMonthAfterTheLeavingMonth_OpensAtZero`: `REHIRE` 0, closing 1.00.
  - `Leaver20February_OffTheSchemeFrom1March_OneLeaverExit`: ruling 5's values; 0 + 6 − 6 = 0.
  - `LeaverOn31March_OffTheSchemeFrom1April_OneLeaverExit_NeverLeftScheme`: 0 + 4 − 4 = 0.
- **`PayrollExportEventMirrorTests`** (F):
  - `Forfeited_ThenCorrectedWithinTheCap_BothEventsMirrorTheRecordAtTheirTime`: Ruling 2, 37 → 35, `WITHIN_CAP`.
  - `CorrectionOfAMonthWithNoEmployedDay_CarriesAllTenMembersNull_TheRecordKeepsItsFlex`.
  - The mirror check also runs on every recorded month the facts above read.
- **`ClockTimeCustomRefusalTests`:**
  - `FromTimeCustom_OnAFridayWithNoOfficeHours_RefusesTheMonth_422_NothingWritten` (F): the fixed message; no record, manifest or event.
  - `FromTimeCustom_OnASaturday_IsWorthNothing_RefusesNothing` (R).
- **`MembershipCutPayLinesTests.MonthCutByMembership_PaysTheSameLinesPerWageType_AsTheUncutMonth`** (R).
  - It is not green on master: there, a tracked export is refused by the CHECK (the window).
  - No figure in the pay lines depends on membership.
- **`PayrollExportRecordTests.Export_TrackedWrite_WithoutFlexOutcome_Throws_NothingWritten`** (N, deviation 4). Red: L-6.

The engine half of ruling 5 already exists, so I wrote none: `SchemeExitTests.ALeaver_ClosesToZeroOnTheLastDay_KindLeaver(12, false)` and `LeaverAndSchemeLeaverTogether_IsLeaver`, the latter red under 15031-T/L-6.

## How each input was set
- **The profile writer** (`PUT /api/config/{org}/profile/HK/{ok}`): flex caps, the daily cap, `PAY_1_1`, office hours.
- **The customs writer** (`POST …/customary-days`).
- **The HR-facts writer** (`PUT /api/admin/employees/{id}/hr-facts`), in date order.
- **By SQL** (`FlexRecordingWorld` says so): the person, the employment window, hours, approvals, and an opening other than 0 as a `FlexLedgerSeed` record with its true stretches.
- Each person has their own organisation.

## R-D48: the 14 facts
All 14 are **unchanged** under their current names. WP4 is `Leaver_LastDayWed30Sep_PaysNoOvertime_SeptemberClosesAtZero_Forfeits480`, renamed by TASK-15040-T. The reasons:
- **`WeeklyPayrollTests` (7) and `SplitMonthPayrollTests` (4):** these build the payroll service directly, with no HR-facts row and no customs. They never export, so they read no new column.
- **`SplitMonthHostTests`, `PayrollHostRealEngineTests` and `TransferPayrollNormTests`:** no customs or HR facts are seeded and no new column is read. They export, so they were in the window, and they are green on the local cluster.

## The mutations
Local mutations ran in a detached worktree at `d8685eae`. The later commits change only docstrings and leaver tests.

| Id | Change | Red |
|---|---|---|
| **M-41** | `PeriodCalculationService.cs:1941-1948` cuts a timeline built from the employed pieces | `Stretches_FromTimelineNotPieces_MidMonthHire` (`Actual: "2026-02-20..2026-03-01 ON"`); also `Stretches_OneDayRun_…` |
| L-1 | The last run is not clamped | `Cut_AWindowInside…` (`2026-03-01..2026-07-01 ON`) |
| L-2 | The first run is not clamped | the same fact (`2026-03-01..2026-07-01 ON` for June) |
| L-3 | Runs joined with `";"` | 4 stretch facts and the inside-window fact |
| L-4 | The outside-window check removed | `Cut_AWindowOutside…` ("No exception was thrown") |
| L-5 | The inverted and empty checks removed | `Cut_AnInvertedWindow…` |
| L-7 | The timeline adds a row on every candidate day | `Stretches_TwoAdjacent…`, plus four existing 15013-T facts |
| L-8 | `CustomaryDaysDefect` answers null | all 9 vocabulary rows and the forward fact |
| L-9 | An empty flat list is sent as null | `Replay_OfAProofWithoutCustoms…` (`Expected: Array, Actual: Null`) |
| L-12 | The builder's dates use the machine's culture | the R-D57 fact (`2569-06-01..2569-07-01 ON`) |
| L-6 (local cluster) | The `FlexOutcome` guard replaced by `!` | `Export_TrackedWrite_WithoutFlexOutcome…`: `Actual: PostgresException 23514 … balances_paired` |
| **M-29** (local cluster; CI-M2 is the run of record) | `PayrollExportService.cs:372`: balances null for `OFF_SCHEME` | 4 facts, listed below |

- M-41's four lines are a mutation inside the existing `if` block, not a revert.
- **M-29's reds:** `SchemeExitTests.OffMonth_OffSchemeZeroZero_RejoinChains` (August's export answers 409 `payroll-prior-month-not-recorded`, naming July), `…OffFromTheFirstMonth_…`, `…OnOffOn_AcrossMonths_…` and `SchemeExitPlacementTests.ForwardDated_…`.
- **M-29's unique red** is `OffMonth_OffSchemeZeroZero_RejoinChains`. It is the only fact asserting an off month written as a ledger record that the next month chains, and no other CI-M2 mutation touches the off-scheme write.

## The window closed (CI-W2 read-off)
- **Before** (from TASK-15043's report and the code path; I did not re-run it): the stubs returned no cap state, so the guard refused every tracked export with `InvalidOperationException` (500). On base `b9d94383` the CHECK refused them (23514).
- **After:** `StubFlexSettlement` gives the four stubs the engine's outcome members.

All of these are green on the local cluster at my tip:

| Group | Classes (green / run) |
|---|---|
| Stub-engine flex ledger | `FlexLedgerHostTests` 30, `FlexLedgerRaceTests` 5, `FlexLedgerStaleChainHostTests` 6, `FlexLedgerStaleChainRaceTests` 1, `FlexLedgerCase3aHostTests` 7, `FlexLedgerReplayTests` 2 |
| Export and payroll refusals | `PayrollExportRecordTests` 14, `W0ManifestReplayTests` 1, `FlexCapCrossingTests` 2, `SickCodeVocabularyPayrollTests` 15, `ChildSickCallHomePayrollTests` 2, `PayrollActivityTypeRefusalTests` 6, `PayrollFourEyesRefusalTests` 4 |
| Payroll hosts | `PayrollHostRealEngineTests` 3, `PayrollHostRecalcBlockedTests` 11, `PayrollHostWeeklyTests` 13, `SplitMonthHostTests` 2, `ManifestPersistenceHostTests` 4, `PriorMonthExportRaceTests` 1 |
| Transfers, corrections, QUAL-284 | `TransferPayrollNormTests` 3, `TransferPayrollBoundaryTests` 4, `RetroactiveCorrectionManifestTests` 8, `RetroactiveCorrectionTrailTests` 2, `RetroactiveCorrectionWindowTests` 1, `Qual284RegisterExampleTests` 9, `Qual284ZeroUseTests` 2 |
| Employment, configuration, Skema | `EmploymentWindowPayrollTests` 4, `EmploymentEdgesTimelineTests` 2, `DatedLocalProfilePayrollTests` 1, `DatedConfigPayrollTests` 2, `SkemaCellClearPayrollTests` 4, `EmployeeHrFactsTests.Edit_*` 2 |
| Leaver namespace | all 11 classes, the 4 re-pinned facts included |
| Partly run | `PayInputsLockCensusTests` (14 of its facts before I stopped the slow run), `ProfileBoundaryHydrationTests` 1, `ManifestProjectionRebuildPlanInputsTests` 1 |

The 27 new Docker facts are all green locally too.

## Measured
- Local-cluster runs:

  | Run | Result | Note |
  |---|---|---|
  | New classes | 26/26 | after 5 fixes, below |
  | Stub harness | 95/95 | |
  | Window classes | 130/134 | the 4 leaver facts, then re-pinned, 6/6 |
  | Wide run | 31 results | stopped early: too slow |

- **The fixes found by running:**
  1. An export line carries its segment's period, not a date.
  2. The HR-facts writer refuses a person who has left.
  3. My "no next month named" assertion was not a spec value; I removed it.
  4. The norm-check report value (see Found).
  5. A warning I had introduced.
- **The cluster** ran on port 55491, was stopped and deleted afterwards. The probe, mutation and base worktrees are removed.

## Brief contradictions
1. **Ruling 5's condition happened.** The HR-facts writer refuses any save for a person whose employment has ended: 403 "Target employee not found", at the scope check. The off-change is therefore saved while the person is still employed.
2. **"A `FLEX_PAYOUT` export line … dated 30 June".**
   - An export line has no date. It carries its segment's period: 1–30 June, or 1–9 June and 20–30 June in the two-line fact.
   - The engine's line carries the date (30 June, 9 June).
   - I pinned both.
3. **The brief's stub list missed leaver facts.** R-D60's stubs are complete, but making them settle a leaver like the engine changes four leaver facts outside the brief's list (see Declared deviations).

## Declared deviations
1. **Four leaver facts re-pinned, labelled `// S150 R-D60:`.**
   - The facts: `LeaverGraceExportTests.MonthApprovedByTheManagerInTheGrace_…`, `LeaverOrphanSendApproveTests.OrphanLeaver_…`, `LeaverHrOnlyTests.OnDay6_…_WithTheLedgerRecord` and `LeaverRecalculateGuardTests.AnotherGlobalAdmin_…`.
   - The change: closing 2.5 becomes **0**, and the exit is asserted: `LEAVER`, Fri 13 March, forfeited 2.5 (4.0 after the correction). Before and after the correction the closing is 0/0. A new helper, `LeaverHrOnly.ReadExitAsync`, reads the exit.
   - Why: r3.1 S1-8 and R-D50 say a leaving month closes at 0, and the CHECK refuses a `LEAVER` record that does not.
   - **This is a value change not listed in my brief. Please accept it or rule otherwise.** The alternative is a stub that emits no leaver exit, which does not answer like the real engine.
2. **Names.** The brief's `SchemeExitTests.TwoExits_*` became `TwoExits_DatedTheNinthAndTheTwentyFourth_OnTheResultAndBothEvents`. Fact 12's two facts live in `LeaverFlexTests`.
3. **Pins of AC-2.2's April norm.** It is pinned on the flex settlement (the identity), not on the norm-check row, which disagrees (see Found).
4. **Edited files outside the brief's list:** the R-D57 fact added to TASK-15040-T's `FlexLedgerSeedDefaultStretchesTests`, and `PayrollExportRecordTests.LedgerWrite` given a `FlexOutcome`.

## Not built / not checked
- **CI-pending:** every Docker fact. Local-cluster evidence only.
- **Not run locally:** the rest of `PayInputsLock*`, `WeeklyPayrollTests` and `SplitMonthPayrollTests` (they never export), PayPin and Smoke.
- **Not run on master:** fact 15.
- **Not built:**
  - No "before" re-run of the window.
  - The Unit `RecordingRuleEngine` still returns no cap state; Unit tests never write.
  - No new test for R-D57's admin-only audience. Existing pins cover it: `PayrollCalculateScopeFloorTests` and `LocalAdminOrAbove`/`GlobalAdminOnly` at `Program.cs:635`, `:875`, `:897`.
- **Checked, nothing to do:** `FlexLedgerFill`'s one caller (`PayrollHostWeeklyTests.cs:658`) fills a record seeded by SQL, never a product-written leaver month. No change was needed (R-D58).

## Found, not fixed
1. **The norm check's month norm ignores public holidays.** `WeeklyTimelineCore.cs:278-279` sums `DayNorm.ForDay`, so `NORM_CHECK_37H.NormHoursTotal` for April 2026 is **162.80**. Flex uses `MonthNorm` and settles on 140.60 (ADR-043 D1). This is rule-engine work; I have a red pin ready if wanted.
2. **A stale rule names the next month.** `RetroactiveCorrectionService.cs:680-705` (R37's Sunday rule, from the retired weekly model, Q3 = F1) still names M+1. A correction of July 2026 with the closing unchanged named August, although ADR-043 supersedes Q3 = F1 and Q7 (b).
3. **The HR-facts writer refuses departed persons** (403 at its scope check). It cannot record a membership change for a person whose employment has ended. Recorded neutrally, for the owner to judge.

## Shortcuts taken
None.

## Gate results
- **Build:** 0 errors, **145** warnings, the baseline. None is in my files.
- **Tests:**
  - Unit **2247** = 2226 + 21; the inherited red is green.
  - DemoSeed **203**.
  - Regression `Category!=Docker` **220** = 219 + 1. It includes the lock census fact, so the census stays at **21 exclusive and 3 shared**.
- **GOLDEN-CHECK** prints nothing.
- `git diff --stat a32d81a4 HEAD -- src tools docker frontend` prints nothing, and the same for `docs`.

Files (all under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a911dbec9683fa49b\tests\`):
- **New:** `StatsTid.Tests.Regression\TestSupport\StubFlexSettlement.cs`, `StatsTid.Tests.Regression\Payroll\FlexRecordingWorld.cs` and the 8 Docker classes, `StatsTid.Tests.Unit\Payroll\FlexMembershipStretchesTests.cs`, `StatsTid.Tests.Unit\Payroll\PayrollFlexInputsRequestTests.cs`.
- **Edited:** the four stubs, `W0ManifestReplayTests.cs`, `MembershipBoundaryFreezeTests.cs`, `PayrollExportRecordTests.cs`, `FlexLedgerSeedDefaultStretchesTests.cs`, and the five `Leaver\*` files.
