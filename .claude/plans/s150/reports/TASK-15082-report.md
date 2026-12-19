TASK-15082-REPORT

I built canonical text v2, the six hand texts and `PinOracleTests`, and removed the two old goldens on this branch. The branch tip is `6d9f6103` (three commits on `7a19181f`), and nothing is merged. The gate is green except the two designed oracle reds, which are the "awaiting capture (O-14)" rows. `DemoWorldPayRun`'s new SELECT and norm join have never run anywhere, because I may not run them and Docker is unavailable. Their first execution is CI-W4.

## First action
- **HEAD at start:** `5b557e1e`, with no commits of my own. I ran `git reset --hard 7a19181f`; HEAD is now `7a19181f`.
- **R-D117's names-only check:** `git diff --stat 975d17d6 7a19181f -- src tests` listed four files and nothing under `src`:
  - `PinWideningFixtureTests.cs`;
  - one comment line in `FlexRecordingWorld.cs`;
  - `ConfigPublishTimingTests.cs`;
  - `PayInputsLockTimingTests.cs`.
- **Golden removal:** I ran `git rm` on both goldens without opening them. `--stat` shows 93 and 95 lines deleted, nothing else.

## What I read, and what I did not
- **Read:**
  - the brief, with R-D114 and R-D117;
  - both TASK-15080 reports, with the cycle-2 report governing;
  - the code: the canonicaliser and its tests, `DemoWorldPayRun`, `DemoPayLinesPinTests`, `PinnedWorlds`, excerpts of `PeriodCalculationService`, `PayrollMappingService`, `NormCheckRule`, `AbsenceRule`, `PlannedSegment`, `PeriodCalculationResult`, `init.sql` (the seeds and the record table), `ToleranceAllowListTests:531-543` and the csproj;
  - `docs/references/danish-agreements.md:226-271`, the one `docs/` file W4-2 allows.
- **Not read:**
  - TASK-15081's report (not needed);
  - ADR-043 and the other pasted KB entries beyond the copies in the brief;
  - I did not run the two `generate` commands, so I had no manifest to compare against the cycle-2 report.

For contract 0, items 1–8, I did not read, open or run any of them:
1. `docs/sprints/SPRINT-150.md`.
2. Any CI output: no `.trx`, no `gh`, no `.claude/plans/s150/ci-*`, no `mutations-*`, no CI read lists.
3. `.claude/reviews/**`.
4. The goldens. They were deleted unopened and seen only through `--stat`.
5. `PLAN-s150.md` and census A.
6. Anything else under `.claude/plans/` other than the two TASK-15080 reports.
7. The Orchestrator's scratchpad folders other than my own. I used the dispatch file and my own scratch files.
8. PIN-1, `DemoWorldPayRun`, the payroll service or the Rule Engine on a demo world. I never ran any of them.

I also used no git history beyond `git log --oneline`, my own `--stat` diffs and `ls-tree`.

## DV-7 as built (ruled W4-1)
The first header line is now `pay-pin-golden v2`. The `line|` row is unchanged. The record line reads:

`record|<employee>|<yyyy-MM>|opening|closing|provenance|flex_cap_state|flex_cap_removed_hours|flex_exit_kind|flex_exit_date|flex_exit_forfeited_hours|flex_exit_deficit_hours|flex_minus_cap_breach_hours|flex_daily_cap_excess_hours|flex_membership_stretches|result_norm`

The nine flex fields are spelled as their column names, in table order. `result_norm` is last and is not a column. Nulls print `~`.

Example on the fictional `E1`, as pinned by `RecordLine_EveryMemberSet_IsTheV2Text`:
```
record|E1|2026-06|opening=8|closing=0|provenance=CHAINED|flex_cap_state=FORFEITED|flex_cap_removed_hours=4|flex_exit_kind=LEAVER|flex_exit_date=2026-06-17|flex_exit_forfeited_hours=10|flex_exit_deficit_hours=2.5|flex_minus_cap_breach_hours=1.5|flex_daily_cap_excess_hours=0.25|flex_membership_stretches=2026-06-01..2026-06-17 ON; 2026-06-18..2026-07-01 OFF|result_norm=96.2
```

