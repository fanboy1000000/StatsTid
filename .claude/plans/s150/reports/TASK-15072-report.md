TASK-15072-REPORT

**Worktree:** `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-ab57b9dcce2c36a1a`
**Branch:** `worktree-agent-ab57b9dcce2c36a1a`, one commit **`57d851e8`** on top of local master `ed79cd99`. Nothing is merged. The next tasks in the stack build here.

## In plain words
Pay has been settled per calendar month since wave 2b, so nothing reads three old settings any more: the "norm period in weeks" and the two weekly overtime thresholds (37 h and 40 h). An administrator could still type them in, the database stored them, and they changed nothing. They are now gone from the rule model, the code's built-in values, the database and its seed data, the repositories, the config resolver, the API and the validators. AC's four built-in position overrides (department heads and researchers) set only the 4-week period, so they are retired too. The override mechanism itself stays and can still change the weekly norm. No payslip moves.

## First action
- **HEAD at dispatch:** `5b557e1e`, 623 commits behind. I fast-forwarded to `ed79cd99`.
- **Group A's work is complete:** no file outside mine still reads `NormPeriodWeeks`, `ValidNormPeriodWeeks`, `EffectiveNormPeriodWeeks` or the thresholds.
- **Re-anchoring:** of my files, only `AgreementConfigRepository.cs` moved between `11b47f84` and `ed79cd99`:

| Anchor | Was | Now |
|---|---|---|
| Parameters | `:823`, `:828-829` | `:818`, `:823-824` |
| Reader | `:879`, `:884-885` | `:874`, `:879-880` |
| Monday summary | `:727-734` | `:727-735` |
| `ChangedMondayOnlyFields` | `:735-747` | `:736-742` |
| `shortcut(QUAL-BF-007)` | `:1042` | `:1037` |

  Every other anchor in the brief held, including `init.sql`.
- **The Monday summary:** TASK-15071's rewrite names `MonthlyTimelineCore` and gives no false reason for `HasOvertime` or `HasMerarbejde`. That closes the carry. I left it untouched (W3-22).

## What changed (line ranges at base)
- **`AgreementRuleConfig.cs`:** `ValidNormPeriodWeeks` with its summary (`:7-15`, including the "falls back to a 1-week norm" remark W3-4 recorded), the thresholds (`:42-44`) and `NormPeriodWeeks` (`:60-61`) are removed.
- **`CentralAgreementConfigs.cs`:** the ten `NormPeriodWeeks = 1` lines are removed.
- **`PositionOverrideConfigs.cs`:**
  - the record keeps only `WeeklyNormHours`;
  - the four AC entries are gone and the table is `new()`, empty. Its field name `Overrides` is kept so PIN-2's reflection still finds it;
  - a short summary says why the table is empty and that PIN-2 keeps it equal to the seeds;
  - the merge loses three lines;
  - the `ApplyOverride` summary now says "the override's one member".
- **The two entities:** `AgreementConfigEntity.cs` (`:12`, `:19-20`, `:103`, `:106-107`) and `PositionOverrideConfigEntity.cs` (`:10`, `:42`).
- **`AgreementConfigRepository.cs`:** insert (`:195-196`, `:211-212`), update (`:365`, `:370-371`), parameters (`:818`, `:823-824`), reader (`:874`, `:879-880`).
- **`PositionOverrideRepository.cs`:** the in-force read (`:102`), insert (`:183`, `:187`), parameters (`:252`), update (`:342`, `:355`), versions insert (`:736-743`), reader (`:834`). The date-rule summary (`:678-679`) now says `WeeklyNormHours`, the override's one field, is on the Monday list.
- **`ConfigResolutionService.cs`:** `:314-315` and `:324` are removed.
- **Backend contracts, endpoints and validator:** see "The API as changed" below.
- **`init.sql`:** see "The database as built" below.

No lock statement, transaction start or locked read moved. The static census is still 23 exclusive and 3 shared.

