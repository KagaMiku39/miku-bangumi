$ErrorActionPreference='Stop'
if($env:USERNAME -ne 'WDAGUtilityAccount' -or !(Test-Path C:\Results\ready.txt)){throw 'Windows Sandbox only'}
$log='C:\Results\check.txt'
function Confirm-MikuTest([bool]$ok,[string]$name){
    if(!$ok){throw $name}
    Add-Content -LiteralPath $log -Value "PASS $name"
}
function Invoke-MikuSetup([int]$expected){
    $start=New-Object Diagnostics.ProcessStartInfo($bin,'--sandbox')
    $start.UseShellExecute=$false
    $start.RedirectStandardError=$true
    $start.WindowStyle='Hidden'
    $process=[Diagnostics.Process]::Start($start)
    $stderr=$process.StandardError.ReadToEndAsync()
    if(!$process.WaitForExit(180000)){throw 'setup timeout'}
    $stderr.Result|Set-Content "$local\setup-error.log"
    if($process.ExitCode -ne $expected){Get-Content "$local\setup-error.log"|Add-Content $log;throw "setup $($process.ExitCode) expected $expected"}
}
try{
    $local=Join-Path $env:TEMP ('test-'+[Guid]::NewGuid().ToString('N'))
    $null=New-Item -ItemType Directory -Path $local
    $bin=Join-Path $local 'TestSetup.exe'
    $target="$env:LOCALAPPDATA\MikuBangumi"
    $assets=@('miku.jpg','miku-float.jpg','miku-ball.jpg','miku-mini.jpg','miku-tray.ico')
    $newAssets=@('miku-ball.jpg','miku-mini.jpg','miku-tray.ico')
    $reg='HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\MikuBangumi'
    $pot="$env:ProgramFiles\DAUM\PotPlayer\PotPlayerMini64.exe"
    $alt="$env:ProgramFiles\PotPlayer\PotPlayerMini64.exe"
    $app="$target\MikuBangumi.exe"
    $qb="$target\qb\qbittorrent.exe"
    $ps="$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe"
    $link=Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) '米库追番.lnk'
    $auto=Join-Path ([Environment]::GetFolderPath('Startup')) '米库追番.lnk'
    "START $(Get-Date) clean=$(!(Test-Path $target)) player=$((Test-Path $pot) -or (Test-Path $alt))"|Set-Content $log
    if((Test-Path "$target\使用说明.txt") -and [IO.File]::ReadAllText("$target\使用说明.txt") -eq 'custom'){
        Move-Item -LiteralPath "$target\使用说明.txt" -Destination "$local\prior-fixture.txt"
    }
    Copy-Item C:\Kit\Installer -Destination "$local\Installer" -Recurse
    & "$local\Installer\Build-Installer.ps1" -SandboxTest -PublishDir C:\Kit\clean -OutputPath $bin *>&1 |Out-File C:\Results\build.txt
    Confirm-MikuTest (Test-Path $bin) 'verification and build'
    $null=New-Item -ItemType File -Path C:\force-rollback -Force
    Invoke-MikuSetup 9
    Remove-Item -LiteralPath C:\force-rollback
    Confirm-MikuTest (!(Test-Path $app) -and !(Test-Path $reg) -and ((Get-Content "$local\setup-error.log" -Raw) -match 'Test rollback')) 'rollback after app replacement'
    $null=New-Item -ItemType File -Path C:\force-registration-rollback
    try{Invoke-MikuSetup 9}finally{Remove-Item -LiteralPath C:\force-registration-rollback}
    Confirm-MikuTest (!(Test-Path $app) -and !(Test-Path $reg) -and !(Test-Path $link) -and !(Test-Path $auto) -and
        !(Test-Path "$target\.miku-owned-v1") -and ((Get-Content "$local\setup-error.log" -Raw) -match 'Test registration rollback')) 'fresh registration rollback also removes both links and receipt'
    Invoke-MikuSetup 0
    Confirm-MikuTest (!(Test-Path $pot) -and !(Test-Path $alt) -and (Test-Path $app)) 'core only install requires no external player'
    $null=New-Item -ItemType File -Path C:\test-player -Force
    Invoke-MikuSetup 0
    Remove-Item -LiteralPath C:\test-player
    if(!(Test-Path $pot)){$pot=$alt}
    Confirm-MikuTest (Test-Path $pot) 'official PotPlayer installed in sandbox'
    $before=(Get-Item $pot).LastWriteTimeUtc
    Confirm-MikuTest ((Get-FileHash $app).Hash -eq (Get-FileHash C:\Kit\clean\MikuBangumi.exe).Hash -and (Test-Path $reg)) 'app hash and registration'
    Confirm-MikuTest ((Get-FileHash $qb).Hash -eq (Get-FileHash C:\Kit\clean\qb\qbittorrent.exe).Hash) 'isolated engine'
    Confirm-MikuTest ((Test-Path $link) -and (Test-Path $auto)) 'desktop and startup'
    $desktopShortcut=(New-Object -ComObject WScript.Shell).CreateShortcut($link)
    $startupShortcut=(New-Object -ComObject WScript.Shell).CreateShortcut($auto)
    Confirm-MikuTest ($startupShortcut.TargetPath -eq $app -and $startupShortcut.Arguments -ceq '--tray' -and
        $startupShortcut.WorkingDirectory -eq $target -and !$desktopShortcut.Arguments) 'login and desktop share one executable, only login resumes'
    $version=[Diagnostics.FileVersionInfo]::GetVersionInfo($app).ProductVersion
    Confirm-MikuTest ($version -and (Get-ItemProperty $reg).DisplayVersion -eq $version) 'installed version matches executable'
    Set-ItemProperty -LiteralPath $reg -Name DisplayVersion -Value 'previous'
    Remove-ItemProperty -LiteralPath $reg -Name NoRepair
    $null=New-Item -ItemType File -Path C:\force-registration-rollback
    try{Invoke-MikuSetup 9}finally{Remove-Item -LiteralPath C:\force-registration-rollback}
    Confirm-MikuTest ((Get-ItemProperty $reg).DisplayVersion -eq 'previous' -and
        'NoRepair' -notin (Get-Item $reg).GetValueNames() -and ((Get-Content "$local\setup-error.log" -Raw) -match 'Test registration rollback')) 'rollback restores old registry values and absence'
    Confirm-MikuTest ($desktopShortcut.TargetPath -eq $app -and ($desktopShortcut.IconLocation -replace ' *, *0$','') -eq "$target\miku-tray.ico") 'desktop uses the dedicated app icon'
    foreach($asset in $assets){Confirm-MikuTest (Test-Path -LiteralPath "$target\$asset") "installed resource $asset"}
    $qtime=(Get-Item $qb).LastWriteTimeUtc
    $fixture=@('state.json','library.json','modes.json','qb\profile\fixture','seeds\fixture','covers\fixture','calendar\fixture','personal.bin','personal.new','pack-holds.json','state.json.corrupt','qb.key','Anime\episode.mp4','unrelated.txt')
    foreach($rel in $fixture){
        $path=Join-Path $target $rel
        $null=[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
        [IO.File]::WriteAllText($path,'sample')
    }
    # Simulate an upgrade from a release without the new assets.
    $receiptPath=Join-Path $target '.miku-owned-v1'
    [string[]]$oldReceipt=@([IO.File]::ReadAllLines($receiptPath) | Where-Object {
        $parts=$_ -split ' ',2
        $parts.Count -eq 2 -and $parts[1] -notin $newAssets
    })
    [IO.File]::WriteAllLines($receiptPath,$oldReceipt,(New-Object Text.UTF8Encoding($false)))
    foreach($asset in $newAssets){Move-Item -LiteralPath "$target\$asset" -Destination "$local\$asset"}
    $oldState=(Get-FileHash "$target\state.json").Hash
    $oldLibrary=(Get-FileHash "$target\library.json").Hash
    $oldProfile=(Get-FileHash "$target\qb\profile\fixture").Hash
    Invoke-MikuSetup 0
    Confirm-MikuTest ((Get-FileHash "$target\state.json").Hash -eq $oldState -and (Get-FileHash "$target\library.json").Hash -eq $oldLibrary -and (Get-FileHash "$target\qb\profile\fixture").Hash -eq $oldProfile) 'in-place update keeps library and qB state byte-for-byte'
    $updated=[IO.File]::ReadAllLines($receiptPath)
    Confirm-MikuTest ((Get-ItemProperty $reg).DisplayVersion -eq $version -and (Get-ItemProperty $reg).NoRepair -eq 1) 'retry registers actual installed version'
    foreach($asset in $newAssets){Confirm-MikuTest (@($updated | Where-Object {$_.EndsWith(" $asset")}).Count -eq 1) "upgrade records ownership of $asset"}
    Confirm-MikuTest (((Get-Item $qb).LastWriteTimeUtc -eq $qtime) -and ((Get-Item $pot).LastWriteTimeUtc -eq $before)) 'upgrade skips installed engines and player'
    # The desktop app's Settings toggle rewrites the Startup link with different
    # bytes, so its hash no longer matches the receipt. The uninstall below must
    # still remove this app-owned login entry.
    Remove-Item -LiteralPath $auto
    $ws=New-Object -ComObject WScript.Shell
    try{
        $rewritten=$ws.CreateShortcut($auto)
        try{
            $rewritten.TargetPath=$app
            $rewritten.Arguments='--tray'
            $rewritten.WorkingDirectory=$target
            $rewritten.Description='米库追番（登录后最小化到托盘）'
            $rewritten.Save()
        }finally{[void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($rewritten)}
    }finally{[void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($ws)}
    $receiptStartup=@($updated | Where-Object {$_.EndsWith(' Startup')})[0].Split(' ')[0]
    Confirm-MikuTest ((Get-FileHash $auto).Hash -ne $receiptStartup) 'app-created login link differs from receipt hash'
    [IO.File]::WriteAllText("$target\使用说明.txt",'custom')
    $result=Start-Process $ps -ArgumentList @('-NoProfile','-ExecutionPolicy','Bypass','-File',('"{0}\Uninstall.ps1"' -f $target),'-SandboxTest') -WindowStyle Hidden -Wait -PassThru -RedirectStandardOutput C:\Results\remove.txt
    Confirm-MikuTest ($result.ExitCode -eq 0 -and !(Test-Path $app) -and !(Test-Path $qb) -and !(Test-Path $reg) -and !(Test-Path $link) -and !(Test-Path $auto)) 'uninstall removes owned files, links and registration'
    Confirm-MikuTest (@($assets | Where-Object {Test-Path -LiteralPath (Join-Path $target $_)}).Count -eq 0) 'uninstall removes shipped image and icon resources'
    foreach($rel in $fixture[0..($fixture.Length-3)]){Confirm-MikuTest (!(Test-Path -LiteralPath (Join-Path $target $rel))) "removed app data $rel"}
    foreach($rel in @('Anime\episode.mp4','unrelated.txt')){Confirm-MikuTest ([IO.File]::ReadAllText((Join-Path $target $rel)) -eq 'sample') "preserved $rel"}
    Confirm-MikuTest ((Test-Path $pot) -and [IO.File]::ReadAllText("$target\使用说明.txt") -eq 'custom') 'kept player and modified document'
    Move-Item -LiteralPath "$target\使用说明.txt" -Destination "$local\custom.txt"
    $null=[IO.Directory]::CreateDirectory((Split-Path $qb))
    Copy-Item -LiteralPath C:\Kit\clean\qb\qbittorrent.exe -Destination $qb
    $qtime=(Get-Item $qb).LastWriteTimeUtc
    [IO.File]::WriteAllText($link,'other shortcut')
    $null=New-Item -ItemType File -Path C:\test-optional -Force
    Invoke-MikuSetup 0
    Remove-Item -LiteralPath C:\test-optional
    Confirm-MikuTest ((Test-Path $app) -and (Get-Item $qb).LastWriteTimeUtc -eq $qtime) 'optional download failures leave primary installation usable'
    $result=Start-Process $ps -ArgumentList @('-NoProfile','-ExecutionPolicy','Bypass','-File',('"{0}\Uninstall.ps1"' -f $target),'-SandboxTest') -WindowStyle Hidden -Wait -PassThru
    Confirm-MikuTest ($result.ExitCode -eq 0 -and !(Test-Path $app) -and (Get-Item $qb).LastWriteTimeUtc -eq $qtime -and [IO.File]::ReadAllText($link) -eq 'other shortcut') 'unowned qB and existing same-name shortcut survived uninstall'
    Move-Item -LiteralPath $qb -Destination "$local\external-qb.exe"
    Move-Item -LiteralPath $link -Destination "$local\foreign.lnk"
    'DONE'|Add-Content $log
}catch{
    "$($_.Exception.Message) $($_.ScriptStackTrace)"|Add-Content $log
    if(Test-Path "$local\setup-error.log"){Get-Content "$local\setup-error.log"|Add-Content $log}
}
