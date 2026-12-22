# Notes to the S152 record edits

Read against `s152-approval` at `892e62f8` (TASK-15243 merged) by reading only; nothing was run. The `old` texts come from
`s152-review-fixes` at `7c48f286`. 54 edits; `check.js` is clean. No test counts are needed, so `{{K-COUNTS}}` is not used.

## For the Orchestrator to decide or know before applying

1. **SEC-042 is named by neither the plan nor a ruling.** Its row says OPEN, but S134 fixed it with QUAL-011 (register header line 61;
   `SPRINT-134.md:177`). The edit only corrects the status. Drop it if something else was meant.
2. **SEC-051 was not on the list, but S152 fixed it.** TASK-15210 refuses a cell over 24 hours (`SkemaEndpoints.cs`, 400
   `skema_cell_hours_over_24`). An edit is included.
3. **Ruling 70 calls the month "the first non-admin resource" under ADR-019. The code disagrees.** Since S150 a leader revokes a
   flex-cap exception with `If-Match` (`FlexCapExceptionEndpoints.cs:232`, `LeaderOrAbove`). The note says instead: the first
   token an ordinary employee sends (their own reopen).
4. **The two unlocked repository methods** are not named in the brief. I read them as `WageTypeMappingRepository.CreateAsync(mapping)`
   and the hard `DeleteAsync`; no caller in `src` or `tools`.
5. **Merge shas of the approval tasks are on `s152-approval`.** They stay valid when it is merged with a merge commit, not a squash.
6. **ROADMAP says "S152 ... closed".** True only once the close commit exists.

## Not confirmed in code or by a run

- CI-3 and CI-4 results, a real browser, and the owner's panel run. No record claims them.
- QUAL-309's limit (a): a figure moved by an administrator's write without a new version. Kept as `(unproven)`.
- The runbook's "every status change would then fail" on an older database: by reading, marked `(unproven)`.
- QUAL-341, 342 and 345 were read, not reproduced. QUAL-340's list comes from a search and may miss places.

## Where the brief and the code differ

- **Danish without its letters** is wider than the two cited lines: seven files (QUAL-340).
- **"Close"** is also in `ui/Toast.tsx:78`, not only the dialog.
- **Ruling 46 and some reports name `EntitlementConfigEditor.tsx`.** TASK-15231 deleted it.
- **`danish-agreements.md` already holds ruling 24's five types** (lines 326-332). Only a pointer to ADR-043's item 22 is added.
- **QUAL-BF-018** cited `:232-233`; the comment is at `:275`. Corrected.
- **FRONTEND.md** described `useApprovals` as sending decisions. It only reads. Corrected.
- **The catalogue needed more than one sentence:** the two mapping events' details now carry both dates.

## Choices made

- New rows: QUAL-339 to 345 and HRP-031. Merged: `FormField` with "Close" (339). Separate: the forms on the pay-code page (342), linked to QUAL-332.
- They sit before QUAL-338's row, because the edits replace the start of a neighbouring row.
- All new QUAL rows are Low, under the register's Medium floor. The brief asked for rows.
- ROADMAP item 7 keeps its number, because the owner-rulings text cites it. Four leftovers of S152 are listed there.
- QUAL-331 and QUAL-334 got small edits beyond the brief, to stay true.

## Left out, and why

- **QUAL-305, 306, 258:** untouched; S153 owns them. **QUAL-312, 313, 314, 337:** already marked fixed.
- **SPRINT-152.md:** only the reseed line. Its Status and "Test Verified" rows are stale and belong to the close.
- **QUAL-242:** S152 changes part of its ground (saves outlive the page), but no ruling settles the row. Worth a look.
- **The sprint INDEX, QUALITY and the model-routing register:** not touched, as asked.

## Applying

New text uses each file's own line endings (most ADRs, FRONTEND, ROADMAP and PAT-033 are CRLF). Replace in raw text, with a function as
the replacement, so `$` is not interpreted. Re-run `check.js` first if any of the files has changed; it fails once the edits are applied.
