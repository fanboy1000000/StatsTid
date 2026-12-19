*Saved verbatim by the Orchestrator on 2026-12-03, from the `test-qa` agent's final message.*

TASK-15041-T-REPORT

**In plain words.** TASK-15041 removed the flex caps nobody agreed. This pass proves the removal is clean and finds the tests it left hollow.
- The migrator now drops an old cap key by name and counts it, with no error.
- `PAY_1_1` saves; `PAYOUT` is refused; a daily credit cap below 7.40 h is refused.
- Old stored role-override payloads still read, and are never written back with a retired member.
- G1 and G4 are re-captured.

Two findings go beyond the brief:
- TASK-15041's compile-only edits left tests that no longer test what they say. Some had no assertion left; others silently ignored a parameter and would have failed in CI.
- I could run the Docker facts that matter. A throwaway PostgreSQL 16 cluster stood in for the container, with the real Backend host over the full `init.sql`. They are still marked CI-pending in the table below.

Branch `worktree-agent-ac4964b675bc19f51`, tip **`b5cd3e18`**: `2a7f19f9` is the pass, `b5cd3e18` only moves comments and two test names. Nothing is merged or pushed.

## First action
- HEAD was `7fe6e3cd` with a clean tree. The log read `7fe6e3cd`, `b6cfd675`, `42b88626`.

## Gate, on `b5cd3e18`
- **Build:** `--no-incremental -m:2`, 0 errors, **145** warnings.
- **Unit:** 2226 passed, 0 failed. The base was 2222 run with 4 golden reds.
  - Net +4: `ValueRuleRows` loses 4 rows to the retired member and gains 11 (floor 7, vocabulary 4); `LegacyNumericField_OutOfRange_400` loses 2; one hollow Sprint14 fact is retired.
  - The brief's 10 reds are now 0: G1 ×2 and G4 ×2 are re-captured, and `LocalProfileValidationTests` ×6 are re-pinned or retired.
- **DemoSeed:** 202 of 202.
- **Regression `Category!=Docker`:** 219 of 219. The static lock census still asserts 21 exclusive and 3 shared; my diff touches no lock.
- **GOLDEN-CHECK:** lists only `G1-events.golden` (14 lines changed) and `G4-planinputs.golden` (4 lines changed).
- **`git diff --stat 7fe6e3cd HEAD -- src tools docker frontend`:** empty.

## G1 and G4 diffs
Method: I deleted the output-directory data file, ran the facts, and copied `golden-capture/*` unedited. A key-set diff of every changed line follows.
- **G1, full lines (G1-R holds):**

  | Event | Keys removed |
  |---|---|
  | `RoleConfigOverrideCreated` | `maxFlexBalance`, `normPeriodWeeks` |
  | `RoleConfigOverrideUpdated` | `maxFlexBalance`, `normPeriodWeeks` |
  | `RoleConfigOverrideSuperseded` | `maxFlexBalance`, `normPeriodWeeks` |
  | `SegmentManifestCreated` | `planInputs.configRuns[].config.maxFlexBalance` |

  - Nothing was added. `RoleConfigOverrideSoftDeleted` did not move.
- **G1, `#nulls` flips:** the three `#nulls` lines (Created, Updated, Superseded) each lose `merarbejdeCompensationRight`. `SegmentManifestCreated#nulls` did not move.
- **G1, shifted sample values:** `GoldenInstanceFactory` fills members from a running counter, so removing two members shifts the sample values on the named lines. Examples: `overrideId` 00000014 to 00000012, `weeklyNormHours`, `okVersion`, `occurredAt`.
  - I read this as the factory alternation, not a shape change. I list it because it shows up in the diff.
- **G4:** lines `1.serialize` and `2.reserialize` each lose `configRuns[].config.maxFlexBalance`. Nothing else.

## Facts

**Added (all Docker-gated; each was also run against the local PostgreSQL 16 cluster and passed)**
- **`RetiredFlexCapKey_IsDroppedByNameAndCounted_AlongsideALiveKey`**, kind N/F. Source: R-D53 Ruling 4.
  - Group {`MaxFlexBalance` 100, `WeeklyNormHours` 37} gives one profile row with norm 37.
  - Counters: `RowsMigrated` 1, `RowsDroppedInformational` 1, `RowsDroppedUnknown` 0, `RowsDroppedDuplicates` 0.
  - The audit row is `DROPPED_INFORMATIONAL` with `previous_value` 100.
