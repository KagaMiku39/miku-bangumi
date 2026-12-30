# 自动上下文交接与 goal 续跑

> 2026-12-30 复查与优化清单见 [chain-review-2026-12-30.md](chain-review-2026-12-30.md)；本轮未改插件行为。

2026-12-29 · REQ-040 补充。用户在这天明确授权：不再逐项等待确认；一个需求完成并合并同步后自动开启下一个，按需调用只读复核/视觉辅助、压缩上下文和切换会话，持续到用户手动暂停/停止或额度耗尽。本文件记录调研、已落地的适配、运行流程、停止条件和未验证项。

## 现有需求与事实

- 旧 `REQ-037`（仅 GPT/Codex 的 50% 准备、60% 自动交接、旧会话停写、不循环建会话）已由 REQ-040 接管，后来按用户要求从活动队列和需求台账清除；原设计仍保存在本机忽略区的 `.team/tasks/context-037.md` 与 `.team/handoff/context-037.md`（未随本分支跟踪）。当时**只写了规则与验收方案，没有实现自动切换**。
- 当前宿主为 DSH `0.4.0-rc.1` 桌面版。DSH 原生 `goal` 的自动续跑是**同会话**的（`dsh-goal-round-driver`）；`session-auto-resume` 只恢复宿主重启中断的会话；两者都不会按上下文切换会话。
- DSH 0.4 默认自动压缩策略为 `thresholdRatio: 0.9`、`headroomTokens: 32768`。官方 `deepseek-flash` 窗口为 1,048,576，因此压缩约在 `min(0.9W, W-32768) = 943,718` tokens（约 90%）触发。`dsh-compaction-basic` 官方说明：压缩会用检查点替换已答复历史，**从被替换的第一个 token 起使前缀缓存失效**；摘要请求本身可复用热前缀。新会话交接同样会丢失旧对话前缀。
- 本会话已亲历自动压缩：用户指出上下文很高时发生了压缩，而没有自动切换会话；当时的 chain 工具只生成会话指令，不创建或恢复客户端会话。

## 调研结论

2026-12-29 以 GitHub、npm、DSH 安装文档和 LINUX DO 检索为准；许可证与机制以下列来源为准：

