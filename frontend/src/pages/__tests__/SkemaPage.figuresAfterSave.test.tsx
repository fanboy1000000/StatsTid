// S155 TASK-15509-T — the month page reads balances, rest warnings and the month's absences again
// after a save, in one round (PLAN-s155 contract K7; REF A2, criteria A-6 to A-9, and A-11 for the
// round's reads; rulings step0b-c1 1). Reads are held by the fake server and released by the test;
// the clock is simulated. A round is one read of the balance, one of the warnings and one of the month.
//
// Red conditions (S155 RED, on the base 4ce95d22): nothing is read after a save. The vacation card
// keeps "25 dage", the warning stays, and a count of reads is 0 ("expected +0 to be 1"); a test
// that waits for a held read finds none ("expected [] to have a length of 1").
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { screen, fireEvent } from '@testing-library/react'
import {
  advance, alerts, card, cell, failed, go, monthTitle, openMarch, press, startServer, type, typeAndSave,
  type FakeServer, type Kind,
} from '../../test/skemaPageServer'

vi.mock('../../contexts/AuthContext', () => ({
  useAuth: () => ({ user: { employeeId: 'emp001', role: 'Employee' }, role: 'Employee', orgId: 'STY01', agreementCode: 'AC' }),
}))

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

let server: FakeServer
beforeEach(() => { server = startServer(mockFetch) })
afterEach(() => { vi.useRealTimers() })

const ROUND: Kind[] = ['month', 'summary', 'compliance']
const COULD_NOT = 'Saldo, fravær og advarsler kunne ikke opdateres. Tallene kan være gamle.'
const VACATION4 = 'Ferie dag 4'
const DRIFT3 = 'Drift & support dag 3'
const reads = (mark: number) => ROUND.map((k) => server.asked(k, mark))
const holdRound = () => ROUND.forEach((k) => server.hold(k))
/** Releases the i-th held read of each of the three kinds. */
async function releaseRound(i: number) {
  for (const k of ROUND) await server.heldOf(k)[i].answer()
}
/** The figures the server answers from now on: days left and the warning. */
function serve(left: number, warning: string) {
  server.vacationLeft = left
  server.warning = warning
}

describe('S155 RED A-6: the figures follow a save', () => {
  it('a saved vacation day: card, absence figures and warning are new, without changing month', async () => {
    await openMarch()
    expect(card('Ferie')).toContain('25 dage')
    serve(24, 'Advarsel efter gem')

    await typeAndSave(VACATION4, '7,4')
    await advance(500)

    expect(card('Ferie')).toContain('24 dage')
    expect(card('Ferie')).toContain('7,4 t')
    expect(screen.getByText('Advarsel efter gem')).toBeInTheDocument()
    expect(screen.queryByText('Advarsel fra start')).not.toBeInTheDocument()
  })
})

describe('S155 RED A-7: five quick edits, one round of reads', () => {
  it('the round waits for the last answer, and there is one of it', async () => {
    await openMarch()
    server.hold('save')
    const mark = server.log.length
    for (const [day, value] of [[2, '1'], [3, '2'], [4, '3'], [5, '4'], [6, '5']] as const) {
      await typeAndSave(`Drift & support dag ${day}`, value)
    }
    // The first four are answered: the fifth is still out, so nothing is read yet.
    for (let i = 0; i < 4; i++) await server.heldOf('save')[i].answer()
    expect(reads(mark)).toEqual([0, 0, 0])

    await server.heldOf('save')[4].answer()
    await advance(2000)

    expect(server.saves).toHaveLength(5)
    expect(reads(mark)).toEqual([1, 1, 1])
  })

  it('old figures and warnings stay meanwhile, and what is being typed is not overwritten', async () => {
    await openMarch()
    holdRound()
    serve(24, 'Advarsel efter gem')
    await typeAndSave(VACATION4, '7,4')
    expect(server.heldOf('summary')).toHaveLength(1)

    expect(card('Ferie')).toContain('25 dage')
    expect(screen.getByText('Advarsel fra start')).toBeInTheDocument()

    fireEvent.focus(cell(DRIFT3))
    fireEvent.change(cell(DRIFT3), { target: { value: '3' } })
    await releaseRound(0)

    expect(card('Ferie')).toContain('24 dage')
    expect(screen.getByText('Advarsel efter gem')).toBeInTheDocument()
    expect(cell(DRIFT3).value).toBe('3')
  })
})

