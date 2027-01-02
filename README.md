# 米库追番（MikuBangumi）

米库追番是一个面向 Windows 的动漫追番与下载桌面应用，使用 .NET 10 和 WinForms 编写。它把「新番表 → 追番 → 自动找源 → qBittorrent 下载 → 播放 / 字幕 / 媒体库」串成一条本地工作流。

> 仅用于下载和分享你有权使用的内容。本项目与文中提到的片源站点、字幕组及第三方软件没有隶属或合作关系。

**当前状态**：源码已公开；当前推荐安装包为 [v0.4.12-test.2](https://github.com/KagaMiku39/miku-bangumi/releases/tag/v0.4.12-test.2)（Windows x64，2026-12-30 测试版，构建自 `main` `500195a`）。[v0.4.12-test.1](https://github.com/KagaMiku39/miku-bangumi/releases/tag/v0.4.12-test.1) 保留为上一测试版；[历史 Wizard 归档](https://github.com/KagaMiku39/miku-bangumi/releases/tag/v0.4.12-wizard-archive-20261229) 仅供比对，请勿安装。

## 下载安装（直接使用）

不想开发的话，直接下载 [v0.4.12-test.2 安装包](https://github.com/KagaMiku39/miku-bangumi/releases/download/v0.4.12-test.2/MikuBangumi-Setup-0.4.12-test.2.exe)，运行下载的 `.exe`，按向导选择安装位置、下载目录和要安装的组件。安装包已经包含内置 qBittorrent 引擎，并可选择安装 PotPlayer、VLC、迅雷或比特彗星。

- 请认准 `v0.4.12-test.2`：大小 **451,275,264 字节**，SHA-256 `7393819A06CACF2393BB32589D1DC3EB8A4421DAD70CA7C54A6BBE2566D91245`；内嵌主程序版本 `0.4.12+500195a…`。`v0.4.12-test.1` 仅保留为上一测试版；`v0.4.12-wizard-archive-20261229` 是 2026-12-22 的更早构建，仅作归档比对，不要下载使用。
- `v0.4.12-test.2` 未包含发布后合入的 REQ-015（双语历史集升级）与 REQ-011（第 1 集漏下与通用补洞，PR #97 已合并，`4d9e7fc`）；二者均需新构建才包含，在 test.2 上验收时请勿把对应结果归因于该包。
- 当前发布为**测试版**，安装器未做代码签名，Windows SmartScreen 或杀毒软件可能提示“未知发布者”；请核对发布页给出的 SHA-256。生产 `Setup.exe` 目前只有向导与 `--verify`，不提供静默安装参数（卸载脚本支持 `-Silent`）。
- 安装包体积较大（约 430 MiB），因为内嵌了 qBittorrent 与四个官方可选组件安装包；可选第三方组件为官方安装包，其再分发许可尚未完成独立评估。
- 已在 D 盘独立目录本机验证向导安装→首次启动→保留数据更新→卸载，并做真实公开片源的短时部分下载/暂停/恢复；第二设备 pc-a 已完成独立实机复核（Issue #106/#114：A 下载/校验、B 全新向导安装/启动、F 保留数据更新/卸载通过；C 主流程通过并独立复现“集数 01、标题第 24 集”缺陷①；D 极端/恢复部分通过（含 state/library 备份恢复）；E 35/35 图经官方 API 兜底 13 轮/26 图 + M Plan/Go Plan 补审 5 轮/9 图；缺口见台账；pc-a 补测回执 #114 comment 8225995364：F1 长路径下载与联接扫描通过、F1-3 ACL 部分通过（2 发现）、F3 部分（100% DPI(96)/930×658 已验；125/150/200%、高对比/系统主题未做）、F4 立即同步/非法磁链连点部分；F2/F5 未执行，缺口见台账；pc-b 受控实机补 T10（长路径下载/联接扫描通过，ACL 部分通过并独立复现“目录已有内容”提示）与 T09 阶段①②③（仅阻断 nyaa.si → “已添加 1 集 · 1 部失败”；全源阻断 → 四主源聚合失败、不清基线/任务/记录；恢复 → “已添加 1 集”只补第 23 集、清错、无重复；另受控验证 `AutoSync=true` 失败后约 2 分钟自动重试，成功 15 分钟正常间隔未运行时验证）及 T15 最小 930×548 窗宽（新番表/下载列表/添加磁链预览/设置，并补我的番剧/暗色新番表/暗色我的番剧；向导固定 704×570+AutoScroll 无最小窗宽拖拽态；owner 布局观察，未新增 M4），缺口见台账）。补充完成 MiniMax-M4 high 对 test.2 的 25 张实机截图（含暗色主题 2 张）正式审查与合成/真实极端用例（T01/T02/T03/T04/T06/T07/T12/T13/T15 部分；T07 已补关闭到托盘、qB 正常关停后续传、强杀回退归因与单项暂停对照；T04 已补受控零种/99% 停滞，T14 已补开放许可短片完成→扫描→播放器启动与外部移动观察；T07 已补长等待后强杀续传对照、开放许可整文件续传完成与重复添加同种子去重；T08 已补按域阻断/恢复的 Nyaa 检索、BT 独立于系统代理完成开放许可下载、无效 BT 代理守卫与严格暂停跨代理变化/重启不自动起传及手动恢复）。覆盖/未覆盖/外部条件清单与 Release、审查、缺陷索引已汇总于 [REQ-052 验收汇总与索引](.team/requirements.md)（本机可执行部分已执行；pc-a 第二设备结果已回收；T09 成功 15 分钟间隔与 T10/T11/T15 其余项、pc-a 补测回执与外部条件逐项列明，REQ-052 已收尾并移出队列（索引与外部条件/可选后续保留；PR #105 已按用户 2026-12-31 指示关闭未合并，不再作为收尾前置；当前队列 `[REQ-054, REQ-058]`，REQ-054 暂不继续、分支保留））；完整极端矩阵、真实播放器、整集下载、可选组件安装/卸载和 pc-a 补测缺口（F2/F5/F3 其余/F4 其余/E 余项）仍待补测/验证；已记录三项待修复观察（手动单集磁链列表“集数”显示 01（pc-a 独立复现）、第二季绝对集号 13–24 标为第 1 季、四位集号单集被误列入“合集”），详见 [REQ-052 台账](.team/requirements.md)。
- 安装器会保留已有数据；详细操作见 [使用说明](MikanDesk/使用说明.txt)。

## 主要功能

- **新番表**：默认读取 yuc.wiki 排期，支持 Bangumi 搜索、季度缓存和键盘操作。
- **资源站**：按资料、种子（动画和字幕）、综合、其他分组。点击站名只会在浏览器打开主页，列表不决定直连追番的检索来源。
- **直连追番**：无需账号自动检索并下载最新集；来源包括 Nyaa、动漫花园、AnimeGarden、末日动漫、爱恋动漫和 Bangumi.moe 等。
- **下载管理**：内置 qBittorrent，支持下载计划、按组排队、并发与限速、自动换源和边下边看。
- **我的番剧**：季度 / 星期筛选、批量管理、本地视频扫描和双语升级。
- **播放与字幕**：支持 PotPlayer、VLC 或系统默认播放器；可检索外挂字幕并在本机核对时间轴（Silero VAD 不联网、不上传音频）。
- **蜜柑扩展**：可选开启，绑定蜜柑排期或个人 RSS（默认关闭）。
- **桌面体验**：深浅主题、悬浮窗、托盘、开机自启和单实例运行。

完整操作细节以 [使用说明](MikanDesk/使用说明.txt) 为准。

## 环境要求

| 用途 | 需要 |
| --- | --- |
| 构建 / 运行 | Windows 10/11 x64、.NET 10 SDK、Git |
| 仓库脚本 | PowerShell 7（`pwsh`） |
| 下载功能 | 内置 qBittorrent 5.3.1（放在程序目录的 `qb\` 下） |
| 播放功能 | PotPlayer 或 VLC；系统默认播放器可作普通回退 |
| 打包安装器（可选） | 7-Zip 及若干第三方官方安装包，见下文 |

项目目标框架为 `net10.0-windows`，不能在 Linux 或 macOS 上原生运行。

## 本地开发

```powershell
git clone https://github.com/KagaMiku39/miku-bangumi.git
cd miku-bangumi

# 构建主程序
dotnet build MikanDesk/MikanDesk.csproj -c Release

# 构建并运行桌面测试
dotnet build Tests/Desktop/DesktopTests.csproj -c Release
dotnet run --project Tests/Desktop/DesktopTests.csproj -c Release --no-build
```

测试说明：

- `Tests/Desktop` 包含目录联接（junction）和超长路径用例。若临时目录路径较长或未启用 Windows 长路径支持，可能在 `test can make the media folder itself a junction` 处中止；可把 `TEMP` / `TMP` 指向较短目录（如 `C:\MikuTmp`）或启用 `LongPathsEnabled` 后重跑。`Tests/Recycling` 的符号链接用例还需要管理员终端或 Windows 开发者模式。这类失败属于测试环境要求。
- 其它测试工程在 `Tests/` 下，可按需单独运行，例如：
  ```powershell
  dotnet run --project Tests/Downloader/DownloaderTests.csproj -c Release
  dotnet run --project Tests/Streaming/StreamingTests.csproj -c Release
  ```
  其余还包括 `Feed`、`SwitchRecovery`、`LoginShortcut`、`SiteGate`、`TorrentGuard`、`YucCalendar`、`PublicRssCache`、`Recycling` 等。
- `Tests/SeasonAudit` 是 Node.js 审计脚本，需要另装 Node.js。

## 运行主程序

主程序启动时会检查程序目录下的内置 qBittorrent 引擎（`qb\qbittorrent.exe`），并初始化 `qb\profile\...\qBittorrent.ini` 和 `qb.key`。缺少引擎时不会进入主界面，所以直接 `dotnet run` 不能完成首次启动。

内置 qBittorrent 不自动更新，随米库版本升级。米库仅在内置引擎关闭时为它禁用自动检查，不影响独立安装的 qBittorrent。手动检查仍可能显示提示，打开下载页不会升级内置引擎。

推荐的本地运行方式：

```powershell
dotnet publish MikanDesk/MikanDesk.csproj -c Release -o .\out
pwsh -NoProfile -File .\Installer\Prepare-Engine.ps1 -PublishDir .\out -SevenZip 'C:\Program Files\7-Zip\7z.exe'
.\out\MikuBangumi.exe
```

`Prepare-Engine.ps1` 会下载并校验 qBittorrent 5.3.1 官方安装包，再提取 `qb\qbittorrent.exe`、`qt.conf` 和中文翻译。注意：

- 需要 `7z.exe`，请传入实际路径，或确保它在 `PATH` 中。
- 脚本会校验固定的 SHA-256。**如果上游下载页返回 HTML、文件被移除或版本不符，脚本会报 digest mismatch**。这时可以先在浏览器打开 [qBittorrent 5.3.1 下载页](https://sourceforge.net/projects/qbittorrent/files/qbittorrent-win32/qbittorrent-5.3.1/qbittorrent_5.3.1_x64_setup.exe/download) 手动下载安装包，再用脚本的校验入口：
  ```powershell
  pwsh -NoProfile -File .\Installer\Prepare-Engine.ps1 -PublishDir .\out -SevenZip 'C:\Program Files\7-Zip\7z.exe' -VerifiedArchive .\qbittorrent_5.3.1_x64_setup.exe
  ```
  如果仍然拿不到匹配版本，也可以手动准备相同版本的文件：把 `qbittorrent.exe`、`qt.conf` 放入 `out\qb\`，把 `qtbase_zh_CN.qm` 放入 `out\qb\translations\`，并保留 qBittorrent 的 `COPYING` 和 `SOURCE.txt`。第三方组件许可见 [Installer/Notices](Installer/Notices/)。
- 首次启动时应用会询问下载目录并初始化 qB 配置；下载目录的末级名称需为 `Anime`。

## 打包 Windows 安装器（可选）

`Installer/` 是项目自带的安装器源码，普通开发和运行主程序不需要它。构建完整安装包还需要：

1. 一个主程序发布目录（建议自包含发布，否则目标机器需要另装 .NET 10 运行时）。
2. 用 `Prepare-Engine.ps1` 准备好的 `qb\` 引擎目录。
3. 放在发布目录中的第三方官方安装包：`PotPlayerSetup64.exe`、`vlc-win64.exe`、`ThunderSetup.exe`、`BitCometSetup.exe`。其中部分组件有固定哈希校验，以 [Build-Installer.ps1](Installer/Build-Installer.ps1) 为准。

这些第三方安装包不在仓库中；请自行从官方渠道获取并遵守各自的再分发许可。准备好后运行：

```powershell
pwsh -NoProfile -File .\Installer\Build-Installer.ps1 -PublishDir .\out -OutputPath .\dist\Setup.exe
```

GitHub Releases 中的安装包由上述流程构建。构建涉及第三方组件的版本、哈希和再分发许可，正式发布前仍需维护者在干净 Windows 环境复核，并单独确认组件许可。

## 项目结构

| 路径 | 内容 |
| --- | --- |
| `MikanDesk/` | 主程序源码（WinForms，C#） |
| `Tests/` | 各模块的独立控制台测试工程 |
| `Installer/` | 安装器、卸载器、引擎准备与打包脚本 |
| `Tools/SubtitleTiming/` | 字幕时间轴辅助工具 |
| `MikanDesk/使用说明.txt` | 面向用户的完整功能说明 |
| `AGENTS.md`、`.team/` | 维护者使用的单写者开发流程、审查与需求记录；可按需参考，不影响普通构建 |

## 参与开发

- 本仓库按**单写者、单线程**节奏维护：同一时间只安排一位开发者修改代码。多人想参与时，请先协调先后顺序，避免同时修改同一分支或工作副本。
- 从最新的 `main` 拉分支开发，完成后提交 PR；请在 PR 中写明改动、测试命令与结果、已知限制。
- 不要提交访问令牌、RSS 链接、Cookie、真实用户数据、下载的媒体、日志、`bin/`、`obj/` 或本机发布产物。
- 更完整的约定见 [CONTRIBUTING.md](CONTRIBUTING.md)。使用 AI 辅助开发时，可先读 [AGENTS.md](AGENTS.md) 了解维护者现有的审查与交接流程。

## 许可证

项目代码与文档采用 MIT License，见 [LICENSE](LICENSE)。第三方组件（如 qBittorrent、.NET、NAudio、ONNX Runtime、Silero 等）及插图、字幕来源不适用 MIT，遵循各自许可；相关声明见 `MikanDesk/Speech/*.txt`、[Installer/Notices](Installer/Notices/) 和 [使用说明](MikanDesk/使用说明.txt)。
