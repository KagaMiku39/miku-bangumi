using System.Net.Http;
using System.Text;
using System.Text.Json;

class BangumiSubject {
    public bool VerifiedAnime {get;set;}
    public DateTime VerifiedUtc {get;set;}
    public int Id {get;set;}
    public string Name {get;set;}="";
    public string NameCn {get;set;}="";
    [System.Text.Json.Serialization.JsonIgnore]
    public string? MatchedAlias {get;set;}
    public double Score {get;set;}
    public int Rank {get;set;}
    public DateTime ScheduleUtc {get;set;}
    public Dictionary<int,DateOnly>? EpisodeDates {get;set;}
    public int Total {get;set;}
    public string Summary {get;set;}="";
    public List<string> Tags {get;set;}=new();
}
// Shared public metadata. Only exact identities may reach calendar details.
static partial class BangumiInfo {
    const string FileName="bangumi-info.json";
    static readonly HttpClient web=new(new SiteGate(new SocketsHttpHandler{UseProxy=true,UseCookies=false,AutomaticDecompression=System.Net.DecompressionMethods.All,ConnectTimeout=TimeSpan.FromSeconds(4)})){Timeout=TimeSpan.FromSeconds(10),MaxResponseContentBufferSize=1<<20};
    static readonly Dictionary<string,BangumiSubject?> cache=Load();
    static readonly Dictionary<string,BangumiSubject> recentAliases=new();
    static readonly Dictionary<string,Task<BangumiSubject?>> pending=new();
    static BangumiInfo(){
        foreach(var c in new[]{web,directInfo})c.DefaultRequestHeaders.UserAgent.ParseAdd("MikuBangumi/0.4.9");
    }
    static Dictionary<string,BangumiSubject?> Load(){
        try{if(File.Exists(FileName))return JsonSerializer.Deserialize<Dictionary<string,BangumiSubject?>>(File.ReadAllBytes(FileName))??new();}
        catch(Exception ex)when(ex is IOException or JsonException or UnauthorizedAccessException){}
        return new();
    }
    static void SaveCache(){
        try{File.WriteAllBytes(FileName+".tmp",JsonSerializer.SerializeToUtf8Bytes(cache));File.Move(FileName+".tmp",FileName,true);}
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){}
    }
    internal static int[] Scheduled(string title,DateTime utc,TimeZoneInfo zone){
        var key=Exact(title);
        lock(cache){
            if(cache.GetValueOrDefault(key) is not {VerifiedAnime:true,EpisodeDates:{} dates} hit||
                !Matches(title,hit)||utc<hit.ScheduleUtc||utc-hit.ScheduleUtc>TimeSpan.FromDays(7))return [];
            var today=DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc,zone));
            return dates.Where(p=>p.Key is >0 and <1900&&p.Value==today).Select(p=>p.Key).ToArray();
        }
    }
    static string Exact(string? name)=> (name??"").Normalize(NormalizationForm.FormKC).Trim();
    internal static bool Matches(string title,BangumiSubject subject){
        var key=Exact(title);
        return subject.Id>0&&key.Length>0&&(key==Exact(subject.Name)||key==Exact(subject.NameCn));
    }
    internal static async Task<BangumiSubject?> Get(string title,DateTime freshSince=default){
        var subject=await GetForAliases(title,freshSince).ConfigureAwait(false);
        return subject is {VerifiedAnime:true}&&Matches(title,subject)?subject:null;
    }
    internal static Task<BangumiSubject?> GetForAliases(string title,DateTime freshSince=default){
        string key=Exact(title);
        lock(cache)if(cache.TryGetValue(key,out var hit)&&hit is {VerifiedAnime:true}&&hit.VerifiedUtc>=freshSince&&Matches(title,hit))return Task.FromResult<BangumiSubject?>(hit);
        lock(pending){
            // AliasCache waits only two seconds. Let a late response serve
            // the next baseline check without persisting it as a detail hit.
            if(recentAliases.TryGetValue(key,out var recent)&&recent.VerifiedUtc>=freshSince&&
                recent.VerifiedUtc>=DateTime.UtcNow.AddMinutes(-3))return Task.FromResult<BangumiSubject?>(recent);
            if(pending.TryGetValue(key,out var running))return running;
            var task=Fetch(title,key);
            if(!task.IsCompleted)pending[key]=task;
            return task;
        }
    }
    static async Task<BangumiSubject?> Fetch(string title,string key){
        try{
            using var response=await SearchApi(title,10,default).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            using var json=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false));
            if(!json.RootElement.TryGetProperty("data",out var data)||data.ValueKind!=JsonValueKind.Array)return null;
            var best=SelectSubject(title,data,out var incomplete);
            if(incomplete!=null){
                // Some search rows omit infobox. Confirm just one plausible TV
                // candidate, never infer identity from relevance or rank.
                using var detail=JsonDocument.Parse(await web.GetByteArrayAsync(
                    $"https://api.bgm.tv/v0/subjects/{incomplete.Id}").ConfigureAwait(false));
                best=ConfirmAlias(title,incomplete,detail.RootElement);
            }
            // The calendar's persistent cache must never acquire search-only identities.
            if(best==null)return null;
            if(!Matches(title,best)){
                lock(pending){
                    if(recentAliases.Count>=128)recentAliases.Remove(recentAliases.MinBy(p=>p.Value.VerifiedUtc).Key);
                    recentAliases[key]=best;
                }
                return best;
            }
            lock(cache){cache[key]=best;SaveCache();}
            return best;
        }catch(Exception ex)when(ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or IOException){return null;}
        finally{lock(pending)pending.Remove(key);}
    }
    static string? MatchingAlias(string title,JsonElement item){
        if(!item.TryGetProperty("infobox",out var box)||box.ValueKind!=JsonValueKind.Array)return null;
        bool allowFuzzy=AliasIndex.CanExpand(title,new BangumiSubject{VerifiedAnime=true,Id=1,
            Name=Field(item,"name"),NameCn=Field(item,"name_cn")});
        string? best=null;double bestScore=0;
        foreach(var entry in box.EnumerateArray()){
            if(entry.ValueKind!=JsonValueKind.Object||Field(entry,"key")!="别名"||!entry.TryGetProperty("value",out var value))continue;
            string? alias=value.ValueKind==JsonValueKind.String?value.GetString():null;
            if(alias!=null){
                double score=AliasIndex.AliasSimilarity(title,alias);
                if(score>bestScore&&(score>=1||allowFuzzy)){best=alias;bestScore=score;}
            }
            if(value.ValueKind!=JsonValueKind.Array)continue;
            foreach(var row in value.EnumerateArray()){
                if(row.ValueKind!=JsonValueKind.Object)continue;
                alias=Field(row,"v");
                double score=AliasIndex.AliasSimilarity(title,alias);
                if(score>bestScore&&(score>=1||allowFuzzy)){best=alias;bestScore=score;}
            }
        }
        return best;
    }
    static int AnimeId(JsonElement item){
        if(item.ValueKind!=JsonValueKind.Object||!item.TryGetProperty("id",out var idElement)||
            idElement.ValueKind!=JsonValueKind.Number||!idElement.TryGetInt32(out int id)||id<=0)return 0;
        return item.TryGetProperty("type",out var typeElement)&&typeElement.ValueKind==JsonValueKind.Number&&
            typeElement.TryGetInt32(out int type)&&type==2?id:0;
    }
    internal static BangumiSubject? ConfirmAlias(string title,BangumiSubject candidate,JsonElement detail){
        if(AnimeId(detail)!=candidate.Id||Field(detail,"name")!=candidate.Name||
            Field(detail,"name_cn")!=candidate.NameCn)return null;
        candidate.MatchedAlias=MatchingAlias(title,detail);
        return candidate.MatchedAlias!=null&&AliasIndex.MatchesSubject(title,candidate)?candidate:null;
    }
    internal static BangumiSubject? SelectSubject(string title,JsonElement data,out BangumiSubject? incomplete){
        incomplete=null;
        Dictionary<int,BangumiSubject> exact=new(),expanded=new(),missing=new(),fuzzy=new();
        Dictionary<int,double> fuzzyScores=new();
        foreach(var item in data.EnumerateArray()){
            int id=AnimeId(item);
            if(id==0)continue;
            var subject=new BangumiSubject{Id=id,Name=Field(item,"name"),NameCn=Field(item,"name_cn"),
                VerifiedAnime=true,VerifiedUtc=DateTime.UtcNow};
            if(!Matches(title,subject)){
                if(Field(item,"platform") is not ("" or "TV" or "WEB"))continue;
                subject.MatchedAlias=MatchingAlias(title,item);
                if(AliasIndex.MatchesSubject(title,subject)){
                    if(subject.MatchedAlias!=null&&!AliasIndex.SameAlias(title,subject.MatchedAlias)){
                        fuzzy[id]=subject;fuzzyScores[id]=AliasIndex.AliasSimilarity(title,subject.MatchedAlias);
                    }else expanded[id]=subject;
                }
                else if(Field(item,"platform")=="TV"&&AliasIndex.CanExpand(title,subject)&&
                    (!item.TryGetProperty("infobox",out var box)||box.ValueKind==JsonValueKind.Null||
                     box.ValueKind==JsonValueKind.Array&&box.GetArrayLength()==0))
                    missing[id]=subject;
                continue;
            }
            subject.Summary=Field(item,"summary");
            if(subject.Summary.Length>500)subject.Summary=subject.Summary[..500];
            if(item.TryGetProperty("rating",out var rating)&&rating.ValueKind==JsonValueKind.Object){
                if(rating.TryGetProperty("score",out var sc)&&sc.TryGetDouble(out double s))subject.Score=s;
                if(rating.TryGetProperty("rank",out var rk)&&rk.TryGetInt32(out int r))subject.Rank=r;
                if(rating.TryGetProperty("total",out var total)&&total.TryGetInt32(out int n))subject.Total=n;
            }
            if(item.TryGetProperty("tags",out var tags)&&tags.ValueKind==JsonValueKind.Array)
                foreach(var tag in tags.EnumerateArray().Take(5)){string t=Field(tag,"name");if(t.Length>0)subject.Tags.Add(t);}
            exact[id]=subject;
        }
        if(exact.Count==0&&expanded.Count==0&&fuzzy.Count>0){
            var ordered=fuzzy.Values.OrderByDescending(s=>fuzzyScores[s.Id]).ToArray();
            if(ordered.Length==1||fuzzyScores[ordered[0].Id]-fuzzyScores[ordered[1].Id]>=0.15)return ordered[0];
        }
        var candidates=exact.Count!=0?exact:expanded;
        if(candidates.Count==0&&missing.Count==1)incomplete=missing.Values.Single();
        return candidates.Count==1?candidates.Values.Single():null;
    }
    static string Field(JsonElement row,string key)=>row.TryGetProperty(key,out var value)&&value.ValueKind==JsonValueKind.String?value.GetString()??"":"";
    internal static string Display(string title,BangumiSubject info){
        var tags=info.Tags.Count==0?"":"  ·  "+string.Join(" / ",info.Tags.Take(3));
        return $"{title}  ·  Bangumi ★{(info.Score>0?info.Score.ToString("0.0"):"—")}  ·  {(info.Rank>0?"排名 "+info.Rank:"暂无排名")}  ·  {info.Total}人评{tags}";
    }
}
