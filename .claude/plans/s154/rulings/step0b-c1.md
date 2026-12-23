# S154, Step 0b cycle 1: the Orchestrator's rulings

2026-12-23, on `bc8ce949`. Codex APPROVED-WITH-WARNINGS (6 warnings, 1 note); Fable APPROVED-WITH-WARNINGS (2 warnings, 10 notes). No blocker. Every warning is accepted and carried into draft 2 of the plan.

| # | Finding | Ruling |
|---|---|---|
| 1 | K6 leaves the shared page interface open (Codex) | Accepted: exported names, types and who owns busy and error are written out |
| 2 | The audit guard could be read as 14 known places (Codex) | Accepted: it searches all of `src`; two more deliberate errors |
| 3 | Two renames "at once" may not overlap (both) | Accepted: a held row lock forces it |
| 4 | The losing send may lose too early (Codex) | Accepted: the test sees the send waiting in `pg_stat_activity` before it commits; one more deliberate error |
| 5 | A send without a body has no test (Codex) | Accepted |
| 6 | `to=9999-12-31` crashes the filter (Codex) | Accepted: dates outside 2000 to 2100 answer 400 |
| 7 | A server timeout may be logged as "the client gave up" (Fable) | Accepted: a case and a deliberate error |
| 8 | A project's audit row filed under the actor's organisation (Fable) | Accepted: the actor in that case belongs elsewhere; a deliberate error |
| 9 | CI-1's table misses the tests 15405-T turns red (Fable) | Accepted: two rows |
| 10 | The largest test task starts last (Fable) | Accepted: 15405-T starts in the first four, 15402-T takes the next free place |
| 11 | A-25 is not stated; A-22 cannot tell the Danish day from UTC (Fable) | Accepted |
| 12 | 400 and 409 bodies, the type name, `manifest_id` on a crash line (Fable) | Accepted: `{ error }`; the short name; kept |
| 13 | The cost of days that cannot be accepted; no event left in B-6; the collation's name; a closed port; the HRP register; 15412-T's files exist (Fable) | Accepted |
| 14 | Codex could not see some files (note) | Fable checked them against the code |
