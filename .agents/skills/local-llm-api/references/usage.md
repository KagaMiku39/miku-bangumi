# 使用本机服务

在仓库根运行 PowerShell 7.4+。技能入口转给同仓库的 `.team/relay/local-llm.ps1`，无需安装 SDK。每次用新的 pwsh 子进程，避免把 exit 传给宿主。不要在命令行、笔记、工具输出或版本库写入密钥。只使用可信环境注入的变量。

| 进程变量 | 含义 |
| --- | --- |
| MIKU_LOCAL_URL | 已批准的 HTTP 回环基址，精确为 `http://127.0.0.1:端口/v1` 或 `http://[::1]:端口/v1`。从本机服务配置核对端口，不扫描，不接受主机名、附加路径或重定向。 |
| MIKU_LOCAL_ONLY | 仅在确认进程归属、已驻留或本地可用模型、无外发路由和自动下载后，由可信环境设为 1。回环地址无法证明服务端不会转发。Ollama 需确认已禁用云功能。不要自行改服务设置。 |
| MIKU_LOCAL_KEY | 可选的本机专用 Bearer 凭据。绝不复用云端密钥，不在输入里传凭据。 |
| MIKU_LOCAL_MODEL | Models 列表中区分大小写的完整 ID。排除云模型、远程别名和自动路由。 |
| MIKU_LOCAL_CONTEXT | 对应当前实例的有效上下文 token 数，取模型上限、已加载实例和每槽限制中的最小值。缺值停止。 |
| MIKU_LOCAL_TOOLS、MIKU_LOCAL_JSON | 当前模型与模板经核验的工具、结构化输出能力，分别填 yes、no 或 unknown。默认 unknown。所有模式只发纯文本，拒绝工具响应。 |

模型列表未必提供能力。先查已加载实例信息和模型卡。Ollama 用本地模型信息及运行时上下文，llama.cpp 用已启动实例的 /props、每槽规模与聊天模板。若实例、量化版、模型 ID 或模板变化，重新核实并更新当前进程的画像。不能确认纯本地或有效上下文时不发文本。

```powershell
$scriptFile = '.agents/skills/local-llm-api/scripts/invoke.ps1'
pwsh -NoProfile -File $scriptFile -Mode Models
if ($LASTEXITCODE) { throw '列表失败' }
pwsh -NoProfile -File $scriptFile -Mode Probe -TimeoutSeconds 15
if ($LASTEXITCODE) { throw '探针失败' }
'只列失败编号并引用原文。A01 正常，B02 超时失败，C03 恢复' |
    pwsh -NoProfile -File $scriptFile -Mode Ask -MaxTokens 128 -Stream
```

Models 只查 GET /v1/models。Probe 另发极短文本，检查草稿是否为 OK。Ask 从已关闭的 UTF-8 管道读一条输入，再发 POST /v1/chat/completions。省略 -Stream 为普通 JSON。启用时接收单行 data 的 SSE，等待 stop 与 [DONE] 后一次交付，不显示半段输出。授权服务可能自行记录输入，禁止传原始私密日志。

响应 JSON 中 draft 是待核草稿。elapsed_ms 包含读入与请求耗时，total_tokens 仅在服务返回时给出。input_bytes 是输入字节数。使用字节数、输出预算和 512 余量粗筛上下文，无法取代真实分词和模板核算。输入应先分段。网络阶段默认共 30 秒，每次响应上限 1 MiB。Ctrl+C 或终止本次客户端可取消等待，服务端可能继续计算。失败时退出码非零，丢弃输出，无自动重试。

| 错误 | 处理 |
| --- | --- |
| local_url_required、local_only_unconfirmed、remote_model | 重新核对端点和本地运行条件 |
| model_missing、not_found、context_required、invalid_capability | 核实模型已安装、ID、协议和当前画像 |
| context_limit、response_limit、incomplete | 缩小片段或核对输出预算，不采信残缺文本 |
| auth、invalid_key、secret_in_input、secret_in_output | 停止传输，检查鉴权来源及脱敏，不回显原始信息 |
| stdin_required、unavailable、timeout | 检查输入管道、服务状态或耗时 |
| redirect、protocol、unexpected_reply、tools_forbidden、http_error、bad_request、invalid_model_id | 停止并核对服务协议或返回类型，禁止跟随跳转、调用工具或改用云端 |

离线验证运行 `python -B Tests/LocalLlm/test_local_llm.py`，需要 Python 3.10+ 标准库和 pwsh。无运行时则记录缺口，不全局安装。
