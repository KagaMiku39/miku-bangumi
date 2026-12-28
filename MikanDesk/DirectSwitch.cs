partial class Desk {
    readonly DirectSwitchFiles switchFiles=new(Path.GetFullPath("direct-switch.v1"));
    readonly WeakRun weakRun=new();
    readonly DirectSwitchWatch switchWatch=new();
    readonly Dictionary<string,long> nextSwitchCheck=new();
    readonly SwitchSeedChecks switchSeeds=new(()=>Environment.TickCount64);
    DirectSwitchEngine? switchEngine;
    bool switchRunning;
    int switchEpoch;
    DirectSwitchEngine SwitchEngine=>switchEngine??=new(state,shadow,switchFiles,client,state.Save,SwitchWarning);
    void SwitchWarning(string message){
        Sync.Note(message);
        if(!quit&&!IsDisposed)status.Text=message;
    }
    internal static (bool Warning,string Message) SwitchFailure(Job job,Exception error){
        if(error is OperationCanceledException or TimeoutException)
            return (false,$"换源 · {job.Name} 第 {job.Episode} 集 · 检查超时，稍后复查");
        return (true,$"换源检查未完成 · {job.Name} 第 {job.Episode} 集 · "+error.GetType().Name);
    }
    void ResetSwitchWatch(bool lostPoll=false){
        switchEpoch++;switchWatch.Reset();weakRun.Reset();switchEngine?.InterruptSample(lostPoll);
    }
    bool SwitchAllowed(bool runningPlan=false)=>StableLink&&prefs.AutoSwitchWeakSource&&!quit&&!Disposing&&!IsDisposed&&!Paused&&
        !working&&!busy&&!directWorking&&!directPlanning&&!upgrading&&(runningPlan||!DirectPlanStore.Data.Active)&&
        applied?.Down==0&&!limitingDownload&&config.Choice!=Choice.Quiet&&checkAgain!=DateTime.MinValue;
    bool Subscribed(Job job,DirectSubscription? sub)=>sub!=null&&job.Name==sub.Title&&
        job.Key==sub.Id+"-"+job.Episode&&DirectStore.All.GetValueOrDefault(sub.Id)==sub&&
        !prefs.Unsubscribed.ContainsKey(sub.Id)&&!prefs.Requested.Contains(job.Key);

    bool Attached(Job job,DirectSubscription? sub){
        if(job.Origin==JobOrigin.AutoFollow)return Subscribed(job,sub);
        if(!SourceTrial.Supported(job)||job.Name.Length==0||job.Key!=IdOf(job.Key)+"-"+job.Episode)return false;
        var current=DirectStore.All.GetValueOrDefault(IdOf(job.Key));
        return current==sub&&(current==null?DirectId(job.Name)==IdOf(job.Key):current.Title==job.Name);
    }

    // Manual, paused, plan and limited-mode reads can also see the first bytes.
    // They can disqualify a task, but never advance its 120-second clock.
    void RememberDirectData(Transfer[] rows){
        try{
            var observed=rows.Where(DirectSwitchEngine.HasData).Select(t=>t.hash).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach(var job in state.Jobs.Values.Where(SourceTrial.Supported)){
                if(observed.Contains(job.Hash)||shadow.Outcomes.TryGetValue(job.Hash,out var o)&&(o.Bytes>0||o.FirstByteMs>=0))
                    switchFiles.RememberData(job.Hash);
            }
        }catch(Exception ex){
            ResetSwitchWatch();
            SwitchWarning("无法记录下载进度，已中断换源检查 · "+ex.GetType().Name);
        }
    }

    void ObserveSwitches(bool sampled,bool unrestricted){
        try{
            bool valid=sampled&&unrestricted&&SwitchAllowed(true);
            if(!switchRunning&&state.DirectSwitches.Values.Any(c=>c.AwaitingReceipt))SwitchEngine.ObserveReceipts(Host.Root,tasks,valid);
            if(!sampled){ResetSwitchWatch(lostPoll:true);return;}
            if(!valid&&!busy&&!directWorking)ResetSwitchWatch();
            long now=Environment.TickCount64;
            Job? ready=null;
            foreach(var job in state.Jobs.Values){
                if(!valid)break;
                if(!SourceTrial.Supported(job))continue;
                var task=tasks.GetValueOrDefault(job.Hash);
                bool zero=SwitchEngine.Zero(job,task);
                var sub=DirectStore.All.GetValueOrDefault(IdOf(job.Key));
                bool eligible=SourceTrial.Running(task)&&Attached(job,sub)&&SwitchEngine.Owned(job)&&
                    SwitchEngine.NextAttempt(job,DateTime.UtcNow)>0;
                switchWatch.Observe(job.Hash,eligible&&zero&&SourceTrial.Running(task),now);
                bool slow=weakRun.Observe(job.Hash,task,eligible&&SourceTrial.Weak(task,speeds.Live(job.Hash),prefs.SimplifiedFloor),now);
                if(eligible&&ready==null&&nextSwitchCheck.GetValueOrDefault(job.Key)<=now&&
                    (slow||switchWatch.Ready(job.Hash,now)&&DirectSwitchPolicy.CanSwitch(true,job,task,
                        shadow.Outcomes.GetValueOrDefault(job.Hash),Paused,working,false,0,false)))ready=job;
            }
            if(switchRunning||quit)return;
            var pending=state.DirectSwitches.Values.FirstOrDefault(s=>s.AwaitingReceipt&&tasks.ContainsKey(s.NewJob.Hash)&&tasks.ContainsKey(s.OldJob.Hash))
                ??state.DirectSwitches.Values.FirstOrDefault(s=>s.Pending());
            // The profile and startup sync may still be loading on the first poll.
            if(pending!=null&&(busy||working||directWorking||applied==null)&&!Paused)return;
            if(pending!=null||ready!=null)_=AdvanceSwitch(pending,ready,valid);
        }catch(Exception ex){
            ResetSwitchWatch();
            SwitchWarning("换源检查中断，请手动检查下载器和目录 · "+ex.GetType().Name);
        }
    }

    async Task AdvanceSwitch(DirectSwitch? pending,Job? ready,bool valid){
        switchRunning=true;
        var job=pending?.OldJob??ready!;
        var sub=DirectStore.All.GetValueOrDefault(IdOf(job.Key));
        var root=Host.Root;
        int epoch=switchEpoch;
        bool Allowed()=>valid&&epoch==switchEpoch&&root==Host.Root&&SwitchAllowed(true)&&Attached(job,sub);
        bool partial=weakRun.Ready(job.Hash,Environment.TickCount64);
        bool Ready()=>Allowed()&&(partial?weakRun.Ready(job.Hash,Environment.TickCount64):switchWatch.Ready(job.Hash,Environment.TickCount64))&&SwitchEngine.Owned(job);
        try{
            if(pending!=null){
                // Never wait for another writer while holding a stale list.
                if(!directSubmission.Wait(0))return;
                try{await SwitchEngine.Reconcile(root,pending,tasks.Values,Allowed);}
                finally{directSubmission.Release();}
                nextView=DateTime.MinValue;
                return;
            }
            if(!Ready())return;
            nextSwitchCheck[job.Key]=Environment.TickCount64+300000;
            using var budget=new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var index=await DirectAliases.Resolve(IdOf(job.Key),job.Name,budget.Token,BangumiInfo.GetForAliases);
            if(!Ready())return;
            if(job.MatchChinese&&index.ForeignSubject is {} subject){
                var details=await ForeignSearch.Detail(subject.Id,budget.Token);
                index=index.WithForeign(ForeignReleaseSearch.ReadNames(subject,details));
            }
            HashSet<string> rejected=new(StringComparer.OrdinalIgnoreCase);
            bool Unavailable(string hash)=>rejected.Contains(hash)||switchSeeds.Deferred(hash)||SwitchEngine.Used(tasks.Values,hash);
            DirectRelease? Pick(Transfer t,IReadOnlyList<DirectRelease> rows)=>DirectSwitchPolicy.Choose(
                job,t,index,rows,speeds.Bonus,Unavailable,measuredTrial:true);
            var result=await RecoveryCandidates(index,sub?.Query??DirectQuery(job.Name),job,budget.Token,
                rows=>!Ready()||!tasks.TryGetValue(job.Hash,out var current)||Pick(current,rows)!=null);
            if(!Ready()||!tasks.TryGetValue(job.Hash,out var old))return;
            if(result.Error.Length>0)Sync.Note($"换源 · {job.Name} 第 {job.Episode} 集 · 部分检索未完成");
            DirectRelease? Choose(Transfer t)=>Pick(t,result.Rows);
            var candidate=Choose(old);
            if(candidate==null){
                var same=result.Rows.Where(r=>r.Episode==job.Episode).ToArray();
                var other=same.Where(r=>r.Source=="NYAA"&&!job.Hash.Equals(r.Hash,StringComparison.OrdinalIgnoreCase)).ToArray();
                string reason=same.Length==0?"未匹配到同集":other.Length==0?"没有其他同集 NYAA 种子":
                    !other.Any(r=>r.Seeders>0)?"备选未报告做种":
                    other.Any(r=>switchSeeds.Deferred(r.Hash))?"已跳过近期校验失败的种子":"备选已占用、已尝试或未通过复核";
                Sync.Note($"换源 · {job.Name} 第 {job.Episode} 集 · {reason}，5 分钟后复查");
                return;
            }
            byte[] seed;
            while(true){
                try{
                    seed=await DirectHttp.GetByteArrayAsync(candidate.TorrentUrl,budget.Token);
                    switchSeeds.Validate(candidate,seed);
                    break;
                }catch(Exception e)when(e is System.Net.Http.HttpRequestException or IOException or InvalidDataException){
                    string failure=switchSeeds.Deferred(candidate.Hash)?"种子校验失败，15 分钟后可重试":"种子读取失败";
                    Sync.Note($"换源 · {job.Name} 第 {job.Episode} 集 · {candidate.Hash[..8]} {failure} · {e.GetType().Name}");
                    rejected.Add(candidate.Hash);
                    if(!Ready()||rejected.Count>=3||Choose(old) is not {} another)throw;
                    candidate=another;
                }
            }
            if(!Ready())return;
            await directSubmission.WaitAsync();
            try{
                if(!Ready())return;
                // Once reserved, the next UI poll deliberately retires the
                // stopwatch. Continue checking cancellation through Add.
                var rate=speeds.Live(job.Hash);
                if(partial&&rate==null)return;
                await SwitchEngine.Submit(root,job,candidate,seed,Allowed,
                    t=>Ready()&&(partial?SourceTrial.Weak(t,rate,prefs.SimplifiedFloor):DirectSwitchPolicy.ActiveZero(t))&&Choose(t)==candidate,
                    (long)((rate??0)*1048576),prefs.SimplifiedFloor);
                if(state.DirectSwitches.GetValueOrDefault(job.Key)?.Pending()==true)
                    Sync.Note($"换源试下 · {job.Name} 第 {job.Episode} 集 · {candidate.Title}");
            }finally{directSubmission.Release();}
        }catch(Exception ex){
            var failure=SwitchFailure(job,ex);
            if(failure.Warning)SwitchWarning(failure.Message);else Sync.Note(failure.Message);
        }finally{switchRunning=false;}
    }
}
