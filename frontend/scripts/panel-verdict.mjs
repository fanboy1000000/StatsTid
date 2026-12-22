// The panel command's verdict over a Playwright JSON report (run-panel-tests.mjs), apart from the
// command so that a vitest case can import it without running anything.

/** Every test of a Playwright JSON report: its project, title, status and annotations. */
export function collect(report) {
  const tests = []
  const walk = suite => {
    for (const spec of suite.specs ?? []) {
      for (const t of spec.tests ?? []) {
        tests.push({ title: spec.title, project: t.projectName, status: t.status, expectedStatus: t.expectedStatus, annotations: t.annotations ?? [], results: t.results ?? [] })
      }
    }
    for (const child of suite.suites ?? []) walk(child)
  }
  for (const suite of report.suites ?? []) walk(suite)
  return tests
}

export const criterionOf = title => /^\[(AC-\d+b?)\]/.exec(title)?.[1] ?? 'other'

/** Why a test does not count as passed, or null when it does. */
export function problemOf(t) {
  if (t.expectedStatus === 'failed') return 'is expected to fail'
  if (t.status === 'skipped') return 'was skipped or did not run'
  if (t.results.length === 0) return 'did not run'
  return t.status === 'expected' ? null : 'failed'
}

export function tally(tests, project, criterion) {
  const mine = tests.filter(t => t.project === project && criterionOf(t.title) === criterion)
  const passed = mine.filter(t => problemOf(t) === null).length
  const notRun = mine.filter(t => t.status === 'skipped' || t.results.length === 0).length
  return { total: mine.length, passed, notRun, failed: mine.length - passed - notRun }
}

/** How many tests a run must have, exactly: a spec file that is no longer collected leaves the list and
    the report agreeing. Adding or removing a panel test means changing these numbers. */
export const EXPECTED_TESTS = { ownAnswers: 33, all: 38 }

/** Whether the run passed, over every collected test, under a criterion row or not: Playwright exits 0
    for a skipped or expected-to-fail one. The rows' own counts are judged where they are printed. */
export function verdict(tests, { exitStatus, listed, ownOnly }) {
  const notPassed = tests.map(t => ({ project: t.project, title: t.title, why: problemOf(t) })).filter(t => t.why !== null)
  const wrongCount = tests.length !== (ownOnly ? EXPECTED_TESTS.ownAnswers : EXPECTED_TESTS.all)
  return { ok: exitStatus === 0 && tests.length === listed && !wrongCount && notPassed.length === 0, wrongCount, notPassed }
}
