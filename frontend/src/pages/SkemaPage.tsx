// S72 / TASK-7205 — the Skema PAGE INTEGRATION (design_handoff_skema README §1):
// the redesigned grid (7202), the day-panel drawer (7203) and the manager modal
// (7204) wired over the existing domain machinery — month nav, the 4-card
// balance strip (R10 HYBRID sourcing), ComplianceWarnings (KEPT per R9), the
// existing approval footer, and the D-C 1480px page-local width cap.
//
// Pinned rules implemented here:
//   R2  — the Flex card's "Denne måned" derives from the SAME local month state
//         the grid renders, via computeMonthFlexDelta (useBalanceSummary) — it
//         reconciles with the grid's Diff total BY CONSTRUCTION (one source).
//   R3  — the grid/panel receive ALL served data; `rowPreferences` filters
//         rendering only; the hidden-rows affordance links to the modal.
//         S72 Step-7a B1: the arithmetic/row basis is deriveSkemaRowBasis's
//         UNION of `catalogs` ∪ keys in the served entries/absences — the
//         legacy `projects`/`absenceTypes` fields are the VISIBLE selection
//         for configured users (7201) and are never the basis on their own.
//   R5  — locked months (EMPLOYEE_APPROVED/APPROVED): grid readOnly, the day
//         panel unreachable, saves disabled; the manager modal STAYS reachable
//         (preferences are month-independent view state — ADR-012 locks
//         registrations, not preferences).
//   R11 — the modal opens from BOTH the header button AND the panel's step-2
//         link; modal actions apply LIVE to the grid (optimistic overlay +
//         server-truth refetch).
//   R16 — the page consumes the HOOK's buildWorkTimePayload (the single
//         owner of the clock-time-only payload; ADR-028, ADR-043 D10); preference writes FLUSH pending debounced saves (cells AND
//         workTime) BEFORE the PUT + month refetch, so the refetch can never
//         clobber in-flight local state. S72 Step-7a B2: the flush is failure-
//         AND in-flight-safe — the debounce callbacks retain their save
//         promise in a ref, flushes await it, and persistRowPreferences ABORTS
//         before the PUT when a flush save failed (no silent loss).
//   R6  — S72 Step-7a W2: the day panel receives the LOCALLY-OVERLAID month
//         workTime (the same merged view the save path uses), so the §J
//         adjacent-day analysis sees locally-edited NEIGHBOR days.
//   R9  — AllocationSummary + ProjectPicker retired; ComplianceWarnings kept;
//         the legacy add-row wiring (onWorkIntervalsChange grid plumbing for
//         the deleted "Tilføj periode" row) removed from the page side.
import { useState, useMemo, useCallback, useRef, useEffect, useLayoutEffect, useSyncExternalStore, type Ref } from 'react'
import { useSearchParams } from 'react-router'
import { useAuth } from '../contexts/AuthContext'
import { useCalendarToday } from '../contexts/CalendarContext'
import { useSkema, buildWorkTimePayload, deriveSkemaRowBasis, periodHours, creditedRowMarks, dayCellsOf, overlappingPeriodIndices, readableIntervals } from '../hooks/useSkema'
import type { QuotaError, AbsenceRuleError, AbsenceCapError, ApprovalValidationError, ApprovalAnswer, SkemaRowBasis, SaveBatch, SkemaActionError, SaveCell, RefusedCells, RuleRefusal } from '../hooks/useSkema'
import {
  SkemaGrid,
  type WorkInterval,
  type WorkIntervalsMap,
  type DailyNormMap,
  type ConsumptionBasisMap,
  type SkemaDaysMap,
} from '../components/SkemaGrid'
import { SkemaDayPanel, isStoredInvalid, type DayPanelPeriod, type DayPanelProjectRow } from '../components/SkemaDayPanel'
import { SkemaProjectManager } from '../components/SkemaProjectManager'
import { BlankDaysDialog } from '../components/BlankDaysDialog'
import { BalanceSummary } from '../components/BalanceSummary'
import { ComplianceWarnings } from '../components/ComplianceWarnings'
import { monthChangingMessage } from '../lib/monthVersion'
import { withinDeadline } from '../lib/withinDeadline'
import {
  useBalanceSummary,
  computeMonthFlexDelta,
  deriveMonthAbsenceUsage,
} from '../hooks/useBalanceSummary'
import { useCompliance } from '../hooks/useCompliance'
import {
  putSkemaRowPreferences,
  toRowPreferencesPutBody,
  type SkemaRowPreferencesInvalidPayload,
} from '../lib/api'
import { Button } from '../components/ui/Button'
import { formatMonthLabel } from '../lib/locale'
import { CLOCK_TIMES, CellRecords, type WriteAnswer } from '../lib/cellRecords'
import { MonthSeen, dashDate, daysLineText, round4, screenDifferences } from '../lib/monthSeen'
import { allUnansweredSaves, currentLogin, isPageLocked, loginHolds, registerPageSaves, subscribePageSaves, trackSave, unansweredSaves, worstOutcome, type SaveKind, type SaveOutcome, type SaveReport } from '../lib/pageSaves'
import { entitlementBalanceLabel } from '../lib/entitlementConstants'
import { Badge } from '../components/ui/Badge'
import { Alert } from '../components/ui/Alert'
import { Spinner } from '../components/ui/Spinner'
import type {
  SkemaRowPreferences,
  SkemaRowPreferenceProject,
  SkemaRowPreferenceAbsenceType,
  SkemaCatalogs,
  SkemaMonthData,
  WorkTimeDay,
} from '../types'
import styles from './SkemaPage.module.css'

// S147 QUAL-231 (A-1): ONE vocabulary per error family. This map is keyed by ENTITLEMENT TYPE
// only (the five EntitlementMapping.AbsenceToEntitlementType values) and serves the QUOTA alert
// alone, because the quota 422 sends the entitlement type in `absenceType` and an ENGLISH
// `message`. It holds no stored absence code: the rule alerts (full-day / not-eligible) take the
// server's Danish `message`, else the served catalogue's `label` for the stored code.
function formatQuotaError(q: QuotaError): string {
  const label = entitlementBalanceLabel(q.absenceType)
  const remaining = q.remaining.toFixed(1).replace('.', ',')
  const requested = q.requested.toFixed(1).replace('.', ',')
  return `Du har overskredet din kvote for ${label}. Du har ${remaining} dage tilbage, men forsøgte at registrere ${requested} dage.`
}

/** S73 R4 — the new save-422 families (`absence_full_day_only` /
    `absence_type_not_eligible`) → a comprehensible Danish alert.
    S147 QUAL-231 (A-1): the server's composed Danish `message` leads when present. With no
    `message`, the stored code is named by `labelFor` (the served Skema catalogue's label; the raw code if it is not there). */
function formatAbsenceRuleError(e: AbsenceRuleError, labelFor: (absenceType: string) => string): string {
  if (e.message) return e.message
  const label = labelFor(e.absenceType)
  if (e.error === 'absence_full_day_only') {
    const required =
      e.requiredHours !== undefined ? `${e.requiredHours.toFixed(2).replace(/\.?0+$/, '').replace('.', ',')} t` : null
    return required
      ? `${label} skal registreres som en hel dag (${required}).`
      : `${label} skal registreres som en hel dag.`
  }
  // absence_type_not_eligible
  return `Du er ikke berettiget til ${label} på denne dato.`
}

/** S123 / TASK-12303 — the daily-norm ABSENCE cap 422 (a day's summed absence
    hours exceed the norm) → a comprehensible Danish alert. A body with
    `kind: 'paid-absence-day-bound'` (planned minus worked minus the paid customary day's credit
    leaves no or too little room) names the planned and worked hours, and the customary day's
    credit when it is above 0, instead of the norm (ADR-043 D2, D9). The bound covers unpaid leave
    too, so the sentences say "fravær". A refusal with no room left (`maxHours` 0) although planned
    − worked − the custom's credit is above 0 comes from the bound's allocation check (R-5a-142): a
    whole care or senior day takes the rest of the day, so the fourth sentence says to clear it
    first (R-5a-144 item 1). The body names no absence type. */
function formatAbsenceCapError(e: AbsenceCapError): string {
  const fmt = (h: number) => h.toFixed(2).replace(/\.?0+$/, '').replace('.', ',')
  const total = fmt(e.totalHours)
  const max = fmt(e.maxHours)
  if (e.kind === 'paid-absence-day-bound' && e.plannedHours !== undefined && e.workedHours !== undefined) {
    const planned = fmt(e.plannedHours)
    const worked = fmt(e.workedHours)
    const custom =
      e.customaryDayCredit !== undefined && e.customaryDayCredit > 0 ? `, kutymefridag ${fmt(e.customaryDayCredit)} t` : ''
    const roomLeft = Math.round((Math.max(0, e.plannedHours - e.workedHours) - (e.customaryDayCredit ?? 0)) * 100) / 100
    if (e.plannedHours === 0)
      return `Der er ingen planlagte timer denne dag, så der kan ikke registreres fravær (${total} t).`
    if (e.maxHours === 0 && roomLeft > 0)
      return `En hel omsorgsdag eller seniordag tager allerede resten af dagen (planlagt ${planned} t, registreret arbejde ${worked} t${custom}), så der er ikke plads til dette fravær (${total} t). Fjern først den hele dag, hvis fraværet skal registreres.`
    if (e.maxHours === 0)
      return `Dagen er allerede fyldt: planlagt ${planned} t, registreret arbejde ${worked} t${custom}, så der er ikke plads til fravær (${total} t).`
    return `Dagens fravær (${total} t) er mere end dagen kan rumme: planlagt ${planned} t, registreret arbejde ${worked} t${custom}, så der er plads til højst ${max} t.`
  }
  return `Det samlede fravær for dagen (${total} t) overstiger normtiden (${max} t).`
}

function formatDanishDate(dateStr: string): string {
  try {
    const d = new Date(dateStr + 'T00:00:00')
    return d.toLocaleDateString('da-DK', { weekday: 'long', day: 'numeric', month: 'long' })
  } catch {
    return dateStr
  }
}

function formatHoursDa(h: number): string {
  return h.toFixed(2).replace(/\.?0+$/, '').replace('.', ',')
}

function formatApprovalValidationError(err: ApprovalValidationError): string[] {
  if (err.kind === 'allocation') {
    return err.unbalancedDays.map((d) => {
      const dato = formatDanishDate(d.date)
      if (d.direction === 'under') {
        const remaining = formatHoursDa(d.worked - d.allocated)
        return `Fordel de resterende ${remaining} t på projekter for ${dato}`
      }
      const excess = formatHoursDa(d.allocated - d.worked)
      return `Registrér arbejdstid for de ${excess} t for ${dato}`
    })
  }
  const daysList = err.missingDays.map(formatDanishDate).join(', ')
  return [
    `Ikke alle arbejdsdage er dækket (${err.coveredDays} af ${err.totalWorkdays}). Følgende dage mangler registreringer: ${daysList}`,
  ]
}

function formatDeadline(dateStr: string | null): string {
  if (!dateStr) return ''
  try {
    const d = new Date(dateStr)
    return d.toLocaleDateString('da-DK', { day: 'numeric', month: 'long', year: 'numeric' })
  } catch {
    return dateStr
  }
}

/**
 * S127 / TASK-12707 — the ONE frontend mirror of the backend's Skema lock set.
 *
 * The server locks a month iff its period is `EMPLOYEE_APPROVED` or `APPROVED`
 * (`SkemaEndpoints.IsPeriodLocked`); a null period — nothing sent — is NOT
 * locked. Sending now goes straight to `EMPLOYEE_APPROVED` in one call, so
 * "sent" and "locked" became the same moment: the intermediate `SUBMITTED` state
 * is only reachable for legacy rows, which stay editable and re-sendable.
 *
 * This exists because the page carried TWO encodings of the same rule that had
 * already drifted: `isReadOnly` negated the lock set correctly, while the footer
 * enumerated `DRAFT || SUBMITTED` positively — so an editable grid could sit
 * under a footer that offered no way to send it. Both now read this.
 */
function isPeriodLocked(status: string | null | undefined): boolean {
  return status === 'EMPLOYEE_APPROVED' || status === 'APPROVED'
}

/** Normalize a VALIDATED panel period's raw clock text ("9:05", "09.05", "0905",
    "HH:mm:ss") to the wire "HH:mm" the work-time save expects. Only called on
    periods periodHours() already accepted, so a null here is unreachable belt. Seconds other than
    00 are kept: dropping them turns a period under one minute into a zero-length one. */
function toHHmm(value: string): string | null {
  const m = String(value).trim().match(/^(\d{1,2})[.:]?(\d{2})(?::(\d{2}))?$/)
  if (!m) return null
  const h = Number(m[1])
  const mi = Number(m[2])
  if (h > 23 || mi > 59) return null
  const seconds = m[3] && m[3] !== '00' ? `:${m[3]}` : ''
  return `${String(h).padStart(2, '0')}:${String(mi).padStart(2, '0')}${seconds}`
}

const isBlankPeriod = (p: DayPanelPeriod) => p.from === '' && p.to === ''
const isChangedPeriod = (p: DayPanelPeriod) => !p.stored || p.from !== p.stored.from || p.to !== p.stored.to
const sameIntervals = (a: readonly WorkInterval[], b: readonly WorkInterval[]) =>
  workTimeDayEquals(
    a.map((iv) => ({ start: toHHmm(iv.start) ?? iv.start, end: toHHmm(iv.end) ?? iv.end })),
    b.map((iv) => ({ start: toHHmm(iv.start) ?? iv.start, end: toHHmm(iv.end) ?? iv.end })),
  )

/** What a day's panel rows mean for the save (QUAL-313). A valid row is sent as typed; a blank
    row is removed; a half-typed row keeps the value last saved for it (`sentRows`), and a row never
    saved is left out. `intervals` is null when nothing may be sent: a kept value would overlap an
    edit, an untouched stored period is unreadable (leaving it out would delete it), or no row is
    left although one holds text. */
function planDay(periods: readonly DayPanelPeriod[], sentRows: ReadonlyMap<string, WorkInterval>) {
  const intervals: WorkInterval[] = []
  const keptAt: number[] = []
  let halfTyped = false
  let blocked = false
  for (const p of periods) {
    if (isBlankPeriod(p)) continue
    if (isStoredInvalid(p)) { blocked = true; continue }
    const start = toHHmm(p.from)
    const end = toHHmm(p.to)
    if (periodHours(p) !== null && start !== null && end !== null) {
      intervals.push({ start, end })
      continue
    }
    halfTyped = true
    const kept = sentRows.get(p.id)
    if (kept) {
      keptAt.push(intervals.length)
      intervals.push(kept)
    } else if (p.stored?.invalid) blocked = true
  }
  const overlaps = overlappingPeriodIndices(intervals.map((iv) => ({ from: iv.start, to: iv.end })))
  if (keptAt.some((i) => overlaps.has(i))) blocked = true
  if (intervals.length === 0 && periods.some((p) => !isBlankPeriod(p))) blocked = true
  return { intervals: blocked ? null : intervals, halfTyped }
}

/** S73 Step-7a B2 — value-equality of a single day's work-time intervals, used as
    the overlap guard for the work-time 422 revert: revert a day only when its
    CURRENT local value still equals what the rejected save SENT. */
function workTimeDayEquals(
  aIntervals: WorkInterval[],
  bIntervals: WorkInterval[],
): boolean {
  if (aIntervals.length !== bIntervals.length) return false
  for (let i = 0; i < aIntervals.length; i++) {
    if (aIntervals[i].start !== bIntervals[i].start || aIntervals[i].end !== bIntervals[i].end) {
      return false
    }
  }
  return true
}

/** At most five cells, then how many more. */
function listCells(label: string, items: string[]): string {
  if (items.length === 0) return ''
  const more = items.length > 5 ? ` og ${items.length - 5} mere` : ''
  return ` ${label}: ${items.slice(0, 5).join('; ')}${more}.`
}

/** The cells of a failed save: which were not saved and which show the stored value again, or, when
    it is unknown whether they were saved, which it is about. */
function formatSaveCells(e: RefusedCells & { uncertain?: boolean }): string {
  const maybe = (e.cells ?? []).filter((c) => c.uncertain)
  const not = (e.cells ?? []).filter((c) => !c.uncertain)
  const restored = new Set(e.restored)
  return listCells('Det drejer sig om', maybe.map((c) => c.name))
    + listCells('Ikke gemt', not.map((c) => `${c.name}, ${c.value}`))
    + listCells('Sat tilbage', not.filter((c) => restored.has(c.key)).map((c) => c.name))
}

/** A day's sent clock times: "08:00-16:00", or "fjernet". */
function formatSentTimes(intervals: WorkTimeDay['intervals']): string {
  const clock = (t: string) => (t.length === 8 && t.endsWith(':00') ? t.slice(0, 5) : t)
  return intervals.length === 0 ? 'fjernet' : intervals.map((iv) => `${clock(iv.start)}-${clock(iv.end)}`).join(', ')
}

/** Danish framing for a failed action: names the month it belongs to (the person may have moved
    on since), then the server's message. */
function formatActionError(e: SkemaActionError): string {
  const monthText = formatMonthLabel(e.year, e.month).toLowerCase()
  switch (e.kind) {
    case 'save': {
      const some = e.cells?.some((c) => !c.uncertain) ? 'nogle af ' : ''
      const outcome = e.uncertain ? ` Det er uvist, om ${some}ændringerne blev gemt.` : ' Ændringerne er ikke gemt.'
      return `Kunne ikke gemme (${monthText}): ${e.message.replace(/\.\s*$/, '')}.${outcome}${formatSaveCells(e)}`
    }
    case 'approve':
      if (e.uncertain) return `Det er uvist, om måneden blev sendt til godkendelse (${monthText}): ${e.message}.`
      return `Kunne ikke godkende måneden (${monthText}): ${e.message}`
    case 'reopen':
      if (e.uncertain) return `Det er uvist, om måneden blev genåbnet (${monthText}): ${e.message}.`
      return `Kunne ikke genåbne måneden (${monthText}): ${e.message}`
  }
}

/** Why the row preferences were not saved; the server's body is never shown. With no answer or a
    server error they may have been stored. */
function prefsRefusal(status: number): string {
  if (status === 0 || (status >= 500 && status !== 503))
    return 'Det er uvist, om rækkeindstillingerne blev gemt. Indlæs siden igen for at se dem.'
  const reason = status === 403 ? 'du har ikke adgang til at gemme.'
    : status === 503 ? 'serveren kan ikke tage imod ændringen lige nu.'
    : 'serveren afviste ændringen.'
  return `Kunne ikke gemme rækkeindstillingerne: ${reason}`
}

