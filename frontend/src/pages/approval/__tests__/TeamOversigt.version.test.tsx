// TASK-15243 (AC-27, AC-29, AC-41; QUAL-309) - the team overview approves, rejects and reopens the
// version of the month it showed. The real apiClient runs over a stubbed fetch.
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { screen, waitFor, within, act, fireEvent } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { TeamOversigt } from '../TeamOversigt'
import { renderWithCalendar } from '../../../test/renderWithCalendar'
import type { TeamOverviewRow } from '../../../hooks/useTeamOverview'

vi.mock('../../../contexts/AuthContext', () => ({
  useAuth: () => ({
    token: 'test-token', user: { employeeId: 'MGR03', role: 'LocalLeader' }, role: 'LocalLeader',
    orgId: 'STY01', agreementCode: 'AC', scopes: [], isAuthenticated: true, login: vi.fn(), logout: vi.fn(),
  }),
}))

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)
const storage: Record<string, string> = { statstid_token: 'test-token' }
/** Makes the client throw on its next request, as no answer would. */
let throwOnce = false
vi.stubGlobal('localStorage', {
  getItem: (k: string) => {
    if (throwOnce) { throwOnce = false; throw new Error('boom') }
    return storage[k] ?? null
  },
  setItem: (k: string, v: string) => { storage[k] = v },
  removeItem: (k: string) => { delete storage[k] },
})

function row(over: Partial<TeamOverviewRow>): TeamOverviewRow {
  return {
    periodId: 'anna', periodVersion: 3, employeeId: 'emp001', displayName: 'Anna Berg', agreement: 'AC',
    status: 'EMPLOYEE_APPROVED', submittedAt: '2026-03-29T10:00:00Z', decisionAt: null, rejectionReason: null,
    normExpected: 147, normRegistered: 140, flexBalance: 0, flexBalanceMonth: '2026-02',
    managerDeadline: '2026-04-05', flexBalanceState: 'recorded', flexOutcome: null, overtime: 0, ferieUsed: 5, ferieTotal: 25,
    awayToday: false, hasWarning: false, payrollExported: false, payrollExportedAt: null, blankWeekdays: [], ...over,
  }
}

function response(body: unknown, status = 200) {
  return { ok: status >= 200 && status < 300, status, headers: new Headers(), json: async () => body, text: async () => JSON.stringify(body) }
}

/** The server's side: the overview rows and the version each of the panel's reads answers. */
let team: TeamOverviewRow[]
let versions: { breakdown: number; compliance: number; skema: number }
let posts: { url: string; ifMatch: string | undefined }[]
let answer: (url: string) => unknown
let changing: { breakdown?: boolean; compliance?: boolean; skema?: boolean }
let overviewReads = 0
/** The hours the Skema read shows on 2 March: they differ with the month's version. */
const hoursAt: Record<number, number> = { 3: 3.3, 5: 5.5 }

const monthChanging = () => response({ error: 'month_changing', message: 'Måneden er ved at blive ændret. Prøv igen.' }, 409)
const stale = () => response({ error: 'Concurrency precondition failed', expectedVersion: 3, actualVersion: 5, currentState: 'EMPLOYEE_APPROVED' }, 412)

function skemaMonth() {
  return {
    year: 2026, month: 3, daysInMonth: 31, absenceTypes: [], absences: [], workTime: [],
    projects: [{ projectId: 'p', projectCode: 'P1', projectName: 'Projekt', sortOrder: 0 }],
    entries: [{ date: '2026-03-02', projectCode: 'P1', hours: hoursAt[versions.skema] }],
    dailyNorm: [], rowPreferences: null,
    catalogs: { projects: [], absenceTypes: [] }, boundaryWorkTime: [], fullDayNormAtMonthEnd: null,
    consumptionBasis: [], minimumRest: [], days: [], employeeDeadline: '2026-04-05', managerDeadline: '2026-04-10',
    approval: { status: 'EMPLOYEE_APPROVED', periodId: 'anna', version: versions.skema, employeeDeadline: null, managerDeadline: null, employeeApprovedAt: null, rejectionReason: null },
  }
}

