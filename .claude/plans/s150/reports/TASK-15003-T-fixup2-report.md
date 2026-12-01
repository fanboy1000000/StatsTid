TASK-15003-T-FIXUP2-REPORT

*Saved by the Orchestrator, 2026-12-01: a faithful condensation of the agent's report. The full text is in the agent transcript. This is the Step 5a cycle-2 test round, covering rulings R-5a-26, R-5a-27 and R-5a-29 (`.claude/reviews/S150-TASK-15003-5a-adjudication-c2.md`).*

**Tip `6adadc0a`** on `s150-15003-t`: one tests-only commit on `679c6795`, 4 files, +200 / −2. The `src` diff against `679c6795` is empty, and so is the golden check against `784d8a39`.

## Gate
- **Build:** 0 errors, 146 warnings.
- **Unit:** 1959/1959, 9 new rows.
- **DemoSeed:** 180/180.
- **Regression `Category!=Docker`:** 185/185.
- `ToleranceAllowListTests` flagged a literal `0.005` in the new Unit file. It was replaced by `0.0049`, which also rounds to 0.00.

## R-5a-26: tests for the day bound's rounding (HK, Wednesday 10 June 2026, a 7.4 h day; in `QuotaGateJudgedChangeTests.cs`)

| Fact | Inputs | Derivation | Expected | Red under L-3 because |
|---|---|---|---|---|
| `DayBound_WorkThreePointSevenZeroSix_VacationThreePointSixNineFour_Refused_WritesNothing` | work 3.706, vacation 3.694 | work rounds to 3.71; room 3.69 | 422, kind `paid-absence-day-bound`, `plannedHours` 7.4, `workedHours` 3.71, `maxHours` 3.69, nothing written | the raw room 3.694 accepts the save |
| `DayBound_WorkThreePointSevenZeroFour_VacationThreePointSeven_Accepted_RecordsHalfADay` | work 3.704, vacation 3.70 | work rounds to 3.70; room 3.70 | 200, recorded 0.5000 | the raw room 3.696 refuses the save |
| `DayBound_VacationFittingTheRoundedRoom_NearTheCap_Accepted_OnBothHosts` (theory, ordinary host and always-allow host) | used 24.501; work 3.706, vacation 3.69 | 3.69 ÷ 7.4 = 0.4986; 24.501 + 0.4986 = 24.9996 | 200 on both hosts, used 24.9996 | — |

- **Unit: `PaidAbsenceDayBoundRoomTests`** (9 rows on a 7.4 h day, kind R, so no mutation).
  - Whenever paid ≤ max(0, planned − `AllocationBalance.Round(worked)`), `Allocate` returns the stored hours. Otherwise it clips.
  - The 3.706 / 3.694 row shows that the raw room would have accepted a save that the allocation clips to 3.69.
- **Mutation `15003-T/L-3`:** the rounding is removed at `SkemaEndpoints.cs:2181`. The refusal and acceptance facts turn red. This is a Docker fact, so it runs in CI-M0.

## R-5a-27: Fable's two WARNINGs (the always-allow host)

- **Open year: `InLockGate_OpenYear_TwoDaysBeyondRemainingWithCarryover_Refused_WritesNothing`.**
  - Setup: quota 25, carryover 3.0 (28 in all), used 27.0; the save books two 7.4 h days.
  - Expected: 422 with `requested` 2.0 and `remaining` 1.0. Nothing is written, and used stays 27.0.
  - Red under `L-4` (the cap becomes `guardCap + deltaDays`): 200.
  - Red under `L-5`: `remaining` reads 0.
- **Settled year: `InLockGate_SettledYear_WithCarryover_CountsItInTheCap_AndInTheRefusal`** (new; the two existing settled facts are unchanged).
  - Setup: frozen used 23.5, quota 25, carryover 3.0.
  - First save: three days, J = 3.0. 26.5 ≤ 28, so it returns 200 and pending becomes 3.0.
  - Second save: two days. 26.5 + 2.0 = 28.5 > 28, so it returns 422 with `requested` 2.0 and `remaining` 1.5. No rows are written on 16 or 17 March, and pending stays 3.0.
  - Red under `L-5`: the first save is refused at 26.5 > 25.
  - Red under `M-6`: the second save is accepted.

