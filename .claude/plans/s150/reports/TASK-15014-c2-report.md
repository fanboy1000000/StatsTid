TASK-15014-c2-REPORT

The blocker is fixed. Choosing "Erstat planlagt ændring" now loads what the scheduled change itself holds, read as of its start date. It pre-fills regime and flex from that, so moving only the date no longer drops an off-flex change. The scheduled panel shows what is planned, so HR can see what a cancel would remove. The commit is f379bab2 on `s150-15014`, on top of 3354da59. Nothing is merged or pushed.

## What changed
- **R-5a-98 (blocker):** the replace body is the planned values plus the date. A fact proves a date-only replace sends them, not today's.
- **R-5a-99 (stale mode):**
  - Any reload of the HR-facts section ends replace mode. After a 412 the normal save label returns and the next save is a PUT, not a replace.
  - On customs, a withdraw or reinstate answered "Customary day is voided" now refreshes the list. The row then shows as history with no buttons.
- **R-5a-100 (customs void):**
  - The button is "Gør ugyldig", with a two-step confirm: "Ja, gør ugyldig" or "Annuller" (the product's existing word for closing without acting).
  - The first click posts nothing.
  - The HR-facts "Annullér planlagt ændring" stays one click, and all three scheduled-panel buttons are now secondary style.
- **R-5a-101 and R-5a-102:** the note uses Fable's text, and the source remark at the top of `HrFactsSection.tsx` is rewritten as you specified.
- **Also-fix items 1-7, all done:**
  - Boundary: a row starting today shows no void or replace control, on both screens.
  - The version header after a void: `If-Match` when a predecessor reopened, `If-None-Match: *` when no row remains, and the 204 body is never parsed.
  - The (s3b) docstring now says it is doubly guarded.
  - The date field is not red on load when a planned row exists. The refusal shows only after the date is edited, and Save stays disabled until then.
  - Focus after a void: the section heading in HR facts, the row's day cell on customs.
  - Copy items, listed below.
  - A voided customs row is muted and shows a "Gjort ugyldig" badge in the "Ophører fra" cell, never "—".
- **Worklist:** the `HR_FACTS_CHANGE` label is now "Ændring af flexordning".

## Choices I made
- **Void label:** "Gør ugyldig". The success text, the badge and the 409 texts use the same wording ("gjort ugyldig").
- **Date field:** I did not default it to the planned start. Save would then update the scheduled row in place with today's values.
- **Started note:** item 6's ":45-46" pointed at `STARTED_NOTE`, not a helper text. Your sentence drops the "why", so I kept the first sentence and added yours. The note now reads: "Den nuværende registrering er trådt i kraft og kan ikke annulleres eller erstattes. Ændringer gemmes som en ny registrering fra den dato, du vælger."
- **Replace without planned values:** the Erstat button is disabled until the planned values have loaded. If that read fails, the panel shows the date without values and replace stays off.

## Danish copy
Everything new or changed, in full, is in the file report. The strings you will most want to check:
- **HR-facts note:** "Gemmes nu. Ordningen for over- og merarbejde bruges endnu ikke i nogen beregning. Om medarbejderen er omfattet af flexordningen, gemmes i hver måneds lønopgørelse, og et skift midt i en måned deler måneden i to perioder. Ingen beløb ændres endnu."
- **Panel:** "Planlagt ændring fra {d}: Omfattet af flexordningen: Ja|Nej|Ikke registreret · {ordning}".
- **Scheduled-row refusal:** "Der er en planlagt ændring fra {d}. Annullér eller erstat den først, eller vælg {d} eller en senere dato."
- **Customs "already started":** "Dagen er allerede trådt i kraft og kan ikke gøres ugyldig. Brug "Afslut" i stedet."
- **Customs NOT_SUPPORTED:** "Dagen har tildelingen "efter anmodning", som ikke understøttes endnu, og kan derfor ikke genindføres. Medarbejderne kan i stedet registrere orlov med løn."

## Mutations
Run with `VITEST_FS_MODULE_CACHE=false`. Each mutation was applied, run and reverted by script.

| Mutation | Change | Result |
|---|---|---|
| 15014/L-5 | replace pre-fills today's values | (s3) and (s3c) red |
| 15014/L-6 | customs `validFrom > today` to `>=` | boundary fact red |
| 15014/L-7 | HR-facts `min > today` to `>=` | (s2d) red |
| 15014/L-8 | `reload()` stops clearing replace mode | (s3d) red |
| 15014/L-9 | "Gør ugyldig" posts on first click | "asks first" red |
| 15014/L-10 | voided-409 refresh disabled | refresh fact red |

- **Quoted failures:**
  - L-5: `AssertionError: expected false to be true`, the "Nej" radio not checked.
  - L-6: `expected document not to contain element, found <button`.
  - L-9: `expected [ { method: 'POST', …(2) } ] to have a length of +0 but got 1`.
  - L-10: `Unable to find an element with the text: Gjort ugyldig`.
- **Possible flake:** under L-10 an existing fact ("tells a reinstate that overlaps…") also went red once. It passes in the full run and every other run, so I read it as a timing flake under the roughly 45-second load, not a link to L-10. It is worth a glance if it recurs in CI.
- **Not mutated:** the panel-values fact (s1), the header facts (s2b) and (s2c), the focus facts, the voided-row badge fact and the copy-pinning facts.

## Measured
- **Vitest:** 123 files, 1459 tests passed. That is +8 over c1's 1451: the HR-facts file went from 43 to 48 tests and the customs file from 33 to 36.
- **tsc, typecheck:e2e, build:** each exit 0.
- **Lint:** exit 0, but the script covers a fixed file list that excludes these files.
- **Diff:** `git diff --stat 3354da59 HEAD -- src tests docs` is empty.

## Not built / not checked
- Playwright is CI-only and was not run.
- TASK-15012 cycle 2's regenerated `openapi.json` is not merged here. The `DATE_OUT_OF_RANGE` text is ready.
- No test of Escape or outside-click on the void question. None exists for "Afslut" either.

## Files
The file report, with the full Danish copy and fact list, is at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15014-c2-report.md`.

Changed under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-adcd2e607b24e06ca\frontend\src`:
- `pages\admin\editPerson\HrFactsSection.tsx`
- `components\config\CustomaryDaysEditor.tsx`
- `pages\admin\opfoelgning\WorklistList.tsx`
- `pages\admin\enhedsspor\__tests__\PersonDrawer.hrFacts.test.tsx`
- `components\config\__tests__\CustomaryDaysEditor.test.tsx`
- `pages\admin\opfoelgning\__tests__\WorklistList.test.tsx`