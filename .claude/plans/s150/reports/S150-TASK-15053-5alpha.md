*Saved verbatim by the Orchestrator on 2026-12-13, from the `constraint-validator` agent's final message (on `5be8cc99..f7997a61`).*

**Summary.** All eight checklist items pass. The change is frontend only. It adds a shared `flexOutcomeLines` helper in `BalanceSummary.tsx`, used by the balance card and the team overview. It adds a settlement warning in the HR-facts section and a fixed note on the leaver list. There is one FLAG: the declared `SkemaPage.test.tsx` assertion change. A second, undeclared one is also under FLAG: the "Norm" to "Dagsnorm ultimo" relabel, which sits in an authorized file and was ordered by the carry (C-1). I did not run the generator, so check 2 is a diff inspection, not a regeneration.

**FAIL items:** none.

**FLAG items for the Orchestrator**
1. **`SkemaPage.test.tsx` is a file TASK-15052 owns, and it changed beyond the data-only grant.**
   - Commit `58e3bcde` added `flexOutcome: null` at `:186`. That falls inside the grant.
   - Commit `f7997a61` changed the assertion at `:636` from `'Norm 7,4 t'` to `'Dagsnorm ultimo 7,4 t'`. That is outside the grant. It follows the C-1 relabel in `BalanceSummary.tsx`, which is the card TASK-15052's test reads. The report declares it.
2. **The same relabel changed two assertions in `BalanceSummary.test.tsx`.**
   - The `it(...)` title and the `toContain` line moved from "Norm" to "Dagsnorm ultimo".
   - The file is the task's own, so it is authorized. The change is not a pure mock-data edit, which is why I list it.
3. **R-D71 says the grant's candidate list includes `hooks/__tests__/approvalTypedWire.test.ts` and `employeeTypedWire.test.ts`.** Neither changed. That fits the brief, since `tsc` is the census, but no file there needed the edit.
4. **The "Ingen beløb ændres endnu" note was rewritten.** This is the contract 3 sentence. The old and new text appear verbatim in the `HrFactsSection.tsx` diff, in the comment, the constant and its test copy. The report should carry them.

**PASS list**
1. **No `src/**`, `tests/**`, `docs/**`, `docker/**` or `tools/**` change.** The `--name-only` output outside `frontend/src` is empty. This reads the paths as the repo-root directories, not `frontend/src`. All 11 changed files are under `frontend/src`.
2. **`api-types.ts` matches the generator's output.**
   - The diff, commit `39c5fbf0` alone, is exactly +20 lines.
   - It adds the `FlexOutcomeInfo` schema, with the 8 members, enums and nullables as R-D71 names them. It adds `flexOutcome: …FlexOutcomeInfo | null` at `:5927` (balance summary) and `:7136` (team overview row).
   - There is no other hunk, and the style is generator-shaped.
3. **No hardcoded URLs or hosts.** A grep of added lines for `http://`, `https://` and `localhost` finds nothing. The only new data call is `useBalanceSummary` (`HrFactsSection.tsx`).
4. **`useBalanceSummary.ts` is unchanged.** `git diff --stat -- frontend/src/hooks` is empty.
5. **Every file is within the authorized list or the declared grant, commit by commit.**
   - `39c5fbf0`: `api-types.ts` only.
   - `58e3bcde`: the three components, plus the typed-mock lines in four test files (see 6).
   - `d9bdb081`: `BalanceSummary.test.tsx`, `TeamOversigt.tsx`, `TeamOversigt.test.tsx`.
   - `fbd90ee1`: `PersonDrawer.hrFacts.test.tsx`.
   - `d0ea08d1`: `FollowUpLists.leaverActions.test.tsx`.
   - `f7997a61`: `SkemaPage.test.tsx`, which is FLAG 1.
6. **Typed-mock edits are data only.**
   - `TeamRowDetail.test.tsx:70` adds `flexOutcome: null` and nothing else.
   - `SkemaPage.test.tsx:186` adds `flexOutcome: null`; the other edit there is FLAG 1.
   - `BalanceSummary.test.tsx` and `TeamOversigt.test.tsx` each add `flexOutcome: null` plus their own new tests. `PersonDrawer.hrFacts.test.tsx` has its balance mock extended with `flexOutcome: null`.
7. **No `shortcut` marker.** A grep of added lines finds none.
8. **No raw enum is rendered as visible text.**
   - In `BalanceSummary.tsx`, `flexOutcomeLines` uses the enum values only in comparisons: `capState === 'OFF_SCHEME'`, `'NO_CAP_CONFIGURED'`, `'PAID_1_1'`, `exitKind === 'LEAVER'` and `'LEFT_SCHEME'`.
   - Every pushed string is Danish copy, for example "Ikke på flexordning i den afregnede måned" and "Fjernet ved flexgrænsen".
   - `FORFEITED` and `WITHIN_CAP` appear only in comments.
   - The tests assert `not.toContain('FORFEITED')` (L-1).
   - `TeamOversigt.tsx` renders only the helper's lines, and `FollowUpLists.tsx` has fixed Danish copy.

**Co-Authored-By trailers (fact only).** All six commits carry `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`: `39c5fbf0`, `58e3bcde`, `d9bdb081`, `fbd90ee1`, `d0ea08d1`, `f7997a61`.

**Observed, not in checklist**
- `TeamOversigt.tsx` shows the outcome only where `flex.month && row.flexOutcome` holds. Per the diff and the added test comment, the guard is "the flex cell shows a recorded balance". It does not re-derive the state from the status, which matches contract 2.
- The `BalanceSummary.tsx` outcome lines are keyed by the line's own text (`key={line}`). That is fine, because the lines are distinct.
- The `HrFactsSection.tsx` warning reads the balance for the current Copenhagen month (`today` slice). It sends no request when `today` is null, which the test comment states.

Files, all under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\w2d-15053\frontend\src\`:
- `components\BalanceSummary.tsx`
- `pages\approval\TeamOversigt.tsx`
- `pages\admin\editPerson\HrFactsSection.tsx`
- `pages\admin\opfoelgning\FollowUpLists.tsx`
- `lib\api-types.ts`
- `pages\__tests__\SkemaPage.test.tsx`