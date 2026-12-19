// S72 / TASK-7202 — component-level tests for the restructured Skema grid
// (design_handoff_skema README §3). Mocked props/handlers only (R13 layering: the
// end-to-end pins live in 7204/7205). Fixture Maps are created once per test and
// passed by reference (PAT-007 — referentially stable inputs, no per-render litter).
//
// March 2026 reference: Mar 1 = Sunday, Mar 2 = Monday, Mar 7 = Saturday,
// Mar 8 = Sunday, Mar 11 = Wednesday. Row tds: [0] = label, [1..31] = days,
// [32] = trailing Sum cell.
import { render as rtlRender, fireEvent, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState, type ReactElement } from 'react'
import { SkemaGrid, type SkemaDaysMap } from '../SkemaGrid'
import { CalendarTestProvider } from '../../test/renderWithCalendar'
import { forceTestTimeZone, restoreTestTimeZone } from '../../lib/__tests__/testTimeZone'
import type { SkemaRow, SkemaRowPreferences } from '../../types'
import type { SkemaDayRow } from '../../hooks/useSkema'

// S143 / TASK-14303 — SkemaGrid now reads "today" via `useCalendarToday()` (the shared calendar
// seam, `contexts/CalendarContext.tsx`), never `new Date()`, so every render in this file needs a
// mounted provider or the hook throws (by design — see the context's own throw-outside-provider
// guard). `render` is shadowed HERE, once, rather than editing each of this file's ~50 call sites:
// every existing `render(<Foo/>)` call keeps working unchanged, now wrapped in
// `CalendarTestProvider`. A hand-written literal, unrelated to any fixture arithmetic — most tests
// in this file don't exercise "today" at all, so any fixed March 2026 day is fine; the one test
// that DOES care about "today" (the highlight pin below) passes its own value as the second arg.
const DEFAULT_TODAY = '2026-03-15'

function render(ui: ReactElement, today: string = DEFAULT_TODAY) {
  return rtlRender(<CalendarTestProvider today={today}>{ui}</CalendarTestProvider>)
}

const mockRows: SkemaRow[] = [
  { type: 'project', key: 'DRIFT', label: 'Drift' },
  { type: 'project', key: 'PROJ-2', label: 'Udvikling' },
  { type: 'absence', key: 'VACATION', label: 'Ferie' },
]

// S120 mock re-anchoring: `fullDayOnly` is REQUIRED on the spec row-preference
// absence rows (the deleted hand-written type marked it optional) — the
// fixtures carry `false` explicitly; no behavior pin changed.
const prefsAll: SkemaRowPreferences = {
  configured: true,
  projects: [
    { projectId: 'p1', projectCode: 'DRIFT', projectName: 'Drift', sortOrder: 0 },
    { projectId: 'p2', projectCode: 'PROJ-2', projectName: 'Udvikling', sortOrder: 1 },
  ],
  absenceTypes: [{ type: 'VACATION', label: 'Ferie', fullDayOnly: false, sortOrder: 0 }],
}

const prefsHideDrift: SkemaRowPreferences = {
  configured: true,
  projects: [{ projectId: 'p2', projectCode: 'PROJ-2', projectName: 'Udvikling', sortOrder: 0 }],
  absenceTypes: [{ type: 'VACATION', label: 'Ferie', fullDayOnly: false, sortOrder: 0 }],
}

/** The served day rows for a set of norms, as a day before W2d reads: planned hours = the norm, no
    paid custom, no closure, on the flex scheme. `over` changes every row. */
function daysFor(norms: ReadonlyMap<string, number | null>, over: Partial<SkemaDayRow> = {}): SkemaDaysMap {
  return new Map(
    [...norms].map(([date, hours]) => [
      date,
      { date, plannedHours: hours, closureDay: false, customaryDay: false, customaryDayHours: 0, onFlexScheme: true, flexDailyCreditCapHours: null, ...over },
    ]),
  )
}

/** Renders the grid; a test that passes `dailyNorm` and no `servedDays` gets `daysFor(dailyNorm)`. */
function renderGrid(
  overrides: Partial<Parameters<typeof SkemaGrid>[0]> = {},
  today: string = DEFAULT_TODAY,
) {
  return render(
    <SkemaGrid
      year={2026}
      month={3}
      rows={mockRows}
      cellValues={new Map()}
      readOnly={false}
      onCellChange={vi.fn()}
      servedDays={overrides.dailyNorm ? daysFor(overrides.dailyNorm) : undefined}
      {...overrides}
    />,
    today,
  )
}

/** Find a tbody row by the exact start of its label cell. */
function rowByLabel(container: HTMLElement, label: string): HTMLElement {
  const rows = Array.from(container.querySelectorAll('tbody tr'))
  const row = rows.find((r) => r.querySelector('td')?.textContent?.startsWith(label))
  expect(row).toBeTruthy()
  return row as HTMLElement
}

/** Day cell of a row: [0] = label, [day] = day-of-month, [last] = Sum. */
function dayCell(row: HTMLElement, day: number): HTMLElement {
  return row.querySelectorAll('td')[day] as HTMLElement
}

function sumCell(row: HTMLElement): HTMLElement {
  const cells = row.querySelectorAll('td')
  return cells[cells.length - 1] as HTMLElement
}

afterEach(() => {
  vi.unstubAllGlobals()
  vi.useRealTimers()
})

describe('SkemaGrid — structure', () => {
  it('renders 33 header columns for March 2026 with Dato and Sum labels', () => {
    const { container } = renderGrid()
    const headerCells = container.querySelectorAll('thead th')
    expect(headerCells.length).toBe(33) // 1 label + 31 days + 1 sum
    expect(headerCells[0].textContent).toBe('Dato')
    expect(headerCells[32].textContent).toBe('Sum')
  })

  it('renders the handoff row order: Diff → Reg. Arbejdstid → divider → Projekter band → project rows → Ferie og fravær band → absence rows → I alt', () => {
    const { container } = renderGrid()
    const trs = Array.from(container.querySelectorAll('tbody tr'))
    expect(trs.length).toBe(9)
    expect(trs[0].className).toContain('diffRow')
    expect(trs[0].querySelector('td')?.textContent).toBe('Diff. fra normtid')
    expect(trs[1].className).toContain('workRow')
    expect(trs[1].querySelector('td')?.textContent).toBe('Reg. Arbejdstid')
    expect(trs[2].className).toContain('dividerRow')
    expect(trs[2].textContent).toBe('') // no label, no gap — a pure rule
    expect(trs[3].className).toContain('bandRow')
    expect(trs[3].textContent).toContain('Projekter')
    expect(trs[4].querySelector('td')?.textContent).toBe('Drift')
    expect(trs[5].querySelector('td')?.textContent).toBe('Udvikling')
    expect(trs[6].className).toContain('bandRow')
    expect(trs[6].textContent).toContain('Ferie og fravær')
    expect(trs[7].querySelector('td')?.textContent).toBe('Ferie')
    expect(trs[8].className).toContain('totalRow')
    expect(trs[8].querySelector('td')?.textContent).toBe('I alt')
  })

  it('accepts the legacy page props (the workIntervals change handler) without rendering the retired Tilføj periode / Tilføj timer rows', () => {
    const { container } = renderGrid({
      workIntervals: new Map([['2026-03-02', [{ start: '08:00', end: '14:00' }]]]),
      onWorkIntervalsChange: vi.fn(),
      // no onOpenDay — the pre-7205 page; the interactive row renders as data
    })
    expect(screen.queryByText(/Tilføj periode/)).toBeNull()
    expect(screen.queryByText(/Tilføj timer/)).toBeNull()
    // Without onOpenDay the work row has no click targets.
    const workRow = rowByLabel(container, 'Reg. Arbejdstid')
    expect(workRow.querySelectorAll('button').length).toBe(0)
    // The legacy-supplied work time still feeds the arithmetic: 6h worked,
    // nothing allocated → under-allocated remainder "6,0" on Mar 2.
    expect(dayCell(workRow, 2).textContent).toBe('6,0')
  })

  it('renders an informational row note (e.g. "hele dage") after the label when provided', () => {
    const rows: SkemaRow[] = [
      ...mockRows,
      { type: 'absence', key: 'CARE_DAY', label: 'Omsorgsdage', note: 'hele dage' },
    ]
    const { container } = renderGrid({ rows })
    const careRow = rowByLabel(container, 'Omsorgsdage')
    const note = careRow.querySelector('td span')
    expect(note?.className).toContain('rowNote')
    expect(note?.textContent).toBe('hele dage')
  })
})

