---
name: launch-demo-system
description: Launch the full StatsTid system (docker-compose backend stack + Vite frontend + demo dataset) for manual UI testing or a demo. Trigger when asked to "start/run/launch the app/system", "bring it up for UI testing", "start a demo", or "let me click around". Produces a running app at http://localhost:3000 with seeded demo logins. This is the verified launch recipe — follow it instead of rediscovering compose/seed mechanics.
---

# Launch the StatsTid system for UI testing

Brings up the backend docker-compose stack, the Vite frontend, and the demo dataset, then hands the user a URL + logins. Verified end-to-end 2026-07-24 (S122). Step 1's schema check was added 2026-12-21 (S151, from the R1 census); the generate command was re-run then, but the stack was not (Docker does not run on that machine). The test panel (Step 3's `dev:test`) and Step 5, the panel's browser tests, were added 2026-12-21 (S151); Step 5's demo-stack half first runs on the owner's other machine.

## Access (what the user gets)
| | |
|---|---|
| **Open the app** | **http://localhost:3000** |
| Backend API | http://localhost:5100 (Vite proxies `/api` → here; see `frontend/vite.config.ts`) |
| Password (ALL users) | `password` |
| **Test mode** (the test panel) | **http://localhost:3002** — `npm --prefix frontend run dev:test` (Step 3). A coloured strip at the bottom shows who you are and switches person in one click; the login page lists the cast below |

**Demo logins — the test panel's cast** (full scale — 5 organisations, ~3,350 users). The source of truth is `frontend/src/testpanel/testpanel-cast.json`; in test mode (http://localhost:3002) the login page lists these people and the strip switches between them. The six named people are in STYX1; `demo_admin` is homed at the root `MINX`. The three employees' months are **guaranteed by the demo loader** in the month before the load date (the "previous month" of the rolling reseed, Step 2):

| Login | Name | Role | Use | Guaranteed month |
|---|---|---|---|---|
| `demo_styx1_1986` | Dorte Bruun | Medarbejder (HK) | Sende en måned | not sent |
| `demo_styx1_0304` | Klaus Christiansen | Medarbejder (AC, part-time 0.849) | Noget at godkende | sent, awaiting the leader |
| `demo_styx1_1424` | Charlotte Schmidt | Medarbejder (HK) | Rette og sende igen | rejected, with a reason |
| `demo_styx1_0025` | Marianne Jensen | Leder (leader of the three) | Godkende og afvise | — |
| `demo_styx1_0001` | Emil Christensen | HR | Opfølgning og opsætning | — |
| `demo_styx1_0285` | Laura Larsen | Lokal admin | Opfølgning og opsætning | — |
| `demo_admin` | Demo Global Admin | Global admin | Opfølgning og opsætning | — |

- *`demo_admin`: since S147 (SEC-053, four-eyes) it cannot approve or reject demo months by hand: the demo loader sends every pending month as `demo_admin`, and whoever sent a month may not decide it. Approve as Marianne (`demo_styx1_0025`) or Emil (`demo_styx1_0001`).*
- A tester's actions change these months (a sent month is no longer "not sent"). The panel's browser tests (Step 5) repair what they need through the app's own routes; a manual tester who needs the guaranteed state back does Step 2.
- Baseline `emp001` / `mgr03` / `admin01` / `ladm01` also work. Outside test mode (plain `dev`, port 3000) the login page lists no one: type the username.

> 📅 **The rolling reseed (Step 2) puts activity in the PREVIOUS (last complete) month** so it never goes stale. Godkend tid / Mine perioder / Årsoversigt default to the *current* month, so switch back one month to see submitted periods. `demo_styx1_0025` is guaranteed a member awaiting approval there every reseed (curated); approvals are unit-scoped, so a leader whose unit has no submissions (e.g. `demo_styx1_0002`) shows an empty list.
>
> ⚠️ `demo_styx1_0005` is a **LocalLeader**, not an employee (an older version of this list mislabeled it). Use the cast's employees (Dorte, Klaus, Charlotte) for a plain-employee persona. There is one scoped `LOCAL_ADMIN` per org (`demo_styx2_0086`, `demo_styx3_0036`, …) for cross-org scope testing.

## Ports (docker-compose.yml)
postgres `5432` · backend-api `5100` · rule-engine `5200` · orchestrator `5300` · payroll `5400` · external `5500` · mock-payroll `5600` · mock-external `5700`. Frontend dev server `3000`.

