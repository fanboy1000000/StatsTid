// The guard's resend (guarantee (e) of the test panel's login keeper), tested from outside through the
// app's real request function (`apiClient`), the real `AuthProvider` and the real `RequireAuth` with
// its calendar hook, with the panel's wrapper installed over a fake `fetch`. The first send's cases
// are TASK-15115-T's (replacedLoginGuard.test.tsx); these are the resend's own: its 401 gets the same
// verdict, and it passes the hold. Real timers; nothing is advanced.
//
// Kind N for every case (S151 fix-up 1): each names code this sprint creates, so its red is a named
// mutation of requestRecord.ts, never a revert. Expected values come from r11 point 5.1 (a), (b), (e).
import type { ReactNode } from 'react'
import { act, cleanup, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter, Navigate, Route, Routes } from 'react-router'
import { afterAll, afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { AuthProvider, useAuth } from '../../contexts/AuthContext'
import { useCalendarToday } from '../../contexts/CalendarContext'
import { RequireAuth } from '../../components/guards/RequireAuth'
import { apiClient } from '../../lib/api'
import { createLoginKeeper, type LoginKeeper } from '../loginKeeper'
import { installRequestRecorder, type RequestRecorder } from '../requestRecord'
import { storeLogin } from '../storedLogin'

interface Call {
  url: string
  init: RequestInit
  answer(res: Response): void
}

const originalFetch = window.fetch
const originalLocation = Object.getOwnPropertyDescriptor(window, 'location')!
const reload = vi.fn()
let calls: Call[]
let keeper: LoginKeeper
let recorder: RequestRecorder

/** A JWT the app decodes; a random tail makes two logins of one person differ. */
function jwt(sub: string, expInSeconds = 3600): string {
  const now = Math.floor(Date.now() / 1000)
  const payload = { sub, role: 'medarbejder', agreement_code: 'AC', org_id: 'STY01', scopes: '[]', exp: now + expInSeconds, iat: now }
  return `header.${btoa(JSON.stringify(payload))}.${Math.random().toString(36).slice(2)}`
}

const storedToken = () => localStorage.getItem('statstid_token')
const authOf = (c: Call) => new Headers(c.init.headers).get('Authorization')
const to = (path: string) => calls.filter(c => c.url === path)
const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status })
const SAVE = '/api/skema/e1/save'
const CALENDAR = '/api/calendar/today'
const LOGIN = '/api/auth/login'

/** The renewal's `n`-th login request (0-based) is answered with `token`, as the same person. */
async function renewTo(token: string, n: number) {
  const done = keeper.renewNow()
  await waitFor(() => expect(to(LOGIN)).toHaveLength(n + 1))
  to(LOGIN)[n].answer(json({ token, employeeId: 'emp001', role: 'medarbejder' }))
  await done
}

function fakeFetch(url: RequestInfo | URL, init?: RequestInit): Promise<Response> {
  return new Promise<Response>(resolve => { calls.push({ url: String(url), init: init ?? {}, answer: resolve }) })
}

function LoginRouteElement() {
  const { isAuthenticated } = useAuth()
  return isAuthenticated ? <Navigate to="/protected" replace /> : <div>LOGIN PAGE</div>
}

function renderApp(children: ReactNode) {
  return render(
    <AuthProvider>
      <MemoryRouter initialEntries={['/protected']}>
        <Routes>
          <Route path="login" element={<LoginRouteElement />} />
          <Route element={<RequireAuth />}>
            <Route path="protected" element={children} />
          </Route>
        </Routes>
      </MemoryRouter>
    </AuthProvider>,
  )
}

function TodayProbe() {
  return <div data-testid="today">{useCalendarToday()}</div>
}

beforeEach(() => {
  calls = []
  reload.mockReset()
  // The wrapper reads `window.location.origin`; without it neither the hold nor the guard acts.
  Object.defineProperty(window, 'location', { value: { origin: 'http://localhost', reload }, writable: true, configurable: true })
  window.fetch = fakeFetch as typeof fetch
  keeper = createLoginKeeper()
  recorder = installRequestRecorder(keeper)
})

afterEach(() => {
  cleanup()
  keeper.stop()
  recorder.remove()
  window.fetch = originalFetch
  localStorage.clear()
})

afterAll(() => {
  Object.defineProperty(window, 'location', originalLocation)
})

