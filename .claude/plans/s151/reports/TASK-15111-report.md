TASK-15111-REPORT

First action: HEAD c4c5e016 (15111-T's tip), descends from LOCAL master 49a398c8 (verified with merge-base; local master has since moved to 9ee86760, documents only). Junction already present.
Commits on worktree-agent-aae2fe23d1f7aa71b: 53fd57f4 (the change) and a second commit (row-preference test).

## What changed
- frontend/src/lib/pageSaves.ts (new): the registry.
- frontend/src/pages/SkemaPage.tsx: SaveOutcome three-valued answer (outcomeOf, isNotFailed at the top; sendWorkTime, fireWorkTimeSave, fireCellGroup, fireCellSave, in-flight maps, flushBounded types); flushAllSaves (coordinated flush, after flushCellSave) and its registration (ref-forwarded effect, unregistered on unmount); `heldByRegistry` via useSyncExternalStore folded into editLocked (:566); persistRowPreferences returns early while isPageLocked().
- frontend/src/components/layout/Header.tsx (+ Header.module.css .noticeActions): Log ud -> flushAndLock; notice through Dialog (unchanged) "Ikke alt er gemt" with "Log ud alligevel" / "Bliv på siden"; onOpenChange(false) = stay; button disabled+aria-busy while waiting, a ref guards a double press in one tick; holder released on saved, alligevel, stay, unmount (also if unmounted while the flush was running).
- Tests (new): lib/__tests__/pageSaves.test.ts (7), components/layout/__tests__/Header.release.test.tsx (4; useAuth stubbed on purpose so Header stays mounted after logout), one case in pages/__tests__/SkemaPage.test.tsx (row-preference action refused while a holder holds).
- 15111-T's files untouched (git diff c4c5e016 HEAD on them: empty).

## Contract for TASK-15114 / 15115
- Module: frontend/src/lib/pageSaves.ts. Exports: `type SaveOutcome = 'saved'|'refused'|'failed'`, `worstOutcome(iterable)`, `lock(): () => void`, `flushAndLock(): Promise<{outcome: SaveOutcome; release: () => void}>`, `registerPageSaves(flush: () => Promise<SaveOutcome>): () => void` (returns unregister), `isPageLocked(): boolean`, `subscribePageSaves(listener): () => void` (for useSyncExternalStore).
- lock(): synchronous, no flush, one holder. flushAndLock(): takes a holder, runs the registered flush (none registered -> 'saved' at once; a flush that throws -> 'failed'); the lock stays until `release`.
- release: frees only its own holder, idempotent (second call does nothing). Count lives in the module; isPageLocked() = count > 0, whether or not a page is registered. No React context needed.
- A page registers by calling registerPageSaves in an effect; only SkemaPage does.

## Coordinated flush (what it does with unanswered saves)
At the call: clears both timers, captures both in-flight maps, takes pendingChangesRef and workTimeDirtyRef and fires both at once, awaits all under one SAVE_QUEUE_WAIT_MS race. At the deadline it releases the unanswered saves from the in-flight sets and names the first one's month in the "uvist" notice (reportUnanswered), as flushBounded does, and answers 'failed'. Nothing is aborted or replayed. It needs no "abandoned" flag since it fires nothing after the call.

## Censuses (true counts)
- `git grep flushCellSave|flushWorkTimeSave -- frontend/src`: 10 hits: SkemaPage.tsx :839 and :1084 (definitions, (a)), :1091 (comment), :1366-1367 (row-preference sequence), :1390 (its deps), :1516, :1518 (handleApprove), :1537 (deps): all (b) unchanged, they read refused as settled through isNotFailed; test comment SkemaPage.test.tsx:2754 (b). The two flush functions keep their signatures (boolean) and order.
- `git grep editLocked -- frontend/src`: 10 hits, all SkemaPage.tsx, same set as brief: :566 decl (a, now also holds registry), :881 work-time change guard (honours lock), :895 deps, :900 comment, :902 isReadOnly -> grid (honours), :1042 cell change guard (honours), :1078 deps, :1269 day-panel periods guard (honours), :1301 deps, :1711 ApprovalFooter locked (honours). Day-panel allocations reach handleCellChange (:1042 guard).
- Row-preference actions (manager modal, reachable on locked months): persistRowPreferences (withBusy) read no lock; now `if (isPageLocked()) return Promise.resolve()` before withBusy, so the action does nothing (no optimistic overlay, no flush, no PUT) while any holder holds. Modal buttons stay visible, clicks are silently ignored (not built: a disabled look / message).
- Other readers: RequireAuth.tsx:72-80 logout() unchanged (no wait needed); approval.spec.ts:305-308 presses "Log ud" with nothing pending (answers "saved" at once, no wait; browser, CI-pending); App.*Route tests green.

## MF-1 … MF-10 (patch method, VITEST_FS_MODULE_CACHE=false, tsc 0 each, `git diff` empty after each restore)
Run over Header.logoutWaits + pageSaves + Header.release tests.
- MF-1 `.then(worstOutcome..)` maps refused->saved in flushAllSaves: red "a save refused during the wait keeps the login...", "a work-time save refused while a cell save waits...": expected null to be 'header.eyJ…' (login removed).
- MF-2 waiting saves fired but not awaited: red "logout removes the login only after the page's saves have answered", "refused and corrected before the click..." (same assertion).
- MF-3 isNotFailed = (o)=>o==='saved': red "'send month' still proceeds after a refused save": expected [] to have a length of 1 but got +0.
- MF-4 module flag set on every refusal, flush returns 'refused' when saved but any refusal since mount: red "refused before the click and never corrected...", "refused and corrected before the click...": expected 'header.eyJ…' to be null. (First attempt set the flag in the wrong place and stayed green; redone, both red.)
- MF-5 fixed 1500 ms before logout on saved: red 5 cases: "logout removes the login only after...", "nothing pending: logs out at once, with no wait", "refused and corrected...", "refused...never corrected", and Header.release "after a completed logout...": expected 'header.eyJ…' to be null.
- MF-6 cell part awaited first, work-time saves read after: red "a work-time save refused while a cell save waits, the cell save then succeeding: the logout still stops": expected null to be 'header.eyJ…'.
- MF-7 each kind with its own 15 s deadline, both captured at the call: red "a cell save and a work-time save both unanswered: the notice shows at 15 seconds, not 30" and "closing the notice with Escape restores editing..." (it also waits for the notice).
- MF-8 onOpenChange only hides the notice (setPhase('idle')): red "closing the notice with Escape restores editing and keeps the login".
- MF-9 release does `holders = 0`: red pageSaves "two holders, one releases: still locked", "a release called twice frees once": expected false to be true.
- MF-10 Header does not release on saved: red Header.release "after a completed logout, a page that registers is unlocked": expected true to be false.
- Extra, named before running: MF-11 remove the isPageLocked() guard in persistRowPreferences: red "a row-preference action is refused while a holder holds the page lock": expected 1 to be +0 (green beforehand).
Not each registry case has its own mutation (the "nothing registered" and "registering while a holder holds" cases are pins on the module; "lock() then a page registers" and the Bliv/unmount Header cases not mutated).

## Measured
vitest: 129 files / 1704 tests, all green (15111-T's tip: 127 / 1692; +2 files, +12 tests: 7 + 4 + 1). The thirteen T cases green unedited. tsc --noEmit 0; npm run lint 0; typecheck:e2e 0; npm run build 0. GOLDEN-CHECK empty; diff vs c4c5e016 on T's files empty.

## For the Orchestrator's documents (O-4)
Registry: `lib/pageSaves.ts` is a module-level registry (no React context, so the test panel's separate React root reaches the same instance). The month grid registers a coordinated flush; callers take a per-holder lock with `lock()` (sync) or `flushAndLock()` (lock + flush, returns saved/refused/failed and a release). The page is locked while any holder holds; each release frees only its own holder, once; holders count even when no page is registered. Logout rule: "Log ud" calls flushAndLock, logs out at once on "saved", else keeps the login and shows "Ikke alt er gemt" with "Log ud alligevel" / "Bliv på siden" (Escape, ✕ and the overlay = stay); the header releases its holder on every path. QUAL-302 is fixed in code (the CI browser test is CI-pending).

## Brief contradictions
- Ledger "the day panel :1645" and "busyCount :547-551": as the planner already noted; confirmed. Current line numbers differ (file grew) but classification identical.
- Brief says outcome of a dropped (not-on-screen) refused save: unspecified; I map it the same way (refused), only failed != failed.
- None in 15111-T's tests.

## Declared deviations
None. Hints deviated from: none besides naming (kept the hinted names).

## Not built / not checked
- CI browser test (logout-waits.spec.ts): CI-pending (CI-R1/CI-W1); approval.spec.ts "Log ud" press: CI-pending.
- No message/disabled look on the row-preference modal while locked; no other tabs.
- Header "waiting" state is only disabled + aria-busy (label unchanged "Log ud").
- Not verified in a real browser: focus on the notice (Radix Dialog default).
- Header.module.css line endings normalised to CRLF (file was mixed after my append).

## Found, not fixed
- A flush that fails leaves failed saves re-queued in pendingChangesRef/workTimeDirtyRef with no timer; "Bliv på siden" therefore only retries when the person next types (same as send month today). SkemaPage.tsx fireCellGroup failed branch (~:1000).

## Shortcuts taken
None.

## Gate results
All items 1-6 as above; commit on branch, not merged, nothing pushed. Report written to the main checkout path.
