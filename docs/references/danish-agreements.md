# Danish State Sector Agreement Reference

> Summary of AC, HK, and PROSA agreement rules for agent context. Source of truth: CentralAgreementConfigs (SharedKernel) and wage_type_mappings (init.sql).
>
> **Cross-references** (added S36 TASK-3608 for traceability; full prose rewrite deferred to S41 TASK-4106):
> - [`docs/references/agreement-source-register.md`](agreement-source-register.md) — per-cell source-of-truth with cirkulær cites + confidence levels + Phase B sign-off. Row IDs cited inline below as `[SR-XXX-OKXX-NNN]`.
> - [`docs/references/role-dimension-audit.md`](role-dimension-audit.md) — within-OK role distinctions; chefkonsulent merarbejde-entitlement gap.
> - [`docs/references/agreement-ruleset-audit.md`](agreement-ruleset-audit.md) — code-vs-seed-vs-source comparison with classification.

## Agreements Overview

| Code | Full Name | Description |
|------|-----------|-------------|
| AC | Akademikernes Centralorganisation | Academic employees (university-educated civil servants) |
| HK | Handels- og Kontorfunktionærerne | Office and administrative staff |
| PROSA | IT-professionelle | IT professionals |
| AC_RESEARCH | Akademikernes Centralorganisation (Researchers) | Academic researchers with annual activity norm (1924h) |
| AC_TEACHING | Akademikernes Centralorganisation (Teaching) | Teaching staff with reduced annual norm (1680h, research obligations) |

## OK Versions

- **OK24**: Effective 2024-04-01
- **OK26**: Effective 2026-04-01
- Version resolved by **entry date**, not current date (ADR-003)
- OK26 configs are currently placeholders identical to OK24 values, with two exceptions since S148: the child's sick days per illness (2 under OK24, 3 under OK26) and the call-home day's wage-type rows (OK26 only); see "Entitlement Quotas" and "Wage Type Mappings" below

## Key Behavioral Differences (RES-001)

| Property | AC | HK | PROSA | AC_RESEARCH | AC_TEACHING | SR rows |
|----------|----|----|-------|-------------|-------------|---------|
| HasOvertime | false | true | true | false | false | SR-AC-OK24-021 / SR-HK-OK24-004 / SR-PROSA-OK24-001 (in mirrors-HK bundle) |
| HasMerarbejde | true | false | false | true | true | SR-AC-OK24-007 / SR-HK-OK24-005 / SR-PROSA-OK24-001 / SR-AC_RESEARCH-OK24-001 / SR-AC_TEACHING-OK24-001 |
| Supplements (Evening/Night/Weekend/Holiday) | all disabled | all enabled | all enabled | all disabled | all disabled | SR-AC-OK24-024 (compound, all-disabled) / SR-HK-OK24-008 (all-enabled quad) / SR-PROSA-OK24-001 / AC variants in 001 bundles |
| OnCallDutyEnabled | false | true | true | false | false | SR-AC-OK24-025 / SR-HK-OK24-015 / SR-PROSA-OK24-001 / AC variants in 001 bundles |
| OnCallDutyRate | -- | 0.33 | 0.33 | -- | -- | SR-AC-OK24-026 (inert) / SR-HK-OK24-016 (load-bearing) |
| CallInWorkEnabled | false | true | true | false | false | SR-AC-OK24-027 (compound) / SR-HK-OK24-017 / SR-PROSA-OK24-001 |
| CallInMinimumHours | -- | 3.0 | 3.0 | -- | -- | SR-AC-OK24-027 (inert) / SR-HK-OK24-017 (load-bearing) |
| TravelTimeEnabled | true | true | true | true | true | SR-AC-OK24-028 / SR-HK-OK24-018 (compound w/ rates) |
| WorkingTravelRate | 1.0 | 1.0 | 1.0 | 1.0 | 1.0 | SR-AC-OK24-029 / SR-HK-OK24-018 |
| NonWorkingTravelRate | 0.5 | 0.5 | 0.5 | 0.5 | 0.5 | SR-AC-OK24-030 / SR-HK-OK24-018 |
| MaxFlexBalance | 150.0 | 100.0 | 120.0 | 150.0 | 150.0 | SR-AC-OK24-011 / SR-HK-OK24-002 / SR-PROSA-OK24-002 (divergent) |
| FlexCarryoverMax | 150.0 | 100.0 | 120.0 | 150.0 | 150.0 | SR-AC-OK24-012 / SR-HK-OK24-003 / SR-PROSA-OK24-003 (divergent) |
| NormModel | WEEKLY_HOURS | WEEKLY_HOURS | WEEKLY_HOURS | ANNUAL_ACTIVITY | ANNUAL_ACTIVITY | SR-AC-OK24-020 (compound) / SR-AC_RESEARCH-OK24-002 (divergent) / SR-AC_TEACHING-OK24-002 |
| AnnualNormHours | -- | -- | -- | 1924 | 1680 | SR-AC-OK24-020 (inert in AC) / SR-AC_RESEARCH-OK24-003 (load-bearing) / SR-AC_TEACHING-OK24-003 (divergent) |
| WeeklyNormHours | 37.0 | 37.0 | 37.0 | 37.0 | 37.0 | SR-AC-OK24-001 (universal state-sector norm) + cross-agreement HIGH confidence |
| ~~NormPeriodWeeks~~ *(removed, S150 W3)* | 1 | 1 | 1 | 1 | 1 | SR-AC-OK24-020 / SR-AC_RESEARCH-OK24-004 (inert under ANNUAL_ACTIVITY) |

> **S147 note (2026-10-30, ADR-043 ACCEPTED).** ADR-043 retires four of these cells. The values above are what the code does today, and they stay until S148 builds each replacement:
> - **`MaxFlexBalance` and `FlexCarryoverMax`** (D6). There is no central state flex agreement (PAV 19.5.1), so a flex cap is each institution's own local setting, unset unless the institution sets it. Built in S148's config stage; the pay effect comes in stage 1.
> - **`NormPeriodWeeks`** (D1). The norm period is the calendar month. Built in S150 stage 1 (TASK-15030; stage 1 moved from S148 to S150): the engine judges the calendar month. *(2026-12-18: the setting itself left the code and the seed in S150 W3, TASK-15072. `MaxFlexBalance` left in S150 wave 2c and `FlexCarryoverMax` in S148, so those two rows above are history too.)*
> - **`OnCallDutyRate` 0.33 and `NonWorkingTravelRate` 0.5** (D11). Each time type gets three facts per agreement instead: a worked-time fraction, a supplement basis and a rest flag. For AC-agreement staff, travel is the only special time type. Built with D11's later stage, S148 stage 2 or later.

