import { test, expect, type Page } from '@playwright/test'
import { copenhagenToday } from '../../src/lib/copenhagenDate'
import { registrationDay } from '../../e2e/helpers/workingDay'
import type { components } from '../../src/lib/api-types'
import { DORTE, EMIL, MARIANNE, RELOAD_ADVICE, landed, loginAs, loginThroughCastList, runNonce, select, strip, stripButton } from './support'

/**
 * AC-2, demo stack: a value typed in the second before a switch is saved on the right person, and
 * the request audit log (audit_log, the table the Backend's audit step writes for every request)
 * names that person as the sender of every save, never the person switched to. Three cases: to
 * Marianne, to HR (Emil), and with the second save waiting in the page's queue behind the first.
 * Every save answer is delayed 3 seconds (page.route), and the switch is pressed within one second
 * of the last value. Each case types into Dorte's CURRENT month (never the guaranteed month AC-1
 * sends), on a working day, after clearing its own cells so a re-run starts empty (PC-18).
 *
 * The audit sender is read from `audit_log` with a SELECT (GET /api/admin/audit shows the event
 * audit, which has no row for these saves). Each save the page sent is matched to its own row by the
 * X-Correlation-Id its answer carries (CorrelationIdMiddleware.cs:64; the row's correlation_id is the
 * request's, AuditLoggingMiddleware.cs:50), with Dorte as the actor and a 2xx status; the database's
 * clock (`since`) is only an extra filter.
 *
 * KIND N. Owner-pending (needs the loaded demo stack); not mutation-checked here (Docker).
 * Red conditions: a save leaving after the switch under the new person (an audit row with the
 * target's id), a value lost (no projection row or a different value), the switch leaving before
 * the saves are answered, or the queued second save dropped.
 */

type Month = components['schemas']['StatsTid.Backend.Api.Contracts.SkemaMonthResponse']
// The request shape the frontend itself posts (useSkema.ts): a missing `year` or `month` is a type error here.
type SaveBody = components['schemas']['StatsTid.Backend.Api.Endpoints.SkemaEndpoints.SaveSkemaRequest']

const SAVE = `/api/skema/${DORTE}/save`
const SAVE_DELAY_MS = 3_000

const danish = (n: number) => String(n).replace('.', ',')
const hhmm = (minutes: number) => `${String(Math.floor(minutes / 60)).padStart(2, '0')}:${String(minutes % 60).padStart(2, '0')}`

