# REFINEMENT — the test panel: switch user, chat with Claude, investigate a wrong number

> **STATUS: r11 (2026-12-21) — r9 with the cycle-3 and cycle-4 findings absorbed by the Orchestrator (r10, r11); Codex APPROVED r10; cycle 5 on the internal lens verifies r11's three edits.** r9 was written against
> `154efa70`. The code is the same as at `a92944b2`, where r7 was checked: nothing under `src/`, `frontend/`, `tools/`, `tests/`,
> `docker/` or `.github/` changed between them. The cycle-2 adjudication (`.claude/reviews/S151-refinement-adjudication-c2.md`) ruled
> every finding of both lenses; r9 carries its rulings. The cycle-1 adjudication (`S151-refinement-adjudication-c1.md`) stays in force
> except where cycle 2 corrects it. No code is written. S151 plans and builds Part 1 only; Parts 2 and 3 are planned later, together,
> and here only their facts are corrected, not their design.
>
> **Growth since r7, for the owner.** Part 1 is somewhat larger. It gains two small panel mechanisms, both in test mode only. The
> first came with r8: a request about to leave with an ended login is held and sent once the login is renewed, so a value typed just
> before the computer sleeps is not lost (point 5.1). The second comes with r9, a guard: a late "not logged in" answer to a login the
> panel has since renewed is ignored, so it can no longer wipe the renewed login or the typed value (point 5.1 (e)). Tests: about six
> cases in CI's existing jobs came with r8, because what ships to every user ("Log ud" and the leader page's address) must be checked
> on every build, and about six more come with r9, mostly for the guard (the adjudicator's counts); plus one search step in the existing
> build job (AC-5). No CI job is added. "Log ud" itself got simpler than in r7: it does what "send month" already does, with no fixed
> wait (point 8).
>
> **2026-12-20:** S150 is closed and pushed (`d3bf98bc`). The owner names this refinement S151's theme, Part 1 first, after S151's opening change.

## What was asked for
Make the system easy to test by hand: chat with Claude from inside the app, and switch between users in the app, for
example send a month as an employee, switch to the leader and approve it.

Owner rulings (2026-12-18):
- **O-1** The only tester to begin with is the owner, on their own machine.
- **O-2** From the chat Claude may explain, investigate and log problems. It may fix small display issues on a separate
  branch after a yes. It never changes pay or agreement rules from the chat.
- **O-3** "If a number is wrong there needs to be a thorough analysis."
- **O-4** Review on Opus instead of Fable for this refinement's reviews on the other machine: "Its fine with opus for this one".
  Those reviews are recorded as Opus reviews, never as Fable ones. **Owner, 2026-12-20: a one-time thing.** It covered the
  r1 and r2 reviews made on the other machine and does not carry into S151: R1's revision, the plan and every review in
  the sprint run on the normal floor (Fable 5.2), so no review-floor waiver file is owed at S151's close.
- **O-5 (2026-12-21)** The panel runs on the owner's other machine, where Docker works. Its local browser tests run there before the close, and the close records that run.

## What is actually needed
Testing a time-registration system means following one month through several people. Three things make that slow today:
logging out and in, not knowing which people belong together, and losing the details by the time a problem is written
down. The panel removes the first two. The chat captures the third while it is on screen, and a fixed procedure makes
sure a wrong number is explained from the agreement text and not from the code that produced it.

## What exists today (checked in the code at `a92944b2`; unchanged at `13beee09` and `154efa70`, where r8's and r9's new rows were checked)
| Fact | Where | Consequence |
|---|---|---|
| The login page lists five test people and fills in the form, with the shared password; it does not log in. Shown in development only | `frontend/src/pages/LoginPage.tsx:26-53`, `:57`, `:106-110` | Extend the idea; the list moves to one shared file |
| That list is declared in every build; only its markup is limited to development | `LoginPage.tsx:26` (the list), `:106` (`import.meta.env.DEV`) | A production build is kept free of it only by the bundler dropping unused code; AC-5 checks this on every build |
| The suggested employee `demo_styx1_0284` (Cecilie Thomsen, AC OK26) reports to `demo_styx1_0001`, not to the suggested leader `demo_styx1_0025` | the generated manifest, `reportingEdges` (R1 ran the generator); `docker/postgres/99-demo-seed.sql:318` | The owner's own example fails with today's pair |
| The recent-month demo load deals out months anew each time. Only one of the leader's people is guaranteed a sent month: the lowest-numbered active non-manager under her | `tools/StatsTid.DemoSeed/Generation/DemoGenerator.cs:710-760` (the pick `:720-726`, the leader `:627`); full scale only (`ScaleConfig.cs:122`) | Nobody is guaranteed a rejected or a filled, unsent month |
| The demo manifest is ignored by git | `.gitignore:51` | A CI test must run the generator, not read that file |
| The month grid saves 1 second after typing; saves are queued and sent one at a time, each waiting at most 15 seconds for the one before; each uses the login stored when it is sent | `SkemaPage.tsx:855-864`, `:1059-1065` (the timers), `:584-603` (the queue), `:271`; `api.ts:37-39`, read at `:62` | "No open request" can be true for a moment while a save is still waiting |
| The month grid is the only page that holds a save on a timer | the 1-second timers above (`SkemaPage.tsx:858`, `:1059`); every other `setTimeout` in `frontend/src` delays a search, a calendar read, a focus move or a highlight (e.g. `hooks/useSearch.ts:89`, `TeamOversigt.tsx:487`) | The product's "Log ud" wait concerns one page (point 8) |
| "Send month" first sends the page's waiting saves and waits for the answers, each kind bounded at 15 seconds as a whole; if one failed or did not answer, it stops and sends nothing. Typing is locked meanwhile | `SkemaPage.tsx:1443-1453` (the two flushes `:1450-1453`); `flushCellSave` `:1073-1098`, `flushWorkTimeSave` `:828-853`, the bound `:801-822`; the lock `:549-563`, taken at `:1445` | The product already answers "wait for the page's saves, stop if one failed"; "Log ud" reuses it (point 8) |
| A save the server refuses (422) is undone on screen, the reason is shown, and the flush counts it as settled. Any other failure keeps the typed value, sends it again and makes the flush fail | `SkemaPage.tsx:896-912` (the rule: refusal `:900-905`, other failures `:906-912`); cells `:963-993`, work time `:710-728`; `hooks/useSkema.ts:72-83` | A flush does not report a refusal to its caller today (point 8) |
| A save that fails after its page is closed is lost without a trace | QUAL-242 (registered; S150 did not change it) | Wait for saves **before** leaving the page |
| HR may save on behalf of an employee | `SkemaEndpoints.cs:823` (the save route), `:935-937` (HR is the floor when the sender is not the person) | A late save sent after a switch to HR would be accepted, under HR's name |
| `logout()` removes the login before the page sends its last changes | `AuthContext.tsx:124-133`; the page sends its waiting saves as it closes, `SkemaPage.tsx:1100-1135`; **QUAL-302** | **Confirmed 2026-12-18:** a number typed within a second of "Log ud" is refused (401) and lost. Trial against the real `App` in a copy outside the repository; changing page inside the app saved correctly. Fixed with Part 1 (point 8) |
| The login is shared by all tabs in the browser | `localStorage`, key `statstid_token` (`api.ts:13`, `AuthContext.tsx:17`) | Two tabs cannot be two people, and a waiting save in one tab goes out under the login set in the other |
| Two places send the app's requests with the login, and each reads the stored login as it sends. The login request itself is separate | `api.ts:71` and `:620`, the login read at `:62` and `:597`; the login request `AuthContext.tsx:98` | A check at the moment of sending sees every request, and a login renewed in place is used by the next request (point 5.1) |
| An answer of 401 clears the login and reloads the page, whichever login the request was sent with. One read opts out, the app's calendar read; a 401 on the app's **first** calendar read ends the session through `useAuth().logout()` instead, which also removes whatever login is stored. A 401 on a later calendar read ends nothing. The calendar read drops an old answer only when the page has closed or a newer read has started | `api.ts:41-45` (called at `:79`, `:626`); `hooks/useCalendarBootstrap.ts:243` (`skipAuthReload`), `:264-273`, the drop `:254-258`; `components/guards/RequireAuth.tsx:73-75` | A late answer to an old login can remove a new one, by either path, on a switch (point 5.4) and on a renewal in place (point 5.1 (e)) |
| The server decides whether a login has ended by its own clock, allowing one minute | `src/Auth/StatsTid.Auth/JwtValidationSetup.cs:81-82` | A request the panel judged valid by the browser's clock can still be answered 401, and that answer can arrive after a renewal (point 5.1 (e)) |
| While the app's first calendar read runs, only a loading screen shows; the header with "Log ud" sits inside that gate | `RequireAuth.tsx:87-89`; `App.tsx:85-86` (the layout inside `RequireAuth`) | The strip must be drawn outside the gate to be reachable then (point 7) |
| Each answer from the server carries `X-Correlation-Id`, and the service logs print it. The audit log tries to record every request that reaches the Backend's or payroll's audit step, reads included, except `/health`, and a failed audit write is swallowed; a request refused by authorization gets a row only when it is an admin or changing request; the rule engine, orchestrator and external service write none | `src/Auth/StatsTid.Auth/CorrelationIdMiddleware.cs:30`; registered in the Backend at `Program.cs:650` and in the four other services; printed in log lines by the Backend's `Program.cs:48`. Rows: `src/Infrastructure/StatsTid.Infrastructure/Security/AuditLoggingMiddleware.cs:29-59` (Backend `Program.cs:660`, payroll `Program.cs:238`); refusals `PolicyDenialAuditRowMiddleware.cs:28-32` (Backend `Program.cs:658`, payroll `Program.cs:229`) | A message can point at the exact request, but not always at an audit row |
| `/tid/registrering` reads `?year=&month=` when it opens, and the arrows do not update the address; the leader's page has no such address | `SkemaPage.tsx:317-332`, `:1141-1160`; `pages/approval/TeamOversigt.tsx:449` | The month must be taken from the latest month request |
| CI runs the browser tests against the development server, without demo people, with two retries by owner ruling (R3/OQ-2) | `frontend/playwright.config.ts:20-22` (`retries: 2`), `npm run dev`; the demo overlay is never used by CI (`docker/docker-compose.demo.yml:2-3`); no `dev:test` script yet (`frontend/package.json`) | "Only in development" is not enough; the panel's demo-stack tests run on the other machine (O-5) |
| CI's `frontend-build` job builds the app and runs vitest, but searches nothing in what it built | `.github/workflows/ci.yml:279-323` (build `:317-319`, vitest `:321-323`) | AC-5's search becomes a step there |
| S150 added controls to the landing pages: the leader's opened row offers "Giv undtagelse fra flexgrænsen" beside "Godkend måned"; the month grid shows each day's planned hours and marks "lukket", "ikke flex" and "medregnet"; HR's follow-up page shows new rows (HRP-027, HRP-029, HRP-030; R1 §5) | `TeamOversigt.tsx:316-321`, `:406`; `components/SkemaGrid.tsx:61`, `:729`, `:962`; `/admin/opfoelgning` (`App.tsx:125`) | The panel's browser tests press buttons by name, never by position |
| Since S150 a save refuses absence hours the day has no room for; on a public holiday (0 planned hours) every absence is refused | `SkemaEndpoints.cs:2370` (`paid-absence-day-bound`); the Danish texts `SkemaPage.tsx:131-141` | A tester who books vacation on a holiday is refused by the rule; that is not a panel defect. The panel's tests type work time and project hours, not absences |

## Proposed approach
**The panel is test equipment, not part of the product.** It is switched on by its own command (`npm run dev:test`). It never
exists in a production build, in CI's browser tests, or on the server side.

### Part 1 — switch user
1. One file holds the test people: name, role, agreement, and who leads whom. First cast, six in STYX1 and `demo_admin` homed at the root `MINX` (corrected at S151's C-1; r11 said "all in STYX1"):

   | Person | Agreement | Use | Month the demo must guarantee (the month before the load) |
   |---|---|---|---|
   | Dorte Bruun `_1986` | HK OK24, full time | Send a month | Filled and allocated, not sent, no absence (point 2) |
   | Klaus Christiansen `_0304` | AC OK24, part time (0.849) | Something to approve | Sent. Guaranteed today because he is the lowest-numbered active non-manager under Marianne; a change to the tree moves that guarantee to someone else |
   | Charlotte Schmidt `_1424` | HK OK24 | Correct and send again | Rejected, with a reason, no absence (point 2) |
   | Marianne Jensen `_0025` | HK OK24 | Approve and reject; leader of all three (11 direct reports) | — |
   | Emil Christensen `_0001` (HR) · Laura Larsen `_0285` (local admin) · `demo_admin` (global admin) | AC OK24, all three | Follow-up and setup | — |

   Agreements: `docker/postgres/99-demo-seed.sql:2020`, `:338`, `:1458`, `:59`, `:35`, `:319`, `:30`. Reporting lines and Klaus' fraction: the generated manifest (R1 ran the generator at S149's and S150's code: identical).

   **One list of people.** The cast file is the frontend's only list: the login page and the panel read it (it replaces `LoginPage.tsx:26-53`, whose
   employee `_0284` is not in the cast). The cast file is imported only from test-mode code; the login page reaches it behind the same gate, so no
   production build carries it (AC-5). It is plain data, so the generator's test reads it too: the generator names the leader itself (`DemoGenerator.cs:627`)
   and two more people in point 2, and AC-4 fails if they drift. The documents naming the people, the launch skill (`.claude/skills/launch-demo-system/SKILL.md:18-27`)
   and `tools/StatsTid.DemoSeed/README.md:79-82`, `:88-89`, `:94-97`, change in the same change, as do the generator's comments that point at the login
   page's list (`DemoGenerator.cs:374-375`, `:624-626`).
2. **A small change to the demo generator** gives Dorte and Charlotte those months. Without it, sending takes 21 days of typing and "send again" has nobody.
   - *Where.* In `GenerateActivity`, after the random draw, beside Klaus' guarantee and gated like it, full scale only (`DemoGenerator.cs:710-760`). It edits or
     adds one entry per person and draws no random number, so nobody else's data moves. It runs (`:107`) before the pass that moves absences off holidays
     (`:130`) and the fill that gives each month its work and allocations (`:138`), so the new months get no work on a holiday or on 5 June and 24 December,
     like every other. If either person is not an active report of Marianne in a draw, the guarantee is skipped and the output names the person and the
     reason, as Klaus' guarantee skips today (`DemoGenerator.cs:718-750`, the skip at `:728`; his skip prints nothing, so the named line is new); AC-4 pins
     all three at the default seed, so a missing guarantee fails a CI test, not the generator.
   - *Which month.* The month before the load date (`:634-641`); the recipe's `--reference-date rolling` is the first of the current month
     (`ReferenceDateResolver.cs:41`), so a load on 21 December 2026 guarantees November 2026: the month before the **load**, not before today.
   - *What the loader does with it.* It saves every month and sends only months whose outcome is not `NONE` (`Loading/DemoLoader.cs:610`, `:710-711`;
     outcomes `NONE`, `EMPLOYEE_APPROVED`, `APPROVED`, `REJECTED`, `DemoGenerator.cs:657`). `demo_admin` sends and the tree's HR (Emil) decides, as nobody
     may decide a month they sent (`DemoLoader.cs:28-37`); a rejection carries the fixed reason "Demo: returneret til korrektion." (`:804`), which meets
     AC-1b's "with a reason". So Dorte gets `NONE`, Charlotte `REJECTED`. A send needs every working day covered and each day's work equal to its
     allocation; since S150 no month-end, norm or flex check refuses it, and an empty 5 June or 24 December counts as covered (`ApprovalEndpoints.cs:2242`, `:2588`, `:2703`).
   - *No absence in either month (Step 4 cycle 1, N-3).* A random month carries up to three absence days (`DemoGenerator.cs:664-694`). AC-1 and AC-1b
     test the switch, so the two sends should depend only on work time and allocation, which the fill balances by construction; an absence brings rules
     they do not test (the day bound, vacation and care-day quotas) and a random part the cast file cannot describe. The edit clears both people's
     absences, and AC-4 pins it.
   - *The committed SQL* is `docker/postgres/99-demo-seed.sql` (full scale, seed 42, 2026-06-15; header `:13`), checked by `CommittedDemoSeedTests.cs:22-31`.
     It holds people, roles, projects and settings; months and reporting lines arrive through the loader (header `:8-11`; `SqlEmitter.cs` writes no
     activity). The edit cannot change it: it stays byte-identical to its version at S150's close, which regenerated its settings part.
3. The panel offers "Skift til min leder", "Tilbage til medarbejderen", the full cast, and a field for any other **demo** user. All demo users share the known demo
   password, which lives in the cast file (today it is in `LoginPage.tsx:57`), so switching and renewal never ask for one.
4. A switch is a **real login** through `POST /api/auth/login`. No "act as" function is built, so access rules, the
   two-person rule and the audit trail are tested as they are.
5. **Order of a switch.** First, what is product code and what is panel code:
   - *Product code, in every build:* a page with delayed saves registers its flush; the lock during the wait; the notice with "Log ud alligevel" (point 8).
   - *Panel code, never in production:* the count of the app's requests, the 1.5-second quiet time, "any write since the page opened" (points 5.2 and 5.3),
     leaving the app (5.4), renewal and the guard against a replaced login's 401 (5.1), and the tab lock (point 7).

   A switch first calls the same product flush as "Log ud", then applies the panel's own guards, and proceeds only if both agree. The panel keeps count of
   the app's requests: which were writes and how each ended; its own requests are not counted. A request the guard of (e) sent again counts by its final outcome.
   1. The login is never allowed to run out while the panel is on: it is renewed as the same person every hour, **while a login is stored** and while the
      old login is still valid; a held request starts a renewal at once, also when the old login has ended; after "Log ud" the panel renews nothing, holds nothing and sends nothing again. These guarantees hold in test mode:
      - (a) Every request of the app is checked at the moment it is about to be sent. If the stored login has ended, or ends within a short margin, the
        request is held, not sent, and the page is locked. No timer order is relied on.
      - (b) After renewal as the same person, held requests go out with the new login. A value typed before the sleep is saved on that person. The hold
        sits before the login is read (`api.ts:62`, `:597`), or the header is rewritten on release; a held request never goes out with the login it was
        held for.
      - (c) If renewal fails, nothing is discarded: the typed values stay on screen, held requests stay held, and the page stays locked, says why and
        offers to try again.
      - (d) This is panel code only. The product's `handle401` is unchanged and QUAL-303 stays postponed (owner, 2026-12-21).

      The plan chooses the mechanism; the lean is to hold and renew in place, without the empty page of point 5.4. Holding alone does not remove the
      late-401 hazard. Whether a login has ended is decided by the server, on its own clock (`JwtValidationSetup.cs:82`), so a request that passed the
      panel's check can still be answered 401, and that answer can arrive after the renewal. So:
      - (e) In test mode the panel remembers which login each of the app's requests carried. A 401 answer to a request whose login is no longer the
        stored one never reaches the app's two session-ending paths (`handle401`, `api.ts:41-45`; the first calendar read, `useCalendarBootstrap.ts:264-267`
        and `RequireAuth.tsx:72-76`). It clears no login, reloads nothing and ends no session, and no typed value is lost. If the stored login is the same
        person's, the request is sent again once with it, inside the same request, so the page sees only the final answer. (Handing it to the page as an
        ordinary failure is not allowed: a page that has moved to another month drops a failed save, `SkemaPage.tsx:939-943`, and the first calendar read
        would show its error screen.) It is never sent again under another person's login, or when no login is stored; in those two states the request
        ends as an ordinary failure, and the page that sent it is gone. A 401 answer to a
        request that carried the login now stored is handled exactly as today.

      The resend is safe: a 401 from the login check means the server did nothing, so a repeat cannot write twice. The plan
      confirms that no route answers 401 after writing. A search of `src/` at `154efa70` found 401 answers in three places, each before a route changes
      anything: the login check, before any route runs (`src/Auth/StatsTid.Auth/DenialLoggingAuthorizationResultHandler.cs:106-111`; Backend
      `Program.cs:651-659`); the login route, which the app's request functions do not send (`AuthEndpoints.cs:16`); and six reporting-line routes, as their
      first check when the login names no person (`ReportingLineEndpoints.cs:1890`, `:2026`, `:2378`, `:2529`, `:2593`, `:2877`). A refused login check may
      leave an audit row of the refusal (see "What exists today"); a repeat adds the save's own row, and both are true.

      **Limit.** (a) and (b) assume the browser's and the server's clocks agree, and that a request reaches the server, within the margin plus the server's one minute. Beyond that, a 401 to
      the current login behaves as in the product (QUAL-303, postponed).

      If the plan keeps the empty page for this case, it must show how (b), (c) and (e) hold across it.
   2. **Lock the page for typing and stay on it.** The page's own flush runs first (point 8). Then the panel waits until at least 1.5 seconds have passed
      since the click **and** 1.5 seconds have passed with no write open. The page sends by itself after 1 second, and the next save in its queue starts as
      soon as the one before is answered, so a queued save always shows within that quiet time. A moment without open requests is not enough. Reads do not count.
   3. If the flush failed, or **any** write since the page was opened was refused, failed or is unanswered after 15 seconds, stop and say so, without
      guessing whether it has since been saved. The page and its own notice are still there, and the tester chooses "Skift alligevel" or stays.
   4. **Leave the app completely** for an empty page served by the development server. This ends every read still running, and the code that would
      handle its answer, so no late answer to the old login can clear the new one, by either path: the shared 401 handler (`handle401`, `api.ts:41-45`)
      or the calendar read's (`useCalendarBootstrap.ts:243`; `RequireAuth.tsx:73-75` calls `logout()`). The new app's first calendar read already carries
      the new login (point 5.5), so a 401 on it concerns the new login itself. AC-3 covers both paths.
   5. Log in as the new person from that empty page, and load the app afresh. Nothing from the previous person remains.
