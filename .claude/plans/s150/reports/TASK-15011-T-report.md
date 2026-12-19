TASK-15011-T-REPORT

## In plain words

TASK-15011 made three changes:
- An institution's eighteen flex settings now reach the configuration payroll freezes.
- Every change to a customary day now queues on the "pay inputs" lock. It also lists on HR's worklist the paid months and settled holiday years it touches.
- A custom not yet started can be voided, and "on request" customs are refused.

This pass writes the tests that prove it.

- **Run locally, all green:**
  - Unit 2014/2014 (1991 plus 23 new).
  - DemoSeed 180/180.
  - Regression `Category!=Docker` 186/186. The one red at the base, the static lock census, is now green.
- **Shown able to fail:**
  - The overlay facts, by four local mutations.
  - The census row, by two runs. Against the pre-TASK-15011 code it reds with "found 0". With a customs route's lock removed it reds with "x3, table 4".
- **Written but not run, CI-pending (Docker is unavailable here):** 17 facts, all compiled:
  - 4 lock "waits first" facts.
  - 5 worklist facts.
  - 6 void facts.
  - 2 on-request facts.
  - Six mutation patches (`L-5` to `L-10`) are saved for the CI evidence run.
- **No `src/` file changed and no golden moved.**

## First action

I ran `git checkout -B s150-15011-t cfa87b44`. `git log --oneline -4` printed `cfa87b44` (TASK-15011), `f717007d`, `882cc004`, `4fba324a`.
- I made two commits on `s150-15011-t`: `1fda339a` (the facts) and `2ceb514e` (red-conditions wording after the mutation runs). I did not push or merge.
- I did not compare against local master, since the dispatch replaced Block A with the explicit base.
- Shared build lock: never LOCK-HELD, so zero waits. One foreground build was moved to the background by the harness at 180 s and finished normally. No MSB4166.

## The facts

Dates were checked.
- The clock is Tue 30 Jun 2026.
- The custom is Wed 11 Mar 2026, valid from Thu 1 Jan 2026.
- A not-yet-started custom is valid from Wed 1 Jul 2026.
- Other dates used: Wed 8 Jul 2026, Thu 12 Mar 2026, Thu 24 Dec 2026, Mon 2 Mar and Mon 9 Mar 2026.
- Holiday year 2025 runs 1 Sep 2025 to 31 Aug 2026, with its taking window to 31 Dec 2026. Its boundary is 31 Dec 2026.

### Unit (local), `tests/StatsTid.Tests.Unit/Config/ProfileOverlayLocalSettingsTests.cs`, 23 tests, kind N

Expected values come from REF:167: local profile only, NULL means "not set", and `OfficeHours` is one window per weekday with both ends set. Each of the nine members gets a value different from every other (R-D19). That includes the two period members, which get distinct strings instead of `MONTH`.

I also made `ProfileResolutionTests.InvokeApplyProfileOverlay` `internal` so the new file can reuse it.

- `AProfileWithOnlyThisMember_YieldsThatMember_AndNoOtherMemberMoves` (9 cases): the member equals its value and the other eight stay null.
- `AProfileWithThisMemberNull_LeavesItNull_WhileTheOtherEightAreCopied` (9 cases).
- `AllNineSet_EachMemberHoldsItsOwnValue`: five Monday-to-Friday windows, each with its own start and end.
- `OneWeekdayPair_YieldsOneWindowForThatWeekday`.
- `ABaseConfigurationValue_IsNotInherited_TheNineAreLocalOnly`: a base carrying all nine, over a profile with none, gives all nine null.
- `TheCompiledCentralConfigurations_CarryNoneOfTheNine`: checks every OK24 and OK26 compiled central configuration.
- `TheEighteenColumnsAndNineMembers_AreTheCompleteSet` (R-D19 completeness): a column or member added later turns it red.

### Static census (local), `PayInputsLockCallSiteCensusTests` in `PayInputsLockCensusTests.cs`, kind F

- **Row added:** `CustomaryDayEndpoints.cs`, Exclusive, n = 4. The disposition is `EXCLUDED: customs re-derive quota use from W2d (TASK-15051)`, with no uppercase `REDERIVES`.
- **Totals:** 14 + 4 = **18 exclusive and 3 shared**. The class remark and the totals comment are relabelled `// S150 P-9 (REF:170):`.
- **Red before the row** (old table on `cfa87b44`): `Without a disposition: [CustomaryDayEndpoints.cs Exclusive x4 (table: 0)]`.
- **Red of the new table on `f717007d`** (the pre-TASK-15011 code, in a detached worktree): `In the table but not found: [...CustomaryDayEndpoints.cs Exclusive x4 (found 0)]`.
- It is green now.

