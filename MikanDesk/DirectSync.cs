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
    // Explicit episode selection must not enqueue an extra episode behind the picker.
    public bool IncludeCurrent {get;set;}=true;
    public int Baseline {get;set;}=-1;
    // Number of consecutive clean-but-empty index replies before accepting a
    // genuinely unreleased show as baseline 0. A transient empty response must
    // not silently turn old episodes into "new" episodes.
    // Manual plans can still request an episode removed from automatic follow.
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
    static Dictionary<string,DirectSubscription> Load(){
        if(!File.Exists(FileName)&&!File.Exists(Backup))return new();
        try{return ReadFile(FileName);}
        catch(Exception ex)when(ex is IOException or JsonException or InvalidDataException or UnauthorizedAccessException){
            if(!File.Exists(Backup))throw new InvalidDataException("direct-subs.json 损坏且无可用备份",ex);
            var result=ReadFile(Backup);recovered=true;return result;
        }
    }
    static Dictionary<string,DirectSubscription> ReadFile(string path){
        var data=JsonSerializer.Deserialize<Dictionary<string,DirectSubscription>>(File.ReadAllBytes(path))??throw new InvalidDataException();
        if(data.Any(x=>x.Value==null||x.Value.Id!=x.Key||string.IsNullOrWhiteSpace(x.Value.Title)))throw new InvalidDataException();
        foreach(var sub in data.Values)sub.Dismissed??=new();
        return data;
    }
    internal static DirectSubscription[] NewestFirst()=>All.Values.Reverse().OrderByDescending(s=>s.FollowedUtc).ToArray();
    internal static void Save(){
        string tmp=FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var fs=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){JsonSerializer.Serialize(fs,All);fs.Flush(true);}
            if(File.Exists(FileName))File.Replace(tmp,FileName,recovered?FileName+".corrupt":Backup);
            else File.Move(tmp,FileName);
            recovered=false;
        }
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}
record DirectRelease(string Source,string Title,string Hash,string TorrentUrl,string Magnet,int Episode,int Score,long Size,int Seeders=0,
    bool Sidecar=false,bool CrossVersion=false,string? ExtraLabel=null);

partial class Desk {
    static readonly HttpClient DirectHttp=CreateDirectHttp();
    static readonly PublicRssCache PublicFeeds=new(async url=>{
        using var budget=new CancellationTokenSource(TimeSpan.FromSeconds(12));
        return await DirectHttp.GetByteArrayAsync(url,budget.Token).ConfigureAwait(false);
    },()=>Environment.TickCount64);

