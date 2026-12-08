import { test, expect, type Page } from '@playwright/test'
import { login } from './helpers/auth'
import { runNonce, targetMonth, nonBoundaryWeekday, nonceWeekdayIndex } from './helpers/dates'

/**
 * SPRINT-82 journey 2 (R2b): Skema absence registration → persists → visible
 * after a real reload.
 *
 * emp001 (AC / STY01) registers a Sygedag (SICK_DAY) absence on a runtime-derived
 * NON-boundary weekday (R4: mid-month, Mon–Fri, UTC, never an edge), the debounced
 * save POSTs to /api/skema/emp001/save, and the registration survives a full page
 * reload (server-truth, not an in-memory check).
 *
 * SICK_DAY is the robust absence type: always eligible for emp001/AC, not
 * fullDayOnly (no consumption-basis snap to reason about), partial-day legal.
 *
 * Re-run tolerance: the per-run nonce targets a UNIQUE future (month, day) slot, so
 * a re-run registers into a fresh slot and can never go green-but-weak against state
 * left in the persistent local Postgres volume. The approval journey runs in PARALLEL
 * against the SAME employee and locks the whole month it sends, so the two must not
 * share a month — S127 made that separation structural (see SKEMA_MONTH_OFFSET below).
 * The save-side lock is `ApprovalPeriodSaveLock.IsPeriodLockedForSave` (lifted out of
 * SkemaEndpoints in S128/TASK-12803), located by name: the line number this comment
 * used to carry (`:604`) had drifted onto the route registration.
 *
 * S143 / TASK-14305 — this spec used to reach its target month by CLICKING "Næste"
 * `forwardClicks` times from wherever the page opened, on the assumption "the app opens
 * on the month I computed `forwardClicks` from." TASK-14303 moved SkemaPage's own
 * "today" from the browser's UTC clock to the server-confirmed Europe/Copenhagen
 * business day, which broke that assumption near a month boundary: the click count was
 * computed for one calendar's current month while the page had already opened on the
 * other's. The failure was an integer, not a date — no amount of avoiding boundary DAYS
 * (R4, above) would have caught it, and it would have read as an ordinary intermittent
 * e2e flake near month-end, not a bug.
 *
 * The fix removes the click-counting rather than re-basing it: SkemaPage already accepts
 * `?year=&month=` on the URL (the Årsoversigt drill-in reads it the same way), so this
 * spec now navigates straight to the target month by URL, exactly like approval.spec.ts's
 * `openSkemaMonth`. That makes the journey correct regardless of which calendar the page
 * would otherwise have opened on — there is no "current month" left to disagree about.
 */

const ABSENCE_LABEL = 'Sygedag' // SICK_DAY — the cell aria-label is `${label} dag ${dayOfMonth}`
// A half-day SICK_DAY value (valid: SICK_DAY is not fullDayOnly, partial-day legal).
// Deliberately NOT the weekday norm (7,4): the empty absence cell's focus-prefill
// seeds the norm, so a distinct value guarantees our typed entry is a REAL change
// (a fresh onChange → a scheduled debounced save) instead of a no-op over the prefill.
const HOURS_DISPLAY = '3,7'

// Per-SPEC month offset. The skema + approval journeys both mutate emp001 and run in
// PARALLEL (Playwright runs files across workers).
//
// S127 / TASK-12709 — THE OLD SAFETY ARGUMENT HERE IS VOID AND WAS REPLACED. It read:
// "same-month is benign, because the approval journey only approves SINGLE-DAY periods
// and the skema period-lock keys on the exact period span, so the two never collide."
// The approval journey now sends a WHOLE MONTH — which is exactly the span this page's
// save looks up — and sending locks it (the backend locks EMPLOYEE_APPROVED; it never
// locked SUBMITTED), so a shared month WOULD make this save fail.
//
// The separation is now structural rather than argued: approval.spec.ts takes its month
// from its OWN window starting 19 months out and never re-enters `targetMonth`'s [1, 18]
// slots, which this spec keeps to itself. See approval.spec.ts's MONTH_WINDOW_START.
const SKEMA_MONTH_OFFSET = 0

