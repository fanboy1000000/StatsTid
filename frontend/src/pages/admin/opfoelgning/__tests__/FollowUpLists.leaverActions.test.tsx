// S147 / TASK-14714 + fix-up 1 (HRP-011; AC-230-9 and AC-230-10, the screen half) - the leaver
// list's row actions and the hand-over text.
//
// THE FAILURE SHAPE IS THE CLIENT'S OWN: `apiClient` returns { ok:false, status, error } where
// `error` is the RAW response text and there is NO parsed `body` (lib/api.ts). Every refusal below
// is mocked exactly so - the first version of these tests mocked a `body` the client never sets,
// which hid the blocker.
//
// Kinds and Red conditions (RED shown against 7d53bd53's FollowUpLists.tsx):
//  1 F  the actions follow the row's status: Send for NONE/DRAFT/REJECTED, Godkend/Afvis only for
//       SUBMITTED/EMPLOYEE_APPROVED. Red: 7d53bd53 shows Send on every row and Godkend/Afvis on
//       every row with a period (a DRAFT row would show Godkend).
//  2 F  the four-eyes 403 (raw JSON text) is worded in Danish. Red: 7d53bd53 reads `r.body`
//       (undefined), so it prints the generic "ikke adgang" sentence.
//  3 F  the 422 month_outside_employment_period message is shown. Red: same cause - the generic
//       sentence is shown instead of the server's Danish message.
//  4 F  a 409 is worded from the parsed error. Red: 7d53bd53 prints "ændret af en anden".
//  5    replaced by the blank-day cases below (S154): a coverage 422 always carries `message`,
//       `kind` and `blankDays`, and opens the dialog.
//  6 F  send posts the employee and month; after it, the row takes the returned status.
//       Red: 7d53bd53 does not hide Send after a send.
//  7 F  reject opens a reason box (aria-expanded), and confirming posts {reason} with the id.
//       Red: no aria-expanded on 7d53bd53's Afvis toggle.
//  8 F  "Åbn måned" toggles the real month grid and flips its label. Red: 7d53bd53 shows a
//       one-line summary, never the grid.
//  9 B  boundary pin - holds today: the aging column and the window text are unchanged.
// S147 tidy item 23b (TIDY-4, against 94bd32be; vitest does not type-check, so the old component
// simply ignores the new prop):
// 10 F  `onResolved` is called once after a successful send and once after a successful approve.
//       Red: the prop is ignored, 0 calls.
// 11 F  `onResolved` is called once after a successful reject. Red: 0 calls.
// 12 B  boundary pin - holds today: a refused action (409) never calls `onResolved`.
//
// S154 TASK-15411-T - HR's send with blank weekdays (plan PLAN-s154 contracts K1 and K6; REF A8;
// criterion A-21). The dialog has its own tests; here the list opens it as HR sending for somebody
// else, sends the shown dates back once, shows a new refusal and keeps the row in step.
// S154 RED, on the base: the list opens no dialog, so each test fails at `findByRole('dialog')`
// (the outcome box shows only the server's `message`, without a date). Deliberate error M29
// (`message` returned before the dates) is the same failure.
// S154 GUARD: passes on the base; the mutation is named beside each.
import { describe, it, expect, vi, beforeEach } from 'vitest'
import { act, screen, fireEvent, waitFor, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { renderWithCalendar } from '../../../../test/renderWithCalendar'
import { fiveDays, fourFridays, mixed } from '../../../../test/blankDaysFixtures'

const api = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn() }))
vi.mock('../../../../lib/api', () => ({
  apiClient: { get: api.get, post: api.post, put: vi.fn(), delete: vi.fn() },
  // Approve and reject carry If-Match; recorded on the same spy.
  apiFetchWithEtag: (path: string, { method: _method, ...options }: { method: string }) => api.post(path, options),
}))

