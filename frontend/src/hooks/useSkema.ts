import { useState, useEffect, useLayoutEffect, useCallback, useRef } from 'react'
import { apiClient, apiFetchWithEtag } from '../lib/api'
import { formatVersionAsIfMatch } from '../lib/etag'
import { MONTH_CHANGED } from '../lib/monthVersion'
import { withinDeadline } from '../lib/withinDeadline'
import { parseBlankDaysRefusal, type BlankDaysRefusal } from '../lib/blankDays'
import type { components } from '../lib/api-types'
import type { SkemaMonthData, SkemaRow, WorkTimeDay, WorkTimeInterval } from '../types'

/** One served day of the Skema month (`days[]`): the planned hours (null where no dated profile
    covers a working day), the closure flag, the paid customary day and its own hours (unclipped;
    0 when none counts; null when one counts but its hours cannot be computed, W2d-4), the flex
    membership (no HR record means on) and the daily flex credit cap (null when none is configured or
    no dated record covers the day). */
export type SkemaDayRow = components['schemas']['StatsTid.Backend.Api.Contracts.SkemaDayRow']

/** S147 / QUAL-241 fix-up 2 — a failed ACTION (save / approve-send / reopen), as opposed to a
    failed month LOAD (`error`). The page words each kind in Danish and shows it in its own
    dismissible alert; each kind clears on the next success of the same kind. */
export type SkemaActionErrorKind = 'save' | 'approve' | 'reopen'
/** How an approval request ended: sent, refused for blank weekdays (with the dialog, or without it
    because the read for it was retired or overtaken, or because that read named a change), refused
    because the month changed since it was read (409; the caller reads it again), refused with another
    validation answer (422), or failed. */
export type ApprovalAnswer = 'ok' | 'blankDays' | 'blankDaysUnshown' | 'blankDaysNamed' | 'monthChanged' | 'rejected' | 'failed'

/** One cell of a save, as the person knows it: `name` is the row and date, `value` what was sent. */
export interface SaveCell {
  key: string
  name: string
  value: string
  /** Set in a message: the save that carried the value may have been stored. */
  uncertain?: boolean
  /** Set in a message: what the message said of the failure this cell is from. */
  told?: object
}

export interface SkemaActionError {
  kind: SkemaActionErrorKind
  message: string
  /** The month the failed action belonged to (so the page can say which month it is about). */
  year: number
  month: number
  /** For a failed save: the days it carried (YYYY-MM-DD), which a later success must cover. */
  dates?: string[]
  /** For a failed save: the cells it carried, and the keys of those shown with the stored value
      again. */
  cells?: SaveCell[]
  restored?: string[]
  /** True when it is unknown whether the action took effect (a request that never answered). */
  uncertain?: boolean
}

/** S147 TASK-14720 / QUAL-241 — a save warning kept out of the clearable slot: a save that was DROPPED
    (its month had left the screen, or the data it was sent under was replaced, also in the same month,
    so it is never resent) or a warning moved out of the slot by an "uvist" report or a reload.
    One notice per month, with every dropped day merged into it.
    Kept apart from the single retryable `actionError` slot: nothing replaces it, and it is cleared
    only by dismissal or by a later successful save of the SAME month that covers every listed day. */
export interface DroppedSaveNotice {
  year: number
  month: number
  /** Every day (YYYY-MM-DD) whose changes were dropped, merged and sorted. */
  dates: string[]
  cells?: SaveCell[]
  restored?: string[]
  /** What the latest dropped failure was told as. */
  message: string
  /** True when a save of one of the days may have been stored. */
  uncertain?: boolean
}

export interface SaveBatchCleared {
  entries: { date: string; projectCode: string }[] | null
  absences: { date: string; absenceType: string }[] | null
  workTime: { date: string }[] | null
}

/** A fully classified save: what to POST, and for which month. Built when the edit is QUEUED. */
export interface SaveBatch {
  year: number
  month: number
  entries: { date: string; projectCode: string; hours: number }[] | null
  absences: { date: string; absenceType: string; hours: number }[] | null
  workTime: WorkTimeDay[] | null
  /** The removals of the save (an emptied cell or day), each kind null when it has none. Absent =
      no removal. A cell or day is never both posted and cleared in one batch. */
  cleared?: SaveBatchCleared | null
  /** The cells, for the message of a failed save. */
  cells?: SaveCell[]
  /** Asked when the save FAILS: true when the page has meanwhile dropped this save's edits (the
      data it was sent under has been replaced), so the failure gets a persistent notice instead of
      the clearable slot. Absent = not dropped. */
  isDropped?: () => boolean
}

/** The cells of a refused save, for the alerts of one rule (quota, full day, day cap). */
export interface RefusedCells {
  cells?: SaveCell[]
  restored?: string[]
}

/** A rule's refusal, with the month of the save it refused. */
export interface RuleRefusal extends RefusedCells {
  year: number
  month: number
}

export interface QuotaError extends RuleRefusal {
  absenceType: string
  remaining: number
  requested: number
}

/**
 * S73 R4 — the save-month outcome, discriminated so the page's `fireCellSave`
 * can split the rejected-save policy: a `rejected` delta (HTTP 422, or a 400 with
 * a name in REFUSED_FOR_GOOD) REVERTS the affected cells to server truth (with the
 * overlap guard) and counts RESOLVED for the flush; every `failed` (any other
 * 400, 401/403/404/409/5xx/network) keeps the local edits + the B2 re-queue/retry posture (401/403 are credential-shaped —
 * a mid-edit session expiry never discards typed cells).
 */
export type SaveMonthResult =
  /** `days`: the days the save changed, with their absences as stored (PLAN-s157 K2). */
  | { status: 'ok'; days: components['schemas']['StatsTid.Backend.Api.Contracts.SkemaSavedDay'][] }
  | { status: 'rejected'; httpStatus: number }
  | { status: 'failed'; httpStatus: number; error: string }

/**
 * S73 R4 — the typed body of an `absence_full_day_only` 422 (TASK-7301's served
 * shape) and the `absence_type_not_eligible` family. Surfaced as a Danish alert.
 */
export interface AbsenceRuleError extends RuleRefusal {
  error: 'absence_full_day_only' | 'absence_type_not_eligible'
  absenceType: string
  date?: string
  requiredHours?: number
  message?: string
}

/**
 * S123 / TASK-12303 — the typed body of the daily-norm ABSENCE cap 422
 * (`SkemaEndpoints.cs:740` — SUM(absence.Hours) > RoundBasis(norm)). Discriminated
 * by SHAPE (`maxHours` + `totalHours` present, NO `absenceType`) rather than the
 * fragile prose `error` string, mirroring the `absenceRuleError` inline pattern.
 * Without this branch the cap 422 fell through to `setError`, which the page
 * swallows once data is loaded (no alert).
 */
export interface AbsenceCapError extends RuleRefusal {
  date?: string
  totalHours: number
  maxHours: number
  /** Present only on the paid-absence day bound's 422 (`kind: 'paid-absence-day-bound'`);
   *  the all-types cap bodies carry none of the four (ADR-043). */
  kind?: string
  plannedHours?: number
  workedHours?: number
  /** The day's paid customary day's claim on the room (its hours, at most planned − worked). */
  customaryDayCredit?: number
}

/**
 * 422 from the send command — discriminated union. S127 / TASK-12703 collapsed
 * both employee-facing routes (`POST /api/approval/send` and the by-id
 * `POST /api/approval/{periodId}/employee-approve`) onto ONE backend command,
 * so both arms raise the same two shapes.
 */
export interface CoverageValidationError {
  kind: 'coverage'
  missingDays: string[]
  coveredDays: number
  totalWorkdays: number
}

export interface AllocationUnbalancedDay {
  date: string
  worked: number
  allocated: number
  direction: 'under' | 'over'
}

export interface AllocationValidationError {
  kind: 'allocation'
  unbalancedDays: AllocationUnbalancedDay[]
}

export type ApprovalValidationError = CoverageValidationError | AllocationValidationError

/** How long the read after a send is waited for before the month counts as unreadable. */
const SENT_READ_LIMIT_MS = 15_000

/** A month that was sent and has not been read since. `failed`: a read of it was tried and failed,
    or has not answered within the limit. */
export interface SentUnread {
  /** Whose month: the mark belongs to the login that sent it. */
  employeeId: string
  year: number
  month: number
  failed: boolean
}

/** What a read of the month came to. `late`: no answer within the limit, so its answer is dropped.
    `replaced`: a newer read of the same month has been asked for since. */
export interface MonthRead {
  late: boolean
  replaced: boolean
  data?: SkemaMonthData
}

/** A month whose re-read got no answer within the limit: the one on screen may be old. */
export interface StaleMonth {
  employeeId: string
  year: number
  month: number
}

/** A send refused for blank weekdays, with the month it was asked for (the dialog belongs to it). */
export interface MonthBlankDays {
  refusal: BlankDaysRefusal
  year: number
  month: number
}

interface UseSkemaResult {
  data: SkemaMonthData | null
  loading: boolean
  /** The month LOAD failed (the only thing this field means). */
  error: string | null
  /** The last failed save / approve / send / reopen, or null. */
  actionError: SkemaActionError | null
  /** Save warnings kept out of the clearable slot: saves that were DROPPED and are never resent (their
      month left the screen, or the data they were sent under was replaced, also in the same month), and
      warnings moved out of the slot by an "uvist" report or a reload. One persistent notice per month. */
  droppedSaves: DroppedSaveNotice[]
  /** Files a message about a month that has left the screen as that month's notice. */
  addDroppedSave: (from: SkemaActionError) => void
  dismissDroppedSave: (year: number, month: number) => void
  /** Let the page report a failure it detected itself (e.g. a save that never answered). */
  reportActionError: (error: SkemaActionError) => void
  /** These days of the month are known to be stored after all (a read showed it): a save-failure
      message that names no other day goes. */
  confirmSaved: (year: number, month: number, dates: string[]) => void
  /** These cells of a refused save show the stored value again (`cells` is the batch's own list). */
  noteRestored: (keys: string[]) => void
  /** The cell was read: what an earlier save left in doubt about it is settled. */
  settleDoubt: (key: string) => void
  /** A load answered with the wrong month even after the one automatic retry (recoverable via refetch). */
  loadMismatch: boolean
  clearActionError: () => void
  quotaError: QuotaError | null
  /** S73 R4 — the typed `absence_full_day_only` / `absence_type_not_eligible`
      422 body, surfaced as a Danish alert; null when none. */
  absenceRuleError: AbsenceRuleError | null
  /** S123 — the shape-discriminated daily-norm ABSENCE cap 422, surfaced as a
      Danish alert; null when none. */
  absenceCapError: AbsenceCapError | null
  approvalValidationError: ApprovalValidationError | null
  /** The last send's refusal for blank weekdays, or null. */
  blankDays: MonthBlankDays | null
  /** Forget it; with an argument, only if it is still that one (a newer answer stays). */
  clearBlankDays: (only?: MonthBlankDays) => void
  /** Sent, but the month held is still the one from before the send; null once it has been read. */
  sentUnread: SentUnread | null
  /** A re-read that got no answer in time; null once any read of a month has been asked for. */
  staleMonth: StaleMonth | null
  clearQuotaError: () => void
  clearAbsenceRuleError: () => void
  clearAbsenceCapError: () => void
  clearApprovalValidationError: () => void
  /** Reads the month again. `limited`: a read with no answer in 15 seconds is retired (it is not
      applied) and the month is named in `staleMonth`. */
  refetch: (limited?: boolean) => Promise<MonthRead>
  /** S73 R4 — returns the discriminated outcome so the page can split revert (422)
      vs retry (other non-2xx) inside `fireCellSave`. */
  saveMonth: (
    cells: { rowKey: string; date: string; hours: number | null }[],
    workTime?: WorkTimeDay[],
  ) => Promise<SaveMonthResult>
  /** S147 fix-up 3 — POST an already classified batch under ITS OWN month envelope. */
  saveBatch: (batch: SaveBatch) => Promise<SaveMonthResult>
  readMonth: (year: number, month: number) => Promise<SkemaMonthData | null>
  /** A read made by the page itself becomes the month held, as a load of it would. */
  adoptMonth: (read: SkemaMonthData) => void
  /** `monthToken`: the token of the read the page compared; the server refuses a month that no longer
      fits it (PLAN-s157 K1). */
  employeeApprove: (periodId: string, acknowledgedBlankDays?: string[], monthToken?: string) => Promise<ApprovalAnswer>
  /** `/api/approval/send` takes {employeeId, year, month} and, on a send that accepts blank
      weekdays, `acknowledgedBlankDays` (PLAN-s154 K1); org, agreement code and OK version are
      resolved by the server (S127). */
  submitAndApprove: (acknowledgedBlankDays?: string[], monthToken?: string) => Promise<ApprovalAnswer>
  reopenPeriod: (periodId: string, version: number, reason?: string) => Promise<void>
}

