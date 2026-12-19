TASK-15070-T-FIX-C2-REPORT

Cycle 2 is committed as `978cd45e` on top of `1fa506e7`. The only assertion change is item 5. The clean `--no-incremental` build after the last edit gives 0 errors and 145 warnings, Unit 2566, DemoSeed 203, Regression `Category!=Docker` 220. `git diff --stat 1fa506e7 HEAD -- src docker tools frontend docs` prints nothing. The retired-name grep over `tests` prints 0 hits.

1. **WP10, built.** It now says 31 August is "the day before the month: read, never sent, and NOT counted". The phrase was split across two lines, which is why cycle 1's census missed it.
2. **MD-42, built.**
   - **Reworded, no MD-42 red claimed:**
     - the `WeeklyPayrollTests` header
     - WP8 and WP10
     - WP9: "S145's MD-42 changes nothing here any more"
     - `PayrollHostRealEngineTests` RE1 and RE3, plus the two "observation point" wordings
   - **Engine half and replay fact:** each remark names TASK-15073-T's fact 1h and the replay fact at `WeeklyPayrollTests.cs:515` as the payroll-level candidate, labelled "argued, not run".
   - **Result:** `git grep MD-42` now finds only comments that say no MD-42 red is claimed.
3. **28–30 September, built.** `WeeklyPayrollTests` C-W2 and WP11 now describe them as September days in September's piece (22.20 h) that October never sends. WP11 seeds 31 August and the unnamed September days at the day norm.
4. **Membership sentence, built.** It now says every piece's `OnFlexScheme` is sent and only `OnFlexSchemeDayAfter` comes from the last piece. The hand-built piece is a copy of October's first piece, so its own `OnFlexScheme` is true like October's, and that equal value is why it changes no figure.
5. **Replay multiplicity, observed.** The `Contains` is replaced by an equality on the replay request's entries before 1 October: `Assert.Equal(new[] { (Sep30, 9.0m) }, replayCall.EntryHours().Where(e => e.Date < Oct01).ToArray())`. It is green on the cluster (`WeeklyPayrollTests`, `TransferPayrollBoundaryTests` and `PayrollHostRealEngineTests`: 20/20). The cluster method was R-D95's: port 55660, fresh mode, shim never committed, cluster deleted afterwards. I ran no red mutation for it, so the multiplicity check is argued.
6. **STY02, built.** The remark now says it proves the frozen piece's `orgId` only: the employee is STY02 today as well, so it does not prove the dated resolution picked it.
7. **Three stack-edited files, built.**
   - `FlexLedgerOpeningTests:212-215` is reworded as history ("before S150 the weekly read found no May day").
   - `FrozenConfigReplayTests:32` now reads "June 2026 opens on a Monday."
   - `EmployeeProfileMarqueeTests:444` says a manifest recorded before S150 may begin with context pieces.
   - I also fixed two false "context week is piece 0" claims in `MembershipRecheckTests:140` and `:169`, which the item list did not name.
8. **Imprecise remarks, built.**
   - `SplitMonthPayrollTests` QA1: a mid-week change is payable too.
   - `SplitMonthPayrollTests` QA1: 23–27 Feb are seeded but not read at all, since the read starts 28 Feb.
   - `SplitMonthPayrollTests` replay fact: it replays a manifest it has just made.
   - `EmploymentWindowPcsFixture:102`: the helper checks a fresh timeline.
   - `WeeklyPayrollTests` WP7: first paragraph in the past tense, like WP6.
9. **Census, rerun and counted like for like.** I used `context|opening week|opening-week|settled week|settles`, case-insensitive, on single lines, over the four directories (Regression Payroll and Segmentation, Unit Payroll and Segmentation).
   - **Lines:** 177 at `1fa506e7`, 169 after.
   - **Not enough on its own:** that pattern also matches generic `Context` (`OutboxServiceContext`, `PayrollExportContext`), so I read the hits in the stack-edited files against the live-claim terms. Everything still standing there is history, true, or an identifier.
   - **Cycle 1's "89 → 62" mixed lines and matches:** a narrower pattern, but a different count. 177 → 169 is the like-for-like figure.
   - **Still unreadable by this grep:** phrases split across a line break can still escape a line-based pattern. I read WP10 and its neighbours directly.

**Corrections to cycle 1's report.**
- **`SplitMonthPcsTests` February rows:** `InMemoryRecordedHoursReader.cs:97-101` returns them, because it ignores date bounds. The piece and segment filters excluded them. So cycle 1's "nothing read the earlier rows" was imprecise: the reader returned them and the filters dropped them.
- **`SinglePlanEvaluationMergerTests`:** it was edited by `bcf9deca`, not left unedited.

Nothing outside `tests` changed.
