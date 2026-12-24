# Vacation earned in a part month: the law, and what StatsTid does

Researched 24 December 2026, for QUAL-308 and owner ruling D-B (SPRINT-70). The code was read, not run. Corrected the same day after a second reviewer checked it (`part-month-vacation-verification.md`).

## Short answer

**A part month is counted by the day.** For a month in which someone was employed only part of the time, they earn 0.07 vacation day per calendar day employed, weekends and days off included. They never earn more than 2.08 days in a month. This also applies to the first and last month of a long employment, not only to jobs shorter than a month.

**The state follows the same rule for ordinary vacation.** For særlige feriedage (the five extra days) the state has its own version: 0.42 day × days employed ÷ days in that month.

**StatsTid does something else.** It gives a full month for every calendar month the employment touches. The result is always at least what the law gives, and higher for part months by up to about 2 days at each end of an employment.

**The example: hired 31 March, last day 1 May**

| | March (1 day) | April (full) | May (1 day) | Total |
|---|---|---|---|---|
| Vacation, the law | 0.07 | 2.08 | 0.07 | **2.22 days** |
| Vacation, StatsTid | 2.0833 | 2.0833 | 2.0833 | **6.25 days** |
| Særlige feriedage, state agreement | 0.42 × 1/31 = 0.0135 | 0.42 | 0.0135 | **0.45 day** |
| Særlige feriedage, StatsTid | 0.4167 | 0.4167 | 0.4167 | **1.25 days** |

The 2.22 counts each calendar month on its own, as every official example does. A stricter reading of § 5 alone, "one month from 31 March plus one day", would give 2.08 + 0.07 = 2.15. No source uses that reading.

QUAL-308's reading of the law is confirmed. **Recommendation: replace D-B with day counting for the first and last month, for both kinds of days (option A below).** Option A needs three smaller choices, listed under "The choices inside option A".

## What the sources say

Every quote below was read in the downloaded document or page, not in a search result.

### 1. Ferieloven

**§ 5 stk. 1, the law in force.** LBK nr 152 of 20 February 2024. Retsinformation marks it "Gældende" on a copy printed 24 December 2026. https://www.retsinformation.dk/api/pdf/241253

> "Retten til betalt ferie optjenes med 2,08 dage for hver måneds ansættelse i ferieåret, jf. dog stk. 2 og 5. Ved ansættelse i kortere tid end 1 måned sker optjeningen forholdsmæssigt med 0,07 dages betalt ferie for hver dags ansættelse, dog højst 2,08 dage."

