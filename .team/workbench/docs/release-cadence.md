# 发布节奏、版本通道与可用版本同步调研（2026-12-30）

> REQ-056 调研与建议；关联 [REQ-024](../../requirements.md)、[REQ-041](../../requirements.md)、[REQ-043](../../requirements.md)、[REQ-052](../../requirements.md) 与 [REQ-040](../../requirements.md)。本轮只调研并更新需求，不构建、不发布、不部署；不改安装器、版本号、README、队列或产品代码。
>
> **2026-12-31 用户决定（版本号）**：首个稳定版固定为 **`0.3.9`**；此前所有版本（0.3.9 测试版、`0.4.12-test.1/2` 等）均算测试版，不计入稳定版序列；原 `0.5.0` 系列建议作废。本次仅更新需求/规则文档，不改产品代码、版本号、README、队列。

## 0. 结论摘要

- 当前问题不是单次发布做得不好，而是**没有发布节奏**：`test.2` 是一次性验收发布，之后 main 继续高速合并，但“推荐安装包”仍停在旧提交；没有稳定版、没有 beta/稳定通道、没有发布触发器和发布门禁分层。
- 采用**发布列车（release train）**：默认**每周一班稳定版**，每个稳定周期之间至少一次 **beta/RC**；P0 修复 24 小时内、P1 修复 48 小时内 **hotfix**；没有用户可见变更就跳过；稳定版试行 4 周后按度量调整；容量不足时最低降为**双周稳定 + 每周 beta**，但必须记录原因，不能无限期停发。
- 把**发布门禁与“邀请外测”门禁分开**：beta/RC 是预发布、自愿试用；稳定版按稳定门禁发布；REQ-043 的“可邀请少量用户测试”仍是更严格的对外试用通知，不因发布自动满足。
- 发布门禁分层、风险驱动：beta 用构建+自动化测试+最小冒烟；稳定版用同一候选/同一资产，增加安装→启动→保留数据更新→卸载冒烟、无未解决 P0/P1、发布说明/校验值/回滚；**不要求每次发布都跑完整 REQ-052 极端矩阵**，完整矩阵用于里程碑或重大版本。
- 建立“可用版本落后度”预算：稳定版与 main 的时间差目标 ≤ 7 天、用户可见合并 PR ≤ 15 个；beta ≤ 4 天 / ≤ 8 个；超过即触发加发/提前下一班（先作为试行指标，不替代门禁）。
- 版本与资产规范：SemVer 2.0.0；`vMAJOR.MINOR.PATCH`、预发布 `-beta.N`/`-rc.N`，构建元数据带提交 SHA；tag 与资产不可变；稳定版标 latest，beta 标 pre-release；README 只指向当前推荐版本；**首个稳定版为 `0.3.9`（2026-12-31 用户决定），此前 0.3.9 测试版、0.4.12-test.N 等全部算测试版，不计入稳定版序列**；预发布可用 `0.3.9-beta.N`/`0.3.9-rc.N`；从 0.3.9 起后续版本递增，不再沿用 `0.4.12-test.N`/`0.5.0` 计划。
- 先不增加 nightly：构建整套 451 MB 安装包成本高；beta 承担最新可测版本。REQ-041 的自动更新尚未上线，用户仍需手动下载；自动更新落地后再对接通道/版本/校验。
- 试行 4 周并记录 DORA 式指标：发布频率、合并到稳定版的提前期、单班变更量、失败发布率、回滚/热修数、恢复时间、安装/升级成功与已知问题；不采集未经同意的遥测。

## 1. 当前事实与本地证据

截至 2026-12-30 21:47（Asia/Shanghai），只读核对：

| 项目 | 事实 |
|---|---|
| 最近推荐包 | `v0.4.12-test.2`（prerelease，published 2026-12-30 20:24:42 +08），构建提交 `500195a`（19:48:14 +08 的 main 合并提交） |
| 当前 main | `5f628d4`（2026-12-30 21:41:30 +08） |
| 落后规模 | `500195a..5f628d4` 共 **43 个提交**、**11 个 first-parent 合并 PR**；其中用户可见功能/修复包括 REQ-015（PR #95）、REQ-011（PR #97）、REQ-053（PR #100），其余为 REQ-052 验收证据与规则/需求文档 |
| 发布类型 | GitHub Releases 只有 3 个 prerelease（test.1、test.2、wizard-archive）；**没有稳定版**，没有 latest 稳定发布 |
| 版本号 | `MikanDesk.csproj` 仍为 `0.4.12`；包名仍用 `-test.N` |
| README | 仍推荐 `v0.4.12-test.2`，并明确写明它未包含 REQ-015、REQ-011；test.2 验收时不能把相关结果归因于该包 |
| 发布流程 | 未见仓库内固定的发布节奏、发布清单、变更分级或发布门禁；REQ-052 是一次性“可用 Wizard + 实机验收”任务；test.2 发布由用户要求触发 |
| 自动更新 | REQ-041 仅有选型/隔离原型，未接入产品；当前靠手动下载安装包 |
| 外测状态 | REQ-043 最近记录仍为“暂不建议外测”；REQ-052 仍有未完成项与待外部验证项 |