## The database as built
- **`agreement_configs`:** `norm_period_weeks`, `overtime_threshold_50` and `overtime_threshold_100` are removed. In each of the ten seeds the three columns and their values are removed position by position. A script checked that each removed value was 1, 37.0 and 40.0 before cutting it, and a word-diff shows only those tokens moved.
- **Override tables:** `position_override_configs.norm_period_weeks` and `position_override_config_versions.norm_period_weeks` are removed. AC's four seeded overrides, their comment and the versions seed (`:1763-1777`) are removed. The `positions` rows stay.
- **Rule name (R-D100):** "Weekly Norm Check 37 Hours" becomes "Monthly Norm Check" in all six `rule_versions` rows. Nothing reads it: the census finds no reader of `rule_versions` or `RuleVersion` in `src`, `tests`, `frontend/src` or `tools`.
- **No remark left behind:** `init.sql` holds no retirement remark and no hit of the retired terms.
- **Local PostgreSQL 16 evidence:**
  - I created a cluster in the scratchpad on port 55472.
  - `init.sql` and then the committed `99-demo-seed.sql` were each applied with `ON_ERROR_STOP=1`; both exited 0.
  - `information_schema.columns` returns 0 rows for the three columns.
  - All ten configs are present, ACTIVE, published and in force from `0001-01-01`.
  - Override heads 0, override versions 0.
  - Six NORM_CHECK_37H rows read "Monthly Norm Check"; `DEPARTMENT_HEAD` and `RESEARCHER` remain in `positions`.
  - **Extra check:** master's `init.sql` applied to a second database gives the same ten rows on all 44 remaining columns. That proves the seed cut moved nothing else.
  - The cluster is stopped and deleted.

## The API as changed
- **Agreement-config responses:** `AgreementConfigResponse` and `AgreementConfigWithEntitlementsResponse` lose `normPeriodWeeks`, `overtimeThreshold50` and `overtimeThreshold100`.
- **Agreement-config request:** the request (create and update) loses the same three. They were `required`, so a body that omits them is no longer refused. The clone stops copying them.
- **Validation removed with its fields:** the SEC-033 norm-period set check, "threshold ≥ 0" and "100 ≥ 50". No validation was cut from a field that remains.
- **Audit rows:** the agreement-config and position-override audit `new_data`/`previous_data` no longer carry these keys. Rows already stored keep theirs.
- **Position-override response:** `PositionOverrideResponse` loses `normPeriodWeeks` and now has 12 members.
- **Position-override requests and audit:** the create and update requests lose `NormPeriodWeeks`, and so does `SerializeBodyForAudit`.
- **Validator:** `PositionOverrideValidator.ValidateRanges(decimal? weeklyNormHours)` checks the weekly norm only. Its summaries are rewritten to match.
- **Member counts made true:** the row record is 44 members (`AgreementConfigResponses.cs:23`, `AgreementConfigEndpoints.cs:826`). The "48 row members" at `AgreementConfigResponses.cs:92` was already wrong (it was 47) and now reads 44.
- **A request that still sends a removed member is accepted and the member is ignored.** No `src` file sets `UnmappedMemberHandling` (`git grep` prints nothing). This follows the R-5a-135 precedent.

## The compiled override table
Empty, as W3-13 rules. PIN-2 (`ConfigSeedParityTests.EveryCompiledAgreementOkPosition_DatabaseConfigEqualsCompiled`) goes red at `Assert.NotEmpty(overrideKeys)` (`:73`). This is Docker, CI-pending, and goes to TASK-15072-T for the two-way re-pin. The agreement half stays green, because the compiled table and the seeds lost the same members.

## Every deleted test line
Line numbers are at base. **[V]** = the removed member was the value the fact varied. **[A]** = it was what the fact asserted. **[—]** = fixture or default value only.

