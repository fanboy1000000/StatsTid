// S157 / TASK-15710 (ruling 74, contract K8): a new approver who would start before the earlier
// one's last day is refused with 409 `reporting_line_starts_too_early`. The section shows the
// server's message and a button that sends the same choice from `earliestDate`. The real hook and
// api client run; only `fetch` is stubbed, so the headers are the ones that would be sent.
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { screen, waitFor, fireEvent } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { ToastProvider } from '../../../components/ui/Toast'
import { CalendarTestProvider, renderWithCalendar } from '../../../test/renderWithCalendar'
import { ApproverSection } from '../editPerson/ApproverSection'

const messageFor = (day: string) =>
  `Den tidligere godkender gælder til ${day}. Vælg den nye fra ${day}; den nye tæller med i godkendelsen med det samme. ` +
  'Efter en flytning slutter den gamle godkender den dag, flytningen blev gemt.'

/** What the offer says: whom it is for, then the server's message. */
const offered = (day: string, name = 'Mette Holm') => `Ny godkender: ${name}. ${messageFor(day)}`

const json = (status: number, body: unknown) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
const tooEarly = (earliestDate: string, day: string) =>
  json(409, { error: 'reporting_line_starts_too_early', earliestDate, message: messageFor(day) })
const created = () => json(200, { version: 3 })

/** The answers to the assign POSTs, in order. */
let answers: Array<Response | Promise<Response>>
let posts: Array<{ body: unknown; headers: Record<string, string> }>

beforeEach(() => {
  answers = []
  posts = []
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (String(url).includes('/users/search')) {
      return json(200, {
        items: [
          { userId: 'MGR9', displayName: 'Mette Holm', primaryOrgName: 'Direktion' },
          { userId: 'BO1', displayName: 'Bo Dahl', primaryOrgName: 'Drift' },
        ],
        total: 2, limit: 60, offset: 0,
      })
    }
    if (init?.method === 'DELETE') return new Response(null, { status: 204 })
    posts.push({ body: JSON.parse(String(init?.body)), headers: init?.headers as Record<string, string> })
    const next = answers.shift()
    if (!next) throw new Error('unexpected POST')
    return next
  }))
})
afterEach(() => vi.unstubAllGlobals())

function section(currentApproverId: string | null = 'OLD1', open = true, etag = '"2"') {
  return (
    <ToastProvider>
      {open && <ApproverSection
        organisationId="STY02"
        mode="edit"
        personName="Test Bruger"
        employeeId="EMP001"
        currentApproverId={currentApproverId}
        currentApproverName={currentApproverId ? 'Gammel Leder' : null}
        currentReportingLineEtag={currentApproverId ? etag : null}
      />}
    </ToastProvider>
  )
}

async function pick(trigger = 'approver-change') {
  fireEvent.click(screen.getByTestId(trigger))
  fireEvent.click(await screen.findByTestId('picker-row-MGR9'))
}

const button = (day: string) => screen.findByRole('button', { name: `Vælg fra ${day}` })
const anyButton = () => screen.queryByRole('button', { name: /^Vælg fra/ })
const notice = () => screen.getByTestId('start-too-early-message')

