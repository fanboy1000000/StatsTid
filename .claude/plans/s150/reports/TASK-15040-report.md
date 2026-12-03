*Saved verbatim by the Orchestrator on 2026-12-03, from the `data-model` agent's final message.*

TASK-15040-REPORT

Committed on branch `worktree-agent-a2803ccc6012abe9b` as `bd8c4a0c`. I did not merge or push. I touched four files: `docker/postgres/init.sql`, `PayrollExportGenerated.cs`, `RetroactiveCorrectionRequested.cs` and `PeriodCalculationResult.cs`. No test file, nothing under `docs/`. The report file in the scratchpad was not written; this message is the whole report.

## In plain words

Payroll's monthly record can now store what the engine decides about a month's flex. The database now refuses an inconsistent record, for example a leaver whose month does not close at 0. An institution can store the choice "pay 1:1 above the cap". The two export events carry the same facts, so a past month can be read from the event stream alone.

## First action

- The worktree started at `5b557e1e`, behind master. `git merge --ff-only master` moved it to `d2f86b1f`, which holds `1eb86988` and the dispatch records.
- `max_?flex_?balance` in `src/RuleEngine` prints nothing.
- Git Bash refused combined `git` commands, so I ran the greps with the Grep tool.

## What changed

- **`init.sql`, `payroll_export_records`:**
  - CREATE and the S146 segment, both carrying the columns and the CHECK.
  - Remark block rewritten at about `:4817-4870`.
  - Columns at `:4862-4871`, CHECK at `:4888-4912`.
  - Segment ADD COLUMNs and CHECK at about `:5430-5470`.
- **`init.sql:874`:** `CHECK (flex_above_cap_action IN ('FORFEIT', 'PAY_1_1'))`. It is the only place the CHECK exists; the brief's `:928` is stale.
- **`init.sql:260-262` and `:334-336`:** the six `FLEX_PAYOUT` descriptions now read `Flex above plus cap paid 1:1 (PAY_1_1 only)`. Text only (R-D52).
- **`PayrollExportGenerated.cs` and `RetroactiveCorrectionRequested.cs`:** the member block at the end of each class.
- **`PeriodCalculationResult.cs`:** the same members at the end of the class.

## The columns as built

Same text in both places. All are nullable with no DEFAULT and no precision on NUMERIC.

| Column | Type | Extra |
|---|---|---|
| `flex_cap_state` | TEXT | |
| `flex_cap_removed_hours` | NUMERIC | `CHECK (>= 0)` |
| `flex_exit_kind` | TEXT | |
| `flex_exit_date` | DATE | |
| `flex_exit_forfeited_hours` | NUMERIC | `CHECK (>= 0)` |
| `flex_exit_deficit_hours` | NUMERIC | `CHECK (>= 0)` |
| `flex_minus_cap_breach_hours` | NUMERIC | `CHECK (>= 0)` |
| `flex_daily_cap_excess_hours` | NUMERIC | `CHECK (>= 0)` |
| `flex_membership_stretches` | TEXT | |

In the segment each column is `ADD COLUMN IF NOT EXISTS`, with the inline `>= 0` CHECK where the table has one. I added the five `>= 0` CHECKs on my own judgement, because REF:186 defines the exit sums as non-negative and the others follow from their formulas.

## The CHECK as built

The name `payroll_export_records_balances_paired` is kept, with the same text in both places.

