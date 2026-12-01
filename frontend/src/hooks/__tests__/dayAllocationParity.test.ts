/// <reference types="vite/client" />
// S150 / TASK-15005 — AC-0.10: one shared table of worked days,
// `tests/StatsTid.Tests.Unit/TestData/day-allocation-cases.json` (schema 1), is allocated by the
// engine (DayAllocationCaseTableTests), by the Backend's vacation counter (QuotaUseCaseTableTests)
// and, here, by the Skema screen's day total (`computeDayDiffs`). Each row must give the same day
// difference on all three sides, so a change to one side and not the other turns a test red.
//
// The screen reads the day's worked hours from clock periods only. A row with `workedIntervals`
// feeds them as given; a row with only `workedEntries` feeds one period from 00:00 of the same
// length (every such row today is a whole number of hours). The screen's day total is
// worked + credited, so `difference + planned - worked` must equal `expectedCreditedTotal`; a row
// with unpaid leave is judged on the difference only, because the table's credited total leaves
// unpaid leave out. Kinds: N (names `computeDayDiffs`' bounded total; red under mutation M-14, M-15).
import { describe, it, expect } from 'vitest'
import { computeDayDiffs } from '../useSkema'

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

function screenDiff(c: Case): number | undefined {
  return computeDayDiffs({
    year: 2026,
    month: 3,
    cellValues: new Map(c.rows.map((r) => [`${r.type}:${DATE}`, r.stored])),
    projectKeys: new Set(),
    absenceKeys: new Set(c.rows.map((r) => r.type)),
    workIntervals: new Map([[DATE, intervalsOf(c)]]),
    dailyNorm: new Map([[DATE, c.planned]]),
  }).get(DATE)
}

describe('day-allocation table — the screen totals every row as the engine allocates it', () => {
  it('the table was read: schema 1 and fifteen cases (non-vacuity)', () => {
    expect(table, 'day-allocation-cases.json was not found by import.meta.glob').toBeDefined()
    expect(table!.schema).toBe(1)
    expect(table!.cases.length).toBeGreaterThanOrEqual(15)
  })

  it('no row exercises a W2d input (custom credit, closure) this screen does not yet read', () => {
    for (const c of table?.cases ?? []) {
      expect(c.customHours, `${c.id} customHours`).toBe(0)
      expect(c.closure, `${c.id} closure`).toBe(false)
    }
  })

  for (const id of [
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
  ]) {
    it(`${id}: the screen's day difference and credited total equal the table's`, () => {
      const c = table?.cases.find((x) => x.id === id)
      expect(c, `case ${id} missing from the table`).toBeDefined()
      const diff = screenDiff(c!)
      expect(diff! + 0).toBe(c!.expectedDayDifference + 0) // + 0 turns a -0 into +0
      if (!c!.rows.some((r) => r.type === 'LEAVE_WITHOUT_PAY')) {
        expect(round2(diff! + c!.planned - round2(workedOf(c!))) + 0).toBe(c!.expectedCreditedTotal + 0)
      }
    })
  }

  it('every case in the table is covered by the list above', () => {
    expect(table!.cases.length).toBe(15)
  })
})
