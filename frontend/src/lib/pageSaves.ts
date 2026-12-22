// The open page's saves, reachable from outside its React tree (QUAL-302, PC-4, PC-5).
//
// The month grid holds a typed value on a one-second timer, so anything that leaves the page
// ("Log ud", later the test panel's switch and login renewal) must first lock typing, send what is
// waiting and learn how it went. The grid registers its coordinated flush here; callers use
// `lock()` or `flushAndLock()`. Plain module state, no React context: a second React root outside
// the app's providers reaches the same instance.
//
// THE LOCK IS COUNTED PER HOLDER. Several callers can hold it at once; the page is locked while
// any holder holds and unlocks only when the last one has released. A release frees only its own
// holder, and calling it twice frees it once. A holder counts whether or not a page is registered
// (the count outlives a logout, because logout does not reload), so a page that registers while a
// holder holds starts locked.

import { storedLoginSubject } from './api'

/** How one save, or a whole set of saves, ended. `refused` is the server's 422 (the page has put
    the stored value back); `failed` is every other failure or no answer in time. Worst wins:
    failed > refused > saved. */
export type SaveOutcome = 'saved' | 'refused' | 'failed'

/** What did not settle as saved: waiting saves, the page's "send month", a row-preference change. */
export type SaveKind = 'save' | 'approve' | 'preferences' | 'agreement'

/** A flush's full answer: the worst outcome and the kinds that did not settle (none when saved).
    A flush may also answer a bare outcome; that reads as the `save` kind when not saved. */
export interface SaveReport {
  outcome: SaveOutcome
  kinds: SaveKind[]
}

const rank: Record<SaveOutcome, number> = { saved: 0, refused: 1, failed: 2 }

/** The worst of some outcomes; `saved` for none. */
export function worstOutcome(outcomes: Iterable<SaveOutcome>): SaveOutcome {
  let worst: SaveOutcome = 'saved'
  for (const o of outcomes) if (rank[o] > rank[worst]) worst = o
  return worst
}

type Flush = () => Promise<SaveOutcome | SaveReport>

let registeredFlush: Flush | null = null
let holders = 0
const listeners = new Set<() => void>()

/** Every save asked for and not yet answered, whichever page asked: the page may be gone while its
    save still waits behind another (QUAL-337). */
const unsettled = new Set<Promise<SaveOutcome>>()
/** Goes up at every "Log ud": a save typed before it is not sent after it. */
let loginEpoch = 0

/** The one limit on a flush and on the saves it waits for. */
export const FLUSH_DEADLINE_MS = 15_000

/** The login something was typed under. */
export interface LoginTag {
  person: string | null
  epoch: number
}

export function currentLogin(): LoginTag {
  return { person: storedLoginSubject(), epoch: loginEpoch }
}

/** False once that login is gone or replaced; the same person's renewed token still holds. */
export function loginHolds(tag: LoginTag): boolean {
  return tag.epoch === loginEpoch && tag.person === storedLoginSubject()
}

/** The person logged out: what still waits is never sent, and is no longer waited for. */
export function endLogin(): void {
  loginEpoch += 1
  unsettled.clear()
}

// shortcut(pending): a save that fails after its page has gone, and before "Log ud" is pressed, is
// reported to nobody and not retried; upgrade when save failures get a shell-wide notice.
export function trackSave(save: Promise<SaveOutcome>): void {
  unsettled.add(save)
  const forget = () => { unsettled.delete(save) }
  save.then(forget, forget)
}

/** The worst outcome of the saves now unsettled; one still unanswered at the deadline is failed. */
function settleUnsettled(): Promise<SaveOutcome> {
  const saves = [...unsettled]
  if (saves.length === 0) return Promise.resolve('saved')
  return new Promise((resolve) => {
    const timer = setTimeout(() => resolve('failed'), FLUSH_DEADLINE_MS)
    void Promise.all(saves.map((s) => s.catch((): SaveOutcome => 'failed'))).then((outcomes) => {
      clearTimeout(timer)
      resolve(worstOutcome(outcomes))
    })
  })
}

function emit() {
  for (const l of [...listeners]) l()
}

/** For `useSyncExternalStore`. */
export function subscribePageSaves(listener: () => void): () => void {
  listeners.add(listener)
  return () => { listeners.delete(listener) }
}

/** True while any holder holds the lock (registered page or not). */
export function isPageLocked(): boolean {
  return holders > 0
}

/** A page with delayed saves registers its coordinated flush. Returns the unregister function,
    which removes only this registration. */
export function registerPageSaves(flush: Flush): () => void {
  registeredFlush = flush
  return () => {
    if (registeredFlush === flush) registeredFlush = null
  }
}

function take(): () => void {
  holders += 1
  emit()
  let released = false
  return () => {
    if (released) return
    released = true
    holders -= 1
    emit()
  }
}

/** Takes one holder's lock; synchronous, sends nothing. Returns that holder's own release. */
export function lock(): () => void {
  return take()
}

/** Takes one holder's lock, then runs the page's coordinated flush and waits, under the same
    deadline, for every save still unsettled, also one whose page has gone. With neither the answer
    is `saved` at once; the holder still counts until `release` is called. */
export async function flushAndLock(): Promise<{ outcome: SaveOutcome; kinds: SaveKind[]; release: () => void }> {
  const release = take()
  const earlier = settleUnsettled()
  const page = runFlush(registeredFlush)
  const [waited, report] = await Promise.all([earlier, page])
  const kinds = waited === 'saved' || report.kinds.includes('save') ? report.kinds : ['save' as const, ...report.kinds]
  return { outcome: worstOutcome([waited, report.outcome]), kinds, release }
}

async function runFlush(flush: Flush | null): Promise<SaveReport> {
  if (!flush) return { outcome: 'saved', kinds: [] }
  try {
    const answer = await flush()
    if (typeof answer !== 'string') return answer
    return { outcome: answer, kinds: answer === 'saved' ? [] : ['save'] }
  } catch {
    return { outcome: 'failed', kinds: ['save'] }
  }
}
