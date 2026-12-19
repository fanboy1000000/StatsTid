*Saved verbatim by the Orchestrator on 2026-12-08, from the `backend-infrastructure` agent's final message.*

TASK-15050 R-5a-142 FIX REPORT

All three findings are fixed in one commit on top of `f603ee22`. Build, the local suites and the docs tools pass. The red pin and the other bound facts are Docker-gated, so they are argued here and still need their CI run.

## Commits
```
ad2ab6b5 S150 TASK-15050 R-5a-142 items 1-3: the bound judges the day as pay allocates it, the month read's membership in one statement, the parity remarks name the employment window
f603ee22 S150 TASK-15050-T R-5a-142 item 1, red first: unpaid leave beside a kept whole care day ...
2d4e56be S150 TASK-15050-T R-D65: the failed fraction read reaches only a day no record covers ...
```
That is the requested `git log --oneline -3`, taken after the commit. Before the work, HEAD was `f603ee22`, as the coordinator stated.

## Item 1 (BLOCKER): the save no longer accepts unpaid leave that pay then cuts to 0
In `SkemaEndpoints.cs`, `FindPaidAbsenceDayBoundBreachAsync`:
- **First check, unchanged** (`:2325`): the stored hours of every class that takes room, against planned − worked − the custom's credit. It still answers first, with the same body.
- **Second check, new** (`:2333-2349`): it allocates the day with `DayAllocation` over the kept and posted rows, using the same planned hours, rounded worked hours and custom. If any absence code this save posts gets less than its stored hours, the save is refused.
  - `totalHours` is that code's stored hours; `maxHours` is what the allocation gives it.
  - The check is per code because a code's total does not depend on the order of its rows, and posted rows have no event id yet.
- **The 422 body** is built in one place, `BoundBreach` (`:2352`), with the same eight fields in the same order.
- The header remark (`:2190-2201`) now describes both checks.

**Which form, and why.** I used the second form (the allocation), kept beside the existing stored-hours check, not the first form (counting a kept care or senior day at what it is allocated). The two are not equivalent:
- Under the first form, a stored care day shrinks to whatever room is left. Work typed onto a stored care day would then be accepted.
- Today that save is refused. The S148 owner ruling (a care or senior day goes only on a day with no work) depends on that refusal, and so does `MistakenCareDay_ClearThenWork_200_DayBack`, whose stated red condition is exactly that refusal.
- With the first check unchanged, every existing refusal stays as it is. The second check can only add refusals, and on a day the first check accepts it adds exactly one case: posted unpaid leave beside a kept whole-day row.
- Why only that case: credit rows are allocated before whole-day rows, and without a whole-day row every row fits whenever the stored hours fit the room.
- So the existing facts are untouched. That includes `QuotaGateJudgedChangeTests`, the `maxHours` and `totalHours` facts in `PaidAbsenceDayBoundTests` and `SkemaDayAsPayCountsItTests`, and `PaidAbsenceDayBoundRoomTests`, a property test that does not call the endpoint.

**The worked numbers** (HK at fraction 0.5, Wednesday 10 June 2026):
1. The care day is saved at 3.70: planned round(37 × 0.5 ÷ 5) = 3.70, and it fits.
2. The fraction is back-dated to 1.0, so 10 June plans 37 ÷ 5 = **7.40**.
3. Unpaid leave of 3.70 is posted on 10 June. The first check sees 3.70 kept + 3.70 posted = 7.40 against 7.40 − 0 − 0 = 7.40, so it passes.
4. The second check: the room is 7.40 and there is no custom. The care day, a whole-day code, takes all 7.40, and unpaid leave gets min(3.70, 0) = **0**. That is below its stored 3.70, so the save is refused: 422 `paid-absence-day-bound` with `totalHours` 3.70, `maxHours` **0**, `plannedHours` 7.40, `workedHours` 0, `customaryDayCredit` 0. That is what the pin asserts.
5. Unpaid leave of 3.70 on 11 June, with no care day, gets min(3.70, 7.40) = 3.70 and is accepted.

The pin `UnpaidLeaveBesideAKeptCareDay_AfterTheFractionIsRaised_Refused_MaxHoursZero` is Docker-gated. I argued it statically and did not run it; `test-qa` shows it.

## Item 2 (WARNING): membership read in one statement
- **New:** `EmployeeHrFactsRepository.GetOverlappingAsync` (`EmployeeHrFactsRepository.cs:63`). One statement returns the person's ACTIVE rows with `effective_from <= to AND (effective_to IS NULL OR effective_to > from)`, ordered by start.
- **Per day** (`SkemaEndpoints.cs:739-753`): the day takes the last row with `EffectiveFrom <= day` and (`EffectiveTo` null or after the day). That is `GetCoveringAsync`'s end-exclusive, latest-start-wins rule.
- The `shortcut(pending)` comment is removed. The response is unchanged: one bool per day, no employment date.
- Outside the granted method, I changed one word in that file's class remark ("The two reads" became "The reads") so it stays true.

## Item 3 (WARNING): parity remarks, comment lines only
Each now says parity holds on every day of employment that a record covers, names both edges (a stand-in day before a mid-month hire; a day after an exit that a record still covers), and gives ADR-040 D7 and W2d-14 as the reason it stays:
- `DailyNormCalculator.cs:30-46`: the class remark, with a new paragraph on the employment window.
- `DailyNormCalculator.cs:375-382`: the `ComputeMonthNormAsync` summary.
- `ApprovalEndpoints.cs:1343-1356`: the (2h) text only; `:1355-1376` belongs to TASK-15054 and is untouched.
- `BalanceEndpoints.cs:164-174`.
- `SkemaEndpoints.cs:460-464`: the month read's `dailyNorm` remark, which made the same claim.

I confirmed the first three files carry no changed non-comment line. Two other remarks I wrote were checked and left as they are: `ConsumptionCalculator.cs:20-22` (same call and same inputs as the engine) and `SkemaResponses.cs:83` (states purpose). Neither claims parity on every day.

## Gate
| Check | Result |
|---|---|
| `dotnet build StatsTid.sln -m:2` | 0 errors, 145 warnings |
| Unit | 2293 / 2293 |
| DemoSeed | 203 / 203 |
| Regression `Category!=Docker` | 220 / 220 |
| GOLDEN-CHECK | prints nothing |
| `check_docs` | flags only `ConsumptionCalculator.cs:274`'s `shortcut(pending)`, as expected |
| `check_endpoint_contracts`, `check_openapi_convention` | hard checks pass; the endpoint-contracts output lists only advisory lines |
| `check_openapi_sync` (under the lock) | in sync: no contract change |

Files changed are `src/**` only, within my grants plus item 2's. The customs read before the leader gate (item 4) is unchanged, as ruled.

## Found, not fixed
- A posted unpaid-leave row on a day that also has a posted care day cannot reach the second check: the full-day guard and the first check refuse it earlier. That is consistent and needs no change.
- Kept rows that are already clipped (a state the old bug could create) are not judged, by design: they are repaired by clearing the cell, which the bound does not judge.

The report file is `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15050-report.md`, with this cycle appended.
