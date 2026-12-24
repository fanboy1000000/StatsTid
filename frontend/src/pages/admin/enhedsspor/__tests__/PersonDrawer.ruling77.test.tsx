// The person drawer after its second review (S156, rulings 75 and 77): one meaning of "changed",
// one read per field, nothing typed while "Opret" is out, the lists after a half-saved transfer,
// the unit menu, and the texts that name a date or a new person.

import { useRef, useState } from 'react'
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { screen, waitFor, fireEvent, within, render } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { ToastProvider } from '../../../../components/ui/Toast'
import { CalendarTestProvider } from '../../../../test/renderWithCalendar'
import { useRoster } from '../../../../hooks/useRoster'
import type { WithEtag, User } from '../../../../hooks/useAdmin'
import { PersonDrawer } from '../PersonDrawer'
import { StrukturPanel } from '../StrukturPanel'
import { orgsFromForest } from '../personDrawerData'
import type { SelectedNode } from '../OrgStructureTree'
import {
  anna, bo, createPersonServer, forestOf, makePerson, INDKOEB, STY02, STY03, VEJL, type PersonServer,
} from './personServer'
import {
  TODAY, renderPage, openPerson, openCreate, fillCreate, loaded, closeDrawer, save, type,
  field, page, sees, settle, expectLocked, reload,
} from './drawerHarness'

vi.mock('../../../../contexts/AuthContext', () => ({
  useAuth: () => ({ role: 'LocalHR', user: { employeeId: 'HR1', role: 'LocalHR' } }),
}))

let server: PersonServer
function serve(...people: Parameters<typeof createPersonServer>) {
  server = createPersonServer(...people)
  server.install()
}
beforeEach(() => serve(anna(), bo()))
afterEach(() => vi.unstubAllGlobals())

const REFUSE = { answer: { status: 422, body: { error: 'Nej' } } }
const tickAgreement = () => fireEvent.click(screen.getByLabelText('Lad også overenskomsten gælde fra datoen'))

describe('"changed" means one thing (ruling 75 a)', () => {
  it('a part-time typed another way still follows the planned value and is not sent', async () => {
    serve(anna({
      partTimeFraction: 0.8,
      scheduledProfile: {
        effectiveFrom: '2026-09-01', effectiveTo: null, partTimeFraction: 0.6, position: null, employmentCategory: null,
      },
    }))
    renderPage()
    await openPerson()
    type('ep-part-time', '0.8')
    type('pd-effective-from', '2026-09-01')
    await waitFor(() => expect(Number(field('ep-part-time').value)).toBe(0.6))
    save()
    await settle()
    expect(server.writes()).toEqual([])
  })
})

describe('one read per field (ruling 75 b)', () => {
  it('a field whose read is out is not read again, whatever else is retried', async () => {
    server.on('birthDateGet', { answer: { status: 500, body: {} } })
    server.on('childSickGet', { answer: { status: 500, body: {} } })
    renderPage()
    await openPerson()
    const section = () => screen.getByRole('region', { name: 'Berettigelse' })
    // Birth date's button first, the child's sick day's second.
    const buttons = () => within(section()).getAllByRole('button', { name: 'Prøv igen' })
    await waitFor(() => expect(buttons()).toHaveLength(2))
    const child = server.on('childSickGet', { hold: true })
    const birth = server.on('birthDateGet', { hold: true })
    fireEvent.click(buttons()[1])
    fireEvent.click(buttons()[0])
    await waitFor(() => expect(birth.reached && child.reached).toBe(true))
    expect(buttons()[0]).toBeDisabled()
    expect(buttons()[1]).toBeDisabled()
    fireEvent.click(buttons()[1])
    await settle()
    expect(server.of('childSickGet')).toHaveLength(2)
    child.release()
    birth.release()
    await waitFor(() => expect(field('ep-child-sick')).toBeEnabled())
    await waitFor(() => expect(field('ep-birth-date')).toBeEnabled())
  })
})

describe('while "Opret" is out (ruling 75 c)', () => {
  it('every field is off', async () => {
    renderPage()
    await openCreate()
    fillCreate()
    const held = server.on('create', { hold: true })
    save()
    await waitFor(() => expect(held.reached).toBe(true))
    for (const id of ['pd-create-user-id', 'pd-create-username', 'pd-create-password', 'ep-display-name', 'ep-email',
      'ep-primary-org', 'ep-agreement', 'pd-placement', 'pd-apex', 'pd-promote', 'pd-employment-start']) {
      expect(field(id)).toBeDisabled()
    }
    held.release()
  })

  it('"Hent" opens the person under the id the server answered with', async () => {
    serve(anna(), makePerson({ userId: 'NY-1', displayName: 'Ny Server', version: 5 }))
    renderPage()
    await openCreate()
    fillCreate()
    server.on('create', { answer: { status: 201, body: { userId: 'NY-1', version: 1, primaryOrgId: STY02 } } })
    save()
    await expectLocked()
    reload()
    await loaded('Ny Server')
  })
})

