import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { test, expect } from '@playwright/test'
import { login } from './helpers/auth'

/**
 * S125 / TASK-12504 (F3) — every lazy route resolves, renders, and never blanks the shell.
 *
 * <b>Why this exists as an E2E rather than a unit test.</b> F3 converted 16 page imports to
 * `React.lazy(() => import(...).then(m => ({ default: m.Name })))`. The vitest suite imports those
 * pages DIRECTLY, so it structurally cannot catch a broken lazy mapping: a wrong named-export
 * binding compiles, type-checks, and passes all 711 unit tests while rendering a blank content area
 * in the browser. Only driving the real router exercises the mapping.
 *
 * It also pins the placement of the Suspense boundary. It sits INSIDE `AppLayout`, around the
 * `<Outlet />`, so the header/nav/sidebar stay on screen while a chunk loads and only the content
 * region swaps. Asserting the header stays visible across every navigation is what stops someone
 * later "simplifying" the boundary up to the router, which would blank the whole window on each
 * route change.
 *
 * Assertions AUTO-RETRY rather than reading `innerText` once, and assert only what is MEANINGFUL:
 * no dynamic-import error, the shell still present, and the content region non-empty. Two earlier
 * drafts each added a crude "is there enough text?" heuristic and each produced FALSE failures —
 * first on pages still fetching, then on pages that legitimately render little text (the delegation
 * page's body is the single word "Vikariering"). A probe that invents its own success criteria
 * manufactures defects that look exactly like the real one. Assert the mechanism, not the prose.
 */
/**
 * Every lazy page in App.tsx must appear here. The S125 close review found six missing
 * (TeamOversigt, DelegationPage, ConfigManagement, PositionOverrideManagement,
 * AgreementConfigEditor, NotFoundPage) — a route-coverage gap in the very test written to prove
 * the mappings work. The `lazy-page coverage` test below now FAILS if App.tsx gains a lazy page
 * that nothing here exercises, so the gap cannot silently reopen.
 */
const ROUTES: Array<{ path: string; page: string }> = [
  { path: '/tid/registrering', page: 'SkemaPage' },
  { path: '/tid/oversigt', page: 'ArsoversigtPage' },
  { path: '/tid/mine-perioder', page: 'MyPeriods' },
  { path: '/godkend/oversigt', page: 'TeamOversigt' },
  { path: '/godkend/vikariering', page: 'DelegationPage' },
  { path: '/admin/organisation-medarbejdere', page: 'OrganisationOgMedarbejdere' },
  // S140 — the two pages this sprint added. The coverage guard below caught both as uncovered on
  // the close CI run, which is exactly what it was written for after the S125 gap; the sprint plan
  // had not listed E2E coverage as a deliverable for a new page, and that omission is now recorded.
  // `/admin/opfoelgning` is the HR follow-up landing page (ten tiles, each fetching its own read);
  // its `:tile` child route renders the same page component, so one entry covers the lazy import.
  { path: '/admin/opfoelgning', page: 'OpfoelgningPage' },
  // Routed for the first time in S140 (QUAL-162) — finished and unit-tested since S116, reachable
  // by nobody until now, so this is also its first browser exercise.
  { path: '/godkend/overtid', page: 'OvertimePreApprovalManagement' },
  // S141 — the two pages Increment 4 added. **This guard caught them because the Orchestrator never
  // dispatched the wave that was supposed to register them**: the sprint plan carried TASK-14110 with
  // this exact job, annotated "(S140's first CI red)", and the sprint closed with waves 1, 2, 3 and 3b
  // dispatched and wave 4 forgotten. So the same guard has now caught the same omission in two
  // consecutive sprints, which is the strongest evidence that it earns its place — and a reminder that
  // a task written down is not a task done.
  { path: '/admin/ansaettelseshistorik', page: 'EmploymentHistoryPage' },
  // The termination screen is a per-employee ACTION page with no sidebar entry by design, reached from
  // the person drawer. It takes an employee in its path, so this exercises it against the seeded
  // admin fixture; the assertion below only needs the chunk to resolve and the shell to survive.
  { path: '/admin/medarbejdere/emp001/fratraedelse', page: 'TerminationPage' },
  { path: '/admin/ledelseslinjer', page: 'OrganisationOgMedarbejdere' }, // redirects
  { path: '/admin/auditlogx', page: 'AuditLogView' },
  { path: '/admin/projekter', page: 'ProjectManagement' },
  { path: '/admin/brugerrettigheder', page: 'RoleManagement' },
  { path: '/lokal/ok-konfiguration', page: 'ConfigManagement' },
  { path: '/lokal/stillingstilpasninger', page: 'PositionOverrideManagement' },
  { path: '/global/overenskomster', page: 'AgreementConfigList' },
  { path: '/global/overenskomster/new', page: 'AgreementConfigEditor' },
  { path: '/global/organisation', page: 'OrganisationOgMedarbejdere' },
  { path: '/global/loenartstilknytning', page: 'WageTypeMappingManagement' },
  { path: '/global/entitlement-configs', page: 'AgreementConfigList' }, // redirects
  { path: '/health', page: 'HealthDashboard' },
  { path: '/no-such-route-xyz', page: 'NotFoundPage' },
]

/**
 * A ROUTE-COVERAGE guard, not a browser test. The close review found six lazy pages absent from the
 * route list above — the test meant to prove the mappings work was silently not exercising a third
 * of them. Reading App.tsx and comparing is what stops that recurring the next time a page is added.
 */
