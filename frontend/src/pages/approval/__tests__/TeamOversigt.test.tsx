// S87 / TASK-8702 — vitest + @testing-library/react tests for the leader
// Teamoversigt page (the team-overview aggregate at /godkend/oversigt).
//
// Coverage: contract-row render; the 4-status display mapping; KPI band;
// filter chips + full-team counts; live search; column sort; bulk-select +
// "Godkend N valgte" (sequential single-shot approve loop with a 409 lost-race
// row); the reject dialog (kit Radix Dialog, a reason is required);
// reopen visibility (S89 Phase 1: shown to leader+, was LocalHR+); and the nav
// redirect (godkend/godkendelser → godkend/oversigt).
//
// PAT-007: the useAuth mock returns a referentially-stable object so the page's
// memoised derivations don't thrash. fetch is mocked at the network boundary.
import { describe, it, expect, vi, beforeEach, beforeAll, afterEach, afterAll } from 'vitest'
import { StrictMode } from 'react'
import { screen, waitFor, within, act, fireEvent } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Routes, Route, Navigate } from 'react-router'
import { TeamOversigt } from '../TeamOversigt'
import { renderWithCalendar } from '../../../test/renderWithCalendar'
import { forceTestTimeZone, restoreTestTimeZone } from '../../../lib/__tests__/testTimeZone'
// QUAL-121: the fixtures below are TYPED against the SERVED contract — `TeamOverviewRow`
// is the generated spec record (components['schemas']['…TeamOverviewEmployeeRow']), the exact
// shape `openapi-typescript` derives from docs/api/openapi.json. Binding the fixture factory to
// it means a backend field drop/rename/type/nullability change is a `tsc` error here (gated by
// `npm run build` in the frontend-build job) rather than a hermetic test that keeps passing
// against a wire shape the server stopped sending — the S97→S100 "FE mock masks the backend
// shape" class this file was itself a victim of.
import type { TeamOverviewRow } from '../../../hooks/useTeamOverview'

// ── Auth mock (PAT-007: stable role; flip via the module-level holder) ───────
const authState = { role: 'LocalLeader' as string }
vi.mock('../../../contexts/AuthContext', () => ({
  useAuth: () => ({
    token: 'test-token',
    user: { employeeId: 'MGR03', role: authState.role },
    role: authState.role,
    orgId: 'STY01',
    agreementCode: 'AC',
    scopes: [],
    isAuthenticated: true,
    login: vi.fn(),
    logout: vi.fn(),
  }),
}))

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

const mockStorage: Record<string, string> = { statstid_token: 'test-token' }
vi.stubGlobal('localStorage', {
  getItem: (key: string) => mockStorage[key] ?? null,
  setItem: (key: string, val: string) => { mockStorage[key] = val },
  removeItem: (key: string) => { delete mockStorage[key] },
})
const mockReload = vi.fn()
Object.defineProperty(window, 'location', { value: { reload: mockReload }, writable: true })

// ── Fixtures: the team-overview contract rows ────────────────────────────────
// The return annotation + `Partial<TeamOverviewRow>` override param are the QUAL-121 binding:
// the base object must satisfy every field of the served row (missing/renamed field ⇒ tsc error),
// each value must match the spec type incl. nullability (e.g. `normRegistered: number | null`),
// and an override key that is not on the contract is rejected as an excess property (so a typo'd
// or removed field can no longer silently do nothing).
function row(over: Partial<TeamOverviewRow> = {}): TeamOverviewRow {
  return {
    periodId: 'p-1',
    periodVersion: 2,
    employeeId: 'emp001',
    displayName: 'Jesper Andersen',
    agreement: 'AC',
    status: 'SUBMITTED',
    submittedAt: '2026-03-29T10:00:00Z',
    decisionAt: null,
    rejectionReason: null,
    normExpected: 147,
    normRegistered: 140,
    flexBalance: 3.5,
    flexBalanceMonth: '2026-02', // S146 fixture shape: the regenerated contract requires the month + state
    flexBalanceState: 'recorded',
    managerDeadline: '2026-04-05',
    flexOutcome: null,
    overtime: 0,
    ferieUsed: 5,
    ferieTotal: 25,
    awayToday: false,
    hasWarning: false,
    payrollExported: false,
    payrollExportedAt: null,
    blankWeekdays: [],
    ...over,
  }
}

const team = [
  row({ periodId: 'p-1', employeeId: 'emp001', displayName: 'Anna Berg', status: 'SUBMITTED', flexBalance: 5.0, normRegistered: 147, hasWarning: false }),
  row({ periodId: 'p-2', employeeId: 'emp002', displayName: 'Bo Dahl', status: 'APPROVED', flexBalance: -2.0, normRegistered: 120, awayToday: true, hasWarning: true }),
  // S127 / TASK-12706 (owner ruling R1) — a REJECTED row now arrives with the SAME five fields
  // withheld as an un-submitted one. The employee could not certify this month, so the manager does
  // not see its figures; `ApprovalVisibility.IsSubmittedToManager` dropped REJECTED, and the server
  // sends null for normRegistered / flexBalance / overtime / ferieUsed / hasWarning.
  // ⚠ THE OLD FIXTURE PINNED `normRegistered: 100` AND `flexBalance: 0`. Those literals are why the
  // R1-reversal tests below stayed GREEN through the backend change: this suite is hermetic
  // (`vi.stubGlobal('fetch', mockFetch)`), so no `.cs` edit can reach it, and a fixture that
  // hardcodes a withheld field asserts a wire shape the server no longer produces. Green was not
  // evidence — it was the FE-mock-masks-backend-shape class (S97→S99→S100).
  // What SURVIVES for a rejected row: status, submittedAt, decisionAt, rejectionReason, and the two
  // standing denominators (normExpected, ferieTotal).
  row({
    periodId: 'p-3', employeeId: 'emp003', displayName: 'Carla Eng', status: 'REJECTED',
    decisionAt: '2026-04-01T08:00:00Z', rejectionReason: 'Mangler fordeling',
    normRegistered: null, flexBalance: null, flexBalanceMonth: null, flexBalanceState: 'withheld', overtime: null, ferieUsed: null, hasWarning: null,
    blankWeekdays: null,
  }),
  // S124 / TASK-12402 — an un-submitted row arrives with FIVE fields WITHHELD (null): the hours,
  // the derived overtime + warning, the flex balance and the ferie USED count. The old fixture said
  // `normRegistered: 0` — the server no longer sends that, and the fabricated zero was the very lie
  // this task removes. Only the DENOMINATORS survive (normExpected, ferieTotal) plus awayToday.
  row({ periodId: null, periodVersion: null, employeeId: 'emp004', displayName: 'David Friis', status: 'DRAFT', normRegistered: null, overtime: null, hasWarning: null, flexBalance: null, flexBalanceMonth: null, flexBalanceState: 'withheld', ferieUsed: null, blankWeekdays: null }),
  row({ periodId: 'p-5', employeeId: 'emp005', displayName: 'Emil Holm', status: 'EMPLOYEE_APPROVED', flexBalance: 8.0, normRegistered: 130, hasWarning: true }),
]

function jsonResponse(body: unknown, status = 200) {
  return {
    ok: status >= 200 && status < 300,
    status,
    headers: new Headers(),
    json: async () => body,
    text: async () => JSON.stringify(body),
  }
}

/** Route the team-overview GET to the given roster; everything else → {}. */
function mockOverview(rows: TeamOverviewRow[] = team) {
  mockFetch.mockImplementation(async (url: string) => {
    if (typeof url === 'string' && url.includes('/api/approval/team-overview')) {
      return jsonResponse({ employees: rows })
    }
    // S124 / TASK-12403 — the expanded panel now renders the month grid inline, so the month read
    // fires on expand. Served as an EMPTY month: this suite is about the table + KPIs, not the grid
    // (TeamRowDetail.test.tsx owns that), and an empty served month still proves the panel survives.
    if (typeof url === 'string' && url.includes('/api/skema/') && url.includes('/month')) {
      return jsonResponse({
        employeeId: 'emp', year: 2026, month: 3,
        entries: [], absences: [], workTime: [], dailyNorm: [], consumptionBasis: [],
        projects: [], absenceTypes: [],
        catalogs: { projects: [], absenceTypes: [] },
        rowPreferences: null, approval: null,
        entitlementEligibility: null, seniorDayMinAge: null,
      })
    }
    return jsonResponse({})
  })
}

