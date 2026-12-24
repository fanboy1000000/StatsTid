// S157 TASK-15705-T — "Godkend måned" reads the month again and compares before it sends (PLAN-s157
// contract K3; REF criteria 17 to 20a and 23; rulings 36, 39 to 41, 45 to 50, 57 and 67).
//
// Numbers (ruling 9). A vacation day is 7.4 hours, and the fake server stores hours / 7.4 rounded to
// four decimals: 7.4 -> 1; 3.7 -> 0.5; 7 -> 0.945945… -> 0.9459; 6 -> 0.810810… -> 0.8108.
// "Somebody else" sets the days directly, as an administrator's change does.
//
// Ruling 105 adds to K3 and wins where they differ.
// A GUARD row names the deliberate error that must turn it red.
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { fireEvent, screen, within } from '@testing-library/react'
import { fourFridays } from '../../test/blankDaysFixtures'
import { storeTestLogin } from '../../test/login'
import { approval, march, marchDate } from '../../test/skemaMonthFixtures'
import {
  advance, alerts, cell, failed, go, ok, openMarch, press, startServer, type, typeAndSave,
  DROPPED, type FakeServer,
} from '../../test/skemaPageServer'
import type { SkemaMonthData } from '../../types'

vi.mock('../../contexts/AuthContext', () => ({
  useAuth: () => ({ user: { employeeId: 'emp001', role: 'Employee' }, role: 'Employee', orgId: 'STY01', agreementCode: 'AC' }),
}))

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

const DAYS_OF: Record<number, number> = { 7.4: 1, 3.7: 0.5, 7: 0.9459, 6: 0.8108 }

const DRIFT3 = 'Drift & support dag 3'
const UDV3 = 'Udvikling dag 3'
const FERIE10 = 'Ferie dag 10'
const D5 = marchDate(5)
const D10 = marchDate(10)

const DRIFT = { projectId: 'p-drift', projectCode: 'DRIFT', projectName: 'Drift & support', sortOrder: 0 }
const UDV = { projectId: 'p-udv', projectCode: 'UDV', projectName: 'Udvikling', sortOrder: 1 }
const FERIE = { type: 'VACATION', label: 'Ferie', fullDayOnly: false }
const OMSORG = { type: 'CARE_DAY', label: 'Omsorgsdag', fullDayOnly: false }

const absence = (date: string, hours: number, feriedage: number | null, absenceType = 'VACATION') =>
  ({ date, absenceType, hours, feriedage, creditedHours: hours })

/** March: 8 hours on DRIFT the 3rd, 7.4 hours of vacation (1 day) the 10th, 08:00-16:00 the 5th. */
function base(over: Partial<SkemaMonthData> = {}): SkemaMonthData {
  return {
    ...march(),
    projects: [DRIFT, UDV],
    absenceTypes: [FERIE, OMSORG],
    rowPreferences: {
      configured: true,
      projects: [DRIFT, UDV],
      absenceTypes: [{ ...FERIE, sortOrder: 0 }, { ...OMSORG, sortOrder: 1 }],
    },
    catalogs: { projects: [DRIFT, UDV], absenceTypes: [FERIE, OMSORG] },
    entries: [{ date: marchDate(3), projectCode: 'DRIFT', hours: 8 }],
    absences: [absence(D10, 7.4, 1)],
    workTime: [{ date: D5, intervals: [{ start: '08:00', end: '16:00', invalid: false }] }],
    ...over,
  }
}

let server: FakeServer
beforeEach(() => {
  server = startServer(mockFetch)
  server.march = base()
  server.vacationDays = (hours) => DAYS_OF[hours] ?? 1
})
afterEach(() => { vi.useRealTimers() })

// ── What the page says ──

const text = () => (document.body.textContent ?? '').replace(/\s+/g, ' ')
/** The vacation-day lines on the page. */
const lines = () => text().match(/Feriedage for \d\d-\d\d-\d{4} er ændret fra \d+(,\d+)? til \d+(,\d+)?/g) ?? []
const line = (from: string, to: string, date = '10-03-2026') => `Feriedage for ${date} er ændret fra ${from} til ${to}`
const STOPPED = 'Måneden blev ikke sendt til godkendelse: '
const AGAIN = 'Se efter, og tryk »Godkend måned« igen.'
const UNREADABLE = 'Måneden blev ikke sendt til godkendelse: måneden kunne ikke læses igen. Prøv igen.'
const CHANGED_409 = 'Måneden blev ikke sendt, fordi der er ændret i den, siden siden læste den. Se timerne igennem, og tryk »Godkend måned« igen.'
/** The page's stop, if it says one. */
const stop = () => [...document.querySelectorAll('[role="alert"]')]
  .map((e) => (e.textContent ?? '').replace(/\s+/g, ' '))
  .find((t) => t.includes(STOPPED.trim())) ?? ''

// ── What a person does ──

