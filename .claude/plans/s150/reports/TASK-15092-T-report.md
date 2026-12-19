TASK-15092-T-REPORT

**In short.** The "recalculation blocked" mechanism is pinned as gone. No worklist row, trigger, resolve answer, resolve event or audit row carries a block member, and the column and its CHECK clause are gone from a fresh database. A Global Admin records "recalculated" on a row carrying every kind of exported-month trigger. A stored trigger of an unknown kind still reads and resolves. Every fact that exercised the block is re-pinned on what it still proves or retired with its reason.

Docker facts are **CI-pending**. I ran them on a local PostgreSQL 16 cluster (port 55660) as evidence only.

Branch `worktree-agent-ab57b9dcce2c36a1a`, tip **`22649c30`**, three commits on `d2f6382b`:
- `0b00a278`
- `5f7d3bb8`
- `22649c30`

The worktree is clean, the shim is reverted, and nothing is merged.

## First action and anchors
- **Base check.** `git log` showed `d2f6382b` on `08d4f3d7`, `c9497bb6`, `bbd1bb93`. The merge-base with master is `ed79cd99`, and `git diff --stat ed79cd99 master -- src tests frontend docker tools` is empty.
- **TASK-15092's anchors.** Its report's lines are right except `BackdateWorklistEndpointTests.cs`. This file's line numbers moved with my edits, so cite facts by name.
- **TASK-15071-T's report.** I read its retired list. None of the retired names exists in `tests` (grep). The only trace is a retirement remark in `BackdateWorklistEndpointTests.cs`.

## G1 key-set check (script `/tmp/g1cmp.js`, old against new)
- **Which lines moved.** Only lines 17 and 18 moved (`BackdateWorklistRowResolved` and `BackdateWorklistRowResolved#nulls`). The file still has 228 lines, and the diff against `d2f6382b` is 2 insertions and 2 deletions.
- **Line 17.** Keys removed: `blockedBy`. Keys added: none. This meets the criterion.
- **Line 18 (`#nulls`).** The key set moves by more than `blockedBy`. This does not literally meet "old set minus exactly `blockedBy`".
  - Removed: `exportId`, `entitlementType`, `reason`, `blockedBy`.
  - Added: `year`, `month`, `entitlementYear`, `correlationId`.
