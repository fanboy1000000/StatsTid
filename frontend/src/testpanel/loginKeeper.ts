// Keeps the login alive while the panel is on, so test work never meets QUAL-303 (the app's login
// lasts 8 hours and is never renewed). Panel code only: the product's request code is unchanged.
//
//   Renewal  Every hour, while a login is stored and still valid, log in again as the same person
//            (the stored login's JWT `sub`) and store the new login where the app reads it.
//   Hold     A request about to leave with an ended login, or one ending within 120 s, is held. The
//            page is locked with `lock()` (never `flushAndLock()`: that waits for the page's saves,
//            and one of them is the request held here) and a renewal starts at once. On success the
//            request goes out with the stored login written into it; if the renewal fails nothing is
//            discarded: the request stays held, the page stays locked, and the strip offers a retry.
//   Check    The same check runs every 30 s and when the tab wakes, so typing is locked from the
//            wake and not only when the first save is held.
//   Guard    The server judges a login's end on its own clock, so a request the panel let through
//            can be answered 401 after the panel has renewed. A 401 to a login the panel has since
//            replaced must not reach the app's two session-ending paths: the same person's request
//            is sent once more with the stored login (inside the same call), anything else ends as
//            a network error. A 401 to the stored login passes through as in the product.
//
// After "Log ud" (nothing stored) nothing is renewed, held or sent again; held requests fail.
//
// The renewal's own login request goes through `ownFetch`: never held, guarded or counted.
import type { components } from '../lib/api-types'
import { decodeJwt } from '../lib/jwt'
import { lock } from '../lib/pageSaves'
import { cast } from './cast'
import { clearPanelNotice, showPanelNotice } from './notice'
import { NETWORK_ERROR, ownFetch } from './requestRecord'
import { storeLogin, storedLoginToken } from './storedLogin'
import * as t from './texts'

type LoginResponse = components['schemas']['StatsTid.Backend.Api.Contracts.LoginResponse']

// shortcut(QUAL-303): a login is judged ended or ending by the browser's clock with a 120 s margin
// (the server allows one minute more); a request that reaches the server later than that, or a
// browser clock that is off by more, meets the product's own 401 handling; upgrade when the login
// moves to Statens SSO.
export const RENEW_MARGIN_MS = 120_000
export const CHECK_MS = 30_000
export const RENEW_EVERY_MS = 3_600_000
/** The renewal's login request is given this long to answer. */
export const LOGIN_DEADLINE_MS = 15_000

export type Verdict401 = 'pass' | 'fail' | { resend: string }

export interface LoginKeeper {
  /** For a request about to leave. Null: send it as it is. A promise: it is held, and resolves with
      the `Authorization` value to send, or rejects (fails as a network error). */
  hold(authorization: string | null): Promise<string> | null
  /** What to do with a 401 answer to a request that carried `authorization`. */
  answer401(authorization: string | null): Verdict401
  /**
   * Tests only: starts (or joins) one renewal unconditionally. Unlike the hourly timer it does not first check
   * for a failed state, an ended login or a changed stored login; nothing in the product calls it.
   */
  renewNow(): Promise<void>
  /** Ends the timers and listeners, releases the lock, fails held requests, clears the notice. */
  stop(): void
}

const bearer = (header: string) => header.replace(/^Bearer\s+/i, '')

function subjectOf(token: string | null): string | null {
  if (!token) return null
  try {
    return decodeJwt(token).sub
  } catch {
    return null
  }
}

function endsInMs(token: string): number | null {
  try {
    return decodeJwt(token).exp * 1000 - Date.now()
  } catch {
    return null
  }
}

/** The stored login has ended or ends within the margin. */
function needsRenewal(): boolean {
  const token = storedLoginToken()
  const left = token ? endsInMs(token) : null
  return left !== null && left <= RENEW_MARGIN_MS
}

type Result = 'ok' | 'failed' | 'gone'
interface Held {
  carried: string
  resolve: (authorization: string) => void
  reject: (error: Error) => void
}