/** The one place that decides which cells a refusal's message still names once a save has stored
    `stored`: it lets go of each of those, and goes with the last (at once if it names none). */
function letGo<T extends RefusedCells>(message: T, stored: Set<string>): T | null {
  const cells = (message.cells ?? []).filter((c) => !stored.has(c.key))
  if (cells.length === 0) return null
  if (cells.length === message.cells!.length) return message
  // What is said is what is true of the cells left.
  return { ...message, ...cells[cells.length - 1].told, uncertain: cells.some((c) => c.uncertain) || undefined, cells }
}

/** Two saves' cells for one notice: the later word on a cell wins, also on whether it was put back. */
function mergeCells(
  a: { cells?: SaveCell[]; restored?: string[] },
  b: { cells?: SaveCell[]; restored?: string[] },
) {
  const cells = new Map((a.cells ?? []).map((c) => [c.key, c]))
  // The later word goes last: the last cell's failure is the one the message gives as its reason.
  for (const c of b.cells ?? []) {
    cells.delete(c.key)
    cells.set(c.key, c)
  }
  const later = new Set((b.cells ?? []).map((c) => c.key))
  const restored = [...(a.restored ?? []).filter((k) => !later.has(k)), ...(b.restored ?? [])]
  return { ...(cells.size > 0 && { cells: [...cells.values()] }), ...(restored.length > 0 && { restored }) }
}

/** A failed save told on top of an earlier one of the same month whose cells are still not stored:
    one message, naming both, with the later wording. Whether a value may have been stored is said
    per cell; a failure that names no cell says it of the whole message. */
function joinSaves(earlier: SkemaActionError, later: SkemaActionError): SkemaActionError {
  const merged = mergeCells(earlier, later)
  const uncertain = [earlier, later].some((m) => !m.cells?.length && m.uncertain) || merged.cells?.some((c) => c.uncertain)
  return {
    ...later,
    dates: [...new Set([...(earlier.dates ?? []), ...(later.dates ?? [])])].sort(),
    ...merged,
    uncertain: uncertain || undefined,
  }
}

/** A rule's new refusal keeps naming what an earlier one of the same month still names. */
function joinRefusal<T extends RuleRefusal>(earlier: T | null, later: T): T {
  const own = { ...later, cells: later.cells?.map((c) => ({ ...c, told: later })) }
  return earlier && earlier.year === later.year && earlier.month === later.month
    ? { ...own, ...mergeCells(earlier, own) }
    : own
}

/** 400 names that refuse what was typed: sending the same again can only be refused again. */
const REFUSED_FOR_GOOD = ['work_time_interval_unreadable', 'skema_cell_hours_over_24']

/** The server's Danish sentence in an error body named one of `names`, or null. */
function namedMessage(raw: string, names: string[]): string | null {
  try {
    const body = JSON.parse(raw)
    return names.includes(body.error) && typeof body.message === 'string' ? body.message : null
  } catch {
    return null
  }
}

/** Parse a 422 approval-gate body into a discriminated ApprovalValidationError, or null. */
function parseApprovalValidationError(raw: string): ApprovalValidationError | null {
  try {
    const body = JSON.parse(raw)
    if (body.kind === 'allocation' && Array.isArray(body.unbalancedDays)) {
      return { kind: 'allocation', unbalancedDays: body.unbalancedDays }
    }
    if (Array.isArray(body.missingDays)) {
      return {
        kind: 'coverage',
        missingDays: body.missingDays,
        coveredDays: body.coveredDays ?? 0,
        totalWorkdays: body.totalWorkdays ?? 0,
      }
    }
  } catch {
    // Not valid JSON
  }
  return null
}

// ── S120 / TASK-12001 — THE GRADUATION (the S116 promise honored) ────────────
// The skema month GET + save POST were the file's last two GRANDFATHERED
// legacy explicit-T calls; the S120 backend drain gave both spec-declared
// responses (`SkemaMonthResponse` / `SkemaSaveResponse`), so they now ride the
// TYPED spec-keyed forms like the rest of the file. The S116
// `SKEMA_MONTH_PATH`/`SKEMA_SAVE_PATH` route-helper pins and BOTH eslint
// carve-out rules were DELETED — this file is on the FULL lint tier.

/** The distinct days a batch carries, sorted. */
function batchDates(batch: SaveBatch): string[] {
  const set = new Set<string>()
  for (const e of batch.entries ?? []) set.add(e.date)
  for (const a of batch.absences ?? []) set.add(a.date)
  for (const w of batch.workTime ?? []) set.add(w.date)
  for (const e of batch.cleared?.entries ?? []) set.add(e.date)
  for (const a of batch.cleared?.absences ?? []) set.add(a.date)
  for (const w of batch.cleared?.workTime ?? []) set.add(w.date)
  return [...set].sort()
}

/** The 400 and 422 names of a save whose `message` is a Danish sentence for the person. */
const DANISH_SAVE_REFUSALS = [
  ...REFUSED_FOR_GOOD,
  'work_time_intervals_overlap',
  'work_time_exceeds_day',
  'skema_work_time_day_empty',
  'skema_cell_hours_not_positive',
  'skema_entry_project_code_missing',
  'skema_cell_cleared_and_posted',
  'skema_cell_cleared_twice',
  'absence_type_unknown',
  'Entitlement absence on a non-working day',
  'employment_profile_missing',
  'outside_employment_period',
  'skema_project_unknown',
]

/** True when a save that failed this way may have been stored: no answer, or a server error. 503 is
    the server's refusal before it stores anything. */
const mayBeStored = (status: number) => status === 0 || (status >= 500 && status !== 503)

/** Why a save failed, in Danish; the server's body is never shown. */
function saveRefusal(status: number, errorBody: string): string {
  const named = status === 400 || status === 422 ? namedMessage(errorBody, DANISH_SAVE_REFUSALS) : null
  if (named !== null) return named
  if (status === 0) return 'intet svar fra serveren'
  if (status >= 500) return 'serveren svarede med en fejl'
  if (status === 403) return 'du har ikke adgang til at gemme'
  if (status === 409) return 'måneden kan ikke ændres, som den står nu'
  return 'serveren afviste ændringerne'
}

/** Why a send failed, in Danish; the server's own body is never shown (its 409 and 503 texts are
    English). `uncertain`: the month may have been sent all the same. */
function sendRefusal(status: number): { message: string; uncertain?: boolean } {
  if (status === 409) return { message: 'Måneden blev ikke sendt, fordi dens status er ændret i mellemtiden. Se status på siden, eller indlæs siden igen.' }
  if (status === 503) return { message: 'Serveren kan ikke læse de nødvendige oplysninger lige nu. Prøv igen om lidt.' }
  if (status === 0) return { message: 'intet svar fra serveren', uncertain: true }
  if (status >= 500) return { message: 'serveren svarede med en fejl', uncertain: true }
  if (status === 403) return { message: 'Du har ikke adgang til at sende måneden.' }
  return { message: 'Serveren afviste at sende måneden.' }
}

/** Why a reopen was refused, in Danish; the server's own body is never shown. */
function reopenRefusal(status: number, errorBody: string, moved: boolean | null): string {
  if (errorBody.includes('"payroll-locked"')) return 'Måneden er sendt til lønkørsel og kan ikke genåbnes.'
  // The server sends no code for this refusal; its reason text names it.
  if (errorBody.includes('self-reopen')) return 'Du kan ikke genåbne din egen godkendte måned.'
  if (moved === null) return 'Måneden kunne ikke genåbnes. Genindlæs siden for at se dens status.'
  if (moved) return 'Måneden er ændret eller behandlet i mellemtiden.'
  if (status === 403) return 'Du har ikke adgang til at genåbne måneden.'
  return `Serveren afviste at genåbne måneden (${status}).`
}