const stable = vi.hoisted(() => {
  const monthData = {
    year: 2026, month: 3, daysInMonth: 31, projects: [], absenceTypes: [], entries: [], absences: [],
    workTime: [], dailyNorm: [], approval: null, employeeDeadline: '2026-04-05', managerDeadline: '2026-04-10',
    rowPreferences: { configured: false, projects: [], absenceTypes: [] },
    catalogs: { projects: [], absenceTypes: [] }, boundaryWorkTime: [], fullDayNormAtMonthEnd: null, consumptionBasis: [],
  }
  return { data: monthData, loading: false, error: null }
})
vi.mock('../../../../hooks/useSkema', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../../../../hooks/useSkema')>()),
  useSkema: () => stable,
}))

import { LeaverFinalMonthList } from '../FollowUpLists'
import type { HrFollowUpMonthItem, HrLeaverFinalMonthResponse } from '../../../../hooks/useHrFollowUp'

const PID = '11111111-1111-1111-1111-111111111111'

function item(over: Partial<HrFollowUpMonthItem> = {}): HrFollowUpMonthItem {
  return {
    employeeId: 'mette', displayName: 'Mette Leaver', orgId: 'org1', year: 2026, month: 3,
    periodStatus: 'EMPLOYEE_APPROVED', periodId: PID, periodVersion: 2,
    ageAnchor: '2026-04-10', daysPastAnchor: 4, deadlineSource: 'stored',
    lastManagerDay: '2026-03-18', firstHrOnlyDay: '2026-03-19',
    ...over,
  }
}

function renderList(items: HrFollowUpMonthItem[], onResolved: () => void = () => {}, onStale: () => void = () => {}) {
  const data = { today: '2026-04-14', lookbackFloor: '2025-04-14', count: items.length, items } as unknown as HrLeaverFinalMonthResponse
  return renderWithCalendar(
    '2026-04-14',
    <MemoryRouter>
      <LeaverFinalMonthList data={data} loading={false} error={null} onResolved={onResolved} onStale={onStale} />
    </MemoryRouter>,
  )
}

/** What apiClient really returns on a refusal: raw text in `error`, no `body`. */
const refusal = (status: number, body: unknown) => ({ ok: false, status, error: JSON.stringify(body) })

const T = 'list-leaver-final-month'
const K = 'mette-2026-3'
const id = (what: string) => `${T}-${what}-${K}`

beforeEach(() => {
  api.get.mockReset()
  api.post.mockReset()
})