async function send() {
  await press('Godkend måned')
  await advance(1000)
}
/** Loads the month again without sending: a row moved in "Administrer projekter". */
async function reload() {
  await press('Administrer projekter')
  await press('Flyt Drift & support ned')
  await press('Færdig')
  await advance(1000)
}
/** Types a day's clock times in the day panel and closes it; the save leaves a second later. */
async function typeTimes(date: string, from: string, to: string) {
  await press(`Registrér arbejdstid ${date}`)
  const panel = screen.getByRole('dialog')
  fireEvent.change(within(panel).getByLabelText('Fra'), { target: { value: from } })
  fireEvent.change(within(panel).getByLabelText('Til'), { target: { value: to } })
  await press('Luk')
}
async function typeTimesAndSave(date: string, from: string, to: string) {
  await typeTimes(date, from, to)
  await advance(1100)
}
/** Nothing was sent, and the page says why. */
function expectStopped(...parts: string[]) {
  expect(server.sends).toHaveLength(0)
  expect(stop()).toContain(STOPPED)
  expect(stop()).toContain(AGAIN)
  for (const part of parts) expect(stop()).toContain(part)
}
/** The status sentence is all the page says, nothing was sent, and there is no button to press. */
function expectStatusAlone(said: string) {
  expect(server.sends).toHaveLength(0)
  expect(alerts().map((t) => t.trim().replace(/\.$/, ''))).toContain(said)
  expect(text()).not.toContain('blev ikke sendt')
  expect(text()).not.toContain('tryk »Godkend måned« igen')
  expect(screen.queryByRole('button', { name: 'Godkend måned' })).toBeNull()
}
/** The month was sent, once, with the token of what is stored. */
function expectSent() {
  expect(server.sends).toHaveLength(1)
  expect(server.sends[0].body?.monthToken).toBe(server.token())
}
/** Sent once, on the base too (GUARD rows: no word about the token). */
function expectSentOnce() {
  expect(server.sends).toHaveLength(1)
  expect(stop()).toBe('')
}

describe('S157 RED criterion 17: hours sent are hours shown', () => {
  // The register's case: 8 stored; 7 typed and lost; 6 typed and stored; the lost 7 lands.
  it('the lost save lands before the press: named, nothing sent, and the second press sends', async () => {
    await openMarch()
    server.next.save = [DROPPED]
    await typeAndSave(DRIFT3, '7')
    await typeAndSave(DRIFT3, '6')
    server.otherSetsEntry(marchDate(3), 'DRIFT', 7)

    await send()
    expectStopped('Drift & support 3. marts')
    expect(cell(DRIFT3).value).toBe('7')

    await send()
    expectSent()
  })

  // Walk: "A lost save of 7 on a project cell. Read back as 8, then the 7 lands". The 8 is typed
  // while the 7 is out, so the 7 is not sent again and the cell is read back.
  it('a lost 7, the cell read back as 8, then the 7 lands: stop, named, then sent', async () => {
    await openMarch()
    server.hold('save')
    await typeAndSave(DRIFT3, '7')
    type(DRIFT3, '8')
    server.release('save')
    await server.heldOf('save')[0].answer(DROPPED)
    await advance(1100)
    expect(cell(DRIFT3).value).toBe('8')
    server.otherSetsEntry(marchDate(3), 'DRIFT', 7) // the lost save lands

    await send()
    expectStopped('Drift & support 3. marts')
    expect(cell(DRIFT3).value).toBe('7')

    await send()
    expectSent()
  })

  it('on a vacation cell: the cell and its days are named, and the second press sends without a new line', async () => {
    await openMarch()
    server.hold('save')
    await typeAndSave(FERIE10, '3,7')
    type(FERIE10, '7,4')
    server.release('save')
    await server.heldOf('save')[0].answer(DROPPED)
    await advance(1100)
    expect(cell(FERIE10).value).toBe('7,4')
    server.otherSetsAbsence(D10, 3.7, 0.5) // the lost 3.7 lands

    await send()
    expectStopped('Ferie 10. marts', 'feriedage (se linjerne)')
    expect(lines()).toEqual([line('1', '0,5')])
    expect(cell(FERIE10).value).toBe('3,7')

    await send()
    expectSent()
    expect(lines()).toEqual([])
  })
})

describe('S157 criterion 17a: a change the cells do not show', () => {
  it('RED 1 day became 2 under the same hours: nothing sent, named; the next press sends', async () => {
    await openMarch()
    server.otherSetsAbsence(D10, 7.4, 2)

    await send()
    expectStopped('feriedage (se linjerne)')
    expect(lines()).toEqual([line('1', '2')])

    await send()
    expectSent()
    expect(lines()).toEqual([]) // the line goes when the month is sent
  })

  // M14: the vacation cards' read after a save is not what the page compares with.
  it('RED the same when the vacation cards were read again in between', async () => {
    await openMarch()
    server.otherSetsAbsence(D10, 7.4, 2)
    const mark = server.log.length
    await typeAndSave(UDV3, '1')
    await advance(1000)
    expect(server.asked('month', mark)).toBeGreaterThan(0)

    await send()
    expectStopped()
    expect(lines()).toEqual([line('1', '2')])
  })

  it('RED another type with a quota is named by its label', async () => {
    server.march = base({ absences: [absence(D10, 7.4, 1, 'CARE_DAY')] })
    await openMarch()
    server.otherSetsAbsence(D10, 7.4, 2, 'CARE_DAY')

    await send()
    expect(server.sends).toHaveLength(0)
    expect(text()).toContain('Omsorgsdag for 10-03-2026 er ændret fra 1 til 2 dage')
  })

  // M11: compared to four decimals, not two.
  it('RED hours changed in the third decimal stop the press', async () => {
    await openMarch()
    server.otherSetsEntry(marchDate(3), 'DRIFT', 8.001)

    await send()
    expectStopped('Drift & support 3. marts')
  })
})

