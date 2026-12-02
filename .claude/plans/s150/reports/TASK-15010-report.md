*TASK-15010 (`data-model`, Opus 5.5): the agent's final message, saved verbatim by the Orchestrator 2026-12-02. Worktree `.claude/worktrees/agent-ae0d213fbdae4a1d4`, commit `320962f3` on `0d4d7bc5`.*

---

TASK-15010-REPORT

**In plain words.** The three new inputs now have shapes: an institution's flex settings, its customary days, and who is on the flex scheme. A month's frozen proof can hold all three, and a custom or an HR-facts change scheduled for the future can be cancelled by marking it VOIDED instead of deleting it. Nothing reads any of this for pay, and nothing writes it yet. The brief makes TASK-15011 fill the settings and TASK-15013 freeze membership and customs, so every new member is optional and an old proof reads each one as "not set". The demo seed loads unchanged. Commit `320962f3` on my branch. Not pushed, not merged.

**First action.** The worktree HEAD was `5b557e1e`, behind local master. I fast-forwarded to `0d4d7bc5`.

**What changed**
- `src/SharedKernel/StatsTid.SharedKernel/Models/AgreementRuleConfig.cs` (+46):
  - nine new members, a `using System.Text.Json.Serialization`, and the new `OfficeHoursWindow` record.
- `src/SharedKernel/StatsTid.SharedKernel/Models/CustomaryDay.cs` (new, 65 lines):
  - the `CustomaryDay` record and the `CustomaryDayPrecedence` function.
- `src/SharedKernel/StatsTid.SharedKernel/Segmentation/PlanInputs.cs`:
  - the timeline member, the piece members, the customs list and `FrozenCustomaryDay`.
  - The "by value" remark on `FrozenConfigRun` is rewritten.
- `Events/CustomaryDayChanged.cs:22` and `Events/EmployeeHrFactsChanged.cs:18`: the action vocabulary only, no new member.
- `Events/BackdateWorklistRowCreated.cs:51` (R-D7): remark only, now lists `CUSTOMARY_DAY_CHANGE` and `HR_FACTS_CHANGE`.
- **R-5a-61:** `Events/EntitlementBalanceRevalued.cs`, `Replacements` doc. It now states the two shapes. An open year's event lists every row of the group, including unchanged ones. A settled-year or Skema-save event lists only the rows whose days were rewritten. `UsedDelta` is the sum of (new − recorded). I left the settled-year remark at `:59` alone, because it already says this. Remark only.
- `docker/postgres/init.sql`:
  - the `status` column and CHECK on both tables.
  - The two audit CHECKs are widened (R-D6).
  - The two HR-facts unique indexes are now partial.

**Members exactly as built.** All nullable, no initializer, non-positional or optional, and not `[JsonRequired]`. Each carries `[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]`.

- **Omit mechanism.** The attribute is on the member itself, so all three writers drop a null: `EventSerializer`, Payroll `JsonOptions` and `EngineRequestOptions`. Existing bytes do not move.
- **`AgreementRuleConfig`, nine members** (local profile only; the two copy sites are untouched):
  - `string? FlexSettlementPeriod`
  - `string? FlexCapTestPeriod`
  - `decimal? FlexPlusCapHours`
  - `decimal? FlexMinusCapHours`
  - `decimal? FlexDailyCreditCapHours`
  - `string? FlexAboveCapAction`
  - `string? FlexLeavingAction`
  - `IReadOnlyList<OfficeHoursWindow>? OfficeHours`
  - `string? PaidAbsenceCreditBasis`
- **`OfficeHoursWindow(DayOfWeek Day, TimeOnly Start, TimeOnly End)`.**
  - The weekday is a string such as `"Monday"`, set by a property-level `JsonStringEnumConverter<DayOfWeek>`. The writers disagree on enums, so I fixed it on the member.
  - `TimeOnly` is `"HH:mm:ss"`. All three fields are `[JsonRequired]`.
  - TASK-15011 fills one window per weekday whose start and end are both set, ordered Monday to Friday.
- **`FrozenPiece`:**
  - `bool? OnFlexScheme` (null = on).
  - `bool? OnFlexSchemeDayAfter` is the day-after membership. It sits on the settlement (last) piece only and is null elsewhere. Its null means "not set", not "on".
  - It duplicates what the timeline's last row holds. I kept it because the ledger row asks for it.
