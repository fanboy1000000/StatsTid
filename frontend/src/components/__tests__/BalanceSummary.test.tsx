// S72 / TASK-7205 — component-level tests for the 4-card balance strip
// (design_handoff_skema README §2; SPRINT-72 R10 + owner ruling D-A). The
// page-level integration pins (R2 grid reconciliation over live state, the
// null-feriedage skip end-to-end) live in pages/__tests__/SkemaPage.test.tsx;
// this file pins the COMPONENT contract plus the pure useBalanceSummary
// derivation helpers it consumes.
import { describe, it, expect } from 'vitest'
import { render, screen } from '@testing-library/react'
import { BalanceSummary } from '../BalanceSummary'
import {
  computeMonthFlexDelta,
  deriveMonthAbsenceUsage,
  type BalanceSummary as BalanceSummaryData,
  type MonthAbsenceUsage,
} from '../../hooks/useBalanceSummary'
import type { SkemaDayRow } from '../../hooks/useSkema'
import { march, FRIDAYS, WEEKDAYS } from '../../test/skemaMonthFixtures'

// S120 / TASK-12001 mock re-anchoring — the fixture mirrors the SPEC
// `BalanceSummaryResponse`: the served scalars the deleted hand-written type
// omitted (employeeId/year/month), the REQUIRED `overtimeBalance` (null-valued
// when the agreement has none) and each row's REQUIRED nullable `settlement`
// (null = unsettled — the additive S120 surfacing; display-only). No behavior
// pin changed — only the mock SHAPE grew to the wire truth.
const summaryData: BalanceSummaryData = {
  employeeId: 'emp001',
  periodVersion: 2,
  year: 2026,
  month: 3,
  flexBalance: 4.2,
  flexBalanceMonth: '2026-02', // S146: the month the headline is as-of (latest settled)
  flexOutcome: null,
  // Deliberately DIFFERENT from any month aggregate: /summary's flexDelta is the
  // LAST event's delta (R10/Reviewer W3) — the component must NEVER render it on
  // the "Denne måned" sub-line.
  flexDelta: 99.9,
  vacationDaysUsed: 5,
  vacationDaysEntitlement: 25,
  normHoursExpected: 162.8,
  normHoursActual: 155.0,
  overtimeHours: 2.0,
  agreementCode: 'AC',
  hasMerarbejde: true,
  entitlements: [
    { type: 'VACATION', label: 'Ferie', totalQuota: 25, used: 8, planned: 0, carryoverIn: 3, remaining: 17, earned: 20.8, entitlementYear: 2025, settlement: null },
    { type: 'SPECIAL_HOLIDAY', label: 'Særlige feriedage', totalQuota: 5, used: 1, planned: 0, carryoverIn: 0, remaining: 4, earned: 5, entitlementYear: 2025, settlement: null },
    { type: 'CARE_DAY', label: 'Omsorgsdage', totalQuota: 2, used: 0, planned: 0, carryoverIn: 0, remaining: 2, earned: 2, entitlementYear: 2026, settlement: null },
    // An age-eligible extra entitlement — must NOT become a 5th card (R10:
    // the dynamic additional-entitlement cards are removed from Skema).
    { type: 'SENIOR_DAY', label: 'Seniordage', totalQuota: 2, used: 0, planned: 0, carryoverIn: 0, remaining: 2, earned: 2, entitlementYear: 2026, settlement: null },
  ],
  overtimeBalance: null,
}

const usage = (entries: [string, MonthAbsenceUsage][]) => new Map(entries)

type StripProps = Parameters<typeof BalanceSummary>[0]

function renderStrip(overrides: Partial<StripProps> = {}) {
  const props: StripProps = {
    data: summaryData,
    loading: false,
    month: 3,
    monthFlexDelta: -0.1,
    fullDayNormAtMonthEnd: 7.4,
    monthAbsenceUsage: usage([['VACATION', { hours: 14.8, days: 2 }]]),
    ...overrides,
  }
  return render(<BalanceSummary {...props} />)
}

