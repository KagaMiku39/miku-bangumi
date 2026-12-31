# REQ-084～091 需求调研、决策与入队记录（2026-12-31）

> 范围：仅需求整理、开源/公开来源调研、需求台账与队列更新；不改产品代码、不构建、不下载媒体、不部署安装版。工作分支 `pc-b-dsh-req084-intake`，基线 `origin/main` `ace5355`。

## 1. 结论摘要

### 1.1 版本与“我的番剧无法在线播放”

- 本机安装版为 `0.4.12+b547800`（提交 `b547800`，2026-12-31 03:40）；当前 main 为 `ace5355`（21:09）。安装版早于 REQ-060 的合并 `cb322e8`（10:35），**不含下载中集在选集窗口直接边看的修复**。公开 test.2 的构建基线 `500195a`（12-30 19:48）更早，同样不含 #130。
- 当前 main 已含 #130；但“等待新集卡片只能写状态栏、进不了详情”“只列已有任务，不能展示全部集数”“未下载集在选集页为待下载且不可点”“无单击加载反馈”仍是 main 的缺口，并非全是版本问题。用户说的“点击集数在线看并自动下载”是新交互需求。
- 结论：旧安装版解释“下载中集灰”；REQ-084 记录当前 main 仍缺的入口，并要求用包含 #130 的新构建验收。

### 1.2 “长门番堂”与老新番表

- “长门番堂”即 `yuc.wiki`（`https://yuc.wiki/page/34/` 的 title 为「長門番堂」）。归档从 **2019-10** 开始；2019-01/04/07 为 404，2020-01 至 2026-10 连续，2027-01 也可访问。不是 2019 全年。
- 2019-10 至 2022-04 使用旧 HTML 模板（无 `title_main_r` / `date2` / `div_date`）；2022-07 仅见 `div_date` 的混合页；2022-10 起出现新版 `title_main_r`。`YucCalendar.cs` 只解析新结构，旧页解析为 0；`YucFeed.cs` 在蜜柑扩展关闭时不会回退（默认关闭）。年份控件本来可回退到 2012，所以“只到 2023”不是硬编码年份，而是旧页解析 + 无回退；2022-10 起可解析，用户看到的“2023”与缓存/访问季度有关。
- 蜜柑公共季度页实测至少可回溯到 **2014 冬**（2019 及更早可用；2012/2013 冬季为空；2018 冬一次请求失败；2027 冬尚未填充）。它能补 2019 及更早、Yuc 无数据的季度，但不是完整替代。

### 1.3 “物语系列”为什么找不到

- 《業物語 かれんオウガ》确为 2026-12-31 播出/配信：官方 2026-11-27 草稿/新闻与 2026-12-17 配信新闻；Bangumi 567936（2026-12-31）；蜜柑 RSS 搜“业物语”19 条，含当天 21:28/21:31 的 01/02 发布。
- 《撫物語》为 2024-07-06 起 ABEMA 独占配信，属于《物语系列 外传季&怪物季》（Bangumi 475354，2024-07-06），是关联书籍/篇章（书籍 184525），**不是独立动画条目**；Yuc 202407 页含“愚物语&抚物语”；蜜柑 RSS 搜“抚物语”29 条。
- Yuc 202610、202701 均不含《业物语》，202407 有《抚物语》；所以当前/下一季看不到《业物语》是 Yuc 数据缺口，不是解析问题。
- 历史搜索只查本地已缓存 Yuc + Bangumi（`HistorySearch.cs`，固定 `offset=0`，实际约 20 条）；必须按 Enter；“物语系列”实测命中 475354/567936；“业物语”首条 567936；“抚物语”只有 4 条无关；“化物语”首条 1671；“Bakemonogatari”1 条。失败/未按 Enter 时仅显示“仅本地历季”，容易误读为无结果；用户当时实际操作未复现。
- 蜜柑公开 RSS 搜索可补篇章/发布名：物语 100 条（疑似上限）、业物语 19、抚物语 29、化物语 57、物语系列 100；按发布标题、跨多年，但不是完整元数据/评分库。

## 2. 用户决策记录（2026-12-31 确认面板）

