// S76b / TASK-7603 — Vitest + @testing-library tests for the ledelseslinje +
// vikar + delete sections of the unified EditPersonDrawer. Mocks `useReportingLines`
// (the prompt's "mock the hooks") so each contract branch is driven directly:
//   • approver assign (FIRST = If-None-Match:* via no-ifMatch; reassign = If-Match)
//     + remove + the picker forbidden set excludes self + descendants
//   • the create-mode draft approver threaded into the create POST
//   • vikar create + the 409 one-active honest message + Afslut
//   • delete dialog: preflight-409 → resubmit → the in-lock-census SECOND 409 →
//     re-prompt (BOTH 409s), then success
import { describe, it, expect, vi, beforeEach } from 'vitest'
import { screen, waitFor, fireEvent, within } from '@testing-library/react'
import { ToastProvider } from '../../../components/ui/Toast'
import { renderWithCalendar } from '../../../test/renderWithCalendar'
import { forceTestTimeZone, restoreTestTimeZone } from '../../../lib/__tests__/testTimeZone'
import { ApproverSection } from '../editPerson/ApproverSection'
import { VikarSection } from '../editPerson/VikarSection'
import { DangerSection } from '../editPerson/DangerSection'
import { PersonPickerDialog } from '../editPerson/PersonPickerDialog'
import { LifecycleSections } from '../editPerson/LifecycleSections'
import type { ApiResult } from '../../../lib/api'
import type {
  ReportingLineEntry,
  DirectReport,
  PersonSearchResult,
  VikarCreatedResult,
  ActiveVikarDto,
  DeletePersonResult,
} from '../../../hooks/useReportingLines'

// --- The mocked useReportingLines (settable per test) ---
const hookMock = {
  assignManager: vi.fn<
    (
      body: { employeeId: string; managerId: string; effectiveFrom: string },
      ifMatch?: string,
    ) => Promise<ApiResult<ReportingLineEntry>>
  >(),
  removeManager: vi.fn<(employeeId: string, ifMatch: string) => Promise<ApiResult<void>>>(),
  createVikar: vi.fn<
    (managerId: string, body: unknown) => Promise<ApiResult<VikarCreatedResult>>
  >(),
  endVikar: vi.fn<(managerId: string) => Promise<ApiResult<void>>>(),
  deletePersonWithReassignment: vi.fn<
    (employeeId: string, replacements: Record<string, string>) => Promise<DeletePersonResult>
  >(),
  searchPeople: vi.fn<(params: unknown) => Promise<ApiResult<PersonSearchResult>>>(),
  // BLOCKER 3 — the reads LifecycleSections self-resolves from (lines/reports/vikar).
  fetchEmployeeLines: vi.fn<
    (employeeId: string) => Promise<ApiResult<{ active: ReportingLineEntry[]; history: ReportingLineEntry[] }>>
  >(),
  fetchDirectReports: vi.fn<(managerId: string) => Promise<ApiResult<DirectReport[]>>>(),
  fetchActiveVikar: vi.fn<
    (managerId: string) => Promise<ApiResult<{ activeVikar: ActiveVikarDto | null }>>
  >(),
}

vi.mock('../../../hooks/useReportingLines', async (importActual) => {
  const actual = await importActual<typeof import('../../../hooks/useReportingLines')>()
  return {
    ...actual,
    useReportingLines: () => hookMock,
  }
})

function searchResult(items: PersonSearchResult['items']): ApiResult<PersonSearchResult> {
  return { ok: true, data: { items, total: items.length, limit: 60, offset: 0 } }
}

const lineEntry = (version: number): ReportingLineEntry => ({
  reportingLineId: 'rl-1',
  employeeId: 'EMP001',
  managerId: 'MGR9',
  organisationId: 'ORG1',
  relationship: 'PRIMARY',
  effectiveFrom: '2026-06-15',
  effectiveTo: null,
  source: 'ADMIN',
  version,
  createdBy: 'ADMIN1',
  createdAt: '2026-06-15T00:00:00Z',
})

