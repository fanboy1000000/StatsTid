import { execFileSync } from 'node:child_process'
import { expect, test, type APIRequestContext, type Page } from '@playwright/test'
import { addMonths, runNonce } from '../../e2e/helpers/dates'
import { formatMonthLabel } from '../../src/lib/locale'
import cast from '../../src/testpanel/testpanel-cast.json'
import type { components } from '../../src/lib/api-types'

/**
 * Shared by the demo-stack journeys (AC-1, AC-1b, AC-2). These run only against the loaded demo
 * stack (the launch recipe: Backend :5100 behind the dev server's proxy, the demo data in
 * `statstid-postgres`), by `npm --prefix frontend run test:panel`, on the owner's other machine.
 *
 * Every repair of a start state goes through real logins and the product's routes; the database is
 * only ever READ, with a SELECT, through `docker exec ... psql` (the launch recipe's own form).
 */

export const DORTE = 'demo_styx1_1986'
export const CHARLOTTE = 'demo_styx1_1424'
export const MARIANNE = 'demo_styx1_0025'
export const EMIL = 'demo_styx1_0001'
export const NAMES: Record<string, string> = Object.fromEntries(cast.people.map(p => [p.username, p.name]))

export type Row = components['schemas']['StatsTid.Backend.Api.Contracts.TeamOverviewEmployeeRow']

export interface YearMonth { year: number; month: number }

/** Written out here, like every contract string: a changed panel constant must not change the expectation. */
export const SECOND_TAB = 'StatsTid er allerede åben i en anden fane'

/** The guaranteed month the command read from the demo manifest. A test never guesses it. */
export function guaranteedMonth(): YearMonth {
  const raw = process.env.TESTPANEL_GUARANTEED_MONTH
  const m = raw ? /^(\d{4})-(0[1-9]|1[0-2])$/.exec(raw) : null
  if (!m) {
    throw new Error(
      'The guaranteed month is not known: run this through `npm --prefix frontend run test:panel`, which reads it from the demo manifest and passes it on (TESTPANEL_GUARANTEED_MONTH=YYYY-MM).',
    )
  }
  return { year: Number(m[1]), month: Number(m[2]) }
}

export const labelOf = ({ year, month }: YearMonth) => formatMonthLabel(year, month)

// ── The database, read only ─────────────────────────────────────────────────────────────────

/** Runs one SELECT in the demo database and returns its rows as `|`-separated fields. */
export function select(sql: string): string[][] {
  if (!/^\s*select\b/i.test(sql)) throw new Error(`the panel tests only read the database: ${sql}`)
  const out = execFileSync(
    'docker',
    ['exec', '-i', 'statstid-postgres', 'psql', '-U', 'statstid', '-d', 'statstid', '-At', '-c', sql],
    { encoding: 'utf8' },
  )
  return out.split(/\r?\n/).filter(line => line !== '').map(line => line.split('|'))
}

// ── Real logins and the product's routes ────────────────────────────────────────────────────

export async function loginAs(request: APIRequestContext, username: string): Promise<string> {
  const res = await request.post('/api/auth/login', { data: { username, password: cast.demoPassword } })
  expect(res.ok(), `the demo login for ${username} (is the demo stack up?)`).toBe(true)
  return ((await res.json()) as { token: string }).token
}

const bearer = (token: string) => ({ Authorization: `Bearer ${token}` })

export async function teamRow(request: APIRequestContext, leaderToken: string, employeeId: string, ym: YearMonth): Promise<Row | undefined> {
  const res = await request.get(`/api/approval/team-overview?year=${ym.year}&month=${ym.month}`, { headers: bearer(leaderToken) })
  expect(res.ok(), 'the leader reads the team overview').toBe(true)
  return ((await res.json()) as { employees: Row[] }).employees.find(e => e.employeeId === employeeId)
}

/** The reload advice every start-state failure ends with. */
export const RELOAD_ADVICE = "reload the demo (the launch recipe's Step 2: down -v, then the rolling reseed)"

/**
 * Asserts the start state a journey depends on, at its start, and fails fast with the reload advice.
 * These are journey prerequisites (a month the journey can send, or a rejection it can read), not a
 * restoration of the seed's exact outcome.
 */
export function expectStartState(row: Row | undefined, allowed: Array<Row['status'] | 'none'>, who: string, ym: YearMonth): void {
  const found = row ? row.status : 'none'
  if (!allowed.includes(found)) {
    throw new Error(`${who}'s ${labelOf(ym)} is ${found} (needed: ${allowed.join(' or ')}): ${RELOAD_ADVICE}.`)
  }
  if (row?.payrollExported) throw new Error(`${who}'s ${labelOf(ym)} has gone to pay: ${RELOAD_ADVICE}.`)
}

/** A month that has gone to pay cannot be reopened: the demo must be reloaded (r11 R4). */
function notPaid(row: Row | undefined, who: string): void {
  if (row?.payrollExported) {
    throw new Error(`${who}'s month has gone to pay and cannot be reopened: reload the demo (the launch recipe's Step 2), then run again.`)
  }
}

/** The version of the month the row shows: reject and reopen refuse a call without it (C1). */
function ifMatch(token: string, row: Row): Record<string, string> {
  if (row.periodVersion === null) throw new Error(`${row.displayName} has no month version: ${RELOAD_ADVICE}.`)
  return { ...bearer(token), 'If-Match': `"${row.periodVersion}"` }
}

async function ok(res: { ok(): boolean; status(): number; text(): Promise<string> }, what: string): Promise<void> {
  expect(res.ok(), `${what}: HTTP ${res.status()} ${res.ok() ? '' : await res.text()}`).toBe(true)
}

