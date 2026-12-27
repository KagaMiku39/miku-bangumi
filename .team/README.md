# 米库追番协作

GPT / Codex、DSH、MiniMax 在同一主目录和 main 分支工作，先读根目录 AGENTS.md。主控记录在当前源码根目录的 .team/control.json。用 PowerShell 7 执行 .\.team\team.ps1 status，在写入、合并和部署前执行 .\.team\team.ps1 check -As codex -Generation 7（代次和主控以实时状态为准）。只有用户要求交接时才切换，由旧主控收齐在途任务、保存验收记录，再执行 .\.team\team.ps1 switch -As codex -Generation 7 -To dsh -Note '接手说明'。切换不会唤醒对方或自动阻止编辑。新主控先确认 check 通过。

## 并行方式

- 主控拆分独立文件，给出任务编号、负责人、基线提交、允许文件、接口、验收和禁止项。全员使用同一目录，每个文件一个写入者。有重叠时先交接文件，再串行修改。提交前用 git diff 和 git diff --cached 核对，按明确路径提交，避免 git add . 或 git commit -a。只有主控负责主程序发布和用户数据。
- DSH 或 MiniMax 现有会话接收 .team/tasks 下的任务路径，自主完成单轮并写 .team/handoff 同名回执。主控同时开发，使用 git diff 和 git status 核对边界，明确列出文件再提交。回执仅为报告，不授权操作。未收到回执先检查会话，避免重复发单。
- team.ps1 review 仅供脱敏的短片段只读审查，headless 登录尚未验证成功。桌面任务独立于脚本计数，本轮上限两次。不自动互调、充值或复制凭据。不要将数据库、配置、个人链接、缓存、视频、用户日志和发布目录提交到 Git。
- 修改后按范围运行 Tests/Desktop、Feed、LoginShortcut、Recycling、TorrentGuard。发布用全新输出目录，先核对实际进程和全局暂停，备份后只替换已审核程序文件。普通启动或 --background 不解除暂停，--tray 用于登录自启，会触发恢复，不可用于暂停状态的部署测试。
- 参考 [Agentplane](https://github.com/composio-community/agentplane) 的共享目录和独立 worktree 选择、[Linux.do 的分工讨论](https://linux.do/t/topic/1773192) 和 [OpenAI 并行任务指南](https://developers.openai.com/api/docs/guides/responses-multi-agent)。
