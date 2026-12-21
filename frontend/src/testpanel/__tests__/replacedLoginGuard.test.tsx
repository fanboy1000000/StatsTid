// The guard against a replaced login's late 401 (guarantee (e) of the test panel's login keeper),
// tested from outside: the app's real request functions (`apiClient`), the real `AuthProvider` and the
// real `RequireAuth` with its calendar hook, with the panel's request wrapper and guard installed over a
// fake `fetch`. A test of the panel module alone could pass while the app still wipes the login: the harm
// is done by `handle401` (lib/api.ts) and by the first calendar read's logout (RequireAuth.tsx), not
// by the panel.
//
// Kind N for every case (AC-3, S151): each names code this sprint creates (the guard), so its red is a
// named mutation of the guard, never a revert. Expected values come from r11 point 5.1 (e) and
// AC-3's guard cases 1-4, not from a run.
//
// Every login's `exp` is far beyond the keeper's margin, so nothing is held here (the hold has its own
// cases in loginKeeper.test.tsx). The renewal to B is called directly (`keeper.renewNow()`), never by
// advancing an hour. Real timers: nothing is advanced, so the calendar read's 10-second limit
// (useCalendarBootstrap.ts REQUEST_TIMEOUT_MS) is never reached; case 2 delivers the 401 and the
// resend's answer within a few milliseconds.
import type { ReactNode } from 'react'
import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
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

/** A JWT the app decodes: `sub` is the person, `iat` and a random tail make two logins of one person differ. */
function jwt(sub: string): string {
  const now = Math.floor(Date.now() / 1000)
  const payload = { sub, role: 'medarbejder', agreement_code: 'AC', org_id: 'STY01', scopes: '[]', exp: now + 3600, iat: now }
  return `header.${btoa(JSON.stringify(payload))}.${Math.random().toString(36).slice(2)}`
}

const A = jwt('emp001')
const B = jwt('emp001')
const C = jwt('emp002')

const storedToken = () => localStorage.getItem('statstid_token')
const authOf = (c: Call) => new Headers(c.init.headers).get('Authorization')
const to = (path: string) => calls.filter(c => c.url === path)
const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status })
const DAY = { today: '2026-03-15', secondsUntilNextMidnight: 3600 }
const SAVE = '/api/skema/e1/save'
const CALENDAR = '/api/calendar/today'

/** The login is renewed to `token` as the same person, by calling the renewal directly. */
async function renewTo(token: string) {
  const done = keeper.renewNow()
  await waitFor(() => expect(to('/api/auth/login')).toHaveLength(1))
  to('/api/auth/login')[0].answer(json({ token, employeeId: 'emp001', role: 'medarbejder' }))
  await done
}

/** The fake `fetch`: every request waits for the test to answer it, except a second request to an
    address once `repeatAnswer` is set: that one is answered at once. So a resend that should not happen
    (or, with the guard off, one that does not happen) fails an assertion on what the app did, instead
    of hanging until the test's timeout. */
let repeatAnswer: (() => Response) | null = null
function fakeFetch(url: RequestInfo | URL, init?: RequestInit): Promise<Response> {
  return new Promise<Response>(resolve => {
    const repeat = repeatAnswer !== null && calls.some(c => c.url === String(url))
    calls.push({ url: String(url), init: init ?? {}, answer: resolve })
    if (repeat) resolve(repeatAnswer!())
  })
}

/** Ends the session the way "Log ud" does: the app's own `logout()`. */
function LogUd() {
  const { logout } = useAuth()
  return <button onClick={logout}>Log ud</button>
}

function TodayProbe() {
  return <div data-testid="today">{useCalendarToday()}</div>
}

/** The app's route table in miniature: `/login` bounces back while still authenticated (App.tsx), so
    "LOGIN PAGE" shows only when the session really ended. */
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

