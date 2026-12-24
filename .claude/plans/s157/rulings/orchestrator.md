# S157: the Orchestrator's rulings

1. **Theme:** what is stored stays right. Scope to refine: QUAL-274 (rebuilding Skema's read tables from empty loses what is not yet in the event log), QUAL-325 (two dated rows may cover the same day), QUAL-338 (a save that arrives out of order), QUAL-369 (a debt in a leaver's earlier year shows as 0), QUAL-367 (an organisation's agreement code is unchecked).
2. **Waits for the owner, does not hold the sprint:** TASK-15610 of S156, what a person sees in a month that is not over. If the answer comes before the plan, it joins.
3. **Not in scope:** QUAL-326 to QUAL-329 (checks and documents, the sprint after), role administration, hourly-paid staff, re-hire periods (QUAL-364).
4. **Standing:** reseed, never migrate. Fix-now-or-later is told, not asked. At most five review cycles per lens.
5. (Draft 1) **Save numbers are optional on the server** and always sent by the page: a save without them behaves as today.
6. **The change of `init.sql` is approved** for 15701 as one schema commit: the overlap and date rules, `btree_gist`, and the small tables of Part C.
7. **The register rows 274, 325, 369 and 367 are corrected** when the sprint's requirements are accepted; two new rows: a year-end debt of people still employed (cut to 0 and settled at once), and two services writing to one stream.
8. **Half 2 of Part C is judged in the review:** if either lens finds that its numbering can refuse a right value, it leaves the sprint and half 1 stays.
9. **The owner's question on days owed from an earlier year** is put after the question already open, one at a time. 15706 waits; nothing else does.