// S143 / TASK-14304 — the page now seeds its initial year/month from the server-confirmed day
// (`useCalendarToday()`) rather than the browser clock, so every render needs the calendar
// context. `today` is a hand-written literal, arbitrary for tests that don't care what month the
// page opens on — the dedicated "server-today authority" block below is the one that cares.
function renderPage(today = '2026-03-15') {
  return renderWithCalendar(
    today,
    <MemoryRouter>
      <TeamOversigt />
    </MemoryRouter>,
  )
}

beforeEach(() => {
  mockFetch.mockReset()
  mockReload.mockReset()
  authState.role = 'LocalLeader'
})

describe('TeamOversigt — render + status mapping', () => {
  it('fetches the team-overview aggregate and renders one row per employee', async () => {
    mockOverview()
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    expect(screen.getByText('Bo Dahl')).toBeInTheDocument()
    expect(screen.getByText('David Friis')).toBeInTheDocument()
    // The aggregate endpoint was called.
    const calls = mockFetch.mock.calls.filter((c: unknown[]) =>
      typeof c[0] === 'string' && (c[0] as string).includes('/api/approval/team-overview'))
    expect(calls.length).toBeGreaterThanOrEqual(1)
  })

  // S147 C-1 fix-up, kind R (regression pin, holds today): this pins the header WORD, "Ferie", which
  // is what BALANCE_LABELS.VACATION says; it does not prove the header is wired to the map. Red
  // conditions: the header word changes.
  it('the vacation column header says "Ferie"', async () => {
    mockOverview()
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    expect(screen.getByRole('columnheader', { name: 'Ferie' })).toBeInTheDocument()
  })

  it('maps the 5 backend statuses to the 4 display badges', async () => {
    mockOverview()
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    // Scope to the status BADGES (class `badge`) — "Godkendt"/"Afvist" also appear
    // as filter-chip / KPI labels elsewhere on the page.
    expect(screen.getAllByText('Indsendt', { selector: '.badge' })).toHaveLength(2) // SUBMITTED + EMPLOYEE_APPROVED
    expect(screen.getByText('Godkendt', { selector: '.badge' })).toBeInTheDocument() // APPROVED
    expect(screen.getByText('Afvist', { selector: '.badge' })).toBeInTheDocument()   // REJECTED
    // S124 / TASK-12402 — the leader-facing label is "Ikke indsendt", never "Kladde".
    expect(screen.getByText('Ikke indsendt', { selector: '.badge' })).toBeInTheDocument() // DRAFT
    expect(screen.queryByText('Kladde')).toBeNull()
  })

  it('the no-period DRAFT row shows "Ikke indsendt" (no handling actions)', async () => {
    mockOverview()
    renderPage()
    await waitFor(() => expect(screen.getByText('David Friis')).toBeInTheDocument())
    const draftRow = screen.getByTestId('team-row-emp004')
    // Exactly ONE "Ikke indsendt": the status badge. The Handling column used to repeat it in the
    // next cell — the same sentence twice across two columns.
    expect(within(draftRow).getByText('Ikke indsendt', { selector: '.badge' })).toBeInTheDocument()
    expect(within(draftRow).getAllByText('Ikke indsendt')).toHaveLength(1)
    expect(within(draftRow).queryByRole('button', { name: 'Godkend' })).toBeNull()
    // The checkbox is disabled for a non-pending / no-period row.
    expect(within(draftRow).getByRole('checkbox')).toBeDisabled()
  })

  // ── S124 / TASK-12402 — the manager-visibility rule ───────────────────────────
  // A manager may not read an un-submitted timesheet. The server withholds the three
  // month-derived fields; these assert the VIEW never fabricates them back.
  it('WITHHOLDS the registered hours on an un-submitted row: em dash, never "0,0"', async () => {
    mockOverview()
    renderPage()
    await waitFor(() => expect(screen.getByText('David Friis')).toBeInTheDocument())
    const draftRow = screen.getByTestId('team-row-emp004')

    // The norm cell reads "— / <expected> t": the EXPECTED norm is a standing contract fact the
    // manager may see; the REGISTERED figure is withheld.
    expect(within(draftRow).getByText(/—\s*\/\s*147,0 t/)).toBeInTheDocument()
    // The specific lie this task removes — a fabricated zero — must not appear.
    expect(within(draftRow).queryByText(/^0,0\s*\/\s*147,0 t$/)).toBeNull()

    // Owner ruling 2026-07-30 — "a manager cannot see anything before a month is submitted", so
    // flex and the ferie USED count are withheld too. `ferieUsed` was a genuine leak: it is
    // incremented inside the employee's own Skema save with no approval gate, so a drafted day
    // off moved this column. The QUOTA survives as the denominator.
    expect(within(draftRow).getByText(/—\s*\/\s*25 dage/)).toBeInTheDocument()
    const flexCell = draftRow.querySelector('[class*="flexCell"]')
    expect(flexCell?.textContent?.trim()).toBe('—')
  })

  it('renders NO progress bar for an un-submitted row (a 0% bar would assert "registered nothing")', async () => {
    mockOverview()
    renderPage()
    await waitFor(() => expect(screen.getByText('David Friis')).toBeInTheDocument())
    expect(screen.getByTestId('team-row-emp004').querySelector('[class*="barTrack"]')).toBeNull()
    // Contrast: a SUBMITTED row still shows its bar, so this is not a blanket removal.
    expect(screen.getByTestId('team-row-emp001').querySelector('[class*="barTrack"]')).not.toBeNull()
  })

  it('offers NO expander on an un-submitted row — the detail panel is entirely draft content', async () => {
    mockOverview()
    renderPage()
    await waitFor(() => expect(screen.getByText('David Friis')).toBeInTheDocument())
    // No chevron button: expanding would show withheld Normtimer/overtid AND fetch the per-task
    // "Fordeling af arbejdstid" + compliance for a period the employee never sent.
    expect(within(screen.getByTestId('team-row-emp004'))
      .queryByRole('button', { name: /detaljer for David Friis/ })).toBeNull()
    // Contrast: a submitted row keeps its expander.
    expect(within(screen.getByTestId('team-row-emp001'))
      .getByRole('button', { name: /detaljer for Anna Berg/ })).toBeInTheDocument()
  })

  it('leaves every row the employee CERTIFIED fully visible (the rule must not over-reach)', async () => {
    mockOverview()
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    // A manager must keep seeing everything about what they are asked to approve, and about what
    // they approved. SUBMITTED (legacy), EMPLOYEE_APPROVED and APPROVED all stay whole.
    expect(within(screen.getByTestId('team-row-emp001')).getByText(/147,0\s*\/\s*147,0 t/)).toBeInTheDocument()
    expect(within(screen.getByTestId('team-row-emp002')).getByText(/120,0\s*\/\s*147,0 t/)).toBeInTheDocument()
    expect(within(screen.getByTestId('team-row-emp005')).getByText(/130,0\s*\/\s*147,0 t/)).toBeInTheDocument()
  })

  // ── S127 / TASK-12706 — owner ruling R1, THE REVERSAL ────────────────────────
  // This test previously asserted the OPPOSITE, on emp003, with `100,0 / 147,0 t`: S124 deliberately
  // counted REJECTED as submitted ("the leader decided on these very numbers"). R1 outranks it — a
  // manager never sees a month the employee could not certify, and a rejected month is EDITABLE
  // again, so what the manager was watching was live in-progress content, not the decided numbers.
  it('R1: a REJECTED row is withheld exactly like an un-submitted one — figures, bar and expander', async () => {
    mockOverview()
    renderPage()
    await waitFor(() => expect(screen.getByText('Carla Eng')).toBeInTheDocument())
    const rejected = screen.getByTestId('team-row-emp003')

    // The month-derived hours are gone; the standing denominator survives, so the cell reads "— / 147,0 t".
    expect(within(rejected).queryByText(/100,0\s*\/\s*147,0 t/)).toBeNull()
    expect(within(rejected).getByText(/—\s*\/\s*147,0 t/)).toBeInTheDocument()
    // …and so is the flex balance (it was `0` — a number that renders, hence a real assertion).
    expect(rejected.querySelector('[class*="flexCell"]')?.textContent?.trim()).toBe('—')
    // No progress bar: a 0% bar would state the employee registered nothing.
    expect(rejected.querySelector('[class*="barTrack"]')).toBeNull()
    // No expander: the detail panel is built from the withheld figures plus two further fetches.
    expect(within(rejected).queryByRole('button', { name: /detaljer for Carla Eng/ })).toBeNull()

    // The decision context the leader keeps: the status badge and the ferie DENOMINATOR.
    expect(within(rejected).getByText('Afvist')).toBeInTheDocument()
    expect(within(rejected).getByText(/—\s*\/\s*25 dage/)).toBeInTheDocument()
  })
})