Built in `DemoWorldPayRun` (this code first executes at CI-W4):
- `RunAsync` keeps each month's norm from `result.RuleResults` where `RuleId == "NORM_CHECK_37H" && NormHoursTotal is not null`. It joins that to the record by (employee, year, month).
- `ReadRecordsAsync` now selects 15 columns. For the W4-10 check, the ordinals are:

  | Ordinal | Column |
  |---|---|
  | 0 | `employee_id` |
  | 1 | `year` |
  | 2 | `month` |
  | 3 | `opening_balance` |
  | 4 | `closing_balance` |
  | 5 | `balance_provenance` |
  | 6 | `flex_cap_state` |
  | 7 | `flex_cap_removed_hours` |
  | 8 | `flex_exit_kind` |
  | 9 | `flex_exit_date` |
  | 10 | `flex_exit_forfeited_hours` |
  | 11 | `flex_exit_deficit_hours` |
  | 12 | `flex_minus_cap_breach_hours` |
  | 13 | `flex_daily_cap_excess_hours` |
  | 14 | `flex_membership_stretches` |

  Every column has an `IsDBNull` guard. The date reads as `GetFieldValue<DateOnly>(9)`.
- The `DemoPayLinesPinTests` remark and its red conditions now name the new fields.

## Trace table
The classes are F (a TASK-15080 figure), S (follows from a TASK-15080 input by a record-column rule, `init.sql:4866-4871`) and I (my derivation from a named input).

Each cell below has the same value in all six files unless the row says otherwise.

| Cell | Value | Class | Source |
|---|---|---|---|
| employee and month | `demo_styx1_0001/0003/0016`, `2025-12`; `0018/0023/0028`, `2026-06` | F | c2 report, "The people" |
| opening, provenance | `0`, `LEDGER_START` | F | c2 report, "Opening" |
| closing | -0.6, -3, -1.8, -1.5, -0.9, -1.5 | F | c2 closings table |
| cap state, removed hours | `WITHIN_CAP`, `0` | F | c2 report, "Cap" |
| stretches | `2025-12-01..2026-01-01 ON`; `2026-06-01..2026-07-01 ON` | F | c2 report |
| `result_norm` | 155.4 (December), 162.8 (June) | F | c2 report, "Norm" |
| exit kind, date, forfeited, deficit | `~` | S | c2: no exits; `init.sql:4869` |
| minus-cap breach | `~` | S | c2: no minus cap; `init.sql:4867-4868` |
| daily-cap excess | `0` | S | c2: no daily cap; `init.sql:4866-4867` |
| `NORMAL_HOURS` lines: count, each hour value, OK version | per-person multisets from the c2 per-day lists (25/25/23/27/27/26 lines); OK24 December, OK26 June | F | c2 per-person lists |
| `ABSENCE_CALC` lines: type, 7.4 h, OK version | 0001 CARE_DAY ×1; 0003 VACATION ×1; 0016 VACATION ×3; 0018 CARE_DAY ×1; 0023 VACATION ×1; 0028 CARE_DAY ×1; OK24 December, OK26 June | F | c2 report |
| wage type | `NORMAL_HOURS` SLS_0110; `VACATION` SLS_0510; `CARE_DAY` SLS_0520 | I | `danish-agreements.md:238, 262, 263`, cross-checked against the seed `init.sql:209-211/282-284`, `229-234/298-303` |
| rule id | `NORM_CHECK_37H` for worked lines; `ABSENCE_CALC` for absence lines | I | `NormCheckRule.cs`, `AbsenceRule.cs` |
| amount | hours × 1.0, so equal to the hours | I | `PayrollMappingService.cs:154` |
| period | 2025-12-01..2025-12-31; 2026-06-01..2026-06-30 | I | `PeriodCalculationService.cs:5013-5024`; the request's `periodEnd` is the month's last day |
| header | v2, the world line, `manifestApprovedMonths: 3`, `loaderPeriodsApproved: 3`, `monthsCalculated: 3` | I | `PinnedWorlds.cs`, the c2 report's three approved months, `DemoWorldPayRun.cs` non-vacuity checks (b) and (e) |
| header `lines:` | 78 and 83 | F | R-5a-126 read-off |
| line order | by wage type, then hours ascending | I | the canonicaliser's sort comment |

The table is grouped by cell kind rather than listing all 161 lines, since each kind has one source. Class I cells are pinned, not independently verified.

