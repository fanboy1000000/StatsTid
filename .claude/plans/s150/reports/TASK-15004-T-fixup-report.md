TASK-15004-T-FIXUP-REPORT

*Saved by the Orchestrator, 2026-12-01. This is a faithful condensation; the full text is in the agent transcript. It covers the Step 5a cycle-1 test round, rulings R-5a-47, -48, -52 (test half), -55 and -56 in `docs/sprints/SPRINT-150.md`.*

**Tip `f5bf66ed`** on `s150-15004-t`: two tests-only commits (`759c2e21`, `f5bf66ed`) on `0bfbd021`, 7 files changed, +151 / −33. `git diff --stat 0bfbd021 -- src frontend` prints nothing.

## Rulings
- **R-5a-47:**
  - `TransferHandOffTests` and `ConfigPublishHandOffTests` assert two triggers of the writer's kind and event. The original date assertions are kept, and so is the local-profile fact's actor check.
  - The figure-bearing trigger is chosen by `Assert.Single(triggers, t => t.TryGetProperty("storedUse", out _))`, with stored 0.5000 and would-be 0.5286.
  - `QuotaUseWriterTestBase.SettledWorklistTriggerAsync` asserts a count of 2 and selects the same way; there is no `.Last()`.
  - The three docstrings and the AC-0.6 line are corrected.
- **R-5a-56:** the transfer re-pin asserts exactly one `EntitlementBalanceRevalued`.
- **R-5a-52, test half:** the "Scope" paragraph of `ScheduledProfileChangeEndpointTests.cs` now says every re-deriving writer can reach the skip path.
- **CS8604:** removed. `--no-incremental` gives 0 errors and 146 warnings.

## New and changed facts (Docker)
- **`BareReversal_AfterGiveBacks_NegativePendingIsReleasedToZero`** (N; M-11's unique red).
  - **Fixture:** HK books 7.4 h on Monday 2 March, giving 1.0 and used 1.0. The year is YEAR_END-settled by SQL, then one save clears the booking.
  - **Derivation:** rows' sum 0, so pending = 0 − 1.0 = −1.0. A bare reversal sets pending to 0.
  - **What it asserts:** pending = 0 only. Under M-10's `GREATEST`, `used` and the negative premise both go wrong for M-10's own reason, so they are not asserted.
  - **Colour:** green under M-10, where pending is 0 before and after; red under M-11, where pending stays at −1.0.
  - It was reworked in `f5bf66ed`, after the agent found that M-10 would have turned the first version red.
- **`UserEdit_OrganisationAndAgreementCode_EachBookingMovesOnce_DeltasSumToTheTotalMove`** (changed).
  - STY02's local HK norm is now 36 h, against HK's central 35 h. The final figure is 3.7 / 7.20 = 0.5139, delta 0.0139.
  - Red under `15004-T/L-4` (the organisation substitution dropped), which gives 0.5286.
- **`UserEdit_OrganisationAndAgreementCode_ScheduledChange_SecondEventCarriesOnlyWhatTheFirstDidNotMove`** (F, new).
  - **Fixture:** booking A on 10 June and booking B on 8 July, both 0.5000. A scheduled row, set by SQL, has AC until 1 July and PROSA from then. One edit sets HK + STY02 from 1 June. STY02's local HK and PROSA profiles are both 36 h.
  - **First pass** (`AGREEMENT_CODE_CHANGE`, over [1 June, 1 July)): A moves to 0.5139, delta 0.0139.
  - **Second pass** (`ORGANISATION_TRANSFER`, from 1 June): A is unchanged; B moves to 0.5139 under PROSA at STY02, delta 0.0139.
  - **Expected:** two events, each carrying only its own booking, and `used` 1.0278.
  - **Red** if the second pass does not run, if it re-carries A, or under L-4.
  - **Untested assumption:** the repository ends the written code row at the scheduled boundary when no carry-forward is asked. This was read from the code's comments, not confirmed.

## CI-M0
The patches were regenerated against `0bfbd021`. The Orchestrator copied them to `.claude/plans/s150/ci-m0/`:
- `plan-M-{11,12,13,36,40,47}.by-15004-T.at-0bfbd021.patch`;
- `task-local-15004-T_{L-1,L-2,L-3,L-4}.at-0bfbd021.patch`.

The `f753ad5b` copies were removed. All ten pass `git apply --check` at `f5bf66ed`, and each compiled with the Backend project.

| Fact | M-10 | M-11 | M-12 | M-13 | M-36 | M-40 | M-47 | L-2 | L-4 |
|---|---|---|---|---|---|---|---|---|---|
| `BareSettlementReversal_WaitsFirst_Shared_HoldsNothingElse` | | | R | | | | | | |
| `SettlementReversal_Rederives` | | | R | | | | | | |
| `AgreementConfigPublish_Rederives` | | | | R | | | | | |
| `BareReversal_AfterGiveBacks_NegativePendingIsReleasedToZero` | | R | | | | | | | |
| `BareReversal_UsedEqualsWouldBe_PendingZero` | R | R | | | | | | | |
| `ReverseAndSupersede_SuccessorUsedEqualsWouldBe` | | | | | | R | | | |
| `ReverseAndSupersede_PendingZero` | R | R | | | | R | | | |
| `TerminationSupersede_BalanceUsedEqualsRowsSum` | | | | | | R | | | |
| `BareReversal_Emits…` | R | R | | | | | | | |
| `ReverseAndSupersede_Emits…`, `TerminationSupersede_Emits…` | R | R | | | | R | | | |
| `SettledYearLocalProfileAThenB_…` | R | | | | R | | | | |
| `SettledYearTwoDifferentPublishes_…` | R | | | R | R | | | | |
| `BackdatedPublish_SkippedReported_ReversalRederives` | R | R | | R | R | R | | | |
| `TransferIntoSettledYear_…` (re-pinned) | | | | | R | | | | R |
| `LocalProfileWriteIntoSettledYear_…` (re-pinned) | | | | | R | | | | |
| `SkemaSave_ParkedBehindPublish_StoresUseUnderNewNorm` | | | | | | | R | | |
| `SkemaWorkOnlySave_ParkedBehindPublish_RefusedByDayBound` | | | | | | | | R | |
| `UserEdit_OrganisationTransfer_Rederives` | | | | | | | | | R |
| both-change fact, scheduled-change fact | | | | | | | | | R |
| every other fact | | | | | | | | | |

**Unique reds** (a fact red under one mutation only):
- **M-11:** the give-back fact.
- **M-12:** the bare census fact.
- **M-13:** the publish fact.
- **M-36:** the two re-pinned hand-off facts. The local-profile one is red under M-36 alone; the transfer one is also red under the task-local L-4. 15003-T's two settled profile facts join M-36's list: `PUT_Backdate_SkipsSettledSpecialHolidayYear_…` and `PUT_FutureDated_ReachingATerminationSettledYear_…`.
- **M-40:** the successor-used fact.
- **M-47:** the parked-save fact.
- **L-2:** the day-bound fact.
- **L-4:** the both-change and scheduled-change facts.

`SettledYearLocalProfileAThenB_…` is no longer M-36's unique red, because M-10 reddens it too. No fact here is red under M-8, M-9, M-37 or M-45.

## Gate
- **Build:** 0 errors, 146 warnings (`--no-incremental`).
- **Tests:** Unit 1973; DemoSeed 180; Regression `Category!=Docker` 186.
- **Golden check:** empty.
- **Not run:** the Docker facts and the CI-M0 mutation runs.
