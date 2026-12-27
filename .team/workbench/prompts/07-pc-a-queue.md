# REQ-038 · pc-a 夜间开发队列与验收清单

依据 [分工表](../docs/division-of-labor.md) 和 [主线台账](../../requirements.md)，核对基线 65ce034。以下是任务说明，尚未取得本轮测试结论。每行独立交付，顺序从上到下。每项先 fetch 核对最新分工、检查点与 PR，当前 PR 合入并同步后再开下一项。历史提交只作复现线索。

文件列相对 MikanDesk，省略 .cs，星号沿用分工表。仅在列出的范围及分工表允许的本轨测试内修改。需要跨轨接口时，先把输入、预期输出和失败样例交给对应 owner。共享 DesktopTests.cs 和项目注册由 B-M 处理。只用隔离数据，不部署，不接入真实订阅，不清理用户文件。新功能、架构和 UI 调整先按 REQ-001 留调研链接、许可与取舍。

## A-M · pc-a-codex-mid

| REQ | 允许文件 | 输入、依赖与验收 |
| --- | --- | --- |
| 002 | Theme*、Motion、LayeredSurface、WindowLayout | 从 2e550ca 后的行为复现。列表滚动、浮层打开、按钮隐藏时连续明暗往返，逐帧核对标题栏和内容同步，记录最长帧间隔与前后对比。无白帧、残影、标签重叠、隐藏控件重现或滚动跳位。 |
| 003 | SettingsUI、Theme*、WindowLayout、Host | 沿用 010 的自动开关与手动同步入口。窄窗、两主题、100% 与高 DPI 检查两个开关下缘、圆角、焦点和点击区域。关闭自动后仍能立即同步，下载暂停状态不变。 |
| 004 | Theme*、TrayMenu、Calendar*、Library*、QueuePlanUI、FloatWindow | 同一动作在菜单和列表对应同一图标，搜索和下载可区分。打开目录指向选中项，目录缺失有反馈，禁用状态不触发。 |
| 005 | FloatWindow、FloatMotion | 以 bd241ef 为对照，快拖贴边、跨屏松手、丢失捕获、展开缩回再拖、关开后再拖。位置不回跳，无双影，可见性与开关一致。先保留复现证据再核查临时诊断。 |
| 008 | CalendarGrid、Calendar、Sheet | 复核 4c27b07。单击一次只切换一次追番，双击仅进详情，快速跨卡不误操作。已追和未追各验一次，详情选集返回后状态一致。 |
| 009 | Calendar*、LibrarySchedule | 读取 A-H 提供的排期与资源结果。跨季当天默认正确，星期与季度收起后着色复原。仅有排期、已有发布、已下载三态分别可辨，缺数据不报已更新。 |
| 007 | Library*、Cover*、SearchFocus、Sheet、WindowLayout、Dialogs | 依赖 002 主题稳定。窄窗缩放、切页、搜索、点空白，核对海报等尺寸、无裁边白框、焦点与选择正确清除，菜单不越屏。 |
| 017 | RecentEpisodes、Float*、TrayMenu、QueuePlanUI、SettingsUI | 消费 A-H 的队列顺序与状态。当天新集和旧手排共存，提醒可进入计划，恢复自动排序入口可用。自启后逐一验证同步、排队、下载、暂停、失败及左右键和位置恢复，不改调度算法。 |
| 006 | Theme*、Glass、Frost、LayeredSurface、Motion | 复用前述页面作明暗截图对照，保留浅色与品牌标识。验证深色对比、透明效果关闭时的可读性，复跑 002 避免闪屏回归。 |

## A-H · pc-a-codex-hi

