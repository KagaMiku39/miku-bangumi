# REQ-048 选型记录 · 2026-12-30

保留当前主 Agent。用 PowerShell 7.4+ 的 HttpClient 直连一个经确认的本机 OpenAI 兼容服务，按需提交脱敏文本。主推理后端由宿主管理。此次不变更宿主配置、账号、模型、网络或后台服务。仓库正式 DSH 和 M4 复核照旧。

## 查验的项目

版本固定到调研日读取的标签。下表为发布资产压缩包或 wheel 的字节数，解压安装、依赖和模型权重另计，没有安装这些组件。仅借鉴协议与行为，未复制第三方代码、模型或二进制。

| 方案与依据 | Windows 与许可 | 固定开销、隐私和失败处理 |
| --- | --- | --- |
| [Ollama v0.40.26](https://github.com/ollama/ollama/releases/tag/v0.40.26) 的 [路由](https://github.com/ollama/ollama/blob/v0.40.26/server/routes.go#L2495) 和 [兼容性测试](https://github.com/ollama/ollama/blob/v0.40.26/openai/openai_test.go) | [MIT](https://github.com/ollama/ollama/blob/v0.40.26/LICENSE)，Windows amd64 ZIP 1,812,044,673 字节 | 可复用 /v1/models 与 /v1/chat/completions，不注入 MCP 工具。服务可转发云模型，必须先核实[仅本地模式](https://docs.ollama.com/faq#how-do-i-disable-ollamas-cloud-features)。原生 /api/show 可辅助核对模型信息。缺模型停止。 |
| [llama.cpp v1.2.0](https://github.com/ggml-org/llama.cpp/releases/tag/v1.2.0) 的 [服务协议](https://github.com/ggml-org/llama.cpp/blob/v1.2.0/tools/server/README.md)、[路由](https://github.com/ggml-org/llama.cpp/blob/v1.2.0/tools/server/server.cpp#L201) 和 [聊天测试](https://github.com/ggml-org/llama.cpp/blob/v1.2.0/tools/server/tests/unit/test_chat_completion.py) | [MIT](https://github.com/ggml-org/llama.cpp/blob/v1.2.0/LICENSE)，对应 [b13368](https://github.com/ggml-org/llama.cpp/releases/tag/b13368) Windows CPU x64 ZIP 27,446,602 字节 | 可直连，无工具常驻开销。模型模板和 Jinja 配置影响工具支持。每槽上下文须按实例确认。沿用 finish_reason 校验，截断和混合工具回复不采信。 |
| [PAL v9.8.2](https://github.com/BeehiveInnovations/pal-mcp-server/releases/tag/v9.8.2) 的 [自定义 provider](https://github.com/BeehiveInnovations/pal-mcp-server/blob/v9.8.2/providers/custom.py) 和 [依赖](https://github.com/BeehiveInnovations/pal-mcp-server/blob/v9.8.2/requirements.txt) | [Apache-2.0](https://github.com/BeehiveInnovations/pal-mcp-server/blob/v9.8.2/LICENSE)，wheel 406,484 字节，Windows 参见 [WSL 指南](https://github.com/BeehiveInnovations/pal-mcp-server/blob/v9.8.2/docs/wsl-setup.md) | 支持多个端点，需 MCP 服务和 SDK，工具描述占用上下文并增加路由审核成本。借鉴显式地址、缺配置报错。当前只需一条只读路径，暂不引入。 |

[Qwen3-0.6B 模型卡](https://huggingface.co/Qwen/Qwen3-0.6B) 标注 Apache-2.0，原始上下文 32,768，并说明工具使用方式。这些信息无法证明某个本机 GGUF 量化版及其加载模板支持工具、结构化输出或相同的上下文。默认画像未知，实测前只做纯文本。LM Studio、vLLM 等仅在接口、回环和本地执行条件相符时适用，未做互通承诺。

## 交付成本和验证边界

只增加仓库内文本与脚本，不安装依赖。技能在发现阶段仅需名称和描述，当前前置元数据去掉界标和首尾空白共 98 个字符，实际 token 随宿主变化。没有新增常驻工具定义或 AGENTS 指令。脚本入口放在技能目录，核心放在 .team/relay 供仓库现有隔离审查读取，使用时需保留仓库相对路径。协议不提供统一的能力发现字段，故读取经核对的进程画像。首版不尝试猜端口、自动下载、自动重试或跨端点回退。

固定对照材料为“A01 正常、B02 超时失败、C03 恢复”。要求只列失败编号并引用原文。当前主 Agent 独立核对目标为“B02 超时失败”，1 条正确、无多报漏报、无需返工。回环测试的固定回复只证明传输和解析。pc-b 未发现已配置端点、运行中的常见本地服务或可用模型，未发送真实推理。主会话单题耗时和额度无法分离，本地质量、冷启动及热启动耗时、返工量和用量均待验。

有获准实例后，记录模型与版本、端点类型、上下文与模板，先做一次 Probe，再用相同片段对比本地草稿与主 Agent。逐条核对正确数、漏报、误报、引用及返工时间，计入启动、生成和校验总耗时。记录实测用量，缺失时把输入字节数和估算依据分开列出。只有质量达标且实测总成本或时延改善才考虑扩大使用。
