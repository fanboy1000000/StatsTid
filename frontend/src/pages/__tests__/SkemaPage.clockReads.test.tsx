// S152 ruling 103 — a day's clock times are recorded as an hours cell is: a read begun before an
// edit or a save of the day is dropped, and the day is read again after the last write has answered.
//
// The named orders, and random ones from fixed seeds against a small server. THE PROPERTY: whenever
// the day counts as known (nothing typed waits, no save is out, no "kendes ikke"), the month shown
// holds what the server holds; and once everything has answered the day becomes known.
//
// The server stores a save at any time between its arrival and its answer, or never. A month read
// is answered with what was stored when it arrived, however late the answer is.
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { screen, fireEvent, act, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { renderWithCalendar } from '../../test/renderWithCalendar'
import { SkemaPage } from '../SkemaPage'
import { storeTestLogin } from '../../test/login'
import { endLogin, flushAndLock } from '../../lib/pageSaves'
import type { SkemaMonthData } from '../../types'
import { MONTH_TOKEN } from '../../test/skemaMonthFixtures'

vi.mock('../../contexts/AuthContext', () => ({
  useAuth: () => ({
    user: { employeeId: 'emp001', role: 'Employee' },
    role: 'Employee',
    orgId: 'STY01',
    agreementCode: 'AC',
    isAuthenticated: true,
    login: vi.fn(),
    logout: vi.fn(),
  }),
}))

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

const drift = { projectId: 'p-drift', projectCode: 'DRIFT', projectName: 'Drift & support', sortOrder: 0 }

/** When the day's one work period (from 08:00) ends on the server; null when it has none. */
let stored: string | null
/** While true, the month holds no hours: with no clock times it shows nothing at all. */
let bare: boolean

function makeMonth(month: number, end: string | null): SkemaMonthData {
  const mm = String(month).padStart(2, '0')
  const days = Array.from({ length: 30 }, (_, i) => `2026-${mm}-${String(i + 1).padStart(2, '0')}`)
  const march = month === 3
  return {
    year: 2026, month, monthToken: MONTH_TOKEN, daysInMonth: 30, projects: [drift], absenceTypes: [],
    entries: march && !bare ? [{ date: '2026-03-05', projectCode: 'DRIFT', hours: 8 }] : [],
    absences: [],
    approval: march ? { periodId: 'p-1', status: 'REJECTED', version: 2 } as SkemaMonthData['approval'] : null,
    employeeDeadline: '2026-04-05', managerDeadline: '2026-04-10',
    workTime: march && end ? [{ date: '2026-03-05', intervals: [{ start: '08:00', end, invalid: false }] }] : [],
    dailyNorm: days.map((date) => ({ date, hours: 7.4 })),
    rowPreferences: { configured: true, projects: [drift], absenceTypes: [] },
    catalogs: { projects: [drift], absenceTypes: [] },
    boundaryWorkTime: [], fullDayNormAtMonthEnd: 7.4, consumptionBasis: [], minimumRest: [],
    days: days.map((date) => ({ date, plannedHours: 7.4, closureDay: false, customaryDay: false, customaryDayHours: 0, onFlexScheme: true, flexDailyCreditCapHours: null })),
  }
}

const summary = {
  employeeId: 'emp001', year: 2026, month: 3, flexBalance: 0, flexBalanceMonth: '2026-02', flexDelta: 0,
  vacationDaysUsed: 0, vacationDaysEntitlement: 25, normHoursExpected: 162.8, normHoursActual: 0,
  overtimeHours: 0, agreementCode: 'AC', hasMerarbejde: true, entitlements: [], overtimeBalance: null,
}

function json(body: unknown, status = 200) {
  return { ok: status >= 200 && status < 300, status, headers: new Headers(), json: async () => body, text: async () => JSON.stringify(body) }
}

type SaveBody = {
  workTime: { intervals: { end: string }[] }[] | null
  cleared?: { workTime: unknown[] | null }
}
interface Save {
  stored: boolean
  answered: boolean
  store: () => void
  answer: (status?: number) => Promise<void>
}
let saves: Save[]
let reads: { release: () => Promise<void>; released: boolean }[]
/** While true, a month read waits until the test releases it. */
let holdReads: boolean
let sends: number
/** The approval requests made, by the URL they went to. */
let approvals: string[]

beforeEach(() => {
  storeTestLogin()
  stored = '15:00'
  bare = false
  saves = []
  reads = []
  holdReads = false
  sends = 0
  approvals = []
  mockFetch.mockReset()
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.includes('/api/skema/emp001/month')) {
      const answer = json(makeMonth(Number(new URL(url, 'http://x').searchParams.get('month')), stored))
      if (!holdReads) return answer
      return new Promise((resolve) => {
        const read = {
          released: false,
          release: async () => {
            read.released = true
            await act(async () => { resolve(answer); await vi.advanceTimersByTimeAsync(100) })
          },
        }
        reads.push(read)
      })
    }
    if (url.includes('/api/balance/emp001/summary')) return json(summary)
    if (url.includes('/api/compliance/')) return json({ ruleId: 'EU_WTD', employeeId: 'emp001', success: true, violations: [], warnings: [] })
    if (url.includes('/api/skema/emp001/save') && init?.method === 'POST') {
      const body = JSON.parse(String(init.body)) as SaveBody
      return new Promise((resolve) => {
        const save: Save = {
          stored: false,
          answered: false,
          store: () => {
            save.stored = true
            if (body.workTime?.length) stored = body.workTime[0].intervals[0].end
            else if (body.cleared?.workTime?.length) stored = null
          },
          answer: async (status = 200) => {
            if (status === 200 && !save.stored) save.store()
            save.answered = true
            await act(async () => { resolve(json(status === 200 ? {} : { error: 'boom' }, status)); await vi.advanceTimersByTimeAsync(100) })
          },
        }
        saves.push(save)
      })
    }
    if (url.includes('/employee-approve')) sends += 1
    if (url.includes('/employee-approve') || url.includes('/api/approval/send')) approvals.push(url)
    return json({})
  })
  vi.useFakeTimers({ shouldAdvanceTime: true })
})
afterEach(() => { vi.useRealTimers() })

