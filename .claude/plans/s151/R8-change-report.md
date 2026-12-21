# R8 change report — the test-panel refinement, r7 → r8

Drafter: `planner` (Opus 5.5), 2026-12-21. Input: r7 (committed at `13beee09`), the cycle-1 adjudication
(`.claude/reviews/S151-refinement-adjudication-c1.md`), the two reviews it rules on (`S151-refinement-reviewer-c1.md`,
`S151-refinement-codex-c1.raw.md`), `docs/sprints/SPRINT-151.md` lines 1-20 (QUAL-303 postponed; "My other machine").
Output: `.claude/plans/test-panel/REFINEMENT-test-panel.md` (r8, 351 lines; r7 had 263).

Code read at `13beee09`. `git diff --stat a92944b2 13beee09 -- src frontend tools tests docker .github` is empty, so r7's
citations still hold and every new one was opened at `13beee09`, none copied unread from a review.

**In plain words.** r8 keeps Part 1's design (a switch is a real login from an empty page) and carries every ruling of the
adjudication. Four things change in substance. "Log ud" now does what "send month" already does, with no fixed wait. A value
typed just before the computer sleeps survives the panel's renewal, because a request with an ended login is held, not sent.
The tests are split three ways, so CI checks everything that needs no demo stack and only the rest runs by hand on the
owner's other machine. And a CI step checks that the panel never reaches a production build. One fact in the code differs
from what the ruling assumes: today's flush treats a refused save as settled (section 3, C-1).

## 1. Adjudicated findings

| # | Finding (lens) | Ruling | Where r8 absorbs it (r8 lines) | Note |
|---|---|---|---|---|
| 1 | B-1 the switch's tests have nowhere to run (Fable) | Accepted; answered by the owner | O-5 L31; "Where the tests run" L255-273 (three groups L259-266, one command L268-269, recording L271-273); AC-1 L276; Open decisions L336-337; Assumption 2 L247; R8 L310-312; group tags on every Part 1 AC L276-284 | O-5 copied from "B-1 text" word for word. AC-1: the ruling's "before each such close" would lose its referent once the old phrase is replaced, so r8 reads "before each close that touches the panel or login, recorded as above" (same meaning). The launch skill's command line is left to the plan (L268-269), per the adjudicator's item 5 |
| 2 | W-1 "Log ud" inherits tester rules (Fable) | Accepted; told | Point 8 L148-162; table rows L48-50 | Bullets from "Point 8 text" word for word; the told sentence replaced as ruled (L158-159), with what is given up (one identical rule). **See C-1:** "was refused" needs the flush to report refusals, which it does not today (L159-161, L50) |
| 3 | Q-3 the design shift (drafter) | Accepted, modified | Point 5 L113-119 | Product and panel code split as ruled; "The count, the typing lock and the wait are product code" deleted; "a switch first calls the same product flush … proceeds only if both agree" L118. Points 5.2 and 5.3 now start from the flush (L132, L135) |
| 4 | W-2 (Fable) / W2 (Codex) mechanism tests local-only; lock untested | Accepted | AC-3b L281; AC-2 CI part L279; AC-3 CI part L280; group 1 L259-262 | "AC-3b text" applied: the six vitest pins, the CI browser test with two value kinds, red first, audit-sender clause dropped (it stays in AC-2). Two parentheticals added to make the last two pins testable: "two saves under way at the click, the first fails, the second succeeds" and "refused and corrected before the click" (from W-1's and Codex W2's concrete cases). "A failed flush" spelled out as "a save during the wait that failed, was refused or did not answer", to match point 8 (C-1) |
| 5 | W-4 two retries, no red-first (Fable) | Red-first and vitest twin accepted; "retries off" **declined** | AC-3b L281 (red first; "keeps the configured retries (an owner ruling, R3/OQ-2)"); table L60; review record L326-327 | Not absorbed: retries off for the spec. Reason (the adjudicator's): CI's `retries: 2` is an owner ruling (`frontend/playwright.config.ts:20-22`), and the deterministic vitest twin carries the ordering proof |
| 6 | W-3 (Fable) / W3 (Codex) calendar 401 case can pass wrongly | Accepted | AC-3 L280; point 7 L145; table L57 | "AC-3 text" applied: the **first** calendar read with the switch pressed on the loading screen; the new login's first-read 401 still ends that session; both late-401 tests red once against a test-only in-app-login variant, recorded in the task report. Point 7 states the strip is outside the loading gate; the fact behind it: the header sits inside `RequireAuth` (`App.tsx:85-86`), which shows only the loading screen (`RequireAuth.tsx:87-89`) |
| 7 | B1 (Codex) / N-4 (Fable) renewal after sleep can lose an edit | Accepted, modified | Point 5.1 L120-131; AC-3 L280 (two new cases + CI vitest); R3 L300-303; table L55 | Guarantees (a)-(d) word for word from "Point 5.1 text"; the sentences from "After the computer has slept" through "So no save is sent with an expired login" removed. Mechanism left to the plan, the adjudicator's lean stated (hold and renew in place) with the reason the late-401 hazard does not return (L129-131). Supporting fact for the plan: the app's two request sites (`api.ts:71`, `:620`) read the stored login as they send (`:62`, `:597`), so a login renewed in place is used by the next request (L55). r7's AC-3 sentence "after the computer has slept … the next entry is saved" is kept, as the ruling says "AC-3 adds" |
| 8 | W-5 (Fable) / N4 (Codex) production-build check has no runner | Accepted | AC-5 L284; point 1 L83; table L43, L61; Assumption 5 L253 | "AC-5 text" applied: named step after `npm run build` (`ci.yml:317-319`), the absent and present strings, red once, the cast-file gate. r7's last sentence (CI browser tests without the panel; own port) kept. New fact: `.github/workflows/ci.yml` has no owner in `docs/AGENTS.md` (searched), so Assumption 5 asks the plan to name one |
| 9 | N-1 three behaviours without a criterion (Fable) | Accepted | (1) AC-3c L282; (2) AC-3b L281 typing pins; (3) AC-1c L278, point 6 L143-144 | AC-1c states the month grid's checks as they are (`SkemaPage.tsx:321-332`: year 2000–2100, month 1–12, else today's month) |
| 10 | N-2 (unproven) "fails by name" could break other seeds (Fable) | Accepted as a design choice, not promoted | Point 2 "Where" L92-94; AC-4 L283 | Ruled text applied. **See C-2:** Klaus' skip is silent today, so the named line is new; r8 says so and cites `:718-750` (skip `:728`) instead of `:718-737` |
| 11 | N-3 Charlotte's absences not pinned; holiday months not generated (Fable) | Accepted | Point 2 L102-105; cast table L76; AC-4 L283 | "The edit clears both people's absences"; "the drafter proposes" and "the Orchestrator's lean, for Step 4 to challenge" removed (Step 4 has now ruled). AC-4: three dates, Charlotte `REJECTED` with no absence, the 2027-01-01 dry run first, a failure there a finding to bring back |
| 12 | N-5 test ownership vs scopes (Fable) | Accepted | Assumption 5 L250-253 | Ruled text applied, with `docs/AGENTS.md:35` and `:40` |
| 13 | D-a facts/sealed lists (drafter) | Accepted as wording; not S151's | Part 3 step 1 L211 | "Listing these items on both sides is to be confirmed by the plan for Parts 2 and 3." Nothing else in Parts 2 and 3 changed (diffed against r7) |
| 14 | Q-1, Q-2 (drafter) | Already done | R3 L300-303 (QUAL-303 now postponed) | Nothing required; R3 updated only because the owner postponed QUAL-303 |
| 15 | The reviewer's "one drift" (QUAL-302 evidence column) | Already fixed, no edit | — | Register is the Orchestrator's |

