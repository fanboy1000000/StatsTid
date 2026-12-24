// S152 TASK-15241 (AC-2, AC-3): an hours field left unreadable saves the value from before it was
// entered again; a lost or refused answer never leaves a guess on screen; "Godkend måned" waits.
// Typing is key by key (one change event per keystroke): a single change behaves like a paste and
// hides the values passed on along the way.
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { screen, fireEvent, act, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { renderWithCalendar } from '../../test/renderWithCalendar'
import { SkemaPage } from '../SkemaPage'
import { flushAndLock, lock } from '../../lib/pageSaves'
import { storeTestLogin } from '../../test/login'
import type { SkemaMonthData } from '../../types'
import { MONTH_TOKEN } from '../../test/skemaMonthFixtures'

vi.mock('../../contexts/AuthContext', () => ({
  useAuth: () => ({ user: { employeeId: 'emp001', role: 'Employee' }, role: 'Employee', orgId: 'STY01' }),
}))

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

const drift = { projectId: 'p-drift', projectCode: 'DRIFT', projectName: 'Drift & support', sortOrder: 0 }
const VACATION = { type: 'VACATION', label: 'Ferie', fullDayOnly: false }
const DAY = '2026-03-10'

function dailyNorm() {
  return Array.from({ length: 31 }, (_, i) => {
    const date = `2026-03-${String(i + 1).padStart(2, '0')}`
    const dow = new Date(date + 'T00:00:00').getDay()
    return { date, hours: dow === 0 || dow === 6 ? 0 : 7.4 }
  })
}

// What the fake server holds for DRIFT on the 10th; the month answer is built from it.
let stored: number | undefined

function makeMonth(month = 3): SkemaMonthData {
  return {
    year: 2026, month, monthToken: MONTH_TOKEN, daysInMonth: month === 3 ? 31 : 30, projects: [drift], absenceTypes: [VACATION],
    entries: stored === undefined || month !== 3 ? [] : [{ date: DAY, projectCode: 'DRIFT', hours: stored }],
    absences: [], approval: null, employeeDeadline: '2026-04-05', managerDeadline: '2026-04-10',
    workTime: [{ date: DAY, intervals: [{ start: '08:00', end: '16:00', invalid: false }] }],
    dailyNorm: dailyNorm(),
    rowPreferences: { configured: true, projects: [drift], absenceTypes: [{ ...VACATION, sortOrder: 0 }] },
    catalogs: { projects: [drift], absenceTypes: [VACATION] },
    boundaryWorkTime: [], fullDayNormAtMonthEnd: 7.4, consumptionBasis: [], minimumRest: [],
    days: dailyNorm().map(({ date, hours }) => ({ date, plannedHours: hours, closureDay: false, customaryDay: false, customaryDayHours: 0, onFlexScheme: true, flexDailyCreditCapHours: null })),
  }
}

type SaveBody = {
  entries: { date: string; projectCode: string; hours: number }[] | null
  cleared?: { entries: { date: string; projectCode: string }[] | null }
}
/** The value a save posts for the cell: hours, `null` for a removal. */
const posted = (b: SaveBody) => (b.entries?.[0] ? b.entries[0].hours : b.cleared?.entries?.[0] ? null : undefined)

/** How the i-th save ends: 'ok' stores and answers 200; 'lost' stores and drops the answer;
    'refused' answers 422; 'dropped' stores nothing and drops the answer; 'fault' stores and answers
    500; 'hold' waits for the test. */
type Answer = 'ok' | 'lost' | 'refused' | 'dropped' | 'fault'
let answers: (i: number) => Answer | 'hold'
let held: ((a: Answer) => void)[]
let saves: SaveBody[]
let monthReads: number
let readFails: boolean
let sends: number
/** While true, a month read is answered only when the test releases it (with what was stored when it
    was asked). */
let holdReads: boolean
let heldReads: (() => void)[]

function json(body: unknown, status = 200) {
  return { ok: status >= 200 && status < 300, status, headers: new Headers(), json: async () => body, text: async () => JSON.stringify(body) }
}

beforeEach(() => {
  stored = 8
  saves = []
  held = []
  monthReads = 0
  readFails = false
  sends = 0
  holdReads = false
  heldReads = []
  answers = () => 'ok'
  localStorage.clear()
  storeTestLogin()
  mockFetch.mockReset()
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    const method = init?.method ?? 'GET'
    if (url.includes('/api/skema/emp001/month')) {
      monthReads++
      if (readFails && monthReads > 1) throw new TypeError('Failed to fetch')
      const answer = json(makeMonth(Number(new URL(url, 'http://x').searchParams.get('month') ?? 3)))
      if (holdReads) return new Promise((r) => heldReads.push(() => r(answer)))
      return answer
    }
    if (url.includes('/api/approval/send') && method === 'POST') {
      sends++
      return json({ periodId: 'p', status: 'EMPLOYEE_APPROVED' })
    }
    if (url.includes('/api/skema/emp001/save') && method === 'POST') {
      const body = JSON.parse(String(init?.body)) as SaveBody
      const i = saves.push(body) - 1
      const finish = (a: Answer) => {
        if (a === 'refused') return json({ error: 'nope' }, 422)
        if (a === 'dropped') throw new TypeError('Failed to fetch')
        stored = posted(body) ?? undefined
        if (a === 'lost') throw new TypeError('Failed to fetch')
        if (a === 'fault') return json({ error: 'boom' }, 500)
        return json({})
      }
      const d = answers(i)
      if (d !== 'hold') return finish(d)
      return new Promise<Answer>((r) => held.push(r)).then(finish)
    }
    if (url.includes('/api/compliance/')) return json({ ruleId: 'EU_WTD', employeeId: 'emp001', success: true, violations: [], warnings: [] })
    if (url.includes('/api/balance/')) return json({ entitlements: [] })
    return json({})
  })
})
// A test that fails while it holds the page lock must not leave the next one locked.
const releases: (() => void)[] = []
afterEach(() => { act(() => { while (releases.length) releases.pop()!() }); vi.useRealTimers() })
const takeLock = () => { let release!: () => void; act(() => { release = lock() }); releases.push(release); return release }

