// TASK-14115 (S141 wave 3) — before this fix, `CannotRegisterList` always
// captioned the list "no agreement code covers today" and told HR to fix
// the agreement code, even for a row where the actual gap was the
// employment PROFILE (wave 2's HRP-015 widening added `missingRecord` so the
// list can say which). Worse, it never distinguished a genuine gap from one
// a scheduled record will close on its own (`coveredFrom`) — presenting a
// self-healing row as broken risks HR "fixing" it by deleting a colleague's
// already-scheduled change. These pins are written to FAIL if either
// regresses.
import { describe, it, expect, vi } from 'vitest'
import { act, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes } from 'react-router'
import { CannotRegisterList, LeaverFinalMonthList } from '../FollowUpLists'
import { renderWithCalendar } from '../../../../test/renderWithCalendar'
import { storeTestLogin } from '../../../../test/login'
import { approval, march } from '../../../../test/skemaMonthFixtures'
import type { HrLeaverFinalMonthResponse } from '../../../../hooks/useHrFollowUp'
import { OpfoelgningPage } from '../OpfoelgningPage'
import { formatMonthLabel } from '../../../../lib/locale'
import type { HrCannotRegisterEmployee, HrCannotRegisterResponse } from '../../../../hooks/useHrFollowUp'

function renderList(data: HrCannotRegisterResponse | null) {
  return render(
    <MemoryRouter>
      <CannotRegisterList data={data} loading={false} error={null} />
    </MemoryRouter>,
  )
}

function baseItem(over: Partial<HrCannotRegisterEmployee> = {}): HrCannotRegisterEmployee {
  return {
    employeeId: 'e1',
    displayName: 'Anna And',
    orgId: 'org1',
    unitName: 'Vejledning',
    missingRecord: 'AGREEMENT_CODE',
    gapSince: '2025-09-01',
    daysSinceGapStart: 10,
    coveredFrom: null,
    ...over,
  }
}

function response(items: HrCannotRegisterEmployee[]): HrCannotRegisterResponse {
  return { today: '2025-09-11', count: items.length, oldestGapSince: items[0]?.gapSince ?? null, items }
}

describe('CannotRegisterList', () => {
  it('names the agreement code as the missing record and flags a genuine gap as needing action', () => {
    renderList(response([baseItem()]))
    expect(screen.getByTestId('list-cannot-register-missing-e1')).toHaveTextContent('Overenskomstkode')
    expect(screen.getByTestId('list-cannot-register-status-e1')).toHaveTextContent('Skal rettes')
  })

  it('names the employment profile as missing, not the agreement code, when that is the actual gap', () => {
    renderList(response([baseItem({ missingRecord: 'EMPLOYMENT_PROFILE' })]))
    const cell = screen.getByTestId('list-cannot-register-missing-e1')
    expect(cell).toHaveTextContent('Ansættelsesprofil')
    expect(cell).not.toHaveTextContent('Overenskomstkode')
  })

  it('names both records when both are missing', () => {
    renderList(response([baseItem({ missingRecord: 'BOTH' })]))
    expect(screen.getByTestId('list-cannot-register-missing-e1')).toHaveTextContent('Overenskomstkode og ansættelsesprofil')
  })

  it('falls back to the raw value for an unrecognised missingRecord rather than mislabeling it', () => {
    renderList(response([baseItem({ missingRecord: 'SOMETHING_NEW' })]))
    expect(screen.getByTestId('list-cannot-register-missing-e1')).toHaveTextContent('SOMETHING_NEW')
  })

  it('never tells HR a row is broken when a scheduled record will cover it again — it shows the scheduled date instead', () => {
    renderList(response([baseItem({ coveredFrom: '2025-11-01' })]))
    const status = screen.getByTestId('list-cannot-register-status-e1')
    expect(status).toHaveTextContent('Planlagt fra')
    expect(status).toHaveTextContent('1. november 2025')
    expect(status).not.toHaveTextContent('Skal rettes')
  })

  it('still flags a row as needing action when only ONE side of a BOTH gap has anything scheduled (coveredFrom stays null)', () => {
    // Matches the backend contract (HrFollowUpApprovalReadRepository.HrCannotRegisterItem):
    // CoveredFrom is non-null only once EVERY missing side has a scheduled row.
    renderList(response([baseItem({ missingRecord: 'BOTH', coveredFrom: null })]))
    expect(screen.getByTestId('list-cannot-register-status-e1')).toHaveTextContent('Skal rettes')
  })

  it('captions the list generically, not as an agreement-code-only problem', () => {
    renderList(response([baseItem()]))
    expect(
      screen.getByText('Medarbejdere uden en overenskomstkode eller ansættelsesprofil, der dækker i dag.'),
    ).toBeInTheDocument()
  })

  it('the empty state also reads generically, not as an agreement-code-only problem', () => {
    renderList(response([]))
    expect(screen.getByTestId('list-cannot-register-empty')).toHaveTextContent(
      'Ingen medarbejdere mangler en dækkende overenskomstkode eller ansættelsesprofil.',
    )
  })

  it('points the action note at both possible fixes and calls out that a scheduled row needs no action', () => {
    renderList(response([baseItem()]))
    const note = screen.getByTestId('list-cannot-register-action-note')
    expect(note).toHaveTextContent(/overenskomstkode eller ansættelsesprofil/i)
    expect(note).toHaveTextContent(/planlagt dækning/i)
  })

  // S148 / TASK-14852 — AC-Q268m. F. Red conditions: the note lacks the sentence on the base.
  it('the action note names the re-create', () => {
    renderList(response([baseItem()]))
    expect(screen.getByTestId('list-cannot-register-action-note')).toHaveTextContent(
      'En manglende ansættelsesprofil opretter du ved at åbne medarbejderen dér og vælge "Opret ny profil".',
    )
  })
})