- **`RetiredFlexCapKey_AsTheOnlyKey_CreatesNoProfileRow`**, kind N/F.
  - Rows 80 (2024-01-01) and 100 (2025-06-01), no live key: `ProfilesCreated` 0, `RowsMigrated` 0, `RowsDroppedInformational` 2, `RowsDroppedDuplicates` 0, `RowsDroppedUnknown` 0.
  - Two `DROPPED_INFORMATIONAL` audit rows with previous values 80 and 100, and no profile row.
- **`FlexAboveCapAction_Pay11_IsAccepted_StoredAndReadBack`** and theory case 19, `PAY_1_1`, in `LocalProfileNewColumnsTests`. A save returns 200, and the PUT body, a GET and the column all read `PAY_1_1`.
- **`FlexAboveCapAction_Payout_IsRefused_UnknownValue`**. A save with `PAYOUT` returns 400 with exactly `FlexAboveCapAction` / `UNKNOWN_VALUE`, a null `nearestValid`, and no row stored.
- **`ValueTheTableCannotHold_400` row C4G4** (Regression twin). `flexDailyCreditCapHours` 7.39 returns 400 `BELOW_FULL_DAY_NORM`.

**Added or changed (Unit, local)**
- **`RoleConfigOverrideRetiredMemberTests`**, kind R. The three payloads already held `maxFlexBalance`, `normPeriodWeeks` and `flexCarryoverMax`. I added the converse pin: the re-serialised event names none of the three, with `weeklyNormHours` as the control so the check cannot pass vacuously.
  - The docstring says which members are retired, and since when. TASK-15041 deleted six assertions here, two per event type, because the members are gone.
  - The method name is unchanged.
- **`ValueRules_ExactErrorList`** gains 11 rows. The member order and codes are literals from R-D54, R-D59 and DV-12.
  - 7.39 and 0 give `BELOW_FULL_DAY_NORM`.
  - 7.40, 13 and null give an accepted profile.
  - 7.399 gives only `TOO_MANY_DECIMALS`, and -7.39 gives only `MUST_NOT_BE_NEGATIVE`.
  - `FORFEIT` and `PAY_1_1` are accepted; `PAYOUT` and `pay_1_1` give `UNKNOWN_VALUE`.
- **Retired with the member:** the 4 `MaxFlexBalance` rows in `ValueRuleRows` and the 2 in `LegacyNumericField_OutOfRange_400`. The Docker twin's C4F3 and C4F5 are retired too. The range guarantee stays on `MaxOvertimeHoursPerPeriod`.

**Edited under the contract**
- `ProfileMigrationTests`, labelled `// S150 TASK-15041 (RQ-j):`:
  - the collision fact now uses `WeeklyNormHours` 35 then 37;
  - the expired-row, eligibility-window and stamp facts, and the profile read, no longer use the cap;
  - the happy path now expects 3 migrated rows, not 4.
- `ProfileTestSchema`: the `max_flex_balance` column is gone, and the CHECK reads `IN ('FORFEIT', 'PAY_1_1')`, copied from `init.sql`.

## Hollow tests TASK-15041 left, now repaired
These were the "defect met on the way". Each looked fine and could not fail.
- **`ProfileNoOpShortCircuitTests`:** `NewProfile` kept a `maxFlexBalance` parameter that was now ignored. `NoOp_NullableFieldFlippedToNull_PerformsUpdate` would have turned red in CI. Re-pinned to `MaxOvertimeHoursPerPeriod` 50 → null.
- **`Sprint11Tests`:** three facts (`…DepartmentHead_…`, `…WithNullPosition_…`, `…WithUnknownPosition_…`) had no assertion left. Re-pinned: department head 4 weeks, null and unknown position 1 week with norm 37.
  - The first fact is renamed `…_DepartmentHead_NormPeriodWeeks4`.
  - A fourth fact lost its only override assertion and now asserts the 4-week period.
- **`Sprint14PositionOverrideTests`:**
  - `ApplyOverride_WithMaxFlexBalance_ChangesConfigMaxFlexBalance` was an empty override, renamed `ApplyOverride_EmptyOverride_LeavesEveryFieldUnchanged`.
  - `ApplyOverride_WithNullMaxFlexBalance_LeavesConfigMaxFlexBalanceUnchanged` duplicated another fact and is retired (the −1 in the Unit count).
