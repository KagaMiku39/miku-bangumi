static partial class DesktopTests{
    static void RunEp1RepairCases(){
        var sub=new DirectSubscription{Id=Desk.FirstEpisodeRepairSubscription,Baseline=46,Title="测试长番"};
        var twelve=Enumerable.Range(1,12).Select(n=>new DirectRelease("测试","测试",n.ToString("x40"),"","",n,300,800)).ToList();
        var sync=new DirectSubscription{Id="811222333",Title="同步测试",Baseline=0};
        var order=Desk.SyncChoices(sync,twelve,g=>g.First(),false,n=>n==5);
        Check(order.Select(r=>r.Episode).SequenceEqual([12,1,2,3,4,6,7,8,9,10,11]),"REQ-086 latest first then ascending without existing");
        var migrated=new DirectSubscription{Id=Desk.FirstEpisodeRepairSubscription,Baseline=4,Dismissed=[1,6,8]};
        migrated.NormalizeRemovalState();migrated.NormalizeRemovalState();
        Check(migrated.Dismissed.SetEquals([1,6,8])&&migrated.RestoreEpisodes.Count==0&&Desk.SyncChoices(migrated,[twelve[5]],g=>g.First(),false,_=>false).Count==0,"REQ-086 unknown legacy client remains excluded and first-episode guard survives");
        var existing=Enumerable.Range(2,45).ToHashSet();
        Check(Desk.NeedsFirstEpisode(sub,existing.Contains),"missing episode 1 after a later follow baseline is repairable");
        Check(!Desk.NeedsFirstEpisode(new DirectSubscription{Id=sub.Id,Baseline=1},existing.Contains),
            "baseline at episode 1 never invents an older repair");
        Check(!Desk.NeedsFirstEpisode(sub,ep=>ep==1||existing.Contains(ep)),"existing episode 1 is never replaced");
        sub.Dismissed.Add(1);
        Check(!Desk.NeedsFirstEpisode(sub,existing.Contains),"repair is one-shot after episode 1 was handled or dismissed");
        sub.Dismissed.Clear();
        DirectRelease Row(int ep,string source,string hash,int score,long size)=>new(source,"测试长番 ["+ep+"]",hash,"","magnet:?xt=urn:btih:"+hash,ep,score,size);
        string low=new('a',40),high=new('b',40),two=new('c',40),old=new('d',40);
        var rows=new[]{Row(1,"AnimeGarden",low,200,900),Row(1,"AnimeGarden",high,300,800),Row(2,"NYAA",two,300,700),Row(14,"NYAA",old,300,600)};
        DirectRelease BestFirst(IEnumerable<DirectRelease> group)=>group.OrderByDescending(r=>r.Score).ThenByDescending(r=>r.Size).First();
        var pick=Desk.FirstEpisodeChoice(rows,sub,BestFirst,existing.Contains,true);
        Check(pick?.Episode==1&&pick.Hash==high,"episode 1 repair chooses only the best episode 1 candidate, not newer missing rows");
        Check(Desk.FirstEpisodeChoice(rows,sub,BestFirst,existing.Contains,false)==null,
            "episode 1 repair is opt-in for the requested subscription only");
        Check(Desk.FirstEpisodeChoice(rows.Where(r=>r.Episode!=1),sub,BestFirst,existing.Contains,true)==null,
            "no episode 1 release leaves the subscription unchanged");
        Check(Desk.FirstEpisodeChoice(rows,sub,BestFirst,ep=>true,true)==null,
            "an already present episode 1 is not submitted again");
    }
}
partial class Desk{
    internal void ExerciseEp1Repair(PlanPoll poll){
        DirectStore.All.Clear();DirectPlanStore.Data.Active=false;
        state.Jobs.Clear();state.Blocked.Clear();state.DownloadsPaused=false;prefs.Resume.Clear();prefs.MikanEnabled=false;prefs.LatestOnly.Clear();
        string id=Desk.FirstEpisodeRepairSubscription;
        var sub=new DirectSubscription{Id=id,Title="名侦探 光之美少女",Query="名侦探 光之美少女",Baseline=46,IncludeCurrent=false,LastAttemptUtc=DateTime.MinValue};
        DirectStore.All[id]=sub;
        for(int n=2;n<=46;n++){
            string key=id+"-"+n;
            state.Jobs[key]=new(key,sub.Title,n,"旧集 "+n,n.ToString("x40"),state.FolderFor(new Series(id,"direct",sub.Title)));
        }
        string firstHash=new('e',40);
        var rows=new[]{new DirectRelease("AnimeGarden","[测试组] 名侦探 光之美少女 [01][1080p][简日双语]",firstHash,"","magnet:?xt=urn:btih:"+firstHash,1,300,800000000)};
        int lookups=0,lastAfter=-1;bool lastBackfill=false;
        LookupEpisodes=(entry,after,backfill)=>{lookups++;lastAfter=after;lastBackfill=backfill;return Task.FromResult(new SearchResult(rows.ToList(),""));};
        poll.Queue ??=[];poll.Submitted.Clear();poll.FailAt=0;poll.FailList=false;tasks.Clear();
        ShowInTaskbar=false;Opacity=0;Show();
        void Pump(){
            var watch=System.Diagnostics.Stopwatch.StartNew();
            do{Application.DoEvents();if(watch.ElapsedMilliseconds>3000)throw new TimeoutException();}while(directWorking||working);
        }
        var sync=SyncDirect();Pump();sync.GetAwaiter().GetResult();
        DesktopTests.Check(lookups==1&&lastAfter==0&&lastBackfill,
            "automatic sync uses the backfill lookup when the opted-in show lacks episode 1");
        DesktopTests.Check(state.Jobs.ContainsKey(id+"-1")&&state.Jobs.Count==46&&poll.Submitted.Count==1&&state.Jobs[id+"-1"].Hash==firstHash,
            "automatic sync submits only the missing first episode and keeps all existing jobs");
        DesktopTests.Check(sub.Dismissed.Contains(1),"first-episode repair is marked one-shot after it is added");
        sub.LastAttemptUtc=DateTime.MinValue;
        sync=SyncDirect();Pump();sync.GetAwaiter().GetResult();
        DesktopTests.Check(lookups==2&&lastAfter==46&&!lastBackfill&&poll.Submitted.Count==1&&state.Jobs.Count==46,
            "next sync returns to the normal boundary and never re-adds the repaired first episode");
        DirectStore.All.Clear();state.Jobs.Clear();poll.Submitted.Clear();poll.Queue.Clear();
        id="810001111";
        sub=new(){Id=id,Title="缺集测试",Query="缺集测试",Baseline=0,IncludeCurrent=false};
        DirectStore.All[id]=sub;
        string Key(int n)=>id+"-"+n;
        string Hash(int n)=>(7000+n).ToString("x40");
        DirectRelease Row(int n)=>new("测试",$"缺集测试 [{n:00}][1080p][简中]",Hash(n),"","magnet:?xt=urn:btih:"+Hash(n),n,300,1000);
        foreach(int n in new[]{2,5})
            state.Jobs[Key(n)]=new(Key(n),sub.Title,n,Row(n).Title,Hash(n),Path.Combine(Host.Root,sub.Title),Origin:JobOrigin.AutoFollow);
        var original=state.Jobs[Key(5)];
        int history=0;
        sub.Dismissed.Add(4);
        bool available=false;
        LookupEpisodes=(_,after,full)=>{
            if(full)history++;
            return Task.FromResult(new SearchResult(full&&available?[Row(1),Row(3),Row(3),Row(4),Row(6)]:full?[Row(1) with{Source="NYAA",Seeders=0}]:[Row(5),Row(1) with{Source="NYAA",Seeders=0}],""));
        };
        void Tick(){
            sub.LastAttemptUtc=DateTime.MinValue;
            var run=SyncDirect();Pump();run.GetAwaiter().GetResult();
        }
        state.DownloadsPaused=true;Tick();state.DownloadsPaused=false;
        prefs.LatestOnly.Add(id);Tick();prefs.LatestOnly.Remove(id);
        DesktopTests.Check(history==0&&poll.Submitted.Count==0,"paused and latest-only never repair history");
        Tick();
        DesktopTests.Check(history==1&&poll.Submitted.Count==0,"unavailable gap keeps tasks for later retry");
        available=true;Tick();
        DesktopTests.Check(history==2&&poll.Submitted.SequenceEqual([Hash(1),Hash(3)])&&state.Jobs[Key(5)]==original&&
            !state.Jobs.ContainsKey(Key(4))&&!state.Jobs.ContainsKey(Key(6)),"only missing first and middle episodes from history in order when latest already exists");
        var disk=State.Read();state.Jobs.Clear();
        foreach(var pair in disk.Jobs)state.Jobs.Add(pair.Key,pair.Value);
        Tick();
        DesktopTests.Check(history==2&&poll.Submitted.Count==2,"persisted jobs prevent repeat lookup and submission");
        state.Jobs.Remove(Key(1));state.Jobs.Remove(Key(3));sub.Baseline=2;
        poll.Queue.RemoveAll(t=>t.hash==Hash(3));tasks.Remove(Hash(3));
        var manual=DownloadDirectAvailable([id],false,skipRemoved:true);Pump();manual.GetAwaiter().GetResult();
        DesktopTests.Check(history==3&&poll.Submitted.Count==3&&poll.Submitted[^1]==Hash(3)&&!state.Jobs.ContainsKey(Key(1)),
            "manual sync recovers only the post-baseline hole");
        state.Jobs.Remove(Key(3));state.Jobs[Key(5)]=original with{Origin=JobOrigin.DirectSelection};Tick();
        DesktopTests.Check(history==3,"manual selection alone never authorizes backfill");
        state.Jobs.Clear();poll.Queue.Clear();poll.Submitted.Clear();tasks.Clear();
        sub.Baseline=12;sub.Dismissed.Clear();sub.IncludeCurrent=true;
        var folder=Path.Combine(Host.Root,sub.Title);
        var removed=new Job(Key(2),sub.Title,2,Row(2).Title,Hash(2),folder,Origin:JobOrigin.AutoFollow);
        state.Jobs[removed.Key]=removed;
        poll.TestRemoval=true;
        var remove=RemoveDownloads([removed],false);StreamPump(remove);
        DesktopTests.Check(remove.Result.Removed==1&&sub.RestoreEpisodes[2]==removed.Hash&&!sub.Dismissed.Contains(2),"REQ-086 remove keeps follow and restoration below baseline");
        var saved=System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,DirectSubscription>>(File.ReadAllBytes("direct-subs.json"))!;
        sub=DirectStore.All[id]=saved[id];
        LookupEpisodes=(_,_,_)=>Task.FromResult(new SearchResult([],"来源超时"));
        Tick();
        DesktopTests.Check(sub.LastError=="来源超时"&&sub.RestoreEpisodes.ContainsKey(2)&&poll.Submitted.Count==0,"REQ-086 source failure preserves recovery after restart");
        LookupEpisodes=(_,_,_)=>Task.FromResult(new SearchResult([Row(2),Row(12),Row(13),Row(14),Row(15)],""));
        state.DownloadsPaused=true;Tick();state.DownloadsPaused=false;
        DesktopTests.Check(poll.Submitted.Count==0,"REQ-086 paused never restores");
        Tick();
        DesktopTests.Check(poll.Submitted.SequenceEqual([Hash(15),Hash(2),Hash(13),Hash(14)])&&sub.RestoreEpisodes.Count==0,"REQ-086 auto restores explicitly removed and new episodes in order");
        var drop=RemoveDownloads([state.Jobs[Key(2)]],false);StreamPump(drop);
        DesktopTests.Check(drop.Result.Removed==1,"REQ-086 detach simulated qB with keep files");
        var again=RefreshAll();StreamPump(again);
        DesktopTests.Check(poll.Submitted.Count==5&&poll.Submitted[^1]==Hash(2)&&sub.RestoreEpisodes.Count==0,"REQ-086 immediate bypasses cooldown without duplicates");
        var second=RemoveDownloads([state.Jobs[Key(2)]],false);StreamPump(second);
        DetailDates=(_,_)=>Task.FromResult(new List<Broadcast>());
        var untouched=new DirectSubscription{Id="810009999",Title="其他追番",Baseline=0};
        DirectStore.All[untouched.Id]=untouched;
        DetailSearch=(entry,_)=>entry==sub?Task.FromResult(new SearchResult([Row(2)],"")):throw new InvalidOperationException();
        using var timer=new System.Windows.Forms.Timer{Interval=80};
        timer.Tick+=(_,_)=>{
            timer.Stop();
            var f=OwnedForms.Single(d=>d.Text=="选集播放");
            DesktopTests.Check(poll.Submitted.Count==5,"REQ-086 opening detail is read-only");
            var syncButton=f.Controls.OfType<SoftButton>().Single(b=>b.Name=="detailSync");
            DetailDates=(_,_)=>throw new HttpRequestException("fixture timeout");
            syncButton.PerformClick();Pump();
            DesktopTests.Check(poll.Submitted.Count==5&&f.Controls.OfType<Label>().Any(l=>l.Text.Contains("播出资料查询失败")),"REQ-086 unavailable broadcast data cannot trigger detail sync");
            DetailDates=(_,_)=>Task.FromResult(new List<Broadcast>());
            syncButton.PerformClick();Pump();
            DesktopTests.Check(poll.Submitted.Count==6&&poll.Submitted[^1]==Hash(2)&&f.Controls.OfType<Label>().Any(l=>l.Text.Contains("已重新加入 1 集")),"REQ-086 detail immediate restores once from the same query");
            f.Close();
        };
        timer.Start();OpenDetails(id,sub.Title);
        DesktopTests.Check(untouched.LastAttemptUtc==default,"REQ-086 per-show refresh leaves unrelated follow untouched");
        DirectStore.All.Remove(untouched.Id);
        state.ExternalJobs[Hash(15)]="fixture";
        StreamPump(RemoveDownloads([state.Jobs[Key(15)]],false));
        DesktopTests.Check(sub.ExternalDetached.Contains(15)&&FollowChoices(sub,[Row(15)]).Count==0,"REQ-086 detached external transfer never auto-duplicated");
        prefs.LatestOnly.Add(id);
        state.Jobs.Remove(Key(14));
        DesktopTests.Check(FollowChoices(sub,[Row(14)]).Count==0,"REQ-086 external latest prevents stale index rollback");
        prefs.LatestOnly.Remove(id);
        sub.RestoreEpisodes[16]=Hash(16);
        prefs.ManualThrough[id]=16;
        DesktopTests.Check(FollowChoices(sub,[Row(16)]).Count==0,"REQ-086 manual scope overrides explicit recovery");
        prefs.ManualThrough.Remove(id);
        var reservedPlan=DirectPlanStore.Data;
        reservedPlan.Queue.Add(new(){SubscriptionId=id,Episode=16,Hash=Hash(16)});reservedPlan.Active=true;
        DesktopTests.Check(FollowChoices(sub,[Row(16)]).Count==0,"REQ-086 active manual queue owns episode");
        prefs.LatestOnly.Add(id);
        reservedPlan.Queue.Add(new(){SubscriptionId=id,Episode=19,Hash=Hash(19)});
        DesktopTests.Check(FollowChoices(sub,[Row(18)]).Count==0,"REQ-086 later planned episode prevents stale index rollback");
        reservedPlan.Queue.RemoveRange(reservedPlan.Queue.Count-2,2);reservedPlan.Active=false;
        prefs.LatestOnly.Remove(id);
        sub.RestoreEpisodes[17]=Hash(17);prefs.LatestOnly.Add(id);
        DesktopTests.Check(FollowChoices(sub,[Row(16)]).Count==0,"REQ-086 partial index never walks backward on latest-only");
        prefs.LatestOnly.Remove(id);
        DesktopTests.Check(FollowChoices(sub,[Row(17) with{Source="NYAA",Seeders=0}]).Count==0,"REQ-086 zero-seed recovery stays pending");
        string alternate=Hash(117);
        state.EditionBackups[Hash(17)]=removed;
        DesktopTests.Check(FollowChoices(sub,[Row(17),Row(17) with{Hash=alternate}]).Single().Hash==alternate,"REQ-086 reserved original hash allows usable fallback");
        state.EditionBackups.Remove(Hash(17));
        string edition=EditionKey(Key(20));
        state.Jobs[edition]=removed with{Key=edition,Episode=20};
        prefs.LatestOnly.Add(id);
        DesktopTests.Check(FollowChoices(sub,[Row(19)]).Count==0&&!FollowGaps(sub).Contains(15),"REQ-086 edition prevents walking backwards");
        prefs.LatestOnly.Remove(id);
        state.Jobs[Key(21)]=removed with{Key=Key(21),Episode=21};
        DesktopTests.Check(!FollowGaps(sub).Contains(15),"REQ-086 detached external is not a search gap");
        state.Jobs.Remove(edition);state.Jobs.Remove(Key(21));
        DirectStore.All.Remove(id);DirectStore.Save();
        int calls=0;
        LookupEpisodes=(_,_,_)=>{calls++;return Task.FromResult(new SearchResult([Row(16)],""));};
        Tick();StreamPump(RefreshAll());
        DesktopTests.Check(calls==0&&poll.Submitted.Count==6,"REQ-086 cancelled follow sees no timer or manual lookup");
    }
}
