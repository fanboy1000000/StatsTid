import type { BrowserContext, Page } from '@playwright/test'
import { DORTE, LAURA, bearerOf, expect, strip, subjectOfToken, test, type Decision, type FakeServer, type Seen } from './fakeServer'
import {
  RENEWAL_FAILED, RENEWING, cellOf, expectTypingRefused, letAutosaveGo, projectRow, pumpUntil, markPage, monthOf, pageNotReloaded, pauseClock, savedHours,
  sleepPastEnd, startWithLogin, stepIntoMargin, storedSubject, stripButton, typeHours, typingDay,
} from './helpers'

/**
 * AC-3, own answers: the login is kept alive while the panel is on. The test moves the page's own
 * clock (page.clock) and plays the login route. Every case starts the app with a login of the
 * test's own making already stored (no blank page) and holds the clock (the 130 s logins freeze it
 * before the page loads), so a step is exactly the step the test takes and the page's own 15 s save timers never fire by surprise. No retries.
 *
 *   sleep           the clock jumps past the login's end; typing is refused BEFORE any save request is
 *                   seen (a locked grid shows read-only text and has no input, and the record of saves is empty), then the renewal's
 *                   login is answered and the next entry is saved with the new login (F-W2).
 *   within a second the value is typed and the clock jumps in the same second: nothing leaves with the old login.
 *   login route 500 the value stays on screen, the page stays locked with the reason; after the route
 *                   recovers and "Prøv igen" is pressed the value is saved.
 *   never answered  the login route is never answered: within 20 s of the hold the notice "Login kunne
 *                   ikke fornyes" shows with "Prøv igen", the value is still there and the page is locked;
 *                   with the route answering, "Prøv igen" saves it as the same person.
 *   replaced 401    a save held with the old login, a renewal, and a late 401 to the held save: the page
 *                   does not reload, the save leaves a second time with the new login and the value is
 *                   saved on that person; also after stepping to another month, and for a request
 *                   made through the app's second request function (apiFetchWithEtag; the termination
 *                   page's first read, /admin/medarbejdere/<id>/fratraedelse as Laura Larsen).
 *
 * KIND N (the keeper is TASK-15115's). Red conditions, one named mutation per group (each shown red
 * in TASK-15116's report):
 *   TM-4 the 30 s check and the wake checks removed (loginKeeper.ts: the interval, the two listeners)
 *        -> the sleep test (nothing locks the page until the first save is held, and the field stays enabled);
 *   TM-5 the hold off (`hold` returns null) -> the two "within the second" cases (the save leaves with the old login);
 *   TM-6 the retry ignored (`retry` returns at once) -> the 500 case and the never-answered case (they never save);
 *   TM-7 the deadline timer removed (loginKeeper.ts login(): no abort) -> the never-answered case;
 *   TM-8 the guard off (`answer401` returns 'pass' for every 401; MR-2's form) -> the three replaced-login cases.
 */

/** A seeded login lasting 8 hours: far from the margin until the test moves the clock. */
const LONG = 8 * 3600
/** 130 s: outside the 120 s margin at the frozen start; the test's own step then enters it. */
const SHORT = 130

async function open(page: Page, context: BrowserContext, server: FakeServer, lifetimeSec: number, username = DORTE) {
  const { year, month } = monthOf(server)
  const path = username === DORTE ? `/tid/registrering?year=${year}&month=${month}` : `/admin/medarbejdere/${DORTE}/fratraedelse`
  // The short login's clock is frozen before the page loads (`frozen`), so a slow start cannot carry
  // the test into the renewal margin before its first save.
  return startWithLogin(page, context, server, username, lifetimeSec, path, lifetimeSec === SHORT)
}

async function appReady(page: Page, frozen = false) {
  if (frozen) return pumpUntil(page, () => expect(page.getByRole('heading', { name: /\d{4}$/ })).toBeVisible({ timeout: 200 }))
  await expect(page.getByRole('heading', { name: new RegExp(`${monthOf({ today: new Date().toISOString() } as FakeServer).year}$`) })).toBeVisible()
}

