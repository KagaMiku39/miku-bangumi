# DSH 调用 MiniMax M4：UI 设计与视觉审查

## REQ-093 · 审查入口与停止条件（取代下文冲突的手动选路、重试和回退说明）

设计、同版截图和探针统一使用 .team/relay/minimax-review.ps1。只选官方 CLI 活跃的 M Plan/Go Plan MiniMax-M4。订阅没有对应能力或有本次订阅额度耗尽证据时才可在首次发送前选择官方 API。-PlanQuotaEvidence 接受一小时内、至多 64 KiB 的脱敏证据文件（含 quota exceeded、subscription exhausted 或订阅额度不足），记录摘要及 PR 依据。订阅不支持 M4 时记录盘点结果。正式审查 high，保留截图数、版本、通道、用量或不可用原因、发现与处理。

桌面仅盘点官方签名，CLI 固定 Node 和依赖摘要。原安装位置的新 CLI 须通过 npm 官方签名、包完整性、文件集合及内容核验。新版本先在选定通道执行固定 M4 探针，再继续原材料。不得安装新包或改凭据。网络重试、分类、日志按 [REQ-093](../../relay/review.md) 执行。发送后不得因错误切通道。缺凭据、401/402/403、余额不足或无可用 M4 立即停并通知用户，不能把 owner 自查记为审查通过。

2026-12-29 · 规则维护（用户明确要求）。目标：把「DSH 主开发 → MiniMax M4 做 UI 设计/视觉审查」的调用方式写死、可复现、可核验，避免再次出现“没调用 API Key / 没实际审查却按 owner 复验交付”。

> **2026-12-30 用户更新（当前优先规则）**：MiniMax-M4 视觉/UI 审查改为 **M Plan/Go Plan 订阅额度优先；只有 M Plan/Go Plan 额度不够了，才调用官方 API**。本文件下方 2026-12-29 的“只走官方 API / 不用 M Plan”段落是历史规则，现由本更新、REQ-057 与最新 `AGENTS.md`/`pilot.md`/`review.md` 取代；实际执行按最新规则。

## 结论（先看这一段）

- **UI 设计/视觉审查是必做项，不是可选参考。** 由 owner 调用 **MiniMax-M4**；**优先使用 M Plan/Go Plan 订阅额度（官方 MiniMax Code 客户端/CLI）；只有 M Plan/Go Plan 额度不足或不可用时，才回退官方 API**；不用 M3 / M3.1-Flash / M4-Highspeed 等替代 M4。
- **第一优先通道（M Plan/Go Plan）**：通过本机官方 MiniMax Code 客户端/CLI 使用已登录的订阅额度，模型固定 `MiniMax-M4`，正式设计/合并前审查默认 high；保存会话/日志与可得的用量/额度。**第二优先通道（官方 API 兜底）**：`.team/relay/minimax-review.ps1`，从 `%USERPROFILE%\.minimax\config.yaml` 的官方 custom provider（`baseURL: https://api.minimax.cn/anthropic`）读取 `apiKey`，只在内存使用，不打印、不落盘、不入 Git；仅在 M Plan/Go Plan 额度不足或不可用时使用，先记录额度不足/不可用证据。
- 调用记录（实际通道、模型、effort、截图数/主题/DPI、可用用量/额度、发现、采纳/驳回、日志路径；官方 API 另记 endpoint 与 input/output tokens，M Plan/Go Plan 记会话/日志与可得额度，缺失写未知）必须写入 PR 正文与台账。**只有 M Plan/Go Plan 与官方 API 兜底都实跑失败**（如 M Plan/Go Plan 额度不足且官方 API 缺配置/Key、HTTP 错误、超时）才允许回退 owner 复验，并必须记录实际命令/通道、额度或错误摘要与回退；不得以“无法核实接口/没有工具/额度未知”直接跳过，不得伪造 M4 调用或用其他模型冒充。
- 先按官方文档 + 本机实测使用 `MiniMax-M4`（原生多模态，能读图）；参数用 `thinking: {type: "adaptive"}` + 显式 `output_config: {effort: ...}`。**默认 `high`**（正式设计/合并前视觉审查；实测两图约 56–66 秒）；`medium` 用于快速初筛/迭代（约 34 秒）；`max` 仅复杂多屏/多约束设计且 high 不足；`low` 仅 Probe/极简。**不要省略 effort**（官方默认 `max`，容易长思考/耗尽预算）与 **adaptive thinking**（否则可能耗尽 `max_tokens` 而无 text 输出）。

