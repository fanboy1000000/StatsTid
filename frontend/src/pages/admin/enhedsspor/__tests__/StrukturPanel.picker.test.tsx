// S157 / TASK-15712 (ruling 108): the "Ret leder" picker belongs to one person, sends only a leader
// who is among the unit's leaders now, and is a real dialog: focus starts and stays inside, Escape
// closes it, and focus goes back to the button that opened it.
import { describe, it, expect, vi, beforeEach } from 'vitest'
import type { ComponentProps } from 'react'
import { screen, fireEvent, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { CalendarTestProvider, renderWithCalendar } from '../../../../test/renderWithCalendar'

vi.mock('../../../../contexts/AuthContext', () => ({ useAuth: () => ({ role: 'LocalHR' }) }))
vi.mock('../../../../components/ui', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../../../../components/ui')>()),
  useToast: () => ({ toast: vi.fn() }),
}))
const lines = vi.hoisted(() => ({ assignManager: vi.fn() }))
vi.mock('../../../../hooks/useReportingLines', () => ({ useReportingLines: () => lines }))
vi.mock('../../../../hooks/useAdmin', () => ({ useOrgUsers: () => ({ fetchUser: vi.fn() }) }))

import { StrukturPanel } from '../StrukturPanel'
import type { ForestMaoNode } from '../../../../hooks/useForest'
import type { RosterResponse } from '../../../../hooks/useRoster'

const UNIT = '000000d0-0000-0000-0000-0000000000a1'
const forest: ForestMaoNode[] = [{
  orgId: 'MIN01', orgName: 'Ministerium', orgType: 'MAO', parentOrgId: null, materializedPath: '/MIN01/', memberCount: 6,
  organisations: [{
    orgId: 'STY02', orgName: 'Styrelse', orgType: 'ORGANISATION', parentOrgId: 'MIN01', materializedPath: '/MIN01/STY02/',
    agreementCode: 'HK', okVersion: 'OK24', memberCount: 6, directMemberCount: 0,
    units: [{
      unitId: UNIT, organisationId: 'STY02', parentUnitId: null, type: 'kontor', name: 'Kontor', level: 1,
      version: 1, directMemberCount: 6, memberCount: 6, children: [],
    }],
  }],
}]

type Row = RosterResponse['employees'][number]
const person = (employeeId: string, displayName: string, leaderIds: string[], over: Partial<Row> = {}): Row => ({
  employeeId, displayName, position: null, structuralApproverId: 'ext', periodStatus: 'OPEN', outgoingVikar: null,
  isRoot: false, isOrphan: false, unitId: UNIT, unitName: 'Kontor', leaderIds, primaryReportingLineVersion: 3,
  scheduledChangeFrom: null, ...over,
})

/** Carl's and Dina's leaders do not overlap. */
function roster(carlLeaders = ['jens', 'trine']): RosterResponse {
  return {
    employees: [
      ...['jens', 'trine', 'bo', 'eva'].map((id) => person(id, `Leder ${id}`, [id], { structuralApproverId: 'dir' })),
      person('carl', 'Carl Storm', carlLeaders),
      person('dina', 'Dina Dam', ['bo', 'eva']),
    ],
    pendingCountByManager: {},
    pendingPastDeadlineCountByManager: {},
    nameResolution: {},
  }
}

const props = (data: RosterResponse): ComponentProps<typeof StrukturPanel> => ({
  forest, selected: { id: UNIT, kind: 'unit', name: 'Kontor', type: 'kontor' },
  rosterByOrg: { STY02: data }, rosterLoading: false, onLoadRoster: vi.fn(), onNavigate: vi.fn(),
  canBack: false, canForward: false, onBack: vi.fn(), onForward: vi.fn(), onExpandSync: vi.fn(),
})

function render(data = roster()) {
  const view = renderWithCalendar('2026-03-20', <StrukturPanel {...props(data)} />)
  return {
    reread: (next: RosterResponse) =>
      view.rerender(
        <CalendarTestProvider today="2026-03-20">
          <StrukturPanel {...props(next)} />
        </CalendarTestProvider>,
      ),
  }
}

const select = () => screen.getByTestId('ret-leader-select')
const submit = () => screen.getByTestId('ret-leader-submit')
const choose = (id: string) => fireEvent.change(select(), { target: { value: id } })
const inDialog = () => screen.getByRole('dialog').contains(document.activeElement)
const tooEarly = {
  ok: false, status: 409, error: 'conflict',
  body: { error: 'reporting_line_starts_too_early', earliestDate: '2026-04-01', message: 'Vælg den nye fra 01-04-2026.' },
}

async function openByKeyboard(user: ReturnType<typeof userEvent.setup>) {
  screen.getByTestId('ret-carl').focus()
  await user.keyboard('{Enter}')
  return screen.getByRole('dialog')
}

