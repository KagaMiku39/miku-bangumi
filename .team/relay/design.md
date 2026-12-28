# REQ-040 决策记录

> 2026-12-29 后续授权：用户允许 DSH goal + Session Handoff 适配插件驱动无人值守逐项续跑与按需交接。本记录中“无需独立调度器/数据库/轮询”的早期结论仍指不引入第二套任务库、常驻夜间调度或外部守护；当前实现与边界见[自动交接](auto-handoff.md)。

## 功能块与证据边界

以相关性和依赖决定规划及会话，以可验证变更决定提交，以队首和 owner 决定写入。多项需求共用计划不授予跨队列写权限。避免为缓存堆叠无关任务，也避免反复重建同一模块的认知。

- 官方实践。[Codex 长程案例](https://developers.openai.com/blog/run-long-horizon-tasks-with-codex)按里程碑验证。[Claude Code 最佳实践](https://code.claude.com/docs/en/best-practices)按复杂度规划并隔离无关任务。[Skills](https://developers.openai.com/codex/skills)按需加载。同步后仍重读入口。
- 技术机制。[OpenAI](https://developers.openai.com/api/docs/guides/prompt-caching)与[Anthropic](https://platform.claude.com/docs/en/build-with-claude/prompt-caching)分别说明前缀复用与用量。不能把 API 读写价格、缓存时长套给另一模型或桌面额度。[Prompt Caching Is Everything](https://claude.dev/blog/lessons-from-building-claude-code-prompt-caching-is-everything/)仅作工程经验。[Codex 压缩实现](https://github.com/openai/codex/blob/main/codex-rs/core/src/compact.rs)说明历史会变换，需要复核约束。
- 研究。[Lost in the Middle](https://arxiv.org/abs/2307.03172)考察位置效应，[Chroma Context Rot](https://www.trychroma.com/research/context-rot)考察长度与干扰。任务和模型不同，无法推出本项目统一阈值。[Anthropic 多 Agent 案例](https://www.anthropic.com/research/multi-agent-research-system)报告研究任务收益与额外消耗，强依赖代码不能直接类推。
- 社区经验。[LINUX DO](https://linux.do/t/topic/2708428)、[Reddit](https://www.reddit.com/r/ClaudeCode/comments/1x9a6kc/)和[HN](https://news.ycombinator.com/item?id=49300800)分别提醒长会话干扰、压缩取舍和重复读取成本。采用[按任务对照](context-cache.md)，没有本仓库实测收益。

## 第一遍，适用性与成本

单人两机串行时，一次一个工作项可行。一次点击处理整队会让旧上下文、重试和误选项累积。需求核对与开发串行，高风险才先写短规格。无需独立需求线程、调度器、数据库或轮询。只参考机制，未引入第三方代码和依赖。

| 资料 | 借鉴与省略 |
|---|---|
| [Spec Kit](https://github.com/github/spec-kit) 与 [Agent Workflow Toolkit](https://github.com/thanatusdev/agent-workflow-toolkit) | 规格、任务、实现分步，一项一树。保留手工交接，不装 CLI 或 Orca。 |
| [Symphony 规范](https://github.com/openai/symphony/blob/main/SPEC.md) 与 [调度源码](https://github.com/openai/symphony/blob/main/elixir/lib/symphony_elixir/orchestrator.ex) | 开始前对账。长期进程的认领、并发及重试不适合手动单项。 |
| [Beads](https://github.com/steveyegge/beads) | 显式可做队列。原子认领依赖共享状态，不能证明旧进程已停，不加第二套任务库。 |
| [Aider 提交](https://github.com/Aider-AI/aider/blob/main/aider/repo.py) 与 [测试](https://github.com/Aider-AI/aider/blob/main/tests/basic/test_repo.py) | 限定提交文件，拒绝自动收集全部脏文件。 |
| [Git 工作树](https://git-scm.com/docs/git-worktree) 与 [重复检出测试](https://github.com/git/git/blob/master/t/t2400-worktree-add.sh) | 沿用设备前缀与 work.ps1。旧分支被占用就独立检出冻结提交，不强制复用。 |
| [Codex 指南](https://developers.openai.com/cookbook/examples/codex/codex_prompting_guide) 与 [Anthropic](https://www.anthropic.com/research/building-effective-agents) | 持久约定集中 AGENTS，简单串行优先。按风险确定规划深度。 |
| [GitHub Draft](https://docs.github.com/en/pull-requests/how-tos/create-pull-requests/changing-the-stage-of-a-pull-request) 与 [保护分支](https://docs.github.com/en/repositories/configuring-branches-and-merges-in-your-repository/managing-protected-branches) | PR 作唯一在途记录，尊重实际审批要求，取消额外跨机互审。 |

## 第二遍，故障与反例

- [Linux.do](https://linux.do/t/topic/2278528) 有压缩后漏约束的反馈，[博客园](https://www.cnblogs.com/tech-shrimp/p/19954618) 讨论压缩与清空。按当前范围读取需求、变更及失败证据。快照放 PR 描述，避免文件自引用和双份交接状态。已合并判断优先于队列，关闭未合并不能跳过。
- [HN 实践](https://news.ycombinator.com/item?id=49789356) 显示并行工作树能隔离文件，仍会出现意图冲突。双击可能越过本地检查。用户确认、再读远端、拒绝非快进、按 SHA 合并降低风险，不能提供互斥保证。若改为多人无人值守，需另评估原子认领。
- [Codex #15384](https://github.com/openai/codex/issues/15384) 报告切号后遥测身份滞后。界面核对、完全重启和手动确认仍必要。社区个案只作为失败场景。
- 停旧入口和调度，保留停止工具、日志与现场。#2/#18/#19 已失去流程用途，#4 是含产品改动的未验收快照，仅关闭保留原分支。旧 DSH 草案不合并。pc-b 独立验收。
- 节省额度尚待测量。每项记录触发次数、输入量（可见时）、复查结果和可验收交付数。对比同类任务每项成本，不能从旧批次推断推理档位因果。
