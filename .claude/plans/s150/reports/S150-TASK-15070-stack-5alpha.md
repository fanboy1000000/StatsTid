**Step 5α checklist, TASK-15070 stack (`0bd46dfa..a0d70563`)**

I found no violations. There are two minor flags, both in `bcf9deca`.

## Verdict per commit

**`bcf9deca` TASK-15070: PASS-WITH-FLAGS**
- **Scope.** The 20 `src` files are all in the grant. The four ruled deletions are present: `ApprovalPeriodPriorPeriodReader.cs`, `IPriorPeriodApprovalReader.cs`, `PeriodNotCalculableException.cs` and `PriorMonthNotApprovedException.cs`.
- **Cross-domain grants.** `CalculationResult.cs` and `CalculationResultMerger.cs` change only by removing `NormPeriodWeeks` and its merger and comment references. `CalculationResultMerger.cs:` loses `NormPeriodWeeks = null`.
- **Comment-only files (W3-4).** I read the `-U0` diff of all nine. Every changed line is a `///` doc line, with no code token touched. The files are `IRecordedHoursReader`, `ProjectionHoursReader`, `IOrganisationHistoryReader`, `HttpRuleClassificationProvider`, `PlanInputs`, `SplitBehavior`, `MergeStrategy`, `Span` and `RetroactiveCorrectionRequested`.
- **Tests (W3-2).** All 44 `+` lines are reflows of a line that lost one argument. Each is `Pcs(...)`, `BuildPcs(...)` or a `PriorMonthToRecheck` argument with the `approval` argument dropped. The `weekly-timeline-v1/v3/v4` strings and `window:`, `dated` and `configLookup:` arguments are carried over unchanged. No expected value, name or date changed.
- **Whole facts deleted.** Exactly three: the mid-week refusal fact and the two `WeekVariant_*` body facts. This matches the ledger and the report.
- **Report.** `TASK-15070-report.md:146-180` lists the deleted lines, and the report says the helper refused any other edit.
- **Nothing outside scope.** The commit has no changes to `docs`, `CLAUDE.md`, the solution file, `docker-compose.yml` or `init.sql`. It has no `shortcut(pending)`, no `DateTime.Now`, `Random` or `NewGuid` in `src`, and no secrets. The report's "Shortcuts taken" section says none.
- **Commit message.** The prefix `S150 TASK-15070` is correct. It ends with `Co-Authored-By: Claude Opus 5.5`, which matches the `payroll-integration` agent's own model.

Flags:
1. **FLAG, limit (a).** The report's "Declared deviations" (`TASK-15070-report.md:196`) says the agent also deleted the comment line describing each removed argument, and blank lines left by deleted classes and facts. For example, `// S145 R26` and `// S145 R26: M-1 is treated as APPROVED` went. This is deletion only, but it is a little wider than limit (a) literally allows. It is declared, so it is low severity.
2. **FLAG, observation.** `PriorMonthExportRaceTests` and `RecalcBlockedLiveRulesetTests` kept their facts but lost the closing `ThrowsAsync<PriorMonthNotApprovedException>` assertion. This is a line naming a removed member, so limit (a) allows it. The facts now assert less than before, so the paired pass should check them; `a2727e0b` rewrote both.

**`a2727e0b` TASK-15070-T: PASS**
- **Scope.** All 45 files are under `tests/**` and none are under `src/**`.
- **Added and removed files.** It adds `PayrollF1RetiredTests.cs` and `CalculationResultRetiredMemberTests.cs`. It deletes `MidWeekAgreementCheckSameCodeTests.cs` (retired with its subject).
- **Shim scan.** I searched the whole tests diff for `55660`, `STATSTID_LOCAL_PG*`, `PostgreSqlBuilder`, `PostgreSqlContainer`, `Host=`, `Port=`, `5432` and container-builder classes. There were no hits, so there is no local-PostgreSQL shim.
- **Skips and traits.** There is no `Skip =` and no removed `[Trait]`. The only `Trait` change is the added `[Trait("Category","Docker")]` on the new Docker fact class. The one removed `Skip` match is the doc comment `.Skip(1)` in `EmploymentWindowSegmentSkipTests.cs`, which is not a test skip.
- **Other checks.** I found nothing nondeterministic beyond a single `Guid.NewGuid()` token, which is test-only, and there are no secrets. It does not touch `docs`, `CLAUDE.md`, the solution file, `docker-compose.yml` or `init.sql`.
- **Commit message.** The prefix `S150 TASK-15070-T` is correct. It ends with `Co-Authored-By: Claude Sonnet 5.5`, which matches the `test-qa` agent.

**`a0d70563` TASK-15070-T: PASS**
- It changes 2 files, +6/−5, under `tests`. The message says only that the replay fact's and 1a's red conditions now state which mutation was observed and which is argued, so I read it as a comment or wording change.
- The prefix is correct and it ends with the Sonnet 5.5 `Co-Authored-By` line.

## Checklist items

| Item | Result |
|---|---|
| Files outside scope | PASS |
| Granted file changed beyond its grant | PASS (comment-only files have comment-only diffs) |
| `docs/**`, `CLAUDE.md`, `.sln`, `docker-compose.yml`, `init.sql` untouched | PASS |
| No agreement-rule logic outside the rule engine | PASS (the Payroll diff only removes settle-by-week machinery) |
| Determinism | PASS |
| No secrets | PASS |
| Commit prefixes | PASS (all three) |
| Each commit's own-agent `Co-Authored-By` | PASS |
| No untagged `shortcut(pending)` | PASS |
| TASK-15070's tests diff is reflow only | PASS |
| TASK-15070-T has no shim, no `Skip`, no removed Trait | PASS |

## Brief contradictions
None. The scope text matches the diff. The report notes that the gate text gives Unit baseline 2,577 while R-D94 gives 2,569 (`TASK-15070-report.md:193`). That is a note in the report, not a checklist error.

## Observed, not in checklist
- `TASK-15070-report.md:209-215` ("Found, not fixed") lists stale remarks left in tests: a `cref` to a deleted fake at `EmploymentWindowLiveRulesetTests.cs:232`, `PayrollCalcAuditSmokeTests.cs:81-84`, and `EmployeeProfileSeederClosedProfileTests.cs:190`. `a2727e0b` touches the first two files; I did not check whether it fixed them.

verdict: PASS-WITH-FLAGS
