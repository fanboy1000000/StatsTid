// S155 TASK-15509-T — the corrections after review cycle 1 (ruling 25, points a to j, in
// .claude/plans/s155/rulings/step0b-c2.md). Every request is held or answered by the fake server;
// the clock is simulated.
//
// Red conditions (S155 RED, on d21b1226): each block says what the page does there instead.
// GUARD (S155 GUARD): passes on d21b1226; its deliberate error is named beside it.
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { screen, fireEvent, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { SkemaPage } from '../SkemaPage'
import { CalendarTestProvider, renderWithCalendar } from '../../test/renderWithCalendar'
import { storeTestLogin } from '../../test/login'
import { fourFridays } from '../../test/blankDaysFixtures'
import { march } from '../../test/skemaMonthFixtures'
import {
  advance, alerts, card, cell, failed, go, ok, openMarch, press, startServer, type, typeAndSave,
  type FakeServer, type Kind,
} from '../../test/skemaPageServer'

// Who the auth context names; a test may change it.
const who = vi.hoisted(() => ({ employeeId: 'emp001' }))
vi.mock('../../contexts/AuthContext', () => ({
  useAuth: () => ({ user: { employeeId: who.employeeId, role: 'Employee' }, role: 'Employee', orgId: 'STY01', agreementCode: 'AC' }),
}))

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

let server: FakeServer
beforeEach(() => { who.employeeId = 'emp001'; server = startServer(mockFetch) })
afterEach(() => { vi.useRealTimers() })

const DRIFT3 = 'Drift & support dag 3'
const DRIFT4 = 'Drift & support dag 4'
const VACATION4 = 'Ferie dag 4'
const isMarch = (url: string) => url.includes('month=3')
const COULD_NOT = 'Saldo, fravær og advarsler kunne ikke opdateres. Tallene kan være gamle.'
const sendButton = () => screen.getByRole('button', { name: 'Godkend måned' })
const said = () => alerts().join(' | ')
/** The cells an alert lists under `label`. */
function listed(label: 'Ikke gemt' | 'Sat tilbage' | 'Det drejer sig om') {
  return [...said().matchAll(new RegExp(`${label}: (.*?)(?: og \\d+ mere)?\\.(?= [A-ZÆØÅ]|[^ 0-9]|$| \\|)`, 'g'))]
    .map((m) => m[1]).join('; ')
}

/** A send is refused and the read after it is never answered in time: the month may be old. */
async function staleMonth() {
  server.next.send = [failed(409)]
  server.holdReadsAfterSend(isMarch)
  await press('Godkend måned')
  await advance(16_000)
  server.release('month')
  expect(screen.getByRole('button', { name: 'Læs måneden igen' })).toBeInTheDocument()
}

/** The read after a send fails because the month is changing: "Prøv igen" on an editable month. */
async function monthChanging() {
  server.next.send = [failed(409)]
  // The read after the send fails, not the one before it (PLAN-s157 K3).
  server.beforeSend = () => {
    server.next.month = [failed(409, { error: 'month_changing', message: 'Måneden ændres lige nu.' })]
  }
  await press('Godkend måned')
  await advance(500)
  expect(said()).toMatch(/Måneden ændres lige nu\./)
}

describe('S155 RED a: a button that reads the month again sends what is typed first', () => {
  // Today the read goes at once, replaces the cells, and the waiting save finds nothing to send:
  // no save is made and the cell is empty again.
  it.each([
    ['Læs måneden igen', staleMonth],
    ['Prøv igen', monthChanging],
  ])('hours typed within the second before "%s" are saved and stay', async (button, arrange) => {
    await openMarch()
    await arrange()

    type(DRIFT3, '7,5')
    await press(button)
    await advance(2000)

    expect(server.saves.flatMap((s) => s.entries ?? [])).toEqual([{ date: '2026-03-03', projectCode: 'DRIFT', hours: 7.5 }])
    expect(cell(DRIFT3).value).toBe('7,5')
  })

  it('clock times entered within the second before "Læs måneden igen" are saved', async () => {
    await openMarch()
    await staleMonth()

    fireEvent.click(screen.getByRole('button', { name: 'Registrér arbejdstid 2026-03-03' }))
    const panel = screen.getByRole('dialog')
    fireEvent.change(within(panel).getByLabelText('Fra'), { target: { value: '08:00' } })
    fireEvent.change(within(panel).getByLabelText('Til'), { target: { value: '16:00' } })
    fireEvent.keyDown(panel, { key: 'Escape' })
    await advance(50)
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    await press('Læs måneden igen')
    await advance(2000)

    expect(server.saves.flatMap((s) => s.workTime ?? []))
      .toEqual([{ date: '2026-03-03', intervals: [{ start: '08:00', end: '16:00' }] }])
  })
})

describe('S155 RED b: a save left from an earlier visit is followed by a round', () => {
  // Today the old save's answer reads the cells only: the vacation card keeps "25 dage".
  it('the absence figures follow when it settles', async () => {
    const first = await openMarch()
    server.hold('save')
    await typeAndSave(VACATION4, '7,4')
    first.unmount()
    renderWithCalendar(
      '2026-03-31',
      <MemoryRouter initialEntries={['/tid/registrering?year=2026&month=3']}>
        <SkemaPage />
      </MemoryRouter>,
    )
    await advance(16_000) // the load waits for the old save, then stops waiting
    expect(card('Ferie')).toContain('25 dage')
    server.vacationLeft = 24
    server.warning = 'Advarsel efter gem'

    await server.heldOf('save')[0].answer()
    await advance(2000)

    expect(card('Ferie')).toContain('24 dage')
    expect(card('Ferie')).toContain('7,4 t')
    expect(screen.getByText('Advarsel efter gem')).toBeInTheDocument()
  })
})

describe('S155 RED c: a withdrawal whose read ends last starts the owed round', () => {
  // Times typed over a save that is answered badly, then given up: the day is withdrawn and read
  // back. Today the end of that read starts nothing and no balance or warning is read.
  it('the figures are read after the withdrawal read', async () => {
    await openMarch()
    server.hold('save')
    fireEvent.click(screen.getByRole('button', { name: 'Registrér arbejdstid 2026-03-03' }))
    const panel = screen.getByRole('dialog')
    const until = (value: string) => fireEvent.change(within(panel).getByLabelText('Til'), { target: { value } })
    fireEvent.change(within(panel).getByLabelText('Fra'), { target: { value: '08:00' } })
    until('16:00')
    await advance(1100)
    until('17:00')
    await advance(1100) // waits behind the first save
    until('18:00')
    until('17:00') // the second save's times again, not yet sent
    await server.heldOf('save')[0].answer(failed(500))
    server.hold('month', isMarch)
    await server.heldOf('save')[1].answer(failed(422, { error: 'nope' }))
    await advance(1100) // the day has nothing to send: withdrawn, and read back
    expect(server.heldOf('month')).toHaveLength(1)
    const mark = server.log.length

    await server.heldOf('month')[0].answer()
    server.release('month')
    await advance(2000)

    expect([server.asked('summary', mark), server.asked('compliance', mark)]).toEqual([1, 1])
  })
})

describe('S155 d: a notice for two dropped saves does not call a maybe-stored one "not saved"', () => {
  // Ruling 28 c narrows 25 d: the two cells keep their own answer. RED on 53fae341: the whole notice
  // is "uvist" and names both under "Det drejer sig om". Deliberate error: one `uncertain` flag for
  // the joined message.
  it.each([
    ['the maybe-stored one first', failed(500), failed(422, { error: 'nope' })],
    ['the refused one first', failed(422, { error: 'nope' }), failed(500)],
  ])('%s', async (_order, first, second) => {
    await openMarch()
    server.hold('save')
    await typeAndSave(DRIFT3, '7,5')
    await typeAndSave(DRIFT4, '3')
    await go('Næste')

    await server.heldOf('save')[0].answer(first)
    await server.heldOf('save')[1].answer(second)
    await advance(500)

    const maybe = first.status === 500 ? '3. marts' : '4. marts'
    expect(said()).toMatch(/Det er uvist/)
    expect(said()).not.toContain('Ændringerne er ikke gemt')
    expect(listed('Ikke gemt')).not.toContain(maybe)
    expect(said()).toContain(maybe)
    const definite = maybe === '3. marts' ? '4. marts' : '3. marts'
    expect(listed('Ikke gemt')).toContain(definite)
    expect(listed('Det drejer sig om')).toContain(maybe)
    expect(listed('Det drejer sig om')).not.toContain(definite)
  })
})

const QUOTA = failed(422, { error: 'Quota exceeded', absenceType: 'VACATION', remaining: 0, requested: 1 })
const FULL_DAY = failed(422, {
  error: 'absence_full_day_only', absenceType: 'VACATION', date: '2026-03-04', requiredHours: 7.4,
  message: 'Ferie kan kun registreres som hele dage.',
})
const CAP = failed(422, { error: 'Total absence hours exceed norm day', date: '2026-03-04', totalHours: 9, maxHours: 7.4 })
const PUT_BACK = 'Registreringen blev derfor sat tilbage'
const REFUSALS = [
  ['quota', QUOTA, /overskredet din kvote for Ferie/],
  ['full day', FULL_DAY, /Ferie kan kun registreres som hele dage\./],
  ['day cap', CAP, /\b9\b.*7,4/],
] as const

describe('S155 RED e: every refused save names its cells', () => {
  // Today these three say their rule only: no cell is named, and "sat tilbage" is said whatever the
  // cells show.
  it.each(REFUSALS)('%s: both cells are listed as not saved and as put back', async (_rule, reply, sentence) => {
    await openMarch()
    server.next.save = [reply]
    type(VACATION4, '7,4')
    await typeAndSave(DRIFT3, '7,5')
    await advance(500)

    expect(said()).toMatch(sentence)
    expect(said()).not.toContain(PUT_BACK)
    expect(listed('Ikke gemt')).toContain('Ferie, 4. marts, 7,40')
    expect(listed('Ikke gemt')).toContain('Drift & support, 3. marts, 7,50')
    expect(listed('Sat tilbage')).toContain('Ferie, 4. marts')
    expect(listed('Sat tilbage')).toContain('Drift & support, 3. marts')
  })

  it.each(REFUSALS)('%s: a cell typed again before the answer is not said to be put back', async (_rule, reply, sentence) => {
    await openMarch()
    server.hold('save')
    type(DRIFT3, '7,5')
    await typeAndSave(VACATION4, '3')
    type(VACATION4, '7,4')

    await server.heldOf('save')[0].answer(reply)

    expect(cell(VACATION4).value).toBe('7,4')
    expect(said()).toMatch(sentence)
    expect(said()).not.toContain(PUT_BACK)
    expect(listed('Ikke gemt')).toContain('Ferie, 4. marts, 3,00')
    expect(listed('Sat tilbage')).toContain('Drift & support, 3. marts')
    expect(listed('Sat tilbage')).not.toContain('Ferie')
    server.release('save')
    await advance(2000)
  })
})

describe('S155 RED f: a project that is not active is refused in the server\'s words', () => {
  // Today: "serveren afviste ændringerne".
  it('the sentence names the project', async () => {
    const message = 'Timerne den 03-03-2026 kan ikke gemmes: DRIFT er ikke et aktivt projekt i medarbejderens organisation.'
    await openMarch()
    server.next.save = [failed(422, { error: 'skema_project_unknown', date: '2026-03-03', projectCode: 'DRIFT', message })]

    await typeAndSave(DRIFT3, '7,5')
    await advance(500)

    expect(said()).toContain(message.slice(0, -1))
    expect(listed('Ikke gemt')).toContain('Drift & support, 3. marts, 7,50')
  })
})

describe('S155 RED g: a send refused for blank days that opens no dialog still says so', () => {
  const notSent = () => alerts().find((a) => /ikke (blevet )?sendt/.test(a)) ?? ''

  // Today only "Måneden kunne ikke læses igen" (retired) or nothing (overtaken).
  it.each(['retired', 'overtaken'] as const)('the read was %s', async (how) => {
    await openMarch()
    server.next.send = [failed(422, fourFridays)]
    server.holdReadsAfterSend(isMarch)
    await press('Godkend måned')
    if (how === 'retired') {
      await advance(16_000)
    } else {
      await go('Næste')
      server.release('month')
      await go('Forrige')
      await server.heldOf('month')[0].answer()
    }
    await advance(1000)

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(notSent()).toMatch(/dag/i)
    expect(notSent()).toMatch(/tom|blank|uden|mangler|udfyld|registr/i)
    expect(sendButton()).toBeEnabled()
  })
})

describe('S155 RED h: focus has somewhere to be when the button that was pressed goes', () => {
  // Today it falls to the page body.
  async function pressWithFocus(name: string) {
    const button = screen.getByRole('button', { name })
    button.focus()
    expect(document.activeElement).toBe(button)
    fireEvent.click(button)
    await advance(1000)
    expect(button).not.toBeInTheDocument()
  }
  const namedPlace = () => {
    const at = document.activeElement as HTMLElement
    expect(at).not.toBe(document.body)
    expect(at.textContent || at.getAttribute('aria-label')).toBeTruthy()
  }

  it('after "Læs måneden igen"', async () => {
    await openMarch()
    await staleMonth()
    await pressWithFocus('Læs måneden igen')
    namedPlace()
  })

  it('after "Prøv igen" on the figures', async () => {
    await openMarch()
    server.next.summary = [failed(500)]
    await typeAndSave(DRIFT3, '2')
    await advance(500)
    expect(said()).toContain(COULD_NOT)
    await pressWithFocus('Prøv igen')
    namedPlace()
  })
})

describe('S155 RED i: a save that waits to be sent again does not leave old figures unmarked', () => {
  // Today no round runs and nothing says the figures may be old.
  it('one save stored, the next refused for now: the page says the figures may be old', async () => {
    await openMarch()
    server.hold('save')
    await typeAndSave(VACATION4, '7,4')
    await typeAndSave(DRIFT3, '2')

    await server.heldOf('save')[0].answer()
    await server.heldOf('save')[1].answer(failed(409))
    await advance(2000)

    expect(said()).toContain('Tallene kan være gamle.')
  })
})

describe('S155 RED j: a page that is left starts no read and leaves no timer', () => {
  // Today the waiting load still asks for the month.
  it('a month load that waits for a save: no read after leaving', async () => {
    const page = await openMarch()
    server.hold('save')
    type(DRIFT3, '2')
    await go('Næste')
    const mark = server.log.length

    page.unmount()
    await server.heldOf('save')[0].answer()
    await advance(20_000)

    expect((['month', 'summary', 'compliance'] as Kind[]).map((k) => server.asked(k, mark))).toEqual([0, 0, 0])
  })

  // Today the 15-second limits of the reads stay.
  it('reads of a round still out when the page is left: no timer stays', async () => {
    const page = await openMarch()
    for (const k of ['month', 'summary', 'compliance'] as Kind[]) server.hold(k)
    await typeAndSave(DRIFT3, '2')
    await advance(500)
    expect(server.heldOf('month')).toHaveLength(1)

    page.unmount()
    await advance(0)

    expect(vi.getTimerCount()).toBe(0)
  })

  it('a re-read of the month still out when the page is left: no timer stays', async () => {
    const page = await openMarch()
    server.next.send = [failed(409)]
    server.holdReadsAfterSend(isMarch)
    await press('Godkend måned')
    expect(server.heldOf('month')).toHaveLength(1)

    page.unmount()
    await advance(0)

    expect(vi.getTimerCount()).toBe(0)
  })
})

// ── What 15509 added beside ruling 25 (reports/15509.md): when a refusal's message goes, and which
// cells it calls "Sat tilbage". ──

const DRIFT5 = 'Drift & support dag 5'
const VACATION3 = 'Ferie dag 3'
const MESSAGES = [
  ['a rule alert', QUOTA, /overskredet din kvote for Ferie/],
  ['the save message', failed(422, { error: 'nope' }), /Kunne ikke gemme/],
] as const

/** One save of a vacation day and a day of hours, refused with `reply`. */
async function refuseBoth(reply: ReturnType<typeof failed>) {
  server.next.save = [reply]
  type(VACATION4, '7,4')
  await typeAndSave(DRIFT3, '7,5')
  await advance(500)
  expect(listed('Ikke gemt')).toContain('Drift & support, 3. marts, 7,50')
}

describe('S155 GUARD: a message stays while it names a cell no later save has carried', () => {
  // Deliberate error (15509-X1): the next save that is sent or stored removes it.
  it.each(MESSAGES)('%s stays after another cell is saved, and goes when its cells are', async (_what, reply, sentence) => {
    await openMarch()
    await refuseBoth(reply)

    await typeAndSave(DRIFT5, '1')
    await advance(500)
    expect(said()).toMatch(sentence)
    expect(listed('Ikke gemt')).toContain('Ferie, 4. marts')

    type(VACATION4, '7,4')
    await typeAndSave(DRIFT3, '7,5')
    await advance(500)
    expect(said()).not.toMatch(sentence)
  })
})

describe('S155 RED: a message is never wrong about a cell', () => {
  // Today the message keeps calling a cell "not saved" after a later value of it was stored.
  it.each(MESSAGES)('%s stops naming a cell once that cell is stored on its own', async (_what, reply) => {
    await openMarch()
    await refuseBoth(reply)

    await typeAndSave(DRIFT3, '2')
    await advance(500)

    expect(listed('Ikke gemt')).not.toContain('Drift & support, 3. marts')
    expect(listed('Sat tilbage')).not.toContain('Drift & support, 3. marts')
    expect(listed('Ikke gemt')).toContain('Ferie, 4. marts, 7,40')
  })

  // Today it stays after both cells are stored, one save each.
  it.each(MESSAGES)('%s goes when its cells have been stored one at a time', async (_what, reply, sentence) => {
    await openMarch()
    await refuseBoth(reply)

    await typeAndSave(DRIFT3, '2')
    await typeAndSave(VACATION4, '7,4')
    await advance(500)

    expect(said()).not.toMatch(sentence)
  })

  // Today the newer refusal of the same kind takes the place of the older: 3. marts is named nowhere.
  it.each(MESSAGES)('%s still names the first cell after another cell is refused the same way', async (_what, reply) => {
    await openMarch()
    server.next.save = [reply, reply]
    await typeAndSave(DRIFT3, '7,5')
    await advance(500)

    await typeAndSave(VACATION4, '7,4')
    await advance(500)

    expect(said()).toContain('Ferie, 4. marts')
    expect(said()).toContain('Drift & support, 3. marts')
  })

  // Today, once the month has been left, any save on the same DAY removes the notice.
  it('the message of a month that was left stays when another row of the same day is saved', async () => {
    await openMarch()
    server.next.save = [failed(422, { error: 'nope' })]
    await typeAndSave(DRIFT3, '7,5')
    await advance(500)
    await go('Næste')
    await go('Forrige')
    expect(listed('Ikke gemt')).toContain('Drift & support, 3. marts, 7,50')

    await typeAndSave(VACATION3, '7,4')
    await advance(500)

    expect(server.saves).toHaveLength(2)
    expect(listed('Ikke gemt')).toContain('Drift & support, 3. marts, 7,50')
  })
})

describe('S155 GUARD: "Sat tilbage" is said only of a cell whose stored value shows', () => {
  // Deliberate error (15509-X2): every refused cell that was reverted is listed.
  it('not of a cell with an earlier save of it still unanswered', async () => {
    await openMarch()
    server.hold('save')
    await typeAndSave(DRIFT3, '7')
    await advance(16_000) // the queue stops waiting for it
    server.release('save')
    server.next.save = [failed(422, { error: 'nope' })]

    type(VACATION4, '7,4')
    await typeAndSave(DRIFT3, '8')
    await advance(500)

    expect(listed('Ikke gemt')).toContain('Drift & support, 3. marts, 8,00')
    expect(listed('Sat tilbage')).toContain('Ferie, 4. marts')
    expect(listed('Sat tilbage')).not.toContain('Drift & support')
    await server.heldOf('save')[0].answer()
    await advance(2000)
  })

  it('not of a cell that has to be read again', async () => {
    await openMarch()
    server.hold('month') // the read-backs get no answer
    server.next.save = [failed(500), failed(422, { error: 'nope' })]
    await typeAndSave(DRIFT3, '7')
    await advance(500)

    type(VACATION4, '7,4')
    await typeAndSave(DRIFT3, '8')
    await advance(500)

    expect(listed('Ikke gemt')).toContain('Drift & support, 3. marts, 8,00')
    expect(listed('Sat tilbage')).toContain('Ferie, 4. marts')
    expect(listed('Sat tilbage')).not.toContain('Drift & support')
    await advance(20_000)
  })
})

// ── Ruling 26 (after cycle 2), on da0b1f67. ──

const dismiss = (text: RegExp) => {
  const alert = screen.getAllByRole('alert').find((a) => text.test(a.textContent ?? ''))!
  fireEvent.click(within(alert).getByRole('button', { name: 'Luk besked' }))
}
const figuresRead = (mark: number) => [server.asked('summary', mark), server.asked('compliance', mark)]
/** A save is stored and the round after it fails on the balance. */
async function roundFails() {
  server.next.summary = [failed(500)]
  await typeAndSave(DRIFT3, '2')
  await advance(500)
  expect(said()).toContain(COULD_NOT)
}
const retry = async () => {
  fireEvent.click(screen.getByRole('button', { name: 'Prøv igen' }))
  await advance(500)
}

describe('S155 26a: "Prøv igen" on the figures waits for the saves', () => {
  // RED: today the press reads at once, the line goes and the figures are from before the save.
  it('with a save still out nothing is read and the line stays; the round follows the answer', async () => {
    await openMarch()
    await roundFails()
    server.hold('save')
    await typeAndSave(VACATION4, '7,4')
    const mark = server.log.length

    await retry()

    expect(figuresRead(mark)).toEqual([0, 0])
    expect(said()).toContain(COULD_NOT)
    await server.heldOf('save')[0].answer()
    await advance(2000)
    expect(figuresRead(mark)).toEqual([1, 1])
    expect(said()).not.toContain(COULD_NOT)
  })

  // RED: today a save an earlier visit left out does not hold the round back.
  it('a save an earlier visit left out is waited for too', async () => {
    const first = await openMarch()
    server.hold('save')
    await typeAndSave(VACATION4, '7,4')
    first.unmount()
    renderWithCalendar(
      '2026-03-31',
      <MemoryRouter initialEntries={['/tid/registrering?year=2026&month=3']}>
        <SkemaPage />
      </MemoryRouter>,
    )
    await advance(16_000)
    server.release('save')
    const mark = server.log.length

    server.next.summary = [failed(500)]
    await typeAndSave(DRIFT3, '2')
    await advance(500)
    if (screen.queryByRole('button', { name: 'Prøv igen' })) await retry()

    expect(figuresRead(mark)).toEqual([0, 0])
    await server.heldOf('save')[0].answer()
    await advance(2000)
    expect(figuresRead(mark)).toEqual([1, 1])
  })
})

/** March's refusal, then April and back: the save message has become March's notice. */
async function leftMonth(reply: ReturnType<typeof failed>) {
  await refuseBoth(reply)
  await go('Næste')
  await go('Forrige')
}

describe('S155 RED 26b: the notice of a month lets go of each cell as it is stored', () => {
  // Today a notice goes only when ONE save covers all its days.
  it.each(MESSAGES)('%s, after a change of month', async (_what, reply, sentence) => {
    await openMarch()
    await leftMonth(reply)

    await typeAndSave(DRIFT3, '2')
    await advance(500)
    expect(listed('Ikke gemt')).toContain('Ferie, 4. marts')
    expect(listed('Ikke gemt')).not.toContain('Drift & support')

    await typeAndSave(VACATION4, '7,4')
    await advance(500)
    expect(said()).not.toMatch(sentence)
  })
})

describe('S155 RED 26c: at a change of month a rule alert becomes that month\'s notice', () => {
  // Today it stays as it was, with no month, and April's next refusal of the kind replaces it.
  it('on April it names marts 2026, keeps its cells and can be removed', async () => {
    await openMarch()
    await refuseBoth(QUOTA)

    await go('Næste')

    expect(said()).toMatch(/marts 2026/i)
    expect(listed('Ikke gemt')).toContain('Ferie, 4. marts, 7,40')
    dismiss(/kvote/)
    expect(said()).not.toMatch(/kvote/)
  })

  it('a quota refusal in April stands beside March\'s notice', async () => {
    await openMarch()
    await refuseBoth(QUOTA)
    await go('Næste')
    server.next.save = [QUOTA]

    await typeAndSave(VACATION3, '7,4')
    await advance(500)

    expect(said()).toContain('Drift & support, 3. marts')
    expect(said()).toContain('Ferie, 3. april')
  })
})

describe('S155 26c: at a change of person nothing stays', () => {
  // RED for what the page does not already clear: the next person must not read these.
  it.each([
    ['a rule alert', () => refuseBoth(QUOTA)],
    ['the save message', () => refuseBoth(failed(422, { error: 'nope' }))],
    ['a month notice', () => leftMonth(failed(422, { error: 'nope' }))],
  ])('%s of the person before is gone', async (_what, arrange) => {
    const page = await openMarch()
    await arrange()

    who.employeeId = 'emp002'
    storeTestLogin('emp002')
    page.rerender(
      <CalendarTestProvider today="2026-03-31">
        <MemoryRouter initialEntries={['/tid/registrering?year=2026&month=3']}>
          <SkemaPage />
        </MemoryRouter>
      </CalendarTestProvider>,
    )
    await advance(1000)

    expect(said()).not.toContain('Drift & support, 3. marts')
    expect(said()).not.toContain('Ferie, 4. marts')
  })
})

describe('S155 RED 26d: the read of single cells leaves no timer after leaving', () => {
  // Today its 15-second limit stays.
  it('an earlier visit\'s save is being read back when the page is left', async () => {
    const first = await openMarch()
    server.hold('save')
    await typeAndSave(VACATION4, '7,4')
    first.unmount()
    const second = renderWithCalendar(
      '2026-03-31',
      <MemoryRouter initialEntries={['/tid/registrering?year=2026&month=3']}>
        <SkemaPage />
      </MemoryRouter>,
    )
    await advance(16_000)
    server.hold('month')
    await server.heldOf('save')[0].answer()
    expect(server.heldOf('month').length).toBeGreaterThan(0)

    second.unmount()
    await advance(0)

    expect(vi.getTimerCount()).toBe(0)
  })
})

describe('S155 26e: focus moves only when the button that went had it', () => {
  // RED: today it goes to the title, and the page with it, although the button never had focus.
  it('the line goes by itself with focus nowhere: focus is not moved', async () => {
    await openMarch()
    await roundFails()
    expect(document.activeElement).toBe(document.body)

    await typeAndSave(DRIFT4, '1')
    await advance(500)

    expect(said()).not.toContain(COULD_NOT)
    expect(document.activeElement).toBe(document.body)
  })

  // GUARD. Deliberate error: focus the title whenever the message goes.
  it('the line goes by itself while a grid cell has focus: it stays there', async () => {
    await openMarch()
    await roundFails()
    type(DRIFT4, '1')
    cell(DRIFT5).focus()

    await advance(1600)

    expect(said()).not.toContain(COULD_NOT)
    expect(document.activeElement).toBe(cell(DRIFT5))
  })
})

/** Enters clock times on 3 March: 08:00 to `until`, and lets the save leave. */
async function clockTimes(until: string) {
  if (!screen.queryByRole('dialog')) {
    fireEvent.click(screen.getByRole('button', { name: 'Registrér arbejdstid 2026-03-03' }))
  }
  const panel = screen.getByRole('dialog')
  fireEvent.change(within(panel).getByLabelText('Fra'), { target: { value: '08:00' } })
  fireEvent.change(within(panel).getByLabelText('Til'), { target: { value: until } })
  await advance(1100)
}
const DAY = 'Arbejdstid, 3. marts'

describe('S155 26f: "Sat tilbage" for clock times', () => {
  // GUARD (the control). Deliberate error: never list clock times as put back.
  it('lists a refused day whose stored value is known', async () => {
    await openMarch()
    server.next.save = [failed(422, { error: 'nope' })]

    await clockTimes('16:00')
    await advance(500)

    expect(listed('Sat tilbage')).toContain(DAY)
  })

  // RED: today the day is listed although what is stored for it is not known.
  it('leaves out a day whose stored value is unknown', async () => {
    await openMarch()
    server.hold('month') // the read-back gets no answer
    server.next.save = [failed(500), failed(422, { error: 'nope' })]

    await clockTimes('16:00')
    await clockTimes('17:00')
    await advance(500)

    expect(listed('Ikke gemt')).toContain(`${DAY}, 08:00-17:00`)
    expect(listed('Sat tilbage')).not.toContain(DAY)
    await advance(20_000)
  })
})

// ── Ruling 28 (after cycle 3), on 53fae341. ──

const reopenMarch = () =>
  renderWithCalendar(
    '2026-03-31',
    <MemoryRouter initialEntries={['/tid/registrering?year=2026&month=3']}>
      <SkemaPage />
    </MemoryRouter>,
  )

describe('S155 RED 28a: leaving ends the read of a cell, so a later visit is not held', () => {
  // Today the save that waited for the read never settles, and no round runs for the rest of the
  // session. Deliberate error: on leaving, clear the read's limit without ending the wait.
  it('after leaving during a read-back that never answers, a new save is followed by a round', async () => {
    const first = await openMarch()
    server.hold('save')
    await typeAndSave(DRIFT3, '2')
    await go('Næste')
    await advance(16_000) // April is loaded: March is not on screen when the answer comes
    server.hold('month', isMarch)
    await server.heldOf('save')[0].answer(failed(500))
    expect(server.heldOf('month')).toHaveLength(1)
    first.unmount()
    server.release('save')
    server.release('month')
    reopenMarch()
    await advance(16_000)
    const mark = server.log.length

    await typeAndSave(VACATION4, '7,4')
    await advance(2000)

    expect(figuresRead(mark)).toEqual([1, 1])
  })
})

describe('S155 RED 28b: a round held back by an earlier visit\'s save says the figures may be old', () => {
  // Today nothing says it. Deliberate error: show the line for this page's own waiting saves only.
  it('the line shows while the old save is out, and goes with the round', async () => {
    const first = await openMarch()
    server.hold('save')
    await typeAndSave(VACATION4, '7,4')
    first.unmount()
    reopenMarch()
    await advance(16_000)
    server.release('save')

    await typeAndSave(DRIFT3, '2')
    await advance(500)

    expect(said()).toContain('Tallene kan være gamle.')
    await server.heldOf('save')[0].answer()
    await advance(2000)
    expect(said()).not.toContain('Tallene kan være gamle.')
  })
})

const UVIST = /Det er uvist/
const SERVER_FAULT = /serveren svarede med en fejl/
const TURNED_DOWN = /serveren afviste ændringerne/

/** Two saves of March answered after the month was left, one maybe stored (3 March) and one refused
    (4 March), then March again: one notice of both. */
async function mixedNotice(maybeFirst: boolean) {
  await openMarch()
  server.hold('save')
  await typeAndSave(DRIFT3, '7,5')
  await typeAndSave(DRIFT4, '3')
  await go('Næste')
  const answers = [failed(500), failed(422, { error: 'nope' })]
  if (!maybeFirst) answers.reverse()
  // The save of 3 March is the first out, that of 4 March the second.
  await server.heldOf('save')[0].answer(maybeFirst ? answers[0] : answers[1])
  await server.heldOf('save')[1].answer(maybeFirst ? answers[1] : answers[0])
  server.release('save')
  await go('Forrige')
  expect(said()).toContain('3. marts')
  expect(said()).toContain('4. marts')
}

describe('S155 RED 28c: "uvist" belongs to the cell', () => {
  // Deliberate error: the flag and the reason stay on the message when cells leave it.
  it('the maybe-stored cell is stored: what is left is "not saved", for its own reason', async () => {
    await mixedNotice(true)

    await typeAndSave(DRIFT3, '2')
    await advance(500)

    expect(listed('Ikke gemt')).toContain('Drift & support, 4. marts')
    expect(said()).not.toContain('3. marts')
    expect(said()).not.toMatch(UVIST)
    expect(said()).toMatch(TURNED_DOWN)
    expect(said()).not.toMatch(SERVER_FAULT)
  })

  // Deliberate error: the reason is that of the last answer, also when its cells have gone.
  it('the refused cell is stored: what is left is still "uvist", for its own reason', async () => {
    await mixedNotice(true)

    await typeAndSave(DRIFT4, '2')
    await advance(500)

    expect(listed('Det drejer sig om')).toContain('Drift & support, 3. marts')
    expect(said()).not.toContain('4. marts')
    expect(said()).toMatch(UVIST)
    expect(listed('Ikke gemt')).toBe('')
    expect(said()).toMatch(SERVER_FAULT)
    expect(said()).not.toMatch(TURNED_DOWN)
  })

  // The same in the message on screen: a refusal, then a save that gets a server fault.
  it('on screen, a refused cell stays "not saved" beside an uncertain one', async () => {
    await openMarch()
    server.next.save = [failed(422, { error: 'nope' }), failed(500)]
    await typeAndSave(VACATION4, '7,4')
    await advance(500)

    await typeAndSave(DRIFT3, '7,5')
    await advance(500)

    expect(listed('Ikke gemt')).toContain('Ferie, 4. marts, 7,40')
    expect(listed('Ikke gemt')).not.toContain('Drift')
    expect(listed('Det drejer sig om')).toContain('Drift & support, 3. marts')
    expect(listed('Det drejer sig om')).not.toContain('Ferie')
  })
})

describe('S155 RED 28d: a rule refusal of another month does not drop the one on screen', () => {
  // Today March's late refusal takes April's alert away. Deliberate error: keep only the later one
  // when the months differ.
  it('April\'s refusal and March\'s late one are both told', async () => {
    await openMarch()
    server.hold('save')
    await typeAndSave(VACATION4, '7,4') // never answered in time
    await advance(16_000)
    await go('Næste')
    await advance(16_000)
    server.release('save')
    server.next.save = [QUOTA]
    await typeAndSave(VACATION3, '7,4')
    await advance(500)
    expect(said()).toContain('Ferie, 3. april')

    await server.heldOf('save')[0].answer(QUOTA)
    await advance(2000)

    expect(said()).toContain('Ferie, 3. april')
    expect(said()).toContain('Ferie, 4. marts')
  })
})

// Ruling 29: the other half of "a page left before the other month loaded still sends the month it
// holds" (SkemaPage.clockReads.test.tsx).
describe('S155 29: a sending that waits for a read that never answers', () => {
  // Deliberate error: the read is kept without a limit once the page is left.
  it('nothing is sent, and after 15 seconds a later visit\'s save starts its round', async () => {
    const first = await openMarch()
    server.next.save = [failed(500), failed(422, { error: 'nope' })]
    await typeAndSave(DRIFT3, '2') // may or may not be stored
    server.hold('month')
    await press('Godkend måned') // sends it again; refused, so the cell is read back
    expect(server.heldOf('month')).toHaveLength(1)

    first.unmount()
    server.release('month')
    await advance(16_000)
    expect(server.asked('send')).toBe(0)
    reopenMarch()
    await advance(16_000) // loaded, also if the old save were still waited for
    const mark = server.log.length
    await typeAndSave(VACATION4, '7,4')
    await advance(2000)

    expect(figuresRead(mark)).toEqual([1, 1])
  })
})

// Ruling 30: a value that may have been stored stays "uvist" when it is sent again and refused.
const DRIFT_ON_3 = 'Drift & support, 3. marts'
/** The hours sent for 3 March, save by save. */
const sent3 = () => server.saves.flatMap((s) => s.entries ?? []).filter((e) => e.date === '2026-03-03').map((e) => e.hours)
/** Sends what a failed save left waiting. */
async function sendAgain() {
  await press('Godkend måned')
  await advance(1000)
}

describe('S155 30: the same value again does not settle what may be stored', () => {
  // RED on 4a7d2cc7: "Ikke gemt" is said. Deliberate error: the newer word on a cell replaces the
  // earlier one, its doubt included.
  it('500 then 503: the message on screen stays "uvist"', async () => {
    await openMarch()
    server.next.save = [failed(500), failed(503)]
    await typeAndSave(DRIFT3, '7,5')
    await advance(500)

    await sendAgain()

    expect(sent3()).toEqual([7.5, 7.5])
    expect(listed('Det drejer sig om')).toContain(DRIFT_ON_3)
    expect(listed('Ikke gemt')).not.toContain(DRIFT_ON_3)
  })

  // RED. Deliberate error: the same, in the notice of a month.
  it('500 then 422 after a change of month: the notice stays "uvist", with the newest reason', async () => {
    await openMarch()
    server.next.save = [failed(500), failed(422, { error: 'nope' })]
    await typeAndSave(DRIFT3, '7,5')
    await advance(500)

    await go('Næste') // sends it again
    await advance(1000)

    expect(sent3()).toEqual([7.5, 7.5])
    expect(listed('Det drejer sig om')).toContain(DRIFT_ON_3)
    expect(listed('Ikke gemt')).not.toContain(DRIFT_ON_3)
    expect(said()).toMatch(TURNED_DOWN)
  })

  // GUARD. Deliberate error: the doubt is kept by cell, whatever the value.
  it('500, then another value refused: "Ikke gemt" is said of the new one', async () => {
    await openMarch()
    server.next.save = [failed(500), failed(422, { error: 'nope' })]
    await typeAndSave(DRIFT3, '7,5')
    await advance(500)

    await typeAndSave(DRIFT3, '8')
    await advance(500)

    expect(sent3()).toEqual([7.5, 8])
    expect(listed('Ikke gemt')).toContain(`${DRIFT_ON_3}, 8,00`)
    expect(listed('Det drejer sig om')).not.toContain(DRIFT_ON_3)
  })

  // GUARD. Deliberate error: a stored save does not let go of a cell that is "uvist".
  it('500, 503, then stored: the message goes', async () => {
    await openMarch()
    server.next.save = [failed(500), failed(503)]
    await typeAndSave(DRIFT3, '7,5')
    await advance(500)
    await sendAgain()
    expect(said()).toContain(DRIFT_ON_3)

    await sendAgain()

    expect(sent3()).toEqual([7.5, 7.5, 7.5])
    expect(said()).not.toContain('Kunne ikke gemme')
  })
})

// Ruling 31 a: "Prøv igen" waits for its read no longer than the other buttons do.
const CHANGING = () => failed(409, { error: 'month_changing', message: 'Måneden ændres lige nu.' })
/** What the page says when a read got no answer in time. */
const NO_ANSWER = /kunne ikke læses igen|kunne ikke indlæse|svarede ikke/i
const readAgain = () => screen.queryByRole('button', { name: /^(Prøv igen|Læs måneden igen)$/ })

describe('S155 RED 31a: "Prøv igen" with no answer releases the page after 15 seconds', () => {
  // Today the page stays "Indlæser…" and locked. Deliberate error: that button reads without a limit.
  it('after a refused send whose read found the month changing', async () => {
    await openMarch()
    await monthChanging()
    server.hold('month')
    await press('Prøv igen')

    await advance(16_000)

    expect(screen.queryByText('Indlæser…')).not.toBeInTheDocument()
    expect(said()).toMatch(NO_ANSWER)
    expect(readAgain()).toBeInTheDocument()
    server.release('month')
    const saves = server.saves.length
    await typeAndSave(DRIFT3, '4')
    expect(server.saves).toHaveLength(saves + 1)
  })

  // Today the spinner stays. The same deliberate error.
  it('after a first load that failed: no endless spinner, and the button is offered again', async () => {
    server.next.month = [CHANGING()]
    vi.useFakeTimers()
    reopenMarch()
    await advance(1000)
    server.hold('month')
    await press('Prøv igen')

    await advance(16_000)

    expect(screen.queryByText('Indlæser skema...')).not.toBeInTheDocument()
    expect(said()).toMatch(NO_ANSWER)
    expect(readAgain()).toBeInTheDocument()
    server.release('month')
    fireEvent.click(readAgain()!)
    await advance(1000)
    expect(cell(DRIFT3)).toBeInTheDocument()
  })
})

// Sprint review, cycle 2: the page's own one retry, after a load that answered another month, is
// bounded like the button's read.
describe('S155 RED 31a: the retry after another month was answered has the same limit', () => {
  // Today the page stays "Indlæser…". Deliberate error: the backstop reads without the limit.
  it('month changing, "Prøv igen" answers April, the retry gets no answer: the page is released', async () => {
    server.next.month = [CHANGING()]
    vi.useFakeTimers()
    reopenMarch()
    await advance(1000)
    server.next.month = [ok({ ...march(), month: 4 })]
    let asked = 0
    server.hold('month', () => ++asked > 1) // the button's read answers, the retry does not
    await press('Prøv igen')
    expect(server.heldOf('month')).toHaveLength(1)

    await advance(16_000)

    expect(screen.queryByText('Indlæser…')).not.toBeInTheDocument()
    expect(screen.queryByText('Indlæser skema...')).not.toBeInTheDocument()
    expect(said()).toMatch(NO_ANSWER)
    expect(readAgain()).toBeInTheDocument()
    server.release('month')
    fireEvent.click(readAgain()!)
    await advance(1000)
    const saves = server.saves.length
    await typeAndSave(DRIFT3, '4')
    expect(server.saves).toHaveLength(saves + 1)
  })
})

// Sprint review, cycle 2: the doubt is the cell's, also when its earlier message has been dismissed
// before the same value is refused.
describe('S155 RED 30: a dismissed message does not settle what may be stored', () => {
  // Today the notice says "Ændringerne er ikke gemt". Deliberate error: the notice takes "uncertain"
  // from the message alone, not from its cells.
  it('500, dismissed, then refused for quota after a change of month: the notice is "uvist"', async () => {
    const FERIE_3 = 'Ferie, 3. marts'
    await openMarch()
    server.next.save = [failed(500), QUOTA]
    await typeAndSave(VACATION3, '7,4')
    await advance(500)
    // The server did store it, though it answered 500.
    server.march = {
      ...server.march,
      absences: [{ date: '2026-03-03', absenceType: 'VACATION', hours: 7.4, feriedage: 1, creditedHours: 7.4 }],
    }
    const alert = screen.getAllByRole('alert').find((a) => /Kunne ikke gemme/.test(a.textContent ?? ''))!
    fireEvent.click(within(alert).getByRole('button', { name: 'Luk besked' }))
    expect(said()).not.toContain(FERIE_3)

    await go('Næste') // sends it again
    await advance(1000)
    await go('Forrige')
    await advance(1000)

    expect(server.saves.flatMap((s) => s.absences ?? []).map((a) => [a.date, a.hours]))
      .toEqual([['2026-03-03', 7.4], ['2026-03-03', 7.4]])
    expect(said()).toContain(FERIE_3)
    expect(said()).not.toContain('Ændringerne er ikke gemt')
    expect(listed('Ikke gemt')).not.toContain(FERIE_3)
    expect(said()).toMatch(UVIST)
    expect(listed('Det drejer sig om')).toContain(FERIE_3)
  })
})
