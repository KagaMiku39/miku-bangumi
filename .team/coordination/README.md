# 双机 GitHub 协同检查点与终止信号

用途：当同一条用户指令/协同需求同时交给 pc-a 与 pc-b 时，用一个版本控制的检查点确认双方都已拉取、处理并完成；不依赖聊天转发，也不使用本机未同步的 `.team/handoff`。

## 目录与文件

- 检查点目录：`.team/coordination/checkpoints/<YYYYMMDD-HHMM-slug>/`
- `request.md`：由一个设备写入并 PR 合入，说明 `message_id`、用户指令摘要、双方要做什么、验收标准；不得包含凭据、令牌、私人日志或用户数据。
- `pc-a.md` / `pc-b.md`：**每台设备只写自己的文件**，不编辑对方文件。分文件写入避免同文件冲突（对应“每条认领独立文件、不要所有人改同一列表”的实践）。

## 每个设备文件的格式

```yaml
message_id: 20261228-final-sync
device: pc-a
agent: pc-a DSH / A-OPS
status: TERMINATED            # IN_PROGRESS → TERMINATED（本设备已处理完这条指令）
started_at: 2026-12-28 01:12 +08:00
finished_at: 2026-12-28 01:16 +08:00
main_commit: <本设备处理完成时的 main commit>
pr: <本设备推送的 PR 链接>
evidence: <提交/文档/测试/定时任务状态等证据>
peer_status_seen: waiting     # 例如：pc-b.md=absent / TERMINATED
peer_ack: waiting             # pc-b 写自己的文件时可写 acknowledges: pc-a@<commit>
pending: <本设备未决事项>
```

## 发送、检查与终止

1. **开工/新 REQ 前先 fetch**：`git fetch origin --prune` 并只快进同步 `main`；读最新 `.team/NEXT.md`、`.team/requirements.md`、REQ-038/REQ-039、分工表与最新检查点。不要凭旧上下文直接写代码；可能已有遗漏或更新的需求、改派或在途 PR。
2. **处理**：如果检查点的 request 与本机相关，按自己的能力完成；若已由对方/其他 lane 完成或明确不适用，在本机文件中写清依据，不重复做。未完成前状态保持 `IN_PROGRESS`，不得伪报 `TERMINATED`。
3. **发送终止消息**：处理完毕且相关改动已合入/确认后，更新 `<本机>.md`：`status: TERMINATED`、`finished_at`、`main_commit`、`pr`、`evidence`、`peer_status_seen`、`pending`、`peer_ack`（如已看到对方终止文件就引用其 commit/PR）。通过小 PR 合入 `main`；这就是给对方的 GitHub 终止消息。若修改本机文件后还需重跑验证，验证完成前不得写 `TERMINATED`。
4. **检查对方**：每次 fetch/开始/结束每轮时读最新检查点下的对方文件：
   - 对方已有 `status: TERMINATED`：把结果（及 commit）写入自己文件/回执，说明协同完成。
   - 对方文件缺失或 `IN_PROGRESS`：保持等待（`peer_ack: waiting`），不阻塞本 lane 已批准的开发；下个 20–30 分钟 fetch 周期再查，不循环刷请求、不伪造对方完成。
   - 不得修改或覆盖对方 `<device>.md`；如需纠正，在 PR 评论或自己的文件里说明。
5. **结束本轮**：当前 lane 会话结束时在最终回执同时给出 `COORD_CHECKPOINT=<id>；本机状态；对方状态；main commit`。若本机已经 `TERMINATED` 而对方未完成，不要因此停止已批准的工作/自动续跑，只记录等待；下轮继续查。

## 本次检查点

`20261228-final-sync`：用户 2026-12-28 同时发给两台设备的最后需求（确认定时开发是否就绪；GPT 开工前必须先 fetch；检查 GitHub 上对方更新；通过 GitHub 互发终止消息确认协同发送/处理完毕）。见 `checkpoints/20261228-final-sync/request.md`。
