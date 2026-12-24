// SPRINT-140 / TASK-14007 — the backdate worklist's first screen. Every pin
// below is named in the plan cell's acceptance criteria and each is written to
// FAIL if the behaviour it names regresses:
//  - a Global Admin sees the Recalculate instruction card, and rendering it
//    fires NO network call beyond the initial list GET (it is inert text, not
//    a button that reaches the Payroll host — the browser cannot anyway);
//  - an HR (non-Global-Admin) actor never sees that card;
//  - a stale-version Resolve (412) is reported and the list is refetched;
//  - a 428 (this client failing to send If-Match) is surfaced as the bug it
//    is, never silently retried (bonus pin — not explicitly named in the
//    acceptance criteria, but the spec is explicit this must never be
//    swallowed, so it is worth proving);
//  - OQ-7 (a), added post-acceptance by owner ruling (2026-09-09): the
//    "mark Recalculated" gate tracks the REMEDY, not a blanket role. An HR
//    (non-Global-Admin) actor CAN reach it on a SETTLED_YEAR row (its remedy,
//    the settlement reversal, is HROrAbove) and CANNOT on an EXPORTED_MONTH
//    row (its remedy, the payroll recalculate, is GlobalAdminOnly);
//  - the resolve's two 409s are told apart: the exact organisation-drift sentence
//    (SEC-062) versus already-resolved (S150 TASK-15075; the "recalculation blocked"
//    mechanism and its notice are gone, R-D91).
import { describe, it, expect, vi, beforeEach, beforeAll, afterAll } from 'vitest'
import { forceTestTimeZone, restoreTestTimeZone } from '../../../../lib/__tests__/testTimeZone'
import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import WorklistList from '../WorklistList'

const auth = vi.hoisted(() => ({ role: 'LocalHR' as string | null, employeeId: 'ADMIN01' }))
vi.mock('../../../../contexts/AuthContext', () => ({
  useAuth: () => ({ role: auth.role, user: { employeeId: auth.employeeId, role: auth.role } }),
}))

const toastSpy = vi.fn()
vi.mock('../../../../components/ui/Toast', () => ({
  useToast: () => ({ toast: toastSpy }),
}))

const mockFetch = vi.fn()
vi.stubGlobal('fetch', mockFetch)

const mockStorage: Record<string, string> = { statstid_token: 'test-token' }
vi.stubGlobal('localStorage', {
  getItem: (k: string) => mockStorage[k] ?? null,
  setItem: (k: string, v: string) => { mockStorage[k] = v },
  removeItem: (k: string) => { delete mockStorage[k] },
})
Object.defineProperty(window, 'location', { value: { reload: vi.fn() }, writable: true })

function jsonResponse(body: unknown, status = 200, headers: Record<string, string> = {}) {
  return {
    ok: status >= 200 && status < 300,
    status,
    headers: new Headers(headers),
    json: async () => body,
    text: async () => JSON.stringify(body),
  }
}

/** A full BackdateWorklistRow — EXPORTED_MONTH by default, open (unresolved). */
function exportedMonthRow(over: Partial<Record<string, unknown>> = {}) {
  return {
    worklistId: 'wl-1',
    employeeId: 'EMP001',
    kind: 'EXPORTED_MONTH',
    year: 2026,
    month: 3,
    exportId: 'exp-1',
    entitlementType: null,
    entitlementYear: null,
    triggers: [
      {
        kind: 'PROFILE_CHANGE',
        eventId: 'evt-1',
        effectiveFrom: '2026-03-05',
        appendedAt: '2026-03-06T08:00:00Z',
        actorId: 'HR01',
        baselineContentHash: 'abc123',
        baselineSettlementSequence: null,
        baselineSettlementState: null,
        recalculatedSince: false,
        reversedSince: null,
      },
    ],
    recalculatedSince: false,
    reversedSince: null,
    createdAt: '2026-03-06T08:00:01Z',
    createdBy: 'HR01',
    resolvedAt: null,
    resolvedBy: null,
    resolution: null,
    resolutionReason: null,
    version: 3,
    ...over,
  }
}

