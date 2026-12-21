# R1 - the test-panel refinement (r6) checked against S150

Read at master `44f178d2`. S150 range `5b557e1e..d3bf98bc`. Nothing in the repository was changed except this file. Labels: **verified** = read in code or produced by running the generator; **inference** = reasoned, not run.

How I got the cast evidence without writing into the repository: `dotnet run --artifacts-path <scratchpad>/art --project tools/StatsTid.DemoSeed -- generate --scale full ... --out <scratchpad> --manifest <scratchpad>` (build output and both files outside the repo; `git status` showed no new change from it). I did the same at `5b557e1e` (extracted with `git archive` into the scratchpad) and compared the two manifests.

---

## Plain-language summary (for the product owner)

**What did not change, so it still holds.** The login page's five people, the demo password (`password`), the cast you chose (same names, agreements, roles and reporting lines: I generated the demo with S149's code and with S150's code for the same date and the trees, reporting lines, roles, part-time fractions and every month's outcome came out identical). Klaus (`_0304`) is still the person forced into a "sent" month for Marianne, and not by luck: he is the lowest-numbered non-manager under her. The login, token handling, `logout()`, the 401 handler, the month grid's save timing and queue, the correlation id and the browser-test config were **not touched** by S150. The design for switching users therefore stands. QUAL-242 (a failed save lost after leaving the page) is still open and unchanged.

