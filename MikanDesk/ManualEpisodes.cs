partial class Desk {
    Task FillLatest(){
        var ids=DirectStore.All.Keys.Where(id=>!library||picked.Count==0||picked.Contains(id)).ToArray();
        return DownloadDirectAvailable(ids,false,skipRemoved:true);
    }
    internal static List<DirectRelease> ManualChoices(DirectSubscription sub,List<DirectRelease> rows,
        Func<IEnumerable<DirectRelease>,DirectRelease> best,bool latest,bool skipRemoved,Func<int,bool> exists){
        // Filter only after choosing the latest. Otherwise a repeat click walks backwards through the season.
        var selected=ChooseEpisodes(rows,best,latestOnly:latest);
        selected.RemoveAll(r=>exists(r.Episode)||skipRemoved&&(r.Episode<sub.Baseline||sub.Dismissed.Contains(r.Episode)));
        return selected;
    }
    bool waitingForCheck;
    async Task DownloadDirectAvailable(string[] ids,bool all,bool choose=false,bool skipRemoved=false,DirectSubscription? single=null){
        if(ids.Length==0){status.Text="请先选择已追番剧";return;}
        if(checkingSubscriptions){
            if(waitingForCheck){status.Text="已有下载请求在等待同步";return;}
            status.Text="同步结束后将处理下载请求";
            waitingForCheck=true;
            try{while(checkingSubscriptions&&!IsDisposed&&!quit)await Task.Delay(100);}
            finally{waitingForCheck=false;}
            if(IsDisposed||quit)return;
        }
        if(switchRunning||directWorking||directPlanning||busy||working){
            status.Text="正在处理其他任务，请稍后重试";return;
        }
        directWorking=true;UpdateDownloadControls();
        int added=0,failed=0,skipped=0;
        string note="";
        try{
            foreach(string id in ids.Distinct()){
                var sub=single??DirectStore.All.GetValueOrDefault(id);
                if(sub==null||sub.Id!=id||skipRemoved&&state.Blocked.Contains(id))continue;
                if(IsDisposed||quit)return;
                status.Text="正在检索 · "+sub.Title;
                var (rows,error)=await LookupEpisodes(sub,0,all||choose);
                if(IsDisposed||quit)return;
                if(single==null&&DirectStore.All.GetValueOrDefault(id)!=sub){note="追番已取消";continue;}
                if(rows.Count==0){
                    if(error.Length>0){failed++;note="检索失败，请稍后重试";}else note="暂无可下载的剧集";
                    continue;
                }
                bool Exists(int ep)=>state.Jobs.ContainsKey(id+"-"+ep);
                var choices=ManualChoices(sub,rows,BestDirectRelease,!all&&!choose,skipRemoved,Exists);
                if(choices.Count==0){skipped++;note=skipRemoved?"没有需要补的最新集":"所选剧集已在列表中";continue;}
                if(choose){
                    choices=PickDirectEpisodes(sub,choices);
                    if(choices.Count==0){status.Text="已取消选集";return;}
                }
                if(single==null&&DirectStore.All.GetValueOrDefault(id)!=sub){note="追番已取消";continue;}
                status.Text="正在添加 · "+sub.Title;
                await client.Connect();
                int before=state.Jobs.Count;
                sub.LastError="";
                await AddDirectReleases(sub,choices,JobOrigin.DirectSelection,detached:single!=null);
                added+=state.Jobs.Count-before;
                if(sub.LastError.Length>0){note=sub.LastError;failed++;}
                else if(state.Jobs.Count==before)note="该资源已在列表中";
            }
            if(single==null)DirectStore.Save();
            if(added>0){
                status.Text=$"已添加 {added} 集"+(Paused?" · 等待继续下载":"")+(failed>0?$" · {failed} 部失败":"");
                try{tasks=(await client.List()).ToDictionary(t=>t.hash);}catch(Exception ex){Sync.Note("等待下载器更新 · "+Sync.Explain(ex));}
            }else status.Text=failed>0?$"{failed} 部未添加 · "+note:skipped==ids.Length&&skipRemoved?"没有需要补的最新集":note.Length>0?note:"没有可添加的剧集";
        }catch(Exception ex){status.Text=Sync.Explain(ex);Sync.Note("手动下载 · "+status.Text);}
        finally{
            directWorking=false;nextView=DateTime.MinValue;
            if(!IsDisposed){UpdateDownloadControls();Render();}
        }
    }
    List<DirectRelease> PickDirectEpisodes(DirectSubscription sub,List<DirectRelease> choices){
        using var f=Dialog("选集下载",540,415);
        Say(f,sub.Title,24,12,492,36,true);
        var panel=Put(f,new FlowLayoutPanel{AutoScroll=true,WrapContents=true,BackColor=paper},20,64,504,264);
        var buttons=new Dictionary<DirectRelease,SoftButton>();
        var selected=new HashSet<DirectRelease>();
        var submit=Command(f,"下载所选",368,353,148,()=>f.DialogResult=DialogResult.OK,true);
        Command(f,"取消",254,353,104,f.Close);
        SoftButton toggle=null!;
        toggle=Command(f,"全选",24,353,99,()=>{
            if(selected.Count==choices.Count)selected.Clear();else selected.UnionWith(choices);
            RefreshSelection();
        });
        Command(f,"最新集",132,353,104,()=>{selected.Clear();selected.Add(choices[^1]);RefreshSelection();});
        void RefreshSelection(){
            foreach(var (episode,button) in buttons){
                button.BackColor=selected.Contains(episode)?aqua:soft;
                button.ForeColor=selected.Contains(episode)?Color.White:ink;
            }
            toggle.Text=selected.Count==choices.Count?"取消全选":"全选";
            submit.Text=(PausedQueue?"加入队列":"下载所选")+$" ({selected.Count})";
            submit.Enabled=selected.Count>0;
        }
        panel.SuspendLayout();
        using var releaseTip=new ToolTip();
        foreach(var release in choices.AsEnumerable().Reverse()){
            var b=Command(panel,$"第 {release.Episode} 集",0,0,110,()=>{
                if(!selected.Add(release))selected.Remove(release);
                RefreshSelection();
            });
            b.Margin=new Padding(4);
            buttons.Add(release,b);
            releaseTip.SetToolTip(b,release.Title);
        }
        panel.ResumeLayout();
        RefreshSelection();ScaleDialog(f);
        if(testing)f.Opacity=0;
        return f.ShowDialog(this)==DialogResult.OK?choices.Where(selected.Contains).ToList():[];
    }
}
