partial class Desk {
    Job[] MarkedJobs()=>Selected().Where(j=>state.Jobs.GetValueOrDefault(j.Key)==j).ToArray();
    bool batchingSelection;
    void ApplyJobSelection(){
        batchingSelection=true;
        jobs.BeginUpdate();
        try{
            foreach(ListViewItem row in jobs.Items){
                bool mark=jobPicked.Contains(row.Name);
                if(row.Selected!=mark)row.Selected=mark;
            }
        }finally{jobs.EndUpdate();batchingSelection=false;}
        UpdateSelection();
    }
    void SelectJobs(bool all){
        jobPicked.Clear();
        if(all)jobPicked.UnionWith(jobs.Items.Cast<ListViewItem>().Where(i=>i.Tag is Job).Select(i=>i.Name));
        ApplyJobSelection();
    }
    void ToggleJob(ListViewItem row){
        if(row.Tag is not Job)return;
        row.Selected=!row.Selected;
    }
    void BindJobPicking(){
        jobs.ItemSelectionChanged+=(_,e)=>{
            if(batchingSelection||e.Item?.Tag is not Job)return;
            if(e.IsSelected)jobPicked.Add(e.Item.Name);else jobPicked.Remove(e.Item.Name);
            UpdateSelection();
        };
        jobs.Pick=row=>{if(row==null)SelectJobs(false);else ToggleJob(row);};
        jobs.Play=row=>{
            if(row.Tag is not Job job)return;
            jobPicked.Clear();jobPicked.Add(job.Hash);ApplyJobSelection();_=Act("play");
        };
    }
    Task PauseSelectedDownloads()=>SetSelectedPaused(true);
    Task StartSelectedDownloads()=>SetSelectedPaused(false);
    bool waitingRetry;
    static bool Retryable(Transfer t)=>t.progress<1&&t.state=="error";
    async Task SetSelectedPaused(bool stop){
        if(BlockedByPause())return;
        var selected=MarkedJobs();
        if(selected.Length==0){status.Text="请先选择下载任务。";return;}
        bool retry=!stop&&Selected().Length==1&&selected is [var job]&&!job.Local&&
            tasks.TryGetValue(job.Hash,out var before)&&Own(job,before)&&Retryable(before);
        int revision=pauseRevision;
        if(retry){
            if(waitingRetry||working)return;
            waitingRetry=true;
            try{
                UpdateSelection();
                if(!await WaitForClearSlot())return;
            }finally{
                waitingRetry=false;
                if(!IsDisposed)UpdateSelection();
            }
        }else if(!await WaitForClearSlot())return;
        if(BlockedByPause())return;
        working=true;UpdateHead();
        try{
            if(retry){UpdateSelection();status.Text="正在重试…";}
            await client.Connect();
            tasks=(await client.List()).ToDictionary(t=>t.hash);
            if(BlockedByPause())return;
            if(retry){
                var target=selected[0];
                if(revision!=pauseRevision||Selected() is not [var current]||current!=target||state.Jobs.GetValueOrDefault(target.Key)!=target||
                    !tasks.TryGetValue(target.Hash,out var fresh)||!Own(target,fresh)||!Retryable(fresh)){
                    status.Text="任务状态已变化，请重新选择。";return;
                }
                await client.Start(target.Hash);
                // qB may briefly report downloading before a persistent write error returns.
                // Acknowledgement only means the command was submitted.
                for(int i=0;i<4;i++){
                    await Task.Delay(300);
                    if(BlockedByPause()||revision!=pauseRevision)return;
                    tasks=(await client.List()).ToDictionary(t=>t.hash);
                    if(BlockedByPause()||revision!=pauseRevision)return;
                    if(!tasks.TryGetValue(target.Hash,out var after)||!Own(target,after))break;
                    if(after.state is "error" or "missingFiles"||Stopped(after))continue;
                    status.Text="已提交重试，请留意下载状态。";return;
                }
                status.Text="重试未确认，请检查保存目录权限和磁盘空间。";return;
            }
            var hashes=selected.Where(j=>!j.Local&&state.Jobs.GetValueOrDefault(j.Key)==j&&tasks.TryGetValue(j.Hash,out var t)
                &&Own(j,t)&&t.progress<1&&(stop?Active(t)||Stopped(t):Stopped(t)))
                .Select(j=>j.Hash).Distinct().ToArray();
            if(hashes.Length==0){status.Text="所选项没有内置下载任务。";return;}
            await client.PauseSet(hashes,stop);
            if(!Paused){prefs.Resume.ExceptWith(hashes);prefs.Save();}
            await RefreshControlsAfterChange(hashes,stop);
            status.Text=$"已{(stop?"暂停":"开始")} {hashes.Length} 项下载";
        }catch(Exception ex)when(CleanupError(ex)){
            if(!retry||!BlockedByPause()&&revision==pauseRevision)status.Text="任务操作失败 · "+Sync.Explain(ex);
        }
        finally{working=false;UpdateHead();nextView=DateTime.MinValue;Render();}
    }
    async Task<bool> WaitForClearSlot(){
        bool InUse()=>working||busy||directWorking||directPlanning||switchRunning||upgrading;
        if(InUse())status.Text="正在刷新任务，请稍候…";
        for(int i=0;i<30&&InUse();i++)await Task.Delay(500);
        if(InUse()||IsDisposed||quit){if(!IsDisposed)status.Text="任务仍在处理中，请稍后重试。";return false;}
        return true;
    }
    static bool CleanupError(Exception ex)=>ex is IOException or HttpRequestException or UnauthorizedAccessException
        or InvalidDataException or InvalidOperationException or System.Runtime.InteropServices.COMException or KeyNotFoundException or OperationCanceledException or System.Text.Json.JsonException or ArgumentException;
    enum RemovalMode { Choose, Keep, Recycle }
    static Form DeleteDialog(int count,bool all,int hidden,RemovalMode mode){
        var f=Dialog(all?"清空全部任务":mode==RemovalMode.Recycle?"移除并删除文件":"移除任务",466,248);
        Say(f,all?$"清空全部 {count} 项下载？":$"移除所选 {count} 项下载？",22,10,422,32,true);
        Say(f,all&&hidden>0?$"包含筛选外的 {hidden} 项。其他计划保留。":"保留追番和计划中的其他集数。",22,44,422,26);
        Say(f,"仍在追番时，下次同步会重新获取，如需停止请取消追番。",22,73,422,28);
        var recycle=Put(f,new SwitchBox{Text="同时将文件移到回收站"},22,108,422,32);
        recycle.Visible=mode!=RemovalMode.Keep;
        var note=Say(f,"只移除任务，保留已下载的文件。",22,142,422,26);
        var cancel=Command(f,"取消",146,190,144,()=>f.DialogResult=DialogResult.Cancel,true);
        cancel.GotFocus+=(_,_)=>cancel.Text="取消   Enter";
        cancel.LostFocus+=(_,_)=>cancel.Text="取消";
        var remove=Command(f,"移除任务",300,190,144,()=>f.DialogResult=recycle.Checked?DialogResult.Retry:DialogResult.OK);
        remove.BackColor=rose;remove.ForeColor=pink;
        void UpdateChoice(){
            remove.Enabled=mode!=RemovalMode.Recycle||recycle.Checked;
            remove.Text=all?(recycle.Checked?"清空全部并回收":"清空全部任务"):mode==RemovalMode.Recycle||recycle.Checked?"移除并回收文件":"移除任务";
            note.Text=!remove.Enabled?"请先勾选上方选项，确认回收文件。":recycle.Checked?"含未完成文件。共用或无法核对的文件保留。":"只移除任务，保留已下载的文件。";
        }
        recycle.CheckedChanged+=(_,_)=>UpdateChoice();
        UpdateChoice();
        f.CancelButton=cancel;f.AcceptButton=cancel;f.ActiveControl=cancel;
        ScaleDialog(f);return f;
    }
    async Task ClearCompletedDownloads(RemovalMode mode=RemovalMode.Choose,bool requireSelection=false){
        var selected=MarkedJobs();
        if(selected.Length!=jobs.SelectedItems.Count||requireSelection&&selected.Length==0){status.Text="所选任务已变化，请重新选择。";return;}
        bool all=selected.Length==0;
        var targets=all?state.Jobs.Values.ToArray():selected;
        if(targets.Length==0){status.Text="没有可移除的任务。";return;}
        if(!await WaitForClearSlot())return;
        working=true;UpdateHead();
        try{
            bool Changed()=>selected.Length!=jobs.SelectedItems.Count||!selected.ToHashSet().SetEquals(MarkedJobs())||
                targets.Any(j=>state.Jobs.GetValueOrDefault(j.Key)!=j)||all&&targets.Length!=state.Jobs.Count;
            if(Changed()){
                status.Text="下载列表已变化，请重新选择。";return;
            }
            using var dialog=DeleteDialog(targets.Length,all,targets.Count(j=>!Match(j)),mode);
            if(testing)dialog.Opacity=0;
            var choice=dialog.ShowDialog(this);
            if(choice is not (DialogResult.OK or DialogResult.Retry))return;
            if(Changed()){status.Text="下载列表已变化，请重新选择。";return;}
            bool recycle=choice==DialogResult.Retry;
            var result=await RemoveDownloads(targets,recycle);
            status.Text=result.Summary();
        }catch(Exception ex)when(CleanupError(ex)){status.Text="移除未完成 · "+Sync.Explain(ex);}
        finally{working=false;UpdateHead();nextView=DateTime.MinValue;Render();}
    }
    readonly record struct Removal(int Requested,int Removed,int Recycled,int Unverified=0){
        internal string Summary(){
            if(Requested==0)return "没有关联下载。";
            if(Removed==0)return "任务正在换源或位置已变，请刷新后重试。";
            return $"已移除 {Removed} 项"+(Recycled>0?$" · 回收 {Recycled} 个文件":" · 文件保留")+
                (Unverified>0?$" · {Unverified} 项未回收":"")+
                (Requested>Removed?$" · 跳过 {Requested-Removed} 项":"");
        }
    }