describe('S157 criterion 17b: the month moved while the page was open', () => {
  // M17 and M13c.
  it('RED sent and rejected meanwhile: "Måneden er afvist"; the next press sends the rejected month', async () => {
    await openMarch()
    server.otherSetsApproval({ ...approval('REJECTED'), rejectionReason: 'Ret den 3.' })

    await send()
    expectStopped('Måneden er afvist')

    await send()
    expectSent()
    expect(server.sends[0].url).toContain('/api/approval/per-1/employee-approve')
  })

  // Ruling 105 (c): the button is gone, so the status is said alone.
  it.each([
    ['EMPLOYEE_APPROVED', 'Måneden er allerede sendt'],
    ['APPROVED', 'Måneden er godkendt'],
  ] as const)('the month became %s: "%s" alone, nothing sent', async (status, said) => {
    await openMarch()
    server.otherSetsApproval(approval(status))

    await send()
    expectStatusAlone(said)
  })

  // Ruling 106 (c): what else differs is named after the status.
  it('a sent month with a changed cell: the status, then "Det drejer sig om:" with the cell', async () => {
    await openMarch()
    server.otherSetsApproval(approval('EMPLOYEE_APPROVED'))
    server.otherSetsEntry(marchDate(3), 'DRIFT', 7)

    await send()
    expectStatusAlone('Måneden er allerede sendt. Det drejer sig om: Drift & support 3. marts')
  })

  it('RED the same status with a new version: "Måneden er ændret imens"; the next press sends', async () => {
    server.march = base({ approval: approval('DRAFT') })
    await openMarch()
    server.otherSetsApproval({ ...approval('DRAFT'), version: 5 })

    await send()
    expectStopped('Måneden er ændret imens')

    await send()
    expectSent()
  })

  // Ruling 87 (b).
  it('RED two differences are joined with ", "', async () => {
    await openMarch()
    server.otherSetsEntry(marchDate(3), 'DRIFT', 7)
    server.otherSetsTimes(D5, '08:00', '15:00')

    await send()
    expectStopped()
    const named = stop().slice(stop().indexOf(STOPPED) + STOPPED.length, stop().indexOf(`. ${AGAIN}`))
    expect(named.split(', ').sort()).toEqual(['Arbejdstiden for 05-03-2026 er ændret', 'Drift & support 3. marts'])
  })

  // Ruling 87 (c). A sent month offers no button unless its status is SUBMITTED, which is the one
  // way to press while a sent status is the known one.
  it('RED a sent month that is a draft again: "Måneden er genåbnet"; the next press sends', async () => {
    server.march = base({ approval: approval('SUBMITTED') })
    await openMarch()
    server.otherSetsApproval({ ...approval('DRAFT'), version: 4 })

    await send()
    expectStopped('Måneden er genåbnet')

    await send()
    expectSent()
  })

  it('RED clock times changed by HR: named, shown; the next press sends', async () => {
    await openMarch()
    server.otherSetsTimes(D5, '08:00', '15:00')

    await send()
    expectStopped('Arbejdstiden for 05-03-2026 er ændret')

    await send()
    expectSent()
  })
})

describe('S157 criterion 17c: the person\'s own save is not somebody else\'s change', () => {
  // GUARD. Mutation: a save's answer is not taken in (every own absence then stops the press).
  it('GUARD a new vacation day, pressed at once: sent at the first press', async () => {
    await openMarch()
    type('Ferie dag 11', '7,4')

    await send()
    expectSentOnce()
    expect(lines()).toEqual([])
  })

  it('GUARD working time on a day with a vacation row, pressed at once: sent at the first press', async () => {
    await openMarch()
    await typeTimes(D10, '08:00', '10:00')

    await send()
    expectSentOnce()
    expect(lines()).toEqual([])
  })

  it('RED working time that changed the row\'s vacation days: the line, that press stops, the next sends', async () => {
    await openMarch()
    server.afterStore = (body) => { if (body.workTime?.length) server.otherSetsAbsence(D10, 7.4, 2) }
    await typeTimes(D10, '08:00', '10:00')

    await send()
    expectStopped()
    expect(lines()).toEqual([line('1', '2')])

    server.afterStore = undefined
    await send()
    expectSent()
  })

  // Walk: "The person changes the absence to 3.7 hours". GUARD. Mutation: the save's own days are
  // named (Table A row 2 dropped).
  it('GUARD the person changes the absence to 3.7 hours: no line, sent at the first press', async () => {
    await openMarch()
    await typeAndSave(FERIE10, '3,7')
    expect(lines()).toEqual([])

    await send()
    expectSentOnce()
    expect(lines()).toEqual([])
  })

  // Ruling 67. GUARD. Mutation: as above.
  it('GUARD the person\'s own entry over somebody else\'s unseen change: its days are taken without a line', async () => {
    await openMarch()
    server.otherSetsAbsence(D10, 7.4, 2)
    await typeAndSave(FERIE10, '3,7')

    await send()
    expectSentOnce()
    expect(lines()).toEqual([])
  })
})

