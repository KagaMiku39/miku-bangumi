# 米库追番需求台账 · 2026-12-28

项目原则 REQ-001 见 AGENTS.md。下列每节单独同步至 WeKnora。编号固定，后续追加，不按编号推断优先级。执行前核对当前代码，完成时在对应条目补提交、测试、用户复验与剩余边界。
来源 G1 为早期 GPT，G2 为迁移会话，M 为 MiniMax，D1–D7 按用户给出的 DSH 顺序。冒号后数字为本地提取的用户消息序号，B/A 为 DSH 账本条目。完整映射仅在本机 .team/session-map.md。旧授权和转贴的方案不自动延续。

> 执行入口见 [NEXT](NEXT.md)。REQ-040 取代所有旧优先级和协作流程。
>
> 2026-12-29 所有者决定将仓库设为公开；下文历史条目中“保持私有”“不改变仓库可见性”等仅代表当时状态，不再是当前限制。公开后仍不得提交凭据、用户数据与本机日志。
>
> 2026-12-29 用户要求清除夜间续跑相关旧临时需求（REQ-030、037–039）及配套脚本、提示词与旧检查点；编号不复用，历史见 Git。

## REQ-002 明暗切换流畅度与闪屏
[PR #13](https://github.com/KagaMiku39/miku-bangumi/pull/13) 已合并（98a6274 → 86637ba），隔离复验通过，待实际体验反馈。M:34,40,44,53,58,65–66。切换主题时标题栏、内容和浮层要协调过渡，避免硬闪、残影、标签重叠、隐藏按钮重现、列表错位和卡顿。已有 2e550ca 等修复仍需复验。参考开源动漫应用与 WinForms 实现，先记录基线，再用相同场景比较连续往返切换、切页和输入响应。保留下载与同步状态。查 Theme.cs、ThemeSwitchTests.cs。

pc-b 在冻结 head 上复验。dotnet build Tests/Desktop -c Release 零警告零错误，DesktopTests.dll 通过 1315 项。168 DPI、54 行，--theme-record 置顶 71 帧、普通 73 帧，最大采样间隔 55 / 56 ms，四轮中间帧分别为 2/3/4/3 和 3/4/3/3。快速反转、滚动位置、搜索焦点与输入、浮层释放通过。--page-record 录得 152 帧，12 次切页 overlappingChanges 均为 0，末页键盘输入通过。未部署。真实下载负载、悬浮窗和 144 DPI 仍待验证。DSH 无已确认的隔离入口，采用源码复核与本机测试。

## REQ-003 侧栏两个开关与同步入口拥挤
已修复，见 #42（5fe81b1）。M:59,61,65–66。最小窗口两开关使用不同纵向锚点，分隔线穿过自动同步。统一底部锚点并将线移至组外，顶栏改为「立即同步」，与「暂停下载」分隔。自动同步只控制定时路径，F5 和下载逻辑不变。

隔离验收通过。175% 缩放下 930 宽、548/590/658/760 高、明暗主题，修改前最小高度失败，修改后 DesktopTests --sidebar-check 39 项及完整桌面 1316 项通过。MiniMax-M4 走 API Key（不用 M Plan）提供布局建议并核对三张裁片。DSH 审查超时，未计通过，Codex 复验。未部署安装版。用户已确认 REQ-003 隔离预览验收通过。

## REQ-004 打开目录与右键菜单图标
已完成菜单调整和隔离验收，实机待验。M:28,32–33,38,40,49–52,66，G1:40,98。打开目录需好找且可辨识。新番表、下载列表、我的番剧、悬浮窗按动作统一图标和着色，搜索与下载分色。下载后续偏好蓝色，同类用填充或细节区分；危险操作用红色，禁用态清楚。重点是右键菜单，避免误改底部整排按钮。

2026-12-29 · [PR #66](https://github.com/KagaMiku39/miku-bangumi/pull/66)（合并状态以 GitHub 为准）。下载列表末组放复制和打开目录，系统打开用带外开箭头的文件夹，应用内浏览单独显示。搜索紫、下载蓝，暂停与退出边看用中性色，危险项红色，禁用圆点与图文一起变灰。未改底栏和命令绑定。MikanDesk 和 DesktopTests Release 各 0 警告 0 错误，隔离桌面两轮各 1559 通过。日志见规范根 .dsh/req004-{final-build,final-desktop}.log。

- 官方 api.minimax.cn/anthropic MiniMax-M4 high，输入/输出 tokens 按轮记录。设计 0 图 150/4399，采纳目录分组、箭头和中性暂停，保留本地卡顺序。100% 明暗 2 图 1095/5683，采纳 Enter 右对齐和加深禁用色，保留与托盘一致的隐藏图标。改后 175% 明暗 2 图 2800/1680，无阻断。日志 .dsh/req004-{design,visual,final}.log。
- DSH 脚本两次 90 秒超时后由严格只读子智能体 dsh-req004-review 核对 736b808..8d3f7fd 的两个产品文件和菜单测试，无阻断。见 .dsh/req004-dsh-timeout.log 和 .dsh/req004-dsh-review.md，用量未知。后续统一托盘浏览与底栏打开共用 ED25 的含义，补图标、键盘和点击绑定覆盖。托盘下载目录及本地目录菜单未入审查图，未验高对比、真实 Explorer 和安装版，REQ-043 仍暂不建议外测。

## REQ-005 悬浮窗快速拖动消失与诊断清理
已改待用户复验。M:23,31,56,59,63–64。bd241ef 针对松手读取过期 Location 修正坐标。快速上下拖、贴边、跨屏、丢失捕获、展开缩回，确认无消失、回跳、双影，开关和实际可见性一致。FloatWindow.cs 仍有 float-diagnostic.log 临时诊断；复验后评估关闭或限量，避免持续写日志。不要把历史复现当作现版已复现。

## REQ-006 整体视觉与毛玻璃
持续设计偏好。M:4,7,15,21–25,29–30,34–42,46–52。保留满意的浅色模式和品牌图标；暗色偏亮黑高对比，蓝绿强调、少量粉色，轻快可爱，避免黑绿科技渐变、浑灰与生硬色块。参考动漫站和开源客户端。浮层可试轻量毛玻璃，低性能时回退，先看同场景对比再定默认。

## REQ-007 选集卡片、搜索框、菜单与窗口布局
部分已改待验。G1:10,38–55,67,123，M:14–20,38–40,43,47,51,53,60–62。选集播放封面与我的番剧卡片同尺寸，检查海报底部、白框、搜索裁切、空白点击失焦和取消选中。窗口支持缩放，页签、多选删除和优先级移动不闪。简化静态文字、重复悬停提示与键盘框，保留可发现的操作说明。核对 05e987d、e4d40f5。

## REQ-008 新番表左键追番、详情与选集
已改待验。D1:4–5，M:45,51，G1:66,81。旧 cp41 取消左键曾引起回退；4c27b07 在 CalendarGrid.cs 已恢复延迟单击追番，双击取消待触发操作并开详情。验收单击一次生效，双击不误订退，右键操作有效，取消追番不误删文件。选集并下载要打开选择器；无资源、超时和正在加载均有明确反馈。

## REQ-009 排期、星期季度与真实更新
部分完成。D6:4–7，D7:6，M:39,51，G1:5–6,17–21,47。启动按系统日期选今天和当前季度；星期简洁下拉、季度按钮面板，展开着色收起复原，避免裁切。我的番剧显示排期时刻，明确区分计划播出、真实新集发布、上次同步。7d06851 实现部分展示；“今日有新集”的真实标记仍需核对。封面加载要快，支持别名搜索与可靠详情跳转。

**季度旁标月份（已实现，隔离分段验收，实机待验）**。在新番表和我的番剧季度选择器中，用「冬季 1–3月」「春季 4–6月」「夏季 7–9月」「秋季 10–12月」说明覆盖范围。季名为主，月份用次要文字，沿用原按钮和选中状态，不增加独立标签、月份筛选或常驻说明。空间足够时同行，窄位优先在同一按钮内上下排，整组对齐并留白。收起时保留简短年份和季名，「全部季度」不附月份。

验收时以最长的秋季为准，在最小支持窗宽、100% / 125% / 150% 缩放和明暗主题检查无裁切、重叠或挤压相邻控件，月份清晰可读。复测切年、当前季度、跨年、选中和全部季度，原筛选键和点击区域保持不变。参考 [MyAnimeList 开源客户端季度接口](https://github.com/Chris-Kode/myanimelist-api-v2#animeseasonal)，月份按现有 Calendar.cs 与 LibrarySchedule.cs 季度逻辑。实施时同步更新 UiFeedbackTests.cs 等季名断言，附窄宽对照。

2026-12-28 冬季整季空白单列 REQ-045，先排查加载链路，季度外观调整留在本项。

2026-12-29 · [PR #67](https://github.com/KagaMiku39/miku-bangumi/pull/67) 落实 #28 登记范围，独立 DSH 固定版本、回包和合并状态见该 PR 与本机 .dsh/req009-dsh* 记录。复用 SoftButton 和 [TextRenderer](https://learn.microsoft.com/en-us/dotnet/api/system.windows.forms.textrenderer)，按最长月份测宽，无障碍名称含范围。保留原点击区、季度键、选中样式，极窄隐藏装饰。原 ScheduleClock 只说明排期，不据此判定真实发布，未改同步。未部署，REQ-043 仍暂不建议外测。

- 旧版新增月份断言失败，改后 MikanDesk 和 DesktopTests Release 均零警告零错误。100% 和原生 175% 季度专项各 10 条通过，含跨年和全部季度。全套首跑 1394 条 ok 后星期弹层高亮断言失败，原 DLL 在新隔离目录从失败方法接续，跳过另验过的季度专项，28 个方法 160 条通过（含重复的关闭态）。弹层可见和两处颜色均符合预期，首次失败原因未明，未取得单次全套通过记录。日志 .dsh/req009-{before,build,picker,desktop,desktop-remaining}.log。
- 官方 api.minimax.cn/anthropic MiniMax-M4 high，输入/输出 tokens。设计 0 图 354/8000 截断，增大输出上限后 108/3021，采纳窄位图标取舍和整组对齐。100%（DPI unaware）与模拟 125% 明暗 4 图 1843/4861，浅色对比可加强，按原需求保留触发器与选中配色。模拟 150% 与原生 175% 明暗 4 图 3618/1346，无阻断，保留内边距。930/1154/1270 窗宽检查无重叠，模拟档为控件 DPI 和尺寸。对照图 .dsh/req009-{96,120,144,168}-{light,dark}.png，日志 .dsh/req009-{design,design2,visual,final,dpi-96,dpi-native}.log。

## REQ-010 自动同步、手动补集和连续更新
下载可靠性重点，待端到端验收。G1:22,66–69,83–84,103,125，D1:1,5，D4:2–3，M:59,61。d5f1636 已加开关。手动同步应检查并启动应补的下载；关闭自动后仍可手动，暂停下载与暂停同步独立。验证重启保留、一次新增 1/2/K 集、部分源失败、重复点按、无重复任务、不误补历史。区分真正订阅和一次性任务。

**P1 下载受阻（手动同步漏集），已修复并隔离验收，待实网/安装版复验。** 2026-12-29 在 main `ad91ca6` 复核：`立即同步` 走 `DownloadDirectAvailable(skipRemoved:true)` → `ManualChoices` 的 latest-only 路径。自动同步关闭后累计 K 集新番时，手动同步只补最新一集；再次点击因最新集已在列表而提示“已是最新”，其余新集继续漏掉；同时忽略 `IncludeCurrent=false`（“追番并选集…”未选当前集时，手动同步会补回该集）。同一根因：手动同步复用了手动选集的选择器，而不是自动追番的边界规则。

修复（分支 `pc-b-dsh-req-010`）：`ManualEpisodes.cs` 新增 `SyncChoices`；`立即同步` 与追番当前集路径在 `Baseline>=0` 时按 `Baseline`、`prefs.LatestOnly` 选择所有越界新集，过滤已有任务与 `Dismissed`，仅当 `IncludeCurrent` 为真且无越界新集时才回退当前集；`Baseline<0` 维持原 latest-only，不误补历史；追番路径新增任务按集号降序提交（与自动同步一致）。未改自动同步 `SyncDirect`、队列顺序、路由或安装版。

红→绿回归：新增 `Tests/Desktop/SyncAcceptanceTests.cs` 并在 DesktopTests 末尾调用。修复前首个新断言即失败（“manual sync catches up every missed episode newest first with auto sync off”）；修复后 Desktop 全量 1380 项通过（原 1366 + 14 项新断言），Release 构建零警告零错误。覆盖：自动同步关闭时手动补 K=3 集且最新优先、状态报告新增数、重复点击不重复/不补历史、只追最新集仍只补最新、选集追番不补未选当前集而后续新集仍可越界添加、部分源失败时先添加已找到的集合并于源恢复后只补缺集、一次性任务不进入订阅且手动同步不查询/不添加其旧集、未确认边界/已有与 Dismissed/最新集限制等选择器边界。相邻回归：Downloader 41、Feed 49、TorrentGuard 8 接受+163 拒绝、YucCalendar 21、PublicRssCache 8/8 通过；`MikanDesk` 与 Desktop Release 构建零警告零错误（红/绿/相邻日志保存在本机 `.dsh/`，不入 Git）。未访问真实片源/下载器，未部署；实网与安装版端到端验收仍待，交接时需补真实同步记录。

验收对照（REQ-010 清单）：关闭自动仍可手动 → `SyncSwitchTests` 与本测试；暂停下载与暂停同步独立、手动同步恢复全局暂停 → `CalendarDownloadTests`、`SyncSwitchTests`；重启保留 → `Phase54DailyCatchup`（重建 Desk 后 `State.Read` 恢复原有任务，重启后仅补新集）、`CalendarDownloadTests`；一次新增 1/2/K 集 → `Phase54DailyCatchup`（逐日 1/2/5/0/3/1/4/2 集）与本测试（手动 K=3）；部分源失败 → `Phase54SyncFailureIsolation`、`BaselineTests` 与本测试（手动）；重复点按/无重复任务 → 本测试、`Phase54DailyCatchup` 空转 tick、`DirectAddTests`；不误补历史 → 本测试与既有边界断言；区分真正订阅和一次性任务 → `CalendarDownloadTests` 与本测试（一次性任务不进入订阅、手动同步不查询/不添加其旧集）。

残留（未在本次扩大范围）：`Baseline<0`（边界未确认，如追番时查询失败，或未开播且自动同步关闭）时，手动同步仍按原 latest-only 只补最新一集、不自动建立边界，以避免把“查询失败但已有历史”误当新集补下；实网/安装版复验前需确认用户订阅的 `Baseline`，如需覆盖另开项。手动同步遇到部分源错误时的错误保留、可见性与退避已在 REQ-013 修复（见下）。`SyncDirect` 的既有差异（首集修复 839940559 仅自动同步触发、双语升级仅无新集时考虑、`newHeads` 取最新集）本次未改，均非本 PR 引入。

## REQ-011 第 1 集漏下与通用补洞
特例已修，通用补洞已实现。D1:5–6，G1:104,118。69af8e1 针对《名侦探 光之美少女》指定订阅一次性回查第 1 集。字体压缩包校验、检索边界和手动选集是不同环节。核对 ManualEpisodes.cs、DirectSync.cs、Ep1RepairTests.cs。验证已存在、已忽略、失败重试、重启不重复。不可推断所有老集会自动补齐，也不要擅自扩大范围。

**2026-12-30 用户重新排队，第二项。** 旧提交 `69af8e1` 针对第 2–46 集已存在、只缺第 1 集的单部订阅，回查成功后不再自动补回。通用补洞需覆盖其他订阅及非首集，区分真实漏下、追番起点之前的历史集、只追最新、主动删除和忽略。先验证已有明确下载意图的缺集可恢复，不将订阅基线视作补齐整季的授权。覆盖旧特例、同番中间缺集、无源后重试、重启去重、暂停与原任务和文件保护。

**2026-12-30 · PR #97，合并以 GitHub 为准。** 定时及立即同步先看近期结果，仅在确认基线之后、已有自动追番正片之前寻找缺集。基线 0 可补首集，基线本身仍按 IncludeCurrent 原规则，旧指定特例保留。只追最新、暂停、忽略、意图未决、已有任务或暂存不触发额外补查，手选、本地或外部不作上界。缺口过滤零种与占用，整季回查只采纳缺集。部分来源错误沿用两分钟退避。复用检索、提交日志与去重，不迁移数据。
参考 Sonarr develop [EpisodeSearchService](https://github.com/Sonarr/Sonarr/blob/develop/src/NzbDrone.Core/IndexerSearch/EpisodeSearchService.cs)、[MissingFixture](https://github.com/Sonarr/Sonarr/blob/develop/src/NzbDrone.Integration.Test/ApiTests/WantedTests/MissingFixture.cs) 监控范围、空结果与队列排除。隔离复现原版漏查，覆盖首集、中间、重复、零种转可用、暂停、只追最新、忽略、状态重读、手动同步及跨基线。pc-b Windows .NET 10.0.14 Release DLL 读取 [NYAA 公开 RSS](https://nyaa.si/?page=rss&q=%E7%AE%80%E6%97%A5&c=1_0&f=0) HTTP 200，83630 字节。ParseNyaa 得《学生会也有洞！》5、5、5、12、11，模拟基线 10 且已追 12，FollowGaps 只命中 11，忽略后为 0。未下载真实媒体，未部署。无 UI 改动，DSH 只读复核与测试结果见 #97 和本机 .dsh/req011/，REQ-043 外测缺口未清。

## REQ-012 自动换源零种、弱源、元数据卡死与断网恢复
下载可靠性重点，实机待验。G1:92,101–112,118,125–128，D1:1,6，D2:5,8，D4:2。卡住时区分无元数据、零种、慢速、排队、校验失败、站点超时。定期复查备选，先确认新任务可用再处理旧任务，失败可回退，重启不重复。对《脑洞学生会》第 11 集、名侦探整季和另一部做隔离回归，覆盖连续换源、掉线恢复和完成完整性。实网结果另记。

**P1 下载受阻，隔离回归通过，实网待验。** [PR #14](https://github.com/KagaMiku39/miku-bangumi/pull/14) 已按 a679ac0 合入 3329555。错误候选可能挡住后续可用源，重连后完成态读取超时曾提前结束试下。现按实际选源条件继续检索，本地校验失败的哈希在进程内暂缓 15 分钟，网络失败不计入。完成态复查任务、所选文件和视频长度后才切换，沿用同一重连时限。

pc-b 在冻结提交运行 Release 八组隔离测试。SwitchRecovery 54、Feed 49、Downloader 35、TorrentGuard 8 接受和 163 拒绝、Desktop 1315、PublicRssCache 8、SiteGate 全部检查、YucCalendar 11 均通过。合成样例覆盖《脑洞学生会》11 的坏种与错季、名侦探 12 集匹配、《月光旅人》03 的零种、弱源、重连与重启。分别让文件清单和任务列表读取超时，175 秒重连、181 秒失败时保留原任务，184 秒确认后只停旧一次。持续失败至 215 秒转待确认，无重复提交。

合入后在 d336583 复跑前四组共 309 项通过，MikanDesk Release 构建零警告零错误。DSH 无已确认的隔离入口，采用源码复核与隔离测试。未部署，未连接真实下载器及番源，未额外逐块校验媒体内容。#14 评论中与 #21 组合测试的偶发写入失败仍待调查，单独通过不能排除此风险。

## REQ-013 检索频率、超时与站点负载

**2026-12-31 关联 REQ-061。** 加载及搜索速度需补测端到端耗时，保留本项的站点请求预算、缓存、退避和部分失败提示。
部分完成。G1:125–128，D1:1，D6:10，B14–15、B19、B30。每轮判断是否需要查新，合并重复请求、缓存、按失败退避，避免逐集高频访问。部分源超时不能吞掉其他结果或被成功项清掉错误。检查 0f812ea、46b107c 和 PublicRssCache.cs；验证慢源与冷启动超时、换源检查未完成时重试可见、主界面仍可操作。

**P1 下载受阻（部分源失败被成功项吞掉、提示失实），已修复并隔离验收，实网待验。** 2026-12-29 在 main `e1a551c` 复核：自动同步 `SyncDirect` 已保留部分失败（0f812ea、46b107c，`Phase54SyncFailureIsolation`、`BaselineTests`）；但手动路径 `DownloadDirectAvailable` 只在 `rows.Count==0` 时统计错误，`rows.Count>0` 时丢弃 `LookupEpisodes` 返回的 `error`。结果：部分源超时/失败后，已找到的新集被添加并清空 `LastError`（成功项把错误清掉），状态只显示“已添加 N 集”或重复点击显示“追番已是最新”；手动检查不更新 `LastAttemptUtc`，在它较旧时自动同步下一次 tick 会立即重查失败源（`ReleaseCache` 不缓存错误），没有 2 分钟退避。

修复（分支 `pc-b-dsh-req-013`）：`ManualEpisodes.cs` 的手动下载/同步路径：只有订阅同步检查（`single==null && skipRemoved`，即 `RefreshAll` 与追番当前集）写 `LastAttemptUtc=UtcNow` 与 `LastError=error`（干净结果清空），避免一次性任务、全集/选集或取消选集改动定时重试状态；行数为 0、`rows.Max<Baseline`、无待补集等分支在 `error` 非空时计失败并显示错误，不再计作“跳过/已是最新”；添加成功后若存在部分错误则（同步检查）回写 `LastError` 并计 1 部失败；连接下载器失败提前返回前（同步检查）落盘状态；双语升级状态保留失败后缀。未改 `SyncDirect`、`ReleaseCache`/`PublicRssCache`/`SiteGate` 的缓存、合并与退避算法，未改队列顺序、路由或安装版。

红→绿回归：新增 `Tests/Desktop/SearchErrorTests.cs`，DesktopTests 末尾调用。修复前把最终 9 条断言版本放到 main `e1a551c` 临时工作树运行，首断言即失败（部分错误未被保留，`req013-red-final.log`）；修复后 Desktop 全量 1389 项通过（原 1380 + 9 项新断言；复核补齐了 `LastAttemptUtc` 写入的区分性断言），Release 构建 0 警告 0 错误（`req013-build.log`）。覆盖：部分失败仍添加已找到集合并持久化 `LastError`；状态显示新增数与“1 部失败”且不称“已是最新”；重复手动同步保留错误可见；手动检查记录尝试、旧定时器不会立即重查；错误驱动 2 分钟定时退避；恢复后定时补缺集并清错；干净手动同步把下次定时检查推到正常间隔；全源失败保留错误；干净空结果清除错误。`rows.Max<Baseline`+error、双语失败后缀、`all`/`choose`/`single` 的部分错误计数已实现但未单列断言（`all`/`choose`/`single` 不更新 `LastAttemptUtc`、不写入 lookup error；成功添加仍沿用既有逻辑清 `LastError`）。相邻回归：`MikanDesk` Release 构建、Downloader 41、Feed 49、TorrentGuard 8 接受+163 拒绝、YucCalendar 21、PublicRssCache 8/8 复跑通过；日志保存在本机 `.dsh/`（`req013-red-final.log`、`req013-green2.log`、`req013-adjacent2.log`、`req013-build.log`），不入 Git。既有覆盖：`ReleaseCache` 合并/缓存/取消（`AliasTests`）、`PublicRssCache` 8 项、`Phase54SyncFailureIsolation`/`BaselineTests`（自动路径部分失败与重试）、`DirectSwitchTests`（换源检查未完成/超时提示与 5 分钟复查）、`CalendarDownloadTests`（慢源等待期间仍可切页操作）等。未访问真实片源/下载器，未部署；429/403 冷却与实网负载、冷启动超时、慢源端到端表现仍待实网验证。`DirectPlan.cs:193-196` 的计划检索仍只写 `LastError`、不更新 `LastAttemptUtc`/状态文本，属用户主动计划检索的既有行为，本次未扩大范围。

## REQ-014 倪亚第 12 集简中片源解析
已修复，见 #43（c6bb65b）。D3:3，B20，Phase 56。基线 382e232 对历史 Prejudice-Studio 样例能解析第 12 集，却在 NYAA 候选过滤时漏掉中文全名与罗马字连写的简繁内封版。新增候选入口要求核验过的中文全名，支持繁转简及完整拉丁别名。历史短罗马字限定 Bangumi 624085。自动换源保留严格匹配，新增路径不参与双语升级。

离线 DesktopTests --alias-check 194 项、完整桌面 1325 项、SwitchRecovery 54 项通过，Release 构建零警告零错误。覆盖简繁、无空格、错误后缀、错季、错集、合集、错分辨率、无中文字幕和防自动换源。DSH 复核 AliasIndex.cs 未发现问题。未访问真实片源、替换已有下载或部署安装版。

## REQ-015 简中双语自动升级与字幕组一致性
已实现，详见下文。D3:3，D1:1，D7:6，B08、B20、B27。已发现更好的片源不等于允许替换。综合简中、繁中、双语、字幕组连续性、画质、健康度与速度；说明选源理由。区分未开下、进行中、已完成、用户手选和已有本地文件。自动升级的最新授权见下文，保护已下载和已观看内容。

**2026-12-28 补充，P4，当时暂停。** 《脑洞学生会》第 11、12 集来源不同。用户明确同一番剧尽量统一字幕组，可加权，不强制同源。恢复后先核查现有替换流程是否只检查最新集。最新集优先，非最新集也可参与替换，优先级较低。用同组可用、同组缺集或弱源、异组可用及新旧集同时待处理的样例验证排序、回退与旧集不被永久跳过。沿用 REQ-012 的原任务保护，自动覆盖手选、已完成或已有文件的权限未开放。当时因自动替换边界未定暂停。

**2026-12-30 用户指定优先恢复，排在队首。** 用户确认简日双语优先，尽量统一同番字幕组。开启双语升级时，先处理最新集，再自动回查并升级已追的历史集，优先向已采用的双语字幕组靠齐。不能因同组只有单语就放弃合适的双语版。同组缺集、无种或弱源时允许其他可用双语组回退，不降级，不反复切换。沿用既有来源边界。

当前 `Bilingual.cs` 的 `ConsiderBilingual` 取候选最大集号，`CurrentEdition` 也按基线和已有更新集过滤，检索、暂存和最终切换均需核查。自动管理的已完成任务可在独立目录暂存升级版，验证完整并可靠保存后切换播放映射，保留原版和进度。保护用户手选、主动忽略、本地文件及外部任务。验收覆盖同番第 11、12 集分组不一致、新旧同时命中、较早集迟发双语、同组弱源回退、暂停、重启去重及失败回滚。

**2026-12-30 · PR #95 实现，合并以 GitHub 为准。** 开启升级后，自动追番与立即同步优先通过同集校验的 NYAA 简日 1080p。优先最新双语组，至少 5 种且没有低于速度下限的估计才给同组优先权，弱源允许回退。新增下载先处理，随后只对下载器已确认完成的 AutoFollow 回查，历史结果不用于新增。保留原文件和集键，手选、忽略、本地、外部、暂停及已暂存均保护。关开关可停止后续切换。
隔离 Desktop 首轮 1745 项通过，含旧实现失败的 12→11 跨基线同组、弱源、迟发、暂停、重读状态、保存回滚及历史不补新集。Release 构建零警告零错误。复用现有 Group、Estimate、独占目录及状态备份，参考 [Sonarr](https://github.com/Sonarr/Sonarr/blob/develop/src/NzbDrone.Core/DecisionEngine/Specifications/UpgradableSpecification.cs) 的升级门槛与 [AutoBangumi](https://github.com/EstrellaXD/Auto_Bangumi) 规则解析，未复制外部代码。DSH V4.1 Flash 只读复核 af9ee2f，采纳已占用候选仍需回查，统一过滤并补回归。5956430 复核再补弱源回查，近期已有健康候选才免额外请求。复核 CanUpgrade 已在提交前检查开关、本地、外部及来源，KeptOriginal 为换源自动回退，非手选。最终提交审查记录见 #95 与本机 .dsh/req015/。无界面变更，未部署或用真实资源测下载，REQ-043 外测证据仍不足。
合入 #94 基线后在 pc-b Windows、.NET 10.0.14 用 Release DLL 反射实测 [NYAA 公开 RSS](https://nyaa.si/?page=rss&q=%E7%AE%80%E6%97%A5&c=1_0&f=0)（HTTP 200，83628 字节）。空测速历史，ParseNyaa → PreferredDual，《学生会也有洞！》5 条有种双语，12、11 集喵萌奶茶屋（270/182 种），5 集 TSDM（11 种），无关名 0 条。《魂环》短名未命中，不放宽原匹配。参照 [Sonarr 升级测试](https://github.com/Sonarr/Sonarr/blob/develop/src/NzbDrone.Core.Test/DecisionEngineTests/UpgradeSpecificationFixture.cs) 同文件与阈值边界及 [开关问题 #5330](https://github.com/Sonarr/Sonarr/issues/5330)，合成覆盖占用、弱源、零种、暂停、失败保存、跨基线及重启去重。仅检索元数据，未发真实下载。

## REQ-016 12 集分组、正逆序和三层进度
已实现待实机验证。D2:4–8，B22–24。834055f、d4f0505 提供起始集与方向、包内允许并发、包间有序。折叠默认全局，展开显示当前番与当前 12 集组。验证 13/24/46 集、缺集、暂停、重启和一次性任务，确认后组等待、三条进度分母清楚。逻辑分组与多文件合集分开处理。

## REQ-017 新集排序、通知和悬浮球状态
D7:6，D1:1，G1:10,40,59,67,76。优先当天更新，兼顾较旧任务和手动排序。发现新集可短暂提醒并进入下载计划调整，恢复自动顺序放入下载选项。悬浮球在自启时可辨识正在同步、排队、下载、暂停或失败；左键切换小球与详情、右键菜单、记住位置。减少 qB 完成通知与干扰。

2026-12-29 pc-b [PR #75](https://github.com/KagaMiku39/miku-bangumi/pull/75) 已实现，合并状态以 GitHub 为准。同步与定时提升共享近期名额，手排序优先；合并新集托盘提醒，点击进入下载页定位下载计划。概览及小球显示同步、排队、下载、暂停、失败。内置 qB 默认关闭桌面通知，保留已有显式设置。沿用下载计划恢复自动顺序、拖动定位及菜单交互。

- 基线 0239df5，产品与测试 ca7deaf（同 2b5389d）。Release 主程序与 Desktop 构建均 0 警告 0 错误。桌面全量 1576 通过，悬浮专项 14 通过。同步基线后普通桌面复测分别中断于 SearchFocusTests:43 和 UiFeedbackTests:12，原二进制独立桌面重跑 1576 全过，未改断言，普通桌面焦点干扰尚不能排除。日志 .dsh/req017-{rebuild,retest,retest2,isolated,float}.log。
- MiniMax-M4 high（api.minimax.cn/anthropic/v1/messages），设计 0 图 149/8000 截断、275/10672 完成，采纳两字状态牌。明暗 168 DPI 4 图 606/12983，提示头像点和状态牌边缘可能裁切、浅色详情对比偏弱，复核文字完整，保留现状待实机。日志 .dsh/req017-{design,design2,visual}.log。
- DSH 隔离审查 PR #75，首次退出 1，后续 90 秒超时，获准本机 300 秒后旧包约 188 秒返回正文校验失败。同步后缩小至 RecentEpisodes.cs、EpisodeUpdates.cs，材料 5B342427，约 151 秒回包匹配，所给范围未发现；用量未知，.dsh/req017-dsh-focus.log。其余差异由 owner 复核。未部署，真实通知投递、下载器、自启与实网待验。REQ-043 同包全流程证据仍缺，暂不建议扩大试用。

## REQ-018 老番搜索、别名与整季合集选集
D7:6，D2:3，G1:58–64,94，B01–02、B21。用《我的青春恋爱物语果然有问题》《约会大作战》和“被流放/被放逐”译名做回归。区分无匹配、只有合集、网络失败。61dee64 已补部分译名。合集应预览文件、选集、跳过已有集、区分季与特典。整季下载和只追最新需独立入口。

2026-12-29 pc-b [PR #77](https://github.com/KagaMiku39/miku-bangumi/pull/77) 实现并已合并（merge commit `fa7f819`）；最终代码 head `3b888d9`（产品提交 `92a0c4f`，加 `c530c90`/`3264c43`/`225c967`/`3b888d9` 的合集识别修复）。用户指示 DSH 接续原 owner Codex 额度耗尽后的剩余验收：复核、修复复核发现、合并 #77、升级安装版并做实机启动验收；暂不接新功能。手动检索区分未匹配、NYAA 仅合集和来源错误。添加磁链预览提供季集、已有、特典与多版本标记及「只选缺集」，保留全选、手选、非空目录保护。已有任务按归一化标题和季集匹配，异译名、未入库文件和无法识别的命名需人工核对。沿用整季下载和只追最新的独立入口。

- 验证：最终 head `3b888d9` 上 Release 构建 MikanDesk、Tests/Desktop 均 0 警告 0 错误；Desktop 全量 **1627**（含合集预览明暗 UI 交互）、合集专项 **53**、别名专项 **194** 通过；合并后 main `fa7f819` 复跑同样通过，并复跑 Downloader 41、Feed 49、SwitchRecovery 54、Streaming 131、LoginShortcut 43、TorrentGuard 171（8 接受/163 拒绝）、YucCalendar 21、PublicRssCache 8（ALL PASS 8/8）、Installer 22 事务 + 126 更新原型 + 卸载媒体/自启/版本一致性通过。发布版主程序 168 DPI 布局探针 exit 0、`fit=False` 为 0、语音模型 3 个输入加载成功。系统 TEMP 过长时 `PlaybackPathTests.cs:104` 目录联接夹具失败（README 已注明），改用短 TEMP 后全量通过。日志 .dsh/req018-r5-*、accept018-main/、accept018-publish/。
- MiniMax-M4 high（api.minimax.cn/anthropic/v1/messages），设计 0 图 110/1850 tokens，采纳行首短标签、缺集选择和 Ctrl+A。168 DPI 明暗图两轮各 2 张，3389/5253、3197/3999。首轮后补输入标签、降低预览搜索按钮强调、明确全选含手选项；次轮提示状态行和浅色按钮轮廓偏弱，无阻塞。保留标准控件和全选，只有点击添加才提交，无法覆盖非空目录。最终两图与次轮哈希一致。日志 .dsh/req018-{design,visual,visual2}.log。
- DSH 复核（原 owner 阶段）：首审 a00ef19 修复 SPY 系列名误排，前导斜杠已由 TorrentGuard 拒绝；c4400e8 轮因工作树变化无效；92a0c4f 轮因旧 500 UTF-16 单元上限误拒 605 单元回包无效（PR #78 已放宽到 4096 单元/300 秒并回归通过）；07e40e2 在 #78 后仅生成复核预览（`4AE17A28…`），原 owner 于 19:53 额度耗尽停写，未实际复核，原“已复核”表述已在 PR 更正。
- DSH 接续复核（用户指示，r1–r4）：r1 `07e40e2` 发现点号分隔分辨率（`S02E01.1080p`）被判半集，B 范围两条核对为误报，修复 `c530c90`（先红 `req018-r2-red.log`）；r2 `c530c90` 发现 `10bit`/`4K` 仍被误判为半集、裸集号未先剥离标签，修复 `3264c43`；r3 headless `review-dsh.ps1` 实跑 303.7 秒超时（300 秒上限，无回包不采信，`req018-review-77d-timeout.log`），按 review.md 改用严格只读 DSH 子智能体 `reviewer-req018`，在 `3264c43` 发现特别篇/总集篇归类、`2nd/Final Season` 与 `Part` 合集/已有匹配、`BatchMatches` 连字符区间与元数据方括号 3 项，修复 `225c967`；r4 delta 复核发现 Final Season 后集号被季号吞、`2nd Season - 01-12`、裸 `[1080]` 3 项残留，修复 `3b888d9`；最终 delta 复核结论**无阻塞，可合并**，仅余极低概率手选边界（`Final Season 2` 类拼写、`Season - 2` 类带空格连写、空格区间仅提示层 `HasBatch=false`，合集仍列出）。子智能体全程只读（未写文件/未构建/未测试/未改 PR）；日志 .dsh/req018-review-77{a,b,c}.log、req018-review-subagent.log；用量未知。
- 安装版升级与实机启动验收（2026-12-29 20:46，用户要求 DSH 接续）：main `fa7f819` 单文件发布部署到 `%LOCALAPPDATA%\MikuBangumi`；ProductVersion `0.4.12+fa7f81904b2f19d9e56fe42147b0ea51a7d54c2b`，exe 60,108,089 B / SHA-256 `FA2DDC532210D3248BEBF9214A05CEEEA33D221E04F9A5E0A272BD63BA96BC5A`；旧 `0.4.12+a477b14` 备份为 `MikuBangumi.a477b14.rollback`（SHA-256 `FDFEED1564276C1C1CCCB7820EFAA8C86AF53989631AF85683EAA23613228E13`）。同步更新 `使用说明.txt`（0.4.12，SHA-256 `2DE473B26DE7D83BE8AE993500C019B0767622812009FD41D2653FB02D51B77D`）、`.miku-owned-v1` 回执（逐项校验 0 不符）与卸载登记 DisplayVersion（原滞后为 `0.4.12+60c5c39`）。部署前后 state/library/direct-plan/direct-aliases/direct-shadow/direct-speeds/modes/bangumi-info/yuc-* 哈希一致；内置 qB（PID 26792）未重启；新应用启动后进程存活、窗口“米库追番”正常渲染、开始自动同步（`direct-subs.json` 由应用更新：5 个订阅 ID 不变，旧版保存为 `.bak`，同步记录显示蜜柑计划/补搜暂不可用重试）。回滚：以 rollback 覆盖 `MikuBangumi.exe`，并恢复 `.dsh/accept018-deploy/` 的 `使用说明.a477b14.bak`、`.miku-owned-v1.before`、`uninstall-before.json`。
- 未完成/边界：安装版内手动点击「添加磁链 → 搜索 → 预览 → 只选缺集」的实机界面走查未完成（启动后窗口被最小化/外部交互，CUA 按规则未擅自恢复；由发布版 168 DPI 布局探针、Desktop 全量含 `ExerciseCollectionPreview` 隔离 UI 测试与合集/别名专项覆盖）；真实 NYAA 实网检索、真实下载与播放、干净环境安装→卸载全流程未在本轮执行。命名启发式仍有手选兜底（组名前缀、未知发布标签、罗马数字季号等），覆盖 1080p/720p/10bit/4K 尾缀与裸集号；不宣称覆盖全部命名变体。
- 队列/链：`queue.json` 已移除 REQ-018，`last_device=pc-b`，下一项 REQ-019；`chain.ps1 advance` 返回新链 `start`，标题「米库追番｜开发 REQ-019 · OVA、特典、OP/ED 与半集」（REQ-019→REQ-020→REQ-021→REQ-048）。按用户“让 GPT 下次直接进入下次开发”，本轮不接 REQ-019。

## REQ-019 OVA、特典、OP/ED 与半集
[PR #80](https://github.com/KagaMiku39/miku-bangumi/pull/80) · 基线 4316e6a。G1:105–108，B11。沿用最新正片完成后补充、无需等全季的机制。正片入口排除 OVA/OAD、SP、特典、OP/ED 和半集。附加项用 Episode=0 与独立标签，12.5 不占 12/13，兼容旧 012.5；仅片头片尾可免字幕。下载列表正片在前，特典与半集同级，随后 OP、ED，不改变 qB 优先级。参照 [Anitomy 集号解析](https://github.com/erengy/anitomy/blob/HEAD/include/anitomy/detail/parser/episode.hpp) 和[样例](https://github.com/erengy/anitomy/blob/HEAD/test/data.json)，复用现有分类器，未引入第三方代码。未明确匹配的命名不承诺自动补下。
- DSH headless 隔离只读审查 4d8439d（.dsh/dsh019.log，CLI 未返回用量）。复现并修正 CRC 含 ED 和 2.5次元片名误拦；[OP][01] 归一为 OP1，未复现其进入正片的推断。最终 head 的独立复核与合并状态以 PR 回读为准。
- MiniMax-M4 high，api.minimax.cn/anthropic/v1/messages，设计 0 图 292/1752，按显示层分组。截图发现 NCOP 截断，加宽集数列。审图 1 图 1427/1225，初判 12.5 为正片；明确半集分类后同图 1 图 1452/3641，所见排序和列宽通过。日志在任务树 .dsh/m4-design019.log、m4-review019.log、m4-class019.log。
- 隔离验证 Release 构建 0 警告 0 错误，Feed 64、Desktop 1651 通过（.dsh/desktop019.log）。短临时路径解决联接夹具问题；早期星期弹窗断言一次失败，后续全套通过。最终测试截图与审图 SHA-256 一致。未部署，未实网下载。REQ-043 同包安装至卸载、真实重连等证据仍缺，暂不建议外测。

- #81 合并后同步至 1078356。DSH 复核 56db8ff（.dsh/019-synced.log，未报告用量）发现 Special A 片名、[OVA][01] 等分离编号与第2.5回、2.5v2 漏识别，已复现修正。另补 ED 开头的 CRC32。Release 零警告零错误，Feed 67、Desktop 1657 通过（.dsh/desktop019-r4.log）。

- DSH ed9aaec（.dsh/019-r4.log）复核后修复英文和罗马字 2.5 片名误判，按旧任务原始标题兼容 [OVA][01] 裸键，防止换哈希重复补下。未采纳活动特典优先的建议，因需求要求置尾且 QueuePriority.Eligible 不允许拖动 Supplement。Feed 70、Desktop 1658 通过，Release 无警告，.dsh/desktop019-r5.log。

- DSH a930bea（.dsh/019-r5.log）发现 v1.5 误判，已复现并限定半集前缀。Feed 78 通过，Release 零警告零错误，星期选择器偶发断言后原构建复跑 Desktop 1658 通过（.dsh/desktop019-r6.log、desktop019-r6b.log）。

- DSH dd948cd（.dsh/019-r6.log）指出空格分隔版本词及隔画质标签的特典号，已修复并回归。明确按集号前缀识别半集，单独空格不充当集号前缀。Feed 82、Release 零警告零错误，普通桌面星期弹窗断言两次失败，原二进制独立桌面全量 1659 通过（.dsh/desktop019-iso.log），未修改断言。

## REQ-020 多源检索和蜜柑扩展
已完成隔离验证。G1:6,17–21,29–31,58–64,94，D6:9，D7:2,6。比较国内外可信资源、字幕组站与中日英别名；防止错季、钓鱼跳转和单源失败阻断。蜜柑公开检索与个人 RSS 订阅解耦，停订仍能手动搜索。资源站汇总链接和合集入口，磁链添加放下载页。Bangumi、Yuc、TMDB 等元数据与实际下载源区分。

基线 d76c5c0。核对现有入口：公开蜜柑 RSS/Search 不依赖扩展开关、个人 RSS 或追番状态，关键词单独转义；下载页有磁链和合集选集，资源站用固定链接。NYAA 单集与合集共用数字种子地址校验，动漫花园仅从公开条目提取哈希重建磁链，不转发附带网址。AnimeGarden 和蜜柑保留原有动画类型或同哈希校验。SubsPlease、Erai-raws 等仅作浏览器入口，Bangumi、Yuc 等为元数据，未增加自动抓取站点。别名采用既有验证与季号约束。
- 参考 [.NET 跳转处理](https://github.com/dotnet/runtime/blob/main/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/RedirectHandler.cs) 和 [Auto_Bangumi](https://github.com/EstrellaXD/Auto_Bangumi) 的 RSS 路径。沿用内置 SiteGate 及无 Cookie 客户端，关闭共享直连请求自动重定向，同站迁移也需维护固定入口。单源 I/O 及超时降级，其余来源仍可返回。未引入外部代码。
- 隔离验证涵盖带参数的单集链接、错季、日英别名、公开蜜柑、磁链附加地址和部分站点失败。源码树 .dsh/020-before.log 先复现，额外 tracker 改动触发 T1 测试，已撤回。未做真实站点可用性、实网下载及部署验证。REQ-043 同包全流程仍未完成，暂不建议外测。
- Release 构建 0 警告 0 错误，Feed 82、公开 RSS 缓存 8、SiteGate、别名与来源专项 204、Desktop 1669 通过。全量前两次复测分别遇海报与星期弹层断言，未改断言，同一二进制独立桌面复跑通过（.dsh/desktop020-final3.log）。DSH 独立只读复核以本项 PR 冻结 head 回包为准。

## REQ-021 字幕匹配、人声对轴与播放信息
已完成隔离验证，真实片源待验。G1:58–64,81,87,95–99，D7:6。外语或无字幕片源自动匹配中文字幕，选集播放显示来源、字幕组、语言、画质。检验人声对齐、固定偏移、渐漂、不同片头和错版；低置信时可手调、撤销且不覆盖原字幕。简繁转换、本地模型翻译和转写先做可行性评估。查 SubtitleTiming.cs、SpeechAlignment.cs。

[PR #87](https://github.com/KagaMiku39/miku-bangumi/pull/87) · 基线 de9d59f，桌面隔离验收通过，合并以 PR 为准。沿用外语候选校验和手动磁链、合集的完成后匹配。验证同版优先、跨版参考冲突、不同片头、错版、渐漂和选集来源、字幕组、语言、画质。人声比对原先只看各段离全片峰值的距离，渐漂样例误通过。改取六段可信偏移与全片峰值的最大跨度，样例从 160 ms 变为 288 ms，超出 256 ms 时不自动写入，一帧抖动仍通过。
- 「选集播放」和「本地视频」提供字幕调时。低置信候选不落盘，手调须选择本地 UTF-8 ASS/SRT，复用 #20 调时与另存逻辑，重新选择原件和相同偏移即可撤销，已编辑副本不动，重复撤销保留独立备份。播放器中手动加载副本。参照 [ffsubsync 对轴](https://github.com/smacke/ffsubsync/blob/master/ffsubsync/aligners.py)与[测试](https://github.com/smacke/ffsubsync/blob/master/tests/test_alignment.py)、[Subtitle Edit 时间调整](https://github.com/SubtitleEdit/subtitleedit/blob/main/src/ui/Features/Sync/AdjustAllTimes/AdjustAllTimesViewModel.cs)，未复制外部代码。
- 可行性评估：[OpenCC](https://github.com/BYVoid/OpenCC) 可用于简繁文本转换，需保护 ASS 样式、控制码和专名。[whisper.cpp](https://github.com/ggml-org/whisper.cpp) 可离线转写，[Whisper 翻译](https://github.com/openai/whisper#command-line-usage)目标为英文，中文另需评估 [Argos Translate](https://github.com/argosopentech/argos-translate) 等离线翻译包、语对、转译损失与分发许可。未集成，未测硬件负载或译文质量。
- MiniMax-M4 high，https://api.minimax.cn/anthropic/v1/messages 。设计 0 图 222/8000 截断，缩短问题并提高上限后 0 图 78/3384。两个入口空间有限，采用低频独立弹窗和就地反馈。168 DPI 明暗 2 图 1626/5943，采纳输入框边界和待保存文案，备份可恢复故保留撤销语义。复审 2 图 1633/320 未见裁剪或方向错误。日志 .dsh/021-design.log、021-design2.log、021-m4.log、021-m4final.log。
- Release 主程序、DesktopTests、SubtitleTiming 零警告错误，字幕专项 61、交互 24、完整独立桌面 1683 通过。首次隔离目录过短使长路径断言失败，恢复上轮长度后通过。CLI Verify.ps1 的 ASS/SRT 各 190 行及手调撤销通过。约 313 秒本机合成普通话，预设字幕延后 2 秒，Media Foundation 与 Silero 实跑原始峰值 -1952 ms、跨度 32 ms。见 .dsh/021-desktop4.log、021-b-ui.log、021-b-cli.log、021-speech.log。未测真实番剧对白、站点、外部播放器或部署。REQ-043 同包与真实重连证据仍缺，暂不建议外测。
- DSH 隔离只读复核 08c21a2，.dsh/021-dsh1.log，未报告用量。首包缺少界面调用点，已在 Dialogs.cs、FolderPlayback.cs 核实，两入口实际打开和返回均通过。已复现并修正 SRT 正文中的时间和箭头被误判，按字幕块解析，保留坐标、BOM 和换行，拒绝无效时间行。修正后截图与 M4 复审版哈希一致。最终 head 独立复核与合并回执见 PR。日志归档在规范根 .dsh/req021-87/。

**历史工具验收。** [PR #20](https://github.com/KagaMiku39/miku-bangumi/pull/20)（95f2783 → a125387）只改 Tools/SubtitleTiming。低置信自动匹配仍拒绝导出。人工确认固定偏移后用 --shift 另存副本，--undo 仅停用内容与原件加指定偏移完全匹配的副本，保留 .disabled 文件。不能修复漂移、错版或片头变化。

pc-b 冻结提交 Release 构建零警告零错误。Verify.ps1 的 ASS、SRT 各 190 行自动 +3.2 秒匹配均为 100%，正负手调、撤销、已编辑副本和备份冲突保护通过。另测 SRT 跨日、零偏移、正负一天和非法输入均拒绝，提前 1 ms、撤销和原件哈希不变通过。采用源码复核和隔离测试，未调用 DSH。未新增桌面入口，未部署，真实语音、手调交互、播放信息及其余能力仍待验证。

## REQ-022 速度对比、内置 qB 和外部下载器
真实表现待验。G1:7–9,51,70–81,85–91，D1:1。保留原带宽配置，在相同资源和条件下对比米库、独立 qB、迅雷、比特彗星，区分元数据等待、可用做种、活跃并发与持续吞吐。外部接管要说明控制边界。内置 qB 后台运行、暂停和恢复状态一致，无可暂停项应置灰，避免重复弹窗。实网测试使用另行确认的范围。

**离线复核、口径固定与一处暂停状态修复；实网对比待用户另行确认范围。** 2026-12-29 在 main `d7cbfe3` 复核并修复：`UpdateDownloadControls` 的恢复按钮原在 `Paused&&!running&&HasDownloadWork()` 时显示；全局暂停后逐个“暂停所选”会把对应 hash 移出 `prefs.Resume`，但 `HasDownloadWork()` 仍为真，按钮继续显示可点击的“继续下载”而点击只清全局暂停、不恢复任何任务。现仅 `Paused&&!running&&prefs.Resume.Count>0&&HasDownloadWork()` 时显示恢复按钮（完成/无法恢复的任务不会留下可点击的“继续下载”）；`PauseConsistencyTests` 2 项断言覆盖（全局暂停记录两个运行任务；恢复集合清空后按钮禁用且不再称“继续下载”）。Desktop 全量 1391 项通过（原 1389 + 2 项断言，`req022-green.log`）；`MikanDesk` 与 Desktop 测试工程 Release 构建均为 0 警告 0 错误（`req022-build.log`）。`--opening-check background/first` 均 exit 0：静默启动保持隐藏、首次/重开无白块（`req022-opening.log` 本机忽略；该探针早于 9565c5b 的暂停条件修改与之后一行补充，仅覆盖启动/重开，暂停条件由全量测试覆盖）。已离线核对：内置下载器暂停/继续只处理 hash 与目录匹配且非 `ExternalJobs` 的任务；全局暂停保留单独暂停任务、qB 重启后按真实运行态显示并可再次暂停、手动同步只恢复全局暂停任务；无可暂停项时按钮置灰、空暂停不生效；自动同步开关只停自动同步/自动追更，手动/F5 不受限；严格暂停会暂停内置活跃任务并拦截添加/启动/源查询，不影响外部程序；迅雷/比特彗星三条路径——自动/批量（只用已校验种子，登记 `ExternalJobs` 后不轮询/暂停/重试/校验外部任务；仅内置 qB/已记录去重，不查询外部客户端既有任务）、手动“外部下载…”（`ClientHandoff` 只复制磁链/目录/导出 TXT 且不改内置队列）、受管“换下载器…”（停止→备份/Relocate→外部发送→`ExternalJobs`→失败回滚，可由 `ReturnJob` 换回内置；qB 备份任务仍显示“备份 X% · 外部”但不参与内置控制）。测量口径（同资源/同网络/同限速并发、至少 3 轮交替、元数据等待/首字节/稳定区间吞吐/完成时间/上传/失败分开、脱敏原始样本、不以单次峰值验收）与外部控制边界见 [速度对比与外部下载器边界](workbench/docs/speed-and-external.md)。**未做**真实四客户端速度/并发/上传/失败对比，未启动真实 qB 全链路/迅雷/比特彗星，未部署安装版、未改网络或账号；真实资源、时段、流量额度与调用已安装外部客户端需用户另行确认范围。取得样本前保留“真实表现待验”，不宣称更快。

2026-12-30 REQ-050 取代上段旧恢复条件。空闲且无同步对象可置灰；已全部暂停时即使恢复集合为空仍显示「继续全部」，单项启停和 F5 均不能解除暂停。其余内置 qB 边界与测试记录保留。

## REQ-023 断网、代理和隐私
2026-12-28 pc-b，基线 eae283a，代码与隔离验收 371cda5，[PR #45](https://github.com/KagaMiku39/miku-bangumi/pull/45)（合并状态以 GitHub 为准），未部署。[路径、实验及回退](workbench/docs/network-recovery.md)。已复现回环可用时把 qB 未监听计入不限速样本，已修复并加入 Windows 切网重采样、计划计时保护、临时检索故障退避和严格暂停。默认分流与显式代理故障、重启保留暂停通过隔离验证。实际断网原因、热点负载、DHT 与 VPN 出口待实机核实，保留原限额。Release 构建通过，Desktop 1338、Downloader 41、SwitchRecovery 54、Feed 49、SiteGate、TorrentGuard 171 通过。回收站符号链接仍缺权限。

原始线索 D2:2，G1:114,118。明确代理超时、国内网络同时中断和恢复时各路径实际行为。分开检查元数据请求、资源检索和下载客户端，不能把系统代理等同于所有流量保护。用隔离环境验证，给出清晰状态和可选失败策略；不要记录真实地址、订阅链接或凭据。

**P1 风险，隔离开发完成，现场原因待核实。** 用户报告断网，需排查切换 Wi-Fi、手机热点时下载占用代理流量或连接资源的可能性。尚不能认定是代理、远端端口耗尽或本程序引起。排在 REQ-003、014 之后，先验证再调参。

- **检索与传输分开。** 不要求自建服务器或公网 IP。元数据、搜索、订阅和种子描述文件可按既有配置使用代理，支持直连可用的来源。默认以本地运营商网络直连下载和上传视频，禁止因直连失败、切网或重启而自动改走检索代理。直连不保证对端在国内，也可能向其他节点暴露网络出口 IP。保留用户明确的代理、VPN、网卡绑定和禁止直连策略，不暗中绕过或覆盖。已有配置冲突或严格模式无法确认路径时先暂停相关传输并提示选择。
- **按路径核实。** 分别检查检索 HTTP、本机 qB 控制、Tracker/DHT、Peer 和 Web Seed。区分应用代理、系统代理、VPN/TUN 与实际出口。显示已知配置和未知项，不能凭本机控制地址、代理开关或能搜到结果宣称视频直连。可选严格节流模式，避免未确认的大流量传输。
- **切网和恢复。** 区分普通 Wi-Fi、计量连接和未知网络，热点不一定标注为计量网络。允许手动选择节流或暂停。测试全速与保守档的并发连接、活跃任务、上传量、重试峰值及对正常上网的影响，按实测确定限制。网络变化时复核策略、退避重试，保留进度和用户暂停，不因断网误判坏种、重复添加或误停原任务。
- **隔离验收。** 用可控测试代理、本地模拟源和合成文件，对照无代理、仅检索代理、显式全局代理、代理单独失效、全断网、Wi-Fi 与热点往返及重启。核对代理侧分路径字节数和连接数，默认直连场景检索可用代理且视频上下行经检索代理为零，直连失败不偷偷回退。分别记录峰值连接、错误类别、恢复时长及文件状态，禁止收集真实网络标识、地址、链接或凭据。无法验证的外部路由明确标为未知。

现状依据（ad8a95c）：Feed.cs 有直连和系统代理路径，Downloader.cs 的回环 API 禁用代理，全速连接上限为全局 1000、单任务 200，保守档为 200、40。这些是配置上限，不能推算实际并发或代理用量。参考 [.NET 默认代理](https://learn.microsoft.com/en-us/dotnet/api/system.net.http.httpclient.defaultproxy)、[qBittorrent 代理选项](https://github.com/qbittorrent/qBittorrent/wiki/Explanation-of-Options-in-qBittorrent#proxy-server) 和 [libtorrent 连接设置](https://www.libtorrent.org/reference-Settings.html#proxy_peer_connections)。

## REQ-024 安装向导、自启和版本一致性
已有历史测试，当前整合版未发布。按 [REQ-041 设计](workbench/docs/remote-updates.md) 先验现有 Wizard 与旧版本保留数据升级，沿用桌面和自启入口。G1:19,25,65,67,83–87，D1:2–4，M:8–12。路径和组件选择简洁；核心与内置 qB、可选 PotPlayer/VLC/迅雷/比特彗星评估离线打包和再分发许可。验收升级保留订阅与媒体、桌面与自启指向同一版本、后台定时同步、无重复进程、回滚和卸载可控。正式发布前给简短操作步骤和版本依据。

2026-12-29 pc-b 复验并修复，[PR #60](https://github.com/KagaMiku39/miku-bangumi/pull/60)（合并状态以 GitHub 为准），**未部署安装版、未实机安装/卸载、未触碰真实用户数据**。基线 `main` `3088f20`；按 [REQ-041 设计](workbench/docs/remote-updates.md) 与 `使用说明.txt` 复验现有 Wizard 的路径/组件选择、旧版本原地保留数据升级、桌面与登录自启入口、版本标签、回滚与卸载脚本。最终 head 的 Release 构建 0 警告 0 错误（`req024-final-build.log`）；Desktop **1476** 项通过（基线 1471 + 5 项新断言，`req024-final-desktop.log`；基线 `req024-baseline.log`）；隔离安装器事务 **22** 项通过（基线 18 + 4 项新断言）及卸载媒体检查、自启快捷方式识别检查、版本一致性检查通过（`req024-final-installer.log`）；LoginShortcut **43** 项、SwitchRecovery **54** 项通过（`req024-final-login.log`、`req024-final-switch.log`）。红测：修复前隔离安装器 18 项既有断言通过后首条新断言 `pre-existing identical payload file is recorded as owned` 失败（`req024-red-installer.log`）；Desktop 1471 项既有断言通过后 `Host.Configure()` 对大小写变体 `anime` 抛 `InvalidDataException`（`req024-red.log`）；新增版本标签检查对旧 `使用说明.txt` 0.4.8 失败（`req024-red-guide.log`）；其余新断言在首条失败后未逐一红测，以绿测与源码对照为证。

修复（同一 PR，均在 REQ-024 验收范围内）：1) **下载目录大小写与重启/自启**：`Host.SetRoot` 原按 `OrdinalIgnoreCase` 接受 `anime` 等末级名并原样写入 `library.path`，`Host.Configure` 却要求精确 `Anime`；用户在设置/托盘选择或新建小写 `anime` 后当次运行正常，但下次启动（含登录 `--tray` 自启）抛 `InvalidDataException` 而启动失败。现 `SetRoot` 统一写入 `Anime` 规范拼写，`Configure` 对末级名大小写不敏感（兼容旧版本写下的变体，仍拒绝其他名称/UNC/根目录/重解析点）；回归 5 项（旧变体可加载、保存规范拼写、重启读回、非 Anime 拒绝且不改动、Configure 仍拒非 Anime）。2) **安装归属记账**：`Commit` 对目标中已存在且与包内哈希一致的文件执行 `continue` 而未记入 `.miku-owned-v1`；旧式无清单升级或新装到已有同内容文件的目录时这些文件不会记入清单，下一版本该资源变化时更新被拒（`已有文件与安装记录不同`）且卸载残留。现同内容文件与已匹配快捷方式都会记入归属，旧式无清单原地升级也纳入；回归 4 项（预存同内容文件记入归属、后续版本可更新；旧式升级同内容文件记入归属、后续版本可更新）。3) **卸载自启清理**：自启快捷方式可由桌面端设置创建/重写（字节与哈希异于安装器回执，甚至不在回执内），原卸载只按回执哈希删文件，会遗留指向已删除 exe 的启动项。现 `Uninstall.ps1` 新增 `Test-MikuOwnedStartupShortcut`：仅对纯文件、非重解析点、目标等于本安装 `MikuBangumi.exe` 且参数 trim 后为 `--tray` 的启动项 `米库追番.lnk` 追加删除；目标或参数不匹配的外来同名项、普通文件/目录/重解析点/不可读项保留（仍指向本安装且参数为 `--tray` 的同名项按产品自启项清理，包括不在回执内或仅改图标/描述/工作目录的项）；隔离测试覆盖自有/外来目标/其他参数/带空白参数/普通文件/缺失/目录 7 种。同时补齐卸载数据清理：`personal.new`（个人 RSS 加密临时文件）、`pack-holds.json` 与 `.corrupt` 后缀（主数据损坏备份）。4) **版本标签一致**：随包 `使用说明.txt` 标题原为 `0.4.8` 而程序 `Version` 为 `0.4.12`；现同步为 `0.4.12`，并在 `Isolated.ps1` 增加版本一致性检查（读取 csproj `<Version>` 与说明首行，源码级）。

验收对照：升级保留订阅与媒体 → 既有事务断言（`state.json`/媒体字节不变、`library.path` 字节含 BOM 保留、显式新库保留旧视频）加本次归属记账回归；桌面与自启指向同一版本 → 事务断言两快捷方式都指向 `Target\MikuBangumi.exe`、仅启动项带 `--tray`，`LoginShortcut` 43 项（目标/参数/工作目录/幂等/外来与重解析点保护）与本次卸载识别；路径与组件选择 → `CheckPath`/`CheckAnimePath`/`CheckSeparate`（拒绝非空目录、嵌套媒体、非固定磁盘、重解析点），安装器与 `Host` 均规范 `Anime`，组件清单未改；后台定时同步 → `AutoSync` 默认 true、`ExerciseAutoSyncSwitch` 既有断言、`--tray` 静默启动与 `LoginResume` 既有断言（本次未改、未实机）；无重复进程 → 既有单实例互斥体 `Local\MikanDesk.Kaga.01`（`Program.Main`）与安装器“运行中/文件被占用阻止替换”逻辑（无进程级自动化测试、未实机）；回滚 → 既有事务断言（新装失败清理、升级后注册失败恢复原字节含 BOM/注册表原值、预检失败不动安装）；卸载可控 → 既有事务/媒体路径检查加本次自启识别与数据清理回归，未执行完整卸载。

独立只读复核（DSH 子智能体，固定 head/base/PR，只读源码、日志与 GitHub GET，未运行构建/测试、未写文件）：第 1 轮（head `75a1f07`）：**无阻塞，可合并**。确认 4 处修复逻辑与范围成立（`75a1f07` 相对实测 `a117194` 仅 `requirements.md` 一行；worktree 干净、main/队列基线未变、开放 PR 仅 #60，台账/PR 计数与日志一致）；建议/指出（均不阻塞）：① 卸载不看回执会清理任何仍指向本安装且参数为 `--tray` 的同名登录项，含用户自建或仅改图标/描述/工作目录的项，原“被改项保留/用户自建仍保留”表述过宽；② 旧式已有 `Uninstall.ps1` 的拒绝仅适用于内容不同，且旧式目录已有内置 qB 时不纳入回执；③ 版本一致性检查仅源码级、子串匹配，不能保证 `PublishDir`/安装包内说明；④ 未直接断言已有匹配快捷方式写回执，卸载识别对重解析点/引号/大小写/相对目标未专项测试；⑤ baseline `LoginShortcut` 43 无单独命名日志。处理：①②③⑤ 已在台账/PR 文案收窄或注明；④ 列入残留；仅改文案（台账/PR），无生产代码变化。第 2 轮（head `b9b4754`）：**无阻塞，可合并**；①–⑤ 已落实，计数与日志一致、PR 正文与本地一致；仅建议把“安装器只接管‘勾选且不存在的快捷方式’”精确为“常规 Wizard 对已存在同名快捷方式不传目录、不覆盖；传入的已存在且目标/参数匹配项保留字节并记入回执”，已据此收窄；仅文案变化，最终文案 head 交同一只读复核者确认。

未验证/残留（本次未扩大范围）：`Tests/Installer/Sandbox.ps1` 需在 `WDAGUtilityAccount` 的 Windows Sandbox 与 `C:\Kit` 下运行，本机不可用，未执行；本次对 Sandbox.ps1 的补充（应用重写自启链接后卸载、`personal.new`/`pack-holds.json`/`state.json.corrupt` 清理）仅做 PowerShell 语法解析、未经实跑。`Build-Installer.ps1`/`Prepare-Engine.ps1` 未执行（仓库无发布目录与四组件官方安装包），未生成安装包，未部署安装版、未真实安装/升级/卸载/登录重启；真实注册表 `DisplayVersion`=exe `ProductVersion`、快捷方式实际字节、登录后后台定时同步与 `ResumeAtLogin`、无重复进程、回滚与卸载的实机结果仍待按 Sandbox 或用户环境补验。`personal.new`/`pack-holds.json`/`.corrupt` 清理仅经代码审查与脚本语法检查。可选组件离线打包与再分发许可：本次未改组件清单、哈希/证书固定或 qB 源码/许可文件；四组件许可证的独立再分发评估未在本次完成（仍为官方安装包按固定哈希/证书调用），发布前需确认。`Uninstall.ps1` 保持 UTF-8 BOM 以兼容 Windows PowerShell 5.1。使用说明版本一致性检查仅比较源码 `MikanDesk/使用说明.txt` 与 `MikanDesk.csproj` 的 `<Version>`（子串匹配，非实际 `PublishDir` 或安装包内文件），陈旧发布目录或相似版本号可能漏检，打包阶段仍需核对；卸载自启识别对重解析点、引号、大小写、相对目标由源码保证、未专项测试；安装器未直接断言“已有匹配快捷方式写回执”。常规 Wizard 对已存在同名快捷方式不传目录、不覆盖；传入的已存在且目标/参数匹配项保留字节并记入回执。旧式无清单升级遇到内容不同（哈希不同）的已有 `Uninstall.ps1` 仍拒绝替换并保留原文件（字节相同的按同内容文件记账）；旧式目录已有内置 qB（`hasEngine`）时仍保留 qB 且不纳入回执；卸载自启清理不看回执，目标或参数不匹配的外来同名项保留，仍指向本安装 exe 且参数 `--tray` 的同名登录项（含用户自建或仅改图标/描述的项）按产品自启项清理；`show.flag`/单实例互斥体在多份不同目录副本并存时不会把第二份的显示请求送达第一份（正常单目录安装不受影响，未改）。同链后续 REQ-043 未在本项处理；未改队列顺序/主控/路由/网络/账号/凭据/安装版。

## REQ-025 数据持久化和可恢复性
已有修复，待回归。D1:1,4–6，D5，B16–19、B25。历史旧版出现空订阅、损坏配置和任务与订阅不一致。测试首次写备份、显式 null、半写入、主备均坏、重启及迁移。错误可见，不能拿空集合覆盖有效数据；一次性下载不自动变成订阅。仅使用合成或隔离副本。查 5e3acb2、efc6f80、46b107c。

**本地备份/校验补齐与回归通过（含两轮独立只读复核后的设置保存修复与测试补强）；未部署、未触碰真实用户数据。** 2026-12-29 在 main `b140fd0` 复核并回归既有持久化修复：`4d5d441`/`f46e68e`（library/modes 损坏主文件从备份恢复）、`c1b3302`/`d21dd45`/`d461f47`（state/direct 首次保存建备份、读取有效主文件回填缺失备份）、`5e3acb2`/`efc6f80`（state/direct 拒绝显式 null 嵌套字段）、`46b107c`（直接同步部分源错误保留，另见 REQ-013）。仍发现四处同源缺口并修复（分支 `pc-b-dsh-req-025`）：1) `library.json` 只校验根为对象，集合字段的显式 null 会通过加载，随后在 `prefs.Resume`/`ManualThrough`/`Requested`/`Unsubscribed` 解引用处 NRE；`LibraryPrefs.Load` 现拒绝这些 null、集合内 null 元素/值以及 `CalendarSource`/`Player`/`Engine` 的显式 null（后三者与 `ExternalJobs` 值当前无解引用，仅按统一“显式 null 即损坏”策略拒绝）并回退备份，缺省字段仍保留默认值以兼容旧文件。2) `library.json`/`modes.json` 漏了 state/direct 已有的首次保存备份与有效主文件回填（首次保存后主文件一坏就无备份）；`LibraryPrefs` 与 `ModeConfig` 现首次保存同时写主文件和备份，读取有效主文件时回填，`ModeConfig` 双坏回退默认时写 `同步记录` 提示。3) 备份维护仅检查存在不检查可用：主文件有效而备份损坏时不修复，后续主文件损坏会双坏；`State`/`DirectStore`/`DirectPlanStore`/`LibraryPrefs`/`ModeConfig` 的备份回填/维护现校验备份可读，损坏则以当前有效主文件重建；`library`/`modes` 主备均坏后回退并保存时，除保留 `.corrupt` 外也把新有效主文件写入备份，避免下一次主文件损坏又双坏。4) `state.json` 的 `Covered`/`Blocked` 含 null 元素、`ExternalJobs` 值为 null 可通过校验；`Covered` 的 null 元素在 `ClearPending`（`Sync.cs:125` → `Covered.RemoveWhere(k=>k.StartsWith(...))`）抛 NRE，`Blocked` 的 null 元素在恢复追踪（`Dialogs.cs:57-62` 对 `id=null` 调 `Unsubscribed.GetValueOrDefault(id)`/`Remove(id)`）抛 ArgumentNullException，`ExternalJobs` null 值当前无解引用仅防御；`State.Load` 现拒绝三者。5) 复核阻塞项：设置对话框 `SettingsUI.cs:151` 以 `new ModeConfig(...)` 重建对象会丢失私有 `recovered` 标志；此前保存会按 `recovered=false` 把损坏主文件移入 `modes.json.bak` 覆盖有效备份且跳过 `.corrupt`/备份修复。现 `ModeConfig.Save` 不再只信该标志，而是同时检查磁盘主文件（`LoadFile(FileName)==null` 即视为损坏主文件）：保留 `.corrupt`、不覆盖仍有效的旧备份并调用 `EnsureBackup`；未改 `SettingsUI.cs`。未改队列顺序、主控、路由、网络、账号或安装版；既有 46b107c 部分错误逻辑未改。

红→绿回归：新增 `Tests/Desktop/PersistenceRecoveryTests.cs` 并在 DesktopTests 末尾调用。修复前把首轮测试放到 main `b140fd0` 的 worktree 运行，新测试插入点之前的 683 项既有断言全部通过后，首条新断言失败（`req025-red.log`：“the first library-preferences save creates primary and backup”）；修复后首轮 Desktop 全量 1433 项通过（1391 + 42 项新断言，`req025-green.log`）。独立只读复核（第 1 轮）指出设置对话框重建 `ModeConfig` 丢失 `recovered` 的阻塞后，追加上述第 5 项修复与 9 项回归断言（`eb8698b`）：Desktop 全量 **1442** 项通过（1391 + 51 项新断言，`req025-green2.log`），Release 构建 0/0（`req025-build2.log`），相邻 Feed 49、SwitchRecovery 54（`req025-adjacent2.log`）。第 2 轮增量只读复核对 `eb8698b` 结论**无阻塞**，仅建议补强 2 条“无主文件恢复保存”断言并补 rebuilt+双坏等组合路径；遂追加 5 项断言（仅测试与台账，生产代码与 `eb8698b` 相同）：最终 Desktop 全量 **1447** 项通过（1391 + 56 项新断言，`req025-green3.log`），`MikanDesk` 与 Desktop Release 构建 0 警告 0 错误（`req025-build3.log`）；生产代码自 `eb8698b` 未变，`req025-adjacent2.log`（Feed 49、SwitchRecovery 54）仍适用；基线 1391 项见 `req025-baseline.log`（日志均在本机 `.dsh/`，不入 Git）。注意：红测只直接证明首条新断言在修复前失败（测试遇首条失败即中止），其余新增断言未逐一在修复前独立执行，以修复后全量通过、源码对照与第 2 轮复核的区分性/回归分析为证据；`req025-green.log`/`req025-build.log`/`req025-adjacent.log` 属于首轮 head 证据，`green2`/`build2`/`adjacent2` 属于 `eb8698b` 证据，最终以 `green3`/`build3` + `adjacent2` 为准。新增覆盖：library/modes 首次保存建双份、有效主文件回填缺失备份、截断（半写入）主文件回退备份、主文件有效时修复损坏备份并使下一次主文件损坏可恢复、主文件有效时保留稀疏但有效的旧备份不覆盖、恢复时主文件缺失后保存仍写双份（删除主文件后从备份读回新值验证，library/modes）、双坏时安全默认/保留损坏文件/记录错误（记录断言按新增日志行校验，避免被前序同文日志预先满足）、双坏恢复保存后再次主文件损坏仍可从修复后的备份恢复；library 显式 null 的 8 个字段与 4 类集合 null 元素均回退备份、缺省字段保留默认；state 的 `{}` 结构空主文件被拒绝、`Covered`/`Blocked`/`ExternalJobs` 显式 null 回退备份、稀疏旧备份不被覆盖、截断主文件回退、主文件有效时修复损坏备份、主备均坏拒绝加载为空状态且不改动两份文件；direct-subs/direct-plan 主文件有效时修复损坏备份与保留稀疏旧备份、主备均坏拒绝加载并保留两份文件、读取有效主文件回填（既有 `DirectStoresFirstSaveBackupTests` 覆盖）与损坏首份回退（既有）；modes 模拟设置对话框用 `new ModeConfig(...)` 重建后保存，断言损坏主文件进入 `.corrupt`、旧有效备份仍可用、再次主文件损坏可恢复，重建对象在主备均坏后保存仍保留 `.corrupt` 并重建备份，仅备份损坏且无主文件时保存重建主备且不生成 `.corrupt`（随后主文件再损坏可从重建备份恢复）。既有回归全部通过：state/direct 显式 null（`PersistedStateNullTests`、`PersistedNullFieldsTests`）、library/modes 损坏恢复（`LibraryPrefsRecoveryTests`、`ModeConfigRecoveryTests`）、首次备份（`StateFirstSaveBackupTests`、`DirectStoresFirstSaveBackupTests`）、直接同步部分错误（REQ-013 `SearchErrorTests` 等）、重启保留（`Phase54DailyCatchup`、`CalendarDownloadTests`）、任务与订阅清理一致（`UnsubscribeIntentTests` 两条、`SeedAddTests`/`DirectAddTests` 的 `DirectAddIntents` 持久化与超时/丢包恢复对账）、一次性下载不自动成为订阅（`SyncAcceptanceTests`“one-off latest downloads only the current episode without creating a subscription”及“manual sync never promotes a one-off task into a followed subscription”、`CalendarDownloadTests`）。

验收对照：首次写备份 → state/direct 既有 + library/modes 本次；显式 null → state/direct 既有 + state 集合项/library 本次（modes 为值类型/enum，非法值经 `LoadFile` 校验回退，既有 `ModeConfigRecoveryTests` 覆盖越界）；半写入 → state/library/modes 本次截断测试 + direct 既有畸形主文件测试；主备均坏 → state/direct 拒绝加载且保留文件、library/modes 安全默认并记录/保留损坏副本（主文件缺失+备份损坏时重建主备、无 `.corrupt` 可留）；重启 → 恢复保存后重新 `Read`/`Load` 的循环断言、从备份读回新值、重建 `ModeConfig` 后保存再损坏的恢复断言与既有重启测试；迁移 → 缺省可选字段保留默认（state/direct 既有、library 本次、modes record 默认值；`new State` 旧任务 `Origin=Legacy` 既有测试）；错误可见 → library 双坏 `同步记录` 既有、modes 双坏本次新增记录、state 双坏启动失败弹窗（既有）；空集合不覆盖有效数据 → state `{}` 主文件被拒并回退备份、主文件存在且损坏时保存保留 `.corrupt`、有效主文件不覆盖稀疏但有效的旧备份、备份从有效主文件修复；一次性下载不自动变成订阅 → 上述既有测试。仅使用合成/隔离临时目录，未触碰真实用户数据、真实订阅/下载器/网络、账号凭据或安装版。

残留与观察项（本次未扩大范围）：`state.json` 主备均坏时 `State.Read` 直接抛出异常（启动弹窗只显示类型名，不自动用空状态启动，两份文件保持原样）；`DirectStore`/`DirectPlanStore` 在主文件损坏且无备份时抛 `InvalidDataException("…损坏且无可用备份")`，而在主备文件均存在但都损坏时由 `ReadFile(Backup)` 抛出的备份校验异常（`JsonException` 或不带该消息的 `InvalidDataException`）原样冒泡；二者均在静态加载阶段被包成 `TypeInitializationException`，用户侧只见异常类型名（`Sync.Explain` 默认分支）；均选择“安全停下、不拿空状态覆盖”的行为，本次只加测试固定该语义，未改错误提示文案或启动流程。`direct-subs.json` 的合法空对象 `{}`（全部退订后的正常状态）与历史“空订阅”损坏无法区分，现有保护依赖主文件校验、备份轮换与损坏拒绝加载，不把合法空订阅当损坏。`EnsureBackup` 修复备份与备份写入（首次保存 `File.Copy(tmp,Backup)`、双坏恢复后重建）失败时沿用既有 state/direct 模式：修复失败静默忽略；首次保存的备份写入失败会使本次保存失败（与 state/direct 既有行为一致，磁盘满/只读/被占用时未加用户提示），本次未改。主文件缺失且备份损坏时保存直接重建主备，不生成 `.corrupt`（没有损坏主文件可留，仅损坏备份被覆盖）；只有主文件存在且损坏时保留 `.corrupt`。`46b107c` 的部分源错误保留逻辑未改；其余缓存类文件（`bangumi-info.json`、`direct-shadow.v1.json`、`direct-speeds.json`、`pack-holds.json`）为可重建缓存，另有既有容错测试，不纳入主数据备份体系；真实用户副本的升级迁移与安装版重启仍需后续实机/用户验收，本项仅完成本地隔离回归与代码修复。

## REQ-026 隔离测试、真实验收和交付节奏
持续要求。每轮基础功能收尾按 REQ-043 核对并主动报告外测就绪程度。G1:67,87–89,102–128，D4、D5、D7，M:9,18,27,62。先自测到稳定再集中交用户验收。记录版本、步骤、预期、观察、失败样例和回退点；区分模拟、真机和用户确认。覆盖多源、连续更新、启动恢复、极端队列、低速、DPI、跨屏和主界面卡顿。旧 Tests/Feed 曾缺 DirectRelease 引用，Tests/Recycling 曾受目录联接环境影响，单独重跑核实，不能用桌面测试代替。历史实际操作授权不自动续用。

**隔离工具和万项队列回归已合入，整体验收待完成。** [#21](https://github.com/KagaMiku39/miku-bangumi/pull/21)（68a107b → 42810a3）仅增加测试和工具。pc-b，Windows，SDK 10.0.405，回退基线 744cc8f。冻结版 Feed 缺 DirectRelease，Desktop 被人工中止，均未计通过。预合并 0475e9f 与合入树一致。按 [隔离步骤](workbench/tools/run_isolated.md) 复跑，Python 全量 23 项通过，含 #14 的 Feed 49 项通过，独立构建目录复核结果一致。Desktop 1316 项通过，含 128 部、10240 个队列位置和波次。

- Recycling 在 Program.cs:64 创建符号链接时仍报缺特权 IOException，运行器总退出码 1。仓库外仅替换为目录联接的对照通过 44 项，未操作回收站。仍需有符号链接权限的隔离环境跑原测。
- [T2 历史首轮](https://github.com/KagaMiku39/miku-bangumi/pull/14#issuecomment-8133628664) 整季首批实际 21 个任务、3 个待核对项，同二进制复跑 22+2。本轮 22+2，最终 24 个唯一任务。偶发差异待调查，保留原断言，复现时记录第 11 集写入阶段、异常和待核对键。未部署，万项重启去重、DPI 跨屏、交互卡顿及用户验收待测。

## REQ-027 本地库、播放和追番边界
待复验。G1:67,81,94,99,123，早期历史验收。我的番剧可打开目录、扫描已有视频、按文件夹浏览和选集播放；处理重复集号、未完成文件、重扫和缺失记录，避免错误删除。取消追番、停止任务、删除媒体分开，操作后给反馈。播放页与列表一致，不因后台刷新丢失选择。

2026-12-28 单集播放失败见 REQ-044，批量取消追番见 REQ-046。两项分别验收，不合并修改。

2026-12-29 pc-b 复验并修复，[PR #59](https://github.com/KagaMiku39/miku-bangumi/pull/59)（合并状态以 GitHub 为准），**未部署安装版**。按台账逐项复验本地库扫描、按文件夹浏览与选集播放、取消追番/停止任务/删除媒体边界、播放页与列表一致性；桌面 Release 零警告，Desktop **1471** 项通过（基线 1447 + 24 项新断言，`req027-green2.log`），SwitchRecovery 54 项通过（当前 head，`req027-adjacent2.log`）。发现并修复 4 处同范围隐性边界问题（红测 `req027-red.log`：1278 项 ok 后首条新断言失败；仅直接证明首条，其余以修复后全量与源码对照为证。独立复核第 1 轮指出原“空白分隔集号”改动会抢占 `Mob Psycho 100 [1080p] - 01`、`Season 2 [1080p] - 06` 等旧模式本可正确识别的编号，已整项撤回并复测）：
1. **多选播放选择器拒绝本地视频**：`Dialogs.cs` 的 `Pick` 只看 qB 任务 `progress>=1`；本地视频无 qB 任务，列表列显示“已下载”，双击/“播放所选”却弹“这集还未下载完成。”，而单选番剧“选集播放”把本地视频视为可播放。现 `Pick` 将 `Job.Local==true` 与 `progress>=1` 同等视为可播放，与列表/单番播放一致；回归 1 项。
2. **本地记录被当作追番**：`IsFolderCard`（12 位、1 开头 id）的本地文件夹卡原先进 `Shows()`；历史扫描还会把匹配到蜜柑条目的本地记录保留为非 12 位 id（如 4058），同样被当追番：选中后“取消追番”可用并进入蜜柑“退订”窗口（列出本地记录、拼蜜柑链接，“已退订，移到回收站”对本地记录必然中止）；与真实追番多选时还按 `picked.FirstOrDefault()` 预选错误番剧。现 `LocalOnlyShow` 以“该 id 的可见剧集全是本地视频”识别本地记录（覆盖文件夹卡与旧式本地 id）；`Shows()` 与下载选择器回退排除仅本地记录；`UpdateSelection` 仅在选中含非本地记录时启用取消追番；`Unsubscribe` 蜜柑分支忽略选中的仅本地记录，纯本地选择提示“本地视频不是追番订阅，可在下载列表删除记录。”（不改记录/文件），混合选择只对真实追番打开退订并按真实目标预选，目标不在可退订列表时提示；回归 12 项（文件夹卡非订阅/按钮禁用/拒绝且保留，真实追番混合仍可取消/预选正确/关闭不改状态，旧式本地 id 非订阅/按钮禁用/拒绝且保留，文件夹+直连只针对直连且取消保留，仅本地记录时下载选择器保留本地视频引导提示）。
3. **回收“未回收”反馈计数失准**：原逻辑只要该批 `count>0` 即 `unverified-=batch.Count`，把缺失文件、部分文件缺失或读不到清单的任务也当成已回收，状态栏漏报“未回收”。现 `RecycleBatch` 记录每条记录自己的文件清单，`Recycling.SendEpisode` 返回实际移动的文件；`Verified` 仅当记录期望的全部文件（`!qB` 未完成文件按原名匹配）都移动才计入；`RemoveDownloads` 按记录扣减，`Removal.Summary` 文案与语义不变；回归 7 项（仅本记录文件移动才核实、全部移动、零移动、缺伴生文件、未完成文件名、无可读清单任务不被同批连带核实、部分回收反馈文案）。
4. **库根散放视频阻断其他番剧目录回收**：`ReadManifests` 原按目录包含判断共同目录占用；扫描到库根散放视频（“本地视频”卡，`Folder`=下载根）后，它与任意番剧目录 `Overlaps` 且 `!Same`，之前所有番剧目录勾选“同时移到回收站”都被整批跳过、文件静默保留并显示“未回收”。现本地记录按实际文件（`Folder`+`FileName`）判断是否位于待清理目录：根散放文件不再阻断其他番剧目录，确实位于该目录或其子目录的本地文件仍保守阻断，非本地任务仍按目录重叠保守处理，同目录未选中的本地文件（含畸形清单）继续留在保护清单，未登记文件不进入清单、不移动；回归 3 项（有根散放记录时番剧目录仍产出仅含 01.mkv 的批次，02.mkv 受保护、散放.mkv 不进入批次或保护清单；每条移除记录保留自己的清单；按清单核实只在记录自己的文件移动时计入）。
其余验收对照（未改代码，既有回归加新测试通过）：扫描只补录、隐藏/链接/空文件/未完成 `.!qB` 跳过、跨季与同集多版本保留各自文件名、重扫不改已有记录（`ExerciseLocalFolders`）；按文件夹浏览/上一级返回并播放嵌套真实文件、打开目录、无视频文件夹（`ExerciseLocalFolders`）；已登记任务文件不误录为本地、未知目录保守跳过（`ScanLocalAnime` 既有逻辑未改）；直接追番“取消追番”默认保留任务与文件、勾选才回收核对过的文件、取消保留均反馈（`ExerciseUnsubscribeFailure`、`ExerciseUnsubscribeDirectIntentCleanup`、`ExerciseCalendarUnfollowDirectIntentCleanup`）；错误/缺失行移除不改无关文件、清单失败保留文件（`ExerciseBrokenRows`）；选集播放单击不退出并按真实文件播放、画质/字幕信息一致（`CalendarDownloadTests`）；我的番剧卡片增量刷新保留句柄/滚动/多选，空白点击清选不滚动（`CalendarDownloadTests`）；下载列表刷新保留多选（`DesktopTests`）。

独立只读复核 2 轮（DSH 子智能体，固定 head/base/PR/日志，只读）：第 1 轮（head 7880097）1 项阻塞 K1（空白集号新分支抢占旧模式编号）已整项撤回并复测；第 2 轮（head 5f9e091）**无阻塞、可合并**，指出旧式本地记录与真实任务同 id 仍会被 `RemoveSeries` 守卫拒绝、未选中的同目录畸形本地清单只留在 Protected 而不触发校验、文件夹+直连+蜜柑只处理直连（既有直连优先）、红测基于首轮 22 项测试版本（当前 24 项仅绿测）——均已在残留/未验证注明或保留为既有行为，不改变代码结论。

未决/残留（本次未扩大范围）：库根散放视频（“本地视频”卡）逐文件回收仍被 `Recycling` 的“只允许清理番剧库的直接子目录”安全规则拒绝，会保留文件并显示“未回收”，存在其他本地子目录卡时清理根散放记录同样保守跳过；未改 `ValidateUnder`/`EpisodeFiles` 目录约束。本地文件缺失记录按“扫描只补录”保留，播放提示“本地视频文件已不存在，请重新扫描下载目录。”，可在下载列表删除记录。`RemoveDownloads` 中 `unverified -= batch.Verified(recycled)` 与真实 `SendEpisode` 移动的集成路径未在桌面测试中执行（测试不触发 shell 回收）；已分别断言 `ReadManifests` 产出的 `Records`/保护清单与 `Verified` 规则。本地集号解析本次未改：空白分隔的 `Anime 05.mkv` 等仍回退目录序号，`86 - Eighty Six - 01` 仍按行首 86 解析；新增空白分支会抢占旧模式编号，已撤回（见上）。旧式本地记录已纳入“仅本地记录”判定，但不会自动迁移为文件夹卡或改编号；旧式本地记录与同 id 真实下载/待选混存时仍被视为真实番剧，`RemoveSeries` 还会把本地 job 混入任务校验，导致退订被守卫拒绝、记录与文件不变（既有行为，不误删），需先移除本地记录或另行处理。文件夹+直连+蜜柑同时选中时，直连优先分支只处理直连（既有行为）。未选中的同目录畸形本地清单只留在 Protected、不触发 `EpisodeFiles` 校验（选中畸形清单仍会使整批校验失败），本次未改该既有安全边界。红测 `req027-red.log` 基于首轮 22 项测试版本（失败行号随测试增长移动），当前 24 项只以绿测为证。Recycling 运行器在首轮 head 7880097 运行（`req027-adjacent.log`），`Recycling.cs` 之后未改、当前 head 未重跑。真实用户数据副本、安装版与真实 qB 回收站交互未实机复验：`Recycling` 独立运行器编译通过但停在既有 `Program.cs:64` 符号链接缺特权 `IOException`（与 REQ-026 记录一致）。未改路由/主控/队列顺序/网络/账号/凭据/安装版，未做 UI 改版；单集播放失败仍归 REQ-044、批量取消追番仍归 REQ-046，未合并修改。

## REQ-028 双人同步播放与同资源互为 peer（首期）

**2027-01-02 用户确认首个稳定版 0.3.9 发布前完成并验收。** 保持既有队列 REQ-090、076、077 的次序，在其后安排 REQ-028。沿用首期双人播放、同资源互为 peer 和隔离验收范围，交互按 REQ-094 执行。同追用户在「我的番剧」点选已开启共享的人直接加入，分享者主控。取消手动选地址、复制连接码和双方共同控制。保留[旧实验草稿 #125](https://github.com/KagaMiku39/miku-bangumi/pull/125)及原工作树，旧方案不直接合入。排期不代表通过验收，发布按 REQ-056 另行核验。

2026-12-31 按用户指定次序在 REQ-059 合并后恢复首期（P4），仅本项入队。原暂停记录为历史状态。复用 REQ-042 单端播放能力，先调研开源同步播放和现有下载器接口、许可、连接与隐私边界，比较直接连接路径，明确异常恢复后再实现。

- 两人主动加入同步，播放同一资源的客户端自动互为 peer，优先直连。不接管未加入端，不公开媒体库、路径和凭据。无需好友列表或邀请。共享检索、多人房间、弹幕、聊天另期。
- 隔离双客户端以自有样片核对加入顺序、播放、暂停、跳转、断线重连、慢端、资源不一致与发起人退出。增加第三个独立客户端验证未加入端隔离，不扩大首期人数。验证双方分片交换、断开和带宽，分别记录局域网与公网可达性、吞吐和环境。不能本地完成的外部网络或设备测试逐项留步骤、证据包和缺口。
- 排期跟随 REQ-015 先例，以 paused 列表判定暂停。保留暂停冲突、错误队首和非 owner 拒绝测试。排期不代表功能验收，不改变主控或网络配置。

原始设想（以本期范围为准）：
单端边下边看已拆至 REQ-042。先完善单端体验，之后再评估多端同步观看，聊天室更晚。以下为原始设想。D2:1，D5:1，D6:1，A01–03、A05。先把单机检索和下载分层，研究边下边播、可复用的候选与字幕对齐结果、朋友房间和同步播放。先验证双人方案再考虑多人，区分共享元数据、聊天和文件传输。优先现有方案，明确版权、隐私、带宽与撤销授权边界。保持仓库私有。

## REQ-029 跨 Agent 协作、私有性和上下文预算
当前以 G2 后续要求为准，另见 D3:1–2、D6、D7、G1:115–130、M:3,6,13。同机三端共享规范 clone 和干净的 main 基线；任务使用独立分支/worktree，一个任务和一个文件同一时间只有一个写入者；独立项目另放。先 RAG 查需求和代码定位，再读必要源码。重要取舍向用户给出建议与选项，避免无说明停顿。保留测试证据和简短交接，避免高频轮询和反复加载长日志。跨机私有协作已由用户于 2026-12-27 批准，通过现有私有 GitHub 远端的分支与 PR 执行；不自行改变仓库可见性或开启新的远端。

## REQ-040 多端单写与功能块接力

- 2026-12-29 用户指定的自动恢复维护，基线 4316e6a。#80 首轮有效、6faf744 正式审查 300 秒超时，Codex 无 DSH 原生子智能体。仅正式等待超时改为 600 秒后有限恢复一次，缩包保留全部改动并绑定原标识，备用直连同版本地 DSH CLI 新隔离会话。认证、配置、回包与版本错误不重试。离线 7 条策略分支和材料校验通过；真实虚构题 1 ms 故障注入触发备用，tools=0 attempts=3，日志为任务树 .dsh/040-probe.log。服务持续中断仍须停链。首轮 DSH 5a13a6f（.dsh/040-review.log，用量未知）建议绑定实际运行文件，已采纳。补充 exe 和 app.asar 校验，3 个漂移用例及真实恢复再验通过（.dsh/040-probe-pinned.log）。最终复核、合并与 #80 续接以各 PR 的实际记录为准。

默认主动分类，相关小需求统一或分阶段规划，复用有效会话，连续同 owner 队首逐项验收。大需求独立规划，必要时分阶段交接。无关任务分开。按风险决定规划深度，按可回退变更提交。重大架构影响或依赖不明先说明依据。不得扩项。见 [NEXT](NEXT.md)、[上下文管理](relay/context-cache.md)与[设计依据](relay/design.md)。

保留 GitHub 在途核对、只快进同步、主控、两遍复核和单写者。允许只读并行和独立隔离测试。用户 2026-12-29 要求清除夜间续跑相关旧临时需求（REQ-030、037–039）及其脚本、提示词与旧检查点；当日 REQ-015、028 仍暂停。2026-12-30 按用户指定恢复 REQ-015、再排 REQ-011，REQ-028 继续暂停。验证覆盖路由拒绝、换手、隔离与审查材料。真实跨端接力、上下文复用收益与返工成本按任务跟踪，不以脚本代替实机验收。

[路由与验收](relay/pilot.md) 允许 Codex、MiniMax、DSH 任一 Agent 主开发；MiniMax M4 辅助 UI 设计和视觉检查，DSH 辅助只读代码审查。旧整项试点撤销，队列顺序不变。[预检测试](relay/test.ps1) 覆盖旧路由、越权和快照冲突。

2026-12-29 用户明确规范：Codex、MiniMax、DSH 都可以主开发；代码审查副手为 DSH、UI 与视觉审查副手为 MiniMax，调用规则见[分工](relay/pilot.md)与[审查](relay/review.md)。同一需求链完成节点后，会话名保留已完成 REQ 编号并追加后续编号，不覆盖旧编号。`routing.json` 的 `defaultOwner` 为 `any`；分支 `pc-<设备>-<agent>-<任务>` 中的 agent 即 owner，在途 PR 只由该 owner 继续，其他 Agent 不跳项。用户同时要求清除夜间续跑相关旧临时需求（REQ-030、037–039）及配套脚本、提示词与旧检查点；夜间续跑工具不再部署。

REQ-040 [DSH 只读辅助审查](relay/review.md) 已接通。pc-b 复用原生 CLI 及凭据模板，解决默认 headless 认证缺失。首次双文件请求 90 秒超时。缩至 431bdc6 的 review-test.ps1 后真实回包匹配，采纳一条测试隔离建议。以空目录屏蔽真实客户端，移除版本检查的临时副本仍无法调用 CLI。仅代表该历史范围，后续修改由 owner 或独立只读审查复验。耗时收益、两端用量与跨端兼容待测。保留 [离线测试](relay/review-test.ps1) 与 owner 复验。

### REQ-040 补充 · 下载与正常使用故障优先

按 [开发规范](../AGENTS.md) 执行。P0 数据损失或普遍不可用先止损，P1 下载和正常使用关键阻断优先修复，P2 有绕行办法的功能故障仍排在 P3 工程优化、P4 新功能、P5 纯视觉微调之前。每次改排期写明影响和依据。每个 Bug 在所属 REQ 记录级别、复现、根因、回归和残余风险，证据不足标待调查，不能仅凭合入认定实机通过。

沿用已排顺序。REQ-003、014 后先验 REQ-010 的漏集、重复提交，再验 REQ-013 的慢源超时、部分结果丢失和主界面响应，均排在 REQ-004 图标调整之前。待验风险不等同已复现故障。验收以队列顺序、原路由测试、故障隔离样例和关联回归为准。

依据与取舍（P0–P5 为本项目约定）：

- [Linux.do 回归讨论](https://linux.do/t/topic/1377036) 提醒按优先级逐项修复并验证旧功能，作为社区经验。
- [KubeVela 分诊](https://github.com/kubevela/community/blob/main/ISSUE_TRIAGE.md) 分开处理紧迫性和待调查状态。[VS Code 开发流程](https://github.com/microsoft/vscode/wiki/Development-Process) 在迭代中优先处理关键问题。这里沿用单写入者队列。
- [qBittorrent 缺陷模板](https://github.com/qbittorrent/qBittorrent/blob/master/.github/ISSUE_TEMPLATE/bug_report.yml) 要求确认版本和复现步骤。本项目另查下载任务、文件与重启后状态。

### REQ-040 补充 · 自动需求链规划与推进（2026-12-29）

用户要求调研 Linux.do 与 GitHub 主流开源架构，选合适方案落地“自动把需求串成有序链并推进”，写入并推送。调研与比较见 [chain.md](relay/chain.md)：检查 Beads、Archon、grow-loop、Spec Kit、LangGraph、OpenAI Agents SDK、FlowPilot、Servo、Dagain 的来源、许可证和边界。没有单个项目同时满足从现有队列/台账自动串相邻链、同链同会话续接、DSH/Codex/MiniMax 可参与，以及本项目只接队首、单写者、PR 门禁；未直接部署外部运行器。Archon 原生 provider 为 Claude Code/Codex/Pi；grow-loop 依赖手写清单且跨包重开会话；Beads 会新增第二套任务库且本机 npm 安装失败。按 REQ-001 采用薄层自研，借鉴依赖图/就绪检查、持久状态、人工 gate 和会话键，未复制第三方代码，无新增运行依赖。

新增 `.team/relay/chain.ps1`、`chain-tags.json`、`chain-test.ps1`、`chain.md`。工具只读 `queue.json` 的 `next` 顺序与 `requirements.md` 正文；相邻项按正文前置引用、共享具体标签、共享检索标签或 bigram cosine 连链；显式依赖句式检查暂停前置、顺序冲突、台账缺失与未确认，就绪问题阻塞队首。完成证据取活动/历史链的 `done`、已离队且未暂停的当前项，以及人工 `confirm` 写入本机 `confirmations.json` 的确认；未排队且无证据的前置不按已完成放行，台账存在也不能单独放行。状态只写本机 `.team/chains/`（Git 忽略），不改队列、不提交/合并、不启动 Agent。`next` 返回标题与 start/continue；当前项合并并同步 main 后 `advance` 自动补记完成，同链继续并保留/追加标题，换链要求新会话。当前项离队后，仅当剩余成员仍在队列、顺序未变且最新链一致时才续链；剩余成员换序、多成员同时离队、暂停或链重算不一致均阻塞，`-Replan` 经人工确认后才重开且不补记未完成成员。当前项仍在队首但分链变化时，成员/标题/提示会持久刷新。已接入 AGENTS、NEXT、接力手册和上下文管理。

测试：`chain-test.ps1` 52 项通过（引用/标签/相似度分链、幂等、自动推进与标题、队首活动时分链刷新、完成后换序/多成员离队/暂停、`-Replan`、NoWrite 不落盘、未排队或未知前置、前置完成离队后依赖项接续、完成证据跨 `next` 保持、`confirm` 写入/拒绝排队或暂停或未知项/NoWrite、确认后重新暂停或后置仍阻塞、人类可读输出、依赖环、当前队列覆盖）；`relay/test.ps1` 通过；`git diff --check` 通过。当前队列计划 6 链、无错误。未验证或未做：真实缓存命中/耗时收益未测；工具不识别或创建客户端会话，DSH/Codex/MiniMax 的自动续接未统一；仅本机 Windows/PowerShell 7 验证；相邻启发式可能误连或漏连，需复核 `plan.json`；完成对账只按当前项是否离开队列，不查 GitHub 合并/PR；`confirm` 是人工核对后的本机声明，不自动验证合并，不跨设备同步，也无独立撤销命令。

### REQ-040 补充 · 自动交接会话与 goal 迁移（2026-12-29）

用户要求落实“按上下文自动切换会话”而非只靠压缩，并继续按队列自动开发到其手动暂停/额度耗尽；提到旧 REQ-037 与缓存/成本顾虑。本机 DSH 0.4.0-rc.1 的 goal 为同会话续跑，`session-auto-resume` 只恢复宿主重启，`compaction-basic` 默认约 90% 触发并会从首个被替换 token 起失效前缀缓存；旧 REQ-037 只完成规则与验收文档，未实现自动切换。调研比较了 [dsh-handoff-session](https://github.com/BlueOcean3214/dsh-handoff-session) 0.12.4（MIT，实际适配 DSH 0.4，含压力阈值、冷缓存加码、交接文档、可检索转录、同目录新会话、自动跳转、子智能体迁移、模型/模式继承）、[walksls/dsh-degeneration-kit](https://github.com/walksls/dsh-degeneration-kit)（自动压缩或换会话，仅验证到 DSH 0.2.1）、[dsh-auto-continue](https://github.com/HsiangNianian/dsh-auto-continue)（只续同会话）、[Codex](https://github.com/openai/codex)（自动压缩；实验性新 context window 仍是同 thread）及 OpenCode/Cline/Continue/Goose/SWE-agent 等；来源、许可证、缓存取舍与边界见 [auto-handoff.md](relay/auto-handoff.md)。

直接部署上游会留下“旧 goal 继续自动续跑、新会话没有 goal”的双写者问题，因此按 MIT 以 0.12.4 为基座做本地最小适配，代码位于 `.team/workbench/plugins/dsh-handoff-session/`（本地版本 `0.12.4-miku.1`，上游 commit `a31a19d`）。新增：旧 active+armed goal 先被 `block` 为 `handed-off`，新会话再武装同 `objective`、同 `maxGoalRounds` 的 goal；`ctx.tools.guard` 在交接进行中/完成后或 goal 为 handed-off 时拒绝旧会话后续工具调用；`session_handoff` 声明 `isConcurrencySafe() => false`，DSH 以 exclusive 调度，同批工具不会在交接中并发（PTC/run_code 嵌套不在保证内，要求直接、单独调用）；当前交接 turn 仍收尾并写会话日志/最终回复。目标 Session id 仅在续接提示被接受后写入交接文档，提示失败不写 id 并恢复旧 goal，重试不会把失败留下的空会话当“已交接”；复用旧记录前校验旧 goal/新 goal 完整性；新 goal 创建失败时旧 goal 保持 blocked 并警告，不双活，续接提示要求新会话先 `get_goal` 确认 active+armed。链边界支持显式 `title`（重名才加续号）和低压力交接规则；模型按压力提示调用工具，成功后面板自动跳新会话。保留上游阈值（context 0.40/0.60/0.85、token 0.48M/1M/1.6M、coldCacheBoost 0.5）和 DSH 默认压缩兜底；交接文档/转录写 cwd 的 `.dsh/handoffs/`（已加入 `.gitignore`，不入 Git/RAG）。更新 AGENTS、NEXT、接力手册、上下文管理与 chain 文档：用户授权 goal 驱动无人值守逐项续跑、按需交接/压缩与在独立复核和检查通过后按规则合并；不授权改范围/队列顺序/主控、部署安装版、改账号凭据或恢复旧 goal。本次授权只恢复 goal/插件驱动的逐项续跑，不恢复夜间计划任务或旧续跑脚本；此前清除旧临时需求的记录仍然有效。

离线验证：插件目录 `node selftest.mjs`（含 title 与 goal 迁移集成断言、提示失败后恢复旧 goal 及重试创建新目标、目标 id 仅在 prompt 接受后落盘、`get_goal` 交接提示）、`goal-selftest.mjs`（活跃/非活跃 goal、阻断/创建顺序、失败跳过、回滚、创建失败、tool guard、复用完整性校验）、`client-selftest.mjs` 均通过；`chain-test.ps1` 52 项与 `relay/test.ps1` 仍通过。真实 DSH 安装、自动交接跳转、旧/新 goal 状态、新会话自动续跑与失败回退须在合入后实机验证并补记；缓存命中、交接与压缩成本尚无对照，不宣称提速。自动交接仍由模型按压力/规则提示调用，不是宿主强制；旧会话后续工具被 guard 拒绝且旧 goal blocked，但当前交接 turn 的收尾/会话日志/最终回复仍可写入；直接 root 工具调用由 DSH 按 exclusive 串行化，但 PTC/run_code 嵌套不在保证内，因此必须直接、单独调用；旧会话不是严格只读。fork 不自动继承上游升级，DSH 升级后须重测。

**实机验证（2026-12-29，独立文档 PR 补记）：** PR #53（head `1749970`）已合入 main `fe091fe`，查询时无其他开放 PR。桌面 profile `~/.dsh/profiles/desktop/package.json` 的 `dsh.profile.bundles` 与 `dependencies` 均含 `dsh-handoff-session`（`link:D:/agent/ai/software/miku-bangumi/.team/workbench/plugins/dsh-handoff-session`），`node_modules/dsh-handoff-session` 为指向插件目录的 Junction；首次 `install_bundle` 的 package 步骤正常登记 link，但 Host 激活失败（`application: failed`）：本地 link 安装未把 `@deepseek-ai/schemastery` 装进插件目录，激活时找不到该包；在插件目录 `npm ci` 安装后 `set_plugin` 返回 `application: applied`，当前会话系统提示持续注入 `<session-pressure>` 与 `session_handoff`（含 `title`/goal 迁移说明）。首个真实自动交接发生在 `session-c6978ccc-a3ed-4c67-a4ac-183b416c02c9` 的 turn 10 / step 621（约 80%，`recommended`）：模型以单独工具调用 `session_handoff`（2026-12-28T18:37:00.016Z，seq 5124，该调用自身 `tool/result` 为 seq 5126、`isError:false`），生成 `.dsh/handoffs/handoff-2026-12-28T18-37-00-027Z-416c02c9.md`（24309 B）及 164221 B 转录 sidecar（本机忽略，不入 Git）。新会话 `session-17fc4ca4-7026-4aaf-af86-b35a58cf5aea` 的标题为“米库追番｜开发 REQ-010 · 下载”（18:37:05.644Z），与 `chain.ps1` 活动链标题一致；其 `goal/change` 在 18:37:05.648Z 将旧 goal `goal-e1dd4325-defa-4af2-9103-2f7e2504706e` 记为 `phase=blocked`、`blockedReason.code=handed-off`（消息指向新会话），又于 18:37:05.657Z 创建新 goal `goal-bfa530b4-8109-4e88-bf9b-a94feca9ae36`（`active`；`objective` 与旧 goal 逐字一致、223 字符；`maxGoalRounds` 同为 100）。新会话首步 `get_goal`（18:37:07.283Z）返回 `active` + `armed` 并据交接文档继续 REQ-010。旧会话在 seq 5124 后的全部事件为 `goal/change` block（seq 5125）、该交接调用自身的 `tool/result`（seq 5126，`sourceEventSeqs=[5124]`，`isError:false`）、`step/end`（seq 5127）、`workspace/changes`（seq 5128）、`turn/end`（seq 5129，18:37:07.849Z）；没有后续 `tool/call` 或其他 `tool/result`，故本次实机**未触发** guard 拒绝路径，guard 仍只有离线自测证据；失败回退分支同样仅离线覆盖。可确认旧 goal 已持久 handed-off、旧会话无自动续跑、新会话正常续跑，未观察到双写者。压缩/交接成本与命中率仍未对照，不宣称提速。

2026-12-29 规则维护（用户明确要求修复 DSH 调 MiniMax / DSH 审查的调用规则，避免再出现未调用 API Key 或跳过审查；独立规则 PR，合并状态以 GitHub 为准）。调研 LinuxDo 与 GitHub 后采用官方 API 直连的仓库内薄脚本，不整体引入 dsh-gateway-agent / dsh-agent-router / dsh-agentrouter 等外部路由插件（借鉴其“CLI/skill 委托、无 MCP、review 与 task 分离、只读审查”设计；外部插件需另装运行时或 DSH 版本兼容未覆盖当前 0.4.0-rc.1，且不负责官方 Key）。新增 `.team/relay/minimax-review.ps1`：从 `%USERPROFILE%\.minimax\config.yaml` 的官方 custom provider（`baseURL: https://api.minimax.cn/anthropic`，非 `provider.minimax` 的 `agent.minimaxi.com/mavis` M Plan/Go Plan 网关）读取 API Key，固定 `MiniMax-M4`、Anthropic Messages `Authorization: Bearer`、`thinking: adaptive` 与显式 `output_config.effort`；不打印/不落盘/不入 Git Key。强度依据 MiniMax 官方模型对比（M4 effort low/medium/high/xhigh/max，省略默认 max）、模型搭配指南（M4 负责想与审；定方案/提交前审查用 high 或 max；先调推理等级）与 LinuxDo 反馈（M4 当顾问、简单任务不必拉满；high 以上更稳但 max 也会出错）：**正式设计/合并前审查默认 high**（本机两图 56–66 秒、output 3.4k–4.5k），快速初筛/迭代 medium（约 34 秒、output 2.0k–2.6k），max 仅复杂多屏/多约束且 high 不足，low 仅 Probe/极简。新增 `minimax-ui-review.md`（来源/取舍/调用/强度/回退/实测），并更新 AGENTS、NEXT、pilot、review、接力 README：UI 任务必须实际调用 M4 并记录模型、effort、截图数/主题/DPI、input/output tokens、发现/采纳与日志路径；只有脚本实跑失败才可回退 owner 复验并记录命令/错误，不得以“无法核实接口/额度未知”未尝试跳过或用 owner 自查冒充 M4 审查；DSH 只读代码审查同样必须实际执行（`review-dsh.ps1` 或严格只读 DSH 子智能体，固定 head/base/PR/日志）。本 PR 仅规则/脚本/文档，不改产品代码、队列、安装器；REQ-046 合并后补做 M4 审查的记录见 REQ-046 条。

### REQ-040 补充 · 需求链架构与上下文切换再调研（2026-12-30）

用户要求继续调研需求整理链的设计架构、上下文切换与缓存问题，并先调研再更新需求。已核对旧会话：`session-43bbf077…`（2026-12-29）画出 `.dsh/req-chain-overview-2026-12-29.png`，当前链 C-REQ-019 的 `REQ-021 → REQ-048` 边为语义相似 0.116（仅高于阈值 0.115），并记录“缓存收益尚未量化”；`session-49924e4a…`（2026-12-30）调研三端/多角色流程，结论是需求评审、独立复核、单写者与合并队列有开源治理先例，但“三端三模型”、自动分链、Agent 自动验收、自动交接与无人值守自动合并缺少直接先例或对照实验，建议按预注册指标与简单基线 A/B 对照。本轮补充 GitHub/官方文档调研与两个本机样本，详见 [chain-review-2026-12-30.md](relay/chain-review-2026-12-30.md)。

结论：保留 `chain.ps1` + 自动交接 + 单写者/PR/独立复核的薄层，不引入第二套任务库或外部运行器；把需求链定位为工作包编排、会话边界与验收门禁，不作为依赖图或科学排程；弱相似度边降级或人工确认；开工前补全目标、范围、验收、风险、依赖与证据，完成以 GitHub 合并/CI/独立复核/真实验收为准，Agent 验收不能替代用户原话与高风险人工确认；上下文按边界选择继续、压缩、清理、子代理隔离或交接，优先治理工具输出与保持稳定前缀，压缩仅作兜底；交接需先落盘校验再切换，并补幂等/恢复/租约；缓存与上下文分开度量；多 Agent 仅做只读并行与独立验证，禁止并行写码；先用预注册 A/B 验证，再调阈值/插件，不宣称提速或提高命中率。

本机探索性样本：DSH 真实交接调用步 `totalTokens=846,555`（80.7% 窗口），交接后首步 `18,857`（1.8%），cacheRead 占比从 99.87% 降到 0.69%，第 3 步回升到 98.03%；Codex 线程 `01a2c6c8…` 截至 2026-12-30 20:59:04 快照为 `244,217/258,400=94.5%`、0 次压缩、全线程累计 cache 命中 99.25%，工具相关占上下文约 90.6%（工具输出约 67.7%）；快照后 63 秒触发 1 次自动压缩，压缩后约 9–12%，21:18 又回升到 29.1%。两者说明高缓存不等于上下文健康、工具输出是主要占用来源；不同客户端/任务口径不同，不能当因果对照。

候选优化（未实施，不进入产品队列）：C1 需求开工/收尾契约（DoR/DoD，缺字段警告或阻塞）；C2 上下文/缓存/交接度量；C3 A/B 对照；C4 交接清单 v2、先写后切换、恢复/幂等，并评估上游 0.12.6；C5 工具输出预算/落盘/只读子代理隔离；C6 链边证据、弱边预警与人工覆盖；C7 完成证据与 GitHub 合并/CI/独立复核对账；C8 阈值与上下文操作策略；C9 结项知识沉淀/记忆衰减；C10 上游 fork 维护；C11 会话/任务租约评估。建议 C1→C2→C3 先做，再按数据做 C5、C6，随后 C4、C7、C8，C9–C11 视收益推进。详见调研文档。

本轮仅改文档与需求，不改 `chain.ps1`、交接插件、队列、AGENTS/NEXT 规则或产品代码；后续每项单独小 PR、测试与独立只读复核，阈值/自动行为调整须先有度量证据。来源包括 Anthropic/Chroma/LangChain/OpenAI/Claude Code 官方文档、Cognition、MAST、Agentless、Spec Kit、grow-loop、Beads、Archon、dsh-handoff-session、A2A 等，链接与版本见调研文档。

## REQ-041 远端发布与保留数据更新（架构待选型）

**2026-12-29 完成公开调研、三路线选型与隔离原型；未接入产品、未构建安装包、未发布、未部署；产品化与实机验证待用户确认（见下）。** 原规划边界仍保留：确定文件归属、版本和数据兼容边界，不提前改造下载引擎。先补齐现有追番、同步、补集、下载、断线恢复、播放及速度验收，仅做解决实际问题所需的优化。保留在途 PR。REQ-003、014 后优先处理 REQ-023、010、013、022，随后复核 REQ-025、027、024。其余现有功能按[验收清单](workbench/docs/remote-updates.md)检查。发现关键故障先按 REQ-040 处理，不能凭测试数量认定已达标。

单端边下边看之后，进入 REQ-041 时重新调研 GitHub 与社区故障案例，以实际包体对照完整 Wizard、主程序与组件分发分离、成熟框架差分三种路线，按流量、停机、数据安全、失败恢复与维护代价选型。完整 Wizard 仅为候选，首版是否增量待验证。支持稍后或退出时保留数据更新，后续功能走同一通道。不要求用户自建服务器，不向客户端分发私有仓库凭据。升级需验证发布者和包、保留订阅与下载进度、失败可恢复、桌面及自启一致。协议边界、调研来源、安装器基线和验收见[远端更新设计](workbench/docs/remote-updates.md)。未发布、未部署。

2026-12-29 pc-b 完成公开调研、三路线选型与隔离原型（[PR #63](https://github.com/KagaMiku39/miku-bangumi/pull/63)（合并状态以 GitHub 为准）；基线 `086a1fe`；未接入产品、未构建安装包、未发布、未部署、未实机安装/升级、未访问真实用户数据或真实下载网络、未改账号/网络/凭据/用户 qB；仅 worktree、临时目录、合成文件与测试密钥）：[选型与隔离原型验证](workbench/docs/remote-update-selection.md)。选型：**首版走路线 B（主程序整包与引擎、可选组件分发分离），首版不做增量**；完整 Wizard 保留为安装、组件变更与离线的兼容基线/候选（不作常态更新通道）；现有 Wizard 不直接修复回执不符/部分替换状态（`Maintenance.cs:129-130` 拒绝覆盖回执不符文件；`Uninstall.ps1` 只删回执匹配文件），需先卸载后用完整安装包重装或适配恢复入口；Velopack 等成熟框架差分为主程序子集后续候选，首版不采用；完整 TUF 不引入。依据（2026-12-29 公开调研 + 本机实测）：实测 `086a1fe` 压缩单文件构建主程序 8 文件共 **60,925,561 B（58.10 MiB）**（exe 60,097,010 B；未压缩发布共 135,101,981 B），内置 qB 5.3.1 的 5 个固定文件 47,622,476 B（45.42 MiB），完整 Wizard 的未压缩成员合计下界为 **108,548,037 B（103.52 MiB）**（未实际构建 Setup；另含 Setup 自身与 4 个本机不存在、未下载的可选组件安装包，实际包只会更大），主程序单包相对该成员合计省 43.9%（实际节省只会更大，待实测）；临时磁盘峰值按成员大小算术估算约 183 MB vs 完整 Wizard ≥约 278 MB（均未实测）；退出至可用耗时、失败重试字节、真实回退结果未实测。调研覆盖 Velopack 1.2.161（MIT，Zstd 独立 delta、整目录替换 `current`、Setup 无组件向导、feed 独立签名未核实）、NetSparkle 3.1.0（MIT，Ed25519 strict）、AutoUpdater.NET 1.10.1（MIT，ECDSA P-384、无过期/防降级、须 ≥1.10.1）、Squirrel 2.0.1/Clowd 归档、MSIX、WinSparkle 0.9.4、TUF 1.0.37 与 2025–2026 真实 issue/PR（electron-builder #9063/#10367 及修复、Velopack #1086/#1209/#1187/#1201/#1102、NetSparkle #690/#760、AutoUpdater.NET #725/#738/#758、Squirrel #1664/#1714 等），以及 GitHub 私有 Release 资产需仓库读取令牌（客户端不得携带）、公开只读托管候选（公开 releases 仓库/R2/S3/Azure Blob）、Authenticode 现状（OV 约 $150–300/年；EV 2024 年起不再即时绕过 SmartScreen；Artifact Signing Public Trust 地区不含中国大陆个人/组织）与“无证书只能验证后续更新、不能等价于发布者验证”。信任设计：应用层签名清单（内置信任根、keyId 轮换、有效期、单调发布序号/防降级、产品/通道/平台、最低兼容版本、包大小/SHA-256、qB 引擎版本/摘要锚定；BCL 成熟原语，正式算法待定）+ Windows Authenticode 发布者验证（待证书）；私有仓库凭据不入客户端；主程序 8 文件之外（subscriptions/tasks、`library.path`、媒体/字幕、凭据、`qb/` 引擎与配置/续传、可选组件）一律不动；旧版到首版由一次完整 Wizard 写入 `.miku-release-v1` 版本记录与信任根。隔离原型：`Tests/Installer/AppUpdatePrototype.cs`、`AppUpdateTests.cs` 仅在 `Tests/Installer/Isolated.ps1` 中编译进测试二进制（生产 `Setup.exe`/`Sandbox.exe`/安装器源码与 `Build-Installer.ps1` 未改）；覆盖清单验签/篡改/未知或轮换 keyId/过期/未生效/产品·通道·平台/序号降级与重复/版本未递增/最低版本/缺字段未知字段/CRLF·BOM/缺签名、包成员缺失/多余/大小与哈希/引擎摘要冲突/路径越界/已安装文件被改/缺版本记录·回执·引擎/包位于安装目录、两阶段 apply/Confirm/Rollback、替换中途文件占用与注册回调失败回滚、回滚撤销自身失败保留备份与日志且解锁后重试 Rollback 成功、替换后校验/钩子抛错当前文件也回滚、回滚清理阶段注册刷新失败保留现场且重试 Rollback 先刷新注册再清理、重复字段/engine/app_file 与缺必需字段/product/engine/损坏日志拒绝、备份缺失明确失败并保留日志、确认前篡改仍可回滚、失败版本自动暂停与手动重试绕过暂停（仍须高于已安装序号）/更高序号放行、快捷方式缺失不新建·匹配保留且 `--tray`、qB 二进制/profile/回执、state/library/media、已安装演示数据不变。验证：`Tests/Installer/Isolated.ps1` 现有 **22** 事务 + 新增 **126** 项 = **148** 项通过，卸载媒体/自启识别/版本一致性检查通过（`req041-baseline-installer.log` 基线 22；`req041-proto-isolated.log`/`req041-final-installer.log` 最终 148）；最终 head `89e18f2` 重跑 MikanDesk+Tests/Desktop Release 构建 0 警告 0 错误、Desktop **1496** 通过（`req041-final-build.log`、`req041-final-desktop.log`）；产品代码未改，基线 `req041-baseline-*` 一致。未验证/残留（未扩大授权）：未接入应用/UI/网络/发布源，无客户端发现/下载/断点重试/计量/退出编排/首次启动健康确认与自动回退代码，Confirm/Rollback 调用者与恢复入口未实现；现有 Wizard 不修复回执不符/部分替换安装，需先卸载后重装或适配恢复入口；仅测试 RSA-2048 与合成夹具，未用真实 60 MB 单文件包、真实签名/时间戳、WinVerifyTrust/发布者校验；未测 UAC、杀软/SmartScreen、真实 qB 占用、断电、磁盘满、跨卷、自定义安装目录、登录自启重写、真实注册表写入、旧版到首版首升级；固定 8 文件集合且清单为草案；`Uninstall.ps1` 尚未适配 `.miku-release-v1`/`.miku-update-v1`/`Backup-*` 清理与未完成事务处理（若回执不符的恰为 `Uninstall.ps1`，卸载器只删匹配回执文件且不删自身，重跑 Wizard 仍拒绝覆盖该文件，需手动删除或适配恢复入口）；未实测升级耗时/重试字节/回退；4 个可选组件安装包与 qB 5.3.1 归档未获取/未核对再分发许可，`Build-Installer.ps1`/`Prepare-Engine.ps1` 未运行，仓库无发布目录；未验证 Velopack/NetSparkle/AutoUpdater.NET 实际集成。**待用户确认**：签名主体/证书或托管签名；发布源与托管账户；4 组件与 qB 归档获取/许可；首版打包与隔离实机升级验证范围。确认后再提升原型为安装器更新模块与客户端实现、构建并验证；当前不发布、不部署、不宣称已支持在线升级/发布者验证。独立只读复核（DSH 子智能体 `reviewer-req041`，固定 head/base/PR，严格只读源码/文档/日志与 GitHub GET，未运行构建/测试、未写文件）：第 1 轮（head `89e18f2`）判阻塞——替换成功后、登记 undo 前若替换后校验/钩子抛错，当前文件不回滚且备份会被清理；并提 1 重要（现有完整 Wizard 不直接修复回执不符/部分替换安装，需如实披露并改写原型提示）、5 次要（`remote-updates.md` 旧证据口径、选型文档计数、成员合计下界口径、清理阶段注册刷新失败重试路径、补测建议 S5）、4 文案（失败版本重试措辞、`remote-updates.md` 增量口径、MiB 舍入、issue 状态注记）——均已处理：替换后先登记 undo 再做校验/钩子并补 `PostReplaceHookFailure`；补 `CleanupRegistrationFailure`、重复/缺失字段与损坏日志拒绝、重试 Rollback 刷新注册；更新 I1 披露与错误提示、`remote-updates.md` 证据/增量口径、计数 126/148、MiB/状态注记。第 2 轮复审（同一 `reviewer-req041`，固定 head `db50f8fa34bcfd2f6b353d210dface2d7c87d00b`/base `086a1fe`/PR #63，严格只读源码/文档/日志与 GitHub GET，未运行构建/测试/写文件）：**无阻塞，可合并**；确认 B1/I1/S1–S5/W1–W4 均已修复或如实披露，无新代码/测试/范围/安全阻塞；仅建议补记复审结论（已做）、修正首轮摘要次要计数为 5（已做）、细化 `allowRetryFailed` 表述（已改为可绕过 failed_sequence 暂停但仍要求序号高于已安装值）并在文档补充“若回执不符恰为 `Uninstall.ps1` 需手动删除或适配恢复入口”的边界例外（已做），以及最终文案-only head 只读确认。

2026-12-30 发布节奏与版本通道规范见 REQ-056；自动更新未上线前仍按 GitHub Releases 手动发布；上线后其通道、版本/单调发布序号与签名校验须与 REQ-056 对齐。

## REQ-042 单端边下边看

**2026-12-31 追加反馈，关联 REQ-060。** Wizard 安装版追番同步后，下载中的选集按钮仍灰，下载列表存在单端播放入口。单端验收须分别检查这两个入口，不能仅凭下载列表通过认定选集已支持。

**用户指定高体验优先级。基础功能稳定后优先做同机边下边看，早于一般 P3 架构与性能优化、REQ-041 和所有多端功能。** 仅提前处理安全、正确性和实现所必需的改动。 用户在同一台电脑下载一集，文件尚未下完时就能在本机开始播放，余下内容继续下载。只复用当前任务和已校验的数据，不重复添加，不依赖第二台设备、局域网共享、远端中继或房间服务。远端更新只负责分发软件。

- 先验证内置 qB 与本机播放器。在任务列表区分“正在缓冲、可播放、等待数据、已完成”，结合容器头、索引和连续可读片段判断能否开播，不能只看整体下载百分比或预分配文件大小。无法安全播放时保留普通下载和完成后播放。
- 测试开播、拖到未下载位置、断网续传、手动暂停、关闭播放器和下载完成时的文件改名或移动。缓冲不足时等待并提示，不能读空洞、损坏文件、改变用户暂停意图或误报完成。退出边看模式时只恢复本次改变且未被用户再次修改的策略。
- 用可控片源比较普通下载与边下边看，记录首帧等待、卡顿、持续吞吐、完整性和其他任务受影响情况。参考 [qBittorrent WebUI API](https://github.com/qbittorrent/qBittorrent/wiki/WebUI-API-%28qBittorrent-5.0%29) 的顺序下载及首尾片优先选项和 [libtorrent 流式调度说明](https://www.libtorrent.org/streaming.html)。先验证实际片段可用性，顺序下载本身不保证连续播放。

多端同步观看、房间和聊天仍属 REQ-028，单端功能稳定后再排期。跨设备转发未下载完的视频不在本需求范围。

2026-12-29 pc-b 实现并本机隔离验证（[PR #62](https://github.com/KagaMiku39/miku-bangumi/pull/62)（合并状态以 GitHub 为准）；基线 `cc54851`；未部署安装版、未实机安装/卸载、未触碰真实用户数据、未改用户 qB/网络/账号/凭据；仅 worktree、临时目录、回环地址与一次性 qB 临时配置）：[短规格与取舍](workbench/docs/stream-playback.md)。新增 `MikanDesk/Streaming.cs`、`StreamingPlayback.cs`：只复用当前内置 qB 任务，按 `torrents/pieceStates==2` 与容器头/必要索引/连续可读片段判定（MKV/WebM 头+Info+Tracks+首簇与 10 s 码率窗口、MP4 必须有已验证 moov、TS 同步与窗口；预分配/整体百分比/state=1 不算可播）；仅回环随机端口+令牌的 HTTP 范围服务逐块（≤256 KiB）验证后供流，未就绪保持响应等待；`FileShare.ReadWrite|Delete`，未完成优先 `.!qB`（不被同名旧最终文件遮蔽），完成 `!qB`→最终名及库内移动后继续；不读空洞/未校验数据；进入时只把 `seq_dl`/`f_l_piece_prio` 从 false 切 true（读回确认，只有实际发出 toggle 才记为改动），退出/完成只恢复本次改过、未被观察为用户改动且当前仍等于本次设置值的项（观察到用户关掉又开回也视为用户改动、不再恢复）；暂停/排队/停滞只显示等待数据且不代恢复；排除外部/换源/升级替换中/双语候选/OP-ED 补充/本地/片头片尾片段；「系统默认」或未检测到可用播放器时不进入边看。损坏容器（如空 mvhd）回落普通下载并清理会话/恢复策略；应用退出在后台线程关闭会话并恢复（避免 WinForms 同步上下文互等），HTTP 接受循环不在 UI 上下文。下载列表 Enter/双击未完成任务进入边看、列表四态「正在缓冲/可播放/等待数据/已完成」（绘制缓存戳同步）、右键「退出边看」、`Host.PlayStream` URL 与同目录已有字幕参数；使用说明同步。验证：Release 构建 0 警告 0 错误（含 Tests/Streaming）；Desktop **1496**（main 基线 1476+20，新增 `Tests/Desktop/StreamingDeskTests.cs`，含真实 WinForms 同步上下文下的退出恢复回归）；`Tests/Streaming` **131** 项（MKV/WebM、MP4 前置/尾部 moov、TS、空 mvhd 损坏容器、分片映射/前缀/窗口、HTTP 206/200/416/HEAD/404/405、等待/暂停/改名/移动/断开、未完成优先 `!qB`、策略只恢复本次改动与用户修改保留、用户关掉又开回不恢复、暂停不恢复、完成改名继续、播放器退出/启动失败恢复、应用退出恢复）+ 4 项真实 qB 隔离实验断言（`--lab` head 8d95964 两轮 + 最终 head 一轮各 **135** 项通过）；`Tests/Downloader` 41、`SwitchRecovery` 54、`LoginShortcut` 43 通过；证据日志 `req042-final-build.log`、`req042-final-desktop.log`、`req042-final-stream.log`、`req042-final-downloader.log`、`req042-final-switch.log`、`req042-final-login.log`、`req042-lab5.log`、`req042-lab6.log`、`req042-lab7.log`（早期 `lab2/3/4` 为旧测试集 128/128/130 项留档；本机忽略区）。真实 qB 实验用本机已装 **qBittorrent 5.3.2** 独立临时 profile：最终 head 两轮普通下载首帧（完成后）13242 ms、探测可播 10234/10155 ms、主片完成 13242 ms、另一任务 7194/7188 ms、均速样本 1.40/1.43 MiB/s；边看首帧 10185/10255 ms、主片完成 13220/13233 ms、另一任务 7227/7230 ms、均速 1.41/1.40 MiB/s、卡顿 0、播放读完 18199/18271 ms；两模式完整性通过、进入后两项策略为真且结束恢复；两模式另一任务约 7.2 s 相近，未观察到稳定影响差异；单源合成与 2 MiB/s 读取器，不是真实播放器解码或普遍提速结论。嵌入式 5.3.1 与应用运行中内置 qB 同二进制；观察到已有运行中 5.3.1 实例时另起 5.3.1 临时实例会立即退出，本次未停止用户 qB → **5.3.1 实机实验未完成**（由 WebUI API 5.0+ 文档与 fake qB 单测覆盖）；5.3.1 的 `SetProfile` 未在本项重验（实验在 5.3.2 上发现 `app/setPreferences` 立即读回异步，改用 INI 限速，未改产品）。未验证/残留：真实 PotPlayer/VLC 的首帧/拖动/断网/暂停/关闭/完成改名移动/字幕挂载；真实片源与 tracker/peer；真实 MP4 尾部 moov、多文件合集、原生长路径、安装版；强制结束/崩溃后 qB 策略可能保留；约 150 ms 分片状态缓存竞态；用户关掉又开回恰好落在两次轮询之间无法区分；「系统默认」/不可用播放器已不进入边看，真实播放器 HTTP/Range 兼容与字幕挂载待验；本次未改安装器、未重跑 Installer Isolated，未重跑 Recycling（既有符号链接权限失败）。第一轮独立只读复核（DSH 子智能体 reviewer-req042，固定 head `1cf2cc3`/base `cc54851`/PR #62，严格只读）：1 阻塞（应用退出 `.Wait` 捕获 WinForms 同步上下文，恢复超时失效）+ 2 重要（OP/ED 补充任务可进入边看；空 mvhd 损坏 MP4 抛异常致会话/列表刷新冻结）+ 3 次要（进入失败忽略恢复结果；进入瞬间竞态误记用户已开策略；同名旧最终文件遮蔽 `!qB`）+ 4 文案（Content-Length、排除范围、lab 计数、文档名称与构建日志）。均已逐项修复并补测；最终 head 另跑 `req042-lab7.log`（135 项）：普通首帧 13208 ms、探测可播 10165 ms、主任务 13208 ms、另一任务 7185 ms、均速 1.41 MiB/s；边看首帧 10206 ms、主任务 13273 ms、另一任务 7217 ms、均速 1.41 MiB/s、卡顿 0、播放读完 18223 ms；完整性通过、策略恢复。第 2 轮同一复核者复审（固定 head `8d95964`/base `cc54851`/PR #62，严格只读）：**无阻塞，可合并**；首轮 1 阻塞/2 重要/3 次要/4 文案已关闭；新增次要 3 项（退出回归未强制 WinForms 同步上下文；Begin 回滚与 Shutdown 恢复失败不提示；Shutdown 取锁超时仍并发恢复）与文案 1 项（退出回归表述过强）均已处理：退出回归显式安装 `WindowsFormsSynchronizationContext`，Begin/Shutdown 恢复失败写入消息/同步记录，Shutdown 取锁超时记录并放弃并发恢复，文档改为准确表述；最终 head 已重跑构建/桌面/流式/相邻套件与 lab7。第 3 轮确认 head `224f177`：**无阻塞，可合并**；仅余测试强度建议（fake qB 加 Task.Yield 强制异步）未采纳——加入后在显式 WinForms 同步上下文下触发既有上下文 Post 句柄限制导致测试进程异常，保持 fake 同步完成，并在规格/doc 注明未做旧实现差分复现；lab 归属文案统一为 lab5/6（8d95964）两轮、lab7（224f177）一轮，均 135 项。最终文档 head 待复核者确认后合并。

## REQ-043 基础版小范围试用通知

2026-12-28 REQ-023 复核，371cda5 的网络实验仅覆盖本机合成传输与模拟切网。**暂不建议外测**。尚无同一候选包全流程与真实重连证据，符号链接缺测，既有 T2 偶发差异和 P1 风险尚未全部排除。仍须核对许可、隐私、校验值与回退。

2026-12-28 REQ-014 收尾复核，沿用 REQ-026（42810a3）的候选包证据，**暂不建议外测**。隔离测试仍有符号链接缺测和 T2 偶发差异。待同一候选包完成下列安装至卸载的实机全流程、P0/P1 排查、许可与隐私检查，补齐包校验值及回退验证后再评估。

2026-12-28 REQ-044 收尾复核，沿用 REQ-026（42810a3）的候选包证据，**暂不建议外测**。本次仅修复第 12 集长路径播放且未部署安装版；同一候选包安装至卸载实机全流程、符号链接缺测、T2 偶发差异、P0/P1 排查及许可、隐私、校验值与回退等既有缺项仍在，待取得证据后再评估。

2026-12-29 REQ-045 收尾复核，沿用 REQ-026（42810a3）的候选包证据，**暂不建议外测**。本次修复未部署安装版；同一候选包安装至卸载实机全流程、符号链接缺测、T2 偶发差异、P0/P1 排查及许可、隐私、校验值与回退等既有缺项仍在，待取得证据后再评估。

2026-12-29 部署后复核，仍**暂不建议外测**。用户要求构建部署后，本机安装 `0.4.12+a477b14`（exe SHA256 `FDFEED1564276C1C1CCCB7820EFAA8C86AF53989631AF85683EAA23613228E13`），旧 `b0de399` 已备份为 `MikuBangumi.b0de399.rollback`；启动、进程存活、数据文件保持与系统代理检索通过。同一候选包干净安装至卸载实机全流程、符号链接缺测、T2 偶发差异、P0/P1 全项排查、许可/隐私/校验值与回退包等缺项仍在，故不通知外测。

2026-12-29 REQ-024 后集中复核（[PR #61](https://github.com/KagaMiku39/miku-bangumi/pull/61)（合并状态以 GitHub 为准）；`main` `73520b8`；核对既有台账/链计划、`check.ps1 -Agent dsh` LOCAL PASS、复核时开放 PR 仅本项（创建前为 0），未构建/部署/安装；未访问真实用户数据、片源/下载网络或用户凭据，仅只读 GitHub 元数据与本地检查）：**暂不建议外测**。与最近部署候选 `0.4.12+a477b14`（exe SHA256 `FDFEED1564276C1C1CCCB7820EFAA8C86AF53989631AF85683EAA23613228E13`）相比，当前 `main` 已前进 38 个提交（含 REQ-027、REQ-024 等修复/验证），但**本机未发现从当前 `main` 构建的候选安装包，也没有从该版本干净环境安装到卸载的实机证据**（`Build-Installer.ps1`/`Prepare-Engine.ps1` 本次未执行，仓库根与 `.dsh` 未发现候选包/校验和产物）；REQ-024 本轮验证仅到 Release 构建 0/0、隔离安装器事务/Function（22 项事务+卸载媒体/自启识别/版本一致性检查）、Desktop 1476（含 5 项新断言）、LoginShortcut 43、SwitchRecovery 54 与脚本语法检查（`Sandbox.ps1`、真实安装/升级/卸载/登录重启未执行；四组件再分发许可未完成独立评估）。因此仍缺：同一候选包的干净环境安装→启动→检索→订阅→同步补集→下载速度→暂停恢复→断网重连→重启保留→播放→退出/卸载保留数据的实机全流程；可识别测试包的位置、提交、SHA256 与可用回退；包内无个人配置/凭据与组件许可核对；既有隔离缺项（`Tests/Recycling` 在 `Program.cs:64` 符号链接缺权限、T2 历史 21 与 22+2 偶发差异待查）；实网/真实环境待验项（REQ-010 `Baseline<0` 手动 latest-only、REQ-013 部分源错误实网表现、REQ-022 四客户端速度/并发对比需用户确认范围、REQ-023 真实重连/热点/代理路由、REQ-025 真实用户副本/安装版恢复、REQ-027 真实用户副本/qB 回收站）。本次未重跑完整隔离测试套件，结论仅基于既有记录与当前基线核对；不代发安装包、不通知“可邀请少量用户测试”。独立只读复核（DSH 子智能体，固定 head `801e855`/base `73520b8`/PR #61，只读源码/台账/GitHub GET，未运行构建/测试、未写文件）：**无阻塞，可合并**；独立判断当前证据不足、不应触发外测通知；仅建议精确化开放 PR 计数、网络/凭据措辞与 REQ-024 证据概括，均已按建议修订（仅文案，无代码/测试/队列变化）；最终文案 head 交同一只读复核者确认。下一步：先由用户确认构建/部署与实网测试范围，在同一候选版本上补齐上述实机全流程、P0/P1 排查、许可/隐私/校验值与回退证据后，再按本条条件重新评估；不空等用户反馈，队列继续 REQ-042。

2026-12-29 REQ-041 收尾复核，仍**暂不建议外测**。本次仅在临时目录用合成文件与测试密钥做隔离选型原型，未构建安装包、未安装/升级/实机验证，未访问真实用户数据；同一候选包干净环境安装至卸载实机全流程、符号链接缺测、T2 偶发差异、P0/P1 全项排查、许可/隐私/校验值与回退等既有缺项仍在，待取得证据后再评估；不通知“可邀请少量用户测试”。

待验。沿用 REQ-026 的记录，每次基础功能收尾时复核，满足条件立即在当次回复告诉用户“基础版已可以邀请少量用户测试”，同时在本条记录版本和证据。最迟在 REQ-024 后集中核对一次，已通知的相同版本不重复派单。无需等到边下边看、远端更新或界面优化完成。

- 对同一候选构建验证干净环境安装、启动、检索、订阅、同步补集、下载速度、暂停恢复、断网重连、重启保留、播放、退出与卸载保留数据。按 [基础功能验收](workbench/docs/remote-updates.md) 区分模拟与获准的真实环境证据。核对包内无个人配置和凭据，组件许可允许目标试用范围。
- 核心路径通过、无未解决的 P0/P1 和阻断试用的回归，具备可识别的测试包和可行的恢复方式，才作上述通知。附版本、提交、包位置与校验值、验证环境、建议试用步骤、已知问题、回退与脱敏反馈方法。不承诺零缺陷，不自动发给他人。
- 证据缺失时明确报告“暂不建议外测”、具体缺项和下一步。关键故障按 REQ-040 先修。只缺外部验证条件时保留待验记录，下次取得证据再评估，不空等用户反馈或阻塞无关工作。后续版本有回归时撤回对应版本的试用建议。

2026-12-30 发布节奏复核：本条是“邀请外测/小范围试用通知”的门禁，不是每次 GitHub beta/稳定版发布的前置；日常发布节奏与稳定版门禁见 REQ-056。满足 REQ-056 可按通道发布，但只有满足本条才通知“可邀请少量用户测试”。当前对外测结论仍按最新证据评估，不因发布自动变为可外测。

## REQ-044 PotPlayer 播放第 12 集失败

2026-12-28 用户报告，P1 待调查。Windows、PotPlayer，应用和播放器版本、下载状态、复现频率及可靠绕行均待核实。点击《被流放的超能附魔师…》第 12 集播放，预期打开对应视频，实际提示“无法找到该文件，文件不存在或被锁定”。已阻断该集播放，范围未知，排在涉及整机断网的 REQ-023 后，关联 REQ-027。

对照同集直接打开和相邻集播放，分段核对选集记录、实际文件可读性、下载完成或移动时序、路径及播放器参数传递。用隔离文件验证空格、特殊字符、占用、缺失及重扫后重试。不能从提示推断删除、锁定或路径失效。记录脱敏证据，定位后仅修已证实根因，验证正确播放、失败提示和原文件不变。

2026-12-28 pc-b 修复，[PR #46](https://github.com/KagaMiku39/miku-bangumi/pull/46)（合并状态以 GitHub 为准），**未部署安装版**。原 owner Codex 于 23:37 额度耗尽停写；用户明确授权 DSH 在本会话接续本项（仅代码修复，不含 UI；界面需求留给 MiniMax Code）。根因：文件完整可读、qB 进度 1 且路径正确，但交给播放器的完整路径 282 字符，超过 Win32 传统 260 上限；本机 PotPlayer 用原路径稳定弹出上述错误，`\\?\` 前缀无效，186 字符短目录联接可正常播放。修复只改播放参数：路径 ≥260 时才在 `%LOCALAPPDATA%\MikuBangumi\.play\<目录哈希>` 创建/复用到视频目录的 junction，播放器收到短联接路径；原文件、目录名、qB 任务和种子均不动，真实目录冲突或创建失败时回退原路径。Release 零警告，Desktop 1366、Feed 49、SwitchRecovery 54、Downloader 41 通过；新增 28 项隔离测试覆盖长/短路径、259/260 边界、特殊字符、相邻集、占用、缺失、重试、超长文件名回退与安全回退。实机用编译后的 `Host.Play` 打开原第 12 集成功，无错误框，3 秒读约 3.9 MB，原文件未变。独立只读复核未发现阻断问题；其指出的“父目录自身为联接时别名被重复重建”已改用直接目标比较修复，并补父目录联接复用回归。依据：[Microsoft MAX_PATH](https://learn.microsoft.com/windows/win32/fileio/maximum-file-path-limitation) 与[同症状案例](https://www.cnblogs.com/Yuan2036/articles/18627920)；原案改用短目录联接以保留原文件与目录结构。安装版 0.4.12 不含此修复，待用户要求后交付；极端超长文件名（短联接仍 ≥260）或创建失败保持修复前行为。

2026-12-29 用户要求构建部署：main `a477b14` 的 Release 单文件构建部署到 `C:\Users\KagaMiku39\AppData\Local\MikuBangumi`；ProductVersion `0.4.12+a477b147a3d636563617a4ff674b7bc8aceddc1b`，exe SHA256 `FDFEED1564276C1C1CCCB7820EFAA8C86AF53989631AF85683EAA23613228E13`。旧版 `b0de399` exe 备份为 `MikuBangumi.b0de399.rollback`（SHA256 `7CB4C9F9DF858F6C5AD06B0D06311DD85538B714214A335F347A15480E592AA7`）。新进程启动后 library/state/direct-subs/direct-plan 哈希与部署前一致；真实播放仍需用户用安装版第 12 集复验。

## REQ-045 新番表 2027 年冬季与「其他」空白、持续加载

2026-12-28 用户报告，P2 待调查。应用版本、等待时长、网络条件和复现频率待补。新番表选 2027 年冬季、全部，预期列出当季新番，实际空白，底部显示“正在读取 yuc.wiki...”。用户当时可在浏览器查看 [季度页](https://yuc.wiki/202701/)，页面标注收录 63 部，可临时查阅，不能据此认定应用收到同一响应或站点无数据。关联 REQ-009、013，排在网络与检索排查后、一般优化前。

2026-12-28 用户补充并要求提高优先级：「其他」分类同样没有数据；2027 年冬季是一直停在“正在读取 yuc.wiki…”，而「其他」一直没有数据。yuc.wiki 上已有对应数据，是应用没有成功抓取/解析。该入口影响新番发现与追番，用户明确要求提前，故由 P2 上调为 P1 并移到队首；关联 REQ-009、013。

比较请求完成情况、响应内容、解析数量、缓存、筛选与界面刷新。隔离回放有效页面、超时、空响应和解析失败，复测切季返回及重试。有效数据应可见，失败须结束等待并能重试。63 仅为当时对照，记录各阶段脱敏证据及差异原因。

2026-12-29 pc-b 修复，[PR #48](https://github.com/KagaMiku39/miku-bangumi/pull/48)（合并状态以 GitHub 为准），**未部署安装版**。根因两处解析缺口：2027-01 页面改用 `title_main_r` 详细卡片、没有 `date2`/`div_date`，旧解析得 0 部且抓取成功不写缓存，界面一直等待；当季「网络放送 & 其他」卡片用 `div_date_`/`pmfs2`（2026-04 部分 `pmfs`），旧解析精确匹配 `div_date`，导致「其他」恒空。修复：旧周表兼容下划线与新时间类，并截断到新版详细列表之前；两版都解析，旧周表优先，按规范化标题或封面去重后补入新版独有卡片，详细列表内部重复也去重；新版卡片以自身 `<!--#` 标记为边界读取标题、封面和 `broadcast_r`，缺标记时回退到卡片起点，不跨卡借封面或放送；无星期（网络放送）归「其他」；http 封面规范化为 https 并让短名详情兼容；yuc 返回 0 行且未取消时结束加载提示重试。Release 零警告；YucCalendar 21 项（新增 10）、Desktop 1366 项通过。真实页面回放：2027-01 63 部（其他 2）、2026-10 75 部（其他 4）、2026-04 74 部（其他 5），放送时间无空，2027/2026-10 封面无空（2026-04 1 部外站封面按既有安全规则置空）；编译后 `YucFeed.Read` 实网成功返回 2027-01 63 部与 2026-10 75 部并写入缓存。两轮独立只读复核均未发现阻断正常 2027/2026 页面链路的问题；首轮 3 项（混合排版独有卡片、卡片边界与封面/broadcast 归属、空结果取消检查）与复审 2 项（`future_intro_` 前置时不截断卡片、详细列表内部重复去重）条件缺陷均已修复并补回归。未部署；动态漫/泡面番 `future_*` 列表沿用旧行为未并入主表。

2026-12-29 用户要求构建部署：与 REQ-044 同一安装版 `0.4.12+a477b14`（exe SHA256 同上，旧 `b0de399` 已备份为 `MikuBangumi.b0de399.rollback`），并把新版 `使用说明.txt` 一并更新。部署后进程存活、数据文件哈希与部署前一致；2027-01/其他 解析已用真实页面与编译后 `YucFeed.Read` 验证，安装版 UI 的首次加载与缓存刷新仍需用户实机复验。

## REQ-046 我的番剧批量管理与取消追番

2026-12-28 用户新增，P4 待开发。关联 REQ-027。普通状态单击番剧卡片进入选集播放，将普通页“取消追番”按钮改为“批量管理”。管理模式参照下载列表多选，单击卡片切换选中状态，可对选中番剧批量取消追番。保留卡片右键菜单单个“取消追番”，选集播放弹窗内单击行为不变。

验收普通与管理模式切换、空选、多选、反选、退出及部分失败反馈。只取消选中订阅，不联动停止下载或删除文件。排在基础验收和同机边下边看之后、一般图标微调之前。

2026-12-29 pc-b 实现并验证（[PR #64](https://github.com/KagaMiku39/miku-bangumi/pull/64)（合并状态以 GitHub 为准）；基线 `d85d111`；提交 `ff6c620` 实现/测试、`2fd29c5` 首轮复核修复与补测、最终测试/文案/台账/队列提交见 PR；未部署安装版、未触碰真实用户数据/真实下载网络/用户 qB、账号、网络或凭据；仅 worktree、临时目录与合成数据）：**我的番剧批量管理已完成，待按已审 head 合并**。普通模式单击封面仍打开选集（本地文件夹卡仍浏览、等待新集仍提示），Ctrl/Shift 多选保留给「下载计划」；底部「取消追番」改为「批量管理」；管理行提供「全选/取消全选」「反选」「取消追番」「退出管理」（保留「下载计划」「打开目录」），全选/反选/Ctrl+A 只作用当前筛选，退出管理、Esc（先清搜索再退出）或切换页面均退出并清空选择；进入管理会清空已有选择。管理模式单击卡片只切换选中（Shift 连选、Ctrl 切换、Enter/空格切换），不打开选集/播放。批量取消仅移除选中直连追番及其待加集意图与 LatestOnly/ManualThrough/Requested 追更偏好，不调用 RemoveDownloads、不停止/删除任务、不删除文件或回收目录；确认框列数量与前 4 部标题、注明只取消追番且任务文件保留、无移除下载勾选、默认「返回」。本地视频卡与非直连追番（如开启蜜柑扩展后的蜜柑番剧；右键单部退订）不参与批量取消：只选中它们时不改数据并提示原因，混合时保留并在确认框/状态栏按项数反馈；蜜柑退订入口由旧整页按钮迁至卡片右键单部（原「退订」窗口与清理逻辑不变），直连右键单部流程不变（默认保留任务和文件，显式勾选才回收）。管理模式中右键单部取消/「仅此番下载计划…」不再丢弃批量选择：单部走显式目标 `Unsubscribe(id)`，成功或本地清理后只移除该 id；计划菜单在返回后恢复原选择/锚点。失败：`DirectStore.Save` 失败整批回滚并报「取消追番失败」；订阅已保存而清理阶段失败报「已取消 N 部追番，清理未完成」并保留待加意图/跳过项；批量确认前选择或订阅变化（含等待空位后）提示重新选择、不打开确认框。选集播放弹窗内单击行为未改。设计依据：仓库下载列表多选先例 + [NN/g Bulk Actions: 3 Design Guidelines](https://www.nngroup.com/videos/bulk-actions-design-guidelines/) / [Hashicorp table multi-select](https://helios.hashicorp.design/patterns/table-multi-select)；沿用既有 Poster 选中描边/对勾与 SoftButton 角色，管理图标用既有 Segoe MDL2 E762，无新素材/许可事项。测试与证据：Release 构建 MikanDesk+Tests/Desktop **0 警告 0 错误**（`req046-final-build.log`）；Desktop **1547 项通过** = main 基线 1496 + 新增 52 项（`Tests/Desktop/LibraryManageTests.cs`）− 移除 1 项旧「取消追番」按钮启用断言（`req046-final-desktop.log`；旧断言更新保持数量）。覆盖普通/管理切换与选集不变、单击切换不打开播放、空选反馈、多选、全选/取消全选、Ctrl+A/反选只作用当前筛选、搜索与星期筛选真实隐藏项裁剪与重算、退出按钮/Esc/切页、直连+本地+非直连混合的批量成功/跳过/部分反馈、纯跳过、任务/文件/进度零改动、意图与偏好只清被取消项、保存失败回滚、清理阶段部分成功、等待空位期间选择变化、蜜柑右键单部退订入口（正常/管理模式）、管理模式右键单部取消保留多选（仅验证直连/蜜柑弹窗取消路径）、最小窗与底栏不重叠。视觉：本会话无法核实独立 MiniMax M4 接口，未调用/未伪造；按 pilot 回退由 owner 以 175% DPI 明暗截图（`req046-final-{normal,manage-light,manage-dark,confirm}.png`）复验层级/对齐/裁剪/主题/操作语义，未发现需修改项。独立只读复核（DSH 子智能体 `reviewer-req046`，固定 head/base/PR，严格只读，未运行构建/测试/写文件）：第 1 轮（head `ff6c620`）**无阻塞，可合并**：0 阻塞/0 重要/4 次要/2 文案；4 次要均已处理/补测（管理模式右键保留多选、筛选真实隐藏项、纯跳过/等待变化/星期裁剪、旧注释），2 文案已改（使用说明澄清；跳过汇总改「非直连追番」）。第 2 轮（head `2fd29c5`，实现+52 项测试+使用说明）**无阻塞，可合并**：0 阻塞/0 重要/3 次要/1 文案；采纳：等待空位「不弹确认框」断言改为状态收敛后直接检查 `OwnedForms`（最终 head），失败处理 PR 表述限定批量/无参路径（最终文案），使用说明明确「开启蜜柑扩展后」右键退订（最终文案）；披露未自动化项：管理单部实际移除成功分支、`RemoveSeries(single=true)`、计划菜单恢复、等待期间订阅变化、Enter/Space，均由源码核对，不宣称测试覆盖；既有单部清理失败后 `picked` 保留（非本轮引入，未改）。最终测试/文案/台账/队列 head 交同一复核者只读确认后按已审 SHA 合并。限制：未在真实用户库/蜜柑账号/安装版走查；批量流程不调用 qB、未做真实任务联动；批量取消不支持非直连追番；不提供撤销/恢复订阅；清理阶段偏好保存失败不回滚（沿用既有 `DropDirectSubscriptionPrefs` 语义）；仅本机 175% DPI 截图。`queue.json` 更新：移除 REQ-046、`last_device=pc-b`、`next=[REQ-004,REQ-009]`、`paused=[REQ-015,REQ-028]` 不变；链以合入后 `chain.ps1 advance` 实际返回为准。

2026-12-30 用户补充：普通模式单选态无必要；选中态只保留在「批量管理」内，取消普通模式选中另列 REQ-049（不改本条已合并的批量取消追番语义）。

## REQ-048 本地模型 API 调用 Skill 与多模型 Agent 协作

**状态：P3 已交付并通过隔离验收，真实模型对比待验（用户 2026-12-29 新增）。** 目标是在有限云端额度和上下文预算下，让现有 Agent 能通过本机模型 API 把整理日志、摘要、分类、批量草稿、初筛或独立复核交给本地/低价模型，云端强模型保留判断、架构和最终复核；不新增常驻自动 Agent、不改变用户已登录的账号和全局模型设置。

### 用户要求与必须遵守的调研前提

- 动手前必须实际检索 GitHub 及国外开源项目的源码、README、服务端协议或官方文档，比较可直接调用本地模型 API 的成熟架构；不能只凭记忆、二手文章或一个项目下结论。开工时记录日期、版本/提交、许可证、Windows 可用性、安装体积、上下文固定开销、隐私与失败路径；模型兼容性需查 Hugging Face/Ollama 等模型卡或实测，不能假定任意 GGUF 都支持工具调用。
- 先分清两类需求，不能把 Skill 当作宿主 provider 配置：① 把本地模型作为当前主 Agent 的推理后端，应由宿主原生配置或网关接入，Skill 不负责替换运行中的模型；② 保留当前强 Agent，按需委托本地模型做只读子任务，才适合 Skill + 辅助脚本，必要时再升级成 MCP 工具。
- 首轮代码/文档检索到的候选（实现前按当时版本复核）：[Ollama](https://github.com/ollama/ollama) 提供本地模型服务、REST API 及官方 `ollama launch codex|claude|dsh` 等宿主集成，可直接作为本机运行时；[Codex 配置](https://developers.openai.com/codex/config-reference) 已支持 `--oss`、`oss_provider = "ollama" | "lmstudio"` 和自定义 `model_providers`；[llama.cpp](https://github.com/ggml-org/llama.cpp) 提供本地推理与 OpenAI 兼容的 `llama serve`，但工具调用依赖模型模板及服务端参数（如 `--jinja`）并需实测；[PAL MCP Server](https://github.com/BeehiveInnovations/pal-mcp-server)（原 Zen MCP）以 provider 抽象层把 Ollama/自定义模型和其他 CLI 接入多模型工具链，并提醒工具 schema 会常驻消耗上下文；[LiteLLM](https://github.com/BerriAI/litellm) 是自托管统一网关，覆盖 Ollama、LM Studio、vLLM 等，并提供路由/回退/用量控制，但组件和配置明显更重。还可比较 `mcp-llm`、`unlimited-mcp` 等新项目，但先核实维护活跃度、Windows 支持、许可与工具 schema 开销，不直接整体引入。
- 首轮建议：第一版做**薄的 `local-llm-api` Skill + 仓库内便携脚本**（优先使用标准库或本机已有 Python/PowerShell，不安装全局依赖），默认面向本机 OpenAI 兼容端点（Ollama、LM Studio、llama.cpp、vLLM 等），同时允许每个端点的原生差异通过显式适配处理；只有确实需要多个 Agent 自动调用、结构化参数或反复审计时才评估独立 MCP 服务或 LiteLLM/PAL，不能为了“能调本地 API”同时引入多套网关/代理。

### 写入位置与接口设计

- `AGENTS.md` 只保留“何时调用、先读哪个 Skill、不得做什么”的极短入口（首版先不写，等 Skill 实测后只加一条指针）；不要把端点清单、协议、Prompt 或脚本细节写进常驻 AGENTS，以免每轮固定消耗上下文。Skill 采用标准 `SKILL.md`（`name` 与准确的 `description` 说明何时使用），需要时由宿主按描述加载；脚本、示例、模型画像放同目录 `scripts/`、`references/`，按需读取。
- 推荐落点 `.agents/skills/local-llm-api/`（与仓库既有共享 Skill 一起由宿主发现；若实现时核实某端只读专属目录，仅做薄入口/安装说明，不复制三份会漂移的长说明）。Skill 必须说明触发与不触发边界：适合日志压缩、长文本抽取、批量分类、草稿测试/审查；不适合未经核实替代高风险决策、把本地输出直接当事实或执行会改用户数据的动作。
- 脚本至少提供端点/模型发现、最小连通性检查、一次性或流式文本请求、超时/取消与可读错误；通过环境变量或本机已有配置读取地址/模型/可选鉴权，不把密钥写入仓库、命令历史、日志或返回给模型。默认只允许显式配置的本机回环地址；不自动扫描端口、不默认暴露到局域网/公网、不自动拉取大模型或改宿主全局配置。
- 两端能力要分明：请求前先识别模型上下文长度与工具/结构化输出能力；不支持工具调用的模型只做纯文本子任务，不能让主 Agent 误以为它可以改代码/操作桌面。失败（服务未启动、模型不存在、超时、上下文超限、协议不支持）应清楚返回并停止该子任务，不静默切换到收费云端或伪造结果；强制云端回退需用户明确配置。

### 验收与安全

- 用本地 mock HTTP 服务覆盖模型列表、成功、流式、超时、模型不存在、上下文超限、无工具能力与鉴权失败；Windows PowerShell 7/Python 环境可运行，缺运行时不安装全局包、不修改注册表；实际本机运行时可用时再做一次最小 smoke，记录模型、端点、耗时与估算/实测用量，不把配置值或密钥贴入汇报。
- 与强云端模型在固定的窄任务上对照（摘要/抽取准确性、人工返工、总耗时和额度消耗）；只有同一输出质量达标且总成本/时延有收益才扩大使用。本地模型输出标为草稿并附来源片段，由强模型/独立复核校验；不得宣称本地推理必然更快、免费或更准。
- 交付：调研对照与 ADR/取舍说明（开源来源和许可）、Skill 与脚本及测试、必要的最小使用示例和隐私/失败说明；`AGENTS.md` 只在有实测收益后增加不超过一小段的触发规则。完成证据写入本条和对应 PR，未实机验证项单列。

2026-12-30 pc-b Codex，[PR #90](https://github.com/KagaMiku39/miku-bangumi/pull/90)，基线 `fe87bba`，实现 `2961a59`，修订 `28a036a`。合并以 GitHub 为准。已交付 [local-llm-api](../.agents/skills/local-llm-api/SKILL.md)、[选型与对照](../.agents/skills/local-llm-api/references/decision.md) 和 [用法](../.agents/skills/local-llm-api/references/usage.md)。对照 Ollama、llama.cpp、PAL 的标签、源码、许可和模型卡。脚本限定已显式确认的本机服务与能力画像，仅接受文本，拒绝代理、重定向、工具回包和自动回退。未改宿主设置、AGENTS 或安装版，无界面变动。

- 规范根 `.dsh/req048/` 下 `mock.log` 初测 8 组通过。DSH 首次退出码 1（authorization），未获得原始状态码，不能推断余额。探针通过后第二次首行不匹配。按用户指令恢复，第三次同材料原入口 `dsh90-3.log` 134 秒，版本和标识匹配。采纳三项意见。长连接和字段名误报在 `before3.log` 复现，按 SSE 结束事件交付，密钥只查返回数据和输入。避免旧版日期自动转换，修正 JSON 对象被管道展开的问题。PowerShell 7.6.9 与 Python 3.12 下 `mock4.log` 共 11 组通过，技能校验通过。最终提交复核见 PR。无二进制构建。
- DSH `dsh90-4.log` 286 秒，对应 `e5a28f9`。在 `before4.log` 中复现 CR 分隔流在长连接上超时和数字密钥被返回到用量字段，两处已修复。原 PowerShell -notmatch 默认忽略大小写，实际接受大写模型 ID，现显式限定 ASCII 并加混合大小写样例。模型列表中不符合约定的 ID 仍按不可信协议报错。回环测试增至 14 组，全部通过（`mock5.log`）。
- 未发现获准的模型服务，真实模型 smoke、与强模型的准确性、返工、总时延、额度对比和 PowerShell 7.4 实机待验。固定抽取样例仅作可复验基准，不据此扩大使用或声称收益。


## REQ-049 我的番剧普通模式取消单选态

2026-12-30 用户补充，P5 已实现并隔离验证（体验微调）。关联 REQ-046、REQ-001。用户附「我的番剧」截图指出：已有「批量管理」多选，普通模式再保留单选没有必要，因为单击封面本来就会进入番剧页（选集/播放）。截图底部是「批量管理」按钮、状态栏为「已退出批量管理。」，但页面仍显示「已选 1 部」，且一张卡片保留青色描边与对勾。

现状（main `005c5bd`）：普通模式单击卡片 `OpenPoster` 会先写入 `picked`，卡片随之显示描边/对勾和「已选 N 部」；右键单部「取消追番」「仅此番下载计划…」也把该卡片写入 `picked`；选集/播放与「下载计划」读取 `picked` 作为范围；Shift/Ctrl 点击与 Ctrl+A 在普通模式也会产生选择。因此 `picked` 同时承担批量作用域、单部临时目标和常驻高亮，退出管理后只要再单击卡片就会重新留下选中态。

需求：把选中态收回到「批量管理」内，普通模式不再有单选/多选。

- 普通模式单击封面、按 Enter/空格直接进入该番选集/播放（本地文件夹卡浏览、等待新集提示不变）；不写入或保留选中，不显示卡片描边/对勾与「已选 N 部」；选集弹窗关闭、取消操作或返回列表后仍无选中。选择手势（Shift/Ctrl 点击、Ctrl+A、全选/反选）只在「批量管理」内生效。
- 「批量管理」保留既有选择与批量取消追番：进入清空旧选择；单击切换、Shift/Ctrl、全选/反选、Ctrl+A 只作用当前筛选；选中样式与「批量管理 · 已选 N 部」只在该模式显示；取消追番确认、跳过本地/非直连、失败回滚、退出/Esc/切页清空均沿用 REQ-046，不改「只取消选中直连追番，不停止/删除任务和文件」的语义。
- 普通模式右键单部「取消追番」仍只处理该番（默认保留任务和文件，显式勾选才回收；本地/蜜柑规则不变），「仅此番下载计划…」仍只针对该番，两者取消、完成或返回后都不留下选中态。普通模式底部「下载计划」不再依赖普通模式单选来限定范围（无选中时沿用现有的「全部」语义）；批量管理中由选中限定「下载计划」及右键「仅此番」返回后恢复原选择的行为保持不变。
- 退出批量管理后干净回到普通模式：无计数、无描边/对勾、无残留选择；不把旧选择带入普通模式，不因切页、搜索或星期筛选留下选中。

验收：175% DPI、明暗主题与最小支持窗宽下截图对照：普通模式单击、右键取消追番或计划返回后无「已选」计数与卡片选中样式；仅批量管理出现选中样式与计数；退出后清空。回归单集/选集播放、本地文件夹浏览、等待新集、右键单部取消（直连/蜜柑/本地记录）、普通模式「下载计划」全部范围与右键「仅此番」、批量管理选择/筛选裁剪/批量取消/失败回滚/Esc 与切页退出、键盘焦点。

隔离运行 Desktop 测试并更新固化旧普通模式选中行为的用例（如 `LibraryManageTests`、`CalendarDownloadTests`、`LocalLibraryBoundaryTests`、`DesktopTests`）；新增断言覆盖普通模式无残留选中、批量模式仍可选、「下载计划」作用域与右键单部目标不写回 `picked`。仅 worktree、临时目录与合成数据，不访问真实用户数据、真实网络或安装版。

### 交互调研（2026-12-30，只读核对固定版本源码/文档）

- **Radarr v7.2.0**（[MovieIndexPoster.tsx](https://github.com/Radarr/Radarr/blob/214e453efb4a88e269bf61332b511b98c760efba/frontend/src/Movie/Index/Posters/MovieIndexPoster.tsx#L147-L219)、[选择模式按钮](https://github.com/Radarr/Radarr/blob/214e453efb4a88e269bf61332b511b98c760efba/frontend/src/Movie/Index/Select/MovieIndexSelectModeButton.tsx#L16-L24)、[PR #11187](https://github.com/Radarr/Radarr/pull/11187)）：普通模式海报是链接，单击进电影页；只有「Edit Movies」选择模式下单击才切换选中、Shift 连选，退出模式先 `reset` 清空选择。普通浏览不保留选中。
- **AutoBangumi 4.0.2**（[bangumi.vue](https://github.com/EstrellaXD/Auto_Bangumi/blob/84f93f64598d630c09f6fd705c79584fb9deb96d/webui/src/pages/index/bangumi.vue#L103-L110)、[种子列表](https://github.com/EstrellaXD/Auto_Bangumi/blob/84f93f64598d630c09f6fd705c79584fb9deb96d/webui/src/components/ab-torrent-list-page.vue#L107-L126)）：番剧卡片点击打开信息/规则弹窗，无选中态；批量选择只在独立的种子列表页（该页本来就是管理工作台，行点击=选中），每次载入清空。
- **ani-rss v4.1.7**（[卡片](https://github.com/wushuo894/ani-rss/blob/74ef25d441efc21052f0f368268f597538f195d0/ani-rss-ui/src/view/home/AniCoverView.vue#L198-L203)、[订阅管理](https://github.com/wushuo894/ani-rss/blob/74ef25d441efc21052f0f368268f597538f195d0/ani-rss-ui/src/view/home/ManageView.vue#L116-L124)）：卡片点击直接进播放/详情；批量操作在独立「订阅管理」弹窗，表格复选框常驻并显示已选数，筛选变化、重新拉取、打开时清空选择。与米库「批量管理」同构。
- **Jellyfin Web 12.4**（[cardBuilder.js](https://github.com/jellyfin/jellyfin-web/blob/c873becac502a58e588b21a5e221faae63d52b03/src/components/cardbuilder/cardBuilder.js#L873)、[multiSelect.js](https://github.com/jellyfin/jellyfin-web/blob/c873becac502a58e588b21a5e221faae63d52b03/src/components/multiSelect/multiSelect.js#L401-L417)）：卡片本身是链接进详情；右键「Select」或约 550ms 长按进入多选，进入后点击改为切换选中，关闭或离开页面清空。
- **Immich v4.0.1**（[Thumbnail.svelte](https://github.com/immich-app/immich/blob/9fb8ce76f51f86d7d84e876dc7628e8fc3f00278/web/src/lib/components/assets/thumbnail/Thumbnail.svelte#L395-L417)）：缩略图点击进查看器，复选框只在悬停/已选/候选时出现，离开页面清空；说明常驻复选框并非主流。
- **qBittorrent WebUI v5.3.2**（[dynamicTable.js](https://github.com/qbittorrent/qBittorrent/blob/5bb766141be56ac2597f5457b99c6129b32514ee/src/webui/www/private/scripts/dynamicTable.js#L136-L184)）：纯管理表，单击行=选中；该页没有「单击打开详情」的语义，不作为番剧卡片页的直接先例。
- **交互设计资料**：[Material Design 1 · Selection](https://m1.material.io/patterns/selection.html) 建议避免常驻复选框、选择后进入选择模式并在退出/执行操作后清空；[NN/g Bulk Actions](https://www.nngroup.com/videos/bulk-actions-design-guidelines/) 建议显式批量入口、上下文操作栏与清晰计数。

结论：普通模式只做导航、`picked` 仅在「批量管理」期间有效，与 Radarr、Jellyfin、AutoBangumi、ani-rss 的做法一致；不需要常驻复选框或改造现有选中样式。ani-rss 在筛选变化时清空选择，而 REQ-046 现有「筛选隐藏项裁剪并保留选中」是已验收行为；本项不改变批量模式的筛选语义，只要求普通模式不产生/保留选中。若后续想降低批量入口成本，可另评「悬停/键盘焦点复选框」或右键「选择」入口，不阻塞本项。
UI 改动按 REQ-001/REQ-040 实际调用 MiniMax M4 官方 API 审查（默认 high，记录模型/effort/截图/tokens/发现采纳与日志），并做 DSH 独立只读复核与 check/CI 后按流程合并。

2026-12-30 pc-b 在 [PR #92](https://github.com/KagaMiku39/miku-bangumi/pull/92) 实现并隔离验证，基线 `940e9bf`，实现 `10c37fc`。合并状态以 GitHub 为准，未部署安装版。

- 采用上文 Jellyfin Web、ani-rss 的浏览与管理分离思路，复用既有控件。普通单击、Enter、空格直接打开目标，键盘焦点与选中样式分开。本地浏览、等待新集、下载列表快捷键沿用原逻辑。仅管理模式允许选中、计数与批量操作，筛选保留可见交集，退出、Esc 或切页清空。右键单部计划、取消追番直接传目标，蜜柑下拉仅列该番。底部计划普通默认全部，管理默认可安排的所选追番，单部计划不改原选择和锚点。
- 隔离合成数据，修复前单击返回后残留选中，修复后 Release 主程序与 Desktop 测试构建均 0 警告 0 错误，专项 `--library-check` 64 项通过。覆盖键盘、右键计划与退订返回、直连默认保留、蜜柑/本地边界、筛选、失败回滚及退出。完整测试曾在星期弹层高亮断言中断，诊断确认非活动测试窗口打开菜单时两色正确，随后因 `AppFocusChange` 提前关闭。仅在该用例建立窗口及星期按钮焦点，保留原断言。短路径、独立桌面全量 Desktop 1736 项通过。日志 `.dsh/req049/{before,lib2,desktop-diag,desktop-focus}.log`。
- MiniMax-M4，官方 `https://api.minimax.cn/anthropic/v1/messages`，五轮 high。日志目录 `.dsh/req049/`，依次为截图数、输入/输出、缓存读取。`design.log` 0 图 127/1042、192，`visual.log` 4 图 9057/4388、0，`exit.log` 4 图 9022/2023、0，`actions.log` 4 图 4017/1493、0。采用保留底栏入口与细灰键盘焦点的方案。175% DPI，最小客户区 930×548 逻辑像素，明暗主题普通/批量与批量/退出对比共 6 张不同截图。复核仅管理中显示 3 个青框勾和计数，退出清空，未见重叠裁切。按建议补明色选集、菜单、退订与计划 4 张图，确认单部范围、默认保留任务和文件。交互由隔离测试验证。补充 `mikan.log` 明色 1 图 2018/978、128，确认从播放页打开「选集下载」后，内容标题、唯一一行及追更范围一致，无遮挡。最终专项另 10 张图与此前送审图的 SHA-256 逐一相同。
- DSH 首轮 A（`8722e54`，`.dsh/req049/dsh92-a.log`，约 162 秒）未发现差异内缺陷，提示核对选集调用点。沿调用链复现蜜柑从播放切换到选集下载会扩大到其他番剧，已显式传入原番 ID。新用例先失败，修复后 Release 零警告零错误，专项 65、独立桌面全量 1737 项通过，见 `.dsh/req049/{lib-mikan-before,lib-mikan,desktop-mikan}.log`。DSH 只读复核按 12000 字符上限分为选择与选集、计划与退订两包。最终 head、复验结论及检查以 PR #92 为准。

## REQ-050 暂停全部、立即同步与自动同步开关的统一控制

2026-12-30 pc-b Codex，[PR #88](https://github.com/KagaMiku39/miku-bangumi/pull/88)，基线 `9d3560e`，实现 `b024892`，复核修订 `0740ece`，合并状态以 GitHub 为准。复现旧暂停集合清空后无出口。按下文 #85、#86 调研与 [qB 5.3.1 读回定义](https://github.com/qbittorrent/qBittorrent/blob/release-5.3.1/src/webui/api/synccontroller.cpp) 实作。先保存全局暂停，隔离旧检索回包，内置会话启停核对布尔值。仅命令不支持才按已核实任务降级。单独暂停、失败和外部任务不因继续而启动。自动同步锁定原值，开启时恢复补查，F5 不再解锁。严格暂停先核实设置。

- 主程序及 DesktopTests Release 0 警告 0 错误。合成数据、独立短临时路径、HTTP 桩，桌面全量 1712，暂停专项 27、侧栏 40、网络设置 5（含重叠），Feed 83、Downloader 41、LoginShortcut 43 通过。普通长临时路径超出既有 junction 样例边界，改用短目录。延迟回包测试改投到当前窗体，避开旧用例释放的共享句柄。未连接实际下载器、真实站点、实际账号或安装版。重启及旧引擎均为模拟，REQ-043 同一候选包实机闭环等证据仍缺，暂不建议外测。
- 日志在规范根 `.dsh/req050/`。MiniMax-M4，`https://api.minimax.cn/anthropic/v1/messages`，正式 high，依次记输入/输出、缓存读取。设计 0 图 `design.log` 357/6000、0 截断，按手册扩大上限并简化问题，`design2.log` 205/5788、128，采用左栏活动标题与计数行，保留顶部宽度。三轮各明暗两张、168 DPI、最小客户区 930×548 逻辑像素。`visual.log` 4466/6423、192，采纳浅色禁用文字加深，原生标题栏和列表横滚不改，复测状态行对齐。`visual-final.log` 4451/5066、192，不把开关滑块移到关闭侧，改明示“自动同步已挂起”。`visual-v3.log` 4451/5849、192，无阻断，原值保留由交互测试复核。
- DSH 隔离只读复核 `dsh88-1.log` 对应 `b024892`，167 秒。采纳批量操作中先设暂停再串行执行，新增三项回归。换源备选未经核实不自动重启，保留原有归属边界，由 DirectSwitchEngine 另行核对。兼容路径通过 RefreshControlsAfterChange 实时回读，桩验证刷新成功。用量及缓存未知。
- DSH `dsh88-2.log` 对应 `44d4498`，125 秒。按建议修订于 `da67de8`，旧恢复集合中缺失的任务等待加载 10 秒后跳过，保留记录不补发。会话恢复前对尚未核实且目录与哈希匹配的独立换源候选另做停用确认。派单拦截原在 Program.cs 绑定，现提取为 BindTransferPolicy，在同一入口直接用 HTTP 桩确认拦截成功。桌面全量增至 1715，暂停专项增至 30，最终截图与 M4 复核版逐图哈希相同。最终提交另在 PR 记录固定版本复核结果。

**原始报告和验收约定**

2026-12-30 用户报告，P2（有隐式绕行「立即同步/重启」，但不丢数据；关联 REQ-010、REQ-022、REQ-023、REQ-040）。用户观察：顶部按钮有时能暂停、有时灰色不可用；不清楚「暂停下载」到底暂停了什么、为何暂停后找不到恢复入口（按钮变灰、任务仍暂停）。用户认为暂停应是全局的，并同时停止同步；要求理清「暂停下载」「立即同步」「自动同步」三个控件的关系，参考开源下载器与追番工具后给出明确方案。用户随后要求补充调研开源动画客户端、影视媒体库与视频下载器，见下方第二轮调研。

当前行为（main `c094823` 源码核对）：

- 顶部按钮只在 `HasRunningDownloads()` 或下载计划运行时可点，否则灰色「暂停下载」。点击后暂停内置活跃任务、把 hash 记入 `prefs.Resume`、置 `state.DownloadsPaused=true`；仅当 `Paused && !running && prefs.Resume.Count>0 && HasDownloadWork()` 时显示「继续下载」，其余显示「暂停下载」且可能禁用。
- 自动同步定时器（个人 RSS `AutoSyncDue` 与直连追番 `DirectSyncDue`）都不检查 `Paused`；暂停时仍会检索，只是不新增任务（`DownloadsPaused` 守卫）。「立即同步」/F5 在全局暂停时会调用 `ToggleDownloads(resumeOnly:true)` 悄悄解除暂停并继续下载。侧栏「自动同步」开关（`prefs.AutoSync`）只停定时器，不暂停正在下载的任务，也不禁用「立即同步」。
- 可复现死路：全局暂停后，在下载列表右键「暂停所选」或按空格执行 stop，会 `prefs.Resume.ExceptWith(所选 hash)`（即使任务已停）；恢复集合清空后顶部变回禁用的「暂停下载」，单个「继续」提示「请先点顶部『继续下载』」，顶部却无「继续下载」可点，只剩「立即同步」会隐式解除暂停或重启/登录恢复可绕行。
- 「严格暂停」是另一套网络安全状态（阻止添加、启动、检索和登录恢复，见 REQ-023），与本次的日常「全部暂停」不同。

第一轮调研：下载器、自动追番与媒体自动化（2026-12-30，只读核对固定版本源码与官方文档）：

- **qBittorrent 5.3.1/5.3.2 把「会话暂停」与「单任务/全部启停」分开**：WebAPI 2.16.2 新增 `POST transfer/pauseSession`、`transfer/resumeSession` 与 `server_state.session_state`（[PR #24269](https://github.com/qbittorrent/qBittorrent/pull/24269)、[transfercontroller.cpp L194–202](https://github.com/qbittorrent/qBittorrent/blob/release-5.3.1/src/webui/api/transfercontroller.cpp#L194-L202)、[go-qbittorrent #193](https://github.com/autobrr/go-qbittorrent/pull/193)）；[PR #20757](https://github.com/qbittorrent/qBittorrent/pull/20757) 说明会话暂停保留每个任务各自的 started/stopped 状态，避免「全部开始」把用户单独暂停的任务也启动。这是本次最直接的机制参考：全局暂停应是独立会话状态，不再从 `prefs.Resume` 或任务列表反推。
- **SABnzbd** 明确区分 Pause（只停下载）与 Pause All（下载、Watched Folder 与 RSS 读取一并停止），`PAUSED_ALL` 会阻止 RSS 执行（[Scheduling](https://sabnzbd.org/wiki/configuration/5.2/scheduling)、[api.py](https://github.com/sabnzbd/sabnzbd/blob/develop/sabnzbd/api.py#L710-L719)）。说明「全局暂停同时停同步」有成熟先例，但必须把范围写清。
- **AutoBangumi** 顶栏的启动/暂停/重启/关闭控制程序后台任务（RSS 轮询、重命名、日历等），与下载器里逐任务暂停/恢复分开；暂停程序不停止 qB 里已在下载的种子，状态栏显示 running/stopped（[REST API](https://github.com/EstrellaXD/Auto_Bangumi/blob/main/docs/api/index.md)、[context.py L332–367](https://github.com/EstrellaXD/Auto_Bangumi/blob/main/backend/src/module/core/context.py#L332-L367)）。米库选择更进一步的「全部暂停 = 内置传输 + 自动同步一起停」，因此更需要持续状态标识与唯一恢复入口。
- **ani-rss** 的 RSS 开关只停定时轮询，关闭后手动「刷新」仍直接执行同步（[RSS 设置](https://docs.wushuo.top/config/basic/rss)、[RssTask.java L113–132](https://github.com/wushuo894/ani-rss/blob/main/ani-rss-application/src/main/java/ani/rss/task/RssTask.java#L113-L132)）。这支持保留「自动同步关时立即同步仍可用」，问题只在立即同步不应偷偷解除全局暂停。
- **Sonarr / Radarr 当前没有全局 Pause all**；在下载客户端暂停不会停 Sonarr 的监控/定时任务，维护者建议用客户端暂停或禁用/重启用下载客户端（[Sonarr #3417](https://github.com/Sonarr/Sonarr/issues/3417)、[#1194](https://github.com/Sonarr/Sonarr/issues/1194)、[Radarr #6457](https://github.com/Radarr/Radarr/issues/6457)）。这是反例：把同步/下载的暂停留给下载器会让用户不知道哪些还在跑，米库应在应用内给出明确总控。
- **JDownloader** 的 Pause 是「不再启动新下载，等当前任务跑完后停止」，与用户期望的立即停不同（[Pause mode](https://support.jdownloader.org/tr/knowledgebase/article/speed-limit-pause-mode)）；本项采用立即停止内置传输（qB 会话暂停）并立即停自动同步。


第二轮调研：开源动画客户端、影视媒体库与视频下载器（2026-12-30，只读核对固定版本源码/文档）：

- **Animeko**（`b855afa0`，[DownloadManagementScreen.kt](https://github.com/open-ani/animeko/blob/b855afa04432bbaab2d1f92361fe4f9c26ba0666/app/shared/ui-download/src/commonMain/kotlin/ui/download/DownloadManagementScreen.kt#L321-L362)、[下载管理文档](https://github.com/open-ani/animeko/blob/b855afa04432bbaab2d1f92361fe4f9c26ba0666/docs/contributing/code/media/media-downloads.md#L85-L97)、[MediaDownload.kt](https://github.com/open-ani/animeko/blob/b855afa04432bbaab2d1f92361fe4f9c26ba0666/app/shared/app-data/src/commonMain/kotlin/domain/media/download/MediaDownload.kt#L160-L170)）：没有应用级「全部暂停」，有单条目「全部暂停/全部继续」与跨条目多选批量暂停/继续；按实际可操作状态启用、任一下载忙碌时禁用；批量操作经队列串行执行，关闭页面不取消已接受命令；`pause()` 只暂停进行中、`resume()` 只继续已暂停，属幂等定向操作，失败项不会因继续而自动重试。未核实其订阅自动刷新是否受下载暂停影响。
- **Kazumi**（`6e894bed`，[download_page.dart](https://github.com/Predidit/Kazumi/blob/6e894bedd02c73e99e92dfcc17101af613dbc485/lib/pages/download/download_page.dart#L91-L101)、[download_controller.dart](https://github.com/Predidit/Kazumi/blob/6e894bedd02c73e99e92dfcc17101af613dbc485/lib/pages/download/download_controller.dart#L783-L808)）：下载管理页有全局「全部暂停/全部继续」悬浮按钮，但仅在未完成记录数 >1 时显示；「全部暂停」会取消解析请求、暂停全部活动任务、逐集持久化 paused 并停止后台下载服务；单集、整条记录、全局三档分开；「全部继续」会恢复 paused/failed/pending（与 Animeko 口径不同）；重启后把 active/pending 一律转 paused 等待用户显式继续；未证实订阅自动刷新与全局暂停联动。
- **Aniyomi**（`aniyomiorg/aniyomi`，`97414446`，[AnimeDownloadQueueScreenModel.kt](https://github.com/aniyomiorg/aniyomi/blob/97414446b8a95994c72dd33c41c971a89d4d25b8/app/src/main/java/eu/kanade/tachiyomi/ui/download/anime/AnimeDownloadQueueScreenModel.kt#L136-L160)）：队列模型已有无参数的 `startDownloads()`、`pauseDownloads()`、`clearQueue()` 全局命令；当前 UI 的按钮文案/禁用条件及与自动更新的联动未补齐核实，不据此推断界面行为。
- **Transmission 4.1.5**（[action-manager.js](https://github.com/transmission/transmission/blob/4.1.5/web/src/action-manager.js#L183-L185)、[rpcimpl.cc](https://github.com/transmission/transmission/blob/4.1.5/libtransmission/rpcimpl.cc#L346-L363)、[resume.cc](https://github.com/transmission/transmission/blob/4.1.5/libtransmission/resume.cc#L837-L841)）：Pause all / Start all 是按当前任务状态启用的批量动作，不是独立全局模式；Start all 重新枚举当前全部任务，会连先前单独暂停的也启动；watch dir 自动加入任务不受 Pause all 门控；暂停状态写入 resume 数据并跨重启保留。
- **aria2 1.37.0**（[manual](https://github.com/aria2/aria2/blob/release-1.37.0/doc/manual-src/en/aria2c.rst#L2582-L2608)、[RpcMethodImpl.cc](https://github.com/aria2/aria2/blob/release-1.37.0/src/RpcMethodImpl.cc#L480-L531)）：RPC 有 `pauseAll`/`forcePauseAll`/`unpauseAll`，无独立全局标志；`unpauseAll` 会恢复所有 paused（含之前单独暂停的）；核心没有内建 RSS/定时同步调度；重启是否原样保留 paused 未实测。
- **Jellyfin Server/Web v12.4**（[ScheduledTasksController.cs](https://github.com/jellyfin/jellyfin/blob/v12.4/Jellyfin.Api/Controllers/ScheduledTasksController.cs#L122-L134)、[task.tsx](https://github.com/jellyfin/jellyfin-web/blob/v12.4/src/apps/dashboard/routes/tasks/task.tsx#L39-L95)、[RefreshMediaLibraryTask.cs](https://github.com/jellyfin/jellyfin/blob/v12.4/Emby.Server.Implementations/ScheduledTasks/Tasks/RefreshMediaLibraryTask.cs#L49-L64)）：Server/Web 没有离线下载队列，因此没有下载暂停；计划任务/媒体库扫描只有「运行/停止当前运行」（取消令牌、不保存断点、无继续），停止当前不关闭自动触发器（默认每 12h 的 Refresh Library 触发器仍保留）；手动运行与自动触发器独立。移动端下载器本轮未查。
- **Kodi 22.0rc2**（[VideoLibraryQueue.cpp](https://github.com/xbmc/xbmc/blob/22.0rc2-Piers/xbmc/video/VideoLibraryQueue.cpp#L231-L282)、[settings.xml](https://github.com/xbmc/xbmc/blob/22.0rc2-Piers/system/settings/settings.xml#L1039-L1048)）：没有视频下载队列/下载暂停；媒体库扫描队列只有取消（CancelJob/CancelAllJobs），不是暂停；启动更新、后台更新各有独立设置开关，未发现「暂停全部扫描」。
- **Parabolic 2026.5.0**（[DownloadRow.cs](https://github.com/NickvisionApps/Parabolic/blob/2026.5.0/Nickvision.Parabolic.GNOME/Controls/DownloadRow.cs#L152-L160)、[MainWindow.cs](https://github.com/NickvisionApps/Parabolic/blob/2026.5.0/Nickvision.Parabolic.GNOME/Views/MainWindow.cs#L161-L170)）：逐任务有 Pause/Resume（状态、图标与 tooltip 切换）；全局动作只有 Stop All Remaining 与 Retry All Failed，没有 Pause All；未核实自动下载调度与重启保留。

参考结论：采用 **SABnzbd 式「全局暂停同时停下载与 RSS/同步」+ qBittorrent 式会话级暂停 + ani-rss 式自动开关与手动操作分离**；不采用 Sonarr/Radarr 式的分散控制。上述仅作行为依据，未复制第三方代码或素材；后续若复用代码/素材须按 REQ-001 另行核对许可。

补充结论（第二轮）：动画/影视类项目普遍只做**下载域**的全局暂停（Kazumi 有全局按钮并会停止后台下载服务；Animeko 是分组与多选批量；Transmission/aria2 是批量动作且会一并恢复单独暂停项；Jellyfin/Kodi 的自动任务与手动执行分开，停止当前运行不关闭触发器；Parabolic 只有单任务暂停）。没有任何动画客户端把订阅自动同步纳入同一个全局暂停，因此米库「全部暂停同时停自动同步、恢复后按开关补查」是结合 SABnzbd Pause All 的定制规则，不宣称有完整先例；「继续全部」作为暂停态唯一恢复入口、不依赖恢复集合数量，也是针对米库已复现死路的保守设计，比 Animeko（无已暂停项即禁用）/Kazumi（≤1 条未完成即隐藏）更强调可发现性。同理「立即同步在暂停中不执行」「自动同步开关保留值并在暂停中锁定」为米库自定规则，写入第 3、4 条与验收逐项验证。

需求：把「全部暂停」定义成唯一、可见、可恢复的全局状态，三个控件各司其职。

1. **全部暂停（顶部主控件）**
   - 文案改为「全部暂停」/「继续全部」（或等价明确表述，不再只写「暂停下载」）。「全部暂停」在存在可暂停对象时可用：活动/排队/待续传的内置任务、运行中的下载计划，或已开启自动同步且已绑定追番（含直连订阅）。空闲且自动同步关闭时置灰，但按钮/无障碍说明或相邻提示必须写明原因（例如「没有正在进行的下载或自动同步」），不再无解释灰掉（Animeko 在无可操作项时禁用、Kazumi 仅在未完成 >1 时显示全局按钮；米库不隐藏主控件，以置灰 + 原因说明代替，且暂停态的「继续全部」不受数量条件影响）。严格的网络暂停另按第 6 条处理。
   - 同步或检索进行中也可点「全部暂停」：立即进入全局暂停、停止后续派单与新检索，不等整轮检索结束；正在写入的原子步骤允许收尾，不能丢任务或状态。
   - 点击后：暂停米库管理的内置传输与所有活跃下载计划；阻止新的自动/手动派单；停止自动同步定时器（个人 RSS 与直连追番）及后续自动换源、自动升级等后台自动下载流程；保留任务、进度、种子、订阅、待处理意图与已完成文件。不控制外部下载器（沿用现有边界），说明中注明外部任务需在对应客户端暂停。
   - 暂停时页面有持续可见状态（不只一闪而过的状态栏）：如顶部持久标签「已全部暂停 · 下载已停 · 自动同步已停」（自动同步开关为关时写「自动同步已关闭」），按钮无障碍说明与实际范围一致；刷新、切页、重启后仍能看见。
2. **继续全部（恢复入口）**
   - 暂停状态下「继续全部」始终可用（仅严格暂停要求先到设置核实、或正在执行全局切换的极短瞬间除外），不得再依赖 `prefs.Resume`、活跃任务或 `HasDownloadWork()`；即使任务全部完成、被逐个暂停或恢复集合为空，也必须能点并清除全局暂停。
   - 恢复只还原此前逻辑上仍处于运行/排队的内置任务；全局暂停前已单独暂停的任务保持暂停，不因恢复而启动（见第 5 条的 qB 会话暂停说明）。失败/错误状态的任务不因「继续全部」自动重试（Transmission Start all / aria2 unpauseAll 会恢复全部 stopped/paused，含单独暂停；Animeko 只恢复 PAUSED，Kazumi 连 failed/pending 一起恢复；米库取 Animeko/qB 口径：只恢复暂停前运行/排队且未出错的任务，不重试失败、不恢复单独暂停）。恢复后清除全局暂停状态；若自动同步开关为开，则恢复定时同步并尽快补一次检查（沿用去重/不补旧集规则），无需再点；若开关为关，只恢复下载，不自动开启定时同步。
   - 保留既有「开机自启并继续下载」：开启时登录可恢复全局暂停前运行的任务；手动启动保持暂停并显示「继续全部」；重启保留暂停状态。
3. **立即同步（手动）**
   - 未全局暂停时随时可点（自动同步开/关均可），只执行一次同步；不改变自动同步开关，也不改变下载暂停状态。
   - 全局暂停中置灰禁用，并在按钮提示/无障碍说明及 F5 反馈中写明「已全部暂停，请先点『继续全部』」；不执行同步、不得暗自解除暂停。唯一恢复入口是「继续全部」。移除 `RefreshAll` 中借手动同步恢复全局暂停的副作用。
4. **自动同步（侧栏开关）**
   - 仍是持久偏好，只控制后台定时检查（个人 RSS + 直连追番）；关闭不会暂停当前下载，手动「立即同步」在未全局暂停时仍可用。
   - 全局暂停中开关保留保存值并显示「已随全部暂停暂停」，不可切换（禁用并有原因说明）；「继续全部」后恢复原值；若原为开则安排补查，若原为关则保持关闭。开关切换不得改动全局暂停状态或任务恢复集合。
5. **会话级暂停、逐任务操作与旧状态兼容**
   - 内置 qB 5.3.1 已提供 WebAPI 2.16.2 的 `transfer/pauseSession` / `transfer/resumeSession` 与 `server_state.session_state`；优先用它们实现全局暂停，并以 `sync/maindata` 的 `server_state.session_state` 读回确认。会话暂停保留每个任务自己的 started/stopped 状态，不再用逐任务 `torrents/stop` 模拟全局暂停，也不再用 `prefs.Resume` 决定按钮是否出现；qB 重启/崩溃后若米库仍处于全局暂停，应在引擎就绪后重新 `pauseSession` 并核对。失败或无法确认时显示「暂停未确认」并保留重试，不把界面伪装成已暂停。暂停/继续/批量操作串行执行并在执行时按实时状态核对；命令在途时对应按钮显示忙碌并防重复提交，关闭或切换页面不取消已接受命令（参考 Animeko）；失败或未确认不乐观翻转界面。
   - 兼容降级：若引擎版本不提供该接口或调用返回不支持，则回退到现有逐任务暂停并记录原活动任务集合；无论哪种路径，「继续全部」入口都不得依赖该集合。旧版本留下的 `DownloadsPaused=true` + `prefs.Resume` 现场在升级后仍可恢复（用旧集合恢复任务并清除暂停），不丢任务；Kazumi 重启后把 active/pending 一律转 paused 是针对内存队列丢失的保守策略，米库沿用 qB 与 state 持久化：未全局暂停时重启按现有规则继续，已全局暂停时在引擎就绪后重新 `pauseSession`，不照搬全部转暂停；`state.DownloadsPaused`、`prefs.Resume`、`prefs.AutoSync` 等持久化字段保持向后兼容，不迁移/清空用户数据。
   - 全局暂停中，下载列表/托盘/快捷键的「开始」「暂停所选」及全局暂停前已存在任务的逐任务恢复不得解除全局暂停，也不得改写全局暂停依据；统一禁用并提示「已全部暂停，请先点『继续全部』」（或在保持暂停的前提下给出明确说明）。手动添加磁链/合集/选集下载、追番并下载、启动下载计划等会派单的操作同样不执行、不解除暂停并提示先「继续全部」；只查看/编辑计划、取消追番、打开目录、播放已下载文件等不派单操作不受影响。自动同步在暂停期间不新增任务；恢复后的补查按既有去重规则，不重复下载。
6. **严格暂停（网络与代理）**
   - 与「全部暂停」保持两个不同概念：严格暂停继续走设置/网络核实，阻止联网与下载；界面明确显示「严格暂停 · 见设置」并解释为何暂不能继续；解除严格暂停不自动恢复下载，之后通过「继续全部」恢复。不得把严格暂停混称为「暂停下载」。

验收：隔离桌面测试覆盖：

- 全局暂停时 `AutoSyncDue`/`DirectSyncDue` 不触发，同步检索、自动新增、计划推进均不发生；恢复后按开关恢复并补查；自动同步关时手动同步仍可用且不改变下载暂停状态。
- 「全部暂停」在活动任务、运行中计划、自动同步开启已绑定、正常/同步检索进行中均可触发；空闲且自动同步关时禁用并给出可读原因；暂停后「继续全部」始终可用（含任务全部完成、恢复集合为空、逐任务暂停/开始、托盘/空格、qB 重启等场景）。
- 全局暂停下「立即同步」/F5 不执行、不解除暂停并说明先「继续全部」；自动同步开关在暂停中不可切换但保留原值，恢复后按原值生效。
- 使用 `pauseSession`/`resumeSession` 与 `session_state` 读回；单任务先暂停 → 全部暂停 → 继续全部后仍暂停；失败/错误任务不因「继续全部」自动重试；暂停/继续命令在途时防重复提交、接口失败显示未确认且可重试；不支持的引擎走兼容回退，旧 `DownloadsPaused + Resume` 现场升级可恢复。
- 暂停期间手动添加/选集/追番并下载/启动计划被阻止且不解除暂停；播放、打开目录、查看计划等只读操作可用。
- 重启保留暂停；手动启动保持暂停；开启「开机自启并继续下载」时保持既有登录恢复行为；严格暂停与全部暂停组合互不混淆。
- 现有 `PauseConsistencyTests`/`SyncSwitchTests`/`CalendarDownloadTests` 中固化旧行为（暂停时禁用、立即同步恢复暂停、逐任务暂停清恢复集合）的断言按新语义更新；`使用说明`、REQ-022 口径同步更新。
- 175% DPI 明暗、最小支持窗宽下检查按钮文案/状态/提示不截断、不重叠；按钮无障碍名称/说明与新作用域一致；不访问真实网络/真实用户数据/安装版。
- UI 改动按 REQ-001/REQ-040 实际调用 MiniMax M4 官方 API 审查（默认 high，记录模型/effort/截图/tokens/发现采纳与日志）与 DSH 独立只读复核；本需求只整理需求，未实现产品代码、未部署。

## REQ-051 内置 qBittorrent 更新弹窗与引擎更新边界

2026-12-30 用户报告，P2 已通过隔离验收（可点「否」绕过，但启动/运行中反复出现且默认按钮会打开外链下载页；关联 REQ-022、REQ-024、REQ-041，查重无同类条目）。内置 qBittorrent 频繁弹出「qBittorrent 有可用更新 / 新版本可用。您想要下载版本 5.3.2 吗？」对话框，遮住米库主界面（用户截图；本机内置 qBittorrent 为 5.3.1，独立安装版为 5.3.2）。用户询问为何不自动更新，要求处理掉这个无必要的弹窗。

事实（用户本机 + qBittorrent `release-5.3.1` 源码核对）：`isUpdateCheckEnabled()` 读取 `Preferences/Advanced/updateCheck`（默认 `true`，[preferences.cpp L1522–1535](https://github.com/qbittorrent/qBittorrent/blob/release-5.3.1/src/base/preferences.cpp#L1522-L1535)）；桌面 GUI 的 `Tools → Options → Behavior → Check for program updates` 读写该键（[optionsdialog.cpp L364–368](https://github.com/qbittorrent/qBittorrent/blob/release-5.3.1/src/gui/optionsdialog.cpp#L364-L368)、[L551–553](https://github.com/qbittorrent/qBittorrent/blob/release-5.3.1/src/gui/optionsdialog.cpp#L551-L553)）。Windows 启动且开关开启时立即检查、之后每 24 小时检查（[mainwindow.cpp L346–351](https://github.com/qbittorrent/qBittorrent/blob/release-5.3.1/src/gui/mainwindow.cpp#L346-L351)、[L1479–1495](https://github.com/qbittorrent/qBittorrent/blob/release-5.3.1/src/gui/mainwindow.cpp#L1479-L1495)），发现新版本后显示默认按钮为「是」的非模态 `QMessageBox`；「是」只调用 `QDesktopServices::openUrl` 打开 `https://www.qbittorrent.org/download` 或镜像下载页（[mainwindow.cpp L1718–1738](https://github.com/qbittorrent/qBittorrent/blob/release-5.3.1/src/gui/mainwindow.cpp#L1718-L1738)、[programupdater.cpp L134–144](https://github.com/qbittorrent/qBittorrent/blob/release-5.3.1/src/gui/programupdater.cpp#L134-L144)），不会自动下载、校验或替换内置 qB。该弹窗是 `QMessageBox`，与现有 `[GUI] Notifications\Enabled=false` 无关。本机内置 profile 的 `qBittorrent.ini` 目前没有 `Advanced\updateCheck` 项；`Host.InitializeEngine` 与 `Host.BackgroundEngine` 只配置隐藏启动和通知静音，未关闭更新检查。REQ-041 已明确内置引擎随应用发布并锚定版本/摘要，升级引擎须单独评估；qB 自身不存在可依赖的静默自动更新；WebUI 也没有更新检查开关，只能在 qB 关闭时改 portable INI。

需求：

- 在米库管理的内置 qB portable profile 中关闭 qBittorrent 自身的更新检查（以 qB 5.3.1/5.3.2 源码与实际读写为准：`[Preferences]` 下 `Advanced\updateCheck=false`；不要沿用可能过时的旧键），新装 profile 初始化与已有 profile 启动前都要写入并保留其他设置；仅在 qB 未运行时改写 INI，沿用现有原子替换与失败处理。用户独立安装的 qB 和系统配置不受影响。
- 米库内不再出现 qB 的「更新可用」弹窗；「是」误触打开外部下载页的路径随之消失。若旧 profile 缺失该键或已有 `Advanced\updateCheck=true`，内置 profile 统一规范为关闭，避免每次启动重新弹窗。
- 不引入 qB 自更新：内置引擎版本继续随米库安装包/受控更新流程（REQ-024、REQ-041）管理；不在本项实现下载器热升级、不替换二进制、不改 qB profile/任务/进度、不读取外部 qB 配置。若以后需要向用户提供引擎更新，另列需求做版本/哈希校验、优雅停止 qB、保留数据与回滚。
- 关闭的是 qB 的自动检查；若用户手动从 qB 桌面菜单执行 `Check for Updates`，仍可能出现提示，属 qB 自身行为（米库不应引导或代替用户点击外链）。以后如需展示内置 qB 版本，放在米库「关于/设置」统一版本信息中。
- 使用说明与文档同步注明「内置 qB 不自动更新，随米库版本升级」；不要把外链下载页当成更新；实机验证须确认 qB 重启后不再弹窗。

验收：隔离临时 profile 覆盖全新初始化、已有 profile 缺键/显式 true/显式 false、其他 `[GUI]`/`[Preferences]` 项保留；更新 `Host.BackgroundEngine`/`InitializeEngine` 相关测试并保留现有通知静音断言；启动内置 qB 后无更新检查/弹窗（实机观察 qB 5.3.1 或可控桩验证）。仅隔离目录与合成数据，不提交用户实际 profile、qb.key 或日志；未部署。

2026-12-30 pc-b Codex，[PR #89](https://github.com/KagaMiku39/miku-bangumi/pull/89)，基线 `84c09ab`，实现 `ff93071`，路径保护 `cabcb6b`。合并以 GitHub 为准。已对照上文 5.3.1 及 [5.3.2 的读写键](https://github.com/qbittorrent/qBittorrent/blob/release-5.3.2/src/base/preferences.cpp)。旧版隔离复现通知静音但未关闭更新检查。首次初始化、米库启动及重新拉起内置引擎前处理便携 INI。保留通知偏好、其余配置与任务，进程运行期间跳过替换，遇目录重解析点拒绝写入。使用说明与 README 已同步。未改变 UI、外部 qB 或引擎版本。

- Release 主程序及 DesktopTests 零警告零错误。隔离目录及受控启动桩覆盖新装、缺段、缺键、显式开关、跨段同名、幂等、换行、通知静音、运行中和替换前启动。桌面 1723、Feed 83、Downloader 41、Streaming 131 通过。第二轮自查隔离复现目录联接误写，修复后外部样例不变，重测桌面 1725、Feed 83 通过。未部署、未接触真实 qB 或用户配置，实机重启观察和 REQ-043 同一候选包试用条件待验。
- 规范根 `.dsh/req051/` 保存 before、link-before、main、build、desktop2、Feed、Downloader、Streaming 日志。DSH 隔离只读首轮 `dsh89-1.log` 对应 `ff93071`，134 秒，未发现问题，owner 已核对。最终提交复核以 PR 记录为准。无界面改动，未调用 M4。

## REQ-052 GitHub Release 可用 Wizard 与本地真实实机验收

**状态：2026-12-31 已收尾并移出队列（本地可执行部分完成；外部条件/可选后续见 D 与 G；验收索引保留）。**

2026-12-30 用户插入并明确指定 DSH 负责，**允许与 Codex 正在进行的 REQ-015 并行**，但限定独立分支/PR 和文件范围；不改变 REQ-015 → REQ-011 的队首顺序，也不构成其他 Agent 跳项的授权。该并行豁免仅限 DSH 的 REQ-052 与 Codex 的 REQ-015，不扩展到其他 Agent、其他需求或文件；REQ-052 只改 Installer/、README/使用说明、GitHub Release 说明与 `.team/` 台账/队列/验收证据，不改 REQ-015 的 Bilingual／自动同步／下载逻辑。路由/预检工具不自动编码该豁免，按用户明确授权与人工协调执行，仍须核对在途并保留双方条目。级别：P2（发布/验收缺口，用户明确指定优先）。关联 REQ-024、REQ-026、REQ-041、REQ-043。

**目标**

1. 在 GitHub Releases 发布一个从当前已验收 main 构建、可直接下载使用的 **Wizard 安装包**：主程序自包含、内置 qBittorrent 5.3.1、包含安装向导与可选组件；提供版本/构建提交/大小/SHA-256/包含与未包含需求/安装步骤/已知限制/回退方法，并回读 Release 资产验证。不得用旧 `v0.4.12-test.1` 或历史归档包冒充最新可用 Wizard；旧资产保持不动，除非用户明确要求替换。
2. 把本地可执行的“待实机/待验收”项推进为真实验收：本机 DeepSeek（DSH）主测 + MiniMax-M4 辅助 UI/交互审查；构造本地极端/暴力样例，并使用现实存在的公开片源与站点请求；以实际观察、日志、截图和回执为证据，不把隔离单测、台账自述或“待实机”当作实机通过。
3. 先调研 GitHub 开源项目、国外开源动画/媒体站点与真实项目站点，形成测试思路，再按矩阵实际执行；可调用本机 Agent 做独立只读测试或审查。**极端/暴力样例的类别、边界和预期必须来自 GitHub 开源项目的测试用例、Issue、安全公告/漏洞报告与真实站点结构，逐条附出处链接、项目/版本和借鉴点，不得凭主观臆造。** 调研范围包括但不限于 qBittorrent、Sonarr/Radarr/Prowlarr、AutoBangumi、ani-rss、Animeko、Kazumi、Jellyfin、yt-dlp、7-Zip，以及 Nyaa、Mikan/蜜柑、AnimeGarden、Yuc.wiki、Bangumi、AniList/MyAnimeList/AniDB 等真实站点。

**范围与约束**

- **构建与发布**：从候选提交（不含未完成的 REQ-015 改动）在隔离目录构建 Wizard；核对内嵌主程序 `ProductVersion`、qB 与组件版本/哈希；上传 Release 资产并回读大小、digest、下载链接；更新 README（及必要的使用说明）中的当前推荐版本、校验值与已知限制；不提交安装包、媒体、日志或凭据到 Git。GitHub 凭据只从本机凭据库读取，不写入仓库或日志。
- **安装实机**：验收环境必须是可回滚且不覆盖当前 `0.4.12+005c5bd` 的独立环境：首选 Windows Sandbox、独立 Windows 本地用户或虚拟机；若在当前用户下用独立目录，必须先完整备份 HKCU 卸载登记、快捷方式和现有安装文件哈希，临时隐藏登记，安装到 D 盘独立目录，测试后卸载/清理并恢复登记，核对原安装文件哈希全部一致。不得直接对现有安装运行生产 Setup 作为“独立目录验收”。验证向导交互；生产 Setup 当前不提供静默安装（无 `/S`/`--silent`），静默自动化只验证测试编译 `--sandbox` 路径与 `Uninstall.ps1 -Silent`，Release 说明须披露该限制；同时验证首次启动、升级保留数据、回滚/卸载、快捷方式/自启、内置 qB 初始化与不弹更新窗；覆盖异常：已存在目录/文件、被占用、非空目录、路径含空格/中文/长路径/重解析点、权限/磁盘不足、中断与重试、重复安装、旧版残留、卸载后数据保留。
- **功能实机**（优先选择当前仍待实机/实网的项目，至少覆盖以下类别并逐项记录通过/失败/未执行）：
  - 新番/排期真实站点：yuc.wiki 当前季度与 2027 冬季、其他分类、刷新/空结果/超时；元数据搜索与别名；依赖站点实际已发布数据，站点未提供时记录“站点暂无/未执行”，不判产品失败；
  - 同步与下载：真实公开片源/磁链的检索、添加、元数据/peer、少量分片或短时下载（控制流量，不保留完整受版权内容）、暂停/恢复、重启去重、换源/弱源/零种/假磁链回退、部分源失败与提示；
  - 极端文件名/路径/集号：E01/E12/E12.5/OVA/SP/OP/ED、S02E01、10bit/4K/1080p、点号分隔、连字符区间、中文/日文/emoji/空格/括号、超长路径、合集/多版本/特典；
  - 状态/恢复：损坏/截断/显式 null 的主备文件（隔离副本）、重启恢复、并发点击/重复添加、断网/代理/恢复；
  - 界面/交互：普通模式与批量管理、下载计划/取消追番、暂停全部/立即同步/自动同步、托盘/悬浮窗、最小窗宽/175% DPI/明暗主题截图；实际调用 MiniMax-M4 审查并记录模型/effort/图数/用量/发现/采纳/日志；
  - 字幕/播放/边下边看：真实片源可用范围内验证；真实 PotPlayer/VLC 如无法安全执行则说明条件。
- **数据与网络边界**：真实片源/站点请求只用于公开、合法可访问的内容，仅做检索、元数据、少量分片/短时下载并清理；不下载保存完整番剧，不绕过验证码、登录、付费或地域限制；记录脱敏站点/标题/时间/结果，不把真实用户 RSS、凭据或媒体入库。
- **第二设备与并行测试**：用户提到晚间另一台可运行 DSH + MiniMax 的设备，另有闲置电脑可在测试思路/测试包确定后并行加入测试，以加快进度并减少当前机器卡顿。两机需先记录设备标识、传递测试包/步骤、各自使用隔离目录与临时配置，只做隔离只读/测试且不并发写仓库；证据回收后汇总写入本机台账。具体执行取决于当晚条件，未完成前标待外部验证。

**验收**

- Release 页可稳定下载，资产大小与 SHA-256 与构建输出一致，包内 `MikuBangumi.exe` 版本/提交与说明一致；Wizard 在上述可回滚独立环境/独立安装记录中完成安装→启动→升级（保留数据）→卸载，且原安装与用户数据哈希不变；失败/回退路径有记录。
- 至少完成一组极端/暴力合成样例和一组现实公开片源/站点请求的本地实机测试，记录版本、环境、样本、步骤、观察、证据和限制；不通过的项保留失败证据并判定是否阻塞发布。
- 覆盖此前“待实机/待验收”中的高优先级代表项（REQ-010/012/013/014/023/044/045/050/051/021/042/049 等中本地可执行部分）；无法在本地安全执行的项逐项列明原因，不冒充通过。
- 交付物：Release 资产与链接、校验值、实机测试矩阵与结果（含表、测试图/截图）、MiniMax-M4 与 DSH 审查回执、更新后的 README/台账/队列状态。

**2026-12-30 DSH 实机执行记录（已归档；2026-12-31 收尾）**

- **构建/发布**：[v0.4.12-test.2](https://github.com/KagaMiku39/miku-bangumi/releases/tag/v0.4.12-test.2) 已发布（release id 503886235，prerelease，published 2026-12-30T12:24:42Z）；资产 `MikuBangumi-Setup-0.4.12-test.2.exe`，451,275,264 B，SHA-256 `7393819A06CACF2393BB32589D1DC3EB8A4421DAD70CA7C54A6BBE2566D91245`，构建提交 `500195a8b756568c5d779afe77ccb80dbdd7cf5a`，内嵌主程序 ProductVersion `0.4.12+500195a8…`，`Setup --verify` exit 0；回读资产大小/digest 一致，下载 URL 最终 HTTP 200 / Content-Length 451275264；旧 `test.1` 与归档资产未改。
- **本机安装实机**（按本轮修订：D 盘独立目录 `D:\MikuTest052`；先备份 HKCU 登记、快捷方式和原安装 594 文件哈希，临时隐藏登记，测试后卸载清理并恢复；恢复后 594 文件哈希全部一致、登记与启动项恢复）：向导三页全新安装成功；桌面快捷方式与登记指向 `D:\MikuTest052\App`；首次启动确认后主界面正常；新番表 2026 秋 76 部、2027 冬 78 部、「其他」3 部；保留数据更新成功（state.json、library.path、qBittorrent.ini 哈希保持，视频保留）；向导卸载成功（视频保留、桌面链接与登记清理、未拥有的 `float-diagnostic.log` 保留提示）；内置 qB 5.3.1 启动，配置含 `Advanced\updateCheck=false`、`Notifications\Enabled=false`，测试期间未出现 qB 更新弹窗。
- **真实片源实机**：Nyaa 搜索“野生的大魔王”返回 2 个 LoliHouse 合集（13–24 62 种、01–12 25 种），13–24 预览列出 12 个视频；真实单集磁链 `8b74e46ca5f93b2bcacbe11b14f3575337ccb0ae` 解析为 1 视频并开始下载，qB 连上 peer、短时下载到 15.4%（最低约 146–774 KiB/s）；全部暂停后进度不增、状态“已全部暂停”，继续全部后恢复，`DownloadsPaused` 跨应用重启保持。仅短时部分下载并清理，未保留完整剧集。首次冷搜索出现一次“读取失败”，重试成功；记录为站点冷请求/超时观察，不据此判定程序缺陷。
- **证据**：`.dsh/release-052/evidence/` 保存向导各页、主界面、搜索/预览、真实下载、暂停/恢复、更新完成/卸载完成截图；`.dsh/release-052/release-final.json` 保存发布回执；全部在本机忽略目录，不入 Git。
- **MiniMax-M4 high 正式视觉/交互审查（2026-12-30 晚，test.2）**：对 25 张已保存实机截图（175% DPI、脱敏完整窗口；23 张浅色 + 2 张暗色主题）分 13 轮调用 `.team/relay/minimax-review.ps1`（官方 API `https://api.minimax.cn/anthropic/v1/messages`，`MiniMax-M4`，`-Effort high`，thinking=adaptive），每轮 1–2 图，全部 `stop=end_turn`。用量（输入/输出 tokens，耗时）：01 主界面+空态 4521/6702、97s；02 2027 冬季+其他 4684/15076、168s；03 搜索+合集 3225/15090、262s；04 合集预览+磁链解析 3553/14585、157s；05 磁链解析+下载列表 4117/22695、236s；06 暂停+恢复 4324/17096、269s；07 再次暂停+向导路径 3914/15014、254s；08 向导组件+确认 3502/15188、243s；09 安装完成+更新模式 3832/13259、154s；10 更新组件+更新确认 3820/19013、213s；11 更新完成+卸载页 3815/19246、217s；12 卸载完成 2094/9691、107s；13 暗色主界面+暗色添加磁链 4068/3865、41s；合计输入 49,469 / 输出 186,520 tokens。日志与全文在 `.dsh/release-052/review-logs/m4-*.log`（含 `m4-13-dark-main-add-24k.log`；本机忽略目录，不入 Git）。说明：4 图 16000（`r1-main-calendar.log`）及 01 的 2 图 8000/16000/24000、02 的 8000/16000、03 的 8000 曾因 `stop=max_tokens` 无正文；最终按脚本提示提高预算（24k；第 1 轮缩短提示词、第 3 轮 16k）后均返回正文，失败尝试日志保留（`r1-main-calendar.log`、`m4-01-main-empty*.log`、`m4-02-*`、`m4-03-search-list.log`）。
- **确认缺陷与 M4 发现（采纳/对齐）**：由 owner 实机/源码确认三项待修复项：①手动单集/合集磁链固定 `Episode=1`，下载列表“集数”显示 01（实际为第 24 集）、“番剧”列混入发布组（M4 第 5 轮亦独立指出）；②T01/T02 中第二季绝对集号 13–24 被标为“第1季”，可能让已追 S2 的用户被判断缺集（来自 owner 实机/源码；M4 第 4 轮未将其列为问题，反而把 `[第1季 · 13]`…`[第1季 · 24]` 的格式统一列为优点）；③T12 四位集号单集 `S01E1225` 等被 `IsBatch` 误列为“合集”（来自 owner 实机/源码；M4 第 3 轮明确说截图没有单集，不能评价单集/合集区分）。其余 M4 发现列为后续 UI 复验清单（本轮不改产品代码）：空态“点击下方按钮”与实际按钮位置不符及“计划下载/下载计划”命名不统一；暂停态行内“全部暂停”与侧栏/速度/底部语义冲突；搜索“读取失败”位于结果区外且提示过于通用；合集预览 12 行底部截断、长行横向滚动、行级状态标记缺失及“全选”位置/说明不一致；向导“选择组件”在组件已安装时无选择控件且标题不匹配、确认页组件/空间/警告摘要不足；更新/卸载页“安装/更新/卸载”术语混用、保留范围与不可逆边界不清晰、卸载完成页残留待执行文案、危险按钮层级不足；暗色主题下“查看选集/全部暂停”等灰字灰图标与深色底过近（第 13 轮），添加磁链空态内容区大面积空白、输入框边框与占位提示偏弱、暗色选中态混用青实底/描边/底纹与橙色描边（第 13 轮；该轮未附浅色对照是截图范围限制，浅色已在 01–12 轮审查）。**与 M4 一致，不新增未确认入口**：M4 自己也建议不新增“覆盖”入口、磁盘容量面板、新的浏览/确认入口或改组件选择语义（`m4-07`/`m4-08`/`m4-09`/`m4-10` 日志）；这些如确需调整须产品确认后另立需求。M4 对交互热区、二次确认及精确对比度的不确定判断均标“需 owner 复验”，不当作已证实缺陷。
- **极端/真实片源实机补充（2026-12-30 晚）**：在 `D:\MikuTest052\App`（test.2 独立副本，exe SHA-256 `5E72E8B872CE863750215E637F4145666125325186596428D57203A63906781A`，ProductVersion `0.4.12+500195a…`，内置 qB 5.3.1，175% DPI 浅色/暗色；仅 `library.json` 关闭悬浮窗/自动同步；未改注册表或原安装）完成：Nyaa“野生的大魔王”返回 2 个 LoliHouse 合集（晚间复测约 20:58 为 13–24 64 种、01–12 24 种，种子数动态变化）；27 文件合成矩阵 `只选缺集` 精确勾选 10 个缺集，12.5/OVA/NCOP/多版/中文“第X话”/四位集号不自动勾选；格式错误、39 位 hex、全 0 磁链与 0 字节/截断/随机/Windows 保留名/路径穿越/17 GiB 超限种子均被拒绝且无幽灵任务；真实单集磁链 `8b74e46c…` 复现“集数 01”（`state.json` 为 `Episode=1`、`Origin=ManualMagnet`）；Nyaa“Detective Conan”返回 7 项“合集”，其中 5 项为 S01E1225 等单集误列，23.7/295.4 GiB 合集未列出；真实 R6（12.5）预览 1 视频/可选缺集 0/标签“手选”/不自动勾选；真实 R8（NCOP+NCED，1 种）与 R7（0 种）均 50s 后提示读取磁链超时、无预览无任务（归因外部 peer/元数据，不判程序缺陷）；暗色主题切换正常并完成第 13 轮审查（`t15-dark-main.webp`、`t15-dark-download-empty.webp`、`t15-dark-add-dialog.png`）。证据与详细步骤在 `.dsh/release-052/evidence/t01-t03-t12-findings.md`、`t04-t13-t15-findings.md`、`t13-real-r6-12-5-preview.png`、`t13-real-magnet-notes.txt`、`t02-synthetic-matrix-preview.png`、`t03-t12-invalid-rejected.png`、`t01-manual-magnet-episode-01.png`、`t01-manual-magnet-state.txt`、`t02-synthetic-matrix-labels.txt`（本机忽略目录，不入 Git）。测试后已停止进程并删除 `D:\MikuTest052`；原安装 594/594 哈希、登记与启动项已复核。
- **T07 暂停/重启补充（2026-12-30 晚）**：test.2 独立副本中真实 R2 单集下载 → 全部暂停（`DownloadsPaused=true`、列表 `全部暂停 · 1.8%`、进度不增）→ 强制结束 MikuBangumi+qB → 重启：仍“已全部暂停”/0 KiB/s/“继续全部”，`DownloadsPaused` 保持；点击继续全部后 qB 启动并可下载。**发现/待确认风险**：强杀重启后进度从 1.8% 回退到 0.1% 并重新下载（再测到 11.2% 即暂停清理），未满足 T07“续传字节不归零”；需用正常退出/托盘退出对照确认是 qB 强杀未落盘还是应用暂停/退出流程问题，暂记部分通过+待确认，不直接定性。另实机复现暂停后侧栏速度残留非零（约 3s 633.9、8s 99.6、14s 5.5 KiB/s，进度不变），与 M4 第 6 轮发现一致。证据 `.dsh/release-052/evidence/t07-pause-restart-findings.md`、`t07-paused.webp`、`t07-restart-paused.webp`、`t07-resumed.webp`；测试后清理，原安装 594/594。（上述待确认风险已由下条正常关停/强杀对照归因关闭）
- **T07 正常关停/强杀对照与单项暂停（2026-12-30 晚，续）**：test.2 独立副本（`D:\MikuTest052\App`）真实 R2 `8b74e46c…` 与 R3 `f96cdd54…`，限速 1024 KiB/s。① 关闭窗口只缩到托盘：同进程、qB 存活，12.634% 不变，再次启动召回同一进程；“托盘退出”菜单未能由 CUA 触达（通知区不在 CUA 窗口列表；Win+B 系统输入审批超时、未发送不重试），改以只结束 Miku 进程保留 qB 作应用退出对照：重启后仍 12.634%/已全部暂停/继续全部，qB 未重启；源码 `Program.cs`/`TrayMenu.cs` 确认退出只关主窗、不停止内置 qB（`使用说明` 亦说明内置 qB 在后台运行）。② 经本地 WebAPI `app/shutdown` 正常关停 qB（fastresume 1695→2847 B，mtime 21:31:12.808）后重启 Miku 并「继续全部」：进度 12.641%，未回退/未归零。③ 继续限速到 13.963% 后全部暂停（fastresume 仍 2847 B/21:31:12.808）并强杀 Miku+qB；重启后「继续全部」回退到约 12.641%（较暂停点少 1.322 个百分点、`completed` 少 5,799,936 B），回到最近一次 qB 正常关停落盘后的状态；与此前 1.8%→0.1% 同属 qB 强杀回退到最近落盘/存档状态的机制（上次暂停约 14s 即强杀、无本次正常关停存档）。**原待确认风险归因为 qB 强杀未落盘，非应用暂停/退出流程问题**。④ 单项暂停：R2 先单独暂停（20.068%，`stoppedDL`、`DownloadsPaused=false`），R3 活动；再「全部暂停→继续全部」后 R2 仍 `stoppedDL`/20.068% 不变、R3 恢复活动，`session_state=false`/`DownloadsPaused=false`，单独暂停不被「继续全部」误恢复。证据 `.dsh/release-052/evidence/t07-normal-exit-findings.md`、`t07-normal-paused.webp`、`t07-all-paused-two-tasks.webp`、`t07-after-continue-all-one-paused.webp`、`t07-after-miku-restart-qb-alive.webp`；测试后已暂停、停止进程并删除 `D:\MikuTest052`，原安装 594/594 哈希、HKCU 6 值、启动项一致。
- **T04 受控零种/99% 停滞与 T14 完成落盘、库扫描、播放器启动、外部移动（2026-12-30 晚，续）**：test.2 独立副本与第二个隔离 qB 5.3.1 做种（仅本机 127.0.0.1）。T04：自建 1 MiB 种子（`fcb0779c…`）有元数据、0 peer → qB `stalledDL`/0%/dlspeed 0，UI `↕ 1 · 等待节点`、0 KiB/s（仅此任务时侧栏“空闲”，多任务时分类显示“下载中”），未误报下载中或已完成，保留至清理（约 10 分钟）未自动删除；自建 32 MiB 种子（`d8688124…`）本地做种限速 512 KiB/s，98.926% 停种后 qB 短暂残留 downloading/约 1.5–4.5 KiB/s（截图采样 1.5 KiB/s），约 40s 稳定 `stalledDL`/98.975%（`amount_left=344064`，21 个分片未到），UI `↕ 2 · 等待节点`、文件仍 `.mkv.!qB`，未标“已完成”、未自动删除。另 8 MiB 对照停种于 99.805% 时末片已在途最终到 100%，不作 99% 停滞依据；未做 99% 边下边看（合成数据不可播）、重复添加、暂停/取消点击、真实 0 种元数据与自动换源（手动/本地种子按产品边界不参与）。T14：使用 CC BY 3.0 的 Big Buck Bunny 10s 360p 1MB 短片（991,017 B，SHA-256 `77145C94…`，来源 test-videos.co.uk / [Peach 开放电影](https://peach.blender.org/about/)，Blender Foundation）自建 `b76e6d2f…` 双文件种子（mp4 + 同名 .ass）本地做种。app「打开种子」后完成：视频落盘哈希与源一致，qB `stoppedUP` 100%；**种子内 `.ass` 为 priority=0（应用只选视频），未随任务落盘**，列表提示“字幕待核对”；为验证字幕侧车，手动复制同目录 `.ass`（608 B）。选中完成行按 Enter 启动真实 `PotPlayerMini64.exe`（PID 39584，绝对路径指向视频；CUA 访问 PotPlayer 审批超时，未取得画面/字幕截图，不声称解码或字幕显示已验证）；停止后复制到 `Anime\OpenTest Library\` 并用「打开目录→扫描已有番剧」导入 1 集（`state.json` 新增 Local 任务 `100000000001-1`；原任务文件与未完成 `.!qB` 均跳过，无重复）；「我的番剧」全部季度/全部星期显示 `OpenTest Library` 卡片（本地文件夹·1 视频），选中后 `本地视频` 列表按 Enter 再启动 PotPlayer（PID 45532，绝对路径指向库内副本）。外部移动原视频到 `moved\` 后 qB `torrents/recheck`：`stoppedDL`/progress 0%/completed 0，应用行由“已完成”变“已暂停”，不再称完成/可播放，未自动重下或删记录；**qB 未报 `missingFiles`**（该已完成且停止做种状态），如需明确“缺失”提示另议，不据此定 P0/P1。未覆盖：同集多版本、做种/播放中移动、库记录文件缺失提示、真实画面/字幕实播。证据 `.dsh/release-052/evidence/t04-t14-findings.md`、`t04-stalled-99.webp`、`t04-stalled-99-waiting.webp`、`t14-local-library-scan-final.webp`；测试后停止 Miku、两个 qB 与测试 PotPlayer 并删除 `D:\MikuTest052`；原安装 594/594、HKCU 6 值、启动项一致。
- **T07 长等待后强杀、开放许可整文件续传完成与重复添加（2026-12-30 晚，续）**：test.2 独立副本 + 第二个隔离 qB 做种，使用 CC BY 3.0 的 Big Buck Bunny 1080p 10s 10MB 短片（10,484,984 B，SHA-256 `1BB2A62A…`，test-videos.co.uk / [Peach 开放电影](https://peach.blender.org/about/)）自建单文件种子 `7cf96ca5…`，app qB 限速 256 KiB/s。下载到 19.689% 后「全部暂停」落点 25.471%（downloaded=2,653,818、completed=2,670,592、amount_left=7,814,392；`DownloadsPaused=true`/`session_state=true`）；暂停后 5s/80s 进度不增，5s 时状态字段仍 downloading、残速 14,947 B/s，80s 时 `stalledDL`/0；fastresume 始终 2227 B / 22:02:21.868（添加后、开始下载前的初始存档），80s 内未自动刷新。80s 后强杀 Miku+qB、重启 Miku 并「继续全部」：progress=**0%**、downloaded=0、amount_left=10,484,984，25.471% 全部回退——**长等待暂停期间 qB 不会为已下载数据自动落盘，强杀仍丢进度**，与上轮“qB 强杀未落盘”归因一致。重启测试做种者并重新加 peer 后续传到 100%（约 17s），落盘 `Anime\Big Buck Bunny S01E02 [1080p]\Big Buck Bunny S01E02 [1080p].mp4` 10,484,984 B，SHA-256 `1BB2A62ABFCB5C4BF2E9216B63BA715B358F22C9FA8E68CA7149C4788B906826` 与源一致；UI「已完成」、侧栏「空闲/0 KiB/s」。**重复添加同一已完成种子**：预览未提示已存在并自动把保存文件夹改为 `Big Buck Bunny S01E02 [1080p]_7cf96ca5`；点「开始下载」后对话框关闭、状态显示「该合集已添加。」（单文件也用“合集”措辞）；state.json 匹配任务仍 1 个、qB 仍 1 个任务、Anime 仅 1 个文件，无重复行/重复下载——提交时去重有效，预览未提前提示与“合集”措辞列为 UI/文案观察。证据 `.dsh/release-052/evidence/t07-longwait-resume-duplicate-findings.md`、`t07-resume-complete-list.webp`；测试后停止 Miku、app qB、seed qB 并删除 `D:\MikuTest052`，原安装 594/594、HKCU 6 值、启动项一致。
- **T08 断网/代理、BT 分流与严格暂停（2026-12-30 晚，续）**：test.2 独立副本 + 临时本机可控 HTTP/CONNECT 代理（127.0.0.1:18888，仅记录 method/host/action（普通 HTTP 另记 path），不含查询串/正文/凭据；系统代理为全局生效，日志含本机其他程序的主机名，仅本机保留、不对外分享；系统代理 `ProxyEnable=1` 临时指向它，原值 `ProxyEnable=0`/`127.0.0.1:7890` 已备份并逐项恢复一致）+ 第二个隔离 qB 做种。① 检索：允许时「添加磁链」搜“野生的大魔王”/“Yasei no Last Boss”/“Frieren”均经 `CONNECT nyaa.si tunnel` 返回 2/3/多个合集；阻断 nyaa.si 后新查询“Frieren”仅出现 `CONNECT blocked`，界面“读取失败，请检查网络、种子格式和大小限制。”、无结果、无静默直连；恢复后重试返回多个合集（首项 215 种 · 13.0 GiB）。（同查询 60s 内命中 `PublicRssCache` 内存缓存，不触发网络，故故障注入需换新查询或等 TTL。）② BT 分流：系统代理启用且 nyaa.si 阻断时，CC BY 3.0 Big Buck Bunny 1MB 本地种子仍经 qB 完成（991,017 B，SHA-256 `77145C94…` 与源一致；UI 已完成/空闲 0 KiB/s；qB `proxy_type=None`）；本机 peer 回环，不代表外部出口。③ 无效 BT 代理守卫：经 qB API 写入 `proxy_type=HTTP, proxy_bittorrent=true, proxy_ip=\"\", proxy_port=0` 后点“限速”，应用进入“严格暂停 · 见设置”、`立即同步`/`继续全部` 禁用（按钮 helpText/无障碍说明为“严格暂停中，请先在设置中核实网络与代理。”）、qB 会话暂停；首次（无效代理守卫触发、qB 运行中、列表 2 项）经设置“网络 · 严格暂停”的确认对话框（“解除严格暂停？已暂停任务仍需手动继续。（保存后生效）”）解除后，主界面仍“已全部暂停”、`继续全部` 可用但需手动触发（`t08-network-policy-dialog.png`、`t08-after-release-still-paused.webp`，均为该次；`t08-strict-pause-released-before-resume.webp` 为重启后第二次解除）。④ 严格暂停：150MB 合成任务进行中（qB 17.668%）进入严格暂停后 8s/11s 进度不变、`session_state=true`；代理由 block 切回 allow 11s 仍不起传；强杀 Miku+app qB 重启仍“严格暂停 · 见设置”，qB 引擎不启动；重启后第二次解除时对话框显示“内置下载器未运行，配置未知”（依据 CUA 无障碍树与 `NetworkRecovery.cs:45`，未单独截图），保存后主界面“已全部暂停”（`t08-strict-pause-released-before-resume.webp`）且 qB 不自动恢复，手动“继续全部”后 `session_state=false`，重新加 peer 约 10s 从 0%→6.386%（强杀回退 0% 与 T07 归因一致）；再“全部暂停”后 15.532% 冻结。观察：严格暂停期间列表进度停在进入前采样（显示 10.4% vs qB 17.668%），侧栏暂停态速度残留（834.9 KiB/s；全局暂停 770.5 KiB/s）与 T07/M4 同类；检索失败提示为通用文案、不区分代理。未覆盖：真实物理网卡断连/重连、真实 TUN/VPN/外部 peer 出口、`.torrent` 下载阶段单独阻断、设置对话框内“BT 代理无效”原文；T09 单源/全失败/恢复在 T08 当轮未执行（后续阶段①见本条 23:45 记录；阶段②③已于 00:06–00:08 补做，见矩阵 T09）。证据 `.dsh/release-052/evidence/t08-proxy-strict-pause-findings.md`、`t08-proxy-allow-search.png`、`t08-proxy-blocked-frieren.png`、`t08-proxy-restored-search.png`、`t08-split-preview.png`、`t08-bt-download-complete.webp`、`t08-invalid-proxy-strict-pause.webp`、`t08-strict-pause-active.webp`、`t08-strict-pause-restart.webp`、`t08-network-policy-dialog.png`、`t08-after-release-still-paused.webp`、`t08-strict-pause-released-before-resume.webp`、`t08-strict-pause-resumed-list.webp`、`t08-paused-after-test.webp`；测试后停止测试进程并删除 `D:\MikuTest052`，系统代理恢复逐项一致，原安装 594/594、HKCU 6 值、Startup 一致。
- **第二设备复核（pc-a，2026-12-30；Issue #106 报告、Issue #114 交接单）**：pc-a（machineId=pc-a，独立 Windows 11 家庭版 10.0.26300，无原安装/用户数据；证据在 pc-a `D:\MikuAcceptance\REQ-052\`，35 图+日志，pc-a 本机、不入 Git）执行第二设备独立复核（结果见 Issue #106/#114；测试包 `second-device-kit.md` 中 W1/T01/T03/M1/W2 等项被覆盖，pc-a 报告为 A–F 自主矩阵，未单列测试包全部项）。**结果**：A 下载/校验通过（451,275,264 B、SHA-256 `7393819A…`、`--verify` 0）；B 真实向导全新安装/首次启动通过（2026 秋 76、2027 冬 78、其他 3；登记/快捷方式正确；内置 qB 5.3.1 在首次磁链解析时启动，`updateCheck=false`、`Notifications\Enabled=false`）；C 真实片源主流程通过（Nyaa 2 合集 61/24 种（站点变化）、13–24 预览 12 视频、单集 `8b74e46c…` 解析 1 视频、暂停 6.6% 10s 不增、重启保留、继续约 2 分钟后恢复至 48.5%、重复添加“该合集已添加。”仍 1 项）并**独立复现缺陷①**（集数 01/标题第 24 集；截图 C-07、UIA `C-task-list-uia.txt`；源码 `MikanDesk/Collections.cs:198`；同一预览亦见 `[第1季 · 13]…[第1季 · 23]`，即缺陷②）；D 极端/恢复部分通过（非法/截断/全零超时 50s/120 字符长名拒绝/重复添加幂等/暂停重启/state 与 library 截断从 `.bak` 恢复且恢复后四文件哈希与备份一致；D-03 快速连点、D-06 半集/特典未单独执行；OVA 搜索 9s 读取失败（无可用样例/未执行，提示笼统已列观察））；E 35/35 图完成（官方 API 13 轮/26 图 + M Plan/Go Plan 补审 5 轮/9 图；详见 E 审查索引）；F 保留数据更新（state/library 四文件哈希不变；当时下载目录为空，视频保留未在该步验证）与向导卸载（数据目录保留、登记/快捷方式清理、仅遗留 `float-diagnostic.log`；已清理）通过。pc-a 自述“不签发验收通过”，REQ-052 仍由主控判定；未执行/缺口见 D 清单。
- **pc-a 补测回执（2026-12-30 23:38；Issue #114 comment 8225995364）**：pc-a 按 #114 任务包在隔离目录 `D:\MikuAcceptance\REQ-052\followup\`（`F1-F4-pc-a-results.md`、`evidence/`、`logs/`，pc-a 本机不入 Git）执行，结果 **F1 通过/部分、F3/F4 部分、F2/F5 未执行**。**F1-1 长路径下载：通过**（test.2；`LongPathsEnabled=0`；文件名 232 码点/241 UTF-16 单元含 CJK/emoji/`#%&'！` + 77 字符文件夹 = 完整路径 356 字符；qB `stoppedUP` progress=1；文件 991,017 B，SHA-256 `77145c94…` 与源一致；UI 已完成）。**F1-2 联接扫描：通过**（库内 `Scan Normal\Scan Normal S01E01 [1080p].mp4` 导入 1 条 Local；`JunctionLink → 库外` 未导入；库外文件 SHA-256 `18f66b83…` 不变）。**F1-3 ACL：部分通过 + 2 发现**（预建目录 deny `(OI)(CI)(W)` 后不可枚举，应用报“目录已有内容，请换一个名称”（未创建任务/未崩溃）；改用 deny `(OI)(CI)(WD,AD,WA)` 后可添加，qB 下到 32,855 B 后 `error`、ACL 目录为空、UI“错误”、未计完成、未崩溃；恢复 ACL 后 `error` 任务“开始”仍禁用（`Actions.Stopped` 只含 stopped/paused），**移除后重加**同一磁链，约 30–60s 后完成：progress=1、`stoppedUP`、991,017 B、SHA-256 与源一致、UI“已完成”）。**F4 快速连点：部分**（“立即同步”×20、非法磁链“解析”×20：Responding、无崩溃、无重复任务；其余按钮合法连点/双击与 E 余项未系统覆盖）。**F3：部分**（当前 100% DPI(96)；930×658 客户区下载列表与新番表无重叠、关键按钮可达，下载列表有横向滚动条；125/150/200%、高对比/系统主题未做，标外部条件）。**F2 未执行**（需受控代理/订阅/多源回放）；**F5 未执行**（未发现常见路径的 PotPlayer/VLC/迅雷/比特彗星，无官方安装包，不下载完整受版权番剧）。**清理**：停测试进程；先拆 Junction 再删目录（库外文件保留后删除）；ACL 已恢复；卸载登记与桌面快捷方式已移除；install/data/outside/seed qb/download/`D:\mkseed` 已删；保留 followup evidence/logs/tools；`LongPathsEnabled=0`、DPI=96、代理原值未变；无 Miku/qB 进程、无 AppData。**pc-a 新观察 4 条**（未改代码）：① ACL 预建目录 `(W)` 拒绝时提示“目录已有内容”而非权限问题（`EmptyTarget` 把枚举异常当非空）；② qB `error` 态任务无可用“开始/重试”，需移除重加；③ 手动磁链完成后 `state.json` 的 `FileName`/`Size` 仍空/0；④ 手动磁链添加不带 tracker，peer 发现靠 DHT/LSD，重加后约 30–60s 才连上。
- **pc-b T10/T09 受控实机（2026-12-30 23:30–23:46；隔离 `D:\MikuTest052`，已清理）**：已安装版 23:29 由用户自行退出后（非本轮停止），在隔离副本（`MikuBangumi.exe` SHA-256 `5E72E8B8…`，qB 5.3.1；`LongPathsEnabled=1`；`AutoSync=false`；`library.path=D:\MikuTest052\Anime`）执行。**T10 通过/部分**：① 长路径下载通过（77 字符文件夹 + 232 码点/241 UTF-16 文件名 = 340 字符路径；991,017 B；SHA-256 `77145C94…` 与源一致；qB `stoppedUP` 100%；UI 已完成）；② 联接扫描通过（仅 `Scan Normal` 1 条 Local；`JunctionLink → 库外` 未导入；库外/库内 `77145C94…` 不变）；③ ACL（预建空目录 deny `(OI)(CI)(W)`）部分：应用报“目录已有内容，请换一个名称”（未建任务/未崩溃；与 pc-a F1-3 ① 独立一致），恢复 ACL 后重试被接受并完成（10,484,984 B；SHA-256 `1BB2A62A…` 与源一致；UI 已完成）；未重跑 pc-a 的 deny `(WD,AD,WA)` error/移除重加路径；259/260 边界与关闭 `LongPathsEnabled` 对照未做。**T09（阶段①；阶段②③见下）**：受控本机代理（`127.0.0.1:18888`，按域 block；系统代理临时指向并已恢复）+ 受控订阅夹具（`Id=804523001`、`Baseline=22`、`Dismissed=[23]`、`IncludeCurrent=false`，标题 `野生的最终BOSS出现了`）→ 仅阻断 `nyaa.si`（`CONNECT nyaa.si blocked`；mikan/AnimeGarden/DMHY/补充源 tunnel）→ “立即同步”状态 **“已添加 1 集 · 1 部失败”**，新增第 24 集 `8b74e46c…`（Origin=1），同步记录“直接订阅新增 · 第 24 集…”“同步下载 · 已添加 1 集 · 1 部失败”；`LastError=NYAA 暂时不可用`、`Baseline=22` 未前进、既有任务保留、未称“已是最新”；第 23 集留给阶段③。**2026-12-31 00:05–00:09 续跑完成 T09 阶段②③（00:06–00:08）与 T15 最小 930 宽（00:08–00:09）**（见矩阵 T09/T15 与 D 第 6/9 条；证据 `t09-single-source-failure-findings.md`、`t15-min-width-findings.md` 与 `t09b-*`/`t15-min930-*`）：② 全源阻断 → “1 部未添加 · NYAA 暂时不可用，动漫花园 暂时不可用，AnimeGarden 暂时不可用，蜜柑计划 暂时不可用”，第 24 集任务与 `Baseline=22` 保留；③ 恢复 allow + 移除夹具 `Dismissed=[23]` → “已添加 1 集”，新增第 23 集 `9b1616c0…`、保留第 24 集无重复、`LastError` 清空、`Baseline=22`；仍未做：T09 成功后 15 分钟正常间隔（失败后 2 分钟已运行时验证，见下）。另观察（未改代码）：标题取日历原值含“第2期”时 `MatchesStem` 季标(2)与无季标单集/合集(1)不匹配 → 当次 Mikan/AnimeGarden 经代理可达、NYAA 被阻断（只读探针另行确认 Nyaa/Mikan/AnimeGarden 均有 24 集条）仍 rows=0、`1 部未添加 · 检索失败，请稍后重试`；改用无季标标题后按预期新增第 24 集（仍 1 部失败）（疑似影响“第2期”日历追番，待核对/另立修复）；预览将文件名含“特典”的单视频标 `[特典]`、列表集数为 01。证据 `.dsh/release-052/evidence/t10-longpath-acl-findings.md`、`t09-partial-findings.md` 与 `t10-*`/`t09-phase1-*`（本机忽略区，不入 Git）。
- **pc-b T15 最小窗宽补充（2026-12-31 00:20–00:25；隔离 `D:\MikuTest052`，已清理）**：**通过（补充覆盖；owner 布局观察，未新增 M4）**。在 175% DPI、最小 930×548 逻辑（外框 1632×1013）下：① “我的番剧”（本地卡片，扫描导入 1 条 Local `100000000000-1`）：标题 `MinWidth Show S01E…` 以省略号截断，副标题“本地文件夹 · 1 个视频”，“已导入 1 集”“1 部 · 1 集可播放”、下载计划/批量管理/打开目录均在窗内，无裁切/重叠；侧栏装饰图随最小高度缩为小头像，不遮挡导航。② 暗色“新番表”：点“切换深色”后全导航/顶栏/年份季度星期筛选/4 列卡片/底部状态可见，文字可读；底部为本次扫描后的“已导入 1 集”状态消息（观察，非裁切）。③ 暗色“我的番剧”：卡片/筛选/底部按钮完整可读。④ 向导：`Installer/Wizard.cs:47–50` 为 `FixedDialog` 704×570 + `AutoScroll`，无用户可拖拽的最小窗宽态；既有 175% 向导截图 1236×1043 即其固定尺寸外观（本轮未重跑、未新增截图）。未做：125/150/200%、多屏混合、高对比、系统主题（外部条件）。证据 `evidence/t15-min-width-supplement-findings.md`、`t15-min930-my-anime.png`、`t15-min930-dark-my-anime.png`、`t15-min930-dark-main.png`（本机忽略区，不入 Git）。
- **pc-b T09 退避运行时（2026-12-31 00:33–00:36；隔离 `D:\MikuTest052`，已清理）**：**通过（受控；失败后 2 分钟自动重试）**。`AutoSync=true`、受控代理配置阻断 12 域、仅夹具 `804523001`（`Baseline=22`、`Dismissed=[1..100]`、`IncludeCurrent=false`、`LastError` 预置）→ 启动后自动同步立即尝试（`LastAttemptUtc=16:33:49.6622167Z`，同步记录 00:33:53 “…2 分钟后重试”）；**约 120.08 s 后无人工操作自动第二次尝试**（`16:35:49.7449207Z`，同步记录 00:35:52 再写“…2 分钟后重试”）；代理日志两簇实际记录 10 个目标主机 `blocked`（每簇 19 条；16:33:50.484–16:33:53.194、16:35:49.747–16:35:52.473；配置中的 `mikanime.tv`、`bgm.tv` 未出现请求）；`LastError` 非空、`Baseline`/`Dismissed` 不变、**无 `state.json`/无任务/下载 0**。未做：成功后的 15 分钟正常同步间隔（仅源码 `DirectSync.cs:275–276`）；恢复 allow 后自动清错（阶段③已手工验证，不重复）。证据 `evidence/t09-backoff-runtime-findings.md`、`t09c-auto-sync-on.webp`、`t09c-direct-subs.json`、`t09c-sync-record.txt`、`t09c-proxy.log`、`t09c-library.json`（本机忽略区，不入 Git）。
- **未覆盖/后续归档**：T01/T03/T06/T12/T13 的完整变体（连续点击、真实 V2、跨站同 hash/多组变体、四位集号/超大合集/衍生、R8/特典真实预览、自动补充）、T04 的 99% 边下边看未完成态、暂停/取消点击与真实 0 种元数据、T05/T07/T09/T10/T11/T15（自动换源等待、T07 托盘菜单实点/真实正常退出/真实番剧整集续传、T09 成功后的 15 分钟正常间隔（仅源码；失败后 2 分钟已运行时验证）、T10/T11 余项（259/260 边界、关闭长路径对照、pc-a `(WD,AD,WA)` error 后重试、磁盘满/只读/占句柄）、T15 125/150/200% DPI/多屏/高对比/系统主题（pc-a F3 已做 100% DPI(96)/930×658、pc-b 已做 175% 浅色+暗色与最小 930×548，并补我的番剧/暗色新番表/暗色我的番剧最小窗宽与向导固定尺寸说明；向导为固定 704×570+AutoScroll，无最小窗宽拖拽态））、T08 余项（真实物理网卡断连/重连、真实外部代理/VPN 出口与外部 peer、`.torrent` 下载阶段单独阻断、设置对话框内“BT 代理无效”原文）、T14 的同集多版本/做种或播放中移动/库记录缺失提示/qB `missingFiles` 明确提示（本次重检为 stoppedDL 0%）、真实 PotPlayer/VLC 画面与字幕实播（本次仅进程启动证据）、整集完整下载、四个可选组件逐个安装/卸载、pc-a 缺口（D-03 快速连点/双击、D-06 半集/特典具体命名、F2 受控代理/订阅/多源回放、F3 125/150/200%/高对比/系统主题、F4 其余合法连点/双击、输入框聚焦禁用/清空确认框/单项继续重试等 E 余项、四可选组件、真实 PotPlayer/VLC 实播、整集完整下载、真实视频在更新/卸载中保留），以及上述确认缺陷与 M4 UI 待复验项（另立修复项/PR，不在本文档 PR 改产品代码）。`REQ-011` 已合入 main（PR #97，`4d9e7fc`），`REQ-015` 已在 main；`test.2` 未包含两者。**2026-12-31 收尾：REQ-052 已完成并移出队列；剩余项见 D 与 G 的外部条件/可选后续归档（索引保留）。**

2026-12-30 发布节奏规范：本条为可用 Wizard 与实机验收任务；长期发布节奏、通道、门禁与可用版本同步见 REQ-056。test.2 之后 main 已新增 43 提交/11 个合并 PR（含 REQ-015/011/053），后续按 REQ-056 定期发布；本条保留验收索引与证据职责；2026-12-31 收尾后不再以本条跟踪后续常规发布，常规发布按 REQ-056。

**2026-12-30 REQ-052 验收汇总与索引（本机可执行部分；2026-12-31 已收尾，索引保留）**

> 汇总前序及本轮含 REQ-052 记录/相关的已合入 PR（#94 登记、#96 发布与 D 盘验收、#99/#101/#103/#104/#108/#110/#111 文档补充；#95 为 REQ-015 产品代码、不属 REQ-052 文档）；明细与原始证据见各条与 `.dsh/release-052/evidence/`（本机忽略区，不入 Git）。未覆盖/受限项逐项列明，不冒充通过。第二设备 pc-a 结果已回收（Issue #106 报告、Issue #114 交接；见“第二设备复核（pc-a）”条与 D/E 索引）；pc-a 补测回执（#114 comment 8225995364）已回收，见“pc-a 补测回执”条。

**A. 发布与安装交付索引**

- **Release**：[v0.4.12-test.2](https://github.com/KagaMiku39/miku-bangumi/releases/tag/v0.4.12-test.2)（release id 503886235，prerelease，published 2026-12-30T12:24:42Z，target `500195a`）；资产 `MikuBangumi-Setup-0.4.12-test.2.exe` 451,275,264 B、SHA-256 `7393819A06CACF2393BB32589D1DC3EB8A4421DAD70CA7C54A6BBE2566D91245`；内嵌 `ProductVersion 0.4.12+500195a…`；`Setup --verify` exit 0，回读大小/digest/下载 URL HTTP 200 一致；旧 `test.1` 与历史归档未改。回执 `.dsh/release-052/release-final.json`。注意：`test.2` 不含之后合入 main 的 REQ-015/REQ-011/REQ-053；后续常规发布按 REQ-056，不自动关闭 REQ-052 的验收职责。
- **安装/升级/卸载（独立环境）**：备份 HKCU 卸载登记、Startup 与 594 文件哈希后，在 `D:\MikuTest052` 向导三页全新安装成功，桌面链接/登记指向测试目录，首次启动主界面正常；新番表 2026 秋 76 部、2027 冬 78 部、「其他」3 部；保留数据更新（`state.json`、`library.path`、`qBittorrent.ini` 哈希保持，视频保留）；向导卸载成功（视频保留、登记/桌面链接清理、未拥有的 `float-diagnostic.log` 保留提示）；内置 qB 5.3.1 配置 `Advanced\updateCheck=false`、`Notifications\Enabled=false`，测试期间无更新弹窗。证据 `d-wizard-01…10.webp`、`d-app-*.webp`；M4 第 7–12 轮。未做：四个可选组件逐个安装/卸载；生产 Setup 无静默安装（仅测试 `--sandbox` 与 `Uninstall.ps1 -Silent`，已在 README/Release 披露）。
- **第二设备独立复核（pc-a）**：A 下载/校验、B 全新向导安装/首次启动、F 保留数据更新与向导卸载均通过；C 主流程通过并独立复现缺陷①；D 部分通过（含 state/library 备份恢复）；E 35/35 图补审；补测 F1 长路径/联接/ACL、F3/F4 部分（F2/F5 未执行）见“pc-a 补测回执”条。详情见“第二设备复核（pc-a）”条与 Issue #106/#114。
- **原安装保护**：T08 测试结束（22:29）原安装 594/594 文件哈希、HKCU 6 值、Startup 一致；22:31:54 起本机已安装版被启动（`C:\Users\KagaMiku39\AppData\Local\MikuBangumi`，非本轮测试进程，所有者为用户），至本汇总时仅 6 个运行期数据文件变化（同步记录、direct-subs(.bak)、yuc-202610.html、qBittorrent.ini、一个 fastresume）、1 个日志被占用，无二进制差异；本轮未停止/改动该应用，当前不得再声称“当前原安装 594/594”。

**B. 实机用例矩阵（T01–T15 与真实片源）**

| 用例 | 结论 | 覆盖要点与限制 | 记录/证据 |
| --- | --- | --- | --- |
| T01 当前季真实条目/合集/单集 | 部分通过，发现缺陷①②（①见 F） | Nyaa 搜“野生的大魔王”2 个 LoliHouse 合集（13–24、01–12），13–24 预览 12 视频；绝对集号 13–24 标“第1季”（缺陷②）；真实单集磁链短时下到 15.4%（约 146–774 KiB/s）后暂停/继续/重启保持 | 本条上列各条；`t01-t03-t12-findings.md`、`d-app-07`/`d-app-09`、`t01-manual-*` |
| T02 文件名/合集标签矩阵 | 通过（“无法确认→手选”口径） | 27 文件；`只选缺集`勾 10 个明确缺集；12.5/OVA/NCOP/多版/中文“第X话”/四位集号不自动勾选；“多版”标记 | `t02-synthetic-matrix-*` |
| T03 损坏种子/假磁链/重复添加 | 部分通过 | 39 位/全 0/0 字节/截断/随机/保留名/路径穿越/17 GiB 均拒绝、无幽灵任务；同种子重复添加提交去重（预览未提示）见 T07；未做跨站同 hash 重复点击 | `t03-t12-invalid-*`、`t07-longwait-*` |
| T04 零种/99% 停滞 | 部分通过（受控） | 1 MiB 0 peer：`stalledDL`/0%/等待节点/0 KiB/s，约 10 分钟未误报未删；32 MiB 停种后稳定 98.975%（`amount_left=344064`、`!qB`、等待节点）；未做 99% 边看、暂停/取消点击、真实 0 种元数据、自动换源 | `t04-t14-findings.md`、`t04-stalled-99*` |
| T05 慢速/弱源自动换源 | 未执行 | 当日无自然弱源窗口；手动磁链/本地种子/qB 限速按产品边界排除；需受控网络或真实 RSS 回放+隔离 VM | `test-plan-research.md` §T05；未冒充 |
| T06 重复集/多版/V2/连续点击 | 部分通过 | 多版预览标“多版”且不自动勾选；pc-b 多按钮 20 次连续点击与真实 V2 替换未执行；pc-a F4 仅覆盖“立即同步”×20、非法磁链“解析”×20（无崩溃/无重复任务），其余按钮合法连点/双击未覆盖 | `t02-*`；Issue #114 comment 8225995364；T06 余项见未完成 |
| T07 暂停/强杀/续传 | 部分通过（受控+开放许可；正常关停不回退，强杀回退归因 qB） | 关闭到托盘同进程/qB 存活 12.634%；仅结束 Miku 保留 qB 12.634%；qB 正常关停（fastresume 1695→2847 B）恢复 12.641% 不回退；13.963% 强杀回退 12.641%（−1.322pp/−5,799,936 B）归因 qB 强杀未落盘；R2 单项暂停 20.068% 不被“继续全部”恢复；暂停 25.471% 等 80s 强杀回退 0%；续传 100% 哈希一致；重复添加提交去重。未做：托盘菜单实点（CUA 通知区不可达；Win+B 审批超时未发送、不重试）、真实番剧整集续传、真实正常退出菜单 | `t07-normal-exit-findings.md`、`t07-longwait-resume-duplicate-findings.md` |
| T08 断网/代理/BT 分流/严格暂停 | 通过（受控代理+本机 peer） | 检索 allow→按域阻断→恢复（无静默直连；同查询 60s 缓存）；系统代理阻断下 BT 本机种子完成且哈希一致（qB `proxy_type=None`）；无效 BT 代理守卫自动严格暂停；严格暂停 17.668% 经 8s/11s 不变、跨代理切换/重启不自动起传；解除后仍需手动继续，0%→6.386%；再暂停 15.532% 冻结。未做物理网卡断连、真实 TUN/VPN/外部 peer、`.torrent` 阶段、设置对话框“BT 代理无效”原文 | `t08-proxy-strict-pause-findings.md`、`t08-*` |
| T09 单源失败/部分结果/全失败/恢复 | 通过（受控；阶段①②③；失败后 2 分钟自动重试已运行时验证；成功 15 分钟间隔未运行时验证） | pc-b 受控（2026-12-30 23:45 阶段①；2026-12-31 00:05–00:08 阶段①②③；隔离 `D:\MikuTest052`，已清理）：订阅夹具 `804523001`（`Baseline=22`、`Dismissed=[23]`、`IncludeCurrent=false`，标题 `野生的最终BOSS出现了`）＋系统代理指向本机受控代理。① 仅阻断 `nyaa.si` → “立即同步” **“已添加 1 集 · 1 部失败”**，新增第 24 集 `8b74e46c…`（Origin=1），`LastError=NYAA 暂时不可用`、`Baseline=22` 未前进、未称“已是最新”；② 全源阻断（nyaa.si、mikanani.me、mikanime.tv、dmhy.org、animes.garden、share.acgnx.se、bangumi.moe、anibt.net、kisssub.org、comicat.org、api.bgm.tv、bgm.tv）→ **“1 部未添加 · NYAA 暂时不可用，动漫花园 暂时不可用，AnimeGarden 暂时不可用，蜜柑计划 暂时不可用”**，第 24 集任务与 `Baseline=22` 保留、同步记录写入、未清零；③ 恢复 allow + 移除夹具 `Dismissed=[23]` → **“已添加 1 集”**，新增第 23 集 `9b1616c0…`、保留第 24 集无重复、`LastError` 清空、`Baseline=22`、同步记录“直接订阅新增 · 第 23 集…”“同步下载 · 已添加 1 集”；qB 两任务 0% 即暂停（downloaded=0），未保存完整内容。**退避运行时（2026-12-31 00:33–00:36）**：`AutoSync=true`、代理配置阻断 12 域、`Dismissed=[1..100]` → 启动后自动尝试（`LastAttemptUtc=16:33:49.6622167Z`，同步记录 00:33:53 “…2 分钟后重试”）；约 120.08 s 后无人工操作自动第二次尝试（`16:35:49.7449207Z`，00:35:52 再写“…2 分钟后重试”）；代理日志两簇实际记录 10 个目标主机 `blocked`（每簇 19 条；`mikanime.tv`/`bgm.tv` 未出现请求）；无 `state.json`/任务/下载，Baseline/Dismissed/LastError 保持。未做：成功后的 15 分钟正常间隔（仅源码）；pc-a F2 未执行（需受控代理/订阅/多源回放）。观察：标题取日历原值含“第2期”时 rows=0（见 F） | `t09-single-source-failure-findings.md`、`t09-backoff-runtime-findings.md`、`t09b-phase1/2/3-*`、`t09b-proxy-full.log`、`t09c-*`、`t09-partial-findings.md`（本机忽略区，不入 Git）；Issue #114 comment 8225995364；T08 已验单路径阻断/恢复 |
| T10 超长路径/CJK/特殊字符/联接 | 部分通过（pc-a F1；pc-b 独立实测） | **pc-a**（test.2、`LongPathsEnabled=0`）：F1-1 长路径下载通过（232 码点/241 UTF-16 文件名+77 字符文件夹=356 字符路径；qB `stoppedUP` 100%；991,017 B；SHA-256 `77145c94…` 与源一致；UI 已完成）；F1-2 联接扫描通过（仅导入 `Scan Normal` 1 条 Local；`JunctionLink → 库外` 未导入；库外 `18f66b83…` 不变）；F1-3 ACL 部分通过见 T11。**pc-b**（隔离副本 exe `5E72E8B8…`，`LongPathsEnabled=1`）：长路径下载通过（77 字符文件夹+232 码点/241 UTF-16 文件名=340 字符路径；991,017 B；SHA-256 `77145C94…` 一致；UI 已完成）；联接扫描通过（仅 `Scan Normal` 1 条 Local；`JunctionLink` 未导入；库外/库内 `77145C94…` 不变）；ACL（deny `(W)`）部分通过见 T11。未做：259/260 边界、关闭 `LongPathsEnabled` 对照（外部条件）；pc-a `(WD,AD,WA)` error/移除重加路径 pc-b 未重跑 | `t10-longpath-acl-findings.md`、`t10-*`（本机忽略区，不入 Git）；Issue #114 comment 8225995364；pc-a `D:\MikuAcceptance\REQ-052\followup\`；`test-plan-research.md` §T10 |
| T11 ACL/只读/磁盘满 | 部分通过（pc-a F1-3 + pc-b T10-3 ACL；磁盘满未执行） | pc-a ACL：预建目录 deny `(OI)(CI)(W)` 后不可枚举，应用报“目录已有内容，请换一个名称”（未创建任务/未崩溃）；改 deny `(OI)(CI)(WD,AD,WA)` 后可添加，qB 下 32,855 B 后 `error`、ACL 目录为空、UI“错误”、未计完成、未崩溃；恢复 ACL 后 `error` 任务“开始”仍禁用（`Actions.Stopped` 只含 stopped/paused），移除后重加同一磁链约 30–60s 完成（991,017 B、SHA-256 与源一致、UI 已完成）；**pc-b 独立复现**：预建空目录 deny `(OI)(CI)(W)` → 应用报“目录已有内容，请换一个名称”（未创建任务/未崩溃；.NET 复核 deny 态写入与枚举均 Access denied，恢复后写入正常、枚举 0 项）；恢复 ACL 后重试被接受并完成（10,484,984 B、SHA-256 `1BB2A62A…` 与源一致、UI 已完成）；pc-b 未重跑 `(WD,AD,WA)` error/移除重加路径；磁盘满（管理员 VHDX/配额）、只读/占句柄未执行 | Issue #114 comment 8225995364；`t10-longpath-acl-findings.md`、`t10-*`（本机忽略区）；同上；§T11 |
| T12 四位集号/超大合集/衍生 | 发现缺陷③ | 真实 Detective Conan 7 项“合集”中 5 项为 S01E1225–1222 单集；23.7/295.4 GiB 超大合集未列出（符合 1080p/≤16 GiB 过滤）；衍生未做 | `t01-t03-t12-findings.md`、`t03-t12-invalid-rejected.png` |
| T13 半集/OVA/NCOP/补充下载 | 部分通过 | R6 12.5 预览 1 视频/可选缺集 0/`[手选]`（标签非“12.5/特典”）；R7 0 种、R8 NCOP+NCED 50s 读取超时（外部）；合成矩阵覆盖特典不自动选；自动补充下载未做 | `t04-t13-t15-findings.md`、`t13-real-r6-12-5-preview.png` |
| T14 完成/落盘/扫描/播放/外部移动 | 部分通过 | 开放许可 1MB 视频落盘哈希一致；种子内 `.ass` priority=0 未落盘（字幕侧车手动补入）；PotPlayer 两处启动绝对路径正确（PID 39584/45532），CUA 访问超时未验证画面/字幕；扫描导入 1 集 Local `100000000001-1`；外部移动后 `stoppedDL`/0%、应用行变已暂停、未自动重下/删记录、qB 未报 `missingFiles`；未做同集多版本/做种中移动/库缺失提示/真实画面字幕 | `t04-t14-findings.md`、`t14-local-library-scan-final.webp` |
| T15 多 DPI/多屏/高对比/系统主题/最小窗宽 | 部分通过（pc-b 175%+最小 930×548；pc-a F3 100%+930×658） | pc-b 175% DPI 浅色与暗色切换正常（M4 第 13 轮）；pc-b 最小窗宽（`WindowLayout` 最小 930×548 逻辑像素 @175% → 外框 1632×1013，请求 930×548 被钳制）：新番表侧栏/顶栏/筛选/4 列卡片完整；下载列表 2 任务（第 23 集“正在校验”、第 24 集“已暂停”）列省略不重叠、底部按钮与“添加磁链”可达；已完成筛选空列表仅表头无错位（状态栏仍保留上次同步提示“已添加 1 集”，观察）；添加磁链预览（1288×934 独立对话框，长标题横向滚动条，未提交已取消）与设置（1138×732）按钮/字段完整；无裁切/重叠、关键按钮可达。主窗截图 `t15-min930-*.png` 为 PNG 字节（原三张 + 补充三张）。pc-a F3：100% DPI(96) 下 930×658 客户区下载列表/新番表无重叠、关键按钮可达（下载列表有横向滚动条）。未实测：125/150/200%、多屏混合 DPI、高对比、系统主题（系统级/物理显示条件）。**最小窗宽补充（00:20–00:25；owner 布局观察，未新增 M4）**：我的番剧（本地卡片）与暗色新番表/我的番剧在 1632×1013 下无裁切/重叠、按钮可达；向导为固定 704×570 + AutoScroll，无最小窗宽拖拽态（既有 175% 截图 1236×1043 即其固定尺寸外观） | `t15-min-width-findings.md`、`t15-min-width-supplement-findings.md`、`t15-min930-main.png`、`t15-min930-downloads.png`、`t15-min930-downloads-empty.png`、`t15-min930-add-preview.png`、`t15-min930-settings.png`、`t15-min930-my-anime.png`、`t15-min930-dark-my-anime.png`、`t15-min930-dark-main.png`、`t15-dark-*`、`m4-13-dark-main-add-24k.log`；Issue #114 comment 8225995364 |
| 真实站点补充 | 部分通过 | Yuc 2026 秋 76/2027 冬 78/其他 3；Nyaa 搜索、12.5 预览、R7/R8 超时、冷启动一次“读取失败”后重试成功（外部观察）；Mikan/Bangumi/AnimeGarden 等仅调研/入口实查，未做全部源自动同步实站验收 | 本条 590/594 条；`test-plan-research.md` §1 |
| 状态/备份恢复（pc-a D-05） | 通过（pc-a） | 截断 state.json/library.json（保留 `.bak`）→ 启动正常、从有效备份恢复、保留 `.corrupt`；恢复后四文件 SHA-256 与备份一致；未触碰真实用户数据 | Issue #106 D 节、`D-05-*`（pc-a 证据） |
| 第二设备独立复核（pc-a） | 通过/部分见 C、D | A/B/F 通过；C 主流程并独立复现缺陷①；D 部分（含备份恢复）；E 35/35；缺口见 D | Issue #106/#114 |

**C. 关联既有 REQ 的高优先级代表项（本地可执行部分）**

| REQ | 覆盖 | 说明 |
| --- | --- | --- |
| REQ-010 自动同步/手动补集 | 部分 | 暂停/继续、自动同步关闭下“立即同步”受暂停按钮锁定；未做多集补集、部分源失败、关闭自动同步后真实追番手动补集 |
| REQ-012 自动换源/零种/弱源/断网恢复 | 部分 | T04 零种/99%、T07 续传、T08 代理/严格暂停、T09 单源/全失败/恢复（见 B 矩阵）；T05 自动换源未触发 |
| REQ-013 检索频率/超时/站点负载 | 部分 | `PublicRssCache` 60s 内存缓存、站点超时/通用错误提示观察；T09 受控验证失败后约 2 分钟自动重试与部分失败保留，成功 15 分钟间隔/站点负载未验证 |
| REQ-014 Nyaa 第 12 集简中解析 | 未执行 | 历史修复样例未在本轮实网复验（未定位指定片源） |
| REQ-021 字幕匹配/对轴/播放信息 | 部分 | T14 字幕侧车、PotPlayer 启动、“字幕待核对”提示；未验证画面/字幕/对轴 |
| REQ-023 断网/代理/隐私 | 部分 | T08 受控系统代理分流、严格暂停、重启不自动起传；物理断网/VPN/DHT 出口未核实 |
| REQ-042 单端边下边看 | 未执行 | 需专门实机（99% 边看/拖动/暂停/完成改名），本轮未做，不冒充 |
| REQ-044 PotPlayer 第 12 集长路径 | 部分 | T14 短路径 PotPlayer 进程启动；282 字符长路径播放未复验（T10 长路径被已安装版阻塞） |
| REQ-045 2027 冬/其他/加载 | 已覆盖 | 78/3 部正常；M4 第 2 轮 |
| REQ-049 我的番剧取消单选 | 部分 | T14 本地视频卡片/库扫描；普通模式取消单选未专项复验（REQ-049 已有隔离测试） |
| REQ-050 暂停全部/同步/自动同步统一控制 | 部分（本地） | T07 单项暂停不误恢复；T08 严格暂停/按钮禁用/重启；F5 实按未做 |
| REQ-051 内置 qB 更新弹窗/引擎边界 | 部分（安装阶段） | qB 5.3.1 配置 updateCheck=false/Notifications=false，测试期间无更新弹窗；长时运行未观察 |

**D. 未覆盖与外部条件清单（不冒充通过）**

1. **第二设备复核（已执行，pc-a）**：A/B/F 通过、C 主流程通过并独立复现缺陷①、D 极端/恢复部分通过（含 state/library 备份恢复）、E 35/35 图补审（详见“第二设备复核（pc-a）”条与 E 索引）；**补测（#114 comment 8225995364）**：F1-1 长路径下载通过、F1-2 联接扫描通过、F1-3 ACL 部分通过（2 发现）、F3 部分（100% DPI(96)/930×658 下载列表+新番表）、F4 部分（立即同步×20/非法磁链解析×20）；F2/F5 未执行；仍缺：F2 受控代理/订阅/多源回放、F5 真实播放器实播/四可选组件/整集、F3 125/150/200%/高对比/系统主题、F4 其余按钮合法连点/双击与 E 余项、D-03 快速连点/双击、D-06 半集/特典具体命名、真实视频在更新/卸载中保留、第二台并行复核（未由 pc-a 本机执行）；证据在 pc-a `D:\MikuAcceptance\REQ-052\`（含 `followup\`；Issue #106 正文 + #114 补测回执），可由 pc-a 后续补测。
2. **真实播放器画面/字幕/解码**：PotPlayer/VLC 实播仅进程启动与绝对路径证据；CUA 访问 PotPlayer 审批超时；整集/长时播放、字幕显示与对轴未验证。
3. **整集真实受版权番剧**：仅做短时部分下载并清理；开放许可 1MB/10MB 完成只证明流程，不替代整集完整性与真实番剧结论。
4. **四个可选组件**（PotPlayer/VLC/迅雷/比特彗星）逐个安装/卸载与再分发许可评估：未做。
5. **T05 自动换源真实等待**（120s/180s/5min、回退、上限）：未执行（无自然弱源窗口；需受控网络/回放/隔离 VM）。
6. **T09 单源/部分结果/全失败/恢复**：**通过（受控，阶段①②③；失败后 2 分钟自动重试已运行时验证）**：仅阻断 `nyaa.si` → “已添加 1 集 · 1 部失败”、第 24 集 `8b74e46c…`、`LastError=NYAA 暂时不可用`、Baseline 22 未前进；全源阻断 → 四主源聚合失败“1 部未添加 · NYAA/动漫花园/AnimeGarden/蜜柑计划 暂时不可用”，第 24 集任务与 Baseline 22 保留、同步记录写入、未清零；恢复 allow + 移除夹具 `Dismissed=[23]` → “已添加 1 集”、新增第 23 集 `9b1616c0…`、保留第 24 集无重复、`LastError` 清空、Baseline 22。**退避运行时**（00:33–00:36，`AutoSync=true`、代理配置阻断 12 域、`Dismissed=[1..100]`）：启动后自动尝试（`LastAttemptUtc=16:33:49.6622167Z`，同步记录 00:33:53 “…2 分钟后重试”）；约 120.08 s 后自动第二次尝试（`16:35:49.7449207Z`，00:35:52 再写“…2 分钟后重试”）；代理日志两簇实际记录 10 个目标主机 `blocked`（每簇 19 条；`mikanime.tv`/`bgm.tv` 未出现请求）；无 `state.json`/任务/下载，Baseline/Dismissed/LastError 保持。未做：成功后的 15 分钟正常间隔（仅源码）；pc-a F2 未执行（需受控代理/订阅/多源回放）；另观察标题含“第2期”的日历订阅匹配失败（见 F）。
7. **T10 长路径/CJK/联接**：pc-a F1（`LongPathsEnabled=0`）：长路径下载（356 字符路径、991,017 B、SHA-256 `77145c94…` 一致）与联接不跟随扫描（库外 `18f66b83…` 不变）通过；pc-b 独立实测（`LongPathsEnabled=1`）：长路径下载（340 字符路径、991,017 B、`77145C94…` 一致）与联接扫描（仅 `Scan Normal` 1 条 Local、库外哈希不变）通过；ACL 见 T11；未验证 259/260 边界与关闭 `LongPathsEnabled` 对照（需管理员/重启，外部条件）；pc-a `(WD,AD,WA)` error/移除重加路径 pc-b 未重跑。
8. **T11 磁盘满/只读/ACL/句柄占用**：pc-a F1-3 ACL 部分：deny `(W)` 不可枚举→提示“目录已有内容”（未创建任务）；deny `(WD,AD,WA)`→qB `error`、UI“错误”、未计完成；恢复 ACL 后 `error` 任务“开始”禁用，移除重加→完成且哈希一致；pc-b T10-3 独立复现 deny `(W)` 提示“目录已有内容”（未建任务/未崩溃），恢复 ACL 后重试完成（10,484,984 B、`1BB2A62A…` 一致）；磁盘满需管理员 VHDX/配额、只读/占句柄未执行；下一步隔离 VM。
9. **T15 DPI/多屏/高对比/系统主题/最小窗宽**：pc-b 175% 浅色+暗色切换（M4 第 13 轮）；pc-b 最小窗宽（930×548 逻辑 @175% → 外框 1632×1013）已覆盖新番表、下载列表（2 任务：第 24 集已暂停、第 23 集 UI 显示“正在校验”；已完成空筛选）、添加磁链预览、设置（见 T15 行与 `t15-min-width-findings.md`），并补我的番剧（本地卡片）与暗色新番表/暗色我的番剧（owner 布局观察，未新增 M4；`t15-min-width-supplement-findings.md`）；pc-a F3：100% DPI(96) 下 930×658 客户区下载列表/新番表无重叠、关键按钮可达；向导为固定 704×570 + AutoScroll，无最小窗宽拖拽态（既有 175% 截图 1236×1043）；125/150/200%、多屏混合 DPI、高对比、系统主题属系统级/物理显示条件（外部条件）。
10. **T08 余项**：真实物理网卡断连/重连、真实 TUN/VPN/外部 peer 出口、Tracker/DHT/WebSeed 路径、`.torrent` 下载阶段单独阻断、设置对话框“BT 代理无效”原文。
11. **其他未做**：真实 V2 替换与 20 次连续点击、真实 0 种元数据、99% 边下边看/暂停/取消点击、跨站同 hash/多组、T12 衍生/四位集号修复后复验、T13 自动补充/特典真实预览、T14 同集多版本/做种中移动/库记录缺失提示/`missingFiles` 明确提示、T07 托盘菜单实点与真实正常退出菜单、真实追番多集补集与部分源失败、F5 快捷键；pc-a F4 其余按钮合法连点/双击与 E 余项、F3 125/150/200%/高对比/系统主题。
12. **安装版运行期状态**：22:31:54 起已安装版被用户启动；当前 6 个运行期数据变化、1 个日志占用、无二进制差异，不能声称“当前 594/594”；T08 结束（22:29）时的 594/594 结论保留。

**E. 审查索引**

- **MiniMax-M4 视觉/交互审查**（REQ-057 新通道规则之前，官方 API `https://api.minimax.cn/anthropic/v1/messages`、`MiniMax-M4`、`-Effort high`、thinking=adaptive）：13 轮/25 图（23 浅色+2 暗色，175% DPI 脱敏完整窗口），全部 `stop=end_turn`；合计输入 49,469 / 输出 186,520 tokens；日志 `.dsh/release-052/review-logs/m4-*.log` 与 `m4-summary.txt`（含失败尝试日志保留）。发现与采纳见上文“确认缺陷与 M4 发现”段。后续新增 UI 视觉审查须按 REQ-057 新通道（M Plan/Go Plan 优先、官方 API 兜底）执行。
- **MiniMax-M4（pc-a 第二设备，2026-12-30，REQ-057 新通道）**：35/35 张浅色 175% DPI 截图，18 轮全部成功。初测时 pc-a 无 M Plan/Go Plan 程序化入口，记录后按 REQ-057 回退官方 API；官方 API 兜底 13 轮/26 图（`MiniMax-M4`、high、thinking=adaptive、max_tokens=24000；input 20,311/output 87,731/cache_read 4,476，约 1,063.5s；第 6 轮首次被 120s 工具预算中断后重试 1 次成功，未核对用量未计）；随后配置官方 CLI `mcode` 0.9.3 + M Plan/Go Plan 补审 5 轮/9 图（`mcode exec --model minimax/MiniMax-M4 --effort high`；input 43,342/output 12,968/cache_read 33,152，约 140.8s；providerKind `minimax-managed`）；合计 input 63,653/output 100,699。日志在 pc-a `D:\MikuAcceptance\REQ-052\logs\E-m4-visual-review.md`、`logs/m4/`、`logs/m4-mplan/`、`mplan-setup.md`（不入 Git）。与 pc-b 一致：集数 01、暂停态速度残留、搜索失败提示笼统；pc-a/REQ-058 另外印证输入框近直角样式（pc-b 记录为“输入框边框与占位提示偏弱”）；新增建议（R1–R18）：欢迎框默认焦点/“确定·做种”文案、空态“清空列表”风险层级、下载行状态混排、安装/卸载/更新页术语与危险按钮层级、恢复后“备份已恢复”/“下载器未启动”关系、错误态空白/超时后主按钮仍“解析”、新番表空/加载/失败状态与“点季度重试”指向、列竖线贯穿空白区、“保留数据更新”未列范围、“P1=12话”内部字段泄漏、表头/灰字对比偏低、清空列表不可逆无可见确认。不采纳：新增独立“月份筛选”（非本轮需求）、“做种”改“上传”（BT 术语，待复核）等；M4 建议待 owner 复验，test.2 后 main 已有 REQ-053 等 UI 改动，以最新 main 复验。限制：M4 视觉审查仅浅色 175% DPI；暗色/其他 DPI/最小窗宽/清空确认/单项继续重试/输入框聚焦禁用未覆盖（暗色主题由 pc-b M4 第 13 轮覆盖；100% DPI(96) 与 930×658 功能抽查见 pc-a F3/T15，非 M4 视觉审查）。pc-a 亦保留 DSH fallback 视觉自查（`E-dsh-visual-review.md`，不等同 M4）。
- **DSH 严格只读复核**：本索引核实的 REQ-052 严格只读复核为 PR #99（2 轮）、#101、#103、#104、#108、#110、#111（3 轮）、#113（本汇总；第 1 轮 BLOCK 后同步修正、第 2 轮 PASS）、#116（pc-a 第二设备回收；2 轮 PASS）、#117（pc-a 补测回收 + pc-b T10/T09 阶段①；3 轮：第 1/2 轮 BLOCK 后修正、第 3 轮 PASS）、#118（pc-b T09 阶段②③/T15 最小窗宽入账；轮次日志见 `review-logs/pr118-review-round*.md`）、#119（T15 最小窗宽补充与收尾前置记录；轮次日志见 `review-logs/pr119-review-round*.md`）与 #120（本 PR：T09 退避运行时入账与 REQ-052 收尾；轮次日志见 `review-logs/pr120-review-round*.md`）；日志 `.dsh/release-052/review-logs/pr*-review-round*.md`（#111 为 `pr111-review-round1..3.md`，3 轮 PASS 并采纳 5+4 条证据修正）。#94 为 installer-scout 两轮审查（见 PR 正文）、#96 见 `checkpoint-notes.md`（“已复核通过并合并 `f5c5480`”），均非本索引的严格只读日志；#95 为 REQ-015 产品代码审查，不列入。
- **发布/隔离检查**：`release-final.json`、`Setup --verify`、向导/更新/卸载截图；`second-device-kit.md`；本轮 T08 清理后系统代理逐项恢复、测试进程 0、D:\MikuTest052 删除；pc-a 补测回执（#114 comment 8225995364）含清理回执（停进程、先拆 Junction 再删目录、ACL 恢复、登记/快捷方式移除、install/data/outside/seed qb/download/`D:\mkseed` 已删、保留 followup evidence/logs/tools、`LongPathsEnabled=0`/DPI=96/代理原值未变、无 Miku/qB 进程）；pc-b T10/T09 阶段①（23:46）恢复系统代理（`ProxyEnable=0`/`127.0.0.1:7890`/override 与备份逐项一致）、停受控代理（18888 无监听）与隔离 app/qB/seed qB、先拆 junction 再删 `D:\MikuTest052`（现有 `D:\MikuTest052`/`C:\MikuTest052`/`D:\MikuTest052sb` 均不存在、无 Miku/qB 进程、原安装 exe `7DB2D622…` 未变）；证据 `evidence/t10-longpath-acl-findings.md`、`evidence/t09-partial-findings.md` 与 `t10-*`/`t09-phase1-*`（本机忽略区，不入 Git）；pc-b T09（00:05–00:08；阶段②③ 00:06–00:08）与 T15 最小窗宽（00:08–00:09）清理：系统代理恢复（`ProxyEnable=0`/`127.0.0.1:7890`/override 与备份一致）、受控代理（18888 无监听、ctlproxy 进程 0）与隔离 app/qB 已停、`D:\MikuTest052` 已校验无 reparse point 后删除（现有 D:/C: 测试目录与 `D:\mkseed` 均不存在）、无 Miku/qB 进程、原安装 exe `7DB2D622…` 未变；证据 `evidence/t09-single-source-failure-findings.md`、`evidence/t15-min-width-findings.md` 与 `t09b-*`/`t15-min930-*`（本机忽略区，不入 Git）；pc-b T15 最小窗宽补充（00:20–00:25）清理：停隔离进程 21068、测试进程 0、无用户安装版/qB 进程，校验 `D:\MikuTest052` 为自身路径且 reparse=0 后删除（D/C/SB 均不存在）；系统代理保持原值（`ProxyEnable=0`/`127.0.0.1:7890`/override）、18888 无监听、原安装 exe `7DB2D622…` 未变；证据 `evidence/t15-min-width-supplement-findings.md` 与 `t15-min930-my-anime.png`/`t15-min930-dark-my-anime.png`/`t15-min930-dark-main.png`（本机忽略区，不入 Git）；pc-b T09 退避运行时（00:33–00:36）清理：恢复系统代理（与备份逐项一致：`ProxyEnable=0`/`127.0.0.1:7890`/override）、停 ctlproxy（等待 3s 后 18888 无监听、进程 0）与隔离进程 30508、测试进程 0、无用户安装版/qB 进程，校验 `D:\MikuTest052` 为自身路径且 reparse=0 后删除（D/C/SB 均不存在）；原安装 exe `7DB2D622…` 未变；证据 `evidence/t09-backoff-runtime-findings.md` 与 `t09c-*`（无 `t09c-state.json`；本机忽略区，不入 Git）。

**2026-12-31 用户改派** 保留虚拟网卡开启和当前网络配置，正常开发，暂停代理专项开发与测试。先修复影响使用的验收问题，详见[分项](relay/acceptance-fixes.md)。原 test.2 手动磁链 01 问题后续 #121 已引入 SelectedEpisode、SelectionNumber 和 EpisodeNumber，保留回归验证，不重复修复。

**F. 缺陷与 UI 待复验索引（均另立修复项/PR，不在 REQ-052 文档 PR 夹带产品代码）**

- **已确认缺陷（三项）**：① 手动单集/合集磁链固定 `Episode=1`，列表“集数”显示 01（根因 `root-cause-manual-magnet-episode.md`；**pc-a 第二设备独立复现**：C 项，集数 01/标题第 24 集，截图 C-07、`C-task-list-uia.txt`，源码 `Collections.cs:198`；已登记 REQ-054；Codex PR #105 声称修正单集磁链集号，但该 PR 已按用户 2026-12-31 指示关闭（closed、merged=false、head `087facae`/base `242399e`，分支 `pc-b-codex-req-054` 保留），未合入 main，缺陷仍在；后续如需继续由分支 owner 同步 main/队列后重开或另开 PR）；② 第二季绝对集号 13–24 标为“第 1 季”，可能使已追 S2 用户误判缺集（**pc-a 预览亦见 `[第1季 · 13]…[第1季 · 23]`，独立观察**）；③ 四位集号 `S01E1225` 等单集被 `IsBatch` 误列“合集”（真实 “Detective Conan” 7 项中 5 项）。②③ 尚未修复。
- **M4/实机 UI 待复验清单**：空态文案/按钮位置与“计划下载/下载计划”命名；暂停态速度残留（T07/T08 复现 834.9/770.5 KiB/s）与状态语义；搜索读取失败位置与通用文案（T08 再次复现）；合集预览截断/横向滚动/行级状态/全选位置；向导已安装组件选择控件与确认摘要；更新/卸载术语、危险按钮层级与完成页残留文案；暗色对比/空态/输入框边框/选中态；严格暂停期间列表进度停在进入前采样（10.4% vs qB 17.668%）；重复添加预览未提示与“合集”措辞；半集标签“手选”而非“12.5/特典”；pc-a 待复核观察：暂停→重启→“继续全部”后约 2 分钟无进度（0.4 KiB/s 后恢复至 48.5%）、UI 无等待/重连中间态；pc-a M4 新增清单（欢迎框焦点/文案、空态“清空列表”风险层级、下载行状态混排、安装/卸载/更新页危险按钮与术语、恢复后“备份已恢复”/“下载器未启动”关系、错误态空白/超时后主按钮仍“解析”、新番表空/加载/失败状态与“点季度重试”指向、列竖线贯穿空白区、“保留数据更新”未列范围、“P1=12话”内部字段、表头/灰字对比偏低、清空列表无可见确认）见 E 索引；网络与代理入口/弹窗复杂度（用户反馈已登记 REQ-058 并排队，PR #112 已合并 `2390fbb`，另行排期）。
- **pc-a 补测新增观察（#114 comment 8225995364；未改代码，待归档/另立修复项）**：① ACL 预建目录 deny `(OI)(CI)(W)` 时不可枚举，应用提示“目录已有内容，请换一个名称”而非权限问题（`EmptyTarget` 把枚举异常当非空）；② qB `error` 态任务无可用“开始/重试”（`Actions.Stopped` 只含 stopped/paused），需移除后重加同一磁链；③ 手动磁链完成后 `state.json` 的 `FileName`/`Size` 仍空/0；④ 手动磁链添加不带 tracker，peer 发现依赖 DHT/LSD，重加后约 30–60s 才连上。
- **pc-b T10/T09 观察（未改代码）**：① T10-3 独立复现 ACL deny `(W)` 时“目录已有内容，请换一个名称”提示（`EmptyTarget` 枚举异常当非空），恢复 ACL 后重试完成且哈希一致（与 pc-a F1-3 ① 一致）；② 文件名含“特典”的单个视频在预览行被加 `[特典]` 前缀、下载列表集数显示 01（T10-1 观察）；③ 直接订阅标题含“第2期”时（`yuc-202610.html` 中该番标题），`MatchesStem` 季标 2 与无季标单集/合集（按 1）不匹配 → 当次 Mikan/AnimeGarden 经代理可达、NYAA 被阻断（只读探针另行确认 Nyaa/Mikan/AnimeGarden 均有 24 集条）仍 rows=0、`1 部未添加 · 检索失败，请稍后重试`；改用无季标标题后按预期新增第 24 集（仍 1 部失败）（疑似影响“第2期”日历追番，待核对/另立修复）。

**G. 当前状态与下一步**

- **2026-12-31 收尾**：REQ-052 本地可执行部分已完成并移出队列；收尾后 queue=`[REQ-054, REQ-058]`（REQ-054 当前暂不继续，分支 `pc-b-codex-req-054` 保留）；PR #105 已按用户指示于 2026-12-30T16:39:52Z 关闭（closed、merged=false，head `087facae`/base `242399e`，评论 8227686109：“当前暂不继续 REQ-054 的本 PR，不再作为 REQ-052 收尾前置”），其 queue 移除 REQ-054 未生效；本 PR 仅移除 REQ-052，REQ-054/REQ-058 队列成员不变。已执行/未执行以 B–D 为准。**第二设备结果已回收**（Issue #106 报告、Issue #114 交接：A/B/F 通过、C 复现缺陷①、D 部分、E 35/35；缺口见 D 第 1 条）；**pc-a 补测回执已回收**（#114 comment 8225995364：F1-1/F1-2 通过、F1-3 部分、F3/F4 部分、F2/F5 未执行；缺口见 D 第 1/6/7/8/9 条）；**pc-b T10/T09/T15 已入账**（T10 长路径下载/联接扫描通过、ACL 部分通过并独立复现同一提示；T09 阶段①②③完成：仅阻断 nyaa.si → “已添加 1 集 · 1 部失败”、全源阻断 → 四主源聚合失败且不清基线/任务/记录、恢复 → “已添加 1 集”只补第 23 集 `9b1616c0…`/清错/无重复；T15 最小 930×548 窗宽（新番表、下载列表 2 任务、已完成空筛选、添加磁链预览、设置；并补我的番剧/暗色新番表/暗色我的番剧）无裁切；T09 失败后约 2 分钟自动重试已运行时验证（`AutoSync=true`、全源阻断、无任务/下载），成功 15 分钟间隔、125/150/200%/系统主题等仍未做；见 B/D 与 F）。**收尾归档**：剩余未覆盖项按“外部条件/可选后续”逐项列于下（D 已列明），不阻塞 REQ-052 收尾；索引保留。
- **收尾归档（2026-12-31）**：
  - **外部条件（本机/当前权限不可得，不阻塞收尾）**：第二台物理设备并行复核（pc-a 第二设备已独立复核；并行复核未做）；真实 PotPlayer/VLC 画面/字幕/解码实播（CUA 审批超时）；整集真实受版权番剧（仅短时部分下载/开放许可短片）；四个可选组件逐个安装/卸载与再分发许可评估；T05 弱源自动换源真实等待（无自然弱源窗口，需受控网络/回放/隔离 VM）；T15 125/150/200% DPI、多屏混合、高对比、系统主题（系统级/物理显示条件）；T11 磁盘满（管理员 VHDX/配额）与只读/占句柄（管理员/外部句柄；ACL 已测）；T08 真实物理网卡断连/重连、真实 TUN/VPN/外部 peer、`.torrent` 下载阶段单独阻断、设置对话框“BT 代理无效”原文；T04 99% 边下边看、真实 0 种元数据；T06 真实 V2 替换、跨站同 hash；T14 同集多版本/做种或播放中移动/库缺失提示；T07 托盘菜单实点/真实正常退出菜单/真实番剧整集续传；T10 259/260 边界、关闭 `LongPathsEnabled` 对照；pc-a F2 受控代理/订阅/多源回放、F5 真实播放器/四可选组件/整集、F3 125/150/200%/高对比/系统主题、F4 其余合法连点/双击与 E 余项、D-03/D-06。
  - **可选/后续复验**：T09 成功后的 15 分钟正常同步间隔（仅源码 `DirectSync.cs:275–276`）；T10 pc-a `(WD,AD,WA)` error 后重加路径（pc-b 未重跑，pc-a 已做）；应用 F5 快捷键未专项实跑（README/台账所指 pc-a F5 为真实播放器/四可选组件/整集，已列外部条件）；REQ-042 同机边下边看需专门实机设计（99% 边看/拖动/暂停/完成改名）；确认缺陷②③与 M4/UI 待复验项另立修复项/PR；REQ-054 新番提醒/播放优先按用户 2026-12-31 指示暂不继续（分支 `pc-b-codex-req-054` 保留，后续由 owner 同步 main/队列后重开或另开 PR；其 queue 移除 REQ-054 未生效）。
  - **收尾判定**：以上均已逐项列明，不冒充通过；REQ-052 不再以这些外部条件或可选项阻塞收尾，后续如需复验另立 PR/Issue，不重新打开本索引。队列 next 移除 REQ-052 后为 `[REQ-054, REQ-058]`（本次未改 REQ-054/REQ-058 成员）；收尾后由用户/对应 owner 决定是否继续 REQ-054 或调整顺序，不自动 `-Replan`。

## REQ-053 添加磁链弹窗与新番表季度条 UI 优化

2026-12-30 用户插入，P5 体验/视觉。关联 REQ-001、REQ-009、REQ-045、REQ-049、REQ-052。

用户反馈：添加磁链界面和新番表界面目前有点丑，主要是编辑框和 UI 设计，以及新番表的月份和季度太挤。

**范围**

- **添加磁链弹窗**：搜索/番名输入框与保存文件夹输入框仍是系统默认 TextBox（直角、深色描边、与主界面圆角卡片不统一，空态/聚焦/禁用/错误层次弱），列表横向滚动条与底部操作区也拥挤。统一圆角/内边距/焦点态/占位与按钮层级，优化长标题、横向滚动和选集预览、保存文件夹名区域；保留搜索、打开种子、外部下载、资源站、合集预览、全选、只选缺集、返回、保存文件夹名、错误重试和开始下载的全部行为与可用条件，不增加未确认入口。
- **新番表顶部筛选区**：年份切换、四季/月份范围、星期筛选之间的间距和层级过紧，“冬季 1–3月”等月份说明与季名挤在一起。重排年份/季度/月份/星期留出清楚层次和呼吸空间；在最小支持窗宽、100%–175% DPI、明暗主题下不裁切、不重叠；保持全部筛选键、快捷键、点击区域、选中态和当前筛选状态。
- 设计前参考 GitHub 开源动画客户端/媒体库的筛选条与弹窗设计（如 Animeko、Kazumi、Jellyfin、Radarr、AutoBangumi、ani-rss 等）并附来源；先用 MiniMax-M4 官方 API（high）比较布局，再对同版脱敏截图做视觉审查，记录模型/effort/截图数/用量/发现/采纳/日志；DSH 只读复核 + 隔离测试 + D 盘隔离安装的实机截图（同样遵守 REQ-052 的独立环境/备份恢复登记规则，不触碰用户真实数据）。
- 不改变下载、追番、筛选的业务语义；不夹带 REQ-015、REQ-011 或 REQ-052 的发布/验收内容。

**验收**

- 添加磁链弹窗与主界面视觉一致；输入框、焦点、禁用、错误提示、列表滚动与长标题、选集预览、保存文件夹名、按钮可用性在 175% DPI 明暗主题下通过截图审查；现有添加磁链流程（搜索→预览→只选缺集→添加，或真实磁链→解析→开始下载）回归通过；真实磁链只验证开始后短时停止并清理，不下载完整受版权内容。
- 新番表年份/季度/月份/星期在最小客户区 930 宽、100/125/150/175% DPI、明暗主题下无裁切、无重叠、无异常挤压；筛选、季度加载与缓存回归通过；MiniMax-M4 与 DSH 审查记录完整。

**实现与验收** PR #100。新番表两行，保留自绘雪花、花、太阳、枫叶与冬季 一月、春季 四月、夏季 七月、秋季 十月；磁链搜索和预览分列，错误后改名可重试。参考 [B站](https://www.bilibili.com/anime/index/) 开季月、[蜜柑](https://mikanani.me/) 星期、[Carbon](https://carbondesignsystem.com/components/data-table/usage/) 表格。
- MiniMax-M4 官方 high，日志 .dsh/req053/ 下同名 .log，图数及输入/输出 tokens。design 0图 348/6927，visual 4图 4043/3238，season-design 0图 162/843，table-design 0图 112/8000 达上限，table-design2 0图 155/8767，icons 0图 273/4358。采纳圆角原生编辑、两行、表格行高和统一图标线宽。visual-final 4图 3830/1990，修正长文件名省略、选集尾部空行和错误按钮，按来源区分返回和取消。visual-approved 4图 3705/1206 无阻塞。
- D:/MikuTest053 隔离 Release 窗口实机 175% 和模拟 100/125/150%，930 宽明暗无重叠。Desktop --collection-check 53 通过，--collection-ui 175% 明暗本地种子和模拟 RSS → 预览 → 只选缺集 → 改名重试 → 确认传入两集，在下载器边界截获。未启动真实下载或更改安装版。全量与 DSH 固定版本结论见 PR。

## REQ-054 新番更新/下载/双语升级提醒与在追番优先下载

2026-12-30 用户新增，P4（通知体验与下载调度，用户指定优先）。关联 REQ-017、REQ-015、REQ-010、REQ-050、REQ-042、REQ-053。

用户需求：获取到新番同步的时候要有提醒：哪一集在下载、哪一集获取到更新、或新的双语版等新番更新；可用悬浮球/托盘等方式提醒。以及正在看的番优先级下载会高。

**现状（开工前复核）**：REQ-017 已实现新集排序/提醒合并、点击定位下载计划、悬浮球显示同步/排队/下载/暂停/失败；REQ-015 正推进同番历史集双语升级。尚无明确按集提示“哪一集正在下载/哪一集刚获取更新/哪一集获得双语版”，也未见“正在看的番提高下载优先级”的独立策略；实现前先核对现有 `RecentEpisodes.cs`、`EpisodeUpdates.cs`、`FloatWindow.cs`、`TrayMenu.cs`、`Downloader.cs` 与 qB 队列优先级。

**范围与验收**

- **同步新集提醒**：说明番名、集号、来源/版本；一次多集可合并或展开，不逐条轰炸；已有、已忽略、未达基线、只追最新等不误报；重复同步不重复提醒；重启不重放旧提醒；悬浮球/托盘/桌面通知口径一致并可定位对应番/集/下载计划。
- **下载事件提醒**：至少能回答“哪一集在下载/排队/暂停/失败/已完成”；与下载列表/下载计划/侧栏状态一致；可点击定位；并发多任务时提供汇总与逐项可读；保留现有 qB 通知静音与勿扰边界，不重复弹窗。
- **双语升级提醒**：同番历史集回查、双语候选替换/暂存/完成、失败保留原版等节点提示哪集、旧版/新版、字幕组；与 REQ-015 集成并验收；不把“找到候选”误报为“已升级”。
- **正在看的番优先下载**：先明确“正在看”的判定（正在播放该番、选集/详情当前页或最近观看，实现前与用户确认）并固定规则；命中时将其相关待下载集排在普通追番之前/提高调度优先级；不破坏用户手动排序、已单独暂停、失败/已完成/忽略、外部任务和下载器恢复语义；不抢断已开始的原子步骤；无正在看番时回到原顺序；重启后策略一致。
- **实机观察（2026-12-30）**：手动添加文件名含 `- 24` 的单集磁链后，下载列表“集数”列显示为 `01`（标题为第 24 集，且当时仅有一个任务）；这与“哪一集在下载”的诉求直接相关，实现本项时先复现并修复或说明（证据 `.dsh/release-052/evidence/d-app-09-real-download.webp`）。**同日复现与定位**：隔离副本再次添加同一磁链，`state.json` 中任务为 `Episode=1`、`Origin=ManualMagnet`，列表仍显示“集数 01”；`MikanDesk/Collections.cs:198` 对手动选择固定 `Episode=1`，`MikanDesk/Program.cs:385` 以 `j.Episode.ToString("00")` 显示，故所有手动单集/合集任务都会显示 01。新证据 `.dsh/release-052/evidence/t01-manual-magnet-episode-01.png`、`t01-manual-magnet-state.txt`。
- 参考 GitHub 开源项目（Animeko、Kazumi、Jellyfin、Sonarr/Radarr、qBittorrent 队列优先级等）的通知与调度设计并附来源；UI/悬浮球/托盘改动按 REQ-001 实际调用 MiniMax-M4 high 设计/视觉审查，记录模型/effort/截图/tokens/日志；DSH 只读复核 + 隔离测试 + D 盘隔离安装实机截图；不触碰真实用户数据，第二设备可并行验证。

**实现与验收** PR #105。用户确认仅实际播放期间提优，停止后恢复。托盘、浮窗菜单与静音轻提示共用追番动态，本次运行最多 200 条，3 秒合并，区分新集、下载状态、双语候选/暂存/核验/失败与正式升级。单集磁链 - 24 显示 01 已隔离复现并修正，保留原任务键；无法识别时不猜。自动同步与相邻排队任务临时提优，逐步记账复核回滚，重启恢复。播放判定限本应用启动的播放器进程、输出音频会话和对应标题或边看会话；旧进程接管、无音轨、非默认输出或标题无法核实时可能不提优。未改安装版。
- MiniMax-M4 官方 high，.dsh/req054/ 同名日志。design 0 图 148/2819 tokens，采纳非模态独立列表和定位，保留自动升级规则；visual 2 图 2246/579，175% 明暗无裁切，实测补齐两个菜单触发、非模态复用、关闭重开、过滤后定位，支持悬停查看长版本。final 2 图 2266/334 无可见阻塞。D:/MikuTest054 隔离 Release 截图，session.log 本机合成静音播放进程实测播放命中、停止及退出无提优，未验证 PotPlayer/VLC 复用进程。
- --notice-check 隔离覆盖首次快照、基线、忽略、去重、失败、双语、两入口、暂停、手排、外部、重启、丢响应回滚。Feed --public-sample 含真实公开 RSS 与元数据 86 通过，Streaming 131 通过。队列使用模拟下载器，未发起真实下载。Desktop 全量及 DSH 固定版本见 PR。
- 2026-12-30 MiniMax 接手收尾（Codex 额度停机）：补齐「桌面通知」静音开关（追番动态窗口与设置→下载页，两处同步，保存失败回滚）与「跟随任务被单独暂停时继续寻找下一对可交换任务」；修复新增开关与「蜜柑先选集」坐标完全重叠（418,92,208,34），把「蜜柑先选集」移到「设置 → 扩展」页「启用蜜柑扩展」右侧；按 MiniMax-M4 意见把下载页第三列两个开关对齐到列基线 x=434（右缘 626，与换源阈值、保存按钮一致）、扩展页「蜜柑先选集」对齐到第二列基线 x=332；两处开关补悬停提示（关闭后不再弹出桌面通知，仍保留本次运行最近 200 条动态；仅在启用蜜柑扩展时显示，关闭扩展时保留原设置）；新增两条回归断言（第三列开关与步进器同列、蜜柑先选集与路径按钮同列）；使用说明同步。
- 测试：--notice-check 全通过；最终代码全量桌面测试 1767 通过（基线 1761 + 新增 2 条断言 × 3 次调用），日志 .dsh/req054-takeover/desktop-full-fix4.log，最终 head 复测结果见 PR。同一提交在本机 DSH/Codex 桌面自动化进程并行时出现过两次与本次改动无关的焦点类断言失败（悬浮窗动画 DesktopTests.cs:1703、库管理 Enter LibraryManageTests.cs:115），失败点不同且复跑通过，按 REQ-017 已记录的环境干扰处理，未改无关断言。
- MiniMax-M4 审查（默认 high，均为独立只读子会话；截图与日志在 .dsh/req054-takeover/，不入 Git）：
  - 首轮走官方 API 兜底通道：本机 config.yaml 的 defaultModel 指向 custom_provider provider-e2cff3（api.minimax.cn/anthropic），M Plan/Go Plan 订阅通道 12-29/12-30 用量为 0，故首轮实际为兜底通道；MiniMax-M4，high，4 图，会话 mvs_b71fc90b43c544459284bb40172c72ff；input/output tokens 未知（客户端子会话不返回 usage）。发现：第三列开关左偏 28px（必须改，已修）、两处同名开关缺说明（建议改，已补提示）、缺暗色设置页截图（建议改，已补）。
  - 第二轮走 M Plan/Go Plan 订阅通道（minimax/MiniMax-M4，high，6 图，会话 mvs_62f009e3fa19494291652f5cd7b61be3）；该轮一次发送 6 张图，超出 pilot.md「一次 ≤4 张」的限制（已如实记录，终轮按 ≤4 张拆分）；订阅剩余额度接口未提供，用量记未知。发现：第三列左偏（已修）、扩展页左偏 14px（已修）、换源阈值选中项差异（驳回：测试自身暂存改动，既有断言 tabs retain unsaved download settings 通过）、关闭态缺覆盖（已补拍）、隐藏后原值保留（已核实并补提示）、底栏分隔线（暂不采纳）、依赖关系视觉提示（部分采纳，用悬停提示）。
  - 终轮（修复后，M Plan/Go Plan，MiniMax-M4，high，三轮各 ≤4 张，会话 mvs_165aac297c0e48ab9d3bc0411a19ecec / mvs_b6392ccc78f747f49b127860d91d58ca / mvs_9f2db1193f444add8889564e8f3db36a）：A（浅色主路径 4 图）、B（关闭态与切换后 3 图）、C（深色 4 图）均「必须改 无」；像素测量确认两处对齐到位（第三列开关与步进器左缘 762/761、扩展页开关与路径按钮同为 582，残差 ≤1 像素属抗锯齿），B 零阈值比对确认隐藏后无残留、页脚与启用态逐像素一致。
  - 未采纳/后续项：浅色关闭态开关轨道对底色 1.99:1（既有 SwitchBox 样式，全应用共用，本次范围外，建议单独立项）、「打开蜜柑」文字右缘内缩 56px（控件右缘本在 1095 参考线，内缩来自无底色文本按钮的居中字形，既有元素）、设置页内容区两侧窗口边框缺失（既有渲染）、扩展页启用态隐藏迅雷/比特彗星行（ExtensionChanged 明确为设计内隐藏）、追番动态底栏分隔线（底栏已有主按钮分组）。
- DSH 只读复核（headless 隔离入口 `review-dsh.ps1`，无工具、只读、独立会话；材料与回包在 `.dsh/req054-takeover/`，不入 Git）：
  - R1（接手改动轮，base `ed68bed`、head `6dcf301`、材料 Id `216FAD1BA4C91A21552E35AC57DB4FAF04BCD94FA531A450D87E14D846229D6E`，3 文件 8693 字符）：回包校验「材料匹配」，回包后重新 fetch 核对 base/head 未变。发现 1 条（中级）：`MikanDesk/SettingsUI.cs` 保存失败（`prefs.Save()` 抛异常）时 catch 只回滚 `prefs.DesktopNotices`，未回退设置页「桌面通知」开关、未重新调用 `SyncNoticeSwitch()`，页面显示失败的新状态而模型与追番动态窗口仍是旧值。**已采纳并修复**：catch 内回退 `notices.Checked=priorNotices` 并调用 `SyncNoticeSwitch()` 后再抛出；未改异常传播语义（保存失败仍向 UI 线程冒泡）。
  - 回归：新增保存失败断言（把 `library.json` 设为只读后点保存，捕获 `UnauthorizedAccessException`/`IOException`，断言开关与 `prefs.DesktopNotices` 回到已存值、存储未被改动，finally 恢复属性并关闭对话框）；撤掉修复时该断言在 `rejected save rolls the notification switch back to the stored value` 失败（判别性已验证），恢复修复后全量桌面测试 1772 通过（1767 + 新增 5 条），日志 `.dsh/req054-takeover/desktop-full-r1fix.log`。
  - 未处理（本次差异之前既有模式，按「每次只修一个根因」不在本 PR 改）：同 catch 中 `Player`/`Engine`/`MikanEnabled`/`ManualNew`/`Mirror`/`CalendarSource`/`UpgradeBilingual` 未回滚，`autoSwitch`/`floor` 控件未回退界面状态。
  - R1b（接手改动轮，含 R1 修复；base `ed68bed`、head `e5e87b9`、材料 Id `E10213DA547314152C541341509769BCB89DA4DF95F80346549F4E2BD5B1D59F`，3 文件 11253 字符）：结论「所给范围未发现」，并注明缺少 `SyncNoticeSwitch()` 定义与追番动态窗口开关绑定（`MikanDesk/NoticeWindow.cs` 不在材料内）；回包后重新 fetch 核对 base/head 未变（首次 fetch 遇 TLS 失败，重试成功）。
  - R2（通知核心，`EpisodeUpdates.cs`/`RecentEpisodes.cs`/`TrayMenu.cs`，head `e5e87b9`、材料 Id `7161DD79413822956C1579F602DAAB3DEF95C9009F514DB4D13B97B842815A6C`，3 文件 10148 字符）：1 条「高（编译阻断）」，认为 `TrayMenu.cs` 新增的「追番动态」入口调用了未定义的 `OpenUpdates`。**驳回（范围外误报）**：`OpenUpdates()` 在该 head 上定义于 `MikanDesk/NoticeWindow.cs:33`（另有 `Program.cs:171` 气泡点击调用），该文件不在本轮材料内；Release 构建 0 警告 0 错误、全量桌面测试通过。已在补充轮纳入该文件。
  - R3（播放优先核心，`Watching.cs`/`DirectSync.cs`，head `e5e87b9`、材料 Id `3471DC98B55FEB9EC4104D918CAEA3A5A1E8B0B03980E01CB62C7CE175D9DDE9`，2 文件 9445 字符）：3 条发现。
    - 高（已复现并修复）：提优对中一方被单独暂停、且 Raised 已不是当前播放番时，`SchedulePlayback` 直接返回，既不移除该步也不继续，使其他可交换对与新番提优被永久卡住（隔离复现：暂停被提优任务后改看另一番，调度 POST 计数不变）。修复：保留该步并继续尝试当前播放番的提优，同时新增 `OrphansTracked` 守卫——若新交换会使任何仍需恢复的已跟踪对失去相邻关系则本轮跳过，避免产生无人跟踪的残留提优；被暂停任务本身仍不移动。新增回归：无关提优不再被卡住、恢复后仍回到原顺序、会孤立暂停对的交换被跳过（去掉守卫时该断言失败，判别性已验证）。
    - 中（驳回）：只枚举默认 Render/Multimedia 端点，播放器输出到非默认端点时不提优。这是 PR 正文与本条目已披露的保守边界（「非默认输出…可能不提优」）；枚举全部端点会增加误判风险，本次不改。
    - 低（已修复）：`MainWindowTitle.Contains(文件名)` 存在子串误命中（同一进程从 `1.mp4` 切到 `11.mp4` 仍按旧番提优）。改为 `TitleShows`：要求匹配处前后都不是字母或数字，并拒绝空文件名；新增断言覆盖 `1.mp4`/`11.mp4`/`[字幕组] 番剧 - 01.mkv`/`番剧 - 011`。
    - 未处理（设计边界，已披露）：`PlaybackSteps` 为后进先出，栈顶存在暂停对时更早的步骤仍不恢复——撤销非栈顶步骤会使其上的配对失效，需重新设计调度顺序，不在本 PR 范围。
  - 测试：`--notice-check` 全通过（含本轮新增 6 条播放优先与标题匹配断言，该组断言只在 `--notice-check` 入口运行）；全量桌面测试 1772 通过（exit=0），日志 `.dsh/req054-takeover/desktop-full-r3fix.log`。
  - 2026-12-31 用户确认恢复 #105，Codex 在 pc-b 同步 #120。对原分支复测桌面 1772 项通过，通知专项 36 项通过。补测先复现连续提优后邻居转下载导致重启丢失两步记录，再按任务关联保留恢复顺序，允许无关对独立恢复并跳过会破坏记录的候选，收紧标题下划线和小数边界。上文栈顶暂停限制已修复。双语提交丢响应时保留映射并提示待确认，核验返回后复查暂停和任务状态。跨页定位由 DisplayPage 清空筛选。最终版本、测试与 DSH 分包复核结果见 PR #105，日志位于本机 .dsh/req054-resume-20261231010130/。
  - DSH 0.4.1.0 在 fd2a3a4 首次退出 1（unknown），同期系统记录 Wi-Fi 切换。原入口零工具探针通过后 8 包回包均匹配。复现并修正两项：播放标题按完整文件名或无扩展名的全名与常用播放器后缀匹配（自定义标题可能不提优），新消息插入按对象保留选择和滚动锚点。其他意见逐项复验见 PR。参考 [mpv master 标题选项](https://github.com/mpv-player/mpv/blob/master/DOCS/man/options.rst) 的可变标题边界、[qB 5.0.3 队列报告](https://github.com/qbittorrent/qBittorrent/issues/22296) 的队列异常场景。Windows 本机独立 Release 副本，合成静音播放器标题 Episode 06.mkv - PotPlayer，播放命中 302、停止及退出均无命中。通知专项 44 项通过。未验证真实播放器自定义标题或真实 qB 丢响应。
  - 交互补验：本机 MiniMax Code 3.1.31.268 默认 custom_provider，订阅无已核准自动入口（CLI 限固定探针），官方 API api.minimax.cn/anthropic MiniMax-M4 high，设计 0 图 282/1012 tokens，采纳保留首项与滚动位置，不加跟随开关；同版 175% 明暗 2 图 2247/691 tokens，详情、开关及定位无必须修改项。日志同上目录 m4-interaction.log、m4-final.log、player.log、fixed.log。最终提交复核另见 PR。
- **2026-12-31 用户补充与最终口径**：默认非模态，更新提醒静音、渐隐并自动关闭，取代上文系统气泡方案。发现新集或核验切换成功才显示右下角轻提示。3 秒内合并，30 秒内不再重复弹出；显示 3 秒后用 0.5 秒渐隐，禁用动画时直接关闭。普通下载完成、暂停、失败、双语候选等仅写入追番动态。系统不接受提醒或已打开动态时不弹、不补播。卡片不抢焦点、点击穿透，从托盘或浮窗打开动态并定位；保留「桌面通知」开关，不改用户显式 qB 设置。
  - 参考 [MaterialDesignInXaml master SnackbarMessageQueue](https://github.com/MaterialDesignInXAML/MaterialDesignInXamlToolkit/blob/master/src/MaterialDesignThemes.Wpf/SnackbarMessageQueue.cs) 的短时队列、[WPF UI main SnackbarService](https://github.com/lepoco/wpfui/blob/main/src/Wpf.Ui/SnackbarService.cs) 的超时、[Fluent 2 Toast](https://fluent2.microsoft.design/components/web/react/core/toast/usage/) 的无需操作自动关闭。两库均面向 WPF，复用已有 WinForms Glass、ThemeFade、[系统提醒状态](https://learn.microsoft.com/windows/win32/api/shellapi/ne-shellapi-query_user_notification_state)及[分层窗口穿透](https://learn.microsoft.com/windows/win32/winmsg/window-features)，不引入外部代码或素材。
  - 同上官方 API 兜底，MiniMax-M4 high 设计 0 图 137/1659 tokens，采纳 320×76 非激活卡片、3 秒展示及减少动画；采用全局节流，勿扰后不补显。175% 浅暗 2 图首次 394/5000 tokens 达上限无正文，提升上限复核同版 2 图 376/158，无必须修改。日志 m4-quiet-design.log、m4-quiet-recheck.log。实测 Show() 抢焦点后改用 SWP_NOACTIVATE，专项 56 项通过（含前台窗口、指针穿透、渐隐、自动销毁、下载完成不提醒）。DSH 在 ea0d0e2 提示屏蔽任务残留提优记录，先复现再修复，移除记录且不移动用户排除的任务。最终验收见 PR #105。

## REQ-055 AI 误删事故与操作安全防护

2026-12-30 用户新增，**P0 级安全规则（仅规则维护，不入产品队列）**。关联 REQ-026、REQ-040、REQ-052。

**事故与证据**：2026-12-30 上午，开发机 DSH 后台任务在创建隔离测试环境时把临时目录赋给 `$home`，随后对 `$home` 执行递归强制删除。PowerShell 变量名不区分大小写，`$home` 与只读自动变量 `$HOME` 是同一个变量；赋值失败后脚本没有停止，实际删除了真实 Windows 用户目录中的大量文件，包括 DSH/Codex 原生会话、多个应用安装和开发配置。已从 DSH 进程内提取到原始命令和报错，并经 Windows 卷影副本恢复；事后以独立备份完成还原校验。公开同类报告：[DSH #16129](https://github.com/deepseek-ai/deepseek-harness/discussions/16129)（`$home` 赋值后 `Remove-Item` 删除真实用户目录）、[#10137](https://github.com/deepseek-ai/deepseek-harness/discussions/10137)（Windows 用户目录递归删除）、[#16657](https://github.com/deepseek-ai/deepseek-harness/discussions/16657)（更新时递归删除安装目录），以及 [Linux.do 用户反馈](https://linux.do/t/topic/3228669?page=2)。Codex 侧聊核对其自身会话当时为 `danger-full-access`、命令免审批，并指出 Codex 同样可能写错 PowerShell 命令；本项据此以防误删为主，不改变用户既有的完全访问开发方式。

**要求**：用户明确当前仍以完全访问模式开发为主，**本项不修改任何权限、审批策略或客户端配置**；防护以规则、运行时拦截和可恢复备份为主，不能只靠提示词。开发机的 DSH、Codex、MiniMax 三个工作区已写入相同的 4 条基础防误删规则；本 PR 将其同步到本仓库，并补充“保持既有权限/守卫不豁免”等说明与需求记录。

- **保持既有权限**：不擅自把完全访问改成工作区只写或调整审批策略，不改用户、DSH、Codex、MiniMax 的权限配置；防误删依靠规则、守卫和备份，不以降低权限为交付或验收前提。
- **文字规则**：根 `AGENTS.md` 增加“Windows 防误删（包括完全访问模式）”短规则，覆盖 `$HOME`/`$home` 赋值、递归清理范围、临时目录边界、绝对路径/重解析点核对、批量删除前的备份与用户确认、不得把提醒当作运行时拦截；对 Codex、MiniMax、DSH 一律生效。
- **运行时拦截**：DSH 使用 [dsh-shell-dcg 0.3.0](https://github.com/joonokon/dsh-shell-dcg) + [DCG 0.17.0](https://github.com/Dicklesworthstone/destructive_command_guard)，`failClosed`，判定引擎异常时拒绝执行。2026-12-30 用 DSH 0.4.1-alpha.1 的 `danger-full-access` + `never` 隔离验证：事故完整 737 字符原命令、`$home` 递归删除片段、单独递归删除命令均被拒绝（Critical），正常查询放行，被拒命令未到达执行端；正式日志已有实际拒绝记录。该守卫只覆盖接入的 DSH 会话，Codex/MiniMax 不能假设有同类拦截；重启后须确认 Shell 守卫就绪，未就绪时不要以完全访问执行清理。
- **独立备份**：开发机用 [restic 0.20.0](https://github.com/restic/restic/releases/tag/v0.20.0) + [resticprofile 0.35.0](https://github.com/creativeprojects/resticprofile/releases/tag/v0.35.0)，SYSTEM 计划任务写入、日常账户只读；AI 数据计划每 15 分钟、项目每小时、个人文件每日（关机或错过任务时实际间隔会拉长）；分层滚动保留（AI 为 16 个 15 分钟、24 个每小时、7 个每日、4 个每周、3 个每月；项目与个人按层级减少）。2026-12-30 的 17/18 份模拟快照测试观察到 restic 会额外保留最早时间点；这是快照数不足以填满各层时的行为，不是长期保留保证。容量保护：仓库达到 50 GiB 暂停新增（每轮开跑前检查，单轮可能略微超出）、D 盘剩余低于 40 GiB 提醒、低于 25 GiB 暂停；备份失败或源数据大降不淘汰旧版本。已注册开机锁恢复任务并手工连续验证两次（尚未经真实重启验证）；每周抽检（5% 数据包，非全量）与 `prune`；还原演练情况：首轮备份对 DSH 搜索库（125 条会话索引）与 Codex 历史库（14,382 条记录）执行 SQLite 完整性检查；卷影副本恢复的 126 份 DSH 与 296 份 Codex 文件（共 422 份）与快照清单 SHA-256 一致；后续快照还原核对了 129 份 DSH 原生会话与 298 份 Codex 会话文件（以上为文件数统计，不等同于会话数）。日常账户只读，但管理员权限进程仍可改动备份库；备份与系统同盘时仍有硬件风险，建议另备独立移动硬盘或不可变快照。

**仓库边界**：本仓库只固化通用规则与需求记录；主机级守卫、备份库、密钥、日志、本机路径和人名不入 Git，由各开发机单独维护。上述部署数字与验证范围是开发机 2026-12-30 的实测/计划记录，不是所有电脑或产品安装包自带能力。

**验收**：规则与本条一致、可执行、无“已装守卫/有备份即可放宽”的绕过表述；本 PR 仅文档/规则，不改产品源码、安装器、队列、路由或主控；`git diff --check`、`.team/relay/test.ps1`、无 `-Agent` 的 `check.ps1` 通过；独立只读复核无阻塞后合并。

## REQ-056 发布节奏、版本通道与可用版本同步

2026-12-30 用户新增，P3（工程/发布流程优化，用户指定优先）。关联 REQ-024、REQ-041、REQ-043、REQ-052、REQ-040。用户指出“可用的版本落后开发版太多”，要求先调研 GitHub 与论文等“什么时候 release”并更新需求。**本轮仅调研并新增要求，不构建、不发布、不部署、不改变版本号/README/队列/产品代码；实施另按排期/发布任务。** 调研、来源、对比与发布清单见 [release-cadence.md](workbench/docs/release-cadence.md)。

**现状（2026-12-30 21:47 Asia/Shanghai 只读核对）**：`v0.4.12-test.2` 由 main `500195a`（19:48）构建、20:24 发布；当前 main `5f628d4`（21:41）；构建后已增 43 个提交、11 个合并 PR，其中用户可见变更含 REQ-015（#95）、REQ-011（#97）、REQ-053（#100）；README 仍推荐 test.2 且注明未含 REQ-015/011（REQ-053 在其构建后合入）；GitHub Releases 只有 3 个 prerelease，无稳定版；版本号仍 `0.4.12`；REQ-052 是一次性可用 Wizard/实机验收任务，REQ-043 仍“暂不建议外测”，REQ-041 自动更新未上线；仓库无固定发布节奏/发布清单/变更分级/发布门禁。

**要求**

- **发布列车**：默认每周一班稳定版（固定窗口，如每周日或周一晚 Asia/Shanghai，最终由维护者固定并公示）；每个稳定周期内至少一次 beta/RC；P0 修复 24 小时内、P1 修复 48 小时内 hotfix（从修复合并或确认需要发布起算，仍走 PR、独立复核与检查，不因紧急跳过）；无用户可见变更不发空版。首个补发：规范启用后 48 小时内发 beta/RC、7 天内发首个稳定版；因构建/在途修复/P0-P1 阻塞时记录原因、阻塞项和预计日期，阻塞解除后立即补发。
- **通道**：`beta`（GitHub pre-release，自愿试用/预发布）与 `stable`（GitHub latest，推荐普通用户）；`main` 不是分发通道；暂不增加 nightly；自动更新上线前发布页必须说明需手动下载。
- **落后度预算（试行指标）**：两次稳定版发布间隔 ≤7 天（无用户可见变更的窗口可跳过），且自上一稳定版以来的用户可见合并变更 ≤15 个；两次 beta 发布间隔 ≤4 天 / ≤8 个变更；超过则提前下一班或加发 beta；预算不得替代门禁。容量不足可临时降为双周稳定 + 每周 beta，必须记录原因/恢复条件，不得无限期停发。
- **门禁分层**：beta/RC：干净 main 固定 SHA、Release 构建 0/0、相关自动化测试、隔离安装/启动最小冒烟、记录未覆盖项；不要求完整 REQ-052 矩阵。稳定版：与 beta 同一候选/优先同一资产（哈希一致；重建须重跑冒烟）、安装→启动→保留数据更新→卸载（隔离副本）、按变更风险的核心路径抽测、无与候选相关或新引入且未解决的 P0/P1（既有已知且不影响候选的 P1 记录理由后不阻塞）、beta soak ≥2 天、README/发布说明/校验值/已知问题/回滚链接就绪。hotfix：聚焦回归 + 最小升级/回滚冒烟，可省 soak，不可省构建/回归/说明。完整极端/真实矩阵按里程碑/重大风险变更执行，或按 REQ-052 另行安排，不作为每次发布的强制前置。
- **版本与资产**：SemVer 2.0.0；**首个稳定版（2026-12-31 用户决定）固定为 `0.3.9`（tag `v0.3.9`）**；此前所有版本（含最早的 0.3.9 测试版、`0.4.12-test.1`、`0.4.12-test.2`）均为测试版，不计入稳定版序列；旧“`0.5.0` 系列”建议作废。预发布用 `0.3.9-beta.N`/`0.3.9-rc.N`，构建元数据带提交 SHA；tag/资产不可复用、不覆盖；README/使用说明/ProductVersion/Release 页一致（REQ-024）；稳定版发布后 README 只推荐最新稳定版，beta/历史测试包单独说明；`0.4.12-test.2` 保留为历史测试包，不再作为当前推荐稳定版。从 `0.3.9` 起后续版本按 SemVer/维护者决定递增，不再使用 `0.4.12-test.N` 作为长期预发布命名。发布说明按 Keep a Changelog 分类，写新增/修复/变更、已知问题、升级/回滚、校验值、提交/日期；不直接贴 git log；Release Please/Conventional Commits 以后可选，不强制本次引入。
- **外测通知分离**：REQ-043 的“可邀请少量用户测试”仍是更严格的对外试用门禁；常规 beta/stable 发布不自动满足 REQ-043，也不得用“已发布”替代外测通知证据；反之 REQ-043 未满足不阻止按本要求发布 beta/稳定版（但需如实标注已知问题/证据边界）。
- **发布角色与记录**：单写者；发布清单（见调研文档 3.4）；构建/安装/资产核对、发布页回读、README/台账更新、回滚/撤回记录；不自动发布/自动部署/新增常驻服务/凭据入 Git；自动更新遵循 REQ-041 并兼容通道/版本/签名。
- **度量与试行**：试行 4 周，记录发布频率、合并到稳定版提前期、每班用户可见变更数、失败发布率（7 天内 hotfix/回滚/撤回）、恢复时间、回滚次数、安装/升级冒烟结果、已知问题与反馈；按 DORA 吞吐/不稳定度口径复盘；若每周稳定导致失败率/返工上升，降为双周稳定 + 每周 beta；稳定则继续/再评估。不采集未经同意的遥测。

**验收**：首次执行发布任务时按本要求产出至少一班 beta/稳定版（或记录阻塞）；发布页/README/版本/校验值/回滚/已知问题一致；发布清单与度量记录入台账/发布记录；不越过单写者、PR、独立复核与检查；不把完整矩阵/外测门禁当每次发布前置，也不无门禁发布；本 PR 仅调研+需求，不改产品代码/安装器/版本/README/队列/AGENTS/NEXT。

**2026-12-31 用户决定（版本号）**：首个稳定版版本号固定为 **`0.3.9`**；此前全部版本（0.3.9 测试版、0.4.12-test.1/2 等）均算测试版，不计入稳定版序列；没有其他原因。该决定仅更新需求与发布规则；`MikanDesk.csproj`、`使用说明.txt`、README、安装包与 Release 版本在 0.3.9 发布 PR 中由写手同步，本次不改产品代码/版本号/README/队列。

## REQ-057 MiniMax 视觉审查通道优先级：M Plan/Go Plan 优先，官方 API 兜底

2026-12-30 用户新增，**规则维护（不写产品队列）**。关联 REQ-001、REQ-040、REQ-046、REQ-052、REQ-055、REQ-056。用户明确：**MiniMax-M4 的 UI/视觉审查先使用 M Plan/Go Plan 订阅额度；只有 M Plan/Go Plan 额度不够了，才调用官方 API**。本条取代此前“只走官方 API、不得走 M Plan/Go Plan”的现行规则；历史记录保留，不追改既往报告/台账。

**要求**

- **第一优先 M Plan/Go Plan**：通过本机官方 MiniMax Code 客户端/CLI 使用已登录订阅额度，模型固定 `MiniMax-M4`，正式设计/合并前审查 `high`（快速初筛 medium，max 仅复杂多屏/多约束且 high 不足，low 仅 Probe/极简）；记录实际客户端/会话、模型、effort、截图数/主题/DPI、可得用量/额度、发现、采纳/驳回与日志或会话路径，缺失写“未知”。不用 M3 / M3.1-Flash / M4-Highspeed 等替代 M4。
- **第二优先官方 API 兜底**：仅当 M Plan/Go Plan 额度不足或不可用时，才用 `.team/relay/minimax-review.ps1`（读取 `%USERPROFILE%\.minimax\config.yaml` 的官方 `api.minimax.cn/anthropic` custom provider，`MiniMax-M4`、`high`）；回退前记录额度不足/不可用证据，回退后记录 endpoint、input/output tokens、截图、发现、采纳/驳回与日志；不得静默切换，不得混写两种通道的用量口径。
- **共同要求**：先给目标/尺寸/交互限制比较布局，再用同版脱敏截图审查；只发送脱敏同版截图与界面状态，不传仓库/账号/订阅/日志/用户数据；不打印/保存/提交官方 API Key 或 MiniMax Code 订阅令牌，不提取客户端令牌，不把订阅令牌复制进官方 API 配置；截图与响应/会话日志放 gitignored `.dsh/`。不得用 owner 自查冒充 M4 审查。
- **回退 owner 复验**：只有 M Plan/Go Plan 与官方 API 兜底都实跑失败（含 M Plan/Go Plan 额度不足且官方 API 缺配置/Key、HTTP 错误、超时、输出截断重试失败）才允许 owner 用同版截图复验，并记录实际命令/通道、额度或错误摘要、重试与缺口；不得以“未尝试/额度未知”跳过。
- **文档同步**：`AGENTS.md`、`.team/NEXT.md`、`.team/relay/pilot.md`、`review.md`、`relay/README.md`、`.agents/skills/miku-clients/SKILL.md`、`.team/workbench/docs/minimax-ui-review.md` 同步改为 M Plan/Go Plan 优先、官方 API 兜底；`minimax-review.ps1` 保留为官方 API 兜底入口，M Plan/Go Plan 具体入口以本机实际验证为准；旧“只走官方 API/不得用 M Plan”的 2026-12-29 段落标为历史，不再作为现行规则。
- **边界**：保持既有权限/审批配置不变；不把“额度不足”当默认假设，也不得为了省额度改用其他模型；REQ-052 的 E 项在测试时因 pc-a 缺官方配置未执行，本规则更新不追改已发布报告，后续补测按新优先级如实记录实际通道。

**验收**：当前规则与入口文档无“只用官方 API、禁用 M Plan/Go Plan”的现行表述（标注历史或既往记录除外）；调用记录能区分实际通道、模型、effort、截图、用量/额度、发现与日志；`minimax-review.ps1` 仍作为官方 API 兜底可用；本 PR 仅规则/文档与需求记录，不改产品代码、安装器、队列、路由或主控；`git diff --check`、`.team/relay/test.ps1`、无 `-Agent` 的 `check.ps1` 通过；独立只读复核无阻塞后合并。

## REQ-058 设置「网络与代理」入口/页面与默认可用原则

2026-12-30 用户新增，P5（体验/可理解性，用户指定新增；不改变联网、代理与暂停行为）。关联 REQ-001、REQ-023、REQ-050、REQ-052、REQ-057。用户原话：“更新需求。网络与状态按钮意义不明。调研一下，推送一下需求。看看怎么安排这个功能之类的。”随后澄清：“我说的是网络与代理设置里面的网络与代理按钮。及其里面的显示内容过于复杂之类的，我也看不懂，也不知道在说什么，感觉有点乱七八糟的。” **范围仅限设置里的「网络与代理」入口与显示内容；下载列表「状态」列不在本项范围。2026-12-30 首轮 PR #112 已登记 REQ-058 并入队；当日用户进一步拍板：① 设置里新增独立「网络」页；② 页名「网络与代理」；③ 默认可用、不影响配置——一般在系统侧开系统代理或虚拟网卡都可以，不开也可用，有没有公网 IP 都可用；④ 接受「一句话状态 + 严格暂停开关 + 查看技术详情（默认收起）」三层；⑤ 属 UI 问题，按规范安排优先级（维持 P5，排 REQ-054 之后）。本次 PR 只更新需求与调研文档，不改产品代码、不改队列；实施另按队列排期。** 调研、对照与方案见 [network-status-clarity.md](workbench/docs/network-status-clarity.md)。

**现状（2026-12-30 main `adeaa52` 只读核对）**：

- 入口：`设置` 窗口左下按钮，标签随状态在「网络与代理」与「网络 · 严格暂停」间切换（`MikanDesk/SettingsUI.cs:97-100`），点击弹出 MessageBox。入口名像代理配置页，实际是只读状态 + 严格暂停开关 + 技术说明；按钮名同时承担状态与动作。
- 弹窗：标题「网络与代理」，正文约 8 行技术说明（7 个非空行 + 1 空行）（`NetworkRecovery.cs:46-60`）：「非计量 · Wi-Fi 已连接（热点可能未标为计量）／元数据和检索按来源使用系统代理或直连。内置控制仅走本机。／qB 代理 未配置 · BT 开关 关 · Peer 开关 关／网卡绑定 无 · 地址绑定 无／开关仅在代理生效时适用。Tracker、DHT、Peer 和 Web Seed 的实际出口未知。／VPN、TUN 和外部下载器需单独检查。直连可能向节点暴露出口 IP。／限速可在主窗口选择。严格暂停不控制外部下载器或其他程序。／解除严格暂停？已暂停任务仍需手动继续。（保存后生效）」；按钮只有「是(Y)」「否(N)」，默认「否」。
- 生效路径：弹窗回答「是」只改设置窗内的草稿，还必须回设置点「保存」；设置窗「取消」则不变；同时改 RSS 绑定会被要求分开保存（`SettingsUI.cs:101-110`、`NetworkRecovery.cs:62-77`）。用户需要跨两个窗口确认同一件事，且「是」的对应动作要自己对照上一句。
- 实测证据：`.dsh/release-052/evidence/t08-network-policy-dialog.png`（弹窗原文，2026-12-30 22:22 实机）、`t08-invalid-proxy-strict-pause.webp`（严格暂停时主界面侧栏「严格暂停 · 见设置」、底部「已全部暂停 · 外部任务请在对应客户端暂停」、顶部禁用「继续全部」，`Program.cs:88-105`、`GlobalPause.cs:2-13,83`）。
- 术语堆叠且无解释（计量/元数据/检索/按来源/系统代理/直连/内置控制/qB/BT/Peer/网卡绑定/地址绑定/Tracker/DHT/Web Seed/VPN/TUN/出口 IP），重要风险埋在段落中段，真正的问题与后果在末句；「限速」等无关信息也在同一段。技术信息本身是 REQ-023 已确认的安全边界，不能删除，只能分层与改写。

**调研（详见调研文档；2026-12-30 只读核对）**：

- 开源动画/追番/下载器与系统设置的做法：Kazumi「网络设置」页按用途分组（番剧条目加速、规则仓库镜像、图片加速；启用代理与代理配置；每项写默认值与用途）；AutoBangumi 代理 6 字段（启用默认关/类型/地址/端口/用户名/密码），明确用于 RSS、搜索源、TMDB、Bangumi、LLM 等外部服务；ani-rss 代理设置先讲范围（仅影响程序访问外部网站与 API，不改本地文件与下载器挂载路径，仅 HTTP 代理）与受影响服务，再给主机/端口/鉴权/按域分流/连通性测试；Animeko「设置→网络→全局代理设置」提供禁用/系统/自定义三模式并说明只影响数据源请求；qBittorrent 5.3.1 在 Connection 内设独立 Proxy Server 分组，Type/Host/Port/认证 + 每个用途带说明的复选框；Windows 11「网络和 Internet → 代理」分自动代理设置与手动代理设置，每行只显示简短状态，点「设置」再编辑。
- 设计原则：NN/g 渐进披露（「Progressive disclosure defers advanced or rarely used features to a secondary screen, making applications easier to learn and less error-prone」；首屏只留少数最重要选项）；NN/g 技术术语相对性（同一词对作者有意义、对读者可能毫无意义）；Microsoft Windows UX 命令按钮/确认指南（具体自解释标签、动词开头；需要更多信息/确认的命令加省略号，仅打开独立设置页的入口不加；不要用命令按钮设置状态；确认理由显而易见时优先具体回应、否则用是/否，不用确定/取消替代；默认安全项）；NN/g 系统状态可见性。
- 结论：先回答「当前怎样、这里能做什么、点下去会怎样」，再给控件；严格暂停用独立开关/动作与白话说明；技术细节放二级「查看技术详情」或使用说明；入口恒定命名；用具体动作按钮与单一明确的生效路径。

**要求**

- **入口（已确认）**：设置分类新增独立「网络」页，页内标题/入口名「网络与代理」（独立设置页入口不加省略号）；不再保留底部「网络与代理 / 网络 · 严格暂停」按钮及其弹窗；状态另以独立文字/徽标显示，不随状态改页名。页签位置与版式由 MiniMax-M4 按 REQ-001/REQ-057 比稿后定（建议置于「下载」与「扩展」之间）。
- **默认可用、不要求配置（用户 2026-12-30 明确）**：不要求用户开启系统代理、虚拟网卡/VPN 或拥有公网 IP，也不自动修改系统代理/VPN/网卡配置；无论系统侧开系统代理、开虚拟网卡/VPN，还是都不开、有没有公网 IP，应用默认都能正常使用（检索、下载、同步等）。页面只展示状态和提供严格暂停开关（默认关闭），不把「未配置代理」「无公网 IP」显示成异常、错误或必须处理的提示，也不弹阻断式引导。
- **首屏信息层级（用户已确认接受）**：默认只显示三层——① 一句话状态（网络：Wi-Fi 已连接/非按流量计费等，检测不到写未知；严格暂停：未开启/已开启；内置下载器代理：未设置或类型；未开代理/虚拟网卡不算异常）；② 严格暂停开关或主按钮 + 2–3 行白话说明（开启会停止内置下载、阻止添加/启动/自动检索/登录恢复；不影响外部下载器及其他程序；解除后需手动「继续全部」）；③「查看技术详情」折叠入口。技术细节（计量/Wi-Fi 判定、qB 代理类型/主机/端口、BT/Peer 开关、网卡绑定/地址绑定、元数据/检索走系统代理或直连、内置控制仅走本机、Tracker/DHT/Peer/Web Seed 出口未知、VPN/TUN 单独检查等）默认收起，保留原词并配白话解释，不删除任何安全边界提示。
- **隐私与边界提示**：直连可能暴露公网 IP、严格暂停不控制外部下载器、外部下载器需另行暂停、解除严格暂停不自动恢复下载等，用白话放在用户做决定的位置附近（这些提示只说明风险，不要求配置代理或公网 IP 才能使用）；限速提示归位到限速处或使用说明；保留 `使用说明.txt` 同步更新。
- **动作与生效**：不用「是(Y)/否(N)」；严格暂停用开关或具体动作按钮（如「启用严格暂停」「解除严格暂停」，需要取消时用标准「取消」），默认聚焦安全项；同一个动作一次明确确认即生效并回显结果，不再要求回到设置窗口再点「保存」（或在本页只有一处明确「保存」，不得跨窗口二次确认）。
- **不改变行为与边界**：严格暂停触发条件（含 qB 代理无效自动触发）、qB 调用、暂停集合、登录恢复、解除后手动继续、网络/代理判定与隐私边界全部不变（REQ-023、REQ-050）；不新增联网探测、遥测、代理写入或测速；不改安装器；不夹带 REQ-052 三项已确认功能缺陷与下载列表「状态」列改版。
- **可访问性与一致性**：按钮/开关的可访问名称、描述与提示同步改白话；键盘可达；`使用说明.txt` 与界面用词一致；不得把安全边界删没。

**排期与安排**：P5（用户 2026-12-30 确认属 UI 问题，按规范自由安排优先级）；REQ-058 已由 PR #112 追加到 `queue.json` 的 `next` 末尾，登记时顺序 `[REQ-052, REQ-054, REQ-058]`（排在 P4 新功能 REQ-054 之后；当时不改队列）。**2026-12-31 更新**：REQ-052 收尾移出后，queue next 为 `[REQ-054, REQ-058]`；PR #105 已按用户指示关闭未合并（评论 8227686109），其移除 REQ-054 的 queue 变更未生效、不再存在在途冲突；REQ-054 当前暂不继续，后续是否调整队列由用户/分支 owner 决定。**本轮只更新需求与调研文档，没有开始写代码**；实施时另起分支/PR：新增独立「网络」页 + 三层信息 + 白话文案 + 具体动作按钮 + 生效路径 + 测试 + 使用说明；先按 REQ-001/REQ-057 做 MiniMax-M4 版式/文案比稿与视觉审查（M Plan/Go Plan 优先、官方 API 兜底），再按 REQ-040 严格只读 DSH 复核、隔离实机（明暗主题与 100%–200% DPI、高对比）验收。

**验收**：设置中新增独立「网络」页，页内标题/入口名「网络与代理」，不再残留底部「网络与代理 / 网络 · 严格暂停」按钮及其是/否弹窗；页内默认三层（一句话状态 + 严格暂停开关/说明 + 默认收起的「查看技术详情」）；状态不随状态改页名；无「是(Y)/否(N)」弹窗，一次明确确认生效。用户不看使用说明能答对：这个页面能做什么；当前是否严格暂停；开启/解除后会发生什么、不影响什么；解除后是否要手动继续下载；直连/代理/外部下载器有什么风险边界。**默认可用**：在（a）不开系统代理、不开虚拟网卡/VPN、无公网 IP；（b）系统侧开系统代理；（c）开虚拟网卡/VPN 三种环境下应用均可正常使用，页面不要求配置、不报异常、不自动改系统网络设置，严格暂停默认关闭。首屏不出现未解释的 qB/BT/Peer/Tracker/DHT/Web Seed/TUN/计量/网卡绑定等术语；技术折叠区与使用说明保留全部既有安全边界；严格暂停/全部暂停/代理无效触发/解除后手动继续等行为无回归（相关 NetworkDialog/UiState/Desktop 测试通过并新增断言）；多 DPI/主题/高对比截图、M4 审查记录（通道/模型/effort/截图/用量/日志）与严格只读 DSH 复核通过；PR 记录检查与实际结果。

**2026-12-31 实施更新 · [#121](https://github.com/KagaMiku39/miku-bangumi/pull/121)**。前述 #105 关闭为历史状态，已合并至 `76e7b16`。pc-b Codex 在原分支完成实现 `c1b386d`，按用户明确指示将两个本机不具备的环境单列外验，完成本地范围并移出队首。REQ-028 保持暂停。最终提交复核、检查与合并以 PR 回读为准。未部署。

- 沿用[网络设置调研](workbench/docs/network-status-clarity.md)与[网络测试依据](workbench/docs/network-recovery.md)。新增网络页，详情展开保留开关和生效提示，跨页统一保存、撤销和取消。保留代理类型、开关和绑定状态，按既有隐私边界隐藏具体端点。未改联网、暂停集合、外部下载器和代理配置。
- Release 零警告，Desktop 1772、Downloader 42 通过。首轮 PlaybackPathTests:104 的联接夹具在较长临时路径失败，换与旧基线等长的新目录通过，保留 full.log 和 full2.log。96/168 DPI 明暗与对比夹具、96 DPI Windows Sandbox 真高对比断网、100%–200% 五档文字测量通过。展开、最长状态、切页撤销、取消、保存和解除不自动继续均检查。中间档和 200% 仅测文字。
- MiniMax Code CLI 0.9.3 订阅未列 M4，额度未知。官方 API `api.minimax.cn/anthropic/v1/messages` MiniMax-M4 high，设计 0 图 143/4079、初审 4 图 2997/4465，日志 `.dsh/req058-codex/{design,visual}.log`。采纳独立页、开关常驻、保存禁用、选中标记和按钮主次。复审 4 图 3033/2984 无阻塞，保留已有待解除文字与键盘焦点反馈。
- 证据根 `.dsh/req058-qiu/`，含 m4.log、ui.log、96.log、sandbox-out、dpi-metrics.log、down.log。DSH 0.4.1.0 严格只读三包 A/B/C（.packet、.reply、.warn）核对实现版本。复验 repro-A/B/C.log：清空输入不会解绑，入口见 SettingsUI.cs:104，[qB 5.3.1](https://github.com/qbittorrent/qBittorrent/blob/release-5.3.1/src/webui/api/appcontroller.cpp#L253) 使用字符串枚举，非字符串安全回落未知。测试从运行态开始亦在解除前正确预置暂停。最终 head 重新冻结，结果记录在 PR。
- TUN 实网通过的范围为公开元数据。默认、禁用 HTTP 代理、显式本机代理三路访问 Yuc 与蜜柑 RSS 共六次 200，YucFeed.Read 独立冷缓存各 76 条且在线，见 net.log、real-feed.log。两站实际均经 TUN。未改主机网络。联网沙盒被自动审批拒绝，无已验证独立出口。以下两项均未实网通过，第二台设备使用证据根内 `verify-c1b386d.zip` 的 README（本机已试跑），独立临时目录回收脱敏环境、DPI、界面、feed.log、rss.log，补测公开样例检索、同步与授权样片短时下载，回填 PR。
  1. **待外部验证 A**。无公网地址、关闭 TUN/VPN 和系统代理。需第二设备原生直连环境，确认无代理环境变量干扰、无需配置仍能使用且不改配置。
  2. **待外部验证 B**。关闭 TUN/VPN、仅 Windows 系统代理。需第二设备现有系统代理环境，确认检索随系统代理、内置控制仍只走本机，严格暂停解除后仍需手动继续。
- #121 补测。DSH 对 676b021 的 A/B/C 结果及回包见 final/。取消绑定即关窗，保存后重开会重建页。采纳 C 包建议，在真实取消和跨页一次保存后检查两页持久化、重开状态和 96 DPI 文字初始化。96/168 DPI 均通过，见 verified/。仅更新测试，外验包对应的产品源码不变。

## REQ-059 新番页与「追番并选集」未显示自动同步已获取的第 12 集

2026-12-30 用户报告，2026-12-31 按指定顺序排在 REQ-058 后。P1 漏集风险，已复现已有任务被隐藏（下见 #123）。Windows 上「乱世千金倪亚」在新番页及右键「追番并选集…」均只显示 11 集，同一订阅已自动获取第 12 集。原安装版本和当时来源响应未知。手动核对、补集受阻，可暂查自动同步记录及本地库，不手动重下。仅此现象不能证明第 12 集下载失败。

- 查重：[REQ-014 / #43](https://github.com/KagaMiku39/miku-bangumi/pull/43) 已修复 NYAA 简繁内封的全名连写过滤，此次需要核对手动与自动路径是否使用同一候选。关联 REQ-008、010、011、016、052。GitHub 与台账未发现相同在途项。若证实同一根因，回链原条目，不重复修补。
- 复现：独立配置、同一时间及字幕偏好，比较新番页字段、手动选集和自动同步的来源、条目和集号。分别模拟无任务、已有第 12 集任务、已入库、重启及缓存冷热，追到首个差异。检查解析、去重、基线和已有过滤。不能复现则保留待调查和缺失证据。
- 验收：同一可用来源下应能核对第 12 集及已有状态，区分更新进度与可选集数。重复操作、重启和部分来源失败不得新增重复任务、重下或改动已有文件。只处理已证实的一个根因，保留 REQ-028 暂停，不夹带下载策略调整。

- 2026-12-31 pc-b Windows、.NET 10、175%，[PR #123](https://github.com/KagaMiku39/miku-bangumi/pull/123)。参照 [Sonarr 47a64489 既有文件](https://github.com/Sonarr/Sonarr/blob/47a64489a6ae17e73057a2b7b5fb7970b8b16323/src/NzbDrone.Core.Test/DecisionEngineTests/AlreadyImportedSpecificationFixture.cs) 和 [合集误识别 #9364](https://github.com/Sonarr/Sonarr/issues/9364)，分开验证候选、既有记录、选集与提交。只取 [NYAA RSS](https://nyaa.si/?page=rss&c=1_0&q=Kyouran+Reijou+Nia+Liston) 元数据。Prejudice-Studio 简繁内封 1080p 同一响应，别名冷、热均解析 12、11，基线 11 自动选中 12，旧版一旦存在第 12 集任务，ManualChoices 在弹窗前移除它，只剩 11。复现了该机制，无法还原报告当时的全部来源。新番卡片显示星期和播出时间，不代表可选集数。
- 只改显式选集，按来源返回的集号去重并标记「已有」（存在任务或记录，不承诺下载完成），全选排除已有，最新集已有时禁用对应按钮，提交再核对。来源完全缺失时不推测集号。自动同步、全集和下载策略不变。独立配置以真实 RSS 解析后模拟入队，两次独立进程均显示 12 已有、全选只返回 11。原例日志在任务树 .dsh/req059/real.log、live.log，隔离探针 Probe.cs。旧版回归失败见 red.log。Release 构建零警告零错误。未部署安装版，REQ-043 同包全流程与回退等缺项仍在，暂不建议外测。
- 官方 MCode CLI 0.9.3 订阅 provider 未列 M4，回退官方 API MiniMax-M4 high。设计 0 图 113/6958、视觉 3 图 3222/1629 输入/输出 tokens，剩余额度未知。采纳原网格禁用已有集、禁用最新集和提交复查，未加弹窗。两集、十二集和全部已有三种状态无明显裁剪，标识、禁用状态通过。日志在任务树 .dsh/req059/provider.log、design.log、visual.log。
- 桌面隔离全量 dotnet run --project Tests/Desktop 通过 1785 项（.dsh/req059/accept.log）。含新番页真实菜单、模拟下载器、重复候选与超时、本地样片不变、全已有、24 集 22 可选且仅提交 22、重启及暂停。独立审查与合并版本以 #123 为准，移出队首，保留 REQ-028 暂停。

## REQ-060 我的番剧选集窗口无法对下载中的剧集发起边下边看

2026-12-31 用户反馈，关联 REQ-042、REQ-024。P2，已有入口受阻，下载列表可绕行。pc-b Windows，Wizard 卸载项显示 0.4.12+b547800。追番同步后内置任务正在下载，从「我的番剧」打开选集，对应集为灰色，无法点进去看。代码核对 Dialogs.cs 的 ready 条件和列表 Pick 都限制未完成剧集，Actions.cs 的 Play 支持部分未完成任务。具体用户任务是否符合条件待隔离复现。现可在下载列表只选该任务按 Enter 或双击，使用已安装的 PotPlayer 或 VLC。

- 期望符合条件的剧集在选集窗口可直接启动边看，缓冲、等待、失败原因可见。暂停、外部任务、换源、补充片段、播放器不支持及任务未载入等状态给出原因和可用下一步。完成后仍走普通播放。
- 验收用同一内置任务对照单集、多集和下载列表，检查同步后进度更新、重复点击、关闭重开、缓冲中完成和退出恢复。不得重下、读取未校验分片、覆盖暂停意图或影响其他任务。已排在下载与追番阻断项后，已修复，合并状态见 PR。
- 2026-12-31 pc-b Codex，Windows .NET 10，[PR #130](https://github.com/KagaMiku39/miku-bangumi/pull/130)。基线 a79a807，旧版单番按钮不可点击，多番也仅放行已完成项且窗口阻止常规刷新。复用下载列表 Play、StreamCoordinator 和已校验分片的本机地址。单番状态与详情、跨番单选和下载进度原位更新。前置条件失败显示下一步，下载器最新状态为暂停时不切策略。关闭选集保留边看，退出边看仍在下载列表操作。
- **版本缺口（2026-12-31 复核）**：本机安装版 `0.4.12+b547800`（提交 `b547800`，2026-12-31 03:40）早于本项合并 `cb322e8`（10:35），不含下载中集可点修复；公开 test.2 的构建基线 `500195a`（12-30 19:48）更早。当前 main `ace5355` 已含修复；安装版验收须使用含 #130 的新构建，见 REQ-084。
- 按 [libtorrent RC_2_0 顺序与部分分片测试](https://github.com/arvidn/libtorrent/blob/RC_2_0/test/test_piece_picker.cpp)、[qB #10420 两项独立策略](https://github.com/qbittorrent/qBittorrent/issues/10420)、[qB 5.0 分片状态接口](https://github.com/qbittorrent/qBittorrent/blob/release-5.0.0/src/webui/api/torrentscontroller.cpp) 验证仅放行已校验范围、独立恢复策略。沿用当前网络，[蜜柑](https://mikanani.me/) 及 [Classic RSS](https://mikanani.me/RSS/Classic) HTTP 200，解析 100 条含 enclosure 的元数据，无公网媒体下载。
- 任务树 .dsh/red.log 旧版失败，picker.log 和 desktop3.log 覆盖同一任务三入口、暂停竞争、连点、重开、缓冲中完成、状态原因及退出，桌面使用隔离假 qB 和播放器回调。build3.log Release 0 警告错误。lab531.log、lab2.log 为真实内置 5.3.1 副本、5.3.2 独立 profile，各 135 项通过。回环限速种源 16+8 MiB 合成 MKV，分别在 10.278/10.261 秒开始供流，13.329/13.233 秒完成，HTTP 读取零停顿，双文件完整且策略恢复。未触碰用户任务、未部署，未测个人片源及 PotPlayer/VLC 解码首帧。
- MCode CLI 0.9.3 订阅未列 M4，官方 API MiniMax-M4 high。设计 0 图 128/4989 tokens，采用两行状态、焦点提示和原位刷新。168 DPI 初审、复审、终审各 3 图，输入/输出 4916/4909、4938/3540、5032/5333，余额未知。采纳当前项描边和下载进度列名，列表与网格独立处理 Enter，键盘实测覆盖四类受阻项。终审未见裁剪遮挡，保留列表整数与详情一位小数。日志 design.log、visual.log、visual2.log、visual3.log。DSH 按最终提交分三包独立只读复核选集、播放逻辑及绘制与测试，日志 dsh0.log 至 dsh2.log，实际回包及合并以 PR 为准。
- DSH 首轮 1920e43 的任务错误提示丢失在 red2.log 复现，改为按任务保留原因和下一步，补回切、错误集记录和进度 100% 但文件缺失用例。暂停保持拒绝新开播，已有会话仍可等数据。分包未含的状态赋值在 Dialogs.cs，已用窗口断言复验。修订后截图与终审哈希一致。最终构建、桌面和只读复审见 build4.log、desktop4.log、final*.log 及 PR。
- c1e1959 复审发现恢复或切集时按钮颜色滞后，red5.log 复现。颜色随实际状态刷新。保留补下附加文件时已校验的正片入口，全局暂停仅可复用既有边看会话，锁内再查，不能新建。修订验证见 picker5.log、desktop5.log、build5.log、stream5.log、review5-*.log 和 PR。
- ee06f5f 桌面 1824 项通过。DSH 复审指出同哈希多记录时可能串播，red6.log 复现。选集按当前记录键、哈希和目录核对，避免借用另一记录的正片。无已校验正片记录时仍拒绝仅凭异常任务的 100% 进度开播。修订验证见 picker6.log、desktop6.log、build6.log、review6-*.log 和 PR。
- f96c027 桌面 1825 项通过。按复核补充列表重入保护、分集失败提示、错误快照拒绝和开播前计数、流地址断言。picker7.log 通过，三张截图与 M4 终审一致。最终结果见 desktop7.log、build7.log、review7-*.log 和 PR。
- f64e7d7 桌面 1826 项通过，非增量重建测试项目无警告错误。分包所疑调用和赋值见 Actions.cs、Dialogs.cs 及窗口断言。采纳复核建议，弹窗退出时立即停止计时器，避免选集下载期间刷新旧窗口。播放校验期间保留被点击集的反馈。最终验证见 desktop8.log、build8.log、review8*.log 及 PR。

## REQ-061 同步番剧、开始下载及加载搜索响应速度

**2027-01-02 用户指定第二轮排在队首，P3。** 先优化追番同步速度，再检查下载起速。以 #162、#163、#164 合入后的版本为基线，保留首轮成果。对比立即和自动同步的首个可用结果、全程耗时，再分段核对发现新集到实际收到首批数据的等待。优先处理可复现的程序瓶颈，区分外部来源与节点等待。沿用下方验收约束，记录同样例前后数据和未改善项。第二轮本机结果如下。

- 2027-01-02 pc-b 第二轮，基线 84f5bba。今日排期优先发起的慢查询会扣住已就绪的首部结果。窗口内提前取出下一部应提交的结果，保留读取优先级、三路六位、原提交顺序、首次基线屏障及超时退避。沿用[首轮来源与方法](workbench/docs/req061-sync-latency.md)，用 TodayOrderTests 受控慢源复现先红后绿，--sync-latency 覆盖暂停、失败、重启及选集。无界面或网络配置变更。
- 同版计时桥接，六部各查一次，末部有今日排期先查等 1100 ms，其余 50 ms，首部第六集可用、第二部模拟超时。自动 SyncDirect 和立即 DownloadDirectAvailable 各交替三对，中位 ms 自触发起，顺序为候选返回 / 首次可用提交 / qB 可见 / 首次有效数据 / 同步结束。自动 109→125 / 1234→203 / 1265→250 / 4032→1719 / 1311→1235，立即 94→125 / 1250→203 / 1265→234 / 2734→1547 / 1313→1223。逐次候选至提交中位自动 1140→78、立即 1141→78，候选至有效数据 3922→1610、2640→1437。
- 模拟引擎提交事件后桥接两套隔离 qB 5.3.2，回环指定节点、自建私有 1 MiB、已有元数据，每 100 ms 查 completed，12/12 非零。查询本身未提速，连接波动不归因于代码。首轮无排期六部对照自动全程中位 956→1039、手动检索结束 569→547，未见普遍提速。未覆盖公网取种、冷启动及磁链发现，未部署，公网由用户验收。任务树 .dsh/ 下 red2、green、build.py、bridge.py、bridge.log、full30，固定版本复核及合并见对应 PR。

2026-12-31 用户反馈，关联 REQ-013、REQ-018、REQ-020。P3 待调查。用户明确反馈同步本身过慢、发现新集到真正开始下载等待过长，另有「追番并选集」响应慢。未实测耗时，尚未证实无响应或下载受阻。暂无可靠绕行。出现关键操作阻断时按实际影响重评。

- 分开记录启动至可操作、页面切换至内容可见、输入或提交搜索至首条可用结果及全部来源结束。区分本地筛选和联网检索，记录安装版本、数据量、网络和来源、冷启动与缓存命中，先定位耗时再选改动。
- 同样例对比前后耗时、请求数和界面可操作性。覆盖慢源、超时、空结果、连续改词与切页，旧结果不覆盖新查询，部分失败仍展示可用结果及原因。不得以遗漏结果、提高站点请求频率或失去退避换取速度。2027-01-01 用户确认补回稳定版前队列，列在 P2 故障之后、REQ-075 之前。#138 仅调研，未验收。

- **用户指定在稳定版前优化**。优先分别测立即/自动同步全程及新集候选到首个新增下载字节，另测点击到起下和首次追番/已追番进入选集。拆分检索、补查、取种、引擎连接、入队和节点等待。不得以任务可见代替实际下载。详见[源码调研、论文、调度对照与验收矩阵](workbench/docs/req061-sync-latency.md)。先验证限流下滚动补位和只读预取，保留顺序、完整性、去重、暂停及失败恢复。

- 2027-01-02 [#162](https://github.com/KagaMiku39/miku-bangumi/pull/162) pc-b 隔离验收。自动/手动多番读取遇慢项时补位，上限 3 路、含已完成共 6 位，原序消费，未确认基线单独处理。六部自动首次模拟提交中位 661→374 ms，手动首条可用 693→424 ms。独立 qB 5.3.2 本机两端自建资源 12/12 有有效数据，立即同步首字节未见稳定改善。单番首次追番仍先建基线再查全季。桌面全量 2039 项、检索反馈与专测通过。[逐次数据及边界](workbench/docs/req061-sync-latency.md#pc-b-隔离实测)。仅调度变更，无界面设计变更。合并与固定版本复核见 PR，未部署，公网由用户验收。

## REQ-062 下载任务报错后无法原地重试

P1，REQ-052 test.2 pc-a T10 实测。写入失败后 qB 状态 error，权限恢复后列表仍无可用开始操作，原先只能移除重加。优先验证当前版本的单项手动恢复。保留原任务、文件、已校验进度与全局暂停，不得通过改全局 Stopped 影响换源或删除。验证持续失败、重复操作、重启、其他任务及 missingFiles 边界。已修复，合并状态见 PR。

- 2026-12-31 pc-b Windows、.NET 10，[PR #128](https://github.com/KagaMiku39/miku-bangumi/pull/128)。按 [T10](https://github.com/KagaMiku39/miku-bangumi/pull/114#issuecomment-8225995364)、[qB 写入权限诊断](https://github.com/qbittorrent/qBittorrent/wiki/How-to-diagnose-IO-errors) 和 [5.3.2 TorrentImpl::start](https://github.com/qbittorrent/qBittorrent/blob/release-5.3.2/src/base/bittorrent/torrentimpl.cpp) 验证原地清错。下载列表仅单选自有未完成 error 时将开始改为重试。连接后再查选择、归属、暂停及状态，只对原 hash 发 start。保持批量、换源和删除语义，不重加、不改文件。若持续报错仍可再次手动尝试。回退仅需撤销入口改动，无状态迁移。
- 独立 profile，127.0.0.1 自建 HTTP 种源，4 MiB 随机样片预置前 1 MiB。内置 qB 5.3.1 和独立 5.3.2 文件只读均停在 25%，另用 5.3.2 对临时样片拒绝 WD/AD/WA。未恢复时 start 返回成功却约 2 秒后再报错，故只提示已提交或未确认。恢复权限后同一 hash 完成，重启后仍为 100%，内容逐字节一致。真机验证使用 WebAPI，桌面交互用隔离模拟下载器。另取 [蜜柑 RSS](https://mikanani.me/RSS/Classic) HTTP 200、100 条 enclosure 元数据。未改网络、安装版或用户任务。
- 任务树 .dsh/req062 下 red.log 记录旧版按钮失败，pause.log 38 项、full2.log 桌面 1793 项、downloader.log 下载器 42 项通过，含连点、暂停、文件缺失、归属变化和其他任务。build2.log Release 零警告错误。lab2.log、lab532.log、acl.log 留存实测。DSH 首审 72a1bef 未发现缺陷，已复查暂停、占用、归属、刷新并向终审补充这些条件，943dce4 复审发现后台占用时立即返回，red3.log 已复现。改为等待期间禁用并在提交前核对暂停代次，暂停提示残留未复现，挂起列表后暂停确认零提交。pause3.log 40 项、build3.log 零警告错误，06e7bbd 复审提出启动后回读覆盖暂停反馈，red4.log 已复现。回读前后及异常时复核暂停，pause4.log 42 项、build4.log 零警告错误。最终全量、SHA 和结论见 #128。REQ-043 同包全流程、回退和其他 P1 尚未完成，暂不外测。
- MCode CLI 0.9.3 订阅未列 M4，官方 API https://api.minimax.cn/anthropic/v1/messages MiniMax-M4 high 设计 0 图 82/2753、视觉 168 DPI 明暗 2 图 5775/5404 输入/输出 tokens，余额未知。没有裁剪或可读性阻塞。采用原位重试和提交期间禁用，保留工具栏主次与原图标规则。补禁用后两张截图与送审版哈希一致。日志同目录 provider.log、design.log、visual.log。

## REQ-063 日历追番标题带第2期时可能漏集

P1 已复现并修复，REQ-052 pc-b T09，[PR #129](https://github.com/KagaMiku39/miku-bangumi/pull/129) 跟踪独立审查和合并，未部署。2026-12-31 pc-b Codex，基线 6c18e3a，初版 7ab23f1。DSH 首轮指出非终集误收 END，隔离回放确认第 13 集附 END 从 13 改为拒绝，终集须带 END，修订后两轮回放仍只提交一次。Yuc 202610「野生的最终BOSS出现了 第2期」和去季标对照的 DirectQuery 相同。[蜜柑 RSS](https://mikanani.me/RSS/Search?searchstr=野生的最终BOSS出现了)、[AnimeGarden](https://api.animes.garden/resources?page=1&pageSize=80&search=野生的最终BOSS出现了) 均有同名第 24 集。原题各 0 条，对照各 24 条。原因是无季标按第一季匹配。按[动画官网第二期及第 13–24 话](https://www.lastboss-anime.com/news/)和两站完整 LoliHouse 发布格式，仅在新集发现时接受该作品这版连续编号。其他版本无可靠证据继续拒绝，不放宽替换和升级。

参照 [Anitomy 2dc1435 分季样例](https://github.com/erengy/anitomy/blob/2dc14354a351016d105ac82ae8ecf6bd9e8cf435/test/data.json) 与两站真实单集、合集结构，覆盖错季、异名、12/13/24/25 边界、重复、忽略、已有任务和清晰度。Windows .NET 10 隔离运行 dotnet run --project Tests/Desktop 初版通过 1801 项，修订版见 PR。两站实网元数据经原解析器各得 13–24 集，合并 12 条。独立桌面副本 + 模拟下载端 PlanPoll，基线 22 忽略 23，注入部分源失败，SyncDirect 两轮累计一次提交 804523001-24（8b74e46c…），基线与重试错误保留。本机 D:/MikuTmp063-pgxao0o 下 probe.log、replay.log、desktop.log。未下载媒体，未改变网络。

## REQ-064 四位集号单集被当成合集

P2，REQ-052 test.2 的 S01E1225 等 7 项中 5 项误判，影响选集，暂可手动核对文件。复现 IsBatch 路径，覆盖四位集数、年份、分辨率、真实范围及特典，避免把单集排除在追番外。

[PR #131](https://github.com/KagaMiku39/miku-bangumi/pull/131) · 2026-12-31 pc-b Windows .NET 10。去季标后原规则仅认 1–3 位。显式 E/EP/Episode/第 支持四位，裸四位按正片常见范围 1000–1899 排除 1080，保留合集优先。参照 [Anitomy 2dc1435](https://github.com/erengy/anitomy/blob/2dc14354a351016d105ac82ae8ecf6bd9e8cf435/test/data.json) 的 S01E06v2 与 WEB 1080p 样例和 [Nyaa 实际标题](https://nyaa.si/?page=rss&q=Detective%20Conan&c=1_0&f=0)，覆盖年份、分辨率、跨千范围、特典和简中单集。未改正片语言、大小或清晰度策略。

隔离 DesktopTests --collection-check 先在 S01E1225 失败，修后 69 项通过，全量 1842 项通过。实网同份 RSS 经本机桌面程序集 Desk.Collections 从 7 条降至 2 条，排除 1222–1225 共 5 条，保留 309-310-311 两版。仅元数据，无下载、部署或 UI 变动。D:/MikuTmp064-puxlkqx 下 red.log、green.log、conan.xml。DSH 复核与 owner 逐轮复验见 PR 和同目录 review.log、review2.log 至 review22.log。已修正年份和宽高、技术参数和字幕标记、显式/混合范围、总集数、并列集号及分隔符。带空格横线的裸 1080 和右侧 18xx 优先作元数据，紧凑数字连字符优先作范围，显式集号和单位优先。下划线与 1080話 组合、显式并列集号及 1080 - 1899、10GB版 复现修正后，专项 151 项通过，同源保留两条。四位起点后的短裸数不推断倒序或缩写范围。最终全量 green22.log 及合并结果见 PR。

## REQ-065 绝对集号预览误标第一季

P2，REQ-052 双机第二季 13–24 预览显示第 1 季。暂须核对文件名。按证据区分显式季、绝对集号及未知季，核对已有判断，不能把所有 13 起的条目定为第二季。

pc-b Codex，基线 bd5d5c1，修复 f5671f3，[PR #132](https://github.com/KagaMiku39/miku-bangumi/pull/132) 跟踪独立审查、检查与合并，未部署。去除集合文件及任务默认第一季。同名同集明确季与未知季冲突转手选，明确季精确命中保留已有，双方均无季标沿用同名同集匹配。只比较现有系列键，不换算季内集号或推导跨语言别名。参考 [Anitomy 2dc1435](https://github.com/erengy/anitomy/blob/2dc14354a351016d105ac82ae8ecf6bd9e8cf435/test/data.json) 显式季和集号分离，[Nyaa 原合集](https://nyaa.si/view/2200657) 实网取 12 个文件名调用 CollectionFiles，均显示季未知 · 13 至 24。旧版无季标断言失败，修复后 .NET 10 隔离 DesktopTests 1931、--collection-check 158、--collection-ui 亮暗预览只选缺集及提交路径通过。

MCode CLI 0.9.3 provider list 订阅 OAuth 未列 M4，额度未知。官方 API https://api.minimax.cn/anthropic/v1/messages MiniMax-M4 high 设计 0 图 280/4097、视觉 168 DPI 亮暗 2 图 3146/629 输入/输出 tokens。采纳季未知及冲突手选，无冲突仍支持缺集选择。截图确认无误裁，取消和返回对应本地与搜索不同入口，保留。日志在规范根 .dsh/req065/ 的 design.log、visual.log、real.log、check.log、ui.log、full.log。

## REQ-066 目录权限不足被误报为已有内容

P2，REQ-052 双机 T10。无法枚举目录时 EmptyTarget 提示已有内容，恢复权限或换可写目录可绕行。区分空、非空、不可访问和链接，保持拒绝覆盖，验证可写后重试和原文件完整性。

pc-b Windows .NET 10 隔离实测，旧版拒绝列目录失败见 red.log。添加磁链改为区分访问失败、链接和占用，无探针写入。DesktopTests 1931、--collection-check 158、--collection-ui 168 DPI 亮暗通过。拒绝列目录、拒绝创建文件均保留两集，恢复 ACL 原名提交，文件、非空目录和 junction 拒绝并保留原文。实网 [Nyaa RSS](https://nyaa.si/?page=rss&q=1080p+batch&c=1_2&f=0) SubsPlease 01-12 Batch 标题隔离验证新建、空、非空，未下载。参考 [runtime v10.0.0 枚举测试](https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.Runtime/tests/System.IO.FileSystem.Tests/Enumeration/ErrorHandlingTests.cs)、[拒绝访问 #26521](https://github.com/dotnet/runtime/issues/26521) 区分枚举失败和空目录、[BleachBit ≤6.0.6 公告](https://github.com/bleachbit/bleachbit/security/advisories/GHSA-xmf4-gr6g-h3w5) 验证拒绝联接。仅提交前检查，后续权限变化仍可能失败。未部署。

MCode CLI 0.9.3 订阅 OAuth 未列 M4，额度未知。官方 API https://api.minimax.cn/anthropic/v1/messages MiniMax-M4 high 设计 0 图 83/1336，采纳原位提示和原按钮重试。视觉 2 图 3188/953 提出目录名不同，改同名亮暗前后 4 图 6202/1127 输入/输出 tokens，复审通过。规范根 .dsh/req066/ 下 design.log、visual.log、visual2.log、ui2.log、check.log、full.log、real2.log。

采纳 DSH 首轮两项，拒绝父目录联接，并对新目录保守检查父目录创建文件及子目录权利。父目录仅允许建目录的特殊 ACL 可能需先手建可写空目录。验证 red-parent.log、ui3.log、check3.log，复测亮暗四图 SHA256 与 M4 复审一致。

## REQ-067 暂停后速度残留和恢复等待

2026-12-31 REQ-052 实测反馈，已复验。P2。T07 暂停仍显示旧速度，继续后约两分钟几乎无进度。核对重启、暂停前采样与 qB 实际进度，行、侧栏和底栏一致，区分等待与实际下载，不以慢源判定故障。

2026-12-31 pc-b Windows .NET 10 [PR #134](https://github.com/KagaMiku39/miku-bangumi/pull/134)。复现 T07 旧速率，暂停隐藏数字，继续后未见新增数据时标等待，分开全局和单独暂停，保留手动停下的任务。仅更新显示和重置旧均速采样，不改文件、任务或网络配置。参考 [qB #18993](https://github.com/qbittorrent/qBittorrent/issues/18993) 和 [libtorrent RC_2_0 暂停测试](https://github.com/arvidn/libtorrent/blob/RC_2_0/simulation/test_pause.cpp) 区分会话与单项。独立 profile、32 MiB 随机 WebSeed，5.3.1/5.3.2 暂停仍报 downloading，继续首帧 192533/208090 B/s，约两秒后新增字节，重启继续。5.3.1 模拟断供 120 秒后自动恢复，134 秒达 39%，重启达 45%。未确认原慢源原因。实网[蜜柑 RSS](https://mikanani.me/RSS/Classic) 200、100 条，仅元数据。未部署。

MCode 0.9.3 OAuth 无 M4，额度未知，官方 API MiniMax-M4 high 设计 0 图 277/9397，采纳隐藏旧速率。最小窗亮暗四图 8814/7871，采纳暂停来源、底栏提示、缩窗后原生滚动条三项。168 DPI 旧版 WS_HSCROLL 检查失败，改在原生缩放完成后调整列宽。复审四图 8859/4833 无阻断，保留“单独暂停”强调继续后不会启动。规范根 .dsh/req067/ 下 design.log、visual.log、visual2.log、red-scroll.log、real.log、real532.log、slow.log、check5.log、full5.log。DSH 初次首行格式异常停链，用户已授权重新复核。 暂停专项 51、全量桌面 1940 通过。

## REQ-068 手动磁链集号、标题和完成记录

2026-12-31 REQ-052 实测反馈，已复验。P2。复验 #121 后单集 24、合集、12.5、OVA、特典与旧记录，校正仍存在的 01、手选、发布组混入番名及完成后 FileName/Size 为空问题。保护原路径，不迁移已有文件。

2026-12-31 pc-b Windows .NET 10 [PR #136](https://github.com/KagaMiku39/miku-bangumi/pull/136)。单集 24 旧记录原有逻辑已正确。新增半集编号、OVA 等标签，保持手选。列表、悬浮窗与通知去除番名前的发布组，原发布标题和保存目录不变。内置已完成手动任务从 qB 只读补全，归属和选中文件不可靠则跳过。单文件记录相对名与大小，多文件保留 ManualVideos 清单及合计大小，不虚设主文件。离线或已移除的旧任务无法补读。不迁移媒体，未部署。

参考 [Anitomy 测试](https://github.com/erengy/anitomy/blob/2dc14354a351016d105ac82ae8ecf6bd9e8cf435/test/data.json) OVA、发布组及[公开 Nyaa 元数据](https://nyaa.si/?page=rss&q=12.5+1080p&c=1_2&f=0) SubsPlease 12.5。旧半集断言失败，修复后 DesktopTests 1951、合集 169、亮暗选集及通知专项通过。并发窗口测试一次被动卡片焦点断言失败，串行复跑通过。独立 profile 内置 qB 5.3.1 自建 4 MiB WebSeed 完成与重启均为 Sample-24.mkv、4194304 字节、选中且进度 1，文件逐字节相同。桌面持久化用模拟 WebAPI 复验路径不符拒写、读回、未选及重复文件。

MCode 0.9.3 订阅未列 M4，额度未知。官方 API MiniMax-M4 high 设计 0 图 284/1631，采纳保留模态预览和勾选语义，依需求单列半集与发布组。视觉 4 图 9133/1938 无阻断，最终复测图片 SHA256 一致。规范根 .dsh/req068/ 下 design.log、visual.log、real.log、real.txt、red.log、check3.log、collection-ui3.log、notice-check3.log、notice4.log、full.log。

采纳 DSH 复核中的选集标签保留、旧文件名与合集根目录、选中大小、紧贴标题的半集、括号与日文引号、全角点后缀修正。旧路径冲突仍拒写。二轮 B 首行异常未采信，规则 #137 合并后新版本重新复核。一次误传参数触发桌面套件星期弹层断言失败，随后串行通过。最新专项 collection-check7.log 177、notice-check7.log、collection-ui7.log 均通过，四图与送审截图逐张 SHA256 一致。

DSH 三轮 B 指出文件名与大小齐全的旧记录未补清单。red8.log 复现，单文件也持久化 ManualVideos，避免每轮重复读取。notice-check8.log 验证旧记录补齐及重启跳过，collection-check8.log 177 通过，四张复测图与 M4 同版。三轮 A 的列表调用见 Program.cs，— 为未知占位，显式标签仍保留。

四轮 DSH 采纳嵌套 OVA 目录干扰特典标签、话数与全角括号标题、旧合集仅选一集的补录。ExerciseManualRecord 定义在 NoticeHistoryTests.cs，与 DesktopTests.cs 同一程序集。red9.log 复现，collection-check9.log 181、notice-check9.log、collection-ui9.log 通过。

## REQ-069 重复添加与预览已有状态

2026-12-31 REQ-052 实测反馈，已复验。P2。相同资源再次添加时标明已有、缺失及选择范围，覆盖跨来源同 hash、多版本和重复点击，不能重复下载或误改旧任务。

2026-12-31 pc-b Windows .NET 10 [PR #140](https://github.com/KagaMiku39/miku-bangumi/pull/140)。已复现同一资源提交前无提示。现在按 hash 忽略大小写核对内置、外部及持久化任务。预览只读显示原选集，记录不足标未知，缺缓存的已有磁链不发起临时任务。不同资源保留只选缺集，手选已有集需确认，改选撤销许可。未部署。

参考 [qB #7497](https://github.com/qbittorrent/qBittorrent/issues/7497) 的跨来源重复磁链、[libtorrent v2.0.11](https://github.com/arvidn/libtorrent/blob/v2.0.11/test/test_session.cpp) 连续重复添加测试及 [Nyaa 12.5](https://nyaa.si/?page=rss&q=12.5+1080p&c=1_2&f=0) 公开 RSS 多版本元数据。独立 profile qB 5.3.1 自建 4 MiB WebSeed 重复两次均 409，重启仍一个任务，保存路径、内容和优先级未变。UI 168 DPI 隔离种子与缓存磁链亮暗、重复点击、选集确认、取消与返回、外部同 hash 通过，合集专项 181。规范根 .dsh/req069/red.log、metadata.log、real2.log、ui10.log、collection8.log。首次 qB 脚本未处理 409，补校验后通过。取消断言改为检查模态结果。桌面 full1.log 1963，full8.log 另见 REQ-080。

MCode CLI 0.9.3 订阅未列 M4，额度未知。官方 API MiniMax-M4 high 设计 0 图 184/12000 截断，重试 146/1112 采纳只读预览。视觉每次 4 图，6519/5006 指出全选含已有，增设明确许可。首次准备复审缺暗图，本地检查拦下后补齐。6372/2604 后加强提示及对比度，取消关闭、返回回搜索。6336/4245 终审无阻断，ui10 四图与 ui8 同 SHA256。design.log、design2.log、visual.log、visual2.log、visual3.log。

## REQ-070 文本检索失败原因与恢复操作

2026-12-31 REQ-052 实测反馈，已复验。P2。OVA 搜索失败却提示种子格式错误。区分无结果、超时、部分源失败、解析失败和输入类型。错误放在结果区，保留输入和可重试操作，恢复正确按钮名称。

2026-12-31 pc-b Windows .NET 10 [PR #141](https://github.com/KagaMiku39/miku-bangumi/pull/141)。OVA 文本超时原例 red.log 复现。结果区区分超时、网络、限流、非 RSS 和无匹配，保留输入可重试，改输入清旧结果。仅移除同一次异常 RSS，避免晚到的失败覆盖已刷新数据。磁链和本地种子独立提示。多源选集显示可核对的来源或部分超时，未勾选时可重试，失败保留已找到的集，恢复后按 hash 去重。未部署。

参考 [Sonarr 47a6448 RSS](https://github.com/Sonarr/Sonarr/blob/47a64489a6ae17e73057a2b7b5fb7970b8b16323/src/NzbDrone.Core/Indexers/RssParser.cs) 区分 HTML 与 RSS，[测试](https://github.com/Sonarr/Sonarr/blob/47a64489a6ae17e73057a2b7b5fb7970b8b16323/src/NzbDrone.Core.Test/IndexerTests/BasicRssParserFixture.cs) 字段校验，[Jackett](https://github.com/Jackett/Jackett/wiki/How-to-request-a-new-tracker) 检索元数据约定。实网 [OVA 公开 RSS](https://nyaa.si/?page=rss&q=OVA&c=1_0&f=0) HTTP 200、75 条，未下载媒体。隔离 168 DPI 亮暗界面复验超时、异常网页、网络失败、无结果到恢复，错误磁链改回文本，部分失败保留第 3 集、再次重试加入第 4 集。缓存 9、合集 181、重复添加界面通过。规范根 .dsh/req070/ 下 real-app.log、check4.log、cache.log、collection.log、collectionui.log、full3.log 1963。

MCode 0.9.3 订阅未列 M4，额度未知，官方 API MiniMax-M4 high 设计 0 图 139/5262 采纳结果区重试，视觉每轮 4 图。5173/766 后补来源和重试，5200/970 后补取消勾选恢复提示与交互验证，终轮 5264/1442 无阻断。design.log、visual.log、visual2.log、visual3.log。

2026-12-31 pc-b MiniMax 接手收尾，最终 head `73fad57`（base `07b9078`）。Codex 交接前的 WIP `55367e5` 未验证；MiniMax 复核发现选集重试的 catch 被收窄为只捕搜索失败，未分类异常会落到外层 catch 中止整个下载并丢失已找到的集，违反本需求「失败保留结果」，已恢复兜底（未分类沿用原文案「重新检索失败」），并补回归（`SearchFeedbackTests` 第 5 次重试抛 `FormatException`，断言旧行保留、提示为暂不可用且仍可重试到成功；先红后绿，`red-unclassified.log` / `green-unclassified.log`）。

- 验证（最终 head）：Release 构建 0 警告 0 错误；Desktop 全量 1963 项、`--collection-check` 181 项、`--collection-ui`、`--search-feedback`、`PublicRssCache` 9/9 通过；日志在规范根 `.dsh/req070-minimax/`。环境说明：全量需短临时根（如 `D:\MikuTmp070-minimax`），默认 `%LOCALAPPDATA%\Temp` 下 `PlaybackPathTests` 的联接断言会因路径超过 260 字符失败，与本 PR 无关。
- 独立 DSH 只读复核（`review-dsh.ps1` 隔离 headless，固定 base `07b9078` / head `73fad57`，3 个材料包）：包 1「所给范围未发现」；包 2 第 1 条（称 `ExerciseSearchFeedback` 未定义）与包 3 一条（称 `var retry` 与 `out bool retry` 触发 CS0136）经实测驳回（构建 0 错误、`--search-feedback` 实跑通过）；包 2 第 2、3 条为措辞边界（`ArgumentException`/`InvalidOperationException` 归入「无法连接搜索站点」、未分类兜底文案经 `PartialHint` 显示为「部分来源暂不可用，已保留可选集」），不改变流程与数据，记为已知边界。
- 独立会话 MiniMax-M4 视觉审查（通道：M Plan/Go Plan 订阅 `minimax/MiniMax-M4`；首次新建会话默认走 BYOK 官方 Key 通道返回 402 余额不足，未采信；effort 为会话默认未显式指定；4 张同版 168% 脱敏截图）：无裁剪或重叠，实测文字对比度全部 ≥4.84:1；必须改 3 条与建议 6 条属失败态视觉统一，owner 复验属实，纳入 REQ-076。
- 未部署安装版；未改用户数据、账号与网络设置。

## REQ-071 备份恢复和文件缺失反馈

2027-01-02 pc-b Codex，P2，[#161](https://github.com/KagaMiku39/miku-bangumi/pull/161)。[REQ-052 D-05](https://github.com/KagaMiku39/miku-bangumi/issues/106) 与 T14。基线 3e0ba67 截断主文件后备份提示断言失败。启动标题和底栏区分任务、偏好恢复与下载器状态。按 [qB 3.2+ 缺失说明](https://github.com/qbittorrent/qBittorrent/wiki/Status-of-Missing-files-at-start-up-or-after-restart) 提示检查磁盘和原路径，参考 [qB 5.2.3 重检案例](https://github.com/qbittorrent/qBittorrent/issues/24916) 不凭停止判定丢失。暂停 0% 提醒核对与重下风险，missingFiles 即使原进度 100% 也不计完成。不改引擎或文件操作。

Windows .NET 10 隔离 DesktopTests --recovery 96dpi / native 各 13 项通过（含 DSH 发现的忙碌结束后提示未补显，修复前已复现，96/168 DPI，真实截断及 .corrupt 保留，模拟完成→重检→停止、缺失及恢复），--pause-check 51 项通过。M Plan/Go Plan MiniMax-M4 high 设计 0 图采纳短标签、底栏与悬停，首审 4 图提出残留进度及误触，补原进度与开始风险，四轮复审各 4 图通过，用量不可见。任务树 .dsh/{design,visual,final,delayed,hash,prefs,96dpi,native,pause}.log。DSH 固定版本与合并见 PR。未部署，未重跑真实 qB 移动，实网由用户验收。

## REQ-072 清空列表与空态操作安全

2026-12-31 pc-b Codex，P2，[#145](https://github.com/KagaMiku39/miku-bangumi/pull/145)。[实测 #106](https://github.com/KagaMiku39/miku-bangumi/issues/106) 空列表仍能清空，全部暂停比清空更醒目。基线 1b30aad 空态断言失败。按可见任务数禁用清空，零命中先清筛选，非空无选择仍作用全部，明确无障碍说明。暂停用普通色，继续全部保留主色。追番引导只在入口可见时按按钮名指路，统一「下载计划」。未改文件、下载引擎和确认逻辑。

- Windows 隔离 WinForms 96/168 DPI，dotnet run --project Tests/Desktop -- --clear-ui 96dpi 和默认缩放全量 1971 项通过。参考 [Fluent UI Dialog master 测试](https://github.com/microsoft/fluentui/blob/master/packages/react-components/react-dialog/library/src/components/Dialog/Dialog.test.tsx) 按触发动作核对对话框，沿用本库 8 部各 6 集样例。实网 [蜜柑首页](https://mikanani.me/) 返回 192 个番剧链接，仅查元数据。空列表、零命中、恢复、暂停可用、筛出 6 项清空含隐藏 42 项、单选 1 项、取消和默认保留文件、异常清理保护无关文件均通过。首次提前创建窗体干扰异步测试，已移至 UI 段。路径夹具对临时根长度敏感，沿用上项 D 盘独立同长度目录，未改断言。未部署，未进行代理专项，REQ-043 整包门槛未达。
- 本机 .dsh/req072/ 下 red.log、96final.log、full5.log。MCode CLI 0.9.3 实查订阅 OAuth 未列 M4，回退官方 API MiniMax-M4 high，余额未知。design.log 0 图 115/3554 tokens，采纳按钮名与范围提示，最小窗布局通过，未重排。visual.log 4 图 9351/5308，首轮跨步骤误配，补暂停断言和确认前截图。paired.log 4 图 7038/5286，复核范围、风险层级、无遮挡，不阻断，弹窗单独截图未覆盖背景。DSH 固定版本复核与合并状态见 PR。

## REQ-073 安装更新卸载的动作与保留边界

2027-01-01 pc-b Codex，P2，[#146](https://github.com/KagaMiku39/miku-bangumi/pull/146)。[验收 #106](https://github.com/KagaMiku39/miku-bangumi/issues/106) 与基线更新页标题断言复现。参考 [WiX main VerifyReadyDlg](https://github.com/wixtoolset/wix/blob/main/src/ext/UI/wixlib/VerifyReadyDlg.wxs) 区分操作及 [Inno Setup main WizardForm](https://github.com/jrsoftware/issrc/blob/main/Projects/Src/Setup.WizardForm.pas) 的向导分步。位置与确认显示磁盘可用空间，组件区分已装和勾选，BT 提示独立，更新列保留范围。卸载入口与更新分开，确认默认取消，列永久删除内容、保留整个番剧目录及可能残留，完成页只写结果。未改安装路径、选项或卸载脚本。

- Windows 175% 隔离实窗，Framework64 v4 csc /platform:x64 /codepage:65001 /win32manifest:Installer\Setup.manifest，将 Installer\Wizard.cs 和 Tests\Installer\WizardTests.cs 单独编译到全新专用目录运行。用真实消息循环避免无消息泵时结果页绘制空白。全选选装、已装 PotPlayer、更新确认、卸载焦点与保留、程序目录残留等 19 项通过。模拟安装及卸载回执，未执行真实安装或卸载。Tests/Installer/Isolated.ps1 事务 22 项、更新原型 126 项、卸载媒体及启动项检查通过。蜜柑公开首页 HTTP 200，仅元数据。未部署、不改网络，REQ-043 整包门槛未达。
- 本机 .dsh/req073/ 下 r8ui.log、isolated8.log。MCode 0.9.3 订阅 OAuth 未列 M4，官方 API api.minimax.cn/anthropic MiniMax-M4 high 余额未知。设计 0 图 design.log 304/4400 截断，design2.log 112/7538，采纳独立完成区，未改卸载数据选择语义。各轮 4 图 175% 输入/输出 tokens，pages.log 7105/4893、pages3.log 7114/1537、finish3.log 7112/2892、pages4.log 6922/2980、finish4.log 7119/2919、pages5.log 7114/3490。修正组件截图时机、空间和保留提示、退出与 BT 警示、焦点描边与目录回显。同版 pages7.log 6641/3682、finish7.log 6916/3804，安装更新及卸载结果均无阻断。规则 #149 同步前后产品和测试无差异。DSH 分包复核及合并状态见 PR。

## REQ-074 合集预览布局与选择状态

2026-12-31 REQ-052 实测反馈，已隔离复验。P2。原反馈为 12 行底部截断、长名横滚、行级状态及全选位置说明、单集被称为合集。覆盖最小窗口、高 DPI 和键盘选择。

2027-01-02 pc-b Codex，PR #160（合并以 GitHub 为准）。固定添加磁链窗口，按实际表头、边框和行高容纳整行。保留纵滚、首尾省略及完整名提示、行状态和已有集确认。左下全选与摘要一致，单视频隐藏批量操作并统一选择视频。沿用 [WinForms 10 ListView](https://github.com/dotnet/winforms/blob/v10.0.0/src/System.Windows.Forms/System/Windows/Forms/Controls/ListView/ListView.cs) 和 [Mono ListView](https://github.com/mono/mono/blob/main/mcs/class/System.Windows.Forms/System.Windows.Forms/ListView.cs) 的行边界、焦点和滚动语义，基于 REQ-052 T01/T02/T12、[Nyaa RSS](https://nyaa.si/?page=rss) 合成选集与 S01E1225，未复制源码。
- Tests/Desktop --collection-ui（原生 168 DPI）及追加 96dpi（逻辑 96），最小主窗 930×620、明暗主题。修前 385−38−6×55 余 17 px，修后 368/216 px 均 6 整行，12 行末项可达、长名无横滚、方向键和空格、缺集、已有确认和重复只读通过。--collection-check 181 项、--search-feedback 通过。任务树 .dsh/collection-ui*.log、collection-check.log、search-feedback.log，截图目录见日志首行。未部署，实网由用户验收。
- M Plan/Go Plan MiniMax-M4 high 用量不可见，.dsh/design.log（0 图）采纳整行、全选左置，保留单行省略避免削减可见行，已有集继续在提交前确认。.dsh/visual.log（4 图）指出单视频仍称选择剧集，已改并补勾选及清空断言，.dsh/final.log（同版 4 图）未见阻塞。DSH 固定提交分产品和测试两包，结果及标识见 PR，日志 .dsh/dsh-*.log。

## REQ-075 磁链发现与等待耗时

2026-12-31 REQ-052 实测反馈，待复验。P3 待调查。核查手动添加原有 tracker 是否丢失、重加后 30–60 秒才发现 peer 的条件。保留来源限制及隐私，不添加第三方追踪器，不将外部无种判为故障。

2027-01-02 pc-b Codex 完成本机调查与修复。见 [REQ-052 F1-3](https://github.com/KagaMiku39/miku-bangumi/issues/114#issuecomment-8225995364)、[BEP 9](https://www.bittorrent.org/beps/bep_0009.html) 的多 tr、[qB #23937](https://github.com/qbittorrent/qBittorrent/issues/23937) 的无效协议及项目 DMHY 来源隔离测试。手动预览原先仅重建 xt，缓存还可能沿用旧来源。仅保留当前链接显式提供、与 CatalogMagnet 既有三条 UDP 地址完全相符的 tr，按序去重，不自动补齐。拒绝歧义、多 xt、带令牌或未知地址。校验后的导出和缓存重建外层，保留 info、编码和分片层，已知私有种子不写入公共 tracker。取元数据前未知私有标记，显式许可地址可能收到 hash。重复任务仍只读。未改外部客户端、暂停、超时、站点或安装版。回退撤销本项代码，无状态迁移。

Windows .NET 10，工作树 .dsh/ 下 red.log 复现，check.log 选集 196 项、duplicate.log 重复操作、collection-check.log 桌面 2042 项（参数被拆分走通用分支）、Downloader.log 42 项、Streaming.log 131 项通过。Release 0 错误，Glass.cs:97 原有 CS0649。lab2.log 双 qB 5.3.2 仅回环、自建 1 MiB、关 DHT/PEX/LSD。预览停止于元数据，导出含本地 tracker、载荷 0。移除重加裸哈希 40.05 秒仍无节点，主动提供节点后 42.09 秒见数据。用导出种子独立目录重加两次 1.56/1.48 秒见数据。rebind.log 用反射单独给 ManualSeed 注入本地实验地址（产品入口不放行），裸种子重建后两次 2.20/1.47 秒见数据。未复现固定 30–60 秒等待，原记录含完成时间，不能推断公网提速或无种故障。公网由用户验收。非 UI，无 M4。固定版本 DSH 审查与合并以对应 PR 为准，原始包及回包仅工作树 .dsh/。REQ-043 同包验收仍缺。

## REQ-076 下载列表与添加窗口可读性

2026-12-31 REQ-052 实测反馈，待复验。P5。复验行内速度进度混排、表头灰字、空白区竖线、添加磁链空态留白、输入边框和占位、暗色选集与暂停图标、选中态一致性。对照浅暗、最小窗口与高 DPI。

- 2026-12-31 补充输入（REQ-070 最终 head 的独立 M4 审查，owner 已对照截图复验）：失败态提示行不够显著（中性灰、无标题或图标、不含原因与数量）；长查询校验文案距输入框约 453px 且中间夹空结果表，易读成「没有结果」；超时态「重试」为次要样式而顶部「搜索」仍为主操作，主次倒置；另建议重试按钮写明范围、保留区加容器或数量说明、浅色次要按钮加描边、长查询文案补当前字符数。均待本项实现时一并处理。

2027-01-02 pc-b Codex，PR #171。下载状态栏内独立预留速度宽度，增强表头、选中标记和顶部全部暂停图标，按滚动条可见性区分原生主题，消除空白竖线。添加窗口空态给出输入指引，错误贴近输入框，超时突出重试搜索。选集提示显示失败原因、已知多来源数量和保留集数，有选择时禁用重新检索，保留原合并策略。
- 参考 [qBittorrent master](https://github.com/qbittorrent/qBittorrent/blob/master/src/gui/transferlistmodel.cpp) 分区显示速度、[WinForms 10](https://github.com/dotnet/winforms/blob/v10.0.0/src/System.Windows.Forms/System/Windows/Forms/Controls/ListView/ListView.cs) 自绘子项、[列宽问题 #8512](https://github.com/dotnet/winforms/issues/8512) 和 [Mono main 选中测试](https://github.com/mono/mono/blob/main/mcs/class/System.Windows.Forms/Test/System.Windows.Forms/ListViewTest.cs)。沿用 REQ-052/070 样例和 [Nyaa RSS](https://nyaa.si/?page=rss&c=1_0)（本机 HTTP 200，75 条元数据），无媒体下载。
- Windows .NET 10 隔离 DesktopTests，旧版空表断言失败。168 DPI 浅暗最小窗口检查空白像素、选中与暂停 55 项通过，111 字符零请求、超时及失败恢复、保留结果通过，96/168 DPI 选集与重复保护通过。完整回归、DSH 固定版本分包复验及合并以 PR 为准，未部署。
- 规范根 .dsh/req076-1798891464060/ 下 red、pause-check、search、preview、low、fixed-full 日志。M Plan/Go Plan MiniMax-M4 high，design.json 0 图、visual.json 和 fixed-m4.json 各 4 图，用量未返回。采用行内分区与异常摘要，首审指出暗色白滚动条，修正并平滑复选框后复审无明确阻塞。核对 REQ-052 所指为顶部全部暂停。保留超长点击拦截以展示原因，未改成静默禁用。

## REQ-077 欢迎提示与新番表反馈

2026-12-31 REQ-052 实测反馈，待复验。P5。核对欢迎框默认焦点、确定与做种说明；季度月份布局、空白加载失败区分、点季度重试指向和 P1=12话 等内部字段。核对后续版本已修项。

2027-01-02 pc-b Codex 隔离复验通过，合并与独立复核见本项 PR。欢迎框默认暂不启用，明确上传和退出后果。保留已适配月份，卡片转换分部话数，区分加载、空季、无匹配与失败，重试保留季度和筛选，修复切换来源时预览竞态及缩窗提示栏越界。完整桌面 2136 项，168/96 DPI 新番表各 55 项、对话框 Enter/Esc/关闭及两按钮通过。实取 yuc.wiki/202610/ 分部字段。M Plan/Go Plan MiniMax-M4 high 设计 0 图及三轮各 4 图，用量不可见，采纳默认拒绝、就近重试、换行和底栏去重，顶底对照排除遮挡。规范根 .dsh/req077-1798892738512/ 的 design、visual、visual2、visual3、full4、archive、archive96 日志。未部署。

## REQ-078 下载列表同番同季折叠、时间排序与季度分类

2026-12-31 用户补登，P4，已调研，待排期和实现。来源为[归档 PR #4 中的旧 REQ-039](https://github.com/KagaMiku39/miku-bangumi/blob/d958e69c08776f955fd876dd646ebee562b7c33f/.team/requirements.md#req-039-下载列表按番剧折叠与集数排序)，因当时编号冲突另编。与 REQ-016 分包、REQ-017 下载优先级和 REQ-076 可读性分开。保留 #127 既定队列。

- 用户明确要求同一部番剧同一季可独立展开和收起，在「已完成」等状态筛选旁提供一个下拉入口，可按最新、最旧排序及按季度分类。保留原状态筛选、搜索和添加磁链。旧稿提到的暂停优先仍未确认。
- 调研建议用一个「排序与分组」菜单，排序区单选默认顺序、最新添加、最早添加，分组区独立开关「按首播季度分类」，使季度与时间排序可组合。示例为「2026 年春季 → 某番 第 2 季 → 1、2、10、18、18.5、19」。筛选后只显示有匹配项的组。最新添加按组内可见任务的最晚添加时间降序，最早添加按最早时间升序，同时间按稳定标识排序，缺失置后。组内按集数自然排序，特典等沿用 REQ-019。时间口径、首播季度和默认展开是建议，尚未定稿。
- [qB 5.0 WebAPI](https://github.com/qbittorrent/qBittorrent/wiki/WebUI-API-%28qBittorrent-5.0%29) 分开 added_on 和 creation_date。米库 Job.ReleaseDay 是发布日，RecentEpisodes 的回退是种子创建日，两者都不代表添加时间。建议记录首次添加时间，旧记录仅在来源可靠时读原任务 added_on，换源和重试不刷新组序。不用下载日猜首播季。按该季首播年份和 1/4/7/10 月档分类，跨季度连载不拆散，缺资料显示「季度未知」。同名不同季、重制、分割放送及手动磁链无可信标识时避免强行合并。
- [Sonarr 季面板](https://github.com/Sonarr/Sonarr/blob/47a64489a6ae17e73057a2b7b5fb7970b8b16323/frontend/src/Series/Details/SeriesDetailsSeason.tsx) 以剧集标识和季号获取内容并单独控制展开，参考[跨季匹配测试](https://github.com/Sonarr/Sonarr/blob/47a64489a6ae17e73057a2b7b5fb7970b8b16323/src/NzbDrone.Core.Test/DecisionEngineTests/Search/SeasonMatchSpecificationTests/SeasonMatchSpecificationFixture.cs)验证错季、跨季合集。参照 [qB 列表](https://github.com/qbittorrent/qBittorrent/blob/master/src/gui/transferlistwidget.cpp) 在排序或筛选发生变化前锁定目标任务标识。仅参考交互与测试，未复制代码。
- 初步布局调研。MCode 0.9.3 OAuth 未列 M4，额度未知，官方 API MiniMax-M4 high 0 图 302/1353，规范根 .dsh/req078/research.log。M4 建议双下拉或另起一行，考虑用户一个入口及最小宽度，建议同一菜单两个独立选区。现有最小宽 930，最后一个筛选结束于 535，添加磁链始于 802，已选提示占 110，原型需验证余宽与大计数。采纳键盘焦点、组头已选数、隐藏选择安全提示。正式实现仍需同版截图复审。
- 验收多番多季、跨年、未知季度、批量同秒添加、部分暂停及完成切换。进度刷新保留展开状态、选中任务与滚动锚点。折叠不能误选整组，批量操作含隐藏项须明确范围，删除前确认。逐集操作核对原任务，视图排序不得更改 qB 队列或触发下载。验收亮暗、键盘、读屏、最小窗口及高 DPI。

## REQ-079 按番剧更新时间定时追更与站点降负载

2026-12-31 用户提出，P3 调度优化。已调研，待排期和实现。关联 REQ-009、050、054、061、075，详见[更新时段方案与回放算例](workbench/docs/req079-release-window.md)。

- 有可信排期时，到每部番预计更新点开始定时查一段时间，找到目标集后提前收尾，未找到则逐级降频并持续补漏。考虑字幕组延迟、改档、跨日、连播和休眠恢复。时间不可靠时保持常规检查。手动同步、首次追番和选集无需等窗口，遵守暂停、站点限制和失败恢复。
- 复用共享 RSS 与缓存，同站错峰限流并尊重 Retry-After。按站对照请求量、峰值、限流和拒绝响应，同时测新集可用到发现的延迟、漏集和重复入队。不得以减少检查为由漏追，也不承诺降低封禁概率。未改队列或运行参数。

- 2026-12-31 用户补充启动时机。软件随开机启动、手动启动、唤醒和恢复联网时只补到期项，在线期间按间隔与预计更新点共同调度，合并错过的检查并跨重启保留冷却。短会话与持续在线分别测请求和延迟。详见上方方案的开机回放。无新增开机任务，未改自启设置。

- 2026-12-31 用户确认另立窄需求 **REQ-089「今日更新优先同步」** 先落地，只调整同步检查顺序；本项保留为后续完整调度与站点降负载方案，不因 REQ-089 自动入队。

## REQ-080 番库退出批量管理时偶发海报绘制异常

2027-01-01 用户确认补回队列。因存在进程异常退出风险，在当前在途 REQ-084 收尾后优先调查，尚未修复。

2026-12-31 pc-b，P1 风险待调查。REQ-069 桌面全套隔离测试 .dsh/req069/full8.log，Windows .NET 10 168 DPI，番库管理中连续 Esc 清搜索、退出管理，再进入并处理窗口消息时进程一次异常退出。Poster.OnPaint 在 Library.cs:124 读取 Parent!.BackColor 时 NullReferenceException。期望控件脱离父容器时安全跳过绘制。未观察到数据丢失，尚未证实真实安装版发生。暂避快速重复切换，单独复验 --library-check 与全套。与重复添加无同一根因证据，不混修。

**2027-01-01 pc-b Codex，基线 22ed654，Windows .NET 10，168 DPI。** 已复现并修复。海报控件在父容器移除后仍可能收到绘制消息。首绘前跳过脱离、释放中和已释放控件，回调后再检查一次并读取当前父容器底色。保留尚未触发的首次加载；不改布局、订阅和管理手势。

- 参考 [WinForms v10.0.0 Remove](https://github.com/dotnet/winforms/blob/v10.0.0/src/System.Windows.Forms/System/Windows/Forms/Control.ControlCollection.cs#L286)、[带句柄移除测试](https://github.com/dotnet/winforms/blob/v10.0.0/src/test/unit/System.Windows.Forms/System/Windows/Forms/ControlTests.ControlCollection.cs#L2118) 和 [释放后访问控件资源问题 #14839](https://github.com/dotnet/winforms/issues/14839)，构造句柄仍在但 Parent 为空、已有缓存、回调移除或释放等边界。公开 [蜜柑 RSS](https://mikanani.me/RSS/Classic) 200、100 项，仅元数据。
- 本机 .dsh/req080/ 下 red.log 精确复现原 Library.cs:124 NRE，lib.log 为 dotnet run --project Tests/Desktop -- --library-check 70 项，含 100 次带句柄脱离与重挂；full.log 桌面全量 1976 项通过。stress.log 独立测试副本追加 36 轮管理、搜索、双 Esc、主题、滚动、缩放，71 项通过。未操作安装版。
- M Plan/Go Plan 官方 CLI 0.9.3 OAuth 模型列表无 M4，官方 API MiniMax-M4 high 额度未知。minimax-review.ps1 -Effort high 设计 0 图 -MaxTokens 12000、24000 两轮均 stop=max_tokens 无正文（design.log 81/12000，design2.log 133/24000），按回退规则由 owner 比较，选脱离即跳过，避免备用背景污染缓存。视觉复审同版 4 张脱敏图 visual.log 9011/3941，确认工具栏与选中样式恢复，首卡占位字疑似重影。基线及修复版管理/退出原图区域 x430–634 y420–504 浅深色逐像素摘要各自相同，M4 high 对照 4 图 compare.log 8871/6590，确认字形属既有问题，另留观察。REQ-043 仍缺同包全流程，暂不外测，未部署。

## REQ-081 字幕调时精简为辅助小工具

2026-12-31 用户修订，P5。保留自动对轴。手动调时只作偶尔使用的小功能，避免在播放界面突出显示，也不要在小窗堆放说明。关联 REQ-019、020、021、046、074、076。本次修订取代原先在界面常驻展示全部限制和说明的要求。

- 现有「选集播放」「本地视频」保留低强调的手动入口，不在播放流程插入步骤。自动字幕匹配、人声对齐、时间轴算法和播放器行为不变。
- 小窗只放选择字幕、圆角偏移输入、一行示例或即时反馈、关闭和当前可用的副本操作。示例用「-500 提前半秒，+500 延后半秒」。不常驻多行说明。ASS 精度、文件限制及原件保护按需提示，完整规则放使用说明。保存成功提醒手动加载。另存与撤销避免在同一位置连击误操作。
- 保留原校验、同目录命名、防覆盖和原件保护。撤销仅停用未编辑副本并保留独立 .disabled 备份。既有副本仍可撤销。
- 验收亮暗主题、缩放 100%–200%、高对比、键盘焦点、无效输入、已有或已编辑副本、重复撤销及原件不变。运行字幕工具、界面专项和桌面回归，精简版另做 M4 审图及 DSH 只读复核。不部署。

**原方案与证据（历史记录）**

- MiniMax Code 在 pc-b 完成布局比稿。M Plan/Go Plan 订阅通道，会话 `mvs_dd8543c8155d4fdcacee5129acc04a90`，模型 `minimax/MiniMax-M4`，effort 为会话默认、未显式指定，用量和剩余额度未知。3 张输入为原字幕调时明暗图和添加磁链样式基准。S1–S12 涵盖输入框样式、按钮间距、信息层级、网格、状态区分、安全提示、文案重叠、垂直节奏、边距、按钮宽度、禁用态与关闭入口。原裁定采用 A（536×354），避免 B 在小屏滚动。保留两档字号，Tab 与视觉顺序一致，先校验文件再校验偏移，复用 CollectionField 错误态。设计原文在规范根 .dsh/req081/m4-design-reply.txt，基线图在 baseline/。
- Codex 原方案验证见 [PR #144](https://github.com/KagaMiku39/miku-bangumi/pull/144)。本机 MCode CLI 0.9.3 订阅列表未提供 M4，官方 API MiniMax-M4 high 补做设计 0 图 297/556 tokens。两轮视觉各 4 图，3227/4834、3162/3273。首轮后区分 SRT 与 ASS、补单位和目标提示。二轮无阻断，提示成功状态文案重复。规范根 .dsh/req081/ 下 design-high.log、visual.log、visual2.log。该版未合并，不能代替新方案验收。

**修订方案**　官方 API MiniMax-M4 high 0 图 313/1809 tokens，.dsh/req081/compact-design.log。采纳 448×246 小窗、单行反馈与按状态显示操作，保留播放页布局。

精简版验收（pc-b，2026-12-31，未部署）见 [PR #144](https://github.com/KagaMiku39/miku-bangumi/pull/144)。规范根日志目录 `.dsh/req081/`。
- 订阅 CLI 未列 M4，官方 API MiniMax-M4 high 审查 175% 明暗、ASS 非法偏移和另存成功共 4 图，2099/4032 tokens，余额未知，compact-visual.log。唯一低优先级意见是成功提示距按钮约 9 px。复看 784×430 原图，字形下沿约 y=293，按钮上沿 y=330，实际约 37 px。各状态共用固定单行，保留间距。另存与撤销分居左右，关闭位置固定，避免连击误撤销。
- red.log 记录原输入框回归测试失败。small1-1.log、small1-0.log 分别为 100% 和 175% WinForms 明暗实窗 134/70 项通过。150%、168%、200% 为几何投影和字体测量，高对比为控件分支验证，未切换系统。字幕专项 subtitle-check.log 61 项、桌面 small-full.log 1963 项通过。早期过短临时路径触发 PlaybackPathTests:95，改用正常长度的隔离目录后通过。
- verify.log 记录 ASS/SRT 自动与手动校验。取 [libass 09cf8a2 ASS 样例](https://github.com/libass/libass/blob/09cf8a213e6e758f65948e6376bde7a1019a0451/compare/test/sub1.ass) 验证时间戳偏移 +500 ms 后撤销，原件及备份哈希符合预期，见 real-ass.log。DSH 最终提交复核以 PR 同版记录为准。

## REQ-082 网页版资源站：番剧磁力包/种子包（Azure 纯网站；无本地 Agent/不读本地目录/无播放器；先调研）

2026-12-31 用户提出，**P4 新功能/架构，先调研与登记，暂不进入执行队列**。关联 REQ-041、REQ-042、REQ-043、REQ-056、REQ-058。用户问题：能否在现有软件基础上做网页版，部署到通过 GitHub Student Developer Pack 开通的 Azure 学生订阅（约 100 美元额度）？最多多少人同时访问、会不会卡？要求先调研 GitHub 等开源项目做法，再总结整理成需求。

**用户 2026-12-31 最终口径（确定范围）**：

- 网站整体部署在 Azure，**站长侧不挂任何本地 Agent/本地程序**；它是一个**纯资源检索站（磁力/种子站）**。
- 资源主要是**磁链/种子**：用户点进一部番剧，得到一个**磁力包/种子包**（该番/该季的磁链列表、磁力文本/JSON，或合集 `.torrent`/批量磁链），**下载/复制后由访客用本地 qBittorrent 等打开**，解析出全部集数/文件并下载到访客自己的磁盘。
- **不读取访客的本地文件夹、不做网页播放器/在线播放**；网站只负责检索与提供磁力包/种子下载（访客下载后用本地播放器/下载器处理）。
- **没有自动追番、没有同步、没有定时追番/自动补集/自动下载**；这些只在本地桌面端。
- 要复用**现有种子检索与合集/集数解析算法**（多源检索、合集/特典/半集/季/集号识别、过滤、合集内文件列表解析等），不是重造检索。

**“磁力包/种子包”形态（建议，待确认）**

- **番剧页 → 磁力包**：按番剧/季聚合候选发布；每条列出：标题、字幕组、来源、画质/规格、大小、做种数、磁链（magnet URI）、可用的 `.torrent` 下载链接（若源站提供）、依据合集解析得到的集数范围/单集号/特典；有合集磁链时优先提供合集（本地 qB 打开后看到全部集数/文件），没有合集时把单集磁链汇总为一包。
- **打包方式**：① 页面磁链列表 + 一键复制/下载 `.txt`/`.json`（磁力包）；② 下载源站 `.torrent`（或整理成 `.zip` 种子包）；③ 批量磁链文本（每行一个 magnet）；④ 合集 magnet/种子。MVP 建议至少 ①+②，并标明集数说明与来源。
- **解析边界**：现有合集解析可判断合集/集数范围与内部文件列表（在获取到 `.torrent` 时）；仅磁链时，站点在访客打开 qB 前可能无法保证完整文件列表，只能依据标题/合集解析标注“预计集数/范围”；实际文件列表由访客本地 qB 解析。若要求“点开就知道精确全部集数”，站点需抓取并解析公开 `.torrent`（只存小体积元数据/缓存，不存媒体），并遵守源站规则。
- **浏览器行为限制**：网页不能自动启动访客 qB；可提供“复制磁链/下载种子/点击 magnet 链接（由系统已注册的下载器接管，浏览器可能提示）”，不把“自动调用 qB”当纯网站能力。

**确定范围（MVP）**

- **Azure 侧**：Web 前端 + 轻量后端（多源检索、合集/集数解析、结果缓存、磁力包/种子包生成、`.torrent` 链接整理、限流/冷却、可选的简单邀请/鉴权）；**不存媒体、不做 qB 下载/做种、不做自动追番/同步、不做访客本地目录读取、不做网页播放**。检索在 Azure 发起，遵守各源站规则/冷却/robots/限流；缓存检索/解析结果，减少源站压力。
- **访客侧**：浏览番剧页 → 下载/复制磁力包或种子 → 用本地 qB 等打开 → 解析集数并下载到访客磁盘 → 本地播放器观看。网站不参与下载/播放/本地磁盘访问。
- **检索算法复用**：优先把现有源检索（Nyaa、动漫花园、AnimeGarden、蜜柑等）、合集/集数解析、去重/过滤、安全边界（非法/控制字符/恶意磁链等）迁移或重写为服务端逻辑；输出与桌面端一致的集数/合集识别结果；源站不可达/限流/解析失败如实提示，不靠提高频率或绕过限制。

**调研结论（2026-12-31，只读；未登录 Azure、未构建/压测；详见[网页版与 Azure 部署调研](../workbench/docs/web-version-azure.md)）**

- **可以做，形态是纯资源站**：与桌面版是两套产品形态；现有 WinForms/本地 qB/本地磁盘逻辑不能直接搬上 Azure，但**种子检索/合集解析/过滤规则**是核心可复用资产，可改造成 Azure 后端。工作量主要在 Web 前端、检索后端/缓存限流、磁力包生成与集数解析；不是“把桌面界面挂上去”。
- **开源参照**：Nyaa、动漫花园、Mikan 等本身就是“检索 + 磁链/种子分发”的纯网站形态（只索引/分发链接，不存媒体）；AutoBangumi/ani-rss/Sonarr 是“Web + 服务端下载/整理”的另一类；qBittorrent WebUI 是“本地 qB + 浏览器控制”的另一类；Jellyfin 是服务端媒体播放。本需求最接近**资源索引/磁力站**，可参考其检索/缓存/限流/种子链接与版权/下架处理。
- **可行性与风险**：检索从 Azure 数据中心 IP 发起，部分源站可能拦截/限流（需缓存、退避、多源回退与实测）；磁链/种子可能无种、失效、错季/错集或含恶意内容，需沿用安全过滤并在页面标注来源/做种/大小等，不保证可下载；版权/合规上只做索引与链接、不存媒体，但仍需遵守源站规则、响应下架/投诉；学生 Azure 用途（教育/非商业）需向 Microsoft/学校确认。

**并发与性能（纯资源站，量级估算；不是压测结论）**

- 检索/看番剧页/下载磁力包（文本或小 `.torrent`）：流量很小，Azure 小规格（App Service 或小 VM）可支持**远多于 10 人**的轻量浏览；真正限制是**源站限流/风控**与缓存命中率；建议按站限流、缓存检索/解析结果、失败退避。
- 磁力包只有几十字节到几百 KB；访客下载媒体用其本地 qB/网络，**不经过 Azure**，没有媒体出站费用（Azure 出站前 100 GB/月免费等计费基本不涉及）。
- “多人同时用”：网站承受的是检索/解析/缓存请求，不是视频流量；1–10 人级通常不卡；大量用户同时触发多源检索时需排队/限流/缓存，避免源站封禁。
- Azure 学生公开资料：约 $100、12 个月；小规格 VM/App Service 成本约每月几美元到十几美元量级（按实际 SKU/区域）；学生额度用途限教育/非商业研究或为其开发/测试/演示，**面向朋友长期运行的资源站是否适用需先向 Microsoft/学校确认**；区域 allowlist、到期禁用、关机不释放计费、出站/IP 等坑需核实。

**要求（若用户确认推进）**

- **阶段 0（先调研/确认，不写生产代码）**：① 磁力包格式与范围（按番/按季？合集优先/每集一条/两者都给？是否需要 `.zip` 种子包？）；② 是否必须由站点解析 `.torrent` 精确列出合集内全部文件/集数（涉及抓取/解析公开种子的合规与源站规则）；③ 数据来源与站点（Nyaa/动漫花园/AnimeGarden/蜜柑等）可达性、规则与合规；④ 使用人数/是否需要账号/邀请；⑤ Azure 实际订阅/区域/到期日/预算；⑥ 学生条款用途、版权/下架/投诉处理边界。产出数据流、页面/接口、缓存限流方案、成本估算；未确认前不部署、不购买/变更 Azure 资源、不改账号/凭据。
- **阶段 1（推荐 MVP）**：Azure 资源站；按番剧/季展示多源候选与解析后的集数/合集信息；每条含磁链复制、可用的 `.torrent` 下载链接；提供磁力包（复制全部/下载 `.txt`/`.json`；有合集时突出合集磁链/种子）；页面说明“用本地 qB 打开可看到全部集数/文件”；源站冷却/缓存/限流与失败提示；无自动追番/同步；不存媒体/不做种；移动端基础适配；不代理媒体。验收：用公开元数据与合成/开放许可种子样例核对合集/单集/特典/半集/季标签与桌面端解析一致；本地 qB 打开磁力包能解析出预期文件（用开放许可/合成种子，不下载版权内容）；缓存/限流/失败回退；小规模并发压测。
- **阶段 2**：可选账号/邀请、收藏/历史、更多源、种子元数据解析与“精确集数清单”、失效/无种提示、磁力包格式增强；仍不做服务端下载/自动追番/同步/本地目录/播放器。
- **阶段 3（可选，另立需求）**：任何服务端媒体存储/代理/转码/全托管或访客本地文件播放均需重新评审版权、成本、平台政策后再定。

**非目标（MVP）**：不在站长/访客安装 Agent；不读取访客本地文件夹；不做网页播放器/在线播放；不自动启动访客 qB；不做自动追番/同步/定时追番/自动补集/自动下载/订阅管理；不在 Azure 存媒体/做种/代理下载/转码；不公开注册（除非确认）；不绕过源站限制；不承诺磁链可用/有种；不把“预计集数/范围”冒充精确文件列表。

**待用户确认**：① 磁力包格式：每番一个包（含所有发布/集数磁链）还是每季/每合集一个包？合集优先/每集一条/两者都给？是否需要 `.zip` 种子包？② 是否要求在网站侧精确解析合集内全部文件/集数（需抓取公开 `.torrent` 元数据）；还是只标注解析出的集数范围、由本地 qB 显示完整列表；③ 源站范围与合规/下架/投诉要求；④ 使用人数/账号/邀请；⑤ Azure 订阅/区域/到期日/预算；⑥ 学生条款用途。

**来源**：[网页版与 Azure 部署调研](../workbench/docs/web-version-azure.md)（含 AutoBangumi、ani-rss、Sonarr、qBittorrent WebUI API、Kazumi、Jellyfin、AList 与 Azure 学生/条款/价格/区域/备份等链接）；本仓库 `README.md`、`MikanDesk/Collections.cs`、`CollectionEpisodes.cs`、`CollectionPreview.cs`、`TorrentGuard.cs`、`Downloader.cs`、`stream-playback.md`、`remote-updates.md`。

**补充调研（2026-12-31，用户询问少量人直接观看/存 5 部番剧；暂不纳入 MVP，待确认）**：详见 [Azure 存储与观看调研](../workbench/docs/azure-storage-streaming.md)。要点：① Azure $100 是额度非固定容量；5 部 1080p×12 集约 90 GB 可放 128 GiB 数据盘（约 $9.6/月），5 部×24 集约 180 GB 需 256 GiB（约 $19.2/月），另需 OS 盘/公网 IP/出站；② 少量人（1–3 人）可行：方案 A 上传到 Azure（PC 可关；约 $20–45/月量级；$100 约 2.5–5 个月；MP4 直放，小 VM 不适合转码），方案 B 本地电脑中转不存媒体（PC 必须常开、需主动出站隧道、不能直接连；家庭上行 10–15 Mbps 约 2–3 路 5 Mbps；约 $10–34/月量级；首帧/多跳稍慢）；③ 无论 A/B，Azure 出站/学生条款/版权合规仍是风险，建议私人邀请、只放有权使用内容；④ 是否把“在线观看/存储最多 5 部”作为 REQ-082 阶段 3 或另立需求，待用户确认；不改变当前“纯资源站（磁力包）”MVP。

**结论边界**：以上为公开资料与只读代码核对，未登录 Azure、未构建/压测、未实测源站可达性/浏览器行为/真实费用；不构成购买或部署建议。

## REQ-083 字幕调时短片段预览与暂停

2026-12-31 用户反馈自动对轴偶有偏差，手动调整时视频还在继续播放，难以对照同一句对白。P4，关联 REQ-019、020、021、081。开发版和稳定版发布后再优化，不进入本轮队列，不阻塞发布。自动对轴继续保留。

- 待调查具体播放器、版本、播放方式及触发时机，区分一直播放与暂停后自行恢复。当前 SubtitleDialog 只处理文件，Host.PlayStream 将播放交给外部播放器。先核对 PotPlayer、VLC 的定位、暂停及临时字幕能力，再定实现。
- 建议在手动调时中按需展开预览。以当前对白为锚点，偏移前后可反复试听同一短片段，到点暂停。输入数值、另存、取消和关闭均不自行续播。只操作本次选定的播放会话。无法可靠控制时明确提示，保留手动另存。
- 验收覆盖原先播放与暂停、正负偏移、连续重播、片头片尾、切集和播放器中途退出。预览不覆盖原件、不改观看进度、不落正式副本，确认后才按 REQ-081 另存。默认界面仍保持简洁。

## REQ-084 我的番剧单击详情、全部集数与点集自动下载边看

2026-12-31 用户反馈并拍板，P2。关联 REQ-042、046、049、060、072，以及构建交付 REQ-043/056。原话要点：“都是单击打开，就是所有状态都可以然后加载的时候有点动画不要让别人以为软件点了没反应，然后打开之后可以点集直接在线观看，会自动下载。”**取代用户早先口头说的双击方案：普通模式统一单击打开，不要求双击。**

**现状与证据**：安装版 `0.4.12+b547800` 早于 REQ-060 的 #130（见 REQ-060 版本缺口），下载中集的选集按钮不可点；公开 test.2 也不含 #130。当前 main 上仍有交互缺口：`Library.cs:476-485` 仅在已有 `Episodes()` 时打开选集，无任务的“等待新集”卡只写状态栏文字，单击/双击都进不去；`Library.cs:246-254` 只枚举已有任务（及蜜柑待选），无法列出该番全部已播集；`EpisodePlayback.cs:10-12` 对未下载集返回“待下载”且不可点；详情无“查找片源/加入下载/缓冲”的过程反馈。

**范围与验收**

- 普通模式单击任意番剧卡（含等待新集、同步中、无集数、取源失败、已下载/下载中）都进入该番详情；管理模式单击多选、Ctrl/Shift、Esc 退出及右键单部操作不变，本地文件夹卡沿用浏览。点击后立即出现加载动画/占位与明确进度，不能只静默写状态栏；短时请求、长时加载、失败、取消/重复点击都有可区分反馈，重复点击不叠加请求/任务。
- 详情列出该番**全部已播集**（以既有任务、候选和 Bangumi/蜜柑/Yuc 等可确认资料为准）：已完成/本地、下载中、未下载已播、未播出/未定档（有可靠资料时）、无可用源分别标状态；不编造集数、不把未知当未播出。标题、集号、字幕组/版本、进度与下一步可读；筛选/排序/集号规则沿用现有约定并明确特别篇。
- 点任一集：已完成/本地直接播放；下载中按现有边下边看条件进入；**未下载集自动查源并加入下载，随后按分片校验启动边下边看**（有已校验数据才播）。过程显示“正在查找片源/正在加入下载/正在缓冲/可播放/等待数据/失败原因”，失败可重试；不要先把用户丢到“选集下载”弹窗。复用现有检索、去重、下载计划、qB 任务与 `Streaming` 回环流；不重复添加、不覆盖手动集序/只追最新/单独暂停，全局暂停时按既有规则不派单。
- 等待新集/无集数卡进详情后，显示追踪基线、最近检查、下次检查、最近错误和“立即同步”；立即同步应真正发起该番查询并展示结果，不等 15 分钟冷却，失败与正常等待可区分。
- 播放范围按用户确认：仅本机边下边看/播放器（PotPlayer/VLC；系统默认不进入边看），不新增资源站网页播放器、盗链或第三方在线源。既有 REQ-042/060 的分片校验、策略恢复、播放器退出边界保持。
- **新构建前置**：验收必须用包含 #130（并含本项修复）的新构建；旧安装版与 test.2 的失败是版本缺口，不能记为本项通过或新回归。按 REQ-043/056 的构建、检查与交付流程，不自动部署安装版；无新包时明确记录“待新构建”，不冒充实机通过。
- 开源依据：qBittorrent `transferlistwidget.cpp` 的单击选择 + 双击/Enter 打开详情与显式播放；AutoBangumi 点海报进信息页（`docs/feature/bangumi.md`）；Jellyfin 剧集列表/Next Up；Kodi 可配置“选择动作”。没有跨产品统一的双击惯例，采用用户指定单击打开。反馈时效参照已直接访问的响应时间/进度提示指南（见调研文档），不把动画当唯一进度信息；错误与等待均给文字。
- UI/交互变更按 REQ-001 由 MiniMax-M4 先做布局/状态比较，再以同版脱敏截图复审（记录实际通道、模型、effort、截图数、用量/额度、发现、采纳、日志）；并按 DSH 只读审查与隔离测试验收。测试覆盖各状态卡、空/等待/失败、全量集数与特别篇、点未下载集自动入队并边看、重复点击、暂停、缺播放器、源失败/零种、下载中完成、关闭重开与全量桌面回归；实机验收需新构建。

**2027-01-01 pc-b Codex · #150**。在 959abab（含 #130）上复用选集窗口与原有分片验证，单击普通海报即开，基线/最近/下次检查、上次错误和单番查询分栏。查询独立于定时同步，保留手动顺序、只追最新与暂停状态。集数来自已有任务和候选、单集检索、精确匹配 Bangumi 动画的分页资料，单独显示特别篇。单击加入未下载集，复核未决添加后再按文件归属、元数据和分片条件播放。关闭取消查询与尚未提交的操作，已提交的任务保留回执。

- 参考 [Bangumi v0](https://github.com/bangumi/api/blob/master/open-api/v0.yaml)、[空页 #242](https://github.com/bangumi/api/issues/242)、[类型问题 #246](https://github.com/bangumi/api/issues/246)、[Jellyfin master 缺集测试](https://github.com/jellyfin/jellyfin/blob/master/tests/Jellyfin.Providers.Tests/Tmdb/TmdbMissingEpisodeProviderTests.cs)，覆盖空页、异番、分数集、SP、未知/未来日期。公开请求 [蜜柑 RSS](https://mikanani.me/RSS/Classic) 与 [龙猫](https://api.bgm.tv/v0/episodes?subject_id=302&limit=2) 成功。实网暴露续季连续编号，按同条目正片数 eps 和完整目录隔离，未用含额外条目的 total_episodes 猜集号。目录不完整时仍依赖原片源匹配，不能保证识别所有无季标发布。
- Win 175% 隔离 dotnet build MikanDesk -c Release，DLL SHA256 E2BA003750AD725B55126B9C21022D49ADBF6E73723821A4200BEEB96124325B，既有 Glass.cs CS0649。反射调用同一新程序集的实网检索、剧集接口与测试模式详情窗口，向窗口传入本次结果。[葬送的芙莉莲](https://api.bgm.tv/v0/subjects/400602) 88 候选与 31 条资料合并为 28 正片和 3 特别篇，19 集可下载，未混入第 31–38 集。无真实媒体下载。dotnet run --project Tests/Desktop -- --detail-ui 21 项通过，含超时回执去重、全局暂停、重复点击、关闭、System 限制、模拟 qB 与合成 MKV 的真实回环及策略恢复。播放器为预览回调，未声称真实播放器实播。
- 全量桌面最终独立复跑 1971 项通过，含管理、暂停、弱源、缓冲转完成和策略恢复。前一次季度弹窗焦点断言失败，未修改该用例，重跑通过，保留偶发风险。
- M Plan/Go Plan 官方 CLI 0.9.3 的 OAuth 模型列表无 M4，使用官方 API api.minimax.cn/anthropic 的 MiniMax-M4 high，额度未返回。设计 0 图 140/9808，采纳顶部同步条和错误分区，沿用可聚焦集按钮。四态各 4 图，三轮输入/输出 6347/3495、6309/4122、6217/8028。已区分下载进度与播放器、增加可下载计数、弱化批量入口，复核无遮挡。末轮条件项已核对 SettingsUI.cs 的设置→常规支持全局播放器，系统默认仅下载。保留上次后台错误与独立手动查询结果，加载中禁用重复查询。日志在 pc-b 规范根 .dsh/req084/{design,visual,visual2,visual3,ui,release,smoke3,full,full2}.log，DSH 包及复验见 #150。REQ-043/056 仍缺同一候选包安装至卸载全流程，暂不建议外测，未发布或部署。

- #151 同步后按 DSH 意见先复现蜜柑候选回执丢失，改为验证同哈希、同归属目录后接回，不自动继续暂停项。已提交记录优先于中途取消，播放前仍检查任务。专项增至 23 项通过，red.log、ui.log。新 Release DLL SHA256 AD6633A2F3E7F4B31673EB280FF103EFE0F0054FE8BED1375D9A4B12608C4768，实网窗口复验仍为 31 项、19 可下载（release4.log、smoke4.log）。同版 MiniMax-M4 官方 API high 4 图 6512/8215，额度未知，无遮挡或确定阻塞，已核对同步互斥、批量入口空态反馈与全局播放器分支（visual4.log）。

- 4344358 复审后，蜜柑提交与全局暂停使用同一锁，保留已接受回执，关闭后不启动播放。刷新时映射播放高亮至新控件，专项 24 项、桌面全量 1971 项通过。Release DLL SHA256 869C0192495851255A353B1117EE40A0D6118474615C1D1DE03101EFBA3EE9B1，复验实网 31 项（19 可下载），日志 release6、smoke6、full6、ui。MiniMax-M4 官方 API high 每轮 4 图，visual5.log 6388/7925，采纳后台错误独立放置、同步中禁用改名、明确仅下载与设置路径。visual6.log 6270/11744，额度未知，无遮挡。复核其语义疑问，0 是当前已列项数，空态另有“暂无已确认剧集”和查询进展或错误，后台上次错误已与手动结果分区；样例为 downloading 初始进度 0%，非排队。批量入口允许另行搜索。

- dc85778 全部七包复审后补强正片编号连续性、特别篇重复刷新去重、自动同步互斥和提交锁内候选复查。最终 26 项专项、1971 项桌面全套通过。Release DLL SHA256 A7E774FD77636D5DBBF7EB77D2513C8406BF5B9968FF05C27C78AF86BA6CE670，实网 88 候选合并后 31 项、19 可下载。MiniMax-M4 官方 API high 同版 4 图 6283/6332，额度未知，确认历史与当前分区、仅下载提示有效，无阻塞。计数沿用当前列表，重试/重复点击另有用例。日志 ui7、full7、release7、smoke7、visual7 位于同一目录。

- 57163c1 七包复核后补充蜜柑候选派发前持久化、回执超时按归属主动对账，关闭可结束未派发与播放前列表等待。专项 27、全量 1971 项通过；新 Release DLL SHA256 966CEA5B43DD9CD48030E158C87BF0DC6B56CF105E17FD5E0F49DE79264473C3，实网 88 候选与 31 资料仍为 31 项。官方 API MiniMax-M4 high 4 图 6434/4898 额度未知，确认四态、错误分列与计数无阻塞。日志 ui8、full8、release8、smoke8、visual8。资料独有的特别篇没有可信源映射时只重新查源，不套用正片编号。

- 6187ccc 七包复核后先复现查询期间后台新增任务导致需要第二次点击的问题，再让重查结果走相同点击校验，特别篇按原资料键定位，空参保护。raceRed.log 复现，ui9.log 29 项，full9.log 1971 项通过。另用隔离副本对比候选超时前后有无同目录任务（counter.log）。新 Release DLL SHA256 08BEDD43CFB2407FAF862CA4F4355E2CB5DF07B47706EBFF01C43DECA4B349B0，实网仍 31 项（release9、smoke9）。MiniMax-M4 官方 API high 4 图 6368/6468，额度未知，状态清楚无遮挡（visual9）。复验批量入口按原需求只针对当前番、不继承多选，重复点击复用会话且不重复添加。

- 587fc25 七包复核后复现 th-TH 非公历环境错读 API 日期，改为固定公历，dateRed.log 先失败，ui10.log 30 项、full10.log 1971 项通过。Release DLL SHA256 EF1ED46604F5F2CE0E9C3FE1694063621AB1C46D17D572B0FA8B089594685B9F，实网 88 候选合并为 31 项，19 可下载（release10、smoke10）。官方 API MiniMax-M4 high 4 图 6312/1858，额度未知，确认计数与状态一致、无遮挡、无阻塞（visual10）。

## REQ-085 下载列表右键作用对象、移除与停止边看语义

2026-12-31 用户反馈，P2。关联 REQ-042、072、076、054；同步规则见 REQ-086。用户：“下载列表右键之后无法删除，只能够单选再删除所选，逻辑混乱。右键进入播放可以，但是退出播放又是什么意思？”

**现状与证据**：右键菜单只有“播放 Enter / 退出边看 / 暂停所选 / 继续所选 / 外部下载… / 换下载器… / 复制原目录 / 打开目录”，无移除/删除（`Library.cs:307-319`）；右键不改变选中（`Theme.cs:19-55`），菜单依赖 `SelectedItems`；底部仅有选中时“删除所选”，无选中时为“清空列表”，右键未选中行后直接点底部会作用到旧选择或全部，容易误解（`Library.cs:601-610`、`ClearDownloads.cs:120-141`）。代码中实际文案是“播放 / 退出边看”，没有“进入播放/退出播放”；`退出边看` 只结束本应用供流并恢复本次 qB 策略，不关闭外部播放器、不暂停/删除任务（`Actions.cs:181-186`、`Streaming.cs:900-940`），普通已完成播放没有可退出的会话。

**范围与验收**

- 右键任意行明确目标：若右键行未选中，将其设为唯一选中并让菜单/操作对象清晰可见（保留多选时右键已选行；若做“仅此部”菜单，必须显式标注且不丢多选，不能悄悄作用到旧选中）。菜单显示作用范围/数量；右键菜单提供“移除任务…”（保留文件）与“移除并删除文件/移到回收站…”（移除并回收）入口，同时保留底部批量操作；无选区时“清空列表”不得被误认为单行删除，确认文案、数量和默认按钮继续保守（默认保留文件、默认取消）。
- 术语拆分清楚并贯穿菜单、按钮、确认框、提示与说明：“停止下载/暂停所选/继续所选”（保留任务与文件）、“移除任务”（只移除列表/任务记录，文件保留）、“移除并删除文件”（核对后回收）；删除仍保留追番时明确提示“下次同步会重新获取，如需停止请取消追番”（REQ-086）；外部任务/未知文件/共用目录仍按既有保护拒绝或保留，不误删。
- 播放语义统一：已完成/本地用“播放”，未完成可流式用“边下边看”；普通播放没有“退出播放”菜单项；仅正在由本应用供流的任务显示“停止边看（恢复普通下载）”，其效果是结束供流并恢复本次 qB 策略，不删除任务/文件；不关闭播放器时在菜单/提示中写清，不用“退出播放”这一含义不明的文案。若用户要求停止边看同时关闭播放器，需单独确认并处理播放器复用/用户自有窗口边界，不默认关闭。
- 键盘与可访问性：右键不是唯一入口，保留 Delete/Enter 与菜单键；选中、焦点、已选数量与作用范围可辨；筛选隐藏项、空列表、全部暂停/切换中、正在边看/已完成/错误/外部任务/缺文件等状态分别验收，避免误操作。
- 开源依据：qBittorrent `transferlistwidget.cpp`（2026 抓取）`selectedRows()` 菜单、`Stop`/`Remove`/`Delete files` 分离、删除确认的可选文件勾选、Delete/Return 快捷键；JDownloader 链接/包右键菜单；Sonarr Activity 的单行队列移除/移除下载客户端/Blocklist；NN/g 批量操作（已选数量、作用范围、反馈）与 WCAG 2.1.1 键盘可达（右键不作为唯一入口）。
- 验收：右键未选行/已选多行/右键已选行/多选中右键未选行、无选中、筛选外隐藏项、保留文件与回收文件、取消、暂停/继续、按 Delete、外部任务、边看中/已完成/错误状态、误清空防护、文件/目录安全边界与全量桌面回归；UI/菜单/确认框按 REQ-001 做 MiniMax-M4 与 DSH 审查；不改变既有回收核对与确认默认值。

2027-01-01 #153 pc-b Codex（隔离验证，未部署）：右键未选行单选、已选保留多选，空白不动。菜单显示数量，菜单打开后、等待和确认后核对任务及选区。底栏清空全部列出隐藏数，Delete 仅选中，保留文件与回收分开，回收须主动勾选，默认取消。仅供流中显示停止边看，不关闭播放器。追番同步提示按用户决策，实际清除 Dismissed 与回补顺序留给紧接的 REQ-086，当前不可作为同步已恢复的验收依据。

- 取样依据：[qBittorrent 5.1.4](https://github.com/qbittorrent/qBittorrent/blob/release-5.1.4/src/gui/transferlistwidget.cpp) 选中行取值，[误勾回收反馈](https://github.com/qbittorrent/qBittorrent/issues/20138) 分离文件操作，[WinForms 10.0.0](https://github.com/dotnet/winforms/blob/v10.0.0/src/test/unit/System.Windows.Forms/System/Windows/Forms/ListViewTests.cs) 焦点与选择分别断言。沿用原网络 GET [蜜柑 RSS](https://mikanani.me/RSS/Classic) 100 条公开元数据，仅确认站点结构，未下载媒体。
- WinForms .NET 10，dotnet run -c Release --project Tests/Desktop 1985 项通过，175% 实际窗口消息覆盖多选换行、菜单键、Shift+F10、Delete、过期菜单、取消与隐藏范围、共享文件保护、模拟 qB 真实回环供流及策略复原。额外 96dpi 隔离副本 100 轮菜单/暂停/切换/过滤通过。未操作安装版、真实用户文件或外部播放器。日志 .dsh/req085/{release,stress}.log。

M Plan/Go Plan 本机官方 CLI OAuth 无 M4，采用官方 API MiniMax-M4 high，未返回剩余额度。设计 0 图 274/10912，采用全宽列表、保留多选、空白不弹菜单。首审 4 图 4448/9562，两个独立场景未发生选区扩大。采纳清空全部标题和按钮、默认取消加 Enter 焦点提示，并补测两种范围按 Enter 取消、回收初始禁用。日志 .dsh/req085/{design,visual}.log。

复审官方 API MiniMax-M4 high 4 图 2077/6285，未返回剩余额度，安全默认值和裁切通过。保留用户要求的“移除并删除文件”，说明及确认框明确回收，未勾选不回收任何文件，勾选后说明未完成文件和共用文件。按复审建议额外隔离复测两项右键两入口均显示所选 2 项，空格取消后仍为两项。最终 Release 全量 1987 项通过。日志 .dsh/req085/{visual2,pair,final}.log。

## REQ-086 取消追番与删除后的重新同步规则

2026-12-31 用户反馈并拍板，P2。关联 REQ-010、011、046、049、054、072、089。用户：“取消追番后重新同步应该是会忽略这个番剧的，删除是可以同步回来的，然后同步规则同新番就是默认最新先然后就1->n-1”。

**现状与证据**：删除下载任务会向 `DirectStore` 写 `Dismissed`（`ClearDownloads.cs:247-249`），而 `DirectSync` 选择/补洞与手动选择都排除它（`DirectSync.cs:236-237,346`、`ManualEpisodes.cs:64-72`），全仓无清除 `Dismissed` 的入口；所以删除任务后“立即同步”虽绕过 15 分钟定时（`DirectSync.cs:273-276,382-395`），仍不会回补，卡片只剩“等待新集”，且不能点进详情（REQ-084）。取消追番会删除订阅（`Unsubscribe.cs:28-73`）；重新追番以当前最新集建立新基线，旧集不会自动回来。

**用户决策与范围**

- **取消追番 = 停止跟踪**：保留现有“只取消追番，默认保留任务/文件，显式勾选才回收”的确认语义；成功后立即并持续从自动/手动同步候选中排除该番，不复活、不因新集/启动/重试重新加回；清该番待加意图、跟踪偏好（LatestOnly/ManualThrough/Requested 等按既有规则清理）与本次删除忽略状态。取消后若用户又主动在新番表重新追番，那是新的订阅，应按新番规则重新建立基线；不能自动恢复。
- **删除下载任务/文件 ≠ 取消追番**：删除后番剧仍被跟踪；被删集不再永久写入 `Dismissed` 阻止回补，下一次自动同步或“立即同步”应可重新获取；立即同步需清除该番本次忽略、重置该番最近检查冷却与必要的结果缓存并真正发起查询，显示“正在重新同步/已重新加入/暂无可用的已播集/源失败”等结果。删除后的回补失败可重试，不因旧 15 分钟间隔或 60 秒搜索缓存假装“已同步”。
- **同步/回补集序**：默认沿用现有新番/完整下载的集序规则——**最新集优先，随后 1→n-1**（例如已有 12 集则先 12，再 1..11；缺失集跳过已有/已完成，不重复入队）；只补当前缺失/未完成的已播集。用户已有“只追最新集”、手动下载计划/集序、单独暂停、全局暂停、换源/升级、外部任务、忽略/移除偏好优先于默认集序，不破坏既有计划；不因回补覆盖正在播放/下载中的任务。`ReadFollow` 的补洞、第一集修复、换源与去重仍按既有边界。
- **暂停/失败边界**：全局或该集单独暂停期间不派单，恢复后按上述规则补；来源失败、零种、超时、部分源返回时保留任务状态与错误，按既有退避重试，不能把“源暂时不可用”当“无此集”；不得绕过站点限流或增加请求频率。
- **等待新集/无集数状态**：属于正常等待（未播/确实无源）时在详情说明基线、最近检查、下次检查与来源；不能只显示“等待新集”而无入口（配合 REQ-084）。失败/部分失败/已忽略/被暂停要区分，并提供“立即同步/重新获取/重试”下一步；正常等待不冒充故障。
- 开源依据：AutoBangumi 明确区分“删除番剧条目”（RSS 未取消会在下周期重建）与“禁用番剧”（不下载、不重新解析），说明取消追番与删除任务必须是两套语义（`docs/feature/rss.md`、`docs/feature/bangumi.md`）；Sonarr FAQ 说明不会自动搜索旧缺失集，`Start search for missing` 需显式触发，队列清理独立；qBittorrent 的 Stop/Remove/Delete files 分离；yuc-wiki-data 的 0 条/条目骤降保护可借鉴为缓存写入保护。Sonarr 的“立即搜索/刷新”与 qB 的 Move up/top 支持“删除后可恢复、最新优先”的设计，但“今天优先”另见 REQ-089。
- 验收（隔离、临时配置；不触碰真实用户库/下载）：取消追番后立即同步、定时同步、重启、来新集均不再加入该番；删除已有任务后立即同步/下一轮自动同步能按“最新→1→n-1”回补缺失集，已有任务不重复，已有文件/记录不被复制；源失败/零种/部分源/超时退避与恢复；全局暂停、单独暂停、只追最新、手动集序、换源、外部任务、正在播放不被破坏；蜜柑退订与直连边界保持；等待/空/失败状态文案与按钮可用；同时保留数据安全边界与完整回归；实机必须用新构建。

2027-01-01 pc-b Codex，隔离验证，未部署。保留取消追番时清理订阅、待加意图和偏好的原流程。内置正片移除后持久化待回补集与原 hash，旧版来源不明的移除记录由用户手动选集恢复，保留指定番剧首集修复标记。外部记录移除不接管外部客户端。同步尊重原追更边界、手动计划和只追最新集，先最新，再按集数递增，跳过已存在的任务。详情打开只查询，「同步本番」复用本次查询并限定当前订阅。显式刷新使该番命中的搜索和 RSS 缓存失效，保留并发合并、站点限流和失败退避。

- [Sonarr 47a6448 追踪状态测试](https://github.com/Sonarr/Sonarr/blob/47a64489a6ae17e73057a2b7b5fb7970b8b16323/src/NzbDrone.Core.Test/DecisionEngineTests/MonitoredEpisodeSpecificationFixture.cs) 借鉴按番与按集分开验证，[删除后重下反馈](https://github.com/Sonarr/Sonarr/issues/8784) 用于区分停止跟踪和单次移除。实网 [蜜柑 RSS](https://mikanani.me/RSS/Classic) 100 条。隔离新 Release 构建原网络查《葬送的芙莉莲》88 条候选、31 条播出信息，168 DPI 详情 31 项无重复，19 项可下载。仅元数据，派单和移除用模拟 qB，未触碰安装版、用户库或真实下载。
- .NET 10 Release --sync-restore 38 项，--detail-ui 31 项。先复现 12 集顺序失败，再验证删除、重载、超时、零种、部分源、暂停、去重与取消追番、单番与全局范围，详情和真实窗口操作由 owner 验证。日志 .dsh/req086/{red,restore4,detail4,build2,live2}.log。构建保留既有 Glass.cs CS0649 警告。
- M Plan/Go Plan 官方 CLI OAuth 未列出 M4，回退官方 API MiniMax-M4 high，未返回余额。设计 0 图 141/6732，采用卡片保留与详情分层，回补按用户要求。视觉 4+4+4 图 6268/7314、6268/5584、6353/816。采纳范围命名、暂停禁用与恢复提示、来源说明、空标题分隔符和无可选集时禁用，同版最终四场景通过。字幕调时维持原状。日志 .dsh/req086/{design,visual,visual2,visual3}.log。

#154 复测发现无直连片源时误禁蜜柑选集，现仅对已追的直连番剧限制。补充蜜柑入口和等待卡片断言。最终 Release 全量 2009、番库 71、详情 31 项通过。新生产程序集 386CE962 再验 88/31/19。M4 同版官方 API high 4 图 6353/486，未返回余额，四场景可辨、无裁切，复验通过。日志 .dsh/req086/{checked,library2,detail5,build3,live3,visual4}.log。

#154 DSH 首轮 00730dc 后修正：旧版 Dismissed 只有集号，无法证明原下载器，保持跳过并提示手动选集，避免重新接管外部下载。新移除的内置正片自动回补。详情播出资料失败不派单并提示重试。复核 Reserved 委托传入 exists，专项验证手动计划、外部和手动范围优先。按用户要求最新已存在就跳过，再从小到大补缺。缓存调用在 ManualEpisodes 和 Dialogs，隔离副本预热两个标题，两个同步入口均只清目标搜索和 RSS 缓存。Release 全量 2011、专项 40、独立副本 42、详情 31 项通过。生产程序集 C6C7C526 实网再验 88/31/19。官方 API MiniMax-M4 high 4 图 6353/709，未返回余额，四场景复验通过。日志 .dsh/req086/{approved0–5,checked2,restore5,cache,detail6,build4,live4,visual5}.log。

#154 DSH 第二轮 1bb708b 后补充：活动计划与已脱离外部任务从历史查缺阶段排除，双语任务计入最新集判断，先过滤占用 hash 再选择同集候选，仅按本轮实际恢复显示重新加入。详情等当前播放操作完成后再派单，旧移除记录保留手动入口。新程序集注入阻塞读取，过期前后两次 Get 共享一次请求（缓存结果与在途请求分开）。Release 全量 2014、同步 43、详情 32 项通过。生产 B80FFC45 实网 74 候选，31 条播出、14 条可下载，未见重复。M4 官方 API high 4 图 6225/802，未返回余额，四场景通过。日志 .dsh/req086/{bapproved0–5,pending,restore6,detail7,build6,live6,visual6,checked3}.log。

#154 第三轮 2ed7416 后补充：只追最新时将活动计划、已脱离外部下载、换源与待核对任务计入已知集数。字幕源按实际外文 RSS URL 关联番剧，清除已完成结果，保留在途共享。跨包核对 ExternalDetached 由 ManualEpisodes.SyncReserved 检查，DetailLookup 同时写回两类错误。日期未定的条目不自动派单，仍可手动选集。Release 全量 2018、同步 45、详情 32 项通过。生产 0AF037D4 查得 74/31/14，MiniMax-M4 官方 API high 4 图 6301/862，未返回余额，复验通过。日志 .dsh/req086/{capproved0–5,restore7,detail8,build7,live7,visual7,checked4}.log。

#154 第四轮 3e982b6 后验证：同一外文 URL 的多个番可分别刷新，详情取消后不提交查询中间结果。缓存清理只操作内存，标题键不改变站点限流。Release 全量 2019、详情 33 项通过，生产 A808D402 获取 74 条，Bangumi 10 秒超时一次，原网络复测 74/31/14。MiniMax-M4 官方 API high 4 图 6217/577，未返回余额，复验通过。日志 .dsh/req086/{dapproved0–5,detail9,build8,live8,retry8,visual8,checked5}.log。

## REQ-087 新番表旧季度页解析与蜜柑历史回退（2019–2022）

2026-12-31 用户反馈并追加“更早年份能否用蜜柑补充”，P2。关联 REQ-009、018、020、079、088。用户：“长门番堂，他的新番表最旧到一九年，但是我们的软件内只有只能获取最晚获取到就是最先的消息只有二三年的，前面的没有了”。

**调研事实（2026-12-31 直接访问）**：用户说的“长门番堂”即 `yuc.wiki`（`https://yuc.wiki/page/34/` 的 title 为「長門番堂」）；其归档从 **2019-10** 开始，2019-01/04/07 为 404，2019-10 起至 2026-10 连续，2027-01 也存在。2019-10—2022-04 使用旧 HTML 模板（只有 `title_main/title_cn/broadcast` 等，没有当前解析器依赖的 `title_main_r` 或 `date2/div_date`）；2022-07 是仅有 `div_date` 的混合模板；2022-10 起出现新版 `title_main_r`。`YucCalendar.cs:46-105` 只识别两套新结构；`YucFeed.cs:118-125` 在蜜柑扩展关闭（`withMikan=false`）时直接返回空，不会走蜜柑回退；`Calendar.cs:283-289` 年份本身可切到 2012，并非写死 2023。故“只看到 2023 起”实为旧页解析为 0 + 默认无回退（2022-10 起新版可解析，具体“2023”与缓存/访问季度有关）。蜜柑公共季度页实测至少可回溯到 2014 冬（2019 及更早可用，2012/2013 几季为空，2027 冬尚未填充）；可作为 yuc 无数据/旧年份的补充，不是完整替代。

**范围与验收**

- 新番表在 Yuc 有数据的季度（含 2019-10 起）按原站解析并展示全部条目（标题、封面、星期/日期、时间、可按既有规则追番/下载）；不因旧页面模板变化返回空白。**2019 年仅从 10 月起**，不宣称 2019 全年；2019 冬/春/夏及更早若 Yuc 无页，按下一项回退并如实标来源。
- 默认（不要求开启蜜柑扩展/绑定个人 RSS）在 Yuc 缺失、抓取失败、解析为 0 或明确无该季数据时，回退到**蜜柑公共季度排期**（只读元数据；沿用站点可用入口/镜像与限流，不读取个人 RSS/token），标注“来源：蜜柑公共排期（可能不完整）”。Yuc 与蜜柑都无数据时明确“该季度暂无可用排期/来源失败”，区分失败与空；不伪装 Yuc 数据。
- 回退与缓存保护：只对用户选中的季度发起请求，不启动时批量抓 30 个旧季、不绕过站点限制；保留既有按季缓存；写入缓存前防止 0 条/异常骤降覆盖已有好数据（可借鉴 [yuc-wiki-data](https://github.com/ACGMN-I-Project/yuc-wiki-data) 的 0 条/下降熔断，仅参考机制，不依赖其 1-star 数据源）；失败时保留上次好缓存并在 UI 标离线来源/时间。
- 兼容旧模板的日期/星期：旧页以 `broadcast` 文本给出放送信息，2022-01 等特殊页标记形态不同；需稳健解析出星期/时间/“其他/网络/未定”等分类，无法解析时保留条目并标“日期未知”，不丢番、不误归星期。保留 2023-2027 新版解析、图片与标题去重、详情/追番/下载/搜索联动；不破坏原有缓存与筛选。
- 覆盖回归：用真实页面冻结样例/脱敏夹具覆盖 2019-10、2020-01、2021-07、2022-01、2022-04、2022-07、2022-10、2023-01、2024-07、2026-10、2027-01，验证条目数/标题/星期/封面/日期不回归；并测 Yuc 200 空、404、网络失败、解析 0、蜜柑回退/失败、缓存降级、旧年份切换、2019 非 10 月、最小窗/明暗/键盘。公开请求只做元数据，不下载媒体。
- 开源依据：yuc-wiki-data 归档保护；AutoBangumi 的逐 RSS 状态/错误提示与蜜柑来源；Sonarr 日历（前 7 天/后 28 天）与 FAQ 的刷新；Animeko 的 Bangumi/Mikan/DMHY 新番时间表与标签搜索。无开源项目完整提供 Yuc 旧模板，需按真实页面做适配器；不能把 yuc-wiki-data 第三方备份当官方 API。UI 变更按 REQ-001 做 M4/DSH 审查；实现前先跑真实只读夹具复现，保存来源 URL 与观察结果。

2027-01-02 pc-b Codex，隔离复现和验收，未部署。旧模板按标题单元划分，识别 title_main_br、title_cn 下划线、缺空格的 src、album 封面及 broadcast。2022 夏合并新旧卡；网络/未定归其他，空日期保留。2019 秋之前直接请求所选季的蜜柑公共排期，之后 Yuc 无可用数据时回退。默认关闭扩展仍可读取公共季度和白名单封面，不读取个人 RSS。支持蜜柑 section 与旧 div。两源均拒绝 0 条或下降超过 20% 覆盖好缓存，离线标来源、时间，空季与失败分开。沿用 SiteGate 和现有客户端。

- 参考 [yuc-wiki-data b4fc60a](https://github.com/ACGMN-I-Project/yuc-wiki-data/blob/b4fc60ad0156bd86aaa1217ef443eecfda996337/src/build.py) 的数量保护边界和 [AutoBangumi 84f93f6](https://github.com/EstrellaXD/Auto_Bangumi/blob/84f93f64598d630c09f6fd705c79584fb9deb96d/backend/src/test/test_mikan_parser.py) 的缺图、接口失败时保留标题测试，[真实旧页](https://yuc.wiki/202201/) 与 [蜜柑夏季](https://mikanani.me/Home/BangumiCoverFlowByDayOfWeek?year=2019&seasonStr=%E5%A4%8F) 做结构依据，未复制代码或依赖第三方备份。
- 11 季实页按上述验收顺序，前六季从全 0 到 52/51/40/45/57/50，后五季保持 60/62/65/76/78。2020 冬一张非白名单外链不加载，保留标题；2022 秋多识别一张 album 封面。2019 夏 Yuc 404，蜜柑 2014 冬/2019 夏为 61/74，2012 冬空。原网络关闭扩展实跑 2014 夏 68 条、2022 冬 45 条，公开封面分别解码 500×710、600×750。仅元数据和封面。
- Release YucCalendar 23 项，Desktop --archive 100% 和 175% 两档各 39 项（含隔离页面、取消、缓存、暗亮、滚动、筛选与 Esc），日志 .dsh/req087/{pages,before,after,live,test-auto,test-96dpi}.log。
- MiniMax Code 0.9.3 OAuth 未列 M4，回退 api.minimax.cn/anthropic MiniMax-M4 high，余额未返回。设计 0 图 134/1204，采用网格外独立来源带；首轮 4 图 6084/2635，100% 暗色对比不足。改用 11 号粗体与主题底色，增加滚动检查，最终同版 4 图 5913/4155 无阻塞。沿用既有星期按钮热区，不扩大到全局焦点样式。见 .dsh/req087/{plan,design,visual,visual2}.log。

#156 首轮 DSH 五包 .dsh/req087/approved0–4.log，复验后修正混合页同图异作/同名缺图、忽略 2019 秋之前的无效 Yuc 缓存、优先取合法 data-src。SharedLoad 等待后循环重新检查，不复用失败结果；默认和 96dpi 两种测试入口有意覆盖不同缩放。新版解析 24 项、历史两档各 41 项，实网组合 43 项，八张截图与 M4 复审版逐字节相同。见 .dsh/req087/{live2,test-auto,test-96dpi}.log。

#156 第二轮 DSH 五包 .dsh/req087/bapproved0–4.log。纯旧模板同图异作按标题区分，混合表缺失 broadcast 时补用日卡。2022 夏 50 部中可确定星期增至 44，核对原站周六“最近雇佣的女仆有点奇怪”。空白响应不覆盖已有好缓存，优先显示带时间的离线版本。移除测试专用的年份判断例外，使用 2019 秋后季度异步失败路径。解析 26 项，两档各 42 项，实网组合 44 项，八图与 M4 复审版哈希一致。见 .dsh/req087/{test-auto,test-96dpi,live3}.log。

- 2027-01-02 pc-b Codex，原 DSH 入口接续完成 c 轮 5 包。修正首个公共路由空白 200 时漏试下一路由，注入请求与正式请求共用路由循环；全空、旧缓存保护和 429 停止保留。新例先红后绿。YucCalendar 26，桌面全量 2019，100%/175% 各 43，实网组合 45 通过。201407 蜜柑 68 条、封面 500×710，202201 Yuc 45 条、600×750。Release 零错误，既有 Glass.cs:97 CS0649。日志 .dsh/req087/{red-auto,test-auto,test-96dpi,live4,full5}.log。
- 八图与上轮逐字节一致。订阅未提供 M4，官方 API MiniMax-M4 high 同版四图复核 .dsh/req087/visual3.log（输入 5905、输出 7066、缓存读取 192，余额未知）。来源提示清晰、滚动和筛选可用。核对 m2019.html，周一来自 data-dayofweek=1，03/30 等为卡片“更新”日期，第一项为 2021/03/30 更新，不能作为 2019 首播日推算星期。保留原站语义；日期标注、悬停及焦点提示可后续优化。未部署。

## REQ-088 历史搜索、篇章别名与物语系列/特别篇覆盖

2026-12-31 用户反馈并追加蜜柑补充检索，P2。关联 REQ-018、020、079、087；与 REQ-087 的排期旧页分开：本项是搜索与跨条目/篇章映射。用户：“物语系列貌似搜索不到……历史番剧中搜索不到，然后新番表中也没有”“今天刚更新业物语……前几年更新的抚物语也没有”；并问更早年份能否用蜜柑补充。

**调研事实（2026-12-31 直接访问/只读 API）**

- 作品：《業物語 かれんオウガ》官方 2026-12-31 21:00 地上波、22:00 起配信；Bangumi 条目 567936（2026-12-31，中文名“物语系列 外传季&怪物季：业物语 火怜逢我”）；Mikan RSS 搜“业物语”19 条、含当天 21:28/21:31 发布。《撫物語》为 2024-07-06 起 ABEMA 独占配信，属于《物语系列 外传季&怪物季》（Bangumi 475354，2024-07-06）；是关联书籍/篇章（书籍 184525），不是独立动画条目；Yuc 2024-07 页含“愚物语&抚物语”；Mikan RSS 搜“抚物语”29 条。
- 新番表：Yuc 2026-10 与 2027-01 均不含《业物语》（其日期属 2026 秋，但该页未收）；2024-07 有《抚物语》。故当前/下一季 Yuc 看不到《业物语》是源缺口，不是解析问题；需 Bangumi/蜜柑补充。
- 搜索链路：`Calendar.cs:201-243` 输入只过滤当前季，按 Enter 才 `AllSeasons`；只查本地已缓存 Yuc（`HistorySearch.cs:39-57`，不会按需抓旧季）+ Bangumi API（`HistorySearch.cs:11-38`，固定 `offset=0`，实际只回约 20 条；`type==2`、`date<=today`、`name_cn`/`name` 过滤）。Bangumi 实测：“物语系列”≈20 条中含 68812/475354/567936；“业物语”首条 567936；“抚物语”仅 4 条无关；“化物语”首条 1671；“Bakemonogatari”1 条；“Off & Monster Season”首条 475354。API 失败/未按 Enter 时仅显示“仅本地历季”，易误读为无结果；用户当时操作未复现，需在复测时确认。
- 蜜柑公开搜索（`https://mikanani.me/RSS/Search?searchstr=`）实测可命中：“物语”100 条（疑似上限）、“业物语”19、“抚物语”29、“化物语”57、“物语系列”100；按发布标题、新→旧，跨多年，适合补篇章名/字幕组发布名，但不是完整动画元数据/评分库，不能冒充全量。

**范围与验收**

- 新番表补充“今日更新/特别篇·网络配信”入口或区块：以 Bangumi/公开蜜柑发布为补充源，显示 Yuc 季表未收但当天/近期播出、配信或特别篇的条目（如 2026-12-31《业物语》），标注来源与日期；不与 Yuc 已有条目重复；不把 ONA/特别篇硬塞进错误星期。2024 年夏档的《抚物语》在对应季度 Yuc 旧页/缓存中可见（依赖 REQ-087）；当前/下一季仍按 Yuc 原始内容。
- 历史搜索改为显式可发现的搜索：保留 Enter，同时用清晰“搜索历季”按钮/提示（无当前季结果时也可见）；展示加载动画/“正在搜索 Bangumi/蜜柑/本地”，不把失败、超时、无匹配混为“无结果”；区分“仅本地/部分来源失败/全部失败”并给出重试。
- Bangumi 搜索取足结果并支持翻页/扩大上限（至少覆盖 `total` 的合理范围；不把首 20 条当全部）；保留 `type==2` 与当前已播过滤，但对“今天/正在播出/已定档未来/未定档”分别处理并在 UI 标明（不静默把未定档《宵物语》等全过滤，也不把未来当已播）；条目名、原名、别名/关联条目都参与匹配。
- 篇章/别名映射：当查询命中关联书籍/篇章/别名（如“抚物语”）而动画条目名不含该词时，通过 Bangumi 关联/别名映射到父动画条目（475354《外传季&怪物季》），显示“篇章：抚物语/关联关系”，并同时给出蜜柑发布结果；避免把 4 条无关结果当命中；多月/多季归属要明确；无法可靠映射时显示蜜柑发布结果与说明，不猜测。搜索“物语系列”“业物语”“化物语”“Bakemonogatari”“Off & Monster Season”都应得到对应相关条目；搜索“抚物语”应能定位到 2024 年外传季/怪物季或其发布。
- 蜜柑公开检索作为补充：不要求开启蜜柑扩展/个人 RSS；按发布标题返回，标注“蜜柑发布（非番剧条目）”、时间/字幕组/来源，去重并限流；100 条上限要提示不完整；不自动下载、不改变追番；与 Bangumi/Yuc 结果分组排序（本地/排期、Bangumi 条目、蜜柑发布）并给出来源。旧番/更早年份可补，但不得声称完整。
- 旧季 Yuc 只按需/按导航加载，不在每次搜索批量抓 30 季；REQ-087 的旧页解析结果、缓存与来源标识供搜索使用。搜索无结果时提供“打开蜜柑搜索/按关键字搜旧季”的下一步，不自动触发大量站点请求。
- 开源依据：Animeko 新番时间表/标签搜索与 Bangumi+Mikan/DMHY 数据源；AutoBangumi 的季度/标题处理与蜜柑、TMDB 元数据解析；Sonarr FAQ 的 Specials/Absolute Numbering 说明；Shoko 的动画结构差异处理（仅参考，未逐源码核实）；Bangumi 关联 API 实测 475354↔567936/184525。UI 变更按 REQ-001 M4/DSH 审查；只读取公开元数据/少量 RSS，不下载媒体。
- 验收：模拟/录制 Bangumi 搜索与关联、Mikan RSS、Yuc 202407/202610/202701；查询集“物语系列、物语、业物语、抚物语、化物语、Bakemonogatari、Off & Monster Season”；今天 2026-12-31、未定档、未来、API 失败/超时/部分失败、空结果、重复结果、100 条上限；当前/下一季新番表的“今日/特别篇”区块；旧页跳转/缓存；源标签与去重；键盘/明暗/最小窗与全量回归。不得修改追番/下载状态。

**2027-01-02 · pc-b Codex · [#159](https://github.com/KagaMiku39/miku-bangumi/pull/159)**

- Enter 或「搜索历季」打开独立可缩放的只读列表。按主表和缓存季度、Bangumi 动画、蜜柑公开发布分组。近七天补充只查 Bangumi 首播日期，排除主表规范化同名项，不推断星期。Bangumi 最多三页各 20 条，蜜柑最多 100 条，标题首个方括号只标为标题标签。仅映射核实的抚物语书籍 184525 → 动画 475354，未知关系不推断。仅查已加载和缓存的旧季。未部署，按用户分工由用户做实网验收。
- 参考 [Bangumi v0 搜索参数](https://github.com/bangumi/api/blob/master/open-api/v0.yaml)、[分页实现](https://github.com/bangumi/server-private/blob/289d282acbeb9ace907a7b0450c1fb55df2e813e/lib/search/subject.ts)、[AutoBangumi RSS 标题处理](https://github.com/EstrellaXD/Auto_Bangumi/blob/84f93f64598d630c09f6fd705c79584fb9deb96d/backend/src/module/rss/analyser.py)与[解析测试](https://github.com/EstrellaXD/Auto_Bangumi/blob/84f93f64598d630c09f6fd705c79584fb9deb96d/backend/src/test/test_mikan_parser.py)。借鉴按来源分开解析和限制结果，复用 SiteGate，不引入第三方代码。测试依据上文实际 API 和 RSS 上限，重复 100 条、跨年、未来和未定档、超长标题、局部失败展示及改词取消均用合成数据，排期使用 REQ-087 冻结快照。
- WinForms Release 构建成功，既有 Glass.cs CS0649。YucCalendar 26 项，Desktop --history 和 --archive 各在 96/168 DPI 通过 24 和 53 项。实测 202407 缓存可搜抚物语，202610/202701 无业物语。桌面全量首版 2039 项，入口去掉省略号后改为按四季确切名称断言。最终全量和固定提交 DSH 四包结果见 PR 与 .dsh/req088/{regression2,approved0–3}.log。合并状态以 PR 为准。
- MiniMax-M4 high 设计走官方 API https://api.minimax.cn/anthropic/v1/messages，0 图，输入 117 输出 13970，缓存读 184，余额未知，采用独立窗口。日志 .dsh/req088/high24576-20270102-132947/{design.json,usage.jsonl}。订阅识别恢复后，两轮截图均为 M Plan/Go Plan，MiniMax-M4 high，明暗 100%/175% 各轮 4 图，用量额度未返回，.dsh/req088/visual.json、visual2.json 与同名 .err。补 Yuc 来源，移除入口省略号，断言最小窗滚动到底时末行与操作区分离。复审无阻断，长说明在下方详情滚动查看。

## REQ-089 今日更新优先同步

2026-12-31 用户确认，P3 调度优化。关联 REQ-010、054、075、079、086。用户问“之前有没有需求是优先同步今日更新的番剧”，并选择新增窄需求；REQ-079 仍仅调研、未入队，不能冒充已实现。

**现状与证据**：`DirectSync.cs:272-277` 到期集合只按 `LastAttemptUtc` 过滤；遍历时仅把正在播放的番排前、每批 3 部（`DirectSync.cs:298-299`）；没有按今日/星期/更新时间排序。`DirectSubscription.Day/Updated` 注释明确仅供展示，不驱动优先级（`DirectSync.cs:17-19`、`LibrarySchedule.cs:172-176`）。蜜柑 RSS 同步也没有今日优先。现有 `RecentEpisodes` 的“新集优先”只对下载队列内近 7 天、可提升槽的任务提优（`RecentEpisodes.cs:9-78`），不等于“今日更新优先同步”；REQ-054 是正在播放的番下载提优；REQ-079 只有文档。

**范围与验收**

- 在定时同步、立即同步的 due 排序中，把**今天预计更新且尚未取得目标新集的在追番**排在普通到期番之前；保留正在播放番的既有优先（REQ-054），其余今日更新番按可靠排期/更新时间排序，再排其他到期项。无可靠排期（缺 Day/Updated、未知、跨日/改档）时退回既有顺序，不猜测。
- “今日”以本机本地日期/时区为准，考虑跨日、深夜/凌晨放送、字幕组延迟、连播；不以发布标题日期或种子创建日猜测更新日。排期来源需可追溯（Yuc/蜜柑/已验证映射），若排期不可用则不强推。
- 遵守现有并发/批次（最多 3 路等）、超时、退避、`LastError` 2 分钟重试、成功 15 分钟间隔、站点限流/缓存/共享 RSS、Retry-After、全局与单独暂停、首次追番/手动操作规则；优先只改变检查顺序；今日项失败不阻塞其他项；时间预算耗尽时未查项保留为待查，不在 UI 记成已检查，也不得为赶进度重复打源/增加频率。
- 不改变下载队列顺序/下载优先级（除既有 REQ-054/新集提优）；不改变已取得集的下载状态；不新增开机任务；不自动取消追番/忽略。手动立即同步同等生效。
- 验收（假时钟/隔离）：今日多部 > 批次、非今日普通到期项、正在播放项、无排期项、失败/部分失败/退避、暂停、跨日/时区、时间预算截断、重启/唤醒、同一站点多番错峰；断言请求顺序/次数、无漏查/无重复入队/无加速。实机公开元数据只读验证可用排期字段；不下载媒体。UI 如有状态提示须与来源一致。
- 开源依据：Sonarr Calendar（前 7 天/后 28 天）与 FAQ（新发布扫描、显式搜索、12h 刷新、Future Episodes 监控）说明“排期/到期/显式搜索”应分开；qBittorrent 的队列 Move up/top 只作用当前队列；AutoBangumi 日历只显示已订阅番。未找到 Sonarr “今日更新优先同步”专门文档，本项按用户需求做窄化设计，不宣称 OSS 既有功能。REQ-079 的降频/错峰/启动补查继续留作后续。

**2027-01-02 pc-b Codex 实现与验证**。定时到期后和全局立即同步采用播放中、今日缺目标集、其余稳定排序。只复用详情已有的 Bangumi 精确匹配动画分集 airdate，随公开资料缓存保存 7 天内的排期证据，按本机日期比较，连播逐集排除已有、保留或忽略项。Yuc 同季度同星期明确时刻仅用于今日组排序，缺分集资料、只有首播日期或星期不推算集号。未查过详情或排期缓存过期时保留旧序。蜜柑共享 RSS 一次读取，只有需独立补历史的组参与排序。无新请求、UI 或下载优先级改动。参照 [Sonarr develop 同日多集与特别篇测试](https://github.com/Sonarr/Sonarr/blob/develop/src/NzbDrone.Core.Test/TvTests/EpisodeServiceTests/ByAirDateFixture.cs) 区分正片和多集，核对 [Yuc 202610](https://yuc.wiki/202610/) 时刻与完结混排，不据此猜集。

Windows .NET 10 隔离目录，任务树 .dsh/dll3.log（dotnet 直接运行 DesktopTests.dll，2054 通过，apphost 启动在既有长路径联接用例失败）、target3.log（--sync-latency，定时与手动各 30 部各查 30 次峰值 3，暂停、部分失败、重启去重）、feed.log（83 通过）。新增假时钟、跨日、已取得、连播、计时退避和实际调用顺序断言。未引入总预算或修改截断规则。DSH 首轮 .dsh/reply0、reply1 后拆分请求与串行写入，保持原入队顺序与首次追番屏障，补固定排期时钟及写序断言。分集请求异常本就向外传播，另防分页不完整覆盖缓存。固定版分包复验见关联 PR 和任务树 .dsh/final0、final1，合并以 GitHub 为准。未部署，公网联调由用户验收。

## REQ-090 资源站分组：资料 / 种子（字幕、动画） / 综合 / 其他

2026-12-31 用户提出，P5（信息架构/可理解性；不新增自动抓取/下载）。关联 REQ-001、020、076。用户原话：“资源站页面 UI 需求是，按照种类分配，然后长门番堂也加上，就是那个 yucwiki 也加上，需要设计一个 UI 分一下类，不然我不知道有些网站是评分网站，有些网站是磁力网站，有些网站是什么网站，其他网站非动画网站。”并拍板分类为“资料 种子（字幕，动画） 综合 其他”。

**现状与证据**：`SourceBrowser.cs:3-34` 是 590×382 的固定外链弹窗，只有“自动检索”（前 8）与“其他站点”（后 6）两组共 14 个固定 HTTPS 首页；点击即 `Open` 打开系统浏览器，没有搜索/内置浏览/自定义站点；不包含長門番堂/yuc 与 Bangumi。分组把“软件是否自动使用”和“站点性质”混在一起，也没有每站用途说明；`SourceBrowserTests.cs` 锁定了当前 14 项和布局。

**建议分组（待实现按此落地，保留全部现有站点）**

- **资料（评分/排期/元数据，不提供下载）**：長門番堂（yuc.wiki，新番排期，2019-10 起）、Bangumi（bgm.tv，评分/条目/社区）。新增这两项。页内明确“资料类不提供资源下载”。
- **种子**（组内分“动画”“字幕”两个子组，并逐项标用途）：
  - 动画：Nyaa、动漫花园、AnimeGarden、蜜柑计划（标注“种子/RSS，兼排期”）、AniBT、末日动漫、爱恋动漫、Bangumi.moe、漫猫·备用。
  - 字幕：SubsPlease、Erai-raws（字幕组/发布组，浏览器打开）。
- **综合**：ACG.RIP、天使动漫（ACG 综合资源/社区，需按实际用途说明；天使动漫为社区/需注册，不冒充下载源）。
- **其他**：海盗湾（综合种子站，非动画专属；置于最末或折叠）。
- 全部 16 项（14+yuc+Bangumi）各只出现一次，主组+副标；蜜柑不重复列两组；若某站实际不自动检索，删掉“自动检索”的模糊分组，改为“外部站点”，并在设置/说明中另述软件真正自动使用的来源。

**界面与内容要求**

- 顶部说明“本页仅用浏览器打开外部网站，不自动下载/不自动检索；评分/排期不提供下载”；每项中文名+一句用途+小标签（排期/评分/磁力/RSS/字幕组/综合/社区/非动画专属）；评分与下载严格分开；色彩不是唯一区分。站点顺序在组内按常用度/既定顺序，稳定可预测；“其他”清晰区隔并折叠/置末，但可通过展开访问。
- 现有 590×382 容纳 16 项+组头会拥挤：重新设计尺寸/滚动/两列卡片/分组标题/间距，不能缩到难读；最小支持窗口、100%–200% DPI、明暗、高对比、键盘 Tab/Enter/Esc、读屏名称/描述与说明可读；点击仍只打开固定 HTTPS 站点并关闭弹窗或保留（沿用现状），失败提示可重试；不新增搜索框/自定义站点/内置浏览器/自动下载（未确认）。
- 设计前按 REQ-001 用 MiniMax-M4 先比较布局（目标/尺寸/交互限制），实现后以同版脱敏截图审查并记录实际通道、模型、effort、截图数、用量/额度、发现、采纳与日志；DSH 只读审查 + SourceBrowserTests 更新（16 项唯一、固定 HTTPS、不重叠/不越界、分组标题/说明不压按钮、键盘可达）。UI 方案未定稿前不改代码。
- 开源/设计依据：Prowlarr 以协议/分类管理索引器（Torrent/Usenet；Newznab 5070 TV/Anime）并支持按类别搜索；Jellyfin 插件按 Authentication/Channels/General/Live TV/Metadata 等用途分目录；Stremio Addon SDK 将 catalogs、metadata、streams、subtitles 作为独立能力；AutoBangumi 将搜索源独立管理。设计原则：卡片分类（先验证用户是否按“资料/种子/综合/其他”分，当前未做用户测试）、信息气味（用途副标）、渐进披露（其他折叠）、批量操作（不做批量）；NN/g 与 WCAG 2.1.1 为行业/规范依据，不等同实验证明。JustWatch/Trakt/Letterboxd 本次未直接核实，不写成已证事实。
- 验收：逐项核对 16 个链接/名称/用途与分组，无重复/漏项；固定 HTTPS；点击只开浏览器；长说明/最小窗/高 DPI/明暗/键盘/读屏；异常打不开浏览器提示；不改变任何自动检索、追番、下载、扩展或隐私行为；M4/DSH 记录齐全。

**2027-01-02 · pc-b Codex · [PR #170](https://github.com/KagaMiku39/miku-bangumi/pull/170)**

- 保留原 14 站，新增[長門番堂](https://yuc.wiki/)与 [Bangumi](https://bgm.tv/)，资料 2、种子动画 9 / 字幕 2、综合 2、其他 1。用户补充天使动漫以资讯讨论为主，标社区及注册可看百度网盘分享，只开固定首页。README 区分直连检索。无下载或登录改动。
- 参考 [Stremio manifest](https://github.com/Stremio/stremio-addon-sdk/blob/master/docs/api/responses/manifest.md) 按用途拆分，[WinForms ScrollableControl](https://github.com/dotnet/winforms/blob/main/src/System.Windows.Forms/System/Windows/Forms/Scrolling/ScrollableControl.cs) 聚焦滚动及 [.NET 4.8 DPI 回归 525684](https://github.com/microsoft/dotnet/blob/main/releases/net48/dotnet48-changes.md) 的窄窗重排边界。复用原生控件，未引入依赖。
- Windows .NET 10，代码 2644df8。Release 主程序通过（既有 Glass.cs CS0649），DesktopTests 2130 通过。默认及过短临时路径触发既有 junction / 长文件名边界，换 21 字符独立 TEMP 后通过。96/168 DPI 实窗，模拟 768×720 工作区按 96/120/144/192 DPI 计算尺寸，验证 16 个固定地址、焦点、无障碍属性、无重叠、Enter 模拟失败重试及关闭，另测 Esc。未切换系统高对比或实听读屏，未逐站实网下载或部署。
- MiniMax-M4 high MPlan/GoPlan 设计 0 图，采纳单列、窄窗换行和重试焦点。初审 4 图，用户补充后最终同版 4 图无阻塞，保留可滚动窄窗和完整社区说明（间距较紧），用量不可用。规范根 .dsh/req090-20270102172332/ 下 design.json、visual.json、final.json、check.log、extra.log、full21.log。DSH 首轮 a9079f6 两包 dsh-ui.log、dsh-tests.log。复现窄窗 Tab 在 168 DPI 时说明越界 22px（bounds168.log），改按设备像素预留用途行并断言完整可见。96/168 DPI 各三种尺寸 16 项通过（fixed96.log、fixed168.log），MPlan/GoPlan MiniMax-M4 high 重审同版 4 图无阻塞，用量不可用（fixed-m4.json），按建议另测交互。9e85194 二审（final-dsh-ui.log、final-dsh-tests.log）所述窄窗裁切复验未复现，96 DPI Nyaa 说明底 148/150，168 DPI 258/262。采纳入口测试建议，补回实际模态归属、底部关闭可见和点击返回，DesktopTests 2132 通过（modal2.log）。最终固定提交 DSH 只读复核、检查及合并结果以 #170 为准。

## REQ-091 开发工具链 GitHub CLI 可用性（临时，验证后移除）

2026-12-31 用户新增，P3（开发工具链，非产品功能），临时需求。关联 REQ-040。背景：本机多个 Agent 报告 `gh` 不可用；pc-b 已安装官方 GitHub CLI 2.108.0（用户级），完成浏览器登录（凭据由系统凭据库保存，作用域 `repo/read:org/gist`），并在 `%LOCALAPPDATA%\Microsoft\WindowsApps\gh.cmd` 增加用户级 shim 以兼容未重启的 DSH/Codex/MiniMax 进程；`gh pr list` 已验证。不得在仓库/日志输出 token。

- DSH、Codex、MiniMax 在本机下一次开发任务中，各自实际调用 `gh` 完成自身流程需要的操作（至少 `gh pr list`/`gh pr view`，以及该任务需要的 PR 创建/编辑/合并查询等）；如调用失败，各 Agent 自行诊断 PATH、登录状态、凭据或本机 shim 并修复；不得只凭“文件存在/上次能用”宣称通过；不能读取/打印/提交 token。
- 记录实际命令、结果与失败修复；不改变仓库权限、账号、云端配置或凭据策略；不同设备不共享令牌，按各自本机环境安装/登录。本项不阻塞产品开发的代码/PR 工作，但失败需在任务记录/PR 中说明并修复。
- 2027-01-02 用户明确暂挂，保留台账，不阻塞 REQ-028 及后续产品开发。pc-b Codex 实测 gh 2.108.0，`gh pr list --state open` 仅见暂挂草稿 #125，`gh pr view 164 --json state,mergeCommit` 确认已合并。历史查询中 gh.cmd 误解析正则竖线，改用 PowerShell 筛选成功。详见本机 `.dsh/req091-codex.md` 及排期 PR。
- DSH、MiniMax 下次各自开发时按上文实测并补证，审查调用不代替开发验证。三方全部通过后，由最后确认的 Agent 清除台账和暂停项，在 PR/提交说明保留三方验证摘要，无需再次向用户确认。

## REQ-094 我的番剧里一键加入同步播放，分享者主控

2027-01-02 用户新增，P4。以下交互替代原手动连接方案，随 REQ-028 在 0.3.9 稳定版发布前实现与验收，不重复入队。

- 两人都追了同一部番。观看者只需打开一个「共享观看」开关。默认关闭，未开启者不出现在分享列表里。
- 另一人在「我的番剧」点开该番，即可看到正在共享的人。点选一人直接加入，跟随对方当前剧集、进度和播放状态。无需填写 IP、选择端口、复制连接码、发送邀请或另点连接。
- 打开共享的人掌控播放、暂停和跳转。加入者可随时退出，不能改变分享者的播放。分享者关掉开关或结束观看后停止共享，入口失效，未加入的人不受影响。
- 验收覆盖未分享、不同番、多人分别分享时的选择、加入时对齐、主控边界、退出与过期入口。只展示加入所需的信息，不公开媒体库、文件路径或凭据。如何发现同番分享者、显示身份及资源不可用时的处理留待设计，未决定采用哪种网络服务。

## REQ-095 观看历史与继续观看（我的番剧）

2027-01-02 用户提出；**P4（新功能/体验改进）**。用户明确：**放到 0.3.9 稳定版发布之后再实现，不阻塞 0.3.9**。**排期（2027-01-02 22:xx 用户确认）：REQ-097（半年番跨季 Bug）与 REQ-096（字幕组网站加入资源站，REQ-090 补充）在 REQ-028 之后、0.3.9 发布前完成；REQ-095 放到 0.3.9 稳定版发布之后，先登记不阻塞，发布后再入队。**关联 REQ-084（我的番剧单击详情/全部集数/点集自动下载边看）、REQ-042（边下边看）、REQ-054（追番动态/提醒）、REQ-068（手动磁链完成记录）、REQ-076/077（可读性与欢迎/新番表反馈）、REQ-028/094（同步播放，另行排期）。


**用户原话（要点）**：
> “我的番剧页有一个继续观看，第几集就是继续观看上一次看的那个集，看完的不算。然后还有一个历史记录的界面是看一下之前看了第几集、第几部的第几集哪个番剧的。”
> 补充定位：只要本地播放，主要要稳定、下载、资源站整合更方便、播放更快、自己追番；只用本地硬盘，不需要 NAS。

**现状与问题**：
- 目前没有观看历史/播放历史/继续观看功能；`我的番剧` 只有番剧卡、详情、选集、本地库等。
- 侧栏「记录」打开的是 `同步记录.txt`（同步/操作日志），不是观看历史；「追番动态」只在本次运行显示逐集动态（最多 200 条），重启不保留；手动磁链有完成记录（REQ-068），但都不是“看过哪集”。
- 应用通过 PotPlayer/VLC/系统默认播放器播放（`Host.PlayStream`）；**外部播放器不会回传播放进度**，因此本期不能自动判断看到第几秒/是否看完，也不做断点续播。
- 调研参考见 `.dsh/research/watch-history-oss-2027-01-02.md`：Animeko 内置播放器按“距结尾 < 5 秒”判看完（`FINISHED_THRESHOLD_MILLIS=5000`，SQLite 按 `episodeId` 唯一、`updatedAt` 索引）；Kazumi 历史按番/集保存 `progresses`、`lastWatchEpisode`、`lastWatchTime`，近结尾阈值归零视为看完，历史页按日期分组并支持删除/清空；Seanime 每媒体一条历史、上限 100、`IgnoreRatioThreshold=0.9`；Taiga 用外部播放器检测，只记 `anime_id/episode/time`，无位置。**只借鉴行为与数据模型，不复制 GPL/AGPL 代码。**

## 范围

### 1. 观看记录采集（本期核心）

- **只在“从本应用发起并成功开始播放”时记录**。覆盖所有应用内播放入口，至少包括：我的番剧详情/选集点集播放、下载列表播放/边下边看、本地库选集播放、手动磁链/合集预览播放、追番详情点集自动下载后边看等；实现时统一挂到现有播放入口，逐项核对不遗漏。
- **不记录**：仅选中/下载完成/扫描到本地文件/仅打开详情；文件缺失或播放器启动失败不记为成功观看（可写诊断日志，但不算历史）；外部直接双击文件或其它软件播放无法感知，不记录。
- 每条记录字段（实现可命名，语义如下）：
  - 番剧标识与显示名（优先中文名，无则原名；沿用现有番剧/订阅/本地记录 id，必要时用规范化标题 fallback）；
  - 季/部（如“第2部/第2季”；**只在能可靠识别时显示**，复用现有系列/季/部/别名解析，未知则省略或标未知，不猜测、不误标）；
  - 集号/集标签（沿用现有集号语义：正片第 N 集/半集/OVA/特别篇等；无法解析显示“集号未知”，不编造）；
  - 最近观看时间（本机时间）、已看完标记（默认未看完）、可选播放方式/来源（普通/边看/本地）与回放定位信息（任务/文件标识，仅用于再次播放定位）。
- **去重**：同一番同季同集只保留一条；重复播放只更新最近观看时间，并把该集恢复为“未看完”（用户又看了它）；不同集/不同季/不同番分别保留。
- 不记录/不上传任何媒体内容、播放器进度、账号信息；不联网。

### 2. 「继续观看」（我的番剧页）

- 在「我的番剧」页显眼位置显示**一条**「继续观看」卡（顶部区域，具体布局由 M4 比较后定；不遮挡现有筛选/网格，键盘可达）。内容包括：番剧名、第几部/季（有则显示）、**第几集**、最近观看时间；点击即再次播放该集（复用现有播放/边看/本地库路径；文件/任务不可用时明确提示原因与下一步，不静默失败）。
- **语义（按用户原话）**：
  - 每部番取**最近一次观看记录**；若该条**未看完**，则这部番进入候选；`继续观看`显示**所有番中最近观看的一条**（最多 1 条）。
  - **「看完的不算」**：若某番最近一条记录已被标记「已看完」，则该番**不进入继续观看**，且**不自动回退到更早的集**；历史记录里该条仍保留并标「已看完」。
  - 例：上次看第 5 集未标看完 → 继续观看显示第 5 集（不是第 6 集）；把第 5 集标为已看完 → 该番从继续观看消失；之后又播放第 5 集或第 6 集 → 更新最近时间并重新进入继续观看。
  - 播放动作不等于自动看完；本期不自动判定看完，见 §4。
- 卡上提供「标记已看完」快捷操作；标记后立即刷新（隐藏或换下一条）；若没有任何未看完记录，隐藏该区块或显示轻量空态（不得显示已看完/错误条目）。
- 无观看记录的新用户/清空历史后不显示继续观看。

### 3. 「观看历史」界面

- 在「我的番剧」页提供显眼入口按钮「观看历史」（与现有按钮/主题一致，键盘可达）；点击打开独立窗口/页面。
- 列表按**最近观看时间倒序**显示全部记录（含已看完）；同一番同集合并。每行/卡至少显示：**番剧名、第几部/季（可靠时）、第几集、最近观看时间、状态（已看完/未看完）**；建议按今天/昨天/日期分组（参考 Kazumi）；提供空态文案。
- 操作：
  - 点击某条可再次播放该集（不可用时明确提示，不静默失败；不自动创建订阅或下载任务，必要时提示用户去选集/重新下载）；
  - 每条可切换「已看完/未看完」；
  - 单条删除；「清空历史记录」需二次确认，**只清空观看历史**，不影响追番/下载任务/文件/字幕/设置，并在确认框写明；
  - 播放/标记/删除/清空后，历史窗口与继续观看卡及时刷新（重启后仍有效）。
- 历史记录不受取消追番/删除任务影响（除非用户清空/删除对应历史）；番剧名/季/集记录按当时保存的信息展示，后续改名/无订阅仍可查看。

### 4. 「已看完」的判定与边界

- **本期采用用户手动标记**：记录默认未看完；在继续观看卡或历史条目可标记「已看完」，可撤销为「未看完」。
- 不读取外部播放器进度；不自动判断看完；不自动跳到下一集；不自动标记；不做断点续播/进度百分比。以上如需要，另立需求（需 PotPlayer/VLC 集成或本机媒体检测如 Taiga/Anisthesia，并单独处理兼容/隐私/验收）。
- 再次播放已看过的集：按 §1 更新记录并恢复未看完（因为用户又在观看它），继续观看随即可见。

### 5. 存储、容错与隐私

- 本地保存（独立 JSON 文件，如 `watch-history.json`，放在现有程序数据/工作目录，与 state/library 同级；实现时确认现有路径约定），带版本号；**不写进 `同步记录.txt` 或本次运行动态**。
- 采用现有原子写入风格（临时文件 + 原子替换 + `.bak`）；写入失败不破坏旧数据；启动读取损坏时优先用备份，仍失败则安全降级为空/保留损坏副本并提示，不崩溃、不阻塞启动与下载；随「保留数据更新」保留（与现有用户数据一致）。
- 有界：建议最多保留最近 **500 条**（超出淘汰最旧；同一番同集去重），不无限增长；清空时清理历史记录（可保留/重置备份，按现有约定）。
- 仅本机；不上传/不同步/不写日志内容；不保存凭据、媒体文件、播放器位置；不改现有下载/订阅/同步/任务/文件行为。

### 6. 界面与可访问性

- 与现有 WinForms 风格/主题一致；覆盖最小窗口 930×548、96/100/125/150/168/175/200% DPI、明暗主题；长番名省略+ToolTip；键盘 Tab/Enter/Esc、焦点可见、AccessibleName；不重叠不裁切。
- 新增 UI 按 REQ-001/REQ-057 实际调用 MiniMax-M4 做设计/视觉审查（同版脱敏截图，默认 high）；DSH 独立只读复核；不部署。

### 7. 本期不做（避免范围膨胀）

- 自动播放进度/断点续播/精确看到第几秒；自动判定看完；自动下一集；
- 外部播放器直接打开或其它软件播放的检测（Taiga/Anisthesia 类）；
- 账号/云端同步、多设备同步、多用户；
- 搜索历史（另可单独立项）；追番动态跨重启长期保留（另可单独立项）；
- 修改已看完/历史对下载、追番、任务、文件、字幕、安装器的任何既有语义。

## 验收（离线/隔离自动化 + 实机抽查；写清日志与截图）

1. **采集**：从我的番剧详情/选集、下载列表播放、边下边看、本地库、手动磁链/合集预览等至少各入口播放一集，均生成/更新同一条记录；仅选中、仅下载完成、仅扫描不生成记录；播放器缺失/文件缺失不记为成功观看。
2. **继续观看**：播放第 5 集（未标看完）→ 我的番剧继续观看显示该番第 5 集（不是第 6 集），带季/部与时间；标记第 5 集已看完 → 该番从继续观看消失且不显示更早集；历史仍保留并标已看完；再次播放第 5 集 → 时间更新、恢复未看完、继续观看重新显示；多番时显示最近未看完的一条。
3. **历史界面**：显示番名/第几部（有则）/第几集/时间/状态；按时间倒序；按今天/昨天/日期分组（若实现）；空态；重复播放同集去重；不同集/季/番分别保留；特别篇/半集/未知集号不误标。
4. **操作与持久化**：标记/撤销、单条删除、清空（二次确认）生效；清空不影响追番/任务/文件/设置；重启后保留；保留数据更新后保留；超过上限淘汰最旧；同集重复播放不重复堆叠。
5. **异常**：历史文件损坏/不可写/备份恢复不崩溃、不阻塞启动、不破坏其他数据；缺失任务/文件的回放有明确提示；无网络请求。
6. **界面**：最小窗口、96–200% DPI、明暗、键盘/焦点/读屏、长标题不裁切；M4 设计与视觉审查通过；DSH 只读复核通过；相关测试全绿（新增单元/集成/Desktop 隔离用例，以及现有回退测试）。
7. **不回归**：下载/追番/同步/任务/媒体文件/字幕/安装器行为不变；无新增后台常驻服务/计划任务。

## 实现与流程（由写手执行）

- 先按 AGENTS.md 同步干净 main、核对 0.3.9 稳定版已发布且无在途写手/冲突；规则维护或排期 PR 独立进行，**不打断当前链**；按正常流程 worktree/分支、两遍自查、`.team/relay/check.ps1 -Agent <本人>`、PR、独立 DSH 只读复核、M4 设计/视觉审查（UI）、合并后同步/台账/队列。
- 需求编号/台账：在 `.team/requirements.md` 追加 REQ-095（正文取本文件，补实现/测试/合并证据）；队列由用户确认后加入（建议追加到稳定版之后的队列末尾，按用户指定顺序；不得抢当前链/影响 0.3.9）。
- 不复制 Animeko（AGPL-3.0）、Kazumi（GPL-3.0）、Seanime（GPL-3.0）、Taiga（GPL-3.0）等代码；只参考行为/数据模型，原创实现（本项目 MIT）。
- 不新增第三方依赖；复用现有 WinForms/主题/DPI/播放路径/存储约定；不改产品其他功能。
- 证据：隔离测试日志、截图（至少继续观看 + 历史界面 + 暗/亮/最小窗）、M4 审查日志、DSH 回包与固定 base/head、PR 正文与台账。

## 实现前可快速确认的默认（如用户不再补充，按此实现）

- 继续观看只显示最近 **1 条**（未看完）；默认按“每部番最近一条记录”判断，已看完不回退旧集；
- 观看历史保留最近 **500 条**，按时间倒序，含已看完，可单条删/清空；
- “已看完”只通过手动标记（含撤销）；不自动判定、不自动续播；
- 历史入口放在「我的番剧」页；继续观看卡放在页面顶部区域；具体视觉由 M4 比较后定。

（调研与出处：`.dsh/research/watch-history-oss-2027-01-02.md`；发送给 GPT 的提示词：`.dsh/workorders/REQ-095-watch-history-prompt.md`。）

## REQ-096 字幕组网站加入「资源站」

2027-01-02 用户提出；**P5（资源整合/信息架构；不新增自动抓取/下载）**。关联 REQ-001、REQ-020、REQ-090。**排期（2027-01-02 22:xx 用户确认）：作为 REQ-090 资源站页的补充，直接放进 0.3.9；排在 REQ-028、REQ-097 之后、0.3.9 开发版/稳定版发布前完成，不放入 paused。**

**用户原话（要点）**：字幕组网站也可以加上，就是字幕组网站也可以加在资源站那边。

**现状**：`MikanDesk/SourceBrowser.cs` 的资源站页已按 REQ-090 分为「资料」「种子（动画、字幕）」「综合」「其他」共 16 项（含 SubsPlease、Erai-raws 等字幕/发布组）；点击仅在系统浏览器打开固定 HTTPS 首页，不自动检索/下载。当前缺少中文/日文字幕组自己的官网、发布页/RSS/论坛入口（具体以调研为准）。

## 范围

- 在**资源站页的「种子 → 字幕」**分组内新增「字幕组网站」入口（或同组内清晰子分组，保持总分组框架不变），每项给出：中文名/常用名、一句用途（如“字幕组官网/发布页/RSS/论坛”）、固定 HTTPS 链接、标签；保持原有 16 项不丢、不重复、不改变分组语义。
- 候选名单（实现前必须逐一调研并核验官方 HTTPS 地址、是否仍活跃、内容用途；记录来源；最终清单经用户/维护者确认；以下仅为候选方向，不能未核实就写死）：喵萌奶茶屋、桜都字幕组、千夏字幕组、澄空学园、华盟字幕社、极影字幕社、动漫国字幕组、悠哈璃羽字幕社、白月字幕组、星空字幕组、轻之国度等；已有的 SubsPlease、Erai-raws 保留；不重复列同一站。
- 只做**入口**：点击仍只调用系统默认浏览器打开固定 HTTPS 页面/主页；不内嵌浏览器、不做站内搜索代理、不自动抓取、不下载种子/字幕、不绕过登录/验证码/付费/地域限制，不改变自动检索/追番/下载的来源与顺序。
- 若站点只有 HTTP 或已失效/需登录/无法确认官方域名：不加入；在调研记录说明；不用第三方聚合/镜像冒充官网（AnimeGarden 等既有项保持原样）。
- 安全与隐私：仅固定 HTTPS；不发送用户数据/账号；不读取用户字幕/媒体；不新增常驻服务/网络请求；不自动更新站点清单（清单在仓库源码中，随版本发布）。

## 界面与发现

- 沿用 REQ-090 的分组标题、卡片/列表、标签、说明与折叠；资源站页可能变长：保证最小窗口（930×548 或现有最小尺寸）、96–200% DPI、明暗主题、键盘 Tab/Enter/Esc、读屏名称/描述、长名称与用途完整可读（省略/ToolTip）、不重叠/不裁切。
- 分组标题/计数与说明更新（如「种子 · 字幕」下含字幕组网站）；资源站页仍是“仅浏览器打开；不自动检索”，不改变主界面底栏按钮与其它页面。
- 新增 UI 按 REQ-001/REQ-057 实际调用 MiniMax-M4 做设计/视觉审查（同版脱敏截图，high）；独立 DSH 只读复核；不部署。

## 验收

- 资源站页：原 16 项全部保留且唯一；新增字幕组站点逐项名称/用途/标签/HTTPS 正确；分组符合「资料 / 种子（动画、字幕）/ 综合 / 其他」；点击只开系统浏览器，不自动检索/下载；失效/异常打不开浏览器有提示。
- 核对每个新增链接为官方 HTTPS、来源可复核；无重复、无无关/盗版下载站混入、无 HTTP 或不可达链接；候选与实际加入清单记录在 PR/台账。
- 最小窗、高 DPI、明暗、键盘/焦点/读屏、长说明测试；`SourceBrowserTests` 更新（项数/唯一/分组/HTTPS/固定链接/不重叠/键盘）；全量回归与 Release 构建；M4 审查、DSH 复核记录。
- 不改变检索/追番/下载/扩展/隐私行为；不部署安装版；不新增依赖。

## 说明

- 本需求是资源站入口补全，不实现字幕下载/自动匹配/自动轴，也不改变 REQ-088 历史搜索、REQ-019/021 字幕逻辑。
- 本项在 0.3.9 发布前完成（队列 `REQ-028 → REQ-097 → REQ-096`）；REQ-095 观看历史在 0.3.9 稳定版发布后再实现，两者不捆绑。

## REQ-097 半年番跨季（24/25 集）未出现在 2027 冬季新番/我的番剧

2027-01-02 用户报告；**P2 常规故障（待复现；若复现证实导致后续集漏追/漏下，按 P1 处理）**。关联 REQ-014、REQ-059、REQ-084、REQ-086、REQ-087、REQ-088、REQ-089。**用户明确：本 Bug 修复排在 REQ-028 之后、0.3.9 开发版发布前（必须进 0.3.9）。**

**用户描述**：24 集连番半年番没有出现在追番列表；“乱世千金 倪亚”（倪亚）在 2026 秋季追过一次；2027 新番里它是 25 集，会跨越一个季度；但 2027 冬季（冬）新番里没有看到，我的番剧里也没看到。

## 已做核对（DSH，2027-01-02 22:2x，main 003ca74 时代）

- 缓存页 `.dsh/req087/202701.html` 中**存在**该条目：`周二 (火)` 分组下 `imgtext5 20:55~`、`imgep (全25话)`、`date_title_ 乱世千金<br>倪亚‧利斯顿`（约第 473 行）；`202610.html` 同样在周二、全25话。
- 用当前 main 的 `YucCalendar.Parse` 对 `.dsh/req087/202701.html` 做离线解析（临时 scratch 控制台，不写仓库）：`parsed=78`，命中 `乱世千金 倪亚‧利斯顿 | day=2 | updated=(全25话)`；周二条目还有怪物弹珠/茉莉花官吏传/婚姻剧毒 第2期 等。→ **当前 main 的解析层没有丢这条**。
- 代码观察（待写手复现确认）：
  - `YucCalendar.ParseDaily` 只读 `imgtext4` 作时间、`imgep` 作日期；该条用 `imgtext5`，于是 `Updated` 变成 `(全25话)`（无具体播出时间/日期）。这可能影响排序/日历时钟（`DirectSync.cs` 约 338 行用 `Season/Day/Updated`），但当前解析结果仍包含 title/day，不是直接丢弃。
  - `Calendar.MakeSubscription`（`Calendar.cs` 159-164）按 `a.Id` 里的 season 写入 `DirectSubscription.Season`（秋季追番会记为 202610）；`IsDirectSubscribed` 按标题 key 匹配；`Library.UpdateShelf` 用 `DirectStore` 的等待项 + 任务/本地库分组。需确认：跨季后订阅 `Season=202610` 是否导致新番/我的番剧/同步/基线判断/展示异常；以及用户当时的安装版是否早于 #156/#172/当前修复（若为旧安装版，先用含当前修复的新构建复现）。
  - 用户观察可能来自旧安装版或缓存；也可能是“我的番剧”/冬季新番展示路径的真实 Bug，**必须用用户安装版信息或干净新构建复现后修根因，不能只凭本地解析通过就关单**。

## 复现与定位要求

- 在干净当前 main 构建（或含全部当前修复的隔离候选包）上复现：2026 秋季页（202610）追番「乱世千金 倪亚‧利斯顿」→ 切到 2027 冬季（202701）查看新番表（周二/全25话）与我的番剧；核对订阅 `direct-subs.json` 的 `Season/Day/Updated/Title/Id/Baseline`、缓存 `calendar/yuc-202701.html`、任务/本地库。
- 分别核对：全新追番 vs 2026 秋追过后跨季；追番后有下载任务/无任务（等待卡）；用离线/旧缓存/无网；当前构建 vs 用户实际安装版（先记录用户安装版本/包 SHA/截图，若旧版则明确修复需新包验证）。
- 根因必须落到可复现路径；若核心是旧安装版缺修复/缓存过期，也要说明并确保新构建行为正确、给出迁移/刷新方式；若当前 main 仍复现，修复对应逻辑。

## 期望行为与范围

- **跨季半年番/分割放送**：2026 秋开始的 24/25 集半年番，在 2027 冬及后续季度应继续显示（按 YUC 实际条目/星期，如周二）；不因跨季被隐藏、归错星期/归入“其他”/误当完结；已追番状态跨季保持（标记已追番、我的番剧保留卡片），不要求重新追番。
- **我的番剧**：已追过的半年番在跨季后仍可见（有任务/本地库按现有分组；无任务时等待/追踪卡；不被自动移除/丢失订阅）；可继续选集、查看已下载/已播集、继续自动追更；不重复建订阅/任务、不丢基线与历史集。
- **解析/缓存**：`imgtext5`/`imgep=(全25话)` 等无具体日期的条目应保留；`Updated` 的值不能被误当成时间/日期或被后续逻辑过滤/排序破坏；缓存过期/离线回退/刷新后仍包含该条；`Season` 字段跨季时的匹配、展示、调度（REQ-089 今日优先）、基线/补集逻辑保持一致；不引入重复/错季。
- **不改变**：现有下载/暂停/完成/取消追番规则、其他半年番/常规番显示、历史搜索/旧季回退、无自动抓取新源；不部署。

## 验收

1. 2026 秋追番「乱世千金 倪亚‧利斯顿」后切 2027 冬：冬季新番表周二（或正确星期）显示该条（全25话/续播状态），已追番高亮/标记正确；我的番剧出现该番，卡片可打开详情/选集，不重复追番。
2. 有任务/无任务（等待卡）/本地库三种情况都展示且可继续；已有集不丢、不重复任务；自动/立即同步仍按原季/新季正确检查后续集（若需要跨季读取 YUC 202701 或标题检索，验证不漏）。
3. 解析夹具：202610、202701 两份页面解析包含该条（day=2、全25话）；`imgtext5` 无时间条目不丢；旧缓存/断网回退不丢；`Season`/`Updated` 测试覆盖；REQ-089 今日优先排序不因无日期误判/崩溃。
4. 回归：24/25 集半年番、季番、第2期/分割放送、OVA/特别篇、其他年份；取消追番/移除任务/重新追番；桌面全量、Feed/相关专项、Release 0 新错误；M4（如改 UI）/DSH 只读复核；记录日志/截图。
5. 修复在 REQ-028 之后、0.3.9-beta/开发版构建前合入；不阻塞之外不夹带新功能；若根因是旧安装版/缓存，在 PR/台账明确证据并确保新构建验证通过。

## 参考

- 缓存 HTML：`.dsh/req087/202610.html`、`.dsh/req087/202701.html`；解析代码：`MikanDesk/YucCalendar.cs`（`ParseDaily`，`imgtext4`/`imgep`）、`MikanDesk/YucFeed.cs`、`MikanDesk/Calendar.cs`（`MakeSubscription`、`ToggleDirect`）、`MikanDesk/DirectSync.cs`（`DirectSubscription`、`Season/Day/Updated`、`IsDirectSubscribed`）、`MikanDesk/Library.cs`（`UpdateShelf`/`waitingIds`）、`MikanDesk/DirectPlan.cs`。
- 相关需求：REQ-014（倪亚第12集）、REQ-059（乱世千金集数显示）、REQ-087（旧季回退）、REQ-089（今日优先/排期）、REQ-084/086（我的番剧/取消追番规则）。
