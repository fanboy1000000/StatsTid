// S148 / TASK-14837 — AC-C11g: the HR section of the edit-person drawer (the overtime regime and
// flex membership). Every fact renders PersonDrawer in edit mode with the HR-facts routes mocked.
// Presentation only: the server stays the authority on the values and dates.
//
// Kinds (docs/AGENTS.md "RED evidence"). On code without the section, the drawer has no HR-facts
// heading and sends no HR-facts request, so the first assertion of each F fact fails:
//  (1) F  Red conditions: no "Overarbejde, merarbejde og flex" heading.
//  (2) F  Red conditions: no heading; no empty-option select to read.
//  (3) F  Red conditions: no select, so no option list and no GET for the changed date.
//  (4) F  Red conditions: no select to choose from, so no PUT request.
//  (5) F  Red conditions: no date input.
//  (6) F  Red conditions: no section inputs to be disabled.
//  (7) F  Red conditions: no select and no date input to carry a refusal.
//  (6b) F Red conditions: no section inputs to be enabled.
//  (8) R  Regression pin: a non-HR actor sees no section and no HR-facts request is sent.
// FU-1 (C1-R1, Step 5a cycle 1) facts, each with its kind and its red condition on 59bee5dd's section:
//  (a1) F Red conditions: a future date leaves Save enabled and shows no text.
//  (a2) F Red conditions: a date before the live row's start leaves Save enabled and shows no text.
//  (a3) F Red conditions: the native min on the date input blocks the drawer's own submit.
//  (b1) F Red conditions: Save and the select stay enabled while the as-of read is pending.
//  (b2) F Red conditions: a failed as-of read shows no text and leaves Save enabled.
//  (b3) R Regression pin: a deferred answer for an earlier date never changes a form saved since.
//  (c)  F Red conditions: "Mangler" is offered and OVERTIME is not preselected at 2026-03-16.
//  (d)  F Red conditions: the select shows the first allowed option, not the placeholder.
//  (e)  F Red conditions: no placeholder text and no (e2) sentence exist.
//  (f)  F Red conditions: the "reloaded" sentence shows although the re-read answered 500.
//  (g)  F Red conditions: focus stays on the Save button.
//  (h)  F Red conditions: no HR inputs are rendered without a resolved today.
//  (i1)-(i3), (i5), (i6) R Pins for the request bodies, the refreshed version header and the refusal texts.
//  (i4) F Red conditions: focus stays on the Save button (red on 59bee5dd).
// FU-3 (C2-R1, Step 5a cycle 2) facts, each with its kind, red on 83496e8a's section where F:
//  (a-gen) F Red conditions: a stale re-read of person A unlocks Save and clears "Gemmer..." for person B's pending save.
//  (b2-ph) F Red conditions: a failed read shows the first allowed option, not "Ingen ordning kan vælges".
//  (c-flex) F Red conditions: focus does not move to the radio, because the old target id pd-hrf-flex-yes does not exist.
//  (d-e3) R Pin: no agreement and nothing recorded keeps "Mangler"; a flex-only save is enabled and sends a null regime.
//  (e-msg) F Red conditions: the "gemt" message stays after a date change.
// Every case first waits until `ep-email` is enabled (each input is disabled while the drawer loads).

import { describe, it, expect, vi, beforeEach } from 'vitest'
import { screen, fireEvent, waitFor, within, render, act, cleanup } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { ToastProvider } from '../../../../components/ui/Toast'
import type { ForestMaoNode } from '../../../../hooks/useForest'
import { orgsFromForest } from '../personDrawerData'
import { PersonDrawer } from '../PersonDrawer'
import { HrFactsSection } from '../../editPerson/HrFactsSection'
import { renderWithCalendar } from '../../../../test/renderWithCalendar'

const auth = vi.hoisted(() => ({ employeeId: 'SOMEONE_ELSE', role: 'LocalHR' }))
vi.mock('../../../../contexts/AuthContext', () => ({
  useAuth: () => ({ role: auth.role, user: { employeeId: auth.employeeId, role: auth.role } }),
}))

const rlMock = vi.hoisted(() => ({
  searchPeople: vi.fn(),
  assignManager: vi.fn(),
  removeManager: vi.fn(),
  createVikar: vi.fn(),
  endVikar: vi.fn(),
  fetchActiveVikar: vi.fn(),
  fetchEmployeeLines: vi.fn(),
  fetchDirectReports: vi.fn(),
  deletePersonWithReassignment: vi.fn(),
}))
vi.mock('../../../../hooks/useReportingLines', async (importActual) => ({
  ...(await importActual<typeof import('../../../../hooks/useReportingLines')>()),
  useReportingLines: () => rlMock,
}))

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)
const mockStorage: Record<string, string> = { statstid_token: 't' }
vi.stubGlobal('localStorage', {
  getItem: (k: string) => mockStorage[k] ?? null,
  setItem: (k: string, v: string) => {
    mockStorage[k] = v
  },
  removeItem: (k: string) => {
    delete mockStorage[k]
  },
})

interface Recorded {
  url: string
  method: string
  headers: Record<string, string>
  body: Record<string, unknown> | null
}
let calls: Recorded[]

function res(status: number, json: unknown, etag?: string) {
  return {
    ok: status >= 200 && status < 300,
    status,
    headers: new Headers(etag ? { ETag: etag } : {}),
    json: async () => json,
    text: async () => JSON.stringify(json),
  } as unknown as Response
}

const TODAY = '2026-11-10'
const MISSING = 'Mangler – ikke registreret'
const PAY_NOTE =
  'Gemmes nu. Ordningen for over- og merarbejde bruges endnu ikke i nogen beregning. Om medarbejderen er omfattet af flexordningen, gemmes i hver måneds lønopgørelse, og et skift midt i en måned deler måneden i to perioder. Når en medarbejder tages ud af flexordningen, gøres flexsaldoen op på den sidste dag i ordningen.'
const HEADING = 'Overarbejde, merarbejde og flex'
const NO_AGREEMENT = 'Medarbejderen har ingen overenskomst på den valgte dato, så en ordning kan ikke vælges.'

const JONAS = {
  employeeId: 'EMP1',
  asOf: TODAY,
  agreementCode: 'HK',
  allowedOvertimeRegimes: ['OVERTIME', 'EXEMPT'],
  overtimeRegime: 'OVERTIME',
  onFlexScheme: true,
  effectiveFrom: '2026-03-02',
  liveVersion: 1,
  liveEffectiveFrom: '2026-03-02',
  liveFactsId: '11111111-1111-1111-1111-111111111111',
}
// The open row is scheduled: it starts after TODAY (TASK-15012's GET serves its id and start).
const SCHEDULED = { ...JONAS, liveVersion: 4, liveEffectiveFrom: '2026-12-01', liveFactsId: '22222222-2222-2222-2222-222222222222' }
const SEEDED = {
  ...JONAS,
  agreementCode: 'AC',
  allowedOvertimeRegimes: ['CONTRACTUAL', 'DISCRETIONARY', 'NONE'],
  overtimeRegime: null,
  effectiveFrom: '0001-01-01',
  liveEffectiveFrom: '0001-01-01',
}
const NO_ROW = { ...SEEDED, overtimeRegime: null, onFlexScheme: null, effectiveFrom: null, liveVersion: null, liveEffectiveFrom: null, liveFactsId: null }

let facts: Record<string, unknown>
let factsForDate: Record<string, Record<string, unknown>>
let putResult: Response | null
let postResult: Response | null
// A read as of this date answers 500; reads as of a date answer from its queue first (then from factsForDate).
let failAsOf: string | null
let forbidAsOf: string | null
let seqForDate: Record<string, Record<string, unknown>[]>
let readOverride: Response | null
// The balance summary the off-change warning reads (S150 TASK-15053); null answers the default recorded month.
let balanceResult: Response | null
let gates: Record<string, Promise<void> | undefined>

function setupRouter() {
  calls = []
  putResult = null
  postResult = null
  failAsOf = null
  forbidAsOf = null
  seqForDate = {}
  readOverride = null
  balanceResult = null
  gates = {}
  factsForDate = {}
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    const method = init?.method ?? 'GET'
    const rec: Recorded = {
      url,
      method,
      headers: (init?.headers ?? {}) as Record<string, string>,
      body: init?.body ? JSON.parse(init.body as string) : null,
    }
    calls.push(rec)

    if (url.includes('/hr-facts')) {
      if (method === 'PUT') return putResult ?? res(200, { employeeId: 'EMP1', version: 2 }, '"2"')
      if (method === 'POST') return postResult ?? (url.endsWith('/void') ? res(204, null) : res(200, { employeeId: 'EMP1', version: 5 }, '"5"'))
      const asOf = new URL(url, 'http://x').searchParams.get('asOf') ?? ''
      if (gates[asOf]) await gates[asOf]
      if (failAsOf === asOf) return res(500, { error: 'boom' })
      if (forbidAsOf === asOf) return res(403, { error: 'Forbidden' })
      const queued = seqForDate[asOf]?.shift()
      if (queued) return res(200, queued, facts.liveVersion != null ? `"${facts.liveVersion}"` : undefined)
      if (readOverride) return readOverride
      return res(200, factsForDate[asOf] ?? facts, facts.liveVersion != null ? `"${facts.liveVersion}"` : undefined)
    }
    if (url.includes('/api/balance/')) return balanceResult ?? res(200, { employeeId: 'EMP1', flexBalance: 4.2, flexBalanceMonth: '2026-10', flexOutcome: null })
    if (url.includes('/employee-profiles/') && method === 'GET') {
      return res(
        200,
        { employeeId: 'EMP1', partTimeFraction: 1.0, position: 'Old Title', isPartTime: false, version: 5, scheduled: null },
        '"5"',
      )
    }
    if (url.includes('/birth-date')) return res(200, { employeeId: 'EMP1', birthDate: null, version: 5 }, '"5"')
    if (url.includes('/employment-start-date'))
      return res(200, { employeeId: 'EMP1', employmentStartDate: null, version: 5 }, '"5"')
    if (url.includes('/entitlement-eligibility/'))
      return res(200, { employeeId: 'EMP1', entitlementType: 'CHILD_SICK', eligible: false, rowExists: false })
    throw new Error(`no route for ${method} ${url}`)
  })
}

function makeForest(): ForestMaoNode[] {
  return [
    {
      orgId: 'MIN01', orgName: 'Finansministeriet', orgType: 'MAO', parentOrgId: null, materializedPath: '/MIN01/', memberCount: 0,
      organisations: [
        {
          orgId: 'STY02', orgName: 'Statens IT', orgType: 'ORGANISATION', parentOrgId: 'MIN01',
          materializedPath: '/MIN01/STY02/', agreementCode: 'HK', okVersion: 'OK24', memberCount: 0, directMemberCount: 0,
          units: [
            { unitId: 'U1', organisationId: 'STY02', parentUnitId: null, type: 'kontor', name: 'Kontoret', level: 1, version: 1, directMemberCount: 0, memberCount: 0, children: [] },
          ],
        },
      ],
    },
  ]
}

function renderEdit() {
  const forest = makeForest()
  return renderWithCalendar(
    TODAY,
    <MemoryRouter>
      <ToastProvider>
        <PersonDrawer
          open
          user={{
            userId: 'EMP1', username: 'emp1', displayName: 'Karen Nielsen', email: 'k@x.dk', primaryOrgId: 'STY02',
            agreementCode: 'HK', version: 5, etag: '"5"', scheduledAgreementCode: null,
          }}
          organizations={orgsFromForest(forest)}
          forest={forest}
          currentUnitId="U1"
          onClose={vi.fn()}
          onSaved={vi.fn()}
        />
      </ToastProvider>
    </MemoryRouter>,
  )
}

beforeEach(() => {
  auth.employeeId = 'SOMEONE_ELSE'
  auth.role = 'LocalHR'
  facts = JONAS
  mockFetch.mockReset()
  rlMock.searchPeople.mockResolvedValue({ ok: true, data: { items: [], total: 0, limit: 60, offset: 0 } })
  rlMock.fetchEmployeeLines.mockResolvedValue({ ok: true, data: { active: [], history: [] } })
  rlMock.fetchDirectReports.mockResolvedValue({ ok: true, data: [] })
  rlMock.fetchActiveVikar.mockResolvedValue({ ok: true, data: { activeVikar: null } })
  setupRouter()
})

async function waitForLoaded() {
  await waitFor(() => expect(screen.getByTestId('ep-email')).toBeEnabled())
  await waitFor(() => expect(screen.queryByTestId('person-drawer-loading')).toBeNull())
}
async function waitForSection() {
  await waitForLoaded()
  await screen.findByRole('heading', { name: HEADING })
  await waitFor(() => expect(screen.getByTestId('pd-hrf-regime')).toBeEnabled())
}
const hrCalls = (method?: string) => calls.filter((c) => c.url.includes('/hr-facts') && (!method || c.method === method))
const optionTexts = () => within(screen.getByTestId('pd-hrf-regime')).queryAllByRole('option').map((o) => o.textContent)