const open = () =>
  renderWithCalendar(
    '2026-03-15',
    <MemoryRouter initialEntries={['/tid/registrering?year=2026&month=3']}>
      <SkemaPage />
    </MemoryRouter>,
  )
const pass = (ms: number) => act(async () => { await vi.advanceTimersByTimeAsync(ms) })
const DAY = { name: 'Registrér arbejdstid 2026-03-05' }
const workDay = () => screen.getByRole('button', DAY)
const field = (name: 'Fra' | 'Til') => within(screen.getByRole('dialog')).getByLabelText(name) as HTMLInputElement
const type = (name: 'Fra' | 'Til', value: string) => { fireEvent.change(field(name), { target: { value } }) }
const unknown = () => screen.queryByText(/Arbejdstid 5\. marts: Den gemte værdi kendes ikke|Arbejdstid 5\. marts: Din arbejdstid er måske ikke gemt/)
const replaced = () => screen.queryByText(/Der er gemt en anden værdi/)

async function approve() {
  fireEvent.click(screen.getByRole('button', { name: 'Godkend måned' }))
  await pass(100)
}

/** An earlier page sends 14:00 and is left; this page outwaits it and opens the day. Its answer
    then comes, and the read made after it is held. */
async function lateReadHeld() {
  stored = '16:00' // so that the times typed below are a change
  const first = open()
  await screen.findByText('Drift & support')
  fireEvent.click(workDay())
  type('Til', '14:00')
  first.unmount()
  await pass(100)
  open()
  await pass(16_000)
  fireEvent.click(workDay())
  holdReads = true
  await saves[0].answer()
  expect(reads).toHaveLength(1)
  holdReads = false
}

/** The day is known, shows `end` on grid and panel, and the month can be sent. */
async function expectKnown(end: string, grid: string) {
  expect(unknown()).toBeNull()
  expect(replaced()).toBeNull()
  expect(field('Til').value).toBe(end)
  expect(workDay().textContent).toBe(grid)
  expect(stored).toBe(end)
  await approve()
  expect(sends).toBe(1)
}

