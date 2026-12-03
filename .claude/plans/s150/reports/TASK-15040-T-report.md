*Saved verbatim by the Orchestrator on 2026-12-03, from the `test-qa` agent's final message.*

TASK-15040-T-REPORT

## Summary
The CHECK is pinned from the spec and `PAY_1_1` is accepted on the profile. G1 is re-captured with only the two export events moving. Old payloads still read. The harness copy and the two shared seeds carry the new columns. Commit `9a01175e` on `worktree-agent-a2803ccc6012abe9b`, signed with my own line (Claude Sonnet 5.5). Nothing is merged or pushed, and `docs/` is untouched.

## First action
- HEAD was `bd8c4a0c` and the tree was clean. `git log --oneline -3` printed `bd8c4a0c`, `d2f86b1f`, `1eb86988`.

## Facts added (Docker, kind F, CI-pending, for CI-W2)
| Class | Fact (rows) | Pins |
|---|---|---|
| `PayrollExportRecordCheckTests` | `RawRecord_AllNineFlexColumnsNull_Accepted`, `LedgerRecord_NoCapConfigured_OneRunStretches_Accepted`, `LedgerRecord_WithinCap_Accepted`, `LedgerRecord_LeaverWithClosingZero_Accepted`, `LedgerRecord_OffScheme_ZeroZero_Accepted` | every valid shape accepted |
| | `LeaverWithNonZeroClosing_RefusedByCheck` | M-25's fact, closing +2.50 |
| | `LeftScheme_OnTheLastDay_WithNonZeroClosing_RefusedByCheck` (30 Jun 2026, 29 Feb 2028, 31 Dec 2026) | last-day exit, non-zero closing refused |
| | `LeftScheme_OnTheLastDay_WithClosingZero_Accepted` (same 3 dates) | closing 0 accepted |
| | `LeftScheme_MidMonth_WithNonZeroClosing_Accepted` (9 Jun 2026, 28 Feb 2028) | mid-month exit, closing +5.00 accepted |
| | `OffScheme_WithNonZeroBalance_RefusedByCheck` (1/0, 0/1) | `OFF_SCHEME` with a balance refused |
| | `LedgerRecord_WithoutStretches_RefusedByCheck` (null, empty), `LedgerRecord_WithoutCapState_RefusedByCheck` | C3-R1, and the `IS NOT NULL` guard |
| | `RawRecord_WithOneNewColumnSet_RefusedByCheck` (9 rows, one per column) | raw record with any new column set |
| | `ForfeitedOrPaid_WithRemovedHoursZeroOrNull_RefusedByCheck` (4), `ForfeitedOrPaid_WithRemovedHours3_Accepted` (2) | the `COALESCE`, and removed hours 3.00 |
| | `ExitQuartet_PartlySet_RefusedByCheck` (5 shapes) | quartet comes together |
| | `CapState_OutsideTheVocabulary_RefusedByCheck` (`PAYOUT`, `within_cap`), `ExitKind_OutsideTheVocabulary_RefusedByCheck` (`QUIT`) | vocabulary |
| | **`ExceptionCapState_IsRefused_UntilTheExceptionWorkAddsIt`** | R-D53 Ruling 1. TASK-15061-T searches for this name and reverses it. |
| | `HourColumn_NegativeIsRefused_ZeroIsAccepted` (5 columns) | the five `>= 0` column CHECKs. A negative value refuses on `payroll_export_records_<col>_check`. |
| `ProfileFlexAboveCapActionCheckTests` | `FlexAboveCapAction_Pay11_IsAccepted` | DV-12, `PAY_1_1` accepted |
| | `FlexAboveCapAction_ForfeitAndUnset_StillAccepted` (kind R) | `FORFEIT` and null still accepted |
| | `FlexAboveCapAction_OutsideTheVocabulary_IsRefused` (`PAYOUT`, `pay_1_1`) | 23514 on `local_agreement_profiles_flex_above_cap_action_check` |

- The 29 Feb 2028 and 31 Dec 2026 rows pin the last-day computation R-D56 asked for.
- Each refusal asserts SQLSTATE 23514 and the constraint name.
- Each fact's docstring carries its Red conditions.