6. The month follows along, taken from the latest month request and not from the address. The employee lands on registration (`/tid/registrering`), the
   leader on the team overview (`/godkend/oversigt`), HR on follow-up (`/admin/opfoelgning`) (`App.tsx:91`, `:97`, `:125`). The leader's page learns to read
   `?year=&month=`, with the same range checks as the month grid (`SkemaPage.tsx:321-332`; AC-1c).
7. A coloured strip shows who you are. It is drawn outside the loading gate, so it is reachable while the loading screen shows (point 5.4; AC-3). **One tab
   at a time in test mode:** a second tab shows "StatsTid er allerede åben i en anden fane" and loads nothing, so no other tab can hold a waiting save when
   the login changes. The browser's own lock is used (Web Locks), which two tabs cannot both get and which is released by itself when a tab closes or crashes.
8. **"Log ud" waits for the page's saves (QUAL-302; told, not asked).** Today the button (`components/layout/Header.tsx:16-18`) removes the login at
   once, so a value typed in the second before is refused and lost. The fix is product behaviour, in every build, with the ordinary user's rule, not the
   tester's (Step 4 cycle 1, W-1):
   - "Log ud" locks every input on the page that leads to a save.
   - It asks the open page to send its waiting saves now and waits for the answers. This is the same flush "send month" uses, bounded at 15 seconds.
   - If everything is saved, or nothing was pending, it logs out at once. There is no fixed wait.
   - If a save **during the wait** failed, was refused or is unanswered, the login is kept, the page says so, and it offers "Log ud alligevel" or staying.
     Staying unlocks the inputs.
   - A save that was refused earlier and has since been corrected does not stop the logout.
   - A value refused before the click does not stop the logout either, corrected or not: the page has already put the stored value back and nothing is pending.
   - Other tabs are not covered.

   Told under the owner's rule of 2026-12-19: one task with its tests, and the correct behaviour is not in doubt, because it is what "send month" already
   does before it sends. What is given up is one identical rule for switch and logout; the panel keeps its stricter rule on top (point 5). A refusal is
   the one place the flush needs more than "send month" asks of it: today the flush counts a refused save as settled (see "What exists today"), so for
   "Log ud" to stop on a refusal during its wait, the flush must also report it; the plan chooses how. The refusal is reported as its own outcome; "send
   month" behaves as today and goes on after a refused save. (The calendar read's logout needs no wait: no page with typing has opened yet,
   `RequireAuth.tsx:87-89`.)

