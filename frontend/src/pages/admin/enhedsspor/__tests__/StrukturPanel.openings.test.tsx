// S156 15608-T — one number per opening (B-8, B-8a, B-9a; rulings 25, 32, 36): a late answer changes
// nothing in a newer drawer, the lists are read again, and a toast names the person it was about.
//
// Red conditions, on the code before 15608: a late read fills the drawer now open with the earlier
// person, or closes it; a finished save or removal closes whichever drawer is open; a late outcome
// is named for no one. The sections "a late profile creation, success" also carry the guard for
// ruling 32 (today the earlier form is unmounted, so Bo's drawer is left alone).

import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { screen, waitFor, fireEvent } from '@testing-library/react'
import { anna, bo, createPersonServer, INDKOEB, STY02, STY03, type PersonServer, type Rule, type RequestKey } from './personServer'
import {
  renderPage, openPerson, selectUnit, clickPerson, loaded, closeDrawer, save, saveButton, type, press,
  field, page, sees, settle, expectLocked, reload,
} from './drawerHarness'

vi.mock('../../../../contexts/AuthContext', () => ({
  useAuth: () => ({ role: 'LocalHR', user: { employeeId: 'HR1', role: 'LocalHR' } }),
}))

let server: PersonServer
beforeEach(() => {
  server = createPersonServer(anna(), bo())
  server.install()
})
afterEach(() => vi.unstubAllGlobals())

const FAIL: Rule = { hold: true, answer: { status: 500, body: { error: 'x' } } }
const OK: Rule = { hold: true }
const rosterReads = (org = STY02) => server.of('roster').filter((r) => r.path.includes(org)).length

describe('[S156 RED] a late read (B-8)', () => {
  it.each([['answers', OK], ['fails', FAIL]] as const)('Anna\'s slow read %s after Bo was opened: Bo is untouched', async (_label, rule) => {
    renderPage()
    await selectUnit()
    const held = server.on('userGet', rule)
    await clickPerson('anna')
    await waitFor(() => expect(held.reached).toBe(true))
    closeDrawer()
    await clickPerson('bo')
    await loaded('Bo Bondo')
    type('ep-display-name', 'Bo skriver')
    held.release()
    await settle()
    expect(field('ep-display-name').value).toBe('Bo skriver')
    expect(screen.getByTestId('person-drawer-title')).toHaveTextContent('Redigér Bo Bondo')
  })

  it.each([['answers', OK], ['fails', FAIL]] as const)('the same when Anna was opened by search (%s)', async (_label, rule) => {
    renderPage()
    await screen.findByTestId('soeg-button')
    const held = server.on('userGet', rule)
    fireEvent.click(screen.getByTestId('soeg-button'))
    type('search-input', 'Anna')
    fireEvent.click(await screen.findByTestId('search-person-anna'))
    await waitFor(() => expect(held.reached).toBe(true))
    closeDrawer()
    await clickPerson('bo')
    await loaded('Bo Bondo')
    held.release()
    await settle()
    expect(field('ep-display-name').value).toBe('Bo Bondo')
    expect(screen.getByTestId('person-drawer-title')).toHaveTextContent('Redigér Bo Bondo')
  })
})

interface Writer {
  key: RequestKey
  setup?: () => void
  send: () => Promise<void> | void
}
const WRITERS: Record<string, Writer> = {
  '"Gem"': { key: 'user', send: () => { type('ep-display-name', 'Anna B'); save() } },
  removal: { key: 'remove', send: () => { press('danger-open'); press('danger-confirm-submit') } },
  'the approver\'s section': {
    key: 'approverAssign',
    send: async () => {
      await waitFor(() => expect(field('approver-assign')).toBeEnabled())
      press('approver-assign')
      fireEvent.click(await screen.findByTestId('picker-row-bo'))
    },
  },
  'a profile creation': {
    key: 'profile',
    setup: () => { server.person('anna').hasProfile = false },
    send: async () => {
      fireEvent.click(await screen.findByTestId('ep-profile-create'))
      press('pd-cp-submit')
    },
  },
}

describe('[S156 RED] a late write (B-8a, rulings 25 and 32)', () => {
  it.each(
    Object.keys(WRITERS).flatMap((name) => [
      [name, 'success', OK] as const,
      [name, 'failure', FAIL] as const,
    ]),
  )('%s held, Anna closed and Bo opened, then %s', async (name, _outcome, rule) => {
    const writer = WRITERS[name]
    writer.setup?.()
    renderPage()
    await openPerson()
    const held = server.on(writer.key, rule)
    await writer.send()
    await waitFor(() => expect(held.reached).toBe(true))
    closeDrawer()
    await clickPerson('bo')
    await loaded('Bo Bondo')
    type('ep-display-name', 'Bo skriver')
    const listsBefore = rosterReads()
    held.release()
    await settle()

    expect(screen.getByTestId('person-drawer-title')).toHaveTextContent('Redigér Bo Bondo')
    expect(field('ep-display-name').value).toBe('Bo skriver')
    expect(screen.queryByTestId('person-drawer-error')).toBeNull()
    expect(saveButton()).toBeEnabled()
    await waitFor(() => expect(rosterReads()).toBeGreaterThan(listsBefore))
    await sees('Anna Andersen:')

    save()
    await waitFor(() => expect(server.person('bo').displayName).toBe('Bo skriver'))
    expect(server.of('user').slice(-1)[0]?.ifMatch).toBe('"3"')
  })

  it('"Gem" held, Anna opened again: the newer drawer keeps what was typed', async () => {
    renderPage()
    await openPerson()
    const held = server.on('user', OK)
    type('ep-display-name', 'Anna B')
    save()
    await waitFor(() => expect(held.reached).toBe(true))
    closeDrawer()
    await clickPerson('anna')
    await loaded('Anna Andersen')
    type('ep-position', 'Chef')
    held.release()
    await settle()
    expect(screen.getByTestId('person-drawer-title')).toHaveTextContent('Redigér Anna Andersen')
    expect(field('ep-position').value).toBe('Chef')
  })
})

