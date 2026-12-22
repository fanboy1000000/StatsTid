# PAT-033 — Test-only code behind one compile-time gate, proven absent from every shippable build by a two-build search

| Field | Value |
|-------|-------|
| **ID** | PAT-033 |
| **Category** | pattern |
| **Status** | approved |
| **Sprint** | S151 |
| **Domains** | Frontend, Tooling |
| **Tags** | test-mode, build-boundary, compile-time-gate, dead-code-elimination, bundler, ci, red-run, absent-terms, testpanel |

## In plain words
Sometimes the app needs extra screens that exist only for testing. StatsTid's test panel is one: it switches the
logged-in person in one click. Such code must never ship. "We only use it in development" is a promise, not a proof.
This pattern turns the promise into a proof in three parts:
- **One switch.** The test code is behind a single switch that the build tool fixes to `false` for every build that
  could ship.
- **Two entry points.** Only two product files may consult the switch.
- **A search in CI.** Every build is searched for the test code's own words, and the search is shown able to find
  them.

## Context
- **S151, the test panel (`frontend/src/testpanel/**`).** It shows people's names and demo logins and switches logins,
  so in a shipped build it would be a defect.
- **The pre-S151 form leaked by design.** The login page's demo list was declared in every build; only its markup was
  limited by `import.meta.env.DEV`. That kept the list out of a production build only because the bundler dropped
  unused code (the R1 census, `.claude/plans/test-panel/REFINEMENT-test-panel.md`). Nothing checked it.
- **The first gate design was keyed on the mode alone.** Codex blocked it at Step 0b cycle 1: `vite build --mode
  testpanel` is a real, shippable build, and it would have carried the panel. The gate became "the dev server AND test
  mode".

## The pattern

### 1. One compile-time gate, true only where nothing is shipped
- **The gate:** `frontend/vite.config.ts:34-37`:
  ```ts
  const testPanel = command === 'serve' && mode === 'testpanel'
  define: { __TESTPANEL__: JSON.stringify(testPanel) }
  ```
- **Where it is true:** `__TESTPANEL__` is a literal `true` only under `npm run dev:test`.
- **Where it is false:** every `vite build` gets a literal `false`, including `--mode testpanel`. A `false` branch is
  dead code that the bundler removes, imports included.
- **Why not an environment variable or `import.meta.env.MODE`:** they are values a build can carry. A compile-time
  literal leaves nothing to read at run time.

### 2. Only named product files consult the gate, and only through a dynamic import
- The product reaches the panel in exactly two places:
  - `frontend/src/main.tsx:21`: `if (__TESTPANEL__) { … import('./testpanel/start') … }`;
  - `frontend/src/pages/LoginPage.tsx:7`: `__TESTPANEL__ ? lazy(() => import('../testpanel/CastList')) : null`.
- No product file imports a panel module statically. A static import survives even when the code that uses it is
  removed.
- **Every text only the panel shows lives in one module**, `frontend/src/testpanel/texts.ts`. A vitest case checks
  that each of them is on the search list (`frontend/src/testpanel/__tests__/boundaryTerms.test.ts`).

### 3. Prove absence by searching two builds for the test code's own words
`frontend/scripts/check-build-boundary.mjs` runs in CI as "Test-panel build boundary (AC-5)" in
`.github/workflows/ci.yml:324`.
- **Which builds:** both the default `dist` and a `vite build --mode testpanel` it makes itself, outside the
  repository. They are the two builds a mistake in the gate would affect differently.
- **What it searches:** every file name and file content.
- **How it matches:** after decoding `\uXXXX` and `\xXX` escapes and case-folding, since a minifier may escape
  non-ASCII text.
- **The rule:**
  - every `ABSENT_TERMS` entry must be missing from both builds;
  - every `PRESENT_TERMS` entry (`'Log ud alligevel'`, a product string, `:49`) must be found in both.

  The present term proves that the search reads the build at all. A search that can find nothing passes for the
  wrong reason.

### 4. Show the search red once
Before trusting the check, make a build that does carry the panel and see the check fail, naming every term. TASK-15114
did this with a fixture that imports the panel's modules from `main.tsx` into the default build (its report, "The red
run"). Its escape decoding was also shown red by a named mutation. A green check is only evidence once it has been
seen red for the right reason.

## Agent Guidance
- **New test-only UI:** put it under the gated folder, put its texts in the panel's text module, and add a term for
  each text to `ABSENT_TERMS`. The vitest case fails until you do.
- **Gate references:** never reference `__TESTPANEL__` from a new product file. If a new entry point is truly needed,
  it is an Orchestrator decision, and the plan names the file.
- **Imports:** never import a panel module statically from product code, not even for a type. Use `import type` only
  if the bundler provably erases it, and prefer not to.
- **Changing the gate's condition:** re-run the boundary script on both builds and show the red run again.

## What the search does not prove (S151 Step 7a, Fable W-2)
The search finds the panel's **texts and cast**, not all of its code. Four panel files (`requestRecord.ts`,
`storedLogin.ts`, `landing.ts`, `notice.ts`) hold no listed term, so a product file that imported one of them would pass.
At the S151 close only the two entry points above reach the panel, checked by reading. A test that fails on any other
import of `testpanel/`, or any other use of `__TESTPANEL__`, runs since S152 (TASK-15244, `8fc32099`):
`src/testpanel/__tests__/panelImports.test.ts`. It reads the source text, comments removed.

## Rationale
Keeping test equipment out of a shipped build is a security and access-control matter: demo logins and a person
switcher. It is also an architectural-integrity matter: the product must not depend on its test harness. A compile-time
literal makes absence the bundler's job rather than a reviewer's. Searching two builds makes it checkable on every
commit, and the red run and the present term make that check trustworthy. The trade-off is a small, fixed coupling:
two product files know the gate exists.
