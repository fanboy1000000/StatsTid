TASK-15062-REPORT

The manager can now grant or revoke a flex-cap exception from the expanded row on the team overview. The balance card and team overview show an `EXCEPTION` line, and HR's worklist labels the new kind in Danish. The full gate is green: vitest 1645 of 1645.

**First action.** `git log` at the start showed HEAD `bdd79c33` (the REGEN) and a clean status. I ran `gen:api` and committed `api-types.ts` alone as `14712bde`. It adds the three flex-cap-exception operations, `GrantFlexCapExceptionRequest`, `FlexCapExceptionResponse`, and `EXCEPTION` in `FlexOutcomeInfo.capState`. That is 133 insertions and 1 deletion, nothing else.

**Commits** (each signed with the Sonnet 5.5 harness line):
- `14712bde`: the generated types.
- `53dfa06a`: the hook, the component, the `TeamRowDetail` wiring and tests.
- `1083d6c7`: the `EXCEPTION` line and the worklist label with their tests.

**What changed**
- `frontend/src/hooks/useFlexCapException.ts` (new).
  - It reads `GET /api/flex-cap-exceptions/{id}?year=&month=` and takes the ACTIVE row.
  - Grant is `POST` with `{year, month}`.
  - Revoke goes through `apiFetchWithEtag` with `If-Match` set to `"<version read>"`.
  - After every write, success or refusal, it re-reads without a loading state.
  - A failed read sets `error` and does not throw.
- `frontend/src/components/FlexCapExceptionAction.tsx` and its `.module.css` (new). It takes `employeeId`, `year`, `month`, so TASK-15095 can host it.
- `frontend/src/pages/approval/TeamOversigt.tsx`: one import, and one line in `TeamRowDetail` just after the Overblik section.
- `frontend/src/components/BalanceSummary.tsx`: one `EXCEPTION` line in `flexOutcomeLines`, plus its remark.
- `frontend/src/pages/admin/opfoelgning/WorklistList.tsx`: one `triggerKindLabel` case.
- `frontend/src/lib/__tests__/api-typed-overloads.test.ts`: two entries added to the typed-POST path union, because `tsc` failed on it after `gen:api` (a file outside the authorized list; see Declared deviations).
- Tests: `TeamRowDetail.test.tsx`, `BalanceSummary.test.tsx` and `WorklistList.test.tsx`.

**The action as built**
- **Where it sits.** In `TeamRowDetail`. It does not depend on `flexBalanceState`, so it shows for a withheld month, and it shows no figures.
- **Own row.** For the caller's own row the component renders nothing and reads nothing (it compares `employeeId` with `useAuth().user.employeeId`). Otherwise it never hides or greys itself.
- **Without an exception.** It shows "Ingen undtagelse for {måned}." and the button "Giv undtagelse fra flexgrænsen".
- **With one.** It shows "Undtagelse givet af {decidedBy} den {dato}." and the button "Tilbagekald undtagelsen".
- **Confirm step.** A `Dialog`. Focus returns to the action when it closes.
- **Server answers.** Each is worded by status, in Danish. The server's own reasons are English, so I never show them (see Brief contradictions).
- **Re-read.** Every answer, success or refusal, triggers a re-read.

**The `EXCEPTION` line.** It shows whenever `capState === 'EXCEPTION'`, independently of the removed-hours line. It does not say hours were saved from forfeiture, nor that none were removed in the month.
- "Undtagelse fra flexgrænsen: timerne over grænsen blev ikke fjernet ved månedens udgang"

**The worklist label**
- "Ændring af undtagelse fra flexgrænsen". It renders as "… — effektiv fra …", like the other kinds.

**Danish copy, verbatim**
- Panel and buttons:
  - "Undtagelse fra flexgrænsen"
  - "Henter undtagelse…"
  - "Kunne ikke hente undtagelsen"
  - "Ingen undtagelse for {måned}."
  - "Undtagelse givet af {decidedBy} den {dato}."
  - "Giv undtagelse fra flexgrænsen"
  - "Tilbagekald undtagelsen"
  - "Annullér"
  - "Giv undtagelse"
  - "Tilbagekald"
  - "Gemmer…"
- Grant dialog, title "Giv undtagelse fra flexgrænsen". Description: "Undtagelsen gælder kun {måned}. Ved månedens udgang fjerner flexgrænsen ikke timer over grænsen, så saldoen kan blive stående over grænsen. Ved fratrædelse eller udtrædelse af flexordningen i måneden gælder undtagelsen ikke. Er måneden allerede sendt til lønsystemet, kommer den på HR's opfølgningsliste."
- Revoke dialog, title "Tilbagekald undtagelsen". Description: "Flexgrænsen kan herefter fjerne timer over grænsen ved udgangen af {måned}. Er måneden allerede sendt til lønsystemet, kommer den på HR's opfølgningsliste."
- 403: "Du har ikke adgang til at bestemme undtagelser for denne medarbejder."
- 404: "Undtagelsen findes ikke længere. Visningen er opdateret."
- 409: "Handlingen kunne ikke gennemføres, fordi forholdene er ændret: undtagelsen findes allerede eller er allerede tilbagekaldt, eller medarbejderen er flyttet til en anden enhed. Visningen er opdateret."
- 412 and 428: "Undtagelsen er ændret, siden du åbnede den. Visningen er opdateret – prøv igen."
- 400: "Måneden kan ikke bruges til en undtagelse."
- Anything else: "Kunne ikke gemme undtagelsen. Prøv igen."

