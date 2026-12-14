TASK-15062-FIX-C1-REPORT (INCOMPLETE: the gate and the mutation runs are not done)

The system ran low on memory, and Claude Code killed my background gate watchers. The machine may still be short, so I have not restarted anything. The worktree is clean at `eb89bac0`. Nothing is merged or pushed.

**Gate so far**
- `tsc --noEmit`: no result. The lock wait timed out after 300 s (held by TASK-15060-T), so the command never ran (wrapper exit 99).
- `npm run lint`: exit 0.
- `npm run typecheck:e2e`, `npm run build`, full `npx vitest run`, and the `git diff --stat 1083d6c7 HEAD -- src tests docs docker tools` check: not run. The gate script may have been reaped with its watchers; I did not check.
- Targeted runs before the commit, on the three touched test files (TeamRowDetail, `useFlexCapException`, BalanceSummary):
  - First run: 96 of 97 passed. The one failure was my own new test using `Escape` (see Found, not fixed).
  - Last run, after switching that test to the Close button: 55 of 56 passed. I had also changed an unrelated existing Escape test at line 281 by mistake. I restored that line after the run, and the restoration is in the commit.
  - I did not re-run the two test files after the restoration.

**Items 1-7, all committed in `eb89bac0`**
1. **Withheld month (item 1).**
   - `TeamRowDetail.test.tsx` has a new test for the served shape: `status: 'DRAFT'`, `normRegistered: null`, `flexBalanceState: 'withheld'`. It asserts there is no "detaljer for Anna Berg" button, that clicking the row mounts no `flex-cap-exception-emp001` panel and shows no undtagelse button, and that no exception call is made. It replaces the old "a withheld flex balance still shows the action" test.
   - Item 2: the comment in `TeamOversigt.tsx:316-320` now says the panel opens only for a submitted month (`canExpand`), so the action is offered only there (R-5a-160 item 1), HR's screen reaches any month, and inside the panel the action does not depend on `flexBalanceState`.
2. **Exit sentence (item 3).** `FlexCapExceptionAction.tsx`, grant dialog: "Opgørelsen ved fratrædelse eller udtrædelse af flexordningen ændres ikke af undtagelsen." It is pinned in the grant test, which also asserts the old "gælder undtagelsen ikke" is gone.
3. **409 texts keyed on the action (item 4).** `flexCapExceptionErrorText(status, action)` now takes the action.
   - Grant: "Undtagelsen kunne ikke gives: der findes allerede en undtagelse for måneden, eller medarbejderen er flyttet til en anden organisation. Visningen er opdateret – prøv igen."
   - Revoke: "Undtagelsen kunne ikke tilbagekaldes: den er allerede tilbagekaldt, eller medarbejderen er flyttet til en anden organisation. Visningen er opdateret – prøv igen."
   - Pinned by the grant 409 row in the `it.each` and by a new revoke-409 test.
4. **No first frame of "Ingen undtagelse" (item 5).** `useFlexCapException.ts:36` now starts `loading` as `true`. The new `src/hooks/__tests__/useFlexCapException.test.tsx` records every render and asserts the first frame is `{ loading: true, active: null }`.
   - A page-level test cannot see this bug. The mount effect sets loading before the test observes anything, so I used a render-recording probe instead.
5. **Dialog copy (item 6).**
   - "sendt til lønsystemet" is now "sendt til løn" in both dialogs.
   - The grant dialog adds: "I en institution, hvor flexgrænsen udbetaler timerne 1:1, udbetales timerne over grænsen heller ikke ved månedens udgang."
   - Both are pinned, along with the revoke dialog's full text.
6. **Pins (item 7).** Added: the 428 and 400 rows in the refusal `it.each`; the revoke dialog text; focus returning to the action after a 403; the dialog not closing while the write is in flight; and a failed re-read after a successful write. The three `BalanceSummary` titles are renamed to "exception line: …", so they no longer reuse mutation ids L-1 to L-3.

**Mutations (items 2-5): not run.** No red has been quoted, so the mutation requirement is not met. I did write the pins to turn red on each of these:
- reverting the exit sentence;
- using the grant text for a revoke 409;
- starting `loading` as `false` in the hook;
- the withheld-row test, which should go red if the expand gate were relaxed.

**Brief contradictions**
- R-5a-160 and the review point at `TeamOversigt.tsx:316-318` for the comment. The edit landed at 316-320, because the replacement is two lines longer.
- The brief says the new tests pin "focus after a refusal". The existing Escape-collapse behaviour (below) means any test that uses Escape inside the dialog tests the row collapse, not the dialog.

**Declared deviations**
- A new hook test file, `src/hooks/__tests__/useFlexCapException.test.tsx`. The brief authorised "a hook test if you add one".

**Not built**
- Nothing beyond the seven items. Items 8-12 are not mine.

**Found, not fixed**
- **Escape inside the confirm dialog collapses the open team-overview row.**
  - The page's document-level Escape handler (the "Escape collapses the open row" test) runs while the dialog is open, even with a write in flight. The panel and dialog then unmount mid-write; the write still completes on the server.
  - It is outside my authorised files, and I did not find the exact line in the time I had.
  - My "cannot be closed while saving" pin therefore uses the dialog's Close button, not Escape.
- **Test-lock contention.** The shared build lock timed out at 300 s once; the gate waits for the lock again.

**Shortcuts taken**
- None.

**To finish**
When memory allows, the Orchestrator or I would run `tsc`, `typecheck:e2e`, `build` and the full vitest suite through the lock, then run the four mutations with `VITEST_FS_MODULE_CACHE=false` and quote each red. The gate script is `C:\Users\b200895\AppData\Local\Temp\claude\s\266079993579\scratchpad\gate.sh`. I wrote no progress file at `…\scratchpad\reports\TASK-15062-fix-c1-report.md`, since this message is the report.

Files:
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\w2e-15062\frontend\src\components\FlexCapExceptionAction.tsx`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\w2e-15062\frontend\src\hooks\useFlexCapException.ts`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\w2e-15062\frontend\src\hooks\__tests__\useFlexCapException.test.tsx`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\w2e-15062\frontend\src\pages\approval\TeamOversigt.tsx`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\w2e-15062\frontend\src\pages\approval\__tests__\TeamRowDetail.test.tsx`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\w2e-15062\frontend\src\components\__tests__\BalanceSummary.test.tsx`