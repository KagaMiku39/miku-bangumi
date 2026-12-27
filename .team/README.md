# 米库追番协作

GPT / Codex、DSH、MiniMax 在每个本机规范仓库 `D:\agent\ai\software\miku-bangumi` 内协作；跨电脑只用 GitHub 交换提交，不开共享目录、不复制 `.git`。先读根目录 `AGENTS.md`，跨设备日常流程见 [workbench/docs/two-machine.md](workbench/docs/two-machine.md)。

## 工作树与并行

- 规范主工作树保持在 `main` 且干净；它是整合基线和本机主控入口，不直接放业务改动。
- 每个任务用 `.\.team\work.ps1 new -Agent <codex|dsh|minimax> -Task <任务>` 从最新 `origin/main` 创建独立分支和 `.agents\worktrees\<设备>-<端>-<任务>`。分支名含设备标识，两台电脑同名任务不会在远端相撞。
- 一个任务 worktree 只有一个写入者；一个文件同一时间只有一个写入者。任务开始前在 `.team/tasks`（本机）或 GitHub Issue / PR 描述（跨设备）列出允许文件、接口、验收和禁止项；重叠时交接后串行。
- 完成后只按明确路径暂存和提交自己的改动，`work.ps1 publish` 推送任务分支并给出 GitHub PR 创建链接；审查、验证通过后合入 `main`。不直接推 `main`、不使用 `git add .` / `git commit -a`、不强制推送、不重写已推送历史。
- 需要合并最新 `main` 时在自己的任务分支运行 `work.ps1 sync -Agent ... -Task ...`（内部是 `git merge origin/main`），冲突只在任务 worktree 解决，不带入规范主工作树。

## 主控与状态

主控记录在规范主工作树 `.team/control.json`，`team.ps1` 从任何本机 worktree 调用都会使用它。用 PowerShell 7 执行 `.\.team\team.ps1 status`；在创建任务之外的写入、合并和部署前，主控按实时身份/代次执行 `.\.team\team.ps1 check -As codex -Generation 7`（代次以实时状态为准）。只有用户要求交接时，由旧主控收齐在途任务、保存验收记录，再执行 `.\.team\team.ps1 switch -As codex -Generation 7 -To dsh -Note '接手说明'`。切换不会唤醒对方或自动阻止编辑；新主控先确认 `check` 通过。主控只在本机生效，不是跨电脑锁。

## 任务与回执

- 本机任务说明放 `.team/tasks`，回执写 `.team/handoff` 同名文件；新生成内容默认是本机运行状态，不进 Git，也不跨电脑同步；仓库历史仍跟踪 7 个旧任务/回执文件（见 `workbench/docs/security.md`）。跨设备任务用 GitHub Issue/PR 或受版本控制的文档承载说明和验收。
- DSH 或 MiniMax 会话接收任务路径即可工作；主控用 `git worktree list`、各自的 `git status` 和 PR 差异核对边界。回执只是报告，不扩大授权；未收到回执先检查会话，避免重复发单。
- `team.ps1 review` 仅供脱敏短片段只读审查，headless 登录尚未验证成功。桌面任务独立于脚本计数，本轮上限两次。不自动互调、充值或复制凭据。不要将数据库、配置、个人链接、缓存、视频、用户日志和发布目录提交到 Git。

## 合并、发布与参考

- 修改后按范围运行 `Tests/Desktop`、`Feed`、`LoginShortcut`、`Recycling`、`TorrentGuard`；PR 记录实际运行的测试与未决项。发布用全新输出目录，先核对实际进程和全局暂停，备份后只替换已审核程序文件；普通启动或 `--background` 不解除暂停，`--tray` 用于登录自启并会触发恢复，不能用于暂停状态的部署测试。
- 本仓库的 `main` 已启用 GitHub 分支保护：必须经 PR、禁止强推和删除，且对管理员同样生效。平台规则与本地脚本共同约束流程。
- 参考 [Agentplane](https://github.com/composio-community/agentplane) 的共享目录和独立 worktree 选择、[Linux.do 的分工讨论](https://linux.do/t/topic/1773192) 和 [OpenAI 并行任务指南](https://developers.openai.com/api/docs/guides/responses-multi-agent)。
