// QUAL-302 (S151, TASK-15111, Step 5a cycle 1) — a save that TIMED OUT is still outstanding.
//
// After the 15-second notice the page stops waiting for an unanswered save, but the save has not
// settled: a later "Log ud" must wait for it again and show the notice again, never log out at once.
// Route A: "Log ud" -> notice at 15 s -> "Bliv på siden" -> "Log ud" again. Route B: a timed-out
// "Godkend måned", then a first "Log ud".
//
// MF-19 (the approval's own result ignored) is pinned by the 500 case.
// The last three cases (fix-up 2): a page ACTION under way at the click ("Godkend måned", a row-preference
// change) is waited for like a save, so its request leaves with the login. KIND F (red on ad91e4e2: the
// request left after logout, with no Authorization). Mutation (named): the action is not registered with
// the coordinated flush (trackAction does not add it).
//
// KIND F (red on 9547c0a6: the timed-out save left tracking, so the second "Log ud" answered
// "saved" and removed the login). Mutation (named): the unsettled record is cleared on timeout.
// Harness: the same product path as Header.logoutWaits.test.tsx (real AuthProvider, real Header and
// SkemaPage, fake fetch, fake timers); copied because that file exports nothing.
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
/** The project hours a save has stored; the month read holds them (PLAN-s157 K3: "Godkend måned"
    reads the month before it sends). */
let kept: Map<string, unknown>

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
  kept = new Map()
  policy = () => 'hold'
  mockReload.mockReset()
  localStorage.clear()
  localStorage.setItem(TOKEN_KEY, TOKEN)
  localStorage.setItem(USER_KEY, JSON.stringify({ employeeId: 'emp001', role: 'Employee' }))
  mockFetch.mockReset()
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    const method = init?.method ?? 'GET'
    if (url.includes('/api/skema/emp001/month')) {
      const month = makeMonth()
      const others = month.entries.filter((e) => !kept.has(`${e.projectCode}:${e.date}`))
      return json({ ...month, entries: [...others, ...kept.values()] })
    }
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
            else {
              if (answer === 200) for (const e of call.body.entries ?? []) kept.set(`${e.projectCode}:${e.date}`, e)
              resolve(answerOf(answer))
            }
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

