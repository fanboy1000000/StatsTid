# R9 change report — the test-panel refinement, r8 → r9

Drafter: `planner` (Opus 5.5), 2026-12-21. Input: r8 (committed at `154efa70`), the cycle-2 adjudication
(`.claude/reviews/S151-refinement-adjudication-c2.md`, binding), the two reviews it rules on (`S151-refinement-reviewer-c2.md`,
`S151-refinement-codex-c2.raw.md`), and the cycle-1 adjudication, in force except where cycle 2 corrects it.
Output: `.claude/plans/test-panel/REFINEMENT-test-panel.md` (r9, 402 lines; r8 had 351).

Code read at `154efa70`. `git diff --stat a92944b2 154efa70 -- src frontend tools tests docker .github` is empty, and so is the
working tree against `154efa70` for those folders. Every new citation in r9 was opened at `154efa70`, none copied unread from a review.

**In plain words.** r9 keeps Part 1's design and carries every cycle-2 ruling. The one change in substance answers Codex's blocker:
r8 said that because the panel never sends a request with an ended login, no late "not logged in" (401) answer can arrive. That was
wrong, because the server judges a login's end by its own clock, not the browser's. r9 adds a fifth guarantee, a small guard in the
panel: a 401 to a login the panel has since renewed is ignored for the session, and the typed value is kept. It also states the
guard's limit (it relies on the two clocks agreeing within about a minute). The other rulings are sentences that stop the plan going
wrong: "Log ud" and refusals, Charlotte's hand-run test repairing its own start, the hand-run tied to the commit that closes, and
five smaller points.

## 1. Adjudicated findings

| # | Finding (lens) | Ruling | Where r9 absorbs it (r9 lines) | Note |
|---|---|---|---|---|
| 1 | BLOCKER: a late 401 can clear a login renewed in place (Codex) | Accepted; Fable's "it holds" overruled on this point | **Point 5.1 text:** lean paragraph L135-137, guarantee (e) L138-143, the adjudicator's lean (send again once) L145-150, **Limit** L152-153, "(b), (c) and (e)" L155. **AC-3 text:** [own answers] browser test and the four [CI] cases, red once with the guard off, L316-322. **Three smaller edits:** fact row consequence L59; panel-code list L119-120; group 3 L294; R3 L345-346 | Ruled text word for word, apart from the citations kept as given. The ruling's "the plan chooses" (send again once, or hand to the page) stays a requirement with the adjudicator's lean stated (L145-146). New supporting fact rows: the server's own clock (L60, `JwtValidationSetup.cs:81-82`); the calendar read's drop of an old answer only on unmount or a newer read (folded into L59, `useCalendarBootstrap.ts:254-258`). Group 1 (L288-289) also names the guard, because AC-3's [CI] part now tests it there. The four vitest cases are a nested numbered list under AC-3 for readability. R8's change report is not edited, as ruled |
| 2 | W-1 the second half of the refusal reading is missing (Fable) | Accepted; drafter's lean (a) confirmed | Point 8 bullet 4 "**during the wait**" L178-179; new bullet L181; AC-3b pin L323 ("a value refused before the click and never corrected does not stop the logout") | Bullet 5 (refused then corrected, L180) kept; the new bullet follows it, as ruled ("after bullet 5, add") |
| 3 | W-2 AC-1b works once per demo load (Fable) | Accepted, option 2; told | AC-1b L313; AC-1 L312; one-command paragraph L300-303; Recording L307 ("a re-run needs no reload") | Ruled text applied. Added for the plan: the reject and reopen routes (`ApprovalEndpoints.cs:682`, `:1877`) in AC-1b; where the recipe writes the manifest (`SKILL.md:63-65`, `:73-74`) and that each month in it names the person, year, month and outcome (`DemoManifest.cs:107`, `:113-114`, `:152`), so "read the guaranteed month from the manifest" is feasible; the recipe's skip of the wipe (`SKILL.md:51`) in Recording. **Consistency edits:** see section 3, items 2-3 |
| 4 | W-3 the hand-run not tied to the closing commit (Fable) | Accepted, widened to any change outside `docs/` and `.claude/` | Recording L307-309 | Ruled text word for word; the close guard's `reviewed-against-commit` cited (`docs/WORKFLOW.md:42`). R8 (L355) now points at it (section 3, item 4) |
| 5 | N-1 reporting a refusal must not change "send month" (Fable) | Accepted | Point 8 L187-188; AC-3b pin L323 ("'send month' still proceeds after a refused save") | Ruled text word for word |
| 6 | N-2 where the hold sits (Fable) | Accepted | Guarantee (b) L128-130 | Ruled text word for word; `api.ts:62` and `:597` re-opened (both `getToken()` before the header is built) |
| 7 | N-3 renewal after "Log ud" (Fable) | Accepted | Point 5.1 first sentence L124-125; AC-3c L324 | "**while a login is stored**" and the "after 'Log ud'" clause inserted. r8's "while the old login is still valid" is **kept** beside it: the ruling's ellipsis replaces the sentence's end, but AC-3c pins that condition and dropping it would lose when renewal happens. Flagged in section 5 for confirmation |
| 8 | N-4 two AC-5 search terms (Fable) | Accepted | AC-5 L326 | "file names and contents"; the absent list gains "every other text only the panel shows, the renewal notice among them, added by the plan once named" |
| 9 | N-5 (unproven) can the other machine run the command (Fable) | Not promoted; settled by design | One-command paragraph L297-299 | Ruled sentence word for word. Added the fact behind it: the launch skill's prerequisites name Docker, the .NET SDK and node today, not the browser (`SKILL.md:33-34`) |
| 10 | N-6 stale lines (Fable) | Accepted for r8's line | L19 | "R1 is still unchecked and comes first" dropped. The sprint-log lines are the Orchestrator's |
| 11 | "For the Orchestrator, outside r9" items 1-4 | — | Not r9's | Sprint log, QUAL-302's register text, the launch skill's prerequisites and cycle 3 are the Orchestrator's; r9's review record (L381-382) says cycle 3 verifies r9 on both lenses |

