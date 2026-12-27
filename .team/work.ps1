#requires -Version 7.0
<#
.SYNOPSIS
管理米库追番的任务分支与 Git worktree，供三端和两台电脑同时开发使用。

.DESCRIPTION
规范主工作树始终留在 main。每个任务创建独立的分支和 worktree，提交后推送该分支并通过 GitHub PR 合入 main。
此脚本不暂存或提交工作区里的业务改动，不还原或删除任何改动，也不会强制推送或改写历史；
`sync -Agent/-Task` 在分支分叉时会执行 `git merge --no-edit origin/main` 生成合并提交。
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [ValidateSet('status', 'init', 'new', 'publish', 'sync')]
    [string]$Action = 'status',

    [ValidateSet('codex', 'dsh', 'minimax')]
    [string]$Agent,

    [ValidatePattern('^[a-z0-9][a-z0-9-]{1,47}$')]
    [string]$Task,

    [ValidatePattern('^[a-z][a-z0-9-]{1,15}$')]
    [string]$MachineId
)

$ErrorActionPreference = 'Stop'
$PoolRelative = '.agents/worktrees'

function Resolve-CanonicalRoot {
    $scriptCheckout = Split-Path -Parent $PSScriptRoot
    $oldPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $commonLines = @(& git --no-pager -C $scriptCheckout rev-parse --path-format=absolute --git-common-dir 2>$null)
        $code = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $oldPreference
    }
    if ($code -ne 0 -or $commonLines.Count -eq 0 -or [string]::IsNullOrWhiteSpace([string]$commonLines[-1])) {
        throw "无法定位规范 Git 仓库：$scriptCheckout（请从仓库或任务 worktree 内运行脚本）。"
    }
    $commonDir = [IO.Path]::GetFullPath(([string]$commonLines[-1]).Trim())
    $root = Split-Path -Parent $commonDir
    if (-not (Test-Path -LiteralPath (Join-Path $root '.git'))) {
        throw "Git common dir 不在预期位置：$commonDir（未找到规范仓库根）。"
    }
    return $root
}

$RepoRoot = Resolve-CanonicalRoot

function Invoke-Git {
    param(
        [Parameter(Mandatory)][string]$Directory,
        [Parameter(Mandatory)][string[]]$Arguments,
        [switch]$AllowFail
    )

    $oldPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $output = @(& git --no-pager -C $Directory @Arguments 2>&1)
        $code = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $oldPreference
    }
    $lines = @($output | ForEach-Object { [string]$_ })
    if ($code -ne 0 -and -not $AllowFail) {
        $text = ($lines -join "`n").Trim()
        throw "git $($Arguments -join ' ') 失败（exit $code）`n$text"
    }
    [pscustomobject]@{ Code = $code; Lines = $lines; Text = ($lines -join "`n").Trim() }
}

function Get-MachineId {
    $result = Invoke-Git -Directory $RepoRoot -Arguments @('config', '--local', '--get', 'miku.machineId') -AllowFail
    $value = $result.Text
    if ($result.Code -ne 0 -or [string]::IsNullOrWhiteSpace($value)) {
        throw "尚未设置设备标识。请先运行：pwsh -NoProfile -File .\.team\work.ps1 init -MachineId pc-a（第二台电脑用 pc-b 或其他唯一标识）"
    }
    if ($value -notmatch '^[a-z][a-z0-9-]{1,15}$') {
        throw "设备标识格式无效：$value（必须是小写字母开头的 2–16 位字母/数字/连字符）"
    }
    return $value
}

function Ensure-ValidTaskArgs {
    if ([string]::IsNullOrWhiteSpace($Agent) -or [string]::IsNullOrWhiteSpace($Task)) {
        throw '此操作需要 -Agent（codex/dsh/minimax）和 -Task（如 req-030 或 workspace-01）。'
    }
}

function Get-TaskName {
    param([string]$Machine, [string]$AgentName, [string]$TaskName)
    $name = "$Machine-$AgentName-$TaskName"
    if ($name.Length -gt 80) { throw "任务分支名过长（$($name.Length) 字符）：$name" }
    return $name
}

function Get-TaskPath {
    param([string]$Name)
    return (Join-Path (Join-Path $RepoRoot $PoolRelative) $Name)
}

function Get-ChangeCount {
    param([string]$Directory)
    $status = Invoke-Git -Directory $Directory -Arguments @('status', '--porcelain', '--untracked-files=normal')
    return @($status.Lines | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }).Count
}

function Ensure-Clean {
    param([string]$Directory, [string]$Label)
    $count = Get-ChangeCount -Directory $Directory
    if ($count -gt 0) {
        throw "$Label 有 $count 项未提交/未跟踪变更。请先在自己负责的工作树中审阅并提交；不要清理或还原他人改动。"
    }
}

