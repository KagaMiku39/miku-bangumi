#requires -Version 7.0
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/validate.ps1"
$q = Get-Content "$PSScriptRoot/queue.json" -Raw | ConvertFrom-Json
$ref = @{}
foreach ($p in $q.legacy) { $ref[$p.branch] = $p.current_head }
$ref['fixture'] = 'a' * 40
$s = [pscustomobject]@{pr=99;branch='fixture';current_head=$ref.fixture;base='b'*40;status='handoff';last_device='pc-a';next_item='review'}
$f = New-TemporaryFile
function Test-RelayCase($label, $expected, $inputFile=$f, $peer='b***', $remote=$s.base, $snapshot=$s, $task=$null) {
    try {
        Assert-RelayState $q pc-a $s.base $remote @($inputFile) $task $null 'a***' $peer $snapshot $ref
    } catch {
        if ($expected -and $_.Exception.Message -match $expected) { "PASS $label"; return }
        throw
    }
    if ($expected) { throw "unexpected pass $label" }
    "PASS $label"
}
try {
    'name = "米库追番"', 'status = "PAUSED"' | Set-Content $f
    Test-RelayCase normal $null
    Test-RelayCase queue $null -snapshot $null
    $savedQueue = $q
    try {
        $q = '{"status":"ready","last_device":"pc-b","legacy":[],"next":["REQ-015","REQ-011"],"paused":["REQ-028"]}' | ConvertFrom-Json
        Test-RelayCase resumed015 $null -snapshot $null
        $q.paused = @('REQ-015','REQ-028')
        Test-RelayCase paused015 '未批准' -snapshot $null
        $q.next = @('REQ-028')
        Test-RelayCase paused028 '未批准' -snapshot $null
        $q.paused = @()
        Test-RelayCase resumed028 $null -snapshot $null
    } finally { $q = $savedQueue }
    Test-RelayCase same '账号' -peer 'A***'
    Test-RelayCase missing 'not exist|cannot find|不存在|找不到' -inputFile "$f.missing"
    Test-RelayCase stale 'main' -remote 'old'
    Test-RelayCase task '计划任务' -task 'enabled'
    $ref.fixture = 'c'*40
    Test-RelayCase moved '漂移'
    'name = "米库追番"', 'status = "ACTIVE"' | Set-Content $f
    Test-RelayCase active '自动化'
    $cfg = New-TemporaryFile
    try {
        "[desktop]`nambient-suggestions-enabled = false" | Set-Content -LiteralPath $cfg.FullName
        if ((Assert-AmbientSuggestionsDisabled $cfg.FullName) -ne 'disabled') { throw 'ambient disabled state unexpected' }
        'PASS ambient disabled'
        "[desktop]`nambient-suggestions-enabled = true" | Set-Content -LiteralPath $cfg.FullName
        $ambientThrew = $false
        try { Assert-AmbientSuggestionsDisabled $cfg.FullName } catch {
            if ($_.Exception.Message -match 'ambient suggestions') { $ambientThrew = $true } else { throw }
        }
        if (-not $ambientThrew) { throw 'ambient enabled did not fail' }
        'PASS ambient enabled'
        if ((Get-CodexAmbientSuggestionState "$($cfg.FullName).missing") -ne 'missing') { throw 'ambient missing state unexpected' }
        'PASS ambient missing'
    } finally { Remove-Item -LiteralPath $cfg.FullName -ErrorAction SilentlyContinue }
} finally { Remove-Item -LiteralPath $f.FullName }

$r = Get-Content "$PSScriptRoot/routing.json" -Raw | ConvertFrom-Json
function Test-Route($agent, $expected, $snapshot=$null) {
    try { $value = Get-RelayRoute $fixture $r $agent $snapshot }
    catch { $value = "STOP $_" }
    if ($value -notmatch $expected) { throw "expected $expected got $value" }
    "PASS $value"
}
Get-RelayRoute $q $r $null $null
$fixture = '{"legacy":[{"req":"002","pr":13,"branch":"pc-a-codex-mid"}],"next":["REQ-003","REQ-014","REQ-004"],"paused":[]}' | ConvertFrom-Json
Test-Route codex '^REQ-002'
Test-Route minimax '^STOP.*不能跳项'
$fixture.legacy = @([pscustomobject]@{req='002';pr=13;branch='pc-a-minimax-req-002'})
Test-Route minimax '^REQ-002 owner=minimax'
Test-Route codex '^STOP.*不能跳项'
$fixture.legacy = @()
Test-Route codex '^REQ-003 owner=codex' @{branch='pc-b-codex-req-003'}
Test-Route minimax '^REQ-003 owner=minimax' @{branch='pc-b-minimax-req-003'}
Test-Route dsh '^REQ-003 owner=dsh' @{branch='pc-b-dsh-req-003'}
Test-Route minimax '^REQ-003 owner=minimax'
Test-Route $null '^REQ-003 owner=any'
Test-Route codex '^STOP.*不能跳项' @{branch='pc-a-minimax-req-003'}
Test-Route codex '^STOP.*在途' @{branch='pc-a-codex-req-014'}
Test-Route minimax '^STOP.*不能跳项' @{branch='pc-b-codex-req-003'}
$fixture.next = @('REQ-014','REQ-003')
Test-Route codex '^REQ-014 owner=codex'
Test-Route dsh '^REQ-014 owner=dsh'
Test-Route minimax '^REQ-014 owner=minimax' @{branch='pc-a-minimax-req-014'}
Test-Route codex '^STOP.*不能跳项' @{branch='pc-a-minimax-req-014'}
$fixture.next = @('REQ-014','REQ-014')
Test-Route codex '^STOP.*冲突'
$fixture.next = @('REQ-015','REQ-011')
$fixture.paused = @('REQ-028')
Test-Route codex '^REQ-015 owner=codex'
Test-Route codex '^STOP.*在途' @{branch='pc-b-codex-req-011'}
$fixture.next = @('REQ-011')
Test-Route codex '^REQ-011 owner=codex'
$fixture.next = @('REQ-004')
Test-Route codex '^REQ-004 owner=codex'
$fixture.next = @()
Test-Route $null '^EMPTY'
$fixture.next = @('REQ-059')
Test-Route codex '^REQ-059 owner=codex'
Test-Route codex '^STOP.*在途' @{branch='pc-b-codex-req-058'}
Test-Route codex '^STOP.*在途' @{branch='pc-b-codex-req-028'}
$fixture.next = @('REQ-028')
Test-Route codex '^STOP.*冲突'
$fixture.paused = @()
Test-Route codex '^REQ-028 owner=codex'
Test-Route codex '^STOP.*在途' @{branch='pc-b-codex-req-059'}
Test-Route dsh '^STOP.*不能跳项' @{branch='pc-b-codex-req-028'}
$fixture.next = @()
$r.parallelWriters = $true
Test-Route codex '^STOP.*策略'
$r.parallelWriters = $false
$r.defaultOwner = 'codex'
Test-Route codex '^STOP.*策略'
$r.defaultOwner = 'any'
$r.assistants.ui = 'dsh'
Test-Route codex '^STOP.*策略'
$r.assistants.ui = 'minimax'
$r.assistants.code = 'minimax'
Test-Route codex '^STOP.*策略'
$r.assistants.code = 'dsh'
$r | Add-Member pilots @{'REQ-003'='minimax'}
Test-Route codex '^STOP.*策略'