### Existing Docker facts re-pinned
- **`PayrollExportBalancesSchemaTests`:** its `InsertAsync` now writes a cap state and stretches whenever any balance is set. Without that, the old facts would refuse for the wrong reason.
  - Changed by this: `Balances_AllNull_Accepted`, `Balances_AllSet_Accepted` (3), `Balances_Partial_Rejected23514` (6) and `Balances_UntrackedProvenance_Rejected23514` (4).
  - Unchanged: the two segment facts. The upgrade segment never drops the nine columns, and its test row has no balances.
- **`HarnessDdlMatchesInitSqlTests`, row `PayrollExportRecordsTestSchema`:** the harness DDL is now `init.sql`'s CREATE text copied unedited.

### Local facts added
- `PayrollExportRecordCheckInitSqlTextTests` (1): the CHECK body is identical in the CREATE and in the segment. No such fact existed.
- `S150FlexRecordMembersStoredReadTests` (2, Unit): the old export and correction G1 lines, copied as literals, read with all ten new members null.
- `FlexLedgerSeedDefaultStretchesTests` (5): the default stretches text, including December rolling into the next year and a `th-TH` culture row.

## Proved locally on a throwaway cluster
- **Method:** PostgreSQL 16, port 55433, built from `init.sql`. I ran every row of both CHECK classes by hand as SQL, then stopped and deleted the cluster.
- **Result:** 56 of 56 rows matched their expectation. That covers the whole CHECK class and the three profile facts (`FlexAboveCapAction_*`).
- **Drift guard:** `information_schema.columns`, `pg_indexes` and `pg_constraint` for the harness DDL and for `init.sql` came out identical, so the `PayrollExportRecordsTestSchema` row of `HarnessDdlMatchesInitSqlTests` should pass.
- **Not run:** the facts themselves (Testcontainers needs Docker), so every Docker fact is CI-pending.

## The G1 diff
Only 4 lines move: `PayrollExportGenerated`, `RetroactiveCorrectionRequested` and their `#nulls` lines (`G1-events.golden:107-108`, `:141-142`). I deleted the data file, ran the fact and copied the capture unedited.
- **Full lines, keys added:** exactly the ten members. `capState`, `capRemovedHours`, `exits`, `lastExitKind`, `lastExitDate`, `exitForfeitedHours`, `exitDeficitHours`, `minusCapBreachHours`, `dailyCapExcessHours`, `flexMembershipStretches`. No key was removed from either full line. This is P-5's W2c cell and DV-3.
- **Shifted values:** the values of existing members also change. `GoldenInstanceFactory` visits members in name order with a running counter, so adding members renumbers the draws after them. This is the factory, not a shape change.
- **`#nulls` flips** (alternation, listed under G1-R):
  - `PayrollExportGenerated#nulls`: `flexProvenance` becomes present and `manifestId` absent.
  - `RetroactiveCorrectionRequested#nulls`: `idempotencyToken` becomes present and `flexProvenance` absent.
  - The new members present or absent in each follow the alternation.
- No other line moved. G4 was not touched.

## Census
- **`INSERT INTO payroll_export_records`:** 37 files. Of the 37, the only files that write balances are:
  - edited through the shared helper: `FlexLedgerSeed.cs`;
  - edited directly: `PayrollExportBalancesSchemaTests.cs`.
  - The other 35 write raw rows (balances null, all new columns null) and are unchanged. `FlexLedgerHostHarness.cs:468`, the one I opened, is `source = 'EXPORT'` with no balances.
- **`opening_balance|balance_provenance`:** 11 files.

| File | Classification |
|---|---|
| `FlexLedgerSeed.cs`, `PayrollExportBalancesSchemaTests.cs`, `PayrollExportRecordsTestSchema.cs` | edited |
| `TeamOverviewAggregateTests`, `LeaverHrOnlySupport`, `FlexLedgerHostHarness`, `RecalculateDepartedSelfTests` | seed through `FlexLedgerSeed`, so they inherit the default; no edit |
| `PayInputsLockRaceTests`, `PayrollRecordCoverageTests`, `FlexLedgerHostTests` (comment only), `DemoWorldPayRun` | read-only; unchanged |

