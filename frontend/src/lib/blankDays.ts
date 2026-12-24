// The send command's 422 for blank weekdays (plan PLAN-s154 contracts K1 and K6).

const REASONS = ['no-employment-record', 'no-agreement-configuration', 'no-office-hours', 'ahead'] as const

export type BlankDayReason = (typeof REASONS)[number]
export interface BlankDay { date: string; canAccept: boolean; reason: BlankDayReason | null }
export interface BlankDaysRefusal { blankDays: BlankDay[]; hoursUnderNorm: number | null }

const isObject = (v: unknown): v is Record<string, unknown> => typeof v === 'object' && v !== null

// The day must exist: `Date` reads 30 February as 2 March and cannot read month 13.
function isDay(v: unknown): boolean {
  if (typeof v !== 'string' || !/^\d{4}-\d{2}-\d{2}$/.test(v)) return false
  const time = Date.parse(`${v}T00:00:00Z`)
  return !Number.isNaN(time) && new Date(time).toISOString().startsWith(v)
}

/** "3., 4. og 5.": the items of a Danish list of days. */
export function listed(days: string[]): string {
  return days.length < 2 ? days.join('') : `${days.slice(0, -1).join(', ')} og ${days[days.length - 1]}`
}

// A day that cannot be accepted always says why, with a reason this client has words for.
function isBlankDay(v: unknown): v is BlankDay {
  if (!isObject(v) || !isDay(v.date)) return false
  if (v.canAccept === true) return v.reason === null
  return v.canAccept === false && (REASONS as readonly unknown[]).includes(v.reason)
}

/** `rawError` is the client's raw answer text (`result.error`). Null when it is not a blank-day refusal; never throws. */
export function parseBlankDaysRefusal(status: number, rawError: string): BlankDaysRefusal | null {
  if (status !== 422) return null
  let body: unknown
  try {
    body = JSON.parse(rawError)
  } catch {
    return null
  }
  if (!isObject(body) || body.kind !== 'coverage') return null
  const { blankDays, hoursUnderNorm } = body
  if (!Array.isArray(blankDays) || blankDays.length === 0 || !blankDays.every(isBlankDay)) return null
  if (hoursUnderNorm !== null && typeof hoursUnderNorm !== 'number') return null
  return { blankDays, hoursUnderNorm }
}
