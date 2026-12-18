TASK-15072-T-REPORT

**Verdict.** The tests are re-pinned and green where I can run them. Branch `worktree-agent-ab57b9dcce2c36a1a` holds three commits on top of `57d851e8`: `bbd1bb93` (Unit), `c9497bb6` (Regression) and `08d4f3d7` (a census date fix). Nothing is merged and the tree is clean. Every Docker fact is CI-pending. I ran them on a local PostgreSQL 16 cluster, and CI is the run of record. `git diff --stat 57d851e8 HEAD -- src docker tools frontend docs` prints nothing.

## First action
- HEAD at start was `57d851e8`. `git merge-base HEAD master` is `ed79cd99`, and `git diff --stat ed79cd99 master -- src tests frontend docker tools` is empty.
- I read TASK-15072's report in full first. Its anchors held. Group A had already removed the `WeeklyPayrollTests:611` citation, so there was nothing to change there.

## Gate results
- **Build:** `StatsTid.sln -m:2 --no-incremental` gives 0 errors and 145 warnings, the same as baseline.
- **Unit:** 2518 of 2518 green. The base was 2515, plus 3 net: +4 and +4 theory rows, minus 2, 3 and 1 retired.
- **DemoSeed:** 203 of 203.
- **Regression `Category!=Docker`:** 220 of 220. This includes the static lock census, which stays 23 exclusive and 3 shared (`PayInputsLockCensusTests.cs:1540`, untouched).
- **GOLDEN-CHECK:** only `G1-events.golden` (1 line) and `G4-planinputs.golden` (2 lines) moved. PreWaveOne is unchanged.
- **Scope:** the `src docker tools frontend docs` diff against `57d851e8` is empty.

## G1 and G4 (R-D101 key-set check)
I deleted each data file in the output directory, ran the fact, and copied `golden-capture/<file>` unedited. A script compared old and new key sets, with array indices collapsed.
- **G1:** one entry moved, `SegmentManifestCreated`. The keys gone are exactly `.planInputs.configRuns[].config.{overtimeThreshold50, overtimeThreshold100, normPeriodWeeks}`. No key was added, and the top-level keys are equal. Its `SegmentManifestCreated#nulls` entry did not move, and no other of the 228 entries changed.
- **G4:** two entries moved, `1.serialize` and `2.reserialize`. The keys gone are exactly `.configRuns[].config.{…same three…}`. No key was added.
- **Renumbered values** (allowed by R-D101): G1 has 75 of 202 common values changed, 9 outside `configRuns` (for example `segments[0].startDate` 2026-10-08 to 2026-10-02 and `boundaryCause` `LocalProfileActivation` to `EmployeeProfileChange`). G4 has 69 of 171, 2 outside `configRuns` (for example `weeklyNormHours` -0.25 to 0.25). This is the `GoldenInstanceFactory` running counter.

## Hollow facts: re-pinned or retired
**Unit (local, green)**

