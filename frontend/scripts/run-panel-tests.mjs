// The one command for the test panel's browser tests (S151, PC-13):
//
//   npm --prefix frontend run test:panel [-- --own-answers-only]
//
// It runs the demo-stack journeys (AC-1, AC-1b, AC-2's attribution checks) and the own-answers
// tests (AC-2's second-tab cases, AC-3) with playwright.testpanel.config.ts, and prints the commit
// it ran against, whether the working folder was clean, the date and the counts per criterion.
// Never run by CI: the panel is test equipment, and the demo people exist only in a Docker stack.
//
// Order: prerequisites first (every missing one named with the command that installs it, all in one
// list), then the guaranteed month from the manifest the demo load used, then the three people's
// months in the database (read only), then the tests. Nothing here writes to the database.
// `--own-answers-only` skips the demo stack's checks (Docker, .NET, the manifest, the database):
// the own-answers tests supply their own answers and need none of them.
// Exit status: 0 only when every prerequisite is there, every test ran, and every test passed: a
// skipped test, one that did not run and one expected to fail each fail the run, in any group, and so
// does a run with fewer tests than MIN_TESTS.
import { spawnSync } from 'node:child_process'
import fs from 'node:fs'
import net from 'node:net'
import path from 'node:path'
import { fileURLToPath, pathToFileURL } from 'node:url'

const frontend = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')
const repo = path.resolve(frontend, '..')
const ownOnly = process.argv.includes('--own-answers-only')

const MANIFEST = path.join(repo, 'tools', 'StatsTid.DemoSeed', '.local', 'demo-manifest.rolling.json')
const CAST = path.join(frontend, 'src', 'testpanel', 'testpanel-cast.json')
const REPORT_DIR = path.join(frontend, 'playwright-report', 'testpanel')
const REPORT = path.join(REPORT_DIR, 'report.json')
const CONFIG = 'playwright.testpanel.config.ts'
const RELOAD = "reload the demo (the launch recipe's Step 2: down -v, then the rolling reseed)"

const run = (cmd, args, options = {}) => spawnSync(cmd, args, { encoding: 'utf8', ...options })
const out = result => (result.stdout ?? '').trim()

function fail(lines) {
  for (const line of lines) console.error(line)
  process.exit(1)
}

// ── 1. Prerequisites ────────────────────────────────────────────────────────────────────────
async function prerequisites() {
  const missing = []
  if (!ownOnly) {
    const docker = run('docker', ['info'])
    if (docker.error?.code === 'ENOENT') {
      missing.push('Docker is not installed: winget install Docker.DockerDesktop')
    } else if (docker.status !== 0) {
      missing.push('Docker is not running: Start-Process "C:\\Program Files\\Docker\\Docker\\Docker Desktop.exe" (then wait until `docker info` answers)')
    }
    // The repository pins the SDK (global.json), so the check runs from the repository root.
    const dotnet = run('dotnet', ['--version'], { cwd: repo })
    if (dotnet.error || dotnet.status !== 0) {
      missing.push('The .NET SDK the repository pins (global.json: 10.0.100) is not available: winget install Microsoft.DotNet.SDK.10')
    }
  }
  const packages = fs.existsSync(path.join(frontend, 'node_modules', '@playwright', 'test', 'package.json'))
  if (!packages) missing.push('The node packages are not installed: npm --prefix frontend ci')
  if (packages) {
    // Launch the browser the tests will use: a headless run uses Playwright's separate headless
    // shell, so a file check on one install folder could pass while the other is missing.
    try {
      const playwright = await import('@playwright/test')
      const chromium = playwright.chromium ?? playwright.default?.chromium
      const browser = await chromium.launch()
      await browser.close()
    } catch {
      missing.push("Playwright's browser is not installed: npm --prefix frontend exec -- playwright install chromium")
    }
  }
  if (missing.length > 0) {
    fail(['Cannot run the panel tests yet. Missing:', ...missing.map(m => `  - ${m}`), '', 'Nothing was run.'])
  }
}

