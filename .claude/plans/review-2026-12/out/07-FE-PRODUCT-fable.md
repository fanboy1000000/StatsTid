reviewed-by-model: claude-fable-5-2

Coverage: I read the Skema page, hook, grid, day panel and row manager, Teamoversigt, MyPeriods, Årsoversigt, Vikariering, the layout and guards, `lib/api.ts`, `pageSaves.ts`, `AuthContext.tsx`, the UI primitives and about half the hooks in full. The admin-only hooks (except `useEditPerson`) and most test files were only sampled. Nothing was run; every item below is from reading code. QUAL-242, QUAL-303, QUAL-058, QUAL-278 and QUAL-046 are known and are not re-reported.

### FE-PRODUCT-1: Clear the bulk-approve selection when the leader changes month, and approve only what is ticked and visible
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM (the Orchestrator may argue HIGH: approval is the gate before payroll)
- **Invariant or trade-off touched:** Domain correctness (the approval gate); Auditability (the trail says the leader approved)
- **Why it matters, in plain words:** A leader's ticks belong to the month they were looking at. Today the ticks are remembered per person, not per person and month. After stepping to another month, "Godkend N valgte" approves that other month for the same people. The count on the button can also be wrong.
- **Concrete case:** In March the leader ticks "Vælg alle" (5 people) and presses "Næste →". In April, 2 of those 5 have a pending month. The button still reads "Godkend 5 valgte"; pressing it approves the 2 April months, which were never ticked in April. The same happens with a search: tick all, type a name, and the hidden ticked rows are still approved, because the loop runs over `rows`, not `view`.
- **Where:** `C:\Users\b200895\source\repos\StatsTid\frontend\src\pages\approval\TeamOversigt.tsx:471` (state keyed by `employeeId` only), `:502-507` (month step never resets it), `:561` (count), `:707` (targets taken from `rows`)
- **The change:** Reset `selected` and `bulkResults` when `ym` changes. Derive the bulk targets and the count from rows that are ticked, pending and in the current `view`. Add a vitest: tick in March, step to April, assert nothing is ticked and no bulk button shows.
- **Size:** S
- **Register status:** NEW

### FE-PRODUCT-2: Show the real leader deadline in Teamoversigt instead of a hard-coded "10."
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM (misinforms a reader)
- **Invariant or trade-off touched:** Domain correctness (the deadline is also the ratified payroll export cutoff); Usability
- **Why it matters, in plain words:** The leader's expanded row states a deadline the system does not hold. The server stamps the leader deadline as month end plus 5 days. The screen prints "10." followed by the month on screen. The employee's own Skema footer shows the true date, so the two screens disagree.
- **Concrete case:** For March 2026 the leader sees "Indsendt 29. marts 2026 · lederfrist 10. marts 2026", a date before the month was sent. The stamped deadline is 5 April 2026 (`InstitutionalDeadlines.ApproveDays = 5`), which is what `SkemaPage.tsx:1871` shows the employee.
- **Where:** `C:\Users\b200895\source\repos\StatsTid\frontend\src\pages\approval\TeamOversigt.tsx:380`; `C:\Users\b200895\source\repos\StatsTid\src\SharedKernel\StatsTid.SharedKernel\Calendar\InstitutionalDeadlines.cs:52,63`
- **The change:** Add `managerDeadline` to the team-overview row contract (`TeamOverviewEmployeeRow` does not carry it today) and render that. Until then, remove the invented date. Pin with a test that the text equals the served date.
- **Size:** S (one contract field, one line of UI)
- **Register status:** NEW