// ===================================================================================
// S127 / TASK-12713 — owner ruling R7: the rejection reason lives on the ROW.
//
// R1 (TASK-12706) withheld five month-derived figures on a REJECTED row, and this page keys
// `canExpand` on one of them (`normRegistered !== null`). The reason's only render site sat INSIDE
// that panel, so it became unreachable and its branch production-dead — a leader could no longer
// read why they rejected a month. R7 promotes it to row level.
//
// R1 is untouched by this: it governs the month's in-progress CONTENT (figures that move while the
// employee repairs the month), whereas the reason is the leader's own past DECISION, which the
// server never stopped sending. The tests below therefore assert BOTH halves — the reason present
// AND the five figures still absent — because a promotion that dragged a figure back with it would
// be an R1 regression wearing an R7 label.
//
// ⚠ Fixture discipline: the REJECTED fixtures here send `normRegistered` / `flexBalance` /
// `overtime` / `ferieUsed` / `hasWarning` as NULL, which is what the server now produces. This
// suite is hermetic (`vi.stubGlobal('fetch', mockFetch)`), so a fixture that hardcoded one of those
// would make these pass against a wire shape that no longer exists — the exact way the three stale
// R1 tests stayed green through the backend change.
// ===================================================================================
describe('TeamOversigt — the rejection reason at row level (S127 / TASK-12713, ruling R7)', () => {
  it('R7: the reason is on screen for a REJECTED row with NOTHING expanded', async () => {
    mockOverview()
    renderPage()
    await waitFor(() => expect(screen.getByText('Carla Eng')).toBeInTheDocument())

    // Nothing has been clicked: no detail panel is mounted anywhere on the page.
    expect(screen.queryByTestId('team-detail-row-emp003')).toBeNull()
    expect(screen.queryByText('Overblik')).toBeNull()

    // …and the reason is readable regardless.
    const strip = screen.getByTestId('team-rejection-emp003')
    expect(within(strip).getByText('Begrundelse for afvisning:')).toBeInTheDocument()
    expect(within(strip).getByText(/Mangler fordeling/)).toBeInTheDocument()
  })

  it('R7 did not re-open the panel: `canExpand` is untouched and the five figures stay withheld', async () => {
    mockOverview()
    renderPage()
    await waitFor(() => expect(screen.getByText('Carla Eng')).toBeInTheDocument())
    const rejected = screen.getByTestId('team-row-emp003')

    // The guard on the promotion. Surfacing the reason by making the row expandable again would
    // have handed back all five figures — R1 partially undone. It did not: still no chevron, and
    // clicking the row body opens nothing.
    expect(within(rejected).queryByRole('button', { name: /detaljer for Carla Eng/ })).toBeNull()
    const user = userEvent.setup()
    await user.click(rejected)
    expect(screen.queryByTestId('team-detail-row-emp003')).toBeNull()

    // And no withheld figure came along for the ride — the strip carries `rejectionReason` only.
    const strip = screen.getByTestId('team-rejection-emp003')
    expect(strip.textContent).toBe('Begrundelse for afvisning: Mangler fordeling')
    // The row's own cells are still the withheld renderings, unchanged by the promotion.
    expect(within(rejected).getByText(/—\s*\/\s*147,0 t/)).toBeInTheDocument()
    expect(rejected.querySelector('[class*="flexCell"]')?.textContent?.trim()).toBe('—')
    expect(rejected.querySelector('[class*="barTrack"]')).toBeNull()
  })

  it('no strip on a row that is not REJECTED, even when a stale reason rides along', async () => {
    // A reason survives a re-submit → re-approve round trip in the row payload. The gate is the
    // STATUS, not the presence of the field, so an approved month must not show why it was once
    // rejected. (Also pins that the strip is not simply "render whatever the server sent".)
    mockOverview([
      row({
        periodId: 'p-9', employeeId: 'emp009', displayName: 'Hanne Ibsen',
        status: 'APPROVED', decisionAt: '2026-04-02T08:00:00Z',
        rejectionReason: 'Mangler fordeling',
      }),
    ])
    renderPage()
    await waitFor(() => expect(screen.getByText('Hanne Ibsen')).toBeInTheDocument())
    expect(screen.queryByTestId('team-rejection-emp009')).toBeNull()
    expect(screen.queryByText('Begrundelse for afvisning:')).toBeNull()
  })

  it('ONE render site: the panel no longer renders the reason, so it cannot appear twice', async () => {
    // ⚠ DELIBERATELY OFF-CONTRACT FIXTURE, and the only one in this file. Under R1 the server never
    // sends a REJECTED row with `normRegistered` populated — but that combination is the ONLY state
    // in which a second render site could show itself, because it is what makes `canExpand` true
    // and lets the panel mount on a row that carries a reason. This asserts the S91 "one field, one
    // place" property by construction; it makes no claim about the wire (the three tests above do
    // that, on the real shape). Restore the deleted in-panel branch and this reds with
    // "found multiple elements".
    const user = userEvent.setup()
    mockOverview([
      row({
        periodId: 'p-8', employeeId: 'emp008', displayName: 'Gitte Juhl',
        status: 'REJECTED', decisionAt: '2026-04-01T08:00:00Z',
        rejectionReason: 'Mangler fordeling',
        normRegistered: 140,
      }),
    ])
    renderPage()
    await waitFor(() => expect(screen.getByText('Gitte Juhl')).toBeInTheDocument())
    expect(screen.getAllByText('Begrundelse for afvisning:')).toHaveLength(1)

    await user.click(screen.getByRole('button', { name: /detaljer for Gitte Juhl/ }))
    await screen.findByTestId('team-detail-row-emp008')
    // Panel open — still exactly one, and it is the row-level strip, not a panel copy.
    expect(screen.getAllByText('Begrundelse for afvisning:')).toHaveLength(1)
    expect(within(screen.getByTestId('team-rejection-emp008'))
      .getByText('Begrundelse for afvisning:')).toBeInTheDocument()
  })
})

