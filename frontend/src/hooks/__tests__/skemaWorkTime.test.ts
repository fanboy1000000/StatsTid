// S72 / TASK-7203 — pure-function pins for the useSkema work-time helpers
// (SPRINT-72 R16: the hook module is the single owner of the workTime payload
// builder and the panel's period arithmetic). No DOM — everything here is a
// plain module-level function.
//
//   buildWorkTimePayload emits each day as exactly { date, intervals } — clock
//        time only (manual hours are retired, ADR-043 D10).
//   R6 — analyzeRestPeriods: the 24-hour look-back 11-hour analysis, incl. the
//        served boundary days at month edges and the January year-boundary;
//        plus the 9t intra-day trigger threshold.
//   R5 — periodHours/periodsTotalHours keep EXACT 2-decimal arithmetic; the
//        0,1-rounding is display-only (the odd-minute pin).
import { describe, it, expect } from 'vitest'
import {
  analyzeRestPeriods,
  buildWorkTimePayload,
  creditedRowMarks,
  computeCustomCredits,
  computeDayDiffs,
  computeMonthDiffTotal,
  deriveSkemaRowBasis,
  isMonthOffFlexScheme,
  type SkemaDayRow,
  overlappingPeriodIndices,
  periodHours,
  periodsTotalHours,
  restDisplayHours,
  LONG_DAY_WARNING_HOURS,
} from '../useSkema'
import type { WorkTimeDay } from '../../types'

const wt = (date: string, intervals: { start: string; end: string }[]): WorkTimeDay => ({
  date,
  intervals,
})

describe('buildWorkTimePayload — the clock-time-only payload shape', () => {
  it('emits one entry per dirty date, each exactly { date, intervals } (a date without intervals sends an empty list)', () => {
    const intervals = new Map([['2026-03-09', [{ start: '08:00', end: '12:00' }]]])
    const payload = buildWorkTimePayload(['2026-03-09', '2026-03-11'], intervals)
    expect(payload).toEqual([
      { date: '2026-03-09', intervals: [{ start: '08:00', end: '12:00' }] },
      { date: '2026-03-11', intervals: [] },
    ])
  })

  it('copies interval objects into the payload (no shared references with the live map)', () => {
    const source = { start: '08:00', end: '12:00' }
    const intervals = new Map([['2026-03-09', [source]]])
    const payload = buildWorkTimePayload(['2026-03-09'], intervals)
    expect(payload[0].intervals[0]).toEqual(source)
    expect(payload[0].intervals[0]).not.toBe(source)
  })
})

describe('periodHours / periodsTotalHours — R5 exact arithmetic', () => {
  it('computes single-period hours at exact 2 decimals (10:27–13:03 = 2.6)', () => {
    expect(periodHours({ from: '10:27', to: '13:03' })).toBe(2.6)
  })

  it('R5 odd-minute pin: 08:00–11:47 keeps the EXACT 2-decimal value 3.78 (the 0,1 display rounding never enters the arithmetic)', () => {
    expect(periodHours({ from: '08:00', to: '11:47' })).toBe(3.78)
  })

  it('returns null for reversed, zero-length, and unparsable periods ("ugyldig")', () => {
    expect(periodHours({ from: '13:00', to: '10:00' })).toBeNull() // reversed
    expect(periodHours({ from: '10:00', to: '10:00' })).toBeNull() // zero-length
    expect(periodHours({ from: '99:00', to: '12:00' })).toBeNull() // invalid hour
    expect(periodHours({ from: '', to: '12:00' })).toBeNull() // incomplete
    expect(periodHours({ from: 'abc', to: '12:00' })).toBeNull() // garbage
  })

  it('accepts the prototype raw forms ("9:05", "09.05", "0905") and the served "HH:mm:ss"', () => {
    expect(periodHours({ from: '9:05', to: '12:05' })).toBe(3)
    expect(periodHours({ from: '09.05', to: '12:05' })).toBe(3)
    expect(periodHours({ from: '0905', to: '1205' })).toBe(3)
    expect(periodHours({ from: '09:05:00', to: '12:05:00' })).toBe(3)
  })

  it('periodsTotalHours sums exact MINUTES and rounds ONCE at the end (never a sum of per-row-rounded values)', () => {
    // 3 × 50 min = 150 min = 2.5 exactly; per-row 2-dec rounding (0.83 × 3 = 2.49) would drift.
    const periods = [
      { from: '08:00', to: '08:50' },
      { from: '09:00', to: '09:50' },
      { from: '10:00', to: '10:50' },
    ]
    expect(periodsTotalHours(periods)).toBe(2.5)
  })

  it('periodsTotalHours ignores invalid/reversed rows', () => {
    const periods = [
      { from: '08:00', to: '12:00' },
      { from: '15:00', to: '13:00' }, // reversed — ignored
      { from: '', to: '' }, // blank — ignored
    ]
    expect(periodsTotalHours(periods)).toBe(4)
  })

  it('R6: the 9t intra-day trigger fires strictly ABOVE 9 worked hours (9,0 is quiet)', () => {
    expect(periodsTotalHours([{ from: '08:00', to: '17:00' }])).toBe(9)
    expect(periodsTotalHours([{ from: '08:00', to: '17:00' }]) > LONG_DAY_WARNING_HOURS).toBe(false)
    expect(periodsTotalHours([{ from: '08:00', to: '17:06' }]) > LONG_DAY_WARNING_HOURS).toBe(true)
  })
})

