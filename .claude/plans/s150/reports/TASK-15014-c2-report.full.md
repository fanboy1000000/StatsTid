TASK-15014-c2-REPORT

## In plain words
The blocker is fixed: choosing "Erstat planlagt ændring" now loads what the scheduled change itself holds (read as of its start date) and pre-fills regime and flex from it, so moving only the date can no longer silently drop an off-flex change. The scheduled panel now shows what is planned ("Planlagt ændring fra 1. december 2026: Omfattet af flexordningen: Nej · ..."), so HR sees what a cancel would remove. After any refused or re-read save, replace mode ends. The customs void is renamed "Gør ugyldig" (not "Annullér", the product's word for "close without doing anything"), asks first, and the row stays as history marked "Gjort ugyldig". Commit on s150-15014 (from 3354da59); not merged or pushed.

## What changed (all frontend)
- HrFactsSection.tsx: `planned` state read in `reload()` (second GET as of the scheduled start); `startReplace` fills from it (the Erstat button is disabled until it loaded); `reload()` clears `replacing`; `dateTouched` (a scheduled row's refusal is shown only after the date is edited, Save stays disabled meanwhile); focus to the heading after a void (`tabIndex=-1`); the three scheduled-panel buttons use `cancelBtn` (secondary); note, source remark (header comment) and copy updated.
- CustomaryDaysEditor.tsx: `voidAsk` two-step confirm; label "Gør ugyldig"; a 409 "Customary day is voided" on withdraw/reinstate refreshes the list; focus moves to the row's day cell after a void (`focusId` effect, day cell `tabIndex=-1`); voided rows muted with a "Gjort ugyldig" badge in the "Ophører fra" cell (never "—"); copy.
- WorklistList.tsx: HR_FACTS_CHANGE label.
- Tests: PersonDrawer.hrFacts.test.tsx, CustomaryDaysEditor.test.tsx, WorklistList.test.tsx.

## Choices I made (reported as asked)
- Void label: "Gør ugyldig" (confirm: "Ja, gør ugyldig"; closing the question: "Annuller", the product's existing word for it). The success text, the badge and the 409 texts use the same wording ("gjort ugyldig").
- Date field with a planned row (item 4): the field keeps today's date but is not red on load; the refusal text appears only after the date is edited. Save stays disabled until the date is valid. (Defaulting to the planned start was rejected: Save would then update the scheduled row in place with today's values.)
- Focus after void: HR facts -> the section heading; customs -> the row's day cell (the row stays, with no button left).
- Item 6 ":45-46" was `STARTED_NOTE`. Your text drops the "why", so I kept the first sentence and added yours: "Den nuværende registrering er trådt i kraft og kan ikke annulleres eller erstattes. Ændringer gemmes som en ny registrering fra den dato, du vælger."
- "Annullér planlagt ændring" (HR facts) stays one click, now secondary style.

## Danish copy (new or changed)
HR facts
- Note: "Gemmes nu. Ordningen for over- og merarbejde bruges endnu ikke i nogen beregning. Om medarbejderen er omfattet af flexordningen, gemmes i hver måneds lønopgørelse, og et skift midt i en måned deler måneden i to perioder. Ingen beløb ændres endnu."
- Panel: "Planlagt ændring fra {d}: Omfattet af flexordningen: Ja|Nej|Ikke registreret · {regime label | Mangler – ikke registreret}"
- BEFORE_SCHEDULED_ROW: "Der er en planlagt ændring fra {d}. Annullér eller erstat den først, eller vælg {d} eller en senere dato."
- DATE_OUT_OF_RANGE: "Datoen ligger uden for det tilladte interval. Vælg en tidligere dato."
- Started note: "Den nuværende registrering er trådt i kraft og kan ikke annulleres eller erstattes. Ændringer gemmes som en ny registrering fra den dato, du vælger."
- Unchanged from c1: "Erstat planlagt ændring", "Annullér planlagt ændring", "Fortryd erstatning", "Gem erstatning", "Den planlagte ændring er annulleret." / "...erstattet.", the 409/404 texts.
Customs
- Button "Gør ugyldig"; question "Gør dagen ugyldig? Rækken bliver stående som historik."; buttons "Ja, gør ugyldig" and "Annuller"; badge "Gjort ugyldig"; success "Dagen er gjort ugyldig."
- 409 voided: "Dagen er allerede gjort ugyldig." (also shown as status when withdraw/reinstate meets it, after the list refreshes)
- 409 started: "Dagen er allerede trådt i kraft og kan ikke gøres ugyldig. Brug "Afslut" i stedet."
- NOT_SUPPORTED: "Dagen har tildelingen "efter anmodning", som ikke understøttes endnu, og kan derfor ikke genindføres. Medarbejderne kan i stedet registrere orlov med løn."
Worklist: HR_FACTS_CHANGE "Ændring af flexordning".

## New and changed facts
HR facts (48 tests in the file, was 43): (s1) rewritten (planned values in the panel; field not red on load; refusal after edit); (s2) +focus; new (s2b) If-Match after a void that reopened a predecessor, 204 never parsed; (s2c) If-None-Match: * after a void that left no row; (s2d) start == today offers no control; (s3) rewritten (starts from planned values, effectiveFrom always sent); new (s3c) date-only replace sends planned values; (s3d) 412 during replace ends replace mode, next save is a PUT; (s3b) docstring now says it is doubly guarded; (s6), (s7) copy updated. PAY_NOTE fixture updated.
Customs (36 in the file, was 33 / +3): "offers Gør ugyldig only for valid_from after today" (with a start == today row), "asks first..." (first click posts nothing; Annuller closes; confirm posts), "moves focus to the row's day cell", voided-row history (badge in the 7th cell), "Afslut"/"already started"+voided race texts, "refreshes the list when withdraw or reinstate is answered voided", NOT_SUPPORTED text.
Worklist: label fact updated.

## Mutations (VITEST_FS_MODULE_CACHE=false; edit, run, revert by script)
- 15014/L-5 replace pre-fills today's regime/flex: red (s3), (s3c): "AssertionError: expected false to be true" (flex "Nej" not checked).
- 15014/L-6 customs `validFrom > today` -> `>=`: red "offers Gør ugyldig only for a row whose valid_from is after today": "expected document not to contain element, found <button".
- 15014/L-7 HR `min > today` -> `>=`: red (s2d): "expected <button type="button" …> to be null".
- 15014/L-8 `reload()` no longer clears replacing: red (s3d) (the save button keeps "Gem erstatning").
- 15014/L-9 "Gør ugyldig" posts on the first click: red "asks first...": "expected [ { method: 'POST', …(2) } ] to have a length of +0 but got 1" (plus the focus and 409 facts, which then cannot find "Ja, gør ugyldig").
- 15014/L-10 voided-409 refresh disabled: red "refreshes the list when withdraw or reinstate is answered voided": "Unable to find an element with the text: Gjort ugyldig". The same run also showed an existing fact ("tells a reinstate that overlaps...") red once; it passes in the full run and in every other run, so I read it as a timing flake under the 45 s load, not a link to L-10. Worth a glance if it recurs in CI.
Not mutated: panel-values fact (s1), (s2b)/(s2c) header facts, focus-after-void facts, voided-row badge fact, copy-pinning facts.

## Measured
Full vitest: 123 files, 1459 tests passed (c1 was 1451; +8). tsc 0, lint 0, typecheck:e2e 0, build 0 (each read after the command; lint script covers a fixed file list that excludes these files). `git diff --stat 3354da59 HEAD -- src tests docs`: empty.

## Brief contradictions
- Item 6's ":45-46" pointed at STARTED_NOTE, not at a helper text; handled as described above.

## Declared deviations
- STARTED_NOTE keeps its first sentence (see Choices). 

## Not built / not checked
- No Playwright run (CI-only). The 15012 cycle-2 openapi (DATE_OUT_OF_RANGE route changes) not merged here; the text is ready.
- A replace is refused (button disabled) if the planned-values read failed; the panel then shows the date without values.
- The customs "Annuller" for the void question reuses the existing word; no test of Escape/outside-click (none exists for Afslut either).

## Found, not fixed
- None new.

## Shortcuts taken
None.
