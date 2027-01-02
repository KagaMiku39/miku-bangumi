using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

class DirectSubscription {
    public string Id {get;set;}="";
    public string Title {get;set;}="";
    public string Query {get;set;}="";
    public DateTime FollowedUtc {get;set;}
    public int Season {get;set;}
    public int Day {get;set;}
    public string Cover {get;set;}="";
    // Calendar clock breaks ties between confirmed checks only, never download priority.
    public string Updated {get;set;}="";
    // Explicit episode selection must not enqueue an extra episode behind the picker.
    public bool IncludeCurrent {get;set;}=true;
    public int Baseline {get;set;}=-1;
    // Number of consecutive clean-but-empty index replies before accepting a
    // genuinely unreleased show as baseline 0. A transient empty response must
    // not silently turn old episodes into "new" episodes.
    // A removed episode remains eligible even at/below the original follow boundary.
    public Dictionary<int,string> RestoreEpisodes {get;set;}=new();
    public HashSet<int> ExternalDetached {get;set;}=new();
    // Old dismissals did not record the downloader. The original client may still own the transfer.
    internal void NormalizeRemovalState(){
        ExternalDetached??=new();
        RestoreEpisodes??=new();
        Dismissed??=new();
    }
    public HashSet<int> Dismissed {get;set;}=new();
    public int EmptyBaselineChecks {get;set;}
    public DateTime LastEmptyBaselineUtc {get;set;}
    public DateTime FirstEmptyBaselineUtc {get;set;}
    public DateTime LastAttemptUtc {get;set;}
    public string LastError {get;set;}="";
}
static class DirectStore {
    const string FileName="direct-subs.json";
    const string Backup=FileName+".bak";
    static bool recovered;
    internal static Dictionary<string,DirectSubscription> All {get;private set;}=Load();
    static void EnsureBackup(){
        if(File.Exists(Backup)){
            try{ReadFile(Backup);return;}catch(Exception ex)when(ex is IOException or JsonException or InvalidDataException or UnauthorizedAccessException){}
        }
        try{File.Copy(FileName,Backup,true);}catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){}
    }
    static Dictionary<string,DirectSubscription> Load(){
        if(!File.Exists(FileName)&&!File.Exists(Backup))return new();
        try{
            var data=ReadFile(FileName);
            EnsureBackup();
            return data;
        }
        catch(Exception ex)when(ex is IOException or JsonException or InvalidDataException or UnauthorizedAccessException){
            if(!File.Exists(Backup))throw new InvalidDataException("direct-subs.json 损坏且无可用备份",ex);
            var result=ReadFile(Backup);recovered=true;return result;
        }
    }
    static Dictionary<string,DirectSubscription> ReadFile(string path){
        var data=JsonSerializer.Deserialize<Dictionary<string,DirectSubscription>>(File.ReadAllBytes(path))??throw new InvalidDataException();
        if(data.Any(x=>x.Value==null||x.Value.Id!=x.Key||string.IsNullOrWhiteSpace(x.Value.Title)||
            x.Value.Query is null||x.Value.Cover is null||x.Value.Updated is null||x.Value.LastError is null))throw new InvalidDataException();
        foreach(var sub in data.Values)sub.NormalizeRemovalState();
        return data;
    }
    internal static DirectSubscription[] NewestFirst()=>All.Values.Reverse().OrderByDescending(s=>s.FollowedUtc).ToArray();
    internal static void Save(){
        string tmp=FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var fs=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){JsonSerializer.Serialize(fs,All);fs.Flush(true);}
            if(File.Exists(FileName))File.Replace(tmp,FileName,recovered?FileName+".corrupt":Backup);
            else{
                File.Copy(tmp,Backup,true);
                File.Move(tmp,FileName);
            }
            recovered=false;
        }
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}

partial class Desk {
    static readonly HttpClient DirectHttp=CreateDirectHttp();
    static readonly PublicRssCache PublicFeeds=new(async url=>{
        using var budget=new CancellationTokenSource(TimeSpan.FromSeconds(12));
        return await DirectHttp.GetByteArrayAsync(url,budget.Token).ConfigureAwait(false);
    },()=>Environment.TickCount64);

