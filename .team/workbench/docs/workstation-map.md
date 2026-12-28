> 历史环境参考。旧提示词、并行与调度步骤均失效。只按 [REQ-040](../../NEXT.md) 操作。

# 三端开发工作台地图（2026-12-27 部署快照）

本页说明本机目录分组、客户端入口和建议的迁移边界。路径以目标电脑实际用户名和盘符为准；仓库采用相同的 `D:\agent` 布局，使仓库里的既有说明可直接成立。

## 1. 目录分组

```text
D:\agent\
├─ ai\
│  ├─ software\miku-bangumi\          ← 每台电脑唯一的规范 clone；规范主工作树在 main 且干净
│  │  ├─ .agents\worktrees\<名字>\     ← 本机任务 worktree 池（Git 忽略；与分支同名）
│  │  └─ .team\                        ← 协作规则、脚本和本机运行状态
│  ├─ projects\
│  │  ├─ rag\                         ← 可选的检索索引，独立且不在本仓库
│  │  └─ miku-bangumi\mikan-observer\ ← 观察器，独立项目
│  └─ archives\                       ← 历史快照/归档
├─ codex\                             ← Codex 的默认项目根/历史工作目录
├─ minimax\
│  ├─ miku-bangumi-ui → D:\agent\ai\software\miku-bangumi
│  └─ artifacts\ reports\ .scratch\ … ← MiniMax 的产物和临时工作
└─ dsh\                               ← DSH 的 “dsh” 工作区，也是本机运维/交接现场
```

要点：

- **规范源码只有一份 clone**：产品代码、需求台账、协作脚本都在 `D:\agent\ai\software\miku-bangumi`。`.agents\worktrees` 下的任务 worktree 共享同一个 Git 对象库，不是第二份 clone，不进 Git，也不跨电脑同步。
- `D:\agent\minimax\miku-bangumi-ui` 是指向规范源码的 Windows 目录联接（junction），用于兼容旧路径，不是需要单独提交的仓库。新电脑由初始化脚本重建它。
- `D:\agent\codex`、`D:\agent\minimax`、`D:\agent\dsh` 各自是客户端的默认/历史目录，不等于产品源码。不要把历史目录里的旧副本当成当前开发树。
- `D:\agent\ai\projects\rag` 是检索工具，不是产品源码；其中的 `data`、`account.json`、`.env.lite`、索引和日志不应进 Git。`D:\agent\ai\archives` 的用户数据与验证产物也不属于源码仓库。

## 2. 三种客户端实际如何分组

| 客户端 | 配置文件/规则入口 | 实际项目记录 | 规范入口 |
|---|---|---|---|
| DSH | `%USERPROFILE%\.dsh\AGENTS.md`；桌面 profile 在 `%USERPROFILE%\.dsh\profiles\desktop` | `%USERPROFILE%\.dsh\storages\workspace.json`（unit 版本 3） | 工作区 **米库追番（dsh, codex, minimax）** → `D:\agent\ai\software\miku-bangumi`；另有 **dsh** → `D:\agent\dsh` |
| Codex | `%USERPROFILE%\.codex\AGENTS.md`、`%USERPROFILE%\.codex\config.toml` | `%USERPROFILE%\.codex\state_5.sqlite` 的 `projects`、`project_roots`、`threads` | 只保留一个指向规范源码的项目（例如 **米库追番**） |
| MiniMax | `%USERPROFILE%\.minimax\config.yaml`；`config.workingDirectory = D:\agent\minimax` | `%USERPROFILE%\.minimax\v2\sqlite\runtime-state.sqlite` 的 `local_runtime_projects`、`local_runtime_sessions` | 工作区 **米库追番 (dsh, codex, minimax)** → `D:\agent\ai\software\miku-bangumi`；另有默认项目 `D:\agent\minimax` |

观察结论：

