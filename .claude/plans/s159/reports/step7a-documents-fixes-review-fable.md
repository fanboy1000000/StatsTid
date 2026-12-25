reviewed-by-model: claude-fable-5-2
verdict: APPROVED-WITH-WARNINGS
reviewed-against-commit: e2143cc4f5d0be62b66f66bec0e5e8c1d607b359
counts: 0 BLOCKER / 1 WARNING / 1 NOTE

All four warnings and notes N1, N3 and N4 are closed, and the two exceptions in ruling 42 are acceptable. One new sentence, the new line 5 of the list, is not true as written. Both checks still pass after the edits (`[ok] law sources`; self-test 0 failures).

- **W1 closed.** The dossier quotes examples 7.11 and 7.12 as AUTH, the lapse question is gone from "ask an expert" in both places, and QUAL-383 now says "up to 0.98 days" with the ordering rule. This matches the guide, p. 76.
- **W2 closed.** Both circular remarks are marked AUTH, and the parental-leave row separates the agreement text (LAW) from the remark (AUTH). The 027-26 row says it covers civil servants.
- **W3 closed for the row, not for the sentence.** KEN-9298-2025 has a row; the download confirms status Valid, dated 25 February 2025, and the title matches. See the warning below for line 5.
- **W4 closed.** `ROADMAP.md` drops the decided item and points to the role table, which does mark the leader question open.
- **N1 closed.** I read the downloads. LOV 1773/2023 § 7 only rewrites § 17 (the Faroe Islands and Greenland), and LBK 335/2024 is the seafarers' employment act. The § 18 sentence is as I read it earlier.
- **N3 and N4 closed.** The pointer in `danish-agreements.md`, the 2028 sentence in the earning dossier, QUAL-380's "can be used … (§ 15)", the QUAL-382 row, the 15907 row in Step 5a and the debt dossier's past tense are all true.
- **QUAL-386.** Its documents side is consistent with the code review, and the row carries an honest "unproven" mark. I did not re-check the code lines; that is the other half.

WARNING: The new line 5 misstates where the check looks, and does not say what ruling 42 says it says
In plain words: The sentence that tells a reader what a green check means names the wrong set of files.
Invariant / Trade-off: Auditability; enforcement that matches its claim.
Location: `docs/references/legal-sources.md:5`; `tools/check_law_sources.py:27-28`; ruling 42.
Concrete case: Line 5 says the script checks "the documents under `docs/`". It scans `docs/references`, `docs/knowledge-base`, `docs/ARCHITECTURE.md`, `docs/SECURITY.md`, `SYSTEM_TARGET.md`, the `.cs` files under `src` and `init.sql`. It does not scan `docs/operations` or `docs/sprints`, so QUAL-255's bare "BEK 606 § 6" passes. Ruling 42 says line 5 "now says what the check does not see" about old `hand` rows and the registers; it names neither.
Fix: Name the scanned places, and add that the registers, `ROADMAP.md`, the frontend, and the age of `hand` rows are outside it.
If we skip it: A reader believes the registers are guarded when they are not.

NOTE: Ruling 42 says "All taken" for SYSTEM_TARGET-adjacent pointers, and the exception is stated correctly: `SYSTEM_TARGET.md:341, 385` still describe the old særlige-feriedage rule with no pointer. That is acceptable as recorded, since QUAL-380 and the list carry it.
