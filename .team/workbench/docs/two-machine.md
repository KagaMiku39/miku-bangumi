# 两台电脑同时开发与 GitHub 版本管理

更新时间：2026-12-27（Asia/Shanghai）。本页落实用户要求（REQ-030）：两台设备可以同时开发，通过现有私有 GitHub 仓库协作。日常规则以仓库当前 [AGENTS.md](../../../AGENTS.md)、[.team/README.md](../../README.md) 和需求台账为准。

## 核心模型

1. **每台电脑只有一份规范 clone**：`D:\agent\ai\software\miku-bangumi`，`origin` 指向私有仓库 <https://github.com/KagaMiku39/miku-bangumi>。两台电脑是两个独立 clone，只通过 GitHub 交换已提交的版本，不同步目录、`.git`、登录状态或未提交文件。
2. **`main` 是整合基线**：规范主工作树始终停留在 `main` 并保持干净，用来同步基线、创建任务 worktree、查看状态，不直接堆业务改动。
3. **一个任务一个分支 + 一个 worktree**：分支和工作树同名，格式 `<设备>-<端>-<任务>`，例如 `pc-a-dsh-req-030`。同一台电脑上的 DSH、Codex、MiniMax 可以各自处理不同任务，不再争用同一个文件工作树。
4. **提交经 GitHub PR 合入**：任务分支先推送，再创建 PR；审查和测试通过后合入 `main`。另一台执行 `sync` 后才把新 `main` 作为基线。禁止强推、重写已推送历史或绕过 PR 直接推送 `main`。
5. **协调在 GitHub 上留痕**：新生成的任务说明、回执和 `control.json` 默认属于本机运行状态，不进 Git；跨设备分工用 GitHub Issue / PR 描述 / 审查记录说明任务编号、负责人、文件边界与依赖，需求台账条目随分支提交。仓库历史上仍跟踪 7 个旧任务/回执文件（见 [security.md](security.md)），不要把“新回执默认不同步”误解为这些历史文件也不可见。

同机三端的主控记录仍按 `.team/README.md` 管理；它只约束本机，不是跨设备锁。两台设备之间靠独立 worktree、唯一分支名和 PR 顺序协调。

## 一次性准备（每台电脑）

第一台使用设备标识 `pc-a`，第二台使用 `pc-b`（或任选 2–16 位小写字母/数字/连字符；**两台不能重复**）。设备标识只写在该 clone 的 `.git/config`，不进入版本库。

```powershell
git clone https://github.com/KagaMiku39/miku-bangumi.git "D:\agent\ai\software\miku-bangumi"
pwsh -NoProfile -File "D:\agent\ai\software\miku-bangumi\.team\workbench\scripts\bootstrap.ps1" -MachineId pc-a
Set-Location "D:\agent\ai\software\miku-bangumi"
git config --local user.name "你的名字"
git config --local user.email "你的 GitHub 提交邮箱"
pwsh -NoProfile -File ".\.team\workbench\scripts\verify.ps1"
```

第二台把 `-MachineId` 改为 `pc-b`。登录、令牌、应用数据库、会话、缓存和 `auth.json` 都各自建立；不复制另一台电脑的 `.git`、`.dsh`、`.codex` 或 `.minimax` 目录。需要工具链：PowerShell 7、Git for Windows 2.35+（本机为 2.56；common-dir 解析和 `zdiff3` 冲突样式依赖较新 Git）、.NET 10 SDK（项目目标为 `net10.0` / `net10.0-windows`）。

DSH/Codex/MiniMax 在各自界面打开规范仓库路径。任务开始时进入被分配的任务 worktree，见下文。

## 日常开发流程

以下命令都在规范仓库 `D:\agent\ai\software\miku-bangumi` 下执行；脚本可从任务 worktree 内调用，会通过 Git common-dir 定位规范仓库根。`work.ps1` 不会暂存/提交工作区里的业务改动，也不会还原或删除文件；只有 `sync -Agent ... -Task ...` 在分支分叉时会执行 `git merge --no-edit origin/main` 并生成合并提交。

```powershell
# 1. 同步规范 main（要求主工作树干净；只会快进）
pwsh -NoProfile -File .\.team\work.ps1 sync

# 2. 查看本机设备标识、主工作树和各任务 worktree
pwsh -NoProfile -File .\.team\work.ps1 status

# 3. 创建任务：一个唯一任务编号，从 origin/main 建同名分支和 worktree
pwsh -NoProfile -File .\.team\work.ps1 new -Agent dsh -Task req-030

# 4. 只在上一步显示的 .agents\worktrees\<名字> 里修改和测试
#    提交前明确查看差异，只暂存自己的路径
git -C "<任务 worktree 路径>" diff
git -C "<任务 worktree 路径>" add -- <明确路径>
git -C "<任务 worktree 路径>" commit -m "REQ-030: ..."

# 5. 推送任务分支并取得 GitHub 建 PR 链接
pwsh -NoProfile -File .\.team\work.ps1 publish -Agent dsh -Task req-030
```

