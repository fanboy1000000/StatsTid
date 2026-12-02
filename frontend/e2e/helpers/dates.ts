import { copenhagenToday } from '../../src/lib/copenhagenDate'

/**
 * SPRINT-82 task 8202 (R4 + the re-run-tolerance nonce) — the shared date/nonce
 * helper for the mutating journeys (Skema registration + approval).
 *
 * The running stack uses the REAL clock (TimeProvider.System; approval "today" =
 * `CopenhagenBusinessDate.Today(timeProvider)` — the Europe/Copenhagen calendar day,
 * not UTC) — there is NO FixedTimeProvider here (unlike the vitest tier). Date-fragile
 * flows flaked S77/S78, so the journeys compute every target at RUNTIME and
 * deliberately AVOID boundary days (month-end, year-end, weekends). Nothing is
 * hardcoded.
 *
 * S143 / TASK-14305 — the "current month" these journeys navigate FROM must be the
 * SAME calendar the app itself opens on. TASK-14303 moved that from the browser's UTC
 * clock to the server-confirmed Europe/Copenhagen business day
 * (`useCalendarToday()` / `CopenhagenBusinessDate.Today`); this helper now derives its
 * base month from `copenhagenToday()` (the frontend's own Copenhagen-day function —
 * dependency-free, importable straight from `src/lib` past `tsconfig.e2e.json`'s
 * `include` list, since `tsc` follows imports) rather than `Date#getUTCMonth()`. Near
 * a month boundary the two calendars can name a different "current month" (Copenhagen
 * is 1–2 hours ahead of UTC), so this is not cosmetic: a UTC base could pick a target
 * month the app itself considers one month further along, an INTERMITTENT failure that
 * only reproduces near midnight UTC and looks exactly like the flake this file's
 * boundary-avoidance already guards against.
 *
 * Re-run tolerance: each run derives a per-run nonce from Date.now(); the nonce
 * selects a UNIQUE future month within a bounded forward window. Two consecutive
 * runs therefore target DIFFERENT months, so a re-run can never:
 *   • collide with a period a prior run left on the same (employee, month) —
 *     `approval_periods` is unique on (employee_id, period_start, period_end)
 *     (init.sql:892) and the send command refuses any source state outside
 *     {DRAFT, SUBMITTED, REJECTED},
 *   • go green-but-weak against state a prior run left in the persistent local
 *     Postgres volume.
 *
 * The bounded window keeps the month-nav (one "Naeste" click per month, internal
 * state) to a deterministic, small click count on the one surface that still has no
 * month URL param — the leader Teamoversigt (driven to a LABEL, not a click count; see
 * `stepTeamOversigtTo` in approval.spec.ts). The employee Skema page DOES take
 * `?year=&month=` (the Årsoversigt drill-in), so both mutating journeys navigate it
 * directly by URL — neither counts clicks there any more (S143 removed the last one).
 *
 * S127 / TASK-12709 — the nonce is a first line of defence, not the whole story:
 * `slot = (nonce + offset) % 18` recycles, so approval.spec.ts walks forward from
 * its nonce month until it finds one no prior run has already consumed. That walk
 * is what `monthWeekdays` + `targetMonth` feed.
 */

/** How far ahead the nonce window reaches, in months. A run picks one slot in
 *  [1, MONTH_WINDOW]. This is the skema-registration journey's half of the two
 *  specs' DISJOINT windows — see approval.spec.ts's MONTH_WINDOW_START, which starts
 *  its own window immediately past this one so the two mutating journeys, run in
 *  parallel against the same employee, never target the same month. */
const MONTH_WINDOW = 18

export interface TargetMonth {
  /** Four-digit calendar year (Europe/Copenhagen — the calendar the app itself opens on). */
  year: number
  /** 1-based calendar month (Europe/Copenhagen). */
  month: number
}

/** A per-run nonce derived from the wall clock. Distinct on every run (down to
 *  the second), so re-runs rotate onto a fresh month. */
export function runNonce(): number {
  return Math.floor(Date.now() / 1000)
}

/**
 * Resolve the journey's UNIQUE target month: a month `slot` (1..MONTH_WINDOW)
 * forward of the current Europe/Copenhagen month — the same calendar the app itself
 * opens on (S143) — where `slot` is the per-run nonce rotated by an optional
 * `offset`. Pure function of (nonce, offset, "now") — deterministic within a single
 * call.
 *
 * NOTE on the `offset` param (corrects an earlier over-claim): the two journeys
 * (skema-registration + approval) call `runNonce()` INDEPENDENTLY — each derives
 * its own per-spec wall-clock nonce — so passing distinct offsets does NOT
 * GUARANTEE distinct months (the two nonces can differ by any amount; `(nonceA+0)`
 * and `(nonceB+7)` may land on the same slot mod MONTH_WINDOW). Cross-spec
 * same-month is nonetheless benign — see the offset constants in each spec for the
 * real reason. The `offset` arg is only reliable WITHIN one spec, where the SAME
 * nonce is reused to carve out a second distinct slot.
 */