- **`ProfileResolutionTests`:** two facts set only the retired member, so they proved nothing. Re-pinned to `MaxOvertimeHoursPerPeriod` 100.
- **Raw SQL and DDL copies:** `TxContractTests` and `ForcedRollbackHarness` kept `max_flex_balance DECIMAL NOT NULL` in their `agreement_configs` copy, so every real insert would have failed. Fixed, along with the other raw SQL that named a dropped column.
- **Request bodies:** unknown JSON members are ignored, so facts that sent `maxFlexBalance` only were silently sending nothing.
  - These write real changes via other fields. Where a fact needs a non-Monday edit it varies `normPeriodWeeks` (4 to 8).
  - Seven-plus helpers changed:
    - `PayInputsLock*` now use `maxOvertimeHoursPerPeriod` for the profile body and `normPeriodWeeks` 8 for overrides, plus a draft description.
    - `OverrideBody` lost its first parameter.
    - `ConfigBody` and `NewConfig` lost the parameter.
    - `PositionOverrideAtomicHttpTests`, `PositionOverridePreconditionHttpTests` and `TxContractTests` now mutate `norm_period_weeks` 4 → 8.
    - The profile PUTs in `ConfigPublishHandOffTests` and `S119ProfileSpecRuntimeTests` use `maxOvertimeHoursPerPeriod`.
- **`SEC033AdminConfigValidationTests`:**
  - `PositionOverride_NegativeMaxFlexBalance_Returns400` is renamed `PositionOverride_NegativeWeeklyNormHours_Returns400` and now asserts the `WeeklyNormHours` 400.
  - `PositionOverride_FullyValid_NoUpperCeiling_Succeeds` is renamed `PositionOverride_FullyValid_Succeeds`. It now uses `normPeriodWeeks` 12 as the positive control; its upper-ceiling premise belonged to the removed cap.
- **Spec-runtime key sets** (tied to the REGEN):
  - `S118AgreementConfig…` 48 → 47 members.
  - `S118PositionOverride…` 14 → 13 members. `Create_Post201Exact_RulingOnePin_Always14MemberFullEntity` is renamed `…Always13MemberFullEntity`.
  - `S119Config…` constraints 12 → 11 and effective config 13 → 12.
  - `S119Profile…` 31 → 30 members.
- **Renames:** `CentralMaxFlexBalance_IsNotRead_ClosesUnclamped` → `NoCentralCap_ClosesUnclamped`; `TheCentralMaxFlexBalance_IsNotRead_ClosesUnclamped_NoPayout` → `NoCentralCap_ClosesUnclamped_NoPayout`. The docstring premises in `FlexBalanceRuleTests`, `FlexCapTests` and `FlexCases` are rewritten to match.

## Census
`git grep -n -i -E "max_?flex_?balance" -- tests`:
- **At the base (`7fe6e3cd`):** 193 lines in 63 files. The brief's 87/269 and 91/281 were earlier counts (see Brief contradictions).
- **After my edits:** **62 lines in 35 files.**

Classification of the remaining 35 files:
- **(c) Generated:** G1 and G4 have no hit now.
- **TASK-15045's, untouched:** `DemoSeed/ConfigStageSeedingTests.cs:28` and `DemoSeed/Golden/golden-legacy-smoke.sql:137`.
- **(b) Frozen, report only:** the two PreWaveOne fixtures hold `maxFlexBalance` once each, in `PreWaveOne-PlanInputs-payroll.json` and `PreWaveOne-SegmentManifestCreated-event.json` (line 1, a single-line file). Not on the allow-list; R-D52 Q7 is meant to add them.
- **(b) Allow-listed, all four still name the term:**

  | File | Hits | Why it still names the term |
  |---|---|---|
  | `RoleConfigOverrideRetiredMemberTests` | 6 | 3 payload keys and 3 docstring mentions |
  | `ProfileMigrationTests` | 9 | the legacy key is its subject |
  | `LegacyProfileSchema` | 1 | the legacy schema is its subject |
  | `EndExclusiveMigrationTests` | 1 | the legacy schema is its subject |