export function useSkema(
  employeeId: string,
  year: number,
  month: number,
  /** S147 fix-up 3 — resolves when the page's queued saves have settled (bounded). Every month
      load awaits it BEFORE its GET, so a reload can never show values older than a save the
      person has already made (March → April → March). */
  awaitSavesIdle?: (year: number, month: number) => Promise<void>,
  /** Asked of the read that follows a refusal for blank days: true when the page names a change from
      it, which is then shown in place of the dialog. */
  namesOnLoad?: (read: SkemaMonthData) => boolean,
): UseSkemaResult {
  const [data, setData] = useState<SkemaMonthData | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)
  const [actionError, setActionError] = useState<SkemaActionError | null>(null)
  const [quotaError, setQuotaError] = useState<QuotaError | null>(null)
  const [absenceRuleError, setAbsenceRuleError] = useState<AbsenceRuleError | null>(null)
  const [absenceCapError, setAbsenceCapError] = useState<AbsenceCapError | null>(null)
  const [approvalValidationError, setApprovalValidationError] = useState<ApprovalValidationError | null>(null)

  const [blankDays, setBlankDays] = useState<MonthBlankDays | null>(null)
  const clearBlankDays = useCallback(
    (only?: MonthBlankDays) => setBlankDays((cur) => (only && cur !== only ? cur : null)),
    [],
  )
  const [sentUnread, setSentUnread] = useState<SentUnread | null>(null)
  const [staleMonth, setStaleMonth] = useState<StaleMonth | null>(null)
  const [droppedSaves, setDroppedSaves] = useState<DroppedSaveNotice[]>([])
  // A message is the person's it was made for: none is shown to the next.
  const [messagesOf, setMessagesOf] = useState(employeeId)
  if (messagesOf !== employeeId) {
    setMessagesOf(employeeId)
    setActionError(null)
    setDroppedSaves([])
    setQuotaError(null)
    setAbsenceRuleError(null)
    setAbsenceCapError(null)
    setApprovalValidationError(null)
  }
  // The identity of the month on screen NOW, read from a ref (written in a layout effect, which
  // runs before any passive effect or event handler).
  const identityRef = useRef({ employeeId, year, month })
  useLayoutEffect(() => {
    identityRef.current = { employeeId, year, month }
  }, [employeeId, year, month])

  /** Merge a dropped save into its month's notice (one per month). */
  const addDroppedSave = useCallback((from: SkemaActionError) => {
    setDroppedSaves((prev) => {
      const existing = prev.find((n) => n.year === from.year && n.month === from.month)
      const joined = existing ? joinSaves({ ...existing, kind: 'save' }, from) : from
      const notice: DroppedSaveNotice = {
        year: joined.year,
        month: joined.month,
        dates: joined.dates ?? [],
        message: joined.message,
        ...mergeCells({}, joined),
        ...((joined.uncertain || joined.cells?.some((c) => c.uncertain)) && { uncertain: true }),
      }
      return existing ? prev.map((n) => (n === existing ? notice : n)) : [...prev, notice]
    })
  }, [])
  const dismissDroppedSave = useCallback(
    (y: number, m: number) => setDroppedSaves((prev) => prev.filter((n) => !(n.year === y && n.month === m))),
    [],
  )

  // Per cell, the sent values that may be stored: sent again and refused or failed, such a value
  // is still in doubt. A stored save of the cell or a read of it settles that.
  const doubtsRef = useRef(new Map<string, Set<string>>())
  useEffect(() => {
    doubtsRef.current.clear()
  }, [employeeId])
  const settleDoubt = useCallback((key: string) => { doubtsRef.current.delete(key) }, [])
  /** The cells of a failed save, each marked if its value may be stored, by this attempt or an
      earlier one. */
  const markDoubts = useCallback((sent?: SaveCell[], uncertain?: boolean) => sent?.map((c): SaveCell => {
    const values = doubtsRef.current.get(c.key) ?? new Set<string>()
    if (uncertain) doubtsRef.current.set(c.key, values.add(c.value))
    return { ...c, uncertain: values.has(c.value) || undefined }
  }), [])

  const failAction = useCallback(
    (kind: SkemaActionErrorKind, message: string, y: number, m: number, dates?: string[], dropped?: boolean, uncertain?: boolean, sent?: SaveCell[]) => {
      const cells = markDoubts(sent, uncertain)?.map((c) => ({ ...c, told: { message } }))
      const maybe = uncertain || cells?.some((c) => c.uncertain)
      const here = identityRef.current
      // A save the page has DROPPED (the data it was sent under has since been replaced, or its
      // month has left the screen) is never resent: it gets a persistent notice of its own
      // instead of the one clearable slot.
      if (kind === 'save' && dates && dates.length > 0 && (dropped || here.year !== y || here.month !== m)) {
        addDroppedSave({ kind, message, year: y, month: m, dates, cells, uncertain: maybe })
        return
      }
      const next: SkemaActionError = { kind, message, year: y, month: m, dates, cells, ...(maybe && { uncertain: true }) }
      // An earlier save message of the month is kept in the new one; of a cell both name, the newer
      // word is the only one.
      setActionError((prev) =>
        kind === 'save' && prev?.kind === 'save' && prev.cells?.length && prev.year === y && prev.month === m
          ? joinSaves(prev, next)
          : next)
    },
    [addDroppedSave, markDoubts],
  )
  const actionErrorRef = useRef(actionError)
  useLayoutEffect(() => {
    actionErrorRef.current = actionError
  }, [actionError])
  // The "uvist" report overwrites the one slot. ALWAYS move a days-carrying save warning out of it
  // first (rather than only when its edits are certain to be dropped): the next hydration drops
  // re-queued edits anyway, and a notice kept a little longer (until a covering success or
  // dismissal) costs less than a lost-save warning that silently vanished.
  const reportActionError = useCallback(
    (e: SkemaActionError) => {
      const prev = actionErrorRef.current
      if (e.uncertain && prev?.kind === 'save' && prev.dates && prev.dates.length > 0) {
        addDroppedSave(prev)
      }
      setActionError(e)
    },
    [addDroppedSave],
  )
  const [loadMismatch, setLoadMismatch] = useState(false)
  const awaitSavesIdleRef = useRef(awaitSavesIdle)
  const namesOnLoadRef = useRef(namesOnLoad)
  useLayoutEffect(() => {
    awaitSavesIdleRef.current = awaitSavesIdle
    namesOnLoadRef.current = namesOnLoad
  }, [awaitSavesIdle, namesOnLoad])
  // A message that names cells lets go of them as they are stored (`letGo`). One that names none
  // clears on a later success of the same kind FOR THE SAME MONTH: a success in another month says
  // nothing about the month that failed. Either is also the person's to dismiss.
  const succeedAction = useCallback(
    (kind: SkemaActionErrorKind, y: number, m: number, coveredDates: string[] = [], stored = new Set<string>()) => {
      setActionError((prev) => {
        if (prev?.kind !== kind) return prev
        if (prev.cells?.length) return letGo(prev, stored)
        return prev.year === y && prev.month === m ? null : prev
      })
      if (kind !== 'save') return
      for (const key of stored) settleDoubt(key)
      // A notice that names no cell goes only when this success covers EVERY day it lists.
      const covered = new Set(coveredDates)
      setDroppedSaves((prev) =>
        prev.flatMap((n) => {
          if (n.cells?.length) return letGo(n, stored) ?? []
          return n.year === y && n.month === m && n.dates.every((d) => covered.has(d)) ? [] : [n]
        }),
      )
      setQuotaError((prev) => prev && letGo(prev, stored))
      setAbsenceRuleError((prev) => prev && letGo(prev, stored))
      setAbsenceCapError((prev) => prev && letGo(prev, stored))
    },
    [],
  )
  const confirmSaved = useCallback((y: number, m: number, dates: string[]) => {
    setActionError((prev) =>
      prev?.kind === 'save' && prev.year === y && prev.month === m && !!prev.dates?.length && prev.dates.every((d) => dates.includes(d))
        ? null
        : prev,
    )
  }, [])
  const noteRestored = useCallback((keys: string[]) => {
    const note = <T extends RefusedCells>(prev: T | null) =>
      prev?.cells?.some((c) => keys.includes(c.key))
        ? { ...prev, restored: [...new Set([...(prev.restored ?? []), ...keys])] }
        : prev
    setActionError(note)
    setQuotaError(note)
    setAbsenceRuleError(note)
    setAbsenceCapError(note)
  }, [])
  // A retryable save failure whose month the person has since left is DROPPED by the page (its
  // pending edits are cleared when the other month hydrates): move it to the persistent notices
  // instead of leaving it in the one slot any later failure would overwrite.
  useEffect(() => {
    if (
      actionError?.kind === 'save' && actionError.dates && actionError.dates.length > 0 &&
      (actionError.year !== year || actionError.month !== month)
    ) {
      addDroppedSave(actionError)
      const moved = actionError
      setActionError((p) => (p === moved ? null : p)) // clear only the error acted on
    }
  }, [actionError, year, month, addDroppedSave])
  // Every month load that lands re-hydrates the page, which drops the edits a failed save had
  // re-queued. So a save-failure warning that carries days (one the person could still act on; the
  // "no answer in time" report carries none) must not stay in the clearable slot across a hydration, even for the SAME month
  // (March → April → March while the save was still in flight): it becomes a persistent notice then.
  useEffect(() => {
    const e = actionErrorRef.current
    if (data && e?.kind === 'save' && e.dates && e.dates.length > 0) {
      addDroppedSave(e)
      setActionError((p) => (p === e ? null : p)) // clear only the error acted on
    }
  }, [data, addDroppedSave])
  const clearActionError = useCallback(() => setActionError(null), [])

  const latestDataRequestId = useRef(0)
  /** Aborted when the page is left. Declared before the load effect, which must find it live. */
  const goneRef = useRef(new AbortController())
  useEffect(() => {
    const gone = new AbortController()
    goneRef.current = gone
    return () => gone.abort()
  }, [])
  /** Per month, the number of the newest read asked for. */
  const newestReadRef = useRef(new Map<string, number>())
  /** The identity the one automatic wrong-month retry has already been spent on. */
  const backstopTriedRef = useRef<string | null>(null)
  /** True from the moment a load is issued until the LATEST load settles (set synchronously). */
  const loadInFlightRef = useRef(false)

  // S147 / QUAL-241 fix-up 2 — a (re)load targets the identity that is CURRENT when it is
  // called, read from a ref, never the identity captured when the callback was created. The
  // reloads after approve / send / reopen / preference writes are issued from callbacks that
  // were made for the month the action started in; if the person has navigated meanwhile, a
  // captured identity would reload the OLD month, supersede the new month's own load (one
  // request counter) and leave the old month's data under the new month's title. The ref is
  // written in a layout effect, which runs before the passive effect that triggers the load.
  const fetchData = useCallback(async (limited = false): Promise<MonthRead> => {
    // A page that has been left reads nothing more.
    const unread: MonthRead = { late: true, replaced: true }
    if (goneRef.current.signal.aborted) return unread
    const requestId = ++latestDataRequestId.current
    loadInFlightRef.current = true
    setLoading(true)
    setError(null)
    setLoadMismatch(false)
    setStaleMonth(null)
    // Saves the person has already made are ordered BEFORE this read.
    const asked = identityRef.current
    if (awaitSavesIdleRef.current) await awaitSavesIdleRef.current(asked.year, asked.month)
    if (goneRef.current.signal.aborted) return unread
    // The identity is read AFTER the wait, so the load targets the month that is current now.
    const { employeeId: emp, year: y, month: m } = identityRef.current
    const key = `${emp}:${y}-${m}`
    newestReadRef.current.set(key, requestId)
    const get = apiClient.get('/api/skema/{employeeId}/month', {
      params: { path: { employeeId: emp } },
      query: { year: y, month: m },
    })
    const result = limited ? await withinDeadline(get, null, goneRef.current.signal) : await get
    const replaced = newestReadRef.current.get(key) !== requestId
    if (result === null) {
      // Retired: the answer, when it comes, is not used. The person's typing is theirs from here.
      // A month that is not on screen is not read again unasked: the page offers the button.
      backstopTriedRef.current = `${emp}:${y}-${m}`
      if (requestId === latestDataRequestId.current) {
        loadInFlightRef.current = false
        setLoading(false)
        setStaleMonth({ employeeId: emp, year: y, month: m })
        setSentUnread((s) => (s && s.employeeId === emp && s.year === y && s.month === m ? { ...s, failed: true } : s))
      }
      return { late: true, replaced }
    }
    // S126 / F2 — a newer request superseded this one while it was in flight; drop it.
    if (requestId !== latestDataRequestId.current) return { late: false, replaced }
    loadInFlightRef.current = false
    if (result.ok) {
      // An answer of another month than asked is no read of it.
      const read = result.data.year === y && result.data.month === m
      setSentUnread((s) => (s && s.employeeId === emp && s.year === y && s.month === m ? (read ? null : { ...s, failed: true }) : s))
      setData(result.data)
      // Decided HERE, not from a later render: a fast answer can leave the state unchanged (so
      // no render follows). A wrong-month answer after the retry has been spent is reported.
      if ((result.data.year !== y || result.data.month !== m) && backstopTriedRef.current === `${emp}:${y}-${m}`) {
        setLoadMismatch(true)
      }
    } else {
      setSentUnread((s) => (s && s.employeeId === emp && s.year === y && s.month === m ? { ...s, failed: true } : s))
      setError(result.error)
    }
    setLoading(false)
    return { late: false, replaced, data: result.ok ? result.data : undefined }
  }, [])

  useEffect(() => {
    fetchData()
  }, [fetchData, employeeId, year, month])

  const adoptMonth = useCallback((read: SkemaMonthData) => {
    // A load still in flight was asked for before this read: its answer is dropped.
    latestDataRequestId.current += 1
    loadInFlightRef.current = false
    setLoading(false)
    setError(null)
    setStaleMonth(null)
    setData(read)
  }, [])

  // Backstop: if a load has settled successfully but the data held is NOT the month asked for
  // (a stray reload for another month), load the month that is asked for — once per month, so
  // a server that really answers with another month cannot cause a request loop. Declared after
  // the load effect, which has already marked a load in flight in the render right after a
  // month change (when `loading` is still false), so that render does not double-fetch.
  useEffect(() => {
    if (loading || error || loadInFlightRef.current || !data) return
    if (data.year === year && data.month === month) return
    const key = `${employeeId}:${year}-${month}`
    if (backstopTriedRef.current === key) {
      // The one automatic retry has already been spent: say so (the page offers "Prøv igen").
      setLoadMismatch(true)
      return
    }
    backstopTriedRef.current = key
    void fetchData(true)
  }, [data, loading, error, employeeId, year, month, fetchData])

  const clearQuotaError = useCallback(() => setQuotaError(null), [])
  const clearAbsenceRuleError = useCallback(() => setAbsenceRuleError(null), [])
  const clearAbsenceCapError = useCallback(() => setAbsenceCapError(null), [])
  const clearApprovalValidationError = useCallback(() => setApprovalValidationError(null), [])

  const absenceTypesRef = useRef<Set<string>>(new Set())
  useEffect(() => {
    absenceTypesRef.current = new Set(data?.absenceTypes?.map(a => a.type) ?? [])
  }, [data])

  const saveBatch = useCallback(
    async (batch: SaveBatch): Promise<SaveMonthResult> => {
      const c = batch.cleared
      const cleared =
        c && ((c.entries?.length ?? 0) > 0 || (c.absences?.length ?? 0) > 0 || (c.workTime?.length ?? 0) > 0)
          ? {
              entries: c.entries && c.entries.length > 0 ? c.entries : null,
              absences: c.absences && c.absences.length > 0 ? c.absences : null,
              workTime: c.workTime && c.workTime.length > 0 ? c.workTime : null,
            }
          : undefined
      const result = await apiClient.post('/api/skema/{employeeId}/save', {
        params: { path: { employeeId } },
        body: {
          year: batch.year,
          month: batch.month,
          entries: batch.entries && batch.entries.length > 0 ? batch.entries : null,
          absences: batch.absences && batch.absences.length > 0 ? batch.absences : null,
          workTime: batch.workTime && batch.workTime.length > 0 ? batch.workTime : null,
          cleared,
        },
      })
      if (result.ok) {
        succeedAction('save', batch.year, batch.month, batchDates(batch), new Set(batch.cells?.map((cell) => cell.key)))
        return { status: 'ok', days: result.data?.days ?? [] }
      }
      // S73 R4 — a 422 is a server REJECTION (revert-and-resolve), discriminated
      // from every other non-2xx (retry). The 422 body carries one of three
      // shapes; parse each into its alert state. A non-JSON / unrecognised 422
      // still counts as a rejection (the cell reverts), told in `saveRefusal`'s words.
      if (result.status === 422) {
        try {
          const body = JSON.parse(result.error)
          const refused422 = { cells: markDoubts(batch.cells), year: batch.year, month: batch.month }
          if (body.absenceType && body.remaining !== undefined && body.requested !== undefined) {
            const next: QuotaError = {
              ...refused422,
              absenceType: body.absenceType,
              remaining: body.remaining,
              requested: body.requested,
            }
            setQuotaError((prev) => joinRefusal(prev, next))
          } else if (body.error === 'absence_full_day_only' || body.error === 'absence_type_not_eligible') {
            const next: AbsenceRuleError = {
              ...refused422,
              error: body.error,
              absenceType: body.absenceType,
              date: body.date,
              requiredHours: body.requiredHours,
              message: body.message,
            }
            setAbsenceRuleError((prev) => joinRefusal(prev, next))
          } else if (
            body.error === 'Total absence hours exceed norm day' &&
            body.maxHours !== undefined &&
            body.totalHours !== undefined
          ) {
            // S123 — the daily-norm ABSENCE cap 422. Anchored on the SPECIFIC
            // backend error string, not just the {maxHours,totalHours} shape: the
            // >24h work-time rejection (`work_time_exceeds_day`) carries the SAME
            // shape (maxHours:24, totalHours, no absenceType), so a shape-only match
            // mis-surfaced a work-time reject as the absence-cap alert ("fravær …
            // overstiger normtiden 24 t" — nonsense). Step-7a Reviewer WARNING. The
            // work-time 422 now falls through to the raw-text branch (its prior home).
            const next: AbsenceCapError = {
              ...refused422,
              date: body.date,
              totalHours: body.totalHours,
              maxHours: body.maxHours,
              kind: body.kind,
              plannedHours: body.plannedHours,
              workedHours: body.workedHours,
              customaryDayCredit: body.customaryDayCredit,
            }
            setAbsenceCapError((prev) => joinRefusal(prev, next))
          } else {
            failAction('save', saveRefusal(422, result.error), batch.year, batch.month, batchDates(batch), batch.isDropped?.(), false, batch.cells)
          }
        } catch {
          // Non-JSON 422 — still a rejection.
          failAction('save', saveRefusal(422, result.error), batch.year, batch.month, batchDates(batch), batch.isDropped?.(), false, batch.cells)
        }
        return { status: 'rejected', httpStatus: 422 }
      }
      const refused = result.status === 400 ? namedMessage(result.error, REFUSED_FOR_GOOD) : null
      if (refused !== null) {
        failAction('save', refused, batch.year, batch.month, batchDates(batch), batch.isDropped?.(), false, batch.cells)
        return { status: 'rejected', httpStatus: 400 }
      }
      // Everything else (400/401/403/404/409/5xx/network) — keep local edits, retry.
      failAction('save', saveRefusal(result.status, result.error), batch.year, batch.month, batchDates(batch), batch.isDropped?.(), mayBeStored(result.status), batch.cells)
      return { status: 'failed', httpStatus: result.status, error: result.error }
    },
    [employeeId, failAction, succeedAction, markDoubts]
  )

  const saveMonth = useCallback(
    async (
      cells: { rowKey: string; date: string; hours: number | null }[],
      workTime?: WorkTimeDay[],
    ): Promise<SaveMonthResult> => {
      const absenceTypeSet = absenceTypesRef.current

      // Built via explicit narrowing loops (not filter+map) so the typed spec
      // request's `hours: number` holds without assertions — the emitted rows,
      // their key sets and their order are byte-identical to the legacy build.
      const entries: { date: string; projectCode: string; hours: number }[] = []
      const absences: { date: string; absenceType: string; hours: number }[] = []
      // An emptied or 0 cell is a removal (`cleared`), never dropped.
      const clearedEntries: { date: string; projectCode: string }[] = []
      const clearedAbsences: { date: string; absenceType: string }[] = []
      for (const c of cells) {
        const isAbsence = absenceTypeSet.has(c.rowKey)
        if (c.hours == null || c.hours === 0) {
          if (isAbsence) clearedAbsences.push({ date: c.date, absenceType: c.rowKey })
          else clearedEntries.push({ date: c.date, projectCode: c.rowKey })
        } else if (isAbsence) {
          absences.push({ date: c.date, absenceType: c.rowKey, hours: c.hours })
        } else {
          entries.push({ date: c.date, projectCode: c.rowKey, hours: c.hours })
        }
      }
      return saveBatch({
        year,
        month,
        entries,
        absences,
        workTime: workTime ?? null,
        cleared: { entries: clearedEntries, absences: clearedAbsences, workTime: null },
      })
    },
    [saveBatch, year, month],
  )

  /** What a send that did not succeed answered, for either route. The month is read again every
      time: the send is atomic, but a 409 means someone else moved the month, so the grid must not
      keep showing the state from before the attempt. */
  const sendFailed = useCallback(
    async (status: number, errorBody: string, y: number, m: number): Promise<ApprovalAnswer> => {
      // A plain refusal, never "uvist"; the page reads the month and names what changed.
      if (status === 409 && namedMessage(errorBody, ['month_changed_since_read']) !== null) return 'monthChanged'
      const refusal = parseBlankDaysRefusal(status, errorBody)
      if (refusal) {
        // After the read, so the dialog does not open over a page that is still sending. A read
        // that was retired or overtaken by a newer one of this month opens nothing.
        const read = await fetchData(true)
        if (read.late || read.replaced) return 'blankDaysUnshown'
        if (read.data && namesOnLoadRef.current?.(read.data)) return 'blankDaysNamed'
        setBlankDays({ refusal, year: y, month: m })
        return 'blankDays'
      }
      if (status === 422) {
        const validationError = parseApprovalValidationError(errorBody)
        if (validationError) {
          setApprovalValidationError(validationError)
          await fetchData(true)
          return 'rejected'
        }
      }
      const named = status === 422 ? namedMessage(errorBody, ['work_time_interval_unreadable', 'month_outside_employment_period']) : null
      if (named !== null) failAction('approve', named, y, m)
      else {
        const { message, uncertain } = sendRefusal(status)
        if (uncertain) reportActionError({ kind: 'approve', message, year: y, month: m, uncertain })
        else failAction('approve', message, y, m)
      }
      await fetchData(true)
      return named !== null ? 'rejected' : 'failed'
    },
    [fetchData, failAction, reportActionError],
  )

  /** After a send that succeeded: the month counts as unread until a read of it lands, and the read
      is not waited for, so the send is over once it is answered. A read with no answer within the
      limit counts as failed; a later answer of the month still clears the mark. */
  const readSentMonth = useCallback(
    (y: number, m: number) => {
      const gone = goneRef.current.signal
      if (gone.aborted) return
      setSentUnread({ employeeId, year: y, month: m, failed: false })
      const read = fetchData()
      const requestId = latestDataRequestId.current
      const limit = setTimeout(() => {
        setSentUnread((s) => (s && s.employeeId === employeeId && s.year === y && s.month === m ? { ...s, failed: true } : s))
        // Only while no newer load has taken over the loading state.
        if (requestId === latestDataRequestId.current) setLoading(false)
      }, SENT_READ_LIMIT_MS)
      gone.addEventListener('abort', () => clearTimeout(limit), { once: true })
      void read.then(({ data: d }) => {
        if (d && d.year === y && d.month === m) clearTimeout(limit)
      })
    },
    [employeeId, fetchData],
  )

  const employeeApprove = useCallback(
    async (periodId: string, acknowledgedBlankDays?: string[], monthToken?: string): Promise<ApprovalAnswer> => {
      const { year: ay, month: am } = identityRef.current
      // No body when there is nothing to say: the route's body is optional (PLAN-s154 K1).
      const body = {
        ...(acknowledgedBlankDays && { acknowledgedBlankDays }),
        ...(monthToken !== undefined && { monthToken }),
      }
      const result = await apiClient.post('/api/approval/{periodId}/employee-approve', {
        params: { path: { periodId } },
        ...(Object.keys(body).length > 0 && { body }),
      })
      if (result.ok) {
        setApprovalValidationError(null)
        succeedAction('approve', ay, am)
        readSentMonth(ay, am)
        return 'ok'
      }
      return sendFailed(result.status, result.error, ay, am)
    },
    [readSentMonth, succeedAction, sendFailed]
  )

  /**
   * S127 / TASK-12707 — ONE call, was two.
   *
   * `POST /api/approval/submit` is RETIRED. `POST /api/approval/send` takes
   * {employeeId, year, month}, derives the month range server-side (the
   * caller-supplied range was a defect: this hook computed its own period
   * boundaries), validates coverage and allocation, and transitions straight to
   * `EMPLOYEE_APPROVED` inside one transaction.
   *
   * THE STRANDING BRANCH IS GONE, not merely its comment. The old flow could
   * create a `SUBMITTED` row and then fail the approve leg, leaving the month
   * half-sent — hence the old "period was created but not approved" note and the
   * defensive refetch that went with it. A single atomic command cannot produce
   * that state, so the condition it described no longer exists.
   *
   * THE 422 PARSE LIVES HERE NOW (AC-15). Previously the create leg's failure
   * path was a bare `setError(submitResult.error)` with NO parse: a coverage or
   * allocation rejection raised while creating the period never reached
   * `approvalValidationError`, so the page showed a raw JSON string instead of
   * the missing-days / unbalanced-days surface. With one call there is one
   * failure path, and both 422 shapes — `{kind:"allocation", unbalancedDays}`
   * and `{missingDays}` — route through `parseApprovalValidationError`, the same
   * parse `employeeApprove` uses.
   */
  const submitAndApprove = useCallback(
    async (acknowledgedBlankDays?: string[], monthToken?: string): Promise<ApprovalAnswer> => {
      setApprovalValidationError(null)

      const result = await apiClient.post('/api/approval/send', {
        body: {
          employeeId, year, month,
          ...(acknowledgedBlankDays && { acknowledgedBlankDays }),
          ...(monthToken !== undefined && { monthToken }),
        },
      })
      if (result.ok) {
        succeedAction('approve', year, month)
        readSentMonth(year, month)
        return 'ok'
      }
      return sendFailed(result.status, result.error, year, month)
    },
    [employeeId, year, month, readSentMonth, succeedAction, sendFailed]
  )

  /** One read of a month, held by nobody: the page reads back a value it is unsure of. Null when it
      cannot be read. */
  const readMonth = useCallback(
    async (y: number, m: number): Promise<SkemaMonthData | null> => {
      const result = await apiClient.get('/api/skema/{employeeId}/month', {
        params: { path: { employeeId } },
        query: { year: y, month: m },
      })
      return result.ok && result.data?.year === y && result.data?.month === m ? result.data : null
    },
    [employeeId],
  )

  // `version` is the version of the month on screen (If-Match; QUAL-309).
  const reopenPeriod = useCallback(
    async (periodId: string, version: number, reason?: string) => {
      const { year: ry, month: rm } = identityRef.current
      const result = await apiFetchWithEtag('/api/approval/{periodId}/reopen', {
        method: 'POST',
        params: { path: { periodId } },
        ifMatch: formatVersionAsIfMatch(version),
        body: { reason: reason ?? 'Genåbnet af medarbejder' },
      })
      if (result.ok) {
        succeedAction('reopen', ry, rm)
        await fetchData(true)
      } else if (result.status === 412) {
        failAction('reopen', `${MONTH_CHANGED}.`, ry, rm)
        await fetchData(true)
      } else if (result.status === 0 || result.status >= 500) {
        // A commit whose acknowledgement fails also answers 500.
        const message = result.status === 0 ? 'intet svar fra serveren' : 'serveren svarede med en fejl'
        reportActionError({ kind: 'reopen', message, year: ry, month: rm, uncertain: true })
        await fetchData(true)
      } else {
        // The server refuses a month that has moved on with 403 or 409 before it judges the version
        // (C1), so the month is read again and the sentence follows from what it now is.
        // `moved` is null when that read failed, was replaced or is of another month: nothing is
        // known then about the month that was reopened.
        let moved: boolean | null = false
        if (result.status === 403 || result.status === 409) {
          const { data: fresh } = await fetchData(true)
          moved = fresh?.year === ry && fresh.month === rm
            ? fresh.approval != null && fresh.approval.version !== version
            : null
        }
        failAction('reopen', reopenRefusal(result.status, result.error, moved), ry, rm)
      }
    },
    [fetchData, failAction, succeedAction, reportActionError]
  )

  return { data, loading, error, actionError, droppedSaves, addDroppedSave, dismissDroppedSave, reportActionError, confirmSaved, noteRestored, settleDoubt, loadMismatch, clearActionError, quotaError, absenceRuleError, absenceCapError, approvalValidationError, blankDays, clearBlankDays, sentUnread, staleMonth, clearQuotaError, clearAbsenceRuleError, clearAbsenceCapError, clearApprovalValidationError, refetch: fetchData, saveMonth, saveBatch, readMonth, adoptMonth, employeeApprove, submitAndApprove, reopenPeriod }
}

