// Every text only the panel shows is on the boundary script's term list (PC-8, AC-5), so the
// production-build search cannot miss one. The script lives outside src/, so it is read with
// import.meta.glob (the house way, dayAllocationParity.test.ts) and a non-vacuity check.
// Kind N (S151, AC-5); mutation in the report (TASK-15114).
import { describe, expect, it } from 'vitest'
import * as texts from '../texts'

interface BoundaryScript {
  ABSENT_TERMS: string[]
  PRESENT_TERMS: string[]
  termVariants(term: string): string[]
}

const found = import.meta.glob('../../../scripts/check-build-boundary.mjs', { eager: true })
const script = Object.values(found)[0] as BoundaryScript

/** Texts the product also shows: the production build rightly carries them, so they are not on the list. */
const PRODUCT_TEXTS = ['STAY', 'RENEWAL_RETRY']

const CONTRACT_STRINGS = [
  'Testpanel',
  'Anden demobruger',
  'Skift til min leder',
  'Tilbage til medarbejderen',
  'Skifter bruger',
  'Skiftet er stoppet',
  'Skift alligevel',
  'allerede åben i en anden fane',
  'Fornyer login',
  'Login kunne ikke fornyes',
]

const covers = (value: string) =>
  script.ABSENT_TERMS.some(term => value.toLowerCase().includes(term.toLowerCase()))

describe('the boundary script\'s term list', () => {
  it('every export of the text module is on the boundary script\'s term list, except the named product texts', () => {
    const exported = Object.entries(texts)
    expect(exported.length).toBeGreaterThan(20) // not vacuous
    for (const [name, value] of exported) {
      expect(typeof value, name).toBe('string')
      if (PRODUCT_TEXTS.includes(name)) continue
      expect(covers(value), `${name}: ${value}`).toBe(true)
    }
    // The named product texts exist, so the exclusion list names something real.
    for (const name of PRODUCT_TEXTS) expect(Object.keys(texts)).toContain(name)
  })

  it('the contract strings, the blank page path, the cast and the present term are on the list', () => {
    for (const term of CONTRACT_STRINGS) expect(script.ABSENT_TERMS, term).toContain(term)
    for (const term of ['demo_styx1', 'demo_admin', 'testpanel', texts.BLANK_PAGE_PATH]) {
      expect(script.ABSENT_TERMS, term).toContain(term)
    }
    expect(script.PRESENT_TERMS).toEqual(['Log ud alligevel'])
  })

  it('a term with a non-ASCII character is also searched in its escaped forms', () => {
    const variants = script.termVariants('allerede åben')
    expect(variants).toContain('allerede åben')
    expect(variants).toContain('allerede \\u00e5ben')
    expect(variants).toContain('allerede \\xe5ben')
  })
})
