# S150 CI-M0 — the frozen expected-red lists (three concurrent runs)

*Frozen by the Orchestrator on 2026-12-02, before the push. Sources:*
- *the colour tables in `TASK-15003-T-fixup3-report.md`, `TASK-15004-T-fixup-report.md` and `TASK-15006-report.md`;*
- *the frozen-list updates ruled at TASK-15006's Step 5a;*
- *the adversarial partition check `.claude/reviews/S150-CI-M0-partition-reviewer-c1.md` (Fable 5.2), whose five WARNINGs are applied here.*

## Why three runs

- A mutation run proves that a test can fail: the code is broken on purpose, and the test must turn red.
- With every break applied at once, one can hide another. M-10's `GREATEST` keeps pending at 0, so M-11's give-back fact goes green.
- Two breaks can also together redden a test that neither reddens alone. `15003-T/L-6` with `15006/L-1` does this to the cross-OK care-day fact.
- P-7 item 6 moves such mutations to a separate run. The three runs execute concurrently, as separate draft PRs; the CI workflow has no concurrency group.

## Read-off rule (P-7 items 4-6)

- **Each run shows exactly its list red.** A missing red or an extra red is a STOP, traced before anything is recorded as proved.
- **Facts are read from the trx files by name, and the executed facts are counted** against CI-W0's count for the same project.
- **A mutation is recorded as proved only if its unique red is red.**
- **"Expected green" entries are facts that a single mutation would redden but the run's combination does not.** They must be green.

## Branches

All three were first cut from CI-W0's sha `64578f4d`, with one commit per mutation, and compiled locally (Backend.Api and Payroll: 0 errors).

