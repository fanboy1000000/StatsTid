TASK-15015-REPORT

*Saved verbatim by the Orchestrator on 2026-12-02, from the `ux` agent's final message (it did not write the report file).*

**In plain terms.** The "Prøv igen" (try again) button in the HR-facts editor now does what HR expects. After a failed read of the chosen date, it re-reads only that date and keeps HR's edits, the date and replace mode. Before, it silently reset the whole form. It can no longer be double-clicked into two requests, it moves focus to the section heading on success, and it is gone for a no-access (403) read. Screen readers no longer hear it twice, and a stale red "choose a regime" line no longer outlives "Fortryd erstatning". No fix lets the form send a value HR did not choose. The existing cycle-4 and cycle-5 facts stay green.

**Base and commit**
- Branch `s150-15015` from master at `e94ebd9a`. `git log --oneline -3` at checkout: `e94ebd9a`, `2e397adc`, `2826c8c0`.
- Commit `3874a4b1`, message starts `S150 TASK-15015`, with the Co-Authored-By line. Not merged or pushed.
- `git diff --stat master HEAD -- src tests docs` is not empty. The only line is `docs/sprints/SPRINT-150.md`, because master has moved on to `b6792886` with records commits. My commit does not touch it.
- The correct comparison is `git diff --stat e94ebd9a HEAD`. It shows exactly the two authorised files and nothing else.

**Fixes** (all in `frontend/src/pages/admin/editPerson/HrFactsSection.tsx`)
1. **Retry after a failed date read** (W1): `readForDate` at line 299 is split out of `onDateChange` (342). `retryRead` (490) calls `reload()` only when today's read failed (`loadState === 'failed'`, line 495). Otherwise it calls `readForDate(date)`, which keeps the entries, the date and replace mode.
2. **Cancel replace** (W2): `cancelReplace` clears the status message (line ~482).
3. **In-flight guard** (Codex W): `retryRef` guards against a second press. The button is also `disabled` while `retrying` (line 560).
4. **Focus** (N1): on success `retryRead` focuses `pd-hrf-heading`. It skips this when the planned read is still failed, mirroring `retryPlanned`.
5. **No-regimes text** (N2): this is a test only. Fact (r4) covers it.
6. **403** (N3): `readFailed` (538) excludes `noAccess`, so the button and the "Prøv igen." text are both hidden. The no-access text shows alone.
7. **Button outside the live region** (N4): the button now sits after the `role="status"` div (558-560).

**Danish copy.** No new or changed text. The 403 case now shows only "Du har ikke adgang til at se disse oplysninger." The "Oplysningerne kunne ikke hentes. Prøv igen." line is no longer shown beside it.

**Facts and mutations.** Facts are in `PersonDrawer.hrFacts.test.tsx`, run with `VITEST_FS_MODULE_CACHE=false`. Every mutation turned exactly the intended fact red; the file was restored after each. The quoted failures are the assertion messages, truncated by the grep filter I used on the runner output.

| Mutation | Fact | Failure |
|---|---|---|
| L-1: retry always calls `reload()` | (r1) date retry keeps the edits, the date and replace mode, and focuses the heading | "Expected the element to have value" (the date field) |
| L-2: `cancelReplace` leaves the message | (r2) "Fortryd erstatning" clears the status | "Expected element not to have text content" |
| L-3: no in-flight guard | (r3) second press starts no second read; the button is outside `role="status"` | "Received element is not disabled" |
| L-4: no focus move | (r1) and (r3) | "expected &lt;div role="dialog"…&gt; to be &lt;h3 id="pd-hrf-heading"…&gt;" |
| L-5: no-regimes branch replaced by the short line | (r4) no-regimes text in the status | "Expected element to have text content" |
| L-6: `readFailed` ignores `noAccess` | (r5) 403 shows no retry | "expected &lt;button type="button"…&gt; to be null" |
| L-7: button back inside the status | (r3) | "expected &lt;button type="button"…&gt; to be null" |

- L-4 turns two facts red because focus is asserted in both (r1) and (r3).
- Fact (r3) covers the live-region check for L-7 as well as the in-flight check for L-3.

**Gate** (in `frontend\`, run in the foreground, one at a time)
- `npx tsc --noEmit`: exit 0.
- `npm run lint`: exit 0.
- `npm run typecheck:e2e`: exit 0.
- `npm run build`: exit 0.
- `npx vitest run`: 1480 passed (1480). That is the 1475 baseline plus 5 new tests, in 123 files.
- The new tests are (r1), (r2), (r3), (r4) and (r5).
- `PersonDrawer.hrFacts.test.tsx` alone: 67 passed.
- No `dotnet` command was run.

**Not built or checked**
- A real screen-reader check of the live region, and a real double-click timing check. The facts use jsdom and `fireEvent`.
- No test for "date retry fails again"; I judged it covered by the same code path.

**Found, not fixed**
- Nothing new in the authorised files.
- `readForDate` returns `'ok'` for an unusable date (an early return that existed before). This is harmless, because the retry button only shows after a usable-date read failed.

Files:
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a7f38e7247da90a11\frontend\src\pages\admin\editPerson\HrFactsSection.tsx`
- `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a7f38e7247da90a11\frontend\src\pages\admin\enhedsspor\__tests__\PersonDrawer.hrFacts.test.tsx`
