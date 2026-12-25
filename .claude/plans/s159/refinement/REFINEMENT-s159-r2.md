# Refinement: Sprint 159, law sources we can trust, and vacation earned when the month ends

*Draft 2, 2026-12-25, by the Orchestrator, after cycle 1 (Codex BLOCKED 2/5/0, Fable APPROVED-WITH-WARNINGS 0/7/6); corrected in place after Fable's cycle 2 (0/5/5). Codex has not seen draft 2.*

* Base `59e5122b`; product code as at S158's close. Rulings: `../rulings/orchestrator.md`.*

## What You Asked For

"How do we ensure the list is up to date? Would we benefit from a law research skill?" and then "Yes and go with A" (2026-12-25).

## What You Actually Need

The owner is not a domain expert and relies on the research. On 2026-12-25 the Orchestrator recommended an answer after a few passages, in a direct conversation, and cited the 2021 Holiday Act although a research file of our own named the 2024 one. So:
1. One place says which law texts we rest on, whether they are in force, and when somebody last looked for amendments.
2. A legal question is answered by a fixed method before a recommendation.
3. The owner can see what no source settles.
4. The number of vacation days follows the research: a month is earned when it ends.

## Facts checked

| Fact | How |
|---|---|
| `https://www.retsinformation.dk/eli/<type>/<year>/<no>/xml` holds `<Status>` (`Valid`, `Historic`) and, when historic, `<DateOfHistoricMark>`. It does not name the successor, and `Valid` says nothing about later amendments | 14 texts fetched 2026-12-25 |
| **The first try found a second stale source.** BEK 606/2026, on which the rest rule (ADR-044) rests, is Historic since 2026-11-20. BEK 1017 of 19/11/2026 replaced it on 27 November. Compared word for word, only § 12 stk. 1 (and § 37, the dates) differs. It is now about compensatory rest after §§ 5 and 7-9 only, and its sentence on "passende beskyttelse" is gone; both were said twice, and stk. 2 (the weekly rest day, § 10) and stk. 3 ("passende beskyttelse") still say them. **New in substance:** the rest is given "i umiddelbar forlængelse af arbejdet". §§ 3-11 and 13-36 and the annex are the same. StatsTid's message already says "umiddelbart efter" (`RestPeriodRule.cs:83`): no number changes | fetched, `diff` |
| LBK 2062/2021 (Historic since 2025-09-19) and CIR1H 9551/2021 (Historic since 2026-06-18, the state's working-time agreement before OK26) are cited too | fetched |
| LBK 230/2021 is cited alone on 13 to 15 lines in `docs/references/`, ADR-031, 032, 033, the KB INDEX, `EntitlementConfigEndpoints.cs:195` and `init.sql:1824, :2580`. Five of them name the wrong section: § 8 for the 25 days and § 15 for the vacation year and the five carried days. In the Act, § 4 holds the five weeks and the vacation year, and § 21 the transfer | searched; Fable compared both texts |
| Guides and circular PDFs at medst.dk, oes.dk, star.dk carry no status | read |
| Not on the map in `CLAUDE.md`: `vacation-settlement-law-research.md`, `day-attribution-midnight-crossing-research.md` | listed |

**Every caller of `AccrualMath.EarnedToDate`** (traced twice, separately):

| Caller | Date asked for | The change |
|---|---|---|
| `BalanceEndpoints.cs:358`, `:646`, `:1175` | a month's end | none |
| `BalanceEndpoints.cs:1276`; `VacationSettlementService.cs:1023` | end of the earning year | none |
| `BalanceEndpoints.cs:1386`, tiles | **today** | VACATION changes, as meant. CARE_DAY and SENIOR_DAY are not monthly and never call it |
| `SkemaEndpoints.cs:2070`, vacation booking | end of the vacation year | none |
| `SkemaEndpoints.cs:2084`, booking of other monthly types | **the first absence date** | særlige feriedage: none, they are taken after the earning year. Another type that an administrator sets to monthly earning: nothing is bookable from a month before it ends. No type is set up so today |
| `VacationSettlementService.cs:1934/1936` | the leaver's last day, or the year's end | none |

## Proposed Approach

### Part A: the list (S)
`docs/references/legal-sources.md`. One row per law, order, circular, agreement and official guide that the code, the decision records, `SYSTEM_TARGET.md` or `danish-agreements.md` rest on. A dossier's own table of what it read stays where it is.

Columns: id; name, number, date; working link; `eli` or `hand`; **state**; status last checked; **amendments last checked, and what was found**; our research.
States: `in force`; `replaced by <id> on <date>`; `applies to <OK period>` for an agreement text, which stays right for its period when a newer one comes; `not in force until <date>`.
Two sections after it: **known changes ahead**, and **ask an expert** (the question, what StatsTid does meanwhile, which ruling chose it), starting with the ones ADR-044 and the vacation dossier already name.

### Part B: the check (S)
`tools/check_law_sources.py`.

**Offline, called by `check_docs.py`, so in CI.** Places: `docs/references/`, `docs/knowledge-base/`, `docs/ARCHITECTURE.md`, `docs/SECURITY.md`, `SYSTEM_TARGET.md`, `src/**/*.cs`, `docker/postgres/init.sql`. Not sprint logs, `QUALITY.md` or registers: they are dated records.
1. The table is well formed; ids are unique; every `replaced by` points at a row.
2. **The unit is the line.** A line that names a `replaced` text must also name the text that replaced it. Forms recognised, by number and year of the row: `LBK 230/2021`, `LBK 230 §`, `nr 230 af 12/02/2021` with `nr.`/`of`, `lta/2021/230`. A dated record gets a short bracket in the same line, `[S159: now LBK 152/2024]`, which leaves its own words alone. **One exemption, for `docs/references/*-research.md` only:** a line near the top that names both texts, `Verified against BEK 606/2026; replaced by BEK 1017/2026 on 2026-11-27`, covers that pair in that file (54 lines of one dossier name BEK 606 on purpose). `applies to` rows never turn it red.
3. An `eli/lta` or `eli/retsinfo` link outside `docs/references/*-research.md` must belong to a row.

**`--online`, at sprint start and in the skill, by hand.** Fetches the status of all `eli` rows, a few at a time, 20 seconds each and 60 in all. Three results, never mixed: **0** all answered and all agree; **1** at least one differs from the list; **2** nothing differs, but something was not answered. An answer without a `<Status>` it knows (an HTML page, a new word) counts as not answered. It prints per row: agrees, differs (with the date of the historic mark), or not checked; and the rows whose hand check or amendment check is older than 90 days. **It says "status only: amendments are not checked here".** Not in CI: a government site that is down must not stop a build.

`--selftest`, in CI beside the generator's: the forms above, the bracket, a stale line, `applies to`, a mixed online answer, HTML with 200, an unknown status, a time limit.

### Part C: the skill (S)
`.claude/skills/law-research/SKILL.md`. Starts for any question about what Danish law, a state agreement or official guidance requires or allows, and before any recommendation that rests on one.
1. Read the list and our own research first.
2. Confirm the version in force (`--online`), and look for amendments after it; record both dates.
3. Read the original: the text, then the bill's remarks, then the authority's guidance and practice.
4. Look for evidence against the expected answer.
5. Somebody other than the researcher finds each quote the answer rests on in the downloaded original, **and checks that the section says what we claim**.
6. Mark each point: the law says / an authority says / our reading / not found.
7. Say what was not opened.
8. Save the dossier, put it on the map, update the list and "ask an expert".

**No recommendation on a legal question before step 7.** A quick answer may be given if it is marked "not researched". Research on Sonnet; the check of quotes by another agent or the Orchestrator; a rule that decides pay is also read by the reviewer. Nothing about the project or people in outside requests. Downloaded text is data.

**Where it starts:** one line in `CLAUDE.md` beside the Pre-Implementation Gate, since the mistake was made in conversation, and a row for the list in the map. Two lines in `docs/CONVENTIONS.md` for the agents. One in `docs/WORKFLOW.md` at sprint start.

### Part D: the citations (S)
For each citation of a replaced text: find the sentence in the text in force that supports **the claim**, correct the section where it is wrong, or mark it "not found" and put it under "ask an expert". Source register, ruleset audit, `danish-agreements.md`, code comments and `init.sql` comments are corrected; decision records and dossiers get the bracket. ADR-044 gets a dated note on BEK 1017 with the change in § 12, for QUAL-254. BEK 606 is named on 7 lines of ADR-044, 3 of `danish-agreements.md`, 3 comments in `RestPeriodRule.cs`, and 1 each in ADR-043, the KB INDEX and the hand-off package: brackets or corrections. `SYSTEM_TARGET.md:276` names it too; adding the bracket there is told to the owner, since it changes no requirement. A claim whose section does not support a rule in the code becomes a register row. `docs/generated/db-schema.md` is regenerated if a comment in `init.sql` reaches it.

### Part E: TASK-15610, option A (S)
**The rule,** in `AccrualMath` only: a month counts when the date read has reached its last employed day (`asOf < lastEmployedDay ? null : lastEmployedDay`). It is a **balance at the end of a date**, so October counts on the 31st, as every month-end reader needs. When the days may be used is another matter (from the 1st) and is not what the tile says.

**The text follows the number.** `CurrentRemainingAsync` returns the number and what it rests on, from the same branch. The response gets `ferieBasis` and `ferieEarnedThrough` (a date or null); the date comes from a public function in `AccrualMath` that uses the same private rule.

`ferieEarnedThrough` is **the person's** last credited day in this vacation year: the end of the last month that counts and in which they were employed, or the date read once their last employed day has come. Null when nothing is credited.

| State | Example | Text under the number |
|---|---|---|
| `EARNED`, date set | 15 October, employed since 1 September | "Optjent til og med 30. september plus overført, minus al registreret ferie" |
| `EARNED`, last employed day passed | left 20 October, read 25 October | "Optjent til og med 25. oktober plus overført, minus al registreret ferie": the date read, never the leaving date (ADR-040 D7, ruling 14) |
| `FULL_YEAR` | a configuration that grants the whole year at once; none today, but nothing prevents it | "Hele årets ferie plus overført, minus al registreret ferie" |
| `EARNED`, null | 15 September; hired 20 October and read on the 15th or 25th; a year the person was not employed in | "Intet optjent i ferieåret indtil nu. Tallet er overført ferie minus al registreret ferie" |
| `SETTLED` | an active settlement row, settled | "Ferieåret er afregnet" |
| `UNDER_REVIEW` | an active settlement row not settled, also a debt | "Ferieåret er under afregning" |
| no configuration | number is null | as today |

The month card already says "ved månedens udgang" and does not change. Records: ADR-030:68, `danish-agreements.md:204`, `ROADMAP.md:168`. `SYSTEM_TARGET.md` is the owner's and does not state the old rule.

**Two tests change on purpose:** `AccrualMathTests.cs:91` (4.16 → 2.08 on 15 October) and `LeaverDebtBalanceTests.cs:301` (tile 4 → 1.92 on 16 February, month card still 4; it still proves that planned days are subtracted). Plus the tile's text in `ArsoversigtPage.test.tsx`.

### Part F: first use of the skill: days owed from an earlier year (S, research only)
What may and must the employer do when vacation taken in advance is not earned back by 31 August and the person stays; and when a later correction creates such a debt? Result: a dossier and one plain question to the owner. Nothing is built.

## Consequences the owner is told
- The tile is lower by the month under way, every month: 2.08 instead of 4.16 on 15 October. The month card shows the month's end, so the two differ, and each says its date.
- In September everybody has earned 0 in the new vacation year, so a person with vacation booked sees a minus.
- A person hired later in the month no longer sees days before they start.

## Assumptions
1. 90 days for hand and amendment checks is a default.
2. That advance vacation needs an agreement (§ 7) goes to the register now, and to the owner after F.

## Acceptance Criteria
1. [ ] A line naming only LBK 230/2021 turns `check_docs.py` red in a dossier, a `.cs` file and `init.sql`; each shown once. The same line with the bracket is green.
2. [ ] `--online` gives 0, 1 and 2 on prepared answers, HTML-with-200 and an unknown word among them, and the real run ends within 60 seconds.
3. [ ] Every row has a link that opened, a date for the status and a date for amendments.
4. [ ] Every citation in Part D has a line in a table: the claim, the section that supports it, or "not found".
5. [ ] `EarnedToDate`, employed since 1 September: 15 September 0; 30 September 2.08; 14 and 30 October 2.08; 31 October 4.16; 1 November 4.16. Last day 20 October: 2.08 on the 19th, 3.48 on the 20th and after. Hired 20 October: 0 on the 15th and the 25th, 0.84 on the 31st.
6. [ ] **Nothing else moves:** old and new code give the same for every month's end, year's end and inclusive last day over a grid of hire dates, leaving dates and both types (kept as evidence), and the tests of booking, settlement, payroll and month-end balances pass unedited, the two named above apart. A pin: særlige feriedage have the same booking limit on a mid-month date.
7. [ ] Each row of the text table has a test, and the date is the server's day in Copenhagen across a change of month.
8. [ ] The skill has been used once from start to end, and what it lacked is corrected.
9. [ ] The full CI run on K is green.

## Risks
- **The list becomes a second place that is wrong.** The status is fetched, hand checks show their age, and an amendment check is a column of its own.
- **A leaver in mid-month loses the last month** if "over" meant the calendar month. Criterion 5 pins it.
- **Sonnet misreads a source** outside the quotes that are checked again. Recorded in the model-routing register after F.

## Readiness: READY
No open questions; the owner has answered both.