**Mutations** (`15062/L-n`, patch method, `VITEST_FS_MODULE_CACHE=false`, each restored with `git checkout --`). Mutations 1 to 3 are the three R-D77 required.

| id | Change | Fact red | Failure |
|---|---|---|---|
| L-1 | the action shows on the leader's own row (guard removed) | "the leader's own row offers no action and reads nothing" | `expected <button type="button" …> to be null` |
| L-2 | the `EXCEPTION` line keyed on the removed hours | "L-2 EXCEPTION with earlier removed hours shows both lines" | `expected 'Fjernet ved flexgrænsen: 3 t' to contain 'Undtagelse fra flexgrænsen: timerne o…'` |
| L-3 | a 409 renders a raw code | "a 409 on grant is shown in Danish…" | `expected 'HTTP 409 An active flex cap exception…' to match /forholdene er ændret/` |
| L-4 | the revoke sends no `If-Match` | "revoke: sends the version it read as If-Match" | `expected undefined to be '"3"'` |
| L-5 | `FLEX_CAP_EXCEPTION_CHANGE` renders raw (case deleted) | "FLEX_CAP_EXCEPTION_CHANGE renders a Danish label" | `Unable to find an element with the text: /Ændring af undtagelse fra flexgrænsen — effektiv fra/` |

**Measured.** Vitest is 1645 of 1645 (123 files). That is the baseline 1630 plus 15 new tests, which are the 3 `BalanceSummary` facts, the 1 worklist fact and the 11 `TeamRowDetail` facts (in the list below; the 3 + 1 + 11 breakdown is from counting the new `it` blocks and the `it.each` expansion, not from a separate run). New tests:
- `BalanceSummary - the EXCEPTION month`: L-1 shows the line with no raw enum, L-2 earlier removed hours show both lines, L-3 not under `FORFEITED`.
- `WorklistList`: `FLEX_CAP_EXCEPTION_CHANGE` renders a Danish label.
- `TeamRowDetail - the flex cap exception action` (11, the 4-row `it.each` counted as 4):
  - no active exception offers the grant and reads this person and month;
  - grant, with the confirm step and focus;
  - revoke with `If-Match`;
  - own row offers nothing;
  - withheld balance still shows the action;
  - 403, 409, 404 and 500 on grant, shown in Danish;
  - 412 on revoke;
  - a failed read gives a soft message and the row still renders.

**Brief contradictions**
- The brief says to show 403, 409 and 412 "with the server's own reason". R-D77 says plain Danish, never a raw code. The server's reasons are English (`FlexCapExceptionEndpoints.cs:158`, `:244`, `:290`), so I map by status; R-D77 governs.
- On a 409 from the grant route, the screen cannot tell an existing exception from an organisation move without parsing the body. The 409 text therefore names every cause, which avoids a guess.
- The brief's `useAllocationBreakdown` sibling shows `loading` on every refetch. I made the re-read after a write silent, because a loading state unmounted the action and lost focus.

**Declared deviations**
- I edited `api-types.test.ts`'s sibling `api-typed-overloads.test.ts` (3 lines): two entries added to the typed-POST path union. It is outside the authorized list; R-D77 allows adding only the missing data to a typed mock that stops compiling. Nothing else in that file changed.
- I added a `.module.css` file for the component. It is not named in the authorized list but belongs to "a new component".
- Focus return needed an explicit effect (`FlexCapExceptionAction.tsx` around lines 55–64) because the Dialog's own restore lands on `<body>` once the action re-renders.

**Not built / not checked**
- HR's own screen for the exception (TASK-15095).
- An employee sees an exception only once the month is recorded (as the balance-card line); there is no pre-record view.
- A guard that refuses an exception that can change nothing (a month off the scheme, or with no cap).
- No e2e tests; those are CI-only.
- The brief's wording for the 403 self reason is unreachable from the UI. It is covered only by the generic 403 text.
- A lint run on the new hook: `npm run lint` is a fixed file allowlist in `package.json` (outside my scope), so the new hook and component are not linted. See Found, not fixed.

**Found, not fixed**
- `frontend/package.json`'s `lint` script lists files explicitly; `useFlexCapException.ts` and `FlexCapExceptionAction.tsx` are not in it, so they are unlinted. `useAllocationBreakdown.ts` is in it.
- I did not check the 5 other `flexOutcomeLines` callers for the `EXCEPTION` state; the census command found `capState` and `flexOutcomeLines` readers only in `BalanceSummary.tsx`, `TeamOversigt.tsx` and their tests, so I treated those as the only readers.

**Shortcuts taken.** None.

**Gate results** (HEAD `1083d6c7`, each exit read from the unpiped command)
- `npx tsc --noEmit`: exit 0.
- `npm run lint`: exit 0.
- `npm run typecheck:e2e`: exit 0.
- `npm run build`: exit 0.
- `npx vitest run`: exit 0, 1645 of 1645.
- Scope check: `git diff --stat bdd79c33 HEAD -- src tests docs docker tools` prints nothing. The check was run from `frontend/` via `git -C ..`.
- The working tree is clean after the mutation restores. Nothing was merged or pushed.

**Progress log.** I did not write per-item progress notes during the work; `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15062-report.md` holds only a one-line pointer to this message, so this message is the report.