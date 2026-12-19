TASK-15014-REPORT

## In plain words
HR can now record a change to a person's HR facts (overtime regime, flex membership) with a date in the future. Until it starts, HR can cancel it or replace it. If HR tries to save a change dated before an already scheduled one, the screen names the scheduled change and says to cancel or replace it first. An administrator can cancel a customary day that has not started; the "efter anmodning" option is gone from the editor, and a cancelled day stays in the list as history with no buttons. HR's follow-up list shows two new reasons with Danish labels. HR-facts note rewritten: a flex-membership change now cuts the payroll month; no amount changes yet.

## First action
Branch s150-15014 from 18eec06b (S150 REGEN; below it ca0604f5, 332f2a16). Junction frontend\node_modules -> main checkout's frontend\node_modules (PowerShell New-Item -ItemType Junction). `npm run gen:api`: api-types.ts +120 lines (customs void path, HR-facts void and replace paths, `status` on the customs response, `liveFactsId` on the GET). Commit 3354da59 on s150-15014; not merged or pushed.

## What changed
- frontend/src/pages/admin/editPerson/HrFactsSection.tsx: header comment (lines 1-12) corrected; own note HR_FACTS_NOTE; Danish copy for the new codes; `run('save'|'replace'|'void')` replaces `save`; `showFailure` (400 fields, 409 by message, 412, 403, 404); scheduled panel, started note, replace mode.
- frontend/src/components/config/CustomaryDaysEditor.tsx: `voidRow`, "Annullér" button, "Annulleret" mark, voided rows ignored by overlap/reinstate logic, ON_REQUEST removed from MODE_OPTIONS, NOT_SUPPORTED text, 409 texts by message. Reads today from `useCalendarToday()`.
- frontend/src/pages/admin/opfoelgning/WorklistList.tsx: two labels in `triggerKindLabel`.
- Tests: PersonDrawer.hrFacts.test.tsx, CustomaryDaysEditor.test.tsx, WorklistList.test.tsx.
- frontend/src/lib/api-types.ts: generated.
- frontend/src/lib/__tests__/api-typed-overloads.test.ts (NOT in the authorized list): three lines added to the pinned `TypedPathIn<paths,'post'>` union (customs void, HR-facts void, HR-facts replace). Without them `tsc --noEmit` is red after gen:api. See Declared deviations.