describe('SkemaGrid — Diff. fra normtid (R2/R1 pins)', () => {
  it('R2 pin: a full-absence day renders 0,0 GREEN — the pre-S72 grid showed -7,4 red because absence hours were excluded from the diff basis', () => {
    const { container } = renderGrid({
      cellValues: new Map([['VACATION:2026-03-02', 7.4]]),
      dailyNorm: new Map([['2026-03-02', 7.4]]),
      readOnly: true,
    })
    const cell = dayCell(rowByLabel(container, 'Diff. fra normtid'), 2)
    expect(cell.textContent).toBe('0,0')
    const value = cell.querySelector('span') as HTMLElement
    expect(value.className).toContain('diffPos')
    expect(value.className).not.toContain('diffNeg')
  })

  it('R2 pin: a workday with NO registration at all renders BLANK — the pre-S72 grid deliberately surfaced the full -norm shortfall', () => {
    const { container } = renderGrid({
      dailyNorm: new Map([['2026-03-02', 7.4]]), // norm exists, nothing registered
    })
    expect(dayCell(rowByLabel(container, 'Diff. fra normtid'), 2).textContent).toBe('')
  })

  it('R1/R15 pin: a null-norm day (no dated profile covers it) renders blank even when work time is registered', () => {
    const { container } = renderGrid({
      dailyNorm: new Map([['2026-03-02', null]]),
      workIntervals: new Map([['2026-03-02', [{ start: '08:00', end: '14:00' }]]]),
    })
    expect(dayCell(rowByLabel(container, 'Diff. fra normtid'), 2).textContent).toBe('')
  })

  it('computes diff = worked + the absence the day has room for − served norm, green ≥ 0 / red < 0', () => {
    const { container } = renderGrid({
      workIntervals: new Map([
        ['2026-03-03', [{ start: '08:00', end: '14:00' }]], // Mar 3: 6 worked + vacation 2 bounded to the room 1,4 → 0,0 (S150 P-3: screen = payroll)
        ['2026-03-04', [{ start: '08:00', end: '12:00' }]], // Mar 4: 4 − 7,4 = −3,4
        ['2026-03-05', [{ start: '08:00', end: '16:00' }]], // Mar 5: 8 − 7,4 = +0,6
      ]),
      cellValues: new Map([['VACATION:2026-03-03', 2]]),
      dailyNorm: new Map([
        ['2026-03-03', 7.4],
        ['2026-03-04', 7.4],
        ['2026-03-05', 7.4],
      ]),
    })
    const diffRow = rowByLabel(container, 'Diff. fra normtid')
    expect(dayCell(diffRow, 3).textContent).toBe('0,0')
    const pos = dayCell(diffRow, 5).querySelector('span') as HTMLElement
    expect(pos.textContent).toBe('+0,6')
    expect(pos.className).toContain('diffPos')
    const neg = dayCell(diffRow, 4).querySelector('span') as HTMLElement
    expect(neg.textContent).toBe('-3,4')
    expect(neg.className).toContain('diffNeg')
  })

  // S150 / TASK-15005 (N-D; red under L-1: the served flag wired into the day total) — VACATION carries a
  // served fullDayOnly flag, but only CARE_DAY / SENIOR_DAY are whole-day by code, so VACATION keeps its
  // stored hours on a raised norm: 7,4 - 8,0 = -0,6, as payroll does.
  it('a served-flagged OTHER absence type keeps its stored hours: 7,4 against a norm of 8,0 shows -0,6', () => {
    const { container } = renderGrid({
      rows: [{ type: 'absence', key: 'VACATION', label: 'Ferie', fullDayOnly: true }],
      cellValues: new Map([['VACATION:2026-03-02', 7.4]]),
      dailyNorm: new Map([['2026-03-02', 8.0]]),
      readOnly: true,
    })
    expect(dayCell(rowByLabel(container, 'Diff. fra normtid'), 2).textContent).toBe('-0,6')
  })

  it('R2 pin: the trailing Diff total sums the RENDERED values only (blank days contribute nothing)', () => {
    const { container } = renderGrid({
      workIntervals: new Map([
        ['2026-03-03', [{ start: '08:00', end: '16:00' }]], // +0,6
        ['2026-03-04', [{ start: '08:00', end: '12:00' }]], // −3,4
      ]),
      // Mar 2 has a norm but NO registration → blank → NOT counted as −7,4.
      dailyNorm: new Map([
        ['2026-03-02', 7.4],
        ['2026-03-03', 7.4],
        ['2026-03-04', 7.4],
      ]),
    })
    const total = sumCell(rowByLabel(container, 'Diff. fra normtid'))
    expect(total.textContent).toBe('-2,8') // 0,6 − 3,4 — NOT −10,2
    expect((total.querySelector('span') as HTMLElement).className).toContain('diffNeg')
  })
})

describe('SkemaGrid — visibility-independence (R3 pins)', () => {
  const r3CellValues = new Map([
    ['DRIFT:2026-03-02', 4.4],
    ['PROJ-2:2026-03-02', 1.0],
  ])
  const r3Work = new Map([['2026-03-02', [{ start: '08:00', end: '15:24' }]]])
  const r3Norm = new Map<string, number | null>([['2026-03-02', 7.4]])

  function assertArithmetic(container: HTMLElement) {
    // Diff: worked 7,4 + absence 0 − norm 7,4 = 0,0
    expect(dayCell(rowByLabel(container, 'Diff. fra normtid'), 2).textContent).toBe('0,0')
    // Remainder: 7,4 − (4,4 + 1,0) = 2,0 — over ALL served project rows
    expect(dayCell(rowByLabel(container, 'Reg. Arbejdstid'), 2).textContent).toBe('2,0')
    // I alt: 5,4 over ALL served cells
    const totalRow = rowByLabel(container, 'I alt')
    expect(dayCell(totalRow, 2).textContent).toBe('5,4')
    expect(sumCell(totalRow).textContent).toBe('5,4')
  }

  it('R3 pin: Diff / remainder / I alt / grand total are IDENTICAL with a populated project hidden vs visible', () => {
    const visible = renderGrid({
      cellValues: r3CellValues,
      workIntervals: r3Work,
      dailyNorm: r3Norm,
      rowPreferences: prefsAll,
    })
    assertArithmetic(visible.container)
    expect(visible.container.textContent).toContain('Drift')
    visible.unmount()

    const hidden = renderGrid({
      cellValues: r3CellValues,
      workIntervals: r3Work,
      dailyNorm: r3Norm,
      rowPreferences: prefsHideDrift,
    })
    assertArithmetic(hidden.container) // byte-identical values
    // …but the populated DRIFT row is not RENDERED.
    const rows = Array.from(hidden.container.querySelectorAll('tbody tr'))
    expect(rows.some((r) => r.querySelector('td')?.textContent === 'Drift')).toBe(false)
  })

  it('R3 pin: the hidden-rows affordance appears exactly when hidden keys carry hours in the viewed month', () => {
    // Hidden DRIFT carries hours → the note appears.
    const withHours = renderGrid({
      cellValues: r3CellValues,
      rowPreferences: prefsHideDrift,
    })
    expect(withHours.container.textContent).toContain('1 skjulte rækker har timer i denne måned')
    withHours.unmount()

    // Hidden DRIFT has NO hours → no note.
    const noHours = renderGrid({
      cellValues: new Map([['PROJ-2:2026-03-02', 1.0]]),
      rowPreferences: prefsHideDrift,
    })
    expect(noHours.container.textContent).not.toContain('skjulte rækker')
    noHours.unmount()

    // No rowPreferences (R12 fallback — every served row renders) → no note.
    const noPrefs = renderGrid({ cellValues: r3CellValues })
    expect(noPrefs.container.textContent).not.toContain('skjulte rækker')
  })

  it('the affordance is a keyboard-reachable button that fires onOpenManager', () => {
    const onOpenManager = vi.fn()
    renderGrid({
      cellValues: r3CellValues,
      rowPreferences: prefsHideDrift,
      onOpenManager,
    })
    const note = screen.getByRole('button', {
      name: '1 skjulte rækker har timer i denne måned',
    })
    expect(note.className).toContain('hiddenNoteButton')
    fireEvent.click(note)
    expect(onOpenManager).toHaveBeenCalledTimes(1)
  })

  it('renders visible rows in rowPreferences sortOrder (not served order)', () => {
    const reversed: SkemaRowPreferences = {
      configured: true,
      projects: [
        { projectId: 'p2', projectCode: 'PROJ-2', projectName: 'Udvikling', sortOrder: 0 },
        { projectId: 'p1', projectCode: 'DRIFT', projectName: 'Drift', sortOrder: 1 },
      ],
      absenceTypes: [{ type: 'VACATION', label: 'Ferie', fullDayOnly: false, sortOrder: 0 }],
    }
    const { container } = renderGrid({ rowPreferences: reversed })
    const labels = Array.from(container.querySelectorAll('tbody tr'))
      .map((r) => r.querySelector('td')?.textContent)
    const udvikling = labels.indexOf('Udvikling')
    const drift = labels.indexOf('Drift')
    expect(udvikling).toBeGreaterThan(-1)
    expect(drift).toBeGreaterThan(udvikling)
  })
})

