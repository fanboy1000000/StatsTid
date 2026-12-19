TASK-15014-c3-REPORT

Both findings had one root: when the date moved, the HR-facts form could end up holding values HR never chose. That is now one named rule, `formValuesForDate` in `HrFactsSection.tsx`, and every date change goes through it. The commit is b19db03a on `s150-15014`, on top of f379bab2. Nothing is merged or pushed.

## The rule
- **Normal mode:** a value HR has not edited follows the chosen date. For a date in the scheduled period that is the scheduled row's value, so an ordinary save dated 1 January or 1 December no longer undoes the planned flex change (Fable's WARNING).
- **Replace mode:** the replacement keeps its own values, the planned row's or HR's edits, whatever the date. Moving the date moves the change and never reloads someone else's values.
- **Edited values** stay put in both modes.
- **No substitution:** if the regime the form would send is not allowed by the chosen date's agreement, it is cleared. Save stays disabled until HR picks one, with this text: "Den valgte ordning kan ikke vælges for den overenskomst, medarbejderen har på den valgte dato. Vælg en ordning." The old "keep if allowed, else the recorded one" substitution is gone; that was Codex's blocker.
- **One consequence worth knowing:** "edited" means a change event on the regime select or flex radios. Clicking a radio that is already checked fires no change, so the value counts as unedited and still follows the date.
- **Copy:** I kept "eller vælg {d} eller en senere dato". With the rule in place it is true.

## Fable's NOTEs
1. **Failed planned read:**
   - The panel shows "Oplysningerne kunne ikke hentes. Prøv igen." with a "Prøv igen" button.
   - "Annullér planlagt ændring" and "Erstat planlagt ændring" are both disabled until the read succeeds.
2. **Untouched replace:** "Gem erstatning" is disabled until the date or a value differs from the planned row. A hint reads "Ret datoen eller en værdi for at gemme erstatningen."
3. **Two reads:** the planned read is accepted only if its `liveFactsId` and `liveVersion` equal the first read's. Otherwise both reads repeat once. A second mismatch, or any failed read, leaves the panel in the failed state above.
4. **Focus in the confirm steps:**
   - Opening "Gør ugyldig" or "Afslut"/"Genindfør" moves focus to that question's "Annuller".
   - Closing returns it to the opening button.
5. **`voidAsk`:** opening "Afslut" or "Genindfør" clears the void question on that row.
6. **Copy and comments:**
   - The void question reads "Gør dagen ugyldig? Det kan ikke fortrydes. Rækken bliver stående som historik."
   - The panel values sit on their own line.
   - The reload comment names the planned read.
7. **Badge:** "Gjort ugyldig" stays in the "Ophører fra" column. Moving it to a status position was not trivial.
8. **Codex's NOTE:** covered by the agreement-change fact (s8) below.

## New and changed tests
The HR-facts file now has 56 tests, up from 48. The customs file has 38, up from 36.

| Test | What it proves |
|---|---|
| (s8) | Replace plus an earlier AC-period date clears the regime, disables Save and shows the help text. Flex is kept, and an explicit choice then saves. |
| (s9) | An ordinary save dated 1 January, regime edited and flex untouched, sends the planned flex. |
| (s9b) | The same save dated on the planned start itself sends the planned flex. |
| (s10) | Edited values survive a date change. |
| (s11) | Untouched values follow the date, and today's values return when the date does. |
| (s12) | A failed planned read shows the text and retry, and disables both actions until it succeeds. |
| (s13) | A mismatching planned read is re-read once, giving 4 GETs. |
| (s13b) | A persistent mismatch leaves the panel failed. |
| (s3) | An untouched replace cannot be saved; an edit enables it, and the body always carries `effectiveFrom`. |
| (s3c) | The new date's read holds other values and the planned ones are still sent. |
| (s3d), (s6) | Both now change the date first. |

Two customs tests cover the confirm-step focus: one for the void question, one for "Afslut" including the clearing of the void question.

## Mutations
Run with `VITEST_FS_MODULE_CACHE=false`, each applied, run and reverted by script.

| Mutation | Change | Red fact |
|---|---|---|
| 15014/L-11 | a disallowed regime is replaced by the one recorded for the date | (s8) |
| 15014/L-12 | an untouched flex no longer follows the date | (s9), (s9b), (s11) |
| 15014/L-13 | an edit no longer stops the date's value | (s10) |
| 15014/L-14 | the planned read is accepted without comparing the open row | (s13), (s13b) |
| 15014/L-14b | replace mode follows the date | (s3c), (s8) |
| 15014/L-15 | the replace-changed guard forced true | (s3) |
| 15014/L-16 | opening "Afslut" does not clear the void question | the "Afslut" focus test |
| 15014/L-17 | no focus move when the void question opens | the void-question focus test |

- **Quoted failures:**
  - L-11: `expected 'CONTRACTUAL' to be ''`.
  - L-12: `expected false to be true`.
  - L-14: `expected [ { …(4) }, { …(4) } ] to have a length of 4 but got 2`.
  - L-15: `Received element is not disabled`.
  - L-17: `expected <body style>… to be <button`.
- **Side effect of L-13:** it also reddened two older facts, (4) and (d-e3). That is extra coverage, not a problem.
- **Not mutated:** the copy-pinning facts and the two-line panel assertion.

## Gate
- **Vitest:** 123 files, 1469 tests passed. That is +10 over cycle 2's 1459: +8 in the HR-facts file, +2 in the customs file.
- **Other checks:** `tsc`, `typecheck:e2e` and `build` each exited 0. `npm run lint` exited 0, but its fixed file list excludes these files.
- **Diff:** `git diff --stat f379bab2 HEAD -- src tests docs` is empty.

## Not built / not checked
- **Playwright:** CI-only, not run.
- **`openapi.json`:** TASK-15012 cycle 2's regenerated file is not merged here.
- **Replace on a date with no agreement:** the regime stays cleared with nothing to choose, and Save stays disabled until another date is picked.
- **Retry:** beyond the single repeat read there is only the manual "Prøv igen".

## Files
The file report is at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15014-c3-report.md`. Its content matches this reply.

Changed under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-adcd2e607b24e06ca\frontend\src`:
- `pages\admin\editPerson\HrFactsSection.tsx`
- `components\config\CustomaryDaysEditor.tsx`
- `pages\admin\enhedsspor\__tests__\PersonDrawer.hrFacts.test.tsx`
- `components\config\__tests__\CustomaryDaysEditor.test.tsx`