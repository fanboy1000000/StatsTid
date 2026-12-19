TASK-15092-REPORT

**In short:** HR's follow-up list ("Opfølgning") can no longer mark a month "recalculation blocked", because the mechanism behind it is gone. Since TASK-15071 nothing could switch it on anyway. Removed: the block calculation; the resolve route's 409 that refused "recalculated" on a blocked row; the record of "what was blocking" on each resolved row, in the API answers, in the resolve event and in its audit row; and the database column that stored it. Unchanged: which rows the list holds, the two "has it moved since" flags, the three verbs and who may use them (only a Global Admin may record *recalculated* or *handled manually* on an exported month), the version check, the event and audit row of every resolution, and every lock.

Commit **`d2f6382b`** on `worktree-agent-ab57b9dcce2c36a1a`, parent `08d4f3d7`. It is 15 files, +48 / −617; the test part is deletions only. Not merged.

### First action, and anchors that moved
- **Base check:** worktree clean at `08d4f3d7`; `git log -5` gave 08d4f3d7, c9497bb6, bbd1bb93, 57d851e8, ed79cd99. `merge-base HEAD master` = `ed79cd99`, and `git diff --stat ed79cd99 master -- src tests frontend docker tools` is empty. Master was not merged in (R-D102).
- **Worklist code files:** every cite in the repository, endpoints, event, mapper and serializer is unchanged at the base.
- **`BackdateWorklistResponses.cs`** (moved +1 by the TASK-15071 merge item):
  - members: `:63`→`:64`, `:72`→`:73`, `:96`→`:97`;
  - remarks: `:41-50`→`:41-51`, `:75-83`→`:76-84`, `:86-90`→`:87-91`.
- **`init.sql`** (master → base):
  - S138 segment `:5228-5303`→`:5207-5282`; column `:5248-5250`→`:5227-5229`; CHECK remark `:5274-5275`→`:5253-5254`; CHECK clauses `:5277-5278`→`:5256-5257`;
  - S144: WHY `:5306-5331`→`:5284-5310`; markers →`:5311-5337`; ADD COLUMN `:5333-5334`→`:5312-5313`; paired drop/re-add `:5342-5349`→`:5321-5328`; ledger `:5354`→`:5333`.
- **Tests:** `EmploymentWindowHandOffTests.cs:445`→`:479`; `TransferHandOffTests.cs:83-84`→`:86-87` (as R-D102 says). G1's two lines are still `:17-18`.

### What changed (new line numbers)
- **`HrBackdateWorklistRepository.cs`:**
  - seven trigger-kind remarks lose their "NON-BLOCKING … derives no block" sentence (`:157`, `:166`, `:179`, `:189`, `:201`, `:215`, `:226`);
  - `WorklistResolutions` remark rewritten (`:283-285`);
  - removed: `HrBackdateWorklistRow.ResolutionBlockedBy` and its remark, `WorklistResolveResult.BlockedBy`, `BackdateWorklistRecalcBlockedException`, the derivation's summary item, `RecalcBlockedByForTrigger` and both `RecalcBlockedBy` overloads;
  - SQL: `SelectRowsSql` `:1139`; `LockRowSql` loses `triggers::text` (`:1172-1177`); `ResolveRowSql` loses the stamp (`:1184-1191`);
  - `ResolveAsync` summary and body (`:2250-2309`); `LockedRow.Triggers` (`:2334`); `ReadRow`, `LockRowAsync` and `UpdateResolvedAsync`'s `blockedBy` parameter (`:2618-2671`).
- **`BackdateWorklistResponses.cs`:** the four members and their remarks; the request remark rewritten (`:67-69`).
- **`BackdateWorklistEndpoints.cs`:** route summary `:22`, `:41-42`; the 409 arm; the 200 body's stamp; `ToDto` loses `isExportedMonth` and the two derived members.
- **`BackdateWorklistRowResolved.cs`:** `BlockedBy` and its remark.
- **`BackdateWorklistRowResolvedAuditMapper.cs`:** `:14` remark; the `blockedBy` line and its remark.
- **`EventSerializer.cs:224`:** "(S144: carries BlockedBy)" removed (comment only).
- **`init.sql`:** `:168` now says "5 rules x 3 agreements" (R-D102 grant); the S138 CREATE and the S144 segment (see "The database" below).

