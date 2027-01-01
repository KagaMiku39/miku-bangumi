#requires -Version 7.3
[CmdletBinding()]
param([ValidateSet('Inventory','DSH','Recovery','M4','CodexVersion','MCode')][string]$Action='Inventory')
$MCodeRoot=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'MikuBangumi-Tools/mcode-0.9.3'
$ErrorActionPreference='Stop'
# No caller-supplied commands, task text, environment changes or credentials.
function Assert-ClientPath([string]$Path) {
    while ($Path) {
        if ((Get-Item -LiteralPath $Path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw 'Client path contains a link'
        }
        $Path = [IO.Path]::GetDirectoryName($Path)
    }
}
. "$PSScriptRoot/review-retry.ps1"
. "$PSScriptRoot/review-package.ps1"
. "$PSScriptRoot/review-mcode.ps1"
function Get-ClientVersion([string]$Name,[string]$Path,[string]$Baseline) {
    $v = if ($Path -and (Test-Path -LiteralPath $Path -PathType Leaf)) {
        (Get-Item -LiteralPath $Path).VersionInfo.ProductVersion
    }
    [pscustomobject]@{Client=$Name;Version=$v;Status=if (!$v) {'unavailable'} elseif ($v -ceq $Baseline) {'known'} else {'changed'}}
}
$app = if ($Action -in 'Inventory','CodexVersion' -and (Get-Command Get-AppxPackage -ErrorAction Ignore)) {
    Get-AppxPackage -Name OpenAI.Codex -ErrorAction SilentlyContinue
}
switch ($Action) {
    'Inventory' {
        $version = [string]$app.Version
        [pscustomobject]@{Client='Codex';Version=$version;Status=if (!$version) {'unavailable'} elseif ($version -eq '26.1218.14179.0') {'known'} else {'changed'}}
        $mini = Get-Process -Name 'MiniMax Code' -ErrorAction SilentlyContinue |
            Where-Object Path | Select-Object -First 1 -ExpandProperty Path
        $verified=Test-MiniDesktop
        Get-ClientVersion 'MiniMax Code' $mini $verified
        $local = [Environment]::GetFolderPath('LocalApplicationData')
        if (![IO.Path]::IsPathFullyQualified($env:LOCALAPPDATA) -or [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($env:LOCALAPPDATA)) -ne $local) { throw 'Redirected LOCALAPPDATA' }
        $exe = Join-Path $local 'Programs/DeepSeek Harness/DeepSeek Harness.exe'
        if (Test-Path -LiteralPath $exe -PathType Leaf) { Assert-ClientPath $exe }
        Get-ClientVersion 'DSH' $exe '0.4.1.0'
        $manifest = Join-Path $MCodeRoot 'node_modules/@minimax-ai/code/package.json'
        $v = if (Test-Path -LiteralPath $manifest) { (Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json).version }
        if ($v -and $v -cne '0.9.3') { $null=Get-ReviewMCode }
        [pscustomobject]@{Client='MCode CLI';Version=$v;Status=if (!$v) {'unavailable'} elseif ($v -ceq '0.9.3') {'known'} else {'verified'}}
        # Only the allowlisted package can run --dump-config. No request to a model.
        & "$PSScriptRoot/review-dsh.ps1" -CheckConfig
    }
    'CodexVersion' {
        if (!$app) { throw 'Codex AppX unavailable' }
        $cli = Join-Path $app.InstallLocation 'app/resources/codex.exe'
        $version = & $cli --version
        if ($LASTEXITCODE -or $version -cnotmatch '^codex-cli [0-9][0-9a-zA-Z.-]+$') { throw 'Codex CLI version unavailable' }
        $version
    }
    'DSH' { & "$PSScriptRoot/review-dsh.ps1" -Probe }
    'Recovery' { & "$PSScriptRoot/review-dsh.ps1" -Probe -RecoveryProbe }
    'MCode' {
        $null=Test-MiniDesktop
        . "$PSScriptRoot/review-plan.ps1"
        $runtime=Get-ReviewMCode
        $choice=Get-M4Channel $runtime $false
        if ($choice -ceq 'official-api') {
            # This action only probes the CLI, never the official HTTP channel.
            $list=Invoke-ReviewRetry 'MCode-inventory' (New-ReviewBudget 90000) {
                Invoke-MCodeTransport $runtime @('provider','list','--json') '' ([int]$remainingMs)
            }
            try { $providers=($list|ConvertFrom-Json).providers } catch { Stop-ReviewCall 'protocol' }
            $known=@($providers|Where-Object {
                $_.kind -eq 'custom' -and $_.active -and $_.hasApiKey -and
                ($_.models|Where-Object { $_.selected -and $_.modelId -ceq 'MiniMax-M4' })
            })
            if ($known.Count -ne 1) { Stop-ReviewCall 'credential' }
            $choice=$known[0].providerId+'/MiniMax-M4'
        }
        if ((Invoke-M4Plan $runtime $choice '仅回复 MIKU-M4-OK' @{} 'low' 90) -cne 'MIKU-M4-OK') { throw 'MCode probe failed' }
        'PASS MiniMax Code lightweight probe'
    }
    'M4' {
        $json = & "$PSHOME/pwsh.exe" -NoProfile -File "$PSScriptRoot/minimax-review.ps1" -Probe -Json
        if ($LASTEXITCODE) { throw "M4 probe failed ($LASTEXITCODE)" }
        $response = $json | ConvertFrom-Json
        if ($response.meta.model -cne 'MiniMax-M4' -or $response.text.Trim() -cne 'OK') { throw 'M4 probe mismatch' }
        'PASS MiniMax-M4 probe'
    }
}
