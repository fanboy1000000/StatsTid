# Test harness for sprint-close-guard.ps1
# Not a sprint-close commit itself — just invokes the hook with mocked stdin.
# -Hook <path> tests another copy of the guard, for example the one before a change (S158: a case of newly
# blocked behaviour must be let through there).
param([string]$Hook = '')

$ErrorActionPreference = 'Stop'

# S141 — paths resolve from THIS SCRIPT's location rather than a hardcoded
# C:\StatsTid. The hardcoded form meant the harness could not run at all from a
# checkout anywhere else, which is how a guard's own tests quietly stop being run.
$repoRoot   = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$hookPath   = if ($Hook) { (Resolve-Path $Hook).Path } else { Join-Path $PSScriptRoot 'sprint-close-guard.ps1' }
$reviewsDir = Join-Path $repoRoot '.claude\reviews'
New-Item -ItemType Directory -Force -Path $reviewsDir | Out-Null

# S145 Step 7a cycle 6 (Opus N6-2): HEAD of THIS repository, wherever the harness is launched from; the hook
# runs at $repoRoot too (Invoke-Hook's default working directory).
$headSha = (git -C $repoRoot rev-parse HEAD).Trim()
$headShort = $headSha.Substring(0,7)
$staleSha = "deadbee"

function Invoke-Hook {
    # The hook resolves .claude/reviews, docs/sprints, the telemetry log and HEAD from its working
    # directory. S145 Step 7a (R-137): that directory is explicit, the repo root, so the hook meets the same
    # repository as $headSha wherever the harness is launched from. (R-137 added the parameter for T23-T24's
    # throwaway repository; R-139 deleted those tests and kept the explicit default.)
    param([string]$mockCommand, [string]$workDir = $repoRoot, [int]$deadline = 55, [int]$stopAfter = 0)
    $payload = @{
        tool_name = "Bash"
        tool_input = @{ command = $mockCommand }
    } | ConvertTo-Json -Depth 3 -Compress

    $tmpIn = [System.IO.Path]::GetTempFileName()
    [System.IO.File]::WriteAllText($tmpIn, $payload, [System.Text.UTF8Encoding]::new($false))

    $tmpOut = [System.IO.Path]::GetTempFileName()
    $tmpErr = [System.IO.Path]::GetTempFileName()

    $proc = Start-Process -FilePath "powershell.exe" `
        -ArgumentList "-NoProfile","-ExecutionPolicy","Bypass","-File","`"$hookPath`"" `
        -WorkingDirectory $workDir `
        -RedirectStandardInput $tmpIn `
        -RedirectStandardOutput $tmpOut `
        -RedirectStandardError $tmpErr `
        -NoNewWindow -PassThru
    # S158: a deadline of the harness's own, so a guard that hangs fails a case instead of hanging the run.
    # -stopAfter stops the guard on purpose, as Claude Code does after 60 seconds.
    $null = $proc.Handle   # without it, ExitCode is empty after a WaitForExit
    $limit = if ($stopAfter) { $stopAfter } else { $deadline }
    if ($proc.WaitForExit($limit * 1000)) { $exit = $proc.ExitCode }
    else { taskkill /PID $proc.Id /T /F *> $null; $exit = 'stopped'; Start-Sleep -Milliseconds 500 }
    $stderr = Get-Content $tmpErr -Raw -ErrorAction SilentlyContinue
    Remove-Item $tmpIn, $tmpOut, $tmpErr -ErrorAction SilentlyContinue
    return [PSCustomObject]@{ Exit = $exit; Stderr = $stderr }
}

$codex    = Join-Path $reviewsDir "SPRINT-99-step7a-codex.md"
$reviewer = Join-Path $reviewsDir "SPRINT-99-step7a-reviewer.md"
$waiver   = Join-Path $reviewsDir "SPRINT-99-step7a-WAIVED.md"
$ciHealthWaiver  = Join-Path $reviewsDir "SPRINT-99-ci-health-WAIVED.md"
$ciPendingWaiver = Join-Path $reviewsDir "SPRINT-99-ci-pending-WAIVED.md"
$untrackedWaiver = Join-Path $reviewsDir "SPRINT-99-untracked-WAIVED.md"
$reviewFloorWaiver = Join-Path $reviewsDir "SPRINT-99-review-floor-WAIVED.md"
# S146 - the review-floor waiver (T27-T28). A file already at this path would turn T21, T22 and T25 red: it lets
# T21's Opus fixture and T22's bracket-suffixed floor id past the model check, and a waived run writes no
# telemetry echo, which is T25's evidence. So it is saved byte for byte here, removed inside the try below, and
# restored in that try's finally.
$savedReviewFloorWaiver = $null
if (Test-Path $reviewFloorWaiver) {
    $savedReviewFloorWaiver = [System.IO.File]::ReadAllBytes($reviewFloorWaiver)
}
$mock = 'git commit -m "S99 TASK-9999: sprint close -- test"'

