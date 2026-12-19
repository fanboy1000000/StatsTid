**Verdict: neither finding traces to the block, so S149's M5 is 0 on the block.** The 14900 findings trace to the implementer. The 14901 findings trace to the brief. M5 as a measure is therefore reconstructable, and the "not reconstructable" ruling can be retired.

## How I checked "cited the block"

I read both implementers' original reports in `.claude/reviews/S149-TASK-14900-report.md` and `S149-TASK-14901-report.md`. I confirmed the same text in the transcripts, `agent-aabf294ee7d7412ff.jsonl` (14900) and `agent-af39b926de57ee5cd.jsonl` (14901), under `...\a53199d4-d7a2-4817-b112-717c0da76e21\subagents\`. I also searched each transcript for "smallest complete". It appears only in prompt or user entries. No assistant message in either transcript mentions it.

## TASK-14900, the persisted-bytes goldens

**What was missing.** The sprint log (`SPRINT-149.md:272`) names two gaps.
- **Populated instances.** The test builder nulled every second optional member, so about 37 member names never appeared with a value in any stored-event line. One of them was `SegmentManifestCreated.planInputs`, the month's frozen inputs.
- **The hash reached by its own fact.** The `WriteIndented` mutation (M-2) stopped at an earlier "single-line" guard. The payroll content-hash comparison was never reached.

**Who found it, and when.** Both were found in cycle 1, behind the review wall.
- Fable 5.2 raised the first as a BLOCKER at `S149-TASK-14900-5a-reviewer-c1.md`, citing `GoldenInstanceFactory.cs:177` and `G1EventSerializerGoldenTests.cs:16-17`. Codex raised it as a WARNING.
- Codex raised the second as a WARNING (`S149-TASK-14900-5a-codex-c1.raw.md`, citing `GoldenFile.cs:53` and `G2PayrollManifestGoldenTests.cs:62`). Fable confirmed it as N1.
- The seat's rulings R-1 (two lines per key) and R-3 (a separate hash fact, plus a new mutation M-2b) fixed both. They are in `S149-TASK-14900-5a-rulings-c1.md`.

**Did the report list it under "Not built" and cite the block? No.** The report's "Not built / not checked" section reads, in part:
> "Nothing was run on Linux. CI-W0 verifies that; a red there is a STOP. / No golden for the audit snapshots, as the brief says. / `ActorRole` … is null in nearly all G-1 instances, because of the alternate-null rule. It is pinned only as 'omitted when null'…"

It ends "**Shortcuts taken:** none". The alternate-null rule is mentioned only for `ActorRole`, as a remark. It is not presented as an omission justified by the block. The report did disclose that M-2 failed at the single-line guard ("so the content hash was never compared").

**Did the brief ask for it? Yes.**
- `TASK-14900.md` point 3 says the instances "set every public settable member to a deterministic non-default value".
- The plan's G-2 asks for a `ComputeContentHash` literal, and the brief's point 8 requires M-2 to turn its golden red.
- The brief also asked for "at least one null optional member", which is the only text that could excuse the alternation. It does not excuse nulling half of all members.

**Verdict: the implementer.** The brief asked for populated instances, a hash assertion and a mutation that reaches it. The implementer built an alternating-null factory and let M-2 stop short. It did not cite the block. A PM-level reading: the instruction was there and the builder under-delivered it, and the "smallest change" rule was never offered as the reason.

