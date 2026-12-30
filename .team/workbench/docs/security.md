# 交接边界与敏感数据

> 仓库现状：所有者已于 2026-12-29 将仓库设为公开。下文的凭据与数据边界同样适用于公开仓库；旧条目中“保持私有”的描述仅代表当时状态。

## 原则

1. **GitHub 公开或私有都不等于可以放密钥**。仓库由 GitHub 托管，可能被协作者、令牌、备份、镜像或误操作访问；凭据应留在各应用的凭据库或系统钥匙串，永不进入 Git。
2. **只迁移结构和规则，不迁移身份**。账号登录、API Key、OAuth 令牌、设备证书、会话 Cookie、SSH 私钥、密码管理器内容都由新电脑重新登录/授权。
3. **不把运行数据当源码**。会话、消息、索引数据库、附件、下载、日志、缓存、安装包、用户订阅、发布产物与个人链接都不应提交。
4. **公开仓库不等于可以提交隐私数据**。用户订阅、RSS 令牌、下载记录、本机路径、会话和日志不入 Git；分享排障材料前先脱敏。
5. **跨电脑仍走单写者的分支与 PR**。仓库现已公开；协作仍按单写者、单线程执行，不并行改同一分支，也不复制 `.git`、登录状态或本地配置。
6. **AI 操作防误删**。PowerShell 变量名不区分大小写，`$home` 与只读 `$HOME` 相同；不得给 `$HOME` 赋值，无论是否完全访问，均不得递归清理用户目录、盘符根目录、工作区根目录或备份/会话目录。用户当前仍以完全访问开发为主，不要擅自改权限或审批配置；若本机另行部署 Shell 守卫与独立备份，它们只是额外防线（守卫仅覆盖接入的 DSH 会话），不能据此放宽规则。详见 [REQ-055](../../requirements.md) 与 [AGENTS](../../../AGENTS.md) 的 Windows 防误删规则。

## 明确排除的内容

| 客户端/位置 | 仅本机数据 | 处理 |
|---|---|---|
| `%USERPROFILE%\.dsh` | `.credentials.yaml`、`auth`、`sessions`、`storages`、`profiles\*\node_modules`、缓存、`workspace-mover` 备份/历史、`local-repairs`、临时工作目录 | 不复制；新机重新登录，界面重新登记工作区 |
| `D:\agent\dsh` | 交接整理现场、本地修复包、补丁、构建日志、包含令牌/恢复密钥的 `work` 文件、截图 | 不属于产品仓库；不要把整个目录或本交接工作区推上去 |
| `%USERPROFILE%\.codex` | `auth.json`、`.env`、`.codex-global-state*`、`*.sqlite*`、`sessions`、`archived_sessions`、`threads`、`plugins`、`skills`、日志、缓存、模型凭据引用 | 不复制；新机重新登录；仅参考必要的项目信任路径 |
| `%USERPROFILE%\.codex\config.toml` | 可能含代理、MCP 环境变量、本机命令路径、账号/模型偏好，整文件属本机配置 | 不随仓库发布；仅在需要时合并脱敏的项目路径项 |
| `%USERPROFILE%\.minimax` | `config.yaml`（供应商 API Key、账号偏好）、`auth`、`bin`、`v2\sqlite`、`v2\sessions`、`v2\workspaces`、`cache`、任务、记忆、日志 | 不复制；新机登录和重建模型/权限设置 |
| `%APPDATA%\MiniMax`、`%LOCALAPPDATA%\MiniMax` 等 | 浏览器 IndexedDB/Local Storage、token、窗口/会话状态、日志 | 不复制 |
| `D:\agent\ai\projects\rag` | `data`、`index.json`、`account.json`、`.env.lite`、模型缓存、日志 | 可选工具，不进本仓库；新机另行部署 |
| 产品工作树 | `.team/control.json`（本机代次/任务计数）、`.team/flash-review.yml`（本机未跟踪配置）、`.team/session-map.md`、`.agents\worktrees\`（本机任务 worktree 池）、`bin`/`obj`、用户数据与发布目录 | 不提交；`.agents/` 由 `.gitignore` 排除；脚本只在新机创建干净的初始模板 |
| 规范 clone 的 `.git\config` | `user.name`、`user.email`、`miku.machineId`、凭据 helper 引用等本机/本地配置 | 每台电脑单独设置；不复制凭据或其存储文件 |

## 关于 `.team/control.json`

旧机上的主控、代次、`runs` 调用记录和部署说明属于运行状态，且被 `.gitignore` 排除。仓库提供的是最小模板：

```json
{ "lead": "codex", "generation": 1, "last": "New PC bootstrap; no task assigned yet. Read AGENTS.md, .team/README.md and .team/NEXT.md first.", "runs": {} }
```

初始化脚本只在文件不存在时创建它。不要把旧机 `control.json` 覆盖到新机，也不要把真实任务/部署记录提交到 Git。

## 关于任务 worktree 与远端

- 任务分支和工作树目录 `<设备>-<端>-<任务>` 含设备标识，避免两台电脑在远端同名冲突；工作树池在 `.agents/worktrees`，与规范 clone 共享对象库，但仓库根 `.gitignore` 和池内 `.gitignore` 都排除其内容。
- 任务 worktree 内的未提交文件只存在本机；不通过网盘、聊天、压缩包或复制 `.git` 同步。要交给另一台，先形成任务分支提交并推送，再通过 GitHub PR 审查。
- 新生成的 `.team/tasks`、`.team/handoff` 内容以及 `control.json`、`flash-review.yml` 属于本机运行信息，默认不入 Git；跨设备任务说明写进 GitHub Issue/PR 或受版本控制的文件。
- 历史例外：仓库当前仍跟踪 7 个旧任务/回执文件（`.team/tasks/{docs-02,login-01,net-03}.md`、`.team/handoff/{docs-02,installer-04,login-01,net-03}.md`），`.gitignore` 保留了 4 条旧白名单。它们会随 clone 同步，含旧机路径等历史本机信息但不含有效凭据；不要再把新本机回执强行加入版本控制，后续可在单独变更中评估是否从索引移除。

## 发布前自检

在提交或推送前至少做：

```powershell
git status -sb
git diff --name-only
git diff --cached --name-only
git grep -n -I -E "gh[pousr]_[A-Za-z0-9]{20,}|github_pat_|sk-[A-Za-z0-9_-]{20,}|BEGIN .*PRIVATE KEY|api[_-]?key[[:space:]]*[:=]|password[[:space:]]*[:=]" -- .
```

上面的模式不是完整密钥扫描器，只是最低限度的人工检查；二进制、历史提交和被忽略文件要另行审计。若发现真实凭据已经进入 Git 历史，应立即撤销/轮换凭据，再考虑重写历史；仅删除当前文件或把仓库设为私有都不算补救。

## 本次交接的已做边界处理

- 三套配置只做了字段/结构读取，没有把真实 API Key、Cookie、授权码、令牌或 SQLite 内容写进仓库。
- 产品仓库现有全部提交历史在发布前按高置信度令牌/私钥/带密码 URL 模式做了扫描；未命中不代表绝对没有其他敏感信息。所有者已于 2026-12-29 决定将仓库公开；若后续发现真实凭据，仍应立即撤销/轮换并按事故处理。
- 新交接包只包含说明、提示词、脱敏模板和脚本；不含真实会话 ID 清单、登录材料或本机检索库。
