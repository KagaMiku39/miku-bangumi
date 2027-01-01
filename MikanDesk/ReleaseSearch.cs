using System.Net.Http;
using System.Text.Json;
using System.Xml;

record SearchResult(List<DirectRelease> Rows,string Error){
    internal bool HasBatch {get;init;}
    internal string EmptyHint=>Error.Length>0?"检索失败，请稍后重试":HasBatch?"仅找到合集，请在「添加磁链」按番名选集":"暂无可下载的剧集，未找到匹配的单集";
}

sealed class ReleaseCache(Func<AliasIndex,string,Task<SearchResult>> search,Func<long> clock){
    record struct Key(string Id,string Version,string Query);
    readonly Dictionary<Key,(long Until,SearchResult Result)> recentFeeds=new();
    readonly Dictionary<Key,Task<SearchResult>> pending=new();

    // Keep in-flight requests shared and the site gate intact.
    internal string[] Expire(string id){
        lock(recentFeeds){
            var keys=recentFeeds.Keys.Where(k=>k.Id==id).ToArray();
            foreach(var key in keys)recentFeeds.Remove(key);
            return keys.Select(k=>k.Query).ToArray();
        }
    }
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
        var waiting=new List<Task<SearchResult>>{primary};
        if(official!=null)waiting.Add(official);
        var aliases=new Queue<string>(index.Alternates(query).Where(q=>q!=chinese&&q!=query).Distinct());
        SearchResult result=new([],"");
        void Merge(SearchResult next){
            result=new(next.Rows.Count==0?result.Rows:result.Rows.Count==0?next.Rows:Desk.MergeReleases(result.Rows.Concat(next.Rows)),
                string.Join("，",new[]{result.Error,next.Error}.Where(e=>e.Length>0).Distinct())){HasBatch=result.HasBatch||next.HasBatch};
        }
        // One pending alias at a time. A stalled index must not consume the
        // entire title budget before a verified alternate even gets a chance.
        Task<SearchResult>? alternate=null;
        bool regularAnswered=false;
        if(supplement!=null){supplement=supplement.WaitAsync(token);waiting.Add(supplement);}
        while(waiting.Count>0){
            var completed=await Task.WhenAny(waiting).ConfigureAwait(false);
            waiting.Remove(completed);
            if(completed==alternate)alternate=null;
            try{
                var next=await completed.ConfigureAwait(false);
                if(completed!=supplement)regularAnswered=true;
                Merge(next);
            }catch(OperationCanceledException){
                foreach(var ready in waiting.Where(t=>t.IsCompletedSuccessfully))Merge(ready.Result);
                if(result.Rows.Count==0)throw;
                Merge(new([],"补搜超时"));return result;
            }
            if(!keepPartial&&supplement!=null&&!supplement.IsCompleted&&result.Rows.Any(r=>r.Episode>after))
                waiting.Remove(supplement);
            if(regularAnswered&&alternate==null&&aliases.Count>0&&!waiting.Any(t=>t.IsCompletedSuccessfully)
                &&HasGaps(result,after)&&!token.IsCancellationRequested){
                alternate=Get(index,aliases.Dequeue(),token);
                waiting.Add(alternate);
            }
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

    static void RefreshReleaseSources(DirectSubscription sub){
        foreach(string query in Releases.Expire(sub.Id).Concat(ExactFeeds.Expire(sub.Id)).Append(sub.Query).Distinct())
            PublicFeeds.Expire(NyaaUrl(query));
        PublicFeeds.ExpireTitle(sub.Id);
        Extras.Expire(sub.Id);
        SubtitleFeeds.Expire(sub.Id);
    }
    static async Task<SearchResult> FetchDirect(DirectSubscription sub,CancellationToken token,int after=0,bool backfill=false){
        using var budget=CancellationTokenSource.CreateLinkedTokenSource(token);
        // Cold Bangumi alias resolution can take ~4-5s before the four search
        // sources even start; a 10s whole-call budget used to cancel that first
        // search and report zero rows for expanded titles.
        budget.CancelAfter(TimeSpan.FromSeconds(16));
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
            return new([],"检索超过16秒，已跳过该来源等待");
        }
    }
    internal static async Task<SearchResult> QuerySource(string name,Func<Task<List<DirectRelease>>> fetch){
        try{return new(await fetch().ConfigureAwait(false),"");}
        catch(Exception ex)when(ex is HttpRequestException or XmlException or IOException or InvalidDataException or
            OperationCanceledException or JsonException or ArgumentException or TimeoutException){
            return new([],name+" 暂时不可用");
        }
    }
    static async Task<SearchResult> SearchSources(AliasIndex index,string query){
        await DirectGate.WaitAsync().ConfigureAwait(false);
        try{
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(7));
            Task<SearchResult> Query(string name,Func<AliasIndex,string,CancellationToken,Task<List<DirectRelease>>> fetch)=>
                QuerySource(name,()=>fetch(index,query,timeout.Token));
            bool batch=false;
            async Task<List<DirectRelease>> Singles(AliasIndex series,string name,CancellationToken ct){
                var data=await PublicFeeds.Get(NyaaUrl(name),ct,series.Id).ConfigureAwait(false);
                var singles=ParseNyaa(series,data);
                if(singles.Count==0)batch=BatchMatches(series,data);
                return singles;
            }
            var results=await Task.WhenAll(Query("NYAA",Singles),Query("动漫花园",DmhyReleases),Query("AnimeGarden",GardenReleases),Query("蜜柑计划",MikanReleases)).ConfigureAwait(false);
            var rows=MergeReleases(results.SelectMany(x=>x.Rows));
            string error=string.Join("，",results.Select(x=>x.Error).Where(e=>e.Length>0));
            return new(rows,error){HasBatch=batch};
        }finally{DirectGate.Release();}
    }
}
