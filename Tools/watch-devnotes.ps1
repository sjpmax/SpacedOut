# Watches .devnotes/ for new F1 notes and wakes Claude Code to handle them.
# No model runs while waiting: this is a plain loop that checks the folder every few seconds.
#
# While Claude works, each step it takes (reading a file, editing, committing...) is printed
# here and written to .devnotes/watcher.state, which the in-game notes panel shows live.
#
# Start it from Unity (Spaced Out > Dev Notes > Start Watcher), by double-clicking
# Tools\watch-devnotes.bat, or from PowerShell:
#   powershell -ExecutionPolicy Bypass -File Tools\watch-devnotes.ps1
# Stop it with Ctrl+C or by closing the window.

param(
    [int]$PollSeconds = 3,
    [int]$RetryAfterSeconds = 60
)

$ErrorActionPreference = 'Stop'
$ProjectRoot = Resolve-Path (Join-Path $PSScriptRoot '..')
$NotesDir = Join-Path $ProjectRoot '.devnotes'
$StateFile = Join-Path $NotesDir 'watcher.state'
$Host.UI.RawUI.WindowTitle = 'Claude dev-notes watcher'

if (-not (Get-Command claude -ErrorAction SilentlyContinue)) {
    Write-Host "Claude Code's command line ('claude') isn't on PATH." -ForegroundColor Red
    Write-Host "Install it from https://code.claude.com/docs/en/setup, sign in once by running 'claude', then start this again."
    Read-Host 'Press Enter to close'
    exit 1
}

# The steps Claude follows, from the first of these that exists.
$StepFiles = @(
    (Join-Path $ProjectRoot '.claude\commands\process-notes.md'),
    (Join-Path $ProjectRoot 'Tools\process-notes.md'),
    (Join-Path $ProjectRoot '..\docs\process-notes.md')
)
$StepsFile = $StepFiles | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $StepsFile) { Write-Host "Can't find process-notes.md" -ForegroundColor Red; exit 1 }

# Only what a note fix needs: read and edit files, and commit with git.
$AllowedTools = @(
    'Read', 'Edit', 'Write', 'Glob', 'Grep',
    'Bash(git status:*)', 'Bash(git diff:*)', 'Bash(git log:*)',
    'Bash(git add:*)', 'Bash(git commit:*)'
) -join ','

function Get-PendingNotes {
    if (-not (Test-Path $NotesDir)) { return @() }
    Get-ChildItem $NotesDir -Filter '*.json' | Where-Object {
        (Get-Content $_.FullName -Raw) -match '"status"\s*:\s*"(new|seen)"'
    }
}

function Mark-NewAsSeen {
    # Instant feedback in the game's panel: SENT -> SEEN, even while Claude is busy.
    if (-not (Test-Path $NotesDir)) { return }
    foreach ($f in Get-ChildItem $NotesDir -Filter '*.json') {
        $text = Get-Content $f.FullName -Raw
        $new = $text -replace '"status"\s*:\s*"new"', '"status":"seen"'
        if ($new -ne $text) {
            Set-Content -Path $f.FullName -Value $new -NoNewline -Encoding UTF8
            Write-Host "$(Get-Date -Format T)  New note: $($f.BaseName)" -ForegroundColor Yellow
        }
    }
}

function Write-State([string]$state, [string]$activity) {
    # Read by the game every couple of seconds. Plain JSON, one object.
    if (-not (Test-Path $NotesDir)) { New-Item -ItemType Directory $NotesDir | Out-Null }
    $obj = [ordered]@{
        state    = $state
        activity = $activity
        updated  = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    }
    try { ($obj | ConvertTo-Json -Compress) | Set-Content -Path $StateFile -NoNewline -Encoding UTF8 } catch { }
}

function Short([string]$s, [int]$max = 90) {
    if (-not $s) { return '' }
    $s = ($s -replace '\s+', ' ').Trim()
    if ($s.Length -gt $max) { $s.Substring(0, $max - 1) + '…' } else { $s }
}

