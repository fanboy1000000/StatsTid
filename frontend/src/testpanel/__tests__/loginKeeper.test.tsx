// The login keeper (TASK-15115): hourly renewal, the hold of a request that would leave with an
// ended login, the 30-second and wake checks, and the end of all of it after "Log ud".
// Kind N (AC-3, AC-3c, DV-1 of S151) for every case. Each is shown red by a named mutation of
// loginKeeper.ts (or requestRecord.ts, or pageSaves.ts for MR-7), never by reverting; the mutations
// are in the TASK-15115 report. The real page-save registry, a minimal registered page, fake timers,
// the panel's request record over a fake `fetch` that answers only when the test says so.
// The guard of (e) has its own cases in replacedLoginGuard.test.tsx (TASK-15115-T) and the resend's
// in resendGuard.test.tsx; the one guard case here is a smoke check of the wiring.
//
// Red conditions, per case (a case is red when the named change is made and green again without it):
//   hold: ended login held, page locked ........................ M-1 (an ended login does not count)
//   hold: within 120 s held .................................... M-2 (margin 0)
//   hold: more than 120 s goes out at once ..................... M-3 (a very large margin)
//   hold: no Authorization is not held ......................... M-16 (the header requirement removed)
//   hold: after renewal it goes out with the new login ......... MR-1 (released with the old login)
//   hold: a failed renewal discards nothing .................... MR-6 (the failed branch rejects the held)
//   hold: typing is blocked while held ......................... M-5 (the hold does not lock)
//   hold: another person's request fails ....................... M-14 (no same-person comparison)
//   hold: hold and switch overlap .............................. MR-7 (a release clears the lock outright)
//   check: 30 s / visibilitychange / focus ..................... MR-5 (timer and wake listeners removed); M-focus
//   check: a valid login is left alone ......................... M-19 (every login needs renewal)
//   check: after "Log ud" nothing is sent ...................... MR-4 (the keeper keeps the last login it saw)
//   hourly: renewed as the same person every hour .............. M-10 (the hourly renewal removed)
//   hourly: a failed one leaves the page locked ................ M-11 (the failed branch does not lock)
//   hourly: after "Log ud" the hour passes ..................... MR-4
//   hourly: after "Log ud" a held request fails ................ M-13 (no check after the answer); MR-4
//   hourly: held behind a failed renewal fails at next check ... M-13b / M-4a (settle as gone removed)
//   own holder: the hold frees only its own holder ............. MR-7
//   stop: fails what is held, releases the lock ................ M-18 (stop does not reject the held)
//   fix-up 1 and 2: the cases of its own describe name theirs beside them. In short:
//   check: 30 s, still running inside its deadline, failed, no automatic retry ... M-12 (a failed state retries)
//   check: after "Log ud" nothing is sent (the keeper read the login first) ... MR-4 (remembers what a check read)
//   Log ud while a renewal hangs (a wake, inside the deadline) ................ M-4a (reconcile disabled)
//   a settled state's answer does not touch the new state .................... M-4c (no epoch bump), M-10e (no epoch check, in the answer's test and before the settle in run())
//   held first send / held resend, "Log ud", same-person C, renewal success .... M-9 (person-only comparison)
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushAndLock, isPageLocked, lock } from '../../lib/pageSaves'
import { createLoginKeeper, CHECK_MS, LOGIN_DEADLINE_MS, type LoginKeeper } from '../loginKeeper'
import { getPanelNotice } from '../notice'
import { Panel } from '../Panel'
import { installRequestRecorder, type RequestRecorder } from '../requestRecord'
import { createSwitcher } from '../switcher'
import { storeLogin } from '../storedLogin'
import { RENEWAL_FAILED, RENEWAL_RETRY, RENEWING } from '../texts'
import { MinimalPage } from './helpers'

interface Sent {
  url: string
  init: RequestInit
  resolve(res: Response): void
  reject(err: Error): void
}