// ════════════════════════════════════════════════════════════════════════════
// S72 / TASK-7203 — pure work-time helpers (SPRINT-72 R16: useSkema is the single
// owner of the workTime payload builder and the day panel's period arithmetic).
// Everything below is a PURE module-level export — unit-testable without DOM.
//
// R16: useSkema is the single owner of the workTime payload builder. Every day
// is clock time only — manual hours are retired (ADR-028, ADR-043 D10 / D-2.4).
// A day with no interval is not a payload day: the server refuses it (400
// skema_work_time_day_empty). An emptied day is sent as `cleared.workTime` by the page.
// ════════════════════════════════════════════════════════════════════════════

/**
 * The ADR-028 work-time save is a latest-wins whole-day replace, so each
 * emitted day is exactly `{ date, intervals }`: callers pass the dirty dates
 * plus the CURRENT (server-hydrated) interval map.
 */
export function buildWorkTimePayload(
  dates: Iterable<string>,
  workIntervals: ReadonlyMap<string, readonly WorkTimeInterval[]>,
): WorkTimeDay[] {
  return [...dates].map((date) => ({
    date,
    intervals: (workIntervals.get(date) ?? []).map((iv) => ({ start: iv.start, end: iv.end })),
  }))
}

/** A raw fra–til clock period as typed in the day panel (step 1). */
export interface ClockPeriod {
  from: string
  to: string
}

