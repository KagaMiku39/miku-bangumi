# 夜间批量续跑与双机协同（DSH / GPT·Codex）

更新时间：2026-12-28 00:14（Asia/Shanghai）

本文件由用户 2026-12-27 夜间要求生成：两台电脑分别用各自账号的 Codex 在额度重置后自动启动三个会话（`米库追番｜需求`、`米库追番｜开发（中）`、`米库追番｜开发（高）`），批量推进需求直到本窗口额度耗尽；额度耗尽前不要停下来等用户验收，定期通过 GitHub 互相获取最新状态，并按 REQ-037 处理上下文交接。

## 转发给另一台电脑 DSH 的短句（用户可直接复制）

```
请先 git fetch origin --prune，读取 origin/pc-a-dsh-codex-night-1227:.team/workbench/prompts/05-night-batch-gpt-continuation.md（若 main 已包含则读 main 版本），按其中“给另一台 DSH 的指令”和“pc-a 需要 pc-b 推送的内容”执行：在本机 Codex 额度重置后（当前记录约 2026-12-28 04:11–04:16 Asia/Shanghai，以本机界面为准）1–2 分钟内同时启动 米库追番｜需求、开发（中）、开发（高）三个会话，让本窗口额度完整用满；期间不要等用户验收；把本机提示词、需求/文档改动、任务分支与 PR 尽早推到 GitHub，让 pc-a 能拉取继续开发。
```

## 0. 目录归属（用户 2026-12-28 澄清，优先于此前任何歧义表述）

- `D:\agent\ai` 是**所有多 Agent 协作项目的父目录**：产品/软件项目放在 `D:\agent\ai\software\<项目>`，任务 worktree 放在项目内 `.agents\worktrees\<设备>-<端>-<任务>`（本仓库），归档、检索、隔离验证等资料也都在 `D:\agent\ai` 下。
- 本项目的目录、worktree、临时资料一律放在 `D:\agent\ai` 下面；**不要放到 `D:\agent` 根目录或 `D:\agent\codex`**。
- `D:\agent\codex`、`D:\agent\dsh`、`D:\agent\minimax` 只是客户端的默认/历史/运维目录，不是本项目源码或项目文件夹。
- Codex 唯一规范项目是 **「米库追番」**：主文件夹 `D:\agent\ai\software\miku-bangumi`；`D:\agent\ai` 只作为同一项目的附加资料目录（便于查看 AI 下的协作资料），不是第二份源码根，也不能把其他项目的会话并入本项目。
- 先读：`AGENTS.md`、`.team/README.md`、`.team/NEXT.md`、`.team/requirements.md`、`.team/workbench/docs/two-machine.md`、`.team/workbench/docs/codex-project-grouping.md`、REQ-037 原文。

## 1. 给另一台 DSH 的指令（收到用户转发后执行）

1. `git fetch origin --prune`；读取本文件（分支未合入 `main` 时读取 `origin/pc-a-dsh-codex-night-1227` 中的本文件），并读最新 `origin/main` 的 `.team/NEXT.md`。先看远端有没有更新的同名提示词或需求，以最新为准。
2. 按 `codex-project-grouping.md` 检查本机 Codex 分组：唯一项目「米库追番」，主文件夹规范源码，所有产品会话都在项目下；目录和 worktree 必须在 `D:\agent\ai` 下。
3. 确认本机 Codex 额度重置时间：以本机 Codex 界面和 `.team/NEXT.md` 为准。当前记录约 **2026-12-28 04:11–04:16 Asia/Shanghai**（用户 00:14 说“还有四小时两分钟”）；**在重置后 1–2 分钟内启动**（例如 04:13/04:15/04:16），不要提前空跑；用 Windows 任务计划程序（当前用户登录时运行）或本机 DSH 自动化设置一次启动，并保留 10–15 分钟后的兜底触发。若已过重置时间，立即启动。
4. 同时启动三个会话：`米库追番｜需求`、`米库追番｜开发（中）`、`米库追番｜开发（高）`（本机如缺会话，先按规范名称建立）。要求本窗口额度尽量完整用完，直到额度耗尽/被限流才停。
5. 把下面第 2 节的启动提示分别发给三个会话（角色行按会话名替换）；可优先用本机 Codex 官方 CLI / App Server 的 `thread`/`turn` 接口或桌面界面；不要直接改正在运行的 Codex 数据库、不要重启 Codex、不要复制凭据。
6. 启动后不需要一直人工盯；让会话按提示词持续批量推进。**额度耗尽、触发 REQ-037 交接或阻塞前，不要叫用户验收、不要等用户回复。** 额度耗尽后，才整理 `已完成需求 / 提交与 PR / 测试证据 / 未决项 / 额度提示` 回执并通知用户验收。
7. 与另一台电脑协同：每次开始和每隔约 20–30 分钟 `git fetch origin --prune`，查看另一侧新提交、分支、PR 与 `.team/NEXT.md`/`requirements.md` 的变化；避免重复认领同一需求或同一文件。另一侧（pc-a）已在本地 `2026-12-28 01:20` 启动自己的三个 Codex 会话；两边使用不同 Codex 账号，不共享凭据和会话。
8. 遵守 REQ-037 原条：上下文 50% 准备交接、60% 触发交接（完成当前原子操作后冻结原会话写入并写 `.team/handoff/` 摘要）；自动切换功能尚未实现，不得伪称已自动交接；到阈值/额度耗尽/阻塞就把原因写清楚并停下，不要循环请求。
9. 把本机已执行的启动时间、会话名、结果和待办写进本机会话回执，并尽快通过 GitHub 推送给另一端（见第 3 节）。