let originalFetch: typeof fetch
let sent: Sent[]
let keeper: LoginKeeper
let recorder: RequestRecorder
/** Holders a failing case would leave behind; released after every case (the registry's count is module state). */
let cleanups: Array<() => void>

function jwt(sub: string, expInSeconds: number): string {
  const now = Math.floor(Date.now() / 1000)
  const payload = { sub, role: 'medarbejder', agreement_code: 'AC', org_id: 'STY01', scopes: '[]', exp: now + expInSeconds, iat: now }
  return `header.${btoa(JSON.stringify(payload))}.${Math.random().toString(36).slice(2)}`
}

const authOf = (s: Sent) => new Headers(s.init.headers).get('Authorization')
const logins = () => sent.filter(s => s.url === '/api/auth/login')
const appRequests = () => sent.filter(s => s.url !== '/api/auth/login')
const storedToken = () => localStorage.getItem('statstid_token')

async function tick(ms: number) {
  await act(async () => { await vi.advanceTimersByTimeAsync(ms) })
}

function loginAnswer(s: Sent, token: string) {
  s.resolve(new Response(JSON.stringify({ token, employeeId: 'emp001', role: 'medarbejder' }), { status: 200 }))
}

/** The app sends a save carrying `token`; `done` says whether it has come back. */
function appSend(token: string, path = '/api/skema/e1/save') {
  const state = { done: false, error: null as unknown }
  const promise = window.fetch(path, { method: 'POST', headers: { Authorization: `Bearer ${token}` }, body: '{}' })
  promise.then(() => { state.done = true }, e => { state.done = true; state.error = e })
  return { promise, state }
}

beforeEach(() => {
  vi.useFakeTimers()
  originalFetch = window.fetch
  sent = []
  cleanups = []
  window.fetch = vi.fn((url: RequestInfo | URL, init?: RequestInit) =>
    new Promise<Response>((resolve, reject) => {
      sent.push({ url: String(url), init: init ?? {}, resolve, reject })
      init?.signal?.addEventListener('abort', () => reject(new Error('aborted')))
    })) as unknown as typeof fetch
  keeper = createLoginKeeper()
  recorder = installRequestRecorder(keeper)
  localStorage.clear()
})

afterEach(() => {
  keeper.stop()
  for (const release of cleanups) release()
  cleanup()
  recorder.remove()
  window.fetch = originalFetch
  vi.useRealTimers()
  expect(isPageLocked()).toBe(false) // every holder released
})

