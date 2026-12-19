TASK-15075-REPORT

**In short.** The screens no longer send, show or ask for the retired week-based settings or HR's "recalculation blocked" mechanism. The resolve's two 409 answers are now told apart. The tip is `f961a193`, two commits on the field stack's branch on top of the REGEN (`3a97c1d0`). Nothing was merged. The vitest total is 1677 against a base of 1679.

## First action
- **Base:** HEAD was `3a97c1d0`. `merge-base HEAD master` is `ed79cd99`.
- **`node_modules`:** I linked it with a PowerShell junction and ran no `npm install`. `package.json` and `package-lock.json` are unchanged against master.
- **Moved lines:** the brief's `frontend` line references held, except where noted:
  - `WorklistList.tsx`: the `PRIOR_MONTH_REOPENED` arm is at `:104`; the block code is at `:47-55`, `:116-132`, `:176-187` and `:275-290`.
  - `useHrBackdateWorklist.ts:9-12`, `:53-55`: as ruled.
- **Commits:** `e49b6abf` and `f961a193`.

## `api-types.ts` (by `npm run gen:api`, 28 deletions and no additions)
Only the ruled members are gone:

| Schema | Members gone |
|---|---|
| `AgreementConfigResponse` | `normPeriodWeeks`, `overtimeThreshold50`, `overtimeThreshold100` |
| `AgreementConfigWithEntitlementsResponse` | the same three |
| `AgreementConfigEndpoints.AgreementConfigRequest` | the same three |
| `PositionOverrideResponse` | `normPeriodWeeks` |
| `CreatePositionOverrideRequest` | `normPeriodWeeks` |
| `UpdatePositionOverrideRequest` | `normPeriodWeeks` |
| `BackdateWorklistTriggerDto` | `recalcBlockedBy` |
| `BackdateWorklistRow` | `recalcBlockedBy`, `resolutionBlockedBy` |
| `BackdateWorklistResolveResponse` | `resolutionBlockedBy` |

## What changed
- **`AgreementConfigEditor.tsx`:**
  - The form defaults and `configToForm` lose the three members.
  - The "Normperiode (uger)" field and the two "Overarbejdsgraense" fields are gone.
  - "Normtid" keeps two fields. "Overarbejde" keeps its two checkboxes.
- **`PositionOverrideManagement.tsx`:**
  - The form type and defaults, the create and update mappings, the edit start value, the create input, the `<th>` and the cell with its edit input are all gone.
  - The weekly-norm input stays.
  - No orphan `<label>`. Header and cell counts match.
- **`ProfileEditor.tsx`:** three `READ_ONLY_FIELDS` rows removed.
- **`types.ts`:** the dead `WeeklyCalculationResult` is deleted (W3-19).
- **`nearestMondayOffer.ts:4`:** the comment now says "when the weekly norm changes".
- **`useHrBackdateWorklist.ts`:** comments only, now naming the two 409s.
- **`WorklistList.tsx`:**
  - Removed: the `PRIOR_MONTH_REOPENED` arm, `blockReasonLabel`, `blockReasonText`, `recalcBlockedIds`, the `blocked` constant and its uses, the blocked `Alert`, the blocked branch of the 409 handler, and the header remark.
  - `canMarkRecalculated` is now `isSettledYear || isGlobalAdmin`, and the card and hint lose `!blocked`.
  - "Håndteret manuelt" is unchanged.

### The two 409 arms
- **Drift arm:** a body whose `error` equals the server's organisation-drift sentence exactly (`DRIFT_ERROR`, a local constant naming `OrgScopeValidator.OrganisationDriftReason`) shows "Medarbejderen er flyttet til en anden institution i mellemtiden. Genindlæs siden." and reloads. This is the one string I added, copied verbatim from `HrFactsSection.tsx:505`.
- **Already-resolved arm:** every other 409 still shows "Sagen er allerede løst af en anden. Listen genindlæses." and reloads.
- **Where the check reads:** `result.body.error`, not `result.error`. For `apiFetchWithEtag`, `result.error` is the raw JSON text, so `HrFactsSection`'s `error === DRIFT_ERROR` pattern would never match here.

## Tests, one by one

