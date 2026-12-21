import { DORTE, expect, strip, test } from './fakeServer'
import { monthOf, noteHandover, openAs } from './helpers'

/**
 * AC-1 fallout, own answers: the strip never covers a control of the app page. As Dorte, on her
 * month page, "Godkend måned" can be pressed (a trial click: Playwright scrolls it into view and
 * checks nothing else receives the click, with no `force` and no scrolling of our own), in the
 * panel tests' window (1280x720) and a narrower one (1024x768). Zero retries.
 *
 * KIND F for the two click cases. Red conditions on the base (4c87b033): the strip is fixed to the
 * bottom and the page has no room left, so the click is intercepted ("<div class="_row_…"> from
 * <div>…</div> intercepts pointer events"). Fixed by the strip reserving its height.
 * KIND R for the loading-screen case (r11 point 5.4: the strip is drawn outside the loading gate); it
 * passes on the base too. Red condition, mutation MR-1: src/testpanel/start.tsx does not render the
 * panel (`root.render(<Panel …/>)` removed), so no strip shows while "Henter dags dato…" does.
 */

for (const size of [{ width: 1280, height: 720 }, { width: 1024, height: 768 }]) {
  test(`[AC-1] "Godkend måned" is clickable above the strip at ${size.width}x${size.height}`, async ({ page, server }) => {
    await page.setViewportSize(size)
    await openAs(page, server, DORTE)
    await expect(page.getByRole('button', { name: 'Godkend måned', exact: true })).toBeVisible()
    await page.getByRole('button', { name: 'Godkend måned', exact: true }).click({ trial: true, timeout: 10_000 })
  })
}

test('[AC-1] the strip shows on the loading screen at 1280x720', async ({ page, server }) => {
  await page.setViewportSize({ width: 1280, height: 720 })
  server.rule(r => (r.method === 'GET' && r.path === '/api/calendar/today' ? 'hold' : undefined))
  const { year, month } = monthOf(server)
  await page.goto(`/__test/?user=${DORTE}&year=${year}&month=${month}`)
  await expect(page.getByText('Henter dags dato…')).toBeVisible()
  await expect(strip(page)).toBeVisible()
  await expect(strip(page)).toContainText('Dorte Bruun')
  noteHandover(DORTE)
})
