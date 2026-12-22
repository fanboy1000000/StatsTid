// QUAL-337 (S152, TASK-15241): a save still waiting when the month page has been left is waited for
// by "Log ud", and is only ever sent under the login it was typed under. Through the real App.
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { render, screen, fireEvent, act, within } from '@testing-library/react'
import { App } from '../../../App'
import { currentLogin, loginHolds, registerPageSaves } from '../../../lib/pageSaves'

const jwt = (sub: string, iat = 1) =>
  `h.${btoa(JSON.stringify({ sub, role: 'Employee', agreement_code: 'AC', org_id: 'STY01', scopes: '[]', exp: 4102444800, iat }))}.s`
const A = jwt('emp001')
const B = jwt('emp002')

const drift = { projectId: 'p-drift', projectCode: 'DRIFT', projectName: 'Drift & support', sortOrder: 0 }
const days = Array.from({ length: 31 }, (_, i) => ({ date: `2026-03-${String(i + 1).padStart(2, '0')}`, hours: 7.4 }))
const month = {
  year: 2026, month: 3, daysInMonth: 31, projects: [drift], absenceTypes: [], entries: [], absences: [], approval: null,
  employeeDeadline: '2026-04-05', managerDeadline: '2026-04-10', workTime: [], dailyNorm: days,
  rowPreferences: { configured: true, projects: [drift], absenceTypes: [] }, catalogs: { projects: [drift], absenceTypes: [] },
  boundaryWorkTime: [], fullDayNormAtMonthEnd: 7.4, consumptionBasis: [], minimumRest: [],
  days: days.map(({ date, hours }) => ({ date, plannedHours: hours, closureDay: false, customaryDay: false, customaryDayHours: 0, onFlexScheme: true, flexDailyCreditCapHours: null })),
}

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)
const json = (body: unknown) => ({ ok: true, status: 200, headers: new Headers(), json: async () => body, text: async () => '' })
let saves: { auth: string | null; answer: () => void; fail: () => void }[]
let sends: number

beforeEach(() => {
  saves = []
  sends = 0
  localStorage.clear()
  localStorage.setItem('statstid_token', A)
  localStorage.setItem('statstid_user', JSON.stringify({ employeeId: 'emp001', role: 'Employee' }))
  window.history.pushState({}, '', '/tid/registrering?year=2026&month=3')
  mockFetch.mockReset()
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.includes('/api/calendar/today')) return json({ today: '2026-03-15', secondsUntilNextMidnight: 80_000 })
    if (url.includes('/api/auth/login')) return json({ token: B, employeeId: 'emp002', role: 'Employee' })
    if (url.includes('/month')) return json(month)
    if (url.includes('/save')) {
      const auth = (init?.headers as Record<string, string>)['Authorization'] ?? null
      return new Promise((resolve, reject) => saves.push({ auth, answer: () => resolve(json({})), fail: () => reject(new TypeError('Failed to fetch')) }))
    }
    if (url.includes('/api/compliance/')) return json({ ruleId: 'x', employeeId: 'emp001', success: true, violations: [], warnings: [] })
    if (url.includes('/api/balance/')) return json({ entitlements: [] })
    if (url.includes('/api/approval/send')) { sends++; return json({ periodId: 'p', status: 'EMPLOYEE_APPROVED' }) }
    if (url.includes('/api/approval/')) return json([])
    return json({})
  })
})
afterEach(() => { vi.useRealTimers() })

const advance = async (ms: number) => { await act(async () => { await vi.advanceTimersByTimeAsync(ms) }) }
async function typeAndSend(day: number, value: string) {
  const input = screen.getByLabelText(`Drift & support dag ${day}`)
  fireEvent.focus(input)
  fireEvent.change(input, { target: { value } })
  fireEvent.blur(input)
  await advance(1100)
}
async function renderApp() {
  const r = render(<App />)
  await screen.findByLabelText('Drift & support dag 10', {}, { timeout: 10_000 })
  vi.useFakeTimers()
  return r
}
const logOut = () => fireEvent.click(screen.getByRole('button', { name: 'Log ud' }))
/** To "Mine perioder", as the browser's Back or Forward does (no menu entry links there). */
async function leavePage() {
  act(() => {
    window.history.pushState({}, '', '/tid/mine-perioder')
    window.dispatchEvent(new PopStateEvent('popstate'))
  })
  await advance(100)
  expect(screen.queryByLabelText('Drift & support dag 10')).toBeNull()
}