**Unit**
- `Sprint11Tests.cs:71` · helper `CreateConfigWithNormModel` · `NormPeriodWeeks = normPeriodWeeks,` [—]. Every caller passes 1; the parameter is left unused.
- `Sprint11Tests.cs:158` · `PositionOverrideConfigs_ApplyOverride_MergesNonNullFields` · `Assert.Equal(4, merged.NormPeriodWeeks);` [A]. **Hollow** (its comment on `:157` is now orphaned).
- `Sprint11Tests.cs:169` · `CentralAgreementConfigs_GetConfig_WithPosition_DepartmentHead_NormPeriodWeeks4` · `Assert.Equal(4, config.NormPeriodWeeks);` [A]. **Hollow**: only the weekly norm of 37 is left.
- `Sprint11Tests.cs:177` · `..._WithNullPosition_ReturnsBaseConfig` · `Assert.Equal(1, config.NormPeriodWeeks);` [A].
- `Sprint11Tests.cs:185` · `..._WithUnknownPosition_ReturnsBaseConfig` · the same assertion [A].
- `Sprint11Tests.cs:188-194` · **whole fact deleted** `CentralAgreementConfigs_GetConfig_Researcher_NormPeriodWeeks4` · its only assertion was `Assert.Equal(4, config.NormPeriodWeeks)` [A].
- `Sprint11Tests.cs:727` · `Determinism_PositionOverride_SameInputsSameConfig` · `Assert.Equal(config1.NormPeriodWeeks, config2.NormPeriodWeeks);` [A]. **Hollow in subject**: there is no override left to exercise.
- `NormCheckRuleTests.cs:69` · helper `CreateConfigWithNormWeeks` · `NormPeriodWeeks = normPeriodWeeks,` [—]. Callers pass 1.
- `Sprint12AgreementConfigTests.cs:22`, `:27`, `:28` · `ToRuleConfig_MapsAllFields_FromAcConfig` · asserted 1, 37.0 and 40.0 [A].
- `Sprint12AgreementConfigTests.cs:168`, `:173`, `:174`, `:208`, `:213`, `:214`, `:248`, `:253`, `:254` · entity builders · 1, 37.0 and 40.0 [—].
- `Sprint14PositionOverrideTests.cs:19` · `TryGetOverride_AC_OK24_DepartmentHead_ReturnsOverride` · `Assert.Equal(4, result.NormPeriodWeeks)` [A].
- `Sprint14PositionOverrideTests.cs:29` · `TryGetOverride_AC_OK24_Researcher_ReturnsPartialOverride` · `Assert.Equal(4, result!.NormPeriodWeeks)` [A].
- `Sprint14PositionOverrideTests.cs:61-76` · **whole fact deleted** `ApplyOverride_WithNormPeriodWeeks4_ChangesConfigNormPeriodWeeks` · precondition 1, override 4, asserted 4 [V][A].
- `Sprint14PositionOverrideTests.cs:87` · `GetConfig_WithPosition_DepartmentHead_AppliesOverride` · asserted 4 [A]. **Hollow**: only `AgreementCode` is left.
- `Sprint14PositionOverrideTests.cs:97` · `GetConfig_WithNullPosition_ReturnsBaseConfig` · base equals resolved [A]. **Hollow**: no assertion is left.
- `Config/PositionOverrideMergeCompletenessTests.cs:22` · `ApplyOverride_CarriesEveryConfigMember` · expected-changed list entry [A].
- `Config/PositionOverrideMergeCompletenessTests.cs:122` · same fact · full-override value `+1` [V]. **Not hollow**: the weekly norm still pins it. Its docstring (`:11-12`, `:67`, `:70`, `:118`) is now stale.
- `Validation/NormPeriodWeeksConstantTests.cs` · **whole file deleted** · `ValidNormPeriodWeeks_IsExactlyTheDomainSet` [A] (W3-22).
- `Validation/PositionOverrideValidatorTests.cs:16`, `:20`, `:28`, `:35` · one argument removed (the `4` on `:20` [V]).
- `Validation/PositionOverrideValidatorTests.cs:36-57` · **whole theories deleted** `OutOfSetNormPeriodWeeks_IsRejected` (0, 3, 7, 52) and `InSetNormPeriodWeeks_IsValid` (1, 2, 4, 8, 12) [V][A].

