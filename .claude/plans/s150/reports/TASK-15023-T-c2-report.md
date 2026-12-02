*Saved verbatim by the Orchestrator on 2026-12-03, from the `test-qa` agent's final message (Step 5a cycle 2).*

TASK-15023-T-REPORT (Step 5a cycle 2)

The cycle-2 fixes are committed as `d772d977` on `worktree-agent-a162959974ca4d881`, on top of `d4fc78ca`. Not merged, not pushed. The commit touches `tests/**` only; the mutation patches and `EXPECTED.md` sit under `.claude/plans/s150/mutations-w2a/`, outside the commit. All of the new Docker facts are CI-pending: none has run locally.

## In plain words
- **Table name:** the last mention of the dropped table is gone from the Regression tests.
- **Wrong red condition:** one fact's docstring named a red that would not happen, and it is corrected.
- **Agreement changes:** a mid-month HK to AC change is now pinned.
- **Recurring and withdrawn customs:** a recurring custom and a withdrawn custom are now pinned.
- **Mutations:** the patch set covers the new facts, and `EXPECTED.md` freezes L-1's full red list.

## Per item of R-5a-122
1. **Fable WARNING 1.** `SendCheckCalendarTests.cs:48` now reads "the dropped holiday table", with the `init.sql:403` citation kept.
   - Command: `git grep -n danish_public_holidays -- tests/StatsTid.Tests.Regression`
   - Output: nothing (exit 1, no match).
2. **Codex WARNING 1, the closure docstring.** It was false. The closure row has `paid_mode` null and `Kind` `CLOSURE_DAY`, so it fails two of the match's three tests, `Kind` and `PaidMode`.
   - Dropping one alone still refuses; only dropping both sends the month. The docstring now says so.
   - I checked every other "never covered" fact against the shared match:
     - FROM_TIME, HOURS: red by dropping `Part` (L-5), true.
     - ON_REQUEST: red by dropping `PaidMode` alone, true.
     - VOIDED: L-2, true.
     - Another organisation, MAO-only: red by reading other organisations' or ancestors' customs, true.
     - **Another agreement:** its docstring said "ignoring the agreement in the match". That is reworded to name the agreement test of `CustomaryDayPrecedence.Select`. The fact is not a mutation of mine, since `Select` is shared code.
3. **Codex WARNING 2, mid-month agreement change.** Two facts, in `SendCheckCalendarTests.cs`. The employee is HK until Sunday 14 June and AC from Monday 15 June (the HK record ends 15 June, end-exclusive; the AC record starts there; the live cache is AC). One organisation throughout. Dates were derived by hand: 12 June is a Friday and 15 June a Monday, both in June 2026.
   - `AgreementChange_EachDayUsesTheAgreementInForceOnIt_Sent` (kind F): an HK-scoped custom on 12 June and an AC-scoped custom on 15 June, both days empty, gives 200. Today no customs are read, so it is 422.
   - `AgreementChange_CustomsOnTheWrongSideOfTheChange_Refused` (kind R): an AC custom on 12 June and an HK custom on 15 June gives 422, missing `["2026-06-12","2026-06-15"]`, total 22, covered 20.
   - **L-6** (patch): the agreement given to `Select` is step 5c's month-start `agreementCode`. It turns both facts red. The negative's unique red is 15 June dropping out of `missingDays`.
4. **Fable WARNING 2, recurring and withdrawn customs.**
   - `June5_RecurringWholePaidGivenToAllCustom_Sent` (kind R): a recurring (month 6, day 5) whole paid `GIVEN_TO_ALL` custom, with 5 June empty, gives 200. **L-8** (`RecurringDay: null`) turns it red.
   - `December24_WithdrawnCustom_NotCovered` (kind R): a custom valid from 1 January to 24 December 2026, with 24 December empty, gives 422 naming the day. The end is exclusive, so a `valid_to` of 24 December means the custom no longer holds that day. **L-7** (`ValidTo: null`) turns it red.
   - To seed these I extended the class's own `SeedCustomAsync` with a recurring form and a `valid_to`. Existing calls are unchanged.
5. **Fable NOTE 3, `EXPECTED.md`.** Rewritten in the same colour-table form, with L-1 to L-8.
   - **Masked by L-1:** L-2, L-3, L-4, L-5, L-6, L-7 and L-8, each with its reason. L-4 is now listed; L-8 is masked because its fact is already red under L-1.
   - **L-1's full red list, seven facts by name:** `June5_EmptyWithWholePaidGivenToAllCustom_Sent`, `CustomCoveredDay_CountsInTotalAndCovered_AndIsNotMissing`, `December24_EmptyWithWholePaidGivenToAllCustom_Sent`, `Transfer_EachDayUsesTheOrganisationInForceOnIt_Sent`, `AgreementChange_EachDayUsesTheAgreementInForceOnIt_Sent`, `June5_RecurringWholePaidGivenToAllCustom_Sent`, `EmployeeApprove_ByIdAdapter_December24WithCustom_Sent`.
   - **Census, commands quoted in `EXPECTED.md`:**
     - Customs files: `git grep -l -E "customary_days|CustomaryDay" -- tests/StatsTid.Tests.Regression`.
     - Sending files: `git grep -l -E "approval/send|employee-approve|/send\b|PostSendAsync|ExecuteSend" -- tests`.
     - Crossed with `comm -12` on the sorted lists: the cross is exactly one file, `SendCheckCalendarTests.cs`.
     - The other 13 customs files hold no send of an approval month. A grep for `send`, `/send` and `employee-approve` over them finds only HTTP-send delegates in `TestFixtures.cs` and `PayInputsLockCensusTests.cs`.
     - **No fact outside the class is red under L-1.** The one further effect is the demo load, which `DemoWorldPayRun` runs. With step 4b gone, a demo June and December are refused and the load fails. That is a run-level red, not a named fact, and it is the Orchestrator's to read in CI.
   - L-2 through L-8 may share a run, since their red sets do not overlap. L-1 runs alone.

## Mutation patches
All eight are in `C:\Users\b200895\source\repos\StatsTid\.claude\plans\s150\mutations-w2a\`.
- L-6, L-7 and L-8 were each made in a detached worktree at `d4fc78ca`, applied and built (`StatsTid.Backend.Api`: 0 errors), then reverted.
- L-1 to L-5 are unchanged from cycle 1.
- The scratch worktree is removed and pruned.

## Gate
| Check | Result |
|---|---|
| Build, full `--no-incremental -m:2` | 0 errors, 146 warnings (baseline 146) |
| Unit | 2114 / 2114 |
| DemoSeed | 180 / 180 |
| Regression `Category!=Docker` | 186 / 186 |
| GOLDEN-CHECK against `7c5a8e4c` | prints nothing |
| `git diff --stat d4fc78ca HEAD -- src tools docker frontend` | prints nothing |

- `SendCheckCalendarTests` now has 24 Docker facts: 20 from cycle 1 plus the four above.
- The new facts' dates and schema assumptions (`user_agreement_codes`, `customary_days` columns) were read from `init.sql` and the code, not run.

## Brief contradictions
None.

## Not built / not checked
- The Docker facts are CI-pending.
- Not added, as not ruled:
  - a boundary mutation for the withdrawn custom's end-exclusive test, which is in shared `Select` code and not in the check's mapping;
  - a `valid_from` in the future.
- I did not touch the Orchestrator's merge items: the stale "transfer takes no `employee-` lock" sentence, shortcut 2's wording, and the docs.

## Found, not fixed
Nothing new.

## Shortcuts taken
None.