beforeEach(() => {
  lines.assignManager.mockReset()
  lines.assignManager.mockReturnValue(new Promise(() => {}))
})

describe('StrukturPanel: the picker sends only what it shows (TASK-15712)', () => {
  // Catches: a picker reused for the next person, still holding the previous person's leader.
  it('switching straight to a person with other leaders sends the leader shown', () => {
    render()
    fireEvent.click(screen.getByTestId('ret-carl'))
    choose('trine')
    fireEvent.click(screen.getByTestId('ret-dina'))
    expect(select()).toHaveValue('bo')
    fireEvent.click(submit())
    expect(lines.assignManager.mock.calls.map(([body]) => [body.employeeId, body.managerId])).toEqual([['dina', 'bo']])
  })

  // Catches: a leader who left the unit still being sent, or the button left on for one.
  it('a chosen leader who is no longer a leader cannot be sent', () => {
    const view = render()
    fireEvent.click(screen.getByTestId('ret-carl'))
    choose('trine')
    view.reread(roster(['jens', 'eva']))
    expect(screen.queryByTestId('ret-leader-option-trine')).toBeNull()
    expect(screen.getByTestId('ret-leader-option-eva')).toBeDefined()
    expect(select()).toHaveValue('')
    expect(submit()).toBeDisabled()
    fireEvent.click(submit())
    expect(lines.assignManager).not.toHaveBeenCalled()
    choose('eva')
    fireEvent.click(submit())
    expect(lines.assignManager.mock.calls[0][0].managerId).toBe('eva')
  })

  // Catches: the offer's button still sending a leader who is no longer among the choices.
  it('an offer for a leader who is no longer a leader is gone', async () => {
    lines.assignManager.mockResolvedValueOnce(tooEarly)
    const view = render()
    fireEvent.click(screen.getByTestId('ret-carl'))
    choose('trine')
    fireEvent.click(submit())
    await screen.findByRole('button', { name: 'Vælg fra 01-04-2026' })
    view.reread(roster(['jens', 'eva']))
    await waitFor(() => expect(screen.queryByRole('button', { name: /^Vælg fra/ })).toBeNull())
  })
})

describe('StrukturPanel: the picker is a real dialog (TASK-15712)', () => {
  // Catches: the focus left on the button behind the dialog.
  it('starts with the focus inside, on the choice', async () => {
    const user = userEvent.setup()
    render()
    const dialog = await openByKeyboard(user)
    expect(dialog).toHaveAccessibleName('Ret leder')
    await waitFor(() => expect(document.activeElement).toBe(select()))
  })

  // Catches: a focus that tabs, or is sent, to the page behind.
  it('keeps the focus inside', async () => {
    const user = userEvent.setup()
    render()
    await openByKeyboard(user)
    for (let i = 0; i < 6; i++) {
      await user.tab()
      expect(inDialog()).toBe(true)
    }
    screen.getByTestId('ret-dina').focus()
    expect(inDialog()).toBe(true)
  })

  // Catches: a send that disables the focused button and so drops the focus out of the dialog.
  it('keeps the focus inside while the send is out', async () => {
    const user = userEvent.setup()
    render()
    await openByKeyboard(user)
    submit().focus()
    await user.keyboard('{Enter}')
    expect(submit()).toBeDisabled()
    expect(inDialog()).toBe(true)
    expect(document.activeElement).not.toBeDisabled()
  })

  // Catches: no Escape; an Escape left unmarked for an outer layer; the focus dropped on closing.
  it.each([
    ['Escape', async (user: ReturnType<typeof userEvent.setup>) => user.keyboard('{Escape}')],
    ['"Annuller"', async (user: ReturnType<typeof userEvent.setup>) =>
      user.click(screen.getByRole('button', { name: 'Annuller' }))],
    ['a click outside', async (user: ReturnType<typeof userEvent.setup>) =>
      user.click(screen.getByTestId('ret-picker-scrim'))],
  ])('%s closes it and gives the focus back to "Ret"', async (_, close) => {
    const user = userEvent.setup()
    render()
    await openByKeyboard(user)
    let escapeHandled = true
    const listen = (e: KeyboardEvent) => {
      if (e.key === 'Escape') escapeHandled = e.defaultPrevented
    }
    window.addEventListener('keydown', listen)
    await close(user)
    window.removeEventListener('keydown', listen)
    expect(escapeHandled).toBe(true)
    expect(screen.queryByRole('dialog')).toBeNull()
    await waitFor(() => expect(document.activeElement).toBe(screen.getByTestId('ret-carl')))
  })

  // GUARD (rulings 92 and 102): another person's offer arriving behind the dialog is still announced.
  // Catches: a panel region that the dialog hides from screen readers.
  it('leaves the panel region audible while open', () => {
    render()
    const region = screen.getByRole('status')
    fireEvent.click(screen.getByTestId('ret-carl'))
    expect(region.closest('[aria-hidden="true"]')).toBeNull()
  })
})