```sql
(opening_balance IS NULL AND closing_balance IS NULL AND balance_provenance IS NULL
    AND flex_cap_state IS NULL AND flex_cap_removed_hours IS NULL
    AND flex_exit_kind IS NULL AND flex_exit_date IS NULL
    AND flex_exit_forfeited_hours IS NULL AND flex_exit_deficit_hours IS NULL
    AND flex_minus_cap_breach_hours IS NULL AND flex_daily_cap_excess_hours IS NULL
    AND flex_membership_stretches IS NULL)
OR (opening_balance IS NOT NULL AND closing_balance IS NOT NULL AND balance_provenance IS NOT NULL
    AND balance_provenance IN ('LEDGER_START', 'CHAINED', 'REHIRE')
    AND flex_cap_state IS NOT NULL AND flex_cap_state IN ('NO_CAP_CONFIGURED', 'WITHIN_CAP', 'FORFEITED', 'PAID_1_1', 'OFF_SCHEME')
    AND (flex_cap_state NOT IN ('FORFEITED', 'PAID_1_1') OR COALESCE(flex_cap_removed_hours, 0) > 0)
    AND flex_membership_stretches IS NOT NULL AND flex_membership_stretches <> ''
    AND num_nonnulls(flex_exit_kind, flex_exit_date, flex_exit_forfeited_hours, flex_exit_deficit_hours) IN (0, 4)
    AND (flex_exit_kind IS NULL OR flex_exit_kind IN ('LEAVER', 'LEFT_SCHEME'))
    AND (flex_exit_kind IS DISTINCT FROM 'LEAVER' OR closing_balance = 0)
    AND (flex_exit_kind IS DISTINCT FROM 'LEFT_SCHEME'
         OR flex_exit_date <> ((make_date(year, month, 1) + INTERVAL '1 month')::date - 1)
         OR closing_balance = 0)
    AND (flex_cap_state <> 'OFF_SCHEME' OR (opening_balance = 0 AND closing_balance = 0)))
```

- **The month's last day** is `(make_date(year, month, 1) + INTERVAL '1 month')::date - 1`. The hint's `INTERVAL '1 month - 1 day'` form was not used; this form needs no interval arithmetic with a minus sign.
- **`NOT NULL` guards.** Postgres treats a CHECK that evaluates to NULL as passing, so the first draft let a ledger record with no cap state through. The probe caught it. I fixed it with the explicit `IS NOT NULL` on the cap state, and `COALESCE` on the removed hours.
- **`EXCEPTION`** is not in the vocabulary (Ruling 1). The column remark says so and that TASK-15060 adds it if W2e is built.
- **The removed hours and daily excess** are not required to be non-null in the CHECK, to keep it as REF:187 (Ruling 3). The remark says they are 0, not null, on a ledger record with a cap state.

## The stretches format

It is written on the CREATE remark block. It follows the brief's format and examples, including the day after the month and "an unset membership counts as ON".

- Each run is `<first day>..<last day> ON` or `OFF`.
- Dates are ISO and inclusive at both ends.
- Runs are in date order, joined by `"; "`.
- Runs cover the month's calendar days plus the day after, from resolved membership only.
- Employment dates are never used.
- Examples: `2026-02-01..2026-02-09 ON; 2026-02-10..2026-02-19 OFF; 2026-02-20..2026-03-01 ON`, and `2026-06-01..2026-07-01 ON`.

## The members

I used TASK-15031's exact nine names on the result and on both events. This keeps TASK-15043's mapping to the carry's "exact names". The cost is that these bare names sit beside `OpeningFlexBalance` and `FlexProvenance`. The tenth, `FlexMembershipStretches`, is prefixed to match its column.

| Member | Type | JSON (camelCase) | Null when |
|---|---|---|---|
| `CapState` | `string?` | `capState` | no flex settled |
| `CapRemovedHours` | `decimal?` | `capRemovedHours` | no flex settled; 0 whenever the state is set |
| `Exits` | `IReadOnlyList<FlexExit>?` | `exits` | the month has no exit |
| `LastExitKind` | `string?` | `lastExitKind` | no exit |
| `LastExitDate` | `DateOnly?` | `lastExitDate` | no exit |
| `ExitForfeitedHours` | `decimal?` | `exitForfeitedHours` | no exit |
| `ExitDeficitHours` | `decimal?` | `exitDeficitHours` | no exit |
| `MinusCapBreachHours` | `decimal?` | `minusCapBreachHours` | not measured; 0 within the cap |
| `DailyCapExcessHours` | `decimal?` | `dailyCapExcessHours` | no flex settled; 0 whenever the state is set |
| `FlexMembershipStretches` | `string?` | `flexMembershipStretches` | no flex settled |

