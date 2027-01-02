# 一起看与外部播放器的版本边界

2027-01-02，REQ-028 与 REQ-051 核查。未修改本机安装、注册表或用户软件的全局更新设置。

| 组件 | 已有行为 | 兼容性处理 |
| --- | --- | --- |
| 内置 qBittorrent | REQ-051 已处理。Host 初始化专用配置和停机迁移时均关闭 Advanced\updateCheck。构建脚本核对 5.3.1 文件摘要。 | 引擎随米库发布。独立 qB 配置保持不变。界面手动检查更新仍可用。 |
| PotPlayer | 米库的默认外部播放器，向导提供可选安装。普通播放传文件，边看传本机地址。 | 没有接管其更新器。米库启动时识别程序名称，不保证新版本全部兼容。没有找到足以确认单次启动禁更新的官方文档。 |
| VLC 独立客户端 | 用户选用或 PotPlayer 缺失时作为后备。 | 未覆盖系统偏好。桌面 Qt 界面单独管理更新通知。 |
| 一起看的 libVLC | 直接使用已安装的 x64 VLC 3，未启动 VLC 的 Qt 桌面界面。 | 标准安装目录检查主版本及所需导出函数。测试机非标准目录额外匹配两个已核验文件的摘要，变更后拒绝加载。缺失或不兼容时结束本次同看，普通播放仍走原流程。不能保证每个小版本的行为兼容。 |

## 资料与判断

- [qB 5.3.1 偏好设置](https://github.com/qbittorrent/qBittorrent/blob/release-5.3.1/src/base/preferences.cpp) 和 [窗口逻辑](https://github.com/qbittorrent/qBittorrent/blob/release-5.3.1/src/gui/mainwindow.cpp) 区分版本检查与一般通知。更新提示打开下载页，未替米库更换引擎。检查项目的 Host.cs、Installer/Build-Installer.ps1 和 DesktopTests.cs，新旧配置都有回归用例。
- [VLC 3.0.21 Qt](https://github.com/videolan/vlc/blob/3.0.21/modules/gui/qt/qt.cpp) 在界面初始化时检查 qt-updates-notif 等条件。[libVLC 头文件](https://github.com/videolan/vlc/blob/3.0.21/include/vlc/libvlc.h) 对初始化参数的跨版本兼容有明确限制。不能仅凭主版本承诺所有功能可用。
- [Syncplay VLC 适配器](https://github.com/Syncplay/syncplay/blob/master/syncplay/players/vlc.py) 识别版本不匹配。[VideoLAN LibVLCSharp](https://github.com/videolan/libvlcsharp) 将 Windows 原生运行库单独打包。后续若采用应用私有运行库，应独立核对许可、来源、插件、包体、漏洞修复和回滚。当前分支没有分发第三方播放器。
- 本机 PotPlayer 的 CmdLine64.txt 说明 /new 与 /seek 可指定独立窗口和起始位置。[thePotPlayerServer](https://github.com/skaveesh/thePotPlayerServer/blob/main/thePotPlayerServer.ahk) 使用 Windows 消息读写时钟及播放状态，属于社区实践。仅参考接口行为，没有引入远控服务。正式适配前需在隔离配置验证目标 PID、换片识别、旧窗口不受影响、断连、暂停和跳转。仅凭窗口类名或前台焦点不足以授权控制其他窗口。
- 建议保留用户独立软件安全更新。新版本先用合成视频验证读取时钟、暂停、定位、恢复、全屏和退出，再纳入兼容范围。普通播放、单端边看、同看应分开记录结果。

## 交互参考

[Windows 文本框](https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/text-box) 与 [Carbon 输入框](https://carbondesignsystem.com/components/text-input/usage/) 建议使用简洁标签、框内示例和按需帮助。昵称弹窗使用标题保留字段含义，空输入只显示示例，错误按需出现。单番页压缩为姓名、集数、人数、加入和一行直连提示。其他页面盘点包括合集搜索的重复引导、网络页的多段说明、外部下载交接和取消追番弹窗。后续统一减少重复说明，保留删除、数据、网络、外部操作等重要后果。

参考 [Windows 媒体显示](https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/media-playback) 与 [mpv 窗口比例](https://github.com/mpv-player/mpv/blob/master/DOCS/man/options.rst)，默认 16∶9，实际内容由 VLC 保持原比例。全屏只影响本机视图，F11、双击画面或底栏按钮切换。Esc 优先回到窗口。
