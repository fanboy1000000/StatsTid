# PAT-034 — A page lock counted per holder, with a lock-only entry, when several parties lock one page

| Field | Value |
|-------|-------|
| **ID** | PAT-034 |
| **Category** | pattern |
| **Status** | approved |
| **Sprint** | S151 |
| **Domains** | Frontend |
| **Tags** | page-lock, holders, release, flush, logout, testpanel, renewal, concurrency, idempotent-release |

## In plain words
Several things may need to stop a person typing on the month page at once:
- "Log ud", while it waits for the last saves;
- the test panel's person switch;
- the panel's login renewal, while a request waits for a fresh login.

If the lock were a simple on/off switch, the first of them to finish would unlock the page while another still needed
it locked. So the page counts **holders**: each party takes its own hold and releases only that hold, and the page
unlocks when the last hold is gone.

## Context
- **The registry:** `frontend/src/lib/pageSaves.ts` (S151, QUAL-302).
  - `holders` (`:42`) is a count, not a flag, and `isPageLocked()` (`:56-57`) is `holders > 0`.
  - The registry is plain module state, not React context, because the panel runs in a second React root outside the
    app.
- **The parties:**
  - "Log ud" (`frontend/src/components/layout/Header.tsx:48`) and the person switch (`frontend/src/testpanel/switcher.ts:168`)
    call `flushAndLock()`. They need the page's waiting saves sent first, then the page held.
  - The login keeper's hold (`frontend/src/testpanel/loginKeeper.ts:105`, comment `:5-9`) calls `lock()` only. It
    must not flush: a flush would wait for the page's saves, and one of them is the very request being held for a
    fresh login. Flushing there would deadlock or send with an ended login.
- **What review found** (the 15115 stack, Step 5a cycle 1): a hold that joined an hourly renewal already under way
  returned before taking its holder, so typing stayed open while requests were held. The fix takes the holder first and
  deduplicates the renewal afterwards.

## The pattern
1. **Count holders.** The page is locked while `holders > 0`. A party never sets the lock to "off"; it releases its own
   hold.
2. **Each take returns its own release.** `lock()` (`:82`) and `flushAndLock()` (`:88`) both return a `release`.
   - The release is idempotent: a `released` flag (`:72-76`) makes a second call do nothing. A holder released twice
     never frees someone else's hold.
3. **Two entries:**
   - `flushAndLock()` sends what the page is waiting to save, reports `{ outcome, kinds, release }`, and holds.
   - `lock()` holds synchronously and sends nothing.

   A party that must not cause sends uses the lock-only entry.
4. **Take the hold before any early return.** If the party may join work already under way (a renewal in flight), it
   takes its holder first, then checks for the shared work.
5. **Release on every path:** success, failure, "gone" (the login was replaced or removed) and `stop()`.

## Agent Guidance
- **A new party that locks the page:** take your own holder with the entry that matches whether you may cause sends.
  Keep the release you were given and call it on every exit path. Never assume you are the only holder.
- **Tests:**
  - after each case, assert `isPageLocked()` is `false` (as `frontend/src/testpanel/__tests__/loginKeeper.test.tsx:111`
    does), so a leaked holder fails the suite;
  - add a direct unit case for the registry when you change it (`frontend/src/lib/__tests__/pageSaves.test.ts`).
- **Do not turn the count into a flag,** and do not add an "unlock all". If the page must be freed on logout, each
  party settles its own state and releases its own hold.

## Rationale
A shared lock with one owner per hold is the smallest design that stays correct when several independent features
lock the same page. A boolean would make the outcome depend on which feature finishes first. The lock-only entry exists
because "hold the page" and "send the page's saves" are different needs, and coupling them caused a deadlock risk.
The trade-off: every party must manage its own release, and a test must check that none leaks.
