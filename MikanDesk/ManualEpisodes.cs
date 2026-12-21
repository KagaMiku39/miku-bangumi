partial class Desk {
    bool ConfirmSeries(DirectSubscription sub,List<DirectRelease> choices){
        using var f=Dialog("下载全集",464,223);
        Say(f,sub.Title,24,10,416,36,true);
        long bytes=choices.Sum(r=>Math.Max(0,r.Size));
        var size=choices.All(r=>r.Size>0)?$"  ·  {bytes/1073741824d:0.##} GiB":"";
        Say(f,$"可添加 {choices.Count} 集{size}  ·  1080p",24,54,416,30);
        Say(f,"仅下载已找到的集数，跳过已有任务。",24,87,416,27);
        Say(f,PausedQueue?"全局暂停中，继续后开始下载。":Host.Root,24,115,416,28);
        Command(f,"取消",168,163,112,f.Close);
        Command(f,PausedQueue?"加入队列":"下载全集",292,163,148,()=>f.DialogResult=DialogResult.OK,true);
        ScaleDialog(f);if(testing)f.Opacity=0;
        return f.ShowDialog(this)==DialogResult.OK;
    }
    async IAsyncEnumerable<(DirectSubscription Sub,SearchResult Result)> SearchManual(
        string[] ids,DirectSubscription? single,bool backfill,bool sync,SearchResult? prepared){
        var requested=ids.Distinct().Select(id=>single??DirectStore.All.GetValueOrDefault(id))
            .OfType<DirectSubscription>().Where(s=>!sync||!state.Blocked.Contains(s.Id)).ToArray();
        async Task<SearchResult> Read(DirectSubscription s){
            if(prepared!=null&&ids.Length==1&&!backfill)return prepared;
            try{return await LookupEpisodes(s,0,backfill);}
            catch(Exception ex){return new([],Sync.Explain(ex));}
        }
        int done=0;
        foreach(var batch in requested.Chunk(3)){
            if(IsDisposed||quit)yield break;
            var reads=batch.Select(Read).ToArray();
            for(int i=0;i<batch.Length;i++){
                var sub=batch[i];
                status.Text=$"检索 {++done}/{requested.Length} · {sub.Title}";
                yield return (sub,await reads[i]);
            }
        }
    }
    internal static List<DirectRelease> ManualChoices(DirectSubscription sub,List<DirectRelease> rows,
        Func<IEnumerable<DirectRelease>,DirectRelease> best,bool latest,bool skipRemoved,Func<int,bool> exists){
        // Filter only after choosing the latest. Otherwise a repeat click walks backwards through the season.
        var selected=ChooseEpisodes(rows,best,latestOnly:latest);
        selected.RemoveAll(r=>exists(r.Episode)||skipRemoved&&(r.Episode<sub.Baseline||sub.Dismissed.Contains(r.Episode)));
        return selected;
    }
    bool waitingForCheck;
    async Task DownloadDirectAvailable(string[] ids,bool all,bool choose=false,bool skipRemoved=false,DirectSubscription? single=null,SearchResult? prepared=null){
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
        int added=0,failed=0,skipped=0,unavailable=0;
        var newHeads=new List<string>();
        var upgrades=new List<(DirectSubscription,DirectRelease)>();
        string note="";
        try{
            await foreach(var (sub,result) in SearchManual(ids,single,all||choose,skipRemoved,prepared)){
                var id=sub.Id;
                var (rows,error)=result;
                if(IsDisposed||quit)return;
                if(single==null&&DirectStore.All.GetValueOrDefault(id)!=sub){note="追番已取消";continue;}
                if(rows.Count==0){
                    if(error.Length>0){failed++;note="检索失败，请稍后重试";}else{unavailable++;note="暂无可下载的剧集";}
                    continue;
                }
                bool Exists(int ep)=>state.Jobs.ContainsKey(id+"-"+ep);
                var choices=ManualChoices(sub,rows,BestDirectRelease,!all&&!choose,skipRemoved,Exists);
                if(skipRemoved&&rows.Max(r=>r.Episode)<sub.Baseline){unavailable++;note="暂未找到最新集";continue;}
                if(skipRemoved&&choices.Count==0)ConsiderBilingual(sub,rows,upgrades);
                if(choices.Count==0){skipped++;note=skipRemoved?"没有需要补的最新集":"所选剧集已在列表中";continue;}
                if(all&&!ConfirmSeries(sub,choices)){status.Text="已取消下载";return;}
                if(choose){
                    choices=PickDirectEpisodes(sub,choices);
                    if(choices.Count==0){status.Text="已取消选集";return;}
                }
                if(single==null&&DirectStore.All.GetValueOrDefault(id)!=sub){note="追番已取消";continue;}
                status.Text="正在添加 · "+sub.Title;
                try{await ConnectForQueue();}
                catch(Exception ex){status.Text="下载器连接失败 · "+Sync.Explain(ex);return;}
                int before=state.Jobs.Count;
                sub.LastError="";
                await AddDirectReleases(sub,choices,skipRemoved?JobOrigin.AutoFollow:JobOrigin.DirectSelection,detached:single!=null,userInitiated:true);
                added+=state.Jobs.Count-before;
                if(skipRemoved&&state.Jobs.Count>before)newHeads.Add(id+"-"+choices.Max(r=>r.Episode));
                if(sub.LastError.Length>0){note=sub.LastError;failed++;}
                else if(state.Jobs.Count==before)note="该资源已在列表中";
            }
            if(single==null)DirectStore.Save();
            if(added>0){
                status.Text=$"已添加 {added} 集"+(Paused?" · 等待继续下载":"")+(failed>0?$" · {failed} 部失败":"")+(unavailable>0?$" · {unavailable} 部暂无资源":"");
                try{tasks=(await client.List()).ToDictionary(t=>t.hash);}catch(Exception ex){Sync.Note("等待下载器更新 · "+Sync.Explain(ex));}
            }else status.Text=failed>0?$"{failed} 部未添加 · "+(ids.Length==1?note:"请稍后重试"):unavailable>0?$"{unavailable} 部暂无可下载的剧集":skipped==ids.Length&&skipRemoved?"追番已是最新":note.Length>0?note:"没有可添加的剧集";
            if(skipRemoved){
                await PrioritizeSync(newHeads);
                int staged=await StageBilingual(upgrades);
                if(staged>0)status.Text=$"正在下载 {staged} 个简日双语版 · 保留原版";
                Sync.Note("同步下载 · "+status.Text);
            }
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