/** A full BackdateWorklistRow — SETTLED_YEAR, open (unresolved). */
function settledYearRow(over: Partial<Record<string, unknown>> = {}) {
  return {
    worklistId: 'wl-3',
    employeeId: 'EMP002',
    kind: 'SETTLED_YEAR',
    year: null,
    month: null,
    exportId: null,
    entitlementType: 'VACATION',
    entitlementYear: 2025,
    triggers: [
      {
        kind: 'AGREEMENT_CODE_CHANGE',
        eventId: 'evt-2',
        effectiveFrom: '2025-11-01',
        appendedAt: '2025-11-02T08:00:00Z',
        actorId: 'HR02',
        baselineContentHash: null,
        baselineSettlementSequence: 1,
        baselineSettlementState: 'SETTLED',
        recalculatedSince: null,
        reversedSince: false,
      },
    ],
    recalculatedSince: null,
    reversedSince: false,
    createdAt: '2025-11-02T08:00:01Z',
    createdBy: 'HR02',
    resolvedAt: null,
    resolvedBy: null,
    resolution: null,
    resolutionReason: null,
    version: 5,
    ...over,
  }
}

beforeEach(() => {
  auth.role = 'LocalHR'
  auth.employeeId = 'ADMIN01'
  mockFetch.mockReset()
  toastSpy.mockReset()
})

describe('WorklistList — the Recalculate instruction card (OQ-2 (a))', () => {
  it('a Global Admin sees the card, and showing it fires no network call beyond the list GET', async () => {
    auth.role = 'GlobalAdmin'
    mockFetch.mockImplementationOnce(async () => jsonResponse([exportedMonthRow()]))

    render(<WorklistList onResolved={vi.fn()} />)

    await waitFor(() => expect(screen.getByTestId('worklist-recalc-card-wl-1')).toBeDefined())
    expect(screen.getByText(/POST \/api\/payroll\/recalculate/)).toBeDefined()
    // The card renders no payload — it is prose, not a form.
    expect(screen.queryByText(/"profile"/i)).toBeNull()

    // Rendering the card is the ONLY thing that happened — exactly one fetch (the list GET).
    expect(mockFetch).toHaveBeenCalledTimes(1)
  })

  it('an HR (non-Global-Admin) actor never sees the card, only the "requires Global Admin" hint', async () => {
    auth.role = 'LocalHR'
    mockFetch.mockImplementationOnce(async () => jsonResponse([exportedMonthRow()]))

    render(<WorklistList onResolved={vi.fn()} />)

    await waitFor(() => expect(screen.getByTestId('worklist-recalc-hint-wl-1')).toBeDefined())
    expect(screen.queryByTestId('worklist-recalc-card-wl-1')).toBeNull()
  })
})

