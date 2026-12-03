*Saved verbatim by the Orchestrator on 2026-12-03, from the `backend-infrastructure` agent's final message.*

TASK-15041-REPORT

**In plain words.** StatsTid carried three flex caps that no agreement sets: a central one per agreement (HK 100 h, PROSA 120 h, AC 150 h), one per position override, and an old one on the institution's profile. Since W2b nothing reads them, so an admin could change them and nothing would happen. They are now gone from the model, the compiled configs, the database and its seeds, the repositories, the API and both validators. The role override lost its two retired members (the cap and the norm period in weeks) the same way.

The old one-time migrator now recognises the legacy cap key by a name it holds itself. It drops each such row and counts it as informational, never as an error. An institution can now save "pay 1:1 above the cap" (`PAY_1_1`). A daily credit cap below 7.40 h is refused.

What's given up: an old legacy cap value is not carried into the new plus-cap column (reseed, don't migrate). The branch is committed as `7fe6e3cd`, with 10 Unit facts red for TASK-15041-T.

## First action
- **HEAD:** the worktree started at `5b557e1e` (S149 C-5), behind local master. Fast-forwarded to `b6cfd675` (after `42b88626`).
- **Engine check:** `git grep -n -i -E "max_?flex_?balance" -- src/RuleEngine` printed nothing (exit 1).
- **Starting census:** 24 files and 106 lines, exactly as the brief said.

## What changed (line numbers at `b6cfd675`)
The 24 authorized `src` files, `init.sql` and 41 test files; nothing else.

**SharedKernel**
- `Models/AgreementRuleConfig.cs:22`: member removed.
- `Models/AgreementConfigEntity.cs:16-18`, `:107`.
- `Models/PositionOverrideConfigEntity.cs:10`, `:43`.
- `Models/LocalAgreementProfile.cs`:
  - `:10-11`, `:24`, `:26`: member and counts.
  - `:30-32`: the false "no calculation reads them yet" rewritten.
  - `:83-85`, `:90`: map entry removed, remark extended.
  - `:151-152`: the alignment remark now says 2 fields.
- `Models/RoleConfigOverride.cs`: `:7-8`, `:29`, `:62-64`, `:75-76`, `:95-96`. Both retired members leave the record and `RoleConfigOverrideFields`; counts go from 10 to 8.
- The three events (`RoleConfigOverrideCreated.cs:11-12`, `:33-34`; `-Superseded.cs:8-9`, `:30-31`; `-Updated.cs:8-9`, `:27-28`) lose both members. The types and registrations stay. The remark now says three members are retired and stored payloads still deserialise (DEP-003).
- `Config/CentralAgreementConfigs.cs`: the ten values (`:26` … `:262`).
- `Config/PositionOverrideConfigs.cs`: `:18`, `:25`, `:28`, `:33`, `:63-64`, `:80`.

**Infrastructure**
- `AgreementConfigRepository.cs`: `:196`, `:213`, `:370`, `:829`, `:886`.
- `ConfigResolutionService.cs`: `:238` (now "three overrides"); `:243-244` rewritten to say what the engine reads; `:249`, `:268`, `:279-285`, `:308` removed.
- `LocalAgreementProfileMigrator.cs`: `:27-28`, new constant, `:317`, `:397`, `:567`, `:573`, `:583`, `:750-754`.
- `LocalAgreementProfileRepository.cs`: `:445-447`, `:463`, `:587`, `:602`, `:654`, `:706`, `:757-759`.
- `PositionOverrideRepository.cs`: `:102`, `:183`, `:187`, `:252`, `:343`, `:357`, `:682`, `:739`, `:741`, `:746`, `:838`.
- `RoleConfigOverrideRepository.cs`: `:541-542`, `:551-552`, `:579` ("8 mutable fields"), `:598-599`, `:654-655`, `:701-706`.

