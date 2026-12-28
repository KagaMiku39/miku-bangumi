#requires -Version 7.0
<#
自动需求链规划与推进（REQ-040 补充）。

只读 .team/requirements.md 与 .team/relay/queue.json，按相邻关系的
DAG/就绪语义计算需求链；本机状态只放在 .team/chains/（git 忽略），
不写队列、不提交、不合并、不启动无人值守会话。
#>
[CmdletBinding()]
param(
    [ValidateSet('plan','next','advance','status','confirm')]
    [string]$Action='status',
    [string]$QueuePath,
    [string]$RequirementsPath,
    [string]$TagsPath,
    [string]$StateDir,
    [string]$PromptPath,
    [switch]$Json,
    [switch]$NoWrite,
    [switch]$Replan,
    [string[]]$CompletedReq,
    [string]$Note
)
$ErrorActionPreference='Stop'

function Get-RepoRoot {
    try {
        $common=@(& git -C $PSScriptRoot rev-parse --path-format=absolute --git-common-dir 2>$null)
        if($LASTEXITCODE -eq 0 -and $common.Count -gt 0 -and $common[-1]){
            return Split-Path -Parent ([IO.Path]::GetFullPath($common[-1].Trim()))
        }
    }catch{}
    return (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
}
function Read-Text($path) {
    if(!(Test-Path -LiteralPath $path -PathType Leaf)){ throw "找不到文件：$path" }
    Get-Content -LiteralPath $path -Raw -Encoding utf8
}
function Write-Text($path,$text) {
    $dir=Split-Path -Parent $path
    if($dir){ [void][IO.Directory]::CreateDirectory($dir) }
    $tmp="$path.$([guid]::NewGuid().ToString('N')).tmp"
    try{
        [IO.File]::WriteAllText($tmp,$text,[Text.UTF8Encoding]::new($false))
        [IO.File]::Move($tmp,$path,$true)
    }finally{
        if(Test-Path -LiteralPath $tmp){ Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue }
    }
}
function Read-Json($path) {
    Read-Text $path | ConvertFrom-Json -AsHashtable
}
function Get-Requirements($path) {
    $text=Read-Text $path
    $out=[ordered]@{}
    $rx=[regex]::new('(?ms)^## (REQ-\d{3,})[^\r\n]*\r?\n(.*?)(?=^## |\z)')
    foreach($m in $rx.Matches($text)){
        $id=$m.Groups[1].Value
        $heading=($m.Value -split "`r?`n",2)[0]
        $title=($heading -replace '^##\s+REQ-\d+\s*','').Trim()
        $out[$id]=[ordered]@{ id=$id; title=$title; body=$m.Groups[2].Value.Trim() }
    }
    return $out
}
function Get-Grams($text,$n=2) {
    $s=[regex]::Replace($text,'REQ-\d+|G\d+:\d[\d,–-]*|D\d+:\d[\d,–-]*|M:\d[\d,–-]*|[0-9a-f]{7,40}',' ')
    $s=$s.ToLowerInvariant()
    $g=@{}
    foreach($m in [regex]::Matches($s,'[a-z0-9]+|[\u4e00-\u9fff]+')){
        $tok=$m.Value
        if($tok -match '^[a-z0-9]+$'){
            if($tok.Length -ge 2){ $g[$tok]=1+[int]$g[$tok] }
        }else{
            for($i=0;$i+$n -le $tok.Length;$i++){
                $k=$tok.Substring($i,$n)
                $g[$k]=1+[int]$g[$k]
            }
        }
    }
    return $g
}
function Get-Cosine($a,$b) {
    $ga=Get-Grams $a; $gb=Get-Grams $b
    $dot=0.0; $na=0.0; $nb=0.0
    foreach($k in $ga.Keys){ $v=[double]$ga[$k]; $na+=$v*$v; if($gb.ContainsKey($k)){ $dot+=$v*[double]$gb[$k] } }
    foreach($k in $gb.Keys){ $v=[double]$gb[$k]; $nb+=$v*$v }
    if($na -le 0 -or $nb -le 0){ return 0.0 }
    return $dot/[Math]::Sqrt($na*$nb)
}
function Get-TagSet($text,$defs) {
    $lower=$text.ToLowerInvariant()
    $set=[System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach($tag in $defs.tags.Keys){
        foreach($kw in @($defs.tags[$tag])){
            if($lower.Contains(([string]$kw).ToLowerInvariant())){ [void]$set.Add([string]$tag); break }
        }
    }
    return $set
}
function Get-Deps($id,$body) {
    $deps=[System.Collections.Generic.List[string]]::new()
    foreach($pattern in @('(?:依赖|前置|必须先完成|需先完成|等待)\s*[：:]?\s*(REQ-\d{3,})','(REQ-\d{3,})\s*(?:完成后|合并后|交付后)')){
        foreach($m in [regex]::Matches($body,$pattern)){
            $v=$m.Groups[1].Value
            if($v -ne $id -and !$deps.Contains($v)){ $deps.Add($v) }
        }
    }
    return $deps.ToArray()
}
function Get-Context($requirements,$queue,$defs) {
    $queued=@($queue.next)
    $paused=@($queue.paused)
    $entries=[ordered]@{}
    foreach($id in $queued){
        if(!$requirements.Contains($id)){
            $entries[$id]=[ordered]@{ id=$id; title=$id; body=''; tags=@(); dependsOn=@() }
            continue
        }
        $r=$requirements[$id]
        $lead=$r.title+' '+$r.body.Substring(0,[Math]::Min($r.body.Length,[int]$defs.leadLength))
        $tags=@(Get-TagSet $lead $defs | Sort-Object)
        $entries[$id]=[ordered]@{ id=$id; title=$r.title; body=$r.body; lead=$lead; tags=$tags; dependsOn=@(Get-Deps $id $r.body) }
    }
    foreach($id in $paused){
        if(!$requirements.Contains($id)){ continue }
        $r=$requirements[$id]
        $lead=$r.title+' '+$r.body.Substring(0,[Math]::Min($r.body.Length,[int]$defs.leadLength))
        if(!$entries.Contains($id)){ $entries[$id]=[ordered]@{ id=$id; title=$r.title; body=$r.body; lead=$lead; tags=@(Get-TagSet $lead $defs | Sort-Object); dependsOn=@(Get-Deps $id $r.body) } }
    }
    [pscustomobject]@{ Queued=$queued; Paused=$paused; Entries=$entries }
}
function Compare-Adjacent($a,$b,$defs) {
    $refWindow=[int]$defs.refWindow
    $aWin=$a.body.Substring(0,[Math]::Min($a.body.Length,$refWindow))
    $bWin=$b.body.Substring(0,[Math]::Min($b.body.Length,$refWindow))
    $refs=($bWin.Contains($a.id,[StringComparison]::Ordinal)) -or ($aWin.Contains($b.id,[StringComparison]::Ordinal))
    $shared=@($a.tags | Where-Object { $b.tags -contains $_ })
    $specific=@($shared | Where-Object { @($defs.specificTags) -contains $_ })
    $cos=[Math]::Round((Get-Cosine $a.body $b.body),3)
    $linked=$false; $reason=@()
    if($refs){ $linked=$true; $reason+='reference' }
    if($specific.Count -gt 0){ $linked=$true; $reason+=('shared-specific:'+($specific -join ',')) }
    if($shared -contains 'search'){ $linked=$true; $reason+='shared-search' }
    if($cos -ge [double]$defs.cosineThreshold){ $linked=$true; $reason+=('cosine:'+$cos) }
    [pscustomobject]@{ Linked=$linked; Reason=($reason -join '; '); Shared=$shared; Specific=$specific; Cosine=$cos; Refs=$refs }
}
function Get-Scope($members,$ctx,$defs) {
    $members=@($members)
    if($members.Count -le 1){
        $id=$members[0]
        $title=if($ctx.Entries.Contains($id)){ $ctx.Entries[$id].title }else{ $id }
        if($title.Length -gt 24){ return $title.Substring(0,23)+'…' }
        return $title
    }
    $shared=$null
    foreach($id in $members){
        if(!$ctx.Entries.Contains($id)){ continue }
        $set=[System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        foreach($t in @($ctx.Entries[$id].tags)){ [void]$set.Add([string]$t) }
        if($null -eq $shared){ $shared=$set }else{ $shared.IntersectWith($set) }
    }
    $picked=@()
    if($null -ne $shared){
        foreach($t in @($defs.scopeOrder)){
            if($shared.Contains([string]$t)){ $picked+=[string]$t }
            if($picked.Count -ge 2){ break }
        }
    }
    if($picked.Count -eq 0){
        $first=$members[0]
        $title=if($ctx.Entries.Contains($first)){ $ctx.Entries[$first].title }else{ $first }
        if($title.Length -gt 24){ $title=$title.Substring(0,23)+'…' }
        return $title
    }
    $labels=@()
    foreach($t in $picked){ if($defs.scopeLabels.ContainsKey($t)){ $labels+=[string]$defs.scopeLabels[$t] } }
    return ($labels -join '与')
}
function Get-DependencyState($ctx,$queue,$requirements,$completed=@()) {
    $queued=@($queue.next)
    $paused=@($queue.paused)
    $index=@{}; for($i=0;$i -lt $queued.Count;$i++){ $index[$queued[$i]]=$i }
    $blocked=@{}; $conflicts=@{}; $missing=@{}; $unverified=@{}; $deps=@{}
    foreach($id in $queued){
        $deps[$id]=@()
        if(!$ctx.Entries.Contains($id)){ continue }
        $list=@($ctx.Entries[$id].dependsOn)
        $deps[$id]=$list
        foreach($d in $list){
            if($paused -contains $d){ $blocked[$id]+=@("paused:$d") }
            elseif($index.ContainsKey($d)){
                if($index[$d] -gt $index[$id]){ $conflicts[$id]+=@("after:$d") }
            }elseif(!($completed -contains $d)){
                if(!$requirements.Contains($d)){ $missing[$id]+=@("unknown:$d") }
                else { $unverified[$id]+=@("unverified:$d") }
            }
        }
    }
    # Cycle detection over queued dependency edges.
    $state=@{}; $cycles=[System.Collections.Generic.List[string]]::new()
    function Visit($n,$path){
        if($state[$n] -eq 1){ $cycles.Add((($path+$n) -join '->')); return }
        if($state[$n] -eq 2){ return }
        $state[$n]=1
        foreach($d in @($deps[$n])){ if($index.ContainsKey($d)){ Visit $d ($path+$n) } }
        $state[$n]=2
    }
    foreach($id in $queued){ if($state[$id] -ne 2){ Visit $id @() } }
    [pscustomobject]@{ Blocked=$blocked; Conflicts=$conflicts; Missing=$missing; Unverified=$unverified; Cycles=$cycles; Deps=$deps }
}
function New-Plan($queuePath,$requirementsPath,$tagsPath,$completed=@()) {
    $queue=Read-Json $queuePath
    $requirements=Get-Requirements $requirementsPath
    $defs=Read-Json $tagsPath
    if($queue.next -isnot [array] -or $queue.paused -isnot [array]){ throw '队列结构无效：next/paused 应为数组' }
    $ctx=Get-Context $requirements $queue $defs
    $depState=Get-DependencyState $ctx $queue $requirements $completed
    $chains=[System.Collections.Generic.List[object]]::new()
    $current=$null
    foreach($id in @($queue.next)){
        $entry=if($ctx.Entries.Contains($id)){ $ctx.Entries[$id] }else{ [pscustomobject]@{ id=$id; title=$id; body=''; tags=@(); dependsOn=@() } }
        if($null -eq $current){
            $current=[ordered]@{ id="C-$id"; members=@($id); links=@(); scope=''; warnings=@() }
        }else{
            $prevId=$current.members[-1]
            $prev=if($ctx.Entries.Contains($prevId)){ $ctx.Entries[$prevId] }else{ $entry }
            $cmp=Compare-Adjacent $prev $entry $defs
            if($cmp.Linked){
                $current.members+=@($id)
                $current.links+=@([ordered]@{ from=$prevId; to=$id; reason=$cmp.Reason; cosine=$cmp.Cosine; sharedTags=@($cmp.Shared) })
            }else{
                $chains.Add($current)
                $current=[ordered]@{ id="C-$id"; members=@($id); links=@(); scope=''; warnings=@() }
            }
        }
    }
    if($null -ne $current){ $chains.Add($current) }
    foreach($chain in $chains){
        $chain.scope=Get-Scope $chain.members $ctx $defs
        foreach($id in @($chain.members)){
            if($depState.Blocked.ContainsKey($id)){ $chain.warnings+=@("REQ '$id' 被暂停前置阻塞：$($depState.Blocked[$id] -join ',')") }
            if($depState.Conflicts.ContainsKey($id)){ $chain.warnings+=@("REQ '$id' 的前置在队列更后面：$($depState.Conflicts[$id] -join ',')") }
            if($depState.Missing.ContainsKey($id)){ $chain.warnings+=@("REQ '$id' 引用了未知依赖：$($depState.Missing[$id] -join ',')") }
            if($depState.Unverified.ContainsKey($id)){ $chain.warnings+=@("REQ '$id' 的前置不在队列，无法确认已完成：$($depState.Unverified[$id] -join ',')") }
        }
    }
    $errors=@()
    foreach($c in @($depState.Cycles)){ $errors+="dependency-cycle:$c" }
    $reqOut=[ordered]@{}
    foreach($id in @($queue.next)+@($queue.paused)){
        if(!$ctx.Entries.Contains($id)){ continue }
        $e=$ctx.Entries[$id]
        $reqOut[$id]=[ordered]@{ id=$id; title=$e.title; tags=@($e.tags); dependsOn=@($e.dependsOn); status=if($queue.next -contains $id){ 'queued' }else{ 'paused' } }
    }
    $hash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes((Read-Text $queuePath)+(Read-Text $requirementsPath)+(Read-Text $tagsPath))))
    [ordered]@{
        version=1
        generatedAt=(Get-Date).ToString('o')
        sourceHash=$hash
        head=if(@($queue.next).Count -gt 0){ @($queue.next)[0] }else{ $null }
        queue=@($queue.next)
        paused=@($queue.paused)
        chains=@($chains)
        requirements=$reqOut
        blocked=$depState.Blocked
        conflicts=$depState.Conflicts
        missingDeps=$depState.Missing
        unverifiedDeps=$depState.Unverified
        errors=$errors
    }
}
function New-Title($done,$current,$scope) {
    $ids=@()
    foreach($id in @($done)+@($current)){ if($id -and ($ids -notcontains $id)){ $ids+=$id } }
    if($ids.Count -eq 0){ return '' }
    "米库追番｜开发 $($ids -join '、') · $scope"
}
function New-State {
    [ordered]@{ version=1; active=$null; history=@(); updatedAt=(Get-Date).ToString('o') }
}
function Read-State($path) {
    if(!(Test-Path -LiteralPath $path -PathType Leaf)){ return New-State }
    try{ $s=Read-Json $path }catch{ throw "链状态文件损坏：$path（$($_.Exception.Message)）" }
    if($null -eq $s -or $s.version -ne 1){ throw "链状态版本无效：$path" }
    if($null -eq $s.history){ $s.history=@() }
    return $s
}
function Read-Confirmations($path) {
    if(!(Test-Path -LiteralPath $path -PathType Leaf)){ return [ordered]@{ version=1; items=@(); updatedAt=$null } }
    try{ $c=Read-Json $path }catch{ throw "完成确认文件损坏：$path（$($_.Exception.Message)）" }
    if($null -eq $c -or $c.version -ne 1 -or $null -eq $c.items){ throw "完成确认文件无效：$path" }
    foreach($item in @($c.items)){
        if($null -eq $item -or !$item.id){ throw "完成确认项无效：$path" }
    }
    return $c
}
function Get-CompletionIds($state,$confirmations,$queue) {
    $ids=@()
    if($state.active){
        foreach($id in @($state.active.done)){ if($id -and ($ids -notcontains [string]$id)){ $ids+=[string]$id } }
        $cur=[string]$state.active.current
        if($cur -and (@($queue.next) -notcontains $cur) -and (@($queue.paused) -notcontains $cur) -and ($ids -notcontains $cur)){ $ids+=$cur }
    }
    foreach($h in @($state.history)){
        foreach($id in @($h.done)){ if($id -and ($ids -notcontains [string]$id)){ $ids+=[string]$id } }
    }
    foreach($item in @($confirmations.items)){ if($item.id -and ($ids -notcontains [string]$item.id)){ $ids+=[string]$item.id } }
    return $ids
}
function Get-ChainOfHead($plan,$head) {
    if($head){
        foreach($c in @($plan.chains)){
            if(@($c.members) -contains $head){ return $c }
        }
    }
    return $null
}
function Get-HeadBlock($plan,$head) {
    if(!$head){ return $null }
    if($plan.blocked.ContainsKey($head)){ return 'head-not-ready:'+((@($plan.blocked[$head])) -join ',') }
    if($plan.conflicts.ContainsKey($head)){ return 'head-not-ready:'+((@($plan.conflicts[$head])) -join ',') }
    if($plan.missingDeps.ContainsKey($head)){ return 'head-not-ready:'+((@($plan.missingDeps[$head])) -join ',') }
    if($plan.unverifiedDeps.ContainsKey($head)){ return 'head-not-ready:'+((@($plan.unverifiedDeps[$head])) -join ',') }
    return $null
}
function Get-ChainMembersWithDone($done,$planMembers) {
    $out=@()
    foreach($id in @($done)+@($planMembers)){
        if($id -and ($out -notcontains $id)){ $out+=$id }
    }
    return $out
}
function Get-Action($plan,$state,$replan=$false) {
    $queued=@($plan.queue)
    $paused=@($plan.paused)
    $head=if($queued.Count -gt 0){ $queued[0] }else{ $null }
    $now=(Get-Date).ToString('o')
    if(@($plan.errors).Count -gt 0){
        return [ordered]@{ action='blocked'; sameSession=$false; changed=$false; current=if($state.active){$state.active.current}else{$head}; title=if($state.active){$state.active.title}else{''}; reason=('plan-error:'+(@($plan.errors) -join ',')); plan=$plan; state=$state }
    }
    $headBlock=Get-HeadBlock $plan $head
    if($headBlock){
        return [ordered]@{ action='blocked'; sameSession=$false; changed=$false; current=if($state.active){$state.active.current}else{$head}; title=if($state.active){$state.active.title}else{''}; reason=$headBlock; plan=$plan; state=$state }
    }
    if($null -eq $state.active){
        if(!$head){ return [ordered]@{ action='empty'; sameSession=$false; changed=$false; current=$null; title=''; reason='队列空'; plan=$plan; state=$state } }
        $c=Get-ChainOfHead $plan $head
        $members=if($c){ @($c.members) }else{ @($head) }
        $scope=if($c){ $c.scope }else{ $head }
        $state.active=[ordered]@{ id=if($c){$c.id}else{"C-$head"}; members=$members; done=@(); current=$head; scope=$scope; title=(New-Title @() $head $scope); openedAt=$now; updatedAt=$now }
        return [ordered]@{ action='start'; sameSession=$false; changed=$true; current=$head; title=$state.active.title; reason='新需求链，由新会话开始'; plan=$plan; state=$state }
    }
    $active=$state.active
    $current=[string]$active.current
    $members=@($active.members)
    $done=@($active.done)
    if($current -and ($queued -notcontains $current)){
        if($paused -contains $current){
            return [ordered]@{ action='blocked'; sameSession=$false; changed=$false; current=$current; title=$active.title; reason='current-paused'; plan=$plan; state=$state }
        }
        if($done -notcontains $current){ $done+=$current }
        $pending=@($members | Where-Object { $_ -ne $current -and $done -notcontains $_ })
        $pausedPending=@($pending | Where-Object { $paused -contains $_ })
        $missingPending=@($pending | Where-Object { $queued -notcontains $_ -and $paused -notcontains $_ })
        $reorderReason=$null
        if($pausedPending.Count -gt 0){
            $reorderReason='chain-member-paused:'+($pausedPending -join ',')
        }elseif($missingPending.Count -gt 0){
            $reorderReason='chain-member-missing:'+($missingPending -join ',')
        }elseif($head -and ($done -contains $head)){
            $reorderReason="queue-reordered:head-already-done:$head"
        }elseif($pending.Count -gt 0 -and $head -ne $pending[0]){
            $got=if($head){$head}else{'(empty)'}
            $reorderReason="queue-reordered:expected:$($pending[0]);head:$got"
        }elseif($pending.Count -gt 0){
            $c=Get-ChainOfHead $plan $head
            $planMembers=if($c){ @($c.members) }else{ @() }
            if((@($planMembers) -join ',') -ne (@($pending) -join ',')){
                $reorderReason="chain-changed:expected:$($pending -join '->');plan:$($planMembers -join '->')"
            }else{
                $newMembers=@(Get-ChainMembersWithDone $done $planMembers)
                $scope=if($active.scope){[string]$active.scope}else{[string]$c.scope}
                $title=New-Title $done $head $scope
                $active.members=$newMembers
                $active.done=$done
                $active.current=$head
                $active.scope=$scope
                $active.title=$title
                return [ordered]@{ action='continue'; sameSession=$true; changed=$true; advanced=$true; current=$head; title=$title; reason='当前节点已完成，自动推进到同链下一需求'; plan=$plan; state=$state }
            }
        }
        if($reorderReason -and !$replan){
            return [ordered]@{ action='blocked'; sameSession=$false; changed=$false; current=$current; title=$active.title; reason=$reorderReason; plan=$plan; state=$state }
        }
        $closed=$active.Clone()
        $closed.done=$done
        $closed.closedAt=$now
        $closed.closedReason=if($reorderReason){'replaced'}else{'chain-complete'}
        $state.history=@($state.history)+@($closed)
        $state.active=$null
        if(!$head){
            return [ordered]@{ action='complete'; sameSession=$false; changed=$true; current=$current; title=$active.title; reason='需求链完成，队列空'; plan=$plan; state=$state; completedTitle=(New-Title $done '' $active.scope) }
        }
        # Fall through to open a new chain for the current head below.
    }elseif($current -and ($queued -contains $current)){
        if($head -ne $current){
            if($replan){
                $closed=$active.Clone(); $closed.closedAt=$now; $closed.closedReason='replaced'; $state.history=@($state.history)+@($closed); $state.active=$null
            }else{
                return [ordered]@{ action='blocked'; sameSession=$false; changed=$false; current=$current; title=$active.title; reason="queue-reordered:当前 $current 不是队首 $head，需先核对；可加 -Replan"; plan=$plan; state=$state }
            }
        }else{
            $c=Get-ChainOfHead $plan $head
            if($c){
                $newMembers=@(Get-ChainMembersWithDone $done @($c.members))
                $newScope=[string]$c.scope
                $newTitle=New-Title $done $current $newScope
                $changedHere=((@($active.members) -join ',') -ne ($newMembers -join ',')) -or ([string]$active.scope -ne $newScope) -or ([string]$active.title -ne $newTitle)
                if($changedHere){
                    $active.members=$newMembers
                    $active.scope=$newScope
                    $active.title=$newTitle
                }
                return [ordered]@{ action='continue'; sameSession=$true; changed=$changedHere; advanced=$false; current=$current; title=$newTitle; reason='当前需求仍在队首，可继续当前链会话'; plan=$plan; state=$state }
            }
        }
    }
    # No active chain (or replaced): open a new chain for the current head.
    if(!$head){ return [ordered]@{ action='empty'; sameSession=$false; changed=$false; current=$null; title=''; reason='队列空'; plan=$plan; state=$state } }
    $c=Get-ChainOfHead $plan $head
    $members=if($c){ @($c.members) }else{ @($head) }
    $scope=if($c){ $c.scope }else{ $head }
    $state.active=[ordered]@{ id=if($c){$c.id}else{"C-$head"}; members=$members; done=@(); current=$head; scope=$scope; title=(New-Title @() $head $scope); openedAt=$now; updatedAt=$now }
    return [ordered]@{ action='start'; sameSession=$false; changed=$true; current=$head; title=$state.active.title; reason='上一链完成，按新会话开始新链'; plan=$plan; state=$state }
}
function Get-Prompt($result,$plan) {
    $title=$result.title
    $current=$result.current
    $action=$result.action
    $c=Get-ChainOfHead $plan $current
    $members=if($result.state.active){ @($result.state.active.members) }elseif($c){ @($c.members) }else{ @() }
    $lines=@('# 自动需求链','',"会话标题：$title","当前需求：$current","动作：$action（sameSession=$($result.sameSession)）","链成员：$($members -join ' → ')","说明：$($result.reason)",'')
    if($action -in 'start','continue'){
        $lines+=@(
            '执行规则：',
            '- 只处理队列头对应的当前需求；先按 AGENTS/NEXT 做预检，再按 `.team/relay/README.md` 走独立 worktree、PR 和台账。',
            '- 只接队首、不跳项；不自动提交、不自动合并、不自动切换主控；阻塞时停链。',
            '- 当前需求合并并同步 main 后运行 `pwsh -NoProfile -File .team/relay/chain.ps1 advance`。',
            '- 若返回 continue（sameSession=true），在同一会话继续下一需求并把标题追加为新编号；若返回 start（sameSession=false），为新链另开会话。',
            '- 本工具只更新本机 `.team/chains/` 状态，不写 `.team/relay/queue.json`。'
        )
    }elseif($action -eq 'blocked'){
        $lines+='链被阻塞：先解决上述原因或运行 `chain.ps1 plan` 核对；不要跳项。'
        if($result.reason -match 'unverified:'){
            $lines+='若前置确已完成并有合并/PR等证据但已不在队列，人工核对后可运行 `pwsh -NoProfile -File .team/relay/chain.ps1 confirm -CompletedReq REQ-xxx -Note "核对依据"` 记录本机完成证据；不要用台账存在代替完成证据。'
        }
    }elseif($action -in 'complete','empty'){
        $lines+='本链已结束；不要在已完成的会话里接新链，请为新队首另开会话并运行 `chain.ps1 next`。'
    }
    return ($lines -join "`n")+"`n"
}
function Write-HumanPlan($plan) {
    if($plan.head){ Write-Output "自动需求链计划（队首 $($plan.head)）" }else{ Write-Output '自动需求链计划（队列空）' }
    foreach($c in @($plan.chains)){
        Write-Output ("{0}  {1}  范围：{2}" -f $c.id,(@($c.members) -join ' → '),$c.scope)
        foreach($l in @($c.links)){ Write-Output ("  {0} → {1}  {2}" -f $l.from,$l.to,$l.reason) }
        foreach($w in @($c.warnings)){ Write-Output "  WARN $w" }
    }
    foreach($e in @($plan.errors)){ Write-Output "  ERROR $e" }
    $paused=@($plan.paused)
    if($paused.Count){ Write-Output ("暂停：$($paused -join '、')") }
}
function Write-HumanResult($result) {
    Write-Output ("动作：{0}  sameSession={1}" -f $result.action,$result.sameSession)
    if($result.title){ Write-Output "会话标题：$($result.title)" }
    if($result.current){ Write-Output "当前需求：$($result.current)" }
    if($result.reason){ Write-Output "说明：$($result.reason)" }
    if($result.state.active){
        $doneText=if(@($result.state.active.done).Count){ @($result.state.active.done) -join '、' }else{ '无' }
        Write-Output ("链：{0}  已完成：{1}" -f (@($result.state.active.members) -join ' → '),$doneText)
    }
}

$root=Get-RepoRoot
if(!$QueuePath){ $QueuePath=Join-Path $root '.team\relay\queue.json' }
if(!$RequirementsPath){ $RequirementsPath=Join-Path $root '.team\requirements.md' }
if(!$TagsPath){ $TagsPath=Join-Path $root '.team\relay\chain-tags.json' }
if(!$StateDir){ $StateDir=Join-Path $root '.team\chains' }
if(!$PromptPath){ $PromptPath=Join-Path $StateDir 'next.md' }
$QueuePath=[IO.Path]::GetFullPath($QueuePath)
$RequirementsPath=[IO.Path]::GetFullPath($RequirementsPath)
$TagsPath=[IO.Path]::GetFullPath($TagsPath)
$StateDir=[IO.Path]::GetFullPath($StateDir)
$PromptPath=[IO.Path]::GetFullPath($PromptPath)
$planPath=Join-Path $StateDir 'plan.json'
$statePath=Join-Path $StateDir 'state.json'
$confirmationsPath=Join-Path $StateDir 'confirmations.json'

if($Action -eq 'confirm'){
    $ids=@()
    foreach($raw in @($CompletedReq)){
        foreach($part in ([string]$raw -split '[,\s]+')){
            $id=$part.Trim()
            if($id -and ($ids -notcontains $id)){ $ids+=$id }
        }
    }
    if($ids.Count -eq 0){ throw 'confirm 需要 -CompletedReq REQ-xxx（可多个，逗号或空格分隔）' }
    $queue=Read-Json $QueuePath
    $requirements=Get-Requirements $RequirementsPath
    $unknown=@(); $stillActive=@()
    foreach($id in $ids){
        if(!$requirements.Contains($id)){ $unknown+=$id; continue }
        if((@($queue.next) -contains $id) -or (@($queue.paused) -contains $id)){ $stillActive+=$id }
    }
    if($unknown.Count -gt 0){ throw "不能确认台账中不存在的需求：$($unknown -join '、')" }
    if($stillActive.Count -gt 0){ throw "不能确认仍在队列或暂停中的需求：$($stillActive -join '、')" }
    $lock=$null
    if(!$NoWrite){
        [void][IO.Directory]::CreateDirectory($StateDir)
        $lock=[IO.File]::Open((Join-Path $StateDir '.lock'),'OpenOrCreate','ReadWrite','None')
    }
    try{
        $conf=Read-Confirmations $confirmationsPath
        $now=(Get-Date).ToString('o')
        $updated=@()
        foreach($item in @($conf.items)){
            if($ids -contains [string]$item.id){ $updated+=[ordered]@{ id=[string]$item.id; confirmedAt=$now; note=[string]$Note } }
            else{ $updated+=$item }
        }
        foreach($id in $ids){
            if(@($updated | Where-Object { [string]$_.id -eq $id }).Count -eq 0){ $updated+=[ordered]@{ id=$id; confirmedAt=$now; note=[string]$Note } }
        }
        $conf.items=@($updated)
        $conf.updatedAt=$now
        if(!$NoWrite){ Write-Text $confirmationsPath (($conf|ConvertTo-Json -Depth 12)+"`n") }
        if($Json){
            [ordered]@{ action='confirm'; confirmed=@($ids); note=[string]$Note; noWrite=[bool]$NoWrite; updatedAt=$now }|ConvertTo-Json -Depth 8
        }else{
            $verb=if($NoWrite){'将记录（未写入）'}else{'已记录'}
            Write-Output ("{0}本机完成证据：{1}" -f $verb,($ids -join '、'))
            if($Note){ Write-Output "核对依据：$Note" }
            Write-Output '仅用于依赖检查，不改队列、不代替当前需求合并；记录在本机 .team/chains/confirmations.json。'
        }
    }finally{ if($lock){ $lock.Dispose() } }
    return
}

if($Action -eq 'plan' -or $Action -eq 'status'){
    $queue=Read-Json $QueuePath
    $state=Read-State $statePath
    $confirmations=Read-Confirmations $confirmationsPath
    $completed=@(Get-CompletionIds $state $confirmations $queue)
    $plan=New-Plan $QueuePath $RequirementsPath $TagsPath $completed
    if($Action -eq 'plan'){
        if(!$NoWrite){ Write-Text $planPath (($plan|ConvertTo-Json -Depth 20)+"`n") }
        if($Json){ $plan|ConvertTo-Json -Depth 20 }else{ Write-HumanPlan $plan }
    }else{
        if($Json){
            [ordered]@{ plan=$plan; state=$state; queueHead=if(@($plan.queue).Count){@($plan.queue)[0]}else{$null} }|ConvertTo-Json -Depth 20
        }else{
            Write-HumanPlan $plan
            if($state.active){
                Write-Output ("当前链：{0}  当前：{1}  标题：{2}" -f $state.active.id,$state.active.current,$state.active.title)
                $doneText=if(@($state.active.done).Count){ @($state.active.done) -join '、' }else{ '无' }
                Write-Output ("已完成：{0}" -f $doneText)
            }else{ Write-Output '当前链：无（运行 next 开始当前队首的链）' }
        }
    }
    return
}

# next / advance: reconcile state; writable runs serialize with a local file lock.
# -NoWrite is a dry run and creates neither the state directory nor the lock file.
$lock=$null
if(!$NoWrite){
    [void][IO.Directory]::CreateDirectory($StateDir)
    $lock=[IO.File]::Open((Join-Path $StateDir '.lock'),'OpenOrCreate','ReadWrite','None')
}
try{
    $queue=Read-Json $QueuePath
    $state=Read-State $statePath
    $confirmations=Read-Confirmations $confirmationsPath
    $completed=@(Get-CompletionIds $state $confirmations $queue)
    $plan=New-Plan $QueuePath $RequirementsPath $TagsPath $completed
    $result=Get-Action $plan $state ([bool]$Replan)
    $prompt=Get-Prompt $result $plan
    if($result.changed){
        $result.state.updatedAt=(Get-Date).ToString('o')
        if(!$NoWrite){
            Write-Text $statePath (($result.state|ConvertTo-Json -Depth 20)+"`n")
            Write-Text $planPath (($plan|ConvertTo-Json -Depth 20)+"`n")
            Write-Text $PromptPath $prompt
        }
    }
    if($Json){
        $membersOut=@(); $doneOut=@()
        if($result.state.active){ $membersOut=@($result.state.active.members); $doneOut=@($result.state.active.done) }
        [ordered]@{ action=$result.action; sameSession=$result.sameSession; current=$result.current; title=$result.title; reason=$result.reason; members=$membersOut; done=$doneOut; prompt=$prompt; plan=$plan }|ConvertTo-Json -Depth 20
    }else{
        Write-HumanResult $result
        if($result.action -in 'start','continue','blocked'){ Write-Output ''; Write-Output $prompt }
    }
}finally{
    if($lock){ $lock.Dispose() }
}