describe('a read begun before clock times were edited or saved', () => {
  it('answering after the newer save is dropped', async () => {
    await lateReadHeld()
    type('Til', '15:00')
    await pass(1_100)
    await saves[1].answer()
    await reads[0].release()
    await expectKnown('15:00', '+1,0')
  })

  it('answering between the edit and the send is dropped', async () => {
    await lateReadHeld()
    type('Til', '15:00')
    await reads[0].release()
    expect(field('Til').value).toBe('15:00')
    expect(unknown()).not.toBeNull()
    expect(replaced()).toBeNull()
    await pass(1_100)
    await saves[1].answer()
    await expectKnown('15:00', '+1,0')
  })

  it('answering between the send and its answer is dropped, and the month waits', async () => {
    await lateReadHeld()
    type('Til', '15:00')
    await pass(1_100)
    await reads[0].release()
    expect(field('Til').value).toBe('15:00')
    expect(unknown()).not.toBeNull()
    await approve() // waits for the save, and for the read after it
    expect(sends).toBe(0)
    holdReads = true
    await saves[1].answer()
    expect(sends).toBe(0)
    expect(screen.queryByText(/Måneden blev ikke sendt/)).toBeNull()
    holdReads = false // the press reads the month once more before it sends (PLAN-s157 K3)
    await reads[1].release()
    expect(sends).toBe(1)
    expect(stored).toBe('15:00')
    expect(field('Til').value).toBe('15:00')
    expect(unknown()).toBeNull()
  })

  it('answering after a failed save leaves the typed times unconfirmed until "Læs igen" has sent them', async () => {
    await lateReadHeld()
    type('Til', '15:00')
    await pass(1_100)
    await saves[1].answer(500)
    await reads[0].release()
    expect(field('Til').value).toBe('15:00')
    expect(unknown()).not.toBeNull()
    expect(workDay().textContent).toBe('?')
    fireEvent.click(screen.getByRole('button', { name: /Læs igen/ }))
    await pass(100)
    expect(saves).toHaveLength(3)
    await saves[2].answer()
    await expectKnown('15:00', '+1,0')
  })

  it('answering after a refused save is dropped, and the day is read again', async () => {
    await lateReadHeld()
    type('Til', '15:00')
    await pass(1_100)
    stored = '13:00' // what the server holds now is not what the held read saw
    await saves[1].answer(422)
    await reads[0].release()
    expect(unknown()).toBeNull()
    expect(field('Til').value).toBe('13:00')
    expect(workDay().textContent).toBe('+3,0')
    await approve()
    expect(sends).toBe(1)
  })

  it('a change withdrawn by half-typing before it is sent: the day is read, and the half-typed field stays', async () => {
    await lateReadHeld()
    type('Til', '15:00')
    type('Til', '')
    await pass(100)
    expect(unknown()).toBeNull()
    expect(workDay().textContent).toBe('+2,0')
    expect(field('Til').value).toBe('')
    await pass(1_100)
    expect(saves).toHaveLength(1)
  })
})

describe('a save of clock times that proves nothing about what is stored', () => {
  async function openDay() {
    open()
    await screen.findByText('Drift & support')
    fireEvent.click(workDay())
  }

  it('answered with a server fault: the day is unknown, though it may have been stored', async () => {
    await openDay()
    type('Til', '14:00')
    await pass(1_100)
    await saves[0].answer(500)
    expect(unknown()?.textContent).toContain('Din arbejdstid er måske ikke gemt. Den sendes igen,')
    expect(workDay().textContent).toBe('?')
  })

  it('out at the same time as a later one: the day is read after the last answer', async () => {
    await openDay()
    type('Til', '14:00')
    await pass(1_100)
    type('Til', '13:00')
    await pass(16_000) // the later save stops waiting for the earlier one and leaves
    expect(saves).toHaveLength(2)
    await saves[1].answer()
    await saves[0].answer() // stored last
    expect(field('Til').value).toBe('14:00')
    expect(workDay().textContent).toBe('+2,0')
    expect(replaced()?.textContent).toContain('Der er gemt en anden værdi, end dagen viste. Dagen viser det, der er gemt.')
  })
})

