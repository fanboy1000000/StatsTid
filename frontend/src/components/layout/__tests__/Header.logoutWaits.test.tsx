// QUAL-302 / AC-3b (S151, TASK-15111-T) — "Log ud" waits for the page's saves.
//
// WHAT THIS PINS. The month grid saves a typed value one second after the typing stops. "Log ud"
// must therefore do what "Godkend måned" does before it sends: send every waiting save, wait (at
// most 15 seconds, for all of them together) for the answers, and only then remove the login. If a
// save during the wait failed, was refused (422) or never answered, the login is kept, the page
// says "Ikke alt er gemt" and offers "Log ud alligevel" or "Bliv på siden".
//
// THE PRODUCT PATH. The app shell's real `Header` and the real `SkemaPage`, under the REAL
// `AuthProvider` (never a mocked `useAuth`), with `fetch` faked at the boundary and fake timers.
// `Shell` below stands in for `RequireAuth`'s redirect: while the login is stored it shows Header +
// page, otherwise a "LOGIN PAGE" marker, so the page UNMOUNTS when the login goes, as it does in the
// app (an unmounting page sends its waiting saves at once, with whatever login is stored then). The
// fake server answers 401 to a request without the stored login, as the real one does. The file
// imports no module the sprint creates: it compiles and runs on today's code, so every red below is
// an assertion.
//
// KINDS. F = fails on today's code; R = pins behaviour that must not change (green today).
// Every F case asserts FIRST, right after the click, that the login is still stored: today's
// `logout` removes it at once, so each F case fails there by an `expect`, never by a query on a page
// that has already gone.
//
// ANSWERS THE FAKE SERVER GIVES (the page's own rule): saved = 200; refused = 422 (the page undoes
// the value and shows the reason); failed = any other failure (500, a network error); unanswered =
// a request the test never settles ('hold').
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { screen, fireEvent, act, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { renderWithCalendar } from '../../../test/renderWithCalendar'
import { AuthProvider, useAuth } from '../../../contexts/AuthContext'
import { Header } from '../Header'
import { SkemaPage } from '../../../pages/SkemaPage'
import type { SkemaMonthData } from '../../../types'
import { MONTH_TOKEN } from '../../../test/skemaMonthFixtures'

const TOKEN_KEY = 'statstid_token'
const USER_KEY = 'statstid_user'

/** A structurally valid JWT that `lib/jwt.ts` decodes; its expiry is far in the future. */
function fakeJwt(): string {
  const payload = {
    sub: 'emp001',
    role: 'Employee',
    agreement_code: 'AC',
    org_id: 'STY01',
    scopes: '[]',
    exp: 4102444800,
    iat: 1700000000,
  }
  return `header.${btoa(JSON.stringify(payload))}.sig`
}
const TOKEN = fakeJwt()

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

// A save that is answered 401 reloads the page (`api.ts` handle401); keep jsdom from navigating.
const mockReload = vi.fn()
Object.defineProperty(window, 'location', { value: { reload: mockReload }, writable: true })

const drift = { projectId: 'p-drift', projectCode: 'DRIFT', projectName: 'Drift & support', sortOrder: 0 }
const VACATION = { type: 'VACATION', label: 'Ferie', fullDayOnly: false }

function dailyNorm() {
  const out: { date: string; hours: number | null }[] = []
  for (let d = 1; d <= 31; d++) {
    const date = `2026-03-${String(d).padStart(2, '0')}`
    const dow = new Date(date + 'T00:00:00').getDay()
    out.push({ date, hours: dow === 0 || dow === 6 ? 0 : 7.4 })
  }
  return out
}

// March 2026: DRIFT 3 h on the 5th, vacation 7,4 h on the 6th, work time 08:00-16:00 on the 2nd.
// The days used for typing (10, 11, 12) are weekdays with nothing stored.
function makeMonth(): SkemaMonthData {
  return {
    year: 2026,
    month: 3,
    monthToken: MONTH_TOKEN,
    daysInMonth: 31,
    projects: [drift],
    absenceTypes: [VACATION],
    entries: [{ date: '2026-03-05', projectCode: 'DRIFT', hours: 3 }],
    absences: [{ date: '2026-03-06', absenceType: 'VACATION', hours: 7.4, feriedage: 1, creditedHours: 7.4 }],
    approval: null,
    employeeDeadline: '2026-04-05',
    managerDeadline: '2026-04-10',
    workTime: [{ date: '2026-03-02', intervals: [{ start: '08:00', end: '16:00', invalid: false }] }],
    dailyNorm: dailyNorm(),
    rowPreferences: { configured: true, projects: [drift], absenceTypes: [{ ...VACATION, sortOrder: 0 }] },
    catalogs: { projects: [drift], absenceTypes: [VACATION] },
    boundaryWorkTime: [],
    fullDayNormAtMonthEnd: 7.4,
    consumptionBasis: [],
    minimumRest: [],
    days: dailyNorm().map(({ date, hours }) => ({ date, plannedHours: hours, closureDay: false, customaryDay: false, customaryDayHours: 0, onFlexScheme: true, flexDailyCreditCapHours: null })),
  }
}

const summary = {
  employeeId: 'emp001', year: 2026, month: 3, flexBalance: 0, flexBalanceMonth: '2026-02', flexDelta: 0,
  vacationDaysUsed: 0, vacationDaysEntitlement: 25, normHoursExpected: 162.8, normHoursActual: 0,
  overtimeHours: 0, agreementCode: 'AC', hasMerarbejde: true, entitlements: [], overtimeBalance: null,
}

type SaveBody = {
  entries: { date: string; projectCode: string; hours: number }[] | null
  absences: { date: string; absenceType: string; hours: number }[] | null
  workTime: { date: string; intervals: { start: string; end: string }[] }[] | null
}

/** What the fake server does with a save: answer at once, or 'hold' it until the test settles it. */
type Answer = 200 | 422 | 500 | 'network'
type Decision = Answer | 'hold'

interface SaveCall {
  index: number
  body: SaveBody
  /** The Authorization header the page sent, or null when it sent none. */
  auth: string | null
  /** The answer given so far (null while unanswered). */
  answered: Answer | null
  /** Answer a held save. */
  settle: (answer: Answer) => void
}

let calls: SaveCall[]
/** Decides, per save as it reaches the server, whether to answer at once or hold. */
let policy: (call: SaveCall) => Decision
let sendPosts: string[]

function json(body: unknown, status = 200) {
  return { ok: status >= 200 && status < 300, status, headers: new Headers(), json: async () => body, text: async () => JSON.stringify(body) }
}

const REFUSAL = { error: 'absence_type_not_eligible', absenceType: 'DRIFT', date: '2026-03-10', message: 'Kan ikke gemmes.' }

function answerOf(a: Answer) {
  if (a === 422) return json(REFUSAL, 422)
  if (a === 500) return json({ error: 'boom' }, 500)
  return json({}, 200)
}

beforeEach(() => {
  calls = []
  sendPosts = []
  policy = () => 'hold'
  mockReload.mockReset()
  localStorage.clear()
  localStorage.setItem(TOKEN_KEY, TOKEN)
  localStorage.setItem(USER_KEY, JSON.stringify({ employeeId: 'emp001', role: 'Employee' }))
  mockFetch.mockReset()
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    const method = init?.method ?? 'GET'
    if (url.includes('/api/skema/emp001/month')) return json(makeMonth())
    if (url.includes('/api/balance/emp001/summary')) return json(summary)
    if (url.includes('/api/compliance/')) return json({ ruleId: 'EU_WTD', employeeId: 'emp001', success: true, violations: [], warnings: [] })
    if (url.includes('/api/approval/send') && method === 'POST') {
      sendPosts.push(url)
      return json({ periodId: 'per-1', status: 'EMPLOYEE_APPROVED' })
    }
    if (url.includes('/api/skema/emp001/save') && method === 'POST') {
      const headers = (init?.headers ?? {}) as Record<string, string>
      const auth = headers['Authorization'] ?? null
      return new Promise((resolve, reject) => {
        const call: SaveCall = {
          index: calls.length,
          body: JSON.parse(String(init?.body)),
          auth,
          answered: null,
          settle: (answer) => {
            call.answered = answer
            // A request without the stored login is refused as the server refuses it.
            if (auth !== `Bearer ${TOKEN}`) resolve(json({ error: 'unauthorized' }, 401))
            else if (answer === 'network') reject(new TypeError('Failed to fetch'))
            else resolve(answerOf(answer))
          },
        }
        calls.push(call)
        const decision = policy(call)
        if (decision !== 'hold') call.settle(decision)
      })
    }
    return json({})
  })
})

