# miku-bangumi

米库追番的私有开发仓库：Windows 桌面源码、需求台账与三端（DSH、Codex、MiniMax）共享协作规则都在这里。仓库为私密项目，不公开分发；账号、密钥、会话数据库、用户下载数据和本机检索索引不进入 Git。

> **当前优先级以 [.team/NEXT.md](.team/NEXT.md) 顶部为准**：夜间批次按 [REQ-038](.team/requirements.md) 与 [双设备固定分工表](.team/workbench/docs/division-of-labor.md) 执行；REQ-030 的第二台电脑接入清单保留作后续，不阻塞今晚批次。

## 接手与换电脑

- **两台电脑同时开发**：[.team/workbench/docs/two-machine.md](.team/workbench/docs/two-machine.md) — 每台电脑一份独立 clone，任务用独立分支与 worktree，经 GitHub PR 合入 `main`。
- **三端工作台交接包**：[.team/workbench/README.md](.team/workbench/README.md) — 目录分组、三端入口、可复制提示词、初始化与校验脚本。
- **新电脑部署手册**：[.team/workbench/docs/new-machine.md](.team/workbench/docs/new-machine.md)
- **给 Agent 的部署提示词**：[.team/workbench/prompts/00-new-machine-setup.md](.team/workbench/prompts/00-new-machine-setup.md)
- **日常开发接手提示词**：[.team/workbench/prompts/01-shared-continuation.md](.team/workbench/prompts/01-shared-continuation.md)

最短路径（Windows，PowerShell 7；每台电脑各做一次，设备标识不能重复）：

```powershell
git clone https://github.com/KagaMiku39/miku-bangumi.git "D:\agent\ai\software\miku-bangumi"
pwsh -NoProfile -File "D:\agent\ai\software\miku-bangumi\.team\workbench\scripts\bootstrap.ps1" -MachineId pc-a
Set-Location "D:\agent\ai\software\miku-bangumi"
git config --local user.name "你的名字"
git config --local user.email "你的 GitHub 提交邮箱"
pwsh -NoProfile -File ".\.team\workbench\scripts\verify.ps1"
```

第二台电脑把 `pc-a` 换成 `pc-b`。项目需要 .NET 10 SDK；团队脚本需要 PowerShell 7。三款客户端分别登录并在界面里添加/打开规范工作区，不要复制旧电脑的应用数据库或凭据。

开始一个开发任务：

```powershell
pwsh -NoProfile -File .\.team\work.ps1 new -Agent dsh -Task req-030
# 只在脚本输出的 .agents\worktrees\<设备>-<端>-<任务> 中修改、验证、提交
pwsh -NoProfile -File .\.team\work.ps1 publish -Agent dsh -Task req-030
```

## 开发规则入口

开始任何开发前先读：

1. [AGENTS.md](AGENTS.md)：共享工作区、任务 worktree、检索、接手与协作总规则。
2. [.team/README.md](.team/README.md)：主控/代次、任务与回执、并行文件归属。
3. [.team/NEXT.md](.team/NEXT.md)：当前优先事项与会话接手顺序。
4. [.team/requirements.md](.team/requirements.md)：按 REQ 编号维护的需求台账。
5. [.team/workbench/docs/two-machine.md](.team/workbench/docs/two-machine.md)：两台电脑同时开发、GitHub 分支/PR 与清理流程。

每台电脑以 `D:\agent\ai\software\miku-bangumi` 的 `main` 为整合基线，规范主工作树始终保持干净；三端不各自复制源码，也不在 `main` 上直接堆未隔离改动。历史会话、旧报告和旧部署命令只作线索，以当前源码、规则和用户本轮指示为准。
