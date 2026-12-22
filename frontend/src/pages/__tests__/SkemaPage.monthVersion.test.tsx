// TASK-15243 (AC-29, AC-41; QUAL-309) - the employee's page: their own reopen sends the version of
// the month shown, and a month that keeps changing shows the server's sentence and no old hours.
import { describe, it, expect, vi, beforeEach } from 'vitest'
import { screen, fireEvent, waitFor } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { renderWithCalendar } from '../../test/renderWithCalendar'
import { storeTestLogin } from '../../test/login'
import { SkemaPage } from '../SkemaPage'

vi.mock('../../contexts/AuthContext', () => ({
  useAuth: () => ({ user: { employeeId: 'emp001', role: 'Employee' }, role: 'Employee', orgId: 'STY01', agreementCode: 'AC', isAuthenticated: true, login: vi.fn(), logout: vi.fn() }),
}))

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

const SENTENCE = 'Måneden er ved at blive ændret. Prøv igen.'
function response(body: unknown, status = 200) {
  return { ok: status >= 200 && status < 300, status, headers: new Headers(), json: async () => body, text: async () => JSON.stringify(body) }
}
const changingAnswer = () => response({ error: 'month_changing', message: SENTENCE }, 409)

let changing: { skema?: boolean; balance?: boolean; compliance?: boolean }
let posts: { url: string; ifMatch: string | undefined }[]
let answer: () => unknown
let monthReads: number
let approvalVersion: number

const month = () => ({
  year: 2026, month: 3, daysInMonth: 31, projects: [], absenceTypes: [], entries: [], absences: [], workTime: [],
  dailyNorm: [], rowPreferences: { configured: false, projects: [], absenceTypes: [] },
  catalogs: { projects: [], absenceTypes: [] }, boundaryWorkTime: [], fullDayNormAtMonthEnd: 7.4,
  consumptionBasis: [], minimumRest: [], days: [], employeeDeadline: '2026-04-05', managerDeadline: '2026-04-10',
  approval: { status: 'EMPLOYEE_APPROVED', periodId: 'p-1', version: approvalVersion, employeeDeadline: null, managerDeadline: null, employeeApprovedAt: null, rejectionReason: null },
})
const summary = {
  employeeId: 'emp001', periodVersion: 3, year: 2026, month: 3, flexBalance: 4.2, flexBalanceMonth: '2026-02', flexOutcome: null,
  flexDelta: 0, vacationDaysUsed: 8, vacationDaysEntitlement: 25, normHoursExpected: 162.8, normHoursActual: 155,
  overtimeHours: 0, agreementCode: 'AC', hasMerarbejde: true, overtimeBalance: null,
  entitlements: [{ type: 'VACATION', label: 'Ferie', totalQuota: 25, used: 8, planned: 0, carryoverIn: 3, remaining: 17, earned: 20.8, entitlementYear: 2025, settlement: null }],
}
const compliance = { ruleId: 'WT', employeeId: 'emp001', success: true, violations: [], warnings: [], restNotCheckedDays: [], periodVersion: 3 }

beforeEach(() => {
  storeTestLogin()
  changing = {}
  posts = []
  monthReads = 0
  approvalVersion = 3
  answer = () => response({ periodId: 'p-1', status: 'DRAFT', version: 4 })
  mockFetch.mockReset()
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    if (init?.method === 'POST') {
      posts.push({ url, ifMatch: (init.headers as Record<string, string>)['If-Match'] })
      return answer()
    }
    if (url.includes('/api/skema/')) { monthReads++; return changing.skema ? changingAnswer() : response(month()) }
    if (url.includes('/api/balance/')) return changing.balance ? changingAnswer() : response(summary)
    if (url.includes('/api/compliance/')) return changing.compliance ? changingAnswer() : response(compliance)
    return response({})
  })
})

async function renderPage() {
  renderWithCalendar('2026-03-15', <MemoryRouter initialEntries={['/?year=2026&month=3']}><SkemaPage /></MemoryRouter>)
}
const reopenButton = () => screen.findByRole('button', { name: 'Genåbn' })

describe('the employee reopens the month shown', () => {
  // RED: no If-Match header.
  it('sends its version', async () => {
    await renderPage()
    fireEvent.click(await reopenButton())
    await waitFor(() => expect(posts).toHaveLength(1))
    expect(posts[0]).toEqual({ url: '/api/approval/p-1/reopen', ifMatch: '"3"' })
  })

  // RED: the alert shows the raw 412 body and the month is not read again.
  it('412: says the month changed, reads the month again, sends nothing again', async () => {
    answer = () => response({ error: 'Concurrency precondition failed', expectedVersion: 3, actualVersion: 5, currentState: 'EMPLOYEE_APPROVED' }, 412)
    await renderPage()
    const button = await reopenButton()
    const before = monthReads
    fireEvent.click(button)
    expect(await screen.findByText(/Måneden er ændret, siden du åbnede den/)).toBeInTheDocument()
    await waitFor(() => expect(monthReads).toBeGreaterThan(before))
    expect(posts).toHaveLength(1)
  })

  it('no answer is called unknown', async () => {
    answer = () => Promise.reject(new TypeError('Failed to fetch'))
    await renderPage()
    fireEvent.click(await reopenButton())
    expect(await screen.findByText(/uvist, om måneden blev genåbnet/)).toBeInTheDocument()
  })

  it('without a version the button is off', async () => {
    approvalVersion = undefined as unknown as number
    await renderPage()
    expect(await reopenButton()).toBeDisabled()
  })
})

describe('a month that keeps changing (month_changing)', () => {
  // RED: the raw 409 body is shown, with no "Prøv igen".
  it('the month read: sentence, "Prøv igen", no grid', async () => {
    changing = { skema: true }
    await renderPage()
    expect(await screen.findByText(SENTENCE)).toBeInTheDocument()
    expect(screen.queryByRole('table')).toBeNull()
    changing = {}
    fireEvent.click(screen.getByRole('button', { name: 'Prøv igen' }))
    expect(await reopenButton()).toBeInTheDocument()
  })

  // RED: after a reload that answers month_changing the previous grid stays beside the message.
  it('a reload of a month already shown hides the old hours', async () => {
    answer = () => { changing = { skema: true }; return response({ error: 'Concurrency precondition failed' }, 412) }
    await renderPage()
    fireEvent.click(await reopenButton())
    expect(await screen.findByText(SENTENCE)).toBeInTheDocument()
    expect(screen.queryByRole('table')).toBeNull()
  })

  // RED: the previous month's balance stays beside the refusal.
  it('a balance refused for the next month leaves no earlier figures', async () => {
    await renderPage()
    await screen.findAllByText(/4,2/)
    changing = { balance: true }
    fireEvent.click(screen.getByRole('button', { name: /Næste/ }))
    expect(await screen.findByText(SENTENCE)).toBeInTheDocument()
    expect(screen.queryByText(/4,2/)).toBeNull()
  })

  it.each([['balance'], ['compliance']] as const)('the %s read: sentence and "Prøv igen"', async (which) => {
    changing = { [which]: true }
    await renderPage()
    expect(await screen.findByText(SENTENCE)).toBeInTheDocument()
    changing = {}
    fireEvent.click(screen.getByRole('button', { name: 'Prøv igen' }))
    await waitFor(() => expect(screen.queryByText(SENTENCE)).toBeNull())
  })
})