describe('"Log ud" and a save that waits after the month page is left (QUAL-337)', () => {
  it('(a) keeps the login until the waiting save is answered', async () => {
    const r = await renderApp()
    await typeAndSend(10, '4') // save 1 hangs
    await typeAndSend(11, '2') // save 2 waits behind it
    await leavePage()
    logOut()
    await advance(0)
    expect(localStorage.getItem('statstid_token')).toBe(A)
    await act(async () => { saves[0].answer() })
    await advance(0)
    expect(saves).toHaveLength(2)
    expect(localStorage.getItem('statstid_token')).toBe(A)
    await act(async () => { saves[1].answer() })
    await advance(0)
    expect(localStorage.getItem('statstid_token')).toBeNull()
    expect(saves.map((s) => s.auth)).toEqual([`Bearer ${A}`, `Bearer ${A}`])
    r.unmount()
  })

  it('(b) after "Log ud alligevel" and another login, a waiting save is never sent with that login', async () => {
    const r = await renderApp()
    // Three saves: the second leaves at the 15-second queue bound, before the notice can show, so
    // only the third is still waiting when the next person logs in.
    await typeAndSend(10, '4')
    await typeAndSend(11, '2')
    await typeAndSend(12, '3')
    await leavePage()
    logOut()
    await advance(15_000)
    const dialog = screen.getByRole('dialog', { name: 'Ikke alt er gemt' })
    fireEvent.click(within(dialog).getByRole('button', { name: 'Log ud alligevel' }))
    await advance(100)
    fireEvent.change(screen.getByLabelText(/Brugernavn/), { target: { value: 'emp002' } })
    fireEvent.change(screen.getByLabelText(/Adgangskode/), { target: { value: 'x' } })
    fireEvent.click(screen.getByRole('button', { name: 'Log ind' }))
    await advance(100)
    expect(localStorage.getItem('statstid_token')).toBe(B)
    await act(async () => { for (const s of [...saves]) s.answer() })
    await advance(40_000)
    expect(saves).toHaveLength(2)
    expect(saves.every((s) => s.auth === `Bearer ${A}`)).toBe(true)
    r.unmount()
  })

  it("a renewed token of the same person still sends what waits", async () => {
    const r = await renderApp()
    await typeAndSend(10, '4')
    await typeAndSend(11, '2')
    localStorage.setItem('statstid_token', jwt('emp001', 2))
    await act(async () => { saves[0].answer() })
    await advance(0)
    expect(saves[1].auth).toBe(`Bearer ${jwt('emp001', 2)}`)
    await act(async () => { saves[1].answer() })
    r.unmount()
  })

  it('a login replaced by another person without a "Log ud" (another tab) stops what waits', async () => {
    const r = await renderApp()
    await typeAndSend(10, '4')
    await typeAndSend(11, '2')
    const typedUnder = currentLogin()
    localStorage.setItem('statstid_token', B)
    expect(loginHolds(typedUnder)).toBe(false)
    await act(async () => { saves[0].answer() })
    await advance(0)
    expect(saves).toHaveLength(1)
    r.unmount()
  })

  // Codex B5: the failure came before "Log ud" was pressed, and its page was gone.
  it('a save that failed after its page was left is named', async () => {
    const r = await renderApp()
    await typeAndSend(10, '4')
    await leavePage()
    await act(async () => { saves[0].fail() })
    await advance(100)
    logOut()
    await advance(0)
    expect(screen.getByRole('dialog', { name: 'Ikke alt er gemt' })).toHaveTextContent('Nogle af dine seneste registreringer blev ikke gemt.')
    expect(localStorage.getItem('statstid_token')).toBe(A)
    // Shown once: after "Bliv på siden" it is not named again.
    fireEvent.click(screen.getByRole('button', { name: 'Bliv på siden' }))
    await advance(0)
    logOut()
    await advance(0)
    expect(localStorage.getItem('statstid_token')).toBeNull()
    r.unmount()
  })

  // Fable N7.
  it('a "Godkend måned" still waiting when the page was left is named', async () => {
    const r = await renderApp()
    await typeAndSend(10, '4')
    fireEvent.click(screen.getByRole('button', { name: 'Godkend måned' }))
    await advance(100)
    await leavePage()
    logOut()
    await advance(15_000)
    expect(screen.getByRole('dialog', { name: 'Ikke alt er gemt' })).toHaveTextContent('Din måned er måske ikke sendt til godkendelse.')
    r.unmount()
  })

  it('unsaved agreement changes get their own sentence', async () => {
    const r = await renderApp()
    // Registered after the month page's own flush, as the editor does on its route.
    const again = registerPageSaves(async () => ({ outcome: 'failed', kinds: ['agreement'] }))
    logOut()
    await advance(0)
    expect(screen.getByRole('dialog', { name: 'Ikke alt er gemt' })).toHaveTextContent(
      'Dine ændringer i overenskomsten er ikke gemt. Hvis du logger ud nu, går de tabt.',
    )
    again()
    r.unmount()
  })
})
