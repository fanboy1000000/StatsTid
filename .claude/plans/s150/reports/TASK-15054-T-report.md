TASK-15054-T-REPORT

All 21 new and re-pinned Docker facts pass on the throwaway local PostgreSQL 16 cluster at the tip, and four named mutations each turn the expected facts red. The cluster run is evidence only; every Docker fact is CI-pending, and CI is the run of record. The non-Docker gate is green and unchanged from its baselines. The work is one commit, `384b7cb5`, on `s150-15054`, not merged and not pushed.

## First action
`git -C <worktree> log --oneline -3` showed `83b94355`, `50565d6c`, `99563f8d`, and `status --short` was clean.

## The facts
Docker facts needed no outcome-bearing record from payroll's own route. They seed through `FlexLedgerSeed.SeedAsync`, which writes the record's columns through the table's CHECK, so an impossible record fails loudly (R-D62). Every expected value is a literal from the spec, never read back.

**Kinds.** The base run at `50565d6c` with my tests overlaid gave 17 red and 4 passing, so those labels are proved, not asserted. The 17 are F. They fail with `KeyNotFoundException` on `flexOutcome`, or on the re-pin's key-set count. The 4 passing are R.

`Balance/FlexOutcomeSummaryTests.cs` is new. All nine facts are F, Docker-gated and CI-pending:
- `Summary_Forfeited_ServesTwelveHoursRemoved_FromTheNewestLedgerRecord`:
  - FORFEITED, 12.00 removed, no exit, breach null, excess 0.
  - It also pins balance 20 and month "2026-04".
  - A March PAID_1_1 record and a newer raw record are seeded, so a first-record or newest-row read fails.
- `Summary_NoCapConfigured_ServesZeroRemoved`: 0 removed, excess 1.25 on its own member.
- `Summary_Paid1To1_ServesItsRemovedHours`: 3.25 removed.
- `Summary_OffScheme_ServesTheStateAndZeros`: the state with all zeros and no exit.
- `Summary_LeftScheme_ServesKindDateAndTheTwoSums`: "2026-04-09", forfeited 1.5, deficit 2.25.
- `Summary_Leaver_ServesKindAndSums_ButNeverTheEmploymentDate`:
  - Kind LEAVER, forfeited 5.5, deficit 0, `exitDate` null.
  - The stored date 2026-04-17 appears nowhere in the raw body.
  - This is the W2d-14 and ADR-040 D7 pin.
- `Summary_MinusCapBreach_NullAndZero_AreTwoDistinctAnswers`: one employee's breach is JSON null, another's is the number 0.
- `Summary_PositiveBreach_AndDailyCapExcess_ServedOnTheirOwnMembers`: breach 1.75, excess 0.75.
- `Summary_NoLedgerRecord_FlexOutcomeIsNull_AsFlexBalanceIs`: both null, for no record and for a raw-only record.

`Approval/TeamOverviewAggregateTests.cs` gains six facts, Docker-gated:
- F `FlexOutcome_SubmittedRecorded_ServesEveryFigureAsRecorded`: the newest April record's figures, state `recorded`.
- F `FlexOutcome_DraftRejectedAndNoPeriod_AreWithheld_AsFlexBalanceIs`:
  - A DRAFT row, a REJECTED row and a no-period row each have a recorded FORFEITED 12.37 seeded.
  - Each carries `flexOutcome` null, `flexBalance` null and state `withheld`.
  - The sentinel 12.37 is absent from the whole body.
- F `FlexOutcome_SubmittedWithNoRecordedMonth_IsNull_StateNone`: also covers a raw record.
- F `FlexOutcome_PerRow_LeaverDateIsNull_LeftSchemeDateIsServed`: per-row mapping, with W2d-14 on this endpoint.
- R `FlexOutcome_EmployeeCaller_Is403_NoFigureInTheBody`: the `LeaderOrAbove` policy refuses, and the body holds no `flexOutcome`, no sentinel and no date.
- R+F `FlexOutcome_LeaderWhoIsNotTheDesignatedApprover_GetsNoRow_AndNoFigure`:
  - Mgr has org scope over STY02 but gets no row for EmpActing and no trace of the figure.
  - The designated approver Other's row carries the outcome, so the absence is not an empty fixture.

