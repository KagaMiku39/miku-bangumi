# login-01 回执（DSH）

状态：完成。仅新增以下 4 个源文件/回执，未改其他源码、项目文件、真实启动项、注册表、下载、用户数据、部署或安装器；未调用其他 AI，未编译主程序。

## 新增文件
- `MikanDesk/LoginShortcut.cs`
- `Tests/LoginShortcut/LoginShortcutTests.csproj`
- `Tests/LoginShortcut/LoginShortcutTests.cs`
- `.team/handoff/login-01.md`（本回执）

## 接口与行为

全局 `internal static class LoginShortcut`，目标 `net10.0-windows`，仅 BCL + `WScript.Shell` COM，无 NuGet 包。

```csharp
internal const string ShortcutFileName = "米库追番.lnk";
internal static bool Enabled();
internal static void SetEnabled(bool enabled);
internal static bool Enabled(string startupDirectory, string targetPath);
internal static void SetEnabled(bool enabled, string startupDirectory, string targetPath);
```

- 默认无参重载：Startup 目录取 `Environment.GetFolderPath(Environment.SpecialFolder.Startup)`；目标取 `Environment.ProcessPath`（必要时回退当前进程 MainModule），只操作当前用户 Startup 下的 `米库追番.lnk`，不读写注册表。
- `Enabled(startupDirectory,targetPath)` 只读：普通文件且快捷方式 `TargetPath` 等于目标（全路径、大小写不敏感）且 `Arguments.Trim()` 精确等于 `--tray` 才为 true。缺失、普通目录、重解析点、损坏/非自有文件都返回 false，不修改文件。
- `SetEnabled(true,startupDirectory,targetPath)`：已启用时直接返回（幂等，不重写，字节和时间戳不变）；缺失时在内存中的临时名创建快捷方式，再 `File.Move(..., overwrite:false)` 原子发布，避免覆盖竞态。设置 `TargetPath`、`Arguments="--tray"`、`WorkingDirectory=目标 EXE 所在目录`，仅额外设置说明文字“米库追番（登录后最小化到托盘）”。
- `SetEnabled(false,...)`：仅当链接存在且内容判定为自有（目标匹配 + `--tray`）时 `File.Delete`；不存在时无操作（幂等）。
- 冲突保护：同名普通非自有文件、同名但指向别处/参数不同的快捷方式、同名目录一律抛 `InvalidOperationException`（消息含“登录自启链接位置被占用”“已存在”等中文原因），既不写入也不删除。
- 重解析点保护：链接路径属性含 `FileAttributes.ReparsePoint` 时，无论 enable/disable 都在读取/写入/删除前抛 `InvalidOperationException`（消息含“重解析点”）；测试用目录联接验证联接本身及目标文件均未受影响。
- 权限/IO 失败尽量包装成带路径的中文 `IOException`/`InvalidOperationException`，不吞错也不清理原文件。

## 测试与结果

运行命令（仅构建/运行独立测试工程，内部以链接方式编译 `LoginShortcut.cs`）：

```powershell
$root='C:\Users\KagaMiku39\AppData\Local\Temp\anime-setup-e857e630af0e4112bda3578c3a02c0ce\sdk-lts'
$env:DOTNET_ROOT=$root; $env:Path="$root;$env:Path"
dotnet run --project 'C:\Users\KagaMiku39\Documents\ChatGPT\Project\Tests\LoginShortcut\LoginShortcutTests.csproj' -c Release -p:TreatWarningsAsErrors=true --nologo
```

最终结果：`exit=0`，**`LoginShortcut tests: 43 passed, 0 failed`**；`okLines=43`、`failLines=0`，警告视为错误编译通过。测试只使用 `Path.GetTempPath()/Miku-LoginShortcut-<guid>` 独立目录，不调用无参 SetEnabled，未改真实 Startup；结尾确认临时目录已删除。

覆盖项：
1. 空/缺失 Startup 下 Enabled=false；disable 不存在无操作且不创建目录。
2. enable 创建普通文件、目标正确、参数恰为 `--tray`、WorkingDirectory 为程序目录；Enabled 判 true；换期望目标判 false。
3. Enabled 只读不改字节/创建时间/写入时间；重复 enable 的 bytes/时间戳不变（等待 1.1 秒验证不重写）；disable 后删除、重复 disable 幂等、可再次 enable。
4. 同名普通文本/损坏 lnk：enable 和 disable 均抛含“被占用/已存在”的异常，内容字节和 mtime 原样保留，Enabled=false。
5. 指向别的 EXE 的快捷方式、或指向正确 EXE 但参数为 `--something-else`：判非自有，enable/disable 都不覆盖不删除，原目标/参数保留。
6. 用 `mklink /J` 在同名路径建真实目录联接（本机运行成功）：Enabled=false；enable/disable 都抛消息含“重解析点”的异常且联接/目标 sentinel 保留；测试清理仅删联接、不删其目标。
7. 同名普通目录：enable/disable 抛冲突异常且目录保留。
8. 清理冲突后 enable/disable 仍正常；所有临时目录和链接最终清除。

## 已知局限 / 交接说明

- 仅实现辅助类与独立测试；**未把登录自启开关接入主界面/设置**（任务边界要求不改其他文件），主程序默认不会调用它。后续主控集成时在设置 UI/启动逻辑中调用即可，建议在真正启用前由用户确认。
- 未实际测试默认无参 `Enabled()`/`SetEnabled()` 对真实用户 Startup 的创建/删除（遵守“勿实际改自启”）；仅验证了传入临时目录和临时目标的公开重载。真实路径由标准 `SpecialFolder.Startup` 与 `Environment.ProcessPath` 推导。
- 只支持 Windows（依赖 `WScript.Shell` COM；若系统未注册该 COM，创建失败会抛中文 `InvalidOperationException`）。
- 判定“自有”以 TargetPath + `--tray` 为准（按任务定义）；没有数字签名/发布者校验，也不把 WorkingDirectory 不一致当作非自有。若要修复工作目录，需先由人工/主控处理旧快捷方式，不能由本类擅自覆盖。
- 路径比较按 Windows 全路径、大小写不敏感；指向本 EXE 的 8.3 短路径/环境变量若被 COM 展开后与长路径不一致，可能被视为非自有并要求人工处理，这是保守保护而非自动覆盖。
- 创建采取临时文件同目录保存再无覆盖移动；在极小竞态窗口若出现同名文件会抛冲突，不会覆盖。对目录联接的父级目录重定向未额外拒绝（任务要求的是同名链接本身为重解析点的情况）。
- 测试使用假的 `MikuBangumi.exe` 文本文件和临时目录，不代表真实部署/ installer / 沙箱安装验证；本次遵照任务未运行那些操作。