describe('"Hent" after a transfer, when a list cannot be read (ruling 75 d)', () => {
  async function halfTransfer() {
    renderPage()
    await openPerson()
    server.on('profile', REFUSE)
    type('ep-primary-org', STY03)
    type('pd-placement', INDKOEB)
    type('ep-part-time', '0.8')
    save()
    await expectLocked()
    await settle()
  }
  // The old organisation's list is read first.
  const failOldList = () => server.on('roster', { answer: { status: 500, body: {} } })

  it('a person found in the list that was read is opened', async () => {
    await halfTransfer()
    failOldList()
    reload()
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Hent medarbejderen igen' })).toBeNull())
    await loaded('Anna Andersen')
  })

  it('a person in no list read, with one unread, keeps the drawer locked', async () => {
    await halfTransfer()
    server.person('anna').hidden = true
    failOldList()
    reload()
    await sees('Medarbejderlisten kunne ikke hentes. Prøv igen.')
    expect(field('ep-display-name')).toBeDisabled()
  })
})

describe('the unit menu (ruling 75 e, 77 a)', () => {
  it('holds the person\'s own unit when the view does not', async () => {
    renderPage()
    await openPerson()
    const without = forestOf()
    without[0].organisations = without[0].organisations.filter((o) => o.orgId === STY02)
    server.on('profile', REFUSE)
    server.on('forest', { answer: { status: 200, body: { forest: without } } })
    type('ep-primary-org', STY03)
    type('pd-placement', INDKOEB)
    type('ep-part-time', '0.8')
    save()
    await expectLocked()
    await settle()
    reload()
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Hent medarbejderen igen' })).toBeNull())
    await loaded('Anna Andersen')
    expect(field('pd-placement').value).toBe(INDKOEB)
    expect(page()).toContain('Er leder af Indkøb')
    // Both menus still hold her own value after another one is chosen (ruling 80 b).
    const offered = (testId: string) => Array.from((field(testId) as unknown as HTMLSelectElement).options, (o) => o.value)
    type('pd-placement', '')
    expect(offered('pd-placement')).toContain(INDKOEB)
    type('ep-primary-org', STY02)
    expect(offered('ep-primary-org')).toContain(STY03)
  })
})

describe('a late answer to "Opret" (ruling 77 b)', () => {
  it('is named by the name typed', async () => {
    renderPage()
    await openCreate()
    fillCreate()
    const held = server.on('create', { hold: true })
    save()
    await waitFor(() => expect(held.reached).toBe(true))
    closeDrawer()
    held.release()
    await sees('Ny Person: Oprettet')
  })
})

describe('a value not stored says the date it was to apply from (ruling 77 c)', () => {
  const dated = async () => {
    renderPage()
    await openPerson()
    type('pd-effective-from', '2026-06-01')
  }

  it('somebody else changed the person', async () => {
    await dated()
    tickAgreement()
    type('ep-display-name', 'Anna Berg')
    server.touch('anna')
    save()
    await sees('Ikke gemt: navn Anna Berg og overenskomst AC fra 01-06-2026.')
  })

  it('no clear answer', async () => {
    await dated()
    tickAgreement()
    server.on('user', { answer: { status: 500, body: {} } })
    save()
    await sees('Det er uvist, om overenskomst AC fra 01-06-2026 blev gemt.')
  })

  it('half stored', async () => {
    await dated()
    server.on('profile', REFUSE)
    type('ep-display-name', 'Anna Berg')
    type('ep-part-time', '0.8')
    save()
    await sees('Gemt: navn. Ikke gemt: deltid 0,8 fra 01-06-2026 – Nej.')
  })

  it('nothing stored: the date is still in the form and is not repeated', async () => {
    await dated()
    server.on('user', REFUSE)
    tickAgreement()
    type('ep-display-name', 'Anna Berg')
    save()
    await sees('Ikke gemt: navn og overenskomst AC – Nej.')
    expect(page()).not.toContain('fra 01-06-2026')
  })
})

