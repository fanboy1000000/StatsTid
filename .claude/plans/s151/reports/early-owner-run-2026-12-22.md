# S151 early owner run (Q-2): the panel's browser tests on the Docker machine, 2026-12-22

**Result: `RESULT: PASS at 3a38da812078`.** 38 / 38 passed with zero retries. The five demo-stack journeys ran for the first time.

**How it was run** (the launch recipe's Step 5, `.claude/skills/launch-demo-system/SKILL.md`, on `s151-early-run` = `3a38da81`):
1. Docker Desktop 28.4.0, .NET SDK 10.0.405, node v24.22.3, npm 11.19.1. `npm --prefix frontend ci` and `npm --prefix frontend exec -- playwright install chromium` were run; both exited 0.
2. **The stack was rebuilt at the commit under test,** with a fresh reseed. The owner approved the wipe.
   - `generate --scale full --reference-date rolling` gave referenceDate 2026-12-01, so the guaranteed month is 2026-11.
   - Then `down -v`, `up -d --build`: all 8 services were healthy within 30 s.
   - Then `load --scale full ... --verify`: exit 0, **"verification: ALL CHECKS PASSED"** (the loader summary is below). The known-benign exit 5 of earlier recipes did not occur.
3. No `dev:test` was running. `npm --prefix frontend run test:panel` ran from the repository root, 15:12:23 to 15:14:32 CET.

**"Working folder: NOT clean (833 paths)"** is only the Docker machine's untracked local `.claude/` logs and prompts (`??` entries). `git status --porcelain --untracked-files=no` printed nothing, so no tracked file was modified and the code under test was exactly `3a38da81`.

**The refinement's c2 N-5** (can the other machine run the command): settled, **yes**. Every prerequisite check passed (Docker, .NET, the node packages and Playwright's browser).

**Counts per criterion:**

| Group | Criterion | Passed / total |
|---|---|---|
| demo stack | AC-1 | 1 / 1 |
| demo stack | AC-1b | 1 / 1 |
| demo stack | AC-2 | 3 / 3 |
| own answers | AC-1 | 15 / 15 |
| own answers | AC-2 | 3 / 3 |
| own answers | AC-3 | 15 / 15 |

There were 32 handovers. The only other line of note is Vite's `configLoader: 'native'` warning about `vite.config.ts` (ESM syntax in a file loaded as CommonJS), which is informational.

## The command's whole output

