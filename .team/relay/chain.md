# 自动需求链规划与会话推进

> 2026-12-30 复查：旧会话与图、最新开源对照、本机样本与优化清单见 [chain-review-2026-12-30.md](chain-review-2026-12-30.md)；本轮未改工具行为。

2026-12-29 · REQ-040 补充。相关入口：[接力手册](README.md) · [上下文管理](context-cache.md) · [需求台账](../requirements.md)。

本工具从现有队列和需求台账自动算出相邻需求组成的链，给出当前链的会话标题、开始或续接动作，并在每个节点合并、同步后对账推进。它是仓库内的本地规划器：不直接创建或切换会话，只读队列与台账，不改队列、不提交、不合并、不启动 Agent。自动 goal 会话的会话交接由[自动交接](auto-handoff.md)所述的 Session Handoff 插件执行；写入仍按单写者、独立 worktree、PR、检查与独立复核执行。

## 开源调研与选型

2026-12-29 查 GitHub 与 LINUX DO。GitHub 元数据用 API 核对；项目能力以各仓库 README/文档为准，未逐一审计源码。下列许可仅记录调研事实：本工具没有复制这些项目的代码，因此没有新增第三方运行依赖；外部运行器均未部署。

| 项目 | 许可 | 查到的机制或边界 | 是否直接采用 |
|---|---|---|---|
| [Beads](https://github.com/gastownhall/beads) | MIT | 依赖图 issue 存储（Dolt）、四类依赖、`bd ready` 就绪、认领与阻塞解除。 | 未直接装。它自带第二套任务库，会与现有 `queue.json`/台账形成两个事实源；本机 `npm install @beads/bd` 尝试安装 1.4.2 时下载 Windows release asset 报 `read ECONNRESET`。只借鉴依赖与就绪检查。 |
| [Archon](https://github.com/coleam00/Archon) | MIT | 自托管工作流运行器，YAML DAG、持久运行状态、人工 gate、持久会话；默认 SQLite；provider 为 [Claude Code、Codex、Pi](https://archon.diy/reference/provider-capabilities/)。 | 未部署。原生没有 DSH/MiniMax provider，而且它会成为第二套 run/会话状态源；当前只需链规划和人工续接，无需引入运行器。借鉴持久状态、门禁和会话键。 |
| [grow-loop](https://github.com/Trunks820/grow-loop)（[LINUX DO 介绍](https://linux.do/t/topic/3230360)） | MIT | 零依赖 Node 状态机；`next` 按清单 `depends_on` 选包，支持阻塞诊断、依赖环检查、人工门禁、审查预算和 DSH 适配。会话只在同包、同实例、同角色时恢复；换包重新开始。 | 未部署。它最接近，但依赖要手写进 `delivery.json`，不从队列和需求正文推导；跨包不共会话，不能把整条相关需求链放在一个会话。适配器列表未见 MiniMax。借鉴依赖/就绪和门禁。 |
| [Spec Kit](https://github.com/github/spec-kit) | MIT | spec → plan → tasks 的分步规格流程。 | 未采用。只解决规格和任务分解，不含依赖图、就绪调度和会话状态。 |
| [LangGraph](https://github.com/langchain-ai/langgraph) | MIT | StateGraph、checkpointer/thread、interrupt/resume 等持久图执行机制。 | 未采用为运行时。通用图框架需要自写节点和模型接入；当前队列是单写、全序、无并发，直接引入多一层运行时和状态库。借鉴线程检查点。 |
| [OpenAI Agents SDK](https://github.com/openai/openai-agents-python) | MIT | sessions、handoffs、tracing。 | 未采用。会话和交接在一次 agent run 内，不是从需求文档建链或跨会话推进。 |
| [FlowPilot](https://github.com/6BNBN/FlowPilot)（[LINUX DO 帖](https://linux.do/t/topic/1742034)） | MIT | 以 `progress.md`、context 文件自动拆任务和断点续跑。 | 未采用。它以自动开发流程和任务文件为中心；未发现需求依赖建链、同会话保证或本项目单写者/PR 门禁。 |
| [Servo](https://github.com/ramboz/servo)（[LINUX DO 帖](https://linux.do/t/topic/2433786)） | MIT | 目标 → 可执行 oracle → 受控执行 → 证据；支持只读探索和门禁。 | 未采用。评估与门禁层，不负责自动串队列；文档列出的宿主为 Claude Code、Codex、GitHub Copilot CLI，未提供 DSH 会话复用。 |
| [Dagain](https://github.com/knot0-com/dagain) | 未声明 | DAG + SQLite 的编码 Agent 编排，按节点依赖运行 runner，强调按节点加载上下文。 | 未采用。仓库查询时无许可证声明；也不提供本项目所需的自动相邻分链、PR 单写者或 DSH/MiniMax 接入证据。 |

选型结论：没有单个开源项目同时满足「从现有队列/台账自动串出相邻链」「同一相关链保持一个会话与标题」「DSH/Codex/MiniMax 可参与」「只接队首、单写者、人工确认与 PR 门禁」。按 REQ-001，保留成熟项目的机制语义，在仓库内实现薄层；没有把直接引入的项目说成已部署。

## 算法

### 输入与分链

输入是 `queue.json` 的 `next` 顺序与 `paused`，以及 `requirements.md` 中每个 `REQ` 的标题和正文。队列顺序是唯一权威：工具不重排队列、不跳过中间项、不把暂停项自动加回或移除。分链只比较队列中**相邻**两项，任一命中即连成同链并记录证据：

1. **显式引用**：任一需求正文开头 `refWindow=300` 字符内出现对方 REQ 编号。
2. **共享具体标签**：`chain-tags.json` 的 `specificTags`（安装、发布、排期、界面、字幕）有交集。
3. **共享检索标签**：两项都命中 `search` 标签。
4. **正文相似度**：两项正文的字符/词 bigram cosine ≥ `0.115`。

标签取自标题加正文前 `leadLength=170` 字符，关键词在 `chain-tags.json` 中可调。正文 cosine 使用全文，阈值也在该文件。命中原因与相似度写入 `plan.json`，便于人工复核。`scope` 取链成员共同标签，按 `scopeOrder` 最多取两个显示；没有共同标签或单项链时用截短的标题。

这是「尊重既有总序的相邻分链」，不是对所有需求做聚类，也不是全局最优拓扑排序。若 A、C 相关但 B 排在中间，工具不会跳过 B 把 A、C 串成链；需要调整编排时先由人核对并更新队列。

### 硬依赖与就绪检查

正文中明确写出的依赖会被抽为有向边，例如「依赖/前置/等待 REQ-xxx」或「REQ-xxx 完成后/合并后/交付后」。工具只识别这些句式，不做通用语义推断。检查结果：

- 依赖项在 `paused`：`paused:REQ-xxx`，阻塞；
- 依赖项仍在队列但排在当前项之后：`after:REQ-xxx`，顺序冲突；
- 依赖项仍在队列且排在当前项之前：满足，不阻塞；
- 依赖项已不在队列/暂停，但有本机完成证据：满足，不阻塞；
- 依赖项无本机完成证据、在台账但不在队列/暂停：`unverified:REQ-xxx`，阻塞；
- 依赖项无本机完成证据、也不在台账：`unknown:REQ-xxx`，阻塞；
- 队列依赖边成环：`dependency-cycle:...`，计划错误，整条推进阻塞；

所有链都会列出相关警告；当前队首存在 paused、after、unknown、unverified 或计划错误时，`next`/`advance` 返回 `blocked`，不推进、不跳项。原因分别为 `head-not-ready:paused:...`、`head-not-ready:after:...`、`head-not-ready:unknown:...`、`head-not-ready:unverified:...`。

完成证据来自活动链的 `done`、历史链的 `done`、已从 `next` 移除且未暂停的当前活动项（正常完成信号），以及人工 `confirm`。`plan`/`status` 也读取这些本机证据判断前置是否满足，但不改状态或确认记录。仍在队列/暂停的前置优先按队列状态判断；其余前置先看完成证据，再看台账缺失或未确认。台账中未排队的旧 REQ 不能单独证明已完成，不能仅凭记录存在就放行。

### 持久状态与动作

状态是本机 `.team/chains/`（git 忽略）：当前链发生变化时同步写 `state.json`、`plan.json` 和 `next.md`；`plan.json` 保存完整计划与来源哈希，`next.md` 是供 Agent 读取的下一步提示，`confirmations.json` 保存 `confirm` 的人工完成证据，`.lock` 是单机文件锁。工作树中运行也通过 Git 公共目录解析规范根，读写规范根的队列、台账与链状态。

`active` 记录 `members`（本链有序成员，保留已完成前缀）、`done`、`current`、`scope`、`title` 和时间；结束的链写入 `history`。同一链推进时沿用已建立的 `scope`。动作由「当前链状态 + 最新计划」对账得到：

- 无活动链且队首就绪：开当前队首所在链，`action=start`，`sameSession=false`；标题如 `米库追番｜开发 REQ-010 · 下载`。
- 当前需求仍在队首：`action=continue`、`sameSession=true`；按最新计划重算 `members`、`scope`、`title`，有变化就更新并落盘 state/plan/next.md，无变化时不重复改写状态，也不记完成。
- 当前需求已从队列移除（合并并同步后的正常完成）：先计入 `done`，再要求其余未完成成员仍在队列、未暂停、保持原相对顺序，队首恰为预期的下一成员，且最新计划中该队首所在链与这些剩余成员完全一致。满足才 `continue`、`sameSession=true`，标题保留并追加编号（如 `REQ-010、REQ-013`）；否则 `blocked`，原因可为 `chain-member-paused:...`、`chain-member-missing:...`、`queue-reordered:expected:...;head:...`、`chain-changed:...`。全部成员完成后，若新队首属于下一链，关闭旧链写入历史并开新链，`action=start`、`sameSession=false`，要求新会话；若队列空则 `complete`。
- 当前需求仍在队列但已不是队首（插入或换序）：`action=blocked`、`reason=queue-reordered...`，防止会话串链或悄悄跳项；人工核对后可用 `-Replan` 关闭当前链并重开。当前项仍在队列时，`-Replan` 不把它补记为完成。
- 当前需求已离队，但剩余成员换序、缺失、暂停或链重算不一致：人工核对后可用 `-Replan` 关闭旧链并按新队首开新链；旧链的 `done` 只记当前已离队项和此前完成项，其他未完成成员不补记，仍按新计划处理。
- 当前需求被暂停：`action=blocked`、`reason=current-paused`。队列为空：无活动链时为 `empty`，当前项完成后为 `complete`。

在自动 goal 会话中：`start` 时 Agent 用返回的标题调用 `session_handoff`，由插件新建会话并自动迁移 goal；`continue` 默认留在当前会话，达到压力阈值时按提示交接。没有自动交接能力或交接失败时停下报告，不自行跳过或写第二份 goal。

`sameSession` 是给 Agent 的会话指令：`false` 表示当前动作开启了新链，应另开会话；`true` 表示留在这条链的会话，不因同链推进另开。工具不读取或校验客户端会话 ID，也不创建、恢复、重命名会话；`advance` 关闭旧链时可能直接为新链返回 `start`，随后在新会话运行 `next` 会得到活动链的 `continue`，那是幂等核对。自动 goal 会话的实际切换由 Agent 调用 Session Handoff 插件执行，插件把旧 goal 标为 handed-off 并在新会话武装同目标 goal；手工会话由 Agent 或用户执行。若旧会话已不可用，新会话仍按标题保留已完成编号。

## 命令

在规范根或工作树运行（PowerShell 7，无额外模块）：

```powershell
pwsh -NoProfile -File .team/relay/chain.ps1 plan
pwsh -NoProfile -File .team/relay/chain.ps1 status
pwsh -NoProfile -File .team/relay/chain.ps1 next
pwsh -NoProfile -File .team/relay/chain.ps1 advance
pwsh -NoProfile -File .team/relay/chain.ps1 confirm -CompletedReq REQ-701 -Note "历史 PR 已合并"
```

- `plan`：计算并写本机 `plan.json`，不改 `state.json`。`-Json` 输出机器可读结果。
- `status`：只读查看计划与当前链，不写状态。
- `next`：新会话在同步、预检、核对在途与队首后运行；无活动链时建链，有活动链时对账并返回继续或阻塞。
- `advance`：当前需求合并并同步 main 后运行，对账完成项并推进；与 `next` 使用同一状态机。
- `confirm -CompletedReq REQ-xxx [-Note '依据']`：对已有真实完成证据、但已不在队列/暂停的历史前置记录本机完成证据；一次可多个，逗号或空格分隔。只写 `confirmations.json`，不改队列、`state.json` 或标题；拒绝仍在队列/暂停或台账不存在的 REQ。它不代表当前项完成，也不能绕过队列顺序或依赖阻塞。
- `-NoWrite`：只计算并返回结果，不写 state/plan/next.md/confirmations.json；`next`/`advance` 不创建状态目录或锁文件，`confirm` 不创建确认文件或目录。
- `-Replan`：队列已被人为调整、当前项仍在队列但不是队首，或当前项已离队但剩余成员换序/缺失/链重算不一致时，人工确认后关闭旧链并按新队首重开。不改队列；当前项仍在队列时不记完成，已离队时只记当前项。
- `-QueuePath`、`-RequirementsPath`、`-TagsPath`、`-StateDir`、`-PromptPath`：隔离测试或特殊排期用，默认指向规范根；测试全部使用临时目录。

## 接入位置

- [AGENTS.md](../../AGENTS.md)「新会话启动」：预检与核对后运行 `next`，按返回标题和 `sameSession` 行动；合并同步后 `advance`。
- [NEXT.md](../NEXT.md)：在途核对后加链工具，收尾时对账；阻塞即停，不自动清队。
- [README.md](README.md)「范围与交接」：说明链工具与 PR 单写者的关系。
- [context-cache.md](context-cache.md)：明确同链会话提供前缀复用条件，但不宣称命中率或提速。
- [requirements.md](../requirements.md) REQ-040 补充：记录来源、文件、测试和未验证项。

## 测试与当前样例

`pwsh -NoProfile -File .team/relay/chain-test.ps1` 覆盖 52 项：自动分链及证据（显式引用、共享具体标签、共享检索标签、纯正文 cosine）、新链新会话、重复 `next` 幂等、链内完成自动推进与标题追加、队首仍活动时分链变化后刷新成员/标题/提示、链尾完成、换链新会话、历史落盘、队首换序阻塞、完成后剩余成员换序/多成员离队/中间成员或当前项暂停时的阻塞与 `-Replan`、`-NoWrite` 不落盘也不建状态目录、顺序冲突、未排队前置与未知前置阻塞、前置在队列前视为满足、显式依赖在前置完成离队后继续、完成证据在后续 `next` 中保持、`confirm` 写入/拒绝排队或暂停或未知项/NoWrite、确认后重新暂停或后置仍阻塞、人类可读 `advance`/`status` 输出、依赖环、当前队列顺序完整覆盖与无错误。测试使用隔离的临时队列、台账和状态目录，不写真实链状态。

2026-12-29 在本机得到的当前队列计划（随队列/文案变化）：

```text
C-REQ-010  REQ-010 → REQ-013 → REQ-022  范围：下载
C-REQ-025  REQ-025  范围：数据持久化和可恢复性
C-REQ-027  REQ-027  范围：本地库、播放和追番边界
C-REQ-024  REQ-024 → REQ-043  范围：下载与发布
C-REQ-042  REQ-042 → REQ-041  范围：下载与播放
C-REQ-046  REQ-046 → REQ-004 → REQ-009  范围：番剧与界面
暂停：REQ-015、REQ-028
```

## 限制与未验证

- 只用相邻关系，不能发现非连续相关项；不会为最优分组重排队列。关键词、标签和相似度是启发式，可能误连或漏连；阈值在 `chain-tags.json`，改动需跑测试并复核计划。
- 硬依赖只来自有限句式；隐含依赖、跨文档依赖和任务实际进度不在识别范围。台账中存在但未排队的前置没有本机完成证据时会阻塞；可让其在队列前，或在人工核对真实完成依据后使用 `confirm` 记录本机证据。工具不按历史 REQ 推断完成，`confirm` 也不是自动验证 PR/合并，且拒绝仍在队列/暂停的项。`-Replan` 不是解决依赖冲突的手段，依赖问题要先改队列或台账。
- `confirm` 记录只在本机 `.team/chains/confirmations.json`，不入 Git、不跨设备同步；没有独立撤销命令，误确认时需人工删除对应项或文件并复核。它只影响前置就绪判断，不改变当前链的 `done`、标题或完成对账。
- 完成对账只以「当前项是否已从 `queue.json` 移除」为信号，不查 GitHub 合并/PR，也不验证产品验收；必须确认当前项已合并并同步后再运行 `advance`。一次只补记当前项；同链其他未完成成员离队、暂停、换序或链重算不一致都会阻塞，不会自动补记。
- `chain.ps1` 本身不写队列、不提交/合并、不启动 Agent、不命名客户端会话；自动 goal 续跑、会话交接与界面跳转由 DSH goal 与[自动交接](auto-handoff.md)所述 Session Handoff 适配插件负责。Codex/MiniMax 未接入这个 DSH 插件，仍按各自会话规则。
- `.team/chains/` 是本机状态（含 `state.json` 与确认记录），不入 Git，也不跨设备同步；锁只防同机并发写状态。单写者、账号、GitHub 在途和实机验收仍按原手册。
- 缓存收益未实测：同一链共用会话只满足前缀复用的前提之一，不保证命中，也不保证总耗时下降；按 [context-cache.md](context-cache.md) 的指标对照，缺数据写未知。
- 已在本机 Windows + PowerShell 7 验证；其他系统、PowerShell 版本和客户端未验证。已查开源项目未做集成测试；Beads 安装失败、Archon/grow-loop 等未直接部署，原因如上。