### Docker facts (CI-pending, compile, expected green on the tip)

**`PayInputsLockCensusTests`** (kind F). On `f717007d` each request completes before it is observed waiting; the void route does not exist there and answers 404.
- `CustomaryDayCreate_WaitsFirst_HoldsNothingElse`
- `CustomaryDayWithdraw_WaitsFirst_HoldsNothingElse`
- `CustomaryDayReinstate_WaitsFirst_HoldsNothingElse`
- `CustomaryDayVoid_WaitsFirst_HoldsNothingElse`

The actor is a LocalAdmin of STY01. The custom is seeded by SQL before the lock is held.

**`CustomaryDayWorklistTests`**, on the new shared base `CustomaryDayWriteTestBase` in `Config/`:
- `CreateWithdrawReinstate_EachWriteListsMarchAndTheSettledYear_OneTriggerEach` (F):
  - Each write lists exactly two rows: March 2026 (`EXPORTED_MONTH`) and (`VACATION`, 2025) (`SETTLED_YEAR`).
  - Each write appends exactly one trigger to each row (ruling A8).
  - The trigger has kind `CUSTOMARY_DAY_CHANGE`, the write's own event id (CREATED, WITHDRAWN or REINSTATED, read from `outbox_events`), the actor, and no `storedUse` or `wouldBeUse`.
  - `EffectiveFrom` is `2026-03-11` on all three writes. For the withdrawal from 2 March, that shows the first reached day rather than the start of the stretch.
  - A STY02 employee gets no row.
- `RecurringCustom_ListsEachReachedMonthAndSettledYearOnce_FirstReachedDayOnEveryRow` (F):
  - The custom is 11 March every year, valid from 1 Jan 2025.
  - Exports are Mar 2025 and Mar 2026. Settled years are 2024 (boundary 2025-12-31) and 2025.
  - It lands four rows with one trigger each, and every row has `EffectiveFrom` 2025-03-11.
- `AgreementScopedCustom_ListsOnlyThatAgreementsEmployeesOfTheOrganisation` (F): the HK employee in STY01 is listed. An AC employee in STY01 and an HK employee in STY02 are not.
- `CustomOnTheMinistry_ReachesNoEmployeeOfItsInstitutions` (R-D22, kind R, no mutation claimed): a custom on MIN01, created by a GlobalAdmin, lists nobody in STY01.
- `WithdrawFromAfterTheDay_ReachesNoDay_ListsNothing` (N, mutation `L-8`): withdrawing from 12 Mar a custom for 11 Mar lists nothing.

**`CustomaryDayVoidTests`** (kind F):
- `VoidANotYetStartedCustom_BeyondEveryPaidMonthAndSettledYear_WritesTheFourRecordsAndNothingElse` (custom on 24 Dec 2027):
  - The void answers 200, status `VOIDED`, dates kept, version 2.
  - It writes one `VOIDED` audit row (version 1 to 2), one event with action `VOIDED`, and one projection row (`TENANT_TARGETED`, STY01, resource = the custom).
  - It writes no worklist row or event, and exactly one new `audit_projection` row.
- `VoidANotYetStartedCustom_InsideASettledYear_ListsTheSettledYear_OneTrigger` (R-D12, R-D24):
  - The custom is on 8 Jul 2026.
  - It lands exactly one row, (`VACATION`, 2025), with one trigger pointing at the void's event and `EffectiveFrom` 2026-07-08. No `EXPORTED_MONTH` row lands.
- `VoidAStartedCustom_Refused409_NothingWritten`: a custom valid from 1 Jan 2026, and one valid from today, 30 Jun. Both answer 409 `Customary day has already started`, with a snapshot of the world unchanged.
- `AVoidedCustom_NoLongerBlocksItsDay`: the same create first answers 409, then 201 after the void.
- `AVoidedCustom_IsListedWithItsStatus_AndRefusesWithdrawReinstateAndVoid_NothingWritten` (R-D23): the list shows `status` VOIDED or ACTIVE, and the three writes answer 409 `Customary day is voided`.
- `Void_SelfScope_TheLocalAdminFloorHolds_NothingWritten`:
  - 403 for another organisation's admin at STY01's address.
  - 404 at their own address.
  - 403 for the mixed role, for LocalHR (policy), and for STY99 ("Organization not found").
  - The custom stays ACTIVE.