describe('LeaverFinalMonthList row actions', () => {
  it.each([
    ['NONE', null, true, false],
    ['DRAFT', PID, true, false],
    ['REJECTED', PID, true, false],
    ['SUBMITTED', PID, false, true],
    ['EMPLOYEE_APPROVED', PID, false, true],
    ['APPROVED', PID, false, false],
  ] as const)('status %s', (periodStatus, periodId, send, decide) => {
    renderList([item({ periodStatus, periodId })])
    expect(screen.getByTestId(id('open'))).toBeInTheDocument()
    expect(!!screen.queryByTestId(id('send'))).toBe(send)
    expect(!!screen.queryByTestId(id('approve'))).toBe(decide)
    expect(!!screen.queryByTestId(id('reject'))).toBe(decide)
  })

  it('worded four-eyes refusal: the raw 403 JSON becomes a Danish sentence', async () => {
    api.post.mockResolvedValue(refusal(403, { error: 'Access denied', reason: 'the sender of a month cannot approve or reject it (four-eyes)' }))
    renderList([item()])
    fireEvent.click(screen.getByTestId(id('approve')))
    const out = await screen.findByTestId(id('outcome'))
    expect(out).toHaveTextContent('fire-øjne-princippet')
    expect(out).toHaveTextContent('en anden HR-medarbejder')
    expect(out).not.toHaveTextContent('{')
    expect(api.post).toHaveBeenCalledWith('/api/approval/{periodId}/approve', { params: { path: { periodId: PID } }, ifMatch: '"2"' })
  })

  it('shows the server message for a month outside the employment period (422)', async () => {
    api.post.mockResolvedValue(refusal(422, { error: 'month_outside_employment_period', kind: 'employment-window', message: 'Måneden ligger uden for ansættelsesperioden.' }))
    renderList([item({ periodId: null, periodVersion: null, periodStatus: 'NONE' })])
    fireEvent.click(screen.getByTestId(id('send')))
    const out = await screen.findByTestId(id('outcome'))
    expect(out).toHaveTextContent('Måneden ligger uden for ansættelsesperioden.')
    expect(out).not.toHaveTextContent('{')
  })

  it('words a 409 from the parsed error', async () => {
    api.post.mockResolvedValue(refusal(409, { error: 'Cannot approve period with status APPROVED. Only SUBMITTED or EMPLOYEE_APPROVED periods can be approved.' }))
    renderList([item()])
    fireEvent.click(screen.getByTestId(id('approve')))
    const out = await screen.findByTestId(id('outcome'))
    expect(out).toHaveTextContent('Måneden er allerede i status "Godkendt"')
    expect(out).not.toHaveTextContent('ændret af en anden')
  })

  // Step-5a ruling 22. Red conditions: before it, a 400 read "Handlingen mislykkedes. Prøv igen.".
  it("shows the server's own sentence for a refused reason (400)", async () => {
    api.post.mockResolvedValue(refusal(400, { error: 'reason_required', message: 'Skriv en begrundelse.' }))
    renderList([item()])
    fireEvent.click(screen.getByTestId(id('reject')))
    fireEvent.change(screen.getByLabelText('Begrundelse for afvisning af Mette Leaver'), { target: { value: 'x' } })
    fireEvent.click(screen.getByTestId(id('reject-confirm')))
    const out = await screen.findByTestId(id('outcome'))
    expect(out).toHaveTextContent('Skriv en begrundelse.')
    expect(out).not.toHaveTextContent('{')
  })

  it('send posts the employee and month, then the row takes the returned status', async () => {
    api.post.mockResolvedValueOnce({ ok: true, data: { periodId: PID, status: 'EMPLOYEE_APPROVED', version: 3 } })
    api.post.mockResolvedValueOnce({ ok: true, data: { periodId: PID, status: 'APPROVED' } })
    renderList([item({ periodId: null, periodVersion: null, periodStatus: 'NONE' })])
    fireEvent.click(screen.getByTestId(id('send')))
    const approve = await screen.findByTestId(id('approve'))
    expect(api.post).toHaveBeenCalledWith('/api/approval/send', { body: { employeeId: 'mette', year: 2026, month: 3 } })
    expect(screen.queryByTestId(id('send'))).not.toBeInTheDocument()
    fireEvent.click(approve)
    await waitFor(() => expect(screen.getByTestId(id('status'))).toHaveTextContent('Godkendt'))
    expect(api.post).toHaveBeenLastCalledWith('/api/approval/{periodId}/approve', { params: { path: { periodId: PID } }, ifMatch: '"3"' })
    expect(screen.queryByTestId(id('send'))).not.toBeInTheDocument()
    expect(screen.queryByTestId(id('approve'))).not.toBeInTheDocument()
  })

  it('reject opens a reason box and confirming posts the reason with the period id', async () => {
    api.post.mockResolvedValue({ ok: true, data: { periodId: PID, status: 'REJECTED' } })
    renderList([item()])
    const toggle = screen.getByTestId(id('reject'))
    expect(toggle).toHaveAttribute('aria-expanded', 'false')
    fireEvent.click(toggle)
    expect(toggle).toHaveAttribute('aria-expanded', 'true')
    const box = screen.getByLabelText('Begrundelse for afvisning af Mette Leaver')
    await waitFor(() => expect(box).toHaveFocus())
    fireEvent.change(box, { target: { value: ' mangler dage ' } })
    fireEvent.click(screen.getByTestId(id('reject-confirm')))
    await waitFor(() => expect(screen.getByTestId(id('status'))).toHaveTextContent('Afvist'))
    expect(api.post).toHaveBeenCalledWith('/api/approval/{periodId}/reject', {
      params: { path: { periodId: PID } },
      ifMatch: '"2"',
      body: { reason: 'mangler dage' },
    })
  })

  // S147 tidy item 23b, kind F. Red conditions: before the change LeaverFinalMonthList ignored an
  // `onResolved` prop, so every toHaveBeenCalledTimes below failed with 0 calls (vitest does not
  // type-check, so passing the prop to the old component is legal). Each success calls it once; a
  // refusal calls it never (the row's own error sentence is the only reaction).
  it('onResolved is called once after each successful send, approve and reject', async () => {
    const onResolved = vi.fn()
    api.post.mockResolvedValueOnce({ ok: true, data: { periodId: PID, status: 'EMPLOYEE_APPROVED', version: 3 } })
    api.post.mockResolvedValueOnce({ ok: true, data: { periodId: PID, status: 'APPROVED' } })
    renderList([item({ periodId: null, periodVersion: null, periodStatus: 'NONE' })], onResolved)
    fireEvent.click(screen.getByTestId(id('send')))
    const approve = await screen.findByTestId(id('approve'))
    expect(onResolved).toHaveBeenCalledTimes(1)
    fireEvent.click(approve)
    await waitFor(() => expect(screen.getByTestId(id('status'))).toHaveTextContent('Godkendt'))
    expect(api.post).toHaveBeenLastCalledWith('/api/approval/{periodId}/approve', { params: { path: { periodId: PID } }, ifMatch: '"3"' })
    expect(onResolved).toHaveBeenCalledTimes(2)
  })

  it('onResolved is called once after a successful reject', async () => {
    const onResolved = vi.fn()
    api.post.mockResolvedValue({ ok: true, data: { periodId: PID, status: 'REJECTED' } })
    renderList([item()], onResolved)
    fireEvent.click(screen.getByTestId(id('reject')))
    fireEvent.change(screen.getByLabelText('Begrundelse for afvisning af Mette Leaver'), { target: { value: 'mangler dage' } })
    fireEvent.click(screen.getByTestId(id('reject-confirm')))
    await waitFor(() => expect(screen.getByTestId(id('status'))).toHaveTextContent('Afvist'))
    expect(onResolved).toHaveBeenCalledTimes(1)
  })

  it('onResolved is NOT called when the server refuses (boundary pin - holds today)', async () => {
    const onResolved = vi.fn()
    api.post.mockResolvedValue(refusal(409, { error: 'Cannot approve period with status APPROVED.' }))
    renderList([item()], onResolved)
    fireEvent.click(screen.getByTestId(id('approve')))
    await waitFor(() => expect(screen.getByTestId(id('outcome'))).toBeInTheDocument())
    expect(onResolved).not.toHaveBeenCalled()
  })

  it('"Åbn måned" toggles the real month grid and flips its label', () => {
    renderList([item()])
    const toggle = screen.getByTestId(id('open'))
    expect(toggle).toHaveTextContent('Åbn måned')
    expect(toggle).toHaveAttribute('aria-expanded', 'false')
    expect(screen.queryByTestId(id('grid'))).not.toBeInTheDocument()
    fireEvent.click(toggle)
    expect(toggle).toHaveTextContent('Skjul måned')
    expect(toggle).toHaveAttribute('aria-expanded', 'true')
    expect(screen.getByTestId(id('grid')).querySelector('thead th')).not.toBeNull()
    fireEvent.click(toggle)
    expect(screen.queryByTestId(id('grid'))).not.toBeInTheDocument()
  })

  it('boundary pin - holds today: the aging column and the window text are unchanged', () => {
    renderList([item()])
    expect(screen.getByTestId(id('turn'))).toHaveTextContent(
      'Leder til og med 18. marts 2026, kun HR fra 19. marts 2026',
    )
    expect(screen.getByTestId(`${T}-row-${K}`)).toHaveTextContent('4 dage')
  })
})