- **The exit entry type** is `FlexExit` (`Date`, `Kind`, `Balance`), already in `FlexEvaluationResponse.cs`. I added no new Models file.
- **On the two events** the members are optional and non-positional. The serializer's `WhenWritingNull` leaves null members out of the JSON.
- **On `PeriodCalculationResult`** the members are also optional and carry `[JsonIgnore(WhenWritingNull)]`, as `ClippedAbsences` does.
- **The correction event** has the after-values only, with no "before" members (Ruling 2). Its remark carries the ruling's sentence about the previous event.
- **DEP-003:** no new event type, so the serializer registrations are unchanged. An event stored before this change deserialises with each new member null.

## The catalog rows

Neither event is new. Each existing row's payload keys gain the ten new members. Each event's mapper and projection are TASK-15043's by R-D52 Q4:

- `PayrollExportGenerated`
- `RetroactiveCorrectionRequested`

The Orchestrator updates `docs/operations/audit-projection-catalog.md` at the merge.

## Censuses

- **`payroll_export_records_balances_paired`** (src, tests, docker, tools):
  - **(a) mine:** `init.sql:4827, 4888, 5444, 5446`.
  - **(b) still true:** the S146 migration note at `init.sql:5473`, which is history.
  - **(b) still true:** `FlexLedgerReadRepository.cs:55`, `FlexLedgerOpening.cs:358` and `:457`, and `PayrollExportBalancesSchemaTests.cs` (the name only).
  - **(c) made false:**
    - `PayrollExportRecordRepository.cs:25` ("all null or all set") and `PayrollExportService.cs:698` are TASK-15043's.
    - `FlexLedgerReadRepository.cs:55` and `FlexLedgerOpening.cs:457` say "the three balance columns all-null or all set". That is still true but incomplete, and is TASK-15044's.
    - `PayrollExportRecordsTestSchema.cs:36` is a harness copy of the old CHECK, TASK-15040-T's.
- **`flex_above_cap_action`:**
  - **(a) mine:** `init.sql:874`.
  - **TASK-15041:** `ConfigResponses.cs:14`, `LocalAgreementProfileRepository.cs` (`:591, :662, :771`) and `ConfigResolutionService.cs:257`.
  - **TASK-15041-T:** `ProfileTestSchema.cs:92`, still `IN ('FORFEIT')`; `LocalProfileNewColumnsTests.cs`; `LocalProfileValidationTests.cs:129`; `EventStoreInTxTests.cs:177`.
  - `frontend/src` has none.
- **`new (PayrollExportGenerated|RetroactiveCorrectionRequested|PeriodCalculationResult)`:** 14 hits in 8 files, all unchanged, since the members are optional. The build proves it.

## Tests

- **Unit, 1 of 2223 fails:** `G1EventSerializerGoldenTests.Serialize_of_the_fixed_instances_of_every_event_type_equals_their_literals`.
  - **Cause:** its builder sets every optional member, so the two events' new members appear and the golden file lacks them. This is the expected red.
  - **Owner:** TASK-15040-T re-captures G1 by deleting the data file and copying the capture unedited.
  - **Not edited:** I did not touch the test or the golden file.
- **Docker facts, CI-pending, not run:**
  - **Master's tracked-month exports:** `PayrollExportService.cs:691-729` writes the balances and none of the new columns, so master's Docker export of a tracked month is refused by the CHECK until TASK-15043 merges. This is accepted (Ruling 3) and I built nothing to soften it.
  - **Seeds:** `FlexLedgerSeed.cs:40-53` and the other test seeds that write ledger records by SQL are refused by the CHECK. TASK-15040-T repairs them.
  - **Engine-side Docker facts:** TASK-15031 listed WP4, WP11 and FlexCapCrossingTests as turning red.

## Measured

- **Local PostgreSQL 16 on port 55432** in a throwaway cluster:
  - `init.sql` then `99-demo-seed.sql` both exit 0, on a fresh database.
  - `init.sql` re-run on an existing database also exits 0, which exercises the segment form.
  - The cluster is stopped and deleted.
