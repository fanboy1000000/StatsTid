reviewed-by-model: claude-fable-5-2
verdict: APPROVED-WITH-WARNINGS

Cycle 2. Two verdicts follow; the head line is the worse of the two (they are the same). Code and the downloaded originals were read; nothing was run. PAV chapter 36 is not among the downloads, so ruling 29b's before-tax text could not be checked.

## 1. TASK-15706, draft 2: APPROVED-WITH-WARNINGS (0 BLOCKER, 1 WARNING, 7 NOTE)

**My cycle-1 findings.** W1, W3, W4, W5 and W6 are closed, and so are all twelve notes; W2 is closed except for the hand-over in W7 below.
- **W1, three numbers:** sound. "Taken" is `used + pending_used_delta`, which stays the same when a re-settlement moves one into the other (`I/EntitlementBalanceRepository.cs:346`). A withdrawn claim covers nothing, and the remaining blind spot is on the safe side.
- **N2:** confirmed. The mark `DeferredDisposition` has one reader, and it sits behind the "waiting for review" check (`E/VacationSettlementEndpoints.cs:552`, `:676`).
- **Close switched on in between:** the automatic close cannot double a case. It never settles a leaver whose last day is on or before go-live (`I/SettlementCloseService.cs:1092`). The doubling comes another way (W7).

WARNING W7: A decided leaving-year case and a later TERMINATION row contradict each other
In plain words: The draft says both "a year with a decision is always looked at" and "a leaving year with an active TERMINATION row is not on the list". When both are true, nothing says what happens to the stored decision.
Invariant / Trade-off: Auditability; domain correctness.
Location: draft lines 45-46 (approach 2 and 3), criterion 7, Risk 5.
Concrete case: Jonas's TERMINATION row is reversed. Criterion 7 puts him on the new list, and HR records "løn kræves tilbage" for 4.79 days. The year is settled again, so a new TERMINATION row waits for review and the case leaves the new list. HR waives the debt on the review list. Two records now say opposite things. The same follows a manual settlement of a pre-go-live leaver.
Fix: Rule the hand-over. The simplest form: while a decision exists the case stays visible, the review row shows it ("Afgjort under Skyldige feriedage: …"), and the waiver is refused or must first withdraw the claim. Add a criterion "decided, then a TERMINATION row appears". Say also whether a waived-then-reversed row comes back as "Venter"; criterion 7 implies yes.
If we skip it: The builder picks, and an audit shows both a claim and a waiver for the same days.

NOTES
- N1, what a builder must guess:
  - Criterion 9's "2.00, 4.00 and 28.01 taken against 25 earned" mixes debts with a taken figure. Give the three numbers for each case.
  - Whether "decided ones below" includes a waiver whose debt is now 0.
  - What the tile counts (waiting plus changed?).
  - Whether a leaver's earlier year stored as settled sends any event; criterion 6 says only "no review event".
  - The precision of the three stored numbers; it must match the source columns exactly or equality fails.
- N2: with the close off, which is the normal state, every finished year is unsettled, so a leader does get the minus from a sent month's balance. Assumption 2 says so, but criterion 19 protects only settled years. Tell the owner in those words.
- N3: "For ansatte, der får løn forud, er udgangspunktet, at der skal betales tilbage" is stronger than PAV's "kan der kræves tilbagebetaling". It also addresses civil servants, who are not modelled (`docs/references/danish-agreements.md:215`). Write "kan lønnen som udgangspunkt kræves tilbage", or drop the sentence. This corrects my own cycle-1 note N5.
- N4 (unproven): Risk 6 still quotes the old wording and says "read the source again", while ruling 29b says it was read. The debt dossier (line 17) still says "after 31 December". Evidence needed: the PAV 36.6.4 sentence, quoted in the dossier.
- N5: on screen, "Løn kræves tilbage" stands beside "Eftergiv dagene". Say "Eftergiv kravet", since money is what is given up.
- N6: criterion 5 needs a note that corrections to a leaver's year are possible after the last day, or use Mette.
- N7: the split, the order and the two security reviews are sound.

