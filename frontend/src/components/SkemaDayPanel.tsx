// S72 / TASK-7203 — the Skema day panel (design_handoff_skema README §4, prototype
// solA.jsx DayPanel) rendered inside the kit Drawer. The panel is fully CONTROLLED
// (SPRINT-72 R16): all data arrives via props and every mutation leaves via a
// callback — NO fetching, NO save plumbing (the page owns day-state + the debounced
// save; the useSkema module owns the payload builder).
//
// Pinned rules implemented here:
//   R5  — the "Alt fordelt ✓" Resterende mirror uses the backend allocation gate's
//         EXACT tolerance via lib/allocation (round-2dp, |Δ| < 0.005). The handoff's
//         0,1-rounding is DISPLAY-only: per-row "= X,X t", Arbejdstid i alt and the
//         Resterende value render at 1 decimal while ALL comparisons stay exact.
//   R6  — BOTH warning triggers, WARNING-ONLY (no VoluntaryUnsocialHours toggle —
//         recorded follow-up): (i) worked > 9 t → the amber merarbejde/hvile Alert
//         in the meta area; (ii) the minimum-rest rule (the served per-day value) judged on the 24 elapsed
//         hours before each work end (Europe/Copenhagen), over the served month +
//         boundary workTime (pure analyzeRestPeriods), evaluated LIVE against the
//         panel's current periods; a browser without Danish time-zone data shows
//         one informational line instead (never the device's zone).
//   R11 — step 2 DISABLED until step 1 has hours; Færdig closes; "ugyldig" inline
//         on invalid/reversed/overlapping periods; NO absence section, NO
//         clock-in/out; the step-2 header carries the "Administrer projekter" link
//         (exposed as onOpenManager — wired by 7205).
//   D-B — the manual lump-hours entry UI and the manual-hours value are retired
//         (ADR-028, ADR-043 D10): the day total is the clock periods alone.
//   S58 — the relocated validation mirrors (7202 deleted the old dialog): overlap
//         flagging + the 24h day cap, ADVISORY only — the backend 422 stays
//         authoritative (R5: the save contract is frozen).
import { useEffect, useMemo, useRef, useState } from 'react'
import { Drawer } from './ui/Drawer'
import { Alert } from './ui/Alert'
import { Button } from './ui/Button'
import { Input } from './ui/Input'
import {
  analyzeRestPeriods,
  computeDayDiff,
  overlappingPeriodIndices,
  periodHours,
  periodsTotalHours,
  LONG_DAY_WARNING_HOURS,
  MAX_DAY_HOURS,
  restDisplayHours,
  RestZoneUnavailableError,
  type ClockPeriod,
  type DayCells,
  type SkemaDayRow,
} from '../hooks/useSkema'
import type { WorkInterval } from './SkemaGrid'
import { classifyAllocation, unallocated } from '../lib/allocation'
import { DANISH_MONTHS, formatDanishNumber, readHours } from '../lib/locale'
import type { DailyNormDay, WorkTimeDay } from '../types'
import styles from './SkemaDayPanel.module.css'

/** One step-1 period row — raw typed text (the id is a stable React key only). */
export interface DayPanelPeriod extends ClockPeriod {
  id: string
  from: string
  to: string
  /** The text a stored row was opened with, and whether the server cannot read it. */
  stored?: { from: string; to: string; invalid: NonNullable<WorkInterval['invalid']> }
}

/** True while a row still shows a stored period the server cannot read, untouched. */
export function isStoredInvalid(p: DayPanelPeriod): boolean {
  return p.stored?.invalid === true && p.from === p.stored.from && p.to === p.stored.to
}

/** One VISIBLE project row for step 2 (key = projectCode), in preference order. */
export interface DayPanelProjectRow {
  key: string
  label: string
}

