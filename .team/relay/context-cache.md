# 上下文与缓存稳定性（2026-12-28 晚复核）

适用范围：REQ-040 单需求单线程接力。目标：减少无效上下文和缓存失效，不引入未审阅的第三方插件、钩子或守护进程。

## 结论

1. **不安装第三方“缓存/上下文”插件。** Codex 自身已经使用稳定的线程/前缀缓存；目前没有证据表明第三方 Codex 插件能提高服务端 prompt cache 命中率，反而常见“加 hooks、加 skill、加 MCP、改写/裁剪历史”会增大初始上下文或破坏前缀复用。先保持原生缓存路径。
2. **关闭 Codex App 的 ambient suggestions（后台建议）。** 该功能会在启动/空闲时发起模型请求，可能大量消耗额度；本机 2026-12-28 17:10 前 `~/.codex/config.toml` 的 `[desktop] ambient-suggestions-enabled` 为 `true`，已改为 `false`。pc-b 也要设置并重启 Codex。`relay/check.ps1` 会检查本机配置，发现重新开启会报错。
3. **缓存的大头是稳定前缀和同一方向的工作，而不是某个插件。** 官方 `keep-prefix-unchanged` 说明缓存从请求开头比对：中途换模型/推理档位、增删工具/skill/插件、改写或事后截断旧工具输出，都可能让后续上下文无法复用；应稳定模型与档位、避免中途改上下文结构、把长输出在首次发送前就限长或落盘。
4. **保持当前会话策略。** 每项用新的 medium 单线程会话；不恢复旧的三路/夜间大线程；50% 准备、60% 交接；不长时间空闲后再往旧大线程里追加消息（缓存可能已过期）。每项一个工作项、尽量短上下文，本身比任何插件更稳。
5. **不改未验证的阈值。** `model_context_window`、`model_auto_compact_token_limit`、`tool_output_token_limit` 保持默认；当前 50/60 手动交接应先于 90% 自动压缩。若要调，按单变量小样本测量后再决定，不能凭感觉改大窗口。
6. **可选诊断，不是依赖。** `agenttrace`（`luoyuctl/agenttrace`，MIT，本地读取会话日志）可查看 token/cache/慢请求；本机未安装，不作为开工前提。可用现有 Codex 用量/会话 token 数据记录每项成本；无数据就写未知，不猜。

## 本机设置（pc-a）

- `C:\Users\M-23804C\.codex\config.toml` 的 `[desktop] ambient-suggestions-enabled = false`（2026-12-28 17:10 修改；修改时 Codex 无运行进程）。
- `model = "gpt-6.3-astra"`、`model_reasoning_effort = "medium"` 未改；不新增第三方 plugins/hooks/MCP。
- `composer-auto-context-enabled` 已为 `false`；`personalizedSuggestionsEnabled` 仍为 `true`。OpenAI Help 的 Composer predictions 说明其不额外计费/不占额度，如不需要可在 Settings → General → Composer 关闭 **Show predictions**；它不是 ambient suggestions。
- 最近 12/27–12/28 的本机会话日志未检到 `ambient_suggestions` 事件（不代表以后不会触发；配置原为 true，上游报告有启动即大量 token 的案例）。

## 插件/技能评估（2026-12-28，Linux.do + GitHub 检索）