describe('the hold at the moment a request leaves', () => {
  it('a request about to leave with an ended login is held and the page locked', async () => {
    const old = jwt('emp001', -10)
    storeLogin(old, 'emp001', 'medarbejder')
    appSend(old)
    expect(appRequests()).toHaveLength(0)
    expect(isPageLocked()).toBe(true)
    expect(logins()).toHaveLength(1)
    expect(getPanelNotice()?.text).toBe(RENEWING)
  })

  it('a request about to leave with a login ending within 120 s is held and the page locked', async () => {
    const old = jwt('emp001', 100)
    storeLogin(old, 'emp001', 'medarbejder')
    appSend(old)
    expect(appRequests()).toHaveLength(0)
    expect(isPageLocked()).toBe(true)
    expect(logins()).toHaveLength(1)
  })

  it('a request with a login that still has more than 120 s goes out at once, unlocked', async () => {
    const live = jwt('emp001', 600)
    storeLogin(live, 'emp001', 'medarbejder')
    appSend(live)
    expect(appRequests()).toHaveLength(1)
    expect(isPageLocked()).toBe(false)
    expect(logins()).toHaveLength(0)
  })

  it('a request that carries no login (the health page) is not held', async () => {
    storeLogin(jwt('emp001', -10), 'emp001', 'medarbejder')
    void window.fetch('/api/health')
    expect(appRequests()).toHaveLength(1)
    expect(isPageLocked()).toBe(false)
  })

  it('after renewal it goes out with the new login', async () => {
    const old = jwt('emp001', -10)
    const fresh = jwt('emp001', 3600)
    storeLogin(old, 'emp001', 'medarbejder')
    const { promise, state } = appSend(old)
    expect(JSON.parse(String(logins()[0].init.body))).toEqual({ username: 'emp001', password: 'password' })
    loginAnswer(logins()[0], fresh)
    await tick(0)
    expect(storedToken()).toBe(fresh)
    expect(appRequests()).toHaveLength(1)
    expect(authOf(appRequests()[0])).toBe(`Bearer ${fresh}`)
    expect(isPageLocked()).toBe(false)
    expect(getPanelNotice()).toBeNull()
    appRequests()[0].resolve(new Response(null, { status: 200 }))
    await promise
    expect(state.done).toBe(true)
  })

  it('a failed renewal discards nothing', async () => {
    const old = jwt('emp001', -10)
    storeLogin(old, 'emp001', 'medarbejder')
    const switcher = createSwitcher(recorder)
    render(<><MinimalPage flush={() => Promise.resolve('saved')} /><Panel switcher={switcher} /></>)
    const { state } = appSend(old)
    logins()[0].resolve(new Response(null, { status: 500 }))
    await tick(0)
    expect(state.done).toBe(false)
    expect(appRequests()).toHaveLength(0)
    expect(isPageLocked()).toBe(true)
    expect(storedToken()).toBe(old)
    expect(screen.getByRole('status')).toHaveTextContent(RENEWAL_FAILED)

    const fresh = jwt('emp001', 3600)
    await act(async () => { fireEvent.click(screen.getByRole('button', { name: RENEWAL_RETRY })) })
    expect(logins()).toHaveLength(2)
    loginAnswer(logins()[1], fresh)
    await tick(0)
    expect(authOf(appRequests()[0])).toBe(`Bearer ${fresh}`)
    expect(isPageLocked()).toBe(false)
  })

  it('typing is blocked while a request is held', async () => {
    const old = jwt('emp001', -10)
    storeLogin(old, 'emp001', 'medarbejder')
    render(<MinimalPage flush={() => Promise.resolve('saved')} />)
    await act(async () => { appSend(old) })
    expect(screen.getByLabelText('Timer')).toBeDisabled()
    loginAnswer(logins()[0], jwt('emp001', 3600))
    await tick(0)
    expect(screen.getByLabelText('Timer')).toBeEnabled()
  })

  it('a held request that carried another person\'s login fails', async () => {
    storeLogin(jwt('emp002', -10), 'emp002', 'medarbejder')
    const { state } = appSend(jwt('emp001', -10))
    loginAnswer(logins()[0], jwt('emp002', 3600))
    await tick(0)
    expect(state.done).toBe(true)
    expect(state.error).toBeInstanceOf(TypeError)
    expect(appRequests()).toHaveLength(0)
    expect(isPageLocked()).toBe(false)
  })

  it('hold and switch overlap: the renewal leaves while the save is held; the hold releases; typing is still refused', async () => {
    const old = jwt('emp001', -10)
    const fresh = jwt('emp001', 3600)
    storeLogin(old, 'emp001', 'medarbejder')
    let save: ReturnType<typeof appSend>
    // The page's flush waits for its own in-flight save, which is the request being held.
    render(<MinimalPage flush={async () => { await save.promise.catch(() => {}); return 'saved' }} />)
    await act(async () => { save = appSend(old) })
    // The switch's first step is `flushAndLock()`, the same call "Log ud" makes.
    let switchStep: ReturnType<typeof flushAndLock> | null = null
    await act(async () => { switchStep = flushAndLock() })
    try {
      expect(logins()).toHaveLength(1) // the renewal's login request left while the save is still held
      expect(appRequests()).toHaveLength(0)

      loginAnswer(logins()[0], fresh)
      await tick(0)
      expect(authOf(appRequests()[0])).toBe(`Bearer ${fresh}`)
      // The hold has released; the switch's holder still holds.
      expect(isPageLocked()).toBe(true)
      expect(screen.getByLabelText('Timer')).toBeDisabled()

      appRequests()[0].resolve(new Response(null, { status: 200 }))
      const answer = await act(async () => switchStep!.answer)
      expect(answer!.outcome).toBe('saved')
      expect(screen.getByLabelText('Timer')).toBeDisabled()
      await act(async () => { switchStep!.release() })
      expect(screen.getByLabelText('Timer')).toBeEnabled()
    } finally {
      // A failing case must not leave the switch's holder behind (the registry's count is module state).
      keeper.stop()
      for (const s of appRequests()) s.reject(new TypeError('network error')) // the page's flush waits for its save
      await act(async () => switchStep!.answer)
      act(() => switchStep!.release())
    }
  })
})

