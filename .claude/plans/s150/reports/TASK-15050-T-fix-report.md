*Saved verbatim by the Orchestrator on 2026-12-08, from the `test-qa` agent's final message (run on Opus, R-5a-138).*

TASK-15050-T-FIX-REPORT

## In plain words
- **The shared day table** gains two optional fields, so a row can say what a day's norm is and what the institution's daily flex cap is.
  - The norm differs from the planned hours only under office hours.
  - The screen, the engine and the vacation counter are all tested against this table.
- **Four new rows:**
  - an office-hours customary day with nothing typed: +0.60, not blank;
  - the same at half time: +0.05;
  - a 15-hour day under a 13-hour cap: +5.6 on the flex scheme, and an uncapped +7.6 off it.
- **The engine's lane** now builds each row's configuration from those inputs and lets the engine settle the day, so payroll's own cap rule decides the figure.
- **Four new database facts** cover the cap the month read now serves:
  - served on every covered day, weekend and holiday included;
  - a mid-month change serves the old value before and the new one from its day;
  - null when no cap is set;
  - null on a day no record covers.
- **Every new fact** was shown red by a named mutation.
- **Results:** all green, locally and on a throwaway PostgreSQL 16 cluster. Nothing under `src/` was touched.

## Commits
On the stack's branch, on top of `68e6a3bf`, with nothing under `src/`, `frontend/` or `docs/`:

1. **`1ac4b35b` (the table, its own commit):**
   - `day-allocation-cases.json`;
   - three lines in `DayAllocationCaseTableTests`. These narrow `Table_HoldsTheW2dRows_WithTheirW2dInputs` to the six W2d rows. Without them, the new rows' own custom and off-scheme inputs would turn that existing check red. The commit is therefore not table-only.
2. **`497cc357` (the C# side).**

## Each row's derivation
All rows are at fraction 1.0 in the table.

**(a) `office-hours-whole-day-custom-empty`**
- **Inputs:** `planned` 8.00, `norm` 7.40, `customHours` 8.00, nothing typed.
- **Rule:** under office hours a day of paid absence is credited the 08:00-16:00 window, 8.00 (ADR-043 D2, provisional item 14). The norm stays 37 / 5 = 7.40 (D1). A whole paid custom is credited as the day planned (D9). A day whose known custom hours fill the planned day is never skipped (R-5a-144 item 2).
- **Result:** credit min(8.00, 8.00 − 0) = **8.00**. Difference 0 + 8.00 − 7.40 = **+0.60**.

**(b) `office-hours-whole-day-custom-empty-half-time`**
- **Inputs:** `planned` 3.75, `norm` 3.70, `customHours` 3.75.
- **Rule:** the 08:00-15:30 window is 450 min, and 450 × 0.5 / 60 = 3.75. The norm is round(37 × 0.5 / 5, 2) = 3.70.
- **Result:** credit **3.75**. Difference **+0.05**.

**(c) `over-the-daily-cap-on-flex-scheme`**
- **Inputs:** 15.0 h worked (06:00-21:00), cap 13, planned and norm 7.4.
- **Rule:** a flex-scheme day counts at most its configuration's daily cap of worked hours (`FlexBalanceRule`'s documented rule; ADR-043 D6; R-D54; R-5a-144 item 3). The cap does not change the room.
- **Result:** credited **0**. Difference min(15.0, 13) − 7.4 = **+5.6**.

**(d) `over-the-daily-cap-off-scheme`**
- **Inputs:** as (c), but off the flex scheme.
- **Rule:** payroll neither caps nor totals a day off the scheme (S1-6).
- **Result:** the screen shows 15.0 − 7.4 = **+7.6**, marked not flex.

**What the schema note now says:**
- `norm` defaults to the row's `planned`; the cap defaults to none.
- On a flex-scheme day the difference is min(worked, cap) + credits + the hours unpaid leave takes off the norm − norm. Off the scheme, worked is not capped.
- Neither field touches the room or the credits.

## Each fact and its kind
**Unit, `DayAllocationCaseTableTests` (+13)**
- **The three theories over the four new rows (+12), kind N.** `ConfigFor(row)` builds each row's configuration from the row itself:
  - weekly hours = `norm` × 5;
  - an `OFFICE_HOURS` window of `planned` hours wherever `planned` differs from `norm`;
  - the row's cap.

  The engine piece also carries the row's `onFlexScheme` flag.
- **What the core theory checks:**
  - On a flex-scheme day: the engine's own capped day difference.
  - Off the scheme: the engine forms no difference, and the lane does not invent one. It checks that nothing is totalled (delta 0, credits 0) and that the day's own figures stay uncapped (worked 15, its credits, its norm). The row's +7.6 is the screen's figure, for the vitest lane.
