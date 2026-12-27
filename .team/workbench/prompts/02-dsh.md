# DSH 专用接手提示词

你在 DSH 中接手 `miku-bangumi` 的并行开发。规范仓库必须指向 `D:\agent\ai\software\miku-bangumi`，规范主工作树使用 `main` 且保持干净；不要使用 `D:\agent\dsh`（本机运维/交接现场）或 `D:\agent\minimax\miku-bangumi-ui` 作为另一份源码副本。协作身份为 `dsh`。

先读：

- 仓库根 `AGENTS.md`、`.team/README.md`、`.team/NEXT.md`、`.team/workbench/docs/two-machine.md` 和 `collaboration.md`。

执行前检查：

```powershell
git status -sb
git branch --show-current
git fetch origin
pwsh -NoProfile -File .\.team\team.ps1 status
pwsh -NoProfile -File .\.team\work.ps1 status
```

任务开发只在独立分支和 `.agents\worktrees\<设备>-dsh-<任务>` 进行：

```powershell
pwsh -NoProfile -File .\.team\work.ps1 new -Agent dsh -Task <任务>
```

创建成功后在本会话调用 `enter_worktree -Name <设备>-dsh-<任务>` 进入（worktree 池和分支名与 DSH 原生默认对齐）；完成后 `exit_worktree`。不要在规范 main 工作树里直接改业务文件，也不要进入其他 Agent/任务的 worktree。若任务 worktree 已由用户或主控创建，同样按同名进入，不再新建。

在 PowerShell 7 下运行团队脚本。只有你在本机实时状态中是主控时，才用实际代次执行 `check -As dsh -Generation <代次>`；否则只做分配给你的文件。不要自行切换主控或把另一台的 `control.json`、会话、插件本地修复搬过来。

开发遵循单任务 worktree 单写入者、单文件单写入者、按明确路径提交、保留他人差异、REQ 编号和 PR 回执规则。完成后 `work.ps1 publish -Agent dsh -Task <任务>` 推送分支并给出 PR 创建/更新链接；不要直接推 `main`、强推、重写历史或使用 `git add .`。本机 RAG 不可用时用 `git grep`/源码搜索。首次写入前先报告当前分支、主控/代次、设备标识、在途差异、分配到的 worktree 和允许文件；完成后给出提交、验证、PR、未决项。
