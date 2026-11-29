# W3 security consult: P-4 re-read for JwtBearer 10.0.15 (security, S149 wave 3)

| | |
|---|---|
| **Status** | Brief from the Orchestrator, from the FINAL plan (`.claude/plans/PLAN-s149.md`): the review row for the W3 stack (`:557`), P-4 (`:361-380`), AC-S4 (`:811`), and the caveat in the TASK-14903 check's Orchestrator addendum (`.claude/reviews/S149-TASK-14903-security-check.md:225-245`). |
| **Role** | `security`, by role name. **A read-only consult:** you edit no tracked file and commit nothing. Downloads and scratch files go in the session scratchpad. |
| **Subject** | The W3 stack in the worktree `C:/Users/b200895/source/repos/StatsTid/.claude/worktrees/agent-a95e36f407298ea8d`, from `5cd5e271` (master before W3) to the stack's tip named in your prompt: TASK-14908's flip, TASK-14909's `Program` fallout and its fix-up. |

*`docs/CONVENTIONS.md` comes verbatim with this brief. Read `docs/SECURITY.md` (the JWT and claims sections) from the main checkout.*

## Plain language: why this check exists

On .NET 8, wave 1 moved the login-token libraries (IdentityModel to 8.23.0, JwtBearer to 8.0.34), and the security agent wrote a **seven-point check (P-4)**. For each way the libraries touch login, it recorded what StatsTid's code does, what changed, and which pin proves nothing moved. Wave 3 now moves JwtBearer to **10.0.15**, the version that matches .NET 10, and puts every service on the .NET 10 runtime.

This consult asks one question: **does any of P-4's seven verdicts change on JwtBearer 10.0.15 and the .NET 10 runtime?** It answers it from the source at the exact versions taken, not from release notes alone.

## What you do

1. **What actually resolved.** In the worktree's `obj/project.assets.json` for `src/Auth/StatsTid.Auth`, `tests/StatsTid.Tests.Unit` and `tests/StatsTid.Tests.Regression`, record the versions of:
   - `Microsoft.AspNetCore.Authentication.JwtBearer`;
   - every `Microsoft.IdentityModel.*` package;
   - `System.IdentityModel.Tokens.Jwt`.

   **Did JwtBearer 10.0.15 lift any IdentityModel package above 8.23.0, or pull one below it?** Quote the dependency lines from JwtBearer 10.0.15's nuspec.
2. **Re-hash the two handler files at the tag taken** (the addendum's caveat). Compare `src/Security/Authentication/JwtBearer/src/JwtBearerHandler.cs` and `JwtBearerOptions.cs` in `dotnet/aspnetcore` at **`v10.0.15`** against `v8.0.34`, by git blob SHA or SHA-256 plus byte count. Use the GitHub CLI at `/c/Users/b200895/AppData/Local/Microsoft/WinGet/Packages/GitHub.cli_Microsoft.Winget.Source_8wekyb3d8bbwe/bin/gh.exe` (`gh api repos/dotnet/aspnetcore/contents/<path>?ref=<tag>`), or raw GitHub.
   - If a file differs, show the diff and **judge every hunk** against P-4's points. Pay particular attention to the challenge and `error_description` texts, the token-handler default, `MapInboundClaims`, the events, and the lifetime and issuer checks.
   - Also check every other file in `src/Security/Authentication/JwtBearer/src/` for differences between the two tags, and list the files that differ.
3. **Re-read P-4's seven points for JwtBearer 10.0.15** (`.claude/reviews/S149-TASK-14903-security-check.md`, including the Orchestrator addendum). For each point give: what StatsTid's code does (file:line, at the stack's tip), what 10.0.15 or the .NET 10 runtime changes (with its source line), the pin that covers it, and the verdict (**unchanged / changed, with the consequence**).
   - Point 3b is the sprint's second known change: IdentityModel 8 no longer repeats the token's audience in the 401's `error_description`. It is pinned by `TokenChallengeHeaderTests`.
   - Point 7 is the case-sensitivity census. Re-run it on the tip and confirm no new hit.
4. **L-9b's frozen outcomes.** L-9b pins the key-length minimum at the validator, and its two outcomes were captured on .NET 8 and frozen in `tests/StatsTid.Tests.Regression/Security/TokenPathPinTests.cs`. Using the source at v10.0.15 and IdentityModel as resolved in step 1, should both outcomes be identical on .NET 10? Cite the lines that decide it.
   - TASK-14909's local run at its tip reports Regression `Category!=Docker` 179 / 179, which includes the TokenPathPinTests facts. Confirm from the test list that L-9b's facts are among the non-Docker 179. If they are Docker-gated, say so; CI-W3 then decides.
5. **ASP.NET Core 9 and 10 security-relevant breaking changes.** Using Microsoft's breaking-change lists for ASP.NET Core 9.0 and 10.0 (the learn.microsoft.com "Breaking changes in .NET 9 / .NET 10" pages, the ASP.NET Core sections), list every item about authentication, authorization, cookies, antiforgery, CORS, HTTPS/HSTS or the generated `Program`. Classify each one against StatsTid as **applies** (with file:line and its effect) or **does not apply** (with the reason).
   - One example to check is .NET 10's change to cookie-authentication redirects on API endpoints. StatsTid authenticates with JWT bearer, so confirm whether any cookie scheme exists.
6. **TASK-14909's `Program` change.** Six `Program` classes, plus ProjectionBackfill after the fix-up, are declared `internal partial class Program { }` to keep them internal. Does that change any security-relevant surface? For example, does anything discover endpoints or authorization policies by reflecting over `Program`'s assembly? Confirm or refute with a search.

## Not built / never extras

- **Never-extras:**
  - the blob or hash comparison at `v10.0.15`;
  - the resolved-version table;
  - all seven points with sources;
  - the classified breaking-change list.
- **Not built:**
  - no edit to any file;
  - no new pin.

  A pin you think is missing is a finding for the Orchestrator.

## Report

Begin with the line `S149-W3-SECURITY-CONSULT`, then a 3-5 sentence plain-language summary a product manager can follow, then these sections:
- Resolved versions
- Handler files at v10.0.15
- P-4, point by point
- L-9b
- ASP.NET Core 9/10 breaking changes
- `Program` and security surface
- Findings (BLOCKER / WARNING / NOTE, each with: In plain words / Invariant / Location / Concrete case / Fix / If we skip it; a concern you cannot show concretely is a NOTE marked `(unproven)`)
- Not checked

End with a verdict line: **UNCHANGED** (every P-4 verdict holds) / **CHANGED** (list which).