| 候选 | 类型/热度/许可 | 结论 | 原因 |
|---|---|---|---|
| [GreenLv/codex-context-guard](https://github.com/GreenLv/codex-context-guard) | Codex plugin（9 个 hooks、Python 3.10+、Apache-2.0；5★；0.19.2，12-26 更新） | **暂不安装** | 它保护的是 `/compact` 后未完成要求和证据连续性，不是缓存命中优化；会常驻 hooks、额外上下文/本地状态。当前是每项新会话 + 50/60 交接，极少触发 compaction；5★ 且新，先在隔离 profile 验证才考虑。它要求插件/hook 信任、Windows 支持存在但复杂。 |
| [TIR3D4/codex-context-optimizer](https://github.com/TIR3D4/codex-context-optimizer) | 自动项目指导/上下文压力监控；0★；MIT；10-04 更新 | **不安装** | 只有 0★、无社区验证；安装方式是 `irm ...` 后接 `iex`，会写入项目引导/上下文文件；无法证明降低总成本或稳定缓存。 |
| [justmytwospence/codex-cache-guard](https://github.com/justmytwospence/codex-cache-guard) | Codex CLI hooks；0★；MIT；10-14 更新 | **不安装** | 只在“可能 miss”时先拦住一次提示；不能保温，无法提高命中率；依赖 Unix `$SHELL`/Node hooks（Windows 不适用），0★。它自己也说明缓存 TTL 不公开、空闲时间不能可靠预测。 |
| [repozy/superpowers-optimized](https://github.com/repozy/superpowers-optimized) | 大型 plugin/skill 套件；149★；MIT | **不安装** | 24 个 skills + 11 hooks + 记忆栈；README 自己建议禁用其他插件/AGENTS。与本仓库精简规则冲突，可能增加上下文和触发冲突；其 Codex hook 仅部分 parity。 |
| [skerr92/CondensedContext-Skill](https://github.com/skerr92/CondensedContext-Skill) | 仓库记忆 skill；1★；未见许可证元数据 | **不安装** | 另建记忆图和 sidecar，与 relay/queue/requirements 重复，没有许可证元数据，非缓存优化。 |
| [OnlyTerp/prompt-cache-skills](https://github.com/OnlyTerp/prompt-cache-skills) | prompt-cache 审计/技能集；119★ | **仅参考** | 其审计结论：Codex CLI 的稳定 `thread_id` 缓存设计已正确，列“no skill; reference implementation”；Codex Desktop 无已验证的缓存 bug。不要为 Codex 套用其他 harness 的补丁。 |
| [cortexkit/magic-context](https://github.com/cortexkit/magic-context)、[JuliusBrussee/caveman](https://github.com/JuliusBrussee/caveman)、rtk | OpenCode 插件/输出风格/CLI 代理 | **暂不引入** | 混用 harness；caveman 主要省输出（旧三路输出仅约 0.26%）；rtk 对命令输出收益依工作负载差异大（Linux.do 有 0.6% 的样本）；都会增加命令改写/工具层风险。 |
| [luoyuctl/agenttrace](https://github.com/luoyuctl/agenttrace) | 本地 CLI/TUI 诊断；165★；MIT | **可选** | 只读本地会话，审计 token/cache/成本/慢请求；不是插件，不自动改 Codex。需要时再装，不作为开工条件。 |
| Context7 / Serena / 其他 MCP | 外部检索 MCP | **不因缓存引入** | 会增加 tools/skill 初始上下文；只有在明确检索缺口且收益可测时评估，不默认加。 |

### 额外注意

- Codex App 的 `ambient-suggestions-enabled` 是 App 设置，和 Codex CLI 的 config 不完全共享；`codex app` 的“建议提示”可能在设置搜索里也看不到。改 `~/.codex/config.toml` 后按官方 issue 的建议重启客户端。
- 不要把“加快”理解成 `fast`/高推理/1M 窗口；Fast 模式、auto-review、建议提示可能产生额外请求或额度消耗（Linux.do 用户实测）。本仓库固定 medium、按项新会话、关闭 ambient；不默认改其他档位或窗口。
- 任何第三方插件都要核对：Windows 支持、许可证、维护活跃度、hooks 是否改写前缀/历史、是否会额外发模型请求、失败是否 fail-open、如何彻底卸载。没通过前不装到主环境。

## 运行时规则（每次开工前）

1. `relay/check.ps1` 必须通过；它要求 `[desktop] ambient-suggestions-enabled = false`，发现 `true` 停止并先修正/重启 Codex。
2. 不安装、不禁用或重排 plugins/hooks/skills；当前只保留已装官方插件与本地 `source-inspect`。不往 `~/.codex/hooks.json` 添加未经审阅的上下文钩子。
3. 固定模型 `gpt-6.3-astra` + `medium`；不在会话中切 high/fast/其他模型。REQ-040 的 medium 固定策略继续有效。
4. 一次触发只做一个工作项，用新会话；不恢复旧的三路/夜间线程。长时间空闲后的旧大线程不直接续聊，优先读 PR/queue 后在**新**会话继续。
5. 读代码/日志前先限定范围；长输出写文件后只读相关段，命令输出设上限；不要把整篇 requirements、日志、历史对话全部喂入。不要事后裁剪/改写已发送的工具输出（会改变前缀），应在首次发送前就限长；确需缩小上下文时用交接/compaction 而非手工改历史。
6. 50% 准备、60% 交接；不依赖自动压缩。自动压缩/窗口/工具输出阈值保持默认，除非有按项对照数据并单独评审。
7. 可选记录每项：模型/档位、触发次数、输入/输出/缓存可见值、复查次数、交付结果；无读数写未知。先做小样本对照，再谈插件/阈值优化。

## 依据

- OpenAI：[Prompt caching](https://developers.openai.com/api/docs/guides/prompt-caching)、[Keep prefix unchanged](https://developers.openai.com/zh-Hans/api/docs/guides/keep-prefix-unchanged)、[Config sample](https://developers.openai.com/codex/config-sample)（`model_auto_compact_token_limit`、`tool_output_token_limit`）；[Composer predictions](https://help.openai.com/en/articles/20001601-composer-predictions)（不额外计费/不占额度）。
- OpenAI Codex issues：[#30390](https://github.com/openai/codex/issues/30390)（ambient_suggestions 约 70k 后台 token）、[#37445](https://github.com/openai/codex/issues/37445)（后台 suggestion 消耗周限，`ambient-suggestions-enabled=false` 后稳定）、[#25302](https://github.com/openai/codex/issues/25302)（启动建议耗 token，配置关闭）、[#25274](https://github.com/openai/codex/issues/25274)（Desktop 界面找不到该开关）、[#48833](https://github.com/openai/codex/issues/48833)（启动 ambient 产生约 291k token 的报告）。
- Linux.do：[ambient 关闭经验](https://linux.do/t/topic/2385846)、[应用更新后的隐藏 token 大户](https://linux.do/t/topic/2185207)、[18K token/技能过多](https://linux.do/t/topic/2220035)、[上下文管理与压缩阈值](https://linux.do/t/topic/2778875)、[Codex 记忆/压缩](https://linux.do/t/topic/2837333)、[缓存命中与账号/路由](https://linux.do/t/topic/3036443)、[prompt-cache 讨论](https://linux.do/t/topic/3198152)、[省 token 工具讨论（含 rtk/caveman）](https://linux.do/t/topic/2217295)、[RTK 实测差异](https://linux.do/t/topic/2119889)。
- 开源实现：[agent-workflow-toolkit](https://github.com/thanatusdev/agent-workflow-toolkit)（上下文预算/交接思路）、[GreenLv/codex-context-guard](https://github.com/GreenLv/codex-context-guard)、[prompt-cache-skills](https://github.com/OnlyTerp/prompt-cache-skills)、[agenttrace](https://github.com/luoyuctl/agenttrace)。

## 验收

- [ ] pc-a 与 pc-b 的 `[desktop] ambient-suggestions-enabled` 都为 `false`，并已重启 Codex 后核对实际无后台建议请求。
- [ ] 本机/远端未新增第三方缓存/上下文 plugins、hooks 或 MCP；`relay/check.ps1` 通过。
- [ ] 下一次单线程工作项仍使用新 medium 会话、固定模型/档位、每项一个工作项；没有切换模型/档位或恢复大线程。
- [ ] 没有为“省 token”改写历史/截断旧工具输出；长输出源头上限。
- [ ] 至少记录一项实际 token/缓存数据（可见时）；不可见则记录未知。比较后续同类项成本，不凭体感判断插件效果。
