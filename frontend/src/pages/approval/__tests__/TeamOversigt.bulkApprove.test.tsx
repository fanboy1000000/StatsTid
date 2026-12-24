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
    periodId: 'p', periodVersion: 2, employeeId: 'emp', displayName: 'X', agreement: 'AC', status: 'SUBMITTED',
    submittedAt: '2026-03-29T10:00:00Z', decisionAt: null, rejectionReason: null,
    normExpected: 147, normRegistered: 140, flexBalance: 0, flexBalanceMonth: '2026-02',
    managerDeadline: '2026-04-05', flexBalanceState: 'recorded', flexOutcome: null, overtime: 0, ferieUsed: 5, ferieTotal: 25,
    awayToday: false, hasWarning: false, payrollExported: false, payrollExportedAt: null,
    blankWeekdays: [], ...over,
  }
}

/** Statuses the server has moved on from the fixture's, by employee id. */
let moved: Record<string, TeamOverviewRow['status']> = {}
/** When set, the overview answers with this promise instead. */
let heldOverview: Promise<unknown> | null = null

/** The same three people every month, with that month's own period ids. */
function teamFor(month: number): TeamOverviewRow[] {
  return [
    row({ periodId: `anna-${month}`, employeeId: 'emp001', displayName: 'Anna Berg' }),
    row({ periodId: `emil-${month}`, employeeId: 'emp005', displayName: 'Emil Holm', hasWarning: true }),
    row({ periodId: `bo-${month}`, employeeId: 'emp002', displayName: 'Bo Dahl', status: 'APPROVED' }),
  ].map(r => ({ ...r, status: moved[r.employeeId] ?? r.status }))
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
function serve(
  approve: (periodId: string) => unknown = () => response({ status: 'APPROVED' }),
  other: () => unknown = () => response({}),
) {
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    const m = /\/api\/approval\/([^/]+)\/approve/.exec(url)
    if (m && init?.method === 'POST') {
      approved.push(m[1])
      return approve(m[1])
    }
    const overview = /team-overview.*[?&]month=(\d+)/.exec(url)
    if (overview) return heldOverview ?? response({ employees: teamFor(Number(overview[1])) })
    return other()
  })
}

async function renderPage() {
  renderWithCalendar('2026-03-15', <MemoryRouter><TeamOversigt /></MemoryRouter>)
  await screen.findByText('Anna Berg')
}

const box = (name: string) => screen.getByRole('checkbox', { name: `Vælg ${name}` })
const bulkButton = () => screen.queryByRole('button', { name: /Godkend \d+ valgte/ })
const rowButton = (employeeId: string, name: string) =>
  within(screen.getByTestId(`team-row-${employeeId}`)).getByRole('button', { name })

/** A server answer the test releases itself. */
function held() {
  let release: (v: unknown) => void = () => {}
  const promise = new Promise(resolve => { release = resolve })
  return { promise, release: (v: unknown) => act(async () => { release(v) }) }
}

