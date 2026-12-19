// S150 / TASK-15095 — HR's flex cap exception section in the person drawer (ADR-043 D6, HRP-029).
// Every fact renders PersonDrawer in edit mode with the exception routes mocked. The drawer's day is
// TODAY = 2026-11-10, so the section opens at november 2026 (carry C-1: any month may be chosen).
//
// Kinds (docs/AGENTS.md "RED evidence"); on code without the section there is no "Flexgrænse" heading
// and no exception request, so each F fact's first assertion fails:
//  (1) F  Opens at today's month: the first read names EMP1, 2026, 11 and the grant is offered.
//  (2) F  One step back reads month 10 and the grant posts { year: 2026, month: 10 }.
//  (3) F  Two steps forward cross the year: the read names 2027 / 1.
//  (4) F  Red conditions: the own-record gate is absent, so the section reads and shows on the actor's own record.
//  (5) F  A change of person starts again at november 2026 for the new person.
//  (6) F  A refusal shown for one month is gone after a month change.
//  (7) F  A stepper button never submits the drawer's form.
//  (8) F  Escape with the confirm dialog open closes only the dialog (red on the plain reuse: the Drawer closes too).
//  (9) F  Escape during a write in flight, pressed on an enabled element inside the dialog, changes nothing.
//  (9b) F Red on the Drawer without the nested-dialog check: a toast mounted after the confirm dialog opens does not let Escape close the drawer.
//  (14) F The month label announces itself (aria-live polite).
//  (15) F The helper line names the drawer's save button.
//  (10) R A non-HR actor sees no section and sends no exception read.
//  (10b) R Create mode shows no section and sends no exception read.
//  (11) R No resolved today: no section content and no read.
//  (12) R A failed read says so and the drawer's other sections still render.
//  (13) R The revoke sends If-Match "3", the version read.
//  (16) F Escape in the removal panel's confirm step closes the panel and leaves the drawer open (DangerSection).
//  (17) F The same for the reassign step.
//  (18) F Escape in the removal panel while a request is in flight changes nothing (red when the busy guard is removed).
import { describe, it, expect, vi, beforeEach } from 'vitest'
import { screen, fireEvent, waitFor, render, within, act } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { ToastProvider, useToast } from '../../../../components/ui/Toast'
import type { ForestMaoNode } from '../../../../hooks/useForest'
import { orgsFromForest } from '../personDrawerData'
import { PersonDrawer } from '../PersonDrawer'
import { FlexCapExceptionSection } from '../../editPerson/FlexCapExceptionSection'
import { renderWithCalendar, CalendarTestProvider } from '../../../../test/renderWithCalendar'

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
  setItem: (k: string, v: string) => { mockStorage[k] = v },
  removeItem: (k: string) => { delete mockStorage[k] },
})

interface Recorded { url: string; method: string; headers: Record<string, string>; body: Record<string, unknown> | null }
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
const HEADING = 'Flexgrænse'
const GRANT = 'Giv undtagelse fra flexgrænsen'
const JONAS = {
  employeeId: 'EMP1', asOf: TODAY, agreementCode: 'HK', allowedOvertimeRegimes: ['OVERTIME', 'EXEMPT'],
  overtimeRegime: 'OVERTIME', onFlexScheme: true, effectiveFrom: '2026-03-02', liveVersion: 1,
  liveEffectiveFrom: '2026-03-02', liveFactsId: '11111111-1111-1111-1111-111111111111',
}
const ACTIVE = {
  exceptionId: '22222222-2222-2222-2222-222222222222', employeeId: 'EMP1', year: 2026, month: 11,
  status: 'ACTIVE', decidedBy: 'HR1', decidedVia: 'HR_PATH', decidedAt: '2026-11-03T10:00:00Z',
  revokedBy: null, revokedVia: null, revokedAt: null, version: 3,
}

let held: unknown[]
let readStatus: number
let postAnswer: Promise<Response> | null
let postStatus: number

