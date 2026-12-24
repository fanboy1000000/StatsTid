# sprint-close-guard.ps1
#
# PreToolUse hook on Bash | PowerShell tools. Blocks sprint-close git-commit
# commands unless Step 7a review artifacts approve K, the source is exactly K, and K's own CI run is green.
# K is HEAD at the close: the last version with code in it, and the parent of the close commit.
#
# Required artifacts per sprint N:
#   .claude/reviews/SPRINT-{N}-step7a-codex.md
#   .claude/reviews/SPRINT-{N}-step7a-reviewer.md
# Each carries, in its HEAD (the lines before the first blank line), exactly one `verdict:` line that approves
# and a `reviewed-against-commit:` line. Nothing below the first blank line is read.
#
# Waiver (use sparingly). The file must hold a reason: an empty one does not count.
#   .claude/reviews/SPRINT-{N}-step7a-WAIVED.md   -> bypasses ALL close gates
#   .claude/reviews/SPRINT-{N}-ci-health-WAIVED.md -> bypasses the two network gates only (master in K, K's CI run)
#   .claude/reviews/SPRINT-{N}-verdict-WAIVED.md   -> lets a verdict through that does not approve
#   .claude/reviews/SPRINT-{N}-source-WAIVED.md    -> lets changed, staged or deleted source files through
#   .claude/reviews/SPRINT-{N}-ci-pending-WAIVED.md -> bypasses the consecutive-CI-pending gate only
#   .claude/reviews/SPRINT-{N}-untracked-WAIVED.md -> lets new (untracked) source files through, nothing else
#   .claude/reviews/SPRINT-{N}-worktree-WAIVED.md  -> bypasses the worktree-teardown gate only
#   .claude/reviews/SPRINT-{N}-ledger-WAIVED.md    -> bypasses the task-ledger gate only
#   .claude/reviews/SPRINT-{N}-review-floor-WAIVED.md -> bypasses the Step 7a internal artifact's review-floor model check only
#     (S146, owner decision 2026-10-26: Fable was at its usage limit and the owner directed the reviews onto Opus 5.5.)
#
# Why this exists: post-S35 governance change (commit a094630) requires
# Codex + Reviewer dual-lens at every sprint-end. Advisory memory + WORKFLOW.md
# edits were silently bypassed at S36 close. This hook makes the gate mechanical.
#
# Two gates about CI:
#   (1) K'S RUN (S63; since S158 it asks about K, QUAL-326): master's tip on the remote must be contained in K,
#       and the newest "StatsTid CI" run of K must be finished and green. A pull-request run tests K together
#       with master, so it speaks for K only when K already contains master. Red, running, cancelled or missing
#       blocks. A remote or GitHub that cannot be asked allows with a note (FAIL-009).
#       Test seams, S99 only: STATSTID_REMOTE_EXE_MOCK and STATSTID_GH_EXE_MOCK name a program that is started
#       in place of git and gh, through the same code; STATSTID_ANCESTRY_MOCK=error fails the ancestry question.
#   (2) CONSECUTIVE-CI-PENDING: one Docker-down close may record "CI-pending" on
#       its `**Test Verified**` header line; a SECOND consecutive one requires an
#       explicit waiver. Three consecutive CI-pending closes (S61/S62/S63) is how
#       the Docker-gated suite went locally unverified for weeks. Line-anchored to
#       the Test Verified row so narrative mentions of "CI-pending" don't trigger.
#       Test seam: $env:STATSTID_SPRINTS_DIR overrides the docs/sprints directory.
#
# Order: every local gate first, then the two network questions, each with a time limit of its own. Claude Code
# stops this hook after 60 seconds and then lets the commit through, so a slow network must not hide a local gate.
#
# Record: .claude/telemetry/close-guard.log gets "started", and at the end one complete line with the outcome of
# every gate. "started" alone means a crash or a stop: nothing is proven. The Orchestrator reads it before
# master is pushed (docs/WORKFLOW.md, step 7).
#
# What it does not see: ignored files, `git commit --amend`, a command that edits a file and commits it in one go.

$ErrorActionPreference = 'Stop'

# --- Input ----------------------------------------------------------------

$rawInput = [Console]::In.ReadToEnd()
if ([string]::IsNullOrWhiteSpace($rawInput)) {
    exit 0  # no payload, nothing to gate
}

# Strip UTF-8 BOM if present (defensive; Claude Code stdin shouldn't include one
# but the cost of tolerance is one trim and one branch)
if ($rawInput.Length -gt 0 -and $rawInput[0] -eq [char]0xFEFF) {
    $rawInput = $rawInput.Substring(1)
}

try {
    $payload = $rawInput | ConvertFrom-Json
} catch {
    # Fail-open on parse error (don't block on hook-internal bugs)
    [Console]::Error.WriteLine("sprint-close-guard: could not parse hook input as JSON; allowing")
    exit 0
}

# --- Filter to relevant tool calls ----------------------------------------

if ($payload.tool_name -ne 'Bash' -and $payload.tool_name -ne 'PowerShell') {
    exit 0
}

$command = $payload.tool_input.command
if (-not $command) {
    exit 0
}

# S147 post-close (FAIL-009 review, Codex NOTE; cycle 2, Fable NOTE-1/-2): git's global options may stand
# between `git` and `commit` (`git -C <dir> commit`, `git -c k=v commit`, `git --no-pager commit`,
# `git --git-dir .git commit`); the old `git\s+commit` let those through. An option's argument may be quoted.
# `-C` is matched case-sensitively and captured (`cdir`), because it moves the commit to another directory (see
# "Run from the top of the commit's checkout" below). Each option is an ATOMIC group, so a long run of option-like tokens cannot make the
# match backtrack exponentially (a hook that runs past its timeout fails open).
$gitCommitRx = '(?i)\bgit(?<opts>(?>\s+(?:(?-i:-C)\s+(?<cdir>"[^"]*"|''[^'']*''|\S+)|(?-i:-c)\s+(?:"[^"]*"|''[^'']*''|\S+)|--(?:git-dir|work-tree|namespace|super-prefix|config-env)\s+(?:"[^"]*"|''[^'']*''|\S+)|--?[A-Za-z][\w-]*(?:=\S+)?))*)\s+commit(?![\w-])'
if ($command -notmatch $gitCommitRx) {
    exit 0  # not a commit attempt
}

# Close-commit detection. Broadened 2026-05-31: the original trigger required the
# rigid `TASK-\d+: sprint close` phrasing, which the S56 close commit ("S56 Work-Time
# Persistence...") did not match — so the gate silently no-op'd. We now fire on any
# `sprint close` / `sprint-close` phrasing. NOTE: message-based detection is
# fundamentally best-effort (a close commit that names no close marker can't be caught
# here). The durable backstop is `tools/check_docs.py` (CI `docs` job), whose
# sprint-inventory check fails when a sprint shipped in git history has no SPRINT-<n>.md.
# Require a WHITESPACE-separated "sprint close" (the form real close commits use,
# e.g. "S47 TASK-4705: sprint close — ..."). This deliberately does NOT match
# hyphenated identifiers like "sprint-close-guard" appearing in a commit that merely
# edits or discusses the hook — that incidental-mention over-trigger is what an earlier
# `[\s-]?` form caused.
if ($command -notmatch '(?i)sprint\s+close') {
    exit 0  # commit, but not a recognizable sprint-close commit
}

# --- Extract sprint number ------------------------------------------------

$sprintNum = $null
# Prefer the canonical "S<N> ... sprint close" shape; fall back to any S<N> token.
if ($command -match '(?i)S(?<num>\d+)[a-z]?\b.*sprint\s+close') {
    $sprintNum = $matches['num']
} elseif ($command -match '(?i)\bS(?<num>\d+)[a-z]?\b') {
    $sprintNum = $matches['num']
}
if (-not $sprintNum) {
    # The phrase "sprint close" appeared but there's no S<N> token — this is almost
    # certainly NOT a real sprint-close commit (e.g. `git commit -m "docs: explain the
    # sprint close guard"`). Don't block; a real close carries an S<N>. The CI
    # `tools/check_docs.py` sprint-inventory check is the backstop for missing logs.
    [Console]::Error.WriteLine("sprint-close-guard: 'sprint close' phrase without an 'S<N>' token; treating as a non-close commit and allowing.")
    exit 0
}