### The contract as built
- **`BackdateWorklistTriggerDto`:**
  - before: `Kind, EventId, EffectiveFrom, AppendedAt, ActorId, BaselineContentHash, BaselineSettlementSequence, BaselineSettlementState, RecalculatedSince, ReversedSince, RecalcBlockedBy, StoredUse = null, WouldBeUse = null`;
  - after: the same without `RecalcBlockedBy`.
- **`BackdateWorklistRow`:**
  - before: `WorklistId, EmployeeId, Kind, Year, Month, ExportId, EntitlementType, EntitlementYear, Triggers, RecalcBlockedBy, RecalculatedSince, ReversedSince, CreatedAt, CreatedBy, ResolvedAt, ResolvedBy, Resolution, ResolutionReason, ResolutionBlockedBy, Version`;
  - after: the same without `RecalcBlockedBy` and `ResolutionBlockedBy` (18 members).
- **`BackdateWorklistResolveResponse`:**
  - before: `WorklistId, EmployeeId, Resolution, ResolvedAt, ResolutionBlockedBy, Version`;
  - after: `WorklistId, EmployeeId, Resolution, ResolvedAt, Version`.
- `ResolveBackdateWorklistRequest(string Resolution, string Reason)`: shape unchanged, remark rewritten.

These exact lists are what TASK-15092-T's fact 1b should pin (W3c-6).

### The resolve after the change, in order
1. If-Match parse (428).
2. Verb and reason check (422).
3. Pre-read (404).
4. Scope check (403).
5. Global-Admin gate for RECALCULATED or HANDLED_MANUALLY on an EXPORTED_MONTH row (403), unchanged.
6. Already resolved (409, pre-read).
7. Transaction begins.
8. Drift guard: the employee's row locked, compared with the authorised organisation (404 / 409).
9. Worklist row locked `FOR UPDATE`.
10. Already resolved (409).
11. Version guard (412).
12. The guarded UPDATE.
13. `BackdateWorklistRowResolved` and its ADR-026 audit row in the same transaction.
14. Commit, ETag, 200.

No lock was added or reordered. The static census is unchanged: 23 exclusive / 3 shared, and the 31 `PayInputsLock.Acquire` lines are byte-identical.

