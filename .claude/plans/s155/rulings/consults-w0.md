verdict-preview: both consults are settled, with one owner question (leader visibility of the new yearly figures).

## 1. Rulings

### R1. Consult 1 (K5): the login default

**Paste into the plan:**

> **Consult 1, ruled (adjudicator, 2026-12-24).** The default is one requirement and one handler in `StatsTid.Auth`, set as the fallback policy in `AddStatsTidPolicies`. It is met when the caller is logged in, when the request has no endpoint, or when the endpoint is the framework's own 405 or 415 stand-in. A stand-in is recognised only when all four hold: it is not a `RouteEndpoint`; its display name is exactly `405 HTTP Method Not Supported` or `415 HTTP Unsupported Media Type`; its metadata is empty; its delegate's method is declared in the assembly that holds `RouteEndpoint`. If the resource handed to the handler is not an `HttpContext`, nothing is exempt. The 406 stand-in is not exempt. No `RequireAuthorization()` on route groups. Known limit, recorded under SEC-081: middleware that answers by itself, without an endpoint, is outside any policy. Tests: a small-host matrix (`LoginDefaultHostTests`), and D-4 gains an invalid and an expired token.

**Why.** The recommendation's three conditions are sound, but a display name alone can be copied. The fourth condition makes "the code that would run is the framework's own" literally true, for one line. If a framework version changes any of the four, a 405 becomes a 401 and D-4 turns red, which is the safe direction.

**Checked by reading and by reflection on the installed 10.0.15:**
- Both stand-ins are plain `Endpoint` (not `RouteEndpoint`), with metadata count 0, the exact names, and delegates declared in `Microsoft.AspNetCore.Routing`.
- A third stand-in exists, `406 HTTP Unsupported Encoding` (static assets). No service uses it, so it stays unexempt.
- The request object reaches the policy: the framework passes `HttpContext` unless the switch `SuppressUseHttpContextAsAuthorizationResource` is set, and nothing under `src` sets it.
- All five services share `UseAuthentication` then `UseAuthorization`, and none calls `UseRouting`, so the route is found first (for example `src/RuleEngine/StatsTid.RuleEngine.Api/Program.cs:25-26`).
- An invalid or expired token on an unknown address stays 404: `JwtValidationSetup.cs:65-90` has no events, so a bad token only leaves the caller anonymous, and "no endpoint" then meets the requirement.

**The cases you asked about:**

| Case | Outcome |
|---|---|
| Dynamically added endpoint | Anything the router selects from a data source is a `RouteEndpoint`, so it needs login |
| Health check via `MapHealthChecks` | A `RouteEndpoint`: 401 unless marked open. Today's five are `MapGet("/health")` and get `.AllowAnonymous()` |
| Endpoint set by middleware before authorization | Fails condition four (and usually one to three): 401 |
| Endpoint set, or request answered, by middleware after authorization or with no endpoint | Not reachable by any policy. None exists today (`Backend Program.cs:657-668`); this is the SEC-081 residual |
| Invalid or expired token, unknown address | 404 as today |

**Placement.** Requirement and handler is the right place: one registration covers all five hosts. A policy provider has no request, a middleware would be five edits that can be missed, and `DenialLoggingAuthorizationResultHandler.cs:48` is documented to decide nothing. The denial trace works unchanged: an unmarked route logs `(unnamed-authorize)` and lands in the audited bucket (`PolicyDenialClassifier.cs:85-86, 114`).

**Parameterless `RequireAuthorization` on groups: rejected.** There are no route groups; all routes are mapped on `app`. It would mean a root group in five hosts and would guard only what is mapped through it. Its one advantage is that it needs no stand-in recognition.

**Considered and rejected: no exemption for the stand-ins.** Every anonymous wrong-method POST would then write a denial audit row, which step4-c1 ruling 1 set out to avoid.