describe('overlappingPeriodIndices — the S58 overlap mirror', () => {
  it('flags BOTH rows of an overlapping pair', () => {
    const out = overlappingPeriodIndices([
      { from: '08:00', to: '12:00' },
      { from: '11:00', to: '15:00' },
    ])
    expect(out).toEqual(new Set([0, 1]))
  })

  it('allows touching boundaries (next.from === prev.to) — mirrors the backend guard', () => {
    const out = overlappingPeriodIndices([
      { from: '08:00', to: '12:00' },
      { from: '12:00', to: '16:00' },
    ])
    expect(out.size).toBe(0)
  })

  it('catches a chain overlap through the running max end (9–17 swallows 16–18 even after 10–11)', () => {
    const out = overlappingPeriodIndices([
      { from: '09:00', to: '17:00' },
      { from: '10:00', to: '11:00' },
      { from: '16:00', to: '18:00' },
    ])
    expect(out).toEqual(new Set([0, 1, 2]))
  })

  it('ignores invalid/reversed rows entirely', () => {
    const out = overlappingPeriodIndices([
      { from: '08:00', to: '12:00' },
      { from: '15:00', to: '09:00' }, // reversed — never "overlaps"
    ])
    expect(out.size).toBe(0)
  })
})

// S148 3b (RR-1) — the look-back rule: every work end is judged on the 24 elapsed hours before it
// (Europe/Copenhagen), one finding per day at the lowest value, dated the day the work ends. A
// finding is `{ date, endsAt, restSeconds, minimumHours }`, the rest unrounded. Kind F for every case whose
// value or shape moved (the pair rule returned `{ gapHours, fromDate, toDate }`); the null cases
// are R pins.
describe('analyzeRestPeriods — RR-1 the 24 hours before each work end (pure)', () => {
  it('R6: warns when the longest rest in the 24 hours before a work end is below 11h (dated the day the work ends)', () => {
    const month = [
      wt('2026-03-08', [{ start: '12:00', end: '23:00' }]),
      wt('2026-03-09', [{ start: '07:00', end: '15:00' }]),
    ]
    // S148 3b (RR-1): { gapHours: 8, fromDate: '2026-03-08', toDate: '2026-03-09' } → { date, endsAt, restSeconds, minimumHours }
    expect(analyzeRestPeriods(month, [], '2026-03-09', () => 11)).toEqual([
      { date: '2026-03-09', endsAt: '15:00', restSeconds: 28800, minimumHours: 11 },
    ])
  })

  it('R6: a rest of exactly 11 hours does NOT warn (the minimum is met)', () => {
    const month = [
      wt('2026-03-08', [{ start: '12:00', end: '20:00' }]),
      wt('2026-03-09', [{ start: '07:00', end: '15:00' }]),
    ]
    expect(analyzeRestPeriods(month, [], '2026-03-09', () => 11)).toBeNull()
  })

  it('R6: the earlier day also warns (its work lies inside the judged window), dated the later day', () => {
    const month = [
      wt('2026-03-09', [{ start: '14:00', end: '23:00' }]),
      wt('2026-03-10', [{ start: '08:00', end: '16:00' }]),
    ]
    // S148 3b (RR-1): { gapHours: 9, fromDate: '2026-03-09', toDate: '2026-03-10' } → { date, endsAt, restSeconds, minimumHours }
    expect(analyzeRestPeriods(month, [], '2026-03-09', () => 11)).toEqual([
      { date: '2026-03-10', endsAt: '16:00', restSeconds: 32400, minimumHours: 11 },
    ])
  })

  it('R6: two findings on one open day, ordered by the day the work ends', () => {
    const month = [
      wt('2026-03-08', [{ start: '12:00', end: '23:30' }]),
      wt('2026-03-09', [{ start: '06:00', end: '23:00' }]),
      wt('2026-03-10', [{ start: '05:00', end: '13:00' }]),
    ]
    // S148 3b (RR-1): two pairs (6,5 and 6) → two findings, the 9th's 23:00 end and the 10th's 13:00 end
    expect(analyzeRestPeriods(month, [], '2026-03-09', () => 11)).toEqual([
      { date: '2026-03-09', endsAt: '23:00', restSeconds: 23400, minimumHours: 11 },
      { date: '2026-03-10', endsAt: '13:00', restSeconds: 21600, minimumHours: 11 },
    ])
  })

  it('R6 month-EDGE: the previous day resolves from the served boundaryWorkTime (date = the 1st)', () => {
    const boundary = [wt('2026-02-28', [{ start: '14:00', end: '22:00' }])]
    const month = [wt('2026-03-01', [{ start: '06:00', end: '14:00' }])]
    expect(analyzeRestPeriods(month, boundary, '2026-03-01', () => 11)).toEqual([
      { date: '2026-03-01', endsAt: '14:00', restSeconds: 28800, minimumHours: 11 },
    ])
  })

  it('R6 month-EDGE: the next day resolves from the served boundaryWorkTime (date = the last of the month)', () => {
    const boundary = [wt('2026-04-01', [{ start: '06:00', end: '14:00' }])]
    const month = [wt('2026-03-31', [{ start: '14:00', end: '22:00' }])]
    expect(analyzeRestPeriods(month, boundary, '2026-03-31', () => 11)).toEqual([
      { date: '2026-04-01', endsAt: '14:00', restSeconds: 28800, minimumHours: 11 },
    ])
  })

  it('R6 January year-boundary: 2026-01-01\'s previous day is 2025-12-31 (boundary-served)', () => {
    const boundary = [wt('2025-12-31', [{ start: '15:00', end: '23:00' }])]
    const month = [wt('2026-01-01', [{ start: '08:00', end: '16:00' }])]
    expect(analyzeRestPeriods(month, boundary, '2026-01-01', () => 11)).toEqual([
      { date: '2026-01-01', endsAt: '16:00', restSeconds: 32400, minimumHours: 11 },
    ])
  })

  it('R6 no-data days: null when this day has no intervals (nothing to anchor)', () => {
    const month = [
      wt('2026-03-08', [{ start: '12:00', end: '23:59' }]),
      wt('2026-03-09', []), // a day without intervals — no clock anchor
    ]
    expect(analyzeRestPeriods(month, [], '2026-03-09', () => 11)).toBeNull()
    expect(analyzeRestPeriods(month, [], '2026-03-10', () => 11)).toBeNull() // entirely unserved day
  })

  // S148 3b (RR-1): was "an adjacent day without interval data imposes no constraint" (null). The free
  // adjacent days are still rest, but 00:30-23:30 is a 23-hour day: the only rest in the 24 hours
  // before 23:30 is 23:30-00:30, one hour, a breach on its own.
  it('a free adjacent day is rest, but a 23-hour day is a breach on its own (1 hour of rest before 23:30)', () => {
    const month = [wt('2026-03-09', [{ start: '00:30', end: '23:30' }])]
    expect(analyzeRestPeriods(month, [], '2026-03-09', () => 11)).toEqual([
      { date: '2026-03-09', endsAt: '23:30', restSeconds: 3600, minimumHours: 11 },
    ])
  })

  it('judges every interval of a day and parses the served "HH:mm:ss" format; equal lowest values keep the earliest end', () => {
    const month = [
      wt('2026-03-08', [
        { start: '08:00:00', end: '12:00:00' },
        { start: '13:00:00', end: '22:30:00' },
      ]),
      wt('2026-03-09', [
        { start: '12:00', end: '16:00' },
        { start: '07:00', end: '11:00' }, // unordered input
      ]),
    ]
    // The 11:00 and 16:00 ends both see 8,5 h (22:30-07:00); the day's one finding is the earlier end.
    expect(analyzeRestPeriods(month, [], '2026-03-09', () => 11)).toEqual([
      { date: '2026-03-09', endsAt: '11:00', restSeconds: 30600, minimumHours: 11 },
    ])
  })

  it('month entries win over a boundary duplicate for the same date', () => {
    // The boundary copy would warn (ends 23:00); the month copy (ends 18:00) must win.
    const boundary = [wt('2026-03-08', [{ start: '12:00', end: '23:00' }])]
    const month = [
      wt('2026-03-08', [{ start: '12:00', end: '18:00' }]),
      wt('2026-03-09', [{ start: '07:00', end: '15:00' }]),
    ]
    expect(analyzeRestPeriods(month, boundary, '2026-03-09', () => 11)).toBeNull()
  })
})

