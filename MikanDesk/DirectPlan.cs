using System.Text.Json;

class PlanEpisode {
    public string SubscriptionId {get;set;}="";
    public int Episode {get;set;}
    public int Wave {get;set;}
    public string Title {get;set;}="";
    public string Hash {get;set;}="";
    public string Source {get;set;}="";
    public string TorrentUrl {get;set;}="";
    public string Magnet {get;set;}="";
    public int Score {get;set;}
    public long Size {get;set;}
    public int Seeders {get;set;}
    public bool Sidecar {get;set;}
    public int Attempts {get;set;}
    public DateTime RetryUtc {get;set;}
    [System.Text.Json.Serialization.JsonIgnore] public DateTime WaitingSince {get;set;}
    [System.Text.Json.Serialization.JsonIgnore] public string WaitingFor {get;set;}="";
    public bool Failed {get;set;}
    public bool Deferred {get;set;}
    public double LastProgress {get;set;}
    [System.Text.Json.Serialization.JsonIgnore] public DateTime LastProgressUtc {get;set;}
}
class DirectPlanState {
    public int Skipped {get;set;}
    public bool Active {get;set;}
    public string Strategy {get;set;}="waves";
    public bool NewestFirst {get;set;}=true;
    public bool Backfill {get;set;}=true;
    public DateTime WaveStartedUtc {get;set;}
    public DateTime LastBackfillUtc {get;set;}
    public List<string> ShowOrder {get;set;}=new();
    public Dictionary<string,string> Directions {get;set;}=new();
    public List<PlanEpisode> Queue {get;set;}=new();
}
static class DirectPlanStore {
    const string FileName="direct-plan.json";
    const string Backup=FileName+".bak";
    static bool recovered;
    internal static DirectPlanState Data {get;private set;}=Load();
    static void EnsureBackup(){
        if(File.Exists(Backup)){
            try{ReadFile(Backup);return;}catch(Exception ex)when(ex is IOException or JsonException or InvalidDataException or UnauthorizedAccessException){}
        }
        try{File.Copy(FileName,Backup,true);}catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){}
    }
    static DirectPlanState Load(){
        if(!File.Exists(FileName)&&!File.Exists(Backup))return new();
        try{
            var data=ReadFile(FileName);
            EnsureBackup();
            return data;
        }
        catch(Exception ex)when(ex is IOException or JsonException or InvalidDataException or UnauthorizedAccessException){
            if(!File.Exists(Backup))throw new InvalidDataException("direct-plan.json 损坏且无可用备份",ex);
            var result=ReadFile(Backup);recovered=true;return result;
        }
    }
    static DirectPlanState ReadFile(string path){
        var data=JsonSerializer.Deserialize<DirectPlanState>(File.ReadAllBytes(path))??throw new InvalidDataException();
        if(data.ShowOrder==null||data.ShowOrder.Any(x=>x is null)||data.Strategy is null||
            data.Directions==null||data.Directions.Any(x=>x.Value is null)||data.Queue==null||
            data.Queue.Any(x=>x==null||string.IsNullOrEmpty(x.SubscriptionId)||string.IsNullOrEmpty(x.Hash)||
                x.Title is null||x.Source is null||x.TorrentUrl is null||x.Magnet is null))throw new InvalidDataException();
        return data;
    }
    internal static void Save(){
        string tmp=FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var fs=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){JsonSerializer.Serialize(fs,Data);fs.Flush(true);}
            if(File.Exists(FileName))File.Replace(tmp,FileName,recovered?FileName+".corrupt":Backup);
            else{
                File.Copy(tmp,Backup,true);
                File.Move(tmp,FileName);
            }
            recovered=false;
        }
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal static void EnsureOrder(){
        Data.ShowOrder.RemoveAll(id=>!DirectStore.All.ContainsKey(id));
        foreach(string id in DirectStore.All.Keys)if(!Data.ShowOrder.Contains(id))Data.ShowOrder.Add(id);
    }
}