function Describe-Tool($block) {
    $in = $block.input
    $file = if ($in.file_path) { Split-Path $in.file_path -Leaf } else { $null }
    switch ($block.name) {
        'Read'  { if ($file -like '*.png') { "Looking at the screenshot" } else { "Reading $file" } }
        'Edit'  { if ($file -like '*.json' -and $in.file_path -like '*devnotes*') { "Updating the note" } else { "Editing $file" } }
        'Write' { if ($in.file_path -like '*devnotes*') { "Updating the note" } else { "Writing $file" } }
        'Grep'  { "Searching for '$(Short $in.pattern 40)'" }
        'Glob'  { "Looking for files: $($in.pattern)" }
        'Bash'  { "Running: $(Short $in.command 60)" }
        default { "Using $($block.name)" }
    }
}

Write-Host "Watching $NotesDir for F1 notes. Ctrl+C to stop." -ForegroundColor Cyan
$lastFailedAt = [datetime]::MinValue
$lastIdleWrite = [datetime]::MinValue

try {
    while ($true) {
        Mark-NewAsSeen
        $pending = @(Get-PendingNotes)
        $cooling = ((Get-Date) - $lastFailedAt).TotalSeconds -lt $RetryAfterSeconds

        if ($pending.Count -eq 0 -or $cooling) {
            if (((Get-Date) - $lastIdleWrite).TotalSeconds -ge 5) {
                Write-State 'idle' ''
                $lastIdleWrite = Get-Date
            }
            Start-Sleep -Seconds $PollSeconds
            continue
        }

        $batch = $pending.Name
        Write-Host ""
        Write-Host "$(Get-Date -Format T)  Starting Claude on $($batch.Count) note(s): $($batch -join ', ')" -ForegroundColor Yellow
        Write-State 'busy' 'Starting Claude...'

        $steps = (Get-Content $StepsFile -Raw) -replace '(?s)^---.*?---\s*', ''
        $prompt = "You were started by the dev-notes watcher, running in the Unity project folder, so the notes are in .devnotes/ and the game's code is under Assets/. Handle every note whose status is ""new"" or ""seen"". Ignore .devnotes/watcher.state.`n`n$steps"

        $ok = $true
        Push-Location $ProjectRoot
        try {
            # stream-json gives one JSON event per line, so we can show each step as it happens.
            claude -p $prompt --output-format stream-json --verbose `
                   --allowedTools $AllowedTools --permission-mode acceptEdits |
            ForEach-Object {
                $line = "$_"
                Mark-NewAsSeen
                $ev = $null
                try { $ev = $line | ConvertFrom-Json } catch { }
                if (-not $ev) {
                    if ($line.Trim()) { Write-Host "  $line" -ForegroundColor DarkGray }
                    return
                }
                if ($ev.type -eq 'assistant' -and $ev.message.content) {
                    foreach ($block in $ev.message.content) {
                        if ($block.type -eq 'tool_use') {
                            $what = Describe-Tool $block
                            Write-Host "  > $what" -ForegroundColor Gray
                            Write-State 'busy' $what
                        }
                        elseif ($block.type -eq 'text' -and $block.text.Trim()) {
                            Write-Host "  Claude: $($block.text.Trim())" -ForegroundColor White
                            Write-State 'busy' (Short $block.text 120)
                        }
                    }
                }
                elseif ($ev.type -eq 'result') {
                    if ($ev.is_error) { $script:ok = $false; Write-Host "  Claude stopped with an error: $($ev.result)" -ForegroundColor Red }
                    $secs = [math]::Round($ev.duration_ms / 1000)
                    Write-Host "  Finished in ${secs}s." -ForegroundColor DarkGray
                }
            }
            if ($LASTEXITCODE -ne 0) { $ok = $false }
        } finally { Pop-Location }

        # Only the notes this run was given count. Notes sent mid-run go next, straight away.
        $stillOpen = @(Get-PendingNotes | Where-Object { $batch -contains $_.Name })
        if (-not $ok -or $stillOpen.Count -gt 0) {
            Write-Host "Not finished: $($stillOpen.Name -join ', '). Trying again in $RetryAfterSeconds s." -ForegroundColor Red
            Write-State 'idle' "Last run didn't finish. Retrying in $RetryAfterSeconds s."
            $lastFailedAt = Get-Date
        } else {
            Write-Host "$(Get-Date -Format T)  Done. Waiting for the next note." -ForegroundColor Green
            Write-State 'idle' ''
        }
        $lastIdleWrite = Get-Date
    }
}
finally {
    Write-State 'off' ''
}
