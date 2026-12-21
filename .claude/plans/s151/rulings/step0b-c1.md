# S151 Step 0b, cycle 1 — the Orchestrator's rulings (2026-12-21)

On `.claude/reviews/S151-plan-codex-c1.raw.md` (Codex: BLOCKED, 1 BLOCKER, 3 WARNING, 1 NOTE unproven) and
`.claude/reviews/S151-plan-reviewer-c1.md` (Fable 5.2: APPROVED-WITH-WARNINGS, 0 / 6 / 7, one unproven). Plan Review
advises and the Orchestrator decides (`docs/AGENTS.md` § Plan Review). Every finding has one evident fix or a choice
inside the plan's own remit, so no adjudication is run: no requirement in r11 changes. Draft 2 carries every ruling
below; Step 0b cycle 2 verifies it on both lenses.

## Codex

- **C-B1 (BLOCKER) — a production build can enable the panel: accepted.** The gate is `command === 'serve' && mode ===
  'testpanel'` in Vite's config, so `vite build --mode testpanel` yields a build without the panel. AC-5's CI step
  searches **both** the default production build and a `vite build --mode testpanel` build; both must be free of every
  absent term. The red run (TASK-15114) shows the step red on a deliberate import in the default build.
- **C-W1 — sequential flushes can forget a refusal; two hanging flushes get two 15 s budgets: accepted** (and Fable N-3
  with it). "Log ud" captures both save sets (cells and work time) at the click, keeps every outcome across the whole
  operation, and enforces **one** 15-second deadline for the pair. DV-2 is confirmed in that form. 15111-T adds two
  pins: the cross-kind case (work-time save A refused while the cell flush waits, then cell save B succeeds → the
  logout stops) and the both-hanging case (notice at 15 s, not 30).
- **C-W2 — the switch's timeout check sits behind an unfinishable quiet-time wait: accepted.** A write that failed, was
  refused or is unanswered after 15 s ends the quiet-time wait at once and shows the stop notice ("Skift alligevel" or
  stay). Pin: a bounded test that the notice appears within 15 s plus a small margin while a write hangs.
- **C-W3 — AC-5's red run precedes texts a later task creates: accepted, by assigning texts.** TASK-15114 defines every
  panel-only text as a constant in the panel's module (the renewal notices among them, for example "Login kunne ikke
  fornyes"); TASK-15115 uses those constants and adds no panel text of its own. So 15114's red run finds every absent
  term. If 15115 genuinely needs a new text, it goes into the constants module through a fallout task and the AC-5
  red run is repeated.
- **C-N1 (unproven) — renewal needs a lock-only interface: accepted, merged with Fable W-1** (below).

## Fable

- **F-W1 — the page lock has three users and no release rule: accepted** (with C-N1). TASK-15111's contract
  (`pageSaves.ts`) gives a **per-holder** lock: `lock()` returns its own release; the page unlocks only when every
  holder has released (a counter, as `busyCount` already is). It also offers a synchronous **lock-only** entry that does
  not flush, for the renewal hold, so the hold never waits on a save it is itself holding. `flushAndLock()` takes a
  lock and flushes. 15115 adds the overlap case (hold and switch overlap; the hold releases; typing is still refused)
  with mutation MR-7: release clears the lock outright.
- **F-W2 — DV-1 has no test that can fail without it: accepted.** 15115's vitest adds, on the panel module with no
  app request in flight: stored login ended, advance 30 s → page locked and exactly one login request; the same on
  `visibilitychange`; after "Log ud" neither sends anything. Mutation MR-5: the timer and the wake check removed.
  15116's sleep test asserts that typing is refused before any save request is observed. DV-1 is confirmed with these.
- **F-W3 — the "Ikke alt er gemt" notice: role and Escape: accepted.** The notice uses `Dialog.tsx` as it is (role
  `dialog`, no change to the component, no new package); the tests query `dialog`, not `alertdialog`. Escape, ✕ and
  the overlay behave exactly as "Bliv på siden" (keep the login, release that holder's lock). 15111-T adds the
  eleventh AC-3b case: closing the notice with Escape restores editing and keeps the login.
- **F-W4 — the CI logout browser test can pass on a retry: accepted.** 15111-T types values derived from
  `runNonce()` / `testInfo.retry` (`frontend/e2e/helpers/dates.ts:66`) and asserts those exact values; in its
  never-extras.
- **F-W5 — if the browser cannot be installed here, MB-1 has nowhere to run: moot.** PRE-2 is done: Playwright 1.65.1's
  Chromium was installed on this machine on 2026-12-21 (`%LOCALAPPDATA%\ms-playwright\chromium-1255`). MB-1 and the
  own-answers browser tests run here. Q-2 (the early owner run) stays offered, not required.
- **F-W6 — several kind-N tests lack a mutation: accepted.** Add MN-3 (the app starts although the tab lock was not
  granted), MN-4 (the switch's lock is not taken), MR-6 (a failed renewal releases the held requests), MN-5 (the login
  request counted as a write). Any further case without a listed mutation names its mutation in the task report
  before it is run.
- **F-N1 — CI-R1 pushes 15111-T's tip itself** (the base plus test-only files, helpers included): accepted.
- **F-N2 — the revert method for 15113-T: accepted.** `git diff <15113's parent> HEAD -- tools/StatsTid.DemoSeed |
  git apply -R` in a detached worktree, then removed (FAIL-005).
- **F-N3 — DV-2's 30-second consequence:** closed by C-W1's single deadline.
- **F-N4 (unproven) — the skip line has no pin: accepted as a step.** PRE-1 also runs the full-scale generator at one
  other seed (output outside the repository). If a guarantee skips there, 15113-T adds a test at that seed asserting
  the skip list (mutation: the skip not recorded). If none skips at the seeds tried, the report says so and the NOTE
  stays open, recorded.
- **F-N5 — small drift: accepted.** C-2b starts only after C-2 is green. The lint gap of P-6 item 7 goes into a named
  task's "Not built" line (or is dropped if it is not real). The briefs name the plan base `b311519f` or later.
  `frontend/.gitignore` ignores four folders.
- **F-N6 — TASK-15114 is the largest task: noted.** If it runs long, the split is the gate, the login page and the
  boundary script first, then the panel (fallout ids 15117 … 15119).
- **F-N7 — AC-5's red run prints which string matched each term: accepted.**

## Confirmations

- **DV-1:** confirmed, with F-W2's tests and MR-5.
- **DV-2:** confirmed, in C-W1's coordinated form (one capture, one deadline).
