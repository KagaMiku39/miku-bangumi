# 多端单写接力手册

先读 [routing.json](routing.json) 和[主开发与辅助分工](pilot.md)。ready 仅允许人工核对队首。任一 Agent 均可按分工接队首；在途项由分支中的 owner 继续，其他 Agent 不得接续、跳项或代改；辅助端不代替 owner 写入。

只把边界清晰、互不依赖的检索、分析、审查或测试并行化。固定输入 SHA，测试分开临时目录、端口、缓存和数据，不写共享工作树或用户环境。接口未定或依赖前一步结果就串行。owner 调用的 [DSH 审查](review.md) 仅限冻结文本，不能运行测试；MiniMax 的 UI 与视觉审查规则见[分工](pilot.md)。

Worktree 隔离文件，无法同步意图或消除语义冲突。外部贡献者用独立分支或 Fork + PR，由主开发者决定集成顺序，核对契约和重叠补丁，在最新基线上联测。外部 PR 不自动接管为队首。

## 预检

1. 在 PowerShell 7 进入规范仓库。运行 `git fetch origin --prune`、`git status -sb`，仅在干净 main 上执行 `git merge --ff-only origin/main`。每步失败即停。使用同步后的 AGENTS 和 [NEXT](../NEXT.md)。运行 `pwsh -NoProfile -File .team/team.ps1 status` 只读查看安装控制记录；部署、切换主控或修改安装控制时才按实时代次执行 `team.ps1 check`。每次接续重新同步。
2. 核对当前主写者与辅助端的界面登录与用量、旧线程状态、自动化列表及 Windows 任务。单机单号，禁止同号跨机。切设备、切账号或上次写入者不明时，首次写入前必须由用户明确确认旧设备会话和自动化已停、无未交接改动、两机账号不同。无法确认即停。切号先退出登录，完全退出对应客户端再启动登录，开新会话。不要读 auth 缓存推断身份。last_device 只记上次写入。使用 Codex 时核对 `~/.codex/config.toml` 的 `[desktop] ambient-suggestions-enabled = false`（关闭后台建议请求），并确认没有新增未审阅的上下文/缓存 plugins、hooks 或 MCP；发现 true 先关闭并重启 Codex。
3. 查 GitHub 全部开放 PR 及 [队列](queue.json) 中每个旧 PR 的实际状态、来源仓库、分支和 SHA。核对远端新增未开 PR 的任务分支和本机 `git worktree list`。不碰闲置历史分支。有冲突或两个设备同时触发，双方停写，用户指定唯一写入者后再核对。没有分布式锁。
4. 运行 `pwsh -NoProfile -File .team/relay/check.ps1 -Agent <本人>`。可用 -AccountMask 和 -PeerMask 传两个不同的界面掩码，禁止传完整邮箱。脚本比对输入、规范 main、远端引用、本机匹配的 automation.toml、任务和进程，并检查本机 ambient suggestions 未被重新开启。它看不到另一台、未保存内容和 GitHub 审批，也不能验证第三方 hooks 的实际行为。缺少自动化目录也须手查。快照模式另传 -SnapshotPath 指向临时脱敏 JSON，按下面步骤核对当前 PR。脚本报错先排查，禁止跳过核对。

## 范围与交接

- 同一功能块可共用计划和会话。自动归组用户提出的相关小需求，列出范围内 REQ、依赖、验收和停止点。每次只激活队首，沿用逐项分支和 PR，按可验证、可回退的变更组织提交。一个 REQ 可有多次提交，多个小项可共享规划与测试准备，各自保留结果。同一需求链共用会话时，标题保留已完成 REQ 并追加后续编号，不覆盖旧编号；换新功能块另起会话时用新标题。
- UI 设计/视觉审查与 DSH 只读审查均为必做：UI 用 MiniMax M4（优先 M Plan/Go Plan 订阅额度，通过官方 MiniMax Code 客户端/CLI；只有额度不足或不可用时才用 `.team/relay/minimax-review.ps1` 官方 API Key 兜底；正式审查默认 high；不要用其他模型替代），DSH 用 review.md 的 headless 或严格只读子智能体；调用记录（实际通道、模型、effort、用量/额度、发现/采纳、日志）写入 PR 与台账；M Plan/Go Plan 与官方 API 兜底都实跑失败、DSH 两条入口都实跑失败才可记录回退（见 [minimax-ui-review.md](../workbench/docs/minimax-ui-review.md)、[review.md](review.md)）。
- 自动链由 `.team/relay/chain.ps1` 依据队列相邻关系生成，不是新的任务队列：预检和在途核对后运行 `next`，当前项合并并同步 main 后运行 `advance`。返回 `continue` 留在同链会话并保留/追加标题；`start` 时自动 goal 会话按返回标题调用 `session_handoff` 交接新会话（不可用/失败则停下）；`blocked` 停下核对，`-Replan` 仅用于已确认的队首或剩余成员变化。未排队前置须人工核对真实完成依据后用 `confirm` 记录本机证据，不能凭台账放行。它只写本机 `.team/chains/`，不改队列、不提交/合并、不启动 Agent；来源、算法和限制见[自动需求链](chain.md)。
- 自动交接由本地适配的 Session Handoff 插件执行：压力阈值或换链边界写交接/转录，旧 goal 标为 handed-off，新会话获得同目标/同轮次上限的 goal 并自动续跑。**`session_handoff` 必须作为该 step 唯一工具调用**；交接开始后旧会话后续工具被 guard 拒绝，当前 turn 仅收尾并写会话日志。用户已于 2026-12-29 授权不逐项确认；自动合并仍须已审 head、检查与独立只读复核通过、基线/队列未变。安装、阈值、缓存取舍、失败回退与停止条件见[自动交接](auto-handoff.md)。
- 大需求独立写里程碑、接口与验证，必要时跨会话续原 PR。小改可跳过 Plan Mode。上下文冗余时按[压缩与恢复](context-cache.md)处理。相关上下文仍有效就续用。切换无关任务、换机或无法可靠恢复约束时先保存进度，不能开新会话时提供交接摘要并提示切换。
- 用户指定的规则维护 PR 标明维护范围与基线，独立于产品快照，不写产品队列。查全部开放 PR，存在在途写手或冲突先停。维护结束才恢复产品接单。

