TASK-15075-FIX-C1-REPORT

Items 1 to 4 are done and the gate is green, but the item 1 source change is not in my commit. The `test-qa` agent's commit `586e8302` carries it. I staged `WorklistList.tsx` for safe mutation restores, and their `git commit` swept it in. My commit `8a52afd9` holds only the three test files. The branch is correct at the tip. Commit attribution is the only thing off, and it is for you to note at the merge. I did not rewrite history.

**Item 1: the two 409 notices survive the reload**
- **Chosen:** a toast (`variant: 'error'`), the same channel as the success path. Both 409 answers now go to it in `WorklistList.tsx` (about `:248-262`). The title is the existing sentence in each case, so no new Danish string.
- **Why a toast:** the reload lists open rows only, so a row notice vanishes with its row. A toast needs no new state and nothing to clear. A list-level alert would have needed state and a dismissal.
- **Left alone:** the 412, 403 and 428 notices still hang on the row. Those rows survive the reload.
- **Tests:** the two 409 tests in `WorklistList.test.tsx` are rewritten through a new `submit409` helper. The reload returns an empty list. Each test asserts all of these:
  - the toast was called once, with the exact title for its arm;
  - the list shows the empty state;
  - no row notice exists;
  - there were exactly three fetches (GET, resolve POST, reload).
- **Mutations** (`VITEST_FS_MODULE_CACHE=false`; each restored; none committed):

| Mutation | Result |
|---|---|
| M-1: drift arm back on the row | The drift test is red: `expected "vi.fn()" to be called 1 times, but got 0 times`. |
| M-2: already-resolved arm back on the row | The already-resolved test is red, with the same assertion. |
| L-4: drift check always false | One test red (the drift test gets the "already resolved" title). |
| L-5: drift check always true | One test red (the other arm gets the drift title). |

**Item 2: `AgreementConfigEditor.test.tsx:177-179`**
- The remark and title now say the test pins the editor's current send set. They name `status`, which the API request lacks, and the five omitted compliance members (OQ-FS-1, not fixed here).
- The title is now "the save request carries the editor's current members and none of the retired week-based settings". The assertions are unchanged.

**Item 3: `AgreementConfigEditor.labels.test.tsx:1-3`**
- The comment now says 20 untied labels and nine checkboxes, 29 rows in all. Comment only.

**Item 4**
- `WorklistList.test.tsx` (about `:328`): I removed the `queryByTestId('worklist-blocked-wl-1')).toBeNull()` assertion. It named a test id that no longer exists, so it could never fail. The test's own subject is that a Global Admin can mark an EXPORTED_MONTH row Recalculated, and its `mark-recalculated` and `recalc-card` assertions already cover that. I also reworded its title to "…and sees the instruction card".
- `WorklistList.tsx:130`: I removed the stale `api-types.ts:5195-5223` line reference. The remark now names the file only.

**Vitest**
- Base 1677, +0 added, −0 retired = 1677 in 125 files. The two 409 tests were rewritten in place.

**Gate**
- `tsc --noEmit`, `npm run lint`, `npm run typecheck:e2e` and `npm run build` each exit 0.
- `npx vitest run`: 1677 passed in 125 files.
- `git diff --stat f961a193 HEAD -- . ':!frontend/src'` is not empty. It shows only the `test-qa` agent's two `tests/` files, which were not mine. My own edits are all under `frontend/src`.