describe('BalanceSummary — the fixed 4-card strip (R10)', () => {
  it('renders EXACTLY the 4 handoff cards: Flex saldo, Ferie, Særlige feriedage, Omsorgsdage', () => {
    const { container } = renderStrip()
    expect(screen.getByText('Flex saldo')).toBeInTheDocument()
    expect(screen.getByText('Ferie')).toBeInTheDocument()
    expect(screen.getByText('Særlige feriedage')).toBeInTheDocument()
    expect(screen.getByText('Omsorgsdage')).toBeInTheDocument()
    expect(container.querySelectorAll('[class*="card"]').length).toBe(4)
  })

  it('R10 information relocation: the old Normtimer / Merarbejde / additional-entitlement cards are GONE', () => {
    renderStrip()
    expect(screen.queryByText('Normtimer')).toBeNull()
    expect(screen.queryByText('Merarbejde')).toBeNull()
    expect(screen.queryByText('Overarbejde')).toBeNull()
    // SENIOR_DAY entitlement served but renders no card
    expect(screen.queryByText('Seniordage')).toBeNull()
  })

  it('renders nothing when no /summary data and not loading; 4 skeletons while loading', () => {
    const { container } = renderStrip({ data: null })
    expect(container.innerHTML).toBe('')
    const { container: loadingContainer } = renderStrip({ data: null, loading: true })
    expect(loadingContainer.querySelectorAll('[class*="skeleton"]').length).toBeGreaterThanOrEqual(4)
  })
})

describe('BalanceSummary — Flex card (R10 HYBRID sourcing)', () => {
  it('headline comes from /summary flexBalance, green when ≥ 0', () => {
    renderStrip()
    const num = screen.getByText('+4,2')
    expect(num.className).toContain('pos')
  })

  // S146 / TASK-14608 (AC-C9) — kind F: both fail on the pre-S146 card, which showed no month
  // and rendered `data.flexBalance` unguarded (a null balance would have thrown / shown "0,0").
  it('S146: names the SETTLED month the headline is as-of — "pr. februar 2026" (may differ from the viewed month)', () => {
    renderStrip()
    expect(screen.getByTestId('flex-balance-month').textContent).toBe('pr. februar 2026')
    expect(screen.queryByTestId('flex-balance-none')).toBeNull()
  })

  it('S146: no settled month -> "ingen afregnet måned" and NO number on the headline', () => {
    renderStrip({ data: { ...summaryData, flexBalance: null, flexBalanceMonth: null } })
    expect(screen.getByTestId('flex-balance-none').textContent).toBe('ingen afregnet måned')
    expect(screen.queryByTestId('flex-balance-month')).toBeNull()
    expect(screen.queryByText('+4,2')).toBeNull()
    expect(screen.queryByText('0,0')).toBeNull()
  })

  it('headline turns red when the /summary saldo is negative', () => {
    renderStrip({ data: { ...summaryData, flexBalance: -1.5 } })
    const num = screen.getByText('-1,5')
    expect(num.className).toContain('neg')
  })

  it('"Denne måned" renders the MONTH-GET-DERIVED prop — never /summary.flexDelta (the last-event delta)', () => {
    renderStrip({ monthFlexDelta: -0.1 })
    const flexCard = screen.getByText('Flex saldo').closest('div') as HTMLElement
    expect(flexCard.textContent).toContain('Denne måned -0,1 t')
    // /summary.flexDelta is 99.9 — must appear NOWHERE
    expect(flexCard.textContent).not.toContain('99,9')
  })

  it('"Dagsnorm ultimo" sub-line renders the served fullDayNormAtMonthEnd (C-1: labelled as the month-end share)', () => {
    renderStrip()
    const flexCard = screen.getByText('Flex saldo').closest('div') as HTMLElement
    expect(flexCard.textContent).toContain('Dagsnorm ultimo 7,4 t')
  })

  it('"Denne måned" em-dashes when month data is unavailable (null prop)', () => {
    renderStrip({ monthFlexDelta: null })
    const flexCard = screen.getByText('Flex saldo').closest('div') as HTMLElement
    expect(flexCard.textContent).toContain('Denne måned —')
  })
})

