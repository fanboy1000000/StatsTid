// S152 ruling 102 — a month page that opens waits for the saves an earlier page left unanswered for
// that month. One that outlives the wait leaves its cells unknown until a read made after its answer.
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { screen, fireEvent, act, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { renderWithCalendar } from '../../test/renderWithCalendar'
import { SkemaPage } from '../SkemaPage'
import { storeTestLogin } from '../../test/login'
import type { SkemaMonthData } from '../../types'
import { MONTH_TOKEN } from '../../test/skemaMonthFixtures'

vi.mock('../../contexts/AuthContext', () => ({
  useAuth: () => ({
    user: { employeeId: 'emp001', role: 'Employee' },
    role: 'Employee',
    orgId: 'STY01',
    agreementCode: 'AC',
    isAuthenticated: true,
    login: vi.fn(),
    logout: vi.fn(),
  }),
}))

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

const drift = { projectId: 'p-drift', projectCode: 'DRIFT', projectName: 'Drift & support', sortOrder: 0 }
const VACATION = { type: 'VACATION', label: 'Ferie', fullDayOnly: false }

/** What the server holds for day 5 (DRIFT and clock times) and day 6 (vacation). */
let stored: { drift: number; vacation: number; end: string }

function makeMonth(month: number): SkemaMonthData {
  const mm = String(month).padStart(2, '0')
  const days = Array.from({ length: 30 }, (_, i) => `2026-${mm}-${String(i + 1).padStart(2, '0')}`)
  const march = month === 3
  return {
    year: 2026, month, monthToken: MONTH_TOKEN, daysInMonth: 30, projects: [drift], absenceTypes: [VACATION],
    entries: march ? [{ date: '2026-03-05', projectCode: 'DRIFT', hours: stored.drift }] : [],
    absences: march ? [{ date: '2026-03-06', absenceType: 'VACATION', hours: stored.vacation, feriedage: 1, creditedHours: stored.vacation }] : [],
    approval: march ? { periodId: 'p-1', status: 'REJECTED', version: 2 } as SkemaMonthData['approval'] : null,
    employeeDeadline: '2026-04-05', managerDeadline: '2026-04-10',
    workTime: march ? [{ date: '2026-03-05', intervals: [{ start: '08:00', end: stored.end, invalid: false }] }] : [],
    dailyNorm: days.map((date) => ({ date, hours: 7.4 })),
    rowPreferences: { configured: true, projects: [drift], absenceTypes: [{ ...VACATION, sortOrder: 0 }] },
    catalogs: { projects: [drift], absenceTypes: [VACATION] },
    boundaryWorkTime: [], fullDayNormAtMonthEnd: 7.4, consumptionBasis: [], minimumRest: [],
    days: days.map((date) => ({ date, plannedHours: 7.4, closureDay: false, customaryDay: false, customaryDayHours: 0, onFlexScheme: true, flexDailyCreditCapHours: null })),
  }
}

const summary = {
  employeeId: 'emp001', year: 2026, month: 3, flexBalance: 0, flexBalanceMonth: '2026-02', flexDelta: 0,
  vacationDaysUsed: 0, vacationDaysEntitlement: 25, normHoursExpected: 162.8, normHoursActual: 0,
  overtimeHours: 0, agreementCode: 'AC', hasMerarbejde: true, entitlements: [], overtimeBalance: null,
}

function json(body: unknown, status = 200) {
  return { ok: status >= 200 && status < 300, status, headers: new Headers(), json: async () => body, text: async () => JSON.stringify(body) }
}

type SaveBody = {
  entries: { hours: number }[] | null
  absences: { hours: number }[] | null
  workTime: { intervals: { end: string }[] }[] | null
}
/** Each save waits here until the test answers it; `store` writes it to the server first. */
let saves: { answer: (status?: number) => Promise<void> }[]
let monthReads: number
let sends: number

beforeEach(() => {
  storeTestLogin()
  stored = { drift: 8, vacation: 7.4, end: '16:00' }
  saves = []
  monthReads = 0
  sends = 0
  mockFetch.mockReset()
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.includes('/api/skema/emp001/month')) {
      monthReads += 1
      return json(makeMonth(Number(new URL(url, 'http://x').searchParams.get('month'))))
    }
    if (url.includes('/api/balance/emp001/summary')) return json(summary)
    if (url.includes('/api/compliance/')) return json({ ruleId: 'EU_WTD', employeeId: 'emp001', success: true, violations: [], warnings: [] })
    if (url.includes('/api/skema/emp001/save') && init?.method === 'POST') {
      const body = JSON.parse(String(init.body)) as SaveBody
      return new Promise((resolve) => {
        saves.push({
          answer: async (status = 200) => {
            if (status === 200) {
              if (body.entries) stored.drift = body.entries[0].hours
              if (body.absences) stored.vacation = body.absences[0].hours
              if (body.workTime) stored.end = body.workTime[0].intervals[0].end
            }
            await act(async () => { resolve(json({}, status)); await vi.advanceTimersByTimeAsync(100) })
          },
        })
      })
    }
    if (url.includes('/employee-approve')) sends += 1
    return json({})
  })
  vi.useFakeTimers({ shouldAdvanceTime: true })
})
afterEach(() => { vi.useRealTimers() })

