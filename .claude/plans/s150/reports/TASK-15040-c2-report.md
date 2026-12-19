*Saved verbatim by the Orchestrator on 2026-12-03, from the `data-model` agent's final message (Step 5a cycle 2).*

TASK-15040-C2-REPORT

Committed as `71aa7244` on top of `9a01175e`. I did not merge or push, and touched no test file. All four R-5a-132 items are done, and no clause had to be left out: every valid TASK-15031 outcome is still accepted.

## In plain words

The database now refuses more records that no valid engine run can produce. A tracked month must carry both its removed-hours and daily-excess figures, even when both are 0. The stretches text now has exactly one allowed spelling, enforced as a pattern check, so the producer and the later comparer cannot disagree.

## What changed

- **`init.sql`, `payroll_export_records`:**
  - The CHECK, in both places (CREATE at about `:4899` and the S146 segment at about `:5466`), with the same text. I diffed the two blocks and they are identical apart from the wrapper lines.
  - The CREATE remark block.
  - The stretches format on the column remark.
- **`PeriodCalculationResult.cs`:** the `FlexMembershipStretches` remark carries the full format.
- **`RetroactiveCorrectionRequested.cs`:** item 4 added to the five summaries at `:116, :119, :122, :125, :128` (`LastExitKind`, `LastExitDate`, `ExitForfeitedHours`, `ExitDeficitHours`, `MinusCapBreachHours`).

## The CHECK, as built

```sql
CONSTRAINT payroll_export_records_balances_paired CHECK (
    (opening_balance IS NULL AND closing_balance IS NULL AND balance_provenance IS NULL
        AND flex_cap_state IS NULL AND flex_cap_removed_hours IS NULL
        AND flex_exit_kind IS NULL AND flex_exit_date IS NULL
        AND flex_exit_forfeited_hours IS NULL AND flex_exit_deficit_hours IS NULL
        AND flex_minus_cap_breach_hours IS NULL AND flex_daily_cap_excess_hours IS NULL
        AND flex_membership_stretches IS NULL)
    OR (opening_balance IS NOT NULL AND closing_balance IS NOT NULL AND balance_provenance IS NOT NULL
        AND balance_provenance IN ('LEDGER_START', 'CHAINED', 'REHIRE')
        AND flex_cap_state IS NOT NULL AND flex_cap_state IN ('NO_CAP_CONFIGURED', 'WITHIN_CAP', 'FORFEITED', 'PAID_1_1', 'OFF_SCHEME')
        AND flex_cap_removed_hours IS NOT NULL AND flex_daily_cap_excess_hours IS NOT NULL
        AND (flex_cap_state NOT IN ('FORFEITED', 'PAID_1_1') OR flex_cap_removed_hours > 0)
        AND flex_membership_stretches IS NOT NULL
        AND flex_membership_stretches ~ '^[0-9]{4}-[0-9]{2}-[0-9]{2}\.\.[0-9]{4}-[0-9]{2}-[0-9]{2} (ON|OFF)(; [0-9]{4}-[0-9]{2}-[0-9]{2}\.\.[0-9]{4}-[0-9]{2}-[0-9]{2} (ON|OFF))*$'
        AND num_nonnulls(flex_exit_kind, flex_exit_date, flex_exit_forfeited_hours, flex_exit_deficit_hours) IN (0, 4)
        AND (flex_exit_kind IS NULL OR flex_exit_kind IN ('LEAVER', 'LEFT_SCHEME'))
        AND (flex_exit_date IS NULL
             OR flex_exit_date BETWEEN make_date(year, month, 1) AND ((make_date(year, month, 1) + INTERVAL '1 month')::date - 1))
        AND (flex_exit_kind IS DISTINCT FROM 'LEAVER' OR closing_balance = 0)
        AND (flex_exit_kind IS DISTINCT FROM 'LEFT_SCHEME'
             OR flex_exit_date <> ((make_date(year, month, 1) + INTERVAL '1 month')::date - 1)
             OR closing_balance = 0)
        AND (flex_cap_state <> 'OFF_SCHEME'
             OR (opening_balance = 0 AND closing_balance = 0
                 AND flex_cap_removed_hours = 0 AND flex_daily_cap_excess_hours = 0
                 AND flex_exit_kind IS NULL))
        AND (flex_minus_cap_breach_hours IS NULL
             OR (flex_exit_kind IS DISTINCT FROM 'LEAVER'
                 AND flex_exit_date IS DISTINCT FROM ((make_date(year, month, 1) + INTERVAL '1 month')::date - 1))))
)
```

The five column-level `>= 0` CHECKs are unchanged. Clause mapping:

- **Item 1:** the `flex_cap_removed_hours IS NOT NULL AND flex_daily_cap_excess_hours IS NOT NULL` line. The `COALESCE` on removed hours is gone, since the guard makes it redundant.
- **Item 2a, 2b, 2c:** the exit-date `BETWEEN`, the `OFF_SCHEME` clause (now also requiring removed 0, excess 0 and no exit), and the final breach clause.
- **Item 2d:** the anchored regex. It replaces the old `<> ''` test, which it subsumes.

## Checked against TASK-15031's outcomes

