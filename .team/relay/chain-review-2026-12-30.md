# 需求链架构、上下文切换与缓存复查（2026-12-30）

> REQ-040 调研与优化清单，关联 [chain.md](chain.md)、[auto-handoff.md](auto-handoff.md)、[context-cache.md](context-cache.md) 与 [REQ-040](../requirements.md)。本轮只更新调研与需求，不改 `chain.ps1`、交接插件、队列或产品代码；后续每项按独立小 PR、测试与只读复核实施。

## 0. 结论摘要

- 保留现有薄层：`chain.ps1` + Session Handoff 本地适配 + DSH goal 续跑 + 单写者/PR/独立复核。本轮调研未发现能同时替代这些环节的开源运行器，不引入第二套任务库、第二个自动续跑权威或外部调度服务。
- 把“自动需求链”定位为**工作包编排 + 会话边界 + 验收门禁**，不要当作依赖图、最优排程或科学分组。相邻标签/相似度只是会话组织启发式；弱边应降级或人工确认。
- 需求质量与验收定义仍是第一约束。开工前补全目标、范围、验收、风险与证据；完成以 GitHub 合并/CI/独立复核/真实验收为准，Agent 验收不能替代用户原话和高风险人工确认。
- 上下文管理不只有“切换会话”。继续、压缩、清理、子代理隔离、产物落盘各有适用边界；优先治理工具输出、保持稳定前缀、把大内容隔离或落盘，压缩作为兜底而不是首选。
- 交接必须先写产物、校验、再切换；文档结构化、可恢复、可验证。当前插件由模型按压力主动调用、guard 为进程内状态，仍是需要实机验证的边界。
- 缓存与上下文是两个指标。本机样本中 99% 级缓存命中仍伴随 94.5% 上下文占用；交接/压缩会破坏前缀缓存，必须分开度量，不能凭感觉调阈值。
- 多 Agent 的价值主要来自只读并行、上下文隔离和独立验证，不是模型数量。保持单写者、只读并行和独立复核；不要为“三端/三模型”本身增加成本。
- 先用预注册指标的 A/B 对照验证“多端流程”是否稳定优于“强单 Agent + 独立复核 + 自动测试”的简单基线；没有数据前不宣称提速或提高命中率。

## 1. 旧会话与原调研核对

### 1.1 画需求链图的会话

本机 DSH 会话 `session-43bbf077-b967-41c0-828b-5424ff111efc`（2026-12-29 21:42–23:09 Asia/Shanghai）按用户要求把需求按优先级排序并画出需求链/功能块总览，生成 `.dsh/req-chain-overview-2026-12-29.png`（本机忽略，不入 Git）。该会话和图记录了：

- 链由 `.team/relay/chain.ps1` 按相邻标签/语义相似度生成，实际执行顺序仍以 `queue.json` 为准。
- 图中 `REQ-021 → REQ-048` 的边标注为“语义相似 0.116”，仅略高于 `chain-tags.json` 阈值 0.115，是弱边示例。
- 进度报告明确写 REQ-040“自动需求链、DSH 自动交接与 goal 迁移已落地；真实自动交接验证过一次；缓存收益尚未量化”。

### 1.2 三端/多角色流程的调研会话

本机 DSH 会话 `session-49924e4a-bbbd-4878-99c0-eff4d1b1582b`（2026-12-30 00:40–00:44 Asia/Shanghai）调研“需求整理链 → 需求验收 → 按链开发”的三端流程，结论被后来的 REQ-040 更新引用，仍未在仓库中保存全文。核对要点：

1. **有先例的是机制组合，没有“三段三模型”的现成标准。** 需求评审、独立复核、单写者、PR/合并队列在开源治理中都有对应实践；但“必须三端、必须三个模型/厂商、自动交接、自动合并”没有直接先例或对照实验。
2. **自动分链是启发式。** `chain.md` 自己已说明按相邻标签/余弦相似度可能误连或漏连；`REQ-021 → REQ-048` 的 0.116 是例子。它适合减少会话切换，不能当依赖图或科学排程。
3. **Agent 自动验收有自洽风险。** 需求整理 Agent 与验收 Agent 可能共同确认一个错误需求；应以用户原话、截图、真实样本为最终依据，高风险或有歧义时人工确认。MAST 把系统设计问题列为三类失败之一（旧会话记录 v1 标注中规格/设计类占比最高）。
4. **自动交接摘要可能丢失隐含决策。** 上下文隔离有价值，但交接必须带完整约束、决策、接口、测试与失败记录；信息不全时应停下而不是硬交接。
5. **完全无人值守、自动合并是治理与风险偏好选择，不是科学定论。** 已审 head、检查、独立复核、基线未变才能自动合并的护栏合理，但 P0/P1 或高歧义需求仍应停下。