async function renderLoaded() {
  const page = renderWithCalendar('2026-03-15', <MemoryRouter initialEntries={['/x?year=2026&month=3']}><SkemaPage /></MemoryRouter>)
  await screen.findByLabelText('Drift & support dag 10')
  vi.useFakeTimers()
  return page
}
const advance = async (ms: number) => { await act(async () => { await vi.advanceTimersByTimeAsync(ms) }) }
const cell = () => screen.getByLabelText('Drift & support dag 10') as HTMLInputElement

/** Key by key: each prefix of `text` is one change event. */
function keys(input: HTMLInputElement, text: string) {
  for (let i = 1; i <= text.length; i++) fireEvent.change(input, { target: { value: text.slice(0, i) } })
}
function enter(input: HTMLInputElement) {
  fireEvent.focus(input)
  fireEvent.change(input, { target: { value: '' } })
}
/** "7", pause past the autosave, ":" , then leave. */
async function sevenThenColon(input: () => HTMLInputElement) {
  enter(input())
  fireEvent.change(input(), { target: { value: '7' } })
  await advance(1100)
  fireEvent.change(input(), { target: { value: '7:' } })
  fireEvent.blur(input())
  await advance(1100)
}
const approve = async () => {
  fireEvent.click(screen.getByRole('button', { name: 'Godkend måned' }))
  await advance(1000)
}
async function openPanel() {
  fireEvent.click(screen.getByRole('button', { name: `Registrér arbejdstid ${DAY}` }))
  return screen.getByRole('dialog')
}

describe('AC-2: leaving an unreadable hours field saves the earlier value again', () => {
  it('grid: posts 7, then 8 again; the typed text stays marked', async () => {
    await renderLoaded()
    await sevenThenColon(cell)
    expect(saves.map(posted)).toEqual([7, 8])
    expect(stored).toBe(8)
    expect(cell().value).toBe('7:')
    expect(cell()).toHaveAttribute('aria-invalid', 'true')
  })

  it('day panel: posts 7, then 8 again', async () => {
    await renderLoaded()
    const panel = await openPanel()
    await sevenThenColon(() => within(panel).getByLabelText('Drift & support') as HTMLInputElement)
    expect(saves.map(posted)).toEqual([7, 8])
    expect(stored).toBe(8)
  })

  it('"7.30" key by key restores the value from before the field, not the last one passed on', async () => {
    await renderLoaded()
    enter(cell())
    keys(cell(), '7.3')
    await advance(1100)
    fireEvent.change(cell(), { target: { value: '7.30' } })
    fireEvent.blur(cell())
    await advance(1100)
    expect(saves.map(posted)).toEqual([7.3, 8])
  })

  it('an empty cell restores to empty (a removal)', async () => {
    stored = undefined
    await renderLoaded()
    await sevenThenColon(cell)
    expect(saves.map(posted)).toEqual([7, null])
  })

  it('the restoring save waits for the first one, also when it is slow (past the 15-second queue bound)', async () => {
    answers = (i) => (i === 0 ? 'hold' : 'ok')
    await renderLoaded()
    await sevenThenColon(cell)
    await advance(40_000)
    expect(saves.map(posted)).toEqual([7])
    await act(async () => { held[0]('ok') })
    await advance(100)
    expect(saves.map(posted)).toEqual([7, 8])
    expect(stored).toBe(8)
  })

  it('closing the day panel with Escape, the field never left, still restores', async () => {
    await renderLoaded()
    const panel = await openPanel()
    const field = within(panel).getByLabelText('Drift & support') as HTMLInputElement
    enter(field)
    fireEvent.change(field, { target: { value: '7' } })
    await advance(1100)
    fireEvent.change(field, { target: { value: '7:' } })
    fireEvent.keyDown(panel, { key: 'Escape' })
    expect(screen.queryByRole('dialog')).toBeNull()
    await advance(1100)
    expect(saves.map(posted)).toEqual([7, 8])
  })
})