/** R6 intra-day warning threshold: worked > 9 t (handoff README:66). */
export const LONG_DAY_WARNING_HOURS = 9

/** S58 advisory mirror: a day's combined work time may not exceed 24 h. The
    backend 422 guard stays authoritative — this is inline advisory only. */
export const MAX_DAY_HOURS = 24

/**
 * Parse a clock-time string to minutes since midnight, or null when invalid.
 * Accepts the panel's raw typing forms ("9:05", "09:05", "09.05", "0905" —
 * prototype parseHM verbatim) plus the served "HH:mm:ss" interval format.
 */
function parseClockTime(value: string): number | null {
  const m = String(value).trim().match(/^(\d{1,2})[.:]?(\d{2})(?::(\d{2}))?$/)
  if (!m) return null
  const h = Number(m[1])
  const mi = Number(m[2])
  const s = m[3] ? Number(m[3]) : 0
  if (h > 23 || mi > 59 || s > 59) return null
  return h * 60 + mi + s / 60
}

function round2(n: number): number {
  return Math.round(n * 100) / 100
}

/**
 * EXACT single-period hours at 2-decimal rounding, or null when the period is
 * unparsable, reversed, or zero-length ("ugyldig" in the panel). R5: the
 * handoff's 0,1-rounding is DISPLAY-only — comparisons against the 0.005
 * allocation tolerance always use this exact 2-decimal value.
 */
export function periodHours(p: ClockPeriod): number | null {
  const f = parseClockTime(p.from)
  const t = parseClockTime(p.to)
  if (f === null || t === null || t <= f) return null
  return round2((t - f) / 60)
}

/**
 * EXACT day total over the VALID periods: minutes summed exactly, ONE 2-decimal
 * rounding at the end (matches the grid's calcIntervalHours basis — never a sum
 * of per-row-rounded values).
 */
export function periodsTotalHours(periods: readonly ClockPeriod[]): number {
  let totalMin = 0
  for (const p of periods) {
    const f = parseClockTime(p.from)
    const t = parseClockTime(p.to)
    if (f !== null && t !== null && t > f) totalMin += t - f
  }
  return round2(totalMin / 60)
}

/**
 * S58 mirror — indices of period rows that OVERLAP another valid row. Touching
 * boundaries (next.from === prev.to) are allowed; invalid/reversed rows are
 * ignored (they are flagged "ugyldig" separately). Mirrors the backend guard;
 * the backend 422 stays authoritative.
 */
export function overlappingPeriodIndices(periods: readonly ClockPeriod[]): Set<number> {
  const parsed: Array<{ i: number; f: number; t: number }> = []
  periods.forEach((p, i) => {
    const f = parseClockTime(p.from)
    const t = parseClockTime(p.to)
    if (f !== null && t !== null && t > f) parsed.push({ i, f, t })
  })
  parsed.sort((a, b) => a.f - b.f)
  const out = new Set<number>()
  if (parsed.length < 2) return out
  let maxEnd = parsed[0].t
  let maxEndIdx = parsed[0].i
  for (let k = 1; k < parsed.length; k++) {
    if (parsed[k].f < maxEnd) {
      out.add(parsed[k].i)
      out.add(maxEndIdx)
    }
    if (parsed[k].t > maxEnd) {
      maxEnd = parsed[k].t
      maxEndIdx = parsed[k].i
    }
  }
  return out
}

