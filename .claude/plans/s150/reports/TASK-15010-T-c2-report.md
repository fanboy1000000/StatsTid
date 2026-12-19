*TASK-15010-T's Step 5a cycle-2 fix-up (`test-qa`, Opus 5.5, resumed): the agent's final message, saved verbatim by the Orchestrator 2026-12-02. Commit `f717007d` on `s150-15010-t`, on `882cc004`.*

---

TASK-15010-T-C2-REPORT

All five rulings are in. Cycle 2 is commit `f717007d` on `s150-15010-t`, on top of `882cc004`. Not pushed, not merged.

**Base.** `git merge --ff-only s150-15010-c2` fast-forwarded. `git log --oneline -3`: `f717007d`, `882cc004`, `4fba324a`.

**R-5a-63: real stored bytes.**
- The two pre-wave-1 facts now read two fixture files holding real pre-wave-1 serializations, copied unchanged. The hand-written literals are removed.
- **Fixtures**, under `tests/StatsTid.Tests.Unit/Segmentation/PreWaveOne/`:
  - `PreWaveOne-SegmentManifestCreated-event.json` is 4,532 bytes. It is the text after the tab on the `SegmentManifestCreated` line of G1.
  - `PreWaveOne-PlanInputs-payroll.json` is 3,420 bytes. It is the text after the tab on the `1.serialize` line of G4.
  - Total is 7,952 bytes.
- **Extraction.** I ran `git show 0d4d7bc5:<golden> | grep -aP '^<name>\t' | cut -f2- | tr -d '\r'`. The method is also recorded in a test comment.
- **Why the golden-capture tests cannot touch them.**
  - They sit outside `Serialization/Goldens`, and the capture facts read only `Serialization/Goldens/*.golden`.
  - A new line in `Goldens.props` copies them to the output folder.
- **What each fact now asserts.**
  - The event fact reads through `EventSerializer`. The projection fact reads through `PcsJsonOptions.Real`.
  - Both first assert the text holds none of the 12 wave-1 keys, and that it holds `configRuns`.
  - Both then assert opening flex, piece count and first piece date, config-run count, and first config's weekly norm equal what the stored text says.
  - Both assert every wave-1 member is null on every piece and every config run.
- The line endings in the fixtures may become CRLF on checkout. The reader trims, so this does not matter.

**R-5a-67.**
- **(a)** `FrozenConfigRoundTripTests.cs:21` no longer says "41 settings". It now says it walks every public setting by reflection.
- **(b)** Fixture values are now ones the `init.sql:923-942` CHECKs allow:
  - The two period members are `MONTH`.
  - The above-cap action is `FORFEIT`.
  - The leaving action is `FORFEIT_POSITIVE_RECORD_NEGATIVE`.
  - The credit basis is `OFFICE_HOURS`.
  - A comment cites the CHECKs. Both period members share the one allowed value, so a swap of those two cannot be caught.
- **(c)** The R4 fixture now has `OnFlexScheme = true` and `OnFlexSchemeDayAfter = false`, so a swap of the two is caught.
  - The round-trip and documented-form facts assert the `false`.
  - A comment says this is a shape fixture and does not claim the day after differs from the timeline's last row.
- **(d)** The empty-list fact's doc says an empty customs list is valid, but an empty timeline is not (R-5a-64). The `[]` timeline part proves only that the serializer keeps `[]`.

**Gate**
- **Build:** 0 errors, 146 warnings.
- **Unit:** 1991/1991 (fact count unchanged).
- **DemoSeed:** 180/180.
- **Regression `Category!=Docker`:** 186/186.
- **GOLDEN-CHECK against `0d4d7bc5`:** only `G1-events.golden` and `G4-planinputs.golden` differ, with the same stats as in cycle 1. The fixtures are additions and are not goldens.
- **`git diff --stat 882cc004 HEAD -- src`:** prints nothing.

No new mutation was run for this cycle. The cycle 1 mutations L-2 (`[JsonRequired]` on the timeline) and L-3 (customs ignored) still apply to these facts. I did not re-run them against the real-bytes fixtures.
