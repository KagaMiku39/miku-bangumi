using System.Net.Http;
using System.Text;
using System.Text.Json;

static partial class BangumiInfo {
    static readonly HttpClient directInfo=new(new SiteGate(new SocketsHttpHandler{UseProxy=false,UseCookies=false,AllowAutoRedirect=false,
        AutomaticDecompression=System.Net.DecompressionMethods.All,ConnectTimeout=TimeSpan.FromSeconds(3)}))
        {Timeout=TimeSpan.FromSeconds(5),MaxResponseContentBufferSize=1<<20};
    static Task<HttpResponseMessage> SearchApi(string query,int limit,CancellationToken token)=>
        SearchApi(query,limit,token,directInfo,web);
    internal static async Task<HttpResponseMessage> SearchApi(string query,int limit,CancellationToken token,HttpClient direct,HttpClient system,int offset=0,DateOnly? since=null){
        object payload=since is {} start
            ?new {keyword="",filter=new {type=new[]{2},air_date=new[]{ $">={start:yyyy-MM-dd}",$"<{start.AddDays(7):yyyy-MM-dd}" }}}
            :new {keyword=query,filter=new {type=new[]{2}}};
        using var body=new StringContent(JsonSerializer.Serialize(payload),Encoding.UTF8,"application/json");
        var endpoint=$"https://api.bgm.tv/v0/search/subjects?limit={limit}&offset={offset}";
        try{return await direct.PostAsync(endpoint,body,token).ConfigureAwait(false);}
        catch(Exception e)when(!token.IsCancellationRequested&&e is HttpRequestException or TaskCanceledException){
            return await system.PostAsync(endpoint,body,token).ConfigureAwait(false);
        }
    }
    internal static async Task<HistoryPage> History(string query,DateOnly today,CancellationToken token){
        List<HistoryHit> rows=[];
        bool chapter=HistoryHit.Chapter(query);
        for(int page=0;page<3;page++){
            using var response=await SearchApi(chapter?"Off & Monster Season":query,20,token,directInfo,web,
                page*20,query==""?today.AddDays(-6):null).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            using var doc=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
            var data=doc.RootElement.GetProperty("data");
            rows.AddRange(HistoryHit.Subjects(data,query,today));
            if(data.GetArrayLength()<20||doc.RootElement.TryGetProperty("total",out var total)&&total.GetInt32()<=(page+1)*20)
                return new(rows.DistinctBy(x=>x.Id).ToList());
        }
        return new(rows.DistinctBy(x=>x.Id).ToList(),"最多查前 60 条");
    }
    internal static List<Airing> CachedSeasons(string value,CancellationToken token){
        var rows=new List<Airing>();
        if(!Directory.Exists("calendar")||File.GetAttributes("calendar").HasFlag(FileAttributes.ReparsePoint))return rows;
        foreach(string path in Directory.EnumerateFiles("calendar","yuc-??????.html").OrderDescending().Take(80)){
            token.ThrowIfCancellationRequested();
            if(!int.TryParse(Path.GetFileNameWithoutExtension(path)[4..],out int season)||season<201910||season%100 is not (1 or 4 or 7 or 10))continue;
            try{
                var file=new FileInfo(path);
                if(file.Length is <1 or >4194304||file.Attributes.HasFlag(FileAttributes.ReparsePoint))continue;
                var data=YucCalendar.Parse(File.ReadAllText(path),season);
                for(int i=0;i<data.Count;i++){
                    var e=data[i];
                    if(e.Title.Contains(value,StringComparison.OrdinalIgnoreCase)||HistoryHit.Chapter(value)&&HistoryHit.Key(e.Title).Contains("抚物语"))
                        rows.Add(new($"yuc-{season}-{i+1}",e.Title,e.Cover,e.Day,$"{season/100}/{season%100:00}"));
                }
            }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or System.Text.RegularExpressions.RegexMatchTimeoutException){}
        }
        return rows;
    }
}
