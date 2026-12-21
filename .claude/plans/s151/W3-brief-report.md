# S151 W3 — the planner's report on the TASK-15116 brief

*2026-12-21, the `planner` (Opus 5.5). The brief is `.claude/plans/s151/TASK-15116.md`. It follows the W2 briefs' shape:
header, open items, plain language, the ledger row verbatim, what the earlier waves left, the contract, ACs with their
reds, never-extras, shared files, r11 and plan text verbatim, `{{KB verbatim}}` placeholders, Blocks A, B, F and G, the
worktree, the build lock, the gate, the report, the drafter's contradictions and a placeholder for the dispatch rulings.
Every verbatim passage of the plan, r11 and `docs/AGENTS.md:328-364` was pasted by line range mechanically, so it is
byte-identical to its source.*

## In plain words

TASK-15116 is the last build task of S151's test panel. It writes the panel's browser tests in two groups and the one
command the owner runs on the other machine. One group needs the real demo people, so it runs only where Docker works.
The other group plays the server itself, so it runs here first.

Drafting found three things the plan names that the code does not support, all with a clear fix inside the plan's own
options:
- the audit route the plan offers first cannot show who sent a save;
- one of the three demo months it says to look up in `approval_periods` has no row there;
- the leader's screen cannot reopen a sent month, which AC-1's repair needs.

The brief drafts the working alternative for each and says so. Three choices are left to the Orchestrator (below, each
with a lean).

## Base read

- **Local master `238dda8e`.** The Orchestrator's brief named `7bc274d0`; `238dda8e` is one documents-only commit later
  (TASK-15115's report and the sprint log). `git diff --stat 7bc274d0 238dda8e -- frontend src tools tests docker .github`
  prints nothing.
- **TASK-15115's branch tip `b36c2882`**, read in `.claude/worktrees/agent-a37e9a8c1ab5065c9`, together with
  `.claude/plans/s151/reports/TASK-15115-report.md`. `git diff --stat 238dda8e b36c2882 -- frontend` touches only
  `src/testpanel/**`: `loginKeeper.ts` (new) and its test, plus `requestRecord.ts`, `start.tsx` and `storedLogin.ts`.
  TASK-15115-T was still running on that branch, so the brief's lines in those files are marked "at `b36c2882`", and
  the agent re-checks them at its base.

## Brief contradictions (claim · what the code shows · file:line)

1. **The plan's 15116 row says the audit sender can be read "through `GET /api/admin/audit` (`AuditEndpoints.cs:14`),
   or the database read-only".**
   - **What the code shows.** The route reads the event audit projection (`AuditEndpoints.cs:44`,
     `QueryByOrgScopeAsync`). There, `TimeEntryRegistered` has no row by design
     (`docs/operations/audit-projection-catalog.md:177`). Work-time registration has no audit mapper either:
     `src/Backend/StatsTid.Backend.Api/AuditMappers/` holds only `TimeEntryClearedAuditMapper.cs` and
     `WorkTimeClearedAuditMapper.cs` among the skema events. So the route cannot show who sent a save.
   - **What can.** The request audit log `audit_log` (`docker/postgres/init.sql:366-381`), written for every request by
     `AuditLoggingMiddleware.cs:29-59` (`ActorId` at `:46`). It is what r11's own fact row REF:62 calls "the audit log".
   - **What the brief does.** It takes the plan's second option: `audit_log`, read-only, through
     `docker exec … psql` (§ 2d). Every row for `POST /api/skema/demo_styx1_1986/save` since the case began must carry
     Dorte's id, and none the switch target's.
2. **The plan's 15116 row says "the three people's months checked in the database (read-only, `approval_periods`,
   `init.sql:1060`)".**
   - **What the code shows.** Dorte's guaranteed outcome `NONE` "writes no row at all" (`DemoManifest.cs:143`). On a
     fresh load her month has no `approval_periods` row, so the check as written would stop every first run with
     "reload".
   - **What the brief does.** It checks Dorte's month through her uncleared work time (`work_time_projection`,
     `init.sql:2168`), and Klaus' and Charlotte's through `approval_periods`, whatever their status (§ 6, item 3).
3. **AC-1's repair reads "a leader can reopen either" (REF:314; `ApprovalEndpoints.cs:2024-2028`).**
   - **What the code shows.** That holds for the route. The leader's screen offers a reopen only for an APPROVED month
     (`TeamOversigt.tsx:36-38`, `:49`, `:1025`). For a sent month only the employee's own footer offers "Genåbn"
     (`SkemaPage.tsx:1874-1876`).
   - **What the brief does.** The repairs go through the routes with real logins (`POST /api/auth/login`, then
     `reopen`, `send` or `employee-approve`, and `reject`), not through the screens (§ 2a).
   - **AC-1b's repair.** A REJECTED month cannot be reopened (`:2024-2025`). So the route goes: Charlotte sends it
     again, then Marianne rejects it with the test's own reason. That is r11's "the leader reopens it, Charlotte sends
     it, the leader rejects it" for the APPROVED case, plus the product's own path from REJECTED.