    bool directWorking;
    readonly SemaphoreSlim directSubmission=new(1,1);
    static HttpClient CreateDirectHttp(){
        var handler=new SocketsHttpHandler{AllowAutoRedirect=true,UseCookies=false,UseProxy=true,
            AutomaticDecompression=System.Net.DecompressionMethods.All,ConnectTimeout=TimeSpan.FromSeconds(5),
            PooledConnectionIdleTimeout=TimeSpan.FromMinutes(2)};
        var client=new HttpClient(new SiteGate(handler)){Timeout=TimeSpan.FromSeconds(30),MaxResponseContentBufferSize=4<<20};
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
    static Task<List<DirectRelease>> NyaaReleases(AliasIndex index,string query,CancellationToken token)=>NyaaReleases(index,query,token,false);
    static async Task<List<DirectRelease>> NyaaReleases(AliasIndex index,string query,CancellationToken token,bool extrasOnly){
        string url="https://nyaa.si/?page=rss&q="+Uri.EscapeDataString(query)+"&c=1_0&f=0";
        byte[] data=await PublicFeeds.Get(url,token).ConfigureAwait(false);
        return ParseNyaa(index,data,extrasOnly:extrasOnly);
    }
    internal static List<DirectRelease> ParseNyaa(AliasIndex index,byte[] data,string[]? foreignNames=null,bool extrasOnly=false){
        using var stream=new MemoryStream(data);using var reader=XmlReader.Create(stream,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4*1024*1024});
        var doc=XDocument.Load(reader);var result=new List<DirectRelease>();
        foreach(var item in doc.Descendants("item")){
            string title=item.Element("title")?.Value??"";
            var extra=ExtraTag(index,title);
            if(extrasOnly!=(extra!=null))continue;
            var a=extra!=null?(episode:1,score:extra.Value.Score):index.Analyze(EpisodeTitle(title));
            if(foreignNames!=null){
                if(a.episode>0)continue;
                a=(ForeignEpisode(title,foreignNames),0);
            }
            if(a.episode<=0)continue;
            string hash=item.Elements().FirstOrDefault(e=>e.Name.LocalName=="infoHash")?.Value.Trim().ToLowerInvariant()??"";
            if(!Regex.IsMatch(hash,@"\A[0-9a-f]{40}\z"))continue;
            string link=item.Element("link")?.Value??"";
            if(!Uri.TryCreate(link,UriKind.Absolute,out var u)||u.Scheme!="https"||!u.IsDefaultPort||u.Host!="nyaa.si"||!u.AbsolutePath.StartsWith("/download/",StringComparison.Ordinal))continue;
            long size=ParseSize(item.Elements().FirstOrDefault(e=>e.Name.LocalName=="size")?.Value??"");
            int.TryParse(item.Elements().FirstOrDefault(e=>e.Name.LocalName=="seeders")?.Value,out int seeders);
            result.Add(new("NYAA",title,hash,u.ToString(),"",extrasOnly?0:a.episode,a.score,size,seeders,ExtraLabel:extra?.Label));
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
            var a=index.Analyze(title);if(a.episode<=0)continue;
            var size=Regex.Match(block,@"</a>\s*</td>\s*<td[^>]*align=""center""[^>]*>([^<]*?(?:KB|MB|GB|TB|B))\s*</td>",RegexOptions.IgnoreCase);
            result.Add(new("动漫花园",title,hash,"",magnet,a.episode,a.score,ParseSize(size.Groups[1].Value)));
        }
        return result;
    }
    internal Func<DirectSubscription,int,bool,Task<SearchResult>> LookupEpisodes=
        (sub,after,backfill)=>FetchDirect(sub,CancellationToken.None,after,backfill);
    async Task EstablishDirectBaseline(DirectSubscription sub,Action<SearchResult>? onFound=null){
        sub.LastAttemptUtc=DateTime.UtcNow;
        try{
            var result=await LookupEpisodes(sub,0,false);
            var (rows,error)=result;
            if(DirectStore.All.GetValueOrDefault(sub.Id)!=sub)return;
            if(rows.Count==0&&error.Length>0){sub.LastError=error;DirectStore.Save();return;}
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
        DirectStore.Save();
        if(!IsDisposed){Render();if(library)UpdateShelf();}
    }
    async Task EnsureDirectCover(DirectSubscription sub){
        if(sub.Cover.Length==0)return;
        using var cover=await Covers.Load(sub.Id,sub.Cover);
    }
    bool checkingSubscriptions;
    bool initialFollowCheck=true;
    async Task SyncDirect(){
        if(switchRunning||directWorking||directPlanning||busy||working)return;
        if(DirectStore.All.Count==0)return;
        directWorking=true;
        try{
            var now=DateTime.UtcNow;
            var due=DirectStore.NewestFirst().Where(s=>
                (initialFollowCheck&&s.Baseline>=0&&!Paused)||
                now-s.LastAttemptUtc>=(s.Baseline<0?TimeSpan.FromSeconds(20):
                    s.LastError.Length>0?TimeSpan.FromMinutes(2):TimeSpan.FromMinutes(15))).ToArray();
            initialFollowCheck=false;
            if(due.Length==0)return;
            checkingSubscriptions=true;UpdateDownloadControls();
            var addedHeads=new List<string>();
            var upgrades=new List<(DirectSubscription,DirectRelease)>();
            // Overlap at most three independent reads, commit in follow order.
            // Baseline initialization and all queue mutations stay serialized.
            async Task<SearchResult> ReadDue(DirectSubscription entry){
                // Refresh aliases beyond the newest known release, without moving
                // the original follow boundary past any missed episodes.
                int known=state.Jobs.Values.Where(j=>IdOf(j.Key)==entry.Id&&j.Episode>entry.Baseline)
                    .Select(j=>j.Episode).DefaultIfEmpty(entry.Baseline).Max();
                try{return await LookupEpisodes(entry,known,false);}
                catch(Exception e)when(e is not OutOfMemoryException){return new([],Sync.Explain(e));}
            }
            foreach(var batch in due.Chunk(3)){
                var lookups=batch.Where(x=>x.Baseline>=0).ToDictionary(x=>x,ReadDue);
                foreach(var sub in batch){
                    if(IsDisposed||quit)return;
                    if(DirectStore.All.GetValueOrDefault(sub.Id)!=sub)continue;
                    SearchResult? prepared=null;
                    if(sub.Baseline<0){await EstablishDirectBaseline(sub,r=>prepared=r);if(sub.Baseline<=0||DirectStore.All.GetValueOrDefault(sub.Id)!=sub)continue;}
                    sub.LastAttemptUtc=DateTime.UtcNow;
                    try{
                        var (rows,error)=prepared??await (lookups.GetValueOrDefault(sub)??ReadDue(sub));
                        if(IsDisposed||quit)return;
                        if(DirectStore.All.GetValueOrDefault(sub.Id)!=sub)continue;
                        if(rows.Count==0&&error.Length>0){sub.LastError=error;Sync.Note($"追番检查 · {sub.Title} · {error}，2 分钟后重试");continue;}
                        sub.LastError=error.Contains("超时",StringComparison.Ordinal)?error:"";
                        var chosen=ChooseEpisodes(rows,BestDirectRelease,sub.Baseline,prefs.LatestOnly.Contains(sub.Id));
                        // Never walk backwards if the index is partial or the latest episode was removed.
                        if(chosen.Count==0&&sub.IncludeCurrent&&sub.Baseline>0&&
                            !state.Jobs.Values.Any(j=>IdOf(j.Key)==sub.Id&&j.Episode>=sub.Baseline))
                            chosen=ManualChoices(sub,rows,BestDirectRelease,true,true,ep=>state.Jobs.ContainsKey(sub.Id+"-"+ep));
                        chosen.RemoveAll(r=>sub.Dismissed.Contains(r.Episode)||state.Jobs.ContainsKey(sub.Id+"-"+r.Episode));
                        bool added=false;
                        if(chosen.Count>0&&!state.DownloadsPaused&&!state.Blocked.Contains(sub.Id)){
                            await ConnectForQueue();
                            int before=state.Jobs.Count;
                            await AddDirectReleases(sub,chosen.OrderByDescending(r=>r.Episode),JobOrigin.AutoFollow,alternatives:rows);
                            if(state.Jobs.Count>before)addedHeads.Add(sub.Id+"-"+chosen.Max(r=>r.Episode));
                            added=state.Jobs.Count>before;
                        }
                        else if(chosen.Count==0&&!DirectPlanStore.Data.Active)ConsiderBilingual(sub,rows,upgrades);
                        if(added){ScheduleExtras(sub.Id,rows.Max(r=>r.Episode));state.Save();Render();}
                    }catch(Exception ex){
                        sub.LastError=Sync.Explain(ex);
                        Sync.Note($"追番检查 · {sub.Title} · {sub.LastError}，2 分钟后重试");
                    }
                }
            }
            DirectStore.Save();
            await PrioritizeSync(addedHeads);
            await StageBilingual(upgrades);
        }catch(Exception ex){Sync.Note("直接订阅 · "+Sync.Explain(ex));}
        finally{
            directWorking=false;
            if(checkingSubscriptions){nextView=DateTime.MinValue;checkingSubscriptions=false;UpdateDownloadControls();}
        }
    }
    async Task RefreshAll(){
        if(working||busy||directPlanning||switchRunning||directWorking&&!checkingSubscriptions){
            status.Text="正在处理其他任务，请稍后重试";return;
        }
        // Only an explicit sync may release a global pause. Reuse the saved resume set
        // so individually stopped episodes stay stopped, including on a repeat sync.
        if(Paused&&(DirectStore.All.Count>0||Linked||HasDownloadWork())){
            await ToggleDownloads(resumeOnly:true);
            if(Paused||IsDisposed||quit)return;
        }
        if(Linked)await Run(false);
        if(DirectStore.All.Count==0){
            if(!Linked&&!HasDownloadWork())status.Text="先在新番表点击封面追番";
            return;
        }
        await DownloadDirectAvailable(DirectStore.NewestFirst().Select(s=>s.Id).ToArray(),false,skipRemoved:true);
    }
    async Task AddDirectReleases(DirectSubscription sub,IEnumerable<DirectRelease> chosen,JobOrigin origin,bool detached=false,bool userInitiated=false,List<DirectRelease>? alternatives=null){
        var folder=Path.Combine(Host.Root,Feed.FolderName(sub.Title));
        var series=new Series(sub.Id,"direct",sub.Title);
        bool manual=userInitiated||origin==JobOrigin.DirectSelection;
        bool pausedAtRequest=Paused;
        bool Interrupted()=>working||Paused&&(!manual||!pausedAtRequest)||!detached&&DirectStore.All.GetValueOrDefault(sub.Id)!=sub;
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
        var missing=chosen.Where(r=>!state.Jobs.ContainsKey(sub.Id+"-"+r.Episode)).ToArray();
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
                    seed=attempt.Require();
                }
                if(Interrupted())return;
                await directSubmission.WaitAsync();
                try{
                    if(Interrupted())return;
                    if(state.Jobs.ContainsKey(key)||state.Jobs.Values.Any(j=>j.Hash.Equals(r.Hash,StringComparison.OrdinalIgnoreCase)))continue;
                    bool queuePaused=PausedQueue;
                    if(seed==null)await client.AddMagnet(CatalogMagnet(r),folder,r.Hash,queuePaused);
                    else if(EpisodeFiles(r,TorrentGuard.Inspect(seed,r.Hash,selective:true).Files) is {} selected){
                        await client.AddSelection(seed,folder,r.Hash,selected);
                        if(!queuePaused&&!PausedQueue)await client.Start(r.Hash);
                    }else await client.Add(seed,folder,r.Hash,stopped:queuePaused);
                    if(manual&&Paused){
                        if(queuePaused)prefs.Resume.Add(r.Hash);
                        else{state.DownloadsPaused=false;prefs.Resume.Clear();}
                        prefs.Save();
                    }
                    state.Groups[sub.Id+"#direct"]=series;
                    state.Jobs[key]=new Job(key,sub.Title,r.Episode,r.Title,r.Hash,folder,DateOnly.FromDateTime(DateTime.Today),false,"",r.Size,origin,MatchChinese:r.Sidecar);
                    state.Save();
                }finally{directSubmission.Release();}
                YucFeed.RegisterDirect(sub.Id,sub.Title,sub.Day);_=EnsureDirectCover(sub);
                Sync.Note($"直接订阅新增 · {sub.Title} 第 {r.Episode} 集 · {r.Title}");
            }catch(Exception ex)when(ex is HttpRequestException or TaskCanceledException or IOException or InvalidDataException or ArgumentException){sub.LastError=Sync.Explain(ex);Sync.Note($"直接订阅添加失败 · {sub.Title} 第 {r.Episode} 集 · {sub.LastError}");}
        }
    }
    static bool IsDirectSubscribed(Airing a)=>DirectStore.All.Values.Any(s=>TitleMatch.Key(s.Title)==TitleMatch.Key(a.Name));
}