## 2. 给三个 GPT/Codex 会话的启动提示（可直接作为首条消息）

你是 `米库追番｜<角色>`（角色取 `需求`、`开发（中）`、`开发（高）` 之一）。用户已授权本次**夜间批量续跑**：不必逐项等用户验收，持续从需求台账取未完成需求推进，直到账号额度耗尽/被限流，或上下文触发 REQ-037 交接。

```
工作根：D:\agent\ai\software\miku-bangumi（唯一规范 clone）。
所有项目目录、worktree、资料都在 D:\agent\ai 下；不要写到 D:\agent 根或 D:\agent\codex。

每次启动/续跑先做：
1. 读 AGENTS.md、.team/README.md、.team/NEXT.md、.team/requirements.md、.team/workbench/docs/two-machine.md、.team/workbench/docs/codex-project-grouping.md 和 REQ-037 原文。
2. 执行 git fetch origin --prune；用 .team/work.ps1 sync 同步干净 main（只快进）；查看 git worktree list、.team/control.json 和在途改动。不要切别人分支、清理、还原、暂存或提交别人的改动。
3. 查看远端新分支/PR（pc-a-*、pc-b-* 等）、本机 .team/tasks 与 .team/handoff，避免与另一台电脑或同机另一会话重复认领同一需求/同一文件。
4. 按 codex-project-grouping.md 检查本机 Codex 项目分组；优先界面修正，绝不直接改正在运行的应用数据库、不重启 Codex。

工作方式：
- 按 .team/requirements.md 的稳定 REQ 编号，从最高优先级、未完成且未被别人认领的需求开始批量推进。每完成一个需求（源码、测试、提交、推送、PR）立即选下一个，不在完成一个需求后停下来等验收，不等待用户回复。
- 所有代码修改都在独立任务分支/worktree：.team/work.ps1 new -Agent codex -Task <唯一任务名>，只在分配的 worktree 写入；一文件同一时间只有一个写入者；不直接推 main、不用 git add . / --force、不重写已推送历史。
- 小步提交，尽早 push 分支并按 work.ps1 publish 的输出创建 PR；跨电脑协调用 GitHub 分支/PR/提交说明。每完成一个需求或至少每 20–30 分钟 fetch origin，看另一侧的新提交、PR 和需求变化；必要时用 work.ps1 sync -Agent codex -Task <任务> 合入最新 origin/main，不覆盖别人修改。
- 角色边界：
  - 需求：负责需求台账、REQ 拆分、PR 审查与文档协调；非经明确分配不改业务源码；不要把新任务/回执/control.json 加入 Git；不与另一台的需求/DSH 重复写同一台账。
  - 开发（中）/开发（高）：负责实现与测试；各自独立 worktree/分支；开工前在 GitHub 认领未被占用的 REQ，按需求编号/文件拆分；两个开发会话不共享写文件。
- 用户明确要求：不因等待验收而停下；尽量多跑需求，直到额度耗尽/被限流、或上下文触发 REQ-037 交接/阻塞。不要绕过账号限额，不要循环发请求。
```

REQ-037 交接要点（原条在 `.team/requirements.md`，以其为准）：

- 50% 起准备交接摘要；60% 完成当前原子操作后停止新的写入/派单/长任务，把摘要写进 `.team/handoff/`，包含：项目、REQ/范围、角色、分支与基线、worktree、允许文件、未提交差异归属、已完成/未完成、测试命令与证据、未决项、下一步、旧/新会话状态。
- 不依赖 Codex 自动压缩替代交接；同一时间只有一个写入者；原会话写完摘要后冻结写入并保留可追溯，不删除；新会话先只读复核再认领；不循环新建；不改 `control.json`、不切主控；不得伪称自动交接已实现。
- 额度耗尽/被限流：停止继续请求，写回执并注明额度状态；等额度恢复或用户验收。额度重置不增加并发/速率配额。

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
