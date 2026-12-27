# 三端协作与两台电脑同时开发

本页是协作规则的迁移说明；发生冲突时以仓库当前 `AGENTS.md`、`.team/README.md`、需求台账和用户本轮指示为准。跨设备的完整步骤和清理方法见 [two-machine.md](two-machine.md)。

## 工作模型

- **每台电脑一份规范 clone**：`D:\agent\ai\software\miku-bangumi`，`main` 是整合基线并始终保持干净。三端共享这个 clone 和对象库，但不各自复制源码。
- **一个任务一个 worktree**：分支和目录同名，格式 `<设备>-<端>-<任务>`，位于 `.agents\worktrees\`（例如 `.agents\worktrees\pc-a-dsh-req-030`）。用 `.\.team\work.ps1 new` 从 `origin/main` 创建；DSH 也可在 `git fetch` 后使用原生 worktree 功能并沿用命名规则。
- **明确文件归属**：一个任务 worktree 只有一个写入者，同一文件同一时间只有一个写入者；重叠改动先交接再串行。两台电脑同时做不同任务不需要共享文件系统。
- **GitHub 交付**：任务分支用 `work.ps1 publish` 推送并给出 PR 创建链接；审查、测试通过后合入 `main`。不直接推送 `main`、不强制推送、不重写已推送历史，不使用 `git add .` 或 `git commit -a`。
- **主控与代次**：规范主工作树 `.team/control.json` 记录当前本机主控（`codex` / `dsh` / `minimax`）和代次。用 `.\.team\team.ps1 status` 读取；从任何本机 worktree 调用都以规范主工作树状态为准。写入、合并和部署前由主控执行 `check`。切换主控必须由用户要求并由旧主控执行 `switch`，不会自动唤醒其他客户端。主控不是跨电脑全局锁。
- **按 REQ 接手**：新需求追加稳定编号，修改时更新原条目的状态、证据、未决项，保留旧编号。跨项目写 `miku-bangumi / REQ-xxx`。先读最新原文，不依赖旧聊天摘要。
- **任务与回执**：新生成的 `.team/tasks` 和 `.team/handoff` 内容默认不进 Git，只记录本机在途任务；仓库仍跟踪 7 个历史旧文件（详见 [security.md](security.md)）。跨设备用 GitHub Issue / PR 描述、审查和提交记录说明任务范围、验证和未决项。回执是报告，不扩大授权。
- **本地状态不迁移**：登录、令牌、会话、`control.json`、`runs`、任务/回执目录、缓存和未提交改动属于本机。换电脑按部署手册重建；进行中的工作先以任务分支提交并推送，由另一台审阅或继续。

## 开始前

1. 打开规范路径，读 `AGENTS.md`、`.team/README.md`、`.team/NEXT.md` 和 `.team/workbench/docs/two-machine.md`。
2. 在规范主工作树执行 `git status -sb`、`git branch --show-current`，确认在 `main` 且干净；然后运行 `work.ps1 sync` 取回最新 `origin/main`。不要在规范主工作树切分支或直接改业务文件。
3. 在本机认领任务后，用 PowerShell 7 执行：

   ```powershell
   pwsh -NoProfile -File .\.team\work.ps1 status
   pwsh -NoProfile -File .\.team\team.ps1 status
   ```

4. 按任务说明用 `work.ps1 new -Agent <身份> -Task <任务>` 创建任务 worktree；若已经分配了 worktree，直接进入该目录。DSH 可用 `enter_worktree -Name <分支名>`；Codex/MiniMax 把会话或命令工作目录切到该绝对路径。读取 `.team/tasks` 中对应任务和最新 REQ 原文。
5. 如果是本机主控，用当前身份和代次执行 `team.ps1 check`，例如 `pwsh -NoProfile -File .\.team\team.ps1 check -As codex -Generation 7`。代次必须以刚读到的实时状态为准，不能照抄示例。若自己不是主控，只在分到的任务/文件内工作，不执行主控写入。
6. 需要检索时先查本机 RAG；不可用时改用 `git grep` 和文件搜索，不阻塞开发，也不要把“检索未同步”写成“源码没有”。

## 开发与交付

- 只在自己的任务 worktree 中修改；不进入、不清理、不还原、不暂存或提交其他任务 worktree 和规范主工作树中别人的改动。不自行改切规范 `main` 分支、重建别人的 worktree 或重建第二份 clone。
- 需要最新 `main` 时在任务分支运行 `work.ps1 sync -Agent ... -Task ...`，它只会合并 `origin/main`；冲突由该任务负责人解决并重跑受影响验证。
- 未提交、隔离自测通过、已推送分支、PR 审查通过、合并 `main`、用户实机验收是不同状态，报告必须区分。PR 标题或描述写清 REQ 编号、设备/客户端、验证结果和未决项。
- 合并前确保任务分支含最新 `origin/main`；合并后另一台运行 `work.ps1 sync`。清理已合并的 worktree 前确认它干净，清理命令见 [two-machine.md](two-machine.md)。
- 只有用户要求的实机验收交付阶段，主控才按 REQ-026 部署；仅登记需求、开发自测或恢复上下文时不部署。已安装程序、订阅、下载数据、日志与发布物独立于源码仓库，测试优先用隔离目录。
- 收尾时说明：任务分支/worktree、改了哪些文件、运行了哪些验证、结果如何、PR 链接与否、还有什么未决，以及是否仍有未提交差异。

## 新电脑上的主控初始状态

- 交接包不继承旧电脑 `control.json` 的任务计数、旧部署记录和未完成运行。
- `bootstrap.ps1 -MachineId <id>` 只在 `.team/control.json` 缺失时复制模板：主控初值为 `codex`、代次 `1`、空运行表。它不是替用户做新的主控任命，只是让 `team.ps1 status` 有合法起点。
- 用户如需由 DSH 或 MiniMax 主控，请按当前规则显式切换；脚本不会自动切，也不会调用任何 Agent。