## 调研与取舍（2026-12-29，公开来源）

| 来源 | 是什么 | 借鉴 / 不直接采用的原因 |
| --- | --- | --- |
| [MiniMax 官方文档·模型调用](https://platform.minimax.cn/docs/guides/text-generation)（[API Key 入口](https://platform.minimax.cn/console/plan)） | M4 支持 Anthropic Messages（推荐）、OpenAI Chat Completions、OpenAI Responses；`base_url` 为 `https://api.minimax.cn/anthropic`（Anthropic）或 `https://api.minimax.cn/v1`；`model: MiniMax-M4`；`output_config.effort` 调思考深度；支持 thinking 块；M4 为原生多模态、1M 上下文。 | **直接采用**官方 Anthropic 兼容接口、模型 ID 与 effort；Authorization Bearer 鉴权。 |
| [dsh-gateway-agent](https://www.npmjs.com/package/dsh-gateway-agent) / [elmaxid/gateway-agent](https://github.com/elmaxid/gateway-agent)（MIT；`plugins/gateway-dsh` 插件仅含指导） | 让 DSH 通过 shell 调用 `gateway-companion` CLI，把 task / review / debate / dispatch 委托给配置在 gateway profiles 的 DeepSeek、MiniMax、Ollama 等；无 MCP server；CLI 负责多模型路由、agentic review 与用量/日志。 | 借鉴“**指导 + CLI、不用 MCP、review 与 task 分离、长提示用 prompt 文件、不把密钥写进提示**”。不整体引入：需另装 Node CLI 与 gateway profiles，外部运行时与配置超出本次最小修复；官方 Anthropic 直连已足够，且网关不支持 Responses 等兼容问题与本场景无关。 |
| [dsh-agent-router（qingxuan233，npm）](https://www.npmjs.com/package/dsh-agent-router) / [GitHub](https://github.com/qingxuan233/dsh-agent-router)（MIT） | DSH 插件：按 T1–T4 难度路由到 DSH 原生子智能体或本机 Claude Code/Codex/Gemini/OpenCode/Antigravity CLI；含健康冷却、失败升阶、worktree、T4 异构审查。 | 借鉴“审查档与常规开发分离、失败可回退”。不整体引入：插件面向 DSH 0.2.2–0.3.0 兼容矩阵（未覆盖当前 0.4.0-rc.1），需要安装/重启与另一套配置，且不负责 MiniMax API Key。 |
| [dsh-agent-router（peterwangze）](https://github.com/peterwangze/dsh-agent-router) / [jackjie-code/dsh-agentrouter](https://github.com/jackjie-code/dsh-agentrouter) | 前者是多模型路由/自定义 Agent/账号池；后者是 AgentRouter 的 DSH LLM provider 适配器（OpenAI/Anthropic 协议）。 | 说明 DSH 生态已有多模型路由与协议适配器可复用；本次只需一次确定性的 M4 审查调用，不新增路由插件或第三方账号体系。 |
| LinuxDo：[求问 GPT 指挥国模的实践方式](https://linux.do/t/topic/2937392/5) | 社区实践：DSH 可被 headless 唤起、规格放文件夹；跨客户端对话仍有不便。 | 支持“**主 Agent 持上下文、顾问模型做只读审查**”，不走跨客户端聊天/窗口互操作。 |
| LinuxDo：[Codex app 如何使用国产模型](https://linux.do/t/topic/2094023/21) | Codex 走 Responses API；国产模型多为 Chat Completions，需要本地协议转换层。 | 印证“**协议兼容层用薄适配**”即可，不为此引入完整网关；本项目直接使用 MiniMax 官方 Anthropic 兼容端点。 |
| LinuxDo：[token 消耗顶不住了，codex cli 怎么实现 GPT 主代理审核 + DeepSeek 子代理写代码](https://linux.do/t/topic/2910866/21) | 社区采用“主代理 + 顾问/审查模型”分工，主代理负责规划与写，审查/顾问用另一模型。 | 直接支持本仓库“DSH 主开发 + MiniMax M4 审查”的分工，而不是让两个 Agent 互相聊天。 |
| LinuxDo：[DSH 等待子代理太久会自动停止子代理](https://linux.do/t/topic/3039513/3) | DSH 子代理等待过久可能被停，用户转而自行审查。 | 说明外部审查不要依赖长时间挂起的 DSH 子代理会话；一次同步 API 调用（分图、限 effort、限时）更可控。 |

**取舍（2026-12-29 历史设计；现行通道优先级见上方 2026-12-30 更新）**：当时采用“官方 API 直连 + 仓库内薄脚本 + 明确规则”，与 `gh-helper.ps1`/`review-dsh.ps1` 的本地工具形态一致；复用 DSH 生态验证过的“CLI/skill 委托、无 MCP、固定审查角色”设计，不安装第三方路由插件、不新增常驻服务、不复制外部代码（脚本为本仓库实现，MIT 兼容的公开资料只作设计参考）。

## 思考强度（effort）怎么选（2026-12-29 补充查证）

官方 [模型对比](https://platform.minimax.cn/docs/guides/text-models-matrix)：`MiniMax-M4` 的 `thinking` 仅支持 `adaptive`（强制开启），`output_config.effort` 支持 `low` / `medium` / `high` / `xhigh` / `max`，**省略时默认 `max`**；不支持 temperature/top_p。官方 [模型搭配指南](https://platform.minimax.cn/docs/m-plan/model-pairing-guide)：M4 负责「想」和「审」，定方案用 **M4 · high**，提交前审查用 **M4 · high/max**，方案取舍/任务拆解 high/max，疑难定位 max；原则是“由轻到重升级：先调高推理等级，再请 M4 顾问，最后才换模型”，并提醒高等级“思考越充分，消耗也越多”。[MiniMax Code 思考强度管理指南](https://code.minimax.cn/docs/code/get-started/thinking-and-effort) 也按任务复杂度分档：高复杂度（3D/游戏/多系统并发）才建议 max，并区分 high 与 max 的收益差距。LinuxDo 社区实践：[M4 使用反馈征集](https://linux.do/t/topic/3305967/84) 中用户把 M4 当顾问模型，简单任务主动下调强度、指出“超级大思考”可能耗时而无收益；[Minimax,只有你真心待我](https://linux.do/t/topic/3312548/8) 中有人认为思考强度开高或以上更稳，也有人指出 M4 开最高仍会出错、思考长不等于更准。

**本仓库的设计（据上述来源 + 本机实测）**：

| 场景 | effort | 理由 |
| --- | --- | --- |
| 正式设计/方案对比、合并前最终视觉审查 | **high（脚本默认）** | 对齐官方“定方案 M4·high / 提交前审查 M4·high”；本机两图 56–66 秒、约 3.4k–4.5k output tokens，能给出比 medium 更具体的间距/文案/层级问题。 |
| 已锁定方案的快速初筛、多轮迭代、额度敏感 | medium | 本机两图约 34 秒、约 2.0k–2.6k output tokens，足以发现主要层级/语义/裁剪/对比问题；社区也建议简单任务不必拉满。 |
| 全新多屏流程、复杂多约束设计、high 后仍发现明显漏项 | max | 官方仅在疑难/最复杂任务建议 max；耗时与消耗更高，且社区反馈“最高思考仍会出错”，不作为默认。 |
| 仅连通性/极简检查 | low（`-Probe` 自动使用） | 不用于正式 UI 审查；`-Probe` 只验证 Key/协议，不等于完成审查。 |

不使用 `xhigh` 作为默认（介于 high 与 max 的高消耗档，收益未有本机证据）；不在正式审查中省略 effort（默认 max 不可控）。审查结果与用法应配合拆分截图（1–2 张/轮）和明确分点提问。

## 本机配置与已验证调用

本机 `%USERPROFILE%\.minimax\config.yaml` 中：

- **M Plan/Go Plan（第一优先）**：通过本机官方 MiniMax Code 客户端/CLI 使用已登录的订阅额度，模型固定 `MiniMax-M4`，正式审查 high；记录会话/日志与可得用量/额度。不要从 `.minimax/config.yaml` 的 `provider.minimax` 占位 Key 直接调用 `agent.minimaxi.com/mavis` 网关（旧记录返回 401）；不要把订阅令牌复制到官方 API 配置或日志。本机没有可用 M Plan/Go Plan 入口时，记录“不可用”后回退官方 API。
- **官方 API（兜底通道，仅在 M Plan/Go Plan 额度不足或不可用时使用）**：`custom_provider` → `provider-e2cff3`（name `MiniMax (minimax.cn)`，`api: anthropic-messages`，`authMode: api-key`，`baseURL: https://api.minimax.cn/anthropic`），其下 `apiKey`（`sk-` 开头，约 126 字符）。`models` 中的 `MiniMax-M4` 虽被自动发现为 `attachment: false`，**实测可正常读取 PNG 截图**（2026-12-29 验证，见下）。
- 不读取、打印、复制或提交任何 Key/订阅令牌；不提取或复制 MiniMax Code 客户端会话凭据，不把订阅令牌用于官方 API 兜底。

已验证的 HTTP 形态（脚本内部实现）：

```http
POST https://api.minimax.cn/anthropic/v1/messages
Authorization: Bearer <apiKey>
anthropic-version: 2023-06-01
content-type: application/json
```

```json
{"model":"MiniMax-M4","max_tokens":4000,"thinking":{"type":"adaptive"},"output_config":{"effort":"high"},
 "messages":[{"role":"user","content":[
   {"type":"text","text":"审查要求…"},
   {"type":"image","source":{"type":"base64","media_type":"image/png","data":"…"}}]}]}
```

实测注意：

- 单张/两张截图的审查在 `effort=medium`（约 34 秒、out≈2.0k–2.6k）或 `effort=high`（约 56–66 秒、out≈3.4k–4.5k）、`max_tokens≈4000–8000` 下完成，返回 `thinking` + `text` 块；只读取 `text` 块并用 `usage.input_tokens/output_tokens` 记账。
- **必须带 `thinking: {"type":"adaptive"}`**（M4 要求 adaptive thinking；传 `disabled` 会返回 400）。不带时，4 图大提示曾把 12,000 output tokens 全耗在隐藏推理里、没有 text 输出；把审查拆成每次 1–2 图、≤500 字、明确分点，即可稳定返回。
- 一次最多 4 图（脚本上限，单图 ≤10 MiB，png/jpg/webp/gif）；过多/过宽的问题不是不能调，而是会显著增加隐藏推理与超时风险，优先拆成“普通 vs 管理”“深色 vs 确认框”两轮。
- 超时：脚本默认 `-TimeoutSeconds 600`；网络/服务错误会打印 HTTP 状态与响应摘要（不含 Key）并以非零退出。

## 使用方式

**优先顺序**：先通过本机官方 MiniMax Code 客户端/CLI 使用 M Plan/Go Plan 额度调用 M4（正式 high）；记录会话/日志与可得用量。只有 M Plan/Go Plan 额度不足或不可用时，才执行下面的官方 API 脚本作为兜底，并先记录额度不足/不可用证据。

```powershell
# 连通性自检（只发“只回复 OK”的文本，不传截图）
pwsh -NoProfile -File .team/relay/minimax-review.ps1 -Probe

# 设计阶段：没有截图时也可先问布局对比/交互方案（只给目标、尺寸、交互限制）
pwsh -NoProfile -File .team/relay/minimax-review.ps1 -Prompt "<目标、窗口尺寸、交互限制、希望比较的方案>"

# 视觉审查：用同版、同 DPI、同主题的脱敏截图；可逗号分隔最多 4 张
pwsh -NoProfile -File .team/relay/minimax-review.ps1 `
  -Prompt (Get-Content -Raw .dsh/ui-review-prompt.txt) `
  -ImagePath ".dsh/ui-normal.png,.dsh/ui-manage-light.png" `
  -Effort high -MaxTokens 8000 | Tee-Object .dsh/ui-review.log
```

- 参数：`-Prompt`（必填文本或 `-Prompt (Get-Content -Raw 文件)`；`-Probe` 时省略）、`-ImagePath`（0–4 张，可用逗号/分号分隔或数组）、`-MaxTokens`（默认 12000）、`-Effort low|medium|high|max`（默认 **high**；`-Probe` 未显式指定时自动 low）、`-Json`（机器可读输出，含 meta 与 text）、`-Probe`、`-ConfigPath`、`-TimeoutSeconds`（默认 600）。
- 输出：`text` 内容 + 一行 `[minimax-review] model=... effort=... max_tokens=... thinking=adaptive stop=... input_tokens=... output_tokens=... images=... duration_ms=... probe=... endpoint=...`；`-Json` 的 meta 同样含这些字段（另有 `started_at`、`thinking_chars`）；用 `Tee-Object`/重定向写入 gitignored `.dsh/`，PR/台账只写摘要与用量，不提交截图或整段响应。
- 脚本固定模型 `MiniMax-M4`（不提供替换模型的参数）；不读取仓库/账号/订阅/日志，只发送命令行显式给出的提示与截图。

## 流程要求（写入 pilot / review / AGENTS）

1. **开工/设计前**：owner 读本文件；有 UI 设计决策时先调用 M4 比较布局与交互（给目标、尺寸、限制、备选），记录发现与采纳；没有截图也能先做设计审查。每个有 UI/视觉改动的需求至少执行一次正式审查（不是只跑 `-Probe` 代替）。
2. **截图后**：用同一构建、同一 DPI、明/暗主题的脱敏截图；先 `owner` 自查布局、对齐、裁剪、主题、操作语义，再让 M4 按“必须改 / 建议改 / 可选微调 / 保持现状”给出可执行意见；只发脱敏局部/整窗截图与界面状态，不发仓库、账号、订阅、日志、用户数据。
3. **记录**：PR 正文与台账写明实际通道（M Plan/Go Plan 或官方 API）、`MiniMax-M4`、effort、截图数量/主题/DPI、可用用量（官方 API 记 endpoint（`api.minimax.cn/anthropic`）与 input/output tokens；M Plan/Go Plan 记会话/日志与可得额度/用量，缺失写未知）、发现与采纳/驳回及理由、日志路径（`.dsh/`，不入 Git）。PR 中不得再把“未调用/无法核实”写成已完成 M4 审查，也不得把 M Plan/Go Plan 与官方 API 的用量口径混写。
4. **回退**：仅当 **M Plan/Go Plan 通道与官方 API 兜底都实跑失败**（如 M Plan/Go Plan 额度不足且官方 API 缺 `config.yaml`/Key、HTTP 错误、超时、输出被截断且重试仍失败）时，允许回退 owner 用自己的同版截图复验；必须写出实际命令/通道、额度或错误摘要、已尝试的重试，并说明缺口。不得用其他模型或“以前调用过”替代。
5. **DSH 代码审查同样必须实际执行**：按 [review.md](../../relay/review.md) 用 `review-dsh.ps1 -Scope`（隔离 headless），或在本机 headless 不可用时用**严格只读的 DSH 子智能体**（固定 head/base/PR/日志；禁止写文件、运行测试、改 PR/队列）并记录；不得以“无法核实”跳过。只有 headless 与严格只读子智能体都实跑失败时，才记录实际命令、错误与缺口并由 owner 复验披露。UI 审查与 DSH 代码审查是两条独立线，互不替代。
6. **本规则适用于所有 Agent 主开发**；MiniMax 自己主开发时，UI 审查仍须独立调用 M4（独立会话/接口），DSH 侧仍做只读代码审查。

## 历史实测与 REQ-046 补做记录（2026-12-29，当时走官方 API）

REQ-046 合并（`d308dcc`）时曾把“无法核实独立 M4 接口”当作回退，属流程遗漏（用户指出）。补做：

- `-Probe`（最新脚本，`effort=low`、`duration_ms=1539`，`.dsh/req046-minimax-probe.log`）：`MiniMax-M4`，`stop_reason=end_turn`，`input_tokens=12`，`output_tokens=11`，返回 `OK`，exit 0。另一次单图 low 自检（`effort=low`、`max_tokens=800`、`duration_ms=2669`、`input=2892/output=89`，`.dsh/req046-minimax-scriptcheck.log`）正确读出管理页底栏按钮文字。
- 审查 1（普通 + 管理浅色，2 图）：`input_tokens=5900`、`output_tokens=2597`，日志 `.dsh/req046-minimax-review1.log`。要点：普通/管理基本可辨但模式提示偏小；底栏基线一致无裁剪，但主操作/模式切换/选择/危险操作近乎等距连排、分组弱，“取消追番”紧邻“反选”；易误触“取消追番”、误以为会停下载/删文件；全选含本地/非直连再跳过易误判失败。**必须改建议**：危险按钮与选择组隔离并改名“取消直连追番”；确认/状态明确“仅取消已选直连追番，不停止下载、不删除文件”及可处理/跳过数量；加持续模式标识与“单击仅选择”。**建议**：无可处理项时禁用按钮、选择组加底板/分隔。
- 审查 2（管理深色 + 确认框，2 图）：`input_tokens=3676`、`output_tokens=1957`，日志 `.dsh/req046-minimax-review2.log`。要点：深色下主文字/青色选中描边/状态色清晰，灰色次要文字与深红底粉字对比略弱但 175% 可读；确认框浅色与深色主窗略跳；**发现主界面“已选 3 部”与状态栏纯跳过反馈、确认框“取消 2 部 / 1 项未处理”在截图中形成看似矛盾**（状态栏是上一步动作残留，非计数错误，但确会造成误读）；“返回”缺少焦点/默认按钮标识。**必须改建议**：统一数量/番名/跳过原因；措辞“不会停止下载，也不会删除文件”；列出未处理项与原因；给“返回”明显焦点并确保 Enter 默认触发。**建议**：提高次要文字与危险按钮对比度。
- high 复跑（脚本默认档，同一对截图）：审查 1 `input_tokens=5893/output_tokens=4473`、65.5 秒（`.dsh/req046-minimax-high1.log`）；审查 2 `input_tokens=3669/output_tokens=3391`、56.3 秒（`.dsh/req046-minimax-high2.log`）。结论与 medium 一致但更具体：危险按钮与反选“距约 15px”；建议按钮改名“取消所选直连追番”/“确认取消追番”、确认与结果统一显示“成功 X；跳过本地 Y、非直连 Z；不停止下载、不删除文件”、退出管理独立靠右/下载计划降级、模式标题加色条与“单击封面仅切换选中”、明确“返回”焦点与粉字对比度；深色下青色同时用于导航/选中/状态语义稍混；确认框“任务和文件会保留”未直说下载继续、文件不删且未列出未处理项名/原因。
- 强度结论：正式设计与合并前审查用 high（默认），快速初筛/迭代可 medium，max 仅复杂设计或 high 不足；实测 high 比 medium 多约 1–2 倍输出 token 与约 30 秒，但意见明显更可执行，故脚本默认高。
- 处理：上述为**合并后补做审查**（medium 两轮 + high 两轮，均走官方 API Key；日志在 `.dsh/`），本次规则维护 PR 不改产品代码；已记录为 REQ-046 待跟进的 UI 改进项（尤其危险操作分组/命名、模式标识、状态栏残留与确认框措辞/计数口径、默认焦点/对比度）。下次改动 UI 时按本文件先调用 M4 并在同一 PR 留证。

## 安全与边界

- 官方 API Key 只在运行时从本机 profile 读取，不写入仓库、日志、PR、聊天或脚本参数；`-ConfigPath` 仅用于测试/新机 profile 路径确认。M Plan/Go Plan 订阅令牌只在官方 MiniMax Code 客户端/CLI 内使用，不提取、不复制、不写入仓库/日志/PR。
- Key 提取限定在官方 `baseURL` 同缩进的 options 块内（不跨 provider）；打印错误详情前将 Key 替换为 `***`；日志/meta 记录 effort、max_tokens、thinking、duration_ms、probe、started_at，便于独立核验档位与耗时。
- 截图只发送给 MiniMax 官方通道（M Plan/Go Plan 官方客户端/CLI 或官方 API 兜底）；只发脱敏的同版界面截图/状态，不含账号、订阅、日志、用户数据、真实路径或凭据。截图原图与响应/会话日志放 `.dsh/`（gitignored），不入 Git。
- 审查是建议，不替代测试、审批、实机验证与 owner 复验；M4 看图结论需 owner 对照源码/截图复验并记录采纳或驳回。
