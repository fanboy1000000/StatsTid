# TASK-15118 report

Base: worktree started at 172e1881 (pushed master); `git merge --ff-only 4c87b033` succeeded. Branch tip: see `git log` on worktree-agent-afc15e58a6db75688 (one commit).

## What was built
- `frontend/src/testpanel/Panel.tsx`: `useReserveSpace`. While the strip is mounted it sets `--testpanel-strip-height` (its measured height, kept current by a ResizeObserver) and `data-testpanel-reserved` on `<html>`; both removed on unmount.
- `frontend/src/testpanel/panel.module.css`: `html[data-testpanel-reserved] #root > * { height: calc(100vh - var(--testpanel-strip-height)) !important }`.
- Why not body padding (my first try, also red): AppLayout's shell is `height: 100vh` and scrolls inside `.main` (`AppLayout.module.css:4,15`), so the page itself has nothing to scroll. The shell must be made shorter.
- `frontend/e2e-testpanel/own-answers/ac1-strip.spec.ts` (new): 3 tests.
- No product file, texts.ts, or other test file touched. Panel not mounted => no attribute, no variable, rule inert (the CSS file is only imported by Panel).

## RED (kind F) on 4c87b033, quoted
Both (a) 1280x720 and (b) 1024x768 fail with (click timeout set to 10 s in the test to get the call log):
`TimeoutError: locator.click: Timeout 10000ms exceeded ... done scrolling - <div class="_row_fx3w9_35">…</div> from <div>…</div> subtree intercepts pointer events`
(c) loading-screen strip: kind R, passes on base. Mutation MR-1 (named before run): `start.tsx` does not call `root.render(<Panel…/>)` -> (c) red: `expect(getByRole('region',{name:'Testpanel'})).toBeVisible() ... element(s) not found`. Restored.
After the fix: a, b, c green.

## Gate (all exit 0)
tsc --noEmit; lint; typecheck:e2e; build; check-build-boundary ("both builds clean"); vitest 141 files / 1806 tests passed (equal to base, no edits to existing tests); `npm run test:panel -- --own-answers-only`: 21/21 passed (18 of TASK-15116 + 3 new), zero retries, RESULT PASS (it says "working folder not clean" because it ran before the commit).

## Brief contradictions
None on claims. Note: the strip is 147 px at 1280x720 as stated.

## Declared deviation / small note
- `typeof ResizeObserver === 'undefined'` guard in Panel.tsx: jsdom (TASK-15114's unedited panel vitest cases) has none; without it 20 existing tests failed. Real browsers always have it.

## Not built / not checked
- Not checked: the leader's "Godkend måned" page (TASK-15116 suspected it) and demo-stack AC-1/AC-1b (Docker, owner-pending); a page taller than the shell scrolls inside `.main`, so its last row lands just above the strip by the same rule, but I only ran the Dorte month page.
- `LoginPage`/loading screens use `min-height: 100vh`; the `height` rule does not shrink them (min-height wins), so they scroll the document, strip stays visible.
- Not mutation-tested: the fix itself beyond the base RED (the base is the red run).

## Shortcuts taken
- Panel.module.css new rule: relies on the app shell being a direct child of `#root` and `!important` over AppLayout's `height: 100vh`; shortcut(pending): not added as a code comment-tag; upgrade when AppLayout's root changes shape or gets a different mount. Severity low (test equipment).

## Found, not fixed
- Line endings: `Panel.tsx` and `panel.module.css` already mixed CRLF/LF; my additions are LF.