// S146 / TASK-14608 — OQ-5 + R-33 item 5: the flex cell has THREE visibly different states, driven by
// the server's `flexBalanceState` ("withheld" | "none" | "recorded"), not re-derived client-side.
// Kind F: the "none" and "recorded" assertions fail on the pre-S146 code, which rendered a null
// balance as "—" for BOTH withheld and none, and had no month at all. The withheld case is a
// regression pin (R) — OQ-5 unchanged.
describe('TeamOversigt — flex balance: withheld / none / recorded (S146 TASK-14608)', () => {
  const states = [
    row({ periodId: 'p-1', employeeId: 'emp001', displayName: 'Anna Berg', flexBalance: 12.5, flexBalanceMonth: '2026-09', flexBalanceState: 'recorded' }),
    row({ periodId: 'p-2', employeeId: 'emp002', displayName: 'Bo Dahl', flexBalance: null, flexBalanceMonth: null, flexBalanceState: 'none' }),
    row({
      periodId: null, periodVersion: null, employeeId: 'emp004', displayName: 'David Friis', status: 'DRAFT',
      normRegistered: null, overtime: null, hasWarning: null, ferieUsed: null,
      flexBalance: null, flexBalanceMonth: null, flexBalanceState: 'withheld',
    }),
  ]

  it('recorded: the signed value, with the SETTLED month as "pr. <måned>" (a tooltip on the cell)', async () => {
    mockOverview(states)
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    const cell = screen.getByTestId('team-row-emp001').querySelector('[class*="flexCell"]')
    // The month is VISIBLE text in the cell (not only a tooltip): a second, muted line.
    expect(cell?.firstChild?.textContent).toBe('+12,5 t')
    expect(screen.getByTestId('flex-month-emp001').textContent).toBe('pr. september 2026')
  })

  it('none: submitted but nothing settled reads "ingen afregnet måned" — not a dash, not a number', async () => {
    mockOverview(states)
    renderPage()
    await waitFor(() => expect(screen.getByText('Bo Dahl')).toBeInTheDocument())
    const cell = screen.getByTestId('team-row-emp002').querySelector('[class*="flexCell"]')
    expect(cell?.textContent?.trim()).toBe('ingen afregnet måned')
    expect(screen.queryByTestId('flex-month-emp002')).toBeNull()
  })

  it('withheld: still a bare em dash (OQ-5, unchanged) — visibly different from "none"', async () => {
    mockOverview(states)
    renderPage()
    await waitFor(() => expect(screen.getByText('David Friis')).toBeInTheDocument())
    const cell = screen.getByTestId('team-row-emp004').querySelector('[class*="flexCell"]')
    expect(cell?.textContent?.trim()).toBe('—')
  })

  // S146 5a W2 — fail closed (kind F: the old final return printed "ingen afregnet måned" for ANY
  // non-withheld/non-recorded state). The casts are a DELIBERATE runtime contract slip: tsc forbids
  // these values, which is exactly why only a runtime pin can prove the view survives them.
  it('fails closed: an unrecognised state, or a malformed/missing month, renders the dash with no month', async () => {
    mockOverview([
      row({ periodId: 'p-1', employeeId: 'emp001', displayName: 'Anna Berg', flexBalance: null, flexBalanceMonth: null, flexBalanceState: 'bogus' as unknown as 'none' }),
      row({ periodId: 'p-2', employeeId: 'emp002', displayName: 'Bo Dahl', flexBalance: 3, flexBalanceMonth: '2026-13', flexBalanceState: 'recorded' }),
      row({ periodId: 'p-3', employeeId: 'emp003', displayName: 'Carla Eng', flexBalance: 3, flexBalanceMonth: null, flexBalanceState: 'recorded' }),
    ])
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    for (const id of ['emp001', 'emp002', 'emp003']) {
      const cell = screen.getByTestId(`team-row-${id}`).querySelector('[class*="flexCell"]')
      expect(cell?.textContent?.trim()).toBe('—')
      expect(screen.queryByTestId(`flex-month-${id}`)).toBeNull()
    }
    expect(screen.queryByText('ingen afregnet måned')).toBeNull()
  })

  it('the expanded Overblik panel shows the month on a second line for a recorded row', async () => {
    mockOverview(states)
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    await userEvent.setup().click(screen.getByTestId('team-row-emp001'))
    const value = await screen.findByTestId('flex-state-emp001')
    expect(value.textContent?.trim()).toBe('+12,5 t')
    expect(value.parentElement?.textContent).toContain('pr. september 2026')
  })
})

describe('TeamOversigt — KPI band (full team)', () => {
  /** The `.kpiValue` paragraph text inside the card whose label is `label`. */
  function kpiValueText(label: string): string {
    const card = screen.getByText(label, { selector: '.kpiLabel' }).closest('.kpiCard') as HTMLElement
    return (card.querySelector('.kpiValue')!.textContent ?? '').trim()
  }

  it('computes the 5 KPIs over the FULL team', async () => {
    mockOverview()
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    // Afventer = Indsendt count = 2 (SUBMITTED + EMPLOYEE_APPROVED).
    expect(kpiValueText('Afventer din godkendelse')).toBe('2')
    // Advarsler = hasWarning count = 2.
    expect(kpiValueText('Advarsler')).toBe('2')
    // Fravær i dag = awayToday count = 1.
    expect(kpiValueText('Fravær i dag')).toBe('1')
    // Godkendt = APPROVED count = "1 / 5" (value + "/ N" suffix).
    expect(kpiValueText('Godkendt')).toContain('1')
    expect(kpiValueText('Godkendt')).toContain('/ 5')
  })

  // ── S124 / TASK-12402 ─────────────────────────────────────────────────────────
  it('Godkendt keeps the FULL-TEAM denominator (the owner ruling: the row stays, so the tracker stays)', async () => {
    mockOverview()
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    // 5, not 4 — the un-submitted employee is still counted as someone who owes a month.
    expect(kpiValueText('Godkendt')).toContain('/ 5')
  })

  it('Norm-opfyldelse covers only the SENT rows and says so', async () => {
    mockOverview()
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    // 3 of the 5 fixture rows carry a figure. S127 / R1: TWO are withheld now — David Friis
    // (never sent) and Carla Eng (REJECTED). This count is the second, independent witness that
    // the REJECTED row really is withheld: it is computed from `normRegistered !== null` over the
    // whole roster, so it moves 4 → 3 on the fixture change alone.
    expect(screen.getByText(/3 af 5 indsendt/)).toBeInTheDocument()
  })

  it('Norm-opfyldelse shows — not 0% when NOBODY has submitted (early in every month)', async () => {
    // An all-draft team: averaging nothing and printing "0%" would assert the team registered
    // nothing — the same fabricated zero the row-level withholding removes.
    mockOverview([
      row({ periodId: null, periodVersion: null, employeeId: 'emp010', displayName: 'Frida Munk', status: 'DRAFT', normRegistered: null, overtime: null, hasWarning: null }),
      row({ periodId: null, periodVersion: null, employeeId: 'emp011', displayName: 'Gorm Nyborg', status: 'DRAFT', normRegistered: null, overtime: null, hasWarning: null }),
    ])
    renderPage()
    await waitFor(() => expect(screen.getByText('Frida Munk')).toBeInTheDocument())
    expect(screen.getByTestId('kpi-norm-value').textContent?.trim()).toBe('—')
    expect(screen.getByText(/0 af 2 indsendt/)).toBeInTheDocument()
  })
})

describe('TeamOversigt — filter chips + counts (full team)', () => {
  it('chip counts reflect the FULL team, not the filtered view', async () => {
    mockOverview()
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    // Alle 5 / Afventer 2 / Godkendt 1 / Advarsel 2 — counts on the chips.
    const alleChip = screen.getByRole('button', { name: /Alle/ })
    expect(within(alleChip).getByText('5')).toBeInTheDocument()
    const afventerChip = screen.getByRole('button', { name: /Afventer/ })
    expect(within(afventerChip).getByText('2')).toBeInTheDocument()
  })

  it('filtering by Afventer hides non-pending rows but keeps full-team chip counts', async () => {
    const user = userEvent.setup()
    mockOverview()
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    await user.click(screen.getByRole('button', { name: /Afventer/ }))
    // Only the two pending rows remain (Anna SUBMITTED, Emil EMPLOYEE_APPROVED).
    expect(screen.getByText('Anna Berg')).toBeInTheDocument()
    expect(screen.getByText('Emil Holm')).toBeInTheDocument()
    expect(screen.queryByText('Bo Dahl')).toBeNull()      // APPROVED filtered out
    expect(screen.queryByText('Carla Eng')).toBeNull()    // REJECTED filtered out
    // The "Alle" chip still shows the full-team count 5.
    const alleChip = screen.getByRole('button', { name: /Alle/ })
    expect(within(alleChip).getByText('5')).toBeInTheDocument()
  })

  it('filtering by Advarsel keeps only rows with hasWarning', async () => {
    const user = userEvent.setup()
    mockOverview()
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    await user.click(screen.getByRole('button', { name: /Advarsel/ }))
    expect(screen.getByText('Bo Dahl')).toBeInTheDocument()
    expect(screen.getByText('Emil Holm')).toBeInTheDocument()
    expect(screen.queryByText('Anna Berg')).toBeNull()
  })
})

