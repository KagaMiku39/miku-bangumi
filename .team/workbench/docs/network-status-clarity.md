# 「网络与代理」按钮与弹窗的文案和层级调研（REQ-058）

> 2026-12-30 用户提出：设置里的「网络与代理」按钮及其弹窗显示内容过于复杂、看不懂、杂乱，要求调研开源下载器/动画工具怎么做网络与代理设置并安排这个功能。本文只做只读调研、方案建议与排期建议，不改产品代码；实现另按需求排期。基线 `main` `adeaa52`（2026-12-30 22:12）。

## 1. 用户反馈与范围

用户原话：

> 更新需求。网络与状态按钮意义不明。调研一下，推送一下需求。看看怎么安排这个功能之类的。

随后澄清：

> 我说的是网络与代理设置里面的网络与代理按钮。及其里面的显示内容过于复杂之类的，我也看不懂，也不知道在说什么，感觉有点乱七八糟的。

因此本项范围明确为：**设置窗口里的「网络与代理」入口按钮（开启严格暂停时变为「网络 · 严格暂停」）及其点击后的「网络与代理」弹窗**。下载列表的「状态」列、筛选、侧栏活动等不在本项范围（如果以后要整理，另立需求）。

本地只读实机证据（gitignored `.dsh/release-052/evidence/`，未入 Git；2026-12-30 晚 test.2 隔离验收）：`t08-network-policy-dialog.png`（弹窗原文）、`t08-invalid-proxy-strict-pause.webp`（严格暂停状态下的主界面）。弹窗原文（截图与 `NetworkRecovery.cs` 一致）：

```
网络与代理                                              [×]

非计量 · Wi-Fi 已连接（热点可能未标为计量）
元数据和检索按来源使用系统代理或直连。内置控制仅走本机。
qB 代理 未配置 · BT 开关 关 · Peer 开关 关
网卡绑定 无 · 地址绑定 无
开关仅在代理生效时适用。Tracker、DHT、Peer 和 Web Seed 的实际出口未知。
VPN、TUN 和外部下载器需单独检查。直连可能向节点暴露出口 IP。

限速可在主窗口选择。严格暂停不控制外部下载器或其他程序。
解除严格暂停？已暂停任务仍需手动继续。（保存后生效）
                                                 [是(Y)] [否(N)]
```

## 2. 现状盘点（源码只读核对）

| 元素 | 当前实现/文案 | 位置 |
| --- | --- | --- |
| 设置页入口按钮 | 位于设置窗口左下，标签随状态变化：`网络 · 严格暂停`（已开启）/ `网络与代理`（未开启）；点击打开弹窗 | `MikanDesk/SettingsUI.cs:97-100` |
| 弹窗 | 标准 MessageBox，标题「网络与代理」；正文是一段 8 行技术说明；按钮仅「是(Y)」「否(N)」，默认「否」 | `MikanDesk/NetworkRecovery.cs:46-60` |
| 生效路径 | 弹窗回答「是」只改设置窗内的草稿；还必须回到设置点「保存」；设置窗「取消」则不变；若同时改 RSS 绑定会要求分开保存 | `MikanDesk/SettingsUI.cs:101-110`、`NetworkRecovery.cs:62-77` |
| 触发后的主界面 | 侧栏「严格暂停 · 见设置」；底栏「已全部暂停 · 外部任务请在对应客户端暂停」；顶部「继续全部」禁用、「立即同步」禁用 | `MikanDesk/Program.cs:88-105`、`GlobalPause.cs:2-13,83` |
| 代理无效自动触发 | 内置 BT 代理无效时进入严格暂停；状态栏提示「内置 BT 代理无效，请在设置中核实网络与代理」 | `MikanDesk/Program.cs:210` |

弹窗内容为什么会让用户觉得「看不懂、不知道在说什么、乱七八糟」——逐句拆解：