/**
 * One finding of the 24-hour look-back rule: the longest unbroken rest in the 24 elapsed hours
 * before a work end was below the minimum.
 */
export interface RestPeriodWarning {
  /** The day the judged work ends ("YYYY-MM-DD"); the server dates its finding the same way. */
  date: string
  /** The judged work end as typed, "HH:mm" or "HH:mm:ss" (a typed 23:59 stays "23:59"). */
  endsAt: string
  /** The longest unbroken rest in the window, whole seconds, unrounded. Show it through `restDisplayHours`. */
  restSeconds: number
  /** The minimum, in hours, this end was judged by (served for `date`); the warning text names it as is. */
  minimumHours: number
}

/**
 * Raised when the runtime cannot resolve Europe/Copenhagen. There is no fallback to the device's
 * zone (OQ-11, OQ-12); the day panel catches this error only and says the rest cannot be checked.
 */
export class RestZoneUnavailableError extends Error {
  constructor() {
    super('The runtime has no Europe/Copenhagen time-zone data')
    this.name = 'RestZoneUnavailableError'
  }
}

/** Whole days since the epoch for a "YYYY-MM-DD" date (UTC, so DST never shifts it). */
function dayNumber(date: string): number {
  return Math.round(Date.parse(date + 'T00:00:00Z') / 86_400_000)
}

/** Calendar-date arithmetic in UTC day numbers, never the browser's zone. */
function addDays(date: string, delta: number): string {
  return new Date((dayNumber(date) + delta) * 86_400_000).toISOString().slice(0, 10)
}

/** The last day of the month `date` is in ("YYYY-MM-DD"). */
function lastDayOfMonth(date: string): string {
  const [y, m] = date.split('-').map(Number)
  return new Date(Date.UTC(y, m, 0)).toISOString().slice(0, 10)
}

let copenhagenWallFormat: Intl.DateTimeFormat | null = null

/** The formatter that reads a UTC instant as Copenhagen wall time; throws `RestZoneUnavailableError`. */
function copenhagenFormat(): Intl.DateTimeFormat {
  if (copenhagenWallFormat) return copenhagenWallFormat
  try {
    const f = new Intl.DateTimeFormat('en-GB', {
      timeZone: 'Europe/Copenhagen',
      hourCycle: 'h23',
      year: 'numeric',
      month: '2-digit',
      day: '2-digit',
      hour: '2-digit',
      minute: '2-digit',
      second: '2-digit',
    })
    if (f.resolvedOptions().timeZone !== 'Europe/Copenhagen') throw new RestZoneUnavailableError()
    copenhagenWallFormat = f
    return f
  } catch {
    throw new RestZoneUnavailableError()
  }
}

/** Copenhagen wall time of a UTC instant (epoch seconds), as epoch seconds read as if UTC. */
function copenhagenWallSeconds(utcSeconds: number): number {
  const p: Record<string, number> = {}
  for (const part of copenhagenFormat().formatToParts(new Date(utcSeconds * 1000))) {
    if (part.type !== 'literal') p[part.type] = Number(part.value)
  }
  return Date.UTC(p.year, p.month - 1, p.day, p.hour, p.minute, p.second) / 1000
}

const SECONDS_PER_DAY = 86_400
/** A typed end at or after 23:59 is the end of the day: 00:00 of the next date (Skema cannot type 24:00). */
const LAST_CLOCK_SECOND = 23 * 3600 + 59 * 60

/**
 * A typed (date, time of day) as an instant in epoch seconds, in Europe/Copenhagen elapsed time.
 * An end at 23:59 or later is 00:00 of the next date. October's repeated hour (02:00-02:59) is the
 * earlier instant for a start and the later for an end; March's missing hour is the changeover
 * instant (01:00 UTC), as the engine reads it.
 */
function toInstant(date: string, secondOfDay: number, isEnd: boolean): number {
  let day = dayNumber(date)
  let second = secondOfDay
  if (isEnd && second >= LAST_CLOCK_SECOND) {
    day += 1
    second = 0
  }
  const wall = day * SECONDS_PER_DAY + second
  // Copenhagen is +1 h or +2 h from UTC: the candidates whose wall time reads back as typed.
  const hits = [wall - 7200, wall - 3600].filter((utc) => copenhagenWallSeconds(utc) === wall)
  if (hits.length === 0) return Math.floor(wall / 3600) * 3600 - 3600 // the missing hour
  return isEnd ? hits[hits.length - 1] : hits[0]
}

/** One valid interval, as typed and as elapsed instants. */
interface RestInterval {
  date: string
  startSecond: number
  endSecond: number
  start: number
  end: number
}

/** The clock time of a whole-second value as typed: "HH:mm", or "HH:mm:ss" when seconds are present. */
function clockText(second: number): string {
  const hh = String(Math.floor(second / 3600)).padStart(2, '0')
  const mm = String(Math.floor((second % 3600) / 60)).padStart(2, '0')
  const ss = second % 60
  return ss === 0 ? `${hh}:${mm}` : `${hh}:${mm}:${String(ss).padStart(2, '0')}`
}

/** The typed clock time in whole seconds since midnight, or null when invalid (as `parseClockTime`). */
function parseClockSeconds(value: string): number | null {
  const m = String(value).trim().match(/^(\d{1,2})[.:]?(\d{2})(?::(\d{2}))?$/)
  if (!m) return null
  const h = Number(m[1])
  const mi = Number(m[2])
  const s = m[3] ? Number(m[3]) : 0
  if (h > 23 || mi > 59 || s > 59) return null
  return h * 3600 + mi * 60 + s
}

/**
 * Joins every day's VALID intervals (both ends parse, end after start) into stints, as the engine
 * does: an interval ending at 23:59 or later on day D and one starting at exactly 00:00 on D + 1
 * are one stint, and the join repeats, so a chain over several midnights is one stint. Nothing
 * else joins.
 */
function joinStints(byDate: ReadonlyMap<string, WorkTimeDay>): RestInterval[][] {
  const intervals: RestInterval[] = []
  for (const [date, wt] of byDate) {
    for (const iv of wt.intervals ?? []) {
      const startSecond = parseClockSeconds(iv.start)
      const endSecond = parseClockSeconds(iv.end)
      if (startSecond === null || endSecond === null || endSecond <= startSecond) continue
      intervals.push({
        date,
        startSecond,
        endSecond,
        start: toInstant(date, startSecond, false),
        end: toInstant(date, endSecond, true),
      })
    }
  }
  intervals.sort((a, b) => (a.date < b.date ? -1 : a.date > b.date ? 1 : a.startSecond - b.startSecond || a.endSecond - b.endSecond))

  const stints: RestInterval[][] = []
  // date -> the stint whose latest interval ends on that date at 23:59 or later
  const reachesMidnight = new Map<string, RestInterval[]>()
  for (const iv of intervals) {
    const joined = iv.startSecond === 0 ? reachesMidnight.get(addDays(iv.date, -1)) : undefined
    const stint = joined ?? []
    stint.push(iv)
    if (!joined) stints.push(stint)
    if (iv.endSecond >= LAST_CLOCK_SECOND) reachesMidnight.set(iv.date, stint)
  }
  return stints
}

/** The longest stretch of `[end - 24 h, end]` not covered by work (only the inside part of a rest counts). */
function longestRestSeconds(work: ReadonlyArray<{ start: number; end: number }>, end: number): number {
  const windowStart = end - SECONDS_PER_DAY
  let cursor = windowStart
  let best = 0
  for (const block of work) {
    if (block.end <= windowStart) continue
    if (block.start >= end) break
    best = Math.max(best, Math.max(block.start, windowStart) - cursor)
    cursor = Math.max(cursor, Math.min(block.end, end))
  }
  return Math.max(best, end - cursor)
}

/** A judged work end: its day, how it was typed, and what was judged. */
interface JudgedEnd {
  date: string
  endsAt: string
  end: number
  restSeconds: number
  /** The dates of the stint's intervals that the judgement covers. */
  stintDates: Set<string>
}

/**
 * R6 (trigger ii) — the minimum-rest rule as the authority tests it, client-side and WARNING-ONLY:
 * the instant warning on unsaved edits, while the rule engine stays the authority and runs the same
 * algorithm, which the shared scenario table (`rest-parity-scenarios.json`, `restParity.test.ts`
 * and the engine's `RestParityTableTests`) keeps honest.
 *
 * At the end of each stint of work (intervals joined at midnight: Skema cannot type 24:00, so a
 * night shift is 22:00-23:59 plus 00:00-06:00), look 24 ELAPSED hours back in Europe/Copenhagen
 * (never the browser's zone): the longest unbroken rest in that window, in whole seconds, must be
 * at least the minimum served for the work end's own date (`minimumRestHours`). Unregistered time is rest; overlapping work is one block; work
 * typed inside March's missing hour has no length but its end is still judged. A finding is dated
 * the day its work ends; a day with several failing ends gets the lowest value (the earliest end on
 * a tie). A stint running past the open date's month is also judged as ending at 24:00 on the
 * month's last day, as that month sees it, and in full. Each judged end is compared with the
 * minimum the server serves for its own date (RR-7); a date with no served value (null, or outside
 * the served span) is not judged: the screen holds no fixed minimum and the server stays the
 * authority. The screen does not apply the engine's voluntary-unsocial-hours exemption or its
 * derogation severity; the table proves the rest computation only (with every day's minimum 11).
 *
 * For the open `date`, returns each finding dated `date`, whose judged stint has an interval on
 * `date`, or whose 24-hour window holds work on `date` (ordered by date, then end), or null when
 * there is none. Throws `RestZoneUnavailableError` when the runtime has no Europe/Copenhagen data.
 */