describe('S157 RED criterion 17d: the person\'s own save does not carry somebody else\'s change past them', () => {
  // Row 1. M12: the answer moves the last known month without naming.
  it('working time saved on the day, the line read, then sent at the first press', async () => {
    await openMarch()
    server.otherSetsAbsence(D10, 7.4, 2)
    await typeTimesAndSave(D10, '08:00', '10:00')
    expect(lines()).toEqual([line('1', '2')])
    expect(server.sends).toHaveLength(0)

    await send()
    expectSent()
    expect(lines()).toEqual([])
  })

  // Row 2. M13: a line that appears during the press does not stop it.
  it('typed and pressed at once: the line appears, nothing is sent, the second press sends', async () => {
    await openMarch()
    server.otherSetsAbsence(D10, 7.4, 2)
    await typeTimes(D10, '08:00', '10:00')

    await send()
    expectStopped('feriedage (se linjerne)')
    expect(lines()).toEqual([line('1', '2')])

    await send()
    expectSent()
  })

  // Row 3. The save's answer is lost and the page reads the day back: a later save of the day is
  // refused, so neither is sent again.
  it('the answer lost and the day read back: the line before the press, sent at the first press', async () => {
    await openMarch()
    server.otherSetsAbsence(D10, 7.4, 2)
    server.hold('save')
    await typeTimesAndSave(D10, '08:00', '10:00')
    server.heldOf('save')[0].commit()
    await typeTimes(D10, '08:00', '11:00')
    server.release('save')
    server.next.save = [failed(422, { error: 'nope' })]
    await server.heldOf('save')[0].answer(DROPPED)
    await advance(2000)
    expect(lines()).toEqual([line('1', '2')])

    await send()
    expectSent()
  })

  // Walk: "Working time saved, the answer lost … During [the press]: stop". The lost save is sent
  // again by the press, and its answer names the change.
  it('the answer lost and sent again by the press: the line appears during it and stops it', async () => {
    await openMarch()
    server.otherSetsAbsence(D10, 7.4, 2)
    server.next.save = [DROPPED]
    await typeTimesAndSave(D10, '08:00', '10:00')
    server.otherSetsTimes(D10, '08:00', '10:00') // the lost save had been stored

    await send()
    expectStopped()
    expect(lines()).toEqual([line('1', '2')])

    await send()
    expectSent()
  })

  // Row 4. M15: a later load sets everything in silence.
  it('the month loaded again by a change of preferences: named, sent at the first press', async () => {
    await openMarch()
    server.otherSetsAbsence(D10, 7.4, 2)
    await reload()
    expect(lines()).toEqual([line('1', '2')])
    await typeTimesAndSave(D10, '08:00', '10:00')

    await send()
    expectSent()
  })

  // Row 5 (ruling 46). M13b: a later load names only rows whose hours are unchanged.
  it('8 hours and 2 days elsewhere, loaded, working time saved: "1 til 2" was there before the press', async () => {
    await openMarch()
    server.otherSetsAbsence(D10, 8, 2)
    await reload()
    expect(lines()).toEqual([line('1', '2')])
    expect(cell(FERIE10).value).toBe('8')
    server.vacationDays = () => 2
    await typeTimesAndSave(D10, '08:00', '10:00')
    expect(lines()).toEqual([line('1', '2')])

    await send()
    expectSent()
  })
})

describe('S157 RED "to name": one line per date and type, until sent, closed or another month', () => {
  it('"fra" stays the first value, "til" is the newest, and back to the first the line goes', async () => {
    await openMarch()
    server.otherSetsAbsence(D10, 7.4, 2)
    await reload()
    server.otherSetsAbsence(D10, 7.4, 3)
    await reload()
    expect(lines()).toEqual([line('1', '3')])

    server.otherSetsAbsence(D10, 7.4, 1)
    await reload()
    expect(lines()).toEqual([])
  })

  it('a change of month removes it', async () => {
    await openMarch()
    server.otherSetsAbsence(D10, 7.4, 2)
    await reload()
    expect(lines()).toEqual([line('1', '2')])

    await go('Næste')
    await advance(1000)
    await go('Forrige')
    await advance(1000)
    expect(lines()).toEqual([])
  })

  it('the person can close it', async () => {
    await openMarch()
    server.otherSetsAbsence(D10, 7.4, 2)
    await reload()
    // The line's own "Luk besked": the nearest one around its words, whatever element holds them.
    let item: HTMLElement | null = [...document.querySelectorAll<HTMLElement>('body *')]
      .filter((e) => e.textContent?.includes('Feriedage for'))
      .find((e) => ![...e.children].some((child) => child.textContent?.includes('Feriedage for'))) ?? null
    while (item && !within(item).queryByRole('button', { name: 'Luk besked' })) item = item.parentElement
    expect(item).not.toBeNull()

    fireEvent.click(within(item!).getByRole('button', { name: 'Luk besked' }))
    expect(lines()).toEqual([])
  })
})

describe('S157 criterion 18: the server\'s own check', () => {
  it('RED the 7 lands after the page\'s read: 409 in words, the 7 shown, and the next press sends', async () => {
    await openMarch()
    server.beforeSend = () => {
      server.beforeSend = undefined
      server.otherSetsEntry(marchDate(3), 'DRIFT', 7)
    }

    await send()
    expect(server.sends).toHaveLength(1) // refused by the server
    expect(text()).toContain(CHANGED_409)
    expect(text()).toContain('Drift & support 3. marts')
    expect(text()).not.toContain('svarede')
    expect(cell(DRIFT3).value).toBe('7')

    await send()
    expect(server.sends).toHaveLength(2)
    expect(server.sends[1].body?.monthToken).toBe(server.token())
  })

  it('RED vacation days changed after the read: the load after the 409 names them', async () => {
    await openMarch()
    server.beforeSend = () => {
      server.beforeSend = undefined
      server.otherSetsAbsence(D10, 7.4, 2)
    }

    await send()
    expect(text()).toContain(CHANGED_409)
    expect(lines()).toEqual([line('1', '2')])
  })

  it.each([
    ['fails', () => { server.next.month = [failed(500), failed(500)] }],
    ['is not answered', () => { server.hold('month') }],
  ])('RED the read before the send %s: nothing is sent, and the page says so', async (_, broken) => {
    await openMarch()
    broken()

    await send()
    await advance(20_000)

    expect(server.sends).toHaveLength(0)
    expect(text()).toContain(UNREADABLE)
  })
})