function serve() {
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    if (init?.method === 'POST') {
      posts.push({ url, ifMatch: (init.headers as Record<string, string>)['If-Match'] })
      return answer(url)
    }
    if (url.includes('team-overview')) { overviewReads++; return response({ employees: team.map(r => ({ ...r })) }) }
    if (url.includes('allocation-breakdown')) {
      if (changing.breakdown) return monthChanging()
      return response({ allocations: [{ taskId: 'P1', hours: 1 }], worked: 1, allocated: 1, underAllocated: 0, overAllocated: 0, hasAllocationImbalance: false, periodVersion: versions.breakdown })
    }
    if (url.includes('/api/compliance/')) {
      if (changing.compliance) return monthChanging()
      return response({ ruleId: 'WT', employeeId: 'emp001', success: true, violations: [], warnings: [], restNotCheckedDays: [], periodVersion: versions.compliance })
    }
    if (url.includes('/api/skema/')) return changing.skema ? monthChanging() : response(skemaMonth())
    return response({})
  })
}

beforeEach(() => {
  mockFetch.mockReset()
  team = [row({}), row({ periodId: 'bo', periodVersion: 7, employeeId: 'emp002', displayName: 'Bo Dahl' })]
  versions = { breakdown: 3, compliance: 3, skema: 3 }
  posts = []
  answer = () => response({ periodId: 'x', status: 'APPROVED', version: 4 })
  changing = {}
  overviewReads = 0
  serve()
})
afterEach(() => vi.useRealTimers())

async function renderPage() {
  renderWithCalendar('2026-03-15', <MemoryRouter><TeamOversigt /></MemoryRouter>)
  await screen.findByText('Anna Berg')
}
const inRow = (id: string, name: string) => within(screen.getByTestId(`team-row-${id}`)).getByRole('button', { name })
const panel = () => screen.getByTestId('team-detail-row-emp001')
const panelButton = (name: string) => within(panel()).getByRole('button', { name })
const box = (name: string) => screen.getByRole('checkbox', { name: `Vælg ${name}` })
/** Types a reason in the open reject dialog and confirms: a rejection needs one (S155, K2). */
async function confirmReject(user: ReturnType<typeof userEvent.setup>) {
  const dialog = within(screen.getByRole('dialog'))
  await user.type(dialog.getByRole('textbox'), 'Mangler fordeling')
  await user.click(dialog.getByRole('button', { name: 'Afvis måned' }))
}
async function openPanel(user: ReturnType<typeof userEvent.setup>) {
  await user.click(screen.getByRole('button', { name: /detaljer for Anna Berg/ }))
}

describe('every write sends the version that was shown (AC-29)', () => {
  // RED: no If-Match header is sent.
  it('row approve', async () => {
    const user = userEvent.setup()
    await renderPage()
    await user.click(inRow('emp001', 'Godkend'))
    await waitFor(() => expect(posts).toHaveLength(1))
    expect(posts[0]).toEqual({ url: '/api/approval/anna/approve', ifMatch: '"3"' })
  })

  it('bulk approve sends each ticked row its own version', async () => {
    const user = userEvent.setup()
    await renderPage()
    await user.click(box('Anna Berg'))
    await user.click(box('Bo Dahl'))
    await user.click(screen.getByRole('button', { name: 'Godkend 2 valgte' }))
    await waitFor(() => expect(posts).toHaveLength(2))
    expect(posts.map(p => p.ifMatch).sort()).toEqual(['"3"', '"7"'])
  })

  it('reject', async () => {
    const user = userEvent.setup()
    await renderPage()
    await user.click(inRow('emp001', 'Afvis'))
    await confirmReject(user)
    await waitFor(() => expect(posts).toHaveLength(1))
    expect(posts[0]).toEqual({ url: '/api/approval/anna/reject', ifMatch: '"3"' })
  })

  it('reopen', async () => {
    team = [row({ status: 'APPROVED' })]
    const user = userEvent.setup()
    await renderPage()
    await user.click(inRow('emp001', 'Genåbn'))
    await waitFor(() => expect(posts).toHaveLength(1))
    expect(posts[0]).toEqual({ url: '/api/approval/anna/reopen', ifMatch: '"3"' })
  })

  it('the panel approve', async () => {
    const user = userEvent.setup()
    await renderPage()
    await openPanel(user)
    await waitFor(() => expect(panelButton('Godkend måned')).toBeEnabled())
    await user.click(panelButton('Godkend måned'))
    await waitFor(() => expect(posts).toHaveLength(1))
    expect(posts[0].ifMatch).toBe('"3"')
  })

  it('a row without a version cannot be acted on', async () => {
    team = [row({ periodVersion: null })]
    await renderPage()
    expect(inRow('emp001', 'Godkend')).toBeDisabled()
    expect(inRow('emp001', 'Afvis')).toBeDisabled()
    expect(box('Anna Berg')).toBeDisabled()
  })
})

