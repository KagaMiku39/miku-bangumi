请做一次单轮只读代码审查，只依据下面片段，返回不超过1200字中文建议；不要调用工具或假定能读其他文件。

项目：米库追番0.3.9，DSH主控。目标：yuc.wiki直接追番；NYAA+动漫花园+AnimeGarden聚合；同一集多源只选一个最优版本；速度第一但繁中是语言底线，1080p默认不下4K；最新全速总速尽量>=10MiB/s；UI流畅。

现候选效用（DirectRelease: Source,Seeders,Score,Size）：
double language=tier>=3?18:tier==2?10:0; // 纯简中/双语/繁中
double quality=Math.Min(8,r.Score%100)*0.15;
double swarmConfidence=r.Source=="NYAA"?0:-5; // DMHY/AnimeGarden-only无seeders
double sizeCost=r.Size>=100MiB?clamp(log2(r.Size/(400MiB))*1.2,-1,4):0;
return Seeders+language+quality+swarmConfidence-sizeCost;
Best：效用+DirectSpeeds.Bonus(group)，再Score，再Size。
实际一次全新UI验收：Plan选中5部新集（含AnimeGarden独有FX12 Nix-Raws 846MB、脑洞10 1300MB、AnimeGarden/大体积名侦探45 1157MB，替代了更早NYAA/FLsnow 622MB）。60秒30次总速：均2.774、峰4.722MiB/s，5任务。历史单任务高做种曾峰值10.92MiB/s；旧3源前首波总速峰16.78MiB/s。AnimeGarden无seeders，DMHY也常无seeders；NYAA同hash合并保留seeders。
DirectSpeeds：下载中3%-95%采样每hash8次，按首个[]组名近6次平均；Bonus=clamp((avgRate-2)*2,-4,6)，同组>=2个hash才生效；仅全速时Observe；磁盘direct-speeds.json。

计划推进：
SkipExisting(job,task)=>job!=null || task!=null&&(progress>=1||Stopped(task));
启动计划先按用户范围检索每部来源、ChooseEpisodes按Episode分组选Best、BuildQueue剔除SkipExisting、先剔除完成再连续编号Wave。
Advance每1.5s：waves取min Wave current；已有state.Job不重加；加缺失候选；PlanSettled=failed||job!=null&&(job.Local||task!=null&&(progress>=1||Stopped(task)))；current全Settled才RemoveAll进入下一层；全局Paused时直接return；单集暂停算Settled计入Skipped，保留任务不重排。冷启动tasks未加载时已有Job等待、不重加。

请重点回答：
1) 这个混合效用是否合理？Nyaa seeders是否被AnimeGarden未知swarm/大体积正确降权？如何校准语言分、来源-5、尺寸cost，避免“多源反而选到更慢的独有版本”，又仍能补NYAA没有的新集？
2) DirectSpeeds组名/样本偏置、是否应将实测吞吐接回源选择；给可落地的稳健权重，不要只追求漂亮峰值。
3) 计划暂停/冷启动推进有无隐藏bug（并发、残留、计数、已完成/暂停混用）。
4) 对速度优先的UI/架构最多3条建议（当前软件已相当复杂，别建议重写）。
