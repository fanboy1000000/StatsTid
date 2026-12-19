*TASK-15004-T's CI-W0 fix-up (`test-qa`, Opus 5.5): the agent's final message, saved verbatim by the Orchestrator 2026-12-02. Worktree `.claude/worktrees/agent-af729b596fb1e1578`, branch `worktree-agent-af729b596fb1e1578`, commit `e41fc9dd` on `0d4d7bc5`.*

---

TASK-15004-T-CIW0-FIXUP-REPORT

The failing test expected the second recount event to list only the booking the second pass moved. The product lists every booking in the year's group at its absolute value, including the one the first pass already moved at its unchanged value. That is by design, so I fixed the test and left the product alone. The test now checks that the second event lists both bookings at 0.5139 and that its use-delta is only the one real move (0.0139). It also checks that each booking's stored value is 0.5139 and that the total used is 1.0278, so each booking moved exactly once. The Docker fact itself is CI-pending; I could not run it here.

**First action.** HEAD was `5b557e1e`, behind `0d4d7bc5`. I fast-forwarded to local master and confirmed `src/` and `tests/` equal `64578f4d`.

**The trace's cause holds.** I checked each point against the code.
- `QuotaUseDeriver.cs:518-535`: `ApplyOpenYearAsync` builds `replacements` from `group.Rows` (every row of the group, remark at 521-522) and takes `usedDelta` from `group.UsedDelta`.
- `QuotaUseDeriver.cs:403-405`: the group is skipped only when it has no changed replacements.
- `AdminEndpoints.cs:2334-2336`: `InHand` substitutes the code only inside the agreement reach and the organisation from the transfer date on.
- `AdminEndpoints.cs:2584` and `:2694`: pass 1 is bounded by the reach, pass 2 is open-ended.
- Not re-verified by reading: `AdminEndpoints.cs:2554` and `:2584-2591` as pass 1's selection of A only, and the `:2331-2336` `InAgreementReach(8 July)` false claim, which I took from the brief. `QuotaUseDeriver.cs:466-468` (one group per type and year) I did not open.

**Diff.** Only `tests/StatsTid.Tests.Regression/Skema/QuotaUseWriterCensusTests.cs`, +22/−8, commit `e41fc9dd`, not pushed.
- Lines 121-133: doc comment rewritten with the fixture's story, the cite to `QuotaUseDeriver.cs:521-522`, and the new red conditions.
- Line 136: the fact is renamed to `UserEdit_OrganisationAndAgreementCode_ScheduledChange_SecondPassMovesOnlyWhatTheFirstDidNotMove`.
- Lines 160-175: the `rowsAfter` read, `Replacements` now sorts by id, and the assertion block changes.
- I added no helper; it reuses `AbsencesAsync`, `UsedAsync` and `RevaluedAsync`.

**Assertions and hand-derived values.**

| Assertion | Expected | Derivation |
|---|---|---|
| event count | 2 | code pass, then transfer pass |
| event 0 trigger | `AGREEMENT_CODE_CHANGE` | |
| event 0 replacements | `[(idA, 0.5139)]` | HK at STY02 is 36 h, 7.20 h day, 3.7/7.20 |
| event 0 `usedDelta` | 0.0139 | 0.5139 − 0.5000 |
| event 1 trigger | `ORGANISATION_TRANSFER` | |
| event 1 replacements (sorted) | `[(idA, 0.5139), (idB, 0.5139)]` | A unchanged, B is PROSA at STY02, 36 h |
| event 1 `usedDelta` | 0.0139 | B's move only; A adds 0, which proves A was not moved twice (comment in the code says so) |
| stored A, stored B | 0.5139 each | |
| `used` | 1.0278 | 0.5 + 0.5 + 0.0139 + 0.0139 |

**L-4 derivation** (patch `task-local-15004-T_L-4.at-0bfbd021.patch`, which touches the `OrgId` line in `InHand` at `AdminEndpoints.cs:2337`).
- Pass 1: A is HK at STY01, which has no local profile, so HK's central 35 h applies. That gives 3.7/7.00 = 0.5286 and a `usedDelta` of 0.0286.
- Pass 2: A (HK, 0.5286) is unchanged. B (PROSA at STY01, central 37 h) is 0.5000, also unchanged. No group has a changed row, so no second event is written.
- The first assertion to fail is `Assert.Equal(2, events.Count)`, with 1 event.
- This is by hand. I did not apply the patch or run it.

**Old name.** Three hits, plus the file itself:
- `tests/StatsTid.Tests.Regression/Skema/QuotaUseWriterCensusTests.cs:128`, now renamed.
- `.claude/plans/s150/ci-m0/EXPECTED-runs.md:61`, a frozen red-list row.
- `.claude/plans/s150/reports/TASK-15004-T-fixup-report.md:27`.
- No other hit in `tests/` or `src/`. The two `.claude` hits are outside my scope and are the Orchestrator's to update, notably the frozen red list in `EXPECTED-runs.md`.

**Gate.**
- `dotnet build StatsTid.sln -m:2`: 0 errors, 146 warnings (at the cap).
- Regression `Category!=Docker`: 186 passed, 0 failed.
- `git diff --stat 0d4d7bc5 HEAD`: one file.

**Brief contradictions.** None. The line numbers are slightly off in places, such as the `:405` skip check (it is at about 403-405), but the substance matches the code.

**Not checked.**
- The Docker fact is CI-pending, not locally green.
- I did not apply or run the L-4 patch.
- That a stored row keeps its `EventId` after revaluation is an inference from the sibling fact, which uses the same pattern.
- The old comment's claim that L-4 lands "A on 0.5286 and B on 0.5000" matches my derivation for the end state, but the first failing assertion is the event count.