describe('TeamOversigt — search', () => {
  it('lives-filters on name and employeeId (case-insensitive)', async () => {
    const user = userEvent.setup()
    mockOverview()
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    const box = screen.getByLabelText('Søg medarbejder')
    await user.type(box, 'carla')
    expect(screen.getByText('Carla Eng')).toBeInTheDocument()
    expect(screen.queryByText('Anna Berg')).toBeNull()
    // Clear → search by employeeId.
    await user.clear(box)
    await user.type(box, 'emp002')
    expect(screen.getByText('Bo Dahl')).toBeInTheDocument()
    expect(screen.queryByText('Carla Eng')).toBeNull()
  })

  it('shows the empty-state when nothing matches', async () => {
    const user = userEvent.setup()
    mockOverview()
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    await user.type(screen.getByLabelText('Søg medarbejder'), 'zzzz')
    expect(screen.getByText('Ingen medarbejdere matcher søgningen.')).toBeInTheDocument()
  })
})

describe('TeamOversigt — column sort', () => {
  it('sorts by name ascending then descending', async () => {
    const user = userEvent.setup()
    mockOverview()
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())

    const namesInOrder = () =>
      screen.getAllByTestId(/^team-row-/).map(r => within(r).getByText(/Berg|Dahl|Eng|Friis|Holm/).textContent)

    await user.click(screen.getByText(/Medarbejder/))
    expect(namesInOrder()).toEqual(['Anna Berg', 'Bo Dahl', 'Carla Eng', 'David Friis', 'Emil Holm'])
    // Flip to descending.
    await user.click(screen.getByText(/Medarbejder/))
    expect(namesInOrder()).toEqual(['Emil Holm', 'David Friis', 'Carla Eng', 'Bo Dahl', 'Anna Berg'])
  })
})

describe('TeamOversigt — bulk approve (sequential, status-aware)', () => {
  it('"Godkend N valgte" fires N sequential approves and clears the succeeded', async () => {
    const user = userEvent.setup()
    const approveUrls: string[] = []
    mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
      if (typeof url === 'string' && url.includes('/approve') && init?.method === 'POST') {
        approveUrls.push(url)
        return jsonResponse({ status: 'APPROVED' })
      }
      if (typeof url === 'string' && url.includes('/api/approval/team-overview')) {
        return jsonResponse({ employees: team })
      }
      return jsonResponse({})
    })
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())

    // Select the two pending rows via "Vælg alle".
    await user.click(screen.getByRole('checkbox', { name: 'Vælg alle' }))
    const bulkBtn = await screen.findByRole('button', { name: /Godkend 2 valgte/ })
    await user.click(bulkBtn)

    // Two approve POSTs fired (one per pending row), to the right period ids.
    await waitFor(() => expect(approveUrls.length).toBe(2))
    expect(approveUrls.some(u => u.includes('/api/approval/p-1/approve'))).toBe(true)
    expect(approveUrls.some(u => u.includes('/api/approval/p-5/approve'))).toBe(true)
  })

  it('a 409 lost-race row is surfaced (not silently dropped)', async () => {
    const user = userEvent.setup()
    mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
      if (typeof url === 'string' && url.includes('/approve') && init?.method === 'POST') {
        return {
          ok: false, status: 409, headers: new Headers(),
          json: async () => ({ error: 'conflict' }),
          text: async () => JSON.stringify({ error: 'conflict' }),
        }
      }
      if (typeof url === 'string' && url.includes('/api/approval/team-overview')) {
        return jsonResponse({ employees: [team[0]] })
      }
      return jsonResponse({})
    })
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    await user.click(screen.getByRole('checkbox', { name: 'Vælg Anna Berg' }))
    await user.click(await screen.findByRole('button', { name: /Godkend 1 valgte/ }))
    // The 409 is surfaced in the failure message, by name.
    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Anna Berg: måneden er ændret eller behandlet i mellemtiden',
    )
  })
})

describe('TeamOversigt — reject dialog (kit Radix Dialog)', () => {
  // S155 RED (B-7, K2). Red conditions: today the confirm button is enabled with no text, so the first
  // `toBeDisabled` fails with "Received element is not disabled". The "valgfri" and maxlength lines
  // fail on their own text. M26 (the button looks at the untrimmed text) is caught by the spaces step.
  it('the confirm button is off until the trimmed reason has a character; "valgfri" is gone; 1000 characters at most', async () => {
    const user = userEvent.setup()
    mockOverview([team[0]])
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())

    await user.click(screen.getByRole('button', { name: 'Afvis' }))
    const dialog = await screen.findByRole('dialog')
    const confirm = within(dialog).getByRole('button', { name: 'Afvis måned' })
    const box = within(dialog).getByRole('textbox')

    expect(confirm).toBeDisabled()
    expect(dialog).not.toHaveTextContent(/valgfri/i)
    expect(box).toHaveAttribute('maxlength', '1000')
    // Step-5a ruling 22: the field says why the button is off.
    expect(box).toBeRequired()
    expect(box).toHaveAccessibleDescription('En begrundelse er påkrævet.')
    expect(within(dialog).getByText('En begrundelse er påkrævet.')).toBeVisible()

    await user.type(box, '   {Enter}  ')
    expect(confirm).toBeDisabled()
    await user.type(box, 'x')
    expect(confirm).toBeEnabled()
    await user.clear(box)
    expect(confirm).toBeDisabled()
  })

  // GUARD. Mutation: send `rejectReason` in place of `rejectReason.trim()`.
  it('Afvis opens a role=dialog; confirm POSTs the trimmed reason', async () => {
    const user = userEvent.setup()
    let rejectBody: unknown = null
    mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
      if (typeof url === 'string' && url.includes('/reject') && init?.method === 'POST') {
        rejectBody = JSON.parse(init.body as string)
        return jsonResponse({ status: 'REJECTED' })
      }
      if (typeof url === 'string' && url.includes('/api/approval/team-overview')) {
        return jsonResponse({ employees: [team[0]] })
      }
      return jsonResponse({})
    })
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())

    await user.click(screen.getByRole('button', { name: 'Afvis' }))
    const dialog = await screen.findByRole('dialog')
    const textarea = within(dialog).getByPlaceholderText('Skriv en kort begrundelse til medarbejderen…')
    await user.type(textarea, '  Mangler hviletid  ')
    await user.click(within(dialog).getByRole('button', { name: 'Afvis måned' }))

    await waitFor(() => expect(rejectBody).toEqual({ reason: 'Mangler hviletid' }))
  })

  it('Escape closes the reject dialog WITHOUT firing a reject POST', async () => {
    const user = userEvent.setup()
    mockOverview([team[0]])
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    await user.click(screen.getByRole('button', { name: 'Afvis' }))
    await screen.findByRole('dialog')
    await user.keyboard('{Escape}')
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    const rejectCalls = mockFetch.mock.calls.filter((c: unknown[]) =>
      typeof c[0] === 'string' && (c[0] as string).includes('/reject'))
    expect(rejectCalls).toHaveLength(0)
  })
})

