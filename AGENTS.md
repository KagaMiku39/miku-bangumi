# 米库追番 · REQ-040

## 新会话启动

收到「先获取新需求」或明确接续指令后，当前 App 先执行下方同步步骤，用户无需粘贴规则。同步前不选任务。仅更新规则、讨论或查询状态时不得启动产品开发。

1. 在规范根按下文 fetch、检查干净 main 并只快进同步。核对 `git rev-parse HEAD origin/main` 两行一致。网络、分支、工作树或版本检查失败就停，不用缓存规则开工。
2. **同步后必须显式重读** `Get-Content -Encoding utf8 AGENTS.md,.team/NEXT.md,.team/relay/README.md,.team/relay/queue.json,.team/relay/routing.json`，包括启动时已加载过的文件。以这一版为准，核对 GitHub 在途状态、主控、预检和所选需求后才开发。不要依赖客户端在 Git 更新后自动刷新指令。
3. 常规任务只开一个 medium 会话，全程固定模型和推理强度。high 仅按[串行交接条件](.team/relay/README.md#推理强度与串行交接)另开，严禁中途切档、并行或自动启动第二个会话。不安装第三方上下文/缓存插件或 hooks；确认 `[desktop] ambient-suggestions-enabled=false`，不续旧大线程、不事后改写历史输出；见 [context-cache.md](.team/relay/context-cache.md)。 唯一并行例外见 [DSH 只读审查](.team/relay/review.md)，仅限 Codex 开发时独立阅读冻结文本，不增加写入者。

同步后按[试点入口](.team/relay/pilot.md)确定本人 codex / minimax / dsh。必须执行 `.team/relay/check.ps1 -Agent <本人>`。只接全局队首，非 owner 报对应 App 后停止，不跳项、不代写、不自动切主控。

## 工作边界

「先获取新需求」只授权一个工作项。遵守规范 main 的 [.team/NEXT.md](.team/NEXT.md) 和 [接力手册](.team/relay/README.md)。旧分支、旧会话、旧工作台的并行、夜间、检查点等待和跨机强制审阅规则全部停用。一个设备、一个 owner 会话、一个写入者，无常驻线程或自动续跑。

- 每台电脑仅一份规范仓库 D:\agent\ai\software\miku-bangumi。先 git fetch origin --prune，检查 git status -sb，干净 main 才能只快进同步。失败即停。核对最新入口、队列、GitHub 在途 PR 与当前需求。切设备或账号前按手册确认旧会话及自动化停止。
- PowerShell 7 在规范根运行 .team/team.ps1 status，创建、接管、合并、部署前按实时身份和代次运行 .team/team.ps1 check -As <本人> -Generation <代次>。主控不符即停，仅用户要求时由旧主控 switch。
- 新任务用 .team/work.ps1 new -Agent <本人> -Task <任务>，仅在 .agents/worktrees/<设备>-<本人>-<任务> 的同名分支开发。明确范围，按具体路径审阅、暂存、提交，work.ps1 publish 后走 PR。需要同步时 work.ps1 sync -Agent <本人> -Task <任务>，重测冲突处理。接管原 PR 见手册。
- 不切换或直接写规范 main，不直推 main、强推、改写历史、批量暂存、reset、clean、stash、restore 或碰他人现场。安装版仅用户要求实机交付时部署。隔离测试，保护用户数据。凭据、订阅、下载、日志、缓存、会话、本机控制和任务状态不入 Git。见 [安全边界](.team/workbench/docs/security.md)。
- 跨模块检索先用 & 'D:\agent\ai\projects\rag\search.ps1' '标识符'，不可用则 git grep。按需读取。新需求追加稳定编号，更新 .team/requirements.md 原条目中的证据、未决项和验收状态。

## 需求排期优先考虑开发效率与架构优化

补充或调整队列时，先从[需求台账](.team/requirements.md)中查找可执行的工程优化项，包括开发流程、构建与测试、模块边界、依赖关系和代码结构。用户有明确优先级时按用户要求执行。否则，能解除后续需求阻塞、减少重复开发或降低回归风险的优化项，优先于一般功能和界面微调。

- 有多个候选时，优先选能帮助更多后续需求、改动范围可控、收益容易验证的一项。排期时简述当前痛点、受益需求和验证方法。没有明确收益时继续安排产品需求，避免为整理代码而扩大重构范围。
- 这条规则用于排期。执行「先获取新需求」时仍按已合入的全局队列接单，保留在途 PR、旧项和已约定的试点顺序。发现值得提前的优化项时，提出排期建议，不跳过队首、不自行恢复暂停项、不夹带到当前 PR。

## REQ-001 开发需求 001 · 开源复用优先，UI 设计有据可查

适用于 GPT / Codex、DSH 和 MiniMax。新功能、架构调整和 UI 改版在定方案前先做调研。

- 工程选型先搜 GitHub，尽量比较多个相关开源项目。读关键源码、测试和文档，弄清模块边界、数据流、异常处理及取舍。优先复用成熟组件，按米库追番的实际需求组合、适配和优化。确需自研时说明现有方案的具体缺口，避免重复造轮子。
- UI 审美与交互可参考开源应用、设计系统、技术文章和研究论文。结合真实使用场景说明布局、配色、层级和动效的依据，用原型、截图对比或操作测试验证，避免仅凭个人想象定稿。
- 在方案或交接中附来源链接，简述借鉴了什么、改了什么、如何验证。复用代码、图标、字体等前核对许可、署名和分发要求。
