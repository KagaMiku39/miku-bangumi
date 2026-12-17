# installer-04 回执（DSH）

完成。仅修改 `Installer/Uninstall.ps1`，并新增本回执；未运行安装/卸载脚本、未访问或修改注册表、未改其他源码/帮助/安装器、未打包或提交。

## 改动

- 不再硬编码 `$env:LOCALAPPDATA\MikanDesk`。卸载根目录现在取 `$PSScriptRoot`（脚本自身所在目录）。
- 新增只读注册表读取：`HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\MikuBangumi` 的 `InstallLocation`（`Registry.CurrentUser.OpenSubKey(...,$false)`，只读）。必须存在且为字符串；读取后释放 key。
- 双重验证：两边均 `GetFullPath` 规范化、去首尾空白/外层引号（如有）/尾部分隔符，然后按 `[StringComparison]::OrdinalIgnoreCase` 要求脚本自身目录与 `InstallLocation` 完全相同；不匹配、缺失、相对路径、盘符根目录或 UNC/设备路径都在提示/删除前终止。因此自定义本地安装目录可用，不再限定 LOCALAPPDATA。
- 后续卸载根 `$homeDir=$scriptDir`；原有自保护全部保留：
  - `Assert-MikuPath` 仍在根目录、回执、qb/translations、每个待处理文件前检查 ReparsePoint；
  - `.miku-owned-v1` 回执、`^([0-9A-F]{64}) (.+)$` 格式、允许文件名清单（13项，含新旧资源）、逐文件 SHA256 相等才删除；
  - 回执外/哈希不匹配/缺失一律 continue，不碰用户文件；运行中进程与自定义帮助等保护逻辑保持不变。
- 注册表卸载项只在结束时重新读取规范化后仍等于 `$homeDir` 才 `DeleteSubKey`；已被移除/改变则不删。文件删除完成后仍清理空目录并移除回执/脚本自身（若在哈希匹配清单中）。
- 文件编码已写为 **UTF-8 BOM（EF BB BF）**；换行为原文件风格。

## 静态检查结果（未执行脚本）

- 用 PowerShell Parser 按 UTF-8 解析最终脚本：`syntaxErrors=0`；75 行。
- 字节头 `EF BB BF`；`$env:LOCALAPPDATA` 已不存在；`Get-NormalizedDirectory $PSScriptRoot`、只读 `OpenSubKey`、`GetValue('InstallLocation'`、OrdinalIgnoreCase 比较均存在。
- `Assert-MikuPath` 仍出现 5 次；回执名 `.miku-owned-v1`、哈希相等判断、格式校验、13项白名单、缺失/改动文件 `continue` 保护均静态核对仍在。
- 最终 SHA256：`11A3B7208F5EDEC137AA8AF9D43F42DAEA371CEED199DEF44518FE5B6B277EB3`。

## 已知局限 / 主控须知

- 按任务要求仅做语法/静态检查，未在真实或沙箱环境运行卸载；与自定义目录安装器的端到端动态测试由主控负责。
- 需要 `HKCU` 卸载登记存在且 `InstallLocation` 精确等于脚本目录（允许大小写、尾斜杠差异）；旧的无登记环境会拒绝卸载，这是防误删的有意行为。
- 仅接受形如 `C:\...`/`D:/...` 的本地驱动器绝对路径（不能是盘符根）。未修改 Setup/Maintenance：安装器写登记时应继续用规范化绝对安装目录。
