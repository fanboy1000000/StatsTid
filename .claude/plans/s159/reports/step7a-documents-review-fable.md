reviewed-by-model: claude-fable-5-2
verdict: APPROVED-WITH-WARNINGS
reviewed-against-commit: cb08154aedb194412ee976abc3269ab8d097cb08
counts: 0 BLOCKER / 4 WARNING / 4 NOTE

Documents half of `git diff d93f1101 cb08154a`. No decisive legal claim is stronger than its source, and the 2027 dates for særlige feriedage are right everywhere they appear. The four warnings are small text fixes; none changes a ruling the owner made.

WARNING: W1. An "ask an expert" question that the state's own guide already answers
In plain words: The owner is told no source says which days lapse when a person leaves after unpaid leave and has taken some vacation. The guide answers it with two worked examples, so the gap is not real and the next sprint would design QUAL-383 around it.
Invariant / Trade-off: Domain correctness; the skill's rule that "not found" is a result.
Location: `docs/references/legal-sources.md:86` ("which days lapse when the person leaves after taking some?"); `docs/references/unpaid-leave-vacation-earning-research.md:91` item 5; `docs/operations/quality-finding-register.md` QUAL-383.
Concrete case: Ferievejledning 2019 p. 76, examples 7.11 and 7.12. With 25 days earned, 6.24 of them on leave: 20 taken leaves 5, and all 5 lapse; 15 taken leaves 10, 6.24 lapse and 3.76 are settled. So days taken count against ordinary days first. The dossier's line 4 says chapter 7 was re-read by two readers.
Fix: Move this half of the question out of "ask an expert", cite the examples as "an authority says", and make QUAL-383's "0.98 days that lapse" conditional on at least that many days being left.
If we skip it: An expert is asked something the state has published, and the leaver rule may be built without the ordering the guide gives.

WARNING: W2. Two ministry remarks are marked as "the law says"
In plain words: The unpaid-leave dossier's own legend puts circular remarks under "an authority says", yet two remark quotes carry the LAW mark. The owner reads the marks, not the Danish.
Invariant / Trade-off: Domain correctness (a mark stronger than its source).
Location: `docs/references/unpaid-leave-vacation-earning-research.md:82-83`, and row `:37` ("LAW + OUR link"), against the legend at `:3`.
Concrete case: Line 83 quotes "Cirkulærebemærkninger til § 13" of 090-26 and marks it LAW. The quote is exact in the download, but it is the ministry's remark, which `reports/15907.md` itself marks [Auth].
Fix: Mark both rows AUTH, or quote § 13 itself for the pension point. Row `:39` rests on 027-26, which covers civil servants only; say so.
If we skip it: "Unpaid parental leave with pension earns vacation" looks settled by agreement text when it rests on a remark and our link.

WARNING: W3. The list promises more than the check does, and one cited decision has no row
In plain words: The list says a text not on it is not cited as the rule, and that the script checks the documents against it. The script only catches replaced texts cited alone, and retsinformation links outside dossiers. A source cited by number with no row passes silently.
Invariant / Trade-off: Auditability; enforcement that matches its claim.
Location: `docs/references/legal-sources.md:3,5`; `tools/check_law_sources.py:238-275`.
Concrete case: `docs/references/rest-period-24h-research.md:30` and `:40` rest verdict R3 on KEN 9298/2025 (ten mentions). It has no row, and the offline run prints `[ok] law sources`. If it is overturned, `--online` never asks.
Fix: Add the row, and state in line 5 exactly what the script checks. Optionally have it report numbered citations with no row.
If we skip it: A green check is read as "every source is tracked" when it is not.

WARNING: W4. ROADMAP still asks the owner for a ruling already made, and points at a line that moved
In plain words: The roadmap lists a decision the owner took on 2026-12-25 as still needed, and quotes the system target as saying something it no longer says.
Invariant / Trade-off: Auditability (records to the owner must be true).
Location: `ROADMAP.md:187-188`.
Concrete case: "what a person sees in a month that is not over (item 7)" was ruled option A (`SPRINT-159.md:21`), and the same diff removed item 7's bullet. "`SYSTEM_TARGET.md:162` says the institution" is wrong after TASK-15806: line 162 is now API text, and the role table (`:145`) says a leader's scope is their own people, with the wider read marked open (SEC-006).
Fix: Drop the decided item and reword the leader question to match `SYSTEM_TARGET.md:145`.
If we skip it: The owner is asked again, and the open leader question is framed on a sentence that no longer exists.

