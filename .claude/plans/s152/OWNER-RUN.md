# S152: the test run on the Docker machine

Branch `s152-owner-run`. **The demo database must be made again,** because S152 adds columns. That deletes the demo data on that machine.

## Part 1: the automatic tests (Claude Code on that machine can do all of it)

1. `git fetch`, check out `s152-owner-run`, and run `git log -1`. The commit must be the one the Orchestrator named.
2. `npm --prefix frontend ci`
3. The launch recipe's Step 2 (`.claude/skills/launch-demo-system/SKILL.md`): make the manifest, `down -v`, `up -d --build`, load with `--verify`.
4. Stop any `dev:test`, then run `npm --prefix frontend run test:panel` **twice**, without loading again in between. Both must end with `RESULT: PASS` and 38 of 38.
   The second run shows that the tests can repair the months the first one changed.
5. Save both outputs in `.claude/plans/s152/reports/owner-run.md`, commit on `s152-owner-run` and push. If a test fails, also keep the folder it names.

## Part 2: by hand, about ten minutes

Start test mode (`npm --prefix frontend run dev:test`, http://localhost:3002). The strip at the bottom changes person. Go back one month.

| # | Who | Do this | You should see |
|---|---|---|---|
| 1 | Dorte | Type `7:30` in an hours cell, then leave it | 7,5 |
| 2 | Dorte | Type `7.30`, then leave it | "Skriv 7,30 eller 7:30", and the earlier value is kept |
| 3 | Dorte, then Marianne, then Dorte | Dorte sends the month. Marianne rejects it. Dorte opens "Mine perioder" | The rejected month has "Åbn måneden", which opens it on the month page. No button sends it from the list |
| 4 | Marianne, in two browser tabs | Open the team overview in both. Reject Klaus's month in the first, then approve it in the second without reloading | The second refuses with "måneden er ændret eller behandlet i mellemtiden", and shows the new status |
| 5 | Marianne | Open the panel for one person | Hours, warnings and distribution are there, and the buttons work |
| 6 | Demo admin | Open the pay codes, change one, and look at "fill a gap" | The texts can be understood, and the conflict and gap forms look right |
| 7 | Demo admin | Open an agreement, press "Klon som kladde", change a rate in the copy, and press "Publicer" without saving. Do not publish it for real | It refuses and says why |

For number 4, log in as Marianne in the second tab too if it asks. Write down anything that looks wrong or is hard to understand, also when it works.
