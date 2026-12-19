TASK-15054-T-FIX-C1-REPORT

**Summary**

All three items are done, in one commit on `s150-15054`. Only `tests/**` changed; the source, docker, tools, frontend and docs diff against `3232ee3f` is empty.

- **Item 1(c).** A new fact pins the case the comments warned about. The summary serves `WITHIN_CAP` with 10 removed hours, as recorded.
- **Item 2.** One summary fact and one team-overview fact now send a filled-in `flexOutcome` through the spec-runtime matcher. In a probe I generated the spec and showed both facts pass against it. A bad `capState` turns them red from the matcher, naming the enum.
- **Item 4.** The out-of-scope leader fact now uses a real seeded leader, `mgr02`, and asserts the scope validator's reason. The response cannot tell a real leader from an unknown one, so I softened the docstring to say so. Details are under Item 4 below.

**Item 1(c): `WITHIN_CAP` with removed hours**
- **Change.** `Balance/FlexOutcomeSummaryTests.cs`, new fact `Summary_WithinCap_WithRemovedHours_ServedAsRecorded`, inserted before the LEAVER fact (about `:140-168`). The fact seeds through `FlexLedgerSeed.SeedAsync` with these values:
  - opening 40, closing 6.5, `WITHIN_CAP`, removed 10, `LEFT_SCHEME` exit on 2026-04-09, forfeited 37, deficit 0;
  - stretches `2026-04-01..2026-04-09 ON; 2026-04-10..2026-04-19 OFF; 2026-04-20..2026-05-01 ON`.