afterEach(() => {
  vi.useRealTimers()
})

/** Stands in for RequireAuth's redirect: the page and header are mounted only while logged in. */
function Shell() {
  const { isAuthenticated } = useAuth()
  if (!isAuthenticated) return <p>LOGIN PAGE</p>
  return (
    <>
      <Header />
      <SkemaPage />
    </>
  )
}

async function renderLoaded() {
  const r = renderWithCalendar(
    '2026-03-15',
    <MemoryRouter initialEntries={['/tid/registrering?year=2026&month=3']}>
      <AuthProvider>
        <Shell />
      </AuthProvider>
    </MemoryRouter>,
  )
  await screen.findByText('Drift & support')
  await screen.findByLabelText('Ferie dag 6')
  return r
}

async function openDay(date: string) {
  fireEvent.click(await screen.findByRole('button', { name: `Registrér arbejdstid ${date}` }))
  return screen.findByRole('dialog', { name: /^Registrér tid/ })
}

/** Let promises and the timers due within `ms` of fake time run. */
async function advance(ms: number) {
  await act(async () => { await vi.advanceTimersByTimeAsync(ms) })
}

/** Type a project-hours value into a grid cell (fake timers on); the autosave is one second away. */
function typeCell(day: number, value: string) {
  const input = screen.getByLabelText(`Drift & support dag ${day}`) as HTMLInputElement
  fireEvent.change(input, { target: { value } })
  fireEvent.blur(input)
}

