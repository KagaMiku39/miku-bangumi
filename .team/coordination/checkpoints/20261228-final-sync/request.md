# 检查点 request · 20261228-final-sync

- `message_id`: `20261228-final-sync`
- 发起设备：pc-a（DSH / A-OPS）
- 发起时间：2026-12-28 01:12 +08:00
- 用户同一条最后需求（同时发给两台设备）的摘要：
  1. 说明本机是否已经准备好定时/批量开发。
  2. 说明另一台设备是否只需拉取仓库、完成接入/部署后就能协同开发。
  3. GPT/Codex 每次开始开发前必须先 fetch 仓库，检查可能遗漏的更新需求；这些规则要推送更新。
  4. 处理这条最后需求时检查 GitHub 上另一台设备是否已有更新，并通过 GitHub 让对方知道本机进度。
  5. 两台设备互相发终止消息，确认协同处理是否发送/完成。

## 每台设备应完成

- 拉取并同步 `origin/main`（至少快进到包含本检查点的版本）。
- 本机检查定时任务/GPT 三路运行状态；如尚未就绪，写清缺项。
- 确认已更新并生效的规则：GPT 在每个开工点/每条新 REQ 前 `git fetch origin --prune` + `work.ps1 sync`，并重读最新 NEXT、requirements、REQ-038/REQ-039、分工表及最新检查点。
- 检查另一台设备是否有新 PR/分支/Commit 或检查点文件；有更新则在本次处理中吸收，不覆盖他人修改。
- 写本机 `.team/coordination/checkpoints/20261228-final-sync/<device>.md`，通过 PR 合入 main；`status: TERMINATED` 表示本设备已处理完这条指令，`peer_ack` 记录是否已看到对方终止消息。
- 不直接推 main、不伪造对方完成、不写凭据/会话/用户数据。

## 验收

- pc-a 和 pc-b 两个文件都存在，且各自 `status: TERMINATED`；双方在 `peer_ack` 或后续记录中引用对方文件/commit。
- 检查点合入后的 `main` 包含最新开工前 fetch 规则和自动续跑模板引用。
- 若某一侧仍未就绪，在 `pending` 写明具体缺项（例如定时任务未注册/客户端未登录），不阻塞另一侧已批准的 lane 工作。
