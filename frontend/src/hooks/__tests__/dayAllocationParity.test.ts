/// <reference types="vite/client" />
// S150 / TASK-15005, TASK-15052 — AC-0.10, AC-2.16, AC-2.17, AC-2.18: one shared table of worked days,
// `tests/StatsTid.Tests.Unit/TestData/day-allocation-cases.json` (schema 1), is allocated by the
// engine (DayAllocationCaseTableTests), by the Backend's vacation counter (QuotaUseCaseTableTests)
// and, here, by the Skema screen's day total (`computeDayDiffs`, with the paid custom's credit from
// `computeCustomCredits`). Each row must give the same day difference on all three sides, so a change
// to one side and not the other turns a test red.
//
// The screen reads the day's worked hours from clock periods only. A row with `workedIntervals`
// feeds them as given; a row with only `workedEntries` feeds one period from 00:00 of the same
// length (every such row today is a whole number of hours). A row's served day is its planned hours,
// its norm (the optional `norm`, default the planned hours), its custom's own hours, its closure flag,
// its flex membership and its daily flex credit cap (the optional `flexDailyCreditCapHours`, default
// none; R-5a-144 items 3 and 6). The screen's day difference is the worked hours counted toward flex
// (at most the cap on a flex-scheme day) + the custom's credit + the credited absence − the norm, so
// `difference + norm - counted worked` must equal `expectedCreditedTotal`; a row with unpaid leave is
// judged on the difference only, because the table's credited total leaves unpaid leave out. A day with no registration is blank on screen (it adds nothing to the flex total),
// except a closure day and a day whose paid custom fills its planned hours, which payroll settles empty
// (R-5a-144 item 2): `whole-day-custom-work-cleared` is shown, at 0. A blank row must expect
// difference 0, and its credited total is the custom's credit.
// A day off the flex scheme keeps its difference but adds nothing to the flex total.
// Kinds: N (names `computeDayDiffs`' bounded total and the served day rows; red under M-14, M-15,
// M-31, M-32, M-33, 15052/L-14, 15052/L-20 to L-22).
import { describe, it, expect } from 'vitest'
import { computeCustomCredits, computeDayDiffs, computeMonthDiffTotal, type SkemaDayRow } from '../useSkema'

interface Row {
  type: string
  stored: number
  fullDayOnlyFlag: boolean
  allocated: number
}
interface Case {
  id: string
  planned: number
  workedEntries: number
  workedIntervals: { start: string; end: string }[]
  customHours: number
  closure: boolean
  onFlexScheme: boolean
  /** The day's norm; absent = the planned hours. */
  norm?: number
  /** The institution's daily flex credit cap in force that day; absent = none. */
  flexDailyCreditCapHours?: number
  rows: Row[]
  expectedCreditedTotal: number
  expectedDayDifference: number
}
interface Table {
  schema: number
  cases: Case[]
}

// The house rule is `import.meta.glob`, never `node:fs`; the table lives outside `frontend/`, so the
// glob is tried first and the non-vacuity test below catches a miss.
const found = import.meta.glob('../../../../tests/StatsTid.Tests.Unit/TestData/day-allocation-cases.json', {
  eager: true,
  import: 'default',
}) as Record<string, Table>
const table: Table | undefined = Object.values(found)[0]

const DATE = '2026-03-02'
const round2 = (n: number) => Math.round(n * 100) / 100

function clock(minutes: number): string {
  return `${String(Math.floor(minutes / 60)).padStart(2, '0')}:${String(minutes % 60).padStart(2, '0')}`
}

function intervalsOf(c: Case): { start: string; end: string }[] {
  if (c.workedIntervals.length > 0) return c.workedIntervals
  if (c.workedEntries > 0) return [{ start: '00:00', end: clock(Math.round(c.workedEntries * 60)) }]
  return []
}

function workedOf(c: Case): number {
  return intervalsOf(c).reduce((sum, iv) => {
    const [fh, fm] = iv.start.split(':').map(Number)
    const [th, tm] = iv.end.split(':').map(Number)
    return sum + (th * 60 + tm - (fh * 60 + fm)) / 60
  }, 0)
}

const normOf = (c: Case) => c.norm ?? c.planned

/** The worked hours payroll counts toward flex: at most the cap on a flex-scheme day (FlexBalanceRule). */
function countedWorkedOf(c: Case): number {
  const worked = round2(workedOf(c))
  return c.onFlexScheme && c.flexDailyCreditCapHours !== undefined ? Math.min(worked, c.flexDailyCreditCapHours) : worked
}

function screen(c: Case) {
  const day: SkemaDayRow = {
    date: DATE,
    plannedHours: c.planned,
    closureDay: c.closure,
    customaryDay: c.customHours > 0,
    customaryDayHours: c.customHours,
    onFlexScheme: c.onFlexScheme,
    flexDailyCreditCapHours: c.flexDailyCreditCapHours ?? null,
  }
  const inputs = {
    year: 2026,
    month: 3,
    cellValues: new Map(c.rows.map((r) => [`${r.type}:${DATE}`, r.stored])),
    projectKeys: new Set<string>(),
    absenceKeys: new Set(c.rows.map((r) => r.type)),
    workIntervals: new Map([[DATE, intervalsOf(c)]]),
    dailyNorm: new Map([[DATE, normOf(c)]]),
    days: new Map([[DATE, day]]),
  }
  const diffs = computeDayDiffs(inputs)
  return { dayDiff: diffs.get(DATE), flexTotal: computeMonthDiffTotal(diffs), customCredit: computeCustomCredits(inputs).get(DATE) ?? 0 }
}