## 2. The brief's "must also do" items

| Item | Where r8 absorbs it (lines) | Note |
|---|---|---|
| Status banner: r8, 2026-12-21, `13beee09`, from the cycle-1 adjudication; keep the 2026-12-20 line | L3-7; L16 | 2026-12-20 line kept word for word. The banner states the code is unchanged since `a92944b2` |
| Open decisions: O-5 and QUAL-303's postponement as decided; D-1 stays | L333-349 (decided L336-339; D-1 L341-349) | QUAL-303 quote as in `SPRINT-151.md:8` |
| Review record: cycle-1 line and r8 line; renewal design replaces what Codex r5 approved | L323-331 | Counts Fable 1/5/5, Codex 1/2/1; all absorbed except W-4's retries half, with its reason; the r8 line says the renewal design changed (hold and renew in place) and replaces what Codex approved in r5 and r6's answer to its NOTE. Superseded text removed rather than annotated: r7's "Not yet reviewed" and the r5 line's forward-looking "From here it is Fable …" |
| Readiness: "READY for refinement Step 4 cycle 2" | L351 | Nothing blocks |
| "Growth since r7" paragraph | L9-14 | One panel mechanism, about six CI test cases (the adjudicator's estimate), one build-job step, no new CI job, and "Log ud" simpler than r7 |
| Structure, plain language, Danish texts, O-1 … O-4 word for word, O-5 after them | whole file; L22-31 | O-1 … O-4 diffed against r7: identical. Danish texts unchanged; no new Danish UI text invented (point 5.1's "offers to try again" and point 8's "staying" leave the labels to the plan) |
| Replace superseded text, no notes on top | whole file | r7's point 5.1 sleep sentences, point 8, AC-3b, the N-3 "lean" wording and the review-record future tense were replaced. One row was not added, as it repeated O-5 (Docker on this machine); its citation moved into "Where the tests run" L256 |
| New code claims carry a file:line at `13beee09`, opened | table L43, L48-50, L55, L57, L60-61; points L87, L93, L144; AC-1c, AC-5; Assumption 5 | All opened at `13beee09`. Length: 351 lines against 263; the growth is the ruled content (the test split alone is 19 lines, point 5 and point 8 about 20 more) and eight verified table rows the new text leans on |

The adjudicator's "For the Orchestrator, outside r8" items 1-3 are already in the working copy (QUAL-302's resolution column,
`SPRINT-151.md` told item 7 and the Plan Review lines); item 4 is r8's review record (L324-331); item 5 (the launch skill) is
named for the plan at L268-269.

