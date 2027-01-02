# 主开发与辅助审查

DSH 与 M4 审查的瞬态重试、版本安全适配与停止条件以 [REQ-093](review.md) 为准。统一通过 [M4 入口](../workbench/docs/minimax-ui-review.md) 优先选择订阅。授权、余额、凭据或核验失败不得换通道或用自查通过。

[路由](routing.json) 允许 Codex、MiniMax、DSH 任一 Agent 担任主开发：接队首、写代码、跑项目验收、更新台账和合并。同一时刻仍只允许一个主写者、一个在途 PR。按[手册](README.md)核对在途、唯一写入者和旧写入者，再运行 `.team/relay/check.ps1 -Agent <本人>`；分支 owner 由 `pc-<设备>-<agent>-<任务>` 中的 agent 识别，在途 PR 只由该 owner 继续。辅助意见不触发主控切换、调队或第二个开发会话。

## 调用规则

| 角色 | 调用方 | 规则 | 输入与边界 | 结果处理 |
| --- | --- | --- | --- | --- |
| 主开发 | 任一 Agent | 只接队首，使用独立 worktree/分支；`check.ps1 -Agent <本人>` 通过后开工 | 唯一写入者；不改他人工作树 | 实现、测试、PR、台账、合并 |
| 代码审查副手 | owner 调用 DSH | 按[只读代码审查](review.md)运行 `review-dsh.ps1 -Scope ...`；隔离、无工具、只读、固定提交；本机 headless 不可用时可用严格只读 DSH 子智能体（见 review.md） | 仅发送已脱敏的选定 diff 与必要契约；最多 8 个文件、12000 个 UTF-16 单元 | DSH 不回写；owner 复现、复验并记录，不替代测试与审批；不得跳过 |
| UI 与视觉审查副手 | owner 调用 MiniMax | **优先使用 M Plan/Go Plan 订阅额度调用 MiniMax-M4（官方 MiniMax Code 客户端/CLI；见[调用说明](../workbench/docs/minimax-ui-review.md)）；只有 M Plan/Go Plan 额度不足或不可用时，才用 `.team/relay/minimax-review.ps1` 调本机官方 API Key 兜底**；不用其他模型替代；先给目标、尺寸、交互限制请其比较布局，再用同版脱敏截图查层级、对齐、裁剪、主题、DPI 与操作语义 | 只发同版脱敏截图与界面状态（一次 ≤4 张）；不传仓库、账号、订阅、日志、API Key | 只取可验证建议；文本建议不算看图验收，owner 复验并记录模型、用量、发现与采纳 |

- 同一 Agent 担任主开发时，辅助端须是独立会话、独立实例或只读隔离入口，不能由主写会话自审代替；owner 复验并记录。**UI 需求必须实际调用 MiniMax M4 并留证；仅 owner 自查不算完成 UI 审查**（只有 M Plan/Go Plan 与官方 API 兜底都实跑失败才按下条回退）。
- MiniMax 视觉审查模型固定 `MiniMax-M4`；**优先使用 M Plan/Go Plan 订阅额度**（通过官方 MiniMax Code 客户端/CLI，正式设计/合并前审查默认 high，快速初筛/迭代可 medium，max 仅复杂多屏/多约束且 high 不足，low 仅 Probe/极简）；**只有 M Plan/Go Plan 额度不足或不可用时，才用本机官方 API Key（`%USERPROFILE%\.minimax\config.yaml` 的 `api.minimax.cn/anthropic` custom provider）与 `.team/relay/minimax-review.ps1` 兜底**（依据见 [调用说明](../workbench/docs/minimax-ui-review.md)）。记录实际通道、模型、effort、截图数/主题/DPI、可用的 input/output tokens 或 M Plan/Go Plan 用量/额度、发现、采纳理由与日志路径；官方 API 记录 endpoint 与 tokens，M Plan/Go Plan 记录会话/日志与可得额度信息，缺失字段写未知。**不要用其他模型或未核实模型代替约定的 M4 调用；不得混写两条通道的用量口径。** 当前官方 [deepseek-flash](https://api-docs.deepseek.com/updates/) 对应 V4.1 Flash 1214，别名可能更新，变化后核实版本。
- 不向辅助端开放写入、派单或主控权限，不传用户数据或凭据。**只有 M Plan/Go Plan 通道与官方 API 兜底都实跑失败**（含 M Plan/Go Plan 额度不足且官方 API 缺配置/Key、HTTP 错误、超时）或 **DSH 的 headless 与严格只读子智能体都实跑失败**时，才说明实际命令、错误与缺口并由 owner 复验；不得以“无法核实接口/没有额度”未经尝试直接跳过，不得伪造调用或用其他模型冒充 M4。M Plan/Go Plan 额度不足时先记录额度错误，再回退官方 API，不得直接跳过或换模型。数字、范围和用量未知就写未知；审查不代替测试、审批和实机反馈。

REQ-003 验证窄窗、明暗、高 DPI、同步语义。REQ-014 保留简繁、连写英文、异季、错集正反例与防自动替换验收。