**`CustomaryDayOnRequestTests`**:
- `OnRequestCustom_RefusedOnCreateAndUpdate` (F; the name is contract; "update" means reinstate, R-D9):
  - A create with `ON_REQUEST` answers 400 with exactly one field error, field `PaidMode`, code `NOT_SUPPORTED`, `nearestValid` null.
  - Reinstating an SQL-seeded withdrawn `ON_REQUEST` row answers the same 400.
  - Nothing is written in either arm.
- `ReinstateOfAGivenToAllRow_StillAccepted` (R): the refusal is not blanket.

## Task-local mutations

Patch files are in `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\`, named `15011-T_L-<n>.patch`. The Docker ones are also saved as `task-local-15011-T_L-<n>.at-2ceb514e.patch`.

The patches change `src` only and were never committed. The tree was reverted between runs, and the worktree is removed and pruned.

**Local, run at `1fda339a`, all in `ConfigResolutionService.cs`:**
- **L-1:** drop `FlexMinusCapHours = profile.FlexMinusCapHours,`.
  - 10 red: 8 ThisMemberNull cases, OnlyThisMember(FlexMinusCapHours) and AllNineSet.
  - Failure: `Expected: "22.5" Actual: "null"`.
- **L-2:** `FlexCapTestPeriod = profile.FlexSettlementPeriod`.
  - 12 red: 9 ThisMemberNull cases, the OnlyThisMember cases for FlexSettlementPeriod and FlexCapTestPeriod, and AllNineSet.
  - Failure: `Expected: "CAP_TEST_PERIOD_VALUE" Actual: "SETTLEMENT_PERIOD_VALUE"`.
- **L-3:** delete the Friday `Add(...)` line.
  - 10 red: 8 ThisMemberNull cases, OnlyThisMember(OfficeHours) and AllNineSet.
- **L-4:** `FlexPlusCapHours = profile.FlexPlusCapHours ?? baseConfig.FlexPlusCapHours`.
  - Exactly 1 red: `ABaseConfigurationValue_IsNotInherited_TheNineAreLocalOnly`.
  - Failure: `Expected: "null" Actual: "99.5"`.
- **L-5 (local half):** delete the void route's `AcquireExclusiveAsync` at `CustomaryDayEndpoints.cs:416`.
  - The static census reds with `Exclusive x3 (table: 4)`.

**Docker, not run, for CI-M1/M2.** The hunks are in the patch files. Expected reds:
- **L-5:** `-await PayInputsLock.AcquireExclusiveAsync(conn, tx, ct);` at the void route. Reds `CustomaryDayVoid_WaitsFirst_HoldsNothingElse`.
- **L-6:** `HrBackdateWorklistRepository.cs:2097`, delete the settled-year upsert line. Reds the row-count and `Assert.Single` assertions in the create/withdraw/reinstate fact, the recurring fact, the agreement-scoped fact and the void-in-settled-year fact.
- **L-7:** `HrBackdateWorklistRepository.cs:2058`, `eventId` replaced by `Guid.NewGuid()`. Reds the event-id assertion in the same four facts.
- **L-8:** the withdraw reach starts at `current.ValidFrom`. Reds `WithdrawFromAfterTheDay_ReachesNoDay_ListsNothing` only.
- **L-9:** `CustomaryDayRepository.cs:121`, delete `AND status = 'ACTIVE'` in `FindOverlapAsync`. Reds `AVoidedCustom_NoLongerBlocksItsDay`.
- **L-10:** `CustomaryDayEndpoints.cs:330-335`, delete the reinstate's `IsRefusedPaidMode` block. Reds arm 2 of `OnRequestCustom_RefusedOnCreateAndUpdate`. Arm 1 stays green.

### Colour table

| Mutation | Setup path | Assertion path | Unique red | Other CI-M2 mutations on the path |
|---|---|---|---|---|
| L-5 | SQL seed, then the void route up to the lock | `pg_locks` of the waiting backend | the void lock fact, plus the static census | none |
| L-6 | the four routes, `WriteForCustomaryDayChangeAsync` | worklist row counts and settled-year rows | the row-count and `Assert.Single` assertions | same function as L-7 |
| L-7 | same | trigger event id | the event-id assertion | **masked if run with L-6**, so run L-6 and L-7 in separate runs |
| L-8 | SQL seed, withdraw route | worklist empty | `WithdrawFromAfterTheDay_...` | none |
| L-9 | SQL seed, create route's overlap guard | 409, then 201 | `AVoidedCustom_NoLongerBlocksItsDay` | none |
| L-10 | SQL seed, reinstate route | 400 `NOT_SUPPORTED` | arm 2 of the contract fact | none |

None of M-16, M-19, M-25 to M-30, M-34, M-39 or M-42 touches a customs write route. M-19 sits in TASK-15013's code, which none of these facts call.

## Re-pinned values

- **Labelled `// S150 P-9 (REF:170):`, all in `PayInputsLockCensusTests.cs`:**
  - The "Exclusive, 14" comment now says 18.
  - The new `CustomaryDayEndpoints.cs` census row.
  - `Assert.Equal(14, …)` is now `18`. Shared stays 3.
  - The class remark now says 18 exclusive and 3 shared.