## The HR-facts form
- Date rule: any real day not before the open row's start. The "not after today" check and its code text are gone. The helper text says the date may lie in the future.
- Scheduled = open row's `liveEffectiveFrom` after today and `liveFactsId` present. Then a panel "Planlagt ændring fra {date}" offers "Erstat planlagt ændring" and "Annullér planlagt ændring". A started open row shows a note saying why neither is offered; a seeded row shows nothing.
- Void: POST .../{factsId}/void, If-Match from `liveVersion`, no body; success -> re-read (no body parsed, so a 204 without ETag is handled by the re-read's own version/none).
- Replace: "Erstat" switches the form to replace mode, prefilled with the scheduled start; the Save button reads "Gem erstatning" and POSTs .../replace with If-Match and the body **always including `effectiveFrom`** (the date input must be a usable date or Save is disabled). "Fortryd erstatning" leaves the mode. In replace mode the local "not before the row" check is off (server judges NOT_AFTER_PREVIOUS_ROW).
- Scheduled-row refusal: locally, a date before the scheduled start shows BEFORE_SCHEDULED_ROW text on the date and disables Save; from the server (race), the 400 re-reads the facts so the panel appears, and the same text shows on the date.
- 409 branch: version conflicts (412, or 409 with currentVersion) reload with "changed"; drift only when the message is exactly the drift message; the two void/replace 409s and the 404 "HR facts row not found" have their own texts and reload; any other 409 gets the generic text.

## The customs editor
- "Annullér" shows for a non-voided row whose `validFrom` is after today (server-confirmed Copenhagen day), no body. Started rows get no button; if the server still answers "already started" the text points to Afslut.
- Voided rows (`status === 'VOIDED'`): listed with "Annulleret", no buttons; ignored for the duplicate hint and reinstate bounds.
- Mode options left: "Gives til alle" only.
- Reinstate's 400 NOT_SUPPORTED (field PaidMode) shows as a message on the row's dialog.

## The worklist
Labels added; trigger key `${t.eventId}-${i}` untouched (new test uses two lines with the same eventId).

## Danish copy (every new string)
HR facts:
- HR_FACTS_NOTE: "Gemmes nu. Et skift i omfattet af flexordningen deler lønmåneden og gemmes i hver måneds opgørelse, men ændrer endnu ikke noget beløb."
- Date helper: "Dagens dato er forvalgt. Datoen kan ligge frem i tiden." / "...Datoen kan ligge frem i tiden, men ikke før {d}, hvor den nuværende|den planlagte registrering begynder." / replace: "Angiv den dato, den nye registrering gælder fra."
- BEFORE_SCHEDULED_ROW: "Der er en planlagt ændring fra {d}. Annullér eller erstat den først, eller vælg en dato fra {d}."
- NOT_AFTER_PREVIOUS_ROW: "Datoen skal ligge efter den foregående registrering og kan tidligst være {d}."
- DATE_OUT_OF_RANGE: "Datoen ligger uden for det tilladte interval."
- Panel: "Planlagt ændring fra {d}"; buttons "Erstat planlagt ændring", "Annullér planlagt ændring", "Fortryd erstatning", "Gem erstatning".
- Started note: "Den nuværende registrering er trådt i kraft og kan ikke annulleres eller erstattes. Gem en ny registrering fra en senere dato."
- Success: "Den planlagte ændring er annulleret." / "Den planlagte ændring er erstattet."
- 409 only-open: "Kun den åbne registrering kan annulleres eller erstattes. Oplysningerne er indlæst igen."
- 409 started: "Registreringen er allerede trådt i kraft og kan ikke annulleres eller erstattes. Oplysningerne er indlæst igen."
- 404 row: "Registreringen findes ikke længere. Oplysningerne er indlæst igen."
Customs:
- Button "Annullér"; mark "Annulleret"; success "Dagen er annulleret."
- 409 started: "Dagen er allerede trådt i kraft og kan ikke annulleres. Brug Afslut i stedet."
- 409 voided: "Dagen er allerede annulleret. Genindlæs siden."
- NOT_SUPPORTED: "Tildelingen "efter anmodning" understøttes ikke endnu, så dagen kan ikke genindføres. Book i stedet orlov med løn."
Worklist: CUSTOMARY_DAY_CHANGE "Kutymefridag-ændring"; HR_FACTS_CHANGE "Ændring af HR-oplysninger".

## Mutations (VITEST_FS_MODULE_CACHE=false, edit/run/revert in my worktree)
- 15014/L-1: replace body sent without `effectiveFrom`. Red: PersonDrawer.hrFacts (s3): "AssertionError: expected { overtimeRegime: 'OVERTIME', …(1) } to deeply equal { effectiveFrom: '2026-12-01', …(2) }".
- 15014/L-2: any 409 read as organisation drift. Red: (s5): "Unable to find an element with the text: Registreringen er allerede trådt i kraft og kan ikke annulleres eller erstattes...".
- 15014/L-3: ON_REQUEST back in MODE_OPTIONS. Red: "offers only 'Gives til alle'": "expected [ 'GIVEN_TO_ALL', 'ON_REQUEST' ] to deeply equal [ 'GIVEN_TO_ALL' ]".
- 15014/L-4: void offered regardless of valid_from vs today. Red: "offers Annullér only for a row whose valid_from is after today, and posts the void without a body" (the started row got a button).
Not mutated: (a1), (s1), (s3b), (s4), (s6), (s7), worklist label fact, voided-row fact, NOT_SUPPORTED fact (written F against the old behaviour; not proved by mutation).

## Measured
Full vitest: 123 files, 1451 tests passed (baseline 1437; +14). New: editor 5 (offers only "Gives til alle"; Annullér only after today + posts void without body; voided row as history and no overlap; started/voided 409 texts; reinstate NOT_SUPPORTED), worklist 1 (two Danish labels, same eventId twice), hr-facts 8 (s1, s2, s3, s3b, s4, s5, s6, s7). Changed: (a1) rewritten (a future date is now accepted, PUT carries it); (1) PAY_NOTE, (5) and (5b) helper text updated; fixtures got `liveFactsId`.

## Brief contradictions
- None material. Brief said `typecheck:e2e`/lint cover this work; `npm run lint` lists a fixed set of files, none of mine, so lint 0 says nothing about them.

## Declared deviations
- Edited api-typed-overloads.test.ts (outside the authorized files): the regenerated types add three typed POST paths and the test pins that union exactly, so tsc fails otherwise. Three lines, no other change.
- ON_REQUEST rows: the Tildeling column would show "—" for such a row; R-D9 says none can exist, so no display label kept.

## Not built / not checked
- No confirm dialog on "Annullér" (customs) or "Annullér planlagt ændring" (HR facts); both are re-enterable.
- The scheduled row's regime/flex values are not shown (the GET at today serves the covering active row); only its start date.
- 9999-12-31 is not blocked locally; the server's DATE_OUT_OF_RANGE text is shown if it answers.
- The HR_FACTS_NOTE says nothing about the regime's calculation use (brief only established the flex half); the owner may want a sentence on it.
- E2E (Playwright) is CI-only, not run.

## Found, not fixed
- The `liveFactsId`-less seeded/no-row case: replace/void with no open row sends a synthetic 412 path (re-read) without a request; fine, noted.

## Shortcuts taken
None.

## Gate results
- gen:api ok (api-types.ts +120). `npx tsc --noEmit` exit 0; `npm run lint` exit 0; `npm run typecheck:e2e` exit 0; `npm run build` exit 0.
- `npx vitest run`: 123 files, 1451/1451.
- `git diff --stat 18eec06b HEAD -- src tests docs`: empty.
- Commit 3354da59 on s150-15014.