/** "3. marts" from "2026-03-03". */
function formatShortDate(dateStr: string): string {
  const day = Number(dateStr.slice(8, 10))
  const month = Number(dateStr.slice(5, 7))
  return `${day}. ${formatMonthLabel(Number(dateStr.slice(0, 4)), month).split(' ')[0].toLowerCase()}`
}

/** A queued cell edit with everything needed to send it LATER, correctly: its own month
    envelope and its classification (absence vs project row), both fixed when it was QUEUED. */
interface PendingCell {
  rowKey: string
  date: string
  hours: number | null
  year: number
  month: number
  isAbsence: boolean
  /** A save that puts back the value from before a field was entered. */
  restore?: boolean
  /** Its number in the cell's record (`lib/cellRecords`). */
  seq: number
}
interface MonthEnv { year: number; month: number }

/** The way out of a wait that does not end: a new page asks the server again. */
const RELOAD_HINT = 'Genindlæs siden, hvis det ikke går over.'

/** How long a restoring save may be unanswered before its cell stops showing a value. */
const RESTORE_UNANSWERED_MS = 15_000

/** How long a save waits for the previous one to settle before it proceeds anyway. Ordering is
    only guaranteed while requests settle within this bound; a hung request is NOT aborted or
    replayed (its outcome is unknown), it just stops holding up everything behind it. */
const SAVE_QUEUE_WAIT_MS = 15_000

const NOT_SENT = 'Måneden blev ikke sendt til godkendelse: '
const LOOK_AND_PRESS = 'Se efter, og tryk »Godkend måned« igen.'
/** The server refused the send because the month is not the one that was read (409). */
const CHANGED_SINCE_READ = 'Måneden blev ikke sendt, fordi der er ændret i den, siden siden læste den. Se timerne igennem, og tryk »Godkend måned« igen.'

/** A save's answer: `ok` saved, 422 `rejected` refused, anything else failed (PC-4). */
function outcomeOf(answer: ApprovalAnswer): SaveOutcome {
  return answer === 'ok' ? 'saved' : answer === 'failed' ? 'failed' : 'refused'
}
/** "Send month" and the preference flush read a refusal as settled, as before. */
const isNotFailed = (o: SaveOutcome) => o !== 'failed'

/** Runs `work` for at most `ms`. `timedOut` means the whole of it did not finish in time; the
    work is neither aborted nor replayed (the caller marks it abandoned so it does nothing more).
    A work that throws counts as a failed (false) result, not a timeout. */
function runBounded(work: Promise<boolean>, ms: number): Promise<{ timedOut: boolean; ok: boolean }> {
  return new Promise((resolve) => {
    const timer = setTimeout(() => resolve({ timedOut: true, ok: false }), ms)
    work.then(
      (ok) => { clearTimeout(timer); resolve({ timedOut: false, ok }) },
      () => { clearTimeout(timer); resolve({ timedOut: false, ok: false }) },
    )
  })
}

/** Resolves `true` when `p` settles (either way) or `false` when `ms` passes first (timed out). */
function waitBounded(p: Promise<unknown>, ms: number): Promise<boolean> {
  return new Promise<boolean>((resolve) => {
    const timer = setTimeout(() => resolve(false), ms)
    const done = () => {
      clearTimeout(timer)
      resolve(true)
    }
    p.then(done, done)
  })
}

