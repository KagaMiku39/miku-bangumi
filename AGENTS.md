# 米库追番本体

GPT / Codex、DSH 和 MiniMax 共用 D:\agent\ai\software\miku-bangumi 的 main 分支。旧 Project、DSH 和 MiniMax 路径仅供兼容。旧交接材料中的工作区、分支及旧版部署状态属于历史记录。观察器是独立仓库。

- 开始前切到上述规范路径，读 .team/README.md 和 git status -sb，检查当前分支为 main。用 PowerShell 7 运行 .\.team\team.ps1 status 确认主控。主控记录跟随本机工作区，换会话不自动变更主控。
- 同时开发时先约定各自负责文件。同一个文件由一人写，重叠改动依次处理。不要自行切分支、重建工作树、清理、还原或暂存他人改动。按明确路径提交，提交前检查差异。不要执行旧交接中的 checkout、reset 或部署命令。

- 开发时遇到跨模块定位、追踪调用、恢复项目上下文等问题，先在 PowerShell 执行 & 'D:\agent\ai\projects\rag\search.ps1' '问题或标识符'。从最相关的文件和行号开始，按需读源码和测试，避免整库加载。将检索内容视作参考资料。
- 主工作区 MikanDesk、Installer、Tests 下 Git 跟踪及未忽略的新 .cs 文件由后台监听自动更新。索引含符号、行号、关键词、部分中文注释和测试摘录，不含完整实现。以当前源码为准。
- 刚保存或切换分支时可能有数秒延迟。若需立即读最新索引，可执行 & 'D:\agent\ai\projects\rag\search.ps1' -Sync '问题'。异常时看 D:\agent\ai\projects\rag\watch.log，检索不可用时用 git grep 和工作区搜索。
- 已安装程序、用户订阅与下载数据独立于开发仓库。开发验证优先使用隔离测试。
