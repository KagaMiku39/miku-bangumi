[CmdletBinding()]
param([switch]$SandboxTest,[switch]$ClearAnime,[switch]$RemoveComponents,[switch]$Silent)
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
function Get-MikuAnimeDirectory([string]$installDir){
    $pointer=Join-Path $installDir 'library.path'
    if(Test-Path -LiteralPath $pointer -PathType Leaf){
        Assert-MikuPath $pointer
        $raw=[IO.File]::ReadAllText($pointer).Trim()
        if($raw){return (Get-NormalizedDirectory $raw 'Anime directory')}
    }
    # Never infer a deletion target from a default location.
    return $null
}
function Test-MikuAnimeDirectory([string]$dir,[string]$installDir){
    $dir=Get-NormalizedDirectory $dir 'Anime directory'
    if([IO.Path]::GetFileName($dir) -ine 'Anime'){throw "Refusing to clear a directory not named Anime: $dir"}
    if([string]::Equals($dir,$installDir,[StringComparison]::OrdinalIgnoreCase)){throw 'Refusing to clear the installation directory.'}
    if($installDir.StartsWith($dir+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Refusing to clear an ancestor of the installation directory.'}
    if($dir.StartsWith($installDir+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Refusing to clear a directory inside the installation directory.'}
    if([IO.Directory]::Exists($dir)){
        for($parent=[IO.DirectoryInfo]::new($dir);$null -ne $parent;$parent=$parent.Parent){
            Assert-MikuPath $parent.FullName
        }
        $stack=[Collections.Generic.Stack[string]]::new()
        $stack.Push($dir)
        while($stack.Count -gt 0){
            $current=$stack.Pop()
            foreach($entry in [IO.Directory]::GetFileSystemEntries($current)){
                $item=Get-Item -LiteralPath $entry -Force
                if($item.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Unsafe link inside anime directory: $entry"}
                if($item.PSIsContainer){$stack.Push($item.FullName)}
            }
        }
    }
    return $dir
}
function Test-MikuOwnedStartupShortcut([string]$path,[string]$installDir){
    # The desktop app can create or refresh this shortcut from Settings, so its
    # bytes may differ from the installer receipt. Only a plain shortcut that
    # still targets this installation with --tray belongs to the product; any
    # foreign, unreadable or reparse-point entry is left untouched.
    try{
        if([string]::IsNullOrWhiteSpace($path) -or [string]::IsNullOrWhiteSpace($installDir)){return $false}
        if(-not (Test-Path -LiteralPath $path -PathType Leaf)){return $false}
        $item=Get-Item -LiteralPath $path -Force
        if($item.Attributes -band [IO.FileAttributes]::ReparsePoint){return $false}
        $targetText='';$argumentText=''
        $shell=$null;$shortcut=$null
        try{
            $shell=New-Object -ComObject WScript.Shell
            $shortcut=$shell.CreateShortcut($path)
            $targetText=[string]$shortcut.TargetPath
            $argumentText=[string]$shortcut.Arguments
        }finally{
            if($null -ne $shortcut){[void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($shortcut)}
            if($null -ne $shell){[void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell)}
        }
        if($argumentText.Trim() -cne '--tray'){return $false}
        $targetText=$targetText.Trim().Trim('"')
        if([string]::IsNullOrWhiteSpace($targetText) -or -not [IO.Path]::IsPathRooted($targetText)){return $false}
        $actual=[IO.Path]::GetFullPath($targetText)
        $expected=[IO.Path]::GetFullPath((Join-Path $installDir 'MikuBangumi.exe'))
        return [string]::Equals($actual,$expected,[StringComparison]::OrdinalIgnoreCase)
    }catch{return $false}
}
function Clear-MikuAnimeDirectory([string]$dir){
    if(-not [IO.Directory]::Exists($dir)){return}
    foreach($entry in [IO.Directory]::GetFileSystemEntries($dir)){
        $item=Get-Item -LiteralPath $entry -Force
        if($item.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Unsafe link inside anime directory: $entry"}
        if($item.PSIsContainer){
            Clear-MikuAnimeDirectory $item.FullName
            [IO.Directory]::Delete($item.FullName,$false)
        }else{[IO.File]::Delete($item.FullName)}
    }
}
function Get-MikuComponents(){
    $defs=@(
        @{Name='PotPlayer';Ids=@('PotPlayer-64','PotPlayer','PotPlayer64')},
        @{Name='VLC';Ids=@('VLC media player','VLC')},
        @{Name='迅雷';Ids=@('thunder_is1','Thunder')},
        @{Name='比特彗星';Ids=@('BitComet')}
    )
    $found=@()
    foreach($def in $defs){
        $seen=$false
        foreach($id in $def.Ids){
            if($seen){break}
            foreach($hive in @([Microsoft.Win32.RegistryHive]::CurrentUser,[Microsoft.Win32.RegistryHive]::LocalMachine)){
                if($seen){break}
                foreach($view in @([Microsoft.Win32.RegistryView]::Registry64,[Microsoft.Win32.RegistryView]::Registry32)){
                    if($seen){break}
                    $base=[Microsoft.Win32.RegistryKey]::OpenBaseKey($hive,$view)
                    try{
                        $key=$base.OpenSubKey("Software\Microsoft\Windows\CurrentVersion\Uninstall\$id",$false)
                        if($null -ne $key){
                            try{
                                $command=[string]$key.GetValue('QuietUninstallString')
                                if([string]::IsNullOrWhiteSpace($command)){$command=[string]$key.GetValue('UninstallString')}
                                if(-not [string]::IsNullOrWhiteSpace($command)){
                                    $found+=[pscustomobject]@{Name=$def.Name;Command=$command.Trim()}
                                    $seen=$true
                                }
                            }finally{$key.Dispose()}
                        }
                    }finally{$base.Dispose()}
                }
            }
        }
    }
    return $found
}
try{
    Assert-MikuPath $homeDir
    $receipt=Join-Path $homeDir '.miku-owned-v1'
    Assert-MikuPath $receipt
    if(!$Silent -and !$SandboxTest -and [Windows.Forms.MessageBox]::Show('卸载米库追番？将彻底清理程序目录内的缓存、订阅、下载记录和设置；番剧视频默认保留，接下来可选择是否同时清空番剧目录。','米库追番','YesNo','Question') -ne 'Yes'){exit 0}
    $animeDir=$null
    if($ClearAnime -or !$SandboxTest){
        try{
            $candidate=Get-MikuAnimeDirectory $homeDir
            if($ClearAnime -and (!$candidate -or ![IO.Directory]::Exists($candidate))){throw '未找到已配置的番剧目录。'}
            if(!$Silent -and -not $ClearAnime -and [IO.Directory]::Exists($candidate)){
                $answer=[Windows.Forms.MessageBox]::Show("是否同时清空番剧目录？`n`n$candidate`n`n将删除该目录内全部番剧、未完成文件和子目录，无法恢复。默认不清理。",'米库追番 · 卸载选项','YesNo','Warning',[Windows.Forms.MessageBoxDefaultButton]::Button2)
                $ClearAnime=$answer -eq 'Yes'
            }
            if($ClearAnime){$animeDir=Test-MikuAnimeDirectory $candidate $homeDir}
        }catch{
            if($ClearAnime){throw}
            if(!$Silent -and !$SandboxTest){[void][Windows.Forms.MessageBox]::Show("无法清空番剧目录：$($_.Exception.Message)`n`n番剧文件未删除，将继续卸载程序本身。",'米库追番 · 卸载选项','OK','Warning')}
        }
    }
    $components=@()
    if($RemoveComponents -or !$SandboxTest){
        try{$components=@(Get-MikuComponents)}catch{$components=@()}
        if(!$Silent -and !$SandboxTest -and !$PSBoundParameters.ContainsKey('RemoveComponents') -and $components.Count -gt 0){
            $names=($components|ForEach-Object{$_.Name}) -join '、'
            $answer=[Windows.Forms.MessageBox]::Show("是否同时调用官方卸载程序，卸载检测到的组件？`n`n$names`n`n组件可能被其他软件共用，默认保留。",'米库追番 · 卸载选项','YesNo','Question',[Windows.Forms.MessageBoxDefaultButton]::Button2)
            $RemoveComponents=$answer -eq 'Yes'
        }
    }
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
    # Login autostart toggled in the desktop app is created by the app, not by
    # this installer, so the receipt hash may not match (or the receipt may not
    # list it). Remove it only when it still targets this installation.
    $startupLink=Join-Path ([Environment]::GetFolderPath('Startup')) '米库追番.lnk'
    if(($startupLink -notin $files) -and (Test-MikuOwnedStartupShortcut $startupLink $homeDir)){
        $files+=(Get-Item -LiteralPath $startupLink -Force).FullName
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
    # Clean app data only. Do not erase unrelated contents, changed bundle files or another qB installation.
    $data=@('state.json','library.json','library.path','modes.json','engine.port','qb.key','personal.bin',
        'personal.new','pack-holds.json',
        'direct-plan.json','direct-subs.json','direct-aliases.json','direct-speeds.json','direct-shadow.v1.json',
        'bangumi-info.json','float.position','moegirl-aliases.json','yuc-days.json','yuc-names.json',
        'bitcomet.path','thunder.path','同步记录.txt','上次同步记录.txt')
    foreach($name in $data){
        foreach($suffix in '','.bak','.tmp','.corrupt'){
            $item=Join-Path $homeDir ($name+$suffix)
            if(Test-Path -LiteralPath $item -PathType Leaf){Assert-MikuPath $item;Remove-Item -LiteralPath $item -Force}
        }
    }
    $cache=@('calendar','covers','seeds','direct-switch.v1')
    if((Join-Path $homeDir 'qb/qbittorrent.exe') -in $files){$cache+='qb\profile'}
    foreach($name in $cache){
        $item=Join-Path $homeDir $name
        if([IO.Directory]::Exists($item)){Assert-MikuPath $item;Clear-MikuAnimeDirectory $item;[IO.Directory]::Delete($item,$false)}
    }
    foreach($item in @((Join-Path $homeDir 'qb\translations'),(Join-Path $homeDir 'qb'),$homeDir)){
        if([IO.Directory]::Exists($item) -and ![IO.Directory]::GetFileSystemEntries($item).Length){[IO.Directory]::Delete($item,$false)}
    }
    if($ClearAnime -and $animeDir){
        try{Clear-MikuAnimeDirectory $animeDir}
        catch{throw "米库追番已卸载，但清空番剧目录未完成：$($_.Exception.Message)"}
    }
    if($RemoveComponents -and $components.Count -gt 0){
        $failedComponents=@()
        foreach($component in $components){
            try{
                $rawCommand=$component.Command.Trim()
                if(Test-Path -LiteralPath $rawCommand.Trim('"') -PathType Leaf){$uninstaller=$rawCommand.Trim('"')}
                else{$uninstaller=($rawCommand -replace '^"([^"]+)".*$','$1' -replace '^([^\s]+)\s.*$','$1').Trim('"')}
                if(!(Test-Path -LiteralPath $uninstaller -PathType Leaf)){$failedComponents+=$component.Name;continue}
                $p=Start-Process -FilePath $uninstaller -ArgumentList '/S' -PassThru -WindowStyle Hidden
                if(!$p.WaitForExit(75000) -or $p.ExitCode -ne 0){$failedComponents+=$component.Name;continue}
                # A vendor uninstaller can spawn a worker. Check registration, never delete its folder.
                $limit=[DateTime]::UtcNow.AddSeconds(75)
                while($component.Name -in @((Get-MikuComponents).Name)){
                    if([DateTime]::UtcNow -ge $limit){$failedComponents+=$component.Name;break}
                    Start-Sleep -Milliseconds 400
                }
            }catch{$failedComponents+=$component.Name}
        }
        if($failedComponents.Count -gt 0){throw ('米库追番已卸载，但以下组件未完成自动卸载，请在 Windows 应用设置中手动处理：'+($failedComponents -join '、'))}
    }
}catch{
    if($Silent){[Console]::Error.WriteLine($_.Exception.Message)}
    elseif(!$SandboxTest){[void][Windows.Forms.MessageBox]::Show($_.Exception.Message,'卸载未完成')}
    else{Write-Output $_.Exception.Message}
    exit 1
}
