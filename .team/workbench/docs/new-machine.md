# 另一台 Windows 电脑部署手册

目标：新电脑上只有一个规范产品源码副本；DSH、Codex、MiniMax 都能在各自的界面里打开它，并遵循仓库内同一套协作规则。账号登录、界面权限和模型选择由新电脑重新建立。

## 0. 先准备

| 项目 | 要求 | 说明 |
|---|---|---|
| 系统 | Windows（项目目标为 `net10.0-windows` / WinForms） | 进程、路径和目录联接都按 Windows 设计 |
| Git | Git for Windows + Git Credential Manager | 用于访问私有仓库；不需要复制旧机 `.git-credentials` |
| PowerShell | PowerShell 7（`pwsh`） | `.team/team.ps1` 明确要求 7.0；部署脚本可用 5.1/7，但团队脚本必须 7 |
| .NET | .NET 10 SDK | 项目需要 `net10.0` / `net10.0-windows`；仅有 .NET 9 不够 |
| 编辑器/测试 | 项目当前所需的 IDE、Node 等按源码和测试说明 | 交接时旧机有 Node 24，但以仓库当前测试入口为准 |
| 网络 | 能访问 GitHub、各模型服务和 NuGet（按需） | 代理、镜像、VPN 在新机自行配置，不照抄旧机 |
| 应用 | DSH、Codex、MiniMax 桌面客户端 | 三个客户端分别登录新机上的有效账号 |
| GitHub 权限 | 同一账号 `KagaMiku39`，或由仓库所有者添加为私密仓库协作者 | 私有仓库默认只有所有者和受邀协作者可见 |

Windows 可用 `winget search` / `winget install` 或官网安装包安装 Git、PowerShell 7 和 .NET 10 SDK。安装后重开终端检查：

```powershell
git --version
pwsh --version
dotnet --list-sdks
```

`dotnet --list-sdks` 必须能看到 `10.x`。旧机交接时默认只有 9.0.315，且 PATH 上没有 `pwsh`；新机不要沿用这个状态。

## 1. 取回私有仓库

先创建父目录，再克隆到规范路径：

```powershell
New-Item -ItemType Directory -Force -Path "D:\agent\ai\software" | Out-Null
git clone https://github.com/KagaMiku39/miku-bangumi.git "D:\agent\ai\software\miku-bangumi"
Set-Location "D:\agent\ai\software\miku-bangumi"
git status -sb
git branch --show-current
git remote -v
```

预期分支为 `main`，`origin` 指向上述 GitHub 私有仓库。首次访问时 Git Credential Manager 会打开浏览器或设备码登录；不要把令牌、密码、验证码发到聊天里。若目标目录已存在，先停下来检查它是什么，不要覆盖或 `git reset`。

如另一人需要访问：由 `KagaMiku39` 在 GitHub 仓库的 Settings → Collaborators 中添加；不要在文档或聊天中共享个人访问令牌。

## 2. 重建本机目录骨架

```powershell
pwsh -NoProfile -File "D:\agent\ai\software\miku-bangumi\.team\workbench\scripts\bootstrap.ps1"
```

脚本会：

- 创建 `D:\agent\ai\projects`、`D:\agent\ai\software`、`D:\agent\ai\archives`、`D:\agent\codex`、`D:\agent\minimax`、`D:\agent\dsh`（已存在则保留）；
- 在 `D:\agent\minimax\miku-bangumi-ui` 创建指向规范源码的 junction；若该路径已存在则只接受已指向同一规范源码的联接，否则报错停止；
- 仅在 `.team\control.json` 缺失时创建新电脑的初始主控状态；不覆盖现有文件；
- 仅在 `.team\flash-review.yml` 缺失时复制可选的 DSH 审查配置模板；
- 不修改任何客户端数据库、登录状态或全局配置。

如果 `D:\agent\minimax\miku-bangumi-ui` 已是普通目录或指向别处，脚本会停止，不会替你删除。先确认里面是否有用户数据，再人工处理。

## 3. 三端分别添加规范工作区

先启动并登录三款应用，由应用自己完成初始化和数据库迁移。然后在界面里把 `D:\agent\ai\software\miku-bangumi` 添加/打开为项目或工作区；不要直接复制旧机数据库。

| 客户端 | 操作 | 规范入口 | 不要做 |
|---|---|---|---|
| DSH | 登录后添加/打开工作区，指向规范路径 | 工作区标题可为 `米库追番（dsh, codex, minimax）` | 不手改 `.dsh\storages\workspace.json`；不把 `D:\agent\dsh` 当产品仓库 |
| Codex | 在项目/文件夹界面添加规范路径并在首次提示时信任，再把 `D:\agent\ai` 添加为同一项目的附加文件夹 | 只保留一个规范项目；旧机名称是 `米库追番`，主文件夹为规范源码，附加文件夹为 `D:\agent\ai` | 不另建第二个叫 `miku-bangumi` 的项目；不重复添加同路径项目；不复制 `auth.json`、SQLite、会话缓存；不照搬旧代理/MCP/插件配置 |
| MiniMax | 在应用内添加规范路径为工作区，并在该工作区新建会话 | 工作区标题可为 `米库追番 (dsh, codex, minimax)`；默认工作目录保持 `D:\agent\minimax` | 不把 `miku-bangumi-ui` junction 再登记为第二个项目；不复制 `config.yaml`、`auth`、`v2\sqlite`、`v2\sessions` |