- **`PlanInputs.MembershipTimeline`**, an `IReadOnlyList<FrozenMembershipRow>?`:
  - Row shape is `FrozenMembershipRow(DateOnly From, bool OnFlexScheme)`, both `[JsonRequired]`. It has no `To`: a row runs to the day before the next row's `From`, and the last runs to the window end.
  - Its remark states the window: it starts on the ledger start's first day when that exists and is before M, otherwise on M's first day; it ends on M's last day plus one.
  - It states that the first row starts exactly on the window's first day (R-D15), and the maximal-run rule with null = on.
  - It states that the timeline is independent of employment, and that null (not set) differs from an empty list.
- **`FrozenConfigRun.CustomaryDays`**, an `IReadOnlyList<FrozenCustomaryDay>?`, as an init member. It lists only the days that hold a custom, ordered by date.
  - Entry: `FrozenCustomaryDay(DateOnly Date, string Kind, string Part, TimeOnly? PartFromTime, decimal? PartHours, string? PaidMode)`.
  - `Date`, `Kind` and `Part` are `[JsonRequired]`. The other three are null-omitted. `PaidMode` is null for a closure day.
- **Precedence signature:** `public static CustomaryDay? CustomaryDayPrecedence.Select(IEnumerable<CustomaryDay> candidates, string agreementCode, DateOnly day)`. It is pure.
  - `CustomaryDay(string? AgreementCode, DateOnly? SingleDate, int? RecurringMonth, int? RecurringDay, string Kind, string Part, TimeOnly? PartFromTime, decimal? PartHours, string? PaidMode, DateOnly ValidFrom, DateOnly? ValidTo, bool IsVoided)`.
  - It skips voided candidates, ones not in force on the day (`ValidFrom <= day < ValidTo`), ones scoped to another agreement, and ones whose date form does not match the day. Among the rest, agreement-scoped beats "all", then a single date beats a recurring one. It returns one or null.
  - On a tie, which the overlap key rules out, the first in input order wins.
  - TASK-15013 maps its rows into `CustomaryDay` and calls it per day.

**The void status as built**
- **Column.** Both tables get `status TEXT NOT NULL DEFAULT 'ACTIVE'` with a named CHECK (`customary_days_status_check`, `employee_hr_facts_status_check`) for `IN ('ACTIVE','VOIDED')`. I chose one status column over a voided-at/by pair. The audit row already carries actor and time.
- **What a voided row looks like.**
  - A voided custom keeps `valid_to` as it was, since `valid_to > valid_from` rules out a zero-length row.
  - A voided HR-facts row keeps `effective_to` as it was and can stay open.
  - On both tables a voided row is `status = 'VOIDED'` and every reader skips it.
- **Index rule on `employee_hr_facts`.**
  - `idx_employee_hr_facts_live` is now `WHERE effective_to IS NULL AND status = 'ACTIVE'`.
  - `idx_employee_hr_facts_history` is now `WHERE status = 'ACTIVE'`.
  - A voided row therefore never blocks the person's open row or a replacement on its own date.
  - I checked it on the throwaway cluster: voiding the open row, inserting a replacement on the same date, and a second active open row (refused).
- **Obligations on TASK-15011, 15012 and 15013.**
  - The overlap guard (`CustomaryDayRepository.FindOverlapAsync`) and the HR-facts open-row and current-row lookups must filter `status = 'ACTIVE'`.
  - TASK-15013's readers must skip voided rows.
  - "Not yet started" is the writers' check against today (read once per handler), not a CHECK.

**Audit tables' action CHECKs.** Edited under R-D6.
- `customary_days_audit.action`: CREATED, WITHDRAWN, REINSTATED, **VOIDED**.
- `employee_hr_facts_audit.action`: CREATED, UPDATED, DELETED, SUPERSEDED, **VOIDED**, **REPLACED**.
- Both widened CHECKs accepted the new actions on the throwaway cluster.

**Catalog-row text** (the mappers copy `Action` as it is; scope, organisation resolution, subject, payload keys and mapper kind are unchanged):
- `CustomaryDayChanged`: Action is CREATED | WITHDRAWN | REINSTATED | VOIDED.
- `EmployeeHrFactsChanged`: Action is CREATED | UPDATED | SUPERSEDED | VOIDED | REPLACED.

**`EventSerializer` check.** There is no new event type, so no type-map entry. I did not edit `EventSerializer.cs`. Its options (camelCase, string enums, ignore null) are unchanged.