// S143 / TASK-14313 — `ApproverSection` (and its siblings here) now read "today" via
// `useCalendarToday()` (ADR-042) instead of a live clock read, so every render needs a mounted
// `CalendarContext.Provider`. None of the pre-existing tests in this file check the VALUE of
// `effectiveFrom` (the "FIRST assign" test uses `toMatchObject` without it; "REASSIGN" ignores the
// body entirely) — this default is just what the sections need to render at all.
const DEFAULT_TEST_TODAY = '2026-07-16'

function wrap(ui: React.ReactElement, today = DEFAULT_TEST_TODAY) {
  return renderWithCalendar(today, <ToastProvider>{ui}</ToastProvider>)
}

beforeEach(() => {
  vi.clearAllMocks()
  hookMock.searchPeople.mockResolvedValue(
    searchResult([
      { userId: 'MGR9', displayName: 'Mette Holm', primaryOrgName: 'Direktion' },
      { userId: 'BO1', displayName: 'Bo Dahl', primaryOrgName: 'Drift' },
    ]),
  )
  // BLOCKER 3 defaults: the person has a PRIMARY approver and approves one report
  // (so the vikar section renders), and no active vikar unless a test overrides it.
  hookMock.fetchEmployeeLines.mockResolvedValue({ ok: true, data: { active: [], history: [] } })
  hookMock.fetchDirectReports.mockResolvedValue({ ok: true, data: [] })
  hookMock.fetchActiveVikar.mockResolvedValue({ ok: true, data: { activeVikar: null } })
})

