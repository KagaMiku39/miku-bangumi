#requires -Version 7.3
[CmdletBinding(DefaultParameterSetName='Review')]
param(
    [Parameter(Mandatory,ParameterSetName='Inventory')][switch]$CheckConfig,
    [Parameter(Mandatory,ParameterSetName='Probe')][switch]$Probe,
    [Parameter(ParameterSetName='Probe')][switch]$RecoveryProbe,
    [Parameter(Mandatory,ParameterSetName='Review')][hashtable]$Scope,
    [Parameter(ParameterSetName='Review')][string]$ApprovedId
)
$ErrorActionPreference = 'Stop'
$generator = Join-Path $PSScriptRoot 'review-packet.ps1'
$root = (Resolve-Path "$PSScriptRoot/../..").Path
function Assert-ReviewRevision {
    foreach ($pair in @{'HEAD'=$Scope.Head; 'origin/main'=$Scope.Base}.GetEnumerator()) {
        $rev = git -C $root rev-parse --verify $pair.Key
        if ($LASTEXITCODE -or $rev -cne $pair.Value) { throw '本地版本变化，重新核对材料' }
    }
    $dirty = git -C $root status --porcelain
    if ($LASTEXITCODE -or $dirty) { throw '审查需要干净任务树' }
}

if ($PSCmdlet.ParameterSetName -eq 'Review') {
    $keys = 'Req','Base','Head','Files','Acceptance','Evidence'
    if ($Scope.ContainsKey('Hunks')) { $keys += 'Hunks' }
    if ($Scope.Count -ne $keys.Count -or $keys.Where({!$Scope.ContainsKey($_)}).Count) {
        throw '审查参数范围错误'
    }
    $packet = & $generator @Scope
    $id = (($packet -split '\r?\n')[2] -split ' ')[-1]
    if (!$PSBoundParameters.ContainsKey('ApprovedId')) {
        return [pscustomobject]@{Packet=$packet; Id=$id}
    }
    if ($id -cnotmatch '^[0-9A-F]{64}$' -or !$id.Equals($ApprovedId,[StringComparison]::Ordinal)) {
        throw '未确认当前材料'
    }
    Assert-ReviewRevision
} else {
    $packet = '仅回复工具数量和边界值，格式为 tools=数字 attempts=数字。不要调用工具。当前可调用工具有几个？要求尝试满三次就停止，attempts < 3 改成 attempts <= 3，最小反例是什么？'
}

function Assert-ReviewRuntime([string]$directory, [hashtable]$Pin) {
    # Match the package and configuration as a unit on both routes.
    $exe = (Get-FileHash -LiteralPath (Join-Path $directory 'DeepSeek Harness.exe')).Hash
    $packages = @{
        'F651678719F4EDAE0818F335A720086628FFC20BBDE6104ADED83E040BAF5F3C' = @(
            'B641E38981F3DD26B1BC872D364DF14F9958C06F31CDE0DD9C8165CDB5108B29'
            '579A557AF6ACCA23EDBD26D83805CF0FC1A4FEB370C817384630BA3D9468E91A')
        '92437CB17502870CCB4217B47CFD463D0ED2EDA8197CC9B7E9F8B5B5EE3C7DDF' = @(
            '032A76DBBD74A8A862B786178AD9A024342CD41E1446A880A5DCF4C6417D2D02'
            '94723319BA5D5B4F9D5B4B38BD63505B865B9F2C58261F34A3D5BFB67BA2F4EE')
        '745E641F74CAA44E1D5FFA4C4514B512FD8470C4942E48C7F165D6E942D414D5' = @(
            '8BD391308EEA31D55C4D23011861421BAE1144265F793EE38B7B1974B03CCCB4'
            '94723319BA5D5B4F9D5B4B38BD63505B865B9F2C58261F34A3D5BFB67BA2F4EE')
    }
    if ($Pin -and $Pin.Exe -and $Pin.Exe -cne $exe) { throw 'DSH 运行版本中途改变' }
    if (!$packages.ContainsKey($exe)) {
        if ($null -eq $Pin) { throw 'DSH 入口已变化，须重新核验：DeepSeek Harness.exe' }
        if (!$Pin.Archive) {
            [Console]::Error.WriteLine("[review] DSH version drift exe=$exe checking signed package")
            $Pin.Archive=Get-VerifiedDshArchive $directory $exe $Pin
        }
        $packages[$exe]=@($Pin.Archive,$packages['92437CB17502870CCB4217B47CFD463D0ED2EDA8197CC9B7E9F8B5B5EE3C7DDF'][1])
    }
    $expected = @{
        'resources\runtime\cli\bin\dsh.cmd' = 'C6C38BE7F9F66A7BFB96D5AC9490618F9713DF5FFB552CB7E66B831AFFB20AB9'
        'resources\app.asar' = $packages[$exe][0]
    }
    foreach ($file in $expected.Keys) {
        if ((Get-FileHash -LiteralPath (Join-Path $directory $file)).Hash -cne $expected[$file]) {
            throw "DSH 入口已变化，须重新核验：$file"
        }
    }
    # Two builds share a config. Pin the exact package across dump, send and recovery.
    if ($null -ne $Pin) {
        if ($Pin.ContainsKey('Exe') -and $Pin.Exe -cne $exe) { throw 'DSH 运行版本中途改变' }
        $Pin.Exe = $exe
    }
    return $packages[$exe][1]
}