export function analyzeRestPeriods(
  monthWorkTime: readonly WorkTimeDay[],
  boundaryWorkTime: readonly WorkTimeDay[] | undefined,
  date: string,
  minimumRestHours: (date: string) => number | null,
): RestPeriodWarning[] | null {
  const byDate = new Map<string, WorkTimeDay>()
  for (const wt of boundaryWorkTime ?? []) byDate.set(wt.date, wt)
  for (const wt of monthWorkTime) byDate.set(wt.date, wt) // month entries win

  const stints = joinStints(byDate)
  const allIntervals = stints.flat()
  // Work as elapsed time: intervals with a length, merged into blocks.
  const work: Array<{ start: number; end: number }> = []
  for (const iv of [...allIntervals].filter((x) => x.end > x.start).sort((a, b) => a.start - b.start)) {
    const last = work[work.length - 1]
    if (last && iv.start <= last.end) last.end = Math.max(last.end, iv.end)
    else work.push({ start: iv.start, end: iv.end })
  }

  const monthEnd = lastDayOfMonth(date)
  const judged: JudgedEnd[] = []
  for (const stint of stints) {
    // The stint's latest end (the first of equal ones), dated by the interval that carries it.
    const carrier = stint.reduce((a, b) => (b.end > a.end ? b : a))
    judged.push({
      date: carrier.date,
      endsAt: clockText(carrier.endSecond),
      end: carrier.end,
      restSeconds: longestRestSeconds(work, carrier.end),
      stintDates: new Set(stint.map((iv) => iv.date)),
    })
    if (carrier.date > monthEnd && stint[0].date <= monthEnd) {
      const cutCarrier = stint.filter((iv) => iv.date === monthEnd).reduce((a, b) => (b.endSecond > a.endSecond ? b : a))
      const cutEnd = toInstant(monthEnd, LAST_CLOCK_SECOND, true)
      judged.push({
        date: monthEnd,
        endsAt: clockText(cutCarrier.endSecond),
        end: cutEnd,
        restSeconds: longestRestSeconds(work, cutEnd),
        stintDates: new Set(stint.filter((iv) => iv.date <= monthEnd).map((iv) => iv.date)),
      })
    }
  }

  // One finding per day: the lowest value, the earliest end on a tie.
  const perDay = new Map<string, JudgedEnd & { minimumHours: number }>()
  for (const j of judged) {
    const minimum = minimumRestHours(j.date)
    if (minimum === null || j.restSeconds >= minimum * 3600) continue
    const kept = perDay.get(j.date)
    if (!kept || j.restSeconds < kept.restSeconds || (j.restSeconds === kept.restSeconds && j.end < kept.end)) {
      perDay.set(j.date, { ...j, minimumHours: minimum })
    }
  }

  const shown = [...perDay.values()]
    .filter(
      (j) =>
        j.date === date ||
        j.stintDates.has(date) ||
        allIntervals.some((iv) => iv.date === date && iv.start < j.end && iv.end > j.end - SECONDS_PER_DAY && iv.end > iv.start),
    )
    .sort((a, b) => (a.date < b.date ? -1 : a.date > b.date ? 1 : a.end - b.end))
  return shown.length > 0 ? shown.map((j) => ({ date: j.date, endsAt: j.endsAt, restSeconds: j.restSeconds, minimumHours: j.minimumHours })) : null
}

/**
 * A rest as shown: hours to one decimal, ROUNDED DOWN once from the unrounded seconds (tenths of an
 * hour are 360 s), as the server shows it, so a breach never shows the minimum itself (10 h 59 min
 * is 10,9). The verdict itself is decided on the unrounded `restSeconds`.
 */
export function restDisplayHours(restSeconds: number): number {
  return Math.floor(restSeconds / 360) / 10
}

// ════════════════════════════════════════════════════════════════════════════
// S72 Step-7a fix-forward (B1 + W1) — the R3/R12 row basis and the R2 diff
// arithmetic each get ONE pure owner here, consumed by SkemaPage,
// ApprovalDetailPanel, SkemaGrid and useBalanceSummary.
// ════════════════════════════════════════════════════════════════════════════

/** S120 — the tolerant structural input for `deriveSkemaRowBasis`: the spec
    `SkemaMonthData` is assignable, and so are the pre-7201 fallback shapes the
    function has always handled (no `catalogs`, flag-less absence-type rows) —
    the tolerance that was previously encoded via the hand-written type's
    optional members now lives HERE instead of lying on the wire type. */
export interface SkemaRowBasisInput {
  projects?: readonly { projectCode: string; projectName: string }[]
  absenceTypes?: readonly { type: string; label: string; fullDayOnly?: boolean }[]
  entries?: readonly { projectCode: string | null }[]
  absences?: readonly { absenceType: string }[]
  catalogs?: {
    projects: readonly { projectCode: string; projectName: string }[]
    absenceTypes: readonly { type: string; label: string; fullDayOnly?: boolean }[]
  }
}

/** The R3/R12 ARITHMETIC/row basis derived from a served month (Step-7a B1). */
export interface SkemaRowBasis {
  /** ALL rows the arithmetic spans (projects first, then absences), render-ready
      for the no-preferences (R12 full-record) surfaces. */
  rows: SkemaRow[]
  /** ALL project keys in the basis (R3 — visibility-independent). */
  projectKeys: ReadonlySet<string>
  /** ALL absence-type keys in the basis (R3). */
  absenceKeys: ReadonlySet<string>
}

/**
 * S72 Step-7a B1 — R3/R12: the arithmetic/row basis is the UNION of the full
 * served `catalogs` and every key present in the month's served
 * `entries`/`absences`. The legacy `projects`/`absenceTypes` fields are the
 * VISIBLE selection for configured users (container-aware since 7201) and must
 * NEVER be the arithmetic basis on their own — hidden rows carrying hours would
 * vanish from I alt / remainder / panel-Resterende / gate mirroring. They are
 * folded in only as the pre-7201 fallback (no `catalogs` served) and as a belt.
 * Keys present in the served data but absent from every catalog (deactivated
 * projects with historical hours) are labeled by their code. RENDERING
 * visibility stays driven by `rowPreferences` — the grid filters rendering only.
 */
export function deriveSkemaRowBasis(data: SkemaRowBasisInput): SkemaRowBasis {
  const projectRows: SkemaRow[] = []
  const projectKeys = new Set<string>()
  const addProject = (key: string, label: string) => {
    if (projectKeys.has(key)) return
    projectKeys.add(key)
    projectRows.push({ type: 'project', key, label })
  }
  for (const p of data.catalogs?.projects ?? []) addProject(p.projectCode, p.projectName)
  for (const p of data.projects ?? []) addProject(p.projectCode, p.projectName)
  // Deactivated projects with historical hours: absent from every catalog —
  // they still carry served hours, so they enter the basis labeled by code.
  // S120 — the spec revealed `entries[].projectCode` NULLABLE (mapped from the
  // nullable time-entry taskId); the degenerate null key normalizes to '' HERE
  // and at the page's cell-map build (SkemaPage) — the SAME key at both sites,
  // so the day/total arithmetic still spans those hours.
  for (const e of data.entries ?? []) addProject(e.projectCode ?? '', e.projectCode ?? '')

  const absenceRows: SkemaRow[] = []
  const absenceKeys = new Set<string>()
  // S73 / TASK-7302 — the served full-day-only flag threads onto the absence row
  // (R3/R5): true → an entry SNAPS to the day's consumption basis + the "hele
  // dage" note renders. Sourced from the served absence-type DTOs (catalogs first,
  // then the visible-selection field). dedup keeps the FIRST-seen flag.
  const addAbsence = (key: string, label: string, fullDayOnly?: boolean) => {
    if (absenceKeys.has(key)) return
    absenceKeys.add(key)
    // Only attach the flag when TRUE — the emitted row shape stays byte-identical
    // to the pre-S73 contract for ordinary types (the S72 deriveSkemaRowBasis
    // pins toEqual exact objects). `undefined` reads falsy at the snap/note sites.
    absenceRows.push(
      fullDayOnly ? { type: 'absence', key, label, fullDayOnly: true } : { type: 'absence', key, label },
    )
  }
  for (const a of data.catalogs?.absenceTypes ?? []) addAbsence(a.type, a.label, a.fullDayOnly)
  for (const a of data.absenceTypes ?? []) addAbsence(a.type, a.label, a.fullDayOnly)
  // Served-history rows absent from every catalog: no DTO carries the flag → false.
  for (const a of data.absences ?? []) addAbsence(a.absenceType, a.absenceType)

  return { rows: [...projectRows, ...absenceRows], projectKeys, absenceKeys }
}

/** The two types that take a day's whole room, by code (owner ruling D-A) — never the served
    per-type `fullDayOnly` flag: a type flagged only in configuration keeps stored-hours behaviour,
    as in payroll. */
const WHOLE_DAY_ABSENCE_TYPES: readonly string[] = ['CARE_DAY', 'SENIOR_DAY']

/** Unpaid leave: the one code payroll's allocation places after the whole-day codes (DayAllocation's
    reduction class). */
const UNPAID_LEAVE = 'LEAVE_WITHOUT_PAY'

/**
 * True when a CARE_DAY or SENIOR_DAY cell and an unpaid-leave cell are both above 0 on the day. The
 * whole-day code takes all the room the paid codes leave, so payroll allocates the unpaid leave nothing
 * and the save refuses it (the day bound's allocation check, R-5a-142), even when the stored hours fit
 * the room. It is the only mix that check adds: the paid codes come before the whole-day codes, so only
 * unpaid leave is clipped by them (R-5a-144 item 1).
 */
export function unpaidLeaveCrowdedOut(cellValues: ReadonlyMap<string, number>, dateKey: string): boolean {
  return (
    (cellValues.get(`${UNPAID_LEAVE}:${dateKey}`) ?? 0) > 0 &&
    WHOLE_DAY_ABSENCE_TYPES.some((t) => (cellValues.get(`${t}:${dateKey}`) ?? 0) > 0)
  )
}

/** Inputs for the R2 month diff arithmetic (W1 — the ONE computation). */
export interface MonthDiffInputs {
  year: number
  month: number
  /** All cells, keyed `${rowKey}:${YYYY-MM-DD}` — the grid's `cellValues` basis. */
  cellValues: ReadonlyMap<string, number>
  /** ALL served project keys (R3 — visibility-independent; deriveSkemaRowBasis). */
  projectKeys: ReadonlySet<string>
  /** ALL served absence-type keys (R3). */
  absenceKeys: ReadonlySet<string>
  workIntervals: ReadonlyMap<string, readonly WorkTimeInterval[]>
  /** Served per-day norm (`dailyNorm`): 0 on a weekend day and on a weekday public holiday; null
      where no dated profile covers a working day (the day is skipped, R1). */
  dailyNorm: ReadonlyMap<string, number | null>
  /** The served day rows (`days[]`), keyed by date: planned hours, closure, the paid custom's own
      hours, flex membership and the daily flex credit cap. A day with no row, or with planned hours null, has an unknown
      room and gets no difference (never a guessed one). */
  days: ReadonlyMap<string, SkemaDayRow>
  /** The blank weekdays a sent month was accepted with (`approval.blankWeekdays`, as served): each
      shows its ordinary difference, though nothing is registered. The client never works them out. */
  blankDays?: ReadonlySet<string>
}

/** One day's difference and whether it counts toward the flex total (r3.1 P-3, C3-R4). */
export interface DayDiff {
  /** worked + the custom's credit + the absence the day has room for − served norm, 2 decimals. */
  diff: number
  /** The served flex membership of the day (`onFlexScheme`): false = shown, marked not flex, and
      left out of the flex total. */
  flex: boolean
}

/**
 * A day's room for paid absence (ADR-043 D2, D9; r3.1 P-3, C3-R3): the paid customary day is the
 * day's first claimant and is credited min(its own hours, max(0, planned − worked)); the absences
 * share what is left. `worked` is the day's worked hours at 2 decimals. A custom whose hours are
 * unknown (null, W2d-4) claims 0, as in the save's bound and payroll's allocation.
 */