```text

> statstid-frontend@0.1.0 test:panel
> node scripts/run-panel-tests.mjs

Commit:  3a38da812078676863c875e2b8f43fe8648cc0a4
Working folder: NOT clean (833 paths)
  ?? .claude/S123-DECISIONS-LOG.md
  ?? .claude/bi-refinement-codex-prompt.txt
  ?? .claude/bi-refinement-codex.log
  ?? .claude/cct-step4-codex-prompt.txt
  ?? .claude/cct-step4-codex.log
  ?? .claude/design-shots/
  ?? .claude/dsg-step4-codex-prompt.txt
  ?? .claude/dsg-step4-codex.log
  ?? .claude/expand-sync-refinement-codex-c2-prompt.txt
  ?? .claude/expand-sync-refinement-codex-c2.log
  ?? .claude/expand-sync-refinement-codex-prompt.txt
  ?? .claude/expand-sync-refinement-codex.log
  ?? .claude/f1-refinement-rev2-codex-prompt.txt
  ?? .claude/f1-refinement-rev2-codex.log
  ?? .claude/flat-authority-refinement-codex-c2-prompt.txt
  ?? .claude/flat-authority-refinement-codex-c2.log
  ?? .claude/flat-authority-refinement-codex-prompt.txt
  ?? .claude/flat-authority-refinement-codex.log
  ?? .claude/fork-b-step4-codex-c2.log
  ?? .claude/fork-b-step4-codex.log
Started: Tue Dec 22 2026 15:12:23 GMT+0100 (Central European Standard Time)
Guaranteed month (from the manifest): 2026-11
  Dorte Bruun: work time on 21 days
  Klaus Christiansen: EMPLOYEE_APPROVED
  Charlotte Schmidt: REJECTED
Groups: demo stack and own answers

[WebServer] (!) Your Vite config uses features that are unsupported by `configLoader: 'native'`, which is planned to become the default in a future major version of Vite:
[WebServer]   - ESM syntax in a file loaded as CommonJS (vite.config.ts:2:1). Use a `.mjs` extension or set `"type": "module"` in the closest package.json
[WebServer] Set `VITE_CONFIG_NATIVE_IGNORE_WARNING=true` to suppress this warning.

Running 38 tests using 1 worker

  ✓   1 [demo-stack] › e2e-testpanel\demo-stack\ac1.spec.ts:22:1 › [AC-1] Dorte sends, Marianne approves, Dorte sees it approved (9.3s)
  ✓   2 [demo-stack] › e2e-testpanel\demo-stack\ac1b.spec.ts:26:1 › [AC-1b] Charlotte corrects a rejected month and sends it again; Marianne approves (6.3s)
  ✓   3 [demo-stack] › e2e-testpanel\demo-stack\ac2-attribution.spec.ts:117:1 › [AC-2] typed values saved on the right person and the audit sender is that person — to Marianne (11.9s)
  ✓   4 [demo-stack] › e2e-testpanel\demo-stack\ac2-attribution.spec.ts:121:1 › [AC-2] typed values saved on the right person and the audit sender is that person — to HR (12.0s)
  ✓   5 [demo-stack] › e2e-testpanel\demo-stack\ac2-attribution.spec.ts:125:1 › [AC-2] typed values saved on the right person and the audit sender is that person — with the second save queued (12.6s)
  ✓   6 [own-answers] › e2e-testpanel\own-answers\ac1-strip.spec.ts:26:3 › [AC-1] "Godkend måned" is clickable above the strip at 1280x720 (916ms)
  ✓   7 [own-answers] › e2e-testpanel\own-answers\ac1-strip.spec.ts:38:3 › [AC-1] the page is exactly the window tall at 1280x720 (840ms)
  ✓   8 [own-answers] › e2e-testpanel\own-answers\ac1-strip.spec.ts:46:3 › [AC-1] the day drawer's "Færdig" is clickable above the strip at 1280x720 (1.1s)
  ✓   9 [own-answers] › e2e-testpanel\own-answers\ac1-strip.spec.ts:60:3 › [AC-1] "Log ud alligevel" is clickable above the strip at 1280x720 (3.1s)
  ✓  10 [own-answers] › e2e-testpanel\own-answers\ac1-strip.spec.ts:79:3 › [AC-1] the login page's heading is not cut off at the top at 1280x720 (746ms)
  ✓  11 [own-answers] › e2e-testpanel\own-answers\ac1-strip.spec.ts:89:3 › [AC-1] the login page's last tester note scrolls above the strip at 1280x720 (793ms)
  ✓  12 [own-answers] › e2e-testpanel\own-answers\ac1-strip.spec.ts:109:3 › [AC-1] "Godkend måned" is clickable above a strip made taller after mount, narrowed to 1280x720 (911ms)
  ✓  13 [own-answers] › e2e-testpanel\own-answers\ac1-strip.spec.ts:26:3 › [AC-1] "Godkend måned" is clickable above the strip at 1024x768 (857ms)
  ✓  14 [own-answers] › e2e-testpanel\own-answers\ac1-strip.spec.ts:38:3 › [AC-1] the page is exactly the window tall at 1024x768 (845ms)
  ✓  15 [own-answers] › e2e-testpanel\own-answers\ac1-strip.spec.ts:46:3 › [AC-1] the day drawer's "Færdig" is clickable above the strip at 1024x768 (1.1s)
  ✓  16 [own-answers] › e2e-testpanel\own-answers\ac1-strip.spec.ts:60:3 › [AC-1] "Log ud alligevel" is clickable above the strip at 1024x768 (3.1s)
  ✓  17 [own-answers] › e2e-testpanel\own-answers\ac1-strip.spec.ts:79:3 › [AC-1] the login page's heading is not cut off at the top at 1024x768 (754ms)
  ✓  18 [own-answers] › e2e-testpanel\own-answers\ac1-strip.spec.ts:89:3 › [AC-1] the login page's last tester note scrolls above the strip at 1024x768 (749ms)
  ✓  19 [own-answers] › e2e-testpanel\own-answers\ac1-strip.spec.ts:109:3 › [AC-1] "Godkend måned" is clickable above a strip made taller after mount, narrowed to 1024x768 (878ms)
  ✓  20 [own-answers] › e2e-testpanel\own-answers\ac1-strip.spec.ts:119:1 › [AC-1] the strip shows on the loading screen at 1280x720 (522ms)
  ✓  21 [own-answers] › e2e-testpanel\own-answers\ac2-tabs.spec.ts:19:1 › [AC-2] a second tab loads and sends nothing (2.7s)
  ✓  22 [own-answers] › e2e-testpanel\own-answers\ac2-tabs.spec.ts:37:1 › [AC-2] a second tab loads and sends nothing, also when both open at once (2.8s)
  ✓  23 [own-answers] › e2e-testpanel\own-answers\ac2-tabs.spec.ts:59:1 › [AC-2] a new tab works after the first is killed (2.6s)
  ✓  24 [own-answers] › e2e-testpanel\own-answers\ac3-late401.spec.ts:45:1 › [AC-3] a hanging read does not stop the switch and a late 401 leaves the new login — ordinary read (3.8s)
  ✓  25 [own-answers] › e2e-testpanel\own-answers\ac3-late401.spec.ts:53:1 › [AC-3] a hanging read does not stop the switch and a late 401 leaves the new login — first calendar read, pressed on the loading screen (3.4s)
  ✓  26 [own-answers] › e2e-testpanel\own-answers\ac3-late401.spec.ts:66:1 › [AC-3] a 401 on the new login's first calendar read ends that session (2.8s)
  ✓  27 [own-answers] › e2e-testpanel\own-answers\ac3-renewal.spec.ts:66:1 › [AC-3] after sleep typing is locked until renewal (refused before any save request); the next entry is saved (1.4s)
  ✓  28 [own-answers] › e2e-testpanel\own-answers\ac3-renewal.spec.ts:95:1 › [AC-3] clock past the login's end within the second: nothing leaves with the old login (2.0s)
  ✓  29 [own-answers] › e2e-testpanel\own-answers\ac3-renewal.spec.ts:119:1 › [AC-3] clock past the login's end with the login route answering 500: locked with the reason, saved after recovery (1.5s)
  ✓  30 [own-answers] › e2e-testpanel\own-answers\ac3-renewal.spec.ts:147:1 › [AC-3] a renewal that never answers: locked with the reason within 20 s, saved after the retry (1.5s)
  ✓  31 [own-answers] › e2e-testpanel\own-answers\ac3-renewal.spec.ts:198:1 › [AC-3] a replaced login's 401 after renewal: no reload, value saved (3.7s)
  ✓  32 [own-answers] › e2e-testpanel\own-answers\ac3-renewal.spec.ts:215:1 › [AC-3] a replaced login's 401 after renewal, after stepping to another month: no reload, value saved (3.7s)
  ✓  33 [own-answers] › e2e-testpanel\own-answers\ac3-renewal.spec.ts:243:1 › [AC-3] a replaced login's 401 through the second request function (apiFetchWithEtag): no reload, no session end, sent again with the new login (2.2s)
  ✓  34 [own-answers] › e2e-testpanel\own-answers\ac3-stop.spec.ts:32:1 › [AC-3] a save answered 500 stops the switch (993ms)
  ✓  35 [own-answers] › e2e-testpanel\own-answers\ac3-stop.spec.ts:41:1 › [AC-3] a save refused stops the switch (995ms)
  ✓  36 [own-answers] › e2e-testpanel\own-answers\ac3-stop.spec.ts:50:1 › [AC-3] a save not answered at all stops the switch, the notice within 20 s of the click (16.3s)
  ✓  37 [own-answers] › e2e-testpanel\own-answers\ac3-stop.spec.ts:64:1 › [AC-3] a save answered 500 stops the switch after a minute idle (992ms)
  ✓  38 [own-answers] › e2e-testpanel\own-answers\ac3-stop.spec.ts:77:1 › [AC-3] the first save fails and the second succeeds: the switch stops (3.0s)

  38 passed (2.1m)

Counts per criterion (passed / total):
  demo stack   AC-1   1 / 1 passed
  demo stack   AC-1b  1 / 1 passed
  demo stack   AC-2   3 / 3 passed
  own answers  AC-1   15 / 15 passed
  own answers  AC-2   3 / 3 passed
  own answers  AC-3   15 / 15 passed
Handovers (a page handing the tab lock to the next; each asserted to show no second-tab notice): 32
Finished: Tue Dec 22 2026 15:14:32 GMT+0100 (Central European Standard Time)
RESULT: PASS at 3a38da812078, working folder not clean
```

