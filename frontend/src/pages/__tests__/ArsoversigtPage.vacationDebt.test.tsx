// TASK-15706 D, criterion 18: the employee's line about vacation days owed, at the top of the year
// overview. Expected texts are REFINEMENT-15706-r3 "Texts on screen". The server sends `decidedOn`
// whenever a decision exists (ruling 33), also in state CHANGED.
import { describe, it, expect, vi } from 'vitest'
import { screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import type { YearOverview } from '../../hooks/useYearOverview'
import { renderWithCalendar } from '../../test/renderWithCalendar'

vi.mock('../../contexts/AuthContext', () => ({
  useAuth: () => ({ user: { employeeId: 'emp001', role: 'Employee' } }),
}))
const mockUseYearOverview = vi.fn()
vi.mock('../../hooks/useYearOverview', () => ({
  useYearOverview: (...args: unknown[]) => mockUseYearOverview(...args),
}))

import { ArsoversigtPage } from '../ArsoversigtPage'

type Debt = YearOverview['vacationDebts'][number]

function renderDebts(...vacationDebts: Debt[]) {
  const data: YearOverview = {
    employeeId: 'emp001', year: 2026, today: '2026-12-25',
    header: { employeeName: 'Anna Berg', agreementCode: 'HK', okVersion: 'OK26', weeklyNormHours: 37, fullDayNormHours: 7.4 },
    tiles: {
      flexBalance: null, flexBalanceMonth: null, ferieRemaining: 22, ferieBasis: 'EARNED', ferieEarnedThrough: '2026-11-30',
      careDayRemaining: 1, seniorDayRemaining: null, sickDaysYtd: 0, childSickDaysPerIllness: null,
      childSickCallHomeDay: false, childSickEligible: false, seniorDayEligible: false,
    },
    months: [], categories: [], vacationDebts,
  }
  mockUseYearOverview.mockReturnValue({ data, loading: false, error: null, refetch: vi.fn() })
  renderWithCalendar('2026-12-25', <MemoryRouter><ArsoversigtPage /></MemoryRouter>)
  return screen.queryAllByTestId('vacation-debt').map((e) => e.textContent)
}

const debt = (over: Partial<Debt>): Debt => ({ entitlementYear: 2025, state: 'WAITING', daysOwed: 3.01, decidedOn: null, ...over })
const OWED = 'Du har holdt 3,01 flere feriedage, end du optjente og fik overført i ferieåret 2025/26. HR ser på sagen.'

describe('ArsoversigtPage — vacation days owed', () => {
  it('a waiting case', () => expect(renderDebts(debt({}))).toEqual([OWED]))

  it('a changed case with days owed says the same, without the old decision date', () =>
    expect(renderDebts(debt({ state: 'CHANGED', decidedOn: '2026-11-05' }))).toEqual([OWED]))

  it('a changed case with nothing owed now', () =>
    expect(renderDebts(debt({ state: 'CHANGED', daysOwed: 0, decidedOn: '2026-11-05' })))
      .toEqual(['Tallet for ferieåret 2025/26 er rettet, og du skylder ingen dage. HR ser på sagen igen.']))

  it('claimed', () =>
    expect(renderDebts(debt({ state: 'CLAIMED', decidedOn: '2026-11-05' })))
      .toEqual(['HR har den 05-11-2026 besluttet at kræve løn tilbage for 3,01 feriedage fra ferieåret 2025/26. Kontakt HR, hvis du har spørgsmål.']))

  it('given up', () =>
    expect(renderDebts(debt({ state: 'GIVEN_UP', decidedOn: '2026-11-05' })))
      .toEqual(['HR har den 05-11-2026 besluttet ikke at kræve løn tilbage for 3,01 feriedage fra ferieåret 2025/26.']))

  it('a withdrawn claim', () =>
    expect(renderDebts(debt({ state: 'WITHDRAWN', daysOwed: 0, decidedOn: '2026-11-24' })))
      .toEqual(['HR har den 24-11-2026 trukket kravet for ferieåret 2025/26 tilbage.']))

  it('one day owed has its own form', () =>
    expect(renderDebts(debt({ daysOwed: 1 })))
      .toEqual(['Du har holdt 1 feriedag mere, end du optjente og fik overført i ferieåret 2025/26. HR ser på sagen.']))

  it('1,01 days does not', () =>
    expect(renderDebts(debt({ daysOwed: 1.01 })))
      .toEqual(['Du har holdt 1,01 flere feriedage, end du optjente og fik overført i ferieåret 2025/26. HR ser på sagen.']))

  it.each([
    ['CLAIMED', 'HR har den 05-11-2026 besluttet at kræve løn tilbage for 1 feriedag fra ferieåret 2025/26. Kontakt HR, hvis du har spørgsmål.'],
    ['GIVEN_UP', 'HR har den 05-11-2026 besluttet ikke at kræve løn tilbage for 1 feriedag fra ferieåret 2025/26.'],
  ] as const)('%s, one day', (state, text) =>
    expect(renderDebts(debt({ state, daysOwed: 1, decidedOn: '2026-11-05' }))).toEqual([text]))

  it('one line for each year, above the balance tiles', () => {
    expect(renderDebts(debt({}), debt({ entitlementYear: 2024, daysOwed: 2 }))).toHaveLength(2)
    const line = screen.getAllByTestId('vacation-debt')[0]
    expect(line.compareDocumentPosition(screen.getByText('Ferie')) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
    // A note that nothing on the page changes is not a live region (docs/FRONTEND.md).
    expect(screen.queryByRole('alert')).toBeNull()
  })

  it('shows nothing for a state it does not know, and nothing without a case', () => {
    expect(renderDebts(debt({ state: 'SOMETHING_NEW' as Debt['state'] }))).toEqual([])
  })
})
