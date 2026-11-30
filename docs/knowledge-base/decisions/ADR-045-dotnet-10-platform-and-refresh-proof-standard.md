# ADR-045 — The platform is .NET 10, and a dependency refresh proves it changed nothing

| Field | Value |
|-------|-------|
| **Status** | **accepted** at S149's close (2026-11-30). It writes down decisions already made: the platform by owner ruling **Q2 = (a) ".NET 10"** (2026-11-27); the version rule and the hold-backs in the refinement (r2) and the plan; the proof standard in the FINAL plan (Step 0b READY on both lenses, 2026-11-27), made a standing rule by the plan's item O-5; the `Program` rule by the W3 ruling R-1 (plan "final + 5", 2026-11-29). The runtime move merged as `c70c81a8`, CI-verified at CI-W3, run `46285840828` |
| **Sprint** | S149 |
| **Supersedes / amends** | No ADR. The platform of record was `docs/ARCHITECTURE.md:12-18` and `:173` (".NET 8", "C# 12"), updated with this ADR |
| **Domains** | Infrastructure, Backend, Security, Test, CI/CD, Frontend |
| **Tags** | platform, dotnet-10, lts, dependency-refresh, version-rule, hold-backs, dependabot, golden-pins, frozen-pins, no-behaviour-change, evidence-runs, program-visibility, source-generator, warning-baseline |
| **Evidence** | The refinement `.claude/refinements/REFINEMENT-s149-dependency-refresh.md` (r2: the version rule `:61-65`, Q2 `:170-181`); the plan `.claude/plans/PLAN-s149.md` (FINAL with "final + 1" … "final + 7": the waves `:71-101`, the hold-backs `:203-217`, the proof design `:221-321`, FROZEN-CHECK `:514-524`, Block W4 `:651-667`, O-5 `:928`); `docs/sprints/SPRINT-149.md` ("Wave 0", "Wave 3", "CI-W3", "Wave 5"); the W3 rulings `.claude/reviews/S149-W3-stack-5a-rulings-c1.md` and the TASK-14909 report. Code cited at `cd00b491`; the DemoSeed declaration (D5) at `6d25909b` |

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
minor-and-patch proposal and one major proposal, so packages that must move together arrive together. **A major
proposal is a prompt, not a merge:** when it carries a library on a surface the frozen pins guard (D4's scope), its move
is planned as a refresh under D4, one concern per task, never merged whole on a green run. Splitting the major groups by
family is a later option, tied to how the weekly proposals are triaged (OR-F7).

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
together in the browser at C-2, run `46396951654`.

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
  `internal partial class Program { }`,** with the comment that cites this ADR. Eight do: the External, Payroll,
  Orchestrator and Rule Engine services, the two mock services, and two tools: `tools/ProjectionBackfill`, which gets
  the generator through Infrastructure's ASP.NET Core framework reference, and `tools/StatsTid.DemoSeed`, which no
  ASP.NET Core reference reaches today. Its line keeps the rule simple: nobody has to know which projects the
  generator reaches.

**Why one line is enough.** The generator acts only on a compiler-made `Program` with a single declaration
(dotnet/aspnetcore v10.0.15, `PublicTopLevelProgramGenerator.cs:26-38`); a second, partial declaration switches it off,
and the generator's own test pins exactly `internal partial class Program { }` producing no output
(`PublicTopLevelProgramGeneratorTests.cs:78-94`). No build setting turns it off. With the lines, every `Program` is back
at its .NET 8 visibility. A future generator that ignored the line would emit `public partial class Program` beside the
project's `internal partial class Program`: a compile error (CS0262), so loud, not silent.

**Pinned, and only recorded.** The Regression tests reference the four other `src` services and the DemoSeed tool, so if one of their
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
- **"Nothing changed" had six named exceptions, each found by a pin or a review and ruled, none silent:** a login
  token's claim *names* are matched case-sensitively (IdentityModel 8; every lookup in `src` already uses the exact
  name); a refused token's 401 no longer repeats the token's audience (the refusal is identical); the API description's
  `openapi` version field (the new OpenAPI library writes its own 3.0.x patch) and a new document-level tag list
  (metadata only; the frontend types are identical); React 19 holds the empty page placeholder for about 0.3 s on a
  page's first visit (owner ruling OR-F6, accepted with a follow-up); the oldest supported browsers moved from 2020-era
  to early-2023 versions, Chrome and Edge 111, Firefox 114, Safari 16.4 (Vite 8's default; ruled by the Orchestrator
  and reported to the owner, TASK-14912 R-1); and the Radix components' small visible defaults: a dialog's overlay closes
  on click release, not press; `aria-describedby` and `aria-labelledby` appear only when a Description or Title exists;
  the tooltip's role sits on the visible content; toast updates run in a transition (ruled by the Orchestrator,
  TASK-14913 R-2).
- **The images** set no locale (`LANG` unset), so a service's default culture is the invariant one; text that must be
  Danish names `da-DK` explicitly (for example `AbsenceTypeLabels.cs`). CI did not print ICU 74 inside the images, and
  the pins for Danish number text run on the CI runner, not in the containers; Smoke and e2e, the suites that use the
  images, assert no culture-formatted text. The stock image ships ICU and the services start. That residual is recorded. Two inspected runtime changes showed no case: .NET 10's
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
  the nine `Program.cs` files that declare `Program`; the frozen pins under `tests/StatsTid.Tests.Unit/Serialization/Goldens/`,
  `tests/StatsTid.Tests.Regression/Security/TokenPathPinTests.cs` and `tests/StatsTid.Tests.Unit/Security/PasswordHashPinTests.cs`.
- KB: DEP-003 and ADR-005 (the event bytes G-1 pins); ADR-034 D1 (the content hash G-2 pins); ADR-007 and FAIL-001
  (the login path the L-pins guard).

## Revision history

- **2026-11-30 (S149, O-5).** Drafted by the Planning Drafter (Opus 5.5) from the refinement, the plan, the sprint log,
  the W3 rulings and the code at `cd00b491`; applied by the Orchestrator. It records rulings already made. What it adds
  is that S149's proof design becomes the standing standard (D4), as the plan's O-5 directs. The DemoSeed tool's
  declaration (D5) was added with it, so the rule holds without an exception.