**Regression (all in Docker classes)**
- `AgreementConfigConcurrencyTests.cs:332`, `:337`, `:338` [—].
- `AuditVersionTransitionTests.cs:326`, `:331`, `:332`, `:376` [—].
- `PositionOverrideConcurrencyTests.cs:278`, `:295` · `EmptyKey_ThreeWriters_LateCreateRefusedBeforePredecessor` · `NormPeriodWeeks = 4,` argument removed [—]. B's override now sets nothing and is still accepted.
- `PositionOverrideConcurrencyTests.cs:370` [—].
- `ConfigDateValidationTests.cs:196`, `:201`, `:202` [—].
- `EntitlementConfigFullDayOnlyAdminTests.cs:445`, `:450`, `:451` [—].
- `S122CompensationVocabularyTests.cs:169` · `ApplyOverride_PreservesBaseCompensationModel_AndNonCompensationGovernanceFields` · override value 4 [V].
- `S122CompensationVocabularyTests.cs:175` · same fact · asserted 4 [A]. **Half hollow**: the "override's own fields applied" step is now empty.
- `S122CompensationVocabularyTests.cs:211` [—].
- `SameDayTieBreakTests.cs:169` [—].
- `S122CompensationCloneContractTests.cs:128`, `:133`, `:134` [—].
- `TxContractTests.cs:1325`, `:1330`, `:1331` [—].
- `TxContractTests.cs:1375` · helper `NewPositionOverride(int normPeriodWeeks)` · `NormPeriodWeeks = normPeriodWeeks,` [V]. This is what the update fact at `:652` varied, 4 to 8.
- `DatedConfigBoundaryTests.cs:265`, `:270`, `:271`, `:327` [—]. The boundary facts depend on the override's date, not its values.
- `FrozenConfigReplayTests.cs:349`, `:354`, `:355` [—].

Unit's total drops by exactly the 12 retired cases: 2527 → 2515.

## The failing tests (for TASK-15072-T)
**Seen red locally (Unit)**
- `G1EventSerializerGoldenTests`, two facts: one entry moves, `SegmentManifestCreated`.
- `G4PlanInputsGoldenTests`, two facts: G4's two entries move.
- `Sprint14PositionOverrideTests.TryGetOverride_AC_OK24_DepartmentHead_ReturnsOverride` and `..._Researcher_ReturnsPartialOverride`: `NotNull` fails on the empty table.
- `Sprint11Tests.PositionOverrideConfigs_TryGetOverride_DepartmentHead_ReturnsOverride` (`:130`) and `PositionOverrideConfigs_ApplyOverride_MergesNonNullFields` (`:152`): `NotNull` fails.

**Docker, CI-pending, predicted red from the code**
- PIN-2, at `:73`.
- `SEC033AdminConfigValidationTests.AgreementConfig_NormPeriodWeeksSeven_Returns400` (`:80`) and `PositionOverride_NormPeriodWeeksSeven_Returns400` (`:149`): the check is gone, so neither now answers 400.
- `S118AgreementConfigSpecRuntimeTests`: its exact key set (`:75-76`) still lists the three removed keys, and the facts check against `openapi.json` until the REGEN.
- `S118PositionOverrideSpecRuntimeTests`: `:58`, `:114` and `:155` read `normPeriodWeeks`; `:117-124` look for the four seed rows; "13-member" is now 12.
- `PayInputsLockCensusTests` override facts (`:426`, `:443`, `:460`, `:464`) and `QuotaUseWriterCensusTests` (`:320`–`:374`): `SeededResearcherOverrideAsync` (`PayInputsLockCensusTests.cs:1315`, `QuotaUseWriterTestBase.cs:282`) finds no seeded row.
- SQL that names the dropped columns: `Qual284PayrollFixture.cs:67-79`, `PositionOverrideVersionReadTests.cs:36`, `PositionOverrideConcurrencyTests.cs:160` and `:181`, `PositionOverrideAtomicHttpTests.cs:125`.
- `TxContractTests.cs:652-660`: the column in its own test schema is now NULL.

**Hollow but likely green (Docker)**
- `ConfigDateValidationTests` arm 3 (`:445-446`), the norm-period-only edit (`:463-465`), and the predecessor steps (`:551`, `:564`, `:571`, `:613`).
- `PositionOverridePreconditionHttpTests:84`.