// S150 / TASK-15053 (W2d-13) — kind N. The leaver list's rows are unapproved months, so nothing is
// recorded yet: a fixed note says how the flex balance is settled and shows no figure.
describe('LeaverFinalMonthList flex note', () => {
  it('L-19 (N) says how the leaving month settles flex and that no figure is shown yet', () => {
    renderList([item()])
    const note = screen.getByTestId('list-leaver-final-month-flex-note')
    expect(note.textContent).toContain('en positiv saldo bortfalder, og en negativ saldo registreres og trækkes ikke')
    expect(note.textContent).not.toContain('noteres til HR')
    expect(note.textContent).toContain('Resultatet gemmes i månedens lønopgørelse')
    expect(note.textContent).toContain('Her vises intet tal')
  })
})

// S154 TASK-15411-T (A-21, A8).
const NEW_ROW = () => item({ periodId: null, periodVersion: null, periodStatus: 'NONE' })
const SEND_PATH = '/api/approval/send'
const MONTH = { employeeId: 'mette', year: 2026, month: 3 }
const FRIDAYS = ['2026-03-06', '2026-03-13', '2026-03-20', '2026-03-27']
const FIVE = ['2026-03-06', '2026-03-13', '2026-03-18', '2026-03-20', '2026-03-27']
/** The row's answer to a send that succeeded: a new status and a new version. */
const sent = { ok: true, data: { periodId: PID, status: 'EMPLOYEE_APPROVED', version: 3 } }

