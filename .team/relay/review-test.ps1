#requires -Version 7.3
$ErrorActionPreference = 'Stop'
# Fixed policy-only commits, independent of the checkout and index.
$scriptPath = "$PSScriptRoot/review-packet.ps1"
$p = @{
    Req='REQ-040'; Base=(git rev-parse '06d4a4d5c03fcfe83c672d34c70f73650ed51dcb^'); Head=(git rev-parse 06d4a4d5c03fcfe83c672d34c70f73650ed51dcb)
    Files=@('.team/relay/check.ps1'); Acceptance='验证 "owner"'; Evidence='未执行'
}
$a = & $scriptPath @p
$b = & $scriptPath @p
$data = ($a -split [char]10)[-1] | ConvertFrom-Json
if ($a -cne $b -or $data.head -ne $p.Head -or $data.base -ne $p.Base -or
    $data.acceptance -cne $p.Acceptance -or $data.diff -notmatch 'diff --git a/.team/relay/check.ps1' -or
    ([regex]::Matches($data.diff,'diff --git')).Count -ne 1) { throw '快照不稳定或范围错误' }
function Test-Rejection($change, $pattern) {
    $case = $p.Clone()
    foreach ($key in $change.Keys) { $case[$key] = $change[$key] }
    try { $null = & $scriptPath @case }
    catch { if ($_ -match $pattern -or $_.FullyQualifiedErrorId -match $pattern) { return }; throw }
    throw '应拒绝该输入'
}
Test-Rejection @{Head='HEAD'} 'ParameterArgumentValidation'
Test-Rejection @{Head=$p.Base} '未变更'
Test-Rejection @{Files=@('.team/relay/*.ps1')} '路径'
Test-Rejection @{Files=@('Tests/../secret.cs')} '路径'
Test-Rejection @{Files=@('.team/requirements.md')} '路径'
Test-Rejection @{Files=@('.team/relay/check.ps1','.team/relay/check.ps1')} '重复'
Test-Rejection @{Base=(git rev-parse '1db9d72da01450925e71b9fc29f3b80a1c6ed0c7^'); Head=(git rev-parse 1db9d72da01450925e71b9fc29f3b80a1c6ed0c7)
    Files=@('.team/relay/README.md','.team/relay/design.md','.team/relay/check.ps1','.team/relay/test.ps1','.team/relay/validate.ps1')} '12000'
'PASS review packet: stable scoped output + 7 rejected cases'

# Historical wizard change: four hunks. Neither the current PR nor a working file is needed.
$wiz=@{Head='acb7c485e3e7a45717872fe18fe40a0e31fcd88c';Files=@('Installer/Wizard.cs')}
$wiz.Base=git rev-parse "$($wiz.Head)^"
$caseWizard=$p.Clone()
foreach($key in $wiz.Keys){$caseWizard[$key]=$wiz[$key]}
foreach($file in 'Installer/Setup.cs','installer/Wizard.cs','Installer/Wizard.cs.bak',"Installer/Wizard`u{200b}.cs"){
    Test-Rejection @{Files=@($file)} '路径'
}
foreach($span in '3-1','1-5','0-2','1','1-2x'){
    Test-Rejection ($wiz+@{Hunks=$span}) '差异块|ParameterArgumentValidation'
}
Test-Rejection @{Files=@('Installer/Wizard.cs','Tests/a.cs');Hunks='1-1'} '单文件'
function Read-WizardPatch($packet){(($packet -split [char]10)[-1] | ConvertFrom-Json).diff}
$whole=Read-WizardPatch (& $scriptPath @caseWizard)
$first=& $scriptPath @caseWizard -Hunks '1-2'
$second=& $scriptPath @caseWizard -Hunks '3-4'
$tail=Read-WizardPatch $second
if(((Read-WizardPatch $first)+"`n"+$tail.Substring($tail.IndexOf("@@ "))) -cne $whole){throw '差异块拼接不完整'}
$oneReply=($first -split '\r?\n')[2]+"`n所给范围未发现"
Test-Rejection ($wiz+@{Hunks='3-4';Reply=$oneReply}) '材料不匹配'
$shortWizard=& $scriptPath @caseWizard -Hunks '1-2' -Compact
if((($shortWizard -split [char]10)[-1]|ConvertFrom-Json).fullId -cne (($first -split '\r?\n')[2].Split(' ')[-1])){throw '缩包关联失败'}
'PASS exact wizard path, hunk coverage, boundaries, reply and compact binding'