| Old | Fate |
|---|---|
| `Sprint11…TryGetOverride_DepartmentHead_ReturnsOverride`, `Sprint14…TryGetOverride_AC_OK24_DepartmentHead_ReturnsOverride`, `…_Researcher_ReturnsPartialOverride` | Replaced by `Sprint14.TryGetOverride_TheFourFormerAcKeys_ReturnNoOverride`, a 4-row theory. |
| `Sprint11…ApplyOverride_MergesNonNullFields` | Retired. It merged the compiled override and asserted only untouched fields. Pinned now by `Sprint14.ApplyOverride_WithWeeklyNormHours_ChangesTheWeeklyNormOnly`, which replaces TASK-15072's deleted norm-period fact (37 → 32). |
| `Sprint11…GetConfig_WithPosition_DepartmentHead_NormPeriodWeeks4` and `Sprint14…GetConfig_WithPosition_DepartmentHead_AppliesOverride` | Replaced by `Sprint14.GetConfig_WithAFormerOverridePosition_EqualsTheBaseConfig`, a 4-row theory comparing every member. |
| `Sprint14.GetConfig_WithNullPosition_ReturnsBaseConfig` | Had no assertion left. Now compares every member. |
| `Sprint11.Determinism_PositionOverride_SameInputsSameConfig` | Renamed `Determinism_ApplyOverride_SameInputsSameConfig`. Applies an override of 32 against base 37 twice. |
| `PositionOverrideMergeCompletenessTests.ApplyOverride_CarriesEveryConfigMember` | Docstring made true. Red condition added: a merge that ignores the override's weekly norm. |
| `DayNormTests.DayNorm_Fraction0811_Norm600_Threshold100_649` | Renamed `DayNorm_Fraction0811_At37And40WeeklyHours_Gives600And649`. Two remarks made true. |
| `PayrollFlexInputsRequestTests` "2026" flake (`DamagedCustomsList_IsRefusedByItsSentence_BeforeAnyEngineCall`) | The exact-message assertion is kept. The digit check now reads the message with the manifest id removed. |
| `Sprint6SecurityTests` ×3 and `Sprint7ApprovalTests` ×2 | Free-text key renamed to `sampleLocalKey` and `SampleLocalKey`, each construction line labelled. Entry 7 is empty. |
| `SplitMonthPcsTests`, `Sprint11` and `NormCheckRuleTests` helpers | The stale `normPeriodWeeks` parameter and argument removed. The helper `CreateConfigWithNormWeeks(int)` is now `CreateHkConfig()`. |
| `PositionOverrideValidatorTests` docstring | Made true. |

**Docker (CI-pending, run locally)**
- **`TxContractTests.PositionOverrideRepo_UpdateAsync_ParticipatesInCallerTx`:**
  - Created at 35 and updated to 36 in the caller's transaction, both dated the Monday 0001-01-01.
  - The fresh-connection witness reads `weekly_norm_hours` = 35.
- **`PositionOverrideAtomicHttpTests`:**
  - Create 35 on Mon 2026-01-05, edit 36 on Mon 2026-01-12.
  - The witness is `weekly_norm_hours = 36` absent.
  - The deactivate and activate facts create with no norm and no date. A body-less deactivate of a norm-setting override on a non-Monday would otherwise be refused (see "Found, not fixed").
- **`PositionOverridePreconditionHttpTests`:** same values and dates. The subject is the 428 guard.
- **`PayInputsLockCensusTests`:** four override facts, each creating its own override through the route.

  | Fact | Position | Set-up |
  |---|---|---|
  | create | SPECIALIST | 35 on Mon 2026-03-02 |
  | update | RESEARCHER | 35 on Mon 2026-02-23, then PUT 36 on Mon 2026-03-02 |
  | deactivate | TEACHING_STAFF | no weekly norm |
  | activate | DEPARTMENT_HEAD | no weekly norm, created Mon 2026-02-23, deactivated Mon 2026-03-02 |
- **`QuotaUseWriterCensusTests` update, deactivate and activate:** each calls the new `CreateOwnResearcherOverrideAsync`, which creates (AC, OK26, RESEARCHER) with no weekly norm on Mon 2026-01-05. `SeededResearcherOverrideAsync` is deleted. The figures 0.5286, 0.0286 and -0.0286 are unchanged.
- **`ConfigDateValidationTests`:**
  - Arm 3 now varies `MaxDailyHours` 13 → 12 mid-week, accepted.
  - The predecessor config arm differs by `MaxDailyHours`.
  - The predecessor override arm creates at 35 on Mon 9 Nov. A 36 edit dated Mon 2 Nov is refused, and a 36 edit dated Mon 9 Nov is accepted. It asserts the stored 35 and then 36.
  - The omitted-date fact differs by `MaxDailyHours` 12.
  - `ConfigBody` swaps its threshold parameter for `maxDailyHours`. `OverrideBody` swaps `normPeriodWeeks` for `description`.