const dialog = () => screen.getByRole('dialog')
const days = () => within(dialog()).getAllByRole('listitem').map((li) => li.textContent!.trim())
const sendAnyway = () => within(dialog()).getByRole('button', { name: 'Send alligevel' })
const sends = () => api.post.mock.calls.filter(([path]) => path === SEND_PATH).map(([, o]) => o.body)

/** Presses the row's send button and waits for the dialog that `body` opens. */
async function openDialog(body: unknown, onResolved: () => void = () => {}) {
  api.post.mockResolvedValueOnce(refusal(422, body))
  renderList([NEW_ROW()], onResolved)
  fireEvent.click(screen.getByTestId(id('send')))
  await screen.findByRole('dialog')
}

/** Nothing the person can read holds the wire's words, an ISO date or an id. */
function expectNothingRaw() {
  const shown = document.body.textContent ?? ''
  expect(shown).not.toMatch(/[{}]|2026-\d\d-\d\d|blankDays|missingDays|canAccept|coverage|allocation|Period |Access denied/)
  expect(shown).not.toContain(PID)
}

describe('S154 RED HR sees the blank days (A-21)', () => {
  it('the server\'s real body, message included, opens the dialog with the dates, worded for another', async () => {
    await openDialog(fourFridays)

    expect(days()).toEqual(['fre 6. marts', 'fre 13. marts', 'fre 20. marts', 'fre 27. marts'])
    expect(dialog()).toHaveTextContent('Mette Leaver har ikke registreret noget på')
    expect(dialog()).toHaveTextContent('Dagene tæller som 23,7 timer under normen og ændrer medarbejderens flexsaldo ved fratrædelsen.')
    expect(dialog()).not.toHaveTextContent('din norm')
    expect(sends()).toStrictEqual([MONTH])
    expectNothingRaw()
  })

  it('days that cannot be accepted: every day is listed, there is no "Send alligevel", and nothing more is sent', async () => {
    await openDialog(mixed)

    expect(days()).toEqual(['fre 6. marts', 'man 9. marts', 'fre 13. marts', 'tir 31. marts'])
    expect(dialog()).toHaveTextContent('Der mangler oplysninger om medarbejderens ansættelse den man 9. marts.')
    expect(within(dialog()).queryByRole('button', { name: 'Send alligevel' })).toBeNull()

    fireEvent.click(within(dialog()).getByRole('button', { name: 'Tilbage' }))

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    expect(sends()).toHaveLength(1)
  })

  it('"Tilbage" sends nothing and leaves the row as it was; the next press asks afresh', async () => {
    const onResolved = vi.fn()
    await openDialog(fourFridays, onResolved)

    fireEvent.click(within(dialog()).getByRole('button', { name: 'Tilbage' }))

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    expect(sends()).toHaveLength(1)
    expect(screen.getByTestId(id('status'))).toHaveTextContent('Ikke oprettet')
    expect(screen.queryByTestId(id('approve'))).not.toBeInTheDocument()
    expect(onResolved).not.toHaveBeenCalled()
    expectNothingRaw()

    api.post.mockResolvedValueOnce(refusal(422, fourFridays))
    fireEvent.click(screen.getByTestId(id('send')))
    await screen.findByRole('dialog')
    expect(sends()).toStrictEqual([MONTH, MONTH])
  })

  it('"Send alligevel" sends the shown dates once; the row takes the new status and version, and the count is told', async () => {
    const onResolved = vi.fn()
    await openDialog(fourFridays, onResolved)
    let answer!: (r: unknown) => void
    api.post.mockReturnValueOnce(new Promise((r) => { answer = r }))

    const button = sendAnyway()
    fireEvent.click(button)
    fireEvent.click(button)

    // While it is out the list holds both buttons.
    expect(sends()).toStrictEqual([MONTH, { ...MONTH, acknowledgedBlankDays: FRIDAYS }])
    expect(sendAnyway()).toBeDisabled()
    expect(within(dialog()).getByRole('button', { name: 'Tilbage' })).toBeDisabled()
    expect(onResolved).not.toHaveBeenCalled()

    await act(async () => { answer(sent) })

    expect(screen.queryByRole('dialog')).toBeNull()
    expect(screen.getByTestId(id('status'))).toHaveTextContent('Medarbejder godkendt')
    expect(screen.queryByTestId(id('send'))).not.toBeInTheDocument()
    expect(screen.getByTestId(id('outcome'))).toHaveTextContent('Mette Leaver: måneden er sendt.')
    expect(onResolved).toHaveBeenCalledTimes(1)
    expect(sends()).toHaveLength(2)
    expectNothingRaw()

    api.post.mockResolvedValueOnce({ ok: true, data: { periodId: PID, status: 'APPROVED', version: 4 } })
    fireEvent.click(screen.getByTestId(id('approve')))
    await waitFor(() => expect(screen.getByTestId(id('status'))).toHaveTextContent(/^Godkendt$/))
    expect(api.post).toHaveBeenLastCalledWith('/api/approval/{periodId}/approve', { params: { path: { periodId: PID } }, ifMatch: '"3"' })
  })

  it('a new list when the days have changed, and its dates are the ones sent', async () => {
    await openDialog(fourFridays)
    api.post.mockResolvedValueOnce(refusal(422, fiveDays))

    fireEvent.click(sendAnyway())

    await waitFor(() => expect(days()).toEqual(['fre 6. marts', 'fre 13. marts', 'ons 18. marts', 'fre 20. marts', 'fre 27. marts']))
    expect(screen.getAllByRole('dialog')).toHaveLength(1)
    expect(dialog()).toHaveTextContent('29,6 timer under normen')
    expect(screen.getByTestId(id('status'))).toHaveTextContent('Ikke oprettet')

    api.post.mockResolvedValueOnce(sent)
    await waitFor(() => expect(sendAnyway()).toBeEnabled())
    fireEvent.click(sendAnyway())

    await waitFor(() => expect(screen.getByTestId(id('status'))).toHaveTextContent('Medarbejder godkendt'))
    expect(sends()).toStrictEqual([
      MONTH,
      { ...MONTH, acknowledgedBlankDays: FRIDAYS },
      { ...MONTH, acknowledgedBlankDays: FIVE },
    ])
  })

  it.each([
    ['somebody else has approved the month', 409, { error: 'Cannot send period with status APPROVED. Only DRAFT, SUBMITTED, or REJECTED periods can be sent.' }, /Måneden er allerede i status "Godkendt"/],
    ['the hours are not allocated', 422, { error: 'Allocation incomplete', kind: 'allocation', unbalancedDays: [{ date: '2026-03-05', worked: 7.4, allocated: 5, direction: 'under' }] }, /fordeling|fordel/i],
  ])('another answer to "Send alligevel" (%s) closes the dialog and is told on the row', async (_name, status, body, told) => {
    const onResolved = vi.fn()
    await openDialog(fourFridays, onResolved)
    api.post.mockResolvedValueOnce(refusal(status, body))

    fireEvent.click(sendAnyway())

    await waitFor(() => expect(screen.getByTestId(id('outcome'))).toHaveTextContent(told))
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(screen.getByTestId(id('status'))).toHaveTextContent('Ikke oprettet')
    expect(onResolved).not.toHaveBeenCalled()
    expectNothingRaw()
  })

  // A browser drops the focus of a button that is disabled; jsdom keeps it. The test takes it away
  // itself while the request is out, so that only a list that gives it back passes.
  it.each([
    ['"Tilbage"', () => fireEvent.click(within(dialog()).getByRole('button', { name: 'Tilbage' }))],
    ['Escape', () => fireEvent.keyDown(document.activeElement ?? dialog(), { key: 'Escape' })],
  ])('closed with %s, the focus is on the row\'s send button again', async (_name, close) => {
    let answer!: (r: unknown) => void
    api.post.mockReturnValueOnce(new Promise((r) => { answer = r }))
    renderList([NEW_ROW()])
    const send = screen.getByTestId(id('send'))
    send.focus()
    fireEvent.click(send)
    expect(send).toBeDisabled()
    const elsewhere = document.body.appendChild(document.createElement('input'))
    elsewhere.focus()
    elsewhere.remove()
    expect(document.body).toHaveFocus()

    await act(async () => { answer(refusal(422, fourFridays)) })
    await screen.findByRole('dialog')
    close()

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    await waitFor(() => expect(screen.getByTestId(id('send'))).toHaveFocus())
  })
})