$header = ($a -split '\r?\n')[2]
if (!$header.StartsWith("$($p.Req) $($p.Base) $($p.Head) ") -or $header -cnotmatch ' [A-F0-9]{64}$') { throw '回包标识错误' }
$reply = "$header`r`n所给范围未发现"
if ((& $scriptPath @p -Reply $reply) -notmatch '仍须') { throw '匹配未提示复验' }
Test-Rejection @{Reply=$reply; Acceptance='不同验收'} '材料不匹配'
Test-Rejection @{Reply=$reply; Evidence='不同证据'} '材料不匹配'
Test-Rejection @{Reply=$reply.Replace($p.Head,('0'*40))} '材料不匹配'
Test-Rejection @{Reply=$reply.Replace($p.Base,('0'*40))} '材料不匹配'
Test-Rejection @{Reply=$reply; Req='REQ-003'} '材料不匹配'
Test-Rejection @{Reply="$header`n  "} '正文'
foreach ($body in @(('中'*501),('文'*4096),('😀'*2048))) {
    if ((& $scriptPath @p -Reply "$header`n$body`r`n") -notmatch '仍须') { throw '合法长回包被拒绝' }
}
Test-Rejection @{Reply="$header`n" + ('a'*4097)} '超长.*4097.*4096'
Test-Rejection @{Reply="$header`r`n" + ('😀'*2048) + 'a'} '超长.*4097.*4096'
Test-Rejection @{Reply=$header} '正文为空'
Test-Rejection @{Reply="$header`r`n`t`r`n"} '正文为空'
Test-Rejection @{Reply=$reply.Insert(3, [char]0x200B)} '材料不匹配'
Test-Rejection @{Reply='批准合并'} '材料不匹配'
foreach ($noise in ' ',[string][char]0xFEFF,'~~~','PRIVATE-SENTINEL') {
    Test-Rejection @{Reply=$noise+$reply} '材料不匹配.*首行格式'
}
Test-Rejection @{Reply=$reply.Replace($p.Head,('0'*40))} '材料不匹配.*head'
Test-Rejection @{Reply=$reply.Replace($p.Base,('0'*40))} '材料不匹配.*base'
Test-Rejection @{Reply=$reply.Replace($data.req,'REQ-123')} '材料不匹配.*req'
Test-Rejection @{Reply=$reply.Replace($header.Split(' ')[3],('0'*64))} '材料不匹配.*id'
try { $null=& $scriptPath @p -Reply ('PRIVATE-SENTINEL'+$reply); throw '未拒绝含前缀的回包' }
catch { if ($_.Exception.Message -notmatch '首行格式' -or $_.Exception.Message.Contains('PRIVATE-SENTINEL')) { throw } }
'PASS review reply: strict binding + redacted mismatch diagnostics'

# 离线校验。只用历史提交，错误输入必须在启动 CLI 前被拒绝。
$runner = Join-Path $PSScriptRoot 'review-dsh.ps1'
# 即使版本拒绝逻辑回归，也不能找到真实客户端。
$originalLocal = $env:LOCALAPPDATA
$empty = [IO.Directory]::CreateTempSubdirectory('MikuOffline-')
try {
    $env:LOCALAPPDATA = $empty.FullName
    $wizardPreview=& $runner -Scope ($caseWizard+@{Hunks='1-2'})
    if($wizardPreview.Packet -cne $first){throw '分包预览不一致'}
    $preview = & $runner -Scope $p
    if ($preview.Packet -cne $a -or $preview.Id -cne ($header -split ' ')[-1]) { throw '预览与原材料不同' }
    function Test-RunnerRejection($scope, $id, $pattern) {
        try { $null = & $runner -Scope $scope -ApprovedId $id }
        catch { if ($_.Exception.Message -match $pattern) { return }; throw }
        throw '未拒绝无效审查'
    }
    Test-RunnerRejection $p '' '未确认'
    Test-RunnerRejection ($p + @{Reply='skip'}) $preview.Id '参数范围'
    $changed = $p.Clone()
    $changed.Evidence = '重新测试'
    Test-RunnerRejection $changed $preview.Id '未确认'
    Test-RunnerRejection $p $preview.Id '本地版本变化'
    'PASS DSH offline: exact preview + 4 rejected cases'
} finally {
    $env:LOCALAPPDATA = $originalLocal
    $empty.Delete()
}