export function targetMonth(nonce: number, offset = 0): TargetMonth {
  const today = copenhagenToday() // yyyy-MM-dd, Europe/Copenhagen calendar day
  const baseYear = Number(today.slice(0, 4))
  const baseMonth0 = Number(today.slice(5, 7)) - 1 // 0-based

  // slot ∈ [1, MONTH_WINDOW] — never 0 (the current month may hold real data
  // or be a partial month near its own boundary).
  const slot = ((nonce + offset) % MONTH_WINDOW) + 1

  const totalMonths0 = baseMonth0 + slot
  const year = baseYear + Math.floor(totalMonths0 / 12)
  const month = (totalMonths0 % 12) + 1 // back to 1-based
  return { year, month }
}

/**
 * Pick a NON-boundary weekday inside the given month: a mid-month day that is
 * Monday–Friday, computed in UTC and never near the month edges. `which`
 * selects among the mid-month weekday candidates so two distinct, isolated
 * registrations can live in the SAME month on DIFFERENT days. Returns an ISO
 * `YYYY-MM-DD` string. (S127: the old "⇒ no submit-409" rationale went with the
 * retired `POST /api/approval/submit`; the remaining caller registers absences,
 * which are keyed by day, not by period.)
 */
export function nonBoundaryWeekday(year: number, month: number, which = 0): string {
  const candidates = midMonthWeekdays(year, month)
  // The 13-day band always contains ≥ 9 weekdays, so candidates is never empty.
  const day = candidates[((which % candidates.length) + candidates.length) % candidates.length]
  return isoDate(year, month, day)
}

/** The mid-month [10..22] weekday (Mon–Fri, UTC) candidates for a month. The band
 *  is well clear of the month-start/-end edges (R4) and always yields ≥ 9 days. */
function midMonthWeekdays(year: number, month: number): number[] {
  const candidates: number[] = []
  for (let day = 10; day <= 22; day++) {
    const dow = new Date(Date.UTC(year, month - 1, day)).getUTCDay() // 0=Sun..6=Sat
    if (dow !== 0 && dow !== 6) candidates.push(day)
  }
  return candidates
}

/**
 * A per-run, nonce-rotated weekday INDEX into a month's mid-month weekday band.
 * Combining this with the nonce's month rotation spreads each run across the full
 * (month × day) slot space (≈ 18 × 9 ≈ 160 slots), so consecutive re-runs land on
 * DIFFERENT days even when the bounded month window recycles — a re-run can never
 * collide with state a PRIOR run left on a recurring day.
 * `offset` lets one run carve out a second, distinct day in the same month.
 *
 * S127 — this used to cite `POST /api/approval/submit`'s existing-period guard
 * (`ApprovalEndpoints.cs:109`). That route is RETIRED (owner ruling R3) and the line
 * had drifted; the remaining caller (skema-registration) only needs "a fresh day",
 * which is what this function still delivers.
 */
export function nonceWeekdayIndex(nonce: number, year: number, month: number, offset = 0): number {
  const count = midMonthWeekdays(year, month).length
  return ((nonce + offset) % count + count) % count
}

/**
 * S127 / TASK-12709 — EVERY Mon–Fri day of the month, in calendar order, as ISO
 * `YYYY-MM-DD` strings.
 *
 * This is the day set the submit-time COVERAGE gate expects, deliberately taken as
 * a SUPERSET: the gate builds `expectedWorkdays` as weekdays MINUS the holidays in
 * `DanishCalendar` (ApprovalEndpoints, the coverage block of the send command; S150,
 * the old table is dropped), so registering on a holiday too is harmless — coverage asks that
 * every expected workday carries a registration, never that no other day does. The
 * converse would matter and does not arise here: a day this helper SKIPS while the
 * gate expects it would fail the send, and the only days skipped are Saturdays and
 * Sundays, which the gate skips first. `DanishHolidays` (the demo generator) records
 * the same drift direction for the same reason.
 *
 * Weekday resolution is UTC-based, but the calendar date is what carries: the grid
 * derives its own day keys from LOCAL `new Date(year, month-1, d)` and the backend
 * from `DateOnly`, and all three agree on which weekday a given calendar date is.
 *
 * NOTE (deleted sibling): `rotatedWeekdays` lived here until S127. It served the old
 * approval journey's single-day fixture, walking mid-month days until one was free —
 * and that single-day period is precisely the defect S127 closed (period identity is
 * the exact date tuple, but the manager's overview resolves by overlap). Its last
 * caller went with it, so it went too rather than sit as a dead export.
 */
export function monthWeekdays(year: number, month: number): string[] {
  const daysInMonth = new Date(Date.UTC(year, month, 0)).getUTCDate()
  const out: string[] = []
  for (let day = 1; day <= daysInMonth; day++) {
    const dow = new Date(Date.UTC(year, month - 1, day)).getUTCDay() // 0=Sun..6=Sat
    if (dow === 0 || dow === 6) continue
    out.push(isoDate(year, month, day))
  }
  return out
}

/** Add `delta` whole months to a (year, 1-based month) pair. */
export function addMonths(year: number, month: number, delta: number): { year: number; month: number } {
  const total = year * 12 + (month - 1) + delta
  return { year: Math.floor(total / 12), month: (total % 12) + 1 }
}

/** Format a (year, 1-based month, day) tuple as a zero-padded ISO date string. */
export function isoDate(year: number, month: number, day: number): string {
  const mm = String(month).padStart(2, '0')
  const dd = String(day).padStart(2, '0')
  return `${year}-${mm}-${dd}`
}
