// S156 15608-T — a date earlier than today, and the planned change (K6, rulings 38, 39, 45, 40).
// B-9c is replaced by the two ticks.
//
// Red conditions, on the code before 15608: there are no ticks and no line on part-time and
// position; a date moved back sends the name, agreement and profile whether or not anything changed;
// a carry-forward tick stays set when it is no longer offered.

import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import { anna, createPersonServer, type PersonServer } from './personServer'
import { renderPage, openPerson, save, type, press, field, page, sees, TODAY } from './drawerHarness'

vi.mock('../../../../contexts/AuthContext', () => ({
  useAuth: () => ({ role: 'LocalHR', user: { employeeId: 'HR1', role: 'LocalHR' } }),
}))

let server: PersonServer
beforeEach(() => {
  server = createPersonServer(anna())
  server.install()
})
afterEach(() => vi.unstubAllGlobals())

const PAST = '2026-05-01'
const AGREEMENT_TICK = 'Lad også overenskomsten gælde fra datoen'
const PROFILE_TICK = 'Lad også deltid og stilling gælde fra datoen'
const LINE = 'Deltid og stilling gemmes sammen og gælder begge fra den valgte dato.'
const tick = (name: string) => screen.queryByRole('checkbox', { name }) as HTMLInputElement | null
const bodies = () => server.writes().map((w) => [w.key, w.body])

async function open() {
  renderPage()
  await openPerson()
}

describe('[S156 RED] the two ticks at an earlier date (ruling 39)', () => {
  it('are offered only for an earlier date and only while the value is unchanged, off', async () => {
    await open()
    expect(tick(AGREEMENT_TICK)).toBeNull()
    type('pd-effective-from', PAST)
    expect(tick(AGREEMENT_TICK)?.checked).toBe(false)
    expect(tick(PROFILE_TICK)?.checked).toBe(false)

    type('ep-agreement', 'HK')
    expect(tick(AGREEMENT_TICK)).toBeNull()
    expect(tick(PROFILE_TICK)).not.toBeNull()

    type('pd-effective-from', TODAY)
    expect(tick(PROFILE_TICK)).toBeNull()
  })

  it('a ticked agreement is sent with the date, although unchanged', async () => {
    await open()
    type('pd-effective-from', PAST)
    press_tick(AGREEMENT_TICK)
    save()
    await waitFor(() => expect(bodies()).toEqual([['user', { effectiveFrom: PAST, agreementCode: 'AC' }]]))
  })

  it('ticked part-time and position are sent with the date, both values', async () => {
    await open()
    type('pd-effective-from', PAST)
    press_tick(PROFILE_TICK)
    save()
    await waitFor(() =>
      expect(bodies()).toEqual([['profile', { effectiveFrom: PAST, partTimeFraction: 1, position: 'Fuldmægtig' }]]),
    )
  })

  it('the date alone sends nothing and asks what should apply', async () => {
    await open()
    type('pd-effective-from', PAST)
    save()
    await sees('Vælg også, hvad der skal gælde fra datoen.')
    expect(server.writes()).toEqual([])
  })

  it('a change of part-time at an earlier date says that position goes with it (QUAL-366)', async () => {
    await open()
    type('pd-effective-from', PAST)
    expect(page()).not.toContain(LINE)
    type('ep-part-time', '0.8')
    expect(page()).toContain(LINE)
    type('pd-effective-from', TODAY)
    expect(page()).not.toContain(LINE)
  })
})

describe('[S156 RED] the unchanged agreement code does not follow the date (ruling 38)', () => {
  // HK until 30 November, AC since; today is in December.
  async function openInDecember() {
    renderPage('2026-12-10')
    await openPerson()
    type('pd-effective-from', '2026-11-01')
  }

  it('a change of name from 1 November sends no agreement code', async () => {
    await openInDecember()
    type('ep-display-name', 'Anna B')
    save()
    await waitFor(() => expect(bodies()).toEqual([['user', { displayName: 'Anna B' }]]))
  })

  it('a change of birth date from 1 November sends no users request at all', async () => {
    await openInDecember()
    type('ep-birth-date', '1990-05-01')
    save()
    await waitFor(() => expect(bodies()).toEqual([['birthDate', { birthDate: '1990-05-01' }]]))
  })

  it('the tick on sends AC', async () => {
    await openInDecember()
    press_tick(AGREEMENT_TICK)
    save()
    await waitFor(() => expect(bodies()).toEqual([['user', { effectiveFrom: '2026-11-01', agreementCode: 'AC' }]]))
  })
})

describe('[S156 RED] a planned-change tick that is no longer offered is cleared (ruling 45)', () => {
  const CARRY = 'pd-agreement-scheduled-carry-forward'
  const planned = () => {
    server.person('anna').scheduledAgreement = { effectiveFrom: '2026-12-01', effectiveTo: null, agreementCode: 'PROSA' }
  }

  it('the value goes back: nothing is sent; changed again the tick is off', async () => {
    planned()
    await open()
    type('ep-agreement', 'HK')
    press(CARRY)
    type('ep-agreement', 'AC')
    save()
    await sees('Der er ingen ændringer at gemme.')
    expect(server.writes()).toEqual([])
    type('ep-agreement', 'HK')
    expect(field(CARRY).checked).toBe(false)
  })

  it('the date moves into the planned period and back: the tick is off', async () => {
    planned()
    await open()
    type('ep-agreement', 'HK')
    press(CARRY)
    type('pd-effective-from', '2026-12-15')
    type('pd-effective-from', TODAY)
    expect(field(CARRY).checked).toBe(false)
  })
})

function press_tick(name: string) {
  const box = tick(name)
  expect(box, name).not.toBeNull()
  box!.click()
}
