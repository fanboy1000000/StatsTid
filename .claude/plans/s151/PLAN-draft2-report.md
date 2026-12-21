# PLAN-s151 draft 2 — the planner's report

*Drafter: `planner` (Opus 5.5), 2026-12-21. Plan base `b311519f` (as the brief asks); HEAD when drafting was
`b9181020`, one documents-only commit later (the rulings file and the sprint log; `git diff --stat b311519f b9181020
-- src frontend tools tests docker .github` is empty). Every file:line draft 2 adds was opened at `b9181020`, which
is code-identical to `b311519f`. Written as the draft was made. Line numbers in § 2 are draft 2's
(`.claude/plans/PLAN-s151.md`, 801 lines).*

## 1. Facts checked before drafting (new citations in draft 2)

- **The gate today:** `frontend/vite.config.ts:5` is a plain `defineConfig({...})` object; the function form
  (`({ command, mode }) => …`) is needed for `command === 'serve' && mode === 'testpanel'` (ruling C-B1).
- **`npm run build` is `tsc && vite build`** (`frontend/package.json:7`); CI's "Build frontend" step
  (`.github/workflows/ci.yml:317-319`) runs it, then "Run vitest" (`:321-323`).
- **Output folders:** the root `.gitignore:17` ignores `dist/` only, so a second build written to e.g.
  `frontend/dist-testpanel/` would be an untracked folder under `frontend/` (close gate 4). Draft 2 has the boundary
  script write the `--mode testpanel` production build to a temporary folder outside the repository.
- **`frontend/.gitignore:2-5`** ignores four folders: `/playwright-report/`, `/test-results/`, `/blob-report/`,
  `/playwright/.cache/` (F-N5).
- **The lint gap (draft 1's P-6 item 7) is not real:** `frontend/eslint.config.mjs:40-48` says the project has no
  general ESLint config; the lint exists solely to guard the OpenAPI-typed `apiClient`/`apiFetchWithEtag` call sites
  (no explicit type argument, no `as`). The panel makes no such call (its own requests bypass the wrapper and `api.ts`),
  so leaving panel files out of `package.json:13`'s list loses nothing. Dropped, per F-N5's "or is dropped if it is not
  real".
- **C-W1's facts (Codex):** `SkemaPage.tsx:773-774` (a work-time save leaves `workTimeSavesInFlightRef` when it
  settles), `:806` (`flushBounded` snapshots the in-flight map when the flush starts), `:828-853`
  (`flushWorkTimeSave`), `:1073-1098` (`flushCellSave`), `:801-821` (`flushBounded`, one bound per flush), `:271`
  (`SAVE_QUEUE_WAIT_MS = 15_000`), `:586-602` (the serial save queue). All hold.
- **F-W1's counter:** `SkemaPage.tsx:547-551` ("It is a COUNTER, not a flag"; `busyCount`), `:556-563` (`withBusy`).
- **F-W3:** `frontend/src/components/ui/Dialog.tsx:29` (`onOpenChange` on the Radix root, which Escape and the overlay
  use), `:31` (the overlay), `:42-46` (the ✕ close button). Radix's content has role `dialog`.
- **F-W4:** `frontend/e2e/helpers/dates.ts:66` (`runNonce()`); `frontend/playwright.config.ts:22` (`retries: 2`).
- **C-W3:** "Prøv igen" is product text (`frontend/src/components/guards/CalendarErrorScreen.tsx:31`, and four more
  places), so the renewal's retry button can be a panel constant but never an absent term. Today only
  `LoginPage.tsx` carries any absent term in `frontend/src` (`:29`, `:34`, `:39`, `:44`, `:49`).
- **F-N4:** the generator takes `--seed N` (`tools/StatsTid.DemoSeed/Program.cs:6`, `:70`, default 42 at `:245`), so
  PRE-1's second seed is a plain command.
- **F-W5 / Q-1:** `%LOCALAPPDATA%\ms-playwright` holds `chromium-1255` and `chromium_headless_shell-1255`;
  `frontend/node_modules/playwright-core/package.json:3` and `@playwright/test/package.json:3` are `1.65.1`.
- **Sprint-log lines BC-4 cites still hold at `b9181020`:** `SPRINT-151.md:13` (Refinement row, r6), `:89`
  (TASK-15110 "open"), `:96` (Phase "refinement Step 4"); the new "## Plan Review (Step 0b)" is at `:231`.
- **Q-4's category citation:** `docs/AGENTS.md:651-669` (the high-risk categories, JWT/auth among them).
- **Q-2's reference:** Fable's refinement-cycle-2 NOTE N-5 (unproven), "Whether the other machine can run the one
  command as it stands", is at `.claude/reviews/S151-refinement-reviewer-c2.md:135`.