| 议题 | 用户选择/原话 | 落点 |
| --- | --- | --- |
| 我的番剧手势 | “都是单击打开，就是所有状态都可以然后加载的时候有点动画不要让别人以为软件点了没反应，然后打开之后可以点集直接在线观看，会自动下载。” | 普通模式统一单击打开（不要求双击）；即时加载动画/反馈；详情内点集自动下载并边看。见 REQ-084。此决策取代早先“双击打开”的口头描述。 |
| 删除/取消/同步 | “取消追番后重新同步应该是会忽略这个番剧的，删除是可以同步回来的，然后同步规则同新番就是默认最新先然后就1->n-1” | 取消=停止跟踪、后续同步忽略；删除任务/文件仍保留追番，可重新同步；默认最新集优先，再 1→n-1。见 REQ-086。 |
| 资源站分类 | “资料 种子（字幕，动画） 综合 其他” | 四组；“种子”内分动画/字幕。站点归属见第 5 节，为本轮建议映射。 |
| 排期 | “全部重整按照原有规则调整整理需求链” | 保留在途 REQ-073 队首；其余按 P2→P3→P4→P5 重排；队列见第 6 节。 |
| 今日更新优先 | 选择“新增窄需求：今日更新优先检查” | 新增 REQ-089；REQ-079 保留为后续完整调度，不直接入队。 |
| 在线播放范围 | 用户要求“点集直接在线观看，会自动下载” | 本机边下边看/播放器 + 自动下载；不新增资源站网页播放器/盗链。 |
| 资源站新增 | 分类回答“资料…”；未反对默认方案 | 默认新增長門番堂（yuc.wiki）与 Bangumi（bgm.tv）；如只要 Yuc 可在审批时改。 |
| gh 临时需求 | 用户先前要求“补充一下需求然后全部可以之后清除这条需求” | 新增 REQ-091（临时，验证后删除），放 P3。 |

## 3. 源码核对（main `ace5355`；只读）

| 需求 | 关键位置/证据 | 结论 |
| --- | --- | --- |
| REQ-084 | `Library.cs:476-485`：只有 `Episodes().Any()` 时打开选集，无集数时只写状态栏；`Library.cs:246-254`：`Episodes()` 只枚举任务/待选；`Library.cs:109` 有 `StandardDoubleClick` 但无双击处理；`EpisodePlayback.cs:10-24`：未下载集“待下载”不可点；`b547800:Dialogs.cs:219-220` 只放行已完成 | 旧版下载中集灰；main 仍缺等待/无集数详情、全部集数、未下载集直接边看、加载反馈 |
| REQ-085 | `Library.cs:307-319` 菜单 8 项无删除；`Theme.cs:19-55` 右键不改选；`Library.cs:624` / `Actions.cs:176-186` 依赖 `Selected()`；`Library.cs:601-610`、`ClearDownloads.cs:120-141` 底部删除/清空列表；`Actions.cs:181-186`、`Streaming.cs:900-940` “退出边看”仅结束供流/恢复策略 | 右键无法直接移除；无选中项时底部为“清空列表”；“退出边看”语义需要清晰命名 |
| REQ-086 | `ClearDownloads.cs:247-249` 删除任务写 `Dismissed`；`DirectSync.cs:236-237,346`、`ManualEpisodes.cs:64-72` 排除；全仓无清除 `Dismissed`；`DirectSync.cs:273-276,382-395` 立即同步绕过定时但不回补；`Unsubscribe.cs:28-73` 取消追番删订阅；`DirectSync.cs:190-207` 空基线 3 次/2 分钟；`DirectSync.cs:17-19` Day/Updated 仅展示 | 删除任务后重新同步被 `Dismissed` 永久挡住；取消追番与新追番边界需明确 |
| REQ-087 | `YucCalendar.cs:46-105` 仅 `date2/div_date` 或 `title_main_r`；`YucFeed.cs:85-129`（尤其 118-125）；`Calendar.cs:283-289` 允许 2012..次年；`YucCalendar.cs:63-96` 旧周表 | 2019-10—2022-07 旧模板解析为 0；默认无蜜柑回退；不是年份限制 |
| REQ-088 | `Calendar.cs:201-243`；`HistorySearch.cs:11-57`；Bangumi API 实测；Yuc 202610/202701/202407 实测；Mikan RSS 实测 | 固定首 20、无分页/别名、只缓存 Yuc；篇章名/特别篇缺口；Yuc 当前季无《业物语》 |
| REQ-089 | `DirectSync.cs:272-277,298-299` 仅按 LastAttemptUtc 过滤、播放中优先、每批 3；`RecentEpisodes.cs:9-78` 仅下载队列近 7 天；REQ-079 仅文档、未入队 | 今日更新优先同步未实现；REQ-054 不等价 |
| REQ-090 | `SourceBrowser.cs:3-34` 590×382、14 项、两组、无 Yuc/Bangumi；`SourceBrowserTests.cs` 锁定布局 | 仅固定外链；缺信息架构/用途说明/新增入口 |
| REQ-091 | 本机 `gh` 原不可用；已安装 + 登录 + shim；`gh pr list` 验证 | 见第 7 节；临时需求 |

