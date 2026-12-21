using System.Net.Http;
using System.Text.Json;
using System.Xml;

record SearchResult(List<DirectRelease> Rows,string Error);

sealed class ReleaseCache(Func<AliasIndex,string,Task<SearchResult>> search,Func<long> clock){
    record struct Key(string Id,string Version,string Query);
    readonly Dictionary<Key,(long Until,SearchResult Result)> recentFeeds=new();
    readonly Dictionary<Key,Task<SearchResult>> pending=new();

    internal Task<SearchResult> Get(AliasIndex index,string query,CancellationToken token){
        token.ThrowIfCancellationRequested();
        var key=new Key(index.Id,index.Version,query);
        lock(recentFeeds){
            if(recentFeeds.TryGetValue(key,out var hit)&&hit.Until>clock())return Task.FromResult(hit.Result);
            recentFeeds.Remove(key);
            if(!pending.TryGetValue(key,out var task)){
                task=Run(index,key);
                if(!task.IsCompleted)pending[key]=task;
            }
            // A caller cancels only its wait. The shared request owns its timeout.
            return task.WaitAsync(token);
        }
    }
    async Task<SearchResult> Run(AliasIndex index,Key key){
        try{
            var result=await search(index,key.Query).ConfigureAwait(false);
            if(result.Error.Length==0)lock(recentFeeds){
                if(recentFeeds.Count>=32)recentFeeds.Remove(recentFeeds.MinBy(x=>x.Value.Until).Key);
                recentFeeds[key]=(clock()+(result.Rows.Count==0?15000:60000),result);
            }
            return result;
        }finally{lock(recentFeeds)pending.Remove(key);}
    }
    internal static bool HasGaps(SearchResult result,int after){
        var episodes=result.Rows.Where(r=>r.Episode>after).Select(r=>r.Episode).Distinct().ToArray();
        return episodes.Length==0||episodes.Max()-after!=episodes.Length;
    }
    internal async Task<SearchResult> Find(AliasIndex index,string query,int after,CancellationToken token,bool keepPartial=false,
        Task<SearchResult>? supplement=null){
        // A schedule alias may only find bare magnets. Ask for the verified
        // Chinese title concurrently, even if the primary covers every episode.
        var primary=Get(index,query,token);
        string? chinese=index.ForeignSubject is {MatchedAlias:not null,NameCn:{Length:>0}} subject
            ?index.Alternates(query).FirstOrDefault(n=>n==Desk.DirectQuery(subject.NameCn)):null;
        var official=chinese==null?null:Get(index,chinese,token);
        SearchResult result;
        try{result=await primary.ConfigureAwait(false);}
        catch(OperationCanceledException)when(official?.IsCompletedSuccessfully==true&&official.Result.Rows.Count>0){
            return official.Result;
        }
        if(official!=null){
            try{
                var more=await official.ConfigureAwait(false);
                result=new(Desk.MergeReleases(result.Rows.Concat(more.Rows)),
                    string.Join("，",new[]{result.Error,more.Error}.Where(s=>s.Length>0).Distinct()));
            }catch(OperationCanceledException)when(result.Rows.Count>0){return result;}
        }
        if(supplement!=null){
            // Don't hold up a successful regular update for slower fallback sites.
            if(supplement.IsCompleted||keepPartial||!result.Rows.Any(r=>r.Episode>after)){
                try{
                    var more=await supplement.WaitAsync(token).ConfigureAwait(false);
                    if(more.Rows.Count>0)result=new(Desk.MergeReleases(result.Rows.Concat(more.Rows)),result.Error);
                }catch(OperationCanceledException)when(result.Rows.Count>0){return result;}
            }
        }
        // Explicit plans start at 1. Automatic follow only needs episodes above
        // the saved baseline. An old prefix alone cannot satisfy that request.
        foreach(string other in index.Alternates(query)){
            if(other==chinese)continue;
            if(!HasGaps(result,after))break;
            SearchResult extra;
            try{extra=await Get(index,other,token).ConfigureAwait(false);}
            catch(OperationCanceledException)when(result.Rows.Count>0&&token.IsCancellationRequested){
                return result with{Error=string.Join("，",new[]{result.Error,"补搜超时"}.Where(e=>e.Length>0))};
            }
            string error=string.Join("，",new[]{result.Error,extra.Error}.Where(e=>e.Length>0).Distinct());
            result=new(Desk.MergeReleases(result.Rows.Concat(extra.Rows)),error);
        }
        return result;
    }
}

