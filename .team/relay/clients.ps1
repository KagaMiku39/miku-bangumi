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
function Get-MCodeDigest([string]$Root) {
    if ((Get-Item -LiteralPath $Root -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'MCode linked directory' }
    $entries = [Collections.Generic.List[string]]::new()
    foreach ($entry in Get-ChildItem -LiteralPath $Root -Recurse -Force) {
        if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'MCode linked dependency' }
        if (!$entry.PSIsContainer) {
            $name = [IO.Path]::GetRelativePath($Root, $entry.FullName)
            $entries.Add("$name $((Get-FileHash -LiteralPath $entry.FullName).Hash)")
        }
    }
    $entries.Sort([StringComparer]::Ordinal)
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes(($entries -join [char]10))))
}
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
        $local = [Environment]::GetFolderPath('LocalApplicationData')
        if (![IO.Path]::IsPathFullyQualified($env:LOCALAPPDATA) -or [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($env:LOCALAPPDATA)) -ne $local) { throw 'Redirected LOCALAPPDATA' }
        $exe = Join-Path $local 'Programs/DeepSeek Harness/DeepSeek Harness.exe'
        if (Test-Path -LiteralPath $exe -PathType Leaf) { Assert-ClientPath $exe }
        Get-ClientVersion 'DSH' $exe '0.4.1.0'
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
        if ($env:NODE_OPTIONS -or $env:NODE_PATH) { throw 'MCode needs a clean Node environment' }
        $node = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'nodejs/node.exe'
        Assert-ClientPath $node
        Assert-ClientPath $MCodeRoot
        if ((Get-FileHash -LiteralPath $node).Hash -cne '9A4EB5F1C29C6A2E93852EAD46B999E284A6A5CA8BAB4D4E241D587D025A52DE') {
            throw 'MCode Node runtime changed'
        }
        if ((Get-MCodeDigest $MCodeRoot) -cne '22B43DCD6B705A90A5A316BF50AA0CB924F93643FE773B1C3724198C9B70FD3F') {
            throw 'MCode installation changed'
        }
        $cli = Join-Path $MCodeRoot 'node_modules/@minimax-ai/code/cli.js'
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
            else { Write-Warning "MCode temporary directory retained for inspection: $($dir.Name)" }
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
