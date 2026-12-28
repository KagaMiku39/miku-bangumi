# miku-bangumi 本地适配说明

本目录是 [BlueOcean3214/dsh-handoff-session](https://github.com/BlueOcean3214/dsh-handoff-session) `0.12.4`（上游 commit `a31a19dcbab76b03ee81115616ac9426f295ade2`）的本地 fork，上游许可证为 MIT（见同目录 `LICENSE`）。本地版本号为 `0.12.4-miku.1`，由 DSH 桌面 profile 从本仓库路径以本地 bundle 安装，不从 npm 自动更新。

## 为什么需要适配

上游在上下文/轮次/步数达到阈值或手动 `/handoff` 时，写交接文档和转录、创建同工作目录的新 Session、把续接提示排入新 Session，并让旧 turn 收尾；面板可自动跳到新会话。它不处理 [DSH goal](https://github.com/deepseek-ai/deepseek-harness)：

- 旧 Session 的 goal 仍是 active/armed，`dsh-goal-round-driver` 会在旧 turn 结束后继续排队下一轮，与已运行的新 Session 形成两个自动写者。
- 新 Session 的续接消息由 `sessionController.prompt` 写入（`user-rpc`，不是直接人类消息），不能靠新会话自己调用 `create_goal` 取得授权，因此新会话没有自动续跑能力。

本地适配不改变上游的上下文阈值、冷缓存加码、交接文档格式、转录、子智能体迁移、模型/模式继承和自动跳转，只补上 goal 生命周期、交接写入屏障与链边界标题。

## 改动

1. **Goal 迁移**：`prepareGoalHandoff` 在旧 goal 为 `active` + `armed` 时，先在新 Session 续接提示入队前调用 `GoalService.block`，把旧 goal 持久记为 `blocked`、`code: "handed-off"`，并解除自动续跑；随后在新 Session 的 Agent 上调用 `GoalService.create`，复制旧 goal 的 `objective` 与 `maxGoalRounds`，新 goal 立即 active + armed。新会话先处理交接续接提示，空闲后由 `dsh-goal-round-driver` 继续 goal 轮次。旧 goal 只被阻断，不会被删除；新 goal 的轮次计数从 0 开始，每个会话保留同一轮次上限。
2. **失败闭环与重试**：旧 goal 只在可创建设置新 goal 的前提下先行阻断。若新 Session 续接提示被拒，不把目标 Session id 写入交接文档，并调用 `GoalService.resume` 恢复旧 goal；重试创建新目标，不会把失败留下的空 Session 当成“已交接”。若新 goal 创建失败，旧 goal 保持 blocked 并返回警告，不重新激活旧 goal（避免双自动写者）；续接提示会要求新会话先 `get_goal` 确认 active+armed，否则停止报告。没有 goal 服务、没有 goal，或旧 goal 为 paused/disarmed 时，不改动 goal。
3. **写入屏障与幂等校验**：用 `ctx.tools.guard` 在旧会话处于“交接进行中、交接已完成、或 goal 已 handed-off”时拒绝其后续工具调用；`session_handoff` 显式声明 `isConcurrencySafe() => false`，DSH 把未声明并发的工具按 exclusive 调度，同批其他工具不会在它运行中并发，交接后会被 guard 拒绝。若在 PTC/`run_code` 内嵌套调用则无串行保证，因此要求直接、单独调用。旧会话当前 turn 仍会收尾并写会话日志/最终回复。`reused` 前校验旧 goal 不是 active+armed、目标 Session 确有 replacement goal；不完整则报错而不是返回“已完成”。
4. **链边界显式标题**：`session_handoff` 新增可选 `title` 参数；传入时作为新 Session 标题（重名时自动追加 `（续 N）`；长度超过 DSH 标题上限时会截断，当前测试链标题均未超限），不传时沿用上游的“原标题 + 续 N”规则。`/handoff` 命令不受影响。
5. **策略与工具说明**：在项目规则要求换链新会话时，即使压力低也可调用 `session_handoff`；工具说明与策略同时说明 goal 迁移。压力阈值与冷缓存算法未改。

## 使用

- 自动：在 goal 驱动的会话中按 `<session-pressure>` 的 `recommended`/`urgent` 指示，在安全节点调用 `session_handoff`，填好 `goal`、`summary`、`completed`、`remaining`、`decisions`、`files`、`verification`、`nextPrompt`。若跨需求链，额外传 `title`（取 `.team/relay/chain.ps1` 返回的下一链标题）。
- 手动：`/handoff` 或面板“现在交接”；不会自动指定新标题。
- 交接文档与转录默认写到会话 cwd 的 `.dsh/handoffs/`。该目录由仓库 `.gitignore` 忽略，不入 Git、不自动索引到 RAG；需要细节时在新会话中按路径读取/grep 转录。

## 验证

在包含完整上游文件的目录执行：

```powershell
node --check index.js
node --check client.js
node selftest.mjs          # 上游全量，加 title/goal 迁移集成断言
node goal-selftest.mjs     # 目标阻断、创建、回滚、跳过与失败边界
node client-selftest.mjs
```

本工作树中四项均通过。真实 DSH 0.4.0-rc.1 安装与自动交接验证结果在仓库 `.team/relay/auto-handoff.md` 记录。

2026-12-29 实机：PR #53（head `1749970`）合入 main `fe091fe` 后，桌面 profile 以本地 link bundle 装载本插件（`dsh.profile.bundles` 含 `dsh-handoff-session`，`node_modules` 为指向本目录的 Junction）；首次安装的 package 步骤正常登记 link，但 Host 激活失败（`application: failed`），因本地 link 安装未把 `@deepseek-ai/schemastery` 装进本目录；在本目录 `npm ci` 安装后 `set_plugin` 返回 `application: applied`。首个真实交接由来源会话在约 80% 压力节点以单独 `session_handoff` 调用完成：旧 goal 变为 `blocked`（`blockedReason.code=handed-off`），新会话以链标题“米库追番｜开发 REQ-010 · 下载”创建并获得 `active+armed` 的同目标、同轮次上限（100）goal；新会话首步 `get_goal` 确认并继续 REQ-010。实机中旧会话在交接后没有任何后续 `tool/call`（只有该交接调用自身的返回与收尾事件），guard 拒绝路径与失败回退分支仍只有离线自测覆盖。完整证据（session id、seq、时间戳、文件大小）见 `.team/relay/auto-handoff.md` 的“实机验证记录（2026-12-29）”与 `.team/requirements.md`。

## 已知限制

- 自动交接仍是**模型按压力/规则提示调用工具**，不是宿主在阈值处强制切换；模型未调用时 DSH 的 90% 自动压缩仍可能发生。上游未提供强制的 pre-step 拦截。
- 旧会话的写入边界：交接开始后 guarded 工具调用会被拒绝，旧 goal 被 blocked；但交接所在 turn 的收尾、会话日志和最终回复仍会写入，且插件不等待旧 Agent 物理 idle 再唤醒新会话。直接 root 工具调用由 DSH 按 exclusive 串行化，但 PTC/run_code 嵌套不在保证内，因此必须把 `session_handoff` 作为单独工具调用。guard 依赖内存状态和 goal blocked；插件重载或用户手动恢复旧 goal 后可能失效，旧会话不是严格只读会话。
- 新 goal 复制旧 goal 的 objective，但轮次计数重置；如果新会话仍失败，旧 goal 保持 blocked，需人工恢复或重新触发。
- 崩溃/竞态窗口：续接提示已被接受但目标 id 尚未落盘或新 goal 尚未创建时进程崩溃，可能留下有提示但无 goal 的目标会话；重试前先确认没有第二个运行中的会话。`completed` guard 是进程内状态，手工恢复旧 goal 后同进程旧会话工具仍被拒绝，需重载/重启并确认新会话已停才可能解除；子智能体只收到上游中断请求，守卫按 Session 隔离不覆盖其自身会话，因此不是严格多写者屏障。
- 交接文档/转录在本地忽略目录，不进入 RAG；上游 UI 的模型/模式/阈值设置仍可用于本 fork。
- 本 fork 仅适配 DSH 0.4.0-rc.1 的已检查服务；DSH 升级后须重跑自测和真实安装验证，不能自动继承上游更新。
