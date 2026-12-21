// Every text only the panel shows is on the boundary script's term list (PC-8, AC-5), so the
// production-build search cannot miss one. The script lives outside src/, so it is read with
// import.meta.glob (the house way, dayAllocationParity.test.ts) and a non-vacuity check.
// Kind N (S151, AC-5); mutation in the report (TASK-15114).
// Red conditions: each case goes red under its own named mutation (M-10, B-a, F2-* in the TASK-15114
// report), never by reverting the file.
import { describe, expect, it } from 'vitest'
import * as texts from '../texts'

interface BoundaryScript {
  ABSENT_TERMS: string[]
  PRESENT_TERMS: string[]
  scanFiles(files: { rel: string; text?: string }[]): {
    absent: { term: string; hits: { file: string; matched: string }[] }[]
    present: { term: string; hits: unknown[] }[]
  }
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
  })})

describe('the boundary scanner (scanFiles, which scanBuild runs over a build folder)', () => {
  /** One script holding the given content plus the product's own notice. */
  const build = (content: string) => [{ rel: 'index.js', text: `const a="Log ud alligevel";${content}` }]
  const found = (files: ReturnType<typeof build>) =>
    script.scanFiles(files).absent.filter(a => a.hits.length > 0).map(a => a.term)

  it('finds a term written with an upper-case escape, a lower-case \\x escape and a \\u{…} escape', () => {
    expect(found(build('const b="allerede \\u00c5ben i en anden fane"'))).toEqual(['allerede åben i en anden fane'])
    expect(found(build('const b="En \\u00e6ndring siden appen blev indl\\xe6st"'))).toEqual(['En ændring siden appen blev indlæst'])
    expect(found(build('const b="allerede \\u{e5}ben i en anden fane"'))).toEqual(['allerede åben i en anden fane'])
  })

  it('finds a term behind a doubled backslash and one written with a combining mark (Fable c2 N-1)', () => {
    expect(found(build('const b="allerede \\\\u00e5ben i en anden fane"'))).toEqual(['allerede åben i en anden fane'])
    expect(found(build('const b="allerede a\u030Aben i en anden fane"'))).toEqual(['allerede åben i en anden fane'])
  })

  it('finds an upper-case non-ASCII letter written raw, and a clean build finds nothing', () => {
    expect(found(build('const b="ALLEREDE ÅBEN I EN ANDEN FANE"'))).toEqual(['allerede åben i en anden fane'])
    const clean = script.scanFiles(build('const b=1'))
    expect(clean.absent.every(a => a.hits.length === 0)).toBe(true)
    expect(clean.present[0].hits.length).toBeGreaterThan(0)
  })
})