describe('the check that runs without a request', () => {
  it('stored login ended, no request in flight: after 30 s the page is locked and exactly one login request is sent', async () => {
    storeLogin(jwt('emp001', -10), 'emp001', 'medarbejder')
    await tick(CHECK_MS - 1)
    expect(isPageLocked()).toBe(false)
    expect(logins()).toHaveLength(0)
    await tick(1)
    expect(isPageLocked()).toBe(true)
    expect(logins()).toHaveLength(1)
    await tick(LOGIN_DEADLINE_MS - 1) // still running inside its deadline: no second login request
    expect(logins()).toHaveLength(1)
    expect(getPanelNotice()?.text).toBe(RENEWING)
    await tick(1) // the deadline: failed
    expect(getPanelNotice()?.text).toBe(RENEWAL_FAILED)
    await tick(CHECK_MS * 3) // failed: no automatic retry, only the button retries
    expect(logins()).toHaveLength(1)
    expect(isPageLocked()).toBe(true)
  })

  it('the same on visibilitychange', async () => {
    storeLogin(jwt('emp001', -10), 'emp001', 'medarbejder')
    await act(async () => { document.dispatchEvent(new Event('visibilitychange')) })
    expect(isPageLocked()).toBe(true)
    expect(logins()).toHaveLength(1)
  })

  it('the same on focus', async () => {
    storeLogin(jwt('emp001', 60), 'emp001', 'medarbejder')
    await act(async () => { window.dispatchEvent(new Event('focus')) })
    expect(isPageLocked()).toBe(true)
    expect(logins()).toHaveLength(1)
  })

  it('a login that is still valid is neither locked nor renewed by the check', async () => {
    storeLogin(jwt('emp001', 3000), 'emp001', 'medarbejder')
    await tick(CHECK_MS * 2)
    await act(async () => { window.dispatchEvent(new Event('focus')) })
    expect(isPageLocked()).toBe(false)
    expect(logins()).toHaveLength(0)
  })

  it('after "Log ud" neither the 30-second check nor a wake sends anything', async () => {
    // The keeper reads the login first (about 200 s left: valid, outside the margin), then "Log ud".
    // A keeper that remembered what a check read would find the login ending within 120 s and renew it.
    storeLogin(jwt('emp001', 200), 'emp001', 'medarbejder')
    await tick(CHECK_MS)
    localStorage.clear()
    await tick(120_000)
    await act(async () => {
      document.dispatchEvent(new Event('visibilitychange'))
      window.dispatchEvent(new Event('focus'))
    })
    expect(sent).toHaveLength(0)
    expect(isPageLocked()).toBe(false)
  })
})

// "Every hour" is the criterion's number (AC-3c), written here and not read from the keeper, so a
// changed setting fails these cases.
const HOUR_MS = 3_600_000

