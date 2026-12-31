partial class Desk {
    const string PausedHint="已全部暂停，请先点「继续全部」。";
    const string StrictHint="严格暂停中，请先在设置中核实网络与代理。";
    bool changingPause,pausePending,resuming,sessionConfirmed,checkingSession;
    long pauseRetry;
    int pauseRevision;
    void BindTransferPolicy(){
        client.BlockSubmissions=()=>Paused;
        client.HoldTransfers=()=>prefs.StrictPause||proxyConflict;
    }
    bool BlockedByPause(){
        if(!Paused&&!prefs.StrictPause&&!proxyConflict&&!changingPause)return false;
        status.Text=prefs.StrictPause||proxyConflict?StrictHint:pausePending?"暂停未确认，请重试或点「继续全部」。":PausedHint;
        return true;
    }
    // Never launch a stopped engine just to hold it. Reapply after a restart,
    // including for hidden windows and an empty foreground task list.
    async Task EnforcePause(){
        if(!Paused&&!prefs.StrictPause||changingPause||working||Environment.TickCount64<pauseRetry)return;
        if(checkingSession)return;
        if(sessionConfirmed&&!pausePending&&Paused){
            if(!client.EngineRunning){sessionConfirmed=false;return;}
            checkingSession=true;
            int revision=pauseRevision;
            try{
                if(await client.IsSessionPaused()&&Paused&&revision==pauseRevision&&!changingPause){
                    pauseRetry=Environment.TickCount64+15000;
                    return;
                }
            }catch(Exception){ /* Reconnect and confirm below. */ }
            finally{checkingSession=false;}
            if(!Paused||changingPause||revision!=pauseRevision)return;
        }
        await ToggleDownloads(requestStop:true);
    }
    async Task ToggleDownloads(bool resumeOnly=false,bool? requestStop=null){
        bool stop=!resumeOnly&&(requestStop??!Paused);
        if(changingPause||!stop&&(!Paused||working))return;
        if(!stop&&(prefs.StrictPause||proxyConflict)){status.Text=StrictHint;return;}
        changingPause=true;resuming=!stop;
        try{
            bool entering=stop&&!Paused;
            if(entering){
                // Publish the gate before waiting for an in-flight atomic submission.
                pauseRevision++;ResetSwitchWatch();speeds.Interrupt();
                state.DownloadsPaused=true;
                prefs.Resume.Clear();
                prefs.Save();
                Render();
            }
            if(entering||stop&&pausePending)state.Save();
            // An already accepted batch owns its mutation. Leave the gate closed
            // and let the clock enforce it as soon as that operation releases it.
            if(stop&&working){
                pausePending=true;
                status.Text="已停止派单，正在等待当前操作完成。";
                return;
            }
            sessionConfirmed=false;
            UpdateHead();
            await directSubmission.WaitAsync();
            try{
                if(client.EngineRunning||!stop&&state.Jobs.Values.Any(j=>!j.Local&&!state.ExternalJobs.ContainsKey(j.Hash))){
                    await client.Connect();
                    // A session resume would also restart an unverified trial.
                    // Stop only its distinct, owned candidate before unfreezing.
                    if(!stop)await HoldUnverifiedTrials();
                    bool session=await client.SetSessionPaused(stop);
                    sessionConfirmed=stop&&session;
                    // Legacy stops survive an upgrade to a session-capable engine.
                    if(!session||!stop&&prefs.Resume.Count!=0)await ApplyLegacyPause(stop);
                }
                if(!stop){
                    state.DownloadsPaused=false;
                    try{state.Save();}catch{state.DownloadsPaused=true;throw;}
                    if(prefs.Resume.Count>0){
                        prefs.Resume.Clear();
                        // The persisted gate is already open. A stale legacy set
                        // is inert and cleared before the next pause.
                        try{prefs.Save();}catch(Exception ex){Sync.Note("清理恢复记录失败 · "+Sync.Explain(ex));}
                    }
                    if(prefs.AutoSync){next=DateTime.MinValue;initialFollowCheck=true;}
                    status.Text="已解除全部暂停 · 保留单独暂停"+(prefs.AutoSync?" · 将补查更新":" · 自动同步已关闭");
                }else if(pausePending||requestStop==null)status.Text="已全部暂停 · 外部任务请在对应客户端暂停";
                pausePending=false;
            }finally{directSubmission.Release();}
        }catch(Exception ex){
            pausePending=Paused;
            status.Text=stop?"暂停未确认 · 将重试":"继续未确认 · 请重试";
            Sync.Note(status.Text+" · "+Sync.Explain(ex));
        }finally{
            changingPause=false;
            pauseRetry=working||!stop&&pausePending?0:Environment.TickCount64+15000;
            nextView=DateTime.MinValue;
            if(!IsDisposed&&!quit){UpdateHead();Render();}
        }
    }
    async Task HoldUnverifiedTrials(){
        var trials=state.DirectSwitches.Values.Where(s=>s.Phase!=DirectSwitchPhase.Switched)
            .Select(s=>s.NewJob).Where(j=>!j.Local&&!state.Jobs.Values.Any(x=>x.Hash==j.Hash)).ToArray();
        if(trials.Length==0)return;
        tasks=(await client.List()).ToDictionary(t=>t.hash);
        var active=trials.Where(j=>tasks.TryGetValue(j.Hash,out var t)&&Own(j,t)&&Active(t)).Select(j=>j.Hash).Distinct().ToArray();
        if(active.Length==0)return;
        await client.PauseSet(active,true);
        await RefreshControlsAfterChange(active,true);
        if(active.Any(h=>!tasks.TryGetValue(h,out var t)||Active(t)))throw new InvalidDataException("换源候选未确认停止");
    }
    async Task ApplyLegacyPause(bool stop){
        tasks=(await client.List()).ToDictionary(t=>t.hash);
        bool Loading()=>state.Jobs.Values.Any(j=>prefs.Resume.Contains(j.Hash)&&!tasks.ContainsKey(j.Hash));
        if(!stop){
            for(int n=0;n<20&&Loading();n++){
                await Task.Delay(500);
                tasks=(await client.List()).ToDictionary(t=>t.hash);
            }
            // A removed torrent must not permanently trap every remaining job.
            // Keep its library record; never re-add or start an absent hash.
            if(Loading())Sync.Note("恢复时跳过下载器中未找到的任务，保留原记录。");
        }
        // Trial candidates are stop-only on legacy qB. Their receipt and
        // ownership are not verified until DirectSwitchEngine.Reconcile.
        var candidates=state.DirectSwitches.Values.Where(s=>s.Phase!=DirectSwitchPhase.Switched).Select(s=>s.NewJob);
        var select=state.Jobs.Values.Concat(stop?candidates:[]).Where(j=>!j.Local&&tasks.TryGetValue(j.Hash,out var t)&&Own(j,t)&&
            (stop?Active(t):Stopped(t)&&ShouldResume(t,prefs.Resume))).Select(j=>j.Hash).Distinct().ToArray();
        if(select.Length==0)return;
        if(stop){
            prefs.Resume.UnionWith(state.Jobs.Values.Select(j=>j.Hash).Intersect(select));
            prefs.Save();
        }
        await client.PauseSet(select,stop);
        await RefreshControlsAfterChange(select,stop);
        if(select.Any(h=>!tasks.TryGetValue(h,out var t)||t.progress<1&&Stopped(t)!=stop))
            throw new InvalidDataException("任务状态未确认");
    }
}
