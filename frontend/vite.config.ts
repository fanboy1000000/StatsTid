/// <reference types="vitest" />
import { defineConfig, type Plugin } from 'vite'
import react from '@vitejs/plugin-react'

// The test panel's blank page, served by the dev server only (never under public/, which is copied
// into every build). Its script uses no React, and HTML served from here skips Vite's HTML
// transform, which is why.
// The same path as BLANK_PAGE_PATH in src/testpanel/texts.ts; not imported, because a source file
// imported here makes Vite warn about the config's module format.
const BLANK_PAGE_PATH = '/__test/'

function blankPage(): Plugin {
  const html =
    '<!doctype html><html lang="da"><head><meta charset="utf-8"></head>' +
    '<body><script type="module" src="/src/testpanel/blankEntry.ts"></script></body></html>'
  return {
    name: 'testpanel-blank-page',
    configureServer(server) {
      server.middlewares.use((req, res, next) => {
        const path = (req.url ?? '').split('?')[0]
        if (path !== BLANK_PAGE_PATH && path !== BLANK_PAGE_PATH.slice(0, -1)) return next()
        res.setHeader('Content-Type', 'text/html; charset=utf-8')
        res.setHeader('Cache-Control', 'no-store')
        res.end(html)
      })
    },
  }
}

export default defineConfig(({ command, mode }) => {
  // The one compile-time gate for the test panel: a literal `false` in every production build,
  // whatever its mode, and in vitest. Product code reaches panel code only through it, in
  // src/main.tsx and src/pages/LoginPage.tsx.
  const testPanel = command === 'serve' && mode === 'testpanel'
  return {
    plugins: [react(), ...(testPanel ? [blankPage()] : [])],
    define: { __TESTPANEL__: JSON.stringify(testPanel) },
    server: {
      port: testPanel ? 3002 : 3000,
      strictPort: testPanel,
      host: testPanel ? 'localhost' : undefined,
      proxy: {
        '/api': 'http://localhost:5100'
      }
    },
    // S126 / F6 — `preview` needs its OWN proxy block; the `server` one above does not apply to it.
    // Without this, the production build cannot be driven against the real API at all, so any
    // route-transition timing had to be taken against the dev server — where unminified, on-demand
    // module transform inflates exactly the chunk-load interval F6 is trying to measure. Measuring the
    // artifact users actually receive is the point.
    preview: {
      port: 3001,
      proxy: {
        '/api': 'http://localhost:5100'
      }
    },
    test: {
      globals: true,
      environment: 'jsdom',
      setupFiles: ['./src/test/setup.ts'],
      css: { modules: { classNameStrategy: 'non-scoped' } },
      // Vitest owns the component tier (src/**); the Playwright E2E specs live in
      // e2e/** and import @playwright/test (incompatible with the vitest runner).
      // Scope the runner to src so the two tiers never collide (SPRINT-82 R7).
      include: ['src/**/*.{test,spec}.{ts,tsx}'],
      // S82/8204: the suite grew (the new userEvent-heavy approval-a11y + MyPeriods
      // tests push the full run to ~200s); under vitest's default parallel pool the
      // heaviest userEvent tests (SkemaPage "page chrome", the ApprovalDashboard
      // reject cross-flows) stretch past the default 5s per-test ceiling under load
      // and time out — even though each passes in <1s in isolation. This is the
      // documented FAIL-002/SkemaPage load-contention flake class, not a code defect.
      // CI's `frontend-build` runs `vitest run` with NO retries, so a tight ceiling
      // reds the gated job. Raise the ceiling (it only bounds genuinely-long tests;
      // no penalty for the fast majority) so the suite is reliably green under load.
      testTimeout: 30000,
      hookTimeout: 30000,
    }
  }
})
