# S150 census B — the stored inputs stage 1 reads first (trace agent, 2026-11-30, verbatim)

# S150 stage-1 census: stored inputs and their plumbing

## Plain-language summary

- S148 built, validated, audited and gave editors to a set of inputs, but nothing in pay reads them yet. The 18 local-profile settings, the customary days and the two HR facts are only written and read back by their own editors (`LocalAgreementProfile.cs:30-32`; `CustomaryDayEndpoints` is the only consumer; `EmployeeHrFactsEndpoints.cs:35-38`).
- The one thing pay does read is the legacy four-column override (weekly norm, `max_flex_balance`, overtime ceiling, pre-approval). `AgreementRuleConfig` has no member for any of the 18 (`AgreementRuleConfig.cs:15-79`), and `ApplyProfileOverlay` copies only the four legacy columns (`ConfigResolutionService.cs:205-281`).
- The good news: configs are already resolved per piece and frozen by value as JSON. Adding members to `AgreementRuleConfig` freezes them and puts them under the pay-inputs recheck automatically (`PeriodCalculationService.cs:1811-1815`, `:1926-1945`).
- The bad news: HR facts and customary days have no frozen home. They are not in `PlanInputs`, they are not planner boundary sources, and neither writer takes the pay-inputs lock or lands a worklist row.
- Biggest risks:
  1. Two plus-cap fields coexist (legacy `max_flex_balance` and `flex_plus_cap_hours`) and both are in the editor.
  2. Customary days are keyed by org (and optionally agreement), not OK version. `FROM_TIME` needs office hours, which live per org × agreement × OK version.
  3. HR facts cannot be future-dated or back-corrected (QUAL-BF-009). A mid-month change would need a boundary or a per-day figure.
  4. The pinned worlds hold customs in their measured months, and generated hours ignore them.
  5. The central caps are still NOT NULL, so the ADR's "nulled" step is undone.

## 1. The local profile's 18 new settings

**Columns** (`init.sql:918-942`; model `LocalAgreementProfile.cs:33-51`). All are nullable with no default, and NULL means "not set".

| Group | Columns | Type and vocabulary |
|---|---|---|
| Flex periods | `flex_settlement_period`, `flex_cap_test_period` | TEXT, CHECK `'MONTH'` only |
| Flex caps | `flex_plus_cap_hours`, `flex_minus_cap_hours` | NUMERIC(6,2), CHECK ≥ 0 |
| Flex daily cap | `flex_daily_credit_cap_hours` | NUMERIC(5,2), CHECK ≥ 0 |
| Flex actions | `flex_above_cap_action` | TEXT, `'FORFEIT'` |
| Flex actions | `flex_leaving_action` | TEXT, `'FORFEIT_POSITIVE_RECORD_NEGATIVE'` (provisional) |
| Office hours | `office_hours_{mon..fri}_{start,end}` | TIME ×10, paired and start &lt; end per weekday (`:946-950`) |
| Credit basis | `paid_absence_credit_basis` | TEXT, `'PARAGRAPH_7_NR_2'` or `'OFFICE_HOURS'` |

That is 7 flex, 10 office-hours and 1 credit basis, which makes 18.

**Validation** (`ProfileAlignmentValidator.cs:83-113`). It covers sign, decimals, column limit, vocabulary (ordinal) and whole-minute windows. `OFFICE_HOURS` needs at least one weekday window (`:105-111`). The office-hours sum against the norm is only an editor warning (`:80-81`).

**Audit and editor.**
- `ComputeChangedFields` covers every settable column (`ConfigEndpoints.cs:661-690`), and the repository's no-op comparison matches it (`LocalAgreementProfileRepository.cs:442-462`).
- The editor is `ProfileEditor.tsx` (`CAP_MEMBERS` at `:136`).
- The write takes the exclusive pay-inputs lock first (`ConfigEndpoints.cs:305`).

