// S143 / TASK-14303 — ManagerSkemaGrid is assigned to 14303 "by name," not because it reads the
// clock itself (it does not — grep for `new Date()` in `ManagerSkemaGrid.tsx` finds nothing), but
// because the Teamoversigt detail panel renders the SAME `SkemaGrid` this task migrated off
// `new Date()` onto the shared calendar context (`useCalendarToday()`,
// `contexts/CalendarContext.tsx`). Assigning the component AND this proof to one task — rather
// than splitting "fix SkemaGrid" and "prove it reaches Teamoversigt" across 14303/14304 — is what
// SPRINT-143.md calls avoiding the "ordered is not atomic" split: two tasks that each land clean
// but whose combination silently doesn't work.
//
// SCOPE: this test renders `ManagerSkemaGrid` DIRECTLY, wrapped only in `renderWithCalendar` (the
// shared test seam TASK-14301 shipped) — never through `TeamOversigt` (TASK-14304's file, out of
// this task's authorized scope). It proves the WIRING (the context value really does reach the
// nested grid and really does drive the highlight), independent of whatever `TeamOversigt.tsx`
// does around it. `useCalendarToday`'s own throw-outside-provider contract is already pinned at
// the context level (`contexts/__tests__/CalendarContext.test.tsx`) — not repeated here.
import { describe, it, expect, vi } from 'vitest'
import { screen } from '@testing-library/react'
import { storeTestLogin } from '../../../test/login'
import { renderWithCalendar } from '../../../test/renderWithCalendar'
import { ManagerSkemaGrid } from '../ManagerSkemaGrid'
import type { SkemaMonthData } from '../../../types'
import { approval, march, FRIDAYS, WEEKDAYS } from '../../../test/skemaMonthFixtures'

// A minimal but SPEC-SHAPED month fixture (every `SkemaMonthResponse` member present) — empty
// rows are irrelevant to what this test proves (the header's "today" highlight, which renders
// independently of `rows`), so no project/absence data is needed.
const stable = vi.hoisted(() => {
  const monthData: SkemaMonthData = {
    year: 2026,
    month: 3,
    monthToken: 'month-token',
    daysInMonth: 31,
    projects: [],
    absenceTypes: [],
    entries: [],
    absences: [],
    workTime: [],
    dailyNorm: [],
    approval: null,
    employeeDeadline: '2026-04-05',
    managerDeadline: '2026-04-10',
    rowPreferences: { configured: false, projects: [], absenceTypes: [] },
    catalogs: { projects: [], absenceTypes: [] },
    boundaryWorkTime: [],
    fullDayNormAtMonthEnd: null,
    consumptionBasis: [],
    minimumRest: [],
    days: [],
  }
  return { data: monthData, loading: false, error: null, real: false }
})

// Keep the real `deriveSkemaRowBasis` export callable (ManagerSkemaGrid imports it alongside the
// hook) — stub ONLY `useSkema`, mirroring `SkemaPageParamInit.test.tsx`'s established pattern. A case
// that reads a month over the network sets `real`.
vi.mock('../../../hooks/useSkema', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../hooks/useSkema')>()
  return {
    ...actual,
    useSkema: (...args: Parameters<typeof actual.useSkema>) => (stable.real ? actual.useSkema(...args) : stable),
  }
})

describe('ManagerSkemaGrid — the nested SkemaGrid highlights the calendar context\'s "today" (S143)', () => {
  it('renders inline with no calendar-context wrapper of its own, yet the nested grid still highlights the INJECTED "today"', () => {
    const { container } = renderWithCalendar(
      '2026-03-11',
      <ManagerSkemaGrid employeeId="emp001" year={2026} month={3} />,
    )
    // headers[0] = 'Dato' label, headers[d] = day d (March 2026 has 31 days).
    const headers = container.querySelectorAll('thead th')
    expect(headers[11].className).toContain('today')
    expect(headers[12].className).not.toContain('today')
  })

  it('a DIFFERENT injected "today" highlights a DIFFERENT day — not a hardcoded one', () => {
    const { container } = renderWithCalendar(
      '2026-03-20',
      <ManagerSkemaGrid employeeId="emp001" year={2026} month={3} />,
    )
    const headers = container.querySelectorAll('thead th')
    expect(headers[20].className).toContain('today')
    expect(headers[11].className).not.toContain('today')
  })
})