describe('S157 criterion 19: saves answered in reverse', () => {
  /** Types 7 then 6 into a cell; both saves are held. */
  async function twoSaves(label: string) {
    await openMarch()
    server.hold('save')
    await typeAndSave(label, '7')
    type(label, '6')
    await advance(16_000) // the second save leaves when the wait for the first has passed
    expect(server.heldOf('save')).toHaveLength(2)
    return server.heldOf('save')
  }
  /** The answers arrive: the later save's first. */
  async function answerReversed([first, second]: ReturnType<FakeServer['heldOf']>) {
    await second.answer()
    await first.answer()
    await advance(2000)
  }

  // The walk's row has the screen still on 6 at the press. It cannot: with two writes of a cell out
  // at once the page reads it back after the last answer (`lib/cellRecords`, S152), so the screen
  // shows the stored 7 before the press. What is asserted is criterion 19: the month is not sent
  // with 7 stored under a page showing 6, and at most one press stops.
  it.each([
    ['project', DRIFT3],
    ['vacation', FERIE10],
  ])('RED %s cell, stored 6 then 7: the page shows 7 before the month is sent with it', async (kind, label) => {
    const saves = await twoSaves(label)
    saves[1].commit()
    saves[0].commit() // the server stores 6, then 7
    await answerReversed(saves)
    // 6 hours was 0,8108 days and 7 hours is 0,9459: no line, or that one, is all that is true.
    const trueLines = kind === 'vacation' ? [[], [line('0,8108', '0,9459')]] : [[]]
    const shownBeforeSending = () => {
      expect(server.sends).toHaveLength(0)
      expect(cell(label).value).toBe('7')
      expect(trueLines).toContainEqual(lines())
    }
    shownBeforeSending()

    await send()
    if (server.sends.length === 0) {
      shownBeforeSending()
      await send()
    }
    expectSent()
    expect(lines()).toEqual([]) // the send clears them
  })

  // GUARD. Mutation M13d: the earlier save's answer is taken in after the later one's.
  it.each([
    ['project', DRIFT3],
    ['vacation', FERIE10],
  ])('GUARD %s cell, stored 7 then 6: sent at the first press', async (_, label) => {
    const saves = await twoSaves(label)
    saves[0].commit()
    saves[1].commit()
    await answerReversed(saves)

    await send()
    expectSentOnce()
    expect(cell(label).value).toBe('6')
    expect(lines()).toEqual([])
  })

  // Walk: "Working time saved twice; somebody else makes 1 day 2 in between; the second answer comes
  // first". M13d: the first answer, still with 1 day, would take the line away and stop the press.
  it('RED working time saved twice around a change: named by the second answer, the first skipped', async () => {
    await openMarch()
    server.hold('save')
    await typeTimesAndSave(D10, '08:00', '10:00')
    server.heldOf('save')[0].commit() // answers 1 day
    server.otherSetsAbsence(D10, 7.4, 2)
    await typeTimes(D10, '08:00', '11:00')
    await advance(16_000)
    expect(server.heldOf('save')).toHaveLength(2)
    await answerReversed(server.heldOf('save'))
    expect(lines()).toEqual([line('1', '2')])

    await send()
    expectSent()
  })
})

describe('S157 equal means: the number as written, and no row is 0', () => {
  // 2.00005 is 2.0000499999… in binary (toFixed gives 2.0000); as written it rounds to 2.0001.
  it('2,00005 typed and stored as 2,0001: sent at the first press', async () => {
    await openMarch()
    type(DRIFT3, '2,00005')

    await send()
    expectSentOnce()
  })

  // The server's token leaves out a row of 0 hours, so a read may hold one the screen does not show.
  it('a stored row of 0 hours and an empty cell are the same: sent', async () => {
    await openMarch()
    server.otherSetsEntry(marchDate(4), 'DRIFT', 0)

    await send()
    expectSentOnce()
  })
})