// S153 [RED] P-9 (frontend): the tile "Ikke modtaget af løn" (C9). Rendered through the page and a mocked
// fetch, so no name the sprint creates is imported.
// Red conditions (on the base): the page has no `payroll-undelivered` tile and no route for it, so
// `list-payroll-undelivered` / `tile-payroll-undelivered` are not found
// ("Unable to find an element by: [data-testid=...]").
// Mutations: swap two reasons (the reason table); show a fixed "10" for a payout given up after one try.
vi.mock('../../../../contexts/AuthContext', () => ({
  useAuth: () => ({ role: 'LocalHR' }),
}))
vi.mock('../../../../components/ui/Toast', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../../../components/ui/Toast')>()
  return { ...actual, useToast: () => ({ toast: vi.fn() }) }
})

const REASONS = ['Afvist af løn', 'Fejl hos løn', 'Løn kunne ikke nås', 'Opgivet', 'Venter på at blive sendt']
const TODAY = '2025-09-09'

function undeliveredItem(over: Record<string, unknown>) {
  return {
    kind: 'EXPORT', employeeId: 'e1', displayName: 'Anna And', orgId: 'org1',
    year: 2025, month: 8, entitlementType: null, entitlementYear: null,
    waitingSince: '2025-09-03T10:00:00Z', daysWaiting: 6, attempts: 3,
    reason: 'REFUSED', missingPayCode: null, errorDetail: null,
    ...over,
  }
}

const payout = { kind: 'PAYOUT', year: null, month: null, entitlementType: 'VACATION', entitlementYear: 2024 }

/** Answers the C9 route with `items` (counts only for summary=true); every other tile gets an empty answer. */
function installPage(items: ReturnType<typeof undeliveredItem>[]) {
  const ok = (body: unknown) => ({ ok: true, status: 200, headers: new Headers(), json: async () => body, text: async () => JSON.stringify(body) })
  vi.stubGlobal('fetch', vi.fn(async (url: string) => {
    if (url.includes('/api/hr/follow-up/payroll-undelivered')) {
      return ok({
        today: TODAY, count: items.length, oldestAnchor: items.length ? '2025-09-03' : null,
        items: url.includes('summary=true') ? null : items,
      })
    }
    return ok(url.includes('/api/hr/backdate-worklist') ? [] : {})
  }))
  vi.stubGlobal('localStorage', { getItem: () => 'test-token', setItem: () => {}, removeItem: () => {} })
}

