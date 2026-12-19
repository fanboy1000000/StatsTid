*Saved verbatim by the Orchestrator on 2026-12-03, from the `test-qa` agent's final message (P-4's independent oracle; O-13).*

TASK-15080-REPORT

## First action
My worktree started at `5b557e1e`, behind local master (`e0670d77`). I ran `git merge --ff-only master`. HEAD is now `e0670d77`, which contains `e69e4012` and all of W2a. `git status --short` is empty after the build and both generate runs, so I changed no tracked file.

## What I did not read, open or run (contract 0)
1. I did not read or open `docs/sprints/SPRINT-150.md`.
2. I did not read, open or run any CI output: no `.trx` file, no `gh` command, no run, log, artifact or PR #84, no `.claude/plans/s150/ci-*`, no `ciw*` scratch folder, and no scratchpad file outside `oracle15080`.
3. I did not read or open `.claude/reviews/**`.
4. I did not read or open the PIN-1 goldens under `tests/StatsTid.Tests.Regression/PayPin/Golden/`.
5. I did not read or open `.claude/plans/PLAN-s150.md` or `.claude/plans/s150/census-A-pay-engine.md`.
6. I did not run PIN-1, `DemoWorldPayRun`, the payroll service, the Rule Engine or any test. The only runs were the DemoSeed build and the two `generate` commands.

I did read `DemoWorldPayRun.cs`, which the brief cites. It holds inputs, not outputs. I also read `FlexLedgerOpening.cs`, `init.sql` and ADR-043 D1, D2, D6, D9 and the stage map.

## Inputs
- **Build:** `dotnet build tools/StatsTid.DemoSeed -m:2` through the lock wrapper gave 0 errors.
- **Commands run, both through the wrapper:**
  - `dotnet run --project tools/StatsTid.DemoSeed --no-build -- generate --scale smoke --seed 47 --reference-date 2026-01-15 --out <oracle15080>/w47.sql --manifest <oracle15080>/w47.json`
  - the same with `--seed 45 --reference-date 2026-07-15` and `w45.*`
- **Approved months:** I confirmed from both manifests that the APPROVED months are exactly the six.
  - World 47: `0001`, `0003`, `0016`.
  - World 45: `0018`, `0023`, `0028`.
  - Each person has exactly one activity month. No earlier month exists, so the opening is case 2.
- **Employment:** none of the six has an end date, and all started long before the month (the 1997 to 2023 dates are in the SQL `users` rows).
  - World 47 has no leavers.
  - World 45's only leaver is `0005`, ended 2026-04-03, who is not one of the six.
  - So no `LEAVER` exit applies to any of them.
- **Configuration the generated SQL loads:**
  - STYX1 profiles carry a 37 h plus cap only, with no office hours.
  - Customs 5 June and 24 December are `PAID_DAY_OFF`, `WHOLE_DAY`, `GIVEN_TO_ALL`.
  - The closure day is 2025-05-30 in world 47 and 2026-05-15 in world 45, so it falls in neither pinned month.
  - HR facts: everyone is on the flex scheme from 0001-01-01.
- **Fraction:** 1.000. The profile edits (0003 0.308, 0016 0.502, 0023 0.809 and others) are stamped at the machine's today, after the months. `DemoWorldPayRun` also posts `PartTimeFraction = 1.0m`. Weekly hours are 37.0.
- **Side records:** the profile edits, messy cases and vikars list nothing dated inside the months for the six.
  - `0001` has an `OK_TRANSITION` flag, but the month's OK version is OK24 and the transition is later.
  - `0003` has a `CROSS_STYRELSE_TRANSFER` candidate note with no date.
  - `0001` is vikar for `0002`, which is an approval delegation, not hours.
- **Moves confirmed:**
  - `0016` has VACATION on Mon 29 Dec 2025 (and 10 Dec and 22 Dec); there is no 26 Dec.
  - `0023` has VACATION on Mon 8 Jun 2026; there is no 5 Jun.
  - `0001`, `0003` and `0016` have no work on Wed 24 Dec 2025.
  - `0018`, `0023` and `0028` have no work on Fri 5 Jun 2026.

