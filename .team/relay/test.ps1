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
    Test-RelayCase same '账号' -peer 'A***'
    Test-RelayCase missing 'not exist|cannot find|不存在|找不到' -inputFile "$f.missing"
    Test-RelayCase stale 'main' -remote 'old'
    Test-RelayCase task '计划任务' -task 'enabled'
    $ref.fixture = 'c'*40
    Test-RelayCase moved '漂移'
    'name = "米库追番"', 'status = "ACTIVE"' | Set-Content $f
    Test-RelayCase active '自动化'
} finally { Remove-Item -LiteralPath $f.FullName }