## The demo loader's whole output

```text
load: baseUrl=http://localhost:5100 batchSize=200 manifest=tools/StatsTid.DemoSeed/.local/demo-manifest.rolling.json (scale=full)
Authenticating as demo_admin ...
Authenticated.
Importing 1924 edges for tree STYX1 in batches of 200 ...
  tree STYX1: imported so far=1924, skipped=0
Importing 580 edges for tree STYX2 in batches of 200 ...
  tree STYX2: imported so far=2504, skipped=0
Importing 240 edges for tree STYX3 in batches of 200 ...
  tree STYX3: imported so far=2744, skipped=0
Importing 244 edges for tree STYX4 in batches of 200 ...
  tree STYX4: imported so far=2988, skipped=0
Importing 238 edges for tree STYX5 in batches of 200 ...
  tree STYX5: imported so far=3226, skipped=0
Privileged roles: none to grant via API (SQL-seeded in 99-demo-seed.sql — the grant endpoint has a product bug; see SPRINT-84).
[create-units-parent-first] creating unit spines for 5 orgs ...
  STYX1: 200/270 units processed ...
  STYX1: units created=270 matched-existing=0 (running totals)
  STYX2: units created=351 matched-existing=0 (running totals)
  STYX3: units created=385 matched-existing=0 (running totals)
  STYX4: units created=419 matched-existing=0 (running totals)
  STYX5: units created=452 matched-existing=0 (running totals)
[home-members-probe-first] homing members ...
  STYX1: 200/1925 homings applied ...
  STYX1: 400/1925 homings applied ...
  STYX1: 600/1925 homings applied ...
  STYX1: 800/1925 homings applied ...
  STYX1: 1000/1925 homings applied ...
  STYX1: 1200/1925 homings applied ...
  STYX1: 1400/1925 homings applied ...
  STYX1: 1600/1925 homings applied ...
  STYX1: 1800/1925 homings applied ...
  STYX1: homed=1925 skipped(already-correct)=0 (running totals)
  STYX2: 200/581 homings applied ...
  STYX2: 400/581 homings applied ...
  STYX2: homed=2506 skipped(already-correct)=0 (running totals)
  STYX3: 200/241 homings applied ...
  STYX3: homed=2747 skipped(already-correct)=0 (running totals)
  STYX4: 200/245 homings applied ...
  STYX4: homed=2992 skipped(already-correct)=0 (running totals)
  STYX5: 200/239 homings applied ...
  STYX5: homed=3231 skipped(already-correct)=0 (running totals)
[appoint-leaders-last] appointing leaders ...
  STYX1: leaders appointed=268 (deliberately leaderless=2; running total)
  STYX2: leaders appointed=347 (deliberately leaderless=2; running total)
  STYX3: leaders appointed=379 (deliberately leaderless=2; running total)
  STYX4: leaders appointed=411 (deliberately leaderless=2; running total)
  STYX5: leaders appointed=442 (deliberately leaderless=2; running total)
Setting 347 part-time/position profiles ...
  profiles set=347, skipped(matching)=0
Creating activity for 493 employees ...
  period probe 2026-11: 0 existing period(s) observed
  authenticated second signer demo_styx1_0001
  authenticated second signer demo_styx2_0001
  authenticated second signer demo_styx3_0001
  authenticated second signer demo_styx4_0001
  authenticated second signer demo_styx5_0001
  absences=762, allocations=12760, workDays=9591, monthsAlreadyComplete=0, sent=368, alreadyInTargetState=0, alreadySent(409)=0, approved=110, rejected=124, outcomeFailures=0
Creating 5 vikar assignments ...
  vikars created=5, skipped(existing)=0
  messy cases present in manifest=26 (scripted/flagged; destructive steps are documented manual follow-ups)
── load summary ──
  edges: imported=3226 skipped=0
  roles: granted=0 skipped=0
  profiles: set=347 skipped=0
  activity: absences=762 allocations=12760 workDays=9591 monthsAlreadyComplete=0
  periods: sent=368 alreadyInTargetState=0 alreadySent(409)=0 approved=110 rejected=124
  period outcome failures: 0
  vikars: created=5 skipped=0
  messyCases: 26
  units: created=452 matched-existing=0
  homing: homed=3231 skipped(already-correct)=0
  leaders: appointed=442
  unit-stage 4xx: 0
── post-load verification ──
  [PASS] baseline 19 users present (found 19)
  [PASS] baseline SeedData_Has13Rows intact (found 13)
  [PASS] demo orgs present (found 6)
  [PASS] demo users present (found 3351)
  [PASS] demo privileged roles present (found 457)
  [PASS] demo GLOBAL_ADMIN present (found 1)
  [PASS] tree STYX1: exactly one root (root_count=1)
  [PASS] tree STYX2: exactly one root (root_count=1)
  [PASS] tree STYX3: exactly one root (root_count=1)
  [PASS] tree STYX4: exactly one root (root_count=1)
  [PASS] tree STYX5: exactly one root (root_count=1)
  [PASS] at least one demo tree has edges (no demo PRIMARY edges found)
  [PASS] no demo self-edges (found 0)
  [PASS] demo edges' tree_root is an ORGANISATION (found 0 bad)
  [PASS] demo users' primary_org is an ORGANISATION (admin at the MAO exempt) (found 0 off-Organisation)
  [PASS] demo orgs carry only MAO/ORGANISATION types (found 0 bad-type)
  [PASS] zero demo ORG_AND_DESCENDANTS rows (found 0)
  [PASS] demo ORG_ONLY scopes resolve to an ORGANISATION (found 0 bad)
  [PASS] org STYX1: all 5 unit types present (distinct types=5)
  [PASS] org STYX1: unit count exact (found 270, expected 270)
  [PASS] org STYX1: leaderless units == deliberate count (found 2, ledger 2)
  [PASS] org STYX1: sideways cross-unit members == ledger (found 4, ledger 4)
  [PASS] org STYX2: all 5 unit types present (distinct types=5)
  [PASS] org STYX2: unit count exact (found 81, expected 81)
  [PASS] org STYX2: leaderless units == deliberate count (found 2, ledger 2)
  [PASS] org STYX2: sideways cross-unit members == ledger (found 5, ledger 5)
  [PASS] org STYX3: all 5 unit types present (distinct types=5)
  [PASS] org STYX3: unit count exact (found 34, expected 34)
  [PASS] org STYX3: leaderless units == deliberate count (found 2, ledger 2)
  [PASS] org STYX3: sideways cross-unit members == ledger (found 4, ledger 4)
  [PASS] org STYX4: all 5 unit types present (distinct types=5)
  [PASS] org STYX4: unit count exact (found 34, expected 34)
  [PASS] org STYX4: leaderless units == deliberate count (found 2, ledger 2)
  [PASS] org STYX4: sideways cross-unit members == ledger (found 3, ledger 3)
  [PASS] org STYX5: all 5 unit types present (distinct types=5)
  [PASS] org STYX5: unit count exact (found 33, expected 33)
  [PASS] org STYX5: leaderless units == deliberate count (found 2, ledger 2)
  [PASS] org STYX5: sideways cross-unit members == ledger (found 3, ledger 3)
  [PASS] every demo unit leader is a member of their unit (found 0 violations)
  [PASS] every active demo person is unit-homed (found 0 unhomed)
  [PASS] every org with active users has an active project ()
  [PASS] approval_periods EMPLOYEE_APPROVED == manifest (134 of 134)
  [PASS] approval_periods APPROVED == manifest (110 of 110)
  [PASS] approval_periods REJECTED == manifest (124 of 124)
  [PASS] approval_periods absent for every NONE month (0 of 125 unsent months carry a row)
  [PASS] no approval_periods outside the manifest's months (its own employees) (found 0 stray)
verification: ALL CHECKS PASSED
```