describe('PersonDrawer — TASK-14837 the HR-facts section (AC-C11g)', () => {
  it("(1) F: shows today's facts and the pay note, and reads them as of the drawer's today", async () => {
    renderEdit()
    await waitForSection()

    expect(screen.getByTestId('pd-hrf-current-regime').textContent).toBe('Overarbejde: ret til overarbejdsbetaling')
    expect(screen.getByTestId('pd-hrf-current').textContent).toContain('fra 2. marts 2026')
    expect(screen.getByTestId('pd-hrf-current-flex').textContent).toContain('Ja')
    expect(screen.getByText(PAY_NOTE)).toBeInTheDocument()
    expect(hrCalls('GET')[0].url).toContain('/api/admin/employees/EMP1/hr-facts?asOf=2026-11-10')
  })

  it('(2) F: a seeded person shows missing with no "fra" text, offers the empty option, and saves flex alone', async () => {
    facts = SEEDED
    renderEdit()
    await waitForSection()

    expect(screen.getByTestId('pd-hrf-current-regime').textContent).toBe(MISSING)
    expect(screen.getByTestId('pd-hrf-current').textContent).not.toContain('fra')
    expect(screen.getByTestId('pd-hrf-current').textContent).not.toContain('0001')
    expect(optionTexts()[0]).toBe(MISSING)

    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    expect(screen.getByTestId('pd-hrf-save')).toBeEnabled()
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(hrCalls('PUT')).toHaveLength(1))
    expect(hrCalls('PUT')[0].headers['If-Match']).toBe('"1"')
    expect(hrCalls('PUT')[0].body).toEqual({ effectiveFrom: TODAY, overtimeRegime: null, onFlexScheme: false })
  })

  it('(2b) F: with a regime recorded the select has no empty option', async () => {
    renderEdit()
    await waitForSection()
    expect(optionTexts()).toEqual(['Overarbejde: ret til overarbejdsbetaling', 'Undtaget fra reglerne om overarbejde'])
  })

  it("(3) F: the options are the served set for the form's date, and none without an agreement", async () => {
    factsForDate['2026-04-06'] = { ...SEEDED, asOf: '2026-04-06' }
    renderEdit()
    await waitForSection()
    expect(optionTexts()).toEqual(['Overarbejde: ret til overarbejdsbetaling', 'Undtaget fra reglerne om overarbejde'])

    fireEvent.change(screen.getByTestId('pd-hrf-date'), { target: { value: '2026-04-06' } })
    await waitFor(() => expect(hrCalls('GET').some((c) => c.url.includes('asOf=2026-04-06'))).toBe(true))
    await waitFor(() =>
      expect(optionTexts()).toEqual([
        'Vælg en ordning',
        'Merarbejde: krav på godtgørelse',
        'Merarbejde: godtgørelse efter skøn',
        'Ingen godtgørelse for merarbejde',
      ]),
    )

    factsForDate['2026-01-05'] = { ...JONAS, asOf: '2026-01-05', agreementCode: null, allowedOvertimeRegimes: [] }
    fireEvent.change(screen.getByTestId('pd-hrf-date'), { target: { value: '2026-01-05' } })
    expect(await screen.findByText(NO_AGREEMENT)).toBeInTheDocument()
    expect(optionTexts()).toEqual(['Ingen ordning kan vælges'])
  })

  it('(4) F: save sends the exact request (If-Match, the chosen values and date)', async () => {
    renderEdit()
    await waitForSection()
    fireEvent.change(screen.getByTestId('pd-hrf-regime'), { target: { value: 'EXEMPT' } })
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    fireEvent.change(screen.getByTestId('pd-hrf-date'), { target: { value: '2026-04-06' } })
    await waitFor(() => expect(hrCalls('GET').some((c) => c.url.includes('asOf=2026-04-06'))).toBe(true))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-save')).toBeEnabled())
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(hrCalls('PUT')).toHaveLength(1))
    expect(hrCalls('PUT')[0].url).toContain('/api/admin/employees/EMP1/hr-facts')
    expect(hrCalls('PUT')[0].headers['If-Match']).toBe('"1"')
    expect(hrCalls('PUT')[0].body).toEqual({ effectiveFrom: '2026-04-06', overtimeRegime: 'EXEMPT', onFlexScheme: false })
    expect(await screen.findByText('Oplysningerne om overarbejde og flex er gemt.')).toBeInTheDocument()
  })

  it('(4b) F: no row sends If-None-Match, and the drawer save sends no HR-facts request', async () => {
    facts = NO_ROW
    renderEdit()
    await waitForSection()
    const before = hrCalls().length
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-yes'))
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(hrCalls('PUT')).toHaveLength(1))
    expect(hrCalls('PUT')[0].headers['If-None-Match']).toBe('*')
    expect(hrCalls('PUT')[0].headers['If-Match']).toBeUndefined()

    const putsBefore = hrCalls('PUT').length
    fireEvent.change(screen.getByTestId('ep-display-name'), { target: { value: 'Nyt Navn' } })
    fireEvent.click(screen.getByRole('button', { name: 'Gem ændringer' }))
    await waitFor(() => expect(calls.some((c) => c.method === 'PUT' && c.url.includes('/users/EMP1'))).toBe(true))
    expect(hrCalls('PUT')).toHaveLength(putsBefore)
    expect(before).toBeGreaterThan(0)
  })

  it("(5) F: the helper names today and the live row's start as the limits; the input carries no native limits", async () => {
    renderEdit()
    await waitForSection()
    const date = screen.getByTestId('pd-hrf-date')
    expect(date.hasAttribute('max')).toBe(false)
    expect(date.hasAttribute('min')).toBe(false)
    expect(screen.getByText(/ikke før 2\. marts 2026, hvor den nuværende registrering begynder\./)).toBeInTheDocument()
    expect(screen.getByTestId('pd-hrf-started-note')).toHaveTextContent('kan ikke annulleres eller erstattes')
  })

  it('(5b) F: a seeded row shows the helper without a lower limit', async () => {
    facts = SEEDED
    renderEdit()
    await waitForSection()
    const date = screen.getByTestId('pd-hrf-date')
    expect(date.hasAttribute('min')).toBe(false)
    expect(screen.getByText('Dagens dato er forvalgt. Datoen kan ligge frem i tiden.')).toBeInTheDocument()
  })

  it("(6) F: on one's own record the inputs and the save button are disabled and point at the note", async () => {
    auth.employeeId = 'EMP1'
    renderEdit()
    await waitForLoaded()
    await screen.findByRole('heading', { name: HEADING })
    await waitFor(() => expect(screen.getByTestId('pd-hrf-current')).toBeInTheDocument())

    for (const id of ['pd-hrf-regime', 'pd-hrf-flex-yes', 'pd-hrf-flex-no', 'pd-hrf-date', 'pd-hrf-save']) {
      expect(screen.getByTestId(id), id).toBeDisabled()
      expect(screen.getByTestId(id).getAttribute('aria-describedby') ?? '', id).toContain('pd-self-lock-note')
    }
    expect(hrCalls('GET')).toHaveLength(1)
    expect(hrCalls('PUT')).toHaveLength(0)
  })

  it("(6b) F: on another person's record none is disabled by the lock", async () => {
    renderEdit()
    await waitForSection()
    for (const id of ['pd-hrf-regime', 'pd-hrf-flex-yes', 'pd-hrf-flex-no', 'pd-hrf-date']) {
      expect(screen.getByTestId(id), id).toBeEnabled()
    }
  })

  it('(7) F: refusals show Danish text on the field; no English from a body appears', async () => {
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-yes'))

    putResult = res(400, {
      error: 'HR facts validation failed',
      fields: [{ field: 'OvertimeRegime', code: 'NOT_ALLOWED_FOR_AGREEMENT', nearestValid: [] }],
    })
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    const text = 'Værdien kan ikke vælges for den overenskomst, medarbejderen har på den valgte dato.'
    await waitFor(() => expect(screen.getByTestId('pd-hrf-regime').getAttribute('aria-invalid')).toBe('true'))
    expect(screen.getByTestId('pd-hrf-regime').getAttribute('aria-describedby')).toContain('pd-hrf-regime-error')
    expect(document.getElementById('pd-hrf-regime-error')?.textContent).toBe(text)
    expect(screen.queryByText(/validation failed/i)).toBeNull()

    putResult = res(412, { error: 'Version mismatch' })
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    expect(
      await screen.findByText('Oplysningerne er ændret i mellemtiden. De er indlæst igen; kontrollér dem, og gem igen.'),
    ).toBeInTheDocument()

    fireEvent.click(screen.getByTestId('pd-hrf-flex-yes'))
    putResult = res(409, { error: "The user's organisation changed while this request was being processed; refresh and retry." })
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    expect(
      await screen.findByText('Medarbejderen er flyttet til en anden institution i mellemtiden. Genindlæs siden.'),
    ).toBeInTheDocument()
    expect(screen.queryByText(/organisation changed/)).toBeNull()
  })

  it('(8) R: a non-HR actor sees no HR-facts section and no HR-facts request is sent', async () => {
    auth.role = 'LocalLeader'
    renderEdit()
    await waitForLoaded()
    expect(screen.queryByRole('heading', { name: HEADING })).toBeNull()
    expect(hrCalls()).toHaveLength(0)
  })
})

