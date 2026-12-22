import { test, expect } from '@playwright/test'
import { copenhagenToday } from '../../src/lib/copenhagenDate'
import type { components } from '../../src/lib/api-types'
import {
  CHARLOTTE, MARIANNE, approveRow, expectStartState, guaranteedMonth, loginAs, loginThroughCastList, monthRead, reject, reopen, runNonce,
  send, sendFromPage, stepBackTo, stripButton, teamRow,
} from './support'

/**
 * AC-1b, demo stack: Charlotte sees her rejected month and the reason, corrects it, sends it
 * again; Marianne approves.
 *
 * KIND N (a journey over the panel's switch). Owner-pending (needs the loaded demo stack);
 * not mutation-checked here (Docker).
 * Red conditions: the reason shown is not the one the rejection carried (the footer's "Afvist: ..."
 * differs from this run's own reason), the corrected send refused, the sent month not holding the
 * corrected period and allocation, or "Skift til min leder" not landing Marianne on the same month.
 * The start state is repaired first, always, whatever it is, so the reason shown can only be this
 * run's own: an approved or sent month is reopened (Marianne); a draft, rejected or not-yet-sent
 * month is sent by Charlotte and rejected by Marianne with a reason made from the run's nonce.
 * Each step is a real login and the product's route.
 */

type Month = components['schemas']['StatsTid.Backend.Api.Contracts.SkemaMonthResponse']

test('[AC-1b] Charlotte corrects a rejected month and sends it again; Marianne approves', async ({ page, request }) => {
  const target = guaranteedMonth()
  const marianne = await loginAs(request, MARIANNE)
  const charlotte = await loginAs(request, CHARLOTTE)
  const reason = `Testpanel ${runNonce()}: ret og send igen.`

  // Repair to "rejected with this run's own reason".
  let row = await teamRow(request, marianne, CHARLOTTE, target)
  expectStartState(row, ['DRAFT', 'SUBMITTED', 'EMPLOYEE_APPROVED', 'APPROVED', 'REJECTED', 'none'], 'Charlotte', target)
  if (row && (row.status === 'APPROVED' || row.status === 'EMPLOYEE_APPROVED')) {
    await reopen(request, marianne, row)
    row = await teamRow(request, marianne, CHARLOTTE, target)
  }
  // A rejected month cannot be reopened: it is sent again first, which is what the product does.
  await send(request, charlotte, CHARLOTTE, target, row)
  row = await teamRow(request, marianne, CHARLOTTE, target)
  if (!row?.periodId) throw new Error('Charlotte has no period for the guaranteed month after the send: reload the demo')
  await reject(request, marianne, row.periodId, reason)
  const rejected = await teamRow(request, marianne, CHARLOTTE, target)
  // The journey's prerequisite, asserted: REJECTED carrying this run's own reason (not the seed's
  // "Demo: returneret til korrektion."; the repair rejects it again with the test's reason).
  expectStartState(rejected, ['REJECTED'], 'Charlotte', target)
  expect(rejected?.rejectionReason).toBe(reason)

  // Charlotte sees the month and this run's reason.
  await loginThroughCastList(page, CHARLOTTE)
  const today = copenhagenToday()
  const read = monthRead(page, CHARLOTTE, target)
  await stepBackTo(page, { year: Number(today.slice(0, 4)), month: Number(today.slice(5, 7)) }, target)
  await read
  await expect(page.getByText(`Afvist: ${reason}`)).toBeVisible()

  // Corrects one day: the work period and that day's allocation by the same amount, so the day stays balanced.
  const monthRes = await request.get(`/api/skema/${CHARLOTTE}/month?year=${target.year}&month=${target.month}`, { headers: { Authorization: `Bearer ${charlotte}` } })
  expect(monthRes.ok()).toBe(true)
  const data = (await monthRes.json()) as Month
  const day = data.workTime.find(w => w.intervals.length === 1 && data.entries.filter(e => e.date === w.date).length === 1)
  if (!day) throw new Error('Charlotte has no day with one work period and one allocation to correct: reload the demo')
  const entry = data.entries.find(e => e.date === day.date)!
  const interval = day.intervals[0]
  const options = [7, 7.25, 7.5, 7.75].filter(h => h !== entry.hours)
  const hours = options[runNonce() % options.length]
  const [h, m] = interval.start.split(':').map(Number)
  const endMinutes = h * 60 + m + Math.round(hours * 60)
  const end = `${String(Math.floor(endMinutes / 60)).padStart(2, '0')}:${String(endMinutes % 60).padStart(2, '0')}`

  await page.getByRole('button', { name: `Registrér arbejdstid ${day.date}`, exact: true }).click()
  const panel = page.getByRole('dialog', { name: /^Registrér tid/ })
  await expect(panel).toBeVisible()
  // Not vacuous: the values read back after sending differ from what the month holds now.
  expect(end).not.toBe(interval.end.slice(0, 5))
  await panel.getByLabel('Til', { exact: true }).first().fill(end)
  await panel.locator(`#alloc-${entry.projectCode}`).fill(String(hours).replace('.', ','))
  await expect(panel.getByText('Alt fordelt ✓')).toBeVisible()
  await panel.getByRole('button', { name: 'Færdig', exact: true }).click()
  await expect(panel).toBeHidden()

  await sendFromPage(page)
  // The correction is what was sent: the stored month holds the new period and allocation.
  const sentRes = await request.get(`/api/skema/${CHARLOTTE}/month?year=${target.year}&month=${target.month}`, { headers: { Authorization: `Bearer ${charlotte}` } })
  expect(sentRes.ok()).toBe(true)
  const sent = (await sentRes.json()) as Month
  expect(sent.workTime.find(w => w.date === day.date)?.intervals.map(i => [i.start.slice(0, 5), i.end.slice(0, 5)])).toEqual([[interval.start.slice(0, 5), end]])
  expect(sent.entries.filter(e => e.date === day.date).map(e => [e.projectCode, e.hours])).toEqual([[entry.projectCode, hours]])
  await stripButton(page, 'Skift til min leder').click()
  await approveRow(page, CHARLOTTE, target)
})
