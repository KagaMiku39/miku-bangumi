# 米库追番 · 三端开发工作台交接包

更新时间：2026-12-27（Asia/Shanghai）

这是产品仓库里的**交接与初始化包**，不是第二套项目规则。开始开发后，日常协作仍以仓库根目录的 `AGENTS.md`、`.team/README.md`、`.team/NEXT.md` 和 `.team/requirements.md` 为准。本包只负责把本机的目录分组、三端入口、提示词和验收流程整理成可迁移材料。

私有仓库：<https://github.com/KagaMiku39/miku-bangumi>

> **当前夜间批次**：拉取 `main` 后先读 [.team/NEXT.md](../NEXT.md) 顶部、[REQ-038](../requirements.md) 和 [双设备固定分工表](docs/division-of-labor.md)。每条 GPT lane 只做分配给自己的 REQ 和文件，固定 worktree/分支、一个 REQ 一个 PR、跨机同行审阅，不抢单。REQ-030 的第二台电脑接入清单（按 [docs/new-machine.md](docs/new-machine.md) 与 [prompts/00-new-machine-setup.md](prompts/00-new-machine-setup.md)）保留作后续，今晚暂缓、不阻塞批次。

## 一眼看懂

- **每台电脑一份规范 clone**：`D:\agent\ai\software\miku-bangumi`，`main` 是整合基线并始终保持干净。
- **目录归集**：所有多 Agent 协作项目的源码、worktree、资料都放在 `D:\agent\ai` 下；`D:\agent\codex`、`D:\agent\dsh`、`D:\agent\minimax` 只是客户端默认/历史/运维目录，不放本项目源码或新项目文件夹。
- **任务独立隔离**：每个任务使用唯一分支和 `.agents\worktrees\<设备>-<端>-<任务>`；同机三端和两台电脑可以同时做不同任务。
- **通过 GitHub 协作**：任务分支推送后开 PR，审查和测试通过再合入 `main`；另一台同步 `origin/main` 后继续。详见 [two-machine.md](docs/two-machine.md)。
- **三种客户端**：DSH、Codex（当前界面及仓库内也称 GPT）、MiniMax。客户端名称可以不同，读完同一份仓库规则再开工。
- **不复制本机状态**：GitHub、DSH、Codex/ChatGPT、MiniMax 的登录、令牌、会话数据库、缓存、任务/回执目录只留在各自电脑。
- **不带着未提交现场走**：另一台电脑拿到的是提交历史、分支、标签和本交接包；未提交改动先由负责人在本机验证并推送任务分支，或明确导出补丁。

## 新电脑最短路径

先安装 Git for Windows（2.35+）、PowerShell 7 和 .NET 10 SDK，并让三款 Agent 客户端可正常登录。第一台电脑用 `pc-a`；第二台电脑使用唯一标识 `pc-b`（不能与第一台重复）。然后在 PowerShell 7 中执行：

```powershell
git clone https://github.com/KagaMiku39/miku-bangumi.git "D:\agent\ai\software\miku-bangumi"
pwsh -NoProfile -File "D:\agent\ai\software\miku-bangumi\.team\workbench\scripts\bootstrap.ps1" -MachineId pc-b
Set-Location "D:\agent\ai\software\miku-bangumi"
git config --local user.name "你的名字"
git config --local user.email "你的 GitHub 提交邮箱"
pwsh -NoProfile -File ".\.team\workbench\scripts\verify.ps1"
```

`bootstrap.ps1` 创建目录、兼容 junction、任务 worktree 池、缺失的本机运行文件和仓库本地 Git 配置（设备标识、长路径、`fetch.prune`、`pull.ff=only` 等）；它不修改应用数据库、不写登录凭据、不覆盖已有文件、不设置 `user.name/user.email`，也不执行任何 Git 分支写入。设备标识一旦设置不会被静默覆盖。`verify.ps1` 只读检查并给出 `PASS / WARN / FAIL`；`WARN` 要逐项处理或明确接受。

之后按 [新电脑部署手册](docs/new-machine.md) 在 DSH、Codex、MiniMax 里分别添加/打开规范工作区。首次让 Agent 接手机器时，复制 [新电脑部署提示词](prompts/00-new-machine-setup.md)；开始日常开发时，复制 [共享接手提示词](prompts/01-shared-continuation.md)，或对应端的专用版本。

## 任务 worktree 最短路径

```powershell
pwsh -NoProfile -File .\.team\work.ps1 sync
pwsh -NoProfile -File .\.team\work.ps1 new -Agent dsh -Task req-030
# 只在上一步输出的 .agents\worktrees\pc-b-dsh-req-030 中改动、测试、提交
pwsh -NoProfile -File .\.team\work.ps1 publish -Agent dsh -Task req-030
```