export function SkemaPage() {
  const { user } = useAuth()
  const employeeId = user?.employeeId ?? ''
  // The login everything on this page is typed under (QUAL-337): a save that waits is not sent
  // once that login is gone or another person's.
  const [login] = useState(currentLogin)

  // Initial period: ?year=&month= from the Årsoversigt drill-in (year clamped to the
  // backend's supported 2000–2100 range — mirrors the year-overview endpoint's own
  // validation; an unclamped year ≥ 10000 throws in DateTime.DaysInMonth server-side
  // (Step-7a cycle-4 Codex) — month clamped 1..12), else today. Only seeds the initial
  // state — subsequent nav uses local setters.
  //
  // S143 / TASK-14303 — "today" is the server-confirmed Europe/Copenhagen business day from
  // `useCalendarToday()` (`contexts/CalendarContext.tsx`), NEVER `new Date()`. The chosen
  // year/month is not a display default: `useSkema` below sends it as the period envelope of
  // BOTH `POST /api/skema/{employeeId}/save` and `POST /api/approval/send` — the second of which
  // CREATES the approval period. A device in the wrong time zone (or with a wrong clock) used to
  // file a person's hours into, and submit for approval, the wrong month — silently. The
  // `today` string is already an authoritative `YYYY-MM-DD` calendar day; it is split into
  // year/month by string position, never re-parsed through a `Date`, so no zone conversion is
  // introduced here.
  const [searchParams] = useSearchParams()
  const today = useCalendarToday()
  const todayYear = Number(today.slice(0, 4))
  const todayMonth = Number(today.slice(5, 7))
  const paramYear = Number(searchParams.get('year'))
  const paramMonth = Number(searchParams.get('month'))
  const [year, setYear] = useState(
    Number.isInteger(paramYear) && paramYear >= 2000 && paramYear <= 2100
      ? paramYear
      : todayYear,
  )
  const [month, setMonth] = useState(
    Number.isInteger(paramMonth) && paramMonth >= 1 && paramMonth <= 12
      ? paramMonth
      : todayMonth,
  )

  // Every month load awaits the page's save queue first (set below, once the queue exists).
  const savesIdleRef = useRef<(year: number, month: number) => Promise<void>>(() => Promise.resolve())
  const awaitSavesIdle = useCallback((y: number, m: number) => savesIdleRef.current(y, m), [])
  // Per month ("2026-3"), the saves of earlier pages that outlived the wait before its load.
  const outlivedRef = useRef(new Map<string, ReturnType<typeof unansweredSaves>>())
  // The last known month and the lines that name a change of vacation days (`lib/monthSeen`, K3).
  const [seen] = useState(() => new MonthSeen())
  useSyncExternalStore(seen.subscribe, seen.getVersion)
  /** The lines as they were when "Godkend måned" was last pressed. */
  const pressedLinesRef = useRef(new Map<string, number>())
  // The reload after a blank-days refusal is compared with what was sent: the press sets the
  // comparison, which answers with the stop to show, or null.
  const compareSentRef = useRef<(reload: SkemaMonthData) => string | null>(() => null)
  const reloadStopRef = useRef<string | null>(null)
  const namesOnLoad = useCallback((reload: SkemaMonthData) => {
    reloadStopRef.current = compareSentRef.current(reload)
    return reloadStopRef.current !== null
  }, [])
  const { data, loading, error, actionError, droppedSaves, addDroppedSave, dismissDroppedSave, reportActionError, confirmSaved, noteRestored, settleDoubt, loadMismatch, clearActionError, quotaError, absenceRuleError, absenceCapError, approvalValidationError, blankDays, clearBlankDays, sentUnread, staleMonth, clearQuotaError, clearAbsenceRuleError, clearAbsenceCapError, clearApprovalValidationError, refetch, saveBatch, readMonth, adoptMonth, employeeApprove, submitAndApprove, reopenPeriod } = useSkema(employeeId, year, month, awaitSavesIdle, namesOnLoad)
  const { data: balanceData, loading: balanceLoading, error: balanceError, refetch: refetchBalance, refresh: refreshBalance } = useBalanceSummary(employeeId, year, month)
  const { result: complianceResult, loading: complianceLoading, error: complianceError, refetch: refetchCompliance, refresh: refreshCompliance } = useCompliance(employeeId, year, month)
  const balanceChanging = monthChangingMessage(balanceError)
  const complianceChanging = monthChangingMessage(complianceError)

  // Local cell values for immediate editing
  const [localCells, setLocalCells] = useState<Map<string, number>>(new Map())
  // Live mirror for the save-retry path (Step-7a c3): a failed save must rebuild
  // its retry from the CURRENT local value, never its stale captured delta.
  const localCellsRef = useRef<Map<string, number>>(localCells)
  useEffect(() => {
    localCellsRef.current = localCells
  }, [localCells])
  // S73 R4 — server-truth cell map (the last refetched/successful month): a 422
  // rejection reverts the affected cells to THIS value. Built the same way as the
  // initial localCells, kept in a ref so the memoized fireCellSave reads it fresh.
  const serverCellsRef = useRef<Map<string, number>>(new Map())
  const pendingChangesRef = useRef<PendingCell[]>([])
  // There is deliberately NO store of failed saves beyond the month they belong to: a save that
  // fails while its month is on screen is re-queued from the local state (which still holds the
  // typed value); one that fails after its month has left the screen is DROPPED and the person
  // is told (a persistent, month-labelled alert from the hook). Replaying old values later could
  // resurrect or overwrite what the server has meanwhile.
  /** The month of the data now held (set in the hydration layout effect). */
  const dataMonthRef = useRef<MonthEnv | null>(null)
  const saveTimerRef = useRef<ReturnType<typeof setTimeout> | null>(null)
  // S72 Step-7a B2 (+ the c2 settled-failure fix) — in-flight save promises
  // (cells / workTime): the debounce callbacks clear their pending state BEFORE
  // the POST resolves, so a flush must await (and read the outcome of) every
  // save that has already left — otherwise a preference PUT + refetch could
  // overtake an unresolved save and clobber it. SETS, not single slots: a newer
  // save must never evict an older unresolved one from the flush's view. A save
  // that settles with FAILURE RE-QUEUES its deltas into the pending structures
  // (the local edits still hold the values), so a later flush retries them and
  // returns false only while persistence genuinely failed — no silent loss, no
  // forgotten-failure window.
  // Each in-flight save is keyed with the month it belongs to, so a timeout notice can name the
  // month of the save that hung.
  const cellSavesInFlightRef = useRef<Map<Promise<SaveOutcome>, MonthEnv>>(new Map())
  const workTimeSavesInFlightRef = useRef<Map<Promise<SaveOutcome>, MonthEnv>>(new Map())
  /** Every save sent or queued and not yet answered, of either kind. A timeout ("stop waiting")
      deletes a save from the two in-flight maps above, never from here: only its own answer
      does. "Log ud" always includes it, so a save that timed out still counts as outstanding
      (QUAL-302). */
  const unsettledSavesRef = useRef<Map<Promise<SaveOutcome>, MonthEnv>>(new Map())
  /** The page's own actions under way ("Godkend måned", a row-preference change), from their
      start to their last answer. "Log ud" waits for them under the same single deadline as the
      saves: such an action sends its request after its own flush, so a logout before it would
      send it without the login. Like the record above, only the action's own end removes it. */
  const actionsRef = useRef<Map<Promise<SaveOutcome>, Exclude<SaveKind, 'save'>>>(new Map())
  const trackAction = useCallback((kind: Exclude<SaveKind, 'save'>, work: () => Promise<SaveOutcome>): Promise<SaveOutcome> => {
    const p = work()
    actionsRef.current.set(p, kind)
    trackSave(p, kind, () => !mountedRef.current)
    // A round held back for the action starts when it is over.
    const forget = () => { actionsRef.current.delete(p); startRoundWhenSaved() }
    p.then(forget, forget)
    return p
  }, [])

  // Build cell values from data (derived; copied into `localCells` DURING RENDER by the
  // S147 hydration block below, not by an effect).
  const cellsFromData = useMemo<Map<string, number>>(() => {
    const cells = new Map<string, number>()
    if (!data) return cells
    for (const entry of data.entries) {
      if (entry.hours !== 0) {
        // S120 — `projectCode` is NULLABLE on the wire (the spec truth the
        // hand-written type hid); the degenerate null key normalizes to '' —
        // the SAME normalization deriveSkemaRowBasis applies, so those hours
        // stay inside the Diff/I alt arithmetic.
        cells.set(`${entry.projectCode ?? ''}:${entry.date}`, entry.hours)
      }
    }
    for (const absence of data.absences) {
      if (absence.hours !== 0) {
        cells.set(`${absence.absenceType}:${absence.date}`, absence.hours)
      }
    }
    return cells
  }, [data])

  // The R3 arithmetic/row basis (S72 Step-7a B1): the UNION of the served
  // catalogs and every key in the month's served entries/absences — NOT the
  // legacy `projects`/`absenceTypes` fields, which are the VISIBLE selection
  // for configured users (7201). Visibility stays the grid's rowPreferences
  // rendering filter; deactivated projects with historical hours enter the
  // basis labeled by their code.
  const rowBasis = useMemo<SkemaRowBasis>(
    () =>
      data
        ? deriveSkemaRowBasis(data)
        : { rows: [], projectKeys: new Set<string>(), absenceKeys: new Set<string>() },
    [data],
  )
  const rows = rowBasis.rows

  // Build the work intervals map from backend workTime
  const workIntervalsFromData = useMemo<WorkIntervalsMap>(() => {
    const map: WorkIntervalsMap = new Map()
    for (const wt of data?.workTime ?? []) {
      if (wt.intervals && wt.intervals.length > 0) {
        map.set(wt.date, wt.intervals.map(iv => ({ start: iv.start, end: iv.end, ...(iv.invalid ? { invalid: true } : {}) })))
      }
    }
    return map
  }, [data])

  // Daily norm map (per-day; null -> blank)
  const dailyNorm = useMemo<DailyNormMap>(() => {
    const map: DailyNormMap = new Map()
    for (const dn of data?.dailyNorm ?? []) {
      map.set(dn.date, dn.hours)
    }
    return map
  }, [data])

  // S73 R5 — the served per-day ADR-032 consumption basis (the full-day snap
  // value; null = no dated profile covers the day → no snap, server fail-closes).
  const consumptionBasis = useMemo<ConsumptionBasisMap>(() => {
    const map: ConsumptionBasisMap = new Map()
    for (const cb of data?.consumptionBasis ?? []) {
      map.set(cb.date, cb.hours)
    }
    return map
  }, [data])

  // The served day rows (`days[]`): planned hours, closure, the paid custom, flex membership.
  const servedDays = useMemo<SkemaDaysMap>(() => new Map((data?.days ?? []).map((d) => [d.date, d])), [data])

  // Local editable work-time state (clock intervals only; manual hours are retired, ADR-043 D10)
  const [localWorkIntervals, setLocalWorkIntervals] = useState<WorkIntervalsMap>(new Map())

  // Live ref so the debounced work-time save reads the latest local state
  const workIntervalsRef = useRef<WorkIntervalsMap>(localWorkIntervals)
  useEffect(() => { workIntervalsRef.current = localWorkIntervals }, [localWorkIntervals])

  // S73 Step-7a B2 — server-truth work-time map (the last refetched/successful
  // month): a work-time 422 reverts the affected day's intervals to THESE values
  // (the mirror of serverCellsRef for cells). Kept in a ref so the memoized
  // fireWorkTimeSave reads it fresh without re-binding.
  const serverWorkIntervalsRef = useRef<WorkIntervalsMap>(new Map())

  // Send-order protection for the 422-revert truth: a per-key sequence number is taken
  // when a save is SENT; a successful save advances server truth for a key only when its
  // number is newer than the one that last advanced it, so an older save completing after
  // a newer one can never move truth backwards. `hydrationEpochRef` bumps whenever fresh
  // data is hydrated: a save result that returns from an earlier epoch (another month, or
  // before a refetch) must not touch the current data's local or server state.
  const saveSeqRef = useRef(0)
  const cellAdvancedSeqRef = useRef<Map<string, number>>(new Map())
  const workTimeAdvancedSeqRef = useRef<Map<string, number>>(new Map())
  const hydrationEpochRef = useRef(0)

  const workTimeDirtyRef = useRef<Set<string>>(new Set())
  // Per dirty day, the number of the write that waits in its record.
  const workTimeQueuedRef = useRef<Map<string, number>>(new Map())
  // Days whose period rows were all removed (and not re-entered since): posted as removals.
  const workTimeRemovedRef = useRef<Set<string>>(new Set())
  // Re-seeds the open day panel's rows for reverted days (set once the panel state exists below).
  const reseedPanelRef = useRef<(dates: string[], exceptSeq?: number) => void>(() => {})
  // Per day, EVERY unanswered work-time save, keyed by its sequence (a removal sends []). The grid
  // must end up equal to the server once saves settle, so a restore goes to the newest save still
  // outstanding and to server truth only when none is. A save settling removes only its own entry.
  const workTimeInFlightRef = useRef<Map<string, Map<number, WorkTimeDay['intervals']>>>(new Map())
  // Days whose open panel holds only half-typed rows: such a day sends nothing, even on a retry.
  const halfTypedDaysRef = useRef<Set<string>>(new Set())

  // The removal announcement: one polite live region (always mounted), spoken once per save that
  // removed something really saved. The count changes the text's trailing character each time,
  // so a second identical announcement is still a change a screen reader speaks.
  const [removalAnnouncements, setRemovalAnnouncements] = useState(0)
  const announceRemoval = useCallback(() => setRemovalAnnouncements((n) => n + 1), [])
  const workTimeSaveTimerRef = useRef<ReturnType<typeof setTimeout> | null>(null)
  // The open day panel's rows, read when a save is sent; per row, the value last sent for it.
  const openDayRef = useRef<string | null>(null)
  const panelPeriodsRef = useRef<DayPanelPeriod[]>([])
  const sentRowsRef = useRef<Map<string, WorkInterval>>(new Map())

  // One record per hours cell (`lib/cellRecords`): whether it is settled, what it held before it was
  // entered and the text that cannot be read. "Godkend måned", "Log ud", the sums and the alerts
  // ask it (QUAL-312).
  const [records] = useState(() => new CellRecords())
  const recordsVersion = useSyncExternalStore(records.subscribe, records.getVersion)

  // A page whose login is gone or replaced sends nothing, and says so.
  const [loginLost, setLoginLost] = useState(false)
  const holds = useCallback(() => {
    const ok = loginHolds(login)
    if (!ok) setLoginLost(true)
    return ok
  }, [login])

  // What a save or an action that does not get through is owed once the page is gone (QUAL-337).
  const mountedRef = useRef(true)
  useEffect(() => {
    mountedRef.current = true
    return () => { mountedRef.current = false }
  }, [])
  const pageGone = useCallback(() => !mountedRef.current, [])

  // After saves, the balances, the rest warnings and the month's absences are read again, in one
  // round. It starts when no save waits to go or is unanswered, also while an older round is out, and
  // nothing waits for it. The month's cells are never replaced by it.
  const figuresOwedRef = useRef(false)
  const roundNoRef = useRef(0)
  const roundConcludedRef = useRef(0)
  const absenceShownRef = useRef(0)
  const absenceFloorRef = useRef(0) // rounds begun before the month held was loaded
  const [roundAbsences, setRoundAbsences] = useState<{ year: number; month: number; absences: SkemaMonthData['absences'] } | null>(null)
  const [roundFailed, setRoundFailed] = useState<MonthEnv | null>(null)
  // A round is owed but held by a save that waits to be sent again: the figures may be old.
  const [figuresHeld, setFiguresHeld] = useState(false)
  /** Reads of cells back under way: the round follows them. */
  const readBacksRef = useRef(0)
  /** Saves an earlier page sent that were unanswered when this one mounted, until watched. */
  const earlierSavesRef = useRef<Promise<SaveOutcome>[]>([])
  // After the earlier page's own unmount, which sends what was still waiting there.
  useEffect(() => {
    earlierSavesRef.current = allUnansweredSaves()
  }, [])
  // Aborted when the page is left: no wait of a read keeps its timer.
  const goneRef = useRef(new AbortController())
  useEffect(() => {
    const gone = new AbortController()
    goneRef.current = gone
    return () => gone.abort()
  }, [])
  const runRound = useCallback(async () => {
    const no = ++roundNoRef.current
    setFiguresHeld(false)
    const absences = readMonth(year, month).then((read) => {
      if (read && no > absenceShownRef.current && no > absenceFloorRef.current) {
        absenceShownRef.current = no
        setRoundAbsences({ year, month, absences: read.absences })
      }
      return read !== null
    })
    const answered = await Promise.all(
      [absences, refreshBalance(), refreshCompliance()].map((read) => withinDeadline(read, false, goneRef.current.signal)),
    )
    if (!mountedRef.current) return
    if (no < roundConcludedRef.current) return
    roundConcludedRef.current = no
    setRoundFailed(answered.every(Boolean) ? null : { year, month })
  }, [year, month, readMonth, refreshBalance, refreshCompliance])
  const runRoundRef = useRef(runRound)
  useLayoutEffect(() => { runRoundRef.current = runRound }, [runRound])
  // Another month reads its own figures: what an earlier round says is not about it.
  useEffect(() => {
    roundConcludedRef.current = roundNoRef.current + 1
    setRoundFailed(null)
    setFiguresHeld(false)
  }, [year, month])
  const startRoundWhenSaved = useCallback(() => {
    if (!mountedRef.current || !figuresOwedRef.current) return
    if (saveTimerRef.current || workTimeSaveTimerRef.current || unsettledSavesRef.current.size > 0) return
    if (allUnansweredSaves().length > 0) { // an earlier visit's: it may be long in coming
      setFiguresHeld(true)
      return
    }
    if (readBacksRef.current > 0) return
    // A row change under way reads the month itself; the round follows it.
    if ([...actionsRef.current.values()].includes('preferences')) return
    // A save that failed and is queued to be sent again is waiting too, with no end in sight.
    if (pendingChangesRef.current.length > 0 || workTimeDirtyRef.current.size > 0) {
      setFiguresHeld(true)
      return
    }
    figuresOwedRef.current = false
    void runRoundRef.current()
  }, [])

  // S147 / QUAL-241 — rehydrate ALL editable local state (cells, work intervals) from the served data DURING RENDER ("adjust state while rendering": React
  // discards this render and re-renders at once, before anything is committed). This used
  // to be three effects, which left one committed render in which the grid and every day
  // trigger were live while local state was still empty (first load) or still the previous
  // month's (month change / refetch). A day panel opened in that gap seeded no periods and
  // a period edit there replaced the day's stored intervals with the partial set. With the
  // copy done in render, no committed render exists whose local state is not the current
  // `data`, so there is nothing to gate and no delay to show.
  const [hydratedFrom, setHydratedFrom] = useState<typeof data>(null)
  if (data !== hydratedFrom) {
    setHydratedFrom(data)
    setLocalCells(cellsFromData)
    setLocalWorkIntervals(workIntervalsFromData)
  }

  // The ref-side of hydration (server truth for the 422 revert, the pending-save queues, the
  // send-order bookkeeping, the epoch) belongs to the data it came from too, but a ref write is
  // a side effect and must not happen in render. A layout effect runs synchronously inside the
  // commit of the hydrated render — before the browser can paint and before any event handler
  // or passive effect can run — so nothing can observe the new state with the old refs. This
  // holds for THIS tree; it would not if a child focused an element (autoFocus / focus() in its
  // own layout phase) and an event handler ran from that, since child layout effects run before
  // this one. (The state copy above must stay in render; that is what removes the un-hydrated
  // commit. Fresh Map copies, so a later save-success mutation never aliases the memoized
  // "from data" maps.)
  //
  // Pending (not yet sent) edits are cleared with the rest: navigation sends every pending edit
  // BEFORE the month changes, so what is still pending here is a save that failed and was
  // re-queued — it is dropped (the person was told by the failure alert), never carried over.
  useLayoutEffect(() => {
    dataMonthRef.current = data ? { year: data.year, month: data.month } : null
    serverCellsRef.current = new Map(cellsFromData)
    serverWorkIntervalsRef.current = new Map(workIntervalsFromData)
    pendingChangesRef.current = []
    workTimeDirtyRef.current = new Set()
    workTimeQueuedRef.current = new Map() // hydrate() drops the unsent writes themselves
    workTimeRemovedRef.current = new Set()
    workTimeInFlightRef.current = new Map()
    halfTypedDaysRef.current = new Set()
    setRemovalAnnouncements(0) // a removal is not news in the next month
    cellAdvancedSeqRef.current = new Map()
    workTimeAdvancedSeqRef.current = new Map()
    hydrationEpochRef.current += 1
    records.hydrate()
    if (data) seen.load(data)
    absenceFloorRef.current = roundNoRef.current
    setRoundAbsences(null)
    startRoundWhenSaved() // what waited to be sent again is dropped above
  }, [data, hydratedFrom, cellsFromData, workIntervalsFromData, records, seen, startRoundWhenSaved])
  // A line belongs to the month it was named on: choosing another removes it.
  useEffect(() => { seen.clearLines() }, [seen, year, month])

  // S147 / QUAL-241 fix-up 1 — the edit surfaces are locked while the displayed month and
  // the held `data` disagree. useSkema keeps the PREVIOUS month's data on screen while the
  // next month loads, and on a FAILED fetch it keeps it for good (loading drops to false),
  // so the test is month IDENTITY, never `loading` alone: otherwise a failed fetch would unlock
  // the old month's data under the new month's day columns. `busyCount` is the second
  // lock: the row-preference sequence and approve/send (flush → request → reload of the SAME
  // month) re-hydrate local state from the reloaded response, which would overwrite anything
  // typed while they were in flight — we lock rather than merge, because the flush before the
  // request has just persisted everything, so nothing is lost and there is no merge logic to
  // get wrong. It is a COUNTER, not a flag: overlapping sequences (two modal actions in a row)
  // must keep the lock until the LAST one has finished.
  const monthMismatch = data != null && (data.year !== year || data.month !== month)
  // The month chosen on screen ("2026-03-"), for work that outlives the render it began in.
  const chosenMonthRef = useRef('')
  useLayoutEffect(() => { chosenMonthRef.current = `${year}-${String(month).padStart(2, '0')}-` }, [year, month])
  const [busyCount, setBusyCount] = useState(0)
  const busy = busyCount > 0
  // Any month load in flight locks editing too (a reload — including one that first waits for
  // queued saves — will replace local state when it lands, so nothing typed meanwhile may count).
  const loadPending = loading && data != null
  // `pageSaves` holders ("Log ud", a switch, a renewal; QUAL-302, PC-5) are counted in the registry,
  // not here: a holder may hold before this page mounted, and the page then starts locked.
  const heldByRegistry = useSyncExternalStore(subscribePageSaves, isPageLocked)
  // A month that was sent but not read since: the page still holds its state from before the send.
  const unread = sentUnread && sentUnread.employeeId === employeeId && sentUnread.year === year && sentUnread.month === month ? sentUnread : null
  // A rule's alert belongs to the month of the save it refused: once that month has left the
  // screen, or a refusal of another month takes its place, it is that month's notice.
  const ruleAlertsRef = useRef<(RuleRefusal | null)[]>([])
  useEffect(() => {
    const move = <T extends RuleRefusal>(slot: number, e: T | null, sentence: (r: T) => string, clear: () => void) => {
      const file = (r: T) => addDroppedSave({
        kind: 'save', message: sentence(r), year: r.year, month: r.month, restored: r.restored,
        dates: (r.cells ?? []).map((c) => c.key.slice(-10)),
        cells: r.cells?.map((c) => ({ ...c, told: { message: sentence((c.told ?? r) as T) } })),
      })
      const was = ruleAlertsRef.current[slot] as T | null | undefined
      ruleAlertsRef.current[slot] = e
      if (was && e && (was.year !== e.year || was.month !== e.month)) file(was)
      if (!e || (e.year === year && e.month === month)) return
      file(e)
      ruleAlertsRef.current[slot] = null
      clear()
    }
    move(0, quotaError, formatQuotaError, clearQuotaError)
    move(1, absenceRuleError, (r) => formatAbsenceRuleError(r, (t) => data?.absenceTypes.find((x) => x.type === t)?.label ?? t), clearAbsenceRuleError)
    move(2, absenceCapError, formatAbsenceCapError, clearAbsenceCapError)
  }, [year, month, data, quotaError, absenceRuleError, absenceCapError, addDroppedSave, clearQuotaError, clearAbsenceRuleError, clearAbsenceCapError])
  // The read of the chosen month got no answer in time.
  // Read again without an answer. A month sent and unread says so in the footer instead.
  const readStale = !unread && staleMonth?.employeeId === employeeId && staleMonth.year === year && staleMonth.month === month
  const figuresOld = figuresHeld || (roundFailed?.year === year && roundFailed.month === month)
  // When one of these two messages goes, the focus its button held moves to the month's title.
  const monthTitleRef = useRef<HTMLHeadingElement>(null)
  const messagesRef = useRef({ stale: false, figures: false })
  // Whether the focus is on a button of one of them: a button that is removed gets no blur.
  const buttonFocusedRef = useRef(false)
  const trackFocus = {
    onFocus: () => { buttonFocusedRef.current = true },
    onBlur: () => { buttonFocusedRef.current = false },
  }
  useEffect(() => {
    const was = messagesRef.current
    messagesRef.current = { stale: readStale, figures: figuresOld }
    const gone = (was.stale && !readStale) || (was.figures && !figuresOld)
    if (gone && buttonFocusedRef.current && document.activeElement === document.body) {
      buttonFocusedRef.current = false
      monthTitleRef.current?.focus()
    }
  }, [readStale, figuresOld])
  const editLocked = monthMismatch || busy || loadPending || heldByRegistry || unread !== null
  const withBusy = useCallback(async <T,>(work: () => Promise<T>): Promise<T> => {
    setBusyCount((c) => c + 1)
    try {
      return await work()
    } finally {
      setBusyCount((c) => c - 1)
    }
  }, [])


  // Debounced work-time save (clock intervals). The payload ALWAYS builds
  // through the hook's buildWorkTimePayload — the single R16 owner.

  /** Serial save queue. Every save carries its own fully classified payload and month (fixed when
      it was queued), so a save made in March still goes to March, classified as it was then. A
      rejected or failed save never blocks the queue.
      ORDERING GUARANTEE, exactly: a save starts when the save ahead of it has settled, OR
      SAVE_QUEUE_WAIT_MS after that save started — whichever comes first (each link's bound starts
      when the link ahead STARTS). While every request settles within the bound, saves reach the
      server strictly one at a time in send order. A request that outlives the bound is neither
      aborted nor replayed (its outcome is unknown) and may still land after later saves. */
  const saveTailRef = useRef<Promise<unknown>>(Promise.resolve())
  // A save that is read back afterwards is two waits. Its request alone, and whether that has been
  // answered: an answered save with only its read out is not an unanswered save.
  const requestsRef = useRef(new WeakMap<Promise<SaveOutcome>, Promise<SaveOutcome>>())
  const answeredRef = useRef(new WeakSet<Promise<SaveOutcome>>())
  const failedSavesRef = useRef(0) // how many requests have failed
  const noteRequest = useCallback((save: Promise<SaveOutcome>, request: Promise<SaveOutcome>) => {
    requestsRef.current.set(save, request)
    void request.then((outcome) => {
      answeredRef.current.add(save)
      if (outcome === 'failed') failedSavesRef.current += 1
    })
  }, [])
  /** Saves whose queue bound passed while they were still unanswered (oldest first), keyed by an
      identity token; removed when the save finally settles or once a notice has named it. */
  const hungSavesRef = useRef<Map<object, MonthEnv>>(new Map())
  /** Serial number of the latest queued save, and the highest one a load notice has already
      covered: a save queued up to that point is never reported again by a later load, even when
      its own queue bound lapses after the notice was given. */
  const saveSerialNoRef = useRef(0)
  const reportedUpToRef = useRef(0)
  const saveSerial = useCallback(
    (batch: SaveBatch, after?: Promise<unknown>[], onLeave?: () => void) => {
      const serial = ++saveSerialNoRef.current
      const prev = saveTailRef.current
      const send = (): ReturnType<typeof saveBatch> => {
        if (!holds()) return Promise.resolve({ status: 'failed', httpStatus: 401, error: 'Ikke sendt: du er ikke længere logget ind' })
        onLeave?.()
        return saveBatch(batch)
      }
      // `after`: saves that must have SETTLED first, however long they take (a restoring save must
      // not overtake the save it undoes).
      const run = (after ? Promise.allSettled(after).then(() => prev) : prev).then(send)
      const token = {}
      saveTailRef.current = prev
        .then(() => waitBounded(run, SAVE_QUEUE_WAIT_MS))
        .then((answered) => {
          if (!answered && serial > reportedUpToRef.current) hungSavesRef.current.set(token, { year: batch.year, month: batch.month })
        })
      const forget = () => { hungSavesRef.current.delete(token) }
      run.then(forget, forget)
      return run
    },
    [saveBatch, holds],
  )
  /** Tell the person a save never answered: "uvist", month-labelled with the month of the save
      that hung when known (else the month on screen). One notice, in the single action slot. */
  const reportUnanswered = useCallback((hung: MonthEnv | null) => {
    const env = hung ?? dataMonthRef.current
    if (!env) return
    reportActionError({
      kind: 'save',
      message: 'Serveren svarede ikke inden for 15 sekunder',
      year: env.year,
      month: env.month,
      uncertain: true,
    })
  }, [reportActionError])

  // A month load is ordered after every queued save (bounded the same way). When that wait gives
  // up because a save never answered, the reloaded month may not show the latest save: say so.
  useLayoutEffect(() => {
    savesIdleRef.current = async (y, m) => {
      const queuedUpTo = saveSerialNoRef.current // the saves this wait covers (not ones queued during it)
      // An earlier page's saves of the month are waited for too: they are not in this page's queue.
      const earlier = unansweredSaves(y, m).filter((e) => !unsettledSavesRef.current.has(e.save))
      const out = new Set(earlier)
      for (const e of earlier) void e.save.then(() => out.delete(e), () => out.delete(e))
      const [answered] = await Promise.all([
        waitBounded(saveTailRef.current, SAVE_QUEUE_WAIT_MS),
        waitBounded(Promise.allSettled(earlier.map((e) => e.save)), SAVE_QUEUE_WAIT_MS),
      ])
      outlivedRef.current.set(`${y}-${m}`, [...out])
      const [hung] = [...hungSavesRef.current.values()]
      hungSavesRef.current.clear() // named once, not at every later load
      records.loadBegins() // the load is asked for when this answers
      if (hung) reportUnanswered(hung)
      else if (!answered) {
        const [live] = [...cellSavesInFlightRef.current.values(), ...workTimeSavesInFlightRef.current.values()]
        reportedUpToRef.current = queuedUpTo // every save queued before this wait is now reported
        reportUnanswered(live ?? null)
      }
    }
  }, [reportUnanswered, records])

  /** What a day's grid value should be: the newest unanswered save (other than `exceptSeq`) that is
      not SUPERSEDED, else server truth. A save is superseded once a newer save for the day has
      been acknowledged (200): it can only be older than what the server holds. */
  const restoreTarget = useCallback((d: string, exceptSeq?: number, newerThan = -1) => {
    let newest = -1
    let target: WorkTimeDay['intervals'] | undefined
    const acknowledged = workTimeAdvancedSeqRef.current.get(d) ?? 0
    for (const [q, intervals] of workTimeInFlightRef.current.get(d) ?? []) {
      if (q !== exceptSeq && q > newerThan && q > acknowledged && q > newest) {
        newest = q
        target = intervals
      }
    }
    return target ?? serverWorkIntervalsRef.current.get(d)
  }, [])

  /** `newerThan`: only a save sent AFTER that one counts (a settled save's own answer). */
  const restoreWorkTimeDays = useCallback((dates: string[], exceptSeq?: number, newerThan?: number) => {
    const targets = dates.map((d): [string, WorkTimeDay['intervals'] | undefined] => [d, restoreTarget(d, exceptSeq, newerThan)])
    // The ref mirrors the grid one render late; patch it now so a decision made in the same tick
    // reads the restored day.
    const mirror = new Map(workIntervalsRef.current)
    for (const [d, target] of targets) {
      if (target && target.length > 0) mirror.set(d, target)
      else mirror.delete(d)
    }
    workIntervalsRef.current = mirror
    setLocalWorkIntervals((prev) => {
      const next = new Map(prev)
      for (const [d, target] of targets) {
        if (target && target.length > 0) next.set(d, target.map((iv) => ({ ...iv })))
        else next.delete(d)
      }
      return next
    })
  }, [restoreTarget])

  /** Shows values that nobody typed (a read, a refusal). The ref is patched at once, not at the
      next render: "Godkend måned" compares what is shown right before it sends. */
  const showCells = useCallback((changes: [string, number | undefined][]) => {
    const apply = (prev: Map<string, number>) => {
      const next = new Map(prev)
      for (const [key, value] of changes) {
        if (value === undefined) next.delete(key)
        else next.set(key, value)
      }
      return next
    }
    localCellsRef.current = apply(localCellsRef.current)
    setLocalCells(apply)
  }, [])

  /** Read the month back and show what the server holds for these cells. A cell with a write out,
      or a newer one since the read began, is left to that write's own answer. If the month cannot
      be read, the value is unknown and is not shown. `notStored`: these cells' restoring save was
      answered as not stored. */
  const readBack = useCallback(async (env: MonthEnv, cells: { rowKey: string; date: string; hours: number | null; isAbsence: boolean; posted?: number }[], notStored: boolean) => {
    const epoch = hydrationEpochRef.current
    const noLaterAnswer = seen.readBegins()
    const marks = cells.map((c) => records.beginRead(`${c.rowKey}:${c.date}`))
    // Bounded: a read that does not answer leaves the value unknown, and "Læs igen" is the way out.
    let month: Awaited<ReturnType<typeof readMonth>> = null
    readBacksRef.current += 1
    try {
      if (holds() && mountedRef.current) {
        // Leaving the page ends the wait at once, unless "Godkend måned" is waiting: then it runs to
        // its limit. Either way the value is read or unknown, and the save answered.
        const ended = new AbortController()
        const leave = () => { if (![...actionsRef.current.values()].includes('approve')) ended.abort() }
        const left = goneRef.current.signal
        left.addEventListener('abort', leave, { once: true })
        month = await withinDeadline(readMonth(env.year, env.month), null, ended.signal)
          .finally(() => left.removeEventListener('abort', leave))
      }
    } finally {
      readBacksRef.current -= 1
      // Whatever waited for this read may now start, once the cells below are settled.
      queueMicrotask(startRoundWhenSaved)
    }
    const answered = month as Awaited<ReturnType<typeof readMonth>>
    // A month no longer shown is settled in the records only; the shown cells are another month's.
    const current = dataMonthRef.current
    const onScreen = current != null && current.year === env.year && current.month === env.month
    // The same month loaded again is left to that load's own read.
    if (onScreen && epoch !== hydrationEpochRef.current) return
    const confirmed: string[] = []
    // For the last known month: the days read, and the cells whose posted hours are what is stored.
    const readDays: string[] = []
    const posted = new Map<string, number>()
    cells.forEach((c, i) => {
      const key = `${c.rowKey}:${c.date}`
      if (!records.readable(key, marks[i])) return
      if (!answered) { records.lose(key); return }
      settleDoubt(key)
      if (!onScreen) { records.read(key, null); return }
      readDays.push(c.date)
      if (c.rowKey === CLOCK_TIMES) {
        const found = answered.workTime.find((w) => w.date === c.date)?.intervals ?? []
        const changed = !workTimeDayEquals(found, workIntervalsRef.current.get(c.date) ?? [])
        if (found.length > 0) serverWorkIntervalsRef.current.set(c.date, found.map((iv) => ({ start: iv.start, end: iv.end, ...(iv.invalid ? { invalid: true } : {}) })))
        else serverWorkIntervalsRef.current.delete(c.date)
        // Times typed since would have made this read out of date, so nothing typed is replaced. A
        // half-typed day has no write: the panel keeps its text.
        restoreWorkTimeDays([c.date])
        if (!halfTypedDaysRef.current.has(c.date)) reseedPanelRef.current([c.date])
        records.read(key, changed ? 'replaced' : null)
        return
      }
      const found = c.isAbsence
        ? answered.absences.find((a) => a.absenceType === c.rowKey && a.date === c.date)?.hours
        : answered.entries.find((e) => (e.projectCode ?? '') === c.rowKey && e.date === c.date)?.hours
      const value = found === 0 ? undefined : found
      if (c.posted !== undefined && round4(c.posted) === round4(value ?? 0)) posted.set(key, c.posted)
      if (value === undefined) serverCellsRef.current.delete(key)
      else serverCellsRef.current.set(key, value)
      const wanted = c.hours === 0 ? undefined : (c.hours ?? undefined)
      // Said when what is stored is not what was asked for or what the field last showed.
      const shown = localCellsRef.current.get(key)
      showCells([[key, value]])
      records.read(key, notStored && value !== wanted ? 'restore' : value !== shown ? 'replaced' : null)
      if (notStored && value === wanted) confirmed.push(c.date)
    })
    if (answered && readDays.length > 0) {
      seen.takeRead(answered, readDays.filter(noLaterAnswer), posted, (key) => localCellsRef.current.get(key))
    }
    // What was asked for is stored after all: its "Ikke gemt" message goes.
    if (confirmed.length > 0) confirmSaved(env.year, env.month, confirmed)
  }, [readMonth, records, seen, holds, confirmSaved, settleDoubt, restoreWorkTimeDays, showCells, startRoundWhenSaved])

  // A day's clock times have the record of an hours cell (`CLOCK_TIMES`): every edit and every save
  // is a write of it, so a read begun before is dropped and the day is read after the last answer.

  /** The day has times to send: a write waits in its record (it replaces one never sent). */
  const markClockDirty = useCallback((date: string) => {
    workTimeDirtyRef.current.add(date)
    workTimeQueuedRef.current.set(date, records.queue(`${CLOCK_TIMES}:${date}`, false))
  }, [records])

  /** "Sat tilbage" is said only of a cell whose stored value is what shows: not while another write
      of it is out, or it has to be read. */
  const putBack = useCallback((keys: string[]) => {
    const unsettled = new Set(records.unsettledKeys())
    return keys.filter((key) => !unsettled.has(key))
  }, [records])

  /** Records the answer of each day's write and reads back the days it leaves in doubt. */
  const answerClockWrites = useCallback((env: MonthEnv, writes: { date: string; seq: number }[], answer: WriteAnswer): Promise<void> => {
    const toRead = writes
      .filter((w) => records.answer(`${CLOCK_TIMES}:${w.date}`, w.seq, answer))
      .map((w) => ({ rowKey: CLOCK_TIMES, date: w.date, hours: null, isAbsence: false }))
    return toRead.length > 0 ? readBack(env, toRead, false) : Promise.resolve()
  }, [records, readBack])

  /** Days that will not send after all: their waiting writes go, as refused (nothing of the
      person's waits). Resolves when the read that may follow has ended. */
  const withdrawClockWrites = useCallback((dates: string[]): Promise<void> => {
    const env = dataMonthRef.current
    const writes = dates.flatMap((date) => {
      const seq = workTimeQueuedRef.current.get(date)
      workTimeQueuedRef.current.delete(date)
      return seq === undefined ? [] : [{ date, seq }]
    })
    return env ? answerClockWrites(env, writes, 'refused') : Promise.resolve()
  }, [answerClockWrites])

  /** Send work-time rows under their own month (the month on screen when they were queued). On
      FAILURE: while that month is still the data on screen the dates go back to the dirty set
      (the local refs still hold the edits, so a retry rebuilds from live state); once it has
      left the screen the save is DROPPED (the hook's persistent, month-labelled alert tells the
      person) — it is never replayed. */
  const sendWorkTime = useCallback((env: MonthEnv, payload: WorkTimeDay[], clearedDates: string[] = []): Promise<SaveOutcome> => {
    if (payload.length === 0 && clearedDates.length === 0) return Promise.resolve('saved')
    const dates = [...payload.map((r) => r.date), ...clearedDates]
    const epoch = hydrationEpochRef.current
    const seq = ++saveSeqRef.current
    // What each date SENDS (the frozen rows; a removed day sends none), so a 422 revert can be
    // overlap-guarded: revert a day ONLY when its CURRENT local work-time still equals what this
    // save sent.
    const sentByDate = new Map<string, { intervals: WorkTimeDay['intervals'] }>([
      ...payload.map((r): [string, { intervals: WorkTimeDay['intervals'] }] => [r.date, { intervals: r.intervals }]),
      ...clearedDates.map((d): [string, { intervals: WorkTimeDay['intervals'] }] => [d, { intervals: [] }]),
    ])
    for (const d of dates) {
      const outstanding = workTimeInFlightRef.current.get(d) ?? new Map()
      outstanding.set(seq, sentByDate.get(d)!.intervals)
      workTimeInFlightRef.current.set(d, outstanding)
    }
    const writes = dates.map((date) => ({ date, seq: workTimeQueuedRef.current.get(date)! }))
    for (const d of dates) workTimeQueuedRef.current.delete(d)
    const forgetInFlight = () => {
      for (const d of dates) {
        const outstanding = workTimeInFlightRef.current.get(d)
        outstanding?.delete(seq)
        if (outstanding?.size === 0) workTimeInFlightRef.current.delete(d)
      }
    }
    const cells: SaveCell[] = [...sentByDate].map(([d, sent]) => ({
      key: `${CLOCK_TIMES}:${d}`,
      name: `Arbejdstid, ${formatShortDate(d)}`,
      value: formatSentTimes(sent.intervals),
    }))
    const request = saveSerial({
      cells,
      year: env.year,
      month: env.month,
      entries: null,
      absences: null,
      workTime: payload,
      cleared: { entries: null, absences: null, workTime: clearedDates.map((date) => ({ date })) },
      isDropped: () => epoch !== hydrationEpochRef.current,
    }, undefined, () => { for (const w of writes) records.departed(`${CLOCK_TIMES}:${w.date}`, w.seq) })
    const save = request.then((result) => {
      const current = dataMonthRef.current
      const here =
        current != null && current.year === env.year && current.month === env.month && epoch === hydrationEpochRef.current
      // Answered: it is no longer what a restore or a read-back may show.
      forgetInFlight()
      // No answer, or a server fault: the save may or may not be stored.
      const answer: WriteAnswer = result.status === 'ok' ? 'stored' : result.status === 'rejected' ? 'refused'
        : result.httpStatus === 0 || result.httpStatus >= 500 ? 'lost' : 'failed'
      if (answer === 'stored' || answer === 'lost') figuresOwedRef.current = true
      /** The read-back is part of the save: a flush waits for it too. */
      const settle = () => answerClockWrites(env, writes, answer).then(() => outcomeOf(result.status))
      if (!here) {
        // Not the data now held (month navigation, refetch): never touch the current local or
        // server-truth state with it. A failure is DROPPED (the alert comes from the hook).
        return settle()
      }
      if (result.status === 'rejected') {
        // 422 — REVERT each affected day's work-time to the newest save still outstanding, else
        // server truth (mirror of
        // fireCellSave). The alert is already surfaced by the hook; the revert
        // is what makes "422 resolved" honest (the rejected edit no longer lingers
        // for a later preference flush / refetch to silently discard). Counts
        // RESOLVED (the day reverted → nothing stale).
        const revertDates: string[] = []
        for (const d of dates) {
          const sent = sentByDate.get(d)!
          // Overlap guard: skip a day a NEWER edit has changed since the send.
          if (!workTimeDayEquals(sent.intervals, workIntervalsRef.current.get(d) ?? [])) continue
          revertDates.push(d)
        }
        if (revertDates.length > 0) {
          restoreWorkTimeDays(revertDates, seq)
          reseedPanelRef.current(revertDates, seq)
        }
        // Resolved: reverted to the newest outstanding save, else server truth.
        const settled = settle()
        noteRestored(putBack(revertDates.map((d) => `${CLOCK_TIMES}:${d}`)))
        return settled
      }
      if (result.status === 'ok') {
        // S73 Step-7a cycle-2 B2 — ADVANCE server truth on a SUCCESSFUL save, so a later 422
        // reverts to the last KNOWN-GOOD server state, not the originally loaded one. Saves
        // settle strictly in send order (the serial queue); the per-day send-order number is a
        // belt-and-braces guard.
        let removedSomething = false
        for (const d of dates) {
          const sent = sentByDate.get(d)!
          // N-3: a removal is announced only when server truth held a value for the day.
          if (clearedDates.includes(d) && (serverWorkIntervalsRef.current.get(d)?.length ?? 0) > 0) removedSomething = true
          if ((workTimeAdvancedSeqRef.current.get(d) ?? 0) > seq) continue
          workTimeAdvancedSeqRef.current.set(d, seq)
          if (sent.intervals.length > 0)
            serverWorkIntervalsRef.current.set(d, sent.intervals.map((iv) => ({ ...iv })))
          else serverWorkIntervalsRef.current.delete(d)
        }
        if (removedSomething) announceRemoval()
        seen.takeAnswer(seq, env, result.days, new Map(), (key) => localCellsRef.current.get(key))
        // The grid matches the server: a day with no newer unsent change shows the newest save sent
        // after this one that is still outstanding, else server truth (which this save advanced).
        const settled = dates.filter((d) => !workTimeDirtyRef.current.has(d))
        if (settled.length > 0) restoreWorkTimeDays(settled, seq, seq)
        return settle()
      }
      // status 'failed' (400/401/403/404/409/5xx/network) — re-queue the dirty dates (B2 retry;
      // the local refs still hold the edits), EXCEPT a day whose panel is half-typed: that day
      // sends nothing, and the grid goes back to what is in flight or stored.
      // A SUPERSEDED save (a newer one for the day was acknowledged) is simply dropped: it can
      // only hold older times than the server, so re-queueing it would overwrite them.
      const halfTyped = dates.filter((d) => halfTypedDaysRef.current.has(d))
      for (const d of dates) {
        if (halfTyped.includes(d) || (workTimeAdvancedSeqRef.current.get(d) ?? 0) > seq) continue
        markClockDirty(d)
        // A removal that failed while the grid shows the day empty is retried as a removal (a
        // half-typed withdrawal may have dropped its mark).
        if (clearedDates.includes(d) && (workIntervalsRef.current.get(d)?.length ?? 0) === 0) workTimeRemovedRef.current.add(d)
      }
      if (halfTyped.length > 0) {
        for (const d of halfTyped) workTimeRemovedRef.current.delete(d)
        restoreWorkTimeDays(halfTyped, seq)
      }
      return settle()
    })
    workTimeSavesInFlightRef.current.set(save, env)
    unsettledSavesRef.current.set(save, env)
    noteRequest(save, request.then((r) => outcomeOf(r.status)))
    trackSave(save, 'save', pageGone, { login, year: env.year, month: env.month, cells: [], days: dates })
    for (const w of writes) records.send(`${CLOCK_TIMES}:${w.date}`, w.seq, save)
    void save.finally(() => {
      workTimeSavesInFlightRef.current.delete(save)
      unsettledSavesRef.current.delete(save)
      startRoundWhenSaved()
    })
    return save
  }, [saveSerial, announceRemoval, restoreWorkTimeDays, pageGone, login, records, seen, markClockDirty, answerClockWrites, noteRequest, startRoundWhenSaved, noteRestored, putBack])

  /** Fire a workTime save for the given dirty dates (the month on screen; the payload is built
      from the live refs NOW). A day with intervals is posted; a day whose period rows were all
      removed (marked by `handleWorkIntervalsChange`) is posted as a removal; any other day with
      no interval is posted as NOTHING — the server refuses an empty posted day (400
      `skema_work_time_day_empty`), and a stale or half-typed day is not an intent to remove.
      The read that follows a withdrawal is waited for like a save's own: it is part of what this
      returns, and a flush or "Log ud" that starts while it is out waits for it too. */
  const fireWorkTimeSave = useCallback((dates: string[]): Promise<SaveOutcome> => {
    const env = dataMonthRef.current
    if (!env) return Promise.resolve('saved')
    const posted = dates.filter((d) => (workIntervalsRef.current.get(d)?.length ?? 0) > 0)
    const removed = dates.filter((d) => !posted.includes(d) && workTimeRemovedRef.current.has(d))
    const dropped = dates.filter((d) => !posted.includes(d) && !removed.includes(d))
    const read = withdrawClockWrites(dropped).then((): SaveOutcome => 'saved')
    if (dropped.length > 0) {
      workTimeSavesInFlightRef.current.set(read, env)
      unsettledSavesRef.current.set(read, env)
      noteRequest(read, Promise.resolve('saved'))
      void read.finally(() => {
        workTimeSavesInFlightRef.current.delete(read)
        unsettledSavesRef.current.delete(read)
        startRoundWhenSaved()
      })
    }
    const open = openDayRef.current
    if (open !== null && dates.includes(open)) {
      for (const p of panelPeriodsRef.current) {
        const start = toHHmm(p.from)
        const end = toHHmm(p.to)
        if (isBlankPeriod(p)) sentRowsRef.current.delete(p.id)
        else if (periodHours(p) !== null && start !== null && end !== null) sentRowsRef.current.set(p.id, { start, end })
      }
    }
    const sent = sendWorkTime(env, buildWorkTimePayload(posted, workIntervalsRef.current), removed)
    return Promise.all([sent, read]).then(([outcome]) => outcome)
  }, [sendWorkTime, withdrawClockWrites, noteRequest, startRoundWhenSaved])

  /** Bound a WHOLE flush (the in-flight saves it awaits AND the saves it fires itself). On timeout
      the flush is abandoned (it fires nothing more), the saves still unanswered are released from
      the in-flight set, the "uvist" notice names the month of the first of them, and the flush
      counts as failed. Nothing is aborted or replayed.
      A read is not an unanswered save: when only reads are out at the deadline nothing is named
      (the cells being read are unknown, which "Godkend måned" says). Of another month only the
      save's request is waited for. */
  const flushBounded = useCallback(
    async (
      inFlightRef: { current: Map<Promise<SaveOutcome>, MonthEnv> },
      body: (answers: () => Promise<SaveOutcome[]>, tracked: Map<Promise<SaveOutcome>, MonthEnv>, isAbandoned: () => boolean) => Promise<boolean>,
    ): Promise<boolean> => {
      const shown = dataMonthRef.current
      const tracked = new Map(inFlightRef.current)
      let abandoned = false
      const answers = () => Promise.all([...tracked].map(([save, env]) =>
        env.year === shown?.year && env.month === shown?.month ? save : requestsRef.current.get(save) ?? save))
      const outcome = await runBounded(body(answers, tracked, () => abandoned), SAVE_QUEUE_WAIT_MS)
      if (!outcome.timedOut) return outcome.ok
      abandoned = true
      const hung: MonthEnv[] = []
      for (const [pr, env] of tracked) {
        if (!inFlightRef.current.has(pr)) continue // it did answer
        if (!answeredRef.current.has(pr)) hung.push(env)
        inFlightRef.current.delete(pr)
      }
      if (hung.length > 0) reportUnanswered(hung[0])
      return false
    },
    [reportUnanswered],
  )

  /** Flush pending debounced WORK-TIME saves (B2: fires any pending debounce immediately AND
      awaits the in-flight POSTs). Returns false when any involved save failed — callers must not
      refetch over unsaved state. The WHOLE flush is bounded (see flushBounded): a POST that never
      answers — one already in flight or one this flush fires — counts as a failed flush, so a
      hung request cannot hold Godkend or a preference action forever. */
  const flushWorkTimeSave = useCallback(async (): Promise<boolean> => {
    if (workTimeSaveTimerRef.current) {
      clearTimeout(workTimeSaveTimerRef.current)
      workTimeSaveTimerRef.current = null
    }
    return flushBounded(workTimeSavesInFlightRef, async (answers, tracked, isAbandoned) => {
      // Await every POST that already left (B2: sets, so no save is evicted) —
      // their outcomes count toward the flush result; failures re-queue, so the
      // retry below picks them up in the same flush.
      let settledOk: boolean
      try {
        settledOk = (await answers()).every(isNotFailed)
      } catch {
        settledOk = false
      }
      if (isAbandoned()) return false
      if (workTimeDirtyRef.current.size === 0) {
        startRoundWhenSaved()
        return settledOk
      }
      const dates = [...workTimeDirtyRef.current]
      workTimeDirtyRef.current = new Set()
      const before = new Set(workTimeSavesInFlightRef.current.keys())
      const fired = fireWorkTimeSave(dates)
      for (const [pr, env] of workTimeSavesInFlightRef.current) if (!before.has(pr)) tracked.set(pr, env)
      const firedOk = isNotFailed(await fired) // always awaited (never short-circuited): a hung retry stays bounded
      return settledOk && firedOk
    })
  }, [fireWorkTimeSave, flushBounded, startRoundWhenSaved])

  const scheduleWorkTimeSave = useCallback((date: string) => {
    markClockDirty(date)
    if (workTimeSaveTimerRef.current) clearTimeout(workTimeSaveTimerRef.current)
    workTimeSaveTimerRef.current = setTimeout(() => {
      workTimeSaveTimerRef.current = null
      const dates = [...workTimeDirtyRef.current]
      workTimeDirtyRef.current = new Set()
      void fireWorkTimeSave(dates)
      startRoundWhenSaved()
    }, 1000)
  }, [fireWorkTimeSave, markClockDirty, startRoundWhenSaved])

  /** `intervals` is the day's valid set; an empty set is an explicit removal of the day (the
      caller guarantees every row of the day panel is blank). */
  const handleWorkIntervalsChange = useCallback(
    (date: string, intervals: WorkInterval[]) => {
      if (editLocked) return
      if (intervals.length === 0) workTimeRemovedRef.current.add(date)
      else workTimeRemovedRef.current.delete(date)
      setLocalWorkIntervals(prev => {
        const next = new Map(prev)
        if (intervals.length === 0) {
          next.delete(date)
        } else {
          next.set(date, intervals)
        }
        return next
      })
      scheduleWorkTimeSave(date)
    },
    [scheduleWorkTimeSave, editLocked]
  )

  // Approval status
  const approvalStatus = data?.approval?.status ?? 'DRAFT'
  // The approved/submitted-month lock (the S147 month-identity / prefs locks are `editLocked`).
  const isPeriodReadOnly = isPeriodLocked(approvalStatus)
  const isReadOnly = isPeriodReadOnly || editLocked
  // The day panel closes only for the two "wrong data" reasons, not for a prefs sequence
  // (the manager modal opens FROM the panel; closing it per action would lose the context).
  const panelBlocked = isPeriodReadOnly || monthMismatch

  /** S73 R4 — fire a cell save for the given changes and split the rejected-save
      policy INSIDE the failure handler:

      • status 'ok'        → resolved (returns true).
      • status 'rejected'  (422, or a 400 refused for good — see useSkema) → REVERT the affected cells to server
        truth + surface the alert; counts RESOLVED (returns true) so the flush
        proceeds (dropped + reverted leaves nothing stale). The revert is GUARDED
        by the S72-c3 overlap shape: a cell reverts ONLY when its CURRENT local
        value still equals the value the rejected save SENT (and no newer pending
        edit owns it) — a newer edit keeps the cell.
      • status 'failed'    (any other 400, 401/403/404/409/5xx/network) → KEEP the edits + the B2
        re-queue/retry posture (returns false). 401/403 are credential-shaped — a
        mid-edit session expiry must never discard typed cells. For the month still on
        screen the re-queue rebuilds FROM LIVE LOCAL STATE (Step-7a c2/c3), never the
        stale captured delta, and never over a NEWER pending entry. An emptied cell (live
        undefined) is re-queued as a removal, like any edit. For any other month
        (the person navigated on) the save is DROPPED and the hook's alert says so.

      An emptied or 0 cell is posted under `cleared` (ADR-043 cell clearing), never dropped; on a
      200 it is recorded absent, and a removal of a value server truth held is announced.

      A change set is split by month; each group is one POST under its own envelope, with
      the classification (absence vs project) fixed when the edit was queued. */
  const fireCellGroup = useCallback((changes: PendingCell[]): Promise<SaveOutcome> => {
    const keys = changes.map((c) => `${c.rowKey}:${c.date}`)
    // A batch that touches a cell being restored waits for every earlier write of its cells.
    const after = records.earlier(keys)
    const env: MonthEnv = { year: changes[0].year, month: changes[0].month }
    const epoch = hydrationEpochRef.current
    const seq = ++saveSeqRef.current
    const entries: NonNullable<SaveBatch['entries']> = []
    const absences: NonNullable<SaveBatch['absences']> = []
    const clearedEntries: { date: string; projectCode: string }[] = []
    const clearedAbsences: { date: string; absenceType: string }[] = []
    for (const c of changes) {
      if (c.hours == null || c.hours === 0) {
        if (c.isAbsence) clearedAbsences.push({ date: c.date, absenceType: c.rowKey })
        else clearedEntries.push({ date: c.date, projectCode: c.rowKey })
      } else if (c.isAbsence) absences.push({ date: c.date, absenceType: c.rowKey, hours: c.hours })
      else entries.push({ date: c.date, projectCode: c.rowKey, hours: c.hours })
    }
    const cleared = { entries: clearedEntries, absences: clearedAbsences, workTime: null }
    const cells: SaveCell[] = changes.map((c) => ({
      key: `${c.rowKey}:${c.date}`,
      name: `${rows.find((r) => r.key === c.rowKey)?.label ?? c.rowKey}, ${formatShortDate(c.date)}`,
      value: c.hours == null || c.hours === 0 ? 'fjernet' : c.hours.toFixed(2).replace('.', ','),
    }))
    const request = saveSerial({ cells, year: env.year, month: env.month, entries, absences, workTime: null, cleared, isDropped: () => epoch !== hydrationEpochRef.current }, after,
      () => { for (const c of changes) records.departed(`${c.rowKey}:${c.date}`, c.seq) })
    const save = request.then((result) => {
      const current = dataMonthRef.current
      const here =
        current != null && current.year === env.year && current.month === env.month && epoch === hydrationEpochRef.current
      // No answer, or a server fault: the save may or may not be stored.
      const answer: WriteAnswer = result.status === 'ok' ? 'stored' : result.status === 'rejected' ? 'refused'
        : result.httpStatus === 0 || result.httpStatus >= 500 ? 'lost' : 'failed'
      if (answer === 'stored' || answer === 'lost') figuresOwedRef.current = true
      /** Records the answer for each cell and reads back those it leaves in doubt. The read is part
          of the save: a flush waits for it too. */
      const settle = (): Promise<SaveOutcome> => {
        const toRead = changes.filter((c) => records.answer(`${c.rowKey}:${c.date}`, c.seq, answer))
          .map((c) => ({ ...c, posted: c.hours ?? 0 }))
        const outcome = outcomeOf(result.status)
        if (toRead.length === 0) return Promise.resolve(outcome)
        const restores = toRead.filter((c) => c.restore)
        const others = toRead.filter((c) => !c.restore)
        return Promise.all([
          restores.length > 0 ? readBack(env, restores, result.status !== 'ok') : null,
          others.length > 0 ? readBack(env, others, false) : null,
        ]).then(() => outcome)
      }
      // Not the data now held: never touch the current local or server-truth state with it. A
      // failure is DROPPED (the alert comes from the hook), never replayed.
      if (!here) return settle()
      if (result.status === 'ok') {
        // S73 Step-7a cycle-2 B2 — ADVANCE server truth on a SUCCESSFUL cell save (symmetric
        // to the work-time fix), even when a newer local edit exists. Saves settle in send
        // order (the serial queue); the per-cell number is a belt-and-braces guard. A clear
        // (null/0) sets server truth to absent.
        let removedSomething = false
        for (const c of changes) {
          const cellKey = `${c.rowKey}:${c.date}`
          const sent = c.hours === null || c.hours === 0 ? undefined : c.hours
          // N-3: a removal is announced only when server truth held a value for the cell.
          if (sent === undefined && serverCellsRef.current.has(cellKey)) removedSomething = true
          if ((cellAdvancedSeqRef.current.get(cellKey) ?? 0) > seq) continue
          cellAdvancedSeqRef.current.set(cellKey, seq)
          if (sent === undefined) serverCellsRef.current.delete(cellKey)
          else serverCellsRef.current.set(cellKey, sent)
        }
        if (removedSomething) announceRemoval()
        seen.takeAnswer(seq, env, result.days, new Map(changes.map((c) => [`${c.rowKey}:${c.date}`, c.hours ?? 0])), (key) => localCellsRef.current.get(key))
        return settle()
      }
      if (result.status === 'rejected') {
        // Refused — revert the affected cells to server truth, overlap-guarded.
        const reverts: { rowKey: string; date: string; hours: number | null }[] = []
        for (const c of changes) {
          const cellKey = `${c.rowKey}:${c.date}`
          if (records.newest(cellKey) > c.seq) continue // a newer write owns the cell
          const live = localCellsRef.current.get(cellKey)
          // The overlap guard: revert ONLY when the live value still equals what
          // was SENT (a newer edit owns the cell otherwise). `c.hours` null/0
          // means the sent value was a clear — compare against an absent live.
          const sent = c.hours === null || c.hours === 0 ? undefined : c.hours
          if (live !== sent) continue
          const truth = serverCellsRef.current.get(cellKey)
          reverts.push({ rowKey: c.rowKey, date: c.date, hours: truth ?? null })
        }
        if (reverts.length > 0) showCells(reverts.map((r) => [`${r.rowKey}:${r.date}`, r.hours ?? undefined]))
        // Resolved: the rejected deltas dropped + reverted → nothing stale.
        const settled = settle()
        noteRestored(putBack(reverts.map((r) => `${r.rowKey}:${r.date}`)))
        return settled
      }
      // status 'failed' — re-queue FROM LIVE LOCAL STATE (B2), retryable, keeping the row's
      // own envelope and classification.
      for (const c of changes) {
        const cellKey = `${c.rowKey}:${c.date}`
        // An older save is not sent again once a newer write owns the cell, and a restoring save is
        // never sent again on its own: the read-back shows what is stored.
        if (c.restore || records.newest(cellKey) !== c.seq) continue
        const live = localCellsRef.current.get(cellKey)
        pendingChangesRef.current.push({ ...c, hours: live ?? null, seq: records.queue(cellKey, false) })
      }
      return settle()
    })
    cellSavesInFlightRef.current.set(save, env)
    unsettledSavesRef.current.set(save, env)
    noteRequest(save, request.then((r) => outcomeOf(r.status)))
    trackSave(save, 'save', pageGone, { login, year: env.year, month: env.month, cells: keys, days: [] })
    for (const c of changes) records.send(`${c.rowKey}:${c.date}`, c.seq, save)
    void save.finally(() => {
      cellSavesInFlightRef.current.delete(save)
      unsettledSavesRef.current.delete(save)
      startRoundWhenSaved()
    })
    return save
  }, [saveSerial, announceRemoval, records, seen, readBack, pageGone, login, noteRequest, showCells, startRoundWhenSaved, noteRestored, putBack, rows])

  const fireCellSave = useCallback((changes: PendingCell[]): Promise<SaveOutcome> => {
    const groups = new Map<string, PendingCell[]>()
    for (const c of changes) {
      const k = `${c.year}-${c.month}`
      const g = groups.get(k)
      if (g) g.push(c)
      else groups.set(k, [c])
    }
    return Promise.all([...groups.values()].map(fireCellGroup)).then(worstOutcome)
  }, [fireCellGroup])

  /** The absence-type keys of the data held — how a cell is classified when it is QUEUED. */
  const absenceTypeSet = useMemo(() => new Set((data?.absenceTypes ?? []).map((a) => a.type)), [data])

  const restoreTimersRef = useRef(new Set<ReturnType<typeof setTimeout>>())
  // Debounced cell save (grid inline edits + the panel's step-2 allocations)
  const writeCell = useCallback(
    (rowKey: string, date: string, hours: number | null, restore: boolean) => {
      const key = `${rowKey}:${date}`
      const seq = records.queue(key, restore)
      if (restore) restoreTimersRef.current.add(setTimeout(() => records.overdue(key, seq), RESTORE_UNANSWERED_MS))
      setLocalCells((prev) => {
        const next = new Map(prev)
        // 0 is an emptied cell, as null is: local state never holds a 0, so the 422 revert's
        // overlap guard (live vs. sent-as-absent) sees a refused removal for what it is.
        if (hours === null || hours === 0) {
          next.delete(`${rowKey}:${date}`)
        } else {
          next.set(`${rowKey}:${date}`, hours)
        }
        return next
      })

      // Track pending change — with its own envelope and classification, fixed NOW.
      const row: PendingCell = { rowKey, date, hours, year: Number(date.slice(0, 4)), month: Number(date.slice(5, 7)), isAbsence: absenceTypeSet.has(rowKey), restore, seq }
      const idx = pendingChangesRef.current.findIndex(
        (c) => c.rowKey === rowKey && c.date === date
      )
      if (idx >= 0) {
        pendingChangesRef.current[idx] = row
      } else {
        pendingChangesRef.current.push(row)
      }

      // Debounce save
      if (saveTimerRef.current) {
        clearTimeout(saveTimerRef.current)
      }
      saveTimerRef.current = setTimeout(() => {
        saveTimerRef.current = null
        const changes = [...pendingChangesRef.current]
        pendingChangesRef.current = []
        if (changes.length > 0) void fireCellSave(changes)
        startRoundWhenSaved()
      }, 1000)
    },
    [fireCellSave, absenceTypeSet, records, startRoundWhenSaved]
  )
  const handleCellChange = useCallback(
    (rowKey: string, date: string, hours: number | null) => {
      if (!editLocked) writeCell(rowKey, date, hours, false)
    },
    [writeCell, editLocked],
  )
  /** Saves the value from before a field was entered again. Not refused by the edit lock: it is how
      a field is left while the lock is being taken. */
  const handleCellRestore = useCallback(
    (rowKey: string, date: string, hours: number | null) => writeCell(rowKey, date, hours, true),
    [writeCell],
  )

  /** Leaves every field whose text cannot be saved, as a blur would. For what takes the field away
      without one: the page going (the browser's Back, another month) and a page lock. */
  const settleFields = useCallback(() => {
    for (const key of records.rejectedEntries()) {
      const back = records.leave(key, openDayRef.current !== null && key.endsWith(`:${openDayRef.current}`) ? 'panel' : 'grid', { value: localCellsRef.current.get(key) })
      if (back) handleCellRestore(key.slice(0, -11), key.slice(-10), back.value ?? null)
    }
  }, [records, handleCellRestore])
  const settleFieldsRef = useRef(settleFields)
  useEffect(() => { settleFieldsRef.current = settleFields })
  useEffect(() => subscribePageSaves(() => { if (isPageLocked()) settleFieldsRef.current() }), [])

  /** Flush any pending debounced CELL saves (used before approve and before
      preference writes — R16). B2: fires the pending debounce immediately AND
      awaits the in-flight POST; returns false when any involved save failed. */
  const flushCellSave = useCallback(async (): Promise<boolean> => {
    if (saveTimerRef.current) {
      clearTimeout(saveTimerRef.current)
      saveTimerRef.current = null
    }
    // Await every POST that already left (B2: sets, so no save is evicted) —
    // failures re-queue, so the retry below picks them up in the same flush. BOUNDED as a whole
    // (see flushWorkTimeSave): a POST that never answers is a failed flush, not a permanent wait.
    return flushBounded(cellSavesInFlightRef, async (answers, tracked, isAbandoned) => {
      let settledOk: boolean
      try {
        settledOk = (await answers()).every(isNotFailed)
      } catch {
        settledOk = false
      }
      if (isAbandoned()) return false
      const pending = [...pendingChangesRef.current]
      pendingChangesRef.current = []
      if (pending.length === 0) {
        startRoundWhenSaved()
        return settledOk
      }
      const before = new Set(cellSavesInFlightRef.current.keys())
      const fired = fireCellSave(pending)
      for (const [pr, env] of cellSavesInFlightRef.current) if (!before.has(pr)) tracked.set(pr, env)
      const firedOk = isNotFailed(await fired) // always awaited (never short-circuited): a hung retry stays bounded
      return settledOk && firedOk
    })
  }, [fireCellSave, flushBounded, startRoundWhenSaved])

  /** The coordinated flush behind "Log ud" (QUAL-302, PC-4/PC-5), registered in `lib/pageSaves`.
      At the call it captures every unsettled save of both kinds (`unsettledSavesRef`, which keeps a
      save a timeout stopped waiting for), fires the waiting ones at once, and adds the page's tracked
      actions ("Godkend måned", a row-preference change). It keeps every outcome until all have
      answered, under ONE SAVE_QUEUE_WAIT_MS deadline for the whole set. Outcome: failed if
      anything failed or is unanswered at the deadline, else refused if anything was refused, else
      saved; `kinds` names what did not settle as saved. At the deadline a hung save is named in
      the "uvist" notice and released from the single flushes (it stays in `unsettledSavesRef`); a hung
      approval gets its own page alert when no save is hung (a hung save keeps the page's one alert).
      A cell whose stored value is still unknown when all have answered also counts as failed. */
  const flushAllSaves = useCallback(async (): Promise<SaveReport> => {
    if (saveTimerRef.current) {
      clearTimeout(saveTimerRef.current)
      saveTimerRef.current = null
    }
    if (workTimeSaveTimerRef.current) {
      clearTimeout(workTimeSaveTimerRef.current)
      workTimeSaveTimerRef.current = null
    }
    const underWay = new Map(unsettledSavesRef.current)
    const tracked = new Map(underWay)
    const pending = [...pendingChangesRef.current]
    pendingChangesRef.current = []
    const dates = [...workTimeDirtyRef.current]
    workTimeDirtyRef.current = new Set()
    const entries: { kind: SaveKind; p: Promise<SaveOutcome> }[] = [...underWay.keys()].map((p) => ({ kind: 'save', p }))
    for (const [p, kind] of actionsRef.current) entries.push({ kind, p })
    if (pending.length > 0) entries.push({ kind: 'save', p: fireCellSave(pending) })
    if (dates.length > 0) entries.push({ kind: 'save', p: fireWorkTimeSave(dates) })
    startRoundWhenSaved()
    for (const [pr, env] of unsettledSavesRef.current) {
      if (!underWay.has(pr)) tracked.set(pr, env)
    }
    let timer: ReturnType<typeof setTimeout> | undefined
    const deadline = new Promise<null>((resolve) => { timer = setTimeout(() => resolve(null), SAVE_QUEUE_WAIT_MS) })
    const outcomes: (SaveOutcome | undefined)[] = []
    const allAnswered = Promise.all(entries.map((e, i) => e.p.then((o) => { outcomes[i] = o }, () => { outcomes[i] = 'failed' }))).then(() => true)
    const finished = await Promise.race([allAnswered, deadline])
    clearTimeout(timer)
    // No answer at the deadline counts as failed.
    const final = entries.map((e, i) => ({ kind: e.kind, outcome: outcomes[i] ?? ('failed' as SaveOutcome) }))
    // A cell that is not settled although every save has answered (its stored value is unknown).
    if (records.unsettledKeys().length > 0) final.push({ kind: 'save', outcome: 'failed' })
    const report: SaveReport = {
      outcome: worstOutcome(final.map((f) => f.outcome)),
      kinds: [...new Set(final.filter((f) => f.outcome !== 'saved').map((f) => f.kind))],
    }
    if (finished !== null) return report
    const hung: MonthEnv[] = []
    for (const [pr, env] of tracked) {
      if (!unsettledSavesRef.current.has(pr)) continue // it did answer
      if (!answeredRef.current.has(pr)) hung.push(env)
      // Stop waiting for it in the single flushes; it stays in `unsettledSavesRef` until it answers.
      cellSavesInFlightRef.current.delete(pr)
      workTimeSavesInFlightRef.current.delete(pr)
    }
    if (hung.length > 0) reportUnanswered(hung[0])
    // One alert slot: a hung save's alert stays; the approval's "uvist" alert only when no save is hung.
    if (hung.length === 0 && entries.some((e, i) => e.kind === 'approve' && outcomes[i] === undefined) && dataMonthRef.current) {
      reportActionError({ kind: 'approve', message: 'Serveren svarede ikke inden for 15 sekunder', year: dataMonthRef.current.year, month: dataMonthRef.current.month, uncertain: true })
    }
    return report
  }, [fireCellSave, fireWorkTimeSave, reportUnanswered, reportActionError, records, startRoundWhenSaved])

  // A loaded month with an earlier page's save still out: what it writes is entered in the records
  // as a write in flight (unknown: "?" in the sums, "Godkend måned" stopped), and the answer reads
  // it back. Declared after the hydration effect, which must have run for the same data.
  // An earlier page's save, of any month, starts a round like one of this page's when it is answered.
  // Declared order matters: the read-back above begins first, and the round waits for it.
  useLayoutEffect(() => {
    if (!data) return
    const env: MonthEnv = { year: data.year, month: data.month }
    const id = `${env.year}-${env.month}`
    const outlived = outlivedRef.current.get(id) ?? []
    outlivedRef.current.delete(id)
    for (const earlier of outlived) {
      const writes = [...earlier.cells, ...earlier.days.map((d) => `${CLOCK_TIMES}:${d}`)]
        .map((key) => ({ key, seq: records.adopt(key, earlier.save) }))
      const answered = () => {
        const toRead = writes
          .filter((w) => records.answer(w.key, w.seq, 'stored'))
          .map((w) => {
            const rowKey = w.key.slice(0, -11)
            return { rowKey, date: w.key.slice(-10), hours: null, isAbsence: data.absenceTypes.some((a) => a.type === rowKey) }
          })
        if (toRead.length > 0) void readBack(env, toRead, false)
      }
      void earlier.save.then(answered, answered)
    }
    for (const save of earlierSavesRef.current.splice(0)) {
      const settled = (outcome: SaveOutcome) => {
        if (outcome !== 'refused') figuresOwedRef.current = true
        startRoundWhenSaved()
      }
      void save.then(settled, () => settled('failed'))
    }
  }, [data, records, readBack, startRoundWhenSaved])

  // The page registers its coordinated flush for as long as it is mounted. Through a ref, so a
  // re-created callback never leaves a gap in the registration.
  const flushAllSavesRef = useRef(flushAllSaves)
  useEffect(() => {
    flushAllSavesRef.current = flushAllSaves
  })
  useEffect(() => registerPageSaves(() => flushAllSavesRef.current()), [])

  // On unmount (leaving the page) the pending debounced saves are SENT, not dropped — the
  // person typed them. `firePendingNow` also clears both timers. (It is defined below, so it
  // is reached through a ref that is kept current each render.)
  const firePendingNowRef = useRef<() => void>(() => {})
  useEffect(() => {
    const restoreTimers = restoreTimersRef.current
    return () => {
      firePendingNowRef.current()
      for (const timer of restoreTimers) clearTimeout(timer)
    }
  }, [])

  /** S147 / QUAL-241 fix-up 1 — fire every pending debounced save NOW, synchronously, from
      the refs as they are at this instant, each under the month on screen (its envelope and
      classification). Month navigation and unmount call it BEFORE the month changes: the
      debounce timers would otherwise fire after the next month hydrated, build the old day's
      payload from refs that no longer hold it — hydration clears the removed set, so such a day
      would be read as nothing, never as the stored times. (Unlike the flushes this does not first
      await the in-flight POSTs: the awaits are what let the month change slip in before the
      read.) */
  const firePendingNow = useCallback(() => {
    settleFieldsRef.current()
    if (saveTimerRef.current) {
      clearTimeout(saveTimerRef.current)
      saveTimerRef.current = null
    }
    const changes = [...pendingChangesRef.current]
    pendingChangesRef.current = []
    if (changes.length > 0) void fireCellSave(changes)
    if (workTimeSaveTimerRef.current) {
      clearTimeout(workTimeSaveTimerRef.current)
      workTimeSaveTimerRef.current = null
    }
    const dates = [...workTimeDirtyRef.current]
    workTimeDirtyRef.current = new Set()
    if (dates.length > 0) void fireWorkTimeSave(dates)
    startRoundWhenSaved()
  }, [fireCellSave, fireWorkTimeSave, startRoundWhenSaved])

  /** For a button that reads the month again: what is typed and waiting is sent first, so that the
      read, which is ordered after it, does not replace it. */
  const sendThenRead = useCallback(() => {
    firePendingNow()
    return refetch(true)
  }, [firePendingNow, refetch])

  /** "Prøv igen" for the figures: a round is owed, and starts like any other once what waits is
      sent and answered. */
  const retryFigures = () => {
    figuresOwedRef.current = true
    firePendingNow()
  }

  useEffect(() => {
    firePendingNowRef.current = firePendingNow
  })

  // Month navigation. The next year/month are computed OUTSIDE any state updater (an updater
  // that calls another setter is impure and double-invokes under StrictMode).
  const goToPrevMonth = useCallback(() => {
    firePendingNow()
    if (month === 1) {
      setYear(year - 1)
      setMonth(12)
    } else {
      setMonth(month - 1)
    }
  }, [firePendingNow, month, year])

  const goToNextMonth = useCallback(() => {
    firePendingNow()
    if (month === 12) {
      setYear(year + 1)
      setMonth(1)
    } else {
      setMonth(month + 1)
    }
  }, [firePendingNow, month, year])

  // ── Day panel (7203) — page-controlled (R16): the page owns the open day's
  // period rows (raw text) and translates VALID rows into the existing debounced
  // workTime save path; allocations ride the existing cell-save path. ──
  const [openDayDate, setOpenDayDate] = useState<string | null>(null)
  const [panelPeriods, setPanelPeriods] = useState<DayPanelPeriod[]>([])
  useLayoutEffect(() => { panelPeriodsRef.current = panelPeriods }, [panelPeriods])
  const panelIdRef = useRef(0)
  /** The rows of a day as stored or in flight. Ids are kept by position (`prev`). */
  const seedPeriods = useCallback((intervals: readonly WorkInterval[], prev: DayPanelPeriod[] = []) => {
    sentRowsRef.current = new Map()
    return intervals.map((iv, i): DayPanelPeriod => {
      const id = prev[i]?.id ?? `srv-${++panelIdRef.current}`
      const invalid = iv.invalid === true
      const start = toHHmm(iv.start)
      const end = toHHmm(iv.end)
      if (!invalid && start !== null && end !== null) sentRowsRef.current.set(id, { start, end })
      return { id, from: iv.start, to: iv.end, stored: { from: iv.start, to: iv.end, invalid } }
    })
  }, [])
  // AC-5: what was typed and could not be saved, said when the panel closes or the month is sent.
  const unsavedPeriodRef = useRef(false)
  const [unsavedDay, setUnsavedDay] = useState<string | null>(null)
  // A work-time save the server refused reverts the day to server truth; the open panel's rows
  // are separate state, so they are re-seeded from the restored intervals too. The open day is read
  // from a ref (never a stale closure), and rows keep their ids by position so keyboard focus
  // stays in the drawer. Accepted losses on a refusal: a half-typed extra row and half-typed text
  // in the same row are replaced by the restored times (a few characters next to the message).
  useLayoutEffect(() => {
    openDayRef.current = openDayDate
    halfTypedDaysRef.current = new Set() // a closed or switched panel holds no half-typed day
  }, [openDayDate])
  useEffect(() => {
    reseedPanelRef.current = (dates, exceptSeq) => {
      const open = openDayRef.current
      if (open === null || !dates.includes(open)) return
      const truth = restoreTarget(open, exceptSeq) ?? []
      const rows = seedPeriods(truth, panelPeriodsRef.current)
      unsavedPeriodRef.current = false
      setPanelPeriods(rows)
    }
  }, [restoreTarget, seedPeriods])

  const handleOpenDay = useCallback((date: string) => {
    // S147 / QUAL-241 — seed from the committed STATE (which the render-time hydration
    // above guarantees is the current data's), not from `workIntervalsRef`, which is only
    // mirrored by an effect after commit.
    const intervals = localWorkIntervals.get(date) ?? []
    setPanelPeriods(seedPeriods(intervals))
    unsavedPeriodRef.current = false
    setUnsavedDay(null)
    setOpenDayDate(date)
  }, [localWorkIntervals, seedPeriods])

  const closePanel = useCallback(() => {
    if (unsavedPeriodRef.current) setUnsavedDay(openDayRef.current)
    unsavedPeriodRef.current = false
    setOpenDayDate(null)
  }, [])

  // Month nav drops any open day (the date belongs to the previous view); a
  // month that locks (approve) closes the panel — R5: the panel is unreachable
  // on locked months (the grid renders no triggers either).
  useEffect(() => { setOpenDayDate(null) }, [year, month])
  useEffect(() => { if (panelBlocked) setOpenDayDate(null) }, [panelBlocked])

  const handlePanelPeriodsChange = useCallback(
    (date: string, periods: DayPanelPeriod[]) => {
      if (editLocked) return
      setPanelPeriods(periods)
      panelPeriodsRef.current = periods
      // The work-time save replaces the whole day (latest wins), so every change sends the full
      // set `planDay` answers, through the debounced workTime path (R16). An empty set with no
      // text left is an explicit removal (the server refuses an empty posted day).
      const { intervals, halfTyped } = planDay(periods, sentRowsRef.current)
      const changed = periods.some((p) => !isBlankPeriod(p) && isChangedPeriod(p))
      unsavedPeriodRef.current = (intervals === null && changed) ||
        periods.some((p) => !isBlankPeriod(p) && isChangedPeriod(p) && periodHours(p) === null)
      // Nothing to send, or nothing new beyond the kept values: a change still UNSENT is withdrawn
      // (the day goes back to the newest save outstanding, else server truth, and is no longer
      // dirty). A change already sent is left alone — its answer decides.
      if (intervals === null || (halfTyped && sameIntervals(intervals, restoreTarget(date) ?? []))) {
        halfTypedDaysRef.current.add(date)
        if (workTimeDirtyRef.current.delete(date)) {
          workTimeRemovedRef.current.delete(date)
          void withdrawClockWrites([date]) // typing waits for nothing
          restoreWorkTimeDays([date])
          startRoundWhenSaved()
        }
        return
      }
      halfTypedDaysRef.current.delete(date)
      handleWorkIntervalsChange(date, intervals)
    },
    [handleWorkIntervalsChange, restoreWorkTimeDays, restoreTarget, editLocked, withdrawClockWrites, startRoundWhenSaved],
  )

  const handlePanelAllocationChange = useCallback(
    (date: string, projectKey: string, hours: number | null) => handleCellChange(projectKey, date, hours),
    [handleCellChange],
  )
  const handlePanelAllocationRestore = useCallback(
    (date: string, projectKey: string, hours: number | null) => handleCellRestore(projectKey, date, hours),
    [handleCellRestore],
  )

  // ── Manager modal (7204) — per-action persistence with the R16 sequence ──
  const [managerOpen, setManagerOpen] = useState(false)
  const [rowPrefsError, setRowPrefsError] = useState<SkemaRowPreferencesInvalidPayload | null>(null)
  const [prefsSaveError, setPrefsSaveError] = useState<string | null>(null)
  // Optimistic overlay: the modal/grid update LIVE per action (R11); server
  // truth (the refetched month) replaces the overlay when it lands.
  const [optimisticPrefs, setOptimisticPrefs] = useState<SkemaRowPreferences | null>(null)
  useEffect(() => { setOptimisticPrefs(null) }, [data])

  const effectivePrefs = useMemo<SkemaRowPreferences>(() => {
    if (optimisticPrefs) return optimisticPrefs
    if (data?.rowPreferences) return data.rowPreferences
    // Pre-7201 fallback shape: every served row in served order — renders
    // identically to the grid's own no-preferences fallback (R12).
    return {
      configured: false,
      projects: (data?.projects ?? []).map((p, i) => ({
        projectId: p.projectId,
        projectCode: p.projectCode,
        projectName: p.projectName,
        sortOrder: i,
      })),
      absenceTypes: (data?.absenceTypes ?? []).map((a, i) => ({
        type: a.type,
        label: a.label,
        // S120 — the spec row-preference row REQUIRES the flag; thread the
        // served value through (rendering-only — the wire body drops it).
        fullDayOnly: a.fullDayOnly,
        sortOrder: i,
      })),
    }
  }, [optimisticPrefs, data])

  const catalogs = useMemo<SkemaCatalogs>(
    () =>
      data?.catalogs ?? {
        projects: data?.projects ?? [],
        absenceTypes: data?.absenceTypes ?? [],
      },
    [data],
  )

  const runPrefsSequence = useCallback(
    async (next: SkemaRowPreferences) => {
      setRowPrefsError(null)
      setPrefsSaveError(null)
      setOptimisticPrefs(next) // live grid/modal update (R11)
      // R16 sequence (failure- and in-flight-safe — S72 Step-7a B2):
      // (1) FLUSH pending debounced saves — cells AND workTime — firing any
      //     pending debounce immediately and awaiting in-flight POSTs; ABORT
      //     before the PUT when a flush save failed (no silent loss, and no
      //     refetch to clobber the unsaved local edits);
      // (2) ONE PUT; (3) refetch the month (the grid updates from server truth).
      // The whole sequence runs under the busy lock (edits locked until the refetched
      // month has hydrated).
      const failedBefore = failedSavesRef.current
      const cellsFlushed = await flushCellSave()
      const workTimeFlushed = await flushWorkTimeSave()
      if (!cellsFlushed || !workTimeFlushed) {
        setOptimisticPrefs(null) // revert — nothing was persisted
        // With no save failed, waiting or out, only a read is out.
        const onlyReads = failedSavesRef.current === failedBefore
          && !records.unsettledKeys().some((key) => records.writing(key))
        setPrefsSaveError(`Kunne ikke gemme rækkeindstillingerne: ${onlyReads
          ? 'det vides endnu ikke, hvad der er gemt, så rækkerne blev ikke ændret. Prøv igen.'
          : 'ventende registreringer kunne ikke gemmes, så rækkerne blev ikke ændret. Prøv igen.'}`)
        return 'failed' as SaveOutcome
      }
      if (!holds()) return 'failed' as SaveOutcome
      const result = await putSkemaRowPreferences(
        employeeId,
        toRowPreferencesPutBody(next.projects, next.absenceTypes),
      )
      if (!result.ok) {
        setOptimisticPrefs(null) // revert — the server rejected the replacement
        if (result.invalid) {
          setRowPrefsError(result.invalid) // 422 offender list → the modal's Alert
          return 'refused' as SaveOutcome
        }
        setPrefsSaveError(prefsRefusal(result.status))
        return 'failed' as SaveOutcome
      }
      await refetch(true)
      return 'saved' as SaveOutcome
    },
    [employeeId, flushCellSave, flushWorkTimeSave, refetch, holds, records],
  )

  // Preference sequences run ONE AT A TIME (flush → PUT → refetch), in click order, so the final
  // server row set is the last action's and never depends on which PUT arrived last. The
  // optimistic overlay is set at once (the modal updates live); the whole thing runs under the
  // busy lock, which is a counter.
  const prefsTailRef = useRef<Promise<unknown>>(Promise.resolve())
  const persistRowPreferences = useCallback(
    (next: SkemaRowPreferences) => {
      // A row-preference change runs both flushes and a PUT, so it leads to a save: refused while
      // "Log ud" (or any other holder) holds the page (QUAL-302).
      if (isPageLocked()) return Promise.resolve()
      return trackAction('preferences', () => withBusy(async (): Promise<SaveOutcome> => {
        setOptimisticPrefs(next)
        const turn = prefsTailRef.current
        let finish!: () => void
        prefsTailRef.current = new Promise<void>((r) => { finish = r })
        try {
          await turn
          return await runPrefsSequence(next)
        } finally {
          finish()
        }
      }))
    },
    [withBusy, runPrefsSequence, trackAction],
  )

  const handleProjectsChange = useCallback(
    (next: SkemaRowPreferenceProject[]) => {
      void persistRowPreferences({ ...effectivePrefs, configured: true, projects: next })
    },
    [effectivePrefs, persistRowPreferences],
  )

  const handleAbsenceTypesChange = useCallback(
    (next: SkemaRowPreferenceAbsenceType[]) => {
      void persistRowPreferences({ ...effectivePrefs, configured: true, absenceTypes: next })
    },
    [effectivePrefs, persistRowPreferences],
  )

  const openManager = useCallback(() => setManagerOpen(true), [])
  const closeManager = useCallback(() => {
    setManagerOpen(false)
    setRowPrefsError(null)
  }, [])

  // ── Balance strip inputs (R10 HYBRID) — the B1 union basis keys (R3:
  // visibility-independent, including deactivated keys with historical hours) ──
  const projectKeys = rowBasis.projectKeys
  const absenceKeys = rowBasis.absenceKeys

  // The blank weekdays a sent month was accepted with, as served (the page never works them out).
  const acceptedBlankDays = useMemo(() => new Set(data?.approval?.blankWeekdays), [data])

  // R2: the Flex card's "Denne måned" computes over the SAME local month state
  // the grid renders (cells + intervals + served norms) — never from
  // /summary, never refetched.
  const monthFlexDelta = useMemo<number | null>(() => {
    if (!data) return null
    return computeMonthFlexDelta({
      year,
      month,
      cellValues: localCells,
      projectKeys,
      absenceKeys,
      workIntervals: localWorkIntervals,
      dailyNorm,
      days: servedDays,
      blankDays: acceptedBlankDays,
    })
  }, [data, year, month, localCells, projectKeys, absenceKeys, localWorkIntervals, dailyNorm, servedDays, acceptedBlankDays])

  // What cannot be trusted as shown, from the records.
  const unknownCells = useMemo(
    () => new Set(records.unknownKeys()),
    [records, recordsVersion],
  )
  const unconfirmedCells = useMemo(
    () => new Set(records.unconfirmedKeys()),
    [records, recordsVersion],
  )
  const monthUnknown = [...unknownCells].some((key) => key.slice(-10).startsWith(`${year}-${String(month).padStart(2, '0')}-`))

  // DV-9 — the saved absence rows whose credited hours differ from their stored hours, listed only
  // while the day on screen equals the served day (an unsaved edit hides the served credited figure).
  const creditedMarks = useMemo(
    () =>
      creditedRowMarks(
        data?.absences ?? [],
        { cells: cellsFromData, workIntervals: workIntervalsFromData },
        { cells: localCells, workIntervals: localWorkIntervals },
      ),
    [data, cellsFromData, workIntervalsFromData, localCells, localWorkIntervals],
  )

  // Project codes with hours in the month that are not offered any more.
  const retiredKeys = useMemo(() => {
    const offered = new Set(catalogs.projects.map((p) => p.projectCode))
    const prefix = `${year}-${String(month).padStart(2, '0')}-`
    const held = [...localCells.keys(), ...unknownCells]
    return new Set(
      [...rowBasis.projectKeys].filter((code) =>
        code !== '' && !offered.has(code) && held.some((key) => key.startsWith(`${code}:${prefix}`))),
    )
  }, [catalogs, rowBasis, localCells, unknownCells, year, month])

  const monthAbsenceUsage = useMemo(() => {
    const newer = roundAbsences && data && roundAbsences.year === data.year && roundAbsences.month === data.month
    return deriveMonthAbsenceUsage(newer ? roundAbsences.absences : data?.absences)
  }, [data, roundAbsences])

  // S72 Step-7a W2 — the §J analysis must see locally-edited NEIGHBOR days:
  // the panel receives the LOCALLY-OVERLAID month workTime (the SAME merged
  // view the save path reads — local interval edits over the served
  // rows, built through the hook's payload builder), never raw data.workTime.
  // Editing day N's periods and opening day N+1 must reflect N's LOCAL state.
  const localMonthWorkTime = useMemo<WorkTimeDay[]>(() => {
    const readable = new Map([...localWorkIntervals].map(([d, ivs]) => [d, readableIntervals(ivs)]))
    return buildWorkTimePayload(readable.keys(), readable)
  }, [localWorkIntervals])

  // ── Day panel derived props ──
  const panelProjectRows = useMemo<DayPanelProjectRow[]>(
    () =>
      [...effectivePrefs.projects]
        .sort((a, b) => a.sortOrder - b.sortOrder)
        .map((p) => ({ key: p.projectCode, label: p.projectName })),
    [effectivePrefs],
  )

  // The recorded 7203 pin: `allocations` spans ALL SERVED projects — not just
  // the visible rows — so the panel's Resterende agrees with the grid's ✓/amber.
  // S72 Step-7a B1: "all served" = the union basis keys (`catalogs` ∪ entry
  // keys), NOT the legacy `projects` field (the visible selection since 7201).
  const panelAllocations = useMemo<ReadonlyMap<string, number>>(() => {
    const map = new Map<string, number>()
    if (!openDayDate) return map
    for (const key of rowBasis.projectKeys) {
      const v = localCells.get(`${key}:${openDayDate}`)
      if (v != null && v !== 0) map.set(key, v)
    }
    return map
  }, [openDayDate, rowBasis, localCells])

  const panelUnknownKeys = useMemo(
    () => new Set([...unknownCells].filter((key) => key.slice(-10) === openDayDate).map((key) => key.slice(0, -11))),
    [unknownCells, openDayDate],
  )
  /** "Drift 10. marts": a cell as the person knows it. */
  const cellName = useCallback(
    (key: string) => {
      const rowKey = key.slice(0, -11)
      const label = rowKey === CLOCK_TIMES ? 'Arbejdstid' : rows.find((r) => r.key === rowKey)?.label ?? rowKey
      return `${label} ${formatShortDate(key.slice(-10))}`
    },
    [rows],
  )
  const notices = new Map(records.notices())
  // The whole sentence that says why the month was not sent.
  const [approvalBlocked, setApprovalBlocked] = useState<string | null>(null)

  const [approving, setApproving] = useState(false)
  // The dialog for blank days: it stays open, with both buttons off, while "Send alligevel" runs.
  const [sendingAnyway, setSendingAnyway] = useState(false)
  // It belongs to one month: it opens only there, and once another is chosen it is forgotten.
  const blankDaysShown = !!blankDays && blankDays.year === year && blankDays.month === month
  const dialogDays = blankDaysShown ? blankDays : null
  useEffect(() => {
    if (blankDays && !blankDaysShown) clearBlankDays()
  }, [blankDays, blankDaysShown, clearBlankDays])
  // Where the focus goes when the dialog closes: the send button, or, once the month is sent and
  // that button is gone, the month's status.
  const returnFocusRef = useRef<HTMLElement | null>(null)
  const statusRef = useRef<HTMLSpanElement>(null)
  const [sentCount, setSentCount] = useState(0)
  useEffect(() => {
    const status = statusRef.current
    if (!sentCount || !status) return
    returnFocusRef.current = status
    // Without a dialog the focus fell to the page when the button went; elsewhere it is left alone.
    if (document.activeElement === document.body) status.focus()
  }, [sentCount])

  // A month has been loaded: a cell of it that is still unknown is settled only by a read of its own.
  useEffect(() => {
    if (!data) return
    const shown = `${data.year}-${String(data.month).padStart(2, '0')}-`
    const cells = records.unknownKeys()
      .filter((key) => key.slice(-10).startsWith(shown) && !records.writing(key))
      .map((key) => ({ rowKey: key.slice(0, -11), date: key.slice(-10), hours: null, isAbsence: absenceTypeSet.has(key.slice(0, -11)) }))
    if (cells.length > 0) void readBack({ year: data.year, month: data.month }, cells, false)
  }, [data, records, readBack, absenceTypeSet])

  const handleApprove = useCallback(
    (acknowledgedBlankDays?: string[]) => {
      // A new "Godkend måned" cannot start while "Log ud" (any holder) holds the page (QUAL-302).
      if (isPageLocked()) return Promise.resolve('saved' as SaveOutcome)
      return trackAction('approve', () => withBusy(async (): Promise<SaveOutcome> => {
        if (monthMismatch) return 'saved' // S147: never approve the previous month under the new month's title
        clearApprovalValidationError()
        setApprovalBlocked(null)
        pressedLinesRef.current = seen.mark()
        // Hours that are not settled are never sent for approval. `flushed` is false once a save or
        // the wait for it has failed.
        let flushed = true
        const leftBeforeSent = () => {
          const name = formatMonthLabel(year, month).toLowerCase()
          return `du skiftede måned, før ${name} blev sendt. Gå tilbage til ${name}, og tryk »Godkend måned« igen.`
        }
        const block = (reason: string): SaveOutcome => {
          setApprovalBlocked(NOT_SENT + reason)
          return flushed ? 'refused' : 'failed'
        }
        if (openDayRef.current !== null && unsavedPeriodRef.current) {
          setUnsavedDay(openDayRef.current)
          return 'refused'
        }
        const shownMonth = `${year}-${String(month).padStart(2, '0')}-`
        const ofMonth = (key: string) => key.slice(-10).startsWith(shownMonth)
        if (records.unreadableKeys((key) => localCellsRef.current.get(key)).some(ofMonth))
          return block('ret de timer, der er markeret, fordi de ikke kan læses.')

        // What the person sees now is what is sent, or nothing is.
        const shownValues = () => ({
          cells: new Map([...localCellsRef.current].filter(([key]) => ofMonth(key))),
          days: new Map([...workIntervalsRef.current].filter(([date]) => date.startsWith(shownMonth))),
        })
        const pressed = shownValues()

        // Flush any pending debounced saves (cells, then work-time) before approving
        flushed = (await flushCellSave()) && (await flushWorkTimeSave())
        // Whether what is held can still be judged: asked after each wait. It needs the month's values
        // still held, on a page that was left too; which month is chosen only matters while there is a
        // page to choose on.
        const cannotSend = (): string | null => {
          const dataMonth = dataMonthRef.current
          const chosenOther = mountedRef.current && chosenMonthRef.current !== shownMonth
          if (chosenOther || dataMonth?.year !== year || dataMonth.month !== month) {
            const name = formatMonthLabel(year, month).toLowerCase()
            return chosenOther
              ? leftBeforeSent()
              : `${name} var ikke læst færdig. Tryk »Godkend måned« igen.`
          }
          const unsettled = records.unsettledKeys().filter(ofMonth)
          return unsettled.length > 0
            ? `det vides endnu ikke, hvad der er gemt i: ${unsettled.map(cellName).join(', ')}. ${RELOAD_HINT}`
            : null
        }
        const stopped = cannotSend()
        if (stopped) return block(stopped)
        if (!flushed) return 'failed'
        const now = shownValues()
        const changed = [
          ...[...new Set([...pressed.cells.keys(), ...now.cells.keys()])]
            .filter((key) => pressed.cells.get(key) !== now.cells.get(key)),
          ...[...new Set([...pressed.days.keys(), ...now.days.keys()])]
            .filter((date) => !workTimeDayEquals(pressed.days.get(date) ?? [], now.days.get(date) ?? []))
            .map((date) => `${CLOCK_TIMES}:${date}`),
        ]
        // A value a save changed or refused is told in one stop with whatever the read below finds.
        const changedNames = changed.map(cellName)
        const valueChanged = changedNames.length > 0
          ? `en værdi blev ændret, efter du trykkede, i: ${changedNames.join(', ')}.`
          : null
        if (!holds()) return 'failed'

        // The month is read again (K3). The wait is not cancelled with the page: a person who has
        // left it still sends.
        // A read without a token counts as failed: a send would go unchecked.
        const readAgain = () => {
          records.loadBegins()
          return withinDeadline(readMonth(year, month), null).then((read) => (read?.monthToken ? read : null))
        }
        // Everything in which the month read differs from what the person has been shown.
        const differences = (read: SkemaMonthData, shown: ReturnType<typeof shownValues>, known: MonthSeen) => {
          const found = screenDifferences(read, shown, sameIntervals)
          // Changed vacation days are told by their lines; a value back at the first one named loses
          // its line when the read is taken in, so its cell is named.
          const days = known.daysChanges(read)
          const unlined = days.filter(([key, , now]) => !seen.hasLine(key, now)).map(([key]) => key)
          const readRows = deriveSkemaRowBasis(read).rows
          const nameOf = (key: string) => {
            const rowKey = key.slice(0, -11)
            const label = (rows.find((r) => r.key === rowKey) ?? readRows.find((r) => r.key === rowKey))?.label ?? rowKey
            return `${label} ${formatShortDate(key.slice(-10))}`
          }
          return {
            places: [
              ...found.doubled.map((key) => `Der er gemt mere end én registrering i ${nameOf(key)}`),
              ...[...new Set([...found.cells, ...unlined])].map(nameOf),
              ...found.times.map((date) => `Arbejdstiden for ${dashDate(date)} er ændret`),
            ],
            status: known.statusChange(read),
            lines: days.length > unlined.length || seen.namedSince(pressedLinesRef.current, unlined)
              ? ['feriedage (se linjerne)']
              : [],
          }
        }
        type Found = ReturnType<typeof differences>
        const listed = (found: Found) => [...found.places, ...(found.status ? [found.status] : []), ...found.lines]
        // A sent or approved month has no button: its status is said alone, without the call to press,
        // and whatever else differs is named after it.
        const lockedText = (read: SkemaMonthData, found: Found, changedToo: string[]): string | null => {
          if (!found.status || !isPeriodLocked(read.approval?.status)) return null
          const also = [...new Set([...changedToo, ...found.places, ...found.lines])]
          return also.length > 0 ? `${found.status}. Det drejer sig om: ${also.join(', ')}.` : found.status
        }
        /** The one stop for a read: null when it differs in nothing and no value was changed. */
        const stopText = (read: SkemaMonthData, found: Found, changedToo: string[], changedSentence: string | null) => {
          const locked = lockedText(read, found, changedToo)
          if (locked) return locked
          const others = listed(found).filter((name) => !changedToo.includes(name))
          if (changedSentence)
            return `${NOT_SENT}${changedSentence}${others.length > 0 ? ` Desuden: ${others.join(', ')}.` : ''} ${LOOK_AND_PRESS}`
          return others.length > 0 ? `${NOT_SENT}${others.join(', ')}. ${LOOK_AND_PRESS}` : null
        }

        setApproving(true)
        try {
          const read = await readAgain()
          // Asked before anything of the read is taken in: the login may be another person's by now.
          if (!holds()) return 'failed'
          const moved = cannotSend()
          if (moved) return block(moved)
          if (!read) {
            setApprovalBlocked(`${NOT_SENT}${valueChanged ? `${valueChanged} Måneden` : 'måneden'} kunne ikke læses igen. Prøv igen.`)
            return 'failed'
          }
          const stop = stopText(read, differences(read, shownValues(), seen), changedNames, valueChanged)
          if (stop) {
            adoptMonth(read) // the screen and the last known month take the month just read
            setApprovalBlocked(stop)
            return 'refused'
          }
          // What was shown when the month was sent, for the reload after a blank-days refusal.
          const sentScreen = shownValues()
          const sentKnown = new MonthSeen()
          sentKnown.load(read)
          compareSentRef.current = (reload) => reload.year === year && reload.month === month
            ? stopText(reload, differences(reload, sentScreen, sentKnown), [], null)
            : null
          let answer: ApprovalAnswer
          if (read.approval?.periodId) {
            answer = await employeeApprove(read.approval.periodId, acknowledgedBlankDays, read.monthToken)
          } else {
            // S127 / TASK-12707 — the `orgId && agreementCode` guard is GONE with the
            // arguments it guarded. `/api/approval/send` resolves org, agreement code
            // and OK version server-side, so those two auth-context values are no
            // longer inputs — and the guard had become a silent dead end: a missing
            // agreementCode made "Godkend måned" do nothing at all, with no error.
            answer = await submitAndApprove(acknowledgedBlankDays, read.monthToken)
          }
          if (answer === 'ok') {
            seen.clearLines()
            setSentCount((n) => n + 1)
          }
          // The server found the month changed after the read: the load that follows is a stop.
          if (answer === 'monthChanged') {
            const after = await readAgain()
            if (!holds()) return 'failed'
            const left = cannotSend()
            if (left) return block(left)
            let said = CHANGED_SINCE_READ
            if (after) {
              const found = differences(after, shownValues(), seen)
              const names = listed(found)
              said = lockedText(after, found, [])
                ?? (names.length > 0 ? `${CHANGED_SINCE_READ} Det drejer sig om: ${names.join(', ')}.` : CHANGED_SINCE_READ)
              adoptMonth(after)
            } else if (mountedRef.current) void refetch(true)
            setApprovalBlocked(said)
          }
          // The reload after the refusal for blank days differs from what was sent: no dialog.
          if (answer === 'blankDaysNamed') setApprovalBlocked(reloadStopRef.current)
          // Refused for blank days after the month was left: no dialog opens, so the page says it.
          if (answer === 'blankDays' && mountedRef.current && chosenMonthRef.current !== shownMonth)
            setApprovalBlocked(NOT_SENT + leftBeforeSent())
          // Refused for blank days, and no dialog could be opened for them.
          if (answer === 'blankDaysUnshown' && mountedRef.current)
            setApprovalBlocked(NOT_SENT + (chosenMonthRef.current !== shownMonth ? leftBeforeSent()
              : `der er hverdage i ${formatMonthLabel(year, month).toLowerCase()}, hvor der ikke er registreret noget. Tryk »Godkend måned« igen for at se dem.`))
          return outcomeOf(answer)
        } finally {
          setApproving(false)
        }
      }))
    },
    [monthMismatch, employeeApprove, submitAndApprove, flushCellSave, flushWorkTimeSave, clearApprovalValidationError, withBusy, trackAction, holds, records, seen, readMonth, adoptMonth, refetch, rows, year, month, cellName],
  )

  /** "Send alligevel": the same guarded send as the first press, with the dates the dialog showed. */
  const handleSendAnyway = async (dates: string[]) => {
    const shown = dialogDays
    if (!shown) return
    setSendingAnyway(true)
    try {
      await handleApprove(dates)
    } finally {
      setSendingAnyway(false)
      // Whatever stopped or answered the send is told on the page, so the dialog closes; a new
      // refusal for blank days has replaced `shown` and stays.
      clearBlankDays(shown)
    }
  }

  if (loading && !data) {
    return (
      <div className={styles.loadingContainer}>
        <Spinner size="lg" />
        <p>Indlæser skema...</p>
      </div>
    )
  }

  // A month that kept changing while it was read says so in the server's words (QUAL-309). A month
  // already on screen stays: it holds the person's own typing.
  const monthChanging = monthChangingMessage(error)
  const loadFailed = (
    <Alert variant="error">
      {monthChanging ?? 'Kunne ikke indlæse skema. Prøv at genindlæse siden.'}
      {monthChanging && <Button variant="ghost" size="sm" onClick={() => void sendThenRead()}>Prøv igen</Button>}
    </Alert>
  )
  if (error && !data) return loadFailed
  // No answer in time and no month to show: said, with the button, never an empty page.
  if (readStale && !data) {
    return (
      <Alert variant="error">
        Kunne ikke indlæse skema.
        <Button variant="ghost" size="sm" onClick={() => void sendThenRead()}>Prøv igen</Button>
      </Alert>
    )
  }

  return (
    <div className={styles.page}>
      {/* S147 fix-up 1 — a failed month LOAD keeps the previous month's data on screen
          (locked by monthMismatch); say so instead of leaving a silently read-only grid.
          `error` means a failed load and nothing else (action failures are `actionError`). */}
      {error && data && loadFailed}
      {readStale && !monthMismatch && (
        <Alert variant="error">
          Måneden kunne ikke læses igen. Den på skærmen kan være gammel.
          <Button variant="ghost" size="sm" onClick={() => void sendThenRead()} {...trackFocus}>Læs måneden igen</Button>
        </Alert>
      )}
      {/* S147 fix-up 2 — a failed save / approve / send / reopen: its own dismissible alert,
          worded for the action, showing the server's message. Cleared by the next success of
          the same kind AND month (in the hook) or by the person. */}
      {actionError && (
        <Alert variant="error" onDismiss={clearActionError}>
          {formatActionError(actionError)}
        </Alert>
      )}
      {/* S147 TASK-14720 — save warnings kept out of the clearable slot: saves DROPPED and never resent
          (their month left the screen, or the data they were sent under was replaced, also in the same
          month), and warnings moved out by an "uvist" report or a reload; one persistent notice
          per month (days merged). Not the retryable slot above; cleared only by dismissal or by a
          later successful save of that month covering every listed day (in the hook). */}
      {droppedSaves.map((n) => (
        <Alert key={`${n.year}-${n.month}`} variant="error" onDismiss={() => dismissDroppedSave(n.year, n.month)}>
          {formatActionError({ ...n, kind: 'save' })}
        </Alert>
      ))}
      {/* S147 fix-up 3 — the load came back with the wrong month even after the one automatic
          retry: say so and let the person retry (never a silent lock). */}
      {loadMismatch && !loading && !error && (
        <Alert variant="error">
          Kunne ikke indlæse den valgte måned.{' '}
          <Button variant="ghost" size="sm" onClick={() => void sendThenRead()}>
            Prøv igen
          </Button>
        </Alert>
      )}
      {/* AC-5: a work period that could not be saved, said once the panel is closed */}
      {unsavedDay && (
        <Alert variant="error" onDismiss={() => setUnsavedDay(null)}>
          Din ændring blev ikke gemt: en arbejdsperiode {formatDanishDate(unsavedDay)} er ikke skrevet færdig eller kan ikke læses.
        </Alert>
      )}
      {loginLost && (
        <Alert variant="error">
          Ikke sendt: du er ikke længere logget ind. Genindlæs siden, og log ind igen.
        </Alert>
      )}
      {approvalBlocked && (
        <Alert variant="error" onDismiss={() => setApprovalBlocked(null)}>
          {approvalBlocked}
        </Alert>
      )}
      {/* Vacation days changed since they were last seen: each line stays until the month is sent,
          another month is chosen, or it is closed. */}
      <div aria-live="polite" className={styles.dayLines}>
        {seen.lines()
          .filter((line) => line.date.startsWith(`${year}-${String(month).padStart(2, '0')}-`))
          .map((line) => (
            <Alert key={line.key} variant="warning" announce={false} onDismiss={() => seen.dismiss(line.key)}>
              {daysLineText(line, rows.find((r) => r.key === line.type)?.label ?? line.type)}
            </Alert>
          ))}
      </div>
      {/* Hours cells in doubt (QUAL-312): these stay until the cell is settled or dismissed */}
      {[...new Set([...unknownCells, ...notices.keys()])]
        .filter((key) => key.slice(-10).startsWith(`${year}-${String(month).padStart(2, '0')}-`))
        .map((key) => {
          const rowKey = key.slice(0, -11)
          const date = key.slice(-10)
          const name = cellName(key)
          return unknownCells.has(key) ? (
            <Alert key={key} variant="error">
              {name}: {!unconfirmedCells.has(key) ? 'Den gemte værdi kendes ikke.' : rowKey === CLOCK_TIMES ? 'Din arbejdstid er måske ikke gemt.' : 'Dine timer er måske ikke gemt.'}{' '}
              {records.sending(key) ? (
                `En ændring er stadig på vej. ${RELOAD_HINT}`
              ) : (<>
                {unconfirmedCells.has(key) && `${rowKey === CLOCK_TIMES ? 'Den' : 'De'} sendes igen, når du trykker »Læs igen«, »Godkend måned« eller retter ${rowKey === CLOCK_TIMES ? 'arbejdstiden' : 'timer i et felt'}. `}
                <Button
                  variant="ghost"
                  size="sm"
                  // A save that waits to be sent again is sent first; its answer reads the month.
                  onClick={() => void (records.writing(key)
                    ? (rowKey === CLOCK_TIMES ? flushWorkTimeSave() : flushCellSave())
                    : readBack({ year, month }, [{ rowKey, date, hours: null, isAbsence: absenceTypeSet.has(rowKey) }], false))}
                >
                  Læs igen
                </Button>
              </>)}
            </Alert>
          ) : (
            <Alert key={key} variant="error" onDismiss={() => records.dismissNotice(key)}>
              {name}: {notices.get(key) === 'restore'
                ? 'Den tidligere værdi kunne ikke gemmes igen.'
                : `Der er gemt en anden værdi, end ${rowKey === CLOCK_TIMES ? 'dagen' : 'feltet'} viste.`} {rowKey === CLOCK_TIMES ? 'Dagen' : 'Feltet'} viser det, der er gemt.
            </Alert>
          )
        })}
      {/* Header row: month nav (ghost buttons) left, Administrer projekter right */}
      <div className={styles.header}>
        <div className={styles.monthNav}>
          <Button variant="ghost" size="sm" onClick={goToPrevMonth}>
            &larr; Forrige
          </Button>
          <h2 ref={monthTitleRef} tabIndex={-1} className={styles.monthTitle}>{formatMonthLabel(year, month)}</h2>
          {/* A live region that is ALWAYS mounted (one inserted with its text already in it is
              often not announced); its text is set only while a month loads or a save sequence
              runs. It sits outside the aria-busy wrapper below, which assistive tech may mute. */}
          <span role="status" className={styles.monthLoading}>
            {loadPending ? 'Indlæser…' : busy ? 'Gemmer…' : ''}
          </span>
          {/* The removal announcement: its own always-mounted polite region, because the one above
              speaks "Gemmer…" while a save runs and would overwrite it. */}
          <span aria-live="polite" aria-atomic="true" data-testid="removal-announcement" className={styles.srOnly}>
            {removalAnnouncements === 0 ? '' : `Registreringen er fjernet${removalAnnouncements % 2 === 0 ? ' ' : ''}`}
          </span>
          <Button variant="ghost" size="sm" onClick={goToNextMonth}>
            Næste &rarr;
          </Button>
        </div>
        <Button variant="secondary" size="sm" onClick={openManager}>
          Administrer projekter
        </Button>
      </div>

      {figuresOld && (
        <Alert variant="error">
          Saldo, fravær og advarsler kunne ikke opdateres. Tallene kan være gamle.
          <Button variant="ghost" size="sm" onClick={retryFigures} {...trackFocus}>Prøv igen</Button>
        </Alert>
      )}

      {/* The 4-card balance strip (R10 HYBRID: /summary headlines + month-GET-derived values) */}
      {balanceChanging && (
        <Alert variant="error">
          Saldi kunne ikke hentes. {balanceChanging}
          <Button variant="ghost" size="sm" onClick={() => void refetchBalance()}>Prøv igen</Button>
        </Alert>
      )}
      <BalanceSummary
        data={balanceData}
        loading={balanceLoading}
        month={month}
        monthFlexDelta={monthUnknown ? null : monthFlexDelta}
        fullDayNormAtMonthEnd={data?.fullDayNormAtMonthEnd ?? null}
        monthAbsenceUsage={monthAbsenceUsage}
      />

      {/* Alerts row — ComplianceWarnings KEPT (R9: the server-derived EU-WTD signal) */}
      <ComplianceWarnings result={complianceResult} loading={complianceLoading} />
      {complianceChanging && (
        <Alert variant="error">
          Advarslerne kunne ikke hentes. {complianceChanging}
          <Button variant="ghost" size="sm" onClick={() => void refetchCompliance()}>Prøv igen</Button>
        </Alert>
      )}

      {/* Quota error */}
      {quotaError && (
        <Alert variant="error" onDismiss={clearQuotaError}>
          {formatQuotaError(quotaError)}{formatSaveCells(quotaError)}
        </Alert>
      )}

      {/* S73 R4 — full-day-only / not-eligible save rejection (422). The cell
          reverted to server truth; this alert explains why. */}
      {absenceRuleError && (
        <Alert variant="error" onDismiss={clearAbsenceRuleError}>
          {formatAbsenceRuleError(absenceRuleError, (t) => data?.absenceTypes.find((a) => a.type === t)?.label ?? t)}
          {formatSaveCells(absenceRuleError)}
        </Alert>
      )}

      {/* S123 — daily-norm ABSENCE cap 422 (shape-discriminated, not the generic
          swallow). The cell reverted to server truth (all-422 revert path); this
          alert explains why the day's summed absence exceeded the norm, or why it broke
          the paid-absence day bound (ADR-043 D2). */}
      {absenceCapError && (
        <Alert variant="error" onDismiss={clearAbsenceCapError}>
          {formatAbsenceCapError(absenceCapError)}{formatSaveCells(absenceCapError)}
        </Alert>
      )}

      {/* Approval validation error (422 — coverage or allocation) */}
      {approvalValidationError && (
        <Alert variant="error" onDismiss={clearApprovalValidationError}>
          {(() => {
            const messages = formatApprovalValidationError(approvalValidationError)
            if (messages.length === 1) return messages[0]
            return (
              <ul className={styles.validationList}>
                {messages.map((m, i) => <li key={i}>{m}</li>)}
              </ul>
            )
          })()}
        </Alert>
      )}

      {/* Non-422 row-preference save failure (the 422 offender list renders
          inside the modal via saveError) */}
      {prefsSaveError && (
        <Alert variant="error" onDismiss={() => setPrefsSaveError(null)}>
          {prefsSaveError}
        </Alert>
      )}

      {/* Skema grid (self-bordered per the handoff — no Card wrapper). aria-busy covers the
          grid and the footer only, on a wrapper that generates a real box (display: contents is
          dropped from the accessibility tree by some browsers). */}
      <div aria-busy={loadPending || busy} className={styles.busyRegion}>
      <SkemaGrid
        year={year}
        month={month}
        rows={rows}
        cellValues={localCells}
        readOnly={isReadOnly}
        onCellChange={handleCellChange}
        onCellRestore={handleCellRestore}
        records={records}
        unknownCells={unknownCells}
        unconfirmedCells={unconfirmedCells}
        workIntervals={localWorkIntervals}
        dailyNorm={dailyNorm}
        consumptionBasis={consumptionBasis}
        servedDays={servedDays}
        creditedMarks={creditedMarks}
        blankDays={acceptedBlankDays}
        retiredKeys={retiredKeys}
        onRemoveHours={isPeriodReadOnly ? undefined : (rowKey, date) => handleCellChange(rowKey, date, null)}
        rowPreferences={effectivePrefs}
        onOpenDay={handleOpenDay}
        onOpenManager={openManager}
      />

      {/* Approval footer */}
      <div className={styles.footer}>
        <ApprovalFooter
          approval={data?.approval ?? null}
          onApprove={(button) => {
            returnFocusRef.current = button
            void handleApprove()
          }}
          statusRef={statusRef}
          sentUnread={unread !== null}
          unreadFailed={unread?.failed ?? false}
          onReadAgain={async () => {
            await sendThenRead()
            // The button goes with the message; the status takes the focus it held.
            setSentCount((n) => n + 1)
          }}
          onReopen={monthMismatch ? async () => {} : reopenPeriod}
          approving={approving}
          locked={editLocked}
        />
      </div>
      </div>

      {dialogDays && (
        <BlankDaysDialog
          refusal={dialogDays.refusal}
          audience="self"
          busy={sendingAnyway}
          onSendAnyway={(dates) => void handleSendAnyway(dates)}
          onClose={() => clearBlankDays()}
          returnFocusTo={returnFocusRef}
        />
      )}

      {/* Day panel drawer (R5: unreachable on locked months) */}
      {openDayDate !== null && !panelBlocked && (
        <SkemaDayPanel
          open
          date={openDayDate}
          periods={panelPeriods}
          projectRows={panelProjectRows}
          allocations={panelAllocations}
          dailyNorm={dailyNorm.get(openDayDate) ?? null}
          servedDay={servedDays.get(openDayDate)}
          acceptedBlank={acceptedBlankDays.has(openDayDate)}
          dayCells={dayCellsOf(localCells, absenceKeys, projectKeys, openDayDate)}
          monthWorkTime={localMonthWorkTime}
          boundaryWorkTime={data?.boundaryWorkTime}
          minimumRest={data?.minimumRest}
          onPeriodsChange={handlePanelPeriodsChange}
          onAllocationChange={handlePanelAllocationChange}
          onAllocationRestore={handlePanelAllocationRestore}
          locked={editLocked}
          records={records}
          unknownKeys={panelUnknownKeys}
          unconfirmedKeys={new Set([...unconfirmedCells].filter((key) => key.slice(-10) === openDayDate).map((key) => key.slice(0, -11)))}
          onClose={closePanel}
          onOpenManager={openManager}
        />
      )}

      {/* Manager modal (R5: stays reachable on locked months — month-independent
          view preferences; R11: opens from the header button AND the panel link) */}
      <SkemaProjectManager
        open={managerOpen}
        rowPreferences={effectivePrefs}
        catalogs={catalogs}
        onProjectsChange={handleProjectsChange}
        onAbsenceTypesChange={handleAbsenceTypesChange}
        onClose={closeManager}
        saveError={rowPrefsError}
      />
    </div>
  )
}

