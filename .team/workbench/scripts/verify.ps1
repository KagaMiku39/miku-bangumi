[CmdletBinding()]
param(
    [string]$ProjectRoot = '',
    [string]$AgentRoot = 'D:\agent'
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($ProjectRoot)) {
    $scriptCheckout = Join-Path $PSScriptRoot '..\..\..'
    $oldPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $commonLines = @(& git --no-pager -C $scriptCheckout rev-parse --path-format=absolute --git-common-dir 2>$null)
        $commonCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $oldPreference
    }
    if ($commonCode -ne 0 -or $commonLines.Count -eq 0 -or [string]::IsNullOrWhiteSpace([string]$commonLines[-1])) {
        throw "Cannot locate the canonical Git repository from: $scriptCheckout"
    }
    $commonDir = [IO.Path]::GetFullPath(([string]$commonLines[-1]).Trim())
    $ProjectRoot = Split-Path -Parent $commonDir
    if (-not (Test-Path -LiteralPath (Join-Path $ProjectRoot '.git'))) {
        throw "Git common dir is not inside an expected repository: $commonDir"
    }
}
if ([string]::IsNullOrWhiteSpace($AgentRoot)) {
    throw 'AgentRoot must not be empty.'
}
$ProjectRoot = [IO.Path]::GetFullPath($ProjectRoot).TrimEnd('\')
$AgentRoot = [IO.Path]::GetFullPath($AgentRoot).TrimEnd('\')

$script:PassCount = 0
$script:WarnCount = 0
$script:FailCount = 0
$script:InfoCount = 0

function Add-Result {
    param([string]$Status, [string]$Name, [string]$Detail)
    switch ($Status) {
        'PASS' { $script:PassCount++ }
        'WARN' { $script:WarnCount++ }
        'FAIL' { $script:FailCount++ }
        default { $script:InfoCount++ }
    }
    Write-Host ("[{0}] {1}: {2}" -f $Status, $Name, $Detail)
}

function Invoke-Git {
    param([string[]]$Arguments)
    $oldPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $output = @(& git @Arguments 2>$null)
    $code = $LASTEXITCODE
    $ErrorActionPreference = $oldPreference
    return [pscustomobject]@{ Code = $code; Output = $output }
}

function Resolve-NormalPath {
    param([string]$Path)
    if ([string]::IsNullOrWhiteSpace($Path)) { return '' }
    $value = $Path
    if ($value.StartsWith('\??\')) { $value = $value.Substring(4) }
    if (-not [IO.Path]::IsPathRooted($value)) {
        $value = Join-Path (Get-Location).Path $value
    }
    return [IO.Path]::GetFullPath($value).TrimEnd('\')
}

Write-Host 'miku-bangumi workbench verification (read-only)'
Write-Host "ProjectRoot: $ProjectRoot"
Write-Host "AgentRoot:   $AgentRoot"
Write-Host ''

if ($PSVersionTable.PSVersion.Major -ge 7) {
    Add-Result 'PASS' 'PowerShell' ("{0} (team.ps1 and work.ps1 require 7+)" -f $PSVersionTable.PSVersion.ToString())
}
else {
    Add-Result 'WARN' 'PowerShell' ("{0} found; install PowerShell 7 before running .team\team.ps1" -f $PSVersionTable.PSVersion.ToString())
}

$gitCommand = Get-Command git -ErrorAction SilentlyContinue
$gitAvailable = $null -ne $gitCommand
if ($gitAvailable) {
    $gitVersionText = [string](& git --version)
    Add-Result 'PASS' 'git' $gitVersionText
    if ($gitVersionText -match '(\d+)\.(\d+)') {
        $gitMajor = [int]$Matches[1]
        $gitMinor = [int]$Matches[2]
        if ($gitMajor -lt 2 -or ($gitMajor -eq 2 -and $gitMinor -lt 35)) {
            Add-Result 'WARN' 'Git version' 'Git 2.35+ is recommended for common-dir root resolution and zdiff3 conflict style'
        }
    }
}
else {
    Add-Result 'FAIL' 'git' 'git was not found on PATH'
}

$dotnetCommand = Get-Command dotnet -ErrorAction SilentlyContinue
if ($null -eq $dotnetCommand) {
    Add-Result 'WARN' '.NET SDK' 'dotnet was not found; project targets net10.0 / net10.0-windows'
}
else {
    $oldPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $sdks = @(& dotnet --list-sdks 2>$null)
    $dotnetCode = $LASTEXITCODE
    $ErrorActionPreference = $oldPreference
    $hasNet10 = $false
    foreach ($line in $sdks) {
        if ($line -match '^10\.') { $hasNet10 = $true }
    }
    if ($dotnetCode -eq 0 -and $hasNet10) {
        Add-Result 'PASS' '.NET SDK' 'a .NET 10 SDK is installed'
    }
    else {
        Add-Result 'WARN' '.NET SDK' 'no 10.x SDK found; install .NET 10 SDK before building'
    }
}

$requiredFiles = @(
    'AGENTS.md',
    '.gitignore',
    '.gitattributes',
    '.team\README.md',
    '.team\NEXT.md',
    '.team\requirements.md',
    '.team\team.ps1',
    '.team\work.ps1',
    '.team\workbench\README.md',
    '.team\workbench\docs\workstation-map.md',
    '.team\workbench\docs\collaboration.md',
    '.team\workbench\docs\two-machine.md',
    '.team\workbench\docs\new-machine.md',
    '.team\workbench\docs\security.md',
    '.team\workbench\prompts\00-new-machine-setup.md',
    '.team\workbench\prompts\01-shared-continuation.md',
    '.team\workbench\prompts\02-dsh.md',
    '.team\workbench\prompts\03-codex.md',
    '.team\workbench\prompts\04-minimax.md',
    '.team\workbench\scripts\bootstrap.ps1',
    '.team\workbench\scripts\verify.ps1',
    '.team\workbench\templates\control.json',
    '.team\workbench\templates\flash-review.yml',
    '.team\workbench\templates\codex-project-snippet.toml'
)
$missingFiles = @()
foreach ($relative in $requiredFiles) {
    if (-not (Test-Path -LiteralPath (Join-Path $ProjectRoot $relative))) {
        $missingFiles += $relative
    }
}
if ($missingFiles.Count -eq 0) {
    Add-Result 'PASS' 'handoff files' ("{0} required files are present" -f $requiredFiles.Count)
}
else {
    Add-Result 'FAIL' 'handoff files' ("missing: {0}" -f ($missingFiles -join ', '))
}

$requiredDirs = @(
    (Join-Path $AgentRoot 'ai'),
    (Join-Path $AgentRoot 'ai\projects'),
    (Join-Path $AgentRoot 'ai\software'),
    (Join-Path $AgentRoot 'ai\archives'),
    (Join-Path $AgentRoot 'codex'),
    (Join-Path $AgentRoot 'minimax'),
    (Join-Path $AgentRoot 'dsh'),
    (Join-Path $ProjectRoot '.agents\worktrees')
)
$missingDirs = @()
foreach ($dir in $requiredDirs) {
    if (-not (Test-Path -LiteralPath $dir -PathType Container)) { $missingDirs += $dir }
}
if ($missingDirs.Count -eq 0) {
    Add-Result 'PASS' 'directory layout' 'agent/ai/projects/software/archives skeleton is present'
}
else {
    Add-Result 'FAIL' 'directory layout' ("missing: {0}" -f ($missingDirs -join ', '))
}

$alias = Join-Path $AgentRoot 'minimax\miku-bangumi-ui'
if (-not (Test-Path -LiteralPath $alias)) {
    Add-Result 'FAIL' 'MiniMax junction' "missing: $alias"
}
else {
    $item = Get-Item -Force -LiteralPath $alias
    $matched = $false
    if ($item.LinkType -eq 'Junction') {
        foreach ($target in @($item.Target)) {
            if ((Resolve-NormalPath -Path ([string]$target)) -ieq $ProjectRoot) { $matched = $true }
        }
    }
    if ($matched) {
        Add-Result 'PASS' 'MiniMax junction' "$alias -> $ProjectRoot"
    }
    else {
        Add-Result 'FAIL' 'MiniMax junction' "expected a junction to $ProjectRoot; found LinkType=$($item.LinkType), Target=$($item.Target)"
    }
}

$controlPath = Join-Path $ProjectRoot '.team\control.json'
if (-not (Test-Path -LiteralPath $controlPath)) {
    Add-Result 'FAIL' 'control.json' "missing: $controlPath (run bootstrap.ps1)"
}
else {
    try {
        $control = Get-Content -LiteralPath $controlPath -Raw -Encoding UTF8 | ConvertFrom-Json
        $leadOk = @('codex', 'dsh', 'minimax') -contains [string]$control.lead
        $generationOk = $null -ne $control.generation -and [int]$control.generation -ge 1
        $runsOk = $null -ne $control.PSObject.Properties['runs']
        if ($leadOk -and $generationOk -and $runsOk) {
            Add-Result 'PASS' 'control.json' ("lead={0}, generation={1}, runs present" -f $control.lead, $control.generation)
        }
        else {
            Add-Result 'FAIL' 'control.json' 'lead/generation/runs is not a valid initial team state'
        }
    }
    catch {
        Add-Result 'FAIL' 'control.json' ("cannot parse: {0}" -f $_.Exception.Message)
    }
}

if (-not $gitAvailable) {
    Add-Result 'FAIL' 'Git repository' 'skipped because git is unavailable'
}
else {
    $gitBase = @('-c', "safe.directory=$ProjectRoot", '-C', $ProjectRoot)
    $inside = Invoke-Git -Arguments ($gitBase + @('rev-parse', '--is-inside-work-tree'))
    if ($inside.Code -ne 0 -or ($inside.Output -join '').Trim() -ne 'true') {
        Add-Result 'FAIL' 'Git repository' "$ProjectRoot is not a usable Git working tree"
    }
    else {
        Add-Result 'PASS' 'Git repository' 'working tree detected'
        $branchResult = Invoke-Git -Arguments ($gitBase + @('branch', '--show-current'))
        $branch = ($branchResult.Output -join '').Trim()
        if ($branchResult.Code -eq 0 -and $branch -eq 'main') {
            Add-Result 'PASS' 'Git branch' 'main'
        }
        else {
            Add-Result 'FAIL' 'Git branch' ("expected main, found '{0}'" -f $branch)
        }
        $remoteResult = Invoke-Git -Arguments ($gitBase + @('remote', 'get-url', 'origin'))
        $remote = ($remoteResult.Output -join '').Trim()
        if ($remoteResult.Code -eq 0 -and $remote.Length -gt 0) {
            Add-Result 'PASS' 'Git origin' $remote
        }
        else {
            Add-Result 'WARN' 'Git origin' 'origin is not configured yet'
        }
        $statusResult = Invoke-Git -Arguments ($gitBase + @('status', '--porcelain'))
        if ($statusResult.Code -eq 0) {
            $changes = @($statusResult.Output | Where-Object { ([string]$_).Length -gt 0 })
            if ($changes.Count -eq 0) {
                Add-Result 'PASS' 'working tree' 'clean'
            }
            else {
                Add-Result 'INFO' 'working tree' ("{0} changed/untracked entries exist; preserve other people's work" -f $changes.Count)
            }
        }
        else {
            Add-Result 'WARN' 'working tree' 'git status could not be read'
        }

        $nameResult = Invoke-Git -Arguments ($gitBase + @('config', '--get', 'user.name'))
        $emailResult = Invoke-Git -Arguments ($gitBase + @('config', '--get', 'user.email'))
        $gitName = ($nameResult.Output -join '').Trim()
        $gitEmail = ($emailResult.Output -join '').Trim()
        if ($gitName -and $gitEmail) {
            Add-Result 'PASS' 'Git identity' ("{0} <{1}>" -f $gitName, $gitEmail)
        }
        else {
            Add-Result 'WARN' 'Git identity' 'user.name/user.email missing; set a repo-local identity before committing'
        }

        $machineResult = Invoke-Git -Arguments ($gitBase + @('config', '--get', 'miku.machineId'))
        $machine = ($machineResult.Output -join '').Trim()
        if ($machine -match '^[a-z][a-z0-9-]{1,15}$') {
            Add-Result 'PASS' 'machine id' ("{0} (use a different id on every PC)" -f $machine)
        }
        else {
            Add-Result 'WARN' 'machine id' 'miku.machineId missing or invalid; run bootstrap.ps1 -MachineId <pc-a|pc-b|...>'
        }

        $longPathsResult = Invoke-Git -Arguments ($gitBase + @('config', '--get', 'core.longpaths'))
        if (($longPathsResult.Output -join '').Trim() -eq 'true') {
            Add-Result 'PASS' 'Git long paths' 'core.longpaths=true'
        }
        else {
            Add-Result 'WARN' 'Git long paths' 'core.longpaths is not true; run bootstrap.ps1 again'
        }

        $worktreesResult = Invoke-Git -Arguments ($gitBase + @('worktree', 'list', '--porcelain'))
        if ($worktreesResult.Code -eq 0) {
            $worktreeCount = @($worktreesResult.Output | Where-Object { ([string]$_) -like 'worktree *' }).Count
            $linkedCount = [Math]::Max(0, $worktreeCount - 1)
            Add-Result 'INFO' 'Git worktrees' ("{0} linked task worktree(s); canonical main must stay clean" -f $linkedCount)
        }
    }
}

$helper = ''
$oldPreference = $ErrorActionPreference
$ErrorActionPreference = 'Continue'
if ($gitAvailable) {
    $helperLines = @(& git config --show-origin --get-all credential.helper 2>$null | Where-Object { -not [string]::IsNullOrWhiteSpace([string]$_) })
    $helper = ($helperLines | ForEach-Object { ([string]$_).Trim() -replace '\s+', ' ' }) -join '; '
}
$ErrorActionPreference = $oldPreference
if (-not [string]::IsNullOrWhiteSpace($helper)) {
    Add-Result 'PASS' 'Git credential helper' $helper
}
else {
    Add-Result 'WARN' 'Git credential helper' 'not configured in any scope; use Git Credential Manager for the private clone/push'
}

$ragScript = Join-Path $AgentRoot 'ai\projects\rag\search.ps1'
if (Test-Path -LiteralPath $ragScript) {
    Add-Result 'PASS' 'optional RAG' $ragScript
}
else {
    Add-Result 'WARN' 'optional RAG' 'not installed; use git grep / file search and record pending index sync'
}

Write-Host ''
Write-Host ("Summary: PASS={0} WARN={1} FAIL={2} INFO={3}" -f $script:PassCount, $script:WarnCount, $script:FailCount, $script:InfoCount)
Write-Host 'Manual checks that this script cannot perform:'
Write-Host '  - Sign in to DSH, Codex and MiniMax on this PC.'
Write-Host '  - Add/open the canonical project in all three clients; keep one canonical project per client.'
Write-Host '  - Choose models available to this account; do not copy credentials or app databases.'
Write-Host '  - Optionally deploy the local RAG separately if needed.'

if ($script:FailCount -gt 0) { exit 1 }
exit 0