describe('WorklistList — trigger kind labels', () => {
  // S150 TASK-15075: the label test of the retired month-reopened kind is retired with its arm (the
  // reopen writes no worklist row any more, HRP-001b; reseed, don't migrate). What stays pinned is the arm a kind
  // without a label takes: the row renders, with the kind as stored.
  it('a trigger kind with no Danish label renders as the raw kind', async () => {
    const base = exportedMonthRow()
    mockFetch.mockImplementationOnce(async () =>
      jsonResponse([exportedMonthRow({
        triggers: [{ ...(base.triggers[0] as object), kind: 'SOME_UNLABELLED_KIND' }],
      })]),
    )

    render(<WorklistList onResolved={vi.fn()} />)

    await waitFor(() => expect(screen.getByText(/SOME_UNLABELLED_KIND — effektiv fra/)).toBeDefined())
  })

  it('a CONFIG_PUBLISHED trigger renders the Danish label, not the raw kind', async () => {
    const base = exportedMonthRow()
    mockFetch.mockImplementationOnce(async () =>
      jsonResponse([exportedMonthRow({
        triggers: [{ ...(base.triggers[0] as object), kind: 'CONFIG_PUBLISHED' }],
      })]),
    )

    render(<WorklistList onResolved={vi.fn()} />)

    await waitFor(() => expect(screen.getByText(/Konfigurationsændring — effektiv fra/)).toBeDefined())
    expect(screen.queryByText(/CONFIG_PUBLISHED/)).toBeNull()
  })

  // S150 / TASK-15014 — F: before the change both kinds render as their raw ids.
  it('CUSTOMARY_DAY_CHANGE and HR_FACTS_CHANGE render Danish labels, not the raw kinds', async () => {
    const base = exportedMonthRow()
    const t = base.triggers[0] as object
    mockFetch.mockImplementationOnce(async () =>
      jsonResponse([exportedMonthRow({
        triggers: [
          { ...t, eventId: 'e-1', kind: 'CUSTOMARY_DAY_CHANGE' },
          { ...t, eventId: 'e-1', kind: 'HR_FACTS_CHANGE' },
        ],
      })]),
    )

    render(<WorklistList onResolved={vi.fn()} />)

    await waitFor(() => expect(screen.getByText(/Kutymefridag-ændring — effektiv fra/)).toBeDefined())
    expect(screen.getByText(/Ændring af flexordning — effektiv fra/)).toBeDefined()
    expect(screen.queryByText(/CUSTOMARY_DAY_CHANGE|HR_FACTS_CHANGE/)).toBeNull()
  })

  // S150 / TASK-15062 — N: before the change the kind renders as its raw id.
  it('FLEX_CAP_EXCEPTION_CHANGE renders a Danish label, not the raw kind', async () => {
    const base = exportedMonthRow()
    const t = base.triggers[0] as object
    mockFetch.mockImplementationOnce(async () =>
      jsonResponse([exportedMonthRow({
        triggers: [{ ...t, eventId: 'e-1', kind: 'FLEX_CAP_EXCEPTION_CHANGE' }],
      })]),
    )

    render(<WorklistList onResolved={vi.fn()} />)

    await waitFor(() => expect(screen.getByText(/Ændring af undtagelse fra flexgrænsen — effektiv fra/)).toBeDefined())
    expect(screen.queryByText(/FLEX_CAP_EXCEPTION_CHANGE/)).toBeNull()
  })

  // S150 / TASK-15005 — R: new behaviour on a new kind (a Skema save into a settled year).
  it('a SKEMA_SAVE trigger renders the Danish label and the stored and would-be use of the settled year', async () => {
    const base = settledYearRow()
    mockFetch.mockImplementationOnce(async () =>
      jsonResponse([settledYearRow({
        triggers: [{ ...(base.triggers[0] as object), kind: 'SKEMA_SAVE', storedUse: 5, wouldBeUse: 5.4714 }],
      })]),
    )

    render(<WorklistList onResolved={vi.fn()} />)

    await waitFor(() => expect(screen.getByText(/Skema gemt — effektiv fra/)).toBeDefined())
    expect(screen.getByText(/gemt forbrug 5 dage, forbrug efter ændringen ville være 5,4714 dage/)).toBeDefined()
    expect(screen.queryByText(/SKEMA_SAVE/)).toBeNull()
  })

  it('one day of settled-year use reads "1 dag", not "1 dage"', async () => {
    const base = settledYearRow()
    mockFetch.mockImplementationOnce(async () =>
      jsonResponse([settledYearRow({
        triggers: [{ ...(base.triggers[0] as object), kind: 'SKEMA_SAVE', storedUse: 1, wouldBeUse: 2 }],
      })]),
    )

    render(<WorklistList onResolved={vi.fn()} />)

    await waitFor(() => expect(screen.getByText(/gemt forbrug 1 dag, forbrug efter ændringen ville være 2 dage/)).toBeDefined())
  })

  it('a trigger without the figures renders no use line', async () => {
    mockFetch.mockImplementationOnce(async () => jsonResponse([settledYearRow()]))

    render(<WorklistList onResolved={vi.fn()} />)

    await waitFor(() => expect(screen.getByText(/Udløsere/)).toBeDefined())
    expect(screen.queryByText(/gemt forbrug/)).toBeNull()
  })

  it('a ORGANISATION_TRANSFER trigger renders the Danish label, not the raw kind', async () => {
    const base = exportedMonthRow()
    mockFetch.mockImplementationOnce(async () =>
      jsonResponse([exportedMonthRow({
        triggers: [{ ...(base.triggers[0] as object), kind: 'ORGANISATION_TRANSFER' }],
      })]),
    )

    render(<WorklistList onResolved={vi.fn()} />)

    await waitFor(() => expect(screen.getByText(/Organisationsskift — effektiv fra/)).toBeDefined())
    expect(screen.queryByText(/ORGANISATION_TRANSFER/)).toBeNull()
  })

  it('a EMPLOYMENT_WINDOW_CHANGE trigger renders the Danish label, not the raw kind', async () => {
    const base = exportedMonthRow()
    mockFetch.mockImplementationOnce(async () =>
      jsonResponse([exportedMonthRow({
        triggers: [{ ...(base.triggers[0] as object), kind: 'EMPLOYMENT_WINDOW_CHANGE' }],
      })]),
    )

    render(<WorklistList onResolved={vi.fn()} />)

    await waitFor(() => expect(screen.getByText(/Ansættelsesperiode-ændring — effektiv fra/)).toBeDefined())
    expect(screen.queryByText(/EMPLOYMENT_WINDOW_CHANGE/)).toBeNull()
  })
})