export function dayRoom(planned: number, worked: number, customHours: number | null): { customCredit: number; room: number } {
  const roomBeforeCustom = Math.max(0, round2(planned - worked))
  const customCredit = Math.min(customHours ?? 0, roomBeforeCustom)
  return { customCredit, room: round2(roomBeforeCustom - customCredit) }
}

/** The paid custom's own served hours on a day: 0 when none counts (a closure day claims nothing). */
function customHoursOf(day: SkemaDayRow): number | null {
  return day.customaryDay ? day.customaryDayHours : 0
}

function monthDateKeys(year: number, month: number): string[] {
  const keys: string[] = []
  const daysInMonth = new Date(year, month, 0).getDate()
  for (let d = 1; d <= daysInMonth; d++) {
    keys.push(`${year}-${String(month).padStart(2, '0')}-${String(d).padStart(2, '0')}`)
  }
  return keys
}

/** A served period carries `invalid` when the server cannot read it; it counts 0 hours. */
export type ServedInterval = WorkTimeInterval & { invalid?: components['schemas']['StatsTid.Backend.Api.Contracts.SkemaWorkIntervalRow']['invalid'] }

export function readableIntervals<T extends ServedInterval>(intervals: readonly T[] | undefined): T[] {
  return (intervals ?? []).filter((iv) => !iv.invalid)
}

/** The day's worked hours from its clock periods, rounded once to 2 decimals (R2). */
function workedOn(inputs: Pick<MonthDiffInputs, 'workIntervals'>, dateKey: string): number {
  const intervals = readableIntervals(inputs.workIntervals.get(dateKey))
  return periodsTotalHours(intervals.map((iv) => ({ from: iv.start, to: iv.end })))
}

/** One day's cells as the arithmetic reads them, each sum at 2 decimals: the absence cells, whether a
    CARE_DAY or SENIOR_DAY cell is above 0, and the project cells. */
export interface DayCells {
  absence: number
  wholeDay: boolean
  allocated: number
}

/** The day's `DayCells` over all served absence and project keys (R3: visibility-independent). */
export function dayCellsOf(
  cellValues: ReadonlyMap<string, number>,
  absenceKeys: ReadonlySet<string>,
  projectKeys: ReadonlySet<string>,
  dateKey: string,
): DayCells {
  let absence = 0
  for (const key of absenceKeys) absence += cellValues.get(`${key}:${dateKey}`) ?? 0
  let allocated = 0
  for (const key of projectKeys) allocated += cellValues.get(`${key}:${dateKey}`) ?? 0
  return {
    absence: round2(absence),
    wholeDay: WHOLE_DAY_ABSENCE_TYPES.some((t) => (cellValues.get(`${t}:${dateKey}`) ?? 0) > 0),
    allocated: round2(allocated),
  }
}

/** True when the day's paid customary day has known hours that fill its planned hours
    (`customaryDayHours ≥ plannedHours > 0`): payroll settles such a day with nothing typed, so the
    screen shows it (R-5a-144 item 2). The send check counts the same day as covered since TASK-15051
    (C-1), so the screen and the send agree. */
function customFillsDay(day: SkemaDayRow): boolean {
  return (
    day.customaryDay &&
    day.customaryDayHours !== null &&
    day.plannedHours !== null &&
    day.plannedHours > 0 &&
    day.customaryDayHours >= day.plannedHours
  )
}

/**
 * The worked hours a day counts toward flex: on a flex-scheme day whose served daily flex credit cap is
 * a number, at most the cap; otherwise all of them (a day off the scheme is not capped, and a null cap
 * is no cap). This is payroll's rule (FlexBalanceRule; ADR-043 D6; R-5a-144 item 3). The cap touches only
 * this term: the custom's credit and the absence room read the uncapped worked hours, as payroll's
 * allocation does.
 */
export function flexCountedWorked(day: SkemaDayRow, worked: number): number {
  const cap = day.flexDailyCreditCapHours
  return day.onFlexScheme && cap !== null ? Math.min(worked, cap) : worked
}

/**
 * The one-day form of R2's arithmetic (r3.1 P-3), payroll's day (FlexBalanceRule over DayAllocation):
 * the worked hours counted toward flex (`flexCountedWorked`, the daily cap) + the paid custom's credit
 * + the absence the day has room for − the served norm. The custom is credited first, from the work on
 * screen (`dayRoom`, uncapped worked), so typing stays live; the absences then count for at most the
 * room left, and a CARE_DAY or SENIOR_DAY cell takes all of it (DayAllocation, ADR-043 D2). A public
 * holiday's served norm of 0 needs no special case. Null (blank) when the norm or the planned hours are
 * unknown, or when the day carries no registration at all (no work time, absence or allocation),
 * except three days that count empty: a closure day (−norm, the debit payroll records), a day
 * whose paid custom fills the planned hours (its credit − norm) and a blank weekday the month was
 * sent with (`acceptedBlank`). The day carries its flex membership.
 * `computeDayDiffs` calls it for every day and the day panel for the open day, so both show one figure.
 */
export function computeDayDiff(
  norm: number | null | undefined,
  day: SkemaDayRow | undefined,
  worked: number,
  cells: DayCells,
  acceptedBlank = false,
): DayDiff | null {
  const planned = day?.plannedHours
  if (norm === null || norm === undefined || day === undefined || planned === null || planned === undefined) return null
  const { customCredit, room } = dayRoom(planned, worked, customHoursOf(day))
  const credited = cells.wholeDay ? room : Math.min(cells.absence, room)
  if (!acceptedBlank && !day.closureDay && !customFillsDay(day) && worked === 0 && cells.absence === 0 && cells.allocated === 0) return null
  return { diff: round2(flexCountedWorked(day, worked) + customCredit + credited - norm), flex: day.onFlexScheme }
}

/**
 * R2's single computation owner over a month: `computeDayDiff` for each day, from the cells and work
 * intervals on screen. A blank day is absent from the result. The grid's Diff row, its trailing total
 * and the Flex card's "Denne måned" (useBalanceSummary.computeMonthFlexDelta) all read this.
 */
export function computeDayDiffs(inputs: MonthDiffInputs): Map<string, DayDiff> {
  const diffs = new Map<string, DayDiff>()
  for (const dateKey of monthDateKeys(inputs.year, inputs.month)) {
    const dayDiff = computeDayDiff(
      inputs.dailyNorm.get(dateKey),
      inputs.days.get(dateKey),
      workedOn(inputs, dateKey),
      dayCellsOf(inputs.cellValues, inputs.absenceKeys, inputs.projectKeys, dateKey),
      inputs.blankDays?.has(dateKey),
    )
    if (dayDiff) diffs.set(dateKey, dayDiff)
  }
  return diffs
}

/**
 * The paid customary day's live credit on each day that carries one (r3.1 P-3, C3-R3), the figure
 * `computeDayDiffs` adds to the day: min(its served own hours, max(0, planned − worked)) from the
 * work on screen, so it rises when work is cleared. Null when its hours or the day's planned hours
 * are unknown (W2d-4; no dated profile): the day gets no credit. Days without a paid custom are
 * absent.
 */
export function computeCustomCredits(inputs: Pick<MonthDiffInputs, 'year' | 'month' | 'workIntervals' | 'days'>): Map<string, number | null> {
  const credits = new Map<string, number | null>()
  for (const dateKey of monthDateKeys(inputs.year, inputs.month)) {
    const day = inputs.days.get(dateKey)
    if (!day?.customaryDay) continue
    if (day.plannedHours === null || day.customaryDayHours === null) {
      credits.set(dateKey, null)
      continue
    }
    credits.set(dateKey, dayRoom(day.plannedHours, workedOn(inputs, dateKey), day.customaryDayHours).customCredit)
  }
  return credits
}

/** True when every served day of the month is off the flex scheme (C3-R4: "Ikke på flexordning"). */
export function isMonthOffFlexScheme(days: ReadonlyMap<string, SkemaDayRow>): boolean {
  if (days.size === 0) return false
  for (const day of days.values()) if (day.onFlexScheme) return false
  return true
}

/** A day's interval set as sorted [start, end] seconds, so "08:00" and "08:00:00" compare equal. */
function intervalSignature(intervals: readonly WorkTimeInterval[] | undefined): string {
  return (intervals ?? [])
    .map((iv) => `${parseClockSeconds(iv.start)}-${parseClockSeconds(iv.end)}`)
    .sort()
    .join(',')
}

/** A day's non-zero cells, sorted. */
function cellSignature(cells: ReadonlyMap<string, number>, dateKey: string): string {
  const parts: string[] = []
  for (const [key, value] of cells) {
    if (value !== 0 && key.endsWith(`:${dateKey}`)) parts.push(`${key}=${value}`)
  }
  return parts.sort().join(',')
}

/**
 * DV-9 (r3.1 P-3, C3-R3; R-5a-144 item 5): the served credited hours of each SAVED absence row whose
 * credited figure differs from its stored hours, keyed `${absenceType}:${date}` as the grid's cells.
 * Below: the day's room clips the row. Above: a kept whole-day row covers all of the day's room (a care
 * day stored 3,7 on a day now planned 7,4 counts 7,4). A row is listed only while the day's cells and
 * work intervals on screen equal the served ones: the served figure was computed for the served day, so
 * an unsaved edit of the day hides it. A row served with no credited figure (null: no dated profile) is
 * never listed.
 */
export function creditedRowMarks(
  absences: readonly { date: string; absenceType: string; hours: number; creditedHours: number | null }[],
  served: { cells: ReadonlyMap<string, number>; workIntervals: ReadonlyMap<string, readonly WorkTimeInterval[]> },
  onScreen: { cells: ReadonlyMap<string, number>; workIntervals: ReadonlyMap<string, readonly WorkTimeInterval[]> },
): Map<string, number> {
  const marks = new Map<string, number>()
  const unchanged = new Map<string, boolean>()
  for (const a of absences) {
    if (typeof a.creditedHours !== 'number' || round2(a.creditedHours) === round2(a.hours)) continue
    let same = unchanged.get(a.date)
    if (same === undefined) {
      same =
        cellSignature(served.cells, a.date) === cellSignature(onScreen.cells, a.date) &&
        intervalSignature(served.workIntervals.get(a.date)) === intervalSignature(onScreen.workIntervals.get(a.date))
      unchanged.set(a.date, same)
    }
    if (same) marks.set(`${a.absenceType}:${a.date}`, a.creditedHours)
  }
  return marks
}

/** The one flex total (r3.1 P-3, C3-R4): the grid's trailing Diff total and the Flex card's
    "Denne måned" both read it. Σ of the rendered per-day differences of the days ON the flex scheme
    (blank days contribute nothing; a day off the scheme keeps its difference in the grid but not
    here), 2 decimals. So the grid's total is not the sum of every visible cell in a month with days
    off the scheme, and a wholly off month totals 0. */
export function computeMonthDiffTotal(diffs: ReadonlyMap<string, DayDiff>): number {
  let sum = 0
  for (const d of diffs.values()) if (d.flex) sum += d.diff
  return round2(sum)
}