## The six derivations
Shared facts:
- **Calendar:** December 2025 has 23 weekdays, minus 25 and 26 Dec, so 21 working days. June 2026 has 22 weekdays and no holiday: Easter was 5 April, Ascension 14 May, Whit Monday 25 May.
- **Norm and credit:** the norm is 21 × 7.40 = **155.40** in December and 22 × 7.40 = **162.80** in June.
- **Custom:** the 24 Dec / 5 Jun credit is 7.40, with nothing worked that day. It is a flex credit, not a pay line.
- **Planned hours:** every absence sits on a weekday with 0 worked and no custom, so planned is 7.40, the room is 7.40, and the credited hours are 7.40 per row.
- **Opening:** 0 at `LEDGER_START`. Nothing is on `FlexLedgerOpening`'s deferred HR-entered path.
- **Cap test:** closing ≤ 37, so `WITHIN_CAP`, removed 0.00, no forfeit and no minus cap.
- **Exits:** none.
- **Stretches:** December is `2025-12-01..2026-01-01 ON` and June is `2026-06-01..2026-07-01 ON`.
- **Identity:** closing = opening + delta − 0 − 0 + 0.
- **`NORMAL_HOURS`:** one line per allocation entry.

| Person | Agreement / OK | Worked (entries) | Credited absence | Custom | Delta |
|---|---|---|---|---|---|
| `0001`, Dec 2025 | HK / OK24 | 140.00 (25) | CARE_DAY 29 Dec, stored 7.40, credited 7.40 | 7.40 | 140.00 + 7.40 + 7.40 − 155.40 = **−0.60** |
| `0003`, Dec 2025 | AC / OK24 | 137.60 (25) | VACATION 10 Dec, 7.40 / 7.40 | 7.40 | 137.60 + 7.40 + 7.40 − 155.40 = **−3.00** |
| `0016`, Dec 2025 | AC / OK24 | 124.00 (23) | VACATION 10, 22 and 29 Dec, each 7.40 / 7.40 (22.20) | 7.40 | 124.00 + 22.20 + 7.40 − 155.40 = **−1.80** |
| `0018`, Jun 2026 | PROSA / OK24 | 146.50 (27) | CARE_DAY 18 Jun, 7.40 / 7.40 | 7.40 | 146.50 + 7.40 + 7.40 − 162.80 = **−1.50** |
| `0023`, Jun 2026 | AC / OK26 | 147.10 (27) | VACATION 8 Jun, 7.40 / 7.40 | 7.40 | 147.10 + 7.40 + 7.40 − 162.80 = **−0.90** |
| `0028`, Jun 2026 | AC / OK24 | 146.50 (26) | CARE_DAY 2 Jun, 7.40 / 7.40 | 7.40 | 146.50 + 7.40 + 7.40 − 162.80 = **−1.50** |

Worked hours per day. A figure marked ×2 means two entries that day. The manifest's clock intervals sum to the same total in every case.
- **`0001` (19 working days, 25 entries):** Dec 1: 6.5, 2: 8, 3: 7.4 ×2, 4: 7.4, 5: 6.5, 8: 7.4, 9: 6.5 ×2, 10: 8, 11: 7.4, 12: 7.4 ×2, 15: 7.4 ×2, 16: 7.4, 17: 6.5, 18: 8 ×2, 19: 7.4, 22: 8, 23: 7.4, 30: 8 ×2, 31: 7.4.
- **`0003` (19 days, 25 entries):** 1: 7.4 ×2, 2: 7.4, 3: 6.5, 4: 8 ×2, 5: 7.4, 8: 8, 9: 7.4, 11: 6.5, 12: 8, 15: 6.5, 16: 8 ×2, 17: 7.4, 18: 7.4, 19: 6.5 ×2, 22: 7.4 ×2, 23: 6.5, 29: 7.4, 30: 7.4, 31: 6.5 ×2.
- **`0016` (17 days, 23 entries):** 1: 6.5, 2: 8, 3: 7.4 ×2, 4: 7.4, 5: 6.5, 8: 7.4, 9: 6.5 ×2, 11: 7.4, 12: 7.4 ×2, 15: 7.4 ×2, 16: 7.4, 17: 6.5, 18: 8 ×2, 19: 7.4, 23: 7.4, 30: 8 ×2, 31: 7.4.
- **`0018` (20 days, 27 entries):** Jun 1: 7.4, 2: 7.4 ×2, 3: 6.5, 4: 8, 8: 8 ×2, 9: 7.4, 10: 7.4, 11: 6.5 ×2, 12: 8, 15: 6.5, 16: 8, 17: 7.4 ×2, 19: 6.5, 22: 7.4, 23: 6.5 ×2, 24: 8, 25: 7.4, 26: 7.4 ×2, 29: 7.4 ×2, 30: 7.4.
- **`0023` (20 days, 27 entries):** 1: 6.5 ×2, 2: 8, 3: 7.4, 4: 7.4 ×2, 9: 6.5, 10: 8 ×2, 11: 7.4, 12: 7.4, 15: 7.4, 16: 7.4 ×2, 17: 6.5, 18: 8, 19: 7.4 ×2, 22: 8 ×2, 23: 7.4, 24: 7.4, 25: 6.5 ×2, 26: 8, 29: 6.5, 30: 8.
- **`0028` (20 days, 26 entries):** 1: 8, 3: 7.4, 4: 6.5, 8: 6.5 ×2, 9: 8, 10: 7.4, 11: 7.4 ×2, 12: 6.5, 15: 7.4, 16: 6.5, 17: 8 ×2, 18: 7.4, 19: 7.4, 22: 7.4, 23: 7.4 ×2, 24: 6.5, 25: 8, 26: 7.4 ×2, 29: 8 ×2, 30: 7.4.

