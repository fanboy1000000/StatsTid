# The law sources StatsTid rests on

**Start here for any question about law, a state agreement or official guidance.** Then use the `law-research` skill (`.claude/skills/law-research/SKILL.md`). A text that is not in this list is not cited.

**What this list says and does not say.** It says which text we use, whether it is in force, and when somebody last looked. It does not say that StatsTid follows the text. `tools/check_law_sources.py` checks the documents against it in every CI run, and `--online` asks the official site at sprint start. A row marked `hand` is only as good as its date.

**How to cite an old text on purpose.** Name the text in force on the same line, e.g. `[S159: now LBK 152/2024]`. A research dossier may say it once near its top: `Verified against BEK 606/2026; replaced by BEK 1017/2026 on 2026-11-27`.

**States.** `in force`; `replaced by <id> on <date>`; `applies to <OK period>`: an agreement text that stays right for its period when a newer one comes; `not in force until <date>`.

## The sources

| id | text | link | check | state | status checked | amendments checked | our research |
|---|---|---|---|---|---|---|---|
| LBK-152-2024 | Ferieloven (Holiday Act), consolidated 20 February 2024 | https://www.retsinformation.dk/eli/lta/2024/152 | eli | in force | 2026-12-25 | 2026-12-25: LOV 715/2025 § 7 changes only § 44 (staff on conscript-like terms) | [when earned](vacation-earning-moment-research.md), [settlement](vacation-settlement-law-research.md), [transfer](ferie-transfer-timing-research.md) |
| LBK-230-2021 | Ferieloven, consolidated 12 February 2021 | https://www.retsinformation.dk/eli/lta/2021/230 | eli | replaced by LBK-152-2024 on 2024-02-20 | 2026-12-25 | n/a | [consumption](vacation-consumption-mechanism-research.md); §§ 4-8, 15, 21 and 22 are the same in both |
| BEK-1054-2024 | Order on vacation (reporting to the income register) | https://www.retsinformation.dk/eli/lta/2024/1054 | eli | in force | 2026-12-25 | 2026-12-25: none listed | [when earned](vacation-earning-moment-research.md) |
| LOV-501-2023 | Act on employment certificates and certain working conditions | https://www.retsinformation.dk/eli/lta/2023/501 | eli | in force | 2026-12-25 | 2026-12-25: LOV 1773/2023 § 7, not read. LBK 335/2024 and LBK 705/2026 are listed too; the second is another act (the Labour Court), the first not read | [when earned](vacation-earning-moment-research.md) |
| LOV-214-2023 | Act on the abolition of Store Bededag | https://www.retsinformation.dk/eli/lta/2023/214 | eli | in force | 2026-12-25 | 2026-12-25: LOV 501/2023 § 18, not read | [agreement cells](agreement-cells-reverification-research.md) |
| LBK-442-2026 | Arbejdsmiljøloven (Working Environment Act), 24 April 2026 | https://www.retsinformation.dk/eli/lta/2026/442 | eli | in force | 2026-12-25 | 2026-12-25: LOV 804/2026 § 17 (ID cards on building sites), LOV 1279/2026 § 1 (the product register), LOV 1280/2026 § 13 (a cross-reference in § 72). None touches the rest rules, §§ 50-56 | [rest period](rest-period-24h-research.md) |
| LBK-2062-2021 | Arbejdsmiljøloven, 16 November 2021. First replaced by LBK 1108/2025, then by LBK 442/2026 | https://www.retsinformation.dk/eli/lta/2021/2062 | eli | replaced by LBK-442-2026 on 2025-09-19 | 2026-12-25 | n/a | [rest period](rest-period-24h-research.md) |
| BEK-1017-2026 | Order on rest periods and rest days, 19 November 2026 | https://www.retsinformation.dk/eli/lta/2026/1017 | eli | in force | 2026-12-25 | 2026-12-25: none listed | [rest period](rest-period-24h-research.md), ADR-044 |
| BEK-606-2026 | Order on rest periods and rest days, 29 June 2026. The new order differs only in § 12 stk. 1: compensatory rest is given "i umiddelbar forlængelse af arbejdet" | https://www.retsinformation.dk/eli/lta/2026/606 | eli | replaced by BEK-1017-2026 on 2026-11-27 | 2026-12-25 | n/a | [rest period](rest-period-24h-research.md) |
| BEK-324-2002 | Order on rest periods and rest days, 23 May 2002 | https://www.retsinformation.dk/eli/lta/2002/324 | eli | replaced by BEK-606-2026 on 2026-07-01 | 2026-12-25 | n/a | [rest period](rest-period-24h-research.md) |
| LBK-982-2024 | Arbejdstidsloven (Working Time Directive Act) | https://www.retsinformation.dk/eli/lta/2024/982 | eli | in force | 2026-12-25 | 2026-12-25: none listed | [rest period](rest-period-24h-research.md) |
| VEJ-9666-2024 | Arbejdstilsynet: daily rest | https://www.retsinformation.dk/eli/retsinfo/2024/9666 | eli | in force | 2026-12-25 | 2026-12-25: none listed. Written before BEK 1017/2026 | [rest period](rest-period-24h-research.md) |
| VEJ-9667-2024 | Arbejdstilsynet: weekly rest day | https://www.retsinformation.dk/eli/retsinfo/2024/9667 | eli | in force | 2026-12-25 | 2026-12-25: none listed. Written before BEK 1017/2026 | [rest period](rest-period-24h-research.md) |
| VEJ-9638-2024 | Arbejdstilsynet: on-call duty | https://www.retsinformation.dk/eli/retsinfo/2024/9638 | eli | in force | 2026-12-25 | 2026-12-25: none listed. Written before BEK 1017/2026 | [rest period](rest-period-24h-research.md) |
| CIR-9807-2007 | Circular on postponed rest in the central administration, 8 November 1983 (cited as CIR 9807/1983) | https://www.retsinformation.dk/eli/retsinfo/2007/9807 | eli | in force | 2026-12-25 | 2026-12-25: none listed. Whether it still works under the present order: ask an expert | [rest period](rest-period-24h-research.md) |
| CIR1H-9298-2024 | State agreement on vacation, 17 May 2024 (= Medst. 021-24) | https://www.retsinformation.dk/eli/retsinfo/2024/9298 | eli | in force | 2026-12-25 | 2026-12-25: none listed. See known changes ahead | [settlement](vacation-settlement-law-research.md), [transfer](ferie-transfer-timing-research.md) |
| FERIEVEJLEDNING-2019 | The state's vacation guide, December 2019 | https://medst.dk/media/kp4fffy1/ferievejledning-2019.pdf | hand | in force | 2026-12-25: PAV chapter 23 points to it; no newer edition found | n/a | [when earned](vacation-earning-moment-research.md), [consumption](vacation-consumption-mechanism-research.md) |
| STAR-OPTJENING | STAR, questions and answers on earning vacation | https://star.dk/til-virksomheder/ferieloven/spoergsmaal-og-svar-om-optjening-af-ferie | hand | in force | 2026-12-25 | n/a | [when earned](vacation-earning-moment-research.md) |
| STAR-FORSKUD | STAR, questions and answers on vacation in advance | https://star.dk/til-virksomheder/ferieloven/spoergsmaal-og-svar-om-ferie-paa-forskud | hand | in force | 2026-12-25 | n/a | [settlement](vacation-settlement-law-research.md) |
| CIR1H-9594-2026 | State working-time agreement, 18 June 2026 (= Medst. 022-26) | https://www.retsinformation.dk/eli/retsinfo/2026/9594 | eli | applies to OK26 | 2026-12-25 | 2026-12-25: none listed | [overtime and flex](overtime-flex-model-research.md), [agreement cells](agreement-cells-reverification-research.md), [rest period](rest-period-24h-research.md) |
| CIR1H-9551-2021 | State working-time agreement, 5 July 2021 (= Medst. 014-21) | https://www.retsinformation.dk/eli/retsinfo/2021/9551 | eli | applies to OK21, OK24 | 2026-12-25 | 2026-12-25: followed by CIR1H 9594/2026 | [overtime and flex](overtime-flex-model-research.md) |
| CIR1H-9333-2025 | AC agreement (academics in the state), 11 April 2025 | https://www.retsinformation.dk/eli/retsinfo/2025/9333 | eli | applies to OK24 | 2026-12-25: the OK26 text has not been found | 2026-12-25: none listed | [agreement cells](agreement-cells-reverification-research.md) |
| MEDST-043-19 | AC agreement, 28 June 2019 | https://oes.dk/media/ik0hm2lr/043-19.pdf | hand | replaced by CIR1H-9333-2025 on 2024-04-01 | 2026-12-25: 050-21 came between | n/a | [source register](agreement-source-register.md) |
| MEDST-087-25 | HK agreement, 14 May 2025 | https://cirkulaere.medst.dk/media/aprizyyh/087-25.pdf | hand | applies to OK24 | 2026-12-25: link only; the OK26 text has not been looked for since 2026-10-28 | n/a | [sick day and texts](sick-day-credit-and-agreement-texts-research.md) |
| MEDST-085-25 | HK agreement, 12 May 2025 | https://cirkulaere.medst.dk/media/m1hpbtsq/085-25.pdf | hand | replaced by MEDST-087-25 on 2025-05-14 | 2026-10-28 | n/a | [agreement cells](agreement-cells-reverification-research.md) |
| MEDST-019-26 | PROSA agreement, 17 June 2026 | https://cirkulaere.medst.dk/media/xfcdpmfq/019-26.pdf | hand | applies to OK26 | 2026-12-25: link only | n/a | [sick day and texts](sick-day-credit-and-agreement-texts-research.md) |
| MEDST-079-25 | PROSA agreement, 1 May 2025 | https://cirkulaere.medst.dk/media/tnjl2rxn/079-25.pdf | hand | applies to OK24 | 2026-12-25: link only | n/a | [agreement cells](agreement-cells-reverification-research.md) |
| MEDST-021-26 | Joint agreement OAO-S (HK) | https://cirkulaere.medst.dk/media/dgge2q3l/021-26.pdf | hand | applies to OK26 | 2026-12-25: link only | n/a | [sick day and texts](sick-day-credit-and-agreement-texts-research.md) |
| MEDST-029-24 | Joint agreement OAO-S (HK), 5 July 2024 | https://cirkulaere.medst.dk/media/1380/029-24.pdf | hand | applies to OK24 | 2026-10-28 | n/a | [sick day and texts](sick-day-credit-and-agreement-texts-research.md) |
| MEDST-020-26 | Joint agreement LC/CO10 (PROSA), 18 June 2026 | https://cirkulaere.medst.dk/media/qimf0r1n/020-26.pdf | hand | applies to OK26 | 2026-10-28 | n/a | [sick day and texts](sick-day-credit-and-agreement-texts-research.md) |
| MEDST-012-25 | Joint agreement LC/CO10 (PROSA), 6 February 2025; a scanned copy | https://kost.dk/sites/default/files/2025-03/OK24%20STAT%20-%20Cirkul%C3%A6re%20om%20F%C3%A6llesoverenskomst%20mellem%20Finansministeriet%20og%20LC%20og%20CO10.pdf | hand | applies to OK24 | 2026-10-28 | n/a | [sick day and texts](sick-day-credit-and-agreement-texts-research.md) |
| MEDST-027-26 | Civil servants: children's sick days and more | https://cirkulaere.medst.dk/media/twmplgln/027-26.pdf | hand | applies to OK26 | 2026-12-25: link only | n/a | [sick day and texts](sick-day-credit-and-agreement-texts-research.md) |
| MEDST-024-26 | Repeal of the agreement on saving time off | https://cirkulaere.medst.dk/media/xewhlj0b/024-26.pdf | hand | in force | 2026-12-25: link only | n/a | [agreement cells](agreement-cells-reverification-research.md) |
| MEDST-035-24 | Agreement on senior schemes | https://cirkulaere.medst.dk/media/yxwgde4i/035-24.pdf | hand | in force | 2026-12-25: link only | n/a | [sick day and texts](sick-day-credit-and-agreement-texts-research.md) |
| MEDST-059-19 | Agreement on chef-pay, 3 July 2019 | https://pav.medst.dk/media/5q4ngqxn/059-19.pdf | hand | in force | 2026-12-25: link only | n/a | [agreement cells](agreement-cells-reverification-research.md) |
| PAV | The state's personnel guide, chapters 19, 23, 24 and 26. It lags OK26 | https://pav.medst.dk/pav/kapitel-19-arbejdstidsregler-mv/ | hand | in force | 2026-12-25 | n/a | [agreement cells](agreement-cells-reverification-research.md), [sick day and texts](sick-day-credit-and-agreement-texts-research.md) |
| PAV-36 | The state's personnel guide, chapter 36: paying back pay paid by mistake | https://pav.medst.dk/pav/kapitel-36-tilbagebetalingefterbetaling-af-loen-pension-mv/ | hand | in force | 2026-12-25 | n/a | [days owed](vacation-debt-year-end-research.md) |
| CFU-2026 | The OK26 settlement for the state, with annexes | https://medst.dk/media/oo1auuiu/ok26-forlig-medst-cfu.pdf | hand | in force | 2026-12-25: link only | n/a | [agreement cells](agreement-cells-reverification-research.md) |
| DIR-2003-88 | EU Working Time Directive | https://publications.europa.eu/resource/celex/32003L0088 | hand | in force | 2026-11-13 | n/a | [rest period](rest-period-24h-research.md) |