describe('TeamOversigt — reopen visibility (S89 Phase 1: leader+)', () => {
  it('a Leader SEES the Genåbn control on a decided row (was LocalHR+ pre-S89)', async () => {
    authState.role = 'LocalLeader'
    mockOverview()
    renderPage()
    await waitFor(() => expect(screen.getByText('Bo Dahl')).toBeInTheDocument())
    const approvedRow = screen.getByTestId('team-row-emp002') // APPROVED
    expect(within(approvedRow).getByRole('button', { name: 'Genåbn' })).toBeInTheDocument()
  })

  it('LocalHR also sees the Genåbn control on a decided row', async () => {
    authState.role = 'LocalHR'
    mockOverview()
    renderPage()
    await waitFor(() => expect(screen.getByText('Bo Dahl')).toBeInTheDocument())
    const approvedRow = screen.getByTestId('team-row-emp002')
    expect(within(approvedRow).getByRole('button', { name: 'Genåbn' })).toBeInTheDocument()
  })

  it('a REJECTED row shows NO Genåbn (not reopenable; the employee re-submits) — S91 dead-button fix', async () => {
    authState.role = 'LocalLeader'
    mockOverview()
    renderPage()
    await waitFor(() => expect(screen.getByText('Carla Eng')).toBeInTheDocument())
    const rejectedRow = screen.getByTestId('team-row-emp003') // REJECTED
    // RED on the old code: a REJECTED (isDecided) row rendered a dead Genåbn that 409s.
    expect(within(rejectedRow).queryByRole('button', { name: 'Genåbn' })).toBeNull()
    expect(within(rejectedRow).getByText('Afventer ny indsendelse')).toBeInTheDocument()
  })
})

// ── S90 / TASK-9005 — payroll-export lock surfacing ──────────────────────────
// Once a month is sent to lønkørsel (payrollExported=true) the reopen control
// disappears (corrections-only, ADR-034) and a non-actionable "Sendt til
// lønkørsel" indicator shows instead. A non-exported decided row keeps the S89
// leader-reopen behavior.
describe('TeamOversigt — payroll-export lock (S90)', () => {
  it('an EXPORTED decided row hides Genåbn and shows "Sendt til lønkørsel"', async () => {
    mockOverview([
      row({
        periodId: 'p-2', employeeId: 'emp002', displayName: 'Bo Dahl',
        status: 'APPROVED', payrollExported: true, payrollExportedAt: '2026-04-12T08:00:00Z',
      }),
    ])
    renderPage()
    await waitFor(() => expect(screen.getByText('Bo Dahl')).toBeInTheDocument())
    const exportedRow = screen.getByTestId('team-row-emp002')
    // No reopen control — the month is locked.
    expect(within(exportedRow).queryByRole('button', { name: 'Genåbn' })).toBeNull()
    // The non-actionable lock indicator is shown instead.
    expect(within(exportedRow).getByText('Sendt til lønkørsel')).toBeInTheDocument()
  })

  it('a NON-exported decided row still shows Genåbn (S89 preserved)', async () => {
    mockOverview([
      row({
        periodId: 'p-2', employeeId: 'emp002', displayName: 'Bo Dahl',
        status: 'APPROVED', payrollExported: false,
      }),
    ])
    renderPage()
    await waitFor(() => expect(screen.getByText('Bo Dahl')).toBeInTheDocument())
    const decidedRow = screen.getByTestId('team-row-emp002')
    expect(within(decidedRow).getByRole('button', { name: 'Genåbn' })).toBeInTheDocument()
    expect(within(decidedRow).queryByText('Sendt til lønkørsel')).toBeNull()
  })

  it('the detail footer hides "Genåbn måned" and shows the lock indicator for an exported row', async () => {
    const user = userEvent.setup()
    mockOverview([
      row({
        periodId: 'p-2', employeeId: 'emp002', displayName: 'Bo Dahl',
        status: 'APPROVED', payrollExported: true, payrollExportedAt: '2026-04-12T08:00:00Z',
      }),
    ])
    renderPage()
    await waitFor(() => expect(screen.getByText('Bo Dahl')).toBeInTheDocument())
    // Expand the detail panel.
    await user.click(screen.getByRole('button', { name: /detaljer for Bo Dahl/ }))
    const detail = await screen.findByTestId('team-detail-row-emp002')
    expect(within(detail).queryByRole('button', { name: 'Genåbn måned' })).toBeNull()
    expect(within(detail).getByText('Sendt til lønkørsel')).toBeInTheDocument()
  })

  it('the detail footer keeps "Genåbn måned" for a NON-exported decided row (S89 preserved)', async () => {
    const user = userEvent.setup()
    mockOverview([
      row({
        periodId: 'p-2', employeeId: 'emp002', displayName: 'Bo Dahl',
        status: 'APPROVED', payrollExported: false,
      }),
    ])
    renderPage()
    await waitFor(() => expect(screen.getByText('Bo Dahl')).toBeInTheDocument())
    await user.click(screen.getByRole('button', { name: /detaljer for Bo Dahl/ }))
    const detail = await screen.findByTestId('team-detail-row-emp002')
    expect(within(detail).getByRole('button', { name: 'Genåbn måned' })).toBeInTheDocument()
    expect(within(detail).queryByText('Sendt til lønkørsel')).toBeNull()
  })
})

// ── S116 / TASK-11602 — the typed-switch WIRE pins for the mutation trio ─────
// The approve/reject/reopen call sites switched from `post<unknown>(templateUrl)`
// to the typed spec-keyed forms. These pins assert the EXACT wire behavior of
// each (URL byte-identical, approve carries NO body — the op binds no request
// DTO — and reject/reopen carry the identical bodies), so a regression in the
// typed client's URL interpolation or body threading reds this file. The call
// FORM itself (typed vs bare-legacy) is additionally audited + lint-tiered —
// a bare `post(url)` legacy call would pass these wire pins, which is why the
// call-form audit is a separate acceptance criterion (Reviewer N1).
describe('TeamOversigt — S116 typed-switch wire pins (approve/reject/reopen)', () => {
  type Captured = { url: string; method: string; body: unknown }

  function captureAll(roster = team) {
    const calls: Captured[] = []
    mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
      calls.push({
        url,
        method: init?.method ?? 'GET',
        body: typeof init?.body === 'string' ? JSON.parse(init.body) : undefined,
      })
      if (typeof url === 'string' && url.includes('/api/approval/team-overview')) {
        return jsonResponse({ employees: roster })
      }
      return jsonResponse({ periodId: 'p-x', status: 'APPROVED' })
    })
    return calls
  }

  it('approve: POST /api/approval/{periodId}/approve — exact URL, NO body', async () => {
    const user = userEvent.setup()
    const calls = captureAll([team[0]]) // Anna, SUBMITTED, p-1
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    await user.click(screen.getByRole('button', { name: 'Godkend' }))
    await waitFor(() => {
      const post = calls.find(c => c.method === 'POST')
      expect(post?.url).toBe('/api/approval/p-1/approve')
      expect(post?.body).toBeUndefined()
    })
  })

  it('reject: POST /api/approval/{periodId}/reject — exact URL, {reason} body', async () => {
    const user = userEvent.setup()
    const calls = captureAll([team[0]])
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    await user.click(screen.getByRole('button', { name: 'Afvis' }))
    const dialog = await screen.findByRole('dialog')
    await user.type(
      within(dialog).getByPlaceholderText('Skriv en kort begrundelse til medarbejderen…'),
      'Mangler hviletid',
    )
    await user.click(within(dialog).getByRole('button', { name: 'Afvis måned' }))
    await waitFor(() => {
      const post = calls.find(c => c.method === 'POST')
      expect(post?.url).toBe('/api/approval/p-1/reject')
      expect(post?.body).toEqual({ reason: 'Mangler hviletid' })
    })
  })

  it('reopen: POST /api/approval/{periodId}/reopen — exact URL, the fixed leader reason body', async () => {
    const user = userEvent.setup()
    const calls = captureAll([team[1]]) // Bo, APPROVED, p-2 → Genåbn visible
    renderPage()
    await waitFor(() => expect(screen.getByText('Bo Dahl')).toBeInTheDocument())
    await user.click(screen.getByRole('button', { name: 'Genåbn' }))
    await waitFor(() => {
      const post = calls.find(c => c.method === 'POST')
      expect(post?.url).toBe('/api/approval/p-2/reopen')
      expect(post?.body).toEqual({ reason: 'Genåbnet af leder' })
    })
  })
})

