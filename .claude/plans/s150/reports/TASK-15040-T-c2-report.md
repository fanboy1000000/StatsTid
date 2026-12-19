*Saved verbatim by the Orchestrator on 2026-12-03, from the `test-qa` agent's final message (Step 5a cycle 2).*

TASK-15040-T-C2-REPORT

Commit `8c2bb4cd` on top of `71aa7244`, in the same worktree, signed with my own line (Claude Sonnet 5.5). Nothing is merged or pushed, and `docs/` is untouched. All five items are done. No Docker fact was run, so every Docker fact below is CI-pending. I proved the clauses by hand-run SQL on a throwaway cluster instead.

## What changed (tests only)
1. **Harness copy `PayrollExportRecordsTestSchema.cs`:**
   - The CHECK is re-copied from `init.sql`'s CREATE, unedited, including the stretches regex.
   - The class docstring now says the whole CREATE is copied text for text (the columns, their column CHECKs and the paired CHECK).
   - **Drift guard on the cluster:** `information_schema.columns`, `pg_indexes` and `pg_constraint` for the harness DDL and for `init.sql` are identical (33 lines each), so the `PayrollExportRecordsTestSchema` row of `HarnessDdlMatchesInitSqlTests` should pass.
2. **Seeds write removed hours 0 and daily excess 0:**
   - `FlexLedgerSeed.SeedAsync` and `FlexLedgerFill`'s update path now write both figures.
   - `PayrollExportBalancesSchemaTests`' insert writes both whenever a balance is set, so its facts keep refusing or accepting on the balances.
   - These are the only SQL seeds that write a ledger record. The other 35 INSERT files are raw rows (all new columns null) and are unaffected.
   - The default seed row inserts cleanly on the cluster.
3. **New clauses pinned** (below).
4. **Two stale comments fixed.**
   - `PlanInputsStageOneMembersTests.cs:84-86` now reads "FORFEIT or PAY_1_1".
   - Third doc edit: the class summary of `PayrollExportRecordCheckTests` said the paired CHECK carries a `COALESCE`. It now says "`IS NOT NULL` guards".

## Docker facts added or changed, for CI-W2
All are in `PayrollExportRecordCheckTests` (Docker, kind F, CI-pending). Each asserts SQLSTATE 23514 and the constraint `payroll_export_records_balances_paired`.