**Where pay would read them.** The shape is confirmed:
- `AgreementRuleConfig` has no member for them.
- Resolution is central, then position override, then local profile, resolved as of each piece's first day (`PeriodCalculationService.cs:1319-1326`; `ConfigResolutionService.cs:114-138`).
- Pieces are cut at dated sources: OK transitions, config promotions, override dates, local-profile activations, and employment, profile, organisation and agreement-code dates (`PeriodCalculationService.cs:2336-2394`).
- Each piece's config is frozen as a `FrozenConfigRun` holding the whole `AgreementRuleConfig` (`PlanInputs.cs:195-202`).
- The recheck compares frozen with fresh JSON (`PeriodCalculationService.cs:1926-1945`).

**"A manifest without them reads as not set."** An omitted JSON member decodes to its initializer (`PlanInputs.cs:181-182`). So new members must be nullable or default-null: a record written before decodes to "not set". The completeness check already refuses a null `ConfigRuns` by name (`PlanInputs.cs:106-114`). The ADR also moves the marker to `monthly-norm-v1` (ADR-043:593).

## 2. Central and demo caps

- The central `max_flex_balance` is `DECIMAL NOT NULL` (`init.sql:1507`). `AgreementRuleConfig.MaxFlexBalance` is `required decimal` (`:20`). The nullable central fields ADR D6 promises are unbuilt (ADR-043:316-317).
- The resolver overlays only the legacy `profile.MaxFlexBalance` (`ConfigResolutionService.cs:217-223`, return at `:246`).
- The demo seed writes the 37 h cap into `flex_plus_cap_hours` and NULL into the four legacy columns (`SqlEmitter.cs:181-191`; `ConfigStageSeed.cs:25`, `:34-41`). The demo has profiles for AC, HK and PROSA × OK24/OK26 per org, with `effective_from` 0001-01-01. It has none for `AC_RESEARCH` or `AC_TEACHING` (`ConfigStageSeed.cs:27`).
- `init.sql` seeds no profile rows. The brief's "demo caps, 37 h" is demo-only.
- The editor shows both "Maks. flexsaldo" (legacy, `ProfileEditor.tsx:71`) and the new caps. S1-7 retires the legacy column, its resolver branch and its editor field.

## 3. Customary days

**Table** (`init.sql:984-1010`):
- Columns: `org_id`, optional `agreement_code`, a recurring month/day or a `single_date`, `kind` (`PAID_DAY_OFF` or `CLOSURE_DAY`), `part` (`WHOLE_DAY`, `FROM_TIME` or `HOURS`), `paid_mode` (`GIVEN_TO_ALL` or `ON_REQUEST`), `valid_from`, `valid_to` (end-exclusive) and `version`.
- Audit lives in `customary_days_audit` (`:1012`).
- It is keyed by org, not OK version.

**Editor and validation:**
- Routes are `LocalAdminOrAbove` with the LocalAdmin floor (`CustomaryDayEndpoints.cs:63`, `:86`, `:161`, `:238`).
- Validation is `ValidateCreate` (`:386-471`). Past and future dates are allowed.
- `FROM_TIME` is accepted with no office hours behind it (`:382-384`).
- Overlap is a form-exact 409 that leaves out `kind` (`:486`; ROADMAP:341).
- A wrong far-future date cannot be undone in the product (ROADMAP:341).
- The editor is `CustomaryDaysEditor.tsx`.

**Demo rows.** Each org gets 5 June and 24 December (paid, whole day, given to all) plus the Friday after Ascension as a closure day. All are valid from 1 January of the activity year (`ConfigStageSeed.cs:51-75`).
- PIN-1 worlds: seed 47 holds 24 Dec 2025 and seed 45 holds 5 Jun 2026 inside their measured months (SPRINT-148.md:4649).
- The committed full world's May 2026 holds the closure day, Friday 15 May 2026 (SPRINT-148.md:4650).
- Generated hours do not honour customs (`SqlEmitter.cs:202-203`; SPRINT-148.md:4650-4651). **Not found:** any generator code that reads customs.

**`FROM_TIME` fallback.** It is undefined. Office hours live per org × agreement × OK version on the profile, while a custom may have `agreement_code` NULL (all agreements). The stage-1 reader must define which agreement's window applies and what happens with no window (ROADMAP:342).

## 4. HR facts