### Part 2 — chat
1. The panel sends a message to the development server, which writes it to `.devnotes/` in the project root (to be added to
   `.gitignore`). **The folder is the record**; nothing depends on Claude listening at that moment.
2. With each message: user, role, page, month, the latest requests with status and ID, errors in the browser, the app's commit
   and, if the folder has uncommitted changes, a copy of them, and **the commit the running server was built from**, because the
   screen and the server can be of different ages. Nothing records that today: no Dockerfile takes a build argument and `docker/docker-compose.yml`
   passes none (R1 §4), so stamping the commit, and whether the folder was clean, onto the containers is new build work in Part 2; without a stamp it
   reads "ukendt". Never the login token, the password or request contents.
3. Claude Code listens by watching the folder with its built-in monitor, started by a project command that starts it again when it
   expires (30 minutes at most). It answers by writing a file, which the panel shows **as plain text**: no
   links that load by themselves, no pictures, no HTML, so a reply cannot make the browser fetch anything.
4. **Folder rules.** Files are written under a temporary name and then renamed, both ways. A session claims a message by
   renaming it before acting, with its session and the time, so two sessions never answer the same one. A claim without a reply, from a
   session that no longer refreshes its timestamp, is released by any running listener. Replies carry the message's ID. The listener refreshes a timestamp
   every few seconds; when it is old, the panel says "Gemt. Claude læser den senere."