`Approval/SiblingReadMonthGateTests.cs` gains five facts, Docker-gated:
- R `Balance_LeaderInScope_UnsentMonth_Is403_NoOutcomeFigure`: the REJECTED and no-period months get the month-gate 403.
- F `Balance_LeaderInScope_SubmittedMonth_ServesFlexOutcome`: the figure the two 403s withhold is real.
- R `Balance_EmployeeReadingAnotherPerson_Is403_NoOutcomeFigure`.
- R `Balance_LeaderOutsideTheScope_Is403_NoOutcomeFigure`: a leader in a disjoint organisation reading a sent month is refused by the scope check, not the month gate.
- F `Balance_HrInScope_ReadsBalanceMonthAndOutcome_ForAnUnsentMonth` (W2d-11): HR reads `flexBalance` 20, `flexBalanceMonth` "2026-04" and `flexOutcome` for a month with no period, with no HR-facts route involved.

**R11.** Each 403 body is free of `flexOutcome`, "FORFEITED", "12.37" and any `\d{4}-\d{2}-\d{2}` date (fact 5).

| Endpoint | Caller tried | Answer |
|---|---|---|
| Balance summary | Employee reading another person | 403 |
| Balance summary | Leader outside the person's scope | 403 |
| Balance summary | Leader in scope, unsent month | 403 |
| Team overview | Employee caller | 403, the policy's |
| Team overview | Leader who is not the designated approver, with org scope | no row |
| HR editor's pre-save balance | HR in scope | 200 (the summary, W2d-11) |

**Re-pin (fact 6), labelled `// S150 R-D70:`.** `S120BalanceSpecRuntimeTests.Summary_Get200_Composite_OvertimeBalanceBothBranches_SettlementNullBranch`:
- Before: `SummaryKeys` listed 15 members and the runtime now has 16, so it was red on the tip.
- After: `SummaryKeys` is 16, including `flexOutcome`.
- I added an assertion that `flexOutcome` is null for the fixture's no-record employee.
- It passes on the cluster.
- It is the only red TASK-15054 listed.

**Helper changes.**
- `TestSupport/FlexLedgerSeed.cs`: `SeedAsync` gains optional trailing parameters for the removed hours, daily excess, the four exit columns and the breach, so its existing callers are untouched.
- `TestSupport/FlexOutcomeAssert.cs` is new. It checks the exact eight members, so a swapped figure, a dropped null or a phantom member fails with a named difference.

## Mutations
Each was applied in a detached probe worktree at `384b7cb5` and run against the local cluster on a 21-fact filter. The 21 are my 20 new Docker facts plus the S120 re-pin. Every mutation was restored by `git checkout`. The probe worktree is removed and pruned.

| Id | Mutation | Reds | One assertion failure |
|---|---|---|---|
| 15054-T/L-1 | Drop `submittedToManager &&` at the row (`ApprovalEndpoints.cs`) | 1: `FlexOutcome_DraftRejectedAndNoPeriod_AreWithheld_AsFlexBalanceIs` | `Expected: Null Actual: Object` |
| 15054-T/L-2 | Map a null breach to `0m` (`FlexLedgerReadRepository.cs`) | 11 of 21: the nine facts with a null breach and the breach pair, plus the HR and leader-submitted-month facts | `Expected: Null Actual: Number` on the pair; `Expected: null Actual: 0` on the rest |
| 15054-T/L-3 | Remove the LEAVER `CASE` from the query | 2: `Summary_Leaver_ServesKindAndSums_ButNeverTheEmploymentDate`, `FlexOutcome_PerRow_LeaverDateIsNull_LeftSchemeDateIsServed` | `Expected: null Actual: "2026-04-17"` |
| 15054-T/L-4 | The summary serves a default outcome when no month is recorded (the swap was not chosen) | 2: `Summary_NoLedgerRecord_FlexOutcomeIsNull_AsFlexBalanceIs`, the S120 re-pin | `Expected: Null Actual: Object` |

- **L-4 choice.** I chose "serves an outcome when none is recorded" over a figure swap because it is reachable at the summary's flex block, and it proves the "null exactly when `flexBalance` is" rule.
- **Sha.** All four ran against `384b7cb5` and its parent's source.
- **CI-M run.** The Orchestrator's CI-M run should expect exactly these reds.
- **Patches.** The patch files are in `...\scratchpad\t15054t\L1..L4.patch`.