test('every lazy page in App.tsx is exercised by a route above', () => {
  const app = readFileSync(join(__dirname, '..', 'src', 'App.tsx'), 'utf8')
  const lazyPages = [...app.matchAll(/^const (\w+) = lazy\(/gm)].map(m => m[1])
  const covered = new Set(ROUTES.map(r => r.page))
  const uncovered = lazyPages.filter(p => !covered.has(p))
  expect(uncovered, 'lazy pages with no route in this spec').toEqual([])
})

test('every lazy route resolves, renders, and never blanks the shell', async ({ page }) => {
  const chunkErrors: string[] = []
  page.on('console', m => {
    if (m.type() === 'error' && /dynamically imported module|Loading chunk|is not a function/i.test(m.text()))
      chunkErrors.push(m.text())
  })
  page.on('pageerror', e => chunkErrors.push(`pageerror: ${e.message}`))

  // admin01 (GLOBAL_ADMIN, GLOBAL scope, homed in STY01) — NOT demo_admin, which exists only after
  // the DemoSeed loader runs and is therefore absent from CI's baseline stack. The first version of
  // this spec used demo_admin because it was loaded locally, and CI went red on the login assertion.
  // demo_admin is also homed at a MAO rather than an Organisation, so several leader routes 403 for
  // it even locally.
  await login(page, 'admin01')

  const failures: string[] = []
  for (const { path } of ROUTES) {
    await page.goto(path)
    const main = page.locator('main').first()
    try {
      // The shell must survive the chunk load — this is the Suspense-placement pin.
      await expect(page.locator('header').first()).toBeVisible({ timeout: 10000 })
      // The route MOUNTED: the Suspense fallback is an empty placeholder, so a resolved page is
      // exactly the difference between empty and not. A broken lazy mapping fails here AND raises a
      // pageerror — verified by deliberately mis-mapping a page.
      await expect(main).not.toBeEmpty({ timeout: 15000 })
      // A gated route renders an access-denied or not-found PAGE, which is non-empty — so it would
      // pass the check above while proving nothing about the lazy chunk. Fail loudly instead: the
      // actor must be able to reach every route this spec claims to cover.
      const body = await main.innerText()
      // Literals copied from the components, NOT approximated: NotFoundPage renders "Siden blev ikke
      // fundet" and ForbiddenPage "Adgang naegtet" (ASCII "ae", not "æ"). A first version guessed
      // /n[æa]gtet/, which cannot match "naegtet" at all — dead code that always passed.
      const FORBIDDEN = 'Adgang naegtet'
      const NOT_FOUND = 'Siden blev ikke fundet'

      if (path === '/no-such-route-xyz') {
        // POSITIVELY assert NotFoundPage rendered — "non-empty" alone is satisfied by any page, so
        // that lazy mapping would otherwise go unexercised.
        if (!body.includes(NOT_FOUND)) failures.push(`${path}: expected NotFoundPage, got "${body.slice(0, 60)}"`)
      } else if (body.includes(NOT_FOUND)) {
        // A misspelled or removed address lands on the catch-all, which is non-empty.
        failures.push(`${path}: rendered NotFoundPage — no route matches this address.`)
      } else if (body.includes(FORBIDDEN)) {
        // ── S126 / N2 — this branch is now a FAILURE, and the reason it used to be tolerated was
        //    factually wrong.
        //
        // The old comment argued: "`/global/overenskomster` renders while `/global/overenskomster/new`
        // shows Forbidden under the SAME RequireRole guard, so these are the PAGE COMPONENTS' own
        // capability checks — the lazy import resolved and the component mounted." Three checks in
        // the code contradict every part of that:
        //
        //   1. Both paths sit under ONE guard element (`App.tsx:121-123`,
        //      `<Route element={<RequireRole minRole="GlobalAdmin"/>}>`). Two routes under the same
        //      guard cannot diverge for the same actor, so the observation that motivated this
        //      escape hatch cannot have been a guard effect.
        //   2. `ForbiddenPage` has exactly ONE caller in the entire frontend —
        //      `components/guards/RequireRole.tsx:14`, which returns it INSTEAD OF `<Outlet/>`. So a
        //      Forbidden body proves the opposite of what the comment claimed: the route element was
        //      never rendered and the lazy chunk was never fetched. No page component renders this
        //      literal itself.
        //   3. This spec logs in as admin01, whose JWT role claim is `StatsTidRoles.GlobalAdmin`
        //      ("GlobalAdmin"), and `lib/roles.ts` gives that level 1, which clears every `minRole`
        //      in `App.tsx`. So for THIS actor nothing is guard-gated and this branch never fires.
        //
        // Net: the escape hatch was dead code justified by a false premise, and it silently
        // authorised unbounded coverage loss — if a future role change gated 15 of 19 routes the run
        // still reported `failures: 0`. Asserting emptiness is what makes the coverage claim real.
        // If this ever fires, the route genuinely has ZERO lazy-chunk coverage and the fix is to give
        // the spec an actor who can reach it, not to re-add the tolerance.
        failures.push(
          `${path}: rendered ForbiddenPage — the route guard short-circuited, so this route's lazy ` +
          `chunk was NEVER loaded and it has no coverage in this spec.`)
      }
    } catch (e) {
      failures.push(`${path}: ${(e as Error).message.split('\n')[0]}`)
    }
  }

  console.log(`LAZY ROUTES: ${ROUTES.length} checked | failures: ${failures.length} | chunk errors: ${chunkErrors.length}`)
  failures.forEach(f => console.log('  FAIL ' + f))
  chunkErrors.forEach(e => console.log('  CHUNK-ERR ' + e))

  expect(chunkErrors, 'no dynamic-import failures').toEqual([])
  expect(failures, 'every lazy route rendered').toEqual([])
})