- **(b) Unchanged, arbitrary free-text key:** `Sprint6SecurityTests` (3) and `Sprint7ApprovalTests` (2) use it as a config-key string in event round-trips, which is not the retired member.
- **(b) Three history comments from TASK-15031-T, not mine to rewrite:** `RegressionTests.cs:411`, `PositionOverrideDeactivationPayrollTests.cs:19`, `WeeklyTimelineCoreTests.cs:663`.
  - A RETIRE-CHECK prints them. Allow-list them or rewrite them; your call.
- **(a) Everything else:** every edit this pass made, with the term kept out of non-allow-listed files. The labels say "the retired flex cap".

The four rewritten comment mentions are in `S118AgreementConfigSpecRuntimeTests`, `S118PositionOverrideSpecRuntimeTests`, `S119ConfigSpecRuntimeTests` and `S119ProfileSpecRuntimeTests`. The rewritten per-file label comments are in 24 other files; the new facts and the allow-listed files above are unchanged in this respect.

## R-D48: the 14 Facts
All 14 names exist at my base, unchanged, none renamed. The engine stopped reading the cap in W2b, so no asserted figure moves.
- **13 facts unchanged:** none of their files names a flex column or SQL-seeds a profile or config.
  - `WeeklyPayrollTests`: 7 facts.
  - `SplitMonthPayrollTests`: 4 facts.
  - `SplitMonthHostTests`: 1 fact.
  - `PayrollHostRealEngineTests`: 1 fact.
- **One edited:** `TransferPayrollNormTests.PureTransferSplit_JuneLineTotalsEqualWithAndWithoutTheTransfer`. Its `SeedLocalProfileAsync` wrote `max_flex_balance` by SQL; it now omits it, and no figure changes.

## Mutations
Local mutations ran in a detached worktree at `2a7f19f9`: `git checkout -- .` between runs, no revert of the implementation, removed after. The later commit changes only comments and names. The Docker probe mutations ran at `b5cd3e18`.

**Unit (local, reds quoted)**
| Id | Change | Red facts | Assertion failure |
|---|---|---|---|
| 15041-T/L-1 | floor check made unreachable (`&& false`) | `ValueRules_ExactErrorList`: "7.39 (below the floor)" and "0 (below the floor)" | `Assert.Equal() Failure: Values differ / Expected: False / Actual: True` (the profile is accepted) |
| 15041-T/L-2 | `PAY_1_1` dropped from the vocabulary | `ValueRules_ExactErrorList`: "FlexAboveCapAction PAY_1_1" | `Expected: True / Actual: False` (valid expected, refused) |
| 15041-T/L-3 | floor test `<` made `<=` | `ValueRules_ExactErrorList`: "7.40 (the floor itself)" | `Expected: True / Actual: False` |
| 15041-T/L-4 | floor ignores whether the number passed its own checks | the existing "negative" row plus "7.399" and "-7.39" | `Expected: [("FlexDailyCreditCapHours","MUST_NOT_BE_NEGATIVE")] / Actual: [… , ("FlexDailyCreditCapHours","BELOW_FULL_DAY_NORM")]` |
| 15041-T/L-5 | `MaxFlexBalance` re-added to `RoleConfigOverrideCreated` | `RoleConfigOverrideRetiredMemberTests` (Created row) | `Assert.DoesNotContain() Failure: Filter matched … "weeklyNormHours", "maxFlexBalance", "eventId" …` |

**M-30 (CI-M2), proven locally against PostgreSQL 16**
- **Mutation:** delete the migrator's named recognition (`|| string.Equals(configKey, RetiredFlexCapKey, …)`), so the cap row falls to the unknown-key branch.
- **Run:** on a probe copy of `ProfileMigrationTests`, with the harness swapped for the local cluster.
- **Clean tip:** all 9 facts pass.
- **Under M-30:** exactly the two new facts go red; the other 7 stay green.
  - `RetiredFlexCapKey_IsDroppedByNameAndCounted_AlongsideALiveKey`: `Expected: 1 / Actual: 0` on `RowsDroppedInformational`.
  - `RetiredFlexCapKey_AsTheOnlyKey_CreatesNoProfileRow`: `Expected: 2 / Actual: 0` on `RowsDroppedInformational`.
  - **R-D53's** `RowsDroppedUnknown` = 1 follows in the same run, but those two assertions come first.
- **Unique red (R9):** only those two facts name the key, so no other mutation in CI-M2 reds them.

