*Saved verbatim by the Orchestrator on 2026-12-07, from the `test-qa` agent's final message (run on Opus, R-5a-138).*

TASK-15043-T-C2-REPORT

## In plain words (for the PM)

**The re-export check.** When payroll is asked to export a month it has already exported, with exactly the same lines, it does nothing and returns the existing export. TASK-15043's cycle 2 widened that "nothing changed" check. It now also compares the month's nine recorded flex facts, so a month whose flex outcome changed is no longer quietly kept: it answers 409 and sends the administrator to a correction.

**What I proved**, end to end with the real rule engine, on months with no hours:
- Adding a minus cap turns "breach not measured" into a 12.80-hour breach. The re-export answers 409 and leaves the record unchanged. The correction then records the breach, and a re-export after it is the no-op again.
- Adding a plus cap the month never reaches turns "no flex cap configured" into "within the cap": 409.
- Moving a weekend off the flex scheme changes only the membership text: 409.
- An unchanged re-export, and a re-export of a month before the ledger start, are still the no-op (200).

Each of the three changed cases answered 200 on the previous code. A mutation that reduces the check back to the balances turns exactly those three red, and nothing else among 51 sibling facts.

**The stand-in engine.** I also repaired the stand-in rule engine most payroll tests use:
- its numbers now add up under a configured payout;
- the payout action comes from the test's own setting;
- it refuses to answer any month whose numbers break the flex identity.

176 facts that use it pass on a local database.

## Base and commits
- **Base:** `a88ace3e` (TASK-15043 c2) on top of my `225ac6fa`.
- **My commits:**
  - `a202af1a`: the stub's identity, R-5a-139 item 2, and the 409 docstring (item 4);
  - `d99a6546`: the re-export facts (item 1).
- Not merged or pushed. Each commit is signed `Co-Authored-By: Claude Opus 5.5`.

## The facts: `FlexReExportCompareTests` (Docker, real engine, `FlexRecordingWorld`; CI-pending)

**Why every month here has no hours (R-54).** Each calculation stamps its lines with its own manifest id, and the content hash covers the lines. So a re-export of a month with lines always meets the "different content" 409 first; only a month with no lines reaches the flex compare.

**The hand values:**
- June 2026 has 22 weekdays and no holiday. With no hours: delta −22 × 7.40 = **−162.80**, `LEDGER_START` 0 to −162.80, `NO_CAP_CONFIGURED`, `2026-06-01..2026-07-01 ON`.
- August 2026 has 21 weekdays. Delta **−155.40**.

**Inputs.** The caps go through the profile writer and membership through the HR-facts writer, after the first export. Approvals, the July ledger record and June's raw record are seeded by SQL.

**The facts:**
- **(a) `ReExport_AfterAMinusCapIsAdded_Answers409_RecordUnchanged_ACorrectionRecordsTheBreach`** (F).
  - **Setup:** June exported with breach NULL; minus cap 150.00 from 1 April.
  - **What the engine now answers:** breach max(0, 162.80 − 150.00) = **12.80**.
  - **Expected:** the re-export answers **409** `payroll-export-conflict`. The `error` contains "recorded flex outcome" and "use a correction (/api/payroll/recalculate)". The record is unchanged (all nine columns) and there is still one export event.
  - **No dead end:** the correction records breach 12.80 (closing still −162.80, never deducted). The next re-export answers 200 with the original export id; still one export event.
- **(b) `ReExport_AfterAPlusCapAboveTheBalanceIsAdded_Answers409_RecordUnchanged`** (F). A plus cap of 37.00 that −162.80 never reaches; the engine now answers `WITHIN_CAP`. The re-export answers 409 and the record keeps `NO_CAP_CONFIGURED`. One event.
- **(e) `ReExport_AfterAWeekendIsMovedOffTheScheme_Answers409_TheMembershipTextUnchanged`** (F).
  - **Setup:** August is exported (−155.40, all on). HR then records off from Sat 1 August and on from Mon 3 August.
  - **Why only the text moves:** the two days off carry no norm and no hours, and no on-scheme stretch precedes them. So no exit, balance or cap state moves; only the text becomes `2026-08-01..2026-08-02 OFF; 2026-08-03..2026-09-01 ON`.
  - **Expected:** 409; the record keeps its text; one event.
