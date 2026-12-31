# 米库追番网页版与 Azure 部署调研（2026-12-31）

> 只读调研：未改仓库、未登录 Azure、未读取用户凭据、未访问/下载版权内容、未构建或压测。以下成本/并发为公开资料与量级估算，**不是报价或压测结论**；Azure 学生权益、可用区域、规格与价格以用户账户实际页面为准。
>
> **用户 2026-12-31 最终口径（本需求的确定范围）**：**站长侧不挂任何本地 Agent/本地程序**，全部部署在 Azure 上；它是一个**纯资源检索站（磁力/种子站）**：把现有的种子检索与合集/集数解析算法放到 Azure 上，用户点进一部番 → 得到**磁力包/种子包**（磁链列表/磁力文本，或合集 `.torrent`/批量磁链）→ 用访客自己的本地 qBittorrent 等打开，解析出全部集数/文件并下载到访客本地磁盘；**不读取访客本地文件夹、不做网页播放器/在线播放**；没有自动追番/同步。这里的“本地”均指访客自己的电脑，不是站长本地 PC。关键限制：① 浏览器不能自动调用访客 qB，磁链/种子只能提供链接/文件/复制（magnet 链接可能由系统已注册下载器接管）；② 仅磁链时站点在访客打开 qB 前未必能拿到完整文件列表，只能依据标题/合集解析标注预计集数；要精确文件列表需抓取并解析公开 `.torrent`（小体积元数据，不存媒体）；③ Azure 不存媒体、不做种、不代理下载/转码；访客下载与本地播放不经过 Azure；若由 Azure 代理/存储媒体则产生出站/版权风险，不建议；④ 之前关于“本地 Agent + 隧道 + 站长 PC”“访客本地目录/网页播放器”的描述不再适用，仅保留开源对照与成本参考。
>
> 在线播放成本量级补充：每路 1080p 约 3–5 Mbps（1.35–2.25 GB/小时）；Azure 出站前 100 GB/月免费，之后美东约 $0.08–0.087/GB、东亚约 $0.11–0.12/GB。1 人每天 2h 约 135 GB/月（超出约 35 GB≈$4/月）；2 人每天 2h 约 270 GB/月（超出约 170 GB≈$19/月）；加小 VM 约 $6–7/月，约 $11–26/月量级。家庭上行 10–15 Mbps 约支持 2–3 路 5 Mbps。浏览器原生直放仅 MP4(H.264/AAC) 等较稳；MKV/HEVC/10-bit/FLAC/ASS 需重封装/转码/字幕转换，另评估。

## 结论摘要

- 可以做网页版，但不能把 WinForms 直接套浏览器壳。当前界面/托盘/悬浮窗、Windows 路径与盘符校验、PotPlayer/VLC 启动、Media Foundation 音频解码都依赖 Windows，Web 端需要重写 UI 与部分宿主/播放/存储层。
- **推荐 MVP 为混合方案 A：本地 PC 继续负责下载、媒体、播放和字幕对轴；Azure 只做 Web 控制面、登录鉴权与远程入口。** 桌面端增加只监听回环的本地 Agent，主动经出站加密隧道/WebSocket（或 FRP/Tailscale/Cloudflare Tunnel，Azure Relay 需另核价）连接 Azure；Azure 只跑 Web 前端+鉴权+反代，qB 仍只绑本机 127.0.0.1，浏览器不接触 qB 账号和家庭端口。CPU/磁盘/版权内容留在本地，Azure 几乎无媒体出站流量；代价是 PC 要常开，MVP 不做网页播放。
- 若做**全托管**，应落在 Azure VM（Linux/Windows IaaS）上运行 ASP.NET Core Web + qBittorrent-nox（或 Windows qB）+ 数据盘，播放另接 ffmpeg/Jellyfin。App Service/Container Apps 不适合承载 qB/BT：免费层限额小、容器入口不支持 UDP（DHT/LSD 等）、本地盘临时；不能运行现有 WinForms。全托管的出站流量、磁盘、转码与版权/P2P 合规风险显著更高，学生 100 美元额度不适合作为面向朋友长期运行的全托管下载/播放服务器。
- 开源项目（AutoBangumi、ani-rss、Sonarr/Radarr、Jellyfin 等）的共性是：下载/整理与控制面、媒体服务分离；下载工具面向单管理员；多用户/转码/远程播放由 Jellyfin 这类媒体服务器承担。没有找到“本地桌面下载 + 服务器只控制面”的完全同款开源项目，说明 A 路线可作为米库的轻量差异化，但要自建 Agent/隧道/鉴权。