- **`S118PositionOverrideSpecRuntimeTests`:**
  - `List_Get200_BareArray_InitSqlSeedRowsPresentAndUntouched` is renamed `List_Get200_BareArray_NoSeededOverrideIsListed`. It writes a weekly norm of 35.5 and asserts it and that no `SYSTEM_SEED` row is listed.
  - `Create_Post201Exact_RulingOnePin_Always13MemberFullEntity` is renamed `…Always12MemberFullEntity`.
  - `S118AgreementConfigSpecRuntimeTests` now pins 44 keys. I counted them by script.
- **`DatedConfigBoundaryTests`:** its override helper now sets `WeeklyNormHours = 36m`. Both dates the facts pass are Mondays.
- **`SEC033AdminConfigValidationTests`:** the two "norm period 7 → 400" facts are retired. The setting and its rule are gone, and no other 400 path takes that body. The positive controls keep the `MinimumRestHours = 1` and the weekly-norm Monday halves.
- **Facts with only the retired members removed (class a or d):** these are `Qual284PayrollFixture` SQL, `PositionOverrideVersionReadTests` (one clause), `PositionOverrideConcurrencyTests` (raw insert), `ForcedRollbackHarness`, the `TxContractTests` schema copies, the create, lifecycle and precondition agreement-config bodies, `S121`, `SEC032`, `SEC034`, `QuotaUseWriterTestBase` bodies and `PayInputsLockRaceTests.Norm32`. `HarnessDdlMatchesInitSqlTests` is green.
- **PIN-2 (W3-13):** `Assert.NotEmpty(overrideKeys)` is replaced by set equality in both directions, compiled override keys against every `position_override_configs` row. The per-key loop and the agreement arm are untouched.

## The probe (item 7)
- I regenerated the spec in a detached probe worktree at `08d4f3d7` with `dotnet run --project src/Backend/StatsTid.Backend.Api -- --openapi`. The regenerated `docs/api/openapi.json` was never committed and is a 61-line pure deletion against the committed file.
- Against it, all seven contract classes pass: S118AgreementConfig 12, S118PositionOverride 6, S121 5, SEC032 6, SEC034 4, SEC033 12 and AgreementConfigPrecondition 3.
- On the committed pre-REGEN spec, S118AgreementConfig fails 7 and S118PositionOverride fails 4. Those are the stale contract and clear at the REGEN.

## Mutations
All ran in a detached worktree at `08d4f3d7` against the local cluster. The first two ran in a Unit worktree at `bbd1bb93` (same `src`). The probe worktree is removed.

