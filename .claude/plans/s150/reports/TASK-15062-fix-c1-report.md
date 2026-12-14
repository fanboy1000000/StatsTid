TASK-15062-FIX-C1-REPORT

Items 1-7 are done in commit `eb89bac0` on branch `s150-15062`, and the gate is green and all four mutations went red. Nothing is merged or pushed. `git status --short` is clean after the mutation runs. The earlier "INCOMPLETE" note is superseded: the gate script survived the memory kill and finished.

**Gate**
- `npx tsc --noEmit`: exit 0. The first attempt timed out on the lock (wrapper exit 99, no `tsc` run); the re-run took the lock and exited 0.
- `npm run lint`: exit 0. `npm run typecheck:e2e`: exit 0. `npm run build`: exit 0.
- `npx vitest run`: 124 files, 1653 tests, all passed, exit 0.
  - That is 1645 plus 8 new tests: 7 in `TeamRowDetail.test.tsx` and 1 in the new `useFlexCapException.test.tsx`.
  - The 7 are: the unsubmitted-month test (replaces the old withheld test, so net new is 6 for that file), the 428 and 400 `it.each` rows, a 409 on revoke, the revoke dialog text, focus after a refusal, no close while saving, and a failed re-read after a write.
  - I did not re-count the arithmetic from the suite listing.
- `git diff --stat 1083d6c7 HEAD -- src tests docs docker tools`: prints nothing.

**Items 1-7**
1. **Withheld month (item 1).**
   - The old test "a withheld flex balance still shows the action" is replaced. The new `TeamRowDetail.test.tsx` test "an unsubmitted month (the served withheld shape) cannot be opened, so no action and no exception read (R-5a-160 item 1)" uses `status: 'DRAFT'`, `normRegistered: null`, `flexBalanceState: 'withheld'`.
   - It asserts that there is no "detaljer for Anna Berg" button, that clicking the row mounts no `flex-cap-exception-emp001` panel and shows no undtagelse button, and that no exception call is made.
   - Item 2: the comment at `TeamOversigt.tsx:316-320` now says the panel opens only for a submitted month (`canExpand`), so the action is offered only there; HR's screen reaches any month; inside the panel the action does not depend on `flexBalanceState`.
2. **Exit sentence (item 3).** `FlexCapExceptionAction.tsx`, grant dialog: "Opgørelsen ved fratrædelse eller udtrædelse af flexordningen ændres ikke af undtagelsen." The grant test pins it and asserts that "gælder undtagelsen ikke" and "lønsystemet" are absent.
3. **409 texts keyed on the action (item 4).** `flexCapExceptionErrorText(status, action)` now takes the action.
   - Grant: "Undtagelsen kunne ikke gives: der findes allerede en undtagelse for måneden, eller medarbejderen er flyttet til en anden organisation. Visningen er opdateret – prøv igen."
   - Revoke: "Undtagelsen kunne ikke tilbagekaldes: den er allerede tilbagekaldt, eller medarbejderen er flyttet til en anden organisation. Visningen er opdateret – prøv igen."
   - Pinned by the grant 409 row in the `it.each` and by the new revoke-409 test, which uses an exact string match.
4. **No first frame of "Ingen undtagelse" (item 5).** `useFlexCapException.ts:36` starts `loading` as `true`.
   - The new `src/hooks/__tests__/useFlexCapException.test.tsx` records every render and asserts the first frame is `{ loading: true, active: null }`.
   - I used a render-recording probe because a page-level test cannot see this: the mount effect sets loading before the test observes anything.
5. **Dialog copy (item 6).** "sendt til lønsystemet" is now "sendt til løn" in both dialogs. The grant dialog adds: "I en institution, hvor flexgrænsen udbetaler timerne 1:1, udbetales timerne over grænsen heller ikke ved månedens udgang." Both are pinned, and the revoke dialog's full text is pinned too.
6. **Pins (item 7).**
   - The 428 arm and the 400 text are added to the refusal `it.each`.
   - The revoke dialog's text is pinned.
   - Focus returning to the action after a 403 refusal is pinned.
   - The dialog not closing while saving is pinned, using the Close button (see Found, not fixed).
   - A failed re-read after a successful write is pinned: the screen shows "Kunne ikke hente undtagelsen", with no alert and no stale button.
   - The three `BalanceSummary` titles are renamed "exception line: …", so they no longer reuse L-1 to L-3.

**Mutations** (`VITEST_FS_MODULE_CACHE=false`, each patched and restored with `git checkout`)
- **M1, exit sentence reverted** ("ændres ikke af undtagelsen" to "gælder undtagelsen ikke"): red, `× grant: the confirm step states the consequence first…` — 1 failed, 55 passed.
- **M2, 409 keyed the wrong way** (`action === 'grant'` to `!==`): red, 2 tests.
  - `× a 409 on grant is shown in Danish…` with `AssertionError: expected 'Undtagelsen kunne ikke tilbagekaldes:…' to match /Undtagelsen kunne ikke gives: der fin…/`.
  - `× a 409 on revoke names the revoke causes, not the grant ones`.
- **M3, hook starts `loading` as `false`:** red, `× is loading before the read starts, then settles to no exception`, with `AssertionError: expected { loading: false, active: null } to deeply equal { loading: true, active: null }`.
- **M4, `canExpand = true`:** red, 4 tests, among them `× an unsubmitted month (the served withheld shape) cannot be opened…`. Three older tests also went red: R7, R1 and "an un-submitted row cannot reach the grid at all".

**Brief contradictions**
- The brief and the review cite `TeamOversigt.tsx:316-318` for the comment. The rewrite occupies 316-320, because the new wording is two lines longer.

**Declared deviations**
- A new hook test file, `src/hooks/__tests__/useFlexCapException.test.tsx`. The brief allowed "a hook test if you add one".

**Not built**
- Nothing beyond items 1-7. Items 8-12 are not mine.

**Found, not fixed**
- **Escape inside the confirm dialog collapses the open team-overview row.**
  - The page's document-level Escape handler (the existing "Escape collapses the open row" test) runs while the dialog is open, even with a write in flight. The panel and dialog then unmount mid-write, though the write still completes on the server.
  - The handler is in `TeamOversigt.tsx`, where I am authorised to change the item-2 comment only. I did not locate the exact line.
  - My "cannot close while saving" pin therefore clicks the dialog's Close button instead of pressing Escape.
- I briefly broke the existing Escape test at `TeamRowDetail.test.tsx:281` with an over-broad `sed`, saw it fail, and restored it. The restored line is in `eb89bac0`, and the full suite is green.

**Shortcuts taken**
- None.

Files, all under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\w2e-15062\frontend\`:
- `src\components\FlexCapExceptionAction.tsx`
- `src\hooks\useFlexCapException.ts`
- `src\hooks\__tests__\useFlexCapException.test.tsx`
- `src\pages\approval\TeamOversigt.tsx`
- `src\pages\approval\__tests__\TeamRowDetail.test.tsx`
- `src\components\__tests__\BalanceSummary.test.tsx`