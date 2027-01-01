partial class Desk{
    async Task Work(Func<Task> action){
        if(working||busy||changingPause){status.Text="正在同步或处理其他任务，请稍后再试。";return;}
        ResetSwitchWatch();
        working=true;UpdateHead();
        try{
            if(switchRunning){
                await directSubmission.WaitAsync();
                directSubmission.Release();
            }
            await ConnectForQueue();
            tasks=(await client.List()).ToDictionary(t=>t.hash);
            await action();
        }catch(Exception ex){
            status.Text=ex is InvalidOperationException && ex.Message.StartsWith("提示")?ex.Message:Sync.Explain(ex);
            Sync.Note("任务操作 · "+status.Text);
        }finally{
            working=false;UpdateHead();nextView=DateTime.MinValue;Render();
        }
    }
    static bool Same(string a,string b)=>Path.TrimEndingDirectorySeparator(a).Equals(Path.TrimEndingDirectorySeparator(b),StringComparison.OrdinalIgnoreCase);
    static bool Stopped(Transfer t)=>t.state is "stoppedDL" or "pausedDL";
    static bool Active(Transfer t)=>t.progress<1&&!Stopped(t)&&t.state is not ("error" or "missingFiles");
    static string Reserve(Job j)=>Path.Combine(Path.Combine(Host.Root,".续传备份"),Downloader.Hashes([j.Hash]));
    bool Own(Job j,Transfer t)=>j.Hash==t.hash&&Same(j.Folder,t.save_path)&&!state.ExternalJobs.ContainsKey(j.Hash);
    internal static bool LoginResume(bool login,bool enabled,bool paused)=>login&&enabled&&paused;
    async Task ResumeAtLogin(bool login){
        try{
            // After a Windows restart qB may be closed even when the queue wasn't paused.
            if(!Paused){
                if(state.Jobs.Values.Any(j=>!j.Local&&!state.ExternalJobs.ContainsKey(j.Hash))&&!Downloader.Running()){
                    await ConnectForQueue();
                    nextView=DateTime.MinValue;
                }
                return;
            }
            if(LoginResume(login,login&&LoginShortcut.Enabled(),Paused))await ToggleDownloads(true);
            else await EnforcePause();
        }catch(Exception ex){Sync.Note("登录恢复失败 · "+Sync.Explain(ex));}
    }
    async Task RefreshControlsAfterChange(string[] hashes,bool stop){
        if(hashes.Length==0)return;
        for(int n=0;n<4;n++){
            if(n>0)await Task.Delay(100*n);
            tasks=(await client.List()).ToDictionary(t=>t.hash);
            if(!hashes.Any(h=>tasks.TryGetValue(h,out var t)&&t.progress<1&&Stopped(t)!=stop))break;
        }
    }
    // The stop endpoint can return before the new state is visible in torrents/info.
    internal static bool ShouldResume(Transfer t,HashSet<string> resume)=>
        resume.Contains(t.hash)&&t.progress<1&&t.state is not ("error" or "missingFiles");
    Task<string?> Dispatch(Job j,byte[] seed){
        if(!Enum.TryParse<ExternalKind>(prefs.Engine,out var kind)||!Enum.IsDefined(kind))return Task.FromResult<string?>(null);
        var result=External.Send(kind,j);
        if(!result.Launched)throw new IOException();
        return Task.FromResult<string?>(kind.ToString());
    }
    readonly record struct PlayOption(string Label,string Hint,bool Allowed=false,bool Complete=false);
    PlayOption StreamOption(Job? job,Transfer? t,bool playerReady){
        if(job!=null&&state.ExternalJobs.ContainsKey(job.Hash))return new("外部任务","外部任务不支持边下边看，请在对应客户端查看。");
        if(t==null)return new("待载入","下载任务尚未载入，请稍后重试或检查下载列表。");
        if(job==null||job.Local||!Own(job,t))return new("待检查","任务目录或归属不符，请检查下载列表。");
        if(job.MainVideo!=null||job.ExtraLabel!=null||job.Origin is JobOrigin.Supplement or JobOrigin.Bilingual)
            return new("待完成","补充片段或双语候选不支持边下边看，请下载完成后播放。");
        if(state.Replaced.ContainsKey(job.Key)||state.DirectSwitches.GetValueOrDefault(job.Key)?.Pending()==true)
            return new("换源中","换源期间不支持边下边看，请换源结束后重新选集。");
        if(Paused&&streams?.Has(job.Hash)!=true)return new("已暂停","已全部暂停，请先点「继续全部」再边下边看。");
        if(!Paused&&Stopped(t))return new("已暂停","请先在下载列表继续该任务。");
        if(t.state is "error" or "missingFiles")return new("任务异常","请在下载列表检查文件和任务状态。");
        if(t.state is "metaDL" or "forcedMetaDL")return new("等元数据","正在获取文件信息，请稍后再试。");
        if(!playerReady)return new("需换播放器","当前播放器不能可靠播放本机地址，请安装并选择 PotPlayer 或 VLC。");
        var label=streams?.Label(job.Hash)??"边下边看";
        if(Paused)return new("等待数据","已全部暂停，仅复用原边看会话。需要更多数据请点「继续全部」。",true);
        return new(label,$"{label} · 已下载 {t.progress:P1} · "+(label=="边下边看"?"选择播放后检查分片并缓冲":"可在下载列表停止边看"),true);
    }
    bool StreamPlayerReady()=>prefs.Player!="System"&&(testing||Host.CanStream(prefs.Player));
    internal Action<string>? PreviewPlayback=null;
    async Task<bool> Play(string hash,Job? clip=null){
        void Launch(string path){
            if(testing){PreviewPlayback?.Invoke(path);return;}
            Host.Play(path,prefs.Player,PlaybackPath.DefaultRoot,psi=>{
                using var player=System.Diagnostics.Process.Start(psi);
                TrackPlayer(hash,player,Path.GetFileName(path));
            });
        }
        try{
            if(clip?.Hash!=hash)clip=null;
            var selected=clip==null?null:state.Jobs.GetValueOrDefault(clip.Key);
            if(clip!=null&&(selected?.Hash!=hash||!Same(selected.Folder,clip.Folder))){
                status.Text="任务已更新，请重新打开选集。";return false;
            }
            var local=selected??state.Jobs.Values.FirstOrDefault(j=>j.Local&&string.Equals(j.Hash,hash,StringComparison.OrdinalIgnoreCase));
            if(local?.Local==true){
                string file=Path.Combine(local.Folder,local.FileName);
                if(!File.Exists(file)){status.Text="本地视频文件已不存在，请重新扫描下载目录。";return false;}
                Launch(file);return true;
            }
            var main=clip?.MainVideo!=null?clip:selected??state.Jobs.Values.FirstOrDefault(j=>j.Hash==hash&&j.MainVideo!=null);
            tasks.TryGetValue(hash,out var t);
            if(main!=null&&ReadyVideo(main,t)){Launch(Path.GetFullPath(Path.Combine(main.Folder,main.MainVideo!)));return true;}
            if(t?.state is "error" or "missingFiles"){status.Text="任务异常，请在下载列表检查文件和任务状态。";return false;}
            if(t==null||t.progress<1){
                // REQ-042: an unfinished owned qB task may enter same-machine
                // streaming; the player receives a loopback URL, never the
                // preallocated file itself.
                if(clip?.MainVideo!=null){status.Text="补充片段需等待下载完成后再播放。";return false;}
                var job=selected??state.Jobs.Values.FirstOrDefault(j=>j.Hash.Equals(hash,StringComparison.OrdinalIgnoreCase));
                var option=StreamOption(job,t,StreamPlayerReady());
                if(!option.Allowed){status.Text=option.Hint;return false;}
                var started=await Streams.Begin(hash,job!.Folder,existingOnly:Paused);
                status.Text=started.Message;
                nextView=DateTime.MinValue;Render();
                return started.Started;
            }
            await client.Play(t,Launch);return true;
        }catch{status.Text="没有找到已完成的视频，请打开下载目录检查。";return false;}
    }
    sealed class EpisodeRule(int last,bool latest,bool follow){
        internal int Last=>last;
        internal bool Latest=latest,Follow=follow;
    }
    void SavePlan(List<Episode> eps,HashSet<string> yes,Dictionary<string,EpisodeRule> rules){
        foreach(var (id,r) in rules){
            prefs.SetFollow(id,r.Last,r.Follow);
            if(r.Latest)prefs.LatestOnly.Add(id);else prefs.LatestOnly.Remove(id);
        }
        foreach(var e in eps){
            prefs.Requested.Remove(e.Key);
            if(e.Job==null&&yes.Contains(e.Key))prefs.Requested.Add(e.Key);
        }
        prefs.Save();
    }
    Task ApplySelection(List<Episode> eps,HashSet<string> yes,Dictionary<string,EpisodeRule> rules)=>Work(async()=>{
        if(BlockedByPause())return;
        var pauseItems=new List<string>();var startItems=new List<string>();
        foreach(var e in eps){
            if(rules[e.Id].Latest||e.Job is not {} j||!tasks.TryGetValue(e.Hash,out var t)||!Own(j,t))continue;
            if(!yes.Contains(e.Key)&&Active(t))pauseItems.Add(e.Hash);
            if(yes.Contains(e.Key)&&Stopped(t))startItems.Add(e.Hash);
        }
        if(pauseItems.Count>0)await client.PauseSet(pauseItems,true);
        if(Paused)return;
        if(startItems.Count>0)await client.PauseSet(startItems,false);
        SavePlan(eps,yes,rules);
        int fail=0,added=0;long space=new DriveInfo(Path.GetPathRoot(Host.Root)!).AvailableFreeSpace-(20L<<30)-tasks.Values.Sum(x=>x.amount_left);
        var todo=eps.Where(x=>yes.Contains(x.Key)&&x.Job==null).OrderBy(x=>x.Name).ThenBy(x=>x.Number).ToList();
        foreach(var (e,read) in SeedBatch.Ordered(todo,
            x=>tasks.ContainsKey(x.Hash)||state.Blocked.Contains(x.Id)||space<=0?null:x.Candidate?.Entry,Feed.Fetch,()=>Paused)){
            if(e.Candidate is not {} p||state.Blocked.Contains(e.Id)||state.Jobs.ContainsKey(e.Key))continue;
            try{
                status.Text=$"添加第 {e.Number} 集 · {e.Name}   ({added+fail+1}/{todo.Count})";
                var j=new Job(e.Key,e.Name,e.Number,e.Title,e.Hash,state.FolderFor(p.Series),Feed.ReleaseDay(p.Entry));
                if(tasks.TryGetValue(e.Hash,out var t)){
                    if(!Same(j.Folder,t.save_path))throw new FolderConflictException();
                }else{
                    if(space<=0){status.Text="下载盘需预留 20 GB，未添加的集数保留在待选列表。";return;}
                    var data=(await read).Require();
                    if(Paused)return;
                    var meta=TorrentGuard.Inspect(data,e.Hash);
                    if(space<meta.Size){status.Text="下载盘需预留 20 GB，未添加的集数保留在待选列表。";return;}
                    Directory.CreateDirectory(j.Folder);
                    Downloader.StoreSeed(j.Hash,data);
                    var sent=await Dispatch(j,data);
                    if(sent==null)await client.Add(data,j.Folder,e.Hash);
                    else state.ExternalJobs[e.Hash]=sent;
                    space-=meta.Size;
                }
                state.Jobs.Add(e.Key,j);
                state.Choices.Remove(e.Key);state.Pending.Remove(e.Key);state.Wait.Remove(e.Key);state.Save();added++;
            }catch(Exception ex){fail++;Sync.Note($"手动添加 · {e.Name} 第 {e.Number} 集 · "+Sync.Explain(ex));}
        }
        if(prefs.Requested.RemoveWhere(state.Jobs.ContainsKey)>0)prefs.Save();
        status.Text=$"新增 {added} 集，恢复 {startItems.Count} 集，暂停 {pauseItems.Count} 集。"+(fail>0?$"{fail} 集未添加，请查看同步记录。":"已保存追更设置。");
    });
    async Task Act(string action){
        var selected=Selected().OrderBy(j=>j.Name).ThenBy(j=>j.Episode).ToArray();
        if(action=="folder"&&selected.Length==0){OpenFolderMenu();return;}
        if(selected.Length==0){status.Text="请先在下载列表中选择剧集。";return;}
        var first=selected[0];
        if(action=="play"){if(selected.Length==1)await Play(first.Hash);else OpenSelection(true);return;}
        if(action=="leave"){
            var leaving=selected.Where(j=>streams?.Has(j.Hash)==true).Select(j=>j.Hash).Distinct().ToArray();
            if(leaving.Length==0){status.Text="所选任务不在边下边看模式。";return;}
            foreach(var hash in leaving)await Streams.Leave(hash,"已停止边看 · 不关闭播放器");
            nextView=DateTime.MinValue;Render();return;
        }
        if(action=="folder"||action=="copy"){
            try{
                bool switchedSeries=state.DirectSwitches.Values.Concat(state.PastTrials).Any(s=>s.Phase==DirectSwitchPhase.Switched&&IdOf(s.OldJob.Key)==IdOf(first.Key))||
                    state.Jobs.Values.Any(j=>j.ExtraLabel!=null&&IdOf(j.Key)==IdOf(first.Key));
                string path=first.Local||switchedSeries?first.Folder:state.FolderFor(new(IdOf(first.Key),"",first.Name));
                if(action=="copy"){Clipboard.SetText(path);status.Text="已复制本地目录。";}
                else Open(Directory.Exists(path)?path:Host.Root);
            }catch{status.Text="无法打开或复制该路径。";}return;
        }
        if(BlockedByPause())return;
        if(action=="external"){SendSelectedToClient(selected);return;}
        if(action=="change"){ChooseClient(selected);return;}
        await Work(async()=>{
            bool stop=action=="stop";
            var hashes=selected.Where(j=>tasks.TryGetValue(j.Hash,out var t)&&Own(j,t)&&
                (stop?Active(t):Stopped(t))).Select(j=>j.Hash).ToArray();
            if(BlockedByPause())return;
            if(hashes.Length>0)await client.PauseSet(hashes,stop);
            await RefreshControlsAfterChange(hashes,stop);
            status.Text=$"已{(stop?"暂停":"恢复")} {hashes.Length} 集。已完成、扩展任务或状态不匹配的集数会跳过。";
        });
    }
    void ChooseClient(Job[] selected){
        if(BlockedByPause())return;
        using var f=Dialog("更换所选任务的下载方式",594,340);
        Say(f,$"已选 {selected.Length} 集 · 跳过已完成的集数",25,16,540,36,true);
        var info=Say(f,"",25,112,540,127);
        var pick=EngineButtons(f,65,543,0,index=>info.Text=index switch{
            0=>"请先停止外部任务，再恢复内置进度。",
            1=>"迅雷可能需要确认目录或重新下载。\n"+selected[0].Folder,
            _=>"已下载部分会备份。请在比特彗星查看进度。"});
        Command(f,"复制目录",24,269,117,()=>{try{Clipboard.SetText(selected[0].Folder);}catch{info.Text="剪贴板忙，请重试。";}});
        Command(f,"取消",300,269,105,f.Close);
        Command(f,"确认切换",419,269,147,()=>{
            if(pick()>0&&!External.Installed((ExternalKind)(pick()-1))){info.Text="未检测到客户端，请先安装，再到「设置」定位程序。";return;}
            f.DialogResult=DialogResult.OK;
        },true);
        ScaleDialog(f);if(f.ShowDialog(this)!=DialogResult.OK)return;
        ExternalKind? target=pick()==0?null:(ExternalKind)(pick()-1);
        _=Work(async()=>{
            int sent=0,failed=0;
            foreach(var j in selected){
                if(BlockedByPause())return;
                try{
                    if(tasks.TryGetValue(j.Hash,out var t)&&t.progress==1)continue;
                    if(target==null){if(!state.ExternalJobs.ContainsKey(j.Hash))continue;await ReturnJob(j,t);}
                    else {
                        if(state.ExternalJobs.ContainsKey(j.Hash)||t==null||!Own(j,t))continue;
                        await Handoff(target.Value,j,t);
                    }
                    sent++;
                }catch(Exception ex){failed++;Sync.Note($"切换 · {j.Name} 第 {j.Episode} 集 · "+Sync.Explain(ex));}
            }
            status.Text=$"已处理 {sent} 集，跳过 {selected.Length-sent-failed} 集，失败 {failed} 集。"+(target!=null?"请在外部客户端确认任务和目录。":"请查看内置进度。");
        });
    }
    async Task Handoff(ExternalKind kind,Job j,Transfer t){
        _=External.Arguments(kind,j);
        bool resume=Active(t);
        if(!Stopped(t)){
            await client.Stop(j.Hash);
            for(int i=0;i<30;i++){
                if(i>0)await Task.Delay(250);
                t=(await client.List()).Single(x=>x.hash==j.Hash);
                if(!Own(j,t)||t.progress>=1)throw new InvalidOperationException("任务归属或状态已变化");
                if(Stopped(t))break;
                if(t.state is "error" or "missingFiles"&&i>=3)break;
            }
        }
        if(!Stopped(t))throw new InvalidOperationException("请先检查内置下载器的文件和目录");
        bool moved=false;
        try{
            if(t.progress>0||File.Exists(t.content_path+".!qB")||File.Exists(t.content_path)||Directory.Exists(t.content_path)){
                var reserved=Reserve(j);
                if(Directory.Exists(reserved)||Directory.CreateDirectory(Path.GetDirectoryName(reserved)!).Attributes.HasFlag(FileAttributes.ReparsePoint))throw new FolderConflictException();
                state.ExternalJobs[j.Hash]="Backup";state.Save();
                await client.Relocate(j.Hash,reserved);moved=true;
            }
            var result=External.Send(kind,j);
            if(!result.Launched)throw new IOException();
            state.ExternalJobs[j.Hash]=kind.ToString();state.Save();
        }catch{
            if(moved)await client.Relocate(j.Hash,j.Folder);
            var check=(await client.List()).First(x=>x.hash==j.Hash);
            if(Same(check.save_path,j.Folder)){
                state.ExternalJobs.Remove(j.Hash);state.Save();
                if(resume)await client.Start(j.Hash);
            }
            throw;
        }
    }
    async Task ReturnJob(Job j,Transfer? t){
        var folder=state.FolderFor(new Series(IdOf(j.Key),"",j.Name));
        var bytes=File.ReadAllBytes(Downloader.Cache(j.Hash));
        var files=TorrentGuard.Inspect(bytes,j.Hash).Files;
        foreach(var name in files){
            var path=Path.Combine(folder,name);
            if(File.Exists(path)||File.Exists(path+".!qB")||File.Exists(path+".bc!")||File.Exists(path+".td"))throw new FolderConflictException();
        }
        if(t==null)await client.Add(bytes,folder,j.Hash);
        else{
            if(!Same(t.save_path,folder)){
                if(!Same(t.save_path,Reserve(j))||!Stopped(t))throw new FolderConflictException();
                await client.Relocate(j.Hash,folder);
            }
            await client.Start(j.Hash);
        }
        state.ExternalJobs.Remove(j.Hash);state.Save();
    }
}