/**
 * True when `iso` (YYYY-MM-DD) is a Danish public holiday: the list of `DanishCalendar.HolidaysIn`
 * (src/SharedKernel/StatsTid.SharedKernel/Calendar/DanishCalendar.cs; ADR-043 D9): New Year's Day,
 * Maundy Thursday, Good Friday, Easter Sunday, Easter Monday, Ascension Day, Whit Sunday, Whit Monday,
 * Christmas Day, Boxing Day, and Store Bededag (Easter + 26) before 2024. Grundlovsdag, 24 and 31
 * December and 1 May are not holidays. A public holiday plans 0 hours, so the save refuses paid absence
 * on it (422 paid-absence-day-bound): the journey must register on a working day.
 */
function isDanishPublicHoliday(iso: string): boolean {
  const year = Number(iso.slice(0, 4))
  // Easter Sunday, the Gregorian computus (anonymous algorithm), as DanishCalendar.ComputeEasterSunday.
  const a = year % 19
  const b = Math.floor(year / 100)
  const c = year % 100
  const h = (19 * a + b - Math.floor(b / 4) - Math.floor((b - Math.floor((b + 8) / 25) + 1) / 3) + 15) % 30
  const l = (32 + 2 * (b % 4) + 2 * Math.floor(c / 4) - h - (c % 4)) % 7
  const m = Math.floor((a + 11 * h + 22 * l) / 451)
  const easter = Date.UTC(year, Math.floor((h + l - 7 * m + 114) / 31) - 1, ((h + l - 7 * m + 114) % 31) + 1)
  const fromEaster = (days: number) => new Date(easter + days * 86_400_000).toISOString().slice(0, 10)
  const holidays = [
    `${year}-01-01`,
    ...[-3, -2, 0, 1, 39, 49, 50].map(fromEaster),
    `${year}-12-25`,
    `${year}-12-26`,
    ...(year < 2024 ? [fromEaster(26)] : []),
  ]
  return holidays.includes(iso)
}

/**
 * The journey's day: the nonce-rotated mid-month weekday, stepping on through the band past any public
 * holiday. The band holds at least 9 weekdays and at most 3 holidays in any month (Easter week), so a
 * working day is always found.
 */
function registrationDay(nonce: number, year: number, month: number): string {
  for (let step = 0; step < 31; step++) {
    const iso = nonBoundaryWeekday(year, month, nonceWeekdayIndex(nonce, year, month, step))
    if (!isDanishPublicHoliday(iso)) return iso
  }
  throw new Error(`no working day in the mid-month band of ${year}-${month}`)
}

/** Wait for the Skema month GET for exactly this (year, month). `useSkema` keeps the
 *  PREVIOUS month's data on screen while the next one is in flight, so probing the
 *  page without this wait can read the wrong month — mirrors approval.spec.ts's
 *  `skemaMonthResponse`. */
function skemaMonthResponse(page: Page, year: number, month: number) {
  return page.waitForResponse((resp) => {
    const url = new URL(resp.url())
    return (
      url.pathname === '/api/skema/emp001/month' &&
      url.searchParams.get('year') === String(year) &&
      url.searchParams.get('month') === String(month)
    )
  })
}

/**
 * Open the Skema page directly on (year, month) via the `?year=&month=` URL param —
 * no click-counting, no assumption about which calendar the page would otherwise open
 * on (S143 / TASK-14305). Both waits are load-bearing: the response wait alone would
 * not prove the render committed (a resolved fetch is not yet a painted month), and a
 * fresh `page.goto` renders only the "Indlæser skema..." spinner until the data lands,
 * so a visible heading proves this exact month is what's on screen.
 */
async function openSkemaMonth(page: Page, year: number, month: number, monthLabel: string): Promise<void> {
  const loaded = skemaMonthResponse(page, year, month)
  await page.goto(`/tid/registrering?year=${year}&month=${month}`)
  await loaded
  await expect(page.getByRole('heading', { name: monthLabel })).toBeVisible()
}

