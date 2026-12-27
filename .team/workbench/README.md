# 米库追番 · 三端开发工作台交接包

更新时间：2026-12-27（Asia/Shanghai）

这是产品仓库里的**交接与初始化包**，不是第二套项目规则。开始开发后，日常协作仍以仓库根目录的 `AGENTS.md`、`.team/README.md`、`.team/NEXT.md` 和 `.team/requirements.md` 为准。本包只负责把本机的目录分组、三端入口、提示词和验收流程整理成可迁移材料。

私有仓库：<https://github.com/KagaMiku39/miku-bangumi>

## 一眼看懂

- **一份源码**：`D:\agent\ai\software\miku-bangumi` 是唯一规范工作区，三端共享同一个工作树和 `main` 分支。
- **三种客户端**：DSH、Codex（当前界面及仓库内也称 GPT）、MiniMax。客户端名称可以不同，读完同一份仓库规则再开工。
- **不复制账号状态**：GitHub、DSH、Codex/ChatGPT、MiniMax 的登录、令牌、会话数据库都只留在各自电脑。
- **不带着未提交现场走**：新电脑拿到的是提交历史、分支、标签和本交接包；旧电脑上别人尚未提交的改动不会被擅自提交或推送。

## 新电脑最短路径

先安装 Git for Windows、PowerShell 7 和 .NET 10 SDK，并让三款 Agent 客户端可正常登录。然后在 PowerShell 7 中执行：

```powershell
git clone https://github.com/KagaMiku39/miku-bangumi.git "D:\agent\ai\software\miku-bangumi"
pwsh -NoProfile -File "D:\agent\ai\software\miku-bangumi\.team\workbench\scripts\bootstrap.ps1"
pwsh -NoProfile -File "D:\agent\ai\software\miku-bangumi\.team\workbench\scripts\verify.ps1"
```

`bootstrap.ps1` 只创建目录、兼容用的目录联接（junction）、缺失的本地运行文件；它不修改应用数据库、不写登录凭据、不覆盖已有文件，也不执行任何 Git 写入。`verify.ps1` 只读检查并给出 `PASS / WARN / FAIL`。

之后按 [新电脑部署手册](docs/new-machine.md) 在 DSH、Codex、MiniMax 里分别添加/打开规范工作区。首次让 Agent 接手机器时，复制 [新电脑部署提示词](prompts/00-new-machine-setup.md)；开始日常开发时，复制 [共享接手提示词](prompts/01-shared-continuation.md)，或对应端的专用版本。

## 文件导航

| 路径 | 用途 |
|---|---|
| [docs/workstation-map.md](docs/workstation-map.md) | 2026-12-27 的本机目录、三端配置位置与分组实测 |
| [docs/collaboration.md](docs/collaboration.md) | 同一工作树、`main`、主控、文件归属、REQ 与交接回执 |
| [docs/new-machine.md](docs/new-machine.md) | 另一台 Windows 电脑的部署、登录、添加工作区与验收步骤 |
| [docs/codex-project-grouping.md](docs/codex-project-grouping.md) | 每台电脑开工前先检查的 Codex 项目分组：只保留一个规范项目、源文件夹与未归属线程的检查/修正 |
| [docs/security.md](docs/security.md) | 哪些数据绝不能复制或提交，以及私密仓库的边界 |
| [prompts/00-new-machine-setup.md](prompts/00-new-machine-setup.md) | 交给任意 Agent 的部署/核验提示词 |
| [prompts/01-shared-continuation.md](prompts/01-shared-continuation.md) | 三端通用的日常接手提示词 |
| [prompts/02-dsh.md](prompts/02-dsh.md) / [03-codex.md](prompts/03-codex.md) / [04-minimax.md](prompts/04-minimax.md) | 三端各自的配置提醒与接手提示词 |
| [scripts/bootstrap.ps1](scripts/bootstrap.ps1) | 幂等初始化：目录、junction、`control.json`、可选审查配置 |
| [scripts/verify.ps1](scripts/verify.ps1) | 只读验收并输出仍需人工完成的登录/分组事项 |
| [templates/control.json](templates/control.json) | 新电脑的主控初始状态，不携带旧电脑的调用与运行记录 |
| [templates/flash-review.yml](templates/flash-review.yml) | 可选的 DSH 只读审查配置模板，不含凭据 |
| [templates/codex-project-snippet.toml](templates/codex-project-snippet.toml) | Codex 项目信任项的参考片段；优先让界面自动写入 |

## 边界提醒

- 本交接包不携带别人尚未提交的 WIP；交接整理开始前，旧工作区已有 14 个已跟踪文件被修改、1 个新测试文件未跟踪，均保持原样。
- [docs/workstation-map.md](docs/workstation-map.md) 记录的是 2026-12-27 的观察快照。应用升级后，数据库表和配置字段可能变化；以界面为准，不直接手改正在使用的数据库。
- 本机检索（`D:\agent\ai\projects\rag`）是可选加速器，包含独立数据库和账号文件，不在本仓库中。未部署时用 `git grep`、PowerShell 或编辑器搜索，不把检索不可用当成开发阻塞。
