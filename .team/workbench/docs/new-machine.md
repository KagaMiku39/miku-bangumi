> 历史环境参考。旧提示词、并行与调度步骤均失效。只按 [REQ-040](../../NEXT.md) 操作。

# 另一台 Windows 电脑部署手册

目标：新电脑上只有一份规范产品 clone；DSH、Codex、MiniMax 都能在各自界面打开它并遵循仓库内同一套规则；两台电脑可以用独立任务 worktree 串行接力，再通过 GitHub PR 合入 `main`。账号登录、界面权限和模型选择由新电脑重新建立。

## 0. 先准备

| 项目 | 要求 | 说明 |
|---|---|---|
| 系统 | Windows（项目目标为 `net10.0-windows` / WinForms） | 进程、路径和目录联接都按 Windows 设计 |
| Git | Git for Windows 2.35+ + Git Credential Manager | 用于克隆仓库、提交分支并完成 PR；公开仓库读取可匿名，推送和 PR 需要自己的 GitHub 账号；脚本的 common-dir 解析和 `zdiff3` 冲突样式需要较新 Git；不复制另一台的 `.git-credentials` |
| PowerShell | PowerShell 7（`pwsh`） | `.team/team.ps1`、`.team/work.ps1` 要求 7.0；初始化脚本可用 5.1/7，但团队脚本必须 7 |
| .NET | .NET 10 SDK | 所有产品/测试工程目标为 `net10.0` 或 `net10.0-windows`；只有 .NET 9 或旧运行时不满足构建要求 |
| 编辑器/测试 | 项目当前所需的 IDE、Node 等按源码和测试说明 | 以仓库当前测试入口为准 |
| 网络 | 能访问 GitHub、各模型服务和 NuGet（按需） | 代理、镜像、VPN 在新机自行配置，不照抄另一台 |
| 应用 | DSH、Codex、MiniMax 桌面客户端 | 三个客户端分别登录新机上的有效账号 |
| GitHub 权限 | 仓库已公开，克隆无需协作者权限；提交 PR 需自己的 GitHub 账号，或由所有者添加为协作者 | 公开仓库对匿名用户只读；写入仍通过分支和 PR |

Windows 可用 `winget search` / `winget install` 或官网安装包安装 Git、PowerShell 7 和 .NET 10 SDK。安装或缺工具需要系统权限时先征得用户同意；安装后重开终端检查：

```powershell
git --version
pwsh --version
dotnet --list-sdks
```

`dotnet --list-sdks` 必须能看到 `10.x`。只有 `dotnet --info` 中旧版 host 而没有 SDK 不算通过；不要改项目目标框架来迁就旧工具链。

## 1. 取回仓库

先创建父目录，再克隆到规范路径：

```powershell
New-Item -ItemType Directory -Force -Path "D:\agent\ai\software" | Out-Null
git clone https://github.com/KagaMiku39/miku-bangumi.git "D:\agent\ai\software\miku-bangumi"
Set-Location "D:\agent\ai\software\miku-bangumi"
git status -sb
git branch --show-current
git remote -v
```

预期分支为 `main`，`origin` 指向上述 GitHub 仓库。公开仓库可直接匿名 clone；首次推送或创建 PR 时 Git Credential Manager 会打开浏览器或设备码登录。不要把令牌、密码、验证码发到聊天里。若目标目录已存在，先停下来检查它是什么，不要覆盖或 `git reset`。不直接拷贝另一台电脑的 `.git` 目录。

## 2. 重建本机目录骨架和设备标识

在第一台电脑使用 `pc-a`；第二台使用 `pc-b` 或另一个唯一的 2–16 位小写字母/数字/连字符标识。不要两台都填 `pc-a`。

```powershell
pwsh -NoProfile -File "D:\agent\ai\software\miku-bangumi\.team\workbench\scripts\bootstrap.ps1" -MachineId pc-b
git config --local user.name "你的名字"
git config --local user.email "你的 GitHub 提交邮箱"
```