/** The login route held (an answer the test gives) or failing, as the case needs. */
function loginRoute(server: FakeServer, mode: { value: Decision | undefined }) {
  server.rule(r => (r.method === 'POST' && r.path === '/api/auth/login' ? mode.value : undefined))
}

const DANISH_MONTHS = ['januar', 'februar', 'marts', 'april', 'maj', 'juni', 'juli', 'august', 'september', 'oktober', 'november', 'december']

const hoursOf = (s: Seen) => savedHours(s)

test('[AC-3] after sleep typing is locked until renewal (refused before any save request); the next entry is saved', async ({ page, context, server }) => {
  const mode: { value: Decision | undefined } = { value: 'hold' }
  loginRoute(server, mode)
  const first = await open(page, context, server, LONG)
  await appReady(page)
  const day = typingDay(server)
  await pauseClock(page)

  await sleepPastEnd(page, first)
  // Typing is refused at once, before the page could send anything: a locked grid shows read-only
  // text and no input (a disabled one would do), the strip says why, and the server has seen no save.
  await expectTypingRefused(page, day)
  await expect(strip(page).getByText(RENEWING)).toBeVisible()
  expect(server.saves()).toHaveLength(0)

  const renewal = await server.until(() => server.logins().find(r => r.answered === null), 'the renewal asks for a login')
  expect(renewal.body).toMatchObject({ username: DORTE })
  const second = await server.grantLogin(renewal, DORTE)
  await expect(cellOf(page, day)).toBeEnabled()
  await expect(strip(page).getByText(RENEWING)).toHaveCount(0)

  await typeHours(page, day, '4')
  await letAutosaveGo(page)
  const save = await server.until(() => server.saves()[0], 'the next entry is saved')
  expect(save.authorization).toBe(`Bearer ${second.token}`)
  expect(save.authorization).not.toBe(`Bearer ${first.token}`)
  expect(hoursOf(save)).toEqual([4])
})

test("[AC-3] clock past the login's end within the second: nothing leaves with the old login", async ({ page, context, server }) => {
  const mode: { value: Decision | undefined } = { value: 'hold' }
  loginRoute(server, mode)
  const first = await open(page, context, server, LONG)
  await appReady(page)
  const day = typingDay(server)
  await pauseClock(page)

  // Typed, and in the same second the clock passes the login's end (the autosave timer is due in the jump).
  await typeHours(page, day, '4')
  await sleepPastEnd(page, first)
  const renewal = await server.until(() => server.logins().find(r => r.answered === null), 'the renewal asks for a login')
  // The save is held in the page: nothing has reached the server, least of all with the old login.
  await page.waitForTimeout(500)
  expect(server.saves()).toHaveLength(0)
  await expect(projectRow(page)).toContainText('4')

  const second = await server.grantLogin(renewal, DORTE)
  const save = await server.until(() => server.saves()[0], 'the value is saved')
  expect(save.authorization).toBe(`Bearer ${second.token}`)
  expect(server.saves().every(s => s.authorization !== `Bearer ${first.token}`)).toBe(true)
  expect(hoursOf(save)).toEqual([4])
})

test('[AC-3] clock past the login\'s end with the login route answering 500: locked with the reason, saved after recovery', async ({ page, context, server }) => {
  const mode: { value: Decision | undefined } = { value: 500 }
  loginRoute(server, mode)
  const first = await open(page, context, server, LONG)
  await appReady(page)
  const day = typingDay(server)
  await pauseClock(page)

  await typeHours(page, day, '4')
  await sleepPastEnd(page, first)
  // Locked with the reason; the value is still on screen and nothing was sent.
  await expect(strip(page).getByText(RENEWAL_FAILED)).toBeVisible()
  await expectTypingRefused(page, day)
  await expect(projectRow(page)).toContainText('4')
  expect(server.saves()).toHaveLength(0)

  // The route recovers; "Prøv igen" (in the strip) renews and the held value is saved.
  mode.value = undefined
  await stripButton(page, 'Prøv igen').click()
  const save = await server.until(() => server.saves()[0], 'the value is saved after the retry')
  const renewed = server.logins().filter(r => r.answered === 200)
  expect(renewed).toHaveLength(1)
  expect(subjectOfToken(bearerOf(save.authorization))).toBe(DORTE)
  expect(save.authorization).not.toBe(`Bearer ${first.token}`)
  expect(hoursOf(save)).toEqual([4])
  await expect(strip(page).getByText(RENEWAL_FAILED)).toHaveCount(0)
})