function Get-Branch {
    param([string]$Directory)
    $result = Invoke-Git -Directory $Directory -Arguments @('symbolic-ref', '--quiet', '--short', 'HEAD') -AllowFail
    if ($result.Code -ne 0) { return '(detached)' }
    return $result.Text
}

function Get-AheadBehind {
    param([string]$Directory)
    $result = Invoke-Git -Directory $Directory -Arguments @('rev-list', '--left-right', '--count', 'origin/main...HEAD') -AllowFail
    if ($result.Code -ne 0) { return $null }
    $parts = $result.Text -split '\s+'
    if ($parts.Count -lt 2) { return $null }
    [pscustomobject]@{ Behind = [int]$parts[0]; Ahead = [int]$parts[1] }
}

function Assert-OriginMain {
    $result = Invoke-Git -Directory $RepoRoot -Arguments @('rev-parse', '--verify', '--quiet', 'origin/main^{commit}') -AllowFail
    if ($result.Code -ne 0 -or [string]::IsNullOrWhiteSpace($result.Text)) {
        throw '缺少 origin/main 提交。请检查 git remote -v、git fetch origin 以及远端默认分支；任务分支只能从 origin/main 创建。'
    }
}

function Sync-Main {
    Invoke-Git -Directory $RepoRoot -Arguments @('fetch', '--prune', 'origin') | Out-Null
    Assert-OriginMain
    $branch = Get-Branch -Directory $RepoRoot
    if ($branch -ne 'main') {
        throw "规范主工作树当前在 '$branch'，必须先由维护者切回 main；脚本不会自动切分支。"
    }
    Ensure-Clean -Directory $RepoRoot -Label '规范主工作树'
    $merge = Invoke-Git -Directory $RepoRoot -Arguments @('merge', '--ff-only', 'origin/main') -AllowFail
    if ($merge.Code -ne 0) {
        throw "规范主工作树的 main 与 origin/main 已分叉或无法快进。未修改任何文件。请先审阅 git status 和 git log --oneline --left-right origin/main...HEAD，再由维护者处理。`n$($merge.Text)"
    }
    return $merge
}

function Show-Status {
    Write-Host "仓库：$RepoRoot"
    $machine = Invoke-Git -Directory $RepoRoot -Arguments @('config', '--local', '--get', 'miku.machineId') -AllowFail
    if ([string]::IsNullOrWhiteSpace($machine.Text)) {
        Write-Host '设备标识：未设置（运行 .team\work.ps1 init -MachineId <id>）'
    }
    else {
        Write-Host "设备标识：$($machine.Text)"
    }
    Write-Host ''

    $raw = Invoke-Git -Directory $RepoRoot -Arguments @('worktree', 'list', '--porcelain')
    $current = $null
    $entries = @()
    foreach ($line in $raw.Lines) {
        if ([string]::IsNullOrWhiteSpace($line)) {
            if ($null -ne $current) { $entries += $current; $current = $null }
            continue
        }
        if ($line -match '^worktree (.+)$') {
            if ($null -ne $current) { $entries += $current }
            $current = [ordered]@{ Path = $Matches[1]; Branch = '(detached)'; Head = '' }
        }
        elseif ($line -match '^HEAD (.+)$' -and $null -ne $current) { $current.Head = $Matches[1] }
        elseif ($line -match '^branch refs/heads/(.+)$' -and $null -ne $current) { $current.Branch = $Matches[1] }
    }
    if ($null -ne $current) { $entries += $current }

    foreach ($entry in $entries) {
        $path = $entry.Path
        $exists = Test-Path -LiteralPath $path -PathType Container
        if (-not $exists) {
            Write-Host ("[{0}] {1}  (目录不存在)" -f $entry.Branch, $path)
            continue
        }
        $changes = Get-ChangeCount -Directory $path
        $changeText = if ($changes -eq 0) { '干净' } else { "$changes 项变更" }
        $ab = Get-AheadBehind -Directory $path
        $syncText = if ($null -eq $ab) { '无 origin/main 比较基线' } else { "领先 $($ab.Ahead)，落后 $($ab.Behind)" }
        $fullPath = [IO.Path]::GetFullPath($path)
        $poolRoot = [IO.Path]::GetFullPath((Join-Path $RepoRoot $PoolRelative)).TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
        $managed = ($fullPath.Length -gt ($poolRoot.Length + 1)) -and
            $fullPath.StartsWith($poolRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)
        $kind = if ($managed) { '任务 worktree' } else { '主工作树' }
        Write-Host ("[{0}] {1}  ({2}；{3}；{4} {5})" -f $entry.Branch, $path, $kind, $changeText, $syncText, $entry.Head.Substring(0, [Math]::Min(7, $entry.Head.Length)))
    }
    Write-Host ''
    Write-Host '“领先/落后”以本地缓存的 origin/main 为基线；先运行 sync 获取最新远端。'
}