Codex 的参考信任片段在 [templates/codex-project-snippet.toml](../templates/codex-project-snippet.toml)。通常让 Codex 界面自动写入即可；如必须手改 `config.toml`，先退出应用、备份并只合并这一节，绝不整文件覆盖。

### Codex 项目分组自检（开始开发前必做）

每台电脑都先按 [codex-project-grouping.md](codex-project-grouping.md) 检查：只保留一个规范 Codex 项目（建议显示名 `米库追番`），主文件夹是 `D:\agent\ai\software\miku-bangumi`，附加文件夹是 `D:\agent\ai`；`米库追番｜需求`、`开发（中）`、`开发（高）` 等产品会话都在这个项目下，“最近”里没有它们。

- `D:\agent\ai` 是项目资料总目录；真正放代码和 `AGENTS.md` 的主文件夹仍是规范源码路径。不要把主文件夹改成只有 `D:\agent\ai` 而丢掉源码规则发现。
- 仓库名 `miku-bangumi` 不是要求再建一个同名的第二个 Codex 项目；重复项目是状态漂移，要合并/移除，不要保留。
- 如果检查到重复项目、未归属会话、残留的 `D:\agent\codex` 或 Unity 根目录，先按该文档修正（优先界面操作，必要时备份并退出应用后修复本机数据库，需用户明确同意），再开始开发。

三端都是先打开**规范源码路径**，再新建/接手会话。仓库内 `AGENTS.md`、`.team/README.md` 和 `.team/NEXT.md` 是共同上下文；若某个客户端没有自动读入，把下面提示词粘贴为第一条消息并要求它先读这些文件。

## 4. 只读核验

```powershell
pwsh -NoProfile -File "D:\agent\ai\software\miku-bangumi\.team\workbench\scripts\verify.ps1"
pwsh -NoProfile -File "D:\agent\ai\software\miku-bangumi\.team\team.ps1" status
```

第一项核对目录、Git、junction、主控初始文件、PowerShell 与 .NET 状态；第二项确认真实 `team.ps1` 能读取主控。脚本的 `WARN` 不等于失败，但应逐项处理或明确接受；`FAIL` 必须先修复。登录、界面工作区归属、模型可用性仍需人工在三端各确认。

建议用隔离文档/测试做一次最小验证，例如让 Agent 只报告 `git status -sb`、当前主控和它读到的未提交文件；不要一上来部署安装版或操作真实下载任务。

## 5. 给新电脑上的 Agent 第一段提示词

把 [prompts/00-new-machine-setup.md](../prompts/00-new-machine-setup.md) 的内容交给任意一端，让它完成环境自检和剩余人工项说明。三端的分组与登录完成后，开发会话用 [prompts/01-shared-continuation.md](../prompts/01-shared-continuation.md) 或对应端专用版本。

## 6. 可选：重建本机检索

旧机 `D:\agent\ai\projects\rag` 是本机 WeKnora Lite/中文向量索引，有独立安装、数据库、模型和登录材料。新机可以按该目录自己的说明另外部署；它不在本仓库里，也不是开工前提。未部署时：

- 按 `AGENTS.md` 的精神，用 `git grep`、PowerShell 搜索、编辑器跳转定位需求/符号/调用；
- 直接读 `.team/requirements.md` 和根 `AGENTS.md` 的编号条目；
- 记录“索引未同步”，不阻塞代码开发，也不把无关项目收进米库索引。

## 7. 旧电脑未提交现场怎么处理

本次上传不包含别人尚未提交的修改。如果新电脑要继续旧机上的进行中工作：

1. 先让旧机对应文件负责人完成验证并自行提交推送到协作分支，或明确同意把差异导出为补丁；
2. 新机先同步 `main`，再按同一套文件归属规则应用，避免和已有提交冲突；
3. 不直接拷贝正在运行的 `.git` 目录，不把二进制数据库或日志当作源码交接。

## 常见卡点

- **`pwsh` 找不到 / `team.ps1` 报版本错误**：安装 PowerShell 7，重开终端，用 `pwsh` 执行；不要用 Windows PowerShell 5.1 强行跑团队脚本。
- **`dotnet` 找不到 net10 目标**：安装 .NET 10 SDK 并重开终端；不要改项目目标框架迁就旧 SDK。
- **`git clone` 要求登录或 404**：私有仓库对未认证用户也可能显示 404；先确认登录的是有权限的 GitHub 账号，或在浏览器确认仓库存在且私有可见。
- **重复项目/路径显示不同**：先核对项目指向的真实路径和 junction；显示名、盘符大小写、全半角括号不代表两份源码。只保留一个规范入口。
- **Agent 仍提旧工作区或 RAG**：以新对话里的用户本轮指示、仓库当前规则为准；旧会话记录只是线索。RAG 缺失按上节降级。