- **(a) Exit date in the month:** engine exits are stretch-end days inside the evaluated period, so it holds.
- **(b) `OFF_SCHEME`:** the report says no cap test and no exit, removed 0, excess 0, closing equal to opening. The CHECK already required 0/0, so it holds.
- **(c) Breach null when the month ends in an exit:**
  - The report says the breach is read only at the month-end test, and an exit records a deficit, never a breach.
  - A `LEAVER` is always the last stretch.
  - An exit dated the month's last day is by construction the last stretch.
  - A mid-month `LEFT_SCHEME` followed by a later stretch can carry a breach, and the CHECK allows it.
- **(d) Stretches regex:** it accepts the brief's examples, a single day written `d..d` and the seed default.

## NULL hazard found by the probe

`NULL ~ pattern` is NULL, and a NULL branch passes a CHECK. A ledger row with no stretches was accepted until I put `flex_membership_stretches IS NOT NULL` back in front of the regex. That is the same mistake as the first-cycle cap-state hole. The second probe run proved the fix.

## Stretches format on the remarks

The `init.sql` column remark and the `PeriodCalculationResult.cs` remark both state:
- maximal runs;
- `d..d` for a single day;
- `yyyy-MM-dd`, Gregorian, culture-invariant, inclusive;
- exactly one space before `ON` or `OFF`;
- runs joined by `"; "`, with no leading or trailing separator or whitespace;
- the month's days plus the day after, from resolved membership only.

The `init.sql` remark also says the CHECK enforces the shape, not maximality or the covered dates.

## Proof on the local cluster

PostgreSQL 16 on port 55432, throwaway cluster, stopped and deleted afterwards.
- **Applied:** `init.sql` exit 0, `init.sql` again exit 0, then `99-demo-seed.sql` exit 0. The constraint count is 1 after the re-run.
- **Probe:** 53 cases, every one matching its expected result, including the second run after the NULL fix. I wrote one new probe file that restates the earlier 23 cases and adds the rest.
  - **Earlier 23, restated:**
    - Raw record: all-null accepted; a raw record with a cap state or with stretches refused.
    - Ledger record: no cap state, no stretches, empty stretches and `EXCEPTION` refused; `FORFEITED` with removed 0 refused, with removed 3 accepted; `PAID_1_1` with removed 3 accepted.
    - Exits: a partial exit refused; `LEAVER` closing 0 accepted and closing 5 refused; `LEFT_SCHEME` on 30 June closing 5 refused and closing 0 accepted; `LEFT_SCHEME` on 9 June closing 5 accepted; a bad exit kind refused.
    - Month boundaries and `OFF_SCHEME`: 29 Feb 2028 closing 5 refused, 28 Feb 2028 closing 5 accepted, 31 Dec closing 5 refused; `OFF_SCHEME` 0/0 accepted and closing 1 refused; negative hours refused.
  - **Both ways on the new clauses:**
    - Hours: removed null and daily excess null each refused; `OFF_SCHEME` with removed 1, excess 1 or an exit each refused.
    - Exit date: previous year, the day before the month and the day after the month each refused; the 1st of the month accepted.
    - Breach: `LEAVER` with a breach refused; `LEFT_SCHEME` on the last day with a breach refused (including breach 0); a mid-month `LEFT_SCHEME` with breach 3 accepted; no exit with breach 0 or 2 accepted; `LEAVER` with a null breach accepted.
    - Stretches text:
      - Accepted: two runs, and a single-day run.
      - Refused: a trailing separator, a leading space, trailing whitespace, a trailing newline, two spaces before `ON`, lowercase `on`, a join without the space, slash dates, free text `s`, a single date with no range, and an empty string or a lone space.

## Gate

- Build with `--no-incremental`: 0 errors, 145 warnings. The first incremental build printed 0 warnings only because it did not recompile the dependants.
- Unit 2225, DemoSeed 202, Regression `Category!=Docker` 219: all pass.

## Left for TASK-15040-T

No local test fails, because the Docker facts do not run here. These will be refused by the tightened CHECK in CI until TASK-15040-T repairs them:
- `FlexLedgerSeed.cs`: `SeedAsync` at `:66`, and the update path at `:116`, write the cap state and stretches but not the two hour columns. `DefaultStretches` already matches the regex.
- `PayrollExportBalancesSchemaTests.cs:60`: its insert names the cap state and stretches without the two hours.
- The harness copy `PayrollExportRecordsTestSchema.cs` still carries the old CHECK text.
- `PayrollExportRecordCheckTests`: the removed-hours-NULL `FORFEITED` rows now fail on the not-null clause rather than the coalesce, so the expectations and remarks at `:326-328` need revisiting. The ruling's item 5 lists the new refusing facts.

## Not built / not checked

- I did not run the Docker facts.
- The CHECK does not enforce maximality of the runs or that the dates cover the month plus the day after. That is TASK-15043's builder and TASK-15044's comparer, and the remark says so.
- Items routed to the Orchestrator and the W2c briefs: `ADR-017:92` and the rest of the ruling's routed list.

## Found, not fixed

Nothing new beyond the test-side list above. No shortcuts taken.