// ═══════════════════════════════════════════════════════════════════════════
describe('ApproverSection — assign / reassign / remove', () => {
  it('FIRST assign sends NO If-Match (the hook composes If-None-Match:*)', async () => {
    hookMock.assignManager.mockResolvedValue({ ok: true, data: lineEntry(1) })
    const onChanged = vi.fn()
    wrap(
      <ApproverSection
        organisationId="STY02"
        mode="edit"
        personName="Test Bruger"
        employeeId="EMP001"
        currentApproverId={null}
        currentReportingLineEtag={null}
        onChanged={onChanged}
      />,
    )

    fireEvent.click(screen.getByTestId('approver-assign'))
    // Pick from the server-search picker.
    await waitFor(() => expect(screen.getByTestId('picker-row-MGR9')).toBeDefined())
    fireEvent.click(screen.getByTestId('picker-row-MGR9'))

    await waitFor(() => expect(hookMock.assignManager).toHaveBeenCalled())
    const [body, ifMatch] = hookMock.assignManager.mock.calls[0]
    expect(body).toMatchObject({ employeeId: 'EMP001', managerId: 'MGR9' })
    expect(ifMatch).toBeUndefined() // FIRST assign → no If-Match → hook sends If-None-Match:*
    await waitFor(() => expect(onChanged).toHaveBeenCalled())
    expect(screen.getByTestId('approver-assigned').textContent).toContain('Mette Holm')
  })

  // S143 / TASK-14313 (Step-7a review) — PINS: prove the assign's `effectiveFrom` follows the
  // AUTHORITY (`useCalendarToday()`, ADR-042), not the device's clock. The test above uses
  // `toMatchObject` without `effectiveFrom` at all — exactly the gap that let this site read the
  // device clock (right zone, wrong authority) for as long as it did. Force a non-Danish zone AND
  // pin an instant where the device and the authority disagree, then assert the value SENT is the
  // authority's.
  it('S143 / TASK-14313 — assign sends the AUTHORITY day, not the device clock, when the two disagree', async () => {
    const restoreTz = forceTestTimeZone('America/New_York')
    try {
      vi.useFakeTimers({ toFake: ['Date'] })
      try {
        // 2026-07-15 22:30 UTC: Copenhagen (CEST, +02:00) already reads 00:30 on the 16th; New
        // York (EDT, -04:00) — the forced zone — still reads 18:30 on the 15th. If this ever
        // regressed to a device-clock read, it would compute '2026-07-15' here.
        vi.setSystemTime(new Date('2026-07-15T22:30:00Z'))
        // THE GUARD ON THE GUARD: confirm the forcing actually took effect (ADR-041:74-75).
        const pinned = new Date('2026-07-15T22:30:00Z')
        expect(pinned.getDate()).toBe(15)
        expect(pinned.getHours()).toBe(18)

        hookMock.assignManager.mockResolvedValue({ ok: true, data: lineEntry(1) })
        // The AUTHORITY, supplied via `wrap`'s `renderWithCalendar` call — deliberately the day
        // AFTER what the device (under the forced zone, at the pinned instant) would read.
        wrap(
          <ApproverSection
            organisationId="STY02"
            mode="edit"
            personName="Test Bruger"
            employeeId="EMP001"
            currentApproverId={null}
            currentReportingLineEtag={null}
            onChanged={vi.fn()}
          />,
          '2026-07-16',
        )

        fireEvent.click(screen.getByTestId('approver-assign'))
        await waitFor(() => expect(screen.getByTestId('picker-row-MGR9')).toBeDefined())
        fireEvent.click(screen.getByTestId('picker-row-MGR9'))

        await waitFor(() => expect(hookMock.assignManager).toHaveBeenCalled())
        const [body] = hookMock.assignManager.mock.calls[0]
        // LITERAL — the authority's day, never the device's (which would be '2026-07-15').
        expect(body.effectiveFrom).toBe('2026-07-16')
      } finally {
        vi.useRealTimers()
      }
    } finally {
      restoreTestTimeZone(restoreTz)
    }
  })

  it('REASSIGN sends the current line ETag as If-Match', async () => {
    hookMock.assignManager.mockResolvedValue({ ok: true, data: lineEntry(3) })
    wrap(
      <ApproverSection
        organisationId="STY02"
        mode="edit"
        personName="Test Bruger"
        employeeId="EMP001"
        currentApproverId="MGR9"
        currentApproverName="Mette Holm"
        currentReportingLineEtag='"2"'
        onChanged={vi.fn()}
      />,
    )

    fireEvent.click(screen.getByTestId('approver-change'))
    await waitFor(() => expect(screen.getByTestId('picker-row-BO1')).toBeDefined())
    fireEvent.click(screen.getByTestId('picker-row-BO1'))

    await waitFor(() => expect(hookMock.assignManager).toHaveBeenCalled())
    const [, ifMatch] = hookMock.assignManager.mock.calls[0]
    expect(ifMatch).toBe('"2"') // reassign → If-Match the current line version
  })

  it('remove calls removeManager with the current ETag', async () => {
    hookMock.removeManager.mockResolvedValue({ ok: true, data: undefined })
    const onChanged = vi.fn()
    wrap(
      <ApproverSection
        organisationId="STY02"
        mode="edit"
        personName="Test Bruger"
        employeeId="EMP001"
        currentApproverId="MGR9"
        currentApproverName="Mette Holm"
        currentReportingLineEtag='"2"'
        onChanged={onChanged}
      />,
    )

    fireEvent.click(screen.getByTestId('approver-remove'))
    await waitFor(() => expect(hookMock.removeManager).toHaveBeenCalledWith('EMP001', '"2"'))
    await waitFor(() => expect(onChanged).toHaveBeenCalled())
    expect(screen.getByTestId('approver-assign')).toBeDefined() // back to the empty state
  })

  it('a root person shows the read-only top-of-line label (no assign affordance)', () => {
    wrap(
      <ApproverSection
        organisationId="STY02"
        mode="edit"
        personName="Mette Holm"
        employeeId="MGR9"
        isRoot
        currentApproverId={null}
        onChanged={vi.fn()}
      />,
    )
    expect(screen.getByTestId('approver-root').textContent).toContain('Øverste')
    expect(screen.queryByTestId('approver-assign')).toBeNull()
  })

  it('CREATE mode sets the draft approver and does NOT call the reporting-line API', async () => {
    const onDraft = vi.fn()
    wrap(
      <ApproverSection
        organisationId="STY02"
        mode="create"
        personName="Ny Bruger"
        draftApproverId={null}
        onDraftApproverChange={onDraft}
        onChanged={vi.fn()}
      />,
    )
    fireEvent.click(screen.getByTestId('approver-assign'))
    await waitFor(() => expect(screen.getByTestId('picker-row-MGR9')).toBeDefined())
    fireEvent.click(screen.getByTestId('picker-row-MGR9'))

    await waitFor(() => expect(onDraft).toHaveBeenCalledWith('MGR9', 'Mette Holm'))
    expect(hookMock.assignManager).not.toHaveBeenCalled()
  })
})