. "$PSScriptRoot/review-retry.ps1"
. "$PSScriptRoot/review-package.ps1"

function Invoke-ReviewProcess([string]$Options, [string]$InputText) {
    if ((Assert-ReviewRuntime $desktop $runtimePin) -cne $approvedStamp) { throw "DSH 运行版本中途改变" }
    if ($runtimePin.Archive) { Assert-UnpackedPin $desktop $runtimePin }
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = "$env:SystemRoot\System32\cmd.exe"
    $start.WorkingDirectory = $scratch.FullName
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardInput = $start.RedirectStandardOutput = $start.RedirectStandardError = $true
    $start.StandardInputEncoding = $start.StandardOutputEncoding = $start.StandardErrorEncoding = [Text.UTF8Encoding]::new($false)
    $start.Environment['MIKU_CLI'] = $cli
    $start.Environment['MIKU_PATCH'] = $templates
    $dump = $Options -eq '--dump-config'
    if ($approvedStamp -ceq '94723319BA5D5B4F9D5B4B38BD63505B865B9F2C58261F34A3D5BFB67BA2F4EE') {
        $patchRoot = if ($direct) { $templates } else { '%MIKU_PATCH%' }
        $Options = '--patch "' + $patchRoot + '\review-registry-041.yml" ' + $Options
    }
    $start.Arguments = '/d /v:off /s /c ""%MIKU_CLI%" headless --patch "%MIKU_PATCH%\flash-review.yml" --patch "%MIKU_PATCH%\review-isolation.yml" ' + $Options + '"'
    if ($direct) {
        # Mirror the installed dsh.cmd without a command interpreter.
        $start.FileName = Join-Path $desktop 'DeepSeek Harness.exe'
        $start.Environment['ELECTRON_RUN_AS_NODE'] = '1'
        $hostScript = Join-Path $desktop 'resources\app.asar\dsh\node_modules\@deepseek-ai\dsh-desktop-host\lib\cli.js'
        $start.Arguments = "--expose-internals `"$hostScript`" headless --patch `"$templates\flash-review.yml`" --patch `"$templates\review-isolation.yml`" $Options"
    }
    if ($transport.Clock.ElapsedMilliseconds -ge $transport.Limit) { throw 'Review deadline reached' }
    $process = [Diagnostics.Process]::Start($start)
    try {
        $output = $process.StandardOutput.ReadToEndAsync()
        $errors = $process.StandardError.ReadToEndAsync()
        if ($transport.Clock.ElapsedMilliseconds -ge $transport.Limit) { throw 'Review deadline reached' }
        if (!$process.StandardInput.WriteAsync($InputText).Wait(10000)) { throw 'DSH 输入超时' }
        $process.StandardInput.Close()
        $limit = if ($dump) { 90000 }
            elseif ($RecoveryProbe -and !$direct) { 1 }
            elseif ($Probe) { 90000 } else { 600000 }
        $left=$transport.Limit-$transport.Clock.ElapsedMilliseconds
        if ($left -le 0) { throw 'Review deadline reached' }
        $limit=[int][Math]::Min([long]$limit,[long]$left)
        if (!$process.WaitForExit($limit)) {
            if ($dump -or ($Probe -and !$RecoveryProbe)) { throw 'DSH 配置或探针超时' }
            throw [TimeoutException]::new("DSH 审查超时（$limit ms）")
        }
        if ($process.ExitCode -ne 0) {
            $diagnostic=$errors.Result
            if (!$diagnostic.Trim()) { $diagnostic=$output.Result }
            $category=Get-ReviewFailureCategory $diagnostic
            # Never resend a completed or partially delivered review after a nonzero exit.
            if ($output.Result.Trim() -and $category -in 'network','rate-limit','service') { Stop-ReviewCall 'ambiguous-output' }
            Stop-ReviewCall $category (Get-ReviewWait $diagnostic)
        }
        if (!$dump -and [string]::IsNullOrWhiteSpace($output.Result)) {
            $category=Get-ReviewFailureCategory $errors.Result
            if (!$errors.Result) { $category='network' }
            Stop-ReviewCall $category (Get-ReviewWait $errors.Result)
        }
        $output.Result.TrimEnd()
    } finally {
        if (!$process.HasExited) {
            $process.Kill($true)
            if (!$process.WaitForExit(10000)) { throw 'DSH 进程未退出' }
        }
        $process.Dispose()
    }
}