| Fact | Clause | Refused rows | Bordering accepted rows |
|---|---|---|---|
| `LedgerRecord_WithNullRemovedOrDailyExcess_RefusedByCheck` (2 rows) | item 1 | removed null; daily excess null | removed 1.50 with excess 2.25 (0/0 is the existing default fact) |
| `ExitDate_OutsideTheRecordsMonth_RefusedByCheck` (3 rows) | 2a | 31 May, 1 Jul, 9 Jun 2025, each as `LEFT_SCHEME` (closing 5) and as `LEAVER` (closing 0) | the month's first day; the last day with closing 0 |
| `OffScheme_WithAnExitOrRemovedOrExcludedHours_RefusedByCheck` (3 rows) | 2b | a full exit quartet; removed 1.00; daily excess 1.00 (balances 0/0 throughout) | `OffScheme_ZeroZero_Accepted` (existing) |
| `Breach_WhenTheMonthEndsInAnExit_RefusedByCheck_ElseAccepted` | 2c | `LEAVER` with breach 0 and with 1.50; last-day `LEFT_SCHEME` with breach 0 | `LEAVER` with a null breach; mid-month `LEFT_SCHEME` with breach 3.00; no exit with breach 0 and 2.00 |
| `Stretches_MustMatchTheFormat_NullAndMalformedRefused_WellFormedAccepted` | 2d | null (the probe's case), trailing separator, leading space, trailing space, trailing newline, two spaces before the state, lower-case `on`, join without the space, slash dates, free text, single date, lone space | two runs; a single-day run `d..d`; an `OFF` run |

Changed, not added: `ForfeitedOrPaid_WithRemovedHoursZeroOrNull_RefusedByCheck`.
- Its `FORFEITED` and `PAID_1_1` rows with null removed hours are still refused, but now by the ledger branch's not-null clause, not by a `COALESCE`.
- I rewrote its docstring and Red conditions to say so.
- Every other fact in the class already used valid defaults (removed 0, daily excess 0, valid stretches), so none needed an edit.

## Mutations, one per clause
**Method:**
- Detached worktree at `71aa7244`, outside the repo.
- Each mutation applied to `init.sql` in both places.
- Applied to a throwaway PostgreSQL 16 cluster on port 55433.
- The cluster ran all 92 rows (my SQL mirror of the facts, including the earlier ones).
- Worktree and cluster are removed.

The unmutated baseline gave 92 of 92 passing.

| Mutation | Facts red (as SQL rows) |
|---|---|
| **M-c2-1** not-null line dropped | `LedgerRecord_WithNullRemovedOrDailyExcess_RefusedByCheck` (removed, daily excess), and `ForfeitedOrPaid_WithRemovedHoursZeroOrNull_RefusedByCheck` (the two null-removed rows, which now depend on that clause) |
| **M-c2-2a** `BETWEEN` replaced by `OR TRUE` | `ExitDate_OutsideTheRecordsMonth_RefusedByCheck`: all 6 refused rows (the three dates, `LEFT_SCHEME` and `LEAVER`) |
| **M-c2-2b** `OFF_SCHEME` clause cut back to opening = closing = 0 | `OffScheme_WithAnExitOrRemovedOrExcludedHours_RefusedByCheck`: all 3 rows |
| **M-c2-2c** breach clause removed | `Breach_WhenTheMonthEndsInAnExit_RefusedByCheck_ElseAccepted`: `LEAVER` breach 0, `LEAVER` breach 1.50, last-day `LEFT_SCHEME` breach 0 |
| **M-c2-2d** regex replaced by `<> ''` | `Stretches_MustMatchTheFormat_…`: 11 shape rows |
| **M-c2-2d-null** `IS NOT NULL` before the regex dropped | `Stretches_MustMatchTheFormat_…` (the null row) and `LedgerRecord_WithoutStretches_RefusedByCheck` (the null row) |

Each has a red no other mutation produces, except M-c2-1, whose two `ForfeitedOrPaid_…` rows are a second consumer of the same clause.

**Quoted red text**, from the SQL harness. The facts themselves assert the same constraint name:
- M-c2-1: `FAIL c2 item1 removed null  expect=23514:payroll_export_records_balances_paired got=ACCEPT`
- M-c2-2a: `FAIL c2 2a LS day before  expect=23514:payroll_export_records_balances_paired got=ACCEPT`
- M-c2-2b: `FAIL c2 2b off+exit  expect=23514:payroll_export_records_balances_paired got=ACCEPT`
- M-c2-2c: `FAIL c2 2c leaver breach0  expect=23514:payroll_export_records_balances_paired got=ACCEPT`
- M-c2-2d: `FAIL c2 2d trailing newline  expect=23514:payroll_export_records_balances_paired got=ACCEPT`
- M-c2-2d-null: `FAIL c2 2d NULL  expect=23514:payroll_export_records_balances_paired got=ACCEPT`

**One caveat:** my first M-c2-2b, M-c2-2c and M-c2-2d-null patterns did not match because `init.sql` has CRLF. I rewrote them with `\r?\n` and reran, and the figures above are the reruns. Those reruns reused databases the no-op runs had already created, so the mutated segment re-applied over them. The reds show the mutation took effect.

## Measured (gate, under the lock wrapper, foreground, `-m:2`)
- **Build:** 0 errors, 145 warnings (`--no-incremental`).
- **Unit:** 2225 passed.
- **DemoSeed:** 202 passed.
- **Regression `Category!=Docker`:** 219 passed.
- **Lock census:** untouched (21 exclusive, 3 shared).
- **GOLDEN-CHECK since `71aa7244`:** nothing. Since `bd8c4a0c` the golden diff is still `G1-events.golden`, 4 lines.
- **`git diff --stat 71aa7244 HEAD -- src tools docker frontend`:** prints nothing.
- **Working tree:** clean.

## Brief contradictions
- None. The five ruled clauses are each pinned by one fact, so the "one fact per clause" count holds.

## Declared deviations
- **Item 3 asked for a mutation "per clause".** I added a sixth, the `IS NOT NULL` guard before the regex, because the probe found exactly that hole. It is a separate mutation with its own reds.
- **Bordering rows live inside each fact**, not as separate theory rows. A refusing row and its bordering accepted row therefore share one fact name. `RawRecord_WithOneNewColumnSet_RefusedByCheck` and the other cycle-1 facts are unchanged.

## Not built / not checked
- **Every Docker fact is CI-pending.** The cluster proof is by hand-run SQL, not the facts themselves.
- **The R-D53 Ruling 3 window is unchanged** from my first report. Facts that export a tracked month through the product stay red until TASK-15043 merges, because the export still writes balances without the removed-hours and daily-excess figures, so the tightened CHECK refuses them. I did not soften any of them.
- **Not enforced:** the CHECK does not enforce that stretch runs are maximal or that they cover the month plus the day after. TASK-15043's builder and TASK-15044's comparer own that. R-D57's request that TASK-15043-T compare its builder's output with `FlexLedgerSeed.DefaultStretches` is routed, not mine.

## Found, not fixed
- Nothing new.

## Shortcuts taken
- None.

Files, under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a2803ccc6012abe9b\tests\`:
- `StatsTid.Tests.Regression\Migrations\PayrollExportRecordCheckTests.cs`
- `StatsTid.Tests.Regression\Migrations\PayrollExportBalancesSchemaTests.cs`
- `StatsTid.Tests.Regression\Payroll\PayrollExportRecordsTestSchema.cs`
- `StatsTid.Tests.Regression\TestSupport\FlexLedgerSeed.cs`
- `StatsTid.Tests.Unit\Segmentation\PlanInputsStageOneMembersTests.cs`