| Id | Change | Red facts | One failure |
|---|---|---|---|
| L-1 | `ApplyOverride` ignores the override's weekly norm | `PositionOverrideMergeCompletenessTests.ApplyOverride_CarriesEveryConfigMember`; `Sprint14…ApplyOverride_WithWeeklyNormHours_ChangesTheWeeklyNormOnly`; `Sprint11.Determinism_ApplyOverride_SameInputsSameConfig` | `Expected: 32,0 / Actual: 37,0` |
| L-2 | Compiled (AC, OK24, DEPARTMENT_HEAD) = 30 put back | `TryGetOverride_TheFourFormerAcKeys…(OK24, DEPARTMENT_HEAD)`; `GetConfig_WithAFormerOverridePosition…(OK24, DEPARTMENT_HEAD)` | `Assert.Null() Failure … PositionConfigOverride { WeeklyNormHours = 30,0 }` |
| L-3 | `UpdateAsync` runs `COMMIT AND CHAIN` after the head UPDATE (commits ahead of the caller) | `TxContractTests.PositionOverrideRepo_UpdateAsync_ParticipatesInCallerTx`; `PositionOverrideAtomicHttpTests.Update_RealEndpoint_OutboxThrows_RollsBackWholeUpdate` | `Expected: 35 / Actual: 36` |
| L-4 | The UPDATE stores the old weekly norm | `ConfigDateValidationTests.DateBeforePredecessor…`; `PositionOverrideVersionReadTests.WeeklyNormEditedFromMonday2November2026…`; `PositionOverrideConcurrencyTests.EtagCycle…` and `Update_StaleIfMatch…`; `QuotaUseWriterCensusTests` update, deactivate and activate; `S118PositionOverrideSpecRuntimeTests.ById_Get200_ThenPut200…` | `Expected: 36 / Actual: 35` |
| L-5 | The PUT takes a row lock before the pay-inputs lock | `PayInputsLockCensusTests.PositionOverrideUpdate_WaitsFirst_HoldsNothingElse` | "holds a lock other than its virtual transaction id … relation/RowShareLock" |
| L-6 | `MaxDailyHours` on the central Monday list | `ConfigDateValidationTests.MidWeekDate_WeeklyNormRefusedWithNearestMondays_RegimeFieldsAccepted` | `publish … expected 200, got 400 … MaxDailyHours NOT_MONDAY_ALIGNED` |
| L-7 | A Monday asked for on every override write | same fact (arm 4's last step) | `an edit mid-week that leaves the weekly norm at 37 must be accepted, got 400 … WeeklyNormHours NOT_MONDAY_ALIGNED` |
| L-8 | A `SYSTEM_SEED` (AC, OK26, RESEARCHER) row put back in `init.sql` | `ConfigSeedParityTests…`; `S118PositionOverrideSpecRuntimeTests.List_Get200_BareArray_NoSeededOverrideIsListed` | "Seeded without a compiled override: [AC/OK26/RESEARCHER]" |
| L-9 | A compiled entry put back | `ConfigSeedParityTests…` | "Compiled without a seed: [AC/OK24/DEPARTMENT_HEAD]" |
| L-10 | The PUT's missing-If-Match guard removed | `PositionOverridePreconditionHttpTests.Update_RealEndpoint_MissingIfMatch_Returns428` | `Expected: PreconditionRequired / Actual: PreconditionFailed` |

## Local PostgreSQL evidence (fresh DB per fact)
- **Cluster and method:** a throwaway PostgreSQL 16 cluster on port 55660 with `STATSTID_LOCAL_PG_FRESH=1`. I used the t15094 scripts with the root adapted, plus an extra shim patch for PIN-2's own container. The shim was never committed: `git status` is clean and `git diff --check` is clean.
- **Classes excluded:** `DesignatedApproverCopenhagenDayTests`, `ManagerVikarEngineTests` and `ReportingLineRepositoryTests` hard-code `:5432`, and the four `S119`/`S120` spec-runtime classes mention it. None is mine and none ran. `WageTypeMappingRegressionTests` and `SplitMonthPayrollTests` start their own container and are not shimmed. They failed locally with `DockerUnavailableException` (not a code failure) and need CI.
- **At my tip (all green):**

  | Class | Result |
  |---|---|
  | `ConfigSeedParityTests` (PIN-2, set equality) | 1/1 |
  | `SEC033AdminConfigValidationTests` | 12/12 |
  | `S121EntitlementWriteSpecRuntimeTests` | 5/5 |
  | `SEC032PositionOverrideAuthorizationTests` | 6/6 |
  | `SEC034PositionOverrideIdentityImmutableTests` | 4/4 |
  | `PositionOverrideAtomicHttpTests` | 4/4 |
  | `PositionOverridePreconditionHttpTests` | 3/3 |
  | `AgreementConfigCreateAtomicHttpTests` | 1/1 |
  | `AgreementConfigLifecycleAtomicHttpTests` | 5/5 |
  | `AgreementConfigPreconditionHttpTests` | 3/3 |
  | `TxContractTests` | 27/27 |
  | `PayInputsLockCensusTests` | 34/34 |
  | `QuotaUseWriterCensusTests` | 15/15 |
  | `ConfigDateValidationTests` | 4/4 |
  | `PositionOverrideVersionReadTests` | 3/3 |
  | `PositionOverrideConcurrencyTests` | 5/5 |
  | `AgreementConfigConcurrencyTests` | 5/5 |
  | `AuditVersionTransitionTests` | 3/3 |
  | `EntitlementConfigFullDayOnlyAdminTests` | 10/10 |
  | `SameDayTieBreakTests` | 3/3 |
  | `S122CompensationVocabularyTests` | 4/4 |
  | `S122CompensationCloneContractTests` | 1/1 |
  | `DatedConfigBoundaryTests` | 2/2 |
  | `FrozenConfigReplayTests` | 5/5 |
  | `HarnessDdlMatchesInitSqlTests` | 6/6 |
  | `Qual284RegisterExampleTests` | 9/9 |
  | `Qual284ZeroUseTests` | 2/2 |
  | `CustomaryDayRederivationTests` | 5/5 |
  | `PayInputsLockRaceTests` | 11/11 |
  | `AdminAtomicHttpTests` | 2/2 |
  | `WageTypeMappingAtomicHttpTests` | 3/3 |
  | `ApprovalAtomicTests` | 3/3 |
  | `EmployeeProfileMarqueeTests` | 4/4 |
  | `RetroactiveCorrectionTrailTests` | 2/2 |
  | `BoundaryScenarioTests` | 1/1 |
- **First census run:** `PayInputsLockCensusTests` failed once, 33/34, on `PositionOverrideActivate_WaitsFirst_HoldsNothingElse` with `BEFORE_PREDECESSOR`. My own set-up created the override dated today (5 March) and then deactivated it on 2 March. I fixed it in `08d4f3d7` and the class is 34/34.
- **Before the REGEN:** S118AgreementConfig failed 7/12 and S118PositionOverride failed 4/6 against the committed spec, as predicted. They pass against the regenerated spec, see "The probe".
- **Reds on `57d851e8`:** the new Docker facts do not exist at `57d851e8`, so I proved their reds by the L-mutations above rather than by running old code.
- **Cleanup:** the databases are dropped, the cluster is stopped and deleted, and nothing listens on 55660.

## Retirement census (RETIRE-CHECK)
The command was `git grep -n -i -E "max_?flex_?balance|overtime_?threshold|norm_?period_?weeks|WeeklyContext|PriorMonthNotApproved|agreement-change-mid-week|PRIOR_MONTH_REOPENED|PriorMonthReopened|SettlingMondayAfter|NORM_CHECK_MULTIWEEK|EffectiveNormPeriodWeeks|prior-month-not-approved" -- src frontend/src docker tools tests`. I added `prior-month-not-approved` per W3-12.
- `src`: 1 file, the migrator (allow-list entry 4).
- `docker`: none. `tools`: none.
- `tests`: allow-list only.
  - `RoleConfigOverrideRetiredMemberTests` (entry 1).
  - `CalculationResultRetiredMemberTests` (entry 2).
  - `ProfileMigrationTests`, `LegacyProfileSchema` and `EndExclusiveMigrationTests` (entry 3).
  - The two PreWaveOne fixtures (entry 6).
  - Entry 7 is gone.
- `frontend/src`: 18 files, all TASK-15075's.
- No unclassified hit, so no STOP.
- The `tests` census at base was 45 files and 192 lines for the norm period and 24 files and 57 lines for the thresholds. After my pass, the only files left are the allow-list ones.

## Stored-payload proof (DEP-003)
`PlanInputsStageOneMembersTests.ManifestWrittenBeforeWaveOne_Event_ReadsEveryNewMemberAsNotSet` and `…_Projection_…` pass on the real stored bytes. I edited neither fixture and added no file that names a retired term.

## Brief contradictions
1. **R-D101 against R-D88, W3-14.** R-D101 says "rename the key to a live key". R-D88's text, which R-D101 says governs, says a neutral made-up key so it cannot hit a search again. I built R-D88: `sampleLocalKey` and `SampleLocalKey`.
2. **R-D101 against R-D88, W3-20.** R-D101 says arm 4 becomes "the Monday positive control". R-D88's replacement text says the last step is an edit dated Wednesday 11 November that leaves the weekly norm at 37, accepted. I built R-D88's. A Monday control after that edit cannot be written on that clock, because the next Monday is future-dated.
3. **Brief item 5 against W3-2.** The brief lists `Sprint11…Researcher_NormPeriodWeeks4` and `ApplyOverride_WithNormPeriodWeeks4_…` as facts to re-pin. TASK-15072 had already deleted both whole. I re-created the second under a new name (`ApplyOverride_WithWeeklyNormHours_ChangesTheWeeklyNormOnly`). The first is covered by the four-row `GetConfig_WithAFormerOverridePosition_EqualsTheBaseConfig` theory.

## Declared deviations
- Renames, old → new:
  - `Determinism_PositionOverride_SameInputsSameConfig` → `Determinism_ApplyOverride_SameInputsSameConfig`.
  - `DayNorm_Fraction0811_Norm600_Threshold100_649` → `DayNorm_Fraction0811_At37And40WeeklyHours_Gives600And649`.
  - `List_Get200_BareArray_InitSqlSeedRowsPresentAndUntouched` → `List_Get200_BareArray_NoSeededOverrideIsListed`.
  - `Create_Post201Exact_RulingOnePin_Always13MemberFullEntity` → `Create_Post201Exact_RulingOnePin_Always12MemberFullEntity`.
  - The new theories replace the retired `TryGetOverride_…` and `GetConfig_…AppliesOverride` facts.
- Retired facts, with reasons above:
  - `Sprint11…TryGetOverride_DepartmentHead_ReturnsOverride`.
  - `Sprint11…ApplyOverride_MergesNonNullFields`.
  - `Sprint11…GetConfig_WithPosition_DepartmentHead_NormPeriodWeeks4`.
  - `Sprint14…TryGetOverride_AC_OK24_DepartmentHead_ReturnsOverride` and `…Researcher_ReturnsPartialOverride`.
  - `Sprint14…GetConfig_WithPosition_DepartmentHead_AppliesOverride`.
  - `SEC033…AgreementConfig_NormPeriodWeeksSeven_Returns400` and `…PositionOverride_NormPeriodWeeksSeven_Returns400`.
- **Mutation ids:** the L-numbers match the brief's `15072-T/L-<n>` scheme. I ran L-1 to L-10 and the docstrings cite them.
- **R-D101's PIN-2 key-set:** both empty. The mutation proofs show it fails in each direction.

## Not built and not checked
- **"Ignored members" fact:** R-D101 allows at most one fact that sends all three retired members and asserts they are ignored. I did not build it, since it would add an allow-list entry. The refusal is still absent by construction.
- **REGEN, `db-schema.md` and the SEC-033 register row:** not mine. The row lines to change are the norm-period-set check, `AgreementConfig_NormPeriodWeeksSeven_Returns400` and `PositionOverride_NormPeriodWeeksSeven_Returns400`, and the "four seeded overrides" mentions.
- **`WageTypeMappingRegressionTests` and `SplitMonthPayrollTests`:** they start their own Testcontainers container, which the shim does not cover, so they are CI-pending. I changed only a docstring in `SplitMonthPayrollTests`.
- **Every Docker fact is CI-pending until CI-W3.** The names for the CI-W3 read are the 35 classes listed under "Local PostgreSQL evidence" plus `WageTypeMappingRegressionTests` and `SplitMonthPayrollTests`, in particular PIN-2, the S118 pair against the regenerated contract, the four `PayInputsLockCensusTests` override facts and the three `QuotaUseWriterCensusTests` override facts.

## Found, not fixed
- **`PositionOverrideEndpoints.cs` deactivate and activate, body-less:** with no date they default to today. An override that sets a weekly norm therefore cannot be switched on or off through a body-less call on a non-Monday. I worked around it in the facts (the lifecycle facts set no norm). Whether the product should accept that is for the owner.
- **`init.sql:168` comment** ("4 rules x 3 agreements", but 5 rules are seeded), already noted by TASK-15072.

## Shortcuts taken
None.

Files are in the worktree `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-ab57b9dcce2c36a1a`. The working notes are at `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\t72\REPORT-notes.md`. Run logs are in `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\t72\runs`.