describe('BalanceSummary — D-A hours-first day cards', () => {
  it('D-A: headline = days_available × fullDayNormAtMonthEnd "t tilbage", sub = "<days> dage"', () => {
    renderStrip()
    const ferieCard = screen.getByText('Ferie').closest('div') as HTMLElement
    // 17 × 7,4 = 125,8
    expect(ferieCard.textContent).toContain('125,8')
    expect(ferieCard.textContent).toContain('t tilbage')
    expect(ferieCard.textContent).toContain('17 dage')
    const saerligCard = screen.getByText('Særlige feriedage').closest('div') as HTMLElement
    expect(saerligCard.textContent).toContain('29,6') // 4 × 7,4
    expect(saerligCard.textContent).toContain('4 dage')
    const omsorgCard = screen.getByText('Omsorgsdage').closest('div') as HTMLElement
    expect(omsorgCard.textContent).toContain('14,8') // 2 × 7,4
    expect(omsorgCard.textContent).toContain('2 dage')
  })

  it('D-A fail-soft pin: a NULL norm scalar em-dashes the hours headline while the DAYS value still shows', () => {
    renderStrip({ fullDayNormAtMonthEnd: null })
    const ferieCard = screen.getByText('Ferie').closest('div') as HTMLElement
    const headline = ferieCard.querySelector('[class*="num"]') as HTMLElement
    expect(headline.textContent).toBe('—') // no client-side norm math, ever
    expect(ferieCard.textContent).toContain('t tilbage')
    expect(ferieCard.textContent).toContain('17 dage') // the day-based record stays visible
    expect(ferieCard.textContent).not.toContain('125,8')
  })

  it('"Afholdt i <måned>" renders the month-GET-derived usage (hours · days) with the lowercase Danish month', () => {
    renderStrip({
      monthAbsenceUsage: usage([
        ['VACATION', { hours: 14.8, days: 2 }],
        ['CARE_DAY', { hours: 7.4, days: 1 }],
      ]),
    })
    const ferieCard = screen.getByText('Ferie').closest('div') as HTMLElement
    expect(ferieCard.textContent).toContain('Afholdt i marts 14,8 t · 2 dage')
    const omsorgCard = screen.getByText('Omsorgsdage').closest('div') as HTMLElement
    expect(omsorgCard.textContent).toContain('Afholdt i marts 7,4 t · 1 dage')
    // No usage entry → zero line, not a crash
    const saerligCard = screen.getByText('Særlige feriedage').closest('div') as HTMLElement
    expect(saerligCard.textContent).toContain('Afholdt i marts 0 t · 0 dage')
  })
})

// S156 / 15603 (C-11): both vacation cards count to the end of the month shown, and say so.
describe('BalanceSummary — the vacation cards say "ved månedens udgang" (S156 C-11)', () => {
  const card = (name: string) => screen.getByText(name).closest('div') as HTMLElement

  it('Ferie and Særlige feriedage carry it beside their days', () => {
    renderStrip()
    // The yearly table subtracts only what is taken by then, so the card says that it subtracts everything.
    expect(card('Ferie').textContent).toContain('17 dage ved månedens udgang, når alt registreret er trukket fra')
    expect(card('Særlige feriedage').textContent).toContain('4 dage ved månedens udgang, når alt registreret er trukket fra')
  })

  it('Omsorgsdage, which is not named by C-11, is unchanged', () => {
    renderStrip()
    expect(card('Omsorgsdage').textContent).toContain('2 dage')
    expect(card('Omsorgsdage').textContent).not.toContain('ved månedens udgang')
  })
})

// ── The pure month-GET derivation helpers (useBalanceSummary) ──

describe('deriveMonthAbsenceUsage (R10)', () => {
  it('sums hours per type and SKIPS null-feriedage rows in the days sum (ADR-032 zero-norm days)', () => {
    const result = deriveMonthAbsenceUsage([
      { absenceType: 'VACATION', hours: 7.4, feriedage: 1 },
      { absenceType: 'VACATION', hours: 3.7, feriedage: 0.5 },
      // ADR-032 persists null feriedage on zero-norm days — hours count, days do NOT
      { absenceType: 'VACATION', hours: 2.0, feriedage: null },
      // absent field behaves like null (pre-7201 fixtures)
      { absenceType: 'CARE_DAY', hours: 7.4 },
    ])
    expect(result.get('VACATION')).toEqual({ hours: 13.1, days: 1.5 })
    expect(result.get('CARE_DAY')).toEqual({ hours: 7.4, days: 0 })
  })

  it('handles undefined input (no served absences)', () => {
    expect(deriveMonthAbsenceUsage(undefined).size).toBe(0)
  })

  it('S72 Step-7a Reviewer W1: SPECIAL_HOLIDAY_ALLOWANCE rows aggregate under the SPECIAL_HOLIDAY entitlement key (EntitlementMapping mirror)', () => {
    const result = deriveMonthAbsenceUsage([
      // the absence type the projection actually carries for særlige feriedage
      { absenceType: 'SPECIAL_HOLIDAY_ALLOWANCE', hours: 7.4, feriedage: 1 },
      { absenceType: 'SPECIAL_HOLIDAY', hours: 3.7, feriedage: 0.5 },
      // an unmapped type stays under its own key
      { absenceType: 'SICK_DAY', hours: 7.4 },
    ])
    expect(result.get('SPECIAL_HOLIDAY')).toEqual({ hours: 11.1, days: 1.5 })
    expect(result.has('SPECIAL_HOLIDAY_ALLOWANCE')).toBe(false)
    expect(result.get('SICK_DAY')).toEqual({ hours: 7.4, days: 0 })
  })
})

