# W2e TASK-15095 brief: planner report

**The file.** `C:\Users\b200895\source\repos\StatsTid\.claude\plans\s150\TASK-15095.md`, **512 lines** (`wc -l`). It is the only new file. `git status --porcelain .claude/plans/s150` shows only `?? .claude/plans/s150/TASK-15095.md`, so every existing file there is unchanged. Code was read at local master **`694ffba9`**.

**In one paragraph.** HR gets the flex-cap exception action as a new section in the person drawer on "Organisation & medarbejdere". That drawer is where HR already records whether a person is on the flex scheme. The section has a month field: it opens on today's month, and HR can step to any month, past or future, submitted or not (carry C-1). It hosts TASK-15062's component unchanged and makes no request of its own. Drafting surfaced one real trap. The drawer closes on Escape, and an Escape pressed inside the confirm dialog travels up to the drawer, so by my reading it would close HR's whole drawer mid-edit. This is the same kind of defect R-5a-160 item 13 and R-5a-164 fixed on the team overview. The clean fix is one line in the shared kit `Drawer.tsx`, which is outside the ledger row's files, so it needs a grant (Needs a ruling 2).

**How the pastes were made.** A small script copied every verbatim range from `git show 694ffba9:<path>` and logged the first and last line of each, so no paste was retyped. The script is `C:\Users\b200895\AppData\Local\Temp\claude\s\266079993579\scratchpad\w2e-15095-brief\assemble.mjs`, with its template `template.md` beside it. Placeholders `{{CONVENTIONS.md verbatim}}` and `{{KB verbatim: …}}` (ADR-011, PAT-012) are left for you.

## Brief contradictions (claim · what the code shows · file:line at `694ffba9`)

1. **"The component and hook are not on master yet; read them on branch `s150-15062`."** Master moved while I drafted. TASK-15062 merged at `3845e354`, with its merge items at `694ffba9`. `git diff 390e6ef4 694ffba9` on `FlexCapExceptionAction.tsx`, its CSS module and `useFlexCapException.ts` is empty. The brief therefore cites master, and its base is "master after TASK-15062's merge". The plan's dependency ("15062 merged") is already met.
2. **The plan row's "HR's employee page" does not exist as a page.** HR's surface for one person is the person drawer, `frontend/src/pages/admin/enhedsspor/PersonDrawer.tsx`, on `admin/organisation-medarbejdere` (`frontend/src/App.tsx:116`). `HrFactsSection` is mounted there at `PersonDrawer.tsx:921`. The only per-employee routes are the read-only employment history (`App.tsx:132`) and the termination action page (`App.tsx:135`); neither fits an action. I read "HR's employee page" as the drawer.
3. **Final + 3 (`PLAN-s150.md:1531`) adds TASK-15095 to the ledger, wave row, shared-file table and reserved list, but not to the lens table** (`:459-474`). Merge-checklist item 8 says "An empty 5α or 5a cell blocks the merge" (`:447`). → Needs a ruling 4.
4. **The list of errors HR can meet is incomplete, and one of them cannot happen.** The list given was 403 self, 403 scope, 404, 409, 412, 428 and 400 out of range. The code also has:
   - a 403 for a token with no actor id (`FlexCapExceptionEndpoints.cs:86-87`);
   - a 409 when the person's tree keeps moving and the retries run out (`Endpoints/Helpers/TreeRootDriftRetry.cs:54-60`);
   - a 400 `REQUIRED` when only half a month is given (`:436-451`).

   The self 403 cannot be reached from HR's screen: the section is not mounted on the actor's own record. The brief carries the full table, with the component's Danish text for each answer.
5. **Line drift in TASK-15062's brief, not this one's:**
   - the standing constraints are `PLAN-s150.md:490-628` at Final + 3, not `:486-624`;
   - TASK-15062's lens row is `:474`, not `:470`;
   - R-5a-113's line is `SPRINT-150.md:3432`, not `:3428`.

No claim about required behaviour was contradicted.

## What I verified (both ends of every quoted range; all at `694ffba9`)

- **The plan.**
  - The row `:773`, with its table header `:764-765`.
  - The shared-file row `:203` ("15095 … reuses the component, `TeamOversigt.tsx` untouched"), with its header `:164-165`.
  - The wave row `:220`, with its header `:212-213`, and the W2e heading `:762`.
  - The lens table `:459-460` and `:474`; the GATE `:476-481`; Final + 3 `:1529-1531`.
  - Block A `:492-557`, Block B `:559-561` plus `docs/AGENTS.md:328-364`, and Block G `:619-628`.
  - Per-task obligations `:823-835`: none names W2e. Contract notes `:848-871`: no 15062 or 15095 row.
