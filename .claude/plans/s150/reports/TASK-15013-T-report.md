TASK-15013-T-REPORT

**In plain words.** TASK-15013 made payroll read each person's flex-scheme history and each institution's customary days, cut a month where membership changes, freeze both into the month's proof, and refuse to record a month if either changed after calculation. This pass proves that, and it did not find a defect in TASK-15013.
- 31 new local facts, all green on the first run. Each was then shown able to fail by deliberately breaking the code in a throwaway copy: M-20, M-38 and 13 task-local breaks (L-1 to L-14, no L-2 alone). Every break turned its named fact red.
- All 73 Unit and 2 Regression local reds from TASK-15013 are green, with no expected value changed. Fixtures got the two readers by census: 27 construction sites exist, 25 were given the fakes, 2 were left alone.
- Five Docker facts are written and compile, but are CI-pending: a custom edit and a membership edit each trip the recheck (plus the before-M variant), a pre-wave-1 manifest replays, and each Postgres reader is read back.
- `Edit_CreatesNoPayrollBoundary` is split into two facts.

The full text is also at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15013-T-report.md`.

**First action.** Worktree `agent-adec5e051935d2a3b`; `git checkout -B s150-15013-t 23e21ee8`. `git log --oneline -4` gave: `23e21ee8` TASK-15013 / `f717007d` 15010-T / `882cc004` 15010 / `4fba324a` 15010-T. My commits are `9905210f` and tip `31f83eac`; the mutation runs below used `9905210f`. After it I only changed doc comments and added one non-vacuity assertion to the W0 replay fact, and the gate ran on `31f83eac`. Nothing pushed or merged.

**Facts** (names are contract where the brief gave them). All kind N unless noted; each docstring carries its Red conditions.

Unit, new file `tests/StatsTid.Tests.Unit/Payroll/MembershipTimelineTests.cs`:
- `Window_FourCases_…`. Spec derivation: from = S's first day when S is before M, else M's first day; to = last day + 1. Asserts Jan 1–Apr 1 (S before M); Mar 1–Apr 1 for M is S, null, M before S; Feb 1–Mar 1 (no EMPLOYED day); Nov 1 2025–Jan 1 2027.
- `FrozenMembershipTimeline_RunsFromLedgerStartToMonthEndPlusOne` (M-20's own fact), through real calculations:
  - Hire Fri 20 Feb: rows (1 Feb on), (10 Feb off), (15 Feb on).
  - Leaver, last day 10 Mar: (1 Mar on), (20 Mar off).
  - S before M (ledger from Jan, M = Feb): (1 Jan on), (12 Jan off), (9 Feb on).
  - No EMPLOYED day: (1 Feb off), (9 Feb on).
- `FirstRow_StartsOnTheWindowStart_…` (R-D15): a 0001-01-01 row gives (1 Mar off); no rows gives (1 Mar on).
- `FrozenTimeline_RegimeOnlyRow_OneRun`, `FrozenTimeline_NullToExplicitOn_OneRun` (M-38): one run each.
- `ResolvedMembership_UncoveredDayAndNullAreOn_…` and `WindowEdges_…` (a row starting 1 Apr is held, one starting 2 Apr is not).

Unit, new file `MembershipBoundaryFreezeTests.cs`:
- Boundary (through `BuildPlanWithHistoriesAsync` by reflection):
  - `MembershipChange_CutsTheMonth_…`: on→off at 16 Mar gives 1–15 and 16–31, cause `EmployeeProfileChange`.
  - `TwoMembershipChanges_…`: three segments.
  - `RegimeOnlyRow_AndNullToExplicitOnRow_AddNoBoundary`.
- Freeze:
  - `EachPieceFreezesItsResolvedMembership_ContextPiecesAreCutToo`: pieces 23–24 Feb on, 25–28 Feb off, 1–15 Mar off, 16–31 Mar on; day-after true on the last piece only.
  - `NotRecorded_IsFrozenAsTheResolvedValueOn_NeverNull`.
  - `DayAfter_ForAStayer…` (R-D20): membership off on 1 Apr gives `false` on the last piece, null elsewhere, cutoff null, equal to the timeline's value on 1 Apr.
  - `DayAfter_ForALeaver…`: `false`.
  - `CustomsPerConfigurationRun_PrecedenceValidityAndPaidMode`: 17 Mar HK-scoped beats "all"; 18 Mar single beats recurring; 19 Mar scoped recurring (3.5 h, ON_REQUEST) beats "all" single; 20 Mar other agreement is none; end-exclusive and start-inclusive validity; voided is skipped; context run is an empty list.
  - `Customs_AreReadFromTheExactOrganisation_NeverAParent` (R-D22).
- Wiring pins: `HrFactsReaderUnwired_…`, `CustomaryDayReaderUnwired_…` (refuse by name, name no other reader, engine gets no call, nothing persisted).
- `W0Manifest_WithoutTheWaveOneMembers_Replays_OnAServiceWithNeitherReader` (kind R).

Unit, new file `MembershipRecheckTests.cs`:
- `NothingChanged_Passes` (R, both routes).
- `CustomAddedAfterTheCalculation_Refused`, `CustomPaidModeEditedAfterTheCalculation_Refused`.
- `MembershipEditedInsideTheMonthAfterTheCalculation_Refused`.
- `MembershipEditedBeforeTheMonth_InsideTheWindow_IsNamedByTheTimelineAlone_NoLedgerRead`: only the timeline differs ("membership timeline row 2 differs"), and the ledger read count is unchanged (R-D17).
- `UsedWithNoTimeline_Refused…` (both routes) and `UsedWithAnEmptyTimeline_Refused…` ("frozen on one side only", "0 membership timeline row(s) used, 1 now"; never an index exception; nothing written).
- `OnlyTheTimelineDiffers_NamedAsTheTimelineRow`.
- `UsedWithNoTimeline_AndAFailedConfigurationRead_Answers503_…` (derivation refusals win).
- `PayInputsRecheckTests.Inputs()` now carries a timeline (first row 1 Mar), on both sides of every comparison. No expected value changed.

Docker (CI-pending, compiled in the full build):
- `tests/StatsTid.Tests.Regression/Concurrency/MembershipCustomsRecheckTests.cs`. Kind F; precedent is the held-lock race. Expected: 409 `payroll-inputs-changed`, nothing written, retry 200.
  - `CustomEdit_TripsTheRecheck` (M-19's fact).
  - `MembershipEdit_TripsTheRecheck`.
  - `MembershipEdit_DatedBeforeMAndAfterTheLedgerStart_TripsTheRecheck`: February exported first, then off 10–20 Feb.
  - **Route used:** both edits by SQL INSERT, committed while the export waits on the held lock. Reason: on this base neither writer takes the pay-inputs lock (TASK-15011/12 add it), and a route edit would hang behind the held lock once they do.
- `Segmentation/W0ManifestReplayTests.cs` (R): a forward September manifest has its new members stripped from `plan_inputs_jsonb` by SQL (non-vacuity asserted), and the replay is byte-identical.
- `Payroll/PayrollReadersReadBackTests.cs` (R), one fact per reader:
  - HR facts: null/true/false, open and closed `effective_to`, a VOIDED row skipped, another person's row not returned.
  - Customs: single and recurring, WHOLE_DAY/FROM_TIME 12:00/HOURS 3.50 and 2.25, GIVEN_TO_ALL/ON_REQUEST/null, scoped and unscoped, open and closed `valid_to`, a VOIDED row skipped, MIN01's custom returned for MIN01 but not for STY01 (R-D22).
- Re-pin in `Config/EmployeeHrFactsTests.cs`. Old `Edit_CreatesNoPayrollBoundary` is now two facts, each labelled `// S150 R5 (REF:168):`, sharing the set-up helper `PlanMarchTwiceAfterTheEditsAsync`:
  - `Edit_MembershipSupersede_CutsThePayrollMonthAt16March` (F). Old: second plan equals first, no cut. New: first plan 1–31 Mar; second 1–15 and 16–31 Mar; second's cause summary contains `EmployeeProfileChange`, the first's does not.
  - `Edit_RegimeOnlySupersede_CreatesNoPayrollBoundary` (R). Same old assertions, supersede keeps `onFlexScheme = true`.
  - Two header comments were made true.