describe('PersonDrawer — TASK-14836 FU-1 (C1-R1): the section validates and follows its own form', () => {
  const setDate = (v: string) => fireEvent.change(screen.getByTestId('pd-hrf-date'), { target: { value: v } })
  const regimeSelect = () => screen.getByTestId('pd-hrf-regime') as HTMLSelectElement
  const shownOption = () => regimeSelect().selectedOptions[0]?.textContent
  const NO_AGREEMENT_DAY = { ...JONAS, asOf: '2026-01-05', agreementCode: null, allowedOvertimeRegimes: [], overtimeRegime: null }
  const AC_DAY = { ...SEEDED, asOf: '2026-04-06' }
  const READ_FAILED = 'Oplysningerne kunne ikke hentes. Prøv igen.'
  const CHANGED = 'Oplysningerne er ændret i mellemtiden. De er indlæst igen; kontrollér dem, og gem igen.'

  // Intentional change (S150, P-10): a date after today is no longer refused by the form.
  it('(a1) F: a date after today is accepted: no error, Save enabled, and the PUT carries the date', async () => {
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    setDate('2026-11-11')
    await waitFor(() => expect(screen.getByTestId('pd-hrf-regime')).toBeEnabled())
    expect(screen.queryByText('Datoen kan ikke ligge efter i dag.')).toBeNull()
    expect(screen.getByTestId('pd-hrf-date').getAttribute('aria-invalid')).toBeNull()
    expect(screen.getByTestId('pd-hrf-save')).toBeEnabled()
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(hrCalls('PUT')).toHaveLength(1))
    expect(hrCalls('PUT')[0].body).toMatchObject({ effectiveFrom: '2026-11-11' })
  })

  it("(a2) F: a date before the live row's start shows the ruled text, disables Save and sends no PUT", async () => {
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    setDate('2026-03-01')
    expect(await screen.findByText('Datoen kan tidligst være 2. marts 2026.')).toBeInTheDocument()
    expect(screen.getByTestId('pd-hrf-date').getAttribute('aria-invalid')).toBe('true')
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    expect(hrCalls('PUT')).toHaveLength(0)
  })

  it("(a3) F: with an invalid HR date in place, the drawer's own save still submits", async () => {
    renderEdit()
    await waitForSection()
    setDate('2026-03-01')
    expect(await screen.findByText('Datoen kan tidligst være 2. marts 2026.')).toBeInTheDocument()
    expect(screen.getByTestId('pd-hrf-date').getAttribute('form')).not.toBeNull()
    fireEvent.change(screen.getByTestId('ep-display-name'), { target: { value: 'Nyt Navn' } })
    fireEvent.click(screen.getByRole('button', { name: 'Gem ændringer' }))
    await waitFor(() => expect(calls.some((c) => c.method === 'PUT' && c.url.includes('/users/EMP1'))).toBe(true))
  })

  it('(b1) F: while the as-of read is pending the select and Save are disabled, then enabled by the answer', async () => {
    let release!: () => void
    gates['2026-04-06'] = new Promise<void>((r) => (release = r))
    factsForDate['2026-04-06'] = { ...JONAS, asOf: '2026-04-06' }
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    expect(screen.getByTestId('pd-hrf-save')).toBeEnabled()
    setDate('2026-04-06')
    await waitFor(() => expect(hrCalls('GET').some((c) => c.url.includes('asOf=2026-04-06'))).toBe(true))
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
    expect(regimeSelect()).toBeDisabled()
    release()
    await waitFor(() => expect(screen.getByTestId('pd-hrf-save')).toBeEnabled())
    expect(regimeSelect()).toBeEnabled()
  })

  it('(b2) F: a failed as-of read shows the ruled text and keeps Save and the select disabled', async () => {
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    readOverride = res(500, { error: 'boom' })
    setDate('2026-04-06')
    await waitFor(() => expect(screen.getByTestId('pd-hrf-status').textContent).toContain(READ_FAILED))
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
    expect(regimeSelect()).toBeDisabled()
  })

  it('(b2-ph) F: from the placeholder state, a failed read for a new date shows "Ingen ordning kan vælges" as the selected option', async () => {
    factsForDate['2026-04-06'] = { ...AC_DAY }
    renderEdit()
    await waitForSection()
    setDate('2026-04-06')
    await waitFor(() => expect(shownOption()).toBe('Vælg en ordning'))
    readOverride = res(500, { error: 'boom' })
    setDate('2026-05-04')
    await waitFor(() => expect(screen.getByTestId('pd-hrf-status').textContent).toContain(READ_FAILED))
    expect(regimeSelect()).toBeDisabled()
    expect(regimeSelect().value).toBe('')
    expect(shownOption()).toBe('Ingen ordning kan vælges')
    expect(regimeSelect().selectedOptions[0].disabled).toBe(true)
    expect(screen.queryByTestId('pd-hrf-regime-help')).toBeNull()
  })

  it('(b3) R: a deferred answer for an earlier date changes nothing in a form saved since', async () => {
    let release!: () => void
    gates['2026-04-06'] = new Promise<void>((r) => (release = r))
    factsForDate['2026-04-06'] = { ...AC_DAY }
    renderEdit()
    await waitForSection()
    setDate('2026-04-06')
    await waitFor(() => expect(hrCalls('GET').some((c) => c.url.includes('asOf=2026-04-06'))).toBe(true))
    setDate(TODAY)
    await waitFor(() => expect(screen.getByTestId('pd-hrf-save')).toBeEnabled())
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    expect(await screen.findByText('Oplysningerne om overarbejde og flex er gemt.')).toBeInTheDocument()
    release()
    await new Promise((r) => setTimeout(r, 30))
    expect(optionTexts()).toEqual(['Overarbejde: ret til overarbejdsbetaling', 'Undtaget fra reglerne om overarbejde'])
    expect(regimeSelect().value).toBe('OVERTIME')
  })

  it('(c) F: a regime valid at the form date is preselected there and "Mangler" is not offered', async () => {
    facts = { ...SEEDED, asOf: TODAY, overtimeRegime: null, effectiveFrom: '2026-03-02', liveEffectiveFrom: '2026-03-02' }
    factsForDate['2026-03-16'] = { ...JONAS, asOf: '2026-03-16' }
    renderEdit()
    await waitForSection()
    expect(optionTexts()[0]).toBe(MISSING)
    setDate('2026-03-16')
    await waitFor(() => expect(regimeSelect().value).toBe('OVERTIME'))
    expect(optionTexts()).not.toContain(MISSING)
    expect(shownOption()).toBe('Overarbejde: ret til overarbejdsbetaling')
  })

  it('(d) F: the select shows what the form holds: the placeholder and helper on an agreement that cannot hold the regime, the regime again on return', async () => {
    factsForDate['2026-04-06'] = { ...AC_DAY }
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    expect(regimeSelect().value).toBe('OVERTIME')
    expect(shownOption()).toBe('Overarbejde: ret til overarbejdsbetaling')
    expect(screen.getByTestId('pd-hrf-save')).toBeEnabled()

    setDate('2026-04-06')
    await waitFor(() => expect(shownOption()).toBe('Vælg en ordning'))
    expect(regimeSelect().value).toBe('')
    expect(regimeSelect().selectedOptions[0].disabled).toBe(true)
    expect(optionTexts()).not.toContain(MISSING)
    const help = screen.getByTestId('pd-hrf-regime-help')
    expect(help.textContent).toBe(
      'Den registrerede ordning kan ikke vælges for den overenskomst, medarbejderen har på den valgte dato. Vælg en anden ordning.',
    )
    expect(regimeSelect().getAttribute('aria-describedby')).toContain('pd-hrf-regime-help')
    expect(regimeSelect().getAttribute('aria-invalid')).toBeNull()
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()

    setDate(TODAY)
    await waitFor(() => expect(regimeSelect().value).toBe('OVERTIME'))
    expect(shownOption()).toBe('Overarbejde: ret til overarbejdsbetaling')
    expect(screen.queryByTestId('pd-hrf-regime-help')).toBeNull()
    expect(screen.getByTestId('pd-hrf-save')).toBeEnabled()
  })

  it('(d-e3) R: with no agreement and nothing recorded, "Mangler" stays selected and a flex-only save sends a null regime', async () => {
    facts = SEEDED
    factsForDate['2026-01-05'] = { ...SEEDED, asOf: '2026-01-05', agreementCode: null, allowedOvertimeRegimes: [] }
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    setDate('2026-01-05')
    await screen.findByTestId('pd-hrf-no-agreement')
    expect(regimeSelect()).toBeDisabled()
    expect(shownOption()).toBe(MISSING)
    expect(screen.getByTestId('pd-hrf-save')).toBeEnabled()
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(hrCalls('PUT')).toHaveLength(1))
    expect(hrCalls('PUT')[0].body).toEqual({ effectiveFrom: '2026-01-05', overtimeRegime: null, onFlexScheme: false })
  })

  it('(e-msg) F: a date change clears the saved message', async () => {
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    expect(await screen.findByText('Oplysningerne om overarbejde og flex er gemt.')).toBeInTheDocument()
    setDate('2026-11-09')
    expect(screen.queryByTestId('pd-hrf-message')).toBeNull()
  })

  it('(e) F: nothing to choose shows "Ingen ordning kan vælges" (no agreement) or the no-regimes sentence, with Save disabled', async () => {
    factsForDate['2026-01-05'] = NO_AGREEMENT_DAY
    factsForDate['2026-02-02'] = { ...JONAS, asOf: '2026-02-02', agreementCode: 'ZZ', allowedOvertimeRegimes: [], overtimeRegime: null }
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))

    setDate('2026-01-05')
    await waitFor(() => expect(shownOption()).toBe('Ingen ordning kan vælges'))
    expect(regimeSelect()).toBeDisabled()
    expect(screen.getByTestId('pd-hrf-no-agreement')).toBeInTheDocument()
    expect(screen.queryByTestId('pd-hrf-regime-help')).toBeNull()
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()

    setDate('2026-02-02')
    expect((await screen.findByTestId('pd-hrf-no-regimes')).textContent).toBe(
      'Der findes ingen ordninger for den overenskomst, medarbejderen har på den valgte dato, så en ordning kan ikke vælges.',
    )
    expect(regimeSelect()).toBeDisabled()
    expect(shownOption()).toBe('Ingen ordning kan vælges')
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
  })

  it('(f) F: a 412 whose re-read fails shows the read-failed text, never the reloaded sentence', async () => {
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    putResult = res(412, { error: 'Version mismatch' })
    readOverride = res(500, { error: 'boom' })
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-status').textContent).toContain(READ_FAILED))
    expect(screen.queryByText(CHANGED)).toBeNull()
  })

  it('(g) F: after a refused save the first invalid field has focus', async () => {
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-yes'))
    putResult = res(400, { fields: [{ field: 'OvertimeRegime', code: 'NOT_ALLOWED_FOR_AGREEMENT', nearestValid: [] }] })
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(document.activeElement).toBe(regimeSelect()))
  })

  it('(c-flex) F: a refused flex field takes focus', async () => {
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-yes'))
    putResult = res(400, { fields: [{ field: 'OnFlexScheme', code: 'UNKNOWN_VALUE' }] })
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(document.activeElement).toBe(screen.getByTestId('pd-hrf-flex-yes')))
  })

  it('(a-gen) F: a stale re-read of person A cannot unlock the Save of person B', async () => {
    const getsOf: Record<string, number> = { A: 0, B: 0 }
    const putsOf: string[] = []
    let releaseARead!: () => void
    let releaseBPut!: () => void
    const aRead = new Promise<void>((r) => (releaseARead = r))
    const bPut = new Promise<void>((r) => (releaseBPut = r))
    mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
      const who = /employees\/([^/]+)\/hr-facts/.exec(url)![1]
      if ((init?.method ?? 'GET') === 'PUT') {
        putsOf.push(who)
        if (who === 'B') await bPut
        return res(200, { employeeId: who, version: 2 }, '"2"')
      }
      getsOf[who]++
      if (who === 'A' && getsOf.A === 2) await aRead
      return res(200, { ...JONAS, employeeId: who }, '"1"')
    })
    const { rerender } = render(<HrFactsSection employeeId="A" today={TODAY} />)
    await waitFor(() => expect(screen.getByTestId('pd-hrf-save')).toBeEnabled())
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(getsOf.A).toBe(2))
    rerender(<HrFactsSection employeeId="B" today={TODAY} />)
    await waitFor(() => expect(getsOf.B).toBe(1))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-save')).toBeEnabled())
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(putsOf).toEqual(['A', 'B']))
    expect(screen.getByTestId('pd-hrf-save').textContent).toBe('Gemmer...')
    releaseARead()
    await new Promise((r) => setTimeout(r, 30))
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
    expect(screen.getByTestId('pd-hrf-save').textContent).toBe('Gemmer...')
    expect(screen.queryByTestId('pd-hrf-message')).toBeNull()
    expect(putsOf).toEqual(['A', 'B'])
    releaseBPut()
    expect(await screen.findByText('Oplysningerne om overarbejde og flex er gemt.')).toBeInTheDocument()
  })

  // Mutation 15090/L-24: a stale run clears `saving` unconditionally at the end of the run (the failure path).
  // Mutation 15090/L-25: a stale run clears `saving` unconditionally on the success path's stale returns.
  it('(r43) F: A\'s 412 re-read returning after the switch to B cannot unlock the Save of B', async () => {
    const getsOf: Record<string, number> = { A: 0, B: 0 }
    const putsOf: string[] = []
    let releaseARead!: () => void
    let releaseBPut!: () => void
    const aRead = new Promise<void>((r) => (releaseARead = r))
    const bPut = new Promise<void>((r) => (releaseBPut = r))
    mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
      const who = /employees\/([^/]+)\/hr-facts/.exec(url)![1]
      if ((init?.method ?? 'GET') === 'PUT') {
        putsOf.push(who)
        if (who === 'B') await bPut
        return who === 'A' ? res(412, { error: 'Concurrency precondition failed' }) : res(200, { employeeId: who, version: 2 }, '"2"')
      }
      getsOf[who]++
      if (who === 'A' && getsOf.A === 2) await aRead
      return res(200, { ...JONAS, employeeId: who }, '"1"')
    })
    const { rerender } = render(<HrFactsSection employeeId="A" today={TODAY} />)
    await waitFor(() => expect(screen.getByTestId('pd-hrf-save')).toBeEnabled())
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(getsOf.A).toBe(2))
    rerender(<HrFactsSection employeeId="B" today={TODAY} />)
    await waitFor(() => expect(getsOf.B).toBe(1))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-save')).toBeEnabled())
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(putsOf).toEqual(['A', 'B']))
    expect(screen.getByTestId('pd-hrf-save').textContent).toBe('Gemmer...')
    releaseARead()
    await new Promise((r) => setTimeout(r, 30))
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
    expect(screen.getByTestId('pd-hrf-save').textContent).toBe('Gemmer...')
    releaseBPut()
    expect(await screen.findByText('Oplysningerne om overarbejde og flex er gemt.')).toBeInTheDocument()
  })

  // Mutation 15090/L-33: the stale-write exit clears `saving` unconditionally (a plain setSaving(false)).
  it('(r46) F: A\'s slow write answering after the switch to B cannot unlock the Save of B', async () => {
    const putsOf: string[] = []
    let releaseAPut!: () => void
    let releaseBPut!: () => void
    const aPut = new Promise<void>((r) => (releaseAPut = r))
    const bPut = new Promise<void>((r) => (releaseBPut = r))
    mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
      const who = /employees\/([^/]+)\/hr-facts/.exec(url)![1]
      if ((init?.method ?? 'GET') === 'PUT') {
        putsOf.push(who)
        await (who === 'A' ? aPut : bPut)
        return res(200, { employeeId: who, version: 2 }, '"2"')
      }
      return res(200, { ...JONAS, employeeId: who }, '"1"')
    })
    const { rerender } = render(<HrFactsSection employeeId="A" today={TODAY} />)
    await waitFor(() => expect(screen.getByTestId('pd-hrf-save')).toBeEnabled())
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(putsOf).toEqual(['A']))
    rerender(<HrFactsSection employeeId="B" today={TODAY} />)
    await waitFor(() => expect(screen.getByTestId('pd-hrf-save')).toBeEnabled())
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(putsOf).toEqual(['A', 'B']))
    expect(screen.getByTestId('pd-hrf-save').textContent).toBe('Gemmer...')
    releaseAPut()
    await act(async () => {
      await new Promise((r) => setTimeout(r, 30))
    })
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
    expect(screen.getByTestId('pd-hrf-save').textContent).toBe('Gemmer...')
    releaseBPut()
    expect(await screen.findByText('Oplysningerne om overarbejde og flex er gemt.')).toBeInTheDocument()
  })

  // Person A's recorded values must never sit under person B (the section is not remounted on a change of person).
  // Mutation 15090/L-35: a change of person leaves the previous person's facts in state (the reset block is removed).
  it.each([
    ['403', () => res(403, { error: 'Forbidden' })],
    ['500', () => res(500, { error: 'boom' })],
    ['still loading', null],
  ] as const)('(r47) F: after the switch to B, with B\'s read %s, none of A\'s recorded values is shown', async (_name, answer) => {
    let release!: () => void
    const bGate = new Promise<void>((r) => (release = r))
    mockFetch.mockImplementation(async (url: string) => {
      const who = /employees\/([^/]+)\/hr-facts/.exec(url)![1]
      if (who === 'B') {
        if (answer == null) await bGate
        else return answer()
      }
      return res(200, { ...JONAS, employeeId: who }, '"1"')
    })
    const { rerender } = render(<HrFactsSection employeeId="A" today={TODAY} />)
    await waitFor(() => expect(screen.getByTestId('pd-hrf-save')).toBeEnabled())
    expect(screen.getByTestId('pd-hrf-current')).toBeInTheDocument()
    rerender(<HrFactsSection employeeId="B" today={TODAY} />)
    await act(async () => {
      await new Promise((r) => setTimeout(r, 30))
    })
    expect(screen.queryByTestId('pd-hrf-current')).toBeNull()
    expect(screen.queryByText(/Overarbejde: ret til overarbejdsbetaling/)).toBeNull()
    await act(async () => {
      release()
      await new Promise((r) => setTimeout(r, 30))
    })
  })

  // Mutation 15090/L-36: a retry of the previous person, when it answers, releases the retry guard unconditionally.
  // Mutation 15090/L-37: a change of person does not release the previous person's retry.
  it('(r49) F: A\'s pending retry survives the switch to B without holding or releasing B\'s retry', async () => {
    const getsOf: Record<string, number> = { A: 0, B: 0 }
    let releaseA!: () => void
    let releaseB!: () => void
    const aGate = new Promise<void>((r) => (releaseA = r))
    const bGate = new Promise<void>((r) => (releaseB = r))
    mockFetch.mockImplementation(async (url: string) => {
      const who = /employees\/([^/]+)\/hr-facts/.exec(url)![1]
      getsOf[who]++
      if (getsOf[who] === 1) return res(500, { error: 'boom' })
      if (who === 'A') await aGate
      else await bGate
      return res(200, { ...JONAS, employeeId: who }, '"1"')
    })
    const { rerender } = render(<HrFactsSection employeeId="A" today={TODAY} />)
    await waitFor(() => expect(screen.getByTestId('pd-hrf-retry')).toBeInTheDocument())
    fireEvent.click(screen.getByTestId('pd-hrf-retry'))
    expect(screen.getByTestId('pd-hrf-retry')).toHaveAttribute('aria-disabled', 'true')
    rerender(<HrFactsSection employeeId="B" today={TODAY} />)
    await waitFor(() => expect(screen.getByTestId('pd-hrf-status')).toHaveTextContent('Oplysningerne kunne ikke hentes. Prøv igen.'))
    expect(screen.getByTestId('pd-hrf-retry')).not.toHaveAttribute('aria-disabled')
    fireEvent.click(screen.getByTestId('pd-hrf-retry'))
    expect(screen.getByTestId('pd-hrf-retry')).toHaveAttribute('aria-disabled', 'true')
    await act(async () => {
      releaseA()
      await new Promise((r) => setTimeout(r, 30))
    })
    // A's late answer neither releases B's running retry nor changes B's screen.
    expect(screen.getByTestId('pd-hrf-retry')).toHaveAttribute('aria-disabled', 'true')
    await act(async () => {
      releaseB()
      await new Promise((r) => setTimeout(r, 30))
    })
    expect(screen.getByTestId('pd-hrf-save')).toBeEnabled()
    expect(screen.queryByTestId('pd-hrf-retry')).toBeNull()
  })

  // Mutation 15090/L-38: the reset block runs on every change of today, not only on a change of person.
  it('(r50) F: a change of today for the same person keeps the form mounted; a failed re-read then a retry that succeeds says the form was reset', async () => {
    let gets = 0
    mockFetch.mockImplementation(async (url: string) => {
      const who = /employees\/([^/]+)\/hr-facts/.exec(url)![1]
      gets++
      if (gets === 2) return res(500, { error: 'boom' })
      return res(200, { ...JONAS, employeeId: who }, '"1"')
    })
    const { rerender } = render(<HrFactsSection employeeId="A" today={TODAY} />)
    await waitFor(() => expect(screen.getByTestId('pd-hrf-save')).toBeEnabled())
    fireEvent.change(screen.getByTestId('pd-hrf-regime'), { target: { value: 'EXEMPT' } })
    rerender(<HrFactsSection employeeId="A" today="2026-11-11" />)
    await waitFor(() => expect(screen.getByTestId('pd-hrf-status')).toHaveTextContent('Oplysningerne kunne ikke hentes. Prøv igen.'))
    expect(screen.getByTestId('pd-hrf-current')).toBeInTheDocument()
    fireEvent.click(screen.getByTestId('pd-hrf-retry'))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-regime')).toBeEnabled())
    expect(screen.getByTestId('pd-hrf-status')).toHaveTextContent('Formularen er nulstillet til dagens oplysninger.')
  })

  // Mutation 15090/L-39: a change of person keeps A's `current` and B's read does not replace it.
  it('(r51) F: after B\'s read succeeds the form shows B\'s own values and a Save sends B\'s version, never A\'s', async () => {
    const puts: { url: string; ifMatch: string | undefined }[] = []
    mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
      const who = /employees\/([^/]+)\/hr-facts/.exec(url)![1]
      if ((init?.method ?? 'GET') === 'PUT') {
        puts.push({ url, ifMatch: (init?.headers as Record<string, string>)['If-Match'] })
        return res(200, { employeeId: who, version: 8 }, '"8"')
      }
      if (who === 'B') return res(200, { ...JONAS, employeeId: 'B', overtimeRegime: 'EXEMPT', onFlexScheme: false, liveVersion: 7 }, '"7"')
      return res(200, { ...JONAS, employeeId: 'A' }, '"1"')
    })
    const { rerender } = render(<HrFactsSection employeeId="A" today={TODAY} />)
    await waitFor(() => expect(screen.getByTestId('pd-hrf-save')).toBeEnabled())
    rerender(<HrFactsSection employeeId="B" today={TODAY} />)
    await waitFor(() => expect((screen.getByTestId('pd-hrf-regime') as HTMLSelectElement).value).toBe('EXEMPT'))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-save')).toBeEnabled())
    expect((screen.getByTestId('pd-hrf-flex-no') as HTMLInputElement).checked).toBe(true)
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(puts).toHaveLength(1))
    expect(puts[0].url).toContain('/employees/B/hr-facts')
    expect(puts[0].ifMatch).toBe('"7"')
  })

  // Mutation 15090/L-40: the previous person's edit flags are not reset on a change of person.
  it('(r52) F: edits made for A do not make B\'s recovered first load say the form was reset', async () => {
    let bGets = 0
    mockFetch.mockImplementation(async (url: string) => {
      const who = /employees\/([^/]+)\/hr-facts/.exec(url)![1]
      if (who === 'B' && ++bGets === 1) return res(500, { error: 'boom' })
      return res(200, { ...JONAS, employeeId: who }, '"1"')
    })
    const { rerender } = render(<HrFactsSection employeeId="A" today={TODAY} />)
    await waitFor(() => expect(screen.getByTestId('pd-hrf-save')).toBeEnabled())
    fireEvent.change(screen.getByTestId('pd-hrf-regime'), { target: { value: 'EXEMPT' } })
    rerender(<HrFactsSection employeeId="B" today={TODAY} />)
    await waitFor(() => expect(screen.getByTestId('pd-hrf-retry')).toBeInTheDocument())
    fireEvent.click(screen.getByTestId('pd-hrf-retry'))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-regime')).toBeEnabled())
    expect(screen.getByTestId('pd-hrf-status')).not.toHaveTextContent('Formularen er nulstillet')
  })

  // Mutation 15090/L-44: neither a successful reload nor a change of person clears the no-access ref (L-42 and L-43 together).
  it('(r53) F: after person A\'s 403, person B\'s date reads set their status lines again', async () => {
    mockFetch.mockImplementation(async (url: string) => {
      const who = /employees\/([^/]+)\/hr-facts/.exec(url)![1]
      if (who === 'A') return res(403, { error: 'Forbidden' })
      const asOf = new URL(url, 'http://x').searchParams.get('asOf')
      if (asOf === '2026-06-01')
        return res(200, { ...JONAS, employeeId: 'B', agreementCode: 'AC', allowedOvertimeRegimes: ['CONTRACTUAL', 'DISCRETIONARY', 'NONE'], overtimeRegime: null }, '"1"')
      return res(200, { ...JONAS, employeeId: 'B' }, '"1"')
    })
    const { rerender } = render(<HrFactsSection employeeId="A" today={TODAY} />)
    await waitFor(() => expect(screen.getByTestId('pd-hrf-status')).toHaveTextContent('Du har ikke adgang til at se disse oplysninger.'))
    rerender(<HrFactsSection employeeId="B" today={TODAY} />)
    await waitFor(() => expect(screen.getByTestId('pd-hrf-regime')).toBeEnabled())
    fireEvent.change(screen.getByTestId('pd-hrf-regime'), { target: { value: 'EXEMPT' } })
    fireEvent.change(screen.getByTestId('pd-hrf-date'), { target: { value: '2026-06-01' } })
    await waitFor(() => expect(screen.getByTestId('pd-hrf-status')).toHaveTextContent('Vælg en ordning for den valgte dato.'))
  })

  it('(h) F: with no resolved today the inputs are rendered disabled', async () => {
    // The drawer itself cannot mount without a calendar (other sections need it), so the section is rendered alone.
    render(<HrFactsSection employeeId="EMP1" today={null} />)
    await screen.findByRole('heading', { name: HEADING })
    for (const id of ['pd-hrf-regime', 'pd-hrf-flex-yes', 'pd-hrf-flex-no', 'pd-hrf-date', 'pd-hrf-save']) {
      expect(screen.getByTestId(id), id).toBeDisabled()
    }
    expect(hrCalls('GET')).toHaveLength(0)
  })

  it('(i1) R: the no-row save sends exactly the date, a null regime and the flex choice', async () => {
    facts = NO_ROW
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-yes'))
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(hrCalls('PUT')).toHaveLength(1))
    expect(hrCalls('PUT')[0].body).toEqual({ effectiveFrom: TODAY, overtimeRegime: null, onFlexScheme: true })
  })

  it('(i2) R: after a 412 the next save sends the refreshed version and shows the refreshed values', async () => {
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    putResult = res(412, { error: 'Version mismatch' })
    facts = { ...JONAS, liveVersion: 2, onFlexScheme: false, overtimeRegime: 'EXEMPT' }
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    expect(await screen.findByText(CHANGED)).toBeInTheDocument()
    await waitFor(() => expect(regimeSelect().value).toBe('EXEMPT'))
    expect((screen.getByTestId('pd-hrf-flex-no') as HTMLInputElement).checked).toBe(true)
    putResult = null
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(hrCalls('PUT')).toHaveLength(2))
    expect(hrCalls('PUT')[1].headers['If-Match']).toBe('"2"')
    expect(hrCalls('PUT')[1].body).toEqual({ effectiveFrom: TODAY, overtimeRegime: 'EXEMPT', onFlexScheme: false })
  })

  it('(i3) R: saving unchanged values is sent and announced as saved', async () => {
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-yes'))
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(hrCalls('PUT')).toHaveLength(1))
    expect(hrCalls('PUT')[0].body).toEqual({ effectiveFrom: TODAY, overtimeRegime: 'OVERTIME', onFlexScheme: true })
    expect(await screen.findByText('Oplysningerne om overarbejde og flex er gemt.')).toBeInTheDocument()
  })

  it('(i4) F: BEFORE_CURRENT_ROW puts its text on the date field', async () => {
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    putResult = res(400, { fields: [{ field: 'EffectiveFrom', code: 'BEFORE_CURRENT_ROW', nearestValid: ['2026-03-09'] }] })
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    // The focus is moved in an effect after the text is committed, so both are waited for.
    await waitFor(() => {
      expect(document.getElementById('pd-hrf-date-error')?.textContent).toBe('Datoen kan tidligst være 9. marts 2026.')
      expect(document.activeElement).toBe(screen.getByTestId('pd-hrf-date'))
    })
    expect(screen.getByTestId('pd-hrf-date').getAttribute('aria-invalid')).toBe('true')
  })

  it('(i5) R: 403 and 404 on save show their Danish texts', async () => {
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    putResult = res(403, { error: 'Forbidden' })
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    expect(await screen.findByText('Du har ikke adgang til at ændre disse oplysninger.')).toBeInTheDocument()
    putResult = res(404, { error: 'Not found' })
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    expect(await screen.findByText('Medarbejderen findes ikke længere.')).toBeInTheDocument()
  })

  it('(i6) R: a create 409 carrying currentVersion reloads and says the facts changed', async () => {
    facts = NO_ROW
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-yes'))
    putResult = res(409, { currentVersion: 3 })
    facts = { ...JONAS, liveVersion: 3 }
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    expect(await screen.findByText(CHANGED)).toBeInTheDocument()
    await waitFor(() => expect(regimeSelect().value).toBe('OVERTIME'))
  })
})

