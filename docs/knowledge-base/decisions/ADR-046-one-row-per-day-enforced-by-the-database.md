# ADR-046 — One day has one answer, and the database enforces it

| Field | Value |
|-------|-------|
| **Status** | **accepted** in S157 (2026-12-24). An Orchestrator decision under the invariant model; told to the owner, not asked |
| **Sprint** | S157, TASK-15701 and TASK-15708 |
| **Supersedes / amends** | None. Adds the guard behind ADR-018 D8 (a period ends the day before its end date) and ADR-020's dated rows |
| **Domains** | Data Model, Infrastructure, Backend, Payroll |
| **Tags** | dated-rows, overlap, exclusion-constraint, btree-gist, 23P01, 409, reseed |
| **Evidence** | `docker/postgres/init.sql` (last segment); `DatedRowRulesTests`, `DatedRowWriterTests`, `DatedRowOverlapAnswerTests`; plan K6 and K7, rulings 62, 63, 83 and 97 in `.claude/plans/s157/` |

## The decision, in one sentence

**For the eleven tables whose rows hold for a period, the database refuses two rows that cover the same day for the same
key, and a row that ends before it starts.**

## Why, in plain words

Payroll asks "which agreement did this person have on 14 March?" and needs exactly one answer. Until S157 only our own
code made sure of that. The code is careful, but the tables have several writers: screens, imports and start-up seeders.
One mistake in one of them would have stored two answers, and which one payroll read was left to chance.

## D1 — Two rules per table

- `{table}_end_not_before_start`: the end is not before the start. Equal dates are allowed: such a row covers no days.
  Our code writes one when a value is replaced on the day it began.
- `{table}_no_overlap`: two rows with the same key share no day. The end date is not part of the period, so one row may
  end on the day the next begins.

`customary_days` has one rule for single days and one for yearly days, and keeps the check it had. It and
`employee_hr_facts` count active rows only. The tables and their keys stand in `docs/generated/db-schema.md`.

**Binding:** a new table with periods that are read by date gets both rules when it is created, and joins
`DatedRowRulesTests`.

## D2 — The rules are a safety net, not the explanation

Each screen still checks first and says in its own words what is wrong. If two people save at the same moment and the
database has to refuse, `DatedRowOverlapMiddleware` turns its error (`23P01`) into one shared 409, inside the audit
logger so that the refusal is logged as a 409.

**Binding for code that runs** (services, imports, start-up seeders): it does not write these tables with
`ON CONFLICT DO NOTHING` without naming the conflict. The bare form also swallows an overlap, so a row can go missing
without an error. `EntitlementConfigSeeder` still uses it. So do the seed inserts in `init.sql` and the demo data, which
fill empty tables: a new seed row that overlaps another is then dropped in silence (QUAL-377).

## D3 — Existing databases are rebuilt, not repaired

The rules are added when the database starts from `init.sql`. A database that already holds an overlap cannot take them.
There is no real data, so such a database is built again from scratch (owner ruling: reseed, do not migrate). **Before
real data** this needs a check that lists overlaps and a person who decides each one.

## Given up

- A writer that closes the old row *after* it adds the new one is refused, even inside one transaction. Close first.
- The rules need PostgreSQL's `btree_gist` extension, which the database image has.