- **The allocation and pay-line theories** read the same configuration and never the cap.
- **`Table_HoldsTheNormAndCapRows_WithTheirInputs` (+1), kind N:** checks each of the four rows still carries its norm, cap and flag.
- **One existing expectation changed** in my own lane, labelled `// S150 R-5a-144`. For `off-scheme-day-8h-on-7.4` the lane used to ignore the flag and checked a delta of +0.6. It now checks what payroll does: delta 0, plus the day's own figures.

**Unit, `QuotaUseCaseTableTests` (+6, no code change)**
- It reads every case, so it picks up the four rows, two of them a second time through their intervals.
- It computes quota use, not a day difference, so `norm` and the cap do not apply to it.

**Docker, `SkemaDayAsPayCountsItTests` (+4, kind N for the new member)**

All four are seeded through the local profile writer; a dated change is a later version sent with `If-Match`.
- **`MonthRead_DailyCreditCap13_ServedOnEveryCoveredDay_WeekendAndHolidayIncluded`:** a cap of 13 from 1 April. All 31 days of May serve 13.00, including Saturday 16 May and Thursday 14 May, a public holiday.
- **`MonthRead_DailyCreditCapChangedMidMonth_OldBeforeNewFromItsDay`:** a cap of 13, then 11 from 17 June. June serves 13.00 on 1-16 June and 11.00 on 17-30 June.
- **`MonthRead_NoDailyCreditCap_ServedNull`:** no local profile, so null on all 30 days of June.
- **`MonthRead_DailyCreditCap_NullOnADayNoRecordCovers`:** a cap of 13, with the employee's profile ended after 19 June by SQL. The profile writer only supersedes a record and never ends one, so SQL is the only way; `ScreenMonthNormTests` does the same. 19 June serves 13.00; 20 and 22 June serve null, and the planned hours on 22 June are null too.

**Edited, not new**
- The day row's key lists in `S120SkemaSpecRuntimeTests` and `SkemaDayAsPayCountsItTests` gain `flexDailyCreditCapHours`, and their "six members" remarks now say seven.
- The R-5a-142 pin's docstring now calls it plain Kind F and names 15050-T/L-12 as its red condition. Its hand derivation is kept.

## Mutations and their red messages
Each mutation ran alone in a probe worktree at `497cc357` and was reverted. The probe is now removed.

| Mutation | What it breaks | Facts it turns red | Failure messages |
|---|---|---|---|
| 15050-T/L-13 | each day's cap is taken from the month-end configuration | `…ChangedMidMonth…`, `…NullOnADayNoRecordCovers` | `16 out of 16 items … [01-06-2026] = 11,00`; `Expected: 13,00 Actual: null` |
| 15050-T/L-14 | the cap is always served null | `…Cap13_ServedOnEveryCoveredDay…`, `…ChangedMidMonth…`, `…NoRecordCovers` | `31 out of 31 items … [01-05-2026] = null`; `16 out of 16 … null`; `Expected: 13,00 Actual: null` |
| 15050-T/L-15 | the test lane feeds `planned` as the norm | rows (a) and (b) | `Expected: 0,6 Actual: 0,00`; `Expected: 0,05 Actual: 0,00` |
| 15050-T/L-16 | the engine ignores the cap in `FlexBalanceRule` | row (c) | `Expected: 5,6 Actual: 7,60` |

- L-13 and L-14 ran over the four cap facts. The no-cap fact stays green under both, as it should.
- L-15 and L-16 ran over all 78 engine-lane facts.

## Cluster run
A fresh PostgreSQL 16 cluster on port 55650, with the probe worktree at `497cc357`. The cluster is now stopped and deleted, and the probe removed.

| Class | Facts | Result |
|---|---|---|
| `S120SkemaSpecRuntimeTests` | 4 | green |
| `SkemaDayAsPayCountsItTests` (the four new facts included) | 19 | green |
| `TeamOverviewAggregateTests` | 28 | green |
| **Total** | **51** | **51/51 green** |

## Gate
Each exit status was taken unpiped.

| Step | Exit | Result |
|---|---|---|
| Full rebuild | 0 | 0 errors, 145 warnings |
| Unit | 0 | **2312/2312** = 2293 + 6 (Backend lane) + 12 (engine theories) + 1 (non-vacuity) |
| Regression `Category!=Docker` | 0 | **220/220** |
| GOLDEN-CHECK against `68e6a3bf` | — | prints nothing |

Nothing outside `tests/**` has changed since `68e6a3bf`, and the worktree is clean.

## Found, not fixed
- **The vitest lane** (`frontend/src/hooks/__tests__/dayAllocationParity.test.ts`) does not yet read `norm`, the cap or the four new ids. That reading is the `ux` agent's job, so the lane is expected to be wrong until the Orchestrator merges the two pieces.
- **No `src` defect was found.**

Report file: `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15050-T-fix-report.md` (run log beside it: `TASK-15050-T-fix-progress-log.md`).