// QUAL-346 — a save that waits to be sent again, on a day a later refusal has emptied, has nothing to
// post: the page withdraws it, reads the day back, and the month can be sent.
describe('a waiting save of a day that a refusal has emptied', () => {
  /** The month with no stored clock times, the day's panel open; returns the empty day's grid text. */
  async function openEmptyDay() {
    stored = null
    open()
    await screen.findByText('Drift & support')
    const empty = workDay().textContent!
    fireEvent.click(workDay())
    return empty
  }

  /** The day is known and empty on grid, panel and server, and the month is sent. */
  async function expectEmptyAndSent(empty: string) {
    expect(unknown()).toBeNull()
    expect(stored).toBeNull()
    expect(workDay().textContent).toBe(empty)
    expect(field('Til').value).toBe('')
    await approve()
    expect(sends).toBe(1)
    expect(screen.queryByText(/Måneden blev ikke sendt/)).toBeNull()
  }

  it('A out, B out, A answers 500, B answers 422: "Læs igen" settles the day', async () => {
    const empty = await openEmptyDay()
    type('Fra', '08:00')
    type('Til', '14:00')
    await pass(1_100)
    type('Til', '15:00')
    await pass(1_100)
    expect(saves).toHaveLength(1) // the later save waits its turn
    await saves[0].answer(500)
    expect(saves).toHaveLength(2)
    await saves[1].answer(422)
    fireEvent.click(screen.getByRole('button', { name: /Læs igen/ }))
    await pass(100)
    expect(saves).toHaveLength(2) // nothing is posted for the empty day
    await expectEmptyAndSent(empty)
  })

  /** Codex's order up to the point where the waiting save has nothing left to post. */
  async function refusedBehindAWaitingSave() {
    const empty = await openEmptyDay()
    type('Fra', '08:00')
    type('Til', '14:00')
    await pass(1_100)
    type('Til', '15:00')
    await pass(1_100)
    await saves[0].answer(500)
    await saves[1].answer(422)
    holdReads = true
    return empty
  }

  it('"Godkend måned" pressed at once waits for the read after the withdrawal, and sends', async () => {
    const empty = await refusedBehindAWaitingSave()
    await approve()
    expect(reads).toHaveLength(1)
    expect(sends).toBe(0)
    expect(screen.queryByText(/Måneden blev ikke sendt/)).toBeNull()
    holdReads = false
    await reads[0].release()
    expect(sends).toBe(1)
    expect(unknown()).toBeNull()
    expect(workDay().textContent).toBe(empty)
  })

  it('"Godkend måned" with that read never answering sends nothing, and the day is unknown', async () => {
    await refusedBehindAWaitingSave()
    await approve()
    await pass(16_000)
    await pass(16_000)
    expect(sends).toBe(0)
    expect(unknown()).not.toBeNull()
    expect(workDay().textContent).toBe('?')
  })

  /** A waiting save withdrawn by the edits' timer, on a day in doubt: the read after it is held. */
  async function withdrawnByTheTimer() {
    await openEmptyDay()
    type('Fra', '08:00')
    type('Til', '14:00')
    await pass(1_100)
    type('Til', '15:00')
    await pass(1_100)
    await saves[0].answer(500) // the day is in doubt, so the withdrawal is followed by a read
    type('Til', '13:00')
    type('Til', '15:00')
    await saves[1].answer(422)
    holdReads = true
    await pass(1_100)
    expect(reads).toHaveLength(1)
  }

  it('"Godkend måned" waits for that read when the edits\' timer made the withdrawal', async () => {
    await withdrawnByTheTimer()
    await approve()
    expect(sends).toBe(0)
    expect(screen.queryByText(/Måneden blev ikke sendt/)).toBeNull()
    holdReads = false
    await reads[0].release()
    expect(sends).toBe(1)
  })

  it('"Log ud" waits for that read too, and reports everything saved', async () => {
    await withdrawnByTheTimer()
    let outcome: string | null = null
    const held = flushAndLock()
    void held.answer.then((report) => { outcome = report.outcome })
    await pass(100)
    expect(outcome).toBeNull()
    holdReads = false
    await reads[0].release()
    expect(outcome).toBe('saved')
    act(() => held.release())
  })

  it('X out, edited to Y and back to X, X answers 422: the day settles by itself', async () => {
    const empty = await openEmptyDay()
    type('Fra', '08:00')
    type('Til', '14:00')
    await pass(1_100)
    type('Til', '15:00')
    type('Til', '14:00')
    await saves[0].answer(422)
    await pass(1_100) // the edits' timer finds the day empty
    expect(saves).toHaveLength(1)
    await expectEmptyAndSent(empty)
  })
})

// S153 — "Godkend måned" sends what was on screen at the press, or nothing, and says why.
const stopped = () => screen.queryByText(/Måneden blev ikke sendt til godkendelse/)?.parentElement?.textContent ?? ''
const notStoredInTime = () => screen.queryByText(/inden for 15 sekunder/)
const approveButton = () => screen.getByRole('button', { name: 'Godkend måned' }) as HTMLButtonElement

