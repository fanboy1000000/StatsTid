// S72 / TASK-7202 — Skema grid restructured to the design_handoff_skema layout
// (README §3 "Month grid"). Row order top→bottom: Diff. fra normtid (read-only) →
// Reg. Arbejdstid (the ONE interactive row) → divider → ▾ Projekter band →
// project rows → ▾ Ferie og fravær band → absence rows → I alt. The grid is
// PRESENTATION-ONLY (SPRINT-72 R16): it owns no fetching and no save plumbing —
// the day panel opens via `onOpenDay(date)`, the manager modal via `onOpenManager`.
//
// Pinned rules implemented here:
//   R1  — norms and planned hours are SERVED, never constant (no 7,4 literal anywhere); a public
//         holiday's norm is 0; a null norm or planned figure (no dated profile) → blank rendering.
//         An empty absence cell stays EMPTY on focus (the user types the hours); full_day_only
//         rows fill-to-norm ON INPUT (see the handleCellInput snap below). A day whose summed
//         ABSENCE hours exceed the room the save judges (planned − worked − the paid custom's
//         credit, the paid-absence day bound, ADR-043 D2), or that holds unpaid leave beside a
//         whole care or senior day (the bound's allocation check), is flagged inline (aria-invalid) —
//         advisory; the backend 422 stays authoritative.
//   R2  — Diff(day) = worked (clock periods; on a flex-scheme day at most the served daily flex
//         credit cap, with a note under the grid) + the paid custom's credit + the absence hours the
//         day has room for − served norm (r3.1 P-3; computeDayDiffs in useSkema.ts: payroll's flex
//         rule over the engine's day allocation). A full-absence day shows 0,0 GREEN; a day with NO registration at all is
//         BLANK, except two days payroll settles empty: a closure day (−norm) and a day whose paid
//         custom fills its planned hours (credit − norm). The trailing total is the one flex
//         total: the rendered values of the days ON the flex scheme (computeMonthDiffTotal); a day
//         off the scheme keeps its value, marked "ikke flex".
//   Customs — a month with a paid customary day or a closure day gets a read-only row first in the
//         absence band: each custom's live credit (computeCustomCredits), "lukket" on a closure day.
//   R3  — ALL arithmetic (Diff, unallocated remainder, I alt, Sum, ✓/amber) computes
//         over ALL served data INCLUDING rows hidden by preferences; `rowPreferences`
//         filters RENDERING only. Hidden rows carrying hours surface the
//         "N skjulte rækker har timer i denne måned" affordance.
//   R5  — the ✓/amber classification mirrors the backend allocation gate's exact
//         tolerance via lib/allocation (round-2dp, |Δ| < 0.005).
//   R12 — read-only/review mode: cells render as text, the interactive row renders as
//         data (no panel trigger), no prefill; when `rowPreferences` is absent the
//         grid falls back to rendering ALL served rows (the approval surface's
//         leader-sees-the-full-record contract).
//   Clearing — an emptied or 0 cell propagates null; the page posts it as a removal
//         (`cleared`, ADR-043 cell clearing), so the grid itself adds no delete semantics.
import { useState, useMemo, useCallback, useRef, useEffect, type ReactNode, useSyncExternalStore } from 'react'
import { UNCONFIRMED_TITLE, CellRecords } from '../lib/cellRecords'
import { useCalendarToday } from '../contexts/CalendarContext'
import type { SkemaRow, SkemaRowPreferences } from '../types'
import { readHours, formatDanishNumber, DANISH_MONTHS } from '../lib/locale'
import { classifyAllocation, unallocated } from '../lib/allocation'
import {
  computeDayDiffs,
  computeMonthDiffTotal,
  computeCustomCredits,
  dayRoom,
  flexCountedWorked,
  isMonthOffFlexScheme,
  unpaidLeaveCrowdedOut,
  readableIntervals,
  type ServedInterval,
  type SkemaDayRow,
} from '../hooks/useSkema'
import { Button } from './ui/Button'
import styles from './SkemaGrid.module.css'

const NEGATIVE_HOURS_MESSAGE = 'Timer kan ikke være negative'
const NEGATIVE_NOTE_ID = 'skema-negative-hours-note'
const CUSTOM_ROW_LABEL = 'Kutymefridag / lukkedag'
const WHOLE_DAY_CROWDS_OUT_MESSAGE =
  'En hel omsorgsdag eller seniordag tager resten af dagen, så der er ikke plads til tjenestefrihed uden løn'
const NOT_FLEX_MARK = 'ikke flex'

export interface WorkInterval {
  start: string  // "HH:mm" or "HH:mm:ss"
  end: string    // "HH:mm" or "HH:mm:ss"
  /** Served only: the server cannot read the stored period; it counts 0 and is marked "ugyldig". */
  invalid?: ServedInterval['invalid']
}

export type WorkIntervalsMap = Map<string, WorkInterval[]>  // dateKey -> intervals
export type DailyNormMap = Map<string, number | null>       // dateKey -> norm hours (null = blank)
// S73 / TASK-7302 — dateKey -> the served ADR-032 consumption basis (R3/R5).
// `null` = no dated profile covers the day → NO full-day snap (the typed value
// stands; the server rejects via the anchor-422 family — fail-closed).
export type ConsumptionBasisMap = Map<string, number | null>
/** dateKey -> the served day row (`days[]`: planned hours, closure, the paid custom, flex membership). */
export type SkemaDaysMap = Map<string, SkemaDayRow>

