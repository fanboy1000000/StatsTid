TASK-15003-T-FIXUP-REPORT

*Saved by the Orchestrator, 2026-12-01: a faithful condensation of the agent's report. The full text is in the agent transcript. This is the Step 5a cycle-1 test round, rulings R-5a-9 to R-5a-13 (`.claude/reviews/S150-TASK-15003-5a-adjudication-c1.md`).*

**Tip `f7df9bc0`** on `s150-15003-t`: one tests-only commit on `40a34d02` (13 files, +602 / −70). It fast-forwarded with `git merge --ff-only 40a34d02` first. The `src` diff against `40a34d02` and the golden check against `784d8a39` are both empty.

## Gate
- **Build:** 0 errors, 146 warnings.
- **Suites:** Unit 1950/1950 (+8); DemoSeed 180/180; Regression `Category!=Docker` 185/185.

## Rulings met
- **R-5a-9.** `pending_used_delta DECIMAL NOT NULL DEFAULT 0` is added to `TxContractTests.cs` (~:286) and `ProjectionSchemaTestFixture.cs` (~:129). The census `git grep -n "TABLE IF NOT EXISTS entitlement_balances" -- tests` has 2 hits, both edited; there is no other `CREATE TABLE … entitlement_balances` in tests.
- **R-5a-10.** `SkemaQuotaResaveTests` Q6 (`// S150 REF:148`): 26 half days of 3.7 h (4 March to 8 April 2025, no public holiday) give 13.0. Halving the fraction gives 26.0 > 25. Re-saving one at 1.85 h gives 200 and used 25.5.
- **R-5a-12:**
  - **`ScheduledProfileChangeEndpointTests` (Pin 1):** 2.96 h / 0.5 on the 0.8 day. A pulled-forward 0.5 would read 0.8.
  - **`ProfileBackdatingEndpointTests`** ("outside the window"): 3.7 h / 0.5, which would read 1.0 if reached.
  - **`Adr032RevaluationTests` past-cap:** 26 half days stepping over weekends and Easter 2025 (17, 18, 21 April), ending 22 April. 13.0 → 26.0 with no SQL. `SetBalanceTotalQuotaAsync` is removed.
  - **`PayInputsLockTimingTests`:** 3.7 h / 0.5 rows that move to 1.0.
- **R-5a-13:**
  - the `Adr032RevaluationTests` remarks and `ScheduledProfileChangeEndpointTests` `:180-181` are rewritten;
  - `SkemaFullDayOnlyGuardTests` `:290`/`:306` keep 2.48 and now name `DayNorm.ForWeekday`, half to even (2.479 is not a midpoint).

## New facts

**Unit (local):**
- **`AcademicDayParityTests`** (kind N, `15003-T/M-7`):
  - At 0.325, all four Backend entries (pooled and transactional `FullDayHoursAsync` / `FullDayHoursForProfileAsync`) give 2.40, which is `DayNorm.ForWeekday(37, 0.325)` (2.405 rounded half to even), and 1.20 ÷ 2.40 = 0.5000.
  - At 0.335 the day is 2.48 and 1.24 ÷ 2.48 = 0.5000, advisory (`ComputeAsync`) and recorded alike. A raw 2.479 divisor would give 0.5002.
- **`QuotaJudgeChangeTests`** (six facts, kind N, `15003-T/M-8` and `15003-T/M-9`):
  - **Codex's case:** J = 0.5, Gated 0.5, fires, with or without the re-post.
  - **A raised row** gives +0.5.
  - **Clears:** a clear gives J = −1.0 and never fires; a clear of nothing gives 0.
  - **A lowered row whose days fell** gives −0.5.
  - **Netting:** +1.0 with −0.4 gives J = 0.6 and fires; +0.3 with −1.0 gives −0.7 and does not fire.
  - **The exclusions** (a same-hours re-post rising or falling by 0.0572, and a lowered row whose days rose) each give (0, 0).

**Docker (CI-pending; shared `QuotaUse` collection):**
- **`SettledYearSkemaSaveTests`, R-5a-11** (host `AlwaysAllowClientFor`, an always-allow stub; kind N, `15003-T/M-6`):
  - `InLockGate_FirstSaveOfTwoDays_WithOneAndAHalfLeft_Refused_WritesNothing`:
    - frozen used 23.5, pending 0, and two 7.4 h days requested;
    - 422 with `requested` 2.0 and `remaining` 1.5;
    - nothing written: no rows, no event, used 23.5, pending 0.
  - `InLockGate_SecondBooking_BeyondRemaining_Refused_AfterOneIsBooked`: after 1.0 is booked (pending 1.0), a further 1.0 gives 422 with `requested` 1.0 and `remaining` 0.5; pending stays 1.0.
- **`QuotaGateJudgedChangeTests`** (new):
  - **Setup:**
    - an HK employee, with the 35 h version from 1 June 2026, removed in a `finally`;
    - on 10 June, a 3.7 h vacation plus 3.7 h of work, booked at 37 h as an entry and as a 08:00–11:42 clock period;
    - once 35 h applies, a save clears the clock period, so the vacation is 3.3 ÷ 7.0 = 0.4714;
    - used is then set to 24.5.
  - `MixedSave_ClearWorkAndBookWithinRemaining_Succeeds_UsedEnds250572(repostUnchanged)`, a theory with both shapes:
    - the save clears the work and books 3.5 h on 11 June;
    - J = 0.5, so the answer is 200;
    - used = 24.5 + 0.5 + 0.0572 = 25.0572.
  - `MixedSave_BookingBeyondRemaining_Refused_WritesNothing`, both shapes:
    - a 3.6 h booking gives J = 0.5143, so the answer is 422 with `requested` 0.51 and `remaining` 0.5;
    - nothing is written: the work is not cleared, Wednesday stays 0.4714, and used stays 24.5.
  - `Refusal_WithCarryover_RemainingIsCapPlusCarryoverMinusUsed_NeverNegative`, with total 25 and carryover 3.0:
    - used 27.0 and J = 2.0 give 422 with `remaining` 1.0;
    - used 28.5 and J = 1.0 give 422 with `remaining` 0, not −0.5.