describe('AC-3: a refused or lost restore', () => {
  it('refused: the cell shows the stored value and an error that stays', async () => {
    answers = (i) => (i === 1 ? 'refused' : 'ok')
    await renderLoaded()
    await sevenThenColon(cell)
    expect(cell().value).toBe('7')
    expect(screen.getByText(/Den tidligere værdi kunne ikke gemmes igen/)).toBeInTheDocument()
    // It stays through a later save of another cell.
    const other = screen.getByLabelText('Drift & support dag 11') as HTMLInputElement
    enter(other)
    fireEvent.change(other, { target: { value: '1' } })
    fireEvent.blur(other)
    await advance(1100)
    expect(screen.getByText(/Den tidligere værdi kunne ikke gemmes igen/)).toBeInTheDocument()
  })

  it('(a) the first answer is lost: the month is read back and the cell shows what the server holds', async () => {
    answers = (i) => (i === 0 ? 'lost' : 'ok')
    await renderLoaded()
    const before = monthReads
    await sevenThenColon(cell)
    expect(monthReads).toBeGreaterThan(before)
    expect(stored).toBe(8)
    expect(cell()).toHaveAttribute('aria-invalid', 'true')
    fireEvent.focus(cell())
    fireEvent.change(cell(), { target: { value: '' } })
    expect(screen.queryByText(/Den gemte værdi kendes ikke/)).toBeNull()
  })

  it('(b) the restoring answer is lost: read back, the cell shows the server value', async () => {
    answers = (i) => (i === 1 ? 'lost' : 'ok')
    await renderLoaded()
    const before = monthReads
    await sevenThenColon(cell)
    expect(monthReads).toBeGreaterThan(before)
    expect(saves).toHaveLength(2) // not sent again behind the person's back
    expect(total()).toBe('8')
    expect(screen.queryByText(/Den gemte værdi kendes ikke/)).toBeNull()
    expect(screen.queryByText(/Den tidligere værdi kunne ikke gemmes igen/)).toBeNull()
  })

  it('read-back fails too: an error and no guess; "Godkend måned" is stopped until it is read', async () => {
    answers = (i) => (i === 1 ? 'lost' : 'ok')
    readFails = true
    await renderLoaded()
    await sevenThenColon(cell)
    expect(screen.getByText(/Den gemte værdi kendes ikke/)).toBeInTheDocument()
    fireEvent.focus(cell())
    expect(cell().value).toBe('')
    fireEvent.blur(cell())
    await approve()
    expect(sends).toBe(0)
    expect(screen.getByText(/Måneden blev ikke sendt til godkendelse/)).toBeInTheDocument()

    readFails = false
    fireEvent.click(screen.getByRole('button', { name: 'Læs igen' }))
    await advance(100)
    expect(screen.queryByText(/Den gemte værdi kendes ikke/)).toBeNull()
    expect(cell().value).toBe('8')
    await approve()
    expect(sends).toBe(1)
  })
})

describe('"Godkend måned" and an hours cell that is not settled', () => {
  it('stopped while a cell is unreadable, even when nothing was passed on', async () => {
    await renderLoaded()
    enter(cell())
    fireEvent.change(cell(), { target: { value: 'x' } })
    fireEvent.blur(cell())
    await approve()
    expect(sends).toBe(0)
    expect(screen.getByText(/Måneden blev ikke sendt til godkendelse/)).toBeInTheDocument()
  })

  // Fable W4 (b), Codex W9: a readable value replaces the text, so only the unanswered save can stop the
  // second press (the first is stopped by the flush's own timeout).
  it('stopped while the restoring save is unanswered, also on the next press', async () => {
    answers = (i) => (i === 1 ? 'hold' : 'ok')
    await renderLoaded()
    await sevenThenColon(cell)
    enter(cell())
    fireEvent.change(cell(), { target: { value: '6' } })
    fireEvent.blur(cell())
    await advance(1100) // the new value is queued, behind the restore
    await approve()
    await advance(16_000)
    await approve()
    expect(sends).toBe(0)
    expect(screen.getByText(/Måneden blev ikke sendt til godkendelse/)).toBeInTheDocument()
  })

  it('not stopped once the text is replaced by a readable value', async () => {
    await renderLoaded()
    await sevenThenColon(cell)
    enter(cell())
    fireEvent.change(cell(), { target: { value: '6' } })
    fireEvent.blur(cell())
    await approve()
    expect(sends).toBe(1)
  })
})

describe('the grid and the day panel hold the same cell', () => {
  it('the grid keeps its marked text, the panel shows the stored value; a value typed in the panel ends the grid text', async () => {
    await renderLoaded()
    enter(cell())
    fireEvent.change(cell(), { target: { value: 'x' } })
    fireEvent.blur(cell())
    await advance(100)
    const panel = await openPanel()
    const field = within(panel).getByLabelText('Drift & support') as HTMLInputElement
    expect(field.value).toBe('8')
    expect(cell().value).toBe('x')
    enter(field)
    fireEvent.change(field, { target: { value: '8' } }) // the same number as stored
    fireEvent.blur(field)
    await advance(100)
    expect(cell().value).toBe('8')
    expect(cell()).not.toHaveAttribute('aria-invalid')
  })
})

