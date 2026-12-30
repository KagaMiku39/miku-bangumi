#requires -Version 7.0
<#
.SYNOPSIS
  用本机 MiniMax 官方 API Key 调用 MiniMax-M4 做 UI 设计/视觉审查（官方 API 兜底入口；正式 UI 审查优先 M Plan/Go Plan 订阅额度，仅其额度不足或不可用时使用本脚本）。

.DESCRIPTION
  从 %USERPROFILE%\.minimax\config.yaml 的 custom provider（baseURL 为
  https://api.minimax.cn/anthropic）读取 API Key，在内存中调用 Anthropic 兼容的
  /v1/messages，绝不打印、保存或提交 Key。仅传调用者显式提供的提示词和脱敏截图；
  不读取仓库、账号、订阅或日志。模型固定为 MiniMax-M4，不提供替代模型开关。

.EXAMPLE
  pwsh -NoProfile -File .team/relay/minimax-review.ps1 -Probe

.EXAMPLE
  pwsh -NoProfile -File .team/relay/minimax-review.ps1 `
    -Prompt "对比管理页与普通页的工具条层级、对齐、裁剪与操作语义…" `
    -ImagePath ".dsh/req046-final-normal.png,.dsh/req046-final-manage-light.png" `
    -MaxTokens 12000 | Tee-Object .dsh/minimax-review.log
#>
param(
    [string]$Prompt,
    [string[]]$ImagePath = @(),
    [int]$MaxTokens = 12000,
    [switch]$Probe,
    [switch]$Json,
    [ValidateSet('low','medium','high','max')][string]$Effort = 'high',
    [string]$ConfigPath = (Join-Path $env:USERPROFILE '.minimax\config.yaml'),
    [int]$TimeoutSeconds = 600
)
$ErrorActionPreference = 'Stop'
$ImagePath = @($ImagePath | ForEach-Object { $_ -split '[,;]' } | ForEach-Object { $_.Trim() } | Where-Object { $_.Length -gt 0 })

function Fail([string]$Message, [int]$Code = 1) {
    [Console]::Error.WriteLine("[minimax-review] $Message")
    exit $Code
}

if ($Probe) {
    if ([string]::IsNullOrWhiteSpace($Prompt)) { $Prompt = '只回复两个字母：OK' }
    if ($MaxTokens -lt 512) { $MaxTokens = 512 }
    if (-not $PSBoundParameters.ContainsKey('Effort')) { $Effort = 'low' }
}
if ([string]::IsNullOrWhiteSpace($Prompt)) { Fail '缺少 -Prompt（或使用 -Probe 做连通性检查）。' }
if (-not (Test-Path -LiteralPath $ConfigPath)) { Fail "找不到 MiniMax 配置：$ConfigPath；本脚本是官方 API 兜底入口，需要本机官方 API Key。请优先通过官方 MiniMax Code 客户端/CLI 使用 M Plan/Go Plan 额度；只有额度不足或不可用时才需本脚本。" }
if ($ImagePath.Count -gt 4) { Fail '一次最多传 4 张截图（与本地能力配置 max_attachments_count=4 一致）；请分开审查。' }

$raw = Get-Content -LiteralPath $ConfigPath -Raw -Encoding utf8
$lines = $raw -split "`r?`n"
$basePattern = '^\s*baseURL:\s*["'']?(?<url>https://api\.minimax\.cn/anthropic)/?["'']?\s*$'
$baseLine = -1
for ($i = 0; $i -lt $lines.Count; $i++) { if ($lines[$i] -match $basePattern) { $baseLine = $i; break } }
if ($baseLine -lt 0) { Fail "未在 $ConfigPath 找到官方 API 的 custom provider（baseURL: https://api.minimax.cn/anthropic）。本脚本仅支持官方 API 兜底，不能直接调用 agent.minimaxi.com/mavis 的 M Plan/Go Plan 网关；请核对 MiniMax Code 的供应商配置。" }
$base = ([regex]::Match($lines[$baseLine], $basePattern)).Groups['url'].Value
$baseIndent = ($lines[$baseLine] -replace '^(\s*).*', '$1').Length
# 只在官方 baseURL 所在的同缩进块（其 options 块）内找 apiKey，避免换行顺序变化时
# 读到后面其他 provider 的 Key 并误发到 api.minimax.cn。
$blockStart = $baseLine; $blockEnd = $baseLine
while ($blockStart -gt 0) {
    $prev = $lines[$blockStart - 1]
    if ($prev.Trim().Length -gt 0 -and ($prev -replace '^(\s*).*', '$1').Length -lt $baseIndent) { break }
    $blockStart--
}
while ($blockEnd -lt $lines.Count - 1) {
    $next = $lines[$blockEnd + 1]
    if ($next.Trim().Length -gt 0 -and ($next -replace '^(\s*).*', '$1').Length -lt $baseIndent) { break }
    $blockEnd++
}
$block = ($lines[$blockStart..$blockEnd] -join "`n")
$keyMatch = [regex]::Match($block, '(?m)^[ \t]*apiKey:\s*["'']?(?<key>[^"''\r\n]+?)["'']?\s*$')
if (-not $keyMatch.Success) { Fail '官方 MiniMax provider 的 options 块内缺少 apiKey；官方 API 兜底需要官方 API Key，请在 MiniMax Code 中配置官方 API Key。不要使用 provider.minimax 的占位 Key 直接调用订阅网关。' }
$apiKey = $keyMatch.Groups['key'].Value.Trim()
if ($apiKey.Length -lt 20 -or -not $apiKey.StartsWith('sk-')) { Fail '读到的 apiKey 形似空值或占位符（不是官方 sk- 开头的 Key）；本脚本不会改用 M Plan/Go Plan 或读取客户端订阅令牌，请先确保 M Plan/Go Plan 不可用/额度不足后再配置官方 API Key；不要打印密钥。' }