function renderOpfoelgning(path = '/admin/opfoelgning/payroll-undelivered') {
  return render(
    <MemoryRouter initialEntries={[path]}>
      <Routes>
        <Route path="/admin/opfoelgning" element={<OpfoelgningPage />} />
        <Route path="/admin/opfoelgning/:tile" element={<OpfoelgningPage />} />
      </Routes>
    </MemoryRouter>,
  )
}

/** The table row holding this text, once the list has loaded it. */
async function rowWith(text: string): Promise<HTMLElement> {
  const list = await screen.findByTestId('list-payroll-undelivered')
  return (await within(list).findByText(text)).closest('tr') as HTMLElement
}

/** Elements in the row whose whole text is, or matches, `text`. */
function wholeTexts(row: HTMLElement, text: string | RegExp) {
  return within(row).queryAllByText((_, el) => {
    const t = el?.textContent?.trim() ?? ''
    return typeof text === 'string' ? t === text : text.test(t)
  })
}

/** The number of tries, standing on its own: "1", "1 forsøg" or "Forsøg: 1". */
const tries = (n: number) => new RegExp(`^(Forsøg:?\\s*)?${n}(\\s*forsøg)?$`)

describe('Opfølgning — S153: the tile "Ikke modtaget af løn" (P-9)', () => {
  const messages = [
    undeliveredItem({}),
    undeliveredItem({ kind: 'CORRECTION', employeeId: 'e2', displayName: 'Bo Berg', reason: 'PAYROLL_FAULT', attempts: 4, daysWaiting: 5 }),
    undeliveredItem({ employeeId: 'e3', displayName: 'Carl Christ', reason: 'UNREACHABLE', attempts: 7, daysWaiting: 4 }),
    undeliveredItem({ employeeId: 'e4', displayName: 'Dora Dam', reason: null, attempts: 0, daysWaiting: 1 }),
    undeliveredItem({ ...payout, employeeId: 'e5', displayName: 'Erik Elm', reason: 'GIVEN_UP', attempts: 1, daysWaiting: 3 }),
  ]

  it('shows the title, the count and the oldest, and opens its list on click', async () => {
    installPage(messages)
    const user = userEvent.setup()
    renderOpfoelgning('/admin/opfoelgning')
    const tile = await screen.findByTestId('tile-payroll-undelivered')
    expect(tile).toHaveTextContent('Ikke modtaget af løn')
    await waitFor(() => expect(screen.getByTestId('tile-payroll-undelivered-count').textContent).toBe('5'))
    expect(screen.getByTestId('tile-payroll-undelivered-oldest').textContent).toBe('Ældste: 6 dage')
    await user.click(tile)
    expect(await rowWith('Anna And')).toBeInTheDocument()
  })

  it.each([
    { name: 'Anna And', reason: 'Afvist af løn', attempts: 3, waiting: '6 dage' },
    { name: 'Bo Berg', reason: 'Fejl hos løn', attempts: 4, waiting: '5 dage' },
    { name: 'Carl Christ', reason: 'Løn kunne ikke nås', attempts: 7, waiting: '4 dage' },
    { name: 'Dora Dam', reason: 'Venter på at blive sendt', attempts: null, waiting: '1 dag' },
    { name: 'Erik Elm', reason: 'Opgivet', attempts: 1, waiting: '3 dage' },
  ])('$name: the reason reads "$reason", with the tries beside it', async ({ name, reason, attempts, waiting }) => {
    installPage(messages)
    renderOpfoelgning()
    const row = await rowWith(name)

    expect(wholeTexts(row, reason).length).toBeGreaterThan(0)
    for (const other of REASONS.filter((r) => r !== reason)) expect(row).not.toHaveTextContent(other)
    if (attempts !== null) expect(wholeTexts(row, tries(attempts)).length).toBeGreaterThan(0)
    expect(row).toHaveTextContent(waiting)
  })

  it('a payout given up after one try shows 1, not the usual ten', async () => {
    installPage(messages)
    renderOpfoelgning()
    const row = await rowWith('Erik Elm')
    expect(wholeTexts(row, tries(1)).length).toBeGreaterThan(0)
    expect(wholeTexts(row, tries(10))).toHaveLength(0)
  })

  it('names the month of a message and the holiday year of a payout', async () => {
    installPage(messages)
    renderOpfoelgning()
    expect(await rowWith('Anna And')).toHaveTextContent(formatMonthLabel(2025, 8))
    expect(await rowWith('Erik Elm')).toHaveTextContent('2024')
  })

  it('shows the raw error only on the row whose answer has it, also for an event that could not be read', async () => {
    installPage([
      undeliveredItem({}),
      undeliveredItem({
        ...payout, employeeId: null, displayName: null, orgId: null, entitlementType: null, entitlementYear: null,
        reason: 'GIVEN_UP', attempts: 1, errorDetail: 'Event payload could not be deserialised',
      }),
    ])
    renderOpfoelgning()

    const unreadable = await rowWith('Opgivet')
    expect(unreadable).toHaveTextContent('Event payload could not be deserialised')
    const other = await rowWith('Anna And')
    expect(other).not.toHaveTextContent('Event payload could not be deserialised')
    expect(other).not.toHaveTextContent(/\bnull\b|undefined/)
  })

  it('heads the column "Periode" and names the kind of each row', async () => {
    installPage(messages)
    renderOpfoelgning()
    expect(wholeTexts(await rowWith('Anna And'), 'Måned').length).toBeGreaterThan(0)
    expect(wholeTexts(await rowWith('Bo Berg'), 'Rettelse').length).toBeGreaterThan(0)
    expect(wholeTexts(await rowWith('Erik Elm'), 'Udbetaling').length).toBeGreaterThan(0)
    expect(screen.getByRole('columnheader', { name: 'Periode' })).toBeInTheDocument()
  })

  it('names the holiday of a payout, særlige feriedage in the plural', async () => {
    installPage([
      undeliveredItem({ ...payout }),
      undeliveredItem({ ...payout, employeeId: 'e2', displayName: 'Bo Berg', entitlementType: 'SPECIAL_HOLIDAY' }),
    ])
    renderOpfoelgning()
    expect(wholeTexts(await rowWith('Anna And'), 'Ferie 2024').length).toBeGreaterThan(0)
    expect(wholeTexts(await rowWith('Bo Berg'), 'Særlige feriedage 2024').length).toBeGreaterThan(0)
  })

  it('says an unreadable row cannot be read, and shows the id where only the name is missing', async () => {
    installPage([
      undeliveredItem({
        ...payout, employeeId: null, displayName: null, orgId: null, entitlementType: null, entitlementYear: null,
        reason: 'GIVEN_UP', attempts: 1,
      }),
      undeliveredItem({ employeeId: 'e9', displayName: null }),
    ])
    renderOpfoelgning()
    const unreadable = await rowWith('Kan ikke læses')
    expect(wholeTexts(unreadable, '—').length).toBeGreaterThan(0)
    expect(await rowWith('e9')).toHaveTextContent('Afvist af løn')
  })

  it('says the tile is loading, not zero, while the read is out', async () => {
    installPage(messages)
    const answer = globalThis.fetch
    vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) =>
      url.includes('payroll-undelivered') ? new Promise<Response>(() => {}) : answer(url, init)))
    renderOpfoelgning('/admin/opfoelgning')
    expect((await screen.findByTestId('tile-payroll-undelivered-state')).textContent).toBe('Henter…')
    expect(screen.queryByTestId('tile-payroll-undelivered-count')).not.toBeInTheDocument()
    expect(screen.queryByTestId('tile-payroll-undelivered-oldest')).not.toBeInTheDocument()
  })

  it.each([403, 500])('says the tile could not be read, not zero, on a %i', async (status) => {
    installPage(messages)
    const answer = globalThis.fetch
    vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) =>
      url.includes('payroll-undelivered')
        ? ({ ok: false, status, headers: new Headers(), json: async () => ({}), text: async () => '' } as Response)
        : answer(url, init)))
    renderOpfoelgning('/admin/opfoelgning')
    await waitFor(() =>
      expect(screen.getByTestId('tile-payroll-undelivered-state').textContent).toBe('Kunne ikke hentes'))
    expect(screen.queryByTestId('tile-payroll-undelivered-count')).not.toBeInTheDocument()
    expect(screen.queryByTestId('tile-payroll-undelivered-oldest')).not.toBeInTheDocument()
  })

  it('never shows a negative age on the tile', async () => {
    installPage(messages)
    const answer = globalThis.fetch
    vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) =>
      url.includes('payroll-undelivered')
        ? ({
            ok: true, status: 200, headers: new Headers(),
            json: async () => ({ today: TODAY, count: 1, oldestAnchor: '2025-09-10', items: messages.slice(0, 1) }),
            text: async () => JSON.stringify({ today: TODAY, count: 1, oldestAnchor: '2025-09-10', items: messages.slice(0, 1) }),
          } as Response)
        : answer(url, init)))
    renderOpfoelgning('/admin/opfoelgning')
    expect((await screen.findByTestId('tile-payroll-undelivered-oldest')).textContent).toBe('Ældste: 0 dage')
  })

  it('says everything has been received when the list is empty', async () => {
    installPage([])
    renderOpfoelgning()
    const empty = await screen.findByTestId('list-payroll-undelivered-empty')
    expect(empty.textContent).toBe('Alle eksporterede måneder og rettelser er modtaget af løn.')
  })
})

