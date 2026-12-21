// The login keeper (TASK-15115): hourly renewal, the hold of a request that would leave with an
// ended login, the 30-second and wake checks, and the end of all of it after "Log ud".
// Kind N (AC-3, AC-3c, DV-1 of S151); each case is shown red by a named mutation (report
// TASK-15115), never by reverting. The real page-save registry, a minimal registered page, fake
// timers, the panel's request record over a fake `fetch` that answers only when the test says so.
// The guard of (e) has its own cases in replacedLoginGuard.test.tsx (TASK-15115-T); the one guard
// case here is a smoke check of the wiring.
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushAndLock, isPageLocked, lock } from '../../lib/pageSaves'
import { createLoginKeeper, CHECK_MS, RENEW_EVERY_MS, type LoginKeeper } from '../loginKeeper'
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
    new Promise<Response>((resolve, reject) => { sent.push({ url: String(url), init: init ?? {}, resolve, reject }) })) as unknown as typeof fetch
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
      const answer = await act(async () => switchStep!)
      expect(answer!.outcome).toBe('saved')
      expect(screen.getByLabelText('Timer')).toBeDisabled()
      await act(async () => { answer!.release() })
      expect(screen.getByLabelText('Timer')).toBeEnabled()
    } finally {
      // A failing case must not leave the switch's holder behind (the registry's count is module state).
      keeper.stop()
      for (const s of appRequests()) s.reject(new TypeError('network error')) // the page's flush waits for its save
      void (await act(async () => switchStep!)).release()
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
    await tick(CHECK_MS * 3) // the renewal is still running: no second login request
    expect(logins()).toHaveLength(1)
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
    await tick(CHECK_MS * 2)
    await act(async () => {
      document.dispatchEvent(new Event('visibilitychange'))
      window.dispatchEvent(new Event('focus'))
    })
    expect(sent).toHaveLength(0)
    expect(isPageLocked()).toBe(false)
  })
})

describe('the hourly renewal', () => {
  it('the login is renewed as the same person every hour while it is valid', async () => {
    storeLogin(jwt('emp007', 8 * 3600), 'emp007', 'medarbejder')
    await tick(RENEW_EVERY_MS - 1)
    expect(logins()).toHaveLength(0)
    await tick(1)
    expect(logins()).toHaveLength(1)
    expect(JSON.parse(String(logins()[0].init.body)).username).toBe('emp007')
    expect(isPageLocked()).toBe(false) // a renewal of a valid login locks nothing
    const fresh = jwt('emp007', 8 * 3600)
    loginAnswer(logins()[0], fresh)
    await tick(0)
    expect(storedToken()).toBe(fresh)
    await tick(RENEW_EVERY_MS)
    expect(logins()).toHaveLength(2)
    loginAnswer(logins()[1], jwt('emp007', 8 * 3600))
    await tick(0)
  })

  it('a failed hourly renewal leaves the page locked with the reason', async () => {
    const old = jwt('emp001', 8 * 3600)
    storeLogin(old, 'emp001', 'medarbejder')
    await tick(RENEW_EVERY_MS)
    logins()[0].resolve(new Response(null, { status: 500 }))
    await tick(0)
    expect(isPageLocked()).toBe(true)
    expect(getPanelNotice()?.text).toBe(RENEWAL_FAILED)
    expect(getPanelNotice()?.action?.label).toBe(RENEWAL_RETRY)
    expect(storedToken()).toBe(old)
  })

  it('after "Log ud" the hour passes and no login request is sent', async () => {
    storeLogin(jwt('emp001', 8 * 3600), 'emp001', 'medarbejder')
    localStorage.clear() // "Log ud"
    await tick(RENEW_EVERY_MS * 2)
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

  it('stop fails what is held and releases the lock', async () => {
    storeLogin(jwt('emp001', -10), 'emp001', 'medarbejder')
    const { state } = appSend(jwt('emp001', -10))
    keeper.stop()
    await tick(0)
    expect(state.done).toBe(true)
    expect(isPageLocked()).toBe(false)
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
