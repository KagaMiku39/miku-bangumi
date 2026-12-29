#requires -Version 7.3
[CmdletBinding()]
param([ValidateSet('Inventory','DSH','Recovery','M4','CodexVersion','MCode')][string]$Action='Inventory',
      [string]$MCodeRoot=(Join-Path $env:LOCALAPPDATA "MikuBangumi-Tools/mcode-0.9.3"))
$ErrorActionPreference='Stop'
# No caller-supplied commands, task text, environment changes or credentials.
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
        Get-ClientVersion 'MiniMax Code' $mini '3.1.30.266'
        Get-ClientVersion 'DSH' "$env:LOCALAPPDATA/Programs/DeepSeek Harness/DeepSeek Harness.exe" '0.4.1.0'
        $manifest = Join-Path $MCodeRoot 'node_modules/@minimax-ai/code/package.json'
        $v = if (Test-Path -LiteralPath $manifest) { (Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json).version }
        [pscustomobject]@{Client='MCode CLI';Version=$v;Status=if (!$v) {'unavailable'} elseif ($v -ceq '0.9.3') {'known'} else {'changed'}}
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
        # Trusted local CLI only. Never forward prompts, project files or account data.
        if (!$MCodeRoot -or ![IO.Path]::IsPathFullyQualified($MCodeRoot)) { throw 'Specify trusted MCode installation root' }
        $cli = Join-Path $MCodeRoot 'node_modules/@minimax-ai/code/cli.js'
        if ((Get-FileHash -LiteralPath $cli).Hash -cne '8CFE5FE1A5E5CF1A1C528B9BFF82A38EEC62BEB40C0CA7096A033773BF34150F') {
            throw 'MCode launcher changed'
        }
        if ((Get-Content -LiteralPath (Join-Path $MCodeRoot 'node_modules/@minimax-ai/code/package.json') -Raw | ConvertFrom-Json).version -cne '0.9.3') {
            throw 'MCode version changed'
        }
        $node = (Get-Command node.exe -CommandType Application | Select-Object -First 1).Source
        $telemetry = $env:MCODE_DISABLE_TELEMETRY
        $dir = [IO.Directory]::CreateTempSubdirectory('Miku-MCode-')
        try {
            $env:MCODE_DISABLE_TELEMETRY = '1'
            Push-Location -LiteralPath $dir.FullName
            try {
                $info = & $node $cli provider list --json | ConvertFrom-Json
                if ($LASTEXITCODE) { throw 'MCode provider list unavailable' }
                $known = @($info.providers | Where-Object {
                    $_.kind -eq 'custom' -and $_.active -and $_.hasApiKey -and
                    ($_.models | Where-Object { $_.selected -and $_.modelId -ceq 'MiniMax-M4' })
                })
                if ($known.Count -ne 1) { throw 'Expected one active MiniMax-M4 custom provider' }
                $model = $known[0].providerId + '/MiniMax-M4'
                $result = & $node $cli exec --cwd $dir.FullName --model $model --advisor off --no-ptc --mode lightweight --permission smart --timeout 90s --max-steps 1 --output-format text '仅回复 MIKU-M4-OK'
                if ($LASTEXITCODE -or ($result -join "\n").Trim() -cne 'MIKU-M4-OK') { throw 'MCode probe failed' }
                'PASS MiniMax Code lightweight probe'
            } finally { Pop-Location }
        } finally {
            $env:MCODE_DISABLE_TELEMETRY = $telemetry
            if (!$dir.LinkTarget -and !$dir.GetFileSystemInfos().Count) { $dir.Delete() }
        }
    }
    'M4' {
        $json = & "$PSHOME/pwsh.exe" -NoProfile -File "$PSScriptRoot/minimax-review.ps1" -Probe -Json
        if ($LASTEXITCODE) { throw "M4 probe failed ($LASTEXITCODE)" }
        $response = $json | ConvertFrom-Json
        if ($response.meta.model -cne 'MiniMax-M4' -or $response.text.Trim() -cne 'OK') { throw 'M4 probe mismatch' }
        'PASS MiniMax-M4 probe'
    }
}