describe('[S156 RED] a transfer that half stored (B-9a, ruling 36)', () => {
  const change = () => {
    type('ep-primary-org', STY03)
    type('pd-placement', INDKOEB)
    type('ep-part-time', '0.8')
    type('ep-birth-date', '1990-05-01')
  }
  const PART_TIME_NO = { answer: { status: 422, body: { error: 'Nej' } } }

  it('both lists are read again, and "Hent" opens the person in the new organisation', async () => {
    renderPage()
    await openPerson()
    server.on('profile', PART_TIME_NO)
    const before = [rosterReads(STY02), rosterReads(STY03)]
    change()
    save()
    await sees(/Gemt:[^.]*organisation[^.]*enhed\. Ikke gemt: deltid 0,8 – Nej/)
    expect(page()).toMatch(/fødselsdato[^.;]*ikke forsøgt/i)
    await expectLocked()
    await waitFor(() => expect(rosterReads(STY02)).toBeGreaterThan(before[0]))
    await waitFor(() => expect(rosterReads(STY03)).toBeGreaterThan(before[1]))

    reload()
    await loaded('Anna Andersen')
    expect(field('ep-primary-org').value).toBe(STY03)
    expect(field('pd-placement').value).toBe(INDKOEB)
    expect(field('ep-part-time').value).toBe('1.000')
  })

  it('a transfer stored and the leader refused: organisation and unit are stored', async () => {
    renderPage()
    await openPerson()
    server.on('leaderAdd', PART_TIME_NO)
    type('ep-primary-org', STY03)
    type('pd-placement', INDKOEB)
    press('pd-promote')
    save()
    await sees(/Gemt:[^.]*organisation[^.]*enhed\./)
    expect(page()).toMatch(/Ikke gemt: leder af Indkøb/)
    await expectLocked()
    reload()
    await loaded('Anna Andersen')
    expect(field('ep-primary-org').value).toBe(STY03)
  })

  it('held, stored, then refused after Bo was opened: the toast names all three and both lists are read', async () => {
    renderPage()
    await openPerson()
    const held = server.on('user', OK)
    server.on('profile', PART_TIME_NO)
    change()
    save()
    await waitFor(() => expect(held.reached).toBe(true))
    closeDrawer()
    await clickPerson('bo')
    await loaded('Bo Bondo')
    const before = [rosterReads(STY02), rosterReads(STY03)]
    held.release()
    await sees('Anna Andersen:')
    await sees(/Gemt:[^.]*organisation[^.]*enhed\. Ikke gemt: deltid 0,8 – Nej/)
    expect(page()).toMatch(/fødselsdato[^.;]*ikke forsøgt/i)
    expect(screen.getByTestId('person-drawer-title')).toHaveTextContent('Redigér Bo Bondo')
    expect(screen.queryByRole('button', { name: 'Hent medarbejderen igen' })).toBeNull()
    await waitFor(() => expect(rosterReads(STY02)).toBeGreaterThan(before[0]))
    await waitFor(() => expect(rosterReads(STY03)).toBeGreaterThan(before[1]))
  })
})

// GUARD (ruling 80 a): the host mounts the drawer anew for every opening. Here the next opening is
// made while a drawer is still open, so only that keeps the two apart.
describe('a new opening is a new drawer (GUARD)', () => {
  it('a held "Prøv igen" on Anna\'s profile, answered after Bo is open, leaves Bo\'s save Bo\'s', async () => {
    server.on('profileGet', { answer: { status: 500, body: {} } })
    renderPage()
    await openPerson()
    const held = server.on('profileGet', OK)
    fireEvent.click(await screen.findByRole('button', { name: 'Prøv igen' }))
    await waitFor(() => expect(held.reached).toBe(true))
    await clickPerson('bo')
    await loaded('Bo Bondo')
    type('ep-position', 'Chef')
    held.release()
    await settle()
    save()
    await waitFor(() => expect(server.of('profile')).toHaveLength(1))
    expect(server.of('profile')[0]).toMatchObject({
      path: '/api/admin/employee-profiles/bo', ifMatch: '"3"', body: { position: 'Chef' },
    })
  })

  it('"Opret" while Anna\'s opening reads are held: the form can be used', async () => {
    renderPage()
    await selectUnit()
    const held = server.on('profileGet', OK)
    await clickPerson('anna')
    await waitFor(() => expect(held.reached).toBe(true))
    fireEvent.click(screen.getByTestId('person-action-create'))
    await screen.findByTestId('pd-create-user-id')
    expect(field('pd-create-user-id')).toBeEnabled()
    expect(field('ep-display-name')).toBeEnabled()
    expect(saveButton()).toBeEnabled()
    held.release()
  })
})