NOTE: N1. Two rows carry amendments "not read", against the skill's step 2
In plain words: The list honestly says two amending acts were not read, but the skill requires reading each far enough to say what it touches, and `--online` reports such a row as agreeing.
Invariant / Trade-off: Domain correctness.
Location: `docs/references/legal-sources.md:18-19`.
Concrete case: I read LOV 501/2023 § 18 in the download: it only repeals § 6 of LOV 214/2023 (a change to the Labour Court act), nothing about the holiday. LOV 1773/2023 § 7 and LBK 335/2024 remain unread.
Fix: Write that into row 19 and read the other two.
If we skip it: Low risk; only the employment-certificate point rests on row 18.

NOTE: N2. Where the check cannot see
In plain words: Not a defect, but worth knowing what stays unguarded.
Invariant / Trade-off: Enforcement layer.
Location: `tools/check_law_sources.py:27-28, 398-405, 465-466`.
Concrete case: `hand` rows older than 90 days are printed, but the exit code stays 0. The registers under `docs/operations`, `ROADMAP.md` and `frontend/` are not scanned, so QUAL-255 still says "BEK 606 § 6" bare.
Fix: Decide whether stale `hand` rows should exit 2, and whether the registers join the scan.
If we skip it: A superseded guide is noticed only if someone reads the output.

NOTE: N3. Særlige feriedage: one stale sentence, and no pointer where agents read
In plain words: The dates are right, but one dossier's general sentence and two briefing documents still describe the old rule without pointing to QUAL-380.
Invariant / Trade-off: Domain correctness.
Location: `docs/references/vacation-earning-moment-research.md:42`; `docs/references/danish-agreements.md:345`; `SYSTEM_TARGET.md:341, 385`.
Concrete case: "usable from 1 May the year after" is false for days earned in 2027, which annex G § 12 stk. 4 puts at 1 January to 31 December 2028. `reports/15907.md` § 4 listed the `danish-agreements.md` lines as out of date; they are unchanged.
Fix: One bracketed pointer to QUAL-380 in each place.
If we skip it: The rule-engine agent is briefed with 1 May to 30 April and 2½ % for all years.

NOTE: N4. Small record drift
In plain words: Four wordings that lag the sprint's own decisions.
Invariant / Trade-off: Auditability.
Location: `docs/references/legal-sources.md:80`; QUAL-380; `docs/sprints/SPRINT-159.md:37-48, 76`; `docs/references/vacation-debt-year-end-research.md:66`.
Concrete case: Row 80 says "A code comment only", though the owner ruled QUAL-382 option A. QUAL-380 says days "must be used" by 31 December 2027, where the text says "kan afvikles" and § 15 still allows an agreement to move them. The Step 5a table has no row for 15907, whose report still says "nobody has checked these quotes" although ruling 23 records a re-read. The debt dossier's "Today … nobody is told" predates TASK-15706.
Fix: Four one-line edits at close.
If we skip it: Minor confusion only.

**What I verified and found sound**
- **Quotes:** every decisive quote in the three dossiers was found in the downloaded originals, and the surrounding section says what is claimed. That covers STAR, the bill on §§ 7 and 15, ferieloven §§ 3, 4, 5, 7, 15, 21 and 29, the vacation agreement §§ 3, 4, 8 and 12, the guide's 2.3.2 and chapter 7, and PAV 36.2 to 36.6.4.
- **2027 dates:** 089-26 § 12 stk. 1 and the 2.60 %, annex G § 12 stk. 3-4, and 090-26 §§ 14 and 16 match the list, QUAL-380, QUAL-381 and the roadmap.
- **Rest order:** BEK 606 and BEK 1017 differ only in § 12 stk. 1; §§ 3, 6, 19, 27 stk. 1 and 33 stk. 4 carry the corrected citations.
- **The dossiers against each other, ADR-033 D6, HRP-034 and the owner rulings:** no contradiction found.
- **CI:** the self-test gives 0 failures and the offline check is green. CI runs only those two, with no network and no date dependence, so a slow or red law site cannot block it.
- **`SYSTEM_TARGET.md`:** no self-contradiction found. Of the "built" claims I checked only the call-home day, the `EMPLOYEE_APPROVED` status and the five unit kinds, and all three exist in the code.

Not checked: the 16 AC claims in `reports/15906.md` line by line, and the "Built in S148/S150" notes in `SYSTEM_TARGET.md` against code.
