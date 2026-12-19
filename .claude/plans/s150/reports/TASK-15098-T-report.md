TASK-15098-T-REPORT

All 14 new Docker facts are green on a local PostgreSQL 16 cluster at my tip `5ee2d1c1`. On the parent `d234da6d`, 10 of the 14 are red and 3 are green by design (R). The one left over, `EditorSave_SentComplianceValue_Replaces`, is one test of the three tagged R-or-F, with an R leg and an F leg (red on the parent). Every Docker fact is CI-pending; the local cluster run is evidence only. I made one commit: `5ee2d1c1`, signed `Co-Authored-By: Claude Sonnet 5.5`. The shim is not in it.

**First action.** `git log --oneline -1` read `f13cd537`, and `git merge-base HEAD master` is `d234da6d`. I did not merge, rebase or reset.

**Main class.** `AgreementConfigSaveKeepsMembersTests`, in `tests/StatsTid.Tests.Regression/Config/AgreementConfigSaveKeepsMembersTests.cs`, so TASK-15099's remark can name it. It sits on `DatedConfigDockerFixture`. The same file holds `EditorSaveSupport`, which builds the editor's 30 keys (a copy of the frontend's `EXPECTED_SAVE_KEYS`; its remark names that pin) and the create's 30 keys.

## AC-3.9, fact by fact

All are Docker, CI-pending. Expected values come from the seeds, the rulings and the brief's literals.

| Fact | Kind | Red on the parent `d234da6d` |
|---|---|---|
| `EverySeededLiveConfig_CloneSaveOneRatePublish_EveryOtherColumnEqualsTheSource` (one fact, ten pairs, one database) | F on HK and PROSA, R on the other six | exactly 8 mismatches, quoted below |
| `DraftOffDefaults_EditorSave_KeepsEveryComplianceAndGovernanceMember` | F | all nine settings reset |
| `EditorSave_SentComplianceValue_Replaces` | R on the replaced value, F on "every other member kept" | the other settings reset |
| `EditorSave_NullComplianceMember_KeepsTheStoredValue` | F | 400, the binder refuses null |
| `EditorSave_NullOrAbsentDescription_KeepsTheStoredText` | F | description is NULL, expected "HK OK26 — Handels- og kontorfunktionærer" |
| `EditorSave_EmptyDescription_StoresEmpty` | R | green on the parent |
| `Create_EditorShape_StoresTheDefaults` | R | green on the parent |
| `EditorSave_SentMinimumRestZero_Refused400_NothingChanged` (the Docker leg of fact 6) | R | green on the parent |
| `EditorSave_AuditRows_RecordTheStoredRow` (the save and the create, one fact) | F | 12 problems, quoted below |
| `EditorSave_DifferentKey_Refused409_NothingWritten` (`agreementCode` leg, then `okVersion` leg) | F | expected 409, got 200 |
| `ClonedSavedPublishedHk_NineHourRest_IsStillAWarning` (in `RestCheckDatedConfigTests`) | F | the finding is in `violations`, not `warnings` |
| `ClonedSavedPublishedHk_EmployeeCompensationChoice_StillAccepted` (in `DatedLookupScreenTests`) | F | 400 `{"error":"Employee compensation choice is not enabled for this agreement"}` |
| `AbsenceTypeVisibility_BodyWithoutIsHidden_Refused400_NothingChanged` (in `S119ConfigSpecRuntimeTests`, the existing visibility spec class) | F | expected 400, got 200 |

The two SEC-033 zero-value facts are untouched and green.

**Fact 1's eight mismatches on the parent, verbatim.** The message begins "a clone saved with one changed rate and published must equal its source in the 37 other settings; 8 mismatches:". The lines are:
- `HK/OK24 employee_compensation_choice: true -> false`
- `HK/OK24 rest_period_derogation_allowed: true -> false`
- `HK/OK26 employee_compensation_choice: true -> false`
- `HK/OK26 rest_period_derogation_allowed: true -> false`
- `PROSA/OK24 employee_compensation_choice: true -> false`
- `PROSA/OK24 rest_period_derogation_allowed: true -> false`
- `PROSA/OK26 employee_compensation_choice: true -> false`
- `PROSA/OK26 rest_period_derogation_allowed: true -> false`

That is exactly the eight T98-9 requires. The premise holds.

**Fact 9's red on the parent (verbatim):**
```
Assert.Equal() Failure: Strings differ
Expected: "warnings"
Actual:   "violations"
```

**Fact 10's red on the parent (verbatim):**
```
expected 200, got 400: {"error":"Employee compensation choice is not enabled for this agreement"}
```

**Fact 7's red on the parent.** It reports 12 problems: for the save's `previous_data`, the save's `new_data` and the create's `new_data`, no key for each of `default_compensation_model`, `employee_compensation_choice`, `max_overtime_hours_per_period` and `overtime_requires_pre_approval`.

**Census.** The table has 48 columns. Ten are excluded: `config_id`, `status`, `created_by`, `created_at`, `updated_at`, `published_at`, `archived_at`, `applies_from`, `cloned_from_id`, `version`. That leaves 38 settings. Fact 1 compares 37 of them and checks `evening_rate` separately as source + 0.05. The test asserts the compared keys equal the columns minus the ten, with no hard count, and checks that the nine settings and `evening_rate` are present. Facts 2, 3 and 4 compare every column except `updated_at` and `version`.

## Mutations

Each was run in a detached worktree at `5ee2d1c1`, with its `src` change reverted afterwards.

| Id | Change | Facts red |
|---|---|---|
| L-1 | the four governance members written from literals, not the stored row | fact 10; facts 2, 3 and 4a (their census names the four); fact 1 (a mismatch on `employee_compensation_choice`) |
| L-2 | the five compliance members `r.X ?? literal`, not `?? stored` | facts 2, 3 and 4a; fact 9; fact 1 (a mismatch on `rest_period_derogation_allowed`) |
| L-3 | the audit serializer without the four governance keys | fact 7 |
| L-4 | the key check made `false && …` | fact 8 |
| L-5 | the description written as `r.Description` | the null-or-absent description fact |

- **L-1 quote:** `expected 200, got 400: {"error":"Employee compensation choice is not enabled for this agreement"}`
- **L-2 quote:** `Expected: 11,5 / Actual: 11,0`
- **L-3 quote:** `the audit rows must record the stored row, all 38 settings; 12 problems:` (`UPDATED previous_data: no key for default_compensation_model`, and so on)
- **L-4 quote:** `a save naming another agreementCode expected 409, got 200`
- **L-5 quote:** `Expected: "HK OK26 — Handels- og kontorfunktionærer" / Actual: null`

No mutation is claimed for the locked read (T98-3); a merge from the pre-flight read passes every sequential fact.

## Local PostgreSQL evidence

- **Setup:** a cluster on port 55660, fresh-database mode, with the shim re-rooted and never committed.
- **5432:** none of the classes I ran connects to port 5432; `S119ConfigSpecRuntimeTests` names it only in a comment.
- **Run at my tip:** 19 classes, 178 passed, 0 failed.
  - `AgreementConfigSaveKeepsMembersTests` 10
  - `S118AgreementConfigSpecRuntimeTests` 12
  - `SEC033AdminConfigValidationTests` 14
  - `AgreementConfigLifecycleAtomicHttpTests` 5
  - `AgreementConfigPreconditionHttpTests` 3
  - `AgreementConfigCreateAtomicHttpTests` 1
  - `AgreementConfigConcurrencyTests` 5
  - `AuditVersionTransitionTests` 3
  - `RestCheckDatedConfigTests` 3
  - `DatedLookupScreenTests` 6
  - `S119ConfigSpecRuntimeTests` 7
  - `MixedRoleScopeLeakTests` 32
  - `SkemaSpecialHolidayRowTests` 8
  - `PayInputsLockCensusTests` 34 (the static census is 23 exclusive, 3 shared; the source `PayInputsLock.Acquire` count is unchanged)
  - `S122CompensationCloneContractTests` 1
  - `TxContractTests` 27
  - `ConfigDateValidationTests` 4
  - `ConfigArchiveTests` 2
  - `ConfigPublishAuditTests` 1
- **Parent:** the 13 new facts that do not need a mutation ran on `d234da6d`: 10 red and 3 green, as in the table. (Fact 6's SEC-033 zero-value facts were not rerun there.)
- **Cluster:** stopped and deleted, nothing listens on 55660. The probe and mutation worktrees are removed.

## Gate

- **Build:** 0 errors, 145 warnings (baseline 145). CA2100 is 114.
- **Tests:** Unit 2490, DemoSeed 203, Regression `Category!=Docker` 220. All green and equal to the baselines, as the new facts are Docker.
- **GOLDEN-CHECK** against `d234da6d`: prints nothing.
- **`src docker tools frontend docs` diff** against `f13cd537`: prints nothing.
- **RETIRE-CHECK:** identical to the parent's per-file counts (the allow-list).
- **BLOCK-CHECK:** one line, `BackdateWorklistS144SchemaTests.cs`, as at the parent.
- **Widened spelling check:** `git grep -n -i -E "norm[- ]period[- ]?weeks|threshold ?(50|100)\b" -- src frontend/src docker tools tests` at my tip prints only the two frozen `PreWaveOne-*.json` fixtures, which are on the allow-list.
- **`git diff --check`:** clean.

## The two carried remarks

- **`AgreementConfigCreateAtomicHttpTests.cs:139-141`:** now says what `ValidateRequest` checks: weekly norm in (0, 50], a positive annual norm, daily-hours and rest knobs positive when sent, rates not negative, hour windows 0–23, a norm model.
- **`OvertimeRuleTests.cs:210`:** now reads "Part-time norm = 18.5h; 20h worked is 1.5h over it, which is flex (no overtime line)".

## Census of the agreement-config route files

`git grep -l "api/agreement-configs" -- tests` prints 17 files: 16 plus my new one. None of the 16 was edited for the route. Each is unchanged and green, per TASK-15098's prediction.

- Their classes ran and passed, except the five not in my list: `ForcedRollbackHarness`, `S25VersionMigrationTests`, `DatedConfigBoundaryTests`, and the helpers they use. I did not run `S25VersionMigrationTests` or `DatedConfigBoundaryTests`, which read the audit table.
- **`agreement_config_audit` readers:** none reads an UPDATED or CREATED row's members.

## Brief contradictions

1. `emptyForm` has `okVersion: ''`, which `ValidateRequest` refuses. The create request uses `"OK26"`, which a person would type.
2. The fact 1 compared count is 37 once `evening_rate` is taken out. The 38 is the setting count.
3. The `api/agreement-configs` census is 17 files now (16 plus mine).

## Declared deviations

- **Fact 6's Docker leg:** named `EditorSave_SentMinimumRestZero_Refused400_NothingChanged`. The two SEC-033 zero-value facts are untouched.
- **Facts 9 and 10:** placed in `RestCheckDatedConfigTests` and `DatedLookupScreenTests`, reusing their helpers. I added optional parameters to `SeedHkEmployeeWithWorkAsync` and `AssertTheJune9Finding`, with defaults equal to the old values.
- **L-3:** I removed the four governance keys from the audit serializer, not "the request serialized again". It proves the same keys are caught, but it is not the old request serializer.
- **L-1 also turns fact 4a (null compliance member) red,** because that fact compares the whole row and not only `minimum_rest_hours`.

## Not built / not checked

- **CI-pending:** every Docker fact above.
- **Not run locally:** `S25VersionMigrationTests`, `DatedConfigBoundaryTests`.
- **No mutation** for the locked read (T98-3).
- **Not run:** CI's docs, OpenAPI drift and convention gates (no Python), and the REGEN and `gen:api`.

## Found, not fixed

None new. TASK-15098's own list stands; items 2 and 3 are now fixed here.

## Shortcuts taken

None.

Files are in `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a768b0f93663844a3`; the main file is `tests/StatsTid.Tests.Regression/Config/AgreementConfigSaveKeepsMembersTests.cs`.