switch ($Action) {
    'status' {
        Show-Status
        break
    }
    'init' {
        if ([string]::IsNullOrWhiteSpace($MachineId)) { throw 'init 需要 -MachineId，例如 -MachineId pc-a。' }
        $existing = Invoke-Git -Directory $RepoRoot -Arguments @('config', '--local', '--get', 'miku.machineId') -AllowFail
        if ($existing.Code -eq 0 -and $existing.Text -and $existing.Text -ne $MachineId) {
            throw "本机已登记设备标识 '$($existing.Text)'，拒绝自动覆盖为 '$MachineId'。"
        }
        Invoke-Git -Directory $RepoRoot -Arguments @('config', '--local', 'miku.machineId', $MachineId) | Out-Null
        foreach ($pair in @(
                @('core.longpaths', 'true'),
                @('core.quotepath', 'false'),
                @('fetch.prune', 'true'),
                @('pull.ff', 'only'),
                @('push.autoSetupRemote', 'true'),
                @('rerere.enabled', 'true'),
                @('merge.conflictStyle', 'zdiff3')
            )) {
            Invoke-Git -Directory $RepoRoot -Arguments @('config', '--local', $pair[0], $pair[1]) | Out-Null
        }
        $pool = Join-Path $RepoRoot $PoolRelative
        if (-not (Test-Path -LiteralPath $pool)) { New-Item -ItemType Directory -Force -Path $pool | Out-Null }
        $poolIgnore = Join-Path $pool '.gitignore'
        if (-not (Test-Path -LiteralPath $poolIgnore)) { [IO.File]::WriteAllText($poolIgnore, "*`n") }
        Write-Host "已设置本机设备标识：$MachineId"
        Write-Host "Worktree 池：$pool"
        Write-Host '未修改 Git 身份；如需提交，请设置本仓库的 user.name / user.email。'
        break
    }
    'new' {
        Ensure-ValidTaskArgs
        $machine = Get-MachineId
        $branch = Get-Branch -Directory $RepoRoot
        if ($branch -ne 'main') { throw "规范主工作树当前在 '$branch'，请先由维护者切回 main 再创建任务。" }
        Sync-Main | Out-Null
        $mainAb = Get-AheadBehind -Directory $RepoRoot
        if ($null -ne $mainAb -and $mainAb.Ahead -gt 0) {
            Write-Host "提示：规范主工作树的 main 有 $($mainAb.Ahead) 个尚未推送到 origin/main 的提交；新任务仍从 origin/main 创建。"
        }

        $name = Get-TaskName -Machine $machine -AgentName $Agent -TaskName $Task
        $path = Get-TaskPath -Name $name
        $localBranch = Invoke-Git -Directory $RepoRoot -Arguments @('show-ref', '--verify', '--quiet', "refs/heads/$name") -AllowFail
        if ($localBranch.Code -eq 0) { throw "本地分支已存在：$name。不要复用或覆盖已有任务分支。" }
        $remoteBranch = Invoke-Git -Directory $RepoRoot -Arguments @('show-ref', '--verify', '--quiet', "refs/remotes/origin/$name") -AllowFail
        if ($remoteBranch.Code -eq 0) { throw "远端已存在同名分支：origin/$name。请更换任务编号，或由该分支负责人继续处理。" }
        if (Test-Path -LiteralPath $path) { throw "Worktree 目录已存在：$path。请检查后再处理，脚本不会覆盖目录。" }

        $pool = Join-Path $RepoRoot $PoolRelative
        if (-not (Test-Path -LiteralPath $pool)) { New-Item -ItemType Directory -Force -Path $pool | Out-Null }
        $poolIgnore = Join-Path $pool '.gitignore'
        if (-not (Test-Path -LiteralPath $poolIgnore)) { [IO.File]::WriteAllText($poolIgnore, "*`n") }

        Invoke-Git -Directory $RepoRoot -Arguments @('worktree', 'add', '--no-track', '-b', $name, $path, 'origin/main') | Out-Null
        $base = Invoke-Git -Directory $path -Arguments @('rev-parse', '--short', 'HEAD')
        Write-Host "已创建任务 worktree：$name"
        Write-Host "  分支：$name"
        Write-Host "  路径：$path"
        Write-Host "  基线：origin/main @ $($base.Text)（未跟踪 origin/main）"
        Write-Host ''
        Write-Host '下一步：'
        Write-Host "  - 只在这个 worktree 里修改、测试和提交；规范主工作树保持在 main。"
        Write-Host "  - DSH：调用 enter_worktree -Name $name（或在上面的目录新建会话）。"
        Write-Host "  - Codex / MiniMax：把命令工作目录设为上面的路径；不要复制第二份仓库。"
        Write-Host "  - 提交后运行：pwsh -NoProfile -File .\.team\work.ps1 publish -Agent $Agent -Task $Task"
        break
    }
    'publish' {
        Ensure-ValidTaskArgs
        $machine = Get-MachineId
        $name = Get-TaskName -Machine $machine -AgentName $Agent -TaskName $Task
        $path = Get-TaskPath -Name $name
        if (-not (Test-Path -LiteralPath $path -PathType Container)) { throw "找不到任务 worktree：$path" }
        $branch = Get-Branch -Directory $path
        if ($branch -ne $name) { throw "任务 worktree 当前分支是 '$branch'，不是约定的 '$name'；拒绝推送。" }
        Ensure-Clean -Directory $path -Label "任务 worktree $name"

        Invoke-Git -Directory $RepoRoot -Arguments @('fetch', '--prune', 'origin') | Out-Null
        Assert-OriginMain
        $ab = Get-AheadBehind -Directory $path
        if ($null -eq $ab -or $ab.Ahead -le 0) {
            throw "分支 $name 还没有领先 origin/main 的提交，无需推送。请先在任务 worktree 提交明确路径的改动。"
        }
        if ($ab.Behind -gt 0) {
            Write-Host "提示：当前分支落后 origin/main $($ab.Behind) 个提交；建议先运行 sync -Agent $Agent -Task $Task 再发布，以减少 PR 冲突。"
        }

        Invoke-Git -Directory $path -Arguments @('push', '--set-upstream', 'origin', "refs/heads/$($name):refs/heads/$($name)") | Out-Null
        $remote = Invoke-Git -Directory $RepoRoot -Arguments @('remote', 'get-url', 'origin')
        $web = $null
        $remoteUrl = $remote.Text.Trim().TrimEnd('/')
        if ($remoteUrl.EndsWith('.git', [StringComparison]::OrdinalIgnoreCase)) {
            $remoteUrl = $remoteUrl.Substring(0, $remoteUrl.Length - 4)
        }
        if ($remoteUrl -match '^git@github\.com:(.+)$') {
            $web = "https://github.com/$($Matches[1])"
        }
        elseif ($remoteUrl -match '^(?:https://github\.com/|ssh://git@github\.com/)(.+)$') {
            $web = "https://github.com/$($Matches[1])"
        }
        if ($web) {
            Write-Host "已推送分支：origin/$name（$($ab.Ahead) 个提交）"
            Write-Host ('打开链接创建 PR：{0}/compare/main...{1}?expand=1' -f $web, $name)
        }
        else {
            Write-Host "已推送分支：origin/$name（$($ab.Ahead) 个提交）"
            Write-Host "远端不是可识别的 GitHub HTTPS 地址；请在 GitHub 的 Pull requests 页面从 $name 创建 PR。"
        }
        break
    }
    'sync' {
        if ([string]::IsNullOrWhiteSpace($Agent) -and [string]::IsNullOrWhiteSpace($Task)) {
            $merge = Sync-Main
            $head = Invoke-Git -Directory $RepoRoot -Arguments @('rev-parse', '--short', 'HEAD')
            Write-Host "规范主工作树已同步 origin/main：$($head.Text)"
            if ($merge.Text -match 'Already up to date') { Write-Host '本来就已是最新。' }
            break
        }
        Ensure-ValidTaskArgs
        $machine = Get-MachineId
        $name = Get-TaskName -Machine $machine -AgentName $Agent -TaskName $Task
        $path = Get-TaskPath -Name $name
        if (-not (Test-Path -LiteralPath $path -PathType Container)) { throw "找不到任务 worktree：$path" }
        $branch = Get-Branch -Directory $path
        if ($branch -ne $name) { throw "任务 worktree 当前分支是 '$branch'，不是约定的 '$name'；拒绝同步。" }
        Ensure-Clean -Directory $path -Label "任务 worktree $name"
        Invoke-Git -Directory $RepoRoot -Arguments @('fetch', '--prune', 'origin') | Out-Null
        Assert-OriginMain
        $merge = Invoke-Git -Directory $path -Arguments @('merge', '--no-edit', 'origin/main') -AllowFail
        if ($merge.Code -ne 0) {
            throw "把 origin/main 合入 $name 时失败，可能发生了冲突。脚本没有丢弃任何一侧改动。`n$($merge.Text)`n请在该任务 worktree 中解决冲突后 git add <明确路径> && git commit，再重新运行 publish。"
        }
        Write-Host "任务分支 $name 已同步 origin/main。"
        break
    }
}