// S150 / TASK-15052 (r3.1 P-3, W2d; N, red under 15052/L-7: the leader's grid passes no served day
// rows) — the leader's read-only grid reads the served day rows and the clipped rows exactly as the
// employee's page does: an empty closure day shows -7,4 and is marked "lukket"; a whole-day paid
// custom with 3 h worked is credited 4,4 and the day shows 0,0; a saved vacation the day's room clips
// shows its credited hours beside its stored hours (this surface shows the served month only).
describe('ManagerSkemaGrid — the served day rows (W2d)', () => {
  it('shows the closure debit, the custom credit and a clipped row as the employee sees them', () => {
    const day = (date: string, over: Partial<SkemaMonthData['days'][number]> = {}) => ({
      date, plannedHours: 7.4, closureDay: false, customaryDay: false, customaryDayHours: 0, onFlexScheme: true, flexDailyCreditCapHours: null, ...over,
    })
    const w2d: SkemaMonthData = {
      ...stable.data,
      absenceTypes: [{ type: 'VACATION', label: 'Ferie', fullDayOnly: false }],
      catalogs: { projects: [], absenceTypes: [{ type: 'VACATION', label: 'Ferie', fullDayOnly: false }] },
      absences: [{ date: '2026-03-03', absenceType: 'VACATION', hours: 7.4, feriedage: 1, creditedHours: 7.0 }],
      workTime: [{ date: '2026-03-06', intervals: [{ start: '08:00:00', end: '11:00:00', invalid: false }] }],
      dailyNorm: [
        { date: '2026-03-03', hours: 7.0 },
        { date: '2026-03-05', hours: 7.4 },
        { date: '2026-03-06', hours: 7.4 },
      ],
      days: [
        day('2026-03-03', { plannedHours: 7.0 }),
        day('2026-03-05', { closureDay: true }),
        day('2026-03-06', { customaryDay: true, customaryDayHours: 7.4 }),
      ],
    }
    const original = stable.data
    stable.data = w2d
    try {
      const { container } = renderWithCalendar('2026-03-11', <ManagerSkemaGrid employeeId="emp001" year={2026} month={3} />)
      const row = (label: string) =>
        Array.from(container.querySelectorAll('tbody tr')).find((r) => r.querySelector('td')?.textContent?.startsWith(label))!
      const cell = (label: string, d: number) => row(label).querySelectorAll('td')[d].textContent
      expect(cell('Diff. fra normtid', 5)).toBe('-7,4')
      expect(cell('Kutymefridag / lukkedag', 5)).toBe('lukket')
      expect(cell('Diff. fra normtid', 6)).toBe('0,0')
      expect(cell('Kutymefridag / lukkedag', 6)).toBe('4,4')
      expect(cell('Ferie', 3)).toBe('7,4(7)')
      expect(container.textContent).toContain('Ferie 3. marts: gemt 7,4 t, medregnet 7 t, fordi dagen ikke har plads til mere.')
    } finally {
      stable.data = original
    }
  })
})

// S154 RED TASK-15410-T (ruling step4-c1 24; REF A5): the leader's grid shows the total payroll records,
// so the accepted blank days carry their difference there too. Red on the base: the blank Fridays are ''
// and the total is +26,6.
describe('ManagerSkemaGrid — the accepted blank days of a sent month (S154)', () => {
  // Over the real hook and a mocked network, so it holds wherever the served list is applied.
  it('shows -5,9 on each blank Friday and +3,0 for the month (REF A4)', async () => {
    const served = march({
      norm: () => 5.92,
      worked: WEEKDAYS.filter((d) => !FRIDAYS.includes(d)),
      approval: approval('EMPLOYEE_APPROVED', FRIDAYS),
    })
    storeTestLogin()
    vi.stubGlobal('fetch', vi.fn(async () => ({
      ok: true,
      status: 200,
      headers: new Headers(),
      json: async () => served,
      text: async () => JSON.stringify(served),
    })))
    stable.real = true
    try {
      const { container } = renderWithCalendar('2026-03-31', <ManagerSkemaGrid employeeId="emp001" year={2026} month={3} />)
      await screen.findByRole('table')
      const cells = Array.from(container.querySelectorAll('tbody tr'))
        .find((r) => r.querySelector('td')?.textContent?.startsWith('Diff. fra normtid'))!
        .querySelectorAll('td')
      for (const d of FRIDAYS) expect(cells[d].textContent).toBe('-5,9')
      expect(cells[cells.length - 1].textContent).toBe('+3,0')
    } finally {
      stable.real = false
      vi.unstubAllGlobals()
    }
  })
})

// S156 RED, TASK-15601-T (K1; REF A-3): the opened month names the blank weekdays on its first line.
// RED on the base: no such line ("Unable to find an element with the text: Tomme dage: ...").
describe('ManagerSkemaGrid — the line naming the blank weekdays (S156)', () => {
  const original = stable.data
  const renderWith = (blankDays: number[]) => {
    stable.data = { ...original, approval: approval('EMPLOYEE_APPROVED', blankDays) }
    return renderWithCalendar('2026-03-31', <ManagerSkemaGrid employeeId="emp001" year={2026} month={3} />)
  }
  const firstLine = () => screen.getByTestId('manager-skema-emp001').firstElementChild!.textContent

  it.each([
    [[3], 'Tom dag: 3. marts'],
    [[3, 4], 'Tomme dage: 3. og 4. marts'],
    [[3, 4, 5, 6], 'Tomme dage: 3., 4., 5. og 6. marts'],
    [[5, 3], 'Tomme dage: 3. og 5. marts'],
  ])('%j reads "%s"', (days, line) => {
    try {
      renderWith(days)
      expect(firstLine()).toBe(line)
    } finally {
      stable.data = original
    }
  })

  it('shows no line for a month without blank weekdays, or without a month to approve', () => {
    try {
      const withDays = renderWith([3])
      expect(firstLine()).toBe('Tom dag: 3. marts')
      withDays.unmount()

      const none = renderWith([])
      expect(screen.queryByText(/^Tom(me)? dage?:/)).toBeNull()
      none.unmount()

      stable.data = { ...original, approval: null }
      renderWithCalendar('2026-03-31', <ManagerSkemaGrid employeeId="emp001" year={2026} month={3} />)
      expect(screen.queryByText(/^Tom(me)? dage?:/)).toBeNull()
    } finally {
      stable.data = original
    }
  })
})