partial class Desk {
    bool directPlanning;
    // Cold ranking inside a tier. A tracker count is never a speed measurement.
    internal static double DirectUtility(DirectRelease r)=>ReleaseUtility(r,false);
    // For a fresh choice the tracker population is only a weak prior. Preserve
    // the original scale for switch thresholds on an already running job.
    internal static double InitialUtility(DirectRelease r)=>ReleaseUtility(r,true);
    static double ReleaseUtility(DirectRelease r,bool initial){
        int tier=LangTier(r.Score);
        // GPT review: language is a tie-breaker, not strong enough to let a slow
        // unknown-swarm release beat a healthy known-swarm one.
        double language=tier>=3?6.0:tier==2?3.0:0.0;
        double quality=Math.Min(8,r.Score%100)*0.15;
        // Nyaa reports live swarm size. Use saturating log growth instead of raw
        // seeders; unknown-swarm rows are penalized rather than treated as zero.
        bool known=r.Source=="NYAA";
        double seeds=Math.Max(0,r.Seeders);
        // A smooth ceiling keeps sparse swarms distinguishable without letting
        // hundreds of remote seeders overwhelm language or local history.
        if(initial)seeds=64*seeds/(64+seeds);
        double swarm=known?6*Math.Log2(1+seeds):-6;
        // 1080p only is already enforced. Among them prefer releases around or
        // below 400MiB; a >1GiB file starts slower and needs more pieces.
        double sizeCost=r.Size>=100L*1024*1024?Math.Clamp(3*Math.Log2(r.Size/(400d*1024*1024)),-2.0,8.0):0;
        return swarm+language+quality-sizeCost;
    }
    DirectRelease BestDirectRelease(IEnumerable<DirectRelease> rows)=>speeds.Pick(rows,prefs.SimplifiedFloor);
    static DirectRelease PlanRelease(PlanEpisode p)=>new(p.Source,p.Title,p.Hash,p.TorrentUrl,p.Magnet,p.Episode,p.Score,p.Size,p.Seeders,p.Sidecar);
    // Only automatic follow uses the subscription baseline. Explicit requests
    // see every eligible episode, including those released after subscribing.
    internal static List<DirectRelease> ChooseEpisodes(IEnumerable<DirectRelease> rows,
        Func<IEnumerable<DirectRelease>,DirectRelease> best,int after=0,bool latestOnly=false){
        var groups=rows.Where(r=>r.Episode>after&&r.Episode>0).GroupBy(r=>r.Episode).OrderBy(g=>g.Key);
        return (latestOnly?groups.TakeLast(1):groups).Select(best).ToList();
    }

    internal static List<PlanEpisode> BuildQueue(IEnumerable<string> ids,
        Dictionary<string,List<DirectRelease>> available,bool waves,bool newestFirst,
        Dictionary<string,string> directions,Func<string,int,bool> skip){
        List<PlanEpisode> result=[];
        foreach(string id in ids.Distinct()){
            if(!available.TryGetValue(id,out var eps))continue;
            bool desc=directions.TryGetValue(id,out var value)?value=="desc":newestFirst;
            int rank=0;
            foreach(var r in desc?eps.OrderByDescending(x=>x.Episode):eps.OrderBy(x=>x.Episode)){
                if(skip(id,r.Episode))continue;
                result.Add(FromRelease(id,r,waves?rank++:0));
            }
        }
        // Stable ordering retains the chosen show order inside each round.
        return waves?result.OrderBy(x=>x.Wave).ToList():result;
    }