**Caveat.** "At least one null" beside "every member set" is loosely worded, so the brief contributed a little. The log still says the findings trace to the "never-extras column" (the brief's list of things that must always be built). Nothing in the record shows a dispute over that wording.

## TASK-14901, the login pins

**What was missing.** The seat's cycle-1 rulings, `S149-TASK-14901-5a-rulings-c1.md`, name five things.
- **Future `nbf` and no `exp`.** Codex's BLOCKER (`S149-TASK-14901-5a-codex-c1.raw.md`, citing `TokenPathPinTests.cs:116, :211-231`). Fixed by R-1 as new facts L-12 and L-13.
- **The loose skew bracket** (L-5 sat on the library default; L-6 had only a 30 s margin). Fixed by R-2 as L-5b, with L-6 moved to 20 s.
- **`NameClaimType` unpinned.** Fixed by R-3.
- **Issuer and audience read from the environment.** Fixed by R-4.
- **Cycle 2.** The two lenses approved with only notes. R2-3 hand-built the expired tokens so the pins no longer depend on the minting library.

The log's phrase "both minting handlers" (`SPRINT-149.md:371`) does not match any review finding. The handlers (L-1, L-10) were built in cycle 1 and reviewed as sound. The phrase is loose wording in the log, not a missing-machinery finding.

**Who found it.** Codex at cycle 1 found the `nbf` and `exp` gap, the skew bracket, `NameClaimType` and the environment issue. Fable found the skew bracket (W1, L-5 on the library default) and confirmed the `nbf`/`exp` fix shape (W3). The security consult (`S149-TASK-14901-security-consult.md`) had already recommended the `nbf` and `exp` pins.

**Did the report list it under "Not built" and cite the block? No.** The original report says:
> "No browser login (e2e covers it). / The `scopes` claim … is a plain string … / I did not run the Docker-gated tests. / I did not review the L-3 to L-8 negative set from a security view. That is the security consult's merge-checklist step."

Then "**Shortcuts taken:** None." None of those lines cites the block. The Docker-gated tests are outside the brief's non-Docker scope. The L-3 to L-8 security review was the brief's own consult step. The report's "Found, not fixed" does say "issuer and audience are never configured in the host test", which is a disclosure of item 4, not an omission blamed on the block.

**Did the brief ask for it? Mostly no.** `TASK-14901.md` lists L-3 to L-8 as the negative set: wrong issuer, wrong audience, expired 5 minutes, expired 30 s, wrong key, `alg: none`. It lists no `nbf`, no missing `exp`, no `Identity.Name`, and no explicit issuer and audience. It fixed L-6 at 30 s, so the 20 s margin was a ruled deviation (R-2).

**Verdict: the brief.** The implementer built exactly what the brief listed. The gaps were not in what it asked for, and the review lenses and the consult found them, so the fix-ups closed them.

## S149's M5

**M5 = 0 for the block.** The two "overruled Not built" items the log says are absent (`SPRINT-149.md:272`, `:371`) are indeed absent: both reports list nothing that cites the block.
- 14900: implementer, so 0 on the block.
- 14901: brief, so 0 on the block.
- If the seat wants the split shown, the cause tally is 14900 = implementer, 14901 = brief, block = 0.

**Brief contradictions.**
- The log's line 1627 says the log "traces the missing-machinery findings 'to the never-extras column' without naming a cause". That is accurate about the log, but the records do name a cause (above).
- The log's line 371 phrase "both minting handlers" matches no finding; see the 14901 section above.

**What I did not check.** I did not read the fix-up transcripts beyond their final messages. I did not verify the TASK-14900 report's later fix-up reports (`S149-TASK-14900-FU1-report.md`), since the original report is what the M5 question turns on.

## Paths

- `C:\Users\b200895\source\repos\StatsTid\docs\sprints\SPRINT-149.md` (lines 216-275, 276-372)
- `C:\Users\b200895\source\repos\StatsTid\.claude\plans\s149\TASK-14900.md`, `...\TASK-14901.md`, `...\PLAN-s149.md:223-291`
- `C:\Users\b200895\source\repos\StatsTid\.claude\reviews\S149-TASK-14900-report.md`, `...\S149-TASK-14900-5a-reviewer-c1.md`, `...\S149-TASK-14900-5a-codex-c1.raw.md`, `...\S149-TASK-14900-5a-rulings-c1.md`
- `C:\Users\b200895\source\repos\StatsTid\.claude\reviews\S149-TASK-14901-report.md`, `...\S149-TASK-14901-5a-codex-c1.raw.md`, `...\S149-TASK-14901-5a-reviewer-c1.md`, `...\S149-TASK-14901-5a-rulings-c1.md`, `...\S149-TASK-14901-5a-rulings-c2.md`
- `C:\Users\b200895\.claude\projects\C--Users-b200895-source-repos-StatsTid\a53199d4-d7a2-4817-b112-717c0da76e21\subagents\agent-aabf294ee7d7412ff.jsonl` (14900) and `...\agent-af39b926de57ee5cd.jsonl` (14901)