// ═══════════════════════════════════════════════════════════════════════════
describe('PersonPickerDialog — forbidden set excludes self + descendants', () => {
  it('filters out forbidden ids from the rendered rows', async () => {
    hookMock.searchPeople.mockResolvedValue(
      searchResult([
        { userId: 'EMP001', displayName: 'Self', primaryOrgName: null },
        { userId: 'CHILD1', displayName: 'A Report', primaryOrgName: null },
        { userId: 'OK1', displayName: 'Allowed', primaryOrgName: null },
      ]),
    )
    wrap(
      <PersonPickerDialog
        organisationId="STY02"
        open
        title="Vælg godkender"
        forbidden={new Set(['EMP001', 'CHILD1'])}
        onPick={vi.fn()}
        onClose={vi.fn()}
      />,
    )
    await waitFor(() => expect(screen.getByTestId('picker-row-OK1')).toBeDefined())
    // Self + the descendant are filtered out client-side (defence-in-depth mirror).
    expect(screen.queryByTestId('picker-row-EMP001')).toBeNull()
    expect(screen.queryByTestId('picker-row-CHILD1')).toBeNull()
  })

  it('threads excludeEmployeeId to the server search (the server-side mirror)', async () => {
    wrap(
      <PersonPickerDialog
        organisationId="STY02"
        open
        title="Vælg godkender"
        excludeEmployeeId="EMP001"
        onPick={vi.fn()}
        onClose={vi.fn()}
      />,
    )
    await waitFor(() => expect(hookMock.searchPeople).toHaveBeenCalled())
    expect(hookMock.searchPeople.mock.calls[0][0]).toMatchObject({ excludeEmployeeId: 'EMP001' })
  })

  // S124 / TASK-12401 — the Organisation narrowing must reach the SERVER call. A client-side
  // filter would be wrong twice over: `total` and the "søg for at indsnævre" footer are computed
  // server-side from the full match count, so a filtered page would make both of them lie.
  it('threads organisationId to the server search (the scope is applied server-side)', async () => {
    wrap(
      <PersonPickerDialog
        organisationId="STY02"
        open
        title="Vælg godkender"
        excludeEmployeeId="EMP001"
        onPick={vi.fn()}
        onClose={vi.fn()}
      />,
    )
    await waitFor(() => expect(hookMock.searchPeople).toHaveBeenCalled())
    expect(hookMock.searchPeople.mock.calls[0][0]).toMatchObject({ organisationId: 'STY02' })
  })

  // The explicit opt-out: `null` means "no narrowing", and must NOT be sent as the string
  // "null" or an empty param — the server would then match an Organisation named neither.
  it('organisationId=null sends NO organisationId to the server (the explicit opt-out)', async () => {
    wrap(
      <PersonPickerDialog
        organisationId={null}
        open
        title="Vælg godkender"
        onPick={vi.fn()}
        onClose={vi.fn()}
      />,
    )
    await waitFor(() => expect(hookMock.searchPeople).toHaveBeenCalled())
    expect((hookMock.searchPeople.mock.calls[0][0] as { organisationId?: string }).organisationId)
      .toBeUndefined()
  })
})

