*Saved verbatim by the Orchestrator on 2026-12-02, from the `ux` agent's final message (Step 5a cycle 5).*

TASK-15015-REPORT (Step 5a cycle 5, R-5a-111)

**In plain terms.** The planned panel's "Prøv igen" still re-reads today's facts and resets the form, as before. When HR had picked a value or changed the date first, the status line now says "Formularen er nulstillet til dagens oplysninger." If HR had changed nothing, there is no message. The message goes away at the next regime pick, flex change or date change. A planned retry that answers 403 now moves keyboard focus to the heading instead of dropping it. A stale comment is amended. The value path is untouched, so no fix lets the form send a value HR did not choose.

**Commit.** `00614327`, on top of `70c6f46f`, on branch `s150-15015`. Not merged or pushed. It touches only `HrFactsSection.tsx` and `PersonDrawer.hrFacts.test.tsx`. `reload`, `formValuesForDate`, the must-choose flag and the replace pre-fill are not changed.

**Fixes** (`HrFactsSection.tsx`)
1. **Shared WARNING (message only):**
   - A new constant `FORM_RESET` (59) holds the text.
   - `retryPlanned` (521) captures `hadEntries` before `hideReadFailed` and `reload` run (523). It is true if the regime or flex was edited, or the date differs from today.
   - After a successful `reload`, it sets the non-error message when `hadEntries` is true (526).
   - The regime select's `onChange` (694) and the flex radio's `onChange` (755) clear it. A date change already clears every message.
2. **Fable NOTE 1:** `retryPlanned` calls `focusHeadingFrom('pd-hrf-scheduled-retry-btn')` when `reload` returns `'forbidden'` (529).
3. **Fable NOTE 2:** the comment above `retryPlanned` now says the planned retry is not offered beside a no-access line, and that it resets the form (and says so when HR had entries).

**Danish copy.** One new line, "Formularen er nulstillet til dagens oplysninger." It is shown as a plain (non-error) message in the status line.

**Facts and mutations.** Run with `VITEST_FS_MODULE_CACHE=false`. The file was restored after each mutation.

| Mutation | Fact | Failure |
|---|---|---|
| L-26: drop the message after a reset | (r22) planned retry that resets HR's entries says so; (r24) and (r25) also fail | "Expected element to have text content" |
| L-27: show the message after every successful planned retry | (r23) no entries, no message | "Expected element not to have text content" |
| L-28: picking a regime leaves the message | (r24) ends at the next regime pick | "Expected element not to have text content" |
| L-29: changing flex leaves the message | (r25) ends at the next flex change | "Expected element not to have text content" |
| L-30: no focus move when the planned retry answers 403 | (r19), with a new focus assertion | "expected <body> to be <h3 id="pd-hrf-heading">" |

- (r25) also pins that a changed date alone counts as entries: the date goes back to today and the message shows.
- L-26 turns three facts red, because (r24) and (r25) start from a shown message.
- Each of the other mutations turns exactly one fact red.
- I did not add a separate date-change-clears-the-message fact. The existing `onDateChange` clears every message, as pinned by (e-msg).

**Gate** (in `frontend\`, foreground, one at a time, exit status read unpiped)
- `npx tsc --noEmit`: 0.
- `npm run lint`: 0.
- `npm run typecheck:e2e`: 0.
- `npm run build`: 0.
- `npx vitest run`: 1500 passed (1500), in 123 files. That is 1496 plus 4 new tests, (r22) to (r25).
- No `dotnet` command was run.
- `git diff --stat 70c6f46f HEAD` lists exactly the two files above.

**What still rests only on jsdom and has not been seen in a real browser**
- Focus staying on a busy `aria-disabled` retry button through a repeated failure, in Chrome, Edge, Firefox and Safari.
- Focus not dropping when a mouse click does not focus a button.
- Focus landing on the heading in a real drawer. The "dialog frame counts as no control" rule rests on Fable's read of `Drawer.tsx`.
- Screen readers announcing the read-failed text and the new reset message once each. The facts prove only that the text changes in the live region.
- The look of `aria-disabled` against `:disabled`, and no layout jump beyond one text line.

**Found, not fixed**
- Nothing outside the two files.
- The planned retry still resets the form on success. It now says so, but it does not preserve HR's entries. The status retry still preserves them. The two same-named buttons differ in effect. R-5a-111 chose a message over a value-path change, because no review cycle is left to verify one.
- If HR picks the same value again after the reset message shows, the message clears. This is deliberate: "the next edit" counts.

Files:
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a7f38e7247da90a11\frontend\src\pages\admin\editPerson\HrFactsSection.tsx`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a7f38e7247da90a11\frontend\src\pages\admin\enhedsspor\__tests__\PersonDrawer.hrFacts.test.tsx`
