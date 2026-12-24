reviewed-by-model: claude-fable-5-2

# Verification of `.claude/plans/s155/part-month-vacation-research.md`

**The report's reading of the law holds.** I downloaded the sources myself and could not refute it: every quote I checked matches word for word, the acts are in force, and the worked examples recompute. Three things should be corrected before the owner rules: one "new" finding is an already-recorded deferral, option A does not produce the report's own "law" numbers, and the list of rulings in the way is incomplete.

## Findings

**WARNING: The "booking limit ignores a leaving date" finding is an existing recorded deferral, not a new discovery**
- In plain words: The report presents this as newly found. It was a deliberate S137 scope cut and is already on the backlog, so the owner would be shown a known, parked decision as a fresh defect.
- Invariant / Trade-off: Auditability (doc-vs-record drift); the fairness of what the owner is asked.
- Location: report line 149; `ROADMAP.md:542` ("Forskudsferie (§7 advance-vacation) cap for LEAVERS — site 6 … a genuine domain fork, deliberately NOT taken in S137's D9 end-cap … part of tender epic E2").
- Concrete case: The report says "Two related findings, not part of QUAL-308 … The booking limit ignores a known leaving date". ROADMAP.md:542 records the same behaviour at the same site with the reason it was left.
- Fix: Reword item 2 as "already recorded (ROADMAP.md:542, S137 scope cut, epic E2)" and say whether option A should pull it in.
- If we skip it: The owner may rule twice on the same question, or the S137 reasoning (manager approval is the § 7 agreement) is lost.

**WARNING: Option A as written does not give the numbers the report calls "the law"**
- In plain words: Option A keeps full months at 25 ÷ 12 = 2.0833 and counts part months at 0.07 a day. The law's full-month rate is 2.08, so A is described as matching the law but gives slightly more. The difference is tiny, but it is a choice the owner is not shown.
- Invariant / Trade-off: Domain correctness at the payroll boundary; completeness of the owner options.
- Location: report lines 117, 155-156 and 169.
- Concrete case: Employed from 1 September, last day 15 March. The report's table says the law gives 6 × 2.08 + 15 × 0.07 = 13.53. Option A gives 6 × 2.0833 + 1.05 = 13.55. If SLS computes 13.53, the two systems disagree by 0.02 day on a settlement.
- Fix: State the sub-choice in option A: 2.08 flat with the full year rounded to 25 (as Ferievejledningen table 2.1 does), or the exact twelfth, with the reason.
- If we skip it: The plan inherits an unruled rounding rule, and it surfaces later as a small mismatch against payroll.

**WARNING: The rounding question is put in the wrong place**
- In plain words: The report says no rounding rule exists for a part month and leaves it open. For ordinary vacation there is nothing to round; the real open questions are elsewhere.
- Invariant / Trade-off: Domain correctness; clarity of what the owner must decide.
- Location: report lines 77, 106 and 169.
- Concrete case: 0.07 × a whole number of days always has at most two decimals (17 × 0.07 = 1.19). Rounding only arises for særlige feriedage (0.42 × 17 ÷ 31 = 0.2303) and for the full-month rate above.
- Fix: Replace "Rounding: open" with two named questions: the full-month rate (2.08 or 25 ÷ 12) and the precision of the særlige feriedage fraction. Leaving the second open is right; only Aarhus University's practice of two decimals was found.
- If we skip it: The owner sees a vague open point where two specific ones need a ruling.

**WARNING: More rulings stand in the way than SPRINT-70 D-B, and option A cannot avoid the "current month" question**
- In plain words: The report names D-B and ADR-033 D9 fork (a) as the rulings to supersede. At least three more say the opposite of option A, and the "current month credited from day one" finding cannot be kept separate from it.
- Invariant / Trade-off: Architectural integrity (ratified ADRs); Auditability.
- Location: report lines 146-148 and 161, against:
  - `docs/knowledge-base/decisions/ADR-040-*.md:186-187`: "Employment-start pro-rating stays as-is (already correct)". The research shows it is not correct for a mid-month hire.
  - `docs/knowledge-base/decisions/ADR-030-*.md:36`: "Anchor policy (whole-month) … Intra-month pro-ration is out of scope".
  - `docs/sprints/SPRINT-60.md:82`: the "exact fractional days, round only for display" pin.
  - `tests/StatsTid.Tests.Unit/AccrualMathTests.cs:152-159`: pins that the 1st of a month already counts the whole month.
  - `AccrualMath.cs:51-54`: the settlement callers omit the end date because the cap changes nothing when the reading date is on or before the last day. Day counting breaks that assumption.
- Concrete case: Under option A, an active employee is read on the 15th. The method must return 0, 15 × 0.07 or 2.08 for that month. The report lists this as "not part of QUAL-308", but option A cannot be built without deciding it.
- Fix: Add the three rulings to the superseding list, and put the running-month choice to the owner as part of option A.
- If we skip it: The plan review finds a ratified ADR sentence contradicting the sprint, or the implementer decides the running-month rule unruled.

**NOTE: The headline 2.22 is the calendar-month reading; a literal reading gives 2.15**
- Hired 31 March, last day 1 May: counting 31 March to 30 April as "one month's employment" plus one day gives 2.08 + 0.07 = 2.15.
- The report raises this ambiguity only for 15 March to 14 April (line 170). The official examples all support the calendar-month reading, so 2.22 is right, but the table should carry the caveat.

**NOTE: The report undersells its own evidence for the leaving month**
- Ferievejledningen 2.4.2 says særlige feriedage are earned "i forhold til antallet af dage, som medarbejderen har været ansat i den aktuelle måned". That covers a leaving month without needing an example.
- The Aarhus University guide states that its system handles "skæve start- og slutdatoer", including both in the same month, for both kinds of days.

