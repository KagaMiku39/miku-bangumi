# 单工作项接力手册

先读 [routing.json](routing.json) 和[单机试点入口](pilot.md)。ready 仅允许人工核对队首。非 owner 不得接续、跳项或代改。旧项全清后依次执行两个试点，再回默认 owner。

Codex 负责的风险改动可同时由 DSH [只读审查冻结材料](review.md)。审查者无工具、无工作树、无队列权限。仅此例外，其余开发和交接仍串行。

## 预检

1. 在 PowerShell 7 进入规范仓库。运行 `git fetch origin --prune`、`git status -sb`，仅在干净 main 上执行 `git merge --ff-only origin/main`。每步失败即停。使用同步后的 AGENTS 和 [NEXT](../NEXT.md)。运行 `pwsh -NoProfile -File .team/team.ps1 status`，按实时代次执行 check。每次接续重新同步。
2. 核对 Codex 界面登录与用量、旧线程状态、自动化列表及 Windows 任务。单机单号，禁止同号跨机。切设备、切账号或上次写入者不明时，首次写入前必须由用户明确确认旧设备会话和自动化已停、无未交接改动、两机账号不同。无法确认即停。切号先退出登录，完全退出 Codex 再启动登录，开新会话。不要读 auth 缓存推断身份。last_device 只记上次写入。核对 `~/.codex/config.toml` 的 `[desktop] ambient-suggestions-enabled = false`（关闭后台建议请求），并确认没有新增未审阅的上下文/缓存 plugins、hooks 或 MCP；发现 true 先关闭并重启 Codex。
3. 查 GitHub 全部开放 PR 及 [队列](queue.json) 中每个旧 PR 的实际状态、来源仓库、分支和 SHA。核对远端新增未开 PR 的任务分支和本机 `git worktree list`。不碰闲置历史分支。有冲突或两个设备同时触发，双方停写，用户指定唯一写入者后再核对。没有分布式锁。
4. 运行 `pwsh -NoProfile -File .team/relay/check.ps1 -Agent <本人>`。可用 -AccountMask 和 -PeerMask 传两个不同的界面掩码，禁止传完整邮箱。脚本比对输入、规范 main、远端引用、本机匹配的 automation.toml、任务和进程，并检查本机 ambient suggestions 未被重新开启。它看不到另一台、未保存内容和 GitHub 审批，也不能验证第三方 hooks 的实际行为。缺少自动化目录也须手查。快照模式另传 -SnapshotPath 指向临时脱敏 JSON，按下面步骤核对当前 PR。脚本报错先排查，禁止跳过核对。

## 上下文与缓存

- **默认不装第三方上下文/缓存插件或 hooks。** 先保持 Codex 原生稳定路径；候选评估见 [context-cache.md](context-cache.md)。不因“省 token”中途增删 plugins/skills/MCP 或切换模型/档位。
- **固定模型与档位**：同一工作项从开始到结束都用 medium 与同一模型；不切 high/fast。每项新会话，不续旧三路/夜间大线程或空闲很久的大线程。
- **保持前缀**：不要事后裁剪/改写已发送的工具输出或对话历史；长输出应在首次发送前落盘/限长，只读必要段。确需缩减用交接/compaction，而不是手工改历史。
- **上下文预算**：只读当前工作项相关需求/源码/测试；50% 准备、60% 完整交接。`model_context_window`、`model_auto_compact_token_limit`、`tool_output_token_limit` 默认不改，除非有按项对照数据。
- **关闭 ambient suggestions**：`[desktop] ambient-suggestions-enabled = false`；Composer predictions 不额外计费，如不用可直接在 Settings → General → Composer 关闭 Show predictions。禁止把建议提示/后台请求当作缓存命中来源。

## 推理强度与串行交接

- **常规只用 medium**。开局核对界面或可用的会话信息，沿用同一模型与强度。普通触发若发现选错档，先停下提示在正确档位新开会话。无法核实时说明限制，不声称已切换。仓库规则不会修改客户端配置。分支名中的 hi、mid 仅为历史名称。
- **high 默认不用**。只有 medium 已复现具体并发、状态机或数据安全难题，核对源码、测试和失败差量后仍无法安全决策，才建议用户授权一次 high 接续。常规复查、长上下文、额度不足或等待外部信息均不构成升级理由。
- **先停后接**。在原 PR 按下文记录 handoff 或 blocked，补充单一问题、最小复现、已试方案和通过条件。确认提交已保存、无后台写入，结束 medium。没有安全交接点就保持阻塞。只有用户明确同意并另开固定 high 的新会话才接手，重走启动预检，核对原 PR 和 SHA。用户只需传达“用 high 接续 #编号 的阻塞项”。不复制整段历史，不新建任务或 PR。
- **只处理原阻塞**。high 记录结论、验证结果与剩余步骤，更新原快照后停止。如果还需实现或收尾，由用户下次在新 medium 会话触发，优先续原项。不得自动往返或唤醒旧会话。一般的 50% / 60% 交接保持原档和原范围，high 未解也须用户再次授权。

## 选项与恢复

