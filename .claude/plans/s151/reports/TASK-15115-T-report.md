TASK-15115-T-REPORT

**First action.** Worktree `.claude/worktrees/agent-a37e9a8c1ab5065c9`, HEAD `b36c2882` (TASK-15115's tip, "Merge branch 'master'"). It descends from LOCAL master `7bc274d0` (`git merge-base --is-ancestor master HEAD` true). `frontend/node_modules` junction was present. Commit: `8c428584` (one file, 267 insertions).

## The harness
- File: `frontend/src/testpanel/__tests__/replacedLoginGuard.test.tsx` (new; the only file in the commit).
- Real code, unmocked: `apiClient` (case 1, 3i, 4), the real `AuthProvider`, the real `RequireAuth` with `useCalendarBootstrap` (cases 2, 3ii), a route table copied from the sibling's `Tree`/`LoginRouteElement` (`/login` bounces back while authenticated, so "LOGIN PAGE" means the session really ended). jsdom's own `localStorage`.
- Panel: `createLoginKeeper()` then `installRequestRecorder(keeper)` over a fake `window.fetch` (assigned before install). Teardown `keeper.stop(); recorder.remove(); window.fetch = original; localStorage.clear()`.
- Fake `fetch`: each call is recorded and waits for the test to answer it (a held answer). Where "nothing may be sent again" (cases 3, 4) and for cases 1-2, a second call to the same address is auto-answered (`repeatAnswer`), so a wrong or missing resend fails an assertion on what the app did, not a 30 s timeout.
- `window.location` replaced by `{ origin: 'http://localhost', reload }` (the seams' warning). Restored in `afterAll`.
- Logins: A and B same `sub` (`emp001`, different random tail), C `emp002`; every `exp` is +3600 s, so nothing is held.
- Renewal: `keeper.renewNow()` (seam), the fake answers its `POST /api/auth/login` with B. Never an hour advanced.
- "Log ud" (4i): a `LogUd` button calling the real `useAuth().logout()`; clicked with `fireEvent`.
- Timers: real, nothing advanced. Case 2's 401 and resend answer are delivered within milliseconds, far inside the 10 s read limit (`useCalendarBootstrap.ts:40`); the deadline timer is cleared on a result.

## The cases (all kind N)
1. Ordinary write leaves with A, held; renew to B; 401 delivered. Asserts (in order): no reload; B stored; the save seen twice, second `Bearer B`, same body; caller's result is `{ok:true,data:{saved:true}}`. Red: MR-2.
2. First calendar read leaves with A, held; renew to B; 401 delivered; resend answered with a day. Asserts: no login page, no error screen, probe shows `2026-03-15`, B stored, no reload, read seen twice, second with B. Red: MR-2.
3. Controls. (i) 401 to a request carrying stored B: `{ok:false,status:401}`, storage empty, reload once, one send. (ii) first calendar read carrying B, 401: LOGIN PAGE shows, storage empty, one read. Named mutation (declared before running): **MR-C3**, the early `carried === stored` pass removed from `answer401`.
4. (i) After "Log ud"; (ii) with C stored. Both: saw the request once, result `ok:false,status:0`, storage unchanged (null / C), no reload. Mutations: (i) **MR-C4i** (named before running): `return 'fail'` replaced by `return stored ? 'fail' : { resend: authorization }`; (ii) MR-3.

## Mutations (loginKeeper.ts, applied by sed, reverted by `git checkout -- file`; `git diff` empty after each; `VITEST_FS_MODULE_CACHE=false`)
- **MR-2**, line 198 `if (!authorization) return 'pass'` -> `return 'pass'`. Red: case 1, case 2, case 4 (i), case 4 (ii). Case 3 stays green. Quoted:
  - case 1: `AssertionError: expected "vi.fn()" to not be called at all, but actually been called 1 times` (the reload from `handle401`).
  - case 2: `AssertionError: expected <div></div> to be null` (at `queryByText('LOGIN PAGE')`: the first-read logout ended the session).
  - case 4 (i) and (ii): `expected { ok: false, …(2) } to match object { ok: false, status: +0 }` (status 401, not 0).
- **MR-3**, line 203 `&& person !== null && person === subjectOf(stored)` dropped. Red: case 4 (ii) only. `AssertionError: expected { ok: true, data: { resent: true } } to match object { ok: false, status: +0 }`.
- **MR-C3**, line 201 deleted. Red: case 3 (i) `expected { ok: true, data: { resent: true } } to match object { ok: false, status: 401 }`; case 3 (ii) `Unable to find an element with the text: LOGIN PAGE`.
- **MR-C4i**, line 204 as above. Red: case 4 (i) only: `expected { ok: true, data: { resent: true } } to match object { ok: false, status: +0 }`.

## Measured
- New file alone, with `VITEST_FS_MODULE_CACHE=false`: 1 file, 6 tests passed (cases 1, 2, 3i, 3ii, 4i, 4ii).
- Full `npx vitest run`: **140 files, 1794 tests passed**. (TASK-15114's merge log gave 138 files / 1766 before TASK-15115; 15115's own count is in its report, which I did not read; my delta is +1 file, +6 tests.)

## Gate
`tsc --noEmit` 0; `npm run lint` 0 (its file list does not include my file); `typecheck:e2e` 0; `npm run build` 0; `check-build-boundary.mjs` 0 ("both builds clean"); GOLDEN-CHECK `git diff --stat 74087931 HEAD -- <frozen files>` prints nothing; `git diff --stat b36c2882 HEAD` lists only my file.

## Brief contradictions
- Brief: "case 1 red through `handle401`, case 2 through the first-read logout." Confirmed once the test checks reload/session before waiting for the resend (the first draft waited for the second send and reddened on a waitFor timeout instead; reordered).
- Brief: "with fake timers" for case 2. I used real timers: nothing is advanced and the case finishes in ms; fake timers would only add risk. The limit is respected either way.
- No gap in the seams.

## Declared deviations
None (no case renamed; the brief gave no test names).

## Not built / not checked
- `apiFetchWithEtag` (the second sender, `api.ts:620`) is not exercised: the wrapper is the same `fetch`; the brief's cases name `apiClient` and the calendar read.
- MR-2 also reddens case 4 (both), beyond the brief's expectation of cases 1 and 2; harmless, noted.
- The browser tests (TASK-15116) are not mine. Not run in CI here.

## Found, not fixed
None.

## Shortcuts taken
None.