1. **共享的是仓库、对象库和规则**：三端在界面中登记规范仓库；任务开始后各自使用分配到的任务 worktree，避免在同一个文件工作树里并发写入。
2. **只建一个规范项目**：Codex/MiniMax/DSH 都通过界面添加一次规范路径。若升级后出现同名同路径重复记录，以界面核对真实路径，不复制旧数据库，也不再制造重复项。
3. **任务 worktree 是会话工作目录**：DSH 可用原生 `enter_worktree -Name <设备>-<端>-<任务>` 进入 `.agents\worktrees\<名字>`；Codex/MiniMax 把该绝对路径设为会话或命令工作目录。MiniMax 的默认工作目录仍是 `D:\agent\minimax`，产品开发会话按任务路径运行，不把 junction 再登记为第二个项目。
4. **DSH 的 `dsh` 工作区**用于本机运维和交接整理，不是产品开发会话。

## 3. 三套配置里真正可迁移的部分

### 三端共同

- 仓库内 `AGENTS.md`：项目级共同规则，三端开工前读取。
- `.team/README.md`：本机主控/代次、任务回执、文件归属与 PR 交付。
- `.team/NEXT.md`、`.team/requirements.md`：当前优先事项和稳定编号的需求台账。
- `.team/team.ps1`、`.team/work.ps1`：主控状态、任务回执和任务 worktree 管理；需要 PowerShell 7。
- `.team/workbench/`：迁移说明、提示词、初始化/校验脚本。
- 仓库本地 `.git/config` 中的 `miku.machineId` 是每台电脑唯一的设备标识；`user.name`/`user.email` 每台自行配置。它们不随 Git 同步。

### DSH

- 项目工作区在桌面界面登记，标题可用 `米库追番（dsh, codex, minimax）`。
- `%USERPROFILE%\.dsh\AGENTS.md` 是本机桌面安装路径等全局说明，不是项目提示词；旧电脑里的 `app.asar`、临时解包镜像、本机修复目录不要复制。
- `.credentials.yaml`、`sessions`、`storages`、`profiles/*/node_modules`、缓存、工作区搬家备份都是本机状态。
- DSH 原生 worktree 的默认配置是分支/目录同名的 `.agents\worktrees\<名字>`；本仓库的 `work.ps1` 沿用它，便于 `enter_worktree`。若插件升级改变默认目录，以当时的官方配置为准并同步更新脚本与文档。

### Codex

- 可在界面正常添加规范路径并在首次提示时信任；`config.toml` 中只合并可选的 `[projects.'<规范路径>'] trust_level = "trusted"`。不要复制模型、代理、MCP、插件、登录等机器/账号配置。
- 任务时把 Codex 会话或命令工作目录设为任务 worktree 绝对路径；`auth.json`、`.env`、SQLite、会话、缓存、技能/插件缓存、登录信息不得复制。

### MiniMax

- 可迁移的是“默认目录 `D:\agent\minimax` + 规范产品工作区 + 兼容 junction”的结构，以及按任务 worktree 路径打开会话。
- `config.yaml` 含账号/供应商密钥与个人偏好；模型、记忆、权限依赖账号和版本，**不得原样发布或自动复制**。
- `agents\.builtin` 是客户端内置 Agent 定义，不是本项目文件，不修改、不复制到仓库；`auth`、`v2\sqlite`、`v2\sessions`、缓存、token 都是本机运行数据。

## 4. 本机检索与工具链

- 检索入口：`D:\agent\ai\projects\rag\search.ps1`。它维护本机 WeKnora Lite 与中文向量索引，按 `AGENTS.md` 用于定位需求和符号，最终以源码为准。它含数据库、模型缓存和登录材料，不在本仓库内，也不是开工前提；未安装时用 `git grep`、PowerShell `Select-String` 或编辑器搜索。
- 项目需要 PowerShell 7 和 .NET 10 SDK（目标框架 `net10.0` / `net10.0-windows`）；以 `.team\workbench\scripts\verify.ps1` 的实时结果为准。缺工具先报告，安装系统工具前征得用户同意。
- 项目是 Windows 桌面/WinForms 工程；测试与发布命令以最新 `AGENTS.md`、`.team/NEXT.md` 和源码为准。