- **Cause.** `GoldenInstanceFactory.cs:18,192` leaves every second nullable member null, counted by position. Deleting a nullable member in the middle flips the parity of the members after it, so which members are null changes. The code did not change. This is the mechanism R-5a-135 and R-D101 already read for values.
- **My reading.** The capture is unedited and mechanical, so I kept it. This is the one item for the Orchestrator to confirm.
- **Value changes.** Values renumber on both lines. `occurredAt` on line 17 also loses its `Z`, because the factory sets the `DateTime` kind by position.
- **Other goldens.** G1 is the only golden that changed against `d2f6382b`. Against `ed79cd99`, G1 and G4 differ (TASK-15072-T's changes plus mine).

## AC-3.7 clause by clause
Docker facts are CI-pending. The expected values are the contract's lists and the ledger's, not run output.

**Clause 1 (no row can be blocked)**
- **Fact 1.** `BackdateWorklistEndpointTests.Get_WithEmployeeId_GlobalAdmin_ReturnsTypedRow_WithKeysTriggersDerivedFieldsAndVersion`. Kind F, Docker. The name still fits, so it is not renamed.
  - The row has exactly 18 keys and the trigger exactly 12 (`WorklistResolveShapes.AssertExactMembers`, set equality).
  - Red on `08d4f3d7`.
- **Fact 1b.** `BackdateWorklistResponseShapeTests` in Unit, 3 facts, kind F, run locally:
  - `TriggerDto_HoldsExactlyTheTwelveMembers`
  - `Row_HoldsExactlyTheEighteenMembers`
  - `ResolveResponse_HoldsExactlyTheFiveMembers`
  - All three are red on `08d4f3d7` (the parent shows 13, 20 and 6 members) and green at the tip.

**Clause 2 (the resolve route has no blocked refusal)**
- **Fact 2a.** `Resolve_MissingIfMatch_428_Stale_412_Fresh_200WithNewEtag_Repeat_409_OpenFilterHonoured`. Kind F, Docker. The 200 body's keys are exactly the five, and the ETag equals `version`. The event's members are exact too. Red on the parent.
- **Fact 2b.** `Resolve_ExportedMonth_AsRecalculated_GlobalAdmin200_OnARowCarryingEveryTriggerKind`. Kind R, Docker.
  - **Setup.** It uses the nine kinds, the agreement-code change dated Wednesday 19 August 2026, and the other eight kinds on weekdays 3 to 12 August 2026. The setup asserts the row carries exactly those nine kinds.
  - **Assertions.** 200, one event, one audit row.
  - **Red.** Mutation `15092-T/L-1`.
  - **Brief contradiction.** The brief says "version 2". Each append bumps the version, so nine appends give version 9 and the resolve answers ETag "10". The expectation follows the existing append-bumps-version pin.
- **Fact 8.** `StoredTriggerOfAnUnknownKind_StillReads_AndStillResolves`. Kind R, Docker. It uses a row inserted by SQL with kind `SOME_RETIRED_KIND`. The list returns it and a Global Admin resolves it (200, ETag "2"). Red under `L-5`.
- **W3c-10's three guards.** All three are kept, green at the tip, and every 403 assertion is unchanged. Only their stamp assertions left.
  - `Resolve_ExportedMonth_AsRecalculated_Hr403_LocalAdmin403_GlobalAdmin200_ForeignHrStillScope403`. It is also red under `L-1`, on its Global Admin leg.
  - `Resolve_ExportedMonth_AsHandledManually_Hr403_LocalAdmin403_GlobalAdmin200`, renamed (see the re-pin table).
  - `Resolve_ExportedMonth_AsRecalculated_MixedRoleHrWithGlobalAdminScope_Is403_ButMayStillDismiss`.

**Event and audit**
- **Retired-member fact.** `BackdateWorklistRowResolvedRetiredMemberTests.StoredEventWithTheRetiredList_StillDeserialises_AndIsWrittenBackWithoutIt`. New file, Unit, kind R.
  - A hard-coded stored payload with `"blockedBy": ["QUAL-149"]` deserialises with every other member equal to its JSON.
  - It is written back with exactly the remaining member names.
  - It is red under `L-3` and `L-4`, and also red on the parent.
- **Audit fact.** `BackdateWorklistAuditMapperTests.RowResolved_DetailsHoldExactlyTheExpectedKeys_AndNoBlockList`. Unit, kind F.
  - The event is read from stored JSON that carries the retired list, so the fact never names the member and is red on the parent.
  - Under `L-4` it stays green. The mapper's own line is gone, and the docstring says so.
- **Confirmed deletions.** TASK-15092's four deleted mapper and serialization facts are deleted, as its report says.

**Clause 3 (column and CHECK gone)**
- **Column fact.** `BackdateWorklistS144SchemaTests.TheBlockStampColumn_IsGone_AndTheTableHoldsExactlyItsSixteenColumns`. Kind F, Docker, on `ApplyFullSchemaAsync`.
  - The `information_schema` count of the column is 0.
  - The column set equals the exact 16 columns.
  - This is the only file `BLOCK-CHECK` finds in `tests` (line 66).
- **Stampless fact.** `ResolvedRow_WithoutAnyStamp_IsAccepted_OnEveryVerb_IncludingHandledManually`. Kind F, Docker. A resolved row with no stamp is accepted on all three verbs. Red on the parent (the parent's CHECK refuses it).
- **Pairing fact.** `HalfResolvedRow_IsRefused_23514_ByThePairingCheck`. Kind R, Docker. Six half-resolved shapes are each refused 23514 by `hr_backdate_worklist_resolution_paired`, including a `resolution` without `resolved_at`.
- **Migration test.** `BackdateWorklistMigrationTests` (`:187`, `:219`) no longer sets the stamp. It is red on the parent, where its stampless UPDATE is refused.

## Re-pins and retirements (renames old → new)

**Retired**
- `WorklistResidualBlockTests` is retired as a whole class (`git rm`).
  - Its only remaining subject was "RECALCULATED on such a row is recorded", which fact 2b pins for every kind.
  - That covers WR1 (a theory of 3 cases) and WR2.
- `BackdateWorklistS144SchemaTests`:
  - `ResolvedRow_WithNullStamp_IsRefused_23514_OnEveryVerb` has no subject once the column is gone. Its pairing subject lives on in `HalfResolvedRow_IsRefused_23514_ByThePairingCheck`.
  - `OpenRow_WithAStamp_IsRefused_23514_NonEmptyAndEmpty` is retired for the same reason (the stamp is gone), also covered by the new pairing fact.

**Re-pinned**

| Old | New or kept | What it pins now |
|---|---|---|
| `…WithStamp_IsAccepted_NonEmptyAndEmpty` | `ResolvedRow_WithoutAnyStamp_IsAccepted_OnEveryVerb_IncludingHandledManually` | the verb widening, with no stamp |
| `ResolvedRow_UnknownVerb_IsRefused_23514_ByTheNamedVerbCheck` | kept | the verb CHECK; the stamp is dropped from the helper |
| `…TriggerOnFirstOfMonth_AsRecalculated_GlobalAdmin200_StampsEmptySet` | `…_GlobalAdmin200` | 200 and the event's exact members |
| `…AsHandledManually_Hr403_LocalAdmin403_GlobalAdmin200_StampsEmptyBlockSet` | `…_GlobalAdmin200` | the role gate; the wire row holds exactly 18 members |
| `Resolve_SettledYear_AsHandledManually_Hr200_StampsEmptySet` | `…_Hr200` | the answer's 5 members and the event's settled-year members |
| `Resolve_Recalculated_OnAMidWeekAgreementChangeRow_Succeeds_StampsAnEmptyBlockSet` | `…_Succeeds` | repository-level counterpart of fact 2b |
| `Resolve_HandledManually_OnAMidWeekAgreementChangeRow_StampsAnEmptyBlockSet` | `…_IsRecorded` | the same, for the other verb |
| `TransferBeforeExportedMonth_RowWithTransferTrigger_NoBlock` | `TransferBeforeExportedMonth_ListsTheMonthWithTheTransferTrigger` | the transfer's trigger row |
| `ConfigPublished_KnownAndDerivesNoBlock` | `ConfigPublished_IsAKnownKind` | R |
| `KnownKinds_AreExactlyTheTen_AndEachDerivesNoBlock` | `KnownKinds_AreExactlyTheTen_AndEachIsKnown` | R |

Fact details for the re-pins above:
- The mixed-role fact now asserts the DISMISSED event's exact members.
- The first-of-month fact runs RECALCULATED on a PROFILE_CHANGE row dated 1 April 2026.
- The transfer fact keeps its stored-row assertions and adds the row as `GET /api/hr/backdate-worklist` returns it (kind, month, trigger kind, date, event id). The remark `:81-85` and the unused `midWeek` are gone.
- `Resolve_VersionGuard_StaleThrows_…` keeps its name. It drops the block text and asserts the event's exact members instead.
- `WriteForExportedMonths_AppendOnOpenRow_…` is reworded as R. The remark that named the block is gone.
- `WriteForSettledYears_AppendOnOpenRow_…` needed no edit.
- The Unit derivation, serialization and `EmploymentWindowHandOffTests` edits are remarks only:
  - `BackdateWorklistDerivationTests`: the `recalcBlockedBy` bullet and the section header.
  - `BackdateWorklistSerializationTests`: the `BlockedBy` section remark.
  - `EmploymentWindowHandOffTests`: `:44` and the `AssertSingleTrigger` summary.
- `AssertSingleTrigger` keeps its kind, date and event-id assertions for all 10 callers.
- The retired mutation ids `MB-6p` and `M-4` are gone from the worklist tests. `15071-T/L-3` too. The dead `if (blocked)` branch went with the fact TASK-15092 deleted.
- New helper `tests/StatsTid.Tests.Regression/TestSupport/WorklistResolveShapes.cs` holds the exact member lists and one set-equality assertion. It treats `actorId`, `actorRole` and `correlationId` as optional on the event, because the request context decides them.

## W3-2 audit
All 29 deleted lines were `[A]`; none changed an expected value, name or date.
- **Whole facts.** Each had the removed member as its only subject. Nothing hollow remained.
- **Single lines.** Each fact keeps another subject:
  - `WorklistTriggerKindsTests` (`:42-44`, `:79`): kept, with `IsKnown` and the set of ten.
  - `TransferHandOffTests`: re-pinned as above.
  - `EmploymentWindowHandOffTests`: the shared helper keeps kind, date and event id.
  - `HrBackdateWorklistRepositoryTests` (`:283`, `:508`, `:843`, `:871`): the appended-trigger rows and the resolves they cover remain.

## Mutations (each at tip `5f7d3bb8`, a detached worktree, reverted afterwards)

| id | change | red facts |
|---|---|---|
| `L-1` | RECALCULATED refused in `ResolveAsync` for a row with an agreement-code trigger (`InvalidOperationException`) | `…GlobalAdmin200_OnARowCarryingEveryTriggerKind`, `…Hr403_LocalAdmin403_GlobalAdmin200_ForeignHrStillScope403` (the Global Admin leg), `Resolve_Recalculated_OnAMidWeekAgreementChangeRow_Succeeds`; 3 of 35 in Endpoint and Repository |
| `L-2` | `ResolutionBlockedBy` put back on the resolve answer | `Resolve_MissingIfMatch_428_…`, `Resolve_SettledYear_AsHandledManually_Hr200`, Unit `ResolveResponse_HoldsExactlyTheFiveMembers` |
| `L-3` | `UnmappedMemberHandling.Disallow` on the serializer options | retired-member fact and the audit fact |
| `L-4` | `BlockedBy` put back on the event | retired-member fact and `G1EventSerializerGoldenTests` serialize fact |
| `L-5` | `WorklistTriggerJson.Deserialize` refuses an unknown kind | `StoredTriggerOfAnUnknownKind_StillReads_AndStillResolves` |

Assertion failures observed:
- `L-1`: `Expected: OK`, `Actual: InternalServerError`.
- `L-2`: `Expected: ["employeeId", "resolution", "resolvedAt", "version", "worklistId"]`, `Actual: [..., "resolutionBlockedBy", ...]`.
- `L-3`: `JsonException: The JSON property 'blockedBy' could not be mapped…`.
- `L-4`: written-back names include `blockedBy`.
- `L-5`: GET returns 500.

## Local PostgreSQL evidence
Fresh mode, port 55660, with the shim never committed. The 7 classes are `BackdateWorklistMigrationTests`, `BackdateWorklistS144SchemaTests`, `BackdateWorklistEndpointTests`, `HrBackdateWorklistRepositoryTests`, `TransferHandOffTests`, `EmploymentWindowHandOffTests` and `PayInputsLockCensusTests`.

| Class | Tip | `08d4f3d7` (my tests on the parent's source) |
|---|---|---|
| `PayInputsLockCensusTests` | 34/0 | 34/0 |
| `HrBackdateWorklistRepositoryTests` | 22/0 | 19 pass, 3 red (the version-guard fact and the two mid-week facts, on event keys) |
| `EmploymentWindowHandOffTests` | 13/0 | 13/0 (R) |
| `BackdateWorklistEndpointTests` | 13/0 | 7 pass, 6 red (typed row, ladder, first-of-month, HANDLED_MANUALLY, mixed-role, settled-year) |
| `BackdateWorklistS144SchemaTests` | 4/0 | 2 pass, 2 red (column fact, stampless fact) |
| `BackdateWorklistMigrationTests` | 2/0 | 1 pass, 1 red |
| `TransferHandOffTests` | 2/0 | 2/0 (R) |
| **Total** | **90 / 0** | **78 pass, 12 red** |

Cleanup: databases dropped, the cluster stopped and its directory deleted, nothing on 55660. The probe worktree was removed and pruned. `git diff --check` was clean. I staged files explicitly each time, so the shim (`TestFixtures.cs`, `FlexLedgerHostHarness.cs`) is in no commit.

## Censuses
- **BLOCK-CHECK**
  - `src docker tools` prints nothing.
  - `tests` prints one line, `BackdateWorklistS144SchemaTests.cs:66` (the column-absence fact).
  - `frontend/src` has 33 lines in 5 files, all TASK-15075's: `useHrBackdateWorklist.ts`, `api-types.ts`, `WorklistList.tsx` and two test files.
- **Wide census** (`recalc[_-]?blocked|blocked_?by`, `tests`), after removing the expected payroll, `JsonAssertTests` and `S110` hits:
  - Two lines remain: the column fact, and the retired-member fact's literal `"blockedBy"` (plus one `blockedBy` line in the audit fact's stored JSON).
  - Before: 151 lines in 26 files. The 22 lines in 11 files expected and unchanged are untouched.
- **QUAL-209/149/150 remarks** in `Worklist`, `Migrations` and Unit `Worklist`: none left except the stored-JSON literals.
- **RETIRE-CHECK.** `tests` holds only allow-list entries 1, 2, 3 and 6. `src` holds only `LocalAgreementProfileMigrator.cs` (entry 4). The `frontend/src` hits are TASK-15075's, and the TASK-15072 retirement hits are not mine.

## Measured and gate results
- **Build.** `StatsTid.sln -m:2 --no-incremental`: 0 errors, 145 warnings, same as baseline. CA2100 is unchanged.
- **Unit.** 2486 run, all green. That is the 2481 baseline plus 5 added (the retired-member fact, 3 shape facts, 1 audit fact) and none retired. Both G1 facts are green.
- **DemoSeed.** 203 green.
- **Regression.** `Category!=Docker` 220 green.
- **Lock census.** 23 exclusive and 3 shared, unchanged.
- **GOLDEN-CHECK.** Against `d2f6382b`, only G1 changed. Against `ed79cd99`, G1 and G4 changed.
- **`src`, `docker`, `tools`, `frontend`, `docs`.** `git diff --stat d2f6382b HEAD` prints nothing.

## Brief contradictions
- **Fact 2b's "version 2"** (a claim about required behaviour, flagged above). Nine appends give version 9 and the resolve answers "10", so the fact asserts "9" and "10".
- **Fact 4's "F" for the audit row.** Building the event with the removed member's name cannot compile at the tip. I built it from stored JSON instead, which is red on the parent.
- **The ruling's G1 criterion.** Line 18's key set moves for a reason outside the code (see G1 above).

## Declared deviations
- **Fact 2b** carries `// S150 R-D91` labels. The WorklistResidualBlockTests class retirement was the brief's alternative, taken as ruled ("retire the class, or keep one fact renamed").
- **TransferHandOffTests** was done as R-D103 rules: renamed, and the GET row asserted as well.
- No other deviation. Every intentional change carries `// S150 R-D91:` or `R-D103`, or a docstring naming it.

## Not built / not checked
- Every Docker fact is CI-pending. The local runs are evidence, not CI.
- No full-suite local Docker run. I ran the 7 classes the brief names.
- The REGEN, the openapi and db-schema gates, smoke and e2e are not mine.
- `L-1` is keyed on the agreement-code trigger only. A refusal keyed on another kind would not trip it.

## Found, not fixed
- `BackdateWorklistRowResolved.cs:4-8` names two of the three verbs.
- `BackdateWorklistEndpoints.cs:41-42` omits the drift guard's 409.
- Both are the Orchestrator's, as R-D103 says.
- Line endings in the repo are mixed: Unit files are LF, Regression files are CRLF. My edit scripts preserved each file's ending.

## Shortcuts taken
None.
