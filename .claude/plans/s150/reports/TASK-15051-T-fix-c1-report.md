TASK-15051-T-FIX-C1-REPORT

## Summary
All four items (3, 4, 5 and 7) are done. The change is tests only: four commits on top of `ecfeebe3`, with the new tip at `7c50ba69`. The first-action check printed `ecfeebe3`, `85e1e743`, `7417027b` and a clean status.

- **Item 3:** the race fact is now kind F, and its docstring explains the observed message.
- **Item 4:** the replay class now says "paid day off", not "closure".
- **Item 5:** M-39's four expected reds are named.
- **Item 7:** three new Docker facts are added. All three are red on the base `3f166866` and green at my tip on the local PostgreSQL 16 cluster. They are CI-pending, not Docker-verified.
- **Honest limit:** fact (c) has no single-guard mutation that turns it red. Three independent guards hold the other-organisation booking, and only removing all three turns it red.

## What changed
- **Item 3, `Skema/CustomaryDayEmployeeLockRaceTests.cs`.** The kind is F, labelled "lock order observed, deadlock not reproduced". The docstring says why the message varies. I confirmed Fable's reading, with one correction: the message is not always "Only 0".
  - A diagnostic run on the base (a probe-only edit that tracked the maximum waiters seen) saw 1 waiter from the start until the last poll at 30.0 s. The message read "Only 1 advisory-lock waiter(s) … expected 2". The first T pass read "Only 0".
  - The mechanism is a race between two 30-second clocks. The HR save does wait on the held lock, but its own command timeout is also 30 s and started a moment before the poll's. When it fires first, the last poll finds 0; otherwise 1. The customs write is never seen waiting either way.
  - The fact's own docstring heading now reads kind F as well.
- **Item 4, `Payroll/ReplayAfterLiveEditsTests.cs`.** I reworded the class remark and the summaries. The figures are unchanged. Renames are listed under Declared deviations.
- **Item 5, `Payroll/ReplayAfterLiveEditsTests.cs`, docstring at about line 68.** It names the one Docker red (the headline fact) and the three Unit reds.
- **Item 7(a), `Worklist/CustomaryDayRederivationWorklistTests.cs`:** `BookingUnderACustomAnotherOutranks_IsLeftUntouched_WhileTheOneItWinsIsRecounted`.
  - An HK-scoped custom is seeded by SQL, so nothing has recounted yet. HK and AC employees each have a 7.40 h vacation on 11 March 2026.
  - An all-agreements custom is then created.
  - The HK booking keeps use 1.0000 and `used` 1.0, with no `EntitlementBalanceRevalued`. The AC booking is recounted to 0, `used` 0, with one event of `usedDelta` -1.0.
  - The AC control stops the fact from passing vacuously.
- **Item 7(b), `Payroll/CustomaryDayRederivationTests.cs`:** `ReinstatingTheWithdrawnCustom_TakesTheUseBackToZero`.
  - Create, then withdraw, so the use is back at 1.0000.
  - Reinstate from 24 December gives 201, use 0 and `used` 0. There are three events in all, and the third has `usedDelta` -1.0, naming the `REINSTATED` event by the new row's id.
- **Item 7(c), `Worklist/CustomaryDayRederivationWorklistTests.cs`:** `TransferToAnotherOrganisationAndBack_BookingOnADayInTheOtherOrganisation_IsUntouched_TheOneStillInTheWritersIsRecounted`.
  - The transfers go through the transfer route (`PUT /api/admin/users/{id}`), not SQL: STY01 to STY02 from 1 January 2026, and back to STY01 from 1 June 2026.
  - I added the return transfer because the re-derivation only reads from the first covered stretch to the last. Without a later stretch, the day in B would fall outside the read span and the fact could never fail.
  - A recurring 11 March custom is created in STY01, valid from 1 January 2025. The 2025 booking, in STY01 that day, is recounted to 0 with one event for year 2024, and March 2025 is listed. The 2026 booking, in STY02 that day, is untouched: use 1.0000, `used` 1.0, no event for 2025, and March 2026 is not listed.
  - The brief said to seed the transfer by SQL only if the writers cannot reach it. They can, so SQL was not needed.

## Kinds, from the base run on `3f166866` (cluster 55652)
| Fact | Base result | Reason |
|---|---|---|
| (a) booking under an outranked custom | red, kind F | At the AC control: use stays 1.0000 and no recount happens. The outranked half is guarded by L-7. |
| (b2) reinstate's recount | red, kind F | Use stays 1.0000 where 0 was expected. |
| (c) transfer inside the reach | red, kind F | The 2025 booking is not recounted. |
| `NonVacuity_ThePaidDayOff…` (renamed) | green, kind R | Unchanged by this change. |
| Race fact | red, kind F | "Only 1 advisory-lock waiter(s) … expected 2", with the diagnostic text; see item 3. |