describe('S154 GUARD a send that is not refused for blank days', () => {
  // Mutation: every 422 from a send opens the dialog (the parser's answer is not checked).
  it('an allocation refusal opens no dialog and is told in Danish', async () => {
    api.post.mockResolvedValue(refusal(422, { error: 'Allocation incomplete', kind: 'allocation', unbalancedDays: [{ date: '2026-03-05', worked: 7.4, allocated: 5, direction: 'under' }] }))
    renderList([NEW_ROW()])

    fireEvent.click(screen.getByTestId(id('send')))

    expect(await screen.findByTestId(id('outcome'))).toHaveTextContent(/fordeling|fordel/i)
    expect(screen.queryByRole('dialog')).toBeNull()
    expectNothingRaw()
  })

  // Mutation: the send with no blank days waits for a confirmation in the dialog.
  it('a month with nothing blank is sent on one press', async () => {
    api.post.mockResolvedValue(sent)
    renderList([NEW_ROW()])

    fireEvent.click(screen.getByTestId(id('send')))

    await waitFor(() => expect(screen.getByTestId(id('status'))).toHaveTextContent('Medarbejder godkendt'))
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(sends()).toStrictEqual([MONTH])
  })
})

// TASK-15411 (the implementer's, not 15411-T's). Red without a named element: the send button is
// gone after the send, so the focus would fall to the page's body.
describe('S154 RED after "Send alligevel" the focus stays on the row', () => {
  it('moves to the row\'s "Åbn måned" when the send button is gone', async () => {
    await openDialog(fourFridays)
    api.post.mockResolvedValueOnce(sent)

    fireEvent.click(sendAnyway())

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    await waitFor(() => expect(screen.getByTestId(id('open'))).toHaveFocus())
  })
})

