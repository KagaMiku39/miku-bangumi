你是GPT高推理性能/架构审查者，只读，仅据下文中文回答<=1400字；不要调用工具。

米库追番0.3.9，DSH主控。用户目标：yuc直接追番为主功能，蜜柑是可选插件；NYAA+dmhy+AnimeGarden三源同一集只选一个最优；默认1080p中文不下4K；速度为王但繁中是底线；下载计划支持全部最新并发波次、逐部/正反序；目标持续总速20MiB/s，UI简洁稳定。

当前已采纳上一轮你的建议：DirectUtility=swarm+language+quality-sizeCost。
NYAA swarm=6*log2(1+seeders)，unknown source=-6；language纯简6/双语3/繁0；quality=min(8,Score%100)*0.15；sizeCost=clamp(3*log2(size/400MiB),-2,8)；另加DirectSpeeds历史。
DirectSpeeds：每个hash每3秒采样、进度0.5%~98%且downloading，累积3次取中位数存history(hash,组名,rate,At)；同组最近10个不同hash中位数且n>=3才bonus=clamp(3*log2((median+.5)/2.5),-4,4)*n/(n+5)。但实际QA 60秒仍常没写入direct-speeds.json（高速任务可能不到3次采样，或仅在前60秒尚未入history）。
真实QA（WinForms点击+qB，5部最新并发，60秒30次总速MiB/s）：run2 均4.697 峰13.032 ≥10有3次；run3 均7.574 峰14.204 ≥10有13次，末20次均10.357；run4 补公共tracker后却只检索到54集(旧基线)均6.847 峰12.636。三run波动大，冷启动前10次均~0，后段11-14MiB/s。WLAN协商244~287Mbps。每run使用相同5部fixture，但最新集候选变化：
首选常含 FX12 Nix-Raws 846MB、脑洞10 TV版&无修版1300MB（均AnimeGarden-only/无tracker，未知swarm，实测仅约1-2MiB/s）；名侦探45在权重校准后从AnimeGarden 1157MB回到雪飄290MB/或FLsnow622MB。FX12/brain10经常无其他健康候选。
NSIS? irrelevant. 我们给AnimeGarden无tracker磁力追加了用户提供animeTrackerList AT_best快照的20个公共http/https/udp tracker（不含private/wss）。run4未能证明有效且候选少2。
已实现Bangumi公开搜索悬停评分/排名/tags（api.bgm.tv/v0/search/subjects POST keyword+filter type2，缓存bangumi-info.json；v0 comments/rating/interests端点实测404，旧subjects/12/comments也404，只有v0 subject detail和搜索可直连）。yuc表已含标题/星期/封面/更新时间。
计划调度每1.5s主动client.List刷新tasks；waves必须当前wave全部Settled才RemoveAll下一层；Job!=null永远SkipExisting；PlanSettled paused单集也算settled计skipped，不自动恢复；全局Paused停；冷启动无tasks时已有job等待不重加。
UI有下载计划对话框：范围/多部并发or逐部/最新集优先or最早/番剧顺序上下移/反转集序/跟随默认/开始替换结束；设置内蜜柑扩展默认false，yuc默认三源；还没重打Wizard。

请高推理后给最优先可执行改进（尤其如何在不破坏用户“最新集先并发”语义下把持续均速推到20，或证明源/无线物理限制；如何治理Garden-only弱新集；Bangumi评分/摘要/评论还值得如何低带宽使用）。请不要空泛建议重写。给关键数值/阈值/测试判据，最多5条，明确风险。