# S146 Step 7a cycle 3 (Codex WARNING / Opus N-5): everything from here to the results output is ONE try/finally,
# so a terminating error anywhere in the run still restores the saved waiver and removes the S99 fixtures. The
# body is deliberately not indented: the here-string sprint logs below must keep their column-0 lines (the
# ledger gate's heading match allows at most three leading spaces).
try {
if ($null -ne $savedReviewFloorWaiver) { Remove-Item $reviewFloorWaiver }

# Deterministic seams (S63 post-close gates): default the CI-health mock to
# 'success' and point the sprints dir at an empty temp dir so T1-T7 keep their
# original semantics regardless of real CI state / real sprint logs. The child
# hook process inherits these via Start-Process environment inheritance.
$tmpSprints = Join-Path $env:TEMP "statstid-guard-test-sprints"
Remove-Item $tmpSprints -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $tmpSprints | Out-Null
# S158: the two network questions meet prepared programs, started through the guard's real code. The folder has a
# space in its name on purpose. Each program notes that it was asked, prints its text and ends with its status.
# The seams of the guard before S158 (STATSTID_CI_HEALTH_MOCK, STATSTID_UNTRACKED_MOCK) are still set, to the
# same state, so that -Hook can point at that guard.
$mockDir = Join-Path $env:TEMP 'statstid guard test programs'
Remove-Item $mockDir -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $mockDir | Out-Null
$asked = Join-Path $mockDir 'asked.txt'
function Set-Answer([string]$name, [string]$text, [int]$status = 0, [string]$stderr = '') {
    [System.IO.File]::WriteAllText((Join-Path $mockDir "$name.txt"), $text)
    $errLine = if ($stderr) { "echo $stderr 1>&2`r`n" } else { '' }
    [System.IO.File]::WriteAllText((Join-Path $mockDir "$name.cmd"),
        "@echo off`r`necho $name>> `"%~dp0asked.txt`"`r`ntype `"%~dp0$name.txt`"`r`n$($errLine)exit /b $status`r`n")
}
function New-Run([string]$sha, [string]$status, [string]$conclusion, [string]$at = '2026-01-01T10:00:00Z', [string]$workflow = 'StatsTid CI', [int]$id = 1) {
    return '{"databaseId":' + $id + ',"status":"' + $status + '","conclusion":"' + $conclusion + '","createdAt":"' + $at + '","url":"https://example.invalid/' + $id + '","headSha":"' + $sha + '","workflowName":"' + $workflow + '"}'
}
function Set-GoodNetwork([string]$sha) {
    Set-Answer 'remote' "$sha`trefs/heads/master`n"
    Set-Answer 'gh' "[$(New-Run $sha 'completed' 'success')]"
}
Set-GoodNetwork $headSha
$env:STATSTID_REMOTE_EXE_MOCK = Join-Path $mockDir 'remote.cmd'
$env:STATSTID_GH_EXE_MOCK = Join-Path $mockDir 'gh.cmd'
$env:STATSTID_STATUS_MOCK = 'clean'
$env:STATSTID_CI_HEALTH_MOCK = 'success'
$env:STATSTID_SPRINTS_DIR = $tmpSprints
$env:STATSTID_UNTRACKED_MOCK = 'clean'
# S145 — the worktree-teardown gate (S143) brought its own S99 seam, but this harness never set it, so
# every test expecting exit 0 passed only on a repository with no worktrees standing and failed on one
# mid-sprint (found when T23-T24 were added: T5, T7, T9, T11, T12, T14 and T16-T20 all blocked on the
# real worktree list). Neutral default, for the same reason as the seams above: those tests are not
# about this gate. (The gate itself still has no test of its own in this harness.)
$env:STATSTID_WORKTREE_MOCK = 'clean'
# S145 Step 7a (Opus N-2; a switch since cycle 2, Codex B2-1) — telemetry is SUPPRESSED, never written:
# every S99 test whose run passes the model check would otherwise write a PASS line that in the live log
# looks like a real close. The hook echoes the suppressed line to stderr instead, which T25 uses as positive
# evidence. A switch writes nothing, so it can create no file (the cycle-1 path seam could create a waiver
# a later gate reads; T25 pins that the old variable is dead).
$env:STATSTID_TELEMETRY_SUPPRESS = '1'

# S141 — the task-ledger seam gets a neutral default for T1-T14, for the same
# reason the two seams above do: those tests are not about this gate.
#
# This default is NOT cosmetic. The harness reserves S99 as its mock sprint
# number, and a REAL docs/sprints/SPRINT-99.md exists in this repo, naming seven
# tasks and carrying no ledger — so without this, every test expecting exit 0
# would block on a genuine historical sprint log rather than on the thing under
# test. The new gate surfaced that collision the first time it ran, which is a
# fair advertisement for it: a reserved identifier that collides with real data
# is exactly the class of bookkeeping error this gate exists to catch.
$tmpLedgerLog = Join-Path $env:TEMP "statstid-guard-test-neutral-log.md"
Set-Content -Path $tmpLedgerLog -Value "# Neutral sprint log: names no task ids, so the ledger gate is not applicable." -Encoding UTF8
$env:STATSTID_SPRINTLOG_MOCK = $tmpLedgerLog

$ciPendingLine = '| **Test Verified** | yes (unit) -- Docker-gated Regression/Smoke CI-pending (engine down) |'
$cleanLine     = '| **Test Verified** | yes -- all suites green |'

$results = @()

# T1: Missing artifacts
Remove-Item $codex,$reviewer,$waiver -ErrorAction SilentlyContinue
$r = Invoke-Hook $mock
$ok = ($r.Exit -eq 2)
$results += "T1 (missing): exit=$($r.Exit) expect=2 $(if($ok){'PASS'}else{'FAIL'})"

# T2: Verdict missing
Set-Content -Path $codex -Value "no verdict here" -Encoding UTF8
Set-Content -Path $reviewer -Value "no verdict here" -Encoding UTF8
$r = Invoke-Hook $mock
$ok = ($r.Exit -eq 2)
$results += "T2 (no verdict): exit=$($r.Exit) expect=2 $(if($ok){'PASS'}else{'FAIL'})"

# T3: Verdict present, reviewed-against-commit missing
Set-Content -Path $codex -Value "verdict: APPROVED" -Encoding UTF8
Set-Content -Path $reviewer -Value "verdict: APPROVED" -Encoding UTF8
$r = Invoke-Hook $mock
$ok = ($r.Exit -eq 2)
$results += "T3 (no reviewed-sha): exit=$($r.Exit) expect=2 $(if($ok){'PASS'}else{'FAIL'})"

# T4: Stale reviewed-against-commit
# S141 — every artifact body now carries `reviewed-by-model:`. The guard began requiring it
# on the REVIEWER artifact after this harness was written, and the harness was never updated,
# so T5/T9/T11/T12/T14 had been failing for the wrong reason ever since. That is the failure
# mode the path fix above also addresses: a guard whose own tests quietly stop meaning anything.
$staleContent = "reviewed-by-model: claude-fable-5-2`nverdict: APPROVED`nreviewed-against-commit: $staleSha"
Set-Content -Path $codex -Value $staleContent -Encoding UTF8
Set-Content -Path $reviewer -Value $staleContent -Encoding UTF8
$r = Invoke-Hook $mock
$ok = ($r.Exit -eq 2)
$results += "T4 (stale sha): exit=$($r.Exit) expect=2 $(if($ok){'PASS'}else{'FAIL'})"

# T5: Valid reviewed-against-commit matches HEAD prefix
$validContent = "reviewed-by-model: claude-fable-5-2`nverdict: APPROVED`nreviewed-against-commit: $headShort"
Set-Content -Path $codex -Value $validContent -Encoding UTF8
Set-Content -Path $reviewer -Value $validContent -Encoding UTF8
$r = Invoke-Hook $mock
$ok = ($r.Exit -eq 0)
$results += "T5 (valid sha): exit=$($r.Exit) expect=0 $(if($ok){'PASS'}else{'FAIL'})"
if (-not $ok) { $results += $r.Stderr }

# T6: Waiver bypass
Set-Content -Path $waiver -Value "waiver rationale" -Encoding UTF8
Remove-Item $codex,$reviewer -ErrorAction SilentlyContinue
$r = Invoke-Hook $mock
$ok = ($r.Exit -eq 0)
$results += "T6 (waiver): exit=$($r.Exit) expect=0 $(if($ok){'PASS'}else{'FAIL'})"

# T7: Full 40-char SHA also accepted (not just short)
Set-Content -Path $codex -Value "reviewed-by-model: claude-fable-5-2`nverdict: APPROVED`nreviewed-against-commit: $headSha" -Encoding UTF8
Set-Content -Path $reviewer -Value "reviewed-by-model: claude-fable-5-2`nverdict: APPROVED`nreviewed-against-commit: $headSha" -Encoding UTF8
Remove-Item $waiver -ErrorAction SilentlyContinue
$r = Invoke-Hook $mock
$ok = ($r.Exit -eq 0)
$results += "T7 (full sha): exit=$($r.Exit) expect=0 $(if($ok){'PASS'}else{'FAIL'})"

# ── S63 post-close gates ─────────────────────────────────────────────────────
# Baseline for T8+: valid artifacts (so only the new gates are under test).
$validContent = "reviewed-by-model: claude-fable-5-2`nverdict: APPROVED`nreviewed-against-commit: $headShort"
Set-Content -Path $codex -Value $validContent -Encoding UTF8
Set-Content -Path $reviewer -Value $validContent -Encoding UTF8

# T8: K's run is red -> blocks and names K (S158: K's own run, no longer master's last one)
Set-Answer 'gh' "[$(New-Run $headSha 'completed' 'failure')]"
$r = Invoke-Hook $mock
$ok = ($r.Exit -eq 2) -and ($r.Stderr -match 'NOT GREEN') -and ($r.Stderr -match $headSha)
$results += "T8 (K's run red blocks): exit=$($r.Exit) expect=2 $(if($ok){'PASS'}else{'FAIL'})"

# T9: K's run red + ci-health waiver allows
Set-Content -Path $ciHealthWaiver -Value "waiver rationale: tracked debt item X" -Encoding UTF8
$r = Invoke-Hook $mock
$ok = ($r.Exit -eq 0)
$results += "T9 (K's run red + waiver): exit=$($r.Exit) expect=0 $(if($ok){'PASS'}else{'FAIL'})"
if (-not $ok) { $results += $r.Stderr }
Remove-Item $ciHealthWaiver -ErrorAction SilentlyContinue
Set-GoodNetwork $headSha

# T10: second consecutive CI-pending close blocks
Set-Content -Path (Join-Path $tmpSprints "SPRINT-98.md") -Value $ciPendingLine -Encoding UTF8
Set-Content -Path (Join-Path $tmpSprints "SPRINT-99.md") -Value $ciPendingLine -Encoding UTF8
$r = Invoke-Hook $mock
$ok = ($r.Exit -eq 2)
$results += "T10 (2x ci-pending blocks): exit=$($r.Exit) expect=2 $(if($ok){'PASS'}else{'FAIL'})"

# T11: second consecutive CI-pending + waiver allows
Set-Content -Path $ciPendingWaiver -Value "waiver rationale: debt clears in S100" -Encoding UTF8
$r = Invoke-Hook $mock
$ok = ($r.Exit -eq 0)
$results += "T11 (2x ci-pending + waiver): exit=$($r.Exit) expect=0 $(if($ok){'PASS'}else{'FAIL'})"
if (-not $ok) { $results += $r.Stderr }
Remove-Item $ciPendingWaiver -ErrorAction SilentlyContinue

# T12: FIRST CI-pending close (previous sprint clean) allows without waiver;
# narrative "CI-pending" text elsewhere in the previous log must NOT trigger.
Set-Content -Path (Join-Path $tmpSprints "SPRINT-98.md") -Value @($cleanLine, "Narrative mention: the S97 Docker-gated tests were CI-pending back then.") -Encoding UTF8
$r = Invoke-Hook $mock
$ok = ($r.Exit -eq 0)
$results += "T12 (1x ci-pending allows): exit=$($r.Exit) expect=0 $(if($ok){'PASS'}else{'FAIL'})"
if (-not $ok) { $results += $r.Stderr }

# ── FAIL-003 untracked-source gate ──────────────────────────────────────────
# T13: untracked source files (mocked) block
$env:STATSTID_UNTRACKED_MOCK = "tests/Fake.Tests/NewGateTests.cs`nsrc/Fake/NewThing.cs"
$env:STATSTID_STATUS_MOCK = "?? tests/Fake.Tests/NewGateTests.cs`n?? src/Fake/NewThing.cs"
$r = Invoke-Hook $mock
$ok = ($r.Exit -eq 2)
$results += "T13 (untracked blocks): exit=$($r.Exit) expect=2 $(if($ok){'PASS'}else{'FAIL'})"

# T14: untracked source files + waiver allows
Set-Content -Path $untrackedWaiver -Value "waiver rationale: files X/Y stay uncommitted because Z" -Encoding UTF8
$r = Invoke-Hook $mock
$ok = ($r.Exit -eq 0)
$results += "T14 (untracked + waiver): exit=$($r.Exit) expect=0 $(if($ok){'PASS'}else{'FAIL'})"
if (-not $ok) { $results += $r.Stderr }
Remove-Item $untrackedWaiver -ErrorAction SilentlyContinue
$env:STATSTID_UNTRACKED_MOCK = 'clean'
$env:STATSTID_STATUS_MOCK = 'clean'

# ---------------------------------------------------------------------------
# T15-T19 — the TASK-LEDGER gate (S141). A plan that names tasks must account
# for every one of them. S141 closed with a whole wave never dispatched.
# ---------------------------------------------------------------------------
$ledgerWaiver = Join-Path $reviewsDir "SPRINT-99-ledger-WAIVED.md"
$mockLog = Join-Path $env:TEMP "statstid-guard-test-SPRINT-99.md"
$env:STATSTID_SPRINTLOG_MOCK = $mockLog

# Artifacts valid for all of T15-T19 (we are testing the ledger, not the others).
Set-Content -Path $codex    -Value "verdict: APPROVED`nreviewed-against-commit: $headShort" -Encoding UTF8
Set-Content -Path $reviewer -Value "reviewed-by-model: claude-fable-5-2`nverdict: APPROVED`nreviewed-against-commit: $headShort" -Encoding UTF8

# T15: tasks named, NO ledger section at all -> block
Set-Content -Path $mockLog -Encoding UTF8 -Value @"
# Sprint 99
Wave 1: TASK-9901 does a thing. Wave 2: TASK-9902 does another.
"@
$r = Invoke-Hook $mock
$ok = ($r.Exit -eq 2)
$results += "T15 (tasks, no ledger): exit=$($r.Exit) expect=2 $(if($ok){'PASS'}else{'FAIL'})"
if (-not $ok) { $results += $r.Stderr }

# T16: ledger present but one task unaccounted -> block (the S141 failure exactly)
Set-Content -Path $mockLog -Encoding UTF8 -Value @"
# Sprint 99
Wave 1: TASK-9901. Wave 2: TASK-9902.
## Task ledger
| Task | Disposition | Note |
|---|---|---|
| TASK-9901 | DONE | merged |
"@
$r = Invoke-Hook $mock
$ok = ($r.Exit -eq 2 -and $r.Stderr -match 'TASK-9902')
$results += "T16 (one unaccounted): exit=$($r.Exit) expect=2 names-9902=$($r.Stderr -match 'TASK-9902') $(if($ok){'PASS'}else{'FAIL'})"
if (-not $ok) { $results += $r.Stderr }

# T17: every task accounted for -> allow
Set-Content -Path $mockLog -Encoding UTF8 -Value @"
# Sprint 99
Wave 1: TASK-9901. Wave 2: TASK-9902.
## Task ledger
| Task | Disposition | Note |
|---|---|---|
| TASK-9901 | DONE | merged |
| TASK-9902 | DONE | merged |
"@
$r = Invoke-Hook $mock
$ok = ($r.Exit -eq 0)
$results += "T17 (all accounted): exit=$($r.Exit) expect=0 $(if($ok){'PASS'}else{'FAIL'})"
if (-not $ok) { $results += $r.Stderr }

# T18: CUT is a first-class disposition, not a failure -> allow
Set-Content -Path $mockLog -Encoding UTF8 -Value @"
# Sprint 99
Wave 1: TASK-9901. Wave 3: TASK-9902.
## Task ledger
| Task | Disposition | Note |
|---|---|---|
| TASK-9901 | DONE | merged |
| TASK-9902 | CUT | per the pre-declared cut order |
"@
$r = Invoke-Hook $mock
$ok = ($r.Exit -eq 0)
$results += "T18 (CUT allowed): exit=$($r.Exit) expect=0 $(if($ok){'PASS'}else{'FAIL'})"
if (-not $ok) { $results += $r.Stderr }

# T19: unaccounted task BUT an explicit waiver -> allow
Set-Content -Path $mockLog -Encoding UTF8 -Value @"
# Sprint 99
Wave 1: TASK-9901. Wave 2: TASK-9902.
## Task ledger
| TASK-9901 | DONE | merged |
"@
Set-Content -Path $ledgerWaiver -Value "waiver rationale: this sprint tracks tasks elsewhere because Z" -Encoding UTF8
$r = Invoke-Hook $mock
$ok = ($r.Exit -eq 0)
$results += "T19 (unaccounted + waiver): exit=$($r.Exit) expect=0 $(if($ok){'PASS'}else{'FAIL'})"
if (-not $ok) { $results += $r.Stderr }
Remove-Item $ledgerWaiver -ErrorAction SilentlyContinue
Remove-Item $mockLog -ErrorAction SilentlyContinue
Remove-Item Env:\STATSTID_SPRINTLOG_MOCK -ErrorAction SilentlyContinue

# ---------------------------------------------------------------------------
# T20-T21 — the reviewed-by-model comparison ignores a context-window suffix
# (2026-09-25). A self-report can read `claude-opus-5-5[1m]`; the `[1m]` is not
# part of the id, and a literal compare would block a valid close on it. The
# strip must not over-accept: a suffixed WRONG model still blocks.
# T20 is the discriminating test (fails without the strip). T21 is a negative CONTROL, not a test of the
# strip: an unstripped `claude-opus-5-5[1m]` fails the compare just the same. T22 pins the tightened shape.
# T21 is also the harness's only RUN-TIME check that the floor refuses another model, for its one fixture:
# Opus (with a context suffix) on the reserved S99 (S145 Step 7a cycle 8, NOTE 3). An exception that let
# that fixture through would turn it red; one scoped to another sprint number, or admitting another model,
# would not (S145's did not). T26 adds a static, token-based pin on the model-check block (see its comment for
# what it does not see), and any change to the hook requires its own Step 7a review. Keep both tests.
# The ledger gate runs after the model check, so give it a fully accounted log.
# ---------------------------------------------------------------------------
$env:STATSTID_SPRINTLOG_MOCK = $mockLog
Set-Content -Path $mockLog -Encoding UTF8 -Value @"
# Sprint 99
Wave 1: TASK-9901.
## Task ledger
| Task | Disposition | Note |
|---|---|---|
| TASK-9901 | DONE | merged |
"@
Set-Content -Path $codex    -Value "verdict: APPROVED`nreviewed-against-commit: $headShort" -Encoding UTF8
Set-Content -Path $reviewer -Value "reviewed-by-model: claude-fable-5-2[1m]`nverdict: APPROVED`nreviewed-against-commit: $headShort" -Encoding UTF8
$r = Invoke-Hook $mock
$ok = ($r.Exit -eq 0)
$results += "T20 (floor + [1m] suffix): exit=$($r.Exit) expect=0 $(if($ok){'PASS'}else{'FAIL'})"
if (-not $ok) { $results += $r.Stderr }

Set-Content -Path $reviewer -Value "reviewed-by-model: claude-opus-5-5[1m]`nverdict: APPROVED`nreviewed-against-commit: $headShort" -Encoding UTF8
$r = Invoke-Hook $mock
$ok = ($r.Exit -eq 2 -and $r.Stderr -match 'claude-opus-5-5')
$results += "T21 (wrong model + suffix blocks): exit=$($r.Exit) expect=2 $(if($ok){'PASS'}else{'FAIL'})"
if (-not $ok) { $results += $r.Stderr }

# T22: only the context-window shape is stripped; an arbitrary bracket suffix on the floor id still blocks
Set-Content -Path $reviewer -Value "reviewed-by-model: claude-fable-5-2[garbage]`nverdict: APPROVED`nreviewed-against-commit: $headShort" -Encoding UTF8
$r = Invoke-Hook $mock
$ok = ($r.Exit -eq 2 -and $r.Stderr -match '\[garbage\]')
$results += "T22 (floor + invalid suffix blocks): exit=$($r.Exit) expect=2 $(if($ok){'PASS'}else{'FAIL'})"
if (-not $ok) { $results += $r.Stderr }
Remove-Item $mockLog -ErrorAction SilentlyContinue
Remove-Item Env:\STATSTID_SPRINTLOG_MOCK -ErrorAction SilentlyContinue

# T23-T24 (removed). They pinned the S145-only review-model exception (owner ruling R-104), which let the
# S145 close accept an Opus review while Fable was on its usage limit. The tests were deleted before that
# close by owner ruling R-139 (2026-10-21; docs/sprints/SPRINT-145.md § "C-3 — Step 7a", cycle 7): every
# run had passed, a mutation check showed T23 fails without the exception, seven review cycles had examined
# them, and at the time of R-139, from cycle 5 on, no review finding concerned the exception itself. The
# exception was deleted from the hook after the S145 close. What guards the floor now: T21 (its S99 Opus
# fixture, at run time), T26 (a static, token-based pin on the model-check block), and the Step 7a
# review that any change to the hook requires, for everything else. T25 keeps its number so the records that
# cite it stay valid.

# T25 (S145 Step 7a cycle 2, Codex B2-1; strengthened at cycle 3, Codex W / Opus N3-1): the telemetry seam
# cannot create or activate a waiver. The cycle-1 seam took a PATH (STATSTID_TELEMETRY_LOG_MOCK) and
# Add-Content created any file there, so pointing it at SPRINT-<N>-ci-health-WAIVED.md made the next gate
# skip CI health. The seam is now a switch. This pins (a) that the hook no longer reads the old variable at
# all, and (b) at run time, with the old variable set to the S99 ci-health waiver path: no waiver appears,
# and the run POSITIVELY passes the model check (the S99 echo) and reaches the CI-health gate (its mocked
# line), so the absence of the waiver line is not mistaken for evidence on its own.
$hookSource = Get-Content -Path $hookPath -Raw
$noPathSeam = -not ($hookSource -match 'STATSTID_TELEMETRY_LOG_MOCK')
Remove-Item $ciHealthWaiver -ErrorAction SilentlyContinue
$validS99 = "reviewed-by-model: claude-fable-5-2`nverdict: APPROVED`nreviewed-against-commit: $headShort"
Set-Content -Path $codex -Value $validS99 -Encoding UTF8
Set-Content -Path $reviewer -Value $validS99 -Encoding UTF8
$env:STATSTID_TELEMETRY_LOG_MOCK = $ciHealthWaiver
$env:STATSTID_SPRINTLOG_MOCK = $tmpLedgerLog   # S158: the network is asked last, after the ledger gate
try {
    $r = Invoke-Hook $mock
    $noWaiver   = -not (Test-Path $ciHealthWaiver)
    $notWaived  = -not ($r.Stderr -match 'has a CI-health waiver')
    $echoS99    = $r.Stderr -match 'telemetry suppressed \(test seam\): \S+ \| close \| S99 \| claude-fable-5-2 \| PASS'
    $ciMocked   = $r.Stderr -match 'CI-health gate using MOCKED conclusion'
    $ok = $noPathSeam -and $noWaiver -and $notWaived -and $echoS99 -and $ciMocked
    $results += "T25 (telemetry seam cannot create a waiver): no-path-seam=$noPathSeam no-waiver=$noWaiver no-waiver-line=$notWaived s99-echo=$echoS99 ci-gate-reached=$ciMocked $(if($ok){'PASS'}else{'FAIL'})"
    if (-not $ok) { $results += $r.Stderr }
} finally {
    Remove-Item Env:\STATSTID_TELEMETRY_LOG_MOCK, Env:\STATSTID_SPRINTLOG_MOCK -ErrorAction SilentlyContinue
    Remove-Item $ciHealthWaiver -ErrorAction SilentlyContinue
}

# T26 (S145 post-close review: added at cycle 1, reworked at cycles 2-4, rebuilt on PowerShell's tokenizer by
# owner ruling R-141 after cycle 5, its claims matched to its checks by R-142 after cycle 6 and R-143 after cycle 7) - a static
# REGRESSION PIN on the hook's model-check block. It is not a proof. T21 runs only the reserved S99 with its one
# Opus fixture, so an exception scoped to another sprint number leaves T21 green: S145's did, through K7 and K8,
# and only T23 (now deleted) ever discriminated on it.
#
# It reads the block (from the "# Model-routing check" comment to the "# Staleness check" comment, each exactly
# once, in that order) through PowerShell's tokenizer (PSParser) and looks at these token types only; comments
# are ignored. Because it reads tokens, a variable's spelling (`$sprintNum`, `${sprintNum}`, `$script:sprintNum`)
# does not matter for the checks below, nor do a list operator's spacing or typographic dash. (The floor compare
# must be `-ne` in any letter case; a typographic dash, `-cne`, `-ine` or any other form fails as floor-compare.) It fails on:
#   - Variable tokens: `sprintNum` in any spelling or case; a scope prefix (script, global, local, private,
#     using, variable); an environment variable other than the one telemetry switch, which must itself appear
#     exactly once; the name `acceptedReviewModels`;
#   - Command tokens: the *-Variable cmdlets and their Windows PowerShell aliases (gv, sv, set, nv, rv, clv),
#     with or without a module prefix (`Microsoft.PowerShell.Utility\Get-Variable`);
#   - Member tokens: PSVariable, Get/SetEnvironmentVariable and GetEnvironmentVariables;
#   - Operator tokens: -contains or -in, in any case or negated form;
#   - String tokens, searched ignoring case: one mentioning `sprintNum` other than the two message strings (the
#     BLOCKING message exactly twice, the telemetry line exactly once), and any naming a model (`claude-`)
#     other than the floor literal, which must be the value of the one `$reviewFloor =` assignment;
#   - counts other than one `$reviewFloor =`, one `$reviewedBy =` (each a Variable token followed by an
#     assignment operator), and one complete `if ($reviewedBy -ne $reviewFloor)` (its six tokens, through the
#     closing bracket).
# What it does NOT see, so an exception written these ways passes it:
#   - inside the block, the same names in another token position: inside a double-quoted string's `$( )` (the
#     tokenizer returns the whole string as one String token, searched only for the two names above), as a
#     command argument (`Get-Item env:X`, `variable:sprintNum`), or given as a string (`& 'gv'`,
#     `.('PSVariable')`), or a member not listed (`ExpandEnvironmentVariables`);
#   - inside the block, also: variables that embed the sprint number (for example $command, $artifact,
#     $reviewer, $codex, $waiver, and $tline once built); the BODY of the floor compare (a conditional `exit 2`);
#     a pattern test on the model that does not spell a model id (`-like 'claude*'`, `-match 'opus'`) or one
#     assembled from pieces ('claude' + '-opus-5-5'); an exception keyed on something else (the artifact's text,
#     the date, a file); the right-hand side of the one `$reviewedBy =` (what is assigned to the reviewed model is
#     not inspected); a multiple assignment (`$reviewedBy, $x = ...`); code assembled from strings and run
#     with Invoke-Expression (`iex`), the generic way around any token check; and any other construct the
#     checks above do not name;
#   - outside the block: code before it in the same loop (for example rewriting $content) and helpers defined
#     elsewhere in the hook.
# So any change to the hook requires its own Step 7a review; that review, not this pin, is where such a change
# is meant to be caught. The pin can false-fail on a harmless edit inside the block (a reworded message fails as
# sprint-used if it still mentions the sprint variable, otherwise as sprint-lines; a second string naming a
# model as model-literal); each failure names its reason, so update the pin deliberately.
function Test-FloorBlock([string]$text) {
    $errs = $null
    $all = [System.Management.Automation.PSParser]::Tokenize($text, [ref]$errs)
    $sm = @($all | Where-Object { $_.Type -eq 'Comment' -and $_.Content.StartsWith('# Model-routing check') })
    $em = @($all | Where-Object { $_.Type -eq 'Comment' -and $_.Content.StartsWith('# Staleness check') })
    if ($sm.Count -ne 1 -or $em.Count -ne 1) { return 'markers-not-unique' }
    if ($em[0].Start -le $sm[0].Start) { return 'markers-out-of-order' }
    $t = @($all | Where-Object { $_.Start -gt $sm[0].Start -and $_.Start -lt $em[0].Start -and
                                $_.Type -notin @('Comment', 'NewLine', 'LineContinuation') })
    $msgA = 'sprint-close-guard: BLOCKING sprint S$sprintNum close commit.'
    $msgB = '$ts | close | S$sprintNum | $reviewedBy | PASS | step-7a reviewer artifact on the floor model'
    $nA = 0; $nB = 0; $nSwitch = 0; $nFloorAssign = 0; $nByAssign = 0; $nCompare = 0; $nClaude = 0
    $assignOps = @('=', '+=', '-=', '*=', '/=', '%=')
    for ($i = 0; $i -lt $t.Count; $i++) {
        $k = $t[$i]; $c = [string]$k.Content
        switch ($k.Type) {
            'Variable' {
                $scope = ''; $name = $c
                if ($c -match '^(?<s>[A-Za-z]+):(?<n>.*)$') { $scope = $Matches.s.ToLower(); $name = $Matches.n }
                if ($scope -in @('script', 'global', 'local', 'private', 'using', 'variable')) { return 'indirect-access' }
                if ($scope -eq 'env') {
                    if ($name -ne 'STATSTID_TELEMETRY_SUPPRESS') { return 'indirect-access' }
                    $nSwitch++
                }
                if ($name -eq 'sprintNum') { return 'sprint-used' }
                if ($name -eq 'acceptedReviewModels') { return 'model-list' }
                $next = if ($i + 1 -lt $t.Count) { $t[$i + 1] } else { $null }
                $isAssign = $next -and $next.Type -eq 'Operator' -and ($assignOps -contains [string]$next.Content)
                if ($isAssign -and $name -eq 'reviewFloor') {
                    $nFloorAssign++
                    $val = if ($i + 2 -lt $t.Count) { $t[$i + 2] } else { $null }
                    if (-not $val -or $val.Type -ne 'String' -or ([string]$val.Content) -notmatch '^claude-[a-z0-9.-]+$') { return 'floor-literal' }
                }
                if ($isAssign -and $name -eq 'reviewedBy') { $nByAssign++ }
                if ($name -eq 'reviewedBy' -and $next -and $next.Type -eq 'Operator' -and [string]$next.Content -eq '-ne' -and
                    $i + 2 -lt $t.Count -and $t[$i + 2].Type -eq 'Variable' -and [string]$t[$i + 2].Content -eq 'reviewFloor' -and
                    $i -ge 2 -and $t[$i - 2].Type -eq 'Keyword' -and [string]$t[$i - 2].Content -eq 'if' -and $t[$i - 1].Type -eq 'GroupStart' -and
                    $i + 3 -lt $t.Count -and $t[$i + 3].Type -eq 'GroupEnd') { $nCompare++ }
            }
            'String' {
                if ($c.IndexOf('sprintNum', [System.StringComparison]::OrdinalIgnoreCase) -ge 0) {
                    if ($c -ceq $msgA) { $nA++ } elseif ($c -ceq $msgB) { $nB++ } else { return 'sprint-used' }
                }
                if ($c.IndexOf('claude-', [System.StringComparison]::OrdinalIgnoreCase) -ge 0) { $nClaude++ }
            }
            'Operator' {
                $op = ($c -replace ('[' + [char]0x2013 + [char]0x2014 + [char]0x2015 + ']'), '-').ToLower()
                if ($op -match '^-[ci]?(not)?(contains|in)$') { return 'model-list' }
            }
            'Command' {
                if ($c -match '(^|\\)((Get|Set|New|Remove|Clear)-Variable|gv|sv|set|nv|rv|clv)$') { return 'indirect-access' }
            }
            'Member' {
                if ($c -in @('PSVariable', 'GetEnvironmentVariable', 'SetEnvironmentVariable', 'GetEnvironmentVariables')) { return 'indirect-access' }
            }
        }
    }
    if ($nA -ne 2 -or $nB -ne 1) { return 'sprint-lines' }
    if ($nSwitch -ne 1) { return 'env-switch' }
    if ($nFloorAssign -ne 1) { return 'floor-assign' }
    if ($nClaude -ne 1) { return 'model-literal' }
    if ($nByAssign -ne 1) { return 'reviewedBy-assign' }
    if ($nCompare -ne 1) { return 'floor-compare' }
    return 'ok'
}
$floorCheck = Test-FloorBlock $hookSource
$results += "T26 (the model-check block shows none of the pinned exception patterns, token-based static pin): $floorCheck $(if($floorCheck -eq 'ok'){'PASS'}else{'FAIL'})"

# ---------------------------------------------------------------------------
# T27-T28 - the review-floor waiver (S146, owner decision 2026-10-26: Fable was at its usage limit and the
# owner directed the reviews onto Opus 5.5). SPRINT-<N>-review-floor-WAIVED.md lifts the reviewer artifact's
# model check and nothing else; before it, the only way past that check was SPRINT-<N>-step7a-WAIVED.md, which
# lifts every gate.
# T27 is the discriminating test: the S99 Opus fixture that T21 blocks (here without the suffix) gets past the
# model check once the waiver exists, and fails if the hook's condition ignores the waiver. Its evidence is
# positive: the waiver line, the CI-health gate reached (only after the artifact loop), exit 0, and no
# review-floor message. It also pins that a waived close writes no telemetry: the S99 echo (T25's evidence) is
# absent, because the telemetry line lives inside the skipped check.
# T28 pins the "only": the same fixture and waiver with a stale reviewed-against-commit still blocks, with the
# staleness message for the reviewer artifact, not the review-floor one.
# The ledger gate runs after the model check, so give it the neutral log.
# ---------------------------------------------------------------------------
$env:STATSTID_SPRINTLOG_MOCK = $tmpLedgerLog
Set-Content -Path $codex    -Value "verdict: APPROVED`nreviewed-against-commit: $headShort" -Encoding UTF8
Set-Content -Path $reviewer -Value "reviewed-by-model: claude-opus-5-5`nverdict: APPROVED`nreviewed-against-commit: $headShort" -Encoding UTF8
Set-Content -Path $reviewFloorWaiver -Value "waiver rationale (test fixture): the Step 7a internal review ran on claude-opus-5-5 by the owner's direction" -Encoding UTF8
try {
    # T27: Opus review + review-floor waiver gets past the model check
    $r = Invoke-Hook $mock
    $waiverLine  = $r.Stderr -match 'has a review-floor waiver at .*SPRINT-99-review-floor-WAIVED\.md'
    $noFloor     = -not ($r.Stderr -match 'the review floor is')
    $ciReached   = $r.Stderr -match 'CI-health gate using MOCKED conclusion'
    $noTelemetry = -not ($r.Stderr -match 'telemetry suppressed')
    $ok = ($r.Exit -eq 0) -and $waiverLine -and $noFloor -and $ciReached -and $noTelemetry
    $results += "T27 (review-floor waiver lets an Opus review past the model check): exit=$($r.Exit) expect=0 waiver-line=$waiverLine no-floor-block=$noFloor ci-gate-reached=$ciReached no-telemetry=$noTelemetry $(if($ok){'PASS'}else{'FAIL'})"
    if (-not $ok) { $results += $r.Stderr }

    # T28: the waiver lifts only the floor check; a stale reviewed-against-commit still blocks
    Set-Content -Path $reviewer -Value "reviewed-by-model: claude-opus-5-5`nverdict: APPROVED`nreviewed-against-commit: $staleSha" -Encoding UTF8
    $r = Invoke-Hook $mock
    $waiverLine = $r.Stderr -match 'has a review-floor waiver at .*SPRINT-99-review-floor-WAIVED\.md'
    $staleBlock = ($r.Stderr -match 'Artifact is STALE') -and ($r.Stderr -match 'SPRINT-99-step7a-reviewer\.md')
    $noFloor    = -not ($r.Stderr -match 'the review floor is')
    $ok = ($r.Exit -eq 2) -and $waiverLine -and $staleBlock -and $noFloor
    $results += "T28 (review-floor waiver lifts only the floor: a stale Opus review still blocks): exit=$($r.Exit) expect=2 waiver-line=$waiverLine stale-block=$staleBlock no-floor-block=$noFloor $(if($ok){'PASS'}else{'FAIL'})"
    if (-not $ok) { $results += $r.Stderr }
} finally {
    Remove-Item $reviewFloorWaiver -ErrorAction SilentlyContinue
    Remove-Item Env:\STATSTID_SPRINTLOG_MOCK -ErrorAction SilentlyContinue
}

# ---------------------------------------------------------------------------
# T29-T30 - S147 post-close (FAIL-009 and its review).
# T29: a close commit written with a git global option before `commit` (`git -C <dir> commit`) is still detected:
# with no artifacts it must block on them. Before the fix the detector's `git\s+commit` let it through (exit 0).
# T30: the hook started from a SUBFOLDER of the checkout (.claude/reviews, where the Orchestrator's session had
# sat) resolves the checkout's top: with fresh valid artifacts it passes, reaching the CI-health gate. Before
# the fix it looked for .claude/reviews/.claude/reviews/SPRINT-99-* and blocked on "missing artifacts".
# ---------------------------------------------------------------------------
$env:STATSTID_SPRINTLOG_MOCK = $tmpLedgerLog
try {
    Remove-Item $codex,$reviewer,$waiver -ErrorAction SilentlyContinue
    $r = Invoke-Hook "git -C `"$repoRoot`" commit -m `"S99 TASK-9999: sprint close -- test`""
    $missing = $r.Stderr -match 'Missing required Step 7a review artifacts'
    $ok = ($r.Exit -eq 2) -and $missing
    $results += "T29 (a close commit written as git -C <dir> commit is detected): exit=$($r.Exit) expect=2 missing-artifacts=$missing $(if($ok){'PASS'}else{'FAIL'})"
    if (-not $ok) { $results += $r.Stderr }

    Set-Content -Path $codex    -Value "verdict: APPROVED`nreviewed-against-commit: $headShort" -Encoding UTF8
    Set-Content -Path $reviewer -Value $validContent -Encoding UTF8
    $r = Invoke-Hook $mock -workDir $reviewsDir
    $noMissing = -not ($r.Stderr -match 'Missing required Step 7a review artifacts')
    $ciReached = $r.Stderr -match 'CI-health gate using MOCKED conclusion'
    $ok = ($r.Exit -eq 0) -and $noMissing -and $ciReached
    $results += "T30 (started from a subfolder, the hook reads the checkout's top): exit=$($r.Exit) expect=0 artifacts-found=$noMissing ci-gate-reached=$ciReached $(if($ok){'PASS'}else{'FAIL'})"
    if (-not $ok) { $results += $r.Stderr }

    # T31-T33 (S147 post-close, FAIL-009 review cycle 2, Codex W1 / Fable W-1): the command can move the commit
    # away from the hook's working directory, and the gates must follow it. The hook starts in a folder OUTSIDE
    # any git checkout ($notRepo), so only following the command can find the S99 fixtures.
    # T31: `git -C "<repo>" commit` -> passes (before: gated in $notRepo, blocked on missing artifacts).
    # T32: `cd /c/<repo in Git Bash form> && git commit` -> passes (the Orchestrator's usual close shape).
    # T33: from the repo root, `git -C <a directory that does not exist> commit` -> BLOCKED as unresolvable
    #      (before: silently gated against the repo root, which has valid fixtures -> exit 0).
    $notRepo = Join-Path $env:TEMP 'statstid-guard-test-notrepo'
    New-Item -ItemType Directory -Force -Path $notRepo | Out-Null
    $repoBash = '/' + $repoRoot.Substring(0, 1).ToLower() + ($repoRoot.Substring(2) -replace '\\', '/')

    $r = Invoke-Hook "git -C `"$repoRoot`" commit -m `"S99 TASK-9999: sprint close -- test`"" -workDir $notRepo
    $ciReached = $r.Stderr -match 'CI-health gate using MOCKED conclusion'
    $ok = ($r.Exit -eq 0) -and $ciReached
    $results += "T31 (git -C <repo> commit from outside any checkout follows the -C): exit=$($r.Exit) expect=0 ci-gate-reached=$ciReached $(if($ok){'PASS'}else{'FAIL'})"
    if (-not $ok) { $results += $r.Stderr }

    $r = Invoke-Hook "cd $repoBash && git add -A && git commit -m `"S99 TASK-9999: sprint close -- test`"" -workDir $notRepo
    $ciReached = $r.Stderr -match 'CI-health gate using MOCKED conclusion'
    $ok = ($r.Exit -eq 0) -and $ciReached
    $results += "T32 (cd /c/<repo> && git commit from outside any checkout follows the cd): exit=$($r.Exit) expect=0 ci-gate-reached=$ciReached $(if($ok){'PASS'}else{'FAIL'})"
    if (-not $ok) { $results += $r.Stderr }

    $r = Invoke-Hook 'git -C "C:/statstid-guard-test/no such dir" commit -m "S99 TASK-9999: sprint close -- test"'
    $unresolved = $r.Stderr -match 'cannot find the directory the commit runs in'
    $ok = ($r.Exit -eq 2) -and $unresolved
    $results += "T33 (an unresolvable commit directory blocks instead of gating the wrong tree): exit=$($r.Exit) expect=2 unresolved-block=$unresolved $(if($ok){'PASS'}else{'FAIL'})"
    if (-not $ok) { $results += $r.Stderr }

    # T34 (cycle 3, Codex W1): a directory change the guard cannot read reliably (here a subshell whose cd does not
    # move the commit) BLOCKS, from the repo root with valid fixtures. Before: the scan followed the subshell's cd
    # and gated a tree the commit never touches; without the strict check the guard would pass (exit 0).
    $r = Invoke-Hook "(cd `"$notRepo`" && git status); git commit -m `"S99 TASK-9999: sprint close -- test`""
    $ambiguous = $r.Stderr -match 'in a way this guard does not follow'
    $ok = ($r.Exit -eq 2) -and $ambiguous
    $results += "T34 (a directory change the guard cannot read reliably blocks the close attempt): exit=$($r.Exit) expect=2 ambiguous-block=$ambiguous $(if($ok){'PASS'}else{'FAIL'})"
    if (-not $ok) { $results += $r.Stderr }

    # T35 (cycle 3, Fable NOTE-3): a plain close commit from a folder outside any git checkout BLOCKS as "not inside
    # a git checkout" (the branch had no test).
    $r = Invoke-Hook $mock -workDir $notRepo
    $notCheckout = $r.Stderr -match 'is not inside a git checkout'
    $ok = ($r.Exit -eq 2) -and $notCheckout
    $results += "T35 (a close commit from outside any checkout blocks): exit=$($r.Exit) expect=2 not-a-checkout=$notCheckout $(if($ok){'PASS'}else{'FAIL'})"
    if (-not $ok) { $results += $r.Stderr }

    # T36 (cycle 3, Fable W-2): a path .NET Framework cannot parse ('|' inside the quoted cd target) BLOCKS with a
    # reason. Before: IsPathRooted threw, the hook ended with exit 1, and Claude Code let the commit through.
    $r = Invoke-Hook "cd `"C:\statstid-guard-test|bad`"; git commit -m `"S99 TASK-9999: sprint close -- test`""
    $resolveError = $r.Stderr -match 'could not resolve the directory the commit runs in'
    $ok = ($r.Exit -eq 2) -and $resolveError
    $results += "T36 (an error while resolving the commit's directory blocks instead of letting the commit through): exit=$($r.Exit) expect=2 resolve-error-block=$resolveError $(if($ok){'PASS'}else{'FAIL'})"
    if (-not $ok) { $results += $r.Stderr }

    # T37-T39 (cycle 4, Codex W1-W2 / Fable W-1, NOTE-6): from the repo root with valid fixtures, each of these
    # commits somewhere the gates did not read, and passed (exit 0) before the fix; now each blocks.
    # T37: two commits in one command, a cd between them.
    $r = Invoke-Hook "git commit -m `"x`" && cd `"$notRepo`" && git commit -m `"S99 TASK-9999: sprint close -- test`""
    $multi = $r.Stderr -match 'more than one git commit'
    $ok = ($r.Exit -eq 2) -and $multi
    $results += "T37 (two commits in one close command block): exit=$($r.Exit) expect=2 multi-commit-block=$multi $(if($ok){'PASS'}else{'FAIL'})"
    if (-not $ok) { $results += $r.Stderr }

    # T38: PowerShell's chdir alias before the commit.
    $r = Invoke-Hook "chdir `"$notRepo`"; git commit -m `"S99 TASK-9999: sprint close -- test`""
    $chdirBlock = $r.Stderr -match 'in a way this guard does not follow'
    $ok = ($r.Exit -eq 2) -and $chdirBlock
    $results += "T38 (a chdir before the commit blocks): exit=$($r.Exit) expect=2 chdir-block=$chdirBlock $(if($ok){'PASS'}else{'FAIL'})"
    if (-not $ok) { $results += $r.Stderr }

    # T39: the repository named through the environment.
    $r = Invoke-Hook "GIT_WORK_TREE=`"$notRepo`" git commit -m `"S99 TASK-9999: sprint close -- test`""
    $envBlock = $r.Stderr -match 'in a way this guard does not follow'
    $ok = ($r.Exit -eq 2) -and $envBlock
    $results += "T39 (GIT_WORK_TREE= before the commit blocks): exit=$($r.Exit) expect=2 git-env-block=$envBlock $(if($ok){'PASS'}else{'FAIL'})"
    if (-not $ok) { $results += $r.Stderr }
} finally {
    Remove-Item Env:\STATSTID_SPRINTLOG_MOCK -ErrorAction SilentlyContinue
    if ($notRepo) { Remove-Item $notRepo -Recurse -Force -ErrorAction SilentlyContinue }
}

# ---------------------------------------------------------------------------
# T40 on (S158, QUAL-326) - the guard asks about K: its run, master inside it, no source beside it, reviews that
# approve it; and it leaves a record. Add-Case runs the guard once and wants an exit code, texts that must be
# there and texts that must not. A failing case prints the guard's whole output.
# ---------------------------------------------------------------------------
$env:STATSTID_SPRINTLOG_MOCK = $tmpLedgerLog
Set-Content -Path (Join-Path $tmpSprints "SPRINT-99.md") -Value $cleanLine -Encoding UTF8
$verdictWaiver  = Join-Path $reviewsDir "SPRINT-99-verdict-WAIVED.md"
$sourceWaiver   = Join-Path $reviewsDir "SPRINT-99-source-WAIVED.md"
$worktreeWaiver = Join-Path $reviewsDir "SPRINT-99-worktree-WAIVED.md"

function Add-Line([string]$id, [string]$label, [bool]$ok, [string]$detail, [string]$output = '') {
    $script:results += "$id ($label): $detail $(if($ok){'PASS'}else{'FAIL'})"
    if (-not $ok -and $output) { $script:results += $output }
}
function Add-Case([string]$id, [string]$label, [int]$expect, [string[]]$has = @(), [string[]]$hasNot = @(), [string]$dir = $repoRoot) {
    Remove-Item $asked -ErrorAction SilentlyContinue
    $r = Invoke-Hook $mock -workDir $dir
    $lack  = @($has    | Where-Object { $r.Stderr -notmatch $_ })
    $extra = @($hasNot | Where-Object { $r.Stderr -match $_ })
    Add-Line $id $label (($r.Exit -eq $expect) -and -not $lack -and -not $extra) "exit=$($r.Exit) expect=$expect lacks=[$($lack -join '; ')] has-wrongly=[$($extra -join '; ')]" $r.Stderr
}
function Set-Reviews([string]$codexText, [string]$reviewerText) {
    Set-Content -Path $codex -Value $codexText -Encoding UTF8
    Set-Content -Path $reviewer -Value $reviewerText -Encoding UTF8
}
$goodCodex    = "verdict: APPROVED`nreviewed-against-commit: $headSha"
$goodReviewer = "reviewed-by-model: claude-fable-5-2`nverdict: APPROVED`nreviewed-against-commit: $headSha"
Set-Reviews $goodCodex $goodReviewer
Set-GoodNetwork $headSha

# --- K's run ---
Add-Case 'T40' 'everything in order passes, and the summary names every gate' 0 @("K $headSha \| ALLOWED", 'reviews=ok; ci-pending=ok; source=ok; worktrees=ok; ledger=ok; master in K=ok; K''s run=ok', 'run 1 completed success', "master $headSha")
Set-Answer 'gh' "[$(New-Run $headSha 'in_progress' '')]"
Add-Case 'T41' "K's run still running blocks" 2 @('NOT FINISHED', $headSha)
Set-Answer 'gh' "[$(New-Run $headSha 'completed' 'cancelled')]"
Add-Case 'T42' "K's run cancelled blocks" 2 @('NOT GREEN.*cancelled', $headSha)
Set-Answer 'gh' '[]'
Add-Case 'T43' 'K without a run blocks' 2 @('MISSING', $headSha)
Set-Answer 'gh' "[$(New-Run $headSha 'completed' 'success' '2026-01-01T10:00:00Z' 'StatsTid CI' 1),$(New-Run $headSha 'in_progress' '' '2026-01-01T11:00:00Z' 'StatsTid CI' 2)]"
Add-Case 'T44' 'an older green run beside a newer running one blocks' 2 @('NOT FINISHED')
Set-Answer 'gh' "[$(New-Run $headSha 'completed' 'failure' '2026-01-01T10:00:00Z' 'StatsTid CI' 1),$(New-Run $headSha 'completed' 'success' '2026-01-01T11:00:00Z' 'StatsTid CI' 2)]"
Add-Case 'T45' 'an older red run beside a newer green one passes' 0 @('run 2 completed success')
Set-Answer 'gh' "[$(New-Run $headSha 'completed' 'success' '2026-01-01T10:00:00Z' 'Claude Code')]"
Add-Case 'T46' 'a green run of another workflow does not count' 2 @('MISSING')
Set-Answer 'gh' "[$(New-Run $staleSha 'completed' 'success')]"
Add-Case 'T47' 'a green run of another commit does not count' 2 @('MISSING')
Set-Answer 'gh' 'oops'
Add-Case 'T48' 'an unreadable answer from GitHub blocks' 2 @('cannot be read')
Set-GoodNetwork $headSha

# --- the head of the review files ---
Set-Reviews ($goodCodex -replace 'APPROVED', 'BLOCKED') $goodReviewer
Add-Case 'T49' 'Codex BLOCKED blocks' 2 @("verdict 'BLOCKED'", 'step7a-codex')
Set-Reviews $goodCodex ($goodReviewer -replace 'APPROVED', 'REFUSED')
Add-Case 'T50' 'the reviewer REFUSED blocks' 2 @("verdict 'REFUSED'", 'step7a-reviewer')
Set-Reviews ($goodCodex -replace 'APPROVED', 'FINE') $goodReviewer
Add-Case 'T51' 'an unknown verdict blocks' 2 @("verdict 'FINE'")
Set-Reviews "$goodCodex`nverdict: BLOCKED" $goodReviewer
Add-Case 'T52' 'two verdicts in the head block' 2 @('holds 2 verdict lines')
Set-Reviews ($goodCodex -replace 'APPROVED', 'APPROVED-WITH-WARNINGS (0 BLOCKER, 2 WARNING)') ($goodReviewer -replace 'APPROVED', 'CLOSE-WITH-WARNINGS')
Add-Case 'T53' 'the first word decides: warnings pass' 0
Set-Reviews "$goodCodex`n`nEarlier cycle:`nverdict: BLOCKED" "$goodReviewer`n`n``````n verdict: BLOCKED"
Add-Case 'T54' 'a quoted BLOCKED further down does not block' 0
Set-Reviews "reviewed-against-commit: $headSha`n`nverdict: APPROVED" $goodReviewer
Add-Case 'T55' 'APPROVED only further down blocks' 2 @('holds 0 verdict lines')
Set-Reviews $goodCodex "verdict: APPROVED`nreviewed-against-commit: $headSha`n`nreviewed-by-model: claude-fable-5-2"
Add-Case 'T56' 'the model only further down blocks' 2 @('lacks a "reviewed-by-model:" line')
Set-Reviews "verdict: APPROVED`n`nreviewed-against-commit: $headSha" $goodReviewer
Add-Case 'T57' 'the commit only further down blocks' 2 @('missing "reviewed-against-commit:" line')

# --- waivers ---
Set-Reviews ($goodCodex -replace 'APPROVED', 'BLOCKED') $goodReviewer
Set-Content -Path $verdictWaiver -Value 'reason: test' -Encoding UTF8
Add-Case 'T58' 'the verdict waiver lets BLOCKED through and is named' 0 @("reviews=ok, verdict 'BLOCKED' WAIVED")
Remove-Item $verdictWaiver
Set-Reviews $goodCodex $goodReviewer
$env:STATSTID_STATUS_MOCK = " M src/a.cs"
Set-Content -Path $untrackedWaiver -Value 'reason: test' -Encoding UTF8
Add-Case 'T59' 'the waiver for new files does not let a changed one through' 2 @(' M src/a\.cs', 'source-WAIVED')
Remove-Item $untrackedWaiver
Set-Content -Path $sourceWaiver -Value 'reason: test' -Encoding UTF8
Add-Case 'T60' 'the source waiver does, and names the file' 0 @('let through by .* M src/a\.cs', 'source=ok, 1 changed WAIVED')
$env:STATSTID_STATUS_MOCK = "?? src/b.cs"; $env:STATSTID_UNTRACKED_MOCK = 'src/b.cs'
Add-Case 'T61' 'the source waiver does not let a new file through' 2 @('\?\? src/b\.cs')
Remove-Item $sourceWaiver
$env:STATSTID_STATUS_MOCK = 'clean'; $env:STATSTID_UNTRACKED_MOCK = 'clean'

# An empty waiver of any kind does not count. Each kind meets the fault it could have waived.
$kinds = [ordered]@{
    'step7a'       = { Remove-Item $codex }
    'verdict'      = { Set-Reviews ($goodCodex -replace 'APPROVED', 'BLOCKED') $goodReviewer }
    'review-floor' = { Set-Reviews $goodCodex ($goodReviewer -replace 'fable-5-2', 'opus-5-5') }
    'ci-pending'   = { foreach ($n in 98, 99) { Set-Content -Path (Join-Path $tmpSprints "SPRINT-$n.md") -Value $ciPendingLine -Encoding UTF8 } }
    'untracked'    = { $env:STATSTID_STATUS_MOCK = '?? src/b.cs'; $env:STATSTID_UNTRACKED_MOCK = 'src/b.cs' }
    'source'       = { $env:STATSTID_STATUS_MOCK = ' M src/a.cs' }
    'worktree'     = { $env:STATSTID_WORKTREE_MOCK = 'C:/left/behind' }
    'ledger'       = { Set-Content -Path $mockLog -Value 'TASK-9901 has no ledger.' -Encoding UTF8; $env:STATSTID_SPRINTLOG_MOCK = $mockLog }
    'ci-health'    = { Set-Answer 'gh' '[]' }
}
$wrong = @(); $emptyOut = ''; $blank = $false
foreach ($kind in $kinds.Keys) {
    $file = Join-Path $reviewsDir "SPRINT-99-$kind-WAIVED.md"
    & $kinds[$kind]
    # Blank text for every other kind, a file of zero bytes for the rest.
    if ($blank) { Set-Content -Path $file -Value "  `n" -Encoding UTF8 } else { [System.IO.File]::WriteAllBytes($file, @()) }
    $blank = -not $blank
    $r = Invoke-Hook $mock
    if ($r.Exit -ne 2 -or $r.Stderr -notmatch 'holds no reason') { $wrong += "$kind=$($r.Exit)"; $emptyOut += $r.Stderr }
    Remove-Item $file
    Set-Reviews $goodCodex $goodReviewer
    foreach ($n in 98, 99) { Set-Content -Path (Join-Path $tmpSprints "SPRINT-$n.md") -Value $cleanLine -Encoding UTF8 }
    $env:STATSTID_STATUS_MOCK = 'clean'; $env:STATSTID_UNTRACKED_MOCK = 'clean'; $env:STATSTID_WORKTREE_MOCK = 'clean'
    $env:STATSTID_SPRINTLOG_MOCK = $tmpLedgerLog
    Set-GoodNetwork $headSha
}
Add-Line 'T62' 'an empty waiver does not count, all nine kinds' (-not $wrong) "wrong=[$($wrong -join '; ')]" $emptyOut

# --- the network: not asked, asked too late, and never before a local gate ---
Set-Answer 'remote' "$headSha`trefs/heads/master`n" 128 'fatal: unable to access'
Set-Answer 'gh' "[$(New-Run $headSha 'completed' 'success')]" 1 'error connecting'
Add-Case 'T63' 'a bad exit status counts as not asked, however good the text; allowed with a note' 0 @('COULD NOT ASK the remote.*unable to access', 'COULD NOT ASK GitHub.*error connecting', 'master in K=could not ask; K''s run=could not ask')
$env:STATSTID_STATUS_MOCK = " M src/a.cs"
Remove-Item $asked -ErrorAction SilentlyContinue
$r = Invoke-Hook $mock
$questions = if (Test-Path $asked) { @(Get-Content $asked).Count } else { 0 }
Add-Line 'T64' 'a local gate blocks before the network is asked at all' (($r.Exit -eq 2) -and ($r.Stderr -match ' M src/a\.cs') -and ($questions -eq 0)) "exit=$($r.Exit) expect=2 questions=$questions" $r.Stderr
$env:STATSTID_STATUS_MOCK = 'clean'
Set-GoodNetwork $headSha
$env:STATSTID_REMOTE_EXE_MOCK = Join-Path $mockDir 'not there.exe'
Add-Case 'T65' 'a program that does not exist counts as not asked' 0 @('master in K=could not ask; K''s run=ok')

# A slow answer: a real program (cmd) that starts another (powershell), which starts a third (ping).
$pidFile = Join-Path $mockDir 'pids.txt'
[System.IO.File]::WriteAllText((Join-Path $mockDir 'slow.ps1'), '$c = Start-Process ping -ArgumentList "-n 180 127.0.0.1" -WindowStyle Hidden -PassThru; "$PID $($c.Id)" | Set-Content (Join-Path $PSScriptRoot "pids.txt"); Start-Sleep 180')
[System.IO.File]::WriteAllText((Join-Path $mockDir 'slow.cmd'), "@powershell -NoProfile -ExecutionPolicy Bypass -File `"%~dp0slow.ps1`"`r`n")
$env:STATSTID_REMOTE_EXE_MOCK = Join-Path $mockDir 'slow.cmd'
$clock = [System.Diagnostics.Stopwatch]::StartNew()
$r = Invoke-Hook $mock
$seconds = [int]$clock.Elapsed.TotalSeconds
$slowPids = @((Get-Content $pidFile -ErrorAction SilentlyContinue) -split ' ' | Where-Object { $_ })
$alive = @($slowPids | Where-Object { Get-Process -Id $_ -ErrorAction SilentlyContinue })
$ok = ($r.Exit -eq 0) -and ($r.Stderr -match 'no answer within 15 seconds') -and ($seconds -ge 15) -and ($seconds -lt 40) -and ($slowPids.Count -eq 2) -and ($alive.Count -eq 0)
Add-Line 'T66' 'a slow answer is stopped with everything it started, and the guard says so in time' $ok "exit=$($r.Exit) expect=0 seconds=$seconds started=$($slowPids.Count) alive=$($alive.Count)" $r.Stderr
foreach ($p in $alive) { Stop-Process -Id $p -Force -ErrorAction SilentlyContinue }
$env:STATSTID_REMOTE_EXE_MOCK = Join-Path $mockDir 'remote.cmd'

# The function itself: a .cmd in a folder with a space, a quoted argument, output and errors apart, the status.
$fn = [System.Management.Automation.Language.Parser]::ParseInput($hookSource, [ref]$null, [ref]$null).FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Invoke-Bounded' }, $true)
$answer = $null
if (@($fn).Count -eq 1) {
    . ([scriptblock]::Create($fn[0].Extent.Text))
    [System.IO.File]::WriteAllText((Join-Path $mockDir 'echo.cmd'), "@echo off`r`necho first=%1`r`necho second=%~2`r`necho to-stderr 1>&2`r`nexit /b 7`r`n")
    $answer = Invoke-Bounded (Join-Path $mockDir 'echo.cmd') 'one "two words"'
}
$ok = $answer -and $answer.Asked -and ($answer.ExitCode -eq 7) -and ($answer.Out -match 'first=one\s+second=two words') -and ($answer.Out -notmatch 'to-stderr') -and ($answer.Why -match 'to-stderr')
Add-Line 'T67' 'quotes, output, errors and status survive the start of a .cmd file' ([bool]$ok) "asked=$($answer.Asked) exit=$($answer.ExitCode)"

# --- a throwaway repository: real git, no prepared file list ---
$testRepo = Join-Path $env:TEMP 'statstid guard test repo'
Remove-Item $testRepo -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $testRepo | Out-Null
function Invoke-TestGit([string]$arguments) {
    $p = Start-Process git -ArgumentList "-C `"$testRepo`" -c user.name=t -c user.email=t@example.invalid -c core.autocrlf=false $arguments" -NoNewWindow -Wait -PassThru -RedirectStandardOutput (Join-Path $mockDir 'git.out') -RedirectStandardError (Join-Path $mockDir 'git.err')
    if ($p.ExitCode -ne 0) { throw "test repository: git $arguments failed: $(Get-Content (Join-Path $mockDir 'git.err') -Raw)" }
    return "$(Get-Content (Join-Path $mockDir 'git.out') -Raw)".Trim()
}
function Set-TestFile([string]$path, [string]$text) {
    $full = Join-Path $testRepo $path
    New-Item -ItemType Directory -Force -Path (Split-Path $full -Parent) | Out-Null
    [System.IO.File]::WriteAllText($full, $text)
}
[void](Invoke-TestGit 'init -q')
Set-TestFile '.gitignore' ".claude/reviews/`n.claude/telemetry/`n"
foreach ($f in 'src/a.cs', 'src/b.cs', 'docs/api/openapi.json', 'docs/sprints/SPRINT-99.md', '.claude/plans/p.md', 'notes/n.cs') { Set-TestFile $f "text of $f, long enough for git to see a move`n" }
[void](Invoke-TestGit 'add -A'); [void](Invoke-TestGit 'commit -q -m first')
$repoK = Invoke-TestGit 'rev-parse HEAD'
[void](Invoke-TestGit 'commit -q --allow-empty -m later')
$notInK = Invoke-TestGit 'rev-parse HEAD'
[void](Invoke-TestGit "reset -q --hard $repoK")
Set-TestFile '.claude/reviews/SPRINT-99-step7a-codex.md' ($goodCodex -replace $headSha, $repoK)
Set-TestFile '.claude/reviews/SPRINT-99-step7a-reviewer.md' ($goodReviewer -replace $headSha, $repoK)
Set-GoodNetwork $repoK
Remove-Item Env:\STATSTID_STATUS_MOCK, Env:\STATSTID_UNTRACKED_MOCK

$undo = { [void](Invoke-TestGit 'reset -q --hard'); [void](Invoke-TestGit 'clean -fdq') }
Set-TestFile 'docs/sprints/SPRINT-99.md' 'changed'; Set-TestFile '.claude/plans/new.md' 'new'; [void](Invoke-TestGit 'add -A')
Add-Case 'T68' 'changed records do not block' 0 @('source=ok;') @() $testRepo
& $undo; Set-TestFile 'src/a.cs' 'changed'
Add-Case 'T69' 'a changed source file blocks' 2 @(' M src/a\.cs') @() $testRepo
[void](Invoke-TestGit 'add -A')
Add-Case 'T70' 'a staged source file blocks' 2 @('M  src/a\.cs') @() $testRepo
& $undo; Remove-Item (Join-Path $testRepo 'src/a.cs')
Add-Case 'T71' 'a deleted source file blocks' 2 @(' D src/a\.cs') @() $testRepo
& $undo; Set-TestFile 'src/deep/new.cs' 'new'
Add-Case 'T72' 'a new source file blocks' 2 @('\?\? src/deep/new\.cs') @() $testRepo
& $undo; Set-TestFile 'docs/api/openapi.json' 'changed'
Add-Case 'T73' 'a changed file that CI checks under docs blocks' 2 @('docs/api/openapi\.json') @() $testRepo
& $undo; [void](Invoke-TestGit 'mv src/b.cs notes/b.cs')
Add-Case 'T74' 'a file moved out of src blocks' 2 @('D  src/b\.cs') @() $testRepo
& $undo; [void](Invoke-TestGit 'mv notes/n.cs src/n.cs')
Add-Case 'T75' 'a file moved into src blocks' 2 @('A  src/n\.cs') @() $testRepo
& $undo

# --- master in K ---
Set-Answer 'remote' "$notInK`trefs/heads/master`n"
Add-Case 'T76' 'master with a commit K lacks blocks and names both' 2 @('has commits that K does not have', $notInK, $repoK) @() $testRepo
$unknown = 'f' * 40
Set-Answer 'remote' "$unknown`trefs/heads/master`n"
Add-Case 'T77' 'a tip unknown here blocks and names both' 2 @('cannot be proven', $unknown, $repoK) @() $testRepo
Set-GoodNetwork $repoK
$env:STATSTID_ANCESTRY_MOCK = 'error'
Add-Case 'T78' 'git failing on the question blocks, with both commits known' 2 @('cannot be proven', $repoK) @() $testRepo
Remove-Item Env:\STATSTID_ANCESTRY_MOCK
Set-Answer 'remote' ''
Add-Case 'T79' 'an answer without a master blocks' 2 @('not with one readable tip') @() $testRepo
Set-Answer 'remote' '<html>sign in</html>'
Add-Case 'T80' 'an unreadable answer blocks' 2 @('not with one readable tip') @() $testRepo
Set-GoodNetwork $repoK

# --- the record, really written, in the throwaway repository ---
$savedProjectDir = $env:CLAUDE_PROJECT_DIR
Remove-Item Env:\STATSTID_TELEMETRY_SUPPRESS
$env:CLAUDE_PROJECT_DIR = $testRepo
$recordFile = Join-Path $testRepo '.claude/telemetry/close-guard.log'
function Read-Record { if (Test-Path $recordFile) { @(Get-Content $recordFile | Where-Object { $_.Trim() }) } else { @() } }
try {
    $r = Invoke-Hook $mock -workDir $testRepo
    $lines = @(Read-Record)
    $pids = @($lines | ForEach-Object { if ($_ -match '\| (pid \d+) \|') { $matches[1] } } | Select-Object -Unique)
    $ok = ($r.Exit -eq 0) -and ($lines.Count -eq 2) -and ($pids.Count -eq 1) -and ($lines[0] -match 'started$') -and ($lines[1] -match "K $repoK \| ALLOWED \| .*K's run=ok \| run 1 completed success \| master $repoK \| \d+ s$")
    Add-Line 'T81' 'an allowed close leaves "started" and a complete line' $ok "exit=$($r.Exit) lines=$($lines.Count)" ($lines -join "`n")

    Remove-Item $recordFile -ErrorAction SilentlyContinue
    Set-Answer 'gh' '[]'
    $r = Invoke-Hook $mock -workDir $testRepo
    $lines = @(Read-Record)
    $ok = ($r.Exit -eq 2) -and ($lines.Count -eq 2) -and ($lines[1] -match "K $repoK \| BLOCKED \| reviews=ok.*; ci-pending=ok.*; source=ok.*; worktrees=ok.*; ledger=ok.*; master in K=ok; K's run=BLOCKED")
    Add-Line 'T82' 'a blocked close leaves a complete line that names the gate' $ok "exit=$($r.Exit) lines=$($lines.Count)" ($lines -join "`n")

    # T85: a path no file system accepts makes Test-Path throw inside the ledger gate.
    $keepLog = $env:STATSTID_SPRINTLOG_MOCK
    $env:STATSTID_SPRINTLOG_MOCK = 'C:\<no such>|path'
    Remove-Item $recordFile -ErrorAction SilentlyContinue
    $r = Invoke-Hook $mock -workDir $testRepo
    $lines = @(Read-Record)
    $env:STATSTID_SPRINTLOG_MOCK = $keepLog
    $ok = ($r.Exit -eq 2) -and ($lines.Count -eq 2) -and ($lines[1] -match "BLOCKED by an error in the guard, line \d+") -and ($lines[1] -match "ledger=BLOCKED; master in K=not reached")
    Add-Line 'T85' 'an error in the guard itself blocks and is recorded' $ok "exit=$($r.Exit) lines=$($lines.Count)" ($lines -join "`n")

    Remove-Item $recordFile -ErrorAction SilentlyContinue
    $env:STATSTID_REMOTE_EXE_MOCK = Join-Path $mockDir 'slow.cmd'
    $r = Invoke-Hook $mock -workDir $testRepo -stopAfter 8
    $lines = @(Read-Record)
    $ok = ($r.Exit -eq 'stopped') -and ($lines.Count -eq 1) -and ($lines[0] -match 'started$')
    Add-Line 'T83' 'a guard that is stopped halfway leaves only "started"' $ok "exit=$($r.Exit) lines=$($lines.Count)" ($lines -join "`n")

    Remove-Item $recordFile -ErrorAction SilentlyContinue
    $loud = @()
    foreach ($c in 'git status', 'git commit -m "S99 TASK-9999: ordinary work"', 'dotnet build') {
        $r = Invoke-Hook $c -workDir $testRepo
        if ($r.Exit -ne 0 -or $r.Stderr) { $loud += "$c -> $($r.Exit) $($r.Stderr)" }
    }
    Add-Line 'T84' 'ordinary commands and commits pass without a word or a record' ((-not $loud) -and (@(Read-Record).Count -eq 0)) "loud=[$($loud -join '; ')]"
} finally {
    $env:STATSTID_TELEMETRY_SUPPRESS = '1'
    if ($savedProjectDir) { $env:CLAUDE_PROJECT_DIR = $savedProjectDir } else { Remove-Item Env:\CLAUDE_PROJECT_DIR -ErrorAction SilentlyContinue }
}

} finally {
    # Cleanup - the outer finally, so it runs on success and on abort alike. The saved waiver goes back FIRST, in
    # its own try, so no cleanup error can stand between it and its restore; the fixture cleanup runs in that
    # try's finally. Paths are filtered for $null: a run that aborted early has not defined all of them, and
    # Remove-Item fails on a $null path even with -ErrorAction SilentlyContinue.
    try {
        # S146: a review-floor waiver saved at the top goes back byte for byte.
        Remove-Item $reviewFloorWaiver -ErrorAction SilentlyContinue
        if ($null -ne $savedReviewFloorWaiver) { [System.IO.File]::WriteAllBytes($reviewFloorWaiver, $savedReviewFloorWaiver) }
    } finally {
        $fixtures = @($codex,$reviewer,$waiver,$ciHealthWaiver,$ciPendingWaiver,$untrackedWaiver,$ledgerWaiver,$mockLog) | Where-Object { $_ }
        if ($fixtures) { Remove-Item $fixtures -ErrorAction SilentlyContinue }
        if ($tmpSprints) { Remove-Item $tmpSprints -Recurse -Force -ErrorAction SilentlyContinue }
        if ($tmpLedgerLog) { Remove-Item $tmpLedgerLog -ErrorAction SilentlyContinue }   # S145 Step 7a cycle 3 (Opus N3-4): left behind since S141
        foreach ($d in @($mockDir, $testRepo)) { if ($d) { Remove-Item $d -Recurse -Force -ErrorAction SilentlyContinue } }
        foreach ($k in @('verdict', 'source', 'worktree')) { Remove-Item (Join-Path $reviewsDir "SPRINT-99-$k-WAIVED.md") -ErrorAction SilentlyContinue }
        foreach ($v in @('REMOTE_EXE_MOCK', 'GH_EXE_MOCK', 'STATUS_MOCK', 'ANCESTRY_MOCK')) { Remove-Item "Env:\STATSTID_$v" -ErrorAction SilentlyContinue }
        Remove-Item Env:\STATSTID_CI_HEALTH_MOCK -ErrorAction SilentlyContinue
        Remove-Item Env:\STATSTID_SPRINTS_DIR -ErrorAction SilentlyContinue
        Remove-Item Env:\STATSTID_UNTRACKED_MOCK -ErrorAction SilentlyContinue
        Remove-Item Env:\STATSTID_WORKTREE_MOCK -ErrorAction SilentlyContinue
        Remove-Item Env:\STATSTID_TELEMETRY_SUPPRESS -ErrorAction SilentlyContinue
        Remove-Item Env:\STATSTID_SPRINTLOG_MOCK -ErrorAction SilentlyContinue
        Remove-Item Env:\STATSTID_TELEMETRY_LOG_MOCK -ErrorAction SilentlyContinue
    }
}