// M13d where no read-back repairs it: two saves of different cells of one day are not read back, so
// only skipping the earlier answer keeps the line the later one named.
describe('S157 ruling 105 (d) to (g)', () => {
  it('(d) a month read without a token counts as failed: nothing is sent', async () => {
    await openMarch()
    server.next.month = [ok({ ...server.march, monthToken: undefined })]

    await send()

    expect(server.sends).toHaveLength(0)
    expect(text()).toContain(UNREADABLE)
  })

  // The load between makes the page read the cell back after the answers, and that read is the
  // first to meet the person's own 7,12345, stored as 7,1235.
  it('(e) 7,12345 typed while an earlier save is out: the own change is not named', async () => {
    server.vacationDays = (hours) => (hours === 7.1235 ? 0.9626 : DAYS_OF[hours] ?? 1)
    await openMarch()
    server.hold('save')
    await typeAndSave(FERIE10, '3,7')
    type(FERIE10, '7,12345')
    await advance(16_000)
    const held = [...server.heldOf('save')]
    expect(held).toHaveLength(2)
    await go('Næste')
    await advance(16_000)
    await go('Forrige')
    await advance(16_000)
    server.release('save')
    for (const save of held) save.commit()
    for (const save of held) await save.answer()
    await advance(2000)
    expect(lines()).toEqual([])

    await send()
    expectSentOnce()
  })

  it('(f) another login during the month read: the read is not taken in, and nothing is sent', async () => {
    await openMarch()
    server.otherSetsEntry(marchDate(3), 'DRIFT', 7)
    server.otherSetsAbsence(D10, 7.4, 2)
    server.hold('month')
    await press('Godkend måned')
    expect(server.heldOf('month')).toHaveLength(1)

    storeTestLogin('emp002', 2)
    server.release('month')
    await server.heldOf('month')[0].answer()
    await advance(2000)

    expect(cell(DRIFT3).value).toBe('8')
    expect(lines()).toEqual([])
    expect(server.sends).toHaveLength(0)
  })

  // Ruling 106 (g): with no line left to show it, the stop names the row and day itself.
  it('(g) a line that went back to its first value: the row and day are named, not "se linjerne"', async () => {
    await openMarch()
    server.otherSetsAbsence(D10, 7.4, 2)
    await reload()
    expect(lines()).toEqual([line('1', '2')])
    server.otherSetsAbsence(D10, 7.4, 1)

    await send()
    expectStopped('Ferie 10. marts')
    expect(lines()).toEqual([])
    expect(text()).not.toContain('se linjerne')

    await send()
    expectSent()
  })

  // Ruling 107 (a). The line is named by the answer of the press's own save, and the stored days are
  // back at 1 before the press reads the month, so taking the read in removes it.
  it('(g) a line named and undone during the press: the row and day are named, not "se linjerne"', async () => {
    await openMarch()
    server.hold('save')
    await typeTimes(D10, '08:00', '10:00')
    await press('Godkend måned')
    expect(server.heldOf('save')).toHaveLength(1)
    expect(lines()).toEqual([])

    server.afterStore = () => server.otherSetsAbsence(D10, 7.4, 2)
    server.heldOf('save')[0].commit() // the answer reports 2 days
    server.otherSetsAbsence(D10, 7.4, 1)
    server.release('save')
    await server.heldOf('save')[0].answer()
    await advance(2000)

    expectStopped('Ferie 10. marts')
    expect(lines()).toEqual([])
    expect(text()).not.toContain('se linjerne')

    await send()
    expectSent()
  })
})

// Ruling 105 (h), docs/FRONTEND.md: one polite region, always mounted, and no role on its items.
describe('S157 ruling 105 (h): the region of the vacation-day lines', () => {
  const POLITE = '[aria-live="polite"], [role="status"]'
  /** The smallest element that says exactly this line. */
  const saying = (said: string) => [...document.querySelectorAll('body *')]
    .filter((e) => e.textContent?.includes(said))
    .find((e) => ![...e.children].some((child) => child.textContent?.includes(said)))!

  it('is there before the first line, holds every line, and the items have no role', async () => {
    const D11 = marchDate(11)
    server.march = base({ absences: [absence(D10, 7.4, 1), absence(D11, 7.4, 1)] })
    await openMarch()
    const before = [...document.querySelectorAll(POLITE)]
    server.otherSetsAbsence(D10, 7.4, 2)
    server.otherSetsAbsence(D11, 7.4, 3)
    await reload()

    const said = [line('1', '2'), line('1', '3', '11-03-2026')]
    expect([...lines()].sort()).toEqual([...said].sort())
    const regions = said.map((s) => saying(s).closest(POLITE))
    expect(regions[0]).not.toBeNull()
    expect(regions[1]).toBe(regions[0])
    expect(before).toContain(regions[0])
    for (const s of said) {
      for (let e: Element | null = saying(s); e && e !== regions[0]; e = e.parentElement) {
        expect(e.getAttribute('role')).toBeNull()
      }
    }
  })
})

describe('S157 answers of two cells of one day in reverse', () => {
  it('the earlier answer is skipped: the line stays and the month is sent at the first press', async () => {
    await openMarch()
    server.hold('save')
    await typeAndSave('Drift & support dag 10', '1')
    server.heldOf('save')[0].commit() // answers 1 day
    server.otherSetsAbsence(D10, 7.4, 2)
    type('Udvikling dag 10', '1')
    await advance(16_000)
    expect(server.heldOf('save')).toHaveLength(2)
    const [first, second] = server.heldOf('save')
    await second.answer()
    await first.answer()
    await advance(2000)
    expect(lines()).toEqual([line('1', '2')])

    await send()
    expectSent()
  })
})