**Deleted lines.** These only built a fixture or a verbatim body, so I deleted them. A bare deletion cannot carry the `// S150 TASK-15075:` label, so those lines are unlabelled:
- `ProfileEditor.test` (3), `configTypedWire.test` (8: the fixture and the request bodies), `AgreementConfigEditor.test` (3), `PositionOverrideManagement.localAdminReadOnly.test` (1), `PositionOverrideManagement.test` (2).
- `agreementConfigFixture` (3), `configEditors.fu1`, `fu2`, `fu3`, `fu4` and `nearestMondayOffer` (1 each).
- `OpfoelgningPage.test` fixture: the `recalcBlockedBy` members.

**Re-pinned**
- `AgreementConfigEditor.labels.test`:
  - Three rows removed. The field count goes 32 → 29, and the "24 untied" header comment becomes 21.
  - I took 21 from the author's own count minus the three removed. I did not recount the original 24, which the actual rows put nearer 23.
- `WorklistList.test`:
  - "a blocked EXPORTED_MONTH row for a non-Global-Admin HR actor offers only Dismiss" becomes "an EXPORTED_MONTH row for …". Its assertions are unchanged.
  - The role matrix drops its `blocked` column.
  - `resolveWith`'s POST body loses `resolutionBlockedBy`.
  - The already-resolved 409 test now asserts `not.toContain('flyttet')` and a reload.

**Retired**
- "PRIOR_MONTH_REOPENED renders the Danish label". The arm is gone. It is replaced by the unlabelled-kind test below.
- "recalcBlockedBy non-empty renders the blocked notice…". Its subject was the mechanism (R-D91).
- "the blocked notice explains the one remaining reason". Same reason.
- Two matrix cases: GlobalAdmin and LocalHR on EXPORTED_MONTH with `blocked=true`. The unblocked twins stay.
- Two "409 worklist-recalc-blocked" tests. Same reason.
- Every role-gate 403 assertion is kept.

**Added**

| Test | What it pins |
|---|---|
| "a trigger kind with no Danish label renders as the raw kind" | The default arm of the trigger-kind label. |
| "a Global Admin CAN mark an EXPORTED_MONTH row Recalculated, and no blocked notice is shown" | The Recalculated verb is gated by role and kind alone. |
| "the save request carries exactly the members the API still has" | `AgreementConfigEditor.test`, an exact key list. |
| "lists no norm-period column, and every row has one cell per header" | `PositionOverrideManagement.test`. |
| "409 organisation drift (SEC-062, the exact sentence)…" | The drift arm. |

The save-request test lists the editor's current keys, not the generated request's full member list. A test that spelled the retired names would hit RETIRE-CHECK, which also reads identifiers and strings (W3-12). That is why the pin uses an exact list of the keys still sent.

## Mutations
Each run used `VITEST_FS_MODULE_CACHE=false`, was patched in the worktree, and was restored with `git checkout --`. None was committed. `git status` was clean afterwards.

| Mutation | Change | Red |
|---|---|---|
| 15075/L-1 | `configToForm` sends `normPeriodWeeks: 1` | "the save request carries exactly the members the API still has" (`Received … "normPeriodWeeks"`) |
| 15075/L-2 | `<th>Normperiode (uger)</th>` back in the list | the column test (`expected true to be false`) |
| 15075/L-3 | a block gate is back on `canMarkRecalculated` | four failures: the two Recalculated-gate tests and both 409 tests |
| 15075/L-4 | the drift check always false (drift shown as already resolved) | the drift test: `expected 'Sagen er allerede løst af en anden. L…' to be 'Medarbejderen er flyttet til en anden…'` |
| 15075/L-5 | the drift check always true | the already-resolved test: `expected 'Medarbejderen er flyttet…' to contain 'allerede løst af en anden'` |

L-3 is an honest simulation, not a fixture carrying a block member. No fixture can carry one now, because the member is gone from the types. A fixture with it would also reintroduce the retired names to the census.

## Measured
- **Vitest at the base:** 1679 passed in 125 files.
- **Vitest at the tip:** 1677 passed in 125 files. That is 1679 − 7 retired + 5 added.
- **Retired (7):** the reopened label, the Global Admin blocked-notice test, the "notice explains" test, the two matrix cases and the two blocked-409 tests.
- **Added (5):** the unlabelled kind, the Global Admin Recalculated test, the save-request test, the column test and the drift test.

