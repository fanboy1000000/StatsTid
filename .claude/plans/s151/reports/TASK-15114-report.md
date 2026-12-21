TASK-15114-REPORT

Branch `worktree-agent-ac0a87a254d9461df`, commits `3be085da` and `85f3f5f9` (on `2899024f`). Nothing uncommitted; `git status --short` empty (nothing untracked under `frontend/`). Not merged.

## First action
- HEAD before: `172e1881` (the pushed master). LOCAL master was `2899024f`, which contains `4bc39c81` and the W1 + TASK-15117 merges. Fast-forwarded to `2899024f` (`git merge --ff-only master`). HEAD after: `2899024f`. Master did not move afterwards (`git merge-base --is-ancestor master HEAD` true at the gate), so "merge master before the gate" was a no-op.
- Junction: I made `frontend/node_modules` myself from PowerShell (`New-Item -ItemType Junction`), no install.
- Reports: this file is in the scratchpad (see the end of the final message for whether the main-checkout write was accepted).

## What changed (all in `frontend/`)
- `vite.config.ts`: function form; `testPanel = command === 'serve' && mode === 'testpanel'` (l.~31), `define: { __TESTPANEL__: JSON.stringify(testPanel) }`; under the same condition only: port 3002, `strictPort`, `host: 'localhost'`, and the `blankPage()` dev-server middleware plugin (serves `/__test/`, `/__test`, no store; HTML with one `<script type=module src=/src/testpanel/blank.ts>`, no React). `/api` proxy, `preview`, and `test` blocks unchanged (re-indented). The path literal is repeated in the config instead of imported from `texts.ts` (an import of a source file there adds a "config module format" warning; the warning for `vite.config.ts` itself pre-exists).
- `package.json`: `"dev:test": "vite --mode testpanel"` only.
- `src/main.tsx`: `startApp()` extracted; `if (__TESTPANEL__) void import('./testpanel/start').then(m => m.startPanel(startApp)) else startApp()`.
- `src/pages/LoginPage.tsx` (+ `.module.css`): `TestPersona`, the five personas (incl. `_0284`), `fillLogin` (literal password) and the `import.meta.env.DEV` block removed; `const CastList = __TESTPANEL__ ? lazy(() => import('../testpanel/CastList')) : null` rendered in `Suspense`. The css module lost its `persona*` block (the cast list has its own css module).
- `src/testpanel/` (new): `testpanel-env.d.ts` (the boolean's declaration), `texts.ts`, `cast.ts`, `storedLogin.ts`, `requestRecord.ts`, `tabLock.ts`, `switcher.ts`, `notice.ts`, `Panel.tsx` + `panel.module.css`, `start.tsx`, `blank.ts`, `landing.ts`, `CastList.tsx` + `castList.module.css`, and `__tests__/` (helpers.tsx, switcher, tabLock, requestRecord, panel, boundaryTerms).
- `scripts/check-build-boundary.mjs` (new).
- Not touched (census 4 prints nothing): pageSaves.ts, SkemaPage.tsx, Header.tsx, useSkema.ts, api.ts, AuthContext.tsx, Dialog.tsx, the cast json, index.html. GOLDEN-CHECK `git diff --stat 74087931 HEAD -- <the four paths>` prints nothing.

## The seams TASK-15115 builds on
All in `frontend/src/testpanel/`.
- **Wrapper** (`requestRecord.ts`): `installRequestRecorder(): RequestRecorder` (l.75) installs over whatever `window.fetch` is current; `recorder.remove(): void` restores the earlier fetch only if the wrapper is still the current one. One recorder per install; no singleton, so tests can install over a fake fetch.
- **Entry shape** (`RequestEntry`): `{ id, method (upper case), path (no query), authorization (the login the request carried, memory only), isWrite (non-GET and not POST /api/auth/login), outcome: 'open'|'ok'|'failed', status: number|null, sentAt, endedAt }`. Entries are mutated in place. `recorder.entries()`, `recorder.month()` (latest `{year, month}` from the two month reads, at send time), `recorder.subscribe(listener)`.
- **How an outcome is set:** `recorder.settle(entry, status | null)` (null = network error); 2xx is `ok`, everything else `failed`; sets `endedAt` and notifies subscribers. It may be called again on an entry that has ended: that is the seam for "a request the guard sent again counts by its final outcome".
- **Where a request is seen as it leaves / where its answer returns:** inside `wrapped` (l.104): the block that builds the entry is "the moment it leaves" (the place for the hold and the header rewrite: `input`/`init` are still unsent there); `await bound(input, init)` (l.127) is the send; `recorder.settle` right after it (l.128/131) is where the answer comes back (the place for the 401 guard; return the same `Response`, a test pins identity).
- **The panel's own requests:** `ownFetch(input, init)` (l.53) calls the `fetch` captured at install (or `window.fetch` when none installed): never recorded, never held.
- **The strip's notice place:** `notice.ts`: `showPanelNotice({ text, action?: { label, onClick } })`, `clearPanelNotice()`, `getPanelNotice()`, `subscribePanelNotice()`. `Panel.tsx` renders it as a `role="status"` line with an optional button. Use `RENEWING`, `RENEWAL_FAILED`, `RENEWAL_RETRY` as the texts.
- **Stored-login helper:** `storedLogin.ts`: `storeLogin(token, employeeId, role)`, `clearStoredLogin()`, `storedLoginSubject()`. The one `shortcut(pending)` comment is at `storedLogin.ts:4-5`; both the blank page and the renewal use `storeLogin`.
- **Text module exports** (all plain strings): `BLANK_PAGE_PATH, PANEL_TITLE, STRIP_SIGNED_IN_AS, STRIP_NOBODY, CAST_GROUP_LABEL, OTHER_USER_LABEL, OTHER_USER_BUTTON, SWITCH_TO_LEADER, BACK_TO_EMPLOYEE, SWITCHING, SWITCH_STOPPED, SWITCH_ANYWAY, STOP_REASON_FLUSH, STOP_REASON_WRITE, STAY, SECOND_TAB, RENEWING, RENEWAL_FAILED, RENEWAL_RETRY, BLANK_FAILED, BLANK_TO_LOGIN, CAST_LOGIN_INTRO, CAST_NOTE_MONTH, CAST_NOTE_ROLES, FILL_LOGIN_AS`. Renewal texts: `RENEWING` ("Fornyer login …"), `RENEWAL_FAILED`, `RENEWAL_RETRY` ("Prøv igen", a product text, not on the list; `STAY` likewise).
- **Also usable:** `createSwitcher(recorder, navigate?)` / `startPanel(startApp, locks?)` (returns `{ stop() }`), `acquireTabLock(locks?)` (`{ granted, release(): Promise<void> }`), constants `QUIET_MS`, `UNANSWERED_MS`.
- **Globals read:** `window.fetch` (wrapped), `window.location` (`origin` in the recorder; `assign` in the switcher; `search`/`replace` in the blank page), `document` (the panel root, the blank page), `navigator.locks` (tab lock), `localStorage` (`statstid_token`, `statstid_user`), `sessionStorage` (`statstid_testpanel_came_from`), `Date.now`, `setTimeout`/`setInterval`.
- "Tilbage til medarbejderen" memory: `sessionStorage` key `statstid_testpanel_came_from`, written only when a switch actually leaves (so a cancelled switch changes nothing). Set only by "Skift til min leder"; every other switch (cast, other user, back) clears it. It is also forgotten when the tab closes (sessionStorage).

## The boundary script
- Command and folder for O-5: `node scripts/check-build-boundary.mjs` in `frontend/`, after "Build frontend" (it needs `dist`; it makes and removes its own `--mode testpanel` build in `os.tmpdir()`). Exit 0 clean, 1 on a found term, a missing "Log ud alligevel", a missing `dist`, or a failed second build. Takes about 5 s plus a ~1 s build.
- Exports `ABSENT_TERMS`, `PRESENT_TERMS`, `termVariants`, `scanBuild`, `report`; main runs only when run directly. Case-insensitive; each term in raw, `\uXXXX`, `\u{…}` and `\xXX` forms; file names and contents of text-like files.
- **Clean run, both builds** (exit 0, quoted from `boundary-final.txt`): per build, each of the 23 absent terms `ok`: demo_styx1, demo_admin, /__test/, testpanel, Testpanel, Anden demobruger, Skift til min leder, Tilbage til medarbejderen, Skifter bruger, Skiftet er stoppet, Skift alligevel, allerede åben i en anden fane, Fornyer login, Login kunne ikke fornyes, then the panel's other texts: Skift til anden demobruger, Det der ventede på at blive gemt, En ændring siden appen blev indlæst, Skiftet mislykkedes, Til login-siden, Adgangskode for alle demobrugere, Demodata ligger i den forrige måned, Højere roller ser også alle lavere faner, Udfyld login som; and `present ok "Log ud alligevel"`. Last line: `build boundary: both builds clean`.
- **Fable c2 N-2 (settled):** the first clean test-mode production build printed, under `=== --mode testpanel build: C:\Users\b200895\AppData\Local\Temp\statstid-boundary-mNkiUD`, every absent term `ok` including `"testpanel"` (23 `absent ok`, `present ok "Log ud alligevel"`, `build boundary: both builds clean`). Vite did not write the mode name into the product code.
- **The red run** (default build, fixture `src/redfixture.ts` importing `texts` (all 25 exports passed to console.log), `cast`, `castPerson`, `startPanel`, `CastList`, `./testpanel/blank`, imported from `main.tsx`; reverted, `git diff` empty after): every one of the 23 absent terms FOUND in `assets/index-C22vUbtg.js`, each with its match, none blind. Matches (term → matched string): demo_styx1 → `…people:[{username:\`demo_styx1_1986\`,name:\`dorte b…`; demo_admin → `…{username:\`demo_admin\`,name:\`demo global …`; /__test/ → `var vh=\`/__test/\`,yh=\`testpanel\`…`; testpanel and Testpanel → `testpanel` (case-insensitive; both found); Anden demobruger, Skift til min leder, Tilbage til medarbejderen, Skifter bruger, Skiftet er stoppet, Skift alligevel, Fornyer login, Login kunne ikke fornyes, Skift til anden demobruger, Adgangskode for alle demobrugere, Udfyld login som, Til login-siden, Skiftet mislykkedes → their own lower-cased text; `allerede åben i en anden fane` → raw UTF-8 `statstid er allerede åben i en anden fane` (this minifier writes raw, not escaped, so the escaped-forms path found nothing to prove here; its unit test is B-b below); Det der ventede på at blive gemt / En ændring siden appen blev indlæst / Demodata ligger i den forrige måned / Højere roller ser også alle lavere faner → raw. `present ok "Log ud alligevel"`. Both builds (default and test mode) went red, `build boundary: 46 failure(s)`. Whole output saved in the scratchpad as `boundary-red.txt`. No term was blind; no STOP.
- **A finding from the real test-mode build without the fixture** (MN-7 below): the unused texts ("Fornyer login …", "Login kunne ikke fornyes", the blank-page texts) were tree-shaken out of the retained panel, so MN-7's red lists 19 terms, not 23. That is the reason the red fixture exists.
- **MN-7** (`const testPanel = mode === 'testpanel'`, `({ mode })`): `npm run build` (default) then the script: default build all `ok`; the test-mode build FOUND 19 of the 23 terms (the four unused ones were tree-shaken out: Fornyer login, Login kunne ikke fornyes, Skiftet mislykkedes, Til login-siden), `build boundary: 19 failure(s)`. Quoted: `absent FOUND "demo_styx1"  assets/texts-DDjOgn7E.js matched "demo_styx1" …people:[{username:\`demo_styx1_1986\`…`, `absent FOUND "Skift til min leder"  assets/start-Cy0pmLRn.js matched "skift til min leder" …children:\`skift til min leder\`}),b&&b!==r…`, `absent FOUND "/__test/"  assets/texts-DDjOgn7E.js matched "/__test/"`. Reverted (`git checkout -- vite.config.ts`). Output in `boundary-mn7.txt`.

## Mutations (patch method; each file restored by writing the original back; `git status` empty after; `VITEST_FS_MODULE_CACHE=false`)
Exact forms were fixed in the mutation script before it ran (`scratchpad/mutate.mjs`); a patch that did not apply would have printed "PATCH DID NOT APPLY" (none did). A compile error never counted (vitest transforms only).

| Id | Exact change | Cases turned red | One failure |
|---|---|---|---|
| MN-1 | `flushAndLock()` replaced by `Promise.resolve({outcome:'saved', kinds:[], release: lock()})` (a lock, no flush), import `lock` | "the flush failed and the record is clean: it stops"; "Skift alligevel leaves after a stop" (needs the failed flush) | `Unable to find an element with the text: Skiftet er stoppet` |
| MN-2 | `quietAt = Math.max(clickAt + QUIET_MS, lastEnd + QUIET_MS)` -> `clickAt + QUIET_MS` | "the switch waits for 1.5 s with no write open" | `expected "vi.fn()" to be called 1 times` / `not to be called at all, but actually been called 1 times` |
| MN-3 | `startApp()` also called in the not-granted branch of `startPanel` | "a second tab: the app is not started and the notice shows" | `expected "vi.fn()" to not be called at all, but actually been called 1 times` |
| MN-4 | `answer.release()` right after the flush answers (the holder released while the quiet time still runs) | "typing during the switch's wait changes nothing"; "cancel restores editing" | `expect(element).toBeDisabled()` |
| MN-5 | `isWrite: method !== 'GET'` (login not excepted) | "a failed login request is not a write: the next switch proceeds" | `expected "vi.fn()" to be called 1 times, but got 0 times` |
| MN-6 | the write stop condition checked only once the quiet time is reached | "a hanging write ends the quiet time: the stop notice shows by 16 s after the click"; "cancel restores editing" (it relies on the 15 s stop) | `Unable to find an accessible element with the role "button" and name "Bliv på siden"` |

**Mutations I named for cases the list does not cover** (named in this report, fixed in the script, before the run):
| Id | Case | Change | Red | Failure |
|---|---|---|---|---|
| M-2 | "the switch waits for 1.5 s since the click" | `Math.max(clickAt, lastEnd + QUIET_MS)` | that case | `expected "vi.fn()" to not be called at all` |
| M-4 | "cancel restores editing" | `stay()` no longer calls `release?.()` | that case, plus all 10 others via the shared afterEach "every holder released" check | `expected true to be false` |
| M-9 | the tab lock refuses a second holder and is free again | `release` no longer ends the hold | that case | `expected false to be true` |
| M-10 | every export of the text module is on the term list | one term (`Skiftet er stoppet`) dropped from the script list | that case and the contract-strings case | `SWITCH_STOPPED: Skiftet er stoppet: expected false to be true` |
| M-month | the month goes with the switch | `switchUrl` ignores the month | that case | `expected '/__test/?user=demo_styx1_0025' to be '/__test/?user=demo_styx1_0025&year=20…'` |
| M-proceed | "Skift alligevel" leaves | `proceed()` does nothing | that case | `expected "vi.fn()" to be called 1 times, but got 0 times` |
| R-a | record notes the login | `authorization: null` | request-record case 1 | `expected { id: 1, method: 'POST', …} to match object` |
| R-b | answer handed back unchanged | `return res.clone()` | "hands the answer back unchanged" | `expected Response {…} to be Response {…}` |
| R-c | own requests not recorded | `ownFetch` uses `window.fetch` | that case | `expected [ { id: 1, method: 'POST', …} ] to have a length of +0 but got 1` |
| R-d | month from both reads | team-overview ignored | that case | `expected { year: 2026, month: 10 } to deeply equal { year: 2026, month: 11 }` |
| R-e | removal restores | `remove()` no restore | that case | `expected [AsyncFunction wrapped] to be [Function Mock]` |
| L-a | landing by role | HR lands on `/` | the LocalHR row | `expected '/' to be '/admin/opfoelgning'` |
| P-a | leader button only when the cast names a leader | `leader` always undefined | two strip cases | `Unable to find an accessible element with the role "button" and name "Skift til min leder"` |
| P-b | the employee is remembered | not written | the back-case | `expected null to be 'demo_styx1_1986'` |
| P-c | a typed name is trimmed | not trimmed | that case | `expected '/__test/?user=+emp001+' to contain 'user=emp001'` |
| T-a | no Web Locks is not "alone" | granted true | that case | `expected true to be false` |
| B-a | contract strings on the list | `demo_admin` dropped | that case | `demo_admin: expected [...] to include 'demo_admin'` |
| B-b | escaped forms searched | `if (false)` | that case | `expected [ 'allerede åben' ] to include 'allerede \u00e5ben'` |

Every mutation ended with the file restored; `git diff` empty after the batch (`git status --short` printed nothing).

## Tests: how the cases map
- Case names as in the brief, with one change: the contract name "the switch calls the product flush before its own guards" is a `describe` with four `it`s (the three scenarios the brief names plus "Skift alligevel leaves after a stop") instead of one `it`. Old → new: one `it` -> `describe` + 4 `it`s.
- The term-list case reads the script through `import.meta.glob('../../../scripts/check-build-boundary.mjs', { eager: true })` (the house way) with a non-vacuity check (more than 20 text exports; the contract strings and `/__test/` asserted on the list).
- The typing case runs with real timers (it types through user-event, whose waits vitest's fake timers stall); it needs no quiet-time wait. Every other switcher case uses fake timers.
- Harness: real `pageSaves` registry, `MinimalPage` registering a flush, fake lock manager, the recorder over a fake `fetch` whose answers the test gives, `navigate` stubbed.

## Censuses (`git grep`)
1. `demo_styx1|demo_admin` outside `testpanel/`: **0 hits** (was 5, all in `LoginPage.tsx`, removed).
2. `testpanel` (case-insensitive) outside `testpanel/`: **4 lines in 2 files**, all the gate: `main.tsx:19` (comment), `:21` (`if (__TESTPANEL__)`), `:22` (the dynamic import); `LoginPage.tsx:5` (comment), `:7` (the gated lazy import). No other hit. (Not counting `vite.config.ts`, which is outside `src`.)
3. `import.meta.env.DEV` in `frontend/src`: **0 hits** (was 3: the code and two comments, all removed).
4. Not-touched files: empty diff.
5. Extra: `Test-personaer|Udfyld login` in frontend outside the panel: only the script's term `Udfyld login som`.

## Measured
- Base (this commit's parent, all tests except `src/testpanel/**`): 131 files, 1726 tests, green.
- Now: **136 files, 1756 tests** green (+5 files, +30 tests: switcher 11, tab lock 3, request record and landing 10, strip 3, term list 3).
- `npx tsc --noEmit` 0 errors; `npm run lint` 0; `npm run typecheck:e2e` 0; `npm run build` 0; boundary script 0 (exit statuses read from the unpiped commands; boundary as a standalone run).

## For O-5 (FRONTEND.md paragraph)
Test mode (`npm run dev:test`, `vite --mode testpanel`) starts the dev server on port 3002 (strict, localhost only) with a coloured strip on every page: who you are, the seven demo people from `src/testpanel/testpanel-cast.json`, "Skift til min leder", "Tilbage til medarbejderen" and a field "Anden demobruger" for any other user. A switch is a real login: the panel locks typing and lets the page send what waits (the same product step as "Log ud"), waits until 1.5 s have passed since the click and 1.5 s with no write open, stops with "Skiftet er stoppet" if a save failed or hangs for 15 s, and then leaves the app for the dev-server-only blank page `/__test/`, which logs in afresh and lands per role. One tab at a time (Web Locks). The panel exists only behind one compile-time boolean `__TESTPANEL__`, defined in `vite.config.ts` as `command === 'serve' && mode === 'testpanel'`, so it is a literal `false` in every production build whatever its mode; product code reaches the panel only in `src/main.tsx` and `src/pages/LoginPage.tsx`. Every text the panel shows is a constant in `src/testpanel/texts.ts`; `frontend/scripts/check-build-boundary.mjs` searches `dist` and a `--mode testpanel` production build (made in a temp folder) for every panel-only text, the cast's names and the mode name, and requires "Log ud alligevel".

## Brief contradictions
- Ledger `useSkema.ts:381` for the month read: it is at `:384` (the brief already says so; confirmed at the base).
- PC-5 "outcome with its release": the code also returns `kinds` (confirmed, unused by me).
- "`jsdom has no navigator.locks`": confirmed; I inject the manager.
- The brief's hint that the page lists "Medarbejder" etc. as product words: I kept role labels as data from the cast.
- None other found. In particular `LoginPage.tsx:9-17`, `:25-58`, `:106-140` matched.

## Declared deviations
- The contract test name "the switch calls the product flush before its own guards" became a `describe` of four `it`s (above).
- The panel's visible texts that carry `Testpanel: …` (`STRIP_SIGNED_IN_AS`, `STRIP_NOBODY`, `CAST_GROUP_LABEL`) are covered by the `testpanel` term and have no extra terms; the other 9 panel-only texts got their own terms in the script (listed above). The brief named only the ten contract strings; more were needed because I added texts (reasons, blank-page failure, cast list intro and notes, "Udfyld login som").
- The blank page's `HTTP <status>` and the error message in its failure line are raw technical text, not a constant.
- `vite.config.ts` repeats the literal `'/__test/'` (see What changed).

## Not built / not checked
- Not built: Parts 2 and 3, refusing a network address (AC-8), handing the tab lock across the blank page (a second tab could take it in that instant), any retry on the blank page's lock request (the spec says refused means the notice; real-browser handover from the app page to the blank page worked in a quick Chromium smoke, see below, but is W3's to prove), the renewal/hold/401 guard (15115), the panel's browser tests (15116), the CI step and documents (O-5).
- Smoke, not a test: with `vite --mode testpanel` running and Playwright's Chromium I saw the strip on the login page with the cast, "Udfyld login som Dorte" filling the form, a second tab showing only the notice (no login form), `/__test/` in a second tab showing the notice, and `/__test/?user=…` from the first tab reaching the login (502 here: no backend) and showing "Skiftet mislykkedes: HTTP 502" with the way back; no page errors; `localStorage` token null afterwards. Not a recorded test; no backend, so the real login, landing by role, the month carry-over and the stop notice in a real browser are **unverified** (15116).
- The strip is a fixed bar at the bottom; it can cover the bottom of a page's content (no reserved space). Not checked in the real app at narrow widths.
- With no Web Locks (`navigator.locks` undefined) the app does not start and the second-tab notice shows (fail closed); real browsers on localhost have it.
- The `jest`-detection problem: Testing Library's async helpers stall under vitest fake timers, hence the one real-timer test.

## Found, not fixed
- `frontend/vite.config.ts` prints a "ESM syntax in a file loaded as CommonJS" warning on every run (pre-existing: no `"type": "module"`, config loaded natively). Not caused by this task; left.
- LoginPage `.module.css` / the file mixes LF and CRLF in the working tree because of `core.autocrlf`; git normalises it. No action.

## Shortcuts taken
- `frontend/src/testpanel/storedLogin.ts:4-5`: `shortcut(pending): writes the app's stored-login keys itself instead of going through AuthContext; upgrade when the login moves to Statens SSO (QUAL-303)`. Severity Low. Covers both the blank page and (reusing `storeLogin`) the renewal.
- No other: the panel is dev-only by construction.

## Gate results
`npx tsc --noEmit` 0 · `npm run lint` 0 · `npm run typecheck:e2e` 0 · `npm run build` 0 · `node scripts/check-build-boundary.mjs` 0 (both builds clean) · `npx vitest run` 136 files / 1756 tests green (base 131 / 1726) · red run all 23 terms found · MN-7 red · MN-1 … MN-6 each red on the named case · GOLDEN-CHECK empty · `git status --short` clean, no untracked file under `frontend/`.

## Fix-up 1 (5α and Step 5a cycle 1)

Commit `447057eb` on the same branch (on `85f3f5f9`). Master had not moved beyond `2899024f` (nothing to merge). Not touched: api.ts, AuthContext.tsx, SkemaPage.tsx, Header.tsx, pageSaves.ts, useSkema.ts, e2e/. The `shortcut(pending)` at `storedLogin.ts:4-5` is as it was (item 9 is the Orchestrator's).

**1. Per-attempt cancel and release** (`switcher.ts`). Every switch is now an `Attempt` object made in `start` (target, click time, cameFrom, flush answer, cancelled flag, its own release, timers); the flush answer, the timers and the recorder subscription all close over their own attempt, and a cancelled attempt releases its own holder when its flush answers, whatever attempt came after. New case: "a cancelled switch whose flush answers late releases its own holder, after a second switch was started" (a failed write makes each switch stop at once; the flush is resolved by hand: stop, stay, start again, resolve both, stay → `isPageLocked()` false and the input enabled). Kind N. Red: mutation F1 (cancellation judged by shared state: `if (a.cancelled && attempt === null) return answer.release()`) → `AssertionError: expected true to be false` (the holder leaks); that case plus the two "Skift alligevel" cases that end in `afterEach`'s "every holder released" check.

**2. Boundary scanner decodes escapes** (`scripts/check-build-boundary.mjs`). `decodeEscapes()` turns `\uXXXX`, `\u{…}` and `\xXX` into the characters *before* case-folding; terms are matched case-folded only (the old `termVariants` is gone, so its test and mutation B-b are retired). The matching sits in `scanFiles(files)` (in memory: `{ rel, text }`), which `scanBuild(dir)` calls with a build folder's files, so tests need no file system. Tests (`boundaryTerms.test.ts`): Codex's two cases (`"allerede \u00c5ben i en anden fane"`, `"En \u00e6ndring siden appen blev indl\xe6st"`), a `\u{e5}` case, a raw upper-case "ALLEREDE ÅBEN …", and that a clean file finds nothing and still finds "Log ud alligevel". Kind N. Red: F2-1 (no decoding) → `expected [] to deeply equal [ 'allerede åben i en anden fane' ]`; F2-2 (case-fold before decoding) → the same assertion.
- Boundary runs after the change: **clean run** `node scripts/check-build-boundary.mjs` → exit 0, both builds, 23 absent `ok` each, `present ok "Log ud alligevel"`, last line `build boundary: both builds clean` (`boundary-final2.txt`). **Red run** (fixture of the first run, now importing `blankEntry` instead of `blank`; reverted, `git status` empty after): exit 1, **all 23 terms FOUND in the default build and 23 in the test-mode build, none `ok`**, each with its match (same lines as the first red run, e.g. `"allerede åben i en anden fane" matched … statstid er allerede åben i en anden fane …`), `build boundary: 46 failure(s)` (`boundary-red2.txt`).

**3. The switch waits for the product flush.** New case "the switch waits for the product flush: with no write open it does not leave until the flush answers": a flush resolved by hand; click, advance 3 s with no write → no navigation; resolve `saved` → navigation. Kind N. Red: F3 (`a pending flush counts as agreement`: `if (open.length === 0) {` instead of `a.flush === 'saved' && open.length === 0`) → `expected "vi.fn()" to not be called at all, but actually been called 1 times`.

**4. "Skift alligevel" waits for the product flush.** The stopped state carries `flushPending` (flush unanswered and its 15 s since the click not passed); `Panel.tsx` renders the button `disabled` with `aria-busy` (no new text); `proceed()` also refuses while pending; the late answer or the 15-s timer republishes the state. Cases: "it is disabled and busy until the flush has answered, then leaves" and "it is enabled once the flush has had its 15 s without answering". Kind N. Red: F4a (button never disabled) → `expect(element).toBeDisabled()`; F4b (the deadline never sets `flushDeadlinePassed`) → `expect(element).toBeEnabled()`; M-proceed (`proceed` does nothing) turns the leave assertions red.

**5. The blank page is testable.** The import-time `void runBlankPage()` moved to the new `blankEntry.ts` (the dev middleware's script now points at it); `runBlankPage(locks?, go?)` takes the lock manager and the navigation function. `blank.test.ts` (kind N): (a) the tab lock before the login: a refused lock sends no request, keeps the stored login, shows the notice (red BL-1: `if (!lock.granted) show(...)` without the return → `expected "vi.fn()" to not be called at all, but actually been called 1 times`); (b) the stored login is cleared before the login and a failed login leaves nobody (red BL-2: `clearStoredLogin()` removed → `expected 'old' to be null`); (c) the stored login in AuthContext's shape (`statstid_token`, `statstid_user` = `{"employeeId","role"}`) and the landing by role with the month (red BL-3: key order swapped in `storeLogin` → `expected '{"role":"LocalLeader","employeeId":"d…' to be '{"employeeId":"demo_styx1_0025","role…'`).

**6. The config literal.** `viteConfig.test.ts` reads `vite.config.ts` with `import.meta.glob(…, { query: '?raw' })` (non-vacuity: length > 500) and expects `const BLANK_PAGE_PATH = '<BLANK_PAGE_PATH>'`. Kind N. Red: VC-1 (`'/__testing/'` in the config) → `expected '/// <reference types="vitest" />\nimp…' to contain 'const BLANK_PAGE_PATH = \'/__test/\''`.

**7. Red conditions.** Every test file now carries a "Red conditions:" header (named mutations, never reverting): switcher, tabLock, requestRecord, panel, boundaryTerms, blank, viteConfig.

**Mutation batch.** All earlier mutations (MN-1 … MN-6, M-*, R-*, L-a, P-*, T-a, B-a) re-run against the new code (their patch texts adapted to `a.clickAt`, `a.release` etc.): each still red on its named case, files restored, `git status --short` empty. Output in `mutations2.txt`.

**Gate (after fix-up 1):** `npx tsc --noEmit` 0 · `npm run lint` 0 · `npm run typecheck:e2e` 0 · `npm run build` 0 · `node scripts/check-build-boundary.mjs` 0 (both builds clean) · `npx vitest run` **138 files / 1765 tests green** (was 136 / 1756: +blank, +viteConfig test files; +9 tests: switcher +4, boundary +1 net, blank +3, viteConfig +1). Test-file count/size note: base without the panel stays 131 / 1726. `git status --short` clean; nothing untracked under `frontend/`.

**Recorded, not built (as ruled):** item 8 (tab-lock handover, `unproven`, TASK-15116's zero-retry switch test), item 9, item 10.
