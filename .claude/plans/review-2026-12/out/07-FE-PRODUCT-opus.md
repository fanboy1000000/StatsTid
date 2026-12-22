lens-model: claude-opus-5-6

### FE-PRODUCT-1: Stop the hours field from cutting "7:30" down to 7
- **Priority:** P1
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness (recorded hours feed absence, flex and pay)
- **Why it matters, in plain words:** The time fields accept clock text such as "7:30", so people will type the same in the hours fields next to them. There the app reads "7", saves 7 hours and flashes green as if all went well. The person loses half an hour of vacation, sickness or project time without being told. If we skip it, wrong hours keep arriving that look deliberate.
- **Concrete case:** Type `7:30` in a Ferie cell and press Tab. `parseFloat("7:30")` gives 7, so 7 is saved and the cell shows "7". Likewise `3:42` becomes 3 and `7,4,5` becomes 7.4. Text that cannot be read at all, such as "abc", is dropped, yet the cell still flashes "changed".
- **Where:** `frontend/src/lib/locale.ts:31-33`; `frontend/src/components/SkemaGrid.tsx` (`handleCellInput`, `handleCellBlur`); `frontend/src/components/SkemaDayPanel.tsx` (`handleAllocInput`)
- **The change:**
  - Make `parseDanishNumber` match the whole string, and return NaN for anything else.
  - Either convert `h:mm` to decimal hours or refuse it visibly. That is a small product choice.
  - While text is unreadable, hold the cell's save. Today the "7" typed on the way to "7:30" is already queued.
  - Mark the field `aria-invalid` with a Danish message, as the negative-number case does, and do not flash.
  - Test `7:30`, `7t`, `7,4,5` and `abc` in both the grid and the day panel.
- **Size:** S
- **Register status:** NEW

### FE-PRODUCT-2: Keep a stored work period while the person is still retyping it
- **Priority:** P1
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness (worked time drives flex and the rest rules)
- **Why it matters, in plain words:** If a day has two work periods and you pause while correcting one, the app saves the day with only the other. The half-finished period is deleted from the server, and the only sign is the word "ugyldig". The app already protects a day whose only period is half-typed, but not a day with a second, valid one. If we skip it, an afternoon's work can vanish through an interrupted edit.
- **Concrete case:** A day holds 08:00–12:00 and 12:30–16:00. Clear "16:00" to retype it, then wait over a second or close the panel. The page sends a whole-day replacement holding only 08:00–12:00. Reopening the day shows one period.
- **Where:** `frontend/src/pages/SkemaPage.tsx`, `handlePanelPeriodsChange` (about 1307-1342): invalid rows are skipped, and the "send nothing" guard runs only when `intervals.length === 0`
- **The change:**
  - Apply the existing half-typed guard whenever any row has text but is not a valid period, not only when none is valid.
  - Rows that are fully blank still count as removed.
  - On closing the panel with a half-typed row, say that the change was not saved.
  - Extend `SkemaPage.workTimeClear.test.tsx`, which today covers only days where every row is invalid.
- **Size:** S
- **Register status:** NEW (QUAL-252 mentions half-typed days only for a save that failed)