/** The 10th's "I alt" cell, the row's sum and the month's total. */
const totalRow = () => (screen.getByText('I alt').closest('tr') as HTMLTableRowElement).cells
const total = () => totalRow()[10].textContent
const unknownText = () => screen.queryByText(/Den gemte værdi kendes ikke/)
function type(input: HTMLInputElement, value: string) {
  enter(input)
  fireEvent.change(input, { target: { value } })
  fireEvent.blur(input)
}

describe('Step 5a: a cell with a write still out is not settled', () => {
  // Codex B1 (Fable W2).
  it('"Læs igen" and the flush timeout do not settle it while the restoring save is out', async () => {
    answers = (i) => (i === 1 ? 'hold' : 'ok')
    await renderLoaded()
    await sevenThenColon(cell)
    await advance(16_000)
    await approve()
    await advance(16_000)
    const again = screen.queryByRole('button', { name: 'Læs igen' })
    if (again) fireEvent.click(again)
    await advance(100)
    expect(screen.getByText(/En ændring er stadig på vej/)).toBeInTheDocument()
    await approve()
    expect(sends).toBe(0)
    await act(async () => { held[0]('ok') })
    await advance(100)
    expect(unknownText()).toBeNull()
    await approve()
    expect(sends).toBe(1)
  })

  // Codex B2.
  it('the restoring save waits for every earlier save of the cell, not only the newest', async () => {
    answers = (i) => (i === 0 ? 'hold' : 'ok')
    await renderLoaded()
    enter(cell())
    keys(cell(), '7')
    await advance(1100)
    fireEvent.change(cell(), { target: { value: '7.3' } })
    await advance(17_000) // past the queue bound: 7.3 is sent and stored while 7 hangs
    expect(saves.map(posted)).toEqual([7, 7.3])
    fireEvent.change(cell(), { target: { value: '7.30' } })
    fireEvent.blur(cell())
    await advance(17_000)
    expect(saves.map(posted)).toEqual([7, 7.3])
    await act(async () => { held[0]('ok') })
    await advance(100)
    expect(saves.map(posted)).toEqual([7, 7.3, 8])
    expect(stored).toBe(8)
  })

  // Codex B3.
  it('a failed older save is not sent again behind a restore that was refused', async () => {
    answers = (i) => (i === 0 ? 'hold' : i === 1 ? 'refused' : 'ok')
    await renderLoaded()
    await sevenThenColon(cell)
    await act(async () => { held[0]('lost') })
    await advance(1100)
    expect(cell().value).toBe('7')
    expect(screen.getByText(/Den tidligere værdi kunne ikke gemmes igen/)).toBeInTheDocument()
    await approve()
    expect(saves.map(posted)).toEqual([7, 8])
  })

  // Found while building the record: an older save answered after a newer one may be what is stored.
  it('an older save answered after a newer one is read back', async () => {
    answers = (i) => (i === 0 ? 'hold' : 'ok')
    await renderLoaded()
    type(cell(), '7')
    await advance(1100)
    type(cell(), '6')
    await advance(17_000)
    expect(saves.map(posted)).toEqual([7, 6])
    await act(async () => { held[0]('ok') }) // the server stores 7 last
    await advance(100)
    expect(cell().value).toBe('7')
    expect(replacedText()).not.toBeNull()
  })

  // Fable W3.
  it("an earlier restore's 15-second timer does nothing to a later one", async () => {
    answers = (i) => (i === 4 ? 'hold' : 'ok')
    await renderLoaded()
    await sevenThenColon(cell) // restore 1 at about 1.1 s
    await advance(10_800)
    type(cell(), '6')
    await advance(1100)
    enter(cell())
    fireEvent.change(cell(), { target: { value: '5' } })
    await advance(1100)
    fireEvent.change(cell(), { target: { value: '5:' } })
    fireEvent.blur(cell()) // restore 2, held
    await advance(2500) // past restore 1's 15 seconds
    expect(saves).toHaveLength(5)
    expect(unknownText()).toBeNull()
    expect(cell().value).toBe('5:')
    await approve()
    expect(sends).toBe(0)
  })

  // Ruling 92: after a lost save only a read says what is stored, also when the retry is answered 200.
  it('a lost save is read back after its retry', async () => {
    answers = (i) => (i === 0 ? 'lost' : 'ok')
    await renderLoaded()
    type(cell(), '7')
    await advance(1100)
    const before = monthReads
    type(cell(), '6')
    await advance(1100)
    expect(monthReads).toBeGreaterThan(before)
    expect(cell().value).toBe('6')
    expect(unknownText()).toBeNull()
    await approve()
    expect(sends).toBe(1)
  })

  // Fable N3.
  it('a good read-back takes the "Ikke gemt" alert with it', async () => {
    answers = (i) => (i === 1 ? 'lost' : 'ok')
    await renderLoaded()
    await sevenThenColon(cell)
    expect(screen.queryByText(/ikke gemt|uvist/)).toBeNull()
  })

  // Codex W9: a lost restore the server never stored: the server's value is what is shown.
  it('a restoring save that is lost and not stored shows the server value', async () => {
    answers = (i) => (i === 1 ? 'dropped' : 'ok')
    await renderLoaded()
    await sevenThenColon(cell)
    expect(cell().value).toBe('7')
    expect(screen.getByText(/Den tidligere værdi kunne ikke gemmes igen/)).toBeInTheDocument()
  })
})

