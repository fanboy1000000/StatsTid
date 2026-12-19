*Saved verbatim by the Orchestrator on 2026-12-03, from the `test-qa` agent's final message (Step 5a cycle 2; a fresh agent, R-5a-125).*

TASK-15080-REPORT (Step 5a cycle 2)

Six demo employees each have one approved month. I worked out by hand what the new monthly model must produce for each. All six end the month slightly below the norm (closing between -3.00 h and -0.60 h). None comes near the 37 h flex cap, nothing is forfeited, and nobody leaves the scheme.

Cycle 2 does three things:
- It corrects the OK version: all three June 2026 months are OK26, and all three December 2025 months are OK24.
- It gives every time entry's own hours instead of a doubled day total.
- It adds what CI-W2's text can check, which is each line's OK version and each person's line count.

The full report is also at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\oracle15080\TASK-15080-report.md`.

## First action
- I used no worktree, because this cycle edits only the scratch folder `oracle15080`.
- The main checkout's local master HEAD is `27e033dd`, later than the brief's `e69e4012`.
- I read source files read-only on master and changed no tracked file. `git status --short` lists only the untracked `.claude/plans/s145/*`, `.claude/plans/s146/ADR-043-draft.md` and `Tidligere udbud/`, which were there before I started.

## What I did not read, open or run (contract item 0, covering my own work as well as cycle 1's)
1. `docs/sprints/SPRINT-150.md`: I did not read, open or run it, neither the whole file nor any `### CI-...` section.
2. Every CI output: I did not read, open or run any `.trx` file, any `gh` command, run, log, artifact or PR #84, any `.claude/plans/s150/ci-*` folder, any `ciw*` scratch folder, or any file in the Orchestrator's scratchpad other than `oracle15080`. I listed and read only that folder.
3. `.claude/reviews/**`: I did not read, open or run it. That includes both cycle-1 review reports; my instructions gave me only their verdicts.
4. The PIN-1 golden files in `tests/StatsTid.Tests.Regression/PayPin/Golden/`: I did not read, open or run them.
5. `.claude/plans/PLAN-s150.md` and `.claude/plans/s150/census-A-pay-engine.md`: I did not read, open or run either.
6. PIN-1 (`DemoPayLinesPinTests`), `DemoWorldPayRun`, the payroll service, the Rule Engine on a demo world, and any test or build: I did not run them. I ran only node scripts over the manifests: `calc.js`, `person.js`, `act.js` and `keys.js` from cycle 1, plus `chk.js` and `gen.js` written this cycle.

As source I read only `OkVersionResolver.cs`, `PeriodCalculationService.cs`, `NormCheckRule.cs`, `CentralAgreementConfigs.cs`, `ConfigStageSeed.cs`, the comment block of `DemoWorldPayRun.cs`, and `init.sql:495-499`.

## What changed since cycle 1
Cycle 1's report did not survive as a file (only a six-line stub did), so this report is rebuilt in full from the manifests and scripts. Every hour figure is re-derived and is identical to cycle 1's. Four things changed.

1. **The OK version (Fable's blocker).**
   - **Why it matters:** the OK version (the collective-agreement generation, OK24 or OK26) that governs a month comes from the date of the work, not from the label stored on the person. A person labelled OK24 who works in June 2026 is paid under OK26, because OK26 applies from 1 April 2026. This is the ADR-003 rule.
   - **Verified by reading:**
     - `OkVersionResolver.cs:18-19` makes OK24 run 2024-04-01 to 2026-03-31 and OK26 run 2026-04-01 to 2028-03-31.
     - `PeriodCalculationService.cs:1371` sets the segment's version from `ResolveVersion(segment.StartDate)`. The comment at `:1368-1370` says the caller's stored label "may be stale".
     - The export line takes `okVersion: segmentProfile.OkVersion` at `:5232` ("segment-resolved (NOT per-line)"), so every line of the segment carries that version.
   - **The correction:** cycle 1 gave `0018` (PROSA) and `0028` (AC) as OK24 because their stored labels say OK24. All three June 2026 months are OK26, and all three December 2025 months are OK24. `0023`'s label agrees with its month only by coincidence.
   - **No hour figure changes:**
     - All six central configurations (AC, HK, PROSA, each in OK24 and OK26) carry `WeeklyNormHours = 37.0m` (`CentralAgreementConfigs.cs:23, 45, 75, 105, 127, 157`).
     - `ConfigStageSeed.cs:34-42` seeds a local profile with a 37 h plus cap for every organisation, agreement and both OK versions.
     - I did not audit other differences between the OK24 and OK26 configurations. None enters these figures.
2. **Each entry's own hours (the warning).**
   - Each time entry becomes one `NORMAL_HOURS` line at its own hours and date (`NormCheckRule.cs:66-76`, `NormalHoursLine`).
   - Cycle 1 spoke of "x2" of a day's total. Below, each person lists every entry's hours, so `4.44+2.96` is two lines on one day.
   - Each person's entry count and total are stated. The per-day figure is the day's total, not a line.
3. **What CI-W2's v1 text can check.** I added each line's OK version and each person's line count.
4. **Wording.** In the per-person lists, "days worked" means days with at least one time entry. "Working days" appears only in the norm, where it means days that carry the norm.

## Inputs
- **Commands.**
  - The two `generate` commands of contract 1 were run in cycle 1, not by me. I did not repeat them and I re-used cycle 1's files, `w47.*` and `w45.*`.
  - The manifest headers read seed 47 at 2026-01-15 and seed 45 at 2026-07-15, scale `smoke`.
  - The committed seed and `demo-manifest.smoke.json` are untouched.
- **APPROVED months confirmed (`chk.js`).**
  - World 47 has 12 activity months, exactly three APPROVED: `0001`, `0003` and `0016`, all 2025-12.
  - World 45 has 12 activity months, exactly three APPROVED: `0018`, `0023` and `0028`, all 2026-06.
  - No person has a second activity month.
- **Employment (SQL `users` rows).**
  - Hire dates are long before the months: world 47 `0001` 1997-01-08, `0003` 2000-07-06, `0016` 2016-05-15; world 45 `0018` 2022-12-08, `0023` 2018-01-02, `0028` 2021-09-13. All end dates are NULL.
  - So every calendar day of each month is a counted day, and nobody is a leaver.
- **Agreement and organisation.**
  - `0001` is HK; `0003` and `0016` are AC; `0018` is PROSA; `0023` and `0028` are AC. All are in organisation STYX1.
  - Stored labels are OK24 for all six, except `0023`, which is OK26.
  - The month's OK version is OK24 for December 2025 and OK26 for June 2026.
- **Fraction and weekly hours.**
  - The profile edits (`0003` 0.308 and `0016` 0.502 in world 47; `0023` 0.809 in world 45) are stamped from the machine's Copenhagen day, after both months (`DemoWorldPayRun.cs:33-40`).
  - So each month uses the seeded profile; the `init.sql:497` default is 1.000. Fraction is 1.000 and weekly hours are 37.0 for all six.
- **Other manifest items touching the six.**
  - `MessyCases`: `0001` has an OK_TRANSITION flag (value OK26) and `0003` a CROSS_STYRELSE_TRANSFER candidate, both in world 47. Neither changes a day, an hour or an employment date of December 2025.
  - `Vikars` (`0002`'s deputy is `0001`) is a delegation, not hours.
  - None of these touches the month.
- **Configuration.**
  - Customs: 24 December and 5 June, whole paid days given to everyone.
  - The Ascension closure Friday (15 May 2026, and 30 May 2025) is in neither month.
  - HR facts: everyone is on the flex scheme from 0001-01-01. There are no office hours, no minus cap and no daily credit cap.
- **The wave-2a moves, confirmed.**
  - `0016`'s VACATION is on Monday 2025-12-29.
  - `0023`'s VACATION is on Monday 2026-06-08.
  - `0001`, `0003` and `0016` have no work on Wednesday 2025-12-24.
  - Nobody works on 25 or 26 December, or on 5 June.
- **Allocations equal work time.** For each person the allocations sum to the clock intervals: 140.00, 137.60, 124.00, 146.50, 147.10 and 146.50.

## The rules applied (spec, not code)
- **Norm:** each weekday that is not one of the ten holidays carries 7.40 h (37 x 1.000 / 5). A weekend day or holiday carries 0.
  - December 2025: 23 weekdays, minus 25 Dec (Thursday) and 26 Dec (Friday), gives 21 working days x 7.40 = **155.40 h**. 24 December is a working day: a custom credits hours and never lowers the norm.
  - June 2026: 22 weekdays and no holiday, so 22 x 7.40 = **162.80 h**. Grundlovsdag (5 June) is not a holiday, and Whit Monday was 25 May.
- **Custom credit:** a whole paid day for everyone is credited min(7.40, planned - worked that day), as the day's first claim. It is a flex credit, not a pay line. Every custom day here has no work, so the credit is the full **7.40**.
- **Credited absence:** each row is min(stored hours, room left after work and custom). Every absence row here falls on a day with no work, so each is credited its stored 7.40 and is one `ABSENCE_CALC` line.
- **Delta:** worked + absence credits + custom credit - norm.
- **Opening:** 0 (`LEDGER_START`; no earlier month of any of the six is calculated).
- **Cap:** a closing above 37 h would forfeit the excess. None does.
- **Closing:** opening + delta - cap-removed - exit-forfeited + exit-deficit.
- No `OVERTIME_*`, `MERARBEJDE`, supplement or `FLEX_PAYOUT` line appears.

## The six derivations
Notation: `DD hours` is the day of the month, and `a+b` is two time entries on that day. Each entry is its own `NORMAL_HOURS` line, and the day's total is a+b.

### 0001, world 47, December 2025
- **Who:** HK, stored label OK24, **month OK version OK24**, fraction 1.000, 37.0 h a week, employed every day.
- **Norm:** 21 x 7.40 = 155.40 (25 and 26 Dec subtracted).
- **Custom:** 2025-12-24, credit 7.40.
- **Worked:** **25 entries**, total **140.00**, over 19 days worked. Six days have two entries.
  - 01 6.50; 02 8.00; 03 4.44+2.96; 04 7.40; 05 6.50; 08 7.40
  - 09 3.90+2.60; 10 8.00; 11 7.40; 12 4.44+2.96; 15 4.44+2.96; 16 7.40
  - 17 6.50; 18 4.80+3.20; 19 7.40; 22 8.00; 23 7.40; 30 4.80+3.20; 31 7.40
- **Credited absence:** 2025-12-29 CARE_DAY, stored 7.40, credited 7.40 (one `ABSENCE_CALC` line).
- **Delta:** 140.00 + 7.40 + 7.40 - 155.40 = **-0.60**.
- **Opening:** 0.00 (`LEDGER_START`).
- **Cap:** `WITHIN_CAP`, removed 0.00. **Exits:** none.
- **Closing:** 0.00 - 0.60 = **-0.60**.
- **Lines in the v1 text:** 25 `NORMAL_HOURS` + 1 `ABSENCE_CALC` = **26, every one OK24**.
- **Stretches:** `2025-12-01..2026-01-01 ON`.

### 0003, world 47, December 2025
- **Who:** AC, stored label OK24, **month OK version OK24**, fraction 1.000, 37.0 h, employed every day.
- **Norm:** 155.40.
- **Custom:** 2025-12-24, credit 7.40.
- **Worked:** **25 entries**, total **137.60**, over 19 days worked. Six days have two entries.
  - 01 4.44+2.96; 02 7.40; 03 6.50; 04 4.80+3.20; 05 7.40; 08 8.00
  - 09 7.40; 11 6.50; 12 8.00; 15 6.50; 16 4.80+3.20; 17 7.40
  - 18 7.40; 19 3.90+2.60; 22 4.44+2.96; 23 6.50; 29 7.40; 30 7.40; 31 3.90+2.60
- **Credited absence:** 2025-12-10 VACATION, stored 7.40, credited 7.40.
- **Delta:** 137.60 + 7.40 + 7.40 - 155.40 = **-3.00**.
- **Opening:** 0.00. **Cap:** `WITHIN_CAP`, removed 0.00. **Exits:** none.
- **Closing:** 0.00 - 3.00 = **-3.00**.
- **Lines:** 25 + 1 = **26, every one OK24**.
- **Stretches:** `2025-12-01..2026-01-01 ON`.

### 0016, world 47, December 2025 (moved date, no 24 December work)
- **Who:** AC, stored label OK24, **month OK version OK24**, fraction 1.000, 37.0 h, employed every day.
- **Norm:** 155.40.
- **Custom:** 2025-12-24, credit 7.40 (no work that day).
- **Worked:** **23 entries**, total **124.00**, over 17 days worked. Six days have two entries.
  - 01 6.50; 02 8.00; 03 4.44+2.96; 04 7.40; 05 6.50; 08 7.40
  - 09 3.90+2.60; 11 7.40; 12 4.44+2.96; 15 4.44+2.96; 16 7.40; 17 6.50
  - 18 4.80+3.20; 19 7.40; 23 7.40; 30 4.80+3.20; 31 7.40
- **Credited absence (three rows, no work on those days):**
  - 2025-12-10 VACATION, stored 7.40, credited 7.40
  - 2025-12-22 VACATION, stored 7.40, credited 7.40
  - **2025-12-29 VACATION**, stored 7.40, credited 7.40. This is the moved date; on Friday 26 Dec, a holiday, it would have been credited 0.
  - Total 22.20, as three `ABSENCE_CALC` lines.
- **Delta:** 124.00 + 7.40 + 22.20 - 155.40 = **-1.80**.
- **Opening:** 0.00. **Cap:** `WITHIN_CAP`, removed 0.00. **Exits:** none.
- **Closing:** 0.00 - 1.80 = **-1.80**.
- **Lines:** 23 + 3 = **26, every one OK24**.
- **Stretches:** `2025-12-01..2026-01-01 ON`.

### 0018, world 45, June 2026
- **Who:** PROSA, stored label OK24, **month OK version OK26** (work from 2026-06-01, after OK26 began on 2026-04-01; the stored label is not used), fraction 1.000, 37.0 h, employed every day.
- **Norm:** 22 x 7.40 = 162.80, no holiday.
- **Custom:** 2026-06-05, credit 7.40.
- **Worked:** **27 entries**, total **146.50**, over 20 days worked. Seven days have two entries.
  - 01 7.40; 02 4.44+2.96; 03 6.50; 04 8.00; 08 4.80+3.20; 09 7.40; 10 7.40
  - 11 3.90+2.60; 12 8.00; 15 6.50; 16 8.00; 17 4.44+2.96; 19 6.50; 22 7.40
  - 23 3.90+2.60; 24 8.00; 25 7.40; 26 4.44+2.96; 29 4.44+2.96; 30 7.40
- **Credited absence:** 2026-06-18 CARE_DAY, stored 7.40, credited 7.40.
- **Delta:** 146.50 + 7.40 + 7.40 - 162.80 = **-1.50**.
- **Opening:** 0.00. **Cap:** `WITHIN_CAP`, removed 0.00. **Exits:** none.
- **Closing:** 0.00 - 1.50 = **-1.50**.
- **Lines:** 27 + 1 = **28, every one OK26**.
- **Stretches:** `2026-06-01..2026-07-01 ON`.

### 0023, world 45, June 2026 (moved date)
- **Who:** AC, stored label OK26, **month OK version OK26** (the label agrees only by coincidence), fraction 1.000, 37.0 h, employed every day.
- **Norm:** 162.80.
- **Custom:** 2026-06-05, credit 7.40.
- **Worked:** **27 entries**, total **147.10**, over 20 days worked. Seven days have two entries.
  - 01 3.90+2.60; 02 8.00; 03 7.40; 04 4.44+2.96; 09 6.50; 10 4.80+3.20; 11 7.40
  - 12 7.40; 15 7.40; 16 4.44+2.96; 17 6.50; 18 8.00; 19 4.44+2.96; 22 4.80+3.20
  - 23 7.40; 24 7.40; 25 3.90+2.60; 26 8.00; 29 6.50; 30 8.00
- **Credited absence:** **2026-06-08 VACATION** (Monday, the moved date, no work that day), stored 7.40, credited 7.40.
- **Delta:** 147.10 + 7.40 + 7.40 - 162.80 = **-0.90**.
- **Opening:** 0.00. **Cap:** `WITHIN_CAP`, removed 0.00. **Exits:** none.
- **Closing:** 0.00 - 0.90 = **-0.90**.
- **Lines:** 27 + 1 = **28, every one OK26**.
- **Stretches:** `2026-06-01..2026-07-01 ON`.

### 0028, world 45, June 2026
- **Who:** AC, stored label OK24, **month OK version OK26** (the stored label is not used), fraction 1.000, 37.0 h, employed every day.
- **Norm:** 162.80.
- **Custom:** 2026-06-05, credit 7.40.
- **Worked:** **26 entries**, total **146.50**, over 20 days worked. Six days have two entries.
  - 01 8.00; 03 7.40; 04 6.50; 08 3.90+2.60; 09 8.00; 10 7.40; 11 4.44+2.96
  - 12 6.50; 15 7.40; 16 6.50; 17 4.80+3.20; 18 7.40; 19 7.40; 22 7.40
  - 23 4.44+2.96; 24 6.50; 25 8.00; 26 4.44+2.96; 29 4.80+3.20; 30 7.40
- **Credited absence:** 2026-06-02 CARE_DAY, stored 7.40, credited 7.40.
- **Delta:** 146.50 + 7.40 + 7.40 - 162.80 = **-1.50**.
- **Opening:** 0.00. **Cap:** `WITHIN_CAP`, removed 0.00. **Exits:** none.
- **Closing:** 0.00 - 1.50 = **-1.50**.
- **Lines:** 26 + 1 = **27, every one OK26**.
- **Stretches:** `2026-06-01..2026-07-01 ON`.

## Table of the six closings

| Person | World | Month | Agreement | Month OK version | Norm | Worked | Custom | Absence | Delta | Closing | Cap state (removed) | Entries | Lines |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 0001 | 47 | Dec 2025 | HK | OK24 | 155.40 | 140.00 | 7.40 | 7.40 | -0.60 | -0.60 | WITHIN_CAP (0.00) | 25 | 26 |
| 0003 | 47 | Dec 2025 | AC | OK24 | 155.40 | 137.60 | 7.40 | 7.40 | -3.00 | -3.00 | WITHIN_CAP (0.00) | 25 | 26 |
| 0016 | 47 | Dec 2025 | AC | OK24 | 155.40 | 124.00 | 7.40 | 22.20 | -1.80 | -1.80 | WITHIN_CAP (0.00) | 23 | 26 |
| 0018 | 45 | Jun 2026 | PROSA | OK26 | 162.80 | 146.50 | 7.40 | 7.40 | -1.50 | -1.50 | WITHIN_CAP (0.00) | 27 | 28 |
| 0023 | 45 | Jun 2026 | AC | OK26 | 162.80 | 147.10 | 7.40 | 7.40 | -0.90 | -0.90 | WITHIN_CAP (0.00) | 27 | 28 |
| 0028 | 45 | Jun 2026 | AC | OK26 | 162.80 | 146.50 | 7.40 | 7.40 | -1.50 | -1.50 | WITHIN_CAP (0.00) | 26 | 27 |

Rule behind the OK column: a month's OK version comes from the date of the work (ADR-003), not from the person's stored label. December 2025 is OK24 and June 2026 is OK26 for everyone.

## What CI-W2 can check, and what waits for CI-W4
**CI-W2 (PIN-1 v1 text: pay lines plus the record's opening and closing).** Per person, it can check:
- **`NORMAL_HOURS` lines:** one per time entry, each at its own hours and date as listed above. Counts are 25 / 25 / 23 / 27 / 27 / 26, and totals are 140.00 / 137.60 / 124.00 / 146.50 / 147.10 / 146.50.
- **`ABSENCE_CALC` lines:** 1 / 1 / 3 / 1 / 1 / 1, each at 7.40 on the dates above (`0016`: 10, 22 and 29 Dec; `0023`: 8 Jun).
- **Each line's OK version:** OK24 on all lines of `0001`, `0003` and `0016`; OK26 on all lines of `0018`, `0023` and `0028`.
- **Each person's line count:** 26 / 26 / 26 / 28 / 28 / 27.
- **The record's opening and closing:** opening 0.00; closing -0.60 / -3.00 / -1.80 / -1.50 / -0.90 / -1.50.
- **Absence of other line types:** no `OVERTIME_*`, `MERARBEJDE`, supplement or `FLEX_PAYOUT` line.

**Waits for CI-W4 (v2 text):** the month norm (155.40 / 162.80), the custom's credit (7.40), the cap state (`WITHIN_CAP`, removed 0.00) and the stretches text.

I give the order of lines within a day only as manifest order. Compare by content, not position.

## Brief contradictions
- **"`NormCheckRule.cs:66`":**
  - The code shows line 66 is a doc comment; the method `NormalHoursLine` is `:67-76`, and `Hours = entry.Hours` is inside it.
  - The substance holds.
- **"`PeriodCalculationService.cs:1368-1377` stamps the version on every line":**
  - Those lines resolve the segment's version; the stamping onto each export line is at `:5232`.
  - The substance holds.
- **The brief's expected `WITHIN_CAP` holds.** Nothing in the spec contradicts it.

## Declared deviations
None.

## Not built / not checked
- No Docker-gated test, PIN-1 or payroll run (all forbidden). The figures are hand derivations only.
- I did not repeat the two `generate` runs. I re-used cycle 1's files.
- I did not audit the OK24-versus-OK26 configuration differences beyond the weekly hours and the plus cap. Neither enters the figures.
- I did not model quota effects of VACATION. `0016`'s three days do not exhaust anything, and the credit is limited only by the room the day has left.

## Found, not fixed
- The cycle-1 report file was a six-line stub, not the report. This report replaces it in the scratch folder only.
- Cycle 1's OK-version claim for `0018` and `0028` was wrong (corrected above). The stored `users.ok_version` labels in world 45 (OK24 for `0018` and `0028`) are a trap for anyone who reads the manifest as the pay version.
