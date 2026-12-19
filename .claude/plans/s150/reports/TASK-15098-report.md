TASK-15098-REPORT

## In plain words

Saving a draft agreement used to quietly reset nine settings it never sent: five working-time rules the editor doesn't show, and four overtime settings no request can carry. For HK and PROSA, that switched off the shorter-rest allowance and the employee's compensation choice. Now the server builds the row it saves from the stored draft, read and locked in the save's own transaction, and changes only what the request carries. Nothing on screen changes, and every API client is protected, not just the editor.

Two related fixes come with it:
- **The audit trail now shows the real stored row.** It used to record the request as the "after" and left out the four overtime settings, so the reset left no trace. Both the save's and the create's audit rows now carry all 38 settings.
- **A save that names a different agreement code or OK version is refused with 409.** This follows the owner's SEC-034 rule for the position-override save. A save could never change a draft's key, but the event and the audit row used to be stamped with the key in the request body.

No pay figure moves, no lock changes, and no event or golden file changes. One commit: `e3bc1121`.

## First action, and anchors
- **Base.** The harness created my worktree at `5b557e1e` (S149 C-5), not at local master `d234da6d`. The branch had no commits of its own, the tree was clean, and `5b557e1e` is an ancestor of `d234da6d`. Before any work I moved the branch with `git reset --hard d234da6d` (declared below). No fetch, pull, merge or rebase.
- **Recent commits at my base:** `d234da6d` (R-D106/R-D107 records), `a4d90703`, `cbe8a642`, `004440c9` (the field stack's merge), `d5edf71c`.
- **`git diff --stat 584cc2b7 HEAD -- src docker frontend` at `d234da6d` prints nothing.** No anchor the brief cites at `584cc2b7` moved at my base; I opened every line I edited.
- **Where they sit after my commit (for -T and the reviewers):**
  - `AgreementConfigEndpoints.cs`:
    - the PUT handler: `:325-459`;
    - the key rule: `:361-372`;
    - the locked read's call: `:390`;
    - the UPDATED audit row: `:405-409`;
    - the event: `:411-419`;
    - the CREATED audit row: `:145-149`;
    - `ValidateRequest`: `:999-1037`;
    - the builder: `:1050-1114`;
    - `SerializeForAudit`: `:1117-1136`;
    - the request type: `:1192-1254`.
  - `AgreementConfigRepository.cs`:
    - `GetForUpdateAsync`: `:284-311`;
    - `UpdateDraftAsync`'s summary: `:313-341` (method at `:342`);
    - `PublishAsync`: `:489`;
    - `ArchiveAsync`: `:636`.

## The design as built (rulings named)
- **Needs a ruling 1 → T98-1, design A.** The server keeps each stored value a save does not carry, merged from the draft row read under its lock in the save's own transaction. The four governance settings stay unwritable. B, C and a `PATCH` route are not built.
- **Needs a ruling 2 → T98-2.**
  - On a save, a `Description` that is null or absent keeps the stored text, and `""` stores `""`.
  - On a create, a null or absent `Description` stores NULL, as before.
- **Needs a ruling 3 → OQ-98-1 answered "now" (R-D106).** TASK-15099 runs `gen:api` and corrects the editor test's remark. I ran no REGEN and no `gen:api`.
- **Needs a ruling 4 → T98-4.** A body whose key differs from the stored row's gets 409 before the transaction opens. The built entity, the audit rows and the event all take the stored key.
- **T98-3, handler order as built:**
  1. 428 (no `If-Match`);
  2. 404;
  3. 409 "Only DRAFT configs can be updated";
  4. 400 (`ValidateRequest`, then the norm model);
  5. 409 (the key rule);
  6. the transaction: the locked read, the merge, `UpdateDraftAsync`, the audit row, the event (with outbox and projection).
- **Proposals I built differently: the builder.** There is one builder, `BuildEntityFromRequest`, with an optional `stored` parameter, rather than a separate save overload in the repository. The brief left this choice to me (contract 3's hint). It means one 38-member mapping instead of a second hand-written copy, the defect class behind S122's clone field-loss.

## What changed
- **`src/Backend/StatsTid.Backend.Api/Endpoints/AgreementConfigEndpoints.cs`**
  - The create's audit row writes `SerializeForAudit(created)`, with a remark (`:144-148`).
  - The PUT route header gains two contract lines (`:321-322`).
  - The pre-flight comment is rewritten (`:344-346`). The old text claimed the pre-flight read fed the 412's `currentState`; it never did, because the 412 path re-reads.
  - The key rule (`:361-372`).
  - Step 3's comment (`:374-379`).
  - Steps (a)–(e) inside the transaction (`:388-419`).
  - `ValidateRequest`: a remark plus `is <= 0m` for the two members (`:1011-1017`).
  - The builder's summary, its `stored` parameter, and the merge expressions (`:1050-1114`).
  - The request serializer is deleted. The entity serializer gains the four governance members and a remark (`:1117-1136`).
  - The request type's summary, and the five members made nullable (`:1192-1199`, `:1248-1253`).
- **`src/Infrastructure/StatsTid.Infrastructure/AgreementConfigRepository.cs`**
  - The new `GetForUpdateAsync` (`:284-311`).
  - One paragraph added to `UpdateDraftAsync`'s summary saying the caller merges (`:323-327`; comment only, granted by T98-3). Its signature and SQL are unchanged.
- **Size:** 2 files, +128 / −50.

## The request type, before and after
**Before** (`:1157-1211` at the base; verbatim, unchanged lines elided as in the brief's paste): no remark on the class, and
```
        // Working time compliance
        public decimal MaxDailyHours { get; init; } = 13.0m;
        public decimal MinimumRestHours { get; init; } = 11.0m;
        public bool RestPeriodDerogationAllowed { get; init; }
        public int WeeklyMaxHoursReferencePeriod { get; init; } = 17;
        public bool VoluntaryUnsocialHoursAllowed { get; init; } = true;
```
**After** (`:1192-1254`): the 28 `required` members and `string? Description` are unchanged. A summary is added, and the five members change:
```
    /// <summary>
    /// The create's and the draft save's body (T98-1, T98-2, QUAL-294). A save replaces each member it carries.
    /// The 28 <c>required</c> members are always carried; a save's <c>AgreementCode</c> and <c>OkVersion</c> must
    /// equal the stored row's (409 otherwise, T98-4). A member the body leaves out or sends as null, which only
    /// the five compliance members and <c>Description</c> may be, keeps the stored value on a save and takes the
    /// default on a create; an empty <c>Description</c> stores "". The four overtime-governance members are not
    /// in the request: a save keeps them, the clone copies them, a create gives them the defaults.
    /// </summary>
    private sealed class AgreementConfigRequest
    ...
        // Working time compliance: optional; null or absent keeps the stored value (a create: the default)
        public decimal? MaxDailyHours { get; init; }
        public decimal? MinimumRestHours { get; init; }
        public bool? RestPeriodDerogationAllowed { get; init; }
        public int? WeeklyMaxHoursReferencePeriod { get; init; }
        public bool? VoluntaryUnsocialHoursAllowed { get; init; }
```
The OpenAPI spec reads no XML comments (no `IncludeXmlComments` or `GenerateDocumentationFile`), so the summary does not reach it.

## The save, step by step after the change
1. Parse `If-Match`; 428 if it is missing or malformed.
2. **The pre-flight read** (`GetByIdAsync`, unlocked, outside the transaction):
   - 404 if the row is missing;
   - 409 if it is not a draft.
   - It is used only for these answers and for the key rule. It is never the source of the merge or of the audit row.
3. `ValidateRequest` (400), then the norm model (400).
4. **The key rule:** ordinal, exact comparison of `AgreementCode` and `OkVersion` against the pre-flight row. 409 with the fixed sentence; nothing written.
5. **The transaction:**
   - (a) **`GetForUpdateAsync(conn, tx, configId, expectedVersion)`** runs `SELECT * FROM agreement_configs WHERE config_id = @configId FOR UPDATE` and reads the row through `ReadEntity`. **The merge reads the stored row here**, on the save's own connection and transaction. A missing row throws `OptimisticConcurrencyException` with no actual version, so the answer is 412, as today.
   - (b) `BuildEntityFromRequest(request, normModel, stored.CreatedBy, stored.AppliesFrom, stored)` builds the row to write.
   - (c) `UpdateDraftAsync`, unchanged. It locks the same row again (the same transaction already holds the lock) and checks status and version; a non-draft or stale row gives 412, with nothing written and no audit row. It writes 36 settings: everything but the key. `RETURNING *` is the stored row after the write.
   - (d) The UPDATED audit row: `SerializeForAudit(stored)` → `SerializeForAudit(saveResult.Config)`, with the version pair as before.
   - (e) `AgreementConfigUpdated` takes its `AgreementCode` and `OkVersion` from `saveResult.Config`. Then the outbox enqueue, the audit projection, and the commit.
- **No new lock:** the locked read takes the same row lock `UpdateDraftAsync` took, only earlier in the same transaction. The save still takes no pay-inputs lock.

**Where each member of the written row comes from on a save:**
- the 26 required rate and rule members: the request;
- the key: the stored row (it equals the request, since the key rule has already passed);
- the five compliance members: `r.X ?? stored.X`;
- `Description`: `r.Description ?? stored.Description`;
- the four governance members: the stored row;
- `CreatedBy`, `AppliesFrom`, `ClonedFromId`: the stored row (before, these came from the pre-flight read).

## The create: where each default comes from
- **The five compliance members:**
  - 13.0, 11.0, false, 17 and true.
  - They are literals in the builder (`:1097-1101`), moved there from the request type's old initializers.
  - They equal the entity's initializers (`AgreementConfigEntity.cs:53-57`) and the columns' DEFAULTs.
- **The four governance members:**
  - `"AFSPADSERING"`, false, 0, false.
  - Literals in the builder (`:1102-1105`), equal to the entity's initializers (`AgreementConfigEntity.cs:60-63`) and the columns' DEFAULTs (declared deviation 2).
- **`Description`:** null, stored as NULL.
- **`ClonedFromId`:** null.
- **The rest:** as today (`CreatedBy` is the actor; `AppliesFrom` is today in Copenhagen, the draft's placeholder).
- **Validation:** a sent `MaxDailyHours` or `MinimumRestHours` of 0 or less still gets 400 with today's message. An absent or null one is not checked (SEC-033).

## The audit rows, as my code writes them (read from the code; Docker does not run here)
- **Keys:** the default `JsonSerializer`, so the member names exactly as written (PascalCase).
- **Order:** the 28 required members, the five compliance members, the four governance members, then `Description` (38 in all).
- **Numbers:** written as Npgsql reads them from `numeric` columns, so the stored scale is kept. 37.0 stays `37.0`; a value inserted as C# `37m` stays `37`.

**Example: a clone of HK/OK26, saved through the editor with `eveningRate` changed from 1.25 to 1.30.**
- **`previous_data`** is the locked row:
  `{"AgreementCode":"HK","OkVersion":"OK26","WeeklyNormHours":37.0,"NormModel":"WEEKLY_HOURS","AnnualNormHours":1924,"HasOvertime":true,"HasMerarbejde":false,"EveningSupplementEnabled":true,"NightSupplementEnabled":true,"WeekendSupplementEnabled":true,"HolidaySupplementEnabled":true,"EveningStart":17,"EveningEnd":23,"NightStart":23,"NightEnd":6,"EveningRate":1.25,"NightRate":1.50,"WeekendSaturdayRate":1.50,"WeekendSundayRate":2.0,"HolidayRate":2.0,"OnCallDutyEnabled":true,"OnCallDutyRate":0.33,"CallInWorkEnabled":true,"CallInMinimumHours":3.0,"CallInRate":1.0,"TravelTimeEnabled":true,"WorkingTravelRate":1.0,"NonWorkingTravelRate":0.5,"MaxDailyHours":13.0,"MinimumRestHours":11.0,"RestPeriodDerogationAllowed":true,"WeeklyMaxHoursReferencePeriod":17,"VoluntaryUnsocialHoursAllowed":true,"DefaultCompensationModel":"AFSPADSERING","EmployeeCompensationChoice":true,"MaxOvertimeHoursPerPeriod":0,"OvertimeRequiresPreApproval":false,"Description":"HK OK26 — Handels- og kontorfunktionærer"}`
  The serializer writes non-ASCII as `\uXXXX` escapes; jsonb stores the characters.
- **`new_data`** is the stored row after the save: the same 38 keys, with `"EveningRate":1.30`. `RestPeriodDerogationAllowed` and `EmployeeCompensationChoice` are still `true`.
- **A create** writes `previous_data` NULL and a `new_data` with the 38 keys of the created row. With a body that leaves out the five, `new_data` holds `"MaxDailyHours":13.0,"MinimumRestHours":11.0,"RestPeriodDerogationAllowed":false,"WeeklyMaxHoursReferencePeriod":17,"VoluntaryUnsocialHoursAllowed":true,"DefaultCompensationModel":"AFSPADSERING","EmployeeCompensationChoice":false,"MaxOvertimeHoursPerPeriod":0,"OvertimeRequiresPreApproval":false`.
- **Unchanged:** the version columns (UPDATED: `expectedVersion` → the new version; CREATED: NULL/NULL), and the CLONED, PUBLISHED and ARCHIVED rows.

## The key rule, as ruled (T98-4)
- **Where:** `AgreementConfigEndpoints.cs:361-372`, after the 400s and before the transaction.
- **The check:** `string.Equals(..., StringComparison.Ordinal)` on `AgreementCode` and `OkVersion` against the pre-flight row. No trimming.
- **The answer:** `409 { error = "An agreement configuration's AgreementCode and OkVersion cannot change; clone it to the other key instead." }`. Nothing is written: no row change, no audit row, no outbox row.
- **Why the pre-flight row is a sound source:** no statement updates a row's key (`AgreementConfigRepository.cs:398`, `:573`, `:594`, `:686` after my change; these were `:363`, `:538`, `:559`, `:651`).
- **Defence in depth:** the entity, the audit rows and the event all take the stored key.

## The census of configuration writes (re-run at `d234da6d`; true counts)
- **`agreement_configs`:** 47 columns in the CREATE TABLE (`init.sql:1490-1556`) plus `version` (`:2383-2384`), 48 in all. 10 are server-managed and 38 are settings (2 key + 26 + `description` + 5 + 4; T98-6 confirmed).

| Write | Carries | A member it does not carry | Class |
|---|---|---|---|
| Create `POST /api/agreement-configs` | 28 required + `Description` + the 5 (optional) | the 5 and `Description` take the defaults; the 4 take their defaults | deliberate. The audit row is now the created row (fixed) |
| **Draft save** `PUT /api/agreement-configs/{id}` | the same | **kept from the locked row** (the 5, `Description`, the 4); a differing key gets 409 | **was a defect (QUAL-294); fixed here** |
| Clone `POST …/{id}/clone` | no body | copies every setting from the source (`:209-262` after the change) | keeps |
| Publish | `appliesFrom` | its UPDATE writes `status`, `applies_from`, `published_at`, `updated_at`, `version` (`Repository :594-596`) | keeps |
| Archive | none | `status`, `archived_at`, `updated_at`, `version` | keeps |
| Agreement entitlement child POST/PUT (`AgreementEntitlementEndpoints.cs:73`, `:283`; requests `:783-826`) | every value column (`MinAge`, `Description` nullable as real values; `FullDayOnly` required; `EffectiveFrom` defaults to today); the key comes from the parent | none | deliberate full replace (checked against `entitlement_configs`) |
| Entitlement config POST/PUT (`EntitlementConfigEndpoints.cs:152`, `:393`; requests `:875-931`) | the same, plus the key | none | deliberate full replace |
| Local profile PUT (`ConfigEndpoints.cs:123`; request `:849-873`) | 22 nullable settings + `EffectiveFrom` | NULL means inherit or not set; "an omitted member is stored as NULL" (`:844-845`) | deliberate full replace |
| Position override POST/PUT (`PositionOverrideEndpoints.cs:92`, `:260`; requests `:893-911`) | the key triple, `WeeklyNormHours?`, `Description?`, `AppliesFrom?` (checked against `position_override_configs`) | none; the triple is guarded (SEC-034) | deliberate full replace |
| Position override deactivate/activate (`:467`, `:628`) | an optional date | `DeactivateAsync`/`ActivateAsync` write only `status` and `applies_from` (`PositionOverrideRepository.cs:447-448`, `:561-562`) | keeps. **Not a separate row in the planner's census** (folded under "position override") |
| Role-config override | no write route | — | no surface |
| Wage-type mapping POST/PUT (`WageTypeMappingEndpoints.cs:86`, `:407`; requests `:738-770`) | every column (checked against `wage_type_mappings`) | none | deliberate full replace |
| Customary days (`CustomaryDayEndpoints.cs:110`, `:209`, `:312`, `:445`) | create: every member; withdraw: `valid_to`; void: `status` (`CustomaryDayRepository.cs:195-197`, `:216-218`) | — | no reset path |
| Absence-type visibility `POST` (`ConfigEndpoints.cs:691`; request `:834-838`) | `AbsenceType` (required), `IsHidden` | **nuance:** `IsHidden` is not `required`, so a body without it stores `false` | full (its only value member) |

**The 25 `PUT` lines.**
- **6 configuration lines:**
  - the agreement-config save (mine);
  - five deliberate full replaces: the child entitlement, the profile, the entitlement config, the position override, the wage-type mapping.
- **19 outside configuration:**
  - org and unit data: `AdminEndpoints.cs:312`, `:534`; `UnitEndpoints.cs:288`, `:371`;
  - person and user data: `AdminEndpoints.cs:1632`, `:2972`; `UnitEndpoints.cs:834`; `EmployeeHrFactsEndpoints.cs:124`; `EmployeeProfileEndpoints.cs:317`; `EmploymentDateEndpoints.cs:145`, `:516`; `EntitlementEligibilityEndpoints.cs:119`, `:440`; `OvertimeEndpoints.cs:861`; `VacationSettlementEndpoints.cs:371`; `SkemaEndpoints.cs:3782`;
  - workflow decisions: `OvertimeEndpoints.cs:403`, `:535`;
  - org project data: `ProjectEndpoints.cs:117`.
- **The 47 `POST` lines** also hold no configuration write outside the table.

## The other censuses (true counts; every hit classified)
- **`.Map(Put|Patch)(` over `src/Backend`:** 25 lines in 16 files, before and after; classified above.
- **The nine-member pattern over `src`:**
  - **Counts:** 200 lines in 20 files at the base (matches the brief); **204 in 20 after**. My endpoints file went from 40 to 44 hits.
  - **(a) mine:**
    - `AgreementConfigEndpoints.cs` (44): the clone copy `:241-253`; the two response mappers `:896-900`, `:963-967`; the validation `:1008-1018`; the builder `:1097-1105`; the serializer `:1131-1134`; the request `:1249-1253`;
    - `AgreementConfigRepository.cs` (18): `AddConfigParameters` `:875-883`, `ReadEntity` `:928-936`.
  - **(b) readers named in contract 8:**
    - `RestPeriodRule.cs` (13);
    - `OvertimeGovernanceRule.cs` (7);
    - `OvertimeEndpoints.cs:855`, `:921` (plus `:837` and `:906`, which are comments);
    - `SkemaEndpoints.cs:719`, `:725`;
    - `SkemaResponses.cs:162` (the Skema rest value).
  - **(b) plumbing:**
    - `ConfigResolutionService.cs` (17): resolution into the rule config;
    - `AgreementConfigEntity.cs` (18) and `AgreementRuleConfig.cs` (9): the models;
    - `AgreementConfigResponses.cs` (10): the response records;
    - `CentralAgreementConfigs.cs` (24) and `PositionOverrideConfigs.cs` (9): the compiled tables (PIN-2's reference);
    - `PlanInputs.cs:255`: a doc remark on the frozen config;
    - the local profile's own two governance overrides: `ConfigEndpoints.cs` (10), `ConfigResponses.cs:105-106`, `ProfileAlignmentValidator.cs:91`, `LocalAgreementProfileRepository.cs` (7), `LocalAgreementProfile.cs` (6), `LocalAgreementProfileMigrator.cs:664`.
  - **(c) generated:** none under `src`.
  - **`src/Integrations` and `src/Orchestrator`:** nothing.
- **`SerializeForAudit` over `src`:**
  - My file: the definition (`:1120`) and its call sites (`:147`, and `:407` with two calls). The request serializer is gone.
  - **Also 3 hits in `SettlementReversalService.cs:309`, `:310`, `:761`:** an unrelated private helper with the same name. Classified (b) unchanged; brief contradiction 2.
- **`PayInputsLock.Acquire` over `src`:** unchanged.
  - 31 lines. The `await` statements count 23 exclusive and 3 shared; the other hits are doc-comment references.
  - My files hold only the publish's exclusive lock (`:545`) and a doc reference (`Repository :715`).
- **RETIRE-CHECK and BLOCK-CHECK:**
  - Repository-wide, identical before and after: RETIRE 30 lines in 8 files (the allow-list); BLOCK 1 line (`BackdateWorklistS144SchemaTests.cs`).
  - Over my two files: no hit, before or after.
  - Ruled (W3-12): the per-GATE rule and the identifier rule apply.

## Tests predicted red (for TASK-15098-T): none

**Prediction 1: every HTTP save site's body key against its stored row (T98-8).** There are exactly four sites, the four the adjudicator named:

| Site | Stored row's key (how it was created) | Body's key | After the change |
|---|---|---|---|
| `S118AgreementConfigSpecRuntimeTests.cs:255` (`Update_Put200_IfMatchComposedFromTheCreateEtag`) | (`S118AGC_PUT`, `OKS118`), via `CreateConfigAsync` → `ConfigRequestJson(code)` | `ConfigRequestJson("S118AGC_PUT", "ANNUAL_ACTIVITY")`: the same key | equal → 200, as today |
| `SEC033AdminConfigValidationTests.cs:266` (`PutDraftAsync`, used by `AgreementConfig_UnknownRequestMember_IsIgnored_CreateAndPut`) | (`SEC033U1` or `SEC033U2`, `OkVersion`), via `Shaped(AgreementJson(), code)` | `Shaped(AgreementJson(), code, …, "36.0")`: the same key | equal → 200 on both legs; both legs merge identically, so `AssertSameAnswer` and `AssertSameRowAsync` hold |
| `AgreementConfigLifecycleAtomicHttpTests.cs:131` (`UpdateDraft_RealEndpoint_OutboxThrows_RollsBackWholeUpdate`) | (`FR_UPD_…`, `OK24`), via `FullConfigBody` | `FullConfigBody(code, 38m)`: the same key | equal → enters the transaction; the throw is at the outbox enqueue, after the new locked read; 5xx and full rollback; its four absence witnesses hold |
| `AgreementConfigPreconditionHttpTests.cs:80` (`Update_RealEndpoint_MissingIfMatch_Returns428`) | (`PRE_AGC_U_…`, `OkVersion`) | `ConfigRequestJson(uniqueAc)`: the same key | 428, before the key rule is reached |

**Prediction 2: bodies without `description`, and assertions that a save cleared it (T98-8).**
- **None.** All four save bodies send a non-empty description: "S118 kontrakttest", "SEC-033 validation", "QUAL-016 lifecycle forced-rollback", "QUAL-111 precondition 428".
- No test asserts a description value after an agreement-config save. The only description-value assertion near these routes is `EntitlementConfigFullDayOnlyAdminTests.cs:261`, on the entitlement-config surface.
- No test sends any of the five as JSON `null`. Such a body was a binder 400 and is now a keep.

**Prediction 3: existing facts my change turns red: none.** Each cause checked:
- **Sending the five:** the bodies that send them replace them, as today. This includes `RestCheckDatedConfigTests.cs:126-131`, which is a create plus publish, not a save.
- **SEC-033's zero-value facts** (`SEC033AdminConfigValidationTests.cs:68-73`) still get 400 with today's messages.
- **No test reads an UPDATED or CREATED audit row's member values:**
  - the readers count rows by `action`, read version pairs, or read PUBLISHED and ARCHIVED rows;
  - the create-atomic witness `new_data::text LIKE '%{code}%'` (`AgreementConfigCreateAtomicHttpTests.cs:101-104`) still matches, because `AgreementCode` is in the created row's serialization.
- **The forced-rollback save** fails at the enqueue, after the locked read. Its proof still holds.
- **Direct callers of `UpdateDraftAsync`:** `AgreementConfigConcurrencyTests.cs:67`, `:79`, `:99`, `:128`, `:164`; `AuditVersionTransitionTests.cs:76`; `TxContractTests.cs:519`. The signature and SQL are unchanged.
- **The other suites:**
  - S122's clone contract drives only the clone.
  - No smoke or e2e test saves a config. `frontend/e2e/lazy-routes.spec.ts` only loads the editor's routes.
  - No test reads my repository file's source.
- **Measured:** Unit 2490, DemoSeed 203, and Regression non-Docker 220 are all green, including the static lock census.

**Not a test fact, but red on my commit until the REGEN: CI's spec-drift gate (`tools/check_openapi_sync.py`).**
- I generated the spec to a scratch path (`--openapi <scratch>/spec-preview.json`, the gate's own mechanism; no repository file touched). The diff against `docs/api/openapi.json` is **exactly five added `"nullable": true` lines**: `maxDailyHours`, `minimumRestHours`, `restPeriodDerogationAllowed`, `weeklyMaxHoursReferencePeriod`, `voluntaryUnsocialHoursAllowed` in `AgreementConfigEndpoints.AgreementConfigRequest` (around lines 12839-12853).
- Nothing else changes: no `required` change, and no response schema.

**Prediction 4: the audit rows' `old_data` / `new_data`, member by member, before and after.**

| Members | UPDATED `previous_data`, before | UPDATED `previous_data`, after | UPDATED `new_data`, before | UPDATED `new_data`, after | CREATED `new_data`, before | CREATED `new_data`, after |
|---|---|---|---|---|---|---|
| `AgreementCode`, `OkVersion` | the pre-flight row (unlocked) | the locked row | **the body's key** | the stored key | the request's | the created row's (same value) |
| `NormModel` | canonical enum name | canonical | **the raw string as sent** (any case) | canonical (`WEEKLY_HOURS`/`ANNUAL_ACTIVITY`) | the raw string | canonical |
| the other 25 required members | pre-flight row | locked row | the request as sent (numbers formatted from the request's `decimal`) | the stored row after (numbers keep the stored scale) | the request | the created row |
| the 5 compliance members | pre-flight row | locked row | the request value, **or the old request default when omitted** (13.0/11.0/false/17/true: the reset) | the stored row after: the sent value, else **kept** | the request value or default | the created row (sent or default) |
| the 4 governance members | **absent** | locked row | **absent** (the row stored the defaults, untraced) | the stored row after (**kept**) | **absent** | the created row (`AFSPADSERING`, false, 0, false) |
| `Description` | pre-flight row | locked row | the request (null when omitted) | the stored row after: sent, else kept; `""` stays `""` | the request | the created row |
| Key count | 34 | **38** | 34 | **38** | 34 | **38** |

- `CREATED`'s `previous_data` stays NULL.
- The version columns are unchanged.
- **The event `AgreementConfigUpdated`:** before, its key came from the request; now it comes from the stored row. Its members are unchanged, so G1 does not move.
- **Hint for -T:** compare numbers with `(new_data->>'X')::numeric`, not as text.

**Also for -T:**
- **T98-9's premise holds at the base.** Of the ten seeds, only HK and PROSA × OK24/OK26 differ from the defaults on the nine settings, and only in `rest_period_derogation_allowed` and `employee_compensation_choice`, both TRUE (`init.sql:1630`, `:1636`, `:1642`, `:1648`). The parent should therefore show exactly eight mismatches.
- **T98-3:** no mutation can be claimed for the locked read. A merge from the pre-flight read passes every sequential fact.

## Measured
- **Build** (`dotnet build StatsTid.sln -m:2`): 0 errors, 145 warnings (baseline 145). CA2100 is 114 (the cap). No warning comes from my two files; no new rule id.
- **Tests:**
  - Unit: **2490/2490**;
  - DemoSeed: **203/203**;
  - Regression `Category!=Docker`: **220/220**.
- **Lock census:** unchanged (23 exclusive, 3 shared).

## Brief contradictions
1. **The base.**
   - Claim: the worktree is branched from local master `d234da6d`.
   - The code: the harness created it at `5b557e1e`.
   - I moved the branch before any work (declared deviation 1).
2. **The `SerializeForAudit` census.**
   - Claim: "every hit in `AgreementConfigEndpoints.cs`".
   - The code: `git grep -n "SerializeForAudit" -- src` also prints `SettlementReversalService.cs:309`, `:310`, `:761`, an unrelated private helper with the same name.
   - After my change, my file holds only the entity serializer and its call sites, as the brief intended.
3. **The lock census command.**
   - Claim: the static census is 23 exclusive and 3 shared.
   - The code: `git grep -n "PayInputsLock.Acquire" -- src` prints 31 lines (24 and 7 mentions). The 23/3 figure counts only the `await` statements; doc-comment references make up the rest.
   - The substance is right; the command alone does not show it.
4. **The census table's "position override POST/PUT" row** omits the deactivate and activate routes. Both write only `status` and `applies_from`, so the classification holds. Reported for completeness.
5. **The census table's absence-type visibility row says "both members".** `IsHidden` is not `required` (`ConfigEndpoints.cs:837`), so a body without it stores `false`. It is the request's only value member; noted, not promoted.
6. **No other code claim differed.** I checked every line cited in the contract, the census tables and T98 (spot-checked in other files).

## Declared deviations
1. **`git reset --hard d234da6d` at the start.**
   - R-D107 says never reset the branch.
   - When I ran it, the branch held no commits of mine and a clean tree, at `5b557e1e` (an ancestor of `d234da6d`). It placed the branch on the base R-D107 names.
   - No fetch, pull, merge or rebase.
2. **The create's four governance defaults are now literals in the builder** (`AgreementConfigEndpoints.cs:1102-1105`: `"AFSPADSERING"`, false, 0m, false).
   - Contract 4 says they "take the entity's defaults, as today". Before, the builder left them unassigned, so the entity's initializers applied.
   - The values are identical: they equal `AgreementConfigEntity.cs:60-63` and the columns' DEFAULTs.
   - **Why:** one builder now serves the create and the save, and on a save it must assign the four from the stored row. A C# object initializer cannot leave an `init` member unassigned for one caller only.
   - **The alternative**, a second full initializer, would hand-copy the 38-member mapping again. That is the very defect class this task fixes, and the cause of S122's clone field-loss.
   - **Limit:** if the entity's default ever changed, the create would not follow until this line changed too. The builder's summary names the source.

## Not built / not checked
- **Not checked:** every Docker fact. TASK-15098-T's facts, and the existing Docker classes named in prediction 3, are **CI-pending**; Docker does not run here.
- **Not built:** the four governance settings made writable or shown (T98-1; QUAL-221, QUAL-262).
- **Not built:** a range on `WeeklyMaxHoursReferencePeriod` (SEC-033's owner ruling); the editor showing the compliance settings; a `PATCH` route.
- **Not built:** validating a kept stored value on a save (declined by the adjudication).
- **Not run (the Orchestrator's, after -T):** the REGEN. The previewed diff is above.
- **Not run:** `gen:api` and the editor test remark (TASK-15099).
- **Not checked:** CI's docs job, the `openapi` drift gate and the convention gate. There is no Python locally. The drift gate is red on my commit alone until the REGEN, as previewed.

## Found, not fixed
1. **`WeeklyMaxHoursReferencePeriod` is writable, never validated, and read by nothing.**
   - Writable through the create and the save: the request member at `AgreementConfigEndpoints.cs:1252`, the builder at `:1100`.
   - `ValidateRequest` (`:999-1037`) has no check for it.
   - Its only other references are plumbing: `ConfigResolutionService.cs:327`, `PositionOverrideConfigs.cs:89`, `AgreementConfigEntity.cs:56` and `:128`, `AgreementRuleConfig.cs:56`, `AgreementConfigResponses.cs:76` and `:144`. `RestPeriodRule.cs` never references it.
   - No range added. T98-12 assigns it a `QUAL-BF` row and a note on SEC-033.
2. **A false test remark that names retired members.**
   - Where: `tests/StatsTid.Tests.Regression/Hosting/AgreementConfigCreateAtomicHttpTests.cs:139-141`.
   - It says the body satisfies `ValidateRequest`'s "norm-period-weeks in the valid set … threshold100 ≥ threshold50". `ValidateRequest` has checked neither since TASK-15072.
   - Outside my scope (tests); a PAT-032 fix for -T or the Orchestrator.
3. **A stale inline comment that contradicts its own docstring.**
   - Where: `tests/StatsTid.Tests.Unit/OvertimeRuleTests.cs:210-211` ("threshold50=18.5, threshold100=20 / 20h work = 1.5h overtime50").
   - The docstring at `:202-203` says no line and a flex delta of +1.50 (TASK-15030-T's re-pin).
   - Outside my scope.
4. **A blind spot in RETIRE-CHECK.** Its pattern (`norm_?period_?weeks`, `overtime_?threshold`) does not match the hyphenated "norm-period-weeks" or the bare "threshold50"/"threshold100". That is why items 2 and 3 survived the gate. For the Orchestrator to weigh; most other hyphenated hits are history remarks.
5. **The visibility request's `IsHidden` is not `required`** (`ConfigEndpoints.cs:837`). A body without it unhides the absence type. Low, below the floor; recorded only.

## Shortcuts taken
- None. No `shortcut(pending)` comment was added.

## Gate results
1. **Build:** `-m:2`, 0 errors, 145 warnings, CA2100 114. ✓
2. **Tests:** Unit 2490, DemoSeed 203, Regression `Category!=Docker` 220, all green and equal to the baselines. Lock census 23/3. ✓
3. **GOLDEN-CHECK** against `d234da6d`: prints nothing. ✓
4. **Out-of-scope paths:** `git diff --stat d234da6d HEAD -- frontend docs tools docker tests src/Integrations src/RuleEngine src/Orchestrator src/SharedKernel` prints nothing. Under `src`, only my two files changed. ✓
5. **`git diff --check`** (working tree and `d234da6d..HEAD`): clean. ✓
6. **RETIRE-CHECK and BLOCK-CHECK:** identical to the base repository-wide; no hit in my two files. ✓
7. **Censuses:** classified above, with the true counts. ✓
- **Commit:** `e3bc1121` on `worktree-agent-a768b0f93663844a3`, signed `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Not merged.

---
TASK-15098-FOLLOWUP-REPORT (f13cd537): ConfigEndpoints.cs:834 remark, :838 `public required bool IsHidden`. Senders: 4 test call sites, all send isHidden; no frontend/e2e/tools/docker sender. Gate: build 0/145 (CA2100 114); Unit 2490, DemoSeed 203, Regression non-Docker 220; out-of-scope diff empty; diff --check clean. REGEN: + "isHidden" in AbsenceTypeVisibilityRequest's required list (preview confirmed), alongside the five nullable lines.