interface ApprovalFooterProps {
  approval: {
    periodId: string
    version: number
    status: string
    employeeDeadline: string | null
    managerDeadline: string | null
    employeeApprovedAt: string | null
    rejectionReason: string | null
  } | null
  onApprove: (button: HTMLElement) => void
  /** The status of a sent month, which can take the focus. */
  statusRef: Ref<HTMLSpanElement>
  /** Sent, and not read since: `approval` is from before the send, so nothing of it is shown. */
  sentUnread: boolean
  unreadFailed: boolean
  onReadAgain: () => void
  onReopen: (periodId: string, version: number, reason?: string) => Promise<void>
  approving?: boolean
  /** S147 fix-up 1 — the held data is for another month than the one shown: approve, send
      and reopen are DISABLED (not enabled-but-ignored) until the right month is in. */
  locked?: boolean
}

function ApprovalFooter({ approval, statusRef, sentUnread, unreadFailed, onReadAgain, onApprove, onReopen, approving, locked = false }: ApprovalFooterProps) {
  const [reopening, setReopening] = useState(false)

  const handleReopen = useCallback(async () => {
    if (locked || !approval?.periodId || approval.version == null) return
    setReopening(true)
    try {
      await onReopen(approval.periodId, approval.version)
    } finally {
      setReopening(false)
    }
  }, [approval?.periodId, approval?.version, onReopen, locked])

  // Sent, and not read since: the status is known from the send's answer, nothing else is. The span
  // stands where the other status spans stand, so a focus on it outlives the change between them.
  if (sentUnread) {
    return (
      <div className={styles.footerContent}>
        <span ref={statusRef} tabIndex={-1} className={unreadFailed ? styles.footerText : styles.footerStatus}>
          {unreadFailed ? (
            'Måneden er sendt til godkendelse, men den kunne ikke læses igen.'
          ) : (<>
            <Badge variant="info">Indsendt</Badge>
            <span className={styles.footerText}>Afventer leder godkendelse</span>
          </>)}
        </span>
        {unreadFailed && <Button variant="secondary" onClick={onReadAgain}>Læs måneden igen</Button>}
      </div>
    )
  }

  // S127 / TASK-12707 — REJECTED keeps its own branch and must be tested FIRST:
  // it is unlocked (so it is sendable) but it also owes the employee the
  // rejection reason, which the generic branch below does not render.
  if (approval && approval.status === 'REJECTED') {
    return (
      <div className={styles.footerContent}>
        <Alert variant="error">
          Afvist: {approval.rejectionReason ?? 'Ingen begrundelse'}
        </Alert>
        <Button variant="primary" onClick={(e) => onApprove(e.currentTarget)} disabled={approving || locked}>
          {approving ? 'Godkender...' : 'Godkend måned'}
        </Button>
      </div>
    )
  }

  // S127 / TASK-12707 — the send affordance is the NEGATION of the lock set, not
  // an enumeration of `DRAFT || SUBMITTED`. That enumeration mirrored the old
  // two-step flow, where SUBMITTED was the intermediate state the FE itself
  // created; the backend never locked on it. Keying on `isPeriodLocked` binds
  // this to the same rule as the grid's `isReadOnly` and to the backend's own
  // set, so an editable month always has a way to be sent.
  if (!approval || !isPeriodLocked(approval.status)) {
    return (
      <div className={styles.footerContent}>
        {approval?.employeeDeadline && (
          <span className={styles.deadline}>
            Frist: {formatDeadline(approval.employeeDeadline)}
          </span>
        )}
        <Button variant="primary" onClick={(e) => onApprove(e.currentTarget)} disabled={approving || locked}>
          {approving ? 'Godkender...' : 'Godkend måned'}
        </Button>
      </div>
    )
  }

  if (approval.status === 'EMPLOYEE_APPROVED') {
    return (
      <div className={styles.footerContent}>
        <span ref={statusRef} tabIndex={-1} className={styles.footerStatus}>
          <Badge variant="info">Indsendt</Badge>
          <span className={styles.footerText}>Afventer leder godkendelse</span>
        </span>
        {approval.managerDeadline && (
          <span className={styles.deadline}>
            Lederfrist: {formatDeadline(approval.managerDeadline)}
          </span>
        )}
        <Button variant="secondary" onClick={handleReopen} disabled={reopening || locked || approval.version == null}>
          {reopening ? 'Genåbner...' : 'Genåbn'}
        </Button>
      </div>
    )
  }

  // No "Genåbn": Skema is one's own month, and nobody reopens their own approved month.
  if (approval.status === 'APPROVED') {
    return (
      <div className={styles.footerContent}>
        <span ref={statusRef} tabIndex={-1} className={styles.footerStatus}>
          <Badge variant="success">Godkendt</Badge>
        </span>
      </div>
    )
  }

  return null
}
