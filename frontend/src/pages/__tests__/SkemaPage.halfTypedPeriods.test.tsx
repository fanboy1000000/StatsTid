// S152 TASK-15241 (AC-4, AC-5, AC-7's mark): a half-typed or unreadable work period is never
// silently dropped or rewritten. Typing is key by key; the posted body is what is asserted.
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { screen, fireEvent, act, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { renderWithCalendar } from '../../test/renderWithCalendar'
import { SkemaPage } from '../SkemaPage'
import { storeTestLogin } from '../../test/login'
import type { SkemaMonthData } from '../../types'
import { MONTH_TOKEN } from '../../test/skemaMonthFixtures'

vi.mock('../../contexts/AuthContext', () => ({
  useAuth: () => ({ user: { employeeId: 'emp001', role: 'Employee' }, role: 'Employee', orgId: 'STY01' }),
}))

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

const DAY = '2026-03-02'
type Iv = { start: string; end: string; invalid: boolean }
const A: Iv = { start: '08:00', end: '10:00', invalid: false }
const B: Iv = { start: '11:00', end: '12:00', invalid: false }
let intervals: Iv[]
let saves: { workTime: { date: string; intervals: { start: string; end: string }[] }[] | null; cleared?: { workTime: unknown[] | null } }[]
let sends: number

function dailyNorm() {
  return Array.from({ length: 31 }, (_, i) => {
    const date = `2026-03-${String(i + 1).padStart(2, '0')}`
    const dow = new Date(date + 'T00:00:00').getDay()
    return { date, hours: dow === 0 || dow === 6 ? 0 : 7.4 }
  })
}
function makeMonth(): SkemaMonthData {
  return {
    year: 2026, month: 3, monthToken: MONTH_TOKEN, daysInMonth: 31, projects: [], absenceTypes: [], entries: [], absences: [], approval: null,
    employeeDeadline: '2026-04-05', managerDeadline: '2026-04-10', workTime: [{ date: DAY, intervals }],
    dailyNorm: dailyNorm(), rowPreferences: { configured: true, projects: [], absenceTypes: [] },
    catalogs: { projects: [], absenceTypes: [] }, boundaryWorkTime: [], fullDayNormAtMonthEnd: 7.4,
    consumptionBasis: [], minimumRest: [],
    days: dailyNorm().map(({ date, hours }) => ({ date, plannedHours: hours, closureDay: false, customaryDay: false, customaryDayHours: 0, onFlexScheme: true, flexDailyCreditCapHours: null })),
  }
}
const json = (body: unknown) => ({ ok: true, status: 200, headers: new Headers(), json: async () => body, text: async () => '' })

beforeEach(() => {
  intervals = [A, B]
  saves = []
  sends = 0
  localStorage.clear()
  storeTestLogin()
  mockFetch.mockReset()
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.includes('/api/skema/emp001/month')) return json(makeMonth())
    if (url.includes('/api/skema/emp001/save')) { saves.push(JSON.parse(String(init?.body))); return json({}) }
    if (url.includes('/api/approval/send')) { sends++; return json({ periodId: 'p', status: 'EMPLOYEE_APPROVED' }) }
    if (url.includes('/api/compliance/')) return json({ ruleId: 'EU_WTD', employeeId: 'emp001', success: true, violations: [], warnings: [] })
    if (url.includes('/api/balance/')) return json({ entitlements: [] })
    return json({})
  })
})
afterEach(() => { vi.useRealTimers() })

async function renderPanel() {
  renderWithCalendar('2026-03-15', <MemoryRouter initialEntries={['/x?year=2026&month=3']}><SkemaPage /></MemoryRouter>)
  fireEvent.click(await screen.findByRole('button', { name: `Registrér arbejdstid ${DAY}` }))
  const panel = await screen.findByRole('dialog')
  vi.useFakeTimers()
  return panel
}
const advance = async (ms = 1100) => { await act(async () => { await vi.advanceTimersByTimeAsync(ms) }) }
const field = (panel: HTMLElement, label: 'Fra' | 'Til', row: number) => within(panel).getAllByLabelText(label)[row] as HTMLInputElement
/** Replace the field's text key by key. */
function type(input: HTMLInputElement, text: string) {
  for (let i = 0; i <= text.length; i++) fireEvent.change(input, { target: { value: text.slice(0, i) } })
}
/** Backspace one character at a time down to `keep` characters. */
function erase(input: HTMLInputElement, keep = 0) {
  for (let i = input.value.length - 1; i >= keep; i--) fireEvent.change(input, { target: { value: input.value.slice(0, i) } })
}
const sent = (i = saves.length - 1) => saves[i].workTime?.[0].intervals
const close = (panel: HTMLElement) => fireEvent.click(within(panel).getByRole('button', { name: 'Luk' }))
const notSaved = () => screen.queryByText(/blev ikke gemt/)

