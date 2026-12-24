// S155 TASK-15509-T — the month page and answers that come late or never (PLAN-s155 contract K7;
// REF A4, criteria A-10, A-11, A-12; rulings step4-c2 6 and 7, step0b-c2). Every read is held by the
// fake server and released by the test; the clock is simulated.
//
// Red conditions (S155 RED, on the base 4ce95d22):
//   A-11 "March, April, March": the old March read opens the blank-days dialog over the newer
//   March read ("expect(element).not.toBeInTheDocument()" finds the dialog).
//   A-12 releases: the read after a failed send or a reopening is waited for without limit, so the
//   button stays "Godkender..." / "Genåbner..." and the page has no message ("Unable to find an
//   accessible element with the role "button" and name ..."); after "Læs måneden igen" and a row change
//   the page stays "Indlæser…" / "Gemmer…".
//   A-12 late answers: a late success and a late failure both open the dialog.
// GUARD (S155 GUARD): passes on the base; its deliberate error is named beside it.
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { screen, within } from '@testing-library/react'
import { fourFridays } from '../../test/blankDaysFixtures'
import { approval, march } from '../../test/skemaMonthFixtures'
import {
  advance, alerts, cell, failed, go, monthTitle, ok, openMarch, press, startServer, type, typeAndSave,
  DROPPED, type FakeServer,
} from '../../test/skemaPageServer'

vi.mock('../../contexts/AuthContext', () => ({
  useAuth: () => ({ user: { employeeId: 'emp001', role: 'Employee' }, role: 'Employee', orgId: 'STY01', agreementCode: 'AC' }),
}))

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

let server: FakeServer
beforeEach(() => { server = startServer(mockFetch) })
afterEach(() => { vi.useRealTimers() })

const DRIFT3 = 'Drift & support dag 3'
const isMarch = (url: string) => url.includes('month=3')
const STALE = 'Måneden kunne ikke læses igen. Den på skærmen kan være gammel.'
const dialog = () => screen.queryByRole('dialog')
const sendButton = () => screen.getByRole('button', { name: 'Godkend måned' })
const blankDays = () => failed(422, fourFridays)

/** The send is refused, and the read of March that follows is held. */
async function sendRefused(reply = blankDays()) {
  server.next.send = [reply]
  server.holdReadsAfterSend(isMarch)
  await press('Godkend måned')
  expect(server.heldOf('month')).toHaveLength(1)
}

describe('S155 GUARD A-10: sending never waits for the re-reads, and still waits for the saves', () => {
  /** Every read made after the page is open hangs or fails. */
  function readsGoWrong(how: 'hang' | 'fail') {
    for (const kind of ['month', 'summary', 'compliance'] as const) {
      if (how === 'hang') server.hold(kind)
      else server.next[kind] = [failed(500), failed(500), failed(500)]
    }
  }

  // M30: the send waits for the round.
  it.each(['hang', 'fail'] as const)('saved hours and re-reads that %s: the month is sent', async (how) => {
    await openMarch()
    readsGoWrong(how)
    await typeAndSave(DRIFT3, '2')
    // The press reads the month itself (PLAN-s157 K3): only the reads after the save go wrong.
    server.release('month')
    server.next.month = []

    await press('Godkend måned')
    await advance(1000)

    expect(server.asked('send')).toBe(1)
    expect(alerts().join(' | ')).not.toMatch(/blev ikke sendt/)
  })

  // M31: a refused save is not looked at when re-reads are out.
  it('a save refused while earlier re-reads are out: nothing is sent', async () => {
    await openMarch()
    readsGoWrong('hang')
    await typeAndSave(DRIFT3, '2')
    server.next.save = [failed(422, { error: 'nope' })]
    server.hold('save')
    type(DRIFT3, '6')
    // The press reads the month itself, also for a refused value (ruling 105 (a)): that read answers.
    server.release('month')

    await press('Godkend måned')
    await server.heldOf('save')[0].answer()
    await advance(1000)

    expect(server.asked('send')).toBe(0)
    expect(alerts().join(' | ')).toMatch(/blev ikke sendt til godkendelse/)
  })

  it('a save that never answers while re-reads are out: nothing is sent', async () => {
    await openMarch()
    readsGoWrong('hang')
    await typeAndSave(DRIFT3, '2')
    server.hold('save')
    type(DRIFT3, '6')

    await press('Godkend måned')
    await advance(16_000)

    expect(server.asked('send')).toBe(0)
  })
})