describe('SkemaGrid — Reg. Arbejdstid (interactive row)', () => {
  it('classifies ✓ / amber / over at the gate tolerance (R5: 2dp rounding, |Δ| < 0,005)', () => {
    const { container } = renderGrid({
      workIntervals: new Map([
        ['2026-03-02', [{ start: '08:00', end: '15:24' }]],
        ['2026-03-03', [{ start: '08:00', end: '15:24' }]],
        ['2026-03-04', [{ start: '08:00', end: '15:24' }]],
      ]),
      cellValues: new Map([
        ['DRIFT:2026-03-02', 7.398], // rounds to 7,4 → inside the gate tolerance → ✓
        ['DRIFT:2026-03-03', 5.4],   // under by 2,0 → amber number
        ['DRIFT:2026-03-04', 8.4],   // over by 1,0 → red "+1,0"
      ]),
      onOpenDay: vi.fn(),
    })
    const workRow = rowByLabel(container, 'Reg. Arbejdstid')

    const balanced = dayCell(workRow, 2).querySelector('button') as HTMLElement
    expect(balanced.textContent).toBe('✓')
    expect(balanced.className).toContain('workBalanced')

    const under = dayCell(workRow, 3).querySelector('button') as HTMLElement
    expect(under.textContent).toBe('2,0')
    expect(under.className).toContain('workUnder')

    const over = dayCell(workRow, 4).querySelector('button') as HTMLElement
    expect(over.textContent).toBe('+1,0')
    expect(over.className).toContain('workOver')

    // A day with no work and no allocation shows only the decorative "+" add hint (still clickable).
    const empty = dayCell(workRow, 5).querySelector('button') as HTMLElement
    expect(empty.textContent).toBe('+')
    const hint = empty.querySelector('span') as HTMLElement
    expect(hint.className).toContain('addHint')
    expect(hint.getAttribute('aria-hidden')).toBe('true')
  })

  it('fires onOpenDay with the dateKey when a day cell is clicked', () => {
    const onOpenDay = vi.fn()
    renderGrid({ onOpenDay })
    fireEvent.click(screen.getByRole('button', { name: 'Registrér arbejdstid 2026-03-02' }))
    expect(onOpenDay).toHaveBeenCalledTimes(1)
    expect(onOpenDay).toHaveBeenCalledWith('2026-03-02')
  })

  it('R12: in read-only mode the row renders as DATA — no buttons, no onOpenDay, label "Arbejdstid"', () => {
    const onOpenDay = vi.fn()
    const { container } = renderGrid({
      readOnly: true,
      onOpenDay,
      workIntervals: new Map([['2026-03-02', [{ start: '08:00', end: '15:24' }]]]),
      cellValues: new Map([['DRIFT:2026-03-02', 7.4]]),
    })
    const workRow = rowByLabel(container, 'Arbejdstid')
    expect(workRow.querySelectorAll('button').length).toBe(0)
    expect(dayCell(workRow, 2).textContent).toBe('✓') // still shows the data
    fireEvent.click(dayCell(workRow, 2))
    expect(onOpenDay).not.toHaveBeenCalled()
  })

  it('R11: date headers are NOT click targets — the trigger is the Arbejdstid cell only', () => {
    const onOpenDay = vi.fn()
    const { container } = renderGrid({ onOpenDay })
    expect(container.querySelectorAll('thead button').length).toBe(0)
    fireEvent.click(container.querySelectorAll('thead th')[2])
    expect(onOpenDay).not.toHaveBeenCalled()
  })

  it('the trailing Sum totals ONLY the amber (under-allocated) hours — over-allocated days never net against it', () => {
    const { container } = renderGrid({
      workIntervals: new Map([
        ['2026-03-02', [{ start: '08:00', end: '15:24' }]],
        ['2026-03-03', [{ start: '08:00', end: '15:24' }]],
        ['2026-03-04', [{ start: '08:00', end: '15:24' }]],
      ]),
      cellValues: new Map([
        ['DRIFT:2026-03-02', 5.4], // under 2,0
        ['DRIFT:2026-03-03', 6.4], // under 1,0
        ['DRIFT:2026-03-04', 8.4], // over 1,0 — must NOT subtract
      ]),
      onOpenDay: vi.fn(),
    })
    const total = sumCell(rowByLabel(container, 'Reg. Arbejdstid'))
    expect(total.textContent).toBe('3,0')
    expect((total.querySelector('span') as HTMLElement).className).toContain('workUnder')
  })
})

describe('SkemaGrid — disclosure bands', () => {
  it('the Projekter band toggles its rows and aria-expanded', () => {
    const { container } = renderGrid()
    const band = screen.getByRole('button', { name: 'Projekter (2)' })
    expect(band.getAttribute('aria-expanded')).toBe('true')
    expect(band.textContent).toContain('▾')

    fireEvent.click(band)
    expect(band.getAttribute('aria-expanded')).toBe('false')
    expect(band.textContent).toContain('▸')
    const labels = Array.from(container.querySelectorAll('tbody tr'))
      .map((r) => r.querySelector('td')?.textContent)
    expect(labels).not.toContain('Drift')
    expect(labels).not.toContain('Udvikling')
    expect(labels).toContain('Ferie') // the other group is untouched

    fireEvent.click(band)
    expect(rowByLabel(container, 'Drift')).toBeTruthy()
  })

  it('the Ferie og fravær band toggles its rows independently', () => {
    const { container } = renderGrid()
    const band = screen.getByRole('button', { name: 'Ferie og fravær (1)' })
    fireEvent.click(band)
    const labels = Array.from(container.querySelectorAll('tbody tr'))
      .map((r) => r.querySelector('td')?.textContent)
    expect(labels).not.toContain('Ferie')
    expect(labels).toContain('Drift')
  })

  it('band counts reflect the VISIBLE rows under preferences', () => {
    renderGrid({ rowPreferences: prefsHideDrift })
    expect(screen.getByRole('button', { name: 'Projekter (1)' })).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Ferie og fravær (1)' })).toBeTruthy()
  })
})

describe('SkemaGrid — weekend band + today (R8)', () => {
  it('applies the weekend class to the interactive/project/absence rows ONLY — Diff and I alt stay grey', () => {
    const { container } = renderGrid({ onOpenDay: vi.fn() })
    // Mar 1 2026 is a Sunday → td index 1.
    expect(dayCell(rowByLabel(container, 'Reg. Arbejdstid'), 1).className).toContain('weekend')
    expect(dayCell(rowByLabel(container, 'Drift'), 1).className).toContain('weekend')
    expect(dayCell(rowByLabel(container, 'Ferie'), 1).className).toContain('weekend')
    expect(dayCell(rowByLabel(container, 'Diff. fra normtid'), 1).className).not.toContain('weekend')
    expect(dayCell(rowByLabel(container, 'I alt'), 1).className).not.toContain('weekend')
    // A weekday column carries no weekend class anywhere.
    expect(dayCell(rowByLabel(container, 'Drift'), 2).className).not.toContain('weekend')
    // Headers carry the weekend marker (abbrev tint), Saturdays included.
    const headers = container.querySelectorAll('thead th')
    expect(headers[1].className).toContain('weekend')
    expect(headers[7].className).toContain('weekend')
    expect(headers[2].className).not.toContain('weekend')
  })

})

// S143 / TASK-14303 — `isToday` (SkemaGrid.tsx) used to read `new Date()` — the BROWSER's clock —
// directly. It now takes `today` from the shared calendar context (`useCalendarToday()`,
// `contexts/CalendarContext.tsx`) and never touches the clock itself (see the function's own
// comment). The old version of this test pinned `vi.setSystemTime(new Date('2026-03-11T09:00:00'))`
// — NO trailing `Z`, unlike its sibling clock-pin literals elsewhere in this suite — which parsed
// as LOCAL time on whatever machine ran it rather than a fixed UTC instant; carried over
// unnoticed since S142 flagged the sibling defect shape (`SWEEP-s142-test-clock-census.md`).
//
// WHY THE ZONE MUST BE FORCED (mirrors `MondayDatePicker.test.tsx`'s S142 pattern). On a Danish
// developer machine, browser-local and the injected "today" agree by coincidence — a test that
// never disagrees with `new Date()` would pass whether or not `isToday` still secretly read the
// clock. Forcing America/New_York and pinning an instant where the two are DIFFERENT calendar
// days is what makes the proof real: if `isToday` ever regressed back onto `new Date()`, the
// device's day (the 10th) would be highlighted instead of the context's (the 11th), and the
// assertions below would fail.
describe('SkemaGrid — today highlight reads the calendar context, not the device clock (S143)', () => {
  let restoreTz: string | undefined

  beforeAll(() => {
    restoreTz = forceTestTimeZone('America/New_York')
  })

  afterAll(() => {
    restoreTestTimeZone(restoreTz)
  })

  beforeEach(() => {
    // `toFake: ['Date']` only — nothing else in these two tests depends on real timers.
    vi.useFakeTimers({ toFake: ['Date'] })
    // 2026-03-11 02:00 UTC is 2026-03-10 22:00 in New York (EDT, UTC-04:00 — US DST started
    // 2026-03-08, so New York is already in summer time here): a DIFFERENT calendar day from the
    // '2026-03-11' the test below injects as the context's "today".
    vi.setSystemTime(new Date('2026-03-11T02:00:00Z'))
  })

  afterEach(() => {
    vi.useRealTimers()
  })

  // THE GUARD ON THE GUARD: if the zone forcing ever stopped taking effect, the fact below would
  // not fail — it would quietly start passing against a device-clock-driven `isToday`, the worst
  // outcome available. Assert the precondition with LITERALS.
  it('runs in a zone/instant where the device day disagrees with the injected "today", which is what lets the fact below fail', () => {
    // The SAME literal `vi.setSystemTime` pinned "now" to, above — checked WITH its argument
    // (never a bare `new Date()`, which the clock guard forbids outside the approved Copenhagen
    // helper, this file included) so this assertion is itself guard-clean.
    const pinned = new Date('2026-03-11T02:00:00Z')
    expect(pinned.getDate()).toBe(10)
    expect(pinned.getHours()).toBe(22)
  })

  it("highlights the CONTEXT's today (the 11th), not the device's (the 10th)", () => {
    const { container } = renderGrid({}, '2026-03-11')
    const headers = container.querySelectorAll('thead th')
    expect(headers[11].className).toContain('today')
    expect(headers[12].className).not.toContain('today')
    expect(headers[10].className).not.toContain('today') // the device's own (wrong) day
  })
})