I checked the hand files with a throwaway script. Each file's entry count, hour total, absence count, line order and closing identity match the c2 figures, and the line total is 78 + 83.

## `PinOracleTests` (`PayPin/PinOracleTests.cs`)
- **Kind:** R, no trait and no skip. It has two `InlineData` rows.
- **Order of checks:** hand side first, then the golden.
  - **Hand side:** exactly six hand files; the `lines:` figure equals the number of `line|` rows; and the custom's credit identity per file. For each file, `opening + worked + absence + 7.40 − result_norm = closing`, after asserting the cap-removed hours are 0 and the exit fields are `~`. The 7.40 is a named constant sourced to TASK-15080 (O-13).
  - **Golden:** absent fails; present is compared in full.
- **Red condition 1 (golden absent):** observed on this branch, locally. The message for each row begins:
  `awaiting capture (O-14): tests/StatsTid.Tests.Regression/PayPin/Golden/demo-2026-01-15.golden.txt is absent. CI-W4's PIN-1 run prints the capture; the Orchestrator compares it with the hand texts in a detached worktree and only then commits it, unchanged, as this file. The hand side above is consistent.`
  The second row says `demo-2026-07-15`.
- **Red condition 2 (probes):** run in a detached worktree at my tip. I wrote the probe goldens by concatenating my own hand files, and they were never committed.
  - **L-p1:** equal to the hand text; both rows green.
  - **L-p2:** one closing changed from -0.6 to -0.7; the row for world 47 is red. The message names line 7, hand file `demo_styx1_0001_2025-12.txt`, and prints the hand line and the golden line.
- **Red condition 3:** the custom's credit identity, named in the docstring. I did not probe it separately.

## The canonicaliser's tests
- **v1's four facts:** unchanged, all green.
- **v2's new facts (13 test cases):**
  - `RecordLine_EveryMemberSet_IsTheV2Text` (N).
  - `RecordLine_NullMembers_PrintTilde` (N).
  - `RecordsDifferingInOneMember_GiveDifferentText`, a theory with 10 rows (N). Each row asserts that the two texts differ and that the text holds the changed field with its delimiter. It deliberately does not assert the full line, so one omission turns red only its own row.
  - `Header_FirstLine_IsPayPinGoldenV2` (F; the base printed v1).
- **Mutations `15082/L-<n>`:** run in a detached worktree at my tip, reverted, never committed.
  - **L-1 to L-10, omit one member each:** member 1 is `flex_cap_state` … member 10 is `result_norm`. Each turned red exactly its own theory row plus `RecordLine_EveryMemberSet_IsTheV2Text` and `RecordLine_NullMembers_PrintTilde`.
    - I first ran L-3 to L-10 against an earlier tip, where L-10 also turned the stretches row red. I fixed that row's expectation, committed it, and re-ran L-9 and L-10 on the final tip.
    - L-1 and L-2 were run only on the earlier tip. The earlier tip's stretches-row delimiter does not affect them, so I did not re-run them.
    - L-4 to L-8 were also run only on the earlier tip. Their pattern is the same, and the delimiter fix cannot affect them.
  - **L-11, a null prints empty:** `RecordLine_NullMembers_PrintTilde` and v1's `ReversedInput_GivesIdenticalText` turned red. The mutation changes the shared `Null` constant, so the v1 fact reddens by its own design.
  - **L-12, the header reads v1:** only `Header_FirstLine_IsPayPinGoldenV2` turned red.

## Censuses and searches
- **Census 1:** `git grep "PayLineCanonicaliser\|PayRecord\b"` finds 22 lines in 5 files, all under `PayPin/`. All are authorized or are my new tests; none is a caller outside `PayPin/`.

  | File | Hits |
  |---|---|
  | `DemoPayLinesPinTests.cs` | 1 |
  | `DemoWorldPayRun.cs` | 5 |
  | `PayLineCanonicaliser.cs` | 3 |
  | `PayLineCanonicaliserTests.cs` | 13 |
  | `PinOracleTests.cs` | 0 |

  `PinOracleTests.cs` now has no reference to the canonicaliser, because I changed its remark to plain words after the first count.
