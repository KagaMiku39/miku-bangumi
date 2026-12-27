# context-037 回执｜上下文自动交接规则与在途工作推送

- 完成时间：2026-12-27 23:5x（Asia/Shanghai）
- 项目：米库追番（`D:\agent\ai\software\miku-bangumi`）
- 需求：REQ-037 仅 GPT/Codex · 会话上下文用量、自动阈值与跨会话续接
- 本会话角色：DSH 需求会话，仅负责规则、文档、核对与推送；不是 Codex，不改业务源码、不接管主控
- 主控/代次：`codex` / generation 7（临时 PowerShell 7.5.4 执行 `.team/team.ps1 status` 核对，未 switch）
- 交接状态：本需求会话的文档与推送任务已完成；没有自动新建、切换或唤醒任何 Codex 会话

> 本回执更新并取代同路径 23:50 的早期版本。早期版本已记录 PR #3；本次按用户后续“全部推送到 GitHub”要求追加 WIP 草稿 PR #4、跨机查看方式和最新 RAG/主控验证，历史提交与 PR #3 仍可在 Git 追溯。

## 结论

1. REQ-037 已按用户最新优先级补全，明确默认 **50% 进入交接准备、60% 自动触发交接**，到阈值自动新建同项目同角色会话并切换，不再只是提醒或等待 Codex 自动压缩；旧会话确认接手后停止写入、不循环建会话、不自动换主控、不重置账号额度；摘要落本地仓库 Markdown 并供 RAG 检索；同时给出实现分层、失败闭环与验收矩阵。
2. 规则改动已进入 GitHub `main`：**PR #3 已合并**，合并提交 `cecaaf0ba450ea9430cf195a357d517fd1ef57d9`，来源提交 `e261617a9fd0d0a5022debd4444f62fc68994938`。该 PR 由同一 GitHub 账号的另一执行者在文档完成后打开并合并，本会话核对后未重复创建。
3. 用户随后要求把之前 Codex 处理的内容也全部推上 GitHub。已推送分支 **`codex/wip-snapshot-1227`** 并创建**草稿 PR #4**（WIP、未验收、请勿直接合并）。其中含本地 main 原有 3 个未推提交、主工作区全部未提交源码/测试/台账快照，以及合入新版 REQ-037 后的完整需求与入口。

## 分支、提交与 PR