describe('SkemaGrid — editable cells', () => {
  it('shows the RAW typed text while focused (the decimal comma is not stripped mid-typing)', () => {
    const onCellChange = vi.fn()
    renderGrid({ onCellChange })
    const input = screen.getByLabelText('Drift dag 2') as HTMLInputElement
    fireEvent.focus(input)
    fireEvent.change(input, { target: { value: '7,' } })
    expect(input.value).toBe('7,') // raw text preserved
    expect(onCellChange).toHaveBeenCalledWith('DRIFT', '2026-03-02', 7)
  })

  it('formats to 1 decimal with a Danish comma on blur', () => {
    // Stateful harness: the parent applies onCellChange so blur re-reads cellValues.
    function Harness() {
      const [cells, setCells] = useState(new Map<string, number>())
      return (
        <SkemaGrid
          year={2026}
          month={3}
          rows={mockRows}
          cellValues={cells}
          readOnly={false}
          onCellChange={(rowKey, date, hours) => {
            setCells((prev) => {
              const next = new Map(prev)
              const k = `${rowKey}:${date}`
              if (hours === null) next.delete(k)
              else next.set(k, hours)
              return next
            })
          }}
        />
      )
    }
    render(<Harness />)
    const input = screen.getByLabelText('Drift dag 2') as HTMLInputElement
    fireEvent.focus(input)
    fireEvent.change(input, { target: { value: '7,456' } })
    expect(input.value).toBe('7,456') // raw while focused
    fireEvent.blur(input)
    expect(input.value).toBe('7,5') // 1-decimal Danish format
  })

  it('keeps the shipped propagation semantics: "" → null, "0" → null (the page posts null as a removal), unparsable → no call', () => {
    const onCellChange = vi.fn()
    renderGrid({ onCellChange })
    const input = screen.getByLabelText('Drift dag 2') as HTMLInputElement

    fireEvent.change(input, { target: { value: '0' } })
    expect(onCellChange).toHaveBeenLastCalledWith('DRIFT', '2026-03-02', null)

    fireEvent.change(input, { target: { value: '' } })
    expect(onCellChange).toHaveBeenLastCalledWith('DRIFT', '2026-03-02', null)

    onCellChange.mockClear()
    fireEvent.change(input, { target: { value: 'abc' } })
    expect(onCellChange).not.toHaveBeenCalled()
  })

  // ── S123/TASK-12303 — the ADR-032 D3 focus-prefill is REMOVED (owner Decision 1) ──
  it('does NOT prefill an empty absence cell on focus — the cell stays EMPTY and the user types the hours (S123: prefill removed, INVERTED)', () => {
    const onCellChange = vi.fn()
    renderGrid({
      onCellChange,
      dailyNorm: new Map([['2026-03-02', 7.4]]),
    })
    const input = screen.getByLabelText('Ferie dag 2') as HTMLInputElement
    fireEvent.focus(input)
    // No seed fires on focus (the pre-S123 prefill would have called onCellChange
    // with the served norm 7,4 here) — half-day entry now works uninterrupted.
    expect(onCellChange).not.toHaveBeenCalled()
    expect(input.value).toBe('') // stays empty on focus
  })

  it('S123 (moot post-prefill-removal, kept): focusing an existing absence value fires no onCellChange', () => {
    // Premise moot under S123 (focus never seeds anymore); retained as a regression
    // pin that focus is inert — an existing value is never disturbed on focus.
    const onCellChange = vi.fn()
    renderGrid({
      onCellChange,
      dailyNorm: new Map([['2026-03-02', 7.4]]),
      cellValues: new Map([['VACATION:2026-03-02', 3.7]]),
    })
    fireEvent.focus(screen.getByLabelText('Ferie dag 2'))
    expect(onCellChange).not.toHaveBeenCalled()
  })

  it('S123 (moot post-prefill-removal, kept): focus fires no onCellChange on zero-norm, null-norm, or missing-norm days', () => {
    // Premise moot under S123 (no prefill on any day); retained as a focus-inert pin.
    const onCellChange = vi.fn()
    renderGrid({
      onCellChange,
      dailyNorm: new Map<string, number | null>([
        ['2026-03-01', 0], // weekend
        ['2026-03-07', null], // ANNUAL_ACTIVITY
        // 2026-03-02 deliberately absent
      ]),
    })
    fireEvent.focus(screen.getByLabelText('Ferie dag 1'))
    fireEvent.focus(screen.getByLabelText('Ferie dag 7'))
    fireEvent.focus(screen.getByLabelText('Ferie dag 2'))
    expect(onCellChange).not.toHaveBeenCalled()
  })

  it('flashes the recently-changed cell on blur (success-light → transparent class)', () => {
    const { container } = renderGrid()
    const input = screen.getByLabelText('Drift dag 2') as HTMLInputElement
    fireEvent.focus(input)
    fireEvent.change(input, { target: { value: '5' } })
    fireEvent.blur(input)
    expect(dayCell(rowByLabel(container, 'Drift'), 2).className).toContain('recent')
  })

  it('does not flash on blur when the value did not change', () => {
    const { container } = renderGrid({
      cellValues: new Map([['DRIFT:2026-03-02', 5]]),
    })
    const input = screen.getByLabelText('Drift dag 2') as HTMLInputElement
    fireEvent.focus(input)
    fireEvent.blur(input)
    expect(dayCell(rowByLabel(container, 'Drift'), 2).className).not.toContain('recent')
  })

  it('respects prefers-reduced-motion: no flash class when reduce is set', () => {
    vi.stubGlobal(
      'matchMedia',
      vi.fn().mockReturnValue({ matches: true } as unknown as MediaQueryList)
    )
    const { container } = renderGrid()
    const input = screen.getByLabelText('Drift dag 2') as HTMLInputElement
    fireEvent.focus(input)
    fireEvent.change(input, { target: { value: '5' } })
    fireEvent.blur(input)
    expect(dayCell(rowByLabel(container, 'Drift'), 2).className).not.toContain('recent')
  })

  it('cell inputs are borderless decimal text inputs (inputMode="decimal")', () => {
    const { container } = renderGrid()
    const input = screen.getByLabelText('Drift dag 2') as HTMLInputElement
    expect(input.getAttribute('type')).toBe('text')
    expect(input.getAttribute('inputmode')).toBe('decimal')
    expect(input.className).toContain('cellInput')
    expect(container.querySelectorAll('input[type="number"]').length).toBe(0)
  })
})