该会话建议的预注册对照：**A = 强单 Agent + 单写者 + 自动测试 + 人工/独立复核；B = 当前多端流程**。指标：需求返工率、验收一次通过率、逃逸缺陷率、人工介入次数、端到端周期、每个被接受变更的 token 成本、交接信息丢失/误读次数、评审有效发现与误报率。若 B 在关键指标上不能稳定胜过 A，就保留 A 的简单部分。

### 1.3 已有文档自述的边界

[chain.md](chain.md) 已记录相邻分链、有限依赖句式、完成对账只看当前项是否离开队列、本机状态不跨设备、相邻启发式可能误连等限制；[auto-handoff.md](auto-handoff.md) 已记录模型主动调用、模型不调用时 DSH 仍可能在约 90% 自动压缩、guard 为进程内状态、崩溃窗口、fork 不继承上游升级等限制；[context-cache.md](context-cache.md) 明确缓存收益尚未实测。本轮不重复这些事实，只研究如何继续优化。

## 2. 本轮外部调研（2026-12-30）

### 2.1 上下文是有限资源：操作不止“切换会话”

- [Anthropic: Effective context engineering for AI agents](https://www.anthropic.com/research/effective-context-engineering-for-ai-agents)（2025-09-29）把 context rot 列为事实：token 增多时模型准确回忆信息的能力下降；context 应被视为有限资源。它列举长时任务的三种手段：压缩（compaction）、结构化笔记、子代理架构；并称子代理可用大量 token 探索后只返回约 1,000–2,000 token 的浓缩结果。
- [Chroma: Context Rot](https://www.trychroma.com/research/context-rot)（2025-07-14）测试 18 个模型（含 GPT-4.1、Claude 4、Gemini 2.5、Qwen3），在简单任务上也观察到随输入长度增加而性能下降，且退化并不均匀。
- [LangChain: Context Engineering](https://www.langchain.com/blog/context-engineering-for-agents) 将策略归为 write、select、compress、isolate 四类；压缩、摘要、裁剪工具输出、子代理和持久化记忆分别解决不同问题。
- [12-Factor Agents](https://github.com/humanlayer/12-factor-agents) 的 Factor 3 是“Own your context window”，Factor 10 是“Small, Focused Agents”：上下文越长模型越容易丢失重点；建议把 Agent 限制在少数步骤和清晰职责内。

对应到本项目，至少应区分五种上下文操作：

| 场景 | 优先操作 | 说明 |
|---|---|---|
| 同一任务或同一相关链，前缀稳定、缓存命中高 | 继续 | 保留完整上下文与前缀缓存；同时监控 context rot 和工具输出占比 |
| 输入接近上限但任务未完成 | 先裁剪/隔离/落盘，仍不足再压缩 | 压缩会改写历史前缀；OpenAI 文档明确压缩后的窗口会改变后续前缀 |
| 大量检索、读文件、运行日志 | 只读子代理 / RAG / 范围读取 | 子代理只回摘要，避免原始大内容进入主上下文 |
| 当前需求完成、进入无关任务或下一链 | 交接新会话 | 写结构化交接与可检索转录；不要只为省 token 在同一任务内频繁切换 |
| 切换无关任务 | 清理或新会话 | Claude Code 文档建议 `/clear`；旧对话会挤占所需文件并持续消耗 token |

### 2.2 主流 coding agent 的现状

- [OpenAI: Using GPT-5.3-Codex](https://developers.openai.com/api/docs/guides/latest-model/gpt-5.3-codex) 把 first-class compaction 列为能力：支持多小时的推理和更长的连续对话，不必每次新开聊天。它也说明 `AGENTS.md` 会从 `~/.codex` 与仓库根到当前目录逐层读取、按顺序合并（更深的目录覆盖前面的），合并后的每段作为独立的 user-role 消息进入对话。
- [OpenAI: Compaction](https://developers.openai.com/api/docs/guides/compaction) 提供 server-side `compact_threshold` 与 standalone 压缩；压缩后的上下文包含加密的 compaction item，携带先前状态与推理，但紧凑表示。文档同时指出：压缩请求本身可复用原前缀，**压缩后的窗口会改变后续请求的前缀**。
- [OpenAI: Prompt caching](https://developers.openai.com/api/docs/guides/prompt-caching) 说明缓存按前缀复用，缓存输入最高可减免 95%；同一 session 复用上下文可保留共享前缀，但维持 session 并不保证命中。文档还明确：compaction 会用压缩后的上下文替换较早对话，**从第一个被改动的 token 起就无法再复用前缀**。
- [Anthropic: Prompt caching](https://platform.claude.com/docs/en/build-with-claude/prompt-caching) 的核心也是前缀哈希：哈希是累积的，改动断点之前或断点处的任一 block，下一次请求就会得到不同的哈希；缓存读取显著低于基础输入价、写入有溢价，默认 5 分钟 TTL，可选 1 小时。它从机制上说明为什么稳定的系统提示、工具定义和早期历史有利于缓存，而压缩/改写历史会切断复用。
- [OpenAI: Shell + Skills + Compaction](https://developers.openai.com/blog/skills-shell-tips)（长时任务建议）强调从开始就规划连续性：稳定时复用同一 container、用 `previous_response_id` 延续同一 thread、把压缩当作默认长程机制而非紧急兜底；并把磁盘上的产物作为交接边界（工具写盘、模型基于盘上内容推理、开发者从盘上取回）。
- [Claude Code: Context window](https://code.claude.com/docs/en/context-window) 给出多种操作：继续、`/rewind` 后“Summarize from here/up to here”、带重点的 `/compact`、任务间 `/clear`、把大读取委托给子代理、设置自动压缩窗口。文档直言旧对话会挤占下一步需要的文件并让每条消息继续花 token；[子代理文档](https://code.claude.com/docs/en/sub-agents) 说明子代理在独立上下文工作并只返回摘要，其描述也占上下文（总描述超过 15,000 token 会警告）。
- [DeepSeek: Context Caching](https://api-docs.deepseek.com/guides/kv_cache) 说明其磁盘缓存按完整前缀命中：只有完整匹配某个 cache prefix unit 才能命中，长输入/输出的前缀会按固定 token 间隔持久化。DSH 当前默认模型使用这一机制，所以“同链同会话”的缓存收益与“新会话冷启动”的代价都应被量化。

**对本项目的含义：** 现有“DSH 自动交接 + DSH 默认压缩兜底”的方向与主流一致，但**压缩是改写前缀的操作**，新会话也会丢掉旧前缀；需要按任务边界选择操作，而不是只在到达阈值时做二元选择。OpenAI 把压缩作为默认长程机制，而本项目的策略偏向提前新开会话；两种路线的质量/成本差异尚未对照，不能预设哪边更优。

### 2.3 多 Agent、交接与失败证据

- [Anthropic: How we built our multi-agent research system](https://www.anthropic.com/engineering/multi-agent-research-system)：多 Agent 研究系统用约 **4 倍于聊天**的 token，多 Agent 系统约 **15 倍**；适合大量并行、超出单一上下文、工具繁多的任务；**需要所有 Agent 共享同一上下文或依赖很多的任务不适合**，多数 coding 任务真正可并行的部分比研究少。文中还提到 token 使用量解释了 BrowseComp 评测 80% 的方差，并强调 eval 的重要性。
- [Cognition: Don't Build Multi-Agents](https://cognition.com/blog/dont-build-multi-agents)（2025-06-12）提出两条原则：**共享上下文与完整 agent trace，而不是只共享单条消息**；**动作携带隐含决策，冲突决策带来坏结果**。它建议默认采用单线程线性 Agent；子代理适合只读、隔离的调查，不适合在互不共享上下文时拆写同一任务。
- [MAST: Why Do Multi-Agent LLM Systems Fail?](https://arxiv.org/abs/2503.13657)（NeurIPS 2025）：分析 7 个框架的 1,600+ 条轨迹，得到 14 种失败模式（kappa=0.88），分为系统设计、代理间错位、任务验证三类。它说明多 Agent 的失败不只来自模型，规格、协作和验证本身都是失败源。
- [Agentless](https://arxiv.org/abs/2407.01489)：简单的“定位 → 修复 → 验证”三阶段在 SWE-bench Lite 达 32.00%（96/300），成本约 $0.70，优于当时不少复杂开源 Agent。它支持“简单固定流水线 + 外部验证”有时优于复杂自治编排。

**对本项目的含义：** 目前的“单写者 + 只读并行检索/复核 + 独立审查”与上述证据方向一致；并行限制在只读，避免 Cognition 所说的无共享上下文并行写入。但“三端/三个模型”本身没有证据优势，模型多样性可能减少自偏好，也可能增加翻译、协调、token 成本；若保留，应按指标验证，不能当作宣传或硬性架构目标。

### 2.4 需求契约、验收与开源工作流

- [GitHub Spec Kit](https://github.com/github/spec-kit)（MIT，2026-12 活跃）：Spec-Driven Development 的流程是 constitution → specify → plan → tasks → implement → converge；另有 idea assessment（go / clarify / stop 与 `decision.md`），并明确把 assessment 的 handoff summary 交给 `/speckit-specify`。核心启发是**先明确 what/why 与可验证结果，再进入如何实现**，阶段间用显式摘要交接。
- [grow-loop](https://github.com/Trunks820/grow-loop) 0.9.0（MIT，2026-12 活跃）：支持 Codex、Claude Code、DeepSeek Harness。每个包开工前必须有 `goal`、至少一个范围文件、至少一条 `acceptance_criteria`，从 grow-me 导入的包还要 `risk` 与 `tags`；缺失时返回 `NEEDS_FILL` 不开工；依赖可指向清单后面的包，`next` 给出 `BLOCKED_DEPENDENCY` 诊断；**同包返修默认续用执行者会话，收尾复审用独立审查者会话，换包、换执行实例或换模型时重新开始**；支持 `--handoff` 导入交接包。
- [Beads](https://github.com/gastownhall/beads) 1.4.1（MIT，README 更新至 2026-12-30）：定位为 coding agent 的持久结构化记忆，基于 Dolt 的依赖图 issue 存储；`bd ready`、claim、close、hash ID、消息、图链接，并有**Compaction（语义记忆衰减，摘要旧关闭任务以节省上下文）**与 `bd dolt push/pull` 分布式同步。
- [Archon](https://github.com/coleam00/Archon)（MIT，2026-12 活跃）：YAML workflow 工厂，带队列、运行状态、审批 wait/attention、`fresh_context` 循环、持久化 session、worktree、事件日志与缓存读写用量统计；运行 Claude Code、Codex、Pi。它把流程写成显式工作流并由引擎持久运行。
- [OpenAI Agents SDK](https://github.com/openai/openai-agents-python/blob/main/docs/handoffs.md) 的 handoff 是模型可调用的工具，用于把控制权交给另一个 Agent；`input_type` 只适合放模型生成的少量元数据（reason、language、priority、summary），文档明确不用于应用状态/依赖；这不等于跨会话长期上下文交接。
- [A2A (Agent2Agent) 协议](https://a2a-protocol.org/latest/topics/what-is-a2a/)（Apache-2.0）：跨厂商/框架的 Agent 互操作协议，强调 Agent 保持不透明、通过任务/产物通信；它不共享内部上下文，也不替代本项目的交接文档。
- [LangGraph interrupts](https://docs.langchain.com/oss/javascript/langgraph/interrupts) 用 checkpointer 持久化图状态，支持中断后恢复；[Temporal](https://github.com/temporalio/temporal) 等 durable execution 也采用持久工作流/重放。可借鉴“状态先持久化、可恢复、幂等”的机制，但无需为本项目引入新运行时。

**更新后的选型判断：** 相比 2026-12-29 的调研，Beads 已把“持久记忆 + 依赖图 + 语义衰减”组合得更完整，Archon 增加了 `fresh_context` 与运行用量统计，grow-loop 0.9.0 明确了同包会话复用/换包重开与交接包导入。它们仍没有同时覆盖“从现有队列/台账自动串相邻链、同链同会话、DSH goal 迁移、单写者/PR 门禁”。继续保留薄层，但应借鉴：**显式任务契约（DoR/DoD）、持久运行状态与幂等恢复、fresh context 边界、按运行统计 token/cache、结项记忆衰减**。不直接引入第二套任务库/运行器。

### 2.5 交接实现与上游维护

- 本地 Session Handoff fork 为 `0.12.4-miku.1`（上游 commit `a31a19d`），补了 goal 迁移、工具写入屏障与链标题。
- 上游 `BlueOcean3214/dsh-handoff-session` 已到 **0.12.6**（2026-12-29）；相对 `a31a19d` 多 2 个提交：`c54762e`（面板阈值同步、DSH 样式紧凑化）与 `1bb6598`（release 0.12.6）。本地 fork 未包含这些提交，也没有自动继承机制。
- 上游 README 已说明：上下文/轮次/步数/token 阈值、冷缓存加码、`/handoff`、子代理迁移、可检索转录；但上游仍不处理 DSH goal。本地新增的 goal 迁移/guard/title 仍需在每次 DSH 升级或 rebase 后重测。
- 仍存在的实现边界：交接由模型按提示主动调用，不是宿主强制 pre-step 拦截；`completed`/guard 是进程内状态；prompt 已接受但目标 id 未落盘或新 goal 未创建时崩溃会留下半成品；子代理只收到中断请求，guard 不覆盖子代理会话。现有 `auto-handoff.md` 已列出，本轮不重复。

### 2.6 本机样本（探索性，非受控对照）

**样本 A：DSH 真实交接（2026-12-29 02:37 Asia/Shanghai，`session-c6978ccc…` → `session-17fc4ca4…`）。** 按 DSH 日志的 `usage` 字段（`totalTokens = inputTokens + cacheReadTokens + cacheWriteTokens + outputTokens`；窗口 1,048,576 按 `totalTokens/window` 口径）：

| 位置 | totalTokens | 占窗口 | inputTokens | cacheReadTokens | cacheRead 占 input+cache | outputTokens |
|---|---:|---:|---:|---:|---:|---:|
| 交接调用所在步（turn 10 step 174） | 846,555 | 80.7% | 1,131 | 840,832 | 99.87% | 4,592 |
| 新会话第 1 步（turn 1 step 1） | 18,857 | 1.8% | 18,534 | 128 | 0.69% | 195 |
| 新会话第 2 步 | 27,802 | 2.7% | 8,587 | 18,816 | 68.66% | 399 |
| 新会话第 3 步 | 28,726 | 2.7% | 557 | 27,776 | 98.03% | 393 |

说明：这是一次真实交接，不是对照实验；它显示交接后上下文从 846,555 降到 18,857（约降为原来的 2.2%），首步缓存命中仅 0.69%，第 3 步即回升到 98.03%。样本只能说明“冷启动代价集中在前 1–3 步”这一现象，不能单独用来证明交接比压缩更快或更省。

**样本 B：Codex 开发线程 `01a2c6c8-d87b-7922-bfb6-14b4bc97e5b5`（2026-12-30 19:49–20:59 快照，4 轮；后续仍在运行）。** 按 20:59:04 快照读取 rollout JSONL 得到的原始读数：

- 截至 20:59:04 快照的上下文占用 `244,217 / 258,400 = 94.5%`，窗口剩余 5.5%；该快照前 `compaction` 事件 0 次。
- 复核时再次只读读取（21:18:07）：快照后 63 秒（21:00:32）出现 1 次 `compacted`；压缩后读数 `31,693`（12.3%），下一步 `23,689`（9.2%），到 21:18:07 又回升到 `75,301`（29.1%）；全线程累计变为 `50,768,325` token。自动压缩确实在接近上限后触发，且上下文在压缩后重新增长。
- 全线程累计 `45,646,079` token：输入 45,592,071、其中缓存输入 45,251,460（**累计 cache 命中 99.25%**）、输出 54,008（含 reasoning 3,439）。
- 按 `o200k` 分词估算并按权威总量缩放：工具相关约 **90.6%**（工具调用与输出 86.0%，工具定义 4.6%），其中**工具输出 67.7%**、工具调用参数 18.3%；系统+开发者指令 4.8%，可见用户/助手消息 1.4%，推理 1.4%，图片 1.7%。

说明：该线程在 20:59 快照时尚未压缩，63 秒后自动压缩触发；它无法说明“继续 vs 交接”的对照效果，但说明了两点：**高缓存命中不等于上下文健康**（99.25% 命中仍到 94.5% 占用并触发自动压缩），以及**工具输出是主要占用来源**（约 68%）。构成比例是估算，存在 1–2 个百分点误差；不同客户端/任务的缓存口径也不能直接比较。


## 3. 结论与设计原则

1. **保留薄层与既有治理。** 继续使用 `chain.ps1`、DSH goal、Session Handoff 适配、单写者、worktree、PR、独立复核和检查；不把 Archon/Beads/Temporal 等作为主运行器。外部项目适合当“机制参考”，不是“第二事实源”。
2. **链是工作包编排，不是严格依赖图。** 相邻相似度只能生成会话分组建议；弱边、跨领域边和无法解释的边应降级/人工确认。把硬依赖（明确前置、阻塞、完成证据）与软相关（标签、余弦）分开呈现。
3. **需求质量优先于自动化。** 每个需求在开工前应有目标、范围、验收、风险、证据/依赖和 owner；Agent 验收不能替代用户原话、截图、真实样本和高风险人工确认。
4. **按边界选择上下文操作。** 能继续且前缀稳定就继续；大内容用只读子代理或落盘隔离；接近上限先治理工具输出；压缩作最后兜底；无关任务新开会话。避免只因“到 60%”就频繁切换。
5. **交接 = 写产物 + 校验 + 切换 + 可恢复。** 交接文档应引用文件/提交/PR/命令和证据，保留否定约束与未决问题；目标 id、goal 状态、执行者/设备、queued prompt 应可对账，失败可重试且不重复写。
6. **缓存与上下文分开看。** 报告 input、cache read、output、cache hit、context 占比、工具输出占比、交接/压缩次数；不能以累计 cache 命中率掩盖上下文占用或 context rot，也不能忽略压缩/交接对前缀的破坏。
7. **多 Agent 只做只读并行与独立验证。** 并行改码不在本轮或后续授权范围；跨模型审查的增益需用有效发现/误报/成本验证，不能把“三端”当目标。
8. **先度量，再调阈值。** 当前软/硬阈值、冷缓存加码、60%/85% 交接点都没有针对本项目的对照数据；任何自动行为调整须先有基线、口径和验证。

## 4. 优化清单（候选，未实施）

优先顺序建议：C1 → C2 → C3 → C5 → C6 → C4 → C7 → C8 → C9 → C10 → C11。先做度量与契约，再按数据改自动行为；每个 C 独立小 PR、独立复核，不夹带产品需求。

| ID | 阶段 | 候选优化 | 为什么/依据 | 验收或验证 |
|---|---|---|---|---|
| C1 | 1 | 为需求链定义开工/收尾契约（DoR/DoD）：目标、范围、验收标准、风险、依赖、owner、证据/停止点；缺失时在 `chain.ps1` 计划/`next` 中警告或阻塞，并在台账保持证据 | grow-loop 0.9.0 缺字段返回 `NEEDS_FILL`；Spec Kit 先 specify/plan/tasks；旧会话指出规格/验收是主要风险 | 隔离用例覆盖缺字段/弱验收/高风险人工门；计划输出能说明每个 REQ 的契约完整度；不改队列顺序自动判定 |
| C2 | 1 | 记录每任务的上下文/缓存/交接度量：input、cache read/write、output、context 峰值/末值、工具输出占比、压缩/交接次数、耗时、一次通过率、返工、人工介入；本机忽略区保存，台账只记汇总 | 旧会话“缓存收益尚未量化”；本机两样本说明缺少统一口径；Archon/grow-loop 已有用量/证据统计 | 对一个真实需求或一个链采集完整数据；定义与 DSH/Codex 日志一致的口径；无需人工读原始日志 |
| C3 | 1 | 做 A/B 对照：A=强单 Agent+单写者+自动测试+人工/独立复核，B=当前多端链；预注册指标与样本，同模型/预算/任务类别，先跑探索性样本 | 旧会话结论：当前流程是工程假设；未对照前不能宣称提速/命中率 | 有预注册方案、原始记录与结论；若 B 无稳定优势，记录保留 A 的哪些部分 |
| C4 | 2 | 交接清单 v2：JSON/结构化清单（目标、范围、决定/否定约束、变更文件、base/head/PR、测试与证据、未决问题、风险、下一步、验收）；先写并校验、再切换；失败恢复与幂等；评估 rebase 上游 0.12.6 | grow-loop / Spec Kit 的阶段 handoff summary；LangGraph/Archon 持久状态；本地 fork 落后上游 2 提交；旧会话提醒摘要会丢隐含决策 | 离线自测覆盖缺失字段、写入失败、重复交接、崩溃恢复；一次实机交接能回读校验并通过；上游 0.12.6 的差异有单独评估记录 |
| C5 | 2 | 工具输出预算与隔离：单次输出上限/截断并落盘、摘要、优先范围读取/RAG、只读子代理；记录工具输出占比 | 本机 Codex 样本工具相关约 90.6%、输出约 67.7%；Claude Code 子代理与 Anthropic 子代理摘要；12-Factor 小 Agent | 对比开启前后上下文峰值、工具输出占比、返工/漏读；截断内容可从产物定位；不丢失关键失败证据 |
| C6 | 2 | 链边审计：`plan` 显示每条边的类型、证据、分数、阈值和人工覆盖；弱边（如 0.116）默认降级为“建议不同会话/需确认”；硬依赖单独标注 | 旧会话 0.116 弱边案例；chain.md 自述启发式；Cognition 的共享上下文/隐含决策 | 用现有队列回放能标出弱边；手工 pin/override 有记录；测试覆盖边界/不误改队列 |
| C7 | 2 | 完成证据对账：合并前检查 GitHub PR 状态/已审 head/base、CI、独立复核、队列移除；`confirm` 记录依据与人工确认并可审计/撤销；任务离开队列不单独视为完成 | 旧会话指出自动验收/自动合并是治理选择；chain.md 完成对账只看队列移除 | 模拟队列先移除但未合并/检查失败不会误推进；对账日志列出各项证据；不改变人工确认边界 |
| C8 | 2 | 上下文操作策略与阈值评估：区分继续/压缩/清理/子代理/交接；按数据调软/硬阈值与冷缓存加码；token 与百分比分列；各客户端窗口不同 | OpenAI/Anthropic 文档显示压缩与交接均影响前缀；本机样本显示 cache 高也可能接近满；DSH 1M 与 Codex 258k 窗口不同 | 对照数据支持阈值改动；至少覆盖不同窗口/缓存命中/任务长度；不改模型或工具来刷指标 |
| C9 | 3 | 结项知识沉淀：把已关闭需求的决策/接口/验收写入对应文档与台账，不保留长对话进 RAG；借鉴 Beads 的语义记忆衰减，但保持文档/台账为单一事实源 | Beads 1.4.1 的 Compaction/记忆衰减；context-cache 的项目知识层；旧会话指出摘要可能丢隐含决策 | 结项后更新文档可被下一个会话读取；RAG 不索引原始长日志；抽样能解答“当时为什么这样做” |
| C10 | 3 | 本地 fork 维护：单独评估 rebase 上游 0.12.6（2 提交），保留 goal 迁移/guard/title；维护差异清单与升级后自测/实机清单 | 上游 0.12.6 已发布；本地 fork 为 0.12.4-miku.1；auto-handoff 声明不自动继承上游 | rebase 或升级后跑全部自测与一次实机交接；记录基线/差异/回退 |
| C11 | 3 | 会话/任务租约评估：本机记录当前 REQ、owner、设备、session、心跳与浏览器/进程状态，防重复自动续跑或交接竞态；先评估成本再决定是否实现 | 交接崩溃窗口/子代理 guard 边界；单写者是核心约束 | 模拟双启动/崩溃/恢复不会同时有两个写入者；未确认状态时阻塞而非自动清理 |

**不建议做：** 引入第二套任务库/外部运行器作为主状态源；并行改码；自动改范围/队列顺序/主控；放宽已审 head/CI/独立复核；为“三端”增加模型轮换；把 Agent 验收当最终验收；没有数据就宣称提速/提高命中率；自动继承上游插件升级；把原始会话日志/转录纳入 Git 或 RAG。

## 5. 度量与对照实验（建议）

**对照设计（沿用旧会话建议）：** A = 强单 Agent + 单写者 + 自动测试 + 人工/独立复核；B = 当前“需求整理 → 验收 → 按链开发”多端流程。尽量选择同类型、相近规模的需求（先覆盖 bugfix 与 feature 各至少 3 个，结果仅作方向性判断），同模型/预算/工程基线；实验期间不中途改阈值或工作流；双方都用相同验收标准与证据要求。

**预注册指标（至少）：**

- 交付：需求返工率、验收一次通过率、逃逸缺陷率、人工介入次数、端到端周期、每个被接受变更的 token 成本（分 input/cache/output）
- 上下文：context 峰值与末值、压缩次数、交接次数、冷启动 token、缓存命中率、工具输出占比、交接后首次有效动作耗时
- 交接质量：交接信息丢失/误读次数、重复探索/重复工作、任务恢复成功率
- 评审质量：有效发现数、误报数、独立复核介入轮次

**判定：** 若 B 在返工、一次通过、周期、成本或交接质量上没有稳定优于 A，保留 A 的简单部分并把 B 中确实有增益的机制逐项保留（例如只读复核、独立验收证据）；任何“提速/省 token/提高命中率”的声明必须附数据与口径，否则只写“未量化”。

**本轮仅文档的验证：** `git diff --check`；标题/链接自检；REQ-040 与台账引用一致；不运行产品代码。后续 C 项按各自测试与独立只读复核执行。

## 6. 来源

- [Anthropic: Effective context engineering for AI agents](https://www.anthropic.com/research/effective-context-engineering-for-ai-agents)（2025-09-29）
- [Chroma: Context Rot](https://www.trychroma.com/research/context-rot)（2025-07-14）
- [LangChain: Context Engineering](https://www.langchain.com/blog/context-engineering-for-agents)
- [HumanLayer: 12-Factor Agents](https://github.com/humanlayer/12-factor-agents)（Factor 3、Factor 10）
- [OpenAI: Using GPT-5.3-Codex](https://developers.openai.com/api/docs/guides/latest-model/gpt-5.3-codex)
- [OpenAI: Compaction](https://developers.openai.com/api/docs/guides/compaction)
- [OpenAI: Prompt caching](https://developers.openai.com/api/docs/guides/prompt-caching)
- [OpenAI: Shell + Skills + Compaction](https://developers.openai.com/blog/skills-shell-tips)
- [Claude Code: Context window](https://code.claude.com/docs/en/context-window) 与 [Create custom subagents](https://code.claude.com/docs/en/sub-agents)
- [Anthropic: How we built our multi-agent research system](https://www.anthropic.com/engineering/multi-agent-research-system)
- [Cognition: Don't Build Multi-Agents](https://cognition.com/blog/dont-build-multi-agents)（2025-06-12）
- [Why Do Multi-Agent LLM Systems Fail? (MAST)](https://arxiv.org/abs/2503.13657)（NeurIPS 2025）
- [Agentless](https://arxiv.org/abs/2407.01489)
- [GitHub Spec Kit](https://github.com/github/spec-kit)（MIT）
- [grow-loop](https://github.com/Trunks820/grow-loop) 0.9.0（MIT）
- [Beads](https://github.com/gastownhall/beads) 1.4.1（MIT）
- [Archon](https://github.com/coleam00/Archon)（MIT）
- [dsh-handoff-session](https://github.com/BlueOcean3214/dsh-handoff-session)（本地 fork `0.12.4-miku.1`；上游 `0.12.6`，2026-12-29）
- [A2A Protocol: What is A2A?](https://a2a-protocol.org/latest/topics/what-is-a2a/)（Apache-2.0）
- [OpenAI Agents SDK: Handoffs](https://github.com/openai/openai-agents-python/blob/main/docs/handoffs.md)（MIT）
- [LangGraph interrupts](https://docs.langchain.com/oss/javascript/langgraph/interrupts)、[Temporal](https://github.com/temporalio/temporal)（MIT）
- [DeepSeek API: Context Caching](https://api-docs.deepseek.com/guides/kv_cache)
- [Anthropic: Prompt caching](https://platform.claude.com/docs/en/build-with-claude/prompt-caching)
- 本机旧会话与样本：DSH `session-43bbf077…`、`session-49924e4a…`、`session-c6978ccc…`、`session-17fc4ca4…`；Codex rollout `01a2c6c8…`（只读核对，未提交原始日志）。

## 7. 本机证据与限制

- 本文件外链只用于机制核对，不代表已安装或集成这些项目；没有复制第三方代码，没有新增运行依赖。
- DSH 交接样本与 Codex 上下文样本来自本机真实会话，但任务、模型、客户端、统计口径不同，属于**探索性样本**，不能当作因果对照或阈值依据。
- 旧会话的调研结论原本保存在本机 DSH 日志中；本文件只转述与指标相关内容，未复制完整对话或原始转录。
- 本轮未运行 `chain-test.ps1`、插件自测、产品构建或实机；仅做文档与需求更新。后续实施 C 项时再按其验证方案执行。