| 原文 | 对普通用户的问题 |
| --- | --- |
| 非计量 · Wi-Fi 已连接（热点可能未标为计量） | 「非计量」「热点未标为计量」是计量网络术语；用户不知道这和自己「要不要开严格暂停」有什么关系 |
| 元数据和检索按来源使用系统代理或直连。内置控制仅走本机。 | 「元数据」「检索」「按来源」「系统代理」「直连」「内置控制」连续 6 个术语，没有一句说明「那我的下载/搜索会怎样」 |
| qB 代理 未配置 · BT 开关 关 · Peer 开关 关 | qB、BT、Peer 都是缩写；「开关」是谁的开关、在哪里调、关着代表什么，未说明 |
| 网卡绑定 无 · 地址绑定 无 | 两项高级网络绑定信息直接列在主界面；普通用户既看不懂也用不上 |
| 开关仅在代理生效时适用。Tracker、DHT、Peer 和 Web Seed 的实际出口未知。 | 四个协议/组件名未解释；「实际出口未知」是安全边界，但表述抽象，用户不知道该做什么 |
| VPN、TUN 和外部下载器需单独检查。直连可能向节点暴露出口 IP。 | 重要风险被埋在第 5–6 行中段；没有把「想隐藏 IP 就该怎么做」翻成行动 |
| 限速可在主窗口选择。严格暂停不控制外部下载器或其他程序。 | 「限速」与当前问题无关；「不控制外部下载器」是重要边界，却夹在段落里 |
| 解除严格暂停？已暂停任务仍需手动继续。（保存后生效） | 真正的问题在最后一行；「是/否」要用户自己对照上一句翻译；「保存后生效」的「保存」不在弹窗里，而在上一层的设置窗口底部 |

入口本身的问题：

- 「网络与代理」听起来像一个**配置代理服务器**的页面（填类型/主机/端口/账号），点进去却是一段只读状态 + 严格暂停开关 + 技术免责声明的大段文字，预期与内容不符。
- 按钮标签在「网络与代理」与「网络 · 严格暂停」之间切换，把**状态**放在**按钮名**里；用户看到一个「网络 · 严格暂停」的按钮，会疑惑这是当前状态、可点动作还是页面标题。
- 点击后先弹 MessageBox、再回设置点「保存」：同一个动作跨两个窗口、两次确认，且「是(Y)」到底是「解除严格暂停」还是「保持触发」需要读上下文，误点风险高。
- 技术信息本身是安全边界（不能删）：直连可能暴露出口 IP、严格暂停不控制外部下载器、Tracker/DHT/Web Seed 出口未知、开关只在代理生效时适用等，都是 REQ-023 已确认的约束；问题在于**全部平铺在第一层**，没有主次与分层。

相关约束（实现时不得改语义）：REQ-023 定义断网/代理/隐私边界；REQ-050 区分「全部暂停」与「严格暂停」；REQ-052 已记录同一弹窗的实测证据；三项已确认功能缺陷（单集磁链集号 01、第二季 13–24 标成第 1 季、四位集号单集误列合集）与本项无关，不夹带修复。

## 3. 外部调研：开源下载器 / 追番工具 / 动画客户端 / 系统怎么做

### 3.1 逐项对照

