TASK-15051-T-FIX-C2-REPORT

## Summary
All three items are done, tests only, in two commits on top of `7c50ba69`. The first-action check printed `7c50ba69` and `3e6d8c21` and a clean status.

- **Item 1:** the race fact's docstring now separates what was observed from what is inferred.
- **Item 2:** the transfer fact now seeds an STY02 custom on 11 March 2026. With the seed, L-10 alone (the stretch test removed from `ChangesDay`) turns the fact red, so the seed stays.
- **Item 3:** the two assertions the docstrings promised are now in the fact bodies.
- **Docker status:** the Docker facts ran on the local cluster only. They are CI-pending, not Docker-verified.

## Changes
- **Item 1, `tests\StatsTid.Tests.Regression\Skema\CustomaryDayEmployeeLockRaceTests.cs:29-31`, comment only.**
  - The observed part says: a diagnostic run on the base saw one waiter from the start to the last poll, at 30.0 s ("Only 1"), and the first base run read "Only 0".
  - The inferred part says: "the save's own command timeout is also 30 s, and the two clocks start within milliseconds of each other; when the save's fires first, the last poll finds no waiter".
- **Item 2, `tests\StatsTid.Tests.Regression\Worklist\CustomaryDayRederivationWorklistTests.cs`, transfer fact.**
  - Seed line: `SeedCustomAsync("STY02", new DateOnly(2026, 3, 11), null, new DateOnly(2026, 1, 1), null)`.
  - The helper's real signature matches Fable's line. It defaults to a given-to-all whole-day paid day off, `agreementCode` null, status ACTIVE.
  - The seed goes after the two `SeedExportAsync` calls and before the premises assertions. That is before the STY01 create, and nothing has recounted yet.
  - The docstring gives the reason (seeded so nothing has recounted yet, so the fact tells a recount from a no-op).
  - The docstring's statement of the limit is rewritten to what was observed.
  - The expected values are unchanged.
- **Item 3, same file.**
  - Fact (a) now asserts the AC event's `triggerKind` is `CUSTOMARY_DAY_CHANGE` (via `CustomaryDaysTests.ScalarStringAsync`).
  - Fact (c) now asserts `usedDelta` is −1.0 on the year-2024 event.

## Runs
Local PostgreSQL 16 cluster on port 55652, both facts together, in a detached probe worktree with the shim.
- **Tip** (`7c50ba69` plus my edits): both green, 2 of 2.
- **Base `3f166866`** (src checked out from the base): both red.
  - Fact (a), line 172: expected `(0, 0, 1)`, actual `(1.0000, 1.0, 0)`. It fails at the AC control, as in fix c1.
  - Fact (c), line 291: expected `(0, 0, 1)`, actual `(1.0000, 1.0, 0)`. The 2025 booking is not recounted.
- **L-10 alone** (`f10.json`, applied to `CustomaryDayEndpoints.cs`): the transfer fact is red, and fact (a) stays green (passed=1, failed=1).
  - Failure: expected `(0, 0, 1)`, actual `(0.0000, 0.0000, 2)`.
  - That is the first-year check. The 2025 booking is recounted correctly, but the 2026 booking is also recounted, so the employee has a second `EntitlementBalanceRevalued`. This matches Fable's prediction.

## Declared deviations
None.

## Not built / not checked
- **L-11 alone and L-12 alone were not run with the seed.**
  - The docstring says that without the seed, L-10, L-11 and L-10 + L-11 left the fact green, and that L-10 + L-11 + L-12 turned it red (first-pass observations).
  - It also says L-11 and L-12 were not run alone with the seed.
- **Docker-gated facts:** CI-pending. I ran only the two facts above locally. I did not re-run the rest of the Docker set.
- **The fix-c1 report's "165 warnings" count:**
  - The build summary now says 166, and I could not reproduce the c1 counting method.
  - No warning cites either edited file.
  - Distinct text-based counts do not map onto the earlier 145 + 20 split.
  - I did not diff against a stored c1 warning list. Please treat the 166 versus 165 difference as unexplained.

## Found, not fixed
Nothing new.

## Gate
- **Build:** `dotnet build StatsTid.sln -m:2 --no-incremental -p:WarningsNotAsErrors=NU1903` gives 0 errors.
- **Suites:** Unit 2533/2533, DemoSeed 203/203, Regression `Category!=Docker` 220/220. The lock census tests are inside the Regression run and passed.
- **Golden check** (`3f166866..HEAD` over the DemoSeed Golden folder, the PayPin folder, the demo seed and the fingerprint tests): prints nothing.
- **Source check** (`7c50ba69..HEAD` on `src docker tools frontend docs`): prints nothing. The diff against `7c50ba69` is 2 files, 14 insertions and 7 deletions, both under `tests/`.
- **Cleanup:** the cluster is stopped and deleted, the shim was never committed, and the probe worktree is removed and pruned. C: has 4.9 GB free.

## Commits
- `7e840929`: race fact docstring (item 1)
- `5bf1c3fd`: transfer fact seed and docstring, plus the two assertions (items 2 and 3)

Each message starts `S150 R-5a-152 TASK-15051-T:` and carries my own Co-Authored-By line.

The progress file is `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15051-T-fix-c2-report.md`. The changed files are under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a2f0eb360e7d369fa\tests\StatsTid.Tests.Regression\`.