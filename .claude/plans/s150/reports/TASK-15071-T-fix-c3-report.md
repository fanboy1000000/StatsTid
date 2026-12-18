TASK-15071-T-FIX-C3-REPORT

All three items are done, tests only, in one commit `498a1b44` on top of `aead15db`. Both reopen facts are green on the local PostgreSQL 16 cluster at my tip, red under the task-local mutation, and red on `f31d9397`. `TransferHandOffTests` is green at my tip and red on `f31d9397`.

**Items as built** (paths under `tests/StatsTid.Tests.Regression/`)
1. **Whole-row snapshot.**
   - `Approval/ReopenWritesNoWorklistRowTests.cs:137-150`: `ExportRecordsAsync` now reads `string_agg(to_jsonb(r)::text, ';' ORDER BY r.year, r.month)` over `payroll_export_records r`. That covers every column and keeps NULLs. The before/after order and the non-empty assertion are unchanged.
   - `Payroll/SkemaCellClearPayrollTests.cs:282-285`: `ExportSnapshotAsync` uses the same query. Order is before the reopen, after the reopen, and after the clear.
   - The docstrings now say "the whole row, every column" (`ReopenWritesNoWorklistRowTests.cs:32` and `:137`, `SkemaCellClearPayrollTests.cs:245`).
2. **Remarks.**
   - `Payroll/LocalProfileActivationKeyTests.cs:89, :129, :181, :239, :286, :329`: each now says the class ran green on a throwaway local PostgreSQL 16 cluster in TASK-15071-T and that CI is the run of record.
   - `Worklist/EmploymentWindowHandOffTests.cs:317`: names both fix cycles (R-5a-179 item 3, R-5a-180 item 2).
3. **Addendum, `Organisation/TransferHandOffTests.cs:83-87` and its docstring.**
   - The control that asserted an agreement trigger on Wednesday 3 June blocks is retired, with R-D97's reason in the comment: no trigger kind derives a block after TASK-15071, and TASK-15092 removes the mechanism (R-D91).
   - The fact keeps its subject (the transfer's row and trigger) and now asserts null for both the agreement trigger and the transfer trigger.
   - Comment and docstring rewritten so they are true.
   - For TASK-15092-T: `TransferHandOffTests.cs:85-86`, the two `RecalcBlockedByForTrigger` calls, go when the function is deleted.

**Task-local mutation.**
- **Method:** a temporary SQL `UPDATE … SET flex_minus_cap_breach_hours = 1` on October's record between the first snapshot and the compare, in both facts. This is a column the old 14-column snapshot did not read. I reverted it afterwards and confirmed no `// MUT` marker is left.
- **Reopen fact:** `Assert.Equal() Failure: Strings differ … Expected: …"_cap_breach_hours": null};{"year": 2026, … Actual: …"_cap_breach_hours": 1};{"year": 2026, …`
- **Clear fact:** `Assert.Equal() Failure: Strings differ … Expected: …"flex_minus_cap_breach_hours": null} Actual: …"flex_minus_cap_breach_hours": 1}`
- I mutated one column. I did not mutate the four exit columns, `period_id` or `source`, but `to_jsonb` reads all of them by construction.

**Cluster runs** (port 55660, fresh databases per fact)

| Class | At my tip | Under the mutation | On `f31d9397` |
|---|---|---|---|
| `ReopenWritesNoWorklistRowTests` | 1 pass | red | red |
| `SkemaCellClearPayrollTests` | 4 pass | red (`ClearAfterReopen_FirstLedgerMonthExported_…`) | red (same fact) |
| `TransferHandOffTests` | 2 pass | not mutated | 1 red (`…RowWithTransferTrigger_NoBlock`) |

- The first two classes were also re-run green at the tip after reverting the mutation (5 pass).
- **Base method:** my test files copied into a detached `f31d9397` worktree with the same shim, and `src` untouched.
- **Cleanup:** I removed the base worktree and stopped and deleted the cluster. `pg_ctl` printed "server does not shut down" but the data directory is gone, and `netstat` shows nothing on 55660. The shim files were reverted before the commit, and `git diff --check` was clean.

**Gate**
- Clean `--no-incremental -m:2` build: 0 errors, 145 warnings.
- Unit 2548, DemoSeed 203, Regression `Category!=Docker` 220.
- GOLDEN-CHECK is empty, and `git diff --stat aead15db -- src docker tools frontend docs` is empty, so nothing is outside `tests`.

Nothing on the list was left undone. I ran no other Docker classes, and I did not re-run the `L` mutations this cycle.