/** Type a cell and let its one-second autosave go: the save is now under way (or queued). */
async function typeCellAndSend(day: number, value: string) {
  typeCell(day, value)
  await advance(1100)
}

function clickLogOut() {
  fireEvent.click(screen.getByRole('button', { name: 'Log ud' }))
}

const storedToken = () => localStorage.getItem(TOKEN_KEY)
const notice = () => screen.queryByRole('dialog', { name: 'Ikke alt er gemt' })
const loginPage = () => screen.queryByText('LOGIN PAGE')
const sentHours = (hours: number) => calls.filter((c) => (c.body.entries ?? []).some((e) => e.hours === hours))

describe('"Log ud" waits for the page\'s saves (QUAL-302, AC-3b)', () => {
  // Kind F. Red conditions: today `logout` removes the login at once, so with a save under way and
  // one waiting the stored login is gone right after the click (first expect) and the waiting save
  // leaves without it.
  it('logout removes the login only after the page\'s saves have answered', async () => {
    await renderLoaded()
    vi.useFakeTimers()
    await typeCellAndSend(10, '4') // save 0 under way, held
    typeCell(11, '2') // typed within the second before the click: still waiting on its timer

    clickLogOut()
    expect(storedToken()).toBe(TOKEN)
    await advance(0)
    expect(storedToken()).toBe(TOKEN)

    calls[0].settle(200)
    await advance(0)
    // The waiting save has now been sent (with the login) and is unanswered: the login stays.
    expect(calls).toHaveLength(2)
    expect(storedToken()).toBe(TOKEN)
    expect(loginPage()).toBeNull()

    calls[1].settle(200)
    await advance(0)
    expect(storedToken()).toBeNull()
    expect(loginPage()).not.toBeNull()
    expect(notice()).toBeNull()
    expect(calls.every((c) => c.auth === `Bearer ${TOKEN}`)).toBe(true)
    expect(mockReload).not.toHaveBeenCalled()
  })

  // Kind F. Red conditions: the login is removed at the click (first expect); no notice, no choice.
  it('a save that fails during the wait keeps the login and shows the notice; "Log ud alligevel" then logs out', async () => {
    policy = (c) => (c.index === 0 ? 'hold' : 500)
    await renderLoaded()
    vi.useFakeTimers()
    await typeCellAndSend(10, '4')

    clickLogOut()
    expect(storedToken()).toBe(TOKEN)

    calls[0].settle(500)
    await advance(0)
    expect(storedToken()).toBe(TOKEN)
    const dialog = screen.getByRole('dialog', { name: 'Ikke alt er gemt' })
    expect(loginPage()).toBeNull()

    fireEvent.click(within(dialog).getByRole('button', { name: 'Log ud alligevel' }))
    await advance(0)
    expect(storedToken()).toBeNull()
    expect(loginPage()).not.toBeNull()
  })

  // Kind F. Red conditions: the login is removed at the click (first expect).
  it('a save refused during the wait keeps the login and shows the notice', async () => {
    policy = (c) => (c.index === 0 ? 'hold' : 200)
    await renderLoaded()
    vi.useFakeTimers()
    await typeCellAndSend(10, '4')

    clickLogOut()
    expect(storedToken()).toBe(TOKEN)

    calls[0].settle(422)
    await advance(0)
    expect(storedToken()).toBe(TOKEN)
    expect(screen.getByRole('dialog', { name: 'Ikke alt er gemt' })).toBeInTheDocument()
    expect(loginPage()).toBeNull()
  })

  // Kind F. Red conditions: the login is removed at the click (first expect), long before 15 s.
  it('a save unanswered for 15 seconds keeps the login and shows the notice', async () => {
    await renderLoaded()
    vi.useFakeTimers()
    await typeCellAndSend(10, '4') // held, never answered

    clickLogOut()
    expect(storedToken()).toBe(TOKEN)

    await advance(14_000)
    expect(storedToken()).toBe(TOKEN)
    expect(notice()).toBeNull()

    await advance(1_500)
    expect(storedToken()).toBe(TOKEN)
    expect(screen.getByRole('dialog', { name: 'Ikke alt er gemt' })).toBeInTheDocument()
    expect(loginPage()).toBeNull()
  })

  // Kind R (MF-5). Red conditions: a "Log ud" that always waits (say 1,5 s) leaves the login stored
  // right after the click.
  it('nothing pending: logs out at once, with no wait', async () => {
    await renderLoaded()
    vi.useFakeTimers()

    clickLogOut()
    await advance(0)
    expect(storedToken()).toBeNull()
    expect(loginPage()).not.toBeNull()
    expect(notice()).toBeNull()
    expect(calls).toHaveLength(0)
  })

  // Kind F. Red conditions: the login is removed at the click (first expect). The lock is read
  // through the page: while waiting, a value typed (if the input is still there) is never sent;
  // after "Bliv på siden" the input is back and a new value is saved with the login.
  it('typing during the wait changes nothing; "Bliv på siden" restores editing', async () => {
    policy = (c) => (c.index === 0 ? 'hold' : 500)
    await renderLoaded()
    vi.useFakeTimers()
    await typeCellAndSend(10, '4')
    typeCell(11, '2')

    clickLogOut()
    expect(storedToken()).toBe(TOKEN)

    // Typing attempted during the wait.
    const attempt = screen.queryByLabelText('Drift & support dag 12') as HTMLInputElement | null
    if (attempt) fireEvent.change(attempt, { target: { value: '9' } })
    await advance(1100)
    expect(sentHours(9)).toHaveLength(0)

    calls[0].settle(500)
    await advance(0)
    const dialog = screen.getByRole('dialog', { name: 'Ikke alt er gemt' })
    expect(storedToken()).toBe(TOKEN)
    expect(sentHours(9)).toHaveLength(0)

    policy = () => 200
    fireEvent.click(within(dialog).getByRole('button', { name: 'Bliv på siden' }))
    await advance(0)
    expect(notice()).toBeNull()
    expect(storedToken()).toBe(TOKEN)
    expect(sentHours(9)).toHaveLength(0)

    // Editing is back: a new value is saved, with the login.
    typeCell(12, '7')
    await advance(1100)
    expect(sentHours(7)).toHaveLength(1)
    expect(sentHours(7)[0].auth).toBe(`Bearer ${TOKEN}`)
  })

  // Kind F. Red conditions: the login is removed at the click (first expect).
  it('two saves under way at the click, the first fails and the second succeeds: the logout still stops', async () => {
    policy = (c) => (c.index < 2 ? 'hold' : 200)
    await renderLoaded()
    vi.useFakeTimers()
    await typeCellAndSend(10, '4') // save 0, held
    await typeCellAndSend(11, '2') // save 1, queued behind save 0

    clickLogOut()
    expect(storedToken()).toBe(TOKEN)

    calls[0].settle(500)
    await advance(0)
    expect(calls.length).toBeGreaterThanOrEqual(2)
    calls[1].settle(200)
    await advance(0)

    expect(storedToken()).toBe(TOKEN)
    expect(screen.getByRole('dialog', { name: 'Ikke alt er gemt' })).toBeInTheDocument()
    expect(loginPage()).toBeNull()
  })

  // Kind F, because the click comes while the correction's save still waits (MF-4). Red conditions:
  // the login is removed at the click (first expect), so the correction is sent without it.
  it('refused and corrected before the click: the logout proceeds and the corrected value is saved with the login', async () => {
    await renderLoaded()
    vi.useFakeTimers()
    await typeCellAndSend(10, '4') // save 0
    calls[0].settle(422) // refused before the click: the page puts the stored value back
    await advance(0)
    typeCell(10, '5') // the correction, typed within the second before the click

    clickLogOut()
    expect(storedToken()).toBe(TOKEN)
    await advance(0)
    expect(storedToken()).toBe(TOKEN)

    expect(sentHours(5)).toHaveLength(1)
    sentHours(5)[0].settle(200)
    await advance(0)

    // The earlier refusal does not stop the logout; the correction went out with the login.
    expect(storedToken()).toBeNull()
    expect(loginPage()).not.toBeNull()
    expect(notice()).toBeNull()
    expect(sentHours(5)[0].auth).toBe(`Bearer ${TOKEN}`)
    expect(sentHours(5)[0].answered).toBe(200)
    expect(mockReload).not.toHaveBeenCalled()
  })

  // Kind R (MF-4). Red conditions: a "Log ud" that reports any refusal since the page opened keeps
  // the login and shows the notice.
  it('refused before the click and never corrected: the logout proceeds', async () => {
    await renderLoaded()
    vi.useFakeTimers()
    await typeCellAndSend(10, '4')
    calls[0].settle(422)
    await advance(0)

    clickLogOut()
    await advance(0)
    expect(storedToken()).toBeNull()
    expect(loginPage()).not.toBeNull()
    expect(notice()).toBeNull()
    expect(calls).toHaveLength(1)
  })

  // Kind R (MF-3): a refused save does not wedge "send month". The press during which the typed value
  // was put back sends nothing and says so (S153 ruling 2); the next press sends.
  it('"send month" after a refused save: stopped that once, sent on the next press', async () => {
    await renderLoaded()
    vi.useFakeTimers()
    await typeCellAndSend(10, '4') // save 0, held

    fireEvent.click(screen.getByRole('button', { name: 'Godkend måned' }))
    await advance(0)
    expect(sendPosts).toHaveLength(0)

    calls[0].settle(422)
    await advance(0)
    expect(sendPosts).toHaveLength(0)
    expect(screen.getByText(/Måneden blev ikke sendt til godkendelse/)).toBeInTheDocument()

    fireEvent.click(screen.getByRole('button', { name: 'Godkend måned' }))
    await advance(0)
    expect(sendPosts).toHaveLength(1)
    expect(storedToken()).toBe(TOKEN)
  })

  // Kind F (MF-6). The ORDER is part of the case: the work-time save leaves first; "Log ud" is
  // pressed while the cell save still waits behind it; the work-time answer (422) comes before the
  // cell answer (200). Red conditions: the login is removed at the click (first expect).
  it('a work-time save refused while a cell save waits, the cell save then succeeding: the logout still stops', async () => {
    await renderLoaded()
    const drawer = await openDay('2026-03-02')
    vi.useFakeTimers()
    fireEvent.change(within(drawer).getByLabelText('Fra'), { target: { value: '09:00' } }) // work-time timer first
    typeCell(10, '4') // cell timer second
    await advance(1100)
    expect(calls).toHaveLength(1)
    expect(calls[0].body.workTime).not.toBeNull() // the work-time save left first; the cell save waits behind it

    clickLogOut()
    expect(storedToken()).toBe(TOKEN)

    calls[0].settle(422) // the work-time answer comes first
    await advance(0)
    expect(calls).toHaveLength(2)
    expect(calls[1].body.entries).not.toBeNull()
    calls[1].settle(200) // then the cell answer
    await advance(0)

    expect(storedToken()).toBe(TOKEN)
    expect(screen.getByRole('dialog', { name: 'Ikke alt er gemt' })).toBeInTheDocument()
  })

  // Kind F (MF-7). Red conditions: the login is removed at the click (first expect). One 15-second
  // deadline for both kinds of save: absent just before 15 s, present at 15 s (not at 30 s).
  it('a cell save and a work-time save both unanswered: the notice shows at 15 seconds, not 30', async () => {
    await renderLoaded()
    const drawer = await openDay('2026-03-02')
    vi.useFakeTimers()
    fireEvent.change(within(drawer).getByLabelText('Fra'), { target: { value: '09:00' } })
    typeCell(10, '4')
    await advance(1100) // both saves are under way or queued; neither is ever answered

    clickLogOut()
    expect(storedToken()).toBe(TOKEN)

    await advance(14_900)
    expect(storedToken()).toBe(TOKEN)
    expect(notice()).toBeNull()

    await advance(100)
    expect(storedToken()).toBe(TOKEN)
    expect(screen.getByRole('dialog', { name: 'Ikke alt er gemt' })).toBeInTheDocument()
  })

  // Kind F (MF-8). Red conditions: the login is removed at the click (first expect). Escape, like
  // the cross and the overlay, closes the notice through the Dialog's onOpenChange; it must release
  // the lock exactly as "Bliv på siden" does.
  it('closing the notice with Escape restores editing and keeps the login', async () => {
    policy = (c) => (c.index === 0 ? 'hold' : 500)
    await renderLoaded()
    vi.useFakeTimers()
    await typeCellAndSend(10, '4')

    clickLogOut()
    expect(storedToken()).toBe(TOKEN)

    calls[0].settle(500)
    await advance(0)
    const dialog = screen.getByRole('dialog', { name: 'Ikke alt er gemt' })

    policy = () => 200
    fireEvent.keyDown(dialog, { key: 'Escape', code: 'Escape' })
    await advance(0)
    expect(notice()).toBeNull()
    expect(storedToken()).toBe(TOKEN)
    expect(loginPage()).toBeNull()

    typeCell(12, '7')
    await advance(1100)
    expect(sentHours(7)).toHaveLength(1)
    expect(sentHours(7)[0].auth).toBe(`Bearer ${TOKEN}`)
  })
})
