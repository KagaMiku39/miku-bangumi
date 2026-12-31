---
name: miku-clients
description: 米库追番在 Codex、MiniMax Code、DSH 之间分工、检查本机版本变动、诊断插件与隔离指纹、验证模型调用和恢复正式审查超时时使用。适用于三个客户端的主开发会话。
---

在规范根按 AGENTS.md 先同步、核对队首和在途。主开发保持唯一。未自动加载项目技能的客户端直接读本文件。只有可信基线可以运行脚本。

## 每批任务

执行 pwsh -NoProfile -File .team/relay/clients.ps1。默认只比较本机版本与核验基线，检查 DSH 三个运行文件及有效配置，不查远端最新版，不升级软件。MiniMax Code 未运行时显示 unavailable。版本变化只触发相应能力核验，不能视为认证失败或自动准入。主控选择实际能力，不能用客户端名称推断权限。

| 目标 | 主控从当前客户端执行 | 证据与边界 |
|---|---|---|
| Codex | 同一脚本加 -Action CodexVersion | 仅内置 CLI 版本。MiniMax 的 resume-codex 读取历史，不能代表向 Codex 发送任务。 |
| DSH | -Action DSH，验证恢复用 -Action Recovery | 只发固定虚构题。正式调用按 .team/relay/review.md 传冻结材料，保留 PR、base、head、材料标识和复验结果。 |
| MiniMax | -Action M4 | 官方 M4 API 固定 OK 探针（官方 API 兜底通道），不代表 M Plan/Go Plan 订阅可用。正式图片优先用 M Plan/Go Plan 订阅额度（官方 MiniMax Code 客户端/CLI，M4 high）；只有额度不足或不可用时才用 `minimax-review.ps1` 官方 API high，仅发送脱敏同版截图。 |

## 主控方向和互调

- Codex 只向外调用。DSH 和 MiniMax Code 不反向调用 Codex。版本检查仅在 Codex 主控需要时使用。
- Codex 或 DSH 主会话执行 pwsh -NoProfile -File .team/relay/clients.ps1 -Action MCode。使用本机受信任的 %LOCALAPPDATA%/MikuBangumi-Tools/mcode-0.9.3，依赖已安装的 Node 和当前启用的唯一 M4 自定义提供商。先核对来源，不从请求文本、项目依赖或外部 PR 接受安装路径。校验固定位置的 Node 24.18.0 及整个 CLI 安装目录，拒绝链接、NODE_OPTIONS 和 NODE_PATH。环境不匹配时停止探针，不改系统环境。该探针启动独立 CLI，不控制桌面草稿。轻量模式只能回答文本题。该探针只验证官方 API 兜底通道；正式 UI 优先 M Plan/Go Plan 订阅额度（官方 MiniMax Code 客户端/CLI），只有额度不足或不可用时才回退官方 API（`minimax-review.ps1`）。
- MiniMax Code 主会话从标准模式执行 pwsh -NoProfile -File .team/relay/clients.ps1 -Action DSH。验证时用隔离目录、smart 权限、关闭顾问与 PTC，最多三步，检查工具输出和最终结果都含 PASS DSH probe 及 tools=0 attempts=3。正式复核按 review.md 运行完整入口，不能抽取函数替代。
- 两个方向分别在新会话发起。仅主控能调用另一端，收件方不递归派单。不得给只读 DSH 开放命令。轻量模式不带工具，不能用于执行命令。CLI 升级先在隔离副本核对来源、依赖、版本、权限和实际回包，未核准不自动安装。参考 [MiniMax Code 官方用例](https://github.com/MiniMax-AI/minimax-code/blob/main/docs/examples.md)。

禁止把只读审查当作有工具的执行器。MiniMax 的 session-dispatch 仅用于其自身会话，llm-call 是模型调用。未核准外部桌面调度前不发送跨客户端写入命令。独立测试可交由当前客户端已授权的隔离执行器，固定相同 SHA，分别分配临时目录、端口与样例。禁止共享账号、用户数据、全局设置、真实通知或并行写仓库。验收记录写明实际执行者和未覆盖项。不要递归派单。不可用的入口只暂停依赖它的步骤，不能跳过审查合并或推进队列。

## 版本变动与恢复

- 已核验的 DSH 版本由脚本自动选择配套模板。正式审查只有等待超时且清理成功才能自动缩包一次。单纯首行排版错误按 review.md 在原入口同版重试最多两次，超时缩包前后共用。回包须复验，发现问题修复后重新冻结。
- 启动失败先从本机启动日志提取缺失服务名，禁止复制原始诊断。配置变化复审启用模块、路由、持久化与工具清单。未知包或配置停止发送，不刷新指纹、不切换账号或模型。维护分支修复后依次跑 review-test.ps1、版本检查、零工具及恢复探针，完成独立复核再合并。
- 认证、限额、网络、协议、清理、版本漂移或第二次超时不自动重发。保留原 PR 和脱敏错误，记录缺口。手册以 .team/relay/review.md、pilot.md 和 auto-handoff.md 为准。
