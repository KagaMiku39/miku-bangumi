# 三端开发工作台地图（2026-12-27 快照）

本页记录交接时从本机实际配置和只读元数据中确认的结构。它解释“为什么这样分组”，不是要求把旧电脑的应用数据整目录复制过去。路径以目标电脑实际用户名和盘符为准；本仓库采用相同的 `D:\agent` 布局可以让仓库里的既有说明直接成立。

## 1. 目录分组

```text
D:\agent\
├─ ai\
│  ├─ software\miku-bangumi\          ← 规范产品仓库；三端共用、当前在 main
│  ├─ projects\
│  │  ├─ rag\                         ← 本机可检索索引，独立且可选，不在本仓库
│  │  └─ miku-bangumi\mikan-observer\ ← 观察器，独立项目
│  ├─ archives\                       ← 历史快照/归档
│  └─ REQ-...\                        ← 隔离验证、备份、截图等临时证据
├─ codex\                             ← Codex 的默认项目根/历史工作目录
├─ minimax\
│  ├─ miku-bangumi-ui → D:\agent\ai\software\miku-bangumi
│  └─ artifacts\ reports\ .scratch\ … ← MiniMax 的产物和临时工作
└─ dsh\                               ← DSH 的 “dsh” 工作区，也是本次交接整理现场
```

要点：

- **规范源码只放一份**：产品代码、需求台账、协作脚本都在 `D:\agent\ai\software\miku-bangumi`。
- `D:\agent\minimax\miku-bangumi-ui` 是指向规范源码的 Windows 目录联接（junction），不是第二份拷贝，也不是另一个需要单独提交的仓库。新电脑由初始化脚本重建它。
- `D:\agent\codex`、`D:\agent\minimax`、`D:\agent\dsh` 各自是客户端的默认/历史目录，不等于产品源码。不要把历史目录里的旧副本当成当前开发树。
- `D:\agent\ai\projects\rag` 是检索工具，不是产品源码；其中的 `data`、`account.json`、`.env.lite`、索引和日志不应进 Git。`D:\agent\ai\archives`、`REQ-*` 的用户数据与验证产物也不属于源码仓库。

## 2. 三种客户端实际如何分组

| 客户端 | 配置文件/规则入口 | 实际项目记录 | 规范入口 |
|---|---|---|---|
| DSH | `%USERPROFILE%\.dsh\AGENTS.md`；桌面 profile 在 `%USERPROFILE%\.dsh\profiles\desktop` | `%USERPROFILE%\.dsh\storages\workspace.json`（unit 版本 3） | 工作区 **米库追番（dsh, codex, minimax）** → `D:\agent\ai\software\miku-bangumi`；另有 **dsh** → `D:\agent\dsh` |
| Codex | `%USERPROFILE%\.codex\AGENTS.md`、`%USERPROFILE%\.codex\config.toml` | `%USERPROFILE%\.codex\state_5.sqlite` 的 `projects`、`project_roots`、`threads`；界面状态在 `%USERPROFILE%\.codex\.codex-global-state.sqlite` | **一个规范项目 米库追番**：主文件夹 `D:\agent\ai\software\miku-bangumi`，附加文件夹 `D:\agent\ai`；`需求`、`开发（中）`、`开发（高）` 及历史导入会话都归在它下面。2026-12-27 已合并并移除旧的重复项目 `miku-bangumi`。 |
| MiniMax | `%USERPROFILE%\.minimax\config.yaml`；`config.workingDirectory = D:\agent\minimax` | `%USERPROFILE%\.minimax\v2\sqlite\runtime-state.sqlite` 的 `local_runtime_projects`、`local_runtime_sessions` | 工作区 **米库追番 (dsh, codex, minimax)**（此处是半角括号）→ `D:\agent\ai\software\miku-bangumi`；另有默认项目 `D:\agent\minimax` |

观察结论：

1. **真正共享的是源码与规则**：三端都登记了规范源码路径；显示名称和括号全半角并不影响源码共享，路径才是关键。
2. Codex 本机在 2026-12-27 之前有两个项目条目指向同一目录，是历史重复；已合并为唯一的 `米库追番`。新电脑应按界面正常添加一次，不要为了“复制旧机”再制造一个重复的 `miku-bangumi` 项目。完整检查与修正流程见 [codex-project-grouping.md](codex-project-grouping.md)。
3. MiniMax 的默认工作目录是 `D:\agent\minimax`，但产品开发会话使用它的规范项目工作区，而不是把 `D:\agent\minimax` 当产品根目录。`miku-bangumi-ui` 仅用于兼容旧的目录约定。
4. DSH 的 `dsh` 工作区用于本机运维和交接整理，不是产品开发会话。

