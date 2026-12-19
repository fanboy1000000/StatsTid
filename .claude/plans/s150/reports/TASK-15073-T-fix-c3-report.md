TASK-15073-T-FIX-C3-REPORT

The fix is commit `0ed1fd0a`, on top of `cdbf9da0`. It changes two test files only (`WeeklyPayrollTests.cs`, `NormCheckRuleTests.cs`). `git diff --stat e104631f HEAD -- src docker tools frontend docs` is empty, and the shim is not committed.

**1. Per-line amounts: built.** WP9 now asserts every exported line's `Amount` is 7.40, beside the existing per-line hours check. It is green on the local cluster at the tip.

**2. Amount mutation: observed red.** I made the mutation in a detached worktree at `PayrollMappingService.cs:154`: `Amount = lineItem.Hours * lineItem.Rate * 1.5m`. WP9 failed on exactly two assertions, and the norm assertions stayed green.
- **Per-part lines:** `Expected: […, 11, 81,40, 81,40), (16-09, 30-09, …, 11, 81,40, 81,40)]  Actual: […, 11, 81,4000, 122,100000), (16-09, 30-09, …, 11, 81,4000, 122,100000)]`.
- **Per-line amounts:** `Assert.All() Failure: 22 out of 22 items in the collection did not pass`, each `Expected: 7,40  Actual: 11,100000`.

**3. Direct entry point: built, observed red.**
- `NormIds_AreExactlyTheThree_AndAnyOtherIdIsNotFound` now also calls `RuleRegistry.EvaluateTimeRule` with the made-up id. It asserts `Success` is false and `ErrorMessage` is `Unknown time rule: NORM_CHECK_NO_SUCH_ID`.
- Mutation L-5c (the made-up id gets a dispatch arm in `EvaluateTimeRule`) turns only this fact red, with `Expected: False  Actual: True`. The docstring names L-5c.

**4. Cosmetic: done.**
- The whitespace-only line in `WeeklyPayrollTests.cs` is removed. It was at line 97 in the working copy, one off from the ruling's 98.
- The class remark near line 46 now says all 12 facts of the class were run locally on a throwaway PostgreSQL 16 cluster, with CI the run of record.

**Counts.**
- Build: 0 errors, 144 warnings.
- Unit: 2569 of 2569.
- DemoSeed: 203 of 203.
- Regression `Category!=Docker`: 220 of 220.
- Cluster: PostgreSQL 16, port 55660, `init.sql` applied (exit 0), fresh mode. All 12 `WeeklyPayrollTests` facts passed (12 of 12), including WP9. The local-only shim extension I used for `Flex_TwoMonths_…` was reversed before the commit.
- Cleanup: the cluster is stopped (`pg_ctl` "server stopped") and its data directory deleted. Nothing listens on 55660. The probe worktrees are removed.