## Known changes ahead

| When | What | Source | Touches |
|---|---|---|---|
| 2027-05-01 | Særlige feriedage earned in 2026 are used from 1 May to 31 December 2027; those earned in 2027 are used in the calendar year 2028 | [CFU 2026, annex G](https://medst.dk/media/nqmhgcpe/bilag-til-cfu-forliget-2026.pdf), § 12 stk. 3-4, read 2026-12-25 | The use period of særlige feriedage, and their settlement. Not built, not researched |
| When it comes | The AC agreement for OK26 | – | Every AC cell for OK26 rests on the OK24 text |
| When it comes | The text that carries out the part-timer award of 4 February 2026 | [research](sick-day-credit-and-agreement-texts-research.md) | Overtime for part-timers |

## Ask an expert

Questions no source settles. Until they are answered, the middle column is our own choice, not the law. They go to the expert hand-off package (`phase-b-handoff-package.md`) before real employees use StatsTid.

| Question | What StatsTid does meanwhile | Decided in |
|---|---|---|
| What happens to vacation taken in advance and not earned back by 31 August, when the person stays? May the employer claim money, and may the two agree to repay in next year's days? | The debt is set to 0 at year-end and nobody is told (QUAL-372) | Not decided: TASK-15706. [Research](vacation-debt-year-end-research.md) |
| Is a leader's approval of the month enough as the agreement that § 7 requires for vacation in advance? No source says so | It counts as the agreement, without a warning | A code comment only (`SkemaEndpoints.cs`) |
| Where does the 7-day period for the weekly rest day start, and does it roll? | Fixed blocks of 7 days from the 1st of the month; known to be wrong in cases | QUAL-256 |
| What does "døgn" mean in "not 2 døgn in a row" for a shortened rest? | Not checked | QUAL-254 |
| Does the 1983 circular on postponed rest still work under the present order? | No postponement | ADR-044 |
| Does compensatory rest come on top of the next 11 hours, or inside them? | Not checked. "On top" if built first. The order now says it follows directly after the work | ADR-044, QUAL-254 |
| How does a night shift count toward the 10 working days between rest days? | Not modelled | QUAL-256 |
| Does the chef-pay rule reach PROSA pay groups 3-4 who do not meet § 8 stk. 3? | Not modelled | [agreement cells](agreement-cells-reverification-research.md) § 7 |