// ── Nav redirect: godkend/godkendelser → godkend/oversigt (OQ-3) ─────────────
// A standalone routing check mirroring App.tsx's <Navigate>. The TeamOversigt
// page must mount under /godkend/oversigt after the redirect.
describe('TeamOversigt — nav redirect', () => {
  it('godkend/godkendelser redirects to godkend/oversigt (renders Teamoversigt)', async () => {
    mockOverview([team[0]])
    renderWithCalendar(
      '2026-03-15',
      <MemoryRouter initialEntries={['/godkend/godkendelser']}>
        <Routes>
          <Route path="/godkend/oversigt" element={<TeamOversigt />} />
          <Route path="/godkend/godkendelser" element={<Navigate to="/godkend/oversigt" replace />} />
        </Routes>
      </MemoryRouter>,
    )
    await waitFor(() =>
      expect(screen.getByRole('heading', { name: 'Teamoversigt' })).toBeInTheDocument())
  })
})

// ── Server-today authority (S143 / TASK-14304) ───────────────────────────────
// This page used to seed the year/month it opens on from `new Date()` — the DEVICE's clock. Owner
// ruling OQ-1a/1b made the SERVER the authority instead, delivered once at app start and carried
// by `useCalendarToday()` (`contexts/CalendarContext.tsx`). The two facts below prove the
// migration: they force the device onto a time zone AND an instant that disagree with the
// confirmed day on the calendar year, so the two clocks are provably in conflict — not
// coincidentally aligned, which is exactly the blindness a Danish developer host has by default
// (see `lib/__tests__/testTimeZone.ts`) — and then assert the page's FIRST request, and its
// visible month label, both carry the SERVER's year+month, never the device's.
describe('TeamOversigt — server-today authority (S143 / TASK-14304)', () => {
  let restoreTz: string | undefined

  beforeAll(() => {
    // America/New_York is UTC-05:00 in January (EST) — 6 hours behind Copenhagen (CET,
    // UTC+01:00), enough to put the two on different CALENDAR YEARS at the instant below.
    restoreTz = forceTestTimeZone('America/New_York')
  })

  afterAll(() => {
    restoreTestTimeZone(restoreTz)
  })

  beforeEach(() => {
    // `toFake: ['Date']` only — `setTimeout`/`setInterval` stay REAL, so the `waitFor` below keeps
    // working normally; only `new Date()` reads the pinned instant (mirrors
    // `useEditPerson.test.tsx`'s S142 regression-guard block, the first site this exact
    // fake-timers shape shipped for).
    vi.useFakeTimers({ toFake: ['Date'] })
    // 2026-01-01 03:00 UTC. In New York (EST, UTC-05:00) it is still 2025-12-31 22:00 — the
    // DEVICE's December, year 2025. In Copenhagen (CET, UTC+01:00) it is already 2026-01-01
    // 04:00 — the AUTHORITY's January, year 2026.
    vi.setSystemTime(new Date('2026-01-01T03:00:00Z'))
  })

  afterEach(() => {
    vi.useRealTimers()
  })

  // THE GUARD ON THE GUARD: if the zone forcing above ever stopped taking effect, this fact would
  // not fail — it would quietly start passing again with the device and Copenhagen coincidentally
  // agreeing, which is the worst outcome available. Literal values, never derived from the code
  // under test.
  it('runs on a device date behind the authority date, which is what lets the fact below fail on a regression', () => {
    const pinned = new Date('2026-01-01T03:00:00Z')
    expect(pinned.getFullYear()).toBe(2025)
    expect(pinned.getMonth()).toBe(11) // December, 0-based
    expect(pinned.getDate()).toBe(31)
  })

  it('opens on the SERVER month (Januar 2026), not the device month (December 2025), when the two disagree', async () => {
    mockOverview()
    renderPage('2026-01-01')
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())

    // The visible month stepper reads the authority's month — LITERAL, not a re-derivation.
    expect(screen.getByTestId('month-label')).toHaveTextContent('Januar 2026')

    // And the request the page actually sent carries the authority's year+month, not the
    // device's (which would have been year=2025&month=12 pre-migration).
    const call = mockFetch.mock.calls.find(
      (c: unknown[]) =>
        typeof c[0] === 'string' && (c[0] as string).includes('/api/approval/team-overview'),
    )
    const url = call?.[0] as string
    expect(url).toContain('year=2026')
    expect(url).toContain('month=1')
  })
})

// S149 / TASK-14920 — kind R (a regression pin: the stepper moves one month per click, also under
// <React.StrictMode>, which main.tsx wraps the app in and which calls every state updater twice in
// development). An updater that calls another setter is impure: the double call stepped the year
// twice at a year boundary. Proven on the pre-fix stepper (React 19, jsdom): ONE click across
// December or January double-steps under StrictMode (Januar 2028 instead of 2027), which is the
// user's and the e2e journey's path. The two-click pins (both clicks in one act) are a second
// trigger of the same defect.
describe('TeamOversigt — month stepper is pure under StrictMode (S149 / TASK-14920)', () => {
  function renderStrict(today: string) {
    return renderWithCalendar(
      today,
      <StrictMode>
        <MemoryRouter>
          <TeamOversigt />
        </MemoryRouter>
      </StrictMode>,
    )
  }

  // Ends each test on the final month's request, so its response settles before the test ends.
  const awaitMonthFetch = (year: number, month: number) =>
    waitFor(() =>
      expect(
        mockFetch.mock.calls.some(
          (c: unknown[]) =>
            typeof c[0] === 'string' &&
            c[0].includes('/api/approval/team-overview') &&
            c[0].includes(`year=${year}`) &&
            c[0].includes(`month=${month}`),
        ),
      ).toBe(true),
    )

  it('steps Næste across December into the next year exactly one year', async () => {
    mockOverview()
    renderStrict('2026-11-15')
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    expect(screen.getByTestId('month-label')).toHaveTextContent('November 2026')

    const next = screen.getByRole('button', { name: /Næste/ })
    act(() => { fireEvent.click(next); fireEvent.click(next) })

    expect(screen.getByTestId('month-label')).toHaveTextContent('Januar 2027')
    await awaitMonthFetch(2027, 1)
  })

  it('steps one Næste click across December into the next year exactly one year', async () => {
    mockOverview()
    renderStrict('2026-12-15')
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    expect(screen.getByTestId('month-label')).toHaveTextContent('December 2026')

    fireEvent.click(screen.getByRole('button', { name: /Næste/ }))

    expect(screen.getByTestId('month-label')).toHaveTextContent('Januar 2027')
    await awaitMonthFetch(2027, 1)
  })

  it('steps one Forrige click across January into the previous year exactly one year', async () => {
    mockOverview()
    renderStrict('2026-01-15')
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    expect(screen.getByTestId('month-label')).toHaveTextContent('Januar 2026')

    fireEvent.click(screen.getByRole('button', { name: /Forrige/ }))

    expect(screen.getByTestId('month-label')).toHaveTextContent('December 2025')
    await awaitMonthFetch(2025, 12)
  })

  it('steps Forrige across January into the previous year exactly one year', async () => {
    mockOverview()
    renderStrict('2026-02-15')
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    expect(screen.getByTestId('month-label')).toHaveTextContent('Februar 2026')

    const prev = screen.getByRole('button', { name: /Forrige/ })
    act(() => { fireEvent.click(prev); fireEvent.click(prev) })

    expect(screen.getByTestId('month-label')).toHaveTextContent('December 2025')
    await awaitMonthFetch(2025, 12)
  })
})

