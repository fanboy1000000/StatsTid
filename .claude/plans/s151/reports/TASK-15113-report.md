TASK-15113-REPORT

**Report location.** The harness refused the write to the main checkout's `.claude/plans/s151/reports/`
("isolated in the worktree … edit the worktree copy"), so per Q-3 this report is at
`C:/Users/b200895/AppData/Local/Temp/claude/s/735570340163/scratchpad/reports/TASK-15113-report.md`.
It is not committed on the branch.

## In plain words
The demo generator now promises three of Marianne's (`demo_styx1_0025`) people a fixed month in the
previous month: Klaus a sent month awaiting her approval, Dorte a filled month she has not sent, and
Charlotte a rejected month. Dorte's and Charlotte's months carry no absence. The generator picks the
three by username and draws no random number, so at the default seed every other person's demo data
is byte-for-byte what it was. When one of the three is not one of Marianne's active, non-manager
reports (for example at another `--seed`), that guarantee is skipped: the generator records it and the
command line prints a line naming the person. The exit code stays 0, because TASK-15113-T's CI test is
what fails on a skip (FAIL-006: a printed warning alone reaches nobody). The README and the comments
now point to the cast file as the one list of demo people. The committed demo SQL does not change.

## First action
- Worktree HEAD at start: **`172e1881`**, the last *pushed* master, behind LOCAL master **`49a398c8`**.
- `git merge-base --is-ancestor HEAD master` was true, and `git merge --ff-only master` fast-forwarded to `49a398c8`.
- Branch `worktree-agent-af8c3f027f3aabbc5`; my commit is **`e993b979`** on top of `49a398c8`.

## What changed (line ranges at `e993b979`)
- **`tools/StatsTid.DemoSeed/Generation/DemoGenerator.cs`**
  - `:50`: the private list `_skippedGuarantees`, beside `_movedAbsences`.
  - `:374-379` (the 2f LOCAL_ADMIN comment): `Skip(1)` is now explained by what is true. At the default seed it picks `demo_styx1_0285`, the cast's local admin, and keeping it keeps the committed SQL byte-identical (`CommittedDemoSeedTests`). The login-screen `_0284` claim is gone.
  - `:626-650`: a remark naming the cast file `frontend/src/testpanel/testpanel-cast.json` as the list the ids must match; `LeaderPersonaUserId`'s summary made true (it no longer mirrors `LoginPage.tsx`); the three new constants; the record `SkippedGuarantee`; the property `SkippedGuarantees`.
  - `:733-787`: the guarantee block. The comment is rewritten, the list is cleared on each run, and one local function `Guarantee(userId, outcome, clearAbsences)` is called three times. It replaces the "lowest-numbered report" pick (Q-1 ruled (B)).
- **`tools/StatsTid.DemoSeed/Program.cs`**
  - `:90-95`: the generator is held in a variable so its list can be read. Construction moved out of the `try`, with the same behaviour: the `try` catches only `InvalidOperationException`, and the constructor's one throw (`ArgumentException` for an unknown scale) went to the outer catch (exit 4) before and still does.
  - `:118-122`: after the "wrote manifest" line, one stdout line per skip, `guarantee skipped: <user> — <reason>`, unindented. The exit code is unchanged (0).