**What only a run shows, and the test.** `LoginDefaultHostTests` builds a minimal host with the same two registration calls. Each call is made anonymous, with a garbage token, and with an expired token:
- Unknown address: 404.
- Wrong method on a known route: 405. Wrong content type: 415.
- Unmarked GET and POST: 401, and a flag proves the handler never ran.
- A route from a data source added after start: 401.
- A middleware before authorization that sets `new Endpoint(d, EndpointMetadataCollection.Empty, "405 HTTP Method Not Supported")`: 401, and `d` did not run.
- `MapHealthChecks` unmarked: 401; marked open: 200.
- One inline probe middleware asserts the four stand-in properties on a real 405 and 415.

**Open.**
- CI's Docker image may be on another patch level than 10.0.15; D-4 decides.
- Whether a wrong content type is answered by the stand-in or by the real route is read from D-4's literal values per service.
- D-4 should compare log lines at Information and above; the framework adds a Debug line for a met policy.

**Edits.**
- `PLAN-s155.md` § K5 line 110 and § Consult 1: replace the recommendation with the block above.
- § "Tests that need care", D-4: add the two token calls.
- Task ledger 15501-T: add `LoginDefaultHostTests`.
- At the merge of 15501: the SEC-081 row gains the residual sentence.

### R2. Consult 2 (K6): the yearly difference

**Paste into the plan:**

> **Consult 2, ruled (adjudicator, 2026-12-24).** The yearly difference is computed in the Backend, day by day, as Skema does, also for a paid month; not through the engine. The one-day arithmetic is not copied into the Backend. The daily cap on counted work and `counted + credits − (norm − reduction)` become one pure function in `SharedKernel/Calendar` (Rule Engine agent), which `FlexBalanceRule.Settle` calls too. `B/Services/DayDifference.cs` holds only which days count, the reads and the sums. Worked is clock hours, rounded per day with `AllocationBalance.Round`, and handed uncapped to `QuotaUseDeriver.AllocateDay`; never the month read's larger-of-two figure or its `creditedHours`. The reader also reads the year's project-hour rows, because a day with project hours and no clock time counts. A record gap is not swallowed: `ComputeRangeAsync` runs first and fails the request as today. A-2's fixture has project hours equal to clock hours on every worked day and no zero-hour absence row.

**Why the Backend copy is refused.** A Backend-local copy of the cap and the sum would be the first server-side flex arithmetic outside the engine, held to it by one test. ADR-002's amendment (S145, R11) already names the sanctioned way: rule arithmetic needed in several contexts lives in `SharedKernel/Calendar`, is owned by the Rule Engine agent, and is called by all. Payroll and the month read already share `DayAllocation`, `MonthNorm`, `PlannedHours` and `AbsenceClassification` this way. Only the cap and the sum are not shared (`FlexBalanceRule.cs:134-148`). The cost is a three-line, behaviour-preserving extraction in payroll's path, guarded by the existing flex tests. Which days are shown is a display choice (Question 1), not an agreement rule, so it stays in the Backend.

**The three recommendations.**
1. **Not through the engine: upheld.** `EvaluateFlexRequest.cs:7-23` takes one profile and one configuration, and `MonthlyTimelineCore.cs:363-405` charges the norm on every evaluated day.
2. **A paid month computed like the others: upheld, not an owner question.** Skema already does this, and Question 1 = A is "the two screens agree". Payroll's recorded movement stays on the flex card (`BalanceEndpoints.cs:240-243`).
3. **The shape: amended as above.**

**The building blocks hold, with two gaps.**
- The time-entry read is missing from the table (see case 2c).
- `GetOverlappingAsync` is per person (`EmployeeHrFactsRepository.cs:63`). That is fine for this page; A5 will need a set-based sibling.

**The trap is real.** `ConsumptionCalculator.cs:196` and `DailyNormCalculator.cs:165` each resolve the record once per working day. `DatedRecordTimeline.ReadAsync` (`DailyNormCalculator.cs:746`) is three statements in all.

**One day by hand** (full time, planned 7.40, norm 7.40, on the scheme, no cap unless stated):

