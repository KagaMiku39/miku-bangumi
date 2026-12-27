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
    // Display-only schedule hint captured from the calendar (e.g. "10/6 20:55").
    // It is not a real publish timestamp and must never drive download/priority.
    public string Updated {get;set;}="";
    // Explicit episode selection must not enqueue an extra episode behind the picker.
    public bool IncludeCurrent {get;set;}=true;
    public int Baseline {get;set;}=-1;
    // A partial index response must not move the most recent known episode
    // backwards. This is separate from the user's original follow boundary.
    public int LastSeenEpisode {get;set;}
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
    static void EnsureBackup(){
        if(File.Exists(Backup))return;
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
        foreach(var sub in data.Values)sub.Dismissed??=new();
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
        if(doc.Root?.Name!="rss")throw new InvalidDataException("未收到有效的 RSS");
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
        DirectStore.Save();
        if(!IsDisposed){Render();if(library)UpdateShelf();}
    }
    async Task EnsureDirectCover(DirectSubscription sub){
        if(sub.Cover.Length==0)return;
        using var cover=await Covers.Load(sub.Id,sub.Cover);
    }
    bool checkingSubscriptions;
    bool initialFollowCheck=true;
    internal static int FollowBoundary(DirectSubscription sub)=>sub.Baseline>0&&sub.IncludeCurrent?sub.Baseline-1:sub.Baseline;
    bool PlanOwns(string id,int ep)=>DirectPlanStore.Data.Active&&DirectPlanStore.Data.Queue.Any(
        p=>p.SubscriptionId==id&&p.Episode==ep&&!p.Failed);
    bool Reserved(DirectSubscription sub,int ep){
        string key=sub.Id+"-"+ep;
        return sub.Dismissed.Contains(ep)||state.Jobs.ContainsKey(key)||state.DirectAddIntents.ContainsKey(key)||PlanOwns(sub.Id,ep);
    }
    int KnownThrough(DirectSubscription sub){
        var fromJobs=state.Jobs.Values.Where(j=>j.Key==sub.Id+"-"+j.Episode).Select(j=>j.Episode);
        var pending=state.DirectAddIntents.Values.Where(i=>i.SubscriptionId==sub.Id).Select(i=>i.Release.Episode);
        // An ignore is a user preference, not evidence of a release.
        return fromJobs.Concat(pending).Append(sub.LastSeenEpisode).Append(sub.Baseline)
            .Where(n=>n is >0 and <1900).DefaultIfEmpty().Max();
    }
    (int After,bool Backfill) FollowLookup(DirectSubscription sub){
        if(sub.Baseline<0)return (0,false);
        int end=KnownThrough(sub);
        if(prefs.LatestOnly.Contains(sub.Id))return (Math.Max(end,sub.Dismissed.DefaultIfEmpty().Max()),false);
        int cursor=FollowBoundary(sub);
        while(cursor<end&&Reserved(sub,cursor+1))cursor++;
        // Only broaden the query once there is evidence of a later episode.
        return cursor<end-1?(cursor,true):(Math.Max(sub.Baseline,cursor),false);
    }
    void ObserveFollow(DirectSubscription sub,List<DirectRelease> rows){
        if(sub.Baseline<0)return;
        sub.LastSeenEpisode=rows.Where(r=>r.Episode is >0 and <1900).Select(r=>r.Episode)
            .Append(KnownThrough(sub)).Max();
        if(prefs.LatestOnly.Contains(sub.Id)||sub.LastError.Length>0)return;
        var returned=rows.Select(r=>r.Episode).ToHashSet();
        int after=FollowBoundary(sub);
        if(after>=sub.LastSeenEpisode)return;
        var missing=Enumerable.Range(after+1,sub.LastSeenEpisode-after).Where(ep=>!returned.Contains(ep)&&!Reserved(sub,ep)).ToArray();
        if(missing.Length>0)sub.LastError=$"暂未检出第 {EpisodeSpan(missing)} 集，稍后复查";
    }
    List<DirectRelease> FollowChoices(DirectSubscription sub,List<DirectRelease> rows){
        bool latest=prefs.LatestOnly.Contains(sub.Id);
        var chosen=ChooseEpisodes(rows,BestDirectRelease,FollowBoundary(sub),latest);
        int known=KnownThrough(sub);
        if(latest)known=Math.Max(known,sub.Dismissed.DefaultIfEmpty().Max());
        chosen.RemoveAll(r=>Reserved(sub,r.Episode)||latest&&r.Episode<known);
        return chosen;
    }
    async Task SyncDirect(){
        if(!DirectSyncDue||directPlanning)return;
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
                var lookup=FollowLookup(entry);
                try{return await LookupEpisodes(entry,lookup.After,lookup.Backfill);}
                catch(Exception e)when(e is not OutOfMemoryException){return new([],Sync.Explain(e));}
            }
            foreach(var batch in due.Chunk(3)){
                if(!prefs.AutoSync)break;
                var lookups=batch.Where(x=>x.Baseline>=0).ToDictionary(x=>x,ReadDue);
                foreach(var sub in batch){
                    if(!prefs.AutoSync)break;
                    if(IsDisposed||quit)return;
                    if(DirectStore.All.GetValueOrDefault(sub.Id)!=sub)continue;
                    SearchResult? prepared=null;
                    if(sub.Baseline<0){await EstablishDirectBaseline(sub,r=>prepared=r);if(sub.Baseline<=0||DirectStore.All.GetValueOrDefault(sub.Id)!=sub)continue;}
                    try{
                        var (rows,error)=prepared??await (lookups.GetValueOrDefault(sub)??ReadDue(sub));
                        if(IsDisposed||quit)return;
                        if(!prefs.AutoSync)break;
                        if(DirectStore.All.GetValueOrDefault(sub.Id)!=sub)continue;
                        sub.LastAttemptUtc=DateTime.UtcNow;
                        sub.LastError=error;
                        ObserveFollow(sub,rows);
                        if(state.DirectAddIntents.Values.Any(i=>i.SubscriptionId==sub.Id)){
                            await ConnectForQueue();
                            var beforeRecovery=state.Jobs.Keys.ToHashSet();
                            await ReconcileDirectAdds(sub,()=>!prefs.AutoSync||IsDisposed||quit||DirectStore.All.GetValueOrDefault(sub.Id)!=sub);
                            if(IsDisposed||quit)return;
                            var recovered=state.Jobs.Keys.Where(k=>!beforeRecovery.Contains(k)).ToArray();
                            if(recovered.Length>0){
                                foreach(var key in recovered)addedHeads.Add(key);
                                int latest=Math.Max(recovered.Max(k=>state.Jobs[k].Episode),rows.Count>0?rows.Max(r=>r.Episode):0);
                                ScheduleExtras(sub.Id,latest);state.Save();Render();
                            }
                        }
                        if(!prefs.AutoSync)break;
                        // A partial reply (e.g. Mikan unavailable, NYAA only has the
                        // previous episode) must not be treated as a clean "up to date".
                        // Keep the error so the next check happens in two minutes, not
                        // fifteen, without replaying any download.
                        if(sub.LastError.Length>0){
                            Sync.Note($"追番检查 · {sub.Title} · {sub.LastError}，2 分钟后重试");
                            if(rows.Count==0)continue;
                        }
                        var chosen=FollowChoices(sub,rows);
                        bool added=false;
                        if(chosen.Count>0&&!state.DownloadsPaused&&!state.Blocked.Contains(sub.Id)){
                            await ConnectForQueue();
                            int before=state.Jobs.Count;
                            await AddDirectReleases(sub,chosen.OrderByDescending(r=>r.Episode),JobOrigin.AutoFollow,alternatives:rows,reconciled:true);
                            added=state.Jobs.Count>before;
                            if(added)addedHeads.Add(sub.Id+"-"+chosen.Where(r=>state.Jobs.ContainsKey(sub.Id+"-"+r.Episode)).Max(r=>r.Episode));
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
            if(prefs.AutoSync)await StageBilingual(upgrades);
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
    static bool SameDirectAddFolder(string left,string right)=>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(left)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)),StringComparison.OrdinalIgnoreCase);
    void FinishDirectAdd(DirectSubscription sub,DirectAddIntent intent){
        var r=intent.Release;
        if(intent.Manual&&Paused){
            if(intent.QueuePaused)prefs.Resume.Add(r.Hash);
            else{state.DownloadsPaused=false;prefs.Resume.Clear();}
            prefs.Save();
        }
        state.Groups[intent.SubscriptionId+"#direct"]=new Series(intent.SubscriptionId,"direct",intent.Title);
        state.Jobs[intent.Key]=new Job(intent.Key,intent.Title,r.Episode,r.Title,r.Hash,intent.Folder,DateOnly.FromDateTime(DateTime.Today),false,"",r.Size,intent.Origin,MatchChinese:r.Sidecar);
        state.DirectAddIntents.Remove(intent.Key);
        try{state.Save();}
        catch{
            state.Jobs.Remove(intent.Key);
            state.DirectAddIntents[intent.Key]=intent;
            throw;
        }
        // Errors belong to the whole check, including seed failures that
        // happened before an intent could be written.
        YucFeed.RegisterDirect(sub.Id,sub.Title,sub.Day);_=EnsureDirectCover(sub);
        Sync.Note($"直接订阅新增 · {sub.Title} 第 {r.Episode} 集 · {r.Title}");
    }
    async Task SendDirectAdd(DirectAddIntent intent,byte[]? seed,bool queuePaused){
        var r=intent.Release;
        Transfer receipt;
        if(seed==null){
            await client.AddMagnet(CatalogMagnet(r),intent.Folder,r.Hash,queuePaused);
            receipt=await client.MagnetReceipt(r.Hash);
        }else if(EpisodeFiles(r,TorrentGuard.Inspect(seed,r.Hash,selective:true).Files) is {} selected){
            await client.AddSelection(seed,intent.Folder,r.Hash,selected);
            if(intent.StartAfterAdd&&!PausedQueue)await client.Start(r.Hash);
            return;
        }else receipt=await client.Add(seed,intent.Folder,r.Hash,stopped:queuePaused);
        if(!SameDirectAddFolder(receipt.save_path,intent.Folder))
            throw new InvalidDataException("同 hash 任务目录不一致，保留待核对记录");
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
                if(intent.StartAfterAdd&&Paused&&(!intent.Manual||!intent.PausedAtRequest))return false;
                if(intent.SeedBacked&&(intent.StartAfterAdd||intent.QueuePaused)){
                    // An accepted upload can lose its response before the file
                    // priorities are applied. Validate again before starting.
                    var cached=await File.ReadAllBytesAsync(Downloader.Cache(intent.Release.Hash));
                    var paths=TorrentGuard.Inspect(cached,intent.Release.Hash,selective:true).Files;
                    if(EpisodeFiles(intent.Release,paths) is {} wanted)
                        await client.RecoverSelection(cached,intent.Folder,intent.Release.Hash,wanted);
                    if(interrupted()||state.DirectAddIntents.GetValueOrDefault(intent.Key)!=intent)return false;
                }
                if(intent.StartAfterAdd&&Stopped(task)){
                    if(Paused&&(!intent.Manual||!intent.PausedAtRequest||PausedQueue))return false;
                    await client.Start(intent.Release.Hash);
                }
                FinishDirectAdd(sub,intent);return true;
            }
            if(Paused&&(!intent.Manual||!intent.PausedAtRequest)||state.Blocked.Contains(sub.Id))return false;
            if(intent.Origin==JobOrigin.AutoFollow&&(sub.Dismissed.Contains(intent.Release.Episode)||
                intent.Release.Episode<=FollowBoundary(sub)||prefs.LatestOnly.Contains(sub.Id)&&intent.Release.Episode<KnownThrough(sub)))
                return false;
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
    async Task AddDirectReleases(DirectSubscription sub,IEnumerable<DirectRelease> chosen,JobOrigin origin,bool detached=false,bool userInitiated=false,List<DirectRelease>? alternatives=null,bool reconciled=false){
        var folder=Path.Combine(Host.Root,Feed.FolderName(sub.Title));
        bool manual=userInitiated||origin==JobOrigin.DirectSelection;
        bool pausedAtRequest=Paused;
        bool Interrupted()=>working||quit||IsDisposed||!manual&&origin==JobOrigin.AutoFollow&&!prefs.AutoSync||
            Paused&&(!manual||!pausedAtRequest)||!detached&&DirectStore.All.GetValueOrDefault(sub.Id)!=sub;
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
        if(!reconciled&&state.DirectAddIntents.Values.Any(i=>i.SubscriptionId==sub.Id)){
            sub.LastError="";
            await ReconcileDirectAdds(sub,Interrupted);
        }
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
                    var tried=new HashSet<string>(StringComparer.OrdinalIgnoreCase){r.Hash};
                    while(attempt.Error!=null&&alternatives!=null&&tried.Count<3&&!Interrupted()){
                        if(attempt.Error is InvalidDataException)RememberInvalidSeed(r.Hash);
                        bool Used(string h)=>tried.Contains(h)||DirectSwitchPolicy.Used(state,tasks.Values,h);
                        var fallback=SeedFallback(r,alternatives,h=>Used(h)||InvalidSeed(h))??
                            SeedFallback(r,alternatives,Used);
                        if(fallback==null)break;
                        tried.Add(fallback.Hash);
                        r=fallback;
                        attempt=await ReadSeed(r);
                    }
                    if(attempt.Error is InvalidDataException)RememberInvalidSeed(r.Hash);
                    seed=attempt.Require();
                    invalidSeeds.Remove(r.Hash);
                    if(tried.Count>1)Sync.Note($"种子读取失败 · {sub.Title} 第 {r.Episode} 集 · 改用已核验的同集种子");
                }
                if(Interrupted())return;
                await directSubmission.WaitAsync();
                try{
                    if(Interrupted())return;
                    if(state.Jobs.ContainsKey(key)||state.Jobs.Values.Any(j=>j.Hash.Equals(r.Hash,StringComparison.OrdinalIgnoreCase)))continue;
                    if(state.DirectAddIntents.ContainsKey(key))continue;
                    bool queuePaused=PausedQueue;
                    var selected=seed==null?null:EpisodeFiles(r,TorrentGuard.Inspect(seed,r.Hash,selective:true).Files);
                    var intent=new DirectAddIntent(key,sub.Id,sub.Title,r,folder,origin,manual,pausedAtRequest,
                        queuePaused,seed!=null,selected!=null&&!queuePaused);
                    state.DirectAddIntents[key]=intent;
                    state.Save();
                    await SendDirectAdd(intent,seed,queuePaused);
                    FinishDirectAdd(sub,intent);
                }finally{directSubmission.Release();}
            }catch(Exception ex)when(ex is HttpRequestException or TaskCanceledException or IOException or InvalidDataException or ArgumentException){sub.LastError=Sync.Explain(ex);Sync.Note($"直接订阅添加待核对 · {sub.Title} 第 {r.Episode} 集 · {sub.LastError}");}
        }
    }
    static bool IsDirectSubscribed(Airing a)=>DirectStore.All.Values.Any(s=>TitleMatch.Key(s.Title)==TitleMatch.Key(a.Name));
}
