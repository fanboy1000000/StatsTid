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
  | { phase: 'stopped'; target: string; reason: StopReason }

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
  let clickAt = 0
  let cameFrom: string | null = null
  let flushOutcome: 'pending' | 'saved' | 'refused' | 'failed' = 'pending'
  let release: (() => void) | null = null
  let stayed = false
  let timer: ReturnType<typeof setTimeout> | null = null
  let unsubscribe: (() => void) | null = null

  const set = (next: SwitchState) => {
    state = next
    for (const l of [...listeners]) l()
  }

  const stopWatching = () => {
    if (timer) clearTimeout(timer)
    timer = null
    unsubscribe?.()
    unsubscribe = null
  }

  const leave = (target: string) => {
    stopWatching()
    if (cameFrom) sessionStorage.setItem(CAME_FROM_KEY, cameFrom)
    else sessionStorage.removeItem(CAME_FROM_KEY)
    navigate(switchUrl(target, recorder.month()))
  }

  const stop = (target: string, reason: StopReason) => {
    stopWatching()
    set({ phase: 'stopped', target, reason })
  }

  const isBad = (e: RequestEntry, now: number) =>
    e.isWrite && (e.outcome === 'failed' || (e.outcome === 'open' && now - e.sentAt >= UNANSWERED_MS))

  const evaluate = (target: string) => {
    if (state.phase !== 'waiting') return
    const now = Date.now()
    const writes = recorder.entries().filter(e => e.isWrite)
    // A stop condition ends the wait at once; it is checked before the quiet time.
    if (flushOutcome !== 'pending' && flushOutcome !== 'saved') return stop(target, 'flush')
    if (writes.some(e => isBad(e, now))) return stop(target, 'write')

    const open = writes.filter(e => e.outcome === 'open')
    let next = Infinity
    for (const e of open) next = Math.min(next, e.sentAt + UNANSWERED_MS)
    if (flushOutcome === 'saved' && open.length === 0) {
      const lastEnd = writes.reduce((t, e) => Math.max(t, e.endedAt ?? 0), 0)
      const quietAt = Math.max(clickAt + QUIET_MS, lastEnd + QUIET_MS)
      if (now >= quietAt) return leave(target)
      next = Math.min(next, quietAt)
    }
    if (timer) clearTimeout(timer)
    timer = next === Infinity ? null : setTimeout(() => evaluate(target), Math.max(next - now, 0))
  }

  return {
    getState: () => state,
    subscribe(listener) {
      listeners.add(listener)
      return () => { listeners.delete(listener) }
    },
    start(target, from) {
      if (state.phase !== 'idle') return
      clickAt = Date.now()
      cameFrom = from
      flushOutcome = 'pending'
      stayed = false
      release = null
      set({ phase: 'waiting', target })
      unsubscribe = recorder.subscribe(() => evaluate(target))
      // The holder is taken at this call, synchronously: typing is locked from the click.
      void flushAndLock().then(answer => {
        release = answer.release
        if (stayed) return answer.release()
        flushOutcome = answer.outcome
        evaluate(target)
      })
      evaluate(target)
    },
    proceed() {
      if (state.phase === 'stopped') leave(state.target)
    },
    stay() {
      if (state.phase === 'idle') return
      stayed = true
      stopWatching()
      release?.()
      release = null
      set({ phase: 'idle' })
    },
  }
}