- **`balances_paired`:** 12 hits in two files. `PayrollExportBalancesSchemaTests` is re-pinned, and the harness DDL line is re-mirrored.
- **`FlexLedgerSeed` callers:**
  - `SeedAsync` is called from 12 files: `RejectedMonthVisibilityTests`, `TeamOverviewAggregateTests`, `FlexBalanceReadTests`, `LeaverHrOnlySupport`, `FlexLedgerHostHarness`, `PositionOverrideDeactivationPayrollTests`, `Qual284PayrollFixture`, `Qual284RegisterExampleTests`, `RecalculateDepartedSelfTests`, `SplitMonthPayrollTests`, `WeeklyPayrollTests`, and `PayrollHostWeeklyTests` (through `FlexLedgerFill`).
  - No caller needed an edit.
  - None of those files writes `employee_hr_facts`, so no fact changes membership and then seeds a record.
- **Seed text:** `SeedAsync` and `FlexLedgerFill` default to `NO_CAP_CONFIGURED` and `FlexLedgerSeed.DefaultStretches(month)`. For June 2026 that is `2026-06-01..2026-07-01 ON`, and for December `2026-12-01..2027-01-01 ON`. They are formatted culture-independently. Optional `capState` and `stretches` parameters are added.
- Each edit carries `// S150 TASK-15040 (REF:187):`.

## R-D48's 14 facts
No fact's value changes, and none writes a ledger record by SQL.
- **Seeds:** the facts that call `FlexLedgerSeed` are the sibling facts `Flex_TwoMonths_…`, `Flex_SplitAfterWeek1_…` and `Flex_AcToDepartmentHead…`. They inherit the default without an edit.
- **Rename:** `Leaver_LastDayWed30Sep_PaysNoOvertime_SeptemberFlexPlus480` is now `Leaver_LastDayWed30Sep_PaysNoOvertime_SeptemberClosesAtZero_Forfeits480` in the tree. The other 13 names are as the brief gave them.
- **Window:** the figures are unchanged, but a fact that exports a tracked month through the product is in the window below.

## Mutations
- **M-25:** the `LEAVER`-closing clause removed in both places.
  - **Expected red:** `LeaverWithNonZeroClosing_RefusedByCheck`.
  - **Unique red:** it is the only fact in any suite that inserts a `LEAVER` with a non-zero closing, so no other CI-M2 mutation produces it. The other exit facts use `LEFT_SCHEME` or `OFF_SCHEME`.
  - **Proved on the cluster:** with the clause deleted, 55 of 56 rows pass and the failing row is that one (`expect=23514:payroll_export_records_balances_paired got=ACCEPT`). The Orchestrator runs the real fact in CI-M2.

All of these ran in a detached worktree at `9a01175e`, removed and pruned afterwards.

