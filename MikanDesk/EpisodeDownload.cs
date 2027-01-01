partial class Desk {
    bool submittingDetail;
    async Task SubmitCandidate(Job job,Func<Task> send){
        // Persist the Mikan candidate (key, hash and series) before dispatch.
        // The dialog lifetime no longer owns this receipt or its reconciliation.
        state.Save();
        try{await send();}
        catch(Exception ex)when(ex is System.Net.Http.HttpRequestException or IOException or TimeoutException or OperationCanceledException){
            if(!(await client.List()).Any(t=>Own(job,t)))throw;
        }
    }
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
        submittingDetail=directWorking=true;
        try{
            UpdateDownloadControls();
            await ConnectForQueue();
            Check();
            tasks=(await client.List().WaitAsync(token)).ToDictionary(t=>t.hash);
            Check();
            if(state.Jobs.TryGetValue(ep.Key,out var existing))return existing;
            string error=sub.LastError;
            try{
                if(state.DirectAddIntents.TryGetValue(ep.Key,out var pending)){
                    await ReconcileDirectAdd(sub,pending,Cancelled);
                }else{
                    var live=tasks.Values.FirstOrDefault(t=>t.hash.Equals(ep.Hash,StringComparison.OrdinalIgnoreCase));
                    if(DirectSwitchPolicy.Used(state,[],ep.Hash)||live!=null&&ep.Candidate==null)
                        throw new InvalidOperationException("资源已有任务，请检查下载列表");
                    if(ep.Candidate is {} candidate){
                        var job=new Job(ep.Key,ep.Name,ep.Number,ep.Title,ep.Hash,state.FolderFor(candidate.Series),Feed.ReleaseDay(candidate.Entry));
                        // The pending candidate survives a lost qB response. Reattach only
                        // the exact hash in its expected folder, never resume it implicitly.
                        if(live!=null&&!Own(job,live))throw new InvalidOperationException("已有任务目录不符");
                        if(!Episodes().Any(e=>e.Key==ep.Key&&e.Candidate==candidate))
                            throw new InvalidOperationException("候选已更新，请重新同步");
                        if(live==null){
                            var data=await Feed.Fetch(candidate.Entry.Url).WaitAsync(token);
                            Check();
                            var meta=TorrentGuard.Inspect(data,ep.Hash);
                            if(new DriveInfo(Path.GetPathRoot(Host.Root)!).AvailableFreeSpace-(20L<<30)-tasks.Values.Sum(t=>t.amount_left)<meta.Size)
                                throw new InvalidOperationException("下载盘需预留 20 GB");
                            await directSubmission.WaitAsync(token);
                            try{
                                Check();
                                if(!Episodes().Any(e=>e.Key==ep.Key&&e.Candidate==candidate))
                                    throw new InvalidOperationException("候选已更新，请重新同步");
                                // Pause waits for this receipt. Once accepted, record the job
                                // even if the dialog closed, but never auto-play after close.
                                await SubmitCandidate(job,()=>client.Add(data,job.Folder,ep.Hash));
                            }finally{directSubmission.Release();}
                        }
                        state.Jobs.Add(ep.Key,job);
                        state.Choices.Remove(ep.Key);state.Pending.Remove(ep.Key);state.Wait.Remove(ep.Key);state.Save();
                    }else if(catalogue.Picks.TryGetValue(ep.Number,out var release)&&ep.Hash==release.Hash){
                        await AddDirectReleases(sub,[release],JobOrigin.DirectSelection,detached:!subscribed,userInitiated:true,
                            alternatives:catalogue.Rows,reconciled:true,cancelled:Cancelled);
                    }
                }
                if(state.Jobs.TryGetValue(ep.Key,out var committed))return committed;
                Check();
                throw new InvalidOperationException(
                    sub.LastError.Length>0?sub.LastError:"下载器尚未确认，请重试");
            }finally{sub.LastError=error;}
        }finally{
            submittingDetail=directWorking=false;
            if(!IsDisposed)UpdateDownloadControls();
        }
    }

    async Task AwaitEpisode(Episode ep,CancellationToken token){
        for(int i=0;i<20;i++){
            token.ThrowIfCancellationRequested();
            if(PausedQueue)break;
            var live=await client.List().WaitAsync(token);
            token.ThrowIfCancellationRequested();
            tasks=live.ToDictionary(t=>t.hash);
            if(tasks.TryGetValue(ep.Hash,out var t)&&t.state is not ("metaDL" or "forcedMetaDL"))break;
            await Task.Delay(750,token);
        }
    }
}
