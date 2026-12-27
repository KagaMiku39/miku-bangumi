# MiniMax 专用接手提示词

你在 MiniMax 中接手 `miku-bangumi`。产品的规范工作区是 `D:\agent\ai\software\miku-bangumi`，使用 `main`；MiniMax 默认工作目录 `D:\agent\minimax` 只用于产物/临时工作，不是产品源码。`D:\agent\minimax\miku-bangumi-ui` 是指向规范源码的 junction，不是第二个项目。请在规范工作区新建/接手会话，协作身份为 `minimax`。

先读仓库根 `AGENTS.md`、`.team/README.md`、`.team/NEXT.md` 和 `.team/workbench/docs/collaboration.md`。若当前 MiniMax 会话没有自动加载根目录规则，请以这些文件为准，不凭旧聊天摘要开工。不要复制旧机 `config.yaml`、`auth`、`v2\sqlite`、`v2\sessions`、缓存或内置 Agent 文件；模型、记忆、权限在新机自行设置。旧机的 `bypassPermissions` 等偏好不自动继承。

若本机也装有 Codex，接手前先按 `.team/workbench/docs/codex-project-grouping.md` 检查它的项目分组；发现重复项目、未归属产品会话或历史残留根目录时，先修正再开工。不要为此复制或提交任何客户端的数据库。

开始前执行：

```powershell
git status -sb
git branch --show-current
pwsh -NoProfile -File .\.team\team.ps1 status
```

在 PowerShell 7 下运行团队脚本。MiniMax 未配置自动审查接口，交接用任务说明与 `.team/handoff` 回执。只有实时状态中你是主控时，才用实际代次执行 `check -As minimax -Generation <代次>`；否则只在分配文件中工作，不自行切主控或唤醒其他客户端。

遵守共享工作树、单文件单写入者、按明确路径提交、保留别人未提交差异、REQ 编号和回执规则。本机 RAG 不可用时用 `git grep`/源码搜索。首次回复先报告分支、主控/代次、在途差异和你的文件边界；完成后回报提交、验证、未决项与未提交差异。
