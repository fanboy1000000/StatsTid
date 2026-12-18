TASK-15071-T-FIX-C2-REPORT

All four items are done, tests only, in commit `aead15db` on top of `6ecf5c88`. The changed Docker facts are green on the local PostgreSQL 16 cluster at my tip, and the same five facts that were red in cycle 1 are red on `f31d9397`. I did not touch the read-only review worktree.

**Items as built** (paths under `tests/StatsTid.Tests.Regression/`)
1. **Whole-record snapshots taken before the reopen.**
   - `Payroll/SkemaCellClearPayrollTests.cs`: the October snapshot is taken right after seeding, before the reopen (`:267`), and compared after the reopen (`:272`) and again after the clear (`:279`).
   - `Approval/ReopenWritesNoWorklistRowTests.cs`: a new `ExportRecordsAsync` (`:140`) snapshots October and November before the reopen (`:107`) and compares after it (`:112`).
   - Both snapshots now include export id, content hash, both line sets, export time, opening and closing balance, provenance, cap state, removed and excess hours, and membership stretches. The docstrings say so (the `SkemaCellClearPayrollTests` docstring and `ReopenWritesNoWorklistRowTests.cs:32`).
2. **July-only fact standalone** (`Worklist/EmploymentWindowHandOffTests.cs`, `…_OnlyJulyExported_ListsNothing`). It asserts 30 June 2026 is a Tuesday. It asserts the stored `users.employment_start_date` is `2026-06-30`. It asserts the event's old date is none and new date `2026-06-30`, read from the payload as `none>2026-06-30`. The earlier 200, event-count, no-row and no-created-event assertions stay.
3. **`Payroll/LocalProfileActivationKeyTests.cs`.**
   - `:178` and `:236` now say "In production such a month is paid part by part (IB1 in PayrollHostRecalcBlockedTests)". The `IB2` reference is gone.
   - `:325` now says the Monday seam was chosen when a post-planning week check refused non-Monday agreement dates, that the check retired with TASK-15070, and that the date is kept.
4. **Remarks.**
   - `ReopenWritesNoWorklistRowTests.cs:44` now says "This class was".
   - `Worklist/WorklistResidualBlockTests.cs:19` now says the class ran green on a throwaway local PostgreSQL 16 cluster in TASK-15071-T and that CI is the run of record.

**Cluster runs** (port 55660, fresh databases per fact)
- **At my tip, all 28 pass:**
  - `ReopenWritesNoWorklistRowTests` 1
  - `SkemaCellClearPayrollTests` 4
  - `EmploymentWindowHandOffTests` 13
  - `WorklistResidualBlockTests` 4
  - `LocalProfileActivationKeyTests` 6
- **On `f31d9397`** (with my five test files copied in, same shim, `src` unchanged), 5 of 28 are red:
  - `ReopenWritesNoWorklistRowTests`: `Reopen_…_OctoberAndNovemberExported_WritesNoWorklistRow`
  - `SkemaCellClearPayrollTests`: `ClearAfterReopen_FirstLedgerMonthExported_NoWorklistRow_ExportUntouched`
  - `EmploymentWindowHandOffTests`: `…_OnlyJulyExported_ListsNothing` and `…_JuneAndJulyExported_ListsJuneOnly_…`
  - `WorklistResidualBlockTests`: `Resolve_Recalculated_MidWeekAgreementChange_GlobalAdmin200_StampsAnEmptyBlockList`
- **Cleanup:** I stopped and deleted the cluster (its databases went with it), removed the base worktree, and `netstat` shows nothing on 55660. The shim files were reverted before the commit, and `git diff --check` was clean.

**Gate**
- Clean `--no-incremental -m:2` build: 0 errors, 145 warnings.
- Unit 2548, DemoSeed 203, Regression `Category!=Docker` 220.
- GOLDEN-CHECK is empty, and `git diff --stat 6ecf5c88 -- src docker tools frontend docs` is empty, so nothing is outside `tests`.

I did not run the `L` mutations again this cycle, and nothing on the list was left undone.