## 2. The brief's "must also do" items

| Item | Where r9 absorbs it (lines) | Note |
|---|---|---|
| Status banner: r9, 2026-12-21, `154efa70`, from the cycle-2 adjudication; drop the last sentence of the 2026-12-20 line | L3-8; L19 | The banner also says the cycle-1 adjudication stays in force except where cycle 2 corrects it |
| Review record: the cycle-2 line and the r9 line | L375-380 (cycle 2); L381-382 (r9) | Counts Fable 0 / 3 / 6, one unproven; Codex 1 / 0 / 0; all accepted; the cycle-1 sentence "no late answer can arrive" named as wrong and replaced by (e) and its limit. The r8 line (L372-374) lost its forward-looking sentences ("Cycle 2 verifies it on both lenses", "Codex should look at it again"), now done; "replaces" became "replaced" |
| "Growth since r7": the guard and its tests | L10-17 | Two small panel mechanisms (r8's hold, r9's guard), about six CI cases with r8 and about six more with r9 "(the adjudicator's counts)", no new CI job. My own count of the CI cases cycle 2 adds is seven to eight (AC-3's four, one with two controls; AC-3b's two pins; AC-3c's one), so "about six" stands as the adjudicator's estimate, not a promise |
| Readiness: "READY for refinement Step 4 cycle 3" | L402 | Nothing blocks |
| Structure, plain language, Danish UI texts, O-1 … O-5 word for word | whole file | Diffed against `154efa70`: owner rulings, Parts 2 and 3 through "Not included", AC-6 … AC-12 and D-1 are identical. No new Danish UI text invented (the renewal notice's label stays the plan's, AC-5) |
| Replace superseded text, no notes on top | L135-155, L345-346, L372-374, L307, L312, L274-275 | r8's paragraph L129-131 replaced, not annotated; R3's "never meets it" softened (section 3, item 1); Recording's "before the close" replaced by the W-3 text |
| New code claims carry a file:line at `154efa70`, opened | L59-60, L62, L128-129, L136, L139-142, L147-150, L298-302, L307-308, L313 | All opened: `api.ts:37-45`, `:62-81`, `:597-627`; `useCalendarBootstrap.ts:243-283`; `RequireAuth.tsx:60-89`; `JwtValidationSetup.cs:70-86`; `SkemaPage.tsx:705-730`, `:890-1010`, `:1440-1456`; `ApprovalEndpoints.cs:678-684`, `:1873-1879`, `:2024-2028`; `SKILL.md:28-102`; `WORKFLOW.md:38-46`; `DemoManifest.cs:15-30`, `:95-160`; the 401 search in section 4 |

## 3. Drafter's edits beyond the literal rulings (for cycle 3 to check)

1. **R3 (L345-346):** the ruling adds "and ignores a 401 for a replaced login" to "The panel never meets it". The ruled **Limit** makes
   "never" untrue (past the clock tolerance a current-login 401 behaves as in the product). r9 reads "does not meet it while the
   browser's and the server's clocks agree (point 5.1, its limit)".
2. **AC-1 (L312):** "From a fresh demo load" would contradict the ruled "a re-run needs no reload". r9 reads "From a demo load (fresh
   on the first run; see 'Recording')". AC-1 already repairs its own start ("reopens it first if an earlier run approved it").
