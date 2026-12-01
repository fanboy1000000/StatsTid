# TASK-15000-T fix-up report (test-qa, verbatim; branch `s150-15000-t`, new tip `d454fafe`, one commit on `ed03a61a`)

**Branch `s150-15000-t`, new tip `d454fafe`** (one new commit on `ed03a61a`). The commit touches only `tests/**`. All gates are green and there was no compile error in any mutation.

### What was added
1. **Profile-config refusal (W1).** New fact `EvaluateAbsenceAllocationRouteTests.ConfigOfAnotherOkVersion_IsRefused_400FixedSentence`.
   - Setup: an HK/OK26 profile, an HK/OK24 config and entries. Expect: 400 with "The agreement configuration names another agreement code or OK version than the profile."
   - It is non-Docker and kind N.
2. **Decimal-scale pin.** New fact `DayAllocationRoundingTests.AFittingRow_KeepsItsStoredScale_7_4_Not_7_40`. It passes planned `7.40m` and stored `7.4m`, and asserts the serialized text is exactly `"7.4"`.
3. **Doc fixes.**
   - `DayAllocationCaseTableTests.cs`: the `Allocate_EachRow` red conditions no longer list M-4 and now list M-7. The class doc says the non-vacuity fact is not mutation-proved and `fits-day-unchanged` is kind R.
   - `ScreenParityTests.OverBoundDay_ScreenEqualsPayroll` now says the browser half of AC-0.10 is TASK-15005's vitest.

### New mutations
All were run in a detached worktree at `d454fafe` and reverted with `git checkout -- .`. Suites run in each: full Unit and Regression `Category!=Docker`.

| Id | Change | Red facts | Quoted failure |
|---|---|---|---|
| M-7 | `DayAllocation.cs`: whole-day class takes `Math.Min(stored, room)` instead of `room` | 3: `care-day-after-raise-to-40h` in `Allocate_EachRow`, `Core_PerDay` and `AbsenceRule_Lines`. Nothing else in Unit (1896/1899) or Regression (185/185). | `Expected: [8,0]  Actual: [7,4]` |
| M-8 | `RuleRegistry.cs:391`: `ProfileConfig(profile, config)` → `config!` | 2 Regression: the new `ConfigOfAnotherOkVersion_...` and `HalfSentRequest_IsRefused_400FixedSentence`. Unit unaffected. | `Expected: BadRequest  Actual: OK` |
| M-9 | `DayAllocation.cs`: delete `if (share == stored) share = stored;` | Only the new scale fact. | `Expected: "7.4"  Actual: "7.40"` |

- **M-8 is not purely "skip the check".** The pass-through also drops the null-config refusal, so the entries-only half-sent fact goes red too. The new fact is red for the intended reason.
- **M-9 settles the NOTE.** With the two lines deleted and the new fact absent, Unit and non-Docker Regression stayed green apart from that fact. The scale rule is now pinned.
- **My first M-8 attempt was wrong.** The substitution lacked `/g`, so it mutated the first `ProfileConfig` call (line 219, the `evaluate` route), not line 391. Everything stayed green. I redid it targeted at line 391 by line number.
- **The first attempt shows a possible gap.** Replacing the call at line 219 with `config!` kept all Unit and Regression `Category!=Docker` facts green. I did not investigate it, and it is outside this task. Please check whether line 219's profile-config check has any test that can fail.

### Corrected evidence claim
The earlier "34 new facts each turn red" was wrong. The correct statement is below.

**Under M-1 to M-6, 27 of the 34 new Unit facts go red.** These 7 never go red:
- `fits-day-unchanged`, in all 3 theories: kind R, an existing behaviour kept.
- `care-day-after-raise-to-40h`, in all 3 theories: red only under M-7.
- The table-presence fact: non-vacuity, red only if the table is edited.

**Adding M-7, 30 of 34 go red.** The remaining 4 are:
- the 3 `fits-day-unchanged` rows (kind R);
- the table-presence fact (non-vacuity).

The scale fact (M-9) brings the count of new Unit facts to 35. Of those 35, 31 are mutation-red and 4 are not.

**Correction to M-1.** The Unit breakdown is 7 + 7 + 7 + 2 + 1 = 24, not "6 + 7 + 7 + 2 + 1". `Allocate_EachRow` has 7 reds, not 6. So 24 was right and the breakdown I printed was wrong.

**New fact counts.**

| Suite | New facts |
|---|---|
| Unit | 35 (1864 → 1899) |
| Regression, non-Docker | 6 |

### Gates (at `d454fafe`)
- **Build:** 0 errors, 146 unique warnings.
- **Unit:** 1899/1899.
- **DemoSeed:** 180/180.
- **Regression `Category!=Docker`:** 185/185 (179 + 6).
- **GOLDEN-CHECK:** the golden diff over the four frozen paths prints nothing.
- **`git diff --stat 2b787308 HEAD -- src`:** prints nothing.
- **Marker census:** unchanged, one (b) history hit remaining (`RestPeriodNotCheckedTests.cs:293`).
