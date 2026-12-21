TASK-15113-T-REPORT

Written to the main checkout's reports folder (not committed on the branch).

## First action
- HEAD before the merge: `e993b979` (TASK-15113's tip). Local master: `733ea31f`. Merge commit (HEAD after): `d590553e`. It brought TASK-15112's files and the cast file.
- My commits on top: `b9d298f9` (commit 1: csproj link + Theory), `66e6e41c` (commit 2: skip-list test + the Skip(1) comment). Final tip `66e6e41c`.

## The tests (`tests/StatsTid.Tests.DemoSeed/TestPanelCastTests.cs`, new; csproj gets one `None` link `Cast\testpanel-cast.json`)
1. `Full_Seed42_TheCastExistsAndTheThreeGuaranteedMonthsHold` (Theory, 3 rows: 2026-06-15, 2026-12-01, 2027-01-01). **Kind F.**
   - Reads the cast from the test output with System.Text.Json (never a copy). Non-vacuity: it holds 7 people, and exactly Dorte/Klaus/Charlotte carry `guaranteedMonth`.
   - Per person: exists with the cast's `name`, `agreementCode`, `okVersion`; holds the cast's `roleId` (EmployeeRoles + PrivilegedRoles); Klaus' `partTimeFraction` equals his `ProfileEdits` entry.
   - The three: leader is `demo_styx1_0025`, active, non-manager, a ReportingEdge to her. In the month before the reference date there is exactly one activity entry with the outcome Dorte `NONE`, Klaus `EMPLOYEE_APPROVED`, Charlotte `REJECTED`; no absences for Dorte and Charlotte. The expected outcomes are hard-coded from AC-4 and the cast is asserted to agree with them.
   - **`demo_admin`** is not a DemoUser. It was checked from `SqlEmitter.Emit(dataset)`: a regex on its users row (id, name "Demo Global Admin", agreement AC, OK24) and the substring of its `GLOBAL_ADMIN` / NULL / `GLOBAL` role row, plus `SqlEmitter.DemoAdminId`. The cast's name and agreement are the expectation.
   - Red conditions are in its docstring. It names no member the sprint creates, so it compiles on the base.
2. `Full_Seed43_AllThreeGuaranteesAreRecordedAsSkipped` (Fact, full, seed 43, 2026-12-01). **Kind N**, red by M-D2. Asserts `SkippedGuarantees` names exactly `_0304`, `_1424`, `_1986` (sorted, so the generator's order is not over-pinned), each with a non-empty reason. Q-1 (B).

## The F red (at commit 1, `b9d298f9`)
- Detached worktree at `b9d298f9`, `git diff 49a398c8 e993b979 -- tools/StatsTid.DemoSeed | git apply -R` (4 files reverted). Commit 1 has no `SkippedGuarantees`, so it compiles with the revert. (Commit 2 would not, as the brief says.)
- Result: **3 failed, 0 passed**. One failure per date:
  - 2026-06-15: `demo_styx1_1986 must have exactly one 2026-05 activity entry (has 0)`
  - 2026-12-01: `demo_styx1_1986 must have exactly one 2026-11 activity entry (has 0)`
  - 2027-01-01: `demo_styx1_1986 must have exactly one 2026-12 activity entry (has 0)`
- Each run stops at the first failing assertion (Dorte, the first guaranteed person), so Klaus' and Charlotte's assertions were not reached on the base. Charlotte's no-absence assertion has its own red in M-D1.
- Worktree removed with `--force` and pruned; nothing copied back. Green at the tip: 3/3 (before and after the assertion-message rewrite, which is why commit 1 was amended before the red run).

## M-D1 and M-D2 (detached worktrees at `66e6e41c`, mutation applied in the worktree only)
- **M-D1**: `Guarantee(RejectedMonthPersonaUserId, "REJECTED", clearAbsences: true)` -> `clearAbsences: false` (`DemoGenerator.cs`). Red: only the Theory row 2026-06-15 (4 run: 1 failed, 3 passed). Quote: `demo_styx1_1424's 2026-05 month must carry no absence (has 1)`. The other two dates stay green: Charlotte has no entry there, so the guarantee adds one with no absences. This is the expected "Charlotte REJECTED with no absence" assertion only.
- **M-D2**: `_skippedGuarantees.Add(new SkippedGuarantee(userId,` -> `_ = (new SkippedGuarantee(userId,` (the skip not recorded; compiles). Red: only `Full_Seed43_AllThreeGuaranteesAreRecordedAsSkipped` (1 failed, 3 passed). Quote: `Expected: ["demo_styx1_0304", "demo_styx1_1424", "demo_styx1_1986"]` / `Actual: []`.
- Both worktrees removed and pruned.

## Measured
- `dotnet build StatsTid.sln -m:2`: exit 0, 0 errors, **145 warnings** (= baseline), CA2100 distinct sites **114** (≤ 114).
- `dotnet test tests/StatsTid.Tests.DemoSeed --no-build`: **207 passed, 0 failed** = TASK-15113's 203 + 4 (three Theory rows + the skip test). S150 close: 203.
- GOLDEN-CHECK (`git diff --stat 74087931 HEAD -- ...`): prints nothing.
- `git log --stat --no-merges e993b979..HEAD`: my two commits touch only `TestPanelCastTests.cs`, the csproj and `GeneratorStructuralTests.cs` (the comment, as instructed). The other commits listed are master's (TASK-15112 etc.) arriving via the merge.
- `git worktree list`: only my own worktree remains.

## The Skip(1) comment
`tests/StatsTid.Tests.DemoSeed/GeneratorStructuralTests.cs:244-245` reworded to "Distinct from the FIRST active non-manager: `Skip(1)` keeps the STYX1 local admin at `demo_styx1_0285`, the cast's local admin, and the committed SQL byte-identical." Comment only; no code, no value. (Commit 2.)

## Brief contradictions
None. (The brief's "four new tests: three Theory rows and the skip test" fits: the non-vacuity check lives inside the Theory.)

## Declared deviations
- The brief's gate says "frozen existing DemoSeed tests unedited"; the only existing test file touched is the comment in `GeneratorStructuralTests.cs`, which the Orchestrator ordered.
- Klaus' `partTimeFraction` is checked against `Manifest.ProfileEdits`, and `demo_admin` by regex/substring on the emitted SQL (a partial check of that row, not a full parse).

## Not built / not checked
- The command line's skip line (`Program.cs`) is not tested (as the brief says).
- Docker-gated tests: none added; none claimed.
- The Theory's F red shows Dorte's assertion only per date (see above); Klaus' `EMPLOYEE_APPROVED` has no mutation of its own (it already held on the base at seed 42).
- Unit/Regression/Smoke suites not run (out of scope; no change there).

## Found, not fixed
None.

## Shortcuts taken
None.

## Gate results
Build 0 errors / 145 warnings / CA2100 114; DemoSeed 207/207; F red shown (3/3 red on the reverted tree); M-D1 and M-D2 red as specified; GOLDEN-CHECK clean; no stale worktree.

## Fix-up 1 (Step 5a cycle 1)
Branch tip before: `a67c79bb` (Orchestrator's README commit). My commit: **`a90db618`** (tests only: `TestPanelCastTests.cs`). No `tools/**` touched. No existing expected value changed.

**N-1 (done).**
- Search: full-scale seed 42, the 1st of every month 2025-01 .. 2027-12 (36 dates, none failed to generate), with the three guarantee calls switched off in a scratch detached worktree so the random draw could be read. Scratch test and worktree removed; nothing copied back.
- Dorte has a random entry in the month before at 2025-01-01 (REJECTED, 2 absences), **2026-04-01 (March 2026: REJECTED, 2 absences)** and 2027-09-01 (REJECTED, 2 absences).
- Chosen: **2026-04-01**, added as a fourth Theory row. Klaus has a random `APPROVED` entry there too.
- Red: mutation `Guarantee(UnsentMonthPersonaUserId, "NONE", clearAbsences: false)` (detached worktree at `a90db618`): 1 failed, 207 passed. Row 2026-04-01: `demo_styx1_1986's 2026-03 month must carry no absence (has 2)`. Green on the tip.

**N-2 (done; it did not survive).**
- Mutation: delete `existing.PeriodOutcome = outcome;` (`DemoGenerator.cs:764`), over the whole DemoSeed suite, at `a90db618`: **2 failed**, 206 passed.
  - Row 2027-01-01: `demo_styx1_0304's 2026-12 month must be EMPLOYEE_APPROVED (is NONE)`.
  - Row 2026-04-01: `demo_styx1_1986's 2026-03 month must be NONE (is REJECTED)`.
- So the 2027-01-01 row already killed it (Klaus' random December outcome is `NONE`, which the reviewer could not see); the new date adds Dorte's. I did not run the mutation against the suite before the fix-up, so "unproven" is now "pinned by two rows", and I did not separately prove that the 3 original rows alone were enough (2027-01-01 was one of them, so they were).

**N-3 (done, green).** In the per-person loop for the three: `ds.Manifest.UnitPlans` is non-null and some `DemoUnit` with `UnitKey == "demo_styx1_0025"` has the person in **`MemberUserIds`**. Message: `<id> must be a member of the unit led by demo_styx1_0025`. Green on all four rows. Not mutated (no mutation was asked).

**N-4 (done, green).**
- For every cast person (not `demo_admin`) whose cast row has no `partTimeFraction`: `Assert.DoesNotContain(Manifest.ProfileEdits, e => e.EmployeeId == id)`.
- `Assert.Equal(cast demoPassword, ds.Manifest.Password)` (the `DemoManifest.Password` property). `ReadCast` now returns the password and the people.
- Green on all four rows. Not mutated.

**Measured.** `dotnet build StatsTid.sln -m:2`: exit 0, 0 errors, 145 warnings (= baseline), CA2100 114 sites. DemoSeed: **208 passed, 0 failed** (207 + the fourth row). `git worktree list`: only my own worktree remains.

**Not built / not checked.** No mutation for N-3 / N-4 (the rulings asked for green assertions only).