describe('Step 5a: leaving without a blur settles the field', () => {
  async function sevenColonNoBlur(input: () => HTMLInputElement) {
    enter(input())
    fireEvent.change(input(), { target: { value: '7' } })
    await advance(1100)
    fireEvent.change(input(), { target: { value: '7:' } })
  }

  // Codex B4: the browser's Back unmounts the page.
  it('unmount restores', async () => {
    const page = await renderLoaded()
    await sevenColonNoBlur(cell)
    page.unmount()
    await advance(1100)
    expect(saves.map(posted)).toEqual([7, 8])
  })

  // Codex B4: a renewal or "Log ud" takes the page lock.
  it('a page lock restores, and the text stays marked', async () => {
    await renderLoaded()
    await sevenColonNoBlur(cell)
    const release = takeLock()
    await advance(1100)
    expect(saves.map(posted)).toEqual([7, 8])
    act(() => release())
    expect(cell().value).toBe('7:')
    expect(cell()).toHaveAttribute('aria-invalid', 'true')
  })

  it('a page lock restores the panel field too', async () => {
    await renderLoaded()
    const panel = await openPanel()
    await sevenColonNoBlur(() => within(panel).getByLabelText('Drift & support') as HTMLInputElement)
    const release = takeLock()
    await advance(1100)
    expect(saves.map(posted)).toEqual([7, 8])
    act(() => release())
  })
})

describe('Step 5a: unreadable text typed in the day panel', () => {
  // Codex W8.
  it('stops "Godkend måned" while the panel is open', async () => {
    await renderLoaded()
    const panel = await openPanel()
    const field = within(panel).getByLabelText('Drift & support') as HTMLInputElement
    fireEvent.focus(field)
    fireEvent.change(field, { target: { value: 'x' } })
    fireEvent.blur(field)
    fireEvent.click(screen.getByRole('button', { name: 'Godkend måned', hidden: true }))
    await advance(1000)
    expect(sends).toBe(0)
  })

  // Fable N2.
  it('is in the grid once the panel is closed, and still stops it', async () => {
    await renderLoaded()
    const panel = await openPanel()
    const field = within(panel).getByLabelText('Drift & support') as HTMLInputElement
    fireEvent.focus(field)
    fireEvent.change(field, { target: { value: 'x' } })
    fireEvent.keyDown(panel, { key: 'Escape' })
    await advance(100)
    expect(cell().value).toBe('x')
    expect(cell()).toHaveAttribute('aria-invalid', 'true')
    await approve()
    expect(sends).toBe(0)
  })
})

describe('Step 5a: what rests on an unknown value is shown as unknown', () => {
  // Codex W7, Fable N1.
  it('sums and ticks of its day and row are "?", and the panel does not say what is left', async () => {
    answers = (i) => (i === 1 ? 'lost' : 'ok')
    readFails = true
    await renderLoaded()
    expect(screen.getByText('Denne måned', { exact: false }).textContent).not.toBe('Denne måned —')
    await sevenThenColon(cell)
    expect(total()).toBe('?')
    expect(totalRow()[totalRow().length - 1].textContent).toBe('?')
    const driftRow = (cell().closest('tr') as HTMLTableRowElement).cells
    expect(driftRow[driftRow.length - 1].textContent).toBe('?')
    expect(screen.getByRole('button', { name: `Registrér arbejdstid ${DAY}` }).textContent).toBe('?')
    expect(screen.getByText('Denne måned', { exact: false }).textContent).toBe('Denne måned —') // the flex card
    const panel = await openPanel()
    expect(within(panel).getByText('Resterende at fordele').parentElement).toHaveTextContent('Resterende at fordeleUkendt')
  })
})

describe('Step 5a: the login', () => {
  // Codex B6.
  it('with no login stored nothing is sent', async () => {
    localStorage.clear()
    await renderLoaded()
    type(cell(), '7')
    await advance(1100)
    expect(saves).toHaveLength(0)
  })

  // Fable W1.
  it('a page whose login is gone says so when it would have saved', async () => {
    await renderLoaded()
    localStorage.clear()
    type(cell(), '7')
    await advance(1100)
    expect(screen.getByText(/du er ikke længere logget ind/)).toBeInTheDocument()
  })

  it('and when the month is sent', async () => {
    await renderLoaded()
    storeTestLogin('emp002')
    await approve()
    expect(sends).toBe(0)
    expect(screen.getByText(/du er ikke længere logget ind/)).toBeInTheDocument()
  })
})

const approveTwice = async () => {
  await approve()
  await advance(16_000)
  await approve()
  await advance(16_000)
}
const replacedText = () => screen.queryByText(/Der er gemt en anden værdi, end feltet viste/)
const next = async (label: 'Forrige' | 'Næste') => {
  fireEvent.click(screen.getByRole('button', { name: new RegExp(label) }))
  await advance(16_000)
}