partial class Desk {
    // Up to three titles may fetch in parallel. Each source keeps its own
    // short timeout and a caller-wide budget below bounds every title.
    static readonly SemaphoreSlim DirectGate=new(3,3);
    static readonly AliasCache DirectAliases=new();
    static readonly ReleaseCache Releases=new(SearchSources,()=>Environment.TickCount64);
    internal static List<DirectRelease> MergeReleases(IEnumerable<DirectRelease> all)=>
        all.GroupBy(r=>r.Hash,StringComparer.OrdinalIgnoreCase)
           .Select(g=>g.OrderByDescending(x=>x.Seeders).ThenByDescending(x=>x.Source=="NYAA")
               .ThenByDescending(x=>x.Source=="动漫花园").First()).ToList();

    static async Task<SearchResult> FetchDirect(DirectSubscription sub,CancellationToken token,int after=0,bool backfill=false){
        using var budget=CancellationTokenSource.CreateLinkedTokenSource(token);
        budget.CancelAfter(TimeSpan.FromSeconds(10));
        try{
            var index=await DirectAliases.Resolve(sub.Id,sub.Title,budget.Token,BangumiInfo.GetForAliases).ConfigureAwait(false);
            if(sub.Season>0&&sub.Cover.Length>0){
                try{
                    var cache=new FileInfo(Path.Combine("calendar",$"yuc-{sub.Season}.html"));
                    if(cache.Exists&&cache.Length<=3*1024*1024&&!cache.Attributes.HasFlag(FileAttributes.ReparsePoint)){
                        string html=await File.ReadAllTextAsync(cache.FullName,budget.Token).ConfigureAwait(false);
                        index=index.WithDetail(YucCalendar.DetailedName(html,sub.Cover));
                    }
                }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or System.Text.RegularExpressions.RegexMatchTimeoutException){}
            }
            var focused=backfill||index.Alternate(sub.Query)!=null?SeasonCatalog(index,sub.Query,backfill):null;
            var subtitles=index.ForeignSubject==null?null:SubtitleFeeds.Get(index,sub.Query,CancellationToken.None);
            var extras=Extras.Get(index,sub.Query,budget.Token);
            SearchResult result;
            try{result=await Releases.Find(index,sub.Query,after,budget.Token,keepPartial:backfill,supplement:extras).ConfigureAwait(false);}
            catch(OperationCanceledException)when(!token.IsCancellationRequested&&focused?.IsCompletedSuccessfully==true&&focused.Result.Rows.Count>0){
                return focused.Result with{Error="部分来源超时"};
            }
            if(focused!=null){
                try{
                    var seeded=await focused.WaitAsync(TimeSpan.FromMilliseconds(backfill||result.Rows.Count==0?2800:650),budget.Token).ConfigureAwait(false);
                    if(seeded.Rows.Count>0)result=new(MergeReleases(result.Rows.Concat(seeded.Rows)),result.Error);
                }catch(Exception e)when(e is TimeoutException or OperationCanceledException&&!token.IsCancellationRequested){}
            }
            result=await MergeSubtitles(result,subtitles,budget.Token).ConfigureAwait(false);
            if(!backfill||!ReleaseCache.HasGaps(result,after)||budget.IsCancellationRequested)return result;
            return await ForeignSearch.Supplement(index,sub.Query,result,budget.Token).ConfigureAwait(false);
        }catch(OperationCanceledException)when(!token.IsCancellationRequested){
            return new([],"检索超过10秒，已跳过该来源等待");
        }
    }
    static async Task<SearchResult> SearchSources(AliasIndex index,string query){
        await DirectGate.WaitAsync().ConfigureAwait(false);
        try{
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(7));
            async Task<SearchResult> Query(string name,Func<AliasIndex,string,CancellationToken,Task<List<DirectRelease>>> fetch){
                try{return new(await fetch(index,query,timeout.Token).ConfigureAwait(false),"");}
                catch(Exception ex)when(ex is HttpRequestException or XmlException or InvalidDataException or OperationCanceledException or JsonException or ArgumentException){
                    return new([],name+" 暂时不可用");
                }
            }
            var results=await Task.WhenAll(Query("NYAA",NyaaReleases),Query("动漫花园",DmhyReleases),Query("AnimeGarden",GardenReleases)).ConfigureAwait(false);
            var rows=MergeReleases(results.SelectMany(x=>x.Rows));
            string error=string.Join("，",results.Select(x=>x.Error).Where(e=>e.Length>0));
            return new(rows,error);
        }finally{DirectGate.Release();}
    }
}