describe('an old version is a refusal the leader reads, then decides again (412)', () => {
  const sentence = /måneden er ændret, siden du åbnede den/i

  // RED: the 412 is a toast "Kunne ikke godkende Anna Berg." and the list is not reloaded.
  it('row approve: says so, reloads, sends nothing again, and the message stays', async () => {
    answer = () => stale()
    const user = userEvent.setup()
    await renderPage()
    const before = overviewReads
    await user.click(inRow('emp001', 'Godkend'))
    expect(await screen.findByRole('alert')).toHaveTextContent('Kunne ikke godkende for marts 2026')
    expect(screen.getByRole('alert')).toHaveTextContent(sentence)
    expect(screen.getByRole('alert')).not.toHaveTextContent('Ukendt')
    await waitFor(() => expect(overviewReads).toBe(before + 1))
    expect(posts).toHaveLength(1)
  })

  it('bulk approve: listed as a refusal with the sentence', async () => {
    answer = () => stale()
    const user = userEvent.setup()
    await renderPage()
    await user.click(box('Anna Berg'))
    await user.click(screen.getByRole('button', { name: 'Godkend 1 valgte' }))
    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent('Kunne ikke godkende for marts 2026')
    expect(alert).toHaveTextContent(sentence)
  })

  it('reject: says so in the reject wording and closes the dialog', async () => {
    answer = () => stale()
    const user = userEvent.setup()
    await renderPage()
    await user.click(inRow('emp001', 'Afvis'))
    await confirmReject(user)
    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent('Kunne ikke afvise for marts 2026')
    expect(alert).toHaveTextContent(sentence)
    expect(screen.queryByRole('dialog')).toBeNull()
  })

  it('reopen: says so in the reopen wording', async () => {
    team = [row({ status: 'APPROVED' })]
    answer = () => stale()
    const user = userEvent.setup()
    await renderPage()
    await user.click(inRow('emp001', 'Genåbn'))
    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent('Kunne ikke genåbne for marts 2026')
    expect(alert).toHaveTextContent(sentence)
  })

  it.each([['Afvis'], ['Genåbn']])('no answer from the server is called unknown: %s', async (action) => {
    if (action === 'Genåbn') team = [row({ status: 'APPROVED' })]
    answer = () => Promise.reject(new TypeError('Failed to fetch'))
    const user = userEvent.setup()
    await renderPage()
    const before = overviewReads
    await user.click(inRow('emp001', action))
    if (action === 'Afvis') await confirmReject(user)
    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent('Ukendt resultat for marts 2026')
    expect(alert).toHaveTextContent('intet svar fra serveren')
    // An unknown reopen of an approved month stays listed: the row still being approved proves nothing.
    await waitFor(() => expect(overviewReads).toBe(before + 1))
    await screen.findByText('Anna Berg', { selector: 'span' })
    expect(screen.getByRole('alert')).toBeInTheDocument()
  })

  it.each([['Godkend'], ['Afvis'], ['Genåbn']])('a 500 on %s is unknown and reloads', async (action) => {
    if (action === 'Genåbn') team = [row({ status: 'APPROVED' })]
    answer = () => response({ error: 'x' }, 500)
    const user = userEvent.setup()
    await renderPage()
    const before = overviewReads
    await user.click(inRow('emp001', action))
    if (action === 'Afvis') await confirmReject(user)
    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent('Ukendt resultat for marts 2026')
    expect(alert).toHaveTextContent('serveren svarede med en fejl')
    await waitFor(() => expect(overviewReads).toBe(before + 1))
  })

  // RED: "du har ikke adgang til at genåbne måneden".
  it('a refused reopen of one\'s own approved month says so', async () => {
    team = [row({ status: 'APPROVED' })]
    answer = () => response({ error: 'Access denied', reason: 'self-reopen of an approved period is not permitted (segregation of duties)' }, 403)
    const user = userEvent.setup()
    await renderPage()
    await user.click(inRow('emp001', 'Genåbn'))
    expect(await screen.findByRole('alert')).toHaveTextContent('du kan ikke genåbne din egen godkendte måned')
  })

  it('all three failed reads are named in one sentence', async () => {
    const impl = mockFetch.getMockImplementation()!
    mockFetch.mockImplementation((url: string, init?: RequestInit) =>
      ['allocation-breakdown', '/api/compliance/', '/api/skema/'].some(p => url.includes(p))
        ? Promise.resolve(response({ error: 'x' }, 500)) : impl(url, init))
    const user = userEvent.setup()
    await renderPage()
    await openPanel(user)
    expect(await within(panel()).findByText(/Fordelingen, advarslerne og skemaet kunne ikke hentes\./)).toBeInTheDocument()
  })

  it('a thrown error on one row of a bulk run is called unknown and the report still comes', async () => {
    let calls = 0
    answer = () => { if (++calls === 1) throwOnce = true; return response({ status: 'APPROVED' }) }
    const user = userEvent.setup()
    await renderPage()
    await user.click(box('Anna Berg'))
    await user.click(box('Bo Dahl'))
    await user.click(screen.getByRole('button', { name: 'Godkend 2 valgte' }))
    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent('Ukendt resultat')
    expect(posts).toHaveLength(1) // the second row's request was never made
    expect(screen.queryByRole('button', { name: 'Godkender…' })).toBeNull()
  })
})