function setupRouter() {
  calls = []
  held = []
  readStatus = 200
  postAnswer = null
  postStatus = 201
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    const method = init?.method ?? 'GET'
    calls.push({
      url, method,
      headers: (init?.headers ?? {}) as Record<string, string>,
      body: init?.body ? JSON.parse(init.body as string) : null,
    })
    if (url.includes('/api/flex-cap-exceptions/')) {
      if (method === 'POST') {
        if (postAnswer) return postAnswer
        return postStatus >= 400 ? res(postStatus, { error: 'x' }) : res(postStatus, ACTIVE)
      }
      return readStatus >= 400 ? res(readStatus, { error: 'boom' }) : res(200, held)
    }
    if (url.includes('/hr-facts')) return res(200, JONAS, '"1"')
    if (url.includes('/api/balance/')) return res(200, { employeeId: 'EMP1', flexBalance: 4.2, flexBalanceMonth: '2026-10', flexOutcome: null })
    if (url.includes('/employee-profiles/') && method === 'GET')
      return res(200, { employeeId: 'EMP1', partTimeFraction: 1.0, position: 'Old Title', isPartTime: false, version: 5, scheduled: null }, '"5"')
    if (url.includes('/birth-date')) return res(200, { employeeId: 'EMP1', birthDate: null, version: 5 }, '"5"')
    if (url.includes('/employment-start-date')) return res(200, { employeeId: 'EMP1', employmentStartDate: null, version: 5 }, '"5"')
    if (url.includes('/entitlement-eligibility/')) return res(200, { employeeId: 'EMP1', entitlementType: 'CHILD_SICK', eligible: false, rowExists: false })
    throw new Error(`no route for ${method} ${url}`)
  })
}

function makeForest(): ForestMaoNode[] {
  return [{
    orgId: 'MIN01', orgName: 'Finansministeriet', orgType: 'MAO', parentOrgId: null, materializedPath: '/MIN01/', memberCount: 0,
    organisations: [{
      orgId: 'STY02', orgName: 'Statens IT', orgType: 'ORGANISATION', parentOrgId: 'MIN01', materializedPath: '/MIN01/STY02/',
      agreementCode: 'HK', okVersion: 'OK24', memberCount: 0, directMemberCount: 0,
      units: [{ unitId: 'U1', organisationId: 'STY02', parentUnitId: null, type: 'kontor', name: 'Kontoret', level: 1, version: 1, directMemberCount: 0, memberCount: 0, children: [] }],
    }],
  }]
}

// Lets a test raise a toast from outside the drawer (fact 9b).
const raiseToast = { current: null as null | (() => void) }
function ToastProbe() {
  const { toast } = useToast()
  raiseToast.current = () => toast({ title: 'Profilen er oprettet.', variant: 'success' })
  return null
}

const person = (userId: string) => ({
  userId, username: userId.toLowerCase(), displayName: 'Karen Nielsen', email: 'k@x.dk', primaryOrgId: 'STY02',
  agreementCode: 'HK', version: 5, etag: '"5"', scheduledAgreementCode: null,
})

function drawer(userId = 'EMP1', onClose = vi.fn(), isNew = false) {
  const forest = makeForest()
  return (
    <MemoryRouter>
      <ToastProvider>
        <ToastProbe />
        <PersonDrawer
          open
          user={isNew ? null : person(userId)}
          organizations={orgsFromForest(forest)}
          forest={forest}
          currentUnitId="U1"
          onClose={onClose}
          onSaved={vi.fn()}
        />
      </ToastProvider>
    </MemoryRouter>
  )
}

function renderEdit(userId = 'EMP1', onClose = vi.fn()) {
  return { onClose, ...renderWithCalendar(TODAY, drawer(userId, onClose)) }
}

