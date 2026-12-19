TASK-15081-FIX-C1-REPORT

All five items are done and every fact passes on the local cluster at the tip. Nothing is merged.

**Git state:** `git log --oneline -3` at start showed `1203270f`, `15c37767`, `dcd995a0`. I made two commits on top, both `S150 TASK-15081 fix c1:` and signed with my own harness line:
- `07aa2712`: the five items.
- `807a3635`: one docstring correction (see "Found, not fixed").

The branch tip is `807a3635`. `git status` is clean.

## What changed, item by item
1. **Stored record lines.** Every month now compares `record.CurrentLines` with the same hand-written line multiset as `result.ExportLines`. The helper exposes only the current lines, not `original_lines`, so the original lines are not compared. That is a "not built", declared in the Found section below.
2. **Below-room absence, in scenario 3 (the leaver with no cap).** I chose it because it stays the simplest by hand, and scenario 5's three rows are untouched. Wednesday 3 June now has no worked hours and one `SICK_DAY` row of 3.00 h stored by SQL. The room is 7.40, so the credit is min(3.00, 7.40) = 3.00. Every changed figure, old → new:

   | Figure | Old | New |
   |---|---|---|
   | Worked | 9 × 7.40 + 5.40 = 72.00 | 8 × 7.40 + 5.40 = 64.60 |
   | Credit | none | 3.00 |
   | Delta | −2.00 | 64.60 + 3.00 − 74.00 = −6.40 |
   | Balance at exit | −5.00 | −3.00 − 6.40 = −9.40 |
   | Deficit | 5.00 | 9.40 |
   | Exit list | (2026-06-12, LEAVER, −5.00) | (2026-06-12, LEAVER, −9.40) |
   | Identity | −3 − 2 − 0 − 0 + 5 = 0 | −3.00 − 6.40 − 0 − 0 + 9.40 = 0 |
   | Lines | 10 `NORMAL_HOURS` (9 × 7.40, 1 × 5.40) | 9 `NORMAL_HOURS` (8 × 7.40, 1 × 5.40) + `SICK_DAY` 3.00 |

   The norm stays 74.00 (still 10 counted weekdays), and the closing stays 0. The full derivation is rewritten in the docstring.
3. **Ledger stubs.** A three-line remark sits above each of the three `SeedLedgerMonthAsync` calls: closings 8.00, −3.00 and +98.00. It says only the closing and state are real, the rest is empty or placeholder, it could not arise from product history, and it exists only to give the measured month its opening. These are comment lines only; I did not touch `FlexLedgerSeed.cs`.
4. **The month's norm.** Each measured month asserts `RuleResults.Single(r => r.RuleId == "NORM_CHECK_37H" && r.NormHoursTotal is not null).NormHoursTotal` against its hand figure. The figures are 140.60 for May and 162.80 for June (scenario 1), 96.20 (scenario 2), 74.00 (scenario 3), 162.80 (scenario 4) and 154.00 (scenario 5).
5. **The rename.** The first report's "No fact was renamed" was wrong. The fact is `Qual284Month_StoredSickHoursAboveTheDay_CreditedTheDayOnly` → `Qual284Month_StoredAbsenceHoursAboveTheDay_CreditedTheDayOnly`, and the new name is kept. The Orchestrator carries it to CI-W4's read list.

## Mutations
They ran on the local PostgreSQL 16 cluster (port 55660, a fresh database per class run) and were reverted with `git checkout -- src`; none was committed. The base was `07aa2712`, and the diffs and run outputs are in `...\scratchpad\t15081\L-<n>.diff` and `.out`. The mutation is applied in my own worktree, as in the first report.

| Id | Mutation | Facts red | One failure |
|---|---|---|---|
| **L-7** | `PayrollExportService.cs`, `TryInsertRecordAsync`: the `currentLines` parameter is set to `"[]"` instead of `manifestJson`. | all 6 | Collections differ: expected the hand lines, actual `[]` |
| **L-8** | `DayAllocation.cs:127`: `Math.Min(stored, room)` becomes `room`. | scenario 3 only | expected deficit 9.40, actual 5.00 |
| **L-9** | `PeriodCalculationService.cs:5042` (`WithManifestId`): `NormHoursTotal = null`. | all 6 | `InvalidOperationException: Sequence contains no matching element` from the norm lookup |

- **L-8** is red only on scenario 3. Scenario 5's stored hours are never below its room, so `min(stored, room)` and `room` agree there. That is why the new below-room row was needed.
- **L-9** is red through the norm lookup throwing, not a value mismatch. The throw comes from the new norm assertion, and the closing is unchanged.

The earlier six, re-run with the new fixture, are still red where they were:

| Id | Facts red |
|---|---|
| L-1 | scenario 1 |
| L-2 | scenario 2 |
| L-3 | scenario 3 |
| L-4 | scenarios 3, 4 (both rows) and 5 |
| L-5 | scenario 5 |
| L-6 | scenarios 1, 2, 3 and 4 (both rows) |

**Cluster run:** my class is 6 of 6 green at the tip. I did not re-run the control classes this cycle. I stopped and deleted the cluster, and `netstat` shows nothing on 55660. The shim (`TestFixtures.cs` and `FlexLedgerHostHarness.cs`) was reverted and never committed.

## Gate and searches
- **Build:** `StatsTid.sln -m:2 --no-incremental` gives 0 errors and 145 warnings.
- **Suites:** Unit 2501, DemoSeed 203, Regression `Category!=Docker` 224, all green and unchanged.
- **GOLDEN-CHECK** (`15c37767..HEAD`): empty.
- **RETIRE-CHECK:** 8 files, the allow-list.
- **Widened spelling check:** only the two PreWaveOne fixtures.
- **BLOCK-CHECK:** only `BackdateWorklistS144SchemaTests.cs:66`.
- **W3c-14, narrowed pattern** `GetNormCreditHours|GetNormReductionHours|RequestWithoutConfig_Still200`: empty.
- **`git diff --stat 15c37767 HEAD -- src docker tools frontend docs`:** empty. The whole diff is my one file, 360 insertions.

## Found, not fixed
- **My own error, fixed in `807a3635`.** The L-8 line in scenario 3's docstring first said the deficit would read 6.00. By hand it is delta −2.00, so −5.00, so a deficit of 5.00, and the run showed exactly that. Only the comment was wrong; the expected values never were.
- **`original_lines` is not compared.** `FlexRecord` exposes only `CurrentLines`. Reading `original_lines` would take a new SQL read, and I did not build one.
- **`FlexRecordingWorld.cs:15-21`:** the Orchestrator adds `PinWideningFixtureTests` to the users remark at merge (W4-12).
- **Cluster teardown tooling:** `cluster-down.sh` timed out the first time in my first task, though not this cycle. The tooling note from the first report stands.