# --- Run from the top of the commit's checkout (S147 post-close, FAIL-009) --
# .claude/reviews, docs/sprints, HEAD and the untracked/worktree gates must be read at the top of the checkout
# the commit is MADE in. Claude Code starts this hook in the session's working directory, which follows a
# persisted Bash `cd` into a subfolder or a worktree (Codex review W1). The command itself can also move the
# commit (cycle 2, Codex W1 / Fable W-1). This guard follows exactly two forms: ONE `cd` / `Set-Location` / `sl`
# at the very start of the command (`cd <dir> && ...` or `cd <dir>; ...`), then `git -C <dir>`, each relative
# to the one before; Git Bash paths (/c/Users/...) and `~` are converted. Anything else that changes directory
# before the commit — a second `cd`, `chdir`, `pushd`/`popd`, a subshell or `$( )`, a leading `cd` not joined by
# `&&` or `;` (e.g. followed by a newline), `GIT_DIR=` / `GIT_WORK_TREE=` / `env -C`, even the word `cd` or `sl`
# inside quoted text or as a path segment — BLOCKS the close attempt (cycle 3, Codex W1: shell scope cannot be
# read reliably from text, and a wrong guess gates the wrong tree; a false block costs a re-run). So do more than
# one `git commit` in the command (cycle 4), a directory that does not exist, one outside any git checkout,
# `--git-dir` / `--work-tree`, and any error while resolving (cycle 3, Fable W-2: an uncaught error would end the
# hook with exit 1, which fails open). Done only for a recognised close attempt, so ordinary commands pay for no
# extra git call.
function ConvertTo-HookPath([string]$p, [string]$base) {
    $p = $p.Trim()
    if ($p.Length -ge 2 -and (($p.StartsWith('"') -and $p.EndsWith('"')) -or ($p.StartsWith("'") -and $p.EndsWith("'")))) {
        $p = $p.Substring(1, $p.Length - 2)
    }
    if ($p -match '^/([a-zA-Z])(/.*)?$') {
        $rest = if ($matches[2]) { $matches[2] -replace '/', '\' } else { '\' }
        $p = $matches[1].ToUpper() + ':' + $rest
    } elseif ($p -eq '~') {
        $p = $HOME
    } elseif ($p.StartsWith('~/')) {
        $p = Join-Path $HOME $p.Substring(2)
    }
    if (-not [System.IO.Path]::IsPathRooted($p)) { $p = Join-Path $base $p }
    return $p
}
function Block-UnresolvedCheckout([string]$why) {
    [Console]::Error.WriteLine("sprint-close-guard: BLOCKING sprint S$sprintNum close commit: $why")
    [Console]::Error.WriteLine('  The gates must read the checkout the commit is made in. Run the close commit from that checkout''s')
    [Console]::Error.WriteLine('  root, or with `cd <dir> &&` / `git -C <dir>` naming an existing directory inside it.')
    exit 2
}
try {
    $commitDir = (Get-Location).Path
    # One commit per close command (cycle 4, Codex W1 / Fable W-1): with two, the directory moves before the
    # SECOND one (`git commit … && cd other && git commit …`) would go unread.
    if ([regex]::Matches($command, $gitCommitRx).Count -gt 1) {
        Block-UnresolvedCheckout 'the command contains more than one git commit; make the close commit its own command.'
    }
    $commitMatch = [regex]::Match($command, $gitCommitRx)
    if ($commitMatch.Success) {
        $beforeCommit = $command.Substring(0, $commitMatch.Index)
        $leadMove = [regex]::Match($beforeCommit, '(?i)^\s*(?:cd|Set-Location|sl)\s+(?:-(?:Literal)?Path\s+)?(?<d>"[^"]*"|''[^'']*''|[^\s;&|()]+)\s*(?:&&|;)')
        if ($leadMove.Success) {
            $commitDir = ConvertTo-HookPath $leadMove.Groups['d'].Value $commitDir
            $beforeCommit = $beforeCommit.Substring($leadMove.Length)
        }
        # cycle 4: also PowerShell's `chdir` (Codex W2), and a repository named through the environment
        # (`GIT_DIR=`, `GIT_WORK_TREE=`, `$env:GIT_DIR = …`) or `env -C` / `env --chdir` (Fable NOTE-6).
        if ($beforeCommit -match '(?i)(?<![\w-])(?:cd|chdir|pushd|popd|sl|Set-Location|Push-Location|Pop-Location)(?![\w-])|[()]|(?<![\w-])GIT_(?:DIR|WORK_TREE)\s*=|(?<![\w-])env\s+(?:-C|--chdir)') {
            Block-UnresolvedCheckout 'the command changes directory, or names the repository, in a way this guard does not follow (a cd after the first command, chdir, pushd/popd, a subshell or $( ), GIT_DIR / GIT_WORK_TREE, env -C, or the word cd/sl in text before the commit). Start the close command with one `cd <dir> &&` (or use `git -C <dir>`) and nothing else that changes directory.'
        }
        # `git -C <dir>` (separated; git itself rejects a glued `-C<dir>`, so that form never commits).
        foreach ($cMove in $commitMatch.Groups['cdir'].Captures) {
            $commitDir = ConvertTo-HookPath $cMove.Value $commitDir
        }
        if ($commitMatch.Groups['opts'].Value -match '(?i)--(git-dir|work-tree)\b') {
            Block-UnresolvedCheckout 'the command names the repository with --git-dir / --work-tree, which this guard does not follow.'
        }
    }
    if (-not (Test-Path -LiteralPath $commitDir -PathType Container)) {
        Block-UnresolvedCheckout "cannot find the directory the commit runs in ('$commitDir')."
    }
    $checkoutTop = $null
    try { $checkoutTop = (& git -C $commitDir rev-parse --show-toplevel 2>$null | Out-String).Trim() } catch { $checkoutTop = $null }
    if (-not ($LASTEXITCODE -eq 0 -and $checkoutTop -and (Test-Path -LiteralPath $checkoutTop))) {
        Block-UnresolvedCheckout "'$commitDir' is not inside a git checkout."
    }
    Set-Location -LiteralPath $checkoutTop
} catch {
    # Any error while resolving BLOCKS (cycle 3, Fable W-2): .NET Framework's IsPathRooted throws on '<', '"' or
    # '|' in a path, and an uncaught error would end the hook with exit 1, which Claude Code lets through.
    Block-UnresolvedCheckout "could not resolve the directory the commit runs in ($($_.Exception.Message))."
}
# The close line goes to the project's central log when Claude Code started the hook (CLAUDE_PROJECT_DIR is set
# only for hook commands), never into a worktree's copy, which is deleted with the worktree. Resolved here, not
# in the model-check block below: that block may read no environment variable but the telemetry switch (T26).
$telemetryRoot = if ($env:CLAUDE_PROJECT_DIR -and (Test-Path -LiteralPath $env:CLAUDE_PROJECT_DIR)) { $env:CLAUDE_PROJECT_DIR } else { (Get-Location).Path }

# --- Resolve artifact paths -----------------------------------------------

$reviewsDir = Join-Path (Get-Location) '.claude/reviews'
$waiver     = Join-Path $reviewsDir "SPRINT-$sprintNum-step7a-WAIVED.md"
$codex      = Join-Path $reviewsDir "SPRINT-$sprintNum-step7a-codex.md"
$reviewer   = Join-Path $reviewsDir "SPRINT-$sprintNum-step7a-reviewer.md"

# --- Record, waivers, bounded questions -----------------------------------

$guardClock = [System.Diagnostics.Stopwatch]::StartNew()
$gates      = [ordered]@{}     # gate -> outcome, in the order they are asked. BLOCKED from its start until it is passed.
foreach ($g in 'reviews', 'ci-pending', 'source', 'worktrees', 'ledger', 'master in K', "K's run") { $gates[$g] = 'not reached' }
$headSha    = $null
$ciRunNote  = '-'
$masterTip  = '-'

function Write-CloseRecord([string]$text) {
    $line = "$((Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')) | pid $PID | S$sprintNum | $text"
    if ($env:STATSTID_TELEMETRY_SUPPRESS -eq '1') {
        [Console]::Error.WriteLine("sprint-close-guard: record suppressed (test seam): $line")
        return
    }
    try {
        $dir = Join-Path $telemetryRoot '.claude/telemetry'
        if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
        Add-Content -LiteralPath (Join-Path $dir 'close-guard.log') -Value $line -Encoding utf8
    } catch {
        [Console]::Error.WriteLine("sprint-close-guard: could not write the record ($($_.Exception.Message)); treat this close as not proven")
    }
}

# A waiver counts only when it is a file with a reason in it.
function Test-Waiver([string]$path) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { return $false }
    $reason = ''
    # In a string: Get-Content gives nothing at all for a file of zero bytes, and .Trim() on that would crash.
    try { $reason = "$(Get-Content -LiteralPath $path -Raw -ErrorAction Stop)" } catch { }
    if ($reason.Trim()) { return $true }
    [Console]::Error.WriteLine("sprint-close-guard: the waiver $path holds no reason and does not count")
    return $false
}

