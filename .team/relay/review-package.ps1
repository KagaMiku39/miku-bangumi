# New DSH builds must carry a publisher-authenticated Electron ASAR index.
function Assert-ReviewPath([string]$Path) {
    while ($Path) {
        if ([IO.File]::GetAttributes($Path) -band [IO.FileAttributes]::ReparsePoint) { throw 'version: linked runtime' }
        $Path=[IO.Path]::GetDirectoryName($Path)
    }
}
function Assert-ReviewPublisher([string]$Path,[string]$Company,[string]$Serial) {
    Assert-ReviewPath $Path
    $signature=Get-AuthenticodeSignature -LiteralPath $Path
    if ($signature.Status -ne 'Valid' -or $signature.SignatureType -ne 'Authenticode' -or
        $signature.SignerCertificate.GetNameInfo('SimpleName',$false) -cne $Company -or
        $signature.SignerCertificate.Subject -notmatch ('(?:^|, )SERIALNUMBER='+[regex]::Escape($Serial)+'(?:,|$)')) {
        throw 'version: publisher not verified'
    }
}
function Test-ReviewAsar([string]$Exe,[string]$Archive,[hashtable]$Pin) {
    Assert-ReviewPath $Archive
    $pe=[Reflection.PortableExecutable.PEReader]::new([IO.File]::OpenRead($Exe))
    try {
        $section=$pe.GetSectionData('.rsrc')
        $resources=[Text.Encoding]::ASCII.GetString([byte[]]$section.GetContent())
        $match=[regex]::Matches($resources,'\{"file":"resources\\\\app\.asar","alg":"SHA256","value":"([a-f0-9]{64})"\}')
        if ($match.Count -ne 1) { throw 'version: missing or ambiguous signed asar digest' }
        $expectedHeader=$match[0].Groups[1].Value
    } finally { $pe.Dispose() }
    $reader=[IO.BinaryReader]::new([IO.File]::OpenRead($Archive))
    try {
        if ($reader.ReadInt32() -ne 4) { throw 'version: invalid asar' }
        $length=$reader.ReadInt32()
        $payload=$reader.ReadInt32()
        $size=$reader.ReadInt32()
        if ($size -lt 1 -or $size -gt 32MB -or $payload -ne $length-4 -or $length -ne 8+4*[Math]::Ceiling($size/4)) {
            throw 'version: unsupported asar index'
        }
        $bytes=$reader.ReadBytes($size)
        if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)) -ne $expectedHeader) { throw 'version: asar index mismatch' }
        $index=[Text.Encoding]::UTF8.GetString($bytes)|ConvertFrom-Json -AsHashtable -Depth 100
        $baseOffset=8L+$length
        $loose=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        function Compare-ArchiveEntries($Entries,[string]$Prefix) {
            foreach ($pair in $Entries.GetEnumerator()) {
                $part=$pair.Key
                if ($part -match '[:/\\]|^\.\.?$' -or !$part) { throw 'version: invalid asar path' }
                $name=$Prefix+$part
                $entry=$pair.Value
                if ($entry.Contains('files')) { Compare-ArchiveEntries $entry.files ($name+'\'); continue }
                if ($entry.link -or $entry.integrity.algorithm -cne 'SHA256' -or $entry.integrity.hash -notmatch '^[a-f0-9]{64}$') {
                    throw 'version: unverified asar entry'
                }
                if ($entry.unpacked) {
                    $file=Join-Path "$Archive.unpacked" $name
                    if (!$loose.Add($file)) { throw 'version: duplicate file' }
                    Assert-ReviewPath $file
                    $stream=[IO.File]::OpenRead($file)
                    try { $digest=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
                    finally { $stream.Dispose() }
                    $Pin.Loose[$file]=$digest
                    # Electron signs these three PE32+ modules after building the index.
                    # Verify both the signed image and the exact pre-signing file.
                    if ($digest -ne $entry.integrity.hash -and $name -cmatch '^lib\\native\\win32-x64\\(frame-forwarding|shared-texture-hop|shared-texture-ingress)\.node$') {
                        Assert-ReviewPublisher $file 'Hangzhou DeepSeek Artificial Intelligence Co., Ltd.' '91330105MACPN4X08Y'
                        $image=[IO.File]::ReadAllBytes($file)
                        $header=[BitConverter]::ToInt32($image,60)+24
                        if ([BitConverter]::ToUInt16($image,$header) -ne 523 -or
                            [BitConverter]::ToInt32($image,$header+144) -ne $entry.size -or
                            [BitConverter]::ToInt32($image,$header+148)+$entry.size -ne $image.Length) { throw 'version: unexpected PE layout' }
                        [Array]::Clear($image,$header+64,4)
                        [Array]::Clear($image,$header+144,8)
                        [Array]::Resize([ref]$image,[int]$entry.size)
                        $digest=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($image))
                    }
                } else {
                    $offset=$baseOffset+[long]$entry.offset
                    if ($offset -lt $baseOffset -or $entry.size -gt 256MB -or $entry.size -lt 0 -or $offset+$entry.size -gt $reader.BaseStream.Length) {
                        throw 'version: invalid asar range'
                    }
                    $reader.BaseStream.Position=$offset
                    $digest=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($reader.ReadBytes($entry.size)))
                }
                if ($digest -ne $entry.integrity.hash) { throw 'version: asar content mismatch' }
            }
        }
        Compare-ArchiveEntries $index.files ''
        foreach ($item in Get-ChildItem -LiteralPath "$Archive.unpacked" -Recurse -Force) {
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'version: linked unpacked file' }
            if (!$item.PSIsContainer -and !$loose.Contains($item.FullName) -and
                [IO.Path]::GetRelativePath("$Archive.unpacked",$item.FullName) -cne 'dsh\node_modules\@deepseek-ai\dsh-cua-windows\native\bin\win-x64\dsh-cua-windows.log') {
                throw 'version: unknown unpacked file'
            }
        }
        if (!$index.files.dsh.files.node_modules.files.'@deepseek-ai'.files.'dsh-desktop-host'.files.lib.files.'cli.js') { throw 'version: missing desktop CLI' }
    } finally { $reader.Dispose() }
}
function Get-VerifiedDshArchive([string]$Directory,[string]$ExeHash,[hashtable]$Pin) {
    $path=Join-Path $Directory 'DeepSeek Harness.exe'
    $archive=[IO.Path]::Combine($Directory,'resources','app.asar')
    Assert-ReviewPublisher $path 'Hangzhou DeepSeek Artificial Intelligence Co., Ltd.' '91330105MACPN4X08Y'
    $v=(Get-Item -LiteralPath $path).VersionInfo
    if ([version]$v.ProductVersion -lt [version]'0.4.1.0') { throw 'version: unsupported downgrade' }
    $hash=(Get-FileHash -LiteralPath $archive).Hash
    $Pin.Loose=@{}
    Test-ReviewAsar $path $archive $Pin
    if ((Get-FileHash -LiteralPath $path).Hash -cne $ExeHash -or (Get-FileHash -LiteralPath $archive).Hash -cne $hash) { throw 'version: DSH changed' }
    [Console]::Error.WriteLine("[review] DSH baseline=0.4.1.0 candidate=$($v.FileVersion) exe=$ExeHash asar=$hash verified; pending config/probe")
    $hash
}

