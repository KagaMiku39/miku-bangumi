static partial class DesktopTests{
    static void RunEp1RepairCases(){
        var sub=new DirectSubscription{Id=Desk.FirstEpisodeRepairSubscription,Baseline=46,Title="测试长番"};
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
        DesktopTests.Check(history==2&&poll.Submitted.SequenceEqual([Hash(3),Hash(1)])&&state.Jobs[Key(5)]==original&&
            !state.Jobs.ContainsKey(Key(4))&&!state.Jobs.ContainsKey(Key(6)),"only missing first and middle episodes from history, newest first");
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
    }
}