## Local PostgreSQL evidence
- A throwaway cluster on port 55654 had `init.sql` applied.
- The shim lived only in the detached probe, never committed.
- On the tip, my 20 new Docker facts plus the re-pin passed 21/21 (9, then 12 in the multi-class run). The surrounding classes also passed: 65 of 65 across `TeamOverviewAggregateTests`, `SiblingReadMonthGateTests`, `S120BalanceSpecRuntimeTests`, `RejectedMonthVisibilityTests` and `FlexBalanceReadTests`.
- The 3 port-5432 classes were never run.
- The cluster is stopped and deleted, and the probe is removed.

## Measured
- `df -h /c` stayed at 4.7 to 4.9 GB free, never below 2 GB.
- One probe at a time.
- Test runs of the 21-fact filter took about 4 minutes each.

## Gate results
| Step | Result |
|---|---|
| 1. Build `StatsTid.sln -m:2 --no-incremental` | 0 errors, 145 warnings (baseline 145, none new) |
| 2. Unit | 2533/2533 (no Unit facts added) |
| 2. DemoSeed | 203/203 |
| 2. Regression `Category!=Docker` | 220/220 (no non-Docker facts added; all new facts are Docker) |
| 2. Lock census | 21 exclusive and 3 shared; my diff adds no lock lines |
| 3. GOLDEN-CHECK against `50565d6c` | prints nothing |
| 4. `git diff --stat 83b94355 HEAD -- src docker tools frontend docs` | prints nothing |

Facts for CI-W2 (Docker, CI-pending):
- all 9 in `FlexOutcomeSummaryTests`;
- the 6 `FlexOutcome_*` facts in `TeamOverviewAggregateTests`;
- the 5 `Balance_*` facts in `SiblingReadMonthGateTests`;
- the S120 re-pin.

## Brief contradictions
- **None substantive.** The brief's "every new member null" and "each figure" were read as `flexOutcome` null and each member of `flexOutcome`, per R-D70.
- **Surprise worth knowing.** The spec says the breach is null "when no month-end cap test ran", but the CHECK also allows a null breach on a LEFT_SCHEME exit that is not on the month's last day. I used it only as stored data and pin no meaning for it beyond "null as recorded".

## Declared deviations
- None; no test was renamed. `FlexLedgerSeed.SeedAsync`'s new optional parameters and the new `FlexOutcomeAssert` are additions inside `tests/**`.

## Not built / not checked
- **No HTTP wire check of `exitDate` serialization beyond the cluster run.** It is pinned as "2026-04-09" and passed locally. CI is the run of record.
- **No fact for the year overview's tile.** It does not carry the new members (TASK-15054's report), so there is nothing to pin.
- **No fact for the old-style "withheld on a REJECTED month through `RejectedMonthVisibilityTests`".** The new draft/rejected fact covers it.
- **No Docker fact has been run in CI.** Every one is CI-pending.
- **`tools/check_docs.py` was not run.** It is not in this gate.

## Found, not fixed (outside my files)
- TASK-15053's typed frontend mocks will fail `tsc` after `gen:api` until they carry `flexOutcome` (listed in TASK-15054's report):
  - `components/__tests__/BalanceSummary.test.tsx:24`;
  - `pages/__tests__/SkemaPage.test.tsx`;
  - `pages/approval/__tests__/TeamOversigt.test.tsx:128` and `TeamRowDetail.test.tsx`.
- Stale history comments, as TASK-15054 reported:
  - `src/Backend/StatsTid.Backend.Api/Contracts/BalanceResponses.cs:5-11`;
  - `src/Backend/StatsTid.Backend.Api/Contracts/SkemaResponses.cs:25`.

## Shortcuts taken
None.

Report file: `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15054-T-report.md`

Files changed, all under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\w2d-15054\tests\StatsTid.Tests.Regression\`:
- `Balance\FlexOutcomeSummaryTests.cs`
- `Approval\TeamOverviewAggregateTests.cs`
- `Approval\SiblingReadMonthGateTests.cs`
- `Contracts\S120BalanceSpecRuntimeTests.cs`
- `TestSupport\FlexLedgerSeed.cs`
- `TestSupport\FlexOutcomeAssert.cs`