describe('restDisplayHours — the shown rest, rounded down once from the unrounded seconds', () => {
  // Kind N (a function this task creates). Red condition: the old half-up helper, or a two-step
  // rounding, shows 8,5 for 30 590 s and 11 for 39 540 s.
  it.each([
    [30420, 8.4], // 8 h 27 min
    [30590, 8.4], // 8 h 29 min 50 s: two decimals first would give 8,5
    [39540, 10.9], // 10 h 59 min: a breach never shows the minimum itself
    [3600, 1],
    [0, 0],
  ])('%i s shows %f', (seconds, shown) => {
    expect(restDisplayHours(seconds)).toBe(shown)
  })
})

// ── S72 Step-7a fix-forward (B1/W1) — the union row basis + the R2 single owner ──

describe('deriveSkemaRowBasis — the R3/R12 union basis (Step-7a B1)', () => {
  const data = {
    // The legacy fields = the VISIBLE selection (the 7201 configured-user contract)
    projects: [
      { projectId: 'p-udv', projectCode: 'UDV', projectName: 'Udvikling', sortOrder: 1 },
    ],
    absenceTypes: [{ type: 'VACATION', label: 'Ferie' }],
    entries: [
      { date: '2026-03-02', projectCode: 'UDV', hours: 2.1 },
      { date: '2026-03-05', projectCode: 'GAMMEL', hours: 4 }, // deactivated, catalog-less
    ],
    absences: [{ date: '2026-03-03', absenceType: 'OLD_TYPE', hours: 7.4 }],
    catalogs: {
      projects: [
        { projectId: 'p-drift', projectCode: 'DRIFT', projectName: 'Drift & support', sortOrder: 0 },
        { projectId: 'p-udv', projectCode: 'UDV', projectName: 'Udvikling', sortOrder: 1 },
      ],
      absenceTypes: [
        { type: 'VACATION', label: 'Ferie' },
        { type: 'CARE_DAY', label: 'Omsorgsdage' },
      ],
    },
  }

  it('B1: unions catalogs ∪ the visible selection ∪ served entry/absence keys — hidden and deactivated keys are IN the basis; deactivated keys label by code; no duplicates', () => {
    const basis = deriveSkemaRowBasis(data)
    expect([...basis.projectKeys]).toEqual(['DRIFT', 'UDV', 'GAMMEL'])
    expect([...basis.absenceKeys]).toEqual(['VACATION', 'CARE_DAY', 'OLD_TYPE'])
    const gammel = basis.rows.find((r) => r.key === 'GAMMEL')
    expect(gammel).toEqual({ type: 'project', key: 'GAMMEL', label: 'GAMMEL' }) // labeled by code
    const oldType = basis.rows.find((r) => r.key === 'OLD_TYPE')
    expect(oldType).toEqual({ type: 'absence', key: 'OLD_TYPE', label: 'OLD_TYPE' })
    // catalog labels win for keys the catalog knows
    expect(basis.rows.find((r) => r.key === 'DRIFT')?.label).toBe('Drift & support')
    // projects first, then absences; one row per key
    expect(basis.rows.map((r) => r.key)).toEqual(['DRIFT', 'UDV', 'GAMMEL', 'VACATION', 'CARE_DAY', 'OLD_TYPE'])
  })

  it('pre-7201 fallback: without catalogs the legacy fields + served keys form the basis', () => {
    const basis = deriveSkemaRowBasis({ ...data, catalogs: undefined })
    expect([...basis.projectKeys]).toEqual(['UDV', 'GAMMEL'])
    expect([...basis.absenceKeys]).toEqual(['VACATION', 'OLD_TYPE'])
  })
})