## 2. TASK-15908, unpaid-leave research, QUAL-383 and the expert row: APPROVED-WITH-WARNINGS (0 BLOCKER, 1 WARNING, 4 NOTE)

**Quotes checked in the originals, all verbatim and in the section claimed:**
- Ferieloven § 5 stk. 1-2 (`lbk152.txt:68-78`).
- The agreement §§ 2, 3, 4 stk. 1-4 and § 12 stk. 1 and 3 (`c9298.txt:45-70`, `:124-130`).
- The bill's part-month sentence (`billr.txt:1521`).
- The guide's 2.3.2, examples 2.5 to 2.7, the back-to-back rule and chapter 7's lapse on leaving (`vejl2019.txt:650-661`, `:671-703`, `:3098-3100`).
- 089-26's new § 12 stk. 1 and the 2.60 % (`c10395.txt:36`, `:83`).
- 090-26 on pension (`c10432.txt:308`).

Not checked by me: the committee report, 027-26, the § 5 stk. 5 and § 15 quotes, and the p. 67 bill quote.

**Særlige feriedage:** true. The guide says so directly: "Når der optjenes ferie under tjenestefrihed uden løn, optjenes der også særlige feriedage" (`vejl2019.txt`, just before 2.3.3). That is a better source than the dossier's § 12 stk. 3 argument; add it.

WARNING W8: "Short leaves are right today" is not true for a person who leaves
In plain words: The rule has two conditions, return and take the days in time. A short leave followed by leaving fails them, and StatsTid then settles days the guide says lapse.
Invariant / Trade-off: Domain correctness, at the payroll boundary.
Location: QUAL-383's status cell ("Short leaves are right today"), ruling 28, draft 2 line 35. The dossier itself has the condition (line 97).
Concrete case: Two weeks of unpaid leave in October 2026, last day 30 November, the 0.98 days never taken. The leaving settlement counts them (`SK/Calendar/AccrualMath.cs` knows no leave); chapter 7 of the guide says they lapse and are not paid to FerieKonto.
Fix: Word all three places as "right for a leave of up to 6 months when the person returns and takes the days in time". Name the leaver case as wrong at any length. No source says which of a person's days count as "earned on leave" when some were taken; add that to the expert row.
If we skip it: The register tells the next planner that short leaves need no work, and the leaver case is lost.

NOTES
- N8 (unproven): "every group StatsTid serves". Civil servants are not modelled. Hourly-paid staff follow the Act alone (§ 2), where unpaid leave earns nothing, and student assistants are a common hourly group in the state. I found no hourly pay form in the code. Evidence needed: the values `EmploymentCategory` can take. Until then QUAL-383 should say "monthly-paid".
- N9: "not fixed in this sprint" is defensible. The first wrong number needs more than 6 months of continuous leave, or a leaver. The fix needs a leave stored as a period with a start, a pension flag and a reason, which is a change of its own. The error favours the employee, and no real data exists. It should be ranked before go-live.
- N10: the dossier's header says "Not yet read by the reviewer". Update it, with the list of what was and was not checked above.
- N11: the expert row in `legal-sources.md` (line 86) is accurate. It lacks question 4 of the dossier (transfer of days earned on leave) and the ordering question from W8.

Files:
- `C:\Users\b200895\source\repos\StatsTid\.claude\plans\s159\refinement\REFINEMENT-15706-r2.md`
- `C:\Users\b200895\source\repos\StatsTid\docs\references\unpaid-leave-vacation-earning-research.md`
- `C:\Users\b200895\source\repos\StatsTid\docs\operations\quality-finding-register.md` (QUAL-383, QUAL-384)
- `C:\Users\b200895\source\repos\StatsTid\docs\references\legal-sources.md`

Model: claude-fable-5-2. Only lens this cycle; Codex has not reviewed.
