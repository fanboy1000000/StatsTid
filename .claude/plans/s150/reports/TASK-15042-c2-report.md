*Saved verbatim by the Orchestrator on 2026-12-03, from the `ux` agent's final message (Step 5a cycle 2, step 3).*

TASK-15042-C2-REPORT

The comment fixes are done and the full suite is green at 1532. The (g) mutation goes red as expected. Commit `edf06d24` is on top of `70df8d1e`, not merged or pushed. It ends with the Co-Authored-By line for Claude Sonnet 5.5, the model I ran on.

**Comments made true** (5 files, +10/−10, all under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-ac4964b675bc19f51\frontend\src\`):
- **`components/config/ProfileEditor.tsx`:**
  - `:6` now says "Three overridable fields".
  - `:11` now says "each with the note that pay reads them".
  - `:22` now says "22 keys".
  - `:79` now says "3 overridable ones".
- **`components/config/profileSettingsCopy.ts:154`:** "three legacy values".
- **`components/config/CustomaryDaysEditor.tsx:9-10`:** it now says the card shows the profile editor's sentence (`D6_NOTE`) and that it runs one merge ahead for customs until TASK-15043 sends them to pay.
- **`components/config/__tests__/ProfileEditor.overtimeFieldNotes.test.tsx:4`:** the weekly norm alone "reaches pay", since the flex cap is gone.
- **`pages/config/__tests__/ConfigManagement.profileHistory.test.tsx:4`:** "three lines" and "its three existing lines".
- **Remaining stale text:** a grep for "four legacy", "four overrid", "4 overrid", "23 keys" and "nothing reads" finds nothing left in `frontend/src`.

**Mutation for fact (g).** I removed the `BELOW_FULL_DAY_NORM` entry from `CODE_MESSAGES`, ran `ProfileEditor.d6Fields.test.tsx` with `VITEST_FS_MODULE_CACHE=false`, then restored by patch and confirmed the entry is back.
- **Result:** 1 failed, 21 passed.
- **Red:** `(g) a daily cap below a full working day shows its Danish sentence` fails with "Unable to find an element with the text: Må ikke være lavere end en fuld arbejdsdag (7,40 timer).".

**Measured.**
- **Vitest:** `npx vitest run --maxWorkers=2` gave 123 of 123 files and 1532 of 1532 tests passing, exit 0. That matches the Orchestrator's 1532 at `57cb75d2`, and this pass adds no tests.
- **Other checks:** `tsc --noEmit`, `lint`, `typecheck:e2e` and `build` each exited 0, read unpiped.
- **Earlier uncertainty resolved:** my first report expected 1533, which was my arithmetic. The real count is 1532, because I had also changed the labels test from 33 to 32 fields.

**Brief contradictions.** None.

**Declared deviations.** None.

**Not built / not checked.** e2e is CI-only.

**Found, not fixed.** Nothing new.

**Shortcuts taken.** None.
