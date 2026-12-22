// TASK-15243 (AC-29, AC-41; QUAL-309) - the employee's page: their own reopen sends the version of
// the month shown, and a month that keeps changing shows the server's sentence and no old hours.
import { describe, it, expect, vi, beforeEach } from 'vitest'
import { act, screen, fireEvent, waitFor } from '@testing-library/react'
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
let complianceReads: number
let balanceReads: number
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
  complianceReads = 0
  balanceReads = 0
  approvalVersion = 3
  answer = () => response({ periodId: 'p-1', status: 'DRAFT', version: 4 })
  mockFetch.mockReset()
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    if (init?.method === 'POST') {
      posts.push({ url, ifMatch: (init.headers as Record<string, string>)['If-Match'] })
      return answer()
    }
    if (url.includes('/api/skema/')) { monthReads++; return changing.skema ? changingAnswer() : response(month()) }
    if (url.includes('/api/balance/') && ++balanceReads) return changing.balance ? changingAnswer() : response(summary)
    if (url.includes('/api/compliance/') && ++complianceReads) return changing.compliance ? changingAnswer() : response(compliance)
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
    const reads = monthReads
    fireEvent.click(screen.getByRole('button', { name: 'Prøv igen' }))
    await waitFor(() => expect(monthReads).toBeGreaterThan(reads))
    expect(await screen.findByText(SENTENCE)).toBeInTheDocument()
    changing = {}
    fireEvent.click(screen.getByRole('button', { name: 'Prøv igen' }))
    expect(await reopenButton()).toBeInTheDocument()
  })

  // A month already on screen holds the person's typing: it stays beside the sentence.
  it('a reload of a month already shown keeps the grid, says so and can be retried', async () => {
    answer = () => { changing = { skema: true }; return response({ error: 'Concurrency precondition failed' }, 412) }
    await renderPage()
    fireEvent.click(await reopenButton())
    expect(await screen.findByText(SENTENCE)).toBeInTheDocument()
    expect(screen.getByRole('table')).toBeInTheDocument()
    let reads = monthReads
    fireEvent.click(screen.getByRole('button', { name: 'Prøv igen' }))
    await waitFor(() => expect(monthReads).toBeGreaterThan(reads))
    expect(await screen.findByText(SENTENCE)).toBeInTheDocument()
    changing = {}
    reads = monthReads
    fireEvent.click(await screen.findByRole('button', { name: 'Prøv igen' }))
    await waitFor(() => expect(screen.queryByText(SENTENCE)).toBeNull())
    await waitFor(() => expect(monthReads).toBeGreaterThan(reads))
    expect(await reopenButton()).toBeEnabled()
  })

  // RED: the raw JSON of the 403 or 409 is shown and the month is not read again.
  it.each([
    [403, { error: 'Access denied', reason: 'Employee can only reopen EMPLOYEE_APPROVED periods' }, true, 'Måneden er ændret eller behandlet i mellemtiden.'],
    [409, { error: 'Cannot reopen a period with status APPROVED' }, true, 'Måneden er ændret eller behandlet i mellemtiden.'],
    [403, { error: 'Access denied' }, false, 'Du har ikke adgang til at genåbne måneden.'],
    [409, { error: 'locked', kind: 'payroll-locked' }, false, 'Måneden er sendt til lønkørsel og kan ikke genåbnes.'],
  ])('a %i on reopen reads the month again and says it in Danish', async (status, body, moved, sentence) => {
    answer = () => { if (moved) approvalVersion = 5; return response(body, status) }
    await renderPage()
    const button = await reopenButton()
    const before = monthReads
    fireEvent.click(button)
    expect(await screen.findByText(new RegExp(sentence))).toBeInTheDocument()
    expect(monthReads).toBeGreaterThan(before)
    expect(screen.queryByText(/\{|Access denied/)).toBeNull()
  })

  // RED: "Du har ikke adgang til at genåbne måneden."
  it('a refused reopen of one\'s own approved month says so', async () => {
    answer = () => response({ error: 'Access denied', reason: 'self-reopen of an approved period is not permitted (segregation of duties)' }, 403)
    await renderPage()
    fireEvent.click(await reopenButton())
    expect(await screen.findByText(/Du kan ikke genåbne din egen godkendte måned\./)).toBeInTheDocument()
  })

  // RED: a month that could not be read again is judged anyway.
  it.each([[403], [409]])('a %i whose second read fails says to reload', async (status) => {
    answer = () => { changing = { skema: true }; return response({ error: 'x' }, status) }
    await renderPage()
    fireEvent.click(await reopenButton())
    expect(await screen.findByText(/Måneden kunne ikke genåbnes\. Genindlæs siden for at se dens status\./)).toBeInTheDocument()
  })

  // RED: the next month's version is compared with the reopened month's.
  it('a 403 answered after the month was changed does not judge by the other month', async () => {
    const impl = mockFetch.getMockImplementation()!
    mockFetch.mockImplementation((url: string, init?: RequestInit) => {
      if (init?.method !== 'POST' && url.includes('/api/skema/') && url.includes('month=4')) {
        monthReads++
        approvalVersion = 9
        return Promise.resolve(response({ ...month(), month: 4, daysInMonth: 30 }))
      }
      return impl(url, init)
    })
    let release: (v: unknown) => void = () => {}
    answer = () => new Promise(r => { release = r })
    await renderPage()
    fireEvent.click(await reopenButton())
    await waitFor(() => expect(posts).toHaveLength(1))
    const before = monthReads
    fireEvent.click(screen.getByRole('button', { name: /Næste/ }))
    await waitFor(() => expect(monthReads).toBeGreaterThan(before))
    await act(async () => { release(response({ error: 'x' }, 403)) })
    expect(await screen.findByText(/Måneden kunne ikke genåbnes\. Genindlæs siden/)).toBeInTheDocument()
    expect(screen.queryByText(/ændret eller behandlet/)).toBeNull()
  })

  it('a 500 is unknown and reads the month again', async () => {
    answer = () => response({ error: 'x' }, 500)
    await renderPage()
    const button = await reopenButton()
    const before = monthReads
    fireEvent.click(button)
    expect(await screen.findByText(/uvist, om måneden blev genåbnet/)).toBeInTheDocument()
    await waitFor(() => expect(monthReads).toBeGreaterThan(before))
  })

  // RED: the previous month's balance stays beside the refusal.
  it('a balance refused for the next month leaves no earlier figures', async () => {
    await renderPage()
    await screen.findAllByText(/4,2/)
    changing = { balance: true }
    fireEvent.click(screen.getByRole('button', { name: /Næste/ }))
    expect(await screen.findByText(new RegExp(`Saldi kunne ikke hentes. ${SENTENCE}`))).toBeInTheDocument()
    expect(screen.queryByText(/4,2/)).toBeNull()
  })

  it.each([['balance', 'Saldi'], ['compliance', 'Advarslerne']] as const)('the %s read says so in its card; the grid stays', async (which, card) => {
    changing = { [which]: true }
    await renderPage()
    const said = () => screen.findByText(new RegExp(`${card} kunne ikke hentes. ${SENTENCE}`))
    expect(await said()).toBeInTheDocument()
    expect(screen.getByRole('table')).toBeInTheDocument()
    // The message clears when a read starts, so each retry waits for its answer before judging.
    const reads = () => (which === 'balance' ? balanceReads : complianceReads)
    const retry = async () => {
      const before = reads()
      fireEvent.click(screen.getByRole('button', { name: 'Prøv igen' }))
      await waitFor(() => expect(reads()).toBeGreaterThan(before))
      await act(async () => { await new Promise(r => setTimeout(r, 50)) })
    }
    await retry()
    expect(await said()).toBeInTheDocument()
    changing = {}
    await retry()
    expect(screen.queryByText(new RegExp(SENTENCE))).toBeNull()
    if (which === 'balance') expect((await screen.findAllByText(/4,2/)).length).toBeGreaterThan(0)
    else expect(screen.queryByRole('button', { name: 'Prøv igen' })).toBeNull()
  })
})
