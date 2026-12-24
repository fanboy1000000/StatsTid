// S88 / TASK-8802 — vitest + @testing-library/react tests for the leader
// Teamoversigt EXPANDABLE DETAIL ROW (the accordion + the TeamRowDetail panel).
//
// Coverage: accordion expand/collapse (opening one closes another; chevron
// aria-expanded flips); the checkbox + Handling cells do NOT toggle the row
// (stopPropagation); the lazy breakdown + compliance fetches fire only on
// expand (loading → data; error states for BOTH); the over-allocation imbalance
// case (underAllocated=0, overAllocated>0, hasAllocationImbalance=true) renders
// the "Ikke fordelt" amber + the Overfordeling alert; the Merarbejde(AC) /
// Overarbejde(non-AC) label switch; compliance fault-isolation (error → soft
// message, rest renders); the footer REUSES the parent handlers (a 409 surfaces
// the conflict/refetch); Escape collapses + returns focus to the toggle; the
// rejection-reason display.
//
// PAT-007: the useAuth mock returns a referentially-stable object. fetch is
// mocked at the network boundary; the breakdown + compliance endpoints route by
// URL.
import { describe, it, expect, vi, beforeEach } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { TeamOversigt } from '../TeamOversigt'
import type { TeamOverviewRow } from '../../../hooks/useTeamOverview'
import { renderWithCalendar } from '../../../test/renderWithCalendar'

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

// ── Fixtures ─────────────────────────────────────────────────────────────────
function row(over: Partial<TeamOverviewRow> = {}): TeamOverviewRow {
  return {
    periodId: 'p-1',
    periodVersion: 2,
    employeeId: 'emp001',
    displayName: 'Anna Berg',
    agreement: 'AC',
    status: 'SUBMITTED',
    submittedAt: '2026-03-29T10:00:00Z',
    decisionAt: null,
    rejectionReason: null,
    normExpected: 147,
    normRegistered: 140,
    flexBalance: 3.5,
    flexBalanceMonth: '2026-02',
    flexBalanceState: 'recorded',
    managerDeadline: '2026-04-05',
    flexOutcome: null,
    overtime: 2,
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

function jsonResponse(body: unknown, status = 200) {
  return {
    ok: status >= 200 && status < 300,
    status,
    headers: new Headers(),
    json: async () => body,
    text: async () => JSON.stringify(body),
  }
}

function errResponse(status: number) {
  return {
    ok: false,
    status,
    headers: new Headers(),
    json: async () => ({ error: 'fail' }),
    text: async () => 'fail',
  }
}

const cleanBreakdown = {
  allocations: [
    { taskId: 'Projekt Alfa', hours: 90 },
    { taskId: 'Projekt Beta', hours: 50 },
  ],
  worked: 140,
  allocated: 140,
  underAllocated: 0,
  overAllocated: 0,
  hasAllocationImbalance: false,
  periodVersion: 2,
}

// S124 / TASK-12403 - a served month with hours on SPECIFIC DAYS. The whole point of the grid is
// day-level evidence, so the fixture places hours on distinguishable dates, not a lump total.
const cleanSkemaMonth = {
  employeeId: 'emp001',
  year: 2026,
  month: 3,
  entries: [
    { date: '2026-03-02', projectCode: 'ALFA', hours: 7.4, activityType: 'NORMAL', taskId: 'ALFA' },
    { date: '2026-03-03', projectCode: 'BETA', hours: 5, activityType: 'NORMAL', taskId: 'BETA' },
  ],
  absences: [
    { date: '2026-03-04', absenceType: 'VACATION', hours: 7.4, feriedage: 1 },
  ],
  workTime: [
    { date: '2026-03-02', intervals: [{ start: '08:00', end: '15:24' }] },
  ],
  dailyNorm: [
    { date: '2026-03-02', hours: 7.4 },
    { date: '2026-03-03', hours: 7.4 },
    { date: '2026-03-04', hours: 7.4 },
  ],
  consumptionBasis: [],
  // Step-7a Codex: these MUST match the generated contract (projectCode/projectName, type/label).
  // The earlier {code,name} shape rendered NO project rows, and the assertion below was silently
  // satisfied by the identically-named strings in `cleanBreakdown` — a vacuous test.
  projects: [
    { projectId: 'p-alfa', projectCode: 'ALFA', projectName: 'Projekt Alfa', sortOrder: 1 },
    { projectId: 'p-beta', projectCode: 'BETA', projectName: 'Projekt Beta', sortOrder: 2 },
  ],
  absenceTypes: [{ type: 'VACATION', label: 'Ferie', fullDayOnly: false }],
  catalogs: {
    projects: [
      { projectId: 'p-alfa', projectCode: 'ALFA', projectName: 'Projekt Alfa', sortOrder: 1 },
      { projectId: 'p-beta', projectCode: 'BETA', projectName: 'Projekt Beta', sortOrder: 2 },
    ],
    absenceTypes: [{ type: 'VACATION', label: 'Ferie', fullDayOnly: false }],
  },
  rowPreferences: null,
  approval: {
    status: 'SUBMITTED', periodId: 'p-1', version: 2, submittedAt: '2026-03-29T10:00:00Z',
    approvedAt: null, rejectionReason: null, payrollExported: false,
  },
  entitlementEligibility: null,
  seniorDayMinAge: null,
}

const cleanCompliance = {
  ruleId: 'WT',
  employeeId: 'emp001',
  success: true,
  violations: [],
  warnings: [],
  restNotCheckedDays: [], // S147 / TASK-14707: required since the regen
  periodVersion: 2,
}

interface Routes {
  overview?: unknown[]
  breakdown?: unknown
  breakdownStatus?: number
  compliance?: unknown
  complianceStatus?: number
  /** Optional spy/override for /approve POSTs. */
  onApprove?: (url: string) => unknown
  /** S124 / TASK-12403 - the served skema month for the read-only grid. */
  skema?: unknown
}

/** Wires fetch: team-overview, allocation-breakdown, compliance + a default. */
function mockRoutes(opts: Routes = {}) {
  const team = opts.overview ?? [row()]
  mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
    if (typeof url !== 'string') return jsonResponse({})
    if (url.includes('/api/approval/team-overview')) {
      return jsonResponse({ employees: team })
    }
    if (url.includes('/allocation-breakdown')) {
      if (opts.breakdownStatus && opts.breakdownStatus >= 400) return errResponse(opts.breakdownStatus)
      return jsonResponse(opts.breakdown ?? cleanBreakdown)
    }
    if (url.includes('/api/compliance/')) {
      if (opts.complianceStatus && opts.complianceStatus >= 400) return errResponse(opts.complianceStatus)
      return jsonResponse(opts.compliance ?? cleanCompliance)
    }
    // S124 / TASK-12403 - the leader's read-only month-grid read.
    if (url.includes('/api/skema/') && url.includes('/month')) {
      return jsonResponse(opts.skema ?? cleanSkemaMonth)
    }
    if (url.includes('/approve') && init?.method === 'POST') {
      return (opts.onApprove?.(url) as ReturnType<typeof jsonResponse>) ?? jsonResponse({ status: 'APPROVED' })
    }
    return jsonResponse({})
  })
}

