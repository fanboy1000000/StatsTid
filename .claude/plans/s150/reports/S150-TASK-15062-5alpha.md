*Saved verbatim by the Orchestrator on 2026-12-14, from the `constraint-validator` agent's final message (on `bdd79c33..390e6ef4`). PASS. All three FLAGs are the declared deviations already accepted by R-5a-160 item 11 (the CSS module, the `api-typed-overloads.test.ts` edit) and the hook test file that R-5a-160 items 5 and 7 asked for: ratified.*

Result: no FAIL. Three FLAGs concern scope, and none is a backend, contract or security breach. The diff `bdd79c33..390e6ef4` touches 12 files, all under `frontend/src`. Nothing under `src/`, `tests/`, `docker/`, `tools/` or `docs/` changed. `api-types.ts` changed only in `14712bde`, the `gen:api` commit, and nothing after it. I found no hardcoded URLs, no `shortcut` comments and no stray files. All seven commits are signed `Claude Sonnet 5.5`. The unit and e2e test results are not part of this checklist, so I did not check them.

**FAIL**
- None.

**FLAG**
1. **`frontend/src/components/FlexCapExceptionAction.module.css`** is a new file (18 lines). It is outside the brief's authorized list, and R-D72, R-D73 and R-D77 do not name it. R-D77 and W2e-10 do grant the component itself, `FlexCapExceptionAction.tsx`, so a CSS module for it is a natural companion. It is still a declared deviation and needs an Orchestrator ratification.
2. **`frontend/src/hooks/__tests__/useFlexCapException.test.tsx`** is a new file. "Their tests" in the brief reasonably covers a test of the granted hook. It was declared, so I recommend ratifying it.
3. **`frontend/src/lib/__tests__/api-typed-overloads.test.ts:493-495`** gained two route strings (grant and revoke) in an exclusion union. R-D77 permits adding missing data to a typed mock that stops compiling, and this is the same kind of edit. I did not check that the file stopped compiling without it. It touches nothing else in the file and is declared, so I recommend ratifying it.

**PASS**
- **Check 1, no backend file changed.** The `--name-status` list has 12 entries, all `frontend/src/...`.
- **Check 2, N/A.** None of RuleEngine purity, DB types, events, routes or JWT claims is touched. The frontend only calls routes that TASK-15060 added.
- **Check 3, no hardcoded URLs.** The added lines contain no `http`, `localhost` or port. The hook uses `apiClient.get`, `apiClient.post` and `apiFetchWithEtag` with the template path `/api/flex-cap-exceptions/{employeeId}`, in `frontend/src/hooks/useFlexCapException.ts`.
- **Check 4, `api-types.ts`.** `git show --stat 14712bde` shows it changed that file alone (+133, -1). `git diff 14712bde..390e6ef4 -- frontend/src/lib/api-types.ts` is empty.
- **Check 5, scope.**
  - `frontend/src/hooks/useFlexCapException.ts` is within scope (brief, "its new hook").
  - `frontend/src/components/FlexCapExceptionAction.tsx` is granted as the one component (R-D77, W2e-10).
  - `frontend/src/components/BalanceSummary.tsx` is granted for `flexOutcomeLines` only (R-D77). The diff is 8 lines, and I did not check that they all sit in `flexOutcomeLines`.
  - `frontend/src/pages/admin/opfoelgning/WorklistList.tsx` is named in the brief. The diff is +1.
  - `frontend/src/pages/approval/TeamOversigt.tsx` is named in the brief. It gained two edits: the import plus the `<FlexCapExceptionAction employeeId={row.employeeId} year={year} month={month} />` mount, and the Escape handler. The Escape lines are granted by R-5a-160 item 13, per your message; I did not open that ruling file.
  - The tests `BalanceSummary.test.tsx`, `WorklistList.test.tsx` and `TeamRowDetail.test.tsx` fall under "their tests".
- **Check 6, no `shortcut` comment.** The added lines contain none. Hits for the word "shortcut" in the final tree are old prose in files this diff does not touch (`SearchOverlay.tsx`, `StrukturPanel.test.tsx`, `OrganisationOgMedarbejdere.*`).
- **Check 7, no stray file.**
  - `frontend/bak.tsx` is absent.
  - No tracked `.bak`, `.orig` or `.tmp` file exists in the worktree.
  - `git status --short --ignored`, with `node_modules` filtered out, lists only the ignored `frontend/dist/`.
  - The `.patch` files `git ls-files` lists are under `.claude/plans/` and are not in this diff.
- **Check 8, trailers.** All seven commits (`14712bde`, `53dfa06a`, `1083d6c7`, `eb89bac0`, `30d16c64`, `f6544985`, `390e6ef4`) end with `Co-Authored-By: Claude Sonnet 5.5`. None differs.

**Brief contradictions**
- The brief's "Authorized files" list does not name a CSS module or a hook test file, yet a hook, a component and "their tests" are granted. This is a gap in the brief, not an agent fault.
- R-D77's "typed test mock" wording does not literally cover `api-typed-overloads.test.ts`, which is an exclusion list and not a mock. The edit is the same kind, so I see no issue beyond FLAG 3.

**Observed, not in checklist**
- `frontend/tsconfig.tsbuildinfo` is untracked in the main checkout (in the `gitStatus` snapshot) and was not found in this worktree, so it is not part of this diff.