// S150 / TASK-15053 — the team overview's per-row flex outcome (`flexOutcome`), read through the
// same three states as the balance. Kind N. A withheld or none row shows nothing of it, even when the
// member holds a value (the screen never re-derives the state).
describe('TeamOversigt — the recorded month\'s flex outcome (S150 TASK-15053)', () => {
  const OUT = {
    capState: 'FORFEITED' as const,
    capRemovedHours: 12,
    exitKind: null,
    exitDate: null,
    exitForfeitedHours: null,
    exitDeficitHours: null,
    minusCapBreachHours: null,
    dailyCapExcessHours: 0,
  }
  const recorded = row({ periodId: 'p-1', employeeId: 'emp001', displayName: 'Anna Berg', flexBalanceState: 'recorded', flexOutcome: OUT })
  const withheld = row({
    periodId: null, periodVersion: null, employeeId: 'emp004', displayName: 'David Friis', status: 'DRAFT',
    normRegistered: null, overtime: null, hasWarning: null, ferieUsed: null,
    flexBalance: null, flexBalanceMonth: null, flexBalanceState: 'withheld', flexOutcome: OUT,
  })
  const none = row({
    periodId: 'p-2', employeeId: 'emp002', displayName: 'Bo Dahl',
    flexBalance: null, flexBalanceMonth: null, flexBalanceState: 'none', flexOutcome: OUT,
  })

  it('L-11 (N) a recorded row shows why the balance moved, in its expanded Overblik panel', async () => {
    mockOverview([recorded])
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    await userEvent.setup().click(screen.getByTestId('team-row-emp001'))
    const line = await screen.findByTestId('flex-outcome-emp001')
    expect(line.textContent).toBe('Fjernet ved flexgrænsen: 12 t')
  })

  it('L-12 (N) a withheld row and a none row show nothing of the outcome, even if the member is set', async () => {
    mockOverview([withheld, none])
    renderPage()
    await waitFor(() => expect(screen.getByText('David Friis')).toBeInTheDocument())
    const user = userEvent.setup()
    await user.click(screen.getByTestId('team-row-emp004'))
    await user.click(screen.getByTestId('team-row-emp002'))
    await screen.findByTestId('flex-state-emp002')
    expect(screen.queryByTestId('flex-outcome-emp004')).toBeNull()
    expect(screen.queryByTestId('flex-outcome-emp002')).toBeNull()
    expect(screen.queryByText(/Fjernet ved flexgrænsen/)).toBeNull()
  })
})

// ── S155 B-8 (K2): the leader sees the month's real deadline ────────────────
describe('TeamOversigt — the leader deadline is the served managerDeadline (QUAL-330)', () => {
  // The deadline is a calendar date (ADR-042): it reads the same on a device west of UTC, where
  // `new Date('2026-04-05')` shown in local time is 4 April.
  let restoreTz: string | undefined
  beforeAll(() => { restoreTz = forceTestTimeZone('America/New_York') })
  afterAll(() => { restoreTestTimeZone(restoreTz) })

  // S155 RED. Red conditions: today the panel reads "lederfrist 10. marts" (the fixed 10th of the
  // month shown), so `toHaveTextContent` fails for all three rows. The 2nd and 3rd are stored
  // deadlines that differ from the computed one (month end + 5 days); the 3rd is also not in April,
  // so a month name taken from the month shown fails.
  it.each([
    ['2026-04-05', 'lederfrist 5. april'],
    ['2026-04-09', 'lederfrist 9. april'],
    ['2026-05-12', 'lederfrist 12. maj'],
  ])('March with managerDeadline %s shows "%s"', async (managerDeadline, text) => {
    const user = userEvent.setup()
    mockOverview([row({ managerDeadline })])
    renderPage()
    await waitFor(() => expect(screen.getByText('Jesper Andersen')).toBeInTheDocument())
    await user.click(screen.getByRole('button', { name: /detaljer for Jesper Andersen/ }))
    const panel = await screen.findByTestId('team-detail-row-emp001')
    expect(panel).toHaveTextContent(`Indsendt 29. marts 2026 · ${text}`)
    expect(panel).not.toHaveTextContent('lederfrist 10.')
  })
})

// S156 RED, TASK-15601-T (K1; REF A-1, A-2, A-4): the blank weekdays in the column "Advarsler". The rows carry
// `blankWeekdays` as the server serves it (null on a month that is not sent).
// RED on the base: the column prints no mark, so each cell reads "—" or "Manglende fordeling" only
// ("expected '—' to be '4 tomme dage'").
describe('TeamOversigt — the mark for blank weekdays (S156)', () => {
  const withBlank = (over: Partial<TeamOverviewRow>, blankWeekdays: string[] | null) =>
    ({ ...row(over), blankWeekdays })

  const advarsler = (employeeId: string) => {
    const header = screen.getByRole('columnheader', { name: 'Advarsler' })
    const index = Array.from(header.parentElement!.children).indexOf(header)
    return screen.getByTestId(`team-row-${employeeId}`).children[index] as HTMLElement
  }

  const marked = [
    withBlank({ periodId: 'p-1', employeeId: 'emp001', displayName: 'Anna Berg' },
      ['2026-03-03', '2026-03-04', '2026-03-05', '2026-03-06']),
    withBlank({ periodId: 'p-2', employeeId: 'emp002', displayName: 'Bo Dahl', hasWarning: true }, ['2026-03-03']),
    withBlank({ periodId: 'p-3', employeeId: 'emp003', displayName: 'Carla Eng' }, []),
    withBlank({
      periodId: 'p-4', employeeId: 'emp004', displayName: 'David Friis', status: 'DRAFT', normRegistered: null,
      overtime: null, hasWarning: null, ferieUsed: null, flexBalance: null, flexBalanceMonth: null, flexBalanceState: 'withheld',
    }, null),
  ]

  it('shows "4 tomme dage" and "1 tom dag"; a month without any, or not sent, shows nothing', async () => {
    mockOverview(marked)
    renderPage()
    await screen.findByText('Anna Berg')
    expect(advarsler('emp001').textContent).toBe('4 tomme dage')
    expect(advarsler('emp002')).toHaveTextContent('1 tom dag')
    expect(advarsler('emp002').textContent).not.toContain('tomme')
    expect(advarsler('emp003').textContent).toBe('—')
    expect(advarsler('emp004').textContent).toBe('—')
  })

  it('shows both marks, "Manglende fordeling" first, and no dash (A-4)', async () => {
    mockOverview(marked)
    renderPage()
    await screen.findByText('Bo Dahl')
    const cell = advarsler('emp002')
    const fordeling = within(cell).getByText('Manglende fordeling')
    const tom = within(cell).getByText('1 tom dag')
    expect(fordeling.compareDocumentPosition(tom) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
    expect(cell.textContent).not.toContain('—')
  })

  // Ruling 59: the total "Advarsler" and the filter "Advarsel" count a row with blank days, once per person.
  // RED on the base: both count `hasWarning` alone ("expected '2' to be '3'"). Adding the two marks up
  // instead of counting people gives 4.
  it('counts a person with blank days in the total and the filter, once when both marks show', async () => {
    const user = userEvent.setup()
    mockOverview([
      ...marked,
      withBlank({ periodId: 'p-5', employeeId: 'emp005', displayName: 'Emil Holm', hasWarning: true }, []),
    ])
    renderPage()
    await screen.findByText('Anna Berg')
    const card = screen.getByText('Advarsler', { selector: '.kpiLabel' }).closest('.kpiCard') as HTMLElement
    expect(card.querySelector('.kpiValue')!.textContent?.trim()).toBe('3')

    const chip = screen.getByRole('button', { name: /Advarsel/ })
    expect(within(chip).getByText('3')).toBeInTheDocument()
    await user.click(chip)
    expect(screen.getByText('Anna Berg')).toBeInTheDocument() // blank days only
    expect(screen.getByText('Bo Dahl')).toBeInTheDocument()   // both
    expect(screen.getByText('Emil Holm')).toBeInTheDocument() // allocation only
    expect(screen.queryByText('Carla Eng')).toBeNull()        // sent, no blank days
    expect(screen.queryByText('David Friis')).toBeNull()      // not sent
  })
})