describe('S155 RED A-8: a save answered while a round is out', () => {
  it('starts a new round (M27), and the older round, answered last, replaces nothing (M28)', async () => {
    await openMarch()
    holdRound()
    serve(24, 'Advarsel et')
    await typeAndSave(VACATION4, '7,4')
    expect(server.heldOf('summary')).toHaveLength(1)

    serve(23, 'Advarsel to')
    await typeAndSave('Ferie dag 5', '7,4')
    for (const kind of ROUND) expect(server.heldOf(kind)).toHaveLength(2)

    await releaseRound(1)
    await releaseRound(0)

    expect(card('Ferie')).toContain('23 dage')
    // Two vacation days of 7,4 hours: the older month read would say one.
    expect(card('Ferie')).toContain('14,8 t')
    expect(screen.getByText('Advarsel to')).toBeInTheDocument()
    expect(screen.queryByText('Advarsel et')).not.toBeInTheDocument()
  })
})

describe('S155 RED A-9: a re-read that fails says so', () => {
  async function savedThenRoundBroken(broken: Kind) {
    await openMarch()
    serve(24, 'Advarsel efter gem')
    server.next[broken] = [failed(500)]
    await typeAndSave(VACATION4, '7,4')
    await advance(500)
  }

  it.each(ROUND)('the %s read fails: the message, the old figures, and "Prøv igen" reads again', async (broken) => {
    await savedThenRoundBroken(broken)

    expect(screen.getByText(COULD_NOT)).toBeInTheDocument()
    expect(screen.queryByText(/Kunne ikke indlæse skema/)).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Godkend måned' })).toBeEnabled()

    await press('Prøv igen')
    await advance(500)

    expect(screen.queryByText(COULD_NOT)).not.toBeInTheDocument()
    expect(card('Ferie')).toContain('24 dage')
    expect(screen.getByText('Advarsel efter gem')).toBeInTheDocument()
  })

  // M29: a failed round marks the save as failed.
  it('the save still counts as stored: no "not saved" message, and the month is sent', async () => {
    await savedThenRoundBroken('summary')
    expect(screen.getByText(COULD_NOT)).toBeInTheDocument()
    expect(alerts().join(' | ')).not.toMatch(/Kunne ikke gemme|ikke gemt/)

    await press('Godkend måned')
    await advance(500)

    expect(server.asked('send')).toBe(1)
    expect(screen.queryByText(/blev ikke sendt/)).not.toBeInTheDocument()
  })

  it('a re-read with no answer in 15 seconds gives the same message', async () => {
    await openMarch()
    holdRound()
    await typeAndSave(VACATION4, '7,4')
    expect(server.heldOf('summary')).toHaveLength(1)

    await advance(12_000)
    expect(screen.queryByText(COULD_NOT)).not.toBeInTheDocument()
    await advance(4_000)

    expect(screen.getByText(COULD_NOT)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Prøv igen' })).toBeInTheDocument()
    expect(card('Ferie')).toContain('25 dage')
  })
})

describe('S155 RED A-11: the reads of a round answering after the month was left', () => {
  it("April keeps April's figures and warning", async () => {
    await openMarch()
    holdRound()
    serve(24, 'Advarsel efter gem')
    await typeAndSave(VACATION4, '7,4')
    for (const kind of ROUND) expect(server.heldOf(kind)).toHaveLength(1)
    ROUND.forEach((k) => server.release(k))

    await go('Næste')
    expect(card('Ferie')).toContain('10 dage')
    await releaseRound(0)
    await advance(1000)

    expect(monthTitle()).toBe('April 2026')
    expect(card('Ferie')).toContain('10 dage')
    expect(screen.getByText('Advarsel for april')).toBeInTheDocument()
    expect(cell(DRIFT3).value).toBe('2')
    type(DRIFT3, '3')
    expect(cell(DRIFT3).value).toBe('3')
  })
})
