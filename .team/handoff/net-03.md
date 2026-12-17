# net-03 回执（DSH）

完成。仅修改 `MikanDesk/Downloader.cs`，新增 `Tests/Downloader/{DownloaderTests.csproj,DownloaderTests.cs,TestStubs.cs}` 和本回执。未访问真实 qB、未下载、未改宿主配置/其他文件/Git、未安装打包、未调用其他 AI。

## 改动

- 只读 GET 有限重试：`Read<T>` 最多尝试 4 次（1 次正常 + 3 次重试）；遇到传输断连/超时类 `HttpRequestException`、`TaskCanceledException`，以及 408/429/500/502/503/504，等待 180→360→720ms（合计 1.26s）后重试。4xx（除403）不重试；JSON/格式错误不重试。
- 403 登录过期：读取返回403时调用现有 `Authenticate(observed session)` 重新登录并重试读取；并发403通过原 `SemaphoreSlim` + session 判等只登录一次，其他等待者复用新 session。仍受4次总上限约束，连续403不会无限循环。
- 启动过早：`Login()` 在认证前先 `WaitReady()` 探测 `app/version`，传输失败每500ms重试，最多24次（23次等待，约11.5s），仍失败抛消息含“未就绪”的 `HttpRequestException`，不会向未就绪引擎发登录POST；运行探测/启动/密钥/等待改为可注入委托（生产默认仍 `Running`/`Launch`/`Feed.Secret`/`Task.Delay`，接口与配置不变）。
- 只读覆盖：`List`、`Files`、`SetProfile` 的偏好读取、`Relocate` 经 `List`、`Add` 的落盘确认轮询、`Play` 的文件列表均走重试读取。
- 写请求不自动重发：`Post`（stop/start/prio/delete/setPreferences 等）及 `Add` 的直接 `PostAsync` 未加任何重试；登录 POST 也不被外层重发（重试仅发生在已成功重认证后的只读 GET）。新增仅内部测试用构造器注入 `HttpClient`/运行/启动/等待，不改变公有调用方式。

## 测试（只链接 Downloader.cs，用脚本化 HttpMessageHandler；无真实套接字/qB/凭据）

命令：

```powershell
$root='C:\Users\KagaMiku39\AppData\Local\Temp\anime-setup-e857e630af0e4112bda3578c3a02c0ce\sdk-lts'
$env:DOTNET_ROOT=$root; $env:Path="$root;$env:Path"
dotnet run --project 'C:\Users\KagaMiku39\Documents\ChatGPT\Project\Tests\Downloader\DownloaderTests.csproj' -c Release --nologo
```

结果：**`Downloader tests: 32 passed, 0 failed`，exit=0**。

- 瞬时异常前两次失败后第3次成功；等待序列180/360ms；只发GET。
- 持续传输失败/持续503：恰好4次尝试，等待180+360+720ms；实际计时测试（20ms基准）约154ms完成且有上限。
- 一次403：重新登录1次+重试读取成功；持续403：总共4次读取、3次重登后停止。
- 并发8个读请求同时403：处理器确认8个请求同时in-flight；只产生1次重登录，8个各自仅重试1次并全部恢复。
- 启动过早：未运行时 launch1次；前两次version探测断连后成功再登录；等待2×500ms。始终未就绪：version探测24次、等待23次、不POST登录、抛出中文未就绪错误。
- 写保护：Stop/Start/Prioritize/RemoveLinks 在传输异常时各只发1次POST；503写响应1次；Add multipart POST传输失败也只发1次，未自动重发。

## 已知局限

- 仅测模拟响应；真实 qB 实测由 Codex 主控负责。未编译主工程，只编译独立测试工程（链接 Downloader.cs + 编译期 Stub）。
- 读重试最坏墙钟约 4×12s HTTP超时 +1.26s退避（另403重认证的本地请求耗时）；为保证稳定未缩小原有12秒请求超时。启动就绪等待上限约11.5s后报错。登录/写请求本身如遇传输失败直接向上抛，不自动重发。
- 403重登依赖已有 `session`/`login` 锁机制；若另一个线程已刷新 session，等待者会跳过重复登录。写入请求集合来自当前源码的 Post/PostAsync，未来新增写方法需继续只走 one-shot 路径。