[队列](queue.json) 的 ready 表示可以人工触发。先找唯一标有 MIKU-RELAY-V3 且 status 为 active、blocked 或 handoff 的开放 PR。其次按 legacy 顺序逐个检查，再取 next 首项。未列入的需求不自动补入。按 [Bug 优先级](../../AGENTS.md) 排期，P0–P2 故障优先于工程优化、新功能和纯视觉微调。当前试点后的顺序以 queue.json 为准。

在途必须与全局队首及 owner 一致，否则停止核对。在途只用原分支和原 PR。PR 描述保留原文，附 MIKU-RELAY-V3 和以下 JSON 结构（示意值必须替换）。分支提交保存实现、测试和必要的复现信息。每次推送后从 GitHub 回读并更新描述，避免提交哈希自引用。

```json
{"branch":"实际分支","pr":13,"current_head":"推送后40位SHA","base":"复核时origin/main的40位SHA","status":"handoff","last_device":"pc-a","next_item":"仍为本项，写明下一步","evidence":"文件范围、命令、结果、风险或阻塞原因"}
```

- 接管先比对 PR 号、同仓库 head、base 分支 main 和两端 SHA。变动即停，查明新提交归属、重新审阅差量并重测，再更新快照。快照模式只校验当前项；其余旧项仍需人工核对。blocked 先解决原阻塞。无安全提交时只报告本地路径和原因，请旧写入者完成交接，不能声称已跨机保存。网络中断保留本地现场，不重复建 PR。
- 新任务按 AGENTS 创建独立分支。第一轮有可验证提交就 publish 并开 Draft PR。只提交本项。第二轮核对文件清单、失败路径、测试、敏感数据和 `git diff --check`。确认主控、远端 head 与基线未变，满足仓库审批和 CI 后转 ready，按已审 head SHA 合并。发布、合并前再查唯一写入者。合并后规范根执行 `pwsh -NoProfile -File .team/work.ps1 sync` 并验证 main。只清理自己已合并且干净的任务工作树，不删除历史现场。
- 新 REQ 完成时同一 PR 更新台账和队列，移除已完成项，写 last_device。未完成保留 Draft 和快照，禁止推进队列。旧 PR 优先只读复验，通过则原 head 合并。已合并记录以 GitHub 为准，即使 queue 尚未更新也不重做。冻结旧 PR 合并后允许唯一例外，单独小型文档 PR 补证据、移除已合并队首和更新 last_device，再停止。若中断，先核实 merged 和合并提交进入 main，补完该项收尾后停止。远端已删分支导致普通预检报错时，仅对已证实合并的记录执行上述修复，不能借此开新项。

## 旧 PR 工作树

四个旧 PR 只在各自被选中后处理。冻结 head 用独立临时工作树复验，始终按规范 main 规则，禁止执行旧分支的夜间脚本。以下命令在规范根逐步执行，任一步失败即停。以 #13 为例，先从 GitHub 核对队列 SHA 和同仓库来源。

```powershell
$b = 'pc-a-codex-mid'
$sha = git rev-parse "origin/$b"
$dir = '.agents/worktrees/pc-a-codex-review-13'
git worktree add --detach $dir $sha
git -C $dir status -sb
```

确需修订时先明确解除本项冻结，确认旧作者停写并交接，保留原 PR。原分支未被占用且本地不存在时，改用下列命令创建同名跟踪工作树。已占用时禁止强占或进入他人工作树，可在上方独立复验树中 `git -C $dir switch -c pc-a-codex-review-13` 建同名本地修订分支。只向原 PR 快进推送。pc-b 接管时替换复验目录的本机前缀，保留目标分支名。

```powershell
$dir = ".agents/worktrees/$b"
git worktree add --track -b $b $dir "origin/$b"
```

在选定位置显式提交后，从规范根发布。跨设备不能用 work.ps1 publish 重建对方前缀。需要合入新 main 时先在修订工作树合并 origin/main 并重测。

```powershell
git fetch origin --prune
if ($LASTEXITCODE -or (git rev-parse "origin/$b") -ne $sha) { throw '重新核对远端' }
git -C $dir merge-base --is-ancestor $sha HEAD
if ($LASTEXITCODE) { throw '禁止改写原分支' }
git -C $dir push origin "HEAD:refs/heads/$b"
```

## pc-b 首次接管

先在原机安全提交或报告阻塞、退出旧会话。pc-b 本机暂停米库心跳，核对任务名后运行下列命令。仅停止已确认属于本项目的任务。检查进程和任务实际消失，别只看脚本输出。

```powershell
pwsh -NoProfile -File .team/workbench/scripts/stop-night-gpt.ps1 -TaskName 'MikuBangumi Night GPT (pc-b)' -Unregister
Get-ScheduledTask | Where-Object TaskName -Match 'Miku.*Night' | Select-Object TaskName,State
git config --local miku.machineId
```

设备应为 pc-b。用户确认旧机已停且界面账号不同后，按预检同步、检查本机主控与脚本。记录设备、时间、任务状态、旧线程是否空闲、账号不同的确认结果和 main SHA，不贴账号、命令行参数或会话。全部符合再在新会话发送「先获取新需求」。
