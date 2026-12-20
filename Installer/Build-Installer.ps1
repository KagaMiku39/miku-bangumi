[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$PublishDir,
    [Parameter(Mandatory = $true)][string]$OutputPath,
    [switch]$SandboxTest
)
if($SandboxTest -and $env:USERNAME -ne 'WDAGUtilityAccount'){throw 'Test build only in Windows Sandbox.'}
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT -or ![Environment]::Is64BitOperatingSystem) {
    throw 'Build on 64-bit Windows.'
}
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $csc -PathType Leaf)) { throw 'Windows .NET Framework compiler unavailable.' }
$source = (Get-Item -LiteralPath $PublishDir).FullName
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
if ([IO.Path]::GetExtension($output) -ne '.exe' -or (Test-Path -LiteralPath $output)) {
    throw 'Choose a new .exe path. Existing files will not be replaced.'
}
# Positive list only: do not recurse through a publish tree containing runtime data.
$helpName = (-join [char[]](0x4f7f, 0x7528, 0x8bf4, 0x660e)) + '.txt'
$files = @('MikuBangumi.exe', $helpName, 'miku.jpg', 'miku-float.jpg', 'miku-ball.jpg', 'miku-mini.jpg', 'miku-tray.ico', 'qb/qbittorrent.exe', 'qb/qt.conf',
           'qb/translations/qtbase_zh_CN.qm', 'qb/COPYING', 'qb/SOURCE.txt','Uninstall.ps1')