describe('Step 5a cycle 2: a cell whose stored value must be read is unknown', () => {
  // Codex c2-1, Fable c2 B1: the read-back is pending.
  it('while the read-back is unanswered: shown as unknown, approval stopped; after 15 s "Læs igen"', async () => {
    answers = (i) => (i === 1 ? 'refused' : 'ok')
    await renderLoaded()
    holdReads = true
    await sevenThenColon(cell)
    expect(total()).toBe('?')
    await approveTwice()
    expect(sends).toBe(0)
    holdReads = false
    fireEvent.click(screen.getByRole('button', { name: 'Læs igen' }))
    await advance(100)
    expect(cell().value).toBe('7')
    expect(total()).toBe('7')
  })

  // The read-back's own limit: without it the save it belongs to never ends.
  it('a read-back that never answers does not hold up "Godkend måned" once the value has been read', async () => {
    answers = (i) => (i === 1 ? 'refused' : 'ok')
    await renderLoaded()
    holdReads = true
    await sevenThenColon(cell)
    await advance(16_000)
    holdReads = false
    fireEvent.click(screen.getByRole('button', { name: 'Læs igen' }))
    await advance(100)
    await approve()
    expect(sends).toBe(1)
  })

  // Fable c2 B1, the concrete case: the older save lands while its read-back hangs.
  it('a late older save: not settled until the month has been read', async () => {
    answers = (i) => (i === 0 ? 'hold' : 'ok')
    await renderLoaded()
    type(cell(), '7')
    await advance(1100)
    type(cell(), '6')
    await advance(17_000)
    await approve()
    await advance(16_000)
    holdReads = true
    await act(async () => { held[0]('ok') })
    await advance(100)
    expect(total()).toBe('?')
    await approve()
    expect(sends).toBe(0)
  })

  // Codex c2-1: a lost save waits to be sent again.
  it('a lost save is unknown at once and keeps the typed value; "Læs igen" sends what waits and reads', async () => {
    answers = (i) => (i === 0 ? 'dropped' : 'ok')
    await renderLoaded()
    type(cell(), '7')
    await advance(1100)
    expect(total()).toBe('?')
    expect(cell().value).toBe('7')
    expect(screen.getByText(/Dine timer er måske ikke gemt/)).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Læs igen' }))
    await advance(1100)
    expect(saves.map(posted)).toEqual([7, 7])
    expect(stored).toBe(7)
    expect(cell().value).toBe('7')
    expect(unknownText()).toBeNull()
    expect(screen.queryByText(/måske ikke gemt/)).toBeNull()
  })
})

describe('Step 5a cycle 2: the order of two writes out is not proved', () => {
  // Codex c2-2, first sequence.
  it('a newer save refused, the older stored afterwards: the stored value is shown and approved', async () => {
    answers = (i) => (i === 0 ? 'hold' : i === 1 ? 'refused' : 'ok')
    await renderLoaded()
    type(cell(), '7')
    await advance(1100)
    type(cell(), '6')
    await advance(17_000)
    expect(cell().value).toBe('8')
    await act(async () => { held[0]('ok') })
    await advance(100)
    expect(stored).toBe(7)
    expect(cell().value).toBe('7')
    expect(replacedText()).not.toBeNull() // Fable c2 W2
    await approve()
    expect(sends).toBe(1)
  })

  // Codex c2-2, second sequence: the month was loaded again while the write was out.
  it('a save answered after its month was left and loaded again is read back', async () => {
    answers = (i) => (i === 0 ? 'hold' : 'ok')
    await renderLoaded()
    type(cell(), '7')
    await advance(1100)
    await next('Forrige')
    await next('Næste')
    expect(cell().value).toBe('8')
    await approve()
    await advance(16_000)
    expect(sends).toBe(0)
    await act(async () => { held[0]('ok') })
    await advance(100)
    expect(stored).toBe(7)
    expect(cell().value).toBe('7')
    expect(replacedText()).not.toBeNull()
    await approve()
    expect(sends).toBe(1)
  })

  // What was answered before a month is asked for is in the answer: no cell is read again.
  it('a reload after an answered save reads no cell of its own', async () => {
    await renderLoaded()
    type(cell(), '7')
    await advance(1100)
    const before = monthReads
    await next('Forrige')
    await next('Næste')
    expect(monthReads).toBe(before + 2)
    expect(cell().value).toBe('7')
  })

  it('another month without a blur restores too', async () => {
    await renderLoaded()
    enter(cell())
    fireEvent.change(cell(), { target: { value: '7' } })
    await advance(1100)
    fireEvent.change(cell(), { target: { value: '7:' } })
    await next('Forrige')
    expect(saves.map(posted)).toEqual([7, 8])
  })
})

describe('Step 5a cycle 2: a page lock reaches the day panel', () => {
  // Codex c2-4.
  it('nothing can be typed into the panel while the page is locked', async () => {
    await renderLoaded()
    const panel = await openPanel()
    takeLock()
    const field = within(panel).getByLabelText('Drift & support') as HTMLInputElement
    expect(field).toHaveAttribute('readonly')
    expect(within(panel).getByLabelText('Fra')).toHaveAttribute('readonly')
    expect(within(panel).getByRole('button', { name: '+ Tilføj periode' })).toBeDisabled()
    enter(field)
    fireEvent.change(field, { target: { value: '7' } })
    await advance(1100)
    expect(saves).toHaveLength(0)
    expect(field.value).toBe('8')
  })
})