| REQ | 允许文件 | 输入、依赖与验收 |
| --- | --- | --- |
| 012 | DirectSwitch、DirectSwitchEngine、DirectSwitchFiles、DirectSwitchPolicy、SourceTrial、QueueRecovery、RecoverySearch、Downloader | 分别注入无元数据、零种、弱速、排队、校验失败和站点超时。用《脑洞学生会》11、名侦探整季及第三部隔离样例，模拟候选连续失败、断网恢复和重启。新任务可用前保留旧任务，失败可回退，恢复后无重复，核对完成文件完整性。记录每次判定与任务数，实网另列。 |
| 010 | Sync、DirectSync、DirectPlan、ManualDownload | 对照 d5f1636。自动关闭后重启仍关闭，手动仍可补集。新增 1、2、多集时重复点击及单源失败，核对每集只建一个任务，暂停独立，一次性任务不转订阅，不追溯历史。 |
| 016 | PackOrder、QueuePriority、DirectPlan、QueueRecovery | 用 13、24、46 集与缺集样例验证起始集、正逆序、组内并发、组间有序。暂停重启和一次性任务后核对全局、单番、12 集组进度。显示偏差交 A-M。 |
| 013 | PublicRssCache、SiteGate、ReleaseSearch、RecoverySearch | 对照 0f812ea、46b107c。冷启动并发同查记录请求次数，验证合并和退避。慢源超时仍返回快源结果并保留错误，换源未完成可重试。 |
| 011 | ManualEpisodes、DirectSync、ManualDownload | 复核 69af8e1 指定订阅首集回查，区分已有、忽略、失败重试和重启。以中间缺集作负例，不扩大自动补洞范围。 |
| 014 | Feed、AliasIndex | Prejudice-Studio 中文紧接英文标题，分别记录 Analyze 集号与 MatchesStem 结果。倪亚第 12 集简繁正例通过，错季、错集排除，不触发替换。 |
| 019 | SeasonExtras、Feed、DirectSync | 最新正片完成但季度未完，检查 OVA、OAD、SP、OP/ED、半集分类。附加项排末，特典先于 OP/ED，不能占用正片集号。 |
| 018 | AliasIndex、ReleaseSearch、ManualEpisodes、PackOrder | 对照 61dee64，用春物、约会大作战、被流放或被放逐译名验证别名和季别。区分无匹配、仅合集和网络失败，预览后只取所选集。 |
| 020 | ExtraSources、MikanSource、GardenSource、ForeignSearch、ReleaseSearch | 复用 013 退避与 018 别名。停订后公开搜索仍可用，单源失败保留其余结果，拒绝错季与异常跳转，不把个人 RSS 带入公共缓存。 |
| 023 | SiteGate、ReleaseSearch、Downloader、External | 隔离模拟代理超时和全网中断后恢复，分别记元数据、检索、客户端的失败提示及重试行为。未验证路径标未知，不记录真实地址或凭据。 |
| 025 | Program、QueueRecovery、DirectSync | 只用临时目录。首次写、显式 null、半写、主备均坏、重启迁移逐项比较主备内容，错误可见，有效数据不被空集合覆盖，一次性任务不变订阅。 |
| 022 | DirectSpeeds、Downloader、External | 同资源、同带宽配置分列元数据等待、种源、并发和持续吞吐，标明外部接管控制范围。无可比环境只交测量步骤与缺项，不推断速度排名或打包许可。 |

REQ-015 保持待决。识别更优候选不授权换掉已完成、手选或本地文件。012 的故障恢复不得借此扩展为质量升级。

## PR 分流与证据

- 每项写明基线、当前 head、实际文件、测试命令与结果、未覆盖项和回退点。界面附相同步骤前后对照，下载附脱敏输入、任务数和状态变化。分开记录模拟、实机和用户确认。历史 1,239 项通过不能代替当前验证。
- pc-a 代码与测试优先交 B-R，pc-b 优先交 A-R。按分工表逐项核对范围、差异、测试和未决项，审阅意见绑定当前 head，变更后重审。
- [归档 PR #4](https://github.com/KagaMiku39/miku-bangumi/pull/4) 的 d958e69 仅供 B-R 核对。其 030 更新推送、038 悬浮窗再拖动、039 下载列表折叠与主线编号冲突。031–036 涉及完成通知、名称漏检、单番同步、替换清理、空闲替换和整季联验，主线尚无这些条目。请比对 017、018、010、015、026 等已有范围，保留来源，再决定合并到原条目或追加稳定编号。正式登记与分工前不据快照派单。
