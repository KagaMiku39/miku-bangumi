#requires -Version 7.0
<#
.SYNOPSIS
Install/start the local nightly Codex auto-continuation supervisor for this PC.
.DESCRIPTION
Registers a Windows Scheduled Task that runs at logon and periodically restarts
the supervisor if it exits. The supervisor itself waits for the account's
Codex 5-hour quota reset, creates fresh same-role sessions and starts the night
prompt, then repeats at later resets until stopped by the user.
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = '',
    [string]$TaskName = ''
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($RepoRoot)) {
    $RepoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
} else {
    $RepoRoot = [IO.Path]::GetFullPath($RepoRoot)
}
$git = @('-c', 'safe.directory=*', '-C', $RepoRoot)
$commonDir = (& git @git rev-parse --path-format=absolute --git-common-dir 2>$null)
if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace($commonDir)) {
    $commonDir = [IO.Path]::GetFullPath([string]$commonDir)
    if ((Split-Path -Leaf $commonDir) -eq '.git') { $RepoRoot = Split-Path -Parent $commonDir }
}
$machineId = (& git @git config --local --get miku.machineId 2>$null)
if ([string]::IsNullOrWhiteSpace($machineId)) { throw 'Set miku.machineId first (bootstrap.ps1 -MachineId <id>).' }
if ([string]::IsNullOrWhiteSpace($TaskName)) { $TaskName = "MikuBangumi Night GPT ($machineId)" }

$script = Join-Path $RepoRoot '.team\workbench\scripts\night-gpt-continue.py'
$prompt = Join-Path $RepoRoot '.team\workbench\prompts\06-night-gpt-role.md'
if (-not (Test-Path -LiteralPath $script)) { throw "Missing supervisor script: $script" }
if (-not (Test-Path -LiteralPath $prompt)) { throw "Missing role prompt: $prompt" }

$python = (Get-Command python.exe -ErrorAction Stop).Source
$pythonw = Join-Path (Split-Path $python) 'pythonw.exe'
if (-not (Test-Path -LiteralPath $pythonw)) { $pythonw = $python }

$stateDir = Join-Path $RepoRoot '.team\night-gpt'
New-Item -ItemType Directory -Force -Path $stateDir | Out-Null
$stopFile = Join-Path $stateDir 'STOP'
if (Test-Path -LiteralPath $stopFile) { Remove-Item -LiteralPath $stopFile -Force }

Write-Host '=== preparing the upcoming Codex sessions (no turns started, no quota used) ==='
& $python $script prepare
if ($LASTEXITCODE -ne 0) { throw "supervisor prepare failed with exit $LASTEXITCODE" }

$identity = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
$action = New-ScheduledTaskAction -Execute $pythonw -Argument ('-X utf8 "' + $script + '" run') -WorkingDirectory $RepoRoot
$triggerLogon = New-ScheduledTaskTrigger -AtLogOn -User $identity
$triggerRepeat = New-ScheduledTaskTrigger -Once -At ((Get-Date).AddMinutes(3)) -RepetitionInterval (New-TimeSpan -Minutes 30) -RepetitionDuration (New-TimeSpan -Days 365)
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable -ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances IgnoreNew -RestartCount 999 -RestartInterval (New-TimeSpan -Minutes 1) -Hidden
$principal = New-ScheduledTaskPrincipal -UserId $identity -LogonType Interactive -RunLevel Limited

Register-ScheduledTask -TaskName $TaskName -Action $action -Trigger @($triggerLogon, $triggerRepeat) -Settings $settings -Principal $principal -Force | Out-Null
Start-ScheduledTask -TaskName $TaskName
Start-Sleep -Seconds 3

Write-Host ''
Write-Host "Registered and started scheduled task: $TaskName"
Write-Host "  user: $identity"
Write-Host "  action: $pythonw $script run"
Write-Host "  state/log: $stateDir"
Write-Host 'Check with: Get-ScheduledTask -TaskName ''<name>'' | Get-ScheduledTaskInfo; Get-Content .team\night-gpt\supervisor.log -Tail 30'
Write-Host 'Stop with:  pwsh -NoProfile -File .team\workbench\scripts\stop-night-gpt.ps1'
