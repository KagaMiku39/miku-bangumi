# REQ-041 选型与隔离原型验证：远端发布与保留数据更新

> 2026-12-29 所有者已将源码仓库设为公开；下文关于“源码仓库保持私有”的表述是当时的研究假设，已不适用。远端更新尚未发布，客户端仍不应携带仓库令牌。

2026-12-29 · pc-b / DSH · 关联 [REQ-041](../../requirements.md) 与[远端更新设计](remote-updates.md)。

**状态**：调研与三路线选型完成；隔离原型与测试通过；**未接入产品、未构建安装包、未发布、未部署、未访问真实用户数据或真实下载网络**。首次在线升级仍待用户确认签名主体、发布源托管、组件包获取/许可与实机验证范围后实施。

## 1. 结论

- **首版路线：B「主程序整包与引擎、可选组件分发分离」**。普通版本只下发主程序单包（实测约 60.93 MB，8 个文件），引擎与 4 个可选组件不重复传输；同一签名清单用 qB 引擎版本/摘要和最低兼容版本锚定安装基线，缺件或摘要不符时**拒绝混装、停止更新**；现有完整 Wizard 对回执不符或回执外文件会拒绝覆盖，通常需先卸载后用完整安装包重装，或等待适配恢复入口（见 §6/§7）。
- **完整 Wizard（路线 A）只作候选与兼容/恢复基线**：首装、引擎或可选组件变更、离线安装、旧版无版本记录等仍以完整 Wizard 为基线；但现有 Wizard **不会覆盖回执不符的文件**，回执异常或部分替换的安装需先卸载后用完整安装包重装（或适配恢复入口）——本项不把当前不存在的自动修复当作已有兜底。不作为常态更新通道（未压缩成员合计仅内置 qB 就已约 108.55 MB，尚未实际构建，实际包更大）。
- **成熟框架差分（路线 C）首版不采用**：Velopack 1.2.161（MIT）的 Windows 更新整目录替换 `current`、Setup 无组件向导，且 2026 年出现旧版备份被删（#1086，已关闭）、0 字节启动器（#1209，仍开放）、进程占用（#1187，仍开放）、杀软误报（#1201，已关闭）、断线即回退全量（#1102，仍开放）等故障（关闭/修复状态以 GitHub 为准）；其 Zstd 独立 delta 虽不走 HTTP Range，但首版无迁移基础，收益未实测。仅在 B 的主程序子集上作为后续候选。
- **首版不做增量/分块**：先全量主程序单包。是否增量待真实发布频次、包体变化与 N→N+1/N→N+3 分布测出后再评估；无论何种方案，失败必须可回退全量且不得在计量网络未经同意转大包。
- **信任边界**：应用层签名清单（内置信任根、keyId 轮换、有效期、单调发布序号/防降级、产品/通道/平台、最低版本、包大小与 SHA-256、引擎摘要）**加** Windows Authenticode 发布者验证。清单校验使用系统/BCL 成熟密码学原语（原型的 RSA PKCS#1 v1.5 + SHA-256；正式密钥建议 RSA-3072 或成熟库提供的 Ed25519/ECDSA），不自行发明密码算法；发布者验证需要先确定签名证书/主体。
- **发布源不要求用户自建服务器**：源码仓库保持私有；私有 GitHub Releases 资产需带仓库读取权限的令牌，客户端不得携带。候选为公开只读 releases 仓库或对象存储/CDN（Cloudflare R2、S3、Azure Blob）。详见 §1.3。
- **待用户确认**：签名主体与证书/托管签名、发布源与托管账户、4 个可选组件安装包与 qB 5.3.1 归档的获取/再分发许可、首版打包与隔离实机升级验证范围。在这些确认前不构建安装包、不实网测试、不发布。

## 2. 调研（2026-12-29，公开网页/GitHub/官方文档）

### 2.1 候选框架与机制