    bool directWorking;
    readonly SemaphoreSlim directSubmission=new(1,1);
    internal static SocketsHttpHandler DirectTransport()=>
        new(){AllowAutoRedirect=false,UseCookies=false,UseProxy=true,
            AutomaticDecompression=System.Net.DecompressionMethods.All,ConnectTimeout=TimeSpan.FromSeconds(5),
            PooledConnectionIdleTimeout=TimeSpan.FromMinutes(2)};
    static HttpClient CreateDirectHttp(){
        var client=new HttpClient(new SiteGate(DirectTransport())){Timeout=TimeSpan.FromSeconds(30),MaxResponseContentBufferSize=4<<20};
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MikuBangumi/0.4.0");
        return client;
    }
    internal static string DirectQuery(string title){
        int cut=title.IndexOfAny(['～','~','·','：',':','，','。','！','？','（','(']);
        string q=(cut>1?title[..cut]:title).Trim();
        // Search engines match the full keyword string. Long light-novel titles
        // therefore need a distinctive short prefix, not the whole title.
        if(q.Length>12)q=q[..(char.IsHighSurrogate(q[11])?11:12)];
        return q;
    }
    static string DirectId(string title){
        uint n=BitConverter.ToUInt32(SHA256.HashData(Encoding.UTF8.GetBytes(TitleMatch.Key(title))),0);
        return (800000000u+(n%79000000u)).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
    static int LangTier(int score)=>score>=300?3:score>=200?2:score>=100?1:0;
    static long ParseSize(string text){
        var m=Regex.Match(text,@"([0-9]+(?:\.[0-9]+)?)\s*(K|M|G|T)?i?B",RegexOptions.IgnoreCase);
        if(!m.Success||!double.TryParse(m.Groups[1].Value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out double v))return 0;
        double mul=m.Groups[2].Value.ToUpperInvariant() switch{"K"=>1024d,"M"=>1048576d,"G"=>1073741824d,"T"=>1099511627776d,_=>1d};
        return (long)(v*mul);
    }
    static bool NyaaDownload(string link)=>Regex.IsMatch(link,@"\Ahttps://nyaa\.si/download/[0-9]{1,20}\.torrent\z");
    static string NyaaUrl(string query)=>"https://nyaa.si/?page=rss&q="+Uri.EscapeDataString(query)+"&c=1_0&f=0";
    static Task<List<DirectRelease>> NyaaReleases(AliasIndex index,string query,CancellationToken token)=>NyaaReleases(index,query,token,false);
    static async Task<List<DirectRelease>> NyaaReleases(AliasIndex index,string query,CancellationToken token,bool extrasOnly){
        string url=NyaaUrl(query);
        byte[] data=await PublicFeeds.Get(url,token,index.Id).ConfigureAwait(false);
        return ParseNyaa(index,data,extrasOnly:extrasOnly);
    }
    internal static List<DirectRelease> ParseNyaa(AliasIndex index,byte[] data,string[]? foreignNames=null,bool extrasOnly=false){
        using var stream=new MemoryStream(data);using var reader=XmlReader.Create(stream,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4*1024*1024});
        var doc=XDocument.Load(reader);var result=new List<DirectRelease>();
        foreach(var item in doc.Descendants("item")){
            string title=item.Element("title")?.Value??"";
            var extra=ExtraTag(index,title);
            if(extrasOnly!=(extra!=null))continue;
            var a=extra!=null?(episode:1,score:extra.Value.Score):index.AnalyzeCandidate(EpisodeTitle(title));
            if(foreignNames!=null){
                if(a.episode>0)continue;
                a=(ForeignEpisode(title,foreignNames),0);
            }
            if(a.episode<=0)continue;
            string hash=item.Elements().FirstOrDefault(e=>e.Name.LocalName=="infoHash")?.Value.Trim().ToLowerInvariant()??"";
            if(!Regex.IsMatch(hash,@"\A[0-9a-f]{40}\z"))continue;
            string link=item.Element("link")?.Value??"";
            if(!NyaaDownload(link))continue;
            long size=ParseSize(item.Elements().FirstOrDefault(e=>e.Name.LocalName=="size")?.Value??"");
            int.TryParse(item.Elements().FirstOrDefault(e=>e.Name.LocalName=="seeders")?.Value,out int seeders);
            result.Add(new("NYAA",title,hash,link,"",extrasOnly?0:a.episode,a.score,size,seeders,ExtraLabel:extra?.Label));
        }
        return result;
    }
    static async Task<List<DirectRelease>> DmhyReleases(AliasIndex index,string query,CancellationToken token){
        string url="https://www.dmhy.org/topics/list?keyword="+Uri.EscapeDataString(query);
        string html=await DirectHttp.GetStringAsync(url,token).ConfigureAwait(false);
        return ParseDmhy(index,html);
    }
    internal static List<DirectRelease> ParseDmhy(AliasIndex index,string html){
        var result=new List<DirectRelease>();
        foreach(Match row in Regex.Matches(html,@"<tr\b[^>]*>[\s\S]*?</tr>",RegexOptions.IgnoreCase)){
            string block=row.Value;if(!block.Contains("topics/view/",StringComparison.OrdinalIgnoreCase))continue;
            var mag=Regex.Match(block,@"href=""(magnet:\?[^""]+)""",RegexOptions.IgnoreCase);
            if(!mag.Success)continue;
            string magnet=System.Net.WebUtility.HtmlDecode(mag.Groups[1].Value);
            if(!TryMagnetHash(magnet,out string hash))continue;
            var titleMatch=Regex.Match(block,@"<td\s+class=""title""[^>]*>[\s\S]*?<a\s+href=""/topics/view/[^""]+""[^>]*>([\s\S]*?)</a>",RegexOptions.IgnoreCase);
            if(!titleMatch.Success)continue;
            string title=Regex.Replace(titleMatch.Groups[1].Value,@"<[^>]+>","").Trim();
            title=System.Net.WebUtility.HtmlDecode(title);
            var a=index.AnalyzeCandidate(title);if(a.episode<=0)continue;
            var size=Regex.Match(block,@"</a>\s*</td>\s*<td[^>]*align=""center""[^>]*>([^<]*?(?:KB|MB|GB|TB|B))\s*</td>",RegexOptions.IgnoreCase);
            result.Add(new("动漫花园",title,hash,"","magnet:?xt=urn:btih:"+hash,a.episode,a.score,ParseSize(size.Groups[1].Value)));
        }
        return result;
    }
    internal Func<DirectSubscription,int,bool,Task<SearchResult>> LookupEpisodes=
        (sub,after,backfill)=>FetchDirect(sub,CancellationToken.None,after,backfill);
    int baselineReads;
    async Task EstablishDirectBaseline(DirectSubscription sub,Action<SearchResult>? onFound=null){
        if(PausedQueue)return;
        int revision=pauseRevision;
        baselineReads++;UpdateHead();
        sub.LastAttemptUtc=DateTime.UtcNow;
        try{
            var result=await LookupEpisodes(sub,0,false);
            if(PausedQueue||revision!=pauseRevision)return;
            var (rows,error)=result;
            if(DirectStore.All.GetValueOrDefault(sub.Id)!=sub)return;
            // A non-empty error means at least one source, alias or the time
            // budget did not finish; rows can be a strict subset. Never turn
            // that partial max into the permanent follow boundary. Keep the
            // baseline unconfirmed (20s retry) and preserve clean-empty state.
            if(error.Length>0){sub.LastError=error;DirectStore.Save();return;}
            var usable=rows.Where(r=>r.Episode>0).ToArray();
            if(usable.Length==0){
                sub.LastError="";
                var now=DateTime.UtcNow;
                // Empty successes are cached for 15s. Only count genuinely
                // separated checks; immediate retries hitting that cache must
                // not confirm baseline 0 three times in a few milliseconds.
                if(sub.LastEmptyBaselineUtc!=default&&now-sub.LastEmptyBaselineUtc<TimeSpan.FromSeconds(20)){
                    sub.Baseline=-1;DirectStore.Save();if(!IsDisposed){Render();if(library)UpdateShelf();}return;
                }
                sub.LastEmptyBaselineUtc=now;
                if(sub.FirstEmptyBaselineUtc==default)sub.FirstEmptyBaselineUtc=now;
                sub.EmptyBaselineChecks++;
                if(sub.EmptyBaselineChecks<3||now-sub.FirstEmptyBaselineUtc<TimeSpan.FromMinutes(2)){
                    sub.Baseline=-1;
                    Sync.Note($"直接订阅基线待确认 · {sub.Title} · 暂未找到已播集（{sub.EmptyBaselineChecks}/3，至少观察2分钟）");
                    DirectStore.Save();if(!IsDisposed){Render();if(library)UpdateShelf();}return;
                }
                sub.Baseline=0;
            }else{sub.Baseline=usable.Max(r=>r.Episode);sub.EmptyBaselineChecks=0;sub.LastEmptyBaselineUtc=default;sub.FirstEmptyBaselineUtc=default;}
            sub.LastError="";
            YucFeed.RegisterDirect(sub.Id,sub.Title,sub.Day);
            _=EnsureDirectCover(sub);
            Sync.Note($"直接订阅 · {sub.Title} · 最新第 {sub.Baseline} 集");
            if(sub.Baseline>0)onFound?.Invoke(result);
        }catch(Exception ex){sub.LastError=Sync.Explain(ex);}
        finally{baselineReads--;if(!IsDisposed)UpdateHead();}
        DirectStore.Save();
        if(!IsDisposed){Render();if(library)UpdateShelf();}
    }
    async Task EnsureDirectCover(DirectSubscription sub){
        if(sub.Cover.Length==0)return;
        using var cover=await Covers.Load(sub.Id,sub.Cover);
    }
    bool checkingSubscriptions;
    bool initialFollowCheck=true;
    // Bound the search by actual automatic follow activity. A selected episode,
    // a local file or a staged edition cannot authorize a season of downloads.
    HashSet<int> FollowGaps(DirectSubscription sub){
        if(sub.Baseline is <0 or >=1899||PausedQueue||state.Blocked.Contains(sub.Id)||
            prefs.LatestOnly.Contains(sub.Id)||DirectStore.All.GetValueOrDefault(sub.Id)!=sub)return [];
        var last=state.Jobs.Values.Where(j=>j.Origin==JobOrigin.AutoFollow&&!j.Local&&j.ExtraLabel==null&&
            j.Episode is >0 and <1900&&j.Key==sub.Id+"-"+j.Episode&&!state.ExternalJobs.ContainsKey(j.Hash))
            .Select(j=>j.Episode).DefaultIfEmpty(0).Max();
        var gaps=new HashSet<int>();
        for(int ep=sub.Baseline+1;ep<last;ep++){
            string key=sub.Id+"-"+ep;
            if(!sub.Dismissed.Contains(ep)&&!SyncReserved(sub.Id,ep)&&
                !state.DirectAddIntents.ContainsKey(key))gaps.Add(ep);
        }
        foreach(int ep in sub.RestoreEpisodes.Keys)
            if(ep is >0 and <1900&&!SyncReserved(sub.Id,ep)&&!state.DirectAddIntents.ContainsKey(sub.Id+"-"+ep))gaps.Add(ep);
        return gaps;
    }
    async Task<SearchResult> ReadFollow(DirectSubscription sub,int after){
        int revision=pauseRevision;
        var recent=await LookupEpisodes(sub,after,false);
        if(quit||IsDisposed||revision!=pauseRevision)return recent;
        var gaps=FollowGaps(sub);
        if(gaps.Count==0)return recent;
        bool Usable(DirectRelease r)=>r.ExtraLabel==null&&(r.Source!="NYAA"||r.Seeders>0)&&
            !DirectSwitchPolicy.Used(state,tasks.Values,r.Hash)&&!state.EditionBackups.ContainsKey(r.Hash);
        recent=recent with{Rows=recent.Rows.Where(r=>!gaps.Contains(r.Episode)||Usable(r)).ToList()};
        // A partial response already schedules a short retry. Do not hit failing sources twice.
        if(recent.Error.Length>0)return recent;
        gaps.ExceptWith(recent.Rows.Select(r=>r.Episode));
        if(gaps.Count==0)return recent;
        try{
            var history=await LookupEpisodes(sub,0,true);
            if(quit||IsDisposed||revision!=pauseRevision)return recent;
            gaps.IntersectWith(FollowGaps(sub));
            var repairs=history.Rows.Where(r=>gaps.Contains(r.Episode)&&Usable(r));
            return recent with{Rows=[..recent.Rows,..MergeReleases(repairs)],
                Error=history.Error};
        }catch(Exception ex)when(ex is not OutOfMemoryException){
            return recent with{Error=Sync.Explain(ex)};
        }
    }
    // UI context only. Keep at most three active reads and six slots including
    // completed replies. No producer survives disposal of the async iterator.
    static async IAsyncEnumerable<(DirectSubscription Sub,SearchResult? Result)> OrderedReads(
        DirectSubscription[] items,Func<DirectSubscription,Task<SearchResult>> read,Func<bool> stop,bool automatic,Action<DirectSubscription>? report=null,
        Func<DirectSubscription>? writerHead=null){
        var window=new List<(DirectSubscription Sub,Task<SearchResult> Task)>(6);
        int next=0;
        foreach(var item in items){
            if(stop())yield break;
            report?.Invoke(item);
            while(true){
                if(stop())yield break;
                var active=window.Select(x=>x.Task).Where(t=>!t.IsCompleted).ToList();
                while(next<items.Length&&window.Count<6&&active.Count<3){
                    var candidate=items[next];
                    // Unconfirmed baselines need the serial writer. Drain before
                    // this barrier instead of competing with its initial lookup.
                    if(automatic&&candidate.Baseline<0)break;
                    if(stop())yield break;
                    var task=read(candidate);
                    next++;
                    window.Add((candidate,task));
                    if(!task.IsCompleted)active.Add(task);
                }
                if(window.Count==0){
                    next++;
                    yield return (item,null);
                    break;
                }
                // A broadcast may start first but belong later in the write order.
                // Let the next writer through as soon as its own read finishes.
                var wanted=writerHead?.Invoke();
                int index=window.FindIndex(x=>x.Sub==wanted);
                if(index>0&&!window[index].Task.IsCompleted&&!window[0].Task.IsCompleted){
                    await Task.WhenAny(active);
                    continue;
                }
                if(index<0||!window[index].Task.IsCompleted)index=0;
                if(window[index].Task.IsCompleted||window.Count==6||next==items.Length||
                    (automatic&&items[next].Baseline<0)){
                    var pending=window[index];
                    window.RemoveAt(index);
                    var result=await pending.Task;
                    if(stop())yield break;
                    yield return (pending.Sub,result);
                    break;
                }
                await Task.WhenAny(active);
            }
        }
    }
    // Date-only broadcasts use the local calendar, just like the episode catalogue.
    // Never extrapolate episode numbers from a premiere, a release title or a torrent.
    DirectSubscription[] OrderChecks(IEnumerable<DirectSubscription> due,string? playing,DateTime utc,TimeZoneInfo zone){
        var local=TimeZoneInfo.ConvertTimeFromUtc(utc,zone);
        int Rank(DirectSubscription s){
            if(s.Id==playing)return -1;
            if(s.Baseline<0||state.Blocked.Contains(s.Id))return int.MaxValue;
            var targets=BangumiInfo.Scheduled(s.Title,utc,zone);
            if(targets.Length==0)return int.MaxValue;
            if(prefs.LatestOnly.Contains(s.Id))targets=[targets.Max()];
            if(!targets.Any(ep=>(ep>s.Baseline||ep==s.Baseline&&s.IncludeCurrent||s.RestoreEpisodes.ContainsKey(ep))&&
                !s.Dismissed.Contains(ep)&&!SyncReserved(s.Id,ep)&&!state.DirectAddIntents.ContainsKey(s.Id+"-"+ep)))return int.MaxValue;
            // A stale or ambiguous clock cannot override an exact day.
            if(s.Day!=Weekday(local)||s.Season!=Quarter(local)||s.Updated.Length>32)return 1440;
            var match=Regex.Match(s.Updated,@"\A(?:([0-9]{1,2}/[0-9]{1,2}) )?([01]?[0-9]|2[0-3]):([0-5][0-9])\z");
            if(!match.Success)return 1440;
            if(match.Groups[1].Success&&(!DateTime.TryParseExact(local.Year+"/"+match.Groups[1].Value,"yyyy/M/d",
                System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out var start)||
                start>local||start.DayOfWeek!=local.DayOfWeek))return 1440;
            return int.Parse(match.Groups[2].Value)*60+int.Parse(match.Groups[3].Value);
        }
        return due.OrderBy(Rank).ToArray();
    }
    internal Func<DateTime> ScheduleUtc=()=>DateTime.UtcNow;
    // Only the read window uses schedule order. Drain results in the original
    // writer order, including playback preference and first-follow barriers.
    async IAsyncEnumerable<(DirectSubscription Sub,SearchResult? Result)> CheckReads(
        DirectSubscription[] items,Func<DirectSubscription,Task<SearchResult>> read,Func<bool> stop,
        bool automatic,string? playing,Action<DirectSubscription>? report=null){
        var zone=TimeZoneInfo.Local;
        var utc=ScheduleUtc();
        var ready=new Dictionary<DirectSubscription,SearchResult?>();
        for(int start=0;start<items.Length;){
            int end=start+1;
            if(!automatic||items[start].Baseline>=0)
                while(end<items.Length&&(!automatic||items[end].Baseline>=0))end++;
            var checks=OrderChecks(items[start..end],playing,utc,zone);
            if(stop())yield break;
            report?.Invoke(items[start]);
            await foreach(var (sub,result) in OrderedReads(checks,read,stop,automatic,writerHead:()=>items[start])){
                ready.Add(sub,result);
                while(start<end&&ready.Remove(items[start],out var next)){
                    if(stop())yield break;
                    yield return (items[start++],next);
                    if(stop())yield break;
                    if(start<end)report?.Invoke(items[start]);
                }
            }
            if(start<end||stop())yield break;
        }
    }
    async Task SyncDirect(){
        if(PausedQueue||switchRunning||directWorking||directPlanning||busy||working)return;
        if(DirectStore.All.Count==0)return;
        int revision=pauseRevision;
        bool Interrupted()=>IsDisposed||quit||PausedQueue||revision!=pauseRevision;
        directWorking=true;
        try{
            var now=DateTime.UtcNow;
            var due=DirectStore.NewestFirst().Where(s=>
                (initialFollowCheck&&s.Baseline>=0&&!Paused)||
                now-s.LastAttemptUtc>=(s.Baseline<0?TimeSpan.FromSeconds(20):
                    s.LastError.Length>0?TimeSpan.FromMinutes(2):TimeSpan.FromMinutes(15))).ToArray();
            initialFollowCheck=false;
            if(due.Length==0)return;
            checkingSubscriptions=true;directFailed=false;Stats();
            var beforeSync=state.Jobs.Keys.ToHashSet();
            var addedHeads=new List<string>();
            var upgrades=new List<(DirectSubscription,List<DirectRelease>)>();
            // Overlap at most three independent reads, commit in follow order.
            // Baseline initialization and all queue mutations stay serialized.
            async Task<SearchResult> ReadDue(DirectSubscription entry){
                // Refresh aliases beyond the newest known release, without moving
                // the original follow boundary past any missed episodes.
                if(DirectStore.All.GetValueOrDefault(entry.Id)!=entry)return new([],"");
                int known=state.Jobs.Values.Where(j=>IdOf(j.Key)==entry.Id&&j.Episode>entry.Baseline)
                    .Select(j=>j.Episode).DefaultIfEmpty(entry.Baseline).Max();
                // The normal rolling query only sees recent rows; when episode 1
                // is missing, use the existing backfill lookup so its older
                // release can be offered to the automatic sync at all.
                bool first=entry.Id==FirstEpisodeRepairSubscription&&!prefs.LatestOnly.Contains(entry.Id)&&
                    NeedsFirstEpisode(entry,ep=>state.Jobs.ContainsKey(entry.Id+"-"+ep));
                try{return first?await LookupEpisodes(entry,0,true):await ReadFollow(entry,known);}
                catch(Exception e)when(e is not OutOfMemoryException){return new([],Sync.Explain(e));}
            }
            var playing=Watching();
            var ordered=due.OrderByDescending(s=>s.Id==playing).ToArray();
            await foreach(var (sub,reply) in CheckReads(ordered,ReadDue,Interrupted,true,playing)){
                    if(Interrupted())return;
                    if(DirectStore.All.GetValueOrDefault(sub.Id)!=sub)continue;
                    SearchResult? prepared=reply;
                    if(sub.Baseline<0){await EstablishDirectBaseline(sub,r=>prepared=r);if(Interrupted())return;if(sub.Baseline<=0||DirectStore.All.GetValueOrDefault(sub.Id)!=sub)continue;}
                    sub.LastAttemptUtc=DateTime.UtcNow;
                    try{
                        var (rows,error)=prepared??await ReadDue(sub);
                        if(Interrupted())return;
                        if(DirectStore.All.GetValueOrDefault(sub.Id)!=sub)continue;
                        if(state.DirectAddIntents.Values.Any(i=>i.SubscriptionId==sub.Id)){
                            await ConnectForQueue();
                            var beforeRecovery=state.Jobs.Keys.ToHashSet();
                            await ReconcileDirectAdds(sub,()=>Interrupted()||DirectStore.All.GetValueOrDefault(sub.Id)!=sub);
                            if(Interrupted())return;
                            var recovered=state.Jobs.Keys.Where(k=>!beforeRecovery.Contains(k)).ToArray();
                            if(recovered.Length>0){
                                foreach(var key in recovered)addedHeads.Add(key);
                                int latest=Math.Max(recovered.Max(k=>state.Jobs[k].Episode),rows.Count>0?rows.Max(r=>r.Episode):0);
                                ScheduleExtras(sub.Id,latest);state.Save();Render();
                            }
                        }
                        if(rows.Count==0&&error.Length>0){sub.LastError=error;Sync.Note($"追番检查 · {sub.Title} · {error}，2 分钟后重试");continue;}
                        // A partial reply (e.g. Mikan unavailable, NYAA only has the
                        // previous episode) must not be treated as a clean "up to date".
                        // Keep the error so the next check happens in two minutes, not
                        // fifteen, without replaying any download.
                        if(error.Length>0){
                            sub.LastError=error;
                            Sync.Note($"追番检查 · {sub.Title} · {error}，2 分钟后重试");
                        }else sub.LastError="";
                        var chosen=FollowChoices(sub,rows);
                        // Targeted first-episode repair for the opted-in show
                        // that was followed after episode 1 had already aired.
                        // The other episodes keep their original sync boundary.
                        bool repairFirst=sub.Id==FirstEpisodeRepairSubscription&&!prefs.LatestOnly.Contains(sub.Id);
                        if(repairFirst&&state.Jobs.ContainsKey(sub.Id+"-1"))sub.Dismissed.Add(1);
                        var first=FirstEpisodeChoice(rows,sub,BestDirectRelease,
                            ep=>state.Jobs.ContainsKey(sub.Id+"-"+ep),repairFirst);
                        if(first!=null&&!sub.Dismissed.Contains(1)&&(first.Source!="NYAA"||first.Seeders>0)&&!SyncReserved(sub.Id,1)&&chosen.All(r=>r.Episode!=1))chosen.Add(first);
                        bool added=false;
                        if(chosen.Count>0&&!state.DownloadsPaused&&!state.Blocked.Contains(sub.Id)){
                            await ConnectForQueue();
                            if(Interrupted())return;
                            int before=state.Jobs.Count;
                            await AddDirectReleases(sub,SyncOrder(chosen,rows),JobOrigin.AutoFollow,alternatives:rows,reconciled:true);
                            // A successful add must not erase a partial-source error:
                            // it is the 2-minute retry signal for episodes the failed
                            // source did not return in this same check.
                            if(error.Length>0&&sub.LastError.Length==0&&DirectStore.All.GetValueOrDefault(sub.Id)==sub)sub.LastError=error;
                            if(state.Jobs.Count>before)addedHeads.Add(sub.Id+"-"+chosen.Max(r=>r.Episode));
                            added=state.Jobs.Count>before;
                            // Explicit removal separately records a request to restore this episode.
                            if(repairFirst&&state.Jobs.ContainsKey(sub.Id+"-1"))sub.Dismissed.Add(1);
                        }
                        upgrades.Add((sub,rows));
                        if(added){ScheduleExtras(sub.Id,rows.Max(r=>r.Episode));state.Save();Render();}
                    }catch(Exception ex){
                        sub.LastError=Sync.Explain(ex);
                        Sync.Note($"追番检查 · {sub.Title} · {sub.LastError}，2 分钟后重试");
                    }
            }
            DirectStore.Save();
            if(Interrupted())return;
            await PrioritizeSync(addedHeads);
            await UpgradeHistory(upgrades,revision);
            NotifyFollow(beforeSync);
        }catch(Exception ex){directFailed=true;Sync.Note("直接订阅 · "+Sync.Explain(ex));}
        finally{
            directWorking=false;
            if(checkingSubscriptions){nextView=DateTime.MinValue;checkingSubscriptions=false;if(!quit&&!IsDisposed)Stats();}
        }
    }
    async Task RefreshAll(){
        if(BlockedByPause())return;
        if(working||busy||directPlanning||switchRunning||directWorking&&!checkingSubscriptions){
            status.Text="正在处理其他任务，请稍后重试";return;
        }
        int revision=pauseRevision;
        if(Linked)await Run(false);
        if(PausedQueue||revision!=pauseRevision)return;
        if(DirectStore.All.Count==0){
            if(!Linked&&!HasDownloadWork())status.Text="先在新番表点击封面追番";
            return;
        }
        await DownloadDirectAvailable(DirectStore.NewestFirst().Select(s=>s.Id).ToArray(),false,skipRemoved:true);
    }
    static bool SameDirectAddFolder(string left,string right)=>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(left)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)),StringComparison.OrdinalIgnoreCase);
    void FinishDirectAdd(DirectSubscription sub,DirectAddIntent intent){
        var r=intent.Release;
        state.Groups[intent.SubscriptionId+"#direct"]=new Series(intent.SubscriptionId,"direct",intent.Title);
        state.Jobs[intent.Key]=new Job(intent.Key,intent.Title,r.Episode,r.Title,r.Hash,intent.Folder,DateOnly.FromDateTime(DateTime.Today),false,"",r.Size,intent.Origin,MatchChinese:r.Sidecar){ReleaseSource=r.Source};
        state.DirectAddIntents.Remove(intent.Key);
        try{state.Save();}
        catch{
            state.Jobs.Remove(intent.Key);
            state.DirectAddIntents[intent.Key]=intent;
            throw;
        }
        // Keep a batch failure visible until every pending intent of this show
        // has been reconciled. A later successful episode must not hide an
        // earlier one whose qB outcome is still uncertain.
        if(!state.DirectAddIntents.Values.Any(i=>i.SubscriptionId==sub.Id))sub.LastError="";
        sub.RestoreEpisodes.Remove(r.Episode);
        sub.ExternalDetached.Remove(r.Episode);
        if(r.Episode>sub.Baseline)sub.Dismissed.Remove(r.Episode);
        YucFeed.RegisterDirect(sub.Id,sub.Title,sub.Day);_=EnsureDirectCover(sub);
        Sync.Note($"直接订阅新增 · {sub.Title} 第 {r.Episode} 集 · {r.Title}");
    }
    async Task SendDirectAdd(DirectAddIntent intent,byte[]? seed,bool queuePaused){
        var r=intent.Release;
        if(seed==null){
            await client.AddMagnet(CatalogMagnet(r),intent.Folder,r.Hash,queuePaused);
            return;
        }
        if(EpisodeFiles(r,TorrentGuard.Inspect(seed,r.Hash,selective:true).Files) is {} selected){
            await client.AddSelection(seed,intent.Folder,r.Hash,selected);
            if(intent.StartAfterAdd&&!PausedQueue)await client.Start(r.Hash);
        }else await client.Add(seed,intent.Folder,r.Hash,stopped:queuePaused);
    }
    async Task<bool> ReconcileDirectAdd(DirectSubscription sub,DirectAddIntent intent,Func<bool> interrupted){
        await directSubmission.WaitAsync();
        try{
            if(interrupted())return false;
            if(state.DirectAddIntents.GetValueOrDefault(intent.Key)!=intent)return false;
            if(state.Jobs.TryGetValue(intent.Key,out var existing)){
                if(!existing.Hash.Equals(intent.Release.Hash,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("该集已有其他任务，保留待核对记录");
                state.DirectAddIntents.Remove(intent.Key);state.Save();return true;
            }
            var live=await client.List();
            if(interrupted())return false;
            var task=live.FirstOrDefault(t=>t.hash.Equals(intent.Release.Hash,StringComparison.OrdinalIgnoreCase));
            if(task!=null){
                if(!SameDirectAddFolder(task.save_path,intent.Folder))
                    throw new InvalidDataException("同 hash 任务目录不一致，保留待核对记录");
                if(state.Jobs.Values.Any(j=>j.Key!=intent.Key&&j.Hash.Equals(intent.Release.Hash,StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("同 hash 已属于其他剧集，保留待核对记录");
                if(intent.StartAfterAdd&&!PausedQueue)await client.Start(intent.Release.Hash);
                FinishDirectAdd(sub,intent);return true;
            }
            if(PausedQueue||state.Blocked.Contains(sub.Id))return false;
            bool queuePaused=PausedQueue;
            byte[]? seed=null;
            if(intent.SeedBacked){
                string path=Downloader.Cache(intent.Release.Hash);
                if(!File.Exists(path))throw new IOException("待重试种子缓存不存在");
                seed=await File.ReadAllBytesAsync(path);
            }
            var selected=seed==null?null:EpisodeFiles(intent.Release,TorrentGuard.Inspect(seed,intent.Release.Hash,selective:true).Files);
            intent=intent with{QueuePaused=queuePaused,StartAfterAdd=selected!=null&&!queuePaused};
            state.DirectAddIntents[intent.Key]=intent;state.Save();
            if(interrupted())return false;
            await SendDirectAdd(intent,seed,queuePaused);
            FinishDirectAdd(sub,intent);return true;
        }catch(Exception ex)when(ex is HttpRequestException or TaskCanceledException or IOException or InvalidDataException or ArgumentException or InvalidOperationException){
            sub.LastError=Sync.Explain(ex);
            Sync.Note($"直接订阅待核对 · {sub.Title} 第 {intent.Release.Episode} 集 · {sub.LastError}");
            return false;
        }finally{directSubmission.Release();}
    }
    async Task ReconcileDirectAdds(DirectSubscription sub,Func<bool> interrupted){
        foreach(var intent in state.DirectAddIntents.Values.Where(i=>i.SubscriptionId==sub.Id).ToArray()){
            if(interrupted())break;
            await ReconcileDirectAdd(sub,intent,interrupted);
        }
    }
    async Task AddDirectReleases(DirectSubscription sub,IEnumerable<DirectRelease> chosen,JobOrigin origin,bool detached=false,bool userInitiated=false,List<DirectRelease>? alternatives=null,bool reconciled=false,Action? lookupUnavailable=null,Func<bool>? cancelled=null){
        var folder=Path.Combine(Host.Root,Feed.FolderName(sub.Title));
        bool manual=userInitiated||origin==JobOrigin.DirectSelection;
        int revision=pauseRevision;
        bool Interrupted()=>cancelled?.Invoke()==true||PausedQueue||working||revision!=pauseRevision||!detached&&DirectStore.All.GetValueOrDefault(sub.Id)!=sub;
        async Task<SeedBatch.Result> ReadSeed(DirectRelease release){
            if(release.Source!="NYAA")return new(null,null);
            try{
                using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(9));
                byte[] metadata=await DirectHttp.GetByteArrayAsync(release.TorrentUrl,timeout.Token).ConfigureAwait(false);
                var details=TorrentGuard.Inspect(metadata,release.Hash,selective:true);
                EpisodeFiles(release,details.Files);
                return new(metadata,null);
            }catch(Exception error){return new(null,error);}
        }
        if(Interrupted())return;
        if(!reconciled&&state.DirectAddIntents.Values.Any(i=>i.SubscriptionId==sub.Id))
            await ReconcileDirectAdds(sub,Interrupted);
        if(Interrupted())return;
        // A pending intent owns this episode until qB confirms or rejects its
        // original hash; never prefetch or add a replacement hash for it.
        var missing=chosen.Where(r=>!state.Jobs.ContainsKey(sub.Id+"-"+r.Episode)&&
            !state.DirectAddIntents.ContainsKey(sub.Id+"-"+r.Episode)).ToArray();
        foreach(var (chosenRow,read) in SeedBatch.Prefetch(missing,ReadSeed,Interrupted)){
            var r=chosenRow;
            if(Interrupted())return;
            string key=sub.Id+"-"+r.Episode;if(state.Jobs.ContainsKey(key))continue;
            try{
                Directory.CreateDirectory(folder);
                byte[]? seed=null;
                if(r.Source=="NYAA"){
                    // Only retry before qB has seen a mutation. An ambiguous Add
                    // must never cause a second hash for a single episode.
                    var attempt=await read;
                    if(attempt.Error!=null&&alternatives!=null&&!Interrupted()){
                        var fallback=SeedFallback(r,alternatives,h=>DirectSwitchPolicy.Used(state,tasks.Values,h));
                        if(fallback!=null){
                            var other=await ReadSeed(fallback);
                            if(other.Data!=null){
                                Sync.Note($"种子读取失败 · {sub.Title} 第 {r.Episode} 集 · 改用已核验的同集种子");
                                attempt=other;r=fallback;
                            }
                        }
                    }
                    if(lookupUnavailable!=null&&TemporaryLookupFailure(attempt.Error)){
                        lookupUnavailable();return;
                    }
                    seed=attempt.Require();
                }
                if(Interrupted())return;
                await directSubmission.WaitAsync();
                try{
                    if(Interrupted())return;
                    if(state.Jobs.ContainsKey(key)||state.Jobs.Values.Any(j=>j.Hash.Equals(r.Hash,StringComparison.OrdinalIgnoreCase)))continue;
                    if(state.DirectAddIntents.ContainsKey(key))continue;
                    bool queuePaused=PausedQueue;
                    var selected=seed==null?null:EpisodeFiles(r,TorrentGuard.Inspect(seed,r.Hash,selective:true).Files);
                    var intent=new DirectAddIntent(key,sub.Id,sub.Title,r,folder,origin,manual,false,
                        queuePaused,seed!=null,selected!=null&&!queuePaused);
                    state.DirectAddIntents[key]=intent;
                    state.Save();
                    if(seed==null)await client.AddMagnet(CatalogMagnet(r),folder,r.Hash,queuePaused);
                    else if(selected!=null){
                        await client.AddSelection(seed,folder,r.Hash,selected);
                        if(intent.StartAfterAdd&&!PausedQueue)await client.Start(r.Hash);
                    }else await client.Add(seed,folder,r.Hash,stopped:queuePaused);
                    FinishDirectAdd(sub,intent);
                }finally{directSubmission.Release();}
            }catch(Exception ex)when(ex is HttpRequestException or TaskCanceledException or IOException or InvalidDataException or ArgumentException){sub.LastError=Sync.Explain(ex);Sync.Note($"直接订阅添加待核对 · {sub.Title} 第 {r.Episode} 集 · {sub.LastError}");}
        }
    }
    static bool IsDirectSubscribed(Airing a)=>DirectStore.All.Values.Any(s=>TitleMatch.Key(s.Title)==TitleMatch.Key(a.Name));
}