- **`tools/StatsTid.DemoSeed/Generation/ScaleConfig.cs`** `:64-76`: **comment only** (authorized at dispatch, Q-2). It now says "Four curations today", lists them, names the cast file and `DemoGenerator.SkippedGuarantees`, and changes "NEITHER curation" to "NO curation". No code line changed.
- **`tools/StatsTid.DemoSeed/README.md`** `:72-106`: "Demo logins" became **"Demo people"**:
  - the five-login table (including `demo_styx1_0284`) is replaced by a pointer to the cast file, as the one list of demo people;
  - a table of the three guaranteed months (Dorte `NONE`, no absence; Klaus `EMPLOYEE_APPROVED`; Charlotte `REJECTED` with the loader's reason, no absence);
  - the skip behaviour and its command-line line;
  - the history sentence about `demo_styx1_0005` dropped, the fact kept;
  - "(The COMMITTED `99-demo-seed.sql` + manifest stay pinned…)" corrected: the manifest is gitignored (`.gitignore:51`), so only the SQL is committed, and it carries people, not months.
  - The section makes no claim about what the login page shows, so it is true now and after TASK-15114 (W2).

## The contract TASK-15113-T builds on (exact)
- **Type and shape.** It is nested in `DemoGenerator` (namespace `StatsTid.Tools.DemoSeed.Generation`):
  ```csharp
  internal sealed record SkippedGuarantee(string UserId, string Reason);
  internal IReadOnlyList<SkippedGuarantee> SkippedGuarantees => _skippedGuarantees;
  ```
  - It is an instance property. Read it after `Generate()`, as `MovedAbsences` is read (`MovedAbsenceLogTests.cs:52-53`); `InternalsVisibleTo` already reaches the DemoSeed tests.
  - From a test the record is `DemoGenerator.SkippedGuarantee`.
  - The list is cleared at the start of the guarantee step on every `Generate()`. It is always empty when `CurateDemoPersonas` is off (smoke).
- **When a guarantee is skipped.** The person is skipped unless all three hold:
  - they are in `Users`;
  - `IsActive && !IsManager`;
  - some `ReportingEdges` entry has `EmployeeId == <id> && ManagerId == "demo_styx1_0025"`.
- **The reason texts.** One template, `$"not an active non-manager report of {LeaderPersonaUserId}; the {outcome} month is not guaranteed"`, so exactly:
  - Klaus: `not an active non-manager report of demo_styx1_0025; the EMPLOYEE_APPROVED month is not guaranteed`
  - Dorte: `not an active non-manager report of demo_styx1_0025; the NONE month is not guaranteed`
  - Charlotte: `not an active non-manager report of demo_styx1_0025; the REJECTED month is not guaranteed`
- **The constants** (all `private const string`, in `DemoGenerator`, `:632-641`):
  - `LeaderPersonaUserId = "demo_styx1_0025"` (already there);
  - `SentMonthPersonaUserId = "demo_styx1_0304"` (Klaus);
  - `UnsentMonthPersonaUserId = "demo_styx1_1986"` (Dorte);
  - `RejectedMonthPersonaUserId = "demo_styx1_1424"` (Charlotte).
- **Order.** Klaus (`_0304`, `EMPLOYEE_APPROVED`), then Dorte (`_1986`, `NONE`), then Charlotte (`_1424`, `REJECTED`). The skip list is in this order.
- **How each guarantee is applied.**
  - If the person has an entry, it is edited: `PeriodOutcome = outcome`, and for Dorte and Charlotte `Absences.Clear()`.
  - Otherwise a `DemoActivity` is appended with the person's `PrimaryOrgId`, `AgreementCode` and `OkVersion`, the activity month, an empty `Absences` and the outcome.
  - Klaus' absences are **not** cleared, as before. AC-4 asks only for his `EMPLOYEE_APPROVED`, and clearing them would change his month at seed 42 (at 2027-01-01 he has one absence).
- **How Klaus' guarantee was built (Q-1 as dispatched: (B)).**
  - By name (`demo_styx1_0304`), under the same rule as the other two. The "lowest-numbered active non-manager report" pick is gone; there is no fallback to another report.
  - At seed 42 it is the same person at every date tried (all other data identical; below).
  - At seed 43 it skips by name. The old pick there was `demo_styx1_0317`, who got an added `EMPLOYEE_APPROVED` month at the base and now gets none.

## The generator runs (Gate item 3; each under the lock, output in `C:/Users/b200895/AppData/Local/Temp/claude/s/735570340163/scratchpad/t15113/gen/`)
| Command (`dotnet run --project tools/StatsTid.DemoSeed [--no-build] -- generate --scale full …`) | Exit | Skip lines | Dorte `_1986` | Klaus `_0304` | Charlotte `_1424` |
|---|---|---|---|---|---|
| `--seed 43 --reference-date 2026-12-01 --out …/s43.sql --manifest …/s43.json` | 0 | **3** (below) | no entry; reports to `_0024` | random entry kept: `NONE`, 3 absences; reports to `_0013` | no entry; reports to `_0018` |
| `--seed 42 --reference-date 2026-06-15 --out …/s42-2026-06-15.sql --manifest …/s42-2026-06-15.json` | 0 | none | 2026-05 `NONE`, 0 absences, 19 work days (added) | 2026-05 `EMPLOYEE_APPROVED`, 0 absences | 2026-05 `REJECTED`, **0** absences, 19 work days (edited; the base had 1 absence, 18 work days) |
| `--seed 42 --reference-date 2026-12-01 …` | 0 | none | 2026-11 `NONE`, 0, 21 work days (added) | 2026-11 `EMPLOYEE_APPROVED`, 0 | 2026-11 `REJECTED`, 0, 21 work days (added) |
| `--seed 42 --reference-date 2027-01-01 …` | 0 | none | 2026-12 `NONE`, 0, 21 work days (added) | 2026-12 `EMPLOYEE_APPROVED`, 1 absence, 20 work days (unchanged) | 2026-12 `REJECTED`, 0, 21 work days (added) |

The seed-43 skip lines, verbatim:
```
guarantee skipped: demo_styx1_0304 — not an active non-manager report of demo_styx1_0025; the EMPLOYEE_APPROVED month is not guaranteed
guarantee skipped: demo_styx1_1986 — not an active non-manager report of demo_styx1_0025; the NONE month is not guaranteed
guarantee skipped: demo_styx1_1424 — not an active non-manager report of demo_styx1_0025; the REJECTED month is not guaranteed
```
At seed 42, all three report to `demo_styx1_0025` at all three dates.

**Independent checks** (node scripts in the same scratch folder; the base is PRE-1's manifests, produced by the base code):
- **Nobody else moves.** Each new manifest was compared with PRE-1's manifest for the same seed and date, with only the three people's activity entries removed:
  - **identical** at all three seed-42 dates;
  - at seed 43, identical once `demo_styx1_0317` (the old pick) is also removed.
- **Activity counts:** 494 → 495, 491 → 493, 482 → 484 (Dorte added everywhere; Charlotte added where she had no entry); seed 43: 469 → 468 (no added month for `_0317`).
- **The SQL does not change.** The generated SQL at 2026-06-15 is byte-identical to the committed blob (`git show HEAD:docker/postgres/99-demo-seed.sql`). The other three runs' SQL is byte-identical to PRE-1's.
  - A raw `cmp` against the working-tree file differs at line 1, byte 80, only because `core.autocrlf=true` checks the file out with CRLF. `CommittedDemoSeedTests` normalizes line endings (`GoldenLegacyPinTests.Normalize`).
- **`git status --porcelain`** after the runs: only my four edited files (before the commit). No SQL, no manifest and no ignored `demo-manifest*.json` was written into the repository.

## The censuses (true counts, every hit classified)
**Census 1** — `git grep -n "CurateDemoPersonas\|LeaderPersonaUserId\|MovedAbsences" -- tools tests`: **14 at the base (as the brief says), 15 at `e993b979`.**

| Hit | Class |
|---|---|
| `tests/StatsTid.Tests.DemoSeed/MovedAbsenceLogTests.cs:18`, `:53` | (b) expected, unchanged: they read `MovedAbsences`, which I did not touch |
| `DemoGenerator.cs:191`, `:195` | (b) expected, unchanged: the `MovedAbsences` property and its doc; line numbers +1 from `:50` |
| `DemoGenerator.cs:380` | (b) expected, unchanged: the LOCAL_ADMIN gate (code unchanged; its comment above was edited) |
| `DemoGenerator.cs:632` | (a) authorized: `LeaderPersonaUserId`, summary rewritten |
| `DemoGenerator.cs:733`, `:746`, `:754`, `:757` | (a) authorized: the guarantee block's comment, gate, condition and reason text |
| `ScaleConfig.cs:78`, `:125` | (b) expected, unchanged: the property and the full-scale setting (lines +3 from the comment edit; the comment itself is Q-2-authorized) |
| `README.md:84`, `:93`, `:105` | (a) authorized: the rewritten section |

The +1 comes from the README now naming `LeaderPersonaUserId` (`:93`). At the base the census had 8 hits in `DemoGenerator.cs` (`:190`, `:194`, `:378`, `:625`, `:627`, `:710`, `:718`, `:722`); now it has 8 at different lines, because `:625`'s cref to `CurateDemoPersonas` left with the old summary and `:757` names the constant.

**Census 2** — `git grep -n "_0284\|Test-personaer\|LoginPage" -- tools tests docker`: **12 at the base (as the brief says), 6 at `e993b979`.**
- Gone (a): `DemoGenerator.cs:375`, `:624`, `:625` and `README.md:75`, `:79`, `:95`.
- Remaining (b), expected and unchanged, frozen (Block G): `docker/postgres/99-demo-seed.sql:318`, `:2318`, `:4144`, `:6144`, `:7617`, `:9617`. They are SQL rows for `demo_styx1_0284` and `demo_styx2_0284`.

## Measured
- **`dotnet build StatsTid.sln -m:2`**: exit 0, **0 errors, 145 warnings** (= the baseline 145; 145 distinct sites).
  - By rule: CA2100 114, xUnit2031 21, xUnit1031 4, xUnit2013 2, xUnit2030 1, xUnit2029 1, CS0618 1, CS0108 1.
  - **CA2100 distinct sites: 114** (≤ 114).
  - **No warning under `tools/`**, so the change adds none.
- **DemoSeed:** **203 passed, 0 failed** on the base (`49a398c8`, re-measured first) and **203 passed, 0 failed** at the change, unedited. The named pins passed (from the TRX):
  - `CommittedDemoSeedTests` (1);
  - `DrawFingerprintTests` (2);
  - `GoldenLegacyPinTests` (2);
  - `MovedAbsenceLogTests` (3);
  - `GeneratorStructuralTests.Full_LeaderPersona_AlwaysHasAPendingUnitMember_RegardlessOfMonth` (3: 2026-06-15, 2026-08-01, 2026-02-01). Under (B) it stays green.
- **The build lock** was taken for every build, test and run (none waited; none stale), and is released.

## Cross-domain needs
1. **`tools/StatsTid.DemoSeed/Generation/ScaleConfig.cs:64-76`.** Authorized at dispatch (Q-2) and **done in this commit**, comment only. It now says:
   > Curate the fixed demo people of the demo cast (`frontend/src/testpanel/testpanel-cast.json`), so the manual-testing dataset reliably demonstrates each role's surfaces. Four curations today, all in `DemoGenerator`: (1) one dedicated ORG-scoped `LOCAL_ADMIN` per tree (the demo world otherwise had no LocalAdmin — only the thin-data baseline); and (2)–(4) three named active non-manager reports of the leader persona each guaranteed a month in the activity month, whatever the random activity sample drew: a sent month awaiting approval (`EMPLOYEE_APPROVED`), a filled unsent month (`NONE`) and a rejected month (`REJECTED`), the last two with no absence. A guarantee whose person is not such a report in the draw is skipped and named (`DemoGenerator.SkippedGuarantees`). OPTIONAL and default-OFF … NO curation consumes a `Random` draw … Enabled on `Full` only.
2. **`tests/StatsTid.Tests.DemoSeed/GeneratorStructuralTests.cs:244-246`** (test file, not my scope).
   - The comment explains the `Skip(1)` assertion by "the login screen's plain-Employee persona (the FIRST active non-manager)". That is true until TASK-15114 (W2) moves the login page onto the cast, and false after, since `_0284` is in no list.
   - Proposed sentence: *"Distinct from the FIRST active non-manager: `Skip(1)` keeps the STYX1 local admin at `demo_styx1_0285`, the cast's local admin, and the committed SQL byte-identical."* The assertion itself stays valid.
   - Suggested owner: TASK-15113-T or TASK-15114's paired pass.
3. **`.claude/skills/launch-demo-system/SKILL.md:17`** ("Demo logins … mirror the dev-only Test-personaer panel"): the Orchestrator's, already planned as O-7. Listed only so the README and the skill agree.

## Brief contradictions (claim · what the code shows · file:line)
- **The leader pin's span.** Claim: "`GeneratorStructuralTests.cs:261-288`" (P-5; the ledger's AC-4 row). The code: the file has 287 lines; the pin runs `:261` (its comment) to `:286` (the method's close), and `:287` closes the class. Gate item 2's `:261-286` is right.
- **The planner's own note "the edit-or-add block is `:728-749`"**: verified. At the base `:728` is `if (report is not null)`, `:749` its close, `:750-751` close the gate and the method, and `:753` is `PickNonBoundaryWeekday`'s summary.
- **PRE-1's "at seed 43 … every guarantee skips"**: now true, by run (three skip lines above), on the (B) reading as ruled.
- **All other existing-code claims I relied on matched the code:** `:644-751`, `:710-750`, `:718`, `:107`/`:130`/`:138`, `:634-641`, `:49`/`:184-190`, `ScaleConfig.cs:122`, `Program.cs:84-86`/`:93`, `DemoLoader.cs:804`, `README.md:72-100`/`:77-83`, and the census counts 14 and 12.

## Declared deviations
- **None from the spec.**
- For the Orchestrator's record:
  - the `ScaleConfig.cs` comment edit is outside the ledger's file list, but authorized by Q-2;
  - the report is at the Q-3 fallback path.

## Not built / not checked
- **Not built:**
  - guarantees at smoke scale (the never-extras' "Not built");
  - separate reason texts for the sub-causes (person missing, inactive, a manager, reporting elsewhere). One text names the condition the brief states. The person and the guaranteed outcome are named; the sub-cause is not.
- **No test written** (TASK-15113-T's).
  - The command line's skip line is covered by no test (15113-T's "Not built"). I showed it by the seed-43 run above.
- **The loader was not run** against the new manifests. The checks below need the Docker demo stack: **owner-pending**.
  - Dorte's `NONE` month is saved and not sent.
  - Charlotte's `REJECTED` month is sent by `demo_admin` and rejected by HR with "Demo: returneret til korrektion.".
  - Both months pass the send gates (coverage, allocation balance).
- **Unit, Regression and Smoke suites not run.** The gate names only DemoSeed, and no file they build against changed.
- **The cast file does not exist on this branch yet** (TASK-15112 writes it). The README link and the comments that name `frontend/src/testpanel/testpanel-cast.json` become true when 15112 merges, which is before this stack merges (dispatch order).

## Found, not fixed
- **`tools/StatsTid.DemoSeed/README.md:52-53`**: "The steps above use the pinned committed manifest (activity in May 2026 …)".
  - The manifest is not committed (`.gitignore:51`); step 1 generates it at the pinned default date.
  - It is in an authorized file but outside the section I was asked to change, so it is reported rather than fixed.
  - Proposed text: "The steps above generate the manifest at the pinned reference date (activity in May 2026 …)".

## Shortcuts taken
- None.

## Gate results
1. Build: 0 errors, 145 warnings (baseline), CA2100 114 distinct (≤ 114); exit 0 read from the unpiped command (output redirected to a file, not piped).
2. `dotnet test tests/StatsTid.Tests.DemoSeed --no-build`: 203/203 green, unedited (base 203); the five named pins green.
3. Generator runs: seed 43 exit 0 with 3 named skip lines; seed 42 at 2026-06-15, 2026-12-01, 2027-01-01 exit 0 with no skip line; the three people's entries as tabled; `git status` clean of run output.
4. GOLDEN-CHECK `git diff --stat 74087931 HEAD -- docker/postgres/99-demo-seed.sql tests/StatsTid.Tests.DemoSeed/Golden tests/StatsTid.Tests.DemoSeed/DrawFingerprintTests.cs frontend/playwright.config.ts` at `e993b979`: **prints nothing**.
5. Censuses: 14 → 15 and 12 → 6, every hit classified above.

Commit: `e993b979` "S151 TASK-15113 …" on `worktree-agent-af8c3f027f3aabbc5`, with my harness's Co-Authored-By line. Not merged.