### FE-PRODUCT-3: Stop a whole-day absence cell from saving when it is only focused and left
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM (changes behaviour; a stored value can change without a keystroke)
- **Invariant or trade-off touched:** Domain correctness (stored absence hours); Auditability (writes with no user intent); Usability
- **Why it matters, in plain words:** Tabbing is the only keyboard route through the grid. On a "hele dage" row, merely entering and leaving a filled cell sends a save of the day's full-day value. If the stored value equals it, that is a needless write. If it differs, the stored value is silently replaced.
- **Concrete case:** A care day is stored as 3,7 t on a day whose full-day basis is now 7,4 t (the case `useSkema.ts:1388-1389` itself describes). The employee tabs across the row. `handleCellFocus` seeds `editing.raw = "3,7"`; `handleCellBlur` sees a positive number on a `fullDayOnly` row and calls `onCellChange(row.key, dateKey, 7.4)`. One second later a POST replaces 3,7 with 7,4. If the server now refuses it (quota, eligibility), the employee gets a refusal alert for something they never typed.
- **Where:** `C:\Users\b200895\source\repos\StatsTid\frontend\src\components\SkemaGrid.tsx:608-621` (no check that anything was typed); `:513-524` (focus seeds the text). No test covers "focus then blur, no typing" in `components/__tests__/SkemaGrid.test.tsx`.
- **The change:** In the blur backstop, snap only when `editing.raw !== editing.initial` and the committed value differs from the basis. Add the missing test: focus and blur on a filled full-day cell calls `onCellChange` zero times. (Whether the server writes an event for an unchanged re-save was not checked; `SkemaEndpoints.cs:1677` suggests it tolerates one.)
- **Size:** S
- **Register status:** NEW

### FE-PRODUCT-4: Let a shift end at midnight without losing a minute
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM (hours that feed flex and pay; systematic for night workers)
- **Invariant or trade-off touched:** Domain correctness
- **Why it matters, in plain words:** Skema cannot accept "24:00", so a night shift is typed as 22:00–23:59 plus 00:00–06:00. Since S148 the rest check reads 23:59 as midnight. The hours sum does not: the first part counts 1,98 t. The employee must allocate 1,98 t to a project (shown as "2") and is one minute short every night, or allocates 2 t and cannot send the month.
- **Concrete case:** Day D: 22:00–23:59, project cell 2. `periodsTotalHours` gives 1.98; `classifyAllocation(1.98, 2)` is "over" (0.02 ≥ 0.005). The panel shows "Overfordelt +0,0 t" (the 0,02 rounds away on screen). The send is then refused with "Registrér arbejdstid for de 0,02 t for …". Twenty such nights are about 0,3 t short against the norm.
- **Where:** `C:\Users\b200895\source\repos\StatsTid\frontend\src\hooks\useSkema.ts:712-720` (hours over 23 refused), `:744-752` (sum), `:861-876` (the rest side already reads 23:59 as end of day); `C:\Users\b200895\source\repos\StatsTid\frontend\src\components\SkemaGrid.tsx:165-178`
- **The change:** Choose one convention and apply it to the hours sum on both sides. Either accept "24:00" as an end, or count an end at 23:59 as end of day in the hours as the rest rule does. The server's interval sum and the allocation gate must follow in the same change (`ApprovalEndpoints.cs` `SumIntervalHours`; not read in this slice, so confirm there). Add a row to the shared parity table.
- **Size:** M
- **Register status:** NEW (S148 fixed the rest side only; no row covers the hours side)