| 交付 | 分支/提交 | 链接/状态 |
| --- | --- | --- |
| REQ-037 规则文档 | 分支 `pc-b-dsh-context-037-1227`，提交 `e261617`，基于 `origin/main` `7383d13` | [PR #3](https://github.com/KagaMiku39/miku-bangumi/pull/3)，已合并为 `cecaaf0`；最终核对时 `origin/main` 已由 PR #1 前进到 `9667017`，仍是其后继并包含新版 REQ-037/NEXT |
| 在途工作精确快照 | 分支 `codex/wip-snapshot-1227`，提交 `eeac79f`，基于本地 `main` `49d5a14` | [PR #4](https://github.com/KagaMiku39/miku-bangumi/pull/4)，draft/open，base `main` |
| 合入最新规则 | 合并提交 `948055c`，合入 `origin/main` `cecaaf0` | 仅解决 `.team/requirements.md`、`.team/NEXT.md` 冲突；保留 WIP 其他内容 |
| 任务单 | 提交 `9c575b6` | 登记用户补充与执行记录，已推送到 PR #4 |
| 任务/交接全量归档 | 提交 `618b2b6` | 将工作区 `.team/tasks/`、`.team/handoff/` 全部 Markdown（含历史忽略文件）纳入 PR #4；本回执随后的说明性修订见分支头 |
| 本回执 | 本文件在 PR #4 的后续提交中 | 本地主工作区 `.team/handoff/context-037.md` 同步保留 |

独立工作树：

- 文档：`D:\agent\ai\software\miku-bangumi-req037`
- WIP 归档：`D:\agent\ai\software\miku-bangumi-wip1227`

## 改动文件

### 本会话直接编写的文档

- `.team/requirements.md`：新增并唯一保留 REQ-037，位于 REQ-036 与 REQ-038 之间（PR #3 在旧基线上追加于文末；PR #4 合入未提交的完整台账后按编号归位）。旧条目的“70%–80% 才提醒”已替换为完整的新规则、实现方案、验收方案。
- `.team/NEXT.md`：增加“REQ-037 上下文交接优先规则”与“人工降级顺序”，置于旧优先级之前；保留原入口和在途分工内容。
- `.team/tasks/context-037.md`：保留原任务记录，新增用户补充、执行记录与阈值覆盖说明。
- `.team/handoff/context-037.md`：本回执。

### WIP 分支中由 DSH 原样归档、并非 DSH 编写的在途内容

- 本地原有提交：`b0de399`（REQ-009 封面/分段显示等）、`8a8d1cd`（REQ-019、REQ-007 半集显示排序等）、`49d5a14`（Codex 项目分组自检文档）。
- `eeac79f` 精确捕获主工作区 14 个已跟踪文件的修改：`.team/NEXT.md`、`.team/requirements.md`、`AGENTS.md`、`MikanDesk/AliasIndex.cs`、`MikanDesk/DirectSwitch.cs`、`MikanDesk/DirectSwitchPolicy.cs`、`MikanDesk/DirectSync.cs`、`MikanDesk/Downloader.cs`、`MikanDesk/Feed.cs`、`MikanDesk/ManualEpisodes.cs`、`MikanDesk/RecoverySearch.cs`、`MikanDesk/ReleaseSearch.cs`、`MikanDesk/TorrentGuard.cs`、`Tests/Desktop/Ep1RepairTests.cs`。
- 另捕获 2 个未跟踪测试：`Tests/Desktop/DownloadReliabilityTests.cs`、`Tests/Desktop/FollowRangeTests.cs`。
- 按用户“之前处理的那些全部推送”补充归档工作区 `.team/tasks/`、`.team/handoff/` 下全部 Markdown 任务单与交接/回执（含此前被本地忽略规则排除的历史文档）；未纳入明确要求不进 Git/RAG 的 `.team/session-map.md`、本地主控状态 `control.json`、Codex 数据库、备份、用户数据或凭据。
- PR #4 相对当前 `main` 还显示 `b0de399`、`8a8d1cd`、`49d5a14` 带来的工作台文档、CalendarGrid、Dialogs、FloatWindow、Program、SourceBrowser、Theme、YucFeed 等源码及 CalendarCover/EpisodeDisplay/SourceBrowser 等测试改动；这些均是原在途工作，不是本会话新改。

## 验证结果

- 主控核对：临时安装到 `%TEMP%\miku-pwsh-tool` 的 PowerShell 7.5.4 运行 `.team/team.ps1 status`，返回 `lead=codex`、`generation=7`，未变更主控/代次。系统默认 `pwsh` 不在 PATH、Windows PowerShell 5.1 不满足脚本版本要求，已用临时工具绕过，未安装到系统或修改仓库脚本。
- 规则检查：15 项文档断言全部通过，覆盖默认 50%/60%、不等压缩、同项目同角色自动切换、摘要必填项、本地/RAG 落盘、确认后旧会话停写、不循环、不自动换主控、不重置额度、命名示例、实现/验收方案、三路人工资序与额度重置时间。
- 唯一性与旧值：最终 WIP 分支 `.team/requirements.md` 中 `## REQ-037` 标题恰好 1 个；旧的“建议已用 70%–80% 时提醒”不再存在；新版位于 REQ-036 后、REQ-038 前。
- 快照一致性：主工作区 tracked diff 与 `eeac79f` 捕获补丁的 SHA-256 同为 `15A8A10AD0F90EC614A79CE51D05B7CA1CCCDE6EBDFAC57D6B027EB952248BA6`；23:52 复查仍一致。两个新增测试文件与主工作区哈希也一致。
- 敏感信息预检：对 `.team/tasks/`、`.team/handoff/` 的本地 Markdown 用常见密码、API key、Bearer、私钥及 GitHub token 模式扫描，无命中；仍属于项目内部记录，仅存私有仓库，不作为公开分发材料。
- Git 检查：快照、任务单、本回执及冲突解决的 `git diff --check` 通过，未发现冲突标记残留。批量归档历史任务/交接时保留原文件字节，其中若干旧文档自带 trailing whitespace，归档提交的 `git diff --check` 会报告这些既有空白警告；未为此改写历史内容。
- PR 状态：GitHub API 核对 #3 `merged=true`、HEAD `e261617`、merge `cecaaf0`；#4 `state=open`、`draft=true`、分支 `codex/wip-snapshot-1227`、基 `main`。远端分支头已可 `git ls-remote` 看到，依次为 `948055c`（快照合并）→ `9c575b6`（任务单）→ `010efff`（回执）→ `618b2b6`（任务/交接全量归档），本回执最终说明性修订再接一个提交。
- 主工作区保护：快照完成后先确认本地 main 仍为 `ahead 3, behind 2`，原有 14 个已跟踪修改与 2 个未跟踪测试均在。确认快照仍与主工作区一致后，仅将已合并的新版 `.team/requirements.md`、`.team/NEXT.md` 同步回本地 main 工作区供本机会话和 RAG 读取；这两个文件的相对旧版本差异仅为本次 REQ-037 更新，其他台账内容与源码/测试逐项保留。DSH 未在本地 main 暂存、提交、还原、清理或切换分支。PR #2 未修改。
- RAG：在临时 PowerShell 7 执行 `search.ps1 -Sync 'REQ-037'` 返回 `182 files, 1 updated, 0 removed`；按 `REQ-037` 回查命中 `.team/requirements.md#REQ-037` 且显示新的 50%/60% 规则；语义查询“上下文 50% 60% 自动交接 新会话”也命中同一需求条。本机 RAG 当前以 `AGENTS.md`、`.team/requirements.md` 和 C# 源码为文档来源，本回执/任务单本身尚未被该脚本索引。
- 未运行的验证：未运行 .NET 构建、单元/桌面回归、实机、Codex 自动切换或 RAG 新建索引验收。PR #4 是归档快照，不是“已修复/已通过”。

## 未决项与风险

- REQ-037 的自动切换仍**未实现、未端到端验收**：本轮只完成规则、实现方案和验收矩阵。默认 60%、自动创建/切换、执行层写屏障、失败熔断均需 GPT/Codex 侧实现并实测；人工提醒不等于完成目标。
- PR #4 的源码、测试、台账来自其他会话的在途现场，**未经本会话构建或回归，不得直接合并当成正式交付**。其中部分代码可能与本地提交或 PR #2 的 Codex 分组文档重叠，合并前应由原负责人核对并跑相应测试。
- 本地 `main` 仍落后远端并保留原脏工作区；不能直接 pull/merge 覆盖未提交内容。后续由原工作区负责人先保存/交接，再选择适当方式同步。
- 旧 Codex 三个会话仍可能继续写入，本会话未唤醒、重启、关闭它们，也未改 Codex 数据库。需由用户让任一端读更新后的 `.team/NEXT.md`：先需求（交由当前 DSH 需求会话做文档/协调）、再开发（高）、最后开发（中），前一路确认接手后再启动下一路；用户未明确要求前不自动换主控。
- 当前 Codex 账号额度到 2026-12-28 04:11（Asia/Shanghai）重置；重置不是上下文收缩，新会话也不重置额度。额度耗尽时自动新建也可能失败，应保留摘要、不要循环建会话。
- 本回执/任务单仅在本机与草稿 PR #4 中，尚未独立合入 `origin/main`；本机 RAG 当前只同步到 REQ-037 需求条，未自动把 `.team/handoff/`、`.team/tasks/` 文档加入索引，交接文档检索能力需实现侧补验。

## 下一步

1. **另一台电脑查看**：先拉取 `origin/main` 获取已合并的 REQ-037；需要继续在途开发则 fetch/checkout `codex/wip-snapshot-1227` 或直接看 PR #4。不要合并 PR #4，先确认所需 commit 和未验收边界。
2. **原负责人收尾**：按 NEXT 先让需求会话停止继续写共享文件，再由高、中的顺序逐路在安全节点写摘要并人工建同角色新会话；确认接手后旧会话只读停写。DSH 可继续承担文档/PR/协调，不承接业务源码。
3. **自动功能实现**：由 GPT/Codex 侧按 REQ-037 实现用量持久状态机、摘要与写入栅栏、同项目同角色新建/命名/焦点切换和失败闭环；用“阈值与读数、安全节点与切换、单写入者与确认、失败与额度、持久化与保密”五组验收。
4. **合并决策**：待 PR #4 中的源码经原负责人核对、构建和回归后，再决定拆分正式 PR；不要为了同步而 reset/clean 主工作区，也不要提交其他会话后来新增的改动。
