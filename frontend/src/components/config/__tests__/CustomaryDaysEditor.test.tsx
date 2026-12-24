// AC-C10e (TASK-14835). Kind F for every fact.
// Each fact renders the configuration page, opens the "Kutymefridage" tab and drives the editor
// through it (except the direct `dateAllowed` fact, which renders nothing). Red conditions (shared):
// before the change the page has no "Kutymefridage" tab, so each rendered fact's first step (finding
// and opening that tab) fails. RED is also taken with the tab entry removed from the page's tabs
// array; the per-fact conditions below name the assertion that then fails.
import { describe, it, expect, vi, beforeEach } from 'vitest'
import { screen, waitFor, within, fireEvent } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { ConfigManagement } from '../../../pages/config/ConfigManagement'
import { renderWithCalendar } from '../../../test/renderWithCalendar'
import { dateAllowed } from '../CustomaryDaysEditor'

// jsdom lacks what Radix Select and Tabs touch.
Element.prototype.hasPointerCapture = () => false
Element.prototype.setPointerCapture = () => {}
Element.prototype.releasePointerCapture = () => {}
Element.prototype.scrollIntoView = () => {}
vi.stubGlobal('ResizeObserver', class { observe() {} unobserve() {} disconnect() {} })

const mockStorage: Record<string, string> = { statstid_token: 'test-token' }
vi.stubGlobal('localStorage', {
  getItem: (k: string) => mockStorage[k] ?? null,
  setItem: (k: string, v: string) => { mockStorage[k] = v },
  removeItem: (k: string) => { delete mockStorage[k] },
})

const TODAY = '2026-06-01'
type Row = Record<string, unknown>
const june5: Row = {
  customId: '11111111-1111-1111-1111-111111111111', orgId: 'STY01', agreementCode: null,
  recurringMonth: 6, recurringDay: 5, singleDate: null, kind: 'PAID_DAY_OFF', part: 'FROM_TIME',
  partFromTime: '12:00:00', partHours: null, paidMode: 'GIVEN_TO_ALL', validFrom: '2026-01-05', validTo: null,
}
const may15: Row = {
  customId: '22222222-2222-2222-2222-222222222222', orgId: 'STY01', agreementCode: null,
  recurringMonth: null, recurringDay: null, singleDate: '2026-05-15', kind: 'CLOSURE_DAY', part: 'WHOLE_DAY',
  partFromTime: null, partHours: null, paidMode: null, validFrom: '2026-01-05', validTo: '2026-11-02',
}

const dec24: Row = {
  customId: '44444444-4444-4444-4444-444444444444', orgId: 'STY02', agreementCode: null,
  recurringMonth: 12, recurringDay: 24, singleDate: null, kind: 'CLOSURE_DAY', part: 'WHOLE_DAY',
  partFromTime: null, partHours: null, paidMode: null, validFrom: '2026-01-05', validTo: null,
}

interface Call { method: string; url: string; body: unknown }
interface Reply { status: number; body: unknown }
let calls: Call[]
let rows: Row[]
let rows2: Row[]
let postReply: Reply | null
let postQueue: Reply[]
// A POST waits for this promise (when set) before it answers, so a test can hold a write in flight.
let postGate: Promise<void> | null
// Each list read (GET) of STY01 takes the next gate from here, if any, and waits for it.
let getGates: Promise<void>[]
// What the constraints read answers with.
let agreementCodes: string[]
let constraintsFail: boolean
let constraintsGate: Promise<void> | null

function reply(status: number, body: unknown) {
  return {
    ok: status < 400, status, headers: new Headers(),
    json: async () => body, text: async () => JSON.stringify(body),
  }
}

beforeEach(() => {
  calls = []
  rows = []
  rows2 = []
  postReply = null
  postQueue = []
  postGate = null
  getGates = []
  agreementCodes = ['AC', 'HK', 'PROSA']
  constraintsFail = false
  constraintsGate = null
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const method = init?.method ?? 'GET'
    const body = typeof init?.body === 'string' ? JSON.parse(init.body) : undefined
    calls.push({ method, url, body })
    if (url === '/api/admin/organizations') {
      return reply(200, [{ orgId: 'STY01', orgName: 'Styrelsen' }, { orgId: 'STY02', orgName: 'Ministeriet' }])
    }
    // The page's agreements come from the constraints read (S156 K7).
    if (url === '/api/config/constraints') {
      if (constraintsGate) await constraintsGate
      if (constraintsFail) return reply(500, {})
      return reply(200, agreementCodes.map(agreementCode => (
        { agreementCode, okVersion: 'OK24', inForceToday: true })))
    }
    if (url === '/api/config/STY01/customary-days' && method === 'GET') {
      const gate = getGates.shift()
      if (gate) await gate
      return reply(200, rows)
    }
    if (url === '/api/config/STY02/customary-days' && method === 'GET') return reply(200, rows2)
    if (url.includes('/customary-days') && method === 'POST') {
      const next = postQueue.shift() ?? postReply
      if (postGate) await postGate
      return reply(next?.status ?? 201, next?.body ?? june5)
    }
    return reply(404, {})
  }))
})

const user = () => userEvent.setup()

async function choose(u: ReturnType<typeof user>, name: string, option: string) {
  await u.click(screen.getByRole('combobox', { name }))
  await u.click(await screen.findByRole('option', { name: option }))
}

async function openTab(u: ReturnType<typeof user>, withOrg = true) {
  renderWithCalendar(TODAY, <ConfigManagement />)
  await u.click(await screen.findByRole('tab', { name: 'Kutymefridage' }))
  if (withOrg) await choose(u, 'Organisation', 'Styrelsen (STY01)')
}

const posts = () => calls.filter(c => c.method === 'POST')
const rowOf = (text: string) => screen.getByText(text).closest('tr') as HTMLElement

async function fillWorkedExample(u: ReturnType<typeof user>) {
  await u.click(screen.getByLabelText('Hvert år på samme dato'))
  await choose(u, 'Måned', 'juni')
  await choose(u, 'Dag', '5')
  await u.click(screen.getByLabelText('Betalt fridag'))
  await u.click(screen.getByLabelText('Fra et klokkeslæt'))
  await u.type(screen.getByLabelText('Fri fra kl.'), '12:00')
  await u.click(screen.getByLabelText('Gives til alle'))
  await u.type(screen.getByLabelText('Gælder fra'), '2026-01-05')
}