describe('the resend of a replaced login\'s 401', () => {
  /**
   * Kind N. Red conditions: M-J (the resend starts its own renewal instead of joining the pending one):
   * a second login request.
   */
  it('a resend joins a renewal that is already pending: no second login request, and it goes out with its result', async () => {
    const A = jwt('emp001'), ended = jwt('emp001', -10), D = jwt('emp001')
    storeLogin(A, 'emp001', 'medarbejder')
    const result = apiClient.post(SAVE, { value: 7.4 })
    await waitFor(() => expect(to(SAVE)).toHaveLength(1))
    await renewTo(ended, 0) // the stored login is B, and B has ended

    const pending = keeper.renewNow() // a renewal is already running (login request 1)
    await waitFor(() => expect(to(LOGIN)).toHaveLength(2))
    to(SAVE)[0].answer(json({}, 401)) // A's late 401: the resend must wait for that renewal
    await act(async () => { await Promise.resolve() })
    await waitFor(() => expect(to(LOGIN)).toHaveLength(2))
    expect(to(LOGIN)).toHaveLength(2) // joined, not a third request
    expect(to(SAVE)).toHaveLength(1)

    to(LOGIN)[1].answer(json({ token: D, employeeId: 'emp001', role: 'medarbejder' }))
    await pending
    await waitFor(() => expect(to(SAVE)).toHaveLength(2))
    expect(authOf(to(SAVE)[1])).toBe(`Bearer ${D}`)
    to(SAVE)[1].answer(json({ saved: true }))
    expect(await result).toEqual({ ok: true, data: { saved: true } })
  })

  /**
   * Kind N. Red conditions: R1 (the resend's own 401 is not given the verdict): the stale 401 reaches
   * `handle401`, which removes C and reloads.
   */
  it('its own 401, for a login replaced meanwhile, ends as an ordinary failure: nothing cleared, no reload, no third request (apiClient)', async () => {
    const A = jwt('emp001'), B = jwt('emp001'), C = jwt('emp001')
    storeLogin(A, 'emp001', 'medarbejder')
    const result = apiClient.post(SAVE, { value: 7.4 })
    await waitFor(() => expect(to(SAVE)).toHaveLength(1))

    await renewTo(B, 0)
    to(SAVE)[0].answer(json({}, 401))
    await waitFor(() => expect(to(SAVE)).toHaveLength(2))
    expect(authOf(to(SAVE)[1])).toBe(`Bearer ${B}`)

    await renewTo(C, 1) // B is replaced by C before the resend's answer returns
    to(SAVE)[1].answer(json({}, 401))

    expect(await result).toMatchObject({ ok: false, status: 0 })
    expect(reload).not.toHaveBeenCalled()
    expect(storedToken()).toBe(C)
    expect(to(SAVE)).toHaveLength(2)
  })

  /** Kind N. Red conditions: R1 — the stale 401 ends the session through the first read's logout. */
  it('its own 401, for a login replaced meanwhile, does not end the session on the first calendar read', async () => {
    const A = jwt('emp001'), B = jwt('emp001'), C = jwt('emp001')
    storeLogin(A, 'emp001', 'medarbejder')
    renderApp(<TodayProbe />)
    await waitFor(() => expect(to(CALENDAR)).toHaveLength(1))

    await renewTo(B, 0)
    await act(async () => { to(CALENDAR)[0].answer(json({}, 401)) })
    await waitFor(() => expect(to(CALENDAR)).toHaveLength(2))
    expect(authOf(to(CALENDAR)[1])).toBe(`Bearer ${B}`)

    await renewTo(C, 1)
    await act(async () => { to(CALENDAR)[1].answer(json({}, 401)) })
    await act(async () => { await Promise.resolve() })

    expect(screen.queryByText('LOGIN PAGE')).toBeNull()
    expect(storedToken()).toBe(C)
    expect(reload).not.toHaveBeenCalled()
    expect(to(CALENDAR)).toHaveLength(2)
  })

  /**
   * Kind N. Red conditions: R2 (the resend does not pass the hold): it goes out at once with the
   * ended login B.
   */
  it('is held while the login to send with has ended, and goes out with the renewed login, never the ended one', async () => {
    const A = jwt('emp001'), ended = jwt('emp001', -10), D = jwt('emp001')
    storeLogin(A, 'emp001', 'medarbejder')
    const result = apiClient.post(SAVE, { value: 7.4 })
    await waitFor(() => expect(to(SAVE)).toHaveLength(1))

    await renewTo(ended, 0) // the stored login has since ended
    to(SAVE)[0].answer(json({}, 401))
    await waitFor(() => expect(to(LOGIN)).toHaveLength(2)) // the resend started a renewal
    expect(to(SAVE)).toHaveLength(1) // and waits for it

    to(LOGIN)[1].answer(json({ token: D, employeeId: 'emp001', role: 'medarbejder' }))
    await waitFor(() => expect(to(SAVE)).toHaveLength(2))
    expect(authOf(to(SAVE)[1])).toBe(`Bearer ${D}`)
    to(SAVE)[1].answer(json({ saved: true }))

    expect(await result).toEqual({ ok: true, data: { saved: true } })
    expect(storedToken()).toBe(D)
    expect(reload).not.toHaveBeenCalled()
  })
})
