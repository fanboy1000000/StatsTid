// The switch (point 5): lock typing and let the page send what is waiting, wait until nothing is
// open, then leave the app for the blank page that logs in as the new person.
//
//   1. `flushAndLock()` first: the product's own flush, the same as "Log ud". Its holder is taken at
//      the call, so typing is locked from the click.
//   2. The quiet time: 1.5 s since the click and 1.5 s with no write open. Reads do not count.
//   3. Any stop condition ends the wait at once, quiet time or not: the flush answered anything but
//      `saved`, or a write since the app loaded was refused, failed, or is unanswered 15 s after it
//      left. The tester then chooses "Skift alligevel" (`proceed`) or stays (`stay`, which releases
//      this switch's holder so editing returns).
//   4. Leave the app completely for the blank page.
import { flushAndLock } from '../lib/pageSaves'
import { BLANK_PAGE_PATH } from './texts'
import type { RequestEntry, RequestRecorder } from './requestRecord'

export const QUIET_MS = 1500
export const UNANSWERED_MS = 15000
/** Where the panel remembers the employee a "Skift til min leder" came from. */
export const CAME_FROM_KEY = 'statstid_testpanel_came_from'

export type StopReason = 'flush' | 'write'

export type SwitchState =
  | { phase: 'idle' }
  | { phase: 'waiting'; target: string }
  /** `flushPending`: the product flush has not answered yet (and its 15 s have not passed), so
      "Skift alligevel" must not cut off what it is still sending. */
  | { phase: 'stopped'; target: string; reason: StopReason; flushPending: boolean }

export interface Switcher {
  getState(): SwitchState
  subscribe(listener: () => void): () => void
  /** Starts a switch to `target`. `cameFrom` is the employee to return to, or null to forget it. */
  start(target: string, cameFrom: string | null): void
  /** "Skift alligevel": leaves now. */
  proceed(): void
  /** Stays on the page: releases the switch's holder. */
  stay(): void
}

export function switchUrl(target: string, month: { year: number; month: number } | null): string {
  const params = new URLSearchParams({ user: target })
  if (month) {
    params.set('year', String(month.year))
    params.set('month', String(month.month))
  }
  return `${BLANK_PAGE_PATH}?${params.toString()}`
}

export function readCameFrom(): string | null {
  return sessionStorage.getItem(CAME_FROM_KEY)
}

export function createSwitcher(
  recorder: RequestRecorder,
  navigate: (url: string) => void = url => window.location.assign(url),
): Switcher {
  let state: SwitchState = { phase: 'idle' }
  const listeners = new Set<() => void>()
  // Everything one switch attempt owns, so a late flush answer belongs to its own attempt: a
  // cancelled attempt has already released its own holder, and its answer is ignored.
  interface Attempt {
    target: string
    clickAt: number
    cameFrom: string | null
    flush: 'pending' | 'saved' | 'refused' | 'failed'
    flushDeadlinePassed: boolean
    cancelled: boolean
    release: (() => void) | null
    timer: ReturnType<typeof setTimeout> | null
    deadline: ReturnType<typeof setTimeout> | null
    unsubscribe: (() => void) | null
  }
  let attempt: Attempt | null = null

  const set = (next: SwitchState) => {
    state = next
    for (const l of [...listeners]) l()
  }

  const stopWatching = (a: Attempt) => {
    if (a.timer) clearTimeout(a.timer)
    if (a.deadline) clearTimeout(a.deadline)
    a.timer = null
    a.deadline = null
    a.unsubscribe?.()
    a.unsubscribe = null
  }

  const flushPending = (a: Attempt) => a.flush === 'pending' && !a.flushDeadlinePassed

  const leave = (a: Attempt) => {
    stopWatching(a)
    if (a.cameFrom) sessionStorage.setItem(CAME_FROM_KEY, a.cameFrom)
    else sessionStorage.removeItem(CAME_FROM_KEY)
    navigate(switchUrl(a.target, recorder.month()))
  }

  const stop = (a: Attempt, reason: StopReason) => {
    if (a.timer) clearTimeout(a.timer)
    a.timer = null
    a.unsubscribe?.()
    a.unsubscribe = null
    set({ phase: 'stopped', target: a.target, reason, flushPending: flushPending(a) })
  }

  const isBad = (e: RequestEntry, now: number) =>
    e.isWrite && (e.outcome === 'failed' || (e.outcome === 'open' && now - e.sentAt >= UNANSWERED_MS))

  const evaluate = (a: Attempt) => {
    if (a !== attempt || state.phase !== 'waiting') return
    const now = Date.now()
    const writes = recorder.entries().filter(e => e.isWrite)
    // A stop condition ends the wait at once; it is checked before the quiet time.
    if (a.flush !== 'pending' && a.flush !== 'saved') return stop(a, 'flush')
    if (writes.some(e => isBad(e, now))) return stop(a, 'write')

    const open = writes.filter(e => e.outcome === 'open')
    let next = Infinity
    for (const e of open) next = Math.min(next, e.sentAt + UNANSWERED_MS)
    // The switch leaves only when the product flush has answered `saved`.
    if (a.flush === 'saved' && open.length === 0) {
      const lastEnd = writes.reduce((t, e) => Math.max(t, e.endedAt ?? 0), 0)
      const quietAt = Math.max(a.clickAt + QUIET_MS, lastEnd + QUIET_MS)
      if (now >= quietAt) return leave(a)
      next = Math.min(next, quietAt)
    }
    if (a.timer) clearTimeout(a.timer)
    a.timer = next === Infinity ? null : setTimeout(() => evaluate(a), Math.max(next - now, 0))
  }

  // Re-publishes the stopped state when what "Skift alligevel" waits for has changed.
  const refreshStopped = (a: Attempt) => {
    if (a === attempt && state.phase === 'stopped' && state.flushPending !== flushPending(a)) {
      set({ ...state, flushPending: flushPending(a) })
    }
  }

  return {
    getState: () => state,
    subscribe(listener) {
      listeners.add(listener)
      return () => { listeners.delete(listener) }
    },
    start(target, from) {
      if (state.phase !== 'idle') return
      const a: Attempt = {
        target,
        clickAt: Date.now(),
        cameFrom: from,
        flush: 'pending',
        flushDeadlinePassed: false,
        cancelled: false,
        release: null,
        timer: null,
        deadline: null,
        unsubscribe: null,
      }
      attempt = a
      set({ phase: 'waiting', target })
      a.unsubscribe = recorder.subscribe(() => evaluate(a))
      // The panel waits 15 s for the product flush; after that it is no longer waited for.
      a.deadline = setTimeout(() => {
        a.flushDeadlinePassed = true
        refreshStopped(a)
      }, UNANSWERED_MS)
      // The holder is taken at this call, synchronously: typing is locked from the click.
      const { release, answer } = flushAndLock()
      a.release = release
      void answer.then(({ outcome }) => {
        if (a.cancelled) return
        a.flush = outcome
        evaluate(a)
        refreshStopped(a)
      })
      evaluate(a)
    },
    proceed() {
      if (attempt && state.phase === 'stopped' && !state.flushPending) leave(attempt)
    },
    stay() {
      const a = attempt
      if (!a || state.phase === 'idle') return
      a.cancelled = true
      stopWatching(a)
      a.release?.()
      a.release = null
      attempt = null
      set({ phase: 'idle' })
    },
  }
}