**Re-cut 2026-12-02 from `c1d0b096`** (master with TASK-15004-T's CI-W0 fix-up merged). That is the sha CI-W0's rerun tests (run `46840251866`, PR #79).
- **The patches are unchanged**, and all applied cleanly.
- **Against the first cut,** each branch differs outside `docs/` and `.claude/` only in the fixed test file (`git diff --stat`). So `src/` is byte-identical to the compiled first cut, and the test file built clean on master's identical tree (the fix-up's gate).
- **The rerun and the three runs were pushed together**, because CI-M0 needs CI-W0's green sha, not a finished run. If the rerun is red, these runs are repeated.

| Run | Branch | Tip | Mutations |
|---|---|---|---|
| A | `ci/s150-m0a` | `d0898069` (PR #80, run `46840325896`; first cut `87ea29ab`) | M-11, M-12, M-13, M-36, M-40, M-47, `15004-T/L-4`, `15003-T/L-3`, `15003-T/L-4`, `15003-T/L-6`, `15006/L-3` |
| B | `ci/s150-m0b` | `eb62b396` (PR #81, run `46840345445`; first cut `a8ad4a58`) | M-9, M-10, M-37, M-45, `15003-T/L-5` |
| C | `ci/s150-m0c` | `f87b247f` (PR #82, run `46840364161`; first cut `83ede9fa`) | `15003-T/M-6`, M-8, `15004-T/L-2`, `15006/L-1`, `15006/L-2` |

**Not in CI-M0** (proven by local runs): `15004-T/L-1`, `15004-T/L-3` and `15006/L-4`.

## Run A — expected red (31 facts)

| Fact | Red under (in this run) |
|---|---|
| `SettlementReversalRederivationTests.BareReversal_AfterGiveBacks_NegativePendingIsReleasedToZero` | **M-11 (unique)** |
| `SettlementReversalRederivationTests.BareReversal_UsedEqualsWouldBe_PendingZero` | M-11 |
| `SettlementReversalRederivationTests.BareReversal_EmitsRevaluedWithUsedDeltaWithheldReleaseAndPendingZero` | M-11 |
| `SettlementReversalRederivationTests.ReverseAndSupersede_PendingZero` | M-11, M-40 |
| `SettlementReversalRederivationTests.ReverseAndSupersede_EmitsRevaluedWithUsedDeltaWithheldReleaseAndPendingZero` | M-11, M-40 |
| `SettlementReversalRederivationTests.ReverseAndSupersede_SuccessorUsedEqualsWouldBe` | **M-40 (unique)** |
| `SettlementReversalRederivationTests.TerminationSupersede_BalanceUsedEqualsRowsSum` | M-40 |
| `SettlementReversalRederivationTests.TerminationSupersede_EmitsRevaluedWithUsedDeltaWithheldReleaseAndPendingZero` | M-40 (the 15004-T table also names M-11) |
| `PayInputsLockCensusTests.BareSettlementReversal_WaitsFirst_Shared_HoldsNothingElse` | **M-12 (unique)** |
| `QuotaUseWriterCensusTests.SettlementReversal_Rederives` | M-12 |
| `QuotaUseWriterCensusTests.AgreementConfigPublish_Rederives` | **M-13 (unique)** |
| `Qual284ZeroUseTests.Sick37Vacation37_Planned37_VacationZeroUseNoLineNamed` | M-13 |
| `SettledYearRederivationTests.SettledYearTwoDifferentPublishes_PendingEqualsSecondDifferenceOnly` | M-13, M-36 |
| `SettledYearRederivationTests.BackdatedPublish_SkippedReported_ReversalRederives` | M-11, M-13, M-36, M-40 |
| `ConfigPublishHandOffTests.LocalProfileWriteIntoSettledYear_SettledYearRow_RowsRewritten_UsedFrozen_PendingSet` | **M-36 (unique)** |
| `SettledYearRederivationTests.SettledYearLocalProfileAThenB_RowsAndPendingAtEachStep` | M-36 |
| `ProfileBackdatingEndpointTests.PUT_Backdate_SkipsSettledSpecialHolidayYear_AndRaisesSettledYearWorklistRow` | M-36 |
| `ProfileBackdatingEndpointTests.PUT_TodayDatedEdit_WhoseRevaluationSkipsASettledGroup_RaisesASettledYearRow` | M-36 (added by the partition check, WARNING 1) |
| `ScheduledProfileChangeEndpointTests.PUT_FutureDated_ReachingATerminationSettledYear_DoesRaiseASettledYearRow_ViaTheSkipPath` | M-36 |
| `TransferHandOffTests.TransferIntoSettledYear_SettledYearRow_RowsRewritten_UsedFrozen_PendingSet` | M-36, `15004-T/L-4` |
| `ParkedSkemaSaveTests.SkemaSave_ParkedBehindPublish_StoresUseUnderNewNorm` | **M-47 (unique)** |
| `QuotaUseWriterCensusTests.UserEdit_OrganisationTransfer_Rederives` | **`15004-T/L-4` (unique)** |
| `QuotaUseWriterCensusTests.UserEdit_OrganisationAndAgreementCode_EachBookingMovesOnce_DeltasSumToTheTotalMove` | `15004-T/L-4` |
| `QuotaUseWriterCensusTests.UserEdit_OrganisationAndAgreementCode_ScheduledChange_SecondPassMovesOnlyWhatTheFirstDidNotMove` (renamed 2026-12-02 by `e41fc9dd`, the CI-W0 fix-up, from `…SecondEventCarriesOnlyWhatTheFirstDidNotMove`; R-5a-59. Under L-4 its first failing assertion is the event count: 1, not 2) | `15004-T/L-4` |
| `QuotaGateJudgedChangeTests.DayBound_WorkThreePointSevenZeroSix_VacationThreePointSixNineFour_Refused_WritesNothing` | **`15003-T/L-3` (unique)** |
| `QuotaGateJudgedChangeTests.DayBound_WorkThreePointSevenZeroFour_VacationThreePointSeven_Accepted_RecordsHalfADay` | `15003-T/L-3` |
| `QuotaGateJudgedChangeTests.InLockGate_OpenYear_TwoDaysBeyondRemainingWithCarryover_Refused_WritesNothing` | **`15003-T/L-4` (unique)** |
| `SkemaFullDayOnlyGuardTests.FullDay_NoDatedConfigCoversTheDate_PartDayCareDay_Rejected422_NothingWritten` | **`15003-T/L-6` (unique)** |
| `SkemaFullDayOnlyGuardTests.FullDay_CareDayConfigSoftDeleted_PartDayCareDay_Rejected422_NothingWritten` | `15003-T/L-6` |
| `SkemaFullDayOnlyGuardTests.MonthGet_NoDatedConfigCoversTheDate_ServesFullDayOnlyForCareDay` | `15003-T/L-6` |
| `Qual284RegisterExampleTests.PayrollHalf_UntrackedMonth_ExportEventStillNamesTheClippedRow` | **`15006/L-3` (unique)** |

**Expected green in A:**
- `SkemaFullDayOnlyGuardTests.FullDay_CareDayPartDay_OnAnOk24DateOfAnOk26Employee_Refused422_RequiredHours74`: `15006/L-1` is not in A.
- `QuotaGateJudgedChangeTests` day-bound parity, on both hosts.
- Every other fact.

## Run B — expected red (17 facts)

| Fact | Red under (in this run) |
|---|---|
| `SettledYearSkemaSaveTests.SecondSaveBeyondRemaining_RefusedWithOrdinaryQuotaError` | **M-9 (unique)**, through the advisory pre-check |
| `SettledYearSkemaSaveTests.InLockGate_SecondBooking_BeyondRemaining_Refused_AfterOneIsBooked` | **M-9 (unique)**, through the in-lock site (M-6 is in C) |
| `SettledYearSkemaSaveTests.InLockGate_SettledYear_WithCarryover_CountsItInTheCap_AndInTheRefusal` | M-9, `15003-T/L-5` |
| `SettledYearSkemaSaveTests.ClearInSettledYear_PendingEqualsRowsSumMinusUsed` | **M-10 (unique)** |
| `SettledYearSkemaSaveTests.SettledYear_AfterEveryWrite_UsedPlusPendingEqualsRowsSum` | M-10 |
| `SettledYearSkemaSaveTests.SettledYearSequence_EachStepEmitsRevaluedWithheld_NoAdjusted` | M-10, M-45 |
| `SettlementReversalRederivationTests.BareReversal_UsedEqualsWouldBe_PendingZero` | M-10 |
| `SettlementReversalRederivationTests.ReverseAndSupersede_PendingZero` | M-10 |
| `SettlementReversalRederivationTests.BareReversal_EmitsRevaluedWithUsedDeltaWithheldReleaseAndPendingZero` | M-10 |
| `SettlementReversalRederivationTests.ReverseAndSupersede_EmitsRevaluedWithUsedDeltaWithheldReleaseAndPendingZero` | M-10 |
| `SettlementReversalRederivationTests.TerminationSupersede_EmitsRevaluedWithUsedDeltaWithheldReleaseAndPendingZero` | M-10 |
| `SettledYearRederivationTests.SettledYearLocalProfileAThenB_RowsAndPendingAtEachStep` | M-10 |
| `SettledYearRederivationTests.SettledYearTwoDifferentPublishes_PendingEqualsSecondDifferenceOnly` | M-10 |
| `SettledYearRederivationTests.BackdatedPublish_SkippedReported_ReversalRederives` | M-10 |
| `SettledYearSkemaSaveTests.FirstSaveIntoSettledYearWithoutBalanceRow_UsedZero_PendingOne_NextBookingFits` | **M-37 (unique)** |
| `SettledYearSkemaSaveTests.SettledYearSave_EmitsRevaluedWithheld_NoAdjusted` | **M-45 (unique)** |
| `QuotaGateJudgedChangeTests.InLockGate_OpenYear_TwoDaysBeyondRemainingWithCarryover_Refused_WritesNothing` | **`15003-T/L-5` (unique)**; `15003-T/L-4` is in A |

**Expected green in B:**
- `SettledYearSkemaSaveTests.AfterTheClear_ALaterBookingFits`: red under M-10 alone, but **masked by M-9** (WARNING 3).
- `BareReversal_AfterGiveBacks_NegativePendingIsReleasedToZero`: green under M-10, which keeps pending at 0 before and after.
- `ProfileBackdatingEndpointTests.PUT_TodayDatedEdit_WhoseRevaluationSkipsASettledGroup_RaisesASettledYearRow`: under M-37, the patch sums VACATION rows only (WARNING 5).
- Every other fact.

## Run C — expected red (9 facts and 1 theory case)

| Fact | Red under (in this run) |
|---|---|
| `SettledYearSkemaSaveTests.InLockGate_FirstSaveOfTwoDays_WithOneAndAHalfLeft_Refused_WritesNothing` | **`15003-T/M-6` (unique)** |
| `SettledYearSkemaSaveTests.InLockGate_SecondBooking_BeyondRemaining_Refused_AfterOneIsBooked` | `15003-T/M-6` |
| `SettledYearSkemaSaveTests.InLockGate_SettledYear_WithCarryover_CountsItInTheCap_AndInTheRefusal` | `15003-T/M-6` |
| `QuotaUseRederivationTests.ClearingMistakenWork_RaiseUngated_RemainingNegative` | **M-8 (unique)** |
| `QuotaGateJudgedChangeTests.MixedSave_ClearWorkAndBookWithinRemaining_Succeeds_UsedEnds250572` **case `repostUnchanged: false` only** | M-8; the `true` case stays green |
| `ParkedSkemaSaveTests.SkemaWorkOnlySave_ParkedBehindPublish_RefusedByDayBound` | **`15004-T/L-2` (unique)** |
| `SkemaFullDayOnlyGuardTests.FullDay_CrossOkVersion_VacationFlagOnOk24Only_GuardReadsTheAbsenceDatedConfig` | **`15006/L-1` (unique)** |
| `SettledYearRederivationTests.BackdatedPublish_SkippedReported_ReversalRederives` | **`15006/L-2` (unique)** |
| `ConfigPublishHandOffTests.Ok24PublishMonday5January2026_ListsJanuaryToApril_NotMay` | `15006/L-2` (pre-S150 fact, WARNING 2) |
| `ConfigPublishHandOffTests.PublishBeforeExportedMonth_LinesUnchanged_RowWithEventAndAudit` | `15006/L-2` (pre-S150 fact, WARNING 2) |

**Expected green in C:**
- `SkemaFullDayOnlyGuardTests.FullDay_CareDayPartDay_OnAnOk24DateOfAnOk26Employee_Refused422_RequiredHours74`: the code clause keeps it green, because `15003-T/L-6` is in A.
- Every other fact.

## Unproven (from the partition check; an extra red here is traced, not presumed)

- **M-8** against `SkemaQuotaResaveTests`, `SkemaCellClearTests` and `SkemaCellSupersessionTests`.
- **M-10** (B) and **M-40** (A) against `SettlementReversalEndpointTests` and `S117SettlementSpecRuntimeTests`.
- **`15003-T/L-3`** against `PaidAbsenceDayBoundTests`.

## Read-off additions (2026-12-02, after the runs; the frozen lists above are unchanged)

- **Run A, one extra red, traced:** `SkemaCellClearRaceTests.ClearThenInLockQuotaRefusal_RollsBackTheClear`, red under `15003-T/L-4` and not unique.
  - Its fixture puts `used` at the cap by SQL while the request waits for the lock. The mutated open-year in-lock gate (`guardCap + Δ`) then passes where the real one refuses.
  - The partition check did not count this class among the facts that reach the gate.
  - The trace is in `docs/sprints/SPRINT-150.md`, under "CI-M0 A".
  - `InLockGate_OpenYear_TwoDaysBeyondRemainingWithCarryover_Refused_WritesNothing` stays `15003-T/L-4`'s unique red.
- **Runs B and C:** exactly their lists.