## Censuses
- **Retired terms and Danish labels** (`norm_?period_?weeks|overtime_?threshold|PRIOR_MONTH_REOPENED|PriorMonthReopened|Normperiode|Overarbejdsgr|WeeklyCalculationResult`, over `frontend`):
  - Before: 67 lines in 18 files (`api-types.ts` 12, class (c) generated), plus 11 label lines and 1 `types.ts` line.
  - After: nothing.
  - `api-types.ts` lost its 12 lines through `npm run gen:api`.
  - Authorized edits: the 16 files plus `WorklistList.tsx` and its test.
- **Block census** (`recalc[_-]?blocked|blocked_?by|blokeret|blockReason|QUAL-209`):
  - Before: 60 lines in 6 files.
  - After: only `EffectiveDatePicker.test.tsx:15` (`blockedReason="Blokeret."`), the date picker's own prop. It is expected, unchanged, and not mine.
- **BLOCK-CHECK on `frontend/src`:** nothing.

## Gate
- `npx tsc --noEmit`, `npm run lint`, `npm run typecheck:e2e` and `npm run build` each exit 0. I read the exit status from the unpiped command.
- `npx vitest run`: 125 files, 1677 tests, all passed.
- `git diff --stat 3a97c1d0 HEAD -- src tests docs docker tools` prints nothing.
- The whole diff is 22 files, all under `frontend/src`.

## Brief contradictions
- **Contract 1:** it lists `api-types.ts` line numbers at master. At the base they differ, and the diff above is by schema.
- **Brief item 5:** it lists `blockReasonText` in the worklist's remarks. It is also used in the 409 branch and the row notice; both uses are removed.
- **The labels test comment:** it counts 24 untied labels, but the file holds 23 `ac-` rows.

## Declared deviations
None. The unlabelled-kind test and the "Global Admin CAN mark Recalculated" test are additions beyond the brief's retire-only wording. Both keep the "never hollow by deletion" rule.

## Not built / not checked
- **No client-side refusal of an override that sets no weekly norm:** the server accepts it as "inherit". R-D88 "Told, not asked" 8.
- **e2e and Playwright runs:** CI-only. I ran `typecheck:e2e` only.
- **Manual screen check:** none. This VM has no running Docker or backend.
- **No test for the retired reopened kind:** a stored row of that kind would render as the raw kind through the default arm, which the unlabelled-kind test pins. The kind's name is kept out of the tests so RETIRE-CHECK stays clean.

## Found, not fixed
- `AgreementConfigEditor.tsx` (`handleSave`, about `:289`): the editor PUTs its whole form object. That sends `status`, which is not a member of the generated `AgreementConfigRequest`, and omits the request's compliance members (`maxDailyHours`, `minimumRestHours`, and so on). This predates my change. My exact-key test records the current send set. I did not verify that the server tolerates the omission.

## Shortcuts taken
None.

## `docs` sentences my change makes false (for the merge)
- `docs/FRONTEND.md:188` ("replaced entirely by a blocked notice"), as already noted. Also re-read the worklist, agreement-editor and override-page rows of FRONTEND.md for "Normperiode" or the thresholds. I did not open them (docs are Orchestrator-only).
- The worklist items from W3c-17: HRP-001, HRP-003, QUAL-165, QUAL-149, QUAL-150, `ROADMAP.md:702` and PAT-026's example.

## Files
All under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-ab57b9dcce2c36a1a\frontend\src`:
- `pages/admin/opfoelgning/WorklistList.tsx` and `__tests__/WorklistList.test.tsx`
- `pages/admin/AgreementConfigEditor.tsx`, `PositionOverrideManagement.tsx`, `nearestMondayOffer.ts`
- `components/config/ProfileEditor.tsx`
- `hooks/useHrBackdateWorklist.ts`
- `lib/api-types.ts` (generated)
- `types.ts`
- the 12 test and fixture files listed above

My scratch scripts are in `C:\Users\b200895\AppData\Local\Temp\claude\s\735570340163\scratchpad\t15075\`.