beforeEach(() => {
  calls = []
  repeatAnswer = null
  reload.mockReset()
  // The wrapper reads `window.location.origin`; a location without it makes the request unreadable and
  // neither the hold nor the guard acts.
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

describe('guard (e): a replaced login\'s 401, through the app\'s real request functions and RequireAuth', () => {
  /**
   * Kind N. Red conditions: MR-2 (the guard switched off: every 401 passes) — the 401 reaches
   * `handle401`, which removes B and reloads.
   */
  it('case 1: an ordinary request that left with A, answered 401 after the renewal to B, is sent again with B and the caller sees only the final answer', async () => {
    repeatAnswer = () => json({ saved: true })
    storeLogin(A, 'emp001', 'medarbejder')
    const result = apiClient.post(SAVE, { value: 7.4 })
    await waitFor(() => expect(to(SAVE)).toHaveLength(1))
    expect(authOf(to(SAVE)[0])).toBe(`Bearer ${A}`)

    await renewTo(B)
    expect(storedToken()).toBe(B)

    to(SAVE)[0].answer(json({}, 401))
    const final = await result

    expect(reload).not.toHaveBeenCalled()
    expect(storedToken()).toBe(B)
    expect(to(SAVE)).toHaveLength(2)
    expect(authOf(to(SAVE)[1])).toBe(`Bearer ${B}`)
    expect(to(SAVE)[1].init.body).toBe(to(SAVE)[0].init.body)
    expect(final).toEqual({ ok: true, data: { saved: true } })
  })

  /**
   * Kind N. Red conditions: MR-2 — the 401 on the first calendar read ends the session through
   * `logout()` (login page, nothing stored).
   */
  it('case 2: the first calendar read that left with A, answered 401 after the renewal to B, is sent again with B; the session is not ended and the app renders', async () => {
    repeatAnswer = () => json(DAY)
    storeLogin(A, 'emp001', 'medarbejder')
    renderApp(<TodayProbe />)
    await waitFor(() => expect(to(CALENDAR)).toHaveLength(1))
    expect(authOf(to(CALENDAR)[0])).toBe(`Bearer ${A}`)

    await renewTo(B)

    await act(async () => { to(CALENDAR)[0].answer(json({}, 401)) })
    // Whichever screen the app settles on: the app, the error screen or the login page.
    await waitFor(() => expect(screen.queryByTestId('today') ?? screen.queryByText('LOGIN PAGE') ?? screen.queryByText('Dags dato kunne ikke hentes')).not.toBeNull())

    expect(screen.queryByText('LOGIN PAGE')).toBeNull()
    expect(screen.queryByText('Dags dato kunne ikke hentes')).toBeNull()
    expect(screen.getByTestId('today')).toHaveTextContent('2026-03-15')
    expect(storedToken()).toBe(B)
    expect(reload).not.toHaveBeenCalled()
    expect(to(CALENDAR)).toHaveLength(2)
    expect(authOf(to(CALENDAR)[1])).toBe(`Bearer ${B}`)
  })

  /**
   * Kind N (controls: today's behaviour must stay). Red conditions: the guard treating every 401 as a
   * replaced login's, even one that carried the stored login (named mutation MR-C3: the early
   * `carried === stored` pass removed from `answer401`).
   */
  describe('case 3: a 401 to a request that carried the stored login is handled as today', () => {
    it('(i) an ordinary request: the login is cleared and the page reloads', async () => {
      repeatAnswer = () => json({ resent: true })
      storeLogin(B, 'emp001', 'medarbejder')
      const result = apiClient.post(SAVE, { value: 7.4 })
      await waitFor(() => expect(to(SAVE)).toHaveLength(1))
      expect(authOf(to(SAVE)[0])).toBe(`Bearer ${B}`)

      to(SAVE)[0].answer(json({}, 401))

      expect(await result).toMatchObject({ ok: false, status: 401 })
      expect(storedToken()).toBeNull()
      expect(reload).toHaveBeenCalledTimes(1)
      expect(to(SAVE)).toHaveLength(1)
    })

    it('(ii) the first calendar read: the session ends, the login page shows, nothing is stored', async () => {
      repeatAnswer = () => json({ resent: true })
      storeLogin(B, 'emp001', 'medarbejder')
      renderApp(<TodayProbe />)
      await waitFor(() => expect(to(CALENDAR)).toHaveLength(1))
      expect(authOf(to(CALENDAR)[0])).toBe(`Bearer ${B}`)

      await act(async () => { to(CALENDAR)[0].answer(json({}, 401)) })

      await waitFor(() => expect(screen.getByText('LOGIN PAGE')).toBeInTheDocument())
      expect(storedToken()).toBeNull()
      expect(to(CALENDAR)).toHaveLength(1)
    })
  })

  /**
   * Kind N. Red conditions: (i) the resend also running when no login is stored, with the login the
   * request carried (named mutation MR-C4i); (ii) MR-3 (the resend also running when another
   * person's login is stored).
   */
  describe('case 4: a replaced login\'s 401 with no login or another person\'s stored sends nothing again', () => {
    async function leaveWithA() {
      repeatAnswer = () => json({ resent: true })
      storeLogin(A, 'emp001', 'medarbejder')
      const view = render(
        <AuthProvider>
          <LogUd />
        </AuthProvider>,
      )
      const result = apiClient.post(SAVE, { value: 7.4 })
      await waitFor(() => expect(to(SAVE)).toHaveLength(1))
      expect(authOf(to(SAVE)[0])).toBe(`Bearer ${A}`)
      return { view, result }
    }

    async function expectOrdinaryFailure(result: ReturnType<typeof apiClient.post>, stored: string | null) {
      to(SAVE)[0].answer(json({}, 401))
      expect(await result).toMatchObject({ ok: false, status: 0 })
      expect(to(SAVE)).toHaveLength(1)
      expect(storedToken()).toBe(stored)
      expect(reload).not.toHaveBeenCalled()
    }

    it('(i) after "Log ud"', async () => {
      const { result } = await leaveWithA()
      fireEvent.click(screen.getByRole('button', { name: 'Log ud' }))
      expect(storedToken()).toBeNull()
      await expectOrdinaryFailure(result, null)
    })

    it('(ii) with another person\'s login stored', async () => {
      const { result } = await leaveWithA()
      storeLogin(C, 'emp002', 'medarbejder')
      await expectOrdinaryFailure(result, C)
    })
  })
})