| 候选 | 许可 | 与本项目的匹配/缺口 | 取舍 |
|---|---|---|---|
| [dsh-handoff-session](https://github.com/BlueOcean3214/dsh-handoff-session) `0.12.4` | MIT | DSH 插件；上下文/轮次/步数/token 阈值、冷缓存加码、`session_handoff` 工具、`/handoff`、写交接文档和可检索转录、同工作目录新会话、首轮续接、自动跳转、子智能体迁移、模型/模式继承；作者记录已适配 DSH 0.4.0-rc.1。自动触发由模型在安全节点调用工具，不是宿主强制。**不处理 DSH goal**。 | 作为基座，本地最小 fork。 |
| [dsh-degeneration-kit/auto-checkpoint](https://github.com/walksls/dsh-degeneration-kit) | MIT | 到水位自动压缩或换会话，有界流控制；面向防退化，宿主级；验证记录最高到 DSH 0.2.1-rc.2，未确认 0.4 兼容；体量大（约 4.3k 行）且不针对本仓库 goal/队列。 | 不直接依赖；借鉴“压缩/切换二选一”和故障闭环。 |
| [dsh-auto-continue](https://github.com/HsiangNianian/dsh-auto-continue) | MIT | 宿主内错误恢复与同会话 autonomous loop；只续同一会话，不新开会话；与 goal 可能成为第二续跑权威。 | 不安装；继续由官方 goal 作为唯一续跑权威。 |
| [Codex](https://github.com/openai/codex) | 开源 CLI（Apache-2.0）；Codex 服务非自托管 | 已有自动压缩；实验性 token-budget/new context window 仍是**同一 thread** 的新 context window，不是新会话，且绑定 Codex 账号/后端；有 checkpoint 未恢复的风险。 | 借鉴“checkpoint 必须写成功才切换”的门禁，不直接引入。 |
| Claude Code / OpenCode / Cline / Continue / Goose / SWE-agent 等 | 部分为开源 | 主流仍是同会话压缩或手工 `/newtask`；`/fork` 是复制而非清空；SWE-agent 明确指出事后裁剪旧工具输出会破坏缓存；未发现成熟通用“自动新建并聚焦会话”内核。 | 不引入；支持“压缩与切换各有代价，按边界和压力决策”。 |
| [grow-loop](https://github.com/Trunks820/grow-loop)、[Archon](https://github.com/coleam00/Archon)、[Symphony](https://github.com/openai/symphony) | MIT / MIT / Apache-2.0 | 预算、门禁、worktree、失败分类、会话恢复可借鉴；但都不负责本仓库/Dsh 窗口切换。 | 只借鉴机制；不引入第二套任务库或 runner。 |

主要的调研证据：

- DSH 安装版：[goal-round-driver](https://github.com/deepseek-ai/deepseek-harness) 为同会话续跑；`session-auto-resume` 仅重启恢复；`compaction-basic` 文档明确压缩的前缀缓存影响与默认阈值。
- 上游插件源码与自测：`sessionController.create/prompt` 创建新会话并排入续接提示；自动交接是压力提示驱动的工具调用；旧会话保留而非只读；没有 goal 迁移。
- [dsh-handoff-session 验证记录](https://github.com/BlueOcean3214/dsh-handoff-session/blob/main/docs/verification.md)：0.11.0+ 在 DSH 0.4.0-rc.1 的 desktop profile 安装与投影/工具/自动跳转验证；0.12.4 发布记录。
- LINUX DO 相关经验：[自动交接无限工作](https://linux.do/t/topic/2226312)（到阈值写交接、开新 worker）；[夜间无人值守工作流](https://linux.do/t/topic/2980653)；[压缩还是新 session](https://linux.do/t/topic/2241393)。这些是社区经验，不是本项目实测。

结论：DSH 没有同时满足“按压力自动切换会话 + 同项目新会话 + 自动续跑 + 保持本仓库 goal/单写流程”的内置或成熟无适配方案。直接安装上游 `dsh-handoff-session` 会造成两个自动续跑者（旧 goal 继续、新会话无 goal）。因此**以 MIT 上游 `0.12.4` 为基座做最小本地适配**，保留上游已验证能力，补 goal 迁移与链边界标题；未复制其他 OSS 代码。完整来源与回执见插件目录的 [适配说明](../workbench/plugins/dsh-handoff-session/docs/miku-bangumi-adaptation.md)。

## 已落地架构

代码位于 [.team/workbench/plugins/dsh-handoff-session](../workbench/plugins/dsh-handoff-session/README.md)，本地版本 `0.12.4-miku.1`，上游 commit `a31a19d`。

1. **压力与交接入口**：保留上游默认阈值（`contextWatch/Soft/Urgent = 0.40/0.60/0.85`，token 阈值 `0.48M/1M/1.6M`，`coldCacheBoost=0.5`，`autoHandoff=true`，`autoOpenNewSession=true`，`transcript=true`，`handoffDir=.dsh/handoffs`）。`soft=60%` 对齐旧 REQ-037 自动交接默认值；`urgent=85%` 低于 DSH 约 90% 压缩触发，留安全余量。最后请求的缓存命中低时，冷缓存加码抬高有效占比，更早触发；命中高时不额外提前。
2. **模型调用与文档**：系统提示在每个请求注入 `<session-pressure>`；到 `recommended/urgent` 且处于安全节点时，模型调用 `session_handoff`，填 `goal/summary/completed/remaining/decisions/files/verification/nextPrompt`。插件写 `.dsh/handoffs/handoff-*.md` 和可检索转录 sidecar；该目录由 `.gitignore` 排除，不入 Git、不自动索引到 RAG。
3. **新会话**：`sessionController.create` 创建同 workspace/cwd、同 preset（或面板选定）的新会话；`rename` 设标题；`prompt` 排队首轮续接提示；Client 半部自动打开新会话。新会话首轮先读交接文档与转录，不把整份历史塞进新上下文。**目标 Session id 只在续接提示被接受后才写入交接文档**；复用旧记录前校验旧 goal 不是 active+armed、目标确有 goal，避免提示失败后半成品被当成已完成。
4. **Goal 迁移（本地新增）**：旧 goal 为 `active + armed` 时，先 `GoalService.block(..., {code:'handed-off'})` 阻断旧 goal 的自动续跑；随后在新 Agent 上 `GoalService.create`，复制旧 goal 的 `objective` 与 `maxGoalRounds`。新会话先处理首轮交接提示，空闲后由官方 `goal-round-driver` 继续目标轮次。旧 goal 不被删除；新 goal 轮次计数重置。
5. **工具写入屏障（本地新增）**：插件用 `ctx.tools.guard` 拒绝旧会话在“交接进行中 / 已完成 / goal 为 handed-off”时的后续工具调用；`session_handoff` 显式声明 `isConcurrencySafe() => false`，DSH 将未声明并发的工具按 exclusive 调度，同批其他工具不会在它运行中并发，交接后的工具会被 guard 拒绝。若模型在 PTC/`run_code` 内嵌套调用或违反安全节点，串行化不保证，因此工具描述与规则要求直接、单独调用。当前交接 turn 仍会收尾并写会话日志/最终回复；插件不等待旧 Agent 物理 idle 后再启动新会话，这是“旧会话停写”的准确边界。
6. **失败闭环（本地新增）**：旧 goal 在续接提示入队前阻断。若 `prompt` 被拒，不把目标 id 写入交接文档，并调用 `GoalService.resume` 恢复旧 goal；重试会创建新目标，而不是复用失败的半成品。若新 goal 创建失败，旧 goal 保持 blocked 并返回警告，不重新激活旧 goal，避免双自动写者；交接续接提示会要求新会话先 `get_goal` 确认为 active+armed，否则停止报告。没有 goal 服务/没有 goal，或旧 goal 是 paused/disarmed 时，不改 goal 状态。
7. **链边界（本地新增）**：`session_handoff` 新增可选 `title`，传入时用作新会话标题（重名才加`（续 N）`）；不传时沿用上游“原标题 + 续 N”。工具与系统策略说明：当链工具要求换链新会话时，即使压力低也可交接。旧 goal 迁移到新会话，因此 `advance` 返回 `start` 后不必等用户手动开新会话。
8. **不改动的部分**：chain.ps1 的队列顺序、完成证据、阻塞检查、单写者/PR/复核/合并流程；不创建第二套任务队列，不改 `control.json`，不自动切主控，不自动改范围/换序/跳项，不自动部署安装版，不自动切换账号或凭据。

## 自动运行流程

1. 自动 goal 会话先读交接文档（如有）、按 AGENTS 同步 main 并重读入口；运行 `chain.ps1 next`/`advance` 得到当前链、标题、动作和块原因。新交接会话的 goal 已 active+armed，**不要再次 `create_goal`**，不要恢复旧会话的 goal。
2. 只接全局队首，按 worktree/PR/独立只读复核/检查/合并流程做当前需求；需求完成并合并、同步、台账/队列更新后运行 `chain.ps1 advance`，不等待用户逐项确认。
3. `advance` 返回 `continue`：同链继续，通常留在当前会话；达到 `recommended/urgent` 或 `chain.ps1` 指示换链时，按插件要求交接。用户已明确授权自动交接，无需再询问。
4. `advance` 返回 `start`（下一需求属于新链）：调用 `session_handoff`，`title` 用返回的新标题，`nextPrompt` 写明新链范围、先读的文档和首个验收动作；旧 goal 被标 handed-off，新会话的 goal 自动接管。调用时让它成为该 step 唯一工具，不在同一批并行其他写入工具。
5. 返回 `blocked`、队列/在途/依赖不一致、复核或 CI 失败、合并冲突或无法确认时停下核对并报告；不自动 `-Replan`、不跳项、不编造完成。自动 PR 合并只在已审 head、检查通过、基线/队列未变且独立复核通过时按仓库规则执行。

## 停止与额度

- 用户手动暂停/停止、关闭 DSH 或退出 goal，即停止；下次启动不要擅自恢复旧 goal 或旧会话。
- DSH goal 被 pause/blocked/round-limit、模型/额度/认证/账户不可用、工具连续失败、无法确认状态或实现连续三次同因失败时停链并保留现场，不循环建会话、不绕过限额。
- 队列耗尽或 `chain.ps1` 返回 `complete/empty` 时结束自动目标并报告；不自行扩项。
- 自动流程不授予更改范围/队列顺序、自动切主控、部署安装版、修改网络/账号/凭据或读取用户数据的权限。

## 缓存、成本与阈值

- 已知：DSH 压缩会在 90% 左右改写已答复历史并使旧前缀失效；新会话会丢掉旧对话前缀，首轮多一次冷启动，但后续每轮只发送较短的交接与任务上下文。两种方式都有成本；上游插件的 `coldCacheBoost` 让冷缓存时更早交接、热缓存时不额外提前，是当前可配置的折中。
- 未量化：本仓库尚无“压缩 vs 交接”的同任务对照，不能宣称提速或提高命中率。后续按 [context-cache.md](context-cache.md) 记录每项输入/缓存命中/输出、交接次数、成功验收和返工，比较后再调阈值。继续沿用 DSH 默认压缩作为兜底，不安装额外缓存插件或常驻服务。
- 交接文档/转录是模型可见输入的一部分；摘要应短、自包含、引用文件而非复制长日志。交接后由新会话自行读取需要的内容。

## 安装、验证与限制

- 安装：由 DSH 桌面 profile 通过 Plugin Manager 从本仓库插件路径安装（`plugin_manager install_bundle`）；安装/启停状态和真实验证记录见本文件后续补充及 requirements。上游以 npm 包安装时**不包含**本 fork 的 goal 迁移/标题改动。
- 自测：`node selftest.mjs`、`goal-selftest.mjs`、`client-selftest.mjs`（运行前需在插件目录 `npm ci` 以满足 `@deepseek-ai/schemastery`；`node_modules` 不入 Git）。`selftest.mjs` 覆盖 title/goal 迁移、目标 id 仅在 prompt 接受后落盘、prompt 被拒后的整链重试不复用失败目标、`get_goal` 交接提示；`goal-selftest.mjs` 覆盖活跃目标阻断/创建、非活跃目标跳过、新目标已存在/阻断失败/新会话不可用、回滚、新目标创建失败、tool guard 与复用完整性校验。
- 真实安装和端到端自动交接验证记录见下文“实机验证记录（2026-12-29）”。失败回退分支仍只由离线自测覆盖。
- 已知限制：自动交接仍是**模型按压力提示调用工具**，不是宿主强制；模型不调用时 DSH 默认压缩仍可能发生。交接开始后旧会话的后续工具调用被 guard 拒绝、旧 goal 为 blocked；但当前交接 turn 的收尾/会话日志/最终回复仍可能写入，插件不等待旧 Agent 物理 idle 后再唤醒新会话；若模型在 PTC/run_code 内嵌套调用，exclusive 串行化不保证，因此必须直接、单独调用。guard 以内存状态和 goal blocked 为条件，插件重载/用户手动恢复旧 goal 后可能失效；旧会话不是严格只读。新 goal 轮次重置；旧会话 goal 需人工恢复。上游更新不会自动进入本 fork。覆盖范围仅 DSH 0.4.0-rc.1 已验证 API，升级后须重跑自测与真实安装验证。
- DSH 会话标题上限为 80 UTF-8 字节；本适配的显式链标题超限时仍可能被截断，极长链无法保证保留全部 REQ 编号，必要时应拆分链或缩短范围。
- 崩溃窗口：若在续接提示已被接受、但目标 id 尚未写入或新 goal 尚未创建的瞬间进程崩溃，可能留下只有提示/无 goal 的目标会话；需要人工核对或清理，重试前先确认没有第二个运行中的会话。guard 的 `completed` 是进程内状态：交接成功后即使手动恢复旧 goal，同进程旧会话工具仍会被拒绝；需重载/重启并确认新会话已停才可能解除。运行中子智能体只收到上游中断请求，插件不等待其物理停止，guard 按 Session 隔离不覆盖子智能体自身会话；因此这不是严格的多写者屏障。

### 实机验证记录（2026-12-29）

- 合并与基线：PR #53（head `1749970`）已合入 main `fe091feb4b90291291583c502df681ff62e4a44c`（2026-12-29T02:35:43+08:00）；查询时无其他开放 PR。下方证据来自本机 DSH 会话记录（`~/.dsh/sessions/--D-agent-ai-software-miku-bangumi--/*/session.v4.jsonl.zstd`）与桌面 profile 配置，只读核对。
- 安装/激活：桌面 profile `~/.dsh/profiles/desktop/package.json` 的 `dsh.profile.bundles` 与 `dependencies` 均含 `dsh-handoff-session`，依赖为 `link:D:/agent/ai/software/miku-bangumi/.team/workbench/plugins/dsh-handoff-session`，`node_modules/dsh-handoff-session` 是指向规范仓库插件目录的 Junction。首次 `install_bundle` 的 package 步骤正常登记 link，但 Host 激活失败（`application: failed`）：本地 link 安装未把 `@deepseek-ai/schemastery` 装进插件目录，激活时找不到该包；在插件目录 `npm ci` 安装后 `set_plugin` 返回 `application: applied`（`node_modules` 本机忽略、不入 Git）。当前新会话系统提示持续注入 `<session-pressure>` 与 `session_handoff`（含 `title`/goal 迁移说明），证明 Host 半部在运行中生效。
- 来源会话与交接调用：`session-c6978ccc-a3ed-4c67-a4ac-183b416c02c9` 在 turn 10 / step 621、上下文约 80%（837k/1,048,576，`recommended`）的安全节点，以单独工具调用 `session_handoff`（seq 5124，2026-12-28T18:37:00.016Z）。生成交接文档 `handoff-2026-12-28T18-37-00-027Z-416c02c9.md`（24309 B）与转录 sidecar（164221 B），位于本机 `.dsh/handoffs/`，不入 Git；工具结果 `isError:false`，快照记录 9 个子智能体、0 running / 0 handed over。
- 新会话与标题：新会话 `session-17fc4ca4-7026-4aaf-af86-b35a58cf5aea` 创建于 18:37:05.616Z，`session/title` 事件（18:37:05.644Z）为“米库追番｜开发 REQ-010 · 下载”，与 `chain.ps1` 给出的活动链标题一致。续接提示入队后，新会话首轮以该交接文档启动；首个工具调用为 `get_goal`（18:37:07.283Z）。
- Goal 迁移：旧 goal `goal-e1dd4325-defa-4af2-9103-2f7e2504706e` 在 18:37:05.648Z 由 `goal/change` `operation=block` 记为 `phase=blocked`、`blockedReason.code=handed-off`，消息指向新会话；18:37:05.657Z 新会话写入 `goal/change` `operation=create`，新 goal `goal-bfa530b4-8109-4e88-bf9b-a94feca9ae36` 为 `active`，`objective` 与旧 goal 逐字一致（223 字符），`maxGoalRounds` 同为 100。新会话 `get_goal` 返回 `phase=active`、`activation=armed`。顺序为 handoff 调用 → 旧 goal blocked → 新 goal create；旧会话末事件为 `turn/end`（18:37:07.849Z）。
- 旧会话停写：旧会话在 seq 5124 之后的全部事件为：`goal/change` block（seq 5125）、该交接调用自身的 `tool/result`（seq 5126，`sourceEventSeqs=[5124]`，`isError:false`）、`step/end`（seq 5127）、`workspace/changes`（seq 5128）、`turn/end`（seq 5129，18:37:07.849Z）；没有后续 `tool/call`，也没有其他 `tool/result`。因此本次实机路径没有发生“交接后工具尝试”，guard 拒绝路径**未被实机触发**，仍只有 `goal-selftest.mjs` 离线证据；不能据此称“实机已拒绝”。可确认的是旧 goal 持久为 blocked/handed-off、旧会话无自动续跑事件，新会话正常续跑，未观察到双写者。失败回退（续接提示被拒→恢复旧 goal、重试创建新目标、新 goal 创建失败保持 blocked）仍只由离线自测覆盖。
- 未量化：压缩与交接的成本/命中率对照仍未做，不宣称提速；交接由模型按压力提示主动调用（本次即如此），不是宿主在阈值处强制切换。