// S150 TASK-15075: "a blocked row never shows the run-instruction" is retired — its only subject was the
// "recalculation blocked" mechanism, which is removed (R-D91).

describe('WorklistList — OQ-7 (a): the Recalculate gate tracks the remedy, not a blanket role', () => {
  it('an HR (non-Global-Admin) actor CAN mark a SETTLED_YEAR row Recalculated — its remedy (settlement reversal) is HROrAbove', async () => {
    const user = userEvent.setup()
    auth.role = 'LocalHR'
    mockFetch.mockImplementationOnce(async () => jsonResponse([settledYearRow()]))

    render(<WorklistList onResolved={vi.fn()} />)
    await waitFor(() => expect(screen.getByTestId('worklist-reversal-wl-3')).toBeDefined())

    await user.click(screen.getByTestId('worklist-resolve-open-wl-3'))
    expect(screen.getByTestId('worklist-mark-recalculated-wl-3')).toBeDefined()
  })

  // S150 TASK-15075 (R, 15075/L-3): with the block gone, nothing but the role and the kind gates the verb.
  it('a Global Admin CAN mark an EXPORTED_MONTH row Recalculated, and sees the instruction card', async () => {
    const user = userEvent.setup()
    auth.role = 'GlobalAdmin'
    mockFetch.mockImplementationOnce(async () => jsonResponse([exportedMonthRow()]))

    render(<WorklistList onResolved={vi.fn()} />)
    await waitFor(() => expect(screen.getByTestId('worklist-resolve-open-wl-1')).toBeDefined())

    await user.click(screen.getByTestId('worklist-resolve-open-wl-1'))
    expect(screen.getByTestId('worklist-mark-recalculated-wl-1')).toBeDefined()
    expect(screen.getByTestId('worklist-recalc-card-wl-1')).toBeDefined()
  })

  it('the SAME HR actor CANNOT mark an EXPORTED_MONTH row Recalculated — its remedy (payroll recalculate) is GlobalAdminOnly', async () => {
    const user = userEvent.setup()
    auth.role = 'LocalHR'
    mockFetch.mockImplementationOnce(async () => jsonResponse([exportedMonthRow()]))

    render(<WorklistList onResolved={vi.fn()} />)
    await waitFor(() => expect(screen.getByTestId('worklist-resolve-open-wl-1')).toBeDefined())

    await user.click(screen.getByTestId('worklist-resolve-open-wl-1'))
    expect(screen.queryByTestId('worklist-mark-recalculated-wl-1')).toBeNull()
    expect(screen.getByTestId('worklist-dismiss-wl-1')).toBeDefined()
  })

  // S150 TASK-15075: re-pinned from "a blocked EXPORTED_MONTH row ..." (the block is gone, R-D91); the
  // assertions are unchanged: a non-Global-Admin HR actor on an EXPORTED_MONTH row gets no Recalculated and
  // no Håndteret manuelt (both remedies are GlobalAdmin-only there), only Dismiss.
  it('an EXPORTED_MONTH row for a non-Global-Admin HR actor offers only Dismiss', async () => {
    const user = userEvent.setup()
    auth.role = 'LocalHR'
    mockFetch.mockImplementationOnce(async () =>
      jsonResponse([exportedMonthRow({ worklistId: 'wl-4' })]),
    )

    render(<WorklistList onResolved={vi.fn()} />)
    await waitFor(() => expect(screen.getByTestId('worklist-resolve-open-wl-4')).toBeDefined())

    await user.click(screen.getByTestId('worklist-resolve-open-wl-4'))
    expect(screen.queryByTestId('worklist-mark-recalculated-wl-4')).toBeNull()
    expect(screen.queryByTestId('worklist-handled-manually-wl-4')).toBeNull()
    expect(screen.getByTestId('worklist-dismiss-wl-4')).toBeDefined()
  })
})