describe('the drawer alone (ruling 77 d)', () => {
  const drawerFor = (props: Partial<Parameters<typeof PersonDrawer>[0]>) => (
    <CalendarTestProvider today={TODAY}>
      <MemoryRouter>
        <ToastProvider>
          <PersonDrawer open organizations={[]} forest={forestOf()} onClose={vi.fn()} onSaved={vi.fn()} {...props} />
        </ToastProvider>
      </MemoryRouter>
    </CalendarTestProvider>
  )

  it('a person opened after an empty list keeps their own agreement', async () => {
    serve(anna({ agreementCode: 'HK' }))
    const view = render(drawerFor({ user: null, loading: true }))
    const person = server.userAs('anna') as unknown as WithEtag<User>
    view.rerender(drawerFor({ user: person }))
    await loaded('Anna Andersen')
    view.rerender(drawerFor({ user: person, organizations: orgsFromForest(forestOf()) }))
    await settle()
    expect(field('ep-agreement').value).toBe('HK')
  })

  it('a person still being read is not told that the organisations failed', () => {
    render(drawerFor({ user: null, loading: true }))
    expect(page()).not.toContain('Organisationer kunne ikke hentes.')
  })
})

describe('the notice for a moved person is used once (ruling 77 g)', () => {
  const STY02_UNIT: SelectedNode = { id: VEJL, kind: 'unit', name: 'Vejledning', type: 'kontor' }

  /** The panel with its view of the new organisation's list held back: `'empty'` lacks the moved
      person, so that the reopening finds no row; `'unread'` has not arrived. */
  type ListView = { current: 'as read' | 'empty' | 'unread' }
  function Host({ view }: { view: ListView }) {
    const { byOrg, loadRoster, refetchRoster } = useRoster()
    const [selected, setSelected] = useState<SelectedNode>(STY02_UNIT)
    const [focus, setFocus] = useState<string>()
    const consumed = useRef(0)
    const [, setSearches] = useState(0)
    const lists = { ...byOrg }
    if (view.current === 'unread') delete lists[STY03]
    else if (view.current === 'empty' && lists[STY03]) lists[STY03] = { ...lists[STY03], employees: [] }
    return (
      <>
        <button type="button" onClick={() => { setFocus('anna'); setSearches((n) => n + 1) }}>søg</button>
        <span data-testid="consumed">{consumed.current}</span>
        <StrukturPanel
          forest={forestOf()} selected={selected} rosterByOrg={lists} rosterLoading={false} onLoadRoster={loadRoster}
          onNavigate={setSelected} canBack={false} canForward={false} onBack={vi.fn()} onForward={vi.fn()}
          onMutated={vi.fn()} onRefetchRoster={refetchRoster}
          onShowPerson={(node, id) => {
            setSelected(node)
            setFocus(id)
          }}
          onExpandSync={vi.fn()}
          focusPersonId={focus}
          onFocusConsumed={() => {
            consumed.current += 1
            setFocus(undefined)
          }}
        />
      </>
    )
  }

  async function hentAfterMove(view: ListView, first: ListView['current']) {
    render(
      <CalendarTestProvider today={TODAY}>
        <MemoryRouter>
          <ToastProvider>
            <Host view={view} />
          </ToastProvider>
        </MemoryRouter>
      </CalendarTestProvider>,
    )
    await openPersonInPanel()
    server.on('profile', REFUSE)
    type('ep-primary-org', STY03)
    type('pd-placement', INDKOEB)
    type('ep-part-time', '0.8')
    save()
    await expectLocked()
    await settle()
    view.current = first
    reload()
  }

  const searchAgain = async (view: ListView) => {
    view.current = 'as read'
    fireEvent.click(screen.getByRole('button', { name: 'søg' }))
    await loaded('Anna Andersen')
    expect(page()).not.toContain('Ikke gemt:')
  }

  it('a later search opens them without the old sentences', async () => {
    const view: ListView = { current: 'as read' }
    await hentAfterMove(view, 'empty')
    await waitFor(() => expect(screen.getByTestId('consumed').textContent).toBe('1'))
    closeDrawer()
    await searchAgain(view)
  })

  it('nor after the drawer was closed before the new list arrived (ruling 80 c)', async () => {
    const view: ListView = { current: 'as read' }
    await hentAfterMove(view, 'unread')
    await settle()
    closeDrawer()
    await searchAgain(view)
  })

  async function openPersonInPanel() {
    fireEvent.click(await screen.findByTestId('person-edit-anna'))
    await loaded('Anna Andersen')
  }
})
