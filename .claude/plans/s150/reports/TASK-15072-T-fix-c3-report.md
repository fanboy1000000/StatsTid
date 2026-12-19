TASK-15072-T-FIX-C3-REPORT

Both equal-value leaks are closed, `Comparable` now compares numbers by value, and the remark names the right reds. All three mutations are red on the rows you named. The fix is commit `d5edf71c` on `408a33e2`, one file, tests only.

## The change
All edits are in `tests/StatsTid.Tests.Unit/Segmentation/PlanInputsStageOneMembersTests.cs`, in `StoredConfigWithDroppedMembers_ReplaysAsTheRoundTrippedOne` and its helpers.
- **In-memory variant:**
  - The theory now has 4 rows: each PreWaveOne fixture as stored, and each as a variant. That is +2 Unit rows.
  - In the variant, every configuration's dropped keys are moved to the end of the object and given values no other key holds (9001.5, 9002.5, …).
  - The dropped keys are found as the key-set block finds them, stored keys minus written keys, so no retired name is spelled. The fixtures are untouched.
  - The same key-by-key comparison against the stored text then runs on the variant text. The key-set block, which expects exactly four dropped keys, also runs on the variant.
- **`Comparable`:**
  - Numbers are normalised by decimal value, so 37.00 and 37.0 compare equal.
  - It is now a single helper, next to a small `ReadPlanInputs` helper.
- **Remark:**
  - It explains the as-stored and variant runs, and says L-11 is red in both.
  - L-13 (minimum rest hours) is red in the variant only: as stored, that member's own key is read after the alias and overwrites it. L-14 is red in the variant only.

## Mutations
They ran in a detached probe worktree at `d5edf71c`, now removed. Each is a write-only alias `[JsonPropertyName("<dropped key>")]` on `AgreementRuleConfig`.
- **L-11, dropped key `normPeriodWeeks` onto the weekly norm:** red on all 4 rows. As stored: `configuration 0, key 'weeklyNormHours': stored 37.00, written 64`. Variant: `configuration 0, key 'weeklyNormHours': stored 37.00, written 9004.5`.
- **L-13, the same key onto the minimum rest hours:**
  - Red on both variant rows. The as-stored rows stay green, for the key-order reason above.
  - Payroll fixture: `configuration 0, key 'minimumRestHours': stored 8.0, written 9004.5`.
  - Event fixture: `configuration 0, key 'minimumRestHours': stored 37.00, written 9004.5`.
- **L-14, the dropped key at position 19 (0-based, `overtimeThreshold50`) onto the holiday rate:**
  - Red on both variant rows; as stored it passes, since the key holds the same text as `holidayRate`.
  - Payroll fixture: `configuration 0, key 'holidayRate': stored -0.25, written 9002.5`.
  - Event fixture: `configuration 0, key 'holidayRate': stored 0.25, written 9002.5`.

I did not run an alias from the position-20 key (`overtimeThreshold100`) onto `weekendSundayRate`. The variant covers it by the same mechanism, since both leaks are closed together.

## Gate
- **Build:** `-m:2 --no-incremental` gives 0 errors and 145 warnings.
- **Unit:** 2490 of 2490 green, the 2488 plus the 2 new variant rows.
- **RETIRE-CHECK:** 8 files, the allow-list as before. The new test code spells no retired name.
- **BLOCK-CHECK:** only `BackdateWorklistS144SchemaTests.cs:66`.
- **Non-tests diff:** `git diff --stat 408a33e2 HEAD -- . ':!tests'` prints nothing.

I did not re-run DemoSeed or Regression `Category!=Docker`, since the change is one Unit file.