## 4. 逐项需求与验收要点

- **REQ-084 我的番剧单击详情、全部集数与点集自动下载边看（P2）**：所有状态单击进详情；即时加载动画/进度；列全部可确认已播集及状态；点未下载集自动查源→下载→边看；等待/失败可见并可立即同步；只复用本机边看/播放器；验收必须用含 #130 的新构建。
- **REQ-085 下载列表右键作用对象、移除与停止边看语义（P2）**：右键/菜单明确目标与数量；增加移除任务、移除并删除文件；区分停止、移除、删文件；统一播放/边下边看/停止边看，去掉模糊“退出播放”；右键不是唯一入口。
- **REQ-086 取消追番与删除后的重新同步规则（P2）**：取消追番后永久忽略；删除任务/文件不取消追番，可立即/自动同步回来；默认最新优先，再 1→n-1；保留暂停、只追最新、手动计划、来源失败与数据安全边界；清除 Dismissed/冷却/必要缓存，等待状态可解释。
- **REQ-087 新番表旧季度页解析与蜜柑历史回退（2019–2022）（P2）**：兼容 2019-10—2022-07 旧模板；Yuc 缺失/失败/0 条时默认回退蜜柑公共季度（不要求扩展/个人 RSS）；来源与覆盖透明；缓存下降保护；真实旧页夹具回归。
- **REQ-088 历史搜索、篇章别名与物语系列/特别篇覆盖（P2）**：显式搜索与加载/失败/空区分；Bangumi 取足并分页；篇章/关联映射（抚物语→475354）；蜜柑 RSS 补发布名；新增“今日/特别篇/网络配信”补充区显示 Yuc 未收的《业物语》；不批量抓旧季。
- **REQ-089 今日更新优先同步（P3）**：今天预计更新且未取得目标集的番优先于普通到期项；保留播放中优先；无可靠排期退回原顺序；遵守并发/限流/退避/暂停/缓存，不遗漏不加速；只调整检查顺序。
- **REQ-090 资源站分组（P5）**：资料 / 种子（字幕、动画）/ 综合 / 其他；新增長門番堂（yuc.wiki）、Bangumi；全部现有站点归组并写用途；仅外部浏览器打开；M4 设计/视觉审查与 DSH 复核；更新 SourceBrowserTests。
- **REQ-091 开发工具链 GitHub CLI（临时，P3）**：DSH/Codex/MiniMax 下次任务各自调用 `gh`，失败自修；记录命令/结果；全可用后从台账与队列删除；不输出 token。

## 5. 资源站分类映射（本轮建议，审批可改）

用户给定四组：**资料 / 种子（字幕，动画）/ 综合 / 其他**。按当前用途，建议：

| 组 | 站点 | 说明 |
| --- | --- | --- |
| 资料 | 長門番堂（yuc.wiki）、Bangumi（bgm.tv） | 排期/评分/元数据，不提供下载；新增两项 |
| 种子 · 动画 | Nyaa、动漫花园、AnimeGarden、蜜柑计划（兼排期/RSS）、AniBT、末日动漫、爱恋动漫、Bangumi.moe、漫猫·备用 | 动画磁力/种子/RSS |
| 种子 · 字幕 | SubsPlease、Erai-raws | 字幕组/发布组，浏览器打开 |
| 综合 | ACG.RIP、天使动漫 | ACG 综合资源/社区；天使动漫是社区（需注册），不冒充下载源 |
| 其他 | 海盗湾 | 综合种子站，非动画专属；置末/折叠 |

