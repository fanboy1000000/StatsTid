TASK-15014-c5-REPORT

All four R-5a-105 items are done. The commit is 2e397adc on `s150-15014`, on top of 251ae278. Nothing is merged or pushed. Only `HrFactsSection.tsx` and its test file changed.

## R-5a-105
1. **Warning: the red line after a valid pick.**
   - The status line a date change sets is now the short "Vælg en ordning for den valgte dato."
   - The select's `onChange` clears it when it is that line.
   - (s8) and (s8c) assert that after the pick the status contains neither that line nor "Den valgte ordning kan ikke vælges".
   - Mutation 15014/L-24 (the pick does not clear the line) turns (s8) and (s8c) red with `Expected element not to have text content`.
2. **Note 1: the text shown twice.**
   - The full sentence now appears once, as the helper under the select. (s8b) asserts the status does not contain it.
   - Where the chosen date has no agreement or no choosable regimes, the select's own helper shows. The status uses that case's text, not "Vælg en anden ordning".
   - New fact (s8d) covers the no-agreement case.
   - Mutation 15014/L-26 (always the short line) turns (s8d) red, expecting "Medarbejderen har ingen overenskomst på den valgte dato…".
3. **Note 3: retry outside the planned panel.**
   - When a today or date read has failed and the planned panel has no failure of its own, "Prøv igen" now sits next to "Oplysningerne kunne ikke hentes. Prøv igen." in the status.
   - It is disabled only by `disabled || locked || saving`, as in R-5a-104, and it reloads.
   - New fact (s14): a 412 whose reload's today read fails leaves every control off but the button enabled. Pressing it recovers the form and the button goes.
   - Mutation 15014/L-25 (button disabled with `inputsOff`) turns (s14) red with `Received element is not enabled`.
4. **Note 5: the L-18 quote, corrected.**
   - I re-ran L-18. (s8) fails on the help-text line, not on Save. The failure is at `PersonDrawer.hrFacts.test.tsx:1053`.
   - Expected: "Den valgte ordning kan ikke vælges". Received: "Den registrerede ordning kan ikke vælges for den overenskomst, medarbejderen har på den valgte dato. Vælg en anden ordning."
   - So with the carried flag lost, the milder case shows the older sentence.
   - (s8b) and (s8c) still fail on `Received element is not disabled`.

## Danish copy
- **Status line:** "Vælg en ordning for den valgte dato."
- **No-agreement status text:** "Medarbejderen har ingen overenskomst på den valgte dato, så en ordning kan ikke vælges." This is the existing sentence, now a shared constant.
- **Unchanged:** "Prøv igen", and the select's placeholder "Vælg en ordning" with its three facts, as you confirmed.

## Measured
- **Vitest:** 123 files, 1475 tests passed. That is +2 over cycle 4's 1473, from (s8d) and (s14). The HR-facts file has 62 tests, and (s8), (s8b) and (s8c) were extended.
- **Other checks:** `tsc`, `typecheck:e2e` and `build` each exited 0. `npm run lint` exited 0, but its fixed file list excludes this file.
- **Diff:** `git diff --stat 251ae278 HEAD -- src tests docs` is empty.

## Recorded and accepted, no change
- Fable's NOTE 2: the must-choose sentence can be inexact after moving back, and "Mangler" cannot be restored without reopening the drawer.
- Fable's NOTE 4: the window when leaving replace mode (unproven, pre-existing).

## Not built / not checked
- Playwright is CI-only and was not run.
- TASK-15012 cycle 2's regenerated `openapi.json` is not merged here.

## Files
The file report is at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15014-c5-report.md`. Its content matches this reply.

Changed under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-adcd2e607b24e06ca\frontend\src`:
- `pages\admin\editPerson\HrFactsSection.tsx`
- `pages\admin\enhedsspor\__tests__\PersonDrawer.hrFacts.test.tsx`