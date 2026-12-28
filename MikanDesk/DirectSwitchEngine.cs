// Serialized by directSubmission. Never delete either copy. Only an acknowledged
// trial in this process may stop the original. A lost reply can only retire
// the trial, after a fresh list confirms its hash, exclusive path and journal.
sealed class DirectSwitchEngine(State state,DirectShadow shadow,DirectSwitchFiles files,Downloader client,
    Action save,Action<string> warn,Func<long>? clock=null){
    readonly SourceTrial comparison=new();
    bool promoted;
    readonly WeakRun absent=new();
    // Observe only the complete authenticated qB listing. Missing data or
    // a restart resets the clock. A different hash may be tried after cooldown.
    internal void ObserveReceipts(string root,IReadOnlyDictionary<string,Transfer> rows,bool valid){
        if(!valid){absent.Reset();return;}
        foreach(var change in state.DirectSwitches.Values.Where(c=>c.AwaitingReceipt).ToArray()){
            var old=change.OldJob;var next=change.NewJob;
            var original=rows.GetValueOrDefault(old.Hash);
            if(!absent.Observe(next.Hash,original,Owned(old)&&SourceTrial.Running(original)&&
                !rows.ContainsKey(next.Hash)&&DirectSwitchFiles.Same(old.Folder,original!.save_path),
                clock?.Invoke()??Environment.TickCount64))continue;
            if(!files.Matches(change)||!DirectSwitchFiles.Same(DirectSwitchFiles.Folder(root,old,next.Hash),next.Folder)||
                !DirectSwitchFiles.EmptyTrial(next.Folder)||state.ExternalJobs.ContainsKey(next.Hash)||
                state.Jobs.Values.Any(j=>Equal(j.Hash,next.Hash)||DirectSwitchFiles.Overlaps(j.Folder,next.Folder))||
                !Free(next.Folder,rows.Values,next.Hash))continue;
            Record(change with{AwaitingReceipt=false,Phase=DirectSwitchPhase.KeptOriginal,LastError="连续三分钟未见备选，保留原任务"});
            warn($"换源 · {old.Name} 第 {old.Episode} 集 · 备选未入队，保留原任务，稍后尝试其他来源");
        }
    }
    bool missedPoll;
    long? recoveryUntil;
    internal void InterruptSample(bool lostPoll=false){
        comparison.Reset();absent.Reset();
        if(lostPoll&&live.Count>0)missedPoll=true;
    }
    readonly HashSet<string> live=new();
    static bool Equal(string a,string b)=>StringComparer.OrdinalIgnoreCase.Equals(a,b);
    internal bool Owned(Job job)=>!state.DownloadsPaused&&SourceTrial.Supported(job)&&
        state.Jobs.GetValueOrDefault(job.Key)==job&&!state.ExternalJobs.ContainsKey(job.Hash)&&
        !state.Blocked.Contains(job.Key.Split('-')[0])&&!state.Upgrades.ContainsKey(job.Key)&&
        !state.Replaced.ContainsKey(job.Key)&&state.Jobs.Values.Count(j=>Equal(job.Hash,j.Hash))==1;

    // A second trial requires an acknowledged decision, the current mapping,
    // and a new journal slot. Unconfirmed operations never auto-replay.
    internal int NextAttempt(Job job,DateTime now){
        if(!state.DirectSwitches.TryGetValue(job.Key,out var last))return files.Attempted(job)?0:1;
        if(last.Attempt>=3||now-last.AttemptUtc<TimeSpan.FromMinutes(5)||
            last.Phase==DirectSwitchPhase.Switched&&last.LastError.Length>0)return 0;
        Job? expected=last.Phase switch{
            DirectSwitchPhase.KeptOriginal=>last.OldJob,
            DirectSwitchPhase.Switched=>last.NewJob,
            _=>null
        };
        if(expected==null||!Equal(job.Hash,expected.Hash)||!DirectSwitchFiles.Same(job.Folder,expected.Folder)||
            !files.Matches(last)||files.Attempted(job,last.Attempt+1))return 0;
        return last.Attempt+1;
    }
    internal static bool HasData(Transfer task)=>task.downloaded>0||task.progress>0||task.completed>0||task.downloaded_session>0;
    internal bool Zero(Job job,Transfer? task){
        if(task==null||!Equal(job.Hash,task.hash))return false;
        if(HasData(task)||
            shadow.Outcomes.TryGetValue(job.Hash,out var outcome)&&(outcome.Bytes>0||outcome.FirstByteMs>=0)){
            files.RememberData(job.Hash);
            return false;
        }
        return DirectSwitchPolicy.ActiveZero(task)&&!files.HadData(job.Hash)&&DirectSwitchFiles.Same(job.Folder,task.save_path);
    }
    internal bool Used(IEnumerable<Transfer> tasks,string hash)=>DirectSwitchPolicy.Used(state,tasks,hash)||files.Used(hash);
    static bool Free(string folder,IEnumerable<Transfer> all,string hash)=>all.All(t=>Equal(t.hash,hash)||
        !DirectSwitchFiles.Overlaps(folder,t.save_path)&&!DirectSwitchFiles.Overlaps(folder,t.content_path));
    void Record(DirectSwitch change){
        state.DirectSwitches[change.OldJob.Key]=change;
        save();
    }
    void Report(DirectSwitch change,string message){
        live.Remove(change.OldJob.Key);
        try{Record(change with{LastError=message});}
        catch(Exception ex){message+="，状态保存失败 "+ex.GetType().Name;}
        warn($"换源 · {change.OldJob.Name} 第 {change.OldJob.Episode} 集 · {message}，请手动检查内置下载器");
    }
    internal void Uncertain(DirectSwitch change,string message)=>Report(change with{Phase=DirectSwitchPhase.Uncertain,AwaitingReceipt=false},message);

    internal async Task Submit(string root,Job old,DirectRelease release,byte[] seed,Func<bool> allowed,
        Func<Transfer,bool> stillBetter,long? baseline=null,int floor=3){
        int attempt=NextAttempt(old,DateTime.UtcNow);
        bool Ready()=>attempt>0&&allowed()&&Owned(old)&&NextAttempt(old,DateTime.UtcNow)==attempt;
        if(!baseline.HasValue&&state.AutomaticOrder.Contains(old.Hash,StringComparer.OrdinalIgnoreCase))return;
        if(!Ready()||release.Source!="NYAA"||release.Seeders<(baseline.HasValue?1:5)||release.Episode!=old.Episode||
            Equal(old.Hash,release.Hash))return;
        var meta=TorrentGuard.Inspect(seed,release.Hash,selective:true);
        var wanted=Desk.EpisodeFiles(release,meta.Files);
        string folder=DirectSwitchFiles.Folder(root,old,release.Hash);
        var next=old with{Title=release.Title,Hash=release.Hash,Folder=folder,Size=meta.Size,FileName="",MatchChinese=release.Sidecar,SubtitleGroup=null,SubtitleLanguage=null};
        if(!await client.UnrestrictedDownload()||!Ready())return;
        var list=await client.List();
        var task=list.SingleOrDefault(t=>Equal(t.hash,old.Hash));
        bool partial=baseline.HasValue&&SourceTrial.Weak(task,baseline.Value/1048576d,floor);
        if(task==null||!DirectSwitchFiles.Same(old.Folder,task.save_path)||!Ready()||Used(list,next.Hash)||
            !partial&&(!Zero(old,task)||!DirectSwitchPolicy.CanSwitch(true,old,task,shadow.Outcomes.GetValueOrDefault(old.Hash),
                state.DownloadsPaused,false,false,0,false))||
            !stillBetter(task)||!Free(folder,list,next.Hash)||
            state.Jobs.Values.Any(j=>DirectSwitchFiles.Overlaps(j.Folder,folder)))return;

        int oldTier=old.MatchChinese?3:Feed.Analyze(old.Title).score/100,newTier=release.Score/100;
        var change=new DirectSwitch(old,next,DirectSwitchPhase.Prepared,DateTime.UtcNow){
            Attempt=attempt,OriginalRate=Math.Max(baseline??0,task.dlspeed),Partial=partial,Floor=floor,
            LowerTier=newTier<oldTier?newTier:0
        };
        comparison.Reset();promoted=false;missedPoll=false;recoveryUntil=null;
        bool sent=false;
        try{
            files.Reserve(change);
            if(state.DirectSwitches.TryGetValue(old.Key,out var prior))state.PastTrials.Add(prior);
            Record(change);
            DirectSwitchFiles.CreateExclusive(folder);
            if(!allowed()||!Owned(old)||!DirectSwitchFiles.Same(DirectSwitchFiles.Folder(root,old,next.Hash),folder))
                throw new OperationCanceledException();
            sent=true;
            if(wanted==null)await client.Add(seed,folder,next.Hash);
            else{
                await client.AddSelection(seed,folder,next.Hash,wanted);
                if(!allowed()||!Owned(old))throw new OperationCanceledException();
                await client.Start(next.Hash);
            }
            live.Add(old.Key);
            Record(change with{Phase=DirectSwitchPhase.Submitted});
        }catch(Exception ex){
            // Never resend a possibly successful Add. A late receipt does not block other episodes.
            Report(change with{Phase=DirectSwitchPhase.Uncertain,AwaitingReceipt=sent},"提交未确认 "+ex.GetType().Name);
        }
    }

    // Reconcile exclusively from a fresh complete list. Never replay an
    // interrupted mutation. Verified on disk is not evidence on its own.
    internal async Task Reconcile(string root,DirectSwitch change,IReadOnlyCollection<Transfer> list,Func<bool> allowed){
        var old=change.OldJob;var next=change.NewJob;
        if((!change.Pending()&&!change.AwaitingReceipt)||state.DirectSwitches.GetValueOrDefault(old.Key)!=change)return;
        bool local=live.Contains(old.Key);
        // Completion reads share the comparison deadline. Only a successful
        // poll below can grant an extension, never a failed read.
        bool Expired(long now)=>DateTime.UtcNow-change.AttemptUtc>=TimeSpan.FromMinutes(3)&&
            !(local&&now<recoveryUntil);
        try{
            var previous=list.SingleOrDefault(t=>Equal(t.hash,old.Hash));
            var current=list.SingleOrDefault(t=>Equal(t.hash,next.Hash));
            // qB can acknowledge a POST or accept connections before its full
            // torrent list is visible. Wait passively without taking the trial slot.
            if(previous==null||current==null){
                if(change.AwaitingReceipt)return;
                if(change.Phase==DirectSwitchPhase.Submitted){
                    Report(change with{Phase=DirectSwitchPhase.Uncertain,AwaitingReceipt=true},"等待下载器列出原任务与备选");
                    return;
                }
            }
            // Reading file metadata may span a disconnect. Recheck both
            // transfers after that await, before deciding which one to keep.
            (string Name,long Size)? video=null;
            if(current is {progress:1,amount_left:0}&&!change.AwaitingReceipt&&allowed()&&Owned(old)){
                try{
                    video=await client.TrialVideo(next.Hash);
                    list=await client.List();
                }catch(Exception ex)when(ex is System.Net.Http.HttpRequestException or TaskCanceledException or IOException){
                    InterruptSample();
                    if(!Expired(clock?.Invoke()??Environment.TickCount64))return;
                    throw;
                }
                if(state.DirectSwitches.GetValueOrDefault(old.Key)!=change)return;
                previous=list.SingleOrDefault(t=>Equal(t.hash,old.Hash));
                current=list.SingleOrDefault(t=>Equal(t.hash,next.Hash));
            }
            if(previous==null||!DirectSwitchFiles.Same(old.Folder,previous.save_path)||next.Origin!=old.Origin||next.Local||
                old.Episode!=next.Episode||!files.Matches(change)||current==null||
                !DirectSwitchFiles.Same(DirectSwitchFiles.Folder(root,old,next.Hash),next.Folder)||
                !DirectSwitchFiles.Isolated(next,current)||!Free(next.Folder,list,next.Hash)||
                state.Jobs.Values.Any(j=>Equal(j.Hash,next.Hash)||DirectSwitchFiles.Overlaps(j.Folder,next.Folder))||
                state.ExternalJobs.ContainsKey(next.Hash)||state.DirectAddIntents.Values.Any(i=>Equal(i.Release.Hash,next.Hash))||
                current.dl_limit is not (0 or -1)){
                Uncertain(change,"任务、路径或运行条件已变化");return;
            }
            async Task Keep(string reason){
                if(!local&&(state.Jobs.GetValueOrDefault(old.Key)!=old||state.ExternalJobs.ContainsKey(old.Hash)||
                    !SourceTrial.Supported(old)||change.Phase==DirectSwitchPhase.Prepared)){
                    Uncertain(change,reason);return;
                }
                if(current.progress<1){
                    if(current.state is "downloading" or "stalledDL" or "queuedDL" or "checkingDL" or "metaDL" or "checkingResumeData")
                        await client.Stop(next.Hash);
                    else if(current.state is not ("pausedDL" or "stoppedDL")){
                        Uncertain(change,reason);return;
                    }
                }
                live.Remove(old.Key);
                Record(change with{Phase=DirectSwitchPhase.KeptOriginal,LastError=reason,AwaitingReceipt=false});
                warn($"换源 · {old.Name} 第 {old.Episode} 集 · {reason}，保留原版");
            }
            if(change.AwaitingReceipt){await Keep("已核实延迟提交的备选");return;}
            if(!allowed()||!Owned(old)||previous.progress>=1||previous.dl_limit>0||
                previous.state is not ("downloading" or "stalledDL" or "metaDL" or "queuedDL")||
                !change.Partial&&HasData(previous)&&previous.dlspeed>=change.Floor*1048576L){
                await Keep("原任务或运行条件变化");return;
            }
            if(current.progress<1&&current.state is not ("downloading" or "stalledDL" or "queuedDL" or "checkingDL" or "checkingResumeData")){
                await Keep("备选任务不可用");return;
            }
            if(!local&&change.Phase==DirectSwitchPhase.Submitted&&current.state=="queuedDL"&&
                state.AutomaticOrder.Count>0&&state.Jobs.GetValueOrDefault(old.Key)==old){
                promoted=false;
                live.Add(old.Key);local=true;
            }
            if(current.state=="queuedDL"&&!promoted&&local&&current.priority>0&&
                DateTime.UtcNow-change.AttemptUtc<TimeSpan.FromMinutes(3)){
                comparison.Reset();
                if(state.AutomaticOrder.Count==0){
                    promoted=true;
                    await client.Prioritize(next.Hash);
                    return;
                }
                // A manual order gives the trial at most the original's slot.
                // Move only this hash, then re-read the queue on the next poll.
                if(previous.priority>0&&previous.state!="queuedDL"&&current.priority>previous.priority){
                    int steps=Math.Min(6,current.priority-previous.priority);
                    for(int i=0;i<steps&&allowed()&&Owned(old);i++)
                        await client.StepPriority(next.Hash,true);
                    promoted=steps==current.priority-previous.priority;
                    return;
                }
            }
            // A disconnect near the deadline must leave time for a fresh
            // comparison. Grant at most one bounded extension per live trial.
            long now=clock?.Invoke()??Environment.TickCount64;
            var age=DateTime.UtcNow-change.AttemptUtc;
            if(missedPoll&&local&&age>=TimeSpan.FromMinutes(3)-TimeSpan.FromMilliseconds(SourceTrial.WindowMs))
                recoveryUntil??=now+SourceTrial.WindowMs+10000;
            missedPoll=false;
            if(!comparison.Wins(change,previous,current,now)){
                if(Expired(now))
                    await Keep("备选没有明显提速或无法更早完成");
                return;
            }
            if(current.progress==1&&!DirectSwitchFiles.Complete(next,current,video)){
                await Keep("备选文件未就绪");return;
            }
            Record(change with{Phase=DirectSwitchPhase.Verified});
            if(!allowed()||!Owned(old))throw new OperationCanceledException();
            var position=state.AutomaticOrder.FindIndex(h=>Equal(h,old.Hash));
            if(position>=0)state.AutomaticOrder[position]=next.Hash;
            state.Jobs[old.Key]=next;
            try{Record(change with{Phase=DirectSwitchPhase.Switched});}
            catch{state.Jobs[old.Key]=old;if(position>=0)state.AutomaticOrder[position]=old.Hash;throw;}
        }catch(Exception ex){Uncertain(change,"核对未完成 "+ex.GetType().Name);return;}

        // The commit point has passed. Failures below are warnings only.
        live.Remove(old.Key);
        var committed=state.DirectSwitches[old.Key];
        try{
            shadow.Supersede(old,next,DateTime.UtcNow);
            if(!local||!allowed()){Report(committed,"已切换跟踪，未自动停止旧任务");return;}
            await client.Stop(old.Hash);
            warn($"换源 · {old.Name} 第 {old.Episode} 集 · 已切换到更快的同集版本，原文件保留");
        }catch(Exception ex){Report(committed,"已切换跟踪，旧任务停止未确认 "+ex.GetType().Name);}
    }
}
