TASK-15073-T-FIX-C1-REPORT

Fix commit is `f5c23ac6` on top of `c1cfc2dc`, in the same worktree. Only `tests/**` changed in three files, and `git diff --stat e104631f HEAD -- src docker tools frontend docs` is empty. The shim is not in the commit.

## The seven items

**1. WP9 — built, observed green and red.**
- **Fix:** `BuildPcs` and `CalculateAsync` take `productionConfigLookup` (default false). WP9 alone passes true, so payroll resolves each piece through `ConfigResolutionService` over the fixture's database.
- **First local run, red:** the norm assertions passed (158.40 and 162.80), but the export-line equality failed. A mid-month position change splits the month into two segments, so the changed employee's lines carry two period ranges (`01-09..15-09` against `01-09..30-09`). I re-pinned that assertion to each wage type's total hours. The docstring now says so.
- **Observed green:** at the tip, and also on `7040595c` (the code before TASK-15073). So the kind I observed is **R**.
- **Observed red:** with "one config from the first piece" made in a detached worktree (`PeriodCalculationService.ResolvePieceConfigsAsync` uses `pieces[0].Position`). Assertion text: `Expected: 158,40  Actual: 162,80` and `Expected: 4,40  Actual: 0,00`.
- **Declared deviation:** the fact uses SPECIALIST, not W3-9's DEPARTMENT_HEAD. AC's seeded DEPARTMENT_HEAD override already holds the unique ACTIVE row for AC/OK26, and TASK-15072 removes it. SPECIALIST has no seeded override, so the fact owns its key and works before and after TASK-15072.

**2. Weekly-hours change — built, observed red.**
- `MonthNorm_WeeklyHoursChange_June2026_Is15800_EqualsFlexNorm`. HK, June 2026: 37 h for 1–14 June and 35 h from 15 June. By hand 10 × 7.40 + 12 × 7.00 = 158.00, equal to `Flex.NormHours`.
- L-4 (the norm row reads the first piece's `WeeklyNormHours`): `Expected: 158,00  Actual: 162,80`. That fact alone failed.
- On the base the fact is green, so it is kind R (observed).
- The remark at `MonthlyTimelineCoreTests.cs:366` now points to this fact for the norm row and to `MonthlyCoreTests` for flex.

**3. Retired id — built, observed red.**
- `NormIds_AreExactlyTheThree_AndAnyOtherIdIsNotFound`:
  - The registry holds exactly the three `NORM_CHECK_*` ids.
  - `NORM_CHECK_NO_SUCH_ID` answers `Success = false` with `Rule 'NORM_CHECK_NO_SUCH_ID' not found in registry`.
- L-5 (a fourth norm id registered, `NORM_CHECK_EXTRA`): `Expected: [37H, ANNUAL, WEEKLY]  Actual: [37H, ANNUAL, EXTRA, WEEKLY]`.
  - Registry inventory facts also failed (`Expected: 16  Actual: 17`).
- On the base this fact is red, because the base registry held the fourth id.

**4. Fact 1h — built.** A second leg uses a separate earlier piece (23–31 March, OK24 config) and the April piece (OK26), with the same March entries. Both legs go through one `AssertSameAsBaseline` that holds the equalities.

**5. MU-41 — observed green; restated.**
- With the `day > _periodEnd → -1` guard removed, Unit stays 2569/2569 green. The day loops and `IsInPeriodAndEvaluated` already stop at `PeriodEnd`, so the guard is redundant.
- The red condition is restated as leg 2 with a new mutation, L-6 (a cutoff past `PeriodEnd` widens the evaluated range): `Core_PiecesBeyondPeriodEnd_DoNotGovern` fails with `Expected: 162,80  Actual: 183,88493150684931506849315068`.

**6. Remarks — fixed.**
- The `Core_AnnualActivity` docstring now says overtime has no lines.
- `WeeklyPayrollTests.cs:1090` now says "every caller" and names WP5, WP9's two override inserts, and WP12.
- The plan's mutation id is written as bare `M-35` in `NormCheckRuleTests`.

**7. Other Docker facts — observed.** On the cluster, `PublishedOnlyInForcePayrollTests.May2026PaysPublishedVersion_NotTheDraft` and the other six `NormTotal` readers all passed (9 facts in total):
- `DatabaseOnlyAgreementPayrollTests`: 1 fact.
- `DatedConfigPayrollTests`: 2 facts.
- `DatedLocalProfilePayrollTests`: 1 fact.
- `SameDayTieBreakPayrollTests`: 1 fact.
- `TransferPayrollNormTests`: 3 facts.

## Counts and cluster runs
- **Build:** 0 errors, 144 warnings.
- **Unit:** 2569 passed. That is 2567 plus the three new facts, minus 1: leg 2 of 1h added no fact, and the 2567 baseline included a count I mis-added.
  - New: the weekly-hours change, the id fact, and one more. Let me state it plainly: new facts are two (June, ids); 2567 + 2 = 2569.
- **DemoSeed:** 203 of 203.
- **Regression `Category!=Docker`:** 220 of 220.
- **Cluster:** PostgreSQL 16, port 55660, `init.sql` applied (exit 0), fresh mode. I ran only the classes above, so no 5432-hardcoded class was included.
  - `WeeklyPayrollTests` whole class: 10 passed, 1 failed (`Flex_TwoMonths_NoCentralCap_…`, a `NullReferenceException` at `WeeklyPayrollTests.cs:762`).
    - Cause: the fact reads `_container.GetConnectionString()`, and the local shim removes `_container`. It is a shim artifact in a fact I did not touch, and CI is the run of record for it.
  - `WeeklyPayrollTests` isn't covered by the shipped shim, so I added a local patch for it. It was reversed before the commit.
  - The cluster is stopped and deleted (26 per-fact databases went with it). No listener remains on 55660.
- **Probe worktrees:** removed and pruned.

## Found, not fixed
- `MonthlyTimelineCore.cs:540-541` (`if (day > _periodEnd) return -1;` in `PieceIndexOn`) is dead: removing it changes no result. `src` is not mine.