`publish` 只推送任务分支，不会强推或改写历史；打开它打印的 GitHub Compare 链接创建 PR。DSH 可在脚本创建后用 `enter_worktree -Name pc-b-dsh-req-030` 进入；Codex/MiniMax 用绝对路径作为会话/命令工作目录，不再复制一份仓库。

## 文件导航

| 路径 | 用途 |
|---|---|
| [docs/two-machine.md](docs/two-machine.md) | **两台电脑同时开发**：设备标识、任务 worktree、GitHub 分支/PR、冲突协调与清理 |
| [docs/division-of-labor.md](docs/division-of-labor.md) | **夜间固定分工**：六个 GPT lane 的 REQ/文件 owner、worktree 复用、跨机同行审阅与接受方式 |
| [../coordination/README.md](../coordination/README.md) | **GitHub 协同检查点**：开工前 fetch、每台设备独立回执文件、`TERMINATED` 终止消息与互查 |
| [docs/night-gpt-autocontinue.md](docs/night-gpt-autocontinue.md) | pc-b 夜间 GPT/Codex 自动续跑：额度重置唤醒、同角色接续会话、计划任务与启停 |
| [docs/workstation-map.md](docs/workstation-map.md) | 本机目录、三端配置位置与工作区快照 |
| [docs/collaboration.md](docs/collaboration.md) | 本机主控、任务与回执、文件归属与 PR 交付 |
| [docs/new-machine.md](docs/new-machine.md) | 另一台 Windows 电脑的部署、登录、添加工作区与验收步骤 |
| [docs/security.md](docs/security.md) | 哪些数据绝不能复制或提交，以及私密仓库的边界 |
| [prompts/00-new-machine-setup.md](prompts/00-new-machine-setup.md) | 交给任意 Agent 的部署/核验提示词 |
| [prompts/01-shared-continuation.md](prompts/01-shared-continuation.md) | 三端通用的日常接手提示词 |
| [prompts/02-dsh.md](prompts/02-dsh.md) / [03-codex.md](prompts/03-codex.md) / [04-minimax.md](prompts/04-minimax.md) | 三端各自的配置提醒与接手提示词 |
| [prompts/05-night-batch-gpt-continuation.md](prompts/05-night-batch-gpt-continuation.md) | 夜间批量续跑与双机协同：额度重置后自动启动需求/开发（中）/开发（高），按 REQ-037 交接并持续到额度耗尽 |
| [prompts/06-night-gpt-role.md](prompts/06-night-gpt-role.md) | 自动续跑脚本发给三个 GPT/Codex 角色的夜间启动提示词模板 |
| [scripts/bootstrap.ps1](scripts/bootstrap.ps1) | 幂等初始化：目录、junction、worktree 池、`control.json`、仓库本地 Git 配置、可选审查配置 |
| [scripts/verify.ps1](scripts/verify.ps1) | 只读验收并输出仍需人工完成的登录/分组事项 |
| [scripts/install-night-gpt.ps1](scripts/install-night-gpt.ps1) / [scripts/stop-night-gpt.ps1](scripts/stop-night-gpt.ps1) | 注册/启动/停止本机夜间自动续跑计划任务（状态与日志在 `.team/night-gpt/`） |
| [scripts/night-gpt-continue.py](scripts/night-gpt-continue.py) | 通过 Codex 官方 App Server stdio 接口读取额度、创建接续会话并在每个额度窗口发送夜间提示词 |
| [templates/control.json](templates/control.json) | 新电脑的主控初始状态，不携带旧电脑的调用与运行记录 |
| [templates/flash-review.yml](templates/flash-review.yml) | 可选的 DSH 只读审查配置模板，不含凭据 |
| [templates/codex-project-snippet.toml](templates/codex-project-snippet.toml) | Codex 项目信任项的参考片段；优先让界面自动写入 |

## 边界提醒

- 本交接包不携带别人尚未提交的 WIP；历史交接时旧工作区已有未提交改动，均保持原样。跨机继续工作先让负责人在任务分支提交并推送。
- [docs/workstation-map.md](docs/workstation-map.md) 记录本机观察快照。应用升级后数据库表和字段可能变化；以界面为准，不直接手改正在使用的数据库。
- 本机检索（`D:\agent\ai\projects\rag`）是可选加速器，包含独立数据库和账号文件，不在本仓库中。未部署时用 `git grep`、PowerShell 或编辑器搜索，不把检索不可用当成开发阻塞。
- 两台电脑的 `main` 整合由 GitHub PR 流程把关；本仓库已启用 `main` 分支保护（PR 必需、禁止强推/删除、管理员同样受限）。
