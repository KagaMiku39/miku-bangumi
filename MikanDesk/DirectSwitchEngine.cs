// Serialized on the UI thread by directSubmission. No Start, retry, delete
// or relocation path. Only this process's acknowledged Add can lead to Stop.
sealed class DirectSwitchEngine(State state,DirectShadow shadow,DirectSwitchFiles files,Downloader client,
    Action save,Action<string> warn){
    readonly HashSet<string> live=new();
    static bool Equal(string a,string b)=>StringComparer.OrdinalIgnoreCase.Equals(a,b);
    internal bool Owned(Job job)=>!state.DownloadsPaused&&!job.Local&&job.Origin==JobOrigin.AutoFollow&&
        state.Jobs.GetValueOrDefault(job.Key)==job&&!state.ExternalJobs.ContainsKey(job.Hash)&&
        !state.AutomaticOrder.Contains(job.Hash,StringComparer.OrdinalIgnoreCase)&&
        !state.Blocked.Contains(job.Key.Split('-')[0])&&!state.Upgrades.ContainsKey(job.Key)&&
        !state.Replaced.ContainsKey(job.Key)&&state.Jobs.Values.Count(j=>Equal(job.Hash,j.Hash))==1;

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
    internal void Uncertain(DirectSwitch change,string message)=>Report(change with{Phase=DirectSwitchPhase.Uncertain},message);

    internal async Task Submit(string root,Job old,DirectRelease release,byte[] seed,Func<bool> allowed,
        Func<Transfer,bool> stillBetter){
        bool Ready()=>allowed()&&Owned(old)&&!state.DirectSwitches.ContainsKey(old.Key)&&!files.Attempted(old);
        if(!Ready()||release.Source!="NYAA"||release.Seeders<5||release.Episode!=old.Episode||
            Equal(old.Hash,release.Hash))return;
        var meta=TorrentGuard.Inspect(seed,release.Hash);
        string folder=DirectSwitchFiles.Folder(root,old,release.Hash);
        var next=old with{Title=release.Title,Hash=release.Hash,Folder=folder,Size=meta.Size,FileName=""};
        if(!await client.UnrestrictedDownload()||!Ready())return;
        var list=await client.List();
        var task=list.SingleOrDefault(t=>Equal(t.hash,old.Hash));
        if(!Zero(old,task)||!Ready()||
            !DirectSwitchPolicy.CanSwitch(true,old,task,shadow.Outcomes.GetValueOrDefault(old.Hash),
                state.DownloadsPaused,false,false,0,Used(list,next.Hash))||
            !stillBetter(task!)||!Free(folder,list,next.Hash)||
            state.Jobs.Values.Any(j=>DirectSwitchFiles.Overlaps(j.Folder,folder)))return;

        var change=new DirectSwitch(old,next,DirectSwitchPhase.Prepared,DateTime.UtcNow);
        try{
            files.Reserve(change);
            Record(change);
            DirectSwitchFiles.CreateExclusive(folder);
            if(!allowed()||!Owned(old)||!DirectSwitchFiles.Same(DirectSwitchFiles.Folder(root,old,next.Hash),folder))
                throw new OperationCanceledException();
            await client.Add(seed,folder,next.Hash);
            if(!allowed()||!Owned(old))throw new OperationCanceledException();
            Record(change with{Phase=DirectSwitchPhase.Submitted});
            live.Add(old.Key);
        }catch(Exception ex){Uncertain(change,"提交未确认 "+ex.GetType().Name);}
    }

    // Reconcile exclusively from a fresh complete list. Never replay an
    // interrupted mutation. Verified on disk is not evidence on its own.
    internal async Task Reconcile(string root,DirectSwitch change,IReadOnlyCollection<Transfer> list,Func<bool> allowed){
        var old=change.OldJob;var next=change.NewJob;
        if(!change.Pending()||state.DirectSwitches.GetValueOrDefault(old.Key)!=change)return;
        bool local=live.Contains(old.Key);
        try{
            var previous=list.SingleOrDefault(t=>Equal(t.hash,old.Hash));
            var current=list.SingleOrDefault(t=>Equal(t.hash,next.Hash));
            if(!Zero(old,previous)||!allowed()||!Owned(old)||next.Origin!=JobOrigin.AutoFollow||next.Local||
                old.Episode!=next.Episode||!files.Matches(change)||current==null||
                !DirectSwitchFiles.Same(DirectSwitchFiles.Folder(root,old,next.Hash),next.Folder)||
                !DirectSwitchFiles.Isolated(next,current)||!Free(next.Folder,list,next.Hash)||
                state.Jobs.Values.Any(j=>Equal(j.Hash,next.Hash)||DirectSwitchFiles.Overlaps(j.Folder,next.Folder))||
                state.ExternalJobs.ContainsKey(next.Hash)||current.dl_limit is not (0 or -1)){
                Uncertain(change,"任务、路径或运行条件已变化");return;
            }
            if(current.state is not ("downloading" or "forcedDL")||current.downloaded<=0||
                !(current.progress>=0&&current.progress<1)){
                if(current.state is ("downloading" or "forcedDL" or "stalledDL" or "queuedDL" or "checkingDL")&&
                    DateTime.UtcNow-change.AttemptUtc<TimeSpan.FromMinutes(5))return;
                Uncertain(change,"新任务未确认正常下载");return;
            }
            Record(change with{Phase=DirectSwitchPhase.Verified});
            if(!allowed()||!Owned(old))throw new OperationCanceledException();
            state.Jobs[old.Key]=next;
            try{Record(change with{Phase=DirectSwitchPhase.Switched});}
            catch{state.Jobs[old.Key]=old;throw;}
        }catch(Exception ex){Uncertain(change,"核对未完成 "+ex.GetType().Name);return;}

        // The commit point has passed. Failures below are warnings only.
        live.Remove(old.Key);
        var committed=state.DirectSwitches[old.Key];
        try{
            shadow.Supersede(old,next,DateTime.UtcNow);
            if(!local||!allowed()){Report(committed,"已切换跟踪，未自动停止旧任务");return;}
            await client.Stop(old.Hash);
        }catch(Exception ex){Report(committed,"已切换跟踪，旧任务停止未确认 "+ex.GetType().Name);}
    }
}