# Exercise the real retry policy with an offline transport. No client or credentials.
$small = & $scriptPath @p -Compact
$meta = ($small -split '\r?\n')[-1] | ConvertFrom-Json
$kept = ($data.diff -split [char]10 | Where-Object { $_ -notmatch '^ ' }) -join [char]10
if ($meta.fullId -cne $preview.Id -or $meta.changesWithoutContext -cne $kept -or
    $small.Length -ge $a.Length) { throw '缩包丢行或绑定错误' }
$shortReply = ($small -split '\r?\n')[2] + "`n所给范围未发现"
$null = & $scriptPath @p -Compact -Reply $shortReply
Test-Rejection @{Reply=$shortReply} '材料不匹配'
Test-Rejection @{Reply=$reply;Compact=$true} '材料不匹配'
Test-Rejection @{Reply=$shortReply;Compact=$true;Evidence='changed'} '材料不匹配'

$ast = [System.Management.Automation.Language.Parser]::ParseFile($runner,[ref]$null,[ref]$null)
$classifier = $ast.Find({param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and
    $n.Name -eq 'Get-ReviewFailureCategory'},$false)
. ([scriptblock]::Create($classifier.Extent.Text))
$examples = @{
    'elapsed=14031ms id=401b4a'='unknown'
    'job 401 exited; 403 retries; 429 tokens'='unknown'
    'HTTP 401 Unauthorized'='authorization'
    'HTTP/2 403'='authorization'
    'statusCode: 402'='balance'
    'Insufficient Balance'='balance'
    '{"status":429}'='rate-limit'
    'HTTP 503'='service'
    'HTTP 4291'='unknown'
    'ECONNRESET id=403'='network'
    'ptcRuntime startup failed'='startup'
    'MISSING_CREDENTIAL'='credential'
    'unauthorized'='authorization'
}
foreach ($example in $examples.GetEnumerator()) {
    if ((Get-ReviewFailureCategory $example.Key) -cne $example.Value) { throw "分类不符 $($example.Value)" }
}
"PASS review failure categories: $($examples.Count) synthetic cases"
$policy = $ast.Find({param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and
    $n.Name -eq 'Invoke-ReviewWithRecovery'},$false)
. ([scriptblock]::Create($policy.Extent.Text))
function Assert-ReviewRevision { if ($case -eq 'drift') { throw 'drift' } }
function Invoke-IsolatedReview($direct,$packet) {
    $calls.Add($direct)
    if (!$direct) {
        if ($packet -cne $a) { throw 'wrong packet' }
        if ($case -eq 'pass') { return $reply }
        if ($case -eq 'auth') { throw 'auth' }
        if ($case -eq 'config') { throw 'config' }
        throw [TimeoutException]::new('DSH 审查超时（600000 ms）')
    }
    if ($packet -cne $small) { throw 'wrong retry packet' }
    if ($case -eq 'exhaust') { throw [TimeoutException]::new('DSH 审查超时（600000 ms）') }
    $shortReply
}
$generator=$scriptPath
$Scope=$p
$Probe=$RecoveryProbe=$false
foreach ($case in 'pass','recover','exhaust','drift','changed','auth','config') {
    $calls=[Collections.Generic.List[bool]]::new()
    $ApprovedId=if ($case -eq 'changed') { '0'*64 } else { $preview.Id }
    $actual=$null
    try { $actual=Invoke-ReviewWithRecovery $a 3>$null }
    catch { $actual=$_.Exception.Message }
    $expected=@{pass=$reply;recover=$shortReply;exhaust='DSH 审查超时（600000 ms）';drift='drift';
        changed='重试材料与核准版本不符';auth='auth';config='config'}[$case]
    $sequence=if ($case -in 'recover','exhaust') { 'False,True' } else { 'False' }
    if ($actual -cne $expected -or ($calls -join ',') -cne $sequence) { throw "恢复策略失败 $case $actual" }
}
'PASS compact packet + 7 recovery paths'

