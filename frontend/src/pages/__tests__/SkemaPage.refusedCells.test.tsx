// S155 TASK-15509-T — a refused save names the cells it did not store (PLAN-s155 contract K7;
// REF A3, criteria A-13 and A-14; ruling step4-c1 6). The fake server answers 422 unless the test
// says otherwise; the clock is simulated.
//
// Red conditions (S155 RED, on the base 4ce95d22): the alert ends in "Dage: 3. marts." and names no
// cell ("expected 'Kunne ikke gemme (marts 2026): ...' to contain 'Ikke gemt: ...'").
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { screen, fireEvent, within } from '@testing-library/react'
import { march, marchDate } from '../../test/skemaMonthFixtures'
import {
  advance, alerts, cell, failed, openMarch, press, startServer, type, typeAndSave, type FakeServer,
} from '../../test/skemaPageServer'

vi.mock('../../contexts/AuthContext', () => ({
  useAuth: () => ({ user: { employeeId: 'emp001', role: 'Employee' }, role: 'Employee', orgId: 'STY01', agreementCode: 'AC' }),
}))

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

let server: FakeServer
beforeEach(() => { server = startServer(mockFetch) })
afterEach(() => { vi.useRealTimers() })

const drift = (day: number) => `Drift & support dag ${day}`
const refusal = () => failed(422, { error: 'nope' })
const notSaved = () => alerts().find((a) => a.includes('Kunne ikke gemme')) ?? ''
/** The cells listed after `label`, up to the end of that list. */
function listed(label: 'Ikke gemt' | 'Sat tilbage' | 'Det drejer sig om') {
  // A list ends at a full stop before the next sentence; the one in "3. marts" does not end it.
  const match = notSaved().match(new RegExp(`${label}: (.*?)(?: og (\\d+) mere)?\\.(?: (?=[A-ZÆØÅ])|$)`))
  return { cells: match ? match[1].split('; ') : [], more: match?.[2] ? Number(match[2]) : 0 }
}

describe('S155 RED A-13: every refused cell is named with row, date and value', () => {
  it('two cells, one typed and one emptied: the value and "fjernet"; no list of bare days', async () => {
    server.march = march()
    server.march.absences = [{ date: marchDate(4), absenceType: 'VACATION', hours: 7.4, feriedage: 1, creditedHours: 7.4 }]
    await openMarch()
    server.next.save = [refusal()]
    type(drift(3), '7,5')
    type('Ferie dag 4', '')
    await advance(1100)

    expect(listed('Ikke gemt').cells.sort()).toEqual(['Drift & support, 3. marts, 7,50', 'Ferie, 4. marts, fjernet'])
    expect(notSaved()).not.toContain('Dage:')
    expect(listed('Sat tilbage').cells.sort()).toEqual(['Drift & support, 3. marts', 'Ferie, 4. marts'])
  })

  it('seven cells: five are named, then "og 2 mere", in both lists', async () => {
    await openMarch()
    server.next.save = [refusal()]
    for (const day of [2, 3, 4, 5, 6, 9, 10]) type(drift(day), '1')
    await advance(1100)

    expect(listed('Ikke gemt').cells).toHaveLength(5)
    expect(listed('Ikke gemt').more).toBe(2)
    for (const name of listed('Ikke gemt').cells) expect(name).toMatch(/^Drift & support, \d{1,2}\. marts, 1,00$/)
    expect(new Set(listed('Ikke gemt').cells).size).toBe(5)
    expect(listed('Sat tilbage').cells).toHaveLength(5)
    expect(listed('Sat tilbage').more).toBe(2)
  })

  it('clock times are named as such', async () => {
    server.march = march({ worked: [3], end: '15:00' })
    await openMarch()
    server.next.save = [refusal()]
    fireEvent.click(screen.getByRole('button', { name: `Registrér arbejdstid ${marchDate(3)}` }))
    fireEvent.change(within(screen.getByRole('dialog')).getByLabelText('Til'), { target: { value: '16:00' } })
    await advance(1100)

    expect(listed('Ikke gemt').cells).toEqual(['Arbejdstid, 3. marts, 08:00-16:00'])
  })

  it('an answer that may have stored: the cells follow "Det drejer sig om:", not "Ikke gemt"', async () => {
    await openMarch()
    server.next.save = [failed(500)]
    await typeAndSave(drift(3), '7,5')

    expect(notSaved()).toContain('Det er uvist, om ændringerne blev gemt.')
    expect(listed('Det drejer sig om').cells.join(' ')).toContain('Drift & support, 3. marts')
    expect(notSaved()).not.toMatch(/Ikke gemt:|Sat tilbage:|Dage:/)
  })
})

describe('S155 RED A-14: a cell typed again is called "not saved", never "put back" (M34)', () => {
  /** Two cells are saved together, the save is held, `newer` is typed, then the refusal comes. */
  async function refusedAfter(newer: () => void) {
    server.march = march()
    server.march.entries = [3, 4].map((d) => ({ date: marchDate(d), projectCode: 'DRIFT', hours: 1 }))
    await openMarch()
    server.hold('save')
    type(drift(3), '7')
    type(drift(4), '6')
    await advance(1100)
    newer()
    await server.heldOf('save')[0].answer(refusal())
  }

  it('a newer value stays and the cell is not said to be put back', async () => {
    await refusedAfter(() => type(drift(3), '5'))

    expect(listed('Ikke gemt').cells.sort()).toEqual(['Drift & support, 3. marts, 7,00', 'Drift & support, 4. marts, 6,00'])
    expect(listed('Sat tilbage').cells).toEqual(['Drift & support, 4. marts'])
    expect(cell(drift(3)).value).toBe('5')
    expect(cell(drift(4)).value).toBe('1')
  })

  it('a newer emptying stays too', async () => {
    await refusedAfter(() => type(drift(3), ''))

    expect(listed('Sat tilbage').cells).toEqual(['Drift & support, 4. marts'])
    expect(cell(drift(3)).value).toBe('')
  })

  it('newer clock times stay and the day is not said to be put back', async () => {
    server.march = march({ worked: [3], end: '15:00' })
    await openMarch()
    server.hold('save')
    await press(`Registrér arbejdstid ${marchDate(3)}`)
    const til = () => within(screen.getByRole('dialog')).getByLabelText('Til') as HTMLInputElement
    fireEvent.change(til(), { target: { value: '16:00' } })
    await advance(1100)
    fireEvent.change(til(), { target: { value: '17:00' } })
    await server.heldOf('save')[0].answer(refusal())

    expect(listed('Ikke gemt').cells).toEqual(['Arbejdstid, 3. marts, 08:00-16:00'])
    expect(notSaved()).not.toContain('Sat tilbage:')
    expect(til().value).toBe('17:00')
  })
})
