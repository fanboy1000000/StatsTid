*Saved verbatim by the Orchestrator on 2026-12-08, from the `test-qa` agent's final message (run on Opus, R-5a-138).*

TASK-15050-T-FIX2-REPORT

## In plain words
The table now pins the one case no row covered: a capped day that also has something to credit. A customary day or an absence is credited from the room left after the hours worked, and that room uses the full hours worked. The daily flex cap only limits how many of those worked hours count toward flex.

- **The two new rows:** an office-hours day (planned 8.00 h, norm 7.40, cap 7.40) with 7.80 h worked. Its room is 8.00 − 7.80 = 0.20, so a 3.70 h custom or a 0.50 h vacation is credited 0.20 and the day counts +0.20.
- **The mistake they catch:** reading the room from the capped hours would give 0.60 or 0.50 instead.
- **Where they are pinned:** the engine lane, the vacation-counter lane and the screen's parity lane all read the rows, and each lane goes red when its own side makes that mistake.

## Commit
`f980acd8` on `w2d-15052`, on top of `9965d073`. It changes three files, all within this order's grant:
- `day-allocation-cases.json`
- `DayAllocationCaseTableTests.cs`
- `dayAllocationParity.test.ts`: the two ids, and the count 25 → 27 in its three places, nothing else

## The rows' derivations
**`office-hours-capped-work-with-custom`**
- **Inputs:**
  - office hours plan 8.00 h (08:00-16:00 window; ADR-043 D2, provisional item 14);
  - the norm stays 7.40 (D1);
  - cap 7.40 (the validator's floor, R-D54);
  - 7.80 h worked (08:00-15:48);
  - a 3.70 h paid custom given to everyone.
- **Payroll's allocation uses uncapped worked hours** (`DayAllocation`; D9, the custom first). Room 8.00 − 7.80 = 0.20, so the custom is credited min(3.70, 0.20) = **0.20**.
- **`FlexBalanceRule` caps only the worked term** of a flex-scheme day: min(7.80, 7.40) = 7.40.
- **Difference:** 7.40 + 0.20 − 7.40 = **+0.20**. A room taken from capped worked (8.00 − 7.40 = 0.60) would give +0.60.

**`office-hours-capped-work-with-vacation`**
- **Inputs:** the same day, with a 0.50 h `VACATION` instead of the custom.
- **Allocation:** room 0.20; the vacation is allocated **0.20** and uses 0.20 / 8.00 = **0.025** days.
- **Difference:** 7.40 + 0.20 − 7.40 = **+0.20**. A room taken from capped worked would allocate 0.50 and give +0.50.

No figure sits on a rounding midpoint.

## The facts
**C# engine lane** (`DayAllocationCaseTableTests`, kind N), +7:
- **The three theories × 2 rows (+6).** The engine settles each row with the row's own configuration: weekly hours = norm × 5, an `OFFICE_HOURS` window of 8.00 h, cap 7.40.
- **`Table_HoldsTheNormAndCapRows_WithTheirInputs` (+1, already existed):** it now covers six rows. For the last two it also checks that the cap changes the room: worked lies between the cap and the planned hours, and there is something to credit.

**C# Backend lane** (`QuotaUseCaseTableTests`, no code change), +4:
- It reads every case: the two rows, plus their intervals.
- The vacation's use is 0.025. This lane forms no day difference.

**vitest parity lane:** +2, the two new ids.

## The mutations and their red messages
All are reverted. The worktree is clean, and the probe is removed.

| Mutation | Where | Red | Messages |
|---|---|---|---|
| 15052/L-22 (`dayRoom(planned, flexCountedWorked(day, worked), …)`, `useSkema.ts:1308`, `VITEST_FS_MODULE_CACHE=false`) | parity lane, 31 facts | **3**: the two rows and the R-5a-144 inputs fact | `expected 0.6 to be 0.2`; `expected 0.5 to be 0.2`; `office-hours-capped-work-with-custom reads its own norm: expected 0.6 to be 0.2` |
| 15050-T/L-17 (the engine's day allocation fed capped worked, at both of its seams: `WeeklyTimelineCore.cs:370` and `AbsenceRule.cs:129-130`; run in a detached probe at `f980acd8`) | engine lane, 84 facts | **3**: the core theory for both rows, and the absence-route line for the vacation row | `Expected: 0,2 Actual: 0,6`; `Expected: 0,2 Actual: 0,5`; `Expected: [("VACATION", 0,2)] Actual: [("VACATION", 0,5)]` |

The engine does offer a seam to probe: the worked hours handed to `AbsenceRule.DayInputsFor`.

## The gate
All exit statuses were taken unpiped.

| Check | Exit | Result |
|---|---|---|
| Build (full rebuild) | 0 | 0 errors, 145 warnings |
| Unit | 0 | **2322/2322** (2312 + 6 engine + 4 Backend lane) |
| `npx vitest run src/hooks/__tests__/dayAllocationParity.test.ts` | 0 | **31/31** |
| Full `npx vitest run` | 0 | 123 files, **1593/1593** (1591 + 2) |
| GOLDEN-CHECK against `9965d073` | — | prints nothing |

Nothing under `src/**` was edited, and no frontend file other than the parity test.

Report: `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15050-T-fix-report.md`.