- **(c) `ReExport_Unchanged_IsStillTheNoOp_200_TheSameExportId_NothingEmitted`** (R). The same export id, the record unchanged, one event.
- **(d) `ReExport_Untracked_SameLines_IsStillTheNoOp_200_NothingEmitted`** (R).
  - **Setup:** the ledger starts in July, and June holds a raw record with no lines.
  - **Expected:** June runs `UNTRACKED`, with null balances: 200, no event, and the record stays all null.

**Red-first.** I checked out `225ac6fa`'s `PayrollExportService.cs` in a detached probe on fresh databases, ran the facts, then restored it. (a), (b) and (e) are red; (c) and (d) are green, as designed. The quoted reds:
- (b): `expected 409, got 200: {… "closingFlexBalance":-162.80,"flexProvenance":"LEDGER_START","capState":"WITHIN_CAP","capRemovedHours":0 …}`
- (a): `expected 409, got 200: {… "capState":"NO_CAP_CONFIGURED","capRemovedHours":0,"minusCapBreachHours":12.80 …}`
- (e): `expected 409, got 200: {… "closingFlexBalance":-155.40,"capState":"NO_CAP_CONFIGURED" … "flexMembershipStretches":"2026-08-01..2026-08-02 OFF; 2026-08-03..2026-09-01 ON"}`

The old code returned the engine's new outcome in the 200 and kept the stale record.

**The stretches case (e) differs from the reviewers' literal shape.** The reviewers described "days worked exactly at the norm". That cannot be a same-hash re-export: worked days have lines, so the re-export meets the content 409 first (R-54). A weekend with no hours carries delta 0 whether it is on the scheme or off it, which is the same principle on a month with no lines.

## The mutations (local cluster, detached probe at `d99a6546`; production restored after each run)

**15043-T/L-13: the compare reduced back to the triple.** I dropped `&& recorded.Flex == RecordedFlexColumns.Of(flex.FlexOutcome)` at `PayrollExportService.cs:854` and the all-null-nine clause at `:848`.
- **Red:** (a), (b) and (e), each with `expected 409, got 200`.
- **Green:** (c) and (d).
- **Also run under L-13:** `FlexLedgerHostTests`, `PayrollExportRecordTests` and `FlexLedgerCase3aHostTests`, 51 facts, all green. So only the new facts detect the widening.

**15043-T/L-14: an over-strict compare.** `RecordedFlexMatches` answers "differs" for every month.
- **Red:**
  - (c): "the unchanged re-export: expected 200, got 409";
  - (d): "June, untracked: expected 200, got 409";
  - (a): its after-correction re-export, "expected 200, got 409".
- **Green:** (b) and (e).

## The stub's identity (R-5a-139 item 2)
- **`StubFlexSettlement.Settle(root, opening, delta, removed, removedAs)`.**
  - The balance after the last cap test is opening + delta − removed.
  - Removed hours need a state, `PAID_1_1` or `FORFEITED`, and an evaluated on-scheme day.
  - Every answer passes a self-check, closing = opening + delta − removed − exitForfeited + exitDeficit, or it throws `InvalidOperationException`.
- **`FlexLedgerStubEngine`:**
  - delta = closing − opening + removed;
  - the removed hours go under the fact's configured action: `Configure(…, payoutHours, aboveCapAction)`, where `PAY_1_1` gives `PAID_1_1` with a `FLEX_PAYOUT` line and `FORFEIT` gives `FORFEITED` with no line;
  - removed hours without an action are refused, so the stub never forces `PAID_1_1`.
- **The four facts that configure a payout** now pass `aboveCapAction: "PAY_1_1"`, labelled `// S150 R-5a-139`: `FlexLedgerHostTests:162`, `:784`, `FlexLedgerCase3aHostTests:104` and `FlexLedgerReplayTests:148`.
- **The other three stubs** call `Settle` with their own opening and a zero delta: `TestFixtures.DefaultRuleEngineHandler`, `EmploymentEdgesTimelineTests`' stub and `ReplayEchoRuleEngine`.
- **`Export_MonthWithPayout_RecordsOpeningClosingProvenance_ClosingEqualsCap`** now answers delta 106.5, removed 6.5, closing 100: identity 0 + 106.5 − 6.5 = 100.
- **The re-run on the local cluster: 176 of 176 green.**

