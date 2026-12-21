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

# Fix-up 1 (Step 5a cycle 1)

Commits: e263c29a (first pass) -> f6f9a4f6 (fix-up 1), same branch. The reviewer file `.claude/reviews/S151-TASK-15118-5a-reviewer.md` did not exist in the main checkout when I read; I worked from Codex's file and the ruling r5a-15118-c1.md.

## Per item
1. **Stacking order.** `.strip` z-index 10000 -> **50**. Survey of `frontend/src/**/*.module.css`: SearchOverlay 9000; EntitlementSection / AgreementConfigEditor / AgreementConfigList / EntitlementConfigEditor 1000; Toast 200 (and AfgraensningControl 200); Tooltip 150; DropdownMenu 110 and Select 110; Dialog 100/101 and Drawer 100/101; the fixed scrims OrgStructureDialogs, RetLeaderPicker, UnitDrawer 60; StrukturPanel toolbar 5 (sticky, inside the shell, not window-pinned). Lowest window-pinned layer is 60, so 50 is below all. No own-answers test presses the strip while a product overlay is open (checked: the strip is pressed only on the page; the stop/renewal tests use the strip's own notice).
2. **Shell only.** Rule is now `html[data-testpanel-reserved] #root > :first-child`. Pin: "the page is exactly the window tall" (document.scrollHeight === innerHeight), both sizes.
3. **Document scrolls.** `html[data-testpanel-reserved] body { padding-bottom: var(--testpanel-strip-height) }`. The strip shows on `/login`; pin: trial click on "Udfyld login som Demo Global Admin (demo_admin)", both sizes. That pin is green on e263c29a too (the cast list ends above the strip at these sizes), so it is a kind-R pin; mutation: delete the body padding rule and use a window short enough for the login page to be taller than the window (not run; the sizes the brief names do not reach it). Stated, not shown.
4. **Pins, red on e263c29a** (run with my src changes reverted, tests kept): the exactly-the-window-tall case red (`Expected: 720 / Received: 1146`, and 768 / 1242: the 426 px of the toast wrapper plus the strip); (d) the day drawer's "Færdig" red at both sizes (`<div class="_row_a6hcq_35">…</div> from <div>…</div> subtree intercepts pointer events`), green after. (e) "Log ud alligevel" with a hung save: **green on e263c29a**, and it cannot be turned red by the strip: Radix's modal sets `pointer-events: none` on `<body>`, which the strip (a child of body) inherits, so the strip never receives a click while that dialog is open. Mutation ME-1 (strip z-index 10000 and min-height 95vh) leaves it green, which shows this. It is a kind-R pin for the dialog's own reachability; the day drawer (not Radix) does turn red under ME-1 (red at both sizes). (f) **toast: not built.** No toast fires on Dorte's page (the toast callers are admin/delegation pages) and the fake server has no admin answers; I did not edit the fake server.
5. **Hook pins.** Browser: "Godkend måned is clickable above a strip made taller after mount, narrowed to WxH" (opens at 2400 wide, narrows, waits for a taller strip, trial click). My first attempts, a stop notice and the "Skifter …" line, made the strip taller but the page is locked then and "Godkend måned" is disabled (a switch locks the page), so they cannot test it; the narrowing is the way. Red under mutation MA-1 (the observer not created): both sizes `locator.click: Timeout 10000ms exceeded`; green with it. Vitest: `src/testpanel/__tests__/reserveSpace.test.tsx` (stubbed ResizeObserver: variable and attribute set on mount, follow 147px -> 190px, gone after unmount). Mutation A (no observer): `expected '147px' to be '190px'`. Mutation B (no removeAttribute): `expected true to be false`. Both restored.
6. **Shortcut** tagged `shortcut(QUAL-BF-022)` in panel.module.css with the true-now text.
7. **Comment** at Panel.tsx's hook now says: shell shortened, document padded, window-pinned layers handled by the z-index. The earlier report line about screens outside the layout was wrong: the login, loading and error screens use `min-height: 100vh`, which the `height` rule does not shrink, and they scroll the document, which the body padding now lets reach above the strip.

## Counts and exit codes
tsc 0; lint 0; typecheck:e2e 0 (after removing one unused import it had flagged); build 0; boundary 0 ("both builds clean"); vitest 142 files / 1807 tests (141/1806 + the new file's 1 case), exit 0. Own-answers group through `npm run test:panel -- --own-answers-only`, zero retries: RESULT PASS, AC-2 3/3, AC-3 15/15, plus ac1-strip. After the unused-import removal I re-ran ac1-strip alone: 13 passed (the 18 of the group run was before that edit; a behaviour-free change). Helper dependence: I import only `openAs`, `typeHours`, `typingDay`, `monthOf`, `noteHandover` from helpers.ts and fakeServer's `server`, `strip`, `DORTE`; none of the new cases uses the clock helpers (the (e) case uses `page.clock.install()` and `fastForward` directly).

## Not built / not checked
(f) toast pin; a popover/dropdown pin; a dialog taller than the window; the demo-stack AC-1b / AC-2 presses of "Færdig" (owner-pending).

# Fix-up 2 (Step 5a cycle 2)

Merge first: local master merged into the branch (`7b6f976f`), no conflict, nothing resolved by hand. Fix-up commit: see below (one commit after the merge). The reviewer file `S151-TASK-15118-5a-c2-reviewer.md` did not exist in the main checkout when I looked; I worked from the ruling r5a-15118-c2.md.

## Per item
1. **Cap, not fix.** `panel.module.css`: `height … !important` replaced by `max-height: calc(100vh - var(--testpanel-strip-height))`, no `!important` (the shell has `height: 100vh`, so the cap alone shortens it; measured: window-tall pin green). **Declared deviation from the ruling's selector:** the ruling's plain `#root > :first-child { max-height }` does not keep the login page growing. I measured it (login at 1280x720, document height 954, wrapper 720 tall, h1 top -452 at the end of the scroll, cast note under the strip): `max-height` caps the login wrapper's growth too, because `min-height: 100vh` only raises the box to 720 and the 1050 px of centred content still overflows above the top. So the selector is `#root > :first-child:has(> header)`: the shell (AppLayout renders the app's `<header>` as a direct child, `AppLayout.tsx:12`) is matched; the login, loading and error screens and the toast wrapper are not. Everything else of the ruling stands.
2. **Login pins** (replace the old one): (a) "the login page's heading is not cut off at the top" (h1 top >= 0 at scroll 0); (b) "the login page's last tester note scrolls above the strip" (note's bottom <= strip's top after scrolling to the end). Both wait for the lazily loaded cast list first (without that wait, (a) passed on the old code because the list had not rendered yet; I caught that on my first red run). Red on f6f9a4f6 (its CSS restored for the run), both sizes: (a) `Expected: >= 0 / Received: -218` (1280x720), `-194` (1024x768); (b) `Received: -92` and `-124`. Green with the fix. Both are kind F.
3. **"Log ud alligevel"** relabelled kind R, saying the strip cannot turn it red (Radix's `pointer-events: none` on body, inherited by the strip); no mutation named.
4. **Comments** now say what is true: the `shortcut(QUAL-BF-022)` comment (shell = #root's first child with a `<header>` child and `height: 100vh`; other first screens have no header and only a min-height; upgrade triggers unchanged), the hook comment in `Panel.tsx`, and this report's item 7 (below). Item 7 of fix-up 1's report ("they scroll the document, which the body padding lets reach above the strip") now stands, with the cause stated: they keep `height: auto` because the cap does not match them.
5. **reserveSpace.test.tsx** restores jsdom's own `offsetHeight` descriptor in `afterEach` instead of deleting it.
6. **Runs.** One full own-answers group through the command, zero retries: RESULT PASS at 7b6f976f, AC-2 3/3, AC-3 15/15, ac1-strip included, handovers 26. Gate: tsc 0; lint 0; typecheck:e2e 0; build 0; boundary 0; vitest 142 files / 1807 tests, exit 0 (equal to fix-up 1; no test added or removed in this fix-up). The own-answers files of TASK-15116 are unchanged (the merge brought them; I did not touch them).

## Not built / not checked
Items 7-8 of the ruling (accepted, not built). `:has()` needs a browser that supports it (every evergreen browser since 2023; the product's own CSS already uses it, `AppLayout.module.css`). The panel's second-tab notice and error screen not re-measured.
