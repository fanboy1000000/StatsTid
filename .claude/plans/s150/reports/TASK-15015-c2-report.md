*Saved verbatim by the Orchestrator on 2026-12-02, from the `ux` agent's final message (Step 5a cycle 2).*

TASK-15015-REPORT (Step 5a cycle 2, R-5a-107)

**In plain terms.** All six items are fixed. The retry never discards HR's entries, even when the planned change's own read has also failed. The button stays on screen, greyed out, while its read runs, so a keyboard user keeps their place if it fails again. Focus only moves to the section heading if it is still on the button or on no control. It no longer jumps away from a field HR has moved to. A 403 on a date read now says "no access" with no retry. A repeated failure of today's read is announced again. The planned-change panel's retry is guarded against a double press. No fix can send a value HR did not choose.

**Commit.** `aee616ec`, on top of `3874a4b1`, on branch `s150-15015`. It touches only the two authorised files. It is not merged or pushed.

**Fixes** (all in `frontend/src/pages/admin/editPerson/HrFactsSection.tsx`)
1. **WARNING 1:** the status retry is rendered whenever a read failed or a retry is running (line 585). It no longer depends on `plannedFailed`. It calls `readForDate`, which never touches the planned read. When today's read succeeded, the date, edits and mode are kept.
2. **WARNING 2 and Codex WARNING 1:**
   - The retry is rendered on `readFailed || retrying`, and disabled while `retrying` (585).
   - `focusHeadingFrom(buttonId)` (495) moves focus to the heading only if focus is on that button, on the body, or on the drawer's dialog frame. It is used by both `retryRead` (515) and `retryPlanned` (501).
   - The dialog frame is included because jsdom (the test DOM) reports the drawer dialog as the active element when no control has focus. A control HR has moved to is never taken.
3. **Codex WARNING 2 and Fable NOTE 3:**
   - A new `dateForbidden` state (172) is set from a 403 on a date read.
   - `readFailed` excludes it (564), and the no-access text shows (577).
   - Today's read and `readForDate` both reset it.
4. **WARNING 3:** test only, fact (r7).
5. **NOTE 1:** `guarded` (481) is one in-flight guard shared by both retry buttons: `retryRef` plus the `retrying` state. The planned button is now disabled while `retrying`, and has an id for the focus rule.
6. **NOTE 2:** on the today path, `retryRead` sets `loadState` to 'loading' (520) and `asOf` to 'pending'. The read-failed text leaves the live region and comes back on failure.
7. For the status retry I dropped the `!plannedFailedRef` condition on the focus move. After a successful status retry, focus goes to the heading even if the planned read is still failed.

Danish copy is unchanged. A date-read 403 now reuses the existing no-access line.

**Facts and mutations.** Run with `VITEST_FS_MODULE_CACHE=false`. The file was restored after each mutation. Quoted failures are the assertion text.

| Mutation | Fact that turns red | Failure |
|---|---|---|
| L-8: put `&& !plannedFailed` back, and drop `\|\| retrying` | (r6) planned read failed, then date read failed, then status retry keeps the edits | "Unable to find an element by: [data-testid="pd-hrf-retry"]" |
| L-9: reset the edit flags before `readForDate(date)` in `retryRead` | (r7) normal-mode retry keeps EXEMPT, Nej and the date | "expected 'OVERTIME' to be 'EXEMPT'" |
| L-10: render on `readFailed` only | (r8) the retry stays mounted and keeps focus through a second failure | "Unable to find an element by: [data-testid="pd-hrf-retry"]" |
| L-11: no 'loading' and 'pending' reset on the today retry | (r9) repeated failure of today's read is announced | "Expected element not to have text content" |
| L-12: focus the heading unconditionally | (r10) slow success keeps focus on the flex radio | "expected <h3 id="pd-hrf-heading"> to be <input>" |
| L-13: `setDateForbidden(false)` | (r11) 403 on a date read shows no-access and no retry | "Expected element to have text content" |
| L-14: remove the ref guard and the planned button's `\|\| retrying` | (r12) planned retry is guarded | "Received element is not disabled" |

- **L-9 also turns (r6) red.** (r6) is a normal-mode fact too.
- **(r1) stays green under L-9.** It runs in replace mode, where values are kept whatever the edit flags say. Only (r6) and (r7) detect the flag reset.
- **L-8 and L-10** also turn (r3) and (r9), and (r3), (r8) and (r9), red. Those facts need the button mounted while the read runs.
- **L-14** turns only (r12) red. The disabled state and the ref guard each block a second request on their own, so the planned button needs both removed to show the guard missing. The earlier (r3) facts do not fail under L-14.

**Gate** (in `frontend\`, foreground, one at a time, exit status read unpiped)
- `npx tsc --noEmit`: 0.
- `npm run lint`: 0.
- `npm run typecheck:e2e`: 0.
- `npm run build`: 0.
- `npx vitest run`: 1487 passed (1487), in 123 files. That is the cycle-1 count of 1480 plus 7 new tests, (r6) to (r12).
- No `dotnet` command was run.
- `git diff --stat 3874a4b1 HEAD` shows exactly the two authorised files. A diff against `master` also lists `docs/sprints/SPRINT-150.md`, because master moved after the base; my commits do not touch it.

**Not built or checked**
- Real-browser behaviour of a disabled-but-focused button. jsdom keeps focus on it. Some browsers move focus off a button that becomes disabled, which would take the "keeps focus" guarantee away for those users. This was not tried in a real browser or with a screen reader.
- If that matters, the fallback is `aria-disabled` plus an ignored click, instead of `disabled`.
- No action on Fable NOTE 4 or the Codex exception NOTE, per R-5a-107.
- If a today-read retry comes back 'stale', `loadState` stays 'loading'. This is safe: every control is off while loading, so nothing can race it, and the next reload resets it. It is untested.

**Found, not fixed**
- Nothing outside the two files.
- A date-read 403 leaves the select and Save off (the options are not ready). The date field stays editable, so HR can pick another date.

Files:
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a7f38e7247da90a11\frontend\src\pages\admin\editPerson\HrFactsSection.tsx`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a7f38e7247da90a11\frontend\src\pages\admin\enhedsspor\__tests__\PersonDrawer.hrFacts.test.tsx`
