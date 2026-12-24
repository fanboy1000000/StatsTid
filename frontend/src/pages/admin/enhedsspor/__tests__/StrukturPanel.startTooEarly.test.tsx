// S157 / TASK-15710 (ruling 74, contract K8): "Ret" refused because the new approver would start
// too early. The server's message and a "Vælg fra {day}" button stand by the person it was about
// (in the picker while that is open); the press sends the same leader from `earliestDate`.
import { describe, it, expect, vi, beforeEach } from 'vitest'
import type { ComponentProps } from 'react'
import { screen, fireEvent, waitFor, within } from '@testing-library/react'
import { CalendarTestProvider, renderWithCalendar } from '../../../../test/renderWithCalendar'

vi.mock('../../../../contexts/AuthContext', () => ({ useAuth: () => ({ role: 'LocalHR' }) }))
const toasts = vi.hoisted(() => ({ toast: vi.fn() }))
vi.mock('../../../../components/ui', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../../../../components/ui')>()),
  useToast: () => toasts,
}))
const lines = vi.hoisted(() => ({ assignManager: vi.fn(), fetchEmployeeLines: vi.fn(), searchPeople: vi.fn() }))
vi.mock('../../../../hooks/useReportingLines', () => ({ useReportingLines: () => lines }))
vi.mock('../../../../hooks/useAdmin', () => ({ useOrgUsers: () => ({ fetchUser: vi.fn() }) }))

import { StrukturPanel } from '../StrukturPanel'
import { ToastProvider } from '../../../../components/ui/Toast'
import type { ForestMaoNode } from '../../../../hooks/useForest'
import type { RosterResponse } from '../../../../hooks/useRoster'

const UNIT = '000000d0-0000-0000-0000-0000000000a1'
const messageFor = (day: string) => `Den tidligere godkender gælder til ${day}. Vælg den nye fra ${day}.`
/** What an offer says: whom it is for, then the server's message. */
const offered = (leader: string, day: string) => `Ny godkender: ${leader}. ${messageFor(day)}`
const tooEarly = (earliestDate: string, day: string) => ({
  ok: false,
  status: 409,
  error: 'conflict',
  body: { error: 'reporting_line_starts_too_early', earliestDate, message: messageFor(day) },
})
const ok = { ok: true, data: { version: 9 } }

const forest: ForestMaoNode[] = [{
  orgId: 'MIN01', orgName: 'Ministerium', orgType: 'MAO', parentOrgId: null, materializedPath: '/MIN01/', memberCount: 3,
  organisations: [{
    orgId: 'STY02', orgName: 'Styrelse', orgType: 'ORGANISATION', parentOrgId: 'MIN01', materializedPath: '/MIN01/STY02/',
    agreementCode: 'HK', okVersion: 'OK24', memberCount: 3, directMemberCount: 0,
    units: [{
      unitId: UNIT, organisationId: 'STY02', parentUnitId: null, type: 'kontor', name: 'Kontor', level: 1,
      version: 1, directMemberCount: 3, memberCount: 3, children: [],
    }],
  }],
}]

type Row = RosterResponse['employees'][number]
const person = (employeeId: string, displayName: string, leaderIds: string[], over: Partial<Row> = {}): Row => ({
  employeeId, displayName, position: null, structuralApproverId: 'ext', periodStatus: 'OPEN', outgoingVikar: null,
  isRoot: false, isOrphan: false, unitId: UNIT, unitName: 'Kontor', leaderIds, primaryReportingLineVersion: 3,
  scheduledChangeFrom: null, ...over,
})

function roster(leaderIds: string[], carlVersion = 3): RosterResponse {
  return {
    employees: [
      ...leaderIds.map((id) => person(id, `Leder ${id}`, leaderIds, { structuralApproverId: 'dir' })),
      person('carl', 'Carl Storm', leaderIds, { primaryReportingLineVersion: carlVersion }),
      person('dina', 'Dina Dam', leaderIds),
    ],
    pendingCountByManager: {},
    pendingPastDeadlineCountByManager: {},
    nameResolution: {},
  }
}

const props = (rosterData: RosterResponse): ComponentProps<typeof StrukturPanel> => ({
  forest, selected: { id: UNIT, kind: 'unit', name: 'Kontor', type: 'kontor' },
  rosterByOrg: { STY02: rosterData }, rosterLoading: false, onLoadRoster: vi.fn(), onNavigate: vi.fn(),
  canBack: false, canForward: false, onBack: vi.fn(), onForward: vi.fn(), onExpandSync: vi.fn(),
})