async function openMarch() {
  open()
  await screen.findByText('Drift & support')
  fireEvent.click(workDay())
}

/** Codex's order up to the withdrawal, with every read from here on held. */
async function readWillHang() {
  stored = null
  await openMarch()
  type('Fra', '08:00')
  type('Til', '14:00')
  await pass(1_100)
  type('Til', '15:00')
  await pass(1_100)
  await saves[0].answer(500)
  await saves[1].answer(422)
  holdReads = true
}

describe('a value or a month changed while "Godkend måned" was sending', () => {
  async function thenTheNextPressSends() {
    expect(sends).toBe(0)
    expect(stopped()).toContain('Måneden blev ikke sendt til godkendelse: en værdi blev ændret, efter du trykkede, i: Arbejdstid 5. marts. Se efter, og tryk »Godkend måned« igen.')
    await approve()
    expect(sends).toBe(1)
  }

  it('the clock times are refused during the approval', async () => {
    await openMarch()
    type('Til', '14:00')
    await approve()
    await saves[0].answer(422)
    expect(field('Til').value).toBe('15:00')
    await thenTheNextPressSends()
  })

  it('a read during the approval shows other clock times', async () => {
    await openMarch()
    type('Til', '14:00')
    await pass(1_100)
    type('Til', '13:00')
    await pass(16_000)
    await approve()
    await saves[1].answer()
    await saves[0].answer() // stored last
    expect(field('Til').value).toBe('14:00')
    await thenTheNextPressSends()
  })

  it('a page that was left sends nothing either', async () => {
    const page = open()
    await screen.findByText('Drift & support')
    fireEvent.click(workDay())
    type('Til', '14:00')
    await approve()
    page.unmount()
    await saves[0].answer(422)
    expect(approvals).toEqual([])
  })

  const month = async (label: 'Næste' | 'Forrige') => {
    fireEvent.click(screen.getByRole('button', { name: new RegExp(label) }))
    await pass(100)
  }

  it('another month is chosen but still loading: March is not sent', async () => {
    await readWillHang()
    await approve()
    await month('Næste') // April's load is held too
    await reads[0].release()
    expect(approvals).toEqual([])
    expect(stopped()).toContain('du skiftede måned, før marts 2026 blev sendt')
  })

  it('back on March while April is still the month loaded: not sent', async () => {
    await readWillHang()
    await approve()
    holdReads = false
    await month('Næste')
    holdReads = true
    await month('Forrige') // March's new load is held: April's values are still on screen
    await reads[0].release()
    expect(approvals).toEqual([])
    expect(stopped()).toContain('Måneden blev ikke sendt til godkendelse: marts 2026 var ikke læst færdig. Tryk »Godkend måned« igen.')
  })

  // In the month with nothing shown, no value can be seen to differ: only the month itself stops it.
  it.each([[false, false], [true, false], [true, true]])('a page left after changing month sends nothing, and "Log ud" names it (A stored: %s, nothing shown: %s)', async (aStored, nothingShown) => {
    stored = null
    bare = nothingShown
    const page = open()
    await screen.findByText('Drift & support')
    fireEvent.click(workDay())
    type('Fra', '08:00')
    type('Til', '14:00')
    await pass(1_100)
    type('Til', '15:00')
    await pass(1_100)
    if (aStored) saves[0].store() // answered 500, though it is stored
    await saves[0].answer(500)
    await saves[1].answer(422)
    holdReads = true
    await approve()
    holdReads = false
    await month('Næste')
    page.unmount()
    await reads[0].release()
    expect(approvals).toEqual([])
    const held = flushAndLock()
    try {
      expect((await held.answer).kinds).toContain('approve')
      held.shown()
    } finally {
      act(() => held.release())
    }
  })

  it('a page left before the other month loaded still sends the month it holds', async () => {
    stored = null
    const page = open()
    await screen.findByText('Drift & support')
    fireEvent.click(workDay())
    type('Fra', '08:00')
    type('Til', '14:00')
    await pass(1_100)
    type('Til', '15:00')
    await pass(1_100)
    await saves[0].answer(500)
    await saves[1].answer(422)
    holdReads = true
    await approve()
    await month('Næste') // April's load is held
    page.unmount()
    holdReads = false // the press reads the month once more before it sends (PLAN-s157 K3)
    await reads[0].release()
    expect(approvals).toEqual([expect.stringContaining('/api/approval/p-1/employee-approve')])
  })

  it('another month is on screen: March is not sent, and the page says why', async () => {
    await readWillHang()
    await approve()
    holdReads = false
    fireEvent.click(screen.getByRole('button', { name: /Næste/ }))
    await pass(100)
    expect(screen.getByText('April 2026')).toBeInTheDocument()
    await reads[0].release()
    expect(approvals).toEqual([])
    expect(stopped()).toContain('du skiftede måned, før marts 2026 blev sendt')
    fireEvent.click(screen.getByRole('button', { name: /Forrige/ }))
    await pass(100)
    await approve()
    expect(approvals).toEqual([expect.stringContaining('/api/approval/p-1/employee-approve')])
  })
})

