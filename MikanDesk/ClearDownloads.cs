partial class Desk {
    Job[] MarkedJobs()=>Selected().Where(j=>state.Jobs.GetValueOrDefault(j.Key)==j).ToArray();
    void ApplyJobSelection(){
        jobs.BeginUpdate();
        try{foreach(ListViewItem row in jobs.Items)row.Selected=jobPicked.Contains(row.Name);}
        finally{jobs.EndUpdate();}
        UpdateSelection();
    }
    void ToggleJob(ListViewItem row){
        if(row.Tag is not Job)return;
        if(!jobPicked.Add(row.Name))jobPicked.Remove(row.Name);
        ApplyJobSelection();
    }
    void BindJobPicking(){
        // ListView collapses its native selection on mouse-down. Restore our
        // toggled set synchronously, so rapid clicks never overwrite one another.
        jobs.MouseClick+=(_,e)=>{
            if(e.Button!=MouseButtons.Left||e.Clicks!=1)return;
            if(jobs.GetItemAt(e.X,e.Y) is {} row)ToggleJob(row);
            else{jobPicked.Clear();ApplyJobSelection();}
        };
        jobs.MouseDoubleClick+=(_,e)=>{
            if(e.Button!=MouseButtons.Left||jobs.GetItemAt(e.X,e.Y)?.Tag is not Job job)return;
            jobPicked.Clear();jobPicked.Add(job.Hash);ApplyJobSelection();_=Act("play");
        };
        jobs.KeyUp+=(_,e)=>{
            if(e.KeyCode is Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown){
                jobPicked.Clear();jobPicked.UnionWith(Selected().Select(j=>j.Hash));
            }
        };
    }
    Task PauseSelectedDownloads()=>SetSelectedPaused(true);
    Task StartSelectedDownloads()=>SetSelectedPaused(false);
    async Task SetSelectedPaused(bool stop){
        var selected=MarkedJobs();
        if(selected.Length==0){status.Text="请先选择下载任务。";return;}
        if(!await WaitForClearSlot())return;
        if(!stop&&Paused){status.Text="请先点顶部「继续下载」。";return;}
        working=true;UpdateHead();
        try{
            var hashes=selected.Where(j=>!j.Local&&state.Jobs.GetValueOrDefault(j.Key)==j&&!state.ExternalJobs.ContainsKey(j.Hash))
                .Select(j=>j.Hash).Distinct().ToArray();
            if(hashes.Length==0){status.Text="所选项没有内置下载任务。";return;}
            await client.Connect();
            await client.PauseSet(hashes,stop);
            prefs.Resume.ExceptWith(hashes);prefs.Save();
            status.Text=$"已{(stop?"暂停":"开始")} {hashes.Length} 项下载";
        }catch(Exception ex)when(CleanupError(ex)){status.Text="任务操作失败 · "+Sync.Explain(ex);}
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
        or InvalidDataException or InvalidOperationException or OperationCanceledException or System.Text.Json.JsonException or ArgumentException;
    static Form DeleteDialog(int count,bool all,int hidden){
        var f=Dialog("删除下载",550,240);
        Say(f,all?$"清空全部 {count} 项下载？":$"删除所选 {count} 项下载？",24,16,502,34,true);
        Say(f,all&&hidden>0?$"包含筛选外的 {hidden} 项。追番和后续计划保留。":"追番和计划中的其他集数会保留。",24,52,502,27);
        Say(f,"保留文件    移除任务，保留已下载的文件。",24,88,502,28);
        Say(f,"移到回收站    仅处理已完成且独占目录的任务，其余保留。",24,118,502,30);
        var cancel=Command(f,"取消",24,180,100,()=>f.DialogResult=DialogResult.Cancel);
        var recycle=Command(f,"移到回收站",238,180,144,()=>f.DialogResult=DialogResult.Retry);
        recycle.BackColor=rose;recycle.ForeColor=pink;
        Command(f,"保留文件",394,180,132,()=>f.DialogResult=DialogResult.OK,true);
        f.CancelButton=cancel;f.AcceptButton=cancel;f.ActiveControl=cancel;
        ScaleDialog(f);return f;
    }
    async Task ClearCompletedDownloads(){
        var selected=MarkedJobs();
        if(selected.Length==0&&jobs.SelectedItems.Count>0){status.Text="所选任务已变化，请重新选择。";return;}
        bool all=selected.Length==0;
        var targets=all?state.Jobs.Values.ToArray():selected;
        if(targets.Length==0){status.Text="没有可删除的任务。";return;}
        if(!await WaitForClearSlot())return;
        working=true;UpdateHead();
        try{
            if(targets.Any(j=>state.Jobs.GetValueOrDefault(j.Key)!=j)||all&&targets.Length!=state.Jobs.Count){
                status.Text="下载列表已变化，请重新选择。";return;
            }
            using var dialog=DeleteDialog(targets.Length,all,targets.Count(j=>!Match(j)));
            if(testing)dialog.Opacity=0;
            var choice=dialog.ShowDialog(this);
            if(choice is not (DialogResult.OK or DialogResult.Retry))return;
            bool recycle=choice==DialogResult.Retry;
            var result=await RemoveDownloads(targets,recycle,false);
            status.Text=result.Summary();
        }catch(Exception ex)when(CleanupError(ex)){status.Text="删除未完成 · "+Sync.Explain(ex);}
        finally{working=false;UpdateHead();nextView=DateTime.MinValue;Render();}
    }
    readonly record struct Removal(int Requested,int Removed,int Recycled){
        internal string Summary(){
            if(Requested==0)return "没有关联下载。";
            if(Removed==0)return "未移除任务，请检查下载状态和目录。";
            return $"已移除 {Removed} 项"+(Recycled>0?$" · {Recycled} 项已回收":" · 文件保留")+
                (Requested>Removed?$" · 跳过 {Requested-Removed} 项":"");
        }
    }
    async Task<Removal> RemoveDownloads(Job[] targets,bool recycle,bool clearRecords){
        ResetSwitchWatch();
        if(targets.Any(j=>!j.Local)||recycle&&Downloader.Running()){
            await client.Connect();
            tasks=(await client.List()).ToDictionary(t=>t.hash);
        }
        var remove=new List<Job>();
        int moved=0;
        foreach(var j in targets){
            if(state.Jobs.GetValueOrDefault(j.Key)!=j||state.DirectSwitches.GetValueOrDefault(j.Key)?.Pending()==true)continue;
            var t=tasks.GetValueOrDefault(j.Hash);
            if(!j.Local&&t!=null&&!Own(j,t))continue;
            if(recycle){
                bool complete=j.Local||t?.progress>=1;
                bool safe=complete&&!state.ExternalJobs.ContainsKey(j.Hash)
                    &&!state.Jobs.Values.Any(x=>x.Key!=j.Key&&DirectSwitchFiles.Overlaps(x.Folder,j.Folder))
                    &&!tasks.Values.Any(x=>x.hash!=j.Hash&&DirectSwitchFiles.Overlaps(j.Folder,x.save_path));
                if(safe){
                    try{
                        var files=j.Local?new[]{j.FileName}:await client.Files(j.Hash);
                        if(files.Length==0)throw new InvalidDataException("文件清单为空");
                        Recycling.Send(j.Folder,files);moved++;
                    }catch(OperationCanceledException){break;}
                    catch(Exception ex)when(CleanupError(ex)){
                        Sync.Note("未回收 · "+Sync.Explain(ex));
                        if(!clearRecords)continue;
                    }
                }else if(!clearRecords)continue;
            }
            remove.Add(j);
        }
        if(remove.Count==0)return new(targets.Length,0,0);
        var hashes=remove.Where(j=>!j.Local&&!state.ExternalJobs.ContainsKey(j.Hash)).Select(j=>j.Hash).Distinct().ToArray();
        if(hashes.Length>0)await client.RemoveLinks(hashes);
        var keys=remove.Select(j=>j.Key).ToHashSet();
        var plan=DirectPlanStore.Data;
        if(plan.Queue.RemoveAll(e=>keys.Contains(e.SubscriptionId+"-"+e.Episode))>0){
            if(plan.Queue.Count==0)plan.Active=false;
            DirectPlanStore.Save();
        }
        foreach(var j in remove){
            if(DirectStore.All.TryGetValue(IdOf(j.Key),out var sub)&&j.Episode>sub.Baseline)
                sub.Dismissed.Add(j.Episode);
            state.Jobs.Remove(j.Key);prefs.Resume.Remove(j.Hash);jobPicked.Remove(j.Hash);
            state.AutomaticOrder.Remove(j.Hash);state.ExternalJobs.Remove(j.Hash);
        }
        DirectStore.Save();state.Save();prefs.Save();
        nextView=DateTime.MinValue;rendered=-1;
        return new(targets.Length,remove.Count,moved);
    }
}