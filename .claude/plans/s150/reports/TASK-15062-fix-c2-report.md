TASK-15062-FIX-C2-REPORT

Both fixes are done and committed on top of `30d16c64` in the same worktree and branch (`s150-15062`). Nothing is merged or pushed.

**Commits**
- `f6544985` removes the stray `frontend/bak.tsx`.
- `390e6ef4` is the guard change and its pin.
- **How `bak.tsx` got there:** my mutation script copied `TeamOversigt.tsx` to a relative path that landed inside `frontend/`, and `30d16c64` swept it into the commit. The copy is now removed.
- **Item 3 (my item-13 report):** its "clean after restoring from a copy" line now needs this addendum: the copy was committed in `30d16c64` and is removed in `f6544985`. I did not edit the report file.
- From now on I keep backup copies in the scratchpad or restore with `git checkout -- <file>`.

**Guard.** `frontend/src/pages/approval/TeamOversigt.tsx:588` is now `if (e.defaultPrevented || document.querySelector('[role="dialog"]')) return`. The comment above it says why each half is needed:
- `defaultPrevented`: Radix handles Escape in a capture-phase listener and closes the dialog, which React flushes before this bubble-phase listener runs. The dialog is already gone from the DOM by then.
- Open-dialog check: mid-write the dialog stays open and a disabled button drops focus to `<body>`, so `e.target` cannot identify a dialog's Escape.

**New pin** in `TeamRowDetail.test.tsx`: "an Escape a dialog already handled (default prevented, dialog gone from the DOM) does not collapse the row".
- It adds a capture-phase `document` keydown listener that calls `preventDefault()` on Escape, as Radix does, and removes it in a `finally`.
- With no dialog in the DOM, the row must stay open.
- The Escape-during-a-write pin and the unchanged "Escape collapses the open row" test stay green.

**Mutation.** I dropped `e.defaultPrevented ||` and ran the file. It went red: `× an Escape a dialog already handled (default prevented, dialog gone from the DOM) does not collapse the row`, 1 failed and 57 passed. I restored the file from a scratchpad copy, and the committed code has the guard.

**Gate** (each command run alone through the lock)
- `tsc --noEmit`: exit 0.
- `npm run lint`: exit 0.
- `npm run typecheck:e2e`: exit 0.
- `npm run build`: exit 0.
- `npx vitest run`: 124 files, 1656 tests, all passed, exit 0 (1655 plus the new pin).

**Checks**
- `git ls-files frontend/bak.tsx` prints nothing.
- `git diff --stat 1083d6c7 HEAD -- src tests docs docker tools` prints nothing.
- `git status --short` is clean.

**Found, not fixed:** nothing new.