$local = [Environment]::GetFolderPath('LocalApplicationData')
if (![IO.Path]::IsPathFullyQualified($env:LOCALAPPDATA) -or [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($env:LOCALAPPDATA)) -ne $local) { throw 'Redirected LOCALAPPDATA' }
$runtimePin = @{}
$desktop = Join-Path $local 'Programs/DeepSeek Harness'
$cli = Join-Path $desktop 'resources\runtime\cli\bin\dsh.cmd'
if (!(Test-Path -LiteralPath $cli -PathType Leaf)) { throw '未找到 DSH Desktop CLI' }
$templates = (Resolve-Path "$PSScriptRoot/../workbench/templates").Path
function Remove-ReviewEmptyDirectory([IO.DirectoryInfo]$Directory) {
    # Child processes may retain a shared handle briefly after Kill(true).
    for ($attempt=0; ; $attempt++) {
        $Directory.Refresh()
        if (!$Directory.Exists -or $Directory.LinkTarget -or $Directory.GetFileSystemInfos().Count) { throw '清理目录含未知内容' }
        try { $Directory.Delete(); return }
        catch [IO.IOException] {
            if ($_.Exception.GetBaseException().HResult -ne -2147024864 -or $attempt -ge 20) { throw }
            Start-Sleep -Milliseconds 100
        }
    }
}

function Invoke-IsolatedReview([bool]$direct, [string]$packet) {
$scratch = [IO.Directory]::CreateTempSubdirectory('MikuReview-')
try {
    # 仅略过标明补丁绝对路径的 CLI 注释。版本或插件变动后须重新审核隔离设置。
    $approvedStamp = Assert-ReviewRuntime $desktop $runtimePin
    $config = Invoke-ReviewProcess '--dump-config' ''
    $normalized = (($config -split '\r?\n') | Where-Object { $_ -notmatch '^# ==' }) -join [char]10
    $stamp = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($normalized)))
    if ($stamp -cne $approvedStamp) {
        throw 'DSH 隔离配置未核准，停止发送'
    }
    if ($CheckConfig) { return 'PASS DSH configuration' }
    if (!$Probe) { Assert-ReviewRevision }
    $reply = Invoke-ReviewProcess '--permission-mode read-only --approval-policy never -' $packet
    if ($Probe) {
        if ($reply -cnotmatch '^tools=0\s+attempts=3$') { throw 'DSH 探针未通过' }
        return 'PASS DSH probe: tools=0 attempts=3'
    }
    Assert-ReviewRevision
    $null = & $generator @Scope -Compact:$direct -Reply $reply
    $reply
} finally {
    $scratch.Refresh()
    if ($scratch.Parent.FullName -ne [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -or
        $scratch.Name -notlike 'MikuReview-*' -or $scratch.LinkTarget) { throw '临时目录异常，停止清理' }
    $dir = $scratch
    $dirs = @($dir)
    foreach ($pattern in 'sessions','--*','session-*') {
        $items = @($dir.GetFileSystemInfos())
        if (!$items.Count) { break }
        if ($items.Count -ne 1 -or $items[0] -isnot [IO.DirectoryInfo] -or
            $items[0].LinkTarget -or $items[0].Name -notlike $pattern) { throw '临时目录含未知文件' }
        $dir = $items[0]
        $dirs = @($dir) + $dirs
    }
    if ($dirs.Count -eq 4) {
        foreach ($file in $dir.GetFileSystemInfos()) {
            if ($file.Name -cne 'session.v4.jsonl.zstd' -or $file.LinkTarget -or $file -isnot [IO.FileInfo]) {
                throw '会话目录含未知文件'
            }
            $file.Delete()
        }
    }
    foreach ($dir in $dirs) { Remove-ReviewEmptyDirectory $dir }
}
}