$mediaTypes = @{ '.png' = 'image/png'; '.jpg' = 'image/jpeg'; '.jpeg' = 'image/jpeg'; '.webp' = 'image/webp'; '.gif' = 'image/gif' }
$blocks = [System.Collections.Generic.List[object]]::new()
$blocks.Add([ordered]@{ type = 'text'; text = $Prompt })
$imageLabels = [System.Collections.Generic.List[string]]::new()
foreach ($path in $ImagePath) {
    if ([string]::IsNullOrWhiteSpace($path)) { continue }
    $resolved = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($path)
    if (-not (Test-Path -LiteralPath $resolved -PathType Leaf)) { Fail "截图不存在：$path" }
    $ext = [IO.Path]::GetExtension($resolved).ToLowerInvariant()
    if (-not $mediaTypes.ContainsKey($ext)) { Fail "不支持的图片类型：$path（仅 png/jpg/jpeg/webp/gif）。" }
    $info = Get-Item -LiteralPath $resolved
    if ($info.Length -gt 10485760) { Fail "图片超过 10 MiB 内联上限：$path（$($info.Length) B）；请缩小或裁切。" }
    $data = [Convert]::ToBase64String([IO.File]::ReadAllBytes($resolved))
    $blocks.Add([ordered]@{ type = 'image'; source = [ordered]@{ type = 'base64'; media_type = $mediaTypes[$ext]; data = $data } })
    $imageLabels.Add($info.Name)
}

$body = [ordered]@{
    model      = 'MiniMax-M4'
    max_tokens = $MaxTokens
    # M4 要求 adaptive thinking；不传时实测会把 max_tokens 全部耗在隐藏推理里而
    # 没有 text 输出。adaptive 下同一审查返回简洁的 thinking + text。
    thinking   = [ordered]@{ type = 'adaptive' }
    # 官方文档：M4 effort 可 low/medium/high/xhigh/max，省略默认 max。
    # 官方搭配指南建议 M4 做方案设计/提交前审查用 high（必要时 max）；
    # 本脚本默认 high；快速初筛可用 medium，max 用于复杂设计，low 仅 Probe/极简。
    output_config = [ordered]@{ effort = $Effort }
    messages   = @([ordered]@{ role = 'user'; content = $blocks.ToArray() })
} | ConvertTo-Json -Depth 12 -Compress
$headers = @{
    'Authorization'     = "Bearer $apiKey"
    'anthropic-version' = '2023-06-01'
    'content-type'      = 'application/json'
}
$uri = "$($base.TrimEnd('/'))/v1/messages"
$startedAt = [DateTime]::UtcNow
try {
    $response = Invoke-RestMethod -Method Post -Uri $uri -Headers $headers -Body ([Text.Encoding]::UTF8.GetBytes($body)) -TimeoutSec $TimeoutSeconds
} catch {
    $status = $_.Exception.Response.StatusCode.value__
    $detail = $_.ErrorDetails.Message
    if ([string]::IsNullOrWhiteSpace($detail)) { $detail = $_.Exception.Message }
    # 错误文本不得带回 Key（正常 API 错误不会回显，这里再做一层保证）。
    $detail = $detail.Replace($apiKey, '***')
    Fail "调用失败（HTTP $status）：$($detail.Substring(0, [Math]::Min(800, $detail.Length)))" 2
}
$durationMs = [int]([DateTime]::UtcNow - $startedAt).TotalMilliseconds

$text = (($response.content | Where-Object { $_.type -eq 'text' } | ForEach-Object { $_.text }) -join "`n").Trim()
$thinking = (($response.content | Where-Object { $_.type -eq 'thinking' } | ForEach-Object { $_.thinking }) -join "`n")
$usage = $response.usage
$meta = [ordered]@{
    model            = $response.model
    stop_reason      = $response.stop_reason
    input_tokens     = $usage.input_tokens
    output_tokens    = $usage.output_tokens
    cache_read_input_tokens = $usage.cache_read_input_tokens
    cache_creation_input_tokens = $usage.cache_creation_input_tokens
    endpoint         = 'https://api.minimax.cn/anthropic/v1/messages'
    config           = $ConfigPath
    images           = @($imageLabels)
    thinking_chars   = $thinking.Length
    effort           = $Effort
    max_tokens       = $MaxTokens
    thinking         = 'adaptive'
    probe            = [bool]$Probe
    duration_ms      = $durationMs
    started_at       = $startedAt.ToString('o')
}
if ($Json) {
    [ordered]@{ meta = $meta; text = $text } | ConvertTo-Json -Depth 8 -Compress
} else {
    if ($text.Length -gt 0) { $text } else { [Console]::Error.WriteLine('[minimax-review] 响应没有 text 块（可能被 max_tokens 截断或仅返回 thinking）；可提高 -MaxTokens 后重试。') }
    "[minimax-review] model=$($meta.model) effort=$($meta.effort) max_tokens=$($meta.max_tokens) thinking=$($meta.thinking) stop=$($meta.stop_reason) input_tokens=$($meta.input_tokens) output_tokens=$($meta.output_tokens) cache_read=$($meta.cache_read_input_tokens) images=$($imageLabels.Count) thinking_chars=$($meta.thinking_chars) duration_ms=$($meta.duration_ms) probe=$($meta.probe) endpoint=$($meta.endpoint)"
}
if ([string]::IsNullOrWhiteSpace($text)) { exit 3 }