- **Why these figures.** This is the engine's off-and-back-on month. The first stretch settles to 47, the cap test removes 10, and the exit forfeits 37. The last stretch ends within the cap at 6.5.
- **Docstring.** It explains that `FORFEITED` and `PAID_1_1` force removed above 0, but the reverse does not hold, because the last stretch's state overwrites an earlier stretch's while its removed hours stay in the sum.
- **Kind.** F.
  - Base `50565d6c` (with the stack's tests overlaid): RED with `KeyNotFoundException`, because there is no `flexOutcome` member.
  - Tip: green.
- **Mutation.** I changed `FlexOutcomeOf` to serve removed hours only under `FORFEITED` or `PAID_1_1`. The fact went red with `Expected: 10 Actual: 0`.

**Item 2: populated `flexOutcome` through the matcher**
- **Change.**
  - `Contracts/S120BalanceSpecRuntimeTests.cs`, new fact `Summary_Get200_RecordedMonth_FlexOutcomePopulatedThroughTheMatcher` (`:190-218`). It seeds a March 2026 `LEFT_SCHEME` exit (2026-03-12, forfeited 1.5, deficit 2.25, closing 4.5), runs the existing matcher, then asserts the object exactly.
  - `Contracts/S116ApprovalSpecRuntimeTests.cs`, new fact `TeamOverview_SubmittedRecordedRow_FlexOutcomePopulatedThroughTheMatcher`, plus `using ...TestSupport;`. It seeds a February record for the fixture's `s116a_e4` (EMPLOYEE_APPROVED), reads month 3 as the manager through the matcher, and asserts status, `flexBalanceState` `recorded`, month `2026-02` and the object.
- **Kind.** F.
  - Base: both RED with `KeyNotFoundException`.
  - Tip: green.
  - The facts bite on their own values before the spec declares the member.
- **Probe proof** (detached worktree `p15054t`, local cluster on port 55654, shim, all through the shared lock). The probe is removed and the cluster stopped and deleted.
  - **Generate the spec, into the probe only:** `dotnet run --project src/Backend/StatsTid.Backend.Api -- --openapi <probe>/docs/api/openapi.json`. This added 82 lines, and the diff shows the `flexOutcome` required members and enums.
  - **Run `Rtip`:** all four new facts, including both matcher facts, pass against the regenerated spec.
  - **Mutation, mutating `FlexOutcomeOf` to `CapState: "BOGUS_STATE"`, run twice:**

    | Spec | S120 and S116 facts | Where it fails |
    |---|---|---|
    | Committed (before the REGEN) | red | on the fact's own value assertion; the matcher stayed silent, as expected |
    | Regenerated (after the REGEN) | red | from the matcher: `flexOutcome.capState: runtime value "BOGUS_STATE" is NOT in the schema's enum set [ NO_CAP_CONFIGURED, WITHIN_CAP, FORFEITED, PAID_1_1, OFF_SCHEME ]` |

    So the matcher becomes a live check after the REGEN. The `Summary_WithinCap` fact also went red under the same mutation, on its own assertion.

**Item 4: the out-of-scope leader fact**
- **Change.** `Approval/SiblingReadMonthGateTests.cs`:
  - New constant `OutsideLeader = "mgr02"` at `:60`.
  - `Balance_LeaderOutsideTheScope_Is403_NoOutcomeFigure` now uses it.
  - New assertion `Assert.Contains("Actor scope does not cover target organization", body)`, which is the validator's text at `OrgScopeValidator.cs:225`.
  - The existing no-month-gate-reason and no-figure-or-date assertions stay.
  - The docstring is rewritten.
- **The actor.** `mgr02` is a baseline LOCAL_LEADER in STY05 (user row and role assignment in `init.sql`), disjoint from STY02, so nothing new is seeded.
- **What the body proves.** The 403 carries the scope validator's reason. That reason differs from the month gate's text, from "Target employee not found", and from "No scopes assigned".
- **What it does not prove.** `ValidateEmployeeAccessAsync` reads the actor's scopes from the token, never the actor's own row. An unknown actor with the same token gets the identical response. The docstring says so; seeding a real leader makes the fact say what it names, and the path is unchanged.
- **Kind.** R. It passes on base, and that is stated.
- **Mutation.** Changing the reason text at `OrgScopeValidator.cs:225` turned it red with `Sub-string not found`.

**Declared deviations**
- None against the scope. Two procedure notes:
  - `cluster-up.sh` hangs the shell (the postmaster holds the pipe). I started `pg_ctl` detached instead.
  - I killed the earlier task, which stopped the postmaster, so I restarted it.

**Not built / not checked**
- All four new facts and every Docker fact are Docker-gated. They ran green on the local PostgreSQL 16 cluster through the shim, so they are CI-pending, not locally green.
- I did not run the static pay-inputs lock census (21 / 3) separately. Nothing in `src` changed, and Unit is green.
- I did not add a "dropped required member" mutation. The enum mutation shows the matcher bites.
- GOLDEN-CHECK was run without `DrawFingerprintTests.cs` in the path list; I changed none of those files.
- Mixed line endings: git warns about CRLF normalisation on two files. The index is LF and the working tree CRLF, so the commit normalises; this is not a problem.

**Gate** (stack worktree, `-m:2`, through the lock)

| Check | Result |
|---|---|
| `dotnet build StatsTid.sln -m:2 --no-incremental` | 0 errors, 145 warnings, nothing new |
| Unit | 2533 / 2533 |
| DemoSeed | 203 / 203 |
| Regression `Category!=Docker` | 220 / 220 (no non-Docker fact added) |
| GOLDEN-CHECK against `50565d6c` | prints nothing |
| `git diff --stat 3232ee3f HEAD -- src docker tools frontend docs` | prints nothing |

Docker facts added, CI-pending for CI-W2:
- `Summary_WithinCap_WithRemovedHours_ServedAsRecorded`
- `S120BalanceSpecRuntimeTests.Summary_Get200_RecordedMonth_FlexOutcomePopulatedThroughTheMatcher`
- `S116ApprovalSpecRuntimeTests.TeamOverview_SubmittedRecordedRow_FlexOutcomePopulatedThroughTheMatcher`

`Balance_LeaderOutsideTheScope_Is403_NoOutcomeFigure` was modified, not added.

Disk stayed at 3.4 GB free.

**Commit**
- `b5f6ebb9` `S150 R-5a-154 TASK-15054-T: ...`, with the `Co-Authored-By: Claude Sonnet 5.5` line, on top of `3232ee3f`.

**Paths**
- Worktree: `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\w2d-15054`
- Edited:
  - `tests\StatsTid.Tests.Regression\Balance\FlexOutcomeSummaryTests.cs`
  - `tests\StatsTid.Tests.Regression\Contracts\S120BalanceSpecRuntimeTests.cs`
  - `tests\StatsTid.Tests.Regression\Contracts\S116ApprovalSpecRuntimeTests.cs`
  - `tests\StatsTid.Tests.Regression\Approval\SiblingReadMonthGateTests.cs`
- Progress log: `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15054-T-fix-c1-report.md`