## The six closings

| Person | Month | Opening | Delta | Cap state / removed | Exits | Closing |
|---|---|---|---|---|---|---|
| `0001` | Dec 2025 | 0 (`LEDGER_START`) | −0.60 | `WITHIN_CAP` / 0.00 | none | **−0.60** |
| `0003` | Dec 2025 | 0 (`LEDGER_START`) | −3.00 | `WITHIN_CAP` / 0.00 | none | **−3.00** |
| `0016` | Dec 2025 | 0 (`LEDGER_START`) | −1.80 | `WITHIN_CAP` / 0.00 | none | **−1.80** |
| `0018` | Jun 2026 | 0 (`LEDGER_START`) | −1.50 | `WITHIN_CAP` / 0.00 | none | **−1.50** |
| `0023` | Jun 2026 | 0 (`LEDGER_START`) | −0.90 | `WITHIN_CAP` / 0.00 | none | **−0.90** |
| `0028` | Jun 2026 | 0 (`LEDGER_START`) | −1.50 | `WITHIN_CAP` / 0.00 | none | **−1.50** |

**What CI-W2 can check.**
- CI-W2's v1 text can be read against: the `NORMAL_HOURS` lines (entry count and hours per person), the `ABSENCE_CALC` lines, and each record's opening (0, `LEDGER_START`) and closing.
  - The `ABSENCE_CALC` lines: `0001` one line of 7.40, `0003` one of 7.40, `0016` three of 7.40 each, `0018` one, `0023` one, `0028` one.
  - No `OVERTIME_*`, `MERARBEJDE`, supplement or `FLEX_PAYOUT` line should appear.
- Only CI-W4's v2 text can check the month norm, the custom's credit, the cap state with its removed hours, and the stretches text.

## Brief contradictions
- **Agreements.** P-4's "(AC)" label for `0001` is wrong: the manifest and the `users` row say `demo_styx1_0001` is **HK**, OK24. `0018` is **PROSA**, OK24, and the brief itself marks only `0023` AC for world 45. `0003`, `0016`, `0023` and `0028` are AC. This changes nothing in the figures.
- **Brief rule 8 (opening).** The brief's text matches `FlexLedgerOpening.cs:37-38`. The case cited is the first month of a person with an empty ledger.

## Declared deviations
None.

## Not built / not checked
- I did not check quota balances for `VACATION` and `CARE_DAY`. I took the brief's rule that credit is min(stored, room) and independent of quota supply. For `0016`'s three vacation days this is the one input that could clip a credit if the system disagrees.
- I did not verify any of the new stage-1 record fields or the stretches spelling against code. They are W2c's, and the spelling is taken from r3.1.
- Nothing was run beyond the build and the two `generate` runs.
- The negative closings (−0.60 and others) are legal against the ledger CHECK in `init.sql:4850-4851` (`NUMERIC`, no sign constraint).

## Found, not fixed
Nothing.

## Files
- Report copy: `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\oracle15080\TASK-15080-report.md`
- Manifests and SQL (outside the repo): `…\scratchpad\oracle15080\w47.json`, `w47.sql`, `w45.json`, `w45.sql`
- Derivation scripts (integer-hundredths arithmetic): `…\scratchpad\oracle15080\calc.js`, `person.js`, `act.js`, `keys.js`
