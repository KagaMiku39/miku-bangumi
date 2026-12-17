[CmdletBinding()]
param([switch]$SandboxTest)
$ErrorActionPreference='Stop'
$regSubKey='Software\Microsoft\Windows\CurrentVersion\Uninstall\MikuBangumi'
function Get-NormalizedDirectory([string]$path,[string]$label){
    if([string]::IsNullOrWhiteSpace($path)){throw "$label is empty."}
    $candidate=$path.Trim()
    if($candidate.Length -ge 2 -and $candidate.StartsWith('"') -and $candidate.EndsWith('"')){$candidate=$candidate.Substring(1,$candidate.Length-2)}
    if($candidate -notmatch '^[A-Za-z]:[\\/]'){throw "$label must be an absolute local drive path."}
    try{$full=[IO.Path]::GetFullPath($candidate)}catch{throw "$label is not a valid path."}
    $root=[IO.Path]::GetPathRoot($full)
    $trimmed=$full.TrimEnd([IO.Path]::DirectorySeparatorChar,[IO.Path]::AltDirectorySeparatorChar)
    if($trimmed.Length -eq 0 -or $trimmed -eq $root.TrimEnd([IO.Path]::DirectorySeparatorChar,[IO.Path]::AltDirectorySeparatorChar)){throw "$label must not be a drive root."}
    return $trimmed
}
function Get-RegisteredInstallLocation(){
    $key=[Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($regSubKey,$false)
    if($null -eq $key){throw 'MikanDesk uninstall registration was not found.'}
    try{
        $value=$key.GetValue('InstallLocation',$null,[Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
        if($value -isnot [string] -or [string]::IsNullOrWhiteSpace($value)){throw 'MikanDesk InstallLocation is missing or invalid.'}
        return (Get-NormalizedDirectory $value 'Registry InstallLocation')
    }finally{$key.Dispose()}
}
$scriptDir=Get-NormalizedDirectory $PSScriptRoot 'Uninstall script directory'
$registeredDir=Get-RegisteredInstallLocation
if(-not [string]::Equals($registeredDir,$scriptDir,[StringComparison]::OrdinalIgnoreCase)){throw "Unexpected install location: script directory and registry InstallLocation do not match."}
$homeDir=$scriptDir
if($SandboxTest -and $env:USERNAME -ne 'WDAGUtilityAccount'){throw 'Sandbox only'}
Add-Type -AssemblyName System.Windows.Forms
function Assert-MikuPath([string]$path){
    if((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Unsafe link $path"}
}
try{
    Assert-MikuPath $homeDir
    $receipt=Join-Path $homeDir '.miku-owned-v1'
    Assert-MikuPath $receipt
    if(!$SandboxTest -and [Windows.Forms.MessageBox]::Show('卸载米库追番？将保留视频、下载进度、订阅、设置及独立安装的软件。','米库追番','YesNo','Question') -ne 'Yes'){exit 0}
    $allowed=@('MikuBangumi.exe','使用说明.txt','miku.jpg','miku-float.jpg','miku-ball.jpg','miku-mini.jpg','miku-tray.ico','qb/qbittorrent.exe','qb/qt.conf','qb/translations/qtbase_zh_CN.qm','qb/COPYING','qb/SOURCE.txt','Uninstall.ps1')
    foreach($sub in 'qb','qb\translations'){
        $part=Join-Path $homeDir $sub
        if(Test-Path -LiteralPath $part){Assert-MikuPath $part}
    }
    $files=@()
    foreach($line in [IO.File]::ReadAllLines($receipt)){
        if($line -notmatch '^([0-9A-F]{64}) (.+)$'){throw 'Invalid receipt'}
        $digest=$Matches[1];$name=$Matches[2]
        if($name -in $allowed){$path=Join-Path $homeDir $name}
        elseif($name -in 'Startup','Desktop'){
            $folder=if($name -eq 'Startup'){'Startup'}else{'DesktopDirectory'}
            $path=Join-Path ([Environment]::GetFolderPath($folder)) '米库追番.lnk'
        }else{throw 'Unknown file'}
        if(!(Test-Path -LiteralPath $path -PathType Leaf)){continue}
        Assert-MikuPath $path
        if((Get-FileHash -LiteralPath $path).Hash -eq $digest){$files+=$path}
    }
    foreach($p in Get-Process -Name MikuBangumi,qbittorrent -ErrorAction SilentlyContinue){
        if($p.Path -and $p.Path -in $files){throw '请先退出米库追番和内置 qBittorrent 后重试。'}
    }
    foreach($path in $files){if($path -ne $PSCommandPath){Remove-Item -LiteralPath $path}}
    try{$stillRegistered=Get-RegisteredInstallLocation}catch{$stillRegistered=$null}
    if($null -ne $stillRegistered -and [string]::Equals($stillRegistered,$homeDir,[StringComparison]::OrdinalIgnoreCase)){
        [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKey($regSubKey,$false)
    }
    Remove-Item -LiteralPath $receipt
    if($PSCommandPath -in $files){Remove-Item -LiteralPath $PSCommandPath}
    foreach($dir in (Join-Path $homeDir 'qb\translations'),(Join-Path $homeDir 'qb'),$homeDir){
        if([IO.Directory]::Exists($dir) -and ![IO.Directory]::GetFileSystemEntries($dir).Length){[IO.Directory]::Delete($dir,$false)}
    }
}catch{
    if(!$SandboxTest){[void][Windows.Forms.MessageBox]::Show($_.Exception.Message,'卸载未完成')}
    else{Write-Output $_.Exception.Message}
    exit 1
}
