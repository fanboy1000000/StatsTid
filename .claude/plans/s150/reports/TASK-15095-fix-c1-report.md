TASK-15095-FIX-C1-REPORT

All seven items are in, on top of `54b642a0`, with the gate green. The toast-race fact (item 2) came out red, so it is skipped and reported for registration, not fixed. The tree is clean, and `git diff --stat 38f1fdb6 HEAD -- src tests docs docker tools frontend/src/lib/api-types.ts` prints nothing.

**Commits.** `190cde2c` is the change. `06444dcb` and `684590d9` repair two comment and skip-line slips I made in `190cde2c`. All three are authored by Sonnet 5.5 and start with "S150 TASK-15095 fix c1".

**Per item** (test file: `frontend/src/pages/admin/enhedsspor/__tests__/PersonDrawer.flexCapException.test.tsx`)
1. **Fact 9 can fail, and is now F.**
   - After "Gemmer…" shows, it focuses the dialog's enabled "Close" button, then presses Escape.
   - L-5 (the Drawer guard removed) now turns three tests red:
     - the Drawer fact;
     - `(8) F: Escape with the confirm dialog open closes only the dialog; an unsaved edit survives`;
     - `(9) F: Escape during a write in flight (pressed inside the dialog) changes nothing, then the held answer shows`.
   - The header and the test name now say F.
2. **Toast race: RED, so `it.skip`.**
   - Fact `(9b)` mounts a toast after the dialog opens and presses Escape from inside the dialog.
   - `onClose` was called once, so the race is real.
   - It is `it.skip`, with a comment naming the review finding (NOTE 1) and saying the fix belongs in the kit `Drawer` or `Dialog`.
   - For you to register: the toast is the highest Radix layer and never marks Escape handled, so the drawer closes. The review says it also affects `PersonPickerDialog`.
3. **Create mode.** `(10b) R` renders the drawer with `isNew` and expects no "Flexgrænse" heading and no exception read.
4. **L-6 (`key={user.userId}` removed from the mount).** Red: `(5) F: a switch to another person starts at november 2026 for that person`.
5. **Month announced.**
   - `aria-live="polite"` is on the month label (`FlexCapExceptionSection.tsx`).
   - Pinned by `(14) F`.
   - L-7 (the attribute removed) turns `(14)` red.
6. **Helper line.**
   - The text is now the ruling's wording, word for word.
   - Pinned by `(15) F`.
   - L-8 (the added clause removed) turns `(15)` red.
7. **Fact 13** asserts `headers['If-Match']` equals `"3"` exactly.

I did not touch `FlexCapExceptionAction.tsx`.

**Gate** (through the shared lock)
- `npx tsc --noEmit`, `npm run lint` and `npm run typecheck:e2e`: all exit 0.
- `npm run build`: exit 0. The first attempt exited 99 (lock wait timed out), so I re-ran it.
- `npx vitest run`: 125 files, **1673 passed, 1 skipped** (1674 total). That is 1670 plus 4 new tests (`10b`, `14`, `15` and the skipped `9b`).