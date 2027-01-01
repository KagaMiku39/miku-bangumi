partial class Desk {
    // Commit exactly one explicit choice. Never rewrite the follow plan or start a paused task.
    async Task<Job> QueueEpisode(DirectSubscription sub,Episode ep,Catalogue catalogue,CancellationToken token){
        if(PausedQueue)throw new InvalidOperationException("已全部暂停，请先继续下载");
        if(busy||working||directWorking||directPlanning||switchRunning||checkingSubscriptions||upgrading||changingPause)
            throw new InvalidOperationException("其他任务处理中，请稍后重试");
        int revision=pauseRevision;
        bool subscribed=DirectStore.All.ContainsKey(sub.Id);
        bool Cancelled()=>token.IsCancellationRequested||quit||IsDisposed||state.Blocked.Contains(sub.Id)||
            PausedQueue||revision!=pauseRevision||subscribed&&DirectStore.All.GetValueOrDefault(sub.Id)!=sub;
        void Check(){
            token.ThrowIfCancellationRequested();
            if(Cancelled())throw new InvalidOperationException("暂停或追番状态已变化，已停止添加");
        }
        Check();
        directWorking=true;
        try{
            UpdateDownloadControls();
            await ConnectForQueue();
            Check();
            tasks=(await client.List()).ToDictionary(t=>t.hash);
            Check();
            if(state.Jobs.TryGetValue(ep.Key,out var existing))return existing;
            string error=sub.LastError;
            try{
                if(state.DirectAddIntents.TryGetValue(ep.Key,out var pending)){
                    await ReconcileDirectAdd(sub,pending,Cancelled);
                }else{
                    if(DirectSwitchPolicy.Used(state,tasks.Values,ep.Hash))
                        throw new InvalidOperationException("资源已有任务，请检查下载列表");
                    if(ep.Candidate is {} candidate){
                        var job=new Job(ep.Key,ep.Name,ep.Number,ep.Title,ep.Hash,state.FolderFor(candidate.Series),Feed.ReleaseDay(candidate.Entry));
                        var data=await Feed.Fetch(candidate.Entry.Url).WaitAsync(token);
                        Check();
                        var meta=TorrentGuard.Inspect(data,ep.Hash);
                        if(new DriveInfo(Path.GetPathRoot(Host.Root)!).AvailableFreeSpace-(20L<<30)-tasks.Values.Sum(t=>t.amount_left)<meta.Size)
                            throw new InvalidOperationException("下载盘需预留 20 GB");
                        if(!Episodes().Any(e=>e.Key==ep.Key&&e.Candidate==candidate))
                            throw new InvalidOperationException("候选已更新，请重新同步");
                        Directory.CreateDirectory(job.Folder);
                        Downloader.StoreSeed(job.Hash,data);
                        await client.Add(data,job.Folder,ep.Hash);
                        state.Jobs.Add(ep.Key,job);
                        state.Choices.Remove(ep.Key);state.Pending.Remove(ep.Key);state.Wait.Remove(ep.Key);state.Save();
                    }else if(catalogue.Picks.TryGetValue(ep.Number,out var release)&&ep.Hash==release.Hash){
                        await AddDirectReleases(sub,[release],JobOrigin.DirectSelection,detached:!subscribed,userInitiated:true,
                            alternatives:catalogue.Rows,reconciled:true,cancelled:Cancelled);
                    }
                }
                Check();
                return state.Jobs.GetValueOrDefault(ep.Key)??throw new InvalidOperationException(
                    sub.LastError.Length>0?sub.LastError:"下载器尚未确认，请重试");
            }finally{sub.LastError=error;}
        }finally{
            directWorking=false;
            if(!IsDisposed)UpdateDownloadControls();
        }
    }

    async Task<Episode> AwaitEpisode(Episode ep,CancellationToken token){
        for(int i=0;i<20;i++){
            token.ThrowIfCancellationRequested();
            if(PausedQueue)break;
            var live=await client.List();
            token.ThrowIfCancellationRequested();
            tasks=live.ToDictionary(t=>t.hash);
            if(tasks.TryGetValue(ep.Hash,out var t)&&t.state is not ("metaDL" or "forcedMetaDL"))break;
            await Task.Delay(750,token);
        }
        return ep;
    }
}