describe('computeMonthFlexDelta (R2 arithmetic — the grid Diff total mirror)', () => {
  const dailyNorm = new Map<string, number | null>([
    ['2026-03-02', 7.4], // Monday
    ['2026-03-03', 7.4],
    ['2026-03-04', 7.4],
    ['2026-03-07', 0], // Saturday
  ])
  // The served day rows: planned = the norm, no custom, on the flex scheme.
  const days = new Map<string, SkemaDayRow>(
    [...dailyNorm].map(([date, hours]) => [
      date,
      { date, plannedHours: hours, closureDay: false, customaryDay: false, customaryDayHours: 0, onFlexScheme: true, flexDailyCreditCapHours: null },
    ]),
  )
  const base = {
    year: 2026,
    month: 3,
    projectKeys: new Set(['DRIFT']),
    absenceKeys: new Set(['VACATION']),
    workIntervals: new Map(),
    dailyNorm,
    days,
  }

  it('a full-absence day contributes 0,0 and a no-registration day contributes NOTHING (the two R2 pins)', () => {
    const delta = computeMonthFlexDelta({
      ...base,
      cellValues: new Map([['VACATION:2026-03-02', 7.4]]),
      // 2026-03-03 has NO registration → skipped (NOT −7,4)
    })
    expect(delta).toBe(0)
  })

  it('worked = clock intervals against the served norm', () => {
    const delta = computeMonthFlexDelta({
      ...base,
      cellValues: new Map(),
      workIntervals: new Map([['2026-03-02', [{ start: '08:00', end: '16:00' }]]]), // worked 8.0 vs 7.4 → +0.6
    })
    expect(delta).toBe(0.6)
  })

  it('days with a null/missing norm are skipped even when they carry data (R1)', () => {
    const delta = computeMonthFlexDelta({
      ...base,
      dailyNorm: new Map([['2026-03-02', null]]),
      cellValues: new Map([['DRIFT:2026-03-02', 5]]),
    })
    expect(delta).toBe(0)
  })

  it('an allocation-only day still registers against the norm (allocated counts as "has registration")', () => {
    const delta = computeMonthFlexDelta({
      ...base,
      cellValues: new Map([['DRIFT:2026-03-02', 5]]),
    })
    // has registration (allocated 5) but worked 0 + absence 0 − 7.4 = −7.4
    expect(delta).toBe(-7.4)
  })
})

