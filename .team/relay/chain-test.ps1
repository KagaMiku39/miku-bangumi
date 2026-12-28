#requires -Version 7.0
$ErrorActionPreference='Stop'
$script:passed=0
function Check($ok,$label){
    if(!$ok){ throw "FAIL $label" }
    $script:passed++
    Write-Output "PASS $label"
}
$chain=Join-Path $PSScriptRoot 'chain.ps1'
$pwsh=(Get-Process -Id $PID).Path
$work=Join-Path $env:TEMP ('miku-chain-test-'+[guid]::NewGuid().ToString('N').Substring(0,8))
[void][IO.Directory]::CreateDirectory($work)
function Write-Fixture($name,$requirements,$queue){
    $dir=Join-Path $work $name
    [void][IO.Directory]::CreateDirectory($dir)
    $req=Join-Path $dir 'requirements.md'; $q=Join-Path $dir 'queue.json'
    [IO.File]::WriteAllText($req,$requirements,[Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($q,$queue,[Text.UTF8Encoding]::new($false))
    [pscustomobject]@{ Dir=$dir; Req=$req; Queue=$q; State=(Join-Path $dir 'state'); Tags=(Join-Path $PSScriptRoot 'chain-tags.json') }
}
function Set-Queue($fx,$next,$paused=@()){
    $obj=[ordered]@{ status='ready'; last_device='pc-b'; legacy=@(); next=@($next); paused=@($paused) }
    [IO.File]::WriteAllText($fx.Queue,(($obj|ConvertTo-Json -Depth 6)+"`n"),[Text.UTF8Encoding]::new($false))
}
function Set-Requirements($fx,$requirements){
    [IO.File]::WriteAllText($fx.Req,$requirements,[Text.UTF8Encoding]::new($false))
}
function Run-Chain($fx,[string[]]$chainArgs){
    $all=@('-NoProfile','-File',$chain,'-QueuePath',$fx.Queue,'-RequirementsPath',$fx.Req,'-TagsPath',$fx.Tags,'-StateDir',$fx.State,'-Json')+$chainArgs
    $lines=@(& $pwsh @all 2>&1)
    if($LASTEXITCODE -ne 0){ throw "chain failed ($LASTEXITCODE): $($lines -join ' | ')" }
    (($lines -join "`n") | ConvertFrom-Json -AsHashtable)
}
try{
    $requirements=@'
## REQ-101 下载速度对比
对比内置 qB 与外部下载器的速度、带宽和并发。

## REQ-102 下载速度复核
复核下载器 qB 的速度与带宽；与 REQ-101 对照。

## REQ-103 安装向导与自启
安装向导、自启、版本一致性、升级、回滚与发布前检查。

## REQ-104 基础版试用通知
基础版小范围试用、外测和候选包说明。

## REQ-105 新番表季度显示
新番表季度、排期和封面加载。

## REQ-106 新番表星期栏
新番表星期、季度、排期与切换。
'@
    $fx=Write-Fixture 'basic' $requirements '{}'
    Set-Queue $fx @('REQ-101','REQ-102','REQ-103','REQ-104','REQ-105','REQ-106')
    $plan=Run-Chain $fx @('plan','-NoWrite')
    $ids=@($plan.chains | ForEach-Object { @($_.members) -join '+' })
    Check (($ids -join '|') -eq 'REQ-101+REQ-102|REQ-103+REQ-104|REQ-105+REQ-106') "自动按相邻关联分链：$($ids -join ' / ')"
    Check (@($plan.errors).Count -eq 0) '计划无依赖错误'
    $links=@($plan.chains[0].links)
    Check ($links.Count -eq 1 -and $links[0].reason -match 'reference') '保留显式引用证据'
    Check (@($plan.chains[1].links)[0].reason -match 'shared-specific:release') '共享发布标签连接安装与试用'
    Check (@($plan.chains[2].links)[0].reason -match 'shared-specific:calendar') '共享排期标签连接新番表需求'

    # Pure shared-search and pure cosine links, isolated from reference/specific tags.
    $searchReq=@'
## REQ-601 检索超时
检索来源站点超时、频率与缓存。

## REQ-602 查新来源
RSS 与蜜柑计划查新。
'@
    $fxSearch=Write-Fixture 'search' $searchReq '{}'
    Set-Queue $fxSearch @('REQ-601','REQ-602')
    $plan=Run-Chain $fxSearch @('plan','-NoWrite')
    Check ((@($plan.chains).Count -eq 1) -and (@($plan.chains[0].members) -join ',' -eq 'REQ-601,REQ-602') -and (@($plan.chains[0].links)[0].reason -match 'shared-search')) '共享检索标签可单独连链'

    $cosReq=@'
## REQ-611 下载速度比较
对比内置 qB 与外部下载器的速度、带宽和并发。

## REQ-612 并发下载测试
对比外部下载器的速度、带宽与并发，验证持续吞吐。
'@
    $fxCos=Write-Fixture 'cosine' $cosReq '{}'
    Set-Queue $fxCos @('REQ-611','REQ-612')
    $plan=Run-Chain $fxCos @('plan','-NoWrite')
    $linkReason=[string]@($plan.chains[0].links)[0].reason
    Check ((@($plan.chains).Count -eq 1) -and (@($plan.chains[0].members) -join ',' -eq 'REQ-611,REQ-612') -and ($linkReason -match 'cosine:') -and ($linkReason -notmatch 'reference|shared-specific|shared-search')) '正文相似度可单独连链并记录 cosine'

    # Start / idempotent continue / chain advance / chain switch.
    $r=Run-Chain $fx @('next')
    Check ($r.action -eq 'start' -and $r.sameSession -eq $false -and $r.current -eq 'REQ-101' -and $r.title -match '^米库追番｜开发 REQ-101 · ') '新链由新会话开始并给出标题'
    $r=Run-Chain $fx @('next')
    Check ($r.action -eq 'continue' -and $r.sameSession -eq $true -and @($r.done).Count -eq 0) '重复 next 保持当前节点，不重复记完成'
    Set-Queue $fx @('REQ-102','REQ-103','REQ-104','REQ-105','REQ-106')
    $r=Run-Chain $fx @('advance')
    Check ($r.action -eq 'continue' -and $r.sameSession -eq $true -and $r.current -eq 'REQ-102' -and $r.title -eq '米库追番｜开发 REQ-101、REQ-102 · 下载') '链内完成后自动推进且标题追加 REQ-101、REQ-102'
    $humanArgs=@('-NoProfile','-File',$chain,'-QueuePath',$fx.Queue,'-RequirementsPath',$fx.Req,'-TagsPath',$fx.Tags,'-StateDir',$fx.State)
    $human=@(& $pwsh @humanArgs advance 2>&1)
    Check (($LASTEXITCODE -eq 0) -and (($human -join "`n") -match '动作：continue') -and (($human -join "`n") -match '已完成：REQ-101')) '人类可读 advance 输出正常且列出已完成项'
    $human=@(& $pwsh @humanArgs status 2>&1)
    Check (($LASTEXITCODE -eq 0) -and (($human -join "`n") -match '当前链：C-REQ-101') -and (($human -join "`n") -match '已完成：REQ-101')) '人类可读 status 输出正常且列出已完成项'
    Set-Queue $fx @('REQ-103','REQ-104','REQ-105','REQ-106')
    $r=Run-Chain $fx @('advance')
    Check ($r.action -eq 'start' -and $r.sameSession -eq $false -and $r.current -eq 'REQ-103' -and $r.title -match '^米库追番｜开发 REQ-103 · ') '换链时要求新会话，不继承不相干上下文'
    $state=(Get-Content -Raw -Encoding utf8 (Join-Path $fx.State 'state.json') | ConvertFrom-Json -AsHashtable)
    Check (@($state.history).Count -eq 1 -and @($state.history[0].members) -contains 'REQ-101' -and @($state.history[0].done) -contains 'REQ-102') '已结束链写入本地历史'

    # Reordered queue must stop unless explicitly replanned.
    $fx2=Write-Fixture 'reorder' $requirements '{}'
    Set-Queue $fx2 @('REQ-101','REQ-102','REQ-103','REQ-104','REQ-105','REQ-106')
    [void](Run-Chain $fx2 @('next'))
    Set-Queue $fx2 @('REQ-102','REQ-101','REQ-103','REQ-104','REQ-105','REQ-106')
    $r=Run-Chain $fx2 @('advance')
    Check ($r.action -eq 'blocked' -and $r.reason -match '^queue-reordered') '队首被插入/换序时默认停链'
    $r=Run-Chain $fx2 @('advance','-Replan')
    Check ($r.action -eq 'start' -and $r.current -eq 'REQ-102' -and $r.sameSession -eq $false) '显式 -Replan 后按新队首重开链'
    $state=(Get-Content -Raw -Encoding utf8 (Join-Path $fx2.State 'state.json') | ConvertFrom-Json -AsHashtable)
    Check (@($state.history).Count -eq 1 -and @($state.history[0].done).Count -eq 0) '当前项仍在队列时 -Replan 不把它补记为完成'

    # No write mode.
    $fx3=Write-Fixture 'nowrite' $requirements '{}'
    Set-Queue $fx3 @('REQ-101','REQ-102','REQ-103','REQ-104','REQ-105','REQ-106')
    $r=Run-Chain $fx3 @('next','-NoWrite')
    Check ($r.action -eq 'start' -and !(Test-Path -LiteralPath $fx3.State)) 'NoWrite 只返回动作，不创建状态目录或文件'

    # Recompute while the current item remains head: members, scope, title and prompt must be persisted.
    $headReq=@'
## REQ-111 下载速度
对比内置 qB 与外部下载器的速度与带宽。

## REQ-112 下载复核
复核下载器 qB 的速度与带宽；与 REQ-111 对照。

## REQ-113 安装向导
安装向导、自启和版本升级。
'@
    $fxu=Write-Fixture 'head-update' $headReq '{}'
    Set-Queue $fxu @('REQ-111','REQ-112','REQ-113')
    $r=Run-Chain $fxu @('next')
    Check ($r.action -eq 'start' -and (@($r.members) -join ',') -eq 'REQ-111,REQ-112') '队首链初始包含 REQ-111、REQ-112'
    Set-Requirements $fxu @'
## REQ-111 下载速度
对比内置 qB 与外部下载器的速度与带宽。

## REQ-112 新番表季度显示
新番表季度、排期和封面加载。

## REQ-113 安装向导
安装向导、自启和版本升级。
'@
    $r=Run-Chain $fxu @('next')
    $state=(Get-Content -Raw -Encoding utf8 (Join-Path $fxu.State 'state.json') | ConvertFrom-Json -AsHashtable)
    $nextMd=Get-Content -Raw -Encoding utf8 (Join-Path $fxu.State 'next.md')
    $planOnDisk=Get-Content -Raw -Encoding utf8 (Join-Path $fxu.State 'plan.json') | ConvertFrom-Json -AsHashtable
    Check ($r.action -eq 'continue' -and $r.current -eq 'REQ-111' -and (@($r.members) -join ',') -eq 'REQ-111' -and (@($state.active.members) -join ',') -eq 'REQ-111' -and ($state.active.title -match '^米库追番｜开发 REQ-111 · ') -and ($nextMd -notmatch 'REQ-112') -and (@($planOnDisk.chains)[0].members -join ',') -eq 'REQ-111') '队首仍活动但分链变化时刷新并持久化成员、标题和提示'
    Set-Queue $fxu @('REQ-112','REQ-113')
    $r=Run-Chain $fxu @('advance')
    $state=(Get-Content -Raw -Encoding utf8 (Join-Path $fxu.State 'state.json') | ConvertFrom-Json -AsHashtable)
    Check ($r.action -eq 'start' -and $r.sameSession -eq $false -and $r.current -eq 'REQ-112' -and @($state.history).Count -eq 1 -and (@($state.history[0].members) -join ',') -eq 'REQ-111' -and (@($state.history[0].done) -join ',') -eq 'REQ-111') '重算后的旧链完成后另开新链，不沿用旧成员'

    # Once the current item leaves the queue, later-member reorder, multiple removals or a paused middle member must stop.
    $chainReq=@'
## REQ-121 下载速度
对比内置 qB 与外部下载器的速度与带宽。

## REQ-122 下载复核
复核下载器 qB 的速度与带宽；与 REQ-121 对照。

## REQ-123 下载对比二
对比 qB 下载速度与带宽，复核 REQ-122。

## REQ-124 新番表季度显示
新番表季度、排期和封面加载。
'@
    $fxr=Write-Fixture 'chain-reorder' $chainReq '{}'
    Set-Queue $fxr @('REQ-121','REQ-122','REQ-123','REQ-124')
    $plan=Run-Chain $fxr @('plan','-NoWrite')
    Check ((@($plan.chains)[0].members -join ',') -eq 'REQ-121,REQ-122,REQ-123') '三节点测试链覆盖 121→122→123'
    [void](Run-Chain $fxr @('next'))
    Set-Queue $fxr @('REQ-123','REQ-122','REQ-124')
    $r=Run-Chain $fxr @('advance')
    $state=(Get-Content -Raw -Encoding utf8 (Join-Path $fxr.State 'state.json') | ConvertFrom-Json -AsHashtable)
    Check ($r.action -eq 'blocked' -and $r.reason -match '^queue-reordered:expected:REQ-122;head:REQ-123' -and $state.active.current -eq 'REQ-121' -and @($state.active.done).Count -eq 0) '完成后剩余成员换序默认阻塞且不记完成'
    $r=Run-Chain $fxr @('advance','-Replan')
    $state=(Get-Content -Raw -Encoding utf8 (Join-Path $fxr.State 'state.json') | ConvertFrom-Json -AsHashtable)
    Check ($r.action -eq 'start' -and $r.sameSession -eq $false -and $r.current -eq 'REQ-123' -and (@($state.history[-1].members) -join ',') -eq 'REQ-121,REQ-122,REQ-123' -and (@($state.history[-1].done) -join ',') -eq 'REQ-121') '确认换序后只记已完成当前项，不补记其他成员'

    $fxDrop=Write-Fixture 'chain-drop' $chainReq '{}'
    Set-Queue $fxDrop @('REQ-121','REQ-122','REQ-123','REQ-124')
    [void](Run-Chain $fxDrop @('next'))
    Set-Queue $fxDrop @('REQ-123','REQ-124')
    $r=Run-Chain $fxDrop @('advance')
    $state=(Get-Content -Raw -Encoding utf8 (Join-Path $fxDrop.State 'state.json') | ConvertFrom-Json -AsHashtable)
    Check ($r.action -eq 'blocked' -and $r.reason -match '^chain-member-missing:REQ-122$' -and $state.active.current -eq 'REQ-121' -and @($state.active.done).Count -eq 0) '多名成员同时离队时阻塞且不跳项'
    $r=Run-Chain $fxDrop @('advance','-Replan')
    $state=(Get-Content -Raw -Encoding utf8 (Join-Path $fxDrop.State 'state.json') | ConvertFrom-Json -AsHashtable)
    Check ($r.action -eq 'start' -and $r.current -eq 'REQ-123' -and (@($state.history[-1].done) -join ',') -eq 'REQ-121' -and (@($state.history[-1].done) -notcontains 'REQ-122')) '-Replan 确认缺失成员后不补记未完成项'

    $fxMidPause=Write-Fixture 'chain-midpaused' $chainReq '{}'
    Set-Queue $fxMidPause @('REQ-121','REQ-122','REQ-123','REQ-124')
    [void](Run-Chain $fxMidPause @('next'))
    Set-Queue $fxMidPause @('REQ-123','REQ-124') @('REQ-122')
    $r=Run-Chain $fxMidPause @('advance')
    Check ($r.action -eq 'blocked' -and $r.reason -match '^chain-member-paused:REQ-122$') '中间成员转暂停时阻塞'

    $fxCurrentPause=Write-Fixture 'current-paused' $chainReq '{}'
    Set-Queue $fxCurrentPause @('REQ-121','REQ-122')
    [void](Run-Chain $fxCurrentPause @('next'))
    Set-Queue $fxCurrentPause @('REQ-122') @('REQ-121')
    $r=Run-Chain $fxCurrentPause @('advance')
    Check ($r.action -eq 'blocked' -and $r.reason -eq 'current-paused') '当前项被暂停时阻塞'

    $fxEnd=Write-Fixture 'chain-end' $chainReq '{}'
    Set-Queue $fxEnd @('REQ-121','REQ-122')
    [void](Run-Chain $fxEnd @('next'))
    Set-Queue $fxEnd @('REQ-122')
    $rContinue=Run-Chain $fxEnd @('advance')
    Set-Queue $fxEnd @()
    $rComplete=Run-Chain $fxEnd @('advance')
    $state=(Get-Content -Raw -Encoding utf8 (Join-Path $fxEnd.State 'state.json') | ConvertFrom-Json -AsHashtable)
    Check ($rContinue.action -eq 'continue' -and $rContinue.current -eq 'REQ-122' -and $rComplete.action -eq 'complete' -and $null -eq $state.active -and @($state.history).Count -eq 1 -and (@($state.history[0].done) -join ',') -eq 'REQ-121,REQ-122') '链尾完成且队列耗尽时关闭链并保留历史'

    # Hard dependencies: order conflict, paused blocker, cycle.
    $depReq=@'
## REQ-201 前置顺序冲突
依赖 REQ-202 完成后才能做。

## REQ-202 被依赖项
普通需求。

## REQ-203 被暂停阻塞
依赖 REQ-204 完成后才能做。

## REQ-204 暂停项
普通需求。

## REQ-301 环 A
依赖 REQ-302 完成后才能做。

## REQ-302 环 B
依赖 REQ-301 完成后才能做。
'@
    $fx4=Write-Fixture 'deps' $depReq '{}'
    Set-Queue $fx4 @('REQ-201','REQ-202','REQ-203') @('REQ-204')
    $plan=Run-Chain $fx4 @('plan','-NoWrite')
    Check (@($plan.conflicts.Keys) -contains 'REQ-201') '顺序冲突被识别'
    Check (@($plan.blocked.Keys) -contains 'REQ-203') '暂停前置被识别'
    $r=Run-Chain $fx4 @('next','-NoWrite')
    Check ($r.action -eq 'blocked' -and $r.reason -match 'head-not-ready:after:REQ-202') '队首有后续依赖时阻止推进'
    Set-Queue $fx4 @('REQ-301','REQ-302')
    $plan=Run-Chain $fx4 @('plan','-NoWrite')
    Check (@($plan.errors).Count -gt 0 -and (@($plan.errors) -join ' ') -match 'dependency-cycle') '依赖环被识别'
    $r=Run-Chain $fx4 @('next','-NoWrite')
    Check ($r.action -eq 'blocked' -and $r.reason -match 'plan-error') '存在依赖环时阻止推进'

    # An unqueued prerequisite is not evidence of completion; only an earlier queued item is ready.
    $depReq2=@'
## REQ-501 前置未排队
依赖 REQ-502 完成后才能做。

## REQ-502 台账存在但未排队
普通需求。

## REQ-503 前置未知
依赖 REQ-599 完成后才能做。

## REQ-504 依赖已在队列前
依赖 REQ-505 完成后才能做。

## REQ-505 前置项
普通需求。
'@
    $fx5=Write-Fixture 'dep-unqueued' $depReq2 '{}'
    Set-Queue $fx5 @('REQ-501')
    $plan=Run-Chain $fx5 @('plan','-NoWrite')
    Check (@($plan.unverifiedDeps.Keys) -contains 'REQ-501') '台账存在但未排队的前置被识别为无法确认'
    $r=Run-Chain $fx5 @('next','-NoWrite')
    Check ($r.action -eq 'blocked' -and $r.reason -match '^head-not-ready:unverified:REQ-502$') '未排队前置阻止队首推进'

    $fx6=Write-Fixture 'dep-unknown' $depReq2 '{}'
    Set-Queue $fx6 @('REQ-503')
    $plan=Run-Chain $fx6 @('plan','-NoWrite')
    Check (@($plan.missingDeps.Keys) -contains 'REQ-503') '不存在的前置被识别为未知依赖'
    $r=Run-Chain $fx6 @('next','-NoWrite')
    Check ($r.action -eq 'blocked' -and $r.reason -match '^head-not-ready:unknown:REQ-599$') '未知前置阻止队首推进'

    $fx7=Write-Fixture 'dep-satisfied' $depReq2 '{}'
    Set-Queue $fx7 @('REQ-505','REQ-504')
    $r=Run-Chain $fx7 @('next','-NoWrite')
    Check ($r.action -eq 'start' -and $r.current -eq 'REQ-505' -and $r.reason -eq '新需求链，由新会话开始') '前置在队列更前面视为已满足'

    # Completion evidence: a prerequisite leaving the queue after its turn satisfies dependents; external confirmations are explicit.
    $prereqReq=@'
## REQ-701 前置项
普通前置需求。

## REQ-702 依赖后续
依赖 REQ-701 完成后才能做。
'@
    $fx8=Write-Fixture 'dep-complete' $prereqReq '{}'
    Set-Queue $fx8 @('REQ-701','REQ-702')
    $r=Run-Chain $fx8 @('next')
    Check ($r.action -eq 'start' -and $r.current -eq 'REQ-701' -and (@($r.members) -join ',') -eq 'REQ-701,REQ-702') '显式依赖链从 701 启动'
    Set-Queue $fx8 @('REQ-702')
    $r=Run-Chain $fx8 @('advance')
    Check ($r.action -eq 'continue' -and $r.current -eq 'REQ-702' -and (@($r.done) -contains 'REQ-701') -and ($r.title -match 'REQ-701、REQ-702') -and @($r.plan.unverifiedDeps.Keys).Count -eq 0) '前置完成离队后依赖项继续，不误报未排队'
    $r=Run-Chain $fx8 @('next')
    Check ($r.action -eq 'continue' -and $r.current -eq 'REQ-702' -and @($r.plan.unverifiedDeps.Keys).Count -eq 0) '完成证据在后续 next 中保持有效'

    $fx9=Write-Fixture 'dep-confirm' $prereqReq '{}'
    Set-Queue $fx9 @('REQ-702')
    $failed=$false; $errorText=''
    try{ [void](Run-Chain $fx9 @('confirm','-CompletedReq','REQ-702','-Note','仍排队')) }catch{ $failed=$true; $errorText=$_.Exception.Message }
    Check ($failed -and $errorText -match '不能确认仍在队列或暂停中的需求') 'confirm 拒绝仍在队列的需求'
    $r=Run-Chain $fx9 @('confirm','-CompletedReq','REQ-701','-Note','历史 PR 已合并')
    Check ($r.action -eq 'confirm' -and (@($r.confirmed) -contains 'REQ-701')) '人工确认记录写入本机完成证据'
    $r=Run-Chain $fx9 @('next','-NoWrite')
    Check ($r.action -eq 'start' -and $r.current -eq 'REQ-702' -and @($r.plan.unverifiedDeps.Keys).Count -eq 0) '本机确认后未排队前置放行队首'
    Set-Queue $fx9 @('REQ-702','REQ-701')
    $r=Run-Chain $fx9 @('next','-NoWrite')
    Check ($r.action -eq 'blocked' -and $r.reason -match '^head-not-ready:after:REQ-701$') '已确认前置若重新排到依赖项后面仍阻塞'
    Set-Queue $fx9 @('REQ-702') @('REQ-701')
    $r=Run-Chain $fx9 @('next','-NoWrite')
    Check ($r.action -eq 'blocked' -and $r.reason -match '^head-not-ready:paused:REQ-701$') '已确认前置若重新暂停仍阻塞'
    $failed=$false; $errorText=''
    try{ [void](Run-Chain $fx9 @('confirm','-CompletedReq','REQ-701','-Note','暂停中')) }catch{ $failed=$true; $errorText=$_.Exception.Message }
    Check ($failed -and $errorText -match '不能确认仍在队列或暂停中的需求') 'confirm 拒绝暂停中的需求'
    $failed=$false; $errorText=''
    try{ [void](Run-Chain $fx9 @('confirm','-CompletedReq','REQ-999','-Note','未知')) }catch{ $failed=$true; $errorText=$_.Exception.Message }
    Check ($failed -and $errorText -match '不能确认台账中不存在的需求') 'confirm 拒绝台账不存在的需求'

    $fx10=Write-Fixture 'dep-confirm-nowrite' $prereqReq '{}'
    Set-Queue $fx10 @('REQ-702')
    $r=Run-Chain $fx10 @('confirm','-CompletedReq','REQ-701','-Note','preview','-NoWrite')
    Check ($r.action -eq 'confirm' -and !(Test-Path -LiteralPath $fx10.State)) 'confirm -NoWrite 不创建状态目录或确认文件'

    # Current repository queue smoke: all items stay in order and one or more chains.
    $real=@{ Dir=$work; Req=(Join-Path $PSScriptRoot '..\requirements.md'); Queue=(Join-Path $PSScriptRoot 'queue.json'); State=(Join-Path $work 'real-state'); Tags=(Join-Path $PSScriptRoot 'chain-tags.json') }
    $rq=Get-Content -Raw -Encoding utf8 $real.Queue | ConvertFrom-Json
    $plan=Run-Chain $real @('plan','-NoWrite')
    $all=@($plan.chains | ForEach-Object { @($_.members) }) -join ','
    Check ($all -eq (@($rq.next) -join ',')) '当前队列按原顺序完整覆盖，无重复无遗漏'
    Check (@($plan.errors).Count -eq 0) '当前队列计划无错误'
    Write-Output ("当前链：" + ((@($plan.chains) | ForEach-Object { (@($_.members) -join '→') + ' [' + $_.scope + ']' }) -join ' | '))
}finally{
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
Write-Output "自动需求链测试通过 $($script:passed) 项"
