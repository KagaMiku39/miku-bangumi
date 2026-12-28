# 先获取新需求

一次触发只做一项。日常只用一个固定 medium 的新会话，完成需求核对、开发、测试、复查与台账更新。没有常驻需求会话或备用 high 会话。旧 00–07、双机并行、跨机强制审阅与夜间触发全部停用。

上下文/缓存：开工前用 `relay/check.ps1` 确认 `ambient-suggestions-enabled=false`；不装第三方缓存/上下文插件或 hooks；固定模型/medium、不在会话中切档或增删插件；每项新会话、不续旧大线程；长输出先落盘/限读，不事后裁剪旧工具输出；详见 [context-cache.md](relay/context-cache.md)。

排期先按 [Bug 优先级](../AGENTS.md) 核对数据安全、下载和正常使用故障。执行仍以合入队列为准，发现紧急问题按规则止损和调序。

1. 按 [AGENTS](../AGENTS.md) 同步并核对主控。先读 [接力手册](relay/README.md) 的预检段，查 GitHub 全部开放 PR 和 [队列](relay/queue.json)。确认旧写入者已停，读 [routing.json](relay/routing.json)，按[入口](relay/pilot.md)运行 `.team/relay/check.ps1 -Agent <本人>`。非 owner 报目标 App 即停，禁止跳项。
2. 优先恢复唯一在途项（PR 描述含 MIKU-RELAY-V3）。否则按队列逐个查询 GitHub，已合并残留只按手册补收尾并停。已关闭未合并、无法核实、在途与队首不符、多个在途或意外分支均停下核对。无剩余项就报告空队列。禁止按编号、旧优先级或上次聊天猜测。
3. 只读 [台账](requirements.md) 对应节和相关代码。限定文件、接口、依赖、验收。高风险先写短 spec。第一遍实现并测试，第二遍在同一会话按实际失败、边界与 diff 复核。两遍都不切档。确有阻塞时按[串行交接条件](relay/README.md#推理强度与串行交接)停止并记录。 Codex 负责的风险改动按 [DSH 只读审查](relay/review.md) 提供固定版本材料，技术复验由 Codex 完成。
4. 按手册提交或记录阻塞，完成、阻塞、限流均停止。50% 准备接力，60% 完成当前原子操作就交接。读数不可用时按安全提交点提前交接。下一项等用户另开新会话触发。