> **S148 note (2026-11-25).** **`FlexCarryoverMax` is retired:** no calculation ever read it, and S148 removed it from the code, the schema and the editors (C-6/C-7, TASK-14816). Its row above and the Position Overrides table's `FlexCarryoverMax` column below are history. `MaxFlexBalance` keeps the values above in the central configuration. An institution's own flex settings (plus and minus caps, settlement and test periods, the actions above the cap and on leaving) are recorded and validated in the local profile since S148, and no calculation reads them until S149 (stage 1).

> **S150 note (2026-12-03): `MaxFlexBalance` is retired.** The central cap (HK 100 h, PROSA 120 h, AC 150 h) and the position override's cap were never set by an agreement (ADR-043 D6, RQ-j). Since S150 wave 2b the engine does not read them (TASK-15031), and S150 wave 2c removed them from the code, the schema, the API, the validators and the editors (TASK-15041, TASK-15042). The `MaxFlexBalance` row in the table above and the Position Overrides table's `MaxFlexBalance` column below are history. Flex above an institution's own plus cap is forfeited, or paid 1:1 under `PAY_1_1` (TASK-15031). The S148 note's sentence that `MaxFlexBalance` keeps its central values no longer holds.

### Supplement Time Windows (HK/PROSA only)

> **S146 D4 note (2026-10-23): contradicted by a verified primary source; still in force in code.** The state has one unsocial-hours supplement, +25 % for weekdays 17:00-06:00, weekends, public holidays, Grundlovsdag after 12:00 and 24 Dec after 14:00 (state working-time agreement § 13); ordered weekend or holiday work gets +50 % compensation on top and is left out of the monthly hours count (§ 14). No 1.50 night rate, no Saturday/Sunday difference and no 2.0 Sunday or holiday rate exist for general HK or PROSA. Grundlovsdag is not a public holiday, yet it is paid at 2.0 today *(S150 note, 2026-12-02: no longer; since TASK-15021 the supplement reads `DanishCalendar`, where 5 June is an ordinary weekday, so timed work there earns no holiday supplement; the single +25 % supplement and § 14 remain stage 2)*. See `docs/references/agreement-cells-reverification-research.md` (C1, C2); register QUAL-227. The rebuild is the S147 model program.

> **S147 note (2026-10-29): ADR-043 D7 and D9 decide the rule (ACCEPTED 2026-10-29); built in S148.** In plain words: the table below is what the code pays today, not the rule. HK and PROSA have **one** +25 % supplement, for work 17:00–06:00, at weekends, on public holidays, on Grundlovsdag from 12:00 and on 24 December from 14:00 (§ 13), and it is due only for work placed there by order or under an approved roster: an evening an employee chose under flex earns nothing extra. Ordered or rostered weekend and public-holiday work for day workers also earns § 14's +50 % (as time off or pay, the employer's choice), kept out of the month's hours count, with no overtime on top. Both apply to staff exempt from overtime and to part-timers' extra hours. §§ 13–14 are word for word the same in OK24 and OK26, so there is one set of windows. Grundlovsdag is not a public holiday (D9). No 1.50 night rate and no 2.0 Sunday or holiday rate exist for general HK and PROSA. AC stays without supplements. **Timing:** S148 stage 1 pays no supplement at all, because the placement fact only exists from stage 2; stage 2 pays the new supplement, reading Skema's clock intervals (D10).

> **S150 note (2026-12-03): the code no longer pays from the table below.** Since S150 wave 2b (TASK-15030; marker `monthly-norm-v1`), `SUPPLEMENT_CALC` answers with no lines: no supplement is paid until stage 2 records which hours were ordered or placed by an approved roster (ADR-043 D3, D7; the interim limit is QUAL-BF-020). The table is kept as history.

| Supplement | Start | End | Rate | SR rows |
|------------|-------|-----|------|---------|
| Evening | 17:00 | 23:00 | 1.25 | SR-HK-OK24-009 (windows compound) + SR-HK-OK24-010 (rate) |
| Night | 23:00 | 06:00 | 1.50 | SR-HK-OK24-009 + SR-HK-OK24-011 |
| Weekend (Saturday) | -- | -- | 1.50 | SR-HK-OK24-012 |
| Weekend (Sunday) | -- | -- | 2.00 | SR-HK-OK24-013 |
| Holiday | -- | -- | 2.00 | SR-HK-OK24-014 |

PROSA mirrors HK on all 5 cells per SR-PROSA-OK24-001 "mirrors HK" bundle.

### Overtime Thresholds (HK/PROSA only)

> **S146 note (2026-10-23): contradicted by a verified primary source; still in force in code.** Neither threshold was ever sourced (both rows read "pending (Phase B)"). The state working-time agreement pays HK and PROSA (pay groups 1-2) overtime at a **flat +50%** for hours above the period's norm, only for ordered or necessary work, with part-timers' hours up to full time at 1:1 (§ 8). The period is a calendar month, not a week (§ 4 stk. 2). No 100% tier exists for general HK or PROSA. See `docs/references/overtime-flex-model-research.md` (V2, V4); register QUAL-215, QUAL-218. The rebuild is the S147 model program (owner OQ-3 = (b)).

> **S147 note (2026-10-29): ADR-043 D4 decides (ACCEPTED 2026-10-29); built in S148.** HK and PROSA (pay groups 1–2) overtime is a flat +50 % on decided hours above the month's norm, with no 37/40 h thresholds and no 100 % tier; `OvertimeThreshold50/100` retire (weekly overtime retires in stage 1; the +50 % arrives in stage 2). **The S146 note's "part-timers' hours up to full time at 1:1 (§ 8)" is the printed text, and it is not applied.** By owner ruling of 2026-10-29 (D-10: F-7 = (c), default (ii)), § 8 stk. 2's 1:1 band is not applied, provisional until the state publishes the text implementing the binding award of 4 February 2026, **FV2025-795** (none as of 28 October 2026). In plain words: a part-timer is a full-timer with a smaller norm, so an ordered or accepted hour above a part-timer's own norm earns +50 %, as a full-timer's does. The rule is held as a dated, named variant (`PartTimeBandRule`), so the state's text can switch in on its date (ADR-043 provisional items 1 and 2; owed research R-D, R-E). Who earns overtime at all is the overtime regime HR records per person: HK staff above the pay ceiling are exempt, PROSA pay groups 3–4 earn merarbejde.

> **S150 note (2026-12-03): the thresholds are no longer read.** Since S150 wave 2b (TASK-15030) the engine makes no overtime or merarbejde line; every hour above the month's norm is flex. Overtime at +50 % for ordered hours returns in stage 2 (ADR-043 D4; the interim limit is QUAL-BF-018). The table is kept as history. *(2026-12-18: since S150 W3, TASK-15072, the two settings are gone from the code and the seed.)*