// S150 / TASK-15053 — why the balance moved: the recorded month's `flexOutcome`. Kind N (names the
// member this sprint's contract adds). Expected wording is the brief's (R-D63, C-4); the removed
// hours key on `capRemovedHours` alone, never on `capState`.
describe('BalanceSummary — the recorded month\'s flex outcome (S150 TASK-15053)', () => {
  type Outcome = NonNullable<BalanceSummaryData['flexOutcome']>
  const outcome = (over: Partial<Outcome> = {}): Outcome => ({
    capState: 'WITHIN_CAP',
    capRemovedHours: 0,
    exitKind: null,
    exitDate: null,
    exitForfeitedHours: null,
    exitDeficitHours: null,
    minusCapBreachHours: null,
    dailyCapExcessHours: 0,
    ...over,
  })
  const shown = (over: Partial<Outcome>) => {
    renderStrip({ data: { ...summaryData, flexOutcome: outcome(over) } })
    return screen.queryByTestId('flex-outcome')?.textContent ?? ''
  }

  it('L-1 (N) FORFEITED: names the hours removed at the cap, not "forfeited" and no raw enum', () => {
    const t = shown({ capState: 'FORFEITED', capRemovedHours: 12 })
    expect(t).toContain('Fjernet ved flexgrænsen: 12 t')
    expect(t).not.toContain('FORFEITED')
    expect(t).not.toContain('Ingen flexgrænse')
  })

  it('L-2 (N) removed hours show whatever the last cap test says: WITHIN_CAP with 10 h removed', () => {
    expect(shown({ capState: 'WITHIN_CAP', capRemovedHours: 10 })).toContain('Fjernet ved flexgrænsen: 10 t')
  })

  it('L-2b (N) NO_CAP_CONFIGURED with removed hours never says "Ingen flexgrænse"', () => {
    const t = shown({ capState: 'NO_CAP_CONFIGURED', capRemovedHours: 10 })
    expect(t).toContain('Fjernet ved flexgrænsen: 10 t')
    expect(t).not.toContain('Ingen flexgrænse')
  })

  it('L-3 (N) PAID_1_1 says the cap pays the hours out 1:1', () => {
    expect(shown({ capState: 'PAID_1_1', capRemovedHours: 4 })).toContain(
      'Fjernet ved flexgrænsen: 4 t (flexgrænsen udbetaler timerne 1:1)',
    )
  })

  it('L-4 (N) NO_CAP_CONFIGURED with nothing removed says "Ingen flexgrænse"', () => {
    expect(shown({ capState: 'NO_CAP_CONFIGURED' })).toBe('Ingen flexgrænse')
  })

  it('L-5 (N) OFF_SCHEME says "Ikke på flexordning"', () => {
    expect(shown({ capState: 'OFF_SCHEME' })).toBe('Ikke på flexordning i den afregnede måned')
  })

  it('L-5b (R) a WITHIN_CAP month with nothing removed renders no outcome block', () => {
    renderStrip({ data: { ...summaryData, flexOutcome: outcome() } })
    expect(screen.queryByTestId('flex-outcome')).toBeNull()
  })

  it('L-6 (N) a leaver\'s exit names the month, never a day; the two sums show when above 0', () => {
    const t = shown({ exitKind: 'LEAVER', exitDate: null, exitForfeitedHours: 5.5, exitDeficitHours: 0 })
    expect(t).toContain('Fratrådt: flexsaldoen er gjort op i måneden')
    expect(t).toContain('Bortfaldet ved afregningen: 5,5 t')
    expect(t).not.toContain('Minus ved afregningen')
    expect(t).not.toContain('LEAVER')
  })

  it('L-7 (N) leaving the scheme shows its date; a deficit is noted and not deducted', () => {
    const t = shown({ exitKind: 'LEFT_SCHEME', exitDate: '2026-02-09', exitForfeitedHours: 0, exitDeficitHours: 3 })
    expect(t).toContain('Udtrådt af flexordningen den 9. februar 2026: flexsaldoen er gjort op')
    expect(t).toContain('Minus ved afregningen: 3 t (noteret, ikke trukket)')
    expect(t).not.toContain('LEFT_SCHEME')
  })

  it('L-8 (N) the minus-cap breach shows as a number above 0', () => {
    expect(shown({ minusCapBreachHours: 2.5 })).toContain('Under minusgrænsen med 2,5 t')
  })

  it('L-8a (N) a null breach is "not measured" and renders nothing, not 0', () => {
    renderStrip({ data: { ...summaryData, flexOutcome: outcome({ minusCapBreachHours: null }) } })
    expect(screen.queryByTestId('flex-outcome')).toBeNull()
  })

  it('L-8b (N) a breach of 0 renders nothing', () => {
    renderStrip({ data: { ...summaryData, flexOutcome: outcome({ minusCapBreachHours: 0 }) } })
    expect(screen.queryByTestId('flex-outcome')).toBeNull()
  })

  it('L-9 (N) hours a daily cap left out show', () => {
    expect(shown({ dailyCapExcessHours: 0.75 })).toContain('Timer over den daglige grænse, ikke talt med: 0,8 t')
  })

  it('L-11 (N) LEFT_SCHEME with no date names the month, not a day', () => {
    const t = shown({ exitKind: 'LEFT_SCHEME', exitDate: null })
    expect(t).toBe('Udtrådt af flexordningen i måneden: flexsaldoen er gjort op')
  })

  it('L-12 (N) a figure that rounds to 0,0 is not a line: removed hours, both exit sums, the breach and the daily excess', () => {
    renderStrip({
      data: {
        ...summaryData,
        flexOutcome: outcome({
          capRemovedHours: 0.04,
          exitForfeitedHours: 0.04,
          exitDeficitHours: 0.03,
          minusCapBreachHours: 0.04,
          dailyCapExcessHours: 0.04,
        }),
      },
    })
    expect(screen.queryByTestId('flex-outcome')).toBeNull()
  })

  it('L-12b (N) a figure that rounds to 0,1 still shows', () => {
    expect(shown({ capRemovedHours: 0.05 })).toContain('Fjernet ved flexgrænsen: 0,1 t')
  })

  it('L-13 (R) flexOutcome set but no flexBalance: the card says no settled month and shows no outcome lines', () => {
    renderStrip({ data: { ...summaryData, flexBalance: null, flexOutcome: outcome({ capState: 'OFF_SCHEME', capRemovedHours: 3 }) } })
    expect(screen.getByTestId('flex-balance-none')).toBeInTheDocument()
    expect(screen.queryByTestId('flex-outcome')).toBeNull()
  })

  it('L-10 (R) no recorded month (flexOutcome null) shows no outcome and the "ingen afregnet måned" text', () => {
    renderStrip({ data: { ...summaryData, flexBalance: null, flexBalanceMonth: null, flexOutcome: null } })
    expect(screen.queryByTestId('flex-outcome')).toBeNull()
    expect(screen.getByTestId('flex-balance-none')).toBeInTheDocument()
  })
})

