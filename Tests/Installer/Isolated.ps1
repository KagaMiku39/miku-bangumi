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
    $mikuFixture=Join-Path $root 'MikuFixture.cs'
    '[assembly:System.Reflection.AssemblyProduct("MikuBangumi · 米库追番")] class MikuFixture {}' | Set-Content -LiteralPath $mikuFixture
    & $compiler /nologo /target:library "/out:$root\MikuFixture.dll" $mikuFixture
    if($LASTEXITCODE){throw 'Miku fixture compilation failed'}
    $src=@('Setup.cs','Maintenance.cs','Wizard.cs','Dependencies.cs') | ForEach-Object {Join-Path $source $_}
    $common=@('/nologo','/platform:x64','/optimize+','/codepage:65001','/r:System.Windows.Forms.dll',
        '/r:System.Drawing.dll','/r:System.IO.Compression.dll','/r:Microsoft.CSharp.dll','/r:System.Net.Http.dll')
    & $compiler @common /target:winexe /define:SANDBOX "/out:$root\Sandbox.exe" @src
    if($LASTEXITCODE){throw 'Sandbox compilation failed'}
    # REQ-041 isolated prototype: compiled into the test binary only, never into
    # Setup.exe/Sandbox.exe or the product.
    $prototype=@('AppUpdatePrototype.cs','AppUpdateTests.cs') | ForEach-Object {Join-Path $PSScriptRoot $_}
    & $compiler @common /target:exe /main:InstallerTestRunner "/out:$root\Tests.exe" @src "$PSScriptRoot\TransactionTests.cs" @prototype
    if($LASTEXITCODE){throw 'Installer test compilation failed'}
    & "$root\Tests.exe"
    if($LASTEXITCODE){throw 'Installer transaction tests failed'}

    # Parse the uninstaller without executing its entry point or deleting any media.
    $errors=$null
    $tree=[Management.Automation.Language.Parser]::ParseFile("$source\Uninstall.ps1",[ref]$null,[ref]$errors)
    if($errors){throw $errors[0]}
    foreach($name in 'Get-NormalizedDirectory','Assert-MikuPath','Get-MikuAnimeDirectory','Test-MikuAnimeDirectory','Test-MikuOwnedStartupShortcut'){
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

    # The desktop app manages the same Startup link when the user toggles
    # "开机自启并继续下载"; its bytes can then differ from the installer receipt.
    $startupDir=(New-Item -ItemType Directory -Path "$root\UninstallStartup").FullName
    $fakeInstall=(New-Item -ItemType Directory -Path "$root\UninstallApp").FullName
    $fakeExe=Join-Path $fakeInstall 'MikuBangumi.exe'
    Set-Content -LiteralPath $fakeExe -Value 'fixture'
    $shell=New-Object -ComObject WScript.Shell
    try{
        function New-TestShortcut([string]$path,[string]$target,[string]$arguments){
            $shortcut=$shell.CreateShortcut($path)
            $shortcut.TargetPath=$target
            $shortcut.Arguments=$arguments
            $shortcut.Save()
        }
        $ours=Join-Path $startupDir '米库追番.lnk'
        New-TestShortcut $ours $fakeExe '--tray'
        if(-not (Test-MikuOwnedStartupShortcut $ours $fakeInstall)){throw 'Owned startup shortcut not recognized'}
        $foreign=Join-Path $startupDir 'foreign.lnk'
        New-TestShortcut $foreign (Join-Path $fakeInstall 'Other.exe') '--tray'
        if(Test-MikuOwnedStartupShortcut $foreign $fakeInstall){throw 'Foreign startup shortcut accepted'}
        $wrongArgs=Join-Path $startupDir 'wrong-args.lnk'
        New-TestShortcut $wrongArgs $fakeExe '--something-else'
        if(Test-MikuOwnedStartupShortcut $wrongArgs $fakeInstall){throw 'Startup shortcut with other arguments accepted'}
        $padded=Join-Path $startupDir 'padded.lnk'
        New-TestShortcut $padded $fakeExe '  --tray  '
        if(-not (Test-MikuOwnedStartupShortcut $padded $fakeInstall)){throw 'Padded startup arguments not recognized'}
        $plain=Join-Path $startupDir 'plain.lnk'
        Set-Content -LiteralPath $plain -Value 'not a shortcut'
        if(Test-MikuOwnedStartupShortcut $plain $fakeInstall){throw 'Plain file accepted as startup shortcut'}
        if(Test-MikuOwnedStartupShortcut (Join-Path $startupDir 'missing.lnk') $fakeInstall){throw 'Missing startup shortcut accepted'}
        $dirLink=Join-Path $startupDir 'folder.lnk'
        $null=New-Item -ItemType Directory -Path $dirLink
        if(Test-MikuOwnedStartupShortcut $dirLink $fakeInstall){throw 'Directory accepted as startup shortcut'}
    }finally{
        if($null -ne $shell){[void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell)}
    }
    Write-Output 'PASS uninstall startup shortcut checks'

    # The guide is shipped inside the installer and states the product version.
    $csproj=[IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\..\MikanDesk\MikanDesk.csproj'))
    $version=[regex]::Match($csproj,'<Version>([^<]+)</Version>').Groups[1].Value
    $guide=[IO.File]::ReadAllLines((Join-Path $PSScriptRoot '..\..\MikanDesk\使用说明.txt'))[0]
    if(!$version -or $guide -notmatch [regex]::Escape($version)){throw "User guide version '$guide' does not match application version '$version'"}
    Write-Output "PASS user guide version matches application version $version"
}finally{
    if((Split-Path -Parent $root) -ne $base -or (Split-Path -Leaf $root) -ne $id){throw 'Unexpected fixture location'}
    Remove-Item -LiteralPath $root -Recurse -Force
}
