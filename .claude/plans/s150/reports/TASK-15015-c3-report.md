*Saved verbatim by the Orchestrator on 2026-12-02, from the `ux` agent's final message (Step 5a cycle 3).*

TASK-15015-REPORT (Step 5a cycle 3, R-5a-108)

**In plain terms.** All six items are fixed. The running retry button is now greyed out with `aria-disabled`, not the native `disabled`. Browsers that follow the HTML standard drop keyboard focus from a native-disabled button, and this stops that. A phantom second "Prøv igen" no longer appears while the planned-change retry runs. The "no access" line now clears when HR presses "Erstat planlagt ændring". A repeated failure of today's read through the planned retry is announced again. A retry that gets a 403 moves focus to the heading instead of dropping it. The planned retry's focus rule now has a fact. No fix lets the form send a value HR did not choose.

**Commit.** `412363bb`, on top of `aee616ec`, on branch `s150-15015`. Not merged or pushed. It touches three files, matching the R-5a-108 authorisation: the two before, plus `frontend/src/pages/admin/EditPersonDrawer.module.css`. The CSS change is one selector, `.cancelBtn[aria-disabled='true']` alongside `.cancelBtn:disabled`, with the same look. Nothing else in that file changed.

**Fixes** (`HrFactsSection.tsx`, unless noted)
1. **aria-disabled while running:**
   - Both retry buttons keep native `disabled={disabled || locked || saving}` and add `aria-disabled={retrying ? true : undefined}` (lines 595 and 639).
   - The running state no longer uses native `disabled`, so focus stays on the button.
   - The ref guard in `guarded` (484) is now the only thing stopping a second request, since clicks on an `aria-disabled` button still fire.
2. **Phantom button:**
   - `retrying` is now `'status' | 'planned' | null` (`guarded`, 484).
   - The status retry renders on `readFailed || retrying === 'status'` (594).
   - Both buttons count as busy on any non-null value.
3. **Replace clears the no-access line:** `startReplace` clears `dateForbidden` (464). A new fact pins the clear in `readForDate` (304) as well.
4. **Planned retry announces a repeat failure:**
   - `hideReadFailed()` (496) takes the failure text out of the live region, but only when `loadState` is 'failed'.
   - Both retries use it.
   - On its first press, with today's read still OK, the planned retry leaves the form enabled.
5. **403 on a retry:**
   - `reload` (220, 236) and `readForDate` (302, 313) now return `'forbidden'` for a 403.
   - `retryRead` (535) moves focus to the heading on `'ok'` or `'forbidden'`, under the same focus rule (the button, the body or the dialog frame).
   - I did not add this for the planned retry. Its button stays mounted on a 403, so focus is not lost.
6. **Planned retry focus fact:** the new (r17) fact covers `focusHeadingFrom('pd-hrf-scheduled-retry-btn')` (504).

Danish copy is unchanged. Existing facts (r3), (r8), (r9) and (r12) now assert `aria-disabled` instead of `toBeDisabled`. (r8) also asserts that the button is not natively disabled.

**Facts and mutations.** Run with `VITEST_FS_MODULE_CACHE=false`. The file was restored after each mutation. The two retry-count facts, (r3) and (r12), now prove the ref guard rather than the disabled state.

| Mutation | Fact | Failure |
|---|---|---|
| L-14: remove the ref guard (`if (retryRef.current) return`) | (r3) and (r12) | "expected 2 to be 1" (two requests) |
| L-15: `startReplace` does not clear `dateForbidden` | (r13) replace ends the no-access line | "Expected element not to have text content" |
| L-16: `readForDate` does not clear `dateForbidden` | (r14) a later successful date read ends it | "Expected element not to have text content" |
| L-17: no `hideReadFailed()` in the planned retry | (r15) repeat failure through the planned retry is announced | "Expected element not to have text content" |
| L-18: no focus move on `'forbidden'` | (r16) a 403 retry moves focus to the heading | "expected <body> to be <h3 id="pd-hrf-heading">" |
| L-19: the planned retry's focus id has a typo | (r17) | "expected <body> to be <h3 id="pd-hrf-heading">" |
| L-20: status retry rendered on any running retry | (r12) | "expected <button> to be null" |
| L-21: native `disabled` for the running state again | (r8) | "Received element is disabled" |

- (r17) only works because the focused button is still mounted when the focus rule runs (React renders later). The mutation shows the id check bites.

**Gate** (in `frontend\`, foreground, one at a time, exit status read unpiped)
- `npx tsc --noEmit`: 0.
- `npm run lint`: 0.
- `npm run typecheck:e2e`: 0.
- `npm run build`: 0.
- `npx vitest run`: 1492 passed (1492), in 123 files. That is 1487 plus 5 new tests, (r13) to (r17).
- No `dotnet` command was run.
- `git diff --stat aee616ec HEAD` lists exactly the three authorised files.

**What still rests only on jsdom and has not been seen in a real browser**
- That `aria-disabled` keeps focus on the button through a repeated failure in Chrome, Edge, Firefox and Safari. jsdom would keep focus on a natively disabled button too, so (r8) only proves the attribute is used and not natively disabled. It does not prove browser focus behaviour.
- That screen readers speak the read-failed text once per failure. The facts only prove the text leaves and re-enters the live region.
- That the `aria-disabled` look matches `:disabled` visually. The CSS twin was not looked at in a browser.
- That focus lands on the heading in a real drawer. The "dialog frame counts as no control" rule is based on `Drawer.tsx` as Fable read it, not on a browser run.
- No action on Fable NOTE 3 or Codex's stale-result NOTE, per R-5a-108.

**Found, not fixed**
- Nothing outside the three files.
- An `aria-disabled` button still receives clicks and Enter. `retryRef` is the only thing stopping a second request. That is intended, but it means removing the ref guard would reopen the double-request bug, which (r3) and (r12) now catch.

Files:
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a7f38e7247da90a11\frontend\src\pages\admin\editPerson\HrFactsSection.tsx`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a7f38e7247da90a11\frontend\src\pages\admin\enhedsspor\__tests__\PersonDrawer.hrFacts.test.tsx`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a7f38e7247da90a11\frontend\src\pages\admin\EditPersonDrawer.module.css`