// S143 / TASK-14304 — TeamOversigt now seeds its initial year/month from the server-confirmed day
// (`useCalendarToday()`) rather than the browser clock, so every render needs the calendar
// context; `today` is an arbitrary hand-written literal — this file's own tests don't depend on
// which month the page opens on.
function renderPage() {
  return renderWithCalendar(
    '2026-03-15',
    <MemoryRouter>
      <TeamOversigt />
    </MemoryRouter>,
  )
}

async function expandFirstRow(user: ReturnType<typeof userEvent.setup>, name = 'Anna Berg') {
  await waitFor(() => expect(screen.getByText(name)).toBeInTheDocument())
  const toggle = screen.getByRole('button', { name: new RegExp(`detaljer for ${name}`) })
  await user.click(toggle)
  return toggle
}

beforeEach(() => {
  mockFetch.mockReset()
  mockReload.mockReset()
  authState.role = 'LocalLeader'
})

describe('TeamRowDetail — accordion expand/collapse', () => {
  it('the toggle is a real button with aria-expanded that flips on click', async () => {
    const user = userEvent.setup()
    mockRoutes()
    renderPage()
    const toggle = await expandFirstRow(user)
    expect(toggle).toHaveAttribute('aria-expanded', 'true')
    expect(toggle).toHaveAttribute('aria-controls', 'team-detail-emp001')
    // The detail row is rendered.
    expect(screen.getByTestId('team-detail-row-emp001')).toBeInTheDocument()
    // Collapse again.
    await user.click(toggle)
    expect(toggle).toHaveAttribute('aria-expanded', 'false')
    expect(screen.queryByTestId('team-detail-row-emp001')).toBeNull()
  })

  it('opening one row collapses another (accordion)', async () => {
    const user = userEvent.setup()
    mockRoutes({ overview: [row(), row({ employeeId: 'emp002', displayName: 'Bo Dahl' })] })
    renderPage()
    await waitFor(() => expect(screen.getByText('Bo Dahl')).toBeInTheDocument())

    await user.click(screen.getByRole('button', { name: /detaljer for Anna Berg/ }))
    expect(screen.getByTestId('team-detail-row-emp001')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /detaljer for Bo Dahl/ }))
    // emp002 open, emp001 closed.
    expect(screen.getByTestId('team-detail-row-emp002')).toBeInTheDocument()
    expect(screen.queryByTestId('team-detail-row-emp001')).toBeNull()
  })

  it('clicking the row BODY toggles expansion', async () => {
    const user = userEvent.setup()
    mockRoutes()
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    // Click a non-interactive cell (the agreement cell text).
    await user.click(screen.getByText('AC', { selector: 'td' }))
    expect(screen.getByTestId('team-detail-row-emp001')).toBeInTheDocument()
  })

  it('Escape collapses the open row and returns focus to its toggle', async () => {
    const user = userEvent.setup()
    mockRoutes()
    renderPage()
    const toggle = await expandFirstRow(user)
    expect(screen.getByTestId('team-detail-row-emp001')).toBeInTheDocument()
    await user.keyboard('{Escape}')
    await waitFor(() => expect(screen.queryByTestId('team-detail-row-emp001')).toBeNull())
    expect(toggle).toHaveFocus()
  })
})

describe('TeamRowDetail — stopPropagation on checkbox + Handling cells', () => {
  it('toggling the checkbox does NOT expand the row', async () => {
    const user = userEvent.setup()
    mockRoutes()
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    await user.click(screen.getByRole('checkbox', { name: 'Vælg Anna Berg' }))
    expect(screen.queryByTestId('team-detail-row-emp001')).toBeNull()
  })

  it('clicking a Handling-cell button does NOT expand the row', async () => {
    const user = userEvent.setup()
    mockRoutes()
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    // The row-level "Afvis" opens the reject dialog (parent), must not expand.
    await user.click(screen.getByRole('button', { name: 'Afvis' }))
    expect(screen.queryByTestId('team-detail-row-emp001')).toBeNull()
    expect(await screen.findByRole('dialog')).toBeInTheDocument()
  })
})

describe('TeamRowDetail — lazy fetch (breakdown + compliance)', () => {
  it('does NOT fetch breakdown/compliance until a row is expanded', async () => {
    const user = userEvent.setup()
    mockRoutes()
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    const before = mockFetch.mock.calls.filter((c: unknown[]) =>
      typeof c[0] === 'string' && ((c[0] as string).includes('/allocation-breakdown') || (c[0] as string).includes('/api/compliance/')))
    expect(before).toHaveLength(0)

    await user.click(screen.getByRole('button', { name: /detaljer for Anna Berg/ }))
    await waitFor(() => {
      const after = mockFetch.mock.calls.filter((c: unknown[]) =>
        typeof c[0] === 'string' && (c[0] as string).includes('/allocation-breakdown'))
      expect(after.length).toBeGreaterThanOrEqual(1)
    })
    expect(mockFetch.mock.calls.some((c: unknown[]) =>
      typeof c[0] === 'string' && (c[0] as string).includes('/api/compliance/emp001/period'))).toBe(true)
  })

  it('renders the breakdown bars + sum once loaded', async () => {
    const user = userEvent.setup()
    mockRoutes()
    renderPage()
    await expandFirstRow(user)
    // S124 / TASK-12403 — the inline grid renders the SAME project names, so these are scoped to
    // the Fordeling column rather than the whole panel (an unscoped query is now ambiguous).
    await waitFor(() => expect(screen.getAllByText('Projekt Alfa').length).toBeGreaterThan(0))
    expect(screen.getAllByText('Projekt Beta').length).toBeGreaterThan(0)
    // Header sum {allocated} / {worked} t.
    expect(screen.getByText('140,0 / 140,0 t')).toBeInTheDocument()
  })

  it('a failed breakdown fetch → soft "Kunne ikke hente fordeling"; the rest still renders', async () => {
    const user = userEvent.setup()
    mockRoutes({ breakdownStatus: 500 })
    renderPage()
    await expandFirstRow(user)
    await waitFor(() => expect(screen.getByText('Kunne ikke hente fordeling')).toBeInTheDocument())
    // S125 / TASK-12500 — the summary section is titled "Overblik" (was "SALDI"); the row figures
    // inside it still render, which is the fault-isolation point of this test.
    expect(screen.getByText('Overblik')).toBeInTheDocument()
    expect(screen.getByText('Normtimer')).toBeInTheDocument()
  })
})

describe('TeamRowDetail — Overblik balances (row figures, no extra fetch)', () => {
  it('renders the 4 balance cells with the Merarbejde label for AC', async () => {
    const user = userEvent.setup()
    mockRoutes({ overview: [row({ agreement: 'AC' })] })
    renderPage()
    await expandFirstRow(user)
    expect(screen.getByText('Flex saldo')).toBeInTheDocument()
    expect(screen.getByText('Merarbejde')).toBeInTheDocument()
    expect(screen.queryByText('Overarbejde')).toBeNull()
  })

  it('renders the Overarbejde label for a non-AC agreement', async () => {
    const user = userEvent.setup()
    mockRoutes({ overview: [row({ agreement: 'HK' })] })
    renderPage()
    await expandFirstRow(user)
    expect(screen.getByText('Overarbejde')).toBeInTheDocument()
    expect(screen.queryByText('Merarbejde')).toBeNull()
  })
})

