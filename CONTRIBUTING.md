# 参与开发

欢迎提交 Issue 和 Pull Request。这个仓库的维护节奏是**单写者、单线程**：同一时间只安排一位开发者修改代码。准备动手前，请先通过 Issue 或联系维护者确认范围，避免多人同时改同一处。

遇到缺陷或有功能建议，请先在 GitHub Issues 搜索是否已有记录，再开新 Issue；提交日志、截图或配置前请先去掉令牌、RSS 地址和本机隐私信息。

## 开发环境

- Windows 10/11 x64
- Git
- .NET 10 SDK（`dotnet --list-sdks` 应能看到 `10.x`）
- PowerShell 7（运行仓库脚本时）
- 要实际运行下载功能，还需要 qBittorrent 5.3.1 引擎；要播放，需要 PotPlayer 或 VLC。准备方式见 [README](README.md#运行主程序)。

## 开发流程

1. 先确认当前没有其他人正在改同一模块；从最新的 `main` 拉自己的分支。
2. 小步修改，只动与本次需求相关的文件。不要顺带重排、重命名或格式化无关代码。
3. 构建并运行相关测试（见下节）。
4. 提交 Pull Request。PR 描述里请包含：
   - 改了什么、为什么；
   - 运行了哪些构建 / 测试命令及结果；
   - 仍未验证的部分或已知限制；
   - 涉及界面、持久化、下载或升级时，说明对旧数据和失败路径的影响。
5. 等待维护者审查；有修改建议时在同一分支追加提交。

## 构建与测试

```powershell
dotnet build MikanDesk/MikanDesk.csproj -c Release
dotnet build Tests/Desktop/DesktopTests.csproj -c Release
dotnet run --project Tests/Desktop/DesktopTests.csproj -c Release --no-build
```

- `Tests/Desktop` 含目录联接和超长路径用例；临时目录路径较长或未启用 `LongPathsEnabled` 时，可能在 `test can make the media folder itself a junction` 处中止，可把 `TEMP` / `TMP` 指向较短目录后重跑。`Tests/Recycling` 的符号链接用例还需要管理员终端或 Windows 开发者模式。遇到这类情况请在 PR 中注明环境。
- 其它测试工程在 `Tests/` 下，按涉及模块选择运行。安装器、烟雾测试和实验工具可能另需 7-Zip、Python、Node.js 或 Windows Sandbox，见对应目录和脚本。
- 提交前请确认没有留下临时文件、日志、抓包、真实 RSS 地址或本机绝对路径。

## 代码与数据约定

- 沿用现有 C# 风格与 WinForms 结构；以最小改动实现需求。
- 修复缺陷时尽量补一个能复现问题的测试或可重复的验证步骤。
- 用户可见的行为变化要同步更新 `MikanDesk/使用说明.txt`；必要时更新 README。
- 持久化格式、安装 / 升级 / 卸载路径属于高风险区域：改动要保持旧数据可读、失败可回退，并说明兼容性。
- UI 改动请附截图或文字说明（窗口尺寸、DPI、主题），方便复核。
- 不要提交访问令牌、RSS 链接、Cookie、账号信息、真实订阅或下载记录、会话日志、本机安装包和发布产物。测试请使用合成数据。
- 引入第三方代码、图标、字体、模型或安装包前先确认许可与署名要求，并更新相应声明。

## 关于维护者使用的 Agent 流程

维护者会使用 AI 辅助编码、审查和记录需求，相关流程与历史记录在 `AGENTS.md` 和 `.team/` 中。这套流程同样按“同一时间一位开发者、一次推进一条线”的方式工作。使用 AI 工具开发时建议先读 `AGENTS.md`；普通人工开发按上面的流程即可。

## 许可

提交贡献即表示你同意以 [MIT License](LICENSE) 授权你的贡献。第三方组件和素材仍遵循各自许可，见 [README](README.md#许可证)。
