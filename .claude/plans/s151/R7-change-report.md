# R7 change report — the test-panel refinement, r6 → r7

Drafter: `planner` (Opus 5.5), 2026-12-21. Input: r6, the R1 census (`.claude/plans/s151/reports/R1-test-panel-vs-S150.md`),
`docs/sprints/SPRINT-151.md`, QUAL-302 (`docs/operations/quality-finding-register.md:568`). Output:
`.claude/plans/test-panel/REFINEMENT-test-panel.md` (r7, 263 lines).

Code read at `a92944b2`. Master moved to `1b0893c9` while I drafted (the R1 commit: R1's report, QUAL-302, the launch
skill's step 1, the sprint log). `git diff --stat a92944b2 1b0893c9 -- src frontend tools tests docker` is empty, so
every code citation holds at both. Every file:line r7 adds was opened at `a92944b2`; none was copied unread from R1.

**In plain words.** r7 keeps r6's design and corrects what S150 made stale. It adds four things the brief asked for: how
the demo generator guarantees Dorte's and Charlotte's months; one list of test people that a test keeps in step with the
generator; the "Log ud" fix (QUAL-302) as part of Part 1; and, for Part 2's later plan, the open question of how a
read-only chat session can call the rule engine, which needs a login.

## 1. R1's 18 stale items

| # | R1 item (r6 line) | Where r7 absorbs it (r7 lines) | Note |
|---|---|---|---|
| 1 | Banner, "waiting for S150 ... NOT checked" (L3-6) | L3-8 | r7, 2026-12-21, `a92944b2`, R1 done; the 2026-12-20 line kept word for word |
| 2 | `DemoGenerator.cs:612-634` → `:710-760` (L33) | L35, L59, L71 | Full path `tools/StatsTid.DemoSeed/Generation/DemoGenerator.cs`; the pick `:720-726`, the leader `:627`; gate `ScaleConfig.cs:122` |
| 3 | `SkemaPage.tsx` lines (L35) | L37 | `:855-864`, `:1059-1065` (timers), `:584-603` (queue), `:271` (15 s); `api.ts:37-39`, read at `:62` |
| 4 | `SkemaEndpoints.cs`, save route (L37) | L39 | `:823`, `:935-937` |
| 5 | `api.ts:41-45` plus the `skipAuthReload` path (L40) | L42; point 5.4 L102-105; AC-3 L211; point 8 L115 | **Corrected against R1** (section 3, item C-1): only a 401 on the app's *first* calendar read ends the session; a 401 on a later refresh ends nothing |
| 6 | `Program.cs:48` is log rendering; middleware at `:650` (L41) | L43 | Header name `CorrelationIdMiddleware.cs:30`; "and the four other services" |
| 7 | `SkemaPage.tsx:306-322, 1126-1145`; `TeamOversigt.tsx:432` (L42) | L44 | `:317-332`, `:1141-1160`; `pages/approval/TeamOversigt.tsx:449` |
| 8 | Name the committed SQL; "byte-identical" means to S150's close (L62) | L86-88; AC-4 L213 | `99-demo-seed.sql`, header `:13`, `CommittedDemoSeedTests.cs:22-31`; months not in it (`SqlEmitter.cs` has no activity code) |
| 9 | Klaus guaranteed because lowest-id non-manager (L55) | L35, L59 | "a change to the tree moves that guarantee to someone else" |
| 10 | Cast table: agreements, OK versions, fraction, 11 reports; `_0284` not in the cast (L51-58) | L56-64, L66-67 | SQL rows verified (`:2020`, `:338`, `:1458`, `:59`, `:35`, `:319`, `:30`); fraction and reports from R1's generator run, labelled so |
| 11 | Rule-engine addresses: token, whole config, `evaluate-timeline` (L101-102, L136-137) | Part 2 point 6 L136-137; Part 3 step 6 L178-182; D-1 L254-261 | `RuleEngine.Api/Program.cs:121`, `:32-34`, `:115-118`; weekly id `RuleRegistry.cs:62` |
| 12 | No commit stamp exists; new build work (L89-90) | Part 2 point 2 L121-125 | Verified: no `ARG` in any of the seven Dockerfiles, no `args:` in compose, no `SourceRevisionId`/`InformationalVersion` |
| 13 | Sealed part lists what payroll freezes (L124-126) | Part 3 step 1 L160-166 | R1 marked this an inference; **verified in code for r7** (`PlanInputs.cs:85-94`, `:115`, `:146`, `:232`, `:290`; `git log -S` dates the configurations to S148, customs and membership to S150 TASK-15010, the exception to TASK-15061). Also listed on the facts side; see section 4, D-a |
| 14 | Overtime and supplements unbuilt until stage 2 (L132) | Part 3 step 3 L172-174 | QUAL-BF-018, QUAL-BF-020; the S150 notes in `danish-agreements.md` (`:63`, `:81`) |
| 15 | R3: the row can be written (L179-180) | R3 L228-230; point 8 L112-116; AC-3b L212; Not included L193-194 | Now QUAL-302, fixed in S151 (brief item 4) |
| 16 | Assumption 1 (L153) | L198 | "Part 1 is S151's" |
| 17 | R1 risk (L177) | L225-226 | Closed by the census, with R1's impact grading |
| 18 | Assumption 2, fresh volume only (L154) | L199-201; AC-1 L208 | `99-demo-seed.sql:4-5`; the skill's step 1 is already fixed (told item 6) |

R1's further consequences outside the 18: §3 send check (L80-81), §3 paid-absence day bound (L47), §5/§7 landing pages
(L46), §7 "this week's overtime" is stale (L182), §2 the README pins (L68-69). Not absorbed: R1 §4's two unnamed research
files (`day-attribution-midnight-crossing-research.md`, `vacation-settlement-law-research.md`) — Part 3's source list
names "the verified research files" generally, so no change was needed; R1 §5's per-page register rows QUAL-287/288/292/297
— they do not touch the cast (QUAL-292, inference by R1) and listing them would add length without a consequence.

## 2. The brief's items 2–9

| Brief item | Where r7 absorbs it (lines) | Note |
|---|---|---|
| 2 Guaranteed months | Part 1 point 2 L70-88; cast table L58; AC-1 L208; AC-1b L209; AC-4 L213 | Placement (in `GenerateActivity` `:107`, before the move pass `:130` and the fill `:138`, no random draw); month before the **load** (`:634-641`, `ReferenceDateResolver.cs:41`); loader outcomes, sender and decider, the fixed reason (`DemoLoader.cs:610`, `:710-711`, `:28-37`, `:804`; outcomes `DemoGenerator.cs:657`); the move-pass hazard (AC-4); the committed SQL. **The absence lean** at L82-85 is marked "the Orchestrator's lean, for Step 4 to challenge, not an owner ruling", with the reason (her send depends only on work time and allocation; an absence brings untested rules and a random part the cast file cannot describe). I extended it to Charlotte as a drafter's proposal, labelled so. Also added as a proposal: generation fails by name if Dorte or Charlotte is not an active report of Marianne (L74) |
| 3 Persona names in several places | L66-69; AC-4 L213 | The cast file is the frontend's single source and plain data the generator's test reads; AC-4 compares; the skill (`SKILL.md:18-27`) and README (`:79-82`, `:88-89`, `:94-97`) change in the same change. R1 cited README lines 89 and 97 only; the table at `:79-82` and the `_0284` advice at `:95` also name people |
| 4 R3 → QUAL-302, told | Point 8 L112-116; point 5 intro L93-94; table L40; AC-3b L212; Not included L193-194; R3 L228; Assumption 5 L204 | Marked told under the 2026-12-19 rule. **Design consequence, a proposal for Step 4:** because "Log ud" is product code, the write count, the typing lock and the wait become product code too, and the panel uses them, where r6 had the panel count the app's requests itself. AC-3b's tests run in CI, since this is product behaviour |
| 5 Late-401 second path | Point 5.4 L102-105; table L42; AC-3 L211 | The order holds: leaving the app ends the code that would handle a late answer by either path, and the new app's first calendar read already carries the new login. Added to AC-3: the calendar read as one of the hanging reads. Point 8 notes that the calendar read's logout needs no wait (no page with typing has opened yet, `RequireAuth.tsx:87-89`) |
| 6 Landing pages; paid-absence bound | L46, L47; AC-1 L208 (press "Godkend måned" by name); routes L107-108 | Flex-cap action `TeamOversigt.tsx:316-321` in the opened row (`TeamRowDetail`, from `:175`), approve `:406`; day marks `SkemaGrid.tsx:61`, `:729`, `:962`; bound `SkemaEndpoints.cs:2370`, texts `SkemaPage.tsx:131-141` |
| 7 Assumption 2 and the recipe | L199-201; AC-1 L208 | The skill fix itself is the Orchestrator's (done at `1b0893c9`) |
| 8 Parts 2 and 3 facts; R1's decision item | L121-125, L136-137, L160-166, L172-174, L178-182; D-1 L254-261 | Facts corrected, no redesign. D-1 recorded neutrally, three options with trade-offs, no lean, "For Part 2's plan (not S151)", not blocking Part 1. I noted why an unauthenticated rule-engine address is not among the options |
| 9 Banner, Risks, Assumptions, Review record, Readiness | L3-8; L225-230; L198; L247-248; L263 | Review-record r7 line as briefed. Readiness: "READY for refinement Step 4" |
| 10 Keep structure, rulings, Danish texts, length | whole file | O-1 … O-4 identical to r6 (diffed). New Danish text: "Log ud alligevel" (mirrors "Skift alligevel"). The Codex r3 record's old lines kept as history, with today's `:693, :935` beside them (L243). **Length: 263 lines against r6's 201.** The growth is the brief's new content (point 2 alone is 19 lines, from 3); stale text was replaced, not annotated |

## 3. Facts that contradict the brief or R1

| # | Claim | What the code shows | Evidence |
|---|---|---|---|
| C-1 | R1 L40 and item 5: "the calendar **refresh** opts out with `skipAuthReload` and then ends the session through `useAuth().logout()`"; the brief's item 5 and QUAL-302's row say the same of "a read that opts out of the reload" | Both the first read and the refreshes opt out, but only a 401 on the **first** (bootstrap) read ends the session. A 401 on a refresh is a quiet retry. Until the first read succeeds, `RequireAuth` shows only the loading screen, so this path cannot lose a typed value | `useCalendarBootstrap.ts:243` (the call), `:264-273` (`fail`: bootstrap sets `unauthorized`, refresh retries), doc `:131-144`; `RequireAuth.tsx:73-75`, `:87-89`, `:96-100` |
| C-2 | R1 and the brief: `MoveOffDaysOff` throws `GenerationFailedException` (`DemoGenerator.cs:218-230`) | It throws `InvalidOperationException` (`:257-261`; `:218-230` is its doc comment). The command line wraps it as `GenerationFailedException` and exits 3. A test that calls `Generate()` in process, as `CommittedDemoSeedTests` does, sees `InvalidOperationException` | `DemoGenerator.cs:239`, `:257-261`; `tools/StatsTid.DemoSeed/Program.cs:53-58`, `:91-98`; `DemoPinSeedSelectionTests.cs:54` catches `InvalidOperationException` |
| C-3 | R1 line numbers: outcomes `:650`, fill `:139`, SQL header `:14`, reject reason `:805`, loader roles `:22-37`, `useCalendarBootstrap.ts:234-236` | `:657`, `:138`, `:13`, `:804`, `:28-37` (class doc), `:243` (the call; `:234-242` is its comment) | as cited; r7 uses the corrected lines |
| C-4 | Brief: "git keeps r6 at `172e1881`" | `172e1881` holds r6 before the O-4 correction; the last r6 is at `44f178d2` | `git log -- .claude/plans/test-panel/REFINEMENT-test-panel.md` |
| C-5 | Brief: master at `a92944b2` | Master is `1b0893c9` (no code change since `a92944b2`) | `git log`, `git diff --stat` |
| C-6 | R1 item 13 is an inference | Verified in code (see item 13 above) | `PlanInputs.cs` |

## 4. Questions for the Orchestrator

- **Q-1 (QUAL-302's row text, C-1).** The row's sentence "a read that opts out of the reload ... ends it through
  `useAuth().logout()`" is true only of the app's first calendar read, and that path cannot lose an entry. The register is
  Orchestrator-only; r7 states the precise version.
- **Q-2 (an adjacent, unregistered loss).** A save sent after the login has run out on its own (8 hours, SEC-003) is refused
  and the page reloads, losing the typed value: the app checks the login's end only when it starts (`AuthContext.tsx:57-71`),
  and `handle401` (`api.ts:41-45`) reloads. r6's R3 said this path "belongs in the same look"; QUAL-302 does not cover it,
  and no row does. r7 records it neutrally in R3 (L228-230) and keeps it out of Part 1. I did not treat it as told: what the
  app should do when a login expires mid-typing is a product choice, not a mirror of the switch order. Register it?
- **Q-3 (Step 4 should look at the design shift in brief item 4).** Making "Log ud" wait means the write count, the typing
  lock and the wait are product code (L93-94), not panel code as r6 had it. One shared mechanism seemed clearly better than
  two that can disagree, so I drafted it as a proposal, not a question; the reviewers should test that reading.
- **D-a (drafter's clarification, Part 3 step 1).** R1 says to list the frozen items under *Sealed*. Membership, a leader's
  exception and the customs are also facts the independent step-2 calculation needs; sealing them only would blind it. r7
  lists them on both sides, as recorded (facts) and as frozen (sealed), and calls a difference a finding. This is a
  correction of wording, not a redesign, but it is for Parts 2 and 3's plan to confirm.

No item needs an owner ruling.