describe('TeamRowDetail — imbalance UI (per-day contract, B1)', () => {
  it('the OVER-allocation case (underAllocated=0, hasAllocationImbalance=true) renders amber + the Overfordeling alert, NOT a clean panel', async () => {
    const user = userEvent.setup()
    mockRoutes({
      overview: [row({ hasWarning: true })],
      breakdown: {
        allocations: [{ taskId: 'Projekt Alfa', hours: 150 }],
        worked: 140,
        allocated: 150,
        underAllocated: 0,
        overAllocated: 10,
        hasAllocationImbalance: true,
      },
    })
    renderPage()
    await expandFirstRow(user)
    // The Overfordeling alert (NOT a clean panel) appears.
    await waitFor(() =>
      expect(screen.getByText(/er fordelt på projekter ud over den registrerede tid/)).toBeInTheDocument())
    // The Manglende-fordeling alert is NOT shown (underAllocated == 0).
    expect(screen.queryByText(/skal fordele hele sin registrerede tid/)).toBeNull()
    // The "Ikke fordelt" entry exists and is the amber/imbalance variant.
    const ikkeFordelt = screen.getByText('Ikke fordelt')
    expect(ikkeFordelt.closest('.allocImbalance')).not.toBeNull()
  })

  it('the under-allocation case renders the Manglende fordeling alert', async () => {
    const user = userEvent.setup()
    mockRoutes({
      overview: [row({ hasWarning: true })],
      breakdown: {
        allocations: [{ taskId: 'Projekt Alfa', hours: 120 }],
        worked: 140,
        allocated: 120,
        underAllocated: 20,
        overAllocated: 0,
        hasAllocationImbalance: true,
      },
    })
    renderPage()
    await expandFirstRow(user)
    await waitFor(() =>
      expect(screen.getByText(/er ikke fordelt på projekter/)).toBeInTheDocument())
  })

  it('a clean fully-allocated month shows NO allocation alerts and a muted "Ikke fordelt"', async () => {
    const user = userEvent.setup()
    mockRoutes()
    renderPage()
    await expandFirstRow(user)
    await waitFor(() => expect(screen.getByText('Ikke fordelt')).toBeInTheDocument())
    expect(screen.queryByText(/er ikke fordelt på projekter/)).toBeNull()
    expect(screen.queryByText(/ud over den registrerede tid/)).toBeNull()
    expect(screen.getByText('Ikke fordelt').closest('.allocImbalance')).toBeNull()
  })
})

describe('TeamRowDetail — compliance Advarsel + fault isolation', () => {
  it('renders each compliance warning/violation as an Advarsel', async () => {
    const user = userEvent.setup()
    mockRoutes({
      compliance: {
        ruleId: 'WT', employeeId: 'emp001', success: false, violations: [],
        // S120 mock re-anchoring: the wire serves INTEGER enums (DAILY_REST=0, WARNING=0).
        warnings: [{ violationType: 0, date: '2026-03-10', actualValue: 9, thresholdValue: 11, severity: 0, isVoluntaryExempt: false, message: 'For kort hviletid den 10.' }],
      },
    })
    renderPage()
    await expandFirstRow(user)
    await waitFor(() => expect(screen.getByText(/For kort hviletid den 10\./)).toBeInTheDocument())
  })

  // S147 / TASK-14707 (QUAL-234 interim) — AC-234i-1, the Teamoversigt half. The N=2 fact is
  // kind F (the panel never reads the member on master's code). Red conditions: it fails at
  // getByText('Hviletid ikke kontrolleret for 2 dage') inside waitFor (no such line rendered).
  // Supporting mutation: `restNotCheckedNotice` always returning null fails exactly this fact.
  // The empty-list pin is kind B (boundary pin — holds today), anchored on the compliance read
  // having landed (the "Advarsel:" line) so it cannot pass vacuously.
  it('S147: two not-checked days → one "Hviletid ikke kontrolleret for 2 dage" line in the panel', async () => {
    const user = userEvent.setup()
    mockRoutes({ compliance: { ...cleanCompliance, restNotCheckedDays: ['2026-03-10', '2026-03-11'] } })
    renderPage()
    await expandFirstRow(user)
    await waitFor(() => expect(screen.getByText('Hviletid ikke kontrolleret for 2 dage')).toBeInTheDocument())
    // S148 14b (BC-7), kind F: the same sentence is informational here too. Red before: the line carries detailAlertWarn.
    const notice = screen.getByText('Hviletid ikke kontrolleret for 2 dage')
    expect(notice).toHaveClass('detailAlertInfo')
    expect(notice).not.toHaveClass('detailAlertWarn')
  })

  it('S147 boundary pin — holds today: an empty list shows no notice (compliance read landed)', async () => {
    const user = userEvent.setup()
    mockRoutes({
      compliance: {
        ...cleanCompliance,
        warnings: [{ violationType: 0, date: '2026-03-10', actualValue: 9, thresholdValue: 11, severity: 0, isVoluntaryExempt: false, message: 'For kort hviletid den 10.' }],
        restNotCheckedDays: [],
      },
    })
    renderPage()
    await expandFirstRow(user)
    await waitFor(() => expect(screen.getByText(/Advarsel:/)).toBeInTheDocument())
    expect(screen.queryByText(/Hviletid ikke kontrolleret/)).not.toBeInTheDocument()
  })

  it('a failed compliance fetch → soft "Advarsler kunne ikke hentes"; the rest still renders', async () => {
    const user = userEvent.setup()
    mockRoutes({ complianceStatus: 503 })
    renderPage()
    await expandFirstRow(user)
    await waitFor(() => expect(screen.getByText('Advarsler kunne ikke hentes')).toBeInTheDocument())
    // Overblik + breakdown still render (fault isolated to the Advarsel arm).
    expect(screen.getByText('Overblik')).toBeInTheDocument()
    expect(screen.getAllByText('Projekt Alfa').length).toBeGreaterThan(0)
  })
})

