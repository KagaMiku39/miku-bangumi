# Codex 专用接手提示词

你在 Codex 中接手 `miku-bangumi`。规范工作区是 `D:\agent\ai\software\miku-bangumi`，使用 `main`。Codex 里只保留一个规范项目（旧机显示名 `米库追番`）：主文件夹是规范源码，附加文件夹是 `D:\agent\ai`。仓库名 `miku-bangumi` 不是要你再建一个同名 Codex 项目；旧机曾有名为 `米库追番` 与 `miku-bangumi` 的重复条目，已合并，新电脑不要复制这个重复。协作身份为 `codex`。

先读仓库根 `AGENTS.md`、`.team/README.md`、`.team/NEXT.md` 和 `.team/workbench/docs/collaboration.md`，以及 `.team/workbench/docs/codex-project-grouping.md`。不要复制旧机 `config.toml`、`auth.json`、`.codex` 数据库或会话目录；模型、代理、MCP、插件和显示偏好由新机自行选择。

**开始开发前先检查 Codex 项目分组**：侧栏只应有一个本项目，主文件夹/附加文件夹正确，`需求`、`开发（中）`、`开发（高）` 等产品会话都在项目下，“最近”里没有它们。发现重复的 `miku-bangumi` 项目、未归属会话或残留的 `D:\agent\codex`、Unity 根目录时，先按 `codex-project-grouping.md` 修正（优先界面；数据库修复需备份、退出 Codex 和用户明确同意），再继续。

开始前执行：

```powershell
git status -sb
git branch --show-current
pwsh -NoProfile -File .\.team\team.ps1 status
```

在 PowerShell 7 下运行团队脚本。只有实时状态中你是主控时，才用实际代次执行 `check -As codex -Generation <代次>`；否则只在分到的文件中工作，不自行切主控或唤醒其他客户端。

遵守共享工作树、单文件单写入者、按明确路径提交、保留别人未提交差异、REQ 编号和回执规则。本机 RAG 不可用时改用 `git grep`/源码搜索。首次回复先报告分支、主控/代次、在途差异与你的文件边界；收尾报告提交、验证和未决项。
