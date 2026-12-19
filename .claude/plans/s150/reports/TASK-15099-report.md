TASK-15099-REPORT

**Commit:** `286bd1de` on `worktree-agent-a768b0f93663844a3`. Nothing was merged.

## First action
- HEAD was `970834b6`, the REGEN commit. `git merge-base HEAD master` printed `d234da6d`.
- `git diff --stat d234da6d HEAD -- frontend` printed nothing.
- `git diff master HEAD -- frontend/package.json frontend/package-lock.json` was empty.
- The `node_modules` junction is in place (PowerShell). I ran no `npm install`.
- The lines the brief cites had not moved: `isNew` at 136, `isReadOnly` at 157, the two inputs at 456 and 460, and the remark at 177-179.
- `AgreementConfigSaveKeepsMembersTests` exists at `tests/StatsTid.Tests.Regression/Config/AgreementConfigSaveKeepsMembersTests.cs:167`.

## What changed
- **`frontend/src/pages/admin/AgreementConfigEditor.tsx`, lines 456 and 460.** `readOnly={isReadOnly}` became `readOnly={!isNew}` on "Overenskomstkode" and "OK-version".
  - I chose `readOnly`, not `disabled`. The editor uses `disabled` only for selects and checkboxes. A read-only input keeps its label and its place in the tab order, and screen readers announce it as read-only.
  - No hint text and no CSS change (R-D109 ruling 2; `.input:read-only` already greys the field).
  - Published configurations stay read-only throughout.
- **`frontend/src/lib/api-types.ts`**, by `npm run gen:api` only. A published configuration is still read-only through the unchanged `isReadOnly` on every other field. See the diff below.
- **`frontend/src/pages/admin/__tests__/AgreementConfigEditor.test.tsx`, lines 177-181.** The remark is replaced.
- **New file `AgreementConfigEditor.keyFields.test.tsx`**, with the two tests below.

## `api-types.ts` diff by schema
Exactly two schemas moved, and nothing else.
- **`AgreementConfigEndpoints.AgreementConfigRequest`:** `maxDailyHours`, `minimumRestHours`, `restPeriodDerogationAllowed`, `weeklyMaxHoursReferencePeriod` and `voluntaryUnsocialHoursAllowed` went from `?: T` to `?: T | null`. The two response records and `description` did not move.
- **`ConfigEndpoints.AbsenceTypeVisibilityRequest`:** `isHidden?: boolean` became `isHidden: boolean`.

## The remark
Before (`:177-179`):
```
// S150 TASK-15075 (F, 15075/L-1): pins the editor's CURRENT send set, no more: the week-based settings are
// not in it. It is not the API request's member list: the set includes `status`, which the request does not
// have, and omits the five compliance members (a known defect, OQ-FS-1, not fixed here).
```
After:
```
// S150 TASK-15075 (F, 15075/L-1): none of the retired week-based settings is in the send set.
// Pins the editor's send set. It is not the API request's member list: it includes status, which the
// request does not have, and leaves out the five compliance members. Leaving them out is what keeps
// them: the server keeps every member a save does not carry (QUAL-294). A form that sent them with
// defaults would reset them. The server side is pinned by AgreementConfigSaveKeepsMembersTests.
```
T98-11's text is word for word, rewrapped at the file's comment width. The test's title and assertions are unchanged.

## The tests
- **`existing draft: the agreement-code and OK-version inputs are read-only, focusable and labelled`** (kind F).
  - For each input it checks that `readOnly` is true and `disabled` is false.
  - It then clicks the input and checks it takes focus.
  - Finally it types with `userEvent` and checks the value is still `AC` or `OK24`.
  - It does not use `fireEvent.change`.
- **`new configuration: the agreement-code and OK-version inputs are editable`** (kind R). On the `new` route it checks that `readOnly` is false and typing changes the value.

## Mutations
`VITEST_FS_MODULE_CACHE=false`. Each mutation was restored afterward and none was committed.

| Mutation | Change | Red |
|---|---|---|
| L-1 | agreement-code input back to `readOnly={isReadOnly}` | existing-draft test: `Overenskomstkode is read-only: expected false to be true` |
| L-2 | OK-version input back to `readOnly={isReadOnly}` | existing-draft test: `OK-version is read-only: expected false to be true` |
| L-3 | both inputs always `readOnly` | new-configuration test: `Overenskomstkode is editable: expected true to be false` |

## Measured
- **Vitest:** base 1677 (measured at `970834b6` before I edited). At the tip it is 1679 passed in 126 files: 1677 + 2 added − 0 retired. The two added are the two tests named above.
- **Frontend gate:** `tsc --noEmit`, `npm run lint`, `npm run typecheck:e2e` and `npm run build` all exit 0 (status read from each command run on its own, no pipe).
- **Diff check:** `git diff --stat 970834b6 HEAD -- src tests docs docker tools` prints nothing. `git diff --check` is clean apart from CRLF warnings on the working copy. Under `frontend/` only the four files above changed.
- **Census one (labels and ids, tracked files):** 7 lines. Those are the editor's inputs and labels, the labels test's two rows, and `EntitlementConfigEditor.test.tsx:168`. All are expected and unchanged. The new test file is untracked until committed, and the commit adds it.
- **Census two (`readOnly={isReadOnly}` in the editor):** 17 now, down from 19.

## Brief contradictions
None.

## Declared deviations
- **The remark's label line.** R-D109 ruling 1 says to keep `// S150 TASK-15075 (F, 15075/L-1)` as its first line. I shortened its tail to "none of the retired week-based settings is in the send set", because the old tail duplicated T98-11's text and was partly false.
- **All three of R-D109's rulings were built as given:** the label line, no hint on the locked fields, and the new test file.

## Not built / not checked
- No hint sentence on the locked fields (ruled).
- I did not run the e2e suite, which is CI-only. `lazy-routes.spec.ts:69` only loads the `new` route.

## Found, not fixed
Nothing.

## Shortcuts taken
None.
