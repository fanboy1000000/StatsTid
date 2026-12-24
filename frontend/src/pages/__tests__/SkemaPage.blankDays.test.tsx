// S154 TASK-15410-T — the month page's send with blank weekdays (plan PLAN-s154 contracts K1 and K6;
// REF A2, A3; criteria A-15 to A-17). The dialog has its own tests (`BlankDaysDialog.test.tsx`); here
// the page opens it with the server's days, sends the shown dates back once, shows a new refusal, and
// keeps its guards.
//
// Red conditions (S154 RED, on the base): the page has no dialog, so a test fails at
// `findByRole('dialog')` ("Unable to find role"); the unknown and the 409/503 answers fail because the
// server's raw JSON is on screen.
// GUARD (S154 GUARD): passes on the base; its mutation is named beside it.
// Deliberate error M28 ("Send alligevel" posts straight away): the save-in-flight, failed-save and
// other-login cases fail with a second send.
import { MemoryRouter } from 'react-router'
import { act, fireEvent, screen, waitFor, within } from '@testing-library/react'
import { renderWithCalendar } from '../../test/renderWithCalendar'
import { storeTestLogin } from '../../test/login'
import {
  fiveDays,
  fourFridays,
  mixed,
  offFlexScheme,
} from '../../test/blankDaysFixtures'
import { approval, march, marchSummary, FRIDAYS, type Approval } from '../../test/skemaMonthFixtures'
import { MONTH_TOKEN } from '../../test/skemaMonthFixtures'
import { SkemaPage } from '../SkemaPage'
import type { SkemaMonthData } from '../../types'

/** Who the page's login is. */
const login = vi.hoisted(() => ({ employeeId: 'emp001' }))

