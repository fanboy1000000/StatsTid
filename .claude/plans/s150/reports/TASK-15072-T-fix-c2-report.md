TASK-15072-T-FIX-C2-REPORT

The replay fact now checks every surviving key against the stored text, and its remark names the assertion that goes red. The `holidayRate` mutation is red on both rows. The `minimumRestHours` mutation you asked for stays green on both rows (see below), so I aimed the second mutation at `holidayRate` instead. Commit `408a33e2` on `584cc2b7`, tests only.

## The change
All edits are in `tests/StatsTid.Tests.Unit/Segmentation/PlanInputsStageOneMembersTests.cs`, in `StoredConfigWithDroppedMembers_ReplaysAsTheRoundTrippedOne`.
- **Comparison against the stored text:**
  - Per config run it asserts that every key the written configuration still holds carries the stored text's own value.
  - Numbers compare by value and strings unescaped, through a new `Comparable` helper.
  - The failure message names the configuration index, the key, and both values.
  - This replaces the old weekly-norm-only assertion, which was subsumed because the weekly norm is a surviving key.
- **Engine-configuration comparison:** the old two-sided check is kept, since the engine configuration must still be identical.
- **Remark:**
  - It no longer claims the engine configurations go unequal under L-11.
  - It now says the stored-text comparison is what goes red, and why the engine comparison alone cannot show it: the round trip writes the altered value back, so both sides agree.
- **Key-set block:** unchanged. Exactly four dropped keys, none a member of the current model. No retired name is spelled.

## The two mutations
Both ran in a detached probe worktree at `408a33e2`. The alias is `[JsonPropertyName("<dropped key>")]` on a write-only member. Each is red on both rows.
- **L-11, aimed at the weekly norm:**
  - Row 1: `configuration 0, key 'weeklyNormHours': stored 37.00, written 64`.
  - Row 2: `configuration 0, key 'weeklyNormHours': stored 8.0, written 79`.
- **Second mutation, aimed at `HolidayRate`:**
  - Row 1: `configuration 0, key 'holidayRate': stored -0.25, written 64`.
  - Row 2: `configuration 0, key 'holidayRate': stored 0.25, written 79`.

The `minimumRestHours` alias you suggested stays green. System.Text.Json applies members in stored-text order, and `minimumRestHours` appears after the dropped key in the fixtures. The real key overwrites the alias, so the mutation changes nothing. `holidayRate` comes before it, so the alias wins and the fact goes red. That is a property of the mutation, not a hole in the fact.

## Gate
- **Build:** `-m:2 --no-incremental` gives 0 errors and 145 warnings.
- **Unit:** 2488 of 2488 green.
- **RETIRE-CHECK:** 8 files, the same allow-list as before.
- **BLOCK-CHECK:** only `BackdateWorklistS144SchemaTests.cs:66`.
- **Non-tests diff:** `git diff --stat 584cc2b7 HEAD -- . ':!tests'` prints nothing.
- **DemoSeed and Regression `Category!=Docker`:** not re-run, since the change is one Unit file.
- **Probe:** the probe worktree is removed, and no cluster was needed this cycle.
