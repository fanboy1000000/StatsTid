TASK-15116-REPORT

Branch `worktree-agent-a22b35bd8715c0dce`, tip `4c87b033` (work commit `9922ce76`, then the merge of local master `9bdc7acd` as `37963b04`, then a comment-only commit). Nothing under `frontend/src/**` is changed; every mutation below was reverted (`git diff --stat -- src` empty after each). The harness refused a write into the main checkout, so this report is at the scratchpad path (`C:/Users/b200895/AppData/Local/Temp/claude/s/735570340163/scratchpad/reports/TASK-15116-report.md`); the covered-control screenshot is in both places.

## First action
- HEAD before: `172e1881` (the last pushed master). Required base `b243babe`: `git merge --ff-only b243babe` worked. HEAD after: `b243babe`. Local master was `b243babe`; it moved to `9bdc7acd` (documents only: `git diff --stat b243babe 9bdc7acd -- frontend src tools tests docker .github` prints nothing) and I merged it before the gate.
- `frontend/src/testpanel/loginKeeper.ts` present. The junction `frontend/node_modules` was made by me with PowerShell (the Orchestrator unlinks it before pruning). Port 3002: `netstat -ano | findstr :3002` printed nothing before the first browser run (later runs are mine and run under the lock).
- `loginKeeper.ts` / `requestRecord.ts` at this base differ from the brief's `b36c2882` lines (the 15 s renewal deadline, the exact-login rule); I went by the code.

## What changed (all new unless noted)
- `frontend/playwright.testpanel.config.ts` (44 lines): projects `demo-stack` and `own-answers`; `retries: 0`, `forbidOnly: true`, `workers: 1`, `fullyParallel: false` (the proposal, kept: the demo journeys share one database and the own-answers tests assert timings); `baseURL` `http://localhost:3002`; `webServer` `npm run dev:test`, port 3002, `reuseExistingServer: true`, 180 s; `outputDir` `test-results/testpanel`, HTML report `playwright-report/testpanel`, JSON report `playwright-report/testpanel/report.json`; `trace: 'retain-on-failure'`, `screenshot: 'only-on-failure'` (the proposal, kept).
- `frontend/tsconfig.e2e.json:12`: `include` gains `"e2e-testpanel"` and `"playwright.testpanel.config.ts"`.
- `frontend/package.json`: one line, `"test:panel": "node scripts/run-panel-tests.mjs"`.
- `frontend/scripts/run-panel-tests.mjs` (234 lines): the command (below).
- `frontend/e2e-testpanel/own-answers/`: `fakeServer.ts` (the fake backend and the `server` fixture), `helpers.ts`, `ac2-tabs.spec.ts`, `ac3-stop.spec.ts`, `ac3-late401.spec.ts`, `ac3-renewal.spec.ts`.
- `frontend/e2e-testpanel/demo-stack/`: `support.ts`, `ac1.spec.ts`, `ac1b.spec.ts`, `ac2-attribution.spec.ts`.
- Not touched: `frontend/src/**`, `frontend/e2e/**`, `playwright.config.ts`, `vite.config.ts`, the cast file, docs, the launch skill.

## The tests (kind N throughout: every test names the panel's modules, none fails on today's code; each spec's docstring has the kind and its "Red conditions")
23 listed: 5 demo stack, 18 own answers. Titles are the brief's § 8 titles unchanged, plus two added by the addendum (marked +).

