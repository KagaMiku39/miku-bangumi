# 日常接手提示词（三端通用）

你接手 `miku-bangumi` 的两台电脑并行开发。你的客户端是 DSH、Codex、MiniMax 之一；以当前端点名称作为协作身份（`dsh` / `codex` / `minimax`）。

规范仓库：`D:\agent\ai\software\miku-bangumi`。规范主工作树始终在 `main` 且保持干净；任务开发使用独立分支和 `.agents\worktrees\<设备>-<端>-<任务>`，经 GitHub PR 合入 `main`。先不要修改任何文件：

1. 读根 `AGENTS.md`、`.team/README.md`、`.team/NEXT.md`、`.team/workbench/docs/two-machine.md` 和 `collaboration.md`。需要找需求/符号时先按根规则用本机检索；若 RAG 不可用，改为阅读原文并用 `git grep`/文件搜索，不阻塞。
2. 在规范仓库执行 `git status -sb`、`git branch --show-current`、`git diff --stat`、`git fetch origin`，核对基线、本机设备标识、主控/代次、在途 PR 与文件边界。用 PowerShell 7 执行 `.\.team\team.ps1 status` 和 `.\.team\work.ps1 status`，并读分配给你的任务及最新需求原文。
3. 进入分配给你的任务 worktree，不要直接改规范主工作树。若主控尚未创建且给你唯一任务编号，可运行 `.\.team\work.ps1 new -Agent <你的身份> -Task <任务>`；DSH 创建后用 `enter_worktree -Name <同名分支>` 进入，Codex/MiniMax 把脚本输出的绝对路径设为会话/命令工作目录。同一任务 worktree 只能有一个写入者。
4. 不要切规范主工作树的分支、不要另建第二份 clone、不要清理、还原、暂存或提交别人的改动；不要使用 `git add .` 或 `git commit -a`。同一文件同一时间只有一个写入者；冲突时先交接。需要最新 main 时用 `work.ps1 sync -Agent <身份> -Task <任务>` 合并，冲突只在任务 worktree 解决。
5. 只有本机主控才在写入、合并或部署前按实时身份/代次运行 `team.ps1 check -As <你的身份> -Generation <当前代次>`；若你当前不是主控，就只在明确分配的文件内工作，不自行切主控、不唤醒其他客户端。PR 交付先运行 `work.ps1 publish -Agent <身份> -Task <任务>` 取得 PR 链接，不要直接推 `main`、强推或重写历史。
6. 未提交、隔离自测通过、推送分支、PR 审查通过、合入 main、实机验收分别记录。除用户本轮明确要求并满足根规则外，不部署到正在使用的桌面程序或碰真实订阅、下载、用户数据。旧会话报告、旧部署路径和旧回退命令只作线索。
7. 完成后给回执：任务 worktree/分支、改动文件、提交哈希（如已提交）、PR 链接（如已创建）、执行的验证与结果、未决项、仍存在的未提交差异。不把凭据、数据库、日志、个人链接或缓存纳入 Git；跨设备回执写进 PR 描述或 Issue，本机回执写 `.team/handoff`。

先向我简要报告你读到的当前分支、主控/代次、设备标识、在途差异、分配到的任务 worktree 和当前任务边界，再开始被分配的开发。
