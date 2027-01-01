using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

sealed class Phase54Qb:HttpMessageHandler {
    internal readonly List<Transfer> Tasks=[];
    internal readonly List<string> AddAttempts=[];
    internal readonly List<string> AddAccepted=[];
    internal readonly List<string> AddAttemptFolders=[];
    internal readonly Dictionary<string,List<string>> MagnetAttempts=new(StringComparer.OrdinalIgnoreCase);
    internal readonly Dictionary<string,string> AcceptedMagnet=new(StringComparer.OrdinalIgnoreCase);
    internal readonly Dictionary<string,string> FolderByHash=new(StringComparer.OrdinalIgnoreCase);
    internal readonly HashSet<string> DropBeforeAcceptOnce=new(StringComparer.OrdinalIgnoreCase);
    internal readonly HashSet<string> AcceptThenTimeoutOnce=new(StringComparer.OrdinalIgnoreCase);
    internal int Lists;
    static string? HashOf(string magnet){
        var m=Regex.Match(magnet,@"(?i)xt=urn:btih:([0-9a-f]{40})(?:&|$)");
        return m.Success?m.Groups[1].Value.ToLowerInvariant():null;
    }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
        string path=request.RequestUri!.AbsolutePath;
        if(path=="/app/version")return new(){Content=new StringContent("v5.0.0")};
        if(path=="/auth/login")return new(){Content=new StringContent("Ok.")};
        if(path=="/transfer/info")return new(){Content=new StringContent("""{"dl_rate_limit":0,"connection_status":"connected"}""",Encoding.UTF8,"application/json")};
        if(path=="/torrents/info"){
            Lists++;
            return new(){Content=new StringContent(JsonSerializer.Serialize(Tasks.ToArray()),Encoding.UTF8,"application/json")};
        }
        if(path=="/torrents/add"){
            string body=await request.Content!.ReadAsStringAsync(token);
            var form=body.Split('&').Select(p=>p.Split('=',2)).ToDictionary(p=>p[0],p=>WebUtility.UrlDecode(p[1]));
            string magnet=form["urls"];
            string folder=form["savepath"];
            string hash=HashOf(magnet)??throw new InvalidDataException("phase54 fake qB: magnet has no btih");
            AddAttempts.Add(hash);
            AddAttemptFolders.Add(folder);
            if(!MagnetAttempts.TryGetValue(hash,out var tries))MagnetAttempts[hash]=tries=[];
            tries.Add(magnet);
            if(DropBeforeAcceptOnce.Remove(hash))throw new HttpRequestException("phase54 synthetic drop before qB accepted");
            if(Tasks.All(t=>!t.hash.Equals(hash,StringComparison.OrdinalIgnoreCase)))
                Tasks.Add(new Transfer(hash,"phase54",form["stopped"]=="true"?"stoppedDL":"downloading",0,0,Path.Combine(folder,"video.mkv"),folder,400_000_000,priority:300));
            AddAccepted.Add(hash);
            AcceptedMagnet[hash]=magnet;
            FolderByHash[hash]=folder;
            if(AcceptThenTimeoutOnce.Remove(hash))throw new TaskCanceledException("phase54 synthetic timeout after qB accepted");
            return new(){Content=new StringContent("Ok.")};
        }
        if(path is "/torrents/topPrio" or "/torrents/increasePrio" or "/torrents/decreasePrio" or
            "/torrents/start" or "/torrents/stop" or "/torrents/delete" or "/torrents/filePrio" or "/torrents/setLocation")
            return new(){Content=new StringContent("Ok.")};
        if(path=="/torrents/files")return new(){Content=new StringContent("[]",Encoding.UTF8,"application/json")};
        throw new InvalidOperationException("phase54 unexpected fake qB request "+path);
    }
}