test('emp001 registers a Sygedag absence on a non-boundary weekday and it persists across reload', async ({
  page,
}) => {
  const nonce = runNonce()
  const { year, month } = targetMonth(nonce, SKEMA_MONTH_OFFSET)
  // Nonce-rotated mid-month weekday: re-runs land on a fresh (month, day) slot, so
  // even when the bounded month window recycles, this never reuses a day a prior run
  // already wrote (idempotent registration would still pass, but this keeps it clean).
  // A public holiday is stepped past: it plans 0 hours, so the save would refuse the absence.
  const isoDay = registrationDay(nonce, year, month)
  const dayOfMonth = Number(isoDay.slice(-2))
  // The SkemaGrid month title is `${DANISH_MONTHS[month-1]} ${year}` (formatMonthLabel).
  const DANISH_MONTHS = [
    'januar', 'februar', 'marts', 'april', 'maj', 'juni',
    'juli', 'august', 'september', 'oktober', 'november', 'december',
  ]
  const monthLabel = `${DANISH_MONTHS[month - 1]} ${year}`
  // The absence cell input is selected by its stable aria-label: `${label} dag ${dayOfMonth}`.
  const cellLabel = `${ABSENCE_LABEL} dag ${dayOfMonth}`

  await login(page, 'emp001')

  // Land on the registration page (the index redirect already put us there).
  await expect(page).toHaveURL(/\/tid\/registrering$/)

  // Open the unique target month directly by URL (no click-counting — see the S143
  // header note above).
  await openSkemaMonth(page, year, month, monthLabel)

  // The "Ferie og fravær" disclosure band defaults open; the Sygedag row + its
  // per-day inputs are therefore present. Locate this day's SICK_DAY cell.
  const cell = page.getByRole('textbox', { name: cellLabel })
  await expect(cell).toBeVisible()

  // Listen for the save POST BEFORE the interaction (no race window). We match ANY
  // status (not just 200) so a non-2xx fails FAST with the real status rather than
  // hanging until the test timeout — and assert the 200 afterwards.
  const savePromise = page.waitForResponse(
    (resp) =>
      resp.url().includes('/api/skema/emp001/save') && resp.request().method() === 'POST',
  )

  // Register the absence DETERMINISTICALLY. Focusing an empty absence cell prefills
  // the served norm (onCellChange only — NOT the debounced save). To guarantee a real
  // change event (→ a scheduled debounced save, 1s) regardless of any pre-existing
  // value, we drive the controlled input via keyboard: focus, select-all + delete to
  // clear, then type the distinct half-day value character-by-character. Web-first
  // assertions between steps force React to settle (no controlled-input batching race).
  await cell.click()
  await cell.press('ControlOrMeta+a')
  await cell.press('Delete')
  await expect(cell).toHaveValue('')
  await cell.pressSequentially(HOURS_DISPLAY)
  await expect(cell).toHaveValue(HOURS_DISPLAY)
  // Blur to commit the edit; the debounce fires ~1s after the last change.
  await cell.blur()
  const saveResp = await savePromise
  expect(saveResp.status(), `skema save returned ${saveResp.status()}`).toBe(200)

  // PERSISTENCE: a full page reload re-fetches the month from the server. The address
  // bar still carries the `?year=&month=` from `openSkemaMonth` above, so the reload
  // re-mounts SkemaPage directly onto the SAME target month — no re-navigation needed
  // (unlike the click-counting this replaced, which had to re-walk forward because a
  // reload always restarted from whatever "today" the page opened on). Assert the cell
  // still carries the registered value: server-truth, not the pre-reload in-memory state.
  const reloaded = skemaMonthResponse(page, year, month)
  await page.reload()
  await reloaded
  await expect(page.getByRole('heading', { name: monthLabel })).toBeVisible()

  const reloadedCell = page.getByRole('textbox', { name: cellLabel })
  await expect(reloadedCell).toBeVisible()
  await expect(reloadedCell).toHaveValue(HOURS_DISPLAY)
})