- 共 16 项（14+2）；蜜柑只列一次（种子·动画，副标“兼排期”）；不沿用“自动检索/其他站点”这种把软件能力与站点性质混在一起的分组。
- 顶部固定说明：本页只打开外部网站，不自动下载/不自动检索；资料类不提供下载；磁力/RSS 仅用于有权内容。
- 16 项 + 4 组头在 590×382 会拥挤：先由 MiniMax-M4 比较布局（目标/尺寸/交互限制），再同版截图审查；要求最小窗/高 DPI/明暗/键盘/读屏，不缩到难读；不新增搜索框/自定义站点/内置浏览器/自动下载。
- 开源/设计依据与限制见第 8 节。

## 6. 需求优先级、队列与链

应用规则：P0–P2 先于 P3/P4/P5；用户明确要求全量重整，故重排全部队列。在途 **REQ-073 保留队首**，PR #146 不动；其余如下：

```json
"next": [
  "REQ-073",
  "REQ-084", "REQ-085", "REQ-086", "REQ-087", "REQ-088",
  "REQ-074", "REQ-071",
  "REQ-075", "REQ-089", "REQ-091",
  "REQ-028",
  "REQ-090", "REQ-076", "REQ-077"
]
```

`chain.ps1 plan -NoWrite` 预览（2026-12-31，队列/台账为本分支版本）：

- `C-REQ-073`：REQ-073（在途，单独；已去掉误触 release 标签的表述）
- `C-REQ-084`：REQ-084 → 085 → 086 → 087 → 088（新 bug 链：我的番剧/下载列表/同步/新番表/搜索）
- `C-REQ-074`：REQ-074 → 071 → 075
- `C-REQ-089`：REQ-089（今日更新优先）；`C-REQ-091`：REQ-091（临时 gh）
- `C-REQ-028`：REQ-028；`C-REQ-090`：REQ-090（资源站 UI）
- `C-REQ-076`：REQ-076 → 077

说明：

- 在途 REQ-073/#146 的合并、链状态与队列成员会因本次重排而变化；**合并本 PR 后，下一会话应重新同步、按 `chain.ps1 next` 实际返回与人工确认处理**；在途 owner 不得被本 PR 代改或跳过。若链工具因旧在途链成员变化报 `queue-reordered/chain-changed`，由用户确认按本 PR 的更序用 `-Replan` 处理（本 PR 不修改本机 `.team/chains`）。
- PR #146（仅 Installer/Tests）与 #125（REQ-028 草稿）分支不由本 PR 改动；本 PR 仅 `.team/requirements.md`、`.team/relay/queue.json`、本调研文档。
- REQ-082/083 维持“已登记不排期”；REQ-079 仅补记与 REQ-089 的关系，不自动入队。

## 7. 本机 GitHub CLI 修复与临时需求

- 2026-12-31 用户指出多个本地 Agent 报 `gh` 不可用。本机检查：PATH 中无 `gh`，无 GitHub CLI 配置/令牌环境；Git 由 GCM 管理，但复用令牌缺少 `read:org`。
- 已用 winget 安装官方 GitHub CLI 2.108.0 到当前用户；完成浏览器 Device Code 登录（账号 `KagaMiku39`，keyring，作用域 `repo/read:org/gist`，非明文保存；未打印 token）；`gh auth setup-git`；为已启动的 shell 增加 `%LOCALAPPDATA%\Microsoft\WindowsApps\gh.cmd` 用户级 shim；新 shell 中 `gh --version`、`gh auth status`、`gh pr list` 验证通过。
- 按用户要求不再逐个 Agent 现场验证；REQ-091 让 DSH、Codex、MiniMax 在下次开发任务中各自调用 `gh`，失败自行修复，全部可用后删除。不同设备/账号不在本 PR 配置，不共享令牌。

## 8. 开源 / 外部调研依据与限制

### 8.1 排期、历史检索、蜜柑

