# Build input only. Never run the vendor setup or import a live profile.
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$PublishDir,
    [string]$VerifiedArchive,
    [string]$SevenZip=(Get-Command 7z.exe -ErrorAction Stop).Source
)
$ErrorActionPreference='Stop'
$root=(Get-Item -LiteralPath $PublishDir).FullName
if($root -eq (Join-Path $env:LOCALAPPDATA 'MikanDesk') -or !(Test-Path -LiteralPath (Join-Path $root 'MikuBangumi.exe'))){throw 'Use a clean publish directory.'}
$dest=Join-Path $root 'qb'
if(Test-Path -LiteralPath $dest){throw 'Publish directory already has a qb folder.'}
$stage=New-Item -ItemType Directory -Path (Join-Path $root ('.miku-engine-'+[Guid]::NewGuid().ToString('N')))
$setup=Join-Path $stage.FullName 'official.exe'
if($VerifiedArchive){
    Copy-Item -LiteralPath $VerifiedArchive -Destination $setup
}else{
    $url='https://downloads.sourceforge.net/project/qbittorrent/qbittorrent-win32/qbittorrent-5.3.1/qbittorrent_5.3.1_x64_setup.exe'
    Invoke-WebRequest -Uri $url -OutFile $setup -UseBasicParsing
}
if((Get-FileHash $setup).Hash -ne '836D0F415FDF195CB861A3BC88AC603D2BF4480F78A334D512AD0E458E7C8DB5'){throw 'qBittorrent installer digest mismatch.'}
$folder=Join-Path $stage.FullName 'qb'
$translations=Join-Path $folder 'translations'
$null=New-Item -ItemType Directory -Path $folder,$translations
& $SevenZip e $setup "-o$folder" -r qbittorrent.exe qt.conf
if($LASTEXITCODE){throw 'Cannot extract engine.'}
& $SevenZip e $setup "-o$translations" -r qtbase_zh_CN.qm
if($LASTEXITCODE){throw 'Cannot extract translation.'}
if((Get-FileHash (Join-Path $folder 'qbittorrent.exe')).Hash -ne '0921F22667D3BE82164C4609CF17D9F098FCD86E510E23AB6C25D37272F767E8'){throw 'qBittorrent engine digest mismatch.'}
foreach($notice in 'COPYING','SOURCE.txt'){Copy-Item -LiteralPath (Join-Path $PSScriptRoot "Notices\$notice") -Destination $folder}
[IO.Directory]::Move($folder,$dest)
Remove-Item -LiteralPath $setup
[IO.Directory]::Delete($stage.FullName,$false)
