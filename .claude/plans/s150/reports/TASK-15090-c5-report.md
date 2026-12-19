*Saved verbatim by the Orchestrator on 2026-12-02, from the `ux` agent's final message (Step 5a cycle 5).*

TASK-15090-REPORT (Step 5a cycle 5)

All six R-5a-119 items are done. The commit is `43f887ff`, on top of `79ef0969`, in the same worktree and the same two files. I did not merge or push.

**Gate** (in `frontend\`, foreground, one at a time):
- `npx tsc --noEmit`: 0
- `npm run lint`: 0
- `npm run typecheck:e2e`: 0
- `npm run build`: 0
- `npx vitest run`: 1530 passed (1530) in 123 files. The hrFacts file went from 112 to 117 tests.
- No `dotnet` command was run.

**Changes**, in `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-af0e84d9a34de0f71\frontend\src\pages\admin\editPerson\HrFactsSection.tsx`:
1. **The person reset runs only for another person.**
   - A ref `loadedFor` holds the last employee id.
   - A change of `today` alone keeps the form mounted and its entries, as at `f2e8fa8e`.
   - A change of person still clears `current`, the etag, `planned`, the flags, the form and the edit flags.
2. **A's pending retry cannot clobber B's.**
   - A ref `retryRun` follows the save run-number pattern. A change of person bumps it, and releases `retryRef`, `retrying` and the hidden-text flag for B.
   - `guarded` captures the number at its start and releases the guard in its `finally` only if it is still the same. A's late answer therefore releases nothing for B.
3. **The no-access guard is sturdy.** A ref `noAccessRef` is set in the same step as every `setLoadState('noAccess')`: the reload's today 403, the reload's planned 403, the date read and the planned-only read. It is cleared by a successful reload and at the start of the effect. The date read's guard reads this ref, not the render.

**Facts** (in `...\frontend\src\pages\admin\enhedsspor\__tests__\PersonDrawer.hrFacts.test.tsx`):
- **(r49)** A's status retry is pending, switch to B, B's read fails. B's retry button is not busy, B retries (gated), A's late answer changes nothing, and B's retry stays busy until B's own answer.
- **(r50)** A change of `today` for the same person keeps the form mounted while the re-read fails. A retry that succeeds then shows the reset line.
- **(r51)** After B's read succeeds the form shows B's values (EXEMPT, flex "Nej"), and Save sends `If-Match "7"` to `/employees/B/hr-facts`, never A's version.
- **(r52)** HR edits on A and switches to B. B's first read answers 500 and the retry succeeds, with no reset line.
- **(r53)** After A's 403, B's date reads set their status lines again, so a stale no-access ref does not suppress them.
- **(r46) and (r47)** have their 30 ms waits wrapped in `act`. (r47)'s "still loading" gate is now released inside the test, wrapped in `act`.

**Mutations** (`VITEST_FS_MODULE_CACHE=false`, file restored after each by script, source clean afterwards):

| Mutation | Facts that fail |
|---|---|
| L-36 A's retry releases the guard unconditionally | r49 |
| L-37 a change of person does not release the previous person's retry | r49 |
| L-38 the person reset runs on every change of `today` | r50 |
| L-39 B keeps A's `current` and B's read does not replace it | r51, and r47 (all three cases), i2, s2, s2b, s2c, s3d, s4 |
| L-40 the edit flags are not reset on a change of person | r52 |
| L-41 the planned-only 403 does not set the ref | r48 |
| L-42 a successful reload does not clear the ref | none; see below |
| L-43 the effect start does not clear the ref | none; see below |
| L-44 L-42 and L-43 together | r53 |

L-42 and L-43 each survive alone, because the two clears cover each other. A reload that clears the no-access state is only reachable from the effect, which clears the ref itself. Together (L-44) they fail (r53). I did not add a second fact for the single removals, because no reachable state tells them apart.

**Not provable by a fact.** That the guard reads the ref and not the render is not pinned. A render always lands before the next network answer in jsdom. L-41 proves the ref is wired, not that the ref beats the render.

**Rests only on jsdom.** The retry and save races use gated mock fetches. The no-access guard's ordering relies on render timing that I did not see in a real browser.

**Found, not fixed.**
- `r50` cannot assert that the entered regime is still shown while the re-read has failed. The select shows `''` then, because the options are not ready. It asserts only that the form stays mounted and that the reset line appears after the retry. That keeps the edits flag path covered.
- Scratch scripts for cycles 1 to 2 are in the shared scratchpad root. Cycles 3 to 5 are in `scratchpad\ux15090\`.

**Not built / not checked.** Nothing beyond the six items. No browser check.
