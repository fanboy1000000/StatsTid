// S156 15608-T — the drawer after "Gem": what is said, what is locked, and that the next save works
// (K6; B-8b, B-9, B-9b, B-10, B-10a, B-11; rulings 33 to 35, 43, 44, 46, 55, 57).
//
// Red conditions, on the code before 15608: every save sends the users PUT and the profile PUT and
// goes on after a refusal; the drawer stays open with the raw server text and is never locked; there
// is no "Hent medarbejderen igen"; creation says nothing of what was stored.

import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import { anna, bo, createPersonServer, DRIFT, VEJL, type PersonServer } from './personServer'
import {
  renderPage, openPerson, openCreate, fillCreate, expectLocked, reload, loaded, save, saveButton,
  type, press, field, page, sees, settle,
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

const PART_TIME_NO = { answer: { status: 422, body: { error: 'Deltid er ikke tilladt' } } }
const NOTHING_STORED = 'Deltid er ikke tilladt'
const PLACEMENT_422 = 'Den valgte placering er ugyldig (enheden er slettet eller hører til en anden organisation).'
const LEADER_422 = 'En leder skal være medarbejder i den enhed, vedkommende leder.'

async function halfSave() {
  renderPage()
  await openPerson()
  server.on('profile', PART_TIME_NO)
  type('ep-display-name', 'Anna B')
  type('ep-part-time', '0.8')
  save()
}

describe('[S156 RED] a change that is half stored (B-9)', () => {
  it('names both, locks, and opens the person again with the stored values; the next save works', async () => {
    await halfSave()
    await sees(/Gemt: navn\. Ikke gemt: deltid 0,8 – Deltid er ikke tilladt/)
    await expectLocked()
    expect(server.keys()).toEqual(['user', 'profile'])

    reload()
    await loaded('Anna B')
    expect(field('ep-part-time').value).toBe('1.000')
    expect(page()).toContain('Ikke gemt:')

    type('ep-position', 'Chef')
    save()
    await waitFor(() => expect(server.person('anna').position).toBe('Chef'))
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    expect(page()).not.toContain('Ikke gemt:')
  })

  it('name, e-mail and agreement refused in one request: one reason, the birth date not tried', async () => {
    renderPage()
    await openPerson()
    server.on('user', { answer: { status: 422, body: { error: 'Nej' } } })
    type('ep-display-name', 'Anna B')
    type('ep-email', 'b@x.dk')
    type('ep-birth-date', '1990-05-01')
    save()
    await sees('Ikke gemt: navn og e-mail – Nej')
    expect(page()).toMatch(/fødselsdato[^.;]*ikke forsøgt/i)
    expect(server.keys()).toEqual(['user'])
    expect(server.person('anna').birthDate).toBe('1980-02-01')
  })

  it('somebody else changed the person (412): "ændret af en anden", locked', async () => {
    renderPage()
    await openPerson()
    server.touch('anna', { position: 'Anden' })
    type('ep-display-name', 'Anna B')
    save()
    await sees('Medarbejderen er ændret af en anden.')
    await expectLocked()
    expect(server.keys()).toEqual(['user'])
  })

  it('somebody else made the child\'s-sick-day setting first (409): their value is not adopted (B-8b)', async () => {
    renderPage()
    await openPerson()
    server.person('anna').childSick = { eligible: true, version: 1 }
    press('ep-child-sick')
    save()
    await sees('Medarbejderen er ændret af en anden.')
    await expectLocked()
    expect(server.of('childSickGet')).toHaveLength(1)
    expect(server.keys()).toEqual(['childSick'])

    reload()
    await loaded('Anna Andersen')
    expect(field('ep-child-sick').checked).toBe(true)
  })
})

describe('[S156 RED] nothing stored (B-9b)', () => {
  it('a refused part-time sends one request and keeps the drawer open and the typing', async () => {
    renderPage()
    await openPerson()
    server.on('profile', PART_TIME_NO)
    type('ep-part-time', '0.8')
    save()
    await sees(NOTHING_STORED)
    await settle()
    expect(server.keys()).toEqual(['profile'])
    expect(field('ep-part-time').value).toBe('0.8')
    expect(saveButton()).toBeEnabled()
    expect(screen.queryByRole('button', { name: 'Hent medarbejderen igen' })).toBeNull()
  })
})

describe('[S156 RED] no clear answer is "uvist" and locks (B-10)', () => {
  it.each([
    ['500', { answer: { status: 500, body: { error: 'boom' } } }],
    ['no answer', { lose: true }],
  ])('the name answered %s', async (_label, rule) => {
    renderPage()
    await openPerson()
    server.on('user', rule)
    type('ep-display-name', 'Anna B')
    save()
    await sees(/Det er uvist, om .*navn.* blev gemt\./)
    await expectLocked()
    expect(page()).not.toContain('Ikke gemt')
  })
})

describe('[S156 RED] opening again when the list cannot say (B-10a, ruling 35)', () => {
  it('a list that cannot be read keeps the drawer locked and says so', async () => {
    await halfSave()
    await expectLocked()
    await settle()
    for (let i = 0; i < 3; i++) server.on('roster', { answer: { status: 500, body: { error: 'x' } } })
    reload()
    await sees('Medarbejderlisten kunne ikke hentes. Prøv igen.')
    expect(field('ep-display-name')).toBeDisabled()
    expect(saveButton()).toBeDisabled()
  })

  it('a person in no list closes the drawer, and the toast holds the sentences', async () => {
    await halfSave()
    await expectLocked()
    server.person('anna').hidden = true
    reload()
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    await sees(/Anna (Andersen|B) findes ikke længere i en liste, du kan se\./)
    expect(page()).toContain('Ikke gemt:')
  })
})

describe('[S156 RED] nothing to save (K6, ruling 34)', () => {
  const NOTHING = 'Der er ingen ændringer at gemme.'

  it('nothing changed at all: nothing is sent', async () => {
    renderPage()
    await openPerson()
    save()
    await sees(NOTHING)
    expect(server.writes()).toEqual([])
  })

  it('the sick-day switch on and off, spaces after the name and "1" for "1.000": nothing is sent', async () => {
    renderPage()
    await openPerson()
    press('ep-child-sick')
    press('ep-child-sick')
    type('ep-display-name', 'Anna Andersen  ')
    type('ep-part-time', '1')
    save()
    await sees(NOTHING)
    expect(server.writes()).toEqual([])
  })

  it('opened before midnight and saved after: the date is not a change', async () => {
    const view = renderPage('2026-07-16')
    await openPerson()
    view.setToday('2026-07-17')
    save()
    await sees(NOTHING)
    expect(server.writes()).toEqual([])
  })

  it('a cleared e-mail is sent as "" and the next opening shows it empty (ruling 37)', async () => {
    renderPage()
    await openPerson()
    type('ep-email', '')
    save()
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    expect(server.writes().map((w) => [w.key, w.body])).toEqual([['user', { email: '' }]])
    await openPerson()
    expect(field('ep-email').value).toBe('')
  })
})

describe('[S156 RED] "Opret" (B-11, rulings 33, 44, 46, 55, 57)', () => {
  async function create(promote = true) {
    renderPage()
    await openCreate()
    fillCreate()
    if (promote) press('pd-promote')
    save()
  }

  it.each([
    [
      'the unit refused (422)', 'unit', { status: 422 },
      [`Medarbejderen er oprettet, men ikke placeret i Vejledning: ${PLACEMENT_422}`, 'Leder af Vejledning – ikke forsøgt.'],
    ],
    [
      'the unit refused (409)', 'unit', { status: 409 },
      ['Medarbejderen er oprettet, men ikke placeret i Vejledning: medarbejderen er ændret af en anden.', 'Leder af Vejledning – ikke forsøgt.'],
    ],
    [
      'the unit refused (412)', 'unit', { status: 412 },
      ['Medarbejderen er oprettet, men ikke placeret i Vejledning: medarbejderen er ændret af en anden.'],
    ],
    [
      'the unit uncertain (500)', 'unit', { status: 500 },
      ['Medarbejderen er oprettet. Det er uvist, om medarbejderen blev placeret i Vejledning.', 'Leder af Vejledning – ikke forsøgt.'],
    ],
    [
      'the leader refused (422)', 'leaderAdd', { status: 422 },
      [`Medarbejderen er oprettet og placeret i Vejledning, men ikke gjort til leder: ${LEADER_422}`],
    ],
    [
      'the leader uncertain (500)', 'leaderAdd', { status: 500 },
      ['Medarbejderen er oprettet og placeret i Vejledning. Det er uvist, om medarbejderen blev gjort til leder.'],
    ],
  ] as const)('%s', async (_label, key, answered, sentences) => {
    server.on(key, { answer: { status: answered.status, body: { error: 'server text' } } })
    await create()
    for (const sentence of sentences) await sees(sentence)
    if (key === 'leaderAdd') expect(page()).not.toContain('ikke placeret')
    await expectLocked()

    reload()
    await loaded('Ny Person')
    expect(server.of('create')).toHaveLength(1)
  })

  it('no answer: everything typed stays, the form is open; trying again is safe (ruling 33)', async () => {
    server.on('create', { lose: true })
    await create(false)
    await sees(
      'Det er uvist, om medarbejderen blev oprettet. Prøv igen: findes medarbejderen allerede, får du det at vide.',
    )
    expect(field('pd-create-user-id').value).toBe('ny')
    expect(field('ep-display-name')).toBeEnabled()
    expect(saveButton()).toBeEnabled()

    save()
    await sees('Der findes allerede en medarbejder med dette nummer eller brugernavn.')
  })

  it('409 keeps the form open with its own sentence', async () => {
    server.on('create', { answer: { status: 409, body: { error: 'exists' } } })
    await create(false)
    await sees('Der findes allerede en medarbejder med dette nummer eller brugernavn.')
    expect(field('pd-create-username').value).toBe('ny')
    expect(saveButton()).toBeEnabled()
  })
})

describe('[S156 RED] an edit of the unit or the leader says the hook\'s sentence (B-9, ruling 46)', () => {
  it('the name stored, the leader refused: no server text, and the other leader step named', async () => {
    renderPage()
    await openPerson()
    server.on('leaderAdd', { answer: { status: 422, body: { error: 'server text' } } })
    type('ep-display-name', 'Anna B')
    type('pd-placement', DRIFT)
    press('pd-promote')
    save()
    await sees(`Gemt: navn og enhed. Ikke gemt: leder af Drift – ${LEADER_422}`)
    expect(page()).not.toContain('server text')
    await expectLocked()
  })

  it('a leader who is gone when removed: the new sentence (needs 15605)', async () => {
    server.person('anna').leaderOf = [VEJL]
    renderPage()
    await openPerson()
    server.person('anna').leaderOf = []
    press('pd-promote')
    save()
    await sees('Medarbejderen er ikke længere leder af enheden.')
  })
})