describe('S155 GUARD A-11: a late March answer leaves April alone', () => {
  // M32: the month is not compared before the dialog opens.
  it('the read after a refused send answers on April: no dialog, April unchanged', async () => {
    await openMarch()
    await sendRefused()
    await go('Næste')

    await server.heldOf('month')[0].answer()
    await advance(1000)

    expect(dialog()).not.toBeInTheDocument()
    expect(monthTitle()).toBe('April 2026')
    expect(cell(DRIFT3).value).toBe('2')
  })

  it('the read after a reopening answers on April: April unchanged', async () => {
    server.march = march({ approval: approval('EMPLOYEE_APPROVED') })
    await openMarch()
    server.hold('month', isMarch)
    await press('Genåbn')
    await go('Næste')

    server.march = march({ approval: approval('DRAFT') })
    await server.heldOf('month')[0].answer()
    await advance(1000)

    expect(monthTitle()).toBe('April 2026')
    expect(cell(DRIFT3).value).toBe('2')
    expect(dialog()).not.toBeInTheDocument()
  })

  it('the read after a row change answers on April: April unchanged', async () => {
    await openMarch()
    server.hold('month', isMarch)
    await press('Administrer projekter')
    await press('Fjern Drift & support')
    await press('Færdig')
    await go('Næste')

    await server.heldOf('month')[0].answer()
    await advance(1000)

    expect(monthTitle()).toBe('April 2026')
    expect(cell(DRIFT3).value).toBe('2')
  })
})

describe('S155 RED A-11: an older answer opens no dialog', () => {
  it('March, April, March again: the first read of March, answered last, opens nothing', async () => {
    await openMarch()
    await sendRefused()
    await go('Næste')
    server.release('month')
    await go('Forrige')
    expect(monthTitle()).toBe('Marts 2026')

    await server.heldOf('month')[0].answer()
    await advance(1000)

    expect(dialog()).not.toBeInTheDocument()
  })
})

describe('S155 RED A-12: a read with no answer in 15 seconds releases the page', () => {
  it.each([
    ['refused for blank days', blankDays, true],
    ['refused because the status moved', () => failed(409), false],
  ])('after a send %s', async (_how, reply, blank) => {
    await openMarch()
    await sendRefused(reply())

    await advance(14_000)
    expect(screen.queryByText(STALE)).not.toBeInTheDocument()
    await advance(2_000)

    expect(sendButton()).toBeEnabled()
    expect(screen.getByText(STALE)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Læs måneden igen' })).toBeInTheDocument()
    // No dialog opens for a retired read, so the refusal is said in words (ruling 25 g).
    if (blank) expect(alerts().join(' | ')).toMatch(/ikke (blevet )?sendt[^|]*dag/i)
  })

  it('"Læs måneden igen" in that message reads the month, and the message goes', async () => {
    await openMarch()
    await sendRefused(failed(409))
    await advance(16_000)
    server.release('month')
    const reads = server.asked('month')

    await press('Læs måneden igen')

    expect(server.asked('month')).toBeGreaterThan(reads)
    expect(screen.queryByText(STALE)).not.toBeInTheDocument()
  })

  it('after a reopening', async () => {
    server.march = march({ approval: approval('EMPLOYEE_APPROVED') })
    await openMarch()
    server.hold('month', isMarch)
    await press('Genåbn')

    await advance(16_000)

    expect(screen.getByRole('button', { name: 'Genåbn' })).toBeEnabled()
    expect(screen.getByText(STALE)).toBeInTheDocument()
  })

  it('after "Læs måneden igen" on a month that was sent', async () => {
    await openMarch()
    server.holdReadsAfterSend(isMarch)
    await press('Godkend måned')
    await advance(16_000)
    await press('Læs måneden igen')
    expect(screen.getByText('Indlæser…')).toBeInTheDocument()

    await advance(16_000)

    expect(screen.queryByText('Indlæser…')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Læs måneden igen' })).toBeInTheDocument()
  })

  it('after a row change', async () => {
    await openMarch()
    server.hold('month', isMarch)
    await press('Administrer projekter')
    await press('Fjern Drift & support')
    await press('Færdig')

    await advance(16_000)

    expect(screen.queryByText('Gemmer…')).not.toBeInTheDocument()
    expect(screen.queryByText('Indlæser…')).not.toBeInTheDocument()
    expect(screen.getByText(STALE)).toBeInTheDocument()
  })

  // M33: the time limit frees the page but does not retire the read. No month is changed here.
  it.each([
    ['success', ok],
    ['failure', () => failed(500)],
    ['network failure', () => DROPPED],
  ])('a late %s after the limit opens no dialog and starts nothing', async (_how, reply) => {
    await openMarch()
    await sendRefused()
    await advance(16_000)
    const reads = server.asked('month')

    const answer = reply()
    await server.heldOf('month')[0].answer(
      answer !== DROPPED && answer.status === 200 ? ok(structuredClone(server.march)) : answer,
    )
    await advance(1000)

    expect(dialog()).not.toBeInTheDocument()
    expect(server.asked('month')).toBe(reads)
    expect(server.asked('send')).toBe(1)
    expect(sendButton()).toBeEnabled()
  })

  it('typing after the release is not overwritten by the late read', async () => {
    await openMarch()
    await sendRefused()
    await advance(16_000)
    expect(sendButton()).toBeEnabled()
    server.hold('save')
    type(DRIFT3, '4')
    await advance(1100)

    await server.heldOf('month')[0].answer()
    await advance(1000)

    expect(cell(DRIFT3).value).toBe('4')
    expect(within(document.body).queryByRole('dialog')).not.toBeInTheDocument()
  })
})
