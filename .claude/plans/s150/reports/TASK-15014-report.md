TASK-15014-REPORT

HR can now schedule HR-facts changes in the future and cancel or replace them before they start. An administrator can cancel a customary day that has not started. The worklist has its two new reasons. Everything is committed as 3354da59 on `s150-15014`. Nothing is merged or pushed. The full vitest run was 123 files and 1451 tests, all passing, against a wave-0 baseline of 1437.

## In plain words
- **HR facts:** future dates are accepted. When the open row is scheduled, the section shows "Planlagt ændring fra {dato}" with "Erstat planlagt ændring" and "Annullér planlagt ændring".
- **Refusal naming the scheduled row:** a save dated before the scheduled start is blocked on the form, in Danish. If the server refuses it (a race), the screen re-reads the facts so the scheduled row appears.
- **Replace always sends its date:** the replace form requires a usable date, and a vitest fact pins that the request body carries `effectiveFrom`.
- **Customary days:**
  - "Annullér" shows only when `valid_from` is after today.
  - A voided day stays listed as "Annulleret" with no buttons.
  - "Efter anmodning" is gone from the editor.
- **Worklist:** `CUSTOMARY_DAY_CHANGE` reads "Kutymefridag-ændring" and `HR_FACTS_CHANGE` reads "Ændring af HR-oplysninger". The trigger key `${t.eventId}-${i}` is unchanged.

## First action
- Branch `s150-15014` was created from 18eec06b (REGEN).
- The `frontend\node_modules` junction points at the main checkout's copy, made with PowerShell.
- `npm run gen:api` added 120 lines to `api-types.ts`: the three new paths, `status` on the customs response, and `liveFactsId` on the HR-facts GET.

## What changed
- `frontend/src/pages/admin/editPerson/HrFactsSection.tsx` has its own note, not the shared `D6_NOTE`. The stale source remark at lines 6-7 is corrected.
- `frontend/src/components/config/CustomaryDaysEditor.tsx` takes today from `useCalendarToday()`.
- `frontend/src/pages/admin/opfoelgning/WorklistList.tsx` has the two labels.
- Tests changed in the three matching test files, plus one line-level fixup in `api-typed-overloads.test.ts` (see Declared deviations).
- `frontend/src/lib/api-types.ts` is regenerated, never hand-edited.

## HR-facts behaviour
- **409 handling:** a 409 now counts as organisation drift only when its message is exactly the drift message. The two void/replace 409s and the 404 "HR facts row not found" have their own Danish text and trigger a re-read. Any other 409 gets the generic "Værdien kunne ikke gemmes."
- **Started row:** a note explains why void and replace are not offered.
- **Server codes in Danish:** `BEFORE_SCHEDULED_ROW`, `NOT_AFTER_PREVIOUS_ROW` and `DATE_OUT_OF_RANGE`. The last one is ready for TASK-15012's cycle 2.

## Danish copy
Every new string, in full, is in the file report under "Danish copy". The ones you will most want to check:
- **HR-facts note:** "Gemmes nu. Et skift i omfattet af flexordningen deler lønmåneden og gemmes i hver måneds opgørelse, men ændrer endnu ikke noget beløb."
- **Scheduled-row refusal:** "Der er en planlagt ændring fra {d}. Annullér eller erstat den først, eller vælg en dato fra {d}."
- **Customs "already started":** "Dagen er allerede trådt i kraft og kan ikke annulleres. Brug Afslut i stedet."
- **Reinstate `NOT_SUPPORTED`:** "Tildelingen "efter anmodning" understøttes ikke endnu, så dagen kan ikke genindføres. Book i stedet orlov med løn." It shows as a message on the row's dialog.

## Mutations
Run with `VITEST_FS_MODULE_CACHE=false`, edit, run, revert, in my own worktree.

| Mutation | Change | Red fact |
|---|---|---|
| `15014/L-1` | replace body sent without `effectiveFrom` | `PersonDrawer.hrFacts` (s3) |
| `15014/L-2` | any 409 read as organisation drift | `PersonDrawer.hrFacts` (s5) |
| `15014/L-3` | `ON_REQUEST` back in the mode options | "offers only Gives til alle" |
| `15014/L-4` | void offered regardless of `valid_from` | "offers Annullér only for a row whose valid_from is after today" |

- **L-1 assertion failure:** expected `{ effectiveFrom: '2026-12-01', …(2) }`, received `{ overtimeRegime: 'OVERTIME', …(1) }`.
- **L-3 assertion failure:** expected `[ 'GIVEN_TO_ALL' ]`, received `[ 'GIVEN_TO_ALL', 'ON_REQUEST' ]`.
- **Not mutated:** (a1), (s1), (s3b), (s4), (s6), (s7), the worklist label fact, the voided-row fact and the NOT_SUPPORTED fact. These are written against the old behaviour but not proved by a mutation.

## Measured
- **Count:** 123 files, 1451 tests, all passing. That is 14 new: customs editor 5, worklist 1, HR facts 8 (s1, s2, s3, s3b, s4, s5, s6, s7).
- **Changed existing facts:**
  - (a1) was rewritten, since a future date is now accepted and the PUT carries it.
  - (1), (5) and (5b) have updated note and helper text.
  - Fixtures gained `liveFactsId`.

## Brief contradictions
None material. `npm run lint` lints a fixed file list that includes none of my files, so its exit 0 says nothing about this work.

## Declared deviations
- **Extra test file edit:** I added three lines to `frontend/src/lib/__tests__/api-typed-overloads.test.ts`, which is outside the authorized files. It pins the typed POST path union exactly, so `tsc --noEmit` failed after `gen:api` without them. They are the customs void, HR-facts void and HR-facts replace paths.
- **`ON_REQUEST` display:** a row with that value would show "—" in the Tildeling column. R-D9 says none can exist, so I kept no display label.

## Not built / not checked
- **No confirm step:** neither "Annullér" button asks first. Both are re-enterable.
- **Scheduled row's values:** only its start date is shown, because the GET at today serves the covering active row.
- **Date ceiling:** 9999-12-31 is not blocked locally. The server's `DATE_OUT_OF_RANGE` text shows if it answers.
- **Note scope:** the HR-facts note covers only the flex half, which is all the brief established. The owner may want a sentence on the regime's calculation use.
- **E2E:** Playwright is CI-only and was not run.
- **Mid-task addition:** TASK-15012 cycle 2's regenerated `openapi.json` has not been merged in.

## Found, not fixed
Nothing found.

## Shortcuts taken
None.

## Gate results
- `npm run gen:api` ran; `api-types.ts` +120 lines.
- `npx tsc --noEmit`, `npm run lint`, `npm run typecheck:e2e` and `npm run build` each exited 0.
- `npx vitest run`: 123 files, 1451/1451.
- `git diff --stat 18eec06b HEAD -- src tests docs` is empty.

## Files
The full report is at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15014-report.md`. Its Danish copy and mutation sections are more detailed than this reply.

Changed files, all under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-adcd2e607b24e06ca\frontend\src`:
- `pages\admin\editPerson\HrFactsSection.tsx`
- `components\config\CustomaryDaysEditor.tsx`
- `pages\admin\opfoelgning\WorklistList.tsx`
- `pages\admin\enhedsspor\__tests__\PersonDrawer.hrFacts.test.tsx`
- `components\config\__tests__\CustomaryDaysEditor.test.tsx`
- `pages\admin\opfoelgning\__tests__\WorklistList.test.tsx`
- `lib\__tests__\api-typed-overloads.test.ts`
- `lib\api-types.ts`