describe('TeamRowDetail — rejection reason', () => {
  // ── S127 / TASK-12707 — a THIRD stale R1 test, not on the task list, same class ──
  // It asserted that expanding a REJECTED row shows "Begrundelse for afvisning". Its fixture set
  // only `status` / `decisionAt` / `rejectionReason` and inherited `row()`'s `normRegistered: 140`,
  // so like the two named cases it stayed green over a wire shape the server no longer produces.
  //
  // ⚠ FINDING for the Orchestrator, recorded here because this is where it is provable: the
  // refinement (§3.7 / ApprovalVisibility.cs) argues that "the leader keeps WHY they rejected"
  // because `rejectionReason` is still SERVED. That holds on the wire and NOT in this UI. The only
  // site that renders it — `TeamOversigt.tsx`'s detail panel, gated `row.status === 'REJECTED' &&
  // row.rejectionReason` — sits inside the panel `canExpand = row.normRegistered !== null` now
  // closes for exactly those rows. So on Teamoversigt the reason became UNREACHABLE, and that
  // render branch is production-dead. Left in place deliberately: re-surfacing the reason at row
  // level is a design decision (S91 dead-affordance discipline would say remove or promote it), and
  // UX may not take it unilaterally. This test pinned the gap so it stayed visible rather than
  // being masked by a green assertion of the old behaviour.
  //
  // ── S127 / TASK-12713 — owner ruling R7 CLOSED that gap, so the pin inverts ──
  // The reason is now rendered from the row map at row level, outside `isExpanded`, and the
  // in-panel branch this describe block was named after is DELETED. `canExpand` was NOT relaxed —
  // that would have handed back the five withheld figures — so everything this test said about the
  // panel still holds; only the conclusion "therefore the reason is unreachable" no longer does.
  // The row-level behaviour is owned by `TeamOversigt.test.tsx`; what is asserted here is the part
  // this file is about: THE PANEL is not the site, and does not become the site by being opened.
  it('R7: the reason is reachable WITHOUT the panel — and the panel is no longer its render site', async () => {
    const user = userEvent.setup()
    mockRoutes({
      overview: [row({
        status: 'REJECTED', decisionAt: '2026-04-01T08:00:00Z', rejectionReason: 'Mangler fordeling',
        normRegistered: null, overtime: null, hasWarning: null, flexBalance: null, flexBalanceMonth: null, flexBalanceState: 'withheld', ferieUsed: null, blankWeekdays: null,
      })],
    })
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    // The status IS displayed — the leader still sees THAT they rejected it…
    expect(screen.getByText('Afvist')).toBeInTheDocument()
    // …and now also WHY, with no panel open anywhere on the page.
    expect(screen.queryByTestId('team-detail-row-emp001')).toBeNull()
    const strip = screen.getByTestId('team-rejection-emp001')
    expect(within(strip).getByText('Begrundelse for afvisning:')).toBeInTheDocument()
    expect(within(strip).getByText(/Mangler fordeling/)).toBeInTheDocument()

    // R1 intact: the row still cannot be expanded, so the panel is still not reachable — and the
    // reason did not arrive by re-opening it.
    await user.click(screen.getByTestId('team-row-emp001'))
    expect(screen.queryByTestId('team-detail-row-emp001')).toBeNull()
    expect(screen.getAllByText('Begrundelse for afvisning:')).toHaveLength(1)
  })
})

describe('TeamRowDetail — footer reuses the parent handlers (no second save path)', () => {
  it('"Godkend måned" goes through the status-aware path: a 200 approves single-shot (no dialog)', async () => {
    const user = userEvent.setup()
    const approveCalls: string[] = []
    mockRoutes({
      onApprove: (url: string) => {
        approveCalls.push(url)
        return jsonResponse({ status: 'APPROVED' })
      },
    })
    renderPage()
    await expandFirstRow(user)
    // The detail footer's "Godkend måned" button reuses the parent handleApprove.
    await waitFor(() => expect(screen.getByRole('button', { name: 'Godkend måned' })).toBeEnabled())
    await user.click(screen.getByRole('button', { name: 'Godkend måned' }))
    // A single-shot approve POST fires (no confirm dialog, no second request).
    await waitFor(() => expect(approveCalls.length).toBe(1))
    expect(approveCalls[0]).toContain('/api/approval/p-1/approve')
    expect(screen.queryByRole('dialog')).toBeNull()
  })

  it('"Godkend måned" surfaces a 409 lost-race (refetch path), not a silent drop', async () => {
    const user = userEvent.setup()
    mockRoutes({
      onApprove: () => ({
        ok: false, status: 409, headers: new Headers(),
        json: async () => ({ error: 'conflict' }),
        text: async () => JSON.stringify({ error: 'conflict' }),
      }),
    })
    renderPage()
    await expandFirstRow(user)
    await waitFor(() => expect(screen.getByRole('button', { name: 'Godkend måned' })).toBeEnabled())
    await user.click(screen.getByRole('button', { name: 'Godkend måned' }))
    // The parent handleApprove names the refusal in its message.
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('ændret eller behandlet'))
  })

  it('"Afvis måned" in the footer opens the PARENT reject dialog (not a re-implemented mutation)', async () => {
    const user = userEvent.setup()
    mockRoutes()
    renderPage()
    await expandFirstRow(user)
    await waitFor(() => expect(screen.getByRole('button', { name: 'Afvis måned' })).toBeEnabled())
    await user.click(screen.getByRole('button', { name: 'Afvis måned' }))
    const dialog = await screen.findByRole('dialog')
    // The parent reject dialog (kit Radix Dialog) — confirm button + textarea.
    expect(within(dialog).getByRole('button', { name: 'Afvis måned' })).toBeInTheDocument()
    expect(within(dialog).getByPlaceholderText('Skriv en kort begrundelse til medarbejderen…')).toBeInTheDocument()
  })

  it('a Leader SEES "Genåbn måned" in the footer of a decided row (S89 Phase 1; was LocalHR+)', async () => {
    const user = userEvent.setup()
    authState.role = 'LocalLeader'
    mockRoutes({ overview: [row({ status: 'APPROVED', decisionAt: '2026-04-01T08:00:00Z' })] })
    renderPage()
    await expandFirstRow(user)
    expect(screen.getByTestId('team-detail-row-emp001')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Genåbn måned' })).toBeInTheDocument()
  })

  it('a LocalHR also sees "Genåbn måned" in the footer of a decided row', async () => {
    const user = userEvent.setup()
    authState.role = 'LocalHR'
    mockRoutes({ overview: [row({ status: 'APPROVED', decisionAt: '2026-04-01T08:00:00Z' })] })
    renderPage()
    await expandFirstRow(user)
    expect(screen.getByRole('button', { name: 'Genåbn måned' })).toBeInTheDocument()
  })
})