// TASK-15411, Step 5a (the implementer's).
describe('S154 RED the dialog names the person', () => {
  it('the first sentence begins with the row\'s name', async () => {
    await openDialog(fourFridays)
    expect(dialog()).toHaveTextContent('Mette Leaver har ikke registreret noget på')
    expect(dialog()).not.toHaveTextContent('Medarbejderen har ikke')
  })

  it('a row with no name says "Medarbejderen", never the id', async () => {
    api.post.mockResolvedValueOnce(refusal(422, fourFridays))
    renderList([item({ periodId: null, periodVersion: null, periodStatus: 'NONE', displayName: '' })])
    fireEvent.click(screen.getByTestId(id('send')))
    await screen.findByRole('dialog')
    expect(dialog()).toHaveTextContent('Medarbejderen har ikke registreret noget på')
    expect(dialog()).not.toHaveTextContent('mette')
  })
})

describe('S154 RED a send that may or may not be stored', () => {
  const UNKNOWN = 'det er uvist, om måneden blev sendt'
  const answers = [
    ['no answer', 0, 'intet svar fra serveren'],
    ['a 500', 500, 'serveren svarede med en fejl'],
    ['a 502', 502, 'serveren svarede med en fejl'],
    ['a 504', 504, 'serveren svarede med en fejl'],
  ] as const

  it.each(answers)('%s: says it is unknown and reads the list again', async (_name, status, how) => {
    const onStale = vi.fn()
    api.post.mockResolvedValue({ ok: false, status, error: `HTTP ${status}` })
    renderList([NEW_ROW()], () => {}, onStale)

    fireEvent.click(screen.getByTestId(id('send')))

    expect(await screen.findByText(new RegExp(`Mette Leaver, .*${how}.*${UNKNOWN}`, 'i'))).toBeInTheDocument()
    expect(onStale).toHaveBeenCalledTimes(1)
    expect(screen.queryByTestId(id('outcome'))).toBeNull()
    expectNothingRaw()
  })

  it('no answer to "Send alligevel" closes the dialog and says the same', async () => {
    const onStale = vi.fn()
    api.post.mockResolvedValueOnce(refusal(422, fourFridays))
    renderList([NEW_ROW()], () => {}, onStale)
    fireEvent.click(screen.getByTestId(id('send')))
    await screen.findByRole('dialog')
    api.post.mockResolvedValueOnce({ ok: false, status: 0, error: 'TypeError: Failed to fetch' })

    fireEvent.click(sendAnyway())

    expect(await screen.findByText(new RegExp(UNKNOWN))).toBeInTheDocument()
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(onStale).toHaveBeenCalledTimes(1)
  })

  // The send command's 503 stores nothing (K1). Mutation: every 5xx is uncertain.
  it('a 503 says "Prøv igen" on the row and reads nothing again', async () => {
    const onStale = vi.fn()
    api.post.mockResolvedValue({ ok: false, status: 503, error: 'HTTP 503' })
    renderList([NEW_ROW()], () => {}, onStale)

    fireEvent.click(screen.getByTestId(id('send')))

    expect(await screen.findByTestId(id('outcome'))).toHaveTextContent('Prøv igen.')
    expect(document.body.textContent).not.toContain(UNKNOWN)
    expect(onStale).not.toHaveBeenCalled()
  })
})

describe('S154 RED a coverage refusal the page cannot read', () => {
  it('gets the general sentence, not the one that promises a list of days', async () => {
    const unreadable = { ...fourFridays, blankDays: [{ date: '2026-03-06', canAccept: false, reason: 'a-new-reason' }] }
    api.post.mockResolvedValue(refusal(422, unreadable))
    renderList([NEW_ROW()])

    fireEvent.click(screen.getByTestId(id('send')))

    const out = await screen.findByTestId(id('outcome'))
    expect(out).toHaveTextContent('Måneden kan ikke sendes endnu: der mangler registreringer eller fordeling. Åbn måneden for at se detaljerne.')
    expect(out).not.toHaveTextContent('Følgende')
    expect(screen.queryByRole('dialog')).toBeNull()
  })
})
