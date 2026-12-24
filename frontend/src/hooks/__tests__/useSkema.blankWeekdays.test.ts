// S154 TASK-15410-T — what a sent month shows for its accepted blank days (plan PLAN-s154 contract K1,
// "the month read"; REF A5; criteria A-18 and A-19; rulings step4-c1 6, step4-c2 1).
//
// The month read serves `approval.blankWeekdays`. For exactly those days the page shows the ordinary
// daily difference; it never works out blank days itself. K1 and K6 name no argument through which the
// month arithmetic of `useSkema` receives those days, so the figures are read where the person reads
// them: the grid, the Flex card and the day panel, over a mocked network.
//
// Red conditions (S154 RED, on the base): the page leaves a blank day empty, so each listed day's cell
// is '' where a signed figure is expected, and the month's total keeps only the worked days (+26,6 in
// the example instead of +3,0).
// GUARD (S154 GUARD): passes on the base; its mutation is named beside it.
// Deliberate error M27 (the page works out blank days itself): the leaver case fails, showing -7,4 on
// 16 to 31 March.
import { createElement } from 'react'
import { MemoryRouter } from 'react-router'
import { screen, fireEvent, within, waitFor } from '@testing-library/react'
import { renderWithCalendar } from '../../test/renderWithCalendar'
import { storeTestLogin } from '../../test/login'
import { SkemaPage } from '../../pages/SkemaPage'
import { approval, march, marchDate, marchSummary, FRIDAYS, WEEKDAYS } from '../../test/skemaMonthFixtures'
import type { SkemaMonthData } from '../../types'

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

let month: SkemaMonthData

const answer = (body: unknown) => ({
  ok: true,
  status: 200,
  headers: new Headers(),
  json: async () => body,
  text: async () => JSON.stringify(body),
})

beforeEach(() => {
  storeTestLogin()
  mockFetch.mockReset()
  mockFetch.mockImplementation(async (url: string) => {
    if (url.includes('/api/skema/emp001/month')) return answer(month)
    if (url.includes('/summary')) return answer(marchSummary)
    return answer({ success: true, violations: [], warnings: [] })
  })
})

async function show(data: SkemaMonthData) {
  month = data
  const view = renderWithCalendar(
    '2026-03-31',
    createElement(
      MemoryRouter,
      { initialEntries: ['/tid/registrering?year=2026&month=3'] },
      createElement(SkemaPage),
    ),
  )
  await screen.findByText('Drift & support')
  await screen.findByText(/Denne måned/)
  const row = () => {
    const found = Array.from(view.container.querySelectorAll('tbody tr')).find((r) =>
      r.querySelector('td')?.textContent?.startsWith('Diff. fra normtid'),
    )
    if (!found) throw new Error('no difference row')
    return Array.from(found.querySelectorAll('td'))
  }
  return {
    /** The difference cell of a day of March. */
    cell: (d: number) => row()[d].textContent,
    total: () => row()[row().length - 1].textContent,
    card: () => screen.getByText('Flex saldo').closest('[class*="card"]')!.textContent,
  }
}

// REF A4: 0.8 of full time, 7.40 hours Monday to Thursday, a norm of 5.92 on every weekday.
const MON_TO_THU = WEEKDAYS.filter((d) => !FRIDAYS.includes(d))
const example = (a: SkemaMonthData['approval']) => march({ norm: () => 5.92, worked: MON_TO_THU, approval: a })

describe('S154 RED a sent month shows the accepted blank days (A-18)', () => {
  // 18 days x 1.48 = 26.64; less 4 x 5.92 = 23.68; +2.96, shown with the grid's one decimal as +3,0.
  it.each(['SUBMITTED', 'EMPLOYEE_APPROVED', 'APPROVED'] as const)(
    '%s: each blank Friday shows -5,9 and the grid and the Flex card show +3,0',
    async (status) => {
      const view = await show(example(approval(status, FRIDAYS)))

      for (const d of FRIDAYS) expect(view.cell(d)).toBe('-5,9')
      expect(view.cell(2)).toBe('+1,5')
      expect(view.total()).toBe('+3,0')
      expect(view.card()).toContain('Denne måned +3,0 t')
    },
  )

  it('a part-paid customary day (norm 7.40, credit 3.70) shows -3,7', async () => {
    const view = await show(
      march({
        row: (d) => (d === 10 ? { customaryDay: true, customaryDayHours: 3.7 } : {}),
        approval: approval('EMPLOYEE_APPROVED', [10]),
      }),
    )

    expect(view.cell(10)).toBe('-3,7')
    expect(view.total()).toBe('-3,7')
    expect(view.card()).toContain('Denne måned -3,7 t')
  })

  it("a change of working-time fraction within the month: each blank day counts its own day's norm", async () => {
    const view = await show(
      march({ norm: (d) => (d < 16 ? 7.4 : 3.7), approval: approval('EMPLOYEE_APPROVED', [6, 27]) }),
    )

    expect(view.cell(6)).toBe('-7,4')
    expect(view.cell(27)).toBe('-3,7')
    expect(view.total()).toBe('-11,1')
    expect(view.card()).toContain('Denne måned -11,1 t')
  })

  it('a month partly off the flex scheme: a blank day off the scheme is marked and stays out of the total', async () => {
    const view = await show(
      march({ row: (d) => (d >= 16 ? { onFlexScheme: false } : {}), approval: approval('EMPLOYEE_APPROVED', [6, 27]) }),
    )

    expect(view.cell(6)).toBe('-7,4')
    expect(view.cell(27)).toBe('-7,4ikke flex')
    expect(view.total()).toBe('-7,4')
    expect(view.card()).toContain('Denne måned -7,4 t')
  })

  it('a legacy SUBMITTED month: the day panel shows the same figure as the grid', async () => {
    await show(example(approval('SUBMITTED', FRIDAYS)))

    fireEvent.click(screen.getByRole('button', { name: `Registrér arbejdstid ${marchDate(6)}` }))
    const panel = await screen.findByRole('dialog')

    await waitFor(() =>
      expect(within(panel).getByText('Diff. fra normtid').nextElementSibling?.textContent).toBe('-5,9 t'),
    )
  })
})

describe('S154 RED the page takes the blank days from the server (A-19, M27)', () => {
  // The leaver's last day is Friday 13 March. The month read still serves a norm for 16 to 31; only the
  // stored list says which days count.
  it('a leaver whose last day is 13 March: -7,4 for the 13th and no debt for 16 to 31 March', async () => {
    const view = await show(
      march({ worked: WEEKDAYS.filter((d) => d < 13), approval: approval('EMPLOYEE_APPROVED', [13]) }),
    )

    expect(view.cell(13)).toBe('-7,4')
    for (const d of WEEKDAYS.filter((d) => d > 13)) expect(view.cell(d)).toBe('')
    expect(view.total()).toBe('-7,4')
    expect(view.card()).toContain('Denne måned -7,4 t')
  })
})

describe('S154 GUARD a month that is not sent is as before (A-18, A-20)', () => {
  // Mutation that turns these red: the difference of a blank weekday is computed whether or not the day
  // is in the served list (the total becomes +3,0 and Friday 6 shows -5,9).
  it.each([
    ['no period', null],
    ['DRAFT', approval('DRAFT')],
    ['REJECTED', approval('REJECTED')],
  ])('%s: the blank Fridays stay empty and the month shows +26,6', async (_name, state) => {
    const view = await show(example(state))

    for (const d of FRIDAYS) expect(view.cell(d)).toBe('')
    expect(view.total()).toBe('+26,6')
    expect(view.card()).toContain('Denne måned +26,6 t')
  })
})