| Group | Classes (green) |
|---|---|
| Flex ledger, stub engine | `FlexLedgerHostTests` 30, `FlexLedgerRaceTests` 5, `FlexLedgerStaleChainHostTests` 6, `FlexLedgerStaleChainRaceTests` 1, `FlexLedgerCase3aHostTests` 7, `FlexLedgerReplayTests` 2 |
| Payroll, other | `FlexCapCrossingTests` 2, `SickCodeVocabularyPayrollTests` 15, `ChildSickCallHomePayrollTests` 2, `PayrollActivityTypeRefusalTests` 6, `PayrollFourEyesRefusalTests` 4, `PayrollExportRecordTests` 14, `EmploymentEdgesTimelineTests` 2, `FlexReExportCompareTests` 5 |
| Leaver, all 11 classes (63) | `LeaverHrOnlyFloorTests` 14, `LeaverPastGraceByDateTests` 14, `LeaverGraceTests` 7, `LeaverTreeLockAndAuditTests` 5, `LeaverHrFollowUpWindowTests` 3, `LeaverHrOnlyTests` 3, `LeaverFourEyesAcrossGraceTests` 2, `LeaverHrOnlyPayrollFloorTests` 2, `LeaverGraceExportTests` 1, `LeaverOrphanSendApproveTests` 1, `LeaverRecalculateGuardTests` 1 |
| Replay, echo engine | `ReplayFrozenInputsTests` 15, `FrozenConfigReplayTests` 5, `ManifestProjectionRebuildPlanInputsTests` 1, `W0ManifestReplayTests` 1 |

## Item 4
`FlexLedgerHostTests.cs:486-488` (`Export_RawRecordedMonth_Returns409_ExportConflict`): the docstring now quotes the new sentence, "the same lines but a different flex balance or recorded flex outcome ... use a correction" (R-5a-139). The fact itself asserts only the status and `kind`; that is unchanged.

## Gate figures
- **Build** (`--no-incremental`, `-m:2`, under the shared lock): **0 errors, 145 warnings.**
- **Tests:**
  - Unit **2247**: unchanged, since no Unit file changed.
  - DemoSeed **203**.
  - Regression `Category!=Docker` **220**: unchanged; the new class is Docker.
- **Lock census:** `PayInputsLockCallSiteCensusTests` passes, **21 exclusive and 3 shared**.
- **GOLDEN-CHECK** (`225ac6fa..HEAD`) prints nothing.
- `git diff --stat a88ace3e HEAD -- . ':!tests'` prints nothing: no file outside `tests/**`. The tree is clean.
- **Local cluster:** port 55492, stopped and deleted afterwards. The probe worktree is removed and the build lock released.

## Not built / not checked
- **CI-pending:** every Docker fact. The local-cluster runs are evidence, not the run of record.
- **Kind R and their red:** the over-strictness facts (c) and (d) are green on `225ac6fa` by design. Their red is L-14.
- **Not run:** a fact for the dead-end case (a month that lost its EMPLOYED days). TASK-15043's analysis shows it never reaches the compare (no flex-ledger write), and `PayrollExportEventMirrorTests.CorrectionOfAMonthWithNoEmployedDay_…` already pins that its correction leaves the record as paid.

## Found, not fixed
None new.

## Shortcuts taken
None.

The same text is in `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15043-T-c2-report.md`.

Files:
- **New:** `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a911dbec9683fa49b\tests\StatsTid.Tests.Regression\Payroll\FlexReExportCompareTests.cs`
- **Edited** (under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a911dbec9683fa49b\tests\StatsTid.Tests.Regression\`):
  - `TestSupport\StubFlexSettlement.cs`
  - `Payroll\FlexLedgerHostHarness.cs`
  - `Payroll\FlexLedgerHostTests.cs`
  - `Payroll\FlexLedgerCase3aHostTests.cs`
  - `Segmentation\FlexLedgerReplayTests.cs`
  - `Segmentation\TestFixtures.cs`
  - `Payroll\EmploymentEdgesTimelineTests.cs`
  - `Segmentation\ReplayEchoRuleEngine.cs`