**NOTE: An edge the plan must pin**
- 30 employed days in a 31-day month give 2.10, capped to 2.08.
- 27 days in February give 1.89, against 2.08 for the full 28 days.
- The "employed the whole calendar month" test must therefore come before the day count.

**NOTE: Small citation drift**
- The QUAL-308 register row cites `VacationSettlementService.cs:1008`; the call is at `:1007`, as the report says.
- The report's table has 11 rows: 10 call sites plus the rule-engine pass-through.

## Recomputed examples

| Case | Law | StatsTid | Report |
|---|---|---|---|
| Hired 31 March, last day 1 May, vacation | 0.07 + 2.08 + 0.07 = 2.22 | 3 × 25/12 = 6.25 | Matches |
| Same, særlige feriedage | 0.42 + 2 × 0.42/31 = 0.447 | 3 × 5/12 = 1.25 | Matches (0.45) |
| Taken 5 days in that case | 2.78 over-taken | 1.25 left | Matches |
| 1 September to 15 March | 13.53 | 14.58 | Matches |
| Mine: hired 10 June, last day 20 June (11 days), vacation | 0.77 | 2.0833 | Consistent |
| Mine, særlige feriedage | 0.42 × 11/30 = 0.154 | 0.4167 | Consistent |

## Claims

| Claim | Result | What I opened |
|---|---|---|
| § 5 stk. 1 quote; LBK 152/2024 in force | Confirmed | Retsinformation PDF (marked "Gældende", printed 24 Dec 2026) and XML (Status Valid) |
| Only later amendment is LOV 715/2025 § 7, which changes § 44 only | Confirmed | LOV 715 PDF |
| Remarks to § 5: "hel kalendermåned", "videreføres uændrede", 15 March example | Confirmed word for word | L 116 PDF, "Til § 5" |
| BEK 549/2015 § 3 stk. 1 wording | Confirmed | Lovtidende PDF |
| borger.dk quote covering leavers | Confirmed | Page HTML |
| virk.dk quote; table reaches 2,03 | Confirmed | Page HTML |
| Aftale om ferie § 3, § 2, § 12 stk. 1; circular in force | Confirmed | Retsinformation PDF ("Gældende") and the medst.dk PDF |
| §§ 4-11 do not change part-month counting | Confirmed | Read §§ 4-11 |
| Ferievejledningen 2.1, example 2.11, table note "tilskrives ultimo måneden", 24,96 rounded to 25 | Confirmed | 2019 guide PDF |
| Statens Administration "skæv dato" quote | Confirmed | PDF |
| Aarhus University formula, two decimals | Confirmed (0.42/31 × 17 = 0.23) | PDF |
| § 7 set-off; § 16 stk. 2 and 4 (12.5 %) | Confirmed | LBK 152 |
| 0.07 applies in the first month of a long employment | Confirmed | Remarks, state guide, Statens Administration |
| 0.07 applies in the leaving month | Confirmed (borger.dk directly; old order's "hel kalendermåned") | As above |
| Særlige feriedage = 0.42 × days ÷ days in month | Confirmed for a hire month; leaving month by 2.4.2 wording | Guide, Aarhus University |
| `AccrualMath.cs:77-104` counts months touched; day never used | Confirmed | `AccrualMath.cs:77-106` |
| Ten call sites | Confirmed | Grep: `BalanceEndpoints.cs:356, 638, 1144, 1248, 1354`; `SkemaEndpoints.cs:2035, 2047`; `VacationSettlementService.cs:1007, 1911, 1913` |
| `AccrualCalculator.cs:57` has no production caller | Confirmed | Grep: only a comment reference |
| `:1911` and `:1913` do not pass the leaving date | Confirmed | Five arguments each; `:1007` does pass it |
| Current month credited in full from day one | Confirmed | `AccrualMath.cs:91`; today tile `BalanceEndpoints.cs:1354`; pinned by `AccrualMathTests.cs:152` |
| Method comment says an unfinished month is excluded | Confirmed | `AccrualMath.cs:31-32` against line 91 |
| Booking limit ignores leaving date | Confirmed in code (`SkemaEndpoints.cs:2035-2037`), but an existing record: `ROADMAP.md:542` | See first WARNING |
| Current-month finding is new | Confirmed: no KB, sprint-log or register row found; it is pinned design (S60), not a ruling on the law | Grep of `docs/` and `ROADMAP.md` |
| D-B and ADR-033 D9 fork (a) exist as described | Confirmed | `SPRINT-70.md:23, 35`; ADR-033 line 52 |
| Settlement flagged only when negative | Confirmed | `VacationSettlementService.cs:1411-1415` |
| Tests pin 15 March and 15 February leavers | Confirmed | `AccrualMathTests.cs:185, 260` |
| Earlier dossiers contain no part-month rule | Confirmed by text search | Three dossiers in `docs/references/` |
| Payout request and payroll export reuse the settled number | Not verified | Not opened |

**Not opened:** LOV 60/2018 and LBK 230/2021 (the "same wording" claim), the committee report BTL 116, BEK 1054/2024, VEJ 9156/2013, the Aarhus University course slides and the 2028 Fritvalgs Lønkonto claim, and ft.dk. I searched no case-law databases. No code or tests were run.

Downloads are in `C:\Users\b200895\AppData\Local\Temp\claude\s\166417691975\scratchpad\dl155`, with text extracts in `C:\Users\b200895\AppData\Local\Temp\claude\s\166417691975\scratchpad\txt155`.

verdict: APPROVED-WITH-WARNINGS