// ── 2. The guaranteed month, from the manifest the load used ─────────────────────────────────
function guaranteedMonth(people) {
  if (!fs.existsSync(MANIFEST)) {
    fail([`The demo manifest is missing (${path.relative(repo, MANIFEST)}): ${RELOAD}.`, 'Nothing was run.'])
  }
  const manifest = JSON.parse(fs.readFileSync(MANIFEST, 'utf8'))
  const ref = /^(\d{4})-(\d{2})-\d{2}$/.exec(manifest.referenceDate ?? '')
  if (!ref) fail([`The manifest has no usable referenceDate (${manifest.referenceDate}): ${RELOAD}.`, 'Nothing was run.'])
  // The loader guarantees the month before its reference date, never "last month" from today.
  let year = Number(ref[1])
  let month = Number(ref[2]) - 1
  if (month === 0) { month = 12; year -= 1 }
  const problems = []
  for (const person of people) {
    const found = (manifest.activity ?? []).find(a => a.employeeId === person.username && a.year === year && a.month === month)
    if (!found) problems.push(`${person.name} (${person.username}): the manifest has no activity for ${year}-${String(month).padStart(2, '0')} (a skipped guarantee)`)
    else if (found.periodOutcome !== person.guaranteedMonth) problems.push(`${person.name} (${person.username}): the manifest says ${found.periodOutcome}, the cast expects ${person.guaranteedMonth}`)
  }
  if (problems.length > 0) fail(['The guaranteed month is not in the manifest as the tests need it:', ...problems.map(p => `  - ${p}`), `Fix: ${RELOAD}.`, 'Nothing was run.'])
  return { year, month }
}

// ── 3. The three people's months, in the database (read only) ────────────────────────────────
function psql(sql) {
  if (!/^\s*select\b/i.test(sql)) throw new Error(`the panel command only reads the database: ${sql}`)
  return run('docker', ['exec', '-i', 'statstid-postgres', 'psql', '-U', 'statstid', '-d', 'statstid', '-At', '-c', sql])
}

function checkDatabase(people, { year, month }) {
  const first = `${year}-${String(month).padStart(2, '0')}-01`
  const next = month === 12 ? `${year + 1}-01-01` : `${year}-${String(month + 1).padStart(2, '0')}-01`
  const lines = []
  const problems = []
  for (const person of people) {
    // Dorte's month (NONE) writes no approval_periods row: her work time shows the demo is loaded.
    // The others' rows exist whatever their status is now (the tests repair the status themselves).
    const sql = person.guaranteedMonth === 'NONE'
      ? `SELECT count(*) FROM work_time_projection WHERE employee_id = '${person.username}' AND date >= '${first}' AND date < '${next}' AND cleared_by_outbox_id IS NULL`
      : `SELECT status FROM approval_periods WHERE employee_id = '${person.username}' AND period_start = '${first}'`
    const res = psql(sql)
    if (res.error || res.status !== 0) {
      const err = `${res.stderr ?? ''}${res.error ?? ''}`
      if (/No such container|is not running|Cannot connect|error during connect/i.test(err)) {
        fail(['The demo database cannot be reached: the stack is not up (container statstid-postgres).',
          "Start it with the launch recipe's Step 1: docker compose -f docker/docker-compose.yml up -d --build  (not a reload).",
          'Nothing was run.'])
      }
      fail([`The database read failed: ${err.trim()}`, 'Nothing was run.'])
    }
    const value = out(res)
    if (person.guaranteedMonth === 'NONE') {
      if (!(Number(value) > 0)) problems.push(`${person.name}: no work time in ${first.slice(0, 7)}`)
      else lines.push(`  ${person.name}: work time on ${value} days`)
    } else if (value === '') {
      problems.push(`${person.name}: no approval period for ${first.slice(0, 7)}`)
    } else {
      lines.push(`  ${person.name}: ${value}`)
    }
  }
  if (problems.length > 0) fail(['The guaranteed months are not in the database:', ...problems.map(p => `  - ${p}`), `Fix: ${RELOAD}.`, 'Nothing was run.'])
  return lines
}

