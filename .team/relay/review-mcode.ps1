function Read-MCodeRegistry($Client,[string]$Url) {
    Invoke-ReviewRetry 'MCode-registry' (New-ReviewBudget 120000) {
        $cancel=[Threading.CancellationTokenSource]::new([int]$remainingMs)
        try { return ,$Client.GetByteArrayAsync($Url,$cancel.Token).GetAwaiter().GetResult() }
        catch {
            for ($ex=$_.Exception;$ex;$ex=$ex.InnerException) {
                if ($ex.StatusCode) { Stop-ReviewCall (Get-ReviewFailureCategory "HTTP $([int]$ex.StatusCode)") }
                if ($ex -is [Net.Sockets.SocketException] -or $ex -is [OperationCanceledException] -or
                    $ex -is [Security.Authentication.AuthenticationException]) { Stop-ReviewCall 'network' }
            }
            Stop-ReviewCall 'unknown'
        } finally { $cancel.Dispose() }
    }
}
function Get-MCodeDigest([string]$Root) {
    if ((Get-Item -LiteralPath $Root -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'MCode linked directory' }
    $entries = [Collections.Generic.List[string]]::new()
    foreach ($entry in Get-ChildItem -LiteralPath $Root -Recurse -Force) {
        if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'MCode linked dependency' }
        if (!$entry.PSIsContainer) {
            $name = [IO.Path]::GetRelativePath($Root, $entry.FullName)
            $stream=[IO.File]::OpenRead($entry.FullName)
            try { $entries.Add("$name $([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)))") }
            finally { $stream.Dispose() }
        }
    }
    $entries.Sort([StringComparer]::Ordinal)
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes(($entries -join [char]10))))
}
# Trust only exact local CLI bytes. For a newer compatible build, independently
# validate the registry signature, tarball and every installed package member.
function Assert-MCodeRelease([string]$Root,[string]$Version) {
    if ($Version -cnotmatch '^\d+\.\d+\.\d+$' -or [version]$Version -le [version]'0.9.3') { throw 'version: invalid MCode upgrade' }
    $pkg=Join-Path $Root 'node_modules/@minimax-ai/code'
    $deps=[Collections.Generic.List[string]]::new()
    $members=[Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    foreach ($entry in Get-ChildItem -LiteralPath $Root -Recurse -Force) {
        if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'version: linked MCode content' }
        if ($entry.PSIsContainer) { continue }
        $name=[IO.Path]::GetRelativePath($Root,$entry.FullName)
        $hash=(Get-FileHash -LiteralPath $entry.FullName).Hash
        if ($name.StartsWith('node_modules\@minimax-ai\code\',[StringComparison]::Ordinal)) {
            $members.Add('package/'+[IO.Path]::GetRelativePath($pkg,$entry.FullName).Replace('\','/'),$hash)
        } elseif ($name -notin 'package.json','package-lock.json','node_modules\.package-lock.json') {
            $deps.Add("$name $hash")
        }
    }
    $deps.Sort([StringComparer]::Ordinal)
    if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes(($deps -join [char]10)))) -cne
        '7792808803C39EE71DB549040CF514B991AA0035C3F289BF3E71E3E75DE94DD5') { throw 'version: MCode dependencies changed' }
    $url='https://registry.npmjs.org/@minimax-ai/code'
    $handler=[Net.Http.HttpClientHandler]::new()
    $handler.AllowAutoRedirect=$false
    $handler.UseCookies=$false
    $web=[Net.Http.HttpClient]::new($handler)
    $web.MaxResponseContentBufferSize=256MB
    $key=[Security.Cryptography.ECDsa]::Create()
    try {
        $meta=[Text.Encoding]::UTF8.GetString((Read-MCodeRegistry $web "$url/$Version")) | ConvertFrom-Json
        $dist=$meta.dist
        $pub='MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEY6Ya7W++7aUPzvMTrezH6Ycx3c+HOKYCcNGybJZSCJq/fd7Qa8uuAKtdIkUQtQiEKERhAmE5lMMJhP8OkDOa2g=='
        $read=0
        $key.ImportSubjectPublicKeyInfo([Convert]::FromBase64String($pub),[ref]$read)
        $message=[Text.Encoding]::UTF8.GetBytes("@minimax-ai/code@${Version}:$($dist.integrity)")
        $signature=@($dist.signatures|Where-Object keyid -CEQ 'SHA256:DhQ8wR5APBvFHLF/+Tc+AYvPOdTpcIDqOhxsBHRwC7U')
        if ($signature.Count -ne 1 -or !$key.VerifyData($message,[Convert]::FromBase64String($signature[0].sig),'SHA256','Rfc3279DerSequence')) {
            throw 'version: npm signature not verified'
        }
        $bytes=Read-MCodeRegistry $web "$url/-/code-$Version.tgz"
        if ('sha512-'+[Convert]::ToBase64String([Security.Cryptography.SHA512]::HashData($bytes)) -cne $dist.integrity) { throw 'version: npm integrity' }
        $stream=[IO.Compression.GZipStream]::new([IO.MemoryStream]::new($bytes),'Decompress')
        $tar=[System.Formats.Tar.TarReader]::new($stream)
        try {
            while ($item=$tar.GetNextEntry()) {
                if ($item.EntryType -eq 'Directory') { continue }
                if ($item.EntryType -notin 'RegularFile','V7RegularFile' -or !$members.ContainsKey($item.Name)) { throw 'version: npm member mismatch' }
                $data=if ($item.Length) { $item.DataStream } else { [IO.Stream]::Null }
                if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($data)) -cne $members[$item.Name]) { throw 'version: npm file mismatch' }
                $null=$members.Remove($item.Name)
            }
            if ($members.Count) { throw 'version: unexpected CLI files' }
        } finally { $tar.Dispose() }
    } finally { $key.Dispose(); $web.Dispose() }
}
function Get-ReviewMCode {
    $local=[Environment]::GetFolderPath('LocalApplicationData')
    $root=Join-Path $local 'MikuBangumi-Tools/mcode-0.9.3'
    $node=Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'nodejs/node.exe'
    if ($env:NODE_OPTIONS -or $env:NODE_PATH) { throw 'version: unsafe Node environment' }
    Assert-ReviewPath $node
    Assert-ReviewPath $root
    if ((Get-FileHash -LiteralPath $node).Hash -cne '9A4EB5F1C29C6A2E93852EAD46B999E284A6A5CA8BAB4D4E241D587D025A52DE') { throw 'version: Node changed' }
    $digest=Get-MCodeDigest $root
    $path=Join-Path $root 'node_modules/@minimax-ai/code'
    $version=(Get-Content -LiteralPath "$path/package.json" -Raw|ConvertFrom-Json).version
    if ($digest -cne '22B43DCD6B705A90A5A316BF50AA0CB924F93643FE773B1C3724198C9B70FD3F') {
        Assert-MCodeRelease $root $version
        if ((Get-MCodeDigest $root) -cne $digest) { throw 'version: changed during verification' }
    }
    [Console]::Error.WriteLine("[review] CLI baseline=0.9.3 verified=$version sha256=$digest")
    @{Node=$node;Cli="$path/cli.js";Root=$root;Digest=$digest;Version=$version}
}
function Test-MiniDesktop {
    $paths=@(Get-Process -Name 'MiniMax Code' -ErrorAction SilentlyContinue|Where-Object Path|Select-Object -ExpandProperty Path -Unique)
    if (!$paths.Count) { return 'unavailable' }
    if ($paths.Count -ne 1) { throw 'version: ambiguous MiniMax desktop' }
    $path=$paths[0]
    Assert-ReviewPublisher $path '上海稀宇科技有限公司' '91310112MAC60L7E01'
    $version=(Get-Item -LiteralPath $path).VersionInfo.ProductVersion
    if ([version]$version -lt [version]'3.1.30.266') { throw 'version: MiniMax downgrade' }
    $hash=(Get-FileHash -LiteralPath $path).Hash
    [Console]::Error.WriteLine("[review] MiniMax desktop baseline=3.1.30.266 signed=$version sha256=$hash (inventory only)")
    $version
}
