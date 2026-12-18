partial class Desk{
    async void Unsubscribe(){
        if(working||busy){status.Text="同步结束后可退订。";return;}
        var direct=DirectStore.All.Values.Where(x=>picked.Count==0||picked.Contains(x.Id)).ToArray();
        if(direct.Length>0){
            using var confirm=Dialog("取消追番",520,246);
            Say(confirm,$"已选择 {direct.Length} 部：\n"+string.Join("、",direct.Take(4).Select(x=>x.Title))+(direct.Length>4?" 等":""),22,18,476,62);
            var clear=Put(confirm,new CheckBox{Text="同时清空这些番剧的下载任务（已完成视频移到回收站）",Checked=false},22,88,476,34);
            Say(confirm,"不勾选则只取消追番，已有任务和文件保留。",22,128,476,32);
            Command(confirm,"返回",248,188,104,confirm.Close);
            Command(confirm,"取消追番",364,188,134,()=>confirm.DialogResult=DialogResult.OK,true);
            ScaleDialog(confirm);
            if(confirm.ShowDialog(this)==DialogResult.OK){
                ResetSwitchWatch();
                var removedIds=direct.Select(x=>x.Id).ToHashSet();
                foreach(string sid in removedIds)DirectStore.All.Remove(sid);
                DirectStore.Save();
                int cleared=0;
                if(clear.Checked)cleared=await RemoveDirectDownloads(removedIds);
                picked.Clear();Render();
                status.Text=$"已取消 {removedIds.Count} 部追番。"+(clear.Checked?$"已清空这些番剧的 {cleared} 个下载任务，已完成视频已尽量移到回收站；未完成文件未删除。":"已添加的任务和文件保留。");
            }
            return;
        }
        if(!prefs.MikanEnabled){status.Text="请选择正在追的番剧。";return;}
        var map=Shows();
        if(map.Count==0){status.Text="暂无可退订的番剧";return;}
        if(picked.Count>1){status.Text="每次请选择一部番剧";return;}
        using var f=Dialog("退订",556,304);
        var ids=map.Keys.ToArray();
        var sel=Put(f,new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList},24,20,508,35);
        foreach(var key in ids)sel.Items.Add(map[key]);
        sel.SelectedIndex=Math.Max(0,Array.IndexOf(ids,picked.FirstOrDefault()));
        Say(f,"1    在蜜柑退订",24,69,289,35,true);
        Say(f,"登录后，在左侧字幕组列表下方点「取消番组订阅」。",24,111,508,30);
        Say(f,"2    清理本地",24,165,261,34,true);
        var detail=Say(f,"",24,199,508,62);
        var remove=Command(f,"已退订，移到回收站",329,164,203,()=>f.DialogResult=DialogResult.OK);
        remove.BackColor=rose;remove.ForeColor=pink;remove.Enabled=false;
        var go=Command(f,"去蜜柑",400,68,132,()=>{
            var id=IdOf(ids[sel.SelectedIndex]+"-0");
            try{Open(site+"/Home/Bangumi/"+id);remove.Enabled=true;}
            catch{MessageBox.Show(f,"无法打开蜜柑，请检查默认浏览器。");}
        },true);
        void Desc(){
            remove.Enabled=false;
            var matches=state.Jobs.Values.Where(j=>IdOf(j.Key)==ids[sel.SelectedIndex]).ToArray();
            remove.Text=matches.Length==0?"已退订，清除记录":"已退订，移到回收站";
            detail.Text=matches.Length==0?"仅清除本地追踪记录":$"移除 {matches.Length} 个下载任务，以下目录将移到回收站\n{matches[0].Folder}";
        }
        Desc();sel.SelectedIndexChanged+=(_,_)=>Desc();
        Say(f,"关闭窗口可保留本地文件",24,258,505,26);
        ScaleDialog(f);working=true;
        try{if(f.ShowDialog(this)!=DialogResult.OK||!remove.Enabled)return;}finally{working=false;}
        var id=ids[sel.SelectedIndex];_=Work(()=>RemoveSeries(id,map[id]));
    }
    async Task<int> RemoveDirectDownloads(HashSet<string> ids){
        if(working||busy)return 0;
        bool wasWorking=working;working=true;
        try{
            tasks=(await client.List()).ToDictionary(t=>t.hash);
            var mine=state.Jobs.Values.Where(j=>ids.Contains(IdOf(j.Key))).ToArray();
            var hashes=new List<string>();
            foreach(var j in mine){
                try{
                    bool complete=j.Local||tasks.TryGetValue(j.Hash,out var t)&&t.progress>=1;
                    if(complete&&state.Jobs.Values.Count(x=>x!=j&&DirectSwitchFiles.Same(x.Folder,j.Folder))==0){
                        var files=j.Local?new[]{j.FileName}:await client.Files(j.Hash);
                        if(files.Length>0)Recycling.Send(j.Folder,files);
                    }
                }catch(Exception ex)when(ex is IOException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException or InvalidOperationException){}
                if(!j.Local)hashes.Add(j.Hash);
            }
            if(hashes.Count>0)await client.RemoveLinks(hashes);
            foreach(var j in mine){state.Jobs.Remove(j.Key);prefs.Resume.Remove(j.Hash);}
            state.Save();prefs.Save();return mine.Length;
        }catch(Exception ex)when(ex is IOException or HttpRequestException or InvalidDataException or UnauthorizedAccessException){status.Text="清空这些番剧的下载失败："+ex.Message;return 0;}
        finally{working=wasWorking;UpdateHead();nextView=DateTime.MinValue;Render();}
    }
    async Task RemoveSeries(string id,string name){
        var mine=state.Jobs.Values.Where(j=>IdOf(j.Key)==id).ToArray();
        string[] hashes=mine.Select(j=>j.Hash).ToArray();
        string? path=null;
        var known=new List<string>();
        if(mine.Length>0){
            path=state.FolderFor(new(id,"",name));
            if(!Same(path,Path.Combine(Host.Root,Feed.FolderName(name)))&&!Same(path,Path.Combine(Host.Root,name+" ["+id+"]")))throw new FolderConflictException();
            if(mine.Any(j=>state.ExternalJobs.ContainsKey(j.Hash)||!tasks.TryGetValue(j.Hash,out var t)||!Own(j,t))
                ||tasks.Values.Any(t=>Same(t.save_path,path)&&!hashes.Contains(t.hash)))
                throw new InvalidOperationException("提示：有外部、缺失或共享目录任务，已取消。请先核对下载列表。");
            foreach(var hash in hashes)known.AddRange(await client.Files(hash));
            Recycling.Validate(path,known);
        }
        var resume=hashes.Where(h=>Active(tasks[h])).ToArray();
        if(path!=null){
            try{
                if(resume.Length>0)await client.PauseSet(resume,true);
                bool stopped=false;
                for(int attempt=0;attempt<32;attempt++){
                    var list=await client.List();
                    if(list.Count(t=>Same(t.save_path,path))==hashes.Length&&hashes.All(h=>list.Any(t=>t.hash==h&&Same(t.save_path,path)&&t.state is "stoppedUP" or "stoppedDL"))){stopped=true;break;}
                    await Task.Delay(250);
                }
                if(!stopped)throw new IOException();
                Recycling.Send(path,known);
            }catch{
                if(resume.Length>0&&Directory.Exists(path))await client.PauseSet(resume,false);
                throw;
            }
        }
        state.Blocked.Add(id);state.ClearPending(id);state.Save();
        prefs.Unsubscribed[id]=name;prefs.ManualThrough.Remove(id);prefs.Resume.ExceptWith(hashes);
        prefs.LatestOnly.Remove(id);prefs.Requested.RemoveWhere(k=>k.StartsWith(id+"-",StringComparison.Ordinal));prefs.Save();
        if(hashes.Length>0)await client.RemoveLinks(hashes);
        foreach(var j in mine)state.Jobs.Remove(j.Key);
        state.Save();picked.Clear();
        status.Text="已停止本地追踪。"+(path==null?"已清除待选记录。":"视频目录已移至回收站。");
    }
}
