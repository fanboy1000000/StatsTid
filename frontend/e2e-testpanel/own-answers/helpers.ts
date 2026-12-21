import type { Page } from '@playwright/test'
import cast from '../../src/testpanel/testpanel-cast.json'
import { runNonce } from '../../e2e/helpers/dates'
import { registrationDay } from '../../e2e/helpers/workingDay'
import type { BrowserContext } from '@playwright/test'
import { expect, makeToken, strip, test, type FakeServer, type Seen } from './fakeServer'

/** Contract strings: written out here so a changed panel constant cannot silently change the expectation. */
export const SECOND_TAB = 'StatsTid er allerede åben i en anden fane'
export const SWITCH_STOPPED = 'Skiftet er stoppet'
export const RENEWING = 'Fornyer login …'
export const RENEWAL_FAILED = 'Login kunne ikke fornyes'

const nameOf = (username: string) => cast.people.find(p => p.username === username)!.name

export function monthOf(server: FakeServer): { year: number; month: number } {
  return { year: Number(server.today.slice(0, 4)), month: Number(server.today.slice(5, 7)) }
}

/** A working day of the current month, as the day number the grid labels its cells with. */
export function typingDay(server: FakeServer): number {
  const { year, month } = monthOf(server)
  return Number(registrationDay(runNonce(), year, month).slice(8, 10))
}

/**
 * Asserts a landing and counts it as one handover (a page handing the tab lock to the next): the
 * expected page, the strip naming the person, and not the second-tab notice. A handover that shows
 * the notice in the only tab is a defect to report, never to wait out (TASK-15114 c1 N-3).
 * The count goes into the report as `handover` annotations, which the command sums.
 */
export async function landed(page: Page, username: string, path: RegExp): Promise<void> {
  await expect(page).toHaveURL(path)
  await expect(strip(page)).toContainText(`logget ind som ${nameOf(username)}`)
  await expect(page.getByText(SECOND_TAB)).toHaveCount(0)
  test.info().annotations.push({ type: 'handover', description: username })
}

/** Opens the app as `username` through the blank page, the quickest way in (it counts as one handover). */
export async function openAs(page: Page, server: FakeServer, username: string): Promise<void> {
  const { year, month } = monthOf(server)
  await page.goto(`/__test/?user=${username}&year=${year}&month=${month}`)
  await landed(page, username, new RegExp(`/tid/registrering\\?year=${year}&month=${month}$`))
  await expect(page.getByRole('heading', { name: new RegExp(`${year}$`) })).toBeVisible()
}

/** Types a project-hours value into the month grid's cell for `day` (the page saves a second later). */
export async function typeHours(page: Page, day: number, value: string): Promise<void> {
  const cell = page.getByLabel(`Drift & support dag ${day}`, { exact: true })
  await cell.fill(value)
  await cell.blur()
}

export const cellOf = (page: Page, day: number) => page.getByLabel(`Drift & support dag ${day}`, { exact: true })

/** The hours a save request carries (all its project-hours entries), as numbers. */
export function savedHours(save: Seen): number[] {
  return ((save.body as { entries?: { hours: number }[] | null } | null)?.entries ?? []).map(e => e.hours)
}

export const savesWith = (server: FakeServer, hours: number) => server.saves().filter(s => savedHours(s).includes(hours))

/** A strip button, by exact name, inside the strip. */
export const stripButton = (page: Page, name: string) => strip(page).getByRole('button', { name, exact: true })

/** Switches to another employee by the cast's button. */
export const KLAUS = 'demo_styx1_0304'

/** Counts a landing the test followed by hand (not through `openAs`/`landed`) as one handover. */
export function noteHandover(username: string): void {
  test.info().annotations.push({ type: 'handover', description: username })
}