// S150 TASK-15075: "the blocked notice explains the one remaining reason" is retired with the notice (R-D91).

describe('WorklistList — "Håndteret manuelt" button visibility (role x kind)', () => {
  // S150 TASK-15075: the two blocked cases are retired with the mechanism (R-D91); their unblocked twins stay.
  const cases: Array<{ role: string; kind: 'EXPORTED_MONTH' | 'SETTLED_YEAR'; visible: boolean }> = [
    { role: 'GlobalAdmin', kind: 'EXPORTED_MONTH', visible: true },
    { role: 'LocalHR', kind: 'EXPORTED_MONTH', visible: false },
    { role: 'GlobalAdmin', kind: 'SETTLED_YEAR', visible: true },
    { role: 'LocalHR', kind: 'SETTLED_YEAR', visible: true },
  ]
  it.each(cases)('$role on $kind -> visible=$visible', async ({ role, kind, visible }) => {
    const user = userEvent.setup()
    auth.role = role
    const over = { worklistId: 'wl-x' }
    const row = kind === 'EXPORTED_MONTH' ? exportedMonthRow(over) : settledYearRow(over)
    mockFetch.mockImplementationOnce(async () => jsonResponse([row]))

    render(<WorklistList onResolved={vi.fn()} />)
    await waitFor(() => expect(screen.getByTestId('worklist-resolve-open-wl-x')).toBeDefined())
    await user.click(screen.getByTestId('worklist-resolve-open-wl-x'))

    expect(screen.getByTestId('worklist-dismiss-wl-x')).toBeDefined()
    expect(!!screen.queryByTestId('worklist-handled-manually-wl-x')).toBe(visible)
  })
})

// S153 / TASK-15320 (QUAL-352; owner ruling OQ-2): nobody corrects their own month. The server refuses it; the
// screen does not offer it.
describe('WorklistList — a Global Admin and their own rows', () => {
  async function openOwn(row: ReturnType<typeof exportedMonthRow> | ReturnType<typeof settledYearRow>) {
    const user = userEvent.setup()
    auth.role = 'GlobalAdmin'
    auth.employeeId = row.employeeId
    mockFetch.mockImplementationOnce(async () => jsonResponse([row]))
    render(<WorklistList onResolved={vi.fn()} />)
    await waitFor(() => expect(screen.getByTestId(`worklist-resolve-open-${row.worklistId}`)).toBeDefined())
    await user.click(screen.getByTestId(`worklist-resolve-open-${row.worklistId}`))
  }

  it('own EXPORTED_MONTH: only Dismiss, and a hint that another Global Admin must correct it instead of the card', async () => {
    await openOwn(exportedMonthRow())
    expect(screen.queryByTestId('worklist-mark-recalculated-wl-1')).toBeNull()
    expect(screen.queryByTestId('worklist-handled-manually-wl-1')).toBeNull()
    expect(screen.getByTestId('worklist-dismiss-wl-1')).toBeDefined()
    expect(screen.queryByTestId('worklist-recalc-card-wl-1')).toBeNull()
    expect(screen.getByTestId('worklist-recalc-hint-wl-1').textContent).toBe(
      'Din egen måned skal rettes af en anden Global Administrator.',
    )
  })

  it('own SETTLED_YEAR: all three, as before', async () => {
    await openOwn(settledYearRow())
    expect(screen.getByTestId('worklist-mark-recalculated-wl-3')).toBeDefined()
    expect(screen.getByTestId('worklist-handled-manually-wl-3')).toBeDefined()
    expect(screen.getByTestId('worklist-dismiss-wl-3')).toBeDefined()
  })
})

