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
/** In order: an escaped character (a regex literal's `\/`), a string, a block comment, a line comment.
    Escapes and strings are matched first so that a `//` or `/*` inside them starts no comment. */
const TOKEN = /(\\.|'(?:\\.|[^'\\\n])*'|"(?:\\.|[^"\\\n])*"|`(?:\\.|[^`\\])*`)|\/\*[\s\S]*?\*\/|\/\/[^\n]*/g

/** The lines of a source text that name the panel in code. */
function linesNamingThePanel(text: string): string[] {
  return text
    .replace(TOKEN, (_comment, code: string | undefined) => code ?? ' ')
    .split(/\r?\n/)
    .filter(line => NAMES_THE_PANEL.test(line))
    .map(line => line.trim())
}

describe('product code and the test panel', () => {
  const IMPORT = "import { installRequestRecorder } from '../testpanel/requestRecord'"

  it('sees an import behind a block comment on the same line', () => {
    const line = `/* eslint-disable-next-line */ ${IMPORT}`
    expect(linesNamingThePanel(line)).toEqual([IMPORT])
  })

  it('sees code after a string that holds //, /* or an escaped quote', () => {
    for (const before of ["const a = 'http://x';", 'const b = "/*";', 'const c = `it\\\`s // here`;', 'const d = /^\\/api\\/*/;']) {
      expect(linesNamingThePanel(`${before} ${IMPORT}`), before).toHaveLength(1)
    }
  })

  it('does not count what a comment says', () => {
    const text = [`// ${IMPORT}`, '/* __TESTPANEL__', `   ${IMPORT}`, '*/', `const x = 1 // ${IMPORT}`, `const y = /* ${IMPORT} */ 2`]
    expect(linesNamingThePanel(text.join('\n'))).toEqual([])
  })

  it('names the panel only in the gated lines of main.tsx and LoginPage.tsx', () => {
    const product = Object.entries(sources).filter(([path]) => path.startsWith('../../'))
    // Not vacuous: the product's files are read, with their contents.
    expect(product.length).toBeGreaterThan(100)
    const found = product.flatMap(([path, text]) =>
      linesNamingThePanel(text).map(line => `${path.slice('../../'.length)}: ${line}`),
    )
    expect(found.sort()).toEqual([
      "main.tsx: if (__TESTPANEL__) {",
      "main.tsx: void import('./testpanel/start').then(m => m.startPanel(startApp))",
      "pages/LoginPage.tsx: const CastList = __TESTPANEL__ ? lazy(() => import('../testpanel/CastList')) : null",
    ])
  })
})
