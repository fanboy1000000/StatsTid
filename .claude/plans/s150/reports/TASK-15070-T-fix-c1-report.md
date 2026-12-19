TASK-15070-T-FIX-C1-REPORT

Fix cycle 1 is committed as `1fa506e7` on top of `a0d70563`. No expected value moved, and two assertions were added. The gates hold: build 0 errors, Unit 2566/2566, DemoSeed 203/203, Regression `Category!=Docker` 220/220. `git diff --stat a0d70563 HEAD -- src docker tools frontend docs` prints nothing. The shim was never committed: the cluster is stopped and deleted, and the exclude line and shim file are removed.

The 0 / 145 build count is the earlier `--no-incremental` build, run before the last comment-only edits. The final build was incremental and showed 143 warnings, which is not comparable. I did not rerun the incremental full-solution build after the last comment edits; the Unit tests passed on the final build.

**Item 1: retired names.** Built.
- `PayrollF1RetiredTests.cs:17, 39, 71, 114` now say "the 409 that asked for the previous month's approval".
- `PriorMonthExportRaceTests.cs:44` says "the context member that carried the month to recheck".
- `git grep -n -i -E "prior-month-not-approved|PriorMonthNotApproved|PriorMonthToRecheck|agreement-change-mid-week|IPriorPeriodApprovalReader" -- tests` prints nothing, in any file.
- There are no remaining hits to assign to 15071-T, 15073-T or 15076.

**Item 2: WP6, WP7 and the listed remarks.** Built.
- WP6's red condition now states what it pins: a month whose only part is at 0.811 from its first day gives +8.00 flex. The per-piece pin is named as `SplitMonthHostTests.cs:164` (147.40 across a mid-month profile change).
- It claims no mutation. S145's MD-41 and MD-20 are described as naming a 31 August context piece that no longer exists. WP7 points back to WP6 the same way.
- I made true the other remarks the ruling listed, at their current line numbers: the C-W2/C-W3 notes, the calendar note, the WP1 and WP2 "reads no context day" sentences, WP3's "opening week", WP6's title and body, WP11, and WP12.

**Item 3: sweep.**
- Fixed in `PayrollHostRecalcBlockedTests` (header and both February seeds), `SplitMonthPayrollTests`, `TransferPayrollBoundaryTests`, `EmploymentWindowLiveRulesetTests` and `PayrollSegmentRequestWithoutConfigTests`.
- Also fixed in `ReplayEchoRuleEngine`, `ReplayFrozenInputsTests:611`, `EmploymentWindowPcsFixture` and `MembershipRecheckTests`.
- `SplitMonthPcsTests`: the hours reader now starts on 1 March. Only the day before the period is ever read, and 28 Feb is a Saturday, so nothing read the earlier rows. The "context day" remark on the day-before-the-month line is reworded.
- **Census, before and after:** 89 hits before, 62 after, using the ruling's command over `Regression/Payroll`, `Regression/Segmentation`, `Unit/Payroll` and `Unit/Segmentation`. The 62 are history ("was", "S150 TASK-15070", "before"), true statements about the old behaviour, or untouched files not edited by this stack.
- **Untouched files left as they were:** `DatedConfigPayrollTests`, `EmployeeProfileMarqueeTests`, `Qual284PayrollFixture`, `SickCodeVocabularyPayrollTests`, `FrozenConfigReplayTests`, `FlexLedgerOpeningTests:212-215`, `TransferPayrollNormTests:79`, `FrozenConfigRoundTripTests`. All are Monday-opening-month notes or generic wording, not live claims about the weekly model. None is owned by a later W3 task that I know of.

**Item 4: small items.**
- `PieceCoverageTests.cs:40` indentation is fixed.
- `TransferPayrollBoundaryTests`: the pieces projection carries only dates, but the frozen piece JSON has `orgId`. The fact now asserts the one piece's `orgId` equals STY02 (hand-derived: the transfer to STY02 is dated 30 June, before July). It was green on the cluster. It is argued, not run under a mutation.