describe('a read that never answers is not an unanswered save', () => {
  it('"Godkend måned" says the day is not known, unlocks within the limit, and sends once read', async () => {
    await readWillHang()
    await approve()
    expect(screen.queryByText('Gemmer…')).not.toBeNull()
    await pass(16_000)
    expect(screen.queryByText('Gemmer…')).toBeNull()
    expect(approveButton().disabled).toBe(false)
    expect(stopped()).toContain('det vides endnu ikke, hvad der er gemt i: Arbejdstid 5. marts')
    expect(notStoredInTime()).toBeNull()
    expect(sends).toBe(0)
    expect(workDay().textContent).toBe('?')
    holdReads = false
    fireEvent.click(screen.getByRole('button', { name: /Læs igen/ }))
    await pass(100)
    await approve()
    expect(sends).toBe(1)
  })

  it('"Log ud" answers within the limit and names no unanswered save', async () => {
    await readWillHang()
    let outcome: string | null = null
    const held = flushAndLock()
    try {
      void held.answer.then((report) => { outcome = report.outcome })
      await pass(16_000)
      expect(outcome).toBe('failed')
      expect(notStoredInTime()).toBeNull()
    } finally {
      act(() => held.release())
    }
  })

  it('the read after an answered save: the day is not known, nothing is "not saved"', async () => {
    await openMarch()
    type('Til', '14:00')
    await pass(1_100)
    await saves[0].answer(500)
    holdReads = true
    await approve()
    await saves[1].answer()
    await pass(16_000)
    expect(sends).toBe(0)
    expect(stopped()).toContain('det vides endnu ikke, hvad der er gemt i: Arbejdstid 5. marts')
    expect(notStoredInTime()).toBeNull()
  })

  it('"Log ud" with the read after an answered save out names no unanswered save', async () => {
    await openMarch()
    type('Til', '14:00')
    await pass(1_100)
    await saves[0].answer(500)
    holdReads = true
    const held = flushAndLock()
    try {
      await pass(100)
      await saves[1].answer()
      await pass(16_000)
      expect(notStoredInTime()).toBeNull()
    } finally {
      act(() => held.release())
    }
  })

  it('a read of another month does not hold up this month\'s save', async () => {
    await readWillHang()
    fireEvent.click(screen.getByRole('button', { name: /Næste/ })) // March's read is now out
    await pass(100)
    await reads[1].release() // April's own load
    holdReads = false
    fireEvent.click(screen.getByRole('button', { name: 'Registrér arbejdstid 2026-04-06' }))
    type('Fra', '08:00')
    type('Til', '14:00')
    const before = saves.length
    // April's read holds the times once saved: the press reads it before it sends (PLAN-s157 K3).
    const server = mockFetch.getMockImplementation()!
    mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
      const answer = await server(url, init)
      if (!url.includes('/api/skema/emp001/month') || !url.includes('month=4') || !saves[before]?.answered) return answer
      const april = await answer.json()
      return json({ ...april, workTime: [{ date: '2026-04-06', intervals: [{ start: '08:00', end: '14:00', invalid: false }] }] })
    })
    await approve()
    expect(saves).toHaveLength(before + 1)
    await saves[before].answer()
    expect(approvals).toEqual([expect.stringContaining('/api/approval/send')])
    expect(reads[0].released).toBe(false)
  })
})

