# S152 and S153: the test run on the Docker machine

Branch `s153-owner-run`. It holds both sprints, so this one run covers both. **The demo database must be made again,** because both sprints change the tables. That deletes the demo data on that machine.

## Part 1: the automatic tests (Claude Code on that machine can do all of it)

1. `git fetch`, check out `s153-owner-run`, and run `git log -1`. The commit must be the one the Orchestrator named.
2. `npm --prefix frontend ci`
3. The launch recipe's Step 2 (`.claude/skills/launch-demo-system/SKILL.md`): make the manifest, `down -v`, `up -d --build`, load with `--verify`.
4. Stop any `dev:test`, then run `npm --prefix frontend run test:panel` **twice**, without loading again in between. Both must end with `RESULT: PASS` and 38 of 38.
   The second run shows that the tests can repair the months the first one changed.
5. Save both outputs in `.claude/plans/s153/reports/owner-run.md`, commit on `s153-owner-run` and push. If a test fails, also keep the folder it names.

## Part 2: Sprint 152 by hand, about ten minutes

The table in `.claude/plans/s152/OWNER-RUN.md`, Part 2, as it stands. Start test mode first (`npm --prefix frontend run dev:test`, http://localhost:3002).

## Part 3: Sprint 153, payroll, about fifteen minutes

Exporting and correcting a month has no screen. **Claude Code on that machine makes those calls and tells the owner each answer in plain words.** The owner watches the page Opfølgning as Emil (HR), and reloads it after each step. Where a step names a time (2 and 5), reload again until that time has passed before calling it wrong.

For Claude Code there:

- The payroll service is `http://localhost:5400`, the stand-in payroll `http://localhost:5600`, and its container `statstid-mock-payroll`. What the stand-in has received: `GET http://localhost:5600/api/payroll/received`.
- Log in through `POST http://localhost:5100/api/auth/login` (every password is `password`). `demo_admin` exports; the second GlobalAdmin is `admin01`.
- The calls are `POST /api/payroll/calculate-and-export` and `POST /api/payroll/recalculate`. `tests/StatsTid.Tests.Smoke/PayrollDeliverySmokeTests.cs` shows the body of the first.
- Use an approved month of a person in STYX1. For the transfer, choose a place Emil can still see. If there is none, watch as `demo_admin`, who sees everyone, and write that down.

| # | Do | You should see or be told |
|---|---|---|
| 1 | Look at the tile "Ikke modtaget af løn" before anything is done | 0 sager, and the list says "Alle eksporterede måneder og rettelser er modtaget af løn." |
| 2 | Stop the stand-in payroll (`docker stop statstid-mock-payroll`). Export one approved month | One row: "Måned", and within about half a minute "Løn kunne ikke nås" |
| 3 | Export the same month again | The same export id, and still one row |
| 4 | Record a transfer in the middle of that month, then correct the month as `admin01` | Two rows. The new one is "Rettelse" and says "Venter på at blive sendt" |
| 5 | Start the stand-in again (`docker start statstid-mock-payroll`), if possible within two minutes of stopping it | Both rows are gone within about three minutes. The stand-in has the month first, then the correction. After a longer stop, the wait can be about as long as the stop was |
| 6 | Try to correct one's own month as a GlobalAdmin | Refused: "An employee cannot correct their own month" |
| 7 | Open that month in HR's work list on Opfølgning and read the text | Can it be understood? |

Write down anything that looks wrong or is hard to understand, also when it works. The words on the tile and in the list are new: "Type", "Periode", "Forsøg", "Årsag" and the reasons.
