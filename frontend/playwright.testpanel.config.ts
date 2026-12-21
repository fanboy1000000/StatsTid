import { defineConfig, devices } from '@playwright/test'

/**
 * The test panel's browser tests (S151, PC-12). Run by `npm --prefix frontend run test:panel`
 * (scripts/run-panel-tests.mjs), never by CI: the panel is test equipment and exists only under
 * `npm run dev:test` (port 3002). `playwright.config.ts` and `e2e/` are CI's and stay untouched.
 *
 *   demo-stack   journeys against the demo stack (real demo people and months); the owner's other machine.
 *   own-answers  the test plays the server with `context.route`; no backend, no Docker.
 *
 * Every test runs once (a second attempt would turn an intermittent defect, for example the tab-lock
 * handover, into a green run) and one worker (the demo-stack journeys share one database, and the own-answers tests
 * assert timings: parallel runs on a loaded machine would be the load-contention flake of FAIL-002).
 * Output goes only under the git-ignored test-results/ and playwright-report/ folders.
 */
export default defineConfig({
  testDir: 'e2e-testpanel',
  retries: 0,
  forbidOnly: true,
  workers: 1,
  fullyParallel: false,
  reporter: [
    ['list'],
    ['html', { open: 'never', outputFolder: 'playwright-report/testpanel' }],
    ['json', { outputFile: 'playwright-report/testpanel/report.json' }],
  ],
  outputDir: 'test-results/testpanel',
  use: {
    baseURL: 'http://localhost:3002',
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [
    { name: 'demo-stack', testDir: 'e2e-testpanel/demo-stack', use: { ...devices['Desktop Chrome'] } },
    { name: 'own-answers', testDir: 'e2e-testpanel/own-answers', use: { ...devices['Desktop Chrome'] } },
  ],
  // The owner may already run `npm run dev:test` from this checkout; strictPort would make a second one fail.
  webServer: {
    command: 'npm run dev:test',
    port: 3002,
    reuseExistingServer: true,
    timeout: 180_000,
  },
})