const IDS = [
  'fits-day-unchanged',
  'register-day-7.4-on-7.0',
  'vacation-and-special-holiday-on-3.7',
  'sick-then-vacation-on-7.0',
  'vacation-listed-before-sick-on-7.0',
  'unpaid-leave-bounded-after-credits',
  'care-day-after-raise-to-40h',
  'zero-use-day',
  'entries-3.33-against-intervals-3.3333',
  'flagged-other-type-after-raise',
  'senior-day-after-raise-to-40h',
  'weekend-planned-0',
  'care-day-shares-day-with-work',
  'care-day-after-sick-on-7.4',
  'senior-day-crowded-out-by-sick',
  'whole-day-custom-3h-typed',
  'custom-3.7-with-5h-typed',
  'whole-day-custom-work-cleared',
  'closure-day-empty',
  'off-scheme-day-8h-on-7.4',
  'vacation-under-whole-day-custom',
  'office-hours-whole-day-custom-empty',
  'office-hours-whole-day-custom-empty-half-time',
  'over-the-daily-cap-on-flex-scheme',
  'over-the-daily-cap-off-scheme',
  'office-hours-capped-work-with-custom',
  'office-hours-capped-work-with-vacation',
]

describe('day-allocation table — the screen totals every row as the engine allocates it', () => {
  it('the table was read: schema 1 and twenty-seven cases (non-vacuity)', () => {
    expect(table, 'day-allocation-cases.json was not found by import.meta.glob').toBeDefined()
    expect(table!.schema).toBe(1)
    expect(table!.cases.length).toBeGreaterThanOrEqual(27)
  })

  it('the R-5a-144 inputs are read: rows carry a norm apart from the planned hours and a daily flex cap, and each reaches the screen', () => {
    const cases = table?.cases ?? []
    const ownNorm = cases.filter((c) => c.norm !== undefined && c.norm !== c.planned)
    const capped = cases.filter((c) => c.flexDailyCreditCapHours !== undefined)
    expect(ownNorm.length, 'rows with a norm apart from the planned hours').toBeGreaterThan(0)
    expect(capped.filter((c) => c.onFlexScheme && round2(workedOf(c)) > c.flexDailyCreditCapHours!).length, 'capped rows on the scheme').toBeGreaterThan(0)
    expect(capped.filter((c) => !c.onFlexScheme).length, 'capped rows off the scheme').toBeGreaterThan(0)
    for (const c of ownNorm) expect(screen(c).dayDiff?.diff, `${c.id} reads its own norm`).toBe(c.expectedDayDifference)
    for (const c of capped) expect(screen(c).dayDiff?.diff, `${c.id} reads its cap`).toBe(c.expectedDayDifference)
  })

  it('the W2d inputs are read: rows carry a paid custom, a closure day and a day off the flex scheme, and each reaches the screen', () => {
    const cases = table?.cases ?? []
    const withCustom = cases.filter((c) => c.customHours > 0)
    const closures = cases.filter((c) => c.closure)
    const offScheme = cases.filter((c) => !c.onFlexScheme)
    expect(withCustom.length, 'rows with a paid custom').toBeGreaterThan(0)
    expect(closures.length, 'rows with a closure day').toBeGreaterThan(0)
    expect(offScheme.length, 'rows off the flex scheme').toBeGreaterThan(0)
    for (const c of withCustom) expect(screen(c).customCredit, `${c.id} custom credit`).toBeGreaterThan(0)
    for (const c of closures) expect(screen(c).dayDiff, `${c.id} closure day shown`).toBeDefined()
    for (const c of offScheme) expect(screen(c).dayDiff?.flex, `${c.id} flex flag`).toBe(false)
  })

  for (const id of IDS) {
    it(`${id}: the screen's day difference, credited total and flex total equal the table's`, () => {
      const c = table?.cases.find((x) => x.id === id)
      expect(c, `case ${id} missing from the table`).toBeDefined()
      const { dayDiff, flexTotal, customCredit } = screen(c!)
      if (dayDiff === undefined) {
        // Blank on screen: only a day with no registration, no closure and no custom that fills the
        // planned hours, worth 0 to the total.
        const fills = c!.planned > 0 && c!.customHours >= c!.planned
        expect(c!.rows.length + workedOf(c!) + (c!.closure || fills ? 1 : 0), `${id} is blank on screen but registered or settled`).toBe(0)
        expect(c!.expectedDayDifference + 0).toBe(0)
        expect(customCredit).toBe(c!.expectedCreditedTotal)
        expect(flexTotal + 0).toBe(0)
        return
      }
      expect(dayDiff.diff + 0).toBe(c!.expectedDayDifference + 0) // + 0 turns a -0 into +0
      expect(dayDiff.flex).toBe(c!.onFlexScheme)
      expect(flexTotal + 0).toBe(c!.onFlexScheme ? c!.expectedDayDifference + 0 : 0)
      if (!c!.rows.some((r) => r.type === 'LEAVE_WITHOUT_PAY')) {
        expect(round2(dayDiff.diff + normOf(c!) - countedWorkedOf(c!)) + 0).toBe(c!.expectedCreditedTotal + 0)
      }
    })
  }

  it('every case in the table is covered by the list above', () => {
    expect(table!.cases.length).toBe(27)
    expect(table!.cases.map((c) => c.id).sort()).toEqual([...IDS].sort())
  })
})