### The event (W3c-1: the member goes)
- `BlockedBy`, its remark, its assignment in `ResolveAsync` and the mapper's line are removed. The type, its name and its registration stay (DEP-003).
- Mapper remark now reads: "who resolved which row, with which verb (RECALCULATED / DISMISSED / HANDLED_MANUALLY) and reason, across which version transition (ADR-019 D8). Null-tolerant on every reference member."
- Serializer remark now reads: "RowResolved = HR's recorded RECALCULATED / DISMISSED / HANDLED_MANUALLY assertion."
- **Audit catalog row as built** (for `audit-projection-catalog.md:145`): TENANT_TARGETED · `employee → users.primary_org_id` · `employee_id` · details `{action ("WORKLIST_ROW_RESOLVED"), worklistId, employeeId, rowKind, year?, month?, exportId?, entitlementType?, entitlementYear?, resolution (RECALCULATED / DISMISSED / HANDLED_MANUALLY), reason, triggerCount, versionBefore, versionAfter}`. The `?` keys are omitted when null (the mapper's options skip null values). Interface mapper `BackdateWorklistRowResolvedAuditMapper`.
- The current catalog row was already wrong before this change: it says `kind` where the mapper writes `rowKind`, and it omits `action`, `triggerCount`, the optional keys and `HANDLED_MANUALLY`.

### The database
- **CREATE (S138 segment):** the `resolution_blocked_by` column and its remark are gone. The paired CHECK is now:
  ```
  -- The three resolution columns are all NULL (the row is open) or all NOT NULL (resolved).
  (resolved_at IS NULL AND resolved_by IS NULL AND resolution IS NULL)
  OR (resolved_at IS NOT NULL AND resolved_by IS NOT NULL AND resolution IS NOT NULL)
  ```
  This is exactly the pre-S144 S138 shape; I checked it at `26290988^`.
- **S144 segment:**
  - the `ADD COLUMN` is removed;
  - the paired drop-and-re-add uses the same three-column CHECK;
  - the header now says "…the HANDLED_MANUALLY outcome and the resolution pairing";
  - the WHY says only what the segment lands, citing QUAL-165;
  - the CAVEAT paragraph is removed: the three-column ADD cannot fail on any database the S138 CHECK admitted;
  - one sentence added: the pairing is dropped and re-added so a rerun database ends with exactly what the CREATE declares;
  - the ledger note is rewritten to match; the migration id is kept;
  - no `DROP COLUMN`, no runbook row.
- **Local cluster** (PostgreSQL 16.14, `initdb` in the scratchpad, port 55660, `ON_ERROR_STOP=1`; script and output in `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\t15092\pgrun.sh` and `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\t15092\pgrun-output.txt`):
  - **Fresh leg:** `init.sql` exit 0, again exit 0, `99-demo-seed.sql` exit 0. `resolution_blocked_by` count = 0. `pg_get_constraintdef(hr_backdate_worklist_resolution_paired)` = `CHECK ((((resolved_at IS NULL) AND (resolved_by IS NULL) AND (resolution IS NULL)) OR ((resolved_at IS NOT NULL) AND (resolved_by IS NOT NULL) AND (resolution IS NOT NULL))))`. A resolve-shaped UPDATE succeeds on a row whose trigger kind is `SOME_RETIRED_KIND`. A half-resolved insert is refused by `hr_backdate_worklist_resolution_paired`.
  - **Upgrade leg:** the parent's `init.sql` (`08d4f3d7`) exit 0, then this branch's exit 0. The paired CHECK is the identical three-column definition. `resolution_blocked_by` lingers (ARRAY, nullable). A resolve-shaped UPDATE succeeds and leaves it NULL. The ledger note stays the parent's (`ON CONFLICT DO NOTHING`).
  - Stopped, data directory deleted, nothing listens on 55660.

### Rows and audit recorded before the change (contract 7)
- The demo seed and `tools` hold no worklist row (`git grep` is empty).
- A stored event that still carries `blockedBy` reads: G1's read-then-write leg parses the golden literal with `blockedBy` and writes it back without the key. The serializer has no unmapped-member refusal (`EventSerializer.cs:9-14`).
- An audit row already written keeps its stored text. The backfill would write no `blockedBy` for a new row. Nothing was built for either case.

### Unknown-kind carry (W3c-9)
Nothing I changed refuses an unknown trigger kind:
- the trigger codec has no kind check;
- the lock read no longer reads triggers at all;
- `ValidateTrigger` (`IsKnown`) runs only when a writer appends a new trigger, and is unchanged;
- the only kind-sensitive step of the resolve is the row-kind Global-Admin gate.

### Censuses (true counts)
- **Wide census `recalc[_-]?blocked|blocked_?by`:**
  - `src docker tools`: 83 lines in 9 files before (as R-D102 says). After: 5, all payroll's own `payroll-recalc-blocked` (`PayrollPlanRefusalProblem.cs:8,47,54`; `PeriodCalculationService.cs:187,450`). Expected and unchanged.
  - `frontend/src`: 43 lines in 5 files, unchanged; TASK-15075's (`api-types.ts` is generated).
  - `tests`: 24 files before, 20 after.
    - TASK-15092-T's: the two Migrations files, `BackdateWorklistEndpointTests`, `EmploymentWindowHandOffTests:44` (remark), `HrBackdateWorklistRepositoryTests`, `WorklistResidualBlockTests`, the G1 golden, `BackdateWorklistDerivationTests:12,33`, `BackdateWorklistSerializationTests:163`.
    - Expected and unchanged: payroll's mechanism (`PayrollHostRecalcBlockedTests`, `RecalcBlockedLiveRulesetTests`, `LocalProfileActivationKeyTests`, `PayrollHostFactory`, `SplitMonthHostTests`, `TransferPayrollBoundaryTests`, `Segmentation/TestFixtures`, `PayrollPlanRefusalProblemTests`, `EmploymentTruncationAlignmentTests`), a JSON helper's literal (`JsonAssertTests`), and a lock-wait helper (`S110MaoDeleteGuardTests`).
- **BLOCK-CHECK (W3c-14):**
  - Before: `src docker tools` 52 lines in 4 files (as R-D102 says). After: **nothing**.
  - `tests` after: 44 lines in 7 files, TASK-15092-T's.
  - `frontend/src` after: 33 lines in 5 files, TASK-15075's.
- **RETIRE-CHECK:** 97 lines, byte-identical to the base. In `src` only `LocalAgreementProfileMigrator.cs:118` (allow-list entry 4).
- **Other consumers:** none in Payroll, Orchestrator, `tools`, `e2e` or the non-`src` frontend.

### Test lines deleted under W3-2 (base lines; all `[A]`, none `[V]`)
The build proved 29 lines broken; the deletions are 17 whole facts (37 Unit cases) plus 12 single lines.

**Whole facts:**
- `BackdateWorklistDerivationTests.cs` (6 facts, 15 cases), each an assertion on the removed derivation:
  - `:35-53` · `RecalcBlockedByForTrigger_April2026_KindByDateMatrix` (8 rows);
  - `:55-63` · `…_DateBeforeTheMonth_CorrectionCoversWholeMonth_NotBlocked`;
  - `:65-69` · `…_UnknownKind_Interior_NotBlocked`;
  - `:71-93` · `RecalcBlockedBy_Row_EveryKindOnMidWeekDays_Empty`;
  - `:95-105` · `RecalcBlockedBy_Row_OnlyEdgeTriggers_Empty`;
  - `:361-384` · `RecalcBlockedBy_FactoredOverload_AugustFenceposts_ProfileChange_NeverBlocks` (3 rows; the dead `if (blocked)` branch went with it).
- `BackdateWorklistResidualDerivationTests.cs` · the whole file (`git rm`): helper `Derive` plus 7 facts / 18 cases (`ProfileAndCategoryChangeInsideExportedMonth_DeriveNoBlock` ×2, `AgreementChange_MondayInsideMonth…`, `…_MidWeekInsideMonth…`, `…_Tue8September2026_OnSeptembersRow…`, `…_WeekdayFirst…`, `…_Tue29September_OnOctobersRow…`, `…_AnyDate_DerivesNoBlock` ×11). Each asserted null on the per-trigger derivation.
- `BackdateWorklistSerializationTests.cs`:
  - `:169-184` · helper `ResolvedEvent` (set `BlockedBy`; used only by the two facts below);
  - `:186-212` · `…_BlockedBy_SetEmptyAndNull` (round-trip of null / [] / a set);
  - `:214-237` · `…_JsonWithoutBlockedBy_YieldsNull`.
- `BackdateWorklistAuditMapperTests.cs`:
  - `:141-178` · `RowResolved_DetailsCarryBlockedBy_EqualToTheEventsSet`;
  - `:180-209` · `…_EmptySetIsAnEmptyArray`.

**Single lines (the fact keeps another subject):**
- `WorklistTriggerKindsTests.cs:42-43` · `ConfigPublished_KnownAndDerivesNoBlock` · null for `AGREEMENT_CODE_CHANGE` on Wed 3 Jun 2026.
- `WorklistTriggerKindsTests.cs:44` · same fact · null for `CONFIG_PUBLISHED`.
- `WorklistTriggerKindsTests.cs:79` · `KnownKinds_AreExactlyTheTen_AndEachDerivesNoBlock` · per-kind null on Tue 8 Sep 2026.
- `TransferHandOffTests.cs:86`, `:87` · `TransferBeforeExportedMonth_RowWithTransferTrigger_NoBlock` · null for the agreement and transfer kinds.
- `EmploymentWindowHandOffTests.cs:479` · the shared `AssertSingleTrigger` · empty row-level set.
- `HrBackdateWorklistRepositoryTests.cs:283` · `WriteForExportedMonths_AppendOnOpenRow_…` · empty row-level set.
- `HrBackdateWorklistRepositoryTests.cs:508` · `WriteForSettledYears_AppendOnOpenRow_BaselineSequenceCapturedAtAppendTime_ReversedSinceBothLegs` · empty set on a settled-year row.
- `HrBackdateWorklistRepositoryTests.cs:843` · `Resolve_Recalculated_OnAMidWeekAgreementChangeRow_Succeeds_StampsAnEmptyBlockSet` · `Assert.Empty(row.ResolutionBlockedBy!)`.
- `HrBackdateWorklistRepositoryTests.cs:871-872` · `Resolve_HandledManually_OnAMidWeekAgreementChangeRow_StampsAnEmptyBlockSet` · not-null and empty stamp.

No expected value, name or date was changed.

### Failing tests for TASK-15092-T (they compile but fail)
**Unit, run locally:** both `G1EventSerializerGoldenTests` facts. They differ in exactly `BackdateWorklistRowResolved` and `BackdateWorklistRowResolved#nulls`. Because the fixed-instance generator assigns values by member position, the whole line's values shift, not only the `blockedBy` key.

**Docker (not run, CI-pending):**
- **Missing column (42703):** any SQL that names `resolution_blocked_by` fails because the column no longer exists:
  - `BackdateWorklistMigrationTests.Migration_S138_LegacySegment_LandsTableKindChecksPartialUniques_DoubleApplyIdempotent` (`:187` gets 42703 where the fact expects 23514; `:219` a valid resolve fails);
  - `BackdateWorklistS144SchemaTests`: all four facts. `ResolvedRow_HandledManually_WithStamp…` and `OpenRow_WithAStamp…` name the column; `ResolvedRow_WithNullStamp…` and `ResolvedRow_UnknownVerb…` go through the helper `InsertResolvedAsync` (`:124-131`), which names the column, so they get 42703 instead of 23514. Once the column is out of the helper, the null-stamp fact has no subject left.
- **`BackdateWorklistEndpointTests`:** the wire members are absent (`GetProperty` throws), the event and audit `blockedBy` counts are 0, and the column SQL fails:
  - `Get_WithEmployeeId_GlobalAdmin_ReturnsTypedRow_…` (`:114`, `:124`, `:126`);
  - `Resolve_MissingIfMatch_428_…_OpenFilterHonoured` (`:224`, `:226`, `:228`, `:239`);
  - `Resolve_ExportedMonth_AsRecalculated_Hr403_LocalAdmin403_GlobalAdmin200_ForeignHrStillScope403` (`:355`, `:357`);
  - `Resolve_ExportedMonth_TriggerOnFirstOfMonth_…_StampsEmptySet` (`:405`, `:407`);
  - `Resolve_ExportedMonth_AsHandledManually_Hr403_LocalAdmin403_GlobalAdmin200_StampsEmptyBlockSet` (`:467`, `:471`, `:475`, `:481`);
  - `Resolve_SettledYear_AsHandledManually_Hr200_StampsEmptySet` (`:506`, `:511`, `:513`);
  - `Resolve_ExportedMonth_AsRecalculated_MixedRoleHrWithGlobalAdminScope_Is403_ButMayStillDismiss` (`:592`, `:605`, `:607`).
  - Three of these are W3c-10's named guards (the `…Hr403_LocalAdmin403_GlobalAdmin200_ForeignHrStillScope403` fact, the HANDLED_MANUALLY role fact and the mixed-role fact). Only their stamp assertions are affected; every 403 assertion still holds.
- **`HrBackdateWorklistRepositoryTests`** (current lines):
  - `Resolve_VersionGuard_…_UnknownNotFound` (`:778-782`: the event's `blockedBy` is missing; column SQL);
  - `Resolve_Recalculated_OnAMidWeekAgreementChangeRow_…` (`:842`, `:845-846`);
  - `Resolve_HandledManually_OnAMidWeekAgreementChangeRow_…` (`:870`).
- **`WorklistResidualBlockTests`:**
  - `Resolve_Recalculated_NonResidualTriggerInsideExportedMonth_GlobalAdmin200_StampsEmptySet` (`:96`, `:99`);
  - `Resolve_Recalculated_MidWeekAgreementChange_GlobalAdmin200_StampsAnEmptyBlockList` (`:134`, `:137`, `:146`, `:149`).

**Pass but now hollow:** `TransferHandOffTests.…_NoBlock` (re-pin on the row's read model, per `w3-carry.md`), `EmploymentWindowHandOffTests.AssertSingleTrigger`, and the two `WorklistTriggerKindsTests` facts whose names still say "DerivesNoBlock".

**Stale remarks that still compile (not mine under W3c-4):**
- `BackdateWorklistDerivationTests.cs:12-14`, `:33`;
- `BackdateWorklistSerializationTests.cs:163-167`;
- `TransferHandOffTests.cs:81-85` (including the now-unused `midWeek`);
- `HrBackdateWorklistRepositoryTests.cs:233`, `:825` (a cref to the deleted exception), `:855`;
- `EmploymentWindowHandOffTests.cs:44`.

**Not red:** no spec-equals-runtime fact covers the worklist routes. CI's spec-drift gate (`check_openapi_sync.py`) stays red until the REGEN.

### Doc sentences this change makes false (the Orchestrator's merge items)
- **Must change:**
  - `audit-projection-catalog.md:145` (the row above);
  - `docs/generated/db-schema.md:1605`, `:1613` (regenerate);
  - `docs/api/openapi.json` (the REGEN);
  - HRP-001 `hr-follow-up-process-register.md:97`: "refused server-side … 409 `worklist-recalc-blocked` …", "records the block set … `resolution_blocked_by` … `blockedBy`", "`recalcBlockedBy` now holds at most one id", and the block text in the resolution column;
  - HRP-003 `:100` (re-read) and the design table `:312` ("Replaced by a blocked notice when the row carries `recalcBlockedBy`");
  - `ROADMAP.md:707` (the "show resolved rows" toggle: the block set it would surface is gone);
  - QUAL-165 `quality-finding-register.md:364` (its server-side refusal and stamp);
  - `docs/FRONTEND.md:188` (once TASK-15075 lands);
  - PAT-026 `:20` example (a dated note).
- **Re-read:**
  - QUAL-149 `:347`, QUAL-150 `:348`;
  - QUAL-181 `:446` ("non-blocked" now means every row);
  - QUAL-209/210/212 code pointers;
  - `ROADMAP.md:614-620` (already stale; it describes the flag the server "never checks");
  - `docs/AGENTS.md:179` (its example mutation "stamp `{}` on a blocked row").
- **History, leave:** `legacy-db-upgrade-runbook.md:71`, `docs/QUALITY.md:124`.
- **Still true:** `ADR-040:246-247`, `danish-agreements.md:113`.

### Measured
- Build `-m:2 --no-incremental`: 0 errors, 145 warnings, CA2100 at 114. This is the same warning set as a probe build of the base. No new warning; the `NpgsqlTypes` using is still needed.
- Unit 2481 run (2518 − 37), 2479 pass, 2 red (G1).
- DemoSeed 203 green. Regression `Category!=Docker` 220 green.
- Locks 23 exclusive / 3 shared.
- GOLDEN-CHECK against the base is empty. Out-of-scope diffs are empty; under `docker/` only `init.sql`; under `src/SharedKernel` only the event; `tests` has no added line; `git diff --check` is clean.

### Brief contradictions
- Contract 10 lists comment lines for deletion (derivation summary `:12-14`, header `:33`, the serialization section comment). They compile, so W3c-4 governs and I kept them; they are listed above for TASK-15092-T.
- "33 + 4" Unit cases holds at the base: 15 + 18 + 4 = 37.
- The worklist-file line moves are listed under "First action".

### Declared deviations
- **Event member** (Needs a ruling 1): built as W3c-1 rules; the member is removed.
- **Proposals:** all built as proposed (W3c-8): `LockRowSql` and `LockedRow.Triggers` removed, `ADD COLUMN` removed, `HANDLED_MANUALLY` kept.
- **Commit message:** I amended my own unshared commit once (`063491c2` → `d2f6382b`) to correct a miscount in its message (13 → 17 whole facts). The tree is unchanged.

### Not built / not checked
- Every Docker fact (CI-pending; TASK-15092-T runs them).
- The REGEN, `db-schema.md` and the docs (Orchestrator).
- Smoke and e2e.
- A new blocking reason: if one is ever needed, it is rebuilt from git history (OQ-W3-1).

### Found, not fixed
- `BackdateWorklistRowResolved.cs:4-8`: the class summary names only RECALCULATED and DISMISSED. My grant covers only the member and its remark.
- `BackdateWorklistEndpoints.cs:41-42`: the route summary omits the drift guard's 409 (SEC-062). This predates my change.

### Shortcuts taken
None.

### Gate results
All six steps pass, with G1 red by design.