## 3. 三套配置里真正可迁移的部分

### 三端共同

- 仓库内 `AGENTS.md`：项目级共同规则，三端都应在开工前读取。
- `.team/README.md`：同一目录/同一分支、主控/代次、任务与回执、并行文件归属。
- `.team/NEXT.md`、`.team/requirements.md`：当前优先事项和稳定编号的需求台账。
- `.team/team.ps1`：主控状态和任务脚本；需要 PowerShell 7。
- `.team/workbench/`：本次新增的迁移说明、提示词与初始化/校验脚本。

### DSH

- 项目工作区在桌面界面登记，标题可用 `米库追番（dsh, codex, minimax）`。
- `%USERPROFILE%\.dsh\AGENTS.md` 是本机桌面安装路径等全局说明，不是项目提示词；旧电脑里的 `app.asar`、临时解包镜像、本机修复目录不要复制。
- `.credentials.yaml`、`sessions`、`storages`、`profiles/*/node_modules`、缓存、工作区搬家备份都是本机状态。
- 旧机曾为 DSH 0.4 修复 `dsh-workspace-mover 2.4.5` 的会话分组/迁移兼容问题；该修复和备份留在旧机 `D:\agent\dsh`，不属于产品仓库，也不应作为跨机必需配置。新电脑优先用当前官方版本的原生工作区功能。

### Codex

- `config.toml` 中与会话分组最有用的记录是可选的 `[projects.'<规范路径>'] trust_level = "trusted"`。界面项目和线程归属以 Codex 自己的状态库为准；每台电脑开工前按 [codex-project-grouping.md](codex-project-grouping.md) 先检查有没有重复项目、未归属线程或历史残留根目录，检测到就先修正。
- 旧机配置还包括具体模型、推理强度、插件、MCP、本地代理、外观、音频等机器/账号状态；它们不是交接所需的最小配置，整文件复制会带入本机路径和偏好。
- `auth.json`、`.env`、SQLite 状态库、会话目录、技能/插件缓存、登录信息不得复制。
- `%USERPROFILE%\.codex\AGENTS.md` 旧机只记录了本机图片预览偏好；新机按需写自己的全局偏好，不要覆盖共享项目规则。

### MiniMax

- 可迁移的是“默认目录 `D:\agent\minimax` + 规范产品工作区 + 兼容 junction”的结构，以及在该工作区打开会话。
- `config.yaml` 含账号/供应商密钥与个人模型、记忆、权限偏好。旧机观察到默认模型、记忆、顾问模型以及 `bypassPermissions` 等设置；这些设置依赖账号、版本和安全取舍，**不得原样发布或自动复制**。
- `agents\.builtin` 是客户端内置 Agent 定义，不是本项目文件，不修改、不复制到仓库。
- `auth`、`v2\sqlite`、`v2\sessions`、`v2\workspaces`、缓存、token、应用 `AppData` 状态都是本机运行数据。新机自行登录并让界面重建。

## 4. 本机检索与真实工具状态

- 检索入口：`D:\agent\ai\projects\rag\search.ps1`。它维护本机 WeKnora Lite 与中文向量索引，按 `AGENTS.md` 用于定位需求和符号，最终仍以源码为准。
- 它含数据库、模型缓存和登录材料，不在本私有仓库内，也不是三端共享工作的硬前提。未安装时用 `git grep`、PowerShell `Select-String` 或编辑器搜索；在台账里标记检索待同步即可。
- 交接当天旧机默认 `dotnet` 只有 9.x SDK，而项目目标框架是 `net10.0` / `net10.0-windows`；旧机 PATH 上也只有 Windows PowerShell 5.1，而 `.team/team.ps1` 声明需要 PowerShell 7。新电脑请直接准备 .NET 10 SDK 和 PowerShell 7，不要照搬这两个缺口。
- 项目是 Windows 桌面/WinForms 工程，新电脑按 Windows 环境部署；测试与发布命令以最新 `AGENTS.md`、`.team/NEXT.md` 和源码为准。