脚本会：

- 创建 `D:\agent\ai\projects`、`D:\agent\ai\software`、`D:\agent\ai\archives`、`D:\agent\codex`、`D:\agent\minimax`、`D:\agent\dsh`（已存在则保留）；
- 在 `D:\agent\minimax\miku-bangumi-ui` 创建指向规范源码的 junction；若该路径已存在，只接受已指向同一规范源码的联接，否则报错停止；
- 创建任务 worktree 池 `.agents\worktrees` 和其忽略文件；若 `.team\control.json`、`.team\flash-review.yml` 缺失则从脱敏模板创建，不覆盖已有文件；
- 仅在本仓库 `.git/config` 设置 `miku.machineId`、长路径支持、`fetch.prune`、`pull.ff=only`、`push.autoSetupRemote`、`rerere` 等安全默认值；不改全局 Git 身份，不修改任何客户端数据库、登录状态或全局配置。

不要为了“重新开始”手工删除已存在的 `.git\config` 中的设备标识；如果脚本提示标识冲突，先确认这台电脑应使用哪个标识，再人工处理。若 `.team\control.json` 不存在，它只创建本机初始状态（`lead=codex`、代次 1、空运行表），这不是替用户任命主控。

## 3. 三端分别添加规范工作区

先启动并登录三款应用，让应用自己完成初始化和数据库迁移。然后在界面里把 `D:\agent\ai\software\miku-bangumi` 添加/打开为项目或工作区；不要直接复制另一台电脑的数据库，不要手改应用 SQLite / `workspace.json`。

| 客户端 | 操作 | 规范入口 | 不要做 |
|---|---|---|---|
| DSH | 登录后添加/打开工作区，指向规范路径 | 工作区标题可为 `米库追番（dsh, codex, minimax）` | 不手改 `.dsh\storages\workspace.json`；不把 `D:\agent\dsh` 当产品仓库 |
| Codex | 在项目/文件夹界面添加规范路径并在首次提示时信任 | 只保留一个规范项目 | 不重复添加同名同路径项目；不复制 `auth.json`、SQLite、会话缓存；不照搬另一台的代理/MCP/插件配置 |
| MiniMax | 在应用内添加规范路径为工作区，并在该工作区新建会话 | 工作区标题可为 `米库追番 (dsh, codex, minimax)`；默认工作目录保持 `D:\agent\minimax` | 不把 `miku-bangumi-ui` junction 再登记为第二个项目；不复制 `config.yaml`、`auth`、`v2\sqlite`、`v2\sessions` |

Codex 的参考信任片段在 [templates/codex-project-snippet.toml](../templates/codex-project-snippet.toml)。通常让 Codex 界面自动写入即可；如必须手改 `config.toml`，先退出应用、备份并只合并这一节，绝不整文件覆盖。

三端都可以先打开规范路径再开始；**开发任务开始后，每个任务使用独立的同名分支和 worktree**（`.agents\worktrees\<设备>-<端>-<任务>`），不再让三端争抢同一个业务工作树：

```powershell
pwsh -NoProfile -File .\.team\work.ps1 new -Agent dsh -Task workspace-01
# 只在该命令输出的路径内开发、测试、提交
pwsh -NoProfile -File .\.team\work.ps1 publish -Agent dsh -Task workspace-01
```

- DSH 创建后可用 `enter_worktree -Name pc-b-dsh-workspace-01` 进入（worktree 池和分支名对齐 DSH 原生设置）。
- Codex / MiniMax 把绝对任务路径作为会话或命令工作目录；不复制第二份仓库。
- 详细步骤、PR 和清理方式见 [two-machine.md](two-machine.md)。

仓库内 `AGENTS.md`、`.team/README.md`、`.team/NEXT.md` 是共同上下文；若某个客户端没有自动读入，把相应提示词粘贴为第一条消息并要求它先读这些文件。