## R-5a-29: the task-local mutation ids
- `15003-T/M-8` and `M-9` in `QuotaJudgeChangeTests.cs` become `15003-T/L-1` and `L-2`.
- The new mutations are `L-3`, `L-4` and `L-5`.
- `M-6` and `M-7` keep their names.
- **Left as they are:** the earlier task-local `15003-T/M-1`, `M-2`, `M-3` and `M-5`, in `QuotaAndFullDayOnlySetTests`, the mapper test and the order fact. They are not in CI-M0. The agent asks whether to fold them into the L series.

## CI-M0
The patches were regenerated against `679c6795` and copied by the Orchestrator to `.claude/plans/s150/ci-m0/`:
- `plan-M-{8,9,10,37,45}.by-15003-T.at-679c6795.patch`;
- `task-local-15003-T_{M-6,L-3,L-4,L-5}.at-679c6795.patch`.

The earlier `at-40a34d02` copies were removed. All nine pass `git apply --check` against the tip (Orchestrator, 2026-12-01). The agent built `plan-M-8` and `plan-M-45`; the one-liners were applied and diffed but not built.

## Colour table
These colours are derived from the patches, not run. **R** is red and **.** is green.

| Fact | M-6 | M-8 | M-9 | M-10 | M-37 | M-45 | L-3 | L-4 | L-5 |
|---|---|---|---|---|---|---|---|---|---|
| Day-bound refusal | . | . | . | . | . | . | **R** | . | . |
| Day-bound acceptance | . | . | . | . | . | . | R | . | . |
| Day-bound parity (both hosts) | . | . | . | . | . | . | . | . | . |
| Open-year in-lock gate (carryover) | . | . | . | . | . | . | . | **R** | R |
| Settled in-lock carryover | R | . | **R**¹ | . | . | . | . | . | R |
| `InLockGate_FirstSaveOfTwoDays` | **R** | . | . | . | . | . | . | . | . |
| `InLockGate_SecondBooking` | R | . | R | . | . | . | . | . | . |
| `ClearingMistakenWork_RaiseUngated` | . | **R** | . | . | . | . | . | . | . |
| `MixedSave_...Succeeds(repost=false)` | . | R | . | . | . | . | . | . | . |
| (b) `SecondSaveBeyondRemaining` | . | . | **R** | . | . | . | . | . | . |
| (c) `ClearInSettledYear` | . | . | . | **R** | . | . | . | . | . |
| (d), `AfterEveryWrite` | . | . | . | R | . | . | . | . | . |
| `SettledYearSequence` | . | . | . | R | . | R | . | . | . |
| `SettledYearSave_EmitsRevaluedWithheld_NoAdjusted` | . | . | . | . | . | **R** | . | . | . |
| `FirstSaveIntoSettledYearWithoutBalanceRow` | . | . | . | . | **R** | . | . | . | . |
| everything else, and every Unit fact | . | . | . | . | . | . | . | . | . |

- ¹ **Corrected by the Orchestrator at Step 5a cycle 3 (R-5a-38, 2026-12-01).** The agent marked this cell green. Under M-9 the second save is judged 23.5 + 2.0 = 25.5 ≤ 28 and returns 200 where the fact expects 422, so the cell is red. Both lenses found it.
- **The advisory carryover fact stays green under L-4 and L-5.** The advisory check refuses first, which is why the always-allow facts exist.
- **Predicted:**
  - M-36 is red only on the re-pinned settled profile facts.
  - M-11, M-12, M-13, M-40 and M-47 are green everywhere here.

**Unique reds:**

| Mutation | Unique red |
|---|---|
| M-6 | `InLockGate_FirstSaveOfTwoDays` |
| M-8 | `ClearingMistakenWork_RaiseUngated`, and the not-re-posted mixed save |
| M-9 | (b) |
| M-10 | (c) |
| M-37 | the first-save fact |
| M-45 | `SettledYearSave_EmitsRevaluedWithheld_NoAdjusted` |
| L-3 | the day-bound refusal and acceptance |
| L-4 | the open-year in-lock fact |
| L-5 | the settled-year carryover fact |

## CI-pending and not checked

**CI-pending:** every Docker fact. Their open assumptions:
- entry hours of 3.706 are accepted and stored at three decimals;
- the refusal body carries the rounded `workedHours` and `maxHours`;
- the parity fact's seed survives on both hosts;
- the balance row's `carryover_in` of 3.0 is read by the gate;
- the always-allow stub deserialises as before.

**Not checked:** other Docker suites that mention the day bound or work hours (for example `PaidAbsenceDayBoundTests`), for a premise of three decimals.
