# 先获取新需求

先区分讨论、规则维护与产品开发。只讨论时不写代码。复杂分组按需用 [miku-scope](../.agents/skills/miku-scope/SKILL.md) 划分范围。明确仅做一项时收尾即停。保持后台建议关闭，按[上下文管理](relay/context-cache.md)选择复用、压缩或交接。

排期先按 [Bug 优先级](../AGENTS.md) 核对数据安全、下载和正常使用故障。执行仍以合入队列为准，发现紧急问题按规则止损和调序。

产品顺序见 [REQ-041 与单端播放规划](workbench/docs/remote-updates.md)。先保障现有追番、下载速度和播放，控制纯优化范围。改动安装路径、版本或持久化时保持升级兼容。进入 REQ-041 前核对基础验收，开工时重新调研并实测选型，完整 Wizard 仅为候选。每次基础功能收尾按 REQ-043 核对小范围试用条件，达标立即通知用户。基础稳定后优先做 REQ-042 同机边下边看，早于一般架构优化、REQ-041 和所有多端功能。缺失证据记录待验，阻断问题先按 REQ-040 调序。

1. 按 [AGENTS](../AGENTS.md) 同步并核对主控与路由。先读 [接力手册](relay/README.md) 的预检段，查 GitHub 全部开放 PR 和 [队列](relay/queue.json)。确认旧写入者已停，读 [routing.json](relay/routing.json)，按[分工](relay/pilot.md)运行 `.team/relay/check.ps1 -Agent <本人>`。任一 Agent 均可接队首；在途 PR 只由分支 owner 继续，其他 Agent 不跳项。
2. 优先恢复唯一在途项（PR 描述含 MIKU-RELAY-V3）。否则按队列逐个查询 GitHub，已合并残留只按手册补收尾并停。已关闭未合并、无法核实、在途与队首不符、多个在途或意外分支均停下核对。无剩余项就报告空队列。禁止按编号、旧优先级或上次聊天猜测。确认无在途后运行 `pwsh -NoProfile -File .team/relay/chain.ps1 next`；自动 goal 会话按 `next`/`advance` 动作继续，不等待逐项确认；返回 `blocked` 就按原因停，不跳项。
3. 只读当前台账条目和相关文件。高风险先写短规格，明确依赖、验收和回退。实现并隔离测试后，按 diff、边界与失败路径二次复核。UI 设计和视觉检查**必须实际调用 MiniMax M4**（优先 M Plan/Go Plan 订阅额度，通过官方 MiniMax Code 客户端/CLI；只有额度不足或不可用时才回退官方 API Key / `.team/relay/minimax-review.ps1`；正式审查默认 high，快速初筛可 medium；不要用其他模型替代；记录实际通道与用量；见[调用说明](workbench/docs/minimax-ui-review.md)），**产品代码、UI/视觉与规则脚本改动必须按 [DSH 辅助审查](relay/review.md) 实际调用 DSH 只读审查**（`review-dsh.ps1` 或严格只读子智能体，不得跳过；仅纯文案/文档机械整理可自查），owner 复验；MiniMax 须 M Plan/Go Plan 与官方 API 兜底都实跑失败、DSH 须 headless 与严格只读子智能体都实跑失败才可回退并记录命令/错误；角色调用规则见[分工](relay/pilot.md)。
4. 每项按手册收尾。阻塞、主开发限流或授权耗尽即停止。用户提出的相关小项默认归为同一功能块，无需逐项确认。块内，前项合并同步后从第 1 步重验。同一需求链完成节点转入后续需求时，会话名保留已完成 REQ 并追加后续编号，不覆盖旧编号。当前项合并并同步 main 后运行 `pwsh -NoProfile -File .team/relay/chain.ps1 advance`；自动 goal 模式下不等待用户逐项确认：同链 `continue` 留在会话并继续（达到交接阈值时按插件提示交接），换链 `start` 时用返回标题调用 `session_handoff` 交接新会话（不可用或失败则停下报告），插件自动迁移 goal。`session_handoff` 必须作为该 step 唯一工具调用；交接后旧会话后续工具被插件拒绝、当前 turn 仅收尾。`blocked`、队首/剩余成员变化、复核或检查失败先停下核对，禁止自动清队或 `-Replan`。新队首超范围、依赖变化、紧急插队或换 owner 同样停下。确需新会话而自动交接不可用时，给出交接摘要并提示用户切换。完整流程见[自动交接](relay/auto-handoff.md)。
