# S158: the Orchestrator's rulings

1. **Theme:** checks that prove what they claim, and documents that match the code. Scope to refine: QUAL-326 (close guard), QUAL-327 (demo data, schema document, vulnerability step), QUAL-328 (tests that check themselves), QUAL-329 (documents that brief agents).
2. **Joins if the owner answers in time:** TASK-15610 (vacation in a month that is not over) and TASK-15706 (days owed from an earlier year). Nothing waits for them.
3. **SYSTEM_TARGET.md is the owner's product specification.** Its changes are proposed as a list of old and new text; nothing there is changed before the owner has seen it.
4. **Weigh against size.** This is governance work in a hobby project. Prefer deleting a test or a sentence to building a new check. A new CI step has to say what it costs in minutes.
5. **Not in scope:** role administration, hourly-paid staff, new product behaviour.
6. **The close guard asks about K's own run, and no longer about master** (draft 1, point 1). It is told to the owner at the close, not asked: the gate gets stricter. The condition that carries it is that K's run tests K together with master; the guard also checks that master is an ancestor of K, or the condition is only assumed.
7. **"No run found for K" blocks; "GitHub cannot be asked" still allows with a note** (point 2, FAIL-009). The waiver is the way out.
8. **The init.sql comment** goes with 15803 (point 4). The register's notes are made at the close (point 3).
9. **Part E waits for the owner** and is put to them after the open question on vacation, one at a time. Nothing waits for it.