| 项目 | 入口与组织方式 | 默认呈现 | 高级/边界信息 | 提交动作 |
| --- | --- | --- | --- | --- |
| **Kazumi**（开源动画客户端，Flutter） | 设置里单列「网络设置」页；列出番剧条目加速、规则仓库镜像、图片加速三项网络加速选项，以及「启用代理」与「代理配置」 | 按用途分组：番剧条目加速（镜像/ECH/直连）、规则仓库镜像（默认启用）、图片加速（ECH/镜像/直连）；「启用代理」默认关闭 | 「代理配置」只在启用代理下列出地址与认证；每项都给默认值与用途说明 | 代理开关 + 配置字段，随设置保存 |
| **AutoBangumi**（开源自动追番） | 独立的「代理」配置节/文档页 | 6 个字段：启用（默认关）/类型（http/https/socks5）/地址/端口/用户名/密码 | 明确写出代理用于「RSS、搜索源、TMDB、Bangumi、LLM provider 等外部服务」；文档按字段列说明与默认值 | 「保存并重启」 |
| **ani-rss**（开源自动追番） | 配置 → 代理设置页 | 先讲用途与范围：仅影响程序访问外部网站/API 的网络请求，不改本地文件与下载器挂载路径，仅支持 HTTP 代理；再列受影响服务（Mikan RSS、Bangumi、TMDB、Telegram） | 主机/端口/鉴权、按域分流列表、内置连通性测试、常见症状（RSS 超时/SSL/DNS/Bangumi/TMDB/Telegram 无法访问）与使用建议 | 保存 |
| **Animeko / Ani**（开源动画客户端） | 设置 → 网络 → 全局代理设置 | 代理模式三选一：禁用 / 系统 / 自定义；自定义时填 HTTP(S)/SOCKS 地址与可选用户名/密码 | 在 Issue 中说明「全局代理设置只影响数据源/番剧请求，视频不一定走代理」；PR #3550 增加同样三模式 | 确认保存 |
| **qBittorrent 5.3.1**（开源下载器） | Options → Connection 内设独立的 **Proxy Server** 分组 | Type（None/HTTP/SOCKS4/SOCKS5）、Host、Port、认证；每个用途一个复选框 | 每个复选框都有说明：`Use proxy for BitTorrent purposes`（否则只用于 tracker）、peer connections、RSS、「Search engine, software updates or anything else」；「hostname lookups via proxy」；密码不加密提示 | OK/Apply/Cancel |
| **Windows 11**（系统设置） | 设置 → 网络和 Internet → 代理 | 两组：**自动代理设置**（自动检测设置 / 使用设置脚本）与**手动代理设置**（使用代理服务器）；默认只显示每行简短状态 | 点「设置」后才进对话框：开关、代理 IP/端口、例外列表（支持 `*.example.com` 分号分隔）、「本地地址不使用代理」；说明例外语法 | 各自对话框内「保存」 |