// ── S73 / TASK-7302 — the full-day snap (R5) + the served-flag note ──
describe('SkemaGrid — full-day snap (S73 R5)', () => {
  // CARE_DAY is the served full-day-only row; VACATION (ferie) stays hours-based.
  const fullDayRows: SkemaRow[] = [
    { type: 'project', key: 'DRIFT', label: 'Drift' },
    { type: 'absence', key: 'VACATION', label: 'Ferie' },
    { type: 'absence', key: 'CARE_DAY', label: 'Omsorgsdage', fullDayOnly: true },
  ]

  /** Stateful harness so the snap's onCellChange round-trips into cellValues. */
  function FullDayHarness({
    consumptionBasis,
    dailyNorm,
    initial,
  }: {
    consumptionBasis?: Map<string, number | null>
    dailyNorm?: Map<string, number | null>
    initial?: Map<string, number>
  }) {
    const [cells, setCells] = useState(initial ?? new Map<string, number>())
    return (
      <SkemaGrid
        year={2026}
        month={3}
        rows={fullDayRows}
        cellValues={cells}
        readOnly={false}
        consumptionBasis={consumptionBasis}
        dailyNorm={dailyNorm}
        onCellChange={(rowKey, date, hours) => {
          setCells((prev) => {
            const next = new Map(prev)
            const k = `${rowKey}:${date}`
            if (hours === null) next.delete(k)
            else next.set(k, hours)
            return next
          })
        }}
      />
    )
  }

  it('R5: an entry in a full-day cell SNAPS to the served consumption basis on commit (blur)', () => {
    render(
      <FullDayHarness
        consumptionBasis={new Map([['2026-03-02', 7.4]])}
        dailyNorm={new Map([['2026-03-02', 7.4]])}
      />,
    )
    const input = screen.getByLabelText('Omsorgsdage dag 2') as HTMLInputElement
    fireEvent.focus(input)
    // Type a PARTIAL value the user shouldn't be able to keep on a full-day type
    fireEvent.change(input, { target: { value: '3' } })
    fireEvent.blur(input)
    // The committed value snapped to the day's basis (7,4) — not the typed 3.
    expect(input.value).toBe('7,4')
  })

  it('S123: a full-day-only value fills to the served basis ON INPUT (before blur) — a partial can never reach save', () => {
    // The page's 1s debounce autosave fires from this per-keystroke onCellChange,
    // so the fill-to-norm MUST happen on INPUT (blur-snap alone would let a partial
    // full-day value autosave in the pause-before-blur → backend 422).
    const onCellChange = vi.fn()
    render(
      <SkemaGrid
        year={2026}
        month={3}
        rows={fullDayRows}
        cellValues={new Map()}
        readOnly={false}
        onCellChange={onCellChange}
        consumptionBasis={new Map([['2026-03-02', 7.4]])}
      />,
    )
    const input = screen.getByLabelText('Omsorgsdage dag 2') as HTMLInputElement
    fireEvent.focus(input)
    fireEvent.change(input, { target: { value: '3' } }) // NO blur
    // The propagated value is the whole-day basis (7,4), never the partial 3.
    expect(onCellChange).toHaveBeenLastCalledWith('CARE_DAY', '2026-03-02', 7.4)
    expect(input.value).toBe('7,4') // whole day visible immediately (OQ-2), pre-blur
  })

  it('R5: a null DISPLAY norm but a served basis STILL snaps', () => {
    render(
      <FullDayHarness
        // A null display norm (renders blank) beside a served basis: the snap reads the basis,
        // never the norm, so it still fires.
        dailyNorm={new Map<string, number | null>([['2026-03-02', null]])}
        consumptionBasis={new Map([['2026-03-02', 3.7]])}
      />,
    )
    const input = screen.getByLabelText('Omsorgsdage dag 2') as HTMLInputElement
    fireEvent.focus(input) // no prefill (null norm), as ADR-032 D3 specifies
    fireEvent.change(input, { target: { value: '1' } })
    fireEvent.blur(input)
    expect(input.value).toBe('3,7') // snapped to the served basis
  })

  it('S123 null-basis: a full-day cell whose day has NO resolvable basis is BLOCKED on input — no partial is emitted (no guaranteed 422), the cell is flagged, nothing persists on blur', () => {
    // Codex WARNING (Step-4): after the prefill removal a typed partial on a
    // null-basis full-day row would be a guaranteed 422. So we BLOCK (don't emit
    // the partial) and SURFACE the reason, rather than let it stand for the server.
    render(
      <FullDayHarness
        consumptionBasis={new Map<string, number | null>([['2026-03-02', null]])}
      />,
    )
    const input = screen.getByLabelText('Omsorgsdage dag 2') as HTMLInputElement
    fireEvent.focus(input)
    fireEvent.change(input, { target: { value: '3' } })
    // Flagged inline while mid-entry (aria-invalid); the partial is not propagated.
    expect(input.getAttribute('aria-invalid')).toBe('true')
    fireEvent.blur(input)
    // Nothing persisted — the blocked partial never reached cellValues.
    expect(input.value).toBe('')
  })

  it('R5 blank-stays-blank: clearing a full-day cell on commit leaves it blank (no snap to basis)', () => {
    render(
      <FullDayHarness
        consumptionBasis={new Map([['2026-03-02', 7.4]])}
        initial={new Map([['CARE_DAY:2026-03-02', 7.4]])}
      />,
    )
    const input = screen.getByLabelText('Omsorgsdage dag 2') as HTMLInputElement
    fireEvent.focus(input)
    fireEvent.change(input, { target: { value: '' } }) // clear
    fireEvent.blur(input)
    expect(input.value).toBe('') // blank, NOT re-snapped to 7,4
  })

  it('S123 regression (owner: "cannot delete an omsorgsdag"): backspacing an existing full day char-by-char REACHES empty — the display never re-snaps mid-delete', () => {
    // The bug: the on-input fill-to-norm fired on EVERY keystroke, so backspacing a
    // committed full day ("7,4" → "7,") refilled the display to "7,4" and the value
    // could never be cleared. The fix snaps the DISPLAY only on the empty→value
    // transition — an existing day edits DOWN to empty freely.
    render(
      <FullDayHarness
        consumptionBasis={new Map([['2026-03-02', 7.4]])}
        initial={new Map([['CARE_DAY:2026-03-02', 7.4]])}
      />,
    )
    const input = screen.getByLabelText('Omsorgsdage dag 2') as HTMLInputElement
    expect(input.value).toBe('7,4') // starts as a committed full day
    fireEvent.focus(input)
    // Delete one character at a time — the display must FOLLOW the deletion, not refill.
    fireEvent.change(input, { target: { value: '7,' } })
    expect(input.value).toBe('7,') // NOT re-snapped to "7,4"
    fireEvent.change(input, { target: { value: '7' } })
    expect(input.value).toBe('7')
    fireEvent.change(input, { target: { value: '' } })
    expect(input.value).toBe('') // reached empty
    fireEvent.blur(input)
    expect(input.value).toBe('') // stays cleared — the absence is deleted
  })

  it('S123 missing-basis-map: a full-day cell with no served basis map is likewise BLOCKED (unresolvable full day → no partial emitted, cell flagged)', () => {
    render(<FullDayHarness />) // no consumptionBasis prop
    const input = screen.getByLabelText('Omsorgsdage dag 2') as HTMLInputElement
    fireEvent.focus(input)
    fireEvent.change(input, { target: { value: '3' } })
    expect(input.getAttribute('aria-invalid')).toBe('true')
    fireEvent.blur(input)
    expect(input.value).toBe('') // blocked — nothing persisted
  })

  it('R5: a NON-full-day (ferie) cell does NOT snap — a partial below-norm value commits unchanged (ferie behavior UNCHANGED)', () => {
    render(
      <FullDayHarness
        consumptionBasis={new Map([['2026-03-02', 7.4]])}
        dailyNorm={new Map([['2026-03-02', 7.4]])}
      />,
    )
    const input = screen.getByLabelText('Ferie dag 2') as HTMLInputElement
    fireEvent.focus(input) // S123: no prefill — the cell starts empty
    fireEvent.change(input, { target: { value: '3,7' } }) // user types a partial day
    fireEvent.blur(input)
    expect(input.value).toBe('3,7') // ferie keeps the partial value — no snap
  })

  it('S123: the ferie (non-full-day) row does NOT prefill on focus even with a norm/basis served (INVERTED — prefill removed)', () => {
    const onCellChange = vi.fn()
    render(
      <SkemaGrid
        year={2026}
        month={3}
        rows={fullDayRows}
        cellValues={new Map()}
        readOnly={false}
        onCellChange={onCellChange}
        consumptionBasis={new Map([['2026-03-02', 7.4]])}
        dailyNorm={new Map([['2026-03-02', 7.4]])}
      />,
    )
    fireEvent.focus(screen.getByLabelText('Ferie dag 2'))
    // S123: focus no longer seeds the served norm (the pre-S123 prefill did).
    expect(onCellChange).not.toHaveBeenCalled()
  })

  it('R5: the "hele dage" note renders from the SERVED fullDayOnly flag (not a hardcoded type list)', () => {
    const { container } = renderGrid({ rows: fullDayRows })
    const careRow = rowByLabel(container, 'Omsorgsdage')
    const note = careRow.querySelector('td span')
    expect(note?.className).toContain('rowNote')
    expect(note?.textContent).toBe('hele dage')
    // The hours-based ferie row carries NO note.
    const ferieRow = rowByLabel(container, 'Ferie')
    expect(ferieRow.querySelector('td span')).toBeNull()
  })
})