describe('S157 the walk: answers that come after a load, or find another value on the screen', () => {
  // "An answer is not used at all if the save was sent before the latest load of the month."
  // GUARD. Mutation: the old answer is taken in, sets the last known days back to 1, and the press
  // then stops on "1 til 2" reversed.
  it('GUARD an answer to a save sent before the latest load is not used', async () => {
    await openMarch()
    server.hold('save')
    await typeTimesAndSave(D10, '08:00', '10:00')
    server.heldOf('save')[0].commit() // answers 1 day
    server.otherSetsAbsence(D10, 7.4, 2)
    await go('Næste')
    await advance(16_000)
    await go('Forrige')
    await advance(16_000)
    server.release('save')
    await server.heldOf('save')[0].answer()
    await advance(2000)

    await send()
    expectSentOnce()
    expect(lines()).toEqual([])
  })

  // Walk: "The answer to the own 3.7 arrives after a load that did not have it yet". The page reads
  // such a cell back once its save answers, so the screen does not stay at 7.4; whether that read
  // back may move the last known month is not asserted. What holds either way: at the send the
  // screen shows the stored 3.7, the token is the stored month's, and at most one press stops.
  it('RED the own 3.7 answered after a load without it: what is sent is what is stored and shown', async () => {
    await openMarch()
    server.hold('save')
    await typeAndSave(FERIE10, '3,7')
    await go('Næste')
    await advance(16_000)
    await go('Forrige')
    await advance(16_000)
    server.release('save')
    await server.heldOf('save')[0].answer()
    await advance(2000)

    await send()
    if (server.sends.length === 0) {
      expect(lines()).toEqual([line('1', '0,5')])
      await send()
    }
    expectSent()
    expect(cell(FERIE10).value).toBe('3,7')
  })

  /** Own 3.7 stored, then 5 typed and refused; the 3.7 answer comes while 5 is on the screen. */
  async function refusedOverAnswer() {
    await openMarch()
    server.hold('save')
    await typeAndSave(FERIE10, '3,7')
    type(FERIE10, '5')
    server.release('save')
    server.next.save = [failed(422, { error: 'nope' })]
    await server.heldOf('save')[0].answer()
    await advance(2000)
    expect(cell(FERIE10).value).toBe('3,7')
    expect(lines()).toEqual([]) // Table A row 1 took nothing
  }

  it('RED the press then names "1 til 0,5" (one extra stop, and true), and the next sends', async () => {
    await refusedOverAnswer()

    await send()
    expectStopped()
    expect(lines()).toEqual([line('1', '0,5')])

    await send()
    expectSent()
  })

  // M13a: the hours match the screen, but this save did not post the absence cell.
  it('RED then somebody else makes it 2 days, and working time is saved: "1 til 2"', async () => {
    await refusedOverAnswer()
    server.otherSetsAbsence(D10, 3.7, 2)
    await typeTimesAndSave(D10, '08:00', '10:00')
    expect(lines()).toEqual([line('1', '2')])

    await send()
    expectSent()
  })
})

describe('S157 ruling 105 (a): one stop names everything', () => {
  /** 7.4 hours and 1 day stored; 3.7 out; 5 typed before its answer; the save of 5 will be refused. */
  async function fiveOverUnanswered() {
    await openMarch()
    server.hold('save')
    await typeAndSave(FERIE10, '3,7')
    type(FERIE10, '5')
    server.release('save')
    server.next.save = [failed(422, { error: 'nope' })]
    await server.heldOf('save')[0].answer()
  }

  it('the refused value and the vacation days in one stop; the second press sends', async () => {
    await fiveOverUnanswered()

    await send()
    expectStopped('Ferie 10. marts', 'feriedage (se linjerne)')
    expect(lines()).toEqual([line('1', '0,5')])
    expect(cell(FERIE10).value).toBe('3,7')

    await send()
    expectSent()
  })

  it('that read fails: the stop names the refused value, and nothing is sent', async () => {
    await fiveOverUnanswered()
    server.hold('month')

    await send()
    await advance(20_000)

    expect(server.sends).toHaveLength(0)
    expect(stop()).toContain('Ferie 10. marts')
    expect(stop()).toContain('Måneden kunne ikke læses igen. Prøv igen.')
  })

  it('a refused value and another difference: both named, the other after "Desuden:"', async () => {
    await fiveOverUnanswered()
    server.otherSetsEntry(marchDate(3), 'DRIFT', 7)

    await send()
    expectStopped('Ferie 10. marts', 'Desuden:', 'Drift & support 3. marts')
    expect(stop().indexOf('Ferie 10. marts')).toBeLessThan(stop().indexOf('Desuden:'))
    expect(stop().indexOf('Drift & support 3. marts')).toBeGreaterThan(stop().indexOf('Desuden:'))
  })
})

describe('S157 criteria 20 and 20a: the page is not refused for its own saves', () => {
  // GUARD. Mutation: the press compares with the month as first loaded.
  it('GUARD three cells saved at once, then sent at the first press', async () => {
    await openMarch()
    type(DRIFT3, '2')
    type(UDV3, '3')
    type('Ferie dag 11', '7,4')

    await send()
    expectSentOnce()
  })

  // GUARD. Mutation M11: no rounding, or rounding the binary value (1.00005 is 1.0000499999…,
  // the server stores 1.0001).
  it.each([
    ['7,12345', 7.1235],
    ['1,00005', 1.0001],
  ])('GUARD %s typed and stored with four decimals: sent at the first press', async (value, kept) => {
    await openMarch()
    type(DRIFT3, value)

    await send()
    expectSentOnce()
    expect(server.march.entries.map((e) => e.hours)).toEqual([kept])
  })

  // GUARD. Mutation M10: 0, an empty cell and no row are told apart.
  it('GUARD one cell cleared by 0, another by deleting its text: sent at the first press', async () => {
    server.march = base({
      entries: [
        { date: marchDate(3), projectCode: 'DRIFT', hours: 8 },
        { date: marchDate(3), projectCode: 'UDV', hours: 2 },
      ],
    })
    await openMarch()
    type(DRIFT3, '0')
    type(UDV3, '')

    await send()
    expectSentOnce()
  })

  // GUARD. Mutation: no vacation days and 0 days are told apart.
  it('GUARD vacation days missing on the page and 0 stored are the same: sent, no line', async () => {
    server.march = base({ absences: [absence(D10, 7.4, null)] })
    await openMarch()
    server.otherSetsAbsence(D10, 7.4, 0)

    await send()
    expectSentOnce()
    expect(lines()).toEqual([])
  })
})