// ═══════════════════════════════════════════════════════════════════════════
describe('VikarSection — create / 409 one-active / end', () => {
  it('creates a vikar (no If-Match) and shows the active row', async () => {
    hookMock.createVikar.mockResolvedValue({
      ok: true,
      data: {
        vikarId: 'v1',
        managerId: 'MGR9',
        vikarUserId: 'BO1',
        effectiveFrom: '2026-06-15',
        effectiveTo: '2026-07-01',
        reason: 'FERIE',
      },
    })
    const onChanged = vi.fn()
    wrap(
      <VikarSection organisationId="STY02" managerId="MGR9" managerName="Mette Holm" onChanged={onChanged} />,
    )

    fireEvent.click(screen.getByTestId('vikar-open-form'))
    fireEvent.click(screen.getByTestId('vikar-pick'))
    await waitFor(() => expect(screen.getByTestId('picker-row-BO1')).toBeDefined())
    fireEvent.click(screen.getByTestId('picker-row-BO1'))
    fireEvent.change(screen.getByTestId('vikar-until'), { target: { value: '2026-07-01' } })
    fireEvent.click(screen.getByTestId('vikar-create'))

    await waitFor(() => expect(hookMock.createVikar).toHaveBeenCalled())
    const [managerId, body] = hookMock.createVikar.mock.calls[0]
    expect(managerId).toBe('MGR9')
    expect(body).toMatchObject({ vikarUserId: 'BO1', effectiveTo: '2026-07-01', reason: 'FERIE' })
    await waitFor(() => expect(screen.getByTestId('vikar-active').textContent).toContain('Bo Dahl'))
    expect(onChanged).toHaveBeenCalled()
  })

  it('409 (already has an active vikar) surfaces the honest Danish message', async () => {
    hookMock.createVikar.mockResolvedValue({
      ok: false,
      status: 409,
      error: 'Manager already has an active vikar; revoke it first',
    })
    wrap(<VikarSection organisationId="STY02" managerId="MGR9" managerName="Mette Holm" onChanged={vi.fn()} />)

    fireEvent.click(screen.getByTestId('vikar-open-form'))
    fireEvent.click(screen.getByTestId('vikar-pick'))
    await waitFor(() => expect(screen.getByTestId('picker-row-BO1')).toBeDefined())
    fireEvent.click(screen.getByTestId('picker-row-BO1'))
    fireEvent.change(screen.getByTestId('vikar-until'), { target: { value: '2026-07-01' } })
    fireEvent.click(screen.getByTestId('vikar-create'))

    await waitFor(() =>
      expect(screen.getByText(/allerede en aktiv vikar/i)).toBeDefined(),
    )
  })

  it('400 (cross-tree/coverage/cycle) surfaces a distinct honest message', async () => {
    hookMock.createVikar.mockResolvedValue({ ok: false, status: 400, error: 'bad' })
    wrap(<VikarSection organisationId="STY02" managerId="MGR9" managerName="Mette Holm" onChanged={vi.fn()} />)
    fireEvent.click(screen.getByTestId('vikar-open-form'))
    fireEvent.click(screen.getByTestId('vikar-pick'))
    await waitFor(() => expect(screen.getByTestId('picker-row-BO1')).toBeDefined())
    fireEvent.click(screen.getByTestId('picker-row-BO1'))
    fireEvent.change(screen.getByTestId('vikar-until'), { target: { value: '2026-07-01' } })
    fireEvent.click(screen.getByTestId('vikar-create'))
    await waitFor(() => expect(screen.getByText(/samme styrelse/i)).toBeDefined())
  })

  it('Afslut ends the active vikar', async () => {
    hookMock.endVikar.mockResolvedValue({ ok: true, data: undefined })
    const onChanged = vi.fn()
    wrap(
      <VikarSection
        organisationId="STY02"
        managerId="MGR9"
        managerName="Mette Holm"
        activeVikar={{
          vikarUserId: 'BO1',
          vikarDisplayName: 'Bo Dahl',
          untilDate: '2026-07-01',
          reason: 'FERIE',
        }}
        onChanged={onChanged}
      />,
    )
    expect(screen.getByTestId('vikar-active').textContent).toContain('Bo Dahl')
    fireEvent.click(screen.getByTestId('vikar-end'))
    await waitFor(() => expect(hookMock.endVikar).toHaveBeenCalledWith('MGR9'))
    await waitFor(() => expect(onChanged).toHaveBeenCalled())
  })
})

