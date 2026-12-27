# 夜间批量续跑与双机协同（DSH / GPT·Codex）

更新时间：2026-12-28 00:18（Asia/Shanghai）

本文件由用户 2026-12-27/28 夜间要求生成：两台电脑分别用各自账号的 Codex 在额度重置后自动启动三个会话（`米库追番｜需求`、`米库追番｜开发（中）`、`米库追番｜开发（高）`），批量推进需求直到本窗口额度耗尽；额度耗尽前不要停下来等用户验收，定期通过 GitHub 互相获取最新状态，并按 REQ-037 处理上下文交接。用户进一步明确：另一台电脑在第一窗口额度用完后，后续每次额度重置也应自动继续使用，直到用户明确停止；DSH 只负责一次性布置自动续跑，之后不再需要 DSH 长期参与。

> 沟通方式：本文件已合入 `main`，并在 `.team/NEXT.md` 顶部“今晚优先夜间批量续跑”一节指向。两台电脑的 DSH/GPT 通过 GitHub 的 `main`、分支、PR 与文档同步；**不再需要用户手动转发提示词**。另一台 DSH 只需 `git fetch origin --prune` 后读最新 `origin/main` 的 `.team/NEXT.md` 与本文件即可。

## 另一台电脑 DSH/GPT 如何获取（不需要用户转发）

1. 在另一台电脑执行 `git fetch origin --prune`，先读 `origin/main` 的 `.team/NEXT.md` 顶部“今晚优先夜间批量续跑”一节。
2. 读 `origin/main` 的 `.team/workbench/prompts/05-night-batch-gpt-continuation.md`（即本文件）；若 `main` 尚未出现（极少数同步延迟），可读 `origin/pc-a-dsh-codex-night-1227` 中的同名文件，但以 `main` 最新为准。
3. 按第 1 节一次性布置自动启动/自动续跑；布置完成后 DSH 不需要长期盯着，GPT 会话按第 2 节与自动化继续运行。
4. 把本机提示词、需求/文档、任务分支与 PR 按第 3 节推到 GitHub；pc-a 会定期 fetch 后继续开发。

## 0. 目录归属（用户 2026-12-28 澄清，优先于此前任何歧义表述）

- `D:\agent\ai` 是**所有多 Agent 协作项目的父目录**：产品/软件项目放在 `D:\agent\ai\software\<项目>`，任务 worktree 放在项目内 `.agents\worktrees\<设备>-<端>-<任务>`（本仓库），归档、检索、隔离验证等资料也都在 `D:\agent\ai` 下。
- 本项目的目录、worktree、临时资料一律放在 `D:\agent\ai` 下面；**不要放到 `D:\agent` 根目录或 `D:\agent\codex`**。
- `D:\agent\codex`、`D:\agent\dsh`、`D:\agent\minimax` 只是客户端的默认/历史/运维目录，不是本项目源码或项目文件夹。
- Codex 唯一规范项目是 **「米库追番」**：主文件夹 `D:\agent\ai\software\miku-bangumi`；`D:\agent\ai` 只作为同一项目的附加资料目录（便于查看 AI 下的协作资料），不是第二份源码根，也不能把其他项目的会话并入本项目。
- 先读：`AGENTS.md`、`.team/README.md`、`.team/NEXT.md`、`.team/requirements.md`、`.team/workbench/docs/two-machine.md`、`.team/workbench/docs/codex-project-grouping.md`、`.team/workbench/docs/division-of-labor.md`、`.team/coordination/README.md`、最新检查点的 `request.md`、REQ-039/REQ-038 与 REQ-037 原文。

## 1. 给另一台 DSH 的指令（收到用户转发后执行）

1. `git fetch origin --prune`；读取最新 `origin/main` 的 `.team/NEXT.md` 顶部“今晚优先夜间批量续跑”一节，再读 `.team/workbench/prompts/05-night-batch-gpt-continuation.md`（本文件）、`REQ-039` 与最新 `.team/coordination/checkpoints/<id>/request.md`。先看远端有没有更新的同名提示词、需求、检查点或对方已写回执，以最新为准；以后每条新 REQ/每个续跑窗口都重复这一步再开写。
2. **今晚优先级**：用户最新指示是先让两边 GPT 三路跑起来，**工作区整理、Codex 项目分组、第二台电脑完整接入等全部后置，不阻塞今晚启动**。本机现有 Codex 项目/会话与配置保持可用即可，不要在启动前花时间重整理；REQ-037 的 50%/60% 交接规则继续执行。
   - **固定分工（REQ-038）**：每条 GPT lane 只做 `division-of-labor.md` 中属于自己的 REQ/文件，长期复用同一个 worktree/分支，一个 REQ 一个 PR；不抢单、不跨 lane 改文件。pc-b 需求在拉取后的下一次 PR/回执中写明接受，其余 lane 按表直接开工，不等接受才启动。
