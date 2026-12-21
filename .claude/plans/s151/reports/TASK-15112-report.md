TASK-15112-REPORT

(Written here only. I did not try the main checkout's reports folder or the scratchpad fallback.)

**First action.** My worktree HEAD was `172e1881`, older than local master `d17a100a`. I fast-forwarded to `d17a100a`. I made the `frontend/node_modules` junction myself, from PowerShell.

**What changed.** Commit `2101f9af` on branch `worktree-agent-a548dbf8073f73409`, not merged.
- `frontend/src/pages/approval/TeamOversigt.tsx`: I added a `useSearchParams` import. The `ym` state initializer now reads `?year=` and `?month=` once, when the page opens.
  - It uses `SkemaPage`'s checks, applied to each field on its own: an integer year from 2000 to 2100 and an integer month from 1 to 12. Anything else falls back to today's year or month.
  - The arrows do not write to the address.
  - The diff is 15 insertions and 3 deletions.
- `frontend/src/pages/approval/__tests__/TeamOversigt.monthParam.test.tsx` (new): 8 cases.
- `frontend/src/testpanel/testpanel-cast.json` (new).

**The cast file, exactly.**
- Top-level keys: `schema` (1), `demoPassword` ("password"), `people` (the list's key).
- Each person has `username`, `name`, `roleId`, `roleLabel`, `agreementCode` and `okVersion` (always "OK24"). Optional fields are `partTimeFraction`, `leader`, `guaranteedMonth` and `use`.
- I took the values from the brief's table, not from the SQL; I did not re-check them against `99-demo-seed.sql`.
- Klaus' guarantee names `demo_styx1_0304`, per ruling Q-1.

| username | name | roleId | roleLabel | agreement | leader | guaranteedMonth | partTimeFraction | use |
|---|---|---|---|---|---|---|---|---|
| `demo_styx1_1986` | Dorte Bruun | EMPLOYEE | Medarbejder | HK | `demo_styx1_0025` | NONE | — | Sende en måned |
| `demo_styx1_0304` | Klaus Christiansen | EMPLOYEE | Medarbejder | AC | `demo_styx1_0025` | EMPLOYEE_APPROVED | 0.849 | Noget at godkende |
| `demo_styx1_1424` | Charlotte Schmidt | EMPLOYEE | Medarbejder | HK | `demo_styx1_0025` | REJECTED | — | Rette og sende igen |
| `demo_styx1_0025` | Marianne Jensen | LOCAL_LEADER | Leder | HK | — | — | — | Godkende og afvise; leder for de tre |
| `demo_styx1_0001` | Emil Christensen | LOCAL_HR | HR | AC | — | — | — | Opfølgning og opsætning |
| `demo_styx1_0285` | Laura Larsen | LOCAL_ADMIN | Lokal admin | AC | — | — | — | Opfølgning og opsætning |
| `demo_admin` | Demo Global Admin | GLOBAL_ADMIN | Global admin | AC | — | — | — | Opfølgning og opsætning |

**The test cases.** Today is `2026-03-15` throughout. In every R case the other field equals today's value.
- F case, "opens on ?year=2024&month=11": red conditions are the page ignoring the address.
  - **Failure on the base**, with `TeamOversigt.tsx` reverted by the patch method: `Expected element to have text content: November 2024 / Received: Marts 2026`.
  - The 7 R cases stayed green on the base.
- R cases: year 1999, year 2101, month 0, month 13, non-integer month `3.5`, non-integer year `2026.5`, and no address. Each expects "Marts 2026" and the matching request year and month.

**MT-1.** I removed the range comparisons and kept `Number.isInteger`.
- Five cases went red: year 1999, year 2101, month 0, month 13 and "no address".
- "No address" went red because `Number(null)` is 0 and the month check was removed.
- The two non-integer cases stayed green, since `isInteger` is still there.
- I did not capture a full assertion message for this run. The grep output only showed the five failing case names.
- I restored the change afterwards and the diff matched the committed change.

**Measured.** `npx vitest run`: 1687 passed (1687). That is 1679 + 8. I did not capture the file count. `TeamOversigt.test.tsx` and `TeamRowDetail.test.tsx` are unedited.

**Brief contradictions.** None. The cited line numbers and the "every render is inside a router" claim held.

**Declared deviations.** None.

**Not built / not checked.**
- The arrows do not update the address.
- No both-fields-fall-back variant. The brief's Open point is open; if the Orchestrator rules for it, the code and one case change.
- I did not run the sibling `SkemaPageParamInit` test separately. It was covered by the full run.

**Found, not fixed.** Nothing.

**Shortcuts taken.** None.

**Gate results.**
- `npx tsc --noEmit`, `npm run lint`, `npm run typecheck:e2e` and `npm run build` each exited 0.
- The cast file parses as JSON with 7 people.
- `git grep "testpanel-cast"` over `src` and `e2e` printed nothing, so nothing imports it.
- GOLDEN-CHECK printed nothing.
- The build lock was used for the red-first run, the gate and the MT-1 run, and I removed it each time. I found no stale lock.
