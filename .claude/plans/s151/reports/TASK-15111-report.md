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

## Fix-up 1 (Step 5a cycle 1)

Commits on top of 9547c0a6 (its e2e docstring commit kept): 1a0ead06, 59f76844, ad91e4e2. Not touched: api.ts, AuthContext.tsx, Dialog.tsx, Header.logoutWaits.test.tsx, e2e/ (git diff 9547c0a6..HEAD on them: empty).

**Item 1 (BLOCKER).** SkemaPage.tsx: new `unsettledSavesRef` (Map<save promise, MonthEnv>), set where a cell or work-time save is added to its in-flight map and deleted only in that save's own `finally` (its answer). The timeouts (flushBounded and flushAllSaves' deadline branch) still delete from the two in-flight maps ("stop waiting"), never from the record. `flushAllSaves` now builds its captured set from the record, so a second "Log ud" waits again (another 15 s) and shows the notice again; route B (timed-out "Godkend måned", then "Log ud") is covered because flushBounded's release does not touch the record. The single flushes are unchanged (send month does not re-wait on a hung save, as before).
New cases in my own file `components/layout/__tests__/Header.logoutHung.test.tsx` (the T harness exports nothing, so it is copied there; 15111-T's file untouched): "timeout -> Bliv på siden -> Log ud: the login is kept and the notice comes again", "a Godkend måned timeout, then Log ud: the login is kept and the notice comes". Red first on 9547c0a6 logic (SkemaPage reverted, the rest kept): both `AssertionError: expected null to be 'header.eyJ…'` (login already gone right after the second click). Green with the fix.
Mutations: MF-12 (record cleared in flushAllSaves' timeout branch): red route A case, `expected null to be 'header.eyJ…'` (route B stays green). MF-13 (record cleared in flushBounded's release): red route B case, same assertion (route A green). Each restored, diff empty.

**Item 2.** pageSaves.test.ts docstring now says "the first two cases go red".

**Item 3.** The button reads "Logger ud…" while waiting (disabled, aria-busy). Test: Header.release "unmounting during the wait..." finds `button 'Logger ud…'` and expects it disabled.

**Item 4.** First focus: "Bliv på siden" is now first in the dialog (autoFocus on it; Dialog.tsx untouched), "Log ud alligevel" second. Case "the notice takes its first focus on 'Bliv på siden'". MF-14 (buttons swapped, no autoFocus): red, that case. (Removing only `autoFocus` stays green: Radix focuses the first control, which is Bliv; the DOM order is what is pinned.)

**Item 5.** Vacuous `expect(dialog).toBeDefined()` replaced by waiting for the notice to close and `logout` not called. New case: header unmounting during the wait releases the holder when the flush answers (flush answers 'failed', the path that would leak); MF-15 (the `unmountedRef` branch removed): red `expected true to be false` (isPageLocked). `release()` now runs before `logout()` in both places. MF-2 was run as "waiting saves fired but not awaited", a deviation from the plan's "fires none of the waiting ones"; the same case (and one more) went red.

**Item 6 (evidence).** MF-16: `heldByRegistry` removed from editLocked (kept referenced so tsc is clean): red, 15111-T's "typing during the wait changes nothing; 'Bliv på siden' restores editing": `AssertionError: expected [ { index: 2, body: …} ] to have a length of +0 but got 1` (the later `sentHours` assertion; the 9 is sent). So the case is not vacuous for this mutation; nothing to strengthen.

**Item 7 (evidence).** MF-17: only `runPrefsSequence` stops on a refusal (flag around its two flushes, isNotFailed strict while set), over SkemaPage.test.tsx: red, 2 existing pins: "R4 flush contract: a 422-reverted delta counts RESOLVED — a following preference PUT PROCEEDS" and "B2: a work-time 422 counts RESOLVED — a following preference PUT is NOT silently aborted" (`expected [] to have a length of 1 but got +0`). Pins exist already; none added (the review said it found none; they exist).

**Item 8 (probe, NOT fixed): RED.** Probe case (scratch file, not committed): "Godkend måned" pressed while a save is held, "Log ud" pressed, the save answers; the `Authorization` header on `/api/approval/send` is `null` (`expected [ null ] to deeply equal [ 'Bearer header.eyJ…' ]`). Control (same case without the "Log ud" click): Bearer token, green. So an approval started before "Log ud" and still in its flush stage goes out without the login, as Fable suspected; it predates this change. For the Orchestrator's next ruling (a QUAL row candidate); the probe file was removed so the branch stays green.

**Item 9.** Not built, as ruled.

**Measured:** vitest 130 files / 1708 tests, all green (was 129 / 1704: +1 file, +4 tests: 2 BLOCKER cases, 2 in Header.release; the row-preference/other counts unchanged). tsc --noEmit 0; npm run lint 0; typecheck:e2e 0; npm run build 0.

## Fix-up 2 (item 8 fixed)

Commits: c745c348, then a lint follow-up (see `git log`). Untouched: api.ts, AuthContext.tsx, Dialog.tsx, Header.logoutWaits.test.tsx, e2e/.

**What changed**
- SkemaPage.tsx: `actionsRef` + `trackAction(work)` register a page action from its start to its own end; "Godkend måned" (`handleApprove`) and the row-preference change (`persistRowPreferences`, whole `runPrefsSequence`: flush, PUT, refetch) run through it. `flushAllSaves` adds the tracked actions to its answers, so they share the SAME single 15 s deadline; an action stays tracked until it ends (like the unsettled-saves record, a timeout does not forget it). Folding: the action's result is an outcome: approve = flushes failed -> failed, else the request's answer; prefs = flush failed -> failed, PUT 422 with offender list -> refused, other PUT failure -> failed, success -> saved. `handleApprove` also returns at once while a holder holds (item 2; the footer button was already disabled by `editLocked`); row-preference changes were already refused (fix-up of the first round).
- **Declared deviation (file outside the authorized list): `hooks/useSkema.ts`.** `employeeApprove` and `submitAndApprove` returned nothing, so the page could not tell a 500 from success (test (b) needs it). They now return `ApprovalAnswer = 'ok' | 'rejected' | 'failed'` (422 validation = rejected); behaviour otherwise unchanged. Their callers ignore the value except `handleApprove`. The two page tests that stub useSkema (`employeeApprove: () => {}`) never press approve. If you disagree with touching the hook, the alternative is reading `actionError` through a ref (fragile); say so and I will redo it.
- Prefs through the refetch, not only the PUT: "Log ud" waits for the sequence's last answer (the refetch), so no stray GET leaves after logout.

**Tests** (Header.logoutHung.test.tsx, three added; 15111-T's file untouched): (a) "Godkend måned" pressed while a save is held, then "Log ud": the login is kept until the approval has answered and `/api/approval/send` carries the Bearer token, then logout at once; (b) the same with the approval answering 500: login kept, notice shown; (c) a row-preference PUT under way at the click carries the login, logout after its answer.
Red first on ad91e4e2's production code (hooks and pages reverted): all three `AssertionError: expected [ null ] to deeply equal [ Array(1) ]` (the request left with no Authorization). Green with the fix.
Mutations (VITEST_FS_MODULE_CACHE=false, each restored, diff empty):
- MF-18 "Godkend måned" not registered with the flush: red (a) and (b), `expected [ null ] to deeply equal [ Array(1) ]`.
- MF-19 the approval's own result ignored (always saved): red (b), `expected null to be 'header.eyJ…'` (logged out despite the 500).
- MF-20 the row-preference action not registered: red (c), `expected [ null ] to deeply equal [ Array(1) ]`.

**Measured:** vitest 130 files / 1711 tests, all green (was 1708; +3). Existing pins unedited and green. tsc --noEmit 0; npm run lint 0 (first run was 1: `as const` in useSkema.ts is banned by the typed-slice rule; replaced by a typed return); npm run typecheck:e2e 0; npm run build 0.

## Fix-up 3 (Step 5a cycle 2)

Commit: 26413808. Untouched: api.ts, AuthContext.tsx, Dialog.tsx, Header.logoutWaits.test.tsx, e2e/.

**1. WARNING (what the notice says).**
- `lib/pageSaves.ts`: new `SaveKind = 'save' | 'approve' | 'preferences'` and `SaveReport {outcome, kinds}`. A registered flush may answer a bare outcome (reads as kind `save` when not saved) or a report; `flushAndLock()` now also returns `kinds` (outcome and release unchanged, so 15114/15115 are unaffected).
- `SkemaPage.tsx`: `trackAction(kind, work)` records each action's kind; `flushAllSaves` answers a `SaveReport`: it keeps every entry's outcome (a save, or an action with its kind), no answer at the deadline = failed, `kinds` = the distinct kinds that did not settle as saved. Timeout branch: `reportUnanswered` ("uvist") only when a save is actually hung; a hung approval gets its own page alert (kind `approve`, uncertain). A hung row-preference change has no page alert (the notice covers it; the modal has its own error state) - not built.
- `Header.tsx`: the notice description is the applicable lines, saves first, joined: save "Nogle af dine seneste registreringer blev ikke gemt. Hvis du logger ud nu, kan de gå tabt."; approve "Din måned er måske ikke sendt til godkendelse. Hvis du logger ud nu, kan afsendelsen gå tabt."; preferences "Din ændring af rækkerne blev ikke gemt. Hvis du logger ud nu, kan den gå tabt." Buttons unchanged.
- Tests (Header.logoutHung.test.tsx): case (b) now expects the approval line and not the save line; new: a refused row-preference change (PUT 422 `row_preferences_invalid`) shows the row line only; a save AND the approval both failing shows both lines, saves first.
- Mutations (VITEST_FS_MODULE_CACHE=false, restored): MF-21 notice always shows the save line (kinds ignored): red 4 cases, e.g. `expected 'Ikke alt er gemtNogle af dine seneste…' to contain 'Din måned er måske ikke sendt til god…'` (tsc 2 only for an unused constant, the red is an assertion). MF-22 a row-preference outcome reported as the save kind: red the row-change case. MF-23 notice shows only the first kind: red the both-lines case, same `to contain 'Din måned…'`.

**2. Action past 15 s.** Added case "an approval that is never answered: at 15 seconds the notice shows (the approval line) and the login is kept". Ran the mutation "await the actions outside the deadline race" (MF-24) first over the previous test file (c7bffd9b's, 5 cases): GREEN (5/5), so the case was needed. Over the new file: red, the new case and the (c) case.

**3. Stray GET.** Mutation "return saved before await refetch()" (MF-25) over the previous file: GREEN. Asserting the month GET's Authorization would not catch it (a `void refetch()` still leaves with the login), so case (c) now holds the post-PUT month GET: it asserts the GET carries the login and that the login is still stored until that GET answers, then logout. MF-25 over the new file: red, `expected null to be 'header.eyJ…'` (logged out before the refetch answered).

**4.** The flush's docstring now says it waits for every unsettled save (both kinds, the record that keeps a timed-out save), the tracked actions, one deadline, and that a released save stays in the record.

**5.** Case (c) carries a comment that the click through the open manager (`hidden: true`) takes the same code path as the reachable order (remove a row, close the manager, "Log ud"); MF-19 is named in the file header.

**Measured:** vitest 130 files / 1714 tests, all green (was 1711; +3 cases; case (b) rewritten, the old (c) replaced by the extended one). tsc --noEmit 0; npm run lint 0; npm run typecheck:e2e 0; npm run build 0.
