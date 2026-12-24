// S155 TASK-15509-T — hours on a project that is no longer offered (PLAN-s155 contract K1, "The row
// on Skema"; REF C1, criterion C-3). A code is "not offered" when it is not in `catalogs.projects`,
// whatever rows the person has chosen: an unknown project, a closed one and one of a former
// organisation all look like that to the page.
//
// Red conditions (S155 RED, on the base 4ce95d22): the page shows no row for a code the person has
// not chosen ("Unable to find an element with the text: X-99 (ikke et aktivt projekt)"); without
// chosen rows it shows an editable row labelled by the bare code; and the note counts it among
// "skjulte rækker" ("2 skjulte rækker ..." where 1 is expected).
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { screen, within, fireEvent } from '@testing-library/react'
import { approval, march, marchDate, type Approval } from '../../test/skemaMonthFixtures'
import { advance, openMarch, startServer, type FakeServer } from '../../test/skemaPageServer'
import type { SkemaMonthData } from '../../types'

vi.mock('../../contexts/AuthContext', () => ({
  useAuth: () => ({ user: { employeeId: 'emp001', role: 'Employee' }, role: 'Employee', orgId: 'STY01', agreementCode: 'AC' }),
}))

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

let server: FakeServer
beforeEach(() => { server = startServer(mockFetch) })
afterEach(() => { vi.useRealTimers() })

const OTHER = { projectId: 'p-udv', projectCode: 'UDV', projectName: 'Udvikling', sortOrder: 1 }
const label = (code: string) => `${code} (ikke et aktivt projekt)`
const removeName = (code: string, day: number) => `Fjern timer på ${code}, ${day}. marts`

/** March with hours on X-99 (3rd), GAMMEL (4th) and the active project (5th). The person has chosen
    only "Drift & support". */
function month(patch: Partial<SkemaMonthData> = {}): SkemaMonthData {
  return {
    ...march(),
    entries: [
      { date: marchDate(3), projectCode: 'X-99', hours: 5 },
      { date: marchDate(4), projectCode: 'GAMMEL', hours: 2 },
      { date: marchDate(5), projectCode: 'DRIFT', hours: 1 },
    ],
    ...patch,
  }
}
const row = (code: string) => screen.getByText(label(code)).closest('tr')!

describe('S155 RED C-3: the row for a project that is not offered (M35)', () => {
  it.each([
    ['chosen rows that do not include it', month()],
    // With no chosen rows the server lists every project it offers (SkemaEndpoints' month read).
    ['no chosen rows', month({ rowPreferences: { configured: false, projects: march().catalogs.projects, absenceTypes: [] } })],
  ])('%s: each code has a row with its hours, which cannot be changed', async (_how, data) => {
    server.march = data
    await openMarch()

    for (const [code, day, hours] of [['X-99', 3, '5'], ['GAMMEL', 4, '2']] as const) {
      expect(row(code)).toHaveTextContent(hours)
      expect(within(row(code)).queryAllByRole('textbox')).toHaveLength(0)
      expect(within(row(code)).getAllByRole('button')).toHaveLength(1)
      expect(within(row(code)).getByRole('button', { name: removeName(code, day) })).toBeInTheDocument()
    }
    // The active project is still editable and is not called inactive.
    expect(screen.getByLabelText('Drift & support dag 5')).toBeInTheDocument()
    expect(screen.queryByText(label('DRIFT'))).not.toBeInTheDocument()
    expect(screen.queryByText(label('Drift & support'))).not.toBeInTheDocument()
  })

  it('"N skjulte rækker" counts a hidden active project and not these rows', async () => {
    server.march = month({
      catalogs: { projects: [march().catalogs.projects[0], OTHER], absenceTypes: march().catalogs.absenceTypes },
      entries: [...month().entries, { date: marchDate(6), projectCode: 'UDV', hours: 1 }],
    })
    await openMarch()

    expect(screen.getByText('1 skjulte rækker har timer i denne måned')).toBeInTheDocument()
    expect(screen.queryByText(label('UDV'))).not.toBeInTheDocument()
  })

  it('the button removes the hours through the existing clear, and posts no hours', async () => {
    server.march = month()
    await openMarch()

    fireEvent.click(screen.getByRole('button', { name: removeName('X-99', 3) }))
    await advance(1100)

    expect(server.saves).toHaveLength(1)
    expect(server.saves[0].cleared?.entries).toEqual([{ date: marchDate(3), projectCode: 'X-99' }])
    expect(server.saves[0].entries ?? []).toEqual([])
    expect(screen.queryByRole('button', { name: removeName('X-99', 3) })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: removeName('GAMMEL', 4) })).toBeInTheDocument()
  })

  it.each(['EMPLOYEE_APPROVED', 'APPROVED'] as Approval['status'][])(
    'a %s month shows the row without buttons',
    async (status) => {
      server.march = month({ approval: approval(status) })
      await openMarch()

      expect(row('X-99')).toHaveTextContent('5')
      expect(within(row('X-99')).queryByRole('button')).not.toBeInTheDocument()
      expect(within(row('X-99')).queryByRole('textbox')).not.toBeInTheDocument()
    },
  )
})
