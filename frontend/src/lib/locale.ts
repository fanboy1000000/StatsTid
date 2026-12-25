export const DANISH_MONTHS = [
  'Januar', 'Februar', 'Marts', 'April', 'Maj', 'Juni',
  'Juli', 'August', 'September', 'Oktober', 'November', 'December',
]

export function formatMonthLabel(year: number, month: number): string {
  return `${DANISH_MONTHS[month - 1]} ${year}`
}

/** "1. november 2025" — the §21 tile's window-closed state ("Åbner …") reads
    better as a spelled-out date than the raw `YYYY-MM-DD` the response
    carries in `windowOpensOn`. Formatted in UTC explicitly — a plain `date`
    string parsed as UTC midnight and then rendered in a viewer's LOCAL
    timezone can roll back a day (e.g. any timezone behind UTC), which would
    make this text non-deterministic across machines. */
export function formatDaLongDate(iso: string): string {
  try {
    return new Date(`${iso}T00:00:00Z`).toLocaleDateString('da-DK', {
      day: 'numeric', month: 'long', year: 'numeric', timeZone: 'UTC',
    })
  } catch {
    return iso
  }
}

/** "2026-09-30" -> "30. september", read from the string so no time zone can move the day.
 * Returns null for anything that is not a well-formed `YYYY-MM-DD`. */
export function formatDaDayMonth(iso: string | null | undefined): string | null {
  const m = typeof iso === 'string' ? /^\d{4}-(\d{2})-(\d{2})$/.exec(iso) : null
  if (!m) return null
  const month = Number(m[1])
  const day = Number(m[2])
  if (month < 1 || month > 12 || day < 1 || day > 31) return null
  return `${day}. ${DANISH_MONTHS[month - 1].toLowerCase()}`
}

/** A vacation debt's days: two decimals, as stored, without a zero at the end ("2,92", "4,6", "2"). */
export function formatOwedFigure(days: number): string {
  return formatDanishNumber(days, 2).replace(/(,\d)0$/, '$1')
}

/** The vacation year that starts in September of `year`: 2025 -> "2025/26". */
export function formatVacationYear(year: number): string {
  return `${year}/${String((year + 1) % 100).padStart(2, '0')}`
}

/** "2026-11-05" -> "05-11-2026", read from the string so no time zone can move the day. */
export function formatDaNumericDate(iso: string): string {
  return iso.split('-').reverse().join('-')
}

/** S146 / TASK-14608 — shared empty-state text for a flex balance with no settled (paid) month. */
export const NO_SETTLED_MONTH = 'ingen afregnet måned'

/**
 * Server month "2026-09" -> "september 2026" (lower-case, as in running Danish text).
 * Returns null for null or anything that is not a well-formed `YYYY-MM` with month 1–12;
 * never throws, so callers fail closed (empty state / dash) on a contract slip.
 */
export function formatYearMonthWord(ym: string | null | undefined): string | null {
  if (typeof ym !== 'string') return null
  const m = /^(\d{4})-(\d{2})$/.exec(ym)
  if (!m) return null
  const month = Number(m[2])
  if (month < 1 || month > 12) return null
  return `${DANISH_MONTHS[month - 1].toLowerCase()} ${m[1]}`
}

/** A typed hours text, read whole: `hours` (null = empty) or the Danish reason it cannot be read. */
export type HoursReading = { ok: true; hours: number | null } | { ok: false; message: string }

const UNREADABLE_HOURS_MESSAGE = 'Skriv timer som 7,5 eller 7:30'

/**
 * The one reader of typed hours (QUAL-312): the whole text or nothing. `7,5`, `7.5` and `7:30`
 * are 7.5; `7:20` is 7.33, rounded as clock times are. A dot before two digits that could be
 * minutes (`7.30`) is refused, because it may mean 7,30 or 7:30 (owner ruling OQ-2). A trailing
 * separator (`7,`) reads as the whole number, so typing a decimal is not flagged half way.
 * A negative number is read; the fields refuse it with their own message. More than 24 hours is
 * refused here: the server stores a project cell of any positive size, so "730" would be kept.
 */
export function readHours(text: string): HoursReading {
  const s = text.trim()
  if (s === '') return { ok: true, hours: null }
  const clock = /^(-?)(\d+):([0-5]\d)$/.exec(s)
  if (clock) {
    const hours = Math.round((Number(clock[2]) + Number(clock[3]) / 60) * 100) / 100
    return withinADay(clock[1] ? -hours : hours)
  }
  const ambiguous = /^-?(\d*)\.([0-5]\d)$/.exec(s)
  if (ambiguous) {
    const h = ambiguous[1] || '0'
    const m = ambiguous[2]
    return { ok: false, message: `Skriv ${h},${m} eller ${h}:${m}` }
  }
  if (/^-?(\d+([.,]\d*)?|[.,]\d+)$/.test(s)) return withinADay(Number(s.replace(',', '.')))
  return { ok: false, message: UNREADABLE_HOURS_MESSAGE }
}

function withinADay(hours: number): HoursReading {
  return hours > 24 ? { ok: false, message: 'Et døgn har højst 24 timer' } : { ok: true, hours }
}

/** Format a number for display using a Danish decimal comma, trimming a trailing `,0`. */
export function formatDanishNumber(value: number, decimals = 1): string {
  const s = value.toFixed(decimals).replace('.', ',')
  // Trim trailing comma-zero(s) for clean integers (e.g. "7,0" -> "7")
  return s.replace(/,0+$/, '')
}