export async function reopen(request: APIRequestContext, leaderToken: string, row: Row): Promise<void> {
  notPaid(row, row.displayName)
  await ok(await request.post(`/api/approval/${row.periodId}/reopen`, { headers: ifMatch(leaderToken, row), data: { reason: 'Testpanel: start state' } }), `reopen ${row.displayName}`)
}

/** The employee sends the month: by id when a period exists, else as a first send. */
export async function send(request: APIRequestContext, employeeToken: string, employeeId: string, ym: YearMonth, row: Row | undefined): Promise<void> {
  const res = row?.periodId
    ? await request.post(`/api/approval/${row.periodId}/employee-approve`, { headers: bearer(employeeToken) })
    : await request.post('/api/approval/send', { headers: bearer(employeeToken), data: { employeeId, year: ym.year, month: ym.month } })
  await ok(res, `send ${employeeId}`)
}

export async function reject(request: APIRequestContext, leaderToken: string, row: Row, reason: string): Promise<void> {
  await ok(await request.post(`/api/approval/${row.periodId}/reject`, { headers: ifMatch(leaderToken, row), data: { reason } }), 'reject')
}

// ── The browser ─────────────────────────────────────────────────────────────────────────────

/** Logs in through the login page's cast list (test mode), as the tester does. */
export async function loginThroughCastList(page: Page, username: string): Promise<void> {
  await page.goto('/login')
  await page.getByRole('button', { name: `Udfyld login som ${NAMES[username]} (${username})`, exact: true }).click()
  await page.getByRole('button', { name: 'Log ind', exact: true }).click()
  // 30 s: the first test of a run meets the dev server's cold first page load (Step 5a c2, Fable N1).
  await expect(page).toHaveURL(/\/tid\/registrering$/, { timeout: 30_000 })
  await expect(page.getByRole('button', { name: 'Log ud', exact: true })).toBeVisible({ timeout: 30_000 })
}

export const strip = (page: Page) => page.getByRole('region', { name: 'Testpanel' })
export const stripButton = (page: Page, name: string) => strip(page).getByRole('button', { name, exact: true })

/**
 * After every switch: the expected page, the strip naming the new person and not the second-tab
 * notice. Each call is one handover (the blank page handing the tab lock to the app), counted as an
 * annotation the command sums (TASK-15114 c1 N-3).
 */
export async function landed(page: Page, username: string, path: RegExp): Promise<void> {
  // 30 s: a switch that is correctly waiting for held saves (3 s answers, 1.5 s quiet time) takes a while.
  await expect(page).toHaveURL(path, { timeout: 30_000 })
  await expect(strip(page)).toContainText(`logget ind som ${NAMES[username]}`)
  await expect(page.getByText(SECOND_TAB)).toHaveCount(0)
  test.info().annotations.push({ type: 'handover', description: username })
}

/** From the current month on the registration page, steps back with the arrow to `target`. */
export async function stepBackTo(page: Page, current: YearMonth, target: YearMonth): Promise<void> {
  const presses = (current.year - target.year) * 12 + (current.month - target.month)
  if (presses < 0) throw new Error(`the guaranteed month ${labelOf(target)} is after the current month ${labelOf(current)}`)
  let at = current
  for (let i = 0; i < presses; i++) {
    at = addMonths(at.year, at.month, -1)
    await page.getByRole('button', { name: '← Forrige', exact: true }).click()
    await expect(page.getByRole('heading', { name: labelOf(at), exact: true })).toBeVisible()
  }
  await expect(page.getByRole('heading', { name: labelOf(target), exact: true })).toBeVisible()
}

/** Waits for the month read of `employeeId` for exactly this month (the grid shows the old data until it lands). */
export function monthRead(page: Page, employeeId: string, ym: YearMonth) {
  return page.waitForResponse(resp => {
    const url = new URL(resp.url())
    return url.pathname === `/api/skema/${employeeId}/month` && url.searchParams.get('year') === String(ym.year) && url.searchParams.get('month') === String(ym.month)
  })
}

/** "Godkend måned" on the employee's own page: the send answers 200 and the footer waits for the leader. */
export async function sendFromPage(page: Page): Promise<void> {
  const answered = page.waitForResponse(resp => {
    const path = new URL(resp.url()).pathname
    return resp.request().method() === 'POST' && (path === '/api/approval/send' || /^\/api\/approval\/[^/]+\/employee-approve$/.test(path))
  })
  await page.getByRole('button', { name: 'Godkend måned', exact: true }).click()
  expect((await answered).status(), 'the send is answered 200').toBe(200)
  await expect(page.getByText('Afventer leder godkendelse')).toBeVisible()
}

/** On the leader's page: Marianne is at the month, opens `employeeId`'s row and approves it by name. */
export async function approveRow(page: Page, employeeId: string, ym: YearMonth): Promise<void> {
  await landed(page, MARIANNE, new RegExp(`/godkend/oversigt\\?year=${ym.year}&month=${ym.month}$`))
  await expect(page.getByTestId('month-label')).toHaveText(labelOf(ym))
  const row = page.getByTestId(`team-row-${employeeId}`)
  await expect(row).toContainText('Indsendt')
  await page.getByRole('button', { name: `Vis detaljer for ${NAMES[employeeId]}`, exact: true }).click()
  await page.getByRole('button', { name: 'Godkend måned', exact: true }).click()
  await expect(row).toContainText('Godkendt')
}

export { runNonce }
