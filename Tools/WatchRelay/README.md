# 一起看中继试运行

服务只转发同番分享列表、观看状态和可选的同资源对端信息。播放各端自己的文件或本机已校验分片。每场 1 位分享者、最多 9 位跟随者。未配置服务的桌面端保留原选集界面。

## 隔离验证

使用 .NET 10 SDK 在仓库根执行，先开一个本地中继。

```powershell
dotnet run --project Tools/WatchRelay
```

另一个窗口依次执行。播放器用本机 x64 VLC 3，桌面验证使用合成视频与模拟下载器。最后一项需指定已核对 Installer/Prepare-Engine.ps1 摘要的内置引擎副本，使用全新临时配置与回环网络。

```powershell
dotnet run --project Tests/Streaming -- --relay ws://127.0.0.1:49832/v1/watch
dotnet run --project Tests/Streaming -- --relay-players "C:/Program Files/VideoLAN/VLC/vlc.exe" ws://127.0.0.1:49832/v1/watch
dotnet run --project Tests/Desktop -- --watch-ui
dotnet run --project Tests/Streaming -- --watch-lab <隔离引擎路径>
```

## 公网部署准备

仅在用户确定托管方、域名和信息披露范围后部署。使用独立低权限进程，安装 ASP.NET Core 10 Runtime，运行 `dotnet WatchRelay.dll`。服务只监听 127.0.0.1:49832，不要直接暴露该端口。中继不写数据库，重启后分享消失。前置代理需限制连接数和新建速率，关闭访问日志及载荷记录，并使用受信任的 TLS 证书。以下是同机 nginx 站点内的路径示例，站点证书及域名由运维配置。

```nginx
location = /v1/watch {
    access_log off;
    proxy_pass http://127.0.0.1:49832;
    proxy_http_version 1.1;
    proxy_set_header Upgrade $http_upgrade;
    proxy_set_header Connection "upgrade";
    proxy_set_header X-Watch-IP $remote_addr;
    proxy_read_timeout 30s;
}
```

按 [nginx 代理文档](https://nginx.org/en/docs/http/ngx_http_proxy_module.html#proxy_set_header) 覆盖来路头。仅在独占主机、代理直接接受公网连接且确认不能伪造来源后，给中继进程设置 WATCH_TRUST_PROXY=1 开启地址交换。多层代理、CDN 或共享主机保持关闭。两端都允许时只传同场不同公网 IPv4 和申报的高位监听端口。参考 [IANA 特殊地址表](https://www.iana.org/assignments/iana-ipv4-special-registry/) 排除受限网段。代理、私有种、地址不合格、同公网出口或 NAT 不可达时不保证直连。退出停止新增对端，已有连接由下载器按自身规则管理。

在独立客户端副本可执行文件旁放置 watch-service.txt，只写一行 `wss://已确认的域名/v1/watch`。回环测试可用上述 ws 地址。无需填写房间码。首次使用设置本机昵称，在单番页指向目标正片并打开共享，另一台在同番页点昵称。两端需有同一内置下载任务和同一正片。关闭共享或退出窗口后重新打开列表验证失效。回退时关闭窗口并撤下配置，重启客户端，停止中继与反向代理入口。

## 验收与隐私

昵称不代表经过认证的账号。同番判定使用番剧标识摘要，可被枚举。列表对知道番剧标识的客户端可见，最多显示 24 场。资源摘要进一步绑定种子、文件偏移和长度。服务方能观察来源、昵称、集数、进度及连接时间，不提供私密房间或身份认证。不要使用实名。地址交换需要信任中继。

异地验收需家庭 Wi-Fi 和手机蜂窝热点分别运行客户端。使用同一自制片源，验证两位分享者、错资源、加入、暂停、跳转、退出、断线、满员和旁观隔离。分别记录 5 人和 10 人的时间差、重连结果，另用互补分片核对上下行及双方文件摘要。只保留脱敏记录。临时合成时间轴通过不能替代这一步。