- **The rulings and the sprint log.**
  - The owner's answer `SPRINT-150.md:7480-7484` and the question `:7448`; OQ-W2d-1 `:6226-6236`.
  - The carry `w2e-carry-to-15095.md:3-7`.
  - R-5a-160 items 1 and 10 (`r5a160.md:21-26`, `:59`); R-5a-164 item 3 (`r5a164.md:24-26`); R-5a-165 (vitest 1656, `r5a165.md:5`).
  - The adjudication's text for OQ-W2e-2 and its "told, not asked" items (`TASK-15062.md:662-670`, `:677-679`, `:682`).
  - ADR-043 D6 with its S150 note (`:352-359`); HRP-029 (`hr-follow-up-process-register.md:135`); r3.1 REF:104 and REF:205; the role definition `docs/AGENTS.md:39-42`.
- **The component** (`FlexCapExceptionAction.tsx:1-125`).
  - It takes `employeeId`, `year` and `month`, and renders nothing on the caller's own id (`:43-47`).
  - It words every status in Danish (`:21-35`).
  - Its grant dialog has the five sentences C-2 describes (`:111`).
  - The dialog will not close while saving (`:106`).
- **The hook** (`useFlexCapException.ts:1-84`) re-reads when the month changes and after every write, without showing a loading state.
- **The server** (`FlexCapExceptionEndpoints.cs`).
  - Every route is `LeaderOrAbove`. Each refuses a token with no actor id, then refuses the actor's own id, before anything is read.
  - HR's arm is `ValidateEmployeeAccessIncludingTerminatedWithOrgAsync(…, LocalHR)` (`:324-325`).
  - Any month from year 1 to 9999 is accepted (`:427-457`).
- **The drawer.**
  - HR block: `:870-923`. `isSelf`: `:662`. The `<form>`: `:667`. `today`: `:188-191`.
  - The drawer opens only for people the server holds as active (`is_active = TRUE`). The person read filters on it (`UserRepository.cs:151`, a 404 at `AdminEndpoints.cs:808-810`), and so does the roster (`ApprovalPeriodRepository.cs:1173`).
  - The HR-facts date input is detached from the drawer's form (`HrFactsSection.tsx:956-958`), the precedent for any input in the new section.
  - The kit `Button` defaults to `type="button"` (`Button.tsx:14`).
- **The Escape path.**
  - The kit `Drawer` closes on any Escape that reaches its React key handler (`Drawer.tsx:55-61`), and the drawer is itself `role="dialog"` (`:98`).
  - Radix's dismissable layer handles Escape first, in a capture-phase listener on the document, and calls `preventDefault()` before closing (`frontend/node_modules/@radix-ui/react-dismissable-layer/dist/index.mjs:91-99`, `:105`). That is version 1.2.1, the copy `react-dialog` 1.3.1 uses; there is no nested copy.
  - No existing test covers an Escape inside a dialog that sits in the drawer (grep of the `admin/` and `ui/` tests).
- **Censuses at `694ffba9`.**
  - `FlexCapExceptionAction|useFlexCapException`: 10 hits.
  - `<PersonDrawer\b`: 13 hits (2 hosts, 11 renders in 8 test files).
  - `<Drawer\b`: 7 hits (3 hosts, 4 in `Drawer.test.tsx`).
- **C-2: can the screen know the institution's cap action?**
  - **No.** Nothing the drawer reads carries the cap action: the person, the profile and entitlement fields, the HR facts, or the balance summary. The balance summary serves the newest recorded month, not a chosen one (`BalanceResponses.cs:80-82`).
  - **The only route that serves it** is the local profile read (`ConfigEndpoints.cs:602-624`). It returns one organisation's *current* open profile (`:617`), not the profile in force at the end of a chosen month for this person.
  - **The server works that out itself,** through its layered configuration (`ConfigResolutionService.cs:80-93`). Doing the same in the browser would copy a server rule into the screen.

## Needs a ruling (each with my lean)

1. **Which files "the screen" names.** The ledger says only "the screen, its tests".
   - *Lean:* grant four things:
     - a new section file, `frontend/src/pages/admin/editPerson/FlexCapExceptionSection.tsx`;
     - `PersonDrawer.tsx`, for one import and one mount in the HR block;
     - a new test file, `PersonDrawer.flexCapException.test.tsx`;
     - existing drawer tests, only to add the new route to a fetch mock that stops answering. That is R-D77's rule for a typed mock that stops compiling.
   - *Alternative:* write the section inline in `PersonDrawer.tsx`. Given up: separation. The drawer is already 1043 lines, and every other HR section is its own file.
