partial class Desk{
    void DropDirectAddIntents(IEnumerable<string> subscriptionIds){
        var ids=subscriptionIds.ToHashSet();
        var stale=state.DirectAddIntents.Where(p=>ids.Contains(p.Value.SubscriptionId))
            .Select(p=>(p.Key,Value:p.Value)).ToArray();
        if(stale.Length==0)return;
        foreach(var (key,_) in stale)state.DirectAddIntents.Remove(key);
        try{state.Save();}
        catch{foreach(var (key,value) in stale)state.DirectAddIntents[key]=value;throw;}
    }
    void DropDirectSubscriptionPrefs(IEnumerable<string> subscriptionIds){
        bool changed=false;
        foreach(string id in subscriptionIds.ToHashSet()){
            changed|=prefs.LatestOnly.Remove(id);
            changed|=prefs.ManualThrough.Remove(id);
            changed|=prefs.Requested.RemoveWhere(k=>k.StartsWith(id+"-",StringComparison.Ordinal))>0;
        }
        if(changed)prefs.Save();
    }
    string UnsubscribeSkipSummary(int local,int other){
        var parts=new List<string>();
        if(local>0)parts.Add($"{local} 部本地视频不是追番订阅");
        if(other>0)parts.Add(prefs.MikanEnabled?$"{other} 部非直连追番需在卡片右键菜单逐一取消":$"{other} 部不是直连追番，未处理");
        return string.Join("；",parts);
    }
    // The library's batch mode cancels only the selected direct subscriptions.
    // Existing tasks, files, local videos and Mikan follows stay untouched.
    async void UnsubscribeSelected(){
        if(working||busy){status.Text="同步结束后可退订。";return;}
        if(picked.Count==0){status.Text="请先选择要取消追番的番剧。";return;}
        var scope=picked.ToHashSet();
        var direct=DirectStore.All.Values.Where(x=>scope.Contains(x.Id)).ToArray();
        var directIds=direct.Select(x=>x.Id).ToHashSet();
        int local=scope.Count(id=>!directIds.Contains(id)&&LocalOnlyShow(id));
        int other=scope.Count-directIds.Count-local;
        string skip=UnsubscribeSkipSummary(local,other);
        if(direct.Length==0){
            status.Text=skip.Length>0?"未取消追番 · "+skip+"。":"所选番剧没有可取消的追番。";
            return;
        }
        if(!await WaitForClearSlot())return;
        working=true;UpdateHead();
        bool saved=false;
        try{
            if(!picked.SetEquals(scope)||direct.Any(x=>DirectStore.All.GetValueOrDefault(x.Id)!=x)){status.Text="追番列表已变化，请重新选择。";return;}
            using var confirm=Dialog("取消追番",544,239);
            Say(confirm,$"取消所选 {direct.Length} 部追番？",22,16,500,33,true);
            Say(confirm,string.Join("、",direct.Take(4).Select(x=>x.Title))+(direct.Length>4?" 等":""),22,54,500,33);
            Say(confirm,"只取消追番，已有任务和文件会保留。",22,94,500,32);
            if(local+other>0)Say(confirm,$"另有 {local+other} 项未处理，将保留。",22,127,500,32);
            var back=Command(confirm,"返回",266,181,112,()=>confirm.DialogResult=DialogResult.Cancel);
            var yes=Command(confirm,"取消追番",390,181,132,()=>confirm.DialogResult=DialogResult.OK);
            yes.ForeColor=pink;yes.BackColor=rose;
            confirm.CancelButton=back;confirm.AcceptButton=back;confirm.ActiveControl=back;
            ScaleDialog(confirm);if(testing)confirm.Opacity=0;
            if(confirm.ShowDialog(this)!=DialogResult.OK)return;
            ResetSwitchWatch();
            foreach(string sid in directIds)DirectStore.All.Remove(sid);
            try{DirectStore.Save();saved=true;}
            catch{foreach(var sub in direct)DirectStore.All[sub.Id]=sub;throw;}
            DropDirectAddIntents(directIds);
            DropDirectSubscriptionPrefs(directIds);
            picked.ExceptWith(directIds);if(picked.Count==0)anchor=null;
            calendarGrid.RefreshTiles();
            status.Text=$"已取消 {directIds.Count} 部追番 · 已有任务和文件保留"+(skip.Length>0?$" · 未处理：{skip}":"")+"。";
        }catch(Exception ex)when(CleanupError(ex)){
            if(saved){
                picked.ExceptWith(direct.Select(x=>x.Id));if(picked.Count==0)anchor=null;
                calendarGrid.RefreshTiles();
                status.Text=$"已取消 {direct.Length} 部追番，清理未完成"+(skip.Length>0?$" · 未处理：{skip}":"")+" · "+Sync.Explain(ex);
            }else status.Text="取消追番失败 · "+Sync.Explain(ex);
        }finally{working=false;UpdateHead();nextView=DateTime.MinValue;Render();}
    }
    async void Unsubscribe(string? singleId=null){
        if(working||busy){status.Text="同步结束后可退订。";return;}
        var scope=singleId==null?picked.ToHashSet():new HashSet<string>{singleId};
        if(scope.Count==0){status.Text="请先选择番剧";return;}
        var direct=DirectStore.All.Values.Where(x=>scope.Contains(x.Id)).ToArray();
        if(direct.Length>0){
            if(!await WaitForClearSlot())return;
            working=true;UpdateHead();
            bool saved=false;
            try{
                if(singleId==null&&!picked.SetEquals(scope)||
                    direct.Any(x=>DirectStore.All.GetValueOrDefault(x.Id)!=x)){status.Text="追番列表已变化，请重新选择。";return;}
                var directIds=direct.Select(x=>x.Id).ToHashSet();
                var mine=state.Jobs.Values.Where(j=>directIds.Contains(IdOf(j.Key))).ToArray();
                using var confirm=Dialog("取消追番",544,239);
                Say(confirm,$"取消所选 {direct.Length} 部追番？",22,16,500,33,true);
                Say(confirm,string.Join("、",direct.Take(4).Select(x=>x.Title))+(direct.Length>4?" 等":""),22,54,500,33);
                var clear=Put(confirm,new SwitchBox{Text=$"同时移除 {mine.Length} 项关联下载",Enabled=mine.Length>0},22,94,500,30);
                var note=Say(confirm,"已有任务和文件会保留。",22,127,500,32);
                clear.CheckedChanged+=(_,_)=>note.Text=clear.Checked?"同时回收已核对的文件，含未完成文件。":"已有任务和文件会保留。";
                var back=Command(confirm,"返回",266,181,112,()=>confirm.DialogResult=DialogResult.Cancel);
                var yes=Command(confirm,"取消追番",390,181,132,()=>confirm.DialogResult=DialogResult.OK);
                yes.ForeColor=pink;yes.BackColor=rose;
                confirm.CancelButton=back;confirm.AcceptButton=back;confirm.ActiveControl=back;
                ScaleDialog(confirm);if(testing)confirm.Opacity=0;
                if(confirm.ShowDialog(this)!=DialogResult.OK)return;
                ResetSwitchWatch();
                foreach(string sid in directIds)DirectStore.All.Remove(sid);
                try{DirectStore.Save();saved=true;}
                catch{foreach(var sub in direct)DirectStore.All[sub.Id]=sub;throw;}
                DropDirectAddIntents(directIds);
                DropDirectSubscriptionPrefs(directIds);
                if(singleId==null)picked.Clear();else picked.Remove(singleId);
                calendarGrid.RefreshTiles();
                var result=clear.Checked?(await RemoveDownloads(mine,true)).Summary():"已有任务和文件保留。";
                status.Text=$"已取消 {directIds.Count} 部追番 · {result}";
            }catch(Exception ex)when(CleanupError(ex)){
                status.Text=(saved?"已取消追番，清理未完成 · ":"取消追番失败 · ")+Sync.Explain(ex);
            }finally{working=false;UpdateHead();nextView=DateTime.MinValue;Render();}
            return;
        }
        // Local-only records (scanned folder cards and older scanned records that
        // kept a Mikan id) are library videos, not subscriptions: ignore them when
        // a tracked show is selected too, and never open the Mikan dialog for them.
        var targets=scope.Where(id=>!LocalOnlyShow(id)).ToHashSet();
        if(targets.Count==0){status.Text="本地视频不是追番订阅，可在下载列表删除记录。";return;}
        if(!prefs.MikanEnabled){status.Text="请选择正在追的番剧。";return;}
        var map=Shows();
        if(map.Count==0){status.Text="暂无可退订的番剧";return;}
        if(targets.Count>1){status.Text="每次请选择一部番剧";return;}
        string target=targets.First();
        if(!map.ContainsKey(target)){status.Text="所选番剧不在可退订列表中，请重新选择。";return;}
        using var f=Dialog("退订",556,304);
        string[] ids=singleId==null?map.Keys.ToArray():[target];
        var sel=Put(f,new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList},24,20,508,35);
        foreach(var key in ids)sel.Items.Add(map[key]);
        sel.SelectedIndex=Math.Max(0,Array.IndexOf(ids,target));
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
        var id=ids[sel.SelectedIndex];_=Work(()=>RemoveSeries(id,map[id],singleId!=null));
    }
    async Task RemoveSeries(string id,string name,bool single=false){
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
        state.Save();if(single)picked.Remove(id);else picked.Clear();
        status.Text="已停止本地追踪。"+(path==null?"已清除待选记录。":"视频目录已移至回收站。");
    }
}
