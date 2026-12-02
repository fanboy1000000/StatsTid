*Saved verbatim by the Orchestrator on 2026-12-02, from the `test-qa` agent's final message.*

TASK-15020-REPORT

**First action:** the worktree HEAD was `5b557e1e`, behind local master. I fast-forwarded to `65016c97`. `git diff e94ebd9a HEAD -- tools tests src` printed nothing at that point, so the code equals wave 1's merge, as R-D35 says. I captured the literals on `65016c97`. My commit is `16e9a68c` on branch `worktree-agent-af7a3bb86d0024686`. I did not merge.

**The canonical form as built:** `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-af7a3bb86d0024686\tests\StatsTid.Tests.DemoSeed\DrawFingerprintTests.cs` (new, the only file touched). The two worlds are stated as literals, with a comment naming `PinnedWorlds.cs` as their source.
- **How it is built:**
  - Generate with `new DemoGenerator("smoke", seed, ref).Generate().Manifest`.
  - Set each activity's `WorkTime` and `Allocations` to null (key omitted) and each absence's `Date` to `""`. Absence type, hours and list order stay.
  - Serialise with `DemoManifestJsonContext.Default.DemoManifest`, normalise to LF through `GoldenLegacyPinTests.Normalize`, then take SHA-256 over the UTF-8 text.
- **What is left out:** the config stage lives on `DemoDataset`, not the manifest, so it is outside by construction. The docstring says so.
- **Literal storage:** one SHA-256 literal per world. No data files, so nothing under `Golden/`.
- **On a mismatch:** the failure names the world and both hashes, and the fact writes the canonical text to `<bin>/draw-fingerprint-capture/<world>.canonical.json`. The test never reads it back.
- **Docstring:** carries kind R, the red conditions and the "frozen from this merge, never re-captured" line.
- **Fact names:** `December2025World_DrawFingerprint_IsFrozen` and `June2026World_DrawFingerprint_IsFrozen`.

**The literals (captured on `65016c97`):**
- World 47 at 2026-01-15 (December 2025): `574ff4e4d07eb5596d668e68053a7d0ffd05597dcc67d901fa849501393b1259`
- World 45 at 2026-07-15 (June 2026): `a378f0d9609d01f1c2cc03bdf2b1f36741c4c77d36aa7920c411373c222f1df0`

After freezing, both facts pass on the unchanged generator.

**Non-vacuity:**
- **Sanity assertions** run before the hash:
  - Activity rows and absences are non-zero.
  - The parsed JSON's `activity` array length equals `Manifest.Activity.Count`.
  - No row has `workTime` or `allocations`.
  - Every absence has `date == ""` and an `absenceType`.
  - The absence count equals the input count.
- **`15020/L-1`**, run by the kind-N method in a detached worktree at `16e9a68c`. The change was in `PickNonBoundaryWeekday`, where the day draw became `_rng.Next(); var day = 2 + _rng.Next(daysInMonth - 2);` (one extra draw per attempt). Both facts went red with the intended assertion, not a compile error.
  - June2026: "draw fingerprint moved … Expected a378f0d9…, got b7cc68d9965a90cc6f0dc4cdf10b22b6b12cbf7d1b1709cf0b94dea6b51ec075; canonical text (13909 chars) written to …"
  - December2025: expected `574ff4e4…`, got `12069e985009507b70fbe5cb1a2f3eefe6fbc0fd4353547bc277e52e12f22200`.
  - The mutated worktree was reverted, removed and pruned.

**Measured:** canonical text is 15137 chars for world 47 and 15038 chars for world 45. Each fact runs in about 70 ms.

**Brief contradictions:**
- **Base sha:** the brief says local master was `2f24b7f4` or later. The worktree started at `5b557e1e`, older than that, so I fast-forwarded. The base is `65016c97`, and its code still equals `e94ebd9a`.

**Declared deviations:** none.

**Not built / not checked:**
- **M-17:** not run. It is TASK-15022-T's.
- **Platform stability:** I did not check that the hash is stable on Linux CI. The output is LF-normalised UTF-8 from the tool's own serializer, so I expect it to be.
- **CI-W1:** not green yet, so the merge waits (R-D35). If CI-W1's fix touches `tools/StatsTid.DemoSeed/**`, re-capture the literals first.

**Found, not fixed:** nothing.

**Shortcuts taken:** none.

**Gate results:**
- **Build:** 0 errors, 146 warnings, equal to wave 1's baseline.
- **Unit:** 2067 passed.
- **DemoSeed:** 182 passed, which is 180 plus my 2 facts.
- **Regression `Category!=Docker`:** 186 passed. `DemoPinSeedSelectionTests` and the pay-inputs lock census are included and green. I did not read the census count (21 exclusive, 3 shared) separately.
- **GOLDEN-CHECK and `src tools docker frontend` diff:** `git diff --stat 65016c97 HEAD` lists only `DrawFingerprintTests.cs` (96 insertions) and nothing under `src tools docker frontend`.
- **Docker-gated tests:** none added.
