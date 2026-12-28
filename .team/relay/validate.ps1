function Get-CodexAmbientSuggestionState {
    param([AllowNull()][string]$ConfigPath)
    if ([string]::IsNullOrWhiteSpace($ConfigPath) -or -not (Test-Path -LiteralPath $ConfigPath)) { return 'missing' }
    $text = Get-Content -LiteralPath $ConfigPath -Raw -Encoding utf8
    $section = [regex]::Match($text, '(?ms)^\s*\[desktop\]\s*(.*?)(?=^\s*\[|\z)')
    if (-not $section.Success) { return 'unset' }
    $body = $section.Groups[1].Value
    if ($body -match '(?m)^\s*ambient-suggestions-enabled\s*=\s*false\s*(?:#.*)?$') { return 'disabled' }
    if ($body -match '(?m)^\s*ambient-suggestions-enabled\s*=\s*true\s*(?:#.*)?$') { return 'enabled' }
    return 'unset'
}

function Assert-AmbientSuggestionsDisabled {
    param([AllowNull()][string]$ConfigPath)
    $state = Get-CodexAmbientSuggestionState -ConfigPath $ConfigPath
    if ($state -eq 'enabled') {
        throw 'Codex ambient suggestions 仍开启：将 ~/.codex/config.toml 的 [desktop] ambient-suggestions-enabled 设为 false，并重启 Codex。'
    }
    return $state
}

function Assert-RelayState($Queue, $Device, $LocalMain, $RemoteMain, $AutomationFiles, $Tasks, $Watchers, $Account, $Peer, $Snapshot, $Refs) {
    if ($Device -notin 'pc-a','pc-b' -or $Queue.last_device -notin 'pc-a','pc-b') { throw '设备标识缺失或无效' }
    if (!$LocalMain -or $LocalMain -ne $RemoteMain) { throw 'main 未同步' }
    if ($Queue.status -ne 'ready' -or $null -eq $Queue.legacy -or $null -eq $Queue.next) { throw '队列损坏' }
    if ($Account -and $Peer -and $Account.Trim() -eq $Peer.Trim()) { throw '两台设备账号相同或掩码冲突' }
    if ($Tasks -or $Watchers) { throw '发现旧计划任务或守护进程' }
    foreach ($file in $AutomationFiles) {
        $body = Get-Content -LiteralPath $file -Raw
        if ($body -match '米库追番|miku-bangumi|MikuBangumi|夜间 GPT' -and
            ($body -cnotmatch '(?m)^status\s*=\s*"PAUSED"\s*$' -or $body -match '(?m)^status\s*=\s*"ACTIVE"')) {
            throw '米库自动化未确认暂停'
        }
    }
    foreach ($req in $Queue.next) {
        if ($req -notmatch '^REQ-\d{3,}$' -or $req -in $Queue.paused -or $req -in 'REQ-015','REQ-028') { throw '队列含未批准项' }
    }
    $items = if ($null -ne $Snapshot) { $Snapshot } else { $Queue.legacy }
    if ($null -ne $Snapshot) {
        if ($Snapshot.status -notin 'active','blocked','handoff' -or !$Snapshot.next_item -or
            $Snapshot.last_device -notin 'pc-a','pc-b' -or $Snapshot.base -ne $RemoteMain) { throw '接力快照不完整或基线变化' }
    }
    foreach ($item in $items) {
        if ($item.pr -notmatch '^[1-9]\d*$' -or !$item.branch -or $item.branch -eq 'main' -or
            $item.current_head -notmatch '^[a-f0-9]{40}$' -or $Refs[$item.branch] -ne $item.current_head) { throw 'PR 分支缺失或 head 漂移' }
    }
}

# 路由只解析规范队首。GitHub merged 和在途唯一性由调用者先核对。
function Get-RelayRoute($Queue, $Routing, $Agent, $Snapshot) {
    if ($Routing.defaultOwner -isnot [string] -or $Routing.defaultOwner -cne 'any' -or
        $Routing.parallelWriters -isnot [bool] -or $Routing.parallelWriters -or
        @($Routing.psobject.Properties).Count -ne 4 -or
        @($Routing.assistants.psobject.Properties).Count -ne 2 -or
        $Routing.assistants.ui -isnot [string] -or $Routing.assistants.ui -cne 'minimax' -or
        $Routing.assistants.code -isnot [string] -or $Routing.assistants.code -cne 'dsh' -or
        @($Routing.apps.psobject.Properties).Count -ne 3) { throw '路由策略无效' }
    foreach ($id in 'codex','minimax','dsh') {
        if ($Routing.apps.$id -isnot [string] -or !$Routing.apps.$id.Trim() -or $Routing.apps.$id -match 'gemini') { throw '入口无效' }
    }
    if ($Agent -and $Agent -cnotin 'codex','minimax','dsh') { throw '路由策略无效' }
    if ($Queue.legacy -isnot [array] -or $Queue.next -isnot [array] -or $Queue.paused -isnot [array]) { throw '队列类型错误' }
    $seen = @{}
    foreach ($item in $Queue.legacy) {
        $key = "REQ-$($item.req)"
        if ($item.branch -cnotmatch '^pc-[ab]-(codex|minimax|dsh)-' -or $item.req -notmatch '^[0-9]{3,}$' -or
            $seen[$key] -or $key -in $Queue.paused) { throw '旧项冲突' }
        $seen[$key] = $true
    }
    foreach ($key in $Queue.next) {
        if ($key -isnot [string] -or $key -cnotmatch '^REQ-[0-9]{3,}$' -or $seen[$key] -or $key -in $Queue.paused) { throw '队列冲突' }
        $seen[$key] = $true
    }
    $owner = $null
    if ($Queue.legacy.Count) {
        $first = $Queue.legacy[0]
        $req = "REQ-$($first.req)"
        if ($Snapshot -and ($Snapshot.pr -ne $first.pr -or $Snapshot.branch -cne $first.branch)) { throw '在途与旧队首不符' }
        [void]($first.branch -cmatch '^pc-[ab]-(codex|minimax|dsh)-')
        $owner = $Matches[1]
    } elseif ($Queue.next.Count) {
        $req = $Queue.next[0]
        if ($Snapshot) {
            if ($Snapshot.branch -cnotmatch "^pc-[ab]-(codex|minimax|dsh)-$([regex]::Escape($req.ToLowerInvariant()))$") { throw '在途与队首不符' }
            $owner = $Matches[1]
        }
    } else {
        if ($Snapshot -or $Agent) { throw '空队列不能接单' }
        return 'EMPTY'
    }
    if ($owner) {
        $route = "$req owner=$owner app=$($Routing.apps.$owner)"
        if ($Agent -and $Agent -cne $owner) { throw "停止，不能跳项。$route" }
        return $route
    }
    if ($Agent) { return "$req owner=$Agent app=$($Routing.apps.$Agent)" }
    return "$req owner=any"
}