| Threshold | Hours | SR rows |
|-----------|-------|---------|
| OvertimeThreshold50 | 37.0 | SR-HK-OK24-006 (load-bearing for HK; inert for AC per SR-AC-OK24-022) |
| OvertimeThreshold100 | 40.0 | SR-HK-OK24-007 (load-bearing for HK; inert for AC per SR-AC-OK24-023) |

## Weekly Settlement Rules (owner ruling, 2026-10-01)

> **S146 note (2026-10-23): the premise below is contradicted; the rulings stay in force in code, provisionally.** The note below says the agreement sources are silent on the norm period. They are not: the state working-time agreement § 4 stk. 2 sets **one calendar month** for HK and PROSA ("Arbejdstiden beregnes for en periode på 1 måned"), and PAV 19.2.4.1 says how hours fall across days and weeks "does not matter". The register row cited for the silence (SR-AC-OK24-020) points at a section on form of employment. **Owner ruling S146 OQ-2 = (a):** Q2 = A, Q3 = F1 and Q7 (b) are superseded in principle by the verified sources, stay in force in code until the model program replaces them, and get no new work (QUAL-209/210/212/213 frozen). The per-day `DayNorm` sum is expected to survive in a new form (a month's norm is the per-day sum minus weekday holidays). See `docs/references/overtime-flex-model-research.md` (V1, V12); register QUAL-215, QUAL-216, QUAL-222.

> **S147 note (2026-10-29): this whole section is superseded by ADR-043 D1 and D2 (ACCEPTED 2026-10-29); it stays in force in code until S148 stage 1.** In plain words: there is no weekly settlement any more. The norm is the calendar month (7.4 h × the month's working days, pro rata, minus weekday søgnehelligdage), and an hour above it is flex unless a leader ordered or accepted it. Q2 = A survives only as the month norm's building block, the per-day amount `round(weekly × fraction ÷ 5, 2)` summed over the month's norm-bearing weekdays (ADR-043 provisional item 6). Q3 = F1's settle-when-the-week-closes machinery, the prior-month approval wait, the mid-week agreement refusal (Q5 (c), QUAL-209) and Q7 (b) retire in stage 1. The text below is kept as the record of what the code does until then. *(2026-12-18, S150 W3: Q3 = F1's machinery, the prior-month approval wait, the mid-week agreement refusal (QUAL-209) and the Sunday half of Q7 (b) are retired in code (TASK-15073, TASK-15070, TASK-15071); the text below records what the code did until then.)*

> **S150 note (2026-12-03): no longer in force in the engine.** Since S150 wave 2b (TASK-15030, marker `monthly-norm-v1`) the engine judges the calendar month: the norm is 7.4 h × the month's working days at the fraction, less weekday søgnehelligdage, and every hour above it is flex. Payroll still runs the weekly context-day reads and the mid-week refusal (F1) until S150 wave 3 retires them *(retired 2026-12-18, S150 W3, TASK-15070)*. The rulings below are history.

> Added 2026-10-20 (S145). Source: **owner ruling, 2026-10-01** (S145 Q2 and Q3). The agreement sources are silent on both questions (`SYSTEM_TARGET.md:43`; `agreement-source-register.md:506`, "1-week norm period, no multi-week averaging"), so these are the system's rulings, not cirkulære text. A domain expert may still confirm whether a state-sector convention exists; if one does, it is a later ruling change. Implemented once, in `SharedKernel/Calendar` (`DayNorm`, `WeeklyContext`), shared by the Rule Engine, payroll and the Skema screen (ADR-002, S145 amendment).

Norm, overtime and merarbejde are judged **week by week, Monday to Sunday**, never a whole month against one week's norm (QUAL-186).

### Per working day: a week with a mid-week hours change (Q2 = A)

- Each weekday's norm, and each overtime threshold, is `weekly × that day's part-time fraction ÷ 5`; Saturday and Sunday carry 0. A week's figure is the **sum of its days**, so the payslip equals what the employee sees on the Skema screen, day by day.
- **Precision rule.** A per-day amount is `Math.Round(weekly × fraction / 5, 2)`, half-to-even (the .NET default), from one shared helper; week and month figures are sums of per-day amounts; line hours have 2 decimals. The stored fraction for 30 h is 0.811 (NUMERIC(4,3)), so a 30-hour weekday's norm is **6.00** (37 × 0.811 ÷ 5 = 6.0014) and its 100% threshold **6.49** (40 × 0.811 ÷ 5 = 6.488).
- *Worked example:* the week of 14–20 September 2026, 8 h worked every weekday, hours cut from 37 to 30 from Wednesday 16th. Norm = 2 × 7.40 + 3 × 6.00 = 32.80; 100% threshold = 2 × 8.00 + 3 × 6.49 = 35.47. HK is paid `OVERTIME_50` **2.67** and `OVERTIME_100` **4.53**; AC is paid **7.20** merarbejde. Treating each part as a full week would pay nothing.
- *Options not chosen:* per calendar day (puts norm on weekends); Monday's fraction governs (pays up to a week under the old contract); the week-end fraction governs (the same flaw reversed); hours changes only on Mondays (HR would record a date other than the contract's).

### Settle when the week closes: a week crossing a month boundary (Q3 = F1)

- A Monday–Sunday week is **settled by the month containing its Sunday** (for a leaver, by the month of the last employed day), and **all of the week's excess is dated that day**. A month pays only what is dated inside it.
- *What this means in practice:* (i) after a mid-week position change, the week's overtime maps under the codes of the part that holds the Sunday; (ii) the week 30 March – 5 April 2026 crosses the 1 April OK24 → OK26 boundary: it is dated 5 April and keyed OK26 (identical values today); (iii) overtime from a month's last days is paid with the next month; (iv) months must be approved in calendar order, because a month whose first week reaches into the previous month waits for that month's approval; (v) recalculating a month does not correct the next month's settled week, so the correction names the next month instead (Q7 (b)).
- *Options not chosen:* F2, provisional settlement hour by hour with each hour dated on its own day, was more precise, but under Q2 it settles hours on assumptions about next month's fractions and would need a reconciliation design for amounts already paid. Clipping the week to the month was rejected because it breaks the weekly rule.

*Related, a lean rather than an owner ruling:* a week cannot be judged under two agreements (HK pays tiered overtime, AC merarbejde 1:1), so a month with an agreement change inside a settled week, on a day other than its Monday, is refused and handled manually (Q5 (c); QUAL-209). *(Retired 2026-12-18, S150 W3, TASK-15070 and TASK-15071: such a month is paid part by part, and no worklist row is blocked; QUAL-209 closed.)*

## Compensation Model

> **S146 note (2026-10-23): two cells contradicted by a verified primary source.** (1) For HK, time off vs pay is **the employer's** choice (PAV 19.2.7.1), so `EmployeeCompensationChoice = true` is contradicted; the deadline is 3 months from the end of the **norm period** (§ 10). (2) PROSA is described below as "afspadsering or payment 1:1"; § 8 gives +50%. Payroll also ignores `DefaultCompensationModel` today. See `docs/references/overtime-flex-model-research.md` (V10); register QUAL-221. The AC row's citation (043-19 § 4; corrected in S159 to CIR1H 9333/2025) is "Basisløn" (base pay), not the compensation rule (AC § 14 stk. 5-6); QUAL-215.

> **S147 note (2026-10-29): ADR-043 D8 decides (ACCEPTED 2026-10-29); built in S148 stage 2.** In plain words: the employer chooses for HK, PROSA and AC, time off first. The default is time off at +50 % (6 decided hours = 9 hours off); pay only when time off is judged impossible or inappropriate, recorded with a reason. `EmployeeCompensationChoice` and its routes retire, so the table's `true` cells are today's seeds, not the rule; PROSA's "1:1" becomes +50 %. The employee keeps two elections of their own: agreeing to postpone an earning's time off (up to a year), and choosing saved days at the deadline. Each earning sits in an overtime account of dated movements with § 10's 3-month clock, replacing the yearly balance (HRP-021). AC's time-off deadline is owed research (R-B).

> Added 2026-05-18 (S35 / TASK-3504). The `DefaultCompensationModel` + `EmployeeCompensationChoice` fields were introduced in S17 (Overtime Governance & Compensation Model) but were never back-filled into this reference doc. Source of truth: the overenskomst cirkulærer cited per agreement below. Encoded values live in `init.sql` agreement_configs seed rows + `CentralAgreementConfigs.cs`.

The two fields govern how overtime/merarbejde compensation is delivered per agreement:

- **`DefaultCompensationModel`** — `"AFSPADSERING"` (time-off-in-lieu) or `"UDBETALING"` (payment).
- **`EmployeeCompensationChoice`** — `true` if the employee may choose, `false` if the employer determines feasibility per the cirkulære.

| Agreement | DefaultCompensationModel | EmployeeCompensationChoice | Source citation | SR rows |
|-----------|--------------------------|----------------------------|-----------------|---------|
| AC | AFSPADSERING | false | [CIR1H 9333/2025](https://www.retsinformation.dk/eli/retsinfo/2025/9333) § 14 stk. 5-6: afspadsering as far as possible; payment as fallback when afspadsering infeasible; employer determines feasibility | SR-AC-OK24-005 (model, HIGH-confidence post-S35) + SR-AC-OK24-006 (choice) |
| HK | AFSPADSERING | true | HK Stat overenskomst — default afspadsering within 3 months; employee has right to payment if not arranged in time | SR-HK-OK24-021 (model) + SR-HK-OK24-020 (choice) |
| PROSA | AFSPADSERING | true | PROSA stat overenskomst — default afspadsering or payment 1:1; employee right per agreement | SR-PROSA-OK24-001 (mirrors HK bundle) |
| AC_RESEARCH | AFSPADSERING | false | Inherits from AC base agreement | SR-AC_RESEARCH-OK24-001 (mirrors AC bundle) |
| AC_TEACHING | AFSPADSERING | false | Inherits from AC base agreement | SR-AC_TEACHING-OK24-001 (mirrors AC_RESEARCH bundle) |

### Historical correction (2026-05-18, S35 / TASK-3503)

The AC family (AC + AC_RESEARCH + AC_TEACHING) seeds originally carried `'UDBETALING'` due to an S17 inheritance trap: the model default in `AgreementRuleConfig.cs:67` **was** `"UDBETALING"` (flipped to `"AFSPADSERING"` at S122 — see the S122 subsection below), and the AC entries in `CentralAgreementConfigs.cs` did not override it. This inverted the cirkulære rule. Classified under the [ROADMAP rule correction policy](../../ROADMAP.md) (committed 2026-05-18) as **bug-with-no-past-impact** — pre-launch posture, no past periods exist, forward-only correction. See commit message of `S35 TASK-3503` for full source URLs (Personalestyrelsen + Akademikerne + Djøf + Folketinget + DM).

### S122 completion of the S35 lineage (2026-07-24, TASK-12200)

S35 fixed only the **seed values**; the S17 trap's **default heads** survived and kept inverting the rule wherever a config was built without an explicit model. S122 eradicated all of them and installed the authority the value set never had:
- **Every `"UDBETALING"` default flipped to `"AFSPADSERING"`** — 2 DB DEFAULTs (`agreement_configs.default_compensation_model`, `overtime_balances.compensation_model`), 3 CLR property defaults (`AgreementRuleConfig.cs:67`, `AgreementConfigEntity.cs:67`, `OvertimeBalance.cs:13`), and 4 hand-rolled test-fixture DDL heads.
- **Two genuinely-live field-loss inversions fixed** (they wrote the CLR default UDBETALING into real configs): `PositionOverrideConfigs.ApplyOverride` and the admin config-clone endpoint now copy all four overtime-governance fields.
- **The vocabulary authority** is now the DB CHECK `agreement_configs_default_compensation_model_check` / `overtime_balances_compensation_model_check` (`IN ('AFSPADSERING','UDBETALING')`) — the model column values can no longer drift from this table, and the spec-enum on the response members is declared citing it (PAT-012). Same forward-only, bug-with-no-past-impact classification as S35.

### Forward reference (S36+ / ADR-024 — pending)

**Within-OK role distinction is NOT currently modeled.** The state-sector overenskomst distinguishes between *fuldmægtig*, *specialkonsulent*, and *chefkonsulent* under AC; specialkonsulent + chefkonsulent **LOSE the contractual right to merarbejde compensation** per the cirkulære, but the system today treats all AC employees identically. Production chefkonsulent users would receive contractually-wrong compensation.

Modeling gap scheduled for the S36–S41 program (`.claude/plans/PROGRAM-s36-s41-domain-correctness.md`):
- **S36–S37 Phase A inventory** — source register + role-dimension audit + ruleset audit (with domain-expert validation running parallel as Phase B).
- **S38 Phase C design** — ADR-024 settles role-within-agreement placement + tri-state `MerarbejdeCompensationRight: CONTRACTUAL / DISCRETIONARY / NONE` replacing the current binary.
- **S39–S41 implementation** — `role_within_agreement_configs` table + `ConfigResolutionService` extension + payroll mapping cutover + exhaustive D-test matrix.

See ROADMAP Phase 4e "S35 domain-correctness discovery (LAUNCH-BLOCKING)" for the systemic framing.

### Forward reference (S36 source register)

Per-cell full citation + confidence level (HIGH/MEDIUM/LOW) + interpretation authority (Personalestyrelsen / Akademikerne / negotiated / contested) + verification date now lives in [`docs/references/agreement-source-register.md`](agreement-source-register.md) (created S36 TASK-3601 + populated through TASK-3605). The SR row references inline above point to specific entries. Phase B sign-off cycles will fill `last_verified_by` + `decision_date` per cell.

## Rest Periods (S148)

> **In plain words.** Since S148 the 11-hour daily rest is checked the way the authority (Arbejdstilsynet) applies
> the law: at the end of every piece of work, look back 24 hours; those 24 hours must hold at least 11 unbroken
> hours of rest. So nobody may still be working more than 13 hours after their last full rest ended. Before S148
> StatsTid grouped work by the day it started and measured only between days, so one shift over 13 hours, a day
> shift followed by a night shift, or a split day over 13 hours showed no finding (QUAL-253, fixed in S148 wave 3b
> by owner Q2, 2026-11-13). The verified research is `docs/references/rest-period-24h-research.md`; the model is
> ADR-044. The checks read the clock times typed in Skema.

| Rule | In StatsTid since S148 | Source and register |
|------|------------------------|---------------------|
| Daily rest | At least `MinimumRestHours` unbroken hours inside the 24 elapsed hours before each work end. Exactly the minimum passes; short rests are never added together | Arbejdsmiljøloven § 50, BEK 1017/2026 § 3; QUAL-253 (fixed) |
| The minimum | 11.0 hours for every agreement and OK version (seed) | |
| "13 hours" | Not a setting: 24 minus the minimum | |
| Time | Elapsed hours in Europe/Copenhagen, the zone passed in by the host, so the clock-change nights are 23 and 25 hours long | |
| Dating | A finding is dated the day its work ends and belongs to that day's month; one finding per day, the lowest value | |
| Read window | From two days before the month | |
| Shown value | Rounded down to one decimal, so 10 h 59 min shows 10.9, never "11.0" | |
| Permitted cut (HK, PROSA) | Where the agreement allows derogation (`RestPeriodDerogationAllowed`: HK and PROSA), a rest of at least 8 hours is a warning and a shorter one a violation. The warning says what StatsTid does not check: at most once per 7 days (twice by local agreement), never two days in a row, and equal compensatory rest straight after | BEK 1017/2026 § 19; Statens arbejdstidsaftale § 12; QUAL-254 (frequency and compensatory rest not modelled) |
| AC staff | No derogation flag (the AC agreement has no rest clause). AC staff and managers are checked like everyone else, although some may be exempt person by person | BEK 1017/2026 § 6, never per group (PAV 19.8); QUAL-255 |
| Weekly rest | Simplified: a 7-day block, counted from the month's first day, in which every day has a work start is flagged. The legal test (35 unbroken hours, at most 6 days apart; 10 working days under the state agreement § 12 stk. 3; on-call never counts toward it) is not built | QUAL-256 (High) |
| 48-hour average | Average weekly hours over the checked period above 48.0 is a violation; the configured reference period (17 weeks in every seed) is not read | QUAL-123 |
| Days not on the clock | A day whose hours are not all typed as clock times is listed once a month as "Hviletid ikke kontrolleret for N dage", as information, not as a breach | Owner ruling R-22; QUAL-234 |

**Open legal questions.** Five points the sources leave silent are in `phase-b-handoff-package.md`, "S148
additions": the 7-day anchor, "døgn" in "not two days in a row", CIR 9807/1983, where compensatory rest sits, and
how a night shift counts toward the 10 working days. A sixth, what to assume before the first record, has a default:
time with no registered work is rest.

## Entitlement Quotas

Source: `DefaultEntitlementConfigs.cs` and `entitlement_configs` seed data.

| Entitlement Type | Annual Quota | Reset Month | Per-Episode | Pro-Rate Part-Time | Carryover Max | Min Age | Notes | SR rows |
|-----------------|-------------|-------------|-------------|-------------------|---------------|---------|-------|---------|
| VACATION | 25 days | September (9) | No | No (day-count flat per Ferieloven §5; ADR-031) | 5 days | -- | Ferie (ferieaar) | SR-AC-OK24-013 (quota, HIGH per Ferieloven) + SR-AC-OK24-032 (sub-fields) |
| SPECIAL_HOLIDAY | 5 days | January (1) | No | No (day-count flat per Ferieloven §5; ADR-031) | 0 | -- | Saerlige feriedage (calendar-year cycle, reset 1 Jan — corrected from a pre-S80 September defect per QUAL-010; both cited SR sources state January) | SR-AC-OK24-031 (quota) + SR-AC-OK24-036 (sub-fields) |
| CARE_DAY | 2 days | January (1) | No | No | 0 | -- | Omsorgsdage | SR-AC-OK24-014 (quota) + SR-AC-OK24-033 (sub-fields) |
| CHILD_SICK (all five agreements) | **Per illness:** 2 days under OK24; 3 days under OK26, plus the call-home day (AC and its two variants provisional, pending the AC circular) | January (1) (stored; no yearly cap since S148) | Yes (day 2 follows day 1, day 3 day 2; a day with no planned hours is skipped) | No | 0 | -- | Barns sygedag. Corrected in S148 (QUAL-236, TASK-14811); before, AC had 1 day, HK 2 and PROSA 3, counted against the calendar year | SR-AC-OK24-016 + SR-AC-OK24-034 / SR-HK-OK24-028 / SR-PROSA-OK24-005 (these SR rows still record the pre-S148 values) |
| SENIOR_DAY | 2 days | January (1) | No | No | 0 | 62 | Seniordage — RESOLVED S37 TASK-3703 (was 0 + 60, paired-bug; user-corrected to 2 + 62 uniform across all 5 agreements). | SR-AC-OK24-015 + SR-AC-OK24-035 + SR-HK-OK24-029 + SR-PROSA-OK24-006 |

VACATION and SPECIAL_HOLIDAY use the **MONTHLY_ACCRUAL** model (Ferieloven *samtidighedsferie* — earned-to-date, 2,08 / 0,42 days per whole month respectively, twelve whole months being exactly 25 / 5; a month employed in part gives 0,07 vacation days per calendar day (at most 2,08), or the month's share of 0,42; a month counts when it has ended, or on the last employed day (S159); activated S60, by the day since S156, **ADR-030**, superseding ADR-021 D6). Their **day-count is NOT pro-rated by part-time fraction** (flat 25/5 for every employee per Ferieloven §5 stk.1 — "uanset om du arbejder på fuld tid, nedsat tid, eller arbejder få dage om ugen"; state circular Medst. 021-24 §3 follows; **ADR-031**, superseding ADR-030 D8's piecewise-fraction premise). **Consumption (afholdelse) — corrected S66, ADR-032 (verified against primary sources, `vacation-consumption-mechanism-research.md`):** one day off consumes `hours ÷ that day's scheduled norm` feriedage — the state Ferievejledning's own mechanism (Example 3.5: 3 timers frihed = ½ dag on a 6h day, ⅓ on a 9h day) — so a whole scheduled workday off = exactly **1** dag for every employee at any fraction. **There is NO `5 ÷ N per day off` multiplier in the state-sector authority** (LBK 152/2024 §6 stk.2 is a *week-mirroring* rule: vacation is held 5 days/week mirroring the work pattern, arbejdsfrie dage "indgår i ferien med et forholdsmæssigt antal" — self-enforcing under the system's 5-weekday norm model; the 5÷N framing the earlier deferral anticipated was a private-sector practitioner shorthand, refuted by adversarial verification). §8.1/§8.4: NO special rules for <5-day/week employees for either ordinary or særlige feriedage. SPECIAL_HOLIDAY consumes by the same basis (and may be taken "samlet, enkeltvis og som brøkdele af dage"). **Taking unit, re-verified S147 (R2, CONFIRMED; `sick-day-credit-and-agreement-texts-research.md` R2):** Aftale om ferie § 13 stk. 2 (Medst. 021-24 / CIR1H 9298): *"Afvikling kan ske som enkeltdage eller som brøkdele af dage"* — særlige feriedage may be taken in part days. StatsTid serves the Skema row with `fullDayOnly = false` (S147 QUAL-235, TASK-14701). One nuance, no code: days the **employer** imposes after 1 January are whole days only (Ferievejledning, Dec 2019; RR-6). The monetary feriebetaling value (also part-time-scaled) is not computed by this system. CARE_DAY, CHILD_SICK, and SENIOR_DAY use the IMMEDIATE accrual model and consume by the same `hours ÷ day-norm` basis (no conversion). CHILD_SICK is the only per-episode entitlement and varies by agreement.

> **AC_RESEARCH + AC_TEACHING gap (RESOLVED S37 TASK-3701)**: previously NO entitlement rows seeded for the 2 AC variants. Per interim-expert decision 2026-05-21, AC variants now have 20 rows mirroring AC base values (5 entitlements × 2 OK × 2 variants). See SR-AC_RESEARCH-OK24-005 + SR-AC_TEACHING-OK24-005 (canonical candidate bug **#1** in `agreement-ruleset-audit.md`). Bug-with-no-past-impact per ROADMAP rule correction policy.

### Absence and the norm: which absences count as worked (S147, QUAL-231)

**The rule.** A day of paid absence counts with the hours the employee **should have worked** that day (the planned hours, the per-day norm). It never counts with the hours actually worked, so a whole paid absence day leaves flex unchanged. Unpaid leave lowers what the day owes instead.

**The sickness rule, by agreement:**
- **HK and PROSA.** A paid sick day and a child's sick day are credited with the day's planned hours. The source is Statens arbejdstidsaftale § 7 nr. 2 and its remark: days with a right to paid absence count with the hours that should have been worked (022-26, identical to 014-21; `sick-day-credit-and-agreement-texts-research.md` R1).
- **AC-agreement staff.** The same rule applies by analogy, as a **labelled default**, because no central text sets it: PAV 19.3.4 is silent, and local agreements decide (owner ruling D-8b = (a)).
- **Civil servants** (tjenestemænd) are not modelled.

**As built (S147, TASK-14708; `src/SharedKernel/StatsTid.SharedKernel/Models/AbsenceClassification.cs`).** One vocabulary in the stored spellings, and one classification for all of it:
- **Credit:** `SICK_DAY`, `CHILD_SICK_DAY`, `CHILD_SICK_DAY_2`, `CHILD_SICK_DAY_3`, `VACATION`, `SPECIAL_HOLIDAY_ALLOWANCE`, `CARE_DAY`, `SENIOR_DAY`, `PARENTAL_LEAVE`, `LEAVE_WITH_PAY`.
- **Reduction:** `LEAVE_WITHOUT_PAY`.
- **Neutral:** none today.

The Skema save refuses any code outside the vocabulary with 422. The change moved the weekly core's replay marker once, to `weekly-timeline-v2` (ADR-016 D10).

**S148 addition (TASK-14811, QUAL-236).** `CHILD_SICK_CALL_HOME`, the OK26 call-home day, joins the **Credit** class, so its hours count toward the norm like a sick day. That was S148's one change to the pay arithmetic, and it moved the marker once more, to `weekly-timeline-v3`.

**Residual (RR-3, MEDIUM; an S148 candidate beside D-8 and ADR-043 R-7).** For a partly worked sick day the sources read the credit as max(worked, planned), and local variation is allowed under 022-26 § 3. StatsTid credits the stored sick hours as entered. That can over-credit when worked plus sick hours exceed the day's norm (QUAL-237).

## Wage Type Mappings (SLS Codes)

Source: `wage_type_mappings` seed data in `init.sql`. The mappings are identical for OK24 and OK26 except one: since S148 the child's call-home day (`CHILD_SICK_CALL_HOME`) has a row under OK26 only, for every agreement (the Absence Types table below).

Per-agreement bundle SR row references: SR-AC-OK24-037 (AC bundle, 18 mappings) / SR-HK-OK24-030 (HK bundle, ~22 mappings) / SR-PROSA-OK24-008 (mirrors HK) / SR-AC_RESEARCH-OK24-006 + SR-AC_TEACHING-OK24-006 (variants — SLS code divergence resolved S37 TASK-3702 via mirror-AC-base per interim-expert decision; canonical candidate bug **#2** in `agreement-ruleset-audit.md`).

### Core Time Types (all agreements)

| Time Type | SLS Code | Description | AC | HK | PROSA |
|-----------|----------|-------------|----|----|-------|
| NORMAL_HOURS | SLS_0110 | Normal working hours | Y | Y | Y |
| NORM_DEVIATION | SLS_0150 | Norm deviation (merarbejde from norm surplus) | Y | -- | -- |

### Overtime / Merarbejde

| Time Type | SLS Code | Description | AC | HK | PROSA |
|-----------|----------|-------------|----|----|-------|
| OVERTIME_50 | SLS_0210 | Overtime at 50% supplement | -- | Y | Y |
| OVERTIME_100 | SLS_0220 | Overtime at 100% supplement | -- | Y | Y |
| MERARBEJDE | SLS_0310 | Extra work (merarbejde) | Y | -- | -- |

### Supplements (HK/PROSA only)

| Time Type | SLS Code | Description | AC | HK | PROSA |
|-----------|----------|-------------|----|----|-------|
| EVENING_SUPPLEMENT | SLS_0410 | Evening supplement 17-23 | -- | Y | Y |
| NIGHT_SUPPLEMENT | SLS_0420 | Night supplement 23-06 | -- | Y | Y |
| WEEKEND_SUPPLEMENT | SLS_0430 | Weekend supplement | -- | Y | Y |
| HOLIDAY_SUPPLEMENT | SLS_0440 | Public holiday supplement | -- | Y | Y |

### Absence Types (all agreements)

| Time Type | SLS Code | Description | AC | HK | PROSA |
|-----------|----------|-------------|----|----|-------|
| VACATION | SLS_0510 | Vacation | Y | Y | Y |
| CARE_DAY | SLS_0520 | Care day | Y | Y | Y |
| CHILD_SICK_DAY | SLS_0530 | Child's 1st sick day | Y | Y | Y |
| CHILD_SICK_DAY_2 | SLS_0531 | Child's 2nd sick day | Y | Y | Y |
| CHILD_SICK_DAY_3 | SLS_0532 | Child's 3rd sick day | Y | Y | Y |
| PARENTAL_LEAVE | SLS_0540 | Parental leave | Y | Y | Y |
| SICK_DAY | SLS_0540 | Sick day | Y | Y | Y |
| SENIOR_DAY | SLS_0550 | Senior day | Y | Y | Y |
| LEAVE_WITHOUT_PAY | SLS_0560 | Leave without pay | Y | Y | Y |
| LEAVE_WITH_PAY | SLS_0565 | Leave with pay | Y | Y | Y |
| SPECIAL_HOLIDAY_ALLOWANCE | SLS_0570 | Special holiday allowance | Y | Y | Y |
| CHILD_SICK_CALL_HOME | SLS_0530 | Child's sick day, call-home hours: **OK26 only**; the code is provisional (S148, QUAL-249) | Y | Y | Y |

> **Shared-code note (verified 2026-08-13):** `PARENTAL_LEAVE` and `SICK_DAY` both map to `SLS_0540`.
> This faithfully mirrors the seed data (`docker/postgres/init.sql` — the PARENTAL_LEAVE rows are
> S1-era, the SICK_DAY rows were added S9), and the `wage_type_mappings` natural key excludes
> `wage_type`, so the duplication is structurally legal. What is NOT verified is whether the sharing
> is correct against the real SLS wage catalogue: the two mappings entered in different sprints, no
> source-register row records them jointly, and no test asserts either code. Treat as an open
> source-verification item for the Phase B expert pass (see `agreement-source-register.md`, which
> registered the analogous `MERARBEJDE`/`OVERTIME_50 → SLS_0210` collision but not this one). Since S152 it is item 22 on
> ADR-043's list of provisional items; the AC research and teaching rows added in S152 follow AC here.
>
> **S148 addition (2026-11-25; R-16, provisional):** `CHILD_SICK_CALL_HOME` and `CHILD_SICK_DAY` both map to
> `SLS_0530` under OK26. The call-home day (the rest of the working day on which a child falls ill after the parent
> has arrived at work; OK26 only) is credited toward the norm like a sick day since S148 (TASK-14811, QUAL-236), and
> payroll left out a line with no mapping (since S152 it refuses the month), so each agreement needed a row. StatsTid exported it under the child's first
> sick day's code as a stated, provisional choice: the hours are right, only the payroll code may be wrong. The
> Phase B payroll experts name the real wage type, and the five rows are then replaced (QUAL-249; the seed rows
> carry `shortcut(QUAL-249)` in `docker/postgres/init.sql`).

### Flex & Duty

| Time Type | SLS Code | Description | AC | HK | PROSA |
|-----------|----------|-------------|----|----|-------|
| FLEX_PAYOUT | SLS_0610 | Flex above the institution's plus cap, paid 1:1 only under `PAY_1_1` (S150 TASK-15031; no automatic payout) | Y | Y | Y |
| ON_CALL_DUTY | SLS_0710 | On-call duty compensation | Y* | Y | Y |
| CALL_IN_WORK | SLS_0810 | Call-in work compensation | Y* | Y | Y |
| TRAVEL_WORK | SLS_0820 | Working travel time | Y | Y | Y |
| TRAVEL_NON_WORK | SLS_0830 | Non-working travel time | Y | Y | Y |

*AC has wage type mappings for completeness but the rules are disabled (OnCallDutyEnabled=false, CallInWorkEnabled=false).

### Academic Agreement Mappings (AC_RESEARCH / AC_TEACHING)

**Resolved post-S37 TASK-3702 (canonical candidate bug #2)**: previously 6 of 11 mappings DIVERGED from AC base. Per interim-expert decision 2026-05-21 (Reading A: S11 seed authoring bug), now mirror AC base. The reference table below reflects the previous (pre-S37) state and is preserved as historical context for the bug correction — the actual current seed values are AC-base-identical post-S37 TASK-3702 commit `ce1bf68`.

**Current seed values (post-S37 TASK-3702, mirroring AC base)**:

| Time Type | SLS Code | Description |
|-----------|----------|-------------|
| NORMAL_HOURS | SLS_0110 | Normal hours |
| NORM_DEVIATION | SLS_0150 | Norm deviation |
| MERARBEJDE | SLS_0310 | Merarbejde (corrected from SLS_0210 in S37; resolves the HK/PROSA OVERTIME_50 collision) |
| VACATION | SLS_0510 | Vacation |
| SICK_DAY | SLS_0540 | Sick day |
| CARE_DAY | SLS_0520 | Care day (corrected from SLS_0550 in S37) |
| CHILD_SICK_DAY | SLS_0530 | Child's 1st sick day (renamed from `CHILD_SICK_1` + chain restored in S37) |
| CHILD_SICK_DAY_2 | SLS_0531 | Child's 2nd sick day (added in S37) |
| CHILD_SICK_DAY_3 | SLS_0532 | Child's 3rd sick day (added in S37) |
| SENIOR_DAY | SLS_0550 | Senior day (corrected from SLS_0570 in S37) |
| LEAVE_WITH_PAY | SLS_0565 | Leave with pay (corrected from SLS_0580 in S37) |
| LEAVE_WITHOUT_PAY | SLS_0560 | Leave without pay (corrected from SLS_0590 in S37) |
| TRAVEL_WORK | SLS_0820 | Travel time (working) |
| TRAVEL_NON_WORK | SLS_0830 | Travel time (non-working) |
| PARENTAL_LEAVE | SLS_0540 | Parental leave (added in S152) |
| SPECIAL_HOLIDAY_ALLOWANCE | SLS_0570 | Special holiday allowance (added in S152) |
| FLEX_PAYOUT | SLS_0610 | Flex above the plus cap, paid 1:1 only under `PAY_1_1` (added in S152) |
| ON_CALL_DUTY | SLS_0710 | On-call duty (added in S152; the rule is switched off) |
| CALL_IN_WORK | SLS_0810 | Call-in work (added in S152; the rule is switched off) |

Since S152 payroll refuses a month with a pay line that has no code (QUAL-304), so every time type a variant can produce needs a row here.

All AC variant mappings now equal AC base. The `CHILD_SICK_DAY` rename also fixes a pre-existing pre-launch production-broken state where rule engine emitted `CHILD_SICK_DAY` per `AbsenceRule.cs:112-114` but AC variants seed only had `CHILD_SICK_1` (phantom row never consulted). *(S147 note: that `AbsenceRule.cs` switch was deleted by TASK-14708; the stored codes and their norm effect now live in `AbsenceClassification.cs`, see "Absence and the norm" above.)* See SR-AC_RESEARCH-OK24-006 + SR-AC_TEACHING-OK24-006 bug_correction_history.

### Vacation Settlement Wage Types (period-end disposition — ADR-033)

The vacation-**settlement** layer (period-end transfer / payout / forfeiture / termination — ADR-033, design S67, implementation S68+ slices) emits **day/hour-count** lines via a *new period-close emitter* (NOT the rule-engine path, NOT the `FLEX_PAYOUT` seam). StatsTid emits quantities only; **SLS owns all kroner** (`Amount = Hours × multiplier` is the only in-app amount). New settlement rows inherit the ADR-020 versioned natural key `(time_type, ok_version, agreement_code, position)` + `effective_from/effective_to`. Source: `docs/references/vacation-settlement-law-research.md` (9/9 adversarially verified; Ferielov LBK 152/2024, Cirkulære 021-24) + Statens Administration SLS brugervejledninger.

**Verified today** — the særlige-feriedage godtgørelse is the *only* SLS day-count input the S67 research confirmed (ADR-033 D1 — the finding does **not** generalize to the other mechanisms):

| Mechanism | SLS løndel | Input | Notes |
|-----------|-----------|-------|-------|
| Særlige feriedage — cash godtgørelse (2½%) | 5017 / 5027 / 5037 | antal dage (felt 3 to-pay / felt 4 accrued) | SLS auto-applies *"2½ % af den feriegivende løn"* (Cirkulære 021-24 §15 stk.2 default-payout + §17 calc). The 2½% rate lives in SLS, not StatsTid. **Changes for days earned from 2026 on: other periods, and from 2027 no pay (QUAL-380).** |
| Ferielønregulering | 5062 | hours | Hour-count input. |
| (Kroner manual correction) | 5007 | kroner | Manual-correction only — **StatsTid never emits this** (no in-app kroner). |

**Pending per-slice Step-0 verification** (ADR-033 D1 — each mechanism's SLS contract is verified at its implementation slice, not assumed):

| Mechanism | § | Line type | SLS contract |
|-----------|---|-----------|--------------|
| Transfer by written agreement | Ferieloven §21 | **none** (balance-only carryover) | n/a — no payroll line |
| Automatic post-period payout (>4-wk) | §24 | day-count payout | **unverified — slice-1 Step-0** |
| Termination payout (earned-untaken) | §26 | day-count payout | **unverified — slice-3 Step-0** |
| Termination *modregning* (over-taken/forskud, capped at final pay) | §7 stk.1 | **deduction** | **unverified — slice-3 Step-0**; a bare day-count cannot prove the monetary cap, which likely lives SLS-side (highest-risk contract) |
| First-4-week forfeiture to Arbejdsmarkedets Feriefond | §34 | (no employee line — lapse) | fail-closed to manual review pre-modeling (ADR-033 D10) |

(§17's 2½% ≠ §10's 2,02% general særlig feriegodtgørelse — distinct mechanisms; do not conflate.)

## Position Overrides

Source: `PositionOverrideConfigs.cs` and `position_override_configs` seed data.

Positions are AC-only. Override fields are nullable; null means "use base config value".

> **S150 note (2026-12-18): none of these overrides exists any more.** AC's four (`DEPARTMENT_HEAD` and `RESEARCHER`, OK24 and OK26) set only the 4-week norm period, so they retired with it (TASK-15072; the `MaxFlexBalance` 200 had already left in wave 2c). An override now carries one field, `WeeklyNormHours`, and none is compiled or seeded. The table below is history.

| Position Code | Display Label | Agreement | Override: MaxFlexBalance | Override: NormPeriodWeeks | Override: FlexCarryoverMax | Override: WeeklyNormHours | SR rows |
|--------------|---------------|-----------|--------------------------|---------------------------|----------------------------|---------------------------|---------|
| DEPARTMENT_HEAD | Kontorchef | AC | 200.0 | 4 | -- | -- | SR-AC-OK24-038 |
| RESEARCHER | Forsker | AC | -- | 4 | -- | -- | SR-AC-OK24-039 |
| SPECIALIST | Specialkonsulent | AC | -- (no override) | -- (no override) | -- | -- | covered as gap in `role-dimension-audit.md` (no override row exists) |
| TEACHING_STAFF | Undervisningspersonale | AC | -- (no override) | -- (no override) | -- | -- | covered as gap in `role-dimension-audit.md` (no override row exists) |

SPECIALIST and TEACHING_STAFF exist in the positions registry but have no config overrides defined in PositionOverrideConfigs.

> **Within-OK role distinction gap**: the 4 quantitative override fields cannot express "no merarbejde entitlement" — the AC chefkonsulent / kontorchef / potentially specialkonsulent compensation-entitlement loss per AC overenskomst is unmodeled. See [`role-dimension-audit.md`](role-dimension-audit.md) for the production-incorrectness call-out + 6-field schema gap analysis. Resolution: S38 ADR-024 D1 (placement) + D2 (tri-state `MerarbejdeCompensationRight`).

HK / PROSA / AC_RESEARCH / AC_TEACHING have no position overrides at all — see explicit-absence rows SR-HK-OK24-031 / SR-PROSA-OK24-009 / SR-AC_RESEARCH-OK24-007 / SR-AC_TEACHING-OK24-007.

### Config Resolution Chain

When resolving a config for a specific employee:

1. **Central config** (the `agreement_configs` table) -- the published version in force on the day, per agreement/OK version
2. **Position override** (the override's dated versions) -- partial overrides per position, null fields fall through
3. **Local profile** (`local_agreement_profiles`, ADR-017) -- the organisation's dated row covering the day; NULL inherits

This chain is implemented in `ConfigResolutionService` (Infrastructure layer). Since S148 each layer is the one in force on the day asked for, and the lookup never substitutes a compiled value: a database error or a day with no published central version refuses (ADR-014). `CentralAgreementConfigs` and `PositionOverrideConfigs` in SharedKernel are compiled tables that `init.sql` mirrors; they are not this lookup's answer, and the three legacy paths that still use them are QUAL-262.