describe('WorklistList — resolving with each verb', () => {
  async function resolveWith(testId: string, role = 'GlobalAdmin') {
    const user = userEvent.setup()
    auth.role = role
    mockFetch
      .mockImplementationOnce(async () => jsonResponse([exportedMonthRow()])) // initial GET
      .mockImplementationOnce(async () => jsonResponse({ worklistId: 'wl-1', resolution: 'X' })) // POST
      .mockImplementationOnce(async () => jsonResponse([])) // refetch
    render(<WorklistList onResolved={vi.fn()} />)
    await waitFor(() => expect(screen.getByTestId('worklist-resolve-open-wl-1')).toBeDefined())
    await user.click(screen.getByTestId('worklist-resolve-open-wl-1'))
    await user.type(screen.getByTestId('worklist-reason-wl-1'), 'Testbegrundelse')
    await user.click(screen.getByTestId(testId))
    await waitFor(() => expect(toastSpy).toHaveBeenCalled())
    const posted = JSON.parse(mockFetch.mock.calls[1][1].body as string)
    return { posted, toast: toastSpy.mock.calls[0][0] }
  }

  it('Håndteret manuelt posts HANDLED_MANUALLY and toasts its own text (not "Afvist")', async () => {
    const { posted, toast } = await resolveWith('worklist-handled-manually-wl-1')
    expect(posted.resolution).toBe('HANDLED_MANUALLY')
    expect(toast.description).toBe('Markeret som håndteret manuelt.')
  })

  it('Afvis still toasts "Afvist."', async () => {
    const { posted, toast } = await resolveWith('worklist-dismiss-wl-1')
    expect(posted.resolution).toBe('DISMISSED')
    expect(toast.description).toBe('Afvist.')
  })

  it('a resolved manual row is labelled "Håndteret manuelt", never the raw wire value', async () => {
    mockFetch.mockImplementationOnce(async () =>
      jsonResponse([
        exportedMonthRow({
          resolvedAt: '2026-04-01T09:00:00Z',
          resolvedBy: 'ADMIN01',
          resolution: 'HANDLED_MANUALLY',
          resolutionReason: 'Rettet i SLS',
        }),
      ]),
    )
    render(<WorklistList onResolved={vi.fn()} />)
    await waitFor(() => expect(screen.getByTestId('worklist-resolved-wl-1')).toBeDefined())
    expect(screen.getByTestId('worklist-resolved-wl-1').textContent).toContain('Løst som Håndteret manuelt')
    expect(screen.getByTestId('worklist-resolved-wl-1').textContent).not.toContain('HANDLED_MANUALLY')
  })
})