describe('ApproverSection: the new approver would start too early (TASK-15710)', () => {
  // Catches: the old "Der findes allerede en godkender" text; a region inserted already filled.
  it('shows the server message in an already mounted polite region, and a button', async () => {
    renderWithCalendar('2026-03-20', section())
    const region = notice()
    expect(region).toHaveAttribute('role', 'status')
    expect(region).toBeEmptyDOMElement()
    answers.push(tooEarly('2026-04-01', '01-04-2026'))
    await pick()
    const btn = await button('01-04-2026')
    expect(btn).toHaveAttribute('type', 'button')
    expect(btn).toHaveAccessibleDescription(offered('01-04-2026'))
    expect(notice()).toBe(region)
    expect(region.textContent).toBe(offered('01-04-2026'))
    expect(document.body).not.toHaveTextContent('Der findes allerede en godkender')
  })

  // Catches: the press sending today, another person, or no If-Match; a message left after success.
  it('press sends the same person from earliestDate with the current If-Match, and clears', async () => {
    renderWithCalendar('2026-03-20', section())
    answers.push(tooEarly('2026-04-01', '01-04-2026'), created())
    await pick()
    fireEvent.click(await button('01-04-2026'))
    await waitFor(() => expect(posts).toHaveLength(2))
    expect(posts[1].body).toEqual({ employeeId: 'EMP001', managerId: 'MGR9', effectiveFrom: '2026-04-01' })
    expect(posts[1].headers['If-Match']).toBe('"2"')
    await waitFor(() => expect(anyButton()).toBeNull())
    expect(notice()).toBeEmptyDOMElement()
    expect(screen.getByTestId('approver-assigned')).toHaveTextContent('Mette Holm')
  })

  // Catches: the press sending an If-Match where the person has no current line.
  it('a first assign is pressed again as a first assign', async () => {
    renderWithCalendar('2026-03-20', section(null))
    answers.push(tooEarly('2026-04-01', '01-04-2026'), created())
    await pick('approver-assign')
    fireEvent.click(await button('01-04-2026'))
    await waitFor(() => expect(posts).toHaveLength(2))
    expect(posts[1].headers['If-None-Match']).toBe('*')
    expect(posts[1].headers['If-Match']).toBeUndefined()
  })

  // Catches: the new branch taking every 409, or one without a usable day.
  it.each([
    ['another refusal', { error: 'Cycle detected' }],
    ['no earliestDate', { error: 'reporting_line_starts_too_early', message: 'x' }],
    ['a day that does not exist', { error: 'reporting_line_starts_too_early', earliestDate: '2026-02-30', message: 'x' }],
  ])('another 409 (%s) shows the old text and no button', async (_, body) => {
    renderWithCalendar('2026-03-20', section())
    answers.push(json(409, body))
    await pick()
    expect((await screen.findAllByText('Der findes allerede en godkender. Genindlæs og prøv igen.')).length).toBeGreaterThan(0)
    expect(anyButton()).toBeNull()
  })

  // Catches: the first day being kept after a second refusal.
  it('a second refusal after the press shows the new day, and the next press sends it', async () => {
    renderWithCalendar('2026-03-20', section())
    answers.push(tooEarly('2026-04-01', '01-04-2026'), tooEarly('2026-05-01', '01-05-2026'), created())
    await pick()
    fireEvent.click(await button('01-04-2026'))
    const second = await button('01-05-2026')
    expect(notice().textContent).toBe(offered('01-05-2026'))
    expect(screen.queryByRole('button', { name: 'Vælg fra 01-04-2026' })).toBeNull()
    fireEvent.click(second)
    await waitFor(() => expect(posts).toHaveLength(3))
    expect(posts[2].body).toMatchObject({ effectiveFrom: '2026-05-01' })
  })

  // Catches: the message and button staying when the press meets another refusal.
  it('a 412 after the press shows the 412 text and removes the button', async () => {
    renderWithCalendar('2026-03-20', section())
    answers.push(tooEarly('2026-04-01', '01-04-2026'), json(412, {}))
    await pick()
    fireEvent.click(await button('01-04-2026'))
    expect((await screen.findAllByText('Ledelseslinjen er ændret af en anden. Genindlæs og prøv igen.')).length).toBeGreaterThan(0)
    expect(anyButton()).toBeNull()
    expect(notice()).toBeEmptyDOMElement()
  })

  // Catches: a second send while the first is out; a disabled button that drops the focus; a
  // button that cannot be used from the keyboard; the focus lost when the button disappears.
  it('works from the keyboard, sends once, keeps the focus, then gives it to "Skift"', async () => {
    const user = userEvent.setup()
    renderWithCalendar('2026-03-20', section())
    let answer!: (r: Response) => void
    answers.push(tooEarly('2026-04-01', '01-04-2026'), new Promise<Response>((r) => { answer = r }))
    await pick()
    const btn = await button('01-04-2026')
    btn.focus()
    await user.keyboard('{Enter}')
    await user.keyboard('{Enter}')
    expect(posts).toHaveLength(2)
    expect(btn).toHaveAttribute('aria-disabled', 'true')
    expect(document.activeElement).toBe(btn)
    answer(created())
    await waitFor(() => expect(anyButton()).toBeNull())
    await waitFor(() => expect(document.activeElement).toBe(screen.getByTestId('approver-change')))
  })

  // Catches: the offer outliving the line it was made for.
  it('"Fjern" removes the offer', async () => {
    renderWithCalendar('2026-03-20', section())
    answers.push(tooEarly('2026-04-01', '01-04-2026'))
    await pick()
    await button('01-04-2026')
    fireEvent.click(screen.getByTestId('approver-remove'))
    await waitFor(() => expect(anyButton()).toBeNull())
  })

  // Catches: the offer for one person standing while another is being sent.
  it('the offer is gone as soon as another is chosen', async () => {
    renderWithCalendar('2026-03-20', section())
    answers.push(tooEarly('2026-04-01', '01-04-2026'), new Promise<Response>(() => {}))
    await pick()
    await button('01-04-2026')
    fireEvent.click(screen.getByTestId('approver-change'))
    fireEvent.click(await screen.findByTestId('picker-row-BO1'))
    await waitFor(() => expect(posts).toHaveLength(2))
    expect(anyButton()).toBeNull()
    expect(notice()).toBeEmptyDOMElement()
  })

  // Catches: an offer outliving the line it answered.
  it.each([
    ['a new version', 'OLD1', '"3"'],
    ['another approver at the same version', 'OTHER', '"2"'],
  ])('the offer is gone when the line has changed (%s)', async (_, approver, etag) => {
    const view = renderWithCalendar('2026-03-20', section())
    answers.push(tooEarly('2026-04-01', '01-04-2026'))
    await pick()
    await button('01-04-2026')
    view.rerender(<CalendarTestProvider today="2026-03-20">{section(approver, true, etag)}</CalendarTestProvider>)
    await waitFor(() => expect(anyButton()).toBeNull())
  })

  // GUARD (ruling 96): the server's answer for a start before the current line's own start has the
  // same shape, so it is shown the same way. Catches: the section judging the message's wording.
  it('a "Skift" before the current approver has begun shows that message and button', async () => {
    renderWithCalendar('2026-03-20', section())
    const message =
      'Den nuværende godkender gælder fra 01-04-2026. Vælg den nye fra 01-04-2026; den nye tæller med i godkendelsen med det samme.'
    answers.push(json(409, { error: 'reporting_line_starts_too_early', earliestDate: '2026-04-01', message }))
    await pick()
    await button('01-04-2026')
    expect(notice().textContent).toBe(`Ny godkender: Mette Holm. ${message}`)
  })

  // Catches: an answer for a closed drawer saying the old, wrong thing.
  it('a late answer for a closed drawer is told with the server message', async () => {
    const view = renderWithCalendar('2026-03-20', section())
    let answer!: (r: Response) => void
    answers.push(new Promise<Response>((r) => { answer = r }))
    await pick()
    await waitFor(() => expect(posts).toHaveLength(1))
    view.rerender(<CalendarTestProvider today="2026-03-20">{section('OLD1', false)}</CalendarTestProvider>)
    answer(tooEarly('2026-04-01', '01-04-2026'))
    expect((await screen.findAllByText(offered('01-04-2026'))).length).toBeGreaterThan(0)
    expect((await screen.findAllByText('Test Bruger: Tildeling mislykkedes')).length).toBeGreaterThan(0)
  })
})
