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

/** Which month a save of hours writes, under which login, and what in it: the hours cells
    (`${rowKey}:${date}`) and the days whose clock times it writes. */
export interface SaveTarget {
  login: LoginTag
  year: number
  month: number
  cells: string[]
  days: string[]
}

/** Every save (and "send month") asked for and not yet answered, whichever page asked: the page may
    be gone while its save still waits behind another (QUAL-337). */
const unsettled = new Map<Promise<SaveOutcome>, { kind: SaveKind; target?: SaveTarget }>()
/** What did not get through after its page was gone and has not yet been named to the person. */
const lost = new Set<SaveKind>()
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

/** False with no login, or once that login is gone or replaced; the same person's renewed token
    still holds. */
export function loginHolds(tag: LoginTag): boolean {
  return tag.person !== null && tag.epoch === loginEpoch && tag.person === storedLoginSubject()
}

/** The person logged out: what still waits is never sent, and is no longer waited for. */
export function endLogin(): void {
  loginEpoch += 1
  unsettled.clear()
  lost.clear()
}

/** Counts a page's save until it is answered. One that does not end as saved after its page is gone
    (`pageGone`) has nobody to tell the person, so it is kept here and named at "Log ud". */
export function trackSave(save: Promise<SaveOutcome>, kind: SaveKind, pageGone: () => boolean, target?: SaveTarget): void {
  const epoch = loginEpoch
  unsettled.set(save, { kind, target })
  const settle = (outcome: SaveOutcome) => {
    unsettled.delete(save)
    if (outcome !== 'saved' && epoch === loginEpoch && pageGone()) lost.add(kind)
  }
  save.then(settle, () => settle('failed'))
}

/** The unanswered saves of a month made under the login that holds now, also by a page since gone:
    a page that reads the month must not take what it reads for settled while one is out. */
export function unansweredSaves(year: number, month: number): (SaveTarget & { save: Promise<SaveOutcome> })[] {
  return [...unsettled].flatMap(([save, { target }]) =>
    target && target.year === year && target.month === month && loginHolds(target.login) ? [{ ...target, save }] : [])
}

/** Every unanswered save of hours under the login that holds now, of any month: what a new page
    finds still out from an earlier one. */
export function allUnansweredSaves(): Promise<SaveOutcome>[] {
  return [...unsettled].flatMap(([save, { target }]) => (target && loginHolds(target.login) ? [save] : []))
}

/** How the saves now unsettled end; one still unanswered at the deadline is failed. */
async function settleUnsettled(): Promise<SaveReport> {
  const saves = [...unsettled]
  if (saves.length === 0) return { outcome: 'saved', kinds: [] }
  const outcomes: (SaveOutcome | undefined)[] = []
  let timer: ReturnType<typeof setTimeout> | undefined
  await Promise.race([
    Promise.all(saves.map(([save], i) => save.then((o) => { outcomes[i] = o }, () => { outcomes[i] = 'failed' }))),
    new Promise<void>((resolve) => { timer = setTimeout(resolve, FLUSH_DEADLINE_MS) }),
  ])
  clearTimeout(timer)
  const final = saves.map(([, { kind }], i) => ({ kind, outcome: outcomes[i] ?? ('failed' as SaveOutcome) }))
  return {
    outcome: worstOutcome(final.map((f) => f.outcome)),
    kinds: final.filter((f) => f.outcome !== 'saved').map((f) => f.kind),
  }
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

/** Takes one holder's lock at once and hands out its release at once, so that it can be given up
    while the answer is still waited for. `answer` is the page's coordinated flush together with,
    under the same deadline, every save still unsettled, also one whose page has gone, and the failures
    of gone pages; the caller calls `shown` once it has told the person about them. With neither
    it is `saved`. The holder counts until `release` is called. */
export function flushAndLock(): { release: () => void; answer: Promise<SaveReport>; shown: () => void } {
  const release = take()
  const earlier = settleUnsettled()
  const page = runFlush(registeredFlush)
  let gone: SaveKind[] = []
  const answer = Promise.all([earlier, page]).then(([waited, report]): SaveReport => {
    gone = [...lost]
    return {
      outcome: worstOutcome([waited.outcome, report.outcome, gone.length > 0 ? 'failed' : 'saved']),
      kinds: [...new Set([...report.kinds, ...waited.kinds, ...gone])],
    }
  })
  // Only what has been put in front of the person is forgotten.
  const shown = () => { for (const kind of gone) lost.delete(kind) }
  return { release, answer, shown }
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
