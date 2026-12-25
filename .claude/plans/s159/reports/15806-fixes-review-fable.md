reviewed-by-model: claude-fable-5-2
verdict: APPROVED

TASK-15806 verification, commit `08ff47fc` on `s159-w0`. Counts: 0 BLOCKER, 0 WARNING, 1 NOTE.

- **T1, closed.** Your wording is better than mine: it states what a leader can read today and marks it open, without turning it into a requirement. SEC-006 is the right register row; it is the open row on what leaders can read.
- **T2, closed.** Line 15 now matches line 120.
- **N2, closed and true.** The 100 % wage types are still in `init.sql:215-216`, and `OvertimeRule.cs` says the weekly bands left the calculation.
- **N3, closed.** The line under the feedback list is there.
- **N4, closed.** QUAL-385 names the database check and both API contracts.
- **N1, closed, with one doubt (below).** You were right that "access never reads it" was unsafe.

NOTE V1 (unproven): the new line 121 says "who may do what follows the named Organisations, not the path". The tree roster reads pick their employees by `materialized_path LIKE` (`I/ApprovalPeriodRepository.cs:625`, `:1057`), so what a caller sees there does follow the path. The sentence is true only if those reads are first limited to the caller's named Organisations, and I did not confirm that. Evidence needed: the caller's scope check in front of `GetMedarbejderRosterForTreeAsync`. If it is not there, write "who may *decide* what" or drop the second half.

Model: claude-fable-5-2. Only lens; Codex has not reviewed.

---
Orchestrator on V1 (2026-12-25): settled, the sentence is true. Both tree reads check the caller against the named root first (AdminEndpoints.cs, ValidateOrgAccessAsync before the read). A role can only be given on an ORGANISATION, never a MAO (400 in the grant route), and an ORGANISATION has no organisations below it. So the path never shows a caller more than the named one; only GLOBAL reaches a MAO.
