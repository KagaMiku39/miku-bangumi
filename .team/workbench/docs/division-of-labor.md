# 双设备 × 三路 GPT 固定分工（2026-12-28 夜间批次）

状态：pc-a 已发布并生效；等待 pc-b 需求会话在拉取后的下一份 PR/回执中确认接受。本次 REQ-038 初始发布（含 NEXT、prompt 05 的规则接入）由 A-OPS 在 pc-a 完成；合入后本文件/requirements/docs 归 B-R，NEXT/prompts 归 A-R。调整分工须由 pc-b 需求发起 PR 更新本文件与 [REQ-038](../../requirements.md)，pc-a 需求同步 [.team/NEXT.md](../../NEXT.md)；变更合入前按本表执行。本表不改变 [REQ-037](../../requirements.md) 的上下文 50%/60% 交接，也不改变夜间自动续跑。

## 方案来源与本地化取舍

本方案先对照公开实践，再映射到本仓库，不复制第三方代码、不新增依赖：

- [Spec Kitty · Execution Lanes](https://github.com/spec-kitty/spec-kitty/blob/789ecaefca2e8e5f41b9184729249f04c28d4d95/docs/architecture/execution-lanes.md)：一个 lane 恰好一个 worktree + 一个分支；同一 lane 的顺序工作包复用同一 worktree；**文件所有权重叠的 WP 必须合并到同一 lane**，已开始的 WP 不中途换 lane；规划在主 checkout 完成。这里采用固定 lane、预分配 REQ/文件、每条 lane 长期复用同一 worktree 与分支。
- [Agentplane · branch_pr workflow](https://github.com/basilisk-labs/agentplane/blob/2595c386c4e7c7435d88a520c446e65c6a864771/docs/workflow-guides/branch-pr.mdx)：任务在专用 worktree 完成，验证证据绑定到任务，经 PR 审查后再整合，最后清理已合并 worktree。这里采用“一 REQ 一 PR、测试证据进 PR、不直推 main”；夜间批次为减少 worktree 堆积，lane worktree 保留到整批结束再清理。
- [Agent Concurrency · Working alongside other agents](https://github.com/harshnag/agent-engineering-practices/blob/4d4b578e6bc2381ee3553e60f0def36b1ce27c6f/skills/agent-concurrency/SKILL.md)：**One agent, one working tree, one branch, landing as a pull request**；共享工作树会共享 Git index 并污染验证；凭口头“谁先抢到”的认领不是排他锁；定时运行必须明确“无事可做就结束”和禁止事项。这里采用预分配排他分工（不靠抢单）、固定 lane worktree、到期/接续会话继承同一 lane。
- Linux.do 实践讨论：[并行 Codex/CC 如何合并](https://linux.do/t/topic/962904/15)、[Codeg 多智能体 worktree 讨论](https://linux.do/t/topic/2238469/44?page=3)、[worktree 滥用讨论](https://linux.do/t/topic/2728648/2)、[Multica 目录占用体验](https://linux.do/t/topic/3266997/2)。社区反馈的共同点是：worktree 只隔离目录，**只有任务创建时就切开文件所有权才能有效避免冲突**；共享工作目录/同一写入者会互相阻塞；重叠文件并行写入最终仍需人工解决冲突。因此本表把“预分配 REQ + 文件 owner”作为核心，不靠临时抢单或事后解决。

## 硬规则

1. **一个 REQ 只有一个主责 lane（设备 + 角色）**。同一时间同一 REQ 只能被这个 lane 写入；其他 lane 只读、复现、评论。已开始 REQ 的 lane 归属冻结到 PR 合并或需求角色明确改派。
2. **一个 lane 只有一个工作树和一条分支，长期复用**。lane 的 worktree 创建一次；依次完成本 lane 的 REQ，每个 REQ 单独 commit/push/PR，不把多个 REQ 堆在一个 PR。当前 PR 合并且 `sync` 最新 `main` 后，才在同一分支开始下一个 REQ。
3. **一个文件同一时间只有一个 owner**。每个 PR 只改本 lane 文件或 owner 文件；跨界修改先由需求角色在 PR/Issue 里指定唯一 owner，未指定前不得改。文件归属重叠的“工作包”必须进同一个 lane；不要另开并行 writer。
4. **不动态抢单**。REQ 在开工前已经排他地写进本表；完成自己的队列后向本机需求角色报告，不得自行抢别的 lane 的 REQ。改派只能通过 [REQ-038](../../requirements.md) 的 PR 生效；部分领取（例如只拿走某 REQ 的一个子任务）不是改派。
5. **以 GitHub 为准**：开始前看远端分支/PR/最新 `main`；每 20–30 分钟 `git fetch origin --prune`。PR 标题和描述必须能看出 lane、REQ、允许/实际文件与验证证据。
6. **发现问题先回报，不抢修**。在别人负责的文件/REQ 发现缺陷，在 PR 评论或本机回执写 REQ、复现、证据、建议，由 owner 修；不直接改对方文件。
7. **不等待用户实机验收**，但代码 PR 必须经过另一 lane/设备的同行审阅（见下）；需求取舍（如 REQ-015）由用户决定，不擅自做产品决策。
8. **定时与续接**：每条 lane 只做分配给它的 REQ；同角色在额度重置后自动续跑或按 REQ-037 接续时继承原 lane、分支和队列。若无本 lane 可做事项，就写回执并结束本轮，不扩大范围、不抢单、不循环请求。

## 六个固定 lane 与 REQ 分配

| lane | 设备 / 会话 | 固定任务名 → 分支/worktree | 主责 REQ | 写入边界（示例外的未列文件按主模块归属，跨界按硬规则 3） | 首批顺序 |
|---|---|---|---|---|---|
| **A-H** | pc-a / `开发（高）` | `work.ps1 new -Agent codex -Task hi` → `pc-a-codex-hi` | REQ-010、REQ-011、REQ-012、REQ-013、REQ-014、REQ-015、REQ-016、REQ-018、REQ-019、REQ-020、REQ-022、REQ-023、REQ-025 | 下载/检索/换源核心：`MikanDesk/{AliasIndex,Bilingual,Direct*,Downloader,External,ExtraSources,Feed,ForeignSearch,ManualDownload,ManualEpisodes,MikanSource,PackOrder,PublicRssCache,QueuePriority,QueueRecovery,RecoverySearch,ReleaseSearch,SeasonExtras,SiteGate,SourceBrowser,SourceTrial,Sync,TorrentGuard,YucFeed}.cs`；`Program.cs`、`MikanDesk.csproj`；`Tests/{Downloader,Feed,PublicRssCache,TorrentGuard,YucCalendar,SiteGate}/**` 与本 lane 新建测试 | 012 → 010 → 016 → 013 → 011 → 014 → 019 → 018 → 020 → 023 → 025 → 022；REQ-015 等用户决定 |
| **A-M** | pc-a / `开发（中）` | `-Task mid` → `pc-a-codex-mid` | REQ-002、REQ-003、REQ-004、REQ-005、REQ-006、REQ-007、REQ-008、REQ-009、REQ-017 | 桌面界面层：`Theme*`、`Calendar*`、`Float*`、`Library*`、`Cover*`、`Covers`、`Collections`、`AdaptiveSlots`、`DirectPlanUI`、`QueuePlanUI`、`Dialogs`、`SettingsUI`、`Sheet`、`Glass`、`Frost`、`LayeredSurface`、`Motion`、`Opening`、`WindowLayout`、`TrayMenu`、`SearchFocus` 及对应 UI 测试（不改 `Tests/Desktop/DesktopTests.cs`） | 002 → 003 → 004 → 005 → 008 → 009 → 007 → 017 → 006 |
| **B-H** | pc-b / `开发（高）` | `-Task hi` → `pc-b-codex-hi` | REQ-021、REQ-024、REQ-027 | 字幕/安装升级/自启/本地播放：`Installer/**`、`Tools/SubtitleTiming/**`、`MikanDesk/{LoginShortcut,Upgrades,Recycling,SubtitleCatalog,SubtitleSources,SubtitleTiming,SubtitleUI,SpeechAlignment,FolderPlayback,Matroska,PlaybackMetadata}.cs`、`MikanDesk/Speech/**`；`Tests/{Installer,LoginShortcut,Recycling}/**`、`Tests/Desktop/SubtitleTests.cs` 与本 lane 新建测试 | 024 → 021 → 027 |
| **B-M** | pc-b / `开发（中）` | `-Task mid` → `pc-b-codex-mid` | REQ-026、REQ-028、REQ-029、REQ-037（自动化实现部分） | 测试与验收工具：`Tests/Acceptance/**`、`Tests/Perf/**` 新建、`Tests/Desktop/DesktopTests.cs`、`Tests/Desktop/DesktopTests.csproj`、`.team/workbench/tools/**` 新建；REQ-037 只写新增工具/测试，不碰产品业务源码、Codex 数据库/配置 | 026 → 037 → 029 → 028（028 仅调研/原型，产品实现需用户批准） |
| **A-R** | pc-a / `需求` | `-Task req` → `pc-a-codex-req` | 需求队列、优先级、夜间提示词、PR 分流 | 仅 `.team/NEXT.md`、`.team/workbench/prompts/**`；不改业务源码与 `.team/requirements.md` | 维护 NEXT/队列，优先审阅 pc-b PR，巡检重复认领 |
| **B-R** | pc-b / `需求` | `-Task req` → `pc-b-codex-req` | 需求台账、验收证据、接受与改派 | 仅 `.team/requirements.md`、`.team/workbench/docs/**`、用户文档 `MikanDesk/使用说明.txt`；不改业务源码与 `.team/NEXT.md` | 确认接受 REQ-038，维护 REQ 状态/证据，优先审阅 pc-a PR |

**A-OPS**（pc-a DSH 版本管理）不占夜间 GPT lane：负责 `AGENTS.md`、`.team/README.md`、`.team/work.ps1`、`.team/team.ps1`、`.team/workbench/scripts/**`、`.gitattributes`、`.gitignore`、根 `README.md` 和本文件初始发布；夜间 GPT 不改这些文件，需改动走 PR 交给 A-OPS。**pc-b 本机运维/DSH** 负责本机目录、Codex 项目分组与未来 REQ-030 接入，不写对方机器；REQ-030 按 `.team/NEXT.md` 最新指示暂缓。

## 共享热点与测试文件归属

| 文件 / 目录 | 唯一 owner | 其他 lane 的规则 |
|---|---|---|
| `MikanDesk/Program.cs`、`MikanDesk/MikanDesk.csproj` | A-H | UI/安装 lane 需要启动/配置改动时在 PR 评论请求，由 A-H 改 |
| `Tests/Desktop/DesktopTests.cs`、`DesktopTests.csproj` | B-M | 其他 lane 新建自己的测试文件（正常独立入口）；需要共享测试入口时请求 B-M |
| `Tests/{Downloader,Feed,PublicRssCache,TorrentGuard,YucCalendar,SiteGate}/**` | A-H | 其他 lane 不改；B-M 可在新目录增加交叉验收 |
| `Installer/**`、`Tools/SubtitleTiming/**`、`Tests/{Installer,LoginShortcut,Recycling}/**` | B-H | 其他 lane 不改 |
| `.team/requirements.md` | B-R | 其他 lane 只在 PR/回执提交证据，由 B-R 汇总 |
| `.team/NEXT.md`、`.team/workbench/prompts/**` | A-R | 其他 lane 只读；需要改提示词先向 A-R 提 PR 评论 |
| `.team/workbench/docs/**` | B-R | 其他 lane 只读；提案放 PR 描述 |
| `.team/work.ps1`、`team.ps1`、`.team/workbench/scripts/**`、`AGENTS.md`、`.team/README.md` | A-OPS | 夜间 GPT 不改；需要版本管理变更开 PR 说明 |
| `MikanDesk/使用说明.txt` | B-R | B-H/A-M 提供事实，B-R 统一改写 |

## 工作树复用、PR 与同行审阅

```powershell
# 每条 lane 开始本轮时创建一次（之后整批复用，不再为每个 REQ 新建）
pwsh -NoProfile -File .\.team\work.ps1 new -Agent codex -Task hi
# 例如 A-H：在 .agents\worktrees\pc-a-codex-hi 内工作；完成后
pwsh -NoProfile -File .\.team\work.ps1 publish -Agent codex -Task hi
# PR 合入后、开始本 lane 下一个 REQ 前：
pwsh -NoProfile -File .\.team\work.ps1 sync -Agent codex -Task hi
```

- 每个 REQ 单独提交、推送并开 PR；**一个 PR 只含一个 REQ**。PR 未合并前不要在同一 lane 分支叠加下一个 REQ 的提交。
- 分支一旦建立并推送，不删除重建、不重命名、不强推。确认 PR 合并、已 `sync` 最新 `main` 后，下一 REQ 复用同一 worktree/分支。整批结束或用户停止后，才按 `two-machine.md` 清理。
- 新窗口或同角色接续会话复用已有 lane worktree 时，先在 lane worktree 内执行 `work.ps1 sync -Agent codex -Task <hi|mid|req>`，把最新 `origin/main` 合入该 lane 分支后再开始本窗口的第一个 REQ；若发现未提交/未合并残留，先按 REQ-037 读取摘要处理，不清理、不覆盖别人改动。
- **同行审阅**：代码/测试 PR 合入前至少有一条来自**另一台电脑的另一个 lane**的审阅意见，格式为 `Reviewed-by: <lane> @<完整或7位head SHA>`；两台电脑共用同一 GitHub 账号时无法用同账号 Approve，故以 PR 评论留痕，不得伪造；若另一台用不同账号，则同时用 GitHub Review。pc-a 的 PR 优先由 B-R 审阅，pc-b 的 PR 优先由 A-R 审阅；对应需求 lane 不可用时，由对方设备上未参与该 PR 的 lane 审阅。**作者不能审阅自己的 PR**；head 变化后需按新 head 重审。审阅人至少核对：REQ 与文件边界、禁止越界改动、测试证据、未决项。
- 审阅不是用户实机验收。等待同行审阅期间该 lane 暂不开始下一 REQ，但可补本 REQ 的测试/说明；不要为了赶进度跳过审阅自行合并。`需求` lane 每次 20–30 分钟 fetch 后优先审阅 open PR，避免成为瓶颈。
- 同一 REQ 发生重复认领：以先推送的 PR/分支为准；后开者停止写入并把自己的分支留给需求角色处理（不删除、不覆盖）。PR 与 `main` 冲突由 PR 作者在自己的任务 worktree 用 `work.ps1 sync` 解决，不把冲突带进主工作树。
- 完成标准：REQ 的代码/文档、受影响测试、提交/PR、REQ 状态/证据完整（B-R 汇总），并清理已合并 worktree（整批保留的 lane worktree 除外）。

## 接受方式

- pc-b 的夜间自动续跑脚本 `scripts/night-gpt-continue.py` 每个额度窗口会读取并发送 `prompts/06-night-gpt-role.md`；本 PR 已把固定 lane、复用已有 worktree、同行审阅写入 05/06 提示词模板，因此 pc-b 拉取后新窗口自动继承本表，不需要改脚本或计划任务。`REQ-030` 按 `.team/NEXT.md` 最新指示暂缓，不占夜间开发 lane。
- pc-b 需求在拉取 `main` 后，于下一份 PR/回执写明“已接受 REQ-038 分工（日期/设备）”，并把接受证据写入 [REQ-038](../../requirements.md)。接受前先按本表执行。
- 若对某行有异议，在 PR 评论给出替代 REQ 与文件边界，由双方需求协调员通过 PR 发布变更；不要自行跨 lane 开工。
- 本文件优先于旧提示词中“按任务任选未认领 REQ”的宽泛说法；REQ-037 的上下文交接与额度规则仍有效，夜间自动续跑不因本表中断。