describe('a tick belongs to the version it was made on', () => {
  // RED: the tick stays on a month that was sent again while it stayed "Indsendt".
  it('a month sent again with a new version is not ticked', async () => {
    const user = userEvent.setup()
    await renderPage()
    await user.click(box('Anna Berg'))
    team = [row({ periodVersion: 5 }), team[1]]
    await user.click(inRow('emp002', 'Godkend')) // reloads the list
    await waitFor(() => expect(posts).toHaveLength(1))
    await screen.findByText('Anna Berg')
    await waitFor(() => expect(box('Anna Berg')).not.toBeChecked())
    expect(screen.queryByRole('button', { name: /valgte/ })).toBeNull()
  })
})

const gridShows = (hours: string) => within(screen.getByTestId('manager-skema-emp001')).queryAllByText(hours)
/** Holds every Skema read from now on; the returned function answers them. */
function holdSkema() {
  const impl = mockFetch.getMockImplementation()!
  const release: (() => void)[] = []
  mockFetch.mockImplementation((url: string, init?: RequestInit) =>
    url.includes('/api/skema/') && init?.method !== 'POST'
      ? new Promise(resolve => release.push(() => resolve(impl(url, init))))
      : impl(url, init))
  return () => act(async () => { release.splice(0).forEach(r => r()) })
}