// S150 / TASK-15062 — the EXCEPTION month (ADR-043 D6; OQ-W2e-1 = (b), R-D73 item 3). Kind N.
// The line shows whenever capState is EXCEPTION, independently of the removed-hours line: under
// (b) an exception month can also hold hours removed by an earlier, pre-exit test.
describe('BalanceSummary - the EXCEPTION month (S150 TASK-15062)', () => {
  type Outcome = NonNullable<BalanceSummaryData['flexOutcome']>
  const outcome = (over: Partial<Outcome> = {}): Outcome => ({
    capState: 'EXCEPTION',
    capRemovedHours: 0,
    exitKind: null,
    exitDate: null,
    exitForfeitedHours: null,
    exitDeficitHours: null,
    minusCapBreachHours: null,
    dailyCapExcessHours: 0,
    ...over,
  })
  const shown = (over: Partial<Outcome>) => {
    renderStrip({ data: { ...summaryData, flexOutcome: outcome(over) } })
    return screen.queryByTestId('flex-outcome')?.textContent ?? ''
  }
  const LINE = 'Undtagelse fra flexgrænsen: timerne over grænsen blev ikke fjernet ved månedens udgang'

  it('exception line: EXCEPTION shows its line, with no raw enum', () => {
    const t = shown({})
    expect(t).toContain(LINE)
    expect(t).not.toContain('EXCEPTION')
  })

  it('exception line: EXCEPTION with earlier removed hours shows both lines (the line is not keyed on the removed hours)', () => {
    const t = shown({ capRemovedHours: 3 })
    expect(t).toContain(LINE)
    expect(t).toContain('Fjernet ved flexgrænsen: 3 t')
  })

  it('exception line: the line does not show under FORFEITED', () => {
    expect(shown({ capState: 'FORFEITED', capRemovedHours: 3 })).not.toContain('Undtagelse fra flexgrænsen')
  })
})

// S154 GUARD TASK-15410-T (A-18, "an unsent month is unchanged"; REF A4): with no accepted day listed, a
// blank weekday adds nothing to "Denne måned". Passes on the base. Mutation: the one-day arithmetic counts
// a blank weekday whether or not the server listed it (the card shows +3,0).
describe('BalanceSummary — blank weekdays of a month that is not sent (S154)', () => {
  it('18 worked days and 4 blank Fridays show +26,6', () => {
    const month = march({ norm: () => 5.92, worked: WEEKDAYS.filter((d) => !FRIDAYS.includes(d)) })
    const delta = computeMonthFlexDelta({
      year: 2026,
      month: 3,
      cellValues: new Map(),
      projectKeys: new Set(),
      absenceKeys: new Set(),
      workIntervals: new Map(month.workTime.map((w) => [w.date, w.intervals])),
      dailyNorm: new Map(month.dailyNorm.map((n) => [n.date, n.hours])),
      days: new Map(month.days.map((d) => [d.date, d])),
    })

    const { container } = renderStrip({ monthFlexDelta: delta })

    expect(container.textContent).toContain('Denne måned +26,6 t')
  })
})