describe('a save that timed out still counts as outstanding (QUAL-302)', () => {
  it('timeout -> "Bliv på siden" -> "Log ud": the login is kept and the notice comes again', async () => {
    await renderLoaded()
    vi.useFakeTimers()
    await typeCellAndSend(10, '4') // save 0 under way, never answered
    clickLogOut()
    await advance(15_000)
    const dialog = screen.getByRole('dialog', { name: 'Ikke alt er gemt' })
    fireEvent.click(within(dialog).getByRole('button', { name: 'Bliv på siden' }))
    await advance(0)
    expect(notice()).toBeNull()

    clickLogOut()
    await advance(0)
    expect(storedToken()).toBe(TOKEN)
    expect(loginPage()).toBeNull()
    await advance(14_000)
    expect(notice()).toBeNull()
    await advance(1_500)
    expect(notice()).not.toBeNull()
    expect(storedToken()).toBe(TOKEN)
  })

  it('a "Godkend måned" timeout, then "Log ud": the login is kept and the notice comes', async () => {
    await renderLoaded()
    vi.useFakeTimers()
    await typeCellAndSend(10, '4') // save 0 under way, never answered
    fireEvent.click(screen.getByRole('button', { name: 'Godkend måned' }))
    await advance(15_500) // the flush gives up; the month is not sent
    expect(sendPosts).toHaveLength(0)

    clickLogOut()
    await advance(0)
    expect(storedToken()).toBe(TOKEN)
    expect(loginPage()).toBeNull()
    await advance(15_500)
    expect(notice()).not.toBeNull()
    expect(storedToken()).toBe(TOKEN)
  })

  /** Holds every request whose url contains `part` (method `method`) until the test answers it. */
  function holdRequests(part: string, method: string) {
    const inner = mockFetch.getMockImplementation()!
    const auths: (string | null)[] = []
    const answers: ((status: number, body?: unknown) => void)[] = []
    mockFetch.mockImplementation((url: string, init?: RequestInit) => {
      if (url.includes(part) && (init?.method ?? 'GET') === method) {
        auths.push(((init?.headers ?? {}) as Record<string, string>)['Authorization'] ?? null)
        return new Promise((resolve) => { answers.push((status, body) => resolve(json(body ?? (status === 200 ? { periodId: 'per-1', status: 'EMPLOYEE_APPROVED' } : { error: 'boom' }), status))) })
      }
      return inner(url, init)
    })
    return { auths, answers }
  }
  const BEARER = `Bearer ${TOKEN}`

  it('"Godkend måned" pressed while a save is held, then "Log ud": the login is kept until the approval has answered, and the request carries it', async () => {
    const send = holdRequests('/api/approval/send', 'POST')
    await renderLoaded()
    vi.useFakeTimers()
    await typeCellAndSend(10, '4')
    fireEvent.click(screen.getByRole('button', { name: 'Godkend måned' }))
    await advance(0)
    clickLogOut()
    await advance(0)
    calls[0].settle(200)
    await advance(200)
    expect(send.auths).toEqual([BEARER])
    expect(storedToken()).toBe(TOKEN)
    send.answers[0](200)
    await advance(200)
    expect(storedToken()).toBeNull()
    expect(loginPage()).not.toBeNull()
    expect(notice()).toBeNull()
  })

  const SAVE_LINE = 'Nogle af dine seneste registreringer blev ikke gemt.'
  const APPROVE_LINE = 'Din måned er måske ikke sendt til godkendelse. Hvis du logger ud nu, kan afsendelsen gå tabt.'
  const ROWS_LINE = 'Din ændring af rækkerne blev ikke gemt. Hvis du logger ud nu, kan den gå tabt.'

  // Mutation (named, MF-21): the notice always shows the save line (kinds ignored).
  it('the same with the approval answering 500: the login is kept and the notice names the approval, not the registrations', async () => {
    const send = holdRequests('/api/approval/send', 'POST')
    await renderLoaded()
    vi.useFakeTimers()
    await typeCellAndSend(10, '4')
    fireEvent.click(screen.getByRole('button', { name: 'Godkend måned' }))
    await advance(0)
    clickLogOut()
    await advance(0)
    calls[0].settle(200)
    await advance(200)
    send.answers[0](500)
    await advance(200)
    expect(send.auths).toEqual([BEARER])
    expect(storedToken()).toBe(TOKEN)
    expect(notice()).toHaveTextContent(APPROVE_LINE)
    expect(notice()).not.toHaveTextContent(SAVE_LINE)
  })

  // Mutation (named, MF-22): a refused row-preference change is reported as a save kind.
  it('a refused row-preference change: the login is kept and the notice names the row change', async () => {
    const put = holdRequests('/row-preferences', 'PUT')
    await renderLoaded()
    fireEvent.click(screen.getByRole('button', { name: 'Administrer projekter' }))
    await screen.findByText('Administrer rækker')
    vi.useFakeTimers()
    fireEvent.click(screen.getByRole('button', { name: 'Fjern Drift & support' }))
    await advance(0)
    fireEvent.click(screen.getByRole('button', { name: 'Log ud', hidden: true }))
    await advance(200)
    put.answers[0](422, { error: 'row_preferences_invalid', invalidProjectIds: ['x'], invalidAbsenceTypes: [], duplicateProjectIds: [], duplicateAbsenceTypes: [], message: 'Ugyldig.' })
    await advance(200)
    expect(storedToken()).toBe(TOKEN)
    expect(notice()).toHaveTextContent(ROWS_LINE)
    expect(notice()).not.toHaveTextContent(SAVE_LINE)
  })

  // Mutation (named, MF-23): the notice shows only the first kind.
  it('a save and the approval both failing: the notice shows both lines, saves first', async () => {
    policy = (c) => (c.index === 0 ? 'hold' : 500) // the page's retry of the failed save fails too
    await renderLoaded()
    vi.useFakeTimers()
    await typeCellAndSend(10, '4')
    fireEvent.click(screen.getByRole('button', { name: 'Godkend måned' }))
    await advance(0)
    clickLogOut()
    await advance(0)
    calls[0].settle(500)
    await advance(200)
    expect(storedToken()).toBe(TOKEN)
    const text = notice()!.textContent ?? ''
    expect(text).toContain(SAVE_LINE)
    expect(text).toContain(APPROVE_LINE)
    expect(text.indexOf(SAVE_LINE)).toBeLessThan(text.indexOf(APPROVE_LINE))
  })

  // Mutation (named, MF-24; the ruled one): the actions are awaited outside the deadline race.
  it('an approval that is never answered: at 15 seconds the notice shows (the approval line) and the login is kept', async () => {
    holdRequests('/api/approval/send', 'POST')
    await renderLoaded()
    vi.useFakeTimers()
    fireEvent.click(screen.getByRole('button', { name: 'Godkend måned' }))
    await advance(100)
    clickLogOut()
    await advance(14_000)
    expect(notice()).toBeNull()
    await advance(1_500)
    expect(notice()).toHaveTextContent(APPROVE_LINE)
    expect(storedToken()).toBe(TOKEN)
  })

  it('a row-preference PUT under way at the click carries the login, and "Log ud" waits for the refetch that follows', async () => {
    const put = holdRequests('/row-preferences', 'PUT')
    await renderLoaded()
    const month = holdRequests('/api/skema/emp001/month', 'GET') // only the refetch after the PUT reaches it
    fireEvent.click(screen.getByRole('button', { name: 'Administrer projekter' }))
    await screen.findByText('Administrer rækker')
    vi.useFakeTimers()
    await typeCellAndSend(10, '4')
    fireEvent.click(screen.getByRole('button', { name: 'Fjern Drift & support' }))
    await advance(0)
    // The manager is still open here (Radix hides the header from the accessibility tree, hence
    // hidden: true). The code path is the one of the reachable order — remove a row, close the
    // manager, "Log ud" — because "Log ud" reads the registered action, not the modal.
    fireEvent.click(screen.getByRole('button', { name: 'Log ud', hidden: true }))
    await advance(0)
    calls[0].settle(200)
    await advance(200)
    expect(put.auths).toEqual([BEARER])
    expect(storedToken()).toBe(TOKEN)
    put.answers[0](200)
    await advance(200)
    expect(month.auths).toEqual([BEARER]) // the refetch left with the login ...
    expect(storedToken()).toBe(TOKEN) // ... and "Log ud" waits for its answer
    month.answers[0](200, makeMonth())
    await advance(200)
    expect(storedToken()).toBeNull()
  })

  // TASK-15117 item 1. KIND F against the revert of the page's `if (hung.length > 0)` guard to
  // `reportUnanswered(hung[0] ?? null)`. Red conditions: with no save hung, the page shows the
  // "Kunne ikke gemme" alert although only a row change did not answer.
  it('a row-preference PUT never answered: the notice shows the row line and no "Kunne ikke gemme" alert is on the page', async () => {
    holdRequests('/row-preferences', 'PUT')
    await renderLoaded()
    fireEvent.click(screen.getByRole('button', { name: 'Administrer projekter' }))
    await screen.findByText('Administrer rækker')
    vi.useFakeTimers()
    fireEvent.click(screen.getByRole('button', { name: 'Fjern Drift & support' }))
    await advance(0)
    fireEvent.click(screen.getByRole('button', { name: 'Log ud', hidden: true }))
    await advance(15_500)
    expect(notice()).toHaveTextContent(ROWS_LINE)
    expect(screen.queryByText(/Kunne ikke gemme/)).toBeNull()
  })

  // TASK-15117 item 2. KIND F on the base (the approve branch said "Kunne ikke godkende"). Red
  // conditions: the alert text is anything but the product text. Mutation (named): the `uncertain`
  // line of formatActionError's approve branch is removed.
  it('an approval never answered: the page alert says the outcome is unknown', async () => {
    holdRequests('/api/approval/send', 'POST')
    await renderLoaded()
    vi.useFakeTimers()
    fireEvent.click(screen.getByRole('button', { name: 'Godkend måned' }))
    await advance(100)
    clickLogOut()
    await advance(15_500)
    expect(screen.getByText('Det er uvist, om måneden blev sendt til godkendelse (marts 2026): Serveren svarede ikke inden for 15 sekunder.')).toBeInTheDocument()
    expect(screen.queryByText(/Kunne ikke godkende/)).toBeNull()
  })

  // TASK-15117 item 3. KIND F on the base (the approval's alert overwrote the save's). Red
  // conditions: the page alert is the approval's. Mutation (named): the `hung.length === 0` guard
  // before the approval's report is removed.
  it('a save and an approval both never answered: the page alert is the save alert', async () => {
    const send = holdRequests('/api/approval/send', 'POST')
    // Each month answers as itself: an unanswered save stops "Godkend måned" of its own month (QUAL-312).
    const server = mockFetch.getMockImplementation()!
    mockFetch.mockImplementation(async (url: string, init?: RequestInit) =>
      url.includes('/api/skema/emp001/month')
        ? (url.includes('month=4') // April holds none of March's rows: the press reads it (PLAN-s157 K3)
          ? json({ ...makeMonth(), month: 4, entries: [], absences: [], workTime: [] })
          : server(url, init))
        : server(url, init))
    await renderLoaded()
    vi.useFakeTimers()
    fireEvent.click(screen.getByRole('button', { name: 'Registrér arbejdstid 2026-03-02' }))
    const panel = screen.getByRole('dialog')
    fireEvent.change(within(panel).getByLabelText('Til'), { target: { value: '17:00' } })
    fireEvent.click(within(panel).getByRole('button', { name: 'Luk' }))
    await advance(1100) // the save is never answered
    clickLogOut()
    await advance(15_500) // the first "Log ud" gives up waiting for it; it stays outstanding
    fireEvent.click(within(screen.getByRole('dialog', { name: 'Ikke alt er gemt' })).getByRole('button', { name: 'Bliv på siden' }))
    await advance(0)
    fireEvent.click(screen.getByRole('button', { name: /Næste/ }))
    await advance(200)
    fireEvent.click(screen.getByRole('button', { name: 'Godkend måned' }))
    await advance(200)
    expect(send.answers).toHaveLength(1) // April's approval is under way, never answered
    clickLogOut()
    await advance(15_500)
    expect(screen.getByText(/Kunne ikke gemme \(marts 2026\)/)).toBeInTheDocument()
    expect(screen.queryByText(/Det er uvist, om måneden/)).toBeNull()
  })
})
