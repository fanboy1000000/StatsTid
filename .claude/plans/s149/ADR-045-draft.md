# ADR-045 draft (S149 O-5), for the Orchestrator

*Planning Drafter (Opus 5.5), 2026-11-30, from the repository at `cd00b491`. This file has three parts:*
1. *the ADR text, to be saved as `docs/knowledge-base/decisions/ADR-045-dotnet-10-platform-and-refresh-proof-standard.md`
   (proposed name; the house style puts the topic first, as in `ADR-041-copenhagen-business-day.md` and
   `ADR-044-rest-period-model.md`);*
2. *its row for `docs/knowledge-base/INDEX.md`, in the format of the ADR-043 and ADR-044 rows;*
3. *the source table: every factual claim in the ADR → where it was read.*

*Markers the Orchestrator resolves before saving: **[NEEDS A RULING: …]** (one, in D5) and **[UNVERIFIED: …]** (one, in
D4; a placeholder for C-2's run id, which does not exist yet). The ADR assumes that O-7's ROADMAP lines (one per
hold-back) land in the same close commit; at `cd00b491` they are not yet written.*

---

## Part 1 — the ADR text

# ADR-045 — The platform is .NET 10, and a dependency refresh proves it changed nothing

| Field | Value |
|-------|-------|
| **Status** | **accepted** at S149's close ([date, C-4]). It writes down decisions already made: the platform by owner ruling **Q2 = (a) ".NET 10"** (2026-11-27); the version rule and the hold-backs in the refinement (r2) and the plan; the proof standard in the FINAL plan (Step 0b READY on both lenses, 2026-11-27), made a standing rule by the plan's item O-5; the `Program` rule by the W3 ruling R-1 (plan "final + 5", 2026-11-29). The runtime move merged as `c70c81a8`, CI-verified at CI-W3, run `46285840828` |
| **Sprint** | S149 |
| **Supersedes / amends** | No ADR. The platform of record was `docs/ARCHITECTURE.md:12-18` and `:173` (".NET 8", "C# 12"), updated with this ADR |
| **Domains** | Infrastructure, Backend, Security, Test, CI/CD, Frontend |
| **Tags** | platform, dotnet-10, lts, dependency-refresh, version-rule, hold-backs, dependabot, golden-pins, frozen-pins, no-behaviour-change, evidence-runs, program-visibility, source-generator, warning-baseline |
| **Evidence** | The refinement `.claude/refinements/REFINEMENT-s149-dependency-refresh.md` (r2: the version rule `:61-65`, Q2 `:170-181`); the plan `.claude/plans/PLAN-s149.md` (FINAL with "final + 1" … "final + 7": the waves `:71-101`, the hold-backs `:203-217`, the proof design `:221-321`, FROZEN-CHECK `:514-524`, Block W4 `:651-667`, O-5 `:928`); `docs/sprints/SPRINT-149.md` ("Wave 0", "Wave 3", "CI-W3", "Wave 5"); the W3 rulings `.claude/reviews/S149-W3-stack-5a-rulings-c1.md` and the TASK-14909 report. Code cited at `cd00b491` |

*How to read the labels.* **Q2, NR-3, OR-F6, OR-F7** are owner rulings; **R-n** the Orchestrator's rulings on a review.
**W0 … W5** are S149's waves, **CI-Wn** a wave's CI evidence run, **C-2** the CI run on the close candidate. **G-1 … G-5**
and **L-1 … L-13** are the "nothing changed" pins. **A0** is the commit CI-W0 ran green on, from which the wave-0 pins
are frozen.

## The decision, in one sentence

**StatsTid runs on .NET 10, the long-term-support release, and every future dependency refresh or platform move proves
it changed nothing the way S149 did: today's behaviour written down first, one thing moved at a time with the runtime
last, one CI run read per wave, and no frozen pin ever "fixed" by changing its expected value.** Two smaller rules travel
with it: how a version is chosen or held back (D2, D3), and why only one `Program` class is public (D5).

## Why, in plain words

Support for .NET 8 ended on 10 November 2026. Dependabot, GitHub's update robot, had opened 34 proposals on 24 May 2026
and then nothing for six months, because its open-proposal limits were full; some could not even merge alone (the .NET
10 images came as 14). The owner asked for everything at once: "Lets do all the updates now". The hard part was proof.
Most tests compute their expected value with the code they check, so they move with it. Payroll recognises a repeated
export by a SHA-256 hash of its contents; if .NET 10 wrote those contents differently, every test would stay green and
payroll would later refuse an identical re-export as a conflict.

## D1 — The platform: .NET 10 (owner Q2)

**Why not .NET 11.** .NET 10 is the long-term-support release (November 2025), with a year of ecosystem behind it; its
SDK was installed and Dependabot proposed it. .NET 11 (10 November 2026) is supported to the same day, 14 November 2028,
because Microsoft lengthened short-term support to 24 months in 2025. It buys newness, not support time, and in its
first weeks some libraries had not caught up. Moving from 10 to 11 later is one step.

**What moved with it.**
- `global.json`: `10.0.100` with `rollForward: latestFeature`, so a build takes the newest installed 10.0 SDK and never
  rolls on to 11. Local builds and CI both resolved 10.0.404 (the 10.0.4xx SDK was installed locally first, NR-3).
- All 16 projects target `net10.0`. None sets a language version, so the compiler's default is C# 14.
- The 7 Dockerfiles build on `mcr.microsoft.com/dotnet/sdk:10.0` and run on `…/aspnet:10.0`: **Debian 12 → Ubuntu
  24.04**. CI-W3 saw Ubuntu 24.04, `curl` and the `Europe/Copenhagen` zone file in every .NET container, and `LANG` unset.
- CI's `setup-dotnet` installs `10.0.x`.
- The framework-tied packages are at 10.0.15: JwtBearer (`StatsTid.Auth`, the Unit tests), Mvc.Testing and
  Logging.Abstractions (the Regression tests). IdentityModel 8, which JwtBearer 10 requires, moved ahead in its own wave
  (8.23.0, explicit references in `StatsTid.Auth`).

**The result.** 0 errors; every suite at its .NET 8 count (Unit 1864, DemoSeed 180, Regression 3009, Smoke 10, e2e 7);
the API description generated on .NET 10 byte-identical to the committed one; JwtBearer's login-deciding handler the
same file at 10.0.15 as at 8.0.34.

**Given up:** .NET 11's newness. **Binding until the next platform move;** revisit at the .NET 11 move, and no later
than .NET 10's end of support on 14 November 2028.

## D2 — The version rule

*Plain words:* what "current" means, the same way every time. **Binding on every future dependency refresh or platform
move.**
1. Each package goes to its **newest version that works with the rest**.
2. **Framework-tied packages follow the runtime's major** (today JwtBearer, Mvc.Testing and Logging.Abstractions).
3. **No major version less than about eight weeks old where an older, supported major exists**: early majors carry more
   risk while the libraries around them catch up. The runtime's major is the owner's call and can override this.
4. **No version a tool we depend on cannot handle**, however new (TypeScript 6, while the API type generator supports
   only 5).
5. **Every hold-back is recorded** with its reason: in the sprint log, as a ROADMAP backlog line, and as an `ignore`
   rule in `.github/dependabot.yml` wherever Dependabot can see the package (D3).

*It protects against* drifting into a version nothing else supports, and against a deliberately held version being
proposed every week until it fills Dependabot's limit again, which is how Dependabot went silent the first time.

## D3 — Hold-backs

**The mechanism (binding).** A hold-back is a recorded choice with a reason and a revisit trigger, which is an event or
a date, never a sprint number. Where Dependabot manages the package, an `ignore` rule stops the proposal; where it
cannot see the version, the ROADMAP line is the record. `dependabot.yml` also groups each ecosystem into one
minor-and-patch proposal and one major proposal, so packages that must move together arrive together.

**The list at S149's close.** Not binding: it lives on in `dependabot.yml` and the ROADMAP. A date is the earliest
re-look, not a deadline.

| Held back | Why | Revisit | Enforced by |
|---|---|---|---|
| .NET 11 framework packages (`Microsoft.AspNetCore.*`, `Microsoft.Extensions.*` ≥ 11) | Owner Q2 | the .NET 11 move | nuget `ignore` rules |
| .NET 11 images (`dotnet/sdk`, `dotnet/aspnet` ≥ 11.0) | Owner Q2 | the .NET 11 move | docker `ignore` rules |
| Npgsql 11 | Young major (2026-11-20), .NET 10+ only; 10.x was patched the same day | from 2027-01-15 | nuget `ignore` rule |
| Swashbuckle 11 | Young major (2026-11-10), ASP.NET Core 11 era; its Microsoft.OpenApi 3.x means a second rewrite of our OpenAPI filter | from 2027-01-05, or with .NET 11 | nuget `ignore` rule |
| jsdom 31 | Young major (2026-11-05) | from 2026-12-31 | npm `ignore` rule |
| @testing-library/jest-dom 8 | Young major (2026-11-19) | from 2027-01-14 | npm `ignore` rule |
| TypeScript 6 and 7 | Tool support: openapi-typescript supports TypeScript 5 only; typescript-eslint supports below 6.1 | when openapi-typescript supports 6+, and typescript-eslint's range allows it | npm `ignore` rule |
| @types/node 25+ | Follows Node 24, the local version | with the Node 26 move | npm `ignore` rule |
| Node 26 in CI | Matches the local Node 24 | when the local Node moves | **ROADMAP line only**: `setup-node`'s version is not a field Dependabot manages |
| PostgreSQL 17/18 | A database major is a behaviour change | its own planned change | **ROADMAP line only**: compose files are not scanned |
| The .NET SDK in `global.json` | — | — | **nothing needed**: no `dotnet-sdk` ecosystem is configured, and `latestFeature` cannot roll to 11 |

## D4 — The proof standard for a refresh that must change nothing

*Scope.* A refresh moves dependency versions while changing nothing the product does: no pay figure, seeded row, API
contract, stored hash or access decision. A platform move (the runtime, the base images) is one. So is a library major
on a surface the frozen pins guard (stored bytes, login, data access, the API contract), however it arrives, a grouped
Dependabot proposal included. **Binding on every future dependency refresh or platform move.** How the weekly
minor-and-patch proposals are triaged is not decided here (OR-F7); either way, the frozen pins run in every CI run and
rule 5 holds for them.

**1. Write down today's behaviour first, on the old runtime.** Capture the current output as literal expected values,
commit them, and see them green in CI before anything moves. Show that each new pin can fail, by one named change to the
code it guards: a pin that cannot go red proves nothing. *Guards against* the self-computed test (the payroll hash
above), and a looser login check that every "valid token" test would still pass; so the login pins include the
refusals (wrong issuer, audience or key; expired; unsigned). *S149:* G-1 … G-5 pinned the stored JSON of all 113 event
types, the payroll manifest and its hash, the proof digests, the month's frozen inputs and two hashed ids; L-1 … L-13
pinned the login path through the real middleware (L-11, the password library). CI-W0 `45997941910` ran them green, and
its commit `719e7996` became A0. Nothing moved before that.

**2. One concern per task, one cause per wave.** A task does one thing: one library family, one set of pins, or the
runtime flip. *Guards against* a failure with two possible causes. *S149:* the login library (W1), the other libraries
one per task (W2), the runtime (W3), the frontend (W4), Dependabot (W5); the runtime wave's only fallout (D5) had one
cause.

**3. The runtime last.** Library majors that still support the old runtime move first, on it; a library the new runtime
requires moves alone, before it. *Guards against* reading a library's change as the runtime's. *S149:* JwtBearer 10
requires IdentityModel 8, so IdentityModel moved alone in W1 on .NET 8; the database driver, the API-description
generator, the test tools and the password library in W2; .NET 10 in W3, after CI-W2 was green.

**4. One CI evidence run per wave, read by name.** After each wave (the frontend's on its own branch, rule 6), the full
CI runs on a base that holds that wave on top of waves already seen green, and is read from the test-result files by
name (every Docker test executed, the wave's pins passed), not by the job's colour. A run not green on its reading list
means a reviewed fix and a re-run. *Guards against* the development machine's lack of Docker (the database, smoke and
browser tests run only in CI), and a green job hiding a test that never ran. *S149:* CI-W0 `45997941910`, CI-W1
`46037401544`, CI-W2 `46269829410`, CI-W3 `46285840828`; CI-W4 `46270971829` found a flaky browser journey, traced to a
pre-existing bug and fixed (TASK-14920), and CI-W4b `46284902760` was green; `46269727655` was red by design, proving a
wave-2 pin cannot pass on zero. A run costs about 1 h 21 min of Regression on .NET 10.

**5. Frozen pins are never re-pinned.** No task edits a frozen pin's file. A frozen pin that goes red is a defect in the
upgrade, fixed in the product or the upgrade, never by changing the expected value. FROZEN-CHECK makes "unedited"
mechanical at every gate: whole-file diffs against the freeze commits, and an exact match of the one line that imports
the golden data. **The frozen files name no runtime version:** they say "the pre-refresh runtime" and cite this ADR,
because they outlive the move and can never be edited, while the runtime wave's check must find no ".NET 8" anywhere.
*Guards against* erasing the proof at exactly the moment it is needed. *S149:* the wave-0 pins (frozen from A0) and the
older ones (PIN-1's goldens, the committed demo seed, `SegmentSerializationParityTests`, `GoldenLegacyPinTests`, frozen
from `df582c20`) were unedited and green at CI-W0 through CI-W3; FROZEN-CHECK was clean at the W3 and W4 gates.

**6. The frontend on its own branch, joined when both halves are green.** It is built on one branch from A0, never takes
master, and gets its own evidence run (the old backend with the new frontend); it merges only when its run and the
runtime wave's run are both green. *Guards against* each half's evidence carrying the other's causes; the browser tests,
the one suite that sees both halves, are read where they meet. *S149:* CI-W4's flaky journey was fixed on `s149/w4`
without touching master; the branch merged as `2d89559c` after CI-W3 and CI-W4b were green; both halves first ran
together in the browser at C-2, run [UNVERIFIED: C-2 run id; C-2 has not run at `cd00b491`].

## D5 — Only Backend.Api's `Program` is public

*Plain words.* A service written as "top-level statements" has no class in its file; the compiler wraps the code in a
class it names `Program`. The tests start the Backend in memory through `WebApplicationFactory<Program>`, which works
only while `Program` means one class: on .NET 8, the Backend's, the only public one. ASP.NET Core 10 adds a code
generator, `PublicProgramSourceGenerator`, that makes every compiler-made `Program` public unless the project declares
the class itself, so the first .NET 10 build of the Regression tests failed with **142 × CS0433** ("the type exists in
both …").

**The rule (binding on every host and tool, present and future).**
- **Only `StatsTid.Backend.Api`'s `Program` is public,** declared explicitly (`public partial class Program { }`), so the
  tests' anchor does not depend on the generator.
- **Every other project with top-level statements, including a new host and the tools, declares
  `internal partial class Program { }`,** with the comment that cites this ADR. Seven do: the External, Payroll,
  Orchestrator and Rule Engine services, the two mock services, and `tools/ProjectionBackfill`, a console tool that gets
  the generator through Infrastructure's ASP.NET Core framework reference.
- **[NEEDS A RULING: `tools/StatsTid.DemoSeed` has top-level statements and no declaration. Its `Program` is internal
  because no ASP.NET Core reference reaches it, not because it follows this rule. Either add the one line, or narrow the
  rule to "every project the generator reaches". See the drafter's report.]**

**Why one line is enough.** The generator acts only on a compiler-made `Program` with a single declaration
(dotnet/aspnetcore v10.0.15, `PublicTopLevelProgramGenerator.cs:26-38`); a second, partial declaration switches it off,
and the generator's own test pins exactly `internal partial class Program { }` producing no output
(`PublicTopLevelProgramGeneratorTests.cs:78-94`). No build setting turns it off. With the lines, every `Program` is back
at its .NET 8 visibility. A future generator that ignored the line would emit `public partial class Program` beside the
project's `internal partial class Program`: a compile error (CS0262), so loud, not silent.

**Pinned, and only recorded.** The Regression tests reference the four other `src` services, so if one of their
`Program` classes turned public, the test build would fail with CS0433 again. The lines in the two mock services and
`ProjectionBackfill` have no pin: no test project references those assemblies, nothing consumes their `Program`, and
deleting a line would change nothing anyone can observe. That is recorded here, not pinned.

## Consequences

- **An `async` method without `await` no longer fails the build.** The .NET 10 compiler dropped warning CS1998; its check
  moved to the analyzers IDE0390 and IDE0391, which report only when enabled, and StatsTid does not enable them.
  Production treats warnings as errors, so a small safety net is gone. The warning baseline is **146** (CA2100 114,
  xUnit2031 21, xUnit1031 4, xUnit2029 2, xUnit2013 2, xUnit2030 1, CS0618 1, CS0108 1), the .NET 8 table without
  CS1998's four. Enabling the analyzers is a ROADMAP option, not done here because it would add diagnostics to a
  refresh that must change nothing.
- **"Nothing changed" had four named exceptions, each found by a pin or a review and ruled, none silent:** a login
  token's claim *names* are matched case-sensitively (IdentityModel 8; every lookup in `src` already uses the exact
  name); a refused token's 401 no longer repeats the token's audience (the refusal is identical); the API description's
  `openapi` version field (the new OpenAPI library writes its own 3.0.x patch) and a new document-level tag list
  (metadata only; the frontend types are identical); React 19 holds the empty page placeholder for about 0.3 s on a
  page's first visit (owner ruling OR-F6, accepted with a follow-up).
- **The images** set no locale, so the services format numbers in the invariant culture. CI did not print ICU 74; the
  suites that pin number and date text pass on the new images. Two inspected runtime changes showed no case: .NET 10's
  default `HttpClient` handler and `BackgroundService` start-up scheduling.
- **The cost of the standard:** a full CI run per wave, plus re-runs; S149 needed seven before its close candidate.

## What this ADR does not decide

- **xunit v3** (lifecycle changes across about 5,000 tests), **PostgreSQL 17/18** (a behaviour change; StatsTid stays on
  16) and **ASP.NET Core 10's built-in OpenAPI generator** (Swashbuckle stays): each has a ROADMAP line.
- **Enabling IDE0390/IDE0391** (above).
- **Repository-level dependency hygiene** (an `npm audit` CI step, a sprint-opening "merge or close Dependabot
  proposals" line, GitHub's Dependabot alerts): deferred until the project moves toward production (OR-F7, 2026-11-30),
  and with it how the weekly proposals are triaged.
- **The rest of the ROADMAP's dependency item:** a generated inventory, the remaining vulnerability checks, central
  package management.

## Alternatives not chosen

- **.NET 11** (Q2's option (b)): the same end of support, less ecosystem, and a new SDK to install.
- **A small batch now and .NET 10 later** (the Orchestrator's first recommendation): the owner chose "all now".
- **Everything at once, or the runtime first:** a failure would have several possible causes.
- **Re-capturing the goldens on .NET 10:** it would erase the proof.
- **For the `Program` clash, an `extern alias` in the tests:** it leaves seven `Program` classes public, itself a change
  from .NET 8. **A build switch to disable the generator:** none exists.
- **The frontend on master between the backend waves:** W1–W3's evidence would no longer be backend-only.

## References

- Sources: the Evidence row above.
- Code: `global.json`; the 16 `*.csproj`; the 7 `Dockerfile`s; `.github/workflows/ci.yml`; `.github/dependabot.yml`;
  the eight `Program.cs` files that declare `Program`; the frozen pins under `tests/StatsTid.Tests.Unit/Serialization/Goldens/`,
  `tests/StatsTid.Tests.Regression/Security/TokenPathPinTests.cs` and `tests/StatsTid.Tests.Unit/Security/PasswordHashPinTests.cs`.
- KB: DEP-003 and ADR-005 (the event bytes G-1 pins); ADR-034 D1 (the content hash G-2 pins); ADR-007 and FAIL-001
  (the login path the L-pins guard).

## Revision history

- **[date] (S149 C-1, O-5).** Drafted by the Planning Drafter (Opus 5.5) from the refinement, the plan, the sprint log,
  the W3 rulings and the code at `cd00b491`; applied by the Orchestrator. It records rulings already made. What it adds
  is that S149's proof design becomes the standing standard (D4), as the plan's O-5 directs.

---

## Part 2 — the INDEX row

For `docs/knowledge-base/INDEX.md`, after the ADR-044 row (`:52`):

```
| [ADR-045](decisions/ADR-045-dotnet-10-platform-and-refresh-proof-standard.md) | **The platform is .NET 10, and a dependency refresh proves it changed nothing.** Microsoft ended .NET 8 support on 10 Nov 2026. **D1** .NET 10, the long-term-support release (owner Q2, 2026-11-27), not .NET 11, which ends the same day (14 Nov 2028) and buys newness, not support time: `global.json` `10.0.100` + `latestFeature`, 16 projects `net10.0`, 7 images `sdk:10.0`/`aspnet:10.0` (Debian 12 → Ubuntu 24.04), CI `10.0.x`, framework-tied packages 10.0.15. **D2** the version rule: the newest that works with the rest; framework-tied packages follow the runtime; no major younger than about eight weeks where an older supported major exists; none a tool we depend on cannot handle; every hold-back recorded. **D3** a hold-back carries a reason and a revisit trigger (an event or a date), a ROADMAP line and, where Dependabot sees the package, an `ignore` rule (eight today; Node 26 and PostgreSQL 17/18 are ROADMAP-only); the current list is not binding. **D4** the proof standard, binding on every refresh or platform move: today's behaviour pinned first on the old runtime (literal goldens, login pins, each shown able to fail); one concern per task; the runtime last; one CI evidence run per wave, read by name; frozen pins never re-pinned (FROZEN-CHECK; frozen files name no runtime version); the frontend on its own branch, merged when both halves are green. **D5** only Backend.Api's `Program` is public; every other top-level-statements project declares `internal partial class Program { }`, because ASP.NET Core 10's `PublicProgramSourceGenerator` otherwise makes it public (142 × CS0433 in the tests); a generator that ignored the line would fail with CS0262. Given up: CS1998 no longer fails the build (baseline 146). Not decided: xunit v3, PostgreSQL 17/18, ASP.NET Core 10's built-in OpenAPI generator, OR-F7's repository hygiene | accepted — [date] (S149 close); platform owner-ruled 2026-11-27 (Q2); CI-verified at CI-W3, run `46285840828` | S149 | Infrastructure, Backend, Security, Test, CI/CD, Frontend | platform, dotnet-10, lts, dependency-refresh, version-rule, hold-backs, dependabot, golden-pins, frozen-pins, no-behaviour-change, evidence-runs, program-visibility, source-generator, warning-baseline |
```

---

## Part 3 — the source table

*Every factual claim in Part 1, in order, with where it was read. "Plan" = `.claude/plans/PLAN-s149.md`; "REF" = the
refinement; "Log" = `docs/sprints/SPRINT-149.md`; "R-n (W3)" = `.claude/reviews/S149-W3-stack-5a-rulings-c1.md`;
"Fable W3" = `.claude/reviews/S149-W3-stack-5a-reviewer-c1.md`; "Codex W3" = `…-5a-codex-c1.raw.md`; "14909" =
`.claude/reviews/S149-TASK-14909-report.md`. "D4.n" = D4's rule n. Code and line numbers at `cd00b491`.*

| # | Section | Claim | Source |
|---|---|---|---|
| 1 | Status | Q2 = (a) ".NET 10", 2026-11-27 | REF:170; Plan:11 |
| 2 | Status | refinement r2 READY 2026-11-27 | Plan:16; REF:247-248 |
| 3 | Status | plan FINAL, Step 0b READY on both lenses 2026-11-27 | Plan:3-9 |
| 4 | Status | O-5 asks for the ADR, incl. the proof standard and event-term binding | Plan:928 |
| 5 | Status | R-1 → plan "final + 5", 2026-11-29 | Plan:1169; R-1 (W3) :22-30 |
| 6 | Status | W3 merged `c70c81a8`; CI-W3 run `46285840828` | Log:1281, :1336; `git log -1 c70c81a8` |
| 7 | Supersedes | no ADR names .NET 8; ARCHITECTURE names it at :12-18, :173 | `grep -n "\.NET 8\|net8\|C# 12" docs/knowledge-base/decisions/*.md` (empty); `docs/ARCHITECTURE.md:12-18`, `:173` |
| 8 | Why | .NET 8 support ended 10 Nov 2026 | Plan:28, :196 (release metadata) |
| 9 | Why | 34 proposals, all 2026-05-24, then none; caps full | Log:1436-1437 |
| 10 | Why | the .NET 10 images came as 14 proposals; any one alone breaks the build | Log:1438 |
| 11 | Why | owner: "Lets do all the updates now" | REF:6; Plan:11 |
| 12 | Why | tests compute both sides; the payroll hash; an identical re-export refused as a conflict | REF:39-42, :230; Plan:34-38 |
| 13 | D1 | .NET 10 LTS (November 2025), a year of ecosystem, SDK installed, Dependabot proposed it | REF:174 |
| 14 | D1 | .NET 10 supported to 2028-11-14; .NET 11 released 2026-11-10, EOL 2028-11-14 | Plan:196 |
| 15 | D1 | short-term support lengthened to 24 months in 2025; "newness, not support time" | REF:175 |
| 16 | D1 | some libraries may not have caught up; first month carries more risk | REF:181 |
| 17 | D1 | 10 → 11 later is a one-step upgrade | REF:176 |
| 18 | D1 | `global.json` `10.0.100`, `rollForward: latestFeature` | `global.json:3-4` |
| 19 | D1 | `latestFeature` stays inside 10.0.x and cannot roll to 11 | Fable W3 :25 |
| 20 | D1 | local and CI resolved 10.0.404 | Log:1322 (W3 GATE), :1342 (CI-W3 A-1) |
| 21 | D1 | 10.0.4xx SDK installed first (NR-3), same band locally and in CI | Plan:11, :704-708 |
| 22 | D1 | 16 projects on `net10.0` | `git ls-files '*.csproj'` → 16; `git grep -n "<TargetFramework>" -- '*.csproj'` → 16 × `net10.0` |
| 23 | D1 | no project sets a language version; C# 14 | `git grep -n LangVersion -- '*.props' '*.csproj'` (empty); REF:234 ("C# 14") |
| 24 | D1 | 7 Dockerfiles `FROM …/sdk:10.0` and `…/aspnet:10.0` | `git grep -n "^FROM" -- '*Dockerfile*'` (lines 1 and 6/12/14 of each) |
| 25 | D1 | Debian 12 → Ubuntu 24.04 | Plan:198; R-4 (W3) :48-53 |
| 26 | D1 | CI-W3 observed noble, curl, the Copenhagen zone file, `LANG` unset, in every .NET container | Log:1355 (D-2), :1363-1367 (D-5) |
| 27 | D1 | CI `setup-dotnet` `10.0.x` | `.github/workflows/ci.yml:104`, `:230` |
| 28 | D1 | JwtBearer 10.0.15 in Auth and Unit; Mvc.Testing and Logging.Abstractions 10.0.15 in Regression | `src/Auth/StatsTid.Auth/StatsTid.Auth.csproj:9`; `tests/StatsTid.Tests.Unit/StatsTid.Tests.Unit.csproj:15`; `tests/StatsTid.Tests.Regression/StatsTid.Tests.Regression.csproj:14-15` |
| 29 | D1 | JwtBearer 10 requires IdentityModel 8, moved first, alone | Plan:43-44, :141 (10.0.15 floors 8.19.2) |
| 30 | D1 | IdentityModel 8.23.0, explicit references in Auth | `StatsTid.Auth.csproj:10-11`; Log:1288 |
| 31 | D1 | 0 errors; Unit 1864, DemoSeed 180, Regression 3009, Smoke 10, e2e 7 | Log:1344 (B-1), :1349-1351 (C-1…C-3), :1357 (D-4) |
| 32 | D1 | the same numbers as on .NET 8 | Log:1338 ("Every count equals the last run's on .NET 8"); CI-W2 Unit 1864, Regression 3009, Smoke 10: Log:1055-1056; CI-W2 e2e 7: Log:1357 ("equal to CI-W2's 7") |
| 33 | D1 | API description generated on .NET 10 byte-identical to the committed one | Log:1326 (P-3 (i) on .NET 10) |
| 34 | D1 | JwtBearer's handler the same file at 8.0.34 and 10.0.15 | Log:1284 |
| 35 | D1 | binding until the next move; revisit at .NET 11 | Plan:207-208 (revisit "the .NET 11 move"); drafter's wording per `docs/WORKFLOW.md:185` |
| 36 | D2 | rules 1, 2, 3, 5 | REF:61-65 |
| 37 | D2 | rule 3: the runtime's major is the owner's (Q2 can override) | REF:64 |
| 37b | D2 | rule 3's reason ("early majors carry more risk; libraries catch up") | **The drafter's generalisation** of the reason REF:181 gives for .NET 11; the refinement states rule 3 without a reason |
| 38 | D2 | rule 4, the tool-support clause | Plan:51-53; DV-7, Plan:773-774 |
| 39 | D2 | TypeScript 6 vs the type generator supporting 5 only | Plan:169, :213 |
| 40 | D2 | a held version reappearing would fill the cap again | `.github/dependabot.yml:11-13`; Log:1437 |
| 41 | D3 | grouping: one minor+patch and one major proposal per ecosystem | `dependabot.yml:8-10`, `:36-42`, `:69-75`, `:102-108`, `:129-135`; Log:1453 |
| 42 | D3 | the eleven rows, reasons, revisit triggers | Plan:205-217 |
| 43 | D3 | nuget rules (.NET 11 packages, Npgsql, Swashbuckle) | `dependabot.yml:43-55` |
| 44 | D3 | npm rules (jsdom, jest-dom, typescript, @types/node) | `dependabot.yml:76-88` |
| 45 | D3 | docker rules (dotnet/sdk, dotnet/aspnet ≥ 11.0) | `dependabot.yml:136-141` |
| 46 | D3 | Node 26: no rule possible; PostgreSQL: compose files not scanned; SDK: no dotnet-sdk ecosystem | Plan:215-217; `dependabot.yml:14-18` |
| 47 | D3 | TypeScript row: typescript-eslint supports below 6.1 | Plan:168 (`typescript >=4.8.4 <6.1.0`), :213. **The revisit wording adds typescript-eslint** to the plan's trigger (Plan:213 and `dependabot.yml:83` name only openapi-typescript): a drafter's proposal, see the report |
| 48 | D3 | each hold-back carried as a ROADMAP line | REF:65; Plan O-7, :930. **Not yet in `ROADMAP.md` at `cd00b491`** (only the item text at `ROADMAP.md:774-777`); lands at C-1 |
| 49 | D4 | "no pay figure, seeded row, API contract, persisted hash or access decision" | Plan:10; REF:12 |
| 50 | D4 | OR-F7 deferred the Dependabot triage line | Log:1441-1447 |
| 50b | D4 | a library major on a pinned surface counts as a refresh however it arrives; weekly minor/patch triage not decided here | **The drafter's proposal** defining "refresh" for the brief's "binding on every future dependency refresh or platform move"; see the report |
| 51 | D4.1 | pins captured on the pre-refresh runtime before anything moves | Plan:73-74, :223-321 (P-1, P-2) |
| 52 | D4.1 | each new pin shown able to fail by one named mutation | Plan:590-598 (Block A, KINDS) |
| 53 | D4.1 | login pins include wrong issuer, audience, key, expired, unsigned | Plan:307-320 (L-3, L-4, L-7, L-5, L-8) |
| 54 | D4.1 | 113 event types; G-1 … G-5 | Log:227-232 |
| 55 | D4.1 | L-1 … L-13 (14 `TokenPathPinTests` facts) and L-11 (`PasswordHashPinTests`) | Log:438; Plan:307-321 |
| 56 | D4.1 | CI-W0 `45997941910`; A0 = `719e7996` | Log:427, :431 |
| 57 | D4.1 | no library moved before CI-W0 was green | Plan:74 ("no wave-1 merge before CI-W0 is green") |
| 58 | D4.2 | one concern per task, one cause per wave | Plan:40, :75-76; the ledger Plan:678-702 |
| 59 | D4.2 | the waves' contents | Plan:41-49 |
| 60 | D4.2 | the runtime wave's only fallout had one cause | Log:1241, :1248, :1252-1270 |
| 61 | D4.3 | library majors that support the old runtime first; runtime last | REF:70; Plan:47, :97-99 |
| 62 | D4.3 | W2's libraries on .NET 8; .NET 10 after CI-W2 green | Plan:45-47, :691 (TASK-14908 depends on "CI-W2 green") |
| 63 | D4.4 | each run on a base holding only that wave on top of earlier green waves | Plan:75-76 |
| 64 | D4.4 | read from trx files by name, not job colour; red → fix → repeat | Plan:849-855 |
| 65 | D4.4 | Docker unavailable locally; Smoke and e2e only in CI | REF:58; Plan:625-626 |
| 66 | D4.4 | run ids CI-W0 … CI-W4b; mutation run red by design | Log:76; CI-W1 Log:571; CI-W2 Log:1051; CI-W4 Log:1120; CI-W4b Log:1206; mutation Log:1023-1028 |
| 67 | D4.4 | CI-W4's flaky journey traced to a pre-existing bug, TASK-14920 | Log:1111-1117; Plan:1168 |
| 68 | D4.4 | about 1 h 21 min of Regression on .NET 10 | Log:1352 (CI-W3 C-4) |
| 69 | D4.5 | never edited; red = defect, never re-pinned | Plan:77-82; Plan:605-612 (Block A, FROZEN PINS) |
| 70 | D4.5 | FROZEN-CHECK: whole-file diffs + exact `Import` match | Plan:514-524 |
| 71 | D4.5 | frozen files say "the pre-refresh runtime", cite ADR-045, name no version | Plan:284-288, :600-602; `TokenPathPinTests.cs:30`, `:35-36`; `PasswordHashPinTests.cs:10-11`; `Goldens.props:3`; `G1EventSerializerGoldenTests.cs:8` … `GoldenFile.cs:6` |
| 72 | D4.5 | the runtime wave's grep must find no ".NET 8" | Plan:725-726 |
| 73 | D4.5 | older pins frozen from `df582c20`, W0 pins from A0 | Plan:77-79 |
| 74 | D4.5 | unedited and green at CI-W0 … CI-W3; FROZEN-CHECK clean at W3 and W4 gates | Log:73; Log:1328-1331, :1359 (E-1), :1394 |
| 75 | D4.6 | one branch from A0, never takes master, own evidence run, merged after both green | Plan:83-88, :651-667 |
| 76 | D4.6 | e2e is the only suite that sees both halves | REF:122; Plan:86 |
| 77 | D4.6 | merged `2d89559c` after CI-W3 and CI-W4b green | Log:1377, :1381, :1385; `git log -1 2d89559c` |
| 78 | D4.6 | the first browser run of both halves is C-2 | Log:1396; **[UNVERIFIED]** run id |
| 79 | D5 | compiler wraps top-level statements in `Program`; tests use `WebApplicationFactory<Program>`; only Backend's public on .NET 8 | Log:1254; `git grep -n "WebApplicationFactory<Program>" -- tests` (147 lines) |
| 80 | D5 | `PublicProgramSourceGenerator` makes it public unless declared | 14909 :9-27; Log:1256-1259 |
| 81 | D5 | 142 × CS0433 | Log:1248; commit `0030ed36` subject |
| 82 | D5 | Backend's explicit `public partial class Program { }`; anchor independent of the generator | `src/Backend/StatsTid.Backend.Api/Program.cs:656-660` |
| 83 | D5 | seven `internal partial class Program { }` | `git grep -n "^internal partial class Program"`: `docker/mock-external/Program.cs:23`, `docker/mock-payroll/Program.cs:23`, `src/Integrations/StatsTid.Integrations.External/Program.cs:115`, `src/Integrations/StatsTid.Integrations.Payroll/Program.cs:1293`, `src/Orchestrator/StatsTid.Orchestrator/Program.cs:116`, `src/RuleEngine/StatsTid.RuleEngine.Api/Program.cs:222`, `tools/ProjectionBackfill/Program.cs:115` |
| 84 | D5 | ProjectionBackfill gets the generator via Infrastructure's FrameworkReference | `tools/ProjectionBackfill/Program.cs:112-114`; `src/Infrastructure/StatsTid.Infrastructure/StatsTid.Infrastructure.csproj:9`; `tools/ProjectionBackfill/ProjectionBackfill.csproj:18`; 14909 :45 |
| 85 | D5 | DemoSeed: top-level statements, no declaration, internal because not reached | `tools/StatsTid.DemoSeed/Program.cs:34-38` (top-level `if … return 2;`); no `Program` declaration (`git grep -n "class Program" -- tools/StatsTid.DemoSeed` empty); `tools/StatsTid.DemoSeed/StatsTid.DemoSeed.csproj:1`, `:60` (plain SDK, SharedKernel only); 14909 :46; Log:1264 |
| 86 | D5 | generator fires only for a single compiler-made declaration, `:26-38`; test `:78-94` | 14909 :16-27; Log:1258-1259; Codex W3 :22 (independent). **Second-hand:** the drafter did not open the upstream files |
| 87 | D5 | no build setting turns it off | 14909 :28; Log:1260 |
| 88 | D5 | every `Program` back at its .NET 8 visibility | Log:1270; `.claude/reviews/S149-TASK-14909-fixup-c0-report.md:19` |
| 89 | D5 | a generator ignoring the line → CS0262 | R-1 (W3) :28; Fable W3 :15; Codex W3 :24 |
| 90 | D5 | Regression references the four other `src` services | `tests/StatsTid.Tests.Regression/StatsTid.Tests.Regression.csproj:34`, `:37`, `:40`, `:43` |
| 91 | D5 | the three unpinned: no test project references them | `git grep -n ProjectReference -- 'tests/*.csproj'`; Fable W3 :75-81; R-1 (W3) :30 |
| 92 | D5 | the comment text the ADR must match | the eight `Program.cs` comment blocks (#82, #83 lines − 3 … − 1) |
| 93 | Cons. | CS1998 gone; IDE0390/IDE0391 only when enabled; not enabled | R-2 (W3) :32-39; Fable W3 :23; Codex W3 :3-4; `git grep -n "EnforceCodeStyleInBuild\|IDE0390\|IDE0391"` (empty) |
| 94 | Cons. | production treats warnings as errors | `Directory.Build.props:22` |
| 95 | Cons. | baseline 146 and its table | Log:1323; Log:1346 (CI-W3 B-3) |
| 96 | Cons. | ROADMAP option; not done because it adds diagnostics | R-2 (W3) :39 |
| 97 | Cons. | case-sensitive claim names; every lookup exact | Log:480; Plan:377-380 (P-4 point 7) |
| 98 | Cons. | the 401 no longer repeats the audience | Log:481; Plan:369-372, :1160 |
| 99 | Cons. | OpenAPI version field (OpenAPI.NET 2.x writes its own 3.0.x patch) and `/tags` (AL-1, AL-2); `api-types.ts` identical | Plan:330-331, :1167 |
| 100 | Cons. | React 19's ~0.3 s placeholder hold; OR-F6 | Log:749-753 |
| 101 | Cons. | Ubuntu 24.04, zone present, no locale; ICU 74 not printed; text pins pass | Log:1364-1367, :1373 |
| 102 | Cons. | invariant culture when `LANG` is unset | Fable W3 :71 |
| 103 | Cons. | `HttpClient` handler and `BackgroundService` scheduling: no case | R-6 (W3) :63-65; Log:1375 |
| 104 | Cons. | seven runs before the close candidate | Log:76 (CI-W0, W1, W2, W3, W4, W4b, the mutation run) |
| 105 | Not decided | xunit v3 (~5,000 tests), PostgreSQL 17/18, built-in OpenAPI | REF:136-139; Plan:930 (O-7) |
| 106 | Not decided | OR-F7 and its three items | Log:1441-1447 |
| 107 | Not decided | the ROADMAP item's parts 1, 2, 4 | REF:141-146; `ROADMAP.md:774-777` |
| 108 | Alternatives | .NET 11 option (b) | REF:178-181 |
| 109 | Alternatives | the first recommendation: a small batch now, .NET 10 later | REF:6 |
| 110 | Alternatives | order so a red points at one cause | REF:70; REF:251 (Fable N4) |
| 111 | Alternatives | `extern alias` leaves seven public; no build switch | Fable W3 :13; 14909 :28 |
| 112 | Alternatives | frontend on master would mix W1–W3's evidence | Plan:85-86 |
| 113 | KB refs | DEP-003/ADR-005 (G-1), ADR-034 D1 (G-2), ADR-007/FAIL-001 (L-pins) | Plan:230-231, :680-681 (KB pasted) |

---

## Draft revision history

- **2026-11-30, draft 1.** Planning Drafter (Opus 5.5), from the brief for S149 O-5 and the repository at `cd00b491`.
- **2026-11-30, draft 1.1.** Same author. Part 1 tightened from 23 KB to 20 KB, toward the brief's length target: the
  D4 rules folded to one paragraph each, D5 and the Consequences shortened, and the References now point to the
  Evidence row. No claim was added or removed; the source table is unchanged apart from the "D4.n" key.