describe('WorklistList — 409 / 403 messages, fed the real server JSON through fetch -> apiFetchWithEtag -> hook -> component', () => {
  /** A genuine fetch Response, so the whole transport path parses the body. */
  function realResponse(body: unknown, status: number) {
    return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
  }

  async function submitFailing(status: number, body: unknown, buttonId = 'worklist-mark-recalculated-wl-1') {
    const user = userEvent.setup()
    auth.role = 'GlobalAdmin'
    mockFetch
      .mockImplementationOnce(async () => jsonResponse([exportedMonthRow()])) // initial GET
      .mockImplementationOnce(async () => realResponse(body, status)) // the resolve POST
      .mockImplementation(async () => jsonResponse([exportedMonthRow()])) // any refetch
    render(<WorklistList onResolved={vi.fn()} />)
    await waitFor(() => expect(screen.getByTestId('worklist-resolve-open-wl-1')).toBeDefined())
    await user.click(screen.getByTestId('worklist-resolve-open-wl-1'))
    await user.type(screen.getByTestId('worklist-reason-wl-1'), 'Testbegrundelse')
    await user.click(screen.getByTestId(buttonId))
    await waitFor(() => expect(screen.getByTestId('worklist-notice-wl-1')).toBeDefined())
    return screen.getByTestId('worklist-notice-wl-1').textContent ?? ''
  }

  // S150 TASK-15075: the two blocked-409 tests are retired with the mechanism (R-D91).
  // A 409 now means one of two things, told apart by the body's exact `error` sentence.
  // The reload returns open rows only, so each 409 answer is a toast (it must outlive the row): the
  // refetch below returns an EMPTY list and the toast is still the only place the user is told.
  async function submit409(body: unknown): Promise<string> {
    const user = userEvent.setup()
    auth.role = 'GlobalAdmin'
    mockFetch
      .mockImplementationOnce(async () => jsonResponse([exportedMonthRow()])) // initial GET
      .mockImplementationOnce(async () => realResponse(body, 409)) // the resolve POST
      .mockImplementation(async () => jsonResponse([])) // the reload: the row is gone
    render(<WorklistList onResolved={vi.fn()} />)
    await waitFor(() => expect(screen.getByTestId('worklist-resolve-open-wl-1')).toBeDefined())
    await user.click(screen.getByTestId('worklist-resolve-open-wl-1'))
    await user.type(screen.getByTestId('worklist-reason-wl-1'), 'Testbegrundelse')
    await user.click(screen.getByTestId('worklist-mark-recalculated-wl-1'))
    await waitFor(() => expect(toastSpy).toHaveBeenCalledTimes(1))
    await waitFor(() => expect(screen.getByTestId('worklist-empty')).toBeDefined())
    expect(screen.queryByTestId('worklist-notice-wl-1')).toBeNull()
    expect(mockFetch.mock.calls.length).toBe(3) // GET, the resolve POST, the reload
    expect(toastSpy.mock.calls[0][0].variant).toBe('error')
    return toastSpy.mock.calls[0][0].title as string
  }

  it('409 organisation drift (SEC-062, the exact sentence): a toast says the person moved, not "already resolved", and survives the reload', async () => {
    const title = await submit409({
      error: "The user's organisation changed while this request was being processed; refresh and retry.",
    })
    expect(title).toBe('Medarbejderen er flyttet til en anden institution i mellemtiden. Genindlæs siden.')
  })

  it('409 already-resolved (any other { error }): a toast says so, and survives the reload', async () => {
    const title = await submit409({ error: 'Worklist item is already resolved' })
    expect(title).toBe('Sagen er allerede løst af en anden. Listen genindlæses.')
  })

  it('403: its own permission message, not the generic "Kunne ikke gemme"', async () => {
    const text = await submitFailing(403, { error: 'Access denied', reason: 'requires GlobalAdmin' }, 'worklist-handled-manually-wl-1')
    expect(text).toContain('ikke tilladelse')
    expect(text).not.toContain('Kunne ikke gemme')
  })
})

describe('WorklistList — Resolve / If-Match', () => {
  it('412 (stale version): reports it and refetches the list', async () => {
    const user = userEvent.setup()
    mockFetch
      .mockImplementationOnce(async () => jsonResponse([exportedMonthRow()])) // initial GET
      .mockImplementationOnce(async () =>
        jsonResponse({ error: 'Concurrency precondition failed', expectedVersion: 3, actualVersion: 4 }, 412),
      ) // the resolve POST
      .mockImplementationOnce(async () => jsonResponse([exportedMonthRow({ version: 4 })])) // the refetch

    render(<WorklistList onResolved={vi.fn()} />)
    await waitFor(() => expect(screen.getByTestId('worklist-resolve-open-wl-1')).toBeDefined())

    await user.click(screen.getByTestId('worklist-resolve-open-wl-1'))
    await user.type(screen.getByTestId('worklist-reason-wl-1'), 'Testbegrundelse')
    await user.click(screen.getByTestId('worklist-dismiss-wl-1'))

    await waitFor(() => expect(screen.getByTestId('worklist-notice-wl-1')).toBeDefined())
    expect(screen.getByText(/ændret af en anden bruger/)).toBeDefined()
    // The list was refetched (initial GET + resolve POST + refetch GET = 3 calls).
    await waitFor(() => expect(mockFetch).toHaveBeenCalledTimes(3))
  })

  it('428 (missing precondition — a client bug): surfaced distinctly, never silently retried', async () => {
    const user = userEvent.setup()
    mockFetch
      .mockImplementationOnce(async () => jsonResponse([exportedMonthRow()])) // initial GET
      .mockImplementationOnce(async () => jsonResponse({ error: 'Missing If-Match' }, 428)) // the resolve POST

    render(<WorklistList onResolved={vi.fn()} />)
    await waitFor(() => expect(screen.getByTestId('worklist-resolve-open-wl-1')).toBeDefined())

    await user.click(screen.getByTestId('worklist-resolve-open-wl-1'))
    await user.type(screen.getByTestId('worklist-reason-wl-1'), 'Testbegrundelse')
    await user.click(screen.getByTestId('worklist-dismiss-wl-1'))

    await waitFor(() => expect(screen.getByTestId('worklist-notice-wl-1')).toBeDefined())
    expect(screen.getByText(/Intern fejl \(428\)/)).toBeDefined()
    // No refetch after a 428 — it is a client bug report, not a stale-state condition to recover from.
    expect(mockFetch).toHaveBeenCalledTimes(2)
  })
})