const render = (rosterData: RosterResponse) =>
  renderWithCalendar('2026-03-20', <StrukturPanel {...props(rosterData)} />)

const button = (day: string) => screen.findByRole('button', { name: `Vælg fra ${day}` })
const anyButton = () => screen.queryByRole('button', { name: /^Vælg fra/ })

beforeEach(() => {
  lines.assignManager.mockReset()
  toasts.toast.mockReset()
})

describe('StrukturPanel: "Ret" would start too early (TASK-15710)', () => {
  // Catches: the old "Der findes allerede en godkender" toast; the press sending today, no
  // version, or keeping the message after success.
  it('one-click: message and button; the press sends the same leader with the current version', async () => {
    lines.assignManager.mockResolvedValueOnce(tooEarly('2026-04-01', '01-04-2026')).mockResolvedValueOnce(ok)
    render(roster(['jens']))
    fireEvent.click(screen.getByTestId('ret-carl'))
    const btn = await button('01-04-2026')
    expect(btn).toHaveAccessibleDescription(offered('Leder jens', '01-04-2026'))
    expect(toasts.toast).not.toHaveBeenCalled()

    fireEvent.click(btn)
    await waitFor(() => expect(lines.assignManager).toHaveBeenCalledTimes(2))
    expect(lines.assignManager).toHaveBeenLastCalledWith(
      { employeeId: 'carl', managerId: 'jens', effectiveFrom: '2026-04-01' },
      '"3"',
    )
    await waitFor(() => expect(anyButton()).toBeNull())
  })

  // Catches: a region per row; a region mounted with its text already in it; an announcement that
  // does not say whom it is about; a role left on the visible message.
  it('one mounted region for the panel names each person, and both answers stand in it', async () => {
    lines.assignManager
      .mockResolvedValueOnce(tooEarly('2026-04-01', '01-04-2026'))
      .mockResolvedValueOnce(tooEarly('2026-05-01', '01-05-2026'))
    render(roster(['jens']))
    const region = screen.getByRole('status')
    expect(region).toBeEmptyDOMElement()
    fireEvent.click(screen.getByTestId('ret-carl'))
    await button('01-04-2026')
    fireEvent.click(screen.getByTestId('ret-dina'))
    await button('01-05-2026')
    expect(screen.getAllByRole('status')).toEqual([region])
    expect(within(region).getByText(`Carl Storm: ${offered('Leder jens', '01-04-2026')}`)).toBeDefined()
    expect(within(region).getByText(`Dina Dam: ${offered('Leder jens', '01-05-2026')}`)).toBeDefined()
    expect(screen.getByText(offered('Leder jens', '01-04-2026'))).not.toHaveAttribute('role')
  })

  // Catches: the panel's region repeating what the open picker's own region says.
  it('while the picker is open, only the picker announces the offer', async () => {
    lines.assignManager.mockResolvedValueOnce(tooEarly('2026-04-01', '01-04-2026'))
    render(roster(['jens', 'trine']))
    const region = screen.getByRole('status')
    fireEvent.click(screen.getByTestId('ret-carl'))
    fireEvent.click(screen.getByTestId('ret-leader-submit'))
    await button('01-04-2026')
    expect(within(screen.getByRole('dialog')).getByRole('status').textContent).toBe(offered('Leder jens', '01-04-2026'))
    expect(region).toBeEmptyDOMElement()
    fireEvent.click(screen.getByRole('button', { name: 'Annuller' }))
    expect(region.textContent).toBe(`Carl Storm: ${offered('Leder jens', '01-04-2026')}`)
  })

  // Catches: the offer missing from the orphan card, or announced by a second region there; the
  // announcement staying after the success.
  it('orphan card: the message and button, announced by the panel region with the name', async () => {
    lines.fetchEmployeeLines.mockResolvedValue({ ok: true, data: { active: [], history: [] } })
    lines.searchPeople.mockResolvedValue({
      ok: true,
      data: { items: [{ userId: 'mgr', displayName: 'Mette Holm', primaryOrgName: null }], total: 1, limit: 60, offset: 0 },
    })
    lines.assignManager.mockResolvedValueOnce(tooEarly('2026-04-01', '01-04-2026')).mockResolvedValueOnce(ok)
    const data = roster(['jens'])
    data.employees.push(person('orla', 'Orla Ost', [], { structuralApproverId: null, isOrphan: true, unitId: null }))
    renderWithCalendar(
      '2026-03-20',
      <ToastProvider>
        <StrukturPanel {...props(data)} selected={{ id: 'STY02', kind: 'organisation', name: 'Styrelse', type: 'organisation' }} />
      </ToastProvider>,
    )
    const region = screen.getByRole('status')
    fireEvent.click(screen.getByTestId('inline-approver-assign-orla'))
    fireEvent.click(await screen.findByTestId('picker-row-mgr'))
    const btn = await button('01-04-2026')
    expect(screen.getByTestId('orphan-orla')).toContainElement(btn)
    expect(btn).toHaveAccessibleDescription(offered('Mette Holm', '01-04-2026'))
    expect(screen.getAllByRole('status')).toEqual([region])
    await waitFor(() => expect(region.textContent).toBe(`Orla Ost: ${offered('Mette Holm', '01-04-2026')}`))
    fireEvent.click(btn)
    await waitFor(() => expect(lines.assignManager).toHaveBeenLastCalledWith(
      { employeeId: 'orla', managerId: 'mgr', effectiveFrom: '2026-04-01' },
      undefined,
    ))
    await waitFor(() => expect(region).toBeEmptyDOMElement())
  })

  // Catches: one shared refusal for the panel, so that a second person's answer replaces the first.
  it('each person keeps their own answer and day', async () => {
    lines.assignManager
      .mockResolvedValueOnce(tooEarly('2026-04-01', '01-04-2026'))
      .mockResolvedValueOnce(tooEarly('2026-05-01', '01-05-2026'))
      .mockResolvedValueOnce(ok)
    render(roster(['jens']))
    fireEvent.click(screen.getByTestId('ret-carl'))
    await button('01-04-2026')
    fireEvent.click(screen.getByTestId('ret-dina'))
    await button('01-05-2026')
    fireEvent.click(await button('01-04-2026'))
    await waitFor(() => expect(lines.assignManager).toHaveBeenCalledTimes(3))
    expect(lines.assignManager.mock.calls[2][0]).toEqual(
      { employeeId: 'carl', managerId: 'jens', effectiveFrom: '2026-04-01' },
    )
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Vælg fra 01-04-2026' })).toBeNull())
    expect(screen.getByRole('button', { name: 'Vælg fra 01-05-2026' })).toBeDefined()
  })

  // Catches: the offer hidden behind the open picker; the press sending the first leader instead
  // of the chosen one; a picker left open after success.
  it('picker: the offer is in the dialog and sends the chosen leader', async () => {
    lines.assignManager.mockResolvedValueOnce(tooEarly('2026-04-01', '01-04-2026')).mockResolvedValueOnce(ok)
    const view = render(roster(['jens', 'trine']))
    fireEvent.click(screen.getByTestId('ret-carl'))
    fireEvent.change(screen.getByTestId('ret-leader-select'), { target: { value: 'trine' } })
    view.rerender(
      <CalendarTestProvider today="2026-03-20">
        <StrukturPanel {...props(roster(['jens', 'trine'], 4))} />
      </CalendarTestProvider>,
    )
    fireEvent.click(screen.getByTestId('ret-leader-submit'))
    const btn = await button('01-04-2026')
    expect(screen.getByRole('dialog')).toContainElement(btn)
    expect(screen.queryByTestId('ret-picker-error')).toBeNull()
    fireEvent.click(btn)
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    expect(lines.assignManager).toHaveBeenLastCalledWith(
      { employeeId: 'carl', managerId: 'trine', effectiveFrom: '2026-04-01' },
      '"4"',
    )
    expect(anyButton()).toBeNull()
  })

  // Catches: the offer's button sending the refused leader while the select shows another.
  it('choosing another leader removes the offer, and "Ret" sends the one now shown', async () => {
    lines.assignManager.mockResolvedValueOnce(tooEarly('2026-04-01', '01-04-2026')).mockResolvedValueOnce(ok)
    render(roster(['jens', 'trine']))
    fireEvent.click(screen.getByTestId('ret-carl'))
    fireEvent.change(screen.getByTestId('ret-leader-select'), { target: { value: 'trine' } })
    fireEvent.click(screen.getByTestId('ret-leader-submit'))
    await button('01-04-2026')
    expect(within(screen.getByRole('dialog')).getByRole('status').textContent).toBe(offered('Leder trine', '01-04-2026'))
    fireEvent.change(screen.getByTestId('ret-leader-select'), { target: { value: 'jens' } })
    expect(anyButton()).toBeNull()
    fireEvent.click(screen.getByTestId('ret-leader-submit'))
    await waitFor(() => expect(lines.assignManager).toHaveBeenLastCalledWith(
      { employeeId: 'carl', managerId: 'jens', effectiveFrom: '2026-03-20' },
      '"3"',
    ))
  })

  // Catches: a reopened picker showing its first leader beside an offer for another.
  it('a reopened picker shows the leader the offer is for', async () => {
    lines.assignManager.mockResolvedValueOnce(tooEarly('2026-04-01', '01-04-2026'))
    render(roster(['jens', 'trine']))
    fireEvent.click(screen.getByTestId('ret-carl'))
    fireEvent.change(screen.getByTestId('ret-leader-select'), { target: { value: 'trine' } })
    fireEvent.click(screen.getByTestId('ret-leader-submit'))
    await button('01-04-2026')
    fireEvent.click(screen.getByRole('button', { name: 'Annuller' }))
    fireEvent.click(screen.getByTestId('ret-carl'))
    expect(screen.getByTestId('ret-leader-select')).toHaveValue('trine')
    expect(screen.getByRole('dialog')).toContainElement(await button('01-04-2026'))
  })

  // Catches: one busy flag for all, which another person's answer clears while this one is out,
  // so that a press is dropped without the button saying so.
  it('each person is busy by their own send, on the row and in the picker', async () => {
    let answerCarl!: (r: unknown) => void
    let answerDina!: (r: unknown) => void
    lines.assignManager
      .mockReturnValueOnce(new Promise((r) => { answerDina = r }))
      .mockReturnValueOnce(new Promise((r) => { answerCarl = r }))
    const data = roster(['jens', 'trine'])
    data.employees.find((e) => e.employeeId === 'dina')!.leaderIds = ['jens']
    render(data)
    fireEvent.click(screen.getByTestId('ret-dina'))
    expect(screen.getByTestId('ret-dina')).toHaveAttribute('aria-disabled', 'true')
    fireEvent.click(screen.getByTestId('ret-carl'))
    expect(screen.getByTestId('ret-leader-submit')).not.toBeDisabled()
    fireEvent.click(screen.getByTestId('ret-leader-submit'))
    expect(screen.getByTestId('ret-leader-submit')).toBeDisabled()
    expect(screen.getByTestId('ret-leader-select')).toBeDisabled()
    answerDina({ ok: false, status: 412, error: 'stale' })
    await waitFor(() => expect(screen.getByTestId('ret-dina')).not.toHaveAttribute('aria-disabled'))
    expect(screen.getByTestId('ret-leader-submit')).toBeDisabled()
    answerCarl(tooEarly('2026-04-01', '01-04-2026'))
    await button('01-04-2026')
    expect(screen.getByTestId('ret-leader-submit')).not.toBeDisabled()
  })

  // Catches: an offer coming back for a line that was changed elsewhere and then left the unit again.
  it.each([
    ['a new version', { primaryReportingLineVersion: 4 }],
    ['another approver at the same version', { structuralApproverId: 'ext2' }],
  ])('the offer is gone when the line has changed (%s)', async (_, change) => {
    lines.assignManager.mockResolvedValueOnce(tooEarly('2026-04-01', '01-04-2026'))
    const view = render(roster(['jens']))
    fireEvent.click(screen.getByTestId('ret-carl'))
    await button('01-04-2026')
    const changed = roster(['jens'])
    Object.assign(changed.employees.find((e) => e.employeeId === 'carl')!, change)
    view.rerender(
      <CalendarTestProvider today="2026-03-20">
        <StrukturPanel {...props(changed)} />
      </CalendarTestProvider>,
    )
    await waitFor(() => expect(anyButton()).toBeNull())
    expect(screen.getByRole('status')).toBeEmptyDOMElement()
  })

  // Catches: a closed picker taking the offer with it.
  it('the offer stays by the person when the picker is closed', async () => {
    lines.assignManager.mockResolvedValueOnce(tooEarly('2026-04-01', '01-04-2026'))
    render(roster(['jens', 'trine']))
    fireEvent.click(screen.getByTestId('ret-carl'))
    fireEvent.click(screen.getByTestId('ret-leader-submit'))
    await button('01-04-2026')
    fireEvent.click(screen.getByRole('button', { name: 'Annuller' }))
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(anyButton()).not.toBeNull()
  })

  // Catches: the new branch taking every 409; the offer surviving another refusal.
  it('another 409 shows the old text and no button, also after an offer', async () => {
    lines.assignManager
      .mockResolvedValueOnce(tooEarly('2026-04-01', '01-04-2026'))
      .mockResolvedValueOnce({ ok: false, status: 409, error: 'conflict', body: { error: 'Cycle' } })
    render(roster(['jens']))
    fireEvent.click(screen.getByTestId('ret-carl'))
    fireEvent.click(await button('01-04-2026'))
    await waitFor(() => expect(toasts.toast).toHaveBeenCalledWith({
      title: 'Handlingen mislykkedes',
      description: 'Carl Storm: Der findes allerede en godkender. Genindlæs og prøv igen.',
      variant: 'error',
    }))
    expect(anyButton()).toBeNull()
  })
})