vi.mock('../../contexts/AuthContext', () => ({
  useAuth: () => ({
    user: { employeeId: login.employeeId, role: 'Employee' },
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

interface Reply {
  status: number
  /** A string is sent as it is; anything else as JSON. */
  body: unknown
}

let monthData: SkemaMonthData
/** Answers to the send routes, in turn. */
let replies: Array<() => Reply | Promise<Reply>>
let saveReply: () => Reply | Promise<Reply>
let sends: { url: string; body: Record<string, unknown> | undefined }[]
let log: string[]
let monthReads: number
/** While true the month read answers 500. */
let monthFails: boolean
/** The month the March read answers with, when it is not March. */
let answerAs: number | undefined
/** While set, the March read waits for it. */
let monthHeld: Promise<void> | undefined

const respond = ({ status, body }: Reply) => {
  const raw = typeof body === 'string' ? body : JSON.stringify(body)
  return {
    ok: status >= 200 && status < 300,
    status,
    headers: new Headers(),
    json: async () => JSON.parse(raw),
    text: async () => raw,
  }
}

const refuse = (body: unknown) => () => ({ status: 422, body })
const sent = () => {
  monthData = { ...monthData, approval: approval('EMPLOYEE_APPROVED', FRIDAYS) }
  return { status: 200, body: { periodId: 'per-1', status: 'EMPLOYEE_APPROVED' } }
}

function deferred() {
  let release: () => void = () => {}
  const wait = new Promise<void>((r) => { release = r })
  return { wait, release: () => release() }
}

beforeEach(() => {
  storeTestLogin()
  monthData = march()
  replies = []
  saveReply = () => ({ status: 200, body: {} })
  sends = []
  log = []
  monthReads = 0
  monthFails = false
  login.employeeId = 'emp001'
  answerAs = undefined
  monthHeld = undefined
  mockFetch.mockReset()
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    const method = init?.method ?? 'GET'
    if (/\/api\/skema\/emp00\d\/month/.test(url)) {
      monthReads++
      if (monthHeld && url.includes('month=3')) await monthHeld
      if (monthFails && url.includes('month=3')) return respond({ status: 500, body: { error: 'boom' } })
      if (answerAs !== undefined && url.includes('month=3')) return respond({ status: 200, body: { ...march(), month: answerAs } })
      return respond({ status: 200, body: url.includes('month=4') ? { ...march(), month: 4, daysInMonth: 30, dailyNorm: [], days: [], workTime: [], minimumRest: [] } : monthData })
    }
    if (url.includes('/summary')) return respond({ status: 200, body: marchSummary })
    if (url.includes('/api/skema/emp001/save')) {
      log.push('save')
      return respond(await saveReply())
    }
    if (method === 'POST' && (url.includes('/api/approval/send') || url.includes('/employee-approve'))) {
      log.push('send')
      sends.push({ url, body: init?.body ? JSON.parse(String(init.body)) : undefined })
      const next = replies.shift()
      return respond(next ? await next() : sent())
    }
    return respond({ status: 200, body: { success: true, violations: [], warnings: [] } })
  })
})

async function load() {
  renderWithCalendar(
    '2026-03-31',
    <MemoryRouter initialEntries={['/tid/registrering?year=2026&month=3']}>
      <SkemaPage />
    </MemoryRouter>,
  )
  await screen.findByText('Drift & support')
}

const press = () => fireEvent.click(screen.getByRole('button', { name: 'Godkend måned' }))

/** Loads the month, presses "Godkend måned" and waits for the dialog. */
async function open(first: () => Reply | Promise<Reply> = refuse(fourFridays)) {
  replies.unshift(first)
  await load()
  press()
  return screen.findByRole('dialog')
}

const clean = (el: Element) => (el.textContent ?? '').replace(/\s+/g, ' ')
const listed = (dialog: HTMLElement) => within(dialog).getAllByRole('listitem').map(clean)
const sendAnyway = () => screen.getByRole('button', { name: 'Send alligevel' })
const settle = () => act(async () => { await new Promise((r) => setTimeout(r, 30)) })

/** Everything the page tells the person: its alerts and its dialog. No JSON, id, date in machine form
    or English sentence may be in it. */
function told() {
  return [...document.querySelectorAll('[role="alert"], [role="dialog"]')].map(clean).join(' | ')
}
function expectDanish() {
  expect(told()).not.toMatch(/[{}"]|per-1|emp001|\d{4}-\d{2}-\d{2}/)
  expect(told()).not.toMatch(/\b(error|failed|cannot|period|concurrently|refresh|retry|unavailable|configuration)\b/i)
}

const FOUR = ['2026-03-06', '2026-03-13', '2026-03-20', '2026-03-27']
const FIVE = ['2026-03-06', '2026-03-13', '2026-03-18', '2026-03-20', '2026-03-27']

describe('S154 RED the page opens the dialog on a blank-day refusal (A-15, A-16)', () => {
  it('the first press sends no dates; the dialog lists the four Fridays and the hours', async () => {
    const dialog = await open()

    expect(sends).toHaveLength(1)
    expect(sends[0].body).toEqual({ employeeId: 'emp001', year: 2026, month: 3, monthToken: MONTH_TOKEN })
    expect(listed(dialog)).toHaveLength(4)
    FRIDAYS.forEach((d, i) => expect(listed(dialog)[i]).toMatch(new RegExp(`\\b${d}\\.`)))
    expect(clean(dialog)).toContain('23,7 timer under din norm')
    expectDanish()
  })

  it('no sentence about hours when the days count none', async () => {
    const dialog = await open(refuse(offFlexScheme))

    expect(listed(dialog)).toHaveLength(2)
    expect(clean(dialog)).not.toMatch(/timer|under din norm/)
  })

  it('a day that cannot be accepted: the dialog is opened without "Send alligevel"', async () => {
    const dialog = await open(refuse(mixed))

    expect(listed(dialog).length).toBeGreaterThanOrEqual(4)
    expect(screen.queryByRole('button', { name: 'Send alligevel' })).toBeNull()
    expectDanish()
  })

  it('"Tilbage" closes and sends nothing; the next press starts again without dates', async () => {
    const dialog = await open()

    fireEvent.click(within(dialog).getByRole('button', { name: 'Tilbage' }))
    await settle()

    expect(screen.queryByRole('dialog')).toBeNull()
    expect(sends).toHaveLength(1)

    replies.push(refuse(fourFridays))
    press()
    await screen.findByRole('dialog')
    expect(sends).toHaveLength(2)
    expect(sends[1].body).toEqual({ employeeId: 'emp001', year: 2026, month: 3, monthToken: MONTH_TOKEN })
  })
})

describe('S154 RED "Send alligevel" (A-15, A-16)', () => {
  it('no period: sends the shown dates once, closes, and reads the month again', async () => {
    await open()
    const reads = monthReads

    fireEvent.click(sendAnyway())

    expect(await screen.findByText('Indsendt')).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(sends).toHaveLength(2)
    expect(sends[1].url).toContain('/api/approval/send')
    expect(sends[1].body).toEqual({ employeeId: 'emp001', year: 2026, month: 3, acknowledgedBlankDays: FOUR, monthToken: MONTH_TOKEN })
    expect(monthReads).toBeGreaterThan(reads)
  })

  it.each(['DRAFT', 'REJECTED', 'SUBMITTED'] as Approval['status'][])(
    'a %s period: the dates go to employee-approve, and the first call carries none',
    async (status) => {
      monthData = march({ approval: approval(status) })
      await open()

      fireEvent.click(sendAnyway())
      await screen.findByText('Indsendt')

      expect(sends.map((s) => s.url.endsWith('/api/approval/per-1/employee-approve'))).toEqual([true, true])
      expect(sends[0].body?.acknowledgedBlankDays).toBeUndefined()
      expect(sends[1].body).toEqual({ acknowledgedBlankDays: FOUR, monthToken: MONTH_TOKEN })
    },
  )

  it('pressed twice while the answer is out: one send, and both buttons are off', async () => {
    const answer = deferred()
    const dialog = await open()
    replies.push(async () => { await answer.wait; return sent() })

    fireEvent.click(sendAnyway())
    await waitFor(() => expect(sends).toHaveLength(2))
    expect(sendAnyway()).toBeDisabled()
    expect(within(dialog).getByRole('button', { name: 'Tilbage' })).toBeDisabled()
    fireEvent.click(sendAnyway())
    await settle()
    expect(sends).toHaveLength(2)

    await act(async () => { answer.release() })
    await screen.findByText('Indsendt')
    expect(sends).toHaveLength(2)
  })
})

describe('S154 RED the page keeps its guards across the dialog (A-17, M28)', () => {
  it('another month chosen while the dialog is open: it closes and nothing is sent', async () => {
    await open()

    // The open dialog hides the page from the accessibility tree, so the button is found by its text.
    fireEvent.click(screen.getByText(/Næste/).closest('button')!)
    await waitFor(() => expect(screen.getByRole('heading', { level: 2, hidden: true })).toHaveTextContent('April 2026'))
    await settle()

    expect(screen.queryByRole('dialog')).toBeNull()
    expect(screen.queryByRole('button', { name: 'Send alligevel' })).toBeNull()
    expect(sends).toHaveLength(1)

    // March's dates do not follow to April.
    replies.push(refuse({ kind: 'allocation', unbalancedDays: [] }))
    press()
    await waitFor(() => expect(sends).toHaveLength(2))
    expect(sends[1].body).toEqual({ employeeId: 'emp001', year: 2026, month: 4, monthToken: MONTH_TOKEN })
  })

  it('a save still out: nothing is sent until it has answered', async () => {
    const save = deferred()
    await open()
    saveReply = async () => { await save.wait; return { status: 200, body: {} } }
    const cell = screen.getByLabelText('Drift & support dag 5')
    fireEvent.change(cell, { target: { value: '2' } })
    fireEvent.blur(cell)

    fireEvent.click(sendAnyway())
    await waitFor(() => expect(log).toContain('save'))
    await settle()
    expect(sends).toHaveLength(1)

    await act(async () => { save.release() })
    // It waits for the save and then sends, or it stops and says so (REF A3).
    await waitFor(() =>
      expect(sends.length === 2 || /blev ikke sendt/.test(told())).toBe(true),
    )
    expect(log.slice(0, 2)).toEqual(['send', 'save'])
    expectDanish()
  })

  it('a save that fails: nothing is sent', async () => {
    await open()
    saveReply = () => ({ status: 500, body: { error: 'boom' } })
    const cell = screen.getByLabelText('Drift & support dag 5')
    fireEvent.change(cell, { target: { value: '2' } })
    fireEvent.blur(cell)

    fireEvent.click(sendAnyway())
    await waitFor(() => expect(log).toContain('save'))
    await settle()

    expect(sends).toHaveLength(1)
    expect(await screen.findByText(
      /^Kunne ikke gemme \(marts 2026\): serveren svarede med en fejl\. Det er uvist, om ændringerne blev gemt\. Det drejer sig om: Drift & support, 5\. marts/,
    )).toBeInTheDocument()
    expect(told()).not.toMatch(/boom/)
  })

  it('another login stored while the dialog is open: nothing is sent', async () => {
    await open()
    storeTestLogin('emp002', 2)

    fireEvent.click(sendAnyway())
    await settle()

    expect(sends).toHaveLength(1)
  })
})

describe('S154 RED the focus comes back to the send button', () => {
  // A browser takes the focus off a button when it is disabled, as "Godkend måned" is while its request
  // is out; jsdom leaves it there. So the test blurs it by hand, by focusing and removing another
  // element (jsdom's blur() does nothing on a disabled button). Without that, a dialog that restores
  // "whatever had the focus when it opened" would pass here and fail in a browser.
  it.each(['Tilbage', 'Escape'])('closed with %s: the focus is on "Godkend måned"', async (how) => {
    const answer = deferred()
    replies.push(async () => { await answer.wait; return refuse(fourFridays)() })
    await load()
    const button = screen.getByRole('button', { name: 'Godkend måned' })
    button.focus()
    expect(button).toHaveFocus()

    fireEvent.click(button)
    await waitFor(() => expect(sends).toHaveLength(1))
    expect(screen.getByRole('button', { name: 'Godkender...' })).toBeDisabled()
    const elsewhere = document.body.appendChild(document.createElement('input'))
    elsewhere.focus()
    elsewhere.remove()
    expect(document.body).toHaveFocus()

    await act(async () => { answer.release() })
    const dialog = await screen.findByRole('dialog')
    if (how === 'Tilbage') fireEvent.click(within(dialog).getByRole('button', { name: 'Tilbage' }))
    else fireEvent.keyDown(document.activeElement ?? dialog, { key: 'Escape' })

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    await waitFor(() => expect(screen.getByRole('button', { name: 'Godkend måned' })).toHaveFocus())
    expect(sends).toHaveLength(1)
  })
})

describe('S154 RED the second answer', () => {
  it('a new blank-day refusal replaces the list, and its dates are the ones sent', async () => {
    await open()
    replies.push(refuse(fiveDays))

    fireEvent.click(sendAnyway())
    await waitFor(() => expect(listed(screen.getByRole('dialog'))).toHaveLength(5))
    expect(screen.getAllByRole('dialog')).toHaveLength(1)
    expect(clean(screen.getByRole('dialog'))).toContain('29,6 timer under din norm')

    await waitFor(() => expect(sendAnyway()).toBeEnabled())
    fireEvent.click(sendAnyway())
    await screen.findByText('Indsendt')

    expect(sends).toHaveLength(3)
    expect(sends[2].body?.acknowledgedBlankDays).toEqual(FIVE)
  })

  it('an allocation refusal closes the dialog and is told on the page', async () => {
    await open()
    replies.push(refuse({ kind: 'allocation', unbalancedDays: [{ date: '2026-03-05', worked: 7.4, allocated: 5, direction: 'under' }] }))

    fireEvent.click(sendAnyway())

    expect(await screen.findByText(/Fordel de resterende 2,4 t på projekter/)).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).toBeNull()
    expectDanish()
  })

  it.each([
    [409, { error: 'Period status changed concurrently; refresh and retry.' }],
    [409, { error: 'Cannot send period with status APPROVED. Only DRAFT, SUBMITTED, or REJECTED periods can be sent.' }],
    [503, { error: 'Agreement configuration unavailable', reason: 'read failed' }],
  ])('a %i: the month is read again and the answer is told in Danish', async (status, body) => {
    await open()
    replies.push(() => {
      monthData = march({ approval: approval('APPROVED') })
      return { status, body }
    })
    const reads = monthReads

    fireEvent.click(sendAnyway())

    await waitFor(() => expect(screen.getByText('Godkendt')).toBeInTheDocument())
    expect(monthReads).toBeGreaterThan(reads)
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    await waitFor(() => expect(screen.queryAllByRole('alert', { hidden: true }).length).toBeGreaterThan(0))
    expectDanish()
    expect(sends).toHaveLength(2)
  })
})

describe('S154 RED a refusal the page does not know', () => {
  it.each([
    ['an unknown body', { kind: 'something-new', error: 'Cannot send this period' }],
    ['not JSON', 'Unprocessable Entity'],
  ])('%s: no dialog, a Danish message, nothing of the answer shown', async (_name, body) => {
    replies.push(refuse(body))
    await load()

    press()

    await waitFor(() => expect(screen.queryAllByRole('alert').length).toBeGreaterThan(0))
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(told()).not.toMatch(/Unprocessable|something-new/)
    expectDanish()
  })
})

describe('S154 GUARD the refusals that are not about blank days', () => {
  // Mutation: the parser's answer is not checked and every 422 opens the dialog.
  it('an allocation refusal opens no dialog', async () => {
    replies.push(refuse({ kind: 'allocation', unbalancedDays: [{ date: '2026-03-06', worked: 3, allocated: 5, direction: 'over' }] }))
    await load()

    press()

    expect(await screen.findByText(/Registrér arbejdstid for de 2 t/)).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).toBeNull()
  })

  // Mutation: the same, or the named message is replaced by the raw body.
  it('unreadable clock times: the server sentence, and no dialog', async () => {
    replies.push(refuse({ error: 'work_time_interval_unreadable', message: 'Arbejdstiden den 5. marts kan ikke læses.' }))
    await load()

    press()

    expect(await screen.findByText(/Arbejdstiden den 5\. marts kan ikke læses\./)).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(told()).not.toContain('work_time_interval_unreadable')
  })
})

// S154 TASK-15410, the implementer's own (not 15410-T's).
// Red conditions (S154 RED): after a send that succeeds the send button is gone and the focus is left
// on the page's body.
describe('S154 RED the focus after a send that succeeds goes to the month status', () => {
  const status = () => screen.getByText('Indsendt').parentElement

  it('after "Send alligevel"', async () => {
    await open()

    fireEvent.click(sendAnyway())
    await screen.findByText('Indsendt')

    await waitFor(() => expect(status()).toHaveFocus())
    expect(screen.queryByRole('dialog')).toBeNull()
  })

  // No dialog. The focus is moved off the disabled button by hand, as in the tests above.
  it('after a first press with no blank days', async () => {
    const answer = deferred()
    replies.push(async () => { await answer.wait; return sent() })
    await load()
    const button = screen.getByRole('button', { name: 'Godkend måned' })
    button.focus()

    fireEvent.click(button)
    await waitFor(() => expect(sends).toHaveLength(1))
    const elsewhere = document.body.appendChild(document.createElement('input'))
    elsewhere.focus()
    elsewhere.remove()

    await act(async () => { answer.release() })

    await waitFor(() => expect(status()).toHaveFocus())
  })
})

// S154 TASK-15410, the implementer's own (not 15410-T's).
// Red conditions (S154 RED): the refusal of a month the person has left is dropped without a word, and
// the month looks as if it may have been sent.
describe('S154 RED a blank-day refusal that arrives after another month was chosen', () => {
  it('opens no dialog, and says that the month was not sent', async () => {
    const answer = deferred()
    replies.push(async () => { await answer.wait; return refuse(fourFridays)() })
    await load()
    press()
    await waitFor(() => expect(sends).toHaveLength(1))
    fireEvent.click(screen.getByRole('button', { name: /Næste/ }))

    await act(async () => { answer.release() })

    expect(await screen.findByText(/marts 2026 blev sendt\. Gå tilbage til marts 2026/)).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).toBeNull()
    expectDanish()
  })
})

// S154 TASK-15410, Step 5a: the implementer's own (not 15410-T's).
// Red conditions (S154 RED): the month still shows "Godkend måned" when the read after a successful
// send fails; a failed save or load shows the server's body; 422 month_outside_employment_period shows
// the general refusal; a dialog closed by a month change says a month was not sent.
describe('S154 RED a send that succeeded, and a month that cannot be read after it', () => {
  const UNREAD = 'Måneden er sendt til godkendelse, men den kunne ikke læses igen.'
  const sentThenUnreadable = () => () => { monthFails = true; return sent() }

  it.each(['first press', 'Send alligevel'])('%s: says it was sent, takes the focus, offers no send, and reads again', async (path) => {
    if (path === 'first press') {
      replies.push(sentThenUnreadable())
      await load()
      const button = screen.getByRole('button', { name: 'Godkend måned' })
      button.focus()
      fireEvent.click(button)
    } else {
      await open()
      replies.push(sentThenUnreadable())
      fireEvent.click(sendAnyway())
    }

    const message = await screen.findByText(UNREAD)
    expect(screen.queryByRole('button', { name: 'Godkend måned' })).toBeNull()
    if (path === 'Send alligevel') await waitFor(() => expect(message).toHaveFocus())

    // Still unreadable: the message and the way to read again stay.
    const reads = monthReads
    fireEvent.click(screen.getByRole('button', { name: 'Læs måneden igen' }))
    await waitFor(() => expect(monthReads).toBeGreaterThan(reads))
    await settle()
    expect(screen.getByText(UNREAD)).toBeInTheDocument()

    monthFails = false
    fireEvent.click(screen.getByRole('button', { name: 'Læs måneden igen' }))
    await screen.findByText('Indsendt')
    expect(screen.queryByText(UNREAD)).toBeNull()
  })

  it('the focus goes to the message after a first press', async () => {
    const answer = deferred()
    replies.push(async () => { await answer.wait; monthFails = true; return sent() })
    await load()
    press()
    await waitFor(() => expect(sends).toHaveLength(1))
    const elsewhere = document.body.appendChild(document.createElement('input'))
    elsewhere.focus()
    elsewhere.remove()

    await act(async () => { answer.release() })

    const message = await screen.findByText(UNREAD)
    await waitFor(() => expect(message).toHaveFocus())
  })
})

describe('S154 RED what a send that is not accepted says', () => {
  const PREFIX = 'Kunne ikke godkende måneden (marts 2026): '
  const UNSURE = 'Det er uvist, om måneden blev sendt til godkendelse (marts 2026): '

  it.each([
    ['409', () => ({ status: 409, body: { error: 'Period status changed concurrently; refresh and retry.' } }),
      PREFIX + 'Måneden blev ikke sendt, fordi dens status er ændret i mellemtiden. Se status på siden, eller indlæs siden igen.'],
    ['503', () => ({ status: 503, body: { error: 'Agreement configuration unavailable' } }),
      PREFIX + 'Serveren kan ikke læse de nødvendige oplysninger lige nu. Prøv igen om lidt.'],
    ['500', () => ({ status: 500, body: { error: 'boom' } }), UNSURE + 'serveren svarede med en fejl.'],
    ['no answer', (): Reply => { throw new TypeError('Failed to fetch') }, UNSURE + 'intet svar fra serveren.'],
    ['403', () => ({ status: 403, body: { error: 'Access denied' } }), PREFIX + 'Du har ikke adgang til at sende måneden.'],
    ['unknown 422', () => ({ status: 422, body: { kind: 'something-new' } }), PREFIX + 'Serveren afviste at sende måneden.'],
    ['month outside employment', () => ({ status: 422, body: { error: 'month_outside_employment_period', kind: 'employment-window', message: 'Måneden ligger uden for ansættelsesperioden og kan ikke sendes til godkendelse.' } }),
      PREFIX + 'Måneden ligger uden for ansættelsesperioden og kan ikke sendes til godkendelse.'],
  ] as [string, () => Reply, string][])('%s', async (_name, reply, sentence) => {
    replies.push(reply)
    await load()

    press()

    expect(await screen.findByText(sentence)).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).toBeNull()
  })

  it('a month changed under an open dialog is not said to be "not sent because you changed month"', async () => {
    await open()

    fireEvent.click(screen.getByText(/Næste/).closest('button')!)
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    await settle()

    expect(screen.queryByText(/du skiftede måned/)).toBeNull()
  })
})

describe('S154 RED a month that cannot be read says so in Danish', () => {
  it('without the server body', async () => {
    monthFails = true
    renderWithCalendar(
      '2026-03-31',
      <MemoryRouter initialEntries={['/tid/registrering?year=2026&month=3']}>
        <SkemaPage />
      </MemoryRouter>,
    )

    expect(await screen.findByText('Kunne ikke indlæse skema. Prøv at genindlæse siden.')).toBeInTheDocument()
    expect(told()).not.toMatch(/boom/)
  })
})

// S154 TASK-15410, Step 5a cycle 2: the implementer's own.
describe('S154 the mark "sent, but not read"', () => {
  const UNREAD = 'Måneden er sendt til godkendelse, men den kunne ikke læses igen.'
  const monthNav = (name: RegExp) => fireEvent.click(screen.getByRole('button', { name }))

  async function sentAndUnreadable() {
    replies.push(() => { monthFails = true; return sent() })
    await load()
    press()
    await screen.findByText(UNREAD)
  }

  // GUARD (S154 GUARD): mutation: a month change drops the mark, and March offers "Godkend måned".
  it('stays with its month across another month and back', async () => {
    await sentAndUnreadable()

    monthNav(/Næste/)
    await screen.findByRole('button', { name: 'Godkend måned' })
    expect(screen.queryByText(UNREAD)).toBeNull()
    monthNav(/Forrige/)

    expect(await screen.findByText(UNREAD)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Godkend måned' })).toBeNull()
  })

  // Red conditions (S154 RED): the mark is kept by month only, so the next person on the same page
  // is told that their month was sent.
  it('belongs to the login: another person on the page does not see it', async () => {
    await sentAndUnreadable()

    login.employeeId = 'emp002'
    monthNav(/Næste/)
    await screen.findByRole('button', { name: 'Godkend måned' })
    monthNav(/Forrige/)
    await settle()

    expect(screen.queryByText(UNREAD)).toBeNull()
  })

  // Red conditions (S154 RED): the other month's data is taken as the read, the mark stays "not yet
  // tried", and there is no "Læs måneden igen".
  it('a read after the send that answers with another month counts as failed', async () => {
    replies.push(() => { answerAs = 2; return sent() })
    await load()

    press()

    expect(await screen.findByText(UNREAD)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Læs måneden igen' })).toBeInTheDocument()
  })
})

describe('S154 RED the row preferences say a failure in Danish', () => {
  const PREFIX = 'Kunne ikke gemme rækkeindstillingerne: '
  it.each([
    [409, PREFIX + 'serveren afviste ændringen.'],
    [403, PREFIX + 'du har ikke adgang til at gemme.'],
    [503, PREFIX + 'serveren kan ikke tage imod ændringen lige nu.'],
    [500, 'Det er uvist, om rækkeindstillingerne blev gemt. Indlæs siden igen for at se dem.'],
    [0, 'Det er uvist, om rækkeindstillingerne blev gemt. Indlæs siden igen for at se dem.'],
  ])('%i: without the server body', async (status, sentence) => {
    const served = mockFetch.getMockImplementation()!
    mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
      if (!url.includes('/row-preferences')) return served(url, init)
      if (status === 0) throw new TypeError('Failed to fetch')
      return respond({ status, body: { error: 'boom' } })
    })
    await load()

    fireEvent.click(screen.getByRole('button', { name: 'Administrer projekter' }))
    fireEvent.click(screen.getByRole('button', { name: 'Fjern Drift & support' }))

    expect(await screen.findByText(sentence)).toBeInTheDocument()
    expect(document.body.textContent).not.toMatch(/boom/)
  })
})

// S154 TASK-15415: the implementer's own.
// Red conditions (S154 RED): while the read after a successful send hangs, the page keeps the old
// status and "Godkender...", and never says that the month could not be read.
describe('S154 RED a send that succeeded and a month read that does not answer', () => {
  afterEach(() => vi.useRealTimers())
  const pass = (ms: number) => act(async () => { await vi.advanceTimersByTimeAsync(ms) })

  it('a rejected month shows as sent at once, as unreadable after 15 seconds, and as read if it then answers', async () => {
    monthData = march({ approval: { ...approval('REJECTED'), rejectionReason: 'Mangler fredag' } })
    const read = deferred()
    replies.push(() => { monthHeld = read.wait; return sent() })
    await load()
    vi.useFakeTimers({ shouldAdvanceTime: true })

    press()

    await screen.findByText('Indsendt')
    expect(screen.queryByText(/Afvist|Mangler fredag/)).toBeNull()
    expect(screen.queryByRole('button', { name: /Godkend måned|Godkender/ })).toBeNull()
    await waitFor(() => expect(screen.getByText('Indsendt').parentElement).toHaveFocus())

    await pass(14_000)
    expect(screen.queryByRole('button', { name: 'Læs måneden igen' })).toBeNull()
    await pass(1_500)
    const message = screen.getByText('Måneden er sendt til godkendelse, men den kunne ikke læses igen.')
    expect(screen.getByRole('button', { name: 'Læs måneden igen' })).toBeInTheDocument()
    expect(message).toHaveFocus()
    expect(screen.queryByText('Indlæser…')).toBeNull()

    await act(async () => { read.release() })
    await screen.findByText('Indsendt')
    expect(screen.queryByRole('button', { name: 'Læs måneden igen' })).toBeNull()
  })
})