- **FAIL-005** (added to 15113-T's KB column for the detached-worktree revert) is a recorded entry,
  `docs/knowledge-base/INDEX.md:117`.

## 2. Ruling → where draft 2 carries it

| Ruling | Where in draft 2 (lines) |
|---|---|
| **C-B1** — the gate `command === 'serve' && mode === 'testpanel'`; AC-5 searches both builds; the red run in the default build | PC-6 L100; PC-7 L101; P-3 L199-227 (two builds L205-208, absent L209, present L216, red run L217-223, MN-7 L224); P-6 item 3 L260; MN-7 L297; Block F L431-451 (condition L437); 15114 row L498; its never-extras L530; AC-5 row L553; C-2 L585; O-5 L628; BC constraints line L717; summary L79-81 |
| **C-W1** — one capture, all outcomes kept, one 15 s deadline; DV-2 in that form; the two new 15111-T pins | PC-4 L98; PC-5 L99; DV-2 L736-740; 15111-T row L484 (the cross-kind and both-hanging cases); 15111 row L485; never-extras L526; MF-6 L287, MF-7 L288; AC-3b row L550 (thirteen cases, ten F); CI-R1's expected reds L575; told item (9) in O-1 L624; summary L54-58, L76-77 |
| **C-W2** — a failed, refused or 15 s-unanswered write ends the quiet-time wait; a bounded test | 15114 row L498 (the switch order; the vitest case "by 16 s after the click"); MN-6 L296; 15116 row L514 (stop notice "within 20 s of the click"); AC-2 CI row L546; AC-3 own-answers row L547; never-extras L530, L533; summary L45-46 |
| **C-W3** — every panel text a constant owned by 15114; 15115 adds none; a fallout task and a repeated red otherwise | PC-8 L102; P-3 absent list L209-215; Block F L446-448; shared-file rows L152-153; 15114 row L498; 15115 row L499 (authorized files "except the text module"); never-extras L530-531; merge checklist item 9 L336; Size L28 |
| **C-N1** (unproven; merged with F-W1) — a lock-only entry | PC-5 L99 (`lock()`); 15115 row L499 ((a) uses `lock()`; the overlap case shows the renewal's login request leaving while the held save is held) |
| **F-W1** — per-holder lock; `lock()` returns its own release; synchronous lock-only entry; `flushAndLock()`; the overlap case with MR-7 | PC-5 L99; shared-file row L146; 15111 row L485; 15115 row L499; never-extras L526, L531; MR-7 L304; O-4 L627; summary L49-51 |
| **F-W2** — DV-1's tests (30 s, `visibilitychange`, nothing after "Log ud"), MR-5, 15116's sleep assertion; DV-1 confirmed | DV-1 L727-735; 15115 row L499; MR-5 L302; 15116 row L514; AC-3 rows L547-548; told item (12) in O-1 L624 |
| **F-W3** — `Dialog.tsx` as is, role `dialog`; Escape, ✕, overlay = "Bliv på siden"; the Escape case | 15111-T row L484 (contract strings; the thirteenth case); 15111 row L485; never-extras L525-526; MF-8 L289; summary L57-58 |
| **F-W4** — values from `runNonce()` / `testInfo.retry`, asserted exactly; in never-extras | 15111-T row L484; never-extras L525 |
| **F-W5** — moot; PRE-2 done; MB-1 and own answers run here; Q-2 offered | PRE row L164; "How the waves are built" item 6 L133-135; P-1 own-answers row L185; P-2 MB-1 row L196; W3 row L167; 15116 row L514; Block A LOCAL RUNS L408-409; BC-3 L708-710; Q-1 L747-748; summary L66-67; AC rows L545, L547 |
| **F-W6** — MN-3, MN-4, MR-6, MN-5; further kind-N cases name their mutation in the report before running | MN-3 L293, MN-4 L294, MN-5 L295, MR-6 L303; the preamble's catch-all L276-278; Block A kind N L384-386; 15114 row L498; 15115 row L499; AC-2 CI L546; AC-3 CI L548; AC-3c L551 |
| **F-N1** — CI-R1 pushes 15111-T's tip | P-2 CI-R1 row L192; the CI table L575; W1 row L165 |
| **F-N2** — `git diff <15113's parent> HEAD -- tools/StatsTid.DemoSeed \| git apply -R` in a detached worktree, then removed | P-2 AC-4 row L194; 15113-T row L488; never-extras L529; Block A L377-378; P-6 item 6 L266-267 |
| **F-N3** — closed by the single deadline | DV-2 L736-740; PC-4 L98 |
| **F-N4** (unproven) — PRE-1's other seed; a skip-list test if a guarantee skips there; else the NOTE stays open, recorded | PC-16 L110 (`--seed 43`); PC-17 L111; 15113-T row L488; never-extras L529; M-D2 L307; P-5 counts L252; AC-4 row L552; O-2 L625; O-8 L631 |
| **F-N5** — C-2b after C-2 green; the lint item into a "Not built" line or dropped; briefs name `b311519f` or later; `.gitignore` four folders | C-2b L590-591; summary L70; handoff L691; lint **dropped** (not real, § 1): absent from P-6 L255-270, reason in the BC constraints line L717-723 and the cycle table L787; plan base: header L20, waves item 3 L123-124, Block A L367, 15111-T L484, CI-R1 L575; `.gitignore:2-5`: PC-12 L106, BC constraints line L717 |
| **F-N6** — 15114's split if it runs long | the note after the W2 table L502-504; Size L28 |
| **F-N7** — the red run prints which string matched each term | PC-7 L101; P-3 L209-211 (the `testpanel` term's note), L221-222; 15114 row L498; never-extras L530; AC-5 row L553 |
| **DV-1 confirmed; DV-2 confirmed in the coordinated form** | § "Declared deviations" L725-740; O-1 L624 (told items 9 and 12) |
| **Q-1 … Q-6** (`plan-d1-questions.md`) | § "Questions — all ruled" L742-758; CI budget L29; the review table L350-355 (Q-4); CI-R1 L575 (Q-5); CI-W2 L577 (Q-6); PC-7 L101 (Q-3); handoff L691 (Q-2) |
| **Header** — status "DRAFT 2, for Step 0b cycle 2"; plan base `b311519f` | L3-13 (the italic preface), L18, L20 |
| **The "Step 0b cycle 1 → draft 2" section** | L762-792 (counts per lens L764-768; one row per ruling L772-792) |

## 3. Not absorbed, with the reason

Nothing in the rulings was left out. Two places where draft 2 takes a ruling's option rather than its other branch,
both inside the ruling:

- **F-N5's lint item: dropped, not moved to a "Not built" line.** The ruling allows either; the gap is not real
  (§ 1: the lint is the typed-call guard only, `frontend/eslint.config.mjs:40-48`).
- **F-N4: the second seed is named (`--seed 43` at 2026-12-01).** The ruling says "one other seed"; the plan names one
  so the run is repeatable, and says to try the next one if 43 does not generate.

**Drafter's additions beyond the rulings' letter** (marked † in the mutation list, for Step 0b to keep or strike):
MF-6, MF-7 (pin C-W1's two new cases against the sequential and the per-kind-deadline implementations), MF-8 (pins
F-W3's Escape case), MN-6 (C-W2's bounded case; F-W6's catch-all would otherwise leave it to the implementer), MN-7
(shows the second build's search bites, the very thing C-B1 is about), and the id M-D2 for the mutation F-N4 names.
Also three plan-level details the rulings imply but do not spell out: a release called twice frees its holder once
(PC-5); the boundary script makes the second build itself into a temporary folder outside the repository, so the CI
step and the local gate run one identical command and no untracked folder appears under `frontend/` (PC-7); the
browser case's bound is 20 s and the vitest case's 16 s after the click ("15 s plus a small margin").

## 4. Facts contradicting a ruling or the brief

- **The brief's base:** "master `b311519f` (draft 1 committed there)". Master is `b9181020`, one documents-only commit
  later (the rulings and the sprint log). No effect on the plan: its base stays `b311519f`, as asked (BC-5, plan L714).
- **The count in F-W3:** the ruling calls the Escape case "the eleventh AC-3b case". With C-W1's two new pins it is
  the thirteenth; draft 2 counts thirteen cases (ten F, three R). Arithmetic only, no conflict.
- **Fable c1 N-7's claim** that a statically imported JSON file leaves no module name in a bundle was not verified
  here (it needs a build). Draft 2 does not depend on it: the term `testpanel` still covers the module name wherever it
  appears, and the red run's printed matches show which string matched (P-3, L209-211).
- No fact found contradicts any ruling.

## 5. Questions for the Orchestrator

None that blocks draft 2. One for Step 0b's attention rather than a ruling: whether to keep the † mutations (§ 3).
They add six lines of work to 15111, 15114 and 15113-T, and each turns red a case a ruling added; striking them leaves
those cases proven only by their red on the base (the 15111-T cases) or by F-W6's catch-all (MN-6).
