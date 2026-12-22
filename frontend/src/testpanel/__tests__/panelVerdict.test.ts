// @vitest-environment node
// The panel command's verdict (scripts/run-panel-tests.mjs) over made-up Playwright JSON reports: a
// test that was skipped, did not run, is expected to fail or was flaky fails the run, and so does a
// run with fewer tests than it must have. The script lives outside src/, so it is read with
// import.meta.glob, as boundaryTerms.test.ts does.
// Red condition: any of those reports being judged a pass.
import { describe, expect, it } from 'vitest'

interface Verdict {
  ok: boolean
  tooFew: boolean
  notPassed: { title: string; why: string }[]
}

interface Command {
  MIN_TESTS: { ownAnswers: number; all: number }
  collect(report: unknown): unknown[]
  problemOf(test: unknown): string | null
  tally(tests: unknown[], project: string, criterion: string): { total: number; passed: number; notRun: number; failed: number }
  verdict(tests: unknown[], run: { exitStatus: number; listed: number; ownOnly: boolean }): Verdict
}

const found = import.meta.glob('../../../scripts/run-panel-tests.mjs', { eager: true })
const command = Object.values(found)[0] as Command

const spec = (title: string, status = 'expected', expectedStatus = 'passed', results: unknown[] = [{}]) => ({
  title,
  tests: [{ projectName: 'own-answers', status, expectedStatus, annotations: [], results }],
})
/** A report as Playwright nests it: one suite per file, a describe block as a suite inside it. */
const report = (...files: ReturnType<typeof spec>[][]) => ({
  suites: files.map(specs => ({ specs: specs.slice(0, 1), suites: [{ specs: specs.slice(1) }] })),
})
const passing = (n: number) => Array.from({ length: n }, (_, i) => spec(`[AC-3] passes ${i}`))

describe('the panel command\'s verdict', () => {
  const full = () => command.MIN_TESTS.ownAnswers
  const judge = (files: ReturnType<typeof spec>[][], exitStatus = 0) => {
    const tests = command.collect(report(...files))
    return command.verdict(tests, { exitStatus, listed: tests.length, ownOnly: true })
  }

  it('passes a run of exactly the tests there must be, all passed', () => {
    expect(command.MIN_TESTS).toEqual({ ownAnswers: 33, all: 38 })
    expect(judge([passing(20), passing(13)])).toEqual({ ok: true, tooFew: false, notPassed: [] })
  })

  it.each([
    ['skipped', spec('[AC-3] x', 'skipped', 'skipped'), 'was skipped or did not run'],
    ['not run', spec('[AC-3] x', 'skipped', 'passed', []), 'was skipped or did not run'],
    ['without a result', spec('[AC-3] x', 'expected', 'passed', []), 'did not run'],
    ['expected to fail', spec('[AC-3] x', 'expected', 'failed'), 'is expected to fail'],
    ['flaky', spec('[AC-3] x', 'flaky'), 'failed'],
    ['failed, under no criterion', spec('no criterion', 'unexpected'), 'failed'],
  ])('fails a run with a test that is %s', (_name, bad, why) => {
    const result = judge([passing(full()), [bad]])
    expect(result.ok).toBe(false)
    expect(result.notPassed).toEqual([expect.objectContaining({ why })])
  })

  it('fails a run in which a file is missing, though the list and the report agree', () => {
    expect(judge([passing(20)])).toEqual({ ok: false, tooFew: true, notPassed: [] })
  })

  it('needs every test of both groups without --own-answers-only', () => {
    const tests = command.collect(report(passing(37)))
    expect(command.verdict(tests, { exitStatus: 0, listed: 37, ownOnly: false }).tooFew).toBe(true)
  })

  it('fails on Playwright\'s own exit status and on a report that differs from the list', () => {
    expect(judge([passing(full())], 1).ok).toBe(false)
    const tests = command.collect(report(passing(full())))
    expect(command.verdict(tests, { exitStatus: 0, listed: full() + 1, ownOnly: true }).ok).toBe(false)
  })

  it('counts a criterion row by the same rule', () => {
    const tests = command.collect(report([spec('[AC-3] a'), spec('[AC-3] b', 'expected', 'failed'), spec('[AC-3] c', 'skipped', 'skipped', [])]))
    expect(command.tally(tests, 'own-answers', 'AC-3')).toEqual({ total: 3, passed: 1, notRun: 1, failed: 1 })
  })
})
