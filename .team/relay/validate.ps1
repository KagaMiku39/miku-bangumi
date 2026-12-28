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
        if ($req -notmatch '^REQ-\d{3,}$' -or $req -in $Queue.paused -or $req -in 'REQ-015','REQ-028','REQ-037') { throw '队列含未批准项' }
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