beforeEach(() => {
  mockFetch.mockReset()
  approved = []
  moved = {}
  heldOverview = null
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

    await user.click(box('Anna Berg'))
    await user.click(screen.getByRole('button', { name: /Forrige/ }))
    await screen.findByText('Anna Berg')
    await user.click(screen.getByRole('button', { name: /Næste/ }))
    await screen.findByText('Anna Berg')
    expect(box('Anna Berg')).not.toBeChecked()
    expect(bulkButton()).toBeNull()
  })

  // GUARD. Mutation: delete setSelected({}) from that arrow's handler. The old month's count then
  // stays on the button, under the new month's heading, until the new list arrives.
  it.each(['Forrige', 'Næste'])('%s drops the ticks before the new list has loaded', async arrow => {
    const user = userEvent.setup()
    serve()
    await renderPage()
    await user.click(box('Anna Berg'))
    heldOverview = held().promise
    await user.click(screen.getByRole('button', { name: new RegExp(arrow) }))

    await screen.findByText('Henter teamoversigt…')
    expect(bulkButton()).toBeNull()
  })

  // RED conditions: the button stays enabled while the table is replaced by "Henter teamoversigt…".
  it('disables the bulk button while the list loads', async () => {
    const user = userEvent.setup()
    serve()
    await renderPage()
    await user.click(box('Anna Berg'))
    await user.click(rowButton('emp005', 'Afvis'))
    const reload = held()
    heldOverview = reload.promise
    // A rejection needs a reason (S155, K2).
    await user.type(within(screen.getByRole('dialog')).getByRole('textbox'), 'Mangler fordeling')
    await user.click(screen.getByRole('button', { name: 'Afvis måned' }))

    await screen.findByText('Henter teamoversigt…')
    expect(screen.getByRole('button', { name: 'Godkend 1 valgte' })).toBeDisabled()
    await reload.release(response({ employees: teamFor(3) }))
    expect(screen.getByRole('button', { name: 'Godkend 1 valgte' })).toBeEnabled()
  })

  // RED conditions: the button is enabled while a single row approval is in flight.
  it('disables the bulk button while a single row approval runs', async () => {
    const user = userEvent.setup()
    const answer = held()
    serve(() => answer.promise)
    await renderPage()
    await user.click(box('Emil Holm'))
    await user.click(rowButton('emp001', 'Godkend'))

    expect(screen.getByRole('button', { name: 'Godkend 1 valgte' })).toBeDisabled()
    await answer.release(response({ status: 'APPROVED' }))
    await waitFor(() => expect(screen.getByRole('button', { name: 'Godkend 1 valgte' })).toBeEnabled())
  })

  // RED conditions: Anna's tick comes back, unasked, when her re-sent month is loaded.
  it('drops a tick when its month is reopened, and does not restore it when sent again', async () => {
    const user = userEvent.setup()
    serve()
    await renderPage()
    await user.click(box('Anna Berg'))

    moved = { emp001: 'DRAFT' }
    await user.click(rowButton('emp005', 'Godkend'))
    await waitFor(() => expect(box('Anna Berg')).toBeDisabled())
    expect(box('Anna Berg')).not.toBeChecked()

    moved = {}
    await user.click(rowButton('emp005', 'Godkend'))
    await waitFor(() => expect(box('Anna Berg')).toBeEnabled())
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
    let second: ReturnType<typeof held> | null = null
    serve(id => second?.promise ?? (id.startsWith('anna') ? conflict() : response({ status: 'APPROVED' })))
    await renderPage()
    await approveBoth(user)
    await screen.findByRole('alert')

    second = held()
    const again = await screen.findByRole('button', { name: 'Godkend 1 valgte' })
    await waitFor(() => expect(again).toBeEnabled())
    await user.click(again)
    expect(screen.queryByRole('alert')).toBeNull()
    await second.release(response({ status: 'APPROVED' }))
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

    await screen.findByText('Anna Berg godkendt for marts 2026.')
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

    await screen.findByText('1 godkendt for marts 2026')
    expect(box('Anna Berg')).toBeChecked()
    expect(approved).toEqual(['anna-3'])
  })
})

