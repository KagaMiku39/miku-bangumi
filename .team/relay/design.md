# REQ-040 决策记录 · 2026-12-28

## 补充决策：一个固定档位，按需串行交接

日常一个 medium 会话足够。保留两遍检查，取消同会话临时升降档。独立 high 仅用于已确认的难题，目的是限制范围和交接成本。新会话需要重建上下文，不能保证复用旧缓存。不给每项安排两个会话；不启用额外插件。除 2026-12-28 晚复核关闭 ambient suggestions 外，不修改全局模型/上下文配置（见下文“上下文与缓存”）。

- [OpenAI 缓存机制](https://developers.openai.com/api/docs/guides/prompt-caching)和[保持前缀](https://developers.openai.com/api/docs/guides/keep-prefix-unchanged)说明请求级强度变化可能改变前缀。支持的模型可追加 configuration_update。[Codex 实现](https://github.com/openai/codex/blob/main/codex-rs/core/src/session/reasoning_effort.rs)区分原请求档位和后续更新。开关状态不能证明某次实际请求命中。
- [Linux.do 讨论](https://linux.do/t/topic/2965399)涉及旧版开关和切档效果。[Windows 案例](https://github.com/openai/codex/issues/35416)报告切档后单次命中率从 99.9% 降至 9.7%，随后恢复至 97%，请求间隔也可能影响结果。[另一份反馈](https://github.com/openai/codex/issues/47843)质疑部分模型切档后的实际效果。没有证据证明所有版本必然失效。若后续有可比数据，记录模型、版本、请求间隔、缓存及总输入量，按每个完成项比较成本。
- [Codex 指令加载](https://developers.openai.com/codex/guides/agents-md/)发生在运行开始时。启动时加载的本地规则可能早于本轮 fetch，所以同步后显式重读规范 main，禁止根据旧分支或对话记忆选项。

## 第一遍，适用性与成本

单人两机串行时，一次一个工作项可行。一次点击处理整队会让旧上下文、重试和误选项累积。需求核对与开发串行，高风险才先写短规格。无需独立需求线程、调度器、数据库或轮询。只参考机制，未引入第三方代码和依赖。

| 资料 | 借鉴与省略 |
|---|---|
| [Spec Kit](https://github.com/github/spec-kit) 与 [Agent Workflow Toolkit](https://github.com/thanatusdev/agent-workflow-toolkit) | 规格、任务、实现分步，一项一树。保留手工交接，不装 CLI 或 Orca。 |
| [Symphony 规范](https://github.com/openai/symphony/blob/main/SPEC.md) 与 [调度源码](https://github.com/openai/symphony/blob/main/elixir/lib/symphony_elixir/orchestrator.ex) | 开始前对账。长期进程的认领、并发及重试不适合手动单项。 |
| [Beads](https://github.com/steveyegge/beads) | 显式可做队列。原子认领依赖共享状态，不能证明旧进程已停，不加第二套任务库。 |
| [Aider 提交](https://github.com/Aider-AI/aider/blob/main/aider/repo.py) 与 [测试](https://github.com/Aider-AI/aider/blob/main/tests/basic/test_repo.py) | 限定提交文件，拒绝自动收集全部脏文件。 |
| [Git 工作树](https://git-scm.com/docs/git-worktree) 与 [重复检出测试](https://github.com/git/git/blob/master/t/t2400-worktree-add.sh) | 沿用设备前缀与 work.ps1。旧分支被占用就独立检出冻结提交，不强制复用。 |
| [Codex 指南](https://developers.openai.com/cookbook/examples/codex/codex_prompting_guide) 与 [Anthropic](https://www.anthropic.com/research/building-effective-agents) | 持久约定集中 AGENTS，简单串行优先。medium 和 50/60 是本项目策略。 |
| [GitHub Draft](https://docs.github.com/en/pull-requests/how-tos/create-pull-requests/changing-the-stage-of-a-pull-request) 与 [保护分支](https://docs.github.com/en/repositories/configuring-branches-and-merges-in-your-repository/managing-protected-branches) | PR 作唯一在途记录，尊重实际审批要求，取消额外跨机互审。 |

## 第二遍，故障与反例

- [Linux.do](https://linux.do/t/topic/2278528) 有压缩后漏约束的反馈，[博客园](https://www.cnblogs.com/tech-shrimp/p/19954618) 讨论压缩与清空。只读单条需求、变更及失败证据。快照放 PR 描述，避免文件自引用和双份交接状态。已合并判断优先于队列，关闭未合并不能跳过。
- [HN 实践](https://news.ycombinator.com/item?id=49789356) 显示并行工作树能隔离文件，仍会出现意图冲突。双击可能越过本地检查。用户确认、再读远端、拒绝非快进、按 SHA 合并降低风险，不能提供互斥保证。若改为多人无人值守，需另评估原子认领。
- [Codex #15384](https://github.com/openai/codex/issues/15384) 报告切号后遥测身份滞后。界面核对、完全重启和手动确认仍必要。社区个案只作为失败场景。
- 停旧入口和调度，保留停止工具、日志与现场。#2/#18/#19 已失去流程用途，#4 是含产品改动的未验收快照，仅关闭保留原分支。旧 DSH 草案不合并。pc-b 独立验收。
- 节省额度尚待测量。每项记录触发次数、输入量（可见时）、复查结果和可验收交付数。对比同类任务每项成本，不能从旧批次推断推理档位因果。

## 2026-12-28 晚 · 上下文与缓存复核（REQ-040）

用户要求检索 Linux.do/GitHub 上可优化上下文与缓存命中的 Codex 插件后，补充决定：

- **不安装第三方缓存/上下文插件或 hooks。** 现有 Codex 的稳定线程/工作项会话路径已经使用原生缓存；额外插件常见地增加 skills/MCP/工具定义、改写历史或截断旧工具输出，反而可能加大上下文或破坏前缀复用。候选（Context Guard、Context Optimizer、codex-cache-guard、Superpowers Optimized、CondensedContext、prompt-cache-skills 等）的评估见 [context-cache.md](context-cache.md)：要么不是缓存优化、要么 0–5★/Windows 不适配/与精简规则冲突，均暂不安装。
- **关闭 Codex App ambient suggestions。** 它会在启动/空闲时自动发模型请求，可能显著消耗额度；pc-a 的 `config.toml` `[desktop] ambient-suggestions-enabled` 已从 `true` 改为 `false`；`relay/check.ps1` 会检查。pc-b 同样处理。Composer predictions 官方说明不额外计费/不占额度，可选在 Settings → General → Composer 关闭。
- **缓存卫生优于调参。** 固定模型/档位；不中途增删 plugins/hooks/skills 或切换模型；一项一新会话；长时间空闲后的旧大线程不直接续聊；长输出在首次发送前限长/落盘；不要事后改写/截断旧工具输出；50/60 人工交接先于自动压缩。窗口/自动压缩/工具输出阈值保持默认，除非有按项对照数据。
- 细节、证据、候选表和运行时规则见 [context-cache.md](context-cache.md)。本决策不改变 REQ-040 的单工作项、medium 固定与两遍检查规则。
