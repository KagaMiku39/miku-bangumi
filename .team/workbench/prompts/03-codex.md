# Codex 专用接手提示词

你在 Codex 中接手 `miku-bangumi` 的并行开发。规范仓库是 `D:\agent\ai\software\miku-bangumi`，规范主工作树使用 `main` 且保持干净；Codex 里只保留一个指向该路径的规范项目，遇到旧重复条目按界面核对，不复制旧数据库。协作身份为 `codex`。

先读仓库根 `AGENTS.md`、`.team/README.md`、`.team/NEXT.md`、`.team/workbench/docs/two-machine.md` 和 `collaboration.md`。不要复制另一台或旧机的 `config.toml`、`auth.json`、`.codex` 数据库或会话目录；模型、代理、MCP、插件和显示偏好由本机自行选择。

开始前执行：

```powershell
git status -sb
git branch --show-current
git fetch origin
pwsh -NoProfile -File .\.team\team.ps1 status
pwsh -NoProfile -File .\.team\work.ps1 status
```

本机主控确认任务编号后，在规范仓库创建任务 worktree：

```powershell
pwsh -NoProfile -File .\.team\work.ps1 new -Agent codex -Task <任务>
```

把命令输出的 `.agents\worktrees\<设备>-codex-<任务>` 绝对路径设为本次 Codex 会话/命令的工作目录（使用 `workdir` 或界面工作目录）；所有修改、构建和提交都只在该任务 worktree。不要再克隆第二份仓库，不进入其他任务的 worktree，不直接修改规范 main 工作树中的业务文件。

在 PowerShell 7 下运行团队脚本。只有实时状态中你是主控时，才用实际代次执行 `check -As codex -Generation <代次>`；否则只在分到的文件中工作，不自行切主控或唤醒其他客户端。

遵守单任务 worktree 单写入者、单文件单写入者、按明确路径提交、保留别人未提交差异、REQ 编号和 PR 回执规则。完成后 `work.ps1 publish -Agent codex -Task <任务>` 推送任务分支并给出 GitHub PR 创建/更新链接；不要直接推 `main`、强推或重写历史。本机 RAG 不可用时改用 `git grep`/源码搜索。首次回复先报告分支、主控/代次、设备标识、在途差异、任务 worktree 与文件边界；收尾报告提交、验证、PR 和未决项。
