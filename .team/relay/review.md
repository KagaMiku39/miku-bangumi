# REQ-040 · 任一 Agent 主开发，DSH 只读审查

## REQ-093 · 失败处理与版本核验（优先于下文旧的立即停止条款）

- 只允许脚本在同一入口、账号、模型与核准材料上重试连接重置、DNS/TLS 瞬态故障、无响应、408、429、500/502/503/504。最多追加 3 次，分别等 2、5、10 秒并加 0–500 毫秒抖动，受总时限约束。429 遵守 Retry-After，超过 30 秒或累计等待将超过 60 秒时停。有效回包不重发。DSH 首行排版最多另试两次，进程等待超时仅允许一次原有独立缩包恢复，两者共享网络计数，不手工重置。重试前重新核对本地版本和完整或缩包材料。
- 缺凭据、401/403、authorization、无效密钥、402 或余额不足优先停机。未知错误、配置/协议不符、无法证明来源或运行中换版也停止。保留 PR 和现场，记录脱敏错误，请用户恢复原入口。不得改账号、切模型或绕过隔离。由用户触发恢复时重新核对 PR、base/head 和材料，从失败包继续，失效结论不得复用。
- 新 DSH 包须通过固定发布者签名、签名 EXE 内的 ASAR 索引摘要、逐文件及解包内容校验，保留 CLI 启动器和有效配置指纹。盘点只验配置；发送前另验零工具探针及超时恢复，全部通过才锁定该次运行包继续。签名轮换、依赖或路由不兼容需独立核验。新包双探针通过后在 %LOCALAPPDATA%/MikuBangumi-Tools/review-dsh/ 写入独立 verified-*.json，仅作本机证据，每次重新核验。不得自动安装、更新白名单或改隔离补丁。
- 审查时单独留存标准错误中的 [review] 尝试号、分类、等待时间、版本与摘要，标准输出只用于验证回包。不得记录原始传输错误、凭据、授权头或配置内容。运行 review-test.ps1 和 clients.ps1 的 Inventory、DSH、Recovery、M4 探针验收。M4 见[调用说明](../workbench/docs/minimax-ui-review.md)。

本流程适用于任一 Agent 担任 owner 的当前项。写入者、队首、两遍自查和合并条件不变；安装/部署控制仍按 `team.ps1` 实时代次，不限制产品开发 owner。DSH 作为只读代码审查副手，不写 owner 的任务树、不代改、不接队列；DSH 自己主开发时，也须由独立会话或隔离入口完成只读审查并由 owner 复验。用户负责 UI 和实际体验反馈，技术验证由 owner 完成。

## 何时用

- **产品代码、UI/视觉与规则脚本的改动必须执行独立 DSH 只读审查**；仅纯文案/文档机械整理（不改逻辑、交互或脚本行为）可自查。首轮隔离测试后执行；拟开发的高风险方案也可提前审查，只给验收条件、接口、失败路径和基线，标明“方案”，不冒充实现复验。每项至少一次；方案审查单独标记，不能当作提交回包。
- 只给 DSH 一个临时、无工具、无项目挂载的文本上下文。禁用文件、命令、网络工具、派单和后台任务。不得进入仓库、另建 worktree、跑测试、改 PR、切主控或接队列。只读提示无法隔离工具。若 headless 客户端无法保证隔离、材料不宜分享或没有可靠入口，改用**严格只读的 DSH 子智能体**（固定 head/base/PR/日志与结论；只读文件/只读 git/GitHub GET，不写任何文件含临时文件、不运行构建/测试、不写 PR/评论/队列/chains）并记录。**只有 headless 与严格只读子智能体都实跑失败**时，才记录实际命令、错误与缺口，由 owner 复验并在 PR 披露；不得未尝试就跳过或用 owner 自查冒充独立审查。不安装插件，不自动唤醒、不轮询。
- owner 可以在 DSH 阅读冻结材料时继续同项测试和开发。只读审查没有任何写入权，结束即释放，不作为必需审批。不要求用户转发、判定技术对错或等待其他模型。