| Day | `computeDayDiff` | Proposed | Differ? |
|---|---|---|---|
| Clock 8.00, project 6.00 | room 0; +0.60 | +0.60 | No |
| Clock 4.00, project 6.00, vacation 1.40 | room 3.40; −2.00 | −2.00 | No |
| Clock 4.00, project 6.00, care day | whole-day takes 3.40; 0.00 | 0.00 with clock hours; −2.00 with the month read's figure (`SkemaEndpoints.cs:647-650`) | Only if the wrong worked figure is used |
| Clock 0, project 6.00 | counts through `cells.allocated` (`useSkema.ts:1517`); −7.40 | day skipped as the plan's table stands | Yes, until the project-hour read is added |
| Part custom 3.70, clock 3.00, vacation 0.70 | custom 3.70, room 0.70; 0.00 | 0.00 | No |
| Cap 9.00, clock 10.50 | counted 9.00; +1.60 | +1.60 (allocation gets 10.50) | No |
| Norm unknown, with work | null | left out | No |
| Weekend, clock 3.00 | +3.00 | +3.00 | No |
| Closure day, nothing registered | −7.40 | −7.40, taking `IsClosureDay` as served (`SkemaEndpoints.cs:764`) | No |
| Off the scheme, clock 8.00 | +0.60 shown, left out of the total (`useSkema.ts:1621-1625`) | left out | No |

**"To confirm", answered.**
- `AllocateDay` is pure and takes `worked` as a parameter (`QuotaUseDeriver.cs:225`), so clock hours give the page's figure.
- The engine reads project hours (`ProjectionHoursReader.cs` reads time entries, not clock times). It agrees with Skema only because the send gate forces the two equal per day (`AllocationBalance.cs`). Hence the fixture rule for A-2.

**Open.**
- (unproven) The engine counts a zero-hour absence row as a full day (`AbsenceRule.cs:334-340`); Skema and the allocation count it as nothing. Trace order: find whether any writer can store an absence at 0 hours. If one can, it is a defect of its own, fixed this sprint.
- The page's rows do not add up in general (cap, off-scheme days, uncounted days, per-day rounding). The page must not say they do.

**Edits.**
- `PLAN-s155.md` § Consult 2: replace with the block.
- § K6: add "worked is rounded per day".
- Building-block table: add "Project hours | `TimeEntryProjectionRepository.GetByEmployeeAndDateRangeAsync`, one read".
- Task ledger: a new small task for `rule-engine`, merged before 15507, with files `SharedKernel/Calendar/<new>.cs` and `FlexBalanceRule.cs`; GUARD: the existing flex tests unchanged.
- § "Tests that need care", A-2: add the two fixture rules.
- At the merge: one line in ADR-002's amendment list and in `docs/ARCHITECTURE.md:62`.
- Write both blocks to `rulings/consults-w0.md`.

## 2. Question for the owner

**Does a leader see the new yearly figures for a month the employee has not sent?** The year overview has no month gate. A leader already sees worked hours of unsent months there (SEC-006; you postponed that case in S152). 15507 adds the absence counted and a difference that includes it.

- **A (lean): for a leader, `diff` and `creditedAbsenceHours` are blank on unsent months.** Worked hours stay as postponed. The reader holds each month's status anyway (it needs it for the accepted blank days), so the cost is near zero. It only tightens.
- **B: show them.** Nothing to build; the SEC-006 row's text grows by the two fields.

Unanswered: A is built.

## 3. Findings declined

- **Moving `normHours` off `ComputeRangeAsync` onto the timeline.** It would remove about 250 record reads per year shown, but K6 fixes `normHours` as unchanged, and the cost is there today.
- **A source scan forbidding answering middleware in the five `Program.cs`.** The residual is recorded under SEC-081 instead; D-4's unknown-address 404 covers the common slip.
- **The month read's `creditedHours` using the larger of project and clock hours while the day's difference uses clock hours.** It was deliberate in S150 (`SkemaEndpoints.cs:630-634`) and is not changed here.

verdict: RULED-WITH-QUESTIONS
adjudicated: `C:/Users/b200895/source/repos/StatsTid/.claude/plans/PLAN-s155.md` § "Consults before code" at aa088ea5 (code as at c50530d1)
