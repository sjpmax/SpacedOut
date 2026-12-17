# Watches .devnotes/ for new F1 notes and wakes Claude Code to handle them.
# No model runs while waiting: this is a plain loop that checks the folder every few seconds.
#
# Run it by double-clicking Tools\watch-devnotes.bat, or from PowerShell:
#   powershell -ExecutionPolicy Bypass -File Tools\watch-devnotes.ps1
# Stop it with Ctrl+C or by closing the window.

param(
    [int]$PollSeconds = 5,
    [int]$RetryAfterSeconds = 60
)

$ErrorActionPreference = 'Stop'
$ProjectRoot = Resolve-Path (Join-Path $PSScriptRoot '..')
$NotesDir = Join-Path $ProjectRoot '.devnotes'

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

function Set-Seen($file) {
    # Instant feedback in the game's panel: SENT -> SEEN before Claude even starts.
    $text = Get-Content $file.FullName -Raw
    $new = $text -replace '"status"\s*:\s*"new"', '"status":"seen"'
    if ($new -ne $text) { Set-Content -Path $file.FullName -Value $new -NoNewline -Encoding UTF8 }
}

Write-Host "Watching $NotesDir for F1 notes. Ctrl+C to stop." -ForegroundColor Cyan
$lastRunFailedAt = [datetime]::MinValue

while ($true) {
    $pending = @(Get-PendingNotes)
    $cooling = ((Get-Date) - $lastRunFailedAt).TotalSeconds -lt $RetryAfterSeconds

    if ($pending.Count -gt 0 -and -not $cooling) {
        $pending | ForEach-Object { Set-Seen $_ }
        Write-Host ""
        Write-Host "$(Get-Date -Format T)  $($pending.Count) note(s): $($pending.Name -join ', ')" -ForegroundColor Yellow

        $steps = (Get-Content $StepsFile -Raw) -replace '(?s)^---.*?---\s*', ''
        $prompt = "You were started by the dev-notes watcher, running in the Unity project folder, so the notes are in .devnotes/ and the game's code is under Assets/. Handle every note whose status is ""new"" or ""seen"".`n`n$steps"

        Push-Location $ProjectRoot
        try {
            claude -p $prompt --allowedTools $AllowedTools --permission-mode acceptEdits
            $ok = ($LASTEXITCODE -eq 0)
        } finally { Pop-Location }

        if (-not $ok -or @(Get-PendingNotes).Count -gt 0) {
            Write-Host "Some notes weren't finished. Trying again in $RetryAfterSeconds s." -ForegroundColor Red
            $lastRunFailedAt = Get-Date
        } else {
            Write-Host "$(Get-Date -Format T)  Done. Waiting for the next note." -ForegroundColor Green
        }
    }
    Start-Sleep -Seconds $PollSeconds
}
