*Saved verbatim by the Orchestrator on 2026-12-07, from the `payroll-integration` agent's final message.*

TASK-15043-C2-REPORT

## In plain words (for the PM)

The export has a "nothing changed, nothing to do" shortcut. When a month is sent to payroll again with exactly the same lines, it returns the existing export and writes nothing. Until now that shortcut checked only the opening balance, the closing balance and where the opening came from. This stack added nine recorded flex facts, and several can change while those three stay put:
- the cap state;
- the minus-cap breach;
- the membership text.

For example, adding a minus cap can turn a "not measured" breach into 5 hours. The shortcut then answered "success" and kept the stale record, when the right answer is "this month changed, use a correction".

The shortcut now also compares the nine recorded flex facts with what this export would write. Any difference answers the existing 409 conflict, which sends the administrator to a correction, because an exported month changes only by a correction.

A test on a throwaway database proves it end to end:
- an unchanged re-send is still the shortcut;
- a changed cap state, breach, daily excess or membership text answers 409;
- on the old code, those four changed cases answered 200 with the old export.

The 409 never sends someone down a dead end: a correction can always rewrite these columns where the check can fire.

## The change
One file, `src/Integrations/StatsTid.Integrations.Payroll/Services/PayrollExportService.cs` (+87 / −25). Commit `a88ace3e` sits on `225ac6fa`; TASK-15043-T's five commits are untouched. Not merged or pushed.

- **The read.** `ReadExistingRecordAsync` (`:764-803`) now reads the nine `flex_*` columns beside the balances: the cap state, removed hours, exit kind, exit date, the two exit sums, the breach, the daily excess and the stretches. Each is read as nullable.
- **The record of a record.** A new private `RecordedFlexColumns` record struct (`:879-910`) holds the nine values, each nullable as its column is.
  - `RecordedFlexColumns.Of(RecordedFlexOutcome?)` gives exactly what the INSERT binds; all null for `null`.
  - Equality is member by member with each member's default comparer: a decimal compares as a number (`0.00` equals `0`), a string ordinally, and a null equals only a null.
  - `ExistingRecord` (`:875-877`) gains a `Flex` member of that type.
- **The compare.** `RecordedTripleMatches` is renamed `RecordedFlexMatches` (`:826-855`).
  - **Tracked:** the triple must match, and `recorded.Flex == RecordedFlexColumns.Of(flex.FlexOutcome)` (`:854`).
  - **`UNTRACKED`:** the triple must be all null, and the nine must be all null (`:848`).
  - The dated exit list is not a column and is not compared.
- **The 409.** It is the same `PayrollExportConflictException` (`:466-472`), with its sentence reworded. The new sentence is: "Employee '{id}' already has a payroll export for {yyyy-MM} with the same lines but a different flex balance or recorded flex outcome: the month's flex changed; use a correction (/api/payroll/recalculate) to amend an exported month."
- **Remarks updated:**
  - the no-op block, now `:457-465`;
  - `ExportAsync`'s summary at `:135-136` and the same-hash bullet at `:185-189`;
  - the compare's summary at `:826-840`.
- **No other file changed.**

## The dead-end analysis (point 5)
The 409's only remedy is a correction. So the compare must never refuse a month a correction cannot change. The compare runs only when the export context carries a flex-ledger write (`flex is not null`, `:466`). It meets four cases:

1. **A month with no EMPLOYED day (R-D53 Ruling 2): never reaches the compare.**
   - **Code path:** admission derives no opening (`PeriodCalculationService.cs:1090`). `FlexLedgerWriteFor` returns null (`:1201`). `/calculate-and-export` calls `ExportAsync` only when `flexWrite is not null` (`Program.cs:500-509`); a month with no EMPLOYED day has no lines, so the guard at `:501` does not throw either.
   - **The result:** the route answers 200 with the calculation and writes nothing. The record keeps its triple and nine columns, which is the same "left unchanged" rule the correction applies to that month (R-48 names the next month).
   - **Verdict:** no flex-less calculation ever reaches the compare against a record that holds an outcome, so it cannot raise an unfixable 409.
2. **`UNTRACKED` against a record that holds an outcome: impossible, and no new refusal.**
   - `UNTRACKED` means the month is before the ledger start S. A ledger record at M implies S ≤ M, because S is the first ledger month and never moves.
   - The CHECK ties the nine to the triple (all null on a raw record, set on a ledger record). So "triple all null" already implies "nine all null".
   - The old triple compare already refused a record with balances, so the new all-null requirement changes no answer.
