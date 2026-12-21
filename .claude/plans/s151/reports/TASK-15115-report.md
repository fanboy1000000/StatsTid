TASK-15115-REPORT

(Written to the scratchpad: the harness refused the write to the main checkout's reports folder from this isolated worktree.)

## First action
- Worktree HEAD before: `172e1881`. LOCAL master was `8404e2a9` (TASK-15114 merged at `6954a5b3`). Fast-forwarded to `8404e2a9`. Before the gate I merged master again (`7bc274d0`, docs only) as `b36c2882`.
- I made the `frontend/node_modules` junction from PowerShell (it worked).
- Branch `worktree-agent-a37e9a8c1ab5065c9`, HEAD `b36c2882` (commits `8f16da53`, `82e75529`, `6b19499c`, then the merge). Not merged.

## What changed
- `frontend/src/testpanel/loginKeeper.ts` (new, 222 lines): `createLoginKeeper()`. It holds the hourly renewal (l.185), the 30 s check (l.184), the wake checks (l.186-187), the hold (`hold`), the 401 verdict (`answer401`, l.197-205), `renewNow` (l.206) and `stop`. The hold uses `lock()` only. It adds no text; it uses `RENEWING`, `RENEWAL_FAILED` and `RENEWAL_RETRY`.
- `frontend/src/testpanel/requestRecord.ts` (l.5-8, 14-18, 83-90, 91, 120-170): `installRequestRecorder(keeper?)`. The hold and the header rewrite sit before the send. The 401 verdict and the one resend sit after it. `NETWORK_ERROR` is exported. With no keeper nothing changes (the send is still synchronous); 15114's tests are unedited and green.
- `frontend/src/testpanel/storedLogin.ts`: added `storedLoginToken()`.
- `frontend/src/testpanel/start.tsx`: creates the keeper, passes it to the recorder, calls `keeper.stop()` in `stop()`.
- `frontend/src/testpanel/__tests__/loginKeeper.test.tsx` (new, 22 cases, kind N).
- The `shortcut(QUAL-303)` comment is at `loginKeeper.ts:33`.

## Seams for TASK-15115-T
- **Install:**
  - `const keeper = createLoginKeeper(); const recorder = installRequestRecorder(keeper)`. Both are exports of `frontend/src/testpanel/loginKeeper.ts` and `requestRecord.ts`.
  - Put your fake on `window.fetch` first (assign it, or `vi.stubGlobal('fetch', …)`); the recorder wraps whatever `window.fetch` is current at install. Without the keeper argument there is no hold and no guard.
  - Teardown: `keeper.stop(); recorder.remove(); window.fetch = original`.
- **Stored login:**
  - Keys: `localStorage` `statstid_token` (the JWT) and `statstid_user` (JSON `{employeeId, role}`).
  - Set: `storeLogin(token, employeeId, role)` from `testpanel/storedLogin.ts`.
  - Read: `storedLoginToken()` or `localStorage.getItem('statstid_token')`.
  - "Log ud": `clearStoredLogin()` or `localStorage.clear()`.
  - The JWT must decode with `decodeJwt`: three dot-separated parts, the middle one `btoa(JSON)` holding `sub` and `exp` (seconds). See `jwt()` in `__tests__/loginKeeper.test.tsx`.
- **Call the renewal directly:** `await keeper.renewNow()`.
  - It sends `POST /api/auth/login` through `ownFetch` (the fetch current at install, so your fake). Body `{"username": <sub of the stored login>, "password": "password"}`, header `Content-Type: application/json`.
  - The fake must answer with a `Response` whose JSON is `{token, employeeId, role}`. On a 2xx the answer is stored with `storeLogin`.
  - Nothing is sent when no login is stored.
  - It resolves after the answer is settled, so start it without awaiting, answer the login from the test, then await it. Settling also releases anything the renewal held.
- **Reset between tests:** `keeper.stop()`, `recorder.remove()`, restore `window.fetch`, `localStorage.clear()`.
  - The page-save registry's holder count is module state. `keeper.stop()` releases the keeper's holder; release any `lock()` / `flushAndLock()` holder your test took.
- **Timers:**
  - `createLoginKeeper()` starts `setInterval(check, 30000)` and `setInterval(hourly, 3600000)`, and listens to `document` `visibilitychange` and `window` `focus`.
  - Under `vi.useFakeTimers()` (installed before `createLoginKeeper()`) they fire only when you advance time. With real timers they do not fire within a test. Never advance 30 s or 1 h.
  - The check acts only on a stored login that has ended or ends within 120 s.
- **What the fake `fetch` returns:** a real `Response` (`new Response(body, {status})`), or a rejection with a `TypeError` for a network error.
  - The wrapper reads `.status`; the keeper reads `.ok` and `.json()` on the login answer only.
  - The fake is called as `fetch(url, init)`. `init.headers` is a `Headers` after a rewrite or a resend, otherwise the caller's own object. Read it with `new Headers(init.headers).get('Authorization')`.
- **Globals read:** `window.fetch`, `localStorage`, `document` (`visibilityState`, a listener), `window` (a `focus` listener), `Date.now`, `setInterval` / `clearInterval`, and in the wrapper `window.location.origin` (`new URL(raw, window.location.origin)`).
  - **Important:** the precedent harness replaces `window.location` with `{ reload }`, which has no `origin`. Then `describe()` throws, the wrapper treats the request as unreadable (sent unrecorded), the keeper is given `authorization = null`, and **neither the hold nor the guard acts**. Give the replacement an origin, `{ origin: 'http://localhost', reload }`, or spy on `reload` without replacing `window.location`.
- **MR-2 (guard off):** `loginKeeper.ts:198`, in `answer401(authorization)`. Replace `if (!authorization) return 'pass'` with `return 'pass'` (before `const carried`). Every 401 then passes through. I applied it as `M-S` and it turned my smoke case red.
- **MR-3 (same-person comparison widened):** `loginKeeper.ts:203`, `if (stored && person !== null && person === subjectOf(stored)) return { resend: … }`. Widen it by dropping `&& person !== null && person === subjectOf(stored)`, so any stored login is resent with.

## Differences from TASK-15114's pasted seams
None. One addition: `storedLoginToken()` in storedLogin.ts.

## Mutations
Patch method: the production change was committed first. Each mutation was applied by a script (scratchpad `mutate.mjs <id>`), the vitest file run with `VITEST_FS_MODULE_CACHE=false`, then `git checkout -- <file>`. `git status` was clean after each. Ids other than MR-1/4/5/6/7 are mutations I named (F-W6).

| Id | Change | Cases red | First failure |
|---|---|---|---|
| MR-1 | release resolves with `h.carried` (the login it was held for) | "after renewal it goes out with the new login"; "a failed renewal discards nothing" (its retry leg); the overlap case | `expected 'Bearer header.eyJ…' to be 'Bearer header.eyJ…'` |
| MR-4 | the keeper remembers the last stored login and keeps using it after "Log ud" | "after Log ud the hour passes…"; "after Log ud a held request fails…"; "held behind a failed renewal fails at the next check" | `expected [ { url: '/api/auth/login', …(3) } ] to have a length of +0 but got 1` |
| MR-5 | 30 s timer and both wake listeners removed | the 30 s case; the visibilitychange case; the focus case; "held behind a failed renewal fails at the next check" | `expected false to be true` (page not locked) |
| MR-6 | the failed branch also rejects the held requests | "a failed renewal discards nothing" | `expected true to be false` |
| MR-7 | pageSaves release does `holders = 0` (temporary patch in `src/lib/pageSaves.ts`, reverted, never committed) | the overlap case; "the hold frees only its own holder" | `expected false to be true` |
| M-1 (case 1) | ended login no longer counts (`left > 0 &&`) | the many cases that use an ended login (19), including "an ended login is held and the page locked" | `expected [ {url:'/api/skema/e1/save'…} ] to have a length of +0 but got 1` |
| M-2 (case 2) | margin 0 | "ending within 120 s is held"; the focus case | same |
| M-3 | margin 1 000 000 ms | "more than 120 s goes out at once" | `expected [] to have a length of 1 but got +0` |
| M-5 (case 5) | `lockPage()` removed from `startRenewal` | ended-login hold; within-120 s hold; typing blocked; 30 s / visibilitychange / focus | `expected false to be true` |
| M-10 (case 10) | hourly `run()` removed | "renewed as the same person every hour"; "a failed hourly renewal…" | `expected [] to have a length of 1 but got +0` |
| M-11 (case 11) | `lockPage()` removed from the failed branch | "a failed hourly renewal leaves the page locked" | `expected false to be true` |
| M-13 (case 13) | the "Log ud during the renewal" check removed | "after Log ud a held request fails…, no login stored again" | `expected false to be true` |
| M-13b | the check's `(held or failed) -> settle('gone')` removed | "held behind a failed renewal fails at the next check" | `expected false to be true` |
| M-14 | the same-person comparison on release removed | "a held request that carried another person's login fails" | `expected false to be true` |
| M-16 | `!authorization` removed from `hold` | "a request that carries no login is not held" | `expected [] to have a length of 1 but got +0` |
| M-18 | `stop()` no longer rejects held requests | "stop fails what is held" | `expected false to be true` |
| M-19 | `needsRenewal` always true | still-valid-not-held; check leaves a valid login alone; the hourly case; the smoke case | `expected [] to have a length of 1 but got +0` |
| M-focus | only the focus listener removed | the focus case | `expected false to be true` |
| M-S | `answer401` always passes (guard off) | the wiring smoke case | `expected [ …save… ] to have a length of 2 but got 1` |

- Case 8 ("after Log ud neither the 30-second check nor a wake sends anything") has no mutation of its own that turns it red: with nothing stored, no entry point reaches a login request, so MR-4 does not touch it (the remembered login is never reached by `needsRenewal` there). It pins that behaviour; I found no natural mutation for it.
- The first batch of runs showed cascades: a failing overlap case left its switch holder behind (the registry's count is module state). I fixed the test to release its holders when it fails and re-ran MR-1 and MR-7; the rows above for those two are the clean re-runs. The M-1 count of 19 is direct, not a cascade: 19 cases use an ended login.
- MR-2 and MR-3 are TASK-15115-T's.

## Measured
- Base (master per 15114's report): vitest 138 files / 1766 tests.
- Now: **139 files / 1788 tests, all green** (+1 file, +22 cases).
- `npx tsc --noEmit` 0, `npm run lint` 0, `npm run typecheck:e2e` 0, `npm run build` 0, `node scripts/check-build-boundary.mjs` 0 ("both builds clean").

## What the Orchestrator's documents need (O-6, QUAL-303)
In test mode only, the test panel (`frontend/src/testpanel/loginKeeper.ts`) keeps the login alive. It renews the login every hour as the same person; holds a request that would leave with an ended login (or one ending within 120 s) until a renewal succeeds, writing the new login into it; runs the same check every 30 s and on wake; and answers a 401 to a login the panel has since replaced by sending the request once more with the stored login (same person), or by failing it as a network error (another person, or none stored). The product (`api.ts`, `AuthContext`, `handle401`) is unchanged and QUAL-303 stays postponed. The limit is `shortcut(QUAL-303)` at `loginKeeper.ts:33`: it assumes the browser's and server's clocks agree within the 120 s margin plus the server's one minute.

## Brief contradictions
- None in the claims about the existing code. One practical point: the precedent `api.test.ts:21-26` harness (`window.location = { reload }`) leaves no `origin`, so it silently disables hold and guard in the wrapper (see Seams).

## Declared deviations
None. The hold applies only to requests that carry an `Authorization` header (contract item 10 proposal); I found no reason to hold the login request or the health reads.

## Not built / not checked
- No refresh token; no renewal across tabs (the tab lock gives one tab).
- A `Request` object with a body passed to `fetch` cannot be sent again (its body is consumed); the resend would fail as a network error. The app passes strings, so this is not reached today.
- While a renewal has failed, new near-end requests join the hold and no second login request is sent until "Prøv igen" is pressed; the 30 s check does not retry.
- Not tried in a real browser (TASK-15116, wave 3).
- I added one guard smoke case of my own ("wiring smoke: a replaced login's 401 …"); the real four are TASK-15115-T's.

## Found, not fixed
- Nothing outside the task.

## Shortcuts taken
- `frontend/src/testpanel/loginKeeper.ts:33`, `shortcut(QUAL-303)`: the login's end is judged by the browser's clock with a 120 s margin. Trigger: the login moves to Statens SSO. Severity estimate: low (test equipment).

## Gate results
- Gate 0: master merged (`b36c2882`).
- Gate 1: tsc, lint, typecheck:e2e, build and boundary script all exit 0.
- Gate 2: vitest 139 files / 1788 tests, 15114's tests unedited.
- Gate 3: mutations above, each reverted; `git status` clean.
- Gate 4: `git diff --stat 7bc274d0 HEAD -- . ':!frontend/src/testpanel'` prints nothing; the text module (`texts.ts`) is unchanged.
- Gate 5: `git grep "shortcut(QUAL-303)" -- frontend/src` gives `frontend/src/testpanel/loginKeeper.ts:33` only.
- Gate 6: GOLDEN-CHECK prints nothing.

## Fix-up 1 (Step 5a cycle 1)

Base `8c428584`. Commits: `d48366ba` (the change), `dc773794` (merge of local master, documents only), `a680c236` (an unused constant removed so tsc is clean). I could not find a Fable review file in `.claude/reviews/` (only the Codex files), so I worked from the Codex review and the Orchestrator's rulings, which summarise Fable's W-1, W-2, N-1..N-4 and N-7.

Files: `loginKeeper.ts` (state, reconcile, deadline, person checks), `requestRecord.ts` (the resend), `__tests__/loginKeeper.test.tsx` (5 new cases, 2 rebuilt/extended, a red-conditions table in the header), `__tests__/resendGuard.test.tsx` (new, 3 cases). `texts.ts` and `replacedLoginGuard.test.tsx` are untouched (`git diff 8c428584 HEAD` on both prints nothing); T's file stays green unedited.

### Items
1. **A resend's own 401 passes the verdict** (`requestRecord.ts`, one line after the resend): if `answer401` against the then-stored login is not `pass`, it throws the network error. No third request. Cases in `resendGuard.test.tsx`: through `apiClient` (B replaced by C before the resend's 401: status 0, no reload, C stored, two SAVE calls) and through the first calendar read (no login page, C stored, no reload, two calendar calls). Mutation **R1** (the line removed): both red. First failure `expected { ok: false, …(2) } to match object { ok: false, status: +0 }`.
2. **A resend passes the hold:** `const again = keeper.hold(authorization); if (again) authorization = await again`, then the rewritten header is sent. Case: the request leaves with A, a renewal stores an ended B, A's 401 arrives: a login request is sent, no second SAVE until it is answered, then SAVE goes out with D, never B. Mutation **R2** (the hold removed): red, `expected [ { …(3) }, { …(3) } ] to have a length of 1 but got 2`.
3. **A held request locks even when a renewal is in flight:** `startRenewal` takes `lockPage()` and shows the notice before the `inflight` check (`if (!inflight) run()`). Case "a held request that joins an hourly renewal locks the page and shows the notice" (the hourly renewal is made by `keeper.renewNow()`, which locks nothing). Mutation **M-3a** (the old order restored): red, `expected false to be true`.
4. **The keeper follows the stored login:** `bound` is the stored token a hold, a renewal or a failure belongs to (set by `begin()` when nothing is active; moved to the new token when a renewal stores one). `reconcile()` runs at every check and every hold (and the retry): if the state is active and the stored login is gone or a different token, `epoch` advances (the pending renewal's result is dropped), and the state settles as "gone": held requests rejected, holder released, notice and failed state cleared. Cases: (a) "a check that locked with nothing held releases the lock after Log ud while its renewal hangs" (also delivers the late answer: nothing stored); (b) Fable W-1's order, "a failed renewal, Log ud, a new login as the same person: the next check clears the state and sends nothing under the new login". Mutations: **M-4a** (reconcile disabled): (b) and the old "held behind a failed renewal" case red (`expected false to be true`); **M-4b** (only a missing login counts as gone): (b) red, `expected true to be false`. Note: with M-4a the (a) case stays green because the old no-held/no-failed branch is gone, so (a) is shown red by **MR-4** below and by **M-5** (it needs the lock).
5. **`stop()` invalidates pending renewal work:** `epoch` advances in `stop()`, and `login()` checks `stopped || mine !== epoch` before `storeLogin`. The stop case now delivers the pending answer and expects the old login still stored. Mutation **M-8** (that check removed): red, `expected 'header.eyJ…' to be 'header.eyJ…'`.
6. **A deadline on the renewal's login request:** `AbortController` plus `setTimeout(LOGIN_DEADLINE_MS = 15 000)` (not `AbortSignal.timeout`: fake timers cannot drive it); the request gets `signal`. The case advances 15 s and expects `RENEWAL_FAILED` with the retry, page locked. Mutation **M-6d** (no timer): red, `expected 'Fornyer login …' to be 'Login kunne ikke fornyes'`.
7. **The returned login's person:** `if (subjectOf(data.token) !== sub) return 'failed'` before storing; the hold's release requires `person !== null`. Case "a renewal answered with another person's login fails and stores nothing". Mutation **M-7** (the check removed): red, `expected 'header.eyJ…' to be 'header.eyJ…'` (the other person's login was stored). The non-null part on release is a defence I could not reach with a case: a held request is only held when the stored login decodes, and a stored answer's subject is checked, so `null === subject` cannot arise; mutation M-14 (the person comparison removed) pins the comparison itself.
8. **DV-1's "after Log ud" case rebuilt:** a keeper is created while an ended login is stored, then the login is cleared, then 60 s of ticks and a `visibilitychange` and `focus` run; nothing may be sent. **MR-4 rebuilt** honestly: the keeper keeps the last login it saw (`remembered()`, a module-level helper reset at keeper creation). My earlier MR-4 run of the first report was contaminated: its remembered login was module state that leaked across tests, and a first version of this run threw a `ReferenceError` (a module-level function used the helper). Rerun clean: red cases `after "Log ud" neither the 30-second check nor a wake sends anything`, `after "Log ud" the hour passes…` (it now lets the keeper see the login with one tick before clearing it), `after "Log ud" a held request fails…`, `…held behind a failed renewal fails at the next check`, and (a) of item 4. First failure `expected [ { url: '/api/auth/login', …(3) } ] to have a length of +0 but got 1`.
9. **Red conditions:** the header of `loginKeeper.test.tsx` carries a table of case -> mutation; each case of the new describe has its own "Kind N. Red conditions" line; `resendGuard.test.tsx` states them per case.

Re-run of the earlier mutations after the change (all still red with the expected cases): MR-1, MR-5, MR-6, MR-7, M-1, M-2, M-3, M-5, M-10, M-11, M-13 (now the "Log ud during the renewal" check inside `login()`), M-14, M-16, M-18, M-19, M-focus, M-S. M-13b of the first report is replaced by M-4a (the code it removed no longer exists). `git status` was clean after every run.

### Measured
- vitest **141 files / 1802 tests, all green** (this fix-up adds 1 file, resendGuard.test.tsx with 3 cases, and 5 new cases to loginKeeper.test.tsx (22 -> 27); the two rebuilt cases are not new; the whole-suite base was not re-measured before my change).
  - Exit codes, unpiped: `npx tsc --noEmit` 0, `npm run lint` 0, `npm run typecheck:e2e` 0, `npm run build` 0, `node scripts/check-build-boundary.mjs` 0.
- Scope: nothing outside `frontend/src/testpanel` changed by this fix-up; `texts.ts` unchanged; `shortcut(QUAL-303)` still only at `loginKeeper.ts:33`.

### Not built / not checked
- Recorded items 10-12 not built (as ruled).
- A hanging login request whose `fetch` ignores the abort signal would not be cut at the deadline; the real browser `fetch` honours it. Not checked in a real browser (TASK-15116).

## Fix-up 2 (Step 5a cycle 2)

Base `a680c236`. Commits: `4dc1d506` (merge of local master, documents only), `807efb0a` (the change). I read the Codex review and the rulings (r5a-15115-c2.md); Fable's c2 file was not in the worktree's `.claude/reviews/` so I relied on the ruling's summary of it.

Files: `loginKeeper.ts` (the renewal's answer), `__tests__/loginKeeper.test.tsx`, `__tests__/resendGuard.test.tsx`. `texts.ts` and `replacedLoginGuard.test.tsx` are unchanged (`git diff 8c428584 HEAD` on both prints nothing); T's six cases stay green. No mutation is committed; `git status` was clean after every run.

### Items
1. **A renewal's answer follows the exact stored token.** `login()` captures `renewing = storedLoginToken()` at its start and treats the answer as obsolete when `stopped`, when its epoch is no longer current, or when the stored login is any other token than `renewing` (a "Log ud" and a new login, even as the same person). The check runs before storing, and on the failure paths too (a non-2xx answer, a deadline or a network error after a swap is "gone", never a failed state on the new login's behalf). An obsolete answer is dropped and the keeper's own state settles as gone: held work rejected, holder released, the new login untouched.
   - Cases (a held first send; a held resend behind A's delayed 401 with ended B): clear storage, store fresh same-person C, deliver the renewal's success with no check, wake or request in between. Expect C still stored, the held request failed (`TypeError`), nothing sent under C, the page unlocked. For the resend, `appRequests()` stays at the one original send.
   - Mutation **M-9** (person-only comparison restored): both cases red, `expected 'header.eyJzdWIiOiJlbXAwMDEiLCJyb2xlIj…' to be 'header.eyJzdWIiOiJlbXAwMDEiLCJyb2xlIj…'` (D overwrote C).
   - Mutation **M-10e** (no epoch check: removed from the answer's test and from the settle in `run()`): red on the epoch case below, `expected true to be false`.
   - Mutation **M-4c** (the epoch bump removed from `reconcile`): red on the same epoch case. Because the token check already covers an answer for a cleared login, the epoch matters when a new state has started: new case "the answer of a renewal whose state was settled as gone does not touch the new state" (a check locks and renews, "Log ud", a wake reconciles, a new ended login is stored, a request is held and starts login request 2, then the OLD answer arrives and must not reject the new held request; request 2's answer then releases it with the new login).
2. **"Log ud while the renewal hangs" tests reconciliation.** After `localStorage.clear()` a `focus` wake fires inside the 15 s deadline; the case asserts at once the page is unlocked with no notice, then delivers the pending success and asserts nothing stored and one login request.
   - **M-4a** (reconcile disabled): red, `expected false to be true`.
   - Removing the epoch bump (M-4c) does not turn this base case red (the token check alone discards the answer there); it turns the epoch case above red, which is where the bump is the only protection. I am reporting that rather than claiming it for the base case.
3. **DV-1 "after Log ud" case:** the keeper reads the login first. A login with 200 s left is stored (valid and outside the margin), one check ticks, storage is cleared, 120 s of ticks run, then `visibilitychange` and `focus` fire; nothing may be sent and the page stays unlocked. Mutation **MR-4** (the keeper remembers the last login a check read): red on this case, `expected [ { url: '/api/auth/login', …(3) } ] to have a length of +0 but got 1`, with the hour, held-request, held-behind-failure and hang cases.
4. **The 30-second case's comment is true:** it asserts still running at 14 999 ms (one login request, `RENEWING`), failed at the deadline (`RENEWAL_FAILED`), and after three more 30 s checks still one login request with the page locked. Mutation **M-12** (a failed state no longer blocks a new renewal): red, `expected [ …(4) ] to have a length of 1 but got 4`. M-6d (no deadline) also turns it red.
5. **A resend that joins an already pending renewal** (`resendGuard.test.tsx`): the request leaves with A, a renewal stores ended B, `keeper.renewNow()` starts another, then A's 401 arrives; there is no third login request and the resend goes out with that renewal's result. Mutation **M-J** (the join removed: a second renewal starts): red, `expected [ …(3) ] to have a length of 2 but got 3`.

Header table in `loginKeeper.test.tsx` has entries for each new or changed case (M-12, MR-4, M-4a, M-4c / M-10e, M-9); the new cases carry their own "Kind N. Red conditions" line.

### Regression of the earlier mutations on the new code
All re-run and still red on the expected cases: MR-1, MR-5, MR-6, MR-7, M-1, M-2, M-3, M-5, M-6d, M-7, M-8, M-10, M-11, M-13 (the string changed with the code: now the `obsolete()` check after the answer), M-14, M-16, M-18, M-19, M-focus, M-S, M-3a, M-4a, M-4b, R1, R2.

### Measured
- vitest **141 files / 1806 tests, all green** (1802 before this fix-up; +4: the epoch case, two held-send cases, the resend that joins; the hang, DV-1 and 30 s cases were rebuilt in place).
- Exit codes, unpiped: `npx tsc --noEmit` 0, `npm run lint` 0, `npm run typecheck:e2e` 0, `npm run build` 0, `node scripts/check-build-boundary.mjs` 0.
- Nothing outside `frontend/src/testpanel` changed by this fix-up; `shortcut(QUAL-303)` still only at `loginKeeper.ts:33`.

### Not built / not checked
- Nothing in a real browser (TASK-15116).