**判断：** 现有测试与验收投入很大（test.2 已做隔离安装/升级/卸载、真实片源短时下载、M4 25 张截图、极端样例等），但发布是“事件驱动的一次性任务”，没有把已验收变更持续送上可用通道。开发速度远高于发布速度时，可用版本必然越来越落后；如果继续把“完整 REQ-052 矩阵 + 完整 REQ-043 外测条件”当作每次发布的前置，发布间隔只会继续拉长。

需要区分三件事：

1. **能不能发**（build/automated tests/最小冒烟/回滚/说明）：决定 beta/stable 是否可发布；
2. **能不能稳定用**（无 P0/P1、数据/升级安全、核心路径冒烟、soak）：决定是否提升为 stable；
3. **能不能邀请外部用户试用**（REQ-043 的完整证据与通知）：更严格的对外承诺，不等于日常发布。

## 2. 外部调研

### 2.1 DORA 指标与“高频发布”的证据边界

- [DORA: software delivery performance metrics](https://dora.dev/guides/dora-metrics/) 把交付表现分为吞吐（变更提前期、部署频率、失败部署恢复时间）与不稳定度（变更失败率、部署返工率等）等指标；重点不是单看“发了多少次”，而是频率、提前期、失败率、恢复时间一起看。
- [DORA 2025 报告](https://dora.dev/research/2025/dora-report/) 的关键发现是：AI 采纳已能提升交付吞吐，但仍与交付不稳定性上升相关。即“用 AI 更快写/合并”不会自动带来稳定发布，反而更需要发布门禁、回滚和恢复能力。
- 这些是组织层面的行业研究，反映相关性和实践组合，不是“发布越频繁必然越好”的因果定律。对单人维护的桌面应用，应取“小批量、可预测、可回滚”的机制，用本项目的失败率/回滚/返工数据验证，而不是照搬大厂频率。

### 2.2 发布列车与分支模式

- [Martin Fowler: Patterns for Managing Source Code Branches — Release Train](https://martinfowler.com/articles/branching-patterns.html#release-train) 描述发布列车：团队设定**固定发布节奏**（如每两周或每六个月），功能随着时间装入列车，需要时以发布分支/热修分支维护；适合需要外部测试/稳定窗口的团队。文章同时给出 Release-Ready Mainline（发布就绪主线）等替代模式：持续交付下“每个变更都可发布”，是否发布是业务决定。
- 对本项目：无人值守/外部测试资源有限，但已有测试与独立复核，适合**固定节奏的稳定列车 + beta 候选 + 事件驱动 hotfix**；不设长期 feature freeze（冻结会把变更积压成更大批次）。
- [Feature Toggles (aka Feature Flags)](https://martinfowler.com/articles/feature-toggles.html) 区分 release toggle、experiment toggle、ops toggle 等，并说明 canary release/A-B 的渐进发布。本项目没有服务端开关/遥测，直接照搬 canary 不现实；可落地等价物是 **beta 预发布通道（自愿用户）+ 同一资产提升为 stable + 可回滚旧版本**。

### 2.3 主流项目的节奏与通道

| 项目/产品 | 现状（截至 2026-12-30 核对） | 对本项目的参考 |
|---|---|---|
| [VS Code](https://code.visualstudio.com/updates/v1_111) | 2026-03-09 的 1.111 是**首个每周 Stable** 发布；此前长期月度 | 高频稳定版可行，但需要测试/发布自动化；适合作为“每周稳定版”目标的上限参考 |
| [Chrome](https://developer.chrome.com/blog/chrome-two-week-release) | 从 2026-09-08（Chrome 153）起，稳定版和 beta 从 4 周改为**每 2 周**；Canary/Dev 不变 | 大项目也采用固定短周期，但仍保留多通道；发布节奏与通道配套 |
| [Firefox](https://blog.mozilla.org/sumo/2026/08/19/firefox-new-release-cadence-and-what-to-expect/) | 从 4 周改为**每 2 周**发布节奏；强调可预测性与更频繁更新，不一定增加功能量 | 节奏的价值是减少“攒批次”，不是强迫加功能 |
| [Rust](https://doc.rust-lang.org/book/appendix-07-nightly-rust.html) | **6 周发布列车**；Nightly → Beta → Stable 三通道；主分支开发，beta 分支测试 | 三通道是典型做法；小项目可先简化为 beta/stable 两通道 |

**结论：** 没有通用“正确频率”；产品风险、测试自动化、分发方式、支持能力决定节奏。桌面客户端有安装包、用户数据迁移和手动分发，风险高于纯 Web；但本项目已有较强隔离测试与安装/升级/实机能力，**每周稳定版 + 周期内 beta + hotfix** 是可试行目标，而不是 nightly。

### 2.4 版本号、发布说明与发布页

- [Semantic Versioning 2.0.0](https://semver.org/)：`MAJOR.MINOR.PATCH`；MAJOR 为不兼容变更、MINOR 为向后兼容的新功能、PATCH 为向后兼容修复；预发布可用 `-beta.N`/`-rc.N` 等标签，build metadata 可写提交信息。`0.y.z` 属初始开发，但本项目仍应按 MINOR/PATCH 表达变更性质，避免“所有版本都叫 0.4.12-test.N”。
- [Keep a Changelog 1.1.0](https://keepachangelog.com/en/1.1.0/)：按 Added/Changed/Deprecated/Removed/Fixed/Security 分类，面向用户写清变化，不直接倾倒 git log；未发布内容放 Unreleased。
- [Release Please](https://github.com/googleapis/release-please) 可从 Conventional Commits 自动生成 CHANGELOG、版本号和 GitHub Release。本项目当前提交信息不全是 Conventional Commits，可先人工写发布说明；若以后要自动化，再作为独立工具评估，不在本次强制引入。
- [GitHub Releases](https://docs.github.com/en/repositories/releasing-projects-on-github/managing-releases-in-a-repository)：beta/RC 用 pre-release 标记；稳定版设为 latest release；已发布资产不覆盖、不删除；失败时发布新的修复版本或明确撤回，不静默替换同一 tag。

### 2.5 发布门禁与“外测”门禁分离

- 现有 [REQ-052](../../requirements.md) 的实机矩阵很重（安装/升级/卸载、真实站点/片源、极端样例、M4 审查），适合作为里程碑验收或问题调查，不适合每次 beta 都全量跑；否则发布仍会卡住。
- 现有 [REQ-043](../../requirements.md) 是“基础版小范围试用通知”的证据门禁，不是 GitHub 发布门禁；其“暂不建议外测”不应等同于“不能发布 beta 或稳定版”。
- 稳定版应覆盖：可复现构建、关键自动化测试、核心冒烟、无未解决 P0/P1、保留数据升级、回滚、发布说明/校验值/已知问题。风险高的变更（安装器、持久化、下载/同步核心、权限/安全）需要更有针对性的回归；非核心 UI/文案不需要每次跑完整矩阵。
- DORA 2025 的“效率提升但稳定性下降”提示：发布自动化/节奏必须与测试、回滚、观测配套；不能为了追频率降低门禁。

## 3. 建议的发布政策（写入 REQ-056）

### 3.1 节奏与触发

- **稳定版列车**：默认**每周一班**，固定窗口（建议周日或周一晚 Asia/Shanghai，具体由维护者固定后在发布说明中公示）。从已合并、可发布的 main 提交切出；有用户可见变更才发，无变更跳过，不发空版。
- **beta/RC**：每个稳定周期内至少一次；在稳定窗口之前发布候选，也可在重要验收批次后立即发布。用于提前验证和缩小稳定批次；标记 pre-release，自愿用户使用。
- **hotfix**：P0 修复 24 小时内、P1 修复 48 小时内发布（从修复合并或确认需要发布起算）；从 main 或最小修复分支；不等下一次列车；仍走 PR、独立复核与检查，不因紧急跳过。
- **首个补发**：当前 `test.2` 已落后（43 提交/11 合并），规范启用后 **48 小时内先发 beta/RC，7 天内发首个稳定版**（若被构建/在途修复/严重缺陷阻塞，记录原因、阻塞项和预计日期；阻塞解除后立即补发）。
- **落后度预算（试行指标）**：两次稳定版发布间隔 ≤ **7 天**（无用户可见变更的窗口可跳过），且自上一稳定版以来的用户可见合并变更 ≤ **15 个**；两次 beta 发布间隔 ≤ **4 天** / ≤ **8 个**变更；超过则提前下一班或加发 beta；该预算不作为降低门禁的理由。
- **容量降级**：若连续两周因构建/验收容量无法完成每周稳定版，可临时改为**双周稳定 + 每周 beta**，必须在发布说明/台账记录原因与恢复条件；不得无期限停发。
- **完整矩阵节奏**：REQ-052 式完整极端/真实矩阵按里程碑/重大风险变更执行；每次发布只做与改动相关的回归+核心冒烟。

### 3.2 门禁分层

| 项目 | beta / RC（预发布） | 稳定版 | hotfix |
|---|---|---|---|
| 来源 | 干净 main 的已审合并提交，固定 SHA | 同一候选链，优先与 beta 同一资产 | main 或最小修复分支，固定 SHA |
| 构建/自动测试 | Release 构建 0 警告 0 错误；相关自动化测试通过；安装包 `--verify`、大小/SHA-256 记录 | 同左，并核对与 beta 资产一致（哈希相同；若必须重建则重跑冒烟） | 同左；至少覆盖修复的回归用例 |
| 冒烟/实机 | 至少：隔离安装/启动；记录未覆盖项；不要求完整 REQ-052 矩阵 | 同候选：安装→启动→保留数据更新→卸载（隔离副本）；核心路径抽测（检索/订阅/同步/下载/暂停恢复/重启/播放按变更风险）；无未解决 P0/P1 | 针对修复路径 + 升级/回滚最小冒烟；可省 soak，不可省构建/回归/说明 |
| 发布材料 | tag、提交、校验值、已知问题、回退链接 | 同左 + 用户可读发布说明（Keep a Changelog 分类）、README 推荐版本更新、升级注意 | 同左 + 紧急程度/影响范围/绕行 |
| 稳定条件 | pre-release；可自愿测试；不宣称稳定 | beta soak ≥ 2 天且无新 P0/P1/阻断回归；或维护者明确记录例外与风险 | 立即发布；后续观察并在必要时补稳定 patch |
| 发布角色 | 维护者/值班 Agent 按发布清单执行；单写者；不改队列/主控/凭据 | 同左 | 同左 |

### 3.3 版本、通道与资产

- 通道：`beta`（GitHub pre-release，自愿测试）、`stable`（GitHub latest，普通用户推荐）；`main` 不是分发通道。暂不增加 nightly，避免额外构建/验证负担；以后有自动化再评估。
- 版本：按 SemVer 2.0.0。**首个稳定版固定为 `0.3.9`（2026-12-31 用户决定）；此前全部版本算测试版**；预发布用 `0.3.9-beta.N`/`0.3.9-rc.N` → 稳定版 `0.3.9`；从 0.3.9 起新增功能/可见行为变化提升 MINOR、纯修复提升 PATCH，构建元数据带提交 SHA。tag 与资产不复用、不覆盖。
- README/使用说明/安装包 ProductVersion/Release 页保持一致（REQ-024）；稳定版发布后，README 只把**最新稳定版**标为“当前推荐安装包”，beta 放到单独的预发布说明里；首个稳定版 `0.3.9` 发布前可暂时保留当前 `0.4.12-test.2` 作为历史测试版过渡，但必须标明其为测试版、未含变更与 0.3.9 发布计划；稳定版发布时全部对齐 `0.3.9`。
- 发布说明必须包含：版本/提交/日期、新增/修复/变更、已知问题、升级与回滚、校验值、与上一版的差异；避免只贴 Git 日志。
- 旧版本资产与回滚包保留；发布失败时：发布新 patch/hotfix，必要时把原 Release 标回 pre-release 并在 README/Release 说明指引；**本项目规则**：不静默删除或覆盖已有资产（GitHub 默认不强制不可变，需维护者执行；可评估启用 immutable releases）。
- 在 REQ-041 自动更新上线前，发布页必须说明“需手动下载安装”；自动更新上线后，版本通道/单调发布序号/签名校验需与本政策对齐。

### 3.4 发布清单与度量

发布清单（可做成一页 runbook，后续另 PR 落地）：

1. 核对 main、开放 PR、队列/台账、唯一写入者；确认没有未审/未合并改动进入候选。
2. 记录候选 SHA、上一稳定版 SHA、自上次稳定版以来的用户可见 PR/REQ；确定版本号与通道。
3. 干净环境构建 Release/安装包；记录构建输出、资产大小/SHA-256、`Setup --verify`。
4. 跑相关自动化回归与核心冒烟；按风险选择 REQ-052 矩阵子集；若为稳定版，确认 beta soak 与无 P0/P1。
5. 更新发布说明/README/台账；上传资产；回读 Release 资产大小、digest、下载链接；标记 pre-release/latest。
6. 发布后观察反馈/回滚；如失败按 hotfix 或撤回流程处理；记录本次指标。

建议记录（不采集未经同意的遥测，取本地/Release/GitHub/人工证据）：

- 发布频率（稳定版/热修/月）；合并到稳定版的提前期（中位数/最大值）；每班用户可见合并变更数；
- 失败发布率（发布后 7 天内需 hotfix/回滚/紧急撤回的比例）；恢复时间；回滚次数；
- 安装/升级冒烟结果、已知问题数、用户反馈/回归；beta 到稳定的 soak 天数；
- 与 DORA 吞吐/不稳定度指标对齐，试行 4 周后复盘：若每周稳定版导致失败发布率/返工明显上升，降为双周稳定 + 每周 beta；若稳定，可继续或评估更高频率。

## 4. 对当前版本的建议

1. 本 PR 只更新需求与调研，不发布。当前 `test.2` 仍缺 REQ-011/015/053 等变更；按新政策应在最近一次在途 PR 收尾后，先补发 beta/RC，再在门禁满足后发布稳定版。
2. **首个稳定版版本号固定为 `0.3.9`（2026-12-31 用户决定）**；此前全部版本（0.3.9 测试版、0.4.12-test.1/2 等）算测试版；原 0.5.0 系列建议作废。README/使用说明/包内版本在 0.3.9 发布 PR 中同步为 `0.3.9`（REQ-024）；本次规则维护不改版本号/README/产品代码。
3. 不建议现在为了追频率而把完整 REQ-052 矩阵/REQ-043 外测条件设为每次发布前置；也不建议无门禁地自动发布。先用 4 周试行数据决定每周/双周节奏。
4. 本轮不改 `queue.json`、`AGENTS.md`、`NEXT.md`、安装器、版本号、README 或产品代码；REQ-056 只新增要求，实施另按排期/独立 PR。

## 5. 来源与限制

- [DORA: software delivery performance metrics](https://dora.dev/guides/dora-metrics/)；[DORA 2025 report](https://dora.dev/research/2025/dora-report/)（AI 提升吞吐但仍增加不稳定性；属行业研究，非本项目实测）。
- [Martin Fowler: Patterns for Managing Source Code Branches](https://martinfowler.com/articles/branching-patterns.html#release-train)；[Feature Toggles](https://martinfowler.com/articles/feature-toggles.html)。
- [VS Code 1.111（2026-03-09，首个每周 Stable）](https://code.visualstudio.com/updates/v1_111)；[Chrome two-week release（2026-09-08 起）](https://developer.chrome.com/blog/chrome-two-week-release)；[Firefox two-week cadence](https://blog.mozilla.org/sumo/2026/08/19/firefox-new-release-cadence-and-what-to-expect/)。
- [Rust: How Rust is Made and Nightly Rust](https://doc.rust-lang.org/book/appendix-07-nightly-rust.html)。
- [Semantic Versioning 2.0.0](https://semver.org/)；[Keep a Changelog 1.1.0](https://keepachangelog.com/en/1.1.0/)；[Release Please](https://github.com/googleapis/release-please)；[GitHub Releases](https://docs.github.com/en/repositories/releasing-projects-on-github/managing-releases-in-a-repository)。
- 本地事实：本机 2026-12-30 21:47 只读核对 main、test.2 Release、README、REQ-024/041/043/052 与提交范围；未构建/发布/安装。

**限制：** 外部例子多来自大型项目/浏览器/平台，节奏不可直接照搬；DORA 证据为行业相关性研究，不是本项目对照实验；每周稳定、4 周试行、落后度预算（7 天/15 PR，4 天/8 PR）是初始管理目标，需按实际发布容量和失败数据调整；未采集用户遥测；本轮未执行任何发布或安装器构建。