// ═══════════════════════════════════════════════════════════════════════════
describe('DangerSection — delete-with-reassignment (BOTH 409s)', () => {
  it('preflight-409 → reassign → in-lock-census SECOND 409 → re-prompt → success', async () => {
    // 1st submit (empty map): preflight-409 lists CHILD1 needing a replacement.
    // 2nd submit ({CHILD1→R1}): the IN-LOCK census surfaces a NEW report CHILD2
    //   (assigned between preflight and commit) → SECOND 409, re-prompt.
    // 3rd submit ({CHILD1→R1, CHILD2→R2}): success.
    hookMock.deletePersonWithReassignment
      .mockResolvedValueOnce({
        ok: false,
        status: 409,
        error: 'Replacement approver required',
        gap: { reportsNeedingReassignment: ['CHILD1'], message: 'Vælg erstatning for CHILD1' },
      })
      .mockResolvedValueOnce({
        ok: false,
        status: 409,
        error: 'A report was assigned concurrently',
        gap: {
          reportsNeedingReassignment: ['CHILD1', 'CHILD2'],
          message: 'En medarbejder blev tildelt samtidig',
        },
      })
      .mockResolvedValueOnce({ ok: true })

    hookMock.searchPeople.mockResolvedValue(
      searchResult([
        { userId: 'R1', displayName: 'Replacement One', primaryOrgName: null },
        { userId: 'R2', displayName: 'Replacement Two', primaryOrgName: null },
      ]),
    )

    const onRemoved = vi.fn()
    wrap(<DangerSection organisationId="STY02" employeeId="EMP001" personName="Test Bruger" onRemoved={onRemoved} />)

    // Open the danger dialog + confirm (empty submit).
    fireEvent.click(screen.getByTestId('danger-open'))
    fireEvent.click(screen.getByTestId('danger-confirm-submit'))

    // PREFLIGHT-409: the gap list shows CHILD1.
    await waitFor(() => expect(screen.getByTestId('danger-reassign')).toBeDefined())
    expect(screen.getByTestId('gap-row-CHILD1')).toBeDefined()
    expect(screen.queryByTestId('gap-row-CHILD2')).toBeNull()
    // Resubmit must be disabled until CHILD1 has a replacement.
    expect((screen.getByTestId('danger-reassign-submit') as HTMLButtonElement).disabled).toBe(true)

    // Pick R1 for CHILD1.
    fireEvent.click(screen.getByTestId('gap-pick-CHILD1'))
    await waitFor(() => expect(screen.getByTestId('picker-row-R1')).toBeDefined())
    fireEvent.click(screen.getByTestId('picker-row-R1'))
    await waitFor(() =>
      expect((screen.getByTestId('danger-reassign-submit') as HTMLButtonElement).disabled).toBe(
        false,
      ),
    )

    // Resubmit → the SECOND (in-lock-census) 409 surfaces CHILD2.
    fireEvent.click(screen.getByTestId('danger-reassign-submit'))
    await waitFor(() => expect(screen.getByTestId('gap-row-CHILD2')).toBeDefined())
    // CHILD1 still listed; CHILD1's selection persisted; CHILD2 needs one.
    expect(screen.getByTestId('gap-row-CHILD1')).toBeDefined()
    expect((screen.getByTestId('danger-reassign-submit') as HTMLButtonElement).disabled).toBe(true)
    expect(
      within(screen.getByTestId('gap-row-CHILD1')).getByText('Replacement One'),
    ).toBeDefined()

    // Pick R2 for CHILD2 → resubmit → success.
    fireEvent.click(screen.getByTestId('gap-pick-CHILD2'))
    await waitFor(() => expect(screen.getByTestId('picker-row-R2')).toBeDefined())
    fireEvent.click(screen.getByTestId('picker-row-R2'))
    fireEvent.click(screen.getByTestId('danger-reassign-submit'))

    await waitFor(() => expect(onRemoved).toHaveBeenCalled())

    // The third submit carried BOTH replacements.
    expect(hookMock.deletePersonWithReassignment).toHaveBeenCalledTimes(3)
    expect(hookMock.deletePersonWithReassignment.mock.calls[0][1]).toEqual({})
    expect(hookMock.deletePersonWithReassignment.mock.calls[1][1]).toEqual({ CHILD1: 'R1' })
    expect(hookMock.deletePersonWithReassignment.mock.calls[2][1]).toEqual({
      CHILD1: 'R1',
      CHILD2: 'R2',
    })
  })

  it('a person who approves no one is removed directly (empty submit → success)', async () => {
    hookMock.deletePersonWithReassignment.mockResolvedValueOnce({ ok: true })
    const onRemoved = vi.fn()
    wrap(<DangerSection organisationId="STY02" employeeId="EMP001" personName="Test Bruger" onRemoved={onRemoved} />)
    fireEvent.click(screen.getByTestId('danger-open'))
    fireEvent.click(screen.getByTestId('danger-confirm-submit'))
    await waitFor(() => expect(onRemoved).toHaveBeenCalled())
    expect(hookMock.deletePersonWithReassignment).toHaveBeenCalledWith('EMP001', {})
  })

  it('a 400 (transferred report) keeps the dialog open with an honest message', async () => {
    hookMock.deletePersonWithReassignment.mockResolvedValueOnce({
      ok: false,
      status: 400,
      error: 'transferred',
    })
    const onRemoved = vi.fn()
    wrap(<DangerSection organisationId="STY02" employeeId="EMP001" personName="Test Bruger" onRemoved={onRemoved} />)
    fireEvent.click(screen.getByTestId('danger-open'))
    fireEvent.click(screen.getByTestId('danger-confirm-submit'))
    await waitFor(() => expect(screen.getByText(/flyttet til en anden styrelse/i)).toBeDefined())
    expect(onRemoved).not.toHaveBeenCalled()
    // Still on the confirm step (no gap list).
    expect(screen.getByTestId('danger-confirm')).toBeDefined()
  })
})

