// S152 ruling 101 — the server's own sentence for unreadable clock times and for a cell over 24
// hours, never its JSON; a save refused with 400 under either name is not sent again.
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { screen, waitFor, fireEvent, act } from '@testing-library/react'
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
const days = Array.from({ length: 31 }, (_, i) => {
  const date = `2026-03-${String(i + 1).padStart(2, '0')}`
  const dow = new Date(date + 'T00:00:00').getDay()
  return { date, hours: dow === 0 || dow === 6 ? 0 : 7.4 }
})

function makeMonth(approval: SkemaMonthData['approval'] = null): SkemaMonthData {
  return {
    year: 2026, month: 3, monthToken: MONTH_TOKEN, daysInMonth: 31, projects: [drift], absenceTypes: [],
    entries: [{ date: '2026-03-05', projectCode: 'DRIFT', hours: 3 }], absences: [], approval,
    employeeDeadline: '2026-04-05', managerDeadline: '2026-04-10',
    workTime: [], dailyNorm: days,
    rowPreferences: { configured: true, projects: [drift], absenceTypes: [] },
    catalogs: { projects: [drift], absenceTypes: [] },
    boundaryWorkTime: [], fullDayNormAtMonthEnd: 7.4, consumptionBasis: [], minimumRest: [],
    days: days.map(({ date, hours }) => ({ date, plannedHours: hours, closureDay: false, customaryDay: false, customaryDayHours: 0, onFlexScheme: true, flexDailyCreditCapHours: null })),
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

let monthData: SkemaMonthData
let saves: number
let sends: string[]
let saveAnswer: () => ReturnType<typeof json>
let sendAnswer: () => ReturnType<typeof json>

beforeEach(() => {
  storeTestLogin()
  monthData = makeMonth()
  saves = 0
  sends = []
  saveAnswer = () => json({})
  sendAnswer = () => json({})
  mockFetch.mockReset()
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.includes('/api/skema/emp001/month')) return json(monthData)
    if (url.includes('/api/balance/emp001/summary')) return json(summary)
    if (url.includes('/api/compliance/')) return json({ ruleId: 'EU_WTD', employeeId: 'emp001', success: true, violations: [], warnings: [] })
    if (url.includes('/api/skema/emp001/save') && init?.method === 'POST') {
      saves += 1
      return saveAnswer()
    }
    if (init?.method === 'POST' && /\/api\/approval\/(send|[^/]+\/employee-approve)$/.test(url)) {
      sends.push(url)
      return sendAnswer()
    }
    return json({})
  })
})
afterEach(() => { vi.useRealTimers() })

async function renderLoaded() {
  renderWithCalendar(
    '2026-03-15',
    <MemoryRouter initialEntries={['/tid/registrering?year=2026&month=3']}>
      <SkemaPage />
    </MemoryRouter>,
  )
  await screen.findByText('Drift & support')
}

const cell = () => screen.getByLabelText('Drift & support dag 5') as HTMLInputElement
async function typeHours(text: string) {
  const input = cell()
  vi.useFakeTimers()
  fireEvent.change(input, { target: { value: text } })
  fireEvent.blur(input)
  await act(async () => { await vi.advanceTimersByTimeAsync(1100) })
  vi.useRealTimers()
}
const approve = () => fireEvent.click(screen.getByRole('button', { name: 'Godkend måned' }))

describe('a save refused with a named 400', () => {
  it.each([
    ['skema_cell_hours_over_24', 'Timer for 05-03-2026 kan højst være 24.'],
    ['work_time_interval_unreadable', 'Arbejdstiden for 05-03-2026 har en arbejdsperiode, der ikke kan læses.'],
  ])('%s shows the server sentence, puts the stored value back and is not sent again', async (error, message) => {
    saveAnswer = () => json({ error, date: '2026-03-05', message }, 400)
    await renderLoaded()
    await typeHours('6')
    const alert = await screen.findByText(new RegExp(message.replace(/\.$/, '')))
    expect(alert.textContent).toContain('Ændringerne er ikke gemt.')
    expect(document.body.textContent).not.toContain('{"')
    await waitFor(() => expect(cell().value).toBe('3'))
    // "Godkend måned" flushes whatever still waits: nothing does, and the month is sent.
    approve()
    await waitFor(() => expect(sends).toHaveLength(1))
    expect(saves).toBe(1)
  })
})

describe('a send refused with work_time_interval_unreadable', () => {
  const message = 'Måneden kan ikke indsendes: arbejdstiden for 05-03-2026 kan ikke læses.'
  it.each([
    ['the send of a new month', null, '/api/approval/send'],
    ['the send of a returned month', { periodId: 'p-1', status: 'REJECTED', version: 2 }, '/api/approval/p-1/employee-approve'],
  ])('%s shows the server sentence', async (_name, approval, url) => {
    monthData = makeMonth(approval as SkemaMonthData['approval'])
    sendAnswer = () => json({ error: 'work_time_interval_unreadable', days: ['2026-03-05'], message }, 422)
    await renderLoaded()
    approve()
    expect(await screen.findByText(`Kunne ikke godkende måneden (marts 2026): ${message}`)).toBeInTheDocument()
    expect(document.body.textContent).not.toContain('{"')
    expect(sends).toEqual([url])
  })
})
