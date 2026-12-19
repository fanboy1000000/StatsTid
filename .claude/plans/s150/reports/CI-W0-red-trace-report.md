*The `trace` agent's final message (read-only diagnosis of CI-W0's one red, run 46777311955), saved verbatim by the Orchestrator 2026-12-02. The Orchestrator checked its two key claims before acting: `:160` is the second event's assertion (`QuotaUseWriterCensusTests.cs:155-162`), and an open year's event carries every row of the group (`QuotaUseDeriver.cs:521-522`, `:535`; TASK-15003's report item 5).*

---

**Plain summary.** The product behaved as designed and the test premise is wrong. When a re-derivation moves any booking in a (type, year) group, the open-year code writes every row of that group into the event's `replacements` list, including rows that did not move. The transfer pass found booking B to move. Booking A was already at 0.5139 from the first pass, so it rode along in the list at no change. `usedDelta` is the sum of changes, so A adds 0, which is why it reads 0.0139. Nothing is counted twice.

**Brief contradictions (claim · what the code shows · file:line)**
- "Line 160 is the FIRST event's assertion, and `idA` = 7eb2e2f8."
  - Line 160 asserts `Replacements(events[1])` equals `[(idB, 0.5139)]` (`QuotaUseWriterCensusTests.cs:160`).
  - Line 157 is the first event's assertion, and it passed.
  - So the failing event is the second, the `ORGANISATION_TRANSFER` one.
  - Expected 7eb2e2f8 is therefore idB (8 July). The extra 6ccfa288 is idA (10 June).
- "events[1] replacements = exactly `[(idB, 0.5139)]`" passed. That is also wrong; line 160 is the one that failed.

**1. Which row 6ccfa288 is.** It is booking A, the 10 June row, current and not superseded. The `Skip(before)` and the `SupersededBy is null` filter at `:142` and `:149-150` are not the cause. A's replacement is already 0.5139 after pass 1, and pass 1 passed at `:157-158` with `usedDelta` 0.0139. A superseded predecessor would still be at 0.5 and would add to the delta, which contradicts the observed 0.0139. Its absence from the 10 June fix would also have broken `:157`.

**2. Cause chain**
- `AdminEndpoints.cs:2554` adds the code write's reach, `(1 June, NewEffectiveTo)`. The fixture's closed AC row ends 1 July, so the reach ends 1 July.
- Pass 1 is `AdminEndpoints.cs:2584-2591` with `[1 June, 1 July)`. `QuotaUseDeriver.cs:362-366` selects only the 10 June row. The group moves A from 0.5000 to 0.5139, and event 0 is correct.
- Pass 2 is `AdminEndpoints.cs:2694`, `transferDate` open-ended. `QuotaUseDeriver.cs:366` selects both A and B.
  - A derives 0.5139 (HK at STY02), the same as the recorded value.
  - B derives 0.5139 (PROSA at STY02 after 1 July, because `InAgreementReach(8 July)` is false at `AdminEndpoints.cs:2331-2336`).
- `GroupAsync` puts both rows in one (VACATION, year) group (`QuotaUseDeriver.cs:466-468`).
- `ChangedReplacements.Count` is 1, so the group is not skipped (`:405`).
- `ApplyOpenYearAsync` at `:535` builds `replacements` from `group.Rows`, all rows. `UsedDelta` at `:69` is Σ(new − recorded), so A contributes 0.
- That gives event 1 = `[A 0.5139, B 0.5139]` with `usedDelta` 0.0139. This matches the observed output exactly.

I did not check the repository's temporal write, because the cause is fully explained downstream. The fixture's `NewEffectiveTo` of 1 July is consistent with passing assertion `:157`, but this is inferred, not read.

**3. Verdict: test premise defect, product correct.**
- The code states the behaviour at `QuotaUseDeriver.cs:521-522`: "the replacement set (every row of the group)".
- TASK-15003's report says the same, as deliberate: `.claude/plans/s150/reports/TASK-15003-report.md:135`. "Open-year replacements ... keep every row of a changed group. Settled-year and Skema sets carry only the changed rows."
- The spec "no booking's use is counted twice" is `used`-based and holds: `used` ends 1.0278.
- Each `replacements` entry is an absolute `newFeriedage`, an idempotent set rather than a delta. `usedDelta` reconciles with the moved rows.
- The fact's doc comment at `:122-123` ("B's only") asserts a property the product does not promise for open years.
- A cleaner-reconciling alternative would be to emit only changed rows in open years. That would be a product design change to a deliberate shape, so it goes to the owner. It is not warranted for this fact.

**4. Fix: TASK-15004-T, `test-qa`, in the fact only.** I did not check the existing `AssertRederivedAsync` calls at `QuotaUseWriterTestBase.cs:319`.
- Change `:160` to assert what pass 2 must show: B is present at 0.5139, and A, if present, is at its already-moved value.
  - For example: `Assert.Equal(new[] { (idA, 0.5139m), (idB, 0.5139m) }, Replacements(events[1]).OrderBy(x => x.Id == idA ? 0 : 1).ToArray())`.
  - This pins "A not moved again" via `usedDelta` 0.0139 (`:161`) and `used` 1.0278 (`:162`).
- Update the doc comment at `:122-125` to say the second event lists A at its already-moved 0.5139 with no change, because open-year events carry the whole group.
- This is test-only and does not widen TASK-15004's merged scope.

**5. Blast radius**
- Every `RederiveIntervalAsync` caller shares the open-year shape: `AdminEndpoints.cs:2584, 2694, 3401`, `AgreementConfigEndpoints.cs:635`, `ConfigEndpoints.cs:437`, `EmployeeProfileEndpoints.cs:1121`, `PositionOverrideEndpoints.cs:886`. The profile route is already documented as keeping every row (TASK-15003 report:135).
- Other asserts on `replacements` use `.Single()` (`QuotaUseRederivationTests.cs:229`, `QuotaUseWriterTestBase.cs:319`, `Qual284ZeroUseTests.cs:93`). They pass only because those fixtures have a single booking per group, so they would break if a fixture ever added a second booking.
- `UserEdit_OrganisationAndAgreementCode_EachBookingMovesOnce...` (`:91-111`) uses `.Where(rowId).Single()` across events. It passes because pass 2 writes no event when nothing moves (`QuotaUseDeriver.cs:405`).
- I did not inspect `SettlementReversalQuotaUse.cs`.

**6. Confidence: high**, on code-reading plus the passed and failed assertion pattern. The cheapest discriminator is one extra assertion on the `Id` values in the failure message. The `Replacements(events[1])` list shows 6ccfa288 equals `idA`, so print `idA` and `idB` in the assert message.

Files:
- `C:\Users\b200895\source\repos\StatsTid\src\Backend\StatsTid.Backend.Api\Services\QuotaUseDeriver.cs`
- `C:\Users\b200895\source\repos\StatsTid\src\Backend\StatsTid.Backend.Api\Endpoints\AdminEndpoints.cs`
- `C:\Users\b200895\source\repos\StatsTid\tests\StatsTid.Tests.Regression\Skema\QuotaUseWriterCensusTests.cs`