describe('the panel approves only what its three reads show (AC-27)', () => {
  // RED: the panel approves although its reads are of another version than the row.
  it('AC-27: after a re-send and a reload, the panel approves only with the new days, at their version', async () => {
    const user = userEvent.setup()
    await renderPage()
    await openPanel(user)
    await waitFor(() => expect(panelButton('Godkend måned')).toBeEnabled())
    expect(gridShows('3,3').length).toBeGreaterThan(0)
    team = [row({ periodVersion: 5 }), team[1]]
    versions = { breakdown: 5, compliance: 5, skema: 5 }
    const release = holdSkema()
    await user.click(inRow('emp002', 'Godkend')) // approves Bo, which reloads the list
    await screen.findByText('Bo Dahl godkendt.')
    await screen.findByText('Henter skema…')
    await waitFor(() => expect(inRow('emp002', 'Godkend')).toBeEnabled()) // the write is over
    expect(panelButton('Godkend måned')).toBeDisabled()
    posts = []
    await user.click(panelButton('Godkend måned'))
    expect(posts).toHaveLength(0)
    await release()
    await waitFor(() => expect(panelButton('Godkend måned')).toBeEnabled())
    expect(gridShows('5,5').length).toBeGreaterThan(0)
    expect(gridShows('3,3')).toHaveLength(0)
    await user.click(panelButton('Godkend måned'))
    await waitFor(() => expect(posts).toHaveLength(1))
    expect(posts[0].ifMatch).toBe('"5"')
  })

  it.each([['breakdown'], ['compliance'], ['skema']] as const)(
    'reads disagreeing once: %s reloads the list and the panel, then allows', async (which) => {
      versions[which] = 5
      const user = userEvent.setup()
      await renderPage()
      const before = overviewReads
      // The reload finds the row moved on, and every read agreeing with it.
      mockFetch.mockImplementation((impl => async (url: string, init?: RequestInit) => {
        if (url.includes('team-overview') && overviewReads >= before) {
          team = [row({ periodVersion: 5 }), team[1]]
          versions = { breakdown: 5, compliance: 5, skema: 5 }
        }
        return impl(url, init)
      })(mockFetch.getMockImplementation()!))
      await openPanel(user)
      await waitFor(() => expect(overviewReads).toBe(before + 1))
      await waitFor(() => expect(panelButton('Godkend måned')).toBeEnabled())
      expect(within(panel()).queryByRole('button', { name: 'Prøv igen' })).toBeNull()
    })

  it('reads disagreeing for good: one reload, then a sentence and "Prøv igen", never a loop', async () => {
    versions.compliance = 5
    // A list that answers late, as over a network: the loading table takes the panel down, and the
    // new panel disagrees again.
    const impl = mockFetch.getMockImplementation()!
    mockFetch.mockImplementation((url: string, init?: RequestInit) =>
      url.includes('team-overview') ? new Promise(r => setTimeout(() => r(impl(url, init)), 20)) : impl(url, init))
    const user = userEvent.setup()
    await renderPage()
    const before = overviewReads
    await openPanel(user)
    await act(async () => { await new Promise(r => setTimeout(r, 200)) })
    await within(await screen.findByTestId('team-detail-row-emp001')).findByRole('button', { name: 'Prøv igen' })
    await act(async () => { await new Promise(r => setTimeout(r, 50)) })
    expect(overviewReads).toBe(before + 1)
    expect(panel()).toHaveTextContent('Måneden er ændret, siden du åbnede den')
    expect(panelButton('Godkend måned')).toBeDisabled()
    expect(panelButton('Afvis måned')).toBeDisabled()
    // "Prøv igen" reads the panel again and may reload the list once more, never oftener.
    const skemaReads = () => mockFetch.mock.calls.filter(c => String(c[0]).includes('/api/skema/')).length
    const read = skemaReads()
    fireEvent.click(within(panel()).getByRole('button', { name: 'Prøv igen' }))
    await waitFor(() => expect(overviewReads).toBe(before + 2))
    await act(async () => { await new Promise(r => setTimeout(r, 50)) })
    expect(overviewReads).toBe(before + 2)
    expect(skemaReads()).toBeGreaterThan(read)
    expect(panel()).toHaveTextContent('Måneden er ændret, siden du åbnede den')
    expect(panelButton('Godkend måned')).toBeDisabled()
  })

  it.each([['breakdown', 'Fordelingen'], ['compliance', 'Advarslerne'], ['skema', 'Skemaet']] as const)(
    'a failed %s read is named; "Prøv igen" reads it again without reloading the list', async (which, name) => {
      const path = { breakdown: 'allocation-breakdown', compliance: '/api/compliance/', skema: '/api/skema/' }[which]
      const impl = mockFetch.getMockImplementation()!
      let down = true
      mockFetch.mockImplementation((url: string, init?: RequestInit) =>
        down && url.includes(path) ? Promise.resolve(response({ error: 'x' }, 500)) : impl(url, init))
      const user = userEvent.setup()
      await renderPage()
      const before = overviewReads
      await openPanel(user)
      await within(panel()).findByText(new RegExp(`${name} kunne ikke hentes`))
      expect(panelButton('Godkend måned')).toBeDisabled()
      down = false
      await user.click(within(panel()).getByRole('button', { name: 'Prøv igen' }))
      await waitFor(() => expect(panelButton('Godkend måned')).toBeEnabled())
      expect(gridShows('3,3').length).toBeGreaterThan(0)
      expect(overviewReads).toBe(before)
    })

  it('the buttons are off while a read is still out', async () => {
    const impl = mockFetch.getMockImplementation()!
    mockFetch.mockImplementation((url: string, init?: RequestInit) =>
      url.includes('/api/compliance/') ? new Promise(() => {}) : impl(url, init))
    const user = userEvent.setup()
    await renderPage()
    await openPanel(user)
    await within(panel()).findByText('P1')
    expect(panelButton('Godkend måned')).toBeDisabled()
  })

  it('the Skema read is made even with the Skema section folded', async () => {
    const user = userEvent.setup()
    await renderPage()
    await openPanel(user)
    await user.click(screen.getByTestId('toggle-skema-emp001'))
    await user.click(screen.getByRole('button', { name: /detaljer for Anna Berg/ }))
    await openPanel(user)
    await waitFor(() => expect(panelButton('Godkend måned')).toBeEnabled())
  })

  it.each([['breakdown'], ['compliance'], ['skema']] as const)('month_changing on %s: only the sentence and "Prøv igen", no hours', async (which) => {
    changing[which] = true
    const user = userEvent.setup()
    await renderPage()
    const before = overviewReads
    await openPanel(user)
    const onlySentence = async () => {
      await waitFor(() => expect(panel().textContent?.replace(/\s+/g, ' ')).toBe('Måneden er ved at blive ændret. Prøv igen. Prøv igen'))
      expect(screen.queryByTestId('manager-skema-emp001')).toBeNull()
    }
    await onlySentence()
    expect(overviewReads).toBe(before)
    // The retry meets the same answer, then a good one.
    const calls = mockFetch.mock.calls.length
    await user.click(within(panel()).getByRole('button', { name: 'Prøv igen' }))
    await waitFor(() => expect(mockFetch.mock.calls.length).toBeGreaterThanOrEqual(calls + 3))
    await onlySentence()
    changing = {}
    await user.click(within(panel()).getByRole('button', { name: 'Prøv igen' }))
    await waitFor(() => expect(panelButton('Godkend måned')).toBeEnabled())
    expect(gridShows('3,3').length).toBeGreaterThan(0)
  })
})