### FE-PRODUCT-5: Tell the leader when a bulk approval fails
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM (a silent failure on an approval action)
- **Invariant or trade-off touched:** Usability; Domain correctness (the leader believes months are approved)
- **Why it matters, in plain words:** In a bulk approval, a month the server refuses or cannot process is left out of the result message. If some succeed, the message is green and names only those. If all fail, there is no message at all.
- **Concrete case:** Five ticked, the server answers 500 (or 403) for all five. The `'error'` outcome is not recorded, `parts` is empty, no toast shows, and the button returns to "Godkend 5 valgte". With 3 accepted and 2 refused, the toast reads "3 godkendt" in the success style.
- **Where:** `C:\Users\b200895\source\repos\StatsTid\frontend\src\pages\approval\TeamOversigt.tsx:713-739` (the comment at `:722` drops the error on purpose)
- **The change:** Count errors and add "N kunne ikke godkendes" to the toast in the error style, including when it is the only part. Mark those rows like the "Ændret" marker. This pairs with the ROADMAP item on naming the segregation-of-duties reason.
- **Size:** S
- **Register status:** NEW (the ROADMAP row "Teamoversigt: say why an approval was refused" covers the single approve's wording, not the silent bulk)

### FE-PRODUCT-6: Refresh the balance cards and the working-time warnings after a save
- **Priority:** P2
- **Kind:** design improvement (stale information shown as current)
- **Severity:** MEDIUM (misinforms a reader)
- **Invariant or trade-off touched:** Usability
- **Why it matters, in plain words:** After an employee registers a holiday, the flex figure "Denne måned" moves at once, but the Ferie card beside it keeps the old remaining balance and the old "Afholdt i marts". The "Arbejdstidskontrol" warnings also stay as they were when the month was opened. One strip mixes live and stale numbers with no sign of which is which.
- **Concrete case:** Open March with 10 holiday days left, type 7,4 in Ferie on 12 March and wait for the save. The card still shows 10 dage and "Afholdt i marts 0 t" until the month is changed or the page reloaded. A 48-hour or rest warning also remains after the hours behind it are corrected.
- **Where:** `C:\Users\b200895\source\repos\StatsTid\frontend\src\pages\SkemaPage.tsx:351-352` (neither `refetch` is taken), `:1513` (`monthAbsenceUsage` from served `data`, not local cells); `C:\Users\b200895\source\repos\StatsTid\frontend\src\components\BalanceSummary.tsx:190-192` (a failed balance read renders nothing, with no message)
- **The change:** After a successful save settles (debounced), re-read `/summary` and the compliance result. Derive "Afholdt i <måned>" from the local cells as the flex delta already is. Say when the balance could not be read. QUAL-278 is the compliance twin of that last part.
- **Size:** M
- **Register status:** NEW (QUAL-278 covers only the failed compliance read)

### FE-PRODUCT-7: Keep a refusal message on screen until the person has seen it
- **Priority:** P3
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Usability (no silent loss of input)
- **Why it matters, in plain words:** When the server refuses an absence, the cell is put back and an alert says why. Every later save clears those three alerts the moment it starts. If two saves go out back to back, the alert is wiped before it is ever drawn.
- **Concrete case:** The employee types a holiday day over quota and a work period, then clicks "Godkend måned" within a second. The cell save is refused (422): the alert is set and the cell reverts. The flush then fires the work-time save, whose first lines clear the alert in the same tick. A refusal counts as "settled", so the month is sent without the holiday and with no explanation, unless the coverage check happens to catch the day. "Log ud" and month navigation fire the same pair.
- **Where:** `C:\Users\b200895\source\repos\StatsTid\frontend\src\hooks\useSkema.ts:438-440`; `C:\Users\b200895\source\repos\StatsTid\frontend\src\pages\SkemaPage.tsx:1558-1561`, `:1219-1234`
- **The change:** Give the typed refusals the same lifetime as `actionError`: cleared by dismissal or by a later success covering the same day, never by the start of an unrelated save. Carry the month and day so a refusal that lands after navigation is labelled.
- **Size:** S
- **Register status:** NEW

### FE-PRODUCT-8: Make the hours parser strict, and do not flash green on a rejected entry
- **Priority:** P3
- **Kind:** defect
- **Severity:** MEDIUM (a typed value is saved as a different number)
- **Invariant or trade-off touched:** Domain correctness at entry; Usability
- **Why it matters, in plain words:** The hours fields use JavaScript's lenient number reader, which stops at the first character it does not understand and keeps what came before. An employee who types hours and minutes gets a different number saved, with no warning. An entry that cannot be read at all gets the green "saved" flash while the old value returns.
- **Concrete case:** "7:30" in a project cell: `parseFloat("7:30")` is 7, so 7 hours are saved. "7.30" saves 7,3 (7 h 18 min). "1e2" saves 100. "abc" over a stored 5: nothing is sent, the cell shows 5 again on blur, and it flashes green because the raw text differs from the initial text.
- **Where:** `C:\Users\b200895\source\repos\StatsTid\frontend\src\lib\locale.ts:31-33`; `C:\Users\b200895\source\repos\StatsTid\frontend\src\components\SkemaGrid.tsx:545-546`, `:623-625`; `C:\Users\b200895\source\repos\StatsTid\frontend\src\components\SkemaDayPanel.tsx:260`
- **The change:** Accept only `^\d{1,3}([.,]\d{1,2})?$` (an optional leading minus is allowed only so the negative message can fire). Flag anything else inline as the negative case is flagged, with a Danish reason. Flash only when the committed value changed.
- **Size:** S
- **Register status:** NEW

### FE-PRODUCT-9: Correct the comments that say something the code does not do
- **Priority:** P3
- **Kind:** doc drift
- **Severity:** MEDIUM (misinforms a reader; the first one asserts a guarantee that does not hold)
- **Invariant or trade-off touched:** Auditability of intent (PAT-032: comments say what is true now)
- **Why it matters, in plain words:** A reader planning the session-expiry work (QUAL-303) will find comments stating the problem is already handled. Others point at files that were deleted.
- **Concrete case:**
  - `useSkema.ts:79-81` and `SkemaPage.tsx:937-939` say a 401 keeps the typed cells ("a mid-edit session expiry never discards typed cells"). `api.ts:41-45,77-80` clears the login and reloads the page on that 401, which discards them. This is QUAL-303 itself.
  - `useSkema.ts:1075` and `useBalanceSummary.ts:77` name `ApprovalDetailPanel` as a consumer; `TeamOversigt.tsx:610` says "mirrors ApprovalDashboard.tsx:230". Both files are deleted.
  - `SkemaGrid.tsx:153` cites "lines 109-122 above", which are now prop declarations.
  - `SkemaGrid.tsx:88-91` says a prop is accepted "until TASK-7205 swaps the page"; that swap shipped.
  - `locale.ts:27-30` says "Returns null for empty input"; the function returns `NaN`.
- **Where:** as listed, all under `C:\Users\b200895\source\repos\StatsTid\frontend\src\`
- **The change:** Reword each to the present truth. For the first, write "kept in local state, but the shared 401 handler reloads the page: QUAL-303".
- **Size:** S
- **Register status:** NEW (touches KNOWN QUAL-303, whose row is right; these comments contradict it). Also: QUAL-058's row cites `api.ts:68-78,576-593`; the code is now at `:84-94` and `:630-647`.

### FE-PRODUCT-10: Fix the Danish texts an employee actually meets
- **Priority:** P3 (the mock-up notice alone is worth doing now)
- **Kind:** defect
- **Severity:** LOW to MEDIUM
- **Invariant or trade-off touched:** Usability (Danish texts)
- **Why it matters, in plain words:** The first screen answers a wrong password in English. A notice in the row manager calls the product a mock-up. Several labels are spelled without æ, ø, å.
- **Concrete case:**
  - Wrong password shows "Invalid credentials"; a server fault shows "Login failed: HTTP 500"; no network shows "Failed to fetch" (`contexts/AuthContext.tsx:104`, shown by `pages/LoginPage.tsx:26,57`).
  - "Bemærk: kataloget over fraværstyper er ikke komplet i denne mock-up." (`components/SkemaProjectManager.tsx:328`).
  - "Overtraedelse" (`components/ComplianceWarnings.tsx:73`), "Maanedlig" (`pages/approval/MyPeriods.tsx:21`), "Annuller den foerst" (`pages/delegation/DelegationPage.tsx:82`).
  - The dialog and toast close buttons are announced as "Close" (`components/ui/Dialog.tsx:43`, `components/ui/Toast.tsx:78`), while Alert says "Luk besked".
  - The header shows the raw role code, for example "LocalLeader" (`components/layout/Header.tsx:81`).
  - `pages/HealthDashboard.tsx:46,51` is in English.
- **Where:** as listed, all under `C:\Users\b200895\source\repos\StatsTid\frontend\src\`
- **The change:** Danish strings for the three login outcomes, keyed on status. Delete the mock-up notice, or replace it with a true sentence about særlige feriedage (QUAL-235). Fix the spellings. Use "Luk" on the two close buttons. Map the role code to a Danish role name.
- **Size:** S
- **Register status:** KNOWN in general (ROADMAP "Mobile access, error messages and the user manual", E12: "Danish labels throughout"). That row has no list; this is the list, and the mock-up notice and the login errors are not named anywhere.

### FE-PRODUCT-11: Give the accessibility backlog row its first concrete worklist
- **Priority:** P3
- **Kind:** design improvement
- **Severity:** MEDIUM as a family
- **Invariant or trade-off touched:** Usability (accessibility; a legal requirement at the design target)
- **Why it matters, in plain words:** The ROADMAP holds one line, "Accessibility (WCAG)", with nothing to do under it. These are the defects a keyboard or screen-reader user meets on the two main screens.
- **Concrete case:**
  - A red absence cell gives its reason only in a `title` tooltip, which keyboard and touch users never see (`SkemaGrid.tsx:701-703`). Teamoversigt's own comment at `:974` states that rule for itself.
  - Each day button is named "Registrér arbejdstid 2026-03-12". That name replaces the ✓ or the missing hours, so a screen reader cannot hear which days are unallocated (`SkemaGrid.tsx:879-889`).
  - The month grid's row labels are `<td>`, not `<th scope="row">`, and the table has no caption (`SkemaGrid.tsx:648,792-808`). Årsoversigt does this correctly.
  - Teamoversigt's sortable headers are `<th onClick>`: not reachable by keyboard, no `aria-sort` (`TeamOversigt.tsx:868-872`).
  - Teamoversigt's toast is inserted with its text (against the FRONTEND.md live-region pattern). Error toasts vanish after 4 seconds, and an earlier toast's timer can remove a later one (`TeamOversigt.tsx:497-500,775-779`).
  - The grid has about 31 tab stops per row and no arrow-key movement.
  - Every period row's inputs are labelled only "Fra" and "Til" (`SkemaDayPanel.tsx:350,363`).
- **Where:** as listed, under `C:\Users\b200895\source\repos\StatsTid\frontend\src\components\` and `...\pages\approval\`
- **The change:** One UX task: a visible or `aria-describedby` reason for invalid cells; state and a Danish date in the day button's name; row headers and a caption; buttons with `aria-sort` in the sortable headers; an always-mounted toast region, with errors that stay until dismissed. Arrow-key navigation is a separate M.
- **Size:** M
- **Register status:** KNOWN in general (ROADMAP "Accessibility (WCAG)"), which names none of these. FRONTEND.md's "Known gap" names only Teamoversigt's per-line `role="status"`.

### FE-PRODUCT-12: Delete the code only tests keep alive
- **Priority:** P3
- **Kind:** simplification
- **Severity:** MEDIUM (misleads a future change)
- **Invariant or trade-off touched:** Architectural integrity (one save path, one classification rule)
- **Why it matters, in plain words:** Several pieces have no caller in the product and survive only because a test imports them. One is a second copy of the save classification the page deliberately moved away from.
- **Concrete case:**
  - `useSkema().saveMonth` (`hooks/useSkema.ts:524-560`) classifies absence versus project at send time from a ref. The page uses `saveBatch` with the classification fixed when the edit was queued (`SkemaPage.tsx:258-267`). Only tests call `saveMonth`.
  - `hooks/useApprovals.ts`: all four hooks are called only by `hooks/__tests__/approvalTypedWire.test.ts`.
  - `components/WeekGrid.tsx` is still on disk.
  - `SkemaGrid`'s `onWorkIntervalsChange` prop and `ComplianceWarnings`' `hideTitle` are unused.
  - `/tid/mine-perioder` (`MyPeriods`) has no link anywhere in the product.
- **Where:** as listed, under `C:\Users\b200895\source\repos\StatsTid\frontend\src\`
- **The change:** Delete `saveMonth` and move its tests onto `saveBatch`. Delete `useApprovals.ts` and its typed-wire cases, `WeekGrid` and the two props. For MyPeriods, decide whether to link it from Skema's footer or remove it.
- **Size:** S
- **Register status:** KNOWN QUAL-046 for WeekGrid (the row still reads "→adjudication" and the file is still there). NEW for the rest.

### FE-PRODUCT-13: Bring docs/FRONTEND.md back in line with the routes and files that exist
- **Priority:** P3
- **Kind:** doc drift
- **Severity:** MEDIUM (this document is handed to the UX agent as truth)
- **Invariant or trade-off touched:** the enforcement layer (agent prompts built on it)
- **Why it matters, in plain words:** An agent briefed from this file is told about pages and behaviour that are gone.
- **Concrete case:**
  - `:166` routes `/tid/oversigt` to `OversightPage` "being replaced"; `App.tsx:92` routes it to `ArsoversigtPage`.
  - `:169` says `ApprovalDashboard` is "retained dead-but-tested"; `:378` lists `ApprovalDashboard` and `ApprovalDetailPanel`. Both are deleted.
  - `:146` gives Administration's first route as `/admin/ledelseslinjer`; `TopNav.tsx:16` has `/admin/organisation-medarbejdere`.
  - `:151-155` omits the sidebar's Overtid forhåndsgodkendelse, Opfølgning and Ansættelseshistorik, and lists "Medarbejder administration".
  - `:233` says `login(token)`; the code is `login(username, password)`.
  - `:198` describes `useApprovals` as "submit, approve, reject, reopen"; it holds four reads with no product caller.
  - `:366` says "28 data-fetching hooks" where `:225` says 33.
- **Where:** `C:\Users\b200895\source\repos\StatsTid\docs\FRONTEND.md`
- **The change:** One Orchestrator docs pass against `App.tsx`, `Sidebar.tsx` and `TopNav.tsx`. Consider generating the route table from `App.tsx` so `tools/check_docs.py` can gate it.
- **Size:** S
- **Register status:** KNOWN-BUT-CHANGED QUAL-083 (that row covers only WeekGrid and the styles folder; the drift is now much wider)

### FE-PRODUCT-14: Let HR remove an email address
- **Priority:** P3
- **Kind:** defect
- **Severity:** LOW to MEDIUM (the screen reports a save that did nothing)
- **Invariant or trade-off touched:** Usability; data correctness of personal data (erasure of a field)
- **Why it matters, in plain words:** HR empties the email field and saves. The section is marked saved, but the address is still stored.
- **Concrete case:** `email: input.stamdata.email || undefined` leaves the field out of the request. The server then keeps the old value (`newEmail = request.Email ?? lockedUser.Email`). The section is marked "committed".
- **Where:** `C:\Users\b200895\source\repos\StatsTid\frontend\src\hooks\useEditPerson.ts:220`; `C:\Users\b200895\source\repos\StatsTid\src\Backend\StatsTid.Backend.Api\Endpoints\AdminEndpoints.cs:2198`
- **The change:** Decide the contract (an empty string or an explicit null means "remove"), send it from the hook and honour it on the server. Add a test on each side.
- **Size:** S
- **Register status:** NEW (crosses into slices 5 and 8)

### FE-PRODUCT-15: Vikariering: pick the stand-in by name and show dates in Danish
- **Priority:** P3
- **Kind:** design improvement
- **Severity:** LOW
- **Invariant or trade-off touched:** Usability
- **Why it matters, in plain words:** A leader delegating approvals must type a colleague's internal id from memory. The active delegation is then shown as that id and two machine-format dates. A typing mistake produces the server's raw English refusal.
- **Concrete case:** The field asks for "Vikarierende leder (ID)" with placeholder "f.eks. EMP002". The card shows "Gyldig fra: 2026-03-01". A wrong id shows the response body as text.
- **Where:** `C:\Users\b200895\source\repos\StatsTid\frontend\src\pages\delegation\DelegationPage.tsx:79-85,150-160,193-204`
- **The change:** Replace the free-text id with a search over the people the leader may delegate to (the admin page's search hook is a model). Show name and id. Format dates as in Teamoversigt. Map the 400 scope refusal to a Danish sentence. Use the kit's Button, Input and Alert: this page and MyPeriods are styled by hand, outside the design system.
- **Size:** M
- **Register status:** NEW (the raw error text is KNOWN QUAL-058)

slice-summary: 15 suggestions (P1 0, P2 6, P3 9); the one thing to do first: Clear the bulk-approve selection when the leader changes month, and approve only what is ticked and visible