**Local mutations.** Detached worktree. `git worktree add` into `.claude/worktrees` was refused by the harness, so it was created in the scratchpad (`...\scratchpad\m`) at `9905210f`, reverted with `git checkout -- .` between runs and removed. Only the 47 facts of my three classes plus `PayInputsRecheckTests` were run per mutation. Patches: `scratchpad\mut-<id>.patch`.
- **M-20** (`MembershipWindow` returns M's first day as its end). Red (5): `FrozenMembershipTimeline_RunsFromLedgerStartToMonthEndPlusOne`, `Window_FourCases`, and the three day-after facts. Own fact's failure: `Expected: [(01-02-2026,True),(10-02-2026,False),(15-02-2026,True)] Actual: [(01-02-2026,True)]`.
- **M-38** (an extra run per HR row start). Red (4): `FrozenTimeline_RegimeOnlyRow_OneRun` (`Expected [(01-03-2026,True)] Actual [(01-03-2026,True),(10-03-2026,True)]`), `FrozenTimeline_NullToExplicitOn_OneRun`, `RegimeOnlyRow_AndNullToExplicitOnRow_AddNoBoundary`, `MembershipChange_CutsTheMonth…` (an extra cut on 2 Mar).
- Task-local:
  - **L-1 + L-2** (skip the read when unwired; one run, disjoint facts): red = the two wiring pins, each "No exception was thrown".
  - **L-3** (timeline left out of the comparison): red (5) = the before-M fact, both `UsedWithNoTimeline…`, `UsedWithAnEmptyTimeline…`, `OnlyTheTimelineDiffers…`.
  - **L-4** (`MembershipChangeDates` returns none): red (3) = `TwoMembershipChanges`, `MembershipChange_Cuts…`, `EachPieceFreezes…`.
  - **L-5** (day-after read on M's last day): red = the stayer day-after fact.
  - **L-9** (day-after null for a leaver): red = the leaver day-after fact.
  - **L-6** (customs precedence asked for no agreement): red = `CustomsPerConfigurationRun…`.
  - **L-7** (null / no row resolves to off): red (13), all membership-resolution facts.
  - **L-8** (`IsComplete` requires the timeline): red = the W0 replay fact.
  - **L-10** (timeline refusal before the derivation): red (4), including the 503-order fact.
  - **L-11** (also read MIN01's customs): red = the R-D22 fact.
  - **L-12** (first row on the HR row's date): red (6), includes `FirstRow_…`.
  - **L-13** (window end exclusive): red = `WindowEdges_…` only.
  - **L-14** (pieces and timeline comparisons removed): runs red, but `MembershipEditedInsideTheMonth…` stays green because the run comparison catches a cut month too.
- **Not proved by a single mutation:** `MembershipEditedInsideTheMonthAfterTheCalculation_Refused`. Pieces, runs and the timeline each catch it, so its only red seen is L-7's side effect. M-7 (compare nothing) would redden it; I did not get to run it because the lock stayed busy. Reported, not claimed.
- `NothingChanged_Passes` is kind R and has no mutation of its own.

**M-19** (customs left out of the recheck). Function `EnsurePayInputsUnchanged`; the patch is stored as `scratchpad\plan-M-19.by-15013-T.at-31f83eac.patch`.
```
@@ -2252,7 +2252,10 @@ (PeriodCalculationService.cs, EnsurePayInputsUnchanged)
-            ?? FirstFrozenDifference("configuration run", used.ConfigRuns, fresh.ConfigRuns)
+            ?? FirstFrozenDifference(
+                "configuration run",
+                used.ConfigRuns?.Select(run => run with { CustomaryDays = null }).ToList(),
+                fresh.ConfigRuns?.Select(run => run with { CustomaryDays = null }).ToList())
```
Expected red: `CustomEdit_TripsTheRecheck` (Docker). Locally also red: `CustomAddedAfterTheCalculation_Refused` and `CustomPaidModeEditedAfterTheCalculation_Refused`. Both were red locally and nothing else was.

**Colour table.**
- **M-19 and `CustomEdit_TripsTheRecheck`.**
  - Setup path: export's calculation (customs read and freeze) → held lock → SQL insert → release → the recording's recheck under the pay-inputs lock.
  - Assertion path: the recheck's configuration-run comparison (customs sit inside each run's frozen JSON).
  - Unique red: that fact (plus the two unit twins). M-39 is replay-side and does not touch it. M-25 and M-29 change what the recording writes, but the fact stops at the 409. M-26 to M-28 and M-42 change the stale-month walk at admission, which runs on every calculation; this fixture has no earlier ledger record, so the walk visits nothing. I read this from the plan's rows only, not from a run.
- **`task-local-15013-T_L-3.at-31f83eac.patch`** (the L-3 patch, stored in the scratchpad).
  - Setup path: February export (ledger start), then March calculation and recheck.
  - Assertion path: the timeline row comparison.
  - Unique red: `MembershipEdit_DatedBeforeMAndAfterTheLedgerStart_TripsTheRecheck`; the same patch also reddens the Unit timeline facts above.
  - Overlap: the other CI-M2 mutations are as for M-19. M-27 and M-42 exercise the walk's stretch comparison, which a membership edit before M does reach for the February record, so they could touch this fixture's later calculation; I could not rule that out from the rows.

**Fixtures given the two readers** (25 files; census `git grep -n "new PeriodCalculationService(" -- tests` = 22 hits, plus 5 target-typed `new(` constructions the census missed = 27 sites). Each passes `NoHrFactsRows()` and `NoCustoms()` with a comment.
- Regression: `AgreementCodeMarqueeTests`, `EmployeeProfileMarqueeTests`, `EmploymentEdgesTimelineTests`, `EmploymentWindowLiveRulesetTests`, `EmploymentWindowPayrollTests`, `LocalProfileActivationKeyTests`, `PayrollSegmentRequestWithoutConfigTests` (a `new(` site), `RecalcBlockedLiveRulesetTests`, `RetroactiveCorrectionManifestTests`, `RetroactiveCorrectionTrailTests`, `RetroactiveCorrectionWindowTests`, `SplitMonthPayrollTests`, `WeeklyPayrollTests`, `DatedConfigBoundaryTests`, `FlexLedgerReplayTests`, `ProfileBoundaryHydrationTests`, `ReplayTestKit`, `TestFixtures`.
- Unit: `EmploymentRecordGapDiagnosticsTests`, `FlexLedgerOpeningTests`, `FrozenInputsRefusalTests`, `PcsNeverSilentTests` (all `new(` sites), `EmploymentWindowPcsFixture`, `MonthEndCrossingTests`, `SplitMonthPcsTests`.
- The fakes are in the two shared kits (`EmploymentWindowPcsFixture`, `Segmentation/TestFixtures`). The Unit `BuildPcs` also gained optional `employeeHrFactsReader` and `customaryDayReader` parameters.
- Left alone: `OrganisationHistoryWiringTests` (unwired on purpose) and `RuleEngineFailureLoggingTests` (never plans).
- Payroll-host Docker fixtures use the real DI registrations.

**Re-pinned values.** Only the `Edit_CreatesNoPayrollBoundary` split above, labelled `// S150 R5 (REF:168):`. `PayInputsRecheckTests.Inputs()` gained a timeline (`// S150 R-D25`), with no expected value moved.

**Measured.**
- Build: 0 errors, 146 warnings (= 146).
- Unit 2022/2022. That is 1991 + 31 new; the 73 reds are green.
- DemoSeed 180/180.
- Regression `Category!=Docker` 186/186. The 2 reds are green, and the Docker ones are not run here.
- GOLDEN-CHECK against `f717007d` printed nothing. `git diff --stat 23e21ee8 HEAD -- src` printed nothing.
- Lock waits: 7 in the gate script's background loop, ~5 manual retries, 2 mutation runs skipped on LOCK-HELD and redone. No stale lock; no MSB4166.
- `dotnet build-server shutdown` ran.

**Brief contradictions.**
- `MembershipChangeDates` is `private static` (`PeriodCalculationService.cs:2080`), not `internal static`; I pinned the cut through `BuildPlanWithHistoriesAsync`.
- The census command `git grep "new PeriodCalculationService("` finds 22 files; 5 more construct the service with target-typed `new(`. Total 27, of which 25 need readers (not 20 or 21).
- Brief 7 says the replay fact is Docker; I wrote a local twin as well.

**Declared deviations.**
- Old `Edit_CreatesNoPayrollBoundary` → `Edit_MembershipSupersede_CutsThePayrollMonthAt16March` and `Edit_RegimeOnlySupersede_CreatesNoPayrollBoundary`, as the hint suggested.
- Mutation worktree in the scratchpad, not under `.claude/worktrees`, because the harness refused that path.
- Builds and tests ran as background waiter scripts (one dotnet command per lock hold) rather than foreground, to wait for the lock without sleeping.
- L-1 and L-2 shared one run, and M-20 and M-38 each had their own. The red lists are disjoint and shown above.

**Not built / not checked.**
- No Docker fact was run (CI-pending): the five above, plus the existing `EmployeeHrFactsTests` set-up. The Docker facts' SQL shapes and the February-export set-up are untested.
- `Edit_MembershipSupersede_…`'s `EmployeeProfileChange` cause-summary assertion rests on the report's statement; I did not observe it.
- No unit fact for a VOIDED row; the voided skip is in the Postgres reader and the read-back fact. The precedence function's skip is 15010's.
- M-7 not run (above). No mutation for `NothingChanged_Passes`.
- Mutation runs were at `9905210f`; the later changes are comments plus one added assertion.

**Found, not fixed.** Nothing new in `src`. TASK-15013's reported stale remarks stand: `EmployeeHrFactsResolver.cs:9-10`, `init.sql:983`, `BoundaryDetector.cs:180-181`, `PeriodPlanner.cs:634-637`.

**Shortcuts taken.** None.

**Gate results.** All as in Measured. Commits: `9905210f`, `31f83eac` on `s150-15013-t`.