interface SkemaGridProps {
  year: number
  month: number
  /** ALL served rows (projects + absences) — the R3 arithmetic basis. Visibility
      filtering happens via `rowPreferences` and affects RENDERING only. */
  rows: SkemaRow[]
  cellValues: Map<string, number>
  readOnly: boolean
  onCellChange: (rowKey: string, date: string, hours: number | null) => void
  /** A cell left unreadable gets the value from before it was entered back through this (absent:
      `onCellChange`). */
  onCellRestore?: (rowKey: string, date: string, hours: number | null) => void
  /** The page's per-cell records, shared with the day panel (absent: the grid's own). */
  records?: CellRecords
  /** Cells whose stored value is unknown: shown empty and marked, never a guess. */
  unknownCells?: ReadonlySet<string>
  /** The unknown cells that still show what the person typed, marked as not confirmed. */
  unconfirmedCells?: ReadonlySet<string>
  /** Served work-time intervals per day — feeds worked = clock periods (R2). */
  workIntervals?: WorkIntervalsMap
  /** Legacy pre-S72 page wiring ("Tilføj periode" dialog) — accepted for prop
      compatibility until TASK-7205 swaps the page; no longer used (the day panel
      owns interval editing per R16). */
  onWorkIntervalsChange?: (date: string, intervals: WorkInterval[]) => void
  dailyNorm?: DailyNormMap
  /** S73 R5 / S123 — the served per-day ADR-032 consumption basis. An entry in a
      `fullDayOnly` absence cell fills-to-norm ON INPUT to `consumptionBasis.get(dateKey)`
      (blur-snap kept as a backstop); a null/absent basis (no dated profile) can't
      resolve the full day → the entry is BLOCKED (no partial emitted, which would
      422) and the cell is flagged inline (S123 — was previously left to stand for
      the server to fail-close). */
  consumptionBasis?: ConsumptionBasisMap
  /** The served day rows (`days[]`). Absent → every day's room is unknown: no difference renders. */
  servedDays?: SkemaDaysMap
  /** DV-9 — the served credited hours of the saved absence rows whose credited figure differs from
      their stored hours, keyed like `cellValues`; the page lists a row only while its day on screen
      equals the served day (useSkema.creditedRowMarks). Each is shown beside the row's stored hours. */
  creditedMarks?: ReadonlyMap<string, number>
  /** Project rows with hours whose code is no longer offered: named so, read-only, whatever rows the
      person has chosen. */
  retiredKeys?: ReadonlySet<string>
  /** Removes a retired row's hours on a day (absent: the month is locked, no buttons). */
  onRemoveHours?: (rowKey: string, date: string) => void
  /** The blank weekdays a sent month was accepted with, which show their difference. */
  blankDays?: ReadonlySet<string>
  /** S72 R4/R12 — the VISIBLE row sets + order. Absent → ALL served rows render
      (the approval surface / pre-S72 fallback). */
  rowPreferences?: SkemaRowPreferences
  /** S72 R16 — clicking a Reg. Arbejdstid cell opens the day panel for that
      date ("YYYY-MM-DD"). Absent or readOnly → the row renders as data. */
  onOpenDay?: (date: string) => void
  /** S72 R3 — the hidden-rows affordance links to the manager modal. */
  onOpenManager?: () => void
  /**
   * S124 / TASK-12403 — render the Arbejdstid row as the HOURS WORKED per day instead of the
   * allocation classification (✓ / remainder / +over).
   *
   * The default display answers "is this day fully allocated?", which is what the employee filling
   * the grid needs. A LEADER reviewing a submitted month needs the opposite: what was actually
   * registered on each day. On a correctly-allocated month the default shows `✓` on every day, so
   * the worked hours appear NOWHERE — which would leave the review surface unable to answer the
   * question it exists for.
   *
   * A separate prop rather than keying off `readOnly`: the employee's own locked (approved) month is
   * also read-only and must keep the allocation semantics it has today.
   */
  showWorkedHours?: boolean
}

// Danish weekday abbreviations, indexed by Date.getDay() (handoff prototype copy).
const DA_DAY_ABBREV = ['søn', 'man', 'tir', 'ons', 'tor', 'fre', 'lør']

function getDaysInMonth(year: number, month: number): Date[] {
  const days: Date[] = []
  const daysCount = new Date(year, month, 0).getDate()
  for (let d = 1; d <= daysCount; d++) {
    days.push(new Date(year, month - 1, d))
  }
  return days
}

function formatDateKey(date: Date): string {
  const y = date.getFullYear()
  const m = String(date.getMonth() + 1).padStart(2, '0')
  const d = String(date.getDate()).padStart(2, '0')
  return `${y}-${m}-${d}`
}

// S143 / TASK-14303 — `today` is the server-confirmed Europe/Copenhagen business day
// (`useCalendarToday()`, `contexts/CalendarContext.tsx`), passed in by the caller rather than read
// here via `new Date()` — the browser's own clock disagrees with Copenhagen for part of every day
// (ADR-041). Comparing `formatDateKey(date)` (built from the SAME year/month the grid was asked to
// render, per lines 109-122 above, untouched by this task) against the `today` string directly
// means no `Date` construction or zone conversion happens in this function at all: two calendar
// labels are compared as strings, so there is no zone to get wrong.
function isToday(date: Date, today: string): boolean {
  return formatDateKey(date) === today
}

function isWeekend(date: Date): boolean {
  const day = date.getDay()
  return day === 0 || day === 6
}

function calcIntervalHours(intervals: WorkInterval[]): number {
  let totalSec = 0
  for (const iv of readableIntervals(intervals)) {
    if (iv.start && iv.end) {
      const sp = iv.start.split(':').map(Number)
      const ep = iv.end.split(':').map(Number)
      const startSec = sp[0] * 3600 + sp[1] * 60 + (sp[2] ?? 0)
      const endSec = ep[0] * 3600 + ep[1] * 60 + (ep[2] ?? 0)
      const diff = endSec - startSec
      if (diff > 0) totalSec += diff
    }
  }
  return Math.round((totalSec / 3600) * 100) / 100
}

function round2(n: number): number {
  return Math.round(n * 100) / 100
}

/** The id of the note under the grid that explains a marked row's credited hours. */
function creditedNoteId(cellKey: string): string {
  return `skema-credited-${cellKey.replace(':', '-')}`
}

/** The id of the note under the grid that says why a cell's text cannot be read. */
function unreadableNoteId(cellKey: string): string {
  return `skema-unreadable-${cellKey.replace(':', '-')}`
}

/** Cell/total display: 1 decimal, Danish comma, trailing ",0" trimmed ("7,4" / "7"). */
function formatCell(v: number): string {
  return formatDanishNumber(v, 1)
}

/** Diff display: ALWAYS 1 decimal ("0,0", "+0,6", "-3,4") — R2 pins the explicit 0,0. */
function formatSignedDiff(v: number): string {
  const s = v.toFixed(1).replace('.', ',')
  return v > 0 ? `+${s}` : s
}

/** Remainder display: plain 1 decimal ("2,0"). */
function formatHours1(v: number): string {
  return v.toFixed(1).replace('.', ',')
}

