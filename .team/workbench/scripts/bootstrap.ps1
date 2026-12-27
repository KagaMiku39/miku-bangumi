[CmdletBinding()]
param(
    [string]$ProjectRoot = '',
    [string]$AgentRoot = 'D:\agent',
    [string]$MachineId = '',
    [switch]$DryRun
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
if ($MachineId -and $MachineId -notmatch '^[a-z][a-z0-9-]{1,15}$') {
    throw 'MachineId must be 2-16 lowercase letters, digits or hyphens, starting with a letter (for example pc-a or pc-b).'
}

$ProjectRoot = [IO.Path]::GetFullPath($ProjectRoot).TrimEnd('\')
$AgentRoot = [IO.Path]::GetFullPath($AgentRoot).TrimEnd('\')
$templates = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\templates'))

if (-not (Test-Path -LiteralPath (Join-Path $ProjectRoot '.git'))) {
    throw "ProjectRoot is not a Git working tree: $ProjectRoot"
}
if (-not (Test-Path -LiteralPath (Join-Path $ProjectRoot '.team\workbench\README.md'))) {
    throw "Workbench package is missing under: $ProjectRoot"
}
if (-not (Test-Path -LiteralPath $templates)) {
    throw "Templates directory is missing: $templates"
}

function Ensure-Directory {
    param([string]$Path)
    if (Test-Path -LiteralPath $Path) {
        $item = Get-Item -Force -LiteralPath $Path
        if (-not $item.PSIsContainer) {
            throw "A file exists where a directory is required: $Path"
        }
        Write-Host "[ok] directory      $Path"
        return
    }
    if ($DryRun) {
        Write-Host "[dry-run] create    $Path"
        return
    }
    New-Item -ItemType Directory -Path $Path -Force | Out-Null
    Write-Host "[created] directory $Path"
}

function Copy-TemplateIfMissing {
    param([string]$TemplateName, [string]$Destination, [string]$Label)
    if (Test-Path -LiteralPath $Destination) {
        Write-Host "[ok] existing       $Label -> $Destination"
        return
    }
    $source = Join-Path $templates $TemplateName
    if (-not (Test-Path -LiteralPath $source)) {
        throw "Missing template file: $source"
    }
    if ($DryRun) {
        Write-Host "[dry-run] copy      $source -> $Destination"
        return
    }
    Copy-Item -LiteralPath $source -Destination $Destination
    Write-Host "[created] $Label -> $Destination"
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

function Set-LocalGitConfig {
    param([string]$Key, [string]$Value)
    if ($DryRun) {
        Write-Host "[dry-run] git config $Key = $Value"
        return
    }
    $oldPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $output = @(& git -C $ProjectRoot config --local $Key $Value 2>&1)
        $code = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $oldPreference
    }
    if ($code -ne 0) {
        throw "git config --local $Key failed: $($output -join ' ')"
    }
    Write-Host "[ok] git config     $Key = $Value"
}

$projectHome = Join-Path $AgentRoot 'ai\software'
$projectsRoot = Join-Path $AgentRoot 'ai\projects'
$archivesRoot = Join-Path $AgentRoot 'ai\archives'
$codexRoot = Join-Path $AgentRoot 'codex'
$miniMaxRoot = Join-Path $AgentRoot 'minimax'
$dshRoot = Join-Path $AgentRoot 'dsh'
$worktreePool = Join-Path $ProjectRoot '.agents\worktrees'

if ($DryRun) { Write-Host '[dry-run] No files will be created or changed.' }

foreach ($path in @(
    (Join-Path $AgentRoot 'ai'),
    $projectsRoot,
    $projectHome,
    $archivesRoot,
    $codexRoot,
    $miniMaxRoot,
    $dshRoot,
    (Join-Path $ProjectRoot '.agents'),
    $worktreePool
)) {
    Ensure-Directory -Path $path
}

$alias = Join-Path $miniMaxRoot 'miku-bangumi-ui'
if (Test-Path -LiteralPath $alias) {
    $item = Get-Item -Force -LiteralPath $alias
    if ($item.LinkType -ne 'Junction') {
        throw "Path exists but is not a junction: $alias. Refusing to replace it."
    }
    $matched = $false
    foreach ($target in @($item.Target)) {
        if ((Resolve-NormalPath -Path ([string]$target)) -ieq $ProjectRoot) {
            $matched = $true
        }
    }
    if (-not $matched) {
        throw "Junction points elsewhere: $alias -> $($item.Target). Refusing to replace it."
    }
    Write-Host "[ok] junction       $alias -> $ProjectRoot"
}
elseif ($DryRun) {
    Write-Host "[dry-run] junction  $alias -> $ProjectRoot"
}
else {
    New-Item -ItemType Junction -Path $alias -Target $ProjectRoot | Out-Null
    Write-Host "[created] junction  $alias -> $ProjectRoot"
}

Copy-TemplateIfMissing -TemplateName 'control.json' `
    -Destination (Join-Path $ProjectRoot '.team\control.json') -Label 'control template'
Copy-TemplateIfMissing -TemplateName 'flash-review.yml' `
    -Destination (Join-Path $ProjectRoot '.team\flash-review.yml') -Label 'optional DSH review profile'

$poolIgnore = Join-Path $worktreePool '.gitignore'
if (Test-Path -LiteralPath $poolIgnore) {
    Write-Host "[ok] existing       worktree pool ignore -> $poolIgnore"
}
elseif ($DryRun) {
    Write-Host "[dry-run] write     $poolIgnore"
}
else {
    [IO.File]::WriteAllText($poolIgnore, "*`n")
    Write-Host "[created] worktree pool ignore -> $poolIgnore"
}

foreach ($pair in @(
        @('core.longpaths', 'true'),
        @('core.quotepath', 'false'),
        @('fetch.prune', 'true'),
        @('pull.ff', 'only'),
        @('push.autoSetupRemote', 'true'),
        @('rerere.enabled', 'true'),
        @('merge.conflictStyle', 'zdiff3')
    )) {
    Set-LocalGitConfig -Key $pair[0] -Value $pair[1]
}

$currentMachineId = ''
$oldPreference = $ErrorActionPreference
$ErrorActionPreference = 'Continue'
$machineOutput = @(& git -C $ProjectRoot config --local --get miku.machineId 2>$null)
$machineCode = $LASTEXITCODE
$ErrorActionPreference = $oldPreference
if ($machineCode -eq 0) {
    $currentMachineId = ($machineOutput -join '').Trim()
}
if ($MachineId) {
    if ($currentMachineId -and $currentMachineId -ne $MachineId) {
        throw "This checkout already uses machine id '$currentMachineId'; refusing to replace it with '$MachineId'."
    }
    if ($currentMachineId -eq $MachineId) {
        Write-Host "[ok] machine id     $MachineId"
    }
    else {
        Set-LocalGitConfig -Key 'miku.machineId' -Value $MachineId
    }
}
elseif ($currentMachineId) {
    Write-Host "[ok] machine id     $currentMachineId"
}
else {
    Write-Host '[warn] machine id   not set; rerun with -MachineId pc-a (or another unique id for this PC)'
}

Write-Host ''
Write-Host 'Bootstrap completed. No client database, login state or global config was modified.'
Write-Host 'Manual steps on the new PC:'
Write-Host '  1. Sign in separately to DSH, Codex and MiniMax.'
Write-Host "  2. Set this repo's local user.name and user.email (do not copy another PC's credentials)."
Write-Host '  3. Add/open D:\agent\ai\software\miku-bangumi in all three clients; keep one canonical project per client.'
Write-Host '  4. Keep main clean; create task worktrees with .team\work.ps1 new -Agent <id> -Task <task> and deliver through a GitHub PR.'
Write-Host '  5. Install PowerShell 7 and .NET 10 SDK if verify.ps1 reports them missing.'
Write-Host '  6. Run verify.ps1, then paste prompts\00-new-machine-setup.md into the first agent.'
Write-Host 'The project-specific MachineId and Git settings above are stored only in this clone''s .git/config.'
if ($DryRun) { Write-Host '[dry-run] Nothing was changed.' }
