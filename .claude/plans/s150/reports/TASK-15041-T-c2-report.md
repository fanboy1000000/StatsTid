*Saved verbatim by the Orchestrator on 2026-12-03, from the `test-qa` agent's final message (Step 5a cycle 2, step 2; resumed after a network loss).*

TASK-15041-T-C2-REPORT

`70df8d1e` holds every item of R-5a-135 that is mine. The gate ran on this exact tree, so I did not repeat it. Nothing is merged or pushed.

**In plain words.** Two things came out of the reviewers' warning.
- **The migrator.** It used to abort on any profile that sets only the new plus cap. The 36 demo profiles are exactly that. A fact now pins that this is fine, and it goes red on the pre-fix code.
- **Hollow tests.** TASK-15041 left five position-override facts that could no longer fail. They now write distinct weekly norms and assert the later write and the old value on the earlier date. Each is proven red under a named mutation.

## Item 1: the migrator fact

**`ProfileMigrationTests.ProfileSettingOnlyThePlusCap_NoLegacyRows_MigratorCompletesWithNothingToDo`** is Docker, kind F. Its premise is a profile with `flex_plus_cap_hours` 37 and no legacy rows.
- **Pins:** `RebuildAsync` completes with every counter 0, and the profile row is untouched.
- **Red-first, quoted:** on `049f7a9e` (pre-fix) it fails with `MigrationValidationException : All-NULL profile rows detected: 1. A profile row with no overridable values is equivalent to no profile and must not exist. Migration aborted.`
- **Green:** it passes on `d57338fd` + my tests.

**The second fact is not written.**
- The migrator inserts a profile row only when a value parsed, and every buffered value fills one of the three checked columns. No input can make the run create an all-NULL row.
- A test would need a production seam that does not exist.
- The reason is recorded in the fact's docstring.

## Item 2: hollow position-override facts re-pinned on `WeeklyNormHours`

Every date is a Monday.

- **`SameDayTieBreakTests.OverrideEditedTwiceOnOneDate_ResolvesTheLaterWrite`.** Create 34 h, then A edits to 35 h and B edits to 36 h on the same Monday.
  - It asserts 36 h on that Monday, and 34 h on the earlier Monday 2 November.
  - The dead `maxFlex` parameter is removed from the helper.
- **`PositionOverrideVersionReadTests`**, three facts, renamed:
  - `WeeklyNormEditedFromMonday2November2026_Friday30OctoberReads35_2NovemberReads36`
  - `DeactivatedFromMonday9November_6NovemberReads35_9thNone`
  - `ReactivatedFromMonday16November_15thNone_16thReads35`
  - Each asserts `NotNull` and then the value.
- **`PositionOverrideConcurrencyTests`.**
  - `NewOverride(weeklyNorm:)` takes 35, 36 and 37.
  - `EtagCycle_CreateThenUpdate_…` asserts 35 after the create and 36 after the update.
  - `Update_StaleIfMatch_…` asserts the head still holds 36 after the refused stale write.
- **`AuditVersionTransitionTests`.** `NewPositionOverride(weeklyNorm:)` replaces the dead parameter, at both `:137` and `:369`.

**Mutations**, run against the real test files on a local PostgreSQL 16 cluster with a patched test harness, in detached worktrees at `d57338fd` and `049f7a9e`.

| Mutation | Red facts | Failure |
|---|---|---|
| 15041-T/T-1: the in-force read's tie-break inverted (`recorded_at ASC, version_id ASC`) | `OverrideEditedTwiceOnOneDate_ResolvesTheLaterWrite` | `Expected: 36 / Actual: 35` |
| 15041-T/T-2: the in-force read takes the head row instead of the version row (M-14 shape) | all three `PositionOverrideVersionReadTests` facts, plus the tie-break fact | `Expected: 35 / Actual: 36` (edit fact); `Assert.Null() Failure … Actual: PositionOverrideConfigEntity { … AppliesFrom = 09-11-2026 … }` (reactivation fact); `Expected: 34 / Actual: 36` (tie-break); one `NullReferenceException` before I added the `NotNull` guards |
| 15041-T/T-3: `UpdateAsync` leaves `weekly_norm_hours` unchanged | `EtagCycle_CreateThenUpdate_…`, `Update_StaleIfMatch_…` | `Expected: 36 / Actual: 35`, in both |

