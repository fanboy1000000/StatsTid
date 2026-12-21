// TASK-15112 (AC-1c) — the leader's team overview opens on the month in `?year=&month=`, with the
// month grid's own checks (SkemaPage): an integer year 2000-2100 and an integer month 1-12, each
// field on its own; anything else falls back to the server-confirmed day's year / month.
// Harness: the sibling TeamOversigt.test.tsx (auth mock, fetch mock, renderWithCalendar).
import { describe, it, expect, vi, beforeEach } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { TeamOversigt } from '../TeamOversigt'
import { renderWithCalendar } from '../../../test/renderWithCalendar'

vi.mock('../../../contexts/AuthContext', () => ({
  useAuth: () => ({
    token: 'test-token',
    user: { employeeId: 'MGR03', role: 'LocalLeader' },
    role: 'LocalLeader',
    orgId: 'STY01',
    agreementCode: 'AC',
    scopes: [],
    isAuthenticated: true,
    login: vi.fn(),
    logout: vi.fn(),
  }),
}))

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)
const mockStorage: Record<string, string> = { statstid_token: 'test-token' }
vi.stubGlobal('localStorage', {
  getItem: (key: string) => mockStorage[key] ?? null,
  setItem: (key: string, val: string) => { mockStorage[key] = val },
  removeItem: (key: string) => { delete mockStorage[key] },
})

const TODAY = '2026-03-15' // the server-confirmed day: March 2026

beforeEach(() => {
  mockFetch.mockReset()
  mockFetch.mockImplementation(async () => ({
    ok: true,
    status: 200,
    headers: new Headers(),
    json: async () => ({ employees: [] }),
    text: async () => '{"employees":[]}',
  }))
})

function renderAt(search: string) {
  return renderWithCalendar(
    TODAY,
    <MemoryRouter initialEntries={[`/godkend/oversigt${search}`]}>
      <TeamOversigt />
    </MemoryRouter>,
  )
}

/** The overview request the page sent: its URL. */
function overviewUrl(): string {
  const call = mockFetch.mock.calls.find(
    (c: unknown[]) => typeof c[0] === 'string' && (c[0] as string).includes('/api/approval/team-overview'),
  )
  return call?.[0] as string
}

async function expectOpensOn(label: string, year: number, month: number) {
  await waitFor(() => expect(overviewUrl()).toBeDefined())
  expect(screen.getByTestId('month-label')).toHaveTextContent(label)
  expect(overviewUrl()).toContain(`year=${year}`)
  expect(overviewUrl()).toMatch(new RegExp(`month=${month}(?!\\d)`))
}

describe('TeamOversigt — opens on the month in the address (AC-1c)', () => {
  // Kind F. Red conditions: the page ignores the address and opens on today's March 2026, so the
  // label is not "November 2024" and the request carries year=2026&month=3. Today is far from the
  // address's month so the address must win on its own terms.
  it('opens on ?year=2024&month=11', async () => {
    renderAt('?year=2024&month=11')
    await expectOpensOn('November 2024', 2024, 11)
  })

  // Kind R for every case below (the base already opens on today's month). Red conditions (MT-1):
  // the range checks are removed, so the out-of-range field is accepted. The other field equals
  // today's value, so the expectation is today's month under either reading of "anything else".
  it('ignores year 1999', async () => {
    renderAt('?year=1999&month=3')
    await expectOpensOn('Marts 2026', 2026, 3)
  })

  it('ignores year 2101', async () => {
    renderAt('?year=2101&month=3')
    await expectOpensOn('Marts 2026', 2026, 3)
  })

  it('ignores month 0', async () => {
    renderAt('?year=2026&month=0')
    await expectOpensOn('Marts 2026', 2026, 3)
  })

  it('ignores month 13', async () => {
    renderAt('?year=2026&month=13')
    await expectOpensOn('Marts 2026', 2026, 3)
  })

  it('ignores a non-integer month', async () => {
    renderAt('?year=2026&month=3.5')
    await expectOpensOn('Marts 2026', 2026, 3)
  })

  it('ignores a non-integer year', async () => {
    renderAt('?year=2026.5&month=3')
    await expectOpensOn('Marts 2026', 2026, 3)
  })

  it('opens on today when there is no address', async () => {
    renderAt('')
    await expectOpensOn('Marts 2026', 2026, 3)
  })
})
