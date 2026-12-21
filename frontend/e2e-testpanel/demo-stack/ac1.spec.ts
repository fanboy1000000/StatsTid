import { test, expect } from '@playwright/test'
import { copenhagenToday } from '../../src/lib/copenhagenDate'
import {
  DORTE, MARIANNE, approveRow, expectStartState, guaranteedMonth, landed, loginAs, loginThroughCastList, monthRead, reopen, sendFromPage,
  stepBackTo, stripButton, teamRow,
} from './support'

/**
 * AC-1, demo stack: Dorte sends her guaranteed month, one click makes Marianne her leader on the
 * same month, Marianne approves it by name, one click back shows Dorte the approval.
 *
 * KIND N (a journey over the panel's switch). Owner-pending: it needs the loaded demo stack, which
 * cannot run on the machine that wrote it. Not mutation-checked here (Docker).
 * Red conditions: "Skift til min leder" or "Tilbage til medarbejderen" not switching (the switch
 * never leaves, the strip button missing), the month not following the switch (Marianne's
 * month-label is not the guaranteed month), or the product's send / approve refusing (a non-200 send).
 * A run uses up Dorte's month (it ends approved): the repair at the start reopens it, through
 * Marianne's real login and the reopen route, so a re-run needs no reload. A month that has gone
 * to pay stops the test with "reload the demo".
 */

test('[AC-1] Dorte sends, Marianne approves, Dorte sees it approved', async ({ page, request }) => {
  const target = guaranteedMonth()
  const marianne = await loginAs(request, MARIANNE)

  // The start state: a month an earlier run sent or approved is reopened to DRAFT; anything else is sendable.
  const before = await teamRow(request, marianne, DORTE, target)
  if (before && (before.status === 'EMPLOYEE_APPROVED' || before.status === 'APPROVED')) {
    await reopen(request, marianne, before)
  }
  // The journey's prerequisite, asserted: a month Dorte can send (DRAFT, or no period yet). This is
  // not the seed's NONE restored: a reopened month is a DRAFT period.
  expectStartState(await teamRow(request, marianne, DORTE, target), ['DRAFT', 'none'], 'Dorte', target)

  await loginThroughCastList(page, DORTE)
  const today = copenhagenToday()
  const read = monthRead(page, DORTE, target)
  await stepBackTo(page, { year: Number(today.slice(0, 4)), month: Number(today.slice(5, 7)) }, target)
  await read
  await sendFromPage(page)

  // One click: Marianne, the same month.
  await stripButton(page, 'Skift til min leder').click()
  await approveRow(page, DORTE, target)

  // One click back: Dorte at the guaranteed month, approved.
  await stripButton(page, 'Tilbage til medarbejderen').click()
  await landed(page, DORTE, new RegExp(`/tid/registrering\\?year=${target.year}&month=${target.month}$`))
  await expect(page.getByText('Godkendt', { exact: true })).toBeVisible()
})