// ═══════════════════════════════════════════════════════════════════════════
// BLOCKER 3 — LifecycleSections must hydrate the active vikar from the single-
// manager GET when opened from the UserManagement LIST (no tree context). An
// away-manager who approves ≥1 report must show their vikar + be able to revoke.
// ═══════════════════════════════════════════════════════════════════════════
// S115 / TASK-11502 mock correction: the fixture previously carried
// `effectiveTo` / `createdBy` / `createdAt` — fields the reports endpoint NEVER
// serves (the corrected `DirectReport` view matches the spec `DirectReportItem`).
const report = (id: string): DirectReport => ({
  reportingLineId: `rl-${id}`,
  employeeId: id,
  employeeDisplayName: id,
  managerId: 'MGR9',
  organisationId: 'ORG1',
  relationship: 'PRIMARY',
  effectiveFrom: '2026-06-15',
  source: 'ADMIN',
  version: 1,
})

describe('LifecycleSections — vikar hydration from the single-manager read (BLOCKER 3)', () => {
  it('hydrates the active vikar via fetchActiveVikar when no tree context supplies it', async () => {
    // The manager approves one report → the vikar section renders. With NO tree
    // context, the active vikar is read from GET .../{managerId}/vikar.
    hookMock.fetchDirectReports.mockResolvedValue({ ok: true, data: [report('CHILD1')] })
    hookMock.fetchActiveVikar.mockResolvedValue({
      ok: true,
      data: {
        activeVikar: {
          vikarUserId: 'BO1',
          vikarDisplayName: 'Bo Dahl',
          untilDate: '2026-07-01',
          reason: 'FERIE',
        },
      },
    })

    wrap(<LifecycleSections organisationId="STY02" mode="edit" employeeId="MGR9" personName="Mette Holm" />)

    // The single-manager vikar read fired for the manager, and the active row shows.
    await waitFor(() => expect(hookMock.fetchActiveVikar).toHaveBeenCalledWith('MGR9'))
    await waitFor(() =>
      expect(screen.getByTestId('vikar-active').textContent).toContain('Bo Dahl'),
    )
    // The revoke affordance is present (the away-manager can now revoke).
    expect(screen.getByTestId('vikar-end')).toBeDefined()
  })

  it('does NOT call the single-manager read when the tree context already supplies activeVikar', async () => {
    hookMock.fetchDirectReports.mockResolvedValue({ ok: true, data: [report('CHILD1')] })
    wrap(
      <LifecycleSections
        organisationId="STY02"
        mode="edit"
        employeeId="MGR9"
        personName="Mette Holm"
        context={{
          approvesOthers: true,
          activeVikar: {
            vikarUserId: 'BO1',
            vikarDisplayName: 'Bo Dahl',
            untilDate: '2026-07-01',
            reason: 'FERIE',
          },
        }}
      />,
    )
    await waitFor(() => expect(screen.getByTestId('vikar-active').textContent).toContain('Bo Dahl'))
    // The context supplied it → no wasted single-manager read.
    expect(hookMock.fetchActiveVikar).not.toHaveBeenCalled()
  })

  it('skips the vikar read for a person who approves no one', async () => {
    hookMock.fetchDirectReports.mockResolvedValue({ ok: true, data: [] })
    wrap(<LifecycleSections organisationId="STY02" mode="edit" employeeId="EMP001" personName="Test Bruger" />)
    // The danger section is always present; wait for the resolve to settle.
    await waitFor(() => expect(screen.getByTestId('danger-open')).toBeDefined())
    // No vikar section (approves no one) → the read was not fired.
    expect(screen.queryByTestId('vikar-active')).toBeNull()
    expect(screen.queryByTestId('vikar-open-form')).toBeNull()
    expect(hookMock.fetchActiveVikar).not.toHaveBeenCalled()
  })
})