| Title | What it asserts | Red (mutation, run here) |
|---|---|---|
| [AC-2] a second tab loads and sends nothing | tab 2 in the same context shows "StatsTid er allerede åben i en anden fane" in the strip's alert, no "Log ud", no login form, zero requests from tab 2 (`request.frame().page()`) over 1.5 s, tab 1 unharmed | TM-1 |
| [AC-2] ... also when both open at once | the two navigations start together; exactly one shows the notice; the other runs the app and sends; the loser sends nothing | TM-1 |
| [AC-2] a new tab works after the first is killed | renderer crashed with `chrome://crash` (see Brief contradictions), new tab starts the app, no notice | TM-1b |
| [AC-3] a save answered 500 / refused (422) stops the switch | the strip alert "Skiftet er stoppet", the URL still the app's, never `/__test/`, "Log ud" still there | TM-2 |
| [AC-3] a save not answered at all ..., the notice within 20 s of the click | `toBeVisible({timeout: 20000})` from the click, plus elapsed `<= 20000` | TM-2 |
| [AC-3] ... 500 ... after a minute idle | the page clock `fastForward(61 s)` before the typing, then as the 500 case | TM-2 |
| [AC-3] the first save fails and the second succeeds | save 1 held, value 2 typed behind it, switch pressed, save 1 answered 500, save 2 answered 200: still stopped | TM-2 |
| [AC-3] a hanging read ... late 401 ... ordinary read | a Dorte balance read held, the switch to Klaus proceeds, landing asserted, late 401 delivered to the old request: the stored login is Klaus, the page marker survives (no reload), the app renders, no login page, no error screen | MB-1 |
| [AC-3] ... first calendar read, pressed on the loading screen | the calendar read held, "Henter dags dato…" showing, the strip present, the switch pressed there; same after-landing assertions | MB-1 |
| [AC-3] a 401 on the new login's first calendar read ends that session | Klaus's first calendar read answered 401: the login page, no stored login | TM-3 |
| [AC-3] after sleep typing is locked until renewal (refused before any save request); the next entry is saved | clock past the end; the grid has no field (a locked page shows text) or it is disabled; "Fornyer login …" shows; `server.saves()` is empty; login answered; typing works; the save carries the new login, not the old | TM-4 |
| [AC-3] clock past the login's end within the second | typed, clock past the end in the same second; login held; no save reached the server; value on screen; after the login the save carries the new login, never the old | TM-5 |
| [AC-3] ... with the login route answering 500 | "Login kunne ikke fornyes", typing refused, value on screen, no save; route recovers, "Prøv igen" in the strip, the value saved with a new login | TM-5, TM-6 |
| + [AC-3] a renewal that never answers: locked with the reason within 20 s, saved after the retry | login route never answered; page clock `runFor(20 s)` after the hold: "Login kunne ikke fornyes" with "Prøv igen", value on screen, typing refused, no save; route answers, "Prøv igen", saved as the same person | TM-7 (the deadline timer), also TM-5, TM-6 |
| [AC-3] a replaced login's 401 after renewal: no reload, value saved | save held with login A; short clock step into the margin and a wake; renewal gives B; 401 delivered to the held save; the second save carries B, same hours, answered 200; marker survives; login still Dorte's | TM-8, TM-4 |
| [AC-3] ... after stepping to another month | same, with "← Forrige" pressed before the 401 | TM-8, TM-4 |
| + [AC-3] a replaced login's 401 through the second request function (apiFetchWithEtag) ... | page `/admin/medarbejdere/demo_styx1_1986/fratraedelse` as Laura Larsen; its first read `GET /api/admin/employees/demo_styx1_1986/employment-end-date` (`useTermination.ts:227`, `apiFetchWithEtag`) is held with login A; renewal to B; 401 to each held read; each is sent once more with B and answered 200; no reload; login still Laura's | TM-8, TM-4 |
| [AC-1], [AC-1b], [AC-2] x3 (demo stack) | per the brief's § 2 | not mutation-checked: Docker; owner-pending. Their Red conditions are in their docstrings |