// ── 4. Run ───────────────────────────────────────────────────────────────────────────────────
function playwrightCli(args, options = {}) {
  return run(process.execPath, [path.join(frontend, 'node_modules', '@playwright', 'test', 'cli.js'), ...args], { cwd: frontend, ...options })
}

const projectFlags = ownOnly ? ['--project=own-answers'] : []

function listedTests() {
  const res = playwrightCli(['test', '-c', CONFIG, '--list', '--reporter=json', ...projectFlags], { maxBuffer: 64 * 1024 * 1024 })
  if (res.status !== 0) fail(['The tests could not be listed (a file does not load):', `${res.stderr ?? ''}${res.stdout ?? ''}`.trim()])
  return collect(JSON.parse(res.stdout)).length
}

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

const criterionOf = title => /^\[(AC-\d+b?)\]/.exec(title)?.[1] ?? 'other'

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

/** The fewest tests a run must have: a spec file that is no longer collected leaves the list and the
    report agreeing. Raise these when a test is added; lower them only when one is removed on purpose. */
export const MIN_TESTS = { ownAnswers: 33, all: 38 }

/** Whether the run passed, over every collected test, under a criterion row or not: Playwright exits 0
    for a skipped or expected-to-fail one. The rows' own counts are judged where they are printed. */
export function verdict(tests, { exitStatus, listed, ownOnly }) {
  const notPassed = tests.map(t => ({ project: t.project, title: t.title, why: problemOf(t) })).filter(t => t.why !== null)
  const tooFew = tests.length < (ownOnly ? MIN_TESTS.ownAnswers : MIN_TESTS.all)
  return { ok: exitStatus === 0 && tests.length === listed && !tooFew && notPassed.length === 0, tooFew, notPassed }
}

function portListening(port) {
  return new Promise(resolve => {
    const socket = net.createConnection({ port, host: 'localhost' })
    socket.setTimeout(1000)
    socket.once('connect', () => { socket.destroy(); resolve(true) })
    socket.once('error', () => resolve(false))
    socket.once('timeout', () => { socket.destroy(); resolve(false) })
  })
}

