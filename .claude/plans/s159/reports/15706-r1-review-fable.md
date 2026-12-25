reviewed-by-model: claude-fable-5-2
verdict: APPROVED-WITH-WARNINGS

Refinement review, TASK-15706, draft 1 (`C:\Users\b200895\source\repos\StatsTid\.claude\plans\s159\refinement\REFINEMENT-15706-r1.md`), cycle 1. Code was read, not run. Short paths as in the draft (`I/`, `E/`, `SK/`).

**What holds (checked in code).**
- **Double counting (question 2):** `pending_used_delta` cannot be counted twice or missed. It is set to "sum of rows minus `used`", never incremented (`I/EntitlementBalanceRepository.cs:346`), and a re-settlement moves it into `used` and leaves 0 (`Services/SettlementReversalQuotaUse.cs:164-173`).
- **Paid out or forfeited days** never touch `used` (ADR-033 D6 clarification), so they cannot create a false debt.
- **The close is off** by default (`I/SettlementCloseService.cs:313`), and a hire-date correction does write a correction-list row for a settled year (`E/EmploymentDateEndpoints.cs:405-410`).
- **A new decision table (question 5)** is the smallest sound store: with the close off there is no settlement row to carry the decision. The simplification is in the state rule (W1), not the table.

WARNING W1: "Given up, then smaller" lets a new debt disappear
In plain words: A waiver of 3.01 days silently covers any later debt up to 3.01 days, even one with a different cause that nobody decided on.
Invariant / Trade-off: Domain correctness; the owner's promise "stays on HR's list until it is decided".
Location: draft lines 69 and 80 (state table row 4, example 4's last sentence).
Concrete case: HR gives up Mette's 3.01 days. The hire-date correction is undone (debt 0). Later 2 vacation days are backdated into the year, so she owes 2.00. 2.00 < 3.01 gives "decided", and the case never reaches the list.
Fix: A case is "decided" only when today's days equal the days at the decision; any other number is "changed", for both outcomes. The table drops to four rows and also covers "grows after given up".
If we skip it: A debt nobody looked at is recorded as forgiven.

WARNING W2: A finished leaving year is never shown while the close is off (ruling 26b)
In plain words: Leaving out the running leaving year is defensible, because it needs the leaving rules and last-pay set-off. Leaving it out once that year has ended is not: it is then "an earlier vacation year" in the owner's words.
Invariant / Trade-off: Domain correctness; the owner's decision of 2026-12-25.
Location: draft line 44 ("The leaving year is not in it; it has its own row") and line 169.
Concrete case: Close off, which is today's default. Jonas leaves 15 November 2026 with 10 days taken and 5.2 earned in 2026/27. No TERMINATION row is ever written. On 1 September 2027 he owes 4.8 days from an earlier year, and the list is empty forever.
Fix: Exclude the leaving year only while an active TERMINATION row carries it; otherwise include it once finished. The reader already caps earning at the last day (`I/VacationSettlementService.cs:1933-1937`). Add a criterion; keep the register row for the running year.
If we skip it: The promise fails for every leaver until go-live.

WARNING W3: The SQL prefilter can lose cases in two ways
In plain words: "More taken than brought in" is safe only if "taken" includes later corrections, and only for people with no stored decision.
Invariant / Trade-off: Domain correctness.
Location: draft line 44; `I/EntitlementBalanceRepository.cs:297-311` (a row created in a settled year has `used` = 0 and everything in pending).
Concrete case: (a) A year is settled with `used` 0. Then 25 days are backdated (pending 25) and the hire date is corrected to 1 August 2026 (earned 2.08). She owes 22.92, but `used > carryover_in` is 0 > 0, so the row is dropped. (b) Jonas's 2.12 days are "claimed back", then all his vacation days are re-registered as sickness. `used` is 0, the prefilter drops him, and the "claim is too large" state never shows.
Fix: Filter on `used + pending_used_delta > carryover_in`, and always add every person-year that has a decision row. Add a criterion for each; criterion 4 does not catch (a) if its fixture already has `used` above the days brought in.
If we skip it: The cases the list exists for are silently missing.

WARNING W4: The leader gets the debt through the balance, and criteria 15 and 16 contradict each other
In plain words: Step 6 makes a settled year's balance show the minus while undecided. The same call answers a leader, so the leader sees the debt, and sees it flip to 0 when HR decides.
Invariant / Trade-off: Security and access control; ADR-033 D6 clarification ("remaining = 0 … not a live recompute").
Location: draft lines 48, 129, 153-154; `E/BalanceEndpoints.cs:102-109`, `:374-405`.
Concrete case: Mette's leader requests her sent September balance for 2025/26 and gets −3.01, then 0 after the decision. Criterion 15 says "gets no debt"; criterion 16 demands the minus.
Fix: State who gets the minus (leader tier keeps the recorded 0, or the owner accepts it under assumption 2), and what a decided year shows. Make the ADR-033 note an amendment of the balance-reader sentence, not only a note about the list. Ruling 26c's condition "no conflict" is not met in the letter.
If we skip it: Either the builder picks, or a pay matter leaks to the leader.

WARNING W5: Three texts say more than the sources
In plain words: The wording calls agreed advance vacation something the person had no right to, speaks of claiming days back, and calls a withdrawn claim forgiven.
Invariant / Trade-off: Domain correctness (dossier points 2 and 3a); usability.
Location: draft lines 89, 115, 117, 94 with 73.
Concrete case: (1) Ali took vacation agreed in advance. "Mere, end du havde ret til" is false: the bill on § 15 says the pay was owed. (2) "Kræve de 3,01 dage tilbage" reads as days taken from next year, which the dossier says should not happen. (3) After example 4, the status is "Eftergivet" and the employee reads "besluttet ikke at kræve de 0 dage tilbage", though nothing was ever owed.
Fix: "…flere feriedage, end du optjente"; "kræve løn tilbage for 3,01 feriedage"; a separate status and employee text for a withdrawn claim ("Kravet er trukket tilbage").
If we skip it: The employee's own page states a legal position no source supports.

WARNING W6: The live figure understates when the settlement moved or paid days
In plain words: If the year was settled with days moved on or paid out, a later correction shows only the part below zero.
Invariant / Trade-off: Domain correctness; auditability.
Location: criterion 3 and risk 4; `I/SettlementReversalService.cs:258-273` (a row that moved days cannot be reversed).
Concrete case: Earned 25, taken 22, 3 days moved to 2026/27. After the correction earned is 21.99. The list says 0.01; she still holds 3 unearned days next year. HR gives up 0.01 believing that is all, and the year cannot be settled again.
Fix: Show "3 dage overført / udbetalt ved opgørelsen" on the row with a pointer to the correction list. State the expected number in criterion 3. Name moved days in risk 4, not only paid ones.
If we skip it: HR decides on a number that is a small part of the truth.

NOTES (each is one line; none has a proven wrong outcome beyond what is stated)
- N1 (question 1, other ways to disappear): a reversed settlement and a move to another organisation do not hide a debt, because the reader ignores settlement rows and scope follows the person today. A rehire cannot be recorded at all (`E/EmploymentDateEndpoints.cs:285-289`), so it is out of reach. A year with no balance row has nothing taken, so it has no debt.
- N2 (unproven): storing a leaver's earlier year as settled while its snapshot is marked `DeferredDisposition` may break a reader that assumes the marker means "waiting for review". Evidence needed: a grep of every reader of that marker. Criterion 6 also does not say what a remainder of exactly 0 gives; today that is also a 0-day review row.
- N3: risk 6 (leavers valued as strictly as the close) has no criterion. Add one: a leaver with no dated configuration is named as "could not be worked out", not valued on today's terms (`I/VacationSettlementService.cs:1883`).
- N4: age is counted from year-end, but PAV counts from when the error was found. A correction made in 2028 would show "800 dage siden". Show the date of the latest correction beside it, or count from that.
- N5: the help text gives only the main rule. For staff paid in advance, repayment is the starting point (PAV 36.2.2.5, in the dossier). One more sentence would cover it.
- N6: "Efter 31. december opgøres et krav før skat" does not say which year. Vacation in 2025/26 was paid in two calendar years. Suggest "efter årsskiftet i det år, lønnen blev udbetalt".
- N7: with the close off, days brought in are always 0, so the prefilter keeps everyone who took any vacation, for every finished year. The tile will pay this cost too. Risk 3's measurement should include the tile.
- N8: a year that "could not be worked out" has no owner and no way off the side line. Say who repairs the history.
- N9: for a leaver, the form should say "Medarbejderen er fratrådt og kan ikke se sagen i StatsTid" (assumption 4).
- N10 (unproven): `VacationDebtDecided` carries HR's free-text reason into the outbox. Evidence needed: which consumers read the `employee-{id}` stream, or keep the reason out of the event and in the row and audit only.
- N11: missing criteria: growth after a decision (W1); a reversed settlement leaves the case and its decision; a person who changed organisation after the decision is seen by the new HR and not the old.
- N12: the split and order are sound. Part C is rated S but changes the reader ADR-033 D6 describes; give it the security review with part B.

Verdict: APPROVED-WITH-WARNINGS. Counts: 0 BLOCKER, 6 WARNING, 12 NOTE. Model: claude-fable-5-2. Only lens this cycle; Codex has not reviewed.