| 候选 | 维护状态与许可 | 与米库的匹配/缺口 | 结论 |
| --- | --- | --- | --- |
| [Velopack](https://github.com/velopack/velopack) | 最新稳定 `1.2.161`（2026-09-29），`1.3.39` 预发布；MIT；截至 2026-12-28 活跃。`1.2.158` 被 NuGet 标记严重缺陷。 | .NET 8/9/10 兼容；Zstd 独立 delta + 全量回退（非 HTTP Range）；签名集成；但 Windows Setup 无向导，`current` 整目录替换，数据/日志必须外置，安装/卸载会动整个 `{packId}`；未核实 feed 有独立公钥签名。 | 不作为首版整包切换；可作 B 的主程序子集候选。**不采用**。 |
| [NetSparkleUpdater](https://github.com/NetSparkleUpdater/NetSparkle) | 稳定 `3.1.0`（2026-05-05，含 .NET 10 兼容）；MIT；仓库近期活跃。 | Ed25519 校验 appcast 与下载文件，`SecurityMode.Strict`；无内建 delta；负责检查/下载/启动外部安装器；数据保留由安装器决定。 | 检查/下载层的可用候选；但清单还需承载引擎/组件锚定、最低版本与防降级，首版原型先验证独立清单与安装事务。 |
| [AutoUpdater.NET](https://github.com/ravibpatel/AutoUpdater.NET) | 稳定 `1.10.1`（2026-12-25）；MIT；活跃。 | 可选 ECDSA P-384 AppCast 签名；README 明示签名无过期/防降级；须 ≥1.10.1（PR #758 修复 zip 路径穿越、可执行文件越界、弱哈希等安全缺陷）。 | 签名模型弱于 NetSparkle，需自补防降级/过期；**首版不采用**。 |
| [Squirrel.Windows](https://github.com/Squirrel/Squirrel.Windows) / Clowd.Squirrel | 2.0.1（2020-09-27），最后 push 2024-07-24，423 open issues；Clowd.Squirrel 已归档。 | 历史故障多、维护停滞；版本目录切换与快捷方式问题。 | **淘汰**。 |
| [MSIX / App Installer](https://learn.microsoft.com/en-us/windows/msix/app-installer/auto-update-and-repair--overview) | 平台能力（Windows 10 2004+/11）；无独立许可问题。 | 包身份/签名由系统校验；自定义目录、注册表、自启、4 个第三方组件与当前 WinForms 模型迁移冲突大。 | **不采用**。 |
| [WinSparkle](https://github.com/vslavik/winsparkle) | 0.9.4（2026-07-21）；MIT；活跃。 | C API，C# 需 P/Invoke；EdDSA appcast；无 .NET 原生集成。 | 不作首选。 |
| [TUF](https://theupdateframework.github.io/specification/latest/) / Notary | TUF 规范 1.0.37（2026-10-08）；官方实现列表无 .NET；Notary v1 已归档；NuGet `TUF 1.2.0` 较新但小规模，生产成熟度未核实。 | 防回滚/冻结/混搭、密钥轮换原则值得借鉴；完整 TUF 对首版过重。 | **不引入完整 TUF**；只借鉴原则。 |

### 2.2 故障案例（真实 issue / PR，摘要）

| 来源 | 症状与根因 | 对本项目的启示 |
| --- | --- | --- |
| electron-builder [#9063](https://github.com/electron-userland/electron-builder/issues/9063) + [PR #10192](https://github.com/electron-userland/electron-builder/pull/10192) | 多段 Range 差分下载约 10 秒失败后回退全量；修复 PR 定位裸 LF multipart 边界、`\r\n\r\n` 跨 chunk、成功批次后看门狗未清除。 | 若将来做 Range/差分：真实 CDN/代理/限速下测试，允许并记录全量回退。 |
| electron-builder [#10367](https://github.com/electron-userland/electron-builder/issues/10367) + [PR #10343](https://github.com/electron-userland/electron-builder/pull/10343) | 企业代理丢弃 `Range` 返回 200，单段分支把完整文件反复追加：152 MB zip 写到 1.98 GB、进度 >5000%、最终长度不符；GitHub/GCS/S3 对分段请求行为也不一致。 | 采用 Range/差分必须校验 206 与 Content-Range、限制临时文件增长和进度合理性；否则回退全量。 |
| Velopack [#1102](https://github.com/velopack/velopack/issues/1102) | delta 断线后立即回退下载大得多的全量（delta 0.3–36 MB vs 全量 127/157 MB）。 | 移动网络下差分不一定省流量；提供稍后重试/继续并记录回退原因。 |
| Velopack [#1086](https://github.com/velopack/velopack/issues/1086) | 重命名 `current` 被占用，失败清理时删掉旧版本备份，`current` 消失；1.2.161 报 5/5 复现。 | 不能依赖框架自行保留旧版本；健康确认前保留旧包/备份与修复入口。 |
| Velopack [#1209](https://github.com/velopack/velopack/issues/1209) | 解压 stub 被拒绝访问后根启动器变 0 字节，apply 仍报成功，快捷方式失效。 | “apply 成功”不等于可启动；需独立健康确认与可启动性/签名/哈希检查。 |
| Velopack [#1187](https://github.com/velopack/velopack/issues/1187)、[#64](https://github.com/velopack/velopack/issues/64) | 旧版本 hook 进程占用 `current`，备份失败；AV/文件锁导致“application is in use”。 | 退出时先优雅停止应用与内置 qB、等待子进程退出并确认；失败可延迟重试。 |
| Velopack [#1201](https://github.com/velopack/velopack/issues/1201) | 执行 stub 被 32–34/70 个引擎标记；主程序基本干净。 | 签名与误报申报是缓解不是保证；目标环境需实测。 |
| NetSparkle [#690](https://github.com/NetSparkleUpdater/NetSparkle/issues/690)、[#760](https://github.com/NetSparkleUpdater/NetSparkle/issues/760) | 杀软改动 setup 签名导致校验失败；校验失败安装包与脚本残留在 `%TEMP%`。 | 校验失败即停止、清理临时文件、提供重试/人工下载，不循环自动重试。 |
| AutoUpdater.NET [#725](https://github.com/ravibpatel/AutoUpdater.NET/issues/725)、[#738](https://github.com/ravibpatel/AutoUpdater.NET/issues/738)、[PR #758](https://github.com/ravibpatel/AutoUpdater.NET/pull/758) | 安装器启动时应用未退出/被占用；重复更新循环；旧版本 1.10.0 被报告 zip 路径穿越、可执行路径越界、校验和未覆盖文件名、弱哈希等。 | 应用自己控制退出流程；更新幂等、去重；若用外部库须锁定已修复版本并审计校验语义。 |
| Squirrel [#1664](https://github.com/Squirrel/Squirrel.Windows/issues/1664)、[#1714](https://github.com/Squirrel/Squirrel.Windows/issues/1714) | 升级后程序集版本不匹配；更新期开始菜单快捷方式消失。 | 维护停滞风险已现实化；桌面/开始菜单/自启要有更新后校验。 |

另：NetSparkle 文档的安装器启动器只等 90 秒、Velopack `WaitExitThenApplyUpdates` 60 秒后杀进程、AutoUpdater.NET 10 秒后强杀——都不能作为“保存进度并优雅停止内置 qB”的保证，退出流程必须由应用掌控。

### 2.3 发布源、签名与托管约束

- **GitHub 私有仓库的 Release 资产需要带仓库读取权限的令牌**，不能作为匿名公开 CDN（[REST release assets](https://docs.github.com/en/rest/releases/assets)、[About releases](https://docs.github.com/en/repositories/releasing-projects-on-github/about-releases)）。客户端不得携带私有仓库凭据。
- **公开只读候选**（无需自建服务器）：另建公开 releases 仓库（源码仍私有；单 release 最多 1000 资产、单文件 <2 GiB、总大小/带宽无上限，但匿名 API 60 次/小时/IP）；[Cloudflare R2](https://developers.cloudflare.com/r2/pricing/)（免费 10 GB-月、出网免费；标准存储 $0.015/GB-月，2027-01-01 起新订阅 $0.0185）；S3 / Azure Blob（[Velopack Update Sources](https://docs.velopack.io/integrating/update-sources) 把它列为静态源示例，[Azure Blob 价格](https://azure.microsoft.com/en-us/pricing/details/storage/blobs/)）。[GitHub Pages](https://docs.github.com/en/pages/getting-started-with-github-pages/github-pages-limits) 站点 ≤1 GB、带宽软限制 100 GB/月且不建议作为大文件主分发。
- **Authenticode 现状**（[Code signing options](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options)、[SmartScreen reputation](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation)、[Artifact Signing quickstart](https://learn.microsoft.com/en-us/azure/artifact-signing/quickstart)）：无签名会有 SmartScreen 强警告；自签名只适用于开发/受管环境；OV 约 $150–300/年；EV $400+/年且 **2024 年起不再即时绕过 SmartScreen**；Azure Artifact Signing Basic 约 $9.99/月（含 5,000 次签名/月），但 Public Trust 个人仅美/加、组织名单不含中国大陆。证书需保留时间戳（`/td sha256 /tr ...`）。
- **无证书时**：应用层签名清单能保证后续更新包来源/完整性可验证，但**不能等价于 Authenticode 发布者验证**，也无法消除首装/安装器的 SmartScreen 拦截；不能在台账/PR 中宣称“已实现发布者验证”。Windows 验证应使用 WinVerifyTrust/系统 API 并核对发布者主体（待证书确定）。
- **不引入完整 TUF/Notary**；采用最小签名清单，借鉴其单调序号、过期、密钥轮换/撤销、哈希绑定原则；不宣称已实现 TUF。

## 3. 实际包体与成本对照（本机 2026-12-29 实测）

测量对象：当前 `main` `086a1fe` 的 Release 压缩单文件构建（`dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false`），输出在本机临时目录，未安装/未部署。已部署的 `0.4.12+a477b14` exe 为 60,065,872 B，与本次压缩构建量级一致。

| 项目 | 实测值 | 说明 |
| --- | --- | --- |
| 主程序 exe（压缩单文件） | 60,097,010 B（57.31 MiB） | `MikuBangumi.exe`，ProductVersion `0.4.12+086a1fe…` |
| 主程序 8 个文件合计 | **60,925,561 B（58.10 MiB）** | exe + 使用说明 + 4 张 miku 图 + miku-tray.ico（来自发布目录）+ Uninstall.ps1（来自 Installer） |
| 未压缩单文件发布 | 135,101,981 B（128.84 MiB；exe 134,285,120 B） | 说明必须在发布流水线启用压缩；否则流量接近翻倍 |
| 内置 qB 5.3.1 的 5 个固定文件 | 47,622,476 B（45.42 MiB） | `qbittorrent.exe` 47,352,832 + `qt.conf` 84 + `qtbase_zh_CN.qm` 147,222 + `COPYING` 36,116 + `SOURCE.txt` 86,222（已部署程序目录，仅量大小） |
| 完整 Wizard 未压缩成员合计下界 | **108,548,037 B（103.52 MiB）** | 主程序 8 文件 + 内置 qB 5 文件，**未压缩成员合计，尚未实际构建 Setup**；Build-Installer 以 Optimal 压缩生成 payload.zip，另含 Setup 自身与 4 个本机不存在、未下载、未测量的可选组件安装包，实际总包只会更大 |
| 主程序单包相对该成员合计节省 | **43.9%**（约 45.42 MiB/次） | 相对未压缩成员合计的比例；若计入 4 个组件安装包与 Setup 自身/压缩开销，实际节省只会更大（待实测） |
| 主程序更新临时磁盘峰值（算术估算） | 约 183 MB | 包缓存 60.93 + 已安装旧主程序 60.93 + 暂存新主程序 60.93（`new` 暂存或备份替换同一量级）；**未实测**；备份在健康确认前保留 |
| 完整 Wizard 更新临时磁盘峰值（算术估算） | ≥约 278 MB | 完整包 ≥108.55 + 解压暂存 ≥108.55 + 旧主程序备份 60.93；另加可选组件。**未实测** |
| 退出至可用耗时 / 失败重试字节 / 真实回退结果 | **未实测** | 原型仅合成小文件；需在获准打包/隔离实机中记录；不凭估算宣称耗时 |

已部署 `0.4.12` 的 8 个主程序文件实际合计 60,890,605 B；内置 qB 目录（含翻译等 132 文件）57,434,417 B，均为只读大小测量。

## 4. 三条路线对照与淘汰理由

| 维度 | A 完整 Wizard | B 主程序单包 + 组件锚定（选中） | C 成熟框架差分（Velopack 等） |
| --- | --- | --- | --- |
| 常态流量 | 最差：每次含 qB（≥45.42 MiB）与 4 个可选组件安装包（未测）；未压缩成员合计下界 103.52 MiB（实际包更大） | **最优**：约 58.10 MiB/次（实测包体），仅主程序 8 文件 | 若迁移成功可更小（delta），但首版无基础包、断线/代理/迁移失败可能转全量；收益未测 |
| 停机/退出 | 需退出应用后运行 Setup；运行中检测/等待；可选组件交互 | 退出应用后替换 8 个文件；qB 不需要停止或重装，可选组件不触碰；耗时尚待实测 | 框架 apply-on-exit，Windows 整目录替换；60 秒强杀策略与内置 qB 不匹配；仍有 2026 年 apply 故障 |
| 数据安全 | 成熟（22 事务；保留数据、跳过已有 qB） | 复用 receipt 所有权与回执；原型验证只替换 app 文件、保留 qB/用户数据/媒体/快捷方式；需要新增版本记录与信任根 | 数据必须移出 `current`；本项目 `state.json`/`library.path`/`direct-*`/qB profile 等混在安装目录，迁移风险高；#1086/#1209 有丢旧版/坏启动器案例 |
| 失败恢复 | 现有事务回滚；缺跨进程健康确认 | 原型验证两阶段事务、保留备份、显式 confirm/rollback、崩溃后可重试、失败版本暂停；健康确认接入待实现 | 框架自带回退但近期故障显示 apply 可能“报成功却不可启动”或丢旧备份；仍需应用层健康确认/修复入口 |
| 维护代价 | 低（现状）；但需补清单/下载/退出/H健康确认；流量成本持续 | 中：新增签名清单、app-only 事务、版本记录、恢复入口、客户端状态机；原型已覆盖事务/清单核心 | 高：引入框架/依赖/许可声明、迁移现有安装、处理框架与 qB 生命周期、跟随升级；首版不划算 |
| 结论 | 保留为**基线/兼容**；现有 Wizard 不修复回执不符/部分替换，需先卸载重装或适配恢复入口；不作常态更新 | **首版采用**，全量、无增量 | **首版不采用**；仅作 B 的主程序子集后续候选 |

**首版不做增量的理由**：现有安装不是 Velopack 安装，首次迁移没有本地基础包只能全量；真实 delta 收益取决于包体构成/更新频次/跨版本分布，本次未测；electron-builder 的 Range 事故与 Velopack 的 delta/回退/占用故障说明首版引入差分失败模式与维护成本不划算。先测全量主程序包的真实字段与用户跨版本分布，再决定是否增量。

## 5. 首版协议与数据边界（设计；未接入产品）

### 5.1 归属与安全

- **只分配主程序 8 个文件**：`MikuBangumi.exe`、`使用说明.txt`、`miku.jpg`、`miku-float.jpg`、`miku-ball.jpg`、`miku-mini.jpg`、`miku-tray.ico`、`Uninstall.ps1`。新增程序资源须同步更新打包/安装清单与测试。
- **永不随主程序更新替换**：`state.json`、`direct-subs`/`direct-plan` 等任务与订阅数据、`library.path`、`personal.bin` 凭据、媒体/字幕、`qb/`（引擎、翻译、qB 配置、种子、续传/下载进度）、可选组件、日志/缓存。
- **安装目录新增的更新元数据**（不含用户内容）：`.miku-owned-v1`（现有回执）、`.miku-release-v1`（已安装版本/序号/通道与失败标记）、`.miku-update-v1`（两阶段事务日志）、`Backup-*`（健康确认前保留的旧主程序与回执/版本记录备份，确认后删除）。更新缓存与下载包放在安装目录与媒体库之外（建议 `%LOCALAPPDATA%\MikuBangumiUpdate`，待实现确认）。
- **旧版到首版**：现有安装没有版本记录/信任根；首版由一次完整 Wizard 安装写入版本记录（`.miku-release-v1`）并固化信任根，之后才由应用发现主程序更新。旧式安装/无回执/缺少引擎锚定/版本记录缺失时，主程序更新拒绝。回执不符或部分替换状态**不能靠重跑现有完整 Wizard 直接修复**（`Maintenance.cs:129-130` 拒绝覆盖回执不符文件；`Uninstall.ps1` 只删哈希匹配回执的文件），需先卸载后用完整安装包重装，或产品化时适配恢复入口。
- **不向客户端分发私有仓库凭据**；客户端不执行远端脚本或任意参数。

### 5.2 签名清单（原型格式 `miku-app-update-v1`，为隔离验证草案）

UTF-8 无 BOM、LF；最后一行 `signature=<Base64>`，签名覆盖其前全部字节（避免 JSON 规范化歧义）。字段：`product`、`channel`、`platform`、`version`、`sequence`（单调递增发布序号）、`min_version`、`issued`、`expires`、`key`（keyId）、`engine=<相对路径>|<版本>|<SHA-256>`、每个 `app_file=<名称>|<字节数>|<SHA-256>`。`engine` 锚定随安装目录分发的内置 qB 引擎（版本/摘要）；4 个可选组件（PotPlayer/VLC/迅雷/比特彗星）由各自官方安装器独立管理，主程序单包既不更新也不触碰它们，首版清单不声明对其的校验（若后续要约束外部组件版本，须先有可靠的检测方式并在清单中声明兼容范围，不能伪称已验证）。原型约束：产品 `MikuBangumi`、通道 `stable`、平台 `win-x64`、引擎路径仅 `qb/qbittorrent.exe`、主程序文件集合必须恰为当前 8 个；未知/重复/缺失字段、CRLF、BOM、过期/未生效、降级/重复序号、版本未递增、`min_version` 高于当前、包成员缺失/多余/大小或摘要不符、已安装文件与回执不符、引擎摘要/所有权不符、快捷方式不符均拒绝；**接受前不做任何写入**。正式格式/算法在实现阶段与签名方案一并冻结（原型验签用 BCL RSA PKCS#1 v1.5/SHA-256，测试密钥 2048 位；正式建议 RSA-3072 或成熟库 Ed25519/ECDSA；不宣称最终算法）。

### 5.3 两阶段事务（原型已验证）

1. `Apply`：校验清单/包/已安装回执与引擎/快捷方式 → 创建 `Backup-*` → 写日志 `applying` → 按“除 exe 外主文件再 exe”顺序暂存到 `Backup-*/new` 并逐个校验哈希、`File.Replace` 替换（旧文件进备份）；**每个文件替换后先登记 undo，再做替换后哈希校验/测试钩子**（校验或钩子抛错也能回滚当前文件）→ 写新回执、新版本记录（保留通道/版本/序号，清空旧失败标记）→ 刷新注册信息（正式实现为 HKCU 卸载项 DisplayVersion 等，原型注入回调）→ 日志转 `pending` → 复核快捷方式未被并发改动。任一步失败：撤销已替换文件、恢复回执/版本记录、刷新注册；**仅当撤销与注册刷新全部成功后才删备份/日志**，否则保留备份与日志并明确报错，重试 `Rollback` 可恢复；回滚清理阶段注册刷新失败同样保留现场，重试 Rollback 会先刷新注册再清理（均已测）。
2. `Confirm`：首次启动健康确认后调用；校验版本记录与已安装文件仍匹配回执 → 删除备份与日志；幂等。若备份已丢失但健康版本校验通过，仍可接受该版本并清理日志（仅 `Rollback` 必须要有备份）。
3. `Rollback`：健康失败/启动失败/人工回退时调用；从备份恢复旧文件、旧回执、旧版本记录（复制后校验，保留备份直到全部成功，可重试）→ 写 `failed_version`/`failed_sequence` → 刷新注册 → 清理备份/日志。幂等；备份缺失且当前已是目标序号时**明确失败并保留日志**，不静默丢旧版。
4. **失败版本自动暂停**：`failed_sequence` 存在时，`sequence <= failed_sequence` 的更新在自动模式下被拒绝；用户可显式手动重试（`allowRetryFailed` 可绕过 `failed_sequence` 暂停，仍要求序号高于已安装值；已达或更低序号一律拒绝）；文件或回执异常时先卸载后用完整安装包重装；更新的、更高的序号仍可提供。成功确认后清除失败标记。
5. **崩溃恢复**：日志存在即视为有未完成事务；`applying`/`pending` 均可走 Rollback；`pending` 只能 Confirm 或 Rollback。正式实现的独立恢复入口（适配后的 Wizard 恢复模式或小型恢复器）需在下次启动/失败计数后调用，且不在应用未退出时触碰安装目录；它还必须先补齐对 `.miku-release-v1`/`.miku-update-v1`/`Backup-*` 及回执不符/部分替换状态的处理（现有 Wizard 不支持直接修复）。

### 5.4 客户端流程（设计；未实现）

检查（手动或低频后台、失败退避、不阻塞启动/追番）→ 显示当前/目标版本、主包大小、变更、重启影响 → “下载更新 / 退出时更新 / 稍后” → 下载到安装目录与媒体库之外并校验（大小上限、SHA-256、重定向仅 HTTPS 受信主机、无 Range 依赖；首版不从计量网络自动拉大包、不借检索代理与视频争带宽；计量判断沿用 REQ-023）→ 选择“稍后”保留完整已校验包以复用；选择“退出时更新”记录意图 → 用户真正退出时：先停止新派单/保存状态/等待写入，**优雅停止内置 qB 并等待进程退出**（主程序更新本不需替换引擎，但必须确保没有进程占用安装目录；若引擎正在运行是否继续由实现时按锁/占用实测决定），确认应用退出后由独立更新器（完整 Wizard 的 app-only 模式或小型更新器）启动 → 新版本首次启动做健康检查（订阅可读、任务/引擎可用、快捷方式与自启仍指向同一安装、无重复进程），通过后 `Confirm`；失败/超时/崩溃由恢复入口 `Rollback` 并记录；**不自动重试同一失败版本**。托盘关闭与真正退出分开；UAC 若需要（per-user 安装通常不需要）必须在应用仍可见时提前提示。

## 6. 已完成的隔离原型与验证

原型位于 `Tests/Installer/`，**只编译进隔离测试二进制，不进入 `Setup.exe`/`Sandbox.exe` 或产品**；生产安装器 `Setup.cs`/`Maintenance.cs`/`Wizard.cs`/`Build-Installer.ps1` 未改。

- `Tests/Installer/AppUpdatePrototype.cs`：清单验签与策略、release 状态/日志读写、app-only 两阶段事务、Confirm/Rollback、失败版本暂停；复用 `Setup` 的 `Files`/`Owned`/`MatchesShortcut`/`Hash` 等内部不变量（同一 partial class）。
- `Tests/Installer/AppUpdateTests.cs`：测试密钥（RSA 2048）、合成文件、私有临时目录、注入时钟与注册回调；**无网络、无真实注册表写入、无安装副本、无用户数据**。
- `Tests/Installer/Isolated.ps1`：仅把上述两个文件加入测试二进制编译；`Sandbox.exe` 与生产安装器编译不变。`Tests/Installer/TransactionTests.cs` 的 runner 追加调用 `Setup.AppUpdateTests.Run`。

验证（本机，临时目录 `Tests/Installer/obj/transaction-*`，运行后清理）：

| 套件 | 基线（086a1fe） | REQ-041 后 | 说明 |
| --- | --- | --- | --- |
| MikanDesk / Tests/Desktop Release 构建 | 0 警告 0 错误 | 未改产品代码 | 基线日志 `req041-baseline-build.log`、`req041-baseline-desktop-build.log`；最终 head `89e18f2` 重跑 `req041-final-build.log`（0/0） |
| Tests/Desktop（真实 WinForms 等） | **1496** 通过 | 未改产品代码（基线沿用） | `req041-baseline-desktop.log`；最终 `req041-final-desktop.log`（1496） |
| Tests/Installer/Isolated.ps1 现有事务 | **22** 通过 + 卸载媒体/自启/版本一致性检查 | 22 + 126 = **148** 项通过 + 同上检查 | `req041-baseline-installer.log`（基线 22）、`req041-proto-isolated.log` / `req041-final-installer.log`（最终 148）。既有 22 项未改行为 |

**新增 126 项断言覆盖**：
- 正常：仅替换 8 个主程序文件；qB 二进制、qB profile、引擎回执 5 项、state/library/media、桌面与登录快捷方式字节不变且仍有效；保留备份；登记/版本记录推进；Confirm 清备份/日志且幂等；二次更新与轮换密钥（release-b）成功。
- 回滚与策略：健康失败 Rollback 恢复全部旧字节/回执/版本/注册，记录失败版本；失败版本自动暂停、显式手动重试（`allowRetryFailed`）；已达或更低序号一律拒绝；更高序号放行；确认后清失败标记。
- 清单拒绝：篡改载荷、非受信密钥、错误签名者、未知 keyId、过期、尚未生效、错产品/通道/平台、重复/降级序号、版本未递增、低于最低兼容版本、缺 key、未知字段、缺 app 文件、CRLF、BOM、无签名、**重复字段/重复 engine/重复 app_file、缺必需字段/product/engine**、包内文件大小相同但哈希被改、多余文件、引擎摘要冲突、引擎路径越界、已安装文件被改、缺版本记录/回执/引擎、包在安装目录内、外部快捷方式占用、**损坏的事务日志**。
- 失败恢复：替换中途文件被锁（先前已替换文件全部恢复、回执/版本/注册复原、无日志/备份、引擎与用户数据不变、解锁后可重试）；**替换后校验/钩子抛错时当前文件也回滚**；注册回调失败回滚；**回滚撤销本身因文件被锁而失败时保留备份与日志并明确报错，解锁后重试 Rollback 恢复全部旧文件/版本记录并记录失败版本**；**回滚清理阶段注册刷新失败时保留备份/日志，重试 Rollback 先刷新注册再清理**；备份缺失时 Rollback 明确失败并保留日志、而校验通过的版本仍可 Confirm；确认前篡改新文件被拒且仍可 Rollback。
- 快捷方式边界：缺失桌面快捷方式不被自动创建；匹配的登录启动项字节保留且仍仅带 `--tray`。

**原型未验证/限制**（不得当作已实现）：
- 未接入应用/UI/网络/真实发布源；没有客户端发现、下载、断点/重试、计量网络、退出编排、首次启动健康确认与自动回退的代码；`Confirm/Rollback` 的调用者/恢复入口未实现。
- 使用测试 RSA 2048 密钥与合成文本夹具；未用真实 60 MB 单文件包、真实签名/时间戳证书、WinVerifyTrust/发布者校验；未测 UAC、杀软/SmartScreen、文件占用（真实 qB）、断电、磁盘满、跨卷、自定义安装目录、登录自启重写、注册表真实写入与回读、旧版到首版首升级。
- 原型清单格式未包含 delta/分块；固定 8 文件集合，新增程序资源需扩展；产品版本与发布序号由 `.miku-release-v1` 记录（正式实现应由打包流水线生成并校验）；未测真实升级耗时/重试字节/回退结果；`Uninstall.ps1` 尚未适配 `.miku-release-v1`/`.miku-update-v1`/`Backup-*` 清理与未完成事务处理，正式实现需同步更新卸载器并测试（避免卸载后遗留更新元数据）。
- **现有完整 Wizard 不能直接修复回执不符/部分替换的安装**：`Maintenance.cs:129-130` 对回执不符文件拒绝覆盖，`Uninstall.ps1` 只删哈希匹配回执的文件；需先卸载后用完整安装包重装，或产品化时适配恢复入口。原型错误提示已按此改写（不再把完整 Wizard 当已可用的直接修复兜底）。边界例外：若回执不符的恰好是 `Uninstall.ps1`，卸载器只删匹配回执文件且不删自身，重跑完整 Wizard 仍会拒绝覆盖该文件，需手动删除该文件或适配恢复入口。
- 未验证 Velopack/NetSparkle/AutoUpdater.NET 的实际集成；本次仅研究其源码/文档/issue。未做完整 TUF。

## 7. 上线前待用户确认与下一步

1. **签名主体与方案**：选择证书/托管签名（如中国大陆个人 OV + 硬件令牌/云 HSM，或符合地区条件的组织 Artifact Signing），确定发布者主体、时间戳、密钥保管与轮换/撤回流程；在此之前无法满足“验证发布者”，不得上线或宣称已支持。
2. **发布源/托管**：选择公开只读 releases 仓库、Cloudflare R2 或 S3/Azure Blob，确认账户、费用与不可变策略；确保客户端不持有私有仓库令牌。
3. **打包输入**：获取并核对 4 个可选组件安装包与 qB 5.3.1 归档，确认再分发许可/第三方声明；构建一次完整 Wizard 与 app-only 主包，记录实际 Setup/主包大小、校验和、首次升级/回滚证据。当前 `Build-Installer.ps1`/`Prepare-Engine.ps1` 未运行，仓库无发布目录。
4. **实机/沙箱验证范围**：旧版（无版本记录）→ 支持更新首版 → 下一版（测试源）两次升级；带活动下载、qB 运行、离线、取消、删除/替换文件、磁盘满、文件占用、错误签名/旧清单、首启失败与回滚；桌面与登录自启、无重复进程；计量网络不自动转大包。需用户确认范围后执行。
5. **产品实现**：将原型提升为安装器更新模块与客户端检查/下载/状态机/UI（沿用 REQ-024/使用说明的界面与提示风格），接入恢复入口与健康确认；同步适配 `Uninstall.ps1` 清理新元数据及回执异常/部分替换的恢复处理（现有 Wizard 不修复这两类状态）；更新台账/许可/隐私说明；完成上述验证后再发布。是否采用 NetSparkle 做检查/下载可在实现阶段以本地假源对照（签名失败、过期、降级、后台退出、回滚）后决定，不预设。
6. **REQ-043**：本次未取得同一候选包/实机全流程/许可隐私/校验和/回退的新证据，仍**暂不建议外测**；详见台账 REQ-043 条目。

## 8. 来源

**框架/规范**：Velopack [仓库](https://github.com/velopack/velopack) · [1.2.161](https://github.com/velopack/velopack/releases/tag/1.2.161) · [NuGet](https://www.nuget.org/packages/Velopack/) · [Integrating](https://docs.velopack.io/integrating/overview) · [Update Sources](https://docs.velopack.io/integrating/update-sources) · [Preserving Files](https://docs.velopack.io/integrating/preserved-files) · [Delta](https://docs.velopack.io/packaging/deltas) · [Windows](https://docs.velopack.io/packaging/operating-systems/windows) · [Signing](https://docs.velopack.io/packaging/signing)；NetSparkle [仓库](https://github.com/NetSparkleUpdater/NetSparkle) · [3.1.0](https://github.com/NetSparkleUpdater/NetSparkle/releases/tag/3.1.0) · [README](https://github.com/NetSparkleUpdater/NetSparkle/blob/develop/README.md)；AutoUpdater.NET [仓库](https://github.com/ravibpatel/AutoUpdater.NET) · [v1.10.1](https://github.com/ravibpatel/AutoUpdater.NET/releases/tag/v1.10.1) · [README](https://github.com/ravibpatel/AutoUpdater.NET/blob/master/README.md)；[Squirrel.Windows](https://github.com/Squirrel/Squirrel.Windows) · [2.0.1](https://github.com/Squirrel/Squirrel.Windows/releases/tag/2.0.1) · [Clowd.Squirrel](https://github.com/clowd/Clowd.Squirrel)；[WinSparkle](https://github.com/vslavik/winsparkle) · [0.9.4](https://github.com/vslavik/winsparkle/releases/tag/v0.9.4)；[MSIX auto-update](https://learn.microsoft.com/en-us/windows/msix/app-installer/auto-update-and-repair--overview)；[TUF spec 1.0.37](https://theupdateframework.github.io/specification/latest/) · [TUF Getting started](https://theupdateframework.io/docs/getting-started/) · [NuGet TUF](https://www.nuget.org/packages/TUF/)；[Notary archived](https://github.com/notaryproject/notary)。

**故障/安全**：[electron-builder #9063](https://github.com/electron-userland/electron-builder/issues/9063) · [#10192](https://github.com/electron-userland/electron-builder/pull/10192) · [#10367](https://github.com/electron-userland/electron-builder/issues/10367) · [#10343](https://github.com/electron-userland/electron-builder/pull/10343)；[Velopack #1102](https://github.com/velopack/velopack/issues/1102) · [#1086](https://github.com/velopack/velopack/issues/1086) · [#1209](https://github.com/velopack/velopack/issues/1209) · [#1187](https://github.com/velopack/velopack/issues/1187) · [#1201](https://github.com/velopack/velopack/issues/1201) · [#64](https://github.com/velopack/velopack/issues/64) · [#1197](https://github.com/velopack/velopack/issues/1197)；[NetSparkle #690](https://github.com/NetSparkleUpdater/NetSparkle/issues/690) · [#760](https://github.com/NetSparkleUpdater/NetSparkle/issues/760)；[AutoUpdater.NET #725](https://github.com/ravibpatel/AutoUpdater.NET/issues/725) · [#738](https://github.com/ravibpatel/AutoUpdater.NET/issues/738) · [#758](https://github.com/ravibpatel/AutoUpdater.NET/pull/758)；[Squirrel #1664](https://github.com/Squirrel/Squirrel.Windows/issues/1664) · [#1714](https://github.com/Squirrel/Squirrel.Windows/issues/1714)。

**发布/签名**：[GitHub release assets](https://docs.github.com/en/rest/releases/assets) · [About releases](https://docs.github.com/en/repositories/releasing-projects-on-github/about-releases) · [GitHub Pages limits](https://docs.github.com/en/pages/getting-started-with-github-pages/github-pages-limits) · [Cloudflare R2 pricing](https://developers.cloudflare.com/r2/pricing/) · [Azure Blob pricing](https://azure.microsoft.com/en-us/pricing/details/storage/blobs/) · [Code signing options](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options) · [SmartScreen reputation](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation) · [Artifact Signing quickstart](https://learn.microsoft.com/en-us/azure/artifact-signing/quickstart) · [Artifact Signing pricing](https://azure.microsoft.com/en-us/pricing/details/artifact-signing/)。
