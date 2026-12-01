TASK-15003-T-FIXUP3-REPORT

*Saved by the Orchestrator, 2026-12-01: a faithful condensation of the agent's report; the full text is in the agent transcript. This is the Step 5a cycle-3 test round, rulings R-5a-37 to R-5a-41 (`.claude/reviews/S150-TASK-15003-5a-adjudication-c3.md`).*

An id prefixed `15003-T/` is task-local whatever its letter; new ones use L (R-5a-41).

**Tip `6c1c911a`** on `s150-15003-t`: one tests-only commit on `1407c4ea`, 3 files, +82 / −3.

## Gate (one at a time, foreground, `-m:2`)
- **Build:** 0 errors, 146 warnings.
- **Tests:**
  - Unit 1961/1961 (+2 rows);
  - DemoSeed 180/180;
  - Regression `Category!=Docker` 185/185.
- **Diffs:** the golden check against `784d8a39` and the `src` diff against `1407c4ea` are both empty.

## R-5a-37: tests for R-5a-35

**The fixture.** AC's open CARE_DAY configs are given `effective_from = 2099-01-01`, so no dated config covers any booked date.
- The live open read still finds them, so the quota path runs.
- This is the same dated-read state that the product's soft-delete leaves for a later booking. Soft-delete was not used: it needs an admin route token, and this reaches the same state.

The facts are in `SkemaFullDayOnlyGuardTests.cs`. Each uses Monday 6 January 2025 and a full-time AC employee, so the day is 7.4 h.

| Fact | Kind | Expected | Red condition |
|---|---|---|---|
| `FullDay_NoDatedConfigCoversTheDate_PartDayCareDay_Rejected422_NothingWritten` | F | CARE_DAY 3.7 h → 422 `absence_full_day_only`, `requiredHours` 7.4, nothing written | under `15003-T/L-6` (code clause removed) a missing config reads "not whole-day" and the save returns 200 |
| `FullDay_NoDatedConfigCoversTheDate_WholeCareDay_Accepted_RecordsOne` | R | CARE_DAY 7.4 h → 200, records 1.0 | — |
| `MonthGet_NoDatedConfigCoversTheDate_ServesFullDayOnlyForCareAndSenior` | F | `fullDayOnly` true for CARE_DAY on `absenceTypes` and `catalogs.absenceTypes` (employee born 1960, so senior days are offered) | under L-6 |

**The census** grepped every test that deletes or closes an entitlement config.
- **Only one closes a CARE_DAY config:** `FullDay_CrossOkVersion_GuardReadsAbsenceDatedOkConfig` (~`:367-386`).
- **The others close VACATION or SPECIAL_HOLIDAY configs and are unaffected:**
  - `RevaluationBalanceSeedTests:432`;
  - `CarryoverBalanceSeedTests:407` and `:443`;
  - `SkemaSpecialHolidayRowTests:529` and `:554`;
  - `EmploymentWindowHandOffTests:409`.
- `DatedEntitlementConfigResolverTests:110` tests the resolver, not the guard.
- **The cross-OK fact still passes but no longer discriminates.** The code clause refuses a part-day CARE_DAY regardless. Its docstring is reworded to what it now proves: the typed 422 and `requiredHours` 7.4 across the OK24/OK26 gap.
- **The discriminator is not restored.** It would need a type that is whole-day only by its config flag; the DB CHECK allows the flag on other types. The agent could not verify that a VACATION-flag fixture leaves the type bookable. It asked the Orchestrator whether to spend a fixture on it.

## R-5a-38 to R-5a-40
- **R-5a-38:** the settled carryover fact's docstring gives two red conditions.
  - Under L-5, the save refuses the three days with `remaining` 1.5, so the fact fails at its expected 200.
  - Under M-9, the two days pass at 23.5 + 2.0 ≤ 28, so the second step fails.
- **R-5a-39:** `PaidAbsenceDayBoundRoomTests` gains two rows: (7.4, 0.025, 7.38, fits) and (7.4, 0.025, 7.381, does not fit). Half-to-even gives a room of 7.38; half-away would give 7.37.
- **R-5a-40:** the colour table says "distinct pattern".

