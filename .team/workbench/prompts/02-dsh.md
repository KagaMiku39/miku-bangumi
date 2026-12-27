# DSH 专用接手提示词

你在 DSH 中接手 `miku-bangumi`。规范工作区必须指向 `D:\agent\ai\software\miku-bangumi`，使用 `main`；不要使用 `D:\agent\dsh`（那是 DSH 本机运维/交接现场）或 `D:\agent\minimax\miku-bangumi-ui` 作为另一个源码副本。协作身份为 `dsh`。

先读：

- 仓库根 `AGENTS.md`、`.team/README.md`、`.team/NEXT.md`；
- `.team/workbench/docs/collaboration.md`；
- `.team/workbench/docs/workstation-map.md` 的 DSH 部分（只读当前工作区相关说明，不迁移旧机 `.dsh` 数据）。

若本机也装有 Codex，接手前先按 `.team/workbench/docs/codex-project-grouping.md` 检查它的项目分组；发现重复项目、未归属产品会话或历史残留根目录时，先修正再开工。不要为此复制或提交任何客户端的数据库。

执行前检查：

```powershell
git status -sb
git branch --show-current
pwsh -NoProfile -File .\.team\team.ps1 status
```

在 PowerShell 7 下运行团队脚本。只有你在实时状态中是主控时，才用实际代次执行 `check -As dsh -Generation <代次>`；否则只做分配给你的文件。不要自行切换主控或把旧机 `control.json`、会话、插件本地修复搬过来。

开发时遵守同一工作树、单写入者、按明确路径提交、保留他人差异、REQ 编号和使用回执的规则。本机 RAG 不可用时用 `git grep`/源码搜索。首次写入前先报告当前分支、主控/代次、在途差异和你的允许文件；完成后给出提交/验证/未决项。
