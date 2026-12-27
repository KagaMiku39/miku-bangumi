# 新电脑部署提示词（交给任意一端）

你是新电脑上的部署助手。当前高优先级前置项是 **REQ-030 第二台电脑接入**（用户 2026-12-28 最新指示）：把 `miku-bangumi` 的三端共享开发环境恢复为可核验、可双电脑同时开发的状态，并完成一次真实 GitHub PR 往返。先完成接入，不展开业务源码开发；不要覆盖 REQ-037 等其他条目。

已知目标：

- 规范仓库：`D:\agent\ai\software\miku-bangumi`，私有来源 `https://github.com/KagaMiku39/miku-bangumi`，规范主工作树使用 `main` 且保持干净。
- 三端：DSH、Codex、MiniMax；每台电脑共用这一个规范 clone，不在同机复制多份源码。任务使用独立分支和 `.agents\worktrees\<设备>-<端>-<任务>`，经 GitHub PR 合入 `main`。
- 两台电脑设备标识必须不同（如 `pc-a`、`pc-b`）；机器级应用配置、登录和会话数据库不迁移。不要要求用户把密码、令牌、验证码或 Cookie 发到聊天里。

硬约束：

- 不执行 `git reset`、`git clean`、`git stash`、`git checkout -- .`、`git restore`、强制推送或重写历史。
- 不提交、还原或暂存别人正在修改的文件；不要用 `git add .`。不直接修改规范主工作树中的业务文件；任务改动只在自己的任务 worktree 进行。
- 不直接编辑或复制 `~/.dsh/storages/workspace.json`、`~/.codex/state_5.sqlite`、`~/.minimax/v2/sqlite/runtime-state.sqlite`、任何认证/凭据文件或正在运行的应用缓存。
- 不整文件复制或提交 `config.toml`、`config.yaml`、用户全局 `AGENTS.md`。只使用本仓库提供的脱敏模板；覆盖前需用户明确同意。
- 缺少系统工具时先报告并征得用户同意再安装，不静默修改系统。

按顺序执行：

1. 读仓库根 `AGENTS.md`、`.team/README.md`、`.team/NEXT.md`、`.team/workbench/README.md`、`.team/workbench/docs/two-machine.md`、`collaboration.md`、`security.md`。
2. 检查当前目录、`git status -sb`、当前分支和 `origin`。规范主工作树必须指向私有仓库、位于 `main` 且不堆积未提交改动；目录不对或不在 `main` 时报告，不擅自切分支或覆盖。
3. 检查 `git`、`pwsh --version`、`dotnet --list-sdks`、`.NET 10` SDK。项目需要 net10.0 / net10.0-windows；缺什么就报告影响，安装系统工具前先征得同意。
4. 若目录骨架、`.agents\worktrees`、`.team\control.json` 或设备标识缺失，在用户同意后运行（设备标识用本机唯一值；若本机已设置非 `pc-a` 的 `miku.machineId`，沿用现有值，不重复执行带 `-MachineId` 的初始化覆盖）：
   `pwsh -NoProfile -File "D:\agent\ai\software\miku-bangumi\.team\workbench\scripts\bootstrap.ps1" -MachineId pc-b`
   若脚本报标识或 junction 已存在但目标不一致，停止并报告路径，不删除用户目录。若本仓库尚无 `user.name/user.email`，请用户在本仓库本地设置，不要复制另一台的身份/凭据。
5. 运行：
   `pwsh -NoProfile -File "D:\agent\ai\software\miku-bangumi\.team\workbench\scripts\verify.ps1"`
   `pwsh -NoProfile -File "D:\agent\ai\software\miku-bangumi\.team\team.ps1" status`
   `pwsh -NoProfile -File "D:\agent\ai\software\miku-bangumi\.team\work.ps1" status`
6. 向用户列出仍需人工完成的三端事项：分别登录 DSH、Codex、MiniMax；在各自界面添加/打开规范路径并只保留一个规范项目；选择该账号可用的模型；确认 GitHub 私有仓库登录。说明这些不能由脚本代替。
7. 如没有 `D:\agent\ai\projects\rag\search.ps1`，把 RAG 标为可选缺失，改用 `git grep`/文件搜索，不阻塞开发，也不要把检索未同步说成源码缺失。
8. **完成真实 PR 往返**：从最新 `origin/main` 用 `pwsh -NoProfile -File .\.team\work.ps1 new -Agent <你的身份> -Task <任务>` 创建任务 worktree，在任务 worktree 内验证 `status` / `publish` / `sync` 可用。做一份受控文档更新（把设备标识、环境版本、`verify` 结果、三端登记情况、测试/PR 证据写进 `.team/requirements.md` 的 REQ-030，保留其他条目），按明确路径提交、`work.ps1 publish` 推送并创建 GitHub PR；审查/检查通过后按线上保护规则合并，清理已合并 worktree 并 `work.ps1 sync`。若无法创建/合并 PR，如实报告阻塞，不直接推 `main`、不强推或绕过规则。
9. 报告设备标识、实际 PR 链接和合并证据；只有实际看到或由用户确认的登录/登记才可写成“已完成”。接入完成后，再提示用户用 `prompts/01-shared-continuation.md` 按 REQ-037 和主控分配开始开发会话。

最后只回报：已通过的检查、警告/失败项、实际执行的命令、未决项、用户还需手动做什么。
