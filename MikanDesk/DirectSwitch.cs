partial class Desk {
    readonly DirectSwitchFiles switchFiles=new(Path.GetFullPath("direct-switch.v1"));
    readonly DirectSwitchWatch switchWatch=new();
    readonly Dictionary<string,long> nextSwitchCheck=new();
    DirectSwitchEngine? switchEngine;
    bool switchRunning;
    int switchEpoch;
    DirectSwitchEngine SwitchEngine=>switchEngine??=new(state,shadow,switchFiles,client,state.Save,SwitchWarning);
    void SwitchWarning(string message){
        Sync.Note(message);
        if(!quit&&!IsDisposed)status.Text=message;
    }
    void ResetSwitchWatch(){
        switchEpoch++;switchWatch.Reset();
    }
    bool SwitchAllowed()=>prefs.AutoSwitchWeakSource&&!quit&&!Disposing&&!IsDisposed&&!Paused&&
        !working&&!busy&&!directWorking&&!directPlanning&&!upgrading&&!DirectPlanStore.Data.Active&&
        applied?.Down==0&&!limitingDownload&&config.Choice!=Choice.Quiet&&checkAgain!=DateTime.MinValue;
    bool Subscribed(Job job,DirectSubscription? sub)=>sub!=null&&job.Name==sub.Title&&
        job.Key==sub.Id+"-"+job.Episode&&DirectStore.All.GetValueOrDefault(sub.Id)==sub&&
        !prefs.Unsubscribed.ContainsKey(sub.Id)&&!prefs.Requested.Contains(job.Key);

    // Manual, paused, plan and limited-mode reads can also see the first bytes.
    // They can disqualify a task, but never advance its 120-second clock.
    void RememberDirectData(Transfer[] rows){
        try{
            var observed=rows.Where(DirectSwitchEngine.HasData).Select(t=>t.hash).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach(var job in state.Jobs.Values.Where(j=>!j.Local&&j.Origin==JobOrigin.AutoFollow)){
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
            bool valid=sampled&&unrestricted&&SwitchAllowed();
            if(!valid)ResetSwitchWatch();
            long now=Environment.TickCount64;
            Job? ready=null;
            foreach(var job in state.Jobs.Values){
                if(!valid)break;
                if(job.Local||job.Origin!=JobOrigin.AutoFollow)continue;
                var task=tasks.GetValueOrDefault(job.Hash);
                bool zero=SwitchEngine.Zero(job,task);
                var sub=DirectStore.All.GetValueOrDefault(IdOf(job.Key));
                bool eligible=zero&&Subscribed(job,sub)&&SwitchEngine.Owned(job)&&
                    !state.DirectSwitches.ContainsKey(job.Key)&&!switchFiles.Attempted(job);
                switchWatch.Observe(job.Hash,eligible,now);
                if(eligible&&ready==null&&switchWatch.Ready(job.Hash,now)&&nextSwitchCheck.GetValueOrDefault(job.Key)<=now&&
                    DirectSwitchPolicy.CanSwitch(true,job,task,shadow.Outcomes.GetValueOrDefault(job.Hash),Paused,working,
                        DirectPlanStore.Data.Active,0,false))ready=job;
            }
            if(switchRunning||quit)return;
            var pending=state.DirectSwitches.Values.FirstOrDefault(s=>s.Pending());
            if(!sampled){
                if(pending!=null&&Downloader.Running())SwitchEngine.Uncertain(pending,"下载器列表读取失败");
                return;
            }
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
        bool Allowed()=>valid&&epoch==switchEpoch&&root==Host.Root&&SwitchAllowed()&&Subscribed(job,sub);
        bool Ready()=>Allowed()&&switchWatch.Ready(job.Hash,Environment.TickCount64)&&SwitchEngine.Owned(job);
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
            var index=await DirectAliases.Resolve(sub!.Id,sub.Title,budget.Token,BangumiInfo.GetForAliases);
            if(!Ready())return;
            var result=await Releases.Find(index,sub.Query,job.Episode-1,budget.Token);
            if(!Ready()||!tasks.TryGetValue(job.Hash,out var old))return;
            DirectRelease? Choose(Transfer t)=>DirectSwitchPolicy.Choose(job,t,index,result.Rows,speeds.Bonus,
                h=>SwitchEngine.Used(tasks.Values,h),
                r=>speeds.Live(job.Hash) is double current&&DirectSpeeds.Beats(current,speeds.Estimate(r),r.Score/100,prefs.SimplifiedFloor));
            var candidate=Choose(old);
            if(candidate==null)return;
            var seed=await DirectHttp.GetByteArrayAsync(candidate.TorrentUrl,CancellationToken.None);
            if(!Ready())return;
            await directSubmission.WaitAsync();
            try{
                if(!Ready())return;
                // Once reserved, the next UI poll deliberately retires the
                // stopwatch. Continue checking cancellation through Add.
                await SwitchEngine.Submit(root,job,candidate,seed,Allowed,t=>Ready()&&Choose(t)==candidate);
            }finally{directSubmission.Release();}
        }catch(Exception ex){
            SwitchWarning($"换源检查未完成 · {job.Name} 第 {job.Episode} 集 · "+ex.GetType().Name);
        }finally{switchRunning=false;}
    }
}