**Stale text only (RETIRE-CHECK hits, no red)**
- Request bodies that still send a removed member: `S121`, `SEC032`, `SEC034`, `AgreementConfigPrecondition`, `AgreementConfigCreateAtomic`, `AgreementConfigLifecycleAtomic`, `QuotaUseWriterTestBase:190-195` and `:275`, `PayInputsLockCensusTests:1264-1309`, `SEC033:213-252`, `PayInputsLockRaceTests:505`.
- The test-only table definitions in `TxContractTests.cs:119-210` and `ForcedRollbackHarness.cs:234-320`.
- Unit: `SplitMonthPcsTests.cs:75`; the `normPeriodWeeks` helper parameters in `Sprint11Tests` and `NormCheckRuleTests`; the `PositionOverrideValidatorTests` docstring (`:6-10`).

**Green, as expected**
- The two PreWaveOne stored-payload facts: `PlanInputsStageOneMembersTests.ManifestWrittenBeforeWaveOne_Event_ReadsEveryNewMemberAsNotSet` and `..._Projection_...`.

## Censuses
- **Retired terms, `norm_?period_?weeks|overtime_?threshold|EffectiveNormPeriodWeeks`:**

| Area | Base | After |
|---|---|---|
| `src` | 107 lines, 13 files | 0 |
| `docker` | 18 lines | 0 |
| `tools` | 0 | 0 |
| `tests` | 198 lines, 42 files | 125 lines, 30 files |
| `frontend/src` | 63 lines, 16 files | 63 lines, 16 files |

  The remaining test hits belong to:
  - TASK-15072-T (G1 and G4, and every file listed above);
  - allow-list entries 1, 2 and 6 (`RoleConfigOverrideRetiredMemberTests`, `CalculationResultRetiredMemberTests`, the two PreWaveOne fixtures).

  The `frontend/src` hits belong to TASK-15075.
- **Callers** (`ValidNormPeriodWeeks|PositionConfigOverride|TryGetOverride|PositionOverrideConfigs.`): `ValidNormPeriodWeeks` now has 0 hits. The rest are kept on purpose: `CentralAgreementConfigs.cs:294`/`:298`, `ConfigResolutionService.cs:186`, `PositionOverrideConfigEntity.cs:38-40`, and the type itself.
- **Member counts** (`[0-9]+-member`): the 47 at `AgreementConfigResponses.cs:23` and `AgreementConfigEndpoints.cs:826` → 44. The 16-member and 15-member remarks are about other records and stay as they are.
- **Pay-inputs locks:** 23 exclusive and 3 shared code sites. The other five lines the grep finds are doc-comment references.
- **Demo seed and `tools`:** no hits, so no DemoSeed task follows.
- **Display name:** only `init.sql` (now changed) and `docs` history named "Weekly Norm Check".
- **Seeded-override test files** (`SeededResearcherOverrideAsync|SYSTEM_SEED`): 48 files at base, 36 after. The `SYSTEM_SEED` hits in the EmployeeProfile, Organisation and UserAgreementCode tests belong to other seeders and are unaffected.
- **RETIRE-CHECK (full pattern):** 410 lines in 80 files at base → 212 lines in 54 files.

## Measured
- `src`: 13 files, +39 / −160.
- `init.sql`: +26 / −47.
- `tests`: 18 files, +6 / −135 (one file deleted).

## Brief contradictions
1. **Threshold line count.** The census gives my `overtime_threshold` lines as 37. The code shows 38: 39 at `11b47f84`, less `DayNorm.cs:14`. That count is the same at `ed79cd99`.
2. **A member count the census misses.** The `[0-9]+-member` census does not catch `AgreementConfigResponses.cs:92`, "the 48 row members", which was already wrong (the record had 47). It now reads 44.
3. **"No event changes shape"** (For the Orchestrator, item 3). `SegmentManifestCreated`'s nested config runs lose the three members, which is why G1 moves. Its top-level keys do not change, and it is on the catalog's no-row list (`audit-projection-catalog.md:182`), so "no catalog row" still holds.
4. **AC-3.6's "exactly the three keys gone"** (a claim about required behaviour; I changed nothing for it). `GoldenInstanceFactory` fills every value from one running counter in member-name order (`GoldenInstanceFactory.cs:11-14`, `:50`). So every value drawn after a removed member is renumbered inside the moved entries. The entries that move are exactly G1's `SegmentManifestCreated` and G4's two entries, the same pattern as `SPRINT-150.md:5236`.
5. **The repository summary.** The ledger's `AgreementConfigRepository.cs:714`/`:734` remark naming `WeeklyTimelineCore` is gone at base. TASK-15071's rewrite (`:727-735`) closed it.

