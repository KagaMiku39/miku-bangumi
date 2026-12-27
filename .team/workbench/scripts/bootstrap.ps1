[CmdletBinding()]
param(
    [string]$ProjectRoot = '',
    [string]$AgentRoot = 'D:\agent',
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($ProjectRoot)) {
    $ProjectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
}
if ([string]::IsNullOrWhiteSpace($AgentRoot)) {
    throw 'AgentRoot must not be empty.'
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

$projectHome = Join-Path $AgentRoot 'ai\software'
$projectsRoot = Join-Path $AgentRoot 'ai\projects'
$archivesRoot = Join-Path $AgentRoot 'ai\archives'
$codexRoot = Join-Path $AgentRoot 'codex'
$miniMaxRoot = Join-Path $AgentRoot 'minimax'
$dshRoot = Join-Path $AgentRoot 'dsh'

if ($DryRun) { Write-Host '[dry-run] No files will be created or changed.' }

foreach ($path in @(
    (Join-Path $AgentRoot 'ai'),
    $projectsRoot,
    $projectHome,
    $archivesRoot,
    $codexRoot,
    $miniMaxRoot,
    $dshRoot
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

Write-Host ''
Write-Host 'Bootstrap completed. No client database, login state or global config was modified.'
Write-Host 'Manual steps on the new PC:'
Write-Host '  1. Sign in separately to DSH, Codex and MiniMax.'
Write-Host '  2. Add/open D:\agent\ai\software\miku-bangumi in all three clients; keep one canonical project per client.'
Write-Host '  3. Install PowerShell 7 and .NET 10 SDK if verify.ps1 reports them missing.'
Write-Host '  4. Run verify.ps1, then paste prompts\00-new-machine-setup.md into the first agent.'
if ($DryRun) { Write-Host '[dry-run] Nothing was changed.' }