function Confirm-BundleFile([string]$Relative) {
    if($Relative -eq 'Uninstall.ps1'){return (Join-Path $PSScriptRoot $Relative)}
    $p = $source
    foreach ($part in @('') + ($Relative -split '/')) {
        if ($part) { $p = [IO.Path]::Combine($p, $part) }
        if (![IO.File]::Exists($p) -and ![IO.Directory]::Exists($p)) { throw "Missing package member: $Relative" }
        if ([IO.File]::GetAttributes($p) -band [IO.FileAttributes]::ReparsePoint) { throw "Refusing a reparse point: $Relative" }
    }
    $entry = Get-Item -LiteralPath $p -Force
    if ($entry.PSIsContainer -or $entry.Length -le 0 -or $entry.Length -gt 512MB) {
        throw "Invalid package member: $Relative"
    }
    if ($Relative -match '\.(txt|conf)$|/COPYING$') {
        if ($entry.Length -gt 4MB) { throw "Unexpected document size: $Relative" }
        $value = [IO.File]::ReadAllText($p)
        if ($value -match '(?i)(?:token|password|api[_-]?key)\s*=\s*[a-z0-9._~+/=%-]{8,}|[a-z]:[\\/]users[\\/][^\\/]+[\\/]') {
            throw "Possible private data in published text: $Relative"
        }
    }
    return $entry.FullName
}
$inputs = @{}
foreach ($relative in $files) { $inputs[$relative] = Confirm-BundleFile $relative }
$playerSetup = Join-Path $source 'PotPlayerSetup64.exe'
if (!(Test-Path -LiteralPath $playerSetup -PathType Leaf) -or ([IO.File]::GetAttributes($playerSetup) -band [IO.FileAttributes]::ReparsePoint)) {
    throw 'Missing bundled PotPlayerSetup64.exe in the publish directory.'
}
if ((Get-FileHash -LiteralPath $playerSetup).Hash -ne '71374CE7F60136B8E8DD1618F736D37CCBEFCC5875FEB33650F9F8DE0BBA87E8') {
    throw 'Unexpected bundled PotPlayer installer.'
}
$vlcSetup=Confirm-BundleFile 'vlc-win64.exe'
$thunderSetup=Confirm-BundleFile 'ThunderSetup.exe'
$cometSetup=Confirm-BundleFile 'BitCometSetup.exe'
$pins=@{
    'qb/qbittorrent.exe'='0921F22667D3BE82164C4609CF17D9F098FCD86E510E23AB6C25D37272F767E8'
    'qb/qt.conf'='FDB8FA58A6FFC14771CA2B1EF6438061A6CBA638594D76D9021B91E755D030D3'
    'qb/translations/qtbase_zh_CN.qm'='0481A9B92A6F0578400E960A7D5EE70217A6A450EAF7F98B7D32B8DBD0D58616'
    'qb/COPYING'='2E5D9FED84927859001CFF00B6343C0F96C504B6082D012804803232C31C679C'
    'qb/SOURCE.txt'='3ABD108FEFBFEB39298F43F98B7CDB0BFD2A8860CC41328718330750F7677448'
}
foreach($key in $pins.Keys){if((Get-FileHash -LiteralPath $inputs[$key]).Hash -ne $pins[$key]){throw "Unexpected component: $key"}}
Add-Type -AssemblyName System.IO.Compression
$parent = [IO.Path]::GetDirectoryName($output)
$null = [IO.Directory]::CreateDirectory($parent)
$stage = [IO.Path]::Combine($parent, '.miku-build-' + [Guid]::NewGuid().ToString('N'))
$null = [IO.Directory]::CreateDirectory($stage)
try {
    $archivePath = Join-Path $stage 'payload.zip'
    $digests = [Collections.Generic.List[string]]::new()
    $stream = [IO.File]::Open($archivePath, 'CreateNew', 'Write', 'None')
    try {
        $archive = [IO.Compression.ZipArchive]::new($stream, 'Create', $true, [Text.Encoding]::UTF8)
        try {
            foreach ($relative in $files) {
                $file = [IO.File]::Open($inputs[$relative], 'Open', 'Read', 'Read')
                try {
                    $sha = [Security.Cryptography.SHA256]::Create()
                    try { $digest = [BitConverter]::ToString($sha.ComputeHash($file)).Replace('-', '') }
                    finally { $sha.Dispose() }
                    $digests.Add("$digest $relative")
                    $file.Position = 0
                    $item = $archive.CreateEntry($relative, [IO.Compression.CompressionLevel]::Optimal)
                    $item.LastWriteTime = [DateTimeOffset]::new(2000,1,1,0,0,0,[TimeSpan]::Zero)
                    $member = $item.Open()
                    try { $file.CopyTo($member) } finally { $member.Dispose() }
                } finally { $file.Dispose() }
            }
        } finally { $archive.Dispose() }
    } finally { $stream.Dispose() }
    [IO.File]::WriteAllLines((Join-Path $stage 'payload.sha256'), $digests, [Text.UTF8Encoding]::new($false))
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Setup.cs') -Destination $stage
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Setup.manifest') -Destination $stage
    $extras=@((Join-Path $PSScriptRoot 'Maintenance.cs'),(Join-Path $PSScriptRoot 'Wizard.cs'),(Join-Path $PSScriptRoot 'Dependencies.cs'))
    if($SandboxTest){$extras+='/define:SANDBOX'}
    Push-Location -LiteralPath $stage
    try {
        & $csc /nologo /target:winexe ("/win32icon:" + (Join-Path $PSScriptRoot 'Wizard.ico')) /platform:x64 /optimize+ /codepage:65001 /out:Setup.exe /win32manifest:Setup.manifest /resource:payload.zip,Payload /resource:payload.sha256,Digests "/resource:$playerSetup,PlayerSetup" "/resource:$vlcSetup,VlcSetup" "/resource:$thunderSetup,ThunderSetup" "/resource:$cometSetup,CometSetup" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:Microsoft.CSharp.dll /r:System.Net.Http.dll Setup.cs @extras
        if ($LASTEXITCODE -ne 0) { throw "Installer compilation failed ($LASTEXITCODE)." }
    } finally { Pop-Location }
    $exe = Join-Path $stage 'Setup.exe'
    $probe = Start-Process -FilePath $exe -ArgumentList '--verify' -WindowStyle Hidden -PassThru -Wait -WorkingDirectory $stage
    if ($probe.ExitCode -ne 0) { throw "Temporary extraction check failed ($($probe.ExitCode))." }
    [IO.File]::Move($exe, $output)
    Get-Item -LiteralPath $output | Select-Object FullName,Length
    Get-FileHash -LiteralPath $output -Algorithm SHA256
} finally {
    $resolved = (Get-Item -LiteralPath $stage -Force)
    if ($resolved.FullName -eq $stage -and $resolved.Parent.FullName -eq $parent -and
        $resolved.Name -match '^\.miku-build-[0-9a-f]{32}$' -and
        !($resolved.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        foreach ($name in 'Setup.cs','Setup.manifest','payload.zip','payload.sha256','Setup.exe') {
            $filePath = Join-Path $stage $name
            if (Test-Path -LiteralPath $filePath -PathType Leaf) { Remove-Item -LiteralPath $filePath -Force }
        }
        [IO.Directory]::Delete($stage, $false)
    }
}