### FE-PRODUCT-3: Bulk approval must cover only the month and people on screen
- **Priority:** P1
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability (an approval is a leader's signature); domain correctness
- **Why it matters, in plain words:** A leader's ticks are remembered per person, not per month. Changing month carries them over, and searching hides ticked people without unticking them. "Godkend 5 valgte" can then approve months the leader never picked or cannot see. If we skip it, the approval record can say a leader approved something they did not choose.
- **Concrete case:**
  1. Tick five people in March and step to April. The button still says "Godkend 5 valgte", and pressing it approves April for each of them who is pending.
  2. Tick five, then search for one name. The button approves all five, four of them hidden.
- **Where:** `frontend/src/pages/approval/TeamOversigt.tsx:471` (`selected` keyed by employee), `:502-507` (month change clears nothing), `:561` (count), `handleBulkApprove` (about 706)
- **The change:**
  - Key the selection by `periodId`, and clear it and `bulkResults` on month change.
  - Take both the count and the targets from `pendingVisible`.
  - Test month change, search and status filter.
- **Size:** S
- **Register status:** NEW

### FE-PRODUCT-4: Show the leader the real approval deadline
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness (the deadline is month-end plus 5 days)
- **Why it matters, in plain words:** Teamoversigt tells leaders the deadline is the 10th of the month they are looking at. That date is hard-coded and wrong: it falls before the month has ended. The employee's own page shows the correct date, so the two screens disagree. If we skip it, leaders cannot trust the one date that tells them when to act.
- **Concrete case:** Open a submitted March 2026 row. It reads "lederfrist 10. marts 2026"; the real deadline is 5 April 2026.
- **Where:** `frontend/src/pages/approval/TeamOversigt.tsx:380`; the rule is in SharedKernel's `Calendar/InstitutionalDeadlines.cs`
- **The change:** Add `managerDeadline` to the team-overview row (the stored period deadline, else the shared calculation) and render it as Skema's footer does. Do not work it out again in the browser. Add a test with a fixed month.
- **Size:** S
- **Register status:** NEW

### FE-PRODUCT-5: Tell the leader which bulk approvals failed
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Usability; auditability (the leader's belief about what was approved)
- **Why it matters, in plain words:** When a bulk approval fails for some people, the summary leaves them out. If it fails for everyone, nothing is shown at all. A leader can walk away thinking the whole team is approved. If we skip it, unapproved months are found only when someone chases them.
- **Concrete case:** Tick four people; three succeed and one is refused with 403. The green message says "3 godkendt". If all four fail on a server error, no message appears.
- **Where:** `frontend/src/pages/approval/TeamOversigt.tsx`, `handleBulkApprove` (about 706-741): `error` outcomes are deliberately left out of the results
- **The change:** Record `error` as an outcome, mark the row, and always show a summary such as "3 godkendt · 1 kunne ikke godkendes: <navn>" in the error style. Keep it on screen until dismissed, not for 4 seconds. Test partial and total failure.
- **Size:** S
- **Register status:** NEW (the ROADMAP item on refusals for segregation of duties covers why a single approval was refused, not this silence)

### FE-PRODUCT-6: Refresh the balances and the working-time warnings after each save
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness (SYSTEM_TARGET § J: violations must give warnings visible to the employee)
- **Why it matters, in plain words:** The cards for remaining vacation and the working-time check load when the month opens and never again. After someone registers vacation, the card still shows the old balance. After a rest breach, the server's warning panel still looks clean, and a corrected breach stays listed. If we skip it, people plan and approve on stale figures.
- **Concrete case:** Open March with 10 vacation days left, register one and wait for the save. The card still says 10 until you change month or reload. Entering times that break the 11-hour rest leaves the server's warning panel unchanged in the same way.
- **Where:** `frontend/src/pages/SkemaPage.tsx:351-352` (takes only data and loading, although `useBalanceSummary` offers `refetch`); `frontend/src/hooks/useBalanceSummary.ts`; `docs/FRONTEND.md:259` says warnings are announced again after every save
- **The change:**
  - After the save queue settles successfully, refetch both once, debounced and without a loading flicker.
  - Take "Afholdt i <måned>" from the refreshed data.
  - In `useBalanceSummary`, clear the old month's data on failure, and show a "kunne ikke hentes" line.
  - Test one save followed by one refetch of each.
- **Size:** M
- **Register status:** NEW (build with QUAL-278, which covers only the hidden compliance error)

### FE-PRODUCT-7: Do not send the month when the last correction was refused
- **Priority:** P2
- **Kind:** design improvement
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Domain correctness; auditability (the employee signs off the month)
- **Why it matters, in plain words:** "Godkend måned" first saves what was just typed. If the server refuses that value, the page restores the old one and sends the month anyway. The employee has then signed something other than what they typed. They can reopen it until the leader approves, but only if they notice. If we skip it, wrong months carry the employee's own approval.
- **Concrete case:** Change a period so it overlaps another and press "Godkend måned" within a second. The save answers 422, the old times return, and if the restored month passes the send checks it is sent and locked.
- **Where:** `frontend/src/pages/SkemaPage.tsx:280-281` (`isNotFailed` treats a refusal as settled) and the approve handler (about 1550-1572)
- **The change:** For approval only, stop when a flush returns `refused`, keep the refusal message and add "Måneden er ikke sendt". Leave row-preference actions as they are. Update `docs/FRONTEND.md`, which records today's behaviour as intended, and add a test for each of the two flushes.
- **Size:** S
- **Register status:** NEW

### FE-PRODUCT-8: Never show "0,0 t" left while refusing to send the month
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Usability and UX
- **Why it matters, in plain words:** The page shows hours with one decimal but checks them with two. An employee can copy exactly the number on screen, be told 0,0 hours remain, and still be refused. Nothing in the day panel explains the gap. If we skip it, ordinary clock times lead to a dead end at month close.
- **Concrete case:** Enter 08:10–15:30, which is 7,33 hours but is shown as "7,3 t". Allocate 7,3 to a project. The panel shows amber "Resterende at fordele 0,0 t", and "Godkend måned" is refused over the remaining 0,03 t.
- **Where:** `frontend/src/components/SkemaDayPanel.tsx:366, 386, 446-464`; `frontend/src/components/SkemaGrid.tsx:201-203, 867`; the check is in `frontend/src/lib/allocation.ts`
- **The change:** Show two decimals for worked time, allocation and remainder whenever the second is not zero. Add a "Fordel resten" button that puts the exact remainder on a chosen project. Keep the shared tolerance. Test the 7,33 case end to end.
- **Size:** S
- **Register status:** NEW

### FE-PRODUCT-9: Require a reason when a leader rejects a month
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Auditability; domain correctness (SYSTEM_TARGET § H: "Rejection must include a reason")
- **Why it matters, in plain words:** The specification says a rejection must carry a reason, but the dialog calls it optional and the server accepts an empty one. The employee then sees "Afvist:" followed by nothing and does not know what to fix. The permanent record has no reason either. If we skip it, we collect decisions nobody can explain later.
- **Concrete case:** Reject a month with the box empty. The page posts `reason: ""`, and the server stores it. Skema's fallback "Ingen begrundelse" does not appear, because it handles a missing value and not an empty one.
- **Where:** `frontend/src/pages/approval/TeamOversigt.tsx:1096` and `handleReject` (about 655); `src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs:682` (that file has no blank check); `frontend/src/pages/SkemaPage.tsx:1834`
- **The change:** Refuse a blank reason on the server with a 400. In the dialog, remove "(valgfri)" and disable "Afvis" until there is text. Treat an empty stored reason as "Ingen begrundelse". Test both sides.
- **Size:** S
- **Register status:** NEW

### FE-PRODUCT-10: Show the server's Danish message instead of raw JSON
- **Priority:** P2
- **Kind:** defect
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Usability and UX
- **Why it matters, in plain words:** Several refusals already come with a clear Danish sentence from the server. The page discards it and prints the whole technical response. This happens in Skema, the most used screen, for a mistake as ordinary as overlapping times. If we skip it, users see code where a good explanation already exists.
- **Concrete case:** Save overlapping periods. The server sends "Arbejdsperioderne for 12-03-2026 overlapper hinanden.", and the page shows the full `{"error":"work_time_intervals_overlap",…}` text. Resubmitting an incomplete month from Mine perioder shows raw JSON with `missingDays`.
- **Where:** `frontend/src/lib/api.ts:84-94`; `frontend/src/hooks/useSkema.ts:508-510`; `frontend/src/pages/approval/MyPeriods.tsx:119, 133`
- **The change:**
  - Have the shared client parse the error body once and expose `code`, `message` and `body`.
  - Show `message` only for codes known to be Danish, since some 400 messages are still English.
  - Otherwise show a Danish general sentence. Never show raw text.
  - Test one Danish, one English and one non-JSON body.
- **Size:** M
- **Register status:** KNOWN QUAL-058. Still true, but the row is out of date: its line numbers have moved, and it does not say that ready Danish messages are being discarded. That makes a first step cheap.

### FE-PRODUCT-11: Remove the "Genåbn" button that can never work
- **Priority:** P3
- **Kind:** defect
- **Severity:** LOW
- **Invariant or trade-off touched:** Usability; the segregation-of-duties rule itself is right and stays
- **Why it matters, in plain words:** Leaders, HR and administrators see "Genåbn" on their own approved month. The server always refuses it, correctly, because nobody may undo the approval of their own month. If we skip it, the page keeps offering an action that ends in an English technical error.
- **Concrete case:** A local leader opens Skema for a month their own leader has approved and presses "Genåbn". The answer is 403, "self-reopen of an approved period is not permitted (segregation of duties)".
- **Where:** `frontend/src/pages/SkemaPage.tsx:1881-1890`; `src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs`, leader arm (about 1978-1987)
- **The change:** Remove the button for `APPROVED` in Skema, which only ever shows one's own month, and write "Kontakt din leder for at genåbne". Remove the role check this leaves unused, and update the tests.
- **Size:** S
- **Register status:** NEW

### FE-PRODUCT-12: Do not re-save a whole-day absence when someone only tabs past it
- **Priority:** P3
- **Kind:** defect
- **Severity:** LOW
- **Invariant or trade-off touched:** Domain correctness; auditability (events for edits nobody made)
- **Why it matters, in plain words:** Leaving a whole-day cell always sends the day's full hours again, even if nothing was typed. Usually that is a needless save. If the person's planned hours have changed since, it quietly changes the booking. If we skip it, moving through the grid by keyboard can alter records.
- **Concrete case:** A care day is stored as 3,7 hours on a day now planned at 7,4. Tab into the cell and out again: 7,4 is posted.
- **Where:** `frontend/src/components/SkemaGrid.tsx`, `handleCellBlur` (about 606-620)
- **The change:** Run the blur fill only when `editing.raw !== editing.initial`. Check it still covers a first entry, where `initial` is empty. Test focus plus Tab with no typing, expecting no `onCellChange`.
- **Size:** S
- **Register status:** NEW

### FE-PRODUCT-13: Make the leader table and the Skema grid usable by keyboard and screen reader
- **Priority:** P3
- **Kind:** defect
- **Severity:** LOW
- **Invariant or trade-off touched:** Usability; accessibility is a legal requirement for the target product
- **Why it matters, in plain words:** Sorting the team list works only with a mouse, because the headings are not buttons. In the Skema grid, row names and day headings are not marked as headings, so a screen reader reads numbers without their context. If we skip it, these patterns get copied into new tables.
- **Concrete case:** In Teamoversigt, press Tab through the page. Focus never lands on "Medarbejder", "Status", "Norm" or "Flex", so the list cannot be sorted without a mouse.
- **Where:** `frontend/src/pages/approval/TeamOversigt.tsx:868-872`; `frontend/src/components/SkemaGrid.tsx:648, 801`
- **The change:** Put a `<button>` inside each sortable heading and set `aria-sort` on the active one. Use `scope="col"` for day headings and `<th scope="row">` for row names. Test sorting by keyboard.
- **Size:** S
- **Register status:** NEW as specific instances; the general ROADMAP "Accessibility (WCAG)" item stands

### FE-PRODUCT-14: Correct the English and misspelled Danish texts, and guard against new ones
- **Priority:** P3
- **Kind:** defect
- **Severity:** LOW
- **Invariant or trade-off touched:** Usability and UX
- **Why it matters, in plain words:** The first thing a user sees after a wrong password is English. Other screens write "naegtet" and "Overtraedelse" instead of using æ, ø and å. Each is a small fix, but together they make the product look unfinished. If we skip it, the same spellings keep being copied.
- **Concrete case:** Log in with a wrong password: "Invalid credentials". Open a page without access: "Adgang naegtet … Gaa til forsiden".
- **Where:** all under `frontend/src/`: `contexts/AuthContext.tsx:104`; `pages/ForbiddenPage.tsx:11-16`; `pages/NotFoundPage.tsx:16`; `components/ComplianceWarnings.tsx:73`; `pages/approval/MyPeriods.tsx:21`; `pages/delegation/DelegationPage.tsx:82`; `components/ui/Spinner.tsx:12`; `components/ui/Dialog.tsx:43`; `components/ui/Toast.tsx:78`. The same misspellings outside this slice: `lib/entitlementConstants.ts:46`, `components/config/ProfileEditor.tsx:307`, `pages/admin/EntitlementConfigEditor.tsx:429`
- **The change:** Correct the texts. Add a small test that scans visible strings for a short list of known misspellings. A general search for "ae/oe/aa" would give false alarms.
- **Size:** S
- **Register status:** NEW

### FE-PRODUCT-15: Correct comments and docs that promise or describe things that are not there
- **Priority:** P3
- **Kind:** doc drift
- **Severity:** MEDIUM
- **Invariant or trade-off touched:** Architectural integrity (the documents that brief new work)
- **Why it matters, in plain words:** Two comments say typed hours survive a login that runs out. They do not: the page reloads and the hours are gone. The frontend guide also lists screens that were deleted. If we skip it, someone will build on a protection that does not exist.
- **Concrete case:** Type hours after the 8-hour login has ended. The save gets 401, `handle401()` clears the login and reloads, and the value is lost, while `useSkema.ts` says an expiry "never discards typed cells". `docs/FRONTEND.md` still lists `ApprovalDashboard`, `ApprovalDetailPanel` and `OversightPage`.
- **Where:** `frontend/src/hooks/useSkema.ts:75-82`; `frontend/src/pages/SkemaPage.tsx` (about 937-939); `frontend/src/lib/api.ts:77-81`; `frontend/src/hooks/useBalanceSummary.ts` (comment naming ApprovalDetailPanel); `docs/FRONTEND.md` (page tree and routes table); `frontend/src/hooks/useApprovals.ts`
- **The change:** Say that 401 reloads and loses unsent values, citing QUAL-303; only 403 keeps them. Bring the page tree and routes table in line with `App.tsx`. Delete `useApprovals.ts`, which only `approvalTypedWire.test.ts` still imports by that path, after a final check for other callers.
- **Size:** S
- **Register status:** NEW for the comments and docs; the lost value itself is KNOWN QUAL-303, postponed by the owner, and that row is accurate

slice-summary: 15 suggestions (P1 3, P2 7, P3 5); the one thing to do first: Stop the hours field from cutting "7:30" down to 7