## 推理强度与串行交接

- 常规默认 medium，辅助端核对指定模型。固定条件便于比较，不为命中率调整模型。无法核实时如实说明。
- 并发、状态机或数据安全阻塞经复现和源码复核仍未解时，可建议用户授权 high 接续。原 owner 先在原 PR 记录 handoff 或 blocked、最小复现、已试方案、通过条件和下一步，保存提交并停写。没有安全交接点则保持阻塞。
- 新写入者重走预检，核对原 PR 和 SHA，只处理授权范围。更新原快照并报告验证与剩余步骤，禁止自动切档、唤醒旧线程或新建重复 PR。

## 选项与恢复

[队列](queue.json) 的 ready 表示可以人工触发。先找唯一标有 MIKU-RELAY-V3 且 status 为 active、blocked 或 handoff 的开放 PR。其次按 legacy 顺序逐个检查，再取 next 首项。未列入的需求不自动补入。按 [Bug 优先级](../../AGENTS.md) 排期，P0–P2 故障优先于工程优化、新功能和纯视觉微调。当前顺序以 queue.json 为准。

在途必须与全局队首及 owner 一致，否则停止核对。在途只用原分支和原 PR。PR 描述保留原文，附 MIKU-RELAY-V3 和以下 JSON 结构（示意值必须替换）。分支提交保存实现、测试和必要的复现信息。每次推送后从 GitHub 回读并更新描述，避免提交哈希自引用。

```json
{"branch":"实际分支","pr":13,"current_head":"推送后40位SHA","base":"复核时origin/main的40位SHA","status":"handoff","last_device":"pc-a","next_item":"仍为本项，写明下一步","evidence":"文件范围、命令、结果、风险或阻塞原因"}
```

- 接管先比对 PR 号、同仓库 head、base 分支 main 和两端 SHA。变动即停，查明新提交归属、重新审阅差量并重测，再更新快照。快照模式只校验当前项；其余旧项仍需人工核对。blocked 先解决原阻塞。无安全提交时只报告本地路径和原因，请旧写入者完成交接，不能声称已跨机保存。网络中断保留本地现场，不重复建 PR。
- 新任务按 AGENTS 创建独立分支。第一轮有可验证提交就 publish 并开 Draft PR。只提交本项。第二轮核对文件清单、失败路径、测试、敏感数据和 `git diff --check`。确认远端 head、基线与唯一写入者未变，满足仓库审批和 CI 后转 ready，按已审 head SHA 合并。发布、合并前再查唯一写入者。合并后规范根执行 `pwsh -NoProfile -File .team/work.ps1 sync` 并验证 main。只清理自己已合并且干净的任务工作树，不删除历史现场。
- 新 REQ 完成时同一 PR 更新台账和队列，移除已完成项，写 last_device。未完成保留 Draft 和快照，禁止推进队列。旧 PR 优先只读复验，通过则原 head 合并。已合并记录以 GitHub 为准，即使 queue 尚未更新也不重做。冻结旧 PR 合并后允许唯一例外，单独小型文档 PR 补证据、移除已合并队首和更新 last_device，再停止。若中断，先核实 merged 和合并提交进入 main，补完该项收尾后停止。远端已删分支导致普通预检报错时，仅对已证实合并的记录执行上述修复，不能借此开新项。

## 旧 PR 工作树

四个旧 PR 只在各自被选中后处理。冻结 head 用独立临时工作树复验，始终按规范 main 规则，禁止执行旧分支的遗留自动续跑脚本。以下命令在规范根逐步执行，任一步失败即停。以 #13 为例，先从 GitHub 核对队列 SHA 和同仓库来源。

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

## 切换设备或 owner

先在原机安全提交或报告阻塞、退出旧会话。新写入者本机核对没有残留的旧计划任务或守护进程（`check.ps1` 会检查 `Miku.*Night` 等项目任务），确认旧写入已停且没有未交接改动。

```powershell
Get-ScheduledTask | Where-Object TaskName -Match 'Miku.*Night' | Select-Object TaskName,State
git config --local miku.machineId
```

设备应为 pc-b。用户确认旧机已停且界面账号不同后，按预检同步、检查本机路由与脚本。记录设备、时间、任务状态、旧线程是否空闲、账号不同的确认结果和 main SHA，不贴账号、命令行参数或会话。全部符合再接续当前项；旧任务未确认停止时不得写入。
