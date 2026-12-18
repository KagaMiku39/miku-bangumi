partial class Desk {
    readonly System.Windows.Forms.Timer jobPickDelay=new(){Interval=240};
    string? pendingJobPick;
    Job[] MarkedJobs()=>state.Jobs.Values.Where(j=>jobPicked.Contains(j.Hash)||jobs.SelectedItems.Cast<ListViewItem>().Any(i=>i.Name==j.Hash)).ToArray();
    void ApplyJobSelection(){
        jobs.BeginUpdate();
        foreach(ListViewItem row in jobs.Items)row.Selected=jobPicked.Contains(row.Name);
        jobs.EndUpdate();
    }
    void BindJobPicking(){
        jobPickDelay.Tick+=(_,_)=>{
            jobPickDelay.Stop();string? hash=pendingJobPick;pendingJobPick=null;
            if(hash==null)return;
            if(!jobPicked.Add(hash))jobPicked.Remove(hash);
            ApplyJobSelection();UpdateSelection();
        };
        jobs.MouseClick+=(_,e)=>{
            if(e.Button!=MouseButtons.Left||e.Clicks!=1)return;
            var row=jobs.GetItemAt(e.X,e.Y);if(row==null)return;
            pendingJobPick=row.Name;jobPickDelay.Stop();jobPickDelay.Start();
        };
        jobs.MouseDoubleClick+=(_,e)=>{if(e.Button==MouseButtons.Left){jobPickDelay.Stop();pendingJobPick=null;}};
    }
    async Task PauseSelectedDownloads(){
        if(!await WaitForClearSlot())return;
        var selected=MarkedJobs();
        if(selected.Length==0){status.Text="请先左键点选要暂停的下载。";return;}
        bool wasWorking=working;working=true;
        try{
            var hashes=selected.Where(j=>!j.Local).Select(j=>j.Hash).ToArray();
            if(hashes.Length==0){status.Text="所选项目已是本地文件，无需暂停。";return;}
            await client.PauseSet(hashes,true);
            prefs.Resume.ExceptWith(hashes);prefs.Save();
            status.Text=$"已暂停 {hashes.Length} 项所选下载。";nextView=DateTime.MinValue;
        }catch(Exception ex)when(ex is IOException or HttpRequestException or InvalidDataException or UnauthorizedAccessException){status.Text="暂停下载失败："+ex.Message;}
        finally{working=wasWorking;UpdateHead();Render();}
    }
    async Task<bool> WaitForClearSlot(){
        for(int i=0;i<30&&(working||busy||directWorking||directPlanning||switchRunning);i++)await Task.Delay(500);
        if(working||busy||directWorking||directPlanning||switchRunning){status.Text="正在刷新状态，请稍后再试。";return false;}
        return true;
    }
    async Task StartSelectedDownloads(){
        if(!await WaitForClearSlot())return;
        var selected=MarkedJobs();
        if(selected.Length==0){status.Text="请先勾选要开始的任务。";return;}
        if(Paused){status.Text="全局下载已暂停，请先点顶部「继续下载」。";return;}
        bool wasWorking=working;working=true;
        try{
            var hashes=selected.Where(j=>!j.Local).Select(j=>j.Hash).ToArray();
            if(hashes.Length==0){status.Text="所选项目已是本地文件，无需开始下载。";return;}
            await client.PauseSet(hashes,false);
            foreach(string h in hashes)prefs.Resume.Remove(h);
            status.Text=$"已开始 {hashes.Length} 项所选下载。";nextView=DateTime.MinValue;
        }catch(Exception ex)when(ex is IOException or HttpRequestException or InvalidDataException or UnauthorizedAccessException){status.Text="开始下载失败："+ex.Message;}
        finally{working=wasWorking;UpdateHead();Render();}
    }
    async Task ClearCompletedDownloads(){
        if(!await WaitForClearSlot())return;
        bool wasWorking=working;working=true;
        try{
            tasks=(await client.List()).ToDictionary(t=>t.hash);
            var selected=MarkedJobs();
            // With no row selected the red 删除 button means "clear all
            // downloads", not only the completed subset.
            var targets=selected.Length>0?selected:state.Jobs.Values.ToArray();
            string what=selected.Length>0?$"所选 {targets.Length} 项":"全部 {targets.Length} 项下载";
            if(targets.Length==0){status.Text="没有可删除的任务。";return;}
            var answer=MessageBox.Show(this,
                $"{what}。\n\n「是」：删除任务记录，保留视频文件。\n「否」：删除任务，并把已完成视频移到回收站（之后还会确认一次）。\n「取消」：什么也不做。\n\n下载中的任务只有选择“保留视频文件”才能删除；不会永久删除文件。",
                "删除下载",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button3);
            if(answer==DialogResult.Cancel)return;
            if(answer==DialogResult.No&&MessageBox.Show(this,
                "将把以下已完成任务的视频移到回收站：\n\n"+string.Join("\n",targets.Take(6).Select(j=>j.Name+" 第 "+j.Episode+" 集"))+
                (targets.Length>6?$"\n… 等 {targets.Length} 项":"")+"\n\n未完成或目录不独占的任务会保留。继续？",
                "确认移到回收站",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
            var remove=new List<Job>();var skipped=0;
            if(answer==DialogResult.No){
                foreach(var j in targets){
                    try{
                        bool complete=j.Local||tasks.TryGetValue(j.Hash,out var t)&&t.progress>=1;
                        if(!complete||state.Jobs.Values.Count(x=>x!=j&&DirectSwitchFiles.Same(x.Folder,j.Folder))>0){skipped++;continue;}
                        var files=j.Local?new[]{j.FileName}:await client.Files(j.Hash);
                        if(files.Length==0){skipped++;continue;}
                        Recycling.Send(j.Folder,files);remove.Add(j);
                    }catch(Exception ex)when(ex is IOException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException or InvalidOperationException){skipped++;}
                }
            }else remove.AddRange(targets);
            if(remove.Count>0){
                var hashes=remove.Where(j=>!j.Local).Select(j=>j.Hash).ToArray();
                if(hashes.Length>0)await client.RemoveLinks(hashes);
                foreach(var j in remove){state.Jobs.Remove(j.Key);prefs.Resume.Remove(j.Hash);}
                state.Save();prefs.Save();
            }
            jobPicked.Clear();
            nextView=DateTime.MinValue;jobs.Items.Clear();rendered=-1;Render();
            status.Text=remove.Count==0?"没有删除：所选项目需保留视频或文件目录未通过回收站检查。":
                $"已删除 {remove.Count} 项下载"+(answer==DialogResult.No?"，文件已在回收站":"，视频文件保留")+(skipped>0?$"；{skipped} 项未移动文件":"");
        }catch(Exception ex)when(ex is IOException or HttpRequestException or UnauthorizedAccessException or InvalidDataException){status.Text="删除下载失败："+ex.Message;}
        finally{working=wasWorking;UpdateHead();nextView=DateTime.MinValue;Render();}
    }
}