## 4. 只读核验

```powershell
pwsh -NoProfile -File "D:\agent\ai\software\miku-bangumi\.team\workbench\scripts\verify.ps1"
pwsh -NoProfile -File "D:\agent\ai\software\miku-bangumi\.team\team.ps1" status
pwsh -NoProfile -File "D:\agent\ai\software\miku-bangumi\.team\work.ps1" status
```

第一项核对目录、Git、junction、worktree 池、机器标识、Git 身份、主控模板、PowerShell 和 .NET 状态；后两项分别确认真实 `team.ps1` 能读取主控、`work.ps1` 能识别设备与工作树。脚本的 `WARN` 不等于失败，但应逐项处理或明确接受；`FAIL` 必须先修复。登录、界面工作区归属、模型可用性仍需人工在三端各确认。

建议用隔离文档/测试做一次最小验证，例如让 Agent 只报告 `git status -sb`、当前主控、设备标识、分配到的 worktree 和未提交文件；不要一上来部署安装版或操作真实下载任务。

## 5. 给新电脑上的 Agent 第一段提示词

把 [prompts/00-new-machine-setup.md](../prompts/00-new-machine-setup.md) 的内容交给任意一端，让它完成环境自检和剩余人工项说明。三端的分组与登录完成后，开发会话用 [prompts/01-shared-continuation.md](../prompts/01-shared-continuation.md) 或对应端专用版本。

## 6. 可选：重建本机检索

另一台的 `D:\agent\ai\projects\rag` 是本机 WeKnora Lite/中文向量索引，有独立安装、数据库、模型和登录材料。新机可以按该目录自己的说明另外部署；它不在本仓库里，也不是开工前提。未部署时：

- 按 `AGENTS.md` 的精神，用 `git grep`、PowerShell 搜索、编辑器跳转定位需求/符号/调用；
- 直接读 `.team/requirements.md` 和根 `AGENTS.md` 的编号条目；
- 记录“索引未同步”，不阻塞代码开发，也不把无关项目收进米库索引。

## 7. 两台电脑继续在途工作

1. 先让原电脑对应任务负责人完成验证，在任务 worktree 用明确路径提交并推送任务分支，创建或更新 GitHub PR；不要把未提交差异复制过去。
2. 新电脑 `work.ps1 sync` 更新本机 `main`，再从 `origin/<任务分支>` 审阅，或等 PR 合入后从新 `main` 开自己的任务 worktree。
3. 不直接拷贝正在运行的 `.git` 目录，不把二进制数据库或日志当作源码交接。

## 常见卡点

- **`pwsh` 找不到 / 团队脚本报版本错误**：安装 PowerShell 7，重开终端，用 `pwsh` 执行；不要用 Windows PowerShell 5.1 强行跑团队脚本。
- **`dotnet` 找不到 net10 目标**：安装 .NET 10 SDK 并重开终端；不要改项目目标框架迁就旧 SDK。
- **`git clone` 要求登录或 404**：先确认 URL、网络和代理；公开仓库可匿名 clone，推送或创建 PR 时才需要登录有写入权限的 GitHub 账号。若仓库再次变为私有，先确认当前账号有访问权限。
- **`miku.machineId` 未设置或两台重复**：每台用唯一标识；已设置后 `bootstrap.ps1` 不会覆盖，请联系维护者确认后处理。
- **重复项目/路径显示不同**：先核对项目指向的真实路径和 junction；显示名、盘符大小写、全半角括号不代表两份源码。任务 worktree 不是第二份 clone，不要另克隆一份产品代码。
- **Agent 仍提旧工作区或 RAG**：以新对话里的用户本轮指示、仓库当前规则为准；旧会话记录只是线索。RAG 缺失按上节降级。
- **GitHub 推送被拒**：先 `git fetch origin`，在任务分支用 `work.ps1 sync` 合入最新 `origin/main` 后重试；不要强推或覆盖远端。
