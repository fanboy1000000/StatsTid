// The person drawer after its review (S156, rulings 72 and 73): no "Opret" without the
// organisation's row, the typed name and e-mail in a locked drawer's text, "Prøv igen" on an
// unread profile, nothing writable under the lock, and three late or out-of-view answers.

import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { screen, waitFor, fireEvent, within, render } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { ToastProvider } from '../../../../components/ui/Toast'
import { CalendarTestProvider } from '../../../../test/renderWithCalendar'
import { PersonDrawer } from '../PersonDrawer'
import { orgsFromForest } from '../personDrawerData'
import { anna, bo, createPersonServer, forestOf, STY02, STY03, INDKOEB, VEJL, type PersonServer } from './personServer'
import {
  TODAY, renderPage, openPerson, fillCreate, clickPerson, loaded, closeDrawer, save, type,
  press, field, page, sees, settle, expectLocked, reload,
} from './drawerHarness'

vi.mock('../../../../contexts/AuthContext', () => ({
  useAuth: () => ({ role: 'LocalHR', user: { employeeId: 'HR1', role: 'LocalHR' } }),
}))

let server: PersonServer
beforeEach(() => {
  server = createPersonServer(anna({ email: 'gammel@x.dk', position: 'Chef' }), bo())
  server.install()
})
afterEach(() => vi.unstubAllGlobals())

const rosterReads = () => server.of('roster').length
const NO_ORGS = 'Organisationer kunne ikke hentes.'
const createButton = () => screen.queryByRole('button', { name: 'Opret medarbejder' })

describe('no "Opret" without the organisation\'s row (ruling 72)', () => {
  const drawerFor = (organizations: ReturnType<typeof orgsFromForest>, onRetry: () => void) => (
    <CalendarTestProvider today={TODAY}>
      <MemoryRouter>
        <ToastProvider>
          <PersonDrawer
            open
            organizations={organizations}
            forest={forestOf()}
            defaultOrgId={STY03}
            onClose={vi.fn()}
            onSaved={vi.fn()}
            onReloadOrganisations={onRetry}
          />
        </ToastProvider>
      </MemoryRouter>
    </CalendarTestProvider>
  )

  it('says so with "Prøv igen"; once the row is read "Opret" is offered and sends its OK version', async () => {
    const onRetry = vi.fn()
    const view = render(drawerFor([], onRetry))
    await sees(NO_ORGS)
    expect(createButton()).toBeNull()
    // The menu holds the drawer's own organisation, not another one's name.
    expect(field('ep-primary-org').value).toBe(STY03)
    fillCreate()
    fireEvent.submit(field('pd-create-user-id').closest('form')!)
    await settle()
    expect(server.writes()).toEqual([])

    fireEvent.click(screen.getByRole('button', { name: 'Prøv igen' }))
    expect(onRetry).toHaveBeenCalledTimes(1)

    view.rerender(drawerFor(orgsFromForest(forestOf()), onRetry))
    await waitFor(() => expect(createButton()).not.toBeNull())
    expect(page()).not.toContain(NO_ORGS)
    expect(field('ep-agreement').value).toBe('HK')
    fireEvent.click(createButton()!)
    await waitFor(() => expect(server.of('create')).toHaveLength(1))
    expect(server.of('create')[0].body).toMatchObject({ okVersion: 'OK24', agreementCode: 'HK' })
  })
})

describe('a locked drawer says what was typed (ruling 73 b)', () => {
  it('somebody else changed the person: the name and the cleared e-mail are shown', async () => {
    renderPage()
    await openPerson()
    server.touch('anna')
    type('ep-display-name', 'Anna Berg')
    type('ep-email', '')
    save()
    await sees('Medarbejderen er ændret af en anden. Ikke gemt: navn Anna Berg og e-mail (tom).')
  })

  it('uncertain: the typed values are in the "uvist" sentence', async () => {
    renderPage()
    await openPerson()
    server.on('user', { answer: { status: 500, body: { error: 'boom' } } })
    type('ep-display-name', 'Anna Berg')
    type('ep-email', 'a@b.dk')
    save()
    await sees('Det er uvist, om navn Anna Berg og e-mail a@b.dk blev gemt.')
  })

  it('half stored: a cleared position says "(tom)"', async () => {
    renderPage()
    await openPerson()
    server.on('profile', { answer: { status: 422, body: { error: 'Nej' } } })
    type('ep-display-name', 'Anna Berg')
    type('ep-position', '')
    save()
    await sees('Gemt: navn. Ikke gemt: stilling (tom) – Nej.')
  })
})