## Local mutations (each in a detached worktree at `f7df9bc0`, reverted and removed)
- **`15003-T/M-7`** (`AcademicDayHours` back to an unrounded `7.4 × fraction`): both parity facts are red (expected 2.40, actual 2.4050; expected 0.5000, actual 0.5002).
- **`15003-T/M-8`** (`postedHours >= replacedHours` in `JudgeChange`): Codex's case is red (expected J 0.5, actual 0.5572), and so is the exclusions fact.
- **`15003-T/M-9`** (a clear no longer subtracts): the clear fact and the netting fact are red.
- **`15003-T/M-6`** (in-lock settled check removed): CI-M0 only, Docker.

## CI-M0

The patches were regenerated against `40a34d02`. The Orchestrator copied them to `.claude/plans/s150/ci-m0/`:
- `plan-M-{8,9,10,37,45}.by-15003-T.at-40a34d02.patch`;
- `task-local-15003-T_M-6.at-40a34d02.patch`.

The Backend builds under M-8 and M-45. The other four are one-liners and were not built.

| Id | Change |
|---|---|
| M-8 | In the in-lock gate, the same-year re-derived group's positive `UsedDelta` is added to J. The re-derived-only open-year branch throws `SkemaQuotaBreachException` when `used + rise > total + carryover`. |
| M-9 | `WouldBeUsed` returns `used`. |
| M-10 | `SET pending_used_delta = GREATEST(pending_used_delta, @rowsSum - used)` |
| M-37 | The insert's `used` is the Σ of the employee's VACATION rows. |
| M-45 | An `EntitlementBalanceAdjusted` is enqueued in the settled branch before the `continue`. |
| `15003-T/M-6` | The in-lock settled check is removed. |

## Colour table

**R** is red and **.** is green. M-6 through M-45 are derived from the patches. The last three columns are predicted.

| Fact | M-6 | M-8 | M-9 | M-10 | M-37 | M-45 | M-11/12/13/40 (pred.) | M-36 (pred.) | M-47 (pred.) |
|---|---|---|---|---|---|---|---|---|---|
| `InLockGate_FirstSaveOfTwoDays_...` | **R** | . | . | . | . | . | . | . | . |
| `InLockGate_SecondBooking_...` | R | . | R | . | . | . | . | . | . |
| `ClearingMistakenWork_RaiseUngated_...` | . | **R** | . | . | . | . | . | . | . |
| `MixedSave_..._Succeeds(repost=false)` | . | **R** | . | . | . | . | . | . | . |
| `MixedSave_..._Succeeds(repost=true)` | . | . | . | . | . | . | . | . | . |
| `MixedSave_..._Refused` (both shapes) | . | . | . | . | . | . | . | . | . |
| `Refusal_WithCarryover_...` | . | . | . | . | . | . | . | . | . |
| (b) `SecondSaveBeyondRemaining_...` | . | . | **R** | . | . | . | . | . | . |
| (c) `ClearInSettledYear_...` | . | . | . | **R** | . | . | . | . | . |
| (d) `AfterTheClear_...` | . | . | . | R | . | . | . | . | . |
| `SettledYearSave_EmitsRevaluedWithheld_NoAdjusted` | . | . | . | . | . | **R** | . | . | . |
| `SettledYearSequence_...` | . | . | . | R | . | R | . | . | . |
| `FirstSaveIntoSettledYearWithoutBalanceRow_...` | . | . | . | . | **R** | . | . | . | . |
| `SettledYear_AfterEveryWrite_...` | . | . | . | R | . | . | . | . | . |
| other Docker facts and the new Unit facts | . | . | . | . | . | . | . | . | . |

**Other colours:**
- Under M-37, `PUT_TodayDatedEdit_WhoseRevaluationSkipsASettledGroup_...` is also red.
- Under M-36 (predicted), the two settled profile facts are red.

**Unique reds:**

| Mutation | Unique red |
|---|---|
| M-6 | the first in-lock fact (M-9 leaves it green, because pending is 0) |
| M-8 | the ungated-rise fact and the not-re-posted mixed save |
| M-9 | (b) |
| M-10 | (c) |
| M-37 | the first-save fact |
| M-45 | `SettledYearSave_EmitsRevaluedWithheld_NoAdjusted` |

## CI-pending and not checked

**CI-pending:** all new and re-pinned Docker facts. Their assumptions:
- the mixed fixture's entries plus a clock period in one save, then a clearing save;
- HK's accrual and bookable limit passing the advisory pre-check;
- the always-allow stub's JSON deserialising as expected;
- the carryover 422's `remaining` coming from `plan.GuardCap + carryover`.

**Not checked:**
- the other Docker suites that mention revaluation, for a rise-doubling premise;
- the colours of pre-existing Docker suites under the new mutations.

**Not built:** no fact for R-5a-17. TASK-15003's agent found the resolver cannot throw there through the product's writers.