    sealed record RecycleBatch(string Folder,string[] Files,string[] Protected,int Count,string[][] Records){
        // A record is recycled only when every file it expected was moved.
        // Missing files or a task without a readable manifest stay unverified
        // instead of inheriting another record's success in the same folder.
        internal int Verified(IEnumerable<string> moved){
            var resolved=moved.Select(path=>Path.GetRelativePath(Folder,path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return Records.Count(record=>record.Length>0&&record.All(name=>{
                string relative=name.Replace('/','\\');
                return resolved.Contains(relative)||resolved.Contains(relative+".!qB");
            }));
        }
    }
    async Task<List<RecycleBatch>> ReadManifests(List<Job> remove){
        var batches=new List<RecycleBatch>();
        var selected=remove.Select(j=>j.Key).ToHashSet();
        static string Relative(string name)=>name.Replace('/','\\');
        // Resolve all owners in a shared directory before detaching any torrents.
        // An unreadable neighbour means we cannot prove ownership. Keep those files.
        foreach(var group in remove.GroupBy(j=>j.Folder,StringComparer.OrdinalIgnoreCase)){
            string folder=group.Key;
            try{
                if(!Directory.Exists(folder))continue;
                // A local record owns exactly the file under its own folder. Loose
                // videos directly in the library root must not block recycling an
                // unrelated series folder, while a local file that really lives in
                // this folder (or a child when cleaning a parent) stays a peer. A
                // malformed record in the same folder stays a peer and stays in
                // Protected as before; a selected malformed manifest still fails
                // validation instead of being silently ignored.
                bool LocalPeer(Job j,out string relative){
                    relative="";
                    if(!j.Local)return false;
                    if(Same(folder,j.Folder)){relative=j.FileName??"";return true;}
                    if(string.IsNullOrWhiteSpace(j.FileName))return false;
                    string prefix=Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder))+Path.DirectorySeparatorChar;
                    string full=Path.GetFullPath(Path.IsPathRooted(j.FileName)?j.FileName:Path.Combine(j.Folder,j.FileName));
                    if(!full.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))return false;
                    relative=Path.GetRelativePath(folder,full);return true;
                }
                var peers=state.Jobs.Values.Where(j=>j.Local?LocalPeer(j,out _):DirectSwitchFiles.Overlaps(folder,j.Folder)).ToArray();
                if(peers.Any(j=>!Same(folder,j.Folder)||state.ExternalJobs.ContainsKey(j.Hash)))continue;
                var linked=tasks.Values.Where(t=>DirectSwitchFiles.Overlaps(folder,t.save_path)).ToArray();
                if(linked.Any(t=>!Same(folder,t.save_path)))continue;
                var owned=group.Where(j=>!j.Local).Select(j=>j.Hash).ToHashSet();
                var other=peers.Where(j=>j.Local&&!selected.Contains(j.Key)).Select(j=>Relative(j.FileName)).ToList();
                if(peers.Any(j=>!j.Local&&!selected.Contains(j.Key)&&!tasks.ContainsKey(j.Hash)))continue;
                var ownedFiles=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
                foreach(var t in linked){
                    var entries=await client.Files(t.hash);
                    if(entries.Length==0&&!owned.Contains(t.hash))throw new InvalidDataException("共用目录中有未知文件");
                    if(owned.Contains(t.hash))ownedFiles[t.hash]=entries;else other.AddRange(entries.Select(Relative));
                }
                var files=new List<string>();var records=new List<string[]>();
                foreach(var j in group){
                    string[] own=j.Local?[Relative(j.FileName)]:ownedFiles.GetValueOrDefault(j.Hash)??[];
                    records.Add(own);files.AddRange(own);
                }
                if(files.Count>0)batches.Add(new(folder,files.ToArray(),other.ToArray(),group.Count(),records.ToArray()));
            }catch(Exception ex)when(CleanupError(ex)){Sync.Note("文件保留 · "+Sync.Explain(ex));}
        }
        return batches;
    }

    async Task<Removal> RemoveDownloads(Job[] targets,bool recycle){
        ResetSwitchWatch();
        status.Text="正在移除任务…";
        bool Internal(Job j)=>!j.Local&&!state.ExternalJobs.ContainsKey(j.Hash);
        if(targets.Any(Internal)||recycle&&Downloader.Running()){
            await client.Connect();
            tasks=(await client.List()).ToDictionary(t=>t.hash);
        }
        var remove=targets.Where(j=>state.Jobs.GetValueOrDefault(j.Key)==j&&
            state.DirectSwitches.GetValueOrDefault(j.Key)?.Pending()!=true&&
            (!Internal(j)||!tasks.TryGetValue(j.Hash,out var t)||Own(j,t))).ToList();
        if(remove.Count==0)return new(targets.Length,0,0);
        List<RecycleBatch> batches=recycle?await ReadManifests(remove):[];
        var known=tasks.Keys.ToHashSet();
        var hashes=remove.Where(j=>Internal(j)&&tasks.ContainsKey(j.Hash)).Select(j=>j.Hash).Distinct().ToArray();
        if(hashes.Length>0){
            // qB always keeps files. Wait for it to release handles before calling the shell.
            await client.RemoveLinks(hashes);
            for(int i=0;i<12;i++){
                await Task.Delay(i==0?60:160);
                tasks=(await client.List()).ToDictionary(t=>t.hash);
                if(!hashes.Any(tasks.ContainsKey))break;
            }
            remove.RemoveAll(j=>Internal(j)&&tasks.ContainsKey(j.Hash));
            if(remove.Count==0)throw new IOException("下载器未确认移除");
        }
        var keys=remove.Select(j=>j.Key).ToHashSet();
        var plan=DirectPlanStore.Data;
        if(plan.Queue.RemoveAll(e=>keys.Contains(e.SubscriptionId+"-"+e.Episode))>0){
            if(plan.Queue.Count==0)plan.Active=false;
            DirectPlanStore.Save();
        }
        foreach(var j in remove){
            if(!j.Local&&j.Origin is not (JobOrigin.Bilingual or JobOrigin.Supplement)&&j.ExtraLabel==null&&j.Episode is >0 and <1900&&
                DirectStore.All.TryGetValue(IdOf(j.Key),out var sub)&&j.Key==sub.Id+"-"+j.Episode){
                if(Internal(j)){
                    sub.Dismissed.Remove(j.Episode);
                    sub.RestoreEpisodes[j.Episode]=j.Hash;
                }else{
                    // Detaching an external record does not stop its client.
                    sub.RestoreEpisodes.Remove(j.Episode);
                    sub.ExternalDetached.Add(j.Episode);
                }
            }
            state.ExtrasAfter.Remove(IdOf(j.Key));
            state.Jobs.Remove(j.Key);prefs.Resume.Remove(j.Hash);jobPicked.Remove(j.Hash);
            state.AutomaticOrder.Remove(j.Hash);state.ExternalJobs.Remove(j.Hash);
        }
        DirectStore.Save();state.Save();prefs.Save();
        nextView=DateTime.MinValue;rendered=-1;
        int moved=0,unverified=recycle?remove.Count:0;
        foreach(var batch in batches){
            try{
                // A new download in this folder after the snapshot invalidates it.
                if(state.Jobs.Values.Any(j=>Same(batch.Folder,j.Folder)&&targets.Contains(j)))continue;
                if(tasks.Values.Any(t=>DirectSwitchFiles.Overlaps(batch.Folder,t.save_path)&&!known.Contains(t.hash)))continue;
                string[] recycled=Recycling.SendEpisode(batch.Folder,batch.Files,batch.Protected);
                moved+=recycled.Length;
                unverified-=batch.Verified(recycled);
            }catch(OperationCanceledException){break;}
            catch(Exception ex)when(CleanupError(ex)){Sync.Note("文件保留 · "+Sync.Explain(ex));}
        }
        return new(targets.Length,remove.Count,moved,Math.Max(0,unverified));
    }
}