打开脚本输出的 `https://github.com/.../compare/main...<分支>?expand=1`，填写标题、关联的 `REQ-xxx`、验证证据和未决项，创建 PR。PR 作者先自行审阅；需要多端协作时由另一台电脑或另一 Agent 审查。合并前把最新 `origin/main` 合入自己的任务分支并重跑受影响测试：

```powershell
pwsh -NoProfile -File .\.team\work.ps1 sync -Agent dsh -Task req-030
pwsh -NoProfile -File .\.team\work.ps1 publish -Agent dsh -Task req-030
```

`sync` 对任务分支使用 `git merge origin/main`，不会改写已推送历史。若发生冲突，只在该任务 worktree 解决并提交；不要大范围还原、清理或覆盖别人的实现。PR 合入后，另一台先运行 `work.ps1 sync` 再开新任务。

## 各客户端进入任务 worktree

- **DSH**：worktree 池就是 DSH 原生 worktree 的默认目录 `.agents/worktrees`，名字即分支名。脚本创建后，在 DSH 调用 `enter_worktree -Name <名字>` 直接进入；没有脚本时先 `git fetch origin`，再用 `enter_worktree -Name <名字> -From origin/main`。完成后 `exit_worktree` 离开，分支和文件保留。
- **Codex / MiniMax**：把会话或命令工作目录设为脚本显示的绝对路径，文件与测试都针对该目录；不要另建第二份 clone。规范仓库仍是三者唯一主项目，MiniMax 的 `D:\agent\minimax\miku-bangumi-ui` 仍只是指向规范仓库的兼容 junction。
- **同一 Agent 要并行做多个任务**：每个任务单独 `work.ps1 new`，每个 worktree 只由一个执行者写入。不要两个会话进入同一任务 worktree。

## 跨设备分工与冲突规则

1. **先认领再动手**：开任务前在 GitHub Issue 或 PR 描述写清任务编号、设备、客户端、允许修改的目录/文件、依赖和预期接口。两台设备避免同时认领同一文件；同一文件同一时间只有一个写入者。
2. **小步提交、尽早推送分支**：分支名包含设备标识，远端不会同名碰撞；不要长期只在本地保留大量未推送提交。
3. **整合只进 `main`**：通过 PR 合并，不在主工作树直接改业务文件。`main` 必须保持可构建；合并前在任务 worktree 验证。合并冲突在任务分支解决，不把冲突带进规范主工作树。
4. **依赖顺序**：后一个任务若依赖前一个 PR，优先等它合并后从新 `origin/main` 开分支；不要从别人的未合并工作树复制文件。
5. **新任务文件默认不同步**：新生成的 `.team/tasks`、`.team/handoff` 内容和 `.team/control.json` 默认不随 Git 同步；需要对方看到的内容写进 Issue/PR 或已被版本控制的文档。仓库仍跟踪 7 个历史任务/回执文件，会随 clone 出现，不要把新本机回执强行加入版本控制。跟踪的 `.team/requirements.md`、`AGENTS.md` 和本页随 PR 审阅。
6. **硬性限制**：不直接 `git push origin main`、不 `git push --force`、不 `rebase` 已推送分支、不 `reset --hard` / `clean` / `stash` / `restore` 别人的现场、不 `git add .`、不 `git commit -a`。不改写历史，不把 `.git` 复制到另一台电脑。
7. **分支保护已启用**：仓库维护者于 2026-12-27 在 GitHub 为 `main` 开启“必须经 PR、禁止强推、禁止删除”等规则，并启用管理员同样受限与会话解决要求。它把 PR 流程变成平台强制；脚本本身不会修改 GitHub 设置。

## 收尾与清理

PR 已合并且不再需要任务 worktree 时，先确认任务 worktree 干净，再由任务负责人清理：

```powershell
$repo = "D:\agent\ai\software\miku-bangumi"
$path = Join-Path $repo ".agents\worktrees\pc-a-dsh-req-030"
git -C $repo worktree remove $path
git -C $repo branch -d pc-a-dsh-req-030
git -C $repo worktree prune
```

若 PR 使用 squash/rebase 合并，`git branch -d` 可能认为分支未合并而拒绝；**核对 PR 确已合并**后由维护者用 `git branch -D`，不要用 `git worktree remove --force` 清除仍有未提交改动的目录。GitHub 上可删除已合并的远端分支。随后运行 `work.ps1 sync` 更新规范 `main`。

## 验收清单

- [ ] 两台设备各只有一份规范 clone，`origin` 相同，`main` 不包含未提交改动。
- [ ] 两台设备 `miku.machineId` 不同，`user.name` / `user.email` 各自配置。
- [ ] 每台电脑的 DSH / Codex / MiniMax 都能定位规范仓库并遵守任务 worktree 规则。
- [ ] 已有一端用 `work.ps1 new` 建分支、提交、推送并创建 PR；另一端从 GitHub 拉到该分支并看过 Review。
- [ ] PR 合入后，另一端 `work.ps1 sync` 能看到该提交。
- [ ] 验证脚本通过，已知 WARN 已逐项接受或修复；没有把密钥、会话数据库或用户数据加入 Git。