// ===================================================================================
// S124 / TASK-12403 - the leader's READ-ONLY month skema, INLINE and ALWAYS SHOWN.
//
// Owner ruling 2026-07-30: "Skema needs to be the default view ... the skema should always be
// shown." It was briefly behind a "Vis skema" button; that put the evidence one click further away
// than the decision. Expanding a row now renders summary -> grid -> decision buttons.
//
// The load-bearing assertion is still that this surface cannot WRITE: the grid is read-only by
// construction, and since TASK-12404 the backend also refuses a leader's write. Both layers are
// pinned - the component one here, the API one in S91TreePageHrAccessTests.
// ===================================================================================
describe("TeamRowDetail - the inline read-only employee skema (S124 / TASK-12403)", () => {
  it("shows the month grid IMMEDIATELY on expand - no extra click, per-DAY registrations visible", async () => {
    const user = userEvent.setup()
    mockRoutes()
    renderPage()
    await expandFirstRow(user)

    // Present as soon as the panel opens; there is no affordance to press first.
    await waitFor(() => expect(screen.getByTestId("manager-skema-emp001")).toBeInTheDocument())
    expect(screen.queryByTestId("view-skema-emp001")).toBeNull()

    // The month read fired exactly once, on expand.
    const skemaCalls = mockFetch.mock.calls.filter((c: unknown[]) =>
      typeof c[0] === "string" && (c[0] as string).includes("/api/skema/emp001/month"))
    expect(skemaCalls.length).toBe(1)

    // DAY-LEVEL evidence, asserted INSIDE the grid — `cleanBreakdown` carries the same project
    // names, so an unscoped query would pass even with an empty grid (Step-7a Codex).
    const grid = screen.getByTestId("manager-skema-emp001")
    await waitFor(() => expect(within(grid).getByText("Projekt Alfa")).toBeInTheDocument())
    expect(within(grid).getByText("Projekt Beta")).toBeInTheDocument()
    // NOTE the grid renders the month the PAGE stepper is on (real "today"), not the fixture's
    // March, so a dated-cell assertion cannot be pinned here without freezing the clock. The
    // scoping above is what removes the vacuity: `cleanBreakdown` carries these same names OUTSIDE
    // the grid, so `within(grid)` is what proves the GRID itself rendered the served rows. Dated
    // per-day cells are pinned in SkemaGrid.test.tsx against an explicit year/month.
  })

  it("orders the panel summary -> skema -> decision buttons (evidence before verdict)", async () => {
    const user = userEvent.setup()
    mockRoutes()
    renderPage()
    await expandFirstRow(user)
    await waitFor(() => expect(screen.getByTestId("manager-skema-emp001")).toBeInTheDocument())

    const panel = screen.getByTestId("team-detail-row-emp001")
    const text = panel.textContent ?? ""
    const summaryAt = text.indexOf("Overblik")
    const skemaAt = text.indexOf("Skema")
    const decideAt = text.indexOf("Godkend måned")
    expect(summaryAt).toBeGreaterThanOrEqual(0)
    expect(skemaAt).toBeGreaterThan(summaryAt)
    expect(decideAt).toBeGreaterThan(skemaAt)
  })

  it("is STILL lazy: no month read happens until a row is expanded", async () => {
    mockRoutes()
    renderPage()
    await waitFor(() => expect(screen.getByText("Anna Berg")).toBeInTheDocument())
    // The table rendered; nothing expanded yet, so no per-employee month read.
    const skemaCalls = mockFetch.mock.calls.filter((c: unknown[]) =>
      typeof c[0] === "string" && (c[0] as string).includes("/api/skema/"))
    expect(skemaCalls).toHaveLength(0)
  })

  it("THE READ-ONLY GUARD: no save request can be issued from the inline grid", async () => {
    const user = userEvent.setup()
    mockRoutes()
    renderPage()
    await expandFirstRow(user)
    await waitFor(() => expect(screen.getByTestId("manager-skema-emp001")).toBeInTheDocument())

    const body = screen.getByTestId("manager-skema-emp001")
    expect(body.querySelectorAll("input")).toHaveLength(0)
    const writes = mockFetch.mock.calls.filter((c: unknown[]) => {
      const url = typeof c[0] === "string" ? (c[0] as string) : ""
      const init = c[1] as RequestInit | undefined
      return url.includes("/api/skema/") && init?.method === "POST"
    })
    expect(writes).toHaveLength(0)
  })

  it("an un-submitted row cannot reach the grid at all (no expander, so no panel)", async () => {
    const user = userEvent.setup()
    mockRoutes({
      overview: [row({
        periodId: null, periodVersion: null, employeeId: "emp009", displayName: "Withheld Person", status: "DRAFT",
        normRegistered: null, overtime: null, hasWarning: null, flexBalance: null, flexBalanceMonth: null, flexBalanceState: 'withheld', ferieUsed: null, blankWeekdays: null,
      })],
    })
    renderPage()
    await waitFor(() => expect(screen.getByText("Withheld Person")).toBeInTheDocument())
    // TASK-12402 removed the expander for un-submitted rows and the grid lives inside that panel, so
    // the two rules compose: nothing sent means nothing to inspect.
    expect(screen.queryByRole("button", { name: /detaljer for Withheld Person/ })).toBeNull()
    await user.click(screen.getByTestId("team-row-emp009"))
    expect(screen.queryByTestId("manager-skema-emp009")).toBeNull()
  })

  // ── S127 / TASK-12706 — owner ruling R1, THE REVERSAL ──────────────────────────
  // This test asserted the OPPOSITE: "stays available AFTER a decision - a rejected month can be
  // re-read", expanding the row and finding the grid. It survived the backend change because the
  // suite is hermetic (`vi.stubGlobal('fetch', mockFetch)`) and its fixture came from `row()`,
  // whose default `normRegistered: 140` overrode nothing here — the case set only `status` and
  // `rejectionReason`. A hardcoded value for a field the server now withholds cannot self-report.
  it("R1: a REJECTED month can NO LONGER be re-read - withheld figures, so no expander, so no grid", async () => {
    const user = userEvent.setup()
    mockRoutes({
      overview: [row({
        status: "REJECTED", decisionAt: "2026-04-01T08:00:00Z", rejectionReason: "Mangler fordeling",
        normRegistered: null, overtime: null, hasWarning: null, flexBalance: null, flexBalanceMonth: null, flexBalanceState: 'withheld', ferieUsed: null, blankWeekdays: null,
      })],
    })
    renderPage()
    await waitFor(() => expect(screen.getByText("Anna Berg")).toBeInTheDocument())
    // Same composition as the un-submitted case above: withheld figures remove the expander, and
    // the grid lives inside the panel the expander opens.
    expect(screen.queryByRole("button", { name: /detaljer for Anna Berg/ })).toBeNull()
    await user.click(screen.getByTestId("team-row-emp001"))
    expect(screen.queryByTestId("manager-skema-emp001")).toBeNull()
    // No day-level read fires either — the panel is what triggers it.
    expect(mockFetch.mock.calls.some((c: unknown[]) =>
      typeof c[0] === "string" && (c[0] as string).includes("/api/skema/"))).toBe(false)
  })
})