// An answer belongs to its person (ruling 102): Dina's one-click send is out while Carl's dialog,
// with two leaders to choose from, is open.
describe('StrukturPanel: two "Ret" sends out (TASK-15710)', () => {
  const stale = { ok: false, status: 412, error: 'stale' }
  const staleText = 'Ledelseslinjen er ændret af en anden. Genindlæs og prøv igen.'

  function twoOut() {
    const answer = {} as { dina: (r: unknown) => void; carl: (r: unknown) => void }
    lines.assignManager
      .mockReturnValueOnce(new Promise((r) => { answer.dina = r }))
      .mockReturnValueOnce(new Promise((r) => { answer.carl = r }))
    const data = roster(['jens', 'trine'])
    data.employees.find((e) => e.employeeId === 'dina')!.leaderIds = ['jens']
    render(data)
    fireEvent.click(screen.getByTestId('ret-dina'))
    fireEvent.click(screen.getByTestId('ret-carl'))
    fireEvent.click(screen.getByTestId('ret-leader-submit'))
    return answer
  }
  const toasted = (title: string, description: string, variant = 'error') =>
    waitFor(() => expect(toasts.toast).toHaveBeenCalledWith({ title, description, variant }))

  // Catches: a success closing whatever dialog is open; a toast that names nobody.
  it("Dina's success leaves Carl's dialog open, and Carl's 412 is then seen there", async () => {
    const answer = twoOut()
    answer.dina(ok)
    await toasted('Leder rettet', 'Dina Dam refererer nu til Leder jens i egen enhed.', 'success')
    expect(screen.getByRole('dialog')).toBeDefined()
    answer.carl(stale)
    await waitFor(() => expect(screen.getByTestId('ret-picker-error').textContent).toBe(staleText))
    expect(toasts.toast).toHaveBeenCalledTimes(1)
  })

  // Catches: another person's error in this dialog; an error told nowhere.
  it("Dina's 412 is not shown in Carl's dialog, and is told by her name", async () => {
    const answer = twoOut()
    answer.dina(stale)
    await toasted('Handlingen mislykkedes', `Dina Dam: ${staleText}`)
    expect(screen.queryByTestId('ret-picker-error')).toBeNull()
  })

  // Catches: the dialog-or-toast choice made when the send left.
  it("Carl's failure after his dialog was closed is a toast", async () => {
    const answer = twoOut()
    fireEvent.click(screen.getByRole('button', { name: 'Annuller' }))
    answer.carl(stale)
    await toasted('Handlingen mislykkedes', `Carl Storm: ${staleText}`)
  })

  // Catches: another person's send clearing the error that stands in this dialog.
  it("Dina's send leaves the error in Carl's dialog", async () => {
    lines.assignManager.mockResolvedValueOnce(stale).mockReturnValueOnce(new Promise(() => {}))
    const data = roster(['jens', 'trine'])
    data.employees.find((e) => e.employeeId === 'dina')!.leaderIds = ['jens']
    render(data)
    fireEvent.click(screen.getByTestId('ret-carl'))
    fireEvent.click(screen.getByTestId('ret-leader-submit'))
    await waitFor(() => expect(screen.getByTestId('ret-picker-error')).toBeDefined())
    fireEvent.click(screen.getByTestId('ret-dina'))
    expect(screen.getByTestId('ret-picker-error').textContent).toBe(staleText)
  })
})
