using System.Text.Json;
using System.Net.Http;

record Broadcast(string Key,int Number,string Label,string Title,DateOnly? Date){
    internal bool CompleteSeason {get;init;}
    public string Status=>Date==null?"未定档":Date>DateOnly.FromDateTime(DateTime.Today)?"未播出":"已播无源";
}

static partial class BangumiInfo {
    internal static List<Broadcast> ParseBroadcasts(JsonElement page,int subject){
        List<Broadcast> rows=[];
        foreach(var item in page.GetProperty("data").EnumerateArray()){
            if(!item.TryGetProperty("subject_id",out var owner)||owner.GetInt32()!=subject)continue;
            var sort=item.GetProperty("sort").GetDecimal();
            int type=item.GetProperty("type").GetInt32();
            if(type is not (0 or 1)||sort<0||sort>int.MaxValue)continue;
            int number=type==0&&sort==decimal.Truncate(sort)?(int)sort:0;
            string label=number>0?"":"特别篇 "+sort;
            string name=Field(item,"name_cn");
            if(name.Length==0)name=Field(item,"name");
            rows.Add(new("bgm:"+item.GetProperty("id").GetInt32(),number,label,name,
                DateOnly.TryParseExact(Field(item,"airdate"),"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out var date)?date:null));
        }
        return rows;
    }

    internal static bool CompleteRun(IEnumerable<Broadcast> rows,int n){
        var numbers=rows.Where(x=>x.Number>0).Select(x=>x.Number).Distinct().Order().ToArray();
        return n>0&&numbers.Length==n&&numbers[^1]-numbers[0]==n-1;
    }

    internal static async Task<List<Broadcast>> Broadcasts(string title,CancellationToken token){
        var subject=await Get(title).WaitAsync(token).ConfigureAwait(false);
        if(subject==null)return [];
        List<Broadcast> rows=[];
        bool complete=false;
        for(int offset=0;offset<10000;){
            var url=$"https://api.bgm.tv/v0/episodes?subject_id={subject.Id}&limit=100&offset={offset}";
            using var doc=JsonDocument.Parse(await web.GetByteArrayAsync(url,token).ConfigureAwait(false));
            var page=doc.RootElement;
            if(page.GetProperty("offset").GetInt32()!=offset)break;
            rows.AddRange(ParseBroadcasts(page,subject.Id));
            int count=page.GetProperty("data").GetArrayLength();
            offset+=count;
            int total=page.GetProperty("total").GetInt32();
            if(offset>=total){complete=offset==total;break;}
            if(count==0)break;
        }
        rows=rows.DistinctBy(x=>x.Key).ToList();
        // A sequel can use continuous numbering without a season tag.
        // Only fence off other numbers when the verified subject's main
        // episode count (not total_episodes including extras) is covered.
        if(rows.Any(x=>x.Number>0)){
            try{
                using var doc=JsonDocument.Parse(await web.GetByteArrayAsync(
                    $"https://api.bgm.tv/v0/subjects/{subject.Id}",token).ConfigureAwait(false));
                var info=doc.RootElement;
                if(AnimeId(info)==subject.Id&&info.TryGetProperty("eps",out var count)&&
                    count.ValueKind==JsonValueKind.Number&&count.TryGetInt32(out int n)&&CompleteRun(rows,n))
                    rows=rows.Select(x=>x with{CompleteSeason=true}).ToList();
            }catch(Exception ex)when(!token.IsCancellationRequested&&ex is HttpRequestException or JsonException or TaskCanceledException){}
        }
        // Keep only unambiguous main-episode dates from the existing exact subject lookup.
        if(complete&&rows.Any(r=>r.Number>0&&r.Date.HasValue))lock(cache){
            if(cache.GetValueOrDefault(Exact(title))==subject){
                subject.EpisodeDates=rows.Where(r=>r.Number is >0 and <1900).GroupBy(r=>r.Number)
                    .Where(g=>g.Count()==1&&g.First().Date.HasValue).ToDictionary(g=>g.Key,g=>g.First().Date!.Value);
                subject.ScheduleUtc=DateTime.UtcNow;
                SaveCache();
            }
        }
        return rows;
    }
}

partial class Desk {
    internal Func<DirectSubscription,CancellationToken,Task<SearchResult>>? DetailSearch=null;
    internal Func<string,CancellationToken,Task<List<Broadcast>>>? DetailDates=null;
    void OpenDetails(string id,string name){
        if(pickingPlayback)return;
        pickingPlayback=true;
        try{
            var sub=DirectStore.All.GetValueOrDefault(id)??new DirectSubscription{Id=id,Title=name,Query=DirectQuery(name)};
            Playback(Episodes().Where(e=>e.Id==id).ToList(),sub);
        }finally{pickingPlayback=false;}
    }

    sealed class Catalogue(DirectSubscription sub){
        internal string SourceError="",DatesError="";
        internal List<DirectRelease> Rows=[];
        internal List<DirectRelease> AiredSources(){
            var season=Dates.Where(x=>x.CompleteSeason&&x.Number>0).Select(x=>x.Number).ToHashSet();
            var future=Dates.Where(x=>x.Number>0&&(x.Date==null||x.Date>DateOnly.FromDateTime(DateTime.Today))).Select(x=>x.Number).ToHashSet();
            return Rows.Where(r=>r.ExtraLabel==null&&r.Episode>0&&!future.Contains(r.Episode)&&
                (season.Count==0||season.Contains(r.Episode))).ToList();
        }
        internal List<Broadcast> Dates=[];
        internal Dictionary<int,DirectRelease> Picks=[];
        internal Dictionary<string,Broadcast> Missing=[];
        internal string Schedule(){
            if(!DirectStore.All.ContainsKey(sub.Id))return "单次查询 · 不改变追更计划";
            string baseline=sub.Baseline<0?"待确认":sub.Baseline.ToString();
            var last=sub.LastAttemptUtc.ToLocalTime();
            var next=last.AddSeconds(sub.Baseline<0?20:sub.LastError.Length>0?120:900);
            string stamp=sub.LastAttemptUtc==default?"未检查":last.ToString("MM-dd HH:mm");
            return $"基线 {baseline}  ·  上次 {stamp}  ·  下次 "+(next<=DateTime.Now?"待检查":next.ToString("HH:mm"));
        }
        internal List<Episode> Merge(IEnumerable<Episode> known,Func<IEnumerable<DirectRelease>,DirectRelease> best){
            var items=known.Where(e=>!e.Key.StartsWith("bgm:",StringComparison.Ordinal)||e.Job!=null).ToList();
            var keys=items.Select(e=>e.Key).ToHashSet();
            var numbers=items.Where(e=>e.Job?.ExtraLabel==null).Select(e=>e.Number).ToHashSet();
            Missing.Clear();
            var season=Dates.Where(x=>x.CompleteSeason&&x.Number>0).Select(x=>x.Number).ToHashSet();
            Picks=ChooseEpisodes(Rows.Where(r=>r.ExtraLabel==null&&(season.Count==0||season.Contains(r.Episode))),best).ToDictionary(r=>r.Episode);
            foreach(var (n,row) in Picks){
                if(numbers.Add(n))items.Add(new(sub.Id+"-"+n,sub.Id,sub.Title,n,row.Title,row.Hash,null,null));
            }
            foreach(var date in Dates){
                if(keys.Contains(date.Key))continue;
                if(date.Number>0&&!numbers.Add(date.Number))continue;
                if(Missing.TryAdd(date.Key,date))
                    items.Add(new(date.Key,sub.Id,sub.Title,date.Number,date.Title,"",null,null));
            }
            return items.OrderBy(e=>e.Number==0?int.MaxValue:ExtraOrder(e.Job?.ExtraLabel)).ThenBy(e=>e.Number)
                .ThenBy(e=>ExtraOrder(e.Job?.ExtraLabel)).ThenBy(e=>e.Job?.ExtraLabel).ToList();
        }
    }
}