// S153 ruling 3 — a row change waits for what is typed; what it says when it gives up tells a read
// that is out from a save that is out or failed.
describe('a row change that gives up waiting', () => {
  const refusedRows = () => screen.queryByText(/Kunne ikke gemme rækkeindstillingerne/)?.parentElement?.textContent ?? ''
  async function removeARow() {
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Administrer projekter' }))
    fireEvent.click(screen.getByRole('button', { name: 'Fjern Drift & support' }))
    await pass(100)
  }
  const unsaved = 'ventende registreringer kunne ikke gemmes, så rækkerne blev ikke ændret. Prøv igen.'

  it('only a read is out: what is stored is not known yet', async () => {
    await readWillHang()
    await removeARow()
    await pass(16_000)
    expect(refusedRows()).toContain('det vides endnu ikke, hvad der er gemt, så rækkerne blev ikke ændret. Prøv igen.')
    expect(refusedRows()).not.toContain('kunne ikke gemmes')
  })

  it('a save is out: the entries could not be saved', async () => {
    await openMarch()
    type('Til', '14:00')
    await removeARow()
    await pass(16_000)
    expect(refusedRows()).toContain(unsaved)
  })

  it('a save failed and only the read after it is left: the entries could not be saved', async () => {
    await openMarch()
    type('Til', '14:00')
    await pass(1_100)
    type('Til', '13:00')
    await pass(16_000)
    await saves[1].answer()
    holdReads = true
    await removeARow()
    await saves[0].answer(403) // superseded: nothing of it is sent again
    await pass(16_000)
    expect(refusedRows()).toContain(unsaved)
  })
})

/** mulberry32: a small seeded generator. */
function generator(seed: number) {
  return () => {
    seed = (seed + 0x6d2b79f5) | 0
    let t = Math.imul(seed ^ (seed >>> 15), 1 | seed)
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296
  }
}