**Table** (`init.sql:1032-1046`):
- `overtime_regime` is one of OVERTIME, EXEMPT, CONTRACTUAL, DISCRETIONARY or NONE, or NULL. `on_flex_scheme` is a nullable boolean.
- `effective_from` has no default. There is one live row per employee, and a history unique index.
- Audit is `employee_hr_facts_audit` (`:1048`).

**Dating rules** (`EmployeeHrFactsEndpoints.cs:136-141`, `:208-214`, `:225-238`):
- `effectiveFrom` must be today or earlier, and not before the live row's start.
- The same start updates in place (UPDATED). A later start supersedes (SUPERSEDED).
- Equal values write nothing.
- A back-dated save supersedes everything after it (ROADMAP:342 (3)).

**Validation and access:**
- The regime allowed per agreement is HK {OVERTIME, EXEMPT}, PROSA {OVERTIME, CONTRACTUAL}, AC family {CONTRACTUAL, DISCRETIONARY, NONE} (`EmployeeHrFactsResolver.cs:62-78`). A stored regime the day's agreement disallows reads as null.
- `HROrAbove` plus a LocalHR-floor employee scope check (`EmployeeHrFactsEndpoints.cs:63`, `:116`). A self-write is refused with 403 (`:124`). There is an organisation-drift guard (`:177`).
- The editor is `HrFactsSection.tsx`.

**Demo and seed rows:**
- `init.sql:2757-2779`: the 19 seeded users, all on flex, with the regime mapped from agreement and category. The 8 AC users start NULL.
- The demo gives every person (leavers and `demo_admin` included) a row from 0001-01-01 (`ConfigStageSeed.cs:80-127`). QUAL-BF-010 covers "everyone on flex".

**Reader.** `EmployeeHrFactsResolver.ResolveAsync(employeeId, day)` exists (`:25-36`) and is called only by the GET route.

## 5. Pay-inputs lock and worklist

**Exclusive-lock writers today:**
- User edit and admin (`AdminEndpoints.cs:1858`, `:2975`)
- Agreement-config publish (`AgreementConfigEndpoints.cs:517`)
- Local-profile write (`ConfigEndpoints.cs:305`)
- Employee-profile routes (`EmployeeProfileEndpoints.cs:464`, `:1534`)
- Employment dates (`EmploymentDateEndpoints.cs:214`, `:581`)
- Four position-override writes (`PositionOverrideEndpoints.cs:156`, `:349`, `:492`, `:640`)
- Settlement reversal (`SettlementReversalService.cs:176`)

Shared-lock takers are `/calculate-and-export` (`PayrollExportService.cs:300`) and `/recalculate` (`RetroactiveCorrectionService.cs:378`).

**Not joined:** the customary-days writers (no lock call in `CustomaryDayEndpoints.cs`) and the HR-facts writer (it states "no pay-inputs lock" at `EmployeeHrFactsEndpoints.cs:35-38`).

**Worklist triggers** (`HrBackdateWorklistRepository.cs:112-157`): PROFILE_CHANGE, AGREEMENT_CODE_CHANGE, EMPLOYMENT_CATEGORY_CHANGE, PRIOR_MONTH_REOPENED, ORGANISATION_TRANSFER, EMPLOYMENT_WINDOW_CHANGE and CONFIG_PUBLISHED. There is none for customs or HR facts.

**What S1-6 and S1-9 ask:**
- S1-6 is the flex-membership read: off the scheme means no balance, no settlement, no forfeiture (`S148-BUILD-INPUT.md:135`).
- S1-9 is paid customary days in both modes and closure days (`:138`).
- Both writers "join with their first reader and their hand-off" (`TASK-14821.md:129`; `TASK-14834.md:33`).
- Each needs a lock call, a worklist trigger kind, a frozen form and a recheck member.

## 6. Passed-on questions

- **QUAL-225** (opening flex balance). It is registered only, with no code (`quality-finding-register.md:482`). `LEDGER_START` opens at 0 (`FlexLedgerOpening.cs:37-38`). The register names HRP-028 and ADR D6 as designed; I found no HRP-028 code.
- **HRP-024** (`hr-follow-up-process-register.md:123`):
  - What enforces it today is `EnsurePriorMonthApprovedAsync` (`PeriodCalculationService.cs:4513-4544`), triggered only by `EmployedContextDays` of the opening week (`:4476-4489`).
  - The export route rechecks it under a row lock (`PayrollExportService.cs:669`).
  - A separate months-in-order rule survives the weekly machinery: a missing or stale previous month's ledger record is refused with `payroll-prior-month-not-recorded` or `payroll-prior-month-stale` (`FlexLedgerOpening.cs:39-46`, `:64-83`).
  - So "export or correct the previous month first" remains for flex regardless of the approval check.
