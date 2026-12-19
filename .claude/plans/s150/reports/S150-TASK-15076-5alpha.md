Step 5α Constraint Validator report for TASK-15076 (S150), covering `14ef8cc8..3421c6e4`. I read the diff and ran greps in the worktree. I did not build or run tests.

**Per checklist item**

- **Files within scope: PASS.** `git diff --name-status` lists exactly six files: `WeeklyContext.cs` (D), `WeeklyContextTests.cs` (D), `DayNorm.cs` (M), `DayNormTests.cs` (M), `MonthlyTimelineCore.cs` (M) and `MonthlyTimelineCoreTests.cs` (M). Nothing under `docs/**`, `CLAUDE.md`, the solution file, `docker-compose.yml`, `docker/**` or `frontend/**` was touched. No project file lists the deleted files.
- **Grants not exceeded:**
  - `DayNorm.cs`: PASS. Only `ForDay` is deleted, and the remark on `ForWeekday` now points at `MonthNorm.ForDay`. `ForWeekday` and `IsWeekday` are unchanged.
  - `DayNormTests.cs`: PASS. The `ForDay` lines are gone from `DayNorm_Fraction0811_Norm600_Threshold100_649`, and `DayNorm_Weekend_Zero` and `DayNorm_PublicHolidayWeekday_StillCarriesTheNorm` are retired whole with their reason. The class docstring is rewritten and the now-unused `Monday` field is removed. The remaining `Assert.Equal(6.00m / 6.49m, ForWeekday…)` lines and the theory rows are untouched, so no expected value changed. Removing `Monday` is a small extra, but it is dead code that only the deleted lines used, so I count it as part of the grant.
  - `MonthlyTimelineCore.cs`: PASS. The guard `if (day > _periodEnd) return -1;` is deleted from `PieceIndexOn` (now at `:541`). Both callers bound the day at `_periodEnd` first: `IsInPeriodAndEvaluated` at `:515` and the `InPeriodDays` loop at `:527`. The cutoff guard stays.
  - The 5-line summary added on `PieceIndexOn` (`:536-540`) is a deviation that I judge acceptable. It is a doc comment only, and its claim about the callers is true (`:515`, `:527`). It documents the removed guard (R-D99), so it falls within "make the remark true". FLAG (minor, informational): it is not in the grant, so the Orchestrator should accept it explicitly.
  - `MonthlyTimelineCoreTests.cs`: PASS. Both hunks are inside `///` comment lines (`:38` and `:522-526`). No code token changed.
- **Rule logic only in the rule engine: PASS.** The change is a deletion plus comments. `PieceIndexOn` is in `src/RuleEngine`, and the removal is behaviour-neutral because the callers already bound the day.
- **Determinism: PASS.** No clock, random or I/O was added.
- **No secrets: PASS.** The diff has no secret or password matches.
- **No `Skip =`: PASS.** The diff adds none.
- **No `[Trait]` removed: PASS.** The diff removes no `Trait` line. The deleted `WeeklyContextTests.cs` had no `Trait` or `Skip` at `14ef8cc8`.
- **No untagged `shortcut(pending)`: PASS.** The diff has no occurrence.
- **Commit prefix and Co-Authored-By:**
  - `2c537fba`: PASS. Prefix is `S150 TASK-15076`, and it ends with `Co-Authored-By: Claude Opus 5.5`.
  - `3421c6e4`: PASS. Same prefix and same trailer.
  - Both are the rule-engine agent's own line, and neither dictates a model.

**Per commit**

- **`2c537fba`: PASS.** It carries the deletions, the `DayNorm.ForDay` removal, the test retirements, the guard deletion and the comment edits. All of it is in scope.
- **`3421c6e4`: PASS.** It changes only the comment lines in `MonthlyTimelineCoreTests.cs`.

**Observed, not in checklist**

- `tests/StatsTid.Tests.Unit/Rules/ScreenParityTests.cs:203` still mentions `DayNorm.ForDay` in a `///` doc comment, so it is now stale. The code is unaffected, since no code reference remains and the build should not break. The task did not grant this file. The Orchestrator should decide whether to fix the comment in a follow-up or handle it at merge.
- The commit message says RETIRE-CHECK's case-insensitive term prints nothing. My case-insensitive grep for `WeeklyContext` and `DayNorm.ForDay` found only that one `ForDay` comment hit, so the `ForDay` term may not be what RETIRE-CHECK watches. The Orchestrator should re-run its own gate.

Brief contradictions: none.

verdict: PASS-WITH-FLAGS
