# 夜间 GPT/Codex 自动续跑（pc-b 本机部署说明）

依据：[.team/NEXT.md](../../../NEXT.md) 顶部“今晚优先 · 夜间 GPT 批量续跑”和 [05-night-batch-gpt-continuation.md](../prompts/05-night-batch-gpt-continuation.md)。本机设备标识 `pc-b`，账号 Codex 额度重置以 App Server 的 `account/rateLimits/read` 实时读数为准（2026-12-28 00:53 读到约 `2026-12-28 04:11:48 Asia/Shanghai`）。

## 做了什么

- 新增 [night-gpt-continue.py](../scripts/night-gpt-continue.py)：通过 Codex 官方 App Server stdio JSON-RPC（`thread/list`、`thread/start`、`thread/name/set`、`turn/start`、`account/rateLimits/read`）工作的守护脚本。**不直接改 Codex 数据库、不重启 Codex、不复制凭据。**
- 新增 [06-night-gpt-role.md](../prompts/06-night-gpt-role.md)：`米库追番｜需求`、`米库追番｜开发（中）`、`米库追番｜开发（高）` 三个角色的夜间批量续跑提示词模板。
- 新增 [install-night-gpt.ps1](../scripts/install-night-gpt.ps1) / [stop-night-gpt.ps1](../scripts/stop-night-gpt.ps1)：注册/启动/停止 Windows 计划任务，并预创建下一个额度窗口的三个接替会话。
- 本机状态和日志放在被 Git 忽略的 `.team/night-gpt/`：`state.json`、`supervisor.log`、`supervisor.pid`、`STOP`。不进入 Git，不跨电脑复制。

## 行为

1. 启动后通过 App Server 读取额度状态。额度用尽时，等到 `resetsAt` 之后（通常数秒内）重新读取；额度恢复后立即开始当前 5 小时窗口。
2. 每个额度窗口为三个角色各创建**新的接替会话**，命名按 REQ-037 续号：旧会话是 `米库追番｜需求` 等且上下文已达 78%–88%，不再续写；新窗口使用 `米库追番｜需求（续1）`、`米库追番｜开发（中）（续1）`、`米库追番｜开发（高）（续1）`，下一个窗口再递增为 `（续2）`……。新会话通过官方 `ThreadStartParams.projectId` 归入唯一项目 `米库追番`，主目录为规范源码，附加资料目录为 `D:\agent\ai`。
3. 发送夜间提示词后不等待单轮结束；额度耗尽后把本窗口标为 `exhausted`，等待下一个 `resetsAt`，持续循环直到用户显式停止。
4. 若某角色 `turn/start` 失败，只在本窗口内最多重试一次；连续失败标记该角色 `partial` 并保留日志，不循环刷请求。App Server 中断会退避重连。
5. 到 50%/60% 上下文交接阈值时由会话按提示词自行写摘要、冻结原会话并 `NIGHT_STOP`；本脚本不在窗口中途读每个线程的上下文比例，自动切换功能仍按 REQ-037 标注为未实现，不伪称已自动交接。会话停止后不会在同一窗口内重复唤醒；下一个额度窗口由本脚本新建接替会话继续。

## 使用（在规范仓库 main 上）

```powershell
# 安装/重新启用；会预创建三个当晚会话（不发送 turn、不消耗额度）
pwsh -NoProfile -File .team\workbench\scripts\install-night-gpt.ps1

# 查看状态和日志
python .team\workbench\scripts\night-gpt-continue.py status
Get-Content .team\night-gpt\supervisor.log -Tail 40

# 查看计划任务
Get-ScheduledTask -TaskName 'MikuBangumi Night GPT (pc-b)' | Get-ScheduledTaskInfo

# 停止（保留任务，之后 install 可恢复）
pwsh -NoProfile -File .team\workbench\scripts\stop-night-gpt.ps1

# 停止并移除计划任务
pwsh -NoProfile -File .team\workbench\scripts\stop-night-gpt.ps1 -Unregister
```

计划任务以当前用户 `Interactive` 方式运行（用户登录时），登录触发 + 每 30 分钟重复触发作为异常兜底，`MultipleInstances=IgnoreNew`，`ExecutionTimeLimit=0`，失败每分钟重启最多 999 次；`StartWhenAvailable` 可在休眠/关机后补跑。用户明确说停止前任务保持运行。