# Use the real reply validator, including rejection of malformed stale headers.
& {
    function Invoke-IsolatedReview($direct,$packet) {
        $calls.Add($direct)
        if ($case -eq 'mixed' -and $calls.Count -eq 2) { throw [TimeoutException]::new('DSH 审查超时') }
        $valid = if ($direct) { $shortReply } else { $reply }
        $bad = '  ' + $valid.Replace(' ','  ')
        $candidate = switch ($case) {
            'third' { if ($calls.Count -eq 3) { $valid } else { $bad } }
            'stale' { $bad.Replace($p.Head,('0'*40)) }
            'empty' { ' '+$header }
            'body' { ' '+$header+[char]10+('x'*4097) }
            'split' { $valid.Replace('REQ-040 ', 'REQ-040'+[char]10) }
            'punctuation' { ' '+$header+[char]10+('-'*4097)+[char]10+'x' }
            'noise' { 'HTTP 401' }
            'cleanup' { throw '清理失败' }
            default { $bad }
        }
        $null = & $generator @Scope -Compact:$direct -Reply $candidate
        $candidate
    }
    foreach ($case in 'third','exhaust','mixed','stale','empty','body','split','punctuation','noise','cleanup','probe','drift') {
        $Probe = $case -eq 'probe'
        $calls=[Collections.Generic.List[bool]]::new()
        $actual=$null
        try { $actual=Invoke-ReviewWithRecovery $a 3>$null }
        catch { if ($case -eq 'third') { throw } }
        $expected = switch ($case) {
            'mixed' { 'False,False,True,True' }
            {$_ -in 'third','exhaust'} { 'False,False,False' }
            default { 'False' }
        }
        if (($calls -join ',') -cne $expected -or
            ($case -eq 'third' -and $actual -cne $reply) -or
            ($case -ne 'third' -and $null -ne $actual)) { throw "格式重试测试失败 $case $calls" }
    }
}
'PASS bound format retries + shared budget + rejection paths'

$runtime = $ast.Find({param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and
    $n.Name -eq 'Assert-ReviewRuntime'},$false)
. ([scriptblock]::Create($runtime.Extent.Text))
foreach ($target in 'DeepSeek Harness.exe','resources\app.asar','resources\runtime\cli\bin\dsh.cmd') {
    & {
        function Get-FileHash($LiteralPath) {
            if ($LiteralPath.EndsWith($target)) { return @{Hash='changed'} }
            if ($LiteralPath.EndsWith('DeepSeek Harness.exe')) { return @{Hash='F651678719F4EDAE0818F335A720086628FFC20BBDE6104ADED83E040BAF5F3C'} }
            @{Hash=$expected[$file]}
        }
        try { Assert-ReviewRuntime $PSScriptRoot }
        catch { if ($_.Exception.Message.EndsWith("核验：$target")) { return }; throw }
        throw "未拒绝变动的 $target"
    }
}
'PASS launcher, executable and packed CLI drift rejected'

foreach ($new in $false,$true) {
    & {
        function Get-FileHash($LiteralPath) {
            if ($LiteralPath.EndsWith('DeepSeek Harness.exe')) {
                if ($new) { return @{Hash='745E641F74CAA44E1D5FFA4C4514B512FD8470C4942E48C7F165D6E942D414D5'} }
                return @{Hash='F651678719F4EDAE0818F335A720086628FFC20BBDE6104ADED83E040BAF5F3C'}
            }
            if ($LiteralPath.EndsWith('app.asar') -and $mixed) { return @{Hash=$other} }
            @{Hash=$expected[$file]}
        }
        $mixed=$false
        $stamp=Assert-ReviewRuntime $PSScriptRoot
        $profileStamp=if ($new) {'94723319BA5D5B4F9D5B4B38BD63505B865B9F2C58261F34A3D5BFB67BA2F4EE'}
            else {'579A557AF6ACCA23EDBD26D83805CF0FC1A4FEB370C817384630BA3D9468E91A'}
        if ($profileStamp -cne $stamp) { throw 'wrong profile' }
        $mixed=$true
        $other=if ($new) {'B641E38981F3DD26B1BC872D364DF14F9958C06F31CDE0DD9C8165CDB5108B29'}
            else {'8BD391308EEA31D55C4D23011861421BAE1144265F793EE38B7B1974B03CCCB4'}
        try { Assert-ReviewRuntime $PSScriptRoot }
        catch { if ($_.Exception.Message.EndsWith('app.asar')) { return }; throw }
        throw 'mixed package accepted'
    }
}
'PASS known profiles and mismatched packages'