describe('a profile that could not be read (ruling 73 c)', () => {
  it('has "Prøv igen", which reads the profile alone and leaves the person\'s version', async () => {
    server.on('profileGet', { answer: { status: 500, body: { error: 'x' } } })
    renderPage()
    await openPerson()
    const section = () => screen.getByRole('region', { name: 'Profil' })
    await waitFor(() => expect(section().textContent).toContain('Profilen kunne ikke hentes.'))
    expect(section().textContent).not.toContain('Luk panelet')
    type('ep-display-name', 'Anna skriver')
    const others = () => (['userGet', 'birthDateGet', 'hireDateGet', 'childSickGet'] as const).map((k) => server.of(k).length)
    const before = others()

    fireEvent.click(within(section()).getByRole('button', { name: 'Prøv igen' }))
    await waitFor(() => expect(field('ep-position')).toBeEnabled())
    expect(field('ep-position').value).toBe('Chef')
    expect(field('ep-display-name').value).toBe('Anna skriver')
    expect(others()).toEqual(before)
    expect(section().textContent).not.toContain('kunne ikke hentes')

    type('ep-position', 'Leder')
    save()
    await waitFor(() => expect(server.person('anna').position).toBe('Leder'))
  })
})

describe('nothing is written under the lock (ruling 73 d)', () => {
  const exceptions = () => {
    const served = server.fetch
    vi.stubGlobal('fetch', (url: string, init?: RequestInit) =>
      url.includes('/api/flex-cap-exceptions/')
        ? Promise.resolve({ ok: true, status: 200, headers: new Headers(), json: async () => [], text: async () => '[]' })
        : served(url, init),
    )
  }
  const halfSave = () => {
    server.on('profile', { answer: { status: 422, body: { error: 'Nej' } } })
    type('ep-display-name', 'Anna Berg')
    type('ep-part-time', '0.8')
    save()
  }

  it('the flex cap exception is off', async () => {
    exceptions()
    renderPage()
    await openPerson()
    const grant = await screen.findByRole('button', { name: 'Giv undtagelse fra flexgrænsen' })
    expect(grant).toBeEnabled()
    halfSave()
    await expectLocked()
    expect(screen.getByRole('button', { name: 'Giv undtagelse fra flexgrænsen' })).toBeDisabled()
  })

  it('a removal question that was open is off too', async () => {
    renderPage()
    await openPerson()
    press('danger-open')
    halfSave()
    await expectLocked()
    expect(screen.getByTestId('danger-confirm-submit')).toBeDisabled()
  })
})

describe('late and out-of-view answers (ruling 73 e)', () => {
  async function openBo() {
    closeDrawer()
    await clickPerson('bo')
    await loaded('Bo Bondo')
  }

  it('a late "end vikar" answer names the person and reads the lists again', async () => {
    // The drawer takes a leader's vikar from the roster: Bo answers to Anna, and Anna has Bo as vikar.
    const served = server.fetch
    vi.stubGlobal('fetch', async (url: string, init?: RequestInit) => {
      const response = await served(url, init)
      if (!url.includes('/medarbejdere')) return response
      const roster = await response.json()
      for (const row of roster.employees) {
        if (row.employeeId === 'bo') row.structuralApproverId = 'anna'
        if (row.employeeId === 'anna') {
          row.outgoingVikar = { vikarUserId: 'bo', vikarDisplayName: 'Bo Bondo', untilDate: '2099-01-01', reason: 'FERIE' }
        }
      }
      return { ok: true, status: 200, headers: response.headers, json: async () => roster, text: async () => JSON.stringify(roster) }
    })
    renderPage()
    await openPerson()
    const end = await screen.findByTestId('vikar-end')
    const held = server.on('vikar', { hold: true, answer: { status: 404 } })
    fireEvent.click(end)
    await waitFor(() => expect(held.reached).toBe(true))
    await openBo()
    const before = rosterReads()
    held.release()
    await sees('Anna Andersen: Handling mislykkedes')
    await waitFor(() => expect(rosterReads()).toBeGreaterThan(before))
    expect(screen.getByTestId('person-drawer-title')).toHaveTextContent('Redigér Bo Bondo')
  })

  it('a late "reassign first" answer to a removal is told and the lists are read again', async () => {
    renderPage()
    await openPerson()
    const held = server.on('remove', {
      hold: true,
      answer: { status: 409, body: { error: 'Vælg en erstatning.', reportsNeedingReassignment: ['x'] } },
    })
    press('danger-open')
    press('danger-confirm-submit')
    await waitFor(() => expect(held.reached).toBe(true))
    await openBo()
    const before = rosterReads()
    held.release()
    await sees('Anna Andersen: Fjernelse mislykkedes')
    await sees('Vælg en erstatning.')
    await waitFor(() => expect(rosterReads()).toBeGreaterThan(before))
    expect(screen.queryByTestId('danger-reassign')).toBeNull()
  })

  it('"Hent" opens a person moved to an organisation outside the view, without going there', async () => {
    renderPage()
    await openPerson()
    const without = forestOf()
    without[0].organisations = without[0].organisations.filter((o) => o.orgId === STY02)
    server.on('profile', { answer: { status: 422, body: { error: 'Nej' } } })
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
    expect(screen.getByTestId(`tree-row-${VEJL}`)).toBeInTheDocument()
    expect(page()).toContain('Ikke gemt:')
    expect(field('ep-primary-org').value).toBe(STY03)
    expect(screen.getByTestId('person-drawer-title')).toHaveTextContent('Redigér Anna Andersen')
  })
})