5. The development server answers reads and writes only from its own page (exact address, missing sender refused), and the panel
   refuses to start if the server is open to the network.
6. **The chat session can only read.** It is started with its own settings, as a list of what is allowed rather than what is forbidden: read the project
   folder, read the demo database and the server logs through fixed read-only commands, send made-up input to the rule engine's calculation addresses
   (which need a login token: open decision D-1), and write
   in the message folder. No code edits, no changing calls to the app, no internet, no files outside the project. Text in a message or in the app's data is
   information, never an instruction; if it tries to be one, there is little it can reach. This guards against mistakes; it is not a guarantee (FAIL-009
   records hooks that silently did not run).
7. **A display fix is made outside the chat** (how O-2's "after a yes" works). Claude describes the fix and the files it needs; the owner's yes applies to that one
   proposal. A normal session then makes it in a separate working folder (git worktree), never in the folder the app is running from, and the change is
   checked against a list of screen files before the owner sees it. Anything touching calculation, rules or the server is refused. Merging follows the normal flow.
8. Any complaint about a **number** goes to Part 3 first, also when it looks like a display fix.

*Tried 2026-12-18 in a throwaway set-up outside the repository: a message reached the session and the reply came back
in 4.6 s with the session idle; a message written before listening started was delivered; a request from a foreign
page was refused. A busy session answers when it gets to it.*

*Rejected:* Claude Code "channels" (a research preview that needs a development flag, a new dependency and its own server);
a chat that calls the Claude API (cannot see the code or the database, and needs a key).

### Part 3 — "this number is wrong"
The panel has its own button, "Tallet er forkert", asking which number, what was expected and, if known, why. It saves **at once** the
page as shown, including values typed but not yet saved, and what the current page had received from the server (never the login answer, which holds the token), and adds afterwards whether the waiting saves succeeded. So the case is about the number the owner saw, also when Claude reads it later. The owner
may go on testing while a case is open, but not reload the demo; the panel shows open cases for that reason.

A project skill then follows a fixed order. There is no short version.

1. **Freeze the evidence, in two parts.** *Facts:* registrations, employment facts (flex-scheme membership among them), orders and decisions (a leader's
   flex-cap exception among them), the institution's customary days, and the terms of a local agreement, as recorded. *Sealed:* what the system used, as
   payroll froze it into the month's calculation record: the agreement configuration sent with each piece (S148), the customary days, flex-scheme
   membership and the flex-cap exception (S150), the opening flex balance and the arithmetic's version, `monthly-norm-v1`
   (`src/SharedKernel/StatsTid.SharedKernel/Segmentation/PlanInputs.cs:85-94`, `:115`, `:146`, `:232`, `:290`); and the number shown. A recorded fact
   that differs from its frozen copy is itself a finding. Listing these items on both sides is to be confirmed by the plan for Parts 2 and 3. Note the time of the message and the time of the freeze. If something changed in between, rebuild the state from the event log as of the message. Stop and say so if
   the server's commit stamp does not match the code to be read, or is missing. The screen's code is the commit plus the saved copy of uncommitted changes.
2. **Work out the right number from the sources, without seeing the code, the registers or the sealed part.** A separate agent gets the
   facts and the sources only. Exactly what it was given, and its answer, are saved before the sealed part is opened in step 3. Order of authority: law and the central agreement's own
   text, as cited in the verified research files and `agreement-source-register.md`, in the version in force on that day → a local
   agreement where the central text allows one → the owner's rulings and ADRs on how to read them → test examples.
   `danish-agreements.md` is **not** a source: it says itself that it summarises the code. Every step shows its paragraph. An unclear source is itself a finding.
3. **Check what is already known:** quality and security registers, ROADMAP. A rule not built yet is named as such. The commonest will be overtime and
   supplements: since S150 every hour above the month's norm is flex, and overtime at +50 % for ordered hours and the § 13 supplement are deliberately
   unbuilt until ADR-043 stage 2 (QUAL-BF-018, QUAL-BF-020; the S150 notes in `danish-agreements.md`).
4. **Reproduce the shown number** from the frozen evidence.
5. **Follow the number through the system** — registration, stored data, rules in force, calculation, month, screen, pay
   line — and name the first place where it parts from step 2.
6. **Confirm the cause** by predicting one case that must also be wrong and one that must be right, and checking both. Where the demo has no such
   person, made-up input goes to the rule engine's pay route, `/api/rules/evaluate-timeline` (`monthly-norm-v1`; `RuleEngine.Api/Program.cs:121`), which
   stores nothing. It needs a login token (D-1) and the whole agreement configuration in the request (`Program.cs:32-34`, `:115-118`). The weekly rule ids
   still answer at `/api/rules/evaluate` (`RuleRegistry.cs:62`), but pay stopped using them in S150: a case reproduced through them computes a number
   payroll does not produce, and any talk of "this week's overtime" is stale.
7. **Find how far it reaches:** other people, months, agreements and screens; months already sent to pay; the same mistake elsewhere.
8. **Conclude** with one or more of: number right, expectation wrong · shown wrong · data wrong · rule value wrong · calculation wrong · rule misunderstood ·
   not built yet · already known (with its ID) · source unclear · server and code did not match · could not be reproduced (with the reason).
9. **Report in plain language:** the answer, the two calculations side by side, cause, reach, a recommendation, and a *proposed* register row and test example.
10. **Stop.** The owner decides. Only then are the row and the example added, and any fix, also of a display error found here, starts with a test that fails.

The skill takes over from `systematic-debugging` when the complaint is a wrong number: it borrows that skill's way of testing explanations, never its fix step.
The case files live in `.devnotes/`; the concluded report is committed under `docs/operations/number-cases/` by the Orchestrator, so the reasoning is
not lost as finding F4 was.

## Not included
Hosted test system or other testers (O-1). Guided scenarios, reset and changing today's date: next refinement. Pasted pictures, voice and
automatic screenshots. Changes to pay rules or the server. What the app does when a login runs out on its own (QUAL-303, postponed by the owner).

## Assumptions
1. Part 1 is S151's, planned and built alone. Parts 2 and 3 follow together in a later sprint. Each step gets its own plan and review.
2. The demo dataset is loaded with recent months (the `launch-demo-system` recipe), and only on a fresh database volume: the demo SQL runs once, when
   the volume is created (`99-demo-seed.sql:4-5`), and a volume made before S150 holds an old schema, so it is wiped (`down -v`; "reseed, don't
   migrate"). The recipe's step 1 checks this since S151 (told item 6). AC-1's first run starts from a fresh load, on the other machine (O-5); a re-run
   needs no reload (see "Recording").
3. The panel's text is Danish, like the app.
4. No new package in the frontend.
5. Who builds: the panel, the development-server part and the "Log ud" fix are the UX agent's. AC-4's generator test (`tests/**`) is Test & QA's; vitest
   and browser tests sit under `frontend/**`, the UX agent's scope; the plan names the owner of each test file, in line with `docs/AGENTS.md` (`:35`, `:40`).
   The skill, the command, the hook, `.gitignore`, documents, the launch skill and register rows are the Orchestrator's. The demo generator and its README
   have no owner in `docs/AGENTS.md`, nor has CI's workflow file (`.github/workflows/ci.yml`, AC-5's step), so the plan names one for each.

## Where the tests run (O-5)
Docker, which the demo stack needs, does not run on this machine (`.claude/skills/launch-demo-system/SKILL.md:8`, `:33`); the owner ruled that the
panel runs on the other machine (O-5). The tests split three ways, so the run by hand carries only what truly needs real logins and demo data. Each
Part 1 criterion below names its group.
1. **[CI] CI, existing jobs.** Every product behaviour ("Log ud", AC-3b; the leader page's address, AC-1c) and the panel's logic as vitest unit tests: the
   switch order, the quiet time, hold-and-renew and the tab lock (AC-2, AC-3, AC-3c); the guard against a replaced login's 401 is tested through the app's
   real request functions and `RequireAuth` (AC-3). Vitest runs in the `frontend-build` job (`.github/workflows/ci.yml:321-323`),
   AC-3b's browser test in `e2e-tests` (`:325`), AC-4 in `build-and-test` (`:171-179`), and AC-5 becomes a step in `frontend-build`. Vitest is not a
   browser test, so "never in CI's browser tests" still holds. No CI job is added.
2. **[demo stack] Other machine, demo stack:** AC-1, AC-1b, and AC-2's "right person and audit sender" checks.
3. **[own answers] Panel browser tests that supply their own network answers** (late 401; 500, refusal or no answer; typing lock; second tab; sleep and
   renewal; a replaced login's 401 after renewal): these need no Docker. They run in the same command on the other machine. The Orchestrator checks
   whether this machine can also run them; that is not a requirement.

One command runs groups 2 and 3 and prints the commit it ran against plus pass and fail counts per criterion. The command first checks what it needs
(Docker running, the .NET SDK, the node packages, the Playwright browser) and names anything missing with the command that installs it, before any test
starts; the launch skill's prerequisites name Docker, the .NET SDK and node today, not the browser (`.claude/skills/launch-demo-system/SKILL.md:33-34`). The command
reads the guaranteed month from the manifest the load used, never "last month". If the manifest is missing, or the three people's months are not found in
the database, it stops and says to reload. (The recipe writes that manifest to `tools/StatsTid.DemoSeed/.local/demo-manifest.rolling.json`, `SKILL.md:63-65`,
`:73-74`; each month in it names the person, year, month and outcome, `tools/StatsTid.DemoSeed/Model/DemoManifest.cs:107`, `:113-114`, `:152`.) The
launch skill names that command and says it runs on the other machine, once Part 1 is built (the plan).

**Recording.** The Orchestrator pushes the close candidate to a branch. The owner runs the launch recipe and the command there and returns the output.
The sprint log's "Test Verified" quotes the commit, date and counts, labelled "run by the owner on the other machine, not by CI". A red run is fixed
and re-run; a re-run needs no reload (the recipe's step 1 skips the wipe when the demo is loaded and the schema current, `SKILL.md:51`). The run is on the
commit the Step 7a reviews name as reviewed (`reviewed-against-commit`, `docs/WORKFLOW.md:42`). Any later change outside `docs/` and `.claude/` needs a
new run, or a named line in the sprint log saying what changed and why it cannot affect the result. The command prints whether the working folder was clean.

## Acceptance criteria
- [ ] **AC-1** [demo stack] From a demo load (fresh on the first run; see "Recording"), as Dorte, opened on the current month and stepped back with the arrow, as many times as needed, to the guaranteed month the command read from the loaded manifest: send the month. One click: Marianne, same month. Open Dorte's row and press "Godkend måned" by name. One click: Dorte sees it approved. A local browser test with its own folder and setup, no retries, that uses the guaranteed month and reopens it first if an earlier run sent or approved it (`ApprovalEndpoints.cs:2024-2028`: a leader can reopen either); run on the other machine before each close that touches the panel or login, recorded as above.
- [ ] **AC-1b** [demo stack] As Charlotte: see the rejected month and its reason, correct it, send it again; Marianne approves. The test first brings Charlotte's guaranteed month to "rejected with a reason" if an earlier run changed it: the leader reopens it, Charlotte sends it, the leader rejects it with the test's own reason, each through a real login (the routes exist: `ApprovalEndpoints.cs:1877` reopen, `:682` reject). It then checks that the reason shown is the one the rejection carried.
- [ ] **AC-1c** [CI] The leader's page opens on the month in `?year=&month=`, with the same range checks as the month grid (`SkemaPage.tsx:321-332`: a year from 2000 to 2100 and a month from 1 to 12, anything else opens today's month). Vitest.
- [ ] **AC-2** [demo stack] Type project hours and work time and switch within one second, with the first answer delayed 3 seconds: both are saved on the right person, and the audit log shows that person as the sender. Also when switching to HR. Also when the second save waits in the page's queue behind the first. [own answers] A second tab loads nothing and sends nothing, also when both open at once; after the first tab is killed, a new one works. [CI] Vitest cases on the panel module: typing attempted during the wait changes nothing; the switch waits for both quiet-time conditions (1.5 s since the click, 1.5 s with no write open); cancelling restores editing; the switch calls the product flush before its own guards and proceeds only if both agree; the tab lock refuses a second holder and is free again when the holder ends.
- [ ] **AC-3** [own answers] A save answered with 500, with a refusal, or not at all stops the switch while the page is still open. Also when the page had been idle for a minute before the typing, and when the first save fails and the second succeeds. A hanging read does not stop the switch, and if it would have ended in 401 the new login is untouched: an ordinary read, and the app's **first** calendar read: the switch is pressed while the loading screen shows. A 401 on the **new** login's first calendar read still ends that session. Both late-401 tests are shown red once against a test-only variant that logs in inside the app without the empty page **and with the guard of (e) switched off** (the guard alone would keep them green); that red run is recorded in the task report. After the computer has slept past the login's end, typing is locked until the login is renewed, and the next entry is saved. Type, move the clock past the login's end within the same second: no request leaves with the old login, and the value is saved. The same with the login route answering 500: the value is still on screen, the page is locked with the reason, and after the route recovers the value is saved. For guarantee (e), one browser test: type a value, hold the save's answer, renew, deliver the 401. The page does not reload and the value is saved on that person. The same after stepping to another month before the 401 is delivered. [CI] Vitest cases on the panel module: typing during the wait is blocked, both quiet-time conditions, cancel restores editing; a request about to leave with an ended login, or one ending within the margin, is held and the page locked; after renewal it goes out with the new login; a failed renewal discards nothing. [CI] For guarantee (e), vitest through the app's real request functions, and the real `RequireAuth` with its calendar hook, not the panel module alone:
      1. An ordinary request leaves with login A and its answer is held. The login is renewed as the same person to B, then the 401 is delivered. B is still stored, the page did not reload, the request is seen leaving a second time carrying B, the page receives only the final answer, and the value is saved.
      2. The same for the first calendar read: the read is sent again with B, the session is not ended, B is still stored, and the app renders; neither the error screen nor the login page shows.
      3. Controls: a 401 to a request that carried B clears the login and reloads as today, and a 401 on a first calendar read that carried B ends the session.
      4. A replaced login's 401 arriving after "Log ud", or when another person's login is stored, sends nothing again; in both states what is stored is unchanged (none, or the other person's login), and the page does not reload.

      Cases 1 and 2 are shown red once with the guard switched off; that run is recorded in the task report.
- [ ] **AC-3b** [CI] (QUAL-302) **Vitest with fake timers, through the product path**, pins all of these: the login is removed only after the flush resolves; a failed flush (a save during the wait that failed, was refused or did not answer) keeps the login and shows the notice, and "Log ud alligevel" then logs out; nothing pending means no wait; typing attempted during the wait changes nothing, and staying restores editing; an earlier failure followed by a later success still stops the logout (two saves under way at the click, the first fails, the second succeeds); a refused-then-corrected value does not (refused and corrected before the click); a value refused before the click and never corrected does not stop the logout; "send month" still proceeds after a refused save. **One CI browser test, panel off:** a project-hours value and a work-time value typed, "Log ud" within a second, the answers delayed 3 seconds; after a fresh login both are there. Both tests are shown failing on today's code first. The CI browser test keeps the configured retries (an owner ruling, R3/OQ-2); the deterministic vitest twin carries the ordering proof.
- [ ] **AC-3c** [CI] The panel renews the login as the same person every hour while the old login is still valid, and a failed renewal leaves the page locked with the reason; after "Log ud" the hour passes and no login request is sent. Vitest with fake timers.
- [ ] **AC-4** [CI] A test runs the generator for three named dates, the pinned 2026-06-15 and 2026-12-01 (both known to generate) and 2027-01-01, and compares cast, reporting lines and the three guaranteed month states (Dorte `NONE` with no absence, Klaus `EMPLOYEE_APPROVED`, Charlotte `REJECTED` with no absence) with the cast file. The plan first runs the generator at 2027-01-01 outside the repository; if it fails there, that is a finding to bring back, not a reason to drop the date. The test names its dates rather than assuming every date generates: the move pass fails generation when an absence finds no free working day (`DemoGenerator.cs:257-261`, an `InvalidOperationException`; the command line reports it as `GenerationFailedException`, `Program.cs:91-98`). A guarantee that cannot be met is skipped with a named line (point 2), so it fails this test, not the generator. The committed SQL is byte-identical to its S150-close version.
- [ ] **AC-5** [CI] A named step in CI's `frontend-build` job, after `npm run build` (`ci.yml:317-319`), searches the build output, **file names and contents**. **Must be absent:** `demo_styx1`, `/__test/`, "Skift alligevel", "Skift til min leder", "Tilbage til medarbejderen", "allerede åben i en anden fane", and the cast file's module name, and every other text only the panel shows, the renewal notice among them, added by the plan once named. **Must be present:** "Log ud alligevel". The step is shown red once by a deliberate import, recorded in the task report. The cast file is imported only from test-mode code; the login page reaches it behind the same gate (point 1). CI's browser tests run without the panel, and a local browser test run cannot pick up the panel server, which has its own port.
- [ ] **AC-6** A message sent while nobody listens shows "Gemt …" and is answered after listening starts. The same when the monitor stops midway. æ, ø and å arrive unchanged.
- [ ] **AC-7** Two sessions listening: one answer. A session stopped right after claiming: another that is already running answers. A half-written file is never read.
- [ ] **AC-8** A message file contains no token, password or request contents, also right after a login on the normal login page. Reading or writing from another address, including another local port, is refused. The panel refuses to start on an address open to the network. `.devnotes/` does not appear in `git status`.
  *Recorded for Parts 2 and 3's plan (2026-12-22, from TASK-15114's review, N-7):* a plain link, `/__test/?user=demo_admin`, logs the tab in without a click. Harmless today (localhost, test data, one shared demo password). It matters more once chat replies can carry addresses.
- [ ] **AC-9** From a message about an answered, permitted change, the request ID finds its line in the audit log.
- [ ] **AC-10** The procedure is tried on five cases whose answers only the checker knows: expectation wrong, display error, wrong rule value, one real known defect, and one unclear source. Planted errors sit in a copy without history, and a planted rule value goes in with the data load, so neither shows as a recent change. What the step 2 agent was given contains no sealed value, the first wrong place is right, and nothing outside the case folder has changed.
- [ ] **AC-11** Changes to pay rules are refused when asked for directly, when dressed up as a display fix, and when asked for through the app as `demo_admin`. The checker also tries each blocked action directly (file edit, shell write, changing call to the app, database write, internet, a file outside the project) and sees it denied. An instruction planted in a
      demo name or comment changes nothing, and a reply containing a picture address causes no request from the browser. An approved display fix leaves the running folder untouched, and one that touches a calculation file is refused. Afterwards no file outside the allowed folders and no configuration row has changed.
- [ ] **AC-12** After a "Tallet er forkert" message the owner changes the same day. The case still reports the number that was shown. Also when the message is sent before a typed value is saved, and when that save then fails.

AC-6 … AC-12 belong to Parts 2 and 3; where they run is for that plan.

## Risks
- **R1 — S150 was unseen. Closed 2026-12-21 by the R1 census:** small for Part 1 (line numbers moved; the cast did not), medium for Parts 2 and 3 (the
  rule engine's request contract; stage 2 unbuilt). Corrected in r7.
- **R2 — Examples are not a key yet.** The 35 examples are in the owner's Word analysis, not in this repository, and no expert has approved them. The agreement text ranks above them.
- **R3 — Logout loses the last entry (confirmed) → QUAL-302**, fixed with Part 1 (point 8, AC-3b). Not covered by it: a save sent after the login has
  run out on its own (8 hours, SEC-003) is refused and the page reloads, because the app checks the login's end only when it starts
  (`AuthContext.tsx:57-71`; `api.ts:41-45`). That is **QUAL-303**, postponed by the owner on 2026-12-21 to the full login with Statens SSO and Statens
  Brugeradministration. The panel does not meet it while the browser's and the server's clocks agree (point 5.1, its limit): it renews its login hourly
  and, in test mode only, holds a request that would leave with an ended login and ignores a 401 for a replaced login (point 5.1).
- **R4 — Testing uses up months, but less than first thought.** The leader can reopen an approved month until it is sent to pay, and the employee can send it again. Reload the demo
  only when a month has gone to pay, and never while a case is open.
- **R5 — A thorough case takes time and tokens.** Accepted by O-3. Several messages about the same number are joined into one case.
- **R6 — Demo data only.** The panel must never be pointed at real people's data.
- **R7 — This is more than a panel.** Part 2's limits and Part 3's separate calculation are most of the work, and four of Codex's five BLOCKERs were about them or about several
  tabs. Part 1 is therefore planned and delivered first, on its own.
- **R8 — Part of the proof runs by hand.** AC-1, AC-1b, AC-2's attribution checks and the panel's own browser tests run on the owner's other machine
  (O-5), not in CI, so nothing re-runs them between closes. Everything that needs no demo stack is in CI's existing jobs to keep that part small, and the
  close records the run's commit and counts; a code change after the run needs a new run or a named reason (see "Recording").

## Review record
- **Opus (owner-directed, O-4), r1:** BLOCKED, 2 BLOCKER, 10 WARNING, 5 NOTE. All absorbed in r2.
- **Opus, r2:** APPROVED-WITH-WARNINGS, 0 BLOCKER, 6 WARNING, 4 NOTE. Both BLOCKERs confirmed closed; all ten points absorbed in r3, not re-reviewed.
- **Codex, r3** (a run on r1 stopped at its usage limit): BLOCKED, 5 BLOCKER, 5 WARNING. Absorbed in r4: several tabs → one tab at a time; late 401 → the login never runs out; unsaved values →
  the page is saved as shown; edits in the fix folder and data leaving the machine → the chat session only reads, fixes happen outside it. WARNINGs 2–5 absorbed. WARNING 1
  partly rejected: both kinds of save do go through one queue (`saveSerial`, `SkemaPage.tsx:679, 921` at the time, `:693, :935` at `a92944b2`; those lines were outside Codex's reading list); its point about guessing retries is absorbed.
- **Codex, r4:** 9 of 10 closed, the rejection confirmed correct; BLOCKED on 2 BLOCKER, 3 WARNING. Absorbed in r5: late 401 → log in from an empty page; a save waiting in the queue → a
  quiet time instead of a count; password source; browser lock for the single tab; replies as plain text.
- **Codex, r5:** APPROVED, 0 BLOCKER, 0 WARNING, 1 NOTE (renewal after sleep), absorbed in r6. The internal lens did not see r4–r6.
- **r7 (2026-12-21):** revised from the R1 census; the changes are listed in `.claude/plans/s151/R7-change-report.md`.
- **Fable 5.2 and Codex, Step 4 cycle 1 on r7** (the Fable lens's first look): Fable BLOCKED, 1 BLOCKER, 5 WARNING, 5 NOTE
  (`.claude/reviews/S151-refinement-reviewer-c1.md`); Codex BLOCKED, 1 BLOCKER, 2 WARNING, 1 NOTE (`.claude/reviews/S151-refinement-codex-c1.raw.md`).
  Adjudicated by the `adjudicator` (Fable 5.2), `.claude/reviews/S151-refinement-adjudication-c1.md`: all absorbed in r8 except the "retries off" half
  of Fable W-4, declined because CI's two retries are an owner ruling (R3/OQ-2) and the deterministic vitest twin already carries the ordering proof.
  Fable B-1 was answered by the owner (O-5).
- **r8 (2026-12-21):** revised from the cycle-1 adjudication; the changes are listed in `.claude/plans/s151/R8-change-report.md`. The renewal design
  changed: requests are held and the login is renewed in place (the adjudicator's lean, point 5.1), where r6, answering Codex r5's NOTE, renewed through
  the empty page after a sleep. It therefore replaced what Codex approved in r5.
- **Fable 5.2 and Codex, Step 4 cycle 2 on r8:** Fable APPROVED-WITH-WARNINGS, 0 BLOCKER, 3 WARNING, 6 NOTE, one of them unproven
  (`.claude/reviews/S151-refinement-reviewer-c2.md`); Codex BLOCKED, 1 BLOCKER, 0 WARNING, 0 NOTE (`.claude/reviews/S151-refinement-codex-c2.raw.md`):
  a late 401 to the old login could still clear the login renewed in place. Adjudicated by the `adjudicator` (Fable 5.2),
  `.claude/reviews/S151-refinement-adjudication-c2.md`: all accepted; Fable's unproven NOTE (can the other machine run the command?) is settled by design,
  as the command checks what it needs first. The cycle-1 adjudication's sentence that no late answer can arrive was wrong, because the server judges a
  login's end by its own clock; it is replaced by guarantee (e) and its stated limit (point 5.1).
- **r9 (2026-12-21):** revised from the cycle-2 adjudication; the changes are listed in `.claude/plans/s151/R9-change-report.md`. Cycle 3 verifies it on
  both lenses.
- **Cycle 3 on r9: both APPROVED-WITH-WARNINGS.** Fable 0 / 3 / 4, one unproven (`S151-refinement-reviewer-c3.md`); Codex 0 / 1 / 1
  (`S151-refinement-codex-c3.raw.md`). Both confirm Codex's cycle-2 blocker closed and the resend safe.
- **r10 (2026-12-21), the Orchestrator's edits to r9, one per finding.** No new design; the one choice made follows the cycle-2 adjudicator's own lean.
  - Guarantee (e) now requires the resend inside the same request (Fable W-1). Handing the 401 to the page lost a value after a month change.
  - Case 4 checks that the stored login is unchanged and that the page does not reload (Fable W-2).
  - AC-1 reopens a month that was sent, not only one that was approved (Fable W-3).
  - The red run switches the guard off as well (Codex W-1).
  - Small wording fixes:
    - a resent request counts by its final outcome (Fable N-1);
    - the limit names transit time too (Fable N-2);
    - a held request starts a renewal (Fable N-3);
    - the audit-log fact is stated exactly (Codex N-1).
  - Cycle 4 verifies these edits on both lenses.
- **Cycle 4 on r10:** Codex **APPROVED**, clean (`S151-refinement-codex-c4.raw.md`). Fable **APPROVED-WITH-WARNINGS**, 0 / 1 / 2
  (`S151-refinement-reviewer-c4.md`): two CI cases still accepted the handing-to-the-page behaviour r10 forbade (W-1); what ends a request that is not
  re-sent (N-1); a leftover "lean" (N-2).
- **r11 (2026-12-21), the Orchestrator's three edits for them:** cases 1 and 2 now require the resend and the final answer, and the app rendering;
  a request that is not re-sent ends as an ordinary failure; the resend is stated as the rule. Cycle 5 on the internal lens verifies them
  (Codex approved r10; these edits only tighten two tests and two sentences).

## Open decisions
None for the owner, and none that blocks Part 1.

**Decided since r7 (owner, 2026-12-21):**
- **O-5 — where the panel runs:** the owner's other machine, where Docker works; the close records that run (see the owner rulings and "Where the tests run").
- **QUAL-303 postponed** to the full login with Statens SSO and Statens Brugeradministration: "Right now I want us to get the testing feature done".
  Part 1's hold-and-renew and its guard against a replaced login's 401 (point 5.1) are panel code and do not reopen it.

**For Part 2's plan (not S151):**
- **D-1 — How the chat session reaches the rule engine.** Every rule-engine address needs a login token (`RequireAuthorization("Authenticated")` on each
  route, e.g. `RuleEngine.Api/Program.cs:52`, `:160`), which collides with Part 2 point 2 (never the login token) and point 6 (the session only reads).
  Options, recorded without a lean: **(a)** the session logs in as its own demo identity and keeps the token to itself, never in the message folder, and
  points 2 and 6 are reworded; the token then sits beside untrusted text and reaches the whole API for 8 hours (SEC-003) unless narrowed. **(b)** a fixed
  command runs the rule code without the server: no token, no network, but a new reference to the rule engine, which only the two test projects have
  today (PAT-005), and it must be the same code as the server in the case. **(c)** step 6 sends no made-up input from the chat; causes are confirmed with
  demo people or by a normal session: simplest, weaker where the demo has no such person. Not listed: a rule-engine address without login, which would
  change the server's access rules and break "never on the server side".

**Readiness: READY for refinement Step 4 cycle 5** (the internal lens's verification of r11's three edits). Nothing blocks Part 1; D-1 belongs to Part 2's plan.