- Nothing in `CustomaryDaysTests.cs` or `CustomaryDaysValidationTests.cs` moved. They read single properties and counts, and the new worklist and status do not change them. I did not run them (Docker). `git grep ON_REQUEST -- tests` finds only a Unit fixture value.

## Measured

- Build: 0 errors, 146 warnings (equal to the baseline).
- Unit: 2014/2014.
- DemoSeed: 180/180.
- Regression `Category!=Docker`: 186/186 (it was 185/186 at the base).
- GOLDEN-CHECK `git diff --stat f717007d HEAD -- <goldens…>`: empty.
- `git diff --stat cfa87b44 HEAD -- src`: empty.
- Diff against TASK-15011: 7 files, +1249 / −6, tests only.

## Brief contradictions

1. The brief's gate line says Unit "1973" and Regression "(186)". The dispatch baselines (1991 and 185/186) held, so this is not substantive.
2. R-D24 says a withdrawal reaches from "the new end". The built `EffectiveFrom` is the first custom day inside that reach, not the start of the stretch. I assert the built behaviour, following R-D24 and the report's definition.
3. The spec does not say whether a custom valid from today counts as "not yet started". I pinned that it has started (R-D18: it is in force today). If the owner reads it otherwise, the second arm of `VoidAStartedCustom_Refused409_NothingWritten` changes.

## Declared deviations

- No test was renamed. All contract names are as in the brief.
- Beyond the census, I changed one existing test file: `ProfileResolutionTests.InvokeApplyProfileOverlay` went from private to internal.

## Not built / not checked

- **All 17 Docker facts are CI-pending.** None was run. The expected outcome is green on the tip. Each F fact is red on `f717007d` for the reason in its docstring.
- **Docker-world assumptions I could not run:**
  - (a) A GlobalAdmin can create a custom at `MIN01` and get 201. The report says the create does not refuse a MAO address. If it does refuse, the R-D22 fact fails at its precondition.
  - (b) The settled-year write needs only the `vacation_settlements` row, with no `entitlement_balances` row.
  - (c) The agreement code `HK` exists in `agreement_configs`.
- **No mutation for the MIN01 (R-D22) fact.** It would need a rewritten coverage query.
- **Not pinned, by design (R-D24):** missing rows where customs precedence or the employment window would exclude an employee.
- **Not built:** `FROM_TIME` office-hours validation and the quota recount (TASK-15051).
- PIN-1 byte-identical is CI-W1's.

## Found, not fixed

Nothing new in `src`. The two stale event remarks (`CustomaryDayChanged.cs:4-5` and the `BackdateWorklistRowCreated.cs` trigger lists) are already in the TASK-15011 report.

## Shortcuts taken

None.

## Gate results

- Build: 0 errors, 146 warnings.
- Unit: 2014/2014.
- DemoSeed: 180/180.
- Regression `Category!=Docker`: 186/186, static census included.
- GOLDEN-CHECK: empty.
- `src` diff against `cfa87b44`: empty.
- `dotnet build-server shutdown` was run after the last build.
- The mutation worktree is removed and pruned.

Files:
- New tests:
  - `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a6a5f907d06885baa\tests\StatsTid.Tests.Unit\Config\ProfileOverlayLocalSettingsTests.cs`
  - `...\tests\StatsTid.Tests.Regression\Config\CustomaryDayWriteTestBase.cs`
  - `...\tests\StatsTid.Tests.Regression\Config\CustomaryDayVoidTests.cs`
  - `...\tests\StatsTid.Tests.Regression\Config\CustomaryDayOnRequestTests.cs`
  - `...\tests\StatsTid.Tests.Regression\Worklist\CustomaryDayWorklistTests.cs`
- Edited tests:
  - `...\tests\StatsTid.Tests.Regression\Concurrency\PayInputsLockCensusTests.cs`
  - `...\tests\StatsTid.Tests.Unit\Config\ProfileResolutionTests.cs`
- Report copy: `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15011-T-report.md`. It is a condensed version; this message is the full text.