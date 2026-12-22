reviewed-by-model: claude-fable-5-2
lens-model: claude-fable-5-2

(My system prompt fixes the first line, so the brief's `lens-model` line is second. This is not a gate, so no verdict is given.)

Coverage: I read all of `src/RuleEngine/**` and SharedKernel's `Calendar/`, `Config/`, `Segmentation/` (planner, boundary detector, calculation merger), `Normalization/`, plus the classification and config models. I did not read `PlanInputs.cs`, `ComplianceCheckResultMerger.cs`, or most of `Events/`, `Audit/` and `Security/`. Tests were sampled by name and by targeted grep, not read in full. Every item below was checked against the code; where a premise is not in the repo I say so.

### DOMAIN-1: Tie the evaluation-model marker to a golden set of worked months
- **Priority:** P1 (stage 2 of ADR-043 will change this arithmetic next)
- **Kind:** test gap
- **Severity:** HIGH (the sole guard of a replay guarantee is a string comparison)
- **Invariant or trade-off touched:** Auditability; Domain correctness (replay)
- **Why it matters, in plain words:** Every payroll calculation records a marker naming the arithmetic that produced it, and a replay under different arithmetic must be refused by name. Nothing checks that the arithmetic and the marker move together. Changed arithmetic with an unchanged marker gives a silently different replay.
- **Concrete case:**
  - A developer changes `DayNorm.ForWeekday` rounding, or adds a holiday to `DanishCalendar`, both in SharedKernel and outside the file that holds the marker.
  - `EvaluationModelMarkerTests.cs:44` stays green: it asserts only `"monthly-norm-v1" == EvaluationModel`.
  - A replay of a stored month with a 0.811 fraction now closes flex differently and is not refused.
  - The code records one such change already: the norm row changed "under this same marker" (`MonthlyTimelineCore.cs:258-260`).
- **Where:**
  - `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/MonthlyTimelineCore.cs:208-263`
  - `tests/StatsTid.Tests.Unit/Rules/EvaluationModelMarkerTests.cs:13-44`
  - Contrast: `tests/StatsTid.Tests.Unit/Serialization/Goldens/` pins bytes for serialisation but nothing for arithmetic.
- **The change:**
  - Add a golden file of 15–25 frozen timeline requests with their full expected responses, named after the marker (`monthly-norm-v1.golden`).
  - Cover: part-time 0.811, a holiday month, a customary day, a clipped absence, a daily cap, a plus cap with `PAY_1_1`, an exception month, a leaver exit, a scheme exit and return, and the per-segment absence lane.
  - Make the failure message say: "the arithmetic changed: bump `EvaluationModel` and re-capture".
- **Size:** M
- **Register status:** NEW

### DOMAIN-2: Vacation accrual gives a full month for a part month of employment
- **Priority:** P2
- **Kind:** defect (legal premise to confirm), plus doc drift
- **Severity:** HIGH (feeds the termination payout)
- **Invariant or trade-off touched:** Domain correctness (payroll boundary)
- **Why it matters, in plain words:** A person hired on the last day of a month, or leaving on the first, is credited that whole month's 2.08 vacation days. That figure goes into the leaver settlement. To my knowledge Ferieloven § 5 stk. 2 gives 0.07 days per day for periods under a month; this is not in the repo's dossiers and needs a source check.
- **Concrete case:**
  - Ferieår starts 1 Sep 2025, quota 25. Hired 20 Aug 2026, as-of 31 Aug 2026: `monthsElapsed = 1`, earned = 2.083 days (the per-day rule would give about 0.84).
  - Leaver with last day 1 Mar 2026: as-of is clamped to 1 Mar and March counts in full, 2.083 days for one day employed.
  - The tests pin this: `AccrualMathTests.cs:152` and `:225`.
- **Where:**
  - `src/SharedKernel/StatsTid.SharedKernel/Calendar/AccrualMath.cs:77-102`
  - Doc drift at `AccrualMath.cs:30-33`: "exclusive of an unfinished month", while the `+ 1` on line 91 counts the unfinished as-of month. The same sentence is in `AccrualCalculator.cs`.
  - ADR-030 D8 mentions "monthly granularity" only for fraction changes, not for hire and leave edges.
- **The change:**
  - Confirm § 5 stk. 2 and the state ferieaftale in a research note.
  - Then either pro-rate the first and last month by employed days (capped at the monthly amount), or record an explicit owner ruling that whole-month is the chosen simplification.
  - Fix the doc sentence either way.
  - Changing it moves settlement values, so stored settlements need the usual re-derivation.
- **Size:** M
- **Register status:** NEW

### DOMAIN-3: One OK-version catalogue, and refuse dates outside it
- **Priority:** P2
- **Kind:** risk / design improvement
- **Severity:** MEDIUM (changes behaviour at the next OK transition)
- **Invariant or trade-off touched:** Domain correctness (OK-version transitions)
- **Why it matters, in plain words:** The resolver answers every date. A date before April 2024 gets OK24 and a date after March 2028 gets OK26, with no signal. The list of OK versions also exists in at least five hand-kept places that no test ties together, so the OK28 handover depends on remembering each one.
- **Concrete case:**
  - `ResolveVersion(2028-04-03)` returns "OK26"; `ResolveVersion(2024-03-15)` returns "OK24".
  - A booking for April 2028 is keyed and valued under OK26. When an OK28 row is added, the same date resolves differently, and balances and configs keyed under OK26 for those dates are orphaned.
  - Adding OK28 to the resolver alone leaves four other lists behind. One of them, `ChildSickCallHomeDayByOkVersion`, fails closed, so the call-home day silently disappears for OK28.
- **Where:**
  - `src/SharedKernel/StatsTid.SharedKernel/Calendar/OkVersionResolver.cs:16-20` (table) and `:34-37` (clamp)
  - `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/RuleRegistry.cs:43` (`SupportedVersions`)
  - `src/SharedKernel/StatsTid.SharedKernel/Config/DefaultEntitlementConfigs.cs:13` and `:169-173`
  - `src/SharedKernel/StatsTid.SharedKernel/Config/CentralAgreementConfigs.cs:16`
  - `tests/StatsTid.Tests.Unit/OkVersionResolverTests.cs` has six tests and none for a date outside the table.
- **The change:**
  - Expose the version list from `OkVersionResolver` and derive the other lists from it, or pin them equal in one test.
  - Add a test for both out-of-table sides.
  - Decide by owner ruling whether a date past the last version is refused on pay paths or stays clamped with a visible flag. `CustomaryDayEndpoints.cs:1143-1149` already works around the clamp with a horizon.
- **Size:** M
- **Register status:** NEW (QUAL-147/148 cover the live-column fallback, not the clamp or the scattered lists)

### DOMAIN-4: Rewrite `danish-agreements.md` as current truth with a history appendix
- **Priority:** P2
- **Kind:** doc drift
- **Severity:** MEDIUM (misinforms a reader; it is the Rule Engine Agent's prompt input)
- **Invariant or trade-off touched:** Domain correctness (through agent prompts)
- **Why it matters, in plain words:** This file is handed to the agent that writes rule code. Its tables still show retired rules, each under up to three stacked "superseded" notes. An agent or a product manager has to read the notes in date order to learn what holds today.
- **Concrete case:**
  - Line 3 says the source of truth is `CentralAgreementConfigs`. `CentralAgreementConfigs.cs:6-12` says "They are not what pay uses".
  - Line 98 states "judged week by week, Monday to Sunday" as a rule. The S150 note above it says it is history.
  - Lines 33-46 list `MaxFlexBalance` 150/100/120 and "Supplements all enabled". The engine reads neither.
  - Lines 65-67 give the 1.25/1.50/2.0 supplement table.
- **Where:** `docs/references/danish-agreements.md:3`, `:33-55`, `:57-81`, `:88-113`
- **The change:**
  - Orchestrator rewrite: one "what the engine does today" section per topic (month norm, flex, absence credit, supplements and overtime as "none until stage 2"), each citing its ADR-043 decision.
  - Move the retired tables and the note stack to a dated appendix.
  - Correct the source-of-truth sentence to the published database rows.
- **Size:** M
- **Register status:** NEW (QUAL-010 covers one cell of this file; the S36 "full prose rewrite deferred to S41 TASK-4106" on line 5 never happened)

### DOMAIN-5: Stop recording "OkTransition" as the cause on months with no boundary
- **Priority:** P2
- **Kind:** defect (audit record)
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability
- **Why it matters, in plain words:** Every payroll calculation stores a manifest with a searchable list of why the month was split. An ordinary, unsplit month is stored with the cause "OkTransition". A search for months affected by the OK24 to OK26 change returns every month ever calculated.
- **Concrete case:**
  - Plan June 2026 with no boundary sources. `PeriodPlanner.cs:139` builds one segment with `BoundaryCause.OkTransition` as a sentinel.
  - `PeriodCalculationService.cs:4131-4139` copies segment causes into `BoundaryCauseSummary`, giving `["OkTransition"]` in the GIN-indexed `boundary_cause_summary`.
  - In a split month, segment i carries the cause of the boundary that ends it and the last segment repeats the previous one (`PeriodPlanner.cs:143-154`), so one hire boundary is recorded on both segments.
- **Where:**
  - `src/SharedKernel/StatsTid.SharedKernel/Segmentation/PeriodPlanner.cs:116-155`
  - `src/SharedKernel/StatsTid.SharedKernel/Segmentation/BoundaryCause.cs:13-18`
  - `src/Integrations/StatsTid.Integrations.Payroll/Services/PeriodCalculationService.cs:4131-4139`
- **The change:**
  - Append `None` to the enum (appending is non-breaking, per `BoundaryCause.cs:6-8`) and use it for a boundary-free plan.
  - Build the summary from the detected boundaries, not from segment causes.
  - Decide whether each segment should carry the cause that starts it.
  - The stored-bytes goldens (G2/G4) and existing rows need a reader that still accepts the old sentinel.
- **Size:** M
- **Register status:** NEW

### DOMAIN-6: Format rule messages with the invariant culture
- **Priority:** P3
- **Kind:** defect (determinism)
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness (deterministic and pure)
- **Why it matters, in plain words:** The engine promises the same output for the same input, byte for byte. Its user-facing messages format numbers with the host's language setting, so the same request gives a different message on a Danish host than on a default container.
- **Concrete case:** 13.5 hours on one day, checked by `check-compliance`. Under da-DK the message reads "Daglig arbejdstid 13,5t overstiger maksimum 13,0t"; under invariant culture it reads "13.5t … 13.0t". The test at `RestPeriodRuleTests.cs:434` builds its expected text with the same culture-sensitive `:F1`, so it passes either way and cannot catch this.
- **Where:**
  - `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/RestPeriodRule.cs:348`, `:438-439`, `:605`, `:651`
  - `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/OvertimeGovernanceRule.cs:101`, `:123`
  - `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/EntitlementValidationRule.cs:41`, `:82`, `:96`
- **The change:**
  - Build each message with `string.Create(CultureInfo.InvariantCulture, $"…")`, or deliberately with da-DK since the text is Danish; one choice, fixed in code.
  - Add a test that runs one rule under two `CurrentCulture` values and asserts equal messages.
  - Add an analyzer or grep test that fails on a bare `:F` interpolation under `src/RuleEngine`.
- **Size:** S
- **Register status:** NEW

### DOMAIN-7: Retire the two rule routes nobody calls, and hold the remaining single-period routes to one OK version
- **Priority:** P3
- **Kind:** simplification / risk
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness (OK-version transitions); Architectural integrity
- **Why it matters, in plain words:** Two engine routes have no caller in the product, yet their code and tests are maintained as if they were of record. The single-period routes that remain accept a period crossing 1 April under one config, while the timeline route refuses exactly that.
- **Concrete case:**
  - No file under `src/`, `frontend/src`, `docker/` or `tools/` references `evaluate-flex` or `rules/available`, outside the engine itself.
  - `POST /api/rules/evaluate`, rule `NORM_CHECK_37H`, period 2026-03-16 to 2026-04-15, with an OK24 profile and config, is accepted and April is evaluated on OK24. `ProfileConfig` compares "only the profile, never dates" (`RuleRegistry.cs:596-611`), and `LegacyTimeline` builds one piece without the `SingleOkVersion` check (`:347-367`).
  - The record doc at `MonthlyTimelineCore.cs:29-30` says the engine refuses such a piece. That holds only for the timeline route.
  - Payroll's per-segment calls are single-version by construction. The Orchestrator's `TaskDispatcher` call is not (QUAL-145 and QUAL-262 track it as not of record).
- **Where:**
  - `src/RuleEngine/StatsTid.RuleEngine.Api/Program.cs:80-109`, `:162-166`
  - `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/RuleRegistry.cs:43`, `:192-201`, `:347-367`, `:411-464`, `:596-611`
- **The change:**
  - Delete `evaluate-flex`, `available/{okVersion}`, `GetAvailableRules`, `SupportedVersions`, `EvaluateFlexBalance` and `EvaluateFlexBalanceWithPayout`. Move any test that still needs single-period flex onto the timeline entry point.
  - Add the `SingleOkVersion` refusal to `ProfileConfig`'s callers, with the same fixed sentence.
- **Size:** S–M
- **Register status:** NEW (touches QUAL-262 and QUAL-145, which cover the compiled config and normalisation on the same legacy caller)

### DOMAIN-8: Refuse negative or absurd hours at the engine's edge
- **Priority:** P3
- **Kind:** risk
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness
- **Why it matters, in plain words:** The timeline route checks the shape of pieces and configs in detail but not the hours themselves. A negative absence is read as a whole day, and a negative time entry lowers the worked total. The engine should refuse such a request rather than interpret it.
- **Concrete case:** An absence row `SICK_DAY` with `Hours = -2` on a working day. `EffectiveHours` (`AbsenceRule.cs:334-340`) returns the 7.40-hour default because the hours are not above 0, so flex is credited a full day and `ABSENCE_CALC` emits a 7.40-hour line. `DayAllocation` documents "Hours are expected non-negative, as every caller supplies them", and nothing enforces it.
- **Where:**
  - `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/AbsenceRule.cs:334-340`
  - `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/MonthlyTimelineCore.cs:493-507`
  - `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/RuleRegistry.cs:386-402`
- **The change:** In `Timeline.Create` and `EvaluateAbsenceRule`, refuse with one fixed sentence any entry or absence with negative hours, and any day whose entries sum above 24. Keep 0-hour absences meaning "one day" as today.
- **Size:** S
- **Register status:** NEW

### DOMAIN-9: Make the entitlement check refuse when its accrual cap is missing
- **Priority:** P3
- **Kind:** risk / simplification
- **Severity:** MEDIUM (a product-code fallback to permit, with a backstop behind it)
- **Invariant or trade-off touched:** Domain correctness
- **Why it matters, in plain words:** For vacation that is earned month by month, the engine should check a booking against what is earned. If the caller forgets to send that figure, the rule quietly checks against the full annual quota instead. The in-lock check in the Backend catches it today, so this is a weak first gate, not a live over-booking.
- **Concrete case:**
  - Request with `accrualModel = "MONTHLY_ACCRUAL"`, `bookableLimit = null`, `annualQuota = 5`, `used = 0`, `requestedDays = 5` in January for SPECIAL_HOLIDAY: allowed, although about 0.42 days are earned.
  - On lines 64-68, `useBookableLimit && BookableLimit.HasValue` reduces to `BookableLimit.HasValue`, so the `AccrualModel` test has no effect.
  - `requestedDays = -3` always returns allowed.
  - The Backend sends `ferieaarStart`, `employmentStart` and `asOfDate` "so the rule applies the per-type cap" (`SkemaEndpoints.cs:2130-2148`). `EntitlementValidationRule.Evaluate` reads none of them.
- **Where:**
  - `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/EntitlementValidationRule.cs:57-72`
  - `src/RuleEngine/StatsTid.RuleEngine.Api/Contracts/ValidateEntitlementRequest.cs:25-42`
- **The change:**
  - Reject (fail closed) when the model is `MONTHLY_ACCRUAL` and no limit is sent.
  - Reject negative requested days.
  - Drop the request members the rule never reads, or say on the contract that they are informational.
- **Size:** S
- **Register status:** NEW

### DOMAIN-10: Label or remove agreement settings that no rule reads
- **Priority:** P3
- **Kind:** design improvement
- **Severity:** MEDIUM (misleads a future change and an administrator)
- **Invariant or trade-off touched:** Domain correctness; Usability
- **Why it matters, in plain words:** The agreement configuration still carries the old supplement table and several switches. They are editable in the admin editor, stored, resolved and frozen with every payroll month, and no rule reads them. An administrator who changes the night rate would expect pay to change.
- **Concrete case:** Publish HK with `NightRate = 1.75`. The value round-trips through the entity, repository and resolution, and reaches the engine in every request. `SUPPLEMENT_CALC` returns no lines (`SupplementRule.cs`), so nothing changes. The same holds for the four supplement switches, the evening and night windows, `HasOvertime`, `HasMerarbejde`, `DefaultCompensationModel` and `EmployeeCompensationChoice`.
- **Where:**
  - `src/SharedKernel/StatsTid.SharedKernel/Models/AgreementRuleConfig.cs:10-30`, `:56-61`
  - `src/SharedKernel/StatsTid.SharedKernel/Config/CentralAgreementConfigs.cs`
- **The change:**
  - Add a unit test holding the allowlist of members the engine reads, so a new unread member is a deliberate choice.
  - Mark the unread ones in the editor as "not used in pay until stage 2".
  - Remove the ones stage 2 will not bring back (the 1.50 and 2.0 rates the sources contradict).
- **Size:** M
- **Register status:** NEW as a family (QUAL-123 and QUAL-221 each cover one member; QUAL-227 covers the supplement table's correctness, not its unread plumbing)

### DOMAIN-11: Tell the caller which hours and absences the timeline did not evaluate
- **Priority:** P3
- **Kind:** design improvement `(unproven)` as a defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability; Domain correctness
- **Why it matters, in plain words:** Hours or absences on a day no piece covers, or after a leaver's cutoff, are left out of every figure without a trace in the answer. The compliance route refuses a request with work on an uncovered day; the pay route stays silent. Absences cut to fit a day are already named in `ClippedAbsences`; dropped rows should be visible in the same way.
- **Concrete case:** Pieces cover 1–14 June and 16–30 June, with an 8-hour entry on 15 June. Flex, the norm row and `ClippedAbsences` all omit it, and the response is a success. Payroll builds pieces from employed segments, so today this arises only on not-employed days. Evidence that would make it a defect: a stored entry on a not-employed day reaching payroll. QUAL-199 is one such case.
- **Where:**
  - `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/MonthlyTimelineCore.cs:317-320`, `:355-356`, `:514-515`, `:541-555`
  - Contrast: `src/RuleEngine/StatsTid.RuleEngine.Api/Rules/RuleRegistry.cs:660-666`
- **The change:** Return an `UnevaluatedRows` list (date and kind only) in the timeline response. Let payroll decide whether to refuse or to raise it to HR. No arithmetic changes, so the marker stays.
- **Size:** S–M
- **Register status:** NEW (related to QUAL-199)

### DOMAIN-12: QUAL-179 is scoped to one model; the same clock default sits on every event and on the engine's hours input
- **Priority:** P3
- **Kind:** risk
- **Severity:** MEDIUM for the event base (the row is rated L)
- **Invariant or trade-off touched:** Auditability; Domain correctness (determinism)
- **Why it matters, in plain words:** The register row names one model whose timestamp defaults to "now". The same default is on the base class of every domain event and on the hours row the engine receives. An event or request that omits the field gets the current time and a fresh id, with no error.
- **Concrete case:**
  - Deserialise a stored event whose JSON lacks `occurredAt` or `eventId`: `System.Text.Json` keeps the initialiser, so the event reads as occurring now with a new id, and differs on every read.
  - The same holds for `TimeEntry.RegisteredAt` in every engine request. The engine does not read it, but `MidnightCrossingNormalizer.cs:225` copies it.
  - `PeriodPlanner.Plan` is documented "Pure" (`PeriodPlanner.cs:20-25`) and calls `Guid.NewGuid()` at `:211`.
- **Where:**
  - `src/SharedKernel/StatsTid.SharedKernel/Events/DomainEventBase.cs:5-6`
  - `src/SharedKernel/StatsTid.SharedKernel/Models/TimeEntry.cs:14`
  - About 20 further `= DateTime.UtcNow` initialisers under `SharedKernel/Models/`
- **The change:**
  - Widen QUAL-179 to the family and rate the event base Medium.
  - Make `EventId` and `OccurredAt` `required` on read paths (or reject their absence in the event serialiser).
  - Pass the manifest id into `Plan`, or correct its purity sentence.
- **Size:** M (the cost is the number of construction sites, as the row already notes)
- **Register status:** KNOWN QUAL-179: the row is under-scoped (one model named, family not counted) and under-rated for `DomainEventBase`

Known and left alone, since their rows are accurate: QUAL-123 (48-hour ceiling), QUAL-256 (weekly rest), QUAL-232/202 (typed entries, refused by payroll), QUAL-BF-018/019/020 (stage-1 shortcuts), QUAL-296, QUAL-188, F15 (`IsHoliday` cost).

slice-summary: 12 suggestions (P1 1, P2 4, P3 7); the one thing to do first: Tie the evaluation-model marker to a golden set of worked months
