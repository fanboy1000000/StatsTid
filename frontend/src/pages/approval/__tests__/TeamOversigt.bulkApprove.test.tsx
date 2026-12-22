// TASK-15242 (AC-24, QUAL-314) — a leader approves only the ticked months they can see:
// ticks belong to one month and only visible rows count; each failed month is named with the
// person and the reason, and the message stays until closed or the next approval starts.
// Harness: the sibling TeamOversigt.test.tsx (auth mock, fetch mock, renderWithCalendar).
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { screen, waitFor, within, act } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { TeamOversigt } from '../TeamOversigt'
import { renderWithCalendar } from '../../../test/renderWithCalendar'
import type { TeamOverviewRow } from '../../../hooks/useTeamOverview'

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

function row(over: Partial<TeamOverviewRow>): TeamOverviewRow {
  return {
    periodId: 'p', employeeId: 'emp', displayName: 'X', agreement: 'AC', status: 'SUBMITTED',
    submittedAt: '2026-03-29T10:00:00Z', decisionAt: null, rejectionReason: null,
    normExpected: 147, normRegistered: 140, flexBalance: 0, flexBalanceMonth: '2026-02',
    flexBalanceState: 'recorded', flexOutcome: null, overtime: 0, ferieUsed: 5, ferieTotal: 25,
    awayToday: false, hasWarning: false, payrollExported: false, payrollExportedAt: null,
    ...over,
  }
}

/** The same three people every month, with that month's own period ids. */
function teamFor(month: number): TeamOverviewRow[] {
  return [
    row({ periodId: `anna-${month}`, employeeId: 'emp001', displayName: 'Anna Berg' }),
    row({ periodId: `emil-${month}`, employeeId: 'emp005', displayName: 'Emil Holm', hasWarning: true }),
    row({ periodId: `bo-${month}`, employeeId: 'emp002', displayName: 'Bo Dahl', status: 'APPROVED' }),
  ]
}

function response(body: unknown, status = 200) {
  return {
    ok: status >= 200 && status < 300,
    status,
    headers: new Headers(),
    json: async () => body,
    text: async () => JSON.stringify(body),
  }
}

let approved: string[] = []

/** Serve the month the URL asks for; `approve` answers each approval. */
function serve(approve: (periodId: string) => unknown = () => response({ status: 'APPROVED' })) {
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    const m = /\/api\/approval\/([^/]+)\/approve/.exec(url)
    if (m && init?.method === 'POST') {
      approved.push(m[1])
      return approve(m[1])
    }
    const overview = /team-overview.*[?&]month=(\d+)/.exec(url)
    if (overview) return response({ employees: teamFor(Number(overview[1])) })
    return response({})
  })
}

async function renderPage() {
  renderWithCalendar('2026-03-15', <MemoryRouter><TeamOversigt /></MemoryRouter>)
  await screen.findByText('Anna Berg')
}

const box = (name: string) => screen.getByRole('checkbox', { name: `Vælg ${name}` })
const bulkButton = () => screen.queryByRole('button', { name: /Godkend \d+ valgte/ })

beforeEach(() => {
  mockFetch.mockReset()
  approved = []
})
afterEach(() => {
  vi.useRealTimers()
})

describe('TeamOversigt — ticks belong to one month and to visible rows (AC-24)', () => {
  // RED conditions: the tick is kept by employee, so April shows "Godkend 1 valgte" with Anna ticked.
  it('clears the ticks on a change of month, and does not bring them back on return', async () => {
    const user = userEvent.setup()
    serve()
    await renderPage()
    await user.click(box('Anna Berg'))

    await user.click(screen.getByRole('button', { name: /Næste/ }))
    await screen.findByText('Anna Berg')
    expect(box('Anna Berg')).not.toBeChecked()
    expect(bulkButton()).toBeNull()

    await user.click(screen.getByRole('button', { name: /Forrige/ }))
    await screen.findByText('Anna Berg')
    expect(box('Anna Berg')).not.toBeChecked()
    expect(bulkButton()).toBeNull()
  })

  // RED conditions: the button counts and sends the hidden tick too ("Godkend 2 valgte").
  it('neither counts nor approves a ticked row hidden by the search', async () => {
    const user = userEvent.setup()
    serve()
    await renderPage()
    await user.click(box('Anna Berg'))
    await user.click(box('Emil Holm'))
    await user.type(screen.getByLabelText('Søg medarbejder'), 'anna')

    await user.click(screen.getByRole('button', { name: 'Godkend 1 valgte' }))
    await screen.findByText('1 godkendt')
    expect(approved).toEqual(['anna-3'])
  })

  // RED conditions: the same, with the row hidden by a filter chip.
  it('neither counts nor approves a ticked row hidden by a filter chip', async () => {
    const user = userEvent.setup()
    serve()
    await renderPage()
    await user.click(box('Anna Berg'))
    await user.click(box('Emil Holm'))
    await user.click(screen.getByRole('button', { name: /^Advarsel/ }))

    await user.click(screen.getByRole('button', { name: 'Godkend 1 valgte' }))
    await screen.findByText('1 godkendt')
    expect(approved).toEqual(['emil-3'])
  })

  // GUARD. Mutation: "Vælg alle" ticks every row of the team instead of the visible approvable ones.
  it('"Vælg alle" takes the visible approvable rows and no others', async () => {
    const user = userEvent.setup()
    serve()
    await renderPage()
    await user.type(screen.getByLabelText('Søg medarbejder'), 'anna')
    await user.click(screen.getByRole('checkbox', { name: 'Vælg alle' }))
    await user.clear(screen.getByLabelText('Søg medarbejder'))

    expect(box('Anna Berg')).toBeChecked()
    expect(box('Emil Holm')).not.toBeChecked()
    expect(box('Bo Dahl')).not.toBeChecked()
    expect(screen.getByRole('button', { name: 'Godkend 1 valgte' })).toBeInTheDocument()
  })
})

