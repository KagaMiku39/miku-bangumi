#requires -Version 7.0
<#
.SYNOPSIS
Stop the local nightly Codex auto-continuation supervisor.
.DESCRIPTION
Creates the STOP flag, stops the scheduled task, and terminates only the
supervisor process whose command line references night-gpt-continue.py.
Use -Unregister to also remove the scheduled task. Re-run install-night-gpt.ps1
to resume.
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = '',
    [string]$TaskName = '',
    [switch]$Unregister
)

$ErrorActionPreference = 'Continue'
if ([string]::IsNullOrWhiteSpace($RepoRoot)) {
    $RepoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
} else {
    $RepoRoot = [IO.Path]::GetFullPath($RepoRoot)
}
$machineId = (& git -c safe.directory=* -C $RepoRoot config --local --get miku.machineId 2>$null)
$commonDir = (& git -c safe.directory=* -C $RepoRoot rev-parse --path-format=absolute --git-common-dir 2>$null)
if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace($commonDir)) {
    $commonDir = [IO.Path]::GetFullPath([string]$commonDir)
    if ((Split-Path -Leaf $commonDir) -eq '.git') { $RepoRoot = Split-Path -Parent $commonDir }
}
if ([string]::IsNullOrWhiteSpace($TaskName)) {
    if ([string]::IsNullOrWhiteSpace($machineId)) { $machineId = 'pc' }
    $TaskName = "MikuBangumi Night GPT ($machineId)"
}

$stateDir = Join-Path $RepoRoot '.team\night-gpt'
New-Item -ItemType Directory -Force -Path $stateDir | Out-Null
$stopFile = Join-Path $stateDir 'STOP'
[IO.File]::WriteAllText($stopFile, "Stopped by user at $(Get-Date -Format o)`n")

$task = Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
if ($task) {
    Stop-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
    if ($Unregister) { Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false -ErrorAction SilentlyContinue }
}

$pidFile = Join-Path $stateDir 'supervisor.pid'
if (Test-Path -LiteralPath $pidFile) {
    $procId = 0
    if ([int]::TryParse((Get-Content -LiteralPath $pidFile -Raw).Trim(), [ref]$procId)) {
        $proc = Get-CimInstance Win32_Process -Filter "ProcessId=$procId" -ErrorAction SilentlyContinue
        if ($proc -and $proc.CommandLine -match 'night-gpt-continue\.py') {
            Stop-Process -Id $procId -Force -ErrorAction SilentlyContinue
        }
    }
    Remove-Item -LiteralPath $pidFile -Force -ErrorAction SilentlyContinue
}

Write-Host "STOP flag written: $stopFile"
if ($task) {
    if ($Unregister) { Write-Host "Unregistered task: $TaskName" }
    else { Write-Host "Stopped task: $TaskName (task remains registered; install script resumes it)" }
}