## 仓库复用边界（只读核对）

- **可复用**：新番表与 RSS/站点解析、直连追番与换源状态机、双语选择、订阅/任务模型与备份策略、qB WebUI 客户端（需抽 BaseAddress/密钥/引擎启动）、字幕源检索、Silero 推理逻辑（音频解码需另处理或留在 Windows）。
- **需重写/移植**：全部 WinForms 界面与托盘/悬浮窗/单实例/自启；Host 的 Windows 路径/盘符校验；播放器启动与 PlaybackPath；qB 引擎路径/启动；本地 loopback 供流到浏览器（需新鉴权、HLS/转码或 Range 服务；现有边看只给本机播放器）；Media Foundation 音频解码；单机 JSON 状态仓库改为并发安全的数据层（SQLite WAL/单写或等效），避免多页面/多进程写同一份文件。
- 现有安全边界：qB WebUI 只绑 127.0.0.1，带认证/HostHeaderValidation/CSRF；网页化时**绝不能把 qB WebUI 暴露公网**，Azure 也不应直接访问家庭内网；Agent 走主动出站连接，浏览器永远不拿 qB 账号。

## 开源参考

| 项目 | 做法 | 借鉴点 |
|---|---|---|
| [AutoBangumi](https://github.com/EstrellaXD/Auto_Bangumi)（Python, MIT） | RSS→qB/aria2，Docker；Web 单管理员登录；对接 Jellyfin/Plex 整理 | 抓取/规则/整理与下载器解耦；服务端不承担播放 |
| [ani-rss](https://github.com/wushuo894/ani-rss)（Java, GPL-2.0） | qB/Transmission/Aria2，Docker/桌面；默认 admin；可对接 Alist | 下载/整理/存储可拆层；单管理员安全设置 |
| [Sonarr/Radarr](https://github.com/Sonarr/Sonarr)（C#/.NET, GPL-3.0） | PVR；对接 qB/Transmission 等；媒体在服务端/NAS；Web Forms 登录+API Key | 最接近“Web 管理下载”；控制面与下载器/媒体库分离 |
| [qBittorrent](https://github.com/qbittorrent/qBittorrent)（C++/libtorrent） | headless qbittorrent-nox；需要磁盘、端口与入站可达性；WebUI 单账号 | 直接作为下载引擎；WebUI 只应回环或反代+认证 |
| [Kazumi](https://github.com/Predidit/Kazumi)（Flutter, GPL-3.0） | 客户端规则在线采集/播放；Web 分支为本地服务/局域网访问 | 浏览器播放可来自本地服务，不一定要服务端存视频；非公网多用户方案 |
| [Jellyfin](https://github.com/jellyfin/jellyfin)（C#/.NET, GPL-2.0） | 自托管媒体服务器，多用户、多客户端、实时转码 | 若做全托管网页播放，优先复用而非自研播放器/转码 |
| [AList](https://github.com/AlistGo/alist)（Go, AGPL-3.0） | 多存储文件列表/WebDAV；不做 BT/转码 | 存储层可独立；代理视频仍有出站流量 |

## 并发与性能（量级估算，需真实压测）

| 场景 | 2C2G | 2C4G | 4C8G | 主要瓶颈 |
|---|---|---|---|---|
| 仅 Web 控制面（下载在本地 PC） | 约 5–10 个活跃浏览器；建议先验收 1–5 人 | 10–20 | 20–50 | 本地 PC、家庭上行、隧道往返；Azure 很闲 |
| Azure 全托管，网页直放 5 Mbps/路 | 1–3 路（qB+Web 内存偏紧） | 3–5 路 | 6–10 路 | 出站带宽与费用、同盘 IO、qB 并发 |
| 再加 1080p 软件转码 | 约 0–1 路，不建议 | 约 1 路（低预设） | 约 1–3 路 | vCPU；B 系积分耗尽后降速 |
| 4K/HEVC 转码 | 不可行 | 很吃力 | 0–1 路也需实测 | CPU/GPU；成本高 |

- “最多几人”没有单一答案：在线账号、同时刷新、并发播放、是否转码是不同维度。**控制面舒适区 1–5 人**；打开页面看队列即使 10 人也不重；同时看视频/转码才会卡。
- 带宽：3/5/10 Mbps 每路约 1.35/2.25/4.5 GB/小时；100 GB/月免费出站仅够 74/44/22 小时。3 人×5 Mbps×2 小时/天≈405 GB/月；超出约 305 GB 在东亚约 $34/月、美东约 $24–27/月；10 Mbps 则约 $57–78/月。BT 做种上传也计出站；入站通常免费，家庭侧 3 路 5 Mbps 需 15 Mbps 上行。
- 磁盘：1080p 24 分钟约 1–2 GB/集，12 集约 12–24 GB；全托管建议至少 128 GiB 数据盘（256 GiB 更稳），OS 另需约 30–32 GiB；低档 Standard SSD IOPS/吞吐有限，下载随机写、边看、转码临时文件同盘会互相拖累。qB resume/SQLite 放本机附加盘，不放 Azure Files/SMB；多页面轮询由服务端聚合后推送，避免每页各自轮询 qB。

## Azure 学生方案（GitHub Student Developer Pack → Azure for Students）

- 公开资料：$100 额度、12 个月、无需信用卡；免费服务含每月 750 小时 B1s/B2pts_v2/B2ats_v2 等（具体以账户为准）；Marketplace 商品不能用额度支付；额度须用于教育/教学/非商业研究或为这些目的设计、开发、测试、演示软件（**面向朋友长期运行的追番/下载/播放是否属于此范围不明确，应先向 Microsoft/学校确认**）。
- 学生订阅有区域 allowlist；中国区（世纪互联）与全球 Azure 不同，能否开通/可用区域需在门户核实，不能默认 East Asia/Japan 可用。额度用完或 12 个月到期订阅可能被禁用，结束后约 90 天内可升级为即用即付恢复；不要把 Azure 当唯一数据副本。
- 价格量级（2026-12-31 Retail Prices API/East US 估算，实际按区域/币种/协议）：B1s Linux 约 $0.0104/h≈$7.6/月、Windows≈$10.2/月；B2s 2C4G Linux≈$30.4/月、Windows≈$36.2/月；B2ats_v2 Linux≈$6.9/月；32/64/128 GiB Standard SSD 约 $2.40/$4.80/$9.60/月；Standard 公网 IP≈$3.65/月；出站前 100 GB/月免费，之后美东约 $0.08–0.087/GB、东亚约 $0.11–0.12/GB。

| 方案（按 730h/月） | 月成本约 | $100 可用约 |
|---|---:|---:|
| 混合控制面：B1s/B2ats_v2 免费 750h + 32 GiB + IP + <100 GB 出站 | ≈$6 | 约 12 个月（额度 12 个月到期） |
| 混合控制面，无免费 VM：B1s 付费 + 32 GiB + IP | ≈$14 | 约 7–8 个月 |
| 混合控制面，B2s 2C4G + 32 GiB + IP | ≈$36–39 | 约 2.5–2.8 个月 |
| 全托管：B2s 2C4G + 128 GiB + IP + 405 GB 出站（东亚） | ≈$77（美东≈$70） | 约 1.3–1.4 个月 |
| 全托管：免费 B2ats_v2（1 GiB）+ 128 GiB + IP + 405 GB 出站 | ≈$40–47 | 约 2.1–2.5 个月（1 GiB 不宜转码） |

- 成本坑：只关机不释放（Deallocate）仍计费；释放后磁盘/静态公网 IP 继续计费；删 VM 可能留下 NIC/公网 IP/OS 盘；快照/Azure Backup/Log Analytics/Bastion/NAT/LB 另计；Spot 可能随时被逐出；B 系 CPU 积分耗尽会限速。学生 750h≈一台机 7×24，不能再开第二台。

## 关键风险与待确认

1. Azure 实际订阅类型、VM SKU/区域/系统/系统盘/数据盘/公网 IP/带宽/预算/到期日；是否真为 Azure for Students、可用区域。
2. 合规：学生条款用途限制；Azure AUP 与版权/知识产权投诉（已有订阅因 DMCA 被禁用的公开案例）；是否允许 BT/P2P/做种；所在地区传播风险。
3. 访问方式：公网 IP 或域名、NSG 只开 443、TLS 证书、反代/隧道（自建 WebSocket/FRP/Tailscale/Cloudflare Tunnel）、RDP/SSH 是否仅本人；是否接受非 Azure 入口。
4. 账号与鉴权：Entra ID 还是本地账号；邀请制/公开注册；owner/operator/viewer 角色；MFA、限流、会话失效；qB 凭证绝不下发浏览器；Agent 设备令牌/mTLS/密钥轮换。
5. 数据与备份：下载目录、磁盘容量/清理、保留时长；快照/Azure Backup 与恢复演练；学生到期迁移；媒体是否上云。
6. 播放：浏览器原生直放仅 MP4(H.264/AAC) 等较稳；MKV/HEVC/10-bit/FLAC/ASS 字幕通常需转码/重封装，ASS 可能烧录或转 WebVTT；转码 CPU/GPU、字幕样式、4K HDR 是独立成本。
7. 本地依赖：PC 是否 24h 在线、休眠/重启/断网时网页显示离线；家庭上行；远程轮询是否影响本地 qB/字幕对轴。
8. 来源可达性：Nyaa/dmhy/AnimeGarden 等从 Azure 数据中心 IP 可能被反爬/拦截；混合方案把检索留在本地可规避；Mikan 个人 RSS token 需加密保管、不入日志/Git。

## 主要来源

- 本仓库：`README.md`、`MikanDesk/MikanDesk.csproj`、`MikanDesk/Program.cs`、`Host.cs`、`Downloader.cs`、`SpeechAlignment.cs`、`.team/workbench/docs/stream-playback.md`、`remote-updates.md`。
- 开源：[AutoBangumi](https://github.com/EstrellaXD/Auto_Bangumi) · [ani-rss](https://github.com/wushuo894/ani-rss) · [Sonarr](https://github.com/Sonarr/Sonarr) · [qBittorrent WebUI API](https://github.com/qbittorrent/qBittorrent/wiki/WebUI-API-%28qBittorrent-5.0%29) · [Kazumi](https://github.com/Predidit/Kazumi) · [Jellyfin](https://github.com/jellyfin/jellyfin) · [AList](https://github.com/AlistGo/alist)
- Azure：[Azure for Students](https://azure.microsoft.com/en-us/free/students/) · [Azure 教育 FAQ](https://learn.microsoft.com/zh-cn/azure/education-hub/faq) · [学生订阅禁用与恢复](https://learn.microsoft.com/en-us/azure/cost-management-billing/manage/azurestudents-subscription-disabled) · [学生订阅区域限制 Q&A](https://learn.microsoft.com/en-us/answers/questions/5927694/im-unable-to-create-any-virtual-machines-on-azure) · [Microsoft Online Services 可接受使用政策](https://www.microsoft.com/licensing/terms/en-US/product/ForOnlineServices) · [知识产权侵权报告](https://www.microsoft.com/legal/intellectualproperty/infringement) · [Azure 订阅因 DMCA 被禁用案例](https://learn.microsoft.com/en-us/answers/questions/2282661/azure-subscription-is-disabled) · [Bv1](https://learn.microsoft.com/en-us/azure/virtual-machines/sizes/general-purpose/bv1-series) · [Basv2](https://learn.microsoft.com/en-us/azure/virtual-machines/sizes/general-purpose/basv2-series) · [带宽定价](https://azure.microsoft.com/en-us/pricing/details/bandwidth/) · [公网 IP 定价](https://azure.microsoft.com/en-us/pricing/details/ip-addresses/) · [托管磁盘定价](https://azure.microsoft.com/en-us/pricing/details/managed-disks/) · [Retail Prices API](https://prices.azure.com/api/retail/prices) · [App Service 限额](https://learn.microsoft.com/en-us/azure/azure-resource-manager/management/azure-subscription-service-limits) · [Container Apps 入口](https://learn.microsoft.com/en-us/azure/container-apps/ingress-overview) · [Entra ID 登录 Linux VM](https://learn.microsoft.com/en-us/entra/identity/devices/howto-vm-sign-in-azure-ad-linux) · [Azure VM 备份](https://learn.microsoft.com/en-us/azure/backup/backup-azure-vms-introduction) · [Spot VM](https://learn.microsoft.com/en-us/azure/virtual-machines/spot-vms)

**限制**：未实测目标 Azure 账户、带宽、区域、P2P 可达性、转码/并发与真实成本；价格为公开资料量级估算；学生条款适用性需向 Microsoft/学校确认；本调研不构成部署/购买建议。