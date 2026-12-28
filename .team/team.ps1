#requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateSet('status','switch','review','check','finish')][string]$Action='status',
    [ValidateSet('codex','dsh','minimax')][string]$As,
    [ValidateSet('codex','dsh','minimax')][string]$To,
    [int]$Generation,
    [ValidatePattern('^[a-z][a-z0-9-]{0,47}$')][string]$Task,
    [string]$Note
)
$ErrorActionPreference='Stop'
$teamRoot=$PSScriptRoot
try{
    $repoRoot=Split-Path -Parent $PSScriptRoot
    $commonDir=@(& git --no-pager -C $repoRoot rev-parse --path-format=absolute --git-common-dir 2>$null)
    if($LASTEXITCODE -eq 0 -and $commonDir.Count -gt 0){
        $mainRoot=Split-Path -Parent ([string]$commonDir[-1]).Trim()
        if(Test-Path -LiteralPath (Join-Path $mainRoot '.team')){$teamRoot=Join-Path $mainRoot '.team'}
    }
}catch{}
$control=Join-Path $teamRoot 'control.json'
$lock=[IO.File]::Open("$control.lock",'OpenOrCreate','ReadWrite','None')
try{
    $state=Get-Content -LiteralPath $control -Raw -Encoding utf8|ConvertFrom-Json -AsHashtable
    function Save-TeamState {
        $staged="$control.$([guid]::NewGuid()).tmp"
        [IO.File]::WriteAllText($staged,($state|ConvertTo-Json -Depth 10))
        [IO.File]::Move($staged,$control,$true)
    }
    if($Action -eq 'status'){ $state|ConvertTo-Json -Depth 10;return }
    if(!$As -or $As -ne $state.lead -or $Generation -ne $state.generation){throw '主控或代次已变更，请先读取 status'}
    if($Action -eq 'switch' -and $To -ne 'codex'){throw '仅允许交还 Codex 主控'}
    if($Action -ne 'switch' -and $As -ne 'codex'){throw '辅助端不能接单'}
    if($Action -eq 'check'){Write-Output "OK $As $Generation";return}
    if($Action -eq 'switch'){
        if(!$To -or $As -eq $To -or !$Note){throw '请指定另一位主控和交接说明'}
        $state.lead=$To;$state.generation++;$state.last=$Note
        Save-TeamState
        Write-Output "Lead $To generation $($state.generation)"
        return
    }
    if(!$Task){throw '需要任务编号'}
    $deliver=Join-Path $teamRoot 'handoff'
    [IO.Directory]::CreateDirectory($deliver)|Out-Null
    if($Action -eq 'finish'){
        if(!$Note -or !$state.runs.Contains($Task)){throw '缺少已执行任务或验收结果'}
        $state.runs[$Task].decision=$Note
        $state.last=$Note;Save-TeamState;return
    }
    throw '旧审查入口已停用，按 .team/relay/pilot.md 使用隔离审查'
}finally{$lock.Dispose()}
