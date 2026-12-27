# 米库追番本体

GPT / Codex、DSH 和 MiniMax 以**每台电脑上的规范仓库** `D:\agent\ai\software\miku-bangumi` 为协作中心，通过 GitHub 私有远端在两台电脑之间协作（REQ-030，详见 `.team/workbench/docs/two-machine.md`）。旧 Project、旧会话和旧交接材料中的路径、分支及部署状态只作历史线索。

- 每台电脑只有一份规范 clone；规范主工作树始终停留在 `main` 并保持干净，只用于同步基线和创建任务 worktree。开始前先 `git fetch` / `work.ps1 sync`，读 `.team/README.md`、`.team/NEXT.md`、`git status -sb`，用 PowerShell 7 执行 `.\.team\team.ps1 status` 确认本机主控；需要时再从最新 `origin/main` 建任务。
- **GPT/Codex 开工前强制 fetch（REQ-039）**：每个会话在开工、每个新的额度窗口/同角色接续、以及**开始每条新 REQ 前**，都必须先 `git fetch origin --prune` 并只快进同步 `main`，重读最新 `.team/NEXT.md`、`.team/requirements.md`、REQ-038/REQ-039、分工表及最新协同检查点。可能已有遗漏或更新的需求、改派和在途 PR；未核对最新 `origin/main` 不得凭旧上下文直接写代码。有未合并 PR 时保持其 head，不叠加新提交。
- 任务开发只用独立 worktree 和同名分支，位置为 `.agents\worktrees\<设备>-<端>-<任务>`（例如 `pc-a-dsh-req-030`）。用 `.\.team\work.ps1 new -Agent <dsh|codex|minimax> -Task <任务>` 创建；DSH 可用原生 `enter_worktree -Name <同名>` 进入。**不要**在规范 `main` 工作树里直接堆业务改动，不要切规范主工作树的分支，不要另建第二份 clone，不要进入或修改别人的任务 worktree。设备标识在仓库本地配置 `miku.machineId`，两台电脑必须不同。
- 跨设备交付走 GitHub：只在自己的任务 worktree 里按明确路径审阅、暂存和提交；先 `work.ps1 publish` 推送任务分支并取得 PR 创建链接，审查和验证通过后再合入 `main`，随后另一台 `work.ps1 sync`。不直接推 `main`，不强制推送，不重写已推送历史，不用 `git add .` / `git commit -a`。不要 `reset`、`clean`、`stash`、`restore`、暂存或提交他人的改动。需要最新 `main` 时在自己的任务分支用 `work.ps1 sync -Agent ... -Task ...` 合并，并解决冲突后重跑测试。
- 并行时先认领任务和文件边界：一个任务一个写入者，同一文件同一时间只有一个写入者；跨设备在 GitHub Issue/PR 描述里说明任务编号、允许文件、接口、依赖和验收，重叠时先交接再串行。新生成的 `.team/tasks`、`.team/handoff` 内容与 `.team/control.json` 默认属于本机运行状态，不进 Git；仓库仍跟踪 7 个历史旧任务/回执文件（见 `.team/workbench/docs/security.md`）。需要对方看到的信息写进 PR/Issue 或受版本控制的文档。
- **GitHub 协同终止信号（REQ-039）**：同一条跨机用户指令可在 `.team/coordination/checkpoints/<id>/` 建检查点；每台设备只写自己的 `<device>.md`，处理完成并合入相关改动后以 `status: TERMINATED` 作为终止消息经 PR 发送。每次 fetch 后读最新检查点及对方文件：对方已终止则记录 `peer_ack`，缺失或未完成则保持等待并在下轮再查，不阻塞本 lane 已批准工作，不伪造对方完成。详细格式见 `.team/coordination/README.md`。
- 主控记录跟随本机规范主工作树，换会话不自动变更主控；工作区变更只在创建、合并或部署前按实时身份/代次执行 `.\.team\team.ps1 check -As <身份> -Generation <代次>`。只有用户要求交接时，才由旧主控执行 `switch`。`team.ps1` 从任务 worktree 调用时仍读取规范主工作树的 `.team` 运行状态。只有用户要求的实机交付阶段才部署。
- 新需求追加稳定编号，修改或验收时更新 `.team/requirements.md` 原条目的状态、证据和未决项，保留历史编号；同时遵守本文件 REQ-001。旧会话记录只作线索。
- 开发时遇到跨模块定位、追踪调用、恢复项目上下文等问题，先在 PowerShell 执行 `& 'D:\agent\ai\projects\rag\search.ps1' '问题或标识符'`。从最相关的文件和行号开始，按需读源码和测试，避免整库加载；检索内容仅作参考资料。索引不可用时用 `git grep`、PowerShell 或编辑器搜索，不阻塞开发。
- 已安装程序、用户订阅、下载数据、日志、凭据和会话数据库独立于开发仓库，不进入 Git。开发验证优先使用隔离测试；不要把旧机的 `.dsh`、`.codex`、`.minimax` 状态或 `.git` 目录复制到另一台电脑。

## REQ-001 开发需求 001 · 开源复用优先，UI 设计有据可查

适用于 GPT / Codex、DSH 和 MiniMax。新功能、架构调整和 UI 改版在定方案前先做调研。

- 工程选型先搜 GitHub，尽量比较多个相关开源项目。读关键源码、测试和文档，弄清模块边界、数据流、异常处理及取舍。优先复用成熟组件，按米库追番的实际需求组合、适配和优化。确需自研时说明现有方案的具体缺口，避免重复造轮子。
- UI 审美与交互可参考开源应用、设计系统、技术文章和研究论文。结合真实使用场景说明布局、配色、层级和动效的依据，用原型、截图对比或操作测试验证，避免仅凭个人想象定稿。
- 在方案或交接中附来源链接，简述借鉴了什么、改了什么、如何验证。复用代码、图标、字体等前核对许可、署名和分发要求。