// S153 [RED] P-5: the line about the month's stored pay lines, HR's text word for word from REF section 7.
// Red conditions (on the base): the row reads "Lønoplysningerne er ændret siden denne rettelse: Ja/Nej" with the
// caveat "Viser om de underliggende data er ændret siden — ...", so no element carries the texts below
// ("Unable to find an element with the text: ..."). Mutation: show the caveat's first two sentences on a
// settled-year row, and the settled-year case fails on its `not.toContain`.
describe('WorklistList — S153: what "the pay lines were replaced" means (P-5)', () => {
  const LABEL = 'Månedens gemte lønlinjer er skiftet ud siden denne rettelse:'
  const SENTENCE_YES = '"Ja" betyder, at måneden er genberegnet, også hvis lønnen er den samme.'
  const SENTENCE_NO = '"Nej" kan også være en genberegning af en måned uden lønlinjer.'
  const SENTENCE_AGE = 'Viser ikke, hvor længe sagen har ventet.'

  /** The element whose whole text is `text`: a paragraph may be split over several text nodes. */
  const wholeText = (text: string) => (_: string, el: Element | null) =>
    el?.textContent?.replace(/\s+/g, ' ').trim() === text

  it.each([
    { recalculatedSince: true, answer: 'Ja' },
    { recalculatedSince: false, answer: 'Nej' },
  ])('a month row reads the new line with $answer and the whole new caveat', async ({ recalculatedSince, answer }) => {
    mockFetch.mockImplementationOnce(async () => jsonResponse([exportedMonthRow({ recalculatedSince })]))

    render(<WorklistList onResolved={vi.fn()} />)
    await waitFor(() => expect(screen.getByTestId('worklist-resolve-open-wl-1')).toBeDefined())

    expect(screen.getByText(wholeText(`${LABEL} ${answer}`))).toBeInTheDocument()
    expect(screen.getByText(wholeText(`${SENTENCE_YES} ${SENTENCE_NO} ${SENTENCE_AGE}`))).toBeInTheDocument()
    expect(document.body.textContent).not.toContain('Lønoplysningerne er ændret')
  })

  it('a settled-year row has neither of the month-only sentences, only the sentence about waiting time', async () => {
    mockFetch.mockImplementationOnce(async () => jsonResponse([settledYearRow()]))

    render(<WorklistList onResolved={vi.fn()} />)
    await waitFor(() => expect(screen.getByTestId('worklist-resolve-open-wl-3')).toBeDefined())

    expect(screen.getByText(wholeText(SENTENCE_AGE))).toBeInTheDocument()
    expect(document.body.textContent).toContain('Afregningen er ændret siden denne rettelse: Nej')
    expect(document.body.textContent).not.toContain(SENTENCE_YES)
    expect(document.body.textContent).not.toContain(SENTENCE_NO)
    expect(document.body.textContent).not.toContain('Månedens gemte lønlinjer')
  })
})

describe('WorklistList — a trigger date in a zone west of Greenwich (ruling 86 c)', () => {
  let previous: string
  beforeAll(() => { previous = forceTestTimeZone('America/New_York') })
  afterAll(() => restoreTestTimeZone(previous))

  it('[S156 RED] shows the stored day, not the day before', async () => {
    mockFetch.mockImplementationOnce(async () => jsonResponse([exportedMonthRow()]))
    render(<WorklistList onResolved={vi.fn()} />)
    await waitFor(() => expect(screen.getByText(/effektiv fra 5\. marts 2026/)).toBeDefined())
  })
})