- **AC variants** (`AC_RESEARCH`, `AC_TEACHING`):
  - Their norm is `ANNUAL_ACTIVITY` (`CentralAgreementConfigs.cs:201`, `:225`, `:249`, `:273`). The annual norm is `AnnualNormHours × fraction × days ÷ 365` (`NormCheckRule.cs:47-53`).
  - Their flex ignores the annual mode and uses the weekly per-day norm for every model (`WeeklyTimelineCore.cs:315-321`), with the central cap of 150 (`CentralAgreementConfigs.cs:190`).
  - They have no demo profiles, and all three AC regimes are allowed to them.

## 7. Closure days and the holiday calendar

- Closure days are `customary_days` rows with `kind = CLOSURE_DAY`. Pay reads none today, and the Skema shows them as a normal day (SPRINT-148.md:4650).
- The `danish_public_holidays` table (`init.sql:165-170`) holds rows for 2024, 2025 and 2026 only (`:364`, `:379`, `:394`) and includes Grundlovsdag (`:373`, `:386`, `:403`). **Not found:** any 2027 row.
- The table is read only by the send-month check (`ApprovalEndpoints.cs:2506-2514`). The C# list `DanishPublicHolidays.cs:49` also carries Grundlovsdag. D9's single-authority split is unbuilt.

## Brief contradictions

- ADR-043 and the S148 build input cite `ConfigResolutionService.cs:237-239` for the legacy-cap branch. The code has it at `:217-223`, and the config rebuild at `:239-282`.
- ADR D6 says the central cap fields "become nullable, seeded null". They are `NOT NULL` (`init.sql:1507`) and `required decimal` (`AgreementRuleConfig.cs:20`). The ADR defers this to stage 1 (ADR-043:317, :629).
- HRP-024's register row says it "retires in S148 stage 1", which is a stale sprint label.

## Open questions for the refinement

1. Are HR facts a planner boundary source (cut the month), a frozen per-day figure, or a frozen per-piece value? Mid-month changes are impossible today (QUAL-BF-009), but stage 1 adds future dating.
2. Where do customs live in the frozen form? There are no pieces for them, so it is a per-day list in `PlanInputs`. Does a custom edit trip the recheck?
3. How is `FROM_TIME` resolved when a custom has no agreement or no office-hours window?
4. The retiring `max_flex_balance` column: does it migrate to `flex_plus_cap_hours`, and do the central caps null out in this sprint?
5. Which precedence applies between "every 5 June" and a single date, and between an "all agreements" scope and "HK"?
6. Should the demo generator honour customs before the re-pin, which the generator and PIN-1 owners decide?
7. Does the stage-1 flex settlement treat AC annual variants as month-flex too (norm from `AnnualNormHours`)?
8. Does the HRP-024 approval check retire while the ledger's "not recorded / stale" refusal stays as is?
9. Is the opening balance (QUAL-225) built in S150?

## Size signal

- Production: about 10 to 14 files.
  - `AgreementRuleConfig` gains about 18 members, plus the resolver overlay, `FrozenConfigRun` handling and any `ToRuleConfig` mapping.
  - New frozen members in `PlanInputs`, the planner boundary or day-list, and the HR-facts and customs read services.
  - Lock and worklist wiring: 2 writers, 2 trigger kinds and a CHECK widening in `init.sql`.
  - The demo generator and a docs-and-schema regen.
- Tests: about 20 to 30 facts. They cover resolver overlay per member, frozen round-trip and old-manifest "not set", recheck on a profile edit, lock census extension, worklist triggers, PIN-1 re-pin (widened), demo parity and replay-refusal names.
- The rule-engine arithmetic (monthly core, forfeiture) is the other agent's scope and comes on top of this.