## CI-M0
The Orchestrator copied the patches to `.claude/plans/s150/ci-m0/`:
- `plan-M-{8,9,10,37,45}.by-15003-T.at-1407c4ea.patch`;
- `task-local-15003-T_{M-6,L-3,L-4,L-5,L-6}.at-1407c4ea.patch`.

The `679c6795` copies were removed. All ten pass `git apply --check` at `6c1c911a` (Orchestrator, 2026-12-01).
- `plan-M-8` and `plan-M-45` were built; the rest are single-line edits.
- `L-6`: `IsWholeDay` returns `datedFlag` only (`SkemaEndpoints.cs:160`).
- No new local (Unit-visible) mutation; L-6 is Docker-only.

## Colour table (derived from the patches, not run)

**R** = red, **.** = green.

| Fact | M-6 | M-8 | M-9 | M-10 | M-37 | M-45 | L-3 | L-4 | L-5 | L-6 |
|---|---|---|---|---|---|---|---|---|---|---|
| Day-bound refusal | . | . | . | . | . | . | R | . | . | . |
| Day-bound acceptance | . | . | . | . | . | . | R | . | . | . |
| Day-bound parity (both hosts) | . | . | . | . | . | . | . | . | . | . |
| Open-year in-lock carryover | . | . | . | . | . | . | . | R | R | . |
| Settled in-lock carryover | R | . | R | . | . | . | . | . | R | . |
| `InLockGate_FirstSaveOfTwoDays` | R | . | . | . | . | . | . | . | . | . |
| `InLockGate_SecondBooking` | R | . | R | . | . | . | . | . | . | . |
| `ClearingMistakenWork_RaiseUngated` | . | R | . | . | . | . | . | . | . | . |
| `MixedSave_...Succeeds(repost=false)` | . | R | . | . | . | . | . | . | . | . |
| `MixedSave_...Succeeds(repost=true)` | . | . | . | . | . | . | . | . | . | . |
| `MixedSave_...Refused` (both shapes) | . | . | . | . | . | . | . | . | . | . |
| `Refusal_WithCarryover` (advisory) | . | . | . | . | . | . | . | . | . | . |
| (b) `SecondSaveBeyondRemaining` | . | . | R | . | . | . | . | . | . | . |
| (c) `ClearInSettledYear` | . | . | . | R | . | . | . | . | . | . |
| (d), `AfterEveryWrite` | . | . | . | R | . | . | . | . | . | . |
| `SettledYearSequence_...` | . | . | . | R | . | R | . | . | . | . |
| `SettledYearSave_EmitsRevaluedWithheld_NoAdjusted` | . | . | . | . | . | R | . | . | . | . |
| `FirstSaveIntoSettledYearWithoutBalanceRow` | . | . | . | . | R | . | . | . | . | . |
| Whole-day part-day refusal | . | . | . | . | . | . | . | . | . | R |
| Whole-day catalogue | . | . | . | . | . | . | . | . | . | R |
| Whole-day acceptance | . | . | . | . | . | . | . | . | . | . |
| everything else, all Unit facts | . | . | . | . | . | . | . | . | . | . |

The M-11, M-12, M-13, M-40 and M-47 columns are predicted: green on every fact listed. M-36 is predicted red only on the re-pinned settled profile facts.

**Distinct patterns** (the facts each mutation turns red):
- **M-8:** the ungated-rise fact and the not-re-posted mixed save.
- **M-6:** the first in-lock fact. The settled-carryover fact's pattern is M-6, M-9 and L-5 together.
- **M-9:** (b).
- **M-10:** (c).
- **M-37:** the first-save fact.
- **M-45:** `SettledYearSave_EmitsRevaluedWithheld_NoAdjusted`.
- **L-3:** the two day-bound facts.
- **L-4:** the open-year fact, which L-5 shares.
- **L-6:** the whole-day refusal and the catalogue fact.

## CI-pending
Every new Docker fact runs only in CI. Three assumptions there are untested:
- the 2099 `effective_from` update is accepted for AC's CARE_DAY rows;
- the quota path passes through the live open read;
- the January 2025 catalogue anchor is uncovered.

The colours of pre-existing Docker suites under any mutation were not checked.