// ── S123/TASK-12303 — the daily-norm ABSENCE cap, surfaced inline (aria-invalid) ──
describe('SkemaGrid — absence daily-norm cap (S123)', () => {
  const twoAbsenceRows: SkemaRow[] = [
    { type: 'project', key: 'DRIFT', label: 'Drift' },
    { type: 'absence', key: 'VACATION', label: 'Ferie' },
    { type: 'absence', key: 'CHILD_SICK', label: 'Barns sygedag' },
  ]

  it("flags a day's absence cells inline when the SUMMED absence hours exceed the daily norm", () => {
    renderGrid({
      rows: twoAbsenceRows,
      // Mar 2: 5 + 4 = 9 absence hours > norm 7,4 → over-cap (both rows flagged)
      cellValues: new Map([
        ['VACATION:2026-03-02', 5],
        ['CHILD_SICK:2026-03-02', 4],
      ]),
      dailyNorm: new Map([['2026-03-02', 7.4]]),
    })
    expect(screen.getByLabelText('Ferie dag 2').getAttribute('aria-invalid')).toBe('true')
    expect(screen.getByLabelText('Barns sygedag dag 2').getAttribute('aria-invalid')).toBe('true')
    // A day with NO over-norm absence is not flagged.
    expect(screen.getByLabelText('Ferie dag 3').getAttribute('aria-invalid')).toBeNull()
  })

  it('does NOT flag a day whose absence exactly equals the norm (a full day is legal)', () => {
    renderGrid({
      rows: twoAbsenceRows,
      cellValues: new Map([['VACATION:2026-03-02', 7.4]]), // == norm
      dailyNorm: new Map([['2026-03-02', 7.4]]),
    })
    expect(screen.getByLabelText('Ferie dag 2').getAttribute('aria-invalid')).toBeNull()
  })

  // S150 / TASK-15052, kind F (contract 2: the advisory flag reads the room the save judges, the
  // paid-absence day bound, ADR-043 D2). Red condition: before the change the flag compared the absence
  // alone with the norm (4 ≤ 7,4), so the cell was not flagged though the save refuses the day
  // (4 > 7,4 − 4 = 3,4).
  it('reads the room the save judges: 4 h of work leave room for 3,4 h, so a 4 h vacation is flagged before the save', () => {
    renderGrid({
      rows: twoAbsenceRows,
      cellValues: new Map([['VACATION:2026-03-02', 4]]),
      workIntervals: new Map([['2026-03-02', [{ start: '08:00', end: '12:00' }]]]),
      dailyNorm: new Map([['2026-03-02', 7.4]]),
    })
    const input = screen.getByLabelText('Ferie dag 2')
    expect(input.getAttribute('aria-invalid')).toBe('true')
    expect(input.getAttribute('title')).toBe('Samlet fravær 4 t er mere end dagen har plads til (højst 3,4 t)')
  })

  // S150 / TASK-15052, kind F (contract 2). Red condition: before the change a whole-day paid custom
  // did not narrow the flag's room (7,4 ≤ the norm 7,4 → not flagged), though the save refuses any
  // paid absence on that day.
  it("reads the paid customary day's claim: a whole-day custom leaves no room, so a 7,4 h vacation is flagged", () => {
    renderGrid({
      rows: twoAbsenceRows,
      cellValues: new Map([['VACATION:2026-03-02', 7.4]]),
      dailyNorm: new Map([['2026-03-02', 7.4]]),
      servedDays: daysFor(new Map([['2026-03-02', 7.4]]), { customaryDay: true, customaryDayHours: 7.4 }),
    })
    expect(screen.getByLabelText('Ferie dag 2').getAttribute('aria-invalid')).toBe('true')
  })

  // R-5a-144 item 1, kind N (red under 15052/L-15: the flag ignores the allocation's mix). The save's
  // allocation check refuses unpaid leave beside a whole care or senior day even when the stored hours
  // fit the room (R-5a-142's day: a kept care day of 3,7 and 3,7 of unpaid leave on a day planned 7,4):
  // the flag warns on both cells and names the reason.
  it('mirrors the allocation: unpaid leave beside a whole care day is flagged although 3,7 + 3,7 fits the 7,4 room', () => {
    renderGrid({
      rows: [
        { type: 'absence', key: 'CARE_DAY', label: 'Omsorgsdag', fullDayOnly: true },
        { type: 'absence', key: 'LEAVE_WITHOUT_PAY', label: 'Tjenestefrihed uden løn' },
        { type: 'absence', key: 'VACATION', label: 'Ferie' },
      ],
      cellValues: new Map([
        ['CARE_DAY:2026-03-02', 3.7],
        ['LEAVE_WITHOUT_PAY:2026-03-02', 3.7],
        ['VACATION:2026-03-03', 3.7],
        ['CARE_DAY:2026-03-03', 3.7],
      ]),
      dailyNorm: new Map([
        ['2026-03-02', 7.4],
        ['2026-03-03', 7.4],
      ]),
    })
    const message = 'En hel omsorgsdag eller seniordag tager resten af dagen, så der er ikke plads til tjenestefrihed uden løn'
    for (const label of ['Tjenestefrihed uden løn dag 2', 'Omsorgsdag dag 2']) {
      const input = screen.getByLabelText(label)
      expect(input.getAttribute('aria-invalid')).toBe('true')
      expect(input.getAttribute('title')).toBe(message)
    }
    // A paid code beside a whole day is allocated before it, so that day is not flagged.
    expect(screen.getByLabelText('Ferie dag 3').getAttribute('aria-invalid')).toBeNull()
  })
})

// ── S145/TASK-14516 — a negative hours value is refused at entry ──
describe('SkemaGrid — negative entry is refused at entry (S145 TASK-14516)', () => {
  const NEG_MSG = 'Timer kan ikke være negative'

  it('typing -7,4 into a PROJECT cell calls no onCellChange and shows the flag', () => {
    const onCellChange = vi.fn()
    renderGrid({ onCellChange })
    const input = screen.getByLabelText('Drift dag 2') as HTMLInputElement
    fireEvent.focus(input)
    fireEvent.change(input, { target: { value: '-7,4' } })
    expect(onCellChange).not.toHaveBeenCalled()
    expect(input.getAttribute('aria-invalid')).toBe('true')
    expect(screen.getByRole('alert').textContent).toBe(NEG_MSG)
    expect(input.getAttribute('aria-describedby')).toBe(screen.getByRole('alert').id)
  })

  it('typing -7,4 into an ABSENCE cell calls no onCellChange and shows the flag', () => {
    const onCellChange = vi.fn()
    renderGrid({ onCellChange })
    const input = screen.getByLabelText('Ferie dag 2') as HTMLInputElement
    fireEvent.focus(input)
    fireEvent.change(input, { target: { value: '-7,4' } })
    expect(onCellChange).not.toHaveBeenCalled()
    expect(input.getAttribute('aria-invalid')).toBe('true')
    expect(screen.getByRole('alert').textContent).toBe(NEG_MSG)
  })

  it('typing 7,4 still propagates 7.4 and shows no flag', () => {
    const onCellChange = vi.fn()
    renderGrid({ onCellChange })
    const input = screen.getByLabelText('Drift dag 2') as HTMLInputElement
    fireEvent.focus(input)
    fireEvent.change(input, { target: { value: '7,4' } })
    expect(onCellChange).toHaveBeenCalledWith('DRIFT', '2026-03-02', 7.4)
    expect(input.getAttribute('aria-invalid')).toBeNull()
    expect(screen.queryByRole('alert')).toBeNull()
  })

  it('clearing to empty still propagates null, and clears the flag', () => {
    const onCellChange = vi.fn()
    renderGrid({ onCellChange })
    const input = screen.getByLabelText('Drift dag 2') as HTMLInputElement
    fireEvent.focus(input)
    fireEvent.change(input, { target: { value: '-2' } })
    fireEvent.change(input, { target: { value: '' } })
    expect(onCellChange).toHaveBeenCalledTimes(1)
    expect(onCellChange).toHaveBeenCalledWith('DRIFT', '2026-03-02', null)
    expect(input.getAttribute('aria-invalid')).toBeNull()
    expect(screen.queryByRole('alert')).toBeNull()
  })

  it('-0 is not flagged and stays "no entry" (null)', () => {
    const onCellChange = vi.fn()
    renderGrid({ onCellChange })
    const input = screen.getByLabelText('Drift dag 2') as HTMLInputElement
    fireEvent.focus(input)
    fireEvent.change(input, { target: { value: '-0' } })
    expect(onCellChange).toHaveBeenCalledWith('DRIFT', '2026-03-02', null)
    expect(input.getAttribute('aria-invalid')).toBeNull()
    expect(screen.queryByRole('alert')).toBeNull()
  })

  it('a negative in a full-day-only absence cell does not snap to the full day (input or blur)', () => {
    const onCellChange = vi.fn()
    render(
      <SkemaGrid
        year={2026}
        month={3}
        rows={[{ type: 'absence', key: 'CARE_DAY', label: 'Omsorgsdage', fullDayOnly: true }]}
        cellValues={new Map()}
        readOnly={false}
        onCellChange={onCellChange}
        consumptionBasis={new Map([['2026-03-02', 7.4]])}
      />,
    )
    const input = screen.getByLabelText('Omsorgsdage dag 2') as HTMLInputElement
    fireEvent.focus(input)
    fireEvent.change(input, { target: { value: '-3' } })
    expect(input.value).toBe('-3') // not snapped to the whole day on display
    expect(input.getAttribute('aria-invalid')).toBe('true')
    fireEvent.blur(input)
    expect(onCellChange).not.toHaveBeenCalled()
  })

  it('recovery: -2 then 2 → flag shown, then exactly one onCellChange(2), flag and alert gone', () => {
    const onCellChange = vi.fn()
    renderGrid({ onCellChange })
    const input = screen.getByLabelText('Drift dag 2') as HTMLInputElement
    fireEvent.focus(input)
    fireEvent.change(input, { target: { value: '-2' } })
    expect(input.getAttribute('aria-invalid')).toBe('true')
    expect(screen.getByRole('alert')).toBeTruthy()
    fireEvent.change(input, { target: { value: '2' } })
    expect(onCellChange).toHaveBeenCalledTimes(1)
    expect(onCellChange).toHaveBeenCalledWith('DRIFT', '2026-03-02', 2)
    expect(input.getAttribute('aria-invalid')).toBeNull()
    expect(screen.queryByRole('alert')).toBeNull()
  })

  it('blurring a refused negative does not flash the cell as "changed"', () => {
    const { container } = renderGrid()
    const input = screen.getByLabelText('Drift dag 2') as HTMLInputElement
    fireEvent.focus(input)
    fireEvent.change(input, { target: { value: '-2' } })
    fireEvent.blur(input)
    expect(dayCell(rowByLabel(container, 'Drift'), 2).className).not.toContain('recent')
  })

  it('the flag clears on blur', () => {
    renderGrid()
    const input = screen.getByLabelText('Drift dag 2') as HTMLInputElement
    fireEvent.focus(input)
    fireEvent.change(input, { target: { value: '-2' } })
    expect(screen.getByRole('alert')).toBeTruthy()
    fireEvent.blur(input)
    expect(screen.queryByRole('alert')).toBeNull()
  })
})