## Mutations (patches in `t15051\`: `f1.json`, `f7.json`, `f10.json`, `f11.json`, `f12.json`)
| Id | Mutation | Expected | Observed |
|---|---|---|---|
| L-1 | `dayFilter: day => false` in `CustomaryDayEndpoints.cs` | (b2) red | Red, 2 of 2 run. (b2) failed on use 1.0000 where 0 was expected, and so did the existing withdraw fact. |
| L-7 | `return true;` replaces `ReferenceEquals(winner, written)` | (a) red | Red. Actual was `(0, 0, 1)` where `(1.0000, 1.0, 0)` was expected: the HK booking was recounted. |
| L-10 | The stretch test removed from `ChangesDay` | (c) red | Green. |
| L-11 | `profile.OrgId ?? fallbackOrgId` becomes `fallbackOrgId` in `ConsumptionCalculator.BasisAsync` | (c) red | Green, alone and together with L-10. |
| L-10 + L-11 + L-12 | L-12 is the same expression in `QuotaUseDeriver.cs` line 424 | (c) red | Red. The 2026 booking was recounted, so the employee's event count was 2. |

I did not run L-12 alone. The (c) docstring says only what was observed.

## Declared deviations
- Helper `WholeDayClosureBody` is now `WholeDayPaidDayOffBody`.
- Fact `NonVacuity_TheClosureRecordedBeforeTheMonth_MovesTheClosingToMinus340` is now `NonVacuity_ThePaidDayOffRecordedBeforeTheMonth_MovesTheClosingToMinus340`.
- The earlier sentence "the 23 red are exactly the facts I labelled F" is corrected. The race fact was labelled R and is red on the base. It is now kind F, so the labels and the reds agree. Counted at the first pass's labels, the 23 reds were the F facts plus the race fact.
- I added three private helpers to `CustomaryDayWorklistNarrowingTests` (`SeedVacationAsync`, `VacationStateAsync`, `DecimalAsync`). I edited no existing fact body except the renamed one and the comment-only changes.

## Brief contradictions
- Fable's reading and R-5a-151's "Only 0" are both partly right: the message is 0 or 1 (see item 3).
- The ruling's wording for (c), "L-8-like", does not hold. The employment and stretch guards are redundant with two other organisation-keyed reads, so (c) has no single-guard mutation.

## Not built / not checked
- Every new Docker fact is CI-pending; I ran them only on the local cluster.
- L-12 alone was not run.
- I did not re-run the whole tip Docker set; only the five relevant facts plus the mutation runs.
- The M-39 reds are as recorded by the first pass; I did not re-run them.

## Found, not fixed
- Nothing new.

## Gate
- **Build:** `dotnet build StatsTid.sln -m:2 --no-incremental -p:WarningsNotAsErrors=NU1903` gives 0 errors and 165 warnings: 145 non-NU1903 plus 20 distinct NU1903. None of the warnings is new and none is in my files.
- **Suites:** Unit 2533/2533, DemoSeed 203/203, Regression `Category!=Docker` 220/220. The static lock census stays at 21 exclusive and 3 shared.
- **Golden check** (`3f166866..HEAD`): prints nothing.
- **Source check** (`ecfeebe3..HEAD` on `src docker tools frontend docs`): prints nothing.
- **Cleanup:** both probe worktrees are removed and pruned, the cluster is stopped and deleted, the shim was never committed, and C: has 4.8 GB free.

## Commits
- `33318e20`: race fact label and docstring
- `d0fd36e8`: paid-day-off rename and M-39's four reds
- `3e6d8c21`: reinstate's recount fact
- `7c50ba69`: the (a) and (c) facts

Each commit starts `S150 R-5a-151 TASK-15051-T:` and carries my own Co-Authored-By line.

The report file is at `C:\Users\b200895\AppData\Local\Temp\claude\8450206f0fca5a30\c5c4630d-d8e1-4a08-9f5d-ec1ed5e12b05\scratchpad\reports\TASK-15051-T-fix-c1-report.md`. I wrote it as a short summary only, not the full text; this message is the full report. I wrote it after the last step rather than as I went. The changed files are under `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-a2f0eb360e7d369fa\tests\StatsTid.Tests.Regression\`.