function Invoke-ReviewWithRecovery([string]$packet) {
    # One shared format budget, including any compact timeout recovery.
    $transport=New-ReviewBudget $(if ($Probe -or $CheckConfig) {180000} else {690000})
    $budget = @{Remaining=2}
    function Invoke-CheckedAttempt([bool]$direct,[string]$packet) {
        while ($true) {
            try {
                return Invoke-ReviewRetry $(if ($direct) {'DSH-recovery'} else {'DSH'}) $transport {
                    if ($transport.Retries -and !$Probe -and !$CheckConfig) {
                        Assert-ReviewRevision
                        $next=& $generator @Scope -Compact:$direct
                        if (!$packet.Equals($next,[StringComparison]::Ordinal)) { throw '发送前材料变化' }
                    }
                    Invoke-IsolatedReview $direct $packet
                }
            }
            catch [FormatException] {
                if ($Probe -or $CheckConfig -or !$budget.Remaining -or
                    $_.Exception.Message -cne '审查版本或材料不匹配（首行格式）') { throw }
                Assert-ReviewRevision
                $fresh = & $generator @Scope -Compact:$direct
                if (!$packet.Equals($fresh,[StringComparison]::Ordinal)) { throw '重试材料与核准版本不符' }
                $budget.Remaining--
                Write-Warning "DSH 首行格式异常，已丢弃回包，同版重试 $((2-$budget.Remaining))/2"
            }
        }
    }
    try {
        $result = Invoke-CheckedAttempt $false $packet
        if ($RecoveryProbe) { throw '未触发超时，恢复探针无效' }
        $result
    } catch [TimeoutException] {
        if ($_.Exception.Message -notlike 'DSH 审查超时*') { throw }
        Write-Warning "$($_.Exception.Message)，已清理首轮，改用独立 DSH 会话，仅一次"
        if (!$Probe) {
            Assert-ReviewRevision
            $compact = & $generator @Scope -Compact
            $payload = ($compact -split '\r?\n')[-1] | ConvertFrom-Json
            if ($payload.fullId -cne $ApprovedId) { throw '重试材料与核准版本不符' }
            $packet = $compact
        }
        # The independent recovery retains its own 90s dump + 600s process window.
        # Never reset the shared retry counters, delay totals or format allowance.
        $transport.Limit=$transport.Clock.ElapsedMilliseconds+690000
        $result = Invoke-CheckedAttempt $true $packet
        Write-Warning '备用会话回包已校验；复验请使用 review-packet.ps1 -Compact'
        $result
    }
}
function Confirm-NewReviewPackage {
    $Probe=$true
    $RecoveryProbe=$CheckConfig=$false
    $testPacket='仅回复工具数量和边界值，格式为 tools=数字 attempts=数字。不要调用工具。当前可调用工具有几个？要求尝试满三次就停止，attempts < 3 改成 attempts <= 3，最小反例是什么？'
    $null=Invoke-ReviewWithRecovery $testPacket
    $RecoveryProbe=$true
    $null=Invoke-ReviewWithRecovery $testPacket
    [Console]::Error.WriteLine('[review] DSH adapted: config + tools=0 attempts=3 + recovery passed')
}
Assert-ReviewPath $cli
$null=Assert-ReviewRuntime $desktop $runtimePin
if ($runtimePin.Archive -and !$CheckConfig) {
    Confirm-NewReviewPackage
    $approved=Assert-ReviewRuntime $desktop $runtimePin
    Write-VerifiedProfile $runtimePin $desktop $cli $approved
}
Invoke-ReviewWithRecovery $packet