- Under T-2 the tie-break fact also goes red, so I corrected its docstring: it said M-14 leaves it green. M-14 now trips only the earlier-date assertion.
- The facts were green before each mutation, and `git checkout -- src` restored the tree after each.
- The final pass of five classes (`SameDayTieBreak`, `PositionOverrideVersionRead`, `PositionOverrideConcurrency`, `AuditVersionTransition`, `ProfileMigration`) on the local cluster: 24 passed, 0 failed. This is local evidence only.

## Item 3: test comments
- Rewritten:
  - `PositionOverrideMergeCompletenessTests` (the summary: two rules, not three; the `:67` note)
  - `ConfigDateValidationTests` (`:581` now "another overtime threshold"; the variable `flexOnly` is now `normPeriodOnly`)
  - `WeeklyPayrollTests` (WP9)
  - `PositionOverrideValidatorTests` (header)
  - `SplitMonthPayrollTests` (the cap-100 and cap-200 sentences)
  - `DrawFingerprintTests` and `MovedAbsenceLogTests`, which now say the generator is culture-invariant
- The three TASK-15031-T history comments (`RegressionTests`, `PositionOverrideDeactivationPayrollTests`, `WeeklyTimelineCoreTests`) are rewritten without the retired term.
- `GoldenLegacyPinTests` gains the TASK-15045 regeneration paragraph.
- After this, the retirement grep over `tests` prints only the allow-listed files, the two frozen PreWaveOne fixtures, `Sprint6SecurityTests` and `Sprint7ApprovalTests` (free-text config keys), and TASK-15045's two files.

## Docker facts for CI-W2
All are CI-pending.

| Fact | Change |
|---|---|
| `ProfileMigrationTests.ProfileSettingOnlyThePlusCap_NoLegacyRows_MigratorCompletesWithNothingToDo` | added; locally green; red on `049f7a9e` |
| `SameDayTieBreakTests.OverrideEditedTwiceOnOneDate_ResolvesTheLaterWrite` | re-pinned |
| `PositionOverrideVersionReadTests`, the three renamed facts | re-pinned |
| `PositionOverrideConcurrencyTests.EtagCycle_CreateThenUpdate_VersionMonotonicallyIncreases`, `Update_StaleIfMatch_ThrowsOptimisticConcurrency` | re-pinned |
| `AuditVersionTransitionTests.PositionOverride_CreateThenUpdateThenDeactivate_AuditTransitions` | parameter swap, now writes distinct 35/36 norms |
| `SplitMonthPayrollTests`, `WeeklyPayrollTests` | comments only |

## Gate
Run after the last edit and before the commit; there were no edits between them.
- **Build:** `--no-incremental -m:2`, 0 errors, 145 warnings.
- **Unit:** 2226 of 2226. No change this cycle.
- **DemoSeed:** 203 of 203.
- **Regression `Category!=Docker`:** 219 of 219. The lock census is unchanged.
- **Golden:** no golden moved against `d57338fd`.
- **`git diff --stat d57338fd HEAD -- src tools docker frontend`:** empty.
- **`d57338fd` → `70df8d1e`:** 16 files changed, 133 insertions, 63 deletions, all under `tests`.
- **Cleanup:** the local cluster on port 55478 and both mutation worktrees are removed.

## Not built / not checked
- I never ran the Docker container versions of the facts above.
- Found, not fixed: `TxContractTests`, `PayInputsLockCensusTests` and `ConfigDateValidationTests` arm 4 still vary `normPeriodWeeks`. That field retires with TASK-15072 in W3, so they need re-pointing then.

## Shortcuts taken
None.