partial class Desk {
    internal static readonly string[] P54Sources={"动漫花园","AnimeGarden","蜜柑计划","Bangumi.moe","爱恋动漫","漫猫动漫","末日动漫","AniBT"};
    static string P54Hash(string key)=>Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes("phase54:"+key)));
    static DirectRelease P54Row(string title,string hash,string source,int episode,int score,long size,int seeders)=>
        new(source,title,hash,source=="NYAA"?"https://nyaa.si/download/phase54.torrent":"",
            "magnet:?xt=urn:btih:"+hash,episode,score,size,seeders);
    static List<DirectRelease> P54Plan(int group,string name,int baseline,int newCount){
        var raw=new List<DirectRelease>();
        for(int ep=Math.Max(1,baseline-2);ep<=baseline;ep++){
            string hash=P54Hash($"{group}:old:{ep}");
            raw.Add(P54Row($"{name} 第{ep:00}集 [1080p][简体]",hash,"动漫花园",ep,300,350L<<20,40));
        }
        for(int n=1;n<=newCount;n++){
            int ep=baseline+n;
            int winner=(group+ep)%P54Sources.Length;
            string winnerHash=P54Hash($"{group}:{ep}:win");
            long size=(340+(ep%7)*10L)<<20;
            raw.Add(P54Row($"{name} 第{ep:00}集 [1080p][简体]",winnerHash,P54Sources[winner],ep,300,size,30+ep));
            if((group+ep)%3==0)
                raw.Add(P54Row($"{name} 第{ep:00}集 [1080p][简体]",winnerHash,P54Sources[(winner+1)%P54Sources.Length],ep,300,size,20+ep));
            raw.Add(P54Row($"{name} 第{ep:00}集 [1080p][简日]",P54Hash($"{group}:{ep}:dual"),P54Sources[(winner+1)%P54Sources.Length],ep,200,(330+(ep%5)*10L)<<20,100+ep));
            raw.Add(P54Row($"{name} 第{ep:00}集 [1080p][繁體]",P54Hash($"{group}:{ep}:cht"),P54Sources[(winner+2)%P54Sources.Length],ep,100,(320+(ep%3)*10L)<<20,60+ep));
        }
        return raw;
    }
    void P54ResetDesk(Phase54Qb qb){
        DirectStore.All.Clear();DirectPlanStore.Data.Active=false;
        state.Jobs.Clear();state.Groups.Clear();state.PastTrials.Clear();state.DirectSwitches.Clear();state.DirectAddIntents.Clear();
        state.Pending.Clear();state.Choices.Clear();state.Upgrades.Clear();state.EditionBackups.Clear();state.Replaced.Clear();
        state.Wait.Clear();state.Covered.Clear();state.ExternalJobs.Clear();state.AutomaticOrder.Clear();state.Blocked.Clear();
        state.DownloadsPaused=false;
        prefs.Resume.Clear();prefs.LatestOnly.Clear();prefs.UpgradeBilingual=true;prefs.AutoSwitchWeakSource=false;
        qb.Tasks.Clear();qb.AddAttempts.Clear();qb.AddAccepted.Clear();qb.AddAttemptFolders.Clear();
        qb.MagnetAttempts.Clear();qb.AcceptedMagnet.Clear();qb.FolderByHash.Clear();
        qb.DropBeforeAcceptOnce.Clear();qb.AcceptThenTimeoutOnce.Clear();
        tasks.Clear();initialFollowCheck=true;
    }
    void P54PumpTask(Task task,string what){
        var watch=Stopwatch.StartNew();
        while(!task.IsCompleted){
            Application.DoEvents();
            if(watch.ElapsedMilliseconds>15000)throw new TimeoutException("phase54 pump timeout: "+what);
            Thread.Sleep(1);
        }
        task.GetAwaiter().GetResult();
    }
    static void P54Require(bool ok,string label){
        if(!ok)throw new InvalidDataException("phase54 "+label);
    }

    // T1: multi-source new-episode sync with 16 subscriptions due together.
    // Lookup continuations complete in reverse order inside each chunk of three,
    // while commits must stay in follow order and choose one source per episode.
    internal void ExercisePhase54MultiSourceSync(){
        var qb=new Phase54Qb();
        using var http=new HttpClient(qb){BaseAddress=new Uri("http://fake.invalid/")};
        using var desk=new Desk(new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
        desk.ShowInTaskbar=false;desk.Opacity=0;desk.Show();
        var previousContext=SynchronizationContext.Current;
        using var uiContext=new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(uiContext);
        try{
            desk.P54ResetDesk(qb);
            const int total=16,newCount=5;
            var subs=new List<DirectSubscription>();
            var merged=new Dictionary<string,List<DirectRelease>>();
            var start=DateTime.UtcNow.AddMinutes(-30);
            for(int i=0;i<total;i++){
                string id=(854000101+i).ToString();
                string name=$"多源追更测试{i:00}";
                var sub=new DirectSubscription{Id=id,Title=name,Baseline=5+i%4,IncludeCurrent=false,FollowedUtc=start.AddMinutes(i)};
                DirectStore.All[id]=sub;subs.Add(sub);
                var raw=P54Plan(900+i,name,sub.Baseline,newCount);
                merged[id]=MergeReleases(raw);
                string folder=Path.Combine(Host.Root,Feed.FolderName(name));
                if(i%2==1){
                    string ep=sub.Baseline+1+"";
                    string hash=P54Hash($"{i}:already-present");
                    desk.state.Jobs[id+"-"+ep]=new Job(id+"-"+ep,name,int.Parse(ep),name+" 已存在",hash,folder,Origin:JobOrigin.AutoFollow);
                    qb.Tasks.Add(new Transfer(hash,"phase54 existing","downloading",.25,0,"",folder,100_000_000,priority:300));
                }else sub.Dismissed.Add(sub.Baseline+2);
            }
            var due=subs.OrderByDescending(s=>s.FollowedUtc).Select(s=>s.Id).ToArray();
            var expectedBySub=new Dictionary<string,List<DirectRelease>>();
            foreach(var sub in subs){
                expectedBySub[sub.Id]=merged[sub.Id].Where(r=>r.Episode>sub.Baseline&&!sub.Dismissed.Contains(r.Episode)&&
                    !desk.state.Jobs.ContainsKey(sub.Id+"-"+r.Episode)).GroupBy(r=>r.Episode).OrderByDescending(g=>g.Key==sub.Baseline+newCount).ThenBy(g=>g.Key)
                    .Select(g=>desk.BestDirectRelease(g)).ToList();
            }
            var expectedRows=expectedBySub.Values.SelectMany(x=>x).ToList();
            var expectedHashes=due.SelectMany(id=>expectedBySub[id]).Select(r=>r.Hash).ToList();
            P54Require(expectedRows.Count==total*4&&expectedHashes.Distinct().Count()==expectedRows.Count,"T1 expected baseline");
            var expectedAfter=subs.ToDictionary(s=>s.Id,s=>desk.state.Jobs.Values
                .Where(j=>Desk.IdOf(j.Key)==s.Id&&j.Episode>s.Baseline).Select(j=>j.Episode)
                .DefaultIfEmpty(s.Baseline).Max());

            var pending=new List<(string Id,TaskCompletionSource<SearchResult> Tcs)>();
            var completionOrder=new List<string>();
            var calls=new List<(string Id,int After,bool Backfill)>();
            desk.LookupEpisodes=(sub,after,backfill)=>{
                calls.Add((sub.Id,after,backfill));
                var tcs=new TaskCompletionSource<SearchResult>();
                pending.Add((sub.Id,tcs));
                if(pending.Count%3==0||pending.Count==total){
                    int first=((pending.Count-1)/3)*3;
                    for(int j=pending.Count-1;j>=first;j--){
                        var (id,source)=pending[j];
                        completionOrder.Add(id);
                        source.SetResult(new SearchResult(merged[id].ToList(),""));
                    }
                }
                return tcs.Task;
            };
            foreach(var sub in subs)sub.LastAttemptUtc=DateTime.MinValue;
            desk.initialFollowCheck=true;
            desk.P54PumpTask(desk.SyncDirect(),"T1 first sync");
            var expectedCompletion=due.Chunk(3).SelectMany(c=>c.Reverse()).ToList();
            P54Require(completionOrder.SequenceEqual(expectedCompletion),"T1 reversed completion order");
            P54Require(calls.Select(x=>x.Id).SequenceEqual(due)&&calls.All(x=>!x.Backfill),"T1 lookup order/backfill");
            P54Require(calls.All(x=>x.After==expectedAfter[x.Id]),"T1 lookup cursor uses existing jobs/baseline");
            var chosenSources=new HashSet<string>();
            foreach(var sub in subs){
                var rows=expectedBySub[sub.Id];
                foreach(var r in rows){
                    chosenSources.Add(r.Source);
                    string key=sub.Id+"-"+r.Episode;
                    P54Require(desk.state.Jobs.TryGetValue(key,out var job)&&job.Hash==r.Hash,"T1 expected chosen row queued "+key);
                }
            }
            P54Require(chosenSources.Count==P54Sources.Length,"T1 uses all eight source layouts");
            var allowedKeys=subs.SelectMany(s=>expectedBySub[s.Id].Select(r=>s.Id+"-"+r.Episode))
                .Concat(subs.Where(s=>s.Dismissed.Count==0).Select(s=>s.Id+"-"+(s.Baseline+1))).ToHashSet();
            P54Require(desk.state.Jobs.Count==allowedKeys.Count&&desk.state.Jobs.Keys.ToHashSet().SetEquals(allowedKeys),"T1 job keys");
            P54Require(qb.AddAccepted.SequenceEqual(expectedHashes),"T1 qB commit order equals multi-source chosen order");
            P54Require(qb.AddAttempts.SequenceEqual(expectedHashes)&&desk.state.DirectAddIntents.Count==0,"T1 no duplicate attempt/intent");
            P54Require(qb.Tasks.Count==allowedKeys.Count&&qb.Tasks.Select(t=>t.hash).Distinct(StringComparer.OrdinalIgnoreCase).Count()==allowedKeys.Count,"T1 qB tasks unique");
            P54Require(subs.All(s=>s.LastError.Length==0&&s.LastAttemptUtc>DateTime.UtcNow.AddMinutes(-5)),"T1 last error/time");
            foreach(var sub in subs){
                string folder=Path.Combine(Host.Root,Feed.FolderName(sub.Title));
                foreach(var r in expectedBySub[sub.Id]){
                    string magnet=qb.AcceptedMagnet[r.Hash];
                    if(r.Source=="动漫花园")P54Require(magnet==r.Magnet,"T1 动漫花园 magnet unchanged");
                    else P54Require(magnet.StartsWith("magnet:?xt=urn:btih:"+r.Hash+"&tr=",StringComparison.Ordinal)&&
                        Regex.Matches(magnet,@"&tr=").Count==3,"T1 catalog magnet rules "+r.Source);
                    P54Require(qb.FolderByHash[r.Hash]==folder&&desk.state.Jobs.Values.Single(j=>j.Hash==r.Hash).Folder==folder,"T1 folder consistency");
                }
            }
            var disk=State.Read();
            P54Require(disk.Jobs.Count==allowedKeys.Count&&disk.DirectAddIntents.Count==0&&disk.Jobs.Keys.ToHashSet().SetEquals(allowedKeys),"T1 persisted state");
            DesktopTests.Check(true,
                $"phase54 multi-source sync: subs={total} new_jobs={expectedRows.Count} distinct_sources={chosenSources.Count} out_of_order_batches={due.Chunk(3).Count()} qB_tasks={qb.Tasks.Count}");

            // Repeat the very same sync: no re-adds, no duplicate intents.
            foreach(var sub in subs)sub.LastAttemptUtc=DateTime.MinValue;
            pending.Clear();completionOrder.Clear();calls.Clear();desk.initialFollowCheck=true;
            desk.P54PumpTask(desk.SyncDirect(),"T1 repeat sync");
            P54Require(qb.AddAccepted.Count==expectedRows.Count&&qb.AddAttempts.Count==expectedRows.Count&&desk.state.Jobs.Count==allowedKeys.Count&&
                desk.state.DirectAddIntents.Count==0,"T1 repeat sync idempotent");
            DesktopTests.Check(true,$"phase54 multi-source repeat sync adds=0 after {expectedRows.Count} existing jobs");

            // A genuinely new episode per show is picked once on the next due check.
            var laterBySub=new Dictionary<string,string>();
            foreach(var sub in subs){
                int ep=sub.Baseline+newCount+1;
                int i=int.Parse(sub.Id)-854000101;
                int winner=(i+ep)%P54Sources.Length;
                string title=$"{sub.Title} 第{ep:00}集 [1080p][简体]";
                string hash=P54Hash($"{sub.Id}:{ep}:later");
                merged[sub.Id].Add(P54Row(title,hash,P54Sources[winner],ep,300,360L<<20,80));
                laterBySub[sub.Id]=hash;
                sub.LastAttemptUtc=DateTime.MinValue;
            }
            var addedLater=due.Select(id=>laterBySub[id]).ToList();
            pending.Clear();completionOrder.Clear();calls.Clear();desk.initialFollowCheck=false;
            desk.P54PumpTask(desk.SyncDirect(),"T1 later sync");
            P54Require(qb.AddAccepted.Skip(expectedRows.Count).SequenceEqual(addedLater),"T1 later episodes added once each");
            P54Require(desk.state.Jobs.Count==allowedKeys.Count+total&&desk.state.DirectAddIntents.Count==0&&
                State.Read().Jobs.Count==allowedKeys.Count+total,"T1 later jobs persisted");
            DesktopTests.Check(true,$"phase54 multi-source later sync adds={addedLater.Count} once each");
        }finally{SynchronizationContext.SetSynchronizationContext(previousContext);desk.Hide();}
    }

    // T1b: one batch mixes feed exception, partial source error, qB drop-before-accept
    // and accepted-then-timeout. Healthy shows and episodes must still commit.
    internal void ExercisePhase54SyncFailureIsolation(){
        var qb=new Phase54Qb();
        using var http=new HttpClient(qb){BaseAddress=new Uri("http://fake.invalid/")};
        using var desk=new Desk(new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
        desk.ShowInTaskbar=false;desk.Opacity=0;desk.Show();
        var previousContext=SynchronizationContext.Current;
        using var uiContext=new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(uiContext);
        try{
            desk.P54ResetDesk(qb);
            const int total=32,baseline=10,newCount=4;
            var subs=new List<DirectSubscription>();
            var full=new Dictionary<string,List<DirectRelease>>();
            var start=DateTime.UtcNow.AddMinutes(-40);
            for(int i=0;i<total;i++){
                string id=(854100101+i).ToString();
                string name=$"追更隔离测试{i:00}";
                var sub=new DirectSubscription{Id=id,Title=name,Baseline=baseline,IncludeCurrent=false,FollowedUtc=start.AddMinutes(i)};
                DirectStore.All[id]=sub;subs.Add(sub);
                full[id]=MergeReleases(P54Plan(5000+i,name,baseline,newCount));
            }
            var due=subs.OrderByDescending(s=>s.FollowedUtc).Select(s=>s.Id).ToArray();
            var others=due.Skip(4).ToArray();
            var expectedAll=new Dictionary<string,List<DirectRelease>>();
            foreach(var id in due)
                expectedAll[id]=full[id].Where(r=>r.Episode>baseline).GroupBy(r=>r.Episode).OrderByDescending(g=>g.Key==baseline+newCount).ThenBy(g=>g.Key)
                    .Select(g=>desk.BestDirectRelease(g)).ToList();
            string faultId=due[0],partialId=due[1],dropId=due[2],timeoutId=due[3];
            var dropHash=expectedAll[dropId].Single(r=>r.Episode==baseline+newCount).Hash;
            var timeoutHash=expectedAll[timeoutId].Single(r=>r.Episode==baseline+newCount).Hash;
            qb.DropBeforeAcceptOnce.Add(dropHash);
            qb.AcceptThenTimeoutOnce.Add(timeoutHash);
            var partialRows=full[partialId].Where(r=>r.Episode<=baseline+2).ToList();
            const string partialError="蜜柑计划 暂时不可用";
            int phase=1;
            var pending=new List<(string Id,TaskCompletionSource<SearchResult> Tcs)>();
            var completionOrder=new List<string>();
            var calls=new List<(string Id,int After,bool Backfill)>();
            desk.LookupEpisodes=(sub,after,backfill)=>{
                calls.Add((sub.Id,after,backfill));
                var tcs=new TaskCompletionSource<SearchResult>();
                pending.Add((sub.Id,tcs));
                if(pending.Count%3==0||pending.Count==total){
                    int first=((pending.Count-1)/3)*3;
                    for(int j=pending.Count-1;j>=first;j--){
                        var (id,source)=pending[j];
                        completionOrder.Add(id);
                        if(phase==1&&id==faultId)source.SetException(new HttpRequestException("phase54 synthetic feed outage"));
                        else if(phase==1&&id==partialId)source.SetResult(new SearchResult(partialRows.ToList(),partialError));
                        else source.SetResult(new SearchResult(full[id].ToList(),""));
                    }
                }
                return tcs.Task;
            };
            foreach(var sub in subs)sub.LastAttemptUtc=DateTime.MinValue;
            desk.initialFollowCheck=true;
            desk.P54PumpTask(desk.SyncDirect(),"T1b first sync");
            var expectedAccepted1=new List<string>();
            var expectedFirstAttempts=new List<string>();
            foreach(var id in due){
                if(id==faultId)continue;
                var rows=id==partialId?expectedAll[id].Where(r=>r.Episode<=baseline+2).OrderByDescending(r=>r.Episode).ToList():expectedAll[id];
                if(id==dropId){
                    expectedFirstAttempts.Add(dropHash);
                    expectedAccepted1.AddRange(rows.Where(r=>r.Hash!=dropHash).Select(r=>r.Hash));
                    expectedFirstAttempts.AddRange(rows.Where(r=>r.Hash!=dropHash).Select(r=>r.Hash));
                }else{
                    expectedAccepted1.AddRange(rows.Select(r=>r.Hash));
                    expectedFirstAttempts.AddRange(rows.Select(r=>r.Hash));
                }
            }
            P54Require(qb.AddAccepted.SequenceEqual(expectedAccepted1),"T1b first accepted sequence");
            P54Require(qb.AddAttempts.SequenceEqual(expectedFirstAttempts),"T1b first attempts sequence");
            P54Require(completionOrder.SequenceEqual(due.Chunk(3).SelectMany(c=>c.Reverse())),"T1b reversed completions");
            P54Require(desk.state.Jobs.Count==120&&desk.state.DirectAddIntents.Count==2,"T1b first job/intent count");
            P54Require(desk.state.DirectAddIntents.ContainsKey(dropId+"-"+(baseline+newCount))&&
                desk.state.DirectAddIntents.ContainsKey(timeoutId+"-"+(baseline+newCount)),"T1b pending keys");
            P54Require(!desk.state.Jobs.Keys.Any(k=>k.StartsWith(faultId+"-")),"T1b fault adds nothing");
            P54Require(desk.state.Jobs.Keys.Count(k=>k.StartsWith(partialId+"-"))==2,"T1b partial adds returned rows only");
            foreach(var id in others)
                P54Require(expectedAll[id].All(r=>desk.state.Jobs.TryGetValue(id+"-"+r.Episode,out var job)&&job.Hash==r.Hash),
                    "T1b healthy show fully committed "+id);
            P54Require(DirectStore.All[faultId].LastError.Length>0,"T1b feed exception error retained");
            P54Require(DirectStore.All[partialId].LastError==partialError,"T1b partial-source error survives successful episode additions");
            P54Require(DirectStore.All[dropId].LastError.Length>0&&DirectStore.All[timeoutId].LastError.Length>0,
                "T1b batched add failures remain visible in LastError");
            P54Require(qb.Tasks.Count==121&&!qb.Tasks.Any(t=>t.hash==dropHash)&&qb.Tasks.Any(t=>t.hash==timeoutHash),"T1b qB accepted vs dropped");
            var disk1=State.Read();
            P54Require(disk1.Jobs.Count==120&&disk1.DirectAddIntents.Count==2,"T1b first persisted intents");
            DesktopTests.Check(true,
                $"phase54 sync fault isolation: subs={total} healthy_jobs={others.Length*newCount} partial=2 drop_after_intent=1 accepted_timeout=1 pending=2 qB_tasks={qb.Tasks.Count}");

            // Simulated 2-minute retry: fault/partial feeds recover, existing intents
            // reconcile the original hashes; only missing episodes are newly posted.
            phase=2;
            pending.Clear();completionOrder.Clear();calls.Clear();
            foreach(var sub in subs)sub.LastAttemptUtc=DateTime.MinValue;
            qb.AddAttempts.Clear();
            desk.P54PumpTask(desk.SyncDirect(),"T1b recovery sync");
            var expectedAccepted2=new List<string>();
            expectedAccepted2.AddRange(expectedAll[faultId].Select(r=>r.Hash));
            expectedAccepted2.AddRange(expectedAll[partialId].Where(r=>r.Episode>baseline+2).Select(r=>r.Hash));
            expectedAccepted2.Add(dropHash);
            P54Require(qb.AddAccepted.Skip(121).SequenceEqual(expectedAccepted2),"T1b recovery accepted sequence");
            P54Require(qb.AddAttempts.SequenceEqual(expectedAccepted2),"T1b recovery attempts sequence");
            P54Require(desk.state.Jobs.Count==total*newCount&&desk.state.DirectAddIntents.Count==0,"T1b recovered jobs no intents");
            foreach(var id in due)
                P54Require(expectedAll[id].All(r=>desk.state.Jobs.TryGetValue(id+"-"+r.Episode,out var job)&&job.Hash==r.Hash),
                    "T1b recovered mapping "+id);
            P54Require(qb.Tasks.Count==total*newCount&&qb.Tasks.Select(t=>t.hash).Distinct(StringComparer.OrdinalIgnoreCase).Count()==total*newCount,"T1b recovered qB unique tasks");
            P54Require(qb.AddAccepted.Count==total*newCount&&qb.AddAttempts.LongCount(x=>x==dropHash)==1&&
                qb.AddAttempts.LongCount(x=>x==timeoutHash)==0,"T1b retries reuse original hash only once");
            P54Require(subs.All(s=>s.LastError.Length==0),"T1b recovery clears LastError");
            var disk2=State.Read();
            P54Require(disk2.Jobs.Count==total*newCount&&disk2.DirectAddIntents.Count==0&&
                disk2.Jobs.Values.All(j=>qb.Tasks.Any(t=>t.hash==j.Hash)),"T1b recovery persisted");
            DesktopTests.Check(true,$"phase54 sync recovery: jobs={total*newCount} retried_announced_hash=1 no_replayed_accepted_hash=1");

            // A third forced check is completely idempotent.
            pending.Clear();completionOrder.Clear();calls.Clear();
            foreach(var sub in subs)sub.LastAttemptUtc=DateTime.MinValue;
            qb.AddAttempts.Clear();
            desk.P54PumpTask(desk.SyncDirect(),"T1b idempotent sync");
            P54Require(qb.AddAttempts.Count==0&&qb.AddAccepted.Count==total*newCount&&desk.state.Jobs.Count==total*newCount,"T1b third sync idempotent");
            DesktopTests.Check(true,"phase54 sync recovery third forced sync adds=0");
        }finally{SynchronizationContext.SetSynchronizationContext(previousContext);desk.Hide();}
    }

    // T1c: daily-use rhythm for one followed show. New episodes arrive as
    // 1, 2, 5, 0, 3, 1, 4, 2; then the Desk is recreated (State.Read from disk)
    // and one more episode arrives. Every episode 1..K must be queued once.
    internal void ExercisePhase54DailyCatchup(){
        var qb=new Phase54Qb();
        using var http=new HttpClient(qb){BaseAddress=new Uri("http://fake.invalid/")};
        using var desk=new Desk(new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
        desk.ShowInTaskbar=false;desk.Opacity=0;desk.Show();
        var previousContext=SynchronizationContext.Current;
        using var uiContext=new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(uiContext);
        try{
            desk.P54ResetDesk(qb);
            string id="854103101",name="日常追更节律";
            var sub=new DirectSubscription{Id=id,Title=name,Baseline=1,IncludeCurrent=true};
            DirectStore.All[id]=sub;
            var raw=P54Plan(8000,name,1,20); // episode 1 current + possible 2..21
            int released=1;
            var calls=new List<(string Id,int After,bool Backfill)>();
            desk.LookupEpisodes=(s,after,backfill)=>{
                calls.Add((s.Id,after,backfill));
                return Task.FromResult(new SearchResult(MergeReleases(raw.Where(r=>r.Episode<=released)),""));
            };
            string Hash(int ep)=>MergeReleases(raw.Where(r=>r.Episode==ep)).GroupBy(r=>r.Episode)
                .Select(g=>desk.BestDirectRelease(g)).Single().Hash;
            sub.LastAttemptUtc=DateTime.MinValue;
            desk.initialFollowCheck=true;
            desk.P54PumpTask(desk.SyncDirect(),"daily current episode");
            DesktopTests.Check(qb.AddAccepted.SequenceEqual(new[]{Hash(1)})&&desk.state.Jobs.ContainsKey(id+"-1")&&
                calls.Count==1&&calls[0].After==1&&!calls[0].Backfill,
                "phase54 daily start queues current episode 1 once");
            int[] arrivals={1,2,5,0,3,1,4,2};
            for(int day=0;day<arrivals.Length;day++){
                calls.Clear();
                int previous=released;
                released+=arrivals[day];
                sub.LastAttemptUtc=DateTime.UtcNow.AddMinutes(-16);
                desk.initialFollowCheck=false;
                int accepted=qb.AddAccepted.Count;
                desk.P54PumpTask(desk.SyncDirect(),"daily day "+(day+1));
                var expected=Enumerable.Range(previous+1,released-previous).OrderByDescending(ep=>ep==released).ThenBy(ep=>ep).Select(Hash).ToList();
                var actual=qb.AddAccepted.Skip(accepted).ToList();
                DesktopTests.Check(actual.SequenceEqual(expected)&&desk.state.Jobs.Count==released&&
                    desk.state.DirectAddIntents.Count==0&&calls.Count==1&&calls[0].After==previous&&!calls[0].Backfill,
                    $"phase54 daily catch-up day {day+1}: new={arrivals[day]} total_released={released} queued_now={actual.Count}");
            }
            P54Require(qb.AddAttempts.Count==released&&qb.AddAttempts.Distinct(StringComparer.OrdinalIgnoreCase).Count()==released,
                "T1c no duplicate hash across daily ticks");

            // Recreate the Desk after hiding it: State.Read must restore the same
            // jobs, and the next check must not backfill or duplicate any of them.
            desk.Hide();
            var restartCalls=new List<(string Id,int After,bool Backfill)>();
            using var restarted=new Desk(new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
            restarted.ShowInTaskbar=false;restarted.Opacity=0;restarted.Show();
            try{
                restarted.LookupEpisodes=(s,after,backfill)=>{
                    restartCalls.Add((s.Id,after,backfill));
                    return Task.FromResult(new SearchResult(MergeReleases(raw.Where(r=>r.Episode<=released)),""));
                };
                restarted.initialFollowCheck=true;
                int accepted=qb.AddAccepted.Count;
                restarted.P54PumpTask(restarted.SyncDirect(),"daily restart idle sync");
                DesktopTests.Check(restarted.state.Jobs.Count==released&&restarted.state.DirectAddIntents.Count==0&&
                    qb.AddAccepted.Count==accepted&&restartCalls.Count==1&&restartCalls[0].After==released,
                    $"phase54 daily restart reloads {released} jobs and adds nothing on unchanged feed");

                released++;
                sub.LastAttemptUtc=DateTime.MinValue;
                restarted.initialFollowCheck=false;
                restartCalls.Clear();accepted=qb.AddAccepted.Count;
                restarted.P54PumpTask(restarted.SyncDirect(),"daily restart new episode");
                DesktopTests.Check(qb.AddAccepted.Skip(accepted).SequenceEqual(new[]{Hash(released)})&&
                    restarted.state.Jobs.TryGetValue(id+"-"+released,out var latestJob)&&latestJob.Hash==Hash(released)&&
                    restarted.state.Jobs.Count==released&&restartCalls.Count==1&&restartCalls[0].After==released-1,
                    $"phase54 daily restart then new episode {released} syncs exactly once");
            }finally{restarted.Hide();}
        }finally{SynchronizationContext.SetSynchronizationContext(previousContext);desk.Hide();}
    }

    // T2: whole-season selection from several sources with two qB failures in the
    // batch. Other episodes must still be added, and a retry must reconcile rather
    // than send a second hash for an accepted episode.
    internal void ExercisePhase54FullSeasonBatch(){
        var qb=new Phase54Qb();
        using var http=new HttpClient(qb){BaseAddress=new Uri("http://fake.invalid/")};
        using var desk=new Desk(new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
        desk.ShowInTaskbar=false;desk.Opacity=0;desk.Show();
        var previousContext=SynchronizationContext.Current;
        using var uiContext=new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(uiContext);
        try{
            desk.P54ResetDesk(qb);
            const int totalEpisodes=24;
            string id="854201101",name="整季多源极限";
            var sub=new DirectSubscription{Id=id,Title=name,Baseline=3,IncludeCurrent=true};
            DirectStore.All[id]=sub;
            string folder=Path.Combine(Host.Root,Feed.FolderName(name));
            for(int ep=1;ep<=2;ep++){
                string h=P54Hash($"{id}:pre:{ep}");
                desk.state.Jobs[id+"-"+ep]=new Job(id+"-"+ep,name,ep,name+" 已存在",h,folder,Origin:JobOrigin.DirectSelection);
                qb.Tasks.Add(new Transfer(h,"phase54 existing","downloading",.1,0,"",folder,100_000_000,priority:300));
            }
            var rows=MergeReleases(P54Plan(7000,name,3,totalEpisodes-3));
            var choices=ManualChoices(sub,rows,desk.BestDirectRelease,false,false,ep=>desk.state.Jobs.ContainsKey(id+"-"+ep));
            P54Require(choices.Count==22&&choices.Select(r=>r.Episode).SequenceEqual(Enumerable.Range(3,22))&&
                choices.All(r=>r.Score==300),"T2 whole-season choices");
            string dropHash=choices.Single(r=>r.Episode==10).Hash;
            string timeoutHash=choices.Single(r=>r.Episode==15).Hash;
            qb.DropBeforeAcceptOnce.Add(dropHash);
            qb.AcceptThenTimeoutOnce.Add(timeoutHash);
            var chosenByEpisode=choices.ToDictionary(r=>r.Episode);
            desk.P54PumpTask(desk.AddDirectReleases(sub,choices,JobOrigin.DirectSelection,detached:false,userInitiated:true,alternatives:rows),"T2 first batch");
            P54Require(desk.state.Jobs.Count==22&&desk.state.DirectAddIntents.Count==2,"T2 first pass counts");
            P54Require(desk.state.DirectAddIntents.ContainsKey(id+"-10")&&desk.state.DirectAddIntents.ContainsKey(id+"-15"),"T2 first pass pending keys");
            foreach(int ep in Enumerable.Range(3,totalEpisodes-2).Where(e=>e!=10&&e!=15))
                P54Require(desk.state.Jobs.TryGetValue(id+"-"+ep,out var job)&&job.Hash==chosenByEpisode[ep].Hash,"T2 batch success "+ep);
            P54Require(qb.AddAttempts.Count==22&&qb.AddAccepted.Count==21&&qb.Tasks.Count==23&&
                !qb.Tasks.Any(t=>t.hash==dropHash)&&qb.Tasks.Any(t=>t.hash==timeoutHash),"T2 first pass qB");
            P54Require(sub.LastError.Length>0,"T2 partial whole-season qB failure remains visible in LastError");
            var disk1=State.Read();
            P54Require(disk1.Jobs.Count==22&&disk1.DirectAddIntents.Count==2&&disk1.DirectAddIntents.ContainsKey(id+"-10")&&
                disk1.DirectAddIntents.ContainsKey(id+"-15"),"T2 first pass persisted pending");

            // Same-essence retry, as the next UI/sync check does after a failure.
            desk.P54PumpTask(desk.AddDirectReleases(sub,choices,JobOrigin.DirectSelection,detached:false,userInitiated:true,alternatives:rows),"T2 retry batch");
            P54Require(desk.state.Jobs.Count==totalEpisodes&&desk.state.DirectAddIntents.Count==0,"T2 recovered season job counts");
            P54Require(sub.LastError.Length==0,"T2 successful recovery clears LastError");
            foreach(int ep in Enumerable.Range(1,totalEpisodes))
                P54Require(desk.state.Jobs.TryGetValue(id+"-"+ep,out var job)&&(ep<=2||job.Hash==chosenByEpisode[ep].Hash)&&job.Folder==folder,"T2 final episode mapping "+ep);
            P54Require(qb.AddAccepted.Count==22&&qb.AddAttempts.Count==23&&qb.Tasks.Count==totalEpisodes&&
                qb.Tasks.Select(t=>t.hash).Distinct(StringComparer.OrdinalIgnoreCase).Count()==totalEpisodes,"T2 final qB unique");
            P54Require(qb.AddAttempts.LongCount(x=>x==dropHash)==2&&qb.AddAccepted.LongCount(x=>x==dropHash)==1&&
                qb.AddAttempts.LongCount(x=>x==timeoutHash)==1,"T2 retry hash discipline");
            foreach(int ep in Enumerable.Range(3,totalEpisodes-2)){
                var r=chosenByEpisode[ep];
                string magnet=qb.AcceptedMagnet[r.Hash];
                if(r.Source=="动漫花园")P54Require(magnet==r.Magnet,"T2 动漫花园 magnet unchanged");
                else P54Require(magnet.StartsWith("magnet:?xt=urn:btih:"+r.Hash+"&tr=",StringComparison.Ordinal)&&
                    Regex.Matches(magnet,@"&tr=").Count==3,"T2 augmented magnet "+r.Source);
                P54Require(qb.FolderByHash[r.Hash]==folder,"T2 qB folder "+ep);
            }
            var disk2=State.Read();
            P54Require(disk2.Jobs.Count==totalEpisodes&&disk2.DirectAddIntents.Count==0&&disk2.Jobs.Keys.ToHashSet().SetEquals(desk.state.Jobs.Keys),"T2 persisted season");
            var usedSources=chosenByEpisode.Values.Select(r=>r.Source).Distinct().Count();
            DesktopTests.Check(true,
                $"phase54 whole-season multi-source: episodes={totalEpisodes} picked={choices.Count} sources={usedSources} first_pass_jobs=22 pending=2 attempts={qb.AddAttempts.Count} accepted={qb.AddAccepted.Count} final_unique_tasks={qb.Tasks.Count}");
        }finally{SynchronizationContext.SetSynchronizationContext(previousContext);desk.Hide();}
    }

    // T2b: drive the real hidden "选集下载" dialog with 22 selectable episodes.
    // Full/clear/latest/full again must drive submit count and final submission.
    internal void ExercisePhase54EpisodePickerBatch(){
        var qb=new Phase54Qb();
        using var http=new HttpClient(qb){BaseAddress=new Uri("http://fake.invalid/")};
        using var desk=new Desk(new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
        desk.ShowInTaskbar=false;desk.Opacity=0;desk.Show();
        var previousContext=SynchronizationContext.Current;
        using var uiContext=new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(uiContext);
        try{
            desk.P54ResetDesk(qb);
            string id="854202101",name="选集极限测试";
            var sub=new DirectSubscription{Id=id,Title=name,Baseline=3,IncludeCurrent=true};
            DirectStore.All[id]=sub;
            string folder=Path.Combine(Host.Root,Feed.FolderName(name));
            for(int ep=1;ep<=2;ep++){
                string h=P54Hash($"{id}:pre:{ep}");
                desk.state.Jobs[id+"-"+ep]=new Job(id+"-"+ep,name,ep,name+" 已存在",h,folder,Origin:JobOrigin.DirectSelection);
                qb.Tasks.Add(new Transfer(h,"phase54 existing","downloading",.1,0,"",folder,100_000_000,priority:300));
            }
            var rows=MergeReleases(P54Plan(7100,name,3,21));
            desk.LookupEpisodes=(_,_,_)=>Task.FromResult(new SearchResult(rows,""));
            bool inspected=false;
            desk.BeginInvoke((Action)(()=>{
                var dialog=desk.OwnedForms.Single(f=>f.Text=="选集下载");
                var panel=dialog.Controls.OfType<FlowLayoutPanel>().Single();
                var buttons=panel.Controls.OfType<SoftButton>().ToList();
                var submit=dialog.Controls.OfType<SoftButton>().Single(b=>b.Text.StartsWith("下载所选"));
                var toggle=dialog.Controls.OfType<SoftButton>().Single(b=>b.Text=="全选"||b.Text=="取消全选");
                var latest=dialog.Controls.OfType<SoftButton>().Single(b=>b.Text=="最新集");
                P54Require(buttons.Count==24&&buttons[0].Text=="第 24 集"&&buttons[21].Text=="第 3 集"&&
                    buttons.Take(22).All(b=>b.Enabled)&&buttons.Skip(22).All(b=>!b.Enabled)&&!submit.Enabled,"T2b picker initial order/state");
                toggle.PerformClick();
                P54Require(toggle.Text=="取消全选"&&submit.Text.EndsWith("(22)",StringComparison.Ordinal)&&submit.Enabled,"T2b picker choose all");
                toggle.PerformClick();
                P54Require(toggle.Text=="全选"&&submit.Text.EndsWith("(0)",StringComparison.Ordinal)&&!submit.Enabled,"T2b picker clear all");
                latest.PerformClick();
                P54Require(submit.Text.EndsWith("(1)",StringComparison.Ordinal)&&submit.Enabled&&toggle.Text=="全选","T2b picker latest only");
                toggle.PerformClick();
                P54Require(toggle.Text=="取消全选"&&submit.Text.EndsWith("(22)",StringComparison.Ordinal)&&submit.Enabled,"T2b picker select all again");
                inspected=true;
                submit.PerformClick();
            }));
            desk.P54PumpTask(desk.DownloadDirectAvailable(new[]{id},false,choose:true),"T2b picker batch");
            P54Require(inspected,"T2b picker callback");
            P54Require(qb.AddAttempts.Count==22&&qb.AddAccepted.Count==22&&desk.state.Jobs.Count==24&&
                Enumerable.Range(1,24).All(ep=>desk.state.Jobs.ContainsKey(id+"-"+ep)),"T2b submitted picked episodes");
            P54Require(desk.state.DirectAddIntents.Count==0&&desk.state.Jobs.Values.All(j=>qb.Tasks.Any(t=>t.hash==j.Hash)),"T2b picker persisted");
            DesktopTests.Check(true,$"phase54 episode picker: choices=22 select_all=22 clear=0 latest=1 select_all_again=22 queued=22");
        }finally{SynchronizationContext.SetSynchronizationContext(previousContext);desk.Hide();}
    }

    // T2c: pure ManualChoices properties over 400 deterministic multi-source sets.
    internal void ExercisePhase54SelectionProperties(){
        var rng=new Random(540202);
        long checks=0;
        for(int c=0;c<400;c++){
            int baseline=rng.Next(1,13);
            int maxEp=rng.Next(2,41);
            var rows=new List<DirectRelease>();
            var present=new List<int>();
            for(int ep=1;ep<=maxEp;ep++){
                if(rng.Next(5)==0)continue;
                present.Add(ep);
                int count=rng.Next(1,5);
                for(int n=0;n<count;n++){
                    int source=rng.Next(P54Sources.Length+1);
                    string src=source==P54Sources.Length?"其他来源":P54Sources[source];
                    int tier=rng.Next(3); // 0=300, 1=200, 2=100
                    int score=300-100*tier;
                    string lang=tier==0?"简体":tier==1?"简日":"繁體";
                    string hash=P54Hash($"prop:{c}:{ep}:{n}");
                    rows.Add(P54Row($"选集属性 第{ep:00}集 [1080p][{lang}]",hash,src,ep,score,(330+rng.Next(1,60))<<20,rng.Next(0,101)));
                }
            }
            if(rows.Count==0)continue;
            var existing=new HashSet<int>(present.Where(_=>rng.Next(4)==0));
            var dismissed=new HashSet<int>(present.Where(_=>rng.Next(5)==0));
            var sub=new DirectSubscription{Id="854203101",Title="选集属性",Baseline=baseline,Dismissed=dismissed};
            bool Exists(int ep)=>existing.Contains(ep);
            var groups=rows.GroupBy(r=>r.Episode).ToDictionary(g=>g.Key,g=>BestDirectRelease(g));
            int max=present.Max();
            bool removed(int ep)=>existing.Contains(ep)||ep<baseline||dismissed.Contains(ep);

            var all=ManualChoices(sub,rows,BestDirectRelease,false,false,Exists);
            P54Require(all.Select(r=>r.Episode).SequenceEqual(present.Where(ep=>!existing.Contains(ep)).Order()),
                $"T2c all-selection episodes case {c}");
            P54Require(all.All(r=>r==groups[r.Episode]),$"T2c all-selection best-per-episode case {c}");

            var onlyLatest=ManualChoices(sub,rows,BestDirectRelease,true,false,Exists);
            var expectedLatest=existing.Contains(max)?[]:new[]{groups[max]};
            P54Require(onlyLatest.SequenceEqual(expectedLatest),$"T2c latest chooses before existing filter case {c}");

            var backfill=ManualChoices(sub,rows,BestDirectRelease,false,true,Exists);
            var expectedBackfillEps=present.Where(ep=>!removed(ep)).Order().ToList();
            if(!backfill.Select(r=>r.Episode).SequenceEqual(expectedBackfillEps)||
                !backfill.All(r=>r==groups[r.Episode]))
                throw new InvalidDataException(
                    $"phase54 T2c backfill-selection case {c} baseline={baseline} present=[{string.Join(',',present)}] "+
                    $"existing=[{string.Join(',',existing.Order())}] dismissed=[{string.Join(',',dismissed.Order())}] "+
                    $"expected=[{string.Join(',',expectedBackfillEps)}] actual=[{string.Join(',',backfill.Select(r=>r.Episode))}] "+
                    $"best_equal={string.Join(',',backfill.Select(r=>r==groups[r.Episode]))}");

            var latestBackfill=ManualChoices(sub,rows,BestDirectRelease,true,true,Exists);
            var expectedLatestBackfill=removed(max)?[]:new[]{groups[max]};
            P54Require(latestBackfill.SequenceEqual(expectedLatestBackfill),$"T2c latest-backfill case {c}");
            checks+=all.Count+onlyLatest.Count+backfill.Count+latestBackfill.Count+4;
        }
        DesktopTests.Check(checks>0,$"phase54 manual selection properties: seed=540202 cases=400 observations={checks}");
    }
}
