TASK-15004-T-REPORT

*Saved by the Orchestrator, 2026-12-01: a faithful condensation of the agent's report. The full text is in the agent transcript.*

**Commit `e0015ee8`** on `s150-15004-t`, branched from `f753ad5b`: tests only, 9 files, +1847 / −34. Not pushed. **All 32 Docker facts are CI-pending and have never been run**, and no CI-M0 mutation was run on them.

## Gate
- **Build:** 0 errors, 143 warnings (incremental; TASK-15004's `--no-incremental` build had 146).
- **Unit:** 1973 (+4).
- **DemoSeed:** 180.
- **Regression `Category!=Docker`:** 186 (+1, the static census).
- **Golden check:** empty.
- **`src` diff against `f753ad5b`:** empty.

## Facts

**Kinds:** F fails on `43228bf7`; N needs a named mutation; R is a regression pin.

**Docker facts** use one fresh container each (the `QuotaUseWriterTestBase` pattern), with hand-derived values:
- 3.7 h is 0.5000 of a day at 7.40 h;
- 0.5286 at 35 h a week (7.00 h a day);
- 0.5139 at 36 h a week (7.20 h a day).

**Local (5):**
- **`PayInputsLockCallSiteCensusTests.EveryPayInputsLockCallSite_HasADisposition`** (F, non-Docker).
  - It counts every `src/**/*.cs` line holding `PayInputsLock.AcquireExclusiveAsync` or `AcquireSharedAsync` that is not a `//` comment. The 5 doc-comment `cref`s are excluded, and so is `PayInputsLock.cs`.
  - The counts are **14 exclusive and 3 shared**, each with a disposition.
  - A REDERIVES file must contain "Rederive".
- **`ClippedAbsencesAuditMapperTests`** (4 Unit facts):
  - two clips project `clippedAbsences` in event order, last (F, one fact per mapper);
  - null or empty projects no key (R);
  - `15004-T/L-1`, run locally, turned only the retroactive two-clip fact red.

**Docker, `PayInputsLockCensusTests` (3):**
- `BareSettlementReversal_WaitsFirst_Shared_HoldsNothingElse` (N, M-12; `// S150 R3 (REF:152, :278)`).
- `ReverseAndSupersedeWithoutCorrection_WaitsFirst_Shared_HoldsNothingElse` (N): a leaver ending 28 February 2026, reversed with no correction.
- `UserCreation_WaitsFirst_HoldsNothingElse` (F): `POST /api/admin/users` waits on `(148,1)`, then answers 201.

**Docker, `QuotaUseWriterCensusTests` (13).** Each books 3.7 h on Wednesday 10 June 2026; the writer then moves the day to 7.00 h from Monday 1 June.
- **The lock order is seen from `pg_locks`:** the request waits on `(148,1)` holding nothing, then waits on the employee key holding `(148,1)`.
- **Each fact asserts:** the row becomes 0.5286, `used` follows, and exactly one new `EntitlementBalanceRevalued` carries the replacement, the `usedDelta` and the writer's `TriggerKind`.

| Fact | TriggerKind | Note |
|---|---|---|
| `UserEdit_OrganisationTransfer_Rederives` | `ORGANISATION_TRANSFER` | |
| `UserEdit_AgreementCode_Rederives` | `AGREEMENT_CODE_CHANGE` | |
| `AgreementCodeRoute_Rederives` | `AGREEMENT_CODE_CHANGE` | |
| `EmployeeProfilePut_Rederives` | `PROFILE_CHANGE` | fraction 0.8: 0.6250, delta 0.1250 |
| `AgreementConfigPublish_Rederives` | `CONFIG_PUBLISHED` | M-13's frozen red |
| `LocalProfileWrite_Rederives` | `CONFIG_PUBLISHED` | |
| `PositionOverrideCreate_Rederives`, `…Update_…`, `…Activate_…` | `CONFIG_PUBLISHED` | |
| `PositionOverrideDeactivate_Rederives` | `CONFIG_PUBLISHED` | back to 0.5000, delta −0.0286 |
| `SettlementReversal_Rederives` | `SETTLEMENT_REVERSAL` | bare mode; used 2.0 |

- **R-5a-16: `AgreementCodeRoute_DatedBeforeTheYearStart_NewBalanceRowSeededFromTheNewAgreementsQuota`** (F).
  - Setup: a stale row at 0.4000 and no 2025 balance row. HK's OK24 quota is set to 27, and the code changes from AC to HK dated 4 August 2025.
  - Expected: the row becomes 0.5000, and the created `total_quota` is **27**, not AC's 25.
- **The both-change user edit: `UserEdit_OrganisationAndAgreementCode_EachBookingMovesOnce_DeltasSumToTheTotalMove`.**
  - Each booking moves in exactly one event, and the `usedDelta`s sum to the total move.
  - This differs from the brief: see Brief contradictions.

**Docker, `SettledYearRederivationTests` (3):**
- **`BackdatedPublish_SkippedReported_ReversalRederives` (AC-0.6).**
  - A 35 h publish dated 1 June, run on the clock date 11 January 2027: the row becomes 0.5286, `used` stays frozen at 0.5000, and pending is 0.0286.
  - One Revalued event: `usedDelta` 0, withheld 0.0286, `CONFIG_PUBLISHED`.
  - The worklist row shows stored 0.5000 and would-be 0.5286.
  - Reverse-and-supersede then gives `used` 0.5286 and pending 0, an event with `usedDelta` 0.0286 and withheld −0.0286, and successor sequence 3 with snapshot `used` 0.5286.
  - Red under M-11, M-13, M-36 and M-40.
- **`SettledYearLocalProfileAThenB_RowsAndPendingAtEachStep` (M-36; two local-profile writes).**
  - After A: rows 0.5286, pending 0.0286.
  - After B: rows 0.5000, pending 0, withheld −0.0286.
  - `used` stays 0.5000 throughout.
- **`SettledYearTwoDifferentPublishes_PendingEqualsSecondDifferenceOnly`.**
  - A 35 h publish dated 1 June, then a 36 h publish dated 8 June: the row is 0.5139.
  - Pending is **0.0139**, not 0.0425.
  - The second event: withheld −0.0147, pending-after 0.0139.

**Docker, `SettlementReversalRederivationTests` (7), AC-0.13.**
- **Setup:** HK; 1.0 day booked on Monday 2 March; the year settled by SQL with frozen `used` 1.0. A Skema save into the settled year then books 1.0 on 10 March, so pending is 1.0. No row is seeded stale.
- **After the reversal:** `used` 2.0, pending 0.

| Fact | What it asserts |
|---|---|
| `BareReversal_UsedEqualsWouldBe_PendingZero` | the figures above |
| `ReverseAndSupersede_SuccessorUsedEqualsWouldBe` | the successor snapshot's `used` is 2.0 |
| `ReverseAndSupersede_PendingZero` | pending 0 |
| `TerminationSupersede_BalanceUsedEqualsRowsSum` | `used` 2.0, equal to the SQL sum; its successor-sum assertion is labelled R |
| three event-field facts, one per mode | `usedDelta` 1.0, withheld −1.0, pending-after 0, `SETTLEMENT_REVERSAL` |

**Docker, `ParkedSkemaSaveTests` (4).** The test locks the (AC, OK26) agreement rows `FOR UPDATE`, starts the publish, and sees it holding `(148,1)` and waiting. It then queues a save, sees the save waiting, and commits.

| Fact | What it asserts |
|---|---|
| `SkemaSave_ParkedBehindPublish_StoresUseUnderNewNorm` | the stored use is 0.5286, not 0.5000 |
| `SkemaWorkOnlySave_ParkedBehindPublish_RefusedByDayBound` | 7.0 h vacation + 0.2 h work is refused with 422 `paid-absence-day-bound`, planned 7.00, worked 0.2 |
| `Publish_WaitsForACoveredEmployeeWithoutRows` | R17 |
| `LockedSet_ContainsEveryEmployeeTheWorklistWriterMatches` | R22: the publish's granted employee keys (from `pg_locks`) hold A, B and C but not D, and include every worklist-matched employee |

## CI-M0

**Location:** `.claude/plans/s150/ci-m0/plan-M-{11,12,13,36,40,47}.by-15004-T.at-f753ad5b.patch` and `task-local-15004-T_L-{1,2,3}.at-f753ad5b.patch`. The Orchestrator copied them there; all nine pass `git apply --check` at `e0015ee8`. Each compiled with the Backend project.

| Id | Change | Expected red |
|---|---|---|
| M-11 | the reversal's final `SetPendingUsedDeltaAsync` leaves pending at 1.0 | `BareReversal_UsedEqualsWouldBe_PendingZero` (unique), `ReverseAndSupersede_PendingZero`, the 3 `*_Emits…` facts, `BackdatedPublish_…` |
| M-12 | a bare reversal takes `employee-` before pay-inputs | `BareSettlementReversal_WaitsFirst_Shared_HoldsNothingElse`, `SettlementReversal_Rederives` |
| M-13 | the publish's `foreach … in covered` becomes `covered.Take(0)`; the lock take is untouched | `AgreementConfigPublish_Rederives`, `BackdatedPublish_…`, `TwoDifferentPublishes_…` |
| M-36 | `ApplySettledYearAsync` skips the replacements | `SettledYearLocalProfileAThenB_…`, `BackdatedPublish_…`, `TwoDifferentPublishes_…`, both re-pinned hand-off facts |
| M-40 | the supersede branch's `RederiveReversedYearAsync` is removed | `ReverseAndSupersede_SuccessorUsedEqualsWouldBe` (unique), `ReverseAndSupersede_PendingZero`, `TerminationSupersede_…`, 2 `*_Emits…` facts, `BackdatedPublish_…` |
| M-47 | the authoritative derivation (`SkemaEndpoints.cs:2796-2800`) goes back onto the request path | `SkemaSave_ParkedBehindPublish_StoresUseUnderNewNorm` |
| `15004-T/L-1` | the retroactive mapper drops `clippedAbsences` | proven locally: the retroactive two-clip fact |
| `15004-T/L-2` | the bound re-check's in-lock read (~`:2227`) goes back onto the request path | `SkemaWorkOnlySave_ParkedBehindPublish_RefusedByDayBound` |
| `15004-T/L-3` | user creation's `AcquireExclusiveAsync` is removed | proven locally: the static census fails ("AdminEndpoints.cs Exclusive x2 (table: 3)") |

- **The bound fact is green under M-47,** because a work-only save carries no absences. L-2 is the mutation that turns it red.
- **No fact of this pass is red** under 15003-T's M-8, M-9, M-10, M-37 or M-45.
- **Unique reds:**
  - M-11: the bare reversal's pending fact.
  - M-12: the bare census fact.
  - M-13: the publish fact.
  - M-36: the A-then-B fact.
  - M-40: the successor-used fact.
  - M-47: the parked-save fact.

**Obligation 2:** each reversal fixture takes its pending from a Skema save into a YEAR_END-settled year; TERMINATION is YEAR_END-saved, then the employee is turned into a leaver.

| Fact | M-11 | M-36 | M-40 |
|---|---|---|---|
| bare `UsedEqualsWouldBe_PendingZero` | R | . | . |
| `SuccessorUsedEqualsWouldBe` | . | . | R |
| `ReverseAndSupersede_PendingZero` | R | . | R |
| `TerminationSupersede_BalanceUsedEqualsRowsSum` | . | . | R |

**Obligation 7:** `SkemaWorkOnlySave_ParkedBehindPublish_RefusedByDayBound`; M-47 names the authoritative derivation read.
**Obligation 10:** both parked-save facts stay green under M-13.

## Re-pinned (each labelled)
- **`BareSettlementReversal_DoesNotWait` → `BareSettlementReversal_WaitsFirst_Shared_HoldsNothingElse`** (`// S150 R3`).
- **`TransferHandOffTests.TransferIntoSettledYear_SettledYearRow_NoRevaluation` → `…_RowsRewritten_UsedFrozen_PendingSet`** (`// S150 REF:148`).
  - The balance and the rows are seeded consistently: one row of 3.7 h on 3 June (0.5000), `used` 0.5.
  - Expected:
    - the balance stays (25, 0.5);
    - the row becomes 0.5286;
    - pending is 0.0286;
    - one Revalued event: `ORGANISATION_TRANSFER`, `usedDelta` 0, withheld 0.0286, pending-after 0.0286.
  - The SETTLED_YEAR row assertions are kept.
- **`ConfigPublishHandOffTests.LocalProfileWriteIntoSettledYear_…` → `…_RowsRewritten_UsedFrozen_PendingSet`.** The same shape, with `CONFIG_PUBLISHED` and a 35 h local profile; `PutLocalProfileAsync` gained an optional `weeklyNormHours`.

No other existing expected value changed.

## Brief contradictions
- **The second re-derivation of a both-change user edit is a no-op.** Both re-derivations receive both changes in hand with one `effectiveFrom` (`AdminEndpoints.cs:2323-2345`, `:2584`, `:2694`). The second does something only if a scheduled code change shortens the agreement's reach.
  - The pass pinned the property that holds either way: each booking moves once, and the deltas sum to the total.
  - The scheduled-change fixture was not built.
- **M-47's line:** the brief says `:2692`; the authoritative derivation is at `:2796-2800`.

## Not built / not checked
- **Nothing in Docker was run.** Behaviours the fixtures assume, any of which could turn a fact red for a reason other than the mutation:
  - a local-profile or override `weeklyNormHours` of 35 or 36 is accepted and reaches the day norm;
  - the YEAR_END re-settlement on the 11 January 2027 clock with the go-live date set;
  - a same-day local-profile edit (`If-Match "1"`);
  - the agreement-code route accepts 4 August 2025;
  - `FOR UPDATE` on the agreement rows blocks `PublishAsync`;
  - the snapshot key is `used`;
  - the overrides' `appliesFrom` Mondays, 4 and 11 May, are accepted.
- **Not built:**
  - the scheduled-change both-change fixture;
  - a Docker-free lock-order check;
  - a separate mutation run for each of the four override writes.

## Shortcuts
- **The static census checks "REDERIVES" at file level** ("Rederive" in the file), because `AdminEndpoints.cs` and `EmployeeProfileEndpoints.cs` mix re-deriving and excluded sites. Low. It is in the docstring, with no code comment.
- **One container per Docker fact,** about 32 containers. A shared fixture would cut CI time, but would let the writers' facts leak into one another. Low.

## Files (all under `tests/`)
- `StatsTid.Tests.Regression/Concurrency/PayInputsLockCensusTests.cs`
- `StatsTid.Tests.Regression/Skema/QuotaUseWriterTestBase.cs`
- `StatsTid.Tests.Regression/Skema/QuotaUseWriterCensusTests.cs`
- `StatsTid.Tests.Regression/Skema/SettledYearRederivationTests.cs`
- `StatsTid.Tests.Regression/Skema/SettlementReversalRederivationTests.cs`
- `StatsTid.Tests.Regression/Skema/ParkedSkemaSaveTests.cs`
- `StatsTid.Tests.Regression/Organisation/TransferHandOffTests.cs`
- `StatsTid.Tests.Regression/Worklist/ConfigPublishHandOffTests.cs`
- `StatsTid.Tests.Unit/AuditMappers/ClippedAbsencesAuditMapperTests.cs`
