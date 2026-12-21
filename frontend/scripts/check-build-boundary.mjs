// AC-5 / PC-7 / P-3: the test panel must not be in anything that would be shipped.
//
// Searches the file names and contents of two production builds: `frontend/dist` (the default
// build, made by `npm run build`) and a `vite build --mode testpanel` build this script makes
// itself into a temporary folder outside the repository and removes afterwards. Each build must
// carry none of ABSENT_TERMS and must carry every PRESENT_TERMS entry. It prints every term it
// checked, and for each hit the file and the string that matched.
//
// A minifier may write non-ASCII characters as escapes (\u00e5, \xe5), so file contents are decoded (decodeEscapes)
// before they are case-folded and matched, which finds mixed encodings and upper-case letters too.
//
// Run from frontend/ after `npm run build`:  node scripts/check-build-boundary.mjs
import { spawnSync } from 'node:child_process'
import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { fileURLToPath, pathToFileURL } from 'node:url'

/** Only the panel contains these (PC-8: every panel-only text in src/testpanel/texts.ts is covered
    by a term here; a vitest case checks it). Contract strings first, then the other panel texts. */
export const ABSENT_TERMS = [
  'demo_styx1',
  'demo_admin',
  '/__test/',
  'testpanel',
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
  // The panel's other texts.
  'Skift til anden demobruger',
  'Det der ventede på at blive gemt',
  'En ændring siden appen blev indlæst',
  'Skiftet mislykkedes',
  'Til login-siden',
  'Adgangskode for alle demobrugere',
  'Demodata ligger i den forrige måned',
  'Højere roller ser også alle lavere faner',
  'Udfyld login som',
]

/** The product's own notice (the registry's "Log ud"); every build must carry it. */
export const PRESENT_TERMS = ['Log ud alligevel']

const TEXT_EXTENSIONS = new Set(['.js', '.mjs', '.css', '.html', '.json', '.svg', '.txt', '.map', '.webmanifest'])

/** Writes the escapes a bundle may use for a character as the character itself: \uXXXX, \u{…}, \xXX, with any
    run of backslashes in front (a doubled one appears in source maps and in JSON-embedded scripts); then normalises to
    NFC, so a letter written as a base letter plus a combining mark matches its single-character form. */
export function decodeEscapes(text) {
  return text
    .replace(/\\+u\{([0-9a-fA-F]+)\}/g, (m, h) => (parseInt(h, 16) <= 0x10ffff ? String.fromCodePoint(parseInt(h, 16)) : m))
    .replace(/\\+u([0-9a-fA-F]{4})/g, (_, h) => String.fromCharCode(parseInt(h, 16)))
    .replace(/\\+x([0-9a-fA-F]{2})/g, (_, h) => String.fromCharCode(parseInt(h, 16)))
    .normalize('NFC')
}

function listFiles(dir) {
  const out = []
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const full = path.join(dir, entry.name)
    if (entry.isDirectory()) out.push(...listFiles(full))
    else out.push(full)
  }
  return out
}

/** Searches files held in memory: `{ rel, text }` (text is undefined for a file that is not read as text, which
    is matched by its name only). Returns, per term, every hit: the file and the string that matched. */
export function scanFiles(files) {
  const contents = new Map()
  for (const f of files) {
    if (f.text !== undefined) contents.set(f.rel, decodeEscapes(f.text).toLowerCase())
  }
  const search = term => {
    const hits = []
    const needle = term.normalize('NFC').toLowerCase()
    for (const f of files) {
      if (f.rel.toLowerCase().includes(needle)) hits.push({ file: f.rel, matched: needle, where: 'file name' })
      const text = contents.get(f.rel)
      const at = text === undefined ? -1 : text.indexOf(needle)
      if (at >= 0) {
        const snippet = text.slice(Math.max(0, at - 20), at + needle.length + 20).replace(/\s+/g, ' ')
        hits.push({ file: f.rel, matched: needle, where: `…${snippet}…` })
      }
    }
    return hits
  }
  return {
    absent: ABSENT_TERMS.map(term => ({ term, hits: search(term) })),
    present: PRESENT_TERMS.map(term => ({ term, hits: search(term) })),
  }
}

/** Searches one build folder (see scanFiles). */
export function scanBuild(dir) {
  return scanFiles(
    listFiles(dir).map(full => {
      const rel = path.relative(dir, full).split(path.sep).join('/')
      const isText = TEXT_EXTENSIONS.has(path.extname(rel).toLowerCase())
      return { rel, text: isText ? fs.readFileSync(full, 'utf8') : undefined }
    }),
  )
}

/** Prints the build's checks; returns the number of failures. */
export function report(label, dir) {
  console.log(`\n=== ${label}: ${dir}`)
  const { absent, present } = scanBuild(dir)
  let failures = 0
  for (const { term, hits } of absent) {
    if (hits.length === 0) {
      console.log(`  absent  ok     ${JSON.stringify(term)}`)
    } else {
      failures += 1
      console.log(`  absent  FOUND  ${JSON.stringify(term)}`)
      for (const h of hits) console.log(`            ${h.file}  matched ${JSON.stringify(h.matched)}  ${h.where}`)
    }
  }
  for (const { term, hits } of present) {
    if (hits.length > 0) {
      console.log(`  present ok     ${JSON.stringify(term)}`)
    } else {
      failures += 1
      console.log(`  present MISSING ${JSON.stringify(term)}`)
    }
  }
  return failures
}

function main() {
  const frontend = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')
  const dist = path.join(frontend, 'dist')
  if (!fs.existsSync(dist)) {
    console.error(`dist is missing (${dist}): run "npm run build" first`)
    process.exit(1)
  }
  let failures = report('default build', dist)

  // The second build goes outside the repository, so nothing is left untracked under frontend/.
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'statstid-boundary-'))
  try {
    const vite = path.join(frontend, 'node_modules', 'vite', 'bin', 'vite.js')
    const built = spawnSync(
      process.execPath,
      [vite, 'build', '--mode', 'testpanel', '--outDir', tmp, '--emptyOutDir'],
      { cwd: frontend, encoding: 'utf8' },
    )
    if (built.status !== 0) {
      console.error(built.stdout, built.stderr)
      console.error('the --mode testpanel build failed')
      failures += 1
    } else {
      failures += report('--mode testpanel build', tmp)
    }
  } finally {
    fs.rmSync(tmp, { recursive: true, force: true })
  }

  if (failures > 0) {
    console.error(`\nbuild boundary: ${failures} failure(s)`)
    process.exit(1)
  }
  console.log('\nbuild boundary: both builds clean')
}

if (process.argv[1] && pathToFileURL(path.resolve(process.argv[1])).href === import.meta.url) main()
