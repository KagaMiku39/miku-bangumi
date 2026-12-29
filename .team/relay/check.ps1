#requires -Version 7.0
param([string]$AccountMask, [string]$PeerMask, [string]$SnapshotPath, [ValidateSet("codex","minimax","dsh")][string]$Agent)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/validate.ps1"
$common = git -C $PSScriptRoot rev-parse --path-format=absolute --git-common-dir
if ($LASTEXITCODE -or (Split-Path $common -Leaf) -ne ".git") { throw "无法定位规范仓库" }
$root = Split-Path $common -Parent
function Read-RelayGit {
    $value = git -C $root @args
    if ($LASTEXITCODE) { throw 'Git 检查失败' }
    $value
}
if ((Read-RelayGit branch --show-current) -ne 'main' -or (Read-RelayGit status --porcelain)) { throw '请从干净规范 main 执行' }
$device = Read-RelayGit config --local miku.machineId
$queue = Get-Content "$PSScriptRoot/queue.json" -Raw | ConvertFrom-Json
$snapshot = if ($SnapshotPath) { Get-Content -LiteralPath $SnapshotPath -Raw | ConvertFrom-Json }
if ($SnapshotPath -and !$snapshot) { throw '快照为空' }
$codexHome = if ($env:CODEX_HOME) { $env:CODEX_HOME } else { "$HOME/.codex" }
$configPath = Join-Path $codexHome 'config.toml'
$ambient = Assert-AmbientSuggestionsDisabled $configPath
$directory = Join-Path $codexHome automations
$files = @()
if (Test-Path $directory) {
    $files = @(Get-ChildItem $directory -Recurse -File -Filter automation.toml | ForEach-Object FullName)
}
$tasks = Get-ScheduledTask | Where-Object {
    $_.State -ne 'Disabled' -and ($_.TaskName -match 'Miku.*Night|米库.*夜间' -or
        ($_.Actions.Arguments -join ' ') -match 'night-gpt-continue\.py|Miku-Codex-Night')
}
$watchers = Get-CimInstance Win32_Process | Where-Object {
    $_.ProcessId -ne $PID -and $_.Name -match '^(pythonw?|py|pwsh|powershell|cmd)\.exe$' -and
        $_.CommandLine -match 'night-gpt-continue\.py|Miku-Codex-Night|miku.*watchdog'
}
$refs = @{}
foreach ($line in (Read-RelayGit ls-remote --heads origin)) {
    if ($line -match '^([a-f0-9]{40})\s+refs/heads/(.+)$') { $refs[$Matches[2]] = $Matches[1] }
}
$main = Read-RelayGit rev-parse main
if ($refs.main -ne $main) { throw '远端 main 已变化，重新同步' }
Assert-RelayState $queue $device $main (Read-RelayGit rev-parse origin/main) $files $tasks $watchers $AccountMask $PeerMask $snapshot $refs
$routing = Get-Content "$PSScriptRoot/routing.json" -Raw | ConvertFrom-Json
Get-RelayRoute $queue $routing $Agent $snapshot
if ($Agent) { & "$PSScriptRoot/clients.ps1" }
if (!$Agent) { Write-Warning '只查状态，接单须传 -Agent' }
if (!$AccountMask -or !$PeerMask) { Write-Warning '未比较两台账号，请按手册核对界面和交接条件。' }
if ($ambient -eq 'missing') { Write-Warning '未找到 config.toml，无法确认 ambient suggestions 已关闭；请按 context-cache.md 设置。' }
elseif ($ambient -eq 'unset') { Write-Warning 'config.toml 未显式设置 ambient-suggestions-enabled=false；新版可能默认开启，请设置并重启 Codex。' }
Write-Output "LOCAL PASS $device main=$main automationFiles=$($files.Count) ambient=$ambient；仍须核对 GitHub、界面和旧写入者。"