describe('Step 5a cycle 2: the stop says which cells and what to do', () => {
  // Fable c2 W1, Codex c2-5.
  it('names the cell and says to reload if it does not pass', async () => {
    answers = (i) => (i === 0 ? 'hold' : 'ok')
    await renderLoaded()
    type(cell(), '7')
    await advance(1100)
    await approveTwice()
    expect(sends).toBe(0)
    expect(screen.getByText(/Måneden blev ikke sendt til godkendelse/).textContent).toContain(
      'det vides endnu ikke, hvad der er gemt i: Drift & support 10. marts. Genindlæs siden, hvis det ikke går over.',
    )
  })

  it('the unknown alert says it too while a save is out', async () => {
    answers = (i) => (i === 1 ? 'hold' : 'ok')
    await renderLoaded()
    await sevenThenColon(cell)
    await advance(16_000)
    expect(unknownText()!.textContent).toContain('En ændring er stadig på vej. Genindlæs siden, hvis det ikke går over.')
  })
})

// A typed value waiting to be sent again is the person's own work, not a guess: it stays in its
// field, marked as not confirmed, while everything that rests on the stored value is unknown.
describe('a typed value that waits to be sent again', () => {
  const NOT_SAVED = 'Drift & support 10. marts: Dine timer er måske ikke gemt. De sendes igen, når du trykker »Læs igen«, »Godkend måned« eller retter timer i et felt.'

  it('stays in the grid and the panel, marked, with sums unknown; "Læs igen" sends it and clears the mark', async () => {
    answers = (i) => (i === 0 ? 'dropped' : 'ok')
    await renderLoaded()
    type(cell(), '7')
    await advance(1100)
    expect(cell().value).toBe('7')
    expect(cell()).toHaveAttribute('aria-invalid', 'true')
    expect(cell().title).toBe('Ikke bekræftet: dine timer er måske ikke gemt')
    expect(total()).toBe('?')
    expect(unknownText()).toBeNull()
    expect(screen.getByText(/Dine timer er måske ikke gemt/).textContent).toContain(NOT_SAVED)
    const panel = await openPanel()
    const field = within(panel).getByLabelText('Drift & support') as HTMLInputElement
    expect(field.value).toBe('7')
    expect(field).toHaveAttribute('aria-invalid', 'true')
    expect(field.title).toBe('Ikke bekræftet: dine timer er måske ikke gemt')
    expect(within(panel).getByText('Resterende at fordele').parentElement).toHaveTextContent('Resterende at fordeleUkendt')
    fireEvent.keyDown(panel, { key: 'Escape' })
    const release = takeLock() // a locked page shows the same value, with the mark in words
    expect(screen.getByTitle('Ikke bekræftet: dine timer er måske ikke gemt')).toHaveTextContent('7 (ikke bekræftet)')
    act(() => release())
    fireEvent.click(screen.getByRole('button', { name: 'Læs igen' }))
    await advance(1100)
    expect(saves.map(posted)).toEqual([7, 7])
    expect(cell().value).toBe('7')
    expect(cell()).not.toHaveAttribute('aria-invalid')
    expect(total()).toBe('7')
    expect(screen.queryByText(/måske ikke gemt/)).toBeNull()
  })

  it('a lost restore stays empty', async () => {
    answers = (i) => (i === 1 ? 'dropped' : 'ok')
    await renderLoaded()
    holdReads = true
    await sevenThenColon(cell)
    expect(total()).toBe('?')
    expect(unknownText()).not.toBeNull()
    expect(screen.queryByText(/måske ikke gemt/)).toBeNull()
    // The grid keeps the unread text; the panel has none, so it shows what lies under it.
    const panel = await openPanel()
    expect((within(panel).getByLabelText('Drift & support') as HTMLInputElement).value).toBe('')
  })

  it('a 500 may have stored the value: it is marked, and read before the month is approved', async () => {
    answers = (i) => (i === 0 ? 'fault' : 'ok')
    await renderLoaded()
    type(cell(), '7')
    await advance(1100)
    expect(stored).toBe(7)
    expect(cell().value).toBe('7')
    expect(cell().title).toBe('Ikke bekræftet: dine timer er måske ikke gemt')
    expect(total()).toBe('?')
    holdReads = true
    await approve()
    expect(saves.map(posted)).toEqual([7, 7])
    expect(sends).toBe(0)
    expect(heldReads).toHaveLength(1)
    holdReads = false
    await act(async () => { heldReads[0]() })
    await advance(100)
    expect(sends).toBe(1)
  })

  // Codex c3-2: the write that fails is from before the month was loaded again; the newer value is
  // the person's all the same.
  it('typed again while the older save from before a reload is still out, then lost: shown, marked', async () => {
    answers = (i) => (i === 0 ? 'hold' : 'ok')
    await renderLoaded()
    type(cell(), '7')
    await advance(1100)
    await next('Næste')
    await next('Forrige')
    expect(cell().value).toBe('8')
    type(cell(), '6')
    await act(async () => { held[0]('dropped') })
    await advance(10)
    expect(saves.map(posted)).toEqual([7])
    expect(cell().value).toBe('6')
    expect(cell().title).toBe('Ikke bekræftet: dine timer er måske ikke gemt')
  })
})