describe('TeamOversigt — failed approvals are named (AC-24)', () => {
  const conflict = () => response({ error: 'Period status changed concurrently; refresh and retry.' }, 409)

  async function approveBoth(user: ReturnType<typeof userEvent.setup>) {
    await user.click(screen.getByRole('checkbox', { name: 'Vælg alle' }))
    await user.click(screen.getByRole('button', { name: 'Godkend 2 valgte' }))
  }

  // RED conditions: no element names the person and the reason; only a counting toast that goes
  // away after 4 s.
  it('names each failed month with person and reason, without the succeeded ones, until closed', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    serve(id => (id.startsWith('anna') ? conflict() : response({ status: 'APPROVED' })))
    await renderPage()
    await approveBoth(user)

    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent('marts 2026')
    expect(alert).toHaveTextContent('Anna Berg: måneden er ændret eller behandlet i mellemtiden')
    expect(alert).not.toHaveTextContent('Emil Holm')
    act(() => { vi.advanceTimersByTime(60_000) })
    expect(screen.getByRole('alert')).toHaveTextContent('Anna Berg')

    await user.click(within(screen.getByRole('alert')).getByRole('button', { name: 'Luk besked' }))
    expect(screen.queryByRole('alert')).toBeNull()
  })

  // RED conditions: no alert at all. Each refusal is worded from the server's answer.
  it('gives each person their own reason', async () => {
    const user = userEvent.setup()
    serve(id => (id.startsWith('anna')
      ? response({ error: 'Access denied', reason: 'the sender of a month cannot approve or reject it (four-eyes)' }, 403)
      : response({ error: 'work_time_interval_unreadable', message: 'Arbejdstiden kan ikke læses på 02-03-2026.' }, 422)))
    await renderPage()
    await approveBoth(user)

    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent('Anna Berg: du har selv indsendt måneden og kan derfor ikke godkende den')
    expect(alert).toHaveTextContent('Emil Holm: Arbejdstiden kan ikke læses på 02-03-2026.')
  })

  // RED conditions: no alert to begin with.
  it('removes the message when the next approval starts', async () => {
    const user = userEvent.setup()
    let fail = true
    serve(id => (fail && id.startsWith('anna') ? conflict() : response({ status: 'APPROVED' })))
    await renderPage()
    await approveBoth(user)
    await screen.findByRole('alert')

    fail = false
    await user.click(await screen.findByRole('button', { name: 'Godkend 1 valgte' }))
    await waitFor(() => expect(screen.queryByRole('alert')).toBeNull())
  })

  // RED conditions: the single row "Godkend" does not clear the message (there is none today).
  it('removes the message when a single row approval starts', async () => {
    const user = userEvent.setup()
    serve(id => (id.startsWith('anna') ? conflict() : response({ status: 'APPROVED' })))
    await renderPage()
    await approveBoth(user)
    await screen.findByRole('alert')
    await screen.findByText('Emil Holm')

    const emil = await screen.findByTestId('team-row-emp005')
    await user.click(within(emil).getByRole('button', { name: 'Godkend' }))
    await waitFor(() => expect(screen.queryByRole('alert')).toBeNull())
  })

  // RED conditions: the reload after the approval asks for the month the button was pressed in,
  // so March's rows replace April's under the April heading.
  it('reloads the month on screen when a single approval ends after a month change', async () => {
    const user = userEvent.setup()
    let release: (v: unknown) => void = () => {}
    serve(() => new Promise(resolve => { release = resolve }))
    await renderPage()
    await user.click(within(screen.getByTestId('team-row-emp001')).getByRole('button', { name: 'Godkend' }))

    await user.click(screen.getByRole('button', { name: /Næste/ }))
    await screen.findByText('Anna Berg')
    mockFetch.mockClear()
    await act(async () => { release(response({ status: 'APPROVED' })) })

    await screen.findByText('Anna Berg godkendt.')
    const reloads = mockFetch.mock.calls.map(c => String(c[0])).filter(u => u.includes('team-overview'))
    expect(reloads).toHaveLength(1)
    expect(reloads[0]).toMatch(/month=4(?!\d)/)
  })

  // RED conditions: the loop finishing in March deletes, by employee, the tick made in April, and
  // reloads March under the April heading.
  it('keeps a tick made in another month while a bulk approval is still running', async () => {
    const user = userEvent.setup()
    let release: (v: unknown) => void = () => {}
    serve(() => new Promise(resolve => { release = resolve }))
    await renderPage()
    await user.click(box('Anna Berg'))
    await user.click(screen.getByRole('button', { name: 'Godkend 1 valgte' }))

    await user.click(screen.getByRole('button', { name: /Næste/ }))
    await screen.findByText('Anna Berg')
    await user.click(box('Anna Berg'))
    await act(async () => { release(response({ status: 'APPROVED' })) })

    await screen.findByText('1 godkendt')
    expect(box('Anna Berg')).toBeChecked()
    expect(approved).toEqual(['anna-3'])
  })
})