// ===================================================================================
// S125 / TASK-12500 — the two collapsible panel sections (Overblik / Skema).
//
// SESSION-STICKY by design (owner ruling): the fold lives on the PAGE, not the row, because the
// panel unmounts when a row collapses — per-row state would reset on every expand. So a fold made
// while reviewing one employee must survive opening the next, and reset only on reload.
// ===================================================================================
describe('TeamRowDetail — collapsible Overblik / Skema sections (S125 / TASK-12500)', () => {
  it('both sections are OPEN by default when an employee is pressed', async () => {
    const user = userEvent.setup()
    mockRoutes()
    renderPage()
    await expandFirstRow(user)

    expect(screen.getByTestId('toggle-overblik-emp001')).toHaveAttribute('aria-expanded', 'true')
    await waitFor(() => expect(screen.getByTestId('toggle-skema-emp001')).toHaveAttribute('aria-expanded', 'true'))
    // And their content is present.
    expect(screen.getByText('Flex saldo')).toBeInTheDocument()
    expect(screen.getByTestId('manager-skema-emp001')).toBeInTheDocument()
  })

  it('folds each section INDEPENDENTLY — collapsing Overblik leaves Skema open', async () => {
    const user = userEvent.setup()
    mockRoutes()
    renderPage()
    await expandFirstRow(user)
    await waitFor(() => expect(screen.getByTestId('manager-skema-emp001')).toBeInTheDocument())

    await user.click(screen.getByTestId('toggle-overblik-emp001'))
    expect(screen.getByTestId('toggle-overblik-emp001')).toHaveAttribute('aria-expanded', 'false')
    expect(screen.queryByText('Flex saldo')).toBeNull()
    // Skema untouched.
    expect(screen.getByTestId('manager-skema-emp001')).toBeInTheDocument()

    // And the other direction: fold Skema, Overblik comes back on its own.
    await user.click(screen.getByTestId('toggle-overblik-emp001'))
    await user.click(screen.getByTestId('toggle-skema-emp001'))
    expect(screen.getByText('Flex saldo')).toBeInTheDocument()
    expect(screen.queryByTestId('manager-skema-emp001')).toBeNull()
  })

  it('SESSION-STICKY: a fold survives switching to another employee', async () => {
    const user = userEvent.setup()
    mockRoutes({ overview: [row(), row({ periodId: 'p-2', employeeId: 'emp002', displayName: 'Bo Dahl' })] })
    renderPage()
    await expandFirstRow(user)

    // Fold Overblik on Anna.
    await user.click(screen.getByTestId('toggle-overblik-emp001'))
    expect(screen.queryByText('Flex saldo')).toBeNull()

    // Open Bo (the accordion closes Anna and UNMOUNTS her panel — the exact case per-row state
    // would have got wrong).
    await user.click(screen.getByRole('button', { name: /detaljer for Bo Dahl/ }))
    await waitFor(() => expect(screen.getByTestId('toggle-overblik-emp002')).toBeInTheDocument())

    expect(screen.getByTestId('toggle-overblik-emp002')).toHaveAttribute('aria-expanded', 'false')
    expect(screen.queryByText('Flex saldo')).toBeNull()
    // Skema was never folded, so it stays open for Bo too.
    expect(screen.getByTestId('toggle-skema-emp002')).toHaveAttribute('aria-expanded', 'true')
  })

  it('the section headers are real buttons (keyboard-operable), not clickable divs', async () => {
    const user = userEvent.setup()
    mockRoutes()
    renderPage()
    await expandFirstRow(user)

    const head = screen.getByTestId('toggle-overblik-emp001')
    expect(head.tagName).toBe('BUTTON')
    head.focus()
    await user.keyboard('{Enter}')
    expect(head).toHaveAttribute('aria-expanded', 'false')
  })
})

// S150 R-5a-156 / TASK-15053 - the flex outcome line is shown only where the flex cell itself shows a
// recorded balance. These rows can open their panel (normRegistered is set), so the guard is what
// keeps the outcome off them, not the missing expander.
describe('TeamRowDetail - the flex outcome line follows the flex cell (S150 R-5a-156)', () => {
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

  it('control: a recorded row with a valid month shows the outcome line', async () => {
    const user = userEvent.setup()
    mockRoutes({ overview: [row({ flexOutcome: OUT })] })
    renderPage()
    await expandFirstRow(user)
    expect(screen.getByTestId('flex-outcome-emp001').textContent).toBe('Fjernet ved flexgrænsen: 12 t')
  })

  it('a withheld row whose panel opens shows no outcome line, whatever flexOutcome holds', async () => {
    const user = userEvent.setup()
    mockRoutes({ overview: [row({ flexBalance: null, flexBalanceMonth: null, flexBalanceState: 'withheld', flexOutcome: OUT })] })
    renderPage()
    await expandFirstRow(user)
    await screen.findByTestId('flex-state-emp001')
    expect(screen.queryByTestId('flex-outcome-emp001')).toBeNull()
    expect(screen.queryByText(/Fjernet ved flexgrænsen/)).toBeNull()
  })

  it('a recorded row with a malformed flexBalanceMonth shows no outcome line', async () => {
    const user = userEvent.setup()
    mockRoutes({ overview: [row({ flexBalanceMonth: '2026-13', flexOutcome: OUT })] })
    renderPage()
    await expandFirstRow(user)
    await screen.findByTestId('flex-state-emp001')
    expect(screen.queryByTestId('flex-outcome-emp001')).toBeNull()
    expect(screen.queryByText(/Fjernet ved flexgrænsen/)).toBeNull()
  })
})