describe('SkemaGrid — read-only / review mode (R12)', () => {
  it('renders NO inputs in read-only mode; values render as formatted text', () => {
    const { container } = renderGrid({
      readOnly: true,
      cellValues: new Map([['DRIFT:2026-03-02', 7.4]]),
    })
    expect(container.querySelectorAll('input').length).toBe(0)
    expect(dayCell(rowByLabel(container, 'Drift'), 2).textContent).toBe('7,4')
  })

  it('R12 fallback pin: without rowPreferences ALL served rows render (the approval surface\'s leader-sees-the-full-record contract)', () => {
    const { container } = renderGrid({
      readOnly: true,
      cellValues: new Map([['DRIFT:2026-03-02', 7.4]]),
    })
    const labels = Array.from(container.querySelectorAll('tbody tr'))
      .map((r) => r.querySelector('td')?.textContent)
    expect(labels).toContain('Drift')
    expect(labels).toContain('Udvikling')
    expect(labels).toContain('Ferie')
    expect(container.textContent).not.toContain('skjulte rækker')
  })

  // ── S124 / TASK-12403 — showWorkedHours (the leader's review display) ──────────
  // The DEFAULT Arbejdstid display answers "is this day fully allocated?" (a balanced day shows
  // '✓'). A leader reviewing a submitted month needs the opposite question answered: what was
  // actually registered that day. On a correctly-allocated month the default therefore hides the
  // worked hours entirely — on the one surface whose purpose is to show them.
  it('showWorkedHours renders the WORKED hours on a balanced day, not the ✓ glyph', () => {
    const balanced = {
      readOnly: true,
      // Worked 7,4 AND allocated 7,4 → classifyAllocation = 'balanced' → the default renders '✓'.
      workIntervals: new Map([['2026-03-02', [{ start: '08:00', end: '15:24' }]]]),
      cellValues: new Map([['DRIFT:2026-03-02', 7.4]]),
    }

    // Default (the employee's own locked month): the allocation glyph, unchanged.
    const before = renderGrid(balanced)
    expect(dayCell(rowByLabel(before.container, 'Arbejdstid'), 2).textContent).toBe('✓')
    before.unmount()

    // The leader's review display: the hours.
    const after = renderGrid({ ...balanced, showWorkedHours: true })
    expect(dayCell(rowByLabel(after.container, 'Arbejdstid'), 2).textContent).toBe('7,4')
    // And still no editing surface — the flag changes DISPLAY only.
    expect(after.container.querySelectorAll('input').length).toBe(0)
  })

  it('showWorkedHours leaves a day with no registration BLANK (not 0,0)', () => {
    const { container } = renderGrid({ readOnly: true, showWorkedHours: true })
    expect(dayCell(rowByLabel(container, 'Arbejdstid'), 2).textContent).toBe('')
  })

  it('does NOT prefill absence cells in read-only mode (no inputs exist to focus)', () => {
    const onCellChange = vi.fn()
    const { container } = renderGrid({
      readOnly: true,
      onCellChange,
      dailyNorm: new Map([['2026-03-02', 7.4]]),
    })
    const cell = dayCell(rowByLabel(container, 'Ferie'), 2)
    expect(cell.querySelector('input')).toBeNull()
    fireEvent.focus(cell)
    expect(onCellChange).not.toHaveBeenCalled()
  })
})

describe('SkemaGrid — scale', () => {
  it('renders 25 projects without error and with the correct row count', () => {
    const manyRows: SkemaRow[] = [
      ...Array.from({ length: 25 }, (_, i) => ({
        type: 'project' as const,
        key: `PRJ-${i + 1}`,
        label: `Projekt ${i + 1}`,
      })),
      { type: 'absence', key: 'VACATION', label: 'Ferie' },
    ]
    const { container } = renderGrid({ rows: manyRows })
    // diff + work + divider + band + 25 projects + band + 1 absence + total = 32
    expect(container.querySelectorAll('tbody tr').length).toBe(32)
    expect(screen.getByRole('button', { name: 'Projekter (25)' })).toBeTruthy()
  })
})

describe('SkemaGrid — keyboard operability (R15)', () => {
  it('the first Tab stop is the first interactive day cell (everything before it is read-only)', async () => {
    const user = userEvent.setup()
    renderGrid({ onOpenDay: vi.fn() })
    await user.tab()
    expect(document.activeElement?.getAttribute('aria-label')).toBe(
      'Registrér arbejdstid 2026-03-01'
    )
  })

  it('Enter and Space on a focused day cell fire onOpenDay', async () => {
    const user = userEvent.setup()
    const onOpenDay = vi.fn()
    renderGrid({ onOpenDay })
    const button = screen.getByRole('button', { name: 'Registrér arbejdstid 2026-03-02' })
    button.focus()
    await user.keyboard('{Enter}')
    expect(onOpenDay).toHaveBeenCalledWith('2026-03-02')
    await user.keyboard(' ')
    expect(onOpenDay).toHaveBeenCalledTimes(2)
  })

  it('Enter on a focused disclosure band toggles its rows', async () => {
    const user = userEvent.setup()
    const { container } = renderGrid()
    const band = screen.getByRole('button', { name: 'Projekter (2)' })
    band.focus()
    await user.keyboard('{Enter}')
    const labels = Array.from(container.querySelectorAll('tbody tr'))
      .map((r) => r.querySelector('td')?.textContent)
    expect(labels).not.toContain('Drift')
  })

  it('cell inputs are keyboard-reachable and carry the focus-treatment class', async () => {
    const user = userEvent.setup()
    renderGrid() // no onOpenDay → first tabbable is the Projekter band, then the first cell input
    await user.tab()
    expect((document.activeElement as HTMLElement).className).toContain('bandButton')
    await user.tab()
    const active = document.activeElement as HTMLElement
    expect(active.tagName).toBe('INPUT')
    expect(active.className).toContain('cellInput')
  })

  it('every interactive element carries its focus-visible style hook class', () => {
    const onOpenManager = vi.fn()
    renderGrid({
      onOpenDay: vi.fn(),
      onOpenManager,
      cellValues: new Map([['DRIFT:2026-03-02', 4]]),
      rowPreferences: {
        configured: true,
        projects: [], // hides the populated DRIFT → the affordance renders
        absenceTypes: [{ type: 'VACATION', label: 'Ferie', fullDayOnly: false, sortOrder: 0 }],
      },
    })
    expect(
      screen.getByRole('button', { name: 'Registrér arbejdstid 2026-03-02' }).className
    ).toContain('workButton')
    expect(screen.getByRole('button', { name: 'Projekter (0)' }).className).toContain(
      'bandButton'
    )
    expect(
      screen.getByRole('button', { name: '1 skjulte rækker har timer i denne måned' }).className
    ).toContain('hiddenNoteButton')
    expect((screen.getByLabelText('Ferie dag 2') as HTMLInputElement).className).toContain(
      'cellInput'
    )
  })
})