**Item 5: replay fact.** Built. The fact reaches the replay's engine request, so it now asserts three things:
- A fresh calculation sends no entry dated before 1 October.
- The replay request contains the 9.00 h entry dated 30 September, exactly as recorded.
- A remark says only the last piece's membership value is sent, so the hand-built piece's membership is not what the engine sees. The engine half is TASK-15073-T's fact 1h.

The new entry assertion is argued, not mutation-observed. The earlier `15070-T/L-3` run shows the piece assertion red when the replay drops the pre-period piece, which also removes that entry.

**Runs.** Docker classes edited or re-pinned ran on a throwaway PostgreSQL 16 cluster at port 55660, fresh mode, no class that names 5432: `WeeklyPayrollTests`, `TransferPayrollBoundaryTests`, `SplitMonthPayrollTests`, `PayrollHostRecalcBlockedTests`, `EmploymentWindowLiveRulesetTests`, `PayrollF1RetiredTests` and `PriorMonthExportRace*`. Result: 43/43 green. These remain CI-pending.

**Item 6a: R-D95 audit of TASK-15070's `[V]`/`[A]` lines.**

| Lines | Fact | Keeps a subject? | Where it went |
|---|---|---|---|
| `PriorMonthExportRaceTests` `:128` [V], `:196-198` [A] | the reopen race fact | Its subject was the retired refusal, so it was re-pinned to the opposite. | `Export_OfNextMonth_Completes...` (R) and the host twin (F), per W3-11 |
| `ReplayFrozenInputsTests` `:659` [V], `:660-663` [A] | replay after reopen | Yes, the replay half. | `Replay_NeverConsultsTheLiveSources_ByteIdentical`; the fresh-refusal half retired |
| `SplitMonthPcsTests:155` [A] | merged row is the timeline row | Yes. | Unchanged; norm and merge assertions remain |
| `SinglePlanEvaluationMergerTests` `:34` [V], `:60` [A] | one result passes through the merger | Yes. | Not edited |
| `PcsNeverSilentTests` `:77, :101, :161, :168` [V] and `:123, :125, :132` [A] | approval-reader facts | The approval-reader subject is gone. | Fact 1 re-pinned as `October2026_OpensMidWeek_...` (F); the June fact folded into it; the no-hours and replay facts kept |
| `MidWeekAgreementCheckSameCodeTests:59-71` [A] | different-code row refused mid-week | No, the only subject was the refusal. | File retired |
| `PayrollPlanRefusalProblemTests:145-226` [A] | week variant | No. | Retired by TASK-15070; the planner variant stays (R) |

**Item 6b: recorder census, completed.**
- **`SickCodeVocabularyPayrollTests`:** `RuleEngineStubHandler` at `:576` records nothing. The `plan.Add` lines at `:316-320` and `:406-410` are test-data building, so "stub".
- **`RetroactiveCorrectionManifestTests`:** `NoopHandler` at `:581` records nothing, so "stub".
- **`FlexLedgerHostHarness`:** `_allCalls` and `_timelineCalls` are `ConcurrentQueue` at `:55-56`, enqueued at `:121` and `:131`, so "locked".
- **`PayInputsLockTestKit`:** `lock (_timelineBodies)` at `:219`, `:230`, `:237` and `:248`, so "locked".
- **`TestFixtures`:** `StubHandler` at `:537` records nothing, so "stub".
- **`DemoWorldPayRun`:** `RuleEngineStubHandler` at `:307` records nothing. The `problems.Add` calls at `:144-170` run in a sequential loop, so "stub" and "not reached by a parallel lane".
- The earlier census and `PayrollSegmentRequestWithoutConfigTests` (now a `ConcurrentQueue`) are unchanged.

**Not run.** I ran no new mutation for the two new assertions.