2. **Grant the kit `Drawer.tsx`'s Escape branch (`:55-61`) and `Drawer.test.tsx`.**
   - *Lean:* grant. The fix is `if (e.defaultPrevented) return` before `onClose()`: the drawer ignores an Escape that another layer has already handled. This mirrors R-5a-164 item 2. The team overview's open-dialog check cannot be reused, because the drawer is itself `role="dialog"`.
   - *The condition:* the agent runs the drawer-level pin on the plain reuse first. If it is green, the agent leaves `Drawer.tsx` alone and labels the pin R.
   - *Alternatives:*
     - Wrap the section to swallow Escape. That is a downstream patch, which Block B forbids. It would also stop Escape from the section's own buttons closing the drawer.
     - Defer and register it. Given up: HR's drawer closes mid-edit when Escape is pressed in the confirm step.
   - *Side effect:* the same handler serves the Skema day panel and the unit drawer. There, an Escape that an inner layer already handled will close only that layer, which is the standard dialog behaviour.
   - *Possible register entry:* by my reading, unproven, the same path exists today for the drawer's person-picker dialog (`PersonPickerDialog.tsx:146`, mounted at `ApproverSection.tsx:294` and `DangerSection.tsx:231`). The grant would fix that too. If it is not granted, this is a QUAL candidate.
3. **C-2, the dialog's 1:1 sentence.**
   - *Lean:* reuse the dialog unchanged. The sentence is worded as a condition ("I en institution, hvor …"), so it is true everywhere, and the screen cannot know the cap action (see above).
   - *Alternatives:*
     - The server serves the month's resolved cap action. That needs a backend task (the reserved id 15092), a REGEN and a `ux` follow-up. Given up: cadence, for a shorter dialog.
     - The browser derives it from the profile read. Rejected: it copies a server rule and is wrong for past or future months, after an organisation move, and for an unset value.
4. **The lens row for 15095.**
   - *Lean:* the same as TASK-15062's row (`:474`): 5α ✓, no security consult, 5a internal ✓ (Fable), no Codex. The task is frontend only, reuses a reviewed component, and adds no route. The four-eyes rule lives in the server, which had its security consult in TASK-15060.
   - If ruling 2 grants `Drawer.tsx`, the 5a reviewer should look at its three hosts.
5. **"Still employed" and the five days of grace after a last day.**
   - *Lean:* no client-side check on the employment date. The section shows wherever HR's drawer opens.
   - In practice the drawer opens until the leaver job switches the person off, from the sixth day after the last day (`OrgScopeValidator.cs:29-41`). That includes the five days of grace, when the server still admits HR (`:324-325`) and the manager can still act on the team overview.
   - *Alternative:* hide the action once the last day has passed. That needs an end-date read the drawer does not make today, and it would be a client-side authority rule. It would also open a five-day gap in which the manager may act but HR's screen hides the action.
   - The departed-person half after day five (OQ-W2d-1, QUAL-291) is untouched. QUAL-292 is unrelated.

**Also for you, not a ruling.** The vitest count at TASK-15062's merge GATE is not in the sprint log yet. The brief gives 1656, the count at fix c2 (R-5a-165), and says your prompt gives the merge number.

## Departures from TASK-15062's shape

1. **No REGEN, no `gen:api` step, no `api-types.ts` in the authorized files.** Nothing in the API changes. Gate step 4 checks that `api-types.ts` is unchanged.
2. **A list of facts, with kinds and expected values, inside the contract** (14 facts, the 14th conditional on Needs a ruling 2). The values follow from the drawer tests' fixed day, `2026-11-10`, and carry C-1. TASK-15062's brief listed only example mutations.
3. **A table of what the server answers HR, inside the contract.** TASK-15062's brief deferred that to TASK-15060's report.
4. **The brief itself names the never-extras, the "Not built" list and the likely shortcuts.** The plan's contract notes have no row for this task, and Block B requires them.
5. **The carried rulings are different:**
   - the carry itself;
   - R-5a-160 items 1 and 10, and R-5a-164 item 3;
   - the owner's question and answer;
   - the adjudication's OQ-W2e-2 text and four of its "told, not asked" items;
   - OQ-W2d-1, marked as not this task's;
   - R-5a-113.

   These replace TASK-15062's carry to TASK-15060 and its `SPRINT-150.md:7180` quote.
6. **Plan pastes.** Added: the lens table header with TASK-15062's row (to show the gap) and the Final + 3 row. Dropped: plan rules 3 and 9 and the REGEN paragraph, which concern contract changes. r3.1 pastes REF:104 and REF:205, with a note on REF:205's amendment; REF:317 concerns the recheck and is dropped.
7. **Three pastes start below their heading line,** so a pasted `#` or `###` does not break the brief's outline: the carry file's title, R-5a-160's two section titles, and the adjudication's OQ-W2e-2 title. Each title is named in the citation line instead. Both ends of every range were logged.
8. **The ADR-043 paste includes D6's S150 note** (`:352-359`). TASK-15062 pasted only `:352-353`, because the note did not exist then.
9. **The Report section gains an "Escape" item.** As instructed, there is no "Orchestrator rulings at dispatch" section and no revision history.