**Censuses**
- `git grep "new AgreementRuleConfig" -- src`: 13 lines, as the brief says. All are (b), expected and unchanged. Optional members, so no edits. They are the ten in `CentralAgreementConfigs.cs`, `ConfigResolutionService.cs:287`, `PositionOverrideConfigs.cs:71` and the array allocation at `PeriodCalculationService.cs:1321`. In `tests` there are 4, also (b).
- `new FrozenPiece( | new FrozenConfigRun( | new PlanInputs(` over `src tests`: 14 hits, all (b). The new members are optional and non-positional, so they compile unchanged.
- `customary_days|employee_hr_facts` in `docker`: 21 lines in `init.sql`, 2 in the seed.
  - The two tables, their indexes and audit tables are mine.
  - The seeds are `init.sql:2771` (the 19 users) and the two `99-demo-seed.sql` inserts. All use named columns, so the new column's DEFAULT covers them.
  - There is no second `ALTER` or legacy block.
  - `ON_REQUEST` appears only in the `init.sql` CHECK.
- Seed rows on PostgreSQL 16: after init and seed, 3,370 active HR-facts rows and 18 customs, all `ACTIVE`.

**Measured.** Build 0 errors, **146 warnings** (equal to the baseline). Unit 1973: 1968 passed, 5 failed. DemoSeed 180/180. Regression `Category!=Docker` 186/186. GOLDEN-CHECK printed nothing: no changes under `tests`, the goldens or the seed. PostgreSQL 16: `init.sql` exit 0, then `99-demo-seed.sql` exit 0, on a throwaway cluster on port 55432. I stopped it and deleted it.

**Reds, five in Unit.**
- **Expected:** `G1EventSerializerGoldenTests.Serialize_of_the_fixed_instances_of_every_event_type_equals_their_literals` and `G4PlanInputsGoldenTests.The_fully_populated_plan_inputs_serialize_to_their_literal`. Their re-capture is TASK-15010-T's.
- **Not named in the brief, a finding for TASK-15010-T.** Three reflection pins stop on the new nullable members. I did not edit any test:
  - `Config.PositionOverrideMergeCompletenessTests.ApplyOverride_CarriesEveryConfigMember` throws "No non-default value for FlexPlusCapHours (Nullable`1)". It needs to know that the nine local-only members are not carried by the position-override layer.
  - `Segmentation.FrozenConfigRoundTripTests.FrozenConfig_RoundTripsEveryMember` and `.FrozenInputs_ManifestSize_Recorded` both throw "teach this pin to give it a non-default value" at `FrozenConfigRoundTripTests.cs:182`, which wants the nullable decimal, string and list types taught.

**Brief contradictions.** None material. The two writers behave as the brief describes. The brief's ask to say which writers the omit mechanism covers is answered above.

**Declared deviations.** None.

**Not built / not checked**
- **Unrun.** Docker-gated facts were not run (CI-pending), nor PIN-1 locally. I expect PIN-1 to stay 2/2 byte-identical because nothing reads the new members.
- **Tie-break.** The precedence function has no tie-break beyond input order, since the overlap key rules out a tie.
- **Rule Engine side.** I did not check what the Rule Engine's HTTP reader does with the new members. They are written null-omitted.
- **Out of scope.** No per-period regime history (stage 2).

**Found, not fixed** (remarks made false or stale outside my files, reported under R-D14)
- `init.sql:983` ("Nothing reads this for pay yet.") is left as is, per the brief. It becomes false at TASK-15013's merge, which is the Orchestrator's fix.
- `EmployeeHrFactsResolver.cs:9-10` becomes false when TASK-15013 reads HR facts for pay. The Orchestrator fixes it at TASK-15013's merge.
- The `99-demo-seed.sql:7298` and `:7327` and `SqlEmitter.cs:202` and `:230` comments are TASK-15022's. The `golden-legacy-smoke.sql:157` and `:174` comments are TASK-15045's.
- `CustomaryDayRepository.cs:183` and `EmployeeHrFactsRepository.cs:146`: audit remarks listing "CREATED, WITHDRAWN or REINSTATED" and "CREATED, UPDATED or SUPERSEDED". They go stale at TASK-15011 and TASK-15012's writers, and are Infrastructure's to update.

**Shortcuts taken.** None.
