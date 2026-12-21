import { DORTE, expect, strip, test } from './fakeServer'
import { SECOND_TAB, landed, monthOf, openAs } from './helpers'

/**
 * AC-2, own answers: one tab at a time (Web Locks), so no second tab can hold a waiting save when
 * the login changes. Both tabs are opened in ONE browser context: the lock and the stored login
 * are shared within a context, not across contexts. Zero retries.
 *
 * KIND N (the tab lock is TASK-15114's). Red conditions, two named mutations:
 * TM-1, `acquireTabLock` in src/testpanel/tabLock.ts always answers `granted: true`: the second tab
 * starts the app, shows no notice and sends requests, so the notice and "sends nothing" assertions
 * fail, and the "exactly one starts the app" assertion fails too. The killed-tab case stays green
 * under TM-1 (a granted lock only helps it), so its own break is TM-1b: `acquireTabLock` never
 * grants (`resolve(false)`), so the new tab shows the notice and the case fails.
 */

const noRequestsFrom = (server: { seen: { page: unknown }[] }, tab: unknown) => server.seen.filter(r => r.page === tab)

test('[AC-2] a second tab loads and sends nothing', async ({ page, context, server }) => {
  await openAs(page, server, DORTE)
  const sentBefore = server.seen.length

  const second = await context.newPage()
  await second.goto('/tid/registrering')
  await expect(strip(second).getByRole('alert')).toHaveText(SECOND_TAB)
  // None of the app: no header, no login form.
  await expect(second.getByRole('button', { name: 'Log ud' })).toHaveCount(0)
  await expect(second.getByLabel(/Brugernavn/)).toHaveCount(0)
  // Give a started app time to send what it would: the first tab is idle and quiet.
  await second.waitForTimeout(1500)
  expect(noRequestsFrom(server, second)).toEqual([])
  expect(server.seen.length).toBe(sentBefore)
  // The first tab is unharmed.
  await expect(page.getByRole('button', { name: 'Log ud' })).toBeVisible()
})

test('[AC-2] a second tab loads and sends nothing, also when both open at once', async ({ page, context, server }) => {
  // A login to be found by both: the first handover goes through the blank page in the first tab.
  await openAs(page, server, DORTE)
  await page.goto('about:blank')
  const second = await context.newPage()
  const { year, month } = monthOf(server)
  const path = `/tid/registrering?year=${year}&month=${month}`
  const sentBefore = server.seen.length

  // Both navigations start together.
  await Promise.all([page.goto(path), second.goto(path)])
  await expect.poll(async () => (await page.getByText(SECOND_TAB).count()) + (await second.getByText(SECOND_TAB).count())).toBe(1)

  const [starter, loser] = (await second.getByText(SECOND_TAB).count()) === 1 ? [page, second] : [second, page]
  await expect(starter.getByRole('button', { name: 'Log ud' })).toBeVisible()
  await expect(loser.getByRole('button', { name: 'Log ud' })).toHaveCount(0)
  await loser.waitForTimeout(1500)
  expect(noRequestsFrom(server, loser)).toEqual([])
  expect(noRequestsFrom(server, starter).length).toBeGreaterThan(0)
  expect(server.seen.length).toBeGreaterThan(sentBefore)
})

test('[AC-2] a new tab works after the first is killed', async ({ page, context, server }) => {
  await openAs(page, server, DORTE)

  // Killed, not closed: the renderer is crashed (chrome://crash), and the browser frees the lock by
  // itself. (CDP's Page.crash takes the whole browser down with it.)
  const crashed = new Promise<void>(resolve => page.once('crash', () => resolve()))
  await page.goto('chrome://crash').catch(() => undefined)
  await crashed

  const fresh = await context.newPage()
  const { year, month } = monthOf(server)
  await fresh.goto(`/tid/registrering?year=${year}&month=${month}`)
  await expect(fresh.getByRole('button', { name: 'Log ud' })).toBeVisible()
  await expect(fresh.getByText(SECOND_TAB)).toHaveCount(0)
  await landed(fresh, DORTE, /\/tid\/registrering\?year=\d+&month=\d+$/)
})