## Prerequisites
- **Docker Desktop running** (`docker info` succeeds). If not: `Start-Process "C:\Program Files\Docker\Docker\Docker Desktop.exe"` and wait for `docker info`.
- **.NET SDK** (for the demo loader) and **node/npm** (for the frontend; `npm --prefix frontend ci` once after a fresh clone).
- **For Step 5 only — Playwright's browser:** `npm --prefix frontend exec -- playwright install chromium` (once per machine; Step 5's command checks for it and prints this line if it is missing).
- **:5432 must be free.** The demo stack holds `5432`; it CANNOT coexist with the `:5432`-coupled fixed-port Regression tests (FAIL-002). If a compose Postgres is already up for tests, `down` it first.

## Step 1 — is the demo already loaded? (avoid an unnecessary wipe)
The rich demo SQL overlay only runs on a **fresh** Postgres volume (it's a `docker-entrypoint-initdb.d` script, runs once at init), but the `docker_postgres_data` volume PERSISTS across `down` (only `down -v` wipes it). So first check whether the current volume already has the demo:

```bash
# bring the stack up on the existing volume (non-destructive)
docker compose -f docker/docker-compose.yml up -d --build
# wait for health, then:
docker exec -i statstid-postgres psql -U statstid -d statstid -t \
  -c "SELECT count(*) FROM users WHERE user_id LIKE 'demo\_%';"
# is the volume's schema current? init.sql runs only when the volume is created, so an older volume keeps an old schema
docker exec -i statstid-postgres psql -U statstid -d statstid -t \
  -c "SELECT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name = 'approval_periods' AND column_name = 'version');"
```
- **The schema check prints `f`** → the volume was created before S152 changed `init.sql` (S152 added the approval month's `version` and other columns), and the new services fail against it. Do **Step 2** (wipe and reseed) whatever the user count says ("reseed, don't migrate"). After any later `init.sql` change, swap in a table or column that change adds.
- **> 3000 and the schema check prints `t`** → the demo is already loaded. Skip to **Step 3** (start the frontend). Done.
- **0** (only the 19-user baseline) → the demo is NOT loaded. Do **Step 2** (fresh reseed).

## Step 2 — fresh demo reseed (only if Step 1 shows 0 demo users, or you want a clean deterministic demo)
This WIPES the local Postgres volume (`down -v`). The data is fully regenerable (baseline from init.sql, demo from the deterministic loader), and this is the designed path ("demo regenerates on `down -v` + load").

```bash
# (a) generate a ROLLING manifest to a gitignored scratch path so the seeded activity lands in the
#     PREVIOUS (last complete) month instead of the pinned May 2026 — the committed structural SQL
#     (docker/postgres/99-demo-seed.sql) stays pinned + mounted; only the loaded manifest rolls.
#     (The user set / ids / active-leaver split are reference-date-independent, so this is consistent.)
mkdir -p tools/StatsTid.DemoSeed/.local
dotnet run --project tools/StatsTid.DemoSeed -- generate --scale full --reference-date rolling \
  --out tools/StatsTid.DemoSeed/.local/seed.sql \
  --manifest tools/StatsTid.DemoSeed/.local/demo-manifest.rolling.json
# (b) wipe + fresh up WITH the demo overlay (fresh init → init.sql then the demo SQL):
docker compose -f docker/docker-compose.yml -f docker/docker-compose.demo.yml down -v
docker compose -f docker/docker-compose.yml -f docker/docker-compose.demo.yml up -d --build
# (c) wait until all services are healthy:
until [ "$(docker compose -f docker/docker-compose.yml -f docker/docker-compose.demo.yml ps \
  --format '{{.Status}}' | grep -c healthy)" -ge 8 ]; do sleep 5; done
# (d) run the API loader against the ROLLING manifest (trees, unit spines, roles, activity):
dotnet run --project tools/StatsTid.DemoSeed -- load --scale full \
  --manifest tools/StatsTid.DemoSeed/.local/demo-manifest.rolling.json \
  --base-url http://localhost:5100 --verify
```
For the pinned/committed dataset instead (activity in May 2026, byte-reproducible), drop `--reference-date rolling` and the scratch `--out`/`--manifest` and use the committed defaults. Use `--scale smoke` everywhere for a tiny ~30-user end-to-end instead of the full ~3,350.

**KNOWN-BENIGN verify exit 5:** `--verify` prints `VERIFICATION FAILED` and exits 5 on ONE check — `demo_admin` is homed at the MAO root `MINX` (org_type MAO), not an Organisation. That is correct for a global admin and does not affect the app. Every other check passes (org-trees single-rooted, unit counts exact, roles/homing clean). Treat a lone `demo_users_off_org=1` (== demo_admin) as green. **Do NOT pipe the loader through `tail`** — it masks the real exit code AND truncates the failing check line if a genuine failure occurs.

## Step 3 — start the frontend
```bash
npm --prefix frontend run dev        # → http://localhost:3000  (Vite; proxies /api to :5100)
npm --prefix frontend run dev:test   # → http://localhost:3002  test mode: the test panel (strip + cast list); localhost only
```
Run it detached/backgrounded so it keeps serving; hot-reload is live for FE edits.

## Step 4 — drive it (confirm it actually works)
```bash
curl -s -o /dev/null -w "%{http_code}\n" http://localhost:3000/                       # 200 = frontend serves
curl -s -X POST http://localhost:5100/api/auth/login -H 'Content-Type: application/json' \
  -d '{"username":"demo_admin","password":"password"}' -w "\n%{http_code}\n"           # 200 + a JWT = backend+DB-auth+demo data OK
curl -s -X POST http://localhost:3000/api/auth/login -H 'Content-Type: application/json' \
  -d '{"username":"emp001","password":"password"}' -o /dev/null -w "%{http_code}\n"     # 200 = the Vite proxy path works
```
A JWT with real claims (role/org/scopes) proves the full chain (frontend serve → proxy → backend → DB auth → demo data). For a visual check, drive a browser (the repo has Playwright) to a logged-in screenshot.

## Step 5 — the panel's browser tests (the owner's other machine; recorded at each close that touches the panel or login)
**Where and when.** Docker runs only on the owner's other machine, so this step runs there. It is the evidence the sprint log records as "Test Verified — run by the owner on the other machine, not by CI", at each sprint close that touches the test panel or the login (r11, "Recording"). The run must be on the commit the close's Step 7a reviews name as reviewed; the Orchestrator pushes that commit to a branch for the run.

1. Fetch and check out the branch the Orchestrator names. **Rebuild the stack at that commit**: Step 1's `up -d --build` (the printed commit vouches for the frontend; only a rebuild makes the backend containers the same commit). The first time, or when the command says "reload", do Step 2 (it writes the manifest the command reads).
2. Stop any `dev:test` (Step 3). Then, from the repository root:
   ```bash
   npm --prefix frontend run test:panel
   ```
   It checks Docker, the .NET SDK, the node packages and Playwright's browser first and names anything missing with the command that installs it; reads the guaranteed month from `tools/StatsTid.DemoSeed/.local/demo-manifest.rolling.json`; checks Dorte's, Klaus's and Charlotte's months in the database (read only); runs the demo-stack journeys (AC-1, AC-1b, AC-2) and the own-answers tests (AC-2, AC-3; the test plays the server itself); and prints the commit, whether the working folder is clean, the start and finish time, the counts per criterion, the number of tab-lock handovers, and `RESULT: PASS` or `FAIL`. It never retries a test. The own-answers part takes about 1.5 minutes; the demo-stack journeys a few minutes more.
3. **Send the whole output back.** For any failure, also the folder `frontend/test-results/testpanel/…` it names (the trace).

- **"Reload"** in its messages means Step 2, and is needed only when the start state is gone for good: the manifest is missing or does not match, the three people's months are not in the database, or a month has gone to pay. A stack that is not up is Step 1, not a reload. A re-run needs no reload.
- **Without Docker** (this machine): `npm --prefix frontend run test:panel -- --own-answers-only` runs the own-answers half alone; the full command stops before any test and names Docker.

## Teardown
```bash
docker compose -f docker/docker-compose.yml -f docker/docker-compose.demo.yml down      # stop, KEEP the demo data
docker compose -f docker/docker-compose.yml -f docker/docker-compose.demo.yml down -v   # stop + WIPE (next up reseeds)
```
Always `down` the demo stack before running the `:5432`-coupled fixed-port Regression suites (FAIL-002).
