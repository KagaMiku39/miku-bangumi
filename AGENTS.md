# 米库追番 · REQ-040

## 新会话启动

收到「先获取新需求」、明确接续指令或自动交接续接提示后，当前 App 先执行下方同步步骤，用户无需粘贴规则。同步前不选任务。仅更新规则、讨论或查询状态时不得启动产品开发。

1. 在规范根按下文 fetch、检查干净 main 并只快进同步。核对 `git rev-parse HEAD origin/main` 两行一致。网络、分支、工作树或版本检查失败就停，不用缓存规则开工。
2. **同步后必须显式重读** `Get-Content -Encoding utf8 AGENTS.md,.team/NEXT.md,.team/relay/README.md,.team/relay/auto-handoff.md,.team/relay/queue.json,.team/relay/routing.json`，包括启动时已加载过的文件。以这一版为准，核对 GitHub 在途状态、主控、预检和所选需求后才开发。不要依赖客户端在 Git 更新后自动刷新指令。
3. 默认多端共用同一仓库，任一时刻只有一个设备上的一个 owner 写入。允许并行只读分析、检索、审查与隔离测试；禁止并行改码、绕过队首或在旧会话继续写入。用户 2026-12-29 已授权 DSH goal 驱动的无人值守续跑：每个需求完成并合并同步后自动开启下一个，按需交接/切换会话、压缩和调用只读复核/视觉辅助，不再逐项等待用户确认；单写者、独立复核、PR、检查、失败停链和用户暂停仍必须遵守。同一需求链完成节点后，会话名保留已完成的 REQ 编号并追加后续编号（如 `REQ-044、REQ-045`），不得覆盖旧编号；全新需求链经自动交接、在新会话确认接手后另起。详见[手册](.team/relay/README.md)、[自动交接](.team/relay/auto-handoff.md)和[上下文管理](.team/relay/context-cache.md)。
4. 产品开发在同步、预检并核对无在途后运行 `pwsh -NoProfile -File .team/relay/chain.ps1 next`，按返回标题与动作执行：`start` 时自动 goal 会话用 `session_handoff` 交接并在新会话继续（`title` 用返回标题；自动交接不可用或失败则停下报告），`continue` 留在当前链会话并保留/追加编号（达到插件压力阈值时按提示交接），`blocked` 先查原因、不跳项（`unverified` 前置只在人工核对真实完成依据后，用 `chain.ps1 confirm -CompletedReq REQ-xxx -Note '依据'` 记录本机证据，不能把台账存在当完成）。当前需求合并并同步 main 后运行 `pwsh -NoProfile -File .team/relay/chain.ps1 advance` 对账；自动续跑不等待用户逐项确认，但队首或剩余成员变化须停下核对，只有人工已确认的换序/成员变化才用 `-Replan`。工具只读队列与台账、只写本机 `.team/chains/`，不提交、不合并、不启动 Agent，也不替代上面的预检与在途核对；缓存收益按[上下文管理](.team/relay/context-cache.md)记录。详见[自动需求链](.team/relay/chain.md)和[自动交接](.team/relay/auto-handoff.md)。

无人值守时以当前 goal 为唯一续跑权威：不创建第二个 goal、不恢复 handed-off 的旧 goal、不在旧会话继续写入；自动交接后新会话先读交接文档再继续。调用 `session_handoff` 时让它成为该 step 唯一工具，不在同一批并行其他工具；交接后旧会话后续工具由插件拒绝，当前 turn 只收尾并写会话日志。自动 PR 合并只在已审 head、检查与独立只读复核通过、基线/队列未变时按仓库规则执行，不自动改范围/换序/跳项/切主控、部署安装版或改账号凭据。完整流程与停止条件见[自动交接](.team/relay/auto-handoff.md)。