4. **r11's fact row REF:62 cites `CorrelationIdMiddleware.cs:30` for the answer's `X-Correlation-Id`.** `:30` is the
   header name's constant; the header is written at `:64`. Minor; it matters only if the agent ties an audit row to a
   save by its correlation id.
5. **The Orchestrator's brief named master `7bc274d0`.** It is `238dda8e` (code-identical; see Base read).

The other claims in the Orchestrator's brief to me held when checked:
- **The demo guarantees:** `_1986` `NONE`, `_0304` `EMPLOYEE_APPROVED`, `_1424` `REJECTED`
  (`testpanel-cast.json:3-74`).
- **The manifest path:** `.claude/skills/launch-demo-system/SKILL.md:63-65`; ignored by `.gitignore:59`, while `:51`
  covers only the pinned manifests (the plan's BC-1).
- **Playwright's Chromium** at `%LOCALAPPDATA%\ms-playwright\chromium-1255`, beside `chromium_headless_shell-1255`, for
  Playwright 1.65.1 (`frontend/node_modules/@playwright/test/package.json:3`).
- **The panel's names:** `__TESTPANEL__`, `dev:test` on 3002, `/__test/` and `runBlankPage`.
- **The open items:** `docs/sprints/SPRINT-151.md:200-202` (N-5) and `:843-845` (N-3).

## Proposals drafted into the brief (clear answers inside the plan; the Orchestrator may overrule any)

- **P-1 · Where AC-2's sender is read:** `audit_log`, read-only from the database (contradiction 1).
- **P-2 · The command's database check:** Dorte by her work time, Klaus and Charlotte by `approval_periods`
  (contradiction 2). It prints one line per person with what it found. A database that cannot be reached says "start
  the stack" (launch recipe Step 1), not "reload", so a loaded demo is never wiped for nothing.
- **P-3 · AC-1b always re-rejects with the test's own reason, whatever the start state.**
  - **Why.** The ledger row says "first brought to 'rejected with the test's own reason'". r11 (REF:315) asks for that
    only "if an earlier run changed it". The brief does it every time: a reason unique to the run (from `runNonce()`) is
    the only expected value that neither an earlier run nor the loader's fixed "Demo: returneret til korrektion."
    (`DemoLoader.cs:804`) can satisfy by accident.
  - **What it costs.** On a fresh load, one extra send and one rejection, through real logins.
  - **What is given up.** The first run on a fresh load no longer shows the loader's own rejection reason on screen.
    No criterion asks for that.
- **P-4 · Repairs go through the routes, not the screens** (contradiction 3). The database is only ever read.
- **P-5 · `workers: 1`, `fullyParallel: false`; `trace: 'retain-on-failure'`.**
  - The demo-stack journeys share one database.
  - The own-answers tests assert timings (a stop notice within 20 s, a 1.5-second quiet time) with zero retries; running
    them in parallel on a loaded machine is FAIL-002's flake class.
  - With no retries, `on-first-retry` would never record a trace.
- **P-6 · What "clean" means.** `git status --porcelain` prints nothing, untracked files included; when it does print
  something, the command lists the paths. This is honest and simple, and on this machine it will read "not clean"
  because of the long-standing untracked planning files. That is informational; the reader sees why.
- **P-7 · The command also prints the date and time.** C-2b records "the commit, date and counts"
  (`PLAN-s151.md:602-603`), so the command prints all three rather than leaving the date to be noted by hand.
- **P-8 · Contract strings are literals in the tests;** other panel texts may be imported from `texts.ts`. A changed
  constant then cannot silently change the expectation of a contract string.
- **P-9 · Renewing during a held save.** In the browser, step the clock a little into the 120-second margin and send a
  `focus` event (`loginKeeper.ts:187`); do not jump an hour. A jump past 15 s fires the month grid's own save bound
  (`SkemaPage.tsx:273`, `:839`) and changes what the test sees. The first calendar read's late answer is delivered
  within its 10-second limit (`useCalendarBootstrap.ts:40`), the rule the plan's P-4 makes for the vitest twin.
- **P-10 · "Killed" means a renderer crash** (`Page.crash` over CDP), the closest thing to r11's "killed", else
  `page.close()`; the agent says which.
- **P-11 · The demo-stack journeys log in through the login page's cast list.** That is the only place point 1's
  click-to-fill list is used in a real browser.
- **P-12 · The month reaches the tests in one environment variable** (a hint: `TESTPANEL_GUARANTEED_MONTH`). It is read
  inside each test, so `--list` works, and a demo-stack test run without it fails at once with "run
  `npm run test:panel`", never guessing "last month".
- **P-13 · The MB-1 patch and the named mutations** are temporary edits to `frontend/src/testpanel/**` (and
  `pageSaves.ts` only if a mutation needs it). They are never committed and are reverted with `git diff` empty. This is
  the same standing as MR-7's patch; the plan's P-2 row implies it, and the brief says it outright so 5α need not ask.
- **P-14 · `context.route` where the ledger row says `page.route`.** It is the same mechanism, applied to every tab of
  one browser context. The second-tab cases need it, because two tabs share Web Locks and the stored login only within
  one context.
- **P-15 · Browser runs hold the build lock too.** Each run starts the dev server on port 3002 (`strictPort`), which
  only one run can hold. A dev server from another checkout would be reused and the agent would test the wrong code,
  so the first action checks the port.

## Risks the brief carries

- **The strip may cover the month grid's footer (likely, unverified).**
  - **Why it is likely.** The strip is fixed at the bottom with `z-index: 10000` (`panel.module.css:1-6`), and TASK-15114
    reported that it reserves no space below the page. The app's main area has only `var(--space-8)` of padding
    (`AppLayout.module.css:18`).
  - **What would happen.** "Godkend måned" at the foot of a scrolled month grid could sit under the strip, and Playwright
    would refuse the click. AC-1 and AC-1b would then fail first on the owner's machine (C-2b), costing a K′.
  - **What the brief does.** § 9, item 5 has the agent probe it here with the own-answers fake server (a trial click).
    If the strip covers it, the agent reports it with a screenshot and does not work around it.
  - **The fix,** if needed, is a small panel-CSS fallout task, which "fix-now-or-later is told" makes an in-sprint
    item. It would run before the early owner run.
- **The demo-stack group cannot run here.** Its journeys, its database reads and the command's manifest and database
  branches are "owner-pending" until the early run (Q-2) or C-2b. Here the agent can show that they typecheck, that
  `--list` lists them, and that the command stops at the prerequisites, naming Docker.
- **TASK-15115-T may still change `loginKeeper.ts`.** The brief marks those lines "at `b36c2882`" and makes the agent
  check that `loginKeeper.ts` exists at its base before any work.

## Needs a ruling (questions for the Orchestrator, each with my lean)

- **Q-1 · How much evidence settles Fable c1 N-3 (the tab-lock handover)?**
  - **Background.** The sprint log names "TASK-15116's own-answers switch test, run with zero retries" as the evidence
    (`SPRINT-151.md:843-845`). The race, if real, is intermittent: it depends on how fast the browser lets go of the
    old page's lock.
  - **(a) One green run.** That is what the log states. It costs nothing extra, but it is weak against an intermittent
    race.
  - **(b) Three runs of the own-answers group,** with the handover count reported. That is perhaps ten more minutes
    here, and the evidence is three times as strong.
  - **Lean: (b).** It is cheap, and the brief already asks for the count. If ruled, add to the brief's Gate 4: "run it
    three times; report each run's handover count and notices".
- **Q-2 · Does every own-answers browser test need its own named red, or only the two MB-1 tests?**
  - **The two plan texts disagree.** For TASK-15116, the plan lists only MB-1 (P-2, the mutation list's 15116 row). Its
    Block A and ruling F-W6 say "a kind-N case this list does not cover gets a mutation the implementer names in its
    report before running it". Every own-answers test is kind N: it tests code the sprint created.
  - **(a) Apply F-W6:** every own-answers test is red under at least one named mutation, grouped. The brief suggests
    six mutations covering the 16 tests: the tab lock, the stops, the checks, the hold, the guard, and a swallowed 401.
    That is about five more browser runs here.
  - **(b) MB-1 only.** The other tests' "Red conditions" point at the vitest mutations that already pinned the same
    behaviour (MN-x, MR-x).
  - **What (b) gives up.** The vitest reds were proved in jsdom with a fake lock manager and fake timers, not in a
    browser. The real Web Locks, the real page unload and the real clock jumps are exactly what this task exists to
    check.
  - **Lean: (a)**, as F-W6 reads. The brief is drafted that way (§ 4); a ruling for (b) deletes § 4's second paragraph
    and Gate 6.
- **Q-3 · Should the brief let TASK-15116 edit panel CSS if the strip covers a control?**
  - **Lean: no.** It is a test task, and a pass that repairs what it tests loses its independence (Block D's spirit).
    The agent reports; the Orchestrator assigns a fallout id (TASK-15118) and a `ux` spawn reserves the space. Listed
    because it decides whether the agent stops or carries on when it finds the problem; the brief is drafted for
    "report and carry on with the other tests".

## Revision history

| Revision | Date | By | What |
|---|---|---|---|
| 1 | 2026-12-21 | `planner` (Opus 5.5) | The TASK-15116 brief drafted from the FINAL plan, r11, master `238dda8e` and TASK-15115's tip `b36c2882`; five brief contradictions, fifteen proposals, three questions. |