// TASK-15014 (S150). Kind F: before the change the form has no void or replace, refuses future dates,
// and reads every 409 without currentVersion as organisation drift.
describe('PersonDrawer — TASK-15014 scheduled HR facts: void, replace and the refusals', () => {
  const setDate = (v: string) => fireEvent.change(screen.getByTestId('pd-hrf-date'), { target: { value: v } })
  const ID = '22222222-2222-2222-2222-222222222222'
  const VOID_URL = `/api/admin/employees/EMP1/hr-facts/${ID}/void`
  const REPLACE_URL = `/api/admin/employees/EMP1/hr-facts/${ID}/replace`
  const posts = () => hrCalls('POST')
  // What the scheduled row itself holds (1 December): off the flex scheme, EXEMPT. Today's facts say the opposite.
  const PLANNED = { ...SCHEDULED, onFlexScheme: false, overtimeRegime: 'EXEMPT', effectiveFrom: '2026-12-01' }
  // An earlier period under another agreement (AC), recorded CONTRACTUAL: not what the planned row holds.
  const AC_PERIOD = {
    ...SEEDED,
    asOf: '2026-06-01',
    overtimeRegime: 'CONTRACTUAL',
    onFlexScheme: true,
    effectiveFrom: '2026-03-02',
    liveVersion: 4,
    liveEffectiveFrom: '2026-12-01',
    liveFactsId: ID,
  }
  const regimeSelect = () => screen.getByTestId('pd-hrf-regime') as HTMLSelectElement
  const flexYes = () => screen.getByTestId('pd-hrf-flex-yes') as HTMLInputElement
  const flexNo = () => screen.getByTestId('pd-hrf-flex-no') as HTMLInputElement
  const pickRegime = (v: string) => fireEvent.change(regimeSelect(), { target: { value: v } })
  const optionsLoaded = () => waitFor(() => expect(regimeSelect()).toBeEnabled())
  beforeEach(() => {
    factsForDate = { '2026-12-01': PLANNED, '2027-01-01': PLANNED }
  })
  const renderScheduled = async () => {
    facts = SCHEDULED
    renderEdit()
    await waitForSection()
  }
  // Today's read down while the planned read had failed earlier: the planned retry is then a full reload.
  const todayDownBesidePlannedFailure = async () => {
    failAsOf = '2026-12-01'
    await renderScheduled()
    // A date on or after the planned start, so Save is enabled.
    setDate('2026-12-05')
    await optionsLoaded()
    failAsOf = TODAY
    putResult = res(412, { error: 'Concurrency precondition failed' })
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(statusEl()).toHaveTextContent(READ_FAILED_TEXT))
    putResult = null
    expect(screen.getByTestId('pd-hrf-regime')).toBeDisabled()
  }

  const openReplace = async (base: Record<string, unknown> = SCHEDULED) => {
    facts = base
    renderEdit()
    await waitForSection()
    await waitFor(() => expect(screen.getByTestId('pd-hrf-replace')).toBeEnabled())
    fireEvent.click(screen.getByTestId('pd-hrf-replace'))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-date')).toHaveValue('2026-12-01'))
  }

  it('(s1) F: a scheduled open row is named with its own values; the date field is not red on load; a date before it, once edited, is refused with the void-or-replace text', async () => {
    await renderScheduled()
    const values = screen.getByTestId('pd-hrf-scheduled-values')
    expect(values).toHaveTextContent('Planlagt ændring fra 1. december 2026')
    expect(values).toHaveTextContent('Omfattet af flexordningen: Nej · Undtaget fra reglerne om overarbejde')
    expect(screen.queryByTestId('pd-hrf-started-note')).toBeNull()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    expect(screen.queryByText(/Annullér eller erstat den først/)).toBeNull()
    expect(screen.getByTestId('pd-hrf-date').getAttribute('aria-invalid')).toBeNull()
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
    setDate('2026-11-20')
    expect(
      await screen.findByText(
        'Der er en planlagt ændring fra 1. december 2026. Annullér eller erstat den først, eller vælg 1. december 2026 eller en senere dato.',
      ),
    ).toBeInTheDocument()
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
  })

  it('(s2) F: Annullér posts the void with the version and no body, re-reads, says so, and moves focus to the heading', async () => {
    await renderScheduled()
    facts = JONAS
    fireEvent.click(screen.getByTestId('pd-hrf-void'))
    expect(await screen.findByText('Den planlagte ændring er annulleret.')).toBeInTheDocument()
    expect(posts()).toHaveLength(1)
    expect(posts()[0].url).toBe(VOID_URL)
    expect(posts()[0].headers['If-Match']).toBe('"4"')
    expect(posts()[0].body).toBeNull()
    expect(screen.queryByTestId('pd-hrf-scheduled')).toBeNull()
    expect(hrCalls('GET').length).toBeGreaterThanOrEqual(2)
    expect(document.activeElement).toBe(screen.getByRole('heading', { name: HEADING }))
  })

  // 204 No Content: no body is read. After a void that reopened a predecessor the next save names its ETag version;
  // after a void that left no row it is a create (If-None-Match: *).
  const noContent = () => {
    const json = vi.fn(async () => {
      throw new Error('a 204 body must not be parsed')
    })
    const text = vi.fn(async () => {
      throw new Error('a 204 body must not be read')
    })
    return { json, text, response: { ok: true, status: 204, headers: new Headers(), json, text } as unknown as Response }
  }

  it('(s2b) F: after a void that reopened a predecessor the next save sends If-Match with its version; the 204 is never parsed', async () => {
    await renderScheduled()
    const nc = noContent()
    postResult = nc.response
    facts = { ...JONAS, liveVersion: 7 }
    fireEvent.click(screen.getByTestId('pd-hrf-void'))
    expect(await screen.findByText('Den planlagte ændring er annulleret.')).toBeInTheDocument()
    expect(nc.json).not.toHaveBeenCalled()
    expect(nc.text).not.toHaveBeenCalled()
    await optionsLoaded()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(hrCalls('PUT')).toHaveLength(1))
    expect(hrCalls('PUT')[0].headers['If-Match']).toBe('"7"')
    expect(hrCalls('PUT')[0].headers['If-None-Match']).toBeUndefined()
  })

  it('(s2c) F: after a void that left no row the next save sends If-None-Match: *', async () => {
    await renderScheduled()
    postResult = noContent().response
    facts = NO_ROW
    fireEvent.click(screen.getByTestId('pd-hrf-void'))
    expect(await screen.findByText('Den planlagte ændring er annulleret.')).toBeInTheDocument()
    await optionsLoaded()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-yes'))
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(hrCalls('PUT')).toHaveLength(1))
    expect(hrCalls('PUT')[0].headers['If-None-Match']).toBe('*')
    expect(hrCalls('PUT')[0].headers['If-Match']).toBeUndefined()
  })

  // Boundary: an open row starting today has started. Mutation 15014/L-7 (min > today -> >=) offers the controls.
  it('(s2d) F: an open row whose start equals today offers neither void nor replace', async () => {
    facts = { ...SCHEDULED, liveEffectiveFrom: TODAY }
    renderEdit()
    await waitForSection()
    expect(screen.queryByTestId('pd-hrf-void')).toBeNull()
    expect(screen.queryByTestId('pd-hrf-replace')).toBeNull()
    expect(screen.getByTestId('pd-hrf-started-note')).toBeInTheDocument()
  })

  it('(s3) F: Erstat starts from the scheduled row\'s own values; an untouched replace cannot be saved; an edit enables it and the body always carries effectiveFrom', async () => {
    await openReplace()
    expect(flexNo().checked).toBe(true)
    expect(regimeSelect().value).toBe('EXEMPT')
    expect(screen.getByTestId('pd-hrf-save')).toHaveTextContent('Gem erstatning')
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
    expect(screen.getByTestId('pd-hrf-replace-unchanged')).toHaveTextContent('Ret datoen eller en værdi for at gemme erstatningen.')
    expect(screen.getByTestId('pd-hrf-save').getAttribute('aria-describedby')).toContain('pd-hrf-replace-unchanged')
    pickRegime('OVERTIME')
    expect(screen.getByTestId('pd-hrf-save')).toBeEnabled()
    facts = JONAS
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    expect(await screen.findByText('Den planlagte ændring er erstattet.')).toBeInTheDocument()
    expect(posts()).toHaveLength(1)
    expect(posts()[0].url).toBe(REPLACE_URL)
    expect(posts()[0].headers['If-Match']).toBe('"4"')
    expect(posts()[0].body).toEqual({ effectiveFrom: '2026-12-01', overtimeRegime: 'OVERTIME', onFlexScheme: false })
    expect(hrCalls('PUT')).toHaveLength(0)
  })

  // The R-5a-98 case: today on flex, planned off flex; HR moves only the date. Mutation 15014/L-5 (pre-fill today's values).
  // Mutation 15014/L-14b (replace mode follows the date) also turns it red: the read for the new date holds other values.
  it('(s3c) F: a date-only replace sends the planned values, not today\'s and not the new date\'s', async () => {
    await openReplace()
    factsForDate['2027-01-01'] = { ...PLANNED, onFlexScheme: true, overtimeRegime: 'OVERTIME' }
    setDate('2027-01-01')
    await optionsLoaded()
    expect(flexNo().checked).toBe(true)
    expect(regimeSelect().value).toBe('EXEMPT')
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(posts()).toHaveLength(1))
    expect(posts()[0].body).toEqual({ effectiveFrom: '2027-01-01', overtimeRegime: 'EXEMPT', onFlexScheme: false })
  })

  // Doubly guarded: Save needs a usable date (dateOk) and the options read for it (optionsReady, which a cleared date
  // leaves pending); either alone keeps it disabled.
  it('(s3b) F: a replace needs a date: with the date cleared Save is disabled and nothing is sent', async () => {
    await openReplace()
    setDate('')
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    expect(posts()).toHaveLength(0)
  })

  it('(s3d) F: a 412 during replace ends replace mode: the normal save label returns and the next save is a PUT, not a replace', async () => {
    await openReplace()
    setDate('2026-12-02')
    await optionsLoaded()
    postResult = res(412, { error: 'Concurrency precondition failed' })
    facts = JONAS
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    expect(await screen.findByText(/Oplysningerne er ændret i mellemtiden/)).toBeInTheDocument()
    await waitFor(() => expect(screen.getByTestId('pd-hrf-save')).toHaveTextContent('Gem overarbejde og flex'))
    expect(screen.queryByTestId('pd-hrf-replace-cancel')).toBeNull()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(hrCalls('PUT')).toHaveLength(1))
    expect(posts()).toHaveLength(1)
  })

  it('(s4) F: a BEFORE_SCHEDULED_ROW refusal from the server reads the row in and names it', async () => {
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    putResult = res(400, {
      fields: [{ field: 'EffectiveFrom', code: 'BEFORE_SCHEDULED_ROW', nearestValid: ['2026-12-01'] }],
      scheduledFactsId: ID,
    })
    facts = SCHEDULED
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-scheduled')).toBeInTheDocument())
    expect(document.getElementById('pd-hrf-date-error')?.textContent).toContain('Der er en planlagt ændring fra 1. december 2026.')
  })

  it('(s5) F: the 409s of void and replace show their own Danish text; a drift 409 keeps the institution text; no other 409 reads as drift', async () => {
    await renderScheduled()
    postResult = res(409, { error: 'HR facts row has already started' })
    fireEvent.click(screen.getByTestId('pd-hrf-void'))
    expect(
      await screen.findByText('Registreringen er allerede trådt i kraft og kan ikke annulleres eller erstattes. Oplysningerne er indlæst igen.'),
    ).toBeInTheDocument()
    postResult = res(409, { error: 'Only the open HR facts row can be voided or replaced' })
    fireEvent.click(screen.getByTestId('pd-hrf-void'))
    expect(
      await screen.findByText('Kun den åbne registrering kan annulleres eller erstattes. Oplysningerne er indlæst igen.'),
    ).toBeInTheDocument()
    postResult = res(404, { error: 'HR facts row not found' })
    fireEvent.click(screen.getByTestId('pd-hrf-void'))
    expect(await screen.findByText('Registreringen findes ikke længere. Oplysningerne er indlæst igen.')).toBeInTheDocument()
    postResult = res(409, { error: 'Something else' })
    fireEvent.click(screen.getByTestId('pd-hrf-void'))
    expect(await screen.findByText('Værdien kunne ikke gemmes.')).toBeInTheDocument()
    expect(screen.queryByText(/flyttet til en anden institution/)).toBeNull()
    postResult = res(409, { error: "The user's organisation changed while this request was being processed; refresh and retry." })
    fireEvent.click(screen.getByTestId('pd-hrf-void'))
    expect(await screen.findByText(/flyttet til en anden institution/)).toBeInTheDocument()
  })

  it('(s6) F: NOT_AFTER_PREVIOUS_ROW and DATE_OUT_OF_RANGE show Danish text on the date', async () => {
    await openReplace()
    setDate('2026-12-02')
    await optionsLoaded()
    postResult = res(400, { fields: [{ field: 'EffectiveFrom', code: 'NOT_AFTER_PREVIOUS_ROW', nearestValid: ['2026-03-03'] }] })
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() =>
      expect(document.getElementById('pd-hrf-date-error')?.textContent).toBe(
        'Datoen skal ligge efter den foregående registrering og kan tidligst være 3. marts 2026.',
      ),
    )
    postResult = res(400, { fields: [{ field: 'EffectiveFrom', code: 'DATE_OUT_OF_RANGE', nearestValid: null }] })
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() =>
      expect(document.getElementById('pd-hrf-date-error')?.textContent).toBe(
        'Datoen ligger uden for det tilladte interval. Vælg en tidligere dato.',
      ),
    )
  })

  it('(s7) F: a started open row offers neither void nor replace, and says why', async () => {
    renderEdit()
    await waitForSection()
    expect(screen.queryByTestId('pd-hrf-void')).toBeNull()
    expect(screen.queryByTestId('pd-hrf-replace')).toBeNull()
    expect(screen.getByTestId('pd-hrf-started-note')).toHaveTextContent(
      'Den nuværende registrering er trådt i kraft og kan ikke annulleres eller erstattes. Ændringer gemmes som en ny registrering fra den dato, du vælger.',
    )
  })

  // R-5a-103: one rule for what the form shows when the date moves (formValuesForDate).
  // Mutation 15014/L-11: a disallowed regime is replaced by the one recorded for the date.
  it('(s8) F: in replace mode a date in an earlier period under another agreement clears the regime and requires a choice; nothing is substituted', async () => {
    await openReplace()
    factsForDate['2026-06-01'] = AC_PERIOD
    setDate('2026-06-01')
    await optionsLoaded()
    expect(regimeSelect().value).toBe('')
    expect(flexNo().checked).toBe(true)
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
    expect(screen.getByTestId('pd-hrf-regime-help')).toHaveTextContent(
      'Den valgte ordning kan ikke vælges for den overenskomst, medarbejderen har på den valgte dato. Vælg en anden ordning.',
    )
    // R-5a-104: a further date change keeps the requirement (mutation 15014/L-18 drops the carried flag).
    factsForDate['2026-06-02'] = AC_PERIOD
    setDate('2026-06-02')
    await optionsLoaded()
    expect(regimeSelect().value).toBe('')
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
    expect(screen.getByTestId('pd-hrf-regime-help')).toHaveTextContent('Den valgte ordning kan ikke vælges')
    expect(screen.getByTestId('pd-hrf-status')).toHaveTextContent('Vælg en ordning for den valgte dato.')
    pickRegime('CONTRACTUAL')
    expect(screen.getByTestId('pd-hrf-save')).toBeEnabled()
    // Mutation 15014/L-24: the pick does not clear the line.
    expect(screen.getByTestId('pd-hrf-status')).not.toHaveTextContent('Vælg en ordning for den valgte dato.')
    expect(screen.getByTestId('pd-hrf-status')).not.toHaveTextContent('Den valgte ordning kan ikke vælges')
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(posts()).toHaveLength(1))
    expect(posts()[0].body).toEqual({ effectiveFrom: '2026-06-02', overtimeRegime: 'CONTRACTUAL', onFlexScheme: false })
  })

  // Mutation 15014/L-12: an untouched flex value no longer follows the date.
  it('(s9) F: an ordinary save dated on or after the planned start, regime edited, flex untouched, sends the planned flex', async () => {
    await renderScheduled()
    pickRegime('EXEMPT')
    setDate('2027-01-01')
    await optionsLoaded()
    expect(flexNo().checked).toBe(true)
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(hrCalls('PUT')).toHaveLength(1))
    expect(hrCalls('PUT')[0].body).toEqual({ effectiveFrom: '2027-01-01', overtimeRegime: 'EXEMPT', onFlexScheme: false })
  })

  it('(s9b) F: the same save dated on the planned start itself sends the planned flex', async () => {
    await renderScheduled()
    pickRegime('EXEMPT')
    setDate('2026-12-01')
    await optionsLoaded()
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(hrCalls('PUT')).toHaveLength(1))
    expect(hrCalls('PUT')[0].body).toEqual({ effectiveFrom: '2026-12-01', overtimeRegime: 'EXEMPT', onFlexScheme: false })
  })

  // Mutation 15014/L-13: an edit is overwritten by the date's value.
  it('(s10) F: edited values survive a date change', async () => {
    await renderScheduled()
    // Today: flex Ja, OVERTIME. HR edits both; the read for the new date says the opposite.
    fireEvent.click(flexNo())
    pickRegime('EXEMPT')
    setDate('2026-11-20')
    await optionsLoaded()
    expect(flexNo().checked).toBe(true)
    expect(regimeSelect().value).toBe('EXEMPT')
  })

  it('(s11) F: untouched values follow the date: the planned ones from the planned start, today\'s again on return', async () => {
    await renderScheduled()
    expect(flexYes().checked).toBe(true)
    setDate('2027-01-01')
    await optionsLoaded()
    expect(flexNo().checked).toBe(true)
    expect(regimeSelect().value).toBe('EXEMPT')
    // The change is announced in the status region (mutation 15014/L-20 drops the line).
    expect(screen.getByTestId('pd-hrf-status')).toHaveTextContent('Værdierne er opdateret til den valgte dato.')
    setDate(TODAY)
    await optionsLoaded()
    expect(flexYes().checked).toBe(true)
    expect(regimeSelect().value).toBe('OVERTIME')
  })

  it('(s12) F: a failed planned read says so, offers retry, and disables Annullér and Erstat until it succeeds', async () => {
    failAsOf = '2026-12-01'
    await renderScheduled()
    expect(screen.getByTestId('pd-hrf-scheduled-failed')).toHaveTextContent('Oplysningerne kunne ikke hentes. Prøv igen.')
    expect(screen.getByTestId('pd-hrf-void')).toBeDisabled()
    expect(screen.getByTestId('pd-hrf-replace')).toBeDisabled()
    failAsOf = null
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-void')).toBeEnabled())
    expect(screen.queryByTestId('pd-hrf-scheduled-failed')).toBeNull()
    expect(screen.getByTestId('pd-hrf-scheduled-values')).toHaveTextContent('Omfattet af flexordningen: Nej')
  })

  // Mutation 15014/L-14: the planned read is accepted without comparing the open row.
  it('(s13) F: a planned read naming another version once is re-read and then accepted (4 GETs, panel not failed)', async () => {
    seqForDate['2026-12-01'] = [{ ...PLANNED, liveVersion: 9 }]
    await renderScheduled()
    await waitFor(() => expect(screen.getByTestId('pd-hrf-void')).toBeEnabled())
    expect(hrCalls('GET')).toHaveLength(4)
    expect(screen.queryByTestId('pd-hrf-scheduled-failed')).toBeNull()
  })

  it('(s13b) F: a planned read that keeps naming another row id (same version) leaves the panel failed', async () => {
    factsForDate['2026-12-01'] = { ...PLANNED, liveFactsId: '33333333-3333-3333-3333-333333333333' }
    await renderScheduled()
    expect(screen.getByTestId('pd-hrf-scheduled-failed')).toBeInTheDocument()
    expect(screen.getByTestId('pd-hrf-void')).toBeDisabled()
  })

  it('(s13c) F: a planned read that keeps naming another version (same row id) leaves the panel failed', async () => {
    factsForDate['2026-12-01'] = { ...PLANNED, liveVersion: 9 }
    await renderScheduled()
    expect(screen.getByTestId('pd-hrf-scheduled-failed')).toBeInTheDocument()
    expect(screen.getByTestId('pd-hrf-replace')).toBeDisabled()
  })

  // Mutation 15014/L-19: the retry button is disabled together with the form (inputsOff).
  it('(s12b) F: with today\'s read down beside a failed planned read, the planned retry stays enabled; the next one succeeds and focuses the heading', async () => {
    await todayDownBesidePlannedFailure()
    expect(screen.getByTestId('pd-hrf-scheduled-retry')).toBeEnabled()
    failAsOf = null
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-void')).toBeEnabled())
    expect(screen.queryByTestId('pd-hrf-scheduled-failed')).toBeNull()
    expect(document.activeElement).toBe(screen.getByRole('heading', { name: HEADING }))
  })

  // R-5a-104. Nothing is recorded today and none at the AC dates; the planned regime is EXEMPT.
  const NOTHING_TODAY = { ...SCHEDULED, overtimeRegime: null }
  const AC_NOTHING = { ...AC_PERIOD, overtimeRegime: null }
  it('(s8b) F: in replace mode the requirement survives a second date change when no regime is recorded; "Mangler" is not offered; Save stays off', async () => {
    await openReplace(NOTHING_TODAY)
    factsForDate['2026-06-01'] = AC_NOTHING
    factsForDate['2026-06-02'] = AC_NOTHING
    setDate('2026-06-01')
    await optionsLoaded()
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
    setDate('2026-06-02')
    await optionsLoaded()
    expect(regimeSelect().value).toBe('')
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
    expect(screen.getByTestId('pd-hrf-regime-help')).toHaveTextContent('Den valgte ordning kan ikke vælges')
    expect(within(regimeSelect()).queryByText('Mangler – ikke registreret')).toBeNull()
    // The status carries the short line only; the full sentence is the helper under the select (shown once).
    expect(screen.getByTestId('pd-hrf-status')).toHaveTextContent('Vælg en ordning for den valgte dato.')
    expect(screen.getByTestId('pd-hrf-status')).not.toHaveTextContent('Den valgte ordning kan ikke vælges')
  })

  it('(s8c) F: in normal mode a cleared edited regime stays required over further date changes until an explicit pick, which then stays', async () => {
    facts = NOTHING_TODAY
    renderEdit()
    await waitForSection()
    pickRegime('OVERTIME')
    factsForDate['2027-02-01'] = AC_NOTHING
    factsForDate['2027-02-02'] = AC_NOTHING
    setDate('2027-02-01')
    await optionsLoaded()
    expect(regimeSelect().value).toBe('')
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
    setDate('2027-02-02')
    await optionsLoaded()
    expect(regimeSelect().value).toBe('')
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
    expect(screen.getByTestId('pd-hrf-regime-help')).toHaveTextContent('Den valgte ordning kan ikke vælges')
    pickRegime('CONTRACTUAL')
    expect(screen.getByTestId('pd-hrf-save')).toBeEnabled()
    expect(screen.queryByTestId('pd-hrf-regime-help')).toBeNull()
    expect(screen.getByTestId('pd-hrf-status')).not.toHaveTextContent('Vælg en ordning for den valgte dato.')
    factsForDate['2027-02-03'] = AC_NOTHING
    setDate('2027-02-03')
    await optionsLoaded()
    expect(regimeSelect().value).toBe('CONTRACTUAL')
    expect(screen.getByTestId('pd-hrf-save')).toBeEnabled()
  })

  // R-5a-105: where the chosen date has no agreement the select is disabled with its own text; the status says that,
  // not "choose another regime".
  it('(s8d) F: a cleared regime on a date with no agreement says so, not "choose another"', async () => {
    await openReplace(NOTHING_TODAY)
    factsForDate['2026-06-01'] = { ...AC_NOTHING, agreementCode: null, allowedOvertimeRegimes: [] }
    setDate('2026-06-01')
    await waitFor(() => expect(screen.getByTestId('pd-hrf-no-agreement')).toBeInTheDocument())
    expect(screen.getByTestId('pd-hrf-status')).toHaveTextContent(
      'Medarbejderen har ingen overenskomst på den valgte dato, så en ordning kan ikke vælges.',
    )
    expect(screen.getByTestId('pd-hrf-status')).not.toHaveTextContent('Vælg en')
    expect(screen.queryByTestId('pd-hrf-regime-help')).toBeNull()
  })

  // TASK-15015 (S150): the retry and the status lines. Mutations 15015/L-1 .. L-7 are named at each fact.
  const READ_FAILED_TEXT = 'Oplysningerne kunne ikke hentes. Prøv igen.'
  const statusEl = () => screen.getByTestId('pd-hrf-status')
  const failTodayThenRetryable = async () => {
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    failAsOf = TODAY
    putResult = res(412, { error: 'Concurrency precondition failed' })
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(statusEl()).toHaveTextContent(READ_FAILED_TEXT))
  }

  // Mutation 15015/L-1: the status retry always calls reload() (date back to today, entries and replace mode lost).
  // Mutation 15015/L-4: no focus move to the heading after a successful retry.
  it('(r1) F: "Prøv igen" after a failed date read re-reads only that date and keeps the edits, the date and replace mode; focus goes to the heading', async () => {
    await openReplace()
    fireEvent.click(flexYes())
    pickRegime('OVERTIME')
    failAsOf = '2026-12-15'
    setDate('2026-12-15')
    await waitFor(() => expect(statusEl()).toHaveTextContent(READ_FAILED_TEXT))
    const getsBefore = hrCalls('GET').length
    failAsOf = null
    factsForDate['2026-12-15'] = { ...PLANNED, asOf: '2026-12-15' }
    fireEvent.click(screen.getByTestId('pd-hrf-retry'))
    await optionsLoaded()
    expect(screen.queryByTestId('pd-hrf-retry')).toBeNull()
    expect(screen.getByTestId('pd-hrf-date')).toHaveValue('2026-12-15')
    expect(flexYes().checked).toBe(true)
    expect(regimeSelect().value).toBe('OVERTIME')
    expect(screen.getByTestId('pd-hrf-replace-cancel')).toBeInTheDocument()
    const newGets = hrCalls('GET').slice(getsBefore).map((c) => new URL(c.url, 'http://x').searchParams.get('asOf'))
    expect(newGets).toEqual(['2026-12-15'])
    expect(document.activeElement).toBe(screen.getByRole('heading', { name: HEADING }))
  })

  // Mutation 15015/L-2: cancelReplace leaves the status message.
  it('(r2) F: "Fortryd erstatning" ends a must-choose or no-agreement line for the replacement\'s date', async () => {
    await openReplace(NOTHING_TODAY)
    factsForDate['2026-06-01'] = AC_NOTHING
    setDate('2026-06-01')
    await waitFor(() => expect(statusEl()).toHaveTextContent('Vælg en ordning for den valgte dato.'))
    fireEvent.click(screen.getByTestId('pd-hrf-replace-cancel'))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-date')).toHaveValue(TODAY))
    expect(statusEl()).not.toHaveTextContent('Vælg en')
    factsForDate['2026-06-02'] = { ...AC_NOTHING, agreementCode: null, allowedOvertimeRegimes: [] }
    fireEvent.click(screen.getByTestId('pd-hrf-replace'))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-date')).toHaveValue('2026-12-01'))
    setDate('2026-06-02')
    await waitFor(() => expect(statusEl()).toHaveTextContent('ingen overenskomst'))
    fireEvent.click(screen.getByTestId('pd-hrf-replace-cancel'))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-date')).toHaveValue(TODAY))
    expect(statusEl()).not.toHaveTextContent('ingen overenskomst')
  })

  // Mutation 15015/L-3: the retry has no in-flight guard (neither the disabled state nor the ref).
  // Mutation 15015/L-7: the retry button sits inside the role="status" element again.
  it('(r3) F: the retry is disabled while its read runs, so a second press starts no second request; it stands outside the live region', async () => {
    await failTodayThenRetryable()
    expect(within(statusEl()).queryByTestId('pd-hrf-retry')).toBeNull()
    expect(screen.getByTestId('pd-hrf-retry')).toBeEnabled()
    failAsOf = null
    let release!: () => void
    gates[TODAY] = new Promise<void>((r) => (release = r))
    const todayGets = () => hrCalls('GET').filter((c) => new URL(c.url, 'http://x').searchParams.get('asOf') === TODAY).length
    const before = todayGets()
    fireEvent.click(screen.getByTestId('pd-hrf-retry'))
    expect(screen.getByTestId('pd-hrf-retry')).toHaveAttribute('aria-disabled', 'true')
    fireEvent.click(screen.getByTestId('pd-hrf-retry'))
    expect(todayGets() - before).toBe(1)
    release()
    await waitFor(() => expect(screen.getByTestId('pd-hrf-regime')).toBeEnabled())
    expect(todayGets() - before).toBe(1)
    expect(document.activeElement).toBe(screen.getByRole('heading', { name: HEADING }))
  })

  // Mutation 15015/L-5: the no-regimes branch of the status line is replaced by the short must-choose line.
  it('(r4) F: a cleared regime on a date whose agreement has no regimes says so in the status', async () => {
    factsForDate['2026-02-02'] = { ...JONAS, asOf: '2026-02-02', agreementCode: 'ZZ', allowedOvertimeRegimes: [], overtimeRegime: null }
    renderEdit()
    await waitForSection()
    pickRegime('EXEMPT')
    setDate('2026-02-02')
    await screen.findByTestId('pd-hrf-no-regimes')
    expect(statusEl()).toHaveTextContent(
      'Der findes ingen ordninger for den overenskomst, medarbejderen har på den valgte dato, så en ordning kan ikke vælges.',
    )
    expect(statusEl()).not.toHaveTextContent('Vælg en ordning for den valgte dato.')
  })

  // Mutation 15015/L-6: a 403 read is offered "Prøv igen" again (readFailed ignores noAccess).
  it('(r5) F: a no-access (403) read shows the no-access text and no retry', async () => {
    readOverride = res(403, { error: 'Forbidden' })
    renderEdit()
    await waitFor(() => expect(statusEl()).toHaveTextContent('Du har ikke adgang til at se disse oplysninger.'))
    expect(screen.queryByTestId('pd-hrf-retry')).toBeNull()
    expect(statusEl()).not.toHaveTextContent('Prøv igen')
  })

  // TASK-15015 (S150) Step 5a cycle 2 (R-5a-107). Mutations 15015/L-8 .. L-14 are named at each fact.
  const dateFacts = (date: string, regime: string, flexOn: boolean) => ({ ...JONAS, asOf: date, overtimeRegime: regime, onFlexScheme: flexOn })
  const asOfOf = (c: Recorded) => new URL(c.url, 'http://x').searchParams.get('asOf')

  // Mutation 15015/L-8: the status retry is hidden again while the planned read has failed (`&& !plannedFailed`).
  it('(r6) F: with the planned read failed, a failed date read still offers the retry that keeps the edits', async () => {
    failAsOf = '2026-12-01'
    await renderScheduled()
    expect(screen.getByTestId('pd-hrf-scheduled-failed')).toBeInTheDocument()
    pickRegime('EXEMPT')
    fireEvent.click(flexNo())
    failAsOf = '2027-02-01'
    setDate('2027-02-01')
    await waitFor(() => expect(statusEl()).toHaveTextContent(READ_FAILED_TEXT))
    failAsOf = null
    factsForDate['2027-02-01'] = dateFacts('2027-02-01', 'OVERTIME', true)
    fireEvent.click(screen.getByTestId('pd-hrf-retry'))
    await optionsLoaded()
    expect(screen.getByTestId('pd-hrf-date')).toHaveValue('2027-02-01')
    expect(regimeSelect().value).toBe('EXEMPT')
    expect(flexNo().checked).toBe(true)
    expect(screen.getByTestId('pd-hrf-scheduled-failed')).toBeInTheDocument()
  })

  // Mutation 15015/L-9: retryRead resets the edit flags before the date read (`edited.current = { regime: false, flex: false }`).
  it('(r7) F: in normal mode the date retry keeps the picked regime and flex over the date\'s recorded values', async () => {
    renderEdit()
    await waitForSection()
    pickRegime('EXEMPT')
    fireEvent.click(flexNo())
    failAsOf = '2027-03-01'
    setDate('2027-03-01')
    await waitFor(() => expect(statusEl()).toHaveTextContent(READ_FAILED_TEXT))
    failAsOf = null
    factsForDate['2027-03-01'] = dateFacts('2027-03-01', 'OVERTIME', true)
    fireEvent.click(screen.getByTestId('pd-hrf-retry'))
    await optionsLoaded()
    expect(screen.getByTestId('pd-hrf-date')).toHaveValue('2027-03-01')
    expect(regimeSelect().value).toBe('EXEMPT')
    expect(flexNo().checked).toBe(true)
  })

  // Mutation 15015/L-10: the retry is rendered on `readFailed` only (unmounted while its read runs).
  it('(r8) F: the retry stays mounted and disabled while its read runs; a second failure leaves focus on it', async () => {
    renderEdit()
    await waitForSection()
    fireEvent.click(flexNo())
    failAsOf = '2027-03-01'
    setDate('2027-03-01')
    await waitFor(() => expect(statusEl()).toHaveTextContent(READ_FAILED_TEXT))
    const btn = screen.getByTestId('pd-hrf-retry')
    btn.focus()
    let release!: () => void
    gates['2027-03-01'] = new Promise<void>((r) => (release = r))
    fireEvent.click(btn)
    expect(screen.getByTestId('pd-hrf-retry')).toBe(btn)
    expect(btn).toHaveAttribute('aria-disabled', 'true')
    expect(btn).not.toBeDisabled()
    expect(document.activeElement).toBe(btn)
    release()
    await waitFor(() => expect(statusEl()).toHaveTextContent(READ_FAILED_TEXT))
    expect(screen.getByTestId('pd-hrf-retry')).toBe(btn)
    expect(btn).not.toHaveAttribute('aria-disabled')
    expect(document.activeElement).toBe(btn)
  })

  // Mutation 15015/L-11: the today retry does not take the read-failed text out of the live region while it runs.
  it('(r9) F: a repeated failure of today\'s read is announced: the text leaves while the read runs and returns', async () => {
    await failTodayThenRetryable()
    let release!: () => void
    gates[TODAY] = new Promise<void>((r) => (release = r))
    fireEvent.click(screen.getByTestId('pd-hrf-retry'))
    expect(statusEl()).not.toHaveTextContent(READ_FAILED_TEXT)
    expect(screen.getByTestId('pd-hrf-retry')).toHaveAttribute('aria-disabled', 'true')
    release()
    await waitFor(() => expect(statusEl()).toHaveTextContent(READ_FAILED_TEXT))
    expect(screen.getByTestId('pd-hrf-retry')).not.toHaveAttribute('aria-disabled')
  })

  // Mutation 15015/L-12: focus moves to the heading unconditionally on success.
  it('(r10) F: a slow successful retry does not take focus from a field HR moved to', async () => {
    renderEdit()
    await waitForSection()
    failAsOf = '2027-03-01'
    setDate('2027-03-01')
    await waitFor(() => expect(statusEl()).toHaveTextContent(READ_FAILED_TEXT))
    failAsOf = null
    let release!: () => void
    gates['2027-03-01'] = new Promise<void>((r) => (release = r))
    fireEvent.click(screen.getByTestId('pd-hrf-retry'))
    flexNo().focus()
    release()
    await optionsLoaded()
    expect(document.activeElement).toBe(flexNo())
  })

  // Mutation 15015/L-13: a 403 on a date read is treated as an ordinary failed read (retry offered).
  it('(r11) F: a 403 on the date read shows the no-access text and no retry, and disables the whole form', async () => {
    renderEdit()
    await waitForSection()
    readOverride = res(403, { error: 'Forbidden' })
    setDate('2027-03-01')
    await waitFor(() => expect(statusEl()).toHaveTextContent('Du har ikke adgang til at se disse oplysninger.'))
    expect(screen.queryByTestId('pd-hrf-retry')).toBeNull()
    expect(statusEl()).not.toHaveTextContent('Prøv igen')
    expect(regimeSelect()).toBeDisabled()
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
  })

  // Mutation 15015/L-14: the planned-panel retry has no in-flight guard (the ref guard removed). R-5a-108: aria-disabled while it runs.
  // Mutation 15015/L-20: the status retry is rendered on any running retry (`|| retrying`, not `=== 'status'`).
  it('(r12) F: while the planned-panel retry runs it is marked busy and a second press starts no second request', async () => {
    failAsOf = '2026-12-01'
    await renderScheduled()
    failAsOf = null
    let release!: () => void
    gates['2026-12-01'] = new Promise<void>((r) => (release = r))
    const plannedGets = () => hrCalls('GET').filter((c) => asOfOf(c) === '2026-12-01').length
    const before = plannedGets()
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    expect(screen.getByTestId('pd-hrf-scheduled-retry')).toHaveAttribute('aria-disabled', 'true')
    // R-5a-108: the status retry does not appear (greyed out, with no failure text) while the planned retry runs.
    expect(screen.queryByTestId('pd-hrf-retry')).toBeNull()
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    expect(plannedGets() - before).toBe(1)
    release()
    await waitFor(() => expect(screen.getByTestId('pd-hrf-void')).toBeEnabled())
    expect(plannedGets() - before).toBe(1)
  })

  // TASK-15015 (S150) Step 5a cycle 3 (R-5a-108). Mutations 15015/L-15 .. L-21 are named at each fact.
  const noAccessText = 'Du har ikke adgang til at se disse oplysninger.'

  // Mutation 15090/L-23: a 403 on the date read sets no section-wide state (replace, void and the date stay usable).
  it('(r13) F: after a 403 on the date read the scheduled panel offers neither replace nor void, and the date is locked', async () => {
    await renderScheduled()
    readOverride = res(403, { error: 'Forbidden' })
    setDate('2027-03-01')
    await waitFor(() => expect(statusEl()).toHaveTextContent(noAccessText))
    expect(screen.getByTestId('pd-hrf-replace')).toBeDisabled()
    expect(screen.getByTestId('pd-hrf-void')).toBeDisabled()
    expect(screen.getByTestId('pd-hrf-date')).toBeDisabled()
  })

  // Mutation 15090/L-14: a date read that succeeds sets the section ready again (it clears the no-access state).
  it('(r14) F: a planned read that answers 403 while the date changes, then a date read that succeeds: the no-access line stays and nothing is enabled', async () => {
    failAsOf = '2026-12-01'
    await renderScheduled()
    failAsOf = null
    let releasePlanned!: () => void
    let releaseDate!: () => void
    gates['2026-12-01'] = new Promise<void>((r) => (releasePlanned = r))
    gates['2027-03-01'] = new Promise<void>((r) => (releaseDate = r))
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    setDate('2027-03-01')
    readOverride = res(403, { error: 'Forbidden' })
    releasePlanned()
    await waitFor(() => expect(statusEl()).toHaveTextContent(noAccessText))
    readOverride = null
    releaseDate()
    await act(async () => {
      await new Promise((r) => setTimeout(r, 30))
    })
    expect(statusEl()).toHaveTextContent(noAccessText)
    expect(regimeSelect()).toBeDisabled()
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
    expect(screen.queryByTestId('pd-hrf-scheduled-retry')).toBeNull()
  })

  // Mutation 15015/L-17: the planned retry does not take the shown read-failed text out of the live region.
  it('(r15) F: a repeated failure of today\'s read through the planned retry is announced', async () => {
    await todayDownBesidePlannedFailure()
    let release!: () => void
    gates[TODAY] = new Promise<void>((r) => (release = r))
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    expect(statusEl()).not.toHaveTextContent(READ_FAILED_TEXT)
    release()
    await waitFor(() => expect(statusEl()).toHaveTextContent(READ_FAILED_TEXT))
  })

  // Mutation 15015/L-18: a retry that answers 403 does not move focus (its button goes away).
  it('(r16) F: a retry that answers 403 moves focus to the heading', async () => {
    renderEdit()
    await waitForSection()
    failAsOf = '2027-03-01'
    setDate('2027-03-01')
    await waitFor(() => expect(statusEl()).toHaveTextContent(READ_FAILED_TEXT))
    failAsOf = null
    readOverride = res(403, { error: 'Forbidden' })
    const btn = screen.getByTestId('pd-hrf-retry')
    btn.focus()
    fireEvent.click(btn)
    await waitFor(() => expect(statusEl()).toHaveTextContent(noAccessText))
    expect(screen.queryByTestId('pd-hrf-retry')).toBeNull()
    expect(document.activeElement).toBe(screen.getByRole('heading', { name: HEADING }))
  })

  // Mutation 15015/L-19: the planned retry's focus rule names another button id.
  it('(r17) F: a successful planned retry moves focus from its button to the heading', async () => {
    failAsOf = '2026-12-01'
    await renderScheduled()
    failAsOf = null
    const btn = screen.getByTestId('pd-hrf-scheduled-retry')
    btn.focus()
    fireEvent.click(btn)
    await waitFor(() => expect(screen.getByTestId('pd-hrf-void')).toBeEnabled())
    expect(document.activeElement).toBe(screen.getByRole('heading', { name: HEADING }))
  })

  // TASK-15015 (S150) Step 5a cycle 4 (R-5a-109). Mutations 15015/L-22 .. L-25 are named at each fact.

  // Mutation 15015/L-22: reload answers 'failed' instead of 'forbidden' for a 403 (a status retry then drops focus).
  it('(r18) F: a status retry of today\'s read that answers 403 moves focus to the heading', async () => {
    await failTodayThenRetryable()
    failAsOf = null
    readOverride = res(403, { error: 'Forbidden' })
    const btn = screen.getByTestId('pd-hrf-retry')
    btn.focus()
    fireEvent.click(btn)
    await waitFor(() => expect(statusEl()).toHaveTextContent('Du har ikke adgang til at se disse oplysninger.'))
    expect(screen.queryByTestId('pd-hrf-retry')).toBeNull()
    expect(document.activeElement).toBe(screen.getByRole('heading', { name: HEADING }))
  })

  // Mutation 15015/L-23: the planned panel offers its retry beside a no-access line.
  it('(r19) F: with a no-access line showing (a date read answered 403) the planned panel offers no retry', async () => {
    failAsOf = '2026-12-01'
    await renderScheduled()
    expect(screen.getByTestId('pd-hrf-scheduled-retry')).toBeInTheDocument()
    failAsOf = null
    readOverride = res(403, { error: 'Forbidden' })
    setDate('2027-03-01')
    await waitFor(() => expect(statusEl()).toHaveTextContent('Du har ikke adgang til at se disse oplysninger.'))
    expect(screen.queryByTestId('pd-hrf-scheduled-retry')).toBeNull()
  })

  // Mutation 15015/L-24: the status retry is not kept mounted while a planned retry has hidden the failure text.
  it('(r20) F: in the double-failure state the status retry stays mounted (busy) while the planned retry runs', async () => {
    await todayDownBesidePlannedFailure()
    const status = screen.getByTestId('pd-hrf-retry')
    let release!: () => void
    gates[TODAY] = new Promise<void>((r) => (release = r))
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    expect(statusEl()).not.toHaveTextContent(READ_FAILED_TEXT)
    expect(screen.getByTestId('pd-hrf-retry')).toBe(status)
    expect(status).toHaveAttribute('aria-disabled', 'true')
    release()
    await waitFor(() => expect(statusEl()).toHaveTextContent(READ_FAILED_TEXT))
    expect(screen.getByTestId('pd-hrf-retry')).toBe(status)
    expect(status).not.toHaveAttribute('aria-disabled')
  })

  // Mutation 15015/L-25: a planned retry does not take a date-read failure text out of the live region.
  it('(r21) F: a planned retry while only the date read had failed recovers the planned row and leaves that failure, the date and the entries as they are', async () => {
    failAsOf = '2026-12-01'
    await renderScheduled()
    pickRegime('EXEMPT')
    failAsOf = '2027-02-01'
    setDate('2027-02-01')
    await waitFor(() => expect(statusEl()).toHaveTextContent(READ_FAILED_TEXT))
    const todayBefore = hrCalls('GET').filter((c) => asOfOf(c) === TODAY).length
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-void')).toBeEnabled())
    expect(statusEl()).toHaveTextContent(READ_FAILED_TEXT)
    expect(statusEl()).not.toHaveTextContent(FORM_RESET_TEXT)
    expect(screen.getByTestId('pd-hrf-date')).toHaveValue('2027-02-01')
    expect(regimeSelect().value).toBe('EXEMPT')
    expect(hrCalls('GET').filter((c) => asOfOf(c) === TODAY).length).toBe(todayBefore)
  })

  // TASK-15090 (S150): the planned retry re-reads only the planned row while today's read stands. Mutations 15090/L-1 ..
  // are named at each fact.
  const FORM_RESET_TEXT = 'Formularen er nulstillet til dagens oplysninger.'
  const MUST_CHOOSE_TEXT = 'Vælg en ordning for den valgte dato.'
  const CHANGED_TEXT = 'Oplysningerne er ændret i mellemtiden. De er indlæst igen; kontrollér dem, og gem igen.'
  const todayGets = () => hrCalls('GET').filter((c) => asOfOf(c) === TODAY).length

  // Mutation 15090/L-1: the planned retry runs the full reload (resets the form) while today's read stands.
  it('(r22) F: the planned retry keeps the regime, flex and date HR chose, shows the planned values, reads today again not at all and says nothing of a reset', async () => {
    failAsOf = '2026-12-01'
    await renderScheduled()
    pickRegime('EXEMPT')
    fireEvent.click(flexNo())
    setDate('2027-02-01')
    await optionsLoaded()
    failAsOf = null
    const before = todayGets()
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-void')).toBeEnabled())
    expect(regimeSelect().value).toBe('EXEMPT')
    expect(flexNo().checked).toBe(true)
    expect(screen.getByTestId('pd-hrf-date')).toHaveValue('2027-02-01')
    expect(screen.getByTestId('pd-hrf-scheduled-values')).toHaveTextContent('Omfattet af flexordningen: Nej')
    expect(screen.getByTestId('pd-hrf-scheduled-values')).toHaveTextContent('Undtaget fra reglerne om overarbejde')
    expect(statusEl()).not.toHaveTextContent(FORM_RESET_TEXT)
    expect(todayGets()).toBe(before)
  })

  // Mutation 15090/L-2: the planned-only read's answer is applied without comparing the open row (id and version).
  it('(r23) F: a planned read naming another version than today\'s read falls back to the full reload and says the facts changed', async () => {
    failAsOf = '2026-12-01'
    await renderScheduled()
    failAsOf = null
    seqForDate['2026-12-01'] = [{ ...PLANNED, liveVersion: 9 }]
    const before = todayGets()
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-void')).toBeEnabled())
    expect(todayGets()).toBe(before + 1)
    expect(statusEl()).toHaveTextContent(CHANGED_TEXT)
    expect(statusEl()).not.toHaveTextContent(FORM_RESET_TEXT)
  })

  // Mutation 15090/L-3: the planned-only retry reads the planned row with a captured form generation (a date change
  // during the read drops the answer), or its answer is applied after a reload that replaced the screen.
  it('(r24) F: an edit made while the planned retry\'s read runs survives it, and no reset is announced', async () => {
    failAsOf = '2026-12-01'
    await renderScheduled()
    failAsOf = null
    let release!: () => void
    gates['2026-12-01'] = new Promise<void>((r) => (release = r))
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    pickRegime('EXEMPT')
    fireEvent.click(flexNo())
    release()
    await waitFor(() => expect(screen.getByTestId('pd-hrf-void')).toBeEnabled())
    expect(regimeSelect().value).toBe('EXEMPT')
    expect(flexNo().checked).toBe(true)
    expect(statusEl()).not.toHaveTextContent(FORM_RESET_TEXT)
  })

  // The remaining full reload through the planned retry: the planned read names a row or version other than today's
  // read did, so today's facts on screen are out of date. It resets the form and says so when HR holds entries - judged
  // after the read, so an edit made during the read counts.
  // Mutation 15090/L-21: the changed-row reload says "reset" instead of the changed text.
  it('(r25) F: an edit made while the changed-row reload reads is replaced with the changed text, never silently', async () => {
    failAsOf = '2026-12-01'
    await renderScheduled()
    failAsOf = null
    seqForDate['2026-12-01'] = [{ ...PLANNED, liveVersion: 9 }]
    // The planned read answers at once (another version); the reload's own read of today is held, and HR edits then.
    let release!: () => void
    gates[TODAY] = new Promise<void>((r) => (release = r))
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    await waitFor(() => expect(todayGets()).toBeGreaterThan(1))
    pickRegime('EXEMPT')
    release()
    await waitFor(() => expect(screen.getByTestId('pd-hrf-void')).toBeEnabled())
    expect(regimeSelect().value).toBe('OVERTIME')
    expect(statusEl()).toHaveTextContent(CHANGED_TEXT)
  })

  // Mutation 15090/L-20: a retry's start clears every message, not only the reset line.
  it('(r26) F: the must-choose line and the disabled Save survive a planned-only retry', async () => {
    failAsOf = '2026-12-01'
    await renderScheduled()
    pickRegime('EXEMPT')
    factsForDate['2026-06-01'] = AC_PERIOD
    setDate('2026-06-01')
    await waitFor(() => expect(statusEl()).toHaveTextContent(MUST_CHOOSE_TEXT))
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
    failAsOf = null
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-void')).toBeEnabled())
    expect(statusEl()).toHaveTextContent(MUST_CHOOSE_TEXT)
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
  })

  // Mutation 15090/L-6: picking a regime leaves the reset message.
  it('(r27) F: the reset message ends at the next regime pick', async () => {
    await todayDownBesidePlannedFailure()
    failAsOf = null
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    await waitFor(() => expect(statusEl()).toHaveTextContent(FORM_RESET_TEXT))
    pickRegime('EXEMPT')
    expect(statusEl()).not.toHaveTextContent(FORM_RESET_TEXT)
  })

  // Mutation 15090/L-7: changing flex leaves the reset message; L-8: a changed date alone is not counted as entries.
  it('(r28) F: the reset message ends at the next flex change; the date HR had held counts as entries', async () => {
    await todayDownBesidePlannedFailure()
    failAsOf = null
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-date')).toHaveValue(TODAY))
    await waitFor(() => expect(statusEl()).toHaveTextContent(FORM_RESET_TEXT))
    fireEvent.click(flexNo())
    expect(statusEl()).not.toHaveTextContent(FORM_RESET_TEXT)
  })

  // Mutation 15090/L-31: a retry's start leaves the reset line of the earlier retry.
  it('(r29) F: a reset message left by an earlier retry is cleared when the next retry starts, and never sits beside a later 403', async () => {
    await todayDownBesidePlannedFailure()
    failAsOf = null
    // The planned row keeps naming another version: the reload resets the form and the panel stays failed.
    factsForDate['2026-12-01'] = { ...PLANNED, liveVersion: 9 }
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    await waitFor(() => expect(statusEl()).toHaveTextContent(FORM_RESET_TEXT))
    expect(screen.getByTestId('pd-hrf-scheduled-failed')).toBeInTheDocument()
    readOverride = res(403, { error: 'Forbidden' })
    let release!: () => void
    gates['2026-12-01'] = new Promise<void>((r) => (release = r))
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    expect(statusEl()).not.toHaveTextContent(FORM_RESET_TEXT)
    release()
    await waitFor(() => expect(statusEl()).toHaveTextContent(noAccessText))
    expect(statusEl()).not.toHaveTextContent(FORM_RESET_TEXT)
  })

  // Mutation 15090/L-12: the planned-only answer is dropped by a date change (it is tied to the form generation).
  it('(r32) F: a date change while the planned retry\'s read runs does not drop its answer', async () => {
    failAsOf = '2026-12-01'
    await renderScheduled()
    failAsOf = null
    let release!: () => void
    gates['2026-12-01'] = new Promise<void>((r) => (release = r))
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    setDate('2027-02-01')
    release()
    await waitFor(() => expect(screen.getByTestId('pd-hrf-void')).toBeEnabled())
    expect(screen.queryByTestId('pd-hrf-scheduled-failed')).toBeNull()
    expect(screen.getByTestId('pd-hrf-date')).toHaveValue('2027-02-01')
  })

  // Mutation 15090/L-10: the full reload through the planned retry also runs while today's read stands and the
  // planned read merely failed again (not only on a changed row or version).
  it('(r30) F: a planned retry whose read fails again keeps the entries and the panel failed; no full reload', async () => {
    failAsOf = '2026-12-01'
    await renderScheduled()
    pickRegime('EXEMPT')
    const before = todayGets()
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-scheduled-retry')).not.toHaveAttribute('aria-disabled'))
    expect(screen.getByTestId('pd-hrf-scheduled-failed')).toBeInTheDocument()
    expect(regimeSelect().value).toBe('EXEMPT')
    expect(todayGets()).toBe(before)
    expect(statusEl()).not.toHaveTextContent(FORM_RESET_TEXT)
  })

  // Mutation 15090/L-11: with today's read down the planned retry runs no full reload (it re-reads the planned row only).
  it('(r31) F: with today\'s read down the planned retry is the full reload: it reads today again, recovers the form and says it was reset', async () => {
    await todayDownBesidePlannedFailure()
    failAsOf = null
    const before = todayGets()
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    await waitFor(() => expect(regimeSelect()).toBeEnabled())
    expect(todayGets()).toBe(before + 1)
    expect(regimeSelect().value).toBe('OVERTIME')
    expect(statusEl()).toHaveTextContent(FORM_RESET_TEXT)
  })

  // Mutation 15090/L-17: the status retry's full reload does not announce the reset.
  it('(r34) F: the status retry with today\'s read down also says the form was reset', async () => {
    await todayDownBesidePlannedFailure()
    failAsOf = null
    fireEvent.click(screen.getByTestId('pd-hrf-retry'))
    await waitFor(() => expect(regimeSelect()).toBeEnabled())
    expect(statusEl()).toHaveTextContent(FORM_RESET_TEXT)
  })

  // Mutation 15090/L-18: a planned-only read's 403 sets no section-wide state.
  it('(r33) F: a 403 on the planned-only retry shows the no-access line, disables Save and every field, offers no retry, and moves focus to the heading', async () => {
    failAsOf = '2026-12-01'
    await renderScheduled()
    setDate('2026-12-05')
    await optionsLoaded()
    expect(screen.getByTestId('pd-hrf-save')).toBeEnabled()
    failAsOf = null
    readOverride = res(403, { error: 'Forbidden' })
    const btn = screen.getByTestId('pd-hrf-scheduled-retry')
    btn.focus()
    fireEvent.click(btn)
    await waitFor(() => expect(statusEl()).toHaveTextContent(noAccessText))
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
    expect(regimeSelect()).toBeDisabled()
    expect(screen.queryByTestId('pd-hrf-scheduled-retry')).toBeNull()
    expect(document.activeElement).toBe(screen.getByRole('heading', { name: HEADING }))
  })

  // Mutation 15090/L-26: the full reload treats the planned row's 403 as a failed planned read (the section stays usable).
  it('(r40) F: today\'s read OK and the planned read 403: the no-access line shows and nothing is enabled', async () => {
    facts = SCHEDULED
    forbidAsOf = '2026-12-01'
    renderEdit()
    await waitForLoaded()
    await waitFor(() => expect(statusEl()).toHaveTextContent(noAccessText))
    // Nothing was applied from the failed full reload: the form is not shown at all, so nothing can be enabled.
    expect(screen.queryByTestId('pd-hrf-regime')).toBeNull()
    expect(screen.queryByTestId('pd-hrf-save')).toBeNull()
    expect(screen.queryByTestId('pd-hrf-scheduled-retry')).toBeNull()
  })

  // Mutation 15090/L-34: a date read that lands after the no-access state sets its status line (no no-access guard).
  it('(r48) F: a date read that succeeds after the planned retry\'s 403 does not bring the must-choose line back; the controls stay locked', async () => {
    failAsOf = '2026-12-01'
    await renderScheduled()
    pickRegime('EXEMPT')
    factsForDate['2026-06-01'] = AC_PERIOD
    failAsOf = null
    forbidAsOf = '2026-12-01'
    let releasePlanned!: () => void
    let releaseDate!: () => void
    gates['2026-12-01'] = new Promise<void>((r) => (releasePlanned = r))
    gates['2026-06-01'] = new Promise<void>((r) => (releaseDate = r))
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    setDate('2026-06-01')
    releasePlanned()
    await waitFor(() => expect(statusEl()).toHaveTextContent(noAccessText))
    releaseDate()
    await act(async () => {
      await new Promise((r) => setTimeout(r, 30))
    })
    expect(statusEl()).toHaveTextContent(noAccessText)
    expect(statusEl()).not.toHaveTextContent(MUST_CHOOSE_TEXT)
    expect(regimeSelect()).toBeDisabled()
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
  })

  // Mutation 15090/L-29: a 403 from a partial read leaves the earlier status line (the must-choose line, the changed text).
  it('(r41) F: the must-choose line does not stay beside the no-access line after a planned-only 403', async () => {
    failAsOf = '2026-12-01'
    await renderScheduled()
    pickRegime('EXEMPT')
    factsForDate['2026-06-01'] = AC_PERIOD
    setDate('2026-06-01')
    await waitFor(() => expect(statusEl()).toHaveTextContent(MUST_CHOOSE_TEXT))
    failAsOf = null
    forbidAsOf = '2026-12-01'
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    await waitFor(() => expect(statusEl()).toHaveTextContent(noAccessText))
    expect(statusEl()).not.toHaveTextContent(MUST_CHOOSE_TEXT)
  })

  it('(r42) F: the changed text does not stay beside the no-access line after a planned-only 403', async () => {
    failAsOf = '2026-12-01'
    await renderScheduled()
    setDate('2026-12-05')
    await optionsLoaded()
    putResult = res(412, { error: 'Concurrency precondition failed' })
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(statusEl()).toHaveTextContent(CHANGED_TEXT))
    failAsOf = null
    forbidAsOf = '2026-12-01'
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    await waitFor(() => expect(statusEl()).toHaveTextContent(noAccessText))
    expect(statusEl()).not.toHaveTextContent(CHANGED_TEXT)
  })

  // Mutation 15090/L-27: a write that answered OK leaves no stored-text record (the next reload calls the entries a reset).
  it('(r44) F: save OK, re-read 500, retry OK: the status says it was saved, not that the form was reset', async () => {
    renderEdit()
    await waitForSection()
    fireEvent.click(flexNo())
    failAsOf = TODAY
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(statusEl()).toHaveTextContent(READ_FAILED_TEXT))
    failAsOf = null
    fireEvent.click(screen.getByTestId('pd-hrf-retry'))
    await waitFor(() => expect(regimeSelect()).toBeEnabled())
    expect(statusEl()).toHaveTextContent('Oplysningerne om overarbejde og flex er gemt.')
    expect(statusEl()).not.toHaveTextContent(FORM_RESET_TEXT)
  })

  // Mutation 15090/L-28: the reset line is shown without the "HR had entries" condition (`&& hadEntries` deleted).
  it('(r45) F: the first read fails and the retry succeeds: nothing was entered, so no reset line', async () => {
    failAsOf = TODAY
    renderEdit()
    await waitForLoaded()
    await waitFor(() => expect(statusEl()).toHaveTextContent(READ_FAILED_TEXT))
    failAsOf = null
    fireEvent.click(screen.getByTestId('pd-hrf-retry'))
    await waitFor(() => expect(regimeSelect()).toBeEnabled())
    expect(statusEl()).not.toHaveTextContent(FORM_RESET_TEXT)
  })

  // Mutation 15090/L-30: hideReadFailed reads the load state and the date status of the render at the press.
  it('(r39) F: a date failure that lands while the planned read runs is taken out too when the changed-row reload starts', async () => {
    failAsOf = '2026-12-01'
    await renderScheduled()
    seqForDate['2026-12-01'] = [{ ...PLANNED, liveVersion: 9 }]
    failAsOf = '2027-02-01'
    let releasePlanned!: () => void
    let releaseDate!: () => void
    let releaseToday!: () => void
    gates['2026-12-01'] = new Promise<void>((r) => (releasePlanned = r))
    gates['2027-02-01'] = new Promise<void>((r) => (releaseDate = r))
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    setDate('2027-02-01')
    releaseDate()
    await waitFor(() => expect(statusEl()).toHaveTextContent(READ_FAILED_TEXT))
    gates[TODAY] = new Promise<void>((r) => (releaseToday = r))
    releasePlanned()
    await waitFor(() => expect(todayGets()).toBeGreaterThan(1))
    expect(statusEl()).not.toHaveTextContent(READ_FAILED_TEXT)
    failAsOf = TODAY
    releaseToday()
    await waitFor(() => expect(statusEl()).toHaveTextContent(READ_FAILED_TEXT))
  })

  // Mutation 15090/L-22: the full-reload branch of the planned retry keeps the earlier line.
  it('(r38) F: where the planned retry replaces the form, a line about the old form does not stay beside a failure', async () => {
    failAsOf = '2026-12-01'
    await renderScheduled()
    pickRegime('EXEMPT')
    factsForDate['2026-06-01'] = AC_PERIOD
    setDate('2026-06-01')
    await waitFor(() => expect(statusEl()).toHaveTextContent(MUST_CHOOSE_TEXT))
    failAsOf = TODAY
    seqForDate['2026-12-01'] = [{ ...PLANNED, liveVersion: 9 }]
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    await waitFor(() => expect(statusEl()).toHaveTextContent(READ_FAILED_TEXT))
    expect(statusEl()).not.toHaveTextContent(MUST_CHOOSE_TEXT)
  })

  // Mutation 15090/L-15: Save is enabled while a retry runs (the retry guard is not in canSave).
  it('(r35) F: Save cannot be pressed while the planned retry reads, so no save is in flight when the changed-row reload replaces the form', async () => {
    failAsOf = '2026-12-01'
    await renderScheduled()
    setDate('2026-12-05')
    await optionsLoaded()
    failAsOf = null
    seqForDate['2026-12-01'] = [{ ...PLANNED, liveVersion: 9 }]
    let release!: () => void
    gates['2026-12-01'] = new Promise<void>((r) => (release = r))
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    expect(screen.getByTestId('pd-hrf-save')).toBeDisabled()
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    release()
    await waitFor(() => expect(statusEl()).toHaveTextContent(CHANGED_TEXT))
    expect(hrCalls('PUT')).toHaveLength(0)
    expect(regimeSelect()).toBeEnabled()
    expect(screen.getByTestId('pd-hrf-save')).not.toHaveTextContent('Gemmer')
  })

  // Mutation 15090/L-16: the planned panel's failure text is not taken out while the planned retry runs.
  it('(r36) F: a repeated failure of the planned read is announced: the text leaves its live region while the retry runs and returns once', async () => {
    failAsOf = '2026-12-01'
    await renderScheduled()
    const live = () => within(screen.getByTestId('pd-hrf-scheduled-failed')).getByRole('status')
    expect(live()).toHaveTextContent(READ_FAILED_TEXT)
    let release!: () => void
    gates['2026-12-01'] = new Promise<void>((r) => (release = r))
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    expect(live().textContent).toBe('')
    release()
    await waitFor(() => expect(live().textContent).toBe(READ_FAILED_TEXT))
    expect(statusEl()).not.toHaveTextContent(READ_FAILED_TEXT)
  })

  // Mutation 15090/L-19: the date-failure branch of hideReadFailed is removed (the else-if returns).
  it('(r37) F: a changed-row reload takes a shown date-read failure text out while it runs, and a failed reload shows it again', async () => {
    failAsOf = '2026-12-01'
    await renderScheduled()
    failAsOf = '2027-02-01'
    setDate('2027-02-01')
    await waitFor(() => expect(statusEl()).toHaveTextContent(READ_FAILED_TEXT))
    failAsOf = null
    seqForDate['2026-12-01'] = [{ ...PLANNED, liveVersion: 9 }]
    let release!: () => void
    gates[TODAY] = new Promise<void>((r) => (release = r))
    fireEvent.click(screen.getByTestId('pd-hrf-scheduled-retry'))
    await waitFor(() => expect(todayGets()).toBeGreaterThan(1))
    expect(statusEl()).not.toHaveTextContent(READ_FAILED_TEXT)
    failAsOf = TODAY
    release()
    await waitFor(() => expect(statusEl()).toHaveTextContent(READ_FAILED_TEXT))
  })

  // Mutation 15014/L-25: the status retry is disabled with the form (inputsOff).
  it('(s14) F: a 412 whose reload\'s today read fails leaves a "Prøv igen" next to the read-failed text; pressing it recovers', async () => {
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    failAsOf = TODAY
    putResult = res(412, { error: 'Concurrency precondition failed' })
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-status')).toHaveTextContent('Oplysningerne kunne ikke hentes. Prøv igen.'))
    expect(screen.getByTestId('pd-hrf-regime')).toBeDisabled()
    expect(screen.getByTestId('pd-hrf-retry')).toBeEnabled()
    failAsOf = null
    fireEvent.click(screen.getByTestId('pd-hrf-retry'))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-regime')).toBeEnabled())
    expect(screen.queryByTestId('pd-hrf-retry')).toBeNull()
  })
})