3. **A tracked calculation against a raw record** (null triple and nine after S: a seeded case, or a database from before S147).
   - **Before and after:** the 409 is unchanged (it is `FlexLedgerHostTests.Export_RawRecordedMonth_Returns409_ExportConflict`).
   - **The remedy works:** a correction of a tracked month writes the triple and the nine (`UpdateCorrectedRecordAsync`; R-14 4a).
4. **A tracked calculation against a ledger record whose outcome differs (the new case).**
   - **What the remedy does:** a correction recalculates the month. While the month is tracked, `RetroactiveCorrectionService` builds `recordedOutcome` from its own recalculation and rewrites the nine with the triple in one UPDATE. The next re-export then matches, and is the no-op.
   - **If the month has since lost its EMPLOYED days:** it is case 1. The export never reaches the compare, and the correction leaves the record unchanged.

Two side notes:
- A tracked calculation whose flex outcome is missing (an engine contract breach) is refused before the compare, by the "carries no flex outcome" guard (`:374-384`), as a 500. That is a defect path, not a 409.
- One permissions fact that predates this change: the 409 points a LocalAdmin to `/recalculate`, which is GlobalAdmin-only (ADR-034 Consequences). The system offers a remedy; this caller cannot run it.

## Tests that assert the old sentence
- **None asserts it.** A grep for "different flex balance", "the balance changed" and "same lines but" over `tests`, `src` and `frontend/src` finds only comments.
- **A docstring cites the old wording:** `tests/StatsTid.Tests.Regression/Payroll/FlexLedgerHostTests.cs:487` ("the balance changed; use a correction"). The fact itself asserts only the status and `kind`, and it still gets 409 `payroll-export-conflict`. TASK-15043-T may update the docstring.
- **A route comment is now incomplete (not false):** `src/Integrations/StatsTid.Integrations.Payroll/Program.cs:587-589` reads "a different flex balance (S146 R-16)". It is outside my file. For the Orchestrator's comment fixes at the merge: "… a different flex balance or recorded flex outcome (S146 R-16, R-5a-139)".

## Proof on a local PostgreSQL 16 cluster (optional item)
A throwaway cluster on port 55447 ran `init.sql` (exit 0) and was stopped and deleted afterwards. The probe calls the real `PayrollExportService.ExportAsync` (real outbox, audit repository and mapper) with a zero-line month: since R-54, only a month with no lines can produce a same-hash re-export. Probe source: `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\probe15043c2\Program.cs`.

**At `a88ace3e`, 12 of 12 pass:**
- the first export records;
- an unchanged re-export answers 200 with the same export id;
- `0.00` against `0` is still the no-op (decimals compare as numbers);
- each of these answers 409 with the new sentence:
  - the cap state `NO_CAP_CONFIGURED` → `WITHIN_CAP`;
  - the breach NULL → 5.00;
  - a changed stretches text;
  - a daily excess 0 → 1.5;
  - `UNTRACKED` against the ledger record (as before);
- one export event only;
- the record is still `NO_CAP_CONFIGURED`;
- `UNTRACKED` against a raw record answers 200 and emits no event.

**On the base `225ac6fa`** (the old `PayrollExportService.cs` checked out on a fresh database, then restored): the four changed-outcome cases answer **200 with the old export id**, so the probe prints "4 FAIL". Every other case is unchanged. This change alone turns those four into 409.

## Gate figures
- **Build** (`--no-incremental`, `-m:2`, under the shared lock): 0 errors, **145** warnings.
- **Unit:** **2247 / 2247**, re-run on the final build.
- **DemoSeed:** **203 / 203**.
- **Regression `Category!=Docker`:** **220 / 220**.
- **Diff:** `git diff --stat 225ac6fa a88ace3e` names one file, `PayrollExportService.cs`. No file under `tests/`, `docs/` or `docker/` changed.
- **Commit:** `a88ace3e`, "S150 TASK-15043 c2: the same-hash re-export also compares the recorded flex outcome (R-5a-139 item 1)", signed `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. The working tree is clean.

## Where this report is
Worktree isolation refused writes to the shared checkout's `.claude/plans/s150/reports/` (that path is in the main checkout, outside my worktree, and the folder is tracked). The report is at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15043-c2-report.md`. This final message is the same text.

## For TASK-15043-T (context only)
- **The mutation spot** for "the compare reduced back to the triple": `PayrollExportService.cs:854`. Drop `&& recorded.Flex == RecordedFlexColumns.Of(flex.FlexOutcome)`; for `UNTRACKED`, drop the all-null-nine clause at `:848`.
- **What the mutation turns red:** the minus-cap and cap-state facts (and the stretches one, if built). The unchanged re-export and the `UNTRACKED` re-export stay green.