test('[AC-3] a renewal that never answers: locked with the reason within 20 s, saved after the retry', async ({ page, context, server }) => {
  const mode: { value: Decision | undefined } = { value: 'hold' }
  loginRoute(server, mode)
  const first = await open(page, context, server, LONG)
  await appReady(page)
  const day = typingDay(server)
  await pauseClock(page)

  await typeHours(page, day, '4')
  await sleepPastEnd(page, first)
  await expect(strip(page).getByText(RENEWING)).toBeVisible()
  await server.until(() => server.logins().find(r => r.answered === null), 'the renewal asks for a login, and is never answered')
  // 20 s of the page's clock after the hold: the 15 s deadline has turned the silence into a failed renewal.
  await page.clock.runFor(20_000)
  await expect(strip(page).getByText(RENEWAL_FAILED)).toBeVisible()
  await expect(stripButton(page, 'Prøv igen')).toBeVisible()
  await expectTypingRefused(page, day)
  await expect(projectRow(page)).toContainText('4')
  expect(server.saves()).toHaveLength(0)

  mode.value = undefined
  await stripButton(page, 'Prøv igen').click()
  const save = await server.until(() => server.saves()[0], 'the value is saved after the retry')
  expect(subjectOfToken(bearerOf(save.authorization))).toBe(DORTE)
  expect(save.authorization).not.toBe(`Bearer ${first.token}`)
  expect(hoursOf(save)).toEqual([4])
})

/** The common run of the two guarantee-(e) cases up to the late 401: a save held with login A, a renewal to B. */
async function saveHeldThroughRenewal(page: Page, context: BrowserContext, server: FakeServer) {
  // The first save is held; every later one is answered.
  server.rule(r => (r.method === 'POST' && r.path.endsWith('/save') ? (server.saves().indexOf(r) === 0 ? 'hold' : 200) : undefined))
  const first = await open(page, context, server, SHORT)
  await appReady(page, true)
  const day = typingDay(server)
  await pauseClock(page)
  await markPage(page)

  await typeHours(page, day, '4')
  await letAutosaveGo(page)
  const held = await server.until(() => server.saves()[0], 'the save has left')
  expect(held.authorization).toBe(`Bearer ${first.token}`)
  // A short step into the margin and a wake: the keeper renews while the save is still held.
  await stepIntoMargin(page, first)
  const renewal = await server.until(() => server.logins()[0], 'the renewal has asked')
  await expect.poll(() => renewal.answered).toBe(200)
  const stored = await page.evaluate(() => localStorage.getItem('statstid_token'))
  expect(stored).not.toBe(first.token)
  return { first, held, day, stored: stored! }
}

test('[AC-3] a replaced login\'s 401 after renewal: no reload, value saved', async ({ page, context, server }) => {
  const { held, day, stored } = await saveHeldThroughRenewal(page, context, server)

  await held.settle(401, { error: 'unauthorized' })
  // The guard sends the save again, inside the same call, with the stored (new) login.
  const again = await server.until(() => server.saves()[1], 'the save leaves a second time')
  expect(again.authorization).toBe(`Bearer ${stored}`)
  expect(hoursOf(again)).toEqual(hoursOf(held))
  await expect.poll(() => again.answered).toBe(200)

  expect(await pageNotReloaded(page)).toBe(true)
  expect(await storedSubject(page)).toBe(DORTE)
  await expect(page.getByLabel(/Brugernavn/)).toHaveCount(0)
  await expect(cellOf(page, day)).toHaveValue('4')
  expect(server.saves()).toHaveLength(2)
})