// S150 / TASK-15053 — the warning before a person is taken off the flex scheme. Kind N (the warning
// and its balance read are new). It informs and blocks nothing; the balance is the latest settled
// closing from the balance summary for the current Copenhagen month (R-D63 W2d-11).
describe('PersonDrawer — the off-change warning (S150 TASK-15053)', () => {
  const warning = () => screen.queryByTestId('pd-hrf-offwarning')
  const balanceCalls = () => calls.filter((c) => c.url.includes('/api/balance/'))

  it('L-13 (N) on the scheme and the form says "Nej": the warning shows what settling means and the payroll consequence', async () => {
    renderEdit()
    await waitForSection()
    expect(warning()).toBeNull()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    const w = await screen.findByTestId('pd-hrf-offwarning')
    expect(w.textContent).toContain('en positiv saldo bortfalder, og en negativ saldo noteres til HR og trækkes ikke')
    expect(w.textContent).toContain('allerede er sendt til løn')
    expect(w.textContent).toContain('tidligst oplistede måned er genberegnet')
    // R-5a-156: keyed on the last day on the scheme, with the 1st-of-the-month example.
    expect(w.textContent).toContain('Ligger den sidste dag i ordningen i en måned, der allerede er sendt til løn')
    expect(w.textContent).toContain('Er medarbejderen ude af ordningen fra den 1. i en måned, ligger den sidste dag i ordningen i måneden før')
    expect(w.textContent).toContain('Du kan stadig gemme ændringen.')
  })

  it('L-14 (N) the warning names the latest settled closing and its month, and says it is not the balance on the day', async () => {
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    await waitFor(() =>
      expect(screen.getByTestId('pd-hrf-offwarning-balance').textContent).toBe(
        'Seneste afregnede flexsaldo: +4,2 t pr. oktober 2026. Det er månedens afregnede slutsaldo, ikke saldoen på den dag, ændringen træder i kraft.',
      ),
    )
    expect(balanceCalls()).toHaveLength(1)
    expect(balanceCalls()[0].url).toContain('/api/balance/EMP1/summary?year=2026&month=11')
  })

  it('L-15 (N) the warning blocks nothing: Save stays enabled and sends the off-change', async () => {
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    await screen.findByTestId('pd-hrf-offwarning')
    expect(screen.getByTestId('pd-hrf-save')).toBeEnabled()
    fireEvent.click(screen.getByTestId('pd-hrf-save'))
    await waitFor(() => expect(hrCalls('PUT')).toHaveLength(1))
  })

  it('L-16 (N) a failed balance read says so, and the warning still shows with Save enabled', async () => {
    balanceResult = res(500, { error: 'boom' })
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-offwarning-balance').textContent).toBe('Flexsaldoen kunne ikke hentes.'))
    expect(warning()).not.toBeNull()
    expect(screen.getByTestId('pd-hrf-save')).toBeEnabled()
  })

  it('L-17 (N) no settled month yet: says so instead of a number', async () => {
    balanceResult = res(200, { employeeId: 'EMP1', flexBalance: null, flexBalanceMonth: null, flexOutcome: null })
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-offwarning-balance').textContent).toBe('Der er endnu ingen afregnet måned.'))
  })

  it('L-18 (R) no warning, and no balance read, for an on-change, for choosing "Ja", or for a person not on the scheme', async () => {
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-yes'))
    expect(warning()).toBeNull()
    cleanup()
    facts = { ...JONAS, onFlexScheme: false }
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    expect(warning()).toBeNull()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-yes'))
    expect(warning()).toBeNull()
    expect(balanceCalls()).toHaveLength(0)
  })
  // R-5a-156 item 2: the comparison is with the membership that would hold on the form's date without this save.
  it('L-19 (N) off today, on from 1 January, "Nej" from 1 February: the warning shows (a real settlement follows)', async () => {
    facts = { ...JONAS, onFlexScheme: false, liveVersion: 4, liveEffectiveFrom: '2027-01-01' }
    factsForDate['2027-02-01'] = { ...JONAS, onFlexScheme: true, asOf: '2027-02-01' }
    renderEdit()
    await waitForSection()
    expect(warning()).toBeNull()
    fireEvent.change(screen.getByTestId('pd-hrf-date'), { target: { value: '2027-02-01' } })
    await waitFor(() => expect(screen.getByTestId('pd-hrf-flex-yes')).toBeChecked())
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    expect(await screen.findByTestId('pd-hrf-offwarning')).toBeInTheDocument()
  })

  it('L-20 (N) on today, off from 1 January, a regime-only edit dated 1 February: no warning, no balance read', async () => {
    facts = { ...JONAS, onFlexScheme: true, liveVersion: 4, liveEffectiveFrom: '2027-01-01' }
    factsForDate['2027-02-01'] = { ...JONAS, onFlexScheme: false, asOf: '2027-02-01' }
    renderEdit()
    await waitForSection()
    fireEvent.change(screen.getByTestId('pd-hrf-date'), { target: { value: '2027-02-01' } })
    await waitFor(() => expect(screen.getByTestId('pd-hrf-flex-no')).toBeChecked())
    fireEvent.change(screen.getByTestId('pd-hrf-regime'), { target: { value: 'EXEMPT' } })
    expect(warning()).toBeNull()
    expect(balanceCalls()).toHaveLength(0)
  })

  // R-5a-156 item 4.
  it('L-21 (N) the warning is a polite live region and the "Nej" radio is described by it while it shows', async () => {
    renderEdit()
    await waitForSection()
    expect(screen.getByTestId('pd-hrf-flex-no').getAttribute('aria-describedby') ?? '').not.toContain('pd-hrf-offwarning')
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    const w = await screen.findByTestId('pd-hrf-offwarning')
    expect(w).toHaveAttribute('role', 'status')
    expect(w).toHaveAttribute('id', 'pd-hrf-offwarning')
    expect(screen.getByTestId('pd-hrf-flex-no').getAttribute('aria-describedby') ?? '').toContain('pd-hrf-offwarning')
    expect(screen.getByTestId('pd-hrf-flex-yes').getAttribute('aria-describedby') ?? '').not.toContain('pd-hrf-offwarning')
    fireEvent.click(screen.getByTestId('pd-hrf-flex-yes'))
    expect(screen.getByTestId('pd-hrf-flex-no').getAttribute('aria-describedby') ?? '').not.toContain('pd-hrf-offwarning')
  })

  // R-5a-156 items 5 and 8.
  it('L-22 (N) a negative balance shows its sign; a balance that rounds to 0,0 never shows "-0"', async () => {
    balanceResult = res(200, { employeeId: 'EMP1', flexBalance: -3.5, flexBalanceMonth: '2026-10', flexOutcome: null })
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-offwarning-balance').textContent).toContain('Seneste afregnede flexsaldo: -3,5 t pr. oktober 2026.'))
    cleanup()
    balanceResult = res(200, { employeeId: 'EMP1', flexBalance: -0.04, flexBalanceMonth: '2026-10', flexOutcome: null })
    renderEdit()
    await waitForSection()
    fireEvent.click(screen.getByTestId('pd-hrf-flex-no'))
    await waitFor(() => expect(screen.getByTestId('pd-hrf-offwarning-balance').textContent).toContain('Seneste afregnede flexsaldo: 0 t pr. oktober 2026.'))
    expect(screen.getByTestId('pd-hrf-offwarning-balance').textContent).not.toContain('-0')
  })

  it('L-23 (R) with no resolved today the section is off: no warning and no balance read', async () => {
    render(<HrFactsSection employeeId="EMP1" today={null} />)
    await screen.findByRole('heading', { name: HEADING })
    expect(warning()).toBeNull()
    expect(balanceCalls()).toHaveLength(0)
  })
})
