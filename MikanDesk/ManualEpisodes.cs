partial class Desk {
    internal static string EpisodeSpan(IEnumerable<int> episodes){
        var parts=new List<string>();
        int start=0,last=0;
        void Append(){if(start>0)parts.Add(start==last?start.ToString():$"{start}–{last}");}
        foreach(int n in episodes.Where(n=>n>0).Distinct().Order()){
            if(start==0||n!=last+1){Append();start=n;}
            last=n;
        }
        Append();
        return parts.Count<=4?string.Join("、",parts):string.Join("、",parts.Take(3))+"…";
    }
    internal static int[] SeriesGaps(IEnumerable<int> found,int knownLatest,Func<int,bool> exists){
        var ids=found.ToHashSet();
        int end=Math.Clamp(Math.Max(knownLatest,ids.DefaultIfEmpty().Max()),0,1899);
        return Enumerable.Range(1,end).Where(n=>!ids.Contains(n)&&!exists(n)).ToArray();
    }
    bool ConfirmSeries(DirectSubscription sub,List<DirectRelease> choices,int[] gaps){
        using var f=Dialog("下载全集",464,223);
        Say(f,sub.Title,24,10,416,36,true);
        long bytes=choices.Sum(r=>Math.Max(0,r.Size));
        var size=choices.All(r=>r.Size>0)?$"  ·  {bytes/1073741824d:0.##} GiB":"";
        Say(f,$"可添加 {choices.Count} 集{size}  ·  1080p",24,54,416,30);
        Say(f,gaps.Length>0?$"未找到 {gaps.Length} 集 · {EpisodeSpan(gaps)}":$"待添加 · 第 {EpisodeSpan(choices.Select(r=>r.Episode))} 集",24,87,416,27);
        Say(f,PausedQueue?"继续下载后，最新集完成再补特典。":"最新集完成后补片头、片尾、特典和 OVA。",24,115,416,28);
        Command(f,"取消",168,163,112,f.Close);
        Command(f,PausedQueue?"加入队列":gaps.Length>0?"下载已找到的":"下载全集",292,163,148,()=>f.DialogResult=DialogResult.OK,true);
        ScaleDialog(f);if(testing)f.Opacity=0;
        return f.ShowDialog(this)==DialogResult.OK;
    }
    async IAsyncEnumerable<(DirectSubscription Sub,SearchResult Result)> SearchManual(
        string[] ids,DirectSubscription? single,bool backfill,bool sync,SearchResult? prepared){
        int revision=pauseRevision;
        var requested=ids.Distinct().Select(id=>single??DirectStore.All.GetValueOrDefault(id))
            .OfType<DirectSubscription>().Where(s=>!sync||!state.Blocked.Contains(s.Id)).ToArray();
        async Task<SearchResult> Read(DirectSubscription s){
            if(prepared!=null&&ids.Length==1&&!backfill)return prepared;
            if(single==null&&DirectStore.All.GetValueOrDefault(s.Id)!=s)return new([],"");
            if(sync&&single==null)RefreshReleaseSources(s);
            try{return sync&&!backfill&&single==null?await ReadFollow(s,0):await LookupEpisodes(s,0,backfill);}
            catch(Exception ex){return new([],Sync.Explain(ex));}
        }
        int done=0;
        bool Interrupted()=>IsDisposed||quit||PausedQueue||revision!=pauseRevision;
        void Report(DirectSubscription sub)=>status.Text=$"检索 {++done}/{requested.Length} · {sub.Title}";
        var reads=sync&&!backfill&&single==null
            ?CheckReads(requested,Read,Interrupted,false,Watching(),Report)
            :OrderedReads(requested,Read,Interrupted,false,Report);
        await foreach(var (sub,result) in reads){
            yield return (sub,result!);
        }
    }
    internal static List<DirectRelease> ManualChoices(DirectSubscription sub,List<DirectRelease> rows,
        Func<IEnumerable<DirectRelease>,DirectRelease> best,bool latest,bool skipRemoved,Func<int,bool> exists){
        // Filter only after choosing the latest. Otherwise a repeat click walks backwards through the season.
        var selected=ChooseEpisodes(rows,best,latestOnly:latest);
        selected.RemoveAll(r=>exists(r.Episode)||skipRemoved&&(r.Episode<sub.Baseline||sub.Dismissed.Contains(r.Episode)));
        return selected;
    }
    // "立即同步" is the timer's catch-up, not the manual "追番并下最新集" click:
    // with a confirmed boundary it starts every episode past that boundary
    // (unless "只追最新集" is on) and only falls back to the current episode
    // when IncludeCurrent allows it. An unconfirmed baseline keeps the old
    // latest-only behavior and never backfills history.
    internal static List<DirectRelease> SyncChoices(DirectSubscription sub,List<DirectRelease> rows,
        Func<IEnumerable<DirectRelease>,DirectRelease> best,bool latestOnly,Func<int,bool> exists){
        if(sub.Baseline<0)return ManualChoices(sub,rows,best,true,true,exists);
        var selected=ChooseEpisodes(rows,best,sub.Baseline,latestOnly)
            .Where(r=>!exists(r.Episode)&&!sub.Dismissed.Contains(r.Episode)).ToList();
        if(selected.Count==0&&sub.IncludeCurrent&&sub.Baseline>0)
            selected=ManualChoices(sub,rows,best,true,true,exists);
        if(!latestOnly){
            var missing=rows.Where(r=>sub.RestoreEpisodes.ContainsKey(r.Episode)&&!exists(r.Episode)&&
                !sub.Dismissed.Contains(r.Episode)&&r.ExtraLabel==null&&(r.Source!="NYAA"||r.Seeders>0));
            foreach(var group in missing.GroupBy(r=>r.Episode)){
                selected.RemoveAll(r=>r.Episode==group.Key);
                selected.Add(group.FirstOrDefault(r=>r.Hash==sub.RestoreEpisodes[group.Key])??best(group));
            }
        }
        return SyncOrder(selected,rows);
    }
    static List<DirectRelease> SyncOrder(List<DirectRelease> selected,List<DirectRelease> rows){
        int latest=rows.Select(r=>r.Episode).DefaultIfEmpty().Max();
        return selected.OrderByDescending(r=>r.Episode==latest).ThenBy(r=>r.Episode).ToList();
    }
    bool SyncReserved(string id,int ep){
        string key=id+"-"+ep;
        var plan=DirectPlanStore.Data;
        return DirectStore.All.GetValueOrDefault(id)?.ExternalDetached.Contains(ep)==true||
            state.Jobs.ContainsKey(key)||state.Jobs.ContainsKey(EditionKey(key))||
            state.DirectSwitches.GetValueOrDefault(key)?.Pending()==true||
            plan.Active&&plan.Queue.Any(q=>q.SubscriptionId==id&&q.Episode==ep)||
            prefs.ManualThrough.TryGetValue(id,out int through)&&ep<=through;
    }
    List<DirectRelease> FollowChoices(DirectSubscription sub,List<DirectRelease> rows){
        bool latest=prefs.LatestOnly.Contains(sub.Id);
        int newest=rows.Select(r=>r.Episode).DefaultIfEmpty().Max();
        int known=state.Jobs.Values.Where(j=>j.Key==sub.Id+"-"+j.Episode||j.Key==EditionKey(sub.Id+"-"+j.Episode)).Select(j=>j.Episode).DefaultIfEmpty().Max();
        // A partial index cannot turn an older release into the newest episode.
        if(latest){
            var plan=DirectPlanStore.Data;
            if(newest<known||sub.RestoreEpisodes.Keys.Any(ep=>ep>newest)||sub.ExternalDetached.Any(ep=>ep>newest)||
                sub.Dismissed.Any(ep=>ep>newest)||plan.Active&&plan.Queue.Any(q=>q.SubscriptionId==sub.Id&&q.Episode>newest)||
                state.DirectSwitches.Values.Any(s=>s.Pending()&&IdOf(s.OldJob.Key)==sub.Id&&s.OldJob.Episode>newest)||
                state.DirectAddIntents.Values.Any(i=>i.SubscriptionId==sub.Id&&i.Release.Episode>newest))return [];
        }
        bool Reserved(int ep)=>SyncReserved(sub.Id,ep)||
            ep==sub.Baseline&&known>ep&&!sub.RestoreEpisodes.ContainsKey(ep);
        var usable=rows.Where(r=>r.ExtraLabel==null&&(r.Source!="NYAA"||r.Seeders>0)&&
            (!sub.RestoreEpisodes.ContainsKey(r.Episode)||!DirectSwitchPolicy.Used(state,tasks.Values,r.Hash)&&
                !state.EditionBackups.ContainsKey(r.Hash))).ToList();
        var chosen=SyncChoices(sub,usable,g=>FollowRelease(sub,g),latest,Reserved);
        if(latest)chosen.RemoveAll(r=>r.Episode!=newest);
        return SyncOrder(chosen,rows);
    }
    // One-off, user-requested repair for the followed show whose first episode
    // is missing. Only this subscription is opted in; no other show or older
    // episode changes its automatic-sync boundary.
    internal const string FirstEpisodeRepairSubscription="839940559";
    internal static bool NeedsFirstEpisode(DirectSubscription sub,Func<int,bool> exists)=>
        sub.Baseline>1&&!sub.Dismissed.Contains(1)&&!exists(1);
    internal static DirectRelease? FirstEpisodeChoice(IEnumerable<DirectRelease> rows,DirectSubscription sub,
        Func<IEnumerable<DirectRelease>,DirectRelease> best,Func<int,bool> exists,bool enabled){
        if(!enabled||!NeedsFirstEpisode(sub,exists))return null;
        var first=rows.Where(r=>r.Episode==1).ToArray();
        return first.Length==0?null:best(first);
    }
    bool waitingForCheck;
    async Task DownloadDirectAvailable(string[] ids,bool all,bool choose=false,bool skipRemoved=false,DirectSubscription? single=null,SearchResult? prepared=null){
        if(BlockedByPause())return;
        int revision=pauseRevision;
        if(ids.Length==0){status.Text="请先选择已追番剧";return;}
        if(checkingSubscriptions){
            if(waitingForCheck){status.Text="已有下载请求在等待同步";return;}
            status.Text="同步结束后将处理下载请求";
            waitingForCheck=true;
            try{while(checkingSubscriptions&&!IsDisposed&&!quit)await Task.Delay(100);}
            finally{waitingForCheck=false;}
            if(IsDisposed||quit||PausedQueue||revision!=pauseRevision)return;
        }
        if(switchRunning||directWorking||directPlanning||busy||working){
            status.Text="正在处理其他任务，请稍后重试";return;
        }
        directWorking=true;
        var beforeSync=skipRemoved?state.Jobs.Keys.ToHashSet():null;
        if(skipRemoved)status.Text="正在重新同步…";
        if(skipRemoved){manualSync=true;directFailed=false;Stats();}else UpdateDownloadControls();
        var restoring=skipRemoved?ids.Distinct().SelectMany(id=>DirectStore.All.TryGetValue(id,out var sub)
            ?sub.RestoreEpisodes.Keys.Select(n=>id+"-"+n):Enumerable.Empty<string>()).Where(k=>!state.Jobs.ContainsKey(k)).ToHashSet():null;
        int added=0,failed=0,skipped=0,unavailable=0;
        var newHeads=new List<string>();
        var upgrades=new List<(DirectSubscription,List<DirectRelease>)>();
        string note="",gapNote="";
        try{
            if(skipRemoved&&Watching() is {} playing)ids=ids.OrderByDescending(id=>id==playing).ToArray();
            await foreach(var (sub,result) in SearchManual(ids,single,all||choose,skipRemoved,prepared)){
                var id=sub.Id;
                var (rows,error)=result;
                if(IsDisposed||quit||PausedQueue||revision!=pauseRevision)return;
                if(single==null&&DirectStore.All.GetValueOrDefault(id)!=sub){note="追番已取消";continue;}
                // Only a subscription sync check owns the timer's retry state;
                // a one-off or manual selection must not move LastAttemptUtc or
                // clear a pending partial error.
                bool syncCheck=single==null&&skipRemoved;
                if(syncCheck){sub.LastAttemptUtc=DateTime.UtcNow;sub.LastError=error;}
                if(rows.Count==0){
                    if(error.Length>0)failed++;else unavailable++;
                    note=result.EmptyHint;
                    continue;
                }
                bool Exists(int ep)=>state.Jobs.ContainsKey(id+"-"+ep);
                // Show the same episode numbers even after automatic sync has added a job.
                var choices=choose?ChooseEpisodes(rows,BestDirectRelease):skipRemoved&&!all
                    ?FollowChoices(sub,rows)
                    :ManualChoices(sub,rows,BestDirectRelease,!all,skipRemoved,Exists);
                if(syncCheck)upgrades.Add((sub,rows));
                if(skipRemoved&&choices.Count==0&&rows.Max(r=>r.Episode)<sub.Baseline){
                    if(error.Length>0){failed++;note=error;}else{unavailable++;note="暂未找到最新集";}
                    continue;
                }
                int[] gaps=[];
                if(all){
                    int known=state.Jobs.Values.Where(j=>IdOf(j.Key)==id).Select(j=>j.Episode).DefaultIfEmpty().Max();
                    gaps=SeriesGaps(rows.Select(r=>r.Episode),Math.Max(known,sub.Baseline),Exists);
                    if(gaps.Length>0)gapNote=$"未找到 {gaps.Length} 集 · {EpisodeSpan(gaps)}";
                }
                if(all&&choices.Count==0&&gaps.Length==0&&rows.Count>0){
                    if(!ConfirmExtras(sub)){status.Text="已取消";return;}
                    ScheduleExtras(id,Math.Max(sub.Baseline,rows.Max(r=>r.Episode)));state.Save();
                    status.Text="最新集完成后检查特典";return;
                }
                if(syncCheck&&choices.Count==0&&error.Length==0&&sub.RestoreEpisodes.Keys.Any(ep=>!SyncReserved(id,ep))&&!prefs.LatestOnly.Contains(id)){
                    unavailable++;note="暂无可用的已播集 · 可立即同步重试";continue;
                }
                if(choices.Count==0){
                    if(error.Length>0){failed++;note=error;}
                    else{skipped++;note=gapNote.Length>0?gapNote:skipRemoved?"没有需要补的最新集":"所选剧集已在列表中";}
                    continue;
                }
                if(all&&!ConfirmSeries(sub,choices,gaps)){status.Text="已取消下载";return;}
                if(choose){
                    while(true){
                        choices=PickDirectEpisodes(sub,choices,error,out bool retry);
                        if(!retry)break;
                        status.Text="正在重新检索 · "+sub.Title;
                        SearchResult fresh;
                        // Keep the rows already found even when the retry fails for a
                        // reason this build cannot classify; only the wording differs.
                        try{fresh=await LookupEpisodes(sub,0,true);}
                        catch(Exception ex){fresh=new([],IsSearchFailure(ex)?SearchIssue(ex).Title:"重新检索失败");}
                        if(IsDisposed||quit||PausedQueue||revision!=pauseRevision)return;
                        if(single==null&&DirectStore.All.GetValueOrDefault(id)!=sub){status.Text="追番已取消";return;}
                        rows=MergeReleases(rows.Concat(fresh.Rows));
                        error=fresh.Error;
                        choices=ChooseEpisodes(rows,BestDirectRelease);
                    }
                    if(choices.Count==0){status.Text="已取消选集";return;}
                }
                if(single==null&&DirectStore.All.GetValueOrDefault(id)!=sub){note="追番已取消";continue;}
                status.Text="正在添加 · "+sub.Title;
                try{await ConnectForQueue();}
                catch(Exception ex){
                    status.Text="下载器连接失败 · "+Sync.Explain(ex);
                    if(syncCheck){sub.LastError=status.Text;directFailed=true;DirectStore.Save();}
                    return;
                }
                if(PausedQueue||revision!=pauseRevision)return;
                int before=state.Jobs.Count;
                sub.LastError="";
                await AddDirectReleases(sub,choices,
                    skipRemoved?JobOrigin.AutoFollow:JobOrigin.DirectSelection,detached:single!=null,userInitiated:true,alternatives:rows);
                if(all||state.Jobs.Count>before){
                    ScheduleExtras(id,Math.Max(sub.Baseline,rows.Max(x=>x.Episode)));state.Save();
                }
                added+=state.Jobs.Count-before;
                if(skipRemoved&&state.Jobs.Count>before)newHeads.Add(id+"-"+choices.Max(r=>r.Episode));
                if(sub.LastError.Length>0){note=sub.LastError;failed++;}
                else if(error.Length>0){if(syncCheck)sub.LastError=error;note=error;failed++;}
                else if(state.Jobs.Count==before)note="该资源已在列表中";
            }
            // Save changes from accepted rows, even if a later read was
            // interrupted. Only a current request may finalize feedback.
            if(single==null)DirectStore.Save();
            if(IsDisposed||quit||PausedQueue||revision!=pauseRevision)return;
            if(added>0){
                status.Text=(restoring?.Count(state.Jobs.ContainsKey)==added?$"已重新加入 {added} 集":$"已添加 {added} 集")+(Paused?" · 等待继续下载":"")+(failed>0?$" · {failed} 部失败":"")+(unavailable>0?$" · {unavailable} 部暂无资源":"");
                if(gapNote.Length>0)status.Text+=" · "+gapNote;
                try{tasks=(await client.List()).ToDictionary(t=>t.hash);}catch(Exception ex){Sync.Note("等待下载器更新 · "+Sync.Explain(ex));}
            }else status.Text=failed>0?$"{failed} 部未添加 · "+(ids.Length==1?note:"请稍后重试"):unavailable>0?(ids.Length==1?note:$"{unavailable} 部暂无可下载的剧集"):skipped==ids.Length&&skipRemoved?"追番已是最新":note.Length>0?note:"没有可添加的剧集";
            if(skipRemoved){
                await PrioritizeSync(newHeads);
                int staged=await UpgradeHistory(upgrades,revision);
                if(staged>0)status.Text=$"正在下载 {staged} 个简日双语版 · 保留原版"+(failed>0?$" · {failed} 部失败":"");
                directFailed=failed>0;
                NotifyFollow(beforeSync!);
                Sync.Note("同步下载 · "+status.Text);
            }
        }catch(Exception ex){if(skipRemoved)directFailed=true;status.Text=Sync.Explain(ex);Sync.Note("手动下载 · "+status.Text);}
        finally{
            manualSync=false;directWorking=false;nextView=DateTime.MinValue;
            if(!IsDisposed){UpdateDownloadControls();Render();}
        }
    }
    List<DirectRelease> PickDirectEpisodes(DirectSubscription sub,List<DirectRelease> episodes,string error,out bool retry){
        bool incomplete=error.Length>0;
        bool Exists(DirectRelease release)=>state.Jobs.ContainsKey(sub.Id+"-"+release.Episode);
        var choices=episodes.Where(r=>!Exists(r)).ToList();
        using var f=Dialog("选集下载",540,415);
        Say(f,sub.Title,24,12,492,36,true);
        SoftButton? refresh=null;
        Label? warning=null;
        if(incomplete){
            warning=Say(f,"",24,50,370,36);
            warning.ForeColor=Night?Color.Salmon:DangerB;
            refresh=Command(f,"重新检索",402,50,114,()=>f.DialogResult=DialogResult.Retry);
        }
        var panel=Put(f,new FlowLayoutPanel{AutoScroll=true,WrapContents=true,BackColor=paper},20,incomplete?96:64,504,incomplete?232:264);
        var buttons=new Dictionary<DirectRelease,SoftButton>();
        var selected=new HashSet<DirectRelease>();
        var submit=Command(f,"下载所选",368,353,148,()=>f.DialogResult=DialogResult.OK,true);
        Command(f,"取消",254,353,104,f.Close);
        SoftButton toggle=null!;
        toggle=Command(f,"全选",24,353,99,()=>{
            if(selected.Count==choices.Count)selected.Clear();else selected.UnionWith(choices);
            RefreshSelection();
        });
        toggle.Enabled=choices.Count>0;
        var latest=episodes[^1];
        Command(f,"最新集",132,353,104,()=>{selected.Clear();selected.Add(latest);RefreshSelection();}).Enabled=!Exists(latest);
        void RefreshSelection(){
            foreach(var (episode,button) in buttons){
                button.BackColor=selected.Contains(episode)?aqua:soft;
                button.ForeColor=selected.Contains(episode)?Color.White:ink;
            }
            toggle.Text=selected.Count>0&&selected.Count==choices.Count?"取消全选":"全选";
            submit.Text=(PausedQueue?"加入队列":"下载所选")+$" ({selected.Count})";
            submit.Enabled=selected.Count>0;
            if(refresh!=null&&warning!=null){
                refresh.Enabled=selected.Count==0;
                warning.Text=PartialHint(error,episodes.Count,selected.Count>0);
            }
        }
        panel.SuspendLayout();
        foreach(var release in episodes.AsEnumerable().Reverse()){
            if(Exists(release)){
                var existing=Command(panel,$"{release.Episode} · 已有",0,0,110,()=>{});
                existing.Enabled=false;
                existing.Margin=new Padding(4);
                continue;
            }
            var b=Command(panel,$"第 {release.Episode} 集",0,0,110,()=>{
                if(!selected.Add(release))selected.Remove(release);
                RefreshSelection();
            });
            b.Margin=new Padding(4);
            buttons.Add(release,b);
        }
        panel.ResumeLayout();
        foreach(var button in f.Controls.OfType<SoftButton>())button.Outlined=true;
        RefreshSelection();ScaleDialog(f);
        if(testing)f.Opacity=0;
        var outcome=f.ShowDialog(this);
        retry=outcome==DialogResult.Retry;
        return outcome==DialogResult.OK?choices.Where(r=>selected.Contains(r)&&!Exists(r)).ToList():[];
    }
}