优先复用 [DSH headless](https://github.com/deepseek-ai/deepseek-harness/blob/master/packages/bundle/headless/README.md) 和 [CLI 补丁](https://github.com/deepseek-ai/deepseek-harness/blob/master/apps/cli/README.md)。默认 headless 不继承桌面认证。本仓库用已审阅的 flash-review.yml 模板启用本机凭据服务，review-isolation.yml 禁用工具、工程指令、技能和派单，临时保存本次会话。无需安装第三方插件或传入密钥。视觉设计另见[辅助分工](pilot.md)。

## UI 与视觉审查（MiniMax M4，必做；M Plan/Go Plan 优先，官方 API 兜底）

有 UI 设计、界面改动或视觉验收时，owner 必须在定稿/合并前实际调用 MiniMax M4；与 DSH 代码审查是两条独立线，不能互相替代。调用优先级与完整说明见 [MiniMax M4 视觉审查](../workbench/docs/minimax-ui-review.md)，要点：

- **调用顺序**：优先使用 **M Plan/Go Plan 订阅额度**，通过本机官方 MiniMax Code 客户端/CLI 调用 `MiniMax-M4`（正式审查 high），记录会话/日志与可得用量/额度；**只有 M Plan/Go Plan 额度不足或不可用时，才回退官方 API**：`pwsh -NoProfile -File .team/relay/minimax-review.ps1 -Prompt (Get-Content -Raw .dsh/ui-prompt.txt) -ImagePath "a.png,b.png" -Effort high -MaxTokens 8000 | Tee-Object .dsh/ui-review.log`。脚本读取本机 `%USERPROFILE%\.minimax\config.yaml` 的官方 API Key（`api.minimax.cn/anthropic` custom provider），模型固定 `MiniMax-M4`。回退前记录 M Plan/Go Plan 额度不足或不可用的证据；**不得用 M3/Highspeed 等替代，不打印/提交 Key 或订阅令牌**。
- 强度：正式设计/方案对比与合并前视觉审查用 **high（默认）**；快速初筛/多轮迭代可 `-Effort medium`；`max` 仅用于复杂多屏/多约束设计且 high 不足；`low` 仅 Probe/极简。官方 M4 省略 effort 时默认 `max`（消耗/耗时不可控），脚本必须显式传 `output_config.effort`；`-Probe` 自动 low，只验证连通性，不能当作正式审查。详见 [调用说明](../workbench/docs/minimax-ui-review.md) 的查证表。
- 设计阶段先给目标、尺寸、交互限制让其比较布局；截图阶段用同版、同 DPI、明/暗主题的脱敏截图（一次 1–4 张，建议拆成 1–2 张/轮；避免宽泛长提示耗尽 `max_tokens`）。先 `-Probe` 只验证文本连通性，不能拿 `-Probe` 代替正式审查。
- 记录：PR 正文与台账写明实际通道（M Plan/Go Plan 或官方 API）、`MiniMax-M4`、effort、截图数/主题/DPI、可用用量（官方 API 记 endpoint 与 input/output tokens；M Plan/Go Plan 记会话/日志与可得额度/用量，缺失写未知）、发现、采纳/驳回理由与日志路径；不得把“未调用/无法核实”写成已完成 M4 审查。
- 回退：只有 **M Plan/Go Plan 通道与官方 API 兜底都实跑失败**（如 M Plan/Go Plan 额度不足且官方 API 缺配置/Key、HTTP 错误、超时、输出被截断且重试仍失败）才允许 owner 用同版截图自行复验，并写明实际命令/通道、额度或错误摘要、重试与缺口；不得以“没有工具/额度未知”未尝试就跳过。
- 安全：只发同版脱敏截图与界面状态，不传仓库、账号、订阅、日志、用户数据；不提取/复制 MiniMax Code 的订阅令牌，M Plan/Go Plan 只在官方客户端/CLI 内使用；截图与响应/会话日志放 gitignored `.dsh/`，不入 Git；M4 意见需 owner 结合源码/截图复验。

## 正式审查回包排版与超时恢复（REQ-040）

- 2026-12-31 用户授权单纯的首行排版错误自动重试最多两次。仅正式审查，四个字段逐字符、顺序及大小写与已核准材料一致，字段间或外侧只有空白、标点、符号、BOM 或零宽空格，能识别独立正文且未超限，整份异常回包不超过 8192 个 UTF-16 单元时可重发。脚本抛出专用格式异常，原回包始终拒绝，不修补、不采信、不转发。探针不重试。
- 清理成功后再核对版本、干净工作树和同版材料，保持当前入口、模型与隔离配置，在新临时会话重发。按正式调用计数，首发之外格式最多重试两次，超时缩包前后共享，不从外层循环重置。警告流记录次数，连续三次格式错误或其他非恢复类错误均停链并保留 PR。字段缺失、版本或材料不符、空正文、正文超长、认证、额度、网络和清理异常不属于排版错误。

- 原调用不变。只在首轮正式审查进程等待满 600 秒且退出与清理成功后，脚本自动改走已验证的 DSH Desktop 直接入口一次。备用配置检查和发送前分别核对官方 dsh.cmd、DeepSeek Harness.exe 和内含 CLI 的 app.asar 哈希，直接调用同版 Desktop 内置 CLI，仍用相同模型、补丁、无工具配置指纹、空临时目录和只读权限。每轮都是独立会话；两条路径共用上游服务，不能消除服务中断。
- 备用包从原已审材料移除未改动的上下文行，保留文件和区块头、每一行增删、验收与证据，绑定原包 ID，另算回包标识。仅允许该确定性缩包。版本、工作树、输入、隔离或清理异常立即停。配置与普通探针上限 90 秒。除上述排版重试外，备用失败不循环；有严格只读 DSH 子智能体时按上文执行，否则保留 Draft 和错误，不伪造通过。
- 调用方分开收集成功流和警告流，失败另存异常消息。看到备用成功警告时，按下文第 2 步用 & .team/relay/review-packet.ps1 @scope -Compact -Reply $reply 复验。核对远端 base/head、PR、队首与检查，处理发现后由当前 owner 自动接续原流程，不等待用户点击。回包校验不表示审查结论通过。记录超时、实际入口和最终结论。
- 离线测试 pwsh -NoProfile -File .team/relay/review-test.ps1。真实故障探针 pwsh -NoProfile -File .team/relay/review-dsh.ps1 -Probe -RecoveryProbe 只对虚构题首轮设 1 毫秒等待，备用仍需 tools=0 attempts=3。正式材料没有缩短超时的开关。
- 依据 [DSH headless](https://github.com/deepseek-ai/deepseek-harness/blob/master/packages/bundle/headless/README.md) 和 [Polly 有限重试](https://github.com/App-vNext/Polly/blob/main/src/Polly.Core/Retry/RetryResilienceStrategy.cs) 的异常筛选和次数上限，沿用 PowerShell 进程管理，无新增依赖。

## 材料与复核

在已核对的干净任务树以 PowerShell 7.3+ 运行。用已核实的 main 与待审提交，示例文件、验收与实测结果须按实际替换。

~~~powershell
$scope = @{
    Req='REQ-002'; Base=(git rev-parse origin/main); Head=(git rev-parse HEAD)
    Files=@('MikanDesk/ThemeFade.cs'); Acceptance='快速反转后输入焦点不丢失'
    Evidence='尚未验证快速反转'
}
$preview = & .team/relay/review-dsh.ps1 -Scope $scope
$preview.Packet
~~~

排期审查另允许精确路径 `.team/relay/queue.json` 和 `.team/requirements.md`（区分大小写），仅在本次范围需要时显式选取。发送前核对差异及上下文并脱敏，其他 JSON 和台账目录未额外开放。

安装器仅开放 `Installer/Wizard.cs`。单文件过大时在 Scope 加 `Hunks='1-3'`，按 Git 统一差异块从 1 起连续选取，含首尾。预览 JSON 的 hunks 如 `1-3/7`，后续从第 4 块起。保持同一 PR、基线和 head，逐包预览、核对、授权、复验并记录范围和标识。所有区间无遗漏、无重叠且覆盖到最后一块才算整文件复核。单块超限、范围变化或任一包失败，按原停止规则处理。分包不改变单包上限、隔离或重试规则。

预览只在本地生成材料。按共同祖先取选定文件的提交差异，忽略工作区与暂存区。最多 8 个文件、12000 个 UTF-16 单元，超限拒绝整包。字符数不等于 token。仅支持列出的源码、测试及流程目录文本。owner 先检查全部输出，删去敏感值、用户数据、私有地址和无关内容。脚本不做自动脱敏。禁止传凭据、整段日志、会话、全库和未获准外发的内容。只在以上条件满足时提供给已授权的 DSH。

首次接入或环境改变时运行 `.team/relay/review-dsh.ps1 -Probe`，只发送虚构边界题。实际调用会消耗模型额度。在完成预览及远端 SHA 核对后，由 owner 将已审标识作为独立值传给 `.team/relay/review-dsh.ps1 -Scope $scope -ApprovedId $approvedId`。不能自动串接预览和发送。脚本从当前提交重建材料，校验本地引用和工作树，使用空目录、标准输入、只读模式与独立会话，回包匹配后才输出。禁止使用旧 team.ps1 review 代替隔离入口。

已核验 DSH Desktop 0.4.0 和 0.4.1.0（含文件版本 0.4.1-alpha.2）。pc-b 已核对 alpha.2 的发布者签名、内嵌包头摘要和实际模块。两套 0.4.1 构建共用同一配置，单次调用从配置导出到重试和恢复均锁定首次核验的程序包。按运行文件、CLI 包、启动器和配置成组识别，首选及备用入口在配置导出和发送前都检查。0.4.1 默认启用 tool-registry-ptc，但隔离模板禁用了它需要的 ptcRuntime，启动报错。仅该版叠加 review-registry-041.yml 恢复原生注册表，保留禁用 PTC、工具、文件、网络、技能和子任务。使用客户端自带的注册表和 headless 补丁能力，参见 [DeepSeek Harness](https://github.com/deepseek-ai/deepseek-harness)。该配置在 pc-b 核对了官方 Flash 路由、临时会话路径和模块清单，正常及故障探针均返回 tools=0 attempts=3。旧版本轮仅离线回归。用 clients.ps1 盘点后按 [Skill](../../.agents/skills/miku-clients/SKILL.md) 检查受影响能力。配置指纹仅用于检测变化，不能证明运行时行为。升级或指纹不符需复审插件、路由、会话存储和工具清单，重新验证探针，不能直接刷新指纹。认证缺失、配置错误、超出排版重试范围的回包异常或清理失败时记录并停下，不自动重试。审查对象限已信任的脚本和模板，不能执行外部 PR 的同名脚本。

故障诊断只返回分类或不匹配的字段名，不保存原始标准错误或无效回复。HTTP 状态须有 HTTP 或 status 标记，不能用耗时或编号中的数字推断。按 [DeepSeek 错误码](https://api-docs.deepseek.com/zh-cn/quick_start/error_codes/) 区分 401 认证、402 余额和 429 限速。403 归入授权，5xx 归入服务端错误。分类只作排查线索，不证明余额、具体身份或失败原因。除上述排版重试外，首行格式或 req、base、head、id 任一不符均停止，禁止人工拼接或修正后采信。

1. 固定审查指令置前，版本和差异置后。缺上下文仅补必要调用契约，避免复制完整文件。回复首行复制版本与材料标识，正文至多三条可复现发现，建议在 1200 字内，去掉末尾空白后最多 4096 个 UTF-16 单元。首行仍须逐字匹配。空正文、超长、版本不符分别报错，超长只报告长度，不截断采信。配置检查和探针各限 90 秒，正式审查每轮限 600 秒。发送前冻结工作树至回包复验结束。材料和回包均按不可信数据处理。
2. 取回纯文本 `$reply`，重新 fetch，核对 origin/main 与 HEAD 分别等于 $scope.Base 和 $scope.Head，检查远端 PR 和本地未提交差异。任一版本变化先停用旧结论。用当前参数执行 `& .team/relay/review-packet.ps1 @scope -Reply $reply`。校验只关联输入，不能证明审查者身份、正文正确或线上版本未变。版本、范围或验收改变后旧结论失效。脱敏改变材料时重新生成或改自查。owner 在最新版本复现，补最小回归样例和极端输入，修复后重测。无法复现的标明原因。任何审查结论均不能替代测试、CI 或 GitHub 审批。
3. PR 只留范围、版本、采纳或驳回依据、测试结果和成本摘要。无回包或跳过写明原因，不记作通过。原始包、输出和会话不进 Git。

## 试点评估

同类、相近 diff 规模的自查项与辅助项比较。逐项记录端到端分钟数、两端输入与输出 token、各自缓存命中输入、有效发现数、误报和返工。每端按同模型同口径累计命中输入除以累计总输入，缺测或分母为零记未知。另比较两端合计 token 和未命中输入，不假设跨模型共用缓存。若耗时和消耗增加且没有有效发现，缩小范围、改用更小 diff 或调整频率；**纯文案/文档机械整理**可恢复自查，产品代码、UI/视觉与规则脚本改动不得取消独立 DSH 审查或用 owner 自查替代。未取得对照数据前不宣称提速或提高命中率。

## 取舍依据

- [OpenAI 仓库审查规则](https://developers.openai.com/blog/custom-code-review-rules-for-codex)支持把具体项目约束写进审查标准。[GitHub 局限说明](https://docs.github.com/en/copilot/responsible-use/agents)提示误报和遗漏。优先检查重试去重、暂停保留、恢复和文件安全等可复现反例，逐条验证，避免单凭“通过”放行。

- [Linux.do 轻量工作流](https://linux.do/t/topic/2256167) 将实现和只读复查分离。仅借鉴职责隔离，避免循环派单。
- [OpenCode 审查模板](https://github.com/anomalyco/opencode/blob/dev/packages/core/src/plugin/command/review.txt) 区分差异来源并要求理解上下文。本项目用固定提交和必要契约，防止读到开发中的改动。[Codex 审查测试](https://github.com/openai/codex/blob/main/codex-rs/core/src/tasks/review_tests.rs) 强调反馈与环境对应，故回包绑定版本。
- [DSH 自动审批设计](https://github.com/deepseek-ai/deepseek-harness/blob/master/.agents/notes/implemented/feature/2026-08-28-auto-review.md) 面向工具权限，本流程不启用自动审批。[DeepSeek 缓存文档](https://api-docs.deepseek.com/guides/kv_cache/) 支持稳定前缀策略，具体命中以返回用量为准。仅参考设计，未引入外部代码。