| Id | Change | Red |
|---|---|---|
| 15040-T/L-1 | `'PAID_1_1'` dropped from the segment's vocabulary only (`init.sql:5456`) | `The_paired_CHECK_reads_the_same_in_the_CREATE_and_in_the_segment`: `Assert.Equal() Failure: Strings differ` (`Expected …'FORFEITED', 'PAID_1_1', 'OFF_SCHEM…`, `Actual …'FORFEITED', 'OFF_SCHEME') AND…`) |
| 15040-T/L-2 | `PayrollExportGenerated.Exits` defaulted to an empty list | `A_PayrollExportGenerated_stored_before_…`: `Assert.Null() Failure: Value is not null`, `Actual: []` |
| 15040-T/L-3 | `RetroactiveCorrectionRequested.CapState` defaulted to `"NO_CAP_CONFIGURED"` | `A_RetroactiveCorrectionRequested_stored_before_…`: `Assert.Null() Failure`, `Actual: "NO_CAP_CONFIGURED"` |
| 15040-T/L-4 | `DefaultStretches` formatted without the invariant culture | `The_text_does_not_depend_on_the_machines_culture`: `Expected: "2026-06-01..2026-07-01 ON"`, `Actual: "2569-06-01..2569-07-01 ON"`; the other 4 rows pass |

L-2 and L-3 were applied together in one run. Each fact went red on its own edit.

## Measured
- **Build:** 0 errors and 145 warnings (`--no-incremental`).
- **Unit:** 2225 passed (2223 plus my 2). G1 is green again.
- **DemoSeed:** 202 passed.
- **Regression `Category!=Docker`:** 219 passed. That is 213 plus 1 text-identity fact plus 5 seed-default rows.
- **Lock census:** I moved no lock, so the static census figures (21 exclusive, 3 shared) are unchanged. The local census facts pass inside the 219.
- **GOLDEN-CHECK:** lists only `G1-events.golden`, 4 lines.
- **`git diff --stat bd8c4a0c HEAD -- src tools docker frontend`:** prints nothing.

## Brief contradictions
- **Item 4's kind:** the brief calls the old-payload fact kind R. It names members TASK-15040 creates, so by Block A it is kind N, and its red is L-2 and L-3, not a revert. I labelled it N in its docstring.
- **Stale count:** the brief says 37 files insert records and 11 write balances. Both counts are correct, but only 2 of the 37 write balances (above).
- **`init.sql:928`:** the brief's stale line for the profile CHECK. It is at `:874`, as TASK-15040's report says.

## Declared deviations
- **No renames.**
- **Empty stretches refused:** `LedgerRecord_WithoutStretches_RefusedByCheck` includes an empty text. This is not in REF:187's wording; TASK-15040 built `<> ''`. I judged an empty text to carry no stretch, but if the Orchestrator reads REF:187 as "any non-null value", drop that row.
- **Extra pins beyond the brief:** the 28 Feb 2028 mid-month row, the lower-case vocabulary rows, `FORFEIT` and null on the profile, and `FlexLedgerSeedDefaultStretchesTests`.
- **One container per class:** both new Docker classes share one container through `IClassFixture`. The sibling class starts one container per fact.

## Not built / not checked
- **Every Docker fact above is CI-pending.** The cluster proof is by hand-run SQL, not the facts.
- **The R-D53 Ruling 3 window.** I did not soften these and re-pinned none. A fact that exports a tracked month through the product writes balances without the new columns, so the CHECK refuses it (23514) until TASK-15043 merges. I could not run Docker, so the list is not proven per fact. Known:
  - WP4, WP11 and `FlexCapCrossingTests` (TASK-15031's and TASK-15040's reports);
  - the R-D48 facts that export through the host: `WeeklyPayrollTests`, `SplitMonthPayrollTests` and `SplitMonthHostTests`, `PayrollHostRealEngineTests.CalculateAndExport_October_…`, and `TransferPayrollNormTests.PureTransferSplit_…`.
  - Candidate files whose facts export a first tracked month (from a grep, not proven): `FlexLedgerHostTests`, `FlexLedgerRaceTests`, `FlexLedgerStaleChain*`, `FlexLedgerCase3aHostTests`, `PayrollHost*`, `Retroactive*`, `Qual284*`, `Leaver*`, `EmploymentWindow*`, `Dated*`, `Manifest*`, `Skema*`.
  - **Cause for all:** `PayrollExportService.cs:691-729` writes the balances and none of the new columns.
- **Not built:** a `FORFEITED` or `PAID_1_1` seed parameter set (`FlexLedgerSeed` takes `capState` but not removed hours, so those states need an inline insert).

## Found, not fixed
- **`PayrollExportRecordsTestSchema.cs` docstring:** it still says its columns mirror `init.sql` only for the S146 ones. I edited the DDL, not the class summary. The edit is outside the task's wording, and I left it.
- **No new defects:** the remarks that went stale (`PayrollExportRecordRepository.cs:25`, `PayrollExportService.cs:698`, `FlexLedgerReadRepository.cs:55`, `FlexLedgerOpening.cs:457`, `ProfileTestSchema.cs:92`) are already routed in R-D56. I did not touch them.

## Shortcuts taken
None.

## Gate results
- **Build:** 0 / 145.
- **Unit:** 2225 passed.
- **DemoSeed:** 202 passed.
- **Regression `Category!=Docker`:** 219 passed.
- **GOLDEN-CHECK:** G1 only.
- **Source diff:** empty.

Files are in `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a2803ccc6012abe9b\tests\`:
- `StatsTid.Tests.Regression\Migrations\PayrollExportRecordCheckTests.cs`
- `StatsTid.Tests.Regression\Migrations\ProfileFlexAboveCapActionCheckTests.cs`
- `StatsTid.Tests.Regression\Migrations\PayrollExportBalancesSchemaTests.cs`
- `StatsTid.Tests.Regression\Payroll\PayrollExportRecordsTestSchema.cs`
- `StatsTid.Tests.Regression\TestSupport\FlexLedgerSeed.cs`
- `StatsTid.Tests.Regression\TestSupport\FlexLedgerSeedDefaultStretchesTests.cs`
- `StatsTid.Tests.Unit\Serialization\Goldens\G1-events.golden`
- `StatsTid.Tests.Unit\Serialization\S150FlexRecordMembersStoredReadTests.cs`
