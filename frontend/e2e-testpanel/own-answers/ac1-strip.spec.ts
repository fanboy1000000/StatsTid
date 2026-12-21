import type { Page } from '@playwright/test'
import { DORTE, expect, strip, test } from './fakeServer'
import { monthOf, noteHandover, openAs, typeHours, typingDay } from './helpers'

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

const SIZES = [{ width: 1280, height: 720 }, { width: 1024, height: 768 }]
const trial = { trial: true, timeout: 10_000 }
const godkend = (page: Page) => page.getByRole('button', { name: 'Godkend måned', exact: true })

for (const size of SIZES) {
  const at = `${size.width}x${size.height}`

  test(`[AC-1] "Godkend måned" is clickable above the strip at ${at}`, async ({ page, server }) => {
    await page.setViewportSize(size)
    await openAs(page, server, DORTE)
    await expect(godkend(page)).toBeVisible()
    await godkend(page).click(trial)
  })

  /**
   * KIND F (fix-up 1; red on e263c29a, whose strip was above every layer and whose rule stretched
   * every child of #root). The page's document is exactly the window tall: the shell fills the
   * space above the strip, and the toast library's hidden wrapper (#root's second child) adds none.
   */
  test(`[AC-1] the page is exactly the window tall at ${at}`, async ({ page, server }) => {
    await page.setViewportSize(size)
    await openAs(page, server, DORTE)
    const heights = await page.evaluate(() => ({ scroll: document.documentElement.scrollHeight, window: window.innerHeight }))
    expect(heights.scroll).toBe(heights.window)
  })

  /** KIND F (red on e263c29a): the day drawer's "Færdig" sits in a footer pinned to the window. */
  test(`[AC-1] the day drawer's "Færdig" is clickable above the strip at ${at}`, async ({ page, server }) => {
    await page.setViewportSize(size)
    await openAs(page, server, DORTE)
    const { year, month } = monthOf(server)
    const day = typingDay(server)
    await page.getByRole('button', { name: `Registrér arbejdstid ${year}-${String(month).padStart(2, '0')}-${String(day).padStart(2, '0')}`, exact: true }).click()
    await page.getByRole('button', { name: 'Færdig', exact: true }).click(trial)
  })

  /**
   * KIND R: a reachability pin of the dialog's own button ("Ikke alt er gemt", with a save that
   * never answers). The strip cannot turn it red: Radix's modal sets pointer-events: none on
   * <body>, which the strip inherits, so the strip never receives a click while the dialog is open.
   */
  test(`[AC-1] "Log ud alligevel" is clickable above the strip at ${at}`, async ({ page, server }) => {
    await page.clock.install()
    await page.setViewportSize(size)
    server.rule(r => (r.method === 'POST' && r.path.endsWith('/save') ? 'hold' : undefined))
    await openAs(page, server, DORTE)
    await typeHours(page, typingDay(server), '4')
    await server.until(() => server.saves()[0], 'the save has left')
    await page.getByRole('button', { name: 'Log ud', exact: true }).click()
    await page.clock.fastForward(16_000)
    await expect(page.getByText('Ikke alt er gemt')).toBeVisible()
    await page.getByRole('button', { name: 'Log ud alligevel', exact: true }).click(trial)
  })

  /**
   * KIND F (two cases, red on f6f9a4f6, whose shell rule fixed the login wrapper's height: its
   * content, centred, overflowed above the document's top where no scroll reaches).
   * (a) at scroll 0 the heading "StatsTid" is at or below the window's top;
   * (b) scrolled to the end, the last tester note ends at or above the strip's top.
   */
  test(`[AC-1] the login page's heading is not cut off at the top at ${at}`, async ({ page, server }) => {
    await page.setViewportSize(size)
    await page.goto('/login')
    await expect(strip(page)).toBeVisible()
    await expect(page.getByText('Højere roller ser også', { exact: false })).toBeVisible() // the cast list loads lazily
    const top = await page.getByRole('heading', { name: 'StatsTid', level: 1 }).evaluate(el => el.getBoundingClientRect().top)
    expect(top).toBeGreaterThanOrEqual(0)
    expect(server.unexpected).toEqual([])
  })

  test(`[AC-1] the login page's last tester note scrolls above the strip at ${at}`, async ({ page, server }) => {
    await page.setViewportSize(size)
    await page.goto('/login')
    await expect(strip(page)).toBeVisible()
    await expect(page.getByText('Højere roller ser også', { exact: false })).toBeVisible() // the cast list loads lazily
    await page.evaluate(() => window.scrollTo(0, document.documentElement.scrollHeight))
    const note = await page.getByText('Højere roller ser også', { exact: false }).evaluate(el => el.getBoundingClientRect().bottom)
    const stripTop = (await strip(page).boundingBox())!.y
    const gap = stripTop - note
    expect(gap).toBeGreaterThanOrEqual(0)
    expect(server.unexpected).toEqual([])
  })

  /**
   * KIND F (red under mutation MA-1: the observer in Panel.tsx's useReserveSpace is not created, so
   * the height measured at mount stays): the window is narrowed after the panel mounted, the strip
   * wraps onto more rows, and "Godkend måned" is clickable above the taller strip. (A switch's
   * waiting line or stop notice would also grow the strip, but the page is locked then and the
   * button is disabled, so the narrowing is the way to change the height of an unlocked page.)
   */
  test(`[AC-1] "Godkend måned" is clickable above a strip made taller after mount, narrowed to ${at}`, async ({ page, server }) => {
    await page.setViewportSize({ width: 2400, height: size.height })
    await openAs(page, server, DORTE)
    const before = (await strip(page).boundingBox())!.height
    await page.setViewportSize(size)
    await expect.poll(async () => (await strip(page).boundingBox())!.height).toBeGreaterThan(before)
    await godkend(page).click(trial)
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