export function createLoginKeeper(): LoginKeeper {
  const held: Held[] = []
  let release: (() => void) | null = null
  let inflight: Promise<Result> | null = null
  let failed = false
  let noticeShown = false
  let stopped = false
  // The stored login this state (a hold, a renewal in flight, a failed renewal) belongs to, and a
  // counter that cancels renewal work whose state has been settled as gone.
  let bound: string | null = null
  let epoch = 0

  const lockPage = () => { release ??= lock() }
  const unlockPage = () => { release?.(); release = null }
  const notice = (text: string, action?: { label: string; onClick: () => void }) => {
    noticeShown = true
    showPanelNotice({ text, action })
  }
  const clearNotice = () => {
    if (noticeShown) clearPanelNotice()
    noticeShown = false
  }
  const active = () => held.length > 0 || release !== null || failed || inflight !== null
  const begin = () => { if (!active()) bound = storedLoginToken() }

  const login = async (mine: number): Promise<Result> => {
    // The login this renewal sets out to renew: its answer belongs to exactly this token.
    const renewing = storedLoginToken()
    const sub = subjectOf(renewing)
    if (!sub) return 'gone'
    // A stop, a settled state (a newer epoch), or any other stored login than the one renewed -- a
    // "Log ud" and a new login, even as the same person -- makes the answer obsolete.
    const obsolete = () => stopped || mine !== epoch || storedLoginToken() !== renewing
    // A renewal that never answers is a failed one, with the retry.
    const deadline = new AbortController()
    const timer = setTimeout(() => deadline.abort(), LOGIN_DEADLINE_MS)
    try {
      const res = await ownFetch('/api/auth/login', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ username: sub, password: cast.demoPassword }),
        signal: deadline.signal,
      })
      if (!res.ok) return obsolete() ? 'gone' : 'failed'
      const data: LoginResponse = await res.json()
      // An obsolete answer is not stored: it would bring back a login the tester ended or overwrite
      // the one that replaced it.
      if (obsolete()) return 'gone'
      // The answer must be the renewed person's.
      if (subjectOf(data.token) !== sub) return 'failed'
      storeLogin(data.token, data.employeeId, data.role)
      bound = data.token
      return 'ok'
    } catch {
      return obsolete() ? 'gone' : 'failed'
    } finally {
      clearTimeout(timer)
    }
  }

  const settle = (result: Result) => {
    if (stopped) return
    if (result === 'failed' && storedLoginToken()) {
      failed = true
      lockPage()
      notice(t.RENEWAL_FAILED, { label: t.RENEWAL_RETRY, onClick: retry })
      return
    }
    failed = false
    const token = storedLoginToken()
    for (const h of held.splice(0)) {
      const person = subjectOf(bearer(h.carried))
      const same = result === 'ok' && token !== null && person !== null && person === subjectOf(token)
      if (same) h.resolve(`Bearer ${token}`)
      else h.reject(new TypeError(NETWORK_ERROR))
    }
    unlockPage()
    clearNotice()
  }

  /** The stored login is gone, or is a different token than this state belongs to: the state ends. */
  const reconcile = () => {
    if (!active() || storedLoginToken() === bound) return
    epoch += 1
    inflight = null
    settle('gone')
  }

  const run = () => {
    const mine = epoch
    const p: Promise<Result> = login(mine).finally(() => { if (inflight === p) inflight = null })
    inflight = p
    void p.then(result => { if (mine === epoch) settle(result) })
  }

  const retry = () => {
    if (stopped || inflight) return
    reconcile()
    if (!failed) return
    notice(t.RENEWING)
    run()
  }

  /** Locks the page and shows the notice at once, also while a renewal is already running (an
      hourly one locks nothing); renews at once unless one runs or one failed (the retry's). */
  const startRenewal = () => {
    if (stopped || failed) return
    begin()
    lockPage()
    notice(t.RENEWING)
    if (!inflight) run()
  }

  const check = () => {
    if (stopped) return
    reconcile()
    if (storedLoginToken() && needsRenewal()) startRenewal()
  }

  const onVisible = () => { if (document.visibilityState === 'visible') check() }
  const hourly = () => {
    const token = storedLoginToken()
    const left = token ? endsInMs(token) : null
    // An ended login is the 30 s check's to renew; a stored one that is still valid is renewed here.
    if (stopped || inflight || failed || left === null || left <= 0) return
    begin()
    run()
  }

  const checkTimer = setInterval(check, CHECK_MS)
  const hourlyTimer = setInterval(hourly, RENEW_EVERY_MS)
  document.addEventListener('visibilitychange', onVisible)
  window.addEventListener('focus', check)

  return {
    hold(authorization) {
      if (stopped || !authorization) return null
      reconcile()
      if (!needsRenewal()) return null
      return new Promise<string>((resolve, reject) => {
        begin()
        held.push({ carried: authorization, resolve, reject })
        startRenewal()
      })
    },
    answer401(authorization) {
      if (!authorization) return 'pass'
      const carried = bearer(authorization)
      const stored = storedLoginToken()
      if (carried === stored) return 'pass'
      const person = subjectOf(carried)
      if (stored && person !== null && person === subjectOf(stored)) return { resend: `Bearer ${stored}` }
      return 'fail'
    },
    async renewNow() {
      if (stopped) return
      begin()
      if (!inflight) run()
      await inflight
    },
    stop() {
      stopped = true
      epoch += 1
      clearInterval(checkTimer)
      clearInterval(hourlyTimer)
      document.removeEventListener('visibilitychange', onVisible)
      window.removeEventListener('focus', check)
      for (const h of held.splice(0)) h.reject(new TypeError(NETWORK_ERROR))
      unlockPage()
      clearNotice()
    },
  }
}
