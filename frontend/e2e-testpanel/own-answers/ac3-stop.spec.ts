import type { Page } from '@playwright/test'
import { DORTE, expect, strip, test, type FakeServer } from './fakeServer'
import { SWITCH_STOPPED, openAs, stripButton, typeHours, typingDay } from './helpers'

/**
 * AC-3, own answers: a save that fails, is refused or is never answered stops the switch while the
 * page is still open (the tester then chooses "Skift alligevel" or stays). The value is typed in
 * the grid and a strip switch is pressed straight after; the page still holds what the answer was
 * never given for, so leaving would lose it. The test plays the server (fakeServer.ts), zero retries.
 *
 * KIND N (the switch is TASK-15114's code). Red conditions, one named mutation for all five:
 * TM-2, in src/testpanel/switcher.ts `evaluate` the two stop conditions are removed (the lines that
 * call `stop(a, 'flush')` and `stop(a, 'write')`): the switch leaves for the blank page and lands
 * on Klaus, so "Skiftet er stoppet" never shows and the URL is no longer the app's.
 * The "never answered" case also pins C-W2: the notice is visible within 20 s of the click.
 */

async function appStillOpen(page: Page) {
  await expect(page).toHaveURL(/\/tid\/registrering/)
  await expect(page).not.toHaveURL(/__test/)
  await expect(page.getByRole('button', { name: 'Log ud' })).toBeVisible()
}

async function typeAndSwitch(page: Page, server: FakeServer) {
  const day = typingDay(server)
  await typeHours(page, day, '4')
  await stripButton(page, 'Klaus Christiansen').click()
}

const stopNotice = (page: Page) => strip(page).getByText(SWITCH_STOPPED)

test('[AC-3] a save answered 500 stops the switch', async ({ page, server }) => {
  server.rule(r => (r.method === 'POST' && r.path.endsWith('/save') ? 500 : undefined))
  await openAs(page, server, DORTE)
  await typeAndSwitch(page, server)
  await expect(stopNotice(page)).toBeVisible()
  await appStillOpen(page)
  expect(server.saves().length).toBeGreaterThan(0)
})

test('[AC-3] a save refused stops the switch', async ({ page, server }) => {
  server.rule(r => (r.method === 'POST' && r.path.endsWith('/save') ? 422 : undefined))
  await openAs(page, server, DORTE)
  await typeAndSwitch(page, server)
  await expect(stopNotice(page)).toBeVisible()
  await appStillOpen(page)
  expect(server.saves().length).toBeGreaterThan(0)
})

test('[AC-3] a save not answered at all stops the switch, the notice within 20 s of the click', async ({ page, server }) => {
  test.setTimeout(60_000)
  server.rule(r => (r.method === 'POST' && r.path.endsWith('/save') ? 'hold' : undefined))
  await openAs(page, server, DORTE)
  const day = typingDay(server)
  await typeHours(page, day, '4')
  const clicked = Date.now()
  await stripButton(page, 'Klaus Christiansen').click()
  await expect(stopNotice(page)).toBeVisible({ timeout: 20_000 })
  expect(Date.now() - clicked).toBeLessThanOrEqual(20_000)
  await appStillOpen(page)
  expect(server.saves().length).toBeGreaterThan(0)
})

test('[AC-3] a save answered 500 stops the switch after a minute idle', async ({ page, server }) => {
  // The minute is the page's own clock, moved on before the typing (a real minute adds nothing a
  // jump does not: the page's timers fire the same).
  await page.clock.install()
  server.rule(r => (r.method === 'POST' && r.path.endsWith('/save') ? 500 : undefined))
  await openAs(page, server, DORTE)
  await page.clock.fastForward(61_000)
  await typeAndSwitch(page, server)
  await expect(stopNotice(page)).toBeVisible()
  await appStillOpen(page)
  expect(server.saves().length).toBeGreaterThan(0)
})

test('[AC-3] the first save fails and the second succeeds: the switch stops', async ({ page, server }) => {
  // The first save is held, the second value is typed while it is under way and waits behind it.
  server.rule(r => {
    if (r.method !== 'POST' || !r.path.endsWith('/save')) return undefined
    return server.saves().indexOf(r) === 0 ? 'hold' : 200
  })
  await openAs(page, server, DORTE)
  const day = typingDay(server)
  await typeHours(page, day, '4')
  const first = await server.until(() => server.saves()[0], 'the first save has left')
  await typeHours(page, day === 1 ? 2 : day - 1, '2')
  await stripButton(page, 'Klaus Christiansen').click()
  await first.settle(500, { error: 'boom' })
  await server.until(() => server.saves()[1], 'the second save has left')
  await expect(stopNotice(page)).toBeVisible()
  await appStillOpen(page)
  expect(server.saves()[1].answered).toBe(200)
})
