static partial class DesktopTests{
    static void RunEp1RepairCases(){
        foreach(int baseline in new[]{0,1,8,46}){
            var sub=new DirectSubscription{Baseline=baseline,IncludeCurrent=true};
            Check(Desk.FollowBoundary(sub)==Math.Max(0,baseline-1),"follow from current episode at "+baseline);
            sub.IncludeCurrent=false;
            Check(Desk.FollowBoundary(sub)==baseline,"explicit picker protects earlier episodes at "+baseline);
        }
    }
}
partial class Desk{
    internal void ExerciseEp1Repair(PlanPoll poll){
        DirectStore.All.Clear();DirectPlanStore.Data.Active=false;
        state.Jobs.Clear();state.Blocked.Clear();state.DownloadsPaused=false;prefs.Resume.Clear();prefs.MikanEnabled=false;prefs.LatestOnly.Clear();
        string id="839940559";
        var sub=new DirectSubscription{Id=id,Title="名侦探 光之美少女",Query="名侦探 光之美少女",Baseline=46,IncludeCurrent=false,LastAttemptUtc=DateTime.MinValue};
        DirectStore.All[id]=sub;
        for(int n=2;n<=46;n++){
            string key=id+"-"+n;
            state.Jobs[key]=new(key,sub.Title,n,"旧集 "+n,n.ToString("x40"),state.FolderFor(new Series(id,"direct",sub.Title)));
        }
        string firstHash=new('e',40);
        // PlanPoll reads a bare BTIH. The tracker-bearing AnimeGarden case
        // runs with the form-aware Phase54Qb in DownloadReliabilityTests.
        var rows=new[]{new DirectRelease("动漫花园","[测试组] 名侦探 光之美少女 [01][1080p][简日双语]",firstHash,"","magnet:?xt=urn:btih:"+firstHash,1,300,800000000)};
        int lookups=0,lastAfter=-1;bool lastBackfill=false;
        LookupEpisodes=(entry,after,backfill)=>{lookups++;lastAfter=after;lastBackfill=backfill;return Task.FromResult(new SearchResult(rows.ToList(),""));};
        poll.Queue ??=[];poll.Submitted.Clear();poll.FailAt=0;poll.FailList=false;tasks.Clear();
        ShowInTaskbar=false;Opacity=0;Show();
        void Pump(){
            var watch=System.Diagnostics.Stopwatch.StartNew();
            do{Application.DoEvents();if(watch.ElapsedMilliseconds>3000)throw new TimeoutException();}while(directWorking||working);
        }
        var sync=SyncDirect();Pump();sync.GetAwaiter().GetResult();
        DesktopTests.Check(lookups==1&&lastAfter==46&&!lastBackfill&&poll.Submitted.Count==0,
            "historical subscription cannot fetch outside its selected range");
        sub.Baseline=0;
        sub.LastAttemptUtc=DateTime.MinValue;
        sync=SyncDirect();Pump();sync.GetAwaiter().GetResult();
        DesktopTests.Check(lookups==2&&lastAfter==0&&lastBackfill&&state.Jobs.Count==46&&
            state.Jobs[id+"-1"].Hash==firstHash&&poll.Submitted.Count==1,
            "a whole-season scope fills the first gap and retains all existing jobs");
        DesktopTests.Check(!sub.Dismissed.Contains(1),"a successful download is not a user dismissal");
        sub.LastAttemptUtc=DateTime.MinValue;
        sync=SyncDirect();Pump();sync.GetAwaiter().GetResult();
        DesktopTests.Check(lookups==3&&lastAfter==46&&!lastBackfill&&poll.Submitted.Count==1&&state.Jobs.Count==46,
            "next sync returns to the normal boundary without duplicating a recovered episode");
    }
}