test("[AC-3] a replaced login's 401 after renewal, after stepping to another month: no reload, value saved", async ({ page, context, server }) => {
  const { held, stored } = await saveHeldThroughRenewal(page, context, server)

  // The page moves to the month before; the held save belongs to the month it left.
  const { year, month } = monthOf(server)
  const before = month === 1 ? { year: year - 1, month: 12 } : { year, month: month - 1 }
  await page.getByRole('button', { name: '← Forrige', exact: true }).click()
  await page.clock.runFor(100)
  // The page shows the earlier month at once; its read waits behind the held save (the product's own
  // rule: a month read comes after the queued saves), so it is read only after the save is answered.
  await expect(page.getByRole('heading', { name: new RegExp(`${DANISH_MONTHS[before.month - 1]} ${before.year}`, 'i') })).toBeVisible()
  await page.clock.runFor(100)

  await held.settle(401, { error: 'unauthorized' })
  const again = await server.until(() => server.saves()[1], 'the save leaves a second time')
  expect(again.authorization).toBe(`Bearer ${stored}`)
  expect(hoursOf(again)).toEqual(hoursOf(held))
  await expect.poll(() => again.answered).toBe(200)
  await server.until(
    () => server.all('GET', `/api/skema/${DORTE}/month`).find(r => r.query.get('year') === String(before.year) && r.query.get('month') === String(before.month)),
    'the earlier month is read once the save is answered',
  )

  expect(await pageNotReloaded(page)).toBe(true)
  expect(await storedSubject(page)).toBe(DORTE)
  await expect(page.getByLabel(/Brugernavn/)).toHaveCount(0)
})

test("[AC-3] a replaced login's 401 through the second request function (apiFetchWithEtag): no reload, no session end, sent again with the new login", async ({ page, context, server }) => {
  // The termination page (Laura Larsen, local admin) loads its first read through apiFetchWithEtag:
  // GET /api/admin/employees/<id>/employment-end-date. It is held with login A.
  const endDate = `/api/admin/employees/${DORTE}/employment-end-date`
  // (the page asks twice at start, as React's strict mode runs effects twice: both are held.)
  server.rule(r => (r.method === 'GET' && r.path === endDate && server.logins().every(l => l.answered !== 200) ? 'hold' : undefined))
  const first = await open(page, context, server, SHORT, LAURA)
  await pumpUntil(page, () => expect(server.all('GET', endDate).length).toBeGreaterThan(0))
  await server.until(() => server.all('GET', endDate)[0], 'the read is out')
  await pauseClock(page)
  await markPage(page)

  await stepIntoMargin(page, first)
  const renewal = await server.until(() => server.logins()[0], 'the renewal has asked')
  await expect.poll(() => renewal.answered).toBe(200)
  const stored = await page.evaluate(() => localStorage.getItem('statstid_token'))
  expect(stored).not.toBe(first.token)

  // Every read that was held with login A (counted now: both of the strict-mode reads have left).
  const held = server.all('GET', endDate)
  expect(held.length).toBeGreaterThan(0)
  expect(held.every(r => r.authorization === `Bearer ${first.token}` && r.answered === null)).toBe(true)
  for (const r of held) await r.settle(401, { error: 'unauthorized' })
  // Every held read is sent once more, with the stored (new) login, inside the same call.
  await expect.poll(() => server.all('GET', endDate).filter(r => r.authorization === `Bearer ${stored}`).length).toBe(held.length)
  await expect.poll(() => server.all('GET', endDate).filter(r => r.answered === 200).length).toBe(held.length)
  expect(server.all('GET', endDate)).toHaveLength(2 * held.length)

  expect(await pageNotReloaded(page)).toBe(true)
  expect(await storedSubject(page)).toBe(LAURA)
  await expect(page.getByLabel(/Brugernavn/)).toHaveCount(0)
})