**The host-based PAY_1_1 and floor facts (probe copies, local PostgreSQL 16, full `init.sql`)**
- L-2: case 19 and `Pay11_IsAccepted…` go red with `400 {"error":"Profile validation failed","fields":[{"field":"FlexAboveCapAction","code":"UNKNOWN_VALUE",…}]}`. `Payout_IsRefused…` stays green, as designed.
- L-1: `C4G4` goes red with `C4G4: expected 400, got 200`.
- Clean run: all of `LocalProfileNewColumns` and `LocalProfileValidation` pass, including the new facts. I ran these locally; the Docker versions are still CI-pending.
- The probe copies, cluster and worktree were removed. They are not in the commit.

## Docker facts for CI-W2
The R-D53 window is open on master. A fact that exports a tracked month can fail on `payroll_export_records_balances_paired`. That is the window, not a pin to re-pin. Any fact below that exports and fails that way: list it with that cause.

| Fact(s), by class | What I did | Status |
|---|---|---|
| `ProfileMigrationTests`: `RetiredFlexCapKey_IsDroppedByNameAndCounted_AlongsideALiveKey`, `RetiredFlexCapKey_AsTheOnlyKey_CreatesNoProfileRow` | added | CI-pending; locally green and M-30 red |
| `ProfileMigrationTests`: `MultiRowPerKeyCollision_…`, `ExpiredButActiveRow_…`, `OneRowPerOverridableKey_HappyPath`, `EligibilityWindow_…`, `OneRun_StampsEvery…` | re-pinned | CI-pending; locally green |
| `LocalProfileNewColumnsTests`: `FlexAboveCapAction_Pay11_…`, `FlexAboveCapAction_Payout_…`, theory case 19 | added | CI-pending; locally green |
| `LocalProfileNewColumnsTests`: `SameDaySave_NewSettingsSetAndUnchanged_IsStillNoOp`, the `Settable` list, the 18 theory cases | re-pinned (21 settable members) | CI-pending; locally green |
| `LocalProfileValidationTests` (Regression): C4G4 row added; C4F3 and C4F5 retired; `AllSettableNullSql` now 21 columns | edited | CI-pending; locally green |
| `S118AgreementConfig`, `S118PositionOverride`, `S119Config`, `S119Profile`, `S121EntitlementWrite` spec-runtime facts | re-pinned (member sets, bodies, one renamed fact) | CI-pending; red until the REGEN regenerates `docs/api/openapi.json` (cause: REGEN, not the pin) |
| `SEC033AdminConfigValidationTests`, `SEC032…`, `SEC034…` | re-pinned; SEC033 has two renames | CI-pending |
| `PositionOverrideAtomicHttpTests`, `PositionOverridePreconditionHttpTests`, `TxContractTests` (`PositionOverrideRepo_UpdateAsync_RollsBackWithCallerTx`), `ForcedRollbackHarness`, `PositionOverrideConcurrencyTests` | edited (norm period 4 → 8 or DDL or SQL) | CI-pending |
| `PayInputsLockCensusTests`, `PayInputsLockRaceTests` | re-pinned bodies and SQL | CI-pending; the export-first facts may meet the R-D53 window |
| `ConfigDateValidationTests` (shared helper and arms), `PositionOverrideOccupiedKeyTests`, `PositionOverrideVersionReadTests`, `RestCheckDatedConfigTests`, `ConfigPublishHandOffTests` | re-pinned | CI-pending |
| `ProfileNoOpShortCircuitTests`, `ProfileSupersessionTests`, `ProfileUniquenessTests`, `S122CompensationVocabularyTests`, `TeamoversigtLocalLayerMidMonthTests`, `TeamoversigtNormSourcesTests`, `QuotaUseRederivationTests`, `QuotaUseWriterTestBase` | SQL or body edits | CI-pending |
| `DatedLocalProfilePayrollTests`, `LocalProfileActivationKeyTests`, `Qual284PayrollFixture` users, `TransferPayrollBoundaryTests`, `TransferPayrollNormTests`, `ProfileBoundaryHydrationTests`, `PositionOverrideDeactivationPayrollTests` | SQL edits (the last: only a body argument) | CI-pending; the payroll ones may meet the R-D53 window |

**Left red:** none by my choice.