interface SkemaDayPanelProps {
  open: boolean
  /** The day, "YYYY-MM-DD". */
  date: string
  /** The day's clock periods (step 1), raw text. Empty → one blank row renders. */
  periods: DayPanelPeriod[]
  /** The VISIBLE project rows (R4 preference order) — step 2 renders one FIXED
      row per entry (no add/remove; membership is the manager modal's job). */
  projectRows: DayPanelProjectRow[]
  /** The day's per-project allocated hours over ALL SERVED projects — not just
      the visible rows (R3: the Resterende indicator must agree with the grid's
      ✓/amber state, which computes over all served data). */
  allocations: ReadonlyMap<string, number>
  /** The day's SERVED norm (null = no dated profile covers the day → blank, R1). */
  dailyNorm: number | null
  /** The day's served row (`days[]`: planned hours, closure, the paid custom, flex membership). */
  servedDay: SkemaDayRow | undefined
  /** The day's absence and project cells as the grid holds them (useSkema.dayCellsOf), so the panel's
      difference is the grid's for the same day and state (R-5a-144 item 4). */
  dayCells: DayCells
  /** The month's served workTime — adjacent-day input for the R6 analysis. */
  monthWorkTime: readonly WorkTimeDay[]
  /** The served 0..2 boundary days (prev-month last / next-month first) — R6. */
  boundaryWorkTime?: readonly WorkTimeDay[]
  /** The served minimum rest per day (hours; null = none in force): each rest-warning work end is
      judged by its own date's value, and a date with none is not judged (RR-7). */
  minimumRest?: readonly DailyNormDay[]
  onPeriodsChange: (date: string, periods: DayPanelPeriod[]) => void
  /** hours: parsed exact value; null = cleared (the page posts it as a removal under
      `cleared`, ADR-043 cell clearing). */
  onAllocationChange: (date: string, projectKey: string, hours: number | null) => void
  /** A field left unreadable gets the value from before it was entered back through this (absent:
      `onAllocationChange`). */
  onAllocationRestore?: (date: string, projectKey: string, hours: number | null) => void
  /** Projects whose stored hours for the day are unknown: shown empty and marked. */
  unknownKeys?: ReadonlySet<string>
  onClose: () => void
  /** The step-2 header's "Administrer projekter" link (wired by 7205). */
  onOpenManager: () => void
}

const DA_DAYS_LONG = ['søndag', 'mandag', 'tirsdag', 'onsdag', 'torsdag', 'fredag', 'lørdag']

/** "mandag 9. marts" — built from Danish arrays (deterministic across ICU). */
function formatLongDanishDate(date: string): string {
  const d = new Date(date + 'T00:00:00')
  return `${DA_DAYS_LONG[d.getDay()]} ${d.getDate()}. ${DANISH_MONTHS[d.getMonth()].toLowerCase()}`
}

/** Signed 1-decimal Danish hours for the meta diff ("+0,6" / "-3,4" / "0,0"). */
function formatSignedHours1(v: number): string {
  const s = v.toFixed(1).replace('.', ',')
  return v > 0 ? `+${s}` : s
}

let nextPeriodId = 1
function mkPeriod(): DayPanelPeriod {
  return { id: `p${nextPeriodId++}`, from: '', to: '' }
}

function IconClose() {
  return (
    <svg width="16" height="16" viewBox="0 0 16 16" fill="none" aria-hidden="true">
      <path d="M4 4L12 12M12 4L4 12" stroke="currentColor" strokeWidth="2" strokeLinecap="square" />
    </svg>
  )
}

function IconTrash() {
  return (
    <svg width="16" height="16" viewBox="0 0 16 16" fill="none" aria-hidden="true">
      <path
        d="M3 4H13M6 4V2.5H10V4M5 4L5.5 13.5H10.5L11 4"
        stroke="currentColor"
        strokeWidth="1.5"
        strokeLinecap="square"
      />
    </svg>
  )
}