// ── S150 / TASK-15052 (r3.1 P-3, W2d) — the served day rows on the grid ──
// Expected values are r3.1's and AC-2.16..2.18's, worked by hand: the paid custom credited first
// from the work on screen (C3-R3), the closure debit, flex membership with one flagged total (C3-R4),
// an unknown custom (W2d-4) and a saved clipped row's credited hours (DV-9).
describe('SkemaGrid — the served day rows (W2d)', () => {
  const MAR2 = '2026-03-02'
  const norm74 = new Map<string, number | null>([
    [MAR2, 7.4],
    ['2026-03-03', 7.4],
  ])

  // N (AC-2.17; red under M-31: the custom's credit taken from its served figure, not clipped by live work).
  it('a whole-day paid custom is the day\'s first row: 3 h typed credits 4,4 and the day shows 0,0; clearing the work raises the credit to 7,4 and the day still shows 0,0', () => {
    const servedDays = daysFor(norm74, {}).set(MAR2, {
      date: MAR2, plannedHours: 7.4, closureDay: false, customaryDay: true, customaryDayHours: 7.4, onFlexScheme: true, flexDailyCreditCapHours: null,
    })
    const props = { dailyNorm: norm74, servedDays, readOnly: true }
    const { container, rerender } = renderGrid({ ...props, workIntervals: new Map([[MAR2, [{ start: '08:00', end: '11:00' }]]]) })
    const customRow = () => rowByLabel(container, 'Kutymefridag / lukkedag')
    expect(dayCell(customRow(), 2).textContent).toBe('4,4')
    expect(dayCell(rowByLabel(container, 'Diff. fra normtid'), 2).textContent).toBe('0,0')
    expect(dayCell(rowByLabel(container, 'I alt'), 2).textContent).toBe('4,4') // the column adds up the custom row
    rerender(
      <CalendarTestProvider today={DEFAULT_TODAY}>
        <SkemaGrid year={2026} month={3} rows={mockRows} cellValues={new Map()} onCellChange={vi.fn()} {...props} workIntervals={new Map()} />
      </CalendarTestProvider>,
    )
    expect(dayCell(customRow(), 2).textContent).toBe('7,4')
    // Nothing typed, but the custom fills the planned day, which payroll settles: shown, 7,4 − 7,4 (R-5a-144 item 2).
    expect(dayCell(rowByLabel(container, 'Diff. fra normtid'), 2).textContent).toBe('0,0')
  })

  // N (AC-2.16; red under M-33: an empty closure day skipped).
  it('an empty closure day shows -7,4, counts in the trailing total and is marked "lukket"', () => {
    const servedDays = daysFor(norm74).set('2026-03-03', {
      date: '2026-03-03', plannedHours: 7.4, closureDay: true, customaryDay: false, customaryDayHours: 0, onFlexScheme: true, flexDailyCreditCapHours: null,
    })
    const { container } = renderGrid({
      dailyNorm: norm74,
      servedDays,
      workIntervals: new Map([[MAR2, [{ start: '08:00', end: '16:00' }]]]), // +0,6
    })
    const diffRow = rowByLabel(container, 'Diff. fra normtid')
    expect(dayCell(diffRow, 3).textContent).toBe('-7,4')
    expect(sumCell(diffRow).textContent).toBe('-6,8') // 0,6 - 7,4
    expect(dayCell(rowByLabel(container, 'Kutymefridag / lukkedag'), 3).textContent).toBe('lukket')
  })

  // N (AC-2.18, C3-R4; red under M-32: the flagged total sums every day).
  it('a day off the flex scheme keeps its difference, uncoloured and marked "ikke flex", and the trailing total leaves it out', () => {
    const servedDays = daysFor(norm74).set('2026-03-03', {
      date: '2026-03-03', plannedHours: 7.4, closureDay: false, customaryDay: false, customaryDayHours: 0, onFlexScheme: false, flexDailyCreditCapHours: null,
    })
    const { container } = renderGrid({
      dailyNorm: norm74,
      servedDays,
      workIntervals: new Map([
        [MAR2, [{ start: '08:00', end: '16:00' }]], // +0,6, on the scheme
        ['2026-03-03', [{ start: '08:00', end: '12:00' }]], // -3,4, off the scheme
      ]),
    })
    const diffRow = rowByLabel(container, 'Diff. fra normtid')
    expect(dayCell(diffRow, 3).textContent).toBe('-3,4ikke flex')
    expect(dayCell(diffRow, 3).querySelector('.diffNeg')).toBeNull()
    expect(sumCell(diffRow).textContent).toBe('+0,6')
    expect(
      screen.getByText('Dage markeret "ikke flex" er ikke på flexordning og tæller ikke med i flexsaldoen.', { exact: true }),
    ).toBeInTheDocument()
    expect(screen.queryByText(/^Ikke på flexordning/)).toBeNull()
  })

  // N (AC-2.18, C3-R4; red under M-32).
  it('a wholly off-scheme month says "Ikke på flexordning" and its trailing total is 0,0', () => {
    const { container } = renderGrid({
      dailyNorm: norm74,
      servedDays: daysFor(norm74, { onFlexScheme: false }),
      workIntervals: new Map([[MAR2, [{ start: '08:00', end: '16:00' }]]]),
    })
    const diffRow = rowByLabel(container, 'Diff. fra normtid')
    expect(dayCell(diffRow, 2).textContent).toBe('+0,6ikke flex')
    expect(sumCell(diffRow).textContent).toBe('0,0')
    expect(
      screen.getByText('Ikke på flexordning i denne måned: dagenes forskelle vises, men tæller ikke med i flexsaldoen.', { exact: true }),
    ).toBeInTheDocument()
  })

  // N (W2d-4; red under 15052/L-3: an unknown custom credited the whole room).
  it('a paid custom whose hours are unknown gives no credit: its cell shows "—", the day shows -4,4 with 3 h typed, and a note says why', () => {
    const servedDays = daysFor(norm74).set(MAR2, {
      date: MAR2, plannedHours: 7.4, closureDay: false, customaryDay: true, customaryDayHours: null, onFlexScheme: true, flexDailyCreditCapHours: null,
    })
    const { container } = renderGrid({
      dailyNorm: norm74,
      servedDays,
      workIntervals: new Map([[MAR2, [{ start: '08:00', end: '11:00' }]]]),
    })
    expect(dayCell(rowByLabel(container, 'Kutymefridag / lukkedag'), 2).textContent).toBe('—')
    expect(dayCell(rowByLabel(container, 'Diff. fra normtid'), 2).textContent).toBe('-4,4')
    expect(
      screen.getByText(
        'Kutymefridagen 2. marts godskrives ikke, fordi dens timer ikke kan beregnes: der er ikke angivet kontortid for dagen.',
        { exact: true },
      ),
    ).toBeInTheDocument()
  })

  // R-5a-144 item 3, kind N (red under 15052/L-20: the cap ignored; and under 15052/L-21 for the
  // off-scheme day, which would gain a note). 15 h worked under a 13 h daily cap on the flex scheme count
  // 13: +5,6 in the cell and the total, with a note naming the 2 h that do not count. Off the scheme the
  // same day is not capped and gets no note.
  it('a day over the daily flex cap shows the capped figure and a note; the same day off the scheme is not capped', () => {
    const fifteen = [{ start: '06:00', end: '21:00' }]
    const servedDays = daysFor(norm74, { flexDailyCreditCapHours: 13 })
    servedDays.set('2026-03-03', { ...servedDays.get('2026-03-03')!, onFlexScheme: false })
    const { container } = renderGrid({
      dailyNorm: norm74,
      servedDays,
      workIntervals: new Map([
        [MAR2, fifteen],
        ['2026-03-03', fifteen],
      ]),
    })
    const diffRow = rowByLabel(container, 'Diff. fra normtid')
    expect(dayCell(diffRow, 2).textContent).toBe('+5,6')
    expect(dayCell(diffRow, 3).textContent).toBe('+7,6ikke flex')
    expect(sumCell(diffRow).textContent).toBe('+5,6')
    expect(
      screen.getByText('2. marts: 15 t arbejde, men højst 13 t om dagen tæller med i flexsaldoen, så 2 t tæller ikke med.', { exact: true }),
    ).toBeInTheDocument()
    expect(screen.queryByText(/^3. marts: 15 t arbejde/)).toBeNull()
  })

  it('a month with no paid custom and no closure day has no custom row', () => {
    const { container } = renderGrid({ dailyNorm: norm74 })
    expect(Array.from(container.querySelectorAll('tbody tr')).some((r) => r.textContent?.startsWith('Kutymefridag'))).toBe(false)
  })

  // N (DV-9; R-5a-144 item 5; red under 15052/L-8: the grid ignores the credited marks).
  it("a saved clipped row shows its credited hours beside its stored hours, and the input names the note that explains them", () => {
    renderGrid({
      dailyNorm: new Map([[MAR2, 7.0]]),
      cellValues: new Map([[`VACATION:${MAR2}`, 7.4]]),
      creditedMarks: new Map([[`VACATION:${MAR2}`, 7.0]]),
    })
    const input = screen.getByLabelText('Ferie dag 2')
    expect(input.parentElement?.textContent).toBe('(7)')
    const note = screen.getByText('Ferie 2. marts: gemt 7,4 t, medregnet 7 t, fordi dagen ikke har plads til mere.', { exact: true })
    expect(input.getAttribute('aria-describedby')).toBe(note.id)
  })

  // R-5a-144 item 5, kind N (red under 15052/L-16: every mark gets the clipped sentence). A kept care
  // day stored 3,7 on a day now planned 7,4 counts 7,4: a whole day covers all of the day's room.
  it('a kept whole-day row counted above its stored hours is marked with its own sentence', () => {
    renderGrid({
      rows: [{ type: 'absence', key: 'CARE_DAY', label: 'Omsorgsdag', fullDayOnly: true }],
      dailyNorm: new Map([[MAR2, 7.4]]),
      cellValues: new Map([[`CARE_DAY:${MAR2}`, 3.7]]),
      creditedMarks: new Map([[`CARE_DAY:${MAR2}`, 7.4]]),
      readOnly: true,
    })
    expect(dayCell(rowByLabel(document.body, 'Omsorgsdag'), 2).textContent).toBe('3,7(7,4)')
    expect(
      screen.getByText('Omsorgsdag 2. marts: gemt 3,7 t, medregnet 7,4 t, fordi en hel dag dækker al dagens plads.', { exact: true }),
    ).toBeInTheDocument()
  })
})
