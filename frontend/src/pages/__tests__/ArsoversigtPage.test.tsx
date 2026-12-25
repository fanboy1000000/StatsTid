// S65 / TASK-6503 — page-level vitest for ArsoversigtPage (Direction E
// Årsoversigt). Mocks useYearOverview with a contract-shaped payload (incl. the
// explicit SPECIAL_HOLIDAY / "Særlige feriedage" matrix entry) + useAuth + the
// router's useNavigate, so no AuthProvider or network is required.
//
// CRITICAL: every past/current/future + "Nu" classification is asserted against
// the MOCKED server `today` — never the client clock (server-today authority).
import { describe, it, expect, vi, beforeEach, beforeAll, afterEach, afterAll } from 'vitest'
import { screen, fireEvent, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import type { YearOverview } from '../../hooks/useYearOverview'
import { renderWithCalendar } from '../../test/renderWithCalendar'
import { forceTestTimeZone, restoreTestTimeZone } from '../../lib/__tests__/testTimeZone'

// ── useAuth: a fixed logged-in employee ──
vi.mock('../../contexts/AuthContext', () => ({
  useAuth: () => ({
    user: { employeeId: 'emp001', role: 'Employee' },
    role: 'Employee',
    orgId: 'STY01',
    agreementCode: 'AC',
    isAuthenticated: true,
    login: vi.fn(),
    logout: vi.fn(),
  }),
}))

// ── useNavigate spy (drill-in target assertions) ──
const mockNavigate = vi.fn()
vi.mock('react-router', async () => {
  const actual = await vi.importActual<typeof import('react-router')>('react-router')
  return { ...actual, useNavigate: () => mockNavigate }
})

// ── useYearOverview: mocked so each test injects an exact server-shape payload ──
const mockUseYearOverview = vi.fn()
vi.mock('../../hooks/useYearOverview', () => ({
  useYearOverview: (...args: unknown[]) => mockUseYearOverview(...args),
}))

// Imported AFTER the mocks are registered.
import { ArsoversigtPage } from '../ArsoversigtPage'

// ── Fixture: a 2026 overview with today = 2026-03-15 (March = current month) ──
// Jan/Feb = past (worked + signed diff), Mar = current (Nu, worked + diff),
// Apr..Dec = future (norm projected + diff "–"). Feb has a 0,5-day VACATION.
function makeOverview(overrides: Partial<YearOverview> = {}): YearOverview {
  const months = Array.from({ length: 12 }, (_, i) => {
    const monthOneBased = i + 1
    if (i <= 2) {
      // Jan, Feb, Mar — faktisk
      return { month: monthOneBased, workedHours: 150.2, normHours: 147.9, diff: i === 1 ? -3.5 : 2.3, creditedAbsenceHours: i === 1 ? 7.4 : 0 }
    }
    // Apr..Dec — future: diff null
    return { month: monthOneBased, workedHours: 0, normHours: 140, diff: null, creditedAbsenceHours: null }
  })

  return {
    employeeId: 'emp001',
    year: 2026,
    today: '2026-03-15',
    header: {
      employeeName: 'Anna Berg',
      agreementCode: 'AC',
      okVersion: 'OK26',
      weeklyNormHours: 37,
      // S123 — authoritative weekday norm (37 / 5 = 7,4 h per full day, full-time)
      // drives the days↔hours display model.
      fullDayNormHours: 7.4,
    },
    tiles: {
      flexBalance: 22.5,
      flexBalanceMonth: '2026-02',
      ferieRemaining: 22,
      ferieBasis: 'EARNED',
      ferieEarnedThrough: '2026-02-28',
      careDayRemaining: 1,
      seniorDayRemaining: 3,
      sickDaysYtd: 4,
      // S148 S0-2 (QUAL-236): the per-illness allowance replaces the yearly remainder.
      childSickDaysPerIllness: 3,
      childSickCallHomeDay: true,
      childSickEligible: true,
      seniorDayEligible: true,
    },
    months,
    vacationDebts: [],
    categories: [
      {
        type: 'VACATION',
        label: 'Ferie',
        // Feb afholdt = 0,5 day-equivalent; saldo drops by 0,5.
        saldo: [25, 24.5, 24.5, 24.5, 24.5, 24.5, 24.5, 24.5, 24.5, 24.5, 24.5, 24.5],
        afholdt: [0, 0.5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0],
        // Disposition (ADR-030 D9 as amended): amount expiring beyond the cap at Dec. > 0 → "Til udløb".
        expiring: 5,
        boundaryMonth: 12,
        // S120 mock re-anchoring: the spec category REQUIRES the nullable
        // `settlement` member (owner ruling #2 made even the empty-config
        // branch emit it) — null = unsettled; display-only this pass.
        settlement: null,
      },
      {
        type: 'SPECIAL_HOLIDAY',
        label: 'Særlige feriedage',
        saldo: [5, 5, 5, 5, 5, 5, 5, 5, 5, 5, 5, 5],
        afholdt: [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0],
        // cap-0 type: untaken særlige feriedage convert to godtgørelse → a POSITIVE expiring that
        // SHOWS at Dec under the "Til udbetaling" label (inverts the pre-amendment cap-0 ⇒ em-dash).
        expiring: 3,
        boundaryMonth: 12,
        settlement: null,
      },
      {
        type: 'CARE_DAY',
        label: 'Omsorgsdage',
        saldo: [2, 2, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1],
        afholdt: [0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0],
        expiring: 0,
        boundaryMonth: 12,
        settlement: null,
      },
      {
        type: 'SENIOR_DAY',
        label: 'Seniordage',
        saldo: [3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3],
        afholdt: [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0],
        expiring: 0,
        boundaryMonth: 12,
        settlement: null,
      },
    ],
    ...overrides,
  }
}

function overviewHook(data: YearOverview | null, loading = false, error: string | null = null) {
  return { data, loading, error, refetch: vi.fn() }
}

/** Locate a data row by its rowheader (<th scope="row">) label and return its
 * 12 month <td> cells (Jan..Dec). `occurrence` picks among duplicate labels
 * (e.g. the 4 "Saldo (rest)" rows). */
function rowCells(label: string, occurrence = 0): HTMLElement[] {
  const headers = screen.getAllByRole('rowheader', { name: label })
  const tr = headers[occurrence].closest('tr') as HTMLElement
  return within(tr).getAllByRole('cell')
}

// S143 / TASK-14304 — the page now seeds its initial year from the server-confirmed day
// (`useCalendarToday()`) rather than the browser clock, so every render needs the calendar
// context. `today` is a hand-written literal, arbitrary for tests that don't care what year the
// page opens on — the dedicated "server-today authority" block below is the one that cares.
function renderPage(today = '2026-03-15') {
  return renderWithCalendar(
    today,
    <MemoryRouter>
      <ArsoversigtPage />
    </MemoryRouter>,
  )
}

beforeEach(() => {
  mockUseYearOverview.mockReset()
  mockNavigate.mockReset()
})

describe('ArsoversigtPage — header + tiles', () => {
  it('renders the title with the server year and the identity/norm sub-line', () => {
    mockUseYearOverview.mockReturnValue(overviewHook(makeOverview()))
    renderPage()
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Årsoversigt 2026')
    expect(screen.getByText('Anna Berg · AC · Norm: 37 t/uge')).toBeInTheDocument()
  })

  it('renders the designed balance tiles with the new labels, hours-first flex and saldo sub-lines', () => {
    mockUseYearOverview.mockReturnValue(overviewHook(makeOverview()))
    renderPage()
    // Tile labels (some — Ferie/Omsorgsdage/Seniordage — also appear as matrix
    // group headers, so assert presence rather than uniqueness).
    const labels = ['Difference fra norm tid - år', 'Ferie', 'Omsorgsdage', 'Seniordage', 'Sygedage', 'Barns sygedag']
    for (const l of labels) expect(screen.getAllByText(l).length).toBeGreaterThanOrEqual(1)
    // Tile-only labels are unique. The Flex tile is renamed.
    expect(screen.getByText('Difference fra norm tid - år')).toBeInTheDocument()
    expect(screen.queryByText('Flex saldo')).not.toBeInTheDocument()
    expect(screen.getByText('Sygedage')).toBeInTheDocument()
    // Flex tile is hours-first: the raw over/under-norm hours (22,5) with the
    // day-equivalent (22,5 ÷ 7,4 ≈ 3) in parens.
    expect(screen.getByText('22,5 (3 dage)')).toBeInTheDocument()
    // S146 / TASK-14608 (AC-C9; kind F) — the sub-label names what the figure IS: a settled flex
    // balance and its month. The old "optjent overtid" (overtime earned) sat on a FLEX figure — that
    // flex-versus-overtime confusion is retired. (This replaces the retired S123 pin on that text.)
    expect(screen.getByText('afregnet flexsaldo pr. februar 2026')).toBeInTheDocument()
    expect(screen.queryByText('optjent overtid')).not.toBeInTheDocument()
    // No 7th tile — Særlige feriedage appears ONLY as a matrix group header.
    expect(screen.getAllByText('Særlige feriedage')).toHaveLength(1)
    // rest → saldo EVERYWHERE: no 'rest' remains; 'saldo' subs on Omsorgsdage +
    // Seniordage = 2 (Ferie says what its figure is, S156 C-11).
    // S148 S0-2 (QUAL-236): Barns sygedag is a per-illness allowance, no longer a saldo (4 → 3).
    expect(screen.queryByText('rest')).not.toBeInTheDocument()
    expect(screen.getAllByText('saldo')).toHaveLength(2)
  })

  it('OMITS the Seniordage + Barns-sygedag tiles (and the Seniordage grid group) entirely for an ineligible employee', () => {
    // Owner OQ-1: show NOTHING for an ineligible entitlement — no tile, no grid
    // row, no em-dash placeholder. (The backend also excludes the SENIOR_DAY
    // category; here the SENIOR_DAY category is left in the fixture to prove the
    // FE's defensive filter drops it when senior-ineligible.)
    const ineligible = makeOverview()
    ineligible.tiles = {
      ...ineligible.tiles,
      seniorDayEligible: false,
      seniorDayRemaining: null,
      childSickEligible: false,
      // S148 S0-2 (QUAL-236)
      childSickDaysPerIllness: null,
      childSickCallHomeDay: false,
    }
    mockUseYearOverview.mockReturnValue(overviewHook(ineligible))
    renderPage()
    // Neither entitlement appears anywhere (tile OR grid group).
    expect(screen.queryByText('Seniordage')).not.toBeInTheDocument()
    expect(screen.queryByText('Barns sygedag')).not.toBeInTheDocument()
    // Eligible entitlements still render (Omsorgsdage as tile + grid group).
    expect(screen.getAllByText('Omsorgsdage').length).toBeGreaterThanOrEqual(1)
    expect(screen.getByText('Sygedage')).toBeInTheDocument()
  })
})

// S156 / 15603 (C-11): the labels say when each number counts to.
describe('ArsoversigtPage — vacation labels (S156 C-11)', () => {
  const TILE = 'Optjent til og med 28. februar plus overført, minus al registreret ferie'
  const ferieTile = () =>
    screen.getAllByText('Ferie').find((e) => e.tagName === 'P')!.parentElement as HTMLElement

  /** The overview with the Ferie tile at -12,92 days: 2,08 earned - 15 registered. */
  function overdrawn(fullDayNormHours: number | null): YearOverview {
    const ov = makeOverview()
    ov.tiles = { ...ov.tiles, ferieRemaining: -12.92 }
    ov.header = { ...ov.header, fullDayNormHours }
    return ov
  }

  it('the Ferie tile says what its figure is, and no other tile does', () => {
    mockUseYearOverview.mockReturnValue(overviewHook(makeOverview()))
    renderPage()
    expect(within(ferieTile()).getByText(TILE)).toBeInTheDocument()
    expect(screen.getAllByText(TILE)).toHaveLength(1)
  })

  it('a tile at -12,92 days shows its minus, in hours and in days', () => {
    // -12,92 x 7,4 = -95,608 -> -95,6 t; -12,92 -> -12,9 dage
    mockUseYearOverview.mockReturnValue(overviewHook(overdrawn(7.4)))
    renderPage()
    expect(ferieTile().textContent).toContain('-95,6 t (-12,9 dage)')
  })

  it('a tile at -12,92 days with no norm shows its minus in days', () => {
    mockUseYearOverview.mockReturnValue(overviewHook(overdrawn(null)))
    renderPage()
    expect(ferieTile().textContent).toContain('-12,9 dage')
  })

  const NOTHING = 'Intet optjent i ferieåret indtil nu. Tallet er overført ferie minus al registreret ferie'
  type Tiles = YearOverview['tiles']

  function tileSub(tiles: Partial<Tiles>): string {
    const ov = makeOverview()
    ov.tiles = { ...ov.tiles, ...tiles }
    mockUseYearOverview.mockReturnValue(overviewHook(ov))
    renderPage()
    return ferieTile().lastElementChild!.textContent ?? ''
  }

  it.each<[string, Partial<Tiles>, string]>([
    ['earned to a month end', { ferieBasis: 'EARNED', ferieEarnedThrough: '2026-09-30' },
      'Optjent til og med 30. september plus overført, minus al registreret ferie'],
    ['earned to the date read, after the last employed day', { ferieBasis: 'EARNED', ferieEarnedThrough: '2026-10-25' },
      'Optjent til og med 25. oktober plus overført, minus al registreret ferie'],
    ['the first of a month', { ferieBasis: 'EARNED', ferieEarnedThrough: '2027-01-01' },
      'Optjent til og med 1. januar plus overført, minus al registreret ferie'],
    ['nothing earned', { ferieBasis: 'EARNED', ferieEarnedThrough: null }, NOTHING],
    ['the whole year at once', { ferieBasis: 'FULL_YEAR', ferieEarnedThrough: null },
      'Hele årets ferie plus overført, minus al registreret ferie'],
    ['settled', { ferieBasis: 'SETTLED', ferieEarnedThrough: null }, 'Ferieåret er afregnet'],
    ['under review', { ferieBasis: 'UNDER_REVIEW', ferieEarnedThrough: null }, 'Ferieåret er under afregning'],
    ['no configuration', { ferieRemaining: null, ferieBasis: null, ferieEarnedThrough: null }, ''],
  ])('the Ferie tile text: %s', (_case, tiles, expected) => {
    expect(tileSub(tiles)).toBe(expected)
  })

  it.each<[string, Partial<Tiles>]>([
    ['a basis this page does not know', { ferieBasis: 'SOMETHING_NEW' as Tiles['ferieBasis'] }],
    ['a number with no basis', { ferieBasis: null, ferieEarnedThrough: null }],
    ['a date that is not a date', { ferieBasis: 'EARNED', ferieEarnedThrough: '2026-13-01' }],
  ])('claims nothing about what was earned for %s, and still shows the number', (_case, tiles) => {
    expect(tileSub(tiles)).toBe('')
    expect(ferieTile().textContent).toContain('162,8 t (22 dage)')
  })

  it('every Saldo row of the yearly table says "ved månedens udgang", and no other row does', () => {
    mockUseYearOverview.mockReturnValue(overviewHook(makeOverview()))
    renderPage()
    expect(screen.getAllByRole('rowheader', { name: 'Saldo ved månedens udgang' })).toHaveLength(4)
    expect(screen.getAllByText('ved månedens udgang')).toHaveLength(4)
  })
})

describe('ArsoversigtPage — matrix structure', () => {
  it('renders 5 category groups and a 13-column header (label + 12 months)', () => {
    mockUseYearOverview.mockReturnValue(overviewHook(makeOverview()))
    renderPage()
    // Group header rows (Arbejdstid/Ferie/Omsorgsdage/Seniordage also appear as
    // tile labels; Særlige feriedage is matrix-only → all assert presence).
    for (const g of ['Arbejdstid', 'Ferie', 'Særlige feriedage', 'Omsorgsdage', 'Seniordage']) {
      expect(screen.getAllByText(g).length).toBeGreaterThanOrEqual(1)
    }
    // Header: the year label cell + 12 month columns = 13 <th scope="col">.
    const headerCells = screen.getAllByRole('columnheader')
    expect(headerCells).toHaveLength(13)
    // Sub-rows present for a leave group. The "Saldo (rest)" header is now "Saldo".
    expect(screen.getAllByText('Saldo').length).toBe(4) // Ferie, Særlige feriedage, Oms, Senior
    expect(screen.queryByText('Saldo (rest)')).not.toBeInTheDocument()
    expect(screen.getAllByText('Afholdt').length).toBe(4)
    // Disposition row label keys off type: SPECIAL_HOLIDAY → "Til udbetaling" (godtgørelse),
    // every other leave type → "Til udløb" (lapses). The old "Kan overføres" is gone.
    expect(screen.getAllByText('Til udløb').length).toBe(3) // Ferie, Oms, Senior
    expect(screen.getAllByText('Til udbetaling').length).toBe(1) // Særlige feriedage
    expect(screen.queryByText('Kan overføres')).not.toBeInTheDocument()
    expect(screen.getByText('Diff. fra norm')).toBeInTheDocument()
  })

  it('highlights the current month ("Nu") derived from the MOCKED server today (March)', () => {
    mockUseYearOverview.mockReturnValue(overviewHook(makeOverview()))
    renderPage()
    // "Nu" tag is rendered exactly once, above the March header.
    const nuTags = screen.getAllByText('Nu')
    expect(nuTags).toHaveLength(1)
    // The March column header carries it.
    const marHeader = screen.getByRole('columnheader', { name: /Mar/ })
    expect(within(marHeader).getByText('Nu')).toBeInTheDocument()
  })

  it('shows NO highlight when viewing a year other than the server-today year', () => {
    // today is 2026-03-15 but the payload is for 2025 → no current-month in view.
    const otherYear = makeOverview({ year: 2025 })
    mockUseYearOverview.mockReturnValue(overviewHook(otherYear))
    renderPage()
    expect(screen.queryByText('Nu')).not.toBeInTheDocument()
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Årsoversigt 2025')
  })
})

describe('ArsoversigtPage — cell rules (server-today authority)', () => {
  it('Arbejdstid shows workedHours for past/current and projected normHours for future; diff "–" for future', () => {
    mockUseYearOverview.mockReturnValue(overviewHook(makeOverview()))
    renderPage()
    const arbCells = rowCells('Arbejdstid')
    // Jan (past) + Mar (current) → workedHours 150,2.
    expect(arbCells[0]).toHaveTextContent('150,2')
    expect(arbCells[2]).toHaveTextContent('150,2')
    // Apr (future) → projected norm 140 (NOT worked 0).
    expect(arbCells[3]).toHaveTextContent('140')

    const diffCells = rowCells('Diff. fra norm')
    // Jan diff +2,3 (positive), Feb -3,5 (negative), Apr (future) → em-dash.
    expect(diffCells[0]).toHaveTextContent('+2,3')
    expect(diffCells[1]).toHaveTextContent('-3,5')
    expect(diffCells[3]).toHaveTextContent('–')
  })

  it('renders the half-day VACATION afholdt + saldo hours-first (hours on top, days stacked below)', () => {
    mockUseYearOverview.mockReturnValue(overviewHook(makeOverview()))
    renderPage()
    // VACATION is hours-first and now STACKS (S123 owner polish): the hours on the
    // top line, the day-equivalent below in a smaller font — two separate spans,
    // no longer the inline "H (D dage)" string.
    // Feb afholdt 0,5 day → 0,5 × 7,4 = 3,7 t on top, "0,5 dage" below.
    const afholdtFeb = rowCells('Afholdt', 0)[1] // VACATION afholdt, Feb (index 1)
    expect(within(afholdtFeb).getByText('3,7')).toBeInTheDocument()
    expect(within(afholdtFeb).getByText('0,5 dage')).toBeInTheDocument()
    // Post half-day saldo 24,5 days → 24,5 × 7,4 = 181,3 t, "24,5 dage" below.
    const saldoFeb = rowCells('Saldo ved månedens udgang', 0)[1] // VACATION saldo, Feb (index 1)
    expect(within(saldoFeb).getByText('181,3')).toBeInTheDocument()
    expect(within(saldoFeb).getByText('24,5 dage')).toBeInTheDocument()
  })

  it('renders normHours: null months as an em-dash', () => {
    const ov = makeOverview()
    // Make Apr a null-norm future month.
    ov.months[3] = { month: 4, workedHours: 0, normHours: null, diff: null, creditedAbsenceHours: null }
    mockUseYearOverview.mockReturnValue(overviewHook(ov))
    renderPage()
    const arbCells = rowCells('Arbejdstid')
    expect(arbCells[3]).toHaveTextContent('–')
  })

  it('renders the disposition ("Til udløb") ONLY at the boundaryMonth (Dec) in info styling; em-dash elsewhere', () => {
    mockUseYearOverview.mockReturnValue(overviewHook(makeOverview()))
    renderPage()
    // The Ferie disposition row is labelled "Til udløb" (VACATION lapses); 1st such row
    // (occurrence 0): Dec cell = expiring 5 days, hours-first → "37 (5 dage)" (5 × 7,4).
    const cells = rowCells('Til udløb', 0)
    // Dec (index 11): expiring 5 days, hours-first → "37" on top, "5 dage" below (5 × 7,4).
    expect(within(cells[11]).getByText('37')).toBeInTheDocument()
    expect(within(cells[11]).getByText('5 dage')).toBeInTheDocument()
    // info styling class applied to the Dec cell.
    expect(cells[11].className).toMatch(/keep/)
    // Jan..Nov are em-dashes (disposition shown only in December).
    expect(cells[0]).toHaveTextContent('–')
    expect(cells[5]).toHaveTextContent('–')
  })

  it('SHOWS a cap-0 godtgørelse type (Særlige feriedage) at December under "Til udbetaling" (D9 amended inversion)', () => {
    mockUseYearOverview.mockReturnValue(overviewHook(makeOverview()))
    renderPage()
    // Særlige feriedage's disposition row is labelled "Til udbetaling" (untaken særlige
    // feriedage convert to the 2½% godtgørelse — money, not loss). Pre-amendment a cap-0
    // type rendered an em-dash even at December; now a positive expiring (3) SHOWS.
    const cells = rowCells('Til udbetaling', 0)
    // SPECIAL_HOLIDAY is days-only → expiring 3 renders "3 dage" (no hours).
    expect(cells[11]).toHaveTextContent('3 dage') // Dec shows the godtgørelse-bound days
    expect(cells[11].className).toMatch(/keep/)
    // Other months remain em-dashes (disposition shown only in December).
    expect(cells[0]).toHaveTextContent('–')
  })

  it('renders an all-null saldo (no-config graceful row) as em-dashes without crashing, rest intact', () => {
    // The endpoint's graceful empty-config branch (no entitlement config under the
    // employee's agreement/OK — e.g. AC_RESEARCH/AC_TEACHING) emits saldo as an
    // ALL-null 12-element array (C# `new decimal?[12]`), afholdt all-zero,
    // expiring 0. A null saldo cell must render the em-dash (NOT crash on
    // formatDanishNumber(null)).
    const ov = makeOverview()
    // Make the FIRST leave group (Ferie / VACATION, occurrence 0) the graceful shape.
    ov.categories[0] = {
      type: 'VACATION',
      label: 'Ferie',
      saldo: Array.from({ length: 12 }, () => null),
      afholdt: Array.from({ length: 12 }, () => 0),
      expiring: 0,
      boundaryMonth: 12,
      settlement: null,
    }
    mockUseYearOverview.mockReturnValue(overviewHook(ov))
    // Must not throw while rendering.
    expect(() => renderPage()).not.toThrow()
    // The page rendered (heading present).
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Årsoversigt 2026')
    // The graceful group's Saldo row (occurrence 0): all 12 cells are em-dashes.
    const nullSaldoCells = rowCells('Saldo ved månedens udgang', 0)
    expect(nullSaldoCells).toHaveLength(12)
    for (const cell of nullSaldoCells) expect(cell).toHaveTextContent('–')
    // Rest of the matrix intact: the CARE_DAY group (occurrence 2, days-only)
    // still shows a real saldo value ("2 dage" in Jan/Feb per the fixture).
    const careSaldoCells = rowCells('Saldo ved månedens udgang', 2)
    expect(careSaldoCells[0]).toHaveTextContent('2 dage')
    // Arbejdstid row still renders its worked hours (matrix structure preserved).
    const arbCells = rowCells('Arbejdstid')
    expect(arbCells[0]).toHaveTextContent('150,2')
  })
})

// S155 / 15507 (K6): the hours counted for absence and customary days have a row of their own.
describe('ArsoversigtPage — the "Fravær medregnet" row', () => {
  /** Jan..Mar are past/current in the fixture; each gets its own counted figure. */
  function withCredited(...values: (number | null)[]): YearOverview {
    const ov = makeOverview()
    values.forEach((creditedAbsenceHours, i) => {
      ov.months[i] = { ...ov.months[i], creditedAbsenceHours }
    })
    return ov
  }

  it('sits between "Arbejdstid" and "Diff. fra norm"', () => {
    mockUseYearOverview.mockReturnValue(overviewHook(makeOverview()))
    renderPage()
    const labels = screen.getAllByRole('rowheader').map((h) => h.textContent)
    expect(labels.slice(0, 3)).toEqual(['Arbejdstid', 'Fravær medregnet', 'Diff. fra norm'])
  })

  it('shows the counted hours in the number format of its neighbour rows', () => {
    mockUseYearOverview.mockReturnValue(overviewHook(withCredited(111, 14.75, 7.4)))
    renderPage()
    const cells = rowCells('Fravær medregnet')
    expect(cells).toHaveLength(12)
    expect(cells[0].textContent).toBe('111')
    expect(cells[1].textContent).toBe('14,8')
    expect(cells[2].textContent).toBe('7,4')
  })

  it('shows 0 as a number, not as a dash', () => {
    mockUseYearOverview.mockReturnValue(overviewHook(withCredited(0)))
    renderPage()
    expect(rowCells('Fravær medregnet')[0].textContent).toBe('0')
  })

  it('shows "–" for null: a future month, and a past month withheld from a leader (not sent)', () => {
    const ov = makeOverview()
    // The server's shape for a leader on a month that is not sent: hours, but neither figure.
    ov.months[1] = { ...ov.months[1], diff: null, creditedAbsenceHours: null }
    mockUseYearOverview.mockReturnValue(overviewHook(ov))
    renderPage()
    const cells = rowCells('Fravær medregnet')
    expect(cells[1].textContent).toBe('–')
    expect(cells[3].textContent).toBe('–')
    expect(rowCells('Diff. fra norm')[1].textContent).toBe('–')
  })
})

describe('ArsoversigtPage — days/hours display model (S123)', () => {
  // The >0 guard: ComputeWeekdayNormAtAsync returns null (ANNUAL_ACTIVITY/no-
  // profile) OR 0 (0% part-time). Both must skip the days↔hours conversion and
  // render the native unit only, with NO parenthetical (no divide-by-zero).
  it.each([
    ['null (ANNUAL_ACTIVITY / no-profile)', null],
    ['0 (0% part-time — divide-by-zero guard)', 0],
  ])('fullDayNormHours %s → days-only balances, hours-only flex, no parens', (_label, normValue) => {
    const ov = makeOverview()
    ov.header = { ...ov.header, fullDayNormHours: normValue as number | null }
    mockUseYearOverview.mockReturnValue(overviewHook(ov))
    renderPage()
    // VACATION grid saldo (hours-first) falls back to days-only: Jan 25 → "25 dage".
    const saldoCells = rowCells('Saldo ved månedens udgang', 0)
    expect(saldoCells[0]).toHaveTextContent('25 dage')
    expect(saldoCells[0].textContent).not.toContain('(') // no hours parenthetical
    // Flex tile stays hours-only ("22,5") — the hours-first "(… dage)" form is gone.
    expect(screen.getByText('22,5')).toBeInTheDocument()
    expect(screen.queryByText('22,5 (3 dage)')).not.toBeInTheDocument()
  })

  it('S146: no settled month -> the flex tile says "ingen afregnet måned" (no number, no em dash)', () => {
    const ov = makeOverview()
    ov.tiles = { ...ov.tiles, flexBalance: null, flexBalanceMonth: null }
    mockUseYearOverview.mockReturnValue(overviewHook(ov))
    renderPage()
    expect(screen.getByText('ingen afregnet måned')).toBeInTheDocument()
    expect(screen.queryByText('22,5 (3 dage)')).not.toBeInTheDocument()
    expect(screen.getByText('afregnet flexsaldo')).toBeInTheDocument()
  })

  it('renders the flex tile hours-first with a SIGNED day-equivalent (-162,8 → -22 dage)', () => {
    const ov = makeOverview()
    ov.tiles = { ...ov.tiles, flexBalance: -162.8 }
    mockUseYearOverview.mockReturnValue(overviewHook(ov))
    renderPage()
    // -162,8 t ÷ 7,4 = -22 days; the sign is preserved on both the hours and the days.
    expect(screen.getByText('-162,8 (-22 dage)')).toBeInTheDocument()
  })
})

describe('ArsoversigtPage — interactions', () => {
  it('year switcher refetches by re-rendering the hook with the new year', () => {
    mockUseYearOverview.mockReturnValue(overviewHook(makeOverview()))
    renderPage()
    // Capture the seed year from the initial hook invocation (client-clock seed).
    const initialCalls = mockUseYearOverview.mock.calls
    const seedYear = initialCalls[initialCalls.length - 1]?.[1] as number
    mockUseYearOverview.mockClear()
    fireEvent.click(screen.getByRole('button', { name: 'Forrige år' }))
    // After clicking ←, the hook is re-invoked with exactly seedYear − 1.
    const calls = mockUseYearOverview.mock.calls
    const lastArgs = calls[calls.length - 1]
    expect(lastArgs?.[0]).toBe('emp001')
    expect(lastArgs?.[1]).toBe(seedYear - 1)
    // And → moves forward again: back to the seed year.
    fireEvent.click(screen.getByRole('button', { name: 'Næste år' }))
    const callsAfterNext = mockUseYearOverview.mock.calls
    expect(callsAfterNext[callsAfterNext.length - 1]?.[1]).toBe(seedYear)
  })

  it('drills into a month: clicking a month header navigates to /tid/registrering?year&month', () => {
    mockUseYearOverview.mockReturnValue(overviewHook(makeOverview()))
    renderPage()
    fireEvent.click(screen.getByRole('button', { name: /Gå til Mar 2026/ }))
    expect(mockNavigate).toHaveBeenCalledWith('/tid/registrering?year=2026&month=3')
  })

  it('drill-in anchors to the DISPLAYED year (data.year), not the switched `year` state, after a failed year switch', () => {
    // Stale-guard semantics: a year switch that FAILS keeps the last good `data`
    // (still 2026) while the `year` state advances. The referentially-stable mock
    // models exactly that — it returns the SAME 2026 payload regardless of the
    // year argument, now WITH an error set (the failed fetch). The displayed
    // matrix is therefore 2026's; clicking a month must drill into 2026, NOT the
    // newly-selected 2025, so the row the user sees matches the row they land on.
    mockUseYearOverview.mockReturnValue(overviewHook(makeOverview(), false, 'HTTP 500'))
    renderPage()
    // Switch the year backwards (the `year` state becomes seed − 1); the mock
    // keeps serving the 2026 payload, so data.year stays 2026.
    fireEvent.click(screen.getByRole('button', { name: 'Forrige år' }))
    // The displayed year is still 2026 (heading + label both read data.year).
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Årsoversigt 2026')
    // Click March → must navigate to year=2026 (data.year), NOT the switched state.
    fireEvent.click(screen.getByRole('button', { name: /Gå til Mar 2026/ }))
    expect(mockNavigate).toHaveBeenCalledWith('/tid/registrering?year=2026&month=3')
    expect(mockNavigate).not.toHaveBeenCalledWith(
      expect.stringContaining('year=2025'),
    )
  })
})

describe('ArsoversigtPage — states', () => {
  it('renders the loading spinner while the first fetch is in flight', () => {
    mockUseYearOverview.mockReturnValue(overviewHook(null, true))
    renderPage()
    expect(screen.getByText('Indlæser årsoversigt…')).toBeInTheDocument()
  })

  it('renders an error card when the fetch fails with no data', () => {
    mockUseYearOverview.mockReturnValue(overviewHook(null, false, 'HTTP 500'))
    renderPage()
    expect(screen.getByText(/Kunne ikke indlæse årsoversigt/)).toBeInTheDocument()
  })

  it('shows a stale-data banner naming BOTH years when a switch fails but data is present', () => {
    // error set AND data present → the page keeps the last good matrix (2026) and
    // surfaces a soft warning instead of swallowing the failure. The message must
    // name the FAILED year (the `year` state) and the DISPLAYED year (data.year).
    mockUseYearOverview.mockReturnValue(overviewHook(makeOverview(), false, 'HTTP 500'))
    renderPage()
    // Capture the client-seeded `year` from the hook's last call, then switch
    // backwards so the failed year (seed − 1) is deterministic and ≠ data.year.
    const calls = mockUseYearOverview.mock.calls
    const seedYear = calls[calls.length - 1]?.[1] as number
    fireEvent.click(screen.getByRole('button', { name: 'Forrige år' }))
    const failedYear = seedYear - 1
    // Banner present (role=alert) and names both years.
    const banner = screen.getByRole('alert')
    expect(banner).toHaveTextContent(`Kunne ikke indlæse ${failedYear}`)
    expect(banner).toHaveTextContent('viser 2026') // data.year, still displayed
    // The matrix below is intact (Arbejdstid worked-hours still rendered).
    expect(rowCells('Arbejdstid')[0]).toHaveTextContent('150,2')
  })

  it('shows NO stale-data banner when there is no error', () => {
    mockUseYearOverview.mockReturnValue(overviewHook(makeOverview(), false, null))
    renderPage()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    expect(screen.queryByText(/Kunne ikke indlæse 20/)).not.toBeInTheDocument()
  })
})

// ── Server-today authority (S143 / TASK-14304) ───────────────────────────────
// This page's YEAR SWITCHER already read the server `today` (`data.today`, since S65) to classify
// past/current/future months — that part is correct and untouched. What it still got from the
// DEVICE clock was the INITIAL year to open on, seeded via `new Date().getFullYear()`. Owner
// ruling OQ-1a/1b made the server the authority there too, via `useCalendarToday()`
// (`contexts/CalendarContext.tsx`) — a bootstrap read, because this screen must ask the server
// for A year before it can answer "what year is it." The two facts below force the device onto a
// time zone AND instant that disagree with the confirmed day on the calendar year, so the two
// clocks are provably in conflict, and assert the FIRST call into `useYearOverview` carries the
// server's year, never the device's.
describe('ArsoversigtPage — server-today authority, initial year seed (S143 / TASK-14304)', () => {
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
    // `toFake: ['Date']` only, mirroring `useEditPerson.test.tsx`'s S142 regression-guard block —
    // only `new Date()` reads the pinned instant.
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

  it('seeds the initial year from the SERVER day (2026), not the device day (2025), when the two disagree', () => {
    mockUseYearOverview.mockReturnValue(overviewHook(makeOverview({ year: 2026, today: '2026-01-01' })))
    renderPage('2026-01-01')
    // The FIRST invocation of useYearOverview(employeeId, year) is what the seed produced —
    // LITERAL 2026, not a re-derivation, and NOT 2025 (what `new Date().getFullYear()` would have
    // read on this device at this instant, pre-migration).
    const firstCall = mockUseYearOverview.mock.calls[0]
    expect(firstCall?.[0]).toBe('emp001')
    expect(firstCall?.[1]).toBe(2026)
  })
})

// S157 / 15711 (ruling 81; plan contract K9): where vacation days are owed, the page says so.
describe('ArsoversigtPage — a debt of vacation days (S157 ruling 81)', () => {
  /** A closed vacation year as the server answers for it: a debt has 0 about to lapse. */
  function closedYear(daysOwed: number, ferieRemaining: number, expiring = 0): YearOverview {
    const ov = makeOverview()
    ov.tiles = { ...ov.tiles, ferieRemaining }
    ov.categories[0] = {
      ...ov.categories[0],
      expiring,
      settlement: {
        state: daysOwed > 0 ? 'PENDING_REVIEW' : 'SETTLED',
        transferDays: 0,
        payoutDays: 0,
        forfeitDays: expiring,
        forfeitPending: false,
        reviewDisposition: null,
        claimDispositionDays: null,
        daysOwed,
      },
    }
    return ov
  }

  function show(data: YearOverview) {
    mockUseYearOverview.mockReturnValue(overviewHook(data))
    renderPage()
    return rowCells('Til udløb', 0) // the vacation group's row
  }

  // 10 earned + 1 carried in - 13 used = -2
  it('a debt of 2 days reads "Skylder 2 dage" in the December column, and the other months keep the dash', () => {
    const cells = show(closedYear(2, -2))
    expect(cells[11]).toHaveTextContent(/^Skylder 2 dage$/)
    for (const cell of cells.slice(0, 11)) expect(cell).toHaveTextContent(/^–$/)
  })

  // 10 earned + 1 carried in - 12 used = -1
  it('a debt of 1 day reads "Skylder 1 dag"', () => {
    expect(show(closedYear(1, -1))[11]).toHaveTextContent(/^Skylder 1 dag$/)
  })

  // 10 earned + 1 carried in - 13,5 used = -2,5
  it('a debt of 2,5 days is written with a comma', () => {
    expect(show(closedYear(2.5, -2.5))[11]).toHaveTextContent(/^Skylder 2,5 dage$/)
  })

  // The figure HR settles has two decimals: it is not rounded further.
  it.each([
    [2.92, 'Skylder 2,92 dage'],
    [0.96, 'Skylder 0,96 dage'],
    [2.95, 'Skylder 2,95 dage'],
  ])('a debt of %s days reads "%s"', (days, text) => {
    expect(show(closedYear(days, -days))[11].textContent).toBe(text)
  })

  // 2,08 earned - 2,12 used = -0,04; one decimal would read "0"
  it('a debt too small for one decimal is not written as 0', () => {
    expect(show(closedYear(0.04, -0.04))[11]).toHaveTextContent(/^Skylder 0,04 dage$/)
  })

  // The vacation year 2025/26 ends in the December of the year shown, 2026.
  it.each([
    ['GIVEN_UP', /^–$/],
    ['CLAIMED', /^Skylder 2 dage$/],
  ] as const)('a debt HR has decided as %s: the December column', (state, expected) => {
    const ov = closedYear(2, -2)
    ov.vacationDebts = [{ entitlementYear: 2025, state, daysOwed: 2, decidedOn: '2026-11-05' }]
    expect(show(ov)[11]).toHaveTextContent(expected)
  })

  it('a settled year without a debt keeps the dash', () => {
    const cells = show(closedYear(0, 0))
    expect(cells[11]).toHaveTextContent(/^–$/)
    expect(screen.queryByText(/Skyld/)).not.toBeInTheDocument()
  })

  it('a year with days about to lapse and no debt shows them as before', () => {
    // 5 days x 7,4 = 37 t
    const cells = show(closedYear(0, 0, 5))
    expect(within(cells[11]).getByText('37')).toBeInTheDocument()
    expect(within(cells[11]).getByText('5 dage')).toBeInTheDocument()
    expect(screen.queryByText(/Skyld/)).not.toBeInTheDocument()
  })
})
