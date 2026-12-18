**Step 5α, TASK-15071 stack (`f31d9397..a6b55408`, 19 files)**

Result: no scope violation and no failed check. I raise three flags.

**Commit `952174d9` (TASK-15071, `backend-infrastructure`): PASS**
- **Granted files:** all four are inside their full-edit grant and the other source files are untouched.
  - `HrBackdateWorklistRepository.cs`: the reopen writer, `NextMonthReachOfReopen`, `SettlingMondayAfter`, the QUAL-209 week test and `IsStrictlyInsideMonth` are gone, as the brief ruled. The added lines are comments plus the explicit `AgreementCodeChange => null` arm.
  - `ApprovalEndpoints.cs`: the reopen hook is removed (diff `:2173-2193`). The lock gate, transition, audit, event and audit projection stay.
  - `EmploymentDateEndpoints.cs`: the Monday at `:1001` goes (now `:997-1001`) and the remark is updated.
  - `AgreementConfigRepository.cs`: `ChangedMondayOnlyFields` (`:733-742`) keeps `WeeklyNormHours` alone. The summaries and remarks are updated. The `shortcut(QUAL-BF-007)` comment at `:1037` is narrowed, not removed.
- **Remarks-only file:** `BackdateWorklistRowCreated.cs` changes only `///` lines. No member, attribute or registration changed.
- **Comment-only files:** `BackdateWorklistResponses.cs:14-16` and `BackdateWorklistEndpoints.cs:23-26` and `:271-272` changed only comment lines. No code token changed.
- **W3-2 (deletion only):** the tests diff for this commit has zero `+` content lines (only the `+++` header). The four deleted facts are:
  - the `IsStrictlyInsideMonth` Theory;
  - the `SettlingMondayAfter` Theory;
  - the two `NextMonthReachOfReopen` facts.

  Each tests a removed member and nothing else, so limit (a) holds. No expected value, name or date changed (b). The report lists the deletions at `TASK-15071-report.md:144`. Check (c) is not testable here: the report says 15 Unit reds are left for the paired pass.
- **Declared deviation, the `worklistRepo` parameter removed from `ApprovalEndpoints.cs:1889-1890`:** I judge this within the spirit of the grant. It is a PASS, not a scope violation.
  - The parameter was a minimal-API injection used only by the retired hook, and the diff shows no other use in that handler.
  - It sits in the same handler, in the same function, as the hook.
  - Removing the hook without it would leave an unused injection and a remark that is now false.
  - It is declared in the report (`:162`) and the change is subtractive, with no new behaviour.
- **Other items:**
  - No rule-engine logic was added outside the engine. The Monday rule is the existing config date validation (`AppliesFromRules`) and it only got narrower.
  - There is no new `DateTime.Now`, random value, secret or `Skip` in the stack.
  - No `shortcut(pending` anywhere in `src` or `tests`.
  - No dangling reference to the removed members (`PRIOR_MONTH_REOPENED`, `WriteForPriorMonthReopened`, `NextMonthReachOfReopen`, `IsStrictlyInsideMonth`) in `src`.
  - The prefix `S150 TASK-15071` is correct and the trailer is `Co-Authored-By: Claude Opus 5.5`, the agent's own line.

**Commit `a6b55408` (TASK-15071-T, `test-qa`): PASS**
- **Scope:** all 12 files are under `tests/**`. The `src`, `frontend` and `docs` paths in the diff all belong to the first commit, and `git diff 952174d9..a6b55408 --name-only` lists tests only.
- **Excluded files:** `WeeklyContextTests.cs` and `SplitMonthPcsTests.cs` are not touched.
- **`ConfigDateValidationTests`:**
  - Arm 2 is rewritten into "published mid-week" (`:429-446`).
  - `ConfigBody` gains a `normModel` parameter, a shared helper change (`:100-108`).
  - The remarks on arm 3 and arm 4's red conditions are re-wrapped, and the doc comment for arm 3 and arm 4 text is reflowed and extended to name arm 2. The arm 3 and arm 4 code and assertions are unchanged, including the `normPeriodWeeks` step.
- **Forbidden items:** none found.
  - No `Skip =`, no `55660`, no `STATSTID_LOCAL_PG_FRESH`.
  - No new files (the added-files list is empty), so no new class shadows `PostgreSqlBuilder` or `PostgreSqlContainer`.
  - No `[Trait]` removed. The Docker `[Trait]` stays on `ConfigDateValidationTests`.
- **Commit:** the prefix `S150 TASK-15071-T` is correct and the trailer is `Co-Authored-By: Claude Sonnet 5.5`, the test-qa agent's own line.

**Nobody edited the protected files.** `docs/**`, `CLAUDE.md`, the solution file, `docker-compose.yml`, `docker/postgres/init.sql` and `frontend/**` are untouched in this diff.

**FLAG items (none blocking)**
1. W3-2 (a) wording: the report (`TASK-15071-report.md:162`, item 3) declares that whole facts were deleted with their docstrings, attributes and section header, beyond the cited line ranges. This is allowed because the removed member was each fact's only subject. The 15 reds that remain for the paired pass are expected by design.
2. The `ConfigDateValidationTests` doc comment around arm 3 was edited in the T commit. The arm itself is untouched, but TASK-15072-T owns arm 3. This is a comment-only edit on a line the arm 2 rewrite needed, so I treat it as non-violating.
3. `EmploymentDateEndpoints.cs`: `WeeklyContext` was used at `:1001` in the hook. I did not build, so I could not confirm a leftover `using` or unused-import warning. The report states the build is 0 errors.

**Brief contradictions:** none. The ledger's `ApprovalEndpoints.cs:2155-2168` and R-D96's `:2177-2190` differ only because of the master/worktree line offsets, and the diff matches both.

**Observed, not in checklist:** none.

Evidence: `C:\Users\b200895\source\repos\StatsTid\.claude\worktrees\r15071` (diff `f31d9397..a6b55408`) and `C:\Users\b200895\source\repos\StatsTid\.claude\plans\s150\reports\TASK-15071-report.md`.

verdict: PASS-WITH-FLAGS