beforeEach(() => {
  auth.employeeId = 'SOMEONE_ELSE'
  auth.role = 'LocalHR'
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
const excCalls = (method?: string) =>
  calls.filter((c) => c.url.includes('/api/flex-cap-exceptions/') && (!method || c.method === method))
const lastRead = () => { const g = excCalls('GET'); return new URL(g[g.length - 1].url, 'http://x') }
const monthText = () => screen.getByTestId('pd-fce-month').textContent
async function openGrantDialog(user: ReturnType<typeof userEvent.setup>) {
  await user.click(await screen.findByRole('button', { name: GRANT }))
  return screen.findByRole('dialog', { name: GRANT })
}

describe('PersonDrawer - the HR flex cap exception section (S150 TASK-15095)', () => {
  it("(1) F: opens at today's month and offers the grant", async () => {
    renderEdit()
    await waitForLoaded()
    expect(await screen.findByRole('heading', { name: HEADING })).toBeInTheDocument()
    await screen.findByRole('button', { name: GRANT })
    expect(monthText()).toBe('November 2026')
    const u = lastRead()
    expect(u.pathname).toBe('/api/flex-cap-exceptions/EMP1')
    expect(u.searchParams.get('year')).toBe('2026')
    expect(u.searchParams.get('month')).toBe('11')
  })

  it('(2) F: one step back reads october and the grant posts that month', async () => {
    const user = userEvent.setup()
    renderEdit()
    await waitForLoaded()
    await screen.findByRole('button', { name: GRANT })
    await user.click(screen.getByRole('button', { name: 'Forrige måned' }))
    await waitFor(() => expect(lastRead().searchParams.get('month')).toBe('10'))
    expect(monthText()).toBe('Oktober 2026')
    const dialog = await openGrantDialog(user)
    await user.click(within(dialog).getByRole('button', { name: 'Giv undtagelse' }))
    await waitFor(() => expect(excCalls('POST')).toHaveLength(1))
    expect(excCalls('POST')[0].url).toContain('/api/flex-cap-exceptions/EMP1')
    expect(excCalls('POST')[0].body).toEqual({ year: 2026, month: 10 })
  })

  it('(3) F: two steps forward cross the year (a future month)', async () => {
    const user = userEvent.setup()
    renderEdit()
    await waitForLoaded()
    await screen.findByRole('button', { name: GRANT })
    await user.click(screen.getByRole('button', { name: 'Næste måned' }))
    await user.click(screen.getByRole('button', { name: 'Næste måned' }))
    await waitFor(() => expect(lastRead().searchParams.get('year')).toBe('2027'))
    expect(lastRead().searchParams.get('month')).toBe('1')
    expect(monthText()).toBe('Januar 2027')
  })

  it("(4) F: no section and no read on the actor's own record", async () => {
    auth.employeeId = 'EMP1'
    renderEdit()
    await waitForLoaded()
    await screen.findByRole('heading', { name: 'Overarbejde, merarbejde og flex' })
    expect(screen.queryByRole('heading', { name: HEADING })).toBeNull()
    expect(excCalls()).toHaveLength(0)
  })

  it('(5) F: a switch to another person starts at november 2026 for that person', async () => {
    const user = userEvent.setup()
    const { rerender } = renderEdit('A')
    await waitForLoaded()
    await screen.findByRole('button', { name: GRANT })
    await user.click(screen.getByRole('button', { name: 'Forrige måned' }))
    await waitFor(() => expect(lastRead().searchParams.get('month')).toBe('10'))
    rerender(
      <CalendarTestProvider today={TODAY}>{drawer('B')}</CalendarTestProvider>,
    )
    await waitFor(() => expect(lastRead().pathname).toBe('/api/flex-cap-exceptions/B'))
    expect(lastRead().searchParams.get('year')).toBe('2026')
    expect(lastRead().searchParams.get('month')).toBe('11')
    expect(monthText()).toBe('November 2026')
  })

  it('(6) F: a refusal shown for one month is gone after a month change', async () => {
    const user = userEvent.setup()
    renderEdit()
    await waitForLoaded()
    postStatus = 409
    const dialog = await openGrantDialog(user)
    await user.click(within(dialog).getByRole('button', { name: 'Giv undtagelse' }))
    await screen.findByText(/Undtagelsen kunne ikke gives/)
    await user.click(screen.getByRole('button', { name: 'Næste måned' }))
    await waitFor(() => expect(lastRead().searchParams.get('month')).toBe('12'))
    expect(screen.queryByText(/Undtagelsen kunne ikke gives/)).toBeNull()
  })

  it("(7) F: a stepper button never submits the drawer's form", async () => {
    const user = userEvent.setup()
    const { container } = renderEdit()
    await waitForLoaded()
    await screen.findByRole('button', { name: GRANT })
    const form = container.ownerDocument.querySelector('form')!
    const submitted = vi.fn((e: Event) => e.preventDefault())
    form.addEventListener('submit', submitted)
    await user.click(screen.getByRole('button', { name: 'Forrige måned' }))
    await user.click(screen.getByRole('button', { name: 'Næste måned' }))
    expect(submitted).not.toHaveBeenCalled()
  })

  it('(8) F: Escape with the confirm dialog open closes only the dialog; an unsaved edit survives', async () => {
    const user = userEvent.setup()
    const { onClose } = renderEdit()
    await waitForLoaded()
    fireEvent.change(screen.getByTestId('ep-email'), { target: { value: 'ny@x.dk' } })
    await openGrantDialog(user)
    await user.keyboard('{Escape}')
    await waitFor(() => expect(screen.queryByRole('dialog', { name: GRANT })).toBeNull())
    expect(onClose).not.toHaveBeenCalled()
    expect(screen.getByTestId('ep-email')).toHaveValue('ny@x.dk')
  })

  it('(9) F: Escape during a write in flight (pressed inside the dialog) changes nothing, then the held answer shows', async () => {
    const user = userEvent.setup()
    let release!: () => void
    postAnswer = new Promise<Response>((resolve) => { release = () => { held = [ACTIVE]; resolve(res(201, ACTIVE)) } })
    const { onClose } = renderEdit()
    await waitForLoaded()
    const dialog = await openGrantDialog(user)
    await user.click(within(dialog).getByRole('button', { name: 'Giv undtagelse' }))
    await within(dialog).findByRole('button', { name: 'Gemmer…' })
    // The saving buttons are disabled, so Escape would go to <body>, outside the drawer; focus an enabled element inside the dialog first.
    within(dialog).getByRole('button', { name: 'Close' }).focus()
    await user.keyboard('{Escape}')
    expect(onClose).not.toHaveBeenCalled()
    expect(screen.getByRole('dialog', { name: GRANT })).toBeInTheDocument()
    release()
    await screen.findByText(/Undtagelse givet af HR1/)
    expect(onClose).not.toHaveBeenCalled()
  })

  it('(9b) F: a toast that mounts after the confirm dialog opens does not let Escape close the drawer', async () => {
    const user = userEvent.setup()
    const { onClose } = renderEdit()
    await waitForLoaded()
    const dialog = await openGrantDialog(user)
    act(() => raiseToast.current!())
    await screen.findByText('Profilen er oprettet.')
    within(dialog).getByRole('button', { name: 'Close' }).focus()
    await user.keyboard('{Escape}')
    expect(onClose).not.toHaveBeenCalled()
  })

  it('(14) F: the month label is a polite live region', async () => {
    renderEdit()
    await waitForLoaded()
    await screen.findByRole('button', { name: GRANT })
    expect(screen.getByTestId('pd-fce-month')).toHaveAttribute('aria-live', 'polite')
  })

  it('(15) F: the helper line says the exception is independent of Virkning and of Gem ændringer', async () => {
    renderEdit()
    await waitForLoaded()
    await screen.findByRole('button', { name: GRANT })
    expect(
      screen.getByText('Måneden vælges her og er uafhængig af “Virkning”-datoen. En undtagelse gemmes med det samme, uafhængigt af “Gem ændringer”.'),
    ).toBeInTheDocument()
  })

  it('(10) R: a non-HR actor sees no section and no exception read', async () => {
    auth.role = 'Employee'
    renderEdit()
    await waitForLoaded()
    expect(screen.queryByRole('heading', { name: HEADING })).toBeNull()
    expect(excCalls()).toHaveLength(0)
  })

  it('(10b) R: create mode shows no section and sends no exception read', async () => {
    renderWithCalendar(TODAY, drawer('EMP1', vi.fn(), true))
    await screen.findByTestId('person-drawer-title')
    expect(screen.getByTestId('person-drawer-title')).toHaveTextContent('Opret medarbejder')
    expect(screen.queryByRole('heading', { name: HEADING })).toBeNull()
    expect(excCalls()).toHaveLength(0)
  })

  it('(11) R: without a resolved today there is no section content and no read', async () => {
    // The drawer cannot mount without a calendar (other sections need it), so the section is rendered alone.
    render(<FlexCapExceptionSection employeeId="EMP1" today={null} />)
    expect(screen.queryByRole('heading', { name: HEADING })).toBeNull()
    expect(excCalls()).toHaveLength(0)
  })

  it("(12) R: a failed read says so and the drawer's other sections still render", async () => {
    readStatus = 500
    renderEdit()
    await waitForLoaded()
    await screen.findByText('Kunne ikke hente undtagelsen')
    expect(screen.getByRole('heading', { name: 'Overarbejde, merarbejde og flex' })).toBeInTheDocument()
  })

  it('(13) R: the revoke sends If-Match with the version read', async () => {
    const user = userEvent.setup()
    held = [ACTIVE]
    renderEdit()
    await waitForLoaded()
    const dialogBtn = await screen.findByRole('button', { name: 'Tilbagekald undtagelsen' })
    await user.click(dialogBtn)
    const dialog = await screen.findByRole('dialog', { name: 'Tilbagekald undtagelsen' })
    await user.click(within(dialog).getByRole('button', { name: 'Tilbagekald' }))
    await waitFor(() => expect(excCalls('POST')).toHaveLength(1))
    expect(excCalls('POST')[0].url).toContain('/revoke')
    expect(excCalls('POST')[0].headers['If-Match']).toBe('"3"')
  })

  describe('the removal panel (DangerSection) handles its own Escape', () => {
    const escapeIn = (testId: string) => fireEvent.keyDown(screen.getByTestId(testId), { key: 'Escape' })

    it('(16) F: Escape in the confirm step closes the panel; the drawer stays open', async () => {
      const { onClose } = renderEdit()
      await waitForLoaded()
      fireEvent.click(screen.getByTestId('danger-open'))
      escapeIn('danger-confirm')
      expect(screen.queryByTestId('danger-confirm')).toBeNull()
      expect(onClose).not.toHaveBeenCalled()
    })

    it('(17) F: Escape in the reassign step closes the panel; the drawer stays open', async () => {
      rlMock.deletePersonWithReassignment.mockResolvedValue({
        ok: false, status: 409, gap: { reportsNeedingReassignment: ['CHILD1'], message: 'Vælg en erstatning.' },
      })
      const { onClose } = renderEdit()
      await waitForLoaded()
      fireEvent.click(screen.getByTestId('danger-open'))
      fireEvent.click(screen.getByTestId('danger-confirm-submit'))
      await screen.findByTestId('danger-reassign')
      escapeIn('danger-reassign')
      expect(screen.queryByTestId('danger-reassign')).toBeNull()
      expect(onClose).not.toHaveBeenCalled()
    })

    it('(18) F: Escape while the removal request is in flight changes nothing', async () => {
      let release!: () => void
      rlMock.deletePersonWithReassignment.mockReturnValue(
        new Promise((resolve) => { release = () => resolve({ ok: false, status: 403 }) }),
      )
      const { onClose } = renderEdit()
      await waitForLoaded()
      fireEvent.click(screen.getByTestId('danger-open'))
      fireEvent.click(screen.getByTestId('danger-confirm-submit'))
      await screen.findByText('Fjerner…')
      escapeIn('danger-confirm')
      expect(screen.getByTestId('danger-confirm')).toBeInTheDocument()
      expect(onClose).not.toHaveBeenCalled()
      release()
      await screen.findByText('Fjernelse mislykkedes')
    })
  })
})