// S153 Step 7a ruling 4: opening the list reads it again, tile and list together.
describe('Opfølgning — S153: opening the payroll list reads it again', () => {
  const respond = (status: number, items: ReturnType<typeof undeliveredItem>[]) => {
    const body = { today: TODAY, count: items.length, oldestAnchor: items.length ? '2025-09-03' : null, items }
    return { ok: status === 200, status, headers: new Headers(), json: async () => body, text: async () => JSON.stringify(body) } as Response
  }

  /** Each payroll read waits until the test answers it, so the order of the answers is the test's. */
  function installHeldReads() {
    installPage([])
    const other = globalThis.fetch
    const reads: ((response: Response) => void)[] = []
    vi.stubGlobal('fetch', vi.fn((url: string, init?: RequestInit) =>
      url.includes('payroll-undelivered')
        ? new Promise<Response>((resolve) => { reads.push(resolve) })
        : other(url, init)))
    return reads
  }

  const answer = (read: (response: Response) => void, status: number, items: ReturnType<typeof undeliveredItem>[] = []) =>
    act(async () => { read(respond(status, items)) })

  const tileCount = () => screen.queryByTestId('tile-payroll-undelivered-count')?.textContent

  it('shows a message queued after the page opened, on the tile and in the list', async () => {
    const reads = installHeldReads()
    const user = userEvent.setup()
    renderOpfoelgning('/admin/opfoelgning')
    await answer(reads[0], 200)
    expect(tileCount()).toBe('0')

    await user.click(screen.getByTestId('tile-payroll-undelivered'))
    expect(reads).toHaveLength(2)
    // The old answer must not stand as current while the new one is out.
    expect(screen.queryByTestId('list-payroll-undelivered-empty')).not.toBeInTheDocument()
    expect(screen.getByTestId('tile-payroll-undelivered-state').textContent).toBe('Henter…')

    await answer(reads[1], 200, [undeliveredItem({})])
    expect(tileCount()).toBe('1')
    expect(screen.getByTestId('list-payroll-undelivered')).toHaveTextContent('Anna And')
  })

  it('reads once when the page is opened on the list address', async () => {
    const reads = installHeldReads()
    renderOpfoelgning()
    await answer(reads[0], 200)
    expect(reads).toHaveLength(1)
    expect(tileCount()).toBe('0')
  })

  it('keeps the newer answer when an older one arrives after it', async () => {
    const reads = installHeldReads()
    const user = userEvent.setup()
    renderOpfoelgning('/admin/opfoelgning')
    await user.click(screen.getByTestId('tile-payroll-undelivered'))
    expect(reads).toHaveLength(2)

    await answer(reads[1], 200, [undeliveredItem({})])
    await answer(reads[0], 200)
    expect(tileCount()).toBe('1')
    expect(screen.getByTestId('list-payroll-undelivered')).toHaveTextContent('Anna And')
  })

  it('shows a failed re-read as a failure, not the old number', async () => {
    const reads = installHeldReads()
    const user = userEvent.setup()
    renderOpfoelgning('/admin/opfoelgning')
    await answer(reads[0], 200)

    await user.click(screen.getByTestId('tile-payroll-undelivered'))
    expect(reads).toHaveLength(2)
    await answer(reads[1], 500)

    expect(screen.getByTestId('tile-payroll-undelivered-state').textContent).toBe('Kunne ikke hentes')
    expect(tileCount()).toBeUndefined()
    expect(screen.getByTestId('list-payroll-undelivered-error')).toBeInTheDocument()
    expect(screen.queryByTestId('list-payroll-undelivered-empty')).not.toBeInTheDocument()
  })
})