describe('computeDayDiffs / computeMonthDiffTotal — the R2 single computation (W1)', () => {
  /** The served day rows for a set of norms: planned = the norm, no custom, on the flex scheme. */
  const daysOf = (norms: ReadonlyMap<string, number | null>, over: Partial<SkemaDayRow> = {}) =>
    new Map<string, SkemaDayRow>(
      [...norms].map(([date, hours]) => [
        date,
        { date, plannedHours: hours, closureDay: false, customaryDay: false, customaryDayHours: 0, onFlexScheme: true, flexDailyCreditCapHours: null, ...over },
      ]),
    )
  const dailyNorm = new Map<string, number | null>([
    ['2026-03-02', 7.4],
    ['2026-03-03', 7.4],
    ['2026-03-04', null], // no dated profile covers the day
  ])
  const base = {
    year: 2026,
    month: 3,
    projectKeys: new Set(['DRIFT']),
    absenceKeys: new Set(['VACATION']),
    workIntervals: new Map(),
    dailyNorm,
    days: daysOf(dailyNorm),
  }

  it('R2: full-absence day → 0; no-registration day → ABSENT; null-norm day → ABSENT even with data; the total sums the rendered values only', () => {
    const diffs = computeDayDiffs({
      ...base,
      cellValues: new Map([
        ['VACATION:2026-03-02', 7.4], // full absence → 0,0
        ['DRIFT:2026-03-04', 5], // null norm → absent (R1)
        // 2026-03-03 has NO registration → absent (NOT −7,4)
      ]),
    })
    expect(diffs.get('2026-03-02')?.diff).toBe(0)
    expect(diffs.has('2026-03-03')).toBe(false)
    expect(diffs.has('2026-03-04')).toBe(false)
    expect(computeMonthDiffTotal(diffs)).toBe(0)
  })

  it('R2: worked = clock intervals against the served norm, 2-decimal', () => {
    const diffs = computeDayDiffs({
      ...base,
      cellValues: new Map(),
      workIntervals: new Map([['2026-03-02', [{ start: '08:00', end: '16:00' }]]]), // worked 8.0 vs 7.4 → +0.6
    })
    expect(diffs.get('2026-03-02')?.diff).toBe(0.6)
    expect(computeMonthDiffTotal(diffs)).toBe(0.6)
  })

  // S150 / TASK-15005 (AC-0.10, kind N: red under M-14 / M-15) — the day's absences count for at most
  // the day's room (planned - worked at 2 dp); a care or senior day takes the whole room; the whole-day
  // test is the two-type constant, never the served flag. Each case's planned hours equal its norm.
  describe('the bounded day total (P-3)', () => {
    const one = (cells: [string, number][], over: Partial<Parameters<typeof computeDayDiffs>[0]> = {}) => {
      const norms = over.dailyNorm ?? base.dailyNorm
      return computeDayDiffs({
        ...base,
        absenceKeys: new Set(['VACATION', 'CARE_DAY', 'SENIOR_DAY', 'SICK_DAY']),
        cellValues: new Map(cells.map(([k, v]) => [`${k}:2026-03-02`, v])),
        ...over,
        days: over.days ?? daysOf(norms),
      }).get('2026-03-02')?.diff
    }

    it('an over-bound day: 7.4 stored against a 7.0 planned day shows 0, not +0.4', () => {
      expect(one([['VACATION', 7.4]], { dailyNorm: new Map([['2026-03-02', 7.0]]) })).toBe(0)
    })

    it('an unsaved edit: 7.4 typed on an empty day shows 0,0 at once', () => {
      expect(one([['VACATION', 7.4]])).toBe(0)
    })

    it('R-5a-33 (R, regression pin): work of 3.7061 h (worked rounds to 3.71) with vacation 3.694 h on a 7.4 h day shows difference 0', () => {
      // 08:00-11:42:22 is 3.7061 h: worked rounds to 3.71 first (R: a regression pin, green before and after).
      const diffs = computeDayDiffs({
        ...base,
        absenceKeys: new Set(['VACATION']),
        cellValues: new Map([['VACATION:2026-03-02', 3.694]]),
        workIntervals: new Map([['2026-03-02', [{ start: '08:00', end: '11:42:22' }]]]),
      })
      // worked = round2(3.7061) = 3.71, room = round2(7.4 - 3.71) = 3.69 < 3.694 -> credited 3.69; diff = 3.71 + 3.69 - 7.4 = 0
      expect(diffs.get('2026-03-02')?.diff).toBe(0)
    })

    it('a care day takes the whole room: 7.4 stored after a raise to 8.0 h shows 0', () => {
      expect(one([['CARE_DAY', 7.4]], { dailyNorm: new Map([['2026-03-02', 8.0]]) })).toBe(0)
    })

    it('a senior day crowded out by sick time takes what is left (0) and shows 0', () => {
      expect(one([['SICK_DAY', 3.7], ['SENIOR_DAY', 7.4]], { dailyNorm: new Map([['2026-03-02', 3.7]]) })).toBe(0)
    })

    it('a flagged OTHER type keeps stored hours after a raise: the served flag does not widen the room (N-D, M-15)', () => {
      // VACATION carries a served fullDayOnly flag in the basis, yet the screen takes the room only for CARE_DAY/SENIOR_DAY.
      const basis = deriveSkemaRowBasis({ absenceTypes: [{ type: 'VACATION', label: 'Ferie', fullDayOnly: true }] })
      expect(basis.rows.find((r) => r.key === 'VACATION')?.fullDayOnly).toBe(true)
      expect(
        one([['VACATION', 7.4]], { absenceKeys: basis.absenceKeys, dailyNorm: new Map([['2026-03-02', 8.0]]) }),
      ).toBe(-0.6)
    })
  })

  // S150 / TASK-15052 (r3.1 P-3, W2d) — the served day rows: planned hours apart from the norm, the
  // paid custom credited first from the work on screen (C3-R3), the closure flag, and flex membership
  // with one flagged total (C3-R4). Expected values are r3.1's and AC-2.16..2.18's, worked by hand.
  describe('the served day rows (W2d)', () => {
    const DAY = '2026-03-02'
    const custom = (customaryDayHours: number | null) => daysOf(new Map([[DAY, 7.4]]), { customaryDay: true, customaryDayHours })
    const worked = (end: string) => new Map([[DAY, [{ start: '08:00', end }]]])

    // N (names `days`; red under 15052/L-5: the room taken from the norm instead of the planned hours).
    it('the room comes from the planned hours, the difference from the norm: office hours plan 3,75 on a 3,70 norm, so a 3,75 h vacation shows +0,05', () => {
      const diffs = computeDayDiffs({
        ...base,
        dailyNorm: new Map([[DAY, 3.7]]),
        days: daysOf(new Map([[DAY, 3.75]])),
        cellValues: new Map([[`VACATION:${DAY}`, 3.75]]),
      })
      expect(diffs.get(DAY)?.diff).toBe(0.05)
    })

    // N (R-D66: a null planned figure; red under 15052/L-2: the planned figure falls back to the norm).
    it('a day whose planned hours are unknown (null) shows no difference, even with work typed', () => {
      const diffs = computeDayDiffs({
        ...base,
        dailyNorm: new Map([[DAY, 7.4]]),
        days: daysOf(new Map([[DAY, null]])),
        cellValues: new Map(),
        workIntervals: worked('16:00'),
      })
      expect(diffs.has(DAY)).toBe(false)
    })

    // R (a weekday public holiday is served with norm 0 and planned 0; nothing on screen special-cases it).
    it('a weekday public holiday (norm 0, planned 0): 3 h worked shows +3,0; a vacation cell there is credited nothing and shows 0,0', () => {
      const holiday = { ...base, dailyNorm: new Map([[DAY, 0]]), days: daysOf(new Map([[DAY, 0]])) }
      expect(computeDayDiffs({ ...holiday, cellValues: new Map(), workIntervals: worked('11:00') }).get(DAY)?.diff).toBe(3)
      expect(computeDayDiffs({ ...holiday, cellValues: new Map([[`VACATION:${DAY}`, 7.4]]) }).get(DAY)?.diff).toBe(0)
    })

    // N (AC-2.17, C3-R3; red under M-31: the custom's credit taken from its served figure, not clipped by live work).
    it('a whole-day custom (7,4) with 3 h typed is credited 4,4 and the day shows 0,0', () => {
      const inputs = { ...base, days: custom(7.4), cellValues: new Map(), workIntervals: worked('11:00') }
      expect(computeCustomCredits(inputs).get(DAY)).toBe(4.4)
      expect(computeDayDiffs(inputs).get(DAY)?.diff).toBe(0)
    })

    // N (AC-2.17, C3-R3; red under M-31).
    it('a 3,7 h custom with 5 h typed is credited 2,4 and the day shows 0,0', () => {
      const inputs = { ...base, days: custom(3.7), cellValues: new Map(), workIntervals: worked('13:00') }
      expect(computeCustomCredits(inputs).get(DAY)).toBe(2.4)
      expect(computeDayDiffs(inputs).get(DAY)?.diff).toBe(0)
    })

    // N (AC-2.17, C3-R3; red under M-31): the credit is live, so clearing the work raises it.
    it('clearing the work on a whole-day custom raises its credit from 4,4 to 7,4', () => {
      const typed = { ...base, days: custom(7.4), cellValues: new Map(), workIntervals: worked('11:00') }
      expect(computeCustomCredits(typed).get(DAY)).toBe(4.4)
      expect(computeCustomCredits({ ...typed, workIntervals: new Map() }).get(DAY)).toBe(7.4)
    })

    // N (RQ-f: the custom is the day's first claimant): a vacation under a whole-day custom is credited nothing.
    it('a vacation typed under a whole-day custom is credited nothing: the custom takes the day, which shows 0,0', () => {
      const inputs = { ...base, days: custom(7.4), cellValues: new Map([[`VACATION:${DAY}`, 7.4]]) }
      expect(computeDayDiffs(inputs).get(DAY)?.diff).toBe(0)
    })

    // N (W2d-4; red under 15052/L-3: an unknown custom credited the whole room).
    it('a custom whose hours are unknown (null) gives no credit: 3 h typed on a 7,4 h day shows -4,4, and its credit is unknown', () => {
      const inputs = { ...base, days: custom(null), cellValues: new Map(), workIntervals: worked('11:00') }
      expect(computeCustomCredits(inputs).get(DAY)).toBeNull()
      expect(computeDayDiffs(inputs).get(DAY)?.diff).toBe(-4.4)
    })

    // N (AC-2.16; red under M-33: an empty closure day skipped).
    it('an empty closure day is never skipped: it shows -7,4 and counts in the flex total', () => {
      const closed = daysOf(dailyNorm)
      closed.set(DAY, { ...closed.get(DAY)!, closureDay: true })
      const diffs = computeDayDiffs({ ...base, days: closed, cellValues: new Map() })
      expect(diffs.get(DAY)).toEqual({ diff: -7.4, flex: true })
      expect(diffs.has('2026-03-03')).toBe(false) // an ordinary empty day stays blank
      expect(computeMonthDiffTotal(diffs)).toBe(-7.4)
    })

    // R-5a-144 item 2 — an empty day whose paid custom fills its planned hours is settled by payroll, so
    // it is never skipped: it shows credit − norm. Kind N (red under 15052/L-14: the exemption removed).
    it('an empty office-hours day whose whole-day custom fills its 8,00 planned hours shows +0,60 against the 7,40 norm', () => {
      const diffs = computeDayDiffs({
        ...base,
        dailyNorm: new Map([[DAY, 7.4]]),
        days: daysOf(new Map([[DAY, 8.0]]), { customaryDay: true, customaryDayHours: 8.0 }),
        cellValues: new Map(),
      })
      expect(diffs.get(DAY)).toEqual({ diff: 0.6, flex: true })
      expect(computeMonthDiffTotal(diffs)).toBe(0.6)
    })

    // R-5a-144 item 2, kind N (red under 15052/L-14): under the norm basis the same day shows 0,0, no longer blank.
    it('an empty day whose whole-day custom fills the 7,40 planned hours shows 0,0 (shown, not blank)', () => {
      const diffs = computeDayDiffs({ ...base, days: custom(7.4), cellValues: new Map() })
      expect(diffs.get(DAY)).toEqual({ diff: 0, flex: true })
    })

    // R-5a-144 item 2, kind R: a part-day custom does not fill the day, so with nothing typed the day is
    // still to be registered and stays blank, as any empty day.
    it('an empty day with a part-day custom (3,7 of 7,4) stays blank', () => {
      const diffs = computeDayDiffs({ ...base, days: custom(3.7), cellValues: new Map() })
      expect(diffs.has(DAY)).toBe(false)
    })

    // R-5a-144 item 3 — the daily flex credit cap: on a flex-scheme day payroll counts at most the cap's hours
    // of work (FlexBalanceRule); a day off the scheme is not capped, a null cap is no cap, and the custom's
    // credit and the absence room read the uncapped worked hours, as payroll's allocation does.
    describe('the daily flex credit cap', () => {
      const capDay = (cap: number | null, over: Partial<SkemaDayRow> = {}) =>
        daysOf(new Map([[DAY, 7.4]]), { flexDailyCreditCapHours: cap, ...over })
      const day15 = new Map([[DAY, [{ start: '06:00', end: '21:00' }]]]) // 15 h

      // N (red under 15052/L-20: the cap ignored).
      it('15 h worked under a 13 h cap on the flex scheme counts 13: the day shows +5,6 and the total +5,6', () => {
        const diffs = computeDayDiffs({ ...base, days: capDay(13), cellValues: new Map(), workIntervals: day15 })
        expect(diffs.get(DAY)).toEqual({ diff: 5.6, flex: true })
        expect(computeMonthDiffTotal(diffs)).toBe(5.6)
      })

      // N (red under 15052/L-21: the cap also applied off the scheme).
      it('the same day off the flex scheme is not capped: +7,6, marked not flex and left out of the total', () => {
        const diffs = computeDayDiffs({ ...base, days: capDay(13, { onFlexScheme: false }), cellValues: new Map(), workIntervals: day15 })
        expect(diffs.get(DAY)).toEqual({ diff: 7.6, flex: false })
        expect(computeMonthDiffTotal(diffs)).toBe(0)
      })

      // R (a null cap is no cap; the served value is read as is).
      it('a null cap is no cap: 15 h worked shows +7,6', () => {
        const diffs = computeDayDiffs({ ...base, days: capDay(null), cellValues: new Map(), workIntervals: day15 })
        expect(diffs.get(DAY)?.diff).toBe(7.6)
      })

      // N (red under 15052/L-22: the cap applied to the credit's room). Office hours plan 8,00 against a
      // 7,40 norm, the cap is 7,40, 7,80 h are worked and a 3,70 h custom falls on the day: the custom is
      // credited from the uncapped room, 8,00 − 7,80 = 0,20, and the work counts 7,40: 7,40 + 0,20 − 7,40.
      it('a custom on a capped day is credited from the uncapped worked hours: +0,2, not +0,6', () => {
        const inputs = {
          ...base,
          dailyNorm: new Map([[DAY, 7.4]]),
          days: daysOf(new Map([[DAY, 8.0]]), { flexDailyCreditCapHours: 7.4, customaryDay: true, customaryDayHours: 3.7 }),
          cellValues: new Map(),
          workIntervals: worked('15:48'),
        }
        expect(computeCustomCredits(inputs).get(DAY)).toBe(0.2)
        expect(computeDayDiffs(inputs).get(DAY)?.diff).toBe(0.2)
      })

      // N (red under 15052/L-22). The same day with a 0,50 h vacation instead of the custom: the vacation
      // counts for the uncapped room, 0,20, so 7,40 + 0,20 − 7,40.
      it('an absence on a capped day counts for the uncapped room: +0,2, not +0,5', () => {
        const diffs = computeDayDiffs({
          ...base,
          dailyNorm: new Map([[DAY, 7.4]]),
          days: daysOf(new Map([[DAY, 8.0]]), { flexDailyCreditCapHours: 7.4 }),
          cellValues: new Map([[`VACATION:${DAY}`, 0.5]]),
          workIntervals: worked('15:48'),
        })
        expect(diffs.get(DAY)?.diff).toBe(0.2)
      })
    })

    // N (AC-2.18, C3-R4; red under M-32: the flagged total sums every day).
    it('a wholly off-scheme month: every day keeps its difference, flagged not flex, and the flex total is 0', () => {
      const off = daysOf(dailyNorm, { onFlexScheme: false })
      const diffs = computeDayDiffs({
        ...base,
        days: off,
        cellValues: new Map(),
        workIntervals: new Map([
          ['2026-03-02', [{ start: '08:00', end: '16:00' }]], // +0,6
          ['2026-03-03', [{ start: '08:00', end: '12:00' }]], // -3,4
        ]),
      })
      expect(diffs.get('2026-03-02')).toEqual({ diff: 0.6, flex: false })
      expect(diffs.get('2026-03-03')).toEqual({ diff: -3.4, flex: false })
      expect(computeMonthDiffTotal(diffs)).toBe(0)
      expect(isMonthOffFlexScheme(off)).toBe(true)
      expect(isMonthOffFlexScheme(daysOf(dailyNorm))).toBe(false)
    })

    // N (AC-2.18's intra-month case, C3-R4; red under M-32): off from the 10th, on from the 20th.
    it('off the scheme from the 10th, on again from the 20th: the flex total counts only the days on the scheme', () => {
      const norms = new Map<string, number | null>()
      for (let d = 1; d <= 31; d++) {
        const date = `2026-03-${String(d).padStart(2, '0')}`
        const dow = new Date(Date.UTC(2026, 2, d)).getUTCDay()
        norms.set(date, dow === 0 || dow === 6 ? 0 : 7.4)
      }
      const days = daysOf(norms)
      for (let d = 10; d <= 19; d++) {
        const date = `2026-03-${String(d).padStart(2, '0')}`
        days.set(date, { ...days.get(date)!, onFlexScheme: false })
      }
      // 8 h (+0,6) on every weekday of March 2026: 22 weekdays, 8 of them (10-13, 16-19) off the scheme.
      const work = new Map<string, { start: string; end: string }[]>()
      for (const [date, norm] of norms) if (norm) work.set(date, [{ start: '08:00', end: '16:00' }])
      const diffs = computeDayDiffs({ ...base, dailyNorm: norms, days, cellValues: new Map(), workIntervals: work })
      expect(diffs.get('2026-03-10')).toEqual({ diff: 0.6, flex: false })
      expect(diffs.get('2026-03-20')).toEqual({ diff: 0.6, flex: true })
      expect(computeMonthDiffTotal(diffs)).toBe(8.4) // 14 days on the scheme x 0,6
    })
  })

  // S150 / TASK-15052 (DV-9, C3-R3; R-5a-144 item 5; N, red under 15052/L-4: the guard ignores the work
  // intervals) — a saved row's credited hours are listed when they differ from its stored hours, in either
  // direction, and only while the day on screen equals the served day.
  describe('creditedRowMarks — the served credited hours, guarded by the day as saved', () => {
    const DAY = '2026-03-02'
    const absences = [
      { date: DAY, absenceType: 'VACATION', hours: 7.4, creditedHours: 7.0 }, // clipped
      { date: '2026-03-03', absenceType: 'VACATION', hours: 7.4, creditedHours: 7.4 }, // fits
      { date: '2026-03-04', absenceType: 'VACATION', hours: 7.4, creditedHours: null }, // no dated profile
    ]
    const cells = new Map([
      [`VACATION:${DAY}`, 7.4],
      ['VACATION:2026-03-03', 7.4],
      ['VACATION:2026-03-04', 7.4],
    ])
    const intervals = new Map([[DAY, [{ start: '08:00:00', end: '08:30:00' }]]])
    const served = { cells, workIntervals: intervals }

    it('lists only the clipped row while the day is as saved ("08:00" on screen equals the served "08:00:00")', () => {
      const onScreen = { cells: new Map(cells), workIntervals: new Map([[DAY, [{ start: '08:00', end: '08:30' }]]]) }
      expect([...creditedRowMarks(absences, served, onScreen)]).toEqual([[`VACATION:${DAY}`, 7.0]])
    })

    it('hides it once a cell of the day changes (an unsaved edit)', () => {
      const onScreen = { cells: new Map(cells).set(`DRIFT:${DAY}`, 0.5), workIntervals: intervals }
      expect(creditedRowMarks(absences, served, onScreen).size).toBe(0)
    })

    it("hides it once the day's work intervals change", () => {
      const onScreen = { cells, workIntervals: new Map([[DAY, [{ start: '08:00', end: '09:00' }]]]) }
      expect(creditedRowMarks(absences, served, onScreen).size).toBe(0)
    })

    // R-5a-144 item 5, kind N (red under 15052/L-13: only rows credited below their stored hours are
    // listed). A kept care day stored 3,7 on a day now planned 7,4 is allocated the whole room, 7,4.
    it('lists a kept whole-day row credited above its stored hours (a care day stored 3,7, counted 7,4)', () => {
      const upward = [{ date: '2026-03-05', absenceType: 'CARE_DAY', hours: 3.7, creditedHours: 7.4 }]
      const careCells = new Map([['CARE_DAY:2026-03-05', 3.7]])
      const day = { cells: careCells, workIntervals: new Map() }
      expect([...creditedRowMarks(upward, day, day)]).toEqual([['CARE_DAY:2026-03-05', 7.4]])
    })
  })
})
