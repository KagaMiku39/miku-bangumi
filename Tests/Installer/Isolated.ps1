# Run with pwsh. No installation, registry writes, real shortcuts or external installers.
$ErrorActionPreference='Stop'
$source=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..\Installer')).Path
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$base=Join-Path $PSScriptRoot 'obj'
$id='transaction-'+[guid]::NewGuid().ToString('N')
$root=(New-Item -ItemType Directory -Path (Join-Path $base $id)).FullName
try{
    $fixture=Join-Path $root 'Fixture.cs'
    '[assembly:System.Reflection.AssemblyProduct("qBittorrent Fixture")] class Fixture {}' | Set-Content -LiteralPath $fixture
    & $compiler /nologo /target:library "/out:$root\Fixture.dll" $fixture
    if($LASTEXITCODE){throw 'Fixture compilation failed'}
    $src=@('Setup.cs','Maintenance.cs','Wizard.cs','Dependencies.cs') | ForEach-Object {Join-Path $source $_}
    $common=@('/nologo','/platform:x64','/optimize+','/codepage:65001','/r:System.Windows.Forms.dll',
        '/r:System.Drawing.dll','/r:System.IO.Compression.dll','/r:Microsoft.CSharp.dll','/r:System.Net.Http.dll')
    & $compiler @common /target:winexe /define:SANDBOX "/out:$root\Sandbox.exe" @src
    if($LASTEXITCODE){throw 'Sandbox compilation failed'}
    & $compiler @common /target:exe /main:InstallerTestRunner "/out:$root\Tests.exe" @src "$PSScriptRoot\TransactionTests.cs"
    if($LASTEXITCODE){throw 'Installer test compilation failed'}
    & "$root\Tests.exe"
    if($LASTEXITCODE){throw 'Installer transaction tests failed'}

    # Parse the uninstaller without executing its entry point or deleting any media.
    $errors=$null
    $tree=[Management.Automation.Language.Parser]::ParseFile("$source\Uninstall.ps1",[ref]$null,[ref]$errors)
    if($errors){throw $errors[0]}
    foreach($name in 'Get-NormalizedDirectory','Assert-MikuPath','Get-MikuAnimeDirectory','Test-MikuAnimeDirectory'){
        $node=$tree.Find({param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $name},$false)
        if(!$node){throw "Missing uninstall function $name"}
        . ([scriptblock]::Create($node.Extent.Text))
    }
    $homeDir=(New-Item -ItemType Directory -Path "$root\Uninstall").FullName
    Set-Content -LiteralPath "$homeDir\state.json" -Value '{}'
    if(Get-MikuAnimeDirectory $homeDir){throw 'Unconfigured media location must not be guessed'}
    Set-Content -LiteralPath "$homeDir\library.path" -Value "$root\Anime"
    $known=Get-MikuAnimeDirectory $homeDir
    if((Test-MikuAnimeDirectory $known $homeDir) -ne "$root\Anime"){throw 'Configured library not recognized'}
    foreach($invalid in "$homeDir\Anime",$root,$homeDir){
        $rejected=$false
        try{$null=Test-MikuAnimeDirectory $invalid $homeDir}catch{$rejected=$true}
        if(!$rejected){throw "Unsafe deletion target accepted $invalid"}
    }
    Write-Output 'PASS uninstall media checks'
}finally{
    if((Split-Path -Parent $root) -ne $base -or (Split-Path -Leaf $root) -ne $id){throw 'Unexpected fixture location'}
    Remove-Item -LiteralPath $root -Recurse -Force
}
