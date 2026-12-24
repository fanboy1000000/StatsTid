// S157 / TASK-15710 (ruling 92): the offer's button is `aria-disabled` while it sends, so that it
// keeps the focus; the library's Button gives that state its disabled look.
import { describe, it, expect } from 'vitest'

type NodeFs = { readFileSync(path: string, encoding: 'utf8'): string }
const { readFileSync } = (await import(/* @vite-ignore */ 'node:fs' as string)) as unknown as NodeFs

// jsdom applies no CSS modules, so the rules are read from the file.
const css = readFileSync('src/components/ui/Button.module.css', 'utf8')

describe('Button: a busy, aria-disabled button looks busy (TASK-15710)', () => {
  // Catches: a busy button that looks clickable, at rest or under the pointer.
  it('has the disabled look, and no hover or pressed colour', () => {
    expect(css).toMatch(/\.button:disabled,\s*\.button\[aria-disabled='true'\]\s*\{[^}]*opacity: 0\.5;[^}]*cursor: not-allowed;/)
    const pointerRules = css.match(/^.*:(hover|active)[^{]*\{/gm) ?? []
    expect(pointerRules.length).toBeGreaterThan(0)
    for (const rule of pointerRules) expect(rule).toContain(":not([aria-disabled='true'])")
  })
})
