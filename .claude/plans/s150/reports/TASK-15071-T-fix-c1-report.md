TASK-15071-T-FIX-C1-REPORT

All six items are done, test-only, in commit `6ecf5c88` on top of `a6b55408`. Every changed Docker fact is green on the local PostgreSQL 16 cluster at my tip, and each F fact is red on `f31d9397`. The CI-W3 run stays the run of record. The shim was never committed, and `git diff --check` was clean.

**Items as built** (all paths under `tests/StatsTid.Tests.Regression/`)
1. **Reopen's reachable state.**
   - `Payroll/SkemaCellClearPayrollTests.cs`: `SeedMonthAsync` gained `ledgerStart`, which seeds a LEDGER_START record (0→0, `NO_CAP_CONFIGURED`, the month's own stretch). The fact now seeds September approved and unexported, and October as a ledger-start record. September is reopened, then the clear on 29 Sep answers 200 and retires the entry. There is no worklist row, and October's record is untouched. Its docstring is corrected and it is labelled F.
   - `Approval/ReopenWritesNoWorklistRowTests.cs`: October is a LEDGER_START record and November is CHAINED, with the same flex columns. The "Seeded state" paragraph and the plain-language one are corrected as the ruling says.
2. **`Worklist/WorklistResidualBlockTests.cs`.** The WR2 header now says "accepted". WR1 is labelled R, with the retired MB-6p/MB-6 and "a Monday starts a clean week" reasoning removed. Its red conditions say `15071-T/L-3` does not reach it, because its agreement case is a Monday.
3. **`Worklist/EmploymentWindowHandOffTests.cs`.** I added `StartSetFromNoneToTue30Jun2026_OnlyJulyExported_ListsNothing`, just after the June-and-July fact. It asserts the PUT's 200, one new `EmployeeEmploymentStartDateSet` event, no row, and no `BackdateWorklistRowCreated` event. It is F, and its docstring says `L-1` does not reach it (the interval `[1 Jul, 30 Jun)` is empty first). I also updated the June-and-July fact's docstring to point at it.
4. **Rename.** Class and file are now `ReopenWritesNoWorklistRowTests`, done with `git mv`. No other file named the old class.
5. **`Worklist/WorklistResidualBlockTests.cs`, trigger-level assertion.** It is now unconditional: `Assert.Equal(JsonValueKind.Null, trigger.GetProperty("recalcBlockedBy").ValueKind)`.
6. **`Payroll/LocalProfileActivationKeyTests.cs`.** Both remarks (the two former mid-week-agreement-check paragraphs) now say payroll refuses no mid-week agreement change and the planner's AlignedWindow refusal is the only one the fact observes.

**Renames (old → new)**
- `ReopenFlagsNextMonthTests` → `ReopenWritesNoWorklistRowTests` (class and file).
- `SkemaCellClearPayrollTests.ClearAfterReopen_NoWorklistRow_EarlierExportUntouched` → `ClearAfterReopen_FirstLedgerMonthExported_NoWorklistRow_ExportUntouched`.

**Cluster runs** (port 55660, fresh databases per fact, filter over the five touched classes)

| Class | At my tip | On `f31d9397` |
|---|---|---|
| `ReopenWritesNoWorklistRowTests` | 1 pass | 1 red |
| `SkemaCellClearPayrollTests` | 4 pass | 1 red (the renamed reopen fact) |
| `EmploymentWindowHandOffTests` | 13 pass | 2 red |
| `WorklistResidualBlockTests` | 4 pass | 1 red |
| `LocalProfileActivationKeyTests` | 6 pass | 0 red |

At the tip all 28 passed. On the base, 5 of 28 were red:
- `Reopen_…_OctoberAndNovemberExported_WritesNoWorklistRow` (the base had its tests overwritten with mine, same shim, `src` untouched).
- `ClearAfterReopen_FirstLedgerMonthExported_…` (the reopen wrote October's row).
- `StartSetFromNoneToTue30Jun2026_OnlyJulyExported_ListsNothing`.
- `StartSetFromNoneToTue30Jun2026_JuneAndJulyExported_…` (the June-and-July fact: red on the base, as before).
- `Resolve_Recalculated_MidWeekAgreementChange_GlobalAdmin200_…` (the WR2 fact).

The ledger-start and chained seeds were accepted by the record CHECK constraint. I ran no `L` mutations this cycle. Afterwards the base worktree was removed and the cluster stopped and deleted; `pg_ctl` printed "server does not shut down", but the data directory is gone and nothing listens on 55660. The shim files were reverted before the commit.

**Gate**
- A clean `--no-incremental -m:2` build: 0 errors, 145 warnings.
- Unit 2548, DemoSeed 203, Regression `Category!=Docker` 220.
- GOLDEN-CHECK is empty. `git diff --stat a6b55408 -- src docker tools frontend docs` is empty, so nothing is outside `tests`.

I could not do anything on the list.