describe('the hourly renewal', () => {
  it('the login is renewed as the same person every hour while it is valid', async () => {
    storeLogin(jwt('emp007', 8 * 3600), 'emp007', 'medarbejder')
    await tick(HOUR_MS - 1)
    expect(logins()).toHaveLength(0)
    await tick(1)
    expect(logins()).toHaveLength(1)
    expect(JSON.parse(String(logins()[0].init.body)).username).toBe('emp007')
    expect(isPageLocked()).toBe(false) // a renewal of a valid login locks nothing
    const fresh = jwt('emp007', 8 * 3600)
    loginAnswer(logins()[0], fresh)
    await tick(0)
    expect(storedToken()).toBe(fresh)
    await tick(HOUR_MS - 1) // the second hour, counted from the first renewal's timer
    expect(logins()).toHaveLength(1)
    await tick(1)
    expect(logins()).toHaveLength(2)
    loginAnswer(logins()[1], jwt('emp007', 8 * 3600))
    await tick(0)
  })

  it('a failed hourly renewal leaves the page locked with the reason', async () => {
    const old = jwt('emp001', 8 * 3600)
    storeLogin(old, 'emp001', 'medarbejder')
    await tick(HOUR_MS)
    logins()[0].resolve(new Response(null, { status: 500 }))
    await tick(0)
    expect(isPageLocked()).toBe(true)
    expect(getPanelNotice()?.text).toBe(RENEWAL_FAILED)
    expect(getPanelNotice()?.action?.label).toBe(RENEWAL_RETRY)
    expect(storedToken()).toBe(old)
  })

  it('after "Log ud" the hour passes and no login request is sent', async () => {
    storeLogin(jwt('emp001', 8 * 3600), 'emp001', 'medarbejder')
    await tick(CHECK_MS) // the keeper has seen the login
    localStorage.clear() // "Log ud"
    await tick(HOUR_MS * 2)
    expect(sent).toHaveLength(0)
    expect(isPageLocked()).toBe(false)
  })

  it('after "Log ud" a held request fails as an ordinary failure, and no login is stored again', async () => {
    storeLogin(jwt('emp001', -10), 'emp001', 'medarbejder')
    const { state } = appSend(jwt('emp001', -10))
    localStorage.clear() // "Log ud" while the renewal runs
    loginAnswer(logins()[0], jwt('emp001', 3600))
    await tick(0)
    expect(state.done).toBe(true)
    expect(state.error).toBeInstanceOf(TypeError)
    expect(storedToken()).toBeNull()
    expect(appRequests()).toHaveLength(0)
    expect(isPageLocked()).toBe(false)
  })

  it('after "Log ud" a request held behind a failed renewal fails at the next check', async () => {
    storeLogin(jwt('emp001', -10), 'emp001', 'medarbejder')
    const { state } = appSend(jwt('emp001', -10))
    logins()[0].resolve(new Response(null, { status: 500 }))
    await tick(0)
    expect(isPageLocked()).toBe(true)
    localStorage.clear() // "Log ud"
    await tick(CHECK_MS)
    expect(state.done).toBe(true)
    expect(isPageLocked()).toBe(false)
    expect(getPanelNotice()).toBeNull()
    expect(logins()).toHaveLength(1)
  })
})

describe('stopping and the own holder', () => {
  it('the hold frees only its own holder', async () => {
    storeLogin(jwt('emp001', -10), 'emp001', 'medarbejder')
    const other = lock()
    cleanups.push(other)
    appSend(jwt('emp001', -10))
    loginAnswer(logins()[0], jwt('emp001', 3600))
    await tick(0)
    expect(isPageLocked()).toBe(true)
    other()
    expect(isPageLocked()).toBe(false)
  })

  it('stop fails what is held and releases the lock, and an answer that arrives later stores nothing', async () => {
    const old = jwt('emp001', -10)
    storeLogin(old, 'emp001', 'medarbejder')
    const { state } = appSend(old)
    keeper.stop()
    await tick(0)
    expect(state.done).toBe(true)
    expect(isPageLocked()).toBe(false)
    loginAnswer(logins()[0], jwt('emp001', 3600)) // the renewal's answer, delivered after stop()
    await tick(0)
    expect(storedToken()).toBe(old)
  })
})