async function main() {
  const cast = JSON.parse(fs.readFileSync(CAST, 'utf8'))
  const guaranteed = cast.people.filter(p => p.guaranteedMonth)

  await prerequisites()
  let month = null
  let dbLines = []
  if (!ownOnly) {
    month = guaranteedMonth(guaranteed)
    dbLines = checkDatabase(guaranteed, month)
  }
  const expected = listedTests()

  // The commit printed below must be the code tested: Playwright always starts this checkout's own panel
  // server (reuseExistingServer is off), which needs port 3002 free.
  if (await portListening(3002)) {
    fail(['Something is already listening on port 3002, most likely a panel server (`npm run dev:test` from this or another checkout).',
      'Stop it and run the command again: the tests start their own server, so the commit printed is the code tested.',
      'Nothing was run.'])
  }

  const commit = out(run('git', ['rev-parse', 'HEAD'], { cwd: repo }))
  const dirty = (run('git', ['status', '--porcelain'], { cwd: repo }).stdout ?? '').split(/\r?\n/).filter(Boolean)
  // Tracked files only, printed in full: whether the code tested differs from the commit.
  const tracked = run('git', ['status', '--porcelain', '--untracked-files=no'], { cwd: repo })
  console.log(`Commit:  ${commit}`)
  console.log(`Working folder: ${dirty.length === 0 ? 'clean' : `NOT clean (${dirty.length} paths)`}`)
  for (const line of dirty.slice(0, 20)) console.log(`  ${line}`)
  console.log('git status --porcelain --untracked-files=no:')
  if (tracked.status !== 0) console.log(`  (failed: ${(tracked.stderr ?? tracked.error ?? '').toString().trim()})`)
  else if (out(tracked) === '') console.log('  (printed nothing)')
  else console.log(tracked.stdout.trimEnd())
  console.log(`Started: ${new Date().toString()}`)
  if (month) {
    console.log(`Guaranteed month (from the manifest): ${month.year}-${String(month.month).padStart(2, '0')}`)
    for (const line of dbLines) console.log(line)
  }
  console.log(ownOnly ? 'Group: own answers only (--own-answers-only)' : 'Groups: demo stack and own answers')
  console.log('')

  fs.rmSync(REPORT, { force: true })
  const env = { ...process.env }
  if (month) env.TESTPANEL_GUARANTEED_MONTH = `${month.year}-${String(month.month).padStart(2, '0')}`
  const result = playwrightCli(['test', '-c', CONFIG, ...projectFlags], { env, stdio: 'inherit' })

  // ── 5. Print ─────────────────────────────────────────────────────────────────────────────────
  console.log('')
  if (!fs.existsSync(REPORT)) fail(['No report was written: the run did not finish.'])
  const tests = collect(JSON.parse(fs.readFileSync(REPORT, 'utf8')))
  const groups = [
    ['demo stack', 'demo-stack', ['AC-1', 'AC-1b', 'AC-2']],
    ['own answers', 'own-answers', ['AC-1', 'AC-2', 'AC-3']],
  ]
  const judged = verdict(tests, { exitStatus: result.status, listed: expected, ownOnly })
  let ok = judged.ok
  console.log(`Counts per criterion (passed / total):`)
  for (const [label, project, criteria] of groups) {
    for (const criterion of criteria) {
      if (ownOnly && project === 'demo-stack') {
        console.log(`  ${label.padEnd(12)} ${criterion.padEnd(6)} not run (--own-answers-only)`)
        continue
      }
      const c = tally(tests, project, criterion)
      if (c.passed !== c.total || c.total === 0) ok = false
      console.log(`  ${label.padEnd(12)} ${criterion.padEnd(6)} ${c.passed} / ${c.total} passed${c.failed ? `, ${c.failed} failed` : ''}${c.notRun ? `, ${c.notRun} did not run` : ''}`)
    }
  }
  // A test under no row above is not in the counts: name how many there are.
  const rowless = tests.filter(t => !groups.some(([, project, criteria]) => t.project === project && criteria.includes(criterionOf(t.title))))
  if (rowless.length > 0) console.log(`  ${'other'.padEnd(12)} ${''.padEnd(6)} ${rowless.filter(t => problemOf(t) === null).length} / ${rowless.length} passed (tests under no criterion row)`)
  const handovers = tests.reduce((n, t) => n + t.annotations.filter(a => a.type === 'handover').length, 0)
  console.log(`Handovers (a page handing the tab lock to the next; each asserted to show no second-tab notice): ${handovers}`)
  if (tests.length !== expected) console.log(`Tests that should have run: ${expected}; in the report: ${tests.length}`)
  if (judged.tooFew) console.log(`Too few tests: ${tests.length}, at least ${ownOnly ? MIN_TESTS.ownAnswers : MIN_TESTS.all} must run (MIN_TESTS).`)
  if (judged.notPassed.length > 0) {
    console.log(`${judged.notPassed.length} test(s) not passed:`)
    for (const t of judged.notPassed) console.log(`  ${t.project}: ${t.title} (${t.why})`)
  }
  console.log(`Finished: ${new Date().toString()}`)
  console.log(`RESULT: ${ok ? 'PASS' : 'FAIL'}${ownOnly ? ' (own answers only)' : ''} at ${commit.slice(0, 12)}, working folder ${dirty.length === 0 ? 'clean' : 'not clean'}`)
  process.exit(ok ? 0 : 1)
}

// Only as a command: a vitest case imports the verdict's functions.
if (process.argv[1] && pathToFileURL(path.resolve(process.argv[1])).href === import.meta.url) await main()