**Backend**
- `Contracts/AgreementConfigResponses.cs`: `:23` (48-member becomes 47-member), `:43-44`, `:116-117`.
- `Contracts/ConfigResponses.cs`: `:14`, `:28` (12 becomes 11), `:37`, `:48` (13 becomes 12), `:51`, `:59`, `:107`, `:115`.
- `Contracts/PositionOverrideResponses.cs:33`.
- `Endpoints/AgreementConfigEndpoints.cs`: `:217`, `:844-845`, `:916-917`, `:1011-1012`, `:1062`, `:1108`, `:1124`, `:1201-1203`.
- `Endpoints/ConfigEndpoints.cs`: `:39`, `:94`, `:185`, `:544`, `:696`, `:711`, `:774`, `:820`, `:830`.
- `Endpoints/PositionOverrideEndpoints.cs`: `:114`, `:132`, `:183`, `:286`, `:344`, `:393`, `:816`, `:831`, `:838`, `:908`, `:920`.
- `Validation/PositionOverrideValidator.cs`: now `ValidateRanges(decimal? weeklyNormHours, int? normPeriodWeeks)`; its remark changed at `:12-14` and `:21`.
- `Validators/ProfileAlignmentValidator.cs`: see the next two sections.

**init.sql** (applies cleanly; no drop statement, no runbook row)
- `:825`: the ruling's wording.
- Columns removed: `:861`, `:1465`, `:1667`, `:1706`, `:2650-2651`.
- The ten agreement seeds: column and value removed (each removed value was checked to be that agreement's old cap).
- `:1275`: the legacy `MaxFlexBalance` row deleted; its remark at `:1272-1273` rewritten.
- `:1731-1735`, `:1740-1741`: position-override seeds.

## The migrator as built (R-D53 ruling 4)
- **Where the name lives:** `private const string RetiredFlexCapKey = "MaxFlexBalance";` (`LocalAgreementProfileMigrator.cs:118`). This is the only remaining `src` hit. The key is gone from `LegacyKeyToColumn` and is not added to `LegacyInformationalKeys`.
- **How a row is handled:** the existing informational branch now also matches the name (`:330-331`). Every row of the key gets one `local_configuration_audit` row: action `DROPPED_INFORMATIONAL`, `previous_value` = the row's value, `new_value` = null. It is counted in `RowsDroppedInformational`. No row is ever `DROPPED_DUPLICATE_AT_MIGRATION`. Assertion 2's total stays consistent.
- **A group whose only key was the cap:** it buffers no column, so the existing `profileColumns.Count > 0` guard creates no profile row. Assertion 4 (`:407-416`) no longer names the column.
- **The three reworded remarks:**
  - `init.sql:825`: "legacy row whose key has no place in the profile model: notes-only, or a key retired since";
  - the class remark at `:27-30`;
  - `RowsDroppedInformational` at `:764-766`.
  - I also corrected `RowsDroppedUnknown`'s remark, since it said "outside both".

## `PAY_1_1` and the daily-cap floor
- **Writer:** `ConfigResponses.cs:112` reads `[property: AllowedValues("FORFEIT", "PAY_1_1")]`; the authority remark at `:14` reads `flex_above_cap_action {FORFEIT, PAY_1_1}`.
- **Validator:** `ProfileAlignmentValidator.cs:104` calls `CheckVocabulary(…, "FORFEIT", "PAY_1_1")`, compared ordinally. Any other value still gets `FlexAboveCapAction:UNKNOWN_VALUE`. `PAY_1_1` with no plus cap is not refused.
- **Floor (R-D54):**
  - The constant is `FullTimeDayNormHours = 7.40m` (`:34`).
  - At `:98-103`: once `CheckNumber` passes (it now returns `bool`), a value below 7.40 adds field `FlexDailyCreditCapHours` with code `BELOW_FULL_DAY_NORM`, with no `nearestValid`.
  - Null is allowed. A negative or three-decimal value keeps its single existing error.
  - The 400 body shape is unchanged.

## Deleted test lines (all compile-only; line numbers at `b6cfd675`)
**Regression**
- `Concurrency/AgreementConfigConcurrencyTests.cs:335`
- `Concurrency/AuditVersionTransitionTests.cs:329`, `:377`
- `Concurrency/PositionOverrideConcurrencyTests.cs:240`, `:367`, plus a token removal on `:275` and `:292`
- `Config/ConfigDateValidationTests.cs:200`
- `Config/EntitlementConfigFullDayOnlyAdminTests.cs:448`
- `Config/PositionOverrideVersionReadTests.cs:77`, `:80`, `:109`, `:145`
- `Config/ProfileNoOpShortCircuitTests.cs:211`
- `Config/S122CompensationVocabularyTests.cs:169`, `:176`, `:195`, `:210`
- `Config/SameDayTieBreakTests.cs:101`, `:166`
- `Contracts/S122CompensationCloneContractTests.cs:131`
- `Infrastructure/TxContractTests.cs:1331`, `:1379`
- `RegressionTests.cs:548`
- `Segmentation/DatedConfigBoundaryTests.cs:266`, `:326`
- `Segmentation/FrozenConfigReplayTests.cs:353`

**Unit**
- `AgreementConfigTests.cs:15`, `:25`, `:36`
- `Config/PositionOverrideMergeCompletenessTests.cs:22`, `:89`, `:124`
- `Config/ProfileOverlayLocalSettingsTests.cs:77`, `:277`, `:332`, `:386`, `:395`
- `Config/ProfileResolutionTests.cs:37`, `:60`, `:83`, `:103`, `:113`, `:128`
- `Events/RoleConfigOverrideRetiredMemberTests.cs:139`, `:140`, `:155`, `:156`, `:174`, `:175`
- `Normalization/MidnightCrossingNormalizerTests.cs:253`
- `NormCheckRuleTests.cs:35`
- `OnCallDutyRuleTests.cs:24`
- `Rules/AcademicDayParityTests.cs:130`
- `Rules/CallInWorkRuleTests.cs:29`
- `Rules/ComputeMonthNormMemoBoundTests.cs:112`
- `Rules/ComputeMonthNormNoRecordDayTests.cs:110`
- `Rules/FlexCapTests.cs:173`
- `Rules/RestParityTableTests.cs:209`
- `Rules/RestPeriodNotCheckedTests.cs:58`
- `Rules/RestPeriodRuleIntervalTests.cs:37`
- `Rules/RestPeriodRuleMidnightRestTests.cs:33`
- `Rules/RestPeriodRuleTests.cs:38`
- `Rules/TransactionalDerivationTests.cs:145`
- `Rules/TravelTimeRuleTests.cs:28`
- `Segmentation/PlanInputsStageOneMembersTests.cs:79`
- `Sprint11Tests.cs:65`, `:159`, `:169`, `:176`, `:183`, `:710`
- `Sprint12AgreementConfigTests.cs:25`, `:71`, `:173`, `:214`, `:255`
- `Sprint14PositionOverrideTests.cs:19`, `:31`, `:52`, `:57`, `:72`, `:78`, `:96`, `:108`, `:119`
- `Sprint17OvertimeGovernanceTests.cs:58`
- `Validation/NormPeriodWeeksConstantTests.cs:32`

**`Validation/PositionOverrideValidatorTests.cs`** (the S148 precedent `7b694f69`)
- Every `ValidateRanges` call lost its third argument.
- Three methods that tested only the removed parameter were deleted, with their section header: `NegativeMaxFlexBalance_IsRejected`, `ZeroFlexValues_AreAllowed`, `LargeFlexValue_IsAllowed_NoUpperCeiling`.

No golden file and no PreWaveOne JSON was touched.

## Censuses
**The cap**, `git grep -i -E "max_?flex_?balance" -- src docker tools frontend/src tests`:
- **(a) mine:** done. `src` and `init.sql` print only `LocalAgreementProfileMigrator.cs:118`, the allow-list's entry 4.
- **(b) TASK-15045:** `tools/StatsTid.DemoSeed/Generation/SqlEmitter.cs` (1), `docker/postgres/99-demo-seed.sql` (1), `tests/StatsTid.Tests.DemoSeed/ConfigStageSeedingTests.cs` (1), `tests/StatsTid.Tests.DemoSeed/Golden/golden-legacy-smoke.sql` (1).
- **(b) TASK-15042:** `frontend/src`, 23 files, 61 lines.
- **(b) TASK-15041-T:** `tests` other than DemoSeed, 61 files, 191 lines (Regression 45 files / 147 lines; Unit 16 / 44).
  - This includes the allow-listed `ProfileMigrationTests.cs`, `LegacyProfileSchema.cs`, `EndExclusiveMigrationTests.cs` and `RoleConfigOverrideRetiredMemberTests.cs`.
  - The two PreWaveOne JSON files and the G1/G4 goldens are frozen or theirs.
  - At `b6cfd675` the whole `tests` tree held 91 files / 281 lines; I removed 88 lines.

**Norm period on the role-override types:** prints nothing.

**`FORFEIT`:**
- (a) mine: `ConfigResponses.cs:112`, `ProfileAlignmentValidator.cs:104`.
- (b) TASK-15040's CHECK: `init.sql:873`.
- (b) TASK-15042: `profileSettingsCopy.ts:102` and two frontend test fixtures.
- (c) generated: `api-types.ts:6451`, which the REGEN and `gen:api` regenerate.
- (b) the engine's constant: `FlexBalanceRule.cs:83`.
- (b) another vocabulary (vacation settlement): `init.sql:3495`, `:3509`, `:4054`, `:4069`, `:4192`, `:4207`; `BalanceResponses.cs:39`; `VacationSettlementEndpoints.cs:444`, `:445`, `:495`, `:1049`; `api-types.ts:6953`.

## Failing tests (for TASK-15041-T)
**Local Unit, 10 red:**
- `G1EventSerializerGoldenTests` ×2: the role-override events and `SegmentManifestCreated` lose members. Expected.
- `G4PlanInputsGoldenTests` ×2: the frozen config loses `maxFlexBalance`. Expected.
- `LocalProfileValidationTests` ×6: the `ValueRules_ExactErrorList` rows "MaxFlexBalance negative / over its limit / third decimal / at its limit", and `LegacyNumericField_OutOfRange_400` with `MaxFlexBalance` 0 and -0.01. They fail with `InvalidOperationException: No LocalAgreementProfile member 'MaxFlexBalance'`. The data sits in a row table at `:171` and in `InlineData` strings, which still compile.

**Expected red in CI (Docker, CI-pending):**
- Raw SQL naming dropped columns, in 24 Regression files. Examples: `PayInputsLockCensusTests`, `TxContractTests`, `ForcedRollbackHarness`, `Qual284PayrollFixture`, `ProfileTestSchema`, `LegacyProfileSchema`, `LocalProfileNewColumnsTests`.
- The OpenAPI spec-runtime tests (`S118*`, `S119*`, `S121*`), until the REGEN.
- `SEC033AdminConfigValidationTests`: it expects the 400s for a negative cap, which no longer exist.
- `ProfileMigrationTests`: assertions on the copied value.
- `ConfigDateValidationTests`, `ConfigPublishHandOffTests` and others that post or assert the member.

## Measured
- **Build `--no-incremental -m:2`:** 0 errors, **145** warnings, the baseline. CA2100 is 114; the one diff line is the same warning moved by a deletion.
- **Tests:** Unit 2222 (2225 − 3 deleted) with 10 red as above. DemoSeed **202/202**. Regression `Category!=Docker` **219/219**.
- **Lock census:** **21** exclusive and **3** shared, unchanged; my diff touches no lock, transaction head or row lock.
- **GOLDEN-CHECK:** prints nothing.
- **Local PostgreSQL 16, port 55441, cluster deleted after:**
  - `init.sql` exits 0. Checks on the result: no retired column left; 2 legacy rows; 10 agreement seeds; 4 position overrides with norm 4; 8 role rows; the CHECK reads `FORFEIT` / `PAY_1_1`.
  - The committed `99-demo-seed.sql` exits **3** at `:7291`, `column "max_flex_balance" … does not exist`. This is expected until TASK-15045.

## Brief contradictions
1. **The validator's refusal (a requirement claim):**
   - **R-D54 says:** "one fixed, value-free sentence".
   - **The code shows:** this validator only produces per-field codes, which the editor translates (ADR-017 D9a; `ConfigEndpoints.cs:262-272`). An unknown code shows the generic "Værdien kunne ikke gemmes." (`profileSettingsCopy.ts:32`).
   - **What I built:** a fixed, value-free code `BELOW_FULL_DAY_NORM`. The sentence then belongs in the editor's copy.
   - **What you need to rule:** confirm this reading, or rule a message member in the 400 body.
2. **Demo-seed line:** the brief cites `99-demo-seed.sql:7254`; the failure is at `:7291`.
3. **Census size:** the brief says `tests` holds 87 files / 269 lines (at `a2c5b9a3`); at `b6cfd675` it is 91 / 281.

Every other line number in the brief matched.

## Declared deviations
1. **R-D54 built as a code, not a sentence** (contradiction 1). `CheckNumber` became `bool`-returning, the same shape as the `CheckVocabulary` pattern used for the credit basis.
2. **Ruling 4's "named branch"** is a named condition on the existing informational branch (`:330-331`), not a copy of its body.
3. **Test edits beyond line deletion:** the third `ValidateRanges` argument was removed in place; three validator test methods were deleted whole; two tokens were removed at `PositionOverrideConcurrencyTests.cs:275` and `:292`. All follow the S148 precedent.
4. **`init.sql` beyond the brief's list:**
   - the remark above the legacy seed (`:1272-1273`), which deleting the cap row made false;
   - the two DEPARTMENT_HEAD seed descriptions, "Kontorchef: higher flex cap, 4-week norm" → "Kontorchef: 4-week norm".
5. **Remarks made true in my files that the brief did not list:**
   - `LocalAgreementProfile.cs:30-32`;
   - the "200h flex" rationale in `PositionOverrideValidator`;
   - member counts in the contracts and the role-override repository;
   - the migrator's `RowsDroppedUnknown` remark.

## Not built / not checked
- No old legacy value is carried into `flex_plus_cap_hours` (reseed).
- There is no `DROPPED_RETIRED_KEY` action, and the retired key is a single constant, not a set.
- I wrote no tests; that is TASK-15041-T's pass.
- All Docker facts are CI-pending: `ProfileMigrationTests` (AC-3.3), PIN-2 `ConfigSeedParityTests`, `RoleConfigOverrideRetiredMemberTests` against stored rows, the spec-runtime tests.
- The REGEN of `docs/api/openapi.json` (17 `maxFlexBalance` hits) is not run.
- `docs/generated/db-schema.md` (5 hits) needs the Orchestrator's hand-sync. The audit-projection catalog names neither member.
- **Cross-domain need, TASK-15042:**
  - add Danish text for `BELOW_FULL_DAY_NORM` to `CODE_MESSAGES` in `profileSettingsCopy.ts`, saying the cap may not be lower than a full working day (7,40 timer);
  - add the `PAY_1_1` option;
  - `gen:api`.
- The test runs used build 2's output; the gate's `--no-incremental` build compiled the same sources.

## Found, not fixed
1. **`LocalAgreementProfileMigrator.cs:407-424` (assertion 4):** it checks every profile row in the table, not only the rows this run created. Since S148, a profile that sets only the eighteen new settings is legitimate, so on such a database the migration aborts with "All-NULL profile rows detected". This predates this task; the migrator has no production caller. Severity: Low.
2. **`FlexBalanceRule.cs:56` and `:320-321`:** they say the central cap "is not read". It now does not exist (`FlexEvaluationResponse.cs:42` already says so). This is an engine file, outside my scope.
3. **`PositionOverrideValidatorTests.cs:5-11`:** the class remark still cites "200h is a real seeded flex value". TASK-15041-T's to fix.

## Shortcuts taken
None.

## Gate results
- Build: 0 errors, 145 warnings.
- Unit: 2222 run, 10 red (named above).
- DemoSeed: 202/202.
- Regression `Category!=Docker`: 219/219.
- Lock census: 21/3.
- GOLDEN-CHECK: clean.
- `git grep -n -i -E "max_?flex_?balance" -- src docker/postgres/init.sql`: only `LocalAgreementProfileMigrator.cs:118`.
- `init.sql`: exit 0. Demo seed: exit 3 (expected).
- Censuses: classified above.
- Commit: `7fe6e3cd` on branch `worktree-agent-ac4964b675bc19f51`; not merged or pushed.