Codex、MiniMax、DSH 任一 Agent 均可担任主开发。按[分工](.team/relay/pilot.md)，代码审查由 DSH 只读辅助、UI 设计与视觉审查调用 MiniMax；**UI 任务必须实际调用 MiniMax-M4**：用 `.team/relay/minimax-review.ps1` 读取本机官方 API Key（`%USERPROFILE%\.minimax\config.yaml` 的 `api.minimax.cn/anthropic` custom provider），正式设计/合并前审查默认 `-Effort high`（快速初筛可 medium，max 仅复杂多屏/多约束设计且 high 不足，low 仅 Probe/极简），**不得走 M Plan/Go Plan / `agent.minimaxi.com/mavis` 订阅网关，不用 M3/Highspeed 等替代，不打印/提交 Key**；先给目标/尺寸/交互限制比较布局，再用同版脱敏截图审查，并在 PR/台账记录模型、effort、截图数、用量、发现、采纳与日志路径。**只有脚本实跑失败才可回退 owner 复验并记录命令/错误；不得以“无法核实接口/额度未知”未尝试就跳过或用 owner 自查冒充 M4 审查。** DSH 只读代码审查同样必须实际执行（[review.md](.team/relay/review.md) 的 `review-dsh.ps1` 或严格只读 DSH 子智能体，固定 head/base/PR/日志），不得跳过。**调用说明见 [minimax-ui-review.md](.team/workbench/docs/minimax-ui-review.md)。** 产品开发，每项执行 `.team/relay/check.ps1 -Agent <本人>`。只接全局队首，不跳项、不代写、不自动切主控；在途 PR 只由分支 owner 继续。用户明确指定的规则维护独立走 PR，执行无 -Agent 的状态预检和主控检查，核对无冲突在途，不得借此接产品任务。

## 跨 Agent 调用与交接

- 每批任务按 [miku-clients](.agents/skills/miku-clients/SKILL.md) 区分客户端、模型和桌面会话。产品预检自动盘点本机版本与已核验的 DSH 配置。规则维护手动执行同一盘点，便于在未知版本时修复。独立复测可使用当前客户端已授权的隔离执行器，记录真实执行方，不把只读复核当作测试派单。

- 不猜 CLI、可执行路径、模型或 provider；`.team/work.ps1 -Agent` 只是身份与分支标签，不是启动器。跨 App 调用只用本文件、[自动交接](.team/relay/auto-handoff.md)、[分工与辅助入口](.team/relay/pilot.md)和[接力手册](.team/relay/README.md)中已核实的入口；不另建调度器、MCP 或第三方路由插件。
- 入口以本机只读探测为准。MiniMax Code 桌面会话当前无已验证自动入口，保持人工 GUI；官方独立 CLI（@minimax-ai/code 0.9.3）已在 pc-b 按 miku-clients 验证固定互调探针，仅开放已核验范围，不派发写入任务，不反向调用 Codex；其官方 API 只按[分工](.team/relay/pilot.md)用于 M4 视觉审查，不等于 Agent 交接。DSH 自动续跑与只读审查分别按[自动交接](.team/relay/auto-handoff.md)和 [review.md](.team/relay/review.md)执行，不改隔离模板指纹。
- 仅 DSH 正式只读审查的进程等待超时允许按 [review.md](.team/relay/review.md) 自动缩包并切换独立隔离会话一次。备用回包校验后由 owner 自动复验并接续原 PR，无需用户触发。其他入口失败一次即停：保留原始错误并写入交接文档或 PR；缺凭据、未登录、找不到入口、权限不足、配置指纹不符或协议不兼容时，不换命令、模型、provider 或 App 重试。
- pc-a 的本机入口表、只读探测命令与故障记录见 `D:\agent\dsh\AGENT-HANDOFF.md`；其他设备按本机实测，不照抄绝对路径。探测只用于确认入口，不替代仓库的预检、自动交接或审查流程。

## 工作边界

收到一项或多项需求时，主动按规模、模块、关联度、依赖与上下文价值分类。默认聚合用户提出的相关小项，复用有效会话，统一或分阶段规划、串行实现。无关项分开，大项独立规划。重大架构变化或依赖不明先说明依据，简单低风险修改可直接做。讨论转实现以用户授权为界，不自行扩项。裸指令“先获取新需求”只接队首。按 [NEXT](.team/NEXT.md) 核对范围和停止点。

