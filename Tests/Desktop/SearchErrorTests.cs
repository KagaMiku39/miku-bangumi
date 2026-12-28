using System.Net.Http;

// REQ-013: a partial source failure must not be swallowed by the episodes that
// did load, nor cleared by a successful add. A manual sync records the error
// for the two-minute timer retry and reports it instead of claiming the follow
// is up to date; a clean round clears it again.
partial class Desk {
    internal static void ExerciseSearchErrorRetention(){
        var qb=new Phase54Qb();
        using var http=new HttpClient(qb){BaseAddress=new Uri("http://fake.invalid/")};
        using var desk=new Desk(new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
        desk.ShowInTaskbar=false;desk.Opacity=0;desk.Show();
        var previousContext=SynchronizationContext.Current;
        using var uiContext=new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(uiContext);
        try{
            desk.P54ResetDesk(qb);
            desk.prefs.AutoSync=false;desk.prefs.MikanEnabled=false;desk.prefs.UpgradeBilingual=false;
            string id="860200001",name="部分源错误",folder=Path.Combine(Host.Root,Feed.FolderName(name));
            const string partial="蜜柑计划 暂时不可用";
            var rows=new List<DirectRelease>();
            string error="";
            int lookups=0;
            desk.LookupEpisodes=(s,after,backfill)=>{lookups++;return Task.FromResult(new SearchResult(rows.ToList(),error));};
            List<DirectRelease> Releases(int from,int to)=>Enumerable.Range(from,to-from+1)
                .Select(ep=>P54Row($"{name} 第{ep:00}集 [1080p][简体]",P54Hash($"search:{name}:{ep}"),"动漫花园",ep,300,400_000_000,40)).ToList();
            void Seed(int ep){string key=id+"-"+ep;desk.state.Jobs[key]=new Job(key,name,ep,$"{name} 第{ep:00}集 [1080p][简体]",P54Hash($"accept:{id}:{ep}"),folder,Size:400_000_000,Origin:JobOrigin.AutoFollow);}
            var sub=new DirectSubscription{Id=id,Title=name,Baseline=2,IncludeCurrent=true};
            DirectStore.All[id]=sub;
            Seed(1);Seed(2);
            // 1) One source fails while 4 is hidden; 3 and 5 load and must start.
            rows=Releases(1,5).Where(r=>r.Episode!=4).ToList();error=partial;
            int before=qb.AddAccepted.Count;
            desk.P54PumpTask(desk.RefreshAll(),"manual partial error");
            var persisted=System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,DirectSubscription>>(File.ReadAllBytes("direct-subs.json"))!;
            DesktopTests.Check(qb.AddAccepted.Skip(before).SequenceEqual(new[]{P54Hash($"search:{name}:5"),P54Hash($"search:{name}:3")})&&
                desk.state.Jobs.ContainsKey(id+"-3")&&desk.state.Jobs.ContainsKey(id+"-5")&&!desk.state.Jobs.ContainsKey(id+"-4")&&
                sub.LastError==partial&&persisted[id].LastError==partial,
                "REQ-013 partial source error survives successful manual additions and is persisted");
            DesktopTests.Check(desk.status.Text.Contains("已添加 2 集")&&desk.status.Text.Contains("1 部失败")&&!desk.status.Text.Contains("已是最新"),
                "REQ-013 manual sync reports a partial source failure next to the added count");
            // 2) Click again while the source is still failing: nothing new, but
            // the failure must stay visible instead of "up to date".
            before=qb.AddAttempts.Count;
            desk.P54PumpTask(desk.RefreshAll(),"manual partial error repeat");
            DesktopTests.Check(qb.AddAttempts.Count==before&&sub.LastError==partial&&desk.state.Jobs.Count==4&&
                desk.status.Text.Contains("未添加")&&desk.status.Text.Contains(partial)&&!desk.status.Text.Contains("已是最新"),
                "REQ-013 repeated manual sync keeps the partial error visible instead of claiming up to date");
            // 3) A manual check records LastAttemptUtc: a stale timer must not
            // refetch immediately after the click, and the recorded error then
            // drives the two-minute backoff.
            sub.LastAttemptUtc=DateTime.UtcNow.AddMinutes(-20);
            int checks=lookups;
            desk.P54PumpTask(desk.RefreshAll(),"manual partial error with stale timer");
            desk.initialFollowCheck=false;
            desk.P54PumpTask(desk.SyncDirect(),"timer right after manual partial error");
            DesktopTests.Check(lookups==checks+1&&sub.LastAttemptUtc>DateTime.UtcNow.AddSeconds(-10),
                "REQ-013 a manual check records the attempt so a stale timer does not refetch immediately");
            int afterManual=lookups;
            // 4) The recorded error drives the timer backoff: no check before
            // two minutes, then one clean retry fills the gap and clears it.
            sub.LastAttemptUtc=DateTime.UtcNow.AddSeconds(-60);
            desk.P54PumpTask(desk.SyncDirect(),"timer before backoff");
            DesktopTests.Check(lookups==afterManual,"REQ-013 recorded partial error keeps the two-minute timer backoff");
            rows=Releases(1,5);error="";
            sub.LastAttemptUtc=DateTime.UtcNow.AddMinutes(-3);
            desk.P54PumpTask(desk.SyncDirect(),"timer after partial recovery");
            DesktopTests.Check(lookups==afterManual+1&&sub.LastError==""&&desk.state.Jobs.ContainsKey(id+"-4")&&desk.state.Jobs.Count==5,
                "REQ-013 timer retry after a partial failure adds the missing episode and clears the error");
            // 5) A clean manual check moves the next check out to the normal
            // interval instead of letting the timer refetch right away.
            sub.LastAttemptUtc=DateTime.UtcNow.AddMinutes(-20);
            desk.P54PumpTask(desk.RefreshAll(),"manual clean sync");
            checks=lookups;
            desk.P54PumpTask(desk.SyncDirect(),"timer after clean manual sync");
            DesktopTests.Check(lookups==checks&&desk.status.Text.Contains("已是最新"),
                "REQ-013 a clean manual sync schedules the next timer check at the normal interval");
            // 6) No rows at all: keep the lookup error; a later clean empty
            // result clears it and reports no available episode.
            DirectStore.All.Clear();desk.state.Jobs.Clear();
            string id2="860200002",name2="全源失败";
            var sub2=new DirectSubscription{Id=id2,Title=name2,Baseline=2,IncludeCurrent=true};
            DirectStore.All[id2]=sub2;
            rows=[];error="动漫花园 暂时不可用";
            desk.P54PumpTask(desk.RefreshAll(),"manual lookup failure");
            DesktopTests.Check(sub2.LastError=="动漫花园 暂时不可用"&&desk.status.Text.Contains("未添加")&&!desk.status.Text.Contains("已是最新"),
                "REQ-013 a failed manual lookup keeps its error visible and does not claim up to date");
            rows=[];error="";
            desk.P54PumpTask(desk.RefreshAll(),"manual clean empty");
            DesktopTests.Check(sub2.LastError==""&&desk.status.Text.Contains("暂无可下载的剧集"),
                "REQ-013 a clean empty manual result clears the recorded error");
        }finally{SynchronizationContext.SetSynchronizationContext(previousContext);desk.Hide();}
    }
}