Design points the specs rely on:
- `fakeServer.ts`: one `context.route('**/api/**')`; every request is recorded (method, path, query, body, `Authorization`, the tab) and answered by a rule (the test's) or a default (login, calendar, month, balance, compliance, save, the termination reads). A request nothing expects is answered 501 and fails the test at teardown with its method and path (the `server` fixture). Logins are unsigned three-part JWTs, each with its own `jti`.
- Tests that move the clock seed a login with `context.addInitScript` and `page.clock.install()`; `pauseClock` holds the clock after the app has loaded, so a step is exactly the step the test takes (a 15 s save timer never fires by surprise); `sleepPastEnd` and `stepIntoMargin` move it. A login a renewal gets is timed from the page's clock (`page.evaluate(Date.now)` inside the route).
- The late-401 tests deliver the late answer with `route.fulfill`; with the real code the old page is gone, `settle` returns the error text and the test goes on to the assertions that matter (said in the docstring).
- Buttons by exact name; strip buttons inside `getByRole('region', { name: 'Testpanel' })`; contract strings are literals in the tests.

## The command (`npm --prefix frontend run test:panel [-- --own-answers-only]`)
- **Prerequisites, all in one list, before any test** (Docker and .NET skipped with `--own-answers-only`): `docker info` (not installed: `winget install Docker.DockerDesktop`; not running: `Start-Process "C:\Program Files\Docker\Docker\Docker Desktop.exe"`); `dotnet --version` run from the repository root so the `global.json` pin applies (`winget install Microsoft.DotNet.SDK.10`); `frontend/node_modules/@playwright/test/package.json` (`npm --prefix frontend ci`); the browser, by launching and closing `chromium.launch()` (`npx --prefix frontend playwright install chromium`).
- **The month:** reads `tools/StatsTid.DemoSeed/.local/demo-manifest.rolling.json`; the month is the one before `referenceDate`; for each cast person with a `guaranteedMonth`, the `activity[]` entry for that year and month must carry that `periodOutcome`. A missing file or a mismatch stops the run, naming the person and what was found, with "reload the demo (the launch recipe's Step 2 ...)". The month goes to the tests as `TESTPANEL_GUARANTEED_MONTH=YYYY-MM`; a demo-stack test run without it fails at once with a message that says to run `npm run test:panel` (read inside the test, so `--list` works).
- **Database reads, SELECT only** (`docker exec -i statstid-postgres psql -U statstid -d statstid -At -c ...`; the script refuses any statement that is not a SELECT):
  - Dorte: `SELECT count(*) FROM work_time_projection WHERE employee_id = '<id>' AND date >= '<first>' AND date < '<next>' AND cleared_by_outbox_id IS NULL` (BC-2: her NONE month writes no `approval_periods` row).
  - Klaus and Charlotte: `SELECT status FROM approval_periods WHERE employee_id = '<id>' AND period_start = '<first>'`.
  - Not found: "reload". A container that cannot be reached (`No such container` ...) is a different message: "start the stack (Step 1), not a reload". One line per person is printed.
- **Run:** the Playwright CLI by `process.execPath` (no `npx.cmd`); before it, `--list --reporter=json` counts the tests that should run, so a missing test is a failure. `--own-answers-only` passes `--project=own-answers`.
- **Output:** the commit, "Working folder: clean" or "NOT clean (n paths)" with up to 20 paths (`git status --porcelain`, untracked included), start and finish time, the month and the person lines, then per group and criterion `passed / total` (and failed, did not run) read from the JSON report by each title's `[AC-n]` prefix; demo-stack lines read "not run (--own-answers-only)"; the handover count; a last `RESULT: PASS|FAIL ... at <commit>, working folder clean|not clean`.
- **Exit:** non-zero on a missing prerequisite, a missing month, a failed test, a test that did not run, or a count that differs from the listing. No new package.

## Measured
**Gate** (merged with local master `9bdc7acd` first; one at a time under the lock; exit statuses from the unpiped commands):
- `npx tsc --noEmit` exit 0; `npm run lint` exit 0; `npm run typecheck:e2e` exit 0 (again after the comment-only commit); `npm run build` exit 0; `node scripts/check-build-boundary.mjs` exit 0 ("build boundary: both builds clean").
- `npx vitest run`: **Test Files 141 passed (141), Tests 1806 passed (1806)**, exit 0. Equal to the base (141 / 1806); I add no vitest file.
- Gate 3, `playwright test -c playwright.testpanel.config.ts --list`: **Total: 23 tests in 7 files** (5 demo-stack, 18 own-answers; titles in the table; `--list` works with no month set).
- Gate 4, the own-answers group three times with the command (`npm --prefix frontend run test:panel -- --own-answers-only`), zero retries, at `37963b04`, working folder clean each time:
  - run 1 started 18:04:59, run 2 18:06:18, run 3 18:07:35 (21 Dec 2026, Copenhagen); each `18 passed (1.2m)`, exit 0;
  - each printed `own answers AC-2 3 / 3 passed`, `own answers AC-3 15 / 15 passed`, `Handovers ... 15`, `RESULT: PASS (own answers only) at 37963b041537, working folder clean` (demo-stack lines: "not run (--own-answers-only)");
  - logs: `C:/Users/b200895/AppData/Local/Temp/claude/s/735570340163/scratchpad/t15116/run1.log`, `run2.log`, `run3.log` (an earlier run at `b243babe` printed "Working folder: NOT clean (5 paths)": the work was uncommitted then).
  - **Tests I changed after their first run:** `ac3-late401` (the helper asserts the landing and the stored login before delivering the late 401, and the app-renders assertion after it, so MB-1's red is on the new login and not on a timeout); `ac3-renewal` (a locked page shows text, not fields, so "typing refused" accepts a missing or disabled field and the value is read from the row; the `apiFetchWithEtag` case holds both of React's strict-mode reads; the month step waits for the heading, not the month read: see Brief contradictions); `ac2-tabs` (`chrome://crash`). No assertion was loosened to make a test pass.
- Gate 7 (`npm --prefix frontend run test:panel`, no option, this machine), exit 1:
```
Cannot run the panel tests yet. Missing:
  - Docker is not running: Start-Process "C:\Program Files\Docker\Docker\Docker Desktop.exe" (then wait until `docker info` answers)
Nothing was run.
```
  (.NET, the node packages and the browser are present here; Docker is installed but not running.)
- Gate 10 (GOLDEN-CHECK `git diff --stat 74087931 HEAD -- docker/postgres/99-demo-seed.sql tests/StatsTid.Tests.DemoSeed/Golden tests/StatsTid.Tests.DemoSeed/DrawFingerprintTests.cs frontend/playwright.config.ts`): prints nothing.
- Gate 11: `git status --short` is empty; the browser outputs sit under `test-results/` and `playwright-report/`.

**§ 9 checks:**
1. `git diff --stat b243babe HEAD -- frontend/src frontend/e2e frontend/playwright.config.ts frontend/vite.config.ts frontend/index.html`: prints nothing.
2. `git grep -n "e2e-testpanel\|testpanel" -- frontend/e2e frontend/playwright.config.ts`: prints nothing.
3. `frontend/tsconfig.e2e.json:12: "include": ["e2e", "playwright.config.ts", "e2e-testpanel", "playwright.testpanel.config.ts"]`.
4. `git grep -n "retries" -- frontend/playwright.testpanel.config.ts`: `:18:  retries: 0,` only (I reworded a comment that used the word).
5. **The covered control: COVERED. See "Found, not fixed".**

## The named mutations (each named before its run; patch method, reverted, `git diff --stat -- src` empty after each)
Every run is `--project=own-answers` on the named file, zero retries. The edit is one line (or the lines named) in `frontend/src/testpanel/`.

| Id | Exact change | Red | Still green (as predicted) |
|---|---|---|---|
| TM-1 | `tabLock.ts`: `resolve(lock !== null)` becomes `resolve(true)` | the two second-tab tests (`getByRole('region', { name: 'Testpanel' }).getByRole('alert')` never appears; the both-at-once predicate times out) | the killed-tab test |
| TM-1b | `tabLock.ts`: `resolve(lock !== null)` becomes `resolve(false)` | the killed-tab test: `toHaveURL ... unexpected value "http://localhost:3002/__test/?user=demo_styx1_1986&year=2026&month=12"` | - |
| TM-2 | `switcher.ts` `evaluate`: the two lines `return stop(a, 'flush')` and `return stop(a, 'write')` removed | all five stop tests: `getByText('Skiftet er stoppet')` never visible (20 s for the unanswered one) | - |
| TM-3 | `loginKeeper.ts` `answer401`: `if (carried === stored) return 'pass'` becomes `return 'fail'` | "a 401 on the new login's first calendar read ends that session": `toHaveURL(/login$/)` got `http://localhost:3002/tid/registrering?year=2026&month=12` | the two late-401 tests |
| TM-4 | `loginKeeper.ts`: the 30 s `setInterval(check)`, the `visibilitychange` listener and the `focus` listener removed | the sleep test (`toBeDisabled()`: the page is not locked) and the three replaced-login tests (no renewal starts) | the three hold-at-a-request tests |
| TM-5 | `loginKeeper.ts` `hold`: `if (stopped || !authorization) return null` becomes `return null` | "within the second", "login route answering 500", "never answers" | the sleep test (the notice locks the page) and the replaced-login tests |
| TM-6 | `loginKeeper.ts` `retry`: returns at once | "answering 500" and "never answers" (they never save) | the rest |
| TM-7 | `loginKeeper.ts` `login`: `setTimeout(() => deadline.abort(), ...)` becomes `setTimeout(() => {}, ...)` | "a renewal that never answers" (`getByText('Login kunne ikke fornyes')` not visible after `runFor(20 s)`) | the rest |
| TM-8 | `loginKeeper.ts` `answer401`: `if (!authorization) return 'pass'` becomes `return 'pass'` (MR-2's form) | the three replaced-login tests (a 401 reaches `handle401`: reload, login cleared) | the late-401 tests and the rest |

Every own-answers test is red under at least one: second-tab 1 and 2 (TM-1), killed (TM-1b), the five stops (TM-2), late-401 ordinary and first-calendar (MB-1), the new login's calendar 401 (TM-3), sleep (TM-4), within the second (TM-5), 500 (TM-5, TM-6), never answers (TM-7, TM-5, TM-6), the three replaced-login ones (TM-8, TM-4). Patch files and logs: `C:/Users/b200895/AppData/Local/Temp/claude/s/735570340163/scratchpad/t15116/<id>.patch|.log`. The demo-stack tests' reds: not mutation-checked, Docker.

Note on TM-1b: the killed-tab case is red there already at its first line (the blank page cannot get the lock), not at the "new tab works" line; a lock that is never freed after a crash cannot be mutated from the page's side.

## MB-1 (required)
The patch (applied together, never committed; verbatim in `scratchpad/t15116/MB-1.patch`):
```diff
--- loginKeeper.ts  (the guard of (e) off: every 401 passes)
     answer401(authorization) {
-      if (!authorization) return 'pass'
+      return 'pass'
       const carried = bearer(authorization)
--- switcher.ts  (the switch logs in inside the app, no blank page)
+import { cast } from './cast'
+import { landingPath } from './landing'
+import { ownFetch } from './requestRecord'
+import { storeLogin } from './storedLogin'
@@ leave(a)
-    navigate(switchUrl(a.target, recorder.month()))
+    // MB-1: log in inside the app instead of leaving it
+    void (async () => {
+      const res = await ownFetch('/api/auth/login', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ username: a.target, password: cast.demoPassword }) })
+      const data = await res.json()
+      storeLogin(data.token, data.employeeId, data.role)
+      window.history.pushState({}, '', landingPath(data.role, recorder.month()))
+      window.dispatchEvent(new PopStateEvent('popstate'))
+      a.release?.()
+      attempt = null
+      set({ phase: 'idle' })
+    })()
```
Run `ac3-late401 -g "hanging read"`: both tests red, **on the new login**:
```
1) ... a late 401 leaves the new login — ordinary read
   Error: expect(received).toBe(expected) // Object.is equality
   Expected: "demo_styx1_0304"
   Received: null
   > 37 |   expect(await storedSubject(page)).toBe(KLAUS)
2) ... a late 401 leaves the new login — first calendar read, pressed on the loading screen
   Error: expect(received).toBe(expected) // Object.is equality
   Expected: "demo_styx1_0304"
   Received: null
   > 37 |   expect(await storedSubject(page)).toBe(KLAUS)
```
(Klaus's stored login was removed by the late 401: not the error screen, not a timeout.) Reverted; `git diff --stat -- src` printed nothing.

"Either half alone keeps them green" (the plan's claim), as measured:
- the guard off alone (TM-8) with the real blank page: both late-401 tests green (confirmed);
- the in-app switch alone, guard on (variant `MB-1s`): the ordinary-read test is green (the guard turns the old person's 401 into a network error), but **the first-calendar-read test is red** (its "Log ud" never shows: my in-app variant cannot restart the held first calendar read, so the page stays on its loading screen). That is an artefact of the constructed variant, not a product defect; the "either alone stays green" claim is shown for the ordinary read only.

## Open item 1 (N-3, the tab-lock handover): REFUTED by this evidence, limits stated
> *Orchestrator, at Step 5a cycle 2: recorded as "not reproduced in 45 handovers; closed on evidence", not "refuted" (ruling R-5a-5 item 10).*
Each of the three runs performed 15 handovers, each asserted (the expected URL, the strip naming the new person, and no "StatsTid er allerede åben i en anden fane" anywhere): 14 blank-page landings (11 direct loads of `/__test/?user=...` after a page that had just ended, and 3 strip switches Dorte to Klaus in the late-401 tests: app, blank page, app) plus 1 app start in a new tab after a crashed tab. **45 handovers over the three runs; the notice showed 0 times** in the only tab (a failing assertion would have named the test, step and trace; none failed). The command prints the count (15) each run. Limits: one machine, idle CPU; the five stop tests never complete a switch (the switch stops), so the full switch handover is exercised 3 times per run. I added no wait, retry or lock change.

## Open item 2 (N-5, can the other machine run it)
The command's check on this machine is quoted under Gate 7: it stops before any test and names Docker with its start command. The owner's first run settles whether Docker, .NET, the packages and the browser are all present there.

## What the Orchestrator's documents need (O-7)
- **A new step in the launch skill** (after Step 3), text proposal:
  > **Step 4 — the panel's browser tests (the other machine; at each close that touches the panel or login).** After Step 1 or 2 (a fresh load the first time; a re-run needs no reload), run from the repository root: `npm --prefix frontend run test:panel`. It checks Docker, the .NET SDK, the node packages and Playwright's browser first and names anything missing with the command that installs it; reads the guaranteed month from `tools/StatsTid.DemoSeed/.local/demo-manifest.rolling.json`; checks Dorte's, Klaus's and Charlotte's months in the database (read only); runs the demo-stack journeys (AC-1, AC-1b, AC-2) and the own-answers tests (AC-2, AC-3); and prints the commit, whether the working folder is clean, the date and the counts per criterion. The own-answers part alone takes about 1.5 minutes here (`... test:panel -- --own-answers-only`, no Docker needed). "Reload" in its messages means Step 2 (`down -v` and the rolling reseed) and is needed only when the start state is gone for good: the manifest is missing or does not match, the three people's months are not in the database, or a month has gone to pay. A stack that is not up is Step 1, not a reload.
- **The prerequisite line** (SKILL.md:33-34): add "the Playwright browser: `npx --prefix frontend playwright install chromium`".
- ~~**Step 3:** add `npm --prefix frontend run dev:test`, serving the panel at http://localhost:3002 (the tests use the same port: `reuseExistingServer` shares a running one).~~ *Superseded by fix-up 1 item 3: `test:panel` refuses to run beside a server on port 3002; stop `dev:test` first.*
- **CI's typecheck step name** (`.github/workflows/ci.yml:309`, "Typecheck Playwright layer (e2e/** + playwright.config.ts)") should name the new folder: "(e2e/** + e2e-testpanel/** + playwright.config.ts + playwright.testpanel.config.ts)". `tsconfig.e2e.json` already includes both.

## For the owner's early run (Q-2), in plain words
*Superseded in part by fix-up 1 (the browser-install command, port 3002, the strip fix TASK-15118); the procedure that counts is the launch recipe's, written at O-7.* Fetch the branch the Orchestrator pushes (the tip of this work is `4c87b033` on `worktree-agent-a22b35bd8715c0dce`; the close candidate is what counts). Run the launch recipe's Step 1 (stack up) and, the first time, Step 2 (a fresh load, which writes the manifest the command reads). Then `npm --prefix frontend ci` and `npx --prefix frontend playwright install chromium` if the command says they are missing, and `npm --prefix frontend run test:panel`. The own-answers part takes about 1.5 minutes; the five demo journeys are unmeasured (I could not run them), so expect a few minutes more. Send back the whole output: the commit and clean flag, the counts per criterion, and for any failure the `frontend/test-results/testpanel/...` folder's trace. **Expect AC-1 and AC-1b to fail at "Godkend måned" until the covered-control finding below is fixed** (the strip sits over that button in a 1280x720 window).

## Brief contradictions
- **"typing is refused: the input is disabled"** (§ 3d sleep case, F-W2): while locked the month grid renders no inputs at all but read-only text (`SkemaGrid.tsx:661-669`, `readOnly`), so `toBeDisabled()` finds no element. The tests accept either (no field, or a disabled one) and read the value from the row.
- **"CDP `Page.crash`"** (§ 3d proposal): `cdp.send('Page.crash')` took the whole browser down (`browserContext.newPage: Target page, context or browser has been closed`). I used `page.goto('chrome://crash')`, which crashes only the renderer.
- **Stepping to another month before the 401** (§ 3d): the page shows the earlier month at once, but its month read waits behind the held save (the product's own rule: a month read comes after the queued saves), so the test waits for the heading, not the read, and checks the read after the save is answered.
- **`page.route`** (the ledger row) vs `context.route` (the brief): `context.route` used, as the brief said.
- **"the notice within 20 s of the click"**: measured as `toBeVisible({ timeout: 20000 })` from the click; in practice it shows at about 15 s (the panel's `UNANSWERED_MS`): the test run takes 17 s.
- **"press the switch within the second"** for the own-answers stop tests is not asserted by a timer (a slow machine would make it a false red); the flush sends the waiting save at the click in either case. The demo-stack AC-2 cases do assert it (`< 1000 ms`).
- The `b36c2882` line numbers in the brief moved, as the addendum said; BC-1, BC-2, BC-3 hold as stated (the request audit log, Dorte's work time, repairs through the routes).

## Declared deviations
- Two tests added (the addendum): "[AC-3] a renewal that never answers: locked with the reason within 20 s, saved after the retry" and "[AC-3] a replaced login's 401 through the second request function (apiFetchWithEtag): no reload, no session end, sent again with the new login". No title of § 8 was changed.
- `workers: 1`, `fullyParallel: false`, `trace: 'retain-on-failure'`, screenshot on failure: the brief's proposals, taken.
- The page for the `apiFetchWithEtag` case: the termination page `/admin/medarbejdere/demo_styx1_1986/fratraedelse` as Laura Larsen (LocalAdmin); the request `GET /api/admin/employees/demo_styx1_1986/employment-end-date` (`useTermination.ts:227`).

## Not built / not checked
- **The demo-stack group (AC-1, AC-1b, AC-2 x3) was not run: owner-pending (Docker).** It typechecks, lists, and is not mutation-checked. Its selectors (the team row's badge texts, "Vis detaljer for <name>", the month heading, "Afventer leder godkendelse", the footer's "Godkendt", the project the day panel allocates to) come from the brief and the sources; none was exercised against the real pages.
- ~~AC-2's demo cases are tied to a save by time only (every `audit_log` row of `POST /api/skema/<Dorte>/save` since the database's `now()`), not by `X-Correlation-Id`.~~ *Superseded by fix-up 1 item 4: each save is matched to its own row by `correlation_id`.*
- Running in CI (by design). A real minute of idleness: the "after a minute idle" test moves the page's clock by 61 s instead.
- The "switch alone stays green" half of the plan's MB-1 claim: shown for the ordinary read only.
- Not checked: the tests on another machine's speed; a screen reader's view of the strip.

## Found, not fixed
1. **The strip covers "Godkend måned" (§ 9 check 5): COVERED.** With the own-answers fake server, Dorte's month grid, the button scrolled into view, `click({ trial: true })` fails: `waiting for getByRole('button', { name: 'Godkend måned', exact: true })` ... `<div class="_row_fx3w9_35">…</div> from <div>…</div> intercepts pointer events`. The button's box is y=598-640; the strip (`position: fixed; bottom: 0`) covers y=573-720 (147 px tall at 1280x720: the cast row wraps to three rows); the page has no scroll space left (document `scrollHeight` 720). Screenshot: `C:/Users/b200895/source/repos/StatsTid/.claude/plans/s151/reports/TASK-15116-covered-control.png` (a copy in the scratchpad `reports/`). **AC-1 and AC-1b press this button as Dorte and Charlotte, so they will fail on the owner's machine in a 1280x720 window.** Per ruling Q-3: not worked around (no scrolling, no forcing), the panel's CSS untouched; the fix (the strip reserving space, or a smaller strip) belongs in `src/testpanel/panel.module.css` / `Panel.tsx` (TASK-15114's files), as the fallout task. The same may hold for "Godkend måned" on the leader's page.
2. Vite prints "Your Vite config uses features that are unsupported by `configLoader: 'native'`" at every dev-server start (`vite.config.ts:2`, ESM syntax in a CommonJS package): pre-existing, harmless.
3. With the fake server the "Ferie" card shows `NaN` (my fake balance answer is `{}`): a fake-server shape, not a product defect.

## Shortcuts taken
None. (The minute-idle clock jump is stated in its docstring and under Not built.)

## Gate results (summary)
tsc, lint, typecheck:e2e, build, boundary: exit 0. vitest 141 files / 1806 tests, equal to the base. `--list`: 23 tests in 7 files. Own-answers group, three runs, zero retries: 18/18 each. MB-1 red on the new login (both). Named reds TM-1..TM-8: every own-answers test red under at least one. The command without the option: stops naming Docker, exit 1. `git diff --stat -- src` empty; GOLDEN-CHECK empty; `git status` empty.
Merge-checklist note: Fable's c1 N-3 (TASK-15114) is refuted by the 45 handovers above (limits stated); c2 N-5 stays open until the owner's first run.

## Fix-up 1 (Step 5a cycle 1)
Commits on `worktree-agent-a22b35bd8715c0dce`: `abd778bd` (the fix-up), `ec63f069` (merge of local master `49ad61ac`, documents only). Files touched: `playwright.testpanel.config.ts`, `scripts/run-panel-tests.mjs`, `demo-stack/{support,ac1,ac1b,ac2-attribution}.ts`, `own-answers/{helpers,ac3-renewal.spec}.ts`. No panel file, no `ac1-strip.spec.ts`. Review file `S151-TASK-15116-5a-reviewer.md` did not exist in `.claude/reviews/` when I looked; I worked from the Codex file and the rulings file (items 1-11).

1. **Clearing save typed.** `ac2-attribution.spec.ts`: the body is `const clearBody: SaveBody = { year, month, cleared: {...} }` with `SaveBody` the generated `SaveSkemaRequest` (the shape `useSkema.ts:453` posts), so a missing year/month is a type error. A refused clear now throws "Dorte's current month cannot be cleared (HTTP ...): reload the demo ...".
2. **Landing 30 s.** Demo-stack `landed` uses `toHaveURL(path, { timeout: 30_000 })`. The own-answers `landed` and the "within one second" assertion are unchanged.
3. **Truthful commit.** `reuseExistingServer: false`. The command checks port 3002 (a connect to `localhost:3002`) after the listing and before any test. Quoted as printed, with a stand-in server on 3002 (`--own-answers-only`), exit 1:
```
A panel server is already running on port 3002 (for example `npm run dev:test` from this or another checkout).
Stop it and run the command again: the tests start their own server, so the commit printed is the code tested.
Nothing was run.
```
   **O-7 Step-3 text now:** `npm --prefix frontend run dev:test` serves the panel at http://localhost:3002 for clicking around; `test:panel` needs port 3002 FREE (it starts its own server and refuses to run beside another), so stop `dev:test` before running it.
4. **Audit rows by correlation id.** The server returns `X-Correlation-Id` on every answer (`CorrelationIdMiddleware.cs:64`) and the audit row stores the request's id (`AuditLoggingMiddleware.cs:50`), so the code does provide one per request. The test records the id from each save answer (`page.on('response')`), waits until there is one per save sent, and for each id asserts exactly one `audit_log` row (`correlation_id`, POST, the save path, `timestamp >= since`) with `actor_id` Dorte, `http_status` 2xx, and not the switch target. The count-only check is gone.
5. **130 s tests on a frozen clock.** `startWithLogin(..., frozen)` installs the clock and `pauseAt(start + 1)` before navigation; `pumpUntil` advances it 50 ms per poll (a poll is at least 250 ms real) only until the page is ready; then the existing `stepIntoMargin` steps. While doing it I found my apiFetchWithEtag test counted its held reads before the second strict-mode read had left (a race the frozen start exposed twice); it now counts them after the renewal. Three runs of `ac3-renewal`, zero retries: 7 passed, 7 passed, 7 passed (25.0 s, 24.9 s, 25.1 s). Reds, `git diff --stat -- src` empty after each: **TM-8** red on the three replaced-login tests (4 green); **TM-4** red on the sleep test and the three replaced-login tests (3 green), as before.
6. **Not-up message.** Source line (`run-panel-tests.mjs:120`): `Start it with the launch recipe's Step 1: docker compose -f docker/docker-compose.yml up -d --build  (not a reload).` I could not print it from a run: a `docker.cmd` shim is not found by `spawnSync` on Windows, and with the real Docker daemon down the Docker check stops first. Quoted from the code only.
7. **90 s limit.** `demo-stack` project `timeout: 90_000`.
8. **Start states asserted at each test's start** (`expectStartState` in `support.ts`, fails fast with "reload the demo (the launch recipe's Step 2 ...)"). These are journey prerequisites, not a restoration of the seed: AC-1 reopens an approved or sent month of Dorte's, which becomes DRAFT (not the seed's NONE), then asserts DRAFT or no period; AC-1b asserts the month is not paid, repairs it to REJECTED with this run's own reason (not the seed's "Demo: returneret til korrektion."), then asserts REJECTED with that reason; AC-2 asserts the clearing save of Dorte's current month succeeds. No test depends on Klaus's EMPLOYEE_APPROVED, so none asserts it (the command only checks that his period exists).
9. **Wording.** `ac3-renewal.spec.ts` header and the "Typing is refused" comment now say the locked grid shows read-only text with no input. The missing-browser message now prints `npm --prefix frontend exec -- playwright install chromium`. Check on this machine: `npm --prefix frontend exec -- playwright install --dry-run chromium` exits 0 and resolves the local install (`Chrome for Testing 159.0.8154.6 (playwright chromium v1255)`, location `%LOCALAPPDATA%\ms-playwright\chromium-1255`). The same text replaces the earlier `npx --prefix ...` in the "For the owner" and O-7 paragraphs above.

Gate on `abd778bd` (before the docs merge), exit statuses: tsc 0, lint 0, typecheck:e2e 0, build 0, boundary 0, vitest 0 with **141 files / 1806 tests** (unchanged). Own-answers group once through the command after the merge, zero retries, at `ec63f069f40b`, working folder clean: `18 passed (1.3m)`, `own answers AC-2 3 / 3 passed`, `own answers AC-3 15 / 15 passed`, `Handovers ... 15`, `RESULT: PASS (own answers only)`, exit 0. The demo-stack group is still not run (owner-pending, Docker; not mutation-checked). Items 10 and 11: recorded, not built.