- 每台电脑仅一份规范仓库 D:\agent\ai\software\miku-bangumi。先 git fetch origin --prune，检查 git status -sb，干净 main 才能只快进同步。失败即停。核对最新入口、队列、GitHub 在途 PR 与当前需求。切设备或账号前按手册确认旧会话及自动化停止。
- PowerShell 7 在规范根运行 .team/team.ps1 status；部署、切换主控或修改安装控制前按实时身份和代次运行 .team/team.ps1 check -As <本人> -Generation <代次>。主控不符即停，仅用户要求时由旧主控 switch。产品任务的创建、接管、合并由任一 Agent 按本文件、[接力手册](.team/relay/README.md)和 `check.ps1` 执行，不以 `control.json` 的 lead 限制开发。
- 新任务用 .team/work.ps1 new -Agent <本人> -Task <任务>，仅在 .agents/worktrees/<设备>-<本人>-<任务> 的同名分支开发。明确范围，按具体路径审阅、暂存、提交，work.ps1 publish 后走 PR。需要同步时 work.ps1 sync -Agent <本人> -Task <任务>，重测冲突处理。接管原 PR 见手册。
- 不切换或直接写规范 main，不直推 main、强推、改写历史、批量暂存、reset、clean、stash、restore 或碰他人现场。安装版仅用户要求实机交付时部署。隔离测试，保护用户数据。凭据、订阅、下载、日志、缓存、会话、本机控制和任务状态不入 Git。见 [安全边界](.team/workbench/docs/security.md)。
- 跨模块检索先用 & 'D:\agent\ai\projects\rag\search.ps1' '标识符'，不可用则 git grep。按需读取。新需求追加稳定编号，更新 .team/requirements.md 原条目中的证据、未决项和验收状态。

## Bug 优先级与排期（REQ-040）

补充或调整[队列](.team/relay/queue.json)时先查[需求台账](.team/requirements.md)中的故障，按用户实际受阻程度排序。用户明确指定的次序优先。同一问题取最高适用级别，按影响范围、发生频率、是否为新回归、绕行成本依次判断先后。

| 优先级 | 判定与示例 |
| --- | --- |
| P0 紧急 | 误删或覆盖文件、订阅或进度不可恢复、普遍无法启动或持续崩溃。先停止有风险的操作，保护现场和数据。 |
| P1 高 | 下载、追番或正常使用的关键步骤受阻。包括无法起下、坏种卡死、重连不恢复、误停旧任务、重复下载、漏集、主界面无响应。 |
| P2 常规故障 | 已有功能出错但有可靠绕行，如单个入口失效而其他入口可用。仍优先于工程优化和新功能。 |
| P3 工程优化 | 优先能解除阻塞、减少重复工作或降低回归风险的构建、测试、架构与代码结构改进，写明受益需求和验证方法。 |
| P4 新功能 | 增加原先没有的能力。 |
| P5 体验微调 | 配色、间距、图标等不妨碍操作的改动。遮挡按钮导致无法操作时按实际阻断程度升为故障。 |

- 先查重并关联原 REQ。记录版本、环境、预期与实际、最小复现、影响、绕行办法、级别与理由。不能稳定复现就标“待调查”，保留风险级别，补脱敏证据。站点超时或零种本身不足以认定程序有 Bug，检查能否恢复、提示和保护原任务。
- 每次只修一个根因。优先用隔离样例复现失败，补回归测试，再做最小修复。验证原例、相邻功能和失败路径，下载类检查重启、重试去重、原任务与文件安全。无法自动化时写明替代验证和缺口。PR 和台账分别记录测试、合并与实机状态。
- 发现 P0 立即止损，P1 在当前安全提交点优先复核。需要改派时保留原 PR 与现场，按接力手册记录阻塞或交接，用排期 PR 更新队列及必要的路由校验再接单。严禁跳项、并行修复或夹带无关改动。常规排期保留在途项和暂停项。

## REQ-001 开发需求 001 · 开源复用优先，UI 设计有据可查

适用于 GPT / Codex、DSH 和 MiniMax。新功能、架构调整和 UI 改版在定方案前先做调研。

- 工程选型先搜 GitHub，尽量比较多个相关开源项目。读关键源码、测试和文档，弄清模块边界、数据流、异常处理及取舍。优先复用成熟组件，按米库追番的实际需求组合、适配和优化。确需自研时说明现有方案的具体缺口，避免重复造轮子。
- UI 审美与交互可参考开源应用、设计系统、技术文章和研究论文。结合真实使用场景说明布局、配色、层级和动效的依据，用原型、截图对比或操作测试验证，避免仅凭个人想象定稿。
- 在方案或交接中附来源链接，简述借鉴了什么、改了什么、如何验证。复用代码、图标、字体等前核对许可、署名和分发要求。
- UI 设计/视觉检查在定稿与合并前必须实际调用 MiniMax M4 并按 [调用说明](.team/workbench/docs/minimax-ui-review.md) 留证（默认 effort high；不要用 M Plan/Go Plan 或其他模型替代；记录模型、effort、截图、用量、发现/采纳与日志路径）；未调用或仅 owner 自查不得记为完成 UI 审查，除非脚本实跑失败并记录回退。