describe('"Gælder for" takes its agreements from the constraints read (ruling 83 c)', { timeout: 30000 }, () => {
  // GUARD (mutation: a fixed list of codes on the page).
  it('offers the codes of the read, one of which no list in the page knows', async () => {
    agreementCodes = ['HK', 'NY_AFTALE']
    const u = user()
    await openTab(u)
    await u.click(await screen.findByRole('combobox', { name: 'Gælder for' }))
    expect((await screen.findAllByRole('option')).map(o => o.textContent))
      .toEqual(['Alle overenskomster', 'HK', 'NY_AFTALE'])
  })

  it('[S156 RED] is off and says why when the read failed', async () => {
    constraintsFail = true
    const u = user()
    await openTab(u)
    const field = await screen.findByRole('combobox', { name: 'Gælder for' })
    const why = await screen.findByText('Overenskomsterne kunne ikke hentes.')
    expect(field).toBeDisabled()
    expect(field.getAttribute('aria-describedby')).toBe(why.id)
    // Ruling 85: a complete day cannot be added for all agreements by default.
    await fillWorkedExample(u)
    expect(screen.getByRole('button', { name: 'Tilføj' })).toBeDisabled()
  })

  // GUARD (mutation: off only when the read failed).
  it('is off, with "Tilføj", while the read is out, and on when it answers', async () => {
    let answer!: () => void
    constraintsGate = new Promise<void>(resolve => { answer = resolve })
    const u = user()
    await openTab(u)
    await fillWorkedExample(u)
    expect(screen.getByRole('combobox', { name: 'Gælder for' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Tilføj' })).toBeDisabled()
    expect(screen.queryByText('Overenskomsterne kunne ikke hentes.')).toBeNull()
    answer()
    await waitFor(() => expect(screen.getByRole('button', { name: 'Tilføj' })).toBeEnabled())
    expect(screen.getByRole('combobox', { name: 'Gælder for' })).toBeEnabled()
  })
})

describe('Kutymefridage tab', { timeout: 30000 }, () => {
  // Fact 1. Red: the tab does not exist, so opening it throws; with the entry removed the same step fails.
  it('lists the institution\'s customs in Danish, shows the pay note, and asks for an organisation first', async () => {
    rows = [june5, may15]
    const u = user()
    await openTab(u, false)
    expect(screen.getByText('Vælg en organisation for at se kutymefridage.')).toBeInTheDocument()

    await choose(u, 'Organisation', 'Styrelsen (STY01)')
    expect(await screen.findByRole('heading', { name: 'Kutymefridage og lukkedage' })).toBeInTheDocument()
    expect(calls.some(c => c.method === 'GET' && c.url === '/api/config/STY01/customary-days')).toBe(true)
    expect(screen.getByText('Bruges i månedens lønberegning fra den dato, indstillingen gælder fra.')).toBeInTheDocument()

    const yearly = (await screen.findByText('Hvert år den 5. juni')).closest('tr') as HTMLElement
    for (const t of ['Betalt fridag', 'Fra kl. 12:00', 'Gives til alle', 'Alle overenskomster', '5. januar 2026'])
      expect(within(yearly).getByText(t)).toBeInTheDocument()
    const single = rowOf('15. maj 2026')
    for (const t of ['Lukkedag', 'Hele dagen', 'Alle overenskomster', '5. januar 2026', '2. november 2026'])
      expect(within(single).getByText(t)).toBeInTheDocument()
    expect(screen.getByRole('columnheader', { name: 'Ophører fra' })).toBeInTheDocument()
  })

  // Fact 2. Red: no tab, so no form to fill; with the entry removed, the first step fails.
  it('creates with the exact body of the worked example, re-reads the list and announces it', async () => {
    const u = user()
    await openTab(u)
    await screen.findByText('Der er ikke registreret kutymefridage eller lukkedage for institutionen.')
    await fillWorkedExample(u)
    rows = [june5]
    await u.click(screen.getByRole('button', { name: 'Tilføj' }))
    await waitFor(() => expect(posts()).toHaveLength(1))
    expect(posts()[0].url).toBe('/api/config/STY01/customary-days')
    expect(posts()[0].body).toEqual({
      agreementCode: null, recurringMonth: 6, recurringDay: 5, kind: 'PAID_DAY_OFF', part: 'FROM_TIME',
      partFromTime: '12:00:00', paidMode: 'GIVEN_TO_ALL', validFrom: '2026-01-05',
    })
    expect(await screen.findByText('Hvert år den 5. juni')).toBeInTheDocument()
    expect(screen.getByRole('status')).toHaveTextContent('Dagen er gemt.')
  })

  // Fact 3. Red: no tab; with the entry removed, the first step fails.
  it('never offers a refused combination', async () => {
    const u = user()
    await openTab(u)
    await screen.findByText('Der er ikke registreret kutymefridage eller lukkedage for institutionen.')
    const submit = screen.getByRole('button', { name: 'Tilføj' })
    expect(submit).toBeDisabled()
    expect(screen.queryByLabelText('Fri fra kl.')).not.toBeInTheDocument()
    expect(screen.queryByLabelText('Antal timer (ved fuld tid)')).not.toBeInTheDocument()
    expect(screen.queryByRole('group', { name: 'Tildeling' })).not.toBeInTheDocument()

    await u.click(screen.getByLabelText('Fra et klokkeslæt'))
    expect(screen.getByLabelText('Fri fra kl.')).toBeInTheDocument()
    expect(screen.queryByLabelText('Antal timer (ved fuld tid)')).not.toBeInTheDocument()
    await u.click(screen.getByLabelText('Et antal timer'))
    expect(screen.getByLabelText('Antal timer (ved fuld tid)')).toBeInTheDocument()
    expect(screen.queryByLabelText('Fri fra kl.')).not.toBeInTheDocument()

    await u.click(screen.getByLabelText('Lukkedag'))
    expect(screen.queryByRole('group', { name: 'Tildeling' })).not.toBeInTheDocument()
    await u.click(screen.getByLabelText('Betalt fridag'))
    expect(screen.getByRole('group', { name: 'Tildeling' })).toBeInTheDocument()

    await u.click(screen.getByLabelText('Hvert år på samme dato'))
    await choose(u, 'Måned', 'februar')
    await u.click(screen.getByRole('combobox', { name: 'Dag' }))
    const days = (await screen.findAllByRole('option')).map(o => o.textContent)
    expect(days).toHaveLength(29)
    expect(days).toContain('29')
    expect(days).not.toContain('30')
    await u.keyboard('{Escape}')

    await u.click(screen.getByLabelText('Hele dagen'))
    await u.click(screen.getByLabelText('Gives til alle'))
    await choose(u, 'Dag', '29')
    expect(submit).toBeDisabled()
    await u.type(screen.getByLabelText('Gælder fra'), '2026-01-05')
    expect(submit).toBeEnabled()
  })

  // Fact 4. Red: no tab; with the entry removed, the first step fails.
  it('withdraws from a date after its start and reinstates from its end', async () => {
    rows = [june5, may15]
    const u = user()
    await openTab(u)
    const open = (await screen.findByText('Hvert år den 5. juni')).closest('tr') as HTMLElement
    expect(within(open).queryByRole('button', { name: 'Genindfør' })).not.toBeInTheDocument()
    await u.click(within(open).getByRole('button', { name: 'Afslut' }))
    const wDate = within(open).getByLabelText('Ophører fra')
    expect(wDate).toHaveAttribute('min', '2026-01-06')
    await u.type(wDate, '2026-11-02')
    await u.click(within(open).getByRole('button', { name: 'Afslut' }))
    await waitFor(() => expect(posts()).toHaveLength(1))
    expect(posts()[0].url).toBe('/api/config/STY01/customary-days/11111111-1111-1111-1111-111111111111/withdraw')
    expect(posts()[0].body).toEqual({ validTo: '2026-11-02' })
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Dagen ophører fra 2. november 2026.'))

    const closed = rowOf('15. maj 2026')
    expect(within(closed).queryByRole('button', { name: 'Afslut' })).not.toBeInTheDocument()
    await u.click(within(closed).getByRole('button', { name: 'Genindfør' }))
    const rDate = within(closed).getByLabelText('Genindføres fra')
    expect(rDate).toHaveAttribute('min', '2026-11-02')
    await u.type(rDate, '2026-11-10')
    await u.click(within(closed).getByRole('button', { name: 'Genindfør' }))
    await waitFor(() => expect(posts()).toHaveLength(2))
    expect(posts()[1].url).toBe('/api/config/STY01/customary-days/22222222-2222-2222-2222-222222222222/reinstate')
    expect(posts()[1].body).toEqual({ validFrom: '2026-11-10' })
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Dagen er genindført fra 10. november 2026.'))
  })

  // Fact 5. Red: no tab; with the entry removed, the first step fails.
  it('shows each refusal in Danish on its field or in the form area, never the server\'s English', async () => {
    rows = [june5, may15]
    const u = user()
    await openTab(u)
    await screen.findByText('Hvert år den 5. juni')
    await u.click(screen.getByLabelText('Et antal timer'))
    await u.type(screen.getByLabelText('Antal timer (ved fuld tid)'), '5')
    await u.click(screen.getByLabelText('Betalt fridag'))
    await u.click(screen.getByLabelText('En enkelt dato'))
    await u.type(screen.getByLabelText('Dato'), '2026-05-16')
    await u.click(screen.getByLabelText('Gives til alle'))
    await u.type(screen.getByLabelText('Gælder fra'), '2026-01-05')

    postReply = {
      status: 400,
      body: {
        error: 'Customary day validation failed',
        fields: [
          { field: 'PartHours', code: 'EXCEEDS_STORAGE_LIMIT', nearestValid: null },
          { field: 'PaidMode', code: 'NOT_ALLOWED', nearestValid: null },
        ],
      },
    }
    await u.click(screen.getByRole('button', { name: 'Tilføj' }))
    const hours = screen.getByLabelText('Antal timer (ved fuld tid)')
    await waitFor(() => expect(hours).toHaveAttribute('aria-invalid', 'true'))
    const hoursErr = screen.getByText('Tallet er for stort til at blive gemt.')
    expect(hours.getAttribute('aria-describedby')).toBe(hoursErr.id)
    const modeErr = screen.getByText('Må ikke udfyldes ved dette valg.')
    const modeGroup = screen.getByRole('group', { name: 'Tildeling' })
    expect(modeGroup.getAttribute('aria-describedby')).toBe(modeErr.id)
    expect(modeGroup).not.toHaveAttribute('aria-invalid')
    for (const r of within(modeGroup).getAllByRole('radio')) expect(r).toHaveAttribute('aria-invalid', 'true')
    expect(screen.queryByText(/validation failed/)).not.toBeInTheDocument()

    const refuse = async (status: number, body: unknown, text: string) => {
      postReply = { status, body }
      await u.click(screen.getByRole('button', { name: 'Tilføj' }))
      expect(await screen.findByText(text)).toBeInTheDocument()
      expect(screen.queryByText(/overlaps|denied|already withdrawn/)).not.toBeInTheDocument()
    }
    await refuse(409, { error: 'Customary day overlaps an existing one', conflictingCustomId: june5.customId },
      'Institutionen har allerede denne dag registreret for samme overenskomst i den valgte periode.')
    await refuse(403, { error: 'Access denied', reason: 'x' },
      'Du har ikke adgang til at ændre denne institutions kutymefridage.')

    postReply = { status: 409, body: { error: 'Customary day is already withdrawn' } }
    const open = rowOf('Hvert år den 5. juni')
    await u.click(within(open).getByRole('button', { name: 'Afslut' }))
    await u.type(within(open).getByLabelText('Ophører fra'), '2026-11-02')
    await u.click(within(open).getByRole('button', { name: 'Afslut' }))
    expect(await screen.findByText('Dagen er allerede afsluttet. Genindlæs siden.')).toBeInTheDocument()
    expect(screen.queryByText(/already withdrawn/)).not.toBeInTheDocument()
  })

  // Fact 6 (ruling 14). Red: no tab; with the entry removed, the first step fails.
  it('does not offer Genindfør while another row of the same day and scope is open; else its min is the latest end', async () => {
    const a = { ...june5, validTo: '2026-11-02' }
    const b = { ...june5, customId: '33333333-3333-3333-3333-333333333333', validFrom: '2026-11-10', validTo: null }
    rows = [a, b]
    const u = user()
    await openTab(u)
    await screen.findAllByText('Hvert år den 5. juni')
    const [rowA] = screen.getAllByText('Hvert år den 5. juni').map(el => el.closest('tr') as HTMLElement)
    expect(within(rowA).queryByRole('button', { name: 'Genindfør' })).not.toBeInTheDocument()
    expect(within(rowA).queryByRole('button', { name: 'Afslut' })).not.toBeInTheDocument()
  })

  it('uses the latest end among rows of the same day and scope as the Genindfør date\'s min', async () => {
    const a = { ...june5, validTo: '2026-11-02' }
    const b = { ...june5, customId: '33333333-3333-3333-3333-333333333333', validFrom: '2026-11-10', validTo: '2026-11-16' }
    rows = [a, b]
    const u = user()
    await openTab(u)
    await screen.findAllByText('Hvert år den 5. juni')
    const [rowA] = screen.getAllByText('Hvert år den 5. juni').map(el => el.closest('tr') as HTMLElement)
    await u.click(within(rowA).getByRole('button', { name: 'Genindfør' }))
    expect(within(rowA).getByLabelText('Genindføres fra')).toHaveAttribute('min', '2026-11-16')
  })
})

// FU-3 (ruling R3 of the 14834 stack). Red conditions are named per fact; all are taken against the
// editor and page as they were before FU-3.
describe('Kutymefridage editor: isolation, unsent dates, duplicates, accessibility', { timeout: 30000 }, () => {
  const release = () => {
    let open!: () => void
    postGate = new Promise<void>(r => { open = r })
    return open
  }
  const idle = () => new Promise<void>(r => setTimeout(r, 50))
  const setDate = (el: HTMLElement, value: string) => fireEvent.change(el, { target: { value } })

  // Red: the editor is not remounted per organisation and its completion runs against whichever
  // organisation is shown, so the late save shows "Dagen er gemt." and re-reads STY01 into STY02's list.
  it('ignores a save that finishes after the organisation was switched', async () => {
    rows = [may15]
    rows2 = [dec24]
    const u = user()
    await openTab(u)
    await screen.findByText('15. maj 2026')
    await fillWorkedExample(u)
    const open = release()
    await u.click(screen.getByRole('button', { name: 'Tilføj' }))
    await waitFor(() => expect(posts()).toHaveLength(1))

    await choose(u, 'Organisation', 'Ministeriet (STY02)')
    expect(await screen.findByText('Hvert år den 24. december')).toBeInTheDocument()
    const getsBefore = calls.filter(c => c.method === 'GET' && c.url === '/api/config/STY01/customary-days').length
    rows = [may15, june5]
    open()
    await idle()

    expect(screen.getByRole('status')).toHaveTextContent('')
    expect(screen.getByText('Hvert år den 24. december')).toBeInTheDocument()
    expect(screen.queryByText('Hvert år den 5. juni')).not.toBeInTheDocument()
    expect(calls.filter(c => c.method === 'GET' && c.url === '/api/config/STY01/customary-days')).toHaveLength(getsBefore)
  })

  // Red: the confirm button only checks that a date is typed, so a below-minimum date is posted.
  it('sends no POST for a date before the minimum, past the maximum, or empty', async () => {
    rows = [june5]
    const u = user()
    await openTab(u)
    const row = (await screen.findByText('Hvert år den 5. juni')).closest('tr') as HTMLElement
    await u.click(within(row).getByRole('button', { name: 'Afslut' }))
    const date = within(row).getByLabelText('Ophører fra')
    expect(date).toHaveAttribute('max', '9999-12-30')
    const confirm = within(row).getByRole('button', { name: 'Afslut' })
    expect(confirm).toBeDisabled()
    setDate(date, '2026-01-05')
    expect(confirm).toBeDisabled()
    await u.click(confirm)
    setDate(date, '9999-12-31')
    expect(confirm).toBeDisabled()
    await u.click(confirm)
    expect(posts()).toHaveLength(0)
    setDate(date, '2026-01-06')
    expect(confirm).toBeEnabled()
  })

  // Red: a second click sends a second POST (the server's 409 then shows as a false error).
  it('sends one POST on a double click and shows no error', async () => {
    rows = [june5]
    postQueue = [{ status: 201, body: june5 }, { status: 409, body: { error: 'Customary day is already withdrawn' } }]
    const u = user()
    await openTab(u)
    const row = (await screen.findByText('Hvert år den 5. juni')).closest('tr') as HTMLElement
    await u.click(within(row).getByRole('button', { name: 'Afslut' }))
    setDate(within(row).getByLabelText('Ophører fra'), '2026-11-02')
    const open = release()
    await u.dblClick(within(row).getByRole('button', { name: 'Afslut' }))
    open()
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Dagen ophører fra 2. november 2026.'))
    expect(posts()).toHaveLength(1)
    expect(screen.queryByText('Dagen er allerede afsluttet. Genindlæs siden.')).not.toBeInTheDocument()
  })

  // Red: a result always sets the status and closes the inline form, even for a row no longer edited.
  it('ignores a result for a row action that is no longer the one being edited', async () => {
    rows = [june5, may15]
    const u = user()
    await openTab(u)
    const open = rowOf('Hvert år den 5. juni')
    await u.click(within(open).getByRole('button', { name: 'Afslut' }))
    setDate(within(open).getByLabelText('Ophører fra'), '2026-11-02')
    const done = release()
    await u.click(within(open).getByRole('button', { name: 'Afslut' }))
    await waitFor(() => expect(posts()).toHaveLength(1))
    await u.click(within(open).getByRole('button', { name: 'Annuller' }))
    await u.click(within(rowOf('15. maj 2026')).getByRole('button', { name: 'Genindfør' }))
    done()
    await idle()
    expect(screen.getByRole('status')).toHaveTextContent('')
    expect(within(rowOf('15. maj 2026')).getByLabelText('Genindføres fra')).toBeInTheDocument()
  })

  // Red: a failed confirm leaves the earlier success sentence in the live region.
  it('clears the success status when a later confirm fails', async () => {
    rows = [june5, may15]
    const u = user()
    await openTab(u)
    const open = (await screen.findByText('Hvert år den 5. juni')).closest('tr') as HTMLElement
    await u.click(within(open).getByRole('button', { name: 'Afslut' }))
    setDate(within(open).getByLabelText('Ophører fra'), '2026-11-02')
    await u.click(within(open).getByRole('button', { name: 'Afslut' }))
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Dagen ophører fra 2. november 2026.'))

    postReply = { status: 409, body: { error: 'Customary day is not withdrawn' } }
    const closed = rowOf('15. maj 2026')
    await u.click(within(closed).getByRole('button', { name: 'Genindfør' }))
    setDate(within(closed).getByLabelText('Genindføres fra'), '2026-11-10')
    await u.click(within(closed).getByRole('button', { name: 'Genindfør' }))
    expect(await screen.findByText('Dagen er ikke afsluttet. Genindlæs siden.')).toBeInTheDocument()
    expect(screen.getByRole('status')).toHaveTextContent('')
  })

  // Red: the form has no duplicate check, so "Tilføj" is enabled and no sentence is shown.
  it('disables Tilføj and says why when a listed row already holds the day for the same scope', async () => {
    rows = [june5]
    const u = user()
    await openTab(u)
    await screen.findByText('Hvert år den 5. juni')
    await fillWorkedExample(u)
    const submit = screen.getByRole('button', { name: 'Tilføj' })
    expect(submit).toBeDisabled()
    const why = screen.getByText('Institutionen har allerede denne dag registreret for samme overenskomst i den valgte periode.')
    expect(submit.getAttribute('aria-describedby')).toBe(why.id)

    await choose(u, 'Gælder for', 'HK')
    expect(submit).toBeEnabled()
    expect(submit).not.toHaveAttribute('aria-describedby')
    expect(screen.queryByText(why.textContent as string)).not.toBeInTheDocument()
  })

  // Red: no duplicate check, so it cannot tell a row that ended by the draft's start from one still running.
  it('does not block when the listed row ended on or before the draft\'s start', async () => {
    rows = [{ ...june5, validTo: '2026-01-05' }]
    const u = user()
    await openTab(u)
    await screen.findByText('Hvert år den 5. juni')
    await fillWorkedExample(u)
    expect(screen.getByRole('button', { name: 'Tilføj' })).toBeEnabled()
  })

  // Red: the Select trigger and radios carry no aria-invalid / aria-describedby.
  it('marks each refused control with aria-invalid and its message', async () => {
    const u = user()
    await openTab(u)
    await screen.findByText('Der er ikke registreret kutymefridage eller lukkedage for institutionen.')
    await fillWorkedExample(u)
    postReply = {
      status: 400,
      body: {
        error: 'x',
        fields: [
          { field: 'AgreementCode', code: 'UNKNOWN_VALUE', nearestValid: null },
          { field: 'RecurringMonth', code: 'DAY_INCOMPLETE', nearestValid: null },
          { field: 'RecurringDay', code: 'NOT_A_CALENDAR_DAY', nearestValid: null },
          { field: 'Kind', code: 'REQUIRED', nearestValid: null },
        ],
      },
    }
    await u.click(screen.getByRole('button', { name: 'Tilføj' }))
    for (const [name, text] of [
      ['Gælder for', 'Ugyldig værdi. Vælg en af de viste muligheder.'], ['Måned', 'Angiv både måned og dag.'], ['Dag', 'Datoen findes ikke.'],
    ] as const) {
      const box = await screen.findByRole('combobox', { name })
      expect(box).toHaveAttribute('aria-invalid', 'true')
      expect(box.getAttribute('aria-describedby')).toBe(screen.getByText(text).id)
    }
    const kind = screen.getByRole('group', { name: 'Type' })
    expect(kind).not.toHaveAttribute('aria-invalid')
    expect(kind.getAttribute('aria-describedby')).toBe(screen.getByText('Skal udfyldes.').id)
    for (const r of within(kind).getAllByRole('radio')) expect(r).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByLabelText('Hele dagen', { selector: 'input' })).not.toHaveAttribute('aria-invalid')
  })

  // Red: the single date input is not tied to the refusal, only its group is.
  it('ties a single-date refusal to the date input as well as the group', async () => {
    const u = user()
    await openTab(u)
    await screen.findByText('Der er ikke registreret kutymefridage eller lukkedage for institutionen.')
    await u.click(screen.getByLabelText('En enkelt dato'))
    setDate(screen.getByLabelText('Dato'), '2026-05-16')
    await u.click(screen.getByLabelText('Lukkedag'))
    await u.click(screen.getByLabelText('Hele dagen'))
    setDate(screen.getByLabelText('Gælder fra'), '2026-01-05')
    postReply = { status: 400, body: { fields: [{ field: 'SingleDate', code: 'NOT_A_CALENDAR_DAY', nearestValid: null }] } }
    await u.click(screen.getByRole('button', { name: 'Tilføj' }))
    const text = await screen.findByText('Datoen findes ikke.')
    const date = screen.getByLabelText('Dato')
    expect(date).toHaveAttribute('aria-invalid', 'true')
    expect(date.getAttribute('aria-describedby')).toBe(text.id)
    expect(screen.getByRole('group', { name: 'Hvornår' }).getAttribute('aria-describedby')).toBe(text.id)
  })

  // Red (reinstate arms): the route-specific 409 split is not pinned; a wrong mapping would pass the
  // create-only facts above.
  it('tells a reinstate that overlaps from one on a row that is not stopped', async () => {
    rows = [may15]
    const u = user()
    await openTab(u)
    const closed = rowOf('15. maj 2026')
    const reinstate = async (reply: Reply) => {
      postReply = reply
      await u.click(within(closed).getByRole('button', { name: 'Genindfør' }))
      setDate(within(closed).getByLabelText('Genindføres fra'), '2026-11-10')
      await u.click(within(closed).getByRole('button', { name: 'Genindfør' }))
    }
    await reinstate({ status: 409, body: { error: 'x', conflictingCustomId: june5.customId } })
    expect(await within(closed).findByText(
      'Institutionen har allerede denne dag registreret for samme overenskomst i den valgte periode.')).toBeInTheDocument()
    await u.click(within(closed).getByRole('button', { name: 'Annuller' }))
    await reinstate({ status: 409, body: { error: 'x' } })
    expect(await within(closed).findByText('Dagen er ikke afsluttet. Genindlæs siden.')).toBeInTheDocument()
  })

  // Red: an unknown code or a hidden control's field would otherwise show a code, nothing, or the English error.
  it('shows the generic sentence for an unknown code and the form alert for a hidden control', async () => {
    const u = user()
    await openTab(u)
    await screen.findByText('Der er ikke registreret kutymefridage eller lukkedage for institutionen.')
    await fillWorkedExample(u)
    postReply = { status: 400, body: { fields: [{ field: 'Kind', code: 'SOMETHING_NEW', nearestValid: null }] } }
    await u.click(screen.getByRole('button', { name: 'Tilføj' }))
    expect(await screen.findByText('Værdien kunne ikke gemmes.')).toHaveAttribute('id', 'cd-err-kind')
    expect(screen.queryByText('SOMETHING_NEW')).not.toBeInTheDocument()

    postReply = { status: 400, body: { fields: [{ field: 'PartHours', code: 'EXCEEDS_STORAGE_LIMIT', nearestValid: null }] } }
    await u.click(screen.getByRole('button', { name: 'Tilføj' }))
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Tallet er for stort til at blive gemt.'))
    expect(screen.getByRole('alert').id).toBe('')
    expect(screen.queryByText('Værdien kunne ikke gemmes.')).not.toBeInTheDocument()
  })
})

// FU-4 (ruling C2-R1 of the 14834 stack): a save still pending while the administrator keeps working.
// Red conditions are named per fact, taken against the editor as FU-3 left it, except the facts
// added by FU-5 (the refreshed earliest date, year 0), by FU-4's editor, and the FU-6 fact (two
// overlapping re-reads), by FU-5's.
describe('Kutymefridage editor: edits made while a save is pending', { timeout: 30000 }, () => {
  const release = () => {
    let open!: () => void
    postGate = new Promise<void>(r => { open = r })
    return open
  }
  const setDate = (el: HTMLElement, value: string) => fireEvent.change(el, { target: { value } })
  const OVERLAP = 'Institutionen har allerede denne dag registreret for samme overenskomst i den valgte periode.'
  const a = { ...june5, validTo: '2026-11-02' }
  const b = { ...june5, customId: '33333333-3333-3333-3333-333333333333', validFrom: '2026-11-10', validTo: '2026-11-16' }

  // Ruling 86 (a). Red: the fields stay on while the POST is out, and a success would empty them.
  it('[S156 RED] the create form is off while its POST is out, and on again with its values after a refusal', async () => {
    const u = user()
    await openTab(u)
    await screen.findByText('Der er ikke registreret kutymefridage eller lukkedage for institutionen.')
    await fillWorkedExample(u)
    postReply = { status: 500, body: {} }
    const done = release()
    await u.click(screen.getByRole('button', { name: 'Tilføj' }))
    await waitFor(() => expect(posts()).toHaveLength(1))
    const fields = () => [
      screen.getByRole('combobox', { name: 'Måned' }), screen.getByRole('combobox', { name: 'Gælder for' }),
      screen.getByLabelText('Betalt fridag'), screen.getByLabelText('Fri fra kl.'), screen.getByLabelText('Gælder fra'),
    ]
    for (const field of fields()) expect(field).toBeDisabled()
    done()
    await waitFor(() => expect(screen.getByLabelText('Gælder fra')).toBeEnabled())
    for (const field of fields()) expect(field).toBeEnabled()
    expect(screen.getByLabelText('Gælder fra')).toHaveValue('2026-01-05')
    expect(screen.getByLabelText('Fri fra kl.')).toHaveValue('12:00')
  })

  // Red: B's form stays open and its "Genindfør" stays enabled although A is open again (overlap).
  it('closes another row\'s open Genindfør when a late success makes it ineligible, and sends nothing for it', async () => {
    rows = [a, b]
    const u = user()
    await openTab(u)
    await screen.findAllByText('Hvert år den 5. juni')
    const rowsNow = () => screen.getAllByText('Hvert år den 5. juni').map(el => el.closest('tr') as HTMLElement)
    await u.click(within(rowsNow()[0]).getByRole('button', { name: 'Genindfør' }))
    setDate(within(rowsNow()[0]).getByLabelText('Genindføres fra'), '2026-11-20')
    const done = release()
    await u.click(within(rowsNow()[0]).getByRole('button', { name: 'Genindfør' }))
    await waitFor(() => expect(posts()).toHaveLength(1))
    await u.click(within(rowsNow()[1]).getByRole('button', { name: 'Genindfør' }))
    setDate(within(rowsNow()[1]).getByLabelText('Genindføres fra'), '2026-11-20')

    rows = [{ ...a, validTo: null }, b]
    done()
    await waitFor(() => expect(within(rowsNow()[0]).getByRole('button', { name: 'Afslut' })).toBeInTheDocument())
    expect(screen.queryByLabelText('Genindføres fra')).not.toBeInTheDocument()
    expect(within(rowsNow()[1]).queryByRole('button', { name: 'Genindfør' })).not.toBeInTheDocument()
    expect(posts()).toHaveLength(1)
  })

  // Red: the failure writes the old draft and its refusal back over the reopened form.
  it('keeps the new date when the form was cancelled and reopened during a failing save', async () => {
    rows = [june5]
    postReply = { status: 409, body: { error: 'Customary day is already withdrawn' } }
    const u = user()
    await openTab(u)
    const row = (await screen.findByText('Hvert år den 5. juni')).closest('tr') as HTMLElement
    await u.click(within(row).getByRole('button', { name: 'Afslut' }))
    setDate(within(row).getByLabelText('Ophører fra'), '2026-11-02')
    const done = release()
    await u.click(within(row).getByRole('button', { name: 'Afslut' }))
    await waitFor(() => expect(posts()).toHaveLength(1))
    await u.click(within(row).getByRole('button', { name: 'Annuller' }))
    await u.click(within(row).getByRole('button', { name: 'Afslut' }))
    setDate(within(row).getByLabelText('Ophører fra'), '2026-12-01')
    done()
    await waitFor(() => expect(within(row).getByRole('button', { name: 'Afslut' })).toBeEnabled())
    expect(within(row).getByLabelText('Ophører fra')).toHaveValue('2026-12-01')
    expect(screen.queryByText('Dagen er allerede afsluttet. Genindlæs siden.')).not.toBeInTheDocument()
  })

  // Red: the failure restores the date that was sent and shows its refusal over the edited one.
  it('keeps the edited date when the date was changed during a failing save', async () => {
    rows = [june5]
    postReply = { status: 409, body: { error: 'Customary day is already withdrawn' } }
    const u = user()
    await openTab(u)
    const row = (await screen.findByText('Hvert år den 5. juni')).closest('tr') as HTMLElement
    await u.click(within(row).getByRole('button', { name: 'Afslut' }))
    setDate(within(row).getByLabelText('Ophører fra'), '2026-11-02')
    const done = release()
    await u.click(within(row).getByRole('button', { name: 'Afslut' }))
    await waitFor(() => expect(posts()).toHaveLength(1))
    setDate(within(row).getByLabelText('Ophører fra'), '2026-12-01')
    done()
    await waitFor(() => expect(within(row).getByRole('button', { name: 'Afslut' })).toBeEnabled())
    expect(within(row).getByLabelText('Ophører fra')).toHaveValue('2026-12-01')
    expect(screen.queryByText('Dagen er allerede afsluttet. Genindlæs siden.')).not.toBeInTheDocument()
  })

  // Red: a five-digit year sorts above the minimum and below 9999 lexically, so the button is enabled
  // and one POST goes out. Both inline actions and create are checked.
  it('sends no POST for a five-digit year, on an inline action or on create', async () => {
    rows = [june5, may15]
    const u = user()
    await openTab(u)
    const open = (await screen.findByText('Hvert år den 5. juni')).closest('tr') as HTMLElement
    await u.click(within(open).getByRole('button', { name: 'Afslut' }))
    setDate(within(open).getByLabelText('Ophører fra'), '20260-11-02')
    expect(within(open).getByRole('button', { name: 'Afslut' })).toBeDisabled()
    await u.click(within(open).getByRole('button', { name: 'Afslut' }))
    await u.click(within(open).getByRole('button', { name: 'Annuller' }))
    const closed = rowOf('15. maj 2026')
    await u.click(within(closed).getByRole('button', { name: 'Genindfør' }))
    setDate(within(closed).getByLabelText('Genindføres fra'), '20260-11-10')
    expect(within(closed).getByRole('button', { name: 'Genindfør' })).toBeDisabled()
    await u.click(within(closed).getByRole('button', { name: 'Genindfør' }))

    await u.click(within(closed).getByRole('button', { name: 'Annuller' }))
    await fillWorkedExample(u)
    await choose(u, 'Gælder for', 'HK')
    setDate(screen.getByLabelText('Gælder fra'), '12026-01-05')
    expect(screen.getByRole('button', { name: 'Tilføj' })).toBeDisabled()
    await u.click(screen.getByRole('button', { name: 'Tilføj' }))
    expect(posts()).toHaveLength(0)
  })

  // Pin (passes on FU-3's editor; red when dateAllowed(f.validFrom) is weakened to a non-empty check).
  it('keeps Tilføj disabled at a start date of 9999-12-31', async () => {
    const u = user()
    await openTab(u)
    await screen.findByText('Der er ikke registreret kutymefridage eller lukkedage for institutionen.')
    await fillWorkedExample(u)
    expect(screen.getByRole('button', { name: 'Tilføj' })).toBeEnabled()
    setDate(screen.getByLabelText('Gælder fra'), '9999-12-31')
    expect(screen.getByRole('button', { name: 'Tilføj' })).toBeDisabled()
  })

  // Pin (passes on FU-3's editor; red when a late success for a row no longer edited skips the re-read).
  it('shows the changed list after a late success for a row no longer being edited', async () => {
    rows = [june5, may15]
    const u = user()
    await openTab(u)
    const open = rowOf('Hvert år den 5. juni')
    await u.click(within(open).getByRole('button', { name: 'Afslut' }))
    setDate(within(open).getByLabelText('Ophører fra'), '2026-11-02')
    const done = release()
    await u.click(within(open).getByRole('button', { name: 'Afslut' }))
    await waitFor(() => expect(posts()).toHaveLength(1))
    await u.click(within(open).getByRole('button', { name: 'Annuller' }))
    await u.click(within(rowOf('15. maj 2026')).getByRole('button', { name: 'Genindfør' }))
    rows = [{ ...june5, validTo: '2026-11-02' }, may15]
    done()
    await waitFor(() => expect(within(rowOf('Hvert år den 5. juni')).getByText('2. november 2026')).toBeInTheDocument())
    expect(screen.getByRole('status')).toHaveTextContent('')
  })

  // Red: the late failure writes the form's old copy back, so the date input's min returns to 2026-11-16.
  it('keeps a refreshed earliest date when a pending failure lands, and sends nothing from the form', async () => {
    rows = [a, b]
    const u = user()
    await openTab(u)
    await screen.findAllByText('Hvert år den 5. juni')
    const rowsNow = () => screen.getAllByText('Hvert år den 5. juni').map(el => el.closest('tr') as HTMLElement)
    await u.click(within(rowsNow()[0]).getByRole('button', { name: 'Genindfør' }))
    setDate(within(rowsNow()[0]).getByLabelText('Genindføres fra'), '2026-11-20')
    expect(within(rowsNow()[0]).getByLabelText('Genindføres fra')).toHaveAttribute('min', '2026-11-16')
    postQueue = [{ status: 409, body: { error: 'Customary day is not withdrawn' } }, { status: 201, body: june5 }]
    const done = release()
    await u.click(within(rowsNow()[0]).getByRole('button', { name: 'Genindfør' }))
    await waitFor(() => expect(posts()).toHaveLength(1))
    postGate = null

    // An unrelated create succeeds meanwhile and the re-read raises the earliest date to 2026-12-01.
    await fillWorkedExample(u)
    await choose(u, 'Gælder for', 'HK')
    rows = [a, { ...b, validTo: '2026-12-01' }]
    await u.click(screen.getByRole('button', { name: 'Tilføj' }))
    await waitFor(() => expect(within(rowsNow()[0]).getByLabelText('Genindføres fra')).toHaveAttribute('min', '2026-12-01'))
    expect(posts()).toHaveLength(2)

    done()
    await waitFor(() => expect(within(rowsNow()[0]).getByRole('button', { name: 'Genindfør' })).toHaveAttribute('aria-busy', 'false'))
    expect(await screen.findByText('Dagen er ikke afsluttet. Genindlæs siden.')).toBeInTheDocument()
    expect(within(rowsNow()[0]).getByLabelText('Genindføres fra')).toHaveAttribute('min', '2026-12-01')
    await u.click(within(rowsNow()[0]).getByRole('button', { name: 'Genindfør' }))
    expect(posts()).toHaveLength(2)
  })

  // Red: the older re-read, discarded because a newer one started, still releases the lock, so B's
  // "Genindfør" is enabled and a click sends a POST while the newest list has not arrived.
  it('keeps the lock until the newest of two overlapping re-reads settles', async () => {
    rows = [a, b]
    const u = user()
    await openTab(u)
    await screen.findAllByText('Hvert år den 5. juni')
    const rowsNow = () => screen.getAllByText('Hvert år den 5. juni').map(el => el.closest('tr') as HTMLElement)
    const listReads = () => calls.filter(c => c.method === 'GET' && c.url === '/api/config/STY01/customary-days').length
    await u.click(within(rowsNow()[0]).getByRole('button', { name: 'Genindfør' }))
    setDate(within(rowsNow()[0]).getByLabelText('Genindføres fra'), '2026-11-20')
    const savedA = release()
    await u.click(within(rowsNow()[0]).getByRole('button', { name: 'Genindfør' }))
    await waitFor(() => expect(posts()).toHaveLength(1))
    await u.click(within(rowsNow()[1]).getByRole('button', { name: 'Genindfør' }))
    setDate(within(rowsNow()[1]).getByLabelText('Genindføres fra'), '2026-11-20')

    // A succeeds: re-read R1 starts and is held. An unrelated create succeeds: R2 starts and is held.
    rows = [{ ...a, validTo: null }, b]
    let r1!: () => void
    let r2!: () => void
    getGates = [new Promise<void>(r => { r1 = r }), new Promise<void>(r => { r2 = r })]
    const readsBefore = listReads()
    savedA()
    await waitFor(() => expect(listReads()).toBe(readsBefore + 1))
    await fillWorkedExample(u)
    await choose(u, 'Gælder for', 'HK')
    await u.click(screen.getByRole('button', { name: 'Tilføj' }))
    await waitFor(() => expect(listReads()).toBe(readsBefore + 2))

    r1()
    await new Promise<void>(r => setTimeout(r, 50))
    const stillOpen = within(rowsNow()[1]).getByRole('button', { name: 'Genindfør' })
    expect(stillOpen).toBeDisabled()
    await u.click(stillOpen)
    expect(posts()).toHaveLength(2)

    r2()
    await waitFor(() => expect(screen.queryByLabelText('Genindføres fra')).not.toBeInTheDocument())
    expect(posts()).toHaveLength(2)
  })

  // Red: year 0000 is a real date to the check. Asked of the check itself, because a date input
  // (jsdom and browsers alike) drops year 0 before the editor sees it.
  it('refuses year 0 and other dates that are not real', () => {
    expect(dateAllowed('0000-01-01')).toBe(false)
    expect(dateAllowed('20260-11-02')).toBe(false)
    expect(dateAllowed('2026-02-30')).toBe(false)
    expect(dateAllowed('0001-01-01')).toBe(true)
    expect(dateAllowed('2026-11-02', '2026-11-02')).toBe(true)
  })

  // Red: the sentence is a plain paragraph, so no status region carries it.
  it('announces why Tilføj is disabled as a status', async () => {
    rows = [june5]
    const u = user()
    await openTab(u)
    await screen.findByText('Hvert år den 5. juni')
    await fillWorkedExample(u)
    const announced = screen.getAllByRole('status').find(el => el.textContent === OVERLAP)
    expect(announced).toBeDefined()
    expect(screen.getByRole('button', { name: 'Tilføj' }).getAttribute('aria-describedby')).toBe(announced?.id)
  })
})

// TASK-15014 (S150). Kind F for every fact unless marked R. Red conditions: before the change the editor
// offers "Efter anmodning", has no void and shows every row as in force.
describe('Kutymefridage editor: void, voided rows and no on-request option (AC-1.3, AC-1.5)', { timeout: 30000 }, () => {
  const future: Row = {
    ...june5, customId: '55555555-5555-5555-5555-555555555555', recurringMonth: 12, recurringDay: 24,
    kind: 'CLOSURE_DAY', part: 'WHOLE_DAY', partFromTime: null, paidMode: null, validFrom: '2026-09-01',
  }
  const futureRow = () => screen.getByText('Hvert år den 24. december').closest('tr') as HTMLElement
  const OVERLAP = 'Institutionen har allerede denne dag registreret for samme overenskomst i den valgte periode.'
  const voidedFuture = () => ({ ...future, status: 'VOIDED' })

  // Red: the Tildeling group also offers "Efter anmodning".
  it('offers only "Gives til alle" as the allocation', async () => {
    const u = user()
    await openTab(u)
    await screen.findByText('Der er ikke registreret kutymefridage eller lukkedage for institutionen.')
    await u.click(screen.getByLabelText('Betalt fridag'))
    const group = screen.getByRole('group', { name: 'Tildeling' })
    expect(within(group).getAllByRole('radio').map(r => r.getAttribute('value'))).toEqual(['GIVEN_TO_ALL'])
    expect(screen.queryByLabelText('Efter anmodning')).not.toBeInTheDocument()
  })

  // Red: no void button exists. Boundary: a row whose valid_from equals today has started and is not offered it
  // (mutation 15014/L-6: valid_from > today -> >=).
  it('offers "Gør ugyldig" only for a row whose valid_from is after today', async () => {
    const startsToday: Row = { ...future, customId: '66666666-6666-6666-6666-666666666666', recurringDay: 25, validFrom: TODAY }
    rows = [june5, startsToday, future]
    const u = user()
    await openTab(u)
    await screen.findByText('Hvert år den 24. december')
    expect(within(rowOf('Hvert år den 5. juni')).queryByRole('button', { name: 'Gør ugyldig' })).not.toBeInTheDocument()
    expect(within(rowOf('Hvert år den 25. december')).queryByRole('button', { name: 'Gør ugyldig' })).not.toBeInTheDocument()
    expect(within(futureRow()).getByRole('button', { name: 'Gør ugyldig' })).toBeInTheDocument()
  })

  // Red: the void is a one-click action named "Annullér" (the product's word for "close without doing anything").
  it('asks first: the first click posts nothing, "Annuller" closes the question, the confirmation posts the void without a body', async () => {
    rows = [june5, future]
    const u = user()
    await openTab(u)
    await screen.findByText('Hvert år den 24. december')
    expect(screen.queryByRole('button', { name: /Annullér/ })).not.toBeInTheDocument()
    await u.click(within(futureRow()).getByRole('button', { name: 'Gør ugyldig' }))
    expect(posts()).toHaveLength(0)
    expect(within(futureRow()).getByText('Gør dagen ugyldig? Det kan ikke fortrydes. Rækken bliver stående som historik.')).toBeInTheDocument()
    await u.click(within(futureRow()).getByRole('button', { name: 'Annuller' }))
    expect(posts()).toHaveLength(0)
    expect(within(futureRow()).getByRole('button', { name: 'Gør ugyldig' })).toBeInTheDocument()

    await u.click(within(futureRow()).getByRole('button', { name: 'Gør ugyldig' }))
    postReply = { status: 200, body: voidedFuture() }
    rows = [june5, voidedFuture()]
    await u.click(within(futureRow()).getByRole('button', { name: 'Ja, gør ugyldig' }))
    await waitFor(() => expect(posts()).toHaveLength(1))
    expect(posts()[0].url).toBe('/api/config/STY01/customary-days/55555555-5555-5555-5555-555555555555/void')
    expect(posts()[0].body).toBeUndefined()
    await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('Dagen er gjort ugyldig.'))
  })

  // Red: focus stays on the button that has just been replaced by the question (lost to <body>).
  it('moves focus to Annuller when the void question opens and back to "Gør ugyldig" when it closes', async () => {
    rows = [future]
    const u = user()
    await openTab(u)
    await screen.findByText('Hvert år den 24. december')
    await u.click(within(futureRow()).getByRole('button', { name: 'Gør ugyldig' }))
    await waitFor(() => expect(document.activeElement).toBe(within(futureRow()).getByRole('button', { name: 'Annuller' })))
    // The question's "Annuller" is described like the confirm button: by the question and the day.
    expect(within(futureRow()).getByRole('button', { name: 'Annuller' })).toHaveAccessibleDescription(
      /Gør dagen ugyldig\? Det kan ikke fortrydes.*Hvert år den 24. december/,
    )
    await u.click(within(futureRow()).getByRole('button', { name: 'Annuller' }))
    await waitFor(() => expect(document.activeElement).toBe(within(futureRow()).getByRole('button', { name: 'Gør ugyldig' })))
  })

  // Red: same for "Afslut" (parity), and opening it closes the void question on the row.
  it('moves focus to the date input when Afslut opens and back to Afslut when it closes; opening it closes the void question', async () => {
    rows = [future]
    const u = user()
    await openTab(u)
    await screen.findByText('Hvert år den 24. december')
    await u.click(within(futureRow()).getByRole('button', { name: 'Gør ugyldig' }))
    expect(within(futureRow()).getByText(/Gør dagen ugyldig\?/)).toBeInTheDocument()
    await u.click(within(futureRow()).getByRole('button', { name: 'Afslut' }))
    expect(within(futureRow()).queryByText(/Gør dagen ugyldig\?/)).not.toBeInTheDocument()
    await waitFor(() => expect(document.activeElement).toBe(within(futureRow()).getByLabelText('Ophører fra')))
    await u.click(within(futureRow()).getByRole('button', { name: 'Annuller' }))
    await waitFor(() => expect(document.activeElement).toBe(within(futureRow()).getByRole('button', { name: 'Afslut' })))
    // The void question did not come back with the closed Afslut form.
    expect(within(futureRow()).queryByText(/Gør dagen ugyldig\?/)).not.toBeInTheDocument()
  })

  // Red: focus is lost to <body> when the button disappears.
  it('moves focus to the row\'s day cell after the void', async () => {
    rows = [future]
    const u = user()
    await openTab(u)
    await screen.findByText('Hvert år den 24. december')
    await u.click(within(futureRow()).getByRole('button', { name: 'Gør ugyldig' }))
    postReply = { status: 200, body: voidedFuture() }
    rows = [voidedFuture()]
    await u.click(within(futureRow()).getByRole('button', { name: 'Ja, gør ugyldig' }))
    await waitFor(() => expect(document.activeElement?.id).toBe('cd-day-55555555-5555-5555-5555-555555555555'))
  })

  // Red: a voided row shows no mark and keeps its buttons; "Ophører fra" would read as open-ended.
  it('shows a voided row as history with no action, and it no longer blocks the same day', async () => {
    rows = [voidedFuture()]
    const u = user()
    await openTab(u)
    await screen.findByText('Hvert år den 24. december')
    const row = futureRow()
    expect(within(row).getByText('Gjort ugyldig')).toBeInTheDocument()
    expect(within(row).queryAllByRole('button')).toHaveLength(0)
    // The "Ophører fra" cell (7th) holds the mark, not "—" (an open end).
    expect(within(row).getAllByRole('cell')[6]).toHaveTextContent('Gjort ugyldig')
    await u.click(screen.getByLabelText('Hvert år på samme dato'))
    await choose(u, 'Måned', 'december')
    await choose(u, 'Dag', '24')
    await u.type(screen.getByLabelText('Gælder fra'), '2026-09-01')
    expect(screen.queryByText(OVERLAP)).not.toBeInTheDocument()
  })

  // Red: the 409 is shown as the withdraw/overlap sentence, not as a started day pointing to Afslut.
  it('names "Afslut" when the server says the day has already started, and shows a voided race', async () => {
    rows = [future]
    const u = user()
    await openTab(u)
    await screen.findByText('Hvert år den 24. december')
    postReply = { status: 409, body: { error: 'Customary day has already started' } }
    await u.click(within(futureRow()).getByRole('button', { name: 'Gør ugyldig' }))
    await u.click(within(futureRow()).getByRole('button', { name: 'Ja, gør ugyldig' }))
    expect(await screen.findByText('Dagen er allerede trådt i kraft og kan ikke gøres ugyldig. Brug "Afslut" i stedet.')).toBeInTheDocument()
    postReply = { status: 409, body: { error: 'Customary day is voided' } }
    await u.click(within(futureRow()).getByRole('button', { name: 'Gør ugyldig' }))
    await u.click(within(futureRow()).getByRole('button', { name: 'Ja, gør ugyldig' }))
    expect(await screen.findByText('Dagen er allerede gjort ugyldig.')).toBeInTheDocument()
  })

  // Red: a withdraw answered 409 "voided" leaves the dialog open and the list unrefreshed.
  it('refreshes the list when withdraw or reinstate is answered "Customary day is voided"', async () => {
    rows = [june5]
    const u = user()
    await openTab(u)
    const open = (await screen.findByText('Hvert år den 5. juni')).closest('tr') as HTMLElement
    await u.click(within(open).getByRole('button', { name: 'Afslut' }))
    await u.type(within(open).getByLabelText('Ophører fra'), '2026-11-02')
    rows = [{ ...june5, status: 'VOIDED' }]
    postReply = { status: 409, body: { error: 'Customary day is voided' } }
    await u.click(within(open).getByRole('button', { name: 'Afslut' }))
    await waitFor(() => expect(within(rowOf('Hvert år den 5. juni')).getByText('Gjort ugyldig')).toBeInTheDocument())
    expect(within(rowOf('Hvert år den 5. juni')).queryAllByRole('button')).toHaveLength(0)
    expect(screen.getByRole('status')).toHaveTextContent('Dagen er allerede gjort ugyldig.')
  })

  // Red: NOT_SUPPORTED has no Danish text, so the dialog shows the generic sentence.
  it('shows the reinstate NOT_SUPPORTED refusal as a message on the dialog', async () => {
    rows = [may15]
    const u = user()
    await openTab(u)
    const closed = rowOf('15. maj 2026')
    await u.click(within(closed).getByRole('button', { name: 'Genindfør' }))
    await u.type(within(closed).getByLabelText('Genindføres fra'), '2026-11-10')
    postReply = { status: 400, body: { fields: [{ field: 'PaidMode', code: 'NOT_SUPPORTED', nearestValid: null }] } }
    await u.click(within(closed).getByRole('button', { name: 'Genindfør' }))
    expect(
      await within(closed).findByText('Dagen har tildelingen "efter anmodning", som ikke understøttes endnu, og kan derfor ikke genindføres. Medarbejderne kan i stedet registrere orlov med løn.'),
    ).toBeInTheDocument()
  })
})