function Assert-UnpackedPin([string]$Directory,[hashtable]$Pin) {
    $unpacked=Join-Path $Directory 'resources/app.asar.unpacked'
    $seen=0
    foreach ($entry in Get-ChildItem -LiteralPath $unpacked -Recurse -Force) {
        if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'version: runtime link' }
        if ($entry.PSIsContainer -or [IO.Path]::GetRelativePath($unpacked,$entry.FullName) -ceq 'dsh\node_modules\@deepseek-ai\dsh-cua-windows\native\bin\win-x64\dsh-cua-windows.log') { continue }
        $stream=[IO.File]::OpenRead($entry.FullName)
        try { $digest=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
        finally { $stream.Dispose() }
        if ($digest -cne $Pin.Loose[$entry.FullName]) { throw 'version: unpacked runtime changed' }
        $seen++
    }
    if ($seen -ne $Pin.Loose.Count) { throw 'version: missing unpacked files' }
}

function Write-VerifiedProfile($Pin,$Desktop,$Cli,$Stamp) {
    $root=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'MikuBangumi-Tools'
    Assert-ReviewPath ([IO.Path]::GetDirectoryName($root))
    if (![IO.Directory]::Exists($root)) { $null=[IO.Directory]::CreateDirectory($root) }
    Assert-ReviewPath $root
    $dir=[IO.Directory]::CreateDirectory((Join-Path $root 'review-dsh'))
    Assert-ReviewPath $dir.FullName
    $exe=Join-Path $Desktop 'DeepSeek Harness.exe'
    $record=[ordered]@{utc=[DateTimeOffset]::UtcNow;baseline='0.4.1.0';version=(Get-Item -LiteralPath $exe).VersionInfo.FileVersion
        signer=(Get-AuthenticodeSignature -LiteralPath $exe).SignerCertificate.Thumbprint
        exe=$Pin.Exe;asar=$Pin.Archive;cli=(Get-FileHash -LiteralPath $Cli).Hash;config=$Stamp
        templates='flash-review,review-isolation,review-registry-041';probe='tools=0 attempts=3';recovery='tools=0 attempts=3'}
    $name='verified-'+[guid]::NewGuid().ToString('N')+'.json'
    $stream=[IO.File]::Open((Join-Path $dir.FullName $name),'CreateNew','Write','None')
    try { $stream.Write([Text.Encoding]::UTF8.GetBytes(($record|ConvertTo-Json -Compress))) }
    finally { $stream.Dispose() }
    [Console]::Error.WriteLine("[review] DSH verified profile=$name")
}
