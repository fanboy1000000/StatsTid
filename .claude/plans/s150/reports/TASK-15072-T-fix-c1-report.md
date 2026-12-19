TASK-15072-T-FIX-C1-REPORT

Items 5 and 6 are built and green on the local cluster. My three commits sit on top of `f961a193`, tip `ea380088`. The tests-only diff `f961a193..ea380088 -- tests` is mine. `git diff --stat f961a193 HEAD -- . ':!tests'` is not empty. It shows 4 frontend files, which are the `ux` agent's commits (`8a52afd9` and neighbours). I changed no file outside `tests/`.

## Item 5: replay equivalence
- **`PlanInputsStageOneMembersTests.StoredConfigWithDroppedMembers_ReplaysAsTheRoundTrippedOne`** is Unit, kind R, a 2-row theory (commit `bac10e6b`).
  - The rows are the two PreWaveOne fixtures. One is read the way payroll's replay reads the stored plan inputs (`PcsJsonOptions.Real`). The other is read through `EventSerializer`. Neither fixture was edited.
  - Each stored read is written out in today's shape and read back. For every config run, the configuration sent to the engine (serialized with the engine request options) must be identical, and the weekly norm must equal the stored text's own value.
  - The key sets differ and the stored one is larger. The stored config holds exactly four keys the written one lacks: the three from this task plus the flex cap an earlier task retired. The brief said three. None of the four is a member of `AgreementRuleConfig`, and the fact never spells a retired name.
  - **Mutation `15072-T/fix-c1/L-11`:** a write-only alias on `AgreementRuleConfig` that maps the stored norm-period key onto `WeeklyNormHours`. Both rows go red on the weekly-norm assertion (`Expected 37,00 / Actual 64` and `Expected 8,0 / Actual 79`). The serialized-config comparison alone would not catch it, because the alias also changes what gets written back. That is why the stored-text assertion is there.

## Item 6: unknown request members ignored
Docker, in `SEC033AdminConfigValidationTests` (commits `586e8302`, `ea380088`). Each fact sends one made-up member, `someUnknownSetting`, in the first write and nothing extra in the second.
- **`AgreementConfig_UnknownRequestMember_IsIgnored_CreateAndPut`:** two drafts, one create each with and without the extra member, then the same PUT (weekly norm 36) on each. The status and body of each pair match, minus identity and timestamps, and the stored `agreement_configs` rows are equal. The stored weekly norm is 36.
- **`PositionOverride_UnknownRequestMember_IsIgnored_Create`:** the same for a position-override create, dated Monday 5 January 2026 at 35. It uses two agreement codes, since an active override is one per key. The answers and stored rows are equal, and the stored norm is 35.
- **Mutation `15072-T/fix-c1/L-12`:** `ConfigureHttpJsonOptions` sets `UnmappedMemberHandling = Disallow` in `Program.cs`. Both facts go red with `expected 201, got 400: BadHttpRequestException: Failed to read parameter …`.
- The mutation ran at `586e8302`. I then changed only the two row-read helpers (to literal SQL, to avoid two new CA2100 warnings) and re-ran the class green, but I did not re-run the mutation at `ea380088`.

## Local cluster
- Port 55660, fresh mode, the t15094 shim with the root adapted. I ran it in a detached probe worktree, never committed.
- At `ea380088`, `SEC033AdminConfigValidationTests` passes 14 of 14 (12 existing plus the 2 new). L-12 turns the 2 new facts red and leaves the other 12 green.
- My first probe was cut from master by mistake, so its first mutation run proved nothing. I discarded it and redid every cluster run and the mutation on the stack tip.
- The cluster is dropped and deleted, there are no `t…` databases left, and nothing listens on 55660. The probe worktree is removed.

## Counts at the tip
- **Build:** `-m:2 --no-incremental` gives 0 errors and 145 warnings. My first version of the SEC033 facts added two CA2100 sites (147); the literal-SQL fix restores 145.
- **Unit:** 2488, up 2 from the 2486 base.
- **DemoSeed:** 203.
- **Regression `Category!=Docker`:** 220. The Docker facts are CI-pending apart from the local-cluster evidence above.

## The two searches
- **RETIRE-CHECK:** `tests`/`src`/`docker`/`tools` print only the allow-list. That is the migrator in `src`, the three legacy-migration test files, the two retired-member deserialisation tests, and the two PreWaveOne fixtures. `docker` and `tools` are empty and `frontend/src` has 0 hits at this tip.
- **BLOCK-CHECK:** prints only `BackdateWorklistS144SchemaTests.cs:66`.