describe('S157 RED criterion 23: blank days', () => {
  const refused = () => failed(422, fourFridays)

  it('"Send alligevel" reads again and sends with a fresh token', async () => {
    await openMarch()
    server.next.send = [refused()]
    await send()
    const mark = server.log.length

    await press('Send alligevel')
    await advance(1000)

    expect(server.asked('month', mark)).toBeGreaterThan(0)
    expect(server.sends).toHaveLength(2)
    expect(server.sends[1].body?.monthToken).toBe(server.token())
    expect(server.sends[1].body?.acknowledgedBlankDays).toHaveLength(4)
  })

  // Ruling 105 (b): the month moves between the refusal and the page's reload.
  async function refusedForBlankDaysAfter(change: () => void) {
    await openMarch()
    server.next.send = [refused()]
    server.beforeSend = () => {
      server.beforeSend = undefined
      change()
    }
    await send()
  }
  function expectNoDialog() {
    expect(screen.queryByRole('button', { name: 'Send alligevel' })).toBeNull()
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(server.sends).toHaveLength(1) // the refused one only
  }

  it.each([
    ['hours', () => server.otherSetsEntry(marchDate(3), 'DRIFT', 7), 'Drift & support 3. marts'],
    ['clock times', () => server.otherSetsTimes(D5, '08:00', '15:00'), 'Arbejdstiden for 05-03-2026 er ændret'],
    ['vacation days', () => server.otherSetsAbsence(D10, 7.4, 2), 'feriedage (se linjerne)'],
    ['status', () => server.otherSetsApproval({ ...approval('REJECTED'), rejectionReason: 'Ret den 3.' }), 'Måneden er afvist'],
  ])('%s changed before the reload: no dialog, the stop names it', async (_, change, named) => {
    await refusedForBlankDaysAfter(change)

    expectNoDialog()
    expect(stop()).toContain(STOPPED)
    expect(stop()).toContain(AGAIN)
    expect(stop()).toContain(named)
  })

  it('sent by somebody else before the reload: no dialog, the status sentence alone', async () => {
    await refusedForBlankDaysAfter(() => server.otherSetsApproval(approval('EMPLOYEE_APPROVED')))

    expectNoDialog()
    expect(alerts().map((t) => t.trim().replace(/\.$/, ''))).toContain('Måneden er allerede sendt')
    expect(text()).not.toContain('blev ikke sendt')
    expect(text()).not.toContain('tryk »Godkend måned« igen')
  })

  it('GUARD nothing changed before the reload: the dialog opens', async () => {
    await refusedForBlankDaysAfter(() => {})

    expect(screen.getByRole('button', { name: 'Send alligevel' })).toBeInTheDocument()
    expect(stop()).toBe('')
  })

  // M16: "Send alligevel" skips the read.
  it('a value stored while the dialog was open: not sent', async () => {
    await openMarch()
    server.next.send = [refused()]
    await send()
    server.otherSetsEntry(marchDate(3), 'DRIFT', 7)

    await press('Send alligevel')
    await advance(1000)

    expect(server.sends).toHaveLength(1) // only the refused first one
    expect(stop()).toContain('Drift & support 3. marts')
    expect(cell(DRIFT3).value).toBe('7')
  })

  // Ruling 57 (4).
  it('the load after the refusal names a change: no dialog, the line instead', async () => {
    await openMarch()
    server.next.send = [refused()]
    server.beforeSend = () => {
      server.beforeSend = undefined
      server.otherSetsAbsence(D10, 7.4, 2)
    }

    await send()

    expect(screen.queryByRole('dialog')).toBeNull()
    expect(lines()).toEqual([line('1', '2')])
  })
})

// Ruling 48: the database forbids it, so the read is made up. M13e: the screen shows the last row,
// and only the rule for two rows stops the press.
describe('S157 RED two stored rows in one cell', () => {
  it.each([
    ['an entry', () => base({
      entries: [
        { date: marchDate(3), projectCode: 'DRIFT', hours: 3 },
        { date: marchDate(3), projectCode: 'DRIFT', hours: 8 },
      ],
    }), 'Drift & support 3. marts'],
    ['an absence', () => base({ absences: [absence(D10, 3.7, 0.5), absence(D10, 7.4, 1)] }), 'Ferie 10. marts'],
  ])('%s: nothing is sent at any press, and the cell is named', async (_, month, name) => {
    server.march = month()
    await openMarch()

    for (let presses = 0; presses < 2; presses++) {
      await send()
      expect(server.sends).toHaveLength(0)
      expect(text()).toContain(`Der er gemt mere end én registrering i ${name}`)
    }
  })
})
