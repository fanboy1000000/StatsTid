*Saved verbatim by the Orchestrator on 2026-12-02, from the `test-qa` agent's final message (Step 5a cycle 2).*

TASK-15020-REPORT (Step 5a cycle 2)

I made all four R-5a-110 changes in `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\agent-af7a3bb86d0024686\tests\StatsTid.Tests.DemoSeed\DrawFingerprintTests.cs`, the only file touched. Both worlds still pass on the unchanged generator, and both mutations turn both worlds red. I did not read the two review files; I worked from your message.

**Commits:** there are two, not the one you asked for. `16e9a68c` (cycle 1) is followed by `3623b177`, the R-5a-110 changes, then `76d558f2`. The third commit only adds a `#pragma warning disable CA5394` around the tail draw. My first version raised the warning count to 147, and the pragma brought it back to 146. It does not change the text or the literals.

**Base:** the literals were captured on `65016c97`. The tools code has not changed since.

**What changed in the file:**
- **Tail draw.** After `Generate()`, the test reads one further `Next()` from the generator's private `_rng` by reflection. It appends `"\n#rng-tail:<value>\n"` to the canonical JSON before hashing.
  - If the field is missing or not a `Random`, the fact fails with "the generator's _rng field was not found; the draw fingerprint needs it".
  - The sanity assertions still run on the JSON part alone.
- **Docstring made exact.**
  - **Caught:** an added or removed draw anywhere in `_rng`, through the kept fields or the tail value, and a change to any kept field.
  - **Not caught:** a reorder of draws, or a value-only change to a drawn value the manifest does not keep (names, employment category, birth and start dates, a leaver's end date). The docstring names `CommittedDemoSeedTests` and PIN-1 as holding those.
  - Kind R and the frozen-literal rule are kept. The failure message now says "added or removed", not "reordered".
- **Culture.** Both `CurrentCulture` and `CurrentUICulture` are set to invariant around generation and serialisation, and restored in a `finally`.

**New literals (captured on `65016c97`):**

| World | SHA-256 | Tail draw |
|---|---|---|
| 47 at 2026-01-15 (December 2025) | `f4047f2e6ad70c699660f4de5dccb474b801bfbbc382d05c986503132c2fe4ea` | 55997089 |
| 45 at 2026-07-15 (June 2026) | `d7b0ae859c269e18959b3762de9fc44d72ba0dd5c9db2a3c92041929abdeca54` | 446331938 |

**Mutations**, run in a detached worktree at tip `3623b177`; the mutated tree was reverted, removed and pruned each time.
- **`15020/L-1`:** one extra `_rng.Next()` in `PickNonBoundaryWeekday`, before the day draw. Both facts went red.
  - June2026: "draw fingerprint moved (a draw was added or removed, or a kept field changed). Expected d7b0ae85…, got 2f1ce042…"
  - December2025: expected `f4047f2e…`, got `ddf9de59…`.
- **`15020/L-2`:** `_rng.Next(); GenerateVikars(users, manifest);`, an extra draw between `GenerateActivity` and `GenerateVikars`. Both facts went red.
  - June2026: expected `d7b0ae85…`, got `70b287a5…`.
  - December2025: expected `f4047f2e…`, got `8bc03f44…`.
  - Whether the old pin would have let world 47 pass here, as Fable said, I did not re-run. The tail value is what makes L-2 red.

**Decision rule for CI-W2a (your item 4):** if these facts pass locally on the merged tip but fail in CI, that is a platform difference. It is investigated and never re-captured. A mismatch on the same platform after TASK-15022 means a draw moved, and the generator is fixed.

**Gate results (all at tip `76d558f2`):**
- **Build:** 0 errors, 146 warnings.
- **Unit:** 2067 passed.
- **DemoSeed:** 182 passed.
- **Regression `Category!=Docker`:** 186 passed.
- **GOLDEN-CHECK:** `git diff --stat 65016c97 HEAD` lists only `DrawFingerprintTests.cs` (128 insertions).
- **`src tools docker frontend` diff:** nothing.

**Not built / not checked:**
- The hash on Linux CI.
- M-17, which is TASK-15022-T's.

**Brief contradictions, deviations, found-not-fixed, shortcuts:** none.