describe('TeamOversigt — what a late or missing answer says (AC-24)', () => {
  const lost = () => Promise.reject(new TypeError('Failed to fetch'))
  const unknown = 'intet svar fra serveren – se status i listen'

  // RED conditions: the line reads "ingen forbindelse til serveren" under "Kunne ikke godkende".
  it('words a lost answer as unknown, not as a failure', async () => {
    const user = userEvent.setup()
    serve(id => (id.startsWith('anna') ? lost() : response({ status: 'APPROVED' })))
    await renderPage()
    await user.click(screen.getByRole('checkbox', { name: 'Vælg alle' }))
    await user.click(screen.getByRole('button', { name: 'Godkend 2 valgte' }))

    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent('Ukendt resultat for marts 2026')
    expect(alert).toHaveTextContent(`Anna Berg: ${unknown}`)
    expect(alert).not.toHaveTextContent('Kunne ikke godkende')
  })

  // RED conditions: the line stays although the reloaded list shows the month approved.
  it('removes an unknown line when the reload shows the month approved', async () => {
    const user = userEvent.setup()
    serve(id => {
      if (!id.startsWith('anna')) return response({ error: 'x' }, 409)
      moved = { emp001: 'APPROVED' }
      return lost()
    })
    await renderPage()
    await user.click(screen.getByRole('checkbox', { name: 'Vælg alle' }))
    await user.click(screen.getByRole('button', { name: 'Godkend 2 valgte' }))

    await waitFor(() => expect(box('Anna Berg')).toBeDisabled())
    const alert = screen.getByRole('alert')
    expect(alert).not.toHaveTextContent('Anna Berg')
    expect(alert).not.toHaveTextContent('Ukendt resultat')
    expect(alert).toHaveTextContent('Emil Holm')
  })

  // RED conditions: the single "Godkend" says "Kunne ikke godkende Anna Berg." and does not reload.
  it('words a lost answer to a single approval as unknown and reloads', async () => {
    const user = userEvent.setup()
    serve(() => { moved = { emp001: 'SUBMITTED', emp005: 'APPROVED' }; return lost() })
    await renderPage()
    await user.click(rowButton('emp001', 'Godkend'))

    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent('Ukendt resultat for marts 2026')
    expect(alert).toHaveTextContent(`Anna Berg: ${unknown}`)
    await waitFor(() => expect(box('Emil Holm')).toBeDisabled())
  })

  // GUARD. Mutation: delete the 404 or the self-approval line of refusalReason.
  it.each([
    [409, { error: 'x' }, 'måneden er ændret eller behandlet i mellemtiden'],
    [403, { reason: 'the sender of a month cannot approve or reject it (four-eyes)' }, 'du har selv indsendt måneden og kan derfor ikke godkende den'],
    [403, { reason: 'self-approval is not permitted (segregation of duties)' }, 'du kan ikke godkende din egen måned'],
    [403, { reason: 'No scopes assigned' }, 'du har ikke adgang til at godkende måneden'],
    [404, { error: 'Period not found' }, 'perioden findes ikke længere'],
    [422, { message: 'Måneden ligger uden for ansættelsesperioden.' }, 'Måneden ligger uden for ansættelsesperioden.'],
    [400, {}, 'serveren svarede med en fejl (400)'],
  ])('words a %i refusal %j', async (status, body, text) => {
    const user = userEvent.setup()
    serve(() => response(body, status))
    await renderPage()
    await user.click(box('Anna Berg'))
    await user.click(screen.getByRole('button', { name: 'Godkend 1 valgte' }))
    expect(await screen.findByRole('alert')).toHaveTextContent(`Anna Berg: ${text}`)
  })

  // RED conditions: the toast over April's list does not say the month that was reopened / rejected.
  it('names the month when a reopen ends after a month change', async () => {
    const user = userEvent.setup()
    const answer = held()
    serve(undefined, () => answer.promise)
    await renderPage()
    await user.click(rowButton('emp002', 'Genåbn'))
    await user.click(screen.getByRole('button', { name: /Næste/ }))
    await answer.release(response({}))
    await screen.findByText('Bo Dahl genåbnet for marts 2026.')
  })

  it('names the month when a rejection ends after a month change', async () => {
    const user = userEvent.setup()
    const answer = held()
    serve(undefined, () => answer.promise)
    await renderPage()
    await user.click(rowButton('emp001', 'Afvis'))
    // A rejection needs a reason (S155, K2).
    await user.type(within(screen.getByRole('dialog')).getByRole('textbox'), 'Mangler fordeling')
    await user.click(screen.getByRole('button', { name: 'Afvis måned' }))
    await user.click(screen.getByRole('button', { name: 'Annullér' }))
    await user.click(screen.getByRole('button', { name: /Næste/ }))
    await answer.release(response({}))
    await screen.findByText('Anna Berg afvist for marts 2026.')
  })
})

// S156 GUARD, TASK-15601-T (A-4, second part; ruling 1): blank weekdays add no question to an approval.
// Passes on the base. Mutation: ask for a confirmation (dialog or window.confirm) before approving a month
// with blank weekdays; then no approve request has gone out when the assertion runs.
describe('TeamOversigt — a month with blank weekdays is approved without a new question (S156)', () => {
  function serveBlank() {
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false)
    const rows = teamFor(3).map(r => ({ ...r, blankWeekdays: r.employeeId === 'emp002' ? null : ['2026-03-03', '2026-03-04'] }))
    mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
      const m = /\/api\/approval\/([^/]+)\/approve/.exec(url)
      if (m && init?.method === 'POST') {
        approved.push(m[1])
        return response({ status: 'APPROVED' })
      }
      return response(/team-overview/.test(url) ? { employees: rows } : {})
    })
    return confirm
  }

  it('approves two ticked months with one click', async () => {
    const user = userEvent.setup()
    const confirm = serveBlank()
    await renderPage()
    await user.click(box('Anna Berg'))
    await user.click(box('Emil Holm'))
    await user.click(bulkButton()!)

    await waitFor(() => expect(approved).toEqual(['anna-3', 'emil-3']))
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(confirm).not.toHaveBeenCalled()
    confirm.mockRestore()
  })

  it('approves one month from its row with one click', async () => {
    const user = userEvent.setup()
    const confirm = serveBlank()
    await renderPage()
    await user.click(rowButton('emp001', 'Godkend'))

    await waitFor(() => expect(approved).toEqual(['anna-3']))
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(confirm).not.toHaveBeenCalled()
    confirm.mockRestore()
  })
})
