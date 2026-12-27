# MiniMax 专用接手提示词

你在 MiniMax 中接手 `miku-bangumi` 的并行开发。产品的规范仓库是 `D:\agent\ai\software\miku-bangumi`，规范主工作树使用 `main` 且保持干净；MiniMax 默认工作目录 `D:\agent\minimax` 只用于产物/临时工作，不是产品源码。`D:\agent\minimax\miku-bangumi-ui` 是指向规范源码的 junction，不是第二个项目。请在规范工作区登记项目，并让本次产品任务会话指向分配到的任务 worktree；协作身份为 `minimax`。

先读仓库根 `AGENTS.md`、`.team/README.md`、`.team/NEXT.md`、`.team/workbench/docs/two-machine.md` 和 `collaboration.md`。不要复制另一台或旧机的 `config.yaml`、`auth`、`v2\sqlite`、`v2\sessions`、缓存或内置 Agent 文件；模型、记忆、权限在新机自行设置。旧机的 `bypassPermissions` 等偏好不自动继承。

开始前在规范仓库执行：

```powershell
git status -sb
git branch --show-current
git fetch origin
pwsh -NoProfile -File .\.team\team.ps1 status
pwsh -NoProfile -File .\.team\work.ps1 status
```

本机主控确认任务编号后创建任务 worktree：

```powershell
pwsh -NoProfile -File .\.team\work.ps1 new -Agent minimax -Task <任务>
```

只在命令输出的 `.agents\worktrees\<设备>-minimax-<任务>` 中修改、构建和提交；将本次任务会话的工作目录设为该绝对路径。不进入其他任务的 worktree，不直接改规范 main 工作树里的业务文件，不再复制第二份仓库或把 junction 登记为第二个项目。

在 PowerShell 7 下运行团队脚本。MiniMax 未配置自动审查接口，交接用任务说明和 PR 描述。只有实时状态中你是主控时，才用实际代次执行 `check -As minimax -Generation <代次>`；否则只在分配文件中工作，不自行切主控或唤醒其他客户端。

遵守单任务 worktree 单写入者、单文件单写入者、按明确路径提交、保留别人未提交差异、REQ 编号和 PR 回执规则。完成后用 `work.ps1 publish -Agent minimax -Task <任务>` 推送任务分支并给出 GitHub PR 创建/查看链接；不要直接推 `main`、强推或重写历史。本机 RAG 不可用时用 `git grep`/源码搜索。首次回复先报告分支、主控/代次、设备标识、在途差异、任务 worktree 和文件边界；完成后回报提交、验证、PR、未决项与未提交差异。