- [長門番堂 page/34](https://yuc.wiki/page/34/)、[2019-10](https://yuc.wiki/201910/)、[2020-01](https://yuc.wiki/202001/)、[2022-01](https://yuc.wiki/202201/)、[2022-07](https://yuc.wiki/202207/)、[2022-10](https://yuc.wiki/202210/)、[2023-01](https://yuc.wiki/202301/)、[2024-07](https://yuc.wiki/202407/)、[2026-10](https://yuc.wiki/202610/)、[2027-01](https://yuc.wiki/202701/)（2026-12-31 直接访问）。
- [yuc-wiki-data](https://github.com/ACGMN-I-Project/yuc-wiki-data)：第三方静态备份（1 star、非官方）；其“0 条/条目骤降 >20% 熔断”可借鉴为缓存写入保护；不作为权威数据源。
- [AutoBangumi RSS 文档](https://github.com/EstrellaXD/Auto_Bangumi/blob/main/docs/feature/rss.md)：逐 RSS 连接状态/错误提示；明确“删除番剧后若订阅未取消会重新解析，要禁用请使用禁用番剧”；[番剧管理](https://github.com/EstrellaXD/Auto_Bangumi/blob/main/docs/feature/bangumi.md)：点海报进信息页、警告/归档、删除条目会在下周期重建、禁用=不下载不重新解析；[搜索文档](https://github.com/EstrellaXD/Auto_Bangumi/blob/main/docs/feature/search.md)：搜索源独立管理。
- [Animeko](https://github.com/open-ani/animeko)：新番时间表/标签搜索；Bangumi 与 Animeko 服务端时间表；内置动漫花园、Mikan 多数据源。
- [蜜柑公开搜索](https://mikanani.me/RSS/Search?searchstr=%E4%B8%9A%E7%89%A9%E8%AF%AD) / [蜜柑季度日历](https://mikanani.me/Home/BangumiCoverFlowByDayOfWeek?year=2019&seasonStr=%E7%A7%8B)（2026-12-31 实测：历史季度至 2014 冬可用；RSS 搜索按发布标题、100 条上限；非完整元数据）。
- [Bangumi 搜索 API](https://api.bgm.tv/v0/search/subjects)、[475354 关联](https://api.bgm.tv/v0/subjects/475354/subjects)、[567936 关联](https://api.bgm.tv/v0/subjects/567936/subjects)。
- 官方：[2026-11-27 業物語 放送情报](https://www.monogatari-series.com/news/index.html?id=71776)、[2026-12-17 配信情报](https://www.monogatari-series.com/oms/news/?article_id=71945)、[2024-06-30 撫物語 PV](https://www.monogatari-series.com/news/index.html?id=65689)。

### 8.2 列表、播放、删除、同步

- [qBittorrent transferlistwidget.cpp](https://github.com/qbittorrent/qBittorrent/blob/e2697c1b9b582ae340b03400ea5da04b1e1dff52/src/gui/transferlistwidget.cpp)（本机直接读源码）：`ExtendedSelection`；双击/Enter 打开详情；右键菜单取 `selectedRows()`；`Stop`、`Remove` 分开；删除确认带文件勾选；Delete 快捷键。用于 REQ-085/086 的“停止/移除/删文件”区分、选区与快捷键依据。
- [JDownloader 右键菜单](https://jdownloader.org/knowledge/wiki/gui/downloadlink-context-menu)：链接/包目标分开、Delete 移除所选（搜索摘要/文档，未逐源码）。
- [Sonarr Activity](https://wiki.servarr.com/en/sonarr/activity)、[FAQ](https://wiki.servarr.com/sonarr/faq)、[Calendar](https://wiki.servarr.com/sonarr/calendar)（直接访问 FAQ/README 等；Activity/Calendar 为本次搜索/文档摘要）：FAQ 说明不会自动搜旧缺失集，`Start search for missing` 为显式搜索；每 12h 刷新；队列清理独立；Calendar 覆盖前 7 天/后 28 天；Specials 用 S00（用于 REQ-086/088/089 的依据与限制）。
- [AutoBangumi 删除 vs 禁用](https://github.com/EstrellaXD/Auto_Bangumi/blob/main/docs/feature/rss.md)：取消追番需同时取消订阅/规则并禁用自动重建；单删列表不等于停止。
- [qBittorrent 队列 Move up/top]（transferlistwidget.cpp）与 [Sonarr Future Episodes] 用于优先级对照；**未找到 Sonarr“今日更新优先同步”专门实现/文档**，REQ-089 按用户需求做窄化设计，不宣称 OSS 既有功能。
- “退出播放/停止播放”无直接 OSS 源码结论；采用 qB `Stop`/`Remove` 的命名原则与 WCAG 键盘/不混淆要求，具体文案由 REQ-085 决定并做 M4 审查。

### 8.3 信息架构 / 资源站

- [Prowlarr README](https://github.com/Prowlarr/Prowlarr) 与 [Cardigann 分类](https://wiki.servarr.com/prowlarr/cardigann-yml-definition)：索引器按 Torrent/Usenet、Newznab 类别（含 5070 TV/Anime）管理；支持按类别搜索。
- [Jellyfin Plugins](https://jellyfin.org/docs/general/server/plugins/)：插件按 Authentication / Channels / General / Live TV / Metadata 等用途分目录。
- [Stremio Addon SDK](https://github.com/Stremio/stremio-addon-sdk)：manifest 将 catalogs、metadata、streams、subtitles 作为独立资源/能力。
- [NN/g Card Sorting](https://www.nngroup.com/articles/card-sorting-definition/)、[Information Scent](https://www.nngroup.com/articles/information-scent/)、[Progressive Disclosure](https://www.nngroup.com/articles/progressive-disclosure/)、[Bulk Actions](https://www.nngroup.com/videos/bulk-actions-design-guidelines/)（前 3 项直接访问；Bulk Actions 为摘要）；[WCAG 2.1.1 Keyboard](https://www.w3.org/WAI/WCAG21/Understanding/keyboard.html)（直接访问）。
- [Pirolli & Card (1999), Information foraging, Psychological Review 106(4), 643–675, DOI 10.1037/0033-295X.106.4.643]：信息气味/按任务组织信息的理论依据（理论/实证经典；本次未直接访问全文，仅列为设计原则，不作为本页 A/B 结果）。
- 限制：未对 JustWatch/Trakt/Letterboxd 做直接页面取证，故不将其写成强证据；卡片分类是“建议验证的方法”，本次没有做用户测试；M4 负责实现前设计比较与同版视觉审查，DSH 负责只读复核。

### 8.4 反馈/加载（REQ-084）

- 采用“即时反馈 + 进度状态 + 失败原因”的通用交互原则；不把动画作为唯一反馈（文字/状态/禁用/重试仍清晰）。参考 Jakob Nielsen *Response Times: The 3 Important Limits*（行业经典；本次未直接取证，作为设计依据，不宣称实测）。

## 9. 未决、风险与验证缺口

- 本 PR 只更新文档/需求/队列；未构建、未测试产品、未做实机 UI 操作。REQ-084 的“全部集数”数据来源与自动入队再边看的技术方案待实现前冻结；不得为凑集数编造。
- 用户当时搜索不到物语的具体操作（是否 Enter、API 是否可达、是否旧缓存）未复现；已按 API/源码事实设计兜底与状态区分，不把用户操作当作已证原因。
- 站点归类（尤其综合/其他）为本轮建议映射；资源站新增 Bangumi 为默认，若只保留 Yuc 可在审批时调整。
- 队列全量重排会改变在途链成员；本 PR 不碰 `.team/chains`、不代改 PR #146/#125；合并后需 owner 重新同步并按用户确认处理链对账/`-Replan`。
- `gh` 目前仅本机当前用户验证；其他设备/账号需各自安装登录；REQ-091 负责让三位 Agent 下轮各自验证，全部通过后删除。
- 开源局限：yuc-wiki-data 非官方且很小；AutoBangumi/Sonarr 等机制并非本项目实测；qBittorrent 源码可证菜单行为但不能替代本应用交互测试；M4 尚未在本轮做资源站 UI 设计/视觉审查（按 REQ-090 在实现前执行）。

## 10. 本轮验收（文档/需求）

- `queue.json` 为有效 JSON；全部队列 ID 在台账存在且无重复；新增 REQ-084～091 完整；`chain.ps1 plan -NoWrite` 无 errors/blocked/warnings（以 PR 校验输出为准）。
- `git diff --check` 通过；仅 `.team/requirements.md`、`.team/relay/queue.json`、本文件改动；无产品代码、无凭据/本机数据/缓存入库。
- PR 说明列明用户决策、开源依据、版本诊断、排期影响与待审批项；用户审批后再合并，合并后再由开发会话按链执行。