describe('a month that is no longer shown', () => {
  const logOutWarns = async () => {
    let flushed!: Awaited<ReturnType<typeof flushAndLock>>
    await act(async () => { const p = flushAndLock(); await vi.advanceTimersByTimeAsync(20_000); flushed = await p })
    flushed.release()
    return flushed.answer
  }

  it('its read-back settles the cell also when it answers after the next month is loaded', async () => {
    answers = (i) => (i === 0 ? 'dropped' : 'ok')
    await renderLoaded()
    type(cell(), '7')
    await advance(1100)
    holdReads = true
    fireEvent.click(screen.getByRole('button', { name: 'Læs igen' })) // the retry is answered; its read is held
    await advance(100)
    holdReads = false
    fireEvent.click(screen.getByRole('button', { name: /Næste/ }))
    await advance(2000)
    expect(heldReads).toHaveLength(1)
    await act(async () => { heldReads[0]() })
    await advance(100)
    expect((await logOutWarns()).outcome).toBe('saved')
  })

  it('a retry answered after the next month is loaded is read back too', async () => {
    answers = (i) => (i === 0 ? 'dropped' : i === 1 ? 'hold' : 'ok')
    await renderLoaded()
    type(cell(), '7')
    await advance(1100)
    fireEvent.click(screen.getByRole('button', { name: /Næste/ }))
    await advance(20_000)
    await act(async () => { held[0]('ok') })
    await advance(100)
    expect((await logOutWarns()).outcome).toBe('saved')
  })
})

// S153 ruling 2 — "Godkend måned" sends what was on screen at the press, or nothing: a refusal or a
// read that changes a value during the approval stops it, and the next press sends.
describe('"Godkend måned" and a value changed while it was being sent', () => {
  const stopped = () => screen.queryByText(/Måneden blev ikke sendt til godkendelse/)?.parentElement?.textContent ?? ''

  async function thenTheNextPressSends() {
    expect(sends).toBe(0)
    expect(stopped()).toContain('Drift & support 10. marts')
    await approve()
    expect(sends).toBe(1)
  }

  it('a save refused during the approval', async () => {
    answers = (i) => (i === 0 ? 'refused' : 'ok')
    await renderLoaded()
    type(cell(), '6')
    await approve()
    expect(cell().value).toBe('8')
    await thenTheNextPressSends()
  })

  /** Two saves out at once, then "Godkend måned"; `last` is the one the server stores last. */
  async function twoOutThenApprove(first: 0 | 1, last: 0 | 1) {
    answers = (i) => (i < 2 ? 'hold' : 'ok')
    await renderLoaded()
    type(cell(), '7')
    await advance(1100)
    type(cell(), '6')
    await advance(17_000)
    await approve()
    await act(async () => { held[first]('ok') })
    await act(async () => { held[last]('ok') })
    await advance(1000)
  }

  it('a read during the approval that shows another value', async () => {
    await twoOutThenApprove(1, 0)
    expect(cell().value).toBe('7')
    await thenTheNextPressSends()
  })

  it('a read during the approval that confirms the value shown stops nothing', async () => {
    await twoOutThenApprove(0, 1)
    expect(cell().value).toBe('6')
    expect(sends).toBe(1)
  })

  // A page that is gone never renders again: what the refusal puts back is seen only at once.
  it('a page that was left, its save then refused, sends nothing', async () => {
    answers = (i) => (i === 0 ? 'hold' : 'ok')
    const page = await renderLoaded()
    type(cell(), '6')
    await approve()
    page.unmount()
    await act(async () => { held[0]('refused') })
    await advance(1000)
    expect(sends).toBe(0)
  })

  it('a save that failed during the approval stops it, though the value shown is the one stored', async () => {
    answers = (i) => (i === 0 ? 'hold' : 'ok')
    await renderLoaded()
    type(cell(), '7')
    await advance(1100)
    type(cell(), '6')
    await advance(17_000)
    await approve()
    await act(async () => { held[0]('dropped') })
    await advance(1000)
    expect(cell().value).toBe('6')
    expect(stored).toBe(6)
    expect(sends).toBe(0)
    await approve()
    expect(sends).toBe(1)
  })

  it('a read after an answered save that never answers: the day is not known, nothing is "not saved"', async () => {
    answers = (i) => (i === 0 ? 'dropped' : 'ok')
    await renderLoaded()
    type(cell(), '7')
    await advance(1100)
    holdReads = true
    await approve()
    await advance(16_000)
    expect(sends).toBe(0)
    expect(stopped()).toContain('det vides endnu ikke, hvad der er gemt i: Drift & support 10. marts')
    expect(screen.queryByText(/inden for 15 sekunder/)).toBeNull()
  })
})
