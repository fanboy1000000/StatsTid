*Saved verbatim by the Orchestrator on 2026-12-02, from the `ux` agent's final message (Step 5a cycle 4).*

TASK-15015-REPORT (Step 5a cycle 4, R-5a-109)

**In plain terms.** All five items are closed. When a planned-change retry runs in the double-failure state, the main "Prøv igen" stays on screen, greyed, instead of blinking out. A failure of the date read that comes back through the planned retry is announced again. Next to a "no access" line, the planned panel no longer offers a "Prøv igen" the server would refuse again. Two missing facts are added, one of them the today-path twin of the 403 focus fact. The old test title is fixed. No fix lets the form send a value HR did not choose.

**Commit.** `70c6f46f`, on top of `412363bb`, on branch `s150-15015`. Not merged or pushed. It touches two files, `HrFactsSection.tsx` and `PersonDrawer.hrFacts.test.tsx`. The CSS file was not needed. The must-choose flag, `formValuesForDate` and the replace pre-fill are not touched.

**Fixes** (`HrFactsSection.tsx`)
1. **NOTE 3:** test only. The fact is (r18), a today-path twin of (r16).
2. **NOTE 4:** the planned-failed block (644) is not shown while `loadState === 'noAccess'` or `dateForbidden`. The status line already says "no access". The planned retry returns as soon as the date read succeeds.
3. **NOTE 1:** a `textHidden` flag (485) is set by `hideReadFailed`. `guarded` clears it in its `finally`. The status retry renders on `readFailed || retrying === 'status' || textHidden` (602). It stays mounted, `aria-disabled`, for the length of the read. The only layout change is the one text line the announce design already costs.
4. **NOTE 2:** `hideReadFailed` (500) now also acts when only the date read has failed (`asOf.status === 'failed'` and not forbidden). It sets `asOf` to pending and sets `textHidden`. It only touches `loadState`, `asOf.status` and `textHidden`. If the planned retry's read fails, the failure shows again. If `reload` succeeds, the failure is no longer true; the form is reset by `reload`, as before. This also means a planned retry that succeeds with the date read failed resets the form to today, which was already the behaviour.
5. **Cosmetic:** (r12) is retitled "while the planned-panel retry runs it is marked busy and a second press starts no second request".

**Facts and mutations.** Run with `VITEST_FS_MODULE_CACHE=false`. The file was restored after each mutation.

| Mutation | Fact | Failure |
|---|---|---|
| L-22: `reload` answers `'failed'` instead of `'forbidden'` | (r18) status retry of today's read, 403, moves focus to the heading | "expected <body> to be <h3 id="pd-hrf-heading">" |
| L-23: planned-failed block shown beside no-access | (r19) no planned retry beside a no-access line (date read, then today's read) | "expected <button> to be null" |
| L-24: status retry not kept mounted by `textHidden` | (r20) status retry stays mounted (busy) in the double-failure state | "Unable to find an element by: [data-testid="pd-hrf-retry"]" |
| L-25: `hideReadFailed` ignores a date-read failure | (r21) planned retry failure announced; the date and entries stay | "Expected element not to have text content" |

- (r21) also asserts the date field and the EXEMPT pick are still there after the failure. They are.
- Each mutation turned exactly one fact red.

**Gate** (in `frontend\`, foreground, one at a time, exit status read unpiped)
- `npx tsc --noEmit`: 0.
- `npm run lint`: 0.
- `npm run typecheck:e2e`: 0.
- `npm run build`: 0.
- `npx vitest run`: 1496 passed (1496), in 123 files. That is 1492 plus 4 new tests, (r18) to (r21).
- No `dotnet` command was run.
- `git diff --stat 412363bb HEAD` lists exactly the two files above.

**What still rests only on jsdom and has not been seen in a real browser**
- That `aria-disabled` keeps focus on a retry button through a repeated failure. Fable's concern was about native `disabled` in Chrome and Edge. (r8) proves only the attribute, and that the button is not natively disabled.
- That screen readers announce the read-failed text once per failure. The facts prove only that the text leaves and re-enters the live region.
- That the "dialog frame counts as no control" focus rule behaves the same in a real drawer. That rests on Fable's read of `Drawer.tsx`.
- That focus is not dropped when a mouse click does not focus a button, as in Safari. This is the unproven focus case in Fable's NOTE 1.
- The visual result: that the main "Prøv igen" stays put, with no jump beyond one text line, and that the `aria-disabled` look matches `:disabled`.

**Found, not fixed**
- Nothing outside the two files.
- With the planned retry hiding a date-read failure, the date input stays enabled while the read runs. This is existing behaviour. A date change during that read makes the retry's result stale, and the date change's own read decides the display.

Files:
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a7f38e7247da90a11\frontend\src\pages\admin\editPerson\HrFactsSection.tsx`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a7f38e7247da90a11\frontend\src\pages\admin\enhedsspor\__tests__\PersonDrawer.hrFacts.test.tsx`