## 3. Facts that contradict the adjudication or the brief

| # | Claim | What the code shows | Evidence | How r8 handles it |
|---|---|---|---|---|
| C-1 | "Point 8 text": "If a save failed, was refused or is unanswered, the login is kept", using "the same flush 'send month' uses". The adjudicator's verified row: "The page has an awaitable, bounded flush that reports failure" | The flush reports a failure (400/401/403/404/409/5xx/network) and no answer, but **counts a refusal (422) as settled**: the page puts the stored value back, shows the reason, and the flush returns true, so "send month" goes on. Reused as it is, the flush would let "Log ud" proceed on a refusal during its wait, and the reason on screen would vanish with the page. QUAL-302's new resolution text in the register ("if one failed or hangs") and told item 7 ("stops only for a save still unsaved at the click") match the code, not point 8's "was refused" | `SkemaPage.tsx:896-912` (the rule; refusal `:900-905`), cells `:963-993` (`return true` at `:993`), work time `:710-728` (`:728`); `hooks/useSkema.ts:72-83` | Drafted **as ruled** ("was refused" stops the logout), with one sentence stating that the flush must also report a refusal and the plan chooses how (L159-161), and a table row with the fact (L50). AC-3b's "failed flush" is spelled out to include a refusal (L281). **Needs a ruling, item 1** |
| C-2 | N-2 ruling: "the guarantee is skipped and the output names the person and the reason, as Klaus' guarantee skips today (`DemoGenerator.cs:718-737`)"; told item 7 and the Plan Review line in `SPRINT-151.md` say the same ("as Klaus' guarantee does", "skips quietly with a named line, as Klaus' does") | Klaus' guarantee skips **silently** (`if (report is not null)`, `:728`); the generator prints no such line today (the `generate` summary, `Program.cs:88-116`, has none). The block runs `:718-750` | `tools/StatsTid.DemoSeed/Generation/DemoGenerator.cs:718-750`, `:728`; `tools/StatsTid.DemoSeed/Program.cs:88-116` | Ruled behaviour kept (skip + named line); r8 adds "his skip prints nothing, so the named line is new" and cites `:718-750`, skip `:728` (L93). The sprint log's two sentences are the Orchestrator's to align |
| C-3 | Brief: r7 at `13beee09`, master there | Holds. The adjudication's footer names r7 as "the uncommitted working copy on master `1b0893c9`"; it was committed at `13beee09` afterwards | `git log -1` | None needed |

## 4. Questions for the Orchestrator

**Needs a ruling**
1. **"Log ud" and a refusal during its wait (C-1).** Point 8 as ruled stops the logout when a save in the wait is refused;
   the flush it reuses counts a refusal as settled, and the register's QUAL-302 text omits "refused".
   - *(a) As ruled (r8 as drafted):* a refusal during the wait keeps the login, so the person sees the reason before the page
     goes. Cost: the flush must report a refusal as its own outcome, which "send month" ignores; one more vitest pin.
   - *(b) Follow the flush exactly:* a refusal is settled (value put back, reason shown) and the logout proceeds. Simpler, but
     the reason shows for a moment and leaves with the page, so the person may believe the value was saved: the silent loss
     QUAL-302 is about, in another form.
   - *Lean: (a).* It is what the ruling says, and it keeps "no silent loss" true. If (a) stands, the register's QUAL-302
     resolution and told item 7 should say "failed, was refused or hangs".
2. **A refusal before the click that was not corrected.** The ruling says only that a refused-then-**corrected** value does not
   stop the logout. The product puts a refused value back at once and shows why (`SkemaPage.tsx:963-993`), so nothing is
   pending at the click; by the summary's "it stops only if something is still unsaved at the click", it does not stop either.
   r8 carries only the ruled sentence (L155). Lean: confirm that reading; no text change needed unless cycle 2 asks.

**For the plan (not questions)**
- The cast file "imported only from test-mode code; the login page reaches it behind the same gate" (L83, L284): today the
  login page's list shows under plain `npm run dev` (`LoginPage.tsx:106`). Whether it still shows there or only under
  `npm run dev:test` is the plan's choice; AC-5 holds either way.
- Laura `_0285` is also the generator's pick by position: the second active non-manager per tree, because the first was the
  login page's `_0284` (`DemoGenerator.cs:374-375`, `:380`). AC-4's comparison of the cast covers her; r8 adds the comment to
  the documents that change with the cast (L86-87).
- Only the month grid holds saves on a timer today (L48), so "a page with delayed saves registers its flush" means one page now.
