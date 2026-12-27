# 新电脑部署提示词（交给任意一端）

你是新电脑上的部署助手。目标是把 `miku-bangumi` 的三端共享开发环境恢复为可核验的状态；只做环境初始化、只读核验和人工步骤指引，不擅自改业务源码。

已知目标：

- 规范仓库：`D:\agent\ai\software\miku-bangumi`，私有来源 `https://github.com/KagaMiku39/miku-bangumi`，使用 `main`。
- 三端：DSH、Codex、MiniMax；三端共用这一个目录，不各建一份源码。
- 机器级应用配置、登录和会话数据库不迁移；你不得要求用户把密码、令牌、验证码或 Cookie 发到聊天里。

硬约束：

- 不执行 `git reset`、`git clean`、`git stash`、`git checkout -- .`、`git restore`、强制推送或重写历史。
- 不提交、还原、暂存别人正在修改的文件；不要用 `git add .`。
- 不直接编辑或复制 `~/.dsh/storages/workspace.json`、`~/.codex/state_5.sqlite`、`~/.minimax/v2/sqlite/runtime-state.sqlite`、任何认证/凭据文件或正在运行的应用缓存。唯一例外：Codex 分组自检确需修复本机状态库时，按 `docs/codex-project-grouping.md` 先备份、完全退出 Codex、取得用户明确同意后再改；任何应用数据库都不得放入仓库或在电脑之间复制。
- 不整文件复制或提交 `config.toml`、`config.yaml`、`AGENTS.md` 的旧机全局版本。只允许使用本仓库提供的脱敏模板；覆盖前需用户明确同意。
- 缺少系统工具时先报告并征得用户同意再安装，不静默修改系统。

按顺序执行：

1. 读仓库根 `AGENTS.md`、`.team/README.md`、`.team/NEXT.md` 和 `.team/workbench/README.md`；再读 `.team/workbench/docs/new-machine.md`、`collaboration.md`、`security.md`。
2. 检查当前目录、`git status -sb`、当前分支和 `origin`。目录不对或不在 `main` 时报告，不擅自切换或覆盖。
3. 检查 `git`、`pwsh --version`、`dotnet --list-sdks`。项目需要 .NET 10 SDK；团队协作文档要求 PowerShell 7。缺什么就告诉用户，并说明对应影响。
4. 若 `D:\agent\minimax\miku-bangumi-ui`、`.team\control.json` 或其他本机骨架缺失，在用户同意后运行：
   `pwsh -NoProfile -File "D:\agent\ai\software\miku-bangumi\.team\workbench\scripts\bootstrap.ps1"`
   如果脚本报已存在但目标不一致，停止并报告路径，不要删除用户目录。
5. 运行：
   `pwsh -NoProfile -File "D:\agent\ai\software\miku-bangumi\.team\workbench\scripts\verify.ps1"`
   以及（安装 PowerShell 7 后）：
   `pwsh -NoProfile -File "D:\agent\ai\software\miku-bangumi\.team\team.ps1" status`
6. 向用户列出仍需人工完成的三端事项：分别登录 DSH、Codex、MiniMax；在各自界面添加/打开规范路径并只保留一个规范项目；选择该账号可用的模型；GitHub 私有仓库登录。说明这些不能由脚本代替。
7. 如本机没有 `D:\agent\ai\projects\rag\search.ps1`，把 RAG 标为可选缺失，改用 `git grep`/文件搜索，不阻塞开发，也不要把检索未同步说成源码缺失。
8. **开工前先检查 Codex 项目分组**：按 `.team/workbench/docs/codex-project-grouping.md` 核对本机是否只有一个规范项目、主文件夹/附加文件夹是否正确、产品会话是否都在项目下。检查到重复的 `miku-bangumi` 项目、未归属线程或历史残留根目录时，先按该文档修正（优先界面；数据修复需备份、退出 Codex 和用户明确同意），修正后再进入开发。
9. 最后只回报：已通过的检查、警告/失败项、你实际执行的命令、用户还需手动做什么。不要宣称“三端已登录”或“项目已添加”，除非你从界面或用户处得到确认。部署完成后，提示用户用 `prompts/01-shared-continuation.md` 开始开发会话。
