# REQ-028 异地测试端

如果用户指定你是测试端，只执行本页的隔离验证。主开发在另一台电脑，禁止接单、写仓库、切主控、改设置、提交或合并。保留已打开的旧项目。使用本 PR 最新分支的独立临时副本，先审阅 Guest.ps1，再在该副本根目录执行

```powershell
pwsh -NoProfile -File Tests/WatchInternet/Guest.ps1
```

Windows 没有 pwsh 可用 powershell.exe -NoProfile -File Tests/WatchInternet/Guest.ps1。执行策略阻止时报告，不修改策略。无需管理员、.NET SDK、VLC、下载器、凭据或开放入站端口。不要运行分享端 Program.cs。

请用户确认这台电脑通过手机蜂窝热点上网，分享端使用家庭 Wi-Fi。不要自行断网或修改代理、VPN、防火墙。脚本从 GitHub PR #173 读取限时测试地址，通过 WSS 接收合成时间轴，观察 22 秒，退出等 2 秒再连接 5 秒。每轮 16 秒，播放到 5 秒、暂停 4 秒、跳转至 20 秒后续播。只收状态，不读媒体或用户配置。公网服务可以看到连接来源。若 GitHub API 不可达，可从该 PR 描述读取 WATCH_TEST_URL，用 -Endpoint 指定其值。地址过期请报告，勿自行建立隧道。

向本机用户回报网络种类、测试时间、两行 frames/connectMs/maxGapMs/play/pause/seek 和最终 PASS 或脱敏报错。第二次仅验证重连，可能没有暂停或跳转。不要上传日志或地址。通过只代表跨网控制消息与重连，尚未证明实际播放器、同番发现、分片传输或长期服务可用。