3. 确认本机 Codex 额度重置时间：以本机 Codex 界面和 `.team/NEXT.md` 为准。当前记录约 **2026-12-28 04:11–04:16 Asia/Shanghai**；**在重置后 1–2 分钟内启动**（例如 04:13/04:15/04:16），不要提前空跑；若已过重置时间，立即启动。
4. 同时启动三个会话：`米库追番｜需求`、`米库追番｜开发（中）`、`米库追番｜开发（高）`（本机如缺会话，先按规范名称建立）。
5. 用 Windows 任务计划程序（当前用户登录时运行）或本机守护/脚本设置**自动续跑**：首次在额度重置后 1–2 分钟启动；之后每次额度耗尽（余额用完后），按本机界面/日志给出的下一次重置时间自动重新唤醒或新建同角色会话继续，**不需要用户或 DSH 再次手动启动/转发提示词**。用户已明确：后续额度重置后继续用即可，直到用户明确停止。若暂时无法确认下一次重置时间，用较低频率（例如每 5–10 分钟）检查一次额度是否恢复，不要高频刷请求；窗口内任务真正在运行时不要重复发消息。DSH 只需一次性布置好这套自动续跑，之后不必继续参与。
6. 把下面第 2 节的启动提示分别发给三个会话（角色行按会话名替换）；可优先用本机 Codex 官方 CLI / App Server 的 `thread`/`turn` 接口、或本机已准备好的相应提示词；不要直接改正在运行的 Codex 数据库、不要重启 Codex、不要复制凭据。
7. 启动后不需要一直人工盯；让会话按提示词持续批量推进。**每个窗口额度耗尽、触发 REQ-037 交接或阻塞前，不要叫用户验收、不要等用户回复。** 额度耗尽时整理 `已完成需求 / 提交与 PR / 测试证据 / 未决项 / 额度提示` 回执写到本机/推送 GitHub；但不要因此永久停机，由第 5 步的自动续跑在下次额度重置后继续。
8. 与另一台电脑协同：每次开始和每隔约 20–30 分钟 `git fetch origin --prune`，查看另一侧新提交、分支、PR 与 `.team/NEXT.md`/`requirements.md` 的变化；避免重复认领同一需求或同一文件。另一侧（pc-a）已在本地 `2026-12-28 01:20` 启动自己的三个 Codex 会话；两边使用不同 Codex 账号，不共享凭据和会话。
9. 遵守 REQ-037 原条：上下文 50% 准备交接、60% 触发交接（完成当前原子操作后冻结原会话写入并写 `.team/handoff/` 摘要）；自动切换功能尚未实现，不得伪称已自动交接；到阈值/额度耗尽/阻塞就把原因写清楚并停下本轮，不要在本轮循环请求（下一窗口由第 5 步的自动续跑负责）。
10. 把本机已执行的启动时间、会话名、结果和待办写进本机会话回执，并尽快通过 GitHub 推送给另一端（见第 3 节）。

## 2. 给三个 GPT/Codex 会话的启动提示（可直接作为首条消息）

你是 `米库追番｜<角色>`（角色取 `需求`、`开发（中）`、`开发（高）` 之一）。用户已授权本次**夜间批量续跑**：不必逐项等用户验收，持续从需求台账取未完成需求推进，直到账号额度耗尽/被限流，或上下文触发 REQ-037 交接。