export function SkemaDayPanel({
  open,
  date,
  periods,
  projectRows,
  allocations,
  dailyNorm,
  servedDay,
  dayCells,
  monthWorkTime,
  boundaryWorkTime,
  minimumRest,
  onPeriodsChange,
  onAllocationChange,
  onAllocationRestore,
  unknownKeys,
  onClose,
  onOpenManager,
}: SkemaDayPanelProps) {
  const dateLabel = formatLongDanishDate(date)

  // Empty day → render one blank period row (prototype behavior). The synthetic
  // row only enters the page's state once the user edits it; a new day gets a
  // fresh row (the memo keys on `date`).
  // eslint-disable-next-line react-hooks/exhaustive-deps
  const emptyRow = useMemo(() => mkPeriod(), [date])
  const list = useMemo(
    () => (periods.length > 0 ? periods : [emptyRow]),
    [periods, emptyRow],
  )

  const setPeriod = (index: number, patch: Partial<ClockPeriod>) =>
    onPeriodsChange(date, list.map((p, i) => (i === index ? { ...p, ...patch } : p)))
  const addPeriod = () => onPeriodsChange(date, [...list, mkPeriod()])
  const removePeriod = (index: number) =>
    onPeriodsChange(date, list.filter((_, i) => i !== index))

  // ── Derived (exact 2-decimal arithmetic; display rounds to 0,1 — R5) ──
  // A stored period the server cannot read counts 0, also where the screen could read its text.
  const counted = useMemo(() => list.map((p) => (isStoredInvalid(p) ? { ...p, from: '', to: '' } : p)), [list])
  const worked = periodsTotalHours(counted)
  const overlapping = overlappingPeriodIndices(counted)

  // Allocated = Σ over ALL served allocations for the day (R3 — includes
  // projects hidden from the visible rows, so the panel agrees with the grid).
  let allocatedSum = 0
  for (const v of allocations.values()) allocatedSum += v
  const allocationState = classifyAllocation(worked, allocatedSum)
  const remaining = unallocated(worked, allocatedSum)

  // "Diff. fra normtid": the grid's one-day arithmetic over the panel's live periods and the day's cells
  // (useSkema.computeDayDiff), never a second formula; null where the grid's day is blank.
  const dayDiff = computeDayDiff(dailyNorm, servedDay, worked, dayCells)

  const minimumByDate = useMemo(() => new Map((minimumRest ?? []).map((r) => [r.date, r.hours])), [minimumRest])
  const openMinimum = minimumByDate.get(date) ?? null

  // R6 (i): intra-day long-day trigger.
  const longDay = worked > LONG_DAY_WARNING_HOURS

  // R6 (ii): rest analysis, LIVE — overlay the panel's CURRENT periods onto the served
  // month before running the pure helper. Only the missing-zone-data error is caught (it
  // becomes the informational line); any other error still throws.
  const { restWarnings, restZoneMissing } = useMemo(() => {
    const overlayDay: WorkTimeDay = {
      date,
      intervals: counted.map((p) => ({ start: p.from, end: p.to })),
    }
    const overlay = [...monthWorkTime.filter((wt) => wt.date !== date), overlayDay]
    try {
      return { restWarnings: analyzeRestPeriods(overlay, boundaryWorkTime, date, (d) => minimumByDate.get(d) ?? null), restZoneMissing: false }
    } catch (e) {
      if (e instanceof RestZoneUnavailableError) return { restWarnings: null, restZoneMissing: true }
      throw e
    }
  }, [monthWorkTime, boundaryWorkTime, date, counted, minimumByDate])

  // S58 advisory mirrors (backend 422 authoritative).
  const hasOverlap = overlapping.size > 0
  const over24 = worked > MAX_DAY_HOURS

  const stepTwoDisabled = worked <= 0

  // ── Step-2 raw-text editing overlay (decimal comma survives mid-typing;
  // committed values live in the page's state via onAllocationChange) ──
  const [editingAlloc, setEditingAlloc] = useState<{ key: string; raw: string } | null>(null)

  // The overlay must not outlive a value the PAGE changed under it (a refused removal restores the
  // stored allocation while the input is still focused): when the focused allocation changes to
  // something other than what the typing itself propagated, reset the overlay to the page's value.
  // Only the overlay of the PROPAGATED edit is reset: text typed since (a "," or "-" that is never
  // propagated) survives.
  const propagatedAllocRef = useRef<{ key: string; raw: string } | null>(null)
  const lastAllocSeenRef = useRef<{ key: string; value: number | undefined } | null>(null)
  useEffect(() => {
    if (!editingAlloc) {
      lastAllocSeenRef.current = null
      return
    }
    const value = allocations.get(editingAlloc.key)
    const seen = lastAllocSeenRef.current
    lastAllocSeenRef.current = { key: editingAlloc.key, value }
    if (!seen || seen.key !== editingAlloc.key || seen.value === value) return
    const reading = readHours(editingAlloc.raw)
    const typed = reading.ok && reading.hours !== 0 ? (reading.hours ?? undefined) : undefined
    if (typed === value) return
    const propagated = propagatedAllocRef.current
    if (!propagated || propagated.key !== editingAlloc.key || propagated.raw !== editingAlloc.raw) return
    setEditingAlloc({ key: editingAlloc.key, raw: value != null && value !== 0 ? formatDanishNumber(value, 1) : '' })
  }, [allocations, editingAlloc])

  // A text that cannot be read as hours is never passed on. As in the grid, it stays in its field
  // while the allocation is still the one it was typed over (once it differs, the text is forgotten),
  // and is marked only once the field is left.
  const [unreadableAlloc, setUnreadableAlloc] = useState<ReadonlyMap<string, { raw: string; over: number | undefined; marked: boolean }>>(new Map())
  const keptEntry = (key: string) => {
    const kept = unreadableAlloc.get(`${date}:${key}`)
    return kept && kept.over === allocations.get(key) ? kept : undefined
  }
  const unreadableText = (key: string): string | undefined => keptEntry(key)?.raw
  const markedText = (key: string): string | undefined => (keptEntry(key)?.marked ? keptEntry(key)?.raw : undefined)
  useEffect(() => {
    const ofThisDay = `${date}:`
    setUnreadableAlloc((cur) => {
      const replaced = [...cur].filter(([id, e]) => id.startsWith(ofThisDay) && e.over !== allocations.get(id.slice(ofThisDay.length)))
      if (replaced.length === 0) return cur
      const next = new Map(cur)
      for (const [id] of replaced) next.delete(id)
      return next
    })
  }, [allocations, date])

  // A field whose stored value is unknown shows nothing, so the text once typed there goes too.
  useEffect(() => {
    if (!unknownKeys?.size) return
    setUnreadableAlloc((cur) => {
      if (![...unknownKeys].some((key) => cur.has(`${date}:${key}`))) return cur
      const next = new Map(cur)
      for (const key of unknownKeys) next.delete(`${date}:${key}`)
      return next
    })
  }, [unknownKeys, date])

  const allocDisplay = (key: string): string => {
    if (editingAlloc && editingAlloc.key === key) return editingAlloc.raw
    const kept = unreadableText(key)
    if (kept !== undefined) return kept
    const v = allocations.get(key)
    return v != null && v !== 0 && !unknownKeys?.has(key) ? formatDanishNumber(v, 1) : ''
  }

  // The field being entered: its value before, what has been passed on since, and whether the text
  // now cannot be saved. Left that way (also by closing the panel, which fires no blur), the value
  // from before is saved again, since half of what was typed may already be stored.
  const entryRef = useRef<{ date: string; key: string; before: number | undefined; last: number | undefined; rejected: boolean } | null>(null)
  const restoreRef = useRef(onAllocationRestore ?? onAllocationChange)
  useEffect(() => { restoreRef.current = onAllocationRestore ?? onAllocationChange })
  const enterField = (key: string) => {
    const e = entryRef.current
    if (e?.key === key && e.date === date) return
    entryRef.current = { date, key, before: allocations.get(key), last: allocations.get(key), rejected: false }
  }
  const leaveField = () => {
    const e = entryRef.current
    entryRef.current = null
    if (!e || !e.rejected || e.last === e.before) return
    restoreRef.current(e.date, e.key, e.before ?? null)
    setUnreadableAlloc((cur) => {
      const id = `${e.date}:${e.key}`
      const kept = cur.get(id)
      return kept ? new Map(cur).set(id, { ...kept, over: e.before, marked: true }) : cur
    })
  }
  const leaveRef = useRef(leaveField)
  useEffect(() => { leaveRef.current = leaveField })
  useEffect(() => () => leaveRef.current(), [])

  // S145/TASK-14516 — a negative allocation feeds the same Skema cell save, so it is
  // refused here too (flagged + announced, never propagated). `-0` is not negative.
  const [negativeAlloc, setNegativeAlloc] = useState<string | null>(null)

  const handleAllocInput = (key: string, raw: string) => {
    enterField(key)
    setEditingAlloc({ key, raw })
    const reading = readHours(raw)
    const num = reading.ok ? reading.hours : null
    const entry = entryRef.current
    if (entry) entry.rejected = !reading.ok || (num !== null && num < 0)
    setUnreadableAlloc((cur) => {
      const id = `${date}:${key}`
      if (reading.ok && !cur.has(id)) return cur
      const next = new Map(cur)
      const over = allocations.get(key)
      const was = cur.get(id)
      if (reading.ok) next.delete(id)
      else next.set(id, { raw, over, marked: !!was?.marked && was.over === over })
      return next
    })
    if (num !== null && num < 0) {
      setNegativeAlloc(key)
      return
    }
    setNegativeAlloc((cur) => (cur === key ? null : cur))
    if (!reading.ok) return // QUAL-312: unreadable text is not passed on
    propagatedAllocRef.current = { key, raw }
    if (entry) entry.last = num === null || num === 0 ? undefined : num
    onAllocationChange(date, key, num === 0 ? null : num)
  }

  return (
    <Drawer open={open} onClose={onClose} ariaLabel={`Registrér tid — ${dateLabel}`}>
      <div className={styles.head}>
        <div>
          <p className={styles.eyebrow}>Registrér tid</p>
          <h3 className={styles.title}>{dateLabel}</h3>
        </div>
        <button type="button" className={styles.close} onClick={onClose} aria-label="Luk">
          <IconClose />
        </button>
      </div>

      <div className={styles.meta}>
        <span>Diff. fra normtid</span>
        <span
          className={`${styles.metaValue} ${
            dayDiff !== null && dayDiff.flex && dayDiff.diff > 0
              ? styles.diffPos
              : dayDiff !== null && dayDiff.flex && dayDiff.diff < 0
                ? styles.diffNeg
                : ''
          }`}
        >
          {dayDiff !== null ? `${formatSignedHours1(dayDiff.diff)} t` : '—'}
        </span>
        {/* A day off the flex scheme: the figure is shown, uncoloured, and does not count toward flex,
            as the grid marks it (C3-R4; R-5a-146 NOTE 5). */}
        {dayDiff !== null && !dayDiff.flex && <span className={styles.metaHint}>ikke flex</span>}
        <span className={styles.metaHint}>
          norm {dailyNorm !== null ? `${formatDanishNumber(dailyNorm, 1)} t` : '—'}
        </span>
      </div>

      <div className={styles.body}>
        {/* R6 warnings — the panel meta area (both advisory; rule engine definitive) */}
        {(longDay || restWarnings || restZoneMissing) && (
          <div className={styles.warnings}>
            {longDay && (
              <Alert variant="warning">
                {`Mere end 9 timers arbejde på én dag kan udløse merarbejde.${openMinimum !== null ? ` Husk ${formatDanishNumber(openMinimum, 1)} timers hvile til næste vagt.` : ''}`}
              </Alert>
            )}
            {restZoneMissing && (
              <Alert variant="info">
                Hviletiden kan ikke kontrolleres i denne browser, fordi tidszonedata for Danmark
                mangler.
              </Alert>
            )}
            {restWarnings?.map((w) => {
              const shown = restDisplayHours(w.restSeconds)
              return (
                <Alert key={`${w.date}-${w.endsAt}`} variant="warning">
                  {`Denne registrering giver kun ${formatDanishNumber(shown, 1)} ${shown === 1 ? 'times' : 'timers'} sammenhængende hvile i de 24 timer før arbejdet slutter ${formatLongDanishDate(w.date)} kl. ${w.endsAt.slice(0, 5)}.${typeof w.minimumHours === 'number' ? ` Hvile under ${formatDanishNumber(w.minimumHours, 1)} timer registreres som et hviletidsbrud, der er synligt for din leder og kan udløse kompenserende hvile.` : ''}`}
                </Alert>
              )
            })}
          </div>
        )}

        {/* ── Step 1 — Registrér arbejdsperioder ── */}
        <div className={styles.section}>
          <p className={styles.sectionTitle}>
            <span className={styles.step}>1</span> Registrér arbejdsperioder
          </p>
          <div className={styles.form}>
            {list.map((p, i) => {
              const h = periodHours(p)
              const typed = p.from !== '' || p.to !== ''
              const invalid = (typed && h === null) || overlapping.has(i) || isStoredInvalid(p)
              return (
                <div className={styles.periodRow} key={p.id}>
                  <Input
                    id={`period-${p.id}-fra`}
                    className={styles.timeField}
                    value={p.from}
                    placeholder="10:27"
                    inputMode="numeric"
                    error={invalid}
                    onChange={(e) => setPeriod(i, { from: e.target.value })}
                    aria-label="Fra"
                  />
                  <span className={styles.dash} aria-hidden="true">
                    –
                  </span>
                  <Input
                    id={`period-${p.id}-til`}
                    className={styles.timeField}
                    value={p.to}
                    placeholder="13:03"
                    inputMode="numeric"
                    error={invalid}
                    onChange={(e) => setPeriod(i, { to: e.target.value })}
                    aria-label="Til"
                  />
                  <span className={`${styles.periodResult} ${invalid ? styles.periodResultBad : ''}`}>
                    {invalid ? 'ugyldig' : h !== null ? `= ${formatDanishNumber(h, 1)} t` : ''}
                  </span>
                  {list.length > 1 && (
                    <button
                      type="button"
                      className={styles.iconButton}
                      onClick={() => removePeriod(i)}
                      aria-label="Fjern periode"
                    >
                      <IconTrash />
                    </button>
                  )}
                </div>
              )
            })}
            <button type="button" className={styles.addRow} onClick={addPeriod}>
              + Tilføj periode
            </button>
            <div className={styles.workTotal}>
              <span>Arbejdstid i alt</span>
              <span className={styles.strong}>{formatDanishNumber(worked, 1)} t</span>
            </div>
            {hasOverlap && <p className={styles.advisory}>Arbejdsperioderne overlapper hinanden.</p>}
            {over24 && (
              <p className={styles.advisory}>
                Arbejdstid må ikke overstige 24 timer (i alt {formatDanishNumber(worked, 1)} t).
              </p>
            )}
          </div>
        </div>

        <div className={styles.divider} />

        {/* ── Step 2 — Fordel på projekter (dimmed/disabled until step 1 has hours) ── */}
        <div className={`${styles.section} ${stepTwoDisabled ? styles.sectionDim : ''}`}>
          <div className={styles.sectionHead}>
            <p className={styles.sectionTitle}>
              <span className={styles.step}>2</span> Fordel på projekter
            </p>
            <button type="button" className={styles.textLink} onClick={onOpenManager}>
              Administrer projekter
            </button>
          </div>
          <p className={styles.formLead}>
            Fordel dagens arbejdstid på de projekter, du har arbejdet på.
          </p>
          <div className={styles.formTight}>
            {projectRows.map((p) => {
              const reading = readHours(markedText(p.key) ?? '')
              const describedBy = [
                negativeAlloc === p.key ? 'alloc-negative-note' : null,
                reading.ok ? null : `alloc-unreadable-${p.key}`,
              ]
                .filter((id) => id !== null)
                .join(' ')
              return (
              <div className={styles.allocRow} key={p.key}>
                <span className={styles.allocName}>{p.label}</span>
                <Input
                  id={`alloc-${p.key}`}
                  className={styles.allocField}
                  value={allocDisplay(p.key)}
                  placeholder="0"
                  inputMode="decimal"
                  disabled={stepTwoDisabled}
                  onFocus={() => {
                    entryRef.current = null
                    enterField(p.key)
                    // The seeded text counts as this input's remembered value (see the reset above);
                    // unreadable text is never reset.
                    propagatedAllocRef.current =
                      unreadableText(p.key) === undefined ? { key: p.key, raw: allocDisplay(p.key) } : null
                    setEditingAlloc({ key: p.key, raw: allocDisplay(p.key) })
                  }}
                  onChange={(e) => handleAllocInput(p.key, e.target.value)}
                  onBlur={() => {
                    setUnreadableAlloc((cur) => {
                      const id = `${date}:${p.key}`
                      const kept = cur.get(id)
                      return kept && !kept.marked ? new Map(cur).set(id, { ...kept, marked: true }) : cur
                    })
                    leaveField()
                    setEditingAlloc(null)
                    setNegativeAlloc(null)
                  }}
                  error={negativeAlloc === p.key || !reading.ok || unknownKeys?.has(p.key)}
                  aria-describedby={describedBy || undefined}
                  title={unknownKeys?.has(p.key) ? 'Den gemte værdi kendes ikke' : reading.ok ? undefined : reading.message}
                  aria-label={p.label}
                />
                <span className={styles.unit}>t</span>
              </div>
              )
            })}
            {projectRows.map((p) => {
              const reading = readHours(markedText(p.key) ?? '')
              return reading.ok ? null : (
                <p key={p.key} id={`alloc-unreadable-${p.key}`} role="alert" className={styles.negativeNote}>
                  {`${p.label}: ${reading.message}`}
                </p>
              )
            })}
            {negativeAlloc !== null && (
              <p id="alloc-negative-note" role="alert" className={styles.negativeNote}>
                Timer kan ikke være negative
              </p>
            )}
            <div
              className={`${styles.remaining} ${
                allocationState === 'balanced'
                  ? styles.remainingOk
                  : allocationState === 'under'
                    ? styles.remainingLeft
                    : styles.remainingOver
              }`}
            >
              <span>{allocationState === 'over' ? 'Overfordelt' : 'Resterende at fordele'}</span>
              <span className={styles.strong}>
                {allocationState === 'balanced'
                  ? 'Alt fordelt ✓'
                  : allocationState === 'under'
                    ? `${formatDanishNumber(remaining, 1)} t`
                    : `+${formatDanishNumber(Math.abs(remaining), 1)} t`}
              </span>
            </div>
          </div>
        </div>
      </div>

      <div className={styles.foot}>
        <Button variant="primary" onClick={onClose}>
          Færdig
        </Button>
      </div>
    </Drawer>
  )
}
