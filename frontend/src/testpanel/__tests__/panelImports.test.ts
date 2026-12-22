// The product does not depend on the test panel (AC-5, PAT-033): outside src/testpanel/ only the two
// gated places (main.tsx, LoginPage.tsx) may name it. The build search (check-build-boundary.mjs)
// looks for the panel's texts, and some panel files have none, so an import of one of those would
// pass it; this reads the source instead.
// Red condition: any other import of testpanel/ or use of __TESTPANEL__ in a file under src/.
import { describe, expect, it } from 'vitest'

// Keys are relative to this file: './' and '../' are the panel's own files, '../../' is the rest of src.
const sources = import.meta.glob('../../**/*.{ts,tsx,js,jsx}', { query: '?raw', import: 'default', eager: true }) as Record<string, string>

/** A quoted module path with a `testpanel` segment (`import`, `import()`, `export from`), or the gate. */
const NAMES_THE_PANEL = /['"`][^'"`\n]*\/testpanel(?:\/[^'"`\n]*)?['"`]|__TESTPANEL__/
const COMMENT_LINE = /^\s*(\/\/|\/\*|\*)/

describe('product code and the test panel', () => {
  it('names the panel only in the gated lines of main.tsx and LoginPage.tsx', () => {
    const product = Object.entries(sources).filter(([path]) => path.startsWith('../../'))
    // Not vacuous: the product's files are read, with their contents.
    expect(product.length).toBeGreaterThan(100)
    const found = product.flatMap(([path, text]) =>
      text
        .split(/\r?\n/)
        .filter(line => !COMMENT_LINE.test(line) && NAMES_THE_PANEL.test(line))
        .map(line => `${path.slice('../../'.length)}: ${line.trim()}`),
    )
    expect(found.sort()).toEqual([
      "main.tsx: if (__TESTPANEL__) {",
      "main.tsx: void import('./testpanel/start').then(m => m.startPanel(startApp))",
      "pages/LoginPage.tsx: const CastList = __TESTPANEL__ ? lazy(() => import('../testpanel/CastList')) : null",
    ])
  })
})
