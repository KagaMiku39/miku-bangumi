# docs-02 回执（DSH）

完成。仅改动以下 6 个文件，未制作安装包、未运行安装器/构建脚本/沙盒、未操作下载或宿主机、未改 Git、未调用其他 AI。

## 改动

1. `MikanDesk/使用说明.txt`（中文帮助，仅文字）
   - 开始：补「登录 Windows 时启动」启用后登录托盘启动、自动继续全局暂停前在运行的内置任务，单独暂停不恢复，普通打开不解除暂停。
   - 播放和下载：补按番「只下载最新一集」（首次可设置、默认关闭、取已识别最大集号）、与「自动追加后续新集」配合及错过多集只自动加最新/保留旧任务进度/关闭后可手选补旧集；补全局暂停时也可在选集窗口保存计划，恢复后同步处理、既有任务不变。
   - 速度与悬浮窗：改为单击悬浮头像在概览与小球间切换，概览与小球同一眨眼头像；其余交互说明保留。
2. `Installer/Build-Installer.ps1`、`Installer/Setup.cs`、`Installer/Uninstall.ps1`
   - 三处资源白名单同步补入 `miku-ball.jpg`、`miku-mini.jpg`、`miku-tray.ico`；旧资源 `miku.jpg`、`miku-float.jpg` 及 qB 文件、使用说明、卸载脚本全部保留。
   - 三份清单现均为 13 项、顺序/集合一致（Setup 的 zip 计数仍动态用 `Files.Length`，无需改硬编码）。
3. `Installer/Maintenance.cs`
   - 卸载一致性：升级时目标已有字节完全相同的本次载荷文件（旧回执未登记的新增资源也会遇到）现在补记入 `owned` 清单，之后卸载可一致移除；不写/不替换该文件。不同内容且无归属记录仍按原保护抛异常保留，不削弱个人文件保护。
4. `Tests/Installer/Sandbox.ps1`（仅改源码，未运行）
   - 首次安装后检查 5 个图像/图标资源存在（含旧两张）。
   - 升级场景模拟旧回执缺少 3 个新资源：删掉回执中对应行后重跑安装，检查升级后回执重新登记三项归属（验证 Maintenance 修复）。
   - 卸载后检查 5 个已登记资源均被移除；原有个人配置 fixture、修改过的帮助、外部 qB/链接保护断言全部保留。

## 静态检查结果（仅只读解析，无执行安装/打包）

- 使用 PowerShell Parser 按 UTF-8 只读解析 `Build-Installer.ps1`、`Uninstall.ps1`、`Sandbox.ps1`：均 `syntaxErrors=0`。
- 从 Build/Setup/Uninstall 三处解析资源列表：`build=13`、`setup=13`、`uninstall=13`，与预期 13 项逐项完全一致；Build 与 Setup 顺序一致，Uninstall 集合同，无重复；没有把 state/library/modes/personal/qb.key/seeds/covers/calendar 等个人数据列入包。
- 源目录 `MikanDesk` 与最近发布目录均存在 `miku-ball.jpg`、`miku-mini.jpg`、`miku-tray.ico`；旧 `miku.jpg`、`miku-float.jpg` 未动。
- 帮助静态关键字检查全部命中（登录自启 4 项、只下载最新 5 项、全局暂停计划、概览与小球同一眨眼头像）。
- 未编译主程序或 Setup.cs，未制作 payload/Setup.exe，未启动 Windows Sandbox，未运行 `Build-Installer.ps1`/`Uninstall.ps1`/`Sandbox.ps1`，因此新增的沙盒断言本次未实际执行，仅完成源码与静态一致性检查。

## 交接提示

- 本次未改宿主 `%LOCALAPPDATA%\MikanDesk` 的已部署帮助/文件，也没有制作发行包；下次由主控重新发布/构建时才会带入本帮助和安装资源清单。
- 真正升级时若目标是旧回执外且内容不同的同名图片（非逐字节相同），仍会按个人文件冲突拒绝覆盖，需要人工确认，这是有意保留的保护。