# Local git. With 'Stop', Windows PowerShell 5.1 turns a native program's stderr into an error that would end the
# hook with exit 1, which lets the commit through. The caller reads $LASTEXITCODE.
function Invoke-LocalGit([string[]]$gitArgs) {
    $ErrorActionPreference = 'Continue'
    & git @gitArgs 2>$null
}

# Asks a program with a time limit. Asked = $false means no answer: not found, not started, or stopped at the
# limit. The whole process tree is ended, since `gh` can be a .cmd file that starts the real program.
function Invoke-Bounded([string]$exe, [string]$arguments, [int]$seconds = 15) {
    $answer = [PSCustomObject]@{ Asked = $false; ExitCode = -1; Out = ''; Why = '' }
    try {
        if (-not (Test-Path -LiteralPath $exe)) { $exe = (Get-Command $exe -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source }
        $psi = New-Object System.Diagnostics.ProcessStartInfo
        if ($exe -match '\.(cmd|bat)$') {
            $psi.FileName  = $env:ComSpec
            $psi.Arguments = '/d /s /c ""' + $exe + '" ' + $arguments + '"'
        } else {
            $psi.FileName  = $exe
            $psi.Arguments = $arguments
        }
        $psi.WorkingDirectory = (Get-Location).Path
        $psi.UseShellExecute = $false
        $psi.CreateNoWindow = $true
        $psi.RedirectStandardInput = $true
        $psi.RedirectStandardOutput = $true
        $psi.RedirectStandardError = $true
        $psi.StandardOutputEncoding = [System.Text.Encoding]::UTF8
        # Never wait for a password: neither in the terminal nor in the credential manager's window.
        $psi.EnvironmentVariables['GIT_TERMINAL_PROMPT'] = '0'
        $psi.EnvironmentVariables['GCM_INTERACTIVE'] = 'never'
        $psi.EnvironmentVariables['GH_PROMPT_DISABLED'] = '1'
        $proc = [System.Diagnostics.Process]::Start($psi)
        $proc.StandardInput.Close()
        $out = $proc.StandardOutput.ReadToEndAsync()
        $err = $proc.StandardError.ReadToEndAsync()
        if (-not $proc.WaitForExit($seconds * 1000)) {
            $answer.Why = "no answer within $seconds seconds"
            $kill = Start-Process -FilePath (Join-Path $env:SystemRoot 'System32\taskkill.exe') -ArgumentList "/PID $($proc.Id) /T /F" -WindowStyle Hidden -PassThru
            [void]$kill.WaitForExit(3000)
            return $answer
        }
        if (-not $out.Wait(2000)) {
            $answer.Why = 'the answer did not end'
            return $answer
        }
        $answer.Out = $out.Result
        $answer.ExitCode = $proc.ExitCode
        if ($proc.ExitCode -ne 0) {
            $answer.Why = "exit $($proc.ExitCode)"
            if ($err.Wait(500)) { $answer.Why += ": $($err.Result.Trim())" }
        }
        $answer.Asked = $true
    } catch {
        $answer.Why = $_.Exception.Message
    }
    return $answer
}

Write-CloseRecord 'started'

# From here to the end is ONE try/finally (its body is not indented): `exit` runs the finally too, so every
# allowed or blocked close leaves a complete line, an error in the guard included. A stop leaves only "started".
$guardResult  = 'BLOCKED'
$guardCrashed = $false
try {

# --- Waiver short-circuit -------------------------------------------------

if (Test-Waiver $waiver) {
    [Console]::Error.WriteLine("sprint-close-guard: S$sprintNum has explicit Step 7a waiver at $waiver -- allowing commit; NOTHING was checked")
    foreach ($g in @($gates.Keys)) { $gates[$g] = 'WAIVED' }
    $waivedHead = (Invoke-LocalGit @('rev-parse', '--verify', 'HEAD') | Out-String).Trim()   # for the record only
    if ($waivedHead -match '^[0-9a-f]{40}$') { $headSha = $waivedHead }
    $guardResult = 'ALLOWED'
    exit 0
}

# --- Artifact presence ----------------------------------------------------

$gates['reviews'] = 'BLOCKED'
$missing = @()
if (-not (Test-Path $codex))    { $missing += $codex }
if (-not (Test-Path $reviewer)) { $missing += $reviewer }

if ($missing.Count -gt 0) {
    [Console]::Error.WriteLine("sprint-close-guard: BLOCKING sprint S$sprintNum close commit.")
    [Console]::Error.WriteLine('')
    [Console]::Error.WriteLine('Missing required Step 7a review artifacts:')
    foreach ($m in $missing) {
        [Console]::Error.WriteLine("  - $m")
    }
    [Console]::Error.WriteLine('')
    [Console]::Error.WriteLine('Per post-S35 governance (commit a094630), every sprint-close requires')
    [Console]::Error.WriteLine('external Codex review + internal Reviewer Agent review on the full sprint')
    [Console]::Error.WriteLine('diff before the close commit lands.')
    [Console]::Error.WriteLine('')
    [Console]::Error.WriteLine('Remediation:')
    [Console]::Error.WriteLine('  1. Run dual-lens Step 7a review against the sprint diff (cycle cap 5 per lens; docs/WORKFLOW.md Step 7a).')
    [Console]::Error.WriteLine('  2. Save artifacts to the paths above. Each starts with "verdict:" and "reviewed-against-commit:".')
    [Console]::Error.WriteLine('  3. Absorb any BLOCKERs in follow-up commits.')
    [Console]::Error.WriteLine('  4. Re-attempt the sprint-close commit.')
    [Console]::Error.WriteLine('')
    [Console]::Error.WriteLine('Explicit waiver (use sparingly, document reason):')
    [Console]::Error.WriteLine("  Create $waiver with rationale for the waiver.")
    exit 2
}

# --- Resolve HEAD SHA (parent of the pending close commit) ----------------
# The reviews, the source and the CI run are all judged against it, so a HEAD that cannot be read blocks.

$headSha = (Invoke-LocalGit @('rev-parse', '--verify', 'HEAD') | Out-String).Trim()
if ($headSha -notmatch '^[0-9a-f]{40}$') {
    $headSha = $null
    [Console]::Error.WriteLine("sprint-close-guard: BLOCKING sprint S$sprintNum close commit: git cannot name HEAD, the version being closed.")
    exit 2
}

# --- Verdicts that approve ------------------------------------------------
$allowedVerdicts = @('APPROVED', 'APPROVED-WITH-WARNINGS', 'CLOSE-WITH-WARNINGS')
$verdictWaiver = Join-Path $reviewsDir "SPRINT-$sprintNum-verdict-WAIVED.md"
$verdictWaived = Test-Waiver $verdictWaiver
$reviewNotes = @()

# --- Review-floor waiver (S146, owner decision 2026-10-26) ------------------
# WHY THIS EXISTS. The model check in the artifact loop below holds the Step 7a internal
# lens to the review floor. In S146 Fable reached its usage limit and the owner directed
# the reviews to run on Opus 5.5. Until then the only waiver that could lift that check
# was SPRINT-<N>-step7a-WAIVED.md, which lifts EVERY gate. This one lifts the model check
# alone: the reviewer artifact must still exist and carry its "verdict:" line and a
# "reviewed-against-commit:" line naming HEAD (the staleness check still runs), and the
# Codex artifact and every later gate are untouched.
#
# It lifts the WHOLE model check, so the reviewer artifact's "reviewed-by-model:" line is
# neither required nor compared. The waiver file should therefore name the model the
# review ran on and the owner's direction.
#
# When waived, the telemetry line written inside the model check is not written either,
# so a waived close leaves no entry in .claude/telemetry/model-routing.log; the waiver
# file itself is the record.
#
# Kept OUTSIDE the model-check block on purpose: harness test T26 pins that block by its
# tokens and refuses any use of the sprint number in it. Inside the block the waiver is one
# boolean on the reviewer condition.
$reviewFloorWaiver = Join-Path $reviewsDir "SPRINT-$sprintNum-review-floor-WAIVED.md"
$reviewFloorWaived = Test-Waiver $reviewFloorWaiver
if ($reviewFloorWaived) {
    [Console]::Error.WriteLine("sprint-close-guard: S$sprintNum has a review-floor waiver at $reviewFloorWaiver -- the Step 7a internal artifact's reviewed-by-model is not checked against the floor; every other gate still applies")
    $reviewNotes += 'model WAIVED'
}

# --- Verdict line + staleness check ---------------------------------------
#
# Stronger contract added post-S38 (after retroactive Codex review caught
# narrative-edited artifacts slipping through the gate). Each artifact MUST
# declare which commit it reviewed via a "reviewed-against-commit: <SHA>"
# line. The SHA must be a prefix of HEAD (i.e., the review must have
# reviewed the immediate predecessor of the pending close commit).
#
# This catches:
#   - Narrative-edited artifacts (verdict updated but review not re-run)
#   - Stale artifacts from cycle N when the absorption commit is cycle N+1
#   - Any close commit attempted before re-running review against latest
#
# Bookkeeping pattern: bundle all sprint-close docs (SPRINT-N.md outcomes,
# INDEX, ROADMAP, MEMORY) into the close commit itself, so the artifact's
# reviewed-against-commit equals the parent of the close commit.
# "Close polish" commits (e.g., backfilling sprint-end HEAD hash) land
# AFTER the close commit and don't trip this gate.

foreach ($artifact in @($codex, $reviewer)) {
    try {
        $content = Get-Content -Path $artifact -Raw -ErrorAction Stop
    } catch {
        [Console]::Error.WriteLine("sprint-close-guard: could not read $artifact ($_); blocking")
        exit 2
    }

    # Only the head counts, the lines before the first blank line (S158): a verdict, a model or a commit that is
    # quoted further down can neither approve, block nor stand in for the real one.
    $head = @()
    foreach ($line in ([string]$content -split '\r?\n')) {
        if (-not $line.Trim()) { break }
        $head += $line
    }
    $content = $head -join "`n"

    $verdicts = @([regex]::Matches($content, '(?im)^[ \t]*verdict[ \t]*:[ \t]*(?<word>\S*)') | ForEach-Object { $_.Groups['word'].Value })
    if ($verdicts.Count -ne 1) {
        [Console]::Error.WriteLine("sprint-close-guard: BLOCKING sprint S$sprintNum close commit.")
        [Console]::Error.WriteLine('')
        [Console]::Error.WriteLine("The head of the review file holds $($verdicts.Count) verdict lines; it must hold exactly one:")
        [Console]::Error.WriteLine("  $artifact")
        [Console]::Error.WriteLine('')
        [Console]::Error.WriteLine('The head is the lines before the first blank line. Put verdict, commit and model there, and')
        [Console]::Error.WriteLine('keep only the last review cycle in this file.')
        exit 2
    }
    if ($allowedVerdicts -notcontains $verdicts[0]) {
        if ($verdictWaived) {
            [Console]::Error.WriteLine("sprint-close-guard: verdict '$($verdicts[0])' in $artifact is let through by the waiver at $verdictWaiver")
            $reviewNotes += "verdict '$($verdicts[0])' WAIVED"
        } else {
            [Console]::Error.WriteLine("sprint-close-guard: BLOCKING sprint S$sprintNum close commit.")
            [Console]::Error.WriteLine('')
            [Console]::Error.WriteLine("The review does not approve this version: verdict '$($verdicts[0])'")
            [Console]::Error.WriteLine("  $artifact")
            [Console]::Error.WriteLine('')
            [Console]::Error.WriteLine("Allowed: $($allowedVerdicts -join ' | '). The first word decides.")
            [Console]::Error.WriteLine("Fix the findings and review again, or give the reason in $verdictWaiver.")
            exit 2
        }
    }

    # Model-routing check (owner ruling 2026-09-07, WORKFLOW.md § Model Routing): the INTERNAL
    # lens must have run on the review floor model. The reviewer definition fixes it, the
    # model-routing-guard blocks a cheaper override at spawn, and the reviewer prints
    # `reviewed-by-model:` as its first line and REFUSES on the wrong model — this is the
    # fourth layer, at close: a sprint cannot close on a review that ran cheap. Applies to the
    # reviewer artifact only (the Codex artifact is the external lens; no Claude model).
    # The one owner-authorized exception is the narrow SPRINT-<N>-review-floor-WAIVED.md (S146,
    # owner decision 2026-10-26), checked outside this block ("Review-floor waiver" above); it
    # lifts this check alone.
    if ($artifact -eq $reviewer -and -not $reviewFloorWaived) {
        $reviewFloor = 'claude-fable-5-2'
        if ($content -notmatch '(?im)^\s*reviewed-by-model\s*:\s*(\S+)') {
            [Console]::Error.WriteLine("sprint-close-guard: BLOCKING sprint S$sprintNum close commit.")
            [Console]::Error.WriteLine('')
            [Console]::Error.WriteLine('Reviewer artifact lacks a "reviewed-by-model:" line:')
            [Console]::Error.WriteLine("  $artifact")
            [Console]::Error.WriteLine('')
            [Console]::Error.WriteLine("The Step 7a internal lens must run on the review floor ($reviewFloor) and say so:")
            [Console]::Error.WriteLine("  reviewed-by-model: $reviewFloor")
            [Console]::Error.WriteLine('The reviewer agent (.claude/agents/reviewer.md) prints this as its first line; copy it into the artifact.')
            exit 2
        }
        # A self-report may carry a context-window suffix (`claude-fable-5-2[1m]`); it is not part of the id.
        # Only that shape (digits + m) is stripped; `[]`, `[garbage]` or anything else still fails the compare.
        $reviewedBy = $matches[1] -replace '\[[0-9]+m\]$', ''
        if ($reviewedBy -ne $reviewFloor) {
            [Console]::Error.WriteLine("sprint-close-guard: BLOCKING sprint S$sprintNum close commit.")
            [Console]::Error.WriteLine('')
            [Console]::Error.WriteLine("Step 7a internal review ran on '$reviewedBy'; the review floor is '$reviewFloor'.")
            [Console]::Error.WriteLine("  $artifact")
            [Console]::Error.WriteLine('')
            [Console]::Error.WriteLine('Planning and review run on the newest Fable (owner rulings 2026-09-07 and 2026-09-24).')
            [Console]::Error.WriteLine('Re-run the Reviewer Agent without a cheaper model override and replace the artifact.')
            exit 2
        }
        # Telemetry (thin monitoring, owner ruling 2026-09-07): record which model the close's
        # internal review ran on, next to the spawn lines the routing guard writes. Best-effort.
        $ts = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
        $tline = "$ts | close | S$sprintNum | $reviewedBy | PASS | step-7a reviewer artifact on the floor model"
        # Test seam (S145 Step 7a; made a SWITCH at cycle 2, Codex B2-1): STATSTID_TELEMETRY_SUPPRESS=1 turns
        # the write OFF and echoes the line to stderr instead. It is a switch, never a path: the cycle-1
        # path seam let the hook create ANY file, including a waiver that a later gate reads (pointing it
        # at SPRINT-<N>-ci-health-WAIVED.md skipped the CI-health gate). Writing nothing, it can blind no
        # gate, so it is honoured for any sprint. The echo is the harness's positive evidence (T25) that a
        # run got PAST the model check, since this line is reached only after the check passes.
        if ($env:STATSTID_TELEMETRY_SUPPRESS -eq '1') {
            [Console]::Error.WriteLine("sprint-close-guard: telemetry suppressed (test seam): $tline")
        } else {
            try {
                $tlog = Join-Path $telemetryRoot '.claude/telemetry/model-routing.log'   # set before this block (FAIL-009)
                $tdir = Split-Path $tlog -Parent
                if (-not (Test-Path $tdir)) { New-Item -ItemType Directory -Path $tdir -Force | Out-Null }
                Add-Content -Path $tlog -Value $tline -Encoding utf8
            } catch { }
        }
    }

    # Staleness check: artifact must declare which commit was reviewed.

    $reviewedSha = $null
    if ($content -match '(?im)^\s*reviewed-against-commit\s*:\s*([0-9a-fA-F]{7,40})') {
        $reviewedSha = $matches[1]
    }

    if (-not $reviewedSha) {
        [Console]::Error.WriteLine("sprint-close-guard: BLOCKING sprint S$sprintNum close commit.")
        [Console]::Error.WriteLine('')
        [Console]::Error.WriteLine('Artifact missing "reviewed-against-commit:" line:')
        [Console]::Error.WriteLine("  $artifact")
        [Console]::Error.WriteLine('')
        [Console]::Error.WriteLine('Each Step 7a artifact MUST declare which commit was reviewed via:')
        [Console]::Error.WriteLine('  reviewed-against-commit: <SHA>')
        [Console]::Error.WriteLine('')
        [Console]::Error.WriteLine('This is the post-S38 staleness check. Background: S38 retroactive')
        [Console]::Error.WriteLine('Codex review caught narrative-edited artifacts that satisfied the')
        [Console]::Error.WriteLine('"verdict line present" check without actually reflecting a run on')
        [Console]::Error.WriteLine('the current state. The reviewed-against-commit field closes that gap.')
        exit 2
    }

    if (-not $headSha.StartsWith($reviewedSha)) {
        $headShort = if ($headSha.Length -ge 7) { $headSha.Substring(0,7) } else { $headSha }
        [Console]::Error.WriteLine("sprint-close-guard: BLOCKING sprint S$sprintNum close commit.")
        [Console]::Error.WriteLine('')
        [Console]::Error.WriteLine('Artifact is STALE (reviewed against an older commit):')
        [Console]::Error.WriteLine("  $artifact")
        [Console]::Error.WriteLine('')
        [Console]::Error.WriteLine("  reviewed-against-commit: $reviewedSha")
        [Console]::Error.WriteLine("  HEAD (pending close parent):  $headShort")
        [Console]::Error.WriteLine('')
        [Console]::Error.WriteLine('Step 7a was run against an earlier sprint state; commits since then')
        [Console]::Error.WriteLine('are not covered by the review. Re-run Step 7a against HEAD before close.')
        [Console]::Error.WriteLine('')
        [Console]::Error.WriteLine('Bookkeeping pattern: bundle all close-state doc updates (SPRINT-N.md')
        [Console]::Error.WriteLine('outcomes, INDEX, ROADMAP, MEMORY) into the close commit itself, so the')
        [Console]::Error.WriteLine("artifact's reviewed-against-commit equals the parent of the close commit.")
        exit 2
    }
}

$gates['reviews'] = if ($reviewNotes) { "ok, $($reviewNotes -join ', ')" } else { 'ok' }

# --- Consecutive-CI-pending gate (S63 post-close governance) -----------------
# If the sprint log being closed AND the previous sprint's log BOTH carry
# "CI-pending" on their `**Test Verified**` header line, require a waiver.
# Line-anchored so narrative mentions of CI-pending elsewhere don't trigger.

$gates['ci-pending'] = 'BLOCKED'
$ciPendingNote = 'ok'
$ciPendingWaiver = Join-Path $reviewsDir "SPRINT-$sprintNum-ci-pending-WAIVED.md"
# Same S99-only hardening as the CI mock: a leaked STATSTID_SPRINTS_DIR (e.g. an
# empty dir) must not be able to blind the consecutive-CI-pending check for a
# real close. Identical leak vector, identical fix.
$sprintsDir = if ($env:STATSTID_SPRINTS_DIR -and $sprintNum -eq '99') {
    [Console]::Error.WriteLine("sprint-close-guard: consecutive-CI-pending gate using OVERRIDDEN sprints dir '$($env:STATSTID_SPRINTS_DIR)' (test seam, S99 only)")
    $env:STATSTID_SPRINTS_DIR
} else {
    Join-Path (Get-Location) 'docs/sprints'
}

function Test-CiPendingTestVerifiedLine {
    param([string]$logPath)
    if (-not (Test-Path $logPath)) { return $false }  # fail-open: missing log is check_docs.py's job
    try {
        $hit = Select-String -Path $logPath -Pattern '^\|\s*\*\*Test Verified\*\*' | Select-Object -First 1
        return [bool]($hit -and $hit.Line -match '(?i)CI-pending')
    } catch {
        return $false  # fail-open on read errors
    }
}

$curSprintLog  = Join-Path $sprintsDir "SPRINT-$sprintNum.md"
$prevSprintNum = [int]$sprintNum - 1
$prevSprintLog = Join-Path $sprintsDir "SPRINT-$prevSprintNum.md"

if ((Test-CiPendingTestVerifiedLine $curSprintLog) -and (Test-CiPendingTestVerifiedLine $prevSprintLog)) {
    if (Test-Waiver $ciPendingWaiver) {
        $ciPendingNote = 'WAIVED'
        [Console]::Error.WriteLine("sprint-close-guard: S$sprintNum is a second-consecutive CI-pending close but has a waiver at $ciPendingWaiver -- allowing")
    } else {
        [Console]::Error.WriteLine("sprint-close-guard: BLOCKING sprint S$sprintNum close commit.")
        [Console]::Error.WriteLine('')
        [Console]::Error.WriteLine('SECOND CONSECUTIVE CI-pending close detected:')
        [Console]::Error.WriteLine("  S$prevSprintNum log Test Verified line: CI-pending")
        [Console]::Error.WriteLine("  S$sprintNum log Test Verified line: CI-pending")
        [Console]::Error.WriteLine('')
        [Console]::Error.WriteLine('One Docker-down close is an acceptable exception; a standing exception is')
        [Console]::Error.WriteLine('how the Docker-gated suite went locally unverified across S61/S62/S63.')
        [Console]::Error.WriteLine('')
        [Console]::Error.WriteLine('Remediation:')
        [Console]::Error.WriteLine('  1. Start the Docker engine and run the Docker-gated suites before close')
        [Console]::Error.WriteLine('     (engine start + full Regression run is ~10 minutes), OR')
        [Console]::Error.WriteLine('  2. Confirm the suites green in CI for this sprint state, update the Test')
        [Console]::Error.WriteLine('     Verified line accordingly, and re-attempt, OR')
        [Console]::Error.WriteLine('  3. Create an explicit waiver (document reason + when the debt clears):')
        [Console]::Error.WriteLine("     $ciPendingWaiver")
        exit 2
    }
}

$gates['ci-pending'] = $ciPendingNote

# --- Source gate (FAIL-003; all changes since S158, QUAL-326) ----------------
# Nothing CI checks may differ from K: not changed, staged, deleted or new. The review read K and CI ran K, so a
# difference is code that nobody reviewed or tested, whether it is left out of the close commit or taken in.
# (S111 closed with three test files that were only on disk; every local run was green.) Git is asked without
# rename detection, so a moved file counts under both names. A git that cannot answer blocks: nothing is proven.
# docs/generated and docs/api are here because CI checks them.
# Test seam: $env:STATSTID_STATUS_MOCK (lines as `git status --porcelain` gives them, or 'clean'), S99 only.

$gates['source'] = 'BLOCKED'
$protectedPaths = @('src', 'tests', 'tools', 'frontend', 'docker', '.github', '.claude/hooks', '.claude/agents',
    '.claude/settings.json', 'docs/generated', 'docs/api', '.editorconfig', 'StatsTid.sln', 'Directory.Build.props',
    'global.json', 'coverlet.runsettings', '.gitleaks.toml', '.gitignore')
$untrackedWaiver = Join-Path $reviewsDir "SPRINT-$sprintNum-untracked-WAIVED.md"
$sourceWaiver    = Join-Path $reviewsDir "SPRINT-$sprintNum-source-WAIVED.md"

if ($env:STATSTID_STATUS_MOCK -and $sprintNum -eq '99') {
    [Console]::Error.WriteLine('sprint-close-guard: source gate using MOCKED status (test seam, S99 only)')
    $porcelain = if ($env:STATSTID_STATUS_MOCK -eq 'clean') { @() } else { $env:STATSTID_STATUS_MOCK -split '\r?\n' }
} else {
    $porcelain = Invoke-LocalGit (@('-c', 'core.quotepath=false', 'status', '--porcelain', '--no-renames', '--untracked-files=all', '--') + $protectedPaths)
    if ($LASTEXITCODE -ne 0) {
        [Console]::Error.WriteLine("sprint-close-guard: BLOCKING sprint S$sprintNum close commit: git status failed, so it is not proven that the source is K's.")
        exit 2
    }
}
$differences  = @($porcelain | Where-Object { $_ -and $_.Trim() })
$newFiles     = @($differences | Where-Object { $_.StartsWith('??') })
$changedFiles = @($differences | Where-Object { -not $_.StartsWith('??') })
$sourceNotes  = @()
if ($newFiles.Count -gt 0 -and (Test-Waiver $untrackedWaiver)) {
    $sourceNotes += "$($newFiles.Count) new WAIVED"
    foreach ($f in $newFiles) { [Console]::Error.WriteLine("sprint-close-guard: not in K, let through by $($untrackedWaiver): $f") }
    $newFiles = @()
}
if ($changedFiles.Count -gt 0 -and (Test-Waiver $sourceWaiver)) {
    $sourceNotes += "$($changedFiles.Count) changed WAIVED"
    foreach ($f in $changedFiles) { [Console]::Error.WriteLine("sprint-close-guard: not in K, let through by $($sourceWaiver): $f") }
    $changedFiles = @()
}
if ($newFiles.Count + $changedFiles.Count -gt 0) {
    [Console]::Error.WriteLine("sprint-close-guard: BLOCKING sprint S$sprintNum close commit.")
    [Console]::Error.WriteLine('')
    [Console]::Error.WriteLine("The source differs from K ($headSha), the version that was reviewed and tested:")
    foreach ($f in ($changedFiles + $newFiles)) { [Console]::Error.WriteLine("  $f") }
    [Console]::Error.WriteLine('')
    [Console]::Error.WriteLine('A close commit holds records only (FAIL-003, QUAL-326).')
    [Console]::Error.WriteLine('Remediation:')
    [Console]::Error.WriteLine('  1. commit the change, and review and test the new K, OR')
    [Console]::Error.WriteLine('  2. undo it, or move files that do not belong in the repository, OR')
    [Console]::Error.WriteLine('  3. give the reason in a waiver:')
    if ($changedFiles.Count -gt 0) { [Console]::Error.WriteLine("     $sourceWaiver") }
    if ($newFiles.Count -gt 0)     { [Console]::Error.WriteLine("     $untrackedWaiver") }
    exit 2
}
$gates['source'] = if ($sourceNotes) { "ok, $($sourceNotes -join ', ')" } else { 'ok' }

# --- Worktree-teardown gate (S141-owed, built S143 / TASK-14309) -------------
# WHY THIS EXISTS. S141 named worktree teardown as owed work and did not gate it;
# S142 then closed with TWENTY-FOUR worktrees standing, found only because
# `git status` had slowed to 0.47s. The lesson that sprint recorded about its own
# close guard applies to this line of it: work that is named but not gated does
# not get done. It has now cost two sprints, which is why it is mechanical rather
# than a checklist item.
#
# What a leftover worktree costs: every one holds a branch ref and a full index,
# so `git status` degrades repo-wide; a stale worktree can still be edited by a
# later agent that thinks it is fresh; and a branch that looks merged may be
# holding commits that never reached master. The gate blocks the close until the
# sprint's worktrees are provably gone.
#
# Fail-OPEN on git errors, per this hook's best-effort convention: a broken git
# must not make closing impossible. Fail-CLOSED only on a real, enumerated
# leftover.
#
# Test seam: $env:STATSTID_WORKTREE_MOCK (newline-separated paths, or 'clean')
# skips git — honored ONLY for the harness-reserved S99, the same hardening every
# other seam in this file carries. A leaked env var must not blind a real close.

$gates['worktrees'] = 'BLOCKED'
$worktreeNote = 'ok'
$worktreeWaiver = Join-Path $reviewsDir "SPRINT-$sprintNum-worktree-WAIVED.md"
if (Test-Waiver $worktreeWaiver) {
    $worktreeNote = 'WAIVED'
    [Console]::Error.WriteLine("sprint-close-guard: S$sprintNum has a worktree waiver at $worktreeWaiver -- skipping the worktree-teardown gate")
} else {
    $leftoverWorktrees = @()
    if ($env:STATSTID_WORKTREE_MOCK -and $sprintNum -eq '99') {
        [Console]::Error.WriteLine("sprint-close-guard: worktree-teardown gate using MOCKED list (test seam, S99 only)")
        if ($env:STATSTID_WORKTREE_MOCK -ne 'clean') {
            $leftoverWorktrees = @($env:STATSTID_WORKTREE_MOCK -split "`n" | Where-Object { $_.Trim() })
        }
    } else {
        try {
            # --porcelain emits a `worktree <path>` line per entry, MAIN CHECKOUT FIRST.
            # Dropping exactly the first is what makes this "extra worktrees", not "any".
            $wtLines = git worktree list --porcelain 2>$null
            if ($LASTEXITCODE -eq 0 -and $wtLines) {
                $paths = @($wtLines | Where-Object { $_ -match '^worktree ' } | ForEach-Object { $_.Substring(9) })
                if ($paths.Count -gt 1) {
                    $leftoverWorktrees = @($paths | Select-Object -Skip 1)
                }
            } else { $worktreeNote = 'not checked' }
        } catch {
            $worktreeNote = 'not checked'
            [Console]::Error.WriteLine("sprint-close-guard: worktree check could not run ($_); allowing (fail-open)")
        }
    }

    if ($leftoverWorktrees.Count -gt 0) {
        [Console]::Error.WriteLine("sprint-close-guard: BLOCKING sprint S$sprintNum close commit.")
        [Console]::Error.WriteLine('')
        [Console]::Error.WriteLine("$($leftoverWorktrees.Count) worktree(s) still exist beyond the main checkout:")
        foreach ($w in $leftoverWorktrees) {
            [Console]::Error.WriteLine("  $w")
        }
        [Console]::Error.WriteLine('')
        [Console]::Error.WriteLine('A sprint does not close with its worktrees standing. Each one holds a branch')
        [Console]::Error.WriteLine('ref and a full index, so `git status` degrades repo-wide; a stale worktree can')
        [Console]::Error.WriteLine('be picked up by a later agent that believes it is fresh; and a branch that')
        [Console]::Error.WriteLine('looks merged may still hold commits that never reached master.')
        [Console]::Error.WriteLine('S142 closed with 24 of them, noticed only because `git status` took 0.47s.')
        [Console]::Error.WriteLine('')
        [Console]::Error.WriteLine('Remediation:')
        [Console]::Error.WriteLine('  1. Confirm each branch is MERGED before removing it:')
        [Console]::Error.WriteLine('       git branch --merged master')
        [Console]::Error.WriteLine('  2. git worktree remove <path>   (add --force only for a dirty tree you have read)')
        [Console]::Error.WriteLine('  3. git worktree prune && git branch -d <branch>')
        [Console]::Error.WriteLine('  4. Or, if a worktree legitimately outlives this sprint, waive it explicitly:')
        [Console]::Error.WriteLine("       $worktreeWaiver")
        exit 2
    }
}

$gates['worktrees'] = $worktreeNote

# --- Task-ledger gate (S141 post-close governance) ---------------------------
# WHY THIS EXISTS. S141's plan named seventeen tasks across four waves. Waves 1,
# 2, 3 and 3b were dispatched; WAVE 4 WAS NEVER DISPATCHED, and the sprint closed
# without it. Nothing noticed for three hours, until a route-coverage E2E guard
# fired on a SYMPTOM (two pages unregistered) — the task itself, which carried
# that exact job annotated "(S140's first CI red)", was simply forgotten.
#
# Every other gate in this hook checks the WORK. This one checks the COORDINATOR:
# a plan that enumerates tasks must account for every one of them before it can
# close. Three things turned S141's close red and all three were of this class —
# a wave never dispatched, four freshness markers never bumped, a registry
# decision never made. None was a code defect; the dual-lens review caught
# everything in the code and cannot see a task that was never handed to it.
#
# WHAT "ACCOUNTED FOR" MEANS. Each TASK-<n> mentioned in the sprint log must
# appear in a "Task ledger" section with an explicit disposition: DONE, CUT,
# DEFERRED or DROPPED. CUT is a first-class outcome, not a failure — a sprint
# with a pre-declared cut order needs somewhere to record that the order was
# actually used, which also makes the cut order enforceable rather than
# aspirational. The gate never judges WHICH disposition; it only refuses silence.
#
# Test seam: $env:STATSTID_SPRINTLOG_MOCK (a path) — honored ONLY for the
# harness-reserved S99, same hardening as the other seams.

$gates['ledger'] = 'BLOCKED'
$ledgerNote = 'ok'
$ledgerWaiver = Join-Path $reviewsDir "SPRINT-$sprintNum-ledger-WAIVED.md"
if (Test-Waiver $ledgerWaiver) {
    $ledgerNote = 'WAIVED'
    [Console]::Error.WriteLine("sprint-close-guard: S$sprintNum has a task-ledger waiver at $ledgerWaiver -- skipping the task-ledger gate")
} else {
    $sprintLog = Join-Path (Get-Location) "docs/sprints/SPRINT-$sprintNum.md"
    if ($env:STATSTID_SPRINTLOG_MOCK -and $sprintNum -eq '99') {
        [Console]::Error.WriteLine("sprint-close-guard: task-ledger gate using MOCKED sprint log (test seam, S99 only)")
        $sprintLog = $env:STATSTID_SPRINTLOG_MOCK
    }

    if (-not (Test-Path $sprintLog)) {
        # Fail-open: a missing sprint log is already the docs job's hard failure
        # (tools/check_docs.py sprint-inventory). Blocking here too would only
        # duplicate that signal with a worse message.
        [Console]::Error.WriteLine("sprint-close-guard: no sprint log at $sprintLog; skipping the task-ledger gate (the docs job owns that failure)")
        $ledgerNote = 'not checked'
    } else {
        $logText = ''
        try {
            $logText = Get-Content -Path $sprintLog -Raw -ErrorAction Stop
        } catch {
            [Console]::Error.WriteLine("sprint-close-guard: could not read $sprintLog ($_); allowing (fail-open)")
        }

        if (-not $logText) { $ledgerNote = 'not checked' }
        if ($logText) {
            # Every distinct TASK-<digits> the log mentions anywhere.
            $planned = @([regex]::Matches($logText, 'TASK-(\d+)') | ForEach-Object { $_.Value } | Sort-Object -Unique)

            if ($planned.Count -eq 0) {
                [Console]::Error.WriteLine("sprint-close-guard: S$sprintNum names no TASK ids; task-ledger gate not applicable")
            } else {
                # The ledger section: from a "Task ledger" heading to the next
                # top-or-second-level heading, or end of file.
                $ledgerText = ''
                $ledgerMatch = [regex]::Match(
                    $logText,
                    '(?ims)^\s{0,3}#{1,3}\s*task\s+ledger\b.*?(?=^\s{0,3}#{1,2}\s|\z)')
                if ($ledgerMatch.Success) { $ledgerText = $ledgerMatch.Value }

                if (-not $ledgerText) {
                    [Console]::Error.WriteLine("sprint-close-guard: BLOCKING sprint S$sprintNum close commit.")
                    [Console]::Error.WriteLine('')
                    [Console]::Error.WriteLine("The sprint log names $($planned.Count) task(s) but has no 'Task ledger' section:")
                    [Console]::Error.WriteLine("  $sprintLog")
                    [Console]::Error.WriteLine('')
                    [Console]::Error.WriteLine('Add a section like:')
                    [Console]::Error.WriteLine('')
                    [Console]::Error.WriteLine('  ## Task ledger')
                    [Console]::Error.WriteLine('  | Task | Disposition | Note |')
                    [Console]::Error.WriteLine('  |---|---|---|')
                    [Console]::Error.WriteLine('  | TASK-1234 | DONE | merged in wave 1 |')
                    [Console]::Error.WriteLine('  | TASK-1235 | CUT | per the pre-declared cut order |')
                    [Console]::Error.WriteLine('')
                    [Console]::Error.WriteLine('Dispositions: DONE | CUT | DEFERRED | DROPPED. CUT is a first-class')
                    [Console]::Error.WriteLine('outcome, not a failure — a pre-declared cut order needs somewhere to')
                    [Console]::Error.WriteLine('record that it was used.')
                    [Console]::Error.WriteLine('')
                    [Console]::Error.WriteLine('WHY: S141 closed with a whole wave never dispatched. Every other gate')
                    [Console]::Error.WriteLine('here checks the work; this one checks that the plan was actually run.')
                    exit 2
                }

                $unaccounted = @()
                foreach ($t in $planned) {
                    $pattern = [regex]::Escape($t) + '\b.*\b(DONE|CUT|DEFERRED|DROPPED)\b'
                    if ($ledgerText -notmatch "(?im)$pattern") { $unaccounted += $t }
                }

                if ($unaccounted.Count -gt 0) {
                    [Console]::Error.WriteLine("sprint-close-guard: BLOCKING sprint S$sprintNum close commit.")
                    [Console]::Error.WriteLine('')
                    [Console]::Error.WriteLine('These tasks are named in the sprint log but have no disposition in the Task ledger:')
                    foreach ($t in $unaccounted) { [Console]::Error.WriteLine("  $t") }
                    [Console]::Error.WriteLine('')
                    [Console]::Error.WriteLine('Each needs a line carrying the task id and one of: DONE | CUT | DEFERRED | DROPPED.')
                    [Console]::Error.WriteLine('')
                    [Console]::Error.WriteLine('This is the S141 failure: a task can be planned, written down, reviewed,')
                    [Console]::Error.WriteLine('and then simply never dispatched. A task written down is not a task done.')
                    [Console]::Error.WriteLine('If one was deliberately not built, say CUT or DEFERRED and why — the gate')
                    [Console]::Error.WriteLine('never judges which disposition, only refuses silence.')
                    exit 2
                }
            }
        }
    }
}

$gates['ledger'] = $ledgerNote

# --- Network gates: master in K, then K's CI run (S63; about K since S158, QUAL-326) ---
# S63: a red CI that nobody reads is not enforcement. Until S158 this asked about master's last run, which at a
# close is the PREVIOUS sprint's: K could be red, running or untested. A close commit has no run of its own until
# master is pushed, so K's run is the one that speaks, together with the source gate above.

$ciHealthWaiver = Join-Path $reviewsDir "SPRINT-$sprintNum-ci-health-WAIVED.md"
if (Test-Waiver $ciHealthWaiver) {
    [Console]::Error.WriteLine("sprint-close-guard: S$sprintNum has a CI-health waiver at $ciHealthWaiver -- not checked: that master is in K, and K's CI run")
    $gates['master in K'] = 'WAIVED'
    $gates["K's run"] = 'WAIVED'
} else {
    # (1) Master's tip, as the remote has it now, must be in K.
    $gates['master in K'] = 'BLOCKED'
    $remoteExe = 'git'
    if ($env:STATSTID_REMOTE_EXE_MOCK -and $sprintNum -eq '99') {
        [Console]::Error.WriteLine('sprint-close-guard: master question using a MOCKED program (test seam, S99 only)')
        $remoteExe = $env:STATSTID_REMOTE_EXE_MOCK
    }
    $remote = Invoke-Bounded $remoteExe 'ls-remote origin refs/heads/master'
    if (-not $remote.Asked -or $remote.ExitCode -ne 0) {
        [Console]::Error.WriteLine("sprint-close-guard: COULD NOT ASK the remote for master ($($remote.Why)); allowing with this note. NOT PROVEN: that K contains master.")
        $gates['master in K'] = 'could not ask'
    } else {
        $masterProblem = ''
        $remoteLines = @($remote.Out -split '\r?\n' | Where-Object { $_.Trim() })
        if ($remoteLines.Count -ne 1 -or $remoteLines[0] -notmatch '^([0-9a-f]{40})\s+refs/heads/master\s*$') {
            $masterProblem = 'the remote answered, but not with one readable tip of master'
        } else {
            $masterTip = $matches[1]
            if ($env:STATSTID_ANCESTRY_MOCK -eq 'error' -and $sprintNum -eq '99') {
                $ancestry = 128
            } else {
                # 0: contained. 1: not. Anything else (128: the tip is unknown here): not proven.
                $null = Invoke-LocalGit @('merge-base', '--is-ancestor', $masterTip, $headSha)
                $ancestry = $LASTEXITCODE
            }
            if ($ancestry -eq 1) { $masterProblem = 'master has commits that K does not have' }
            elseif ($ancestry -ne 0) { $masterProblem = "it cannot be proven that master is in K (git exit $ancestry; run git fetch first if the tip is unknown here)" }
        }
        if ($masterProblem) {
            [Console]::Error.WriteLine("sprint-close-guard: BLOCKING sprint S$sprintNum close commit.")
            [Console]::Error.WriteLine('')
            [Console]::Error.WriteLine("K is not proven to contain master: $masterProblem.")
            [Console]::Error.WriteLine("  master on the remote: $masterTip")
            [Console]::Error.WriteLine("  K:                    $headSha")
            [Console]::Error.WriteLine('')
            [Console]::Error.WriteLine("A pull-request run tests K together with master, so K's green run would speak for something else.")
            [Console]::Error.WriteLine('Merge master, then review and test the new K. Or give the reason in a waiver:')
            [Console]::Error.WriteLine("  $ciHealthWaiver")
            exit 2
        }
        $gates['master in K'] = 'ok'
    }

    # (2) K's newest "StatsTid CI" run, whatever started it, must be finished and green. The newest is chosen
    # first and judged after. No filter on GitHub's side but the commit: in S144 a filter on status was
    # answered with an old run. A rerun counts with its current attempt, since GitHub reports that one.
    $gates["K's run"] = 'BLOCKED'
    $ghExe = 'gh'
    if ($env:STATSTID_GH_EXE_MOCK -and $sprintNum -eq '99') {
        [Console]::Error.WriteLine('sprint-close-guard: CI-health gate using MOCKED conclusion (a prepared program, test seam, S99 only)')
        $ghExe = $env:STATSTID_GH_EXE_MOCK
    }
    $gh = Invoke-Bounded $ghExe "run list --commit $headSha --limit 1000 --json databaseId,status,conclusion,createdAt,url,headSha,workflowName"
    if (-not $gh.Asked -or $gh.ExitCode -ne 0) {
        [Console]::Error.WriteLine("sprint-close-guard: COULD NOT ASK GitHub for K's CI run ($($gh.Why)); allowing with this note. NOT PROVEN: that K was tested.")
        $gates["K's run"] = 'could not ask'
    } else {
        $runProblem = ''
        $runs = @()
        try {
            if (-not $gh.Out.Trim().StartsWith('[')) { throw 'not a list' }
            # Captured first: Windows PowerShell 5.1 sends a JSON array down the pipeline as one object.
            $allRuns = ConvertFrom-Json $gh.Out
            $runs = @($allRuns | Where-Object { $_.workflowName -eq 'StatsTid CI' -and $_.headSha -eq $headSha } |
                Sort-Object createdAt, { [long]$_.databaseId } -Descending)
        } catch {
            $runProblem = "GitHub's answer cannot be read ($($_.Exception.Message))"
        }
        if (-not $runProblem) {
            if ($runs.Count -eq 0) {
                $runProblem = 'MISSING: K has no "StatsTid CI" run. Push K on a branch with a pull request to master.'
            } else {
                $newest = $runs[0]
                $ciRunNote = "$($newest.databaseId) $($newest.status) $($newest.conclusion)".Trim()
                if ($newest.status -ne 'completed') { $runProblem = "NOT FINISHED: K's newest run is '$($newest.status)'. Wait for it. $($newest.url)" }
                elseif ($newest.conclusion -ne 'success') { $runProblem = "NOT GREEN: K's newest run ended with '$($newest.conclusion)'. $($newest.url)" }
            }
        }
        if ($runProblem) {
            [Console]::Error.WriteLine("sprint-close-guard: BLOCKING sprint S$sprintNum close commit.")
            [Console]::Error.WriteLine('')
            [Console]::Error.WriteLine($runProblem)
            [Console]::Error.WriteLine("  K: $headSha")
            [Console]::Error.WriteLine('')
            [Console]::Error.WriteLine('A sprint closes only on a version that CI has tested. Or give the reason in a waiver:')
            [Console]::Error.WriteLine("  $ciHealthWaiver")
            exit 2
        }
        $gates["K's run"] = 'ok'
    }
}

$guardResult = 'ALLOWED'
exit 0

} catch {
    # An error in this file blocks, and says so: an uncaught one would end the hook with exit 1, which lets the
    # commit through. This code runs only for a close, and the full waiver above is the way past a broken guard.
    $guardResult = "BLOCKED by an error in the guard, line $($_.InvocationInfo.ScriptLineNumber)"
    [Console]::Error.WriteLine("sprint-close-guard: BLOCKING sprint S$sprintNum close commit: the guard itself failed at line $($_.InvocationInfo.ScriptLineNumber): $($_.Exception.Message)")
    exit 2
} finally {
    # An error in here would turn a block into exit 1, so it blocks too.
    try {
        $kText = if ($headSha) { $headSha } else { '-' }
        $gateText = ($gates.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join '; '
        $summary = "K $kText | $guardResult | $gateText | run $ciRunNote | master $masterTip | $([int]$guardClock.Elapsed.TotalSeconds) s"
        Write-CloseRecord $summary
        if ($guardResult -eq 'ALLOWED') { [Console]::Error.WriteLine("sprint-close-guard: S$sprintNum $summary") }
    } catch {
        [Console]::Error.WriteLine("sprint-close-guard: BLOCKING: the record could not be made ($($_.Exception.Message))")
        exit 2
    }
}