**What did change, and the plan must know.**
1. **Line numbers moved** (the save route 674 -> 823, the persona block 612 -> 710, `SkemaPage.tsx` about +14). No design effect; citations need refreshing (list at the end).
2. **The committed demo SQL** the refinement means is `docker/postgres/99-demo-seed.sql`. S150 regenerated it, but only its settings part (two hunks from line 7245 on); people, roles and projects are byte-identical. The months are not in that SQL at all (they go in through the API from the manifest), so the planned generator edit cannot change the SQL by construction.
3. **Months are now filled slightly differently**: no work on 5 June and 24 December (paid days off given to everyone), and a random absence that lands on a holiday or on such a day is moved. The send check was rewritten to match (those days count as covered; holidays come from the code's calendar, not a database table). This changes nothing about who has which month. No new refusal sits on send, approve, reject or reopen (section 3).
4. **Part 3 is more constrained than the refinement says.** Every rule-engine address needs a login token, and the six that read an agreement configuration now need the **whole configuration inside the request**. And S150 deliberately pays **no overtime and no supplements** (stage 2 is not built), so many "wrong number" cases will correctly end at "not built yet".
5. **The launch recipe has one trap**: its step 1 ("demo already loaded, skip the reseed") is wrong for any database volume made before S150, because `init.sql` changed. Such a volume must be wiped (the owner's "reseed, don't migrate").
6. **R3 can be written down now**: nothing in S150 touched logout or the 401 path, and no register row exists for it.

Nothing I found needs an owner decision (see "Needs a decision").

---

## 1. The "What exists today" table, row by row

Files S150 touched among those the table names: `SkemaPage.tsx` (2 commits: `6a94f196`, `1832af1b`, display code only), `SkemaEndpoints.cs` (10), `DemoGenerator.cs` (2: `3bf50b7d`, `049f7a9e`), `TeamOversigt.tsx` (6). **Untouched** (`git log 5b557e1e..d3bf98bc -- <path>` empty): `LoginPage.tsx`, `lib/api.ts`, `AuthContext.tsx`, `playwright.config.ts`, `CorrelationIdMiddleware.cs`.

| Row (refinement line) | At `44f178d2` | Evidence (current file:line) |
|---|---|---|
| L31 Login page lists five test people, fills the form, does not log in | **True** | `frontend/src/pages/LoginPage.tsx:26-53` (`demo_styx1_0284`, `_0025`, `_0001`, `_0285`, `demo_admin`); `fillLogin` sets `setPassword('password')` at :57; text "Adgangskode for alle" :110. Not touched by S150 |
| L32 `demo_styx1_0284` reports to `_0001`, not to `_0025` | **True** (verified by running the generator) | manifest edge `{"employeeId":"demo_styx1_0284","managerId":"demo_styx1_0001"}`. Extra fact: `_0284` is Cecilie Thomsen, **AC OK26** (`99-demo-seed.sql:318`) |
| L33 Months dealt anew; one of the leader's people guaranteed sent. `DemoGenerator.cs:612-634` | **True; lines moved** | guarantee block now `DemoGenerator.cs:710-760` (`if (_config.CurateDemoPersonas)` :718; `LeaderPersonaUserId` :627; `GenerateActivity` :644). At `5b557e1e` these were :612-655, :529, :546. The block's logic is unchanged (diff shows no edit inside). Gated by `ScaleConfig.cs:122` (full scale only). The curated person is the lowest-id active non-manager report of `_0025` (`OrderBy(UserId)`, :722-726); verified: `_0041 _0057 _0073 _0090` all hold `LOCAL_LEADER` in the SQL, so `_0304` is first |
| L34 Manifest ignored by git | **True** | `.gitignore:51` = `tools/StatsTid.DemoSeed/demo-manifest*.json` (the recipe's `.local/` path is another folder; the recipe works either way) |
| L35 1 s debounce; queue one at a time; each save uses the login stored when sent. `SkemaPage.tsx:566-588, 1043-1055, 1089-1119` | **True; lines moved about +14** | work-time debounce `SkemaPage.tsx:855-864` (1000 ms at :863); cell debounce `:1059-1065`; `saveSerialNoRef` :584, `saveSerial` :586-603 (a promise chain through `saveTailRef`, bounded by `SAVE_QUEUE_WAIT_MS = 15_000` :271); callers :693 and :935; unmount flush comment :1100, `firePendingNow` :1118-1135, `goToPrev/NextMonth` :1141/:1151. `api.ts`: `getToken()` :37-39, read at send time :62 (ETag path :597). S150 changed **no** timing, queue or token logic (whole diff read) |
| L36 QUAL-242 | **True, unchanged** | `docs/operations/quality-finding-register.md:508`, status REGISTERED (S147). S150's only diff hit is a mention inside QUAL-241's row |
| L37 HR may save on behalf. `SkemaEndpoints.cs`, save route | **True; lines moved** | route `SkemaEndpoints.cs:823` (was :674); employee-only-own :890-892; `writeFloor` = LocalHR when actor is not the subject :935-937 |
| L38 `logout()` removes the login before the page sends | **True** | `AuthContext.tsx:124-133` (`removeItem(TOKEN_KEY)` :125 first); the page's unmount flush `SkemaPage.tsx:1100-1106` then sends without a token |
| L39 Login shared by tabs (`statstid_token`) | **True** | `api.ts:13`, `AuthContext.tsx:17` |
| L40 A 401 clears the login and reloads whichever login was used. `api.ts:41-45` | **True, one exception unstated** | `handle401` `api.ts:41-45`, called :77-79 and :625-626. Exception (S143, not S150): a caller may pass `skipAuthReload`; the calendar refresh does (`hooks/useCalendarBootstrap.ts:234-236`), and then `RequireAuth` ends the session via `useAuth().logout()`, which also removes the stored token whichever token the request carried. Inference: the panel reloads the whole app after every login, so a late refresh answer cannot outlive the page; the plan's "late 401 cannot clear the new login" argument should name this second path |
| L41 `X-Correlation-Id`; logs print it. `CorrelationIdMiddleware.cs`; `Program.cs:48` | **True** | middleware `src/Auth/StatsTid.Auth/CorrelationIdMiddleware.cs:30,64`; registered in all five services (Backend `Program.cs:650`, RuleEngine `:24`, Orchestrator `:38`, Payroll `:221`, External `:41`). Backend `Program.cs:48` is the log-scope rendering (`AddSimpleConsole`), not the middleware |
| L42 `/tid/registrering` reads `?year=&month=`; arrows do not update the address; leader page has none. `SkemaPage.tsx:306-322, 1126-1145`; `TeamOversigt.tsx:432` | **True; lines moved** | `SkemaPage.tsx:317-332` (`useSearchParams` seeds `useState`); arrows :1141-1160 call only `setYear/setMonth`, no `setSearchParams` in the file. `TeamOversigt.tsx:449` (`useState(() => parseTodayYearMonth(calendarToday))`, was :432); no `useSearchParams` in that file |
| L43 CI browser tests on the dev server, no demo people. `playwright.config.ts` | **True** | `playwright.config.ts`: `command: 'npm run dev'`, port 3000, `retries: 2`; CI job `e2e-tests` `.github/workflows/ci.yml:325-368` uses `docker/docker-compose.yml` only (the demo overlay says it is never referenced by CI, `docker-compose.demo.yml:2-3`); `e2e/helpers/auth.ts:12` logs in with the base-seed users. No `dev:test` script exists yet (`frontend/package.json`) |

---

## 2. The cast (Part 1, point 1) and the generator

**Which committed SQL file.** `docker/postgres/99-demo-seed.sql`: full scale, seed 42, reference date 2026-06-15 (its header, line 14). The demo overlay mounts it as `zz-demo-seed.sql`. `tests/StatsTid.Tests.DemoSeed/CommittedDemoSeedTests.cs:20-30` requires it to equal what `new DemoGenerator("full", 42, ReferenceDateResolver.PinnedDefault)` emits. (The other committed SQL files are smoke-scale goldens in `tests/StatsTid.Tests.DemoSeed/Golden/`; not what the refinement means.) It carries organisations, users, role rows, projects and config; **no activity and no reporting edges** (header lines 8-9; `SqlEmitter.cs:266`; the header's count line holds no activity count, `SqlEmitter.cs:255-275`). Edges and months come from the manifest and the API loader.

**What S150 changed** (`git diff 5b557e1e d3bf98bc -- tools/StatsTid.DemoSeed`, 9 files):
- `DemoGenerator.cs`: (a) invariant-culture date strings; (b) the customary days, local profiles and HR facts are now built **before** the month fill (:116-139); then `MoveAbsencesOffDaysOff` (:130, :197) moves an absence the picker put on a holiday or on a whole paid day off given to everyone to the next free non-boundary working day, with no random draw; (c) `AllocatedMonthBuilder.Fill` takes a day rule (`DanishHolidays.DemoWorkdayRule`, `DanishHolidays.cs:43-53`) and registers no work on those days. **No edit to the tree/user draw, the personas, the LOCAL_ADMIN pick (:378-390, second non-manager) or the leader guarantee (:710-760).**
- `99-demo-seed.sql`: two hunks (`@@ -7245`, `@@ -7324`): the local-profile INSERT loses the retired `max_flex_balance` column; remarks on customs and HR facts reworded. Lines 1-7244 (organisations, users, roles, projects) are byte-identical to `5b557e1e`.
- TASK-15020 (`tests/StatsTid.Tests.DemoSeed/DrawFingerprintTests.cs`; sprint log `docs/sprints/SPRINT-150.md:102, 3356-3426`): SHA-256 of the manifest minus absence dates, work time and allocations, plus one extra draw read from `_rng` after `Generate()`, for two worlds. **It pins the smoke scale** (`DrawFingerprintTests.cs:60`: `new DemoGenerator("smoke", ...)`; seeds 47 and 45, dates 2026-01-15 and 2026-07-15), where `CurateDemoPersonas` is false. By itself it does not cover the full-scale cast.
- PIN-1 re-pin (TASK-15082) concerns pay lines at seeds 47/45; no persona effect.

**Answer: the cast's ids, names, agreements, roles and reporting lines did not move.** Evidence (verified):
1. Same-date comparison at the two commits (full, seed 42, reference date 2026-12-01): `trees`, `reportingEdges` (3226), `roleGrants`, `profileEdits` (347), `vikars`, `messyCases`, `unitPlans` IDENTICAL; activity rows (employee, year, month, outcome, absence type and hours) IDENTICAL; work time and allocations identical; 0 absence dates moved (November has no holiday or paid custom).
2. Per person (SQL row = `docker/postgres/99-demo-seed.sql`):

| Person | SQL | Manifest (rolling run, ref 2026-12-01, activity month Nov 2026) |
|---|---|---|
| `_1986` Dorte Bruun | :2020 HK OK24 "Standard"; EMPLOYEE role :5846 | reports to `_0025`; no activity row |
| `_0304` Klaus Christiansen | :338 AC OK24 "Chefkonsulent"; role :4164 | reports to `_0025`; profile edit **part-time 0.849**; Nov 2026 `EMPLOYEE_APPROVED`, 0 absences |
| `_1424` Charlotte Schmidt | :1458 HK OK24 "Chefkonsulent"; role :5284 | reports to `_0025`; no activity row |
| `_0025` Marianne Jensen | :59 HK OK24 "Kontorchef"; `LOCAL_LEADER` :3416 | reports to `_0005`; **11 direct reports** (0041, 0057, 0073, 0090, 0304, 0589, 0865, 1144, 1424, 1702, 1986) |
| `_0001` Emil Christensen | :35 AC OK24 "Kontorchef"; `LOCAL_HR` :3395 | tree root |
| `_0285` Laura Larsen | :319 AC OK24 "Kontorchef"; `LOCAL_ADMIN` :3666 | reports to `_0002` |
| `demo_admin` | :30 "Demo Global Admin", AC OK24, home `MINX`; `GLOBAL_ADMIN` :3389 | no edge |

   In this draw Marianne's team has `_0041` REJECTED, `_0090` APPROVED, `_0304` EMPLOYEE_APPROVED (curated). Dorte and Charlotte have no month. The refinement's gap statement is accurate: nobody on the team is guaranteed a filled-unsent or a rejected month (the REJECTED/APPROVED ones above are random).
3. Inference: the same holds for other dates and for the pinned file, because the user and edge draws come before every S150 change, `BuildReportingTree`/`GenerateTree` were not edited, and the pinned SQL's users section is byte-identical.

**Consequences for the plan (the generator edit).**
- Put it in `GenerateActivity` after the random loop beside the existing guarantee (:710-760). That is before the move pass (:130) and the fill (:139), so the new months get the day rule like any other, and it uses no `_rng`. Add an entry, or override the outcome of an existing one, for `_1986` (`NONE`) and `_1424` (`REJECTED`). An existing random entry may carry up to 3 absences, so "filled and allocated, unsent" could include an absence day; the plan should say whether to clear `Absences`.
- Outcomes are `NONE | EMPLOYEE_APPROVED | APPROVED | REJECTED` (:650). The loader saves registrations for every activity row including `NONE` and sends/rejects only `!= NONE` (`Loading/DemoLoader.cs:587`, :612-690). The global admin sends, the tree root (`_0001`) approves or rejects; roles swap for the root's own month (`DemoLoader.cs:22-37`). The reject reason is the fixed text "Demo: returneret til korrektion." (`DemoLoader.cs:805`), so AC-1b's "with a reason" is met by construction.
- The month is the one before the load date: `--reference-date rolling` resolved to 2026-12-01 on 2026-12-21, so the guaranteed month is November 2026 now.
- New hazard: `MoveOffDaysOff` throws `GenerationFailedException` if an absence has no free non-boundary working day (`DemoGenerator.cs:218-230`); `DemoPinSeedSelectionTests` treats that as "seed does not qualify". For AC-4's "a recent date", write the test so it names its date and does not assume every date generates (inference).
- Three places name the personas and must agree: `LoginPage.tsx:26-53`, `DemoGenerator.cs:627`, and the launch skill's list. The refinement's "one shared file" fixes only the first.

To reproduce the cast without Docker: `dotnet run --artifacts-path <outside-repo-dir> --project tools/StatsTid.DemoSeed -- generate --scale full --reference-date rolling --out <outside>/seed.sql --manifest <outside>/m.json`, then read `reportingEdges`, `activity`, `profileEdits`.

---

## 3. The guaranteed months, and what S150 changed in a month's life

**Send** (`src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs`, `ExecuteSendAsync` :2351-; coverage (5d) :2606-2700, allocation (5e) :2702-2760). S150 changes (diff hunks :301-330, :2408, :2484-2600, :2686):
- Holidays come from `DanishCalendar.IsHoliday(d)` (SharedKernel), not the dropped table `danish_public_holidays`. **5 June and 24 December are not holidays** (comment ~:2599). Ascension Day (a Thursday) is.
- New step 4b `WithoutCustomCoveredDaysAsync` (:2209-2253): an uncovered weekday counts as covered if the day's custom is a whole-day closure day, or a paid day off given to everyone that fills the day's planned hours. It needs the person's dated profile; if unreadable the day stays uncovered.
- **Not added**: no "month must have ended" refusal, no norm, flex or hours-total refusal on send (no future-date or `MonthNorm` test anywhere in the send command). Dorte can send any month whose workdays are covered and whose per-day work equals allocation.
- Allocation gate (per day worked = allocated within 0.005, absences excluded) unchanged.

**Approve, reject, reopen.** Unchanged except: reopen no longer writes a "prior month reopened" row to HR's backdate worklist (`worklistRepo.WriteForPriorMonthReopenedAsync` removed, hunk `@@ -2146`; HRP-001b RETIRED in `docs/operations/hr-follow-up-process-register.md`); payroll no longer refuses a month because the previous one is unapproved (HRP-024 RETIRED; `PriorMonthNotApprovedException` deleted, used at `Integrations.Payroll/Program.cs:414,560,775` at S149). Four-eyes (a sender may not decide) unchanged. The team-overview roster now computes the norm with `MonthNorm.ForDay` (:1347-) and carries `flexOutcome`; neither refuses anything. R4 still holds: reopen at :1877, export lock ~:2076.

**Save (what Dorte types).** `SkemaEndpoints.cs` grew by about 1000 lines. The new or extended refusal a tester can meet is the paid-absence day bound (`kind = "paid-absence-day-bound"`): absence hours limited to planned minus worked minus the paid custom's credit. An absence on a day with 0 planned hours (a holiday) is refused, and a whole care or senior day takes the rest of the day (texts at `SkemaPage.tsx:131-141`; e2e commit `a3fdcc52` changed the journey to step past holidays). The panel's browser test types project hours and work time, not absences, so it does not meet this; a tester who tries vacation on Ascension Day will, and that is not a panel defect. (Whether work time on a holiday is refused I did not trace.)

**"21 days of typing"** is still true (inference): per workday one work interval plus a project allocation; manual hours were retired (ADR-043 D10; comment `SkemaPage.tsx:451-453`).

**Which days will be empty.** The demo customs are 5 June, 24 December (paid, given to all) and the Friday after Ascension (closure; stays a working day) (`99-demo-seed.sql` customs block :7302-). A guaranteed June or December month has a deliberately empty 5 June / 24 December that the send check accepts. None of this blocks sending.

---

## 4. Part 2 and Part 3

**Sources (Part 3 step 2).** All named files exist. S150 edited none of the research files or `agreement-source-register.md` (`git log 5b557e1e..d3bf98bc -- docs/references` lists `danish-agreements.md` only). `danish-agreements.md:3` still says "Summary ... Source of truth: CentralAgreementConfigs ... and wage_type_mappings", so "not a source" stands; S150 added dated "S150 note" blocks saying what the code no longer does. Two research files the refinement does not name exist (and pre-date S150): `day-attribution-midnight-crossing-research.md`, `vacation-settlement-law-research.md`. ADR-043 is now built through stage 1, so "ADRs on how to read the agreement" includes a half-built decision. Per `danish-agreements.md`'s S150 notes: since wave 2b (TASK-15030, marker `monthly-norm-v1`) `SUPPLEMENT_CALC` answers with no lines, no overtime or merarbejde line is made (every hour above the month's norm is flex), flex above the plus cap is forfeited unless `PAY_1_1`; overtime at +50 % for ordered hours and supplements return in stage 2. So number complaints about overtime or supplements will mostly end "not built yet" (QUAL-217, QUAL-227, QUAL-BF-018..020).

**Rule-engine addresses (step 6; Part 2 point 6).** `src/RuleEngine/StatsTid.RuleEngine.Api/Program.cs`: POST `/api/rules/evaluate` :30, `/evaluate-absence` :54, `/evaluate-flex` :80, `/evaluate-timeline` :121, `/validate-entitlement` :178, `/check-compliance` :184, `/check-overtime-governance` :203; GET `/available/{okVersion}`, `/classifications`. The same set exists at `5b557e1e`. What changed or was always true:
- Each is `RequireAuthorization("Authenticated")`: **a login token is needed** (the rule-engine port is published, `docker-compose.yml:55 "5200:8080"`). A read-only chat session that sends made-up input must get a token, which meets Part 2 point 2 ("never the login token") and point 6 ("no changing calls to the app") head on.
- "The six routes that read an agreement configuration take it from the request (ADR-043 D12, R-8)" (`Program.cs:32-34`): `EvaluateRequest.Config` (`Contracts/EvaluateRequest.cs:20`); `evaluate-timeline` needs a config per piece naming agreement and OK version, flex membership, customary days, cutoffs (:104-120). **Made-up input must carry a full configuration.** Step 6's one line understates this.
- They still **store nothing**: handlers take only `RuleRegistry` and the request.
- Weekly pipeline: `Orchestrator/Services/WeeklyCalculationPipeline.cs` deleted, `weekly-calculation` retired (`OrchestratorScopeHelpers.cs:42`); Orchestrator routes are only `/api/orchestrator/execute` and `/tasks/{id}` (same as S149). The Backend no longer calls the Orchestrator (committed compose diff: `ServiceUrls__Orchestrator` removed; backend `depends_on` is now `rule-engine`). `/api/rules/evaluate` still registers the weekly rule ids (`RuleRegistry.cs:62,100,272`) and would still answer, but pay no longer uses them (`WeeklyTimelineCore.cs` deleted, `MonthlyTimelineCore.cs` added). A case reproduced through the weekly id would compute a number payroll does not produce; name `/api/rules/evaluate-timeline` (marker `monthly-norm-v1`) as the pay-equivalent route.

**Commit stamp vs Dockerfiles and compose.** Absent today and unchanged by S150: `src/Backend/.../Dockerfile` and `src/RuleEngine/.../Dockerfile` have no `ARG`, copy only `src/` folders; compose builds with `context: ..` and no `args:`; no `SourceRevisionId`/`InformationalVersion` in any csproj or `Directory.Build.props`. "ukendt" is the answer for every service today; the stamp is new work in the Dockerfiles and `docker-compose.yml` (which carries the Orchestrator's uncommitted edit, outside this question).

---

## 5. Risks and registers

- **R3 / QUAL-242.** Row `quality-finding-register.md:508`, REGISTERED, unchanged. S150 did not touch `AuthContext.tsx`, `lib/api.ts` or `LoginPage.tsx`. No QUAL or SEC row covers logout losing the last entry (searched logout, handle401, "Log ud"). The register has 321 QUAL rows, last id QUAL-301, so the row can be written now (take the next free id when writing).
- **S150 register rows near the panel's pages** (S150 added QUAL-284..301, QUAL-BF-014..020, SEC-076, F11..F15, HRP-027/029/030; retired HRP-001b, HRP-024):
  - Employee page: QUAL-292 (a save on a day before the person's first agreement record answers a plain 500; the cast is unaffected, inference), QUAL-287, QUAL-288, QUAL-297.
  - Leader page: a new flex-cap exception action in the expanded row (`TeamOversigt.tsx`, `components/FlexCapExceptionAction.tsx`; HRP-029, SEC-076). A panel test that clicks through Marianne's expanded rows meets a new control.
  - HR page `/admin/opfoelgning` (`App.tsx:125-126`, unchanged): the weekly-reach rows are gone; new rows HRP-027/029/030; `WorklistList.tsx` +128 lines.
  - Login: no new row. SEC-003 (8 h tokens, no revocation) shows an edit in the S150 diff (content not read in full); the S147 note on it says login is refused from the day after the last working day, which does not affect the cast.
- **R1** is closed by this report: low impact on Part 1, medium on Parts 2 and 3 (rule-engine request contract, stage 2 unbuilt). **R4** holds (section 3).

---

## 6. The launch recipe (`.claude/skills/launch-demo-system/SKILL.md`)

Not touched by S150; its "verified" date is 2026-07-24 (S122).
- **Still correct** (the generate command ran as written: 6 orgs, 3350 users): flags, the benign `--verify` exit 5, the eight services and ports, the overlay mount, the password, the persona list, the SEC-053 note, the "`_0025` guaranteed a member awaiting approval" line.
- **Stale or risky:**
  1. **Step 1 ("count > 3000 -> skip") is wrong for a volume created before S150.** `docker/postgres/init.sql` changed by 406 lines (`danish_public_holidays` dropped; `flex_cap_exceptions` created; `payroll_export_records` altered; the local-profile table loses a column; the backdate worklist altered). The volume survives `down` and init scripts run once, so an old volume under the new Backend image fails. The recipe needs "if the volume predates S150: `down -v`". Part 1's AC-1 test must start from a fresh seed.
  2. The recipe calls `_0284` just an Employee; he is also AC OK26 (relevant only if the plan uses him).

---

## 7. Anything else

- **Landing pages**: routes unchanged (`App.tsx` not in the S150 diff): employee `/tid/registrering`, leader `/godkend/oversigt`, HR `/admin/opfoelgning`. New on them: Skema day rows from `days[]` (planned hours, "lukket", "ikke flex", "medregnet"; `SkemaGrid.tsx` +314), the team overview's balance says why it moved (`flexOutcome`) and has a flex-cap exception action.
- **Part 1's timing premises hold**: 1 s debounce (`SkemaPage.tsx:863`, `:1065`), queue (`saveSerial`), 15 s bound (:271), flush on unmount (:1100).
- **Weekly settlement is gone**: any panel text or case template talking about "this week's overtime" is stale.
- Other persona pins: `tools/StatsTid.DemoSeed/README.md` lines 89 and 97 (curation text).

---

## Stale in the refinement (exact text; line numbers are in `REFINEMENT-test-panel.md`)

1. **L3-6** banner: "waiting for S150 ... overlap with S150 is NOT checked (R1)". Now checked: S150 closed at `d3bf98bc`, master `44f178d2`.
2. **L33** "`DemoGenerator.cs:612-634` (`CurateDemoPersonas`)" -> `DemoGenerator.cs:710-760` (`:718` the `if`, `:627` the constant, `:644` `GenerateActivity`). Logic unchanged.
3. **L35** "`SkemaPage.tsx:566-588, 1043-1055, 1089-1119`" -> `:584-603` (`saveSerial`), `:855-864` and `:1059-1065` (the debounces), `:1100-1135` (unmount flush, `firePendingNow`); `api.ts` `getToken()` :37-39.
4. **L37** "`SkemaEndpoints.cs`, save route" -> `SkemaEndpoints.cs:823` (route), `:935-937` (LocalHR write floor).
5. **L40** "`api.ts:41-45`" is right; add that the calendar refresh opts out with `skipAuthReload` (`useCalendarBootstrap.ts:234-236`) and then ends the session through `useAuth().logout()`.
6. **L41** "`Program.cs:48`" is the Backend's log rendering; the middleware is registered at `Backend/Program.cs:650` (and in four other services).
7. **L42** "`SkemaPage.tsx:306-322, 1126-1145`; `TeamOversigt.tsx:432`" -> `SkemaPage.tsx:317-332`, `:1141-1160`; `TeamOversigt.tsx:449`.
8. **L62** "The committed SQL file must stay byte-identical. Done after S150 is pushed, because S150 may touch the generator." -> name it: `docker/postgres/99-demo-seed.sql` (full, seed 42, 2026-06-15, checked by `CommittedDemoSeedTests`). S150 did regenerate it (two config hunks), so "byte-identical" means to the S150-close version; the months are not in it.
9. **L55** "Sent (guaranteed today)" -> true because `_0304` is the lowest-id active non-manager under `_0025` (`DemoGenerator.cs:722-726`); say so, so a change to the tree is understood to move him.
10. **L51-58 cast table**: add agreement and OK version (Dorte HK OK24; Klaus AC OK24, part-time 0.849; Charlotte HK OK24; Marianne HK OK24 with 11 reports; Emil AC OK24; Laura AC OK24) and that the login page's employee `_0284` is not in the new cast.
11. **L101-102 and L136-137** "send made-up input to the rule engine's calculation addresses (`/api/rules/evaluate` and its siblings), which store nothing" -> they still store nothing, but each needs a login token, the six config-reading routes need the **whole agreement configuration in the request**, and pay no longer uses `/evaluate`'s weekly rule ids; use `/api/rules/evaluate-timeline` (`monthly-norm-v1`). `RuleEngine.Api/Program.cs:30-160`.
12. **L89-90** "the commit ... is stamped on the containers when they are built" -> no mechanism exists in any Dockerfile or compose file; new build work.
13. **L124-126** Part 3 step 1 "Sealed: the rule values the system uses": since S150, payroll also freezes customary days, flex membership, flex-cap exceptions and the `monthly-norm-v1` marker into each month's proof (SPRINT-150 W1; inference from the sprint text, manifest contract not read in code); list them.
14. **L132** "A rule not built yet is named as such" -> add that overtime, supplements and ordered-hours handling are deliberately unbuilt until ADR-043 stage 2, the commonest expected conclusion.
15. **L179-180 (R3)** "the row waits until S150 is pushed" -> S150 is pushed and did not touch logout, `handle401` or QUAL-242; the row can be written; no existing row covers it.
16. **L153 (Assumption 1)** "After S150 is pushed" -> done; Part 1 is S151's.
17. **L177 (R1)** "Check again when it is pushed" -> done (this report).
18. **L154 (Assumption 2)** "The demo dataset is loaded with recent months (the launch-demo-system recipe)" -> add: only on a fresh volume (section 6.1).

## Needs a decision

None that is a product, pay, legal or security choice for Part 1. For the Part 2 plan (not S151's first step): the chat session needs a login token to call the rule engine (section 4), which collides with Part 2 points 2 and 6 as written; that is a security-boundary choice to settle when Part 2 is planned.

## Could not be established

- Whether work time or project hours on a public holiday are refused on save: only the absence bound is verified.
- The exact meaning of S150's edit to the SEC-003 row (reformatted in the diff; content not read in full).
- The full-scale draw for dates other than 2026-12-01 (and the pinned file's users section): extend by running the same `generate` command with `--reference-date YYYY-MM-DD` at both commits and comparing manifests.
- Anything needing Docker: the loader against a live API and the real page behaviour were not run; the loader and pages are read from code.

## Brief contradictions

None of substance. Wording corrections: (1) "the committed SQL file" is `docker/postgres/99-demo-seed.sql`, and it is not byte-identical to S149's (S150 regenerated its settings part); (2) `Program.cs:48` is not where the middleware is wired (that is `Program.cs:650`); (3) the draw fingerprint pins the smoke scale, not the full scale the cast lives on, so it cannot alone prove the cast stable; I proved it by running the full-scale generator at both commits.