/** Who the stored login names (its JWT `sub`), or null when no login is stored. */
export function storedSubject(page: Page): Promise<string | null> {
  return page.evaluate(() => {
    const token = localStorage.getItem('statstid_token')
    if (!token) return null
    return (JSON.parse(atob(token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/'))) as { sub: string }).sub
  })
}

/** A marker that survives only while the page has not been reloaded or left. */
export async function markPage(page: Page): Promise<void> {
  await page.evaluate(() => { (window as unknown as { __notReloaded: boolean }).__notReloaded = true })
}

export function pageNotReloaded(page: Page): Promise<boolean> {
  return page.evaluate(() => (window as unknown as { __notReloaded?: boolean }).__notReloaded === true)
}

/**
 * Starts the app with a login of the test's own making already stored (no blank page, so it counts
 * no handover), on a page whose clock the test controls. Unless `frozen` is set, the clock runs by
 * itself until `pauseClock`; with `frozen`, it stands still from before navigation and moves only when
 * the test moves it. Returns the login stored.
 */
export async function startWithLogin(
  page: Page,
  context: BrowserContext,
  server: FakeServer,
  username: string,
  lifetimeSec: number,
  path: string,
  frozen = false,
): Promise<ReturnType<typeof makeToken>> {
  const start = Date.now()
  await page.clock.install({ time: start })
  // `frozen`: the clock stops before the page loads, so a slow start cannot spend the login's life;
  // the test then advances it deliberately (`pumpUntil`, `runFor`).
  if (frozen) await page.clock.pauseAt(start + 1)
  server.clockPage = page
  const made = makeToken(username, start, lifetimeSec)
  await context.addInitScript(login => {
    if (localStorage.getItem('statstid_token')) return
    localStorage.setItem('statstid_token', login.token)
    localStorage.setItem('statstid_user', JSON.stringify({ employeeId: login.employeeId, role: login.role }))
  }, made)
  await page.goto(path)
  return made
}

/**
 * Lets a frozen page load: advances its clock 50 ms at a time, only until `ready` holds (a real
 * poll costs at least 250 ms, so the page's clock runs at most a fifth as fast as the wall clock).
 */
export async function pumpUntil(page: Page, ready: () => Promise<unknown> | unknown): Promise<void> {
  await expect(async () => {
    await page.clock.runFor(50)
    await ready()
  }).toPass({ timeout: 60_000, intervals: [250] }) // in practice the 30 s test limit ends it first
}

/** The page's own clock reading, in milliseconds. */
export const pageNow = (page: Page) => page.evaluate(() => Date.now())

/** From here the page's timers fire only when the test moves its clock (`runFor`, `fastForward`). */
export async function pauseClock(page: Page): Promise<void> {
  await page.clock.pauseAt((await pageNow(page)) + 100)
}

/** The tab wakes: the keeper's check runs on `focus` (a held clock gives no 30 s tick). */
export function wake(page: Page): Promise<void> {
  return page.evaluate(() => { window.dispatchEvent(new Event('focus')) })
}

/** Moves the page's clock past the end of `login` by a minute: the computer slept through it. */
export async function sleepPastEnd(page: Page, login: { token: string }): Promise<void> {
  const exp = (JSON.parse(Buffer.from(login.token.split('.')[1], 'base64url').toString()) as { exp: number }).exp
  await page.clock.fastForward(exp * 1000 - (await pageNow(page)) + 60_000)
  await wake(page)
}

/** Moves the page's clock a short step so that `login` ends within the keeper's 120 s margin (without ending). */
export async function stepIntoMargin(page: Page, login: { token: string }): Promise<void> {
  const exp = (JSON.parse(Buffer.from(login.token.split('.')[1], 'base64url').toString()) as { exp: number }).exp
  const step = exp * 1000 - (await pageNow(page)) - 118_000
  // A step past 15 s would also move the page's own save timers; the test must start in time.
  expect(step, 'the login must still have more than 120 s left when the step starts').toBeGreaterThan(0)
  expect(step, 'a step past 15 s would fire the page\'s own 15 s save timers').toBeLessThan(14_000)
  await page.clock.runFor(step)
  await wake(page)
}

/** Lets the page's one-second autosave fire (the clock is held). */
export const letAutosaveGo = (page: Page) => page.clock.runFor(1100)

/**
 * Typing is refused: the grid has no field for the day to type into (a locked page shows the values
 * as text), or the field is disabled.
 */
export async function expectTypingRefused(page: Page, day: number): Promise<void> {
  await expect(async () => {
    const cell = cellOf(page, day)
    if ((await cell.count()) > 0) await expect(cell).toBeDisabled({ timeout: 500 })
  }).toPass()
}

/** The project row's text, for a value shown while the page is locked (the grid then shows text, not fields). */
export const projectRow = (page: Page) => page.locator('tr').filter({ has: page.getByText('Drift & support', { exact: true }) })