## Declared deviations
- **Six `tests/` lines lost one argument instead of being deleted whole:**
  - `PositionOverrideConcurrencyTests.cs:278`, `:295` (the member shares the line with required members);
  - `PositionOverrideValidatorTests.cs:16`, `:20`, `:28`, `:35`.

  W3-2 grants argument deletion, but gate 4's `grep '^+[^+]'` prints these six lines. Each differs from its original only by the removed argument.
- **`NormPeriodWeeksConstantTests.cs` deleted whole** (W3-22: "the file goes"). Its one fact's only subject was the removed member. Keeping the file would leave an empty class whose summary links to a member that no longer exists.
- **Four whole facts deleted, 11 cases** (W3-2: "only subject"): the two norm-period facts in `Sprint11`/`Sprint14` and the two validator theories. With the constant fact above, Unit loses 12 cases.
- **Rulings built:**
  - W3-13: the table stays, empty, and PIN-2 is listed red;
  - W3-21: the versions seed is removed;
  - W3-22: the repository summary is untouched;
  - R-D100: "Monthly Norm Check".

## Not built / not checked
- **Docker facts:** none run locally; all are CI-pending.
- **Refusing a request that still sends a removed member:** not built. The member is ignored.
- **Refusing an override that sets nothing:** not built. It is accepted, as an all-empty override was before.
- **REGEN and `db-schema.md`:** not run; both are the Orchestrator's.
- **ADR-017, ADR-024 and ADR-043 (247 KB together):** I did not read them in full. I read the passages that govern this change: ADR-043 D1 (`:130-144`), D4 (`:244-252`) and the stage table (`:780`), and ADR-024 D1 (`:28-40`). ADR-017 has no passage on either setting.

## Found, not fixed
- **`init.sql:168`:** "(4 rules x 3 agreements)" but the statement seeds 5 rules. It sits outside my named lines.
- **Documents now stale (Orchestrator-only):**
  - `SYSTEM_TARGET.md:234-235` and `:254`, whose "retires" markers are now done;
  - `ROADMAP.md:473`;
  - the SEC-033 row (`security-finding-register.md:155`), whose norm-period-set check is gone;
  - `ADR-043.md:138` and `:248`;
  - `docs/api/openapi.json` (22 lines, fixed by the REGEN);
  - `docs/generated/db-schema.md` (5 lines);
  - the agreement-source-register dossier rows (historical).

## Shortcuts taken
None.

## Gate results
1. **Build** (full `--no-incremental` rebuild, `-m:2`): 0 errors and 145 warnings, the same as baseline. CA2100 114, xUnit2031 21, xUnit1031 4, xUnit2013 2, xUnit2029 1, xUnit2030 1, CS0108 1, CS0618 1. No new warning.
2. **Tests:**
   - Unit: 2515 run, 2507 passed, 8 failed — all eight listed above, all expected. The "2026" flake did not appear, so I did not re-run.
   - DemoSeed: 203 of 203.
   - Regression `Category!=Docker`: 220 of 220.
3. **GOLDEN-CHECK:** prints nothing.
4. **Scope:** nothing under `frontend`, `docs`, `tools`, `src/Orchestrator`, `src/RuleEngine` or `src/Integrations` changed. Under `docker/`, only `init.sql`. Under `tests/`, only the six declared argument lines add anything.
5. **Local PostgreSQL:** passed, as described above.
6. **Censuses and re-anchoring:** as above.