async function run(seed: number, steps: number) {
  const random = generator(seed)
  const chance = (p: number) => random() < p
  const pick = <T,>(list: T[]): T | undefined => list[Math.floor(random() * list.length)]
  const log: string[] = []
  // What the person entered and no save has carried successfully or refused.
  let waits = false
  let carried = 0
  // Whether anything was changed on the month as now loaded. A save that fails for a page or a month
  // that has been left is dropped, not queued again, so nothing of it waits.
  let edited = false

  stored = '15:00'
  saves = []
  reads = []
  holdReads = false
  let page = open()
  await screen.findByText('Drift & support')
  if (chance(0.8)) {
    // An earlier page leaves a save behind, which may or may not outlive the next page's wait.
    fireEvent.click(workDay())
    type('Til', '14:00')
    page.unmount()
    await pass(100)
    carried = saves.length
    page = open()
    await pass(16_000)
    // Its answer is what starts a late read: the run begins with reads mostly held.
    holdReads = chance(0.8)
    log.push('earlierPage')
  }

  const shown = () => screen.queryByRole('button', DAY)
  const march = () => !!shown() && !!screen.queryByText('Marts 2026')
  const panel = () => {
    if (!march()) return false
    if (!screen.queryByRole('dialog')) fireEvent.click(workDay())
    return true
  }
  const open_ = () => saves.filter((s) => !s.answered)
  const halfTyped = () => !!screen.queryByRole('dialog') && !!field('Fra').value && !field('Til').value
  const answer = async (save: Save, status: number) => {
    const newest = save === saves[saves.length - 1]
    const sendsNothing = halfTyped() // a half-typed day is not queued again
    await save.answer(status)
    // A failure the person still has on screen is re-queued; a refusal or a success is not.
    if (edited && !sendsNothing && newest && status !== 200 && status !== 422) waits = true
  }

  const operations: [string, number, () => Promise<unknown> | unknown][] = [
    ['type', 5, () => {
      if (!panel()) return false
      const before = field('Fra').value + field('Til').value
      if (!field('Fra').value) type('Fra', '08:00')
      type('Til', pick(['11:00', '12:00', '13:00', '14:00', '15:00'])!)
      return field('Fra').value + field('Til').value !== before // typing the same time changes nothing
    }],
    // A half-typed row withdraws the unsent change, or keeps the value last sent and sends that: once
    // the timer has run, nothing typed waits either way.
    ['halfType', 2, async () => { if (panel() && field('Fra').value) { type('Til', ''); await pass(1_100); waits = false } }],
    ['remove', 1, () => { if (!panel() || !field('Fra').value) return false; type('Fra', ''); type('Til', ''); return true }],
    ['timer', 6, () => pass(1_100)],
    ['outwait', 2, () => pass(16_000)],
    ['store', 3, () => pick(open_().filter((x) => !x.stored))?.store()],
    ['answer', 7, () => { const s = pick(open_()); if (s) return answer(s, s.stored ? pick([200, 200, 500])! : pick([200, 422, 500, 403])!) }],
    ['holdReads', 4, () => { holdReads = !holdReads }],
    ['release', 4, () => pick(reads.filter((r) => !r.released))?.release()],
    ['next', 1, () => { if (march()) { edited = false; fireEvent.click(screen.getByRole('button', { name: /Næste/ })) } }],
    ['back', 2, () => { if (screen.queryByText('April 2026')) fireEvent.click(screen.getByRole('button', { name: /Forrige/ })) }],
    ['readAgain', 1, () => { const b = screen.queryByRole('button', { name: /Læs igen/ }); if (b) fireEvent.click(b) }],
  ]
  const deck = operations.flatMap(([name, weight, op]) => Array.from({ length: weight }, () => ({ name, op })))

  const problem = (why: string) => `seed ${seed}: ${why}; stored ${stored}\n  ${log.join(' | ')}`
  // Each save carries what was entered before it left.
  const carry = () => { if (saves.length > carried) { carried = saves.length; waits = false } }
  const check = () => {
    carry()
    if (!march() || waits || open_().length > 0 || unknown()) return null
    const grid = workDay().textContent
    const worked = stored ? Number(stored.slice(0, 2)) - 8 : null
    if (worked !== null ? grid !== `+${8 - worked},0` : /^\+[1-5],0$/.test(grid ?? '')) return problem(`known, but the grid says "${grid}"`)
    return null
  }

  for (let i = 0; i < steps; i++) {
    const { name, op } = pick(deck)!
    const before = saves.length
    const changed = (await op()) === true
    if (changed) edited = true
    await pass(10)
    log.push(name + '[' + (march() ? workDay().textContent : '-') + ' ' + stored + ' ' + open_().length + (waits ? 'w' : '') + (unknown() ? 'u' : '') + ']')
    if (changed && saves.length === before) waits = true
    const failed = check()
    if (failed) { page.unmount(); return failed }
  }

  // Everything is answered, and every read succeeds.
  holdReads = false
  for (let i = 0; i < 8; i++) {
    for (const r of reads.filter((x) => !x.released)) await r.release()
    for (const s of open_()) await answer(s, 200)
    await pass(16_000)
    if (screen.queryByText('April 2026')) fireEvent.click(screen.getByRole('button', { name: /Forrige/ }))
    const again = screen.queryByRole('button', { name: /Læs igen/ })
    if (again) fireEvent.click(again)
    await pass(1_100)
    carry()
    if (march() && !unknown() && open_().length === 0 && !waits && reads.every((r) => r.released)) break
  }
  // `check` compares nothing while something waits, so nothing may wait before it.
  let end = !march() ? problem('March is not shown at the end')
    : unknown() || open_().length > 0 ? problem('never becomes known')
    : waits ? problem('typed work still waits at the end')
    : check()
  if (!end) {
    // A half-typed period refuses the approval, rightly: finish it, as the person would have to.
    if (halfTyped()) {
      type('Til', '12:00')
      await pass(1_100)
      for (const s of open_()) await answer(s, 200)
    }
    const before = sends
    const posted = saves.length
    await approve()
    if (saves.length !== posted) end = problem('the last approval had typed work to send')
    else if (sends !== before + 1) end = problem(`the month is not sent: ${screen.queryByText(/Måneden blev ikke sendt/)?.parentElement?.textContent ?? 'no reason shown'}`)
  }
  page.unmount()
  return end
}

const SEEDS = 30

describe('clock times in random orders', () => {
  it('a day that counts as known shows what is stored, and every day becomes known', async () => {
    const failures: string[] = []
    for (let seed = 1; seed <= SEEDS && failures.length < 3; seed++) {
      endLogin() // nothing of the run before is waited for
      storeTestLogin()
      const failure = await run(seed, 25)
      if (failure) failures.push(failure)
      document.body.innerHTML = ''
    }
    expect(failures).toEqual([])
  }, 300_000)
})