Write-Output $results
$failed = $results | Where-Object { $_ -cmatch '^T\d+ .* FAIL$' }   # cycle 4, Fable NOTE-5: a test's own FAIL line only, mirroring the PASS rule (a label saying "failing" once read as red)
if ($failed) { Write-Output ""; Write-Output "FAILURES PRESENT"; exit 1 }
# S145 Step 7a (Codex W1; Opus N-D at cycle 2): a skipped test is not a passed one, and "ALL" means the
# full count of PASS lines, not merely the absence of FAIL. $expected: T1-T22 and T25-T39 (T23-T24 were deleted,
# R-139; T27-T28 added in S146 for the review-floor waiver; T29-T39 after S147, FAIL-009), and T40 on (S158).
$expected = 83
$skipped = @($results | Where-Object { $_ -cmatch 'SKIPPED' })   # case-sensitive: only the explicit "SKIPPED" marker counts
$passed  = @($results | Where-Object { $_ -match '^T\d+ .* PASS$' })
Write-Output ""
if ($skipped.Count -gt 0 -or $passed.Count -ne $expected) { Write-Output "$($passed.Count) OF $expected PASS LINES, $($skipped.Count) SKIPPED LINE(S); NOT ALL $expected RAN"; exit 1 }
else { Write-Output "ALL $expected TESTS PASSED ($($passed.Count) PASS lines)" }