const open = (month = 3) =>
  renderWithCalendar(
    '2026-03-15',
    <MemoryRouter initialEntries={[`/tid/registrering?year=2026&month=${month}`]}>
      <SkemaPage />
    </MemoryRouter>,
  )
const pass = (ms: number) => act(async () => { await vi.advanceTimersByTimeAsync(ms) })
const cell = (label = 'Drift & support dag 5') => screen.getByLabelText(label) as HTMLInputElement
const workDay = () => screen.getByRole('button', { name: 'Registrér arbejdstid 2026-03-05' })

/** Opens March, types into one cell and leaves the page: the save goes as the page does. */
async function typeAndLeave(value = '6', label?: string) {
  const first = open()
  await screen.findByText('Drift & support')
  fireEvent.change(cell(label), { target: { value } })
  fireEvent.blur(cell(label))
  first.unmount()
  await pass(100)
  expect(saves).toHaveLength(1)
  monthReads = 0
}

async function approve() {
  fireEvent.click(screen.getByRole('button', { name: 'Godkend måned' }))
  await pass(100)
}

describe('a save an earlier page left unanswered', () => {
  it('that outlives the wait stops "Godkend måned" until the month is read after its answer', async () => {
    await typeAndLeave()
    open()
    await pass(14_000)
    expect(monthReads).toBe(0)
    await pass(2_000)
    await screen.findByText('Drift & support')

    expect(screen.getByText(/Drift & support 5\. marts: Den gemte værdi kendes ikke/)).toBeInTheDocument()
    expect(screen.getAllByText('?').length).toBeGreaterThan(0)
    await approve()
    expect(screen.getByText(/Måneden blev ikke sendt til godkendelse/)).toBeInTheDocument()
    expect(sends).toBe(0)

    await saves[0].answer()
    expect(cell().value).toBe('6')
    expect(screen.queryByText(/kendes ikke/)).toBeNull()
    expect(screen.queryByText('?')).toBeNull()
    await approve()
    expect(sends).toBe(1)
  })

  it.each([[200, '6'], [500, '8']])('answered %i inside the wait: the month is read after it', async (status, shown) => {
    await typeAndLeave()
    open()
    await pass(5_000)
    expect(monthReads).toBe(0)
    await saves[0].answer(status)
    await screen.findByText('Drift & support')
    expect(cell().value).toBe(shown)
    expect(screen.queryByText(/kendes ikke/)).toBeNull()
    await approve()
    expect(sends).toBe(1)
  })

  it('that fails after the wait: the stored value is read and the month can be sent', async () => {
    await typeAndLeave()
    open()
    await pass(16_000)
    await saves[0].answer(500)
    expect(cell().value).toBe('8')
    expect(screen.queryByText(/kendes ikke/)).toBeNull()
    await approve()
    expect(sends).toBe(1)
  })

  it('that is never answered keeps the month from being sent', async () => {
    await typeAndLeave()
    open()
    await pass(16_000)
    await pass(120_000)
    expect(screen.getByText(/En ændring er stadig på vej/)).toBeInTheDocument()
    await approve()
    expect(sends).toBe(0)
  })

  it('of an absence cell does the same', async () => {
    await typeAndLeave('3', 'Ferie dag 6')
    open()
    await pass(16_000)
    expect(screen.getByText(/Ferie 6\. marts: Den gemte værdi kendes ikke/)).toBeInTheDocument()
    await saves[0].answer()
    expect(cell('Ferie dag 6').value).toBe('3')
    expect(screen.queryByText(/kendes ikke/)).toBeNull()
  })

  it('of clock times does the same', async () => {
    const first = open()
    await screen.findByText('Drift & support')
    fireEvent.click(workDay())
    fireEvent.change(within(await screen.findByRole('dialog')).getByLabelText('Til'), { target: { value: '14:00' } })
    first.unmount()
    await pass(100)
    expect(saves).toHaveLength(1)

    open()
    await pass(16_000)
    expect(screen.getByText(/Arbejdstid 5\. marts: Den gemte værdi kendes ikke/)).toBeInTheDocument()
    expect(workDay().textContent).toBe('?')
    await approve()
    expect(sends).toBe(0)

    // The day panel is open with the earlier times when the answer comes.
    fireEvent.click(workDay())
    const to = () => within(screen.getByRole('dialog')).getByLabelText('Til') as HTMLInputElement
    expect(to().value).toBe('16:00')

    await saves[0].answer()
    expect(screen.queryByText(/kendes ikke/)).toBeNull()
    expect(workDay().textContent).toBe('+2,0') // 8 h allocated, 6 h worked
    expect(to().value).toBe('14:00')
  })

  it('keeps clock times typed while the day is being read', async () => {
    const first = open()
    await screen.findByText('Drift & support')
    fireEvent.click(workDay())
    fireEvent.change(within(await screen.findByRole('dialog')).getByLabelText('Til'), { target: { value: '14:00' } })
    first.unmount()
    await pass(100)
    open()
    await pass(16_000)
    fireEvent.click(workDay())
    const to = () => within(screen.getByRole('dialog')).getByLabelText('Til') as HTMLInputElement
    let release = () => {}
    const held = new Promise<void>((r) => { release = r })
    const server = mockFetch.getMockImplementation()!
    mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
      if (url.includes('/api/skema/emp001/month')) await held
      return server(url, init)
    })
    await saves[0].answer()
    fireEvent.change(to(), { target: { value: '15:00' } })
    await act(async () => { release(); await vi.advanceTimersByTimeAsync(100) })
    expect(to().value).toBe('15:00')
    expect(screen.queryByText(/Der er gemt en anden værdi/)).toBeNull()
  })

  it('also holds a month reached later, from another month', async () => {
    await typeAndLeave()
    open(4)
    await pass(100)
    expect(monthReads).toBe(1)
    fireEvent.click(screen.getByRole('button', { name: /Forrige/ }))
    await pass(14_000)
    expect(monthReads).toBe(1)
    await saves[0].answer()
    expect(cell().value).toBe('6')
  })

  it('of another month does not hold this one', async () => {
    await typeAndLeave()
    open(4)
    await pass(100)
    expect(monthReads).toBe(1)
    expect(screen.queryByText(/kendes ikke/)).toBeNull()
  })

  it.each([['another person', 'emp002', 1]])('left by %s holds nothing', async (_who, sub, iat) => {
    await typeAndLeave()
    storeTestLogin(sub, iat)
    open()
    await pass(100)
    expect(monthReads).toBe(1)
    expect(screen.queryByText(/kendes ikke/)).toBeNull()
  })
})
