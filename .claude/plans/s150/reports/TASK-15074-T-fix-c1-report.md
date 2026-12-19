TASK-15074-T-FIX-C1-REPORT

Fix cycle 1 is committed as `4ac9877c` on `worktree-agent-aa799147c2417bacd` (parent `275454db`). It is tests only. Staged by explicit path, signed with my own harness line, not merged.

**1. A refused request stores nothing.** The new fact is `OrchestratorTaskReadAuthorizationTests.RefusedRetiredTaskType_StoresNoTaskRecord` (R, Docker, CI-pending).
- It counts `orchestrator_tasks` rows and POSTs `/api/orchestrator/execute` with the retired type and a valid LocalAdmin token.
- It asserts 403, then the exact body, then that the row count is unchanged. The body check is `{"error":"Task type not allowed via /api/orchestrator/execute","taskType":"weekly-calculation","allowedTaskTypes":["rule-evaluation"]}`.
- The class now has a single `RetiredTaskType` constant that the seed and this fact both use, so the type is spelled in one place.
- **Green at my tip:** `OrchestratorTaskReadAuthorizationTests` passes 10/10 on the local cluster (the 9 from before plus this fact).
- **Red under the mutation `15074-T/L-4`:** I made `Program.cs` run `loop.ExecuteAsync` before the access decision but still return the 403. Status and body stay the same, so only the new fact fails, on the row count.
  - Failure: `Assert.Equal() Failure: Values differ; Expected: 3, Actual: 4`.
  - The other nine facts stayed green.
  - The mutation was a patch on `src/Orchestrator/.../Program.cs`, reverted with `git checkout -- src`. It was never committed.
- **Cluster:** port 55660, fresh database per test, with the shim kept uncommitted. I removed the shim edit by hand (`git checkout` would have dropped the new fact). I then dropped all test databases and stopped and deleted the cluster. `pg_isready` on 55660 answers "no response", and the owner's 5432 service was never touched.

**2. Two false remarks.**
- `TimeEntryRouteRetiredTests.cs:19` now reads "which the screens use".
- The `OrchestratorReadAccessTests` GlobalAdmin fact's red is now `15074-T/L-3`.

**3. Label and warning count.**
- **Label:** `OrchestratorReadAccessTests.cs:240` (USR01 → USR42) now carries `// S150 TASK-15074-T:` with the reason.
- **Warning count:** no warning left the build. I ran `--no-incremental` builds of the whole solution at `b20db8ce` and at my tip. Both give 232 warning lines and 116 unique sites, and the sets are identical except one CA2100 whose line number moved. The 145 → 144 I reported earlier was an artifact of incremental builds counting only the projects that recompiled. The new `CountTasksAsync` SQL is a constant, so it adds no CA2100.

**Gate:**
- **Build:** `dotnet build StatsTid.sln -m:2` gives 0 errors. The last build printed "0 warnings" because nothing needed recompiling.
- **Unit:** 2481 green.
- **DemoSeed:** 203 green.
- **Regression `Category!=Docker`:** 220 green.
- **Scope:** `git diff --stat 275454db HEAD -- . ':!tests'` prints nothing.
- **RETIRE-CHECK:** the same 8 allow-list files as before.
- **BLOCK-CHECK:** only `BackdateWorklistS144SchemaTests.cs`.
- **Widened spelling check:** only the two PreWaveOne fixtures.

**CI-pending, for CI-W3:** `Orchestrator_WeeklyCalculationTask_RefusedByName_ComposedStack`, `StoredTaskOfRetiredType_InScopeLocalAdmin_Returns404`, `StoredTaskOfRetiredType_GlobalAdmin_Returns200` and `RefusedRetiredTaskType_StoresNoTaskRecord`. All four are in the changed test files, under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-aa799147c2417bacd\tests\`.

Nothing new to report under "Found, not fixed" or shortcuts.