describe('messages and pop-ups', () => {
  // RED: the first pop-up's timer removes the second one early.
  it('an earlier pop-up timer does not close a later one', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    await renderPage()
    await user.click(inRow('emp001', 'Godkend'))
    await screen.findByText('Anna Berg godkendt.')
    await act(async () => { await vi.advanceTimersByTimeAsync(3000) })
    await user.click(inRow('emp002', 'Godkend'))
    await screen.findByText('Bo Dahl godkendt.')
    await act(async () => { await vi.advanceTimersByTimeAsync(1500) })
    expect(screen.getByText('Bo Dahl godkendt.')).toBeInTheDocument()
  })

  it('a failure message goes when the next action starts', async () => {
    answer = () => stale()
    const user = userEvent.setup()
    await renderPage()
    await user.click(inRow('emp001', 'Godkend'))
    await screen.findByRole('alert')
    answer = () => new Promise(() => {})
    await waitFor(() => expect(inRow('emp002', 'Godkend')).toBeEnabled())
    await user.click(inRow('emp002', 'Godkend'))
    expect(screen.queryByRole('alert')).toBeNull()
  })

  // RED: "Godkend valgte" is live while a reject whose dialog was cancelled is still out.
  it('"Godkend valgte" is off while a reject is out, also after its dialog is cancelled', async () => {
    let release: (v: unknown) => void = () => {}
    answer = (url) => (url.endsWith('/reject') ? new Promise(r => { release = r }) : response({ status: 'APPROVED' }))
    const user = userEvent.setup()
    await renderPage()
    await user.click(box('Bo Dahl'))
    await user.click(inRow('emp001', 'Afvis'))
    await confirmReject(user)
    await user.click(screen.getByRole('button', { name: 'Annullér' }))
    expect(screen.getByRole('button', { name: 'Godkend 1 valgte' })).toBeDisabled()
    await act(async () => { release(response({ status: 'REJECTED' })) })
    await waitFor(() => expect(screen.getByRole('button', { name: 'Godkend 1 valgte' })).toBeEnabled())
  })

  // RED: Bo's buttons are live while Anna's write is out.
  it.each([['Godkend'], ['Afvis']])('one single action at a time: %s on Anna turns every other button off', async (action) => {
    team = [row({}), row({ periodId: 'bo', periodVersion: 7, employeeId: 'emp002', displayName: 'Bo Dahl' }),
      row({ periodId: 'cy', employeeId: 'emp003', displayName: 'Cy Friis', status: 'APPROVED' })]
    let release: (v: unknown) => void = () => {}
    answer = () => new Promise(r => { release = r })
    const user = userEvent.setup()
    await renderPage()
    await openPanel(user)
    await waitFor(() => expect(panelButton('Godkend måned')).toBeEnabled())
    await user.click(box('Bo Dahl'))
    await user.click(inRow('emp001', action))
    if (action === 'Afvis') {
      await confirmReject(user)
      await user.click(screen.getByRole('button', { name: 'Annullér' }))
    }
    const others = () => [inRow('emp002', 'Godkend'), inRow('emp002', 'Afvis'), inRow('emp003', 'Genåbn'),
      panelButton('Godkend måned'), panelButton('Afvis måned'), screen.getByRole('button', { name: 'Godkend 1 valgte' })]
    others().forEach(b => expect(b).toBeDisabled())
    await act(async () => { release(response({ status: 'APPROVED' })) })
    await waitFor(() => expect(inRow('emp002', 'Godkend')).toBeEnabled())
    expect(screen.getByRole('button', { name: 'Godkend 1 valgte' })).toBeEnabled()
  })
})