    // A saved job is already owned by qB even when the cold-start task list has
    // not arrived yet. Never re-enqueue it from an empty in-memory snapshot.
    internal static bool SkipExisting(Job? job,Transfer? task)=>
        job!=null||task!=null&&(task.progress>=1||Stopped(task));
    internal static bool PlanSettled(bool failed,Job? job,Transfer? task)=>
        failed||job!=null&&(job.Local||task!=null&&(task.progress>=1||Stopped(task)));
    internal static void RetryPlanItem(DirectPlanState cfg,PlanEpisode item,DateTime now){
        if(++item.Attempts>=4){item.Failed=true;return;}
        item.RetryUtc=now.AddSeconds(item.Attempts switch{1=>30,2=>120,_=>300});
        // Move only the failed item. A cooldown must not block unrelated episodes.
        if(cfg.Strategy=="waves")item.Wave=cfg.Queue.Max(x=>x.Wave)+1;
        cfg.Queue.Remove(item);cfg.Queue.Add(item);
    }
    // Never resubmit a saved job. Distinguish absence from normal qB queueing.
    // Checking, pausing, or a transition to active resets the waiting clock.
    internal static void ObservePlanProgress(PlanEpisode item,Transfer? task,DateTime now){
        if(item.Failed||item.Deferred)return;
        if(task==null||task.state=="queuedDL"&&task.progress<1){
            string reason=task==null?"absent":"queued";
            item.LastProgressUtc=default;
            if(item.WaitingFor!=reason||item.LastProgress!=(task?.progress??0)){
                item.WaitingFor=reason;item.WaitingSince=now;item.LastProgress=task?.progress??0;
            }
            if(now-item.WaitingSince>=TimeSpan.FromMinutes(task==null?3:10))item.Deferred=true;
            return;
        }
        item.WaitingFor="";
        if(task.progress>=1||Stopped(task)){item.LastProgressUtc=default;return;}
        if(task.state is "error" or "missingFiles"){item.Deferred=true;return;}
        if(task.state is not ("downloading" or "forcedDL" or "stalledDL" or "metaDL")){item.LastProgressUtc=default;return;}
        if(item.LastProgressUtc==default||task.progress!=item.LastProgress){
            item.LastProgress=task.progress;item.LastProgressUtc=now;return;
        }
        if(now-item.LastProgressUtc>=TimeSpan.FromSeconds(180))item.Deferred=true;
    }

