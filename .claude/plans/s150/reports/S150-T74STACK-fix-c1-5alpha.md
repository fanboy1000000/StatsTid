**Constraint Validator, Step 5α: TASK-15074 stack fix cycle 1 (`b5a89c1b..4ac9877c`)**

No item failed and nothing needs a flag. I read the diff and the ruling at `.claude/plans/s150/rulings/r5a187.md`. Two evidence reports are also cited below. I did not build or run anything, so the new Docker fact is unrun.

**Per checklist item**
- **Files outside scope: PASS.**
  - `4ac9877c` touches only `tests/**`: `Hosting/TimeEntryRouteRetiredTests.cs`, `Security/OrchestratorTaskReadAuthorizationTests.cs` and `Orchestrator/OrchestratorReadAccessTests.cs`.
  - `275454db` touches only `docker/docker-compose.yml`.
- **`docker-compose.yml` beyond the stated lines: PASS.**
  - The diff has 3 deletions and no additions: the backend-api `ServiceUrls__Orchestrator` line and the `orchestrator: condition: service_started` entry (with its key).
  - Nothing else in the file changed.
- **Determinism: PASS.**
  - The added lines contain no clock, `Guid.NewGuid` or `Random`.
  - The new fact compares the row count before and after and asserts a fixed 403 body.
- **No secrets: PASS.** The added lines contain none.
- **No untagged `shortcut(pending)`: PASS.** There is no "shortcut" in the added lines.
- **No local-PostgreSQL shim: PASS.**
  - The added lines have no `PostgreSqlBuilder`, `PostgreSqlContainer`, `55660` or `STATSTID_LOCAL_PG_FRESH`.
  - The file's existing Testcontainers use (`OrchestratorTaskReadAuthorizationTests.cs:13,126,136`) is unchanged, so it is not a shim.
  - The new `CountTasksAsync` (`:342-348`) reuses the existing `_container`.
- **No `Skip =`, no `[Trait]` removed: PASS.**
  - The diff has no `Skip` and no removed `Trait` line.
  - `[Trait("Category","Docker")]` is still at `OrchestratorTaskReadAuthorizationTests.cs:56`, so the new fact is tagged Docker through its class.
- **RETIRE-CHECK terms in added lines: PASS.**
  - A case-insensitive scan of the added lines for all listed terms found no match.
  - The new `"weekly-calculation"` constant at `OrchestratorTaskReadAuthorizationTests.cs:121` is not a RETIRE-CHECK term.

**Per commit**
- **`275454db`: PASS.**
  - Scope is the compose file only. The prefix and the Opus `Co-Authored-By` are as stated.
  - I did not re-verify the claim that nothing in `src` reads `ServiceUrls:Orchestrator`, because it is not on the checklist.
- **`4ac9877c`: PASS.**
  - The prefix `S150 TASK-15074-T fix c1:` and its own `Co-Authored-By` are correct.
  - The two false remarks are now true. The L-2 to L-3 relabel at `OrchestratorReadAccessTests.cs:198` matches the ruling at `r5a187.md:13` and `TASK-15074-T-report.md:89`. The "weekly calculation" wording at `TimeEntryRouteRetiredTests.cs:19` is fixed.
  - The new Docker fact asserts the 403, the exact body and an unchanged row count. Its cited mutation `15074-T/L-4` appears in `TASK-15074-T-fix-c1-report.md:10`.

**Brief contradictions:** none.

**Observed, not in checklist:**
- The new fact is CI-pending, because Docker does not run locally.
- The "USR01" comment added at `OrchestratorReadAccessTests.cs:240` only labels an expected value that was already changed. No assertion changed in this cycle.

verdict: PASS