// ═══════════════════════════════════════════════════════════════════════════
describe('ApproverSection — a 409 on removal (S155, C-7, K3)', () => {
  // S155 RED. Red conditions: today the toast says "Personen er øverst i linjen og kan ikke fjernes
  // som godkender.", so the findAllByText below times out with "Unable to find an element with the
  // text: Personens oplysninger er ændret imens. Genindlæs og prøv igen.".
  it('says the person changed meanwhile, never "øverst i linjen", and keeps the approver shown', async () => {
    hookMock.removeManager.mockResolvedValue({ ok: false, status: 409, error: 'conflict' })
    const onChanged = vi.fn()
    wrap(
      <ApproverSection
        organisationId="STY02"
        mode="edit"
        personName="Test Bruger"
        employeeId="EMP001"
        currentApproverId="MGR9"
        currentApproverName="Mette Holm"
        currentReportingLineEtag='"2"'
        onChanged={onChanged}
      />,
    )

    fireEvent.click(screen.getByTestId('approver-remove'))
    expect((await screen.findAllByText('Personens oplysninger er ændret imens. Genindlæs og prøv igen.')).length).toBeGreaterThan(0)
    expect(document.body).not.toHaveTextContent('øverst i linjen')
    expect(screen.getByTestId('approver-assigned')).toHaveTextContent('Mette Holm')
    expect(onChanged).not.toHaveBeenCalled()
  })
})