## Brief contradictions
- The brief's counts of 87 files / 269 lines and 91 / 281 are the earlier counts. At TASK-15041's tip, `tests` holds 63 files / 193 lines.
- **R-D54's "one fixed, value-free sentence"** is built as the code `BELOW_FULL_DAY_NORM`; the Danish text is TASK-15042's. Accepted by R-D59, so not a new contradiction.
- The brief's item 4 places the refusal in `LocalProfileNewColumnsTests`; I put the `PAYOUT` refusal there too. The 7.39 floor refusal went into the Regression twin `LocalProfileValidationTests`, next to the same-shape rows, not into `LocalProfileNewColumnsTests`.

## Declared deviations
- **Renamed tests (old → new):**
  - `CentralMaxFlexBalance_IsNotRead_ClosesUnclamped` → `NoCentralCap_ClosesUnclamped`
  - `TheCentralMaxFlexBalance_IsNotRead_ClosesUnclamped_NoPayout` → `NoCentralCap_ClosesUnclamped_NoPayout`
  - `CentralAgreementConfigs_GetConfig_WithPosition_DepartmentHead_MaxFlex200` → `…_DepartmentHead_NormPeriodWeeks4`
  - `ApplyOverride_WithMaxFlexBalance_ChangesConfigMaxFlexBalance` → `ApplyOverride_EmptyOverride_LeavesEveryFieldUnchanged`
  - `PositionOverride_NegativeMaxFlexBalance_Returns400` → `PositionOverride_NegativeWeeklyNormHours_Returns400`
  - `PositionOverride_FullyValid_NoUpperCeiling_Succeeds` → `PositionOverride_FullyValid_Succeeds`
  - `Create_Post201Exact_RulingOnePin_Always14MemberFullEntity` → `…Always13MemberFullEntity`
- **Retired:** `ApplyOverride_WithNullMaxFlexBalance_LeavesConfigMaxFlexBalanceUnchanged` (a duplicate of `…WithNormPeriodWeeks4…`).
- **Two Docker mutation facts moved by R-D53's ruling:**
  - I wrote no exit fact and no `FlexBalanceRule` mutation (R-D53 Ruling 5).
  - For the migrator, I used M-30 itself. R-D53's alternative was a task-local mutation, so there is no extra `15041-T/L` for it.
- **Position-override facts now vary `normPeriodWeeks`.** That field is retired by TASK-15072 in W3. Those facts need re-pointing then (`PositionOverrideAtomicHttpTests`, `PositionOverridePreconditionHttpTests`, `TxContractTests`, `PayInputsLockCensusTests`, `ConfigDateValidationTests` arm 4, `PositionOverrideVersionReadTests`).

## Not built / not checked
- Every Docker fact above is CI-pending. My local PostgreSQL probe proves the logic, not the container run.
- The brief's R-5a-69 exit fact is removed by R-D53 Ruling 5; nothing was written.
- No facts for `FlexBalanceRule` or an end-to-end export.

## Found, not fixed
- **Allow-list gap:** three TASK-15031-T history comments in `RegressionTests.cs:411`, `PositionOverrideDeactivationPayrollTests.cs:19` and `WeeklyTimelineCoreTests.cs:663` name the retired member. The Orchestrator decides allow-list or rewrite.
- **Stale 15031-T comments:** `SplitMonthPayrollTests.cs:286` and `:326-330` still speak of "the HK cap 100" and "Cap200Applies". They are history text from TASK-15031-T and should be reworded.
- Both of TASK-15041's own Found-not-fixed items stand (`LocalAgreementProfileMigrator.cs:407-424` and `FlexBalanceRule.cs:56`, `:320-321`), and are not mine.
- `PositionOverrideValidatorTests.cs:5-11` ("200h is a real seeded flex value") was on the starting list, and I have not touched it. Check that file: it still cites 200 h.

## Shortcuts taken
None.

## Gate results
- **Build:** 0 errors, 145 warnings.
- **Tests:** Unit 2226/0, DemoSeed 202/0, Regression `Category!=Docker` 219/0, lock census 21/3.
- **Diffs:** GOLDEN-CHECK lists only G1 and G4; `git diff --stat 7fe6e3cd HEAD -- src tools docker frontend` is empty.
- **Mutations:** L-1 to L-5 and M-30 are all red on their named facts (M-30 and the host-based facts via the local PostgreSQL 16 probe).
- **Local PostgreSQL:** cluster on port 55477 stopped and deleted.
- **Commits:** `2a7f19f9` and `b5cd3e18`, both ending with `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`.