    async Task StartDirectPlan(string[] ids,string strategy,bool newestFirst,List<string> order,Dictionary<string,string> directions){
        if(BlockedByPause())return;
        if(switchRunning||directWorking||directPlanning||busy||working||PausedQueue){status.Text="当前有操作进行中或下载已暂停，请稍后重试。";return;}
        ResetSwitchWatch();
        int revision=pauseRevision;
        directWorking=true;UpdateHead();
        try{
            var cfg=DirectPlanStore.Data;
            DirectPlanStore.EnsureOrder();
            var ordered=ids.Where(id=>DirectStore.All.ContainsKey(id)).Distinct().ToArray();
            if(ordered.Length==0){status.Text="没有可计划的追番。";return;}
            await ReleasePackHolds(ordered);
            var available=new Dictionary<string,List<DirectRelease>>();
            // Keep UI state on the WinForms context. Network requests may finish
            // out of order, but BuildQueue always takes the user's original order.
            int completed=0;
            async Task Search(string id){
                if(revision!=pauseRevision||PausedQueue||!DirectStore.All.TryGetValue(id,out var sub))return;
                if(sub.Baseline<0)await EstablishDirectBaseline(sub);
                if(sub.Baseline<0||PausedQueue||revision!=pauseRevision)return;
                var (rows,error)=await FetchDirect(sub,CancellationToken.None,backfill:true);
                if(DirectStore.All.GetValueOrDefault(id)!=sub)return;
                sub.LastError=error;
                var ep=ChooseEpisodes(rows,BestDirectRelease);
                if(ep.Count>0)available[id]=ep;
                status.Text=$"已检索 {++completed}/{ordered.Length} 部";
            }
            status.Text=$"正在检索 {ordered.Length} 部番剧…";
            foreach(var pair in ordered.Chunk(2)){
                await Task.WhenAll(pair.Select(Search));
                if(PausedQueue||revision!=pauseRevision){status.Text="检索中断，未更改计划。";return;}
            }
            DirectStore.Save();
            if(available.Count==0){status.Text="来源暂时没有可计划的集数，请稍后重试。";return;}
            if(cfg.Active&&available.Count<ordered.Length){status.Text="部分番剧未查到资源，已保留原计划。";return;}
            bool Skip(string id,int episode){
                if(!DirectStore.All.ContainsKey(id)||state.Blocked.Contains(id))return true;
                var job=state.Jobs.GetValueOrDefault(id+"-"+episode);
                return SkipExisting(job,job==null?null:tasks.GetValueOrDefault(job.Hash));
            }
            var queue=BuildQueue(ordered,available,strategy=="waves",newestFirst,directions,Skip);
            if(PausedQueue||queue.Count==0){status.Text=PausedQueue?"下载已暂停，未更改计划。":"没有待下载的集数，已保留单独暂停的任务。";return;}
            cfg.Strategy=strategy;cfg.NewestFirst=newestFirst;cfg.ShowOrder=order;cfg.Directions=directions;
            cfg.Skipped=0;cfg.Queue=queue;cfg.Active=queue.Count>0;cfg.WaveStartedUtc=DateTime.UtcNow;cfg.LastBackfillUtc=DateTime.MinValue;DirectPlanStore.Save();
            status.Text=$"下载计划已开始 · {available.Count} 部 · {queue.Count} 集";
            Render();
        }catch(Exception ex){status.Text="下载计划创建失败："+Sync.Explain(ex);Sync.Note("直接下载计划 · "+Sync.Explain(ex));}
        finally{directWorking=false;UpdateHead();nextView=DateTime.MinValue;}
        await AdvanceDirectPlan();
    }
    static PlanEpisode FromRelease(string id,DirectRelease r,int wave)=>new(){SubscriptionId=id,Episode=r.Episode,Wave=wave,Title=r.Title,Hash=r.Hash,
        Source=r.Source,TorrentUrl=r.TorrentUrl,Magnet=r.Magnet,Score=r.Score,Size=r.Size,Seeders=r.Seeders,Sidecar=r.Sidecar};
    internal static bool TemporaryLookupFailure(Exception? error)=>error is OperationCanceledException or TimeoutException or
        System.Net.Http.HttpRequestException{StatusCode:null or System.Net.HttpStatusCode.RequestTimeout or
            System.Net.HttpStatusCode.TooManyRequests or >=System.Net.HttpStatusCode.InternalServerError};
    long nextPlanProbe;
    async Task AdvanceDirectPlan(){
        if(!StableLink||Environment.TickCount64<nextPlanProbe)return;
        if(switchRunning||directPlanning||directWorking||busy||working||updating||Paused)return;
        var cfg=DirectPlanStore.Data;if(!cfg.Active||cfg.Queue.Count==0)return;
        bool? speedSample=null;
        directPlanning=true;
        try{
            var passUtc=DateTime.UtcNow;
            var due=cfg.Queue.Where(x=>x.RetryUtc<=passUtc||state.Jobs.ContainsKey(Key(x))).ToList();
            if(due.Count==0)return;
            int wave=cfg.Strategy=="waves"?due.Min(x=>x.Wave):0;
            var current=cfg.Strategy=="waves"?due.Where(x=>x.Wave==wave).ToList():due.Take(1).ToList();
            static string Key(PlanEpisode e)=>e.SubscriptionId+"-"+e.Episode;
            // Refresh live transfer state at the start of every scheduling pass.
            // The 1.5s clock may race the 3s UI poll; stale progress here would
            // delay a completed wave or make an already finished item look stuck.
            bool? readiness=null;
            try{
                await ConnectForQueue();
                tasks=(await client.List()).ToDictionary(t=>t.hash);
                if(!testing)readiness=await client.TransferReady();
                if(!testing&&readiness==null){
                    nextPlanProbe=Environment.TickCount64+15000;
                    InterruptNetwork();return;
                }
            }catch{nextPlanProbe=Environment.TickCount64+15000;InterruptNetwork();throw;}
            if(!StableLink||Paused)return;
            // This pass owns the poll while directPlanning blocks UpdateJobs.
            if(!working&&DateTime.Now>=nextView){
                speedSample=testing?await CheckFullSpeed():applied?.Down==0&&readiness==true;
                RefreshJobView(true,speedSample,deferSwitch:true);
            }
            foreach(var item in current){
                if(!StableLink||Paused||working||busy)return;
                if(item.Failed||state.Jobs.ContainsKey(Key(item)))continue;
                if(!DirectStore.All.TryGetValue(item.SubscriptionId,out var sub)||state.Blocked.Contains(item.SubscriptionId)){
                    item.Failed=true;DirectPlanStore.Save();continue;
                }
                if(!StableLink||Paused||working||busy)return;
                if(tasks.ContainsKey(item.Hash)){
                    item.Failed=true;Sync.Note($"计划保留已有任务 · {sub.Title} 第 {item.Episode} 集");DirectPlanStore.Save();continue;
                }
                List<DirectRelease>? alternatives=null;
                if(item.Attempts>0&&item.Source=="NYAA"){
                    try{alternatives=(await LookupEpisodes(sub,item.Episode-1,true)).Rows;}
                    catch(Exception ex)when(ex is IOException or System.Net.Http.HttpRequestException or OperationCanceledException){}
                    if(!StableLink||Paused||working||busy||DirectStore.All.GetValueOrDefault(sub.Id)!=sub)return;
                }
                bool unavailable=false;
                try{await AddDirectReleases(sub,[PlanRelease(item)],JobOrigin.ManualPlan,alternatives:alternatives,
                    lookupUnavailable:()=>unavailable=true);}
                catch(Exception ex)when(ex is TimeoutException or System.Net.Http.HttpRequestException){
                    Sync.Note($"计划提交中断 · {sub.Title} 第 {item.Episode} 集 · {Sync.Explain(ex)}");
                }
                if(Paused)return;
                if(unavailable){
                    // No qB mutation was attempted. Don't consume a source attempt.
                    item.RetryUtc=DateTime.UtcNow.AddMinutes(2);
                    DirectPlanStore.Save();
                    status.Text="种子检索暂不可用，2 分钟后重试";
                    nextPlanProbe=Environment.TickCount64+15000;return;
                }
                if(state.Jobs.ContainsKey(Key(item))&&item.Episode>=sub.Baseline&&
                    !cfg.Queue.Any(q=>q.SubscriptionId==item.SubscriptionId&&q.Episode>item.Episode)){
                    ScheduleExtras(sub.Id,item.Episode);state.Save();
                }
                // The pre-submission snapshot cannot show the new transfer.
                nextView=DateTime.MinValue;
                if(!state.Jobs.ContainsKey(Key(item))){
                    if(!StableLink||Paused||working||busy)return;
                    RetryPlanItem(cfg,item,DateTime.UtcNow);
                    Sync.Note($"计划添加失败 · {sub.Title} 第 {item.Episode} 集 · "+(item.Failed?"重试已用尽":$"{item.RetryUtc.ToLocalTime():HH:mm:ss} 重试"));
                    DirectPlanStore.Save();DirectStore.Save();
                }
            }
            if(!StableLink||Paused)return;
            current.RemoveAll(x=>!x.Failed&&!state.Jobs.ContainsKey(Key(x))&&x.RetryUtc>passUtc);
            if(current.Count==0)return;
            var now=DateTime.UtcNow;
            foreach(var item in current){
                if(item.Deferred||!state.Jobs.TryGetValue(Key(item),out var progressJob)||progressJob.Local)continue;
                ObservePlanProgress(item,tasks.GetValueOrDefault(progressJob.Hash),now);
                if(item.Deferred)Sync.Note($"计划延后 · {DirectStore.All.GetValueOrDefault(item.SubscriptionId)?.Title} 第 {item.Episode} 集 · 异常、任务缺失或等待过久");
            }
            bool Settled(PlanEpisode item)=>item.Deferred||PlanSettled(item.Failed,
                state.Jobs.GetValueOrDefault(Key(item)),tasks.GetValueOrDefault(state.Jobs.GetValueOrDefault(Key(item))?.Hash??""));
            bool done=current.All(Settled);
            if(done){
                cfg.Queue.RemoveAll(current.Contains);
                cfg.Active=cfg.Queue.Count>0;
                cfg.WaveStartedUtc=DateTime.UtcNow;cfg.LastBackfillUtc=DateTime.MinValue;
                cfg.Skipped+=current.Count(x=>x.Failed||x.Deferred||!state.Jobs.TryGetValue(Key(x),out var job)||
                    !job.Local&&tasks.TryGetValue(job.Hash,out var t)&&Stopped(t)&&t.progress<1);
                status.Text=cfg.Active?$"准备下一轮 · 剩余 {cfg.Queue.Count} 集":cfg.Skipped==0?"下载计划已完成":$"计划结束 · 跳过 {cfg.Skipped} 集，请查看同步记录";
                DirectPlanStore.Save();Render();
            }else{
                // Optional elasticity: never changes which latest episodes start
                // first. Only after they have run >=30s, unrestricted mode is
                // under 17MiB/s, and fewer than 8 tasks are active may one next
                // layer task enter every 10s. Strict users can turn it off.
                if(cfg.Strategy=="waves"&&cfg.Backfill&&applied?.Down==0&&DateTime.UtcNow-cfg.WaveStartedUtc>=TimeSpan.FromSeconds(30)&&
                    DateTime.UtcNow-cfg.LastBackfillUtc>=TimeSpan.FromSeconds(10)){
                    var ourHashes=state.Jobs.Values.Select(j=>j.Hash).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    var live=tasks.Values.Where(t=>ourHashes.Contains(t.hash)).ToArray();
                    int active=live.Count(t=>t.progress<1&&t.state is not ("stoppedDL" or "pausedDL" or "error" or "missingFiles"));
                    double total=live.Where(t=>t.progress<1).Sum(t=>t.dlspeed)/1048576d;
                    if(active<8&&total<17){
                        var next=cfg.Queue.Where(x=>x.Wave>wave&&!x.Failed&&x.Attempts==0).FirstOrDefault(x=>!state.Jobs.ContainsKey(x.SubscriptionId+"-"+x.Episode));
                        if(next!=null&&DirectStore.All.TryGetValue(next.SubscriptionId,out var nextSub)){
                            cfg.LastBackfillUtc=DateTime.UtcNow;DirectPlanStore.Save();
                            await AddDirectReleases(nextSub,[PlanRelease(next)],JobOrigin.Backfill);
                            nextView=DateTime.MinValue;
                        }
                    }
                }
                status.Text=cfg.Strategy=="waves"?$"第 {wave+1} 轮 · 同时下载 {current.Count(x=>!x.Failed)} 部 · 剩余 {cfg.Queue.Count} 集"+(cfg.Backfill?" · 空闲补位开":""):
                    $"按番下载 · {DirectStore.All.GetValueOrDefault(current[0].SubscriptionId)?.Title} 第 {current[0].Episode} 集";
            }
        }catch(Exception ex){Sync.Note("直接计划调度 · "+Sync.Explain(ex));}
        finally{
            directPlanning=false;
            if(StableLink&&speedSample is bool full)ObserveSwitches(true,full);
        }
    }
}
