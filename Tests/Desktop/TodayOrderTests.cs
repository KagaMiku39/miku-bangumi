static partial class BangumiInfo {
    internal static void SeedSchedule(string title,DateTime utc,DateOnly day){
        var hit=new BangumiSubject{Id=89,VerifiedAnime=true,Name=title,ScheduleUtc=utc,
            EpisodeDates=new(){[6]=day,[7]=day}};
        lock(cache)cache[title]=System.Text.Json.JsonSerializer.Deserialize<BangumiSubject>(
            System.Text.Json.JsonSerializer.Serialize(hit));
    }
}

partial class Desk {
    internal void CheckTodayOrder(){
        var qb=new Phase54Qb();
        using var http=new HttpClient(qb){BaseAddress=new Uri("http://fake.invalid/")};
        using var d=new Desk(new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
        d.P54ResetDesk(qb);
        var utc=new DateTime(2026,10,5,16,5,0,DateTimeKind.Utc);
        var zone=TimeZoneInfo.CreateCustomTimeZone("local8",TimeSpan.FromHours(8),"local8","local8");
        var items=Enumerable.Range(0,9).Select(i=>new DirectSubscription{
            Id="8900"+i,Title="今日样本"+i,Baseline=5,Day=2,Season=202610,
            Updated=i==3?"10/6 00:05":"10/6 20:55",FollowedUtc=utc.AddMinutes(-i)}).ToArray();
        foreach(var s in items)DirectStore.All[s.Id]=s;
        foreach(var s in items[1..8])BangumiInfo.SeedSchedule(s.Title,utc.AddHours(-1),new(2026,10,6));
        items[1].Dismissed.UnionWith([6,7]);
        items[2].Dismissed.Add(6);
        items[4].Updated="深夜";
        items[5].Baseline=-1;
        string Order(DateTime time,TimeZoneInfo tz)=>string.Concat(d.OrderChecks(items,items[8].Id,time,tz).Select(s=>s.Id[^1]));
        P54Require(Order(utc,zone)=="832674015","playing, midnight, remaining simulcast, stable fallback");
        P54Require(Order(utc,TimeZoneInfo.Utc)=="801234567"&&Order(utc.AddDays(1),zone)=="801234567","local date only");
        var series=items.Select(s=>new Series(s.Id,"g",s.Title)).ToArray();
        var sync=new Sync(d.state,d.client){Watching=()=>items[8].Id,Today=s=>BangumiInfo.Scheduled(s.Name,utc,zone)};
        P54Require(string.Concat(sync.HistoryOrder(series).Select(s=>s.Id[^1]))=="812345670","RSS history only");
        items[5].Baseline=5;
        foreach(var ep in new[]{6,7}){
            string key=items[3].Id+"-"+ep;
            d.state.Jobs[key]=new Job(key,items[3].Title,ep,"已有",P54Hash(key),Directory.GetCurrentDirectory());
        }
        P54Require(Order(utc,zone)=="825674013","all targets obtained");
        P54Require(string.Concat(sync.HistoryOrder(series).Select(s=>s.Id[^1]))=="812456703","RSS obtained");
        d.state.Jobs.Clear();
        d.ScheduleUtc=()=>utc;
        var now=DateTime.UtcNow;
        foreach(var s in items[1..8])BangumiInfo.SeedSchedule(s.Title,utc.AddMinutes(-1),DateOnly.FromDateTime(utc.ToLocalTime()));
        foreach(var s in items)s.Updated="";
        var seen=new List<char>();
        d.LookupEpisodes=(s,_,_)=>{
            seen.Add(s.Id[^1]);
            return Task.FromResult(new SearchResult([],s==items[2]?"timeout":""));
        };
        async Task CheckWriter(){
            var committed=new List<char>();
            await foreach(var (s,_) in d.SearchManual(items.Select(i=>i.Id).ToArray(),null,false,true,null))
                committed.Add(s.Id[^1]);
            P54Require(new string(seen.ToArray())=="234567018"&&new string(committed.ToArray())=="012345678",
                "today read order leaves writer order intact");
        }
        d.P54PumpTask(CheckWriter(),"writer order");
        async Task SlowToday(){
            var slow=new TaskCompletionSource<SearchResult>();
            var pair=new[]{items[0],items[2]};
            foreach(bool automatic in new[]{false,true}){
                var started=new List<DirectSubscription>();
                Task<SearchResult> Read(DirectSubscription s){
                    started.Add(s);
                    return s==pair[1]?slow.Task:Task.FromResult(new SearchResult([],""));
                }
                var reports=new List<DirectSubscription>();
                await using var reads=d.CheckReads(pair,Read,()=>false,automatic,null,reports.Add).GetAsyncEnumerator();
                var first=reads.MoveNextAsync();
                bool early=first.IsCompletedSuccessfully;
                slow.SetResult(new([],"timeout"));
                P54Require(await first&&reads.Current.Sub==pair[0]&&early,"ready writer must not wait for slower scheduled lookup");
                P54Require(reports.SequenceEqual([pair[0]]),"report the first writer before delivery");
                P54Require(await reads.MoveNextAsync()&&reads.Current.Sub==pair[1]&&reads.Current.Result?.Error=="timeout"&&
                    !await reads.MoveNextAsync()&&reports.SequenceEqual(pair)&&started.SequenceEqual([pair[1],pair[0]]),"scheduled read once, preserve late failure");
                slow=new();
            }
        }
        d.P54PumpTask(SlowToday(),"slow scheduled source");
        seen.Clear();
        d.state.DownloadsPaused=true;
        d.P54PumpTask(d.SyncDirect(),"paused");
        P54Require(seen.Count==0,"paused timer");
        d.state.DownloadsPaused=false;
        d.P54PumpTask(d.SyncDirect(),"today timer");
        P54Require(new string(seen.ToArray())=="234567018"&&items[2].LastError=="timeout","timer continues on failure");
        seen.Clear();
        d.P54PumpTask(d.SyncDirect(),"today backoff");
        P54Require(seen.Count==0,"no immediate repeat");
        items[2].LastAttemptUtc=now.AddMinutes(-3);
        d.P54PumpTask(d.SyncDirect(),"today retry");
        P54Require(seen.SequenceEqual(['2']),"only failed retry");
        seen.Clear();
        d.P54PumpTask(d.RefreshAll(),"today manual");
        P54Require(new string(seen.ToArray())=="234567018"&&qb.AddAttempts.Count==0,"manual checks once");
        d.P54ResetDesk(qb);
        Console.WriteLine("ok REQ-089 timer, manual, RSS, local midnight, acquired, pause and retry");
    }
}