describe('the keeper follows the stored login (fix-ups 1 and 2)', () => {
  /** Kind N. Red conditions: M-3a (the lock and notice taken only when no renewal is in flight). */
  it('a held request that joins an hourly renewal locks the page and shows the notice', async () => {
    const near = jwt('emp001', 100) // inside the margin
    storeLogin(near, 'emp001', 'medarbejder')
    void keeper.renewNow() // what the hourly timer does: renews, locks nothing
    expect(isPageLocked()).toBe(false)
    appSend(near)
    expect(isPageLocked()).toBe(true)
    expect(getPanelNotice()?.text).toBe(RENEWING)
    expect(logins()).toHaveLength(1) // joined, not a second login request
    loginAnswer(logins()[0], jwt('emp001', 3600))
    await tick(0)
    expect(isPageLocked()).toBe(false)
  })

  /** Kind N. Red conditions: M-4a (the keeper does not settle when the stored login is gone). */
  it('a check that locked with nothing held releases the lock after "Log ud" while its renewal hangs', async () => {
    storeLogin(jwt('emp001', -10), 'emp001', 'medarbejder')
    await tick(CHECK_MS)
    expect(isPageLocked()).toBe(true)
    localStorage.clear() // "Log ud"; the login request has not answered
    // A wake well inside the 15 s deadline: only the reconciliation can release the lock now.
    await act(async () => { window.dispatchEvent(new Event('focus')) })
    expect(isPageLocked()).toBe(false)
    expect(getPanelNotice()).toBeNull()
    loginAnswer(logins()[0], jwt('emp001', 3600)) // the hanging answer arrives: nothing comes back
    await tick(0)
    expect(storedToken()).toBeNull()
    expect(logins()).toHaveLength(1)
  })

  /**
   * Kind N. Red conditions: M-4c (the epoch bump removed from reconcile) and M-10e (no epoch check, in
   * the answer's test and before the settle in run()): the answer of a state that was settled as gone rejects the new state's held request.
   */
  it('the answer of a renewal whose state was settled as gone does not touch the new state', async () => {
    storeLogin(jwt('emp001', -10), 'emp001', 'medarbejder')
    await tick(CHECK_MS) // a check locks and renews (login request 1 hangs)
    localStorage.clear() // "Log ud"
    await act(async () => { window.dispatchEvent(new Event('focus')) }) // reconciled: gone
    expect(isPageLocked()).toBe(false)
    const ended = jwt('emp001', -10)
    storeLogin(ended, 'emp001', 'medarbejder') // a new login, which has itself ended
    const { state } = appSend(ended) // held: a new state, a new renewal (login request 2)
    expect(logins()).toHaveLength(2)
    loginAnswer(logins()[0], jwt('emp001', 3600)) // the old state's answer arrives first
    await tick(0)
    expect(state.done).toBe(false) // the new state's held request is untouched
    expect(isPageLocked()).toBe(true)
    const fresh = jwt('emp001', 3600)
    loginAnswer(logins()[1], fresh)
    await tick(0)
    expect(authOf(appRequests()[0])).toBe(`Bearer ${fresh}`)
  })

  /**
   * Kind N. Red conditions: M-9 (the renewal's answer is judged by person only, not by the exact
   * stored token).
   */
  it('a held first send: "Log ud", a new login as the same person, then the renewal\'s success: the new login stays and the held request fails', async () => {
    const old = jwt('emp001', -10)
    storeLogin(old, 'emp001', 'medarbejder')
    const { state } = appSend(old)
    localStorage.clear() // "Log ud"
    const c = jwt('emp001', 3600)
    storeLogin(c, 'emp001', 'medarbejder') // C, the same person
    loginAnswer(logins()[0], jwt('emp001', 3600)) // before any check, wake or request
    await tick(0)
    expect(storedToken()).toBe(c)
    expect(state.done).toBe(true)
    expect(state.error).toBeInstanceOf(TypeError)
    expect(appRequests()).toHaveLength(0)
    expect(isPageLocked()).toBe(false)
    expect(getPanelNotice()).toBeNull()
  })

  /** Kind N. Red conditions: M-9, as for the first send. */
  it('a held resend: "Log ud", a new login as the same person, then the renewal\'s success: the new login stays and the resend fails', async () => {
    const a = jwt('emp001', 3600)
    storeLogin(a, 'emp001', 'medarbejder')
    const { state } = appSend(a) // leaves with A
    const renewed = keeper.renewNow()
    const ended = jwt('emp001', -10)
    loginAnswer(logins()[0], ended) // the stored login is B, and B has ended
    await renewed
    appRequests()[0].resolve(new Response(null, { status: 401 })) // A's late 401: the resend is held
    await tick(0)
    expect(logins()).toHaveLength(2)
    expect(appRequests()).toHaveLength(1)
    localStorage.clear() // "Log ud"
    const c = jwt('emp001', 3600)
    storeLogin(c, 'emp001', 'medarbejder')
    loginAnswer(logins()[1], jwt('emp001', 3600)) // before any check, wake or request
    await tick(0)
    expect(storedToken()).toBe(c)
    expect(state.done).toBe(true)
    expect(state.error).toBeInstanceOf(TypeError)
    expect(appRequests()).toHaveLength(1) // nothing sent under C or the new answer
    expect(isPageLocked()).toBe(false)
  })

  /** Kind N. Red conditions: M-4a; M-4b (only a missing login counts as gone, not a different token). */
  it('a failed renewal, "Log ud", a new login as the same person: the next check clears the state and sends nothing under the new login', async () => {
    const old = jwt('emp001', -10)
    storeLogin(old, 'emp001', 'medarbejder')
    const { state } = appSend(old)
    logins()[0].resolve(new Response(null, { status: 500 }))
    await tick(0)
    expect(isPageLocked()).toBe(true)
    localStorage.clear() // "Log ud"
    const again = jwt('emp001', 3600)
    storeLogin(again, 'emp001', 'medarbejder') // a new login within the 30 s
    await tick(CHECK_MS)
    expect(isPageLocked()).toBe(false)
    expect(getPanelNotice()).toBeNull()
    expect(state.done).toBe(true)
    expect(state.error).toBeInstanceOf(TypeError)
    expect(appRequests()).toHaveLength(0)
    expect(logins()).toHaveLength(1)
    expect(storedToken()).toBe(again)
  })

  /** Kind N. Red conditions: M-6d (no deadline on the renewal's login request). */
  it('a renewal that never answers fails at its deadline, with the retry', async () => {
    storeLogin(jwt('emp001', -10), 'emp001', 'medarbejder')
    await tick(CHECK_MS)
    expect(getPanelNotice()?.text).toBe(RENEWING)
    await tick(LOGIN_DEADLINE_MS)
    expect(getPanelNotice()?.text).toBe(RENEWAL_FAILED)
    expect(getPanelNotice()?.action?.label).toBe(RENEWAL_RETRY)
    expect(isPageLocked()).toBe(true)
  })

  /** Kind N. Red conditions: M-7 (the returned login's person is not checked). */
  it("a renewal answered with another person's login fails and stores nothing", async () => {
    const old = jwt('emp001', -10)
    storeLogin(old, 'emp001', 'medarbejder')
    const { state } = appSend(old)
    loginAnswer(logins()[0], jwt('emp002', 3600))
    await tick(0)
    expect(storedToken()).toBe(old)
    expect(getPanelNotice()?.text).toBe(RENEWAL_FAILED)
    expect(state.done).toBe(false)
    expect(appRequests()).toHaveLength(0)
  })
})

// The guard's own cases are TASK-15115-T's. This is a smoke check that the wrapper applies it.
describe('wiring smoke: a replaced login\'s 401', () => {
  it('is sent again with the stored login, and the caller gets only the final answer', async () => {
    const a = jwt('emp001', 3600)
    const b = jwt('emp001', 3600)
    storeLogin(a, 'emp001', 'medarbejder')
    const { promise } = appSend(a)
    storeLogin(b, 'emp001', 'medarbejder') // renewed while the request is out
    appRequests()[0].resolve(new Response(null, { status: 401 }))
    await tick(0)
    expect(appRequests()).toHaveLength(2)
    expect(authOf(appRequests()[1])).toBe(`Bearer ${b}`)
    const final = new Response(null, { status: 200 })
    appRequests()[1].resolve(final)
    expect(await promise).toBe(final)
  })
})