- The wording is the same in the original act (LOV nr 60 of 30 January 2018, now historical, https://www.retsinformation.dk/eli/lta/2018/60/pdf) and in the previous consolidation (LBK nr 230 of 12 February 2021).
- The only later amendment Retsinformation lists is LOV nr 715 of 20 June 2025, § 7. I read it: it changes § 44 only, about conscripts.

**Does it cover part of a month inside a longer employment?** The words "ansættelse i kortere tid end 1 måned" could be read as only very short jobs. The preparatory remarks and the official guidance settle it: they apply the rule to each calendar month.

**Preparatory remarks to § 5.** Bill L 116, 2017/1 LSF 116, "Til § 5". https://www.retsinformation.dk/api/pdf/196259

- The remarks describe the older rule as already "præciseret":
  > "en lønmodtager, der ikke er ansat i en hel kalendermåned, optjener ret til 0,07 dages betalt ferie for hver dags ansættelse. Lønmodtageren kan dog højst optjene ret til 2,08 dages betalt ferie pr. kalendermåned."
- They say the earning rules "i det væsentlige videreføres uændrede".
- They give this example, with no mention of the employment ending in March:
  > "En lønmodtager bliver ansat den 15. marts. Lønmodtageren vil for marts måned optjene 17 kalenderdage x 0,07 feriedag, i alt 1,19 feriedage."

The committee report (2017/1 BTL 116, 17 January 2018, https://www.retsinformation.dk/api/pdf/198149) made only a technical cross-reference correction to § 5.

**The older rule the remarks refer to.** BEK nr 549 of 24 April 2015, § 3 stk. 1 has the same "hel kalendermåned" wording. https://www.retsinformation.dk/eli/lta/2015/549/pdf It belongs to the previous ferielov. The current order (BEK nr 1054 of 23 September 2024, https://www.retsinformation.dk/api/pdf/244817) has no accrual rule. The rule now sits in § 5 itself.

**borger.dk** (read 24 December 2026). https://www.borger.dk/arbejde-dagpenge-ferie/Oversigt-ferie/loenmodtager-og-ferie This is the clearest source on leavers:

> "Hvis du bliver ansat midt i en måned eller fratræder midt i en måned, optjener du 0,07 feriedage for hver dag, du er ansat. Weekender og fridage tæller også med."

**virk.dk, employer guidance** (read 24 December 2026). https://www.virk.dk/vejledning/feriepenge/fp-arbejdsgiver/

> "Ansat under en måned: 0,07 feriedage pr. dag, dog maks. 2,08 i alt"

Its table runs from 1 day = 0,07 to 29 days = 2,03, then 30 and 31 days = 2,08.

### 2. The state sector, ordinary vacation

**Aftale om ferie § 3.** Circular of 17 May 2024, Medst.nr. 021-24 (CIR1H nr 9298), in effect from 1 April 2024. Marked "Gældende" on 24 December 2026. https://cirkulaere.medst.dk/media/1372/021-24.pdf and https://www.retsinformation.dk/eli/retsinfo/2024/9298/pdf

> "Månedslønnede følger ferieloven med de afvigelser, der er anført i §§ 4-11."

None of §§ 4-11 changes how a part month is counted. Hourly paid staff "følger ferieloven" (§ 2).

**Ferievejledningen, December 2019, section 2.1** (the state employer and the unions jointly; the 2024 circular still refers to it). https://medst.dk/media/kp4fffy1/ferievejledning-2019.pdf

> "Ved ansættelse i dele af en måned optjenes 0,07 dags ferie pr. kalenderdag, dog højst 2,08 dage pr. måned i samme ansættelsesforhold."

**Statens Administration, payroll guidance for SLS/HR-Løn** (undated copy). https://statens-adm.dk/media/selj1mqi/feriepenge-indrapportering-og-beregning-sls_hrloen.pdf

> "Ansættes man på en skæv dato (andet end d. 1. i måneden) optjener man 0,07 feriedag pr. kalenderdag (dog maks. 2,08 dage i måneden)."

**Counting and rounding.** Calendar days × 0.07. It is not a fraction of 30. A part month of ordinary vacation needs no rounding: 0.07 × a whole number of days never has more than two decimals. The one rounding the guide shows is the full year: 12 × 2.08 = 24.96, which table 2.1 shows as 25.

**When the days are credited.** The guide credits a month at its end. Note 1 to table 2.1:

> "Feriedagene tilskrives ultimo måneden og kan holdes i den efterfølgende måned."

The state's accounting guidance (Økonomistyrelsen, October 2025) says the same: "Mere konkret kan en måneds optjent ferie afholdes måneden efter. Der kan dog indgås aftale om, at ferie afholdes forud for optjeningen." https://oes.dk/media/wxyacokx/vejledning-om-den-regnskabsmaessige-haandtering-af-feriepengeforpligtelsen-2025.pdf

### 3. Særlige feriedage

**Aftale om ferie § 12 stk. 1** (same circular):

> "Ud over ferie i henhold til ferieloven optjener en ansat, der har ret til fuld løn under sygdom, 0,42 særlig feriedag med løn for hver måneds ansættelse i optjeningsåret (kalenderåret), svarende til 5 dage pr. år. For ansættelsesperioder af under 1 måneds varighed optjenes særlige feriedage i forhold til ansættelsens længde."

**Ferievejledningen, section 2.4.2.** The rule covers hiring and leaving months alike, because it counts the days employed "in the month in question":

> "For ansættelsesperioder af under 1 måneds varighed sker optjeningen i forhold til antallet af dage, som medarbejderen har været ansat i den aktuelle måned."

Example 2.11:

> "Ansættes en medarbejder fx 10. oktober 2021, optjener medarbejderen 22/31 af 0,42 særlig feriedag i oktober måned. Sker ansættelsen 10. november 2021, optjenes tilsvarende 21/30 af 0,42 særlig feriedag i ansættelsesmåneden."

So the divisor is the actual number of days in the month. Aarhus University's HR guidance uses the same formula, rounds to two decimals, and says its system handles odd start and end dates ("skæve start- og slutdatoer") for both kinds of days: https://medarbejdere.au.dk/fileadmin/www.medarbejdere.au.dk/hr/mitHR/Vejledninger/Vejledning_-_Skaeve_ansaettelsesdatoer_til_HR.pdf That is one employer's practice, not a rule.

### 4. Sick or unpaid leave inside a month

The same § 5 decides it (stk. 2-3): days without earning are subtracted, and the rest of that month counts at 0.07 a day. State monthly-paid staff have wider rights, including earning during the first 6 months of unpaid leave, on conditions (Aftale om ferie § 4).

## Question, answer, certainty

| Question | What the source says | How certain |
|---|---|---|
| Rate for a full month | 2.08 days (§ 5 stk. 1) | Certain |
| Rate for a part month | 0.07 per day employed, at most 2.08 (§ 5 stk. 1) | Certain |
| Does it cover the hire month of a longer employment? | Yes: remarks to § 5 (15 March example), borger.dk, the state guide, Statens Administration | Certain in practice. The text of § 5 alone is less clear |
| Does it cover the leaving month? | Yes: borger.dk says so directly; the state guide says "dele af en måned" | High. The remarks have no leaver example |
| Which days count? | Calendar days, weekends and days off included | Certain |
| Is the state's rule different for ordinary vacation? | No, the state follows ferieloven | Certain |
| Særlige feriedage in a part month | 0.42 × days employed ÷ days in the month, hiring and leaving alike (guide 2.4.2) | Certain |
| Rounding of a part month, ordinary vacation | Nothing to round: 0.07 × whole days has at most two decimals | Certain |
| Full-month rate and the full year | 2.08 a month; the guide's table goes 22.88 after eleven months, then 25 | Certain |
| Decimals for særlige feriedage in a part month | No rule; one university uses two decimals | Open |
| When a month is credited | At the end of the month, for use the month after (guide, table 2.1) | High: guidance, not the act |
| Court or administrative decisions | None found; I did not search case databases | Open |

## What StatsTid does

`src/SharedKernel/StatsTid.SharedKernel/Calendar/AccrualMath.cs:77-104` counts calendar months from the hire month to the end month, both included, and multiplies by quota ÷ 12. The day of the month is never used.

| Case (vacation) | Law | StatsTid | Too much |
|---|---|---|---|
| Hired 31 March, last day 1 May | 2.22 | 6.25 | 4.03 |
| Hired 15 March, only March counted | 1.19 | 2.08 | 0.89 |
| Employed from 1 September, last day 15 March | 6 × 2.08 + 15 × 0.07 = 13.53 | 14.58 | 1.05 |
| Hired on the 1st, leaves on the last of a month | 2.08 per month | 2.0833 per month | None in practice |

**Why it matters**

- The termination settlement stores the number of days, and it is copied unchanged from there on (checked in the code):
  - The payout request copies the stored number and never recalculates it (`TerminationPayoutRequestEndpoints.cs:239`, `:351`). It refuses if the number is zero or the last day has not passed.
  - The payroll step puts the same number, a count of days, in the line's `Hours` field (`SettlementExportEmitter.cs:615`).
  - The line stays in StatsTid. Its pay code is a placeholder (`SLS_TBD_S26`), and the sender refuses such codes whatever the configuration (`PayrollDeliveryRepository.cs:29-46`).
  - So the wrong number reaches HR's payout list and the stored line today, but no payslip. It would reach payroll once real pay codes are added.
- The excess can hide a debt. If the person in the example had taken 5 days, StatsTid shows 1.25 days left. By the law they have taken 2.78 days too many, which the employer may set off against pay (§ 7). StatsTid only flags a settlement for review when the balance is negative, so nobody would be told.
- I did not establish the effect in kroner. For a leaver, the law calculates the money as 12.5 % of pay (§ 16 stk. 2 and 4), not as days × a rate. How payroll would use our day count is not settled here.

**How this came about.** D-B chose the whole-month basis and flagged it "for the SLS/legal dialogue". ADR-033 D9 fork (a) names the same open question. The earlier vacation dossiers (`ferie-transfer-timing-research.md`, `vacation-consumption-mechanism-research.md`, `vacation-settlement-law-research.md`) give the monthly rate; a text search found no part-month rule in them. So this research answers an open question; it does not contradict an earlier finding.

### Every place that uses the calculation

| Place | Used for |
|---|---|
| `VacationSettlementService.cs:1911` | Termination settlement (vacation) |
| `VacationSettlementService.cs:1913` | Year-end settlement, and leavers settled at year end |
| `VacationSettlementService.cs:1007` | Year-end settlement of særlige feriedage |
| `BalanceEndpoints.cs:356` | Monthly balance summary |
| `BalanceEndpoints.cs:638` | Balance curve |
| `BalanceEndpoints.cs:1144` | Year overview, balance per month |
| `BalanceEndpoints.cs:1248` | Year overview, days that will expire |
| `BalanceEndpoints.cs:1354` | Today's balance tile |
| `SkemaEndpoints.cs:2035` | How much vacation may be booked, advance vacation included |
| `SkemaEndpoints.cs:2047` | How many særlige feriedage may be booked |
| `AccrualCalculator.cs:57` (rule engine) | Passes the call on; I found no production caller, only tests |

The HR follow-up lists, the termination payout request and the payroll export reuse the settled number, so they inherit it.

### Related findings

1. **The current month is credited from its first day** (not recorded before). See choice 3 below. The method's own comment says an unfinished month is excluded, which the code does not do.
2. **The booking limit ignores a known leaving date** (already recorded: `ROADMAP.md:542`, left out on purpose in S137, tender epic E2). `SkemaEndpoints.cs:2035` lets a person with a recorded last day book advance vacation as if they stayed all year. S137's reason was that the manager's approval is the § 7 agreement. Option A does not need this changed; it can stay in E2.
3. **Særlige feriedage are over-counted for people hired during a calendar year** (new; I found no record of it). The days stop accruing on 31 December, but three places go on counting months into the next year: `SkemaEndpoints.cs:2047` and `BalanceEndpoints.cs:356` and `:1144`.
   - Example: hired 1 July 2025. The person earned 6/12 × 5 = 2.5 days. In May 2026 StatsTid shows 4.58, and from June 2026 it shows 5.
   - They can book 5 days, while the year-end settlement counts 2.5.
   - The year-end code already avoids this error (S80), so the fix is known. It should go in with option A, which changes the same calls.

## Options for the owner

**A. Count the first and last month by the day, for both kinds of days (recommended).**
- Vacation: 0.07 × days employed, at most 2.08. Særlige feriedage: 0.42 × days employed ÷ days in the month.
- It matches the law, the state agreement and the state's own payroll guidance. The formula is in one place, so all the screens and settlements move together.
- It needs the three choices below and changes the rulings and tests listed after them.

**B. Keep whole months and record it as a known deviation.** No work, but leavers' day counts stay too high and over-taken vacation can go unnoticed. I see no legal support for it as the rule. An employer may choose to be more generous, but that would be a deliberate policy, and nothing I read shows the state has one.

**C. Fix vacation only.** Smaller, but særlige feriedage would stay wrong under § 12 for little saving, since both use the same method.

## The choices inside option A

### Choice 1: is a full month 2.08 or exactly 25 ÷ 12 (2.0833)?

StatsTid uses 25 ÷ 12 today. The law, the state guide and Statens Administration use 2.08.

| Case | 2.08 | 25 ÷ 12 |
|---|---|---|
| Six full months, then 15 days | 13.53 | 13.55 |
| Eleven full months | 22.88 | 22.92 |
| Twelve full months | 25 (set, as in the guide) | 25 |

**Recommendation: 2.08, and exactly 25 when all twelve months are full.** That is what the guide's table does, and it is the number the state's payroll guidance gives. The last month then adds 2.12. This replaces my first version of option A, which kept 25 ÷ 12 and so did not give the report's own legal numbers. The cost is more changed tests.

Særlige feriedage follow the same pattern: 0.42 a month, and 5 as the ceiling, because 12 × 0.42 = 5.04. The guide's example 5.9 gives 0.42 × 7 = 2.94 days for seven months; 5 ÷ 12 would give 2.92.

The plan must also say what happens if an agreement's yearly quota is not 25 or 5. The quota is a setting, and 2.08 and 0.07 belong to 25. Suggested: scale both by the quota.

### Choice 2: how many decimals for særlige feriedage in a part month?

Ordinary vacation is not affected. For særlige feriedage the result is a long fraction, for example 0.42 × 17 ÷ 31 = 0.2303.

| Hired 31 March, last day 1 May | Result |
|---|---|
| Keep the exact number, round the total once | 0.0135 + 0.42 + 0.0135 = 0.4471, shown as **0.45** |
| Round each month to two decimals (Aarhus University's practice) | 0.01 + 0.42 + 0.01 = **0.44** |

**Recommendation: keep the exact number and round the total once, to two decimals,** where StatsTid already rounds (on screen and in the settlement). It follows the existing SPRINT-60 ruling. The difference is about 0.01 day.

### Choice 3: what does an active employee have on the 15th of a month?

Today StatsTid credits the whole month from the 1st. Option A forces a choice, because the method must return something for an unfinished month.

Example: employed since before 1 September, no vacation taken, looking on 15 October. September has given 2.08 days.

| Rule for the running month | Vacation tile in the year overview | Fits the state guide? |
|---|---|---|
| Nothing until the month is over | 2.08 | Yes |
| By the day (15 × 0.07 = 1.05) | 3.13 | No; the day rate is for part months of employment |
| The whole month at once (today) | 4.16 (today 4.17) | No |

**What else the person sees.** Only the tile in the year overview reads today's date. The Ferie card on the month page, the balance curve and the year table read the last day of the month, so October shows 4.16 there under all three rules. Under the first rule the tile (2.08) and the card (4.16) would therefore differ until 31 October.

**Booking vacation is the same under all three rules.** The limit is what the person can earn in the whole vacation year, normally 25 days, not what they have earned so far. Særlige feriedage are not affected either: they are taken after their earning year has ended.

**What happens today to someone who books in the month.** On 15 October they book 3 days in October. StatsTid saves them without a word about advance vacation. The tile and the card both show 4.17 − 3 = 1.17 days left.
- By the state guide they have 2.08 days to use, so 0.92 day is advance vacation. That needs an agreement with the employer (§ 7; the guide's example 2.2 is this situation).
- StatsTid treats the manager's later approval of the month as that agreement (ADR-030 D4), but nothing tells either of them that it is one.
- With the first rule the tile shows 2.08 − 3 = −0.92, so the advance becomes visible. By the day it shows 0.13.

**Recommendation: nothing until the month is over, and label the month figures "ved månedens udgang" (at the end of the month)** so that the two numbers do not look like an error. A leaver is credited for the last month on the last day employed, so the settlement is not delayed.

## The order of the calculation

Test first whether the person was employed for the whole calendar month. If so, give 2.08. Only otherwise count days. Counting days first gives wrong results in short months:

| Case | Right | If days are counted first |
|---|---|---|
| Employed all of February (28 days) | 2.08 | 1.96 |
| Employed 27 days of February | 1.89 | 1.89 |
| Employed 30 of 31 days | 2.10, capped to 2.08 | 2.08 |

## What option A changes

**Rulings and documents**

| Where | What it says now | What is needed |
|---|---|---|
| SPRINT-70, D-B and R5 (lines 23, 35) | Termination counts whole months | Superseded |
| ADR-033 D9 fork (a) (line 52) | Whole month or by the day is left open | Answered |
| ADR-040 D9 (lines 186-187) | "Employment-start pro-rating stays as-is (already correct)" | Corrected: not right for a hire during a month |
| ADR-030 D1 and D6 | Exact fractions; a hire during the year counts by whole months | D1 amended by choice 1, D6 by day counting |
| ADR-031 D2 (line 20) | Formula: quota × months ÷ 12 | Amended. Its main point, that part-timers earn the same number of days, stands |
| SPRINT-60 (line 82) | "Exact fractional days", rounded only on screen | Amended by choice 1, kept for choice 2 |
| `SYSTEM_TARGET.md:470` | Accrual "pro-rates at start and caps at the end date" | Add "by the day" |
| `docs/references/danish-agreements.md:204` | Monthly rates only | Add the part-month rule |
| QUAL-308 in the quality register | Registered as an open question | Updated with the ruling |

The reviewer also names ADR-030 line 36 ("Intra-month pro-ration is out of scope"). I disagree that it stands in the way. It belongs to D8, which ADR-031 already superseded, and it concerns changes in working-time fraction, not hiring and leaving. A short note there would still help a reader.

**Code the plan must cover**
- The two kinds of days have different rules, so the method must know which one it is calculating.
- `VacationSettlementService.cs:1911` and `:1913` do not pass the leaving date. The method's comment (`AccrualMath.cs:51-54`) says that is harmless, which stops being true. Without the date the settlement cannot tell a real last day from an ordinary reading date.
- New settlements need a new basis name beside `S26_WHOLE_MONTH`, so old records still explain themselves.

**Tests with numbers that change** (found by reading and searching, not by running)

| Test file | Lines | Changed by |
|---|---|---|
| `AccrualMathTests.cs` | 183-213, 257-264 (leavers on 15 March and 15 February) | Day counting |
| `AccrualMathTests.cs` | 226-237 (says passing the leaving date makes no difference on the last day itself, 15 March) | Day counting with choice 3 |
| `AccrualMathTests.cs` | 42-50, 72-91, 94-102, 116-130, 152-159 (reads during a month; 152-159 says the 1st counts the whole month) | Choice 3 |
| `AccrualMathTests.cs` | 53-60 (requires 25 ÷ 12 and "not 2.08"), 105-113, and most of those above | Choice 1 |
| `AccrualCalculatorTests.cs` | 43-116, the same cases through the rule engine | Choices 1 and 3 |
| `AccrualMathSingleSourceTests.cs` | 140-150 (looks for "/ 12m" in the method) | Choice 1, if that division goes |
| `EntitlementPeriodResolverTests.cs` | 189 | Choice 1 |
| `LeaverAccrualEndCapTests.cs` | 51, 86-91, 108, 135, 167-175 (leaver on 15 March, 14.58) | Day counting and choice 1 |
| `YearOverviewTests.cs` | 787, 1425-1445, 1702 | Choice 1 |
| `BalanceSeriesTests.cs` | 269, 306, 340, 418, 439 | Choice 1 |
| `S120BalanceSpecRuntimeTests.cs` | 332 | Choice 1 |
| `TerminationSettlementTests.cs` | 138-141, 365-367, 479 (12.5 becomes 12.48; the basis name) | Choice 1 and the new name |
| `SettlementReversalTests.cs` | 153, 286, 318 (12.5 and 8.33) | Choice 1; to be confirmed when run |
| `SettlementAnchorCaptureTests.cs` | 134 | Choice 1 |
| `SpecialHolidayLeaverAccrualCapTests.cs` | 95, 102-104, 122 (2.5 becomes 2.52) | Choice 1 |

Tests that only store a fixed 12.5 in a made-up settlement do not change. The list may miss tests that call the method indirectly; the first full run will show them.

## What stays uncertain

- **A period of one month that crosses two calendar months** (for example 15 March to 14 April). By calendar month it gives 17 × 0.07 + 14 × 0.07 = 2.17 days; read as "one month's employment" it gives 2.08. The official examples count by calendar month. No source covers this case directly.
- **Payroll.** Whether SLS will use our day count or calculate the days itself. Nothing is sent today, so this can be settled when the real pay codes are.
- **From 2028.** The 2026 state settlement introduces a Fritvalgs Lønkonto on 1 January 2028. Aarhus University's course slides (24 March 2026) say særlige feriedage are still earned at 0.42 a month after that. I did not verify this in an agreement text.

**Could not open:** the copies of the bill on ft.dk (access refused; I read the same bill on Retsinformation), the vacation pages I tried on star.dk and bm.dk (not found), and Aarhus University's separate guide on settling vacation at odd dates (not found). VEJ nr 9156 of 8 April 2013 has the same 15 March example, but it is historical and concerns the previous act.