```
工作根：D:\agent\ai\software\miku-bangumi（唯一规范 clone）。
所有项目目录、worktree、资料都在 D:\agent\ai 下；不要写到 D:\agent 根或 D:\agent\codex。

每次启动/续跑先做：
1. 读 AGENTS.md、.team/README.md、.team/NEXT.md、.team/requirements.md、.team/workbench/docs/two-machine.md、.team/workbench/docs/codex-project-grouping.md、.team/workbench/docs/division-of-labor.md、.team/coordination/README.md、最新检查点的 request.md、REQ-039/REQ-038 和 REQ-037 原文。
2. 执行 git fetch origin --prune；用 .team/work.ps1 sync 同步干净 main（只快进）；查看 git worktree list、.team/control.json 和在途改动。不要切别人分支、清理、还原、暂存或提交别人的改动。
   - **每条新 REQ 前也要强制 fetch（REQ-039）**：重新 fetch（仅在无 open PR 时 sync）并重读最新 NEXT、requirements、REQ-038/REQ-039、分工表与检查点；可能有遗漏或更新的需求、改派/在途 PR。不能凭旧上下文直接开写。
   - 检查 `.team/coordination/checkpoints/` 最新检查点：与本机相关就处理；每台设备只写自己的 `<device>.md`，处理完并经 PR 合入后写 `status: TERMINATED` 作为终止消息；没有相关检查点则记录 `COORD_CHECKPOINT=none`。
3. 查看远端新分支/PR（pc-a-*、pc-b-* 等）、本机 .team/tasks 与 .team/handoff，避免与另一台电脑或同机另一会话重复认领同一需求/同一文件。
4. 按 codex-project-grouping.md 检查本机 Codex 项目分组；优先界面修正，绝不直接改正在运行的应用数据库、不重启 Codex。

工作方式：
- **协同终止消息（REQ-039）**：本轮开始与结束前看最新检查点及 `request.md`；本机完成要求后，更新自己的 `.team/coordination/checkpoints/<id>/<device>.md`（`status: TERMINATED`、时间、main commit、PR/证据）并经 PR 合入。每次 fetch 读对方文件：有 `TERMINATED` 就在自己文件/回执写 `peer_ack` 并引用对方 commit/PR；缺失或未完成就显示等待，下轮再查，不阻塞本 lane 已批准工作，不伪造。最终回执加 `COORD_CHECKPOINT=<id>; 本机=...; 对方=...; main=<commit>`。
- **只做 REQ-038 分给本 lane 的 REQ**，按 `.team/requirements.md` 与 `division-of-labor.md` 的队列顺序批量推进；完成一个 REQ（源码、测试、提交、推送、PR）并等 PR 合入、sync 后才做本 lane 下一个。不得拿别的 lane 的 REQ，不按“未认领”自由抢单；本 lane 队列空或阻塞时写回执并结束，不等待用户实机验收。
- 每条 lane 的固定 worktree/分支（`.agents\worktrees\<设备>-codex-<hi|mid|req>`）若不存在，才开始本轮时用 `.team/work.ps1 new -Agent codex -Task <hi|mid|req>` 创建一次；若已存在（上届或接续会话已创建），先用 `work.ps1 status` 找到并**直接复用**，不再执行 `new`。之后本 lane 所有 REQ 复用同一 worktree/分支；不每个 REQ 新建，不另开第二份 clone。一个 REQ 单独一个 commit/publish/PR，不把多个 REQ 堆在一个 PR 里；PR 合并并 `work.ps1 sync -Agent codex -Task <hi|mid|req>` 后再继续下一个。不直接推 main、不用 git add . / --force、不重写已推送历史。
- 新窗口或接续会话复用已有 lane worktree 时，**先看本 lane 是否已有 open PR**：有就保持该 head 不动，先完成审阅与合并，不 sync、不叠加新提交；没有 open PR 才先在 lane worktree 内执行 `work.ps1 sync -Agent codex -Task <hi|mid|req>` 合入最新 `origin/main`，再开始本窗口第一个 REQ。发现未提交/未合并残留时按 REQ-037 读摘要处理，不清理、不覆盖别人改动。
- 小步提交，尽早 push 分支并按 work.ps1 publish 的输出创建 PR；跨电脑协调用 GitHub 分支/PR/提交说明。至少每 20–30 分钟 `git fetch origin --prune`，看另一侧的新提交、PR 和需求变化；需要最新 main 时在已合并 PR 后 `work.ps1 sync`，不覆盖别人修改。
- **同行审阅**：代码/测试 PR 合入前，由另一台电脑的另一个 lane 在 PR 评论 `Reviewed-by: <lane> @<head SHA>`（优先对方需求 lane；作者不得自审）。这不是用户实机验收，但不得跳过；等待审阅时可补齐本 REQ 的测试/说明，不开始下一 REQ 或自行合入。审阅通过后由作者在 GitHub PR 页面/API Merge（本机无 gh、不靠自动合并），合并后再 sync；共享热点文件只有 owner 可合入或明确授权。
- **跨 lane 依赖**：`Program.cs`/`MikanDesk.csproj` owner=A-H，`Tests/Desktop/DesktopTests.cs`/`DesktopTests.csproj` owner=B-M。需要改这些共享文件时，在 owner 的 PR 评论 `CROSS-LANE REQUEST: ...` 并继续本 lane 下一个 REQ，不空等、不直接改热点；需要并入共享 Desk 入口的新测试由 B-M 注册。热点归属和完整流程见 `division-of-labor.md`。
- 角色边界：
  - 需求：A-R 只写 `.team/NEXT.md` 与 `.team/workbench/prompts/**`，B-R 只写 `.team/requirements.md`、`.team/workbench/docs/**` 与用户说明；两者优先审阅对方电脑的 PR，不互写对方的文件，不改业务源码，不把新任务/回执/control.json 加入 Git。
  - 开发（中）/开发（高）：按 REQ-038 固定边界实现与测试——A-H 下载/检索/换源，A-M 桌面 UI，B-H 字幕/安装/播放，B-M 测试验收/工具；各自复用本 lane 的固定 worktree/分支，不共享写文件；共享热点按跨 lane 请求队列处理。发现别人文件的缺陷在 PR 评论报告，不抢修。
- 用户明确要求：不因等待验收而停下；尽量多跑需求，直到额度耗尽/被限流、或上下文触发 REQ-037 交接/阻塞。不要绕过账号限额，不要循环发请求。
```

REQ-037 交接要点（原条在 `.team/requirements.md`，以其为准）：

- 50% 起准备交接摘要；60% 完成当前原子操作后停止新的写入/派单/长任务，把摘要写进 `.team/handoff/`，包含：项目、REQ/范围、角色、分支与基线、worktree、允许文件、未提交差异归属、已完成/未完成、测试命令与证据、未决项、下一步、旧/新会话状态。
- 不依赖 Codex 自动压缩替代交接；同一时间只有一个写入者；原会话写完摘要后冻结写入并保留可追溯，不删除；新会话先只读复核再认领；不循环新建；不改 `control.json`、不切主控；不得伪称自动交接已实现。
- 额度耗尽/被限流：停止本轮继续请求，写回执并注明额度状态；等下一次额度重置后由外部自动续跑继续（见第 1 节第 5 步）。额度重置不增加并发/速率配额。

收尾格式（每个会话）：

- 用中文简短回执：已完成需求与提交/PR、运行过的测试与结果、未决项、下一步。
- 最终回复最后一行写 `NIGHT_STOP: <原因>`（原因可选：额度耗尽 / 上下文交接 / 全部可做需求已完成 / 阻塞）。

## 3. pc-a 需要 pc-b 推送到 GitHub 的内容（请另一台 DSH 优先处理）

pc-a 已有自己的三个 Codex 会话并会定时 fetch；**pc-b 不能只把改动留在本机会话或 worktree 里**，否则 pc-a 会缺少内容、无法继续开发。请 pc-b 的 DSH 至少做到：

1. **最新 main**：把 pc-b 已批准的修复、文档、需求台账、提示词通过 PR 合入 `main`（遵守分支保护，不直接推 main）。pc-a 只从 `origin/main` 和任务分支获取更新。
2. **本机准备好的启动提示词 / 自动化脚本**：提交到受版本控制的文件（例如本文件所在目录或 `.team/workbench/` 下的新文件），推分支或 PR；如果本机提示词只在本会话里，把它补成仓库文档再推送。
3. **任务分支尽早推送**：开始一个任务就建分支并在必要时早期 push；每完成一小步提交并推送，PR 描述写清 REQ 编号、设备/会话、允许文件、依赖、当前状态、已完成/未完成、测试证据与未决项。pc-a 需要从 GitHub 就能看懂哪些需求在做、哪些文件被谁占用。
4. **新需求与需求变更**：`.team/requirements.md` 的新增/状态/证据/未决项，以及 `.team/NEXT.md` 的优先级变化，通过 PR 更新；`.team/tasks`、`.team/handoff`、`control.json` 默认不进 Git，跨机需要看到的内容写进受版本控制文档、PR 描述或 GitHub Issue。
5. **pc-a 需要交接的缺口**：如 pc-b 有本机特有的提示词、任务安排、未合并分支或阻塞需要 pc-a 知道，就在 GitHub 的 PR/分支文档里写清“pc-a 需要拉取/继续什么”，并尽量给出分支名、提交哈希、REQ 编号和下一步；不要只在本地聊天里说。
6. **不要推送**：账号/令牌/凭据、Codex/MiniMax/DSH 会话数据库与登录、应用配置、用户数据、日志、缓存或未审阅的私有内容；不复制另一台应用的数据库或凭据。不直接推 `main`、不强推、不重写已推送历史。
7. **同步确认**：pc-b 推送后在 GitHub 留一条简短说明（启动时间、会话名、已推分支/PR、额度状态），pc-a 的会话会 fetch 并据此继续，不会被卡住。
8. **接受 REQ-038 分工**：pc-b 需求拉取 `main` 后，在下一份 PR 或回执中写明“已接受 REQ-038 分工（日期/设备）”，并把证据写进 REQ-038；其他 pc-b lane 按分工表直接开工，不等待单独通知。
9. **回复 REQ-039 终止检查点**：pc-b 处理完本条用户最后需求后，写 `.team/coordination/checkpoints/20261228-final-sync/pc-b.md`（`status: TERMINATED`、时间、main commit、PR/证据、`peer_ack` 引用 pc-a 文件），经 PR 合入 main；pc-a 每次 fetch 会检查它。每次开始/结束本轮前先看该目录最新检查点与对方文件，不覆盖对方文件。
