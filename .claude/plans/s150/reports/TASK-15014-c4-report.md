TASK-15014-c4-REPORT

The blocker is closed. Once the form has cleared a regime for HR to choose, that requirement now survives every further date change. Save stays off, and the same explanation stays, until HR explicitly selects a regime or the form is reset by load, reload or leaving replace mode. It can no longer fall back to "nothing recorded, so send no regime". The retry button can no longer disable itself. The commit is 251ae278 on `s150-15014`, on top of b19db03a. Nothing is merged or pushed.

## R-5a-104 (blocker)
- **The fix:** `formValuesForDate` now takes the current must-choose flag and returns `keepRegime && (!allowed || (a.regimeNeedsChoice && regime === ''))`, so a date change never clears it.
- **Which option I chose:** I carried the requirement in both modes and did not mark a cleared edited regime as unedited in normal mode. One rule for both modes seemed safer: a regime HR chose, then lost to an agreement change, should not silently come back or vanish on the next date move.
- **Consequence:** "Mangler – ikke registreret" is not offered while a choice is required. Every other explicit pick clears the requirement.
- **Facts:**
  - (s8) now moves to a second AC date: Save stays off and the text is unchanged. An explicit pick then saves, dated 2026-06-02.
  - (s8b) is replace mode with nothing recorded today or at the AC dates. After a second date change Save stays disabled, there is no "Mangler" option, and the help and status text are unchanged.
  - (s8c) is normal mode with an edited regime. It is cleared and stays required over a second date change. An explicit pick enables Save, and the choice survives a third date change.
- **Mutation:** 15014/L-18 drops the carried flag. It turns (s8), (s8b) and (s8c) red with `Received element is not disabled`.

## Codex's WARNING: the retry
- "Prøv igen" is now disabled only by `disabled || locked || saving`, not by `loadState`, so a failed today read no longer disables it.
- After a successful retry whose planned read also succeeded, focus moves to the section heading.
- Fact (s12b): a retry whose today read fails leaves "Prøv igen" enabled, and the next retry succeeds with focus on the heading.
- Mutation L-19 (button disabled with `inputsOff`) fails with `Received element is not enabled`.
- Mutation L-21 (no focus move) fails with `expected <div role="dialog"> to be <h3 id="pd-hrf-heading">`.

## Fable's NOTEs
1. **Announcing value changes:**
   - A date change that alters or clears values now puts "Værdierne er opdateret til den valgte dato." in the existing status region.
   - When a choice is required it puts the must-choose text there instead.
   - (s11) and (s8b) assert it, and L-20 (the update line dropped) turns (s11) red.
2. **`aria-describedby` on the void question:** "Annuller" now has the same one as "Ja, gør ugyldig", asserted with `toHaveAccessibleDescription`. L-23 (attribute removed) turns that test red.
3. **"Afslut" focus:** "Afslut"/"Genindfør" now focuses the date input, closing still returns focus to the opening button, and the void question keeps "Annuller". L-22 (focus Annuller again) turns it red.
4. **HR-facts panel:**
   - Focus after a successful retry goes to the heading.
   - The "Ret datoen eller en værdi…" hint now has an id, and Save's `aria-describedby` points at it while replacing and unchanged. (s3) asserts this.
   - The "Vælg en ordning" wording needs your attention; see the question below.
5. **Test soft spots:**
   - (s9) and (s9b) now change the regime to EXEMPT, where today it is OVERTIME, and expect EXEMPT in the body.
   - (s13)'s title now says what it asserts: one mismatch is re-read and accepted, with 4 GETs.
   - (s13b) is the row-id mismatch, and a new (s13c) is the version mismatch.

## Danish copy this cycle
- **Update line:** "Værdierne er opdateret til den valgte dato."
- **Must-choose text:** "Den valgte ordning kan ikke vælges for den overenskomst, medarbejderen har på den valgte dato. Vælg en anden ordning."
- **Unchanged:** "Prøv igen", "Oplysningerne kunne ikke hentes. Prøv igen." and the void question.

## Question for you
Your note said "Vælg en ordning" should become "Vælg en anden ordning", "matching its sibling". I read that as the must-choose help text, which now ends "Vælg en anden ordning." I left the select's own first-time placeholder "Vælg en ordning" alone, because three older pinned facts, (3), (b2-ph) and (d), assert it. If you meant the placeholder, say so and I will change it and those three facts.

## Measured
- **Vitest:** 123 files, 1473 tests passed. That is +4 over cycle 3's 1469.
- **Test files:** the HR-facts file has 60 tests, up from 56, and the customs file still has 38.
- **Other checks:** `tsc`, `typecheck:e2e` and `build` each exited 0. `npm run lint` exited 0, but its fixed file list excludes these files.
- **Diff:** `git diff --stat b19db03a HEAD -- src tests docs` is empty.

## Not built / not checked
- Playwright is CI-only and was not run.
- TASK-15012 cycle 2's regenerated `openapi.json` is not merged here.
- An explicit pick of "Mangler" while a choice is required is not offered.
- The copy-pinning facts are not mutated.

## Files
The file report is at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15014-c4-report.md`. Its content matches this reply.

Changed under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-adcd2e607b24e06ca\frontend\src`:
- `pages\admin\editPerson\HrFactsSection.tsx`
- `components\config\CustomaryDaysEditor.tsx`
- `pages\admin\enhedsspor\__tests__\PersonDrawer.hrFacts.test.tsx`
- `components\config\__tests__\CustomaryDaysEditor.test.tsx`