describe('AC-4: a half-typed period keeps its stored value', () => {
  it('half-typing A alone sends nothing', async () => {
    const panel = await renderPanel()
    erase(field(panel, 'Fra', 0), 3)
    await advance()
    expect(saves).toHaveLength(0)
  })

  it('an edit to B is saved and A keeps its old value', async () => {
    const panel = await renderPanel()
    erase(field(panel, 'Fra', 0), 3)
    type(field(panel, 'Til', 1), '13:00')
    await advance()
    expect(sent()).toEqual([{ start: '08:00', end: '10:00' }, { start: '11:00', end: '13:00' }])
  })

  it('blanking A removes it', async () => {
    const panel = await renderPanel()
    erase(field(panel, 'Fra', 0))
    erase(field(panel, 'Til', 0))
    await advance()
    expect(sent()).toEqual([{ start: '11:00', end: '12:00' }])
  })

  it('a kept value that would overlap sends nothing', async () => {
    const panel = await renderPanel()
    erase(field(panel, 'Fra', 0), 3)
    type(field(panel, 'Fra', 1), '09:00')
    await advance()
    expect(saves).toHaveLength(0)
  })

  it('a new row that was never valid is left out', async () => {
    const panel = await renderPanel()
    fireEvent.click(within(panel).getByRole('button', { name: /Tilføj periode/ }))
    type(field(panel, 'Fra', 2), '13')
    type(field(panel, 'Til', 1), '12:30')
    await advance()
    expect(sent()).toEqual([{ start: '08:00', end: '10:00' }, { start: '11:00', end: '12:30' }])
  })
})

describe('AC-5: a half-typed row is reported when the panel closes', () => {
  it('closing with a half-typed row says the change was not saved', async () => {
    const panel = await renderPanel()
    erase(field(panel, 'Fra', 0), 3)
    close(panel)
    expect(notSaved()).not.toBeNull()
  })

  it('closing after a complete edit says nothing', async () => {
    const panel = await renderPanel()
    type(field(panel, 'Til', 1), '13:00')
    close(panel)
    expect(notSaved()).toBeNull()
  })

  it('"Godkend måned" with a half-typed row says it too, and does not send', async () => {
    const panel = await renderPanel()
    erase(field(panel, 'Fra', 0), 3)
    fireEvent.click(screen.getByRole('button', { name: 'Godkend måned', hidden: true }))
    await advance()
    expect(notSaved()).not.toBeNull()
    expect(sends).toBe(0)
  })

  // Fable W4 (c): the order a person can do it in (the scrim covers the button). The panel's kept
  // values are what is stored, so the month is sent, and the message that the edit was not saved stays.
  it('closed first: the month is sent with the stored periods and the message stays', async () => {
    const panel = await renderPanel()
    erase(field(panel, 'Fra', 0), 3)
    close(panel)
    fireEvent.click(screen.getByRole('button', { name: 'Godkend måned' }))
    await advance()
    expect(sends).toBe(1)
    expect(notSaved()).not.toBeNull()
  })
})

describe('AC-7: a stored period the server marks invalid', () => {
  it('is shown "ugyldig" in the grid and the panel and counts as 0 hours', async () => {
    // " 08:00" reads as a clock time on the screen; only the served flag says the server refuses it.
    intervals = [{ start: ' 08:00', end: '10:00', invalid: true }, B]
    const panel = await renderPanel()
    expect(within(panel).getByText('ugyldig')).toBeInTheDocument()
    expect(within(panel).getByText('Arbejdstid i alt').parentElement).toHaveTextContent('Arbejdstid i alt1 t')
    expect(screen.getByRole('button', { name: `Registrér arbejdstid ${DAY}`, hidden: true })).toHaveTextContent('ugyldig')
  })

  it('is not silently dropped when another row is edited: nothing is sent until it is corrected or removed', async () => {
    intervals = [{ start: '8:5', end: '10:00', invalid: true }, B]
    const panel = await renderPanel()
    type(field(panel, 'Til', 1), '13:00')
    await advance()
    expect(saves).toHaveLength(0)
    erase(field(panel, 'Fra', 0))
    erase(field(panel, 'Til', 0))
    await advance()
    expect(sent()).toEqual([{ start: '11:00', end: '13:00' }])
  })

  it('a stored period shorter than one minute keeps its seconds', async () => {
    intervals = [{ start: '08:00:00', end: '08:00:30', invalid: false }, B]
    const panel = await renderPanel()
    type(field(panel, 'Til', 1), '13:00')
    await advance()
    expect(sent()).toEqual([{ start: '08:00', end: '08:00:30' }, { start: '11:00', end: '13:00' }])
  })
})