- **Census 2:** `pay-pin-golden` is in `PayLineCanonicaliser.cs`, its tests and `PinOracleTests.cs` only.
- **GOLDEN-CHECK:** `git diff --stat 7a19181f HEAD` over the five paths prints exactly the two deletions, 188 lines in total.
- **RETIRE-CHECK:** prints only allow-list files, 8 files: the migrator, the two legacy-schema Config tests, `LegacyProfileSchema.cs`, the two retired-member Unit tests and the two PreWaveOne fixtures.
- **Widened spelling check:** only the two PreWaveOne fixtures.
- **BLOCK-CHECK:** only `BackdateWorklistS144SchemaTests.cs:66`.
- **Narrowed W3c-14 search:** nothing.
- **`git diff --stat 7a19181f HEAD -- src docker tools frontend docs`:** nothing. `git status --short` is clean.
- **Retired terms in my files:** 0 hits.

## Measured (run at tip `171f3038`; the later `6d9f6103` is a one-line remark change)
- **Build:** `dotnet build StatsTid.sln -m:2` gave 0 errors and 145 warnings, the baseline. CA2100 stays at 114.
- **Unit:** 2501, the baseline 2501.
- **DemoSeed:** 203, the baseline 203.
- **Regression `Category!=Docker`:** 239 in total, 237 passed and 2 failed.
  - Arithmetic: 224 baseline + 15 new = 239. The new 15 are 13 canonicaliser cases (2 facts, 10 theory rows, 1 header fact) and 2 oracle rows.
  - The only failures are the two designed "awaiting capture (O-14)" reds.
- After the last remark commit I re-ran only the PayPin non-Docker subset: 21 tests, 19 passed, the same 2 reds.
- **Docker-gated, never run:** PIN-1 and `PinWideningFixtureTests`. Both are CI-pending.

## For the Orchestrator
- **O-14a:** the six hand-file blob ids at the reviewed tip, as printed by `git ls-tree -r HEAD`. These are unchanged by the last commit. If Step 5a changes anything, re-log them.

  | File | Blob |
  |---|---|
  | `demo_styx1_0001_2025-12.txt` | `ddb72f5f61f77f7e7cf6c741746535de62bd959b` |
  | `demo_styx1_0003_2025-12.txt` | `d27c0e3f1b949f39304c228bfcaafb6125b47271` |
  | `demo_styx1_0016_2025-12.txt` | `3aeb5ad5dbbe44579b647638692e85d2a85843ac` |
  | `demo_styx1_0018_2026-06.txt` | `1ddd5efb477c42914fd1866a89efc164a2e65bdb` |
  | `demo_styx1_0023_2026-06.txt` | `5b631c986f700ec8e8ddcf499c90e558e02df1c3` |
  | `demo_styx1_0028_2026-06.txt` | `b6847da1678504ffc0679cc537ac9fafbfdebf05` |

## Brief contradictions
- **Census count.** The brief gives 15 lines in 4 files at `975d17d6`; at my tip the code shows 22 lines in 5 files. The extra hits are my new tests, `DemoWorldPayRun`'s second use and the oracle's earlier remark (since removed).
- **`Single(...)`.** The ruling's expression is `Single(...)`. I used a count check that calls `problems.Add` naming the employee-month, matching the file's other non-vacuity failures. A month with none or two norm rows still fails loudly. I made the same choice for a record with no norm.
- **The carry that absence dates wait for v2.** It cannot be met, as the brief says, and I invented no day field.

## Declared deviations
None beyond the two choices above.

## Not built / not checked
- `DemoWorldPayRun` (the SELECT and the norm join) is unrun. I rely on the build, Step 5a and CI-W4.
- Class I cells are pinned, not independently verified.
- I did not compare any manifest against the cycle-2 report, because I did not run `generate`.
- I did not read TASK-15081's report.

## Found, not fixed
- Windows checkouts convert the six hand files to CRLF (`.gitattributes` or autocrlf). The oracle normalises both sides, so there is no effect on the test. Size: none.

## Shortcuts taken
None.

## Files
Files are under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a34dc663349bad4e9\tests\StatsTid.Tests.Regression\PayPin\`:
- `PayLineCanonicaliser.cs`, `PayLineCanonicaliserTests.cs`
- `DemoWorldPayRun.cs`, `DemoPayLinesPinTests.cs`
- `PinOracleTests.cs`
- `HandDerived\` (six files)
