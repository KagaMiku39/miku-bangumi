# REQ-037 接线与验收

仅供夜间守护 owner 接入。当前为库和模拟验收，未部署。未接入的旧守护只会在额度窗口轮换。不要另起第二个守护。

## 事件顺序

1. 从当前授权构造 Session。root 为规范仓库，lane 为完整分支名，cycle 沿用守护的 cycle_from_rate。仅适配已核实项目根为规范仓库及 D:\agent\ai、工作树为对应固定 lane 的夜间任务。sandbox 传原 turn 的 SandboxPolicy，approval 传原审批策略。禁止从提示词推断权限。Facts 各字段仅填审核过的短事实，禁止传日志、对话、密钥。每 lane 一个 Bridge，进程锁随实例保持。不得用另一线程覆盖已有状态。
2. 用 NightHost(supervisor_module, client, freeze_and_verify=..., focus_and_verify=...) 复用现有实验协议连接。RPC 读线程把通知交给 host.receive(event)，同时按收包时间 time.time() 转入单独的串行队列。读线程不可同步等待 RPC。新回合先 begin_turn(turn_id, verified_model)，再 notify(event, received_at, estimated=...)。丢弃重放、过期以及来源未核实的样本。模型改变先令 begin_turn(None, None) 失效并人工核对配置。reading() 为 None 时显示未知，估算只展示。累计消耗与 read_rate 独立展示。
3. 串行调度器在每项副作用开始前调用 authorize(thread_id)，包括派单、命令、测试、Git 和文件工具。拒绝即停止。已有操作完成后用 checkpoint(host, facts, progressed=真实进展) 保存结果。freeze_and_verify 必须确认当前基线/分支/主控与权限、旧线程无在途操作且执行层持续拒绝其所有写入，复核回合也只能读。focus_and_verify 必须唯一确认目标焦点。缺少任一能力返回 False。仅转发通知或发提示词无法拦截独立客户端和直接执行工具。
4. 同一窗口内成功返回新 Session，立即替换守护登记，继续处理排队的通知。新线程首个样本已达线或没有实际进展时停止连建。失败检查 state、summary 和本地 JSON。重启用已核实的原 Session 恢复，handed_off 先复核远端再 adopt()。blocked 或跨窗口身份不符需人工核对已有线程和唯一写入者，禁止清状态重试。旧 Markdown 保留。RAG 用任务名和 REQ 回查，未命中保留待同步。

## 证据与局限

- 运行 `python -B -X utf8 -m unittest discover -s .team/workbench/tools -p test_context_bridge.py`。临时目录仅用于隔离测试。
- 依据 [App Server 协议](https://developers.openai.com/codex/app-server/)、[Codex 线程用量快照](https://github.com/openai/codex/blob/main/codex-rs/core/src/codex_thread.rs) 和 [恢复测试](https://github.com/openai/codex/blob/main/codex-rs/app-server/tests/suite/v2/thread_resume.rs) 区分 last、累计和重放。对照 [codex-acp](https://github.com/zed-industries/codex-acp) 的客户端桥接方式，沿用仓库已有 RPC，避免新增代理进程。无第三方代码复制。
- 本机 generate-ts --experimental 核对了 projectId、runtimeWorkspaceRoots、tokenUsage、turn/start 等字段。未找到可证明桌面焦点的 RPC。真实冻结、焦点、同窗口启动和 RAG 命中须由 owner 接线后独立验收。