export function SkemaGrid({
  year,
  month,
  rows,
  cellValues,
  readOnly,
  onCellChange,
  onCellRestore,
  records: sharedRecords,
  unknownCells,
  unconfirmedCells,
  workIntervals,
  dailyNorm,
  consumptionBasis,
  servedDays,
  creditedMarks,
  blankDays,
  retiredKeys,
  onRemoveHours,
  rowPreferences,
  onOpenDay,
  onOpenManager,
  showWorkedHours = false,
}: SkemaGridProps) {
  // S143 / TASK-14303 — the shared calendar seam (see `isToday` above): read once per render via
  // the hook, never via `new Date()`.
  const today = useCalendarToday()

  const days = useMemo(() => getDaysInMonth(year, month), [year, month])
  const dateKeys = useMemo(() => days.map(formatDateKey), [days])

  // ── R3 arithmetic basis: ALL served rows, independent of visibility ──
  const projectRowsAll = useMemo(() => rows.filter((r) => r.type === 'project'), [rows])
  const absenceRowsAll = useMemo(() => rows.filter((r) => r.type === 'absence'), [rows])

  // ── Visible rows (R4 preferences = RENDERING filter only; R12 fallback = all) ──
  const retiredRows = useMemo(() => projectRowsAll.filter((r) => retiredKeys?.has(r.key)), [projectRowsAll, retiredKeys])
  const visibleProjectRows = useMemo<SkemaRow[]>(() => {
    if (!rowPreferences) return projectRowsAll.filter((r) => !retiredKeys?.has(r.key))
    const byKey = new Map(projectRowsAll.map((r) => [r.key, r]))
    return [...rowPreferences.projects]
      .sort((a, b) => a.sortOrder - b.sortOrder)
      .filter((p) => !retiredKeys?.has(p.projectCode))
      .map((p) => byKey.get(p.projectCode) ?? { type: 'project' as const, key: p.projectCode, label: p.projectName })
  }, [rowPreferences, projectRowsAll, retiredKeys])

  const visibleAbsenceRows = useMemo<SkemaRow[]>(() => {
    if (!rowPreferences) return absenceRowsAll
    const byKey = new Map(absenceRowsAll.map((r) => [r.key, r]))
    return [...rowPreferences.absenceTypes]
      .sort((a, b) => a.sortOrder - b.sortOrder)
      // S73 R5 — the served fullDayOnly flag rides through: the basis row (from
      // deriveSkemaRowBasis) wins; the fallback carries the preference entry's
      // own served flag so the "hele dage" note + snap never drop on this path
      // (only attached when TRUE — falsy reads identically at the snap/note sites).
      .map(
        (a) =>
          byKey.get(a.type) ??
          (a.fullDayOnly
            ? { type: 'absence' as const, key: a.type, label: a.label, fullDayOnly: true }
            : { type: 'absence' as const, key: a.type, label: a.label }),
      )
  }, [rowPreferences, absenceRowsAll])

  // ── Hidden-rows affordance (R3): served keys carrying hours in the viewed month
  // that are NOT among the visible rows. Only meaningful when preferences filter. ──
  const hiddenRowsWithHours = useMemo(() => {
    if (!rowPreferences) return 0
    const visibleKeys = new Set([...visibleProjectRows, ...visibleAbsenceRows].map((r) => r.key))
    const monthPrefix = `${year}-${String(month).padStart(2, '0')}-`
    const hiddenKeys = new Set<string>()
    for (const [key, value] of cellValues) {
      if (value === 0) continue
      const dateKey = key.slice(-10)
      if (!dateKey.startsWith(monthPrefix)) continue
      const rowKey = key.slice(0, -11) // strip ":YYYY-MM-DD"
      if (!visibleKeys.has(rowKey) && !retiredKeys?.has(rowKey)) hiddenKeys.add(rowKey)
    }
    return hiddenKeys.size
  }, [rowPreferences, visibleProjectRows, visibleAbsenceRows, cellValues, year, month, retiredKeys])

  // ── Collapsible groups (the disclosure bands) ──
  const [collapsedGroups, setCollapsedGroups] = useState<{ projects: boolean; absences: boolean }>({
    projects: false,
    absences: false,
  })

  // ── Cell editing state: raw typed text while focused (decimal comma survives) ──
  const [editing, setEditing] = useState<{ key: string; raw: string; initial: string } | null>(null)

  // The typing overlay must not outlive a value the PAGE changed under it (a refused removal
  // restores the stored value while the input is still focused). When the focused cell's value
  // changes and it is not what the typing itself propagated (blank/0 = absent, a number = that
  // number), the overlay is reset to the page's value. The person's own typing never trips this:
  // it changes the value to exactly what the overlay parses to. And only the overlay of the
  // PROPAGATED edit is reset: text typed since (a "," or "-" the grid never propagates) survives.
  const propagatedRawRef = useRef<{ key: string; raw: string } | null>(null)
  const lastSeenRef = useRef<{ key: string; value: number | undefined } | null>(null)
  useEffect(() => {
    if (!editing) {
      lastSeenRef.current = null
      return
    }
    const value = cellValues.get(editing.key)
    const seen = lastSeenRef.current
    lastSeenRef.current = { key: editing.key, value }
    if (!seen || seen.key !== editing.key || seen.value === value) return
    const reading = readHours(editing.raw)
    const typed = reading.ok && reading.hours !== 0 ? (reading.hours ?? undefined) : undefined
    if (typed === value) return
    const propagated = propagatedRawRef.current
    if (!propagated || propagated.key !== editing.key || propagated.raw !== editing.raw) return
    const fmt = value != null && value !== 0 ? formatCell(value) : ''
    setEditing({ key: editing.key, raw: fmt, initial: fmt })
  }, [cellValues, editing])

  // S123 — a full_day_only cell whose day has NO resolvable full-day basis: the
  // on-input fill-to-norm cannot snap, so we BLOCK the entry (emit no partial that
  // would 422) and flag the cell inline. Ephemeral (only one cell is edited at a
  // time; cleared on focus/blur). Keyed by `${rowKey}:${dateKey}`.
  const [noBasisCell, setNoBasisCell] = useState<string | null>(null)

  // S145/TASK-14516 — a NEGATIVE hours entry is refused at entry (the server answers a
  // cell with hours <= 0 with a 400, and a bad cell would otherwise sit in local state
  // and fail every later save). Same ephemeral shape as noBasisCell: the cell is
  // flagged (aria-invalid) and a Danish message is announced (role=alert) until the
  // user changes the value or leaves the cell. `-0` is not negative (`-0 < 0` is false).
  const [negativeCell, setNegativeCell] = useState<string | null>(null)

  // A text that cannot be read as hours is never passed on. It stays in its cell as typed while the
  // value is still the one it was typed over; once the value differs, it is forgotten. It is marked only
  // once the cell is left, so a half-typed "7:" says nothing; a marked cell loses the mark as soon as
  // its text can be read. The text, and the value from before the field was entered, are kept per cell
  // in `lib/cellRecords`, which the day panel shares (QUAL-312).
  const ownRecords = useMemo(() => new CellRecords(), [])
  const records = sharedRecords ?? ownRecords
  const version = useSyncExternalStore(records.subscribe, records.getVersion)
  const unreadableText = (cellKey: string): string | undefined => records.text(cellKey, 'grid', cellValues.get(cellKey))?.raw
  const markedText = (cellKey: string): string | undefined => {
    const text = records.text(cellKey, 'grid', cellValues.get(cellKey))
    return text?.marked ? text.raw : undefined
  }
  // Only the shown month's values are held, so only its texts can be found replaced.
  useEffect(() => {
    records.forgetReplaced((key) => dateKeys.includes(key.slice(-10)), (key) => cellValues.get(key))
  }, [records, version, cellValues, dateKeys])

  // The days and rows of the shown month with a cell whose stored value is unknown: whatever rests
  // on them is shown as unknown ("?"), never as a number.
  const { unknownDates, unknownRows } = useMemo(() => {
    const shown = [...(unknownCells ?? [])].filter((key) => dateKeys.includes(key.slice(-10)))
    return {
      unknownDates: new Set(shown.map((key) => key.slice(-10))),
      unknownRows: new Set(shown.map((key) => key.slice(0, -11))),
    }
  }, [unknownCells, dateKeys])

  // ── Recently-changed flash (--color-success-light → transparent, 1.2s) ──
  const [recentKey, setRecentKey] = useState<string | null>(null)
  const flashTimerRef = useRef<ReturnType<typeof setTimeout> | null>(null)
  useEffect(() => {
    return () => {
      if (flashTimerRef.current) clearTimeout(flashTimerRef.current)
    }
  }, [])

  const triggerFlash = useCallback((cellKey: string) => {
    // Respect reduced motion (gov a11y, R15): skip the flash entirely. The CSS
    // animation also carries a prefers-reduced-motion media query as a belt.
    if (
      typeof window !== 'undefined' &&
      typeof window.matchMedia === 'function' &&
      window.matchMedia('(prefers-reduced-motion: reduce)').matches
    ) {
      return
    }
    if (flashTimerRef.current) clearTimeout(flashTimerRef.current)
    setRecentKey(cellKey)
    flashTimerRef.current = setTimeout(() => setRecentKey(null), 1200)
  }, [])

  // ── Per-day worked = clock-interval hours (ADR-028 workTime; R2; manual hours retired, ADR-043 D10) ──
  const workedPerDay = useMemo(() => {
    const map = new Map<string, number>()
    for (const dateKey of dateKeys) {
      const period = workIntervals ? calcIntervalHours(workIntervals.get(dateKey) ?? []) : 0
      map.set(dateKey, round2(period))
    }
    return map
  }, [dateKeys, workIntervals])

  // Allocated per day = Σ project cells over ALL served project rows (R3).
  const allocatedPerDay = useMemo(() => {
    const map = new Map<string, number>()
    for (const dateKey of dateKeys) {
      let total = 0
      for (const row of projectRowsAll) {
        total += cellValues.get(`${row.key}:${dateKey}`) ?? 0
      }
      map.set(dateKey, round2(total))
    }
    return map
  }, [dateKeys, projectRowsAll, cellValues])

  // Per-day summed ABSENCE hours over ALL served absence rows (R3 basis), the left side of the
  // advisory flag below. Work time never enters this sum: it narrows the room instead, so 4 h of
  // work and 4 h of ferie on a 7,4 h day is over the room (3,4 h), as the save's day bound judges it.
  const absencePerDay = useMemo(() => {
    const map = new Map<string, number>()
    for (const dateKey of dateKeys) {
      let total = 0
      for (const row of absenceRowsAll) {
        total += cellValues.get(`${row.key}:${dateKey}`) ?? 0
      }
      map.set(dateKey, round2(total))
    }
    return map
  }, [dateKeys, absenceRowsAll, cellValues])

  // Advisory: a day's summed absence hours exceed the room the save judges (the paid-absence day
  // bound, ADR-043 D2): planned − worked − the paid custom's credit, worked being the larger of the
  // day's interval and project hours at 2 decimals, as the save reads it. A day with no served row or
  // no planned hours (no dated profile) is not flagged: the backend's anchor-422 family owns it. A
  // zero-planned day (a weekend day or a public holiday) has no room, as at the save. Tolerance mirrors
  // the allocation gate (|Δ| < 0,005) so an exact full day (7,4 == 7,4) never flags. Returns the room
  // when the day is over it, else null. It also mirrors the save's allocation check (R-5a-142): a whole
  // care or senior day beside unpaid leave leaves the leave no room, so that day is flagged too
  // (`unpaidLeaveCrowdedOut`; R-5a-144 item 1). Returns the title that names the reason, else null.
  const absenceFlag = useCallback(
    (dateKey: string): string | null => {
      const day = servedDays?.get(dateKey)
      if (!day || day.plannedHours === null) return null
      const worked = round2(Math.max(workedPerDay.get(dateKey) ?? 0, allocatedPerDay.get(dateKey) ?? 0))
      const { room } = dayRoom(day.plannedHours, worked, day.customaryDay ? day.customaryDayHours : 0)
      const absence = absencePerDay.get(dateKey) ?? 0
      if (absence - room > 0.005)
        return `Samlet fravær ${formatCell(absence)} t er mere end dagen har plads til (højst ${formatCell(room)} t)`
      if (unpaidLeaveCrowdedOut(cellValues, dateKey)) return WHOLE_DAY_CROWDS_OUT_MESSAGE
      return null
    },
    [servedDays, workedPerDay, allocatedPerDay, absencePerDay, cellValues],
  )

  // ── Diff. fra normtid (R2) ──
  // The diff arithmetic lives in useSkema's computeDayDiffs, the one computation shared with the
  // Flex card's "Denne måned" (useBalanceSummary.computeMonthFlexDelta delegates to the same
  // helpers), so the two surfaces reconcile by construction. Semantics (pinned):
  //   • norm or planned hours null/missing (no dated profile) → BLANK (R1), even with data;
  //   • a day with NO registration at all (no workTime, no absence, no allocation) → BLANK — the R2
  //     pinned pro-handoff change — except an empty closure day, which shows −norm (r3.1 P-3), and
  //     an empty day whose paid custom fills its planned hours, which shows credit − norm (R-5a-144);
  //   • a full-absence day → 0,0 GREEN;
  //   • a day off the flex scheme keeps its value, uncoloured and marked "ikke flex".
  const diffInputs = useMemo(
    () => ({
      year,
      month,
      cellValues,
      projectKeys: new Set(projectRowsAll.map((r) => r.key)),
      absenceKeys: new Set(absenceRowsAll.map((r) => r.key)),
      workIntervals: workIntervals ?? new Map(),
      dailyNorm: dailyNorm ?? new Map(),
      days: servedDays ?? new Map(),
      blankDays,
    }),
    [year, month, cellValues, projectRowsAll, absenceRowsAll, workIntervals, dailyNorm, servedDays, blankDays],
  )
  const diffPerDay = useMemo(() => computeDayDiffs(diffInputs), [diffInputs])

  // Trailing Diff total = the one flex total (the days on the flex scheme) — same single owner.
  const diffSum = useMemo(() => computeMonthDiffTotal(diffPerDay), [diffPerDay])
  const monthOffFlexScheme = useMemo(() => isMonthOffFlexScheme(servedDays ?? new Map()), [servedDays])
  const anyDayOffFlexScheme = useMemo(
    () => [...(servedDays?.values() ?? [])].some((d) => !d.onFlexScheme),
    [servedDays],
  )

  // ── The paid customary day's row (r3.1 P-3): its live credit per day, null = hours unknown ──
  const customCredits = useMemo(() => computeCustomCredits(diffInputs), [diffInputs])
  const hasCustomRow = useMemo(
    () => [...(servedDays?.values() ?? [])].some((d) => d.customaryDay || d.closureDay),
    [servedDays],
  )
  const customSum = useMemo(() => {
    let sum = 0
    for (const c of customCredits.values()) sum += c ?? 0
    return round2(sum)
  }, [customCredits])

  // ── I alt: Σ ALL served cells per day (R3 — keys outside the served row list
  // still count; the served data is authoritative, not the rendering), plus the
  // custom row's credit, so the column adds up the rows it shows. ──
  const dayTotals = useMemo(() => {
    const map = new Map<string, number>()
    for (const [key, value] of cellValues) {
      const dateKey = key.slice(-10)
      map.set(dateKey, (map.get(dateKey) ?? 0) + value)
    }
    for (const [dateKey, credit] of customCredits) {
      if (credit) map.set(dateKey, (map.get(dateKey) ?? 0) + credit)
    }
    for (const [k, v] of map) map.set(k, round2(v))
    return map
  }, [cellValues, customCredits])

  const grandTotal = useMemo(() => {
    let sum = 0
    for (const dateKey of dateKeys) sum += dayTotals.get(dateKey) ?? 0
    return round2(sum)
  }, [dateKeys, dayTotals])

  // Trailing Reg. Arbejdstid total = Σ amber (under-allocated) hours only —
  // never nets against over-allocated days (the S56 per-day gate lesson holds).
  const amberTotal = useMemo(() => {
    let sum = 0
    for (const dateKey of dateKeys) {
      const worked = workedPerDay.get(dateKey) ?? 0
      const allocated = allocatedPerDay.get(dateKey) ?? 0
      if (worked === 0 && allocated === 0) continue
      if (classifyAllocation(worked, allocated) === 'under') {
        sum += unallocated(worked, allocated)
      }
    }
    return round2(sum)
  }, [dateKeys, workedPerDay, allocatedPerDay])

  // Per-row sums (Sum column) over the viewed month.
  const rowSums = useMemo(() => {
    const sums = new Map<string, number>()
    for (const row of rows) {
      let sum = 0
      for (const dateKey of dateKeys) {
        sum += cellValues.get(`${row.key}:${dateKey}`) ?? 0
      }
      sums.set(row.key, round2(sum))
    }
    return sums
  }, [rows, dateKeys, cellValues])

  // ── Handlers ──

  // S123/TASK-12303 — the ADR-032 D3 focus-prefill is REMOVED (owner Decision 1):
  // an empty absence cell stays EMPTY on focus so the user types the hours (half a
  // vacation/sick day now works without the prefill getting in the way). Focus only
  // seeds the editing state (raw text tracking + the flash's `initial` baseline)
  // and clears any stale no-basis flag. NO onCellChange fires on focus.
  const handleCellFocus = useCallback(
    (row: SkemaRow, dateKey: string, currentValue: number | undefined) => {
      const cellKey = `${row.key}:${dateKey}`
      records.enter(cellKey, currentValue)
      const kept = unreadableText(cellKey)
      const fmt = kept ?? (currentValue != null && (!unknownCells?.has(cellKey) || unconfirmedCells?.has(cellKey)) ? formatCell(currentValue) : '')
      setNoBasisCell((cur) => (cur === cellKey ? null : cur))
      setNegativeCell((cur) => (cur === cellKey ? null : cur))
      setEditing({ key: cellKey, raw: fmt, initial: fmt })
      // The seeded text counts as this input's remembered value: untouched since focus, it may be
      // reset by a refusal, whichever input propagated last. Unreadable text is never reset.
      propagatedRawRef.current = kept === undefined ? { key: cellKey, raw: fmt } : null
    },
    [records, cellValues, unknownCells, unconfirmedCells],
  )

  // Keeps the RAW typed text in the focused input (decimal comma survives
  // mid-typing) while propagating the parsed value. Ordinary propagation: '' → null,
  // 0 → null (the page posts null/0 as a removal under `cleared`, ADR-043 cell
  // clearing), unparsable input → no call.
  //
  // S123/TASK-12303 — FULL-DAY-ONLY FILL-TO-NORM *ON INPUT* (mandatory, not blur):
  // for a `fullDayOnly` absence row, the moment a non-null/non-zero value is typed
  // the propagated value SNAPS to the day's served full-day basis (consumptionBasis)
  // and the input shows the whole day immediately. This must happen on INPUT because
  // the page's 1s debounce autosave fires from this per-keystroke onCellChange — a
  // partial full-day value left to snap only on blur would autosave in the
  // pause-before-blur and the backend would 422. Entering 0 / clearing removes the
  // absence (ordinary path). A full-day row whose basis can't be resolved (null/absent
  // consumptionBasis) is BLOCKED: no partial is emitted (it would 422) and the cell is
  // flagged inline (noBasisCell) so the reason surfaces. The blur-snap below is kept
  // as an idempotent backstop.
  const handleCellInput = useCallback(
    (row: SkemaRow, cellKey: string, dateKey: string, value: string) => {
      const reading = readHours(value)
      const num = reading.ok ? reading.hours : null
      const negative = num !== null && num < 0
      const isFullDayEntry =
        row.type === 'absence' &&
        !!row.fullDayOnly &&
        num !== null &&
        !negative &&
        num !== 0
      const basis = isFullDayEntry ? consumptionBasis?.get(dateKey) : undefined
      const canSnap = isFullDayEntry && basis !== null && basis !== undefined && basis > 0

      // S123 fix (owner: "cannot delete an omsorgsdag once a value is added") — the
      // DISPLAY fill-to-norm fires ONLY on the empty→value transition (the first entry
      // into a cell that currently holds nothing). Once the cell already holds a full
      // day, editing it DOWN — backspacing toward empty, the only meaningful edit on a
      // whole-day cell — must NOT re-snap the visible text: otherwise "7,4" → "7,"
      // refills to "7,4" on every keystroke and the day can never be cleared. The
      // PERSISTED value is unchanged (a non-zero full-day entry still emits the whole-
      // day basis, never a partial), so the no-partial-autosave/422 invariant holds;
      // reaching empty ('') emits null and removes the absence.
      const committed = cellValues.get(cellKey)
      const wasEmpty = committed == null || committed === 0
      const snapDisplay = canSnap && wasEmpty

      // Raw display: a FIRST full-day entry shows the whole day at once (owner OQ-2);
      // every other case (incl. deleting an existing day) shows exactly what was typed.
      const raw = snapDisplay ? formatCell(basis as number) : value
      setEditing((cur) =>
        cur && cur.key === cellKey ? { ...cur, raw } : { key: cellKey, raw, initial: '' },
      )

      // Null-basis full-day entry → flag + block; anything else clears the flag.
      if (isFullDayEntry && !canSnap) setNoBasisCell(cellKey)
      else setNoBasisCell((cur) => (cur === cellKey ? null : cur))

      // S145: a negative is flagged and never propagated (and never snapped to a day).
      if (negative) setNegativeCell(cellKey)
      else setNegativeCell((cur) => (cur === cellKey ? null : cur))

      records.input(cellKey, cellValues.get(cellKey), !reading.ok || negative)
      records.setText(cellKey, 'grid', reading.ok ? null : value, cellValues.get(cellKey))
      if (!reading.ok) return // QUAL-312: unreadable text is not passed on
      if (negative) return // S145 — refused at entry
      if (isFullDayEntry && !canSnap) return // BLOCK — never let a partial full-day autosave (→ 422)
      propagatedRawRef.current = { key: cellKey, raw }
      if (canSnap) {
        onCellChange(row.key, dateKey, basis as number)
        return
      }
      onCellChange(row.key, dateKey, num === 0 ? null : num)
    },
    [records, onCellChange, consumptionBasis, cellValues],
  )

  // On blur the cell reformats to 1 decimal (the display falls back to the
  // formatted cellValues entry) and flashes when the value changed.
  //
  // S73 R5 / S123 — FULL-DAY SNAP BACKSTOP (on commit): the fill-to-norm now fires
  // ON INPUT (handleCellInput), so by blur a positive-basis full-day cell already
  // holds the whole day; re-snapping here is idempotent and covers any path that
  // reached blur without an on-input snap. The null-basis case does NOT snap and
  // invents no value (the on-input path already blocked the partial + flagged the
  // cell). Blank stays blank. Non-full-day rows are untouched here.
  const handleCellBlur = useCallback(
    (row: SkemaRow, dateKey: string) => {
      if (row.type === 'absence' && row.fullDayOnly && editing) {
        const reading = readHours(editing.raw)
        const hasEntry = reading.ok && reading.hours !== null && reading.hours > 0 // S145: never snap a negative
        if (hasEntry) {
          const basis = consumptionBasis?.get(dateKey)
          // null basis → no snap (the on-input path blocked the partial); a
          // positive basis snaps the committed value to the day's full-day basis.
          if (basis !== null && basis !== undefined && basis > 0) {
            onCellChange(row.key, dateKey, basis)
          }
        }
      }
      const readable = !editing || readHours(editing.raw).ok
      // Left unreadable or negative: the value from before the field was entered is saved again (the
      // page does the same for a cell left without a blur).
      if (editing) {
        const back = records.leave(editing.key, 'grid', { value: cellValues.get(editing.key) })
        if (back) (onCellRestore ?? onCellChange)(row.key, dateKey, back.value ?? null)
      }
      // No green "changed" flash where nothing was passed on: a refused negative (S145), unreadable
      // text (QUAL-312) or a blocked full-day entry (S123).
      if (editing && editing.raw !== editing.initial && readable && negativeCell !== editing.key && noBasisCell !== editing.key) {
        triggerFlash(editing.key)
      }
      setEditing(null)
      setNoBasisCell(null)
      setNegativeCell(null)
    },
    [records, editing, triggerFlash, consumptionBasis, onCellChange, onCellRestore, cellValues, negativeCell, noBasisCell],
  )

  const toggleGroup = useCallback((id: 'projects' | 'absences') => {
    setCollapsedGroups((g) => ({ ...g, [id]: !g[id] }))
  }, [])

  const interactive = !readOnly && !!onOpenDay

  // ── Renderers ──

  const renderEditableRow = (row: SkemaRow) => {
    const rowSum = rowSums.get(row.key) ?? 0
    // S73 R5 — the "hele dage" note renders from the SERVED fullDayOnly flag
    // (never a hardcoded type list); an explicit row.note still wins if present.
    const noteText = row.note ?? (row.fullDayOnly ? 'hele dage' : undefined)
    return (
      <tr key={row.key} className={row.type === 'absence' ? styles.absenceRow : undefined}>
        <td className={styles.rowLabel} title={noteText ? `${row.label} — ${noteText}` : row.label}>
          {row.label}
          {noteText && <span className={styles.rowNote}>{noteText}</span>}
        </td>
        {days.map((day) => {
          const dateKey = formatDateKey(day)
          const cellKey = `${row.key}:${dateKey}`
          const val = cellValues.get(cellKey)
          const tdClasses = [styles.cell]
          if (isWeekend(day)) tdClasses.push(styles.weekend)
          if (recentKey === cellKey) tdClasses.push(styles.recent)
          // DV-9 — a saved row whose credited hours differ from its stored hours: the credited hours
          // beside the stored hours, explained by the note under the grid (creditedNoteId), which the
          // input names.
          const credited = row.type === 'absence' ? creditedMarks?.get(cellKey) : undefined
          const creditedMark =
            credited !== undefined ? <span className={styles.addHint}>({formatCell(credited)})</span> : null
          if (readOnly) {
            return (
              <td key={dateKey} className={tdClasses.join(' ')}>
                <span className={styles.cellDisplay} title={unconfirmedCells?.has(cellKey) ? UNCONFIRMED_TITLE : undefined}>
                  {unconfirmedCells?.has(cellKey)
                    ? `${val != null ? formatCell(val) : ''} (ikke bekræftet)`
                    : unknownCells?.has(cellKey) ? '?' : val != null ? formatCell(val) : ''}
                </span>
                {creditedMark}
              </td>
            )
          }
          const unknown = unknownCells?.has(cellKey) ?? false
          const unconfirmed = unconfirmedCells?.has(cellKey) ?? false
          const fmt = val != null && (!unknown || unconfirmed) ? formatCell(val) : ''
          const display = editing && editing.key === cellKey ? editing.raw : (unreadableText(cellKey) ?? fmt)
          const reading = readHours(markedText(cellKey) ?? '')
          // Inline cap/no-basis flag (aria-invalid + title). Absence cells on a day the save would refuse
          // (over the room it judges, or unpaid leave beside a whole day) are flagged; a full-day cell
          // with no resolvable basis is flagged while the user is mid-entry (the blocked partial).
          const dayFlag = row.type === 'absence' && val != null && val !== 0 && !unknownDates.has(dateKey) ? absenceFlag(dateKey) : null
          const noBasis = noBasisCell === cellKey
          const negative = negativeCell === cellKey
          const invalid = dayFlag !== null || noBasis || negative || !reading.ok || unknown
          const invalidTitle = unconfirmed
            ? UNCONFIRMED_TITLE
            : unknown
            ? 'Den gemte værdi kendes ikke'
            : negative
            ? NEGATIVE_HOURS_MESSAGE
            : !reading.ok
            ? reading.message
            : noBasis
            ? 'Fuld-dags fravær: dagens normtid kan ikke findes — kan ikke registreres'
            : dayFlag ?? undefined
          const describedBy = [
            negative ? NEGATIVE_NOTE_ID : null,
            reading.ok ? null : unreadableNoteId(cellKey),
            credited !== undefined ? creditedNoteId(cellKey) : null,
          ]
            .filter((id) => id !== null)
            .join(' ')
          return (
            <td key={dateKey} className={tdClasses.join(' ')}>
              <input
                type="text"
                inputMode="decimal"
                className={styles.cellInput}
                value={display}
                onFocus={() => handleCellFocus(row, dateKey, val)}
                onChange={(e) => handleCellInput(row, cellKey, dateKey, e.target.value)}
                onBlur={() => handleCellBlur(row, dateKey)}
                aria-label={`${row.label} dag ${day.getDate()}`}
                aria-invalid={invalid || undefined}
                aria-describedby={describedBy || undefined}
                title={invalidTitle}
              />
              {creditedMark}
            </td>
          )
        })}
        <td className={styles.sumCell}>{unknownRows.has(row.key) ? '?' : rowSum !== 0 ? formatCell(rowSum) : ''}</td>
      </tr>
    )
  }

  // Its button goes with the hours, so the focus moves on to the next one of the row, else to the
  // projects band.
  const removeHours = (button: HTMLElement, rowKey: string, date: string) => {
    const others = [...(button.closest('tr')?.querySelectorAll('button') ?? [])].filter((b) => b !== button)
    ;(others[0] ?? button.closest('tbody')?.querySelector('button[aria-expanded]') as HTMLElement | null)?.focus()
    onRemoveHours?.(rowKey, date)
  }

  const renderRetiredRow = (row: SkemaRow) => {
    const label = `${row.key} (ikke et aktivt projekt)`
    const rowSum = rowSums.get(row.key) ?? 0
    return (
      <tr key={row.key}>
        <td className={styles.rowLabel} title={label}>{label}</td>
        {days.map((day) => {
          const dateKey = formatDateKey(day)
          const cellKey = `${row.key}:${dateKey}`
          const val = cellValues.get(cellKey)
          const unknown = unknownCells?.has(cellKey) ?? false
          return (
            <td key={dateKey} className={isWeekend(day) ? `${styles.cell} ${styles.weekend}` : styles.cell}>
              <span className={styles.cellDisplay}>{unknown ? '?' : val != null ? formatCell(val) : ''}</span>
              {onRemoveHours && val != null && (
                <Button
                  variant="ghost"
                  size="sm"
                  className={styles.removeHours}
                  disabled={readOnly}
                  aria-label={`Fjern timer på ${row.key}, ${dayText(dateKey)}`}
                  onClick={(e) => removeHours(e.currentTarget, row.key, dateKey)}
                >
                  ×
                </Button>
              )}
            </td>
          )
        })}
        <td className={styles.sumCell}>{unknownRows.has(row.key) ? '?' : rowSum !== 0 ? formatCell(rowSum) : ''}</td>
      </tr>
    )
  }

  // The paid customary day as the day's first row (r3.1 P-3): read-only, its live credit per day
  // ("—" when its hours are unknown, explained under the grid), "lukket" on a closure day.
  const renderCustomRow = () => (
    <tr key="customary-day" className={styles.absenceRow}>
      <td className={styles.rowLabel} title={CUSTOM_ROW_LABEL}>
        {CUSTOM_ROW_LABEL}
      </td>
      {days.map((day) => {
        const dateKey = formatDateKey(day)
        const served = servedDays?.get(dateKey)
        const tdClasses = [styles.cell]
        if (isWeekend(day)) tdClasses.push(styles.weekend)
        let content: ReactNode = ''
        let title: string | undefined
        if (served?.closureDay) {
          content = <span className={styles.addHint}>lukket</span>
          title = 'Lukkedag'
        } else if (customCredits.has(dateKey)) {
          const credit = customCredits.get(dateKey) ?? null
          content = credit === null ? '—' : formatCell(credit)
          title = credit === null ? 'Kutymefridag: timerne kan ikke beregnes' : `Kutymefridag: ${formatCell(credit)} t godskrevet`
        }
        return (
          <td key={dateKey} className={tdClasses.join(' ')}>
            <span className={styles.cellDisplay} title={title}>
              {content}
            </span>
          </td>
        )
      })}
      <td className={styles.sumCell}>{customSum !== 0 ? formatCell(customSum) : ''}</td>
    </tr>
  )

  const renderBand = (id: 'projects' | 'absences', label: string, count: number) => {
    const isCollapsed = collapsedGroups[id]
    return (
      <tr className={styles.bandRow}>
        <td className={styles.bandCell}>
          <button
            type="button"
            className={styles.bandButton}
            aria-expanded={!isCollapsed}
            onClick={() => toggleGroup(id)}
          >
            <span className={styles.chevron} aria-hidden="true">
              {isCollapsed ? '▸' : '▾'}
            </span>
            {label} <span className={styles.bandCount}>({count})</span>
          </button>
        </td>
        <td className={styles.bandFill} colSpan={days.length + 1} />
      </tr>
    )
  }

  const hiddenNoteText = `${hiddenRowsWithHours} skjulte rækker har timer i denne måned`

  // "2. marts" — a day of the viewed month in running Danish text.
  const dayText = (dateKey: string) => `${Number(dateKey.slice(8, 10))}. ${DANISH_MONTHS[month - 1].toLowerCase()}`
  const rowLabelOf = (key: string) => rows.find((r) => r.key === key)?.label ?? key
  const unknownCustomDays = dateKeys.filter((dateKey) => {
    const served = servedDays?.get(dateKey)
    return served?.customaryDay === true && served.customaryDayHours === null
  })
  // The note of each marked cell of the month.
  const unreadableNotes = readOnly
    ? []
    : records.unreadableKeys((key) => cellValues.get(key)).flatMap((cellKey) => {
        const dateKey = cellKey.slice(-10)
        const reading = readHours(markedText(cellKey) ?? '')
        if (!dateKeys.includes(dateKey) || reading.ok) return []
        return [{ cellKey, text: `${rowLabelOf(cellKey.slice(0, -11))} ${dayText(dateKey)}: ${reading.message}` }]
      })
  const markedRows = [...(creditedMarks ?? [])].filter(([cellKey]) => dateKeys.includes(cellKey.slice(-10)))
  // R-5a-144 item 3 — each shown day on the flex scheme whose work exceeds the served daily flex credit
  // cap: the hours above the cap do not count toward flex (useSkema.flexCountedWorked, payroll's rule).
  const cappedDays = dateKeys.flatMap((dateKey) => {
    const served = servedDays?.get(dateKey)
    if (!served || !diffPerDay.has(dateKey)) return []
    const worked = workedPerDay.get(dateKey) ?? 0
    const counted = flexCountedWorked(served, worked)
    return counted < worked ? [{ dateKey, worked, counted, excess: round2(worked - counted) }] : []
  })

  return (
    <div className={styles.gridWrapper}>
      <table className={styles.grid}>
        <thead>
          <tr>
            <th className={styles.labelHeader}>Dato</th>
            {days.map((day) => {
              const headClasses = [styles.dayHeader]
              if (isWeekend(day)) headClasses.push(styles.weekend)
              if (isToday(day, today)) headClasses.push(styles.today)
              return (
                <th key={formatDateKey(day)} className={headClasses.join(' ')}>
                  <div className={styles.dayAbbrev}>{DA_DAY_ABBREV[day.getDay()]}</div>
                  <div className={styles.dayNumber}>{day.getDate()}</div>
                </th>
              )
            })}
            <th className={styles.sumHeader}>Sum</th>
          </tr>
        </thead>
        <tbody>
          {/* 1 — Diff. fra normtid (read-only summary, grey; R2) */}
          <tr className={styles.diffRow}>
            <td className={styles.rowLabel}>Diff. fra normtid</td>
            {days.map((day) => {
              const dateKey = formatDateKey(day)
              const dayDiff = diffPerDay.get(dateKey)
              if (unknownDates.has(dateKey)) return <td key={dateKey}>?</td>
              if (dayDiff === undefined) return <td key={dateKey} />
              // A day off the flex scheme keeps its difference, uncoloured and marked: it is not a
              // flex gain or loss, and the trailing total leaves it out (C3-R4).
              return (
                <td key={dateKey}>
                  {dayDiff.flex ? (
                    <span className={dayDiff.diff < 0 ? styles.diffNeg : styles.diffPos}>
                      {formatSignedDiff(dayDiff.diff)}
                    </span>
                  ) : (
                    <>
                      <span>{formatSignedDiff(dayDiff.diff)}</span>
                      <br />
                      <span className={styles.addHint}>{NOT_FLEX_MARK}</span>
                    </>
                  )}
                </td>
              )
            })}
            <td className={`${styles.sumCell} ${styles.diffGrand}`}>
              {unknownDates.size > 0 ? '?' : diffPerDay.size > 0 && (
                <span className={diffSum < 0 ? styles.diffNeg : styles.diffPos}>
                  {formatSignedDiff(diffSum)}
                </span>
              )}
            </td>
          </tr>

          {/* 2 — Reg. Arbejdstid (the ONE interactive row; R12 read-only = data) */}
          <tr className={styles.workRow}>
            <td className={styles.rowLabel}>{readOnly ? 'Arbejdstid' : 'Reg. Arbejdstid'}</td>
            {days.map((day) => {
              const dateKey = formatDateKey(day)
              const worked = workedPerDay.get(dateKey) ?? 0
              const allocated = allocatedPerDay.get(dateKey) ?? 0
              const show = worked > 0 || allocated > 0
              const state = show ? classifyAllocation(worked, allocated) : null
              const remainder = unallocated(worked, allocated)
              let content = ''
              let stateClass = ''
              if (showWorkedHours) {
                // The leader's review view: the day's WORKED hours, blank when nothing was
                // registered. No allocation colouring — "Ikke fordelt" is already surfaced on the
                // Teamoversigt row and in the detail panel's Fordeling column, so repeating the
                // classification here would only obscure the number being reviewed.
                content = worked > 0 ? formatHours1(worked) : ''
              } else if (unknownDates.has(dateKey)) {
                content = '?'
              } else if (state === 'balanced') {
                content = '✓'
                stateClass = styles.workBalanced
              } else if (state === 'under') {
                content = formatHours1(remainder)
                stateClass = styles.workUnder
              } else if (state === 'over') {
                content = `+${formatHours1(Math.abs(remainder))}`
                stateClass = styles.workOver
              }
              const tdClasses = [styles.workCell]
              if (interactive) tdClasses.push(styles.workClickable)
              if (isWeekend(day)) tdClasses.push(styles.weekend)
              const invalidMark = workIntervals?.get(dateKey)?.some((iv) => iv.invalid) ? (
                <span className={styles.addHint}>ugyldig</span>
              ) : null
              return (
                <td key={dateKey} className={tdClasses.join(' ')}>
                  {interactive ? (
                    <button
                      type="button"
                      className={`${styles.workButton} ${stateClass}`}
                      onClick={() => onOpenDay?.(dateKey)}
                      title="Åbn dag — registrér perioder & fordel"
                      aria-label={`Registrér arbejdstid ${dateKey}`}
                    >
                      {/* An empty day shows a muted "+" so it reads as "add time here"; decorative —
                          the button's aria-label already names the action. */}
                      {content || (!invalidMark && <span className={styles.addHint} aria-hidden="true">+</span>)}
                      {invalidMark}
                    </button>
                  ) : (
                    <span className={`${styles.workDisplay} ${stateClass}`}>{content}{invalidMark}</span>
                  )}
                </td>
              )
            })}
            <td className={styles.sumCell}>
              {unknownDates.size > 0 && !showWorkedHours
                ? '?'
                : amberTotal > 0 && <span className={styles.workUnder}>{formatHours1(amberTotal)}</span>}
            </td>
          </tr>

          {/* 3 — divider: a single full-width 2px rule, no label, no gap */}
          <tr className={styles.dividerRow}>
            <td colSpan={days.length + 2} />
          </tr>

          {/* 4 — ▾ Projekter band + visible project rows */}
          {renderBand('projects', 'Projekter', visibleProjectRows.length + retiredRows.length)}
          {!collapsedGroups.projects && visibleProjectRows.map(renderEditableRow)}
          {!collapsedGroups.projects && retiredRows.map(renderRetiredRow)}

          {/* 5 — ▾ Ferie og fravær band + visible absence rows */}
          {renderBand('absences', 'Ferie og fravær', visibleAbsenceRows.length + (hasCustomRow ? 1 : 0))}
          {!collapsedGroups.absences && hasCustomRow && renderCustomRow()}
          {!collapsedGroups.absences && visibleAbsenceRows.map(renderEditableRow)}

          {/* 6 — I alt (read-only bottom total, grey; R3 over ALL served data) */}
          <tr className={styles.totalRow}>
            <td className={styles.rowLabel}>I alt</td>
            {days.map((day) => {
              const dateKey = formatDateKey(day)
              const total = dayTotals.get(dateKey) ?? 0
              return <td key={dateKey}>{unknownDates.has(dateKey) ? '?' : total !== 0 ? formatCell(total) : ''}</td>
            })}
            <td className={`${styles.sumCell} ${styles.grandTotal}`}>{unknownDates.size > 0 ? '?' : formatCell(grandTotal)}</td>
          </tr>
        </tbody>
      </table>

      {/* S145/TASK-14516 — the reason a negative entry was refused (announced, visible) */}
      {negativeCell !== null && (
        <p id={NEGATIVE_NOTE_ID} role="alert" className={styles.negativeNote}>
          {NEGATIVE_HOURS_MESSAGE}
        </p>
      )}

      {unreadableNotes.map(({ cellKey, text }) => (
        <p key={cellKey} id={unreadableNoteId(cellKey)} role="alert" className={styles.negativeNote}>
          {text}
        </p>
      ))}

      {/* Flex membership (C3-R4): a wholly off month, or days marked "ikke flex" */}
      {monthOffFlexScheme ? (
        <div className={styles.hiddenNote}>
          Ikke på flexordning i denne måned: dagenes forskelle vises, men tæller ikke med i flexsaldoen.
        </div>
      ) : (
        anyDayOffFlexScheme && (
          <div className={styles.hiddenNote}>
            Dage markeret &quot;{NOT_FLEX_MARK}&quot; er ikke på flexordning og tæller ikke med i flexsaldoen.
          </div>
        )
      )}

      {/* R-5a-144 item 3 — each day whose work exceeds the daily flex credit cap */}
      {cappedDays.map(({ dateKey, worked, counted, excess }) => (
        <div key={`cap-${dateKey}`} className={styles.hiddenNote}>
          {`${dayText(dateKey)}: ${formatCell(worked)} t arbejde, men højst ${formatCell(counted)} t om dagen tæller med i flexsaldoen, så ${formatCell(excess)} t tæller ikke med.`}
        </div>
      ))}

      {/* DV-9 — each saved absence row whose credited hours differ from its stored hours, while the day
          is as saved: below, the day's room clips it; above, a whole day covers all of the room. */}
      {markedRows.map(([cellKey, credited]) => {
        const stored = cellValues.get(cellKey) ?? 0
        const reason = credited < stored ? 'fordi dagen ikke har plads til mere' : 'fordi en hel dag dækker al dagens plads'
        return (
          <div key={cellKey} id={creditedNoteId(cellKey)} className={styles.hiddenNote}>
            {`${rowLabelOf(cellKey.slice(0, -11))} ${dayText(cellKey.slice(-10))}: gemt ${formatCell(stored)} t, medregnet ${formatCell(credited)} t, ${reason}.`}
          </div>
        )
      })}

      {/* W2d-4 — a paid customary day whose hours cannot be computed gives no credit; say why */}
      {unknownCustomDays.map((dateKey) => (
        <div key={dateKey} className={styles.hiddenNote}>
          {`Kutymefridagen ${dayText(dateKey)} godskrives ikke, fordi dens timer ikke kan beregnes: der er ikke angivet kontortid for dagen.`}
        </div>
      ))}

      {/* Hidden-rows affordance (R3): only meaningful under preference filtering */}
      {hiddenRowsWithHours > 0 && (
        <div className={styles.hiddenNote}>
          {onOpenManager ? (
            <button type="button" className={styles.hiddenNoteButton} onClick={onOpenManager}>
              {hiddenNoteText}
            </button>
          ) : (
            <span>{hiddenNoteText}</span>
          )}
        </div>
      )}
    </div>
  )
}
