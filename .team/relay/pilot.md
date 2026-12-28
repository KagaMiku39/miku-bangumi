# REQ-040 单机整项试点

## 人工入口

在同一设备的规范根打开对应 App 的新会话。先读 AGENTS 并同步重读，核对界面模型、档位及实际登录。Codex 沿用 medium。试点若无 medium 选项、无法确认目标版本或需要换模型时停报，不按别名猜版本。三种短提示任选当前身份一条。

| App | 发给新会话 | 新任务参数 |
| --- | --- | --- |
| Codex · GPT-6.3 Astra | 先获取新需求。按 AGENTS 同步，以 codex 预检，只接自己的队首。 | -Agent codex -Task req-004（示例） |
| MiniMax Code · M4 | 先获取新需求。按 AGENTS 同步，以 minimax 预检，只接队首 REQ-003。 | -Agent minimax -Task req-003 |
| DeepSeek Harness · V4.1 Flash 1214 | 先获取新需求。按 AGENTS 同步，以 dsh 预检，只接队首 REQ-014。 | -Agent dsh -Task req-014 |

1. 按[手册](README.md)查所有 PR、分支、旧会话和工作树。唯一在途优先恢复，含 blocked 也只能续原项，传 -SnapshotPath 检查。若与队首不一致、同项已有未发布树或另一写手未停，停止核对。旧 #13 → #14 → #20 → #21 由原 Codex owner 收尾，禁止转手。merged 残留只核实进入 main 并补收尾后停。legacy 为空且四项均已合并才允许试点。禁止覆盖未合并改动或与其他在途项重叠文件。
2. 在规范根用 PowerShell 7 运行 .team/team.ps1 status 和 .team/relay/check.ps1 -Agent 本人标识。无 -Agent 仅查状态。以 [queue](queue.json) 决定唯一顺序，[routing](routing.json) 决定归属。错 App 报目标入口后停。主控不符时仅经用户明确要求，由旧主控在停写后执行下例，结束会话，新主控重走预检。下一次依次 minimax 转 dsh、dsh 转 codex，代次均实时读取。禁止冒充旧主控。

~~~powershell
.team/team.ps1 switch -As codex -Generation $generation -To minimax -Note '旧项已清，交接 REQ-003'
~~~

3. 创建、发布和合并前用实时值执行 .team/team.ps1 check -As $agent -Generation $generation。新项在规范根运行 .team/work.ps1 new 加表中参数。确认 .agents/worktrees/设备-agent-任务 与同名分支、git rev-parse --show-toplevel 一致。DSH 可用 enter_worktree -Name 同名分支，其余设命令工作目录。该 owner 独立完成需求、实现、测试、二遍复核及合并。只按路径提交，规范根 .team/work.ps1 publish 加相同参数，按手册开 Draft，更新原 PR 快照。无安全提交点就保留现场报告。不得另建同项 PR。
4. 默认自查。用户需要时，停写后用新只读上下文给 Codex 或 DSH 发“仅根据以下需求、diff 与测试证据报告可复现问题，不写入、不调用工具、不派任务”。原 owner 核实处理，不等额外审阅。对话约定和预检不能锁住其他进程，也不能验证调用者身份。
5. 完成时同 PR 更新原台账、移除 next 首项、写 last_device，保留路由表。复跑 relay/test.ps1、git diff --check 及需求测试，核对远端与审批 CI，按已审 SHA 合并。规范根 .team/work.ps1 sync，确认 main 与 origin/main 一致。仅对自己已合并且干净的树运行 git worktree remove 对应路径。停止，等用户下一次触发。

## 每项 PR 记录模板

- REQ / owner / App 与实际版本、档位 / 设备 / 分支 / PR / 允许与实际文件 / 唯一写手及旧项影响
- 起止、有效分钟、触发次数、输入 / 缓存 / 输出 token、费用或额度、超时及上下文问题（无读数填未知）
- 构建、静态检查、测试命令与结果、首轮通过、返工轮数、复查问题及修复、合并结果
- 003 附窄窗、明暗、高 DPI 对比及同步语义检查。014 先复现，列简繁、连写英文、异季、错集正反例，确认不触发自动替换。
- 用户实机结论、日期、遗留问题、是否建议扩大。合并后补记 PR，待验不得写通过。

越界、写手冲突、额度耗尽、超时、无法合并或用户拒收即停并报告。测试失败先冻结推进，仅原 owner 在范围内修复，连续两轮返工仍失败记 blocked。未合并不移队，不自动换人。失败或未验不扩派。两项均合并且实机通过、零越界和写入冲突后，比较同类任务每项耗时、token、返工、集成等待和回归。仅在文件互斥、接口固定、独立树和 PR、统一集成及用户另批后才考虑双写手。当前禁用。Gemini 未参与。

## 两遍决策与证据（2026-12-28 检索）

第一遍采用独立路由，保留字符串队列和 ready 语义，把 014 提到 003 后，004、010、013 顺延。两个样本验证任务适配性，不能排名。第二遍排除按人筛队、自动转派、强制外审和后台调度。错主控与错 owner 分别处理。无需新插件或第三方代码。

- [Cognition](https://cognition.com/blog/multi-agents-working) 的干净上下文复查可减少实现偏见，但弱主模型未必会正确求助 smart friend。用静态整项分派。[Anthropic](https://www.anthropic.com/engineering/multi-agent-research-system) 的并行研究有收益也有高 token 开销，不能外推到共享代码。
- [Linux.do 并行实操](https://linux.do/t/topic/1803293) 有拆分隔离后提速的个人经验，也报告工作树清理和测试成本。[Codex #38541](https://github.com/openai/codex/issues/38541) 报告共享树覆盖，故坚持单写。[Git 测试](https://github.com/git/git/blob/master/t/t2400-worktree-add.sh) 防重复检出同分支，无法防异名分支抢同项。[Symphony 源码](https://github.com/openai/symphony/blob/main/elixir/lib/symphony_elixir/orchestrator.ex) 跟踪 claimed 集合，本项目只人工核对在途和队首，不引入调度循环。
- [M4 官方](https://www.minimax.io/blog/m4) 展示持续调试渲染结果的长程案例，支持尝试 UI。[第三方汇总](https://llm-stats.com/blog/research/minimax-m4-launch) 指出长程编码仍落后，列价每百万输入/输出 0.80/3.10 美元，不代表本机订阅成本。
- [DeepSeek 官方](https://api-docs.deepseek.com/zh-cn/news/news261214/) 报告工具等待减少。[Linux.do 前端个人测试](https://linux.do/t/topic/3362318) 提到编辑工具差异，速度无法保证多文件稳定或解析正确。用有界回归验证。[Astra 官方基准](https://openai.com/index/introducing-gpt-6-3-astra/) 支持长程工程定位，默认集成还考虑原 PR 连续性。三者缺少本仓库同口径成本与稳定性对照。
