*Saved verbatim by the Orchestrator on 2026-12-02, from the `ux` agent's final message (Step 5a cycle 4).*

TASK-15090-REPORT (Step 5a cycle 4)

All three R-5a-117 items are done. The commit is `79ef0969`, on top of `f2e8fa8e`, in the same worktree and the same two files. I did not merge or push.

**Gate** (in `frontend\`, foreground, one at a time):
- `npx tsc --noEmit`: 0
- `npm run lint`: 0
- `npm run typecheck:e2e`: 0
- `npm run build`: 0
- `npx vitest run`: 1525 passed (1525) in 123 files. The hrFacts file went from 107 to 112 tests.
- No `dotnet` command was run.

**Item 3 first: the defect reproduces.** I wrote fact (r47) before touching any code. With B's read answering 403, 500, and still loading, A's recorded values stayed on screen (disabled) under B, so all three cases failed. I then fixed it.

**Changes**, in `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-af0e84d9a34de0f71\frontend\src\pages\admin\editPerson\HrFactsSection.tsx`:
- **Change of person clears A's facts (item 3).** The effect that runs on a change of person (or of `today`) now clears `current`, the etag, `planned`, the planned-failed flags, the form's regime, flex and date, the must-choose flag, the date-touched flag and the edit flags, before B's read starts. So nothing of A is shown while B's read loads, fails or is refused. B's 403 and 500 now show the status line with no form beneath it, as today's own failure already does.
- **No read sets a status line once the section is no-access (item 1).** A successful date read no longer sets the must-choose line or "Værdierne er opdateret" when the latest render says `noAccess`. Only a successful full reload leaves `noAccess`, as before.

**Facts** (in `...\frontend\src\pages\admin\enhedsspor\__tests__\PersonDrawer.hrFacts.test.tsx`):
- **(r48), item 1, Codex's case.** The planned retry is held, HR picks EXEMPT and moves to an AC date whose agreement excludes it, the planned read answers 403, then the date read succeeds. The must-choose line is absent at the end and the regime select and Save stay disabled.
- **(r46), item 2.** It is copied from (a-gen), but the gate is on A's PUT instead of A's re-read. A's slow PUT, switch to B, B saves, A's PUT answers: B's Save stays busy ("Gemmer...") until B's own answer.
- **(r47), item 3.** It runs for 403, 500 and "still loading". After the switch to B, `pd-hrf-current` and A's regime label are absent.

The (r47) fact switches person by re-rendering the section with another `employeeId`, as (a-gen) does, not by mounting the whole drawer. The drawer renders the section without a `key`, so a prop change is the same path. I did not add a drawer-level render.

**Mutations** (`VITEST_FS_MODULE_CACHE=false`, file restored after each by script, source clean afterwards):

| Mutation | Facts that fail |
|---|---|
| L-33 the stale-write exit clears `saving` with a plain `setSaving(false)` | r46 |
| L-34 the no-access guard in the date read removed | r48 |
| L-35 the change-of-person reset block removed | r47 (all three cases) |

**Rests only on jsdom.** The race ordering in (r46) and (r48) is simulated with gated mock fetches, as before. The no-access guard reads the latest render's `loadState`; it relies on React rendering between a 403 landing and a later network answer, which holds in jsdom and in the browser's task order but is not proven by a real-browser run.

**Found, not fixed.**
- **Brief's drawer-level framing.** I used the section-level re-render, as above. A real drawer's person switch also resets other sections, which this fact does not touch.
- **Scratchpad.** My cycle 1 to 2 helper scripts (`edit1.mjs` to `edit9.mjs`) are in the shared scratchpad root. Later scripts are in `scratchpad\ux15090\`.

**Not built / not checked.** Nothing beyond the three items. No action on Fable NOTEs 1 to 3, as ruled. No browser check.