3. **Assumption 2 (L274-275):** "AC-1's test starts from a fresh load" → "AC-1's first run starts from a fresh load …; a re-run needs no
   reload (see 'Recording')", for the same reason.
4. **R8 (L355):** adds "a code change after the run needs a new run or a named reason (see 'Recording')", so the risk states W-3's control.
5. **Group 1 (L288-289) and "Decided since r7" (L390):** name the guard beside hold-and-renew, so the CI group and the QUAL-303 note match (e).
6. **Fact row "audit log" (L62), a wrong fact corrected.** r7 and r8 said "The audit log has a row only for some requests, mainly changes".
   The code: the Backend and payroll write a row for **every** request they let through, reads included, except `/health`
   (`src/Infrastructure/StatsTid.Infrastructure/Security/AuditLoggingMiddleware.cs:29-59`, registered at Backend `Program.cs:660` and payroll
   `Program.cs:238`); a refused request gets a row only for admin or changing routes (`PolicyDenialAuditRowMiddleware.cs:28-32`, Backend
   `Program.cs:658`, payroll `:229`); the rule engine, orchestrator and external service register neither (searched every `Program.cs` under
   `src/`). The consequence ("not always at an audit row") still holds, so Part 2's AC-9 is unchanged. Found while checking the adjudicator's
   open point on 401s; neither lens raised it.

## 4. Facts that contradict the adjudication or the brief

None contradicts a ruling or a required behaviour. Four facts the plan or the Orchestrator should have:

| # | Claim | What the code shows | Evidence | How r9 handles it |
|---|---|---|---|---|
| C-1 | Adjudicator: "I did not check that no route answers 401 after it has written something" (its lean, send again once, depends on it) | A search of `src/` (`Results.Unauthorized`, `Status401Unauthorized`, `statusCode: 401`, `Challenge(`) finds 401 answers in three places, each before a route changes anything: the login check, before any route runs; the login route, which the app's request functions do not send; and six reporting-line routes whose first statement refuses a login that names no person (two inside a drift-retry wrapper, still its first statement) | `DenialLoggingAuthorizationResultHandler.cs:106-111`; Backend `Program.cs:651-659`; `AuthEndpoints.cs:16` (returns `:66`, `:72`, `:97`, `:186`, `:192`); `ReportingLineEndpoints.cs:1890`, `:2026`, `:2378`, `:2529`, `:2593`, `:2877` | Supports the lean; stated at L146-150. The plan still confirms it, as ruled |
| C-2 | Lean: "a repeat cannot write twice" | True for data. A refused login check on an admin or changing route may leave an **audit row of the refusal** (written before authorization returns), so a send-again leaves two rows: the refusal, then the save. Both are true records. The refusal's row is likely without a named sender, since the login was not accepted (the handler reads the sender from the login's claims, `DenialLoggingAuthorizationResultHandler.cs:123-125`) | `Program.cs:652-658`; `PolicyDenialAuditRowMiddleware.cs:22-32` | One sentence at L149-150. For the plan: AC-2's "the audit log shows that person as the sender" must read the save's row, not a refusal row |
| C-3 | AC-1b text: "the leader reopens it, Charlotte sends it, the leader rejects it" | A leader can reopen only a sent or approved month; a month an earlier run left in draft or rejected skips the reopen | `ApprovalEndpoints.cs:2024`, `:2028` (leader arm); `:1961-1965` (employee arm) | Ruled text kept ("if an earlier run changed it"); the plan sequences by the month's state |
| C-4 | Fact row and (e) cite `RequireAuth.tsx:73-75` and `:72-76` | Both correct: `:72-76` is the effect, `:73-75` its body | `RequireAuth.tsx:72-76` | Both kept, as ruled |

## 5. Questions for the Orchestrator

**Needs a ruling:** none.

**For confirmation (edits made, easily reversed):**
1. N-3 (row 7): r9 keeps "while the old login is still valid" beside the ruled "while a login is stored". Lean: keep; AC-3c pins it.
2. Section 3 items 1-3 (R3's "never", AC-1's "fresh", Assumption 2): consistency with the ruled Limit and "a re-run needs no reload".
3. Section 3 item 6 (the audit-log fact): a correction of a Part 2 fact, allowed by the banner ("only their facts are corrected").