if ($IsWindows) {
    $cleanup=$ast.Find({param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and
        $n.Name -eq 'Remove-ReviewEmptyDirectory'},$false)
    . ([scriptblock]::Create($cleanup.Extent.Text))
    # A blanket delay before the first delete must not satisfy the lock test.
    & {
        function Start-Sleep([int]$Milliseconds) { throw 'unexpected wait on unlocked directory' }
        $freeDir=[IO.Directory]::CreateTempSubdirectory('MikuReview-')
        try {
            Remove-ReviewEmptyDirectory $freeDir
            if (Test-Path -LiteralPath $freeDir.FullName) { throw 'unlocked cleanup incomplete' }
        } finally {
            $freeDir.Refresh()
            if ($freeDir.Exists -and !$freeDir.LinkTarget -and !$freeDir.GetFileSystemInfos().Count) { $freeDir.Delete() }
        }
    }
    'PASS unlocked directory without delay'
    $testDir=[IO.Directory]::CreateTempSubdirectory('MikuReview-')
    try {
        $info=[Diagnostics.ProcessStartInfo]::new()
        $info.FileName="$env:SystemRoot\System32\cmd.exe"
        $info.WorkingDirectory=$testDir.FullName
        $info.UseShellExecute=$false
        $info.CreateNoWindow=$true
        # Keep the working directory locked until the first actual retry.
        $info.RedirectStandardInput=$true
        $info.Arguments='/d /q /c set /p release='
        $child=[Diagnostics.Process]::Start($info)
        try {
            & {
                $waits=[Collections.Generic.List[int]]::new()
                function Start-Sleep([int]$Milliseconds) {
                    $waits.Add($Milliseconds)
                    if ($child.HasExited) { throw 'lock fixture exited early' }
                    $child.StandardInput.Close()
                    if (!$child.WaitForExit(5000)) { throw 'lock fixture did not exit' }
                }
                Remove-ReviewEmptyDirectory $testDir
                if ($waits.Count -ne 1 -or $waits[0] -ne 100) { throw 'missing or unexpected retry' }
            }
            if (Test-Path $testDir.FullName) { throw 'cleanup incomplete' }
        } finally {
            $child.StandardInput.Close()
            $null=$child.WaitForExit(5000)
            $child.Dispose()
        }
    } finally {
        $testDir.Refresh()
        if ($testDir.Exists -and !$testDir.LinkTarget -and $testDir.GetFileSystemInfos().Count -eq 0) { $testDir.Delete() }
    }
    'PASS transient directory lock'
}

& {
    function Get-FileHash($LiteralPath) {
        if ($LiteralPath.EndsWith('DeepSeek Harness.exe')) { return @{Hash=$exeHash} }
        if ($LiteralPath.EndsWith('app.asar')) { return @{Hash=$archiveHash} }
        @{Hash='C6C38BE7F9F66A7BFB96D5AC9490618F9713DF5FFB552CB7E66B831AFFB20AB9'}
    }
    $pin=@{}
    $exeHash='92437CB17502870CCB4217B47CFD463D0ED2EDA8197CC9B7E9F8B5B5EE3C7DDF'
    $archiveHash='032A76DBBD74A8A862B786178AD9A024342CD41E1446A880A5DCF4C6417D2D02'
    1..2 | ForEach-Object {
        if ((Assert-ReviewRuntime $PSScriptRoot $pin) -cne '94723319BA5D5B4F9D5B4B38BD63505B865B9F2C58261F34A3D5BFB67BA2F4EE') { throw 'wrong alpha.2 profile' }
    }
    $archiveHash='8BD391308EEA31D55C4D23011861421BAE1144265F793EE38B7B1974B03CCCB4'
    try { Assert-ReviewRuntime $PSScriptRoot $pin; throw 'mixed alpha.2 archive accepted' }
    catch { if (!$_.Exception.Message.EndsWith('app.asar')) { throw } }
    $exeHash='745E641F74CAA44E1D5FFA4C4514B512FD8470C4942E48C7F165D6E942D414D5'
    try { Assert-ReviewRuntime $PSScriptRoot $pin; throw 'same-config swap accepted' }
    catch { if ($_.Exception.Message -cne 'DSH 运行版本中途改变') { throw } }
}
'PASS alpha.2 package, mixed archive and same-config swap'
