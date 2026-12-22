import { test, expect, type Page } from '@playwright/test'
import { login } from './helpers/auth'
import { runNonce, targetMonth } from './helpers/dates'
import { registrationDay } from './helpers/workingDay'

/**
 * QUAL-302 / AC-3b (S151, TASK-15111-T) — "Log ud" waits for the page's saves. Panel off.
 *
 * The month grid saves a typed value one second after the typing stops. A value typed in the second
 * before "Log ud" is lost unless "Log ud" waits for it. The journey: log in, type a work period and a
 * project-hours value on a working day, press "Log ud" while the test holds every save unanswered,
 * check that the login is still there, answer the saves, log in afresh: both values must be there.
 *
 * WHO AND WHEN (disjoint from every other spec). The employee is emp003 (Lars Pedersen, PROSA, STY02,
 * baseline): no other spec logs in as emp003 (skema-registration and approval write emp001; organisation
 * renames emp002), so the month needs no separate window; it is the nonce month of `targetMonth` (1-18
 * ahead), and the day is the nonce-rotated working day of it. STY02 holds the project DRIFT-01.
 *
 * THE TWO VALUES differ on every attempt. `slot` is derived from `runNonce()` and `testInfo.retry` as
 * `(3 * nonce + retry) % 24`: two attempts of one run can never share a slot, whatever their nonces
 * (3a + r is never congruent to 3b + s mod 3 unless r = s, and 24 is a multiple of 3). The work period
 * and the project hours both come from the slot, and the assertions below read back those exact values,
 * so a value left by an earlier attempt cannot satisfy a later one.
 *
 * Retries stay as configured (playwright.config.ts, owner ruling R3/OQ-2).
 *
 * KIND F. Red conditions: a "Log ud" that does not wait removes the stored login (and shows /login)
 * while the saves are unanswered, which fails the assertions made before the saves are released.
 */

const EMPLOYEE = 'emp003'
const PROJECT_CODE = 'DRIFT-01'
/** How long the saves stay unanswered after the click: time for a "Log ud" that does not wait to leave. */
const HELD_AFTER_CLICK_MS = 2_000

const DANISH_MONTHS = [
  'januar', 'februar', 'marts', 'april', 'maj', 'juni',
  'juli', 'august', 'september', 'oktober', 'november', 'december',
]

const hhmm = (minutes: number) =>
  `${String(Math.floor(minutes / 60)).padStart(2, '0')}:${String(minutes % 60).padStart(2, '0')}`

/** The attempt's two values, all derived from `slot` (0..23, distinct per attempt of a run). */
function valuesFor(slot: number): { from: string; to: string; hours: string } {
  const start = 6 * 60 + 15 * (slot % 8) // 06:00 .. 07:45
  const length = 7 * 60 + 15 * Math.floor(slot / 8) // 7:00, 7:15, 7:30
  // 1,0 .. 5,6 hours in steps of 0,2: distinct per slot, never above the day's work, one decimal.
  const tenths = 10 + 2 * slot
  const hours = tenths % 10 === 0 ? String(tenths / 10) : `${Math.floor(tenths / 10)},${tenths % 10}`
  return { from: hhmm(start), to: hhmm(start + length), hours }
}

/** The Skema month GET for exactly this (year, month) of the employee. */
function skemaMonthResponse(page: Page, year: number, month: number) {
  return page.waitForResponse((resp) => {
    const url = new URL(resp.url())
    return (
      url.pathname === `/api/skema/${EMPLOYEE}/month` &&
      url.searchParams.get('year') === String(year) &&
      url.searchParams.get('month') === String(month)
    )
  })
}

async function openSkemaMonth(page: Page, year: number, month: number, monthLabel: string): Promise<void> {
  const loaded = skemaMonthResponse(page, year, month)
  await page.goto(`/tid/registrering?year=${year}&month=${month}`)
  await loaded
  await expect(page.getByRole('heading', { name: monthLabel })).toBeVisible()
}

test('a work period and a project-hours value typed just before "Log ud" are saved, not lost', async ({ page }, testInfo) => {
  const nonce = runNonce()
  const slot = (3 * nonce + testInfo.retry) % 24
  const { from, to, hours } = valuesFor(slot)
  const { year, month } = targetMonth(nonce)
  const isoDay = registrationDay(nonce, year, month)
  const monthLabel = `${DANISH_MONTHS[month - 1]} ${year}`

  // Every save is held, unanswered, until the test releases it.
  const isSave = (url: string, method: string) => method === 'POST' && new URL(url).pathname === `/api/skema/${EMPLOYEE}/save`
  let release!: () => void
  const released = new Promise<void>((resolve) => { release = resolve })
  let held = 0
  const answers: number[] = []
  page.on('response', (resp) => {
    if (isSave(resp.url(), resp.request().method())) answers.push(resp.status())
  })
  await page.route(`**/api/skema/${EMPLOYEE}/save`, async (route) => {
    if (route.request().method() === 'POST') {
      held++
      await released
    }
    await route.continue()
  })
  const storedToken = () => page.evaluate(() => localStorage.getItem('statstid_token'))

  await login(page, EMPLOYEE)
  await openSkemaMonth(page, year, month, monthLabel)

  // The work period first, then the project hours (the allocation input waits for hours in step 1).
  await page.getByRole('button', { name: `Registrér arbejdstid ${isoDay}` }).click()
  const panel = page.getByRole('dialog', { name: /^Registrér tid/ })
  await expect(panel).toBeVisible()
  await panel.getByLabel('Fra', { exact: true }).first().fill(from)
  await panel.getByLabel('Til', { exact: true }).first().fill(to)
  await panel.locator(`#alloc-${PROJECT_CODE}`).fill(hours)

  // Close the panel (the scrim covers the header), then "Log ud". No save is answered at the click.
  await panel.getByRole('button', { name: 'Færdig' }).click()
  expect(answers).toEqual([])
  await page.getByRole('button', { name: 'Log ud' }).click()

  // A save is on its way and unanswered, and the login stays while it is.
  await expect.poll(() => held).toBeGreaterThan(0)
  await page.waitForTimeout(HELD_AFTER_CLICK_MS)
  expect(answers).toEqual([])
  expect(await storedToken()).not.toBeNull()
  await expect(page).not.toHaveURL(/\/login$/)

  // Answered (well inside the app's 15-second limit): every save succeeds and only then the login goes.
  release()
  await expect(page).toHaveURL(/\/login$/, { timeout: 30_000 })
  expect(await storedToken()).toBeNull()
  expect(answers.length).toBe(held)
  expect(answers.filter((status) => status >= 300)).toEqual([])

  // A fresh login: both exact values of this attempt are there.
  await login(page, EMPLOYEE)
  await openSkemaMonth(page, year, month, monthLabel)
  await page.getByRole('button', { name: `Registrér arbejdstid ${isoDay}` }).click()
  const reopened = page.getByRole('dialog', { name: /^Registrér tid/ })
  await expect(reopened).toBeVisible()
  await expect(reopened.getByLabel('Fra', { exact: true }).first()).toHaveValue(from)
  await expect(reopened.getByLabel('Til', { exact: true }).first()).toHaveValue(to)
  await expect(reopened.locator(`#alloc-${PROJECT_CODE}`)).toHaveValue(hours)
})
