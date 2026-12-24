// S156 15608-T — a field that was not read is locked and never sent (B-12, B-12a, B-12b, ruling 4
// and 26), and the person's own agreement code is in the menu (B-13).
//
// Red conditions, on the code before 15608: a failed hire-date or child's-sick-day read leaves the
// field open, so what HR types is sent; no field says "Kunne ikke hentes" or offers "Prøv igen";
// AC_RESEARCH is shown as AC.

import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { screen, waitFor, within, fireEvent } from '@testing-library/react'
import { anna, createPersonServer, type PersonServer, type RequestKey } from './personServer'
import { renderPage, openPerson, save, type, press, field, sees, settle } from './drawerHarness'

vi.mock('../../../../contexts/AuthContext', () => ({
  useAuth: () => ({ role: 'LocalHR', user: { employeeId: 'HR1', role: 'LocalHR' } }),
}))

let server: PersonServer
beforeEach(() => {
  server = createPersonServer(anna({ childSick: { eligible: false, version: 4 } }))
  server.install()
})
afterEach(() => vi.unstubAllGlobals())

const section = () => screen.getByRole('region', { name: 'Berettigelse' })
const retry = () => within(section()).getByRole('button', { name: 'Prøv igen' })
const reads = (key: RequestKey) => server.of(key).length

const FIELDS = [
  ['birth date', 'birthDateGet', 'ep-birth-date'],
  ['hire date', 'hireDateGet', 'ep-employment-start'],
  ['child\'s sick day', 'childSickGet', 'ep-child-sick'],
] as const

async function openWithout(key: RequestKey) {
  server.on(key, { answer: { status: 500, body: { error: 'x' } } })
  renderPage()
  await openPerson()
}

describe('[S156 RED] a field that was not read (B-12, B-12b)', () => {
  it.each(FIELDS)('the %s is locked and says so; saving a name leaves it alone', async (_label, key, testId) => {
    await openWithout(key)
    await waitFor(() => expect(section().textContent).toMatch(/kunne ikke hentes/i))
    expect(retry()).toBeEnabled()
    expect(field(testId)).toBeDisabled()

    type('ep-display-name', 'Anna B')
    save()
    await waitFor(() => expect(server.person('anna').displayName).toBe('Anna B'))
    await settle()
    expect(server.keys()).toEqual(['user'])
    expect(server.person('anna')).toMatchObject({
      birthDate: '1980-02-01', employmentStartDate: '2020-01-01', childSick: { eligible: false, version: 4 },
    })
  })
})

describe('[S156 RED] "Prøv igen" (B-12a)', () => {
  it.each(FIELDS)('reads the %s alone and keeps what was typed elsewhere', async (_label, key, testId) => {
    await openWithout(key)
    await waitFor(() => expect(section().textContent).toMatch(/kunne ikke hentes/i))
    type('ep-display-name', 'Anna skriver')
    const others = (['userGet', 'profileGet', 'birthDateGet', 'hireDateGet', 'childSickGet'] as const).filter((k) => k !== key)
    const before = others.map(reads)
    fireEvent.click(retry())
    await waitFor(() => expect(field(testId)).toBeEnabled())
    expect(others.map(reads)).toEqual(before)
    expect(field('ep-display-name').value).toBe('Anna skriver')
  })

  it('the child\'s sick day is then saved with the version from that read', async () => {
    await openWithout('childSickGet')
    await waitFor(() => expect(section().textContent).toMatch(/kunne ikke hentes/i))
    fireEvent.click(retry())
    await waitFor(() => expect(field('ep-child-sick')).toBeEnabled())
    press('ep-child-sick')
    save()
    await waitFor(() => expect(server.of('childSick')).toHaveLength(1))
    expect(server.of('childSick')[0].ifMatch).toBe('"4"')
  })

  it('the person\'s version does not move by the read: a birth date is still refused', async () => {
    await openWithout('birthDateGet')
    await waitFor(() => expect(section().textContent).toMatch(/kunne ikke hentes/i))
    server.touch('anna', { position: 'Anden' })
    fireEvent.click(retry())
    await waitFor(() => expect(field('ep-birth-date')).toBeEnabled())
    type('ep-birth-date', '1990-05-01')
    save()
    await sees('Medarbejderen er ændret af en anden.')
    expect(server.person('anna').birthDate).toBe('1980-02-01')
  })
})

describe('[S156 RED] the person\'s own agreement code (B-13)', () => {
  it('AC_RESEARCH is shown as AC_RESEARCH', async () => {
    server.person('anna').agreementCode = 'AC_RESEARCH'
    renderPage()
    await openPerson()
    expect(field('ep-agreement').value).toBe('AC_RESEARCH')
  })

  it('saving another field does not change it', async () => {
    server.person('anna').agreementCode = 'AC_RESEARCH'
    renderPage()
    await openPerson()
    type('ep-display-name', 'Anna B')
    save()
    await waitFor(() => expect(server.writes().map((w) => [w.key, w.body])).toEqual([['user', { displayName: 'Anna B' }]]))
    expect(server.person('anna').agreementCode).toBe('AC_RESEARCH')
  })
})
