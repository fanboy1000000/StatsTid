// The blank page's path is written in two places: texts.ts (BLANK_PAGE_PATH, which the boundary
// search carries) and vite.config.ts (the dev-server middleware, which cannot import it without a
// Vite config warning). This holds them equal. Kind N (S151, PC-6, PC-8).
// Red condition: red under the named mutation VC-1 (the config's literal changed) in the
// TASK-15114 report, never by reverting the file.
import { describe, expect, it } from 'vitest'
import { BLANK_PAGE_PATH } from '../texts'

const found = import.meta.glob('../../../vite.config.ts', { query: '?raw', import: 'default', eager: true })
const config = Object.values(found)[0] as string

describe('vite.config.ts', () => {
  it("serves the blank page at the text module's BLANK_PAGE_PATH", () => {
    expect(config.length).toBeGreaterThan(500) // the file was read
    expect(config).toContain(`const BLANK_PAGE_PATH = '${BLANK_PAGE_PATH}'`)
    // The blank page loads this entry (Fable c2 N-3); a rename would leave the page without its script.
    expect(config).toContain('/src/testpanel/blankEntry.ts')
  })
})