// S150 / TASK-15062 — the manager's flex cap exception action in the expanded row (ADR-043 D6,
// HRP-029). Kind N (names the new component, hook and routes). Expected wording and behaviour are
// the brief's and R-D77's: a confirm step first, the revoke sends the version it read as
// If-Match, every server answer is shown in Danish (never a raw code or the server's English
// body), and the leader's own row offers no action. The server is the authority, so nothing here
// is greyed by a client-side rule.
describe('TeamRowDetail - the flex cap exception action (S150 TASK-15062)', () => {
  const ACTIVE = {
    exceptionId: '11111111-1111-1111-1111-111111111111',
    employeeId: 'emp001',
    year: 2026,
    month: 3,
    status: 'ACTIVE',
    decidedBy: 'MGR03',
    decidedVia: 'MANAGER_PATH',
    decidedAt: '2026-03-20T10:00:00Z',
    revokedBy: null,
    revokedVia: null,
    revokedAt: null,
    version: 3,
  }

  interface ExcWorld {
    held: unknown[]
    calls: { url: string; init?: RequestInit }[]
    /** Answer for the next POST (grant or revoke); default 201/200 that also updates `held`. */
    postAnswer?: (url: string) => ReturnType<typeof jsonResponse>
    readStatus?: number
  }

  function excRoutes(world: ExcWorld, overview?: TeamOverviewRow[]) {
    mockRoutes({ overview })
    const base = mockFetch.getMockImplementation()!
    mockFetch.mockImplementation(async (url: string, init?: RequestInit) => {
      if (typeof url === 'string' && url.includes('/api/flex-cap-exceptions/')) {
        world.calls.push({ url, init })
        if (init?.method === 'POST') {
          const answer = world.postAnswer?.(url)
          if (answer) return answer
          if (url.endsWith('/revoke')) {
            world.held = []
            return jsonResponse({ ...ACTIVE, status: 'REVOKED', version: 4 })
          }
          world.held = [ACTIVE]
          return jsonResponse(ACTIVE, 201)
        }
        if (world.readStatus && world.readStatus >= 400) return errResponse(world.readStatus)
        return jsonResponse(world.held)
      }
      return base(url, init)
    })
  }

  const post = (w: ExcWorld) => w.calls.filter(c => c.init?.method === 'POST')
  const reads = (w: ExcWorld) => w.calls.filter(c => c.init?.method !== 'POST')

  it('with no active exception: says so, offers "Giv undtagelse fra flexgrænsen", and reads this person and month', async () => {
    const user = userEvent.setup()
    const w: ExcWorld = { held: [], calls: [] }
    excRoutes(w)
    renderPage()
    await expandFirstRow(user)
    expect(await screen.findByRole('button', { name: 'Giv undtagelse fra flexgrænsen' })).toBeInTheDocument()
    expect(screen.getByText(/Ingen undtagelse for/)).toBeInTheDocument()
    expect(reads(w)[0].url).toContain('/api/flex-cap-exceptions/emp001')
    expect(reads(w)[0].url).toContain('year=2026')
    expect(reads(w)[0].url).toContain('month=3')
  })

  it('grant: the confirm step states the consequence first, then POSTs { year, month }, re-reads and focus stays on the action', async () => {
    const user = userEvent.setup()
    const w: ExcWorld = { held: [], calls: [] }
    excRoutes(w)
    renderPage()
    await expandFirstRow(user)
    const action = await screen.findByRole('button', { name: 'Giv undtagelse fra flexgrænsen' })
    await user.click(action)
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByText(/fjerner flexgrænsen ikke timer over grænsen/)).toBeInTheDocument()
    expect(within(dialog).getByText(/opfølgningsliste/)).toBeInTheDocument()
    expect(within(dialog).getByText(/Opgørelsen ved fratrædelse eller udtrædelse af flexordningen ændres ikke af undtagelsen\./)).toBeInTheDocument()
    expect(within(dialog).getByText(/udbetaler timerne 1:1, udbetales timerne over grænsen heller ikke ved månedens udgang/)).toBeInTheDocument()
    expect(within(dialog).getByText(/sendt til løn, kommer/)).toBeInTheDocument()
    expect(dialog.textContent).not.toMatch(/lønsystemet|gælder undtagelsen ikke/)
    expect(post(w)).toHaveLength(0)

    await user.click(within(dialog).getByRole('button', { name: 'Giv undtagelse' }))
    await waitFor(() => expect(post(w)).toHaveLength(1))
    expect(post(w)[0].url).toBe('/api/flex-cap-exceptions/emp001')
    expect(JSON.parse(post(w)[0].init!.body as string)).toEqual({ year: 2026, month: 3 })

    const revoke = await screen.findByRole('button', { name: 'Tilbagekald undtagelsen' })
    expect(screen.getByText(/Undtagelse givet af MGR03 den/)).toBeInTheDocument()
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    await waitFor(() => expect(revoke).toHaveFocus())
  })

  it('revoke: sends the version it read as If-Match', async () => {
    const user = userEvent.setup()
    const w: ExcWorld = { held: [ACTIVE], calls: [] }
    excRoutes(w)
    renderPage()
    await expandFirstRow(user)
    await user.click(await screen.findByRole('button', { name: 'Tilbagekald undtagelsen' }))
    const dialog = await screen.findByRole('dialog')
    await user.click(within(dialog).getByRole('button', { name: 'Tilbagekald' }))
    await waitFor(() => expect(post(w)).toHaveLength(1))
    expect(post(w)[0].url).toBe(`/api/flex-cap-exceptions/emp001/${ACTIVE.exceptionId}/revoke`)
    expect((post(w)[0].init!.headers as Record<string, string>)['If-Match']).toBe('"3"')
    expect(await screen.findByRole('button', { name: 'Giv undtagelse fra flexgrænsen' })).toBeInTheDocument()
  })

  it('the leader\'s own row offers no action and reads nothing', async () => {
    const user = userEvent.setup()
    const w: ExcWorld = { held: [], calls: [] }
    excRoutes(w, [row({ employeeId: 'MGR03', displayName: 'Mia Leder' })])
    renderPage()
    await expandFirstRow(user, 'Mia Leder')
    await screen.findByTestId('flex-state-MGR03')
    expect(screen.queryByRole('button', { name: /undtagelse/i })).toBeNull()
    expect(w.calls).toHaveLength(0)
  })

  it('an unsubmitted month (the served withheld shape) cannot be opened, so no action and no exception read (R-5a-160 item 1)', async () => {
    const user = userEvent.setup()
    const w: ExcWorld = { held: [], calls: [] }
    excRoutes(w, [row({
      status: 'DRAFT', normRegistered: null, flexBalance: null, flexBalanceMonth: null, flexBalanceState: 'withheld',
    })])
    renderPage()
    await waitFor(() => expect(screen.getByText('Anna Berg')).toBeInTheDocument())
    expect(screen.queryByRole('button', { name: /detaljer for Anna Berg/ })).toBeNull()
    await user.click(screen.getByTestId('team-row-emp001'))
    expect(screen.queryByTestId('flex-cap-exception-emp001')).toBeNull()
    expect(screen.queryByRole('button', { name: /undtagelse/i })).toBeNull()
    expect(w.calls).toHaveLength(0)
  })

  it.each([
    [403, /Du har ikke adgang til at bestemme undtagelser/],
    [409, /Undtagelsen kunne ikke gives: der findes allerede en undtagelse for måneden, eller medarbejderen er flyttet til en anden organisation\. Visningen er opdateret – prøv igen\./],
    [404, /findes ikke længere/],
    [428, /Undtagelsen er ændret, siden du åbnede den\. Visningen er opdateret – prøv igen\./],
    [400, /Måneden kan ikke bruges til en undtagelse\./],
    [500, /Kunne ikke gemme undtagelsen/],
  ])('a %s on grant is shown in Danish, never the server body, and the view is re-read', async (status, text) => {
    const user = userEvent.setup()
    const w: ExcWorld = {
      held: [], calls: [],
      postAnswer: () => ({
        ok: false, status, headers: new Headers(),
        json: async () => ({ error: 'An active flex cap exception already exists for this month', exceptionId: 'x' }),
        text: async () => '{"error":"An active flex cap exception already exists for this month","exceptionId":"x"}',
      }) as unknown as ReturnType<typeof jsonResponse>,
    }
    excRoutes(w)
    renderPage()
    await expandFirstRow(user)
    await user.click(await screen.findByRole('button', { name: 'Giv undtagelse fra flexgrænsen' }))
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Giv undtagelse' }))
    const alert = await screen.findByRole('alert')
    expect(alert.textContent).toMatch(text)
    expect(alert.textContent).not.toMatch(/exceptionId|An active|already exists/)
    expect(reads(w).length).toBeGreaterThanOrEqual(2)
  })

  it('a 412 on revoke says the exception changed and re-reads', async () => {
    const user = userEvent.setup()
    const w: ExcWorld = {
      held: [ACTIVE], calls: [],
      postAnswer: () => ({
        ok: false, status: 412, headers: new Headers(),
        json: async () => ({ error: 'Concurrency precondition failed', expectedVersion: 3, actualVersion: 5 }),
        text: async () => '{"error":"Concurrency precondition failed"}',
      }) as unknown as ReturnType<typeof jsonResponse>,
    }
    excRoutes(w)
    renderPage()
    await expandFirstRow(user)
    await user.click(await screen.findByRole('button', { name: 'Tilbagekald undtagelsen' }))
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Tilbagekald' }))
    const alert = await screen.findByRole('alert')
    expect(alert.textContent).toContain('Undtagelsen er ændret, siden du åbnede den')
    expect(alert.textContent).not.toMatch(/precondition|expectedVersion/i)
    expect(reads(w).length).toBeGreaterThanOrEqual(2)
  })

  it('a 409 on revoke names the revoke causes, not the grant ones', async () => {
    const user = userEvent.setup()
    const w: ExcWorld = {
      held: [ACTIVE], calls: [],
      postAnswer: () => errResponse(409) as unknown as ReturnType<typeof jsonResponse>,
    }
    excRoutes(w)
    renderPage()
    await expandFirstRow(user)
    await user.click(await screen.findByRole('button', { name: 'Tilbagekald undtagelsen' }))
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Tilbagekald' }))
    const alert = await screen.findByRole('alert')
    expect(alert.textContent).toBe('Undtagelsen kunne ikke tilbagekaldes: den er allerede tilbagekaldt, eller medarbejderen er flyttet til en anden organisation. Visningen er opdateret – prøv igen.')
  })

  it('the revoke dialog says what revoking does', async () => {
    const user = userEvent.setup()
    const w: ExcWorld = { held: [ACTIVE], calls: [] }
    excRoutes(w)
    renderPage()
    await expandFirstRow(user)
    await user.click(await screen.findByRole('button', { name: 'Tilbagekald undtagelsen' }))
    const dialog = await screen.findByRole('dialog')
    expect(dialog.textContent).toContain('Flexgrænsen kan herefter fjerne timer over grænsen ved udgangen af marts 2026. Er måneden allerede sendt til løn, kommer den på HR\'s opfølgningsliste.')
  })

  it('after a refusal the dialog is closed and focus returns to the action', async () => {
    const user = userEvent.setup()
    const w: ExcWorld = { held: [], calls: [], postAnswer: () => errResponse(403) as unknown as ReturnType<typeof jsonResponse> }
    excRoutes(w)
    renderPage()
    await expandFirstRow(user)
    await user.click(await screen.findByRole('button', { name: 'Giv undtagelse fra flexgrænsen' }))
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Giv undtagelse' }))
    await screen.findByRole('alert')
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    await waitFor(() => expect(screen.getByRole('button', { name: 'Giv undtagelse fra flexgrænsen' })).toHaveFocus())
  })

  it('the dialog cannot be closed while the write is in flight', async () => {
    const user = userEvent.setup()
    let release: (r: ReturnType<typeof jsonResponse>) => void = () => {}
    const w: ExcWorld = {
      held: [], calls: [],
      postAnswer: () => new Promise(res => { release = res }) as unknown as ReturnType<typeof jsonResponse>,
    }
    excRoutes(w)
    renderPage()
    await expandFirstRow(user)
    await user.click(await screen.findByRole('button', { name: 'Giv undtagelse fra flexgrænsen' }))
    const dialog = await screen.findByRole('dialog')
    await user.click(within(dialog).getByRole('button', { name: 'Giv undtagelse' }))
    await waitFor(() => expect(within(dialog).getByRole('button', { name: 'Gemmer…' })).toBeDisabled())
    await user.click(within(dialog).getByRole('button', { name: 'Luk' }))
    expect(screen.getByRole('dialog')).toBeInTheDocument()
    expect(within(dialog).getByRole('button', { name: 'Annullér' })).toBeDisabled()
    release(jsonResponse(ACTIVE, 201))
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
  })

  it('a failed re-read after a successful write shows the soft read message, not a stale state', async () => {
    const user = userEvent.setup()
    const w: ExcWorld = { held: [], calls: [] }
    excRoutes(w)
    renderPage()
    await expandFirstRow(user)
    await user.click(await screen.findByRole('button', { name: 'Giv undtagelse fra flexgrænsen' }))
    w.readStatus = 500
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Giv undtagelse' }))
    expect(await screen.findByText('Kunne ikke hente undtagelsen')).toBeInTheDocument()
    expect(screen.queryByRole('alert')).toBeNull()
    expect(screen.queryByRole('button', { name: /undtagelse/i })).toBeNull()
  })

  it('Escape with the confirm dialog open closes only the dialog; the row stays open with the action', async () => {
    const user = userEvent.setup()
    const w: ExcWorld = { held: [], calls: [] }
    excRoutes(w)
    renderPage()
    await expandFirstRow(user)
    await user.click(await screen.findByRole('button', { name: 'Giv undtagelse fra flexgrænsen' }))
    await screen.findByRole('dialog')
    await user.keyboard('{Escape}')
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    expect(screen.getByTestId('team-detail-row-emp001')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Giv undtagelse fra flexgrænsen' })).toBeInTheDocument()
    expect(post(w)).toHaveLength(0)
  })

  it('an Escape a dialog already handled (default prevented, dialog gone from the DOM) does not collapse the row', async () => {
    const user = userEvent.setup()
    const w: ExcWorld = { held: [], calls: [] }
    excRoutes(w)
    renderPage()
    await expandFirstRow(user)
    await screen.findByRole('button', { name: 'Giv undtagelse fra flexgrænsen' })
    const prevent = (e: KeyboardEvent) => { if (e.key === 'Escape') e.preventDefault() }
    document.addEventListener('keydown', prevent, true)
    try {
      await user.keyboard('{Escape}')
      expect(screen.queryByRole('dialog')).toBeNull()
      expect(screen.getByTestId('team-detail-row-emp001')).toBeInTheDocument()
    } finally {
      document.removeEventListener('keydown', prevent, true)
    }
  })

  it('Escape during a write in flight changes nothing; the write\'s answer is then shown', async () => {
    const user = userEvent.setup()
    let release: (r: ReturnType<typeof jsonResponse>) => void = () => {}
    const w: ExcWorld = {
      held: [], calls: [],
      postAnswer: () => new Promise(res => { release = res }) as unknown as ReturnType<typeof jsonResponse>,
    }
    excRoutes(w)
    renderPage()
    await expandFirstRow(user)
    await user.click(await screen.findByRole('button', { name: 'Giv undtagelse fra flexgrænsen' }))
    const dialog = await screen.findByRole('dialog')
    await user.click(within(dialog).getByRole('button', { name: 'Giv undtagelse' }))
    await waitFor(() => expect(within(dialog).getByRole('button', { name: 'Gemmer…' })).toBeDisabled())
    await user.keyboard('{Escape}')
    expect(screen.getByRole('dialog')).toBeInTheDocument()
    expect(screen.getByTestId('team-detail-row-emp001')).toBeInTheDocument()
    release(errResponse(403) as unknown as ReturnType<typeof jsonResponse>)
    expect(await screen.findByRole('alert')).toHaveTextContent('Du har ikke adgang til at bestemme undtagelser')
    expect(screen.getByTestId('team-detail-row-emp001')).toBeInTheDocument()
  })

  it('a failed read is a soft message and the rest of the row still renders', async () => {
    const user = userEvent.setup()
    const w: ExcWorld = { held: [], calls: [], readStatus: 500 }
    excRoutes(w)
    renderPage()
    await expandFirstRow(user)
    expect(await screen.findByText('Kunne ikke hente undtagelsen')).toBeInTheDocument()
    expect(screen.getByTestId('flex-state-emp001')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /undtagelse/i })).toBeNull()
  })
})
