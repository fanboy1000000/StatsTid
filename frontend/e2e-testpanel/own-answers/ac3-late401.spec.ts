import { DORTE, expect, strip, subjectOfToken, bearerOf, test } from './fakeServer'
import { KLAUS, landed, markPage, monthOf, noteHandover, openAs, pageNotReloaded, stripButton, storedSubject } from './helpers'

/**
 * AC-3, own answers: a read the old page was still waiting for must not end the new login. A
 * switch ignores reads (they are not writes), leaves the app for the blank page, and logs in as the
 * new person; the old page and the code that would have handled its late 401 are gone with it. The
 * test holds a read of the first person's login, presses the switch, and after the landing
 * delivers a 401 to the old request. With the real code the old page is gone, so Playwright
 * cannot deliver it (the request was cancelled): `settle` returns that error and the test goes on
 * to assert what matters, the new login and the page. Zero retries.
 *
 * KIND N. Red conditions, MB-1 (a required red, run in TASK-15116's worktree and quoted in its
 * report): the switch logs in inside the app instead of leaving it (src/testpanel/switcher.ts
 * `leave`) AND the guard of (e) is off (src/testpanel/loginKeeper.ts `answer401` returns 'pass' for
 * every 401). Either change alone leaves these two tests green; both together turn them red on the
 * new person's login. The third test: TM-3, `answer401` returns 'fail' for a 401 to the stored
 * login too, so the new login's own 401 never reaches the product's session end and the login page
 * never shows.
 */

const heldFor = (person: string, matches: (path: string) => boolean) =>
  (r: { method: string; path: string; authorization: string | null }) =>
    r.method === 'GET' && matches(r.path) && subjectOfToken(bearerOf(r.authorization)) === person ? ('hold' as const) : undefined

/** After the landing: the late 401 goes to every request of the old person's login still unanswered. */
async function lateAnswerLeavesNewLogin(page: import('@playwright/test').Page, server: import('./fakeServer').FakeServer) {
  const held = server.seen.filter(r => r.answered === null && subjectOfToken(bearerOf(r.authorization)) === DORTE)
  expect(held.length).toBeGreaterThan(0)
  await landed(page, KLAUS, /\/tid\/registrering\?year=\d+&month=\d+$/)
  await markPage(page)
  expect(await storedSubject(page)).toBe(KLAUS)
  // The late 401 to the old person's login. In the real code the old page is gone and the answer
  // cannot be delivered; either way nothing may change for the new login.
  for (const old of held) await old.settle(401)
  await page.waitForTimeout(1000)
  expect(await storedSubject(page)).toBe(KLAUS)
  expect(await pageNotReloaded(page)).toBe(true)
  await expect(page.getByRole('button', { name: 'Log ud' })).toBeVisible()
  await expect(page.getByLabel(/Brugernavn/)).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Prøv igen' })).toHaveCount(0)
  await expect(strip(page)).toContainText('Klaus Christiansen')
}

test('[AC-3] a hanging read does not stop the switch and a late 401 leaves the new login — ordinary read', async ({ page, server }) => {
  server.rule(heldFor(DORTE, p => p.startsWith('/api/balance/')))
  await openAs(page, server, DORTE)
  await server.until(() => server.all('GET', /^\/api\/balance\//).find(r => r.answered === null), 'the balance read is held')
  await stripButton(page, 'Klaus Christiansen').click()
  await lateAnswerLeavesNewLogin(page, server)
})

test('[AC-3] a hanging read does not stop the switch and a late 401 leaves the new login — first calendar read, pressed on the loading screen', async ({ page, server }) => {
  server.rule(heldFor(DORTE, p => p === '/api/calendar/today'))
  const { year, month } = monthOf(server)
  await page.goto(`/__test/?user=${DORTE}&year=${year}&month=${month}`)
  // The app shows only its loading screen while the first calendar read is out; the strip does not.
  await expect(page.getByText('Henter dags dato…')).toBeVisible()
  await expect(strip(page)).toContainText('Dorte Bruun')
  noteHandover(DORTE)
  await server.until(() => server.all('GET', '/api/calendar/today').find(r => r.answered === null), 'the calendar read is held')
  await stripButton(page, 'Klaus Christiansen').click()
  await lateAnswerLeavesNewLogin(page, server)
})

test("[AC-3] a 401 on the new login's first calendar read ends that session", async ({ page, server }) => {
  await openAs(page, server, DORTE)
  server.rule(r => (r.method === 'GET' && r.path === '/api/calendar/today' && subjectOfToken(bearerOf(r.authorization)) === KLAUS ? 401 : undefined))
  await stripButton(page, 'Klaus Christiansen').click()
  // The product's own path (RequireAuth): the session ends, the login page shows, no login is kept.
  await expect(page).toHaveURL(/\/login$/)
  await expect(page.getByRole('button', { name: 'Log ind' })).toBeVisible()
  expect(await storedSubject(page)).toBeNull()
  noteHandover(KLAUS)
  expect(server.all('GET', '/api/calendar/today').some(r => subjectOfToken(bearerOf(r.authorization)) === KLAUS && r.answered === 401)).toBe(true)
})