来源：[Kazumi 功能模块·网络设置](https://kazumi.app/docs/intro/module-details/#网络设置)、[AutoBangumi 代理文档（中文）](https://github.com/EstrellaXD/Auto_Bangumi/blob/main/docs/config/proxy.md)、[AutoBangumi 代理文档（英文）](https://github.com/EstrellaXD/Auto_Bangumi/blob/main/docs/en/config/proxy.md)、[ani-rss 代理设置](https://docs.wushuo.top/config/proxy)、[Animeko PR #3550（全局代理设置）](https://github.com/open-ani/animeko/pull/3550)、[Animeko Issue #267（代理只影响数据源的说明）](https://github.com/open-ani/animeko/issues/267)、[qBittorrent release-5.3.1 optionsdialog.ui](https://github.com/qbittorrent/qBittorrent/blob/release-5.3.1/src/gui/optionsdialog.ui)、[Microsoft：Use a proxy server in Windows](https://support.microsoft.com/en-us/windows/experience/connectivity-networking/use-a-proxy-server-in-windows)。

设计原则来源：[NN/g Progressive Disclosure](https://www.nngroup.com/articles/progressive-disclosure/)、[NN/g Dealing with Technical or Professional Jargon](https://www.nngroup.com/articles/technical-jargon/)、[NN/g Visibility of System Status](https://www.nngroup.com/articles/visibility-system-status/)、[Microsoft Command Buttons](https://learn.microsoft.com/en-us/windows/win32/uxguide/ctrl-command-buttons)、[Microsoft Confirmations](https://learn.microsoft.com/en-us/windows/win32/uxguide/mess-confirm)、[Microsoft Dialog Boxes](https://learn.microsoft.com/en-us/windows/win32/uxguide/win-dialog-box)。

### 3.2 归纳：这些项目共同做对了什么

1. **先把「这里能做什么」说清楚，再给控件**：Kazumi 用「网络设置」页按用途分组（加速 / 代理）；ani-rss 开头先讲代理影响哪些请求、不影响什么；AutoBangumi 把「启用」放在第一项、默认关闭。没有一家把「状态、风险、配置、无关提示」揉成一段。
2. **一层只放一个决定**：Windows 11 代理页只给「自动 / 手动」两行概览，点「设置」才编辑；qBittorrent 把 Proxy Server 收敛在 Connection 的独立分组里，各用途用带说明的复选框逐项表达。
3. **作用范围写成人话**：qBittorrent 在每个复选框旁写用途（BT / peer / RSS / 其他）；ani-rss 明确「仅影响外部网站与 API 请求，不改变本地文件与下载器挂载路径」；Animeko 说明全局代理只影响数据源。米库同样需要回答：「严格暂停影响内置下载器/添加/检索/登录恢复，不影响外部下载器、PotPlayer 等」。
4. **每个技术项有解释与默认值**：Kazumi 每项写默认启用/关闭；Windows 例外列表给语法与示例；qBittorrent 每个 checkbox 有 tooltip 说明。米库的「计量网络」「BT 开关」「Peer 开关」「网卡绑定/地址绑定」「Tracker/DHT/Web Seed/VPN/TUN」都需要翻译或收进「高级详情」。
5. **动作直接写在按钮上，同时把问题说清**：Windows 用「保存」、AutoBangumi 用「保存并重启」；Microsoft 确认指南建议：当确认理由对用户显而易见时优先具体回应，否则用是/否，不要用「确定/取消」代替是/否；具体标签也可能被习惯性点击，所以确认正文必须把问题与后果写清。米库现在是「是(Y)/否(N)」+ 问题埋在一段技术说明末尾 + 还要回上一层点「保存」。

### 3.3 设计原则支撑（可直接引用）

- **渐进披露（Progressive Disclosure）**（[NN/g Progressive Disclosure](https://www.nngroup.com/articles/progressive-disclosure/)）：NN/g 定义「Progressive disclosure defers advanced or rarely used features to a secondary screen, making applications easier to learn and less error-prone」；「Initially, show users only a few of the most important options」。→ 首屏只留：当前状态一句话、严格暂停开关/动作、一个「查看技术详情」入口；计量、代理字段、绑定、Tracker/DHT/Web Seed 等放到二级层或使用说明。
- **技术术语是相对的**（[NN/g Dealing with Technical or Professional Jargon](https://www.nngroup.com/articles/technical-jargon/)）：NN/g 指出「whether or not a given word counts as jargon depends on who is reading it. The same word can be meaningful to you, but meaningless to your reader.」→ 对普通追番用户，qB/BT/Peer/Tracker/DHT/Web Seed/网卡绑定/计量网络 都是术语；要么换成白话，要么在二级层解释。
- **命令按钮与对话框**（[Microsoft Command Buttons](https://learn.microsoft.com/en-us/windows/win32/uxguide/ctrl-command-buttons)、[Microsoft Confirmations](https://learn.microsoft.com/en-us/windows/win32/uxguide/mess-confirm)）：标签用具体动词、自解释；需要更多信息/确认的命令加省略号，但仅打开独立设置页/窗口的入口（如 About/Options/Settings）不加省略号；不要用命令按钮设置状态；确认类对话框建议在理由对用户显而易见时用具体回应，否则用是/否，不要用「确定/取消」替代是/否；默认按钮取安全项。→ 米库可用具体动作按钮（如「启用严格暂停」「解除严格暂停」，取消仍用标准「取消」），最终文案与是否用省略号交由 M4 比稿与用户确认。
- **状态可见性**（[NN/g Visibility of System Status](https://www.nngroup.com/articles/visibility-system-status/)）：在当前状态、能做什么、点下去会怎样三件事上给足反馈，让用户感到可控。→ 弹窗首行先给「当前：严格暂停已开启/未开启」，动作完成后给出结果回显，而不是让用户从约 8 行技术文本里自己推断。
- **排版/信息层级**：ANI-RSS 等把关联操作分组并给标题；Windows 代理用两级页面；米库的设置弹窗是 650×370 的小窗，不应承载一整段技术说明 + 决策。可考虑把「网络与代理」变成设置里的独立一页或独立对话框（需 M4 比稿）。

## 4. 方案建议

### 选项 A（最小改动）

保留现有 MessageBox 和入口位置，只做：① 入口按钮恒定名称（若仍点击打开确认/对话框，按指南加省略号；独立设置页入口不加）；② 弹窗文案改写为白话 + 分层（首行状态、3 句要点、末尾「查看详情」链接/复制）；③ 按钮由「是/否」改为「启用严格暂停 / 解除严格暂停 / 取消」；④ 明确并简化生效路径。成本低，立刻可读；缺点是小窗里仍塞不下太多层级，入口仍像「代理配置」。

### 选项 B（推荐：独立「网络」设置页或二级对话框 + 渐进披露）

把「网络与代理」从 Settings 底部的一个按钮升级为**独立入口**（候选：设置分类增加「网络」页；或保留按钮但打开单独的自绘对话框，尺寸与版式按内容设计），内容按以下层级组织（具体布局与视觉先用 M4 比稿）：

1. **顶部状态卡（一句话/两块）**
   - 「网络：Wi-Fi 已连接 · 非按流量计费」（若检测不到就写「网络状态未知」；「按流量计费」加问号说明：如手机热点/按量套餐）
   - 「严格暂停：未开启 / 已开启（内置下载已停止，无法添加或开始新任务）」+ 当前内置下载器代理状态白话：「下载器代理：未设置（直连）」。
2. **主操作区（一个决定）**
   - 一个清晰的开关或主按钮：「严格暂停」/「解除严格暂停」；旁边 2–3 行白话说明：开启后会停止内置下载、阻止添加/启动/自动检索/登录恢复；**不会**停止外部下载器（迅雷、比特彗星、PotPlayer 等）；解除后不会自动继续已暂停任务，需回主界面点「继续全部」。
   - 动作立即生效（或就在本页明确「保存」），不依赖上一层设置窗口的「保存」；操作成功/失败用行内文字回显。
3. **「查看技术详情」折叠区（默认收起）**
   - 计量/Wi-Fi 判定细节；内置下载器代理：qB 代理类型/主机/端口、BT 开关、Peer 开关、网卡绑定、地址绑定；元数据/检索走系统代理或直连、内置控制仅走本机；Tracker/DHT/Peer/Web Seed 实际出口未知；VPN/TUN 需单独检查。
   - 每项首次出现给白话解释；技术原词保留在括号里，便于对照 qBittorrent 与使用说明。
4. **安全与边界提示（保留但放到合适位置）**
   - 一句白话放主操作区下方：「直连可能暴露你的公网 IP；使用 VPN/代理/外部下载器时请另行确认出口。」
   - 详细边界（严格暂停不控制外部下载器或其他程序、限速在主窗口设置等）放详情区/使用说明；不删除任何既有安全边界。
5. **入口名**
   - 恒定、自解释；若仍是打开二级对话框的命令按钮可带省略号（如「网络与代理…」「网络与严格暂停…」），若改为独立设置页条目（如设置分类「网络」）则按设置页命名、不加省略号；状态在设置行/页内单独显示，绝不改按钮名。最终名称开工前请用户拍板。

### 选项 C（暂不推荐）

做成「网络诊断/代理配置中心」：允许在此编辑 qB 代理、测速、增删例外域名、自动检测出口 IP。这扩大功能与风险（代理配置、隐私探测、qB API 写入），超出本次「看懂、理清」的诉求；如果后续要加，单独立项。

## 5. 排期与验证建议

- **优先级：P5（体验/可理解性）**。功能行为不变、不丢数据，有绕行（看使用说明/不问就保持默认）；按 `AGENTS.md` 排在 P4 新功能 REQ-054 之后。若用户认为该入口已经妨碍正确使用严格暂停，可在开工前升为 P2 并说明理由。
- **队列**：本 PR 在 `.team/relay/queue.json` 的 `next` 末尾追加 `REQ-058`，顺序 `[REQ-052, REQ-054, REQ-058]`；本项不抢写当前队首 REQ-052 的 in-flight 验收文件，不与 REQ-054 的 PR #105 并发。若用户要求优先，改队列即可（用户指定的次序优先）。
- **与 PR #105 的 queue 冲突说明**：PR #105（REQ-054，head `bfb8baa`）的 diff 也在 `queue.json` 的 `next` 尾部操作（移除 `REQ-054`），与本 PR 的 `next` 追加文本重叠；若 #105 先合并，本 PR 需在最新 main 上把 `next` 调整为 `[REQ-052, REQ-058]` 并重测；若本 PR 先合并，#105 rebase 后应保留 `REQ-058`。`requirements.md` 的 hunk 不重叠（#105 改 REQ-054 区段，本 PR 仅在末尾追加）。
- **交付拆分**：本轮仅调研/登记需求，不实现。实施时建议先做 1 个 PR：新入口 + 新弹窗/页面 + 白话文案 + 具体动作按钮 + 生效路径 + 使用说明同步 + 测试；如需多轮 M4 设计（布局对比：设置第 4 页 vs 独立对话框 vs 底部按钮改版），在 PR 记录实际通道（M Plan/Go Plan 优先、官方 API 兜底）、模型、effort、截图、用量/额度与发现。
- **开工前**：① 与用户确认入口名与是否独立成页；② 只读核对 REQ-023/050/052 的既有断言与实测（`t08-network-policy-dialog.png`、`t08-invalid-proxy-strict-pause.webp`）；③ 查现有 `NetworkDialogTests`、`UiStateTests` 等测试，确定需要保留/更新的文案断言。
- **验收**：
  - 用户不看使用说明，能说出：当前是否开启严格暂停；这个入口是做什么的；开启/解除后会发生什么、不影响什么；解除后要不要手动继续下载；直连/代理/外部下载器各有什么风险边界。
  - 入口按钮名称不随状态变化；弹窗无「是(Y)/否(N)」；同一个动作只需一次明确确认即可生效（或同页明确保存），不会出现「点了是还要去别处点保存」。
  - 严格暂停的触发条件、qB 调用、暂停集合、登录恢复、代理无效自动触发与解除后不自动恢复等语义不变（REQ-023/050/052 相关测试通过）。
  - 默认首屏不含未解释的 qB/BT/Peer/Tracker/DHT/Web Seed/TUN/计量/网卡绑定等术语；技术详情折叠区保留所有既有安全边界和可查项；隐私提示保留。
  - 在 100/125/150/175/200% DPI、明/暗主题、高对比模式下可读且不截断；键盘/读屏可达；M4 审查（REQ-057 通道）与严格只读 DSH 复核通过；隔离实机截图前后对照。
- **不建议**在本项里合并处理：REQ-052 的三项已确认功能缺陷、英文/其他语言本地化、代理配置写入功能、下载列表状态列改版。

## 6. 开工前需与用户确认

1. 入口形态：把「网络与代理」做成设置里的独立一页（如第 4 个分类「网络」），还是保留底部按钮但改打开独立、可折叠的对话框？
2. 名称：若改为独立设置页，是否叫「网络」或「网络与代理」；若保留按钮/二级对话框，是否用「网络与代理…」或「网络与严格暂停…」等更说明用途的名字？
3. 是否接受默认只显示「状态一句话 + 严格暂停开关 + 查看技术详情」三层；技术详情默认收起、使用说明保留全文？
4. 排期：接受排在 REQ-054 之后（P5）吗？若希望尽快做，是否放到 REQ-052 收尾之后、REQ-054 之前？
