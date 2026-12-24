// S155 TASK-15507-T, A-2's page leg: Skema's month total of the hand-worked March 2026 month (contract K6 makes the
// yearly overview the same sum). The served day facts below are those of the server test's world
// (tests/.../Balance/YearOverviewDifferenceTests.cs), and the table is the same in all three tests.
//
// Full time, norm and planned 7.40, no public holiday. HK to 15 March (daily cap 9.00), AC from 16 March (cap 8.00).
// Off the flex scheme 23, 24 and 25 March.
//
//   date    what                                          worked counted credit absence  diff  in total
//   Mo 02   clock 08-16                                    8.00   8.00     -      -     +0.60  +0.60
//   Tu 03   clock 08-15:24                                 7.40   7.40     -      -      0.00   0.00
//   We 04   clock 08-18:30, above the cap 9.00            10.50   9.00     -      -     +1.60  +1.60
//   Th 05   VACATION 7.40                                   -      -       -     7.40    0.00   0.00
//   Fr 06   LEAVE_WITHOUT_PAY 7.40                          -      -       -     7.40    0.00   0.00
//   Mo 09   CARE_DAY, whole day                             -      -       -     7.40    0.00   0.00
//   Tu 10   closure day, nothing registered                 -      -       -      -     -7.40  -7.40
//   We 11   customary 3.70 h; clock 08-11; VACATION 7.40   3.00   3.00    3.70   0.70    0.00   0.00
//   Th 12   customary whole day, nothing registered         -      -      7.40    -      0.00   0.00
//   Fr 13   blank, accepted on sending                      -      -       -      -     -7.40  -7.40
//   Sa 14   clock 08-11 (norm 0)                           3.00   3.00     -      -     +3.00  +3.00
//   Mo 16   clock 08-17:30, AC from today, cap 8.00        9.50   8.00     -      -     +0.60  +0.60
//   Tu 17   clock 08-15:24                                 7.40   7.40     -      -      0.00   0.00
//   We 18   clock 08-14                                    6.00   6.00     -      -     -1.40  -1.40
//   Th 19   clock 08-15:24                                 7.40   7.40     -      -      0.00   0.00
//   Fr 20   clock 08-15:24                                 7.40   7.40     -      -      0.00   0.00
//   Mo 23   clock 08-16:24, OFF the flex scheme            8.40   8.40     -      -     +1.00  (left out)
//   Tu 24   clock 08-16:24, OFF                            8.40   8.40     -      -     +1.00  (left out)
//   We 25   clock 08-16:24, OFF                            8.40   8.40     -      -     +1.00  (left out)
//   Th 26   clock 08-15:24, back on                        7.40   7.40     -      -      0.00   0.00
//   Fr 27   clock 08-15:24                                 7.40   7.40     -      -      0.00   0.00
//   Mo 30   clock 08-15:24                                 7.40   7.40     -      -      0.00   0.00
//   Tu 31   clock 08-16:24, AC cap 8.00                    8.40   8.00     -      -     +0.60  +0.60
//
// Total: +0.60 +1.60 -7.40 -7.40 +3.00 +0.60 -1.40 +0.60 = -9.80.
//
// S155 GUARD: passes today. Mutation: in useSkema.computeMonthDiffTotal, add every day's difference whether or not
// the day is on the flex scheme: the total is -6.80. (Dropping the room in computeDayDiff's absence term gives -3.10.)
import { computeDayDiffs, computeMonthDiffTotal } from '../useSkema'
import type { SkemaDayRow } from '../useSkema'

const iso = (d: number) => `2026-03-${String(d).padStart(2, '0')}`

/** Day of March → clock end (from 08:00); project hours equal the clock hours on each of them. */
const CLOCK: Record<number, { end: string; hours: number }> = {
  2: { end: '16:00', hours: 8 },
  3: { end: '15:24', hours: 7.4 },
  4: { end: '18:30', hours: 10.5 },
  11: { end: '11:00', hours: 3 },
  14: { end: '11:00', hours: 3 },
  16: { end: '17:30', hours: 9.5 },
  17: { end: '15:24', hours: 7.4 },
  18: { end: '14:00', hours: 6 },
  19: { end: '15:24', hours: 7.4 },
  20: { end: '15:24', hours: 7.4 },
  23: { end: '16:24', hours: 8.4 },
  24: { end: '16:24', hours: 8.4 },
  25: { end: '16:24', hours: 8.4 },
  26: { end: '15:24', hours: 7.4 },
  27: { end: '15:24', hours: 7.4 },
  30: { end: '15:24', hours: 7.4 },
  31: { end: '16:24', hours: 8.4 },
}

const EXPECTED_DAYS: Record<number, number> = {
  2: 0.6, 3: 0, 4: 1.6, 5: 0, 6: 0, 9: 0, 10: -7.4, 11: 0, 12: 0, 13: -7.4, 14: 3,
  16: 0.6, 17: 0, 18: -1.4, 19: 0, 20: 0, 23: 1, 24: 1, 25: 1, 26: 0, 27: 0, 30: 0, 31: 0.6,
}

function marchInputs() {
  const days = new Map<string, SkemaDayRow>()
  const dailyNorm = new Map<string, number | null>()
  for (let d = 1; d <= 31; d++) {
    const weekend = [0, 6].includes(new Date(2026, 2, d).getDay())
    const norm = weekend ? 0 : 7.4
    dailyNorm.set(iso(d), norm)
    days.set(iso(d), {
      date: iso(d),
      plannedHours: norm,
      closureDay: d === 10,
      customaryDay: d === 11 || d === 12,
      customaryDayHours: d === 11 ? 3.7 : d === 12 ? 7.4 : 0,
      onFlexScheme: !(d >= 23 && d <= 25),
      flexDailyCreditCapHours: d <= 15 ? 9 : 8,
    })
  }
  const cellValues = new Map<string, number>([
    [`VACATION:${iso(5)}`, 7.4],
    [`LEAVE_WITHOUT_PAY:${iso(6)}`, 7.4],
    [`CARE_DAY:${iso(9)}`, 7.4],
    [`VACATION:${iso(11)}`, 7.4],
  ])
  const workIntervals = new Map<string, { start: string; end: string }[]>()
  for (const [day, { end, hours }] of Object.entries(CLOCK)) {
    cellValues.set(`PRJ:${iso(Number(day))}`, hours)
    workIntervals.set(iso(Number(day)), [{ start: '08:00', end }])
  }
  return {
    year: 2026,
    month: 3,
    cellValues,
    projectKeys: new Set(['PRJ']),
    absenceKeys: new Set(['VACATION', 'LEAVE_WITHOUT_PAY', 'CARE_DAY']),
    workIntervals,
    dailyNorm,
    days,
    blankDays: new Set([iso(13)]),
  }
}

describe('useSkema: the hand-worked March month (S155 A-2)', () => {
  it('gives each day its hand-worked difference, and only the days on the scheme reach the total of -9.80', () => {
    const diffs = computeDayDiffs(marchInputs())

    expect(Object.fromEntries([...diffs].map(([date, d]) => [Number(date.slice(8)), d.diff]))).toEqual(EXPECTED_DAYS)
    expect([...diffs].filter(([, d]) => !d.flex).map(([date]) => date)).toEqual([iso(23), iso(24), iso(25)])
    expect(computeMonthDiffTotal(diffs)).toBe(-9.8)
  })
})