- **Probe:** a 23-case probe passed with no mismatch. The cases:
  - **Raw records:** a raw record with all nine columns null is accepted; a raw record with a cap state or stretches is refused.
  - **Ledger records:**
    - A complete ledger record is accepted.
    - A ledger record with the cap state, the stretches or an empty stretches text missing is refused.
    - `EXCEPTION` is refused.
    - `FORFEITED` with removed hours of 0 or null is refused; `PAID_1_1` with 3 is accepted.
  - **Exits:**
    - A partial exit is refused and a bad exit kind is refused.
    - `LEAVER` closing 0 is accepted; `LEAVER` closing 5 is refused.
    - `LEFT_SCHEME` dated 30 June closing 5 is refused; closing 0 is accepted.
    - `LEFT_SCHEME` dated 9 June closing 5 is accepted.
    - `LEFT_SCHEME` on 29 Feb 2028 and 31 Dec 2026 with closing 5 are both refused.
  - **`OFF_SCHEME`:** 0/0 is accepted; closing 1 is refused.
  - **Hours:** negative hours are refused.
- **`PAY_1_1`:** I confirmed the constraint definition reads `IN ('FORFEIT','PAY_1_1')` in the live database. I did not probe an insert, because `local_agreement_profiles` needs a not-null `org_id`.
- **Build:** 0 errors / 145 warnings, matching the baseline.
- **DemoSeed:** 202. **Regression `Category!=Docker`:** 213.
- **GOLDEN-CHECK:** the diff against `d2f86b1f` prints nothing.
- **Lock census:** I moved no lock, so the 21 exclusive and 3 shared figures are unchanged. I did not re-run the census.

## Brief contradictions

1. The brief cites `init.sql:928` for the `flex_above_cap_action` CHECK. The code has it at `:874`, as the brief's contract section also says.
2. The brief says the ledger row names `PeriodCalculationResult` members "the exit list and its entry type". `FlexExit` already exists on `FlexEvaluationResponse`, so I reused it.
3. REF:187 and the engine carry read as slightly different on null rules. Where they differ I kept REF:187's text (Ruling 3) and added only `IS NOT NULL` guards that make its "state is set" and "removed hours > 0" clauses actually bite in SQL.

## Declared deviations

- **Q5 (R-D52):** I changed the six description strings. The wording is mine, so change it if you prefer other text.
- **Ruling 1:** `EXCEPTION` is left out of the vocabulary.
- **Ruling 2:** the correction event carries after-values only.
- **Ruling 3:** the CHECK stays as REF:187.
- **Hint taken:** the five `>= 0` column CHECKs, described above.

## Not built / not checked

- **Not built (not mine):** the writers (TASK-15043), the stretches reader (TASK-15044), the audit mappers (TASK-15043), `ProfileTestSchema.cs`, the profile writer and validator (TASK-15041), and the editor (TASK-15042).
- **No test file,** by design.
- **`docs/generated/db-schema.md`:** left for the Orchestrator's hand sync. Column-level `>= 0` CHECKs in the CREATE are new for this table, so check that `tools/generate_db_schema.py` handles them. Python is unavailable here.
- **Docker facts:** not run (CI-pending).
- **Parity with the harness copy:** `PayrollExportRecordsTestSchema.cs` still carries the old CHECK until TASK-15040-T repairs it.

## Found, not fixed

- The remarks `PayrollExportRecordRepository.cs:25` and `PayrollExportService.cs:698` are made incomplete by this change (TASK-15043).
- The two remarks `FlexLedgerReadRepository.cs:55` and `FlexLedgerOpening.cs:457` are made incomplete by this change (TASK-15044).
- `ProfileTestSchema.cs:92` still holds `IN ('FORFEIT')` (TASK-15041-T).

## Shortcuts taken

None.

## Gate results

- **Build:** 0 errors, 145 warnings.
- **Unit:** 2222 of 2223 pass. The one red is G1, expected.
- **DemoSeed:** 202. **Regression `Category!=Docker`:** 213.
- **GOLDEN-CHECK:** clean.
- **Local PostgreSQL step:** `init.sql` and then the demo seed, both exit 0.