async function runCase(page: Page, request: import('@playwright/test').APIRequestContext, kind: 'leader' | 'hr' | 'queued', offset: number) {
  const today = copenhagenToday()
  const ym = { year: Number(today.slice(0, 4)), month: Number(today.slice(5, 7)) }
  const day = registrationDay(runNonce() + offset, ym.year, ym.month)
  const dorte = await loginAs(request, DORTE)
  const headers = { Authorization: `Bearer ${dorte}` }

  // The month read gives the project to allocate to.
  const monthRes = await request.get(`/api/skema/${DORTE}/month?year=${ym.year}&month=${ym.month}`, { headers })
  expect(monthRes.ok()).toBe(true)
  const code = ((await monthRes.json()) as Month).projects[0]?.projectCode
  if (!code) throw new Error('Dorte has no project to allocate to: reload the demo')

  // Clear the test's own cells first, through her own login and the product's save.
  const clearBody: SaveBody = { year: ym.year, month: ym.month, cleared: { entries: [{ date: day, projectCode: code }], workTime: [{ date: day }] } }
  const cleared = await request.post(SAVE, { headers, data: clearBody })
  if (!cleared.ok()) throw new Error(`Dorte's current month cannot be cleared (HTTP ${cleared.status()}: ${await cleared.text()}): ${RELOAD_ADVICE}.`)
  const since = select('SELECT now()')[0][0]

  // Values of this run and this case.
  const minutes = 420 + 15 * ((runNonce() + offset) % 4)
  const hoursText = danish(minutes / 60)
  const end = hhmm(8 * 60 + minutes)

  // Every save the page sends, and the correlation id its answer carries (the same id the audit row holds).
  let saves = 0
  const correlationIds: string[] = []
  page.on('request', r => { if (r.method() === 'POST' && new URL(r.url()).pathname === SAVE) saves += 1 })
  page.on('response', r => {
    if (r.request().method() === 'POST' && new URL(r.url()).pathname === SAVE) correlationIds.push(r.headers()['x-correlation-id'] ?? '')
  })
  await page.route(`**${SAVE}`, async route => {
    if (route.request().method() === 'POST') await new Promise(resolve => setTimeout(resolve, SAVE_DELAY_MS))
    await route.continue()
  })

  await loginThroughCastList(page, DORTE)
  await page.getByRole('button', { name: `Registrér arbejdstid ${day}`, exact: true }).click()
  const panel = page.getByRole('dialog', { name: /^Registrér tid/ })
  await expect(panel).toBeVisible()
  const firstLeft = page.waitForRequest(r => r.method() === 'POST' && new URL(r.url()).pathname === SAVE)
  firstLeft.catch(() => undefined) // not awaited in the first two cases
  await panel.getByLabel('Fra', { exact: true }).first().fill('08:00')
  await panel.getByLabel('Til', { exact: true }).first().fill(end)
  // The queued case: the first value's save has left (and is held 3 s) before the second is typed,
  // so the second waits in the page's queue behind it.
  if (kind === 'queued') await firstLeft
  await panel.locator(`#alloc-${code}`).fill(hoursText)
  const lastValue = Date.now()
  await panel.getByRole('button', { name: 'Færdig', exact: true }).click()

  // The switch, within one second of the last value.
  const target = kind === 'hr' ? EMIL : MARIANNE
  if (kind === 'hr') await stripButton(page, 'Emil Christensen').click()
  else await stripButton(page, 'Skift til min leder').click()
  expect(Date.now() - lastValue, 'the switch is pressed within one second of the last value').toBeLessThan(1_000)

  await landed(page, target, kind === 'hr' ? /\/admin\/opfoelgning$/ : new RegExp(`/godkend/oversigt\\?year=${ym.year}&month=${ym.month}$`))
  await expect(strip(page).getByRole('alert')).toHaveCount(0)

  // Both values are on Dorte (the projections are written by the outbox, so poll).
  const hours = minutes / 60
  await expect.poll(() => select(`SELECT hours FROM time_entries_projection WHERE employee_id = '${DORTE}' AND date = '${day}' AND task_id = '${code}' AND source = 'SKEMA' AND superseded_by_outbox_id IS NULL`).map(r => Number(r[0])), { timeout: 30_000 }).toEqual([hours])
  await expect.poll(() => select(`SELECT intervals::text FROM work_time_projection WHERE employee_id = '${DORTE}' AND date = '${day}' AND cleared_by_outbox_id IS NULL`).map(r => JSON.parse(r.join('|')) as { start: string; end: string }[]), { timeout: 30_000 }).toEqual([[{ start: '08:00', end }]])

  // Each save is matched to its own audit row by correlation id: the sender is Dorte, the answer 2xx.
  expect(saves, 'the page sent at least one save').toBeGreaterThan(0)
  await expect.poll(() => correlationIds.length, { timeout: 30_000 }).toBe(saves)
  for (const id of correlationIds) {
    expect(id, 'the save answer carries X-Correlation-Id').toMatch(/^[0-9a-f-]{36}$/i)
    await expect.poll(() => select(`SELECT actor_id, http_status FROM audit_log WHERE correlation_id = '${id}' AND http_method = 'POST' AND http_path = '${SAVE}' AND timestamp >= '${since}'`), { message: `audit row for save ${id}`, timeout: 30_000 }).toHaveLength(1)
    const [actor, status] = select(`SELECT actor_id, http_status FROM audit_log WHERE correlation_id = '${id}' AND http_method = 'POST' AND http_path = '${SAVE}' AND timestamp >= '${since}'`)[0]
    expect(actor, `the sender of save ${id}`).toBe(DORTE)
    expect(Number(status), `the status of save ${id}`).toBeGreaterThanOrEqual(200)
    expect(Number(status)).toBeLessThan(300)
    expect(actor).not.toBe(target)
  }
}

test('[AC-2] typed values saved on the right person and the audit sender is that person — to Marianne', async ({ page, request }) => {
  await runCase(page, request, 'leader', 0)
})

test('[AC-2] typed values saved on the right person and the audit sender is that person — to HR', async ({ page, request }) => {
  await runCase(page, request, 'hr', 1)
})

test('[AC-2] typed values saved on the right person and the audit sender is that person — with the second save queued', async ({ page, request }) => {
  await runCase(page, request, 'queued', 2)
})
