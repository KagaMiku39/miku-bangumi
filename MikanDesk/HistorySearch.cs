using System.Net.Http;
using System.Text;
using System.Text.Json;

static partial class BangumiInfo {
    static readonly HttpClient directInfo=new(new SiteGate(new SocketsHttpHandler{UseProxy=false,UseCookies=false,AllowAutoRedirect=false,
        AutomaticDecompression=System.Net.DecompressionMethods.All,ConnectTimeout=TimeSpan.FromSeconds(3)}))
        {Timeout=TimeSpan.FromSeconds(5),MaxResponseContentBufferSize=1<<20};
    static Task<HttpResponseMessage> SearchApi(string query,int limit,CancellationToken token)=>
        SearchApi(query,limit,token,directInfo,web);
    internal static async Task<HttpResponseMessage> SearchApi(string query,int limit,CancellationToken token,HttpClient direct,HttpClient system){
        using var body=new StringContent(JsonSerializer.Serialize(new{keyword=query,filter=new{type=new[]{2}}}),Encoding.UTF8,"application/json");
        var endpoint=$"https://api.bgm.tv/v0/search/subjects?limit={limit}&offset=0";
        try{return await direct.PostAsync(endpoint,body,token).ConfigureAwait(false);}
        catch(Exception e)when(!token.IsCancellationRequested&&e is HttpRequestException or TaskCanceledException){
            return await system.PostAsync(endpoint,body,token).ConfigureAwait(false);
        }
    }
    internal static async Task<List<Airing>> History(string query,CancellationToken token){
        using var response=await SearchApi(query,32,token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return HistoryRows(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
    }
    internal static List<Airing> HistoryRows(byte[] bytes){
        using var doc=JsonDocument.Parse(bytes);
        List<Airing> rows=[];
        foreach(var item in doc.RootElement.GetProperty("data").EnumerateArray()){
            static string Text(JsonElement obj,string key)=>obj.TryGetProperty(key,out var el)&&el.ValueKind==JsonValueKind.String?el.GetString()!.Trim():"";
            if(!item.TryGetProperty("type",out var type)||type.GetInt32()!=2||!item.TryGetProperty("id",out var key)||!key.TryGetInt32(out int id)||id<=0)continue;
            if(!DateOnly.TryParseExact(Text(item,"date"),"yyyy-MM-dd",out var date)||date>DateOnly.FromDateTime(DateTime.Today))continue;
            string name=Text(item,"name_cn");if(name=="")name=Text(item,"name");
            if(name.Length is 0 or >200||name.Any(char.IsControl))continue;
            string cover=item.TryGetProperty("images",out var images)&&images.ValueKind==JsonValueKind.Object?Text(images,"common"):"";
            int season=date.Year*100+(date.Month-1)/3*3+1;
            rows.Add(new($"bgm-{season}-{id}",name,Covers.BgmCover(cover)?cover:"",date.DayOfWeek==DayOfWeek.Sunday?7:(int)date.DayOfWeek,date.ToString("yyyy/MM")));
        }
        return rows;
    }
    internal static List<Airing> CachedSeasons(string value,CancellationToken token){
        var rows=new List<Airing>();
        if(!Directory.Exists("calendar")||File.GetAttributes("calendar").HasFlag(FileAttributes.ReparsePoint))return rows;
        foreach(string path in Directory.EnumerateFiles("calendar","yuc-??????.html").OrderDescending().Take(80)){
            token.ThrowIfCancellationRequested();
            if(!int.TryParse(Path.GetFileNameWithoutExtension(path)[4..],out int season)||season%100 is not (1 or 4 or 7 or 10))continue;
            try{
                var file=new FileInfo(path);
                if(file.Length is <1 or >4194304||file.Attributes.HasFlag(FileAttributes.ReparsePoint))continue;
                var data=YucCalendar.Parse(File.ReadAllText(path),season);
                for(int i=0;i<data.Count;i++){
                    var e=data[i];
                    if(e.Title.Contains(value,StringComparison.OrdinalIgnoreCase))
                        rows.Add(new($"yuc-{season}-{i+1}",e.Title,e.Cover,e.Day,$"{season/100}/{season%100:00}"));
                }
            }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or System.Text.RegularExpressions.RegexMatchTimeoutException){}
        }
        return rows;
    }
}