// S153 [RED] P-9, a payout waiting for a pay code. In a block of its own: it goes if TASK-15314 is cut.
describe('Opfølgning — S153: a payout waiting for a pay code', () => {
  it('names the missing code in the reason, with the tries outside it', async () => {
    installPage([
      undeliveredItem({
        ...payout, displayName: 'Fie Falk', reason: 'WAITING_PAY_CODE', attempts: 2,
        missingPayCode: 'VACATION_PAYOUT AC OK24',
      }),
    ])
    renderOpfoelgning()
    const row = await rowWith('Fie Falk')

    expect(wholeTexts(row, 'Venter på lønkode: VACATION_PAYOUT AC OK24').length).toBeGreaterThan(0)
    expect(wholeTexts(row, tries(2)).length).toBeGreaterThan(0)
    for (const other of REASONS) expect(row).not.toHaveTextContent(other)
  })
})

// S156 RED, TASK-15601-T (A-3, HR): the month HR opens for a person who has left names its blank weekdays,
// over the real month read and a mocked network. The second person's month has none and shows no line.
// RED on the base: no such line ("Unable to find an element with the text: Tomme dage: 3., 4., 5. og 6. marts").
describe('LeaverFinalMonthList — the blank weekdays in an opened month (S156)', () => {
  const leaver = (employeeId: string, displayName: string) => ({
    employeeId, displayName, orgId: 'org1', year: 2026, month: 3,
    periodStatus: 'EMPLOYEE_APPROVED' as const, periodId: `per-${employeeId}`, periodVersion: 2,
    ageAnchor: '2026-04-10', daysPastAnchor: 4, deadlineSource: 'stored' as const,
    lastManagerDay: '2026-03-18', firstHrOnlyDay: '2026-03-19',
  })

  it('shows the line for the month with blank weekdays and none for the month without', async () => {
    vi.unstubAllGlobals()
    storeTestLogin()
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      const served = march({ approval: approval('EMPLOYEE_APPROVED', url.includes('/mette/') ? [3, 4, 5, 6] : []) })
      return { ok: true, status: 200, headers: new Headers(), json: async () => served, text: async () => JSON.stringify(served) }
    }))
    try {
      const data = {
        today: '2026-04-14', lookbackFloor: '2025-04-14', count: 2,
        items: [leaver('mette', 'Mette Leaver'), leaver('poul', 'Poul Leaver')],
      } as unknown as HrLeaverFinalMonthResponse
      renderWithCalendar('2026-04-14', (
        <MemoryRouter>
          <LeaverFinalMonthList data={data} loading={false} error={null} onResolved={() => {}} onStale={() => {}} />
        </MemoryRouter>
      ))
      const user = userEvent.setup()
      const grid = (who: string) => screen.getByTestId(`list-leaver-final-month-grid-${who}-2026-3`)
      await user.click(screen.getByTestId('list-leaver-final-month-open-mette-2026-3'))
      await user.click(screen.getByTestId('list-leaver-final-month-open-poul-2026-3'))
      await within(grid('poul')).findByRole('table')

      expect(await within(grid('mette')).findByText('Tomme dage: 3., 4., 5. og 6. marts')).toBeInTheDocument()
      expect(within(grid('poul')).queryByText(/^Tom(me)? dage?:/)).toBeNull()
    } finally {
      vi.unstubAllGlobals()
    }
  })
})
