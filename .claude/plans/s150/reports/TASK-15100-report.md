TASK-15100-REPORT

Both facts are re-pinned and committed as `ad907772` (parent `15c37767`). Both pass on the local PostgreSQL 16 cluster. Both fail on the parent and under the mutation. Both classes are Docker-gated, so CI-W4 still has to read them by name; they are not CI-green yet.

**HEAD at start:** `5b557e1e`, with no commits of my own, so I ran `git reset --hard 15c37767`. I did not fetch, pull, merge or rebase.

**Diff** (2 files, +40/−18, only `tests/StatsTid.Tests.Regression/Performance/`):
- **`ConfigPublishTimingTests.cs`:**
  - Added `ReachedMonths = 3`, with a remark that OK24 ends 31 March and April is OK26's.
  - The total is now `Persons * ReachedMonths` (900), and the per-month loop runs January to March.
  - I added an April-zero assertion.
  - The printed line now carries `reachedMonths=3`.
- **`PayInputsLockTimingTests.cs`:** the same constant, the 900 total, the April-zero assertion and `reachedMonths=3` in the line. Everything the fact measures about the lock and the waiting exports is untouched.
- **Docstrings** now say 900, reach January to March, and carry the dated note (the count was 1,200 before TASK-15071, S150 W3, AC-3.5).
- Both changed expectations carry a `// S150 TASK-15100:` remark.
- Fact names are unchanged.
- I re-anchored the line numbers at base: the constant at `:45`, the assertions at `:94-103`, `:170`, `:176`.

**Local runs.** All on a fresh `initdb` cluster on **port 55661**, one database per run via the connection shim, with the shim reverted afterwards. Every `dotnet` call went through `orch-locked.sh`.
- **Green at tip.**
  - I ran both whole classes: 5 tests, all passed.
  - `LargeCentralPublish_RowCountAndHold_Recorded` printed `persons=300 exportedMonths=4 reachedMonths=3 rowsLanded=900 publishWallClockMs=1595`.
  - `LargePublishWhileExportsWait_Recorded` printed `… reachedMonths=3 waitingExports=5 rowsLanded=900 publishFromReleaseToAnswerMs=4009 …`.
- **Red on the parent** (`15c37767`'s versions of the two files, with src clean).
  - Both facts fail with `Expected: 1200, Actual: 900`.
  - The printed lines show `rowsLanded=900`.
- **Red under the mutation.** In `HrBackdateWorklistRepository.cs`'s `SelectExportedMonthsAsync`, `hi` became `toExclusive + 7 days` for a bounded interval, which restores April.
  - Both facts fail with `Expected: 900, Actual: 1200`.
  - Reverted with `git checkout -- src`; not committed.
- **Teardown.** The cluster is stopped and deleted, and port 55661 gives "no response". I never touched 5432 or 55660.

**Gate.**
- Build with `-m:2`: 0 errors, 145 warnings.
- Unit 2501/2501, DemoSeed 203/203, Regression `Category!=Docker` 224/224.
- GOLDEN-CHECK (`15c37767..HEAD`) prints nothing.
- RETIRE-CHECK prints 8 files, none of them mine and all unchanged from the parent:
  - `LocalAgreementProfileMigrator.cs`
  - `EndExclusiveMigrationTests.cs`
  - `LegacyProfileSchema.cs`
  - `ProfileMigrationTests.cs`
  - `RoleConfigOverrideRetiredMemberTests.cs`
  - `CalculationResultRetiredMemberTests.cs`
  - two `PreWaveOne` JSON files
- I did not compare these to the allow-list in `TASK-15081.md`.
- The tree is clean after the commit.

**Found, not fixed:**
- **The April-zero assertion was not observed failing on its own.** Under the mutation the total assertion (900) fails first, so the April-zero line is never reached. It is therefore proven by reading, not by a run. Fix: none needed. If you want it observed, run the mutation with the total assertion temporarily moved after it (about 5 minutes).
- **The TestFixtures shim reappeared.** After I reverted `TestFixtures.cs`, it showed as modified again. A background shim command from my setup (task `bfmhvvcac`) most likely re-ran late. The gate build may therefore have included the shim; it changes no counts. I reverted it again before finishing, and it is not in the commit (the commit touches only the two Performance files).
- **No other facts with the stale 1,200 expectation.** A grep over `Performance/` for `1,200`, `1200` and `ExportedMonths *` found only my own notes. I did not search the other test folders beyond the RETIRE-CHECK pattern.
- **Minor.** `ConfigPublishTimingTests.cs:29` is now a long line after my edit. I did not re-wrap it (about 1 minute).

**Not built / not checked:** no CI run, as ruled. Nothing under `